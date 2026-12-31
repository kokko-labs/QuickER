using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>棚（一意な名前と、隣の棚を指す外部キーを持つ）</summary>
[Table("shelves")]
[UniqueConstraint("Name", Name = "UQ_shelves_name")]
internal sealed class ShelfEntity : EntityBaseCore
{
    [Key]
    [Column("shelf_id")]
    public int ShelfId { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("beside_id")]
    public int? BesideId { get; set; }

    [NavigationReference("shelves", "shelf_id", "books", "shelf_id", true, true, false)]
    public List<BookEntity> Books { get; set; } = [];

    [NavigationReference("shelves", "shelf_id", "shelves", "beside_id", false, false, true)]
    public ShelfEntity? Beside { get; set; }
}

/// <summary>棚の本</summary>
[Table("books")]
internal sealed class BookEntity : EntityBaseCore
{
    [Key]
    [Column("book_id")]
    public int BookId { get; set; }

    [Column("shelf_id")]
    public int? ShelfId { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [NavigationReference("shelves", "shelf_id", "books", "shelf_id", false, false, true)]
    public ShelfEntity? Shelf { get; set; }
}

/// <summary>1 回の保存で起きたこと</summary>
/// <param name="Thrown">断った例外（通ったら <c>null</c>）</param>
/// <param name="Hooked">Before フックが呼ばれた回数</param>
/// <param name="Stored">保存の後に残った行</param>
/// <param name="Roots">保存した根</param>
internal sealed record GraphSaveObservation(
    Exception? Thrown,
    int Hooked,
    string Stored,
    IReadOnlyList<ShelfEntity> Roots
);

/// <summary>早見表の形を、外部キーの規則ごとの SQLite か、インメモリのストアへ保存する世界</summary>
/// <remarks>
/// 行は <c>キー=名前</c>（棚。隣の棚を指すときは <c>キー&gt;隣=名前</c>）と <c>キー@棚=書名</c>（本）で書き、保存の前の行も同じ形で受ける。
/// </remarks>
internal sealed class GraphSaveAnswerWorld : GridDatabase
{
    private readonly GridForeignKeyRule _rule;
    private readonly string _seed;

    public GraphSaveAnswerWorld(GridForeignKeyRule rule, string seed)
        : base(
            "CREATE TABLE shelves (shelf_id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, "
                + $"beside_id INTEGER REFERENCES shelves (shelf_id) {GridForeignKeyRules.ActionOf(rule)}); "
                + "CREATE TABLE books (book_id INTEGER PRIMARY KEY, "
                + $"shelf_id INTEGER REFERENCES shelves (shelf_id) {GridForeignKeyRules.ActionOf(rule)}, title TEXT NOT NULL)"
        )
    {
        _rule = rule;
        _seed = seed;
        var (shelves, books) = Parse(seed);

        foreach (var shelf in shelves)
        {
            Execute(
                $"INSERT INTO shelves VALUES ({shelf.ShelfId}, '{shelf.Name}', {(shelf.BesideId is { } beside ? beside : "NULL")})"
            );
        }

        foreach (var book in books)
        {
            Execute($"INSERT INTO books VALUES ({book.BookId}, {book.ShelfId}, '{book.Title}')");
        }
    }

