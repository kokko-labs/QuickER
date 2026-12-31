using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>前の試行で DB が作った値（採番の主キー・版）と、フックが進めた版が、次の試行に残らないかを検証する部分</summary>
/// <remarks>
/// 形 × 一時的な失敗の回数を全部流す。どの組も、続けて同じ行を直してもう 1 回保存し、手元の行が DB の版を持って
/// いることを確かめる。失敗 1 回の答えは、アプリが版を進める形（<see cref="Stored.CountedBefore"/>・<see cref="Stored.CountedAfter"/>）の
/// ほかは、失敗の無い保存と同じになる。負の外部キーは、EF Core が採番の前に入れる一時の値（値は流すたびに変わる）。
/// </remarks>
public sealed partial class SaveHookRetryTests
{
    /// <summary>DB が作る値か、進めた版の形</summary>
    private enum Stored
    {
        /// <summary>DB が主キーを採番する新しい親と子 2 つ（フックなし）</summary>
        NewRowsPlain,

        /// <summary>DB が主キーを採番する新しい親と子 2 つ</summary>
        NewRows,

        /// <summary>DB が主キーを採番する新しい親と子 2 つ（親は、同じ保存で消す行の一意な名前を取る。フックなし）</summary>
        NewRowsTakingName,

        /// <summary>DB が版を進める行の更新</summary>
        Updated,

        /// <summary>DB が版を進める行の更新（After が書いた列を変え、保存がもう 1 度書く）</summary>
        RewrittenAfter,

        /// <summary>ほかの保存が版を進めた行の、強制上書き</summary>
        Overwritten,

        /// <summary>DB が版を進める行の削除</summary>
        Removed,

        /// <summary>Before が版を 1 つ進める行の更新</summary>
        CountedBefore,

        /// <summary>After が版を 1 つ進める行の更新</summary>
        CountedAfter,
    }

    /// <summary>行：形・一時的な失敗の回数 → 1 回目の保存の答え・DB の行・手元の行 → 2 回目の答え・DB の行・手元の行</summary>
    private static readonly string[] StoredValues =
    [
        "NewRowsPlain・0 → saved 3 [2=old 3=new 1=a@3 2=b@3] <3=new/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged> → saved 1 [2=old 3=again 1=a@3 2=b@3] <3=again/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged>",
        "NewRowsPlain・1 → saved 3 [2=old 3=new 1=a@3 2=b@3] <3=new/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged> → saved 1 [2=old 3=again 1=a@3 2=b@3] <3=again/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged>",
        "NewRowsPlain・9 → failed RetryLimitExceededException [2=old] <0=new/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added> → failed InvalidOperationException [2=old] <0=new/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added>",
        "NewRows・0 → saved 3 [2=old 3=new 1=a@3 2=b@3] <3=new/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged> → saved 1 [2=old 3=again 1=a@3 2=b@3] <3=again/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged>",
        "NewRows・1 → saved 3 [2=old 3=new 1=a@3 2=b@3] <3=new/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged> → saved 1 [2=old 3=again 1=a@3 2=b@3] <3=again/Unchanged・今の版 1=a@3/Unchanged 2=b@3/Unchanged>",
        "NewRows・9 → failed RetryLimitExceededException [2=old] <0=new/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added> → failed InvalidOperationException [2=old] <0=new/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added>",
        "NewRowsTakingName・0 → saved 4 [1=old 1=a@1 2=b@1] <1=old/Unchanged・今の版 1=a@1/Unchanged 2=b@1/Unchanged> → saved 1 [1=again 1=a@1 2=b@1] <1=again/Unchanged・今の版 1=a@1/Unchanged 2=b@1/Unchanged>",
        "NewRowsTakingName・1 → saved 4 [1=old 1=a@1 2=b@1] <1=old/Unchanged・今の版 1=a@1/Unchanged 2=b@1/Unchanged> → saved 1 [1=again 1=a@1 2=b@1] <1=again/Unchanged・今の版 1=a@1/Unchanged 2=b@1/Unchanged>",
        "NewRowsTakingName・9 → failed RetryLimitExceededException [2=old] <0=old/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added> → failed InvalidOperationException [2=old] <0=old/Added・版なし 0=a@一時の値/Added 0=b@一時の値/Added>",
        "Updated・0 → saved 1 [2=new] <2=new/Unchanged・今の版> → saved 1 [2=again] <2=again/Unchanged・今の版>",
        "Updated・1 → saved 1 [2=new] <2=new/Unchanged・今の版> → saved 1 [2=again] <2=again/Unchanged・今の版>",
        "Updated・9 → failed RetryLimitExceededException [2=old] <2=new/Updated・今の版> → saved 1 [2=new] <2=new/Unchanged・今の版>",
        "RewrittenAfter・0 → saved 1 [2=after] <2=after/Unchanged・今の版> → saved 1 [2=after] <2=after/Unchanged・今の版>",
        "RewrittenAfter・1 → saved 1 [2=after] <2=after/Unchanged・今の版> → saved 1 [2=after] <2=after/Unchanged・今の版>",
        "RewrittenAfter・9 → failed RetryLimitExceededException [2=old] <2=after/Updated・今の版> → saved 1 [2=after] <2=after/Unchanged・今の版>",
        "Overwritten・0 → saved 1 [2=new] <2=new/Unchanged・今の版> → saved 1 [2=again] <2=again/Unchanged・今の版>",
        "Overwritten・1 → saved 1 [2=new] <2=new/Unchanged・今の版> → saved 1 [2=again] <2=again/Unchanged・今の版>",
        "Overwritten・9 → failed RetryLimitExceededException [2=other] <2=new/Updated・古い版> → saved 1 [2=new] <2=new/Unchanged・今の版>",
        "Removed・0 → saved 1 [] <2=new/Removed・古い版> → failed SaveConflictException [] <2=new/Removed・古い版>",
        "Removed・1 → saved 1 [] <2=new/Removed・古い版> → failed SaveConflictException [] <2=new/Removed・古い版>",
        "Removed・9 → failed RetryLimitExceededException [2=old] <2=new/Removed・今の版> → saved 1 [] <2=new/Removed・古い版>",
        "CountedBefore・0 → saved 1 [2=new#2] <2=new#2/Unchanged> → saved 1 [2=again#3] <2=again#3/Unchanged>",
        "CountedBefore・1 → failed SaveConflictException [2=old#1] <2=new#3/Updated> → failed SaveConflictException [2=old#1] <2=new#4/Updated>",
        "CountedBefore・9 → failed SaveConflictException [2=old#1] <2=new#3/Updated> → failed SaveConflictException [2=old#1] <2=new#4/Updated>",
        "CountedAfter・0 → saved 1 [2=new#2] <2=new#2/Unchanged> → saved 1 [2=again#3] <2=again#3/Unchanged>",
        "CountedAfter・1 → failed SaveConflictException [2=old#1] <2=new#2/Updated> → failed SaveConflictException [2=old#1] <2=new#2/Updated>",
        "CountedAfter・9 → failed SaveConflictException [2=old#1] <2=new#2/Updated> → failed SaveConflictException [2=old#1] <2=new#2/Updated>",
    ];

