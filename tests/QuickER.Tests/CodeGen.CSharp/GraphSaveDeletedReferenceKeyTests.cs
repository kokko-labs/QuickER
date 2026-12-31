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
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>消す行を指す外部キーが、子の主キーを兼ねる形と代替キーを指す形の答えを、規則・実装先ごとに固定するテストクラス</summary>
/// <remarks>
/// <para>
/// 決まりは 1 本の外部キーの形（<see cref="GraphSaveDeletedReferenceTests"/>）と同じで、指していると分かる道が違う。主キーを兼ねる
/// 外部キーは保存の前後で変わらないので、更新する子は必ず前から指している。代替キーは手元で変えられるので、消す行を指すかは
/// 保存先の値で決まる。
/// </para>
/// <para>
/// 主キーの列は NULL にできないので、規則は <see cref="GridForeignKeyRule.SetNull"/> を除く 2 つにする。Repository は主キーが
/// 1 列の表だけを扱うので、複合の主キーの形は無い。
/// </para>
/// </remarks>
public sealed class GraphSaveDeletedReferenceKeyTests(ITestOutputHelper output)
{
    /// <summary>本 1 を消す保存で、貸出が本 1 を指す形</summary>
    public enum Shape
    {
        /// <summary>主キーで本 1 を指す新しい貸出</summary>
        AddedLoanOfTheBook,

        /// <summary>主キーで本 1 を指す、更新する貸出</summary>
        UpdatedLoanOfTheBook,

        /// <summary>本 1 の代替キーを手元で変えてあり、新しい貸出が保存先の値を指す</summary>
        StoredCode,

        /// <summary>本 1 の代替キーを手元で変えてあり、本 2 が同じ値を作り、新しい貸出がその値を指す</summary>
        CodeOnlyInHand,
    }

    private const string Before = "1:c1 2:c2";

    public static MatrixTheoryData<Shape, string> Cases { get; } =
        new(
            Enum.GetValues<Shape>(),
            [nameof(GridForeignKeyRule.NoAction), nameof(GridForeignKeyRule.Cascade)]
        );

    [Theory(
        DisplayName = "[保存の順] 主キーを兼ねる外部キーと代替キーへの外部キーでも、消す行を新しく指す行だけを書く前に断る"
    )]
    [MemberData(nameof(Cases))]
    public async Task Save_AnswersReferencesToDeletedRows(Shape shape, string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        using var log = SaveAnswerLog.Open($"deleted-reference-key-{shape}-{rule}");
        var problems = new List<string>();

        foreach (var backend in SaveHookGrid.Backends)
        {
            var answer = await SaveAsync(backend, shape, rule);
            log.Write(() => ($"{backend}｜{shape}｜{rule}", answer, "", ""));
            output.WriteLine($"{backend}: {answer}");
            var expected = Expected(backend, shape, rule);

            if (answer != expected)
            {
                problems.Add($"{backend}-{shape}-{rule}：期待 {expected}・実際 {answer}");
            }
        }

        problems.Should().BeEmpty();
    }

    private static string Expected(HookBackend backend, Shape shape, GridForeignKeyRule rule) =>
        shape switch
        {
            Shape.AddedLoanOfTheBook or Shape.StoredCode => backend == HookBackend.Remote
                ? $"remote-500 [{Before} | ]"
                : $"{GridDatabase.RefusedReference} [{Before} | ]",
            Shape.CodeOnlyInHand => $"{GridSave.Accepted} [2:cx | 2!@cx]",
            Shape.UpdatedLoanOfTheBook when backend == HookBackend.InMemory =>
                $"{GridSave.Accepted} [2:c2 | 1!]",
            Shape.UpdatedLoanOfTheBook when rule == GridForeignKeyRule.Cascade =>
                $"{GridSave.Accepted} [2:c2 | ]",
            Shape.UpdatedLoanOfTheBook =>
                $"{(backend == HookBackend.Remote ? "remote-500" : "foreign-key")} [{Before} | 1]",
            _ => throw new InvalidOperationException($"知らない形 {shape}"),
        };

    private static async Task<string> SaveAsync(
        HookBackend backend,
        Shape shape,
        GridForeignKeyRule rule
    )
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var database = new Database(rule, Stored(shape));
        var memory = new HandwrittenRepositories.Memory<ShelfEntity>(new InMemoryDataStore());
        await memory.SaveAsync(Stored(shape), cancellationToken: cancellationToken);
        var root = Root(shape);
        string answer;