    /// <summary>形を 1 回保存する</summary>
    public async Task<GraphSaveObservation> SaveAsync(
        HookBackend backend,
        GraphSaveForm form,
        CancellationToken cancellationToken
    )
    {
        var store = new InMemoryDataStore();
        var shelves = new HandwrittenRepositories.Memory<ShelfEntity>(store);
        var books = new HandwrittenRepositories.Memory<BookEntity>(store);

        if (backend == HookBackend.InMemory)
        {
            await SeedAsync(shelves, books, cancellationToken);
        }

        var roots = form.Roots();
        var hook = new FormHook(form, roots);
        var hooks = new SaveHookRegistry().Add(hook);
        IRepositoryCore<ShelfEntity, int> repository = backend switch
        {
            HookBackend.AdoSqlite => new HandwrittenRepositories.Ado<ShelfEntity>(
                new SqlConnectionFactory(ConnectionString),
                hooks
            ),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<ShelfEntity>(store, hooks),
            HookBackend.EfCoreSqlite when _rule == GridForeignKeyRule.Cascade =>
                new HandwrittenRepositories.Ef<ShelfEntity, ShelfContext<GridCascadeRule>>(
                    ConnectionString,
                    hooks
                ),
            HookBackend.EfCoreSqlite => new HandwrittenRepositories.Ef<
                ShelfEntity,
                ShelfContext<GridClientRule>
            >(ConnectionString, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
        };
        Exception? thrown = null;

        try
        {
            await repository.SaveAsync(roots, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            thrown = ex;
        }

        var stored =
            backend == HookBackend.InMemory
                ? Dump(
                    await shelves.GetAllAsync(cancellationToken),
                    await books.GetAllAsync(cancellationToken)
                )
                : Dump(Shelves(), Books());
        return new GraphSaveObservation(thrown, hook.Asked, stored, roots);
    }

    /// <summary>保存先が断った例外か（グラフの検査が断った例外は除く）</summary>
    public static bool IsRefusedByStore(Exception thrown)
    {
        for (var at = thrown; at is not null; at = at.InnerException)
        {
            if (
                at is SqliteException
                || (
                    at is InvalidOperationException
                    && (
                        at.Message.Contains("violates the UNIQUE", StringComparison.Ordinal)
                        || at.Message.Contains("already exists", StringComparison.Ordinal)
                        || at.Message.Contains("circular dependency", StringComparison.Ordinal)
                    )
                )
            )
            {
                return true;
            }
        }

        return false;
    }

    private async Task SeedAsync(
        HandwrittenRepositories.Memory<ShelfEntity> shelves,
        HandwrittenRepositories.Memory<BookEntity> books,
        CancellationToken cancellationToken
    )
    {
        var seed = Parse(_seed);

        foreach (var shelf in seed.Shelves)
        {
            await shelves.InsertAsync(shelf, cancellationToken);
        }

        foreach (var book in seed.Books)
        {
            await books.InsertAsync(book, cancellationToken);
        }
    }

    private static (List<ShelfEntity> Shelves, List<BookEntity> Books) Parse(string rows)
    {
        var (shelves, books) = (new List<ShelfEntity>(), new List<BookEntity>());

        foreach (var row in rows.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var (keys, text) = (row[..row.IndexOf('=')], row[(row.IndexOf('=') + 1)..]);

            if (keys.Split('@') is [var book, var home])
            {
                books.Add(
                    new BookEntity
                    {
                        BookId = Number(book),
                        ShelfId = Number(home),
                        Title = text,
                    }
                );
            }
            else
            {
                var parts = keys.Split('>');
                shelves.Add(
                    new ShelfEntity
                    {
                        ShelfId = Number(parts[0]),
                        BesideId = parts.Length > 1 ? Number(parts[1]) : null,
                        Name = text,
                    }
                );
            }
        }

        return (shelves, books);

        static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    }

    private static string Dump(IEnumerable<ShelfEntity> shelves, IEnumerable<BookEntity> books) =>
        string.Join(
            ' ',
            [
                .. shelves
                    .OrderBy(row => row.ShelfId)
                    .Select(row =>
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{row.ShelfId}{(row.BesideId is { } beside ? $">{beside}" : "")}={row.Name}"
                        )
                    ),
                .. books
                    .OrderBy(row => row.BookId)
                    .Select(row =>
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{row.BookId}@{row.ShelfId}={row.Title}"
                        )
                    ),
            ]
        );

    private List<ShelfEntity> Shelves() =>
        Query(
            "SELECT shelf_id, name, beside_id FROM shelves",
            reader => new ShelfEntity
            {
                ShelfId = reader.GetInt32(0),
                Name = reader.GetString(1),
                BesideId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
            }
        );

    private List<BookEntity> Books() =>
        Query(
            "SELECT book_id, shelf_id, title FROM books",
            reader => new BookEntity
            {
                BookId = reader.GetInt32(0),
                ShelfId = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                Title = reader.GetString(2),
            }
        );

    /// <summary>聞かれた回数を数え、形の手を入れるフック</summary>
    private sealed class FormHook(GraphSaveForm form, ShelfEntity[] roots)
        : ISaveHook<EntityBaseCore>
    {
        public int Asked { get; private set; }

        public Task<SaveHookDecision> BeforeSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            Asked++;
            return Task.FromResult(form.Before?.Invoke(entity, roots) ?? SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            EntityBaseCore entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            form.After?.Invoke(entity, roots);
            return Task.CompletedTask;
        }
    }

    /// <summary>棚と本の文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
    private sealed class ShelfContext<TRule>(DbContextOptions<ShelfContext<TRule>> options)
        : DbContext(options)
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var shelf = HandwrittenRepositories.Plain(modelBuilder.Entity<ShelfEntity>());
            shelf.HasKey(row => row.ShelfId);
            shelf.Property(row => row.ShelfId).ValueGeneratedNever();
            shelf.HasIndex(row => row.Name).IsUnique();
            shelf
                .HasMany(row => row.Books)
                .WithOne(row => row.Shelf)
                .HasForeignKey(row => row.ShelfId)
                .OnDelete(TRule.Behavior);
            shelf
                .HasOne(row => row.Beside)
                .WithMany()
                .HasForeignKey(row => row.BesideId)
                .OnDelete(TRule.Behavior);
            var book = HandwrittenRepositories.Plain(modelBuilder.Entity<BookEntity>());
            book.HasKey(row => row.BookId);
            book.Property(row => row.BookId).ValueGeneratedNever();
        }
    }
}