    [Fact(
        DisplayName = "[Save フック] EF Core のやり直しは、前の試行で DB が採番した主キーと、進んだ版を持ち越さない"
    )]
    public async Task Save_CarriesNoStoredValueOverToTheNextAttempt()
    {
        var actual = new List<string>();

        foreach (var form in Enum.GetValues<Stored>())
        {
            foreach (var failures in new[] { 0, 1, Always })
            {
                actual.Add(
                    $"{form}・{failures} → "
                        + (
                            form is Stored.CountedBefore or Stored.CountedAfter
                                ? await SaveCountedAsync(form, failures)
                                : await SaveStampedAsync(form, failures)
                        )
                );
                output.WriteLine(actual[^1]);
            }
        }

        actual.Should().Equal(StoredValues);
    }

    /// <summary>DB が主キーと版を作る行を保存し、直してもう 1 回保存する</summary>
    private static async Task<string> SaveStampedAsync(Stored form, int failures)
    {
        using var database = new StoredDatabase();
        var isNew = form is Stored.NewRows or Stored.NewRowsPlain or Stored.NewRowsTakingName;
        var row = new StampedEntity
        {
            StampedId = isNew ? 0 : 2,
            Name = form == Stored.NewRowsTakingName ? "old" : "new",
            Stamp = isNew ? null : database.StampOf(2),
            RowState =
                isNew ? RowState.Added
                : form == Stored.Removed ? RowState.Removed
                : RowState.Updated,
        };

        if (isNew)
        {
            row.Parts.AddRange([
                new PartEntity { Name = "a", RowState = RowState.Added },
                new PartEntity { Name = "b", RowState = RowState.Added },
            ]);
        }

        if (form == Stored.Overwritten)
        {
            database.Touch(2);
        }

        StampedEntity[] others =
            form == Stored.NewRowsTakingName
                ?
                [
                    new()
                    {
                        StampedId = 2,
                        Name = "old",
                        Stamp = database.StampOf(2),
                        RowState = RowState.Removed,
                    },
                ]
                : [];

        var hook = new ActingHook<StampedEntity>(
            before: null,
            after: form == Stored.RewrittenAfter ? entity => entity.Name = "after" : null
        );
        var hooks = form is Stored.NewRowsPlain or Stored.NewRowsTakingName
            ? new SaveHookRegistry()
            : new SaveHookRegistry().Add<StampedEntity>(hook);
        var mode =
            form == Stored.Overwritten
                ? ConcurrencyMode.ForceOverwrite
                : ConcurrencyMode.Optimistic;
        var first = await AnswerAsync(
            database.Repository<StampedEntity>(hooks, failures),
            [.. others, row],
            mode
        );

        first += $" {Dump()}";

        if (row.RowState == RowState.Unchanged)
        {
            row.Name = "again";
            row.MarkUpdated();
        }

        var second = await AnswerAsync(database.Repository<StampedEntity>(hooks, 0), [row], mode);
        return $"{first} → {second} {Dump()}";

        string Dump() =>
            $"[{string.Join(' ', database.Stamped())}] <{row.StampedId}={row.Name}/{row.RowState}・"
            + (
                row.Stamp is null ? "版なし"
                : row.Stamp.SequenceEqual(database.StampOf(row.StampedId) ?? []) ? "今の版"
                : "古い版"
            )
            + string.Concat(
                row.Parts.Select(part =>
                    $" {part.PartId}={part.Name}@{(part.StampedId < 0 ? "一時の値" : part.StampedId)}/{part.RowState}"
                )
            )
            + ">";
    }