        try
        {
            await (
                backend switch
                {
                    HookBackend.AdoSqlite => database.Ado().SaveAsync(root),
                    HookBackend.InMemory => memory.SaveAsync(root),
                    HookBackend.EfCoreSqlite => database.Ef().SaveAsync(root),
                    HookBackend.Remote => HandwrittenRemote.SaveAsync(
                        database.Ado(),
                        [root],
                        cancellationToken
                    ),
                    _ => throw new InvalidOperationException($"流さない実装先 {backend}"),
                }
            );
            answer = GridSave.Accepted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = Database.Answer(ex);
        }

        var shelf =
            backend == HookBackend.InMemory
                ? (
                    await memory
                        .Query()
                        .Include(row => row.Books)
                        .Include(row => row.Loans)
                        .ToListAsync(cancellationToken)
                ).Single()
                : database.Shelf();
        return $"{answer} [{Dump(shelf)}]";
    }

    /// <summary>保存の前の棚（新しい行として書く形）</summary>
    private static ShelfEntity Stored(Shape shape) =>
        new()
        {
            ShelfId = 1,
            RowState = RowState.Added,
            Books = [Book(1, "c1", RowState.Added), Book(2, "c2", RowState.Added)],
            Loans = shape == Shape.UpdatedLoanOfTheBook ? [Loan(1, "", null, RowState.Added)] : [],
        };

    /// <summary>本 1 を消し、貸出を 1 つ書く棚</summary>
    private static ShelfEntity Root(Shape shape) =>
        new()
        {
            ShelfId = 1,
            Loans =
            [
                shape switch
                {
                    Shape.AddedLoanOfTheBook => Loan(1, "written", null, RowState.Added),
                    Shape.UpdatedLoanOfTheBook => Loan(1, "written", null, RowState.Updated),
                    Shape.StoredCode => Loan(2, "written", "c1", RowState.Added),
                    Shape.CodeOnlyInHand => Loan(2, "written", "cx", RowState.Added),
                    _ => throw new InvalidOperationException($"知らない形 {shape}"),
                },
            ],
            Books =
            [
                Book(
                    1,
                    shape is Shape.StoredCode or Shape.CodeOnlyInHand ? "cx" : "c1",
                    RowState.Removed
                ),
                shape == Shape.CodeOnlyInHand
                    ? Book(2, "cx", RowState.Updated)
                    : Book(2, "c2", RowState.Unchanged),
            ],
        };

    private static BookEntity Book(int id, string code, RowState state) =>
        new()
        {
            BookId = id,
            ShelfId = 1,
            Code = code,
            RowState = state,
        };

    private static LoanEntity Loan(int book, string text, string? code, RowState state) =>
        new()
        {
            BookId = book,
            ShelfId = 1,
            Text = text,
            BookCode = code,
            RowState = state,
        };

    private static string Dump(ShelfEntity shelf) =>
        string.Join(
            ' ',
            shelf.Books.OrderBy(row => row.BookId).Select(row => $"{row.BookId}:{row.Code}")
        )
        + " | "
        + string.Join(
            ' ',
            shelf
                .Loans.OrderBy(row => row.BookId)
                .Select(row =>
                    $"{row.BookId}"
                    + (row.Text.Length == 0 ? "" : "!")
                    + (row.BookCode is null ? "" : $"@{row.BookCode}")
                )
        );

    /// <summary>本と貸出を持つ棚（保存する根）</summary>
    [Table("shelves")]
    private sealed class ShelfEntity : EntityBaseCore
    {
        [Key]
        [Column("shelf_id")]
        public int ShelfId { get; set; }

        [NavigationReference("shelves", "shelf_id", "loans", "shelf_id", true, true, false)]
        public List<LoanEntity> Loans { get; set; } = [];

        [NavigationReference("shelves", "shelf_id", "books", "shelf_id", true, true, false)]
        public List<BookEntity> Books { get; set; } = [];
    }

    /// <summary>本（一意な符号を持つ）</summary>
    [Table("books")]
    [UniqueConstraint("Code", Name = "UQ_books_code")]
    private sealed class BookEntity : EntityBaseCore
    {
        [Key]
        [Column("book_id")]
        public int BookId { get; set; }

        [Column("shelf_id")]
        public int ShelfId { get; set; }

        [Column("code")]
        public string Code { get; set; } = "";
    }

    /// <summary>貸出（主キーが本への外部キーを兼ね、本の符号も指せる）</summary>
    [Table("loans")]
    private sealed class LoanEntity : EntityBaseCore
    {
        [Key]
        [Column("book_id")]
        public int BookId { get; set; }

        [Column("shelf_id")]
        public int ShelfId { get; set; }

        [Column("body")]
        public string Text { get; set; } = "";

        [Column("book_code")]
        public string? BookCode { get; set; }

        [NavigationReference("books", "book_id", "loans", "book_id", false, false, true)]
        public BookEntity? Book { get; set; }

        [NavigationReference("books", "code", "loans", "book_code", false, false, true)]
        public BookEntity? CodedBook { get; set; }
    }

    private sealed class Database : GridDatabase
    {
        private readonly bool _cascades;

        public Database(GridForeignKeyRule rule, ShelfEntity stored)
            : base(
                "CREATE TABLE shelves (shelf_id INTEGER PRIMARY KEY); "
                    + "CREATE TABLE books (book_id INTEGER PRIMARY KEY, shelf_id INTEGER NOT NULL REFERENCES shelves (shelf_id), "
                    + "code TEXT NOT NULL UNIQUE); "
                    + $"CREATE TABLE loans (book_id INTEGER PRIMARY KEY REFERENCES books (book_id) {GridForeignKeyRules.ActionOf(rule)}, "
                    + "shelf_id INTEGER NOT NULL REFERENCES shelves (shelf_id), body TEXT NOT NULL, "
                    + "book_code TEXT REFERENCES books (code))"
            )
        {
            _cascades = rule == GridForeignKeyRule.Cascade;
            Execute("INSERT INTO shelves VALUES (1)");

            foreach (var book in stored.Books)
            {
                Execute($"INSERT INTO books VALUES ({book.BookId}, 1, '{book.Code}')");
            }

            foreach (var loan in stored.Loans)
            {
                Execute($"INSERT INTO loans VALUES ({loan.BookId}, 1, '', NULL)");
            }
        }

        public HandwrittenRepositories.Ado<ShelfEntity> Ado() =>
            new(new SqlConnectionFactory(ConnectionString));

        public IRepositoryCore<ShelfEntity, int> Ef() =>
            _cascades
                ? new HandwrittenRepositories.Ef<ShelfEntity, ShelfContext<GridCascadeRule>>(
                    ConnectionString
                )
                : new HandwrittenRepositories.Ef<ShelfEntity, ShelfContext<GridClientRule>>(
                    ConnectionString
                );

        /// <summary>残った行</summary>
        public ShelfEntity Shelf() =>
            new()
            {
                Books = Query(
                    "SELECT book_id, code FROM books",
                    reader => Book(reader.GetInt32(0), reader.GetString(1), RowState.Unchanged)
                ),
                Loans = Query(
                    "SELECT book_id, body, book_code FROM loans",
                    reader =>
                        Loan(
                            reader.GetInt32(0),
                            reader.GetString(1),
                            reader.IsDBNull(2) ? null : reader.GetString(2),
                            RowState.Unchanged
                        )
                ),
            };

        public static string Answer(Exception thrown) =>
            thrown switch
            {
                SaveConflictException conflict => $"conflict-{conflict.Reason}",
                RemoteRepositoryException remote => $"remote-{(int?)remote.StatusCode}",
                _ => AnswerOf(thrown),
            };
    }

    /// <summary>表の文脈（モデルは文脈の型ごとに控えられるので、設定ごとに型を分ける）</summary>
    private sealed class ShelfContext<TRule>(DbContextOptions<ShelfContext<TRule>> options)
        : DbContext(options)
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var shelf = HandwrittenRepositories.Plain(modelBuilder.Entity<ShelfEntity>());
            shelf.HasKey(row => row.ShelfId);
            shelf
                .HasMany(row => row.Books)
                .WithOne()
                .HasForeignKey(row => row.ShelfId)
                .OnDelete(DeleteBehavior.ClientNoAction);
            shelf
                .HasMany(row => row.Loans)
                .WithOne()
                .HasForeignKey(row => row.ShelfId)
                .OnDelete(DeleteBehavior.ClientNoAction);
            var book = HandwrittenRepositories.Plain(modelBuilder.Entity<BookEntity>());
            book.HasKey(row => row.BookId);
            book.Property(row => row.BookId).ValueGeneratedNever();
            var loan = HandwrittenRepositories.Plain(modelBuilder.Entity<LoanEntity>());
            loan.HasKey(row => row.BookId);
            loan.Property(row => row.BookId).ValueGeneratedNever();
            loan.HasOne(row => row.Book)
                .WithMany()
                .HasForeignKey(row => row.BookId)
                .OnDelete(TRule.Behavior);
            loan.HasOne(row => row.CodedBook)
                .WithMany()
                .HasForeignKey(row => row.BookCode)
                .HasPrincipalKey(row => row.Code)
                .OnDelete(DeleteBehavior.ClientNoAction);
        }
    }
}
