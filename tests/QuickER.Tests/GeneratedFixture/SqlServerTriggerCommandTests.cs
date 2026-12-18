using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;
using Cf = QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// トリガーのある表への EF Core の書き込みのコマンドの形の表（単体の表の台帳の <c>table:SqlServerTriggerCommands</c>）を検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 各行は、生成物のままの <c>QuickErDbContext</c>（ConcurrencyFixture・行バージョンの列を持つ表 gadgets）へプロバイダを付けて書き込みを流し、
/// 接続を開かずにコマンドを止める記録役が、DB へ送るはずだったコマンドの本文を読む（DB は使わない）。記録役は DB の代わりに、
/// トリガーの文まで数えた行数（<see cref="ReportedRows"/>）を返し、行数の出力パラメータがあれば文そのものの行数（<see cref="OwnRows"/>）を入れる。
/// </para>
/// <para>
/// SQL Server では、生成 DbContext が全部の表を <c>UseSqlOutputClause(false)</c> にするので、SaveChanges は DB が作った値（行バージョン）を
/// <c>OUTPUT</c> でなく書き込みの後の SELECT で読み戻す。<c>OUTPUT</c> は、有効なトリガーのある表で SQL Server が断る（Msg 334）。
/// <c>ExecuteDelete</c> と <c>ExecuteUpdate</c> は、生成の DI 登録が足す <c>SqlServerRowCountInterceptor</c> が文の後ろで <c>@@ROWCOUNT</c> を
/// 出力パラメータへ取り、返す行数を文そのものの行数へ差し替える（トリガーの文の行数を数えない）。
/// ほかのプロバイダ・SaveChanges・生 SQL のコマンドは変えない。インターセプターを足さずに生成 DbContext だけを使うと、行数は差し替わらない。
/// </para>
/// <para>
/// トリガーのある実 DB で結果がそろうこと（版・競合・行数）は、実装先どうしの一致のトリガーの世界の水準が確かめる。この表はその手前の、
/// 文の形と行数の差し替えを DB なしで固定する。
/// </para>
/// </remarks>
public sealed class SqlServerTriggerCommandTests
{
    /// <summary>記録役が DB の代わりに返す、トリガーの文まで数えた行数</summary>
    private const int ReportedRows = 3;

    /// <summary>記録役が行数の出力パラメータへ入れる、文そのものの行数</summary>
    private const int OwnRows = 1;

    /// <summary>行数を取る文（インターセプターが ExecuteDelete・ExecuteUpdate の後ろへ足す）</summary>
    private const string RowCountCapture = "\nSET @quicker_row_count = @@ROWCOUNT;";

    /// <summary>行の入力</summary>
    /// <param name="Provider">DbContext に付けるプロバイダ</param>
    /// <param name="AddsRowCountInterceptor">生成の DI 登録と同じく行数のインターセプターを足すか（偽は生成 DbContext だけ）</param>
    /// <param name="FillsOwnRows">記録役が行数の出力パラメータへ文そのものの行数を入れるか（偽は値の無い出力パラメータ）</param>
    /// <param name="Act">DbContext への書き込み（返す行数。SaveChanges は null）</param>
    /// <param name="ExpectedRows">書き込みが返す行数（null は見ない）</param>
    /// <param name="Contains">記録したコマンドの本文が含む断片</param>
    /// <param name="Excludes">記録したコマンドの本文が含まない断片</param>
    public sealed record TriggerCommandCase(
        CommandProvider Provider,
        bool AddsRowCountInterceptor,
        bool FillsOwnRows,
        Func<Cf.QuickErDbContext, CancellationToken, Task<int?>> Act,
        int? ExpectedRows,
        IReadOnlyList<string> Contains,
        IReadOnlyList<string> Excludes
    );

    /// <summary>DbContext に付けるプロバイダ</summary>
    public enum CommandProvider
    {
        /// <summary>SQL Server</summary>
        SqlServer,

        /// <summary>SQLite（SQL Server でないプロバイダの代表）</summary>
        Sqlite,
    }

    /// <summary>表の行</summary>
    internal static ScenarioTable<TriggerCommandCase> Table { get; } =
        new(EngineIds.GeneratedRuntime, Rows());

    /// <summary>札の対象の表の Id と札（減るだけの写しと照合する＝<see cref="RowBaselineTables"/>）</summary>
    internal static IReadOnlyList<BaselineEntry> BaselineEntries =>
        [.. Table.Select(row => new BaselineEntry(row.Id, row.Tag))];

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => Table.Ids();