    /// <summary>アプリが版を進める行を保存し、直してもう 1 回保存する</summary>
    private static async Task<string> SaveCountedAsync(Stored form, int failures)
    {
        using var database = new StoredDatabase();
        var row = new CountedEntity
        {
            CountedId = 2,
            Name = "new",
            Version = 1,
            RowState = RowState.Updated,
        };
        Action<CountedEntity> count = entity => entity.Version++;
        var hooks = new SaveHookRegistry().Add<CountedEntity>(
            new ActingHook<CountedEntity>(
                before: form == Stored.CountedBefore ? count : null,
                after: form == Stored.CountedAfter ? count : null
            )
        );
        var first = await AnswerAsync(
            database.Repository<CountedEntity>(hooks, failures),
            [row],
            ConcurrencyMode.Optimistic
        );
        first += $" {Dump()}";

        if (row.RowState == RowState.Unchanged)
        {
            row.Name = "again";
            row.MarkUpdated();
        }

        var second = await AnswerAsync(
            database.Repository<CountedEntity>(hooks, 0),
            [row],
            ConcurrencyMode.Optimistic
        );
        return $"{first} → {second} {Dump()}";

        string Dump() =>
            $"[{string.Join(' ', database.Counted())}] <{row.CountedId}={row.Name}#{row.Version}/{row.RowState}>";
    }

    private static async Task<string> AnswerAsync<TEntity>(
        IRepositoryCore<TEntity, int> repository,
        IReadOnlyList<TEntity> rows,
        ConcurrencyMode mode
    )
        where TEntity : EntityBaseCore, new()
    {
        try
        {
            var result = await repository.SaveAsync(
                rows,
                new SaveOptions { Mode = mode },
                cancellationToken: TestContext.Current.CancellationToken
            );
            return $"saved {result.Count}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"failed {ex.GetType().Name}";
        }
    }

