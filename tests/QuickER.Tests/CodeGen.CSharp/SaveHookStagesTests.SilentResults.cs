using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>After が後に書く行を読み書きする保存のうち、断られずに結果だけが決まる形</summary>
/// <remarks>
/// 断られる形（<see cref="RoomRows"/>）と違って利用者が気付けないので、残る行を値で固定する。
/// </remarks>
public sealed partial class SaveHookStagesTests
{
    /// <summary>After が、同じ保存のほかの行にすること</summary>
    public enum Reach
    {
        /// <summary>更新する行の値を SQL で変える</summary>
        OverwritesUpdate,

        /// <summary>挿入する行の値を SQL で変える</summary>
        OverwritesInsert,

        /// <summary>挿入する行を SQL で消す</summary>
        DeletesInsert,

        /// <summary>更新する行を SQL で消す</summary>
        DeletesUpdate,

        /// <summary>無ければ挿入する指定で更新する行を SQL で消す</summary>
        DeletesUpsert,

        /// <summary>挿入する行を含む表の行を SQL で数えて残す</summary>
        CountsRows,

        /// <summary>更新する行の値を SQL で写して残す</summary>
        CopiesUpdate,

        /// <summary>消す行を、挿入した行の After が SQL で写して残す</summary>
        ArchivesFromInsert,

        /// <summary>消す親を、先に消した子の After が SQL で写して残す</summary>
        ArchivesParentFromChild,

        /// <summary>消した行を、その行の After が SQL で写して残す</summary>
        ArchivesOwnRow,

        /// <summary>消す行の値を、その行の After が手元の値で残す</summary>
        ArchivesFromEntity,

        /// <summary>更新する行の手元の値を変える</summary>
        EditsUpdate,

        /// <summary>挿入する行の手元の値を変える（計算列のある表）</summary>
        EditsInsert,
    }

    /// <summary>行：After がすること・実装先・期待（件数か失敗・残る行）。インメモリは、フックの SQL を受けない</summary>
    public static TheoryData<Reach, string, string> SilentRows { get; } =
        new()
        {
            { Reach.OverwritesUpdate, nameof(HookBackend.AdoSqlite), "2 [5=written@- 6=hook@-]" },
            { Reach.OverwritesInsert, nameof(HookBackend.AdoSqlite), "2 [5=written@- 6=hook@-]" },
            { Reach.DeletesInsert, nameof(HookBackend.AdoSqlite), "2 [5=written@-]" },
            { Reach.DeletesUpdate, nameof(HookBackend.AdoSqlite), "2 [5=written@-]" },
            { Reach.DeletesUpsert, nameof(HookBackend.AdoSqlite), "2 [5=written@-]" },
            { Reach.CountsRows, nameof(HookBackend.AdoSqlite), "2 [5=written@- 6=later@- log@2]" },
            {
                Reach.CopiesUpdate,
                nameof(HookBackend.AdoSqlite),
                "2 [100=later 5=written@- 6=later@-]"
            },
            { Reach.ArchivesFromInsert, nameof(HookBackend.AdoSqlite), "2 [5=written@-]" },
            { Reach.ArchivesParentFromChild, nameof(HookBackend.AdoSqlite), "2 []" },
            { Reach.ArchivesOwnRow, nameof(HookBackend.AdoSqlite), "2 [5=written@-]" },
            { Reach.ArchivesFromEntity, nameof(HookBackend.AdoSqlite), "2 [5=written@- log@6]" },
            { Reach.EditsUpdate, nameof(HookBackend.AdoSqlite), "2 [5=written@- 6=edited@-]" },
            {
                Reach.EditsInsert,
                nameof(HookBackend.AdoSqlite),
                "2 [media 1=first/5/- media 2=edited/6/-]"
            },
            {
                Reach.OverwritesUpdate,
                nameof(HookBackend.EfCoreSqlite),
                "2 [5=written@- 6=hook@-]"
            },
            {
                Reach.OverwritesInsert,
                nameof(HookBackend.EfCoreSqlite),
                "2 [5=written@- 6=hook@-]"
            },
            { Reach.DeletesInsert, nameof(HookBackend.EfCoreSqlite), "2 [5=written@-]" },
            { Reach.DeletesUpdate, nameof(HookBackend.EfCoreSqlite), "2 [5=written@-]" },
            { Reach.DeletesUpsert, nameof(HookBackend.EfCoreSqlite), "2 [5=written@-]" },
            {
                Reach.CountsRows,
                nameof(HookBackend.EfCoreSqlite),
                "2 [5=written@- 6=later@- log@2]"
            },
            {
                Reach.CopiesUpdate,
                nameof(HookBackend.EfCoreSqlite),
                "2 [100=later 5=written@- 6=later@-]"
            },
            { Reach.ArchivesFromInsert, nameof(HookBackend.EfCoreSqlite), "2 [5=written@-]" },
            { Reach.ArchivesParentFromChild, nameof(HookBackend.EfCoreSqlite), "2 []" },
            { Reach.ArchivesOwnRow, nameof(HookBackend.EfCoreSqlite), "2 [5=written@-]" },
            { Reach.ArchivesFromEntity, nameof(HookBackend.EfCoreSqlite), "2 [5=written@- log@6]" },
            { Reach.EditsUpdate, nameof(HookBackend.EfCoreSqlite), "2 [5=written@- 6=edited@-]" },
            {
                Reach.EditsInsert,
                nameof(HookBackend.EfCoreSqlite),
                "2 [media 1=first/5/- media 2=edited/6/-]"
            },
            { Reach.EditsUpdate, nameof(HookBackend.InMemory), "2 [5=written@- 6=edited@-]" },
        };

