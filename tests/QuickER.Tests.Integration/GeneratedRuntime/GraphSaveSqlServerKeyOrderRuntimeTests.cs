using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using QuickER.Runtime;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server で、代替キーを指す行の保存と、孫が別の子を指す 3 段の一括の連鎖の削除を検証するテストクラス</summary>
/// <remarks>
/// SQLite の総当たりが見つけた順の誤りの、いちばん小さい形だけを流す。SQL Server は、同じ行へ連鎖が 2 本届く表と、
/// 自分の表を指す外部キーの ON UPDATE CASCADE を作らせないので、外部キーはどれも NO ACTION にする。
/// </remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.EfCoreSqlServer)]
public sealed class GraphSaveSqlServerKeyOrderRuntimeTests(SqlServerContainerFixture fixture)
{
    /// <summary>既知の失敗</summary>
    private static readonly KnownCaseLedger Ledger = new(
        nameof(GraphSaveSqlServerKeyOrderRuntimeTests),
        [
            // EF Core は、指すのをやめる更新を、指されている値を変える更新より先に並べない
            KnownCaseLedger.Case(
                "loser-before-referrer/EfCore",
                "値を消す行が、指すのをやめる行より先",
                GraphSaveRedesignSlices.EfCore,
                "実際 foreign-key [1=a:- 2=b:a]"
            ),
            // EF Core は、消す行を手元の代替キーで並べるので、保存先の値を指すのをやめる更新より先に消す
            KnownCaseLedger.Case(
                "deleted-after-edit-before-referrer/EfCore",
                "手元で代替キーを変えてから消す行が、保存先の値を指すのをやめる行より先",
                GraphSaveRedesignSlices.EfCore,
                "実際 foreign-key [1=a:- 2=b:a]"
            ),
        ]
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Connection => fixture.ConnectionString;

    [Fact(
        DisplayName = "[SQL Server の保存] 代替キーを作る行・手放す行と、それを指す行を一緒に書いても、並びに依らず書く"
    )]
    public async Task Save_OrdersRowsAroundAlternateKeys()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var problems = new List<string>();

        foreach (
            var (id, seed, rows, stored) in new (
                string,
                string,
                (string Code, string? Reference, RowState State)[],
                string
            )[]
            {
                // 1 が指す値を、後ろの 2 が作る
                (
                    "referrer-before-maker",
                    "(1, 'a', NULL), (2, 'b', NULL)",
                    [("a", "n", RowState.Updated), ("n", null, RowState.Updated)],
                    "1=a:n 2=n:-"
                ),
                // 1 が手放す値を、後ろの 2 がまだ指している
                (
                    "loser-before-referrer",
                    "(1, 'a', NULL), (2, 'b', 'a')",
                    [("x", null, RowState.Updated), ("b", null, RowState.Updated)],
                    "1=x:- 2=b:-"
                ),
                // 1 は手元で値を変えてから消し、保存先の値を、後ろの 2 がまだ指している
                (
                    "deleted-after-edit-before-referrer",
                    "(1, 'a', NULL), (2, 'b', 'a')",
                    [("x", null, RowState.Removed), ("b", null, RowState.Updated)],
                    "2=b:-"
                ),
                // 1 は手元で値を変えてから消し、保存先の値を 2 が取る
                (
                    "taker-before-deleted-after-edit",
                    "(1, 'a', NULL), (2, 'b', NULL)",
                    [("x", null, RowState.Removed), ("a", null, RowState.Updated)],
                    "2=a:-"
                ),
            }
        )
        {
            foreach (
                var (backend, repository) in new (string, IRepositoryCore<CodeEntity, int>)[]
                {
                    ("Ado", new HandwrittenSqlServerRepositories.Ado<CodeEntity>(Connection)),
                    (
                        "EfCore",
                        new HandwrittenSqlServerRepositories.Ef<CodeEntity, CodeContext>(Connection)
                    ),
                }
            )
            {
                await fixture.ResetSchemaAsync(Ct);
                await fixture.ExecuteAsync(
                    "CREATE TABLE code_rows (row_id int NOT NULL PRIMARY KEY, code nvarchar(20) NOT NULL UNIQUE, "
                        + "ref_code nvarchar(20) NULL REFERENCES code_rows (code)); "
                        + $"INSERT INTO code_rows VALUES {seed}",
                    Ct
                );
                await JudgeAsync(
                    $"{id}/{backend}",
                    async () =>
                        (
                            await repository.SaveAsync(
                                rows.Select(
                                        (row, index) =>
                                            new CodeEntity
                                            {
                                                RowId = index + 1,
                                                Code = row.Code,
                                                RefCode = row.Reference,
                                                RowState = row.State,
                                            }
                                    )
                                    .ToList(),
                                cancellationToken: Ct
                            )
                        ).Count,
                    "SELECT CONCAT(row_id, N'=', code, N':', COALESCE(ref_code, N'-')) FROM code_rows ORDER BY row_id",
                    $"2 [{stored}]",
                    problems
                );
            }
        }

        KnownCaseLedger.ThrowIfAny(problems);
    }