    /// <summary>Before と After で、渡した手を入れるフック</summary>
    private sealed class ActingHook<TEntity>(Action<TEntity>? before, Action<TEntity>? after)
        : ISaveHook<TEntity>
        where TEntity : EntityBaseCore
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            TEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            before?.Invoke(entity);
            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            TEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            after?.Invoke(entity);
            return Task.CompletedTask;
        }
    }

    /// <summary>DB が主キーと版を作る行</summary>
    [Table("stamped")]
    [UniqueConstraint("Name", Name = "UQ_stamped_name")]
    private sealed class StampedEntity : EntityBaseCore
    {
        [Key]
        [Column("stamped_id")]
        public int StampedId { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";

        [Column("stamp")]
        [StoreGeneratedColumn]
        public byte[]? Stamp { get; set; }

        [NavigationReference("stamped", "stamped_id", "parts", "stamped_id", true, true, false)]
        public List<PartEntity> Parts { get; set; } = [];
    }

    /// <summary>DB が主キーを採番する子</summary>
    [Table("parts")]
    private sealed class PartEntity : EntityBaseCore
    {
        [Key]
        [Column("part_id")]
        public int PartId { get; set; }

        [Column("stamped_id")]
        public int? StampedId { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";

        [NavigationReference("stamped", "stamped_id", "parts", "stamped_id", false, false, true)]
        public StampedEntity? Stamped { get; set; }
    }

    /// <summary>アプリが版を進める行</summary>
    [Table("counted")]
    private sealed class CountedEntity : EntityBaseCore
    {
        [Key]
        [Column("counted_id")]
        public int CountedId { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";

        [Column("version")]
        public int Version { get; set; }
    }

    private sealed class StoredContext(DbContextOptions<StoredContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<StampedEntity>(entity =>
            {
                HandwrittenRepositories.Plain(entity);
                // 版はトリガーが進めるので、書いた後に読み直す
                entity.ToTable("stamped", table => table.UseSqlReturningClause(false));
                entity.HasKey(row => row.StampedId);
                entity.Property(row => row.Stamp).IsRowVersion();
                entity.HasIndex(row => row.Name).IsUnique();
                entity
                    .HasMany(row => row.Parts)
                    .WithOne(row => row.Stamped)
                    .HasForeignKey(row => row.StampedId);
            });
            modelBuilder.Entity<PartEntity>(entity =>
            {
                HandwrittenRepositories.Plain(entity);
                entity.HasKey(row => row.PartId);
            });
            modelBuilder.Entity<CountedEntity>(entity =>
            {
                HandwrittenRepositories.Plain(entity);
                entity.HasKey(row => row.CountedId);
                entity.Property(row => row.CountedId).ValueGeneratedNever();
                entity.Property(row => row.Version).IsConcurrencyToken();
            });
        }
    }

    private sealed class StoredRepository<TEntity>(
        IDbContextFactory<StoredContext> contexts,
        ISaveHookRegistry hooks
    ) : EfCoreRepositoryCore<TEntity, int, StoredContext>(contexts, hooks)
        where TEntity : EntityBaseCore, new();

    private sealed class StoredContexts(string connectionString, IInterceptor interceptor)
        : IDbContextFactory<StoredContext>
    {
        public StoredContext CreateDbContext() =>
            new(
                new DbContextOptionsBuilder<StoredContext>()
                    .UseSqlite(
                        connectionString,
                        sqlite =>
                            sqlite.ExecutionStrategy(dependencies => new RetryingStrategy(
                                dependencies
                            ))
                    )
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(interceptor)
                    .Options
            );
    }

    private sealed class StoredDatabase()
        : GridDatabase(
            "CREATE TABLE stamped (stamped_id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, "
                + "stamp BLOB NOT NULL DEFAULT (randomblob(8))); "
                + "CREATE TRIGGER stamped_moves AFTER UPDATE ON stamped WHEN NEW.stamp IS OLD.stamp "
                + "BEGIN UPDATE stamped SET stamp = randomblob(8) WHERE stamped_id = NEW.stamped_id; END; "
                + "CREATE TABLE parts (part_id INTEGER PRIMARY KEY, name TEXT NOT NULL, "
                + "stamped_id INTEGER REFERENCES stamped (stamped_id)); "
                + "CREATE TABLE counted (counted_id INTEGER PRIMARY KEY, name TEXT NOT NULL, "
                + "version INTEGER NOT NULL); "
                + "INSERT INTO stamped (stamped_id, name) VALUES (2, 'old'); "
                + "INSERT INTO counted VALUES (2, 'old', 1)"
        )
    {
        public StoredRepository<TEntity> Repository<TEntity>(ISaveHookRegistry hooks, int failures)
            where TEntity : EntityBaseCore, new() =>
            new(new StoredContexts(ConnectionString, new TransientFailures(failures)), hooks);

        /// <summary>行の今の版（行が無ければ null）</summary>
        public byte[]? StampOf(int id) =>
            Query(
                    $"SELECT stamp FROM stamped WHERE stamped_id = {id}",
                    reader => reader.GetFieldValue<byte[]>(0)
                )
                .SingleOrDefault();

        /// <summary>ほかの保存として、行の版を進める</summary>
        public void Touch(int id) =>
            Execute($"UPDATE stamped SET name = 'other' WHERE stamped_id = {id}");

        public IReadOnlyList<string> Stamped() =>
            Query(
                "SELECT stamped_id || '=' || name || COALESCE((SELECT group_concat(' ' || part_id || '=' || "
                    + "parts.name || '@' || parts.stamped_id, '') FROM parts "
                    + "WHERE parts.stamped_id = stamped.stamped_id), '') FROM stamped ORDER BY stamped_id",
                reader => reader.GetString(0)
            );

        public IReadOnlyList<string> Counted() =>
            Query(
                "SELECT counted_id || '=' || name || '#' || version FROM counted ORDER BY counted_id",
                reader => reader.GetString(0)
            );
    }
}