    [Theory(
        DisplayName = "[Save フック] After が同じ保存のほかの行を読み書きした結果は、断られない形も値で決まっている"
    )]
    [MemberData(nameof(SilentRows))]
    public async Task Save_AfterReachesAnotherRow(Reach reach, string backendName, string expected)
    {
        var backend = Enum.Parse<HookBackend>(backendName);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var hooks = new SaveHookRegistry();
        string answer;

        try
        {
            answer = reach switch
            {
                Reach.EditsInsert => await SaveMediaAsync(),
                Reach.ArchivesParentFromChild => await SaveCartAsync(),
                _ => await SaveItemsAsync(),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = "failed";
            output.WriteLine($"{ex.GetType().Name}: {ex.Message}");
        }

        var rows =
            backend == HookBackend.InMemory
                ? (
                    await new HandwrittenRepositories.Memory<ItemEntity>(store).GetAllAsync(
                        cancellationToken
                    )
                )
                    .OrderBy(row => row.ItemId)
                    .Select(row => $"{row.ItemId}={row.Label}@{Text(row.CartId)}")
                : database.Rows().Concat(database.MediaRows());
        $"{answer} [{string.Join(' ', rows)}]".Should().Be(expected);

        // 明細 5 を足し、明細 6 を足すか・更新するか・消す
        async Task<string> SaveItemsAsync()
        {
            var later = new ItemEntity
            {
                ItemId = 6,
                Label = "later",
                RowState = reach switch
                {
                    Reach.OverwritesInsert or Reach.DeletesInsert or Reach.CountsRows =>
                        RowState.Added,
                    Reach.ArchivesFromInsert or Reach.ArchivesOwnRow or Reach.ArchivesFromEntity =>
                        RowState.Removed,
                    _ => RowState.Updated,
                },
            };

            if (later.RowState != RowState.Added)
            {
                if (backend == HookBackend.InMemory)
                {
                    await new HandwrittenRepositories.Memory<ItemEntity>(store).InsertAsync(
                        new ItemEntity { ItemId = 6, Label = "stored" },
                        cancellationToken
                    );
                }
                else
                {
                    database.Run("INSERT INTO items VALUES (6, NULL, 'stored')");
                }
            }

            hooks.Add<EntityBaseCore>(
                new RoomHook(
                    reach switch
                    {
                        Reach.OverwritesUpdate or Reach.OverwritesInsert =>
                            "UPDATE items SET label = 'hook' WHERE item_id = 6",
                        Reach.DeletesInsert or Reach.DeletesUpdate or Reach.DeletesUpsert =>
                            "DELETE FROM items WHERE item_id = 6",
                        Reach.CountsRows => "INSERT INTO deletions SELECT COUNT(*) FROM items",
                        Reach.CopiesUpdate =>
                            "INSERT INTO carts SELECT 100, label FROM items WHERE item_id = 6",
                        Reach.ArchivesFromInsert or Reach.ArchivesOwnRow =>
                            "INSERT INTO deletions SELECT item_id FROM items WHERE item_id = 6",
                        Reach.ArchivesFromEntity =>
                            $"INSERT INTO deletions VALUES ({later.ItemId})",
                        _ => null,
                    },
                    () => later.Label = "edited",
                    reach is Reach.ArchivesOwnRow or Reach.ArchivesFromEntity ? later : null
                )
            );
            return await SaveAsync(
                new ItemEntity
                {
                    ItemId = 5,
                    Label = "written",
                    RowState = RowState.Added,
                },
                later
            );
        }

        // 注文 2 を、明細 8 ごと消す（子が先）
        Task<string> SaveCartAsync()
        {
            database.Run(
                "INSERT INTO carts VALUES (2, 'old'); INSERT INTO items VALUES (8, 2, 'child')"
            );
            hooks.Add<EntityBaseCore>(
                new RoomHook(
                    "INSERT INTO deletions SELECT cart_id FROM carts WHERE cart_id = 2",
                    () => { }
                )
            );
            var child = new ItemEntity
            {
                ItemId = 8,
                CartId = 2,
                Label = "child",
                RowState = RowState.Removed,
            };
            return SaveAsync(
                new CartEntity
                {
                    CartId = 2,
                    Label = "old",
                    Items = [child],
                    RowState = RowState.Removed,
                }
            );
        }

        // 計算列を持つ行を 2 つ足す
        Task<string> SaveMediaAsync()
        {
            var later = new SilentMediaEntity
            {
                MediaId = 2,
                Title = "second",
                RowState = RowState.Added,
            };
            hooks.Add<EntityBaseCore>(new RoomHook(null, () => later.Title = "edited"));
            return SaveAsync(
                new SilentMediaEntity
                {
                    MediaId = 1,
                    Title = "first",
                    RowState = RowState.Added,
                },
                later
            );
        }

        async Task<string> SaveAsync<TEntity>(params TEntity[] roots)
            where TEntity : EntityBaseCore, new()
        {
            IRepositoryCore<TEntity, int> repository = backend switch
            {
                HookBackend.AdoSqlite => database.Ado<TEntity>(hooks),
                HookBackend.InMemory => new HandwrittenRepositories.Memory<TEntity>(store, hooks),
                _ => typeof(TEntity) == typeof(SilentMediaEntity)
                    ? database.MediaEf<TEntity>(hooks)
                    : database.Ef<TEntity>(hooks),
            };
            var result = await repository.SaveAsync(
                roots,
                new SaveOptions { InsertWhenUpdateMissing = reach == Reach.DeletesUpsert },
                cancellationToken
            );
            return $"{result.Count}";
        }
    }

    /// <summary>消す行・更新する行の、保存の前の値の残し方</summary>
    public enum Keeping
    {
        /// <summary>消す行の After が、手元の値を保存のトランザクションで書く</summary>
        DeletedInOwnAfter,

        /// <summary>更新する行の Before が保存先の値を読んで控え、その行の After が保存のトランザクションで書く</summary>
        UpdatedReadInBefore,

        /// <summary>消す行の Before が、別の接続で書く</summary>
        DeletedInBefore,
    }

    /// <summary>行：残し方・最後の After が例外を投げるか・保存の後に残る行（控えは 100）</summary>
    public static TheoryData<Keeping, bool, string> KeepingRows { get; } =
        new()
        {
            { Keeping.DeletedInOwnAfter, false, "100=stored 5=written@-" },
            { Keeping.DeletedInOwnAfter, true, "6=stored@-" },
            { Keeping.UpdatedReadInBefore, false, "100=stored 5=written@- 6=later@-" },
            { Keeping.UpdatedReadInBefore, true, "6=stored@-" },
            { Keeping.DeletedInBefore, false, "100=stored 5=written@-" },
            // Before はトランザクションの外なので、書いた物は巻き戻らない
            { Keeping.DeletedInBefore, true, "100=stored 6=stored@-" },
        };

    [Theory(
        DisplayName = "[Save フック] 消す行・更新する行の前の値は、その行の After で書けば保存と一緒に残るか巻き戻り、Before で書くと巻き戻らない"
    )]
    [MemberData(nameof(KeepingRows))]
    public async Task Save_KeepsFormerValuesWrittenInOwnAfter(
        Keeping keeping,
        bool fails,
        string expected
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        foreach (var backend in new[] { HookBackend.AdoSqlite, HookBackend.EfCoreSqlite })
        {
            using var database = new Database();
            database.Run("INSERT INTO items VALUES (6, NULL, 'stored')");
            var updates = keeping == Keeping.UpdatedReadInBefore;
            var kept = new ItemEntity
            {
                ItemId = 6,
                Label = updates ? "later" : "stored",
                RowState = updates ? RowState.Updated : RowState.Removed,
            };
            var hooks = new SaveHookRegistry().Add<EntityBaseCore>(
                new KeepingHook(keeping, kept, database, fails)
            );
            IRepositoryCore<ItemEntity, int> repository =
                backend == HookBackend.AdoSqlite
                    ? database.Ado<ItemEntity>(hooks)
                    : database.Ef<ItemEntity>(hooks);
            var save = () =>
                repository.SaveAsync(
                    [
                        new ItemEntity
                        {
                            ItemId = 5,
                            Label = "written",
                            RowState = RowState.Added,
                        },
                        kept,
                    ],
                    cancellationToken: cancellationToken
                );

            if (fails)
            {
                await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("after");
            }
            else
            {
                await save();
            }

            string.Join(' ', database.Rows()).Should().Be(expected, $"{backend}");
        }
    }

    /// <summary>行の前の値を控えの表へ残し、頼まれれば最後に例外を投げるフック</summary>
    private sealed class KeepingHook(
        Keeping keeping,
        ItemEntity kept,
        Database database,
        bool fails
    ) : ISaveHook<EntityBaseCore>
    {
        private string _label = "";

        public async Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (!ReferenceEquals(entity, kept))
            {
                return SaveHookDecision.Proceed;
            }

            var unhooked = new SaveHookRegistry();

            if (keeping == Keeping.UpdatedReadInBefore)
            {
                var stored = await database
                    .Ado<ItemEntity>(unhooked)
                    .GetByIdAsync(kept.ItemId, cancellationToken);
                _label = stored!.Label;
            }
            else if (keeping == Keeping.DeletedInBefore)
            {
                await database
                    .Ado<CartEntity>(unhooked)
                    .InsertAsync(
                        new CartEntity { CartId = 100, Label = kept.Label },
                        cancellationToken
                    );
            }

            return SaveHookDecision.Proceed;
        }

        public async Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (!ReferenceEquals(entity, kept))
            {
                return;
            }

            if (keeping != Keeping.DeletedInBefore)
            {
                await context.ExecuteSqlAsync(
                    "INSERT INTO carts VALUES (100, @label)",
                    new { label = keeping == Keeping.UpdatedReadInBefore ? _label : kept.Label },
                    cancellationToken
                );
            }

            if (fails)
            {
                throw new InvalidOperationException("after");
            }
        }
    }
}

/// <summary>計算列と、読み取りと更新から除外した無制限バイナリ列を持つ行</summary>
[Table("media")]
internal sealed class SilentMediaEntity : EntityBaseCore
{
    [Key]
    [Column("media_id")]
    public int MediaId { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [ComputedColumn]
    [Column("title_length")]
    public int? TitleLength { get; set; }

    [UnboundedBinaryColumn]
    [Column("body")]
    public byte[]? Body { get; set; }
}

/// <summary><see cref="SilentMediaEntity"/> の EF Core のモデル</summary>
internal sealed class SilentMediaContext(DbContextOptions<SilentMediaContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var media = HandwrittenRepositories.Plain(modelBuilder.Entity<SilentMediaEntity>());
        media.Property(row => row.MediaId).ValueGeneratedNever();
        media.Property(row => row.TitleLength).HasComputedColumnSql("length(title)", stored: false);
    }
}