    private static IReadOnlyList<ScenarioRow<TriggerCommandCase>> Rows() =>
        [
            // ---- SaveChanges：SQL Server は OUTPUT を使わず、書き込みの後の SELECT で版を読み戻す ----
            new(
                "save-insert-versioned-sqlserver-reads-version-by-select",
                null,
                "SQL Server の行バージョンの表への挿入は、OUTPUT を使わず、挿入の後の SELECT で版を読み戻す（行数のインターセプターは触らない）",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    InsertGadget,
                    null,
                    ["INSERT INTO [gadgets]", "SELECT [row_ver]", "@@ROWCOUNT = 1"],
                    ["OUTPUT", "@quicker_row_count"]
                )
            ),
            new(
                "save-update-versioned-sqlserver-reads-version-by-select",
                null,
                "SQL Server の行バージョンの表の更新は、OUTPUT を使わず、更新の後の SELECT で新しい版を読み戻す（行数のインターセプターは触らない）",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    UpdateGadget,
                    null,
                    ["UPDATE [gadgets]", "SELECT [row_ver]", "@@ROWCOUNT = 1"],
                    ["OUTPUT", "@quicker_row_count"]
                )
            ),
            // ---- ExecuteDelete・ExecuteUpdate：SQL Server は文そのものの行数を返す ----
            new(
                "execute-delete-sqlserver-returns-own-row-count",
                null,
                "SQL Server の ExecuteDelete は、文の後ろで @@ROWCOUNT を出力パラメータへ取り、トリガーの文を数えない文そのものの行数を返す",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    DeleteGadgets,
                    OwnRows,
                    ["DELETE FROM [g]", ";" + RowCountCapture],
                    []
                )
            ),
            new(
                "execute-update-sqlserver-returns-own-row-count",
                null,
                "SQL Server の ExecuteUpdate は、文の後ろで @@ROWCOUNT を出力パラメータへ取り、トリガーの文を数えない文そのものの行数を返す",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    UpdateGadgetNames,
                    OwnRows,
                    ["UPDATE [g]", ";" + RowCountCapture],
                    []
                )
            ),
            new(
                "execute-delete-sqlserver-without-value-keeps-reported-count",
                null,
                "行数の出力パラメータに値が無い（ほかのインターセプターがコマンドを止めた）ときは、報告された行数をそのまま返す",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: false,
                    DeleteGadgets,
                    ReportedRows,
                    [RowCountCapture],
                    []
                )
            ),
            new(
                "execute-delete-sqlserver-dbcontext-only-keeps-reported-count",
                null,
                "生成 DbContext だけ（インターセプターを足さない）では、ExecuteDelete の文も行数も変わらない（docs の注意の形）",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: false,
                    FillsOwnRows: true,
                    DeleteGadgets,
                    ReportedRows,
                    ["DELETE FROM [g]"],
                    ["@quicker_row_count"]
                )
            ),
            new(
                "execute-sql-sqlserver-is-left-alone",
                null,
                "生 SQL（ExecuteSql）は呼び出し側の文なので、SQL Server でも文も行数も変えない",
                new TriggerCommandCase(
                    CommandProvider.SqlServer,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    DeleteGadgetsBySql,
                    ReportedRows,
                    ["DELETE FROM [gadgets]"],
                    ["@quicker_row_count"]
                )
            ),
            // ---- ほかのプロバイダは変えない ----
            new(
                "save-insert-versioned-sqlite-is-left-alone",
                null,
                "SQLite の挿入は RETURNING のまま（OUTPUT の止め方は SQL Server のプロバイダにだけ掛ける）",
                new TriggerCommandCase(
                    CommandProvider.Sqlite,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    InsertGadget,
                    null,
                    ["INSERT INTO \"gadgets\"", "RETURNING"],
                    ["@@ROWCOUNT"]
                )
            ),
            new(
                "execute-delete-sqlite-is-left-alone",
                null,
                "SQLite の ExecuteDelete は、行数のインターセプターを足しても文も行数も変わらない",
                new TriggerCommandCase(
                    CommandProvider.Sqlite,
                    AddsRowCountInterceptor: true,
                    FillsOwnRows: true,
                    DeleteGadgets,
                    ReportedRows,
                    ["DELETE FROM \"gadgets\""],
                    ["@quicker_row_count", "@@ROWCOUNT"]
                )
            ),
        ];

    [Theory(
        DisplayName = "トリガーのある表への EF Core の書き込みのコマンドの形の表：SQL Server は OUTPUT を使わず ExecuteDelete・ExecuteUpdate は文そのものの行数を返し、ほかは変えない"
    )]
    [MemberData(nameof(Ids))]
    public async Task Command_HasExpectedShape(string id)
    {
        var row = Table[id].Input;
        var recorder = new CommandRecorder(row.FillsOwnRows);
        await using var context = new Cf.QuickErDbContext(OptionsFor(row, recorder));

        // 記録役は接続を開かないので、複数の文の保存が張るトランザクションを張らせない（コマンドの本文は変わらない）
        context.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;

        int? rows = null;

        try
        {
            rows = await row.Act(context, TestContext.Current.CancellationToken);
        }
        catch (DbUpdateException)
        {
            // 記録役は空の結果を返すので、保存は行数の照合で失敗してよい（見るのは記録したコマンドの本文だけ）
        }

        var text = string.Join("\n", recorder.CommandTexts);
        text.Should().NotBeEmpty($"{id}：コマンドが記録役へ届く");

        foreach (var fragment in row.Contains)
        {
            text.Should().Contain(fragment, $"{id}：本文\n{text}");
        }

        foreach (var fragment in row.Excludes)
        {
            text.Should().NotContain(fragment, $"{id}：本文\n{text}");
        }

        if (row.ExpectedRows is { } expected)
        {
            rows.Should().Be(expected, $"{id}：返す行数");
        }
    }

    /// <summary>新しい gadget を挿入する</summary>
    private static async Task<int?> InsertGadget(Cf.QuickErDbContext context, CancellationToken ct)
    {
        context.Gadgets.Add(
            new Cf.GadgetEntity
            {
                GadgetId = Cf.GadgetIdValue.Create(1),
                Name = Cf.NameValue.Create("a"),
            }
        );

        await context.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>読んだ gadget の名前を変えて保存する（版は読んだときの値）</summary>
    private static async Task<int?> UpdateGadget(Cf.QuickErDbContext context, CancellationToken ct)
    {
        var gadget = new Cf.GadgetEntity
        {
            GadgetId = Cf.GadgetIdValue.Create(1),
            Name = Cf.NameValue.Create("a"),
            RowVer = Cf.RowVerValue.Create(new byte[8]),
        };
        context.Gadgets.Attach(gadget);
        gadget.Name = Cf.NameValue.Create("b");

        await context.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>gadget を ExecuteDelete で全部消す</summary>
    private static async Task<int?> DeleteGadgets(
        Cf.QuickErDbContext context,
        CancellationToken ct
    ) => await context.Gadgets.ExecuteDeleteAsync(ct);

    /// <summary>gadget の名前を ExecuteUpdate で全部書き換える</summary>
    private static async Task<int?> UpdateGadgetNames(
        Cf.QuickErDbContext context,
        CancellationToken ct
    ) =>
        await context.Gadgets.ExecuteUpdateAsync(
            setters => setters.SetProperty(gadget => gadget.Name, Cf.NameValue.Create("b")),
            ct
        );

    /// <summary>gadget を生 SQL で全部消す</summary>
    private static async Task<int?> DeleteGadgetsBySql(
        Cf.QuickErDbContext context,
        CancellationToken ct
    ) => await context.Database.ExecuteSqlRawAsync("DELETE FROM [gadgets]", ct);

    /// <summary>プロバイダとインターセプターと記録役を付けたオプション（接続は開かない）</summary>
    private static DbContextOptions<Cf.QuickErDbContext> OptionsFor(
        TriggerCommandCase row,
        CommandRecorder recorder
    )
    {
        var builder = new DbContextOptionsBuilder<Cf.QuickErDbContext>();
        _ = row.Provider switch
        {
            CommandProvider.SqlServer => builder
                .UseSqlServer("Server=localhost;Database=unused;Trusted_Connection=True")
                .IgnoreServiceProviderCacheLimit(),
            CommandProvider.Sqlite => builder
                .UseSqlite("Data Source=:memory:")
                .IgnoreServiceProviderCacheLimit(),
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Provider, null),
        };

        // 記録役は最後に足す（インターセプターが足した文と出力パラメータを読む）
        if (row.AddsRowCountInterceptor)
        {
            builder.AddInterceptors(Cf.SqlServerRowCountInterceptor.Instance);
        }

        return builder.AddInterceptors(recorder).Options;
    }

    /// <summary>接続を開かずに、コマンドを実行せずに止めて本文を記録し、DB の代わりに行数を返す記録役</summary>
    /// <param name="fillsOwnRows">行数の出力パラメータへ文そのものの行数を入れるか</param>
    private sealed class CommandRecorder(bool fillsOwnRows)
        : DbCommandInterceptor,
            IDbConnectionInterceptor
    {
        private readonly List<string> _commandTexts = [];

        /// <summary>止めたコマンドの本文（届いた順）</summary>
        public IReadOnlyList<string> CommandTexts => _commandTexts;

        public InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result
        ) => InterceptionResult.Suppress();

        public ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult.Suppress());

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            _commandTexts.Add(command.CommandText);
            return ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(
                    new DataTable().CreateDataReader()
                )
            );
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            _commandTexts.Add(command.CommandText);

            // DB の代わり：行数の出力パラメータには文そのものの行数、戻り値にはトリガーの文まで数えた行数
            if (
                fillsOwnRows
                && command.Parameters.Contains(
                    Cf.SqlServerRowCountInterceptor.RowCountParameterName
                )
            )
            {
                command.Parameters[Cf.SqlServerRowCountInterceptor.RowCountParameterName].Value =
                    OwnRows;
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(ReportedRows));
        }
    }
}