    [Fact(
        DisplayName = "[SQL Server の保存] 孫の表が別の子の表を指す注文を、子の表の並びに依らず一括の連鎖で消す"
    )]
    public async Task BulkDelete_RemovesGrandchildrenReferencingSibling()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var problems = new List<string>();
        await DeleteAsync<DeepOrderLinesFirst<DeepShipment>, DeepShipment>(
            "lines-first-saved",
            problems
        );
        await DeleteAsync<
            DeepOrderLinesFirst<DeepShipmentWithExcludedLink>,
            DeepShipmentWithExcludedLink
        >("lines-first-excluded", problems);
        await DeleteAsync<DeepOrderShipmentsFirst<DeepShipment>, DeepShipment>(
            "shipments-first-saved",
            problems
        );
        await DeleteAsync<
            DeepOrderShipmentsFirst<DeepShipmentWithExcludedLink>,
            DeepShipmentWithExcludedLink
        >("shipments-first-excluded", problems);
        KnownCaseLedger.ThrowIfAny(problems);
    }

    private async Task DeleteAsync<TOrder, TShipment>(string id, List<string> problems)
        where TOrder : EntityBaseCore, new()
        where TShipment : DeepShipmentRow, new()
    {
        foreach (
            var (backend, repository) in new (string, IRepositoryCore<TOrder, int>)[]
            {
                ("Ado", new HandwrittenSqlServerRepositories.Ado<TOrder>(Connection)),
                (
                    "EfCore",
                    new HandwrittenSqlServerRepositories.Ef<
                        TOrder,
                        DeepContext<TOrder, TShipment, GridClientRule>
                    >(Connection)
                ),
            }
        )
        {
            await fixture.ResetSchemaAsync(Ct);
            await fixture.ExecuteAsync(
                "CREATE TABLE deep_orders (row_id int NOT NULL PRIMARY KEY); "
                    + "CREATE TABLE deep_lines (row_id int NOT NULL PRIMARY KEY, above_id int NULL REFERENCES deep_orders (row_id)); "
                    + "CREATE TABLE deep_shipments (row_id int NOT NULL PRIMARY KEY, above_id int NULL REFERENCES deep_orders (row_id)); "
                    + "CREATE TABLE deep_details (row_id int NOT NULL PRIMARY KEY, above_id int NULL REFERENCES deep_lines (row_id), "
                    + "link_id int NULL REFERENCES deep_shipments (row_id)); "
                    + "INSERT INTO deep_orders VALUES (1); INSERT INTO deep_lines VALUES (2, 1); "
                    + "INSERT INTO deep_shipments VALUES (3, 1); INSERT INTO deep_details VALUES (4, 2, 3)",
                Ct
            );
            await JudgeAsync(
                $"bulk-{id}/{backend}",
                () => repository.Query().ExecuteDeleteAsync(cascadeDelete: true, Ct),
                "SELECT CONVERT(nvarchar(10), row_id) FROM (SELECT row_id FROM deep_orders UNION ALL SELECT row_id FROM deep_lines "
                    + "UNION ALL SELECT row_id FROM deep_shipments UNION ALL SELECT row_id FROM deep_details) d ORDER BY row_id",
                "4 []",
                problems
            );
        }
    }

    /// <summary>流して、件数か断りの種類と、残った行を期待と比べる</summary>
    private async Task JudgeAsync(
        string id,
        Func<Task<int>> run,
        string rowsSql,
        string expected,
        List<string> problems
    )
    {
        string answer;

        try
        {
            answer = $"{await run()}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = HandwrittenSqlServerRepositories.AnswerOf(ex);
        }

        await using var connection = await fixture.OpenConnectionAsync(Ct);
        await using var command = new SqlCommand(rowsSql, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<string>();

        while (await reader.ReadAsync(Ct))
        {
            rows.Add(reader.GetString(0));
        }

        var actual = $"{answer} [{string.Join(' ', rows)}]";
        using var log = SaveAnswerLog.Open($"key-order-sql-server-{id.Replace('/', '-')}");
        log.Write(() => (id, actual, "", ""));
        Ledger.Run(
            id,
            () => Assert.True(expected == actual, $"期待 {expected}・実際 {actual}"),
            problems
        );
    }
}
