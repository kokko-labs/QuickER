using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：双方向同期のローカルの DB（変更を記録するトリガーつき）への EditModel の保存と受け入れが、記録の無い SQLite と同じ答えになり、
/// 書いた行だけを 1 回ずつ記録する
/// </summary>
/// <remarks>
/// 同期の固定フィクスチャは EditModel を生成しない。手順は生成物と一緒にコンパイルする利用者のコード
/// （<see cref="EditModelSync_UsageSource"/>）に書く。
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>手順の名前と、期待する答え（受け入れの後の行の状態・店の行・記録された変更と、変更の番号の進み）</summary>
    private static IReadOnlyList<(string Hand, string Expected)> EditModelSync_Hands =>
        [
            ("none", "o1=Unchanged l10=Unchanged/居る 店=1:a|10:p,11:q 記録= 番号+0"),
            (
                "update-line",
                "o1=Unchanged l10=Unchanged/居る 店=1:a|10:x,11:q 記録=sync_lines:10 番号+1"
            ),
            (
                "update-both",
                "o1=Unchanged l10=Unchanged/居る 店=1:b|10:x,11:q 記録=sync_lines:10,sync_orders:1 番号+2"
            ),
            ("take-line-out", "o1=Unchanged 店=1:a|11:q 記録=sync_lines:10:削除 番号+1"),
            ("mark-line-removed", "o1=Unchanged 店=1:a|11:q 記録=sync_lines:10:削除 番号+1"),
            (
                "take-line-out-and-save-twice",
                "o1=Unchanged 店=1:a|11:q 記録=sync_lines:10:削除 番号+1"
            ),
            (
                "take-line-out-and-put-back",
                "o1=Unchanged l10=Unchanged/居る 店=1:a|10:p,11:q 記録= 番号+0"
            ),
            (
                "take-line-out-save-and-put-back",
                "o1=Unchanged l10=Unchanged/居る 店=1:a|10:p,11:q 記録=sync_lines:10 番号+2"
            ),
            ("add-line", "o1=Unchanged 店=1:a|10:p,11:q,12:n 記録=sync_lines:12 番号+1"),
            ("add-line-and-discard", "o1=Unchanged 店=1:a|10:p,11:q 記録= 番号+0"),
            (
                "delete-order",
                "店=| 記録=sync_lines:10:削除,sync_lines:11:削除,sync_orders:1:削除 番号+3"
            ),
        ];

    private static IEnumerable<ScenarioRow<CodegenCase>> EditModelSyncLocalSaveRows() =>
        new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
            $"exec-edit-model-sync-local-save{(valueObjects ? "-vo" : "")}",
            null,
            "双方向同期のローカルの DB への EditModel の保存と受け入れは、記録の無い SQLite と同じ行の状態と店になり、"
                + $"書いた行だけを 1 回ずつ記録する（値オブジェクト {valueObjects}）",
            new CodegenCase(
                () => EditModelSync_Diagram(DialectNames.SqlServer),
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateValueObjects = valueObjects,
                    GenerateRepositories = true,
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                    GenerateEfCoreRepositories = false,
                    GenerateSyncSupport = true,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(),
                Compile: true,
                ExtraSources: [EditModelSync_UsageSource()],
                Exec: [EditModelSync_Check(valueObjects)]
            )
        )
        {
            Tag = RowTag.Reason(
                RowTagKind.DocumentedCharacteristic,
                "同期のローカルの DB への EditModel の保存は、同期の固定フィクスチャが EditModel を生成しないので、どの表の軸にも乗らない"
            ),
        });

    /// <summary>注文（行バージョンあり）と明細（行バージョンなし）の図</summary>
    /// <param name="dialect">型の表記の方言（生成は SQL Server・ローカルの DB の DDL は SQLite）</param>
    private static ErDiagram EditModelSync_Diagram(string dialect)
    {
        var (number, text, version) =
            dialect == DialectNames.Sqlite
                ? ("INTEGER", "TEXT", "BLOB")
                : ("int", "nvarchar(20)", "rowversion");
        var orders = new Entity { TableName = "sync_orders" };
        var orderId = MapperDisplay_Column(orders, "order_id", number, key: true);
        MapperDisplay_Column(orders, "name", text);
        MapperDisplay_Column(orders, "row_ver", version, nullable: true);

        var lines = new Entity { TableName = "sync_lines" };
        MapperDisplay_Column(lines, "line_id", number, key: true);
        var lineOrder = MapperDisplay_Column(lines, "order_id", number);
        MapperDisplay_Column(lines, "product", text);

        return new ErDiagram
        {
            TargetDbms = dialect,
            Entities = { orders, lines },
            Relationships = { MapperDisplay_Relationship(orders, orderId, lines, lineOrder) },
        };
    }

    /// <summary>記録の有無の 2 つの DB へ同じ手順を流し、どちらも期待と照合する（記録の無い側は記録の欄を見ない）</summary>
    /// <param name="valueObjects">値オブジェクトを生成した行か（書き出しの名前に使う）</param>
    private static ExecCheck EditModelSync_Check(bool valueObjects) =>
        new(
            "edit-model-sync-local-save",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var tracked in new[] { true, false })
                {
                    using var answers = EditModelAnswers.Open(
                        $"EditModelSync/{(tracked ? "tracked" : "plain")}{(valueObjects ? "-vo" : "")}"
                    );

                    foreach (var (hand, expected) in EditModelSync_Hands)
                    {
                        problems.AddRange(
                            ProbeKit.WithSqlite(
                                assembly,
                                EditModelSync_Diagram(DialectNames.Sqlite),
                                async (services, _) =>
                                {
                                    var actual = await (Task<string>)
                                        ProbeKit.CallStatic(
                                            ProbeKit.Type(
                                                assembly,
                                                "EditModelSyncUsage",
                                                "Sample.Usage"
                                            ),
                                            "RunAsync",
                                            services,
                                            hand,
                                            tracked,
                                            answers?.Recorder(hand) ?? ((_, _, _) => { })
                                        )!;
                                    var wanted = tracked
                                        ? expected
                                        : expected[
                                            ..expected.IndexOf(" 記録=", StringComparison.Ordinal)
                                        ];

                                    return actual == wanted
                                        ? []
                                        : [$"{hand}（記録 {tracked}）: {actual}（期待 {wanted}）"];
                                }
                            )
                        );
                    }
                }

                return problems;
            }
        );

    /// <summary>生成物と一緒にコンパイルする利用者のコード（手順）</summary>
    private static GeneratedFile EditModelSync_UsageSource() =>
        new()
        {
            FileName = "EditModelSyncUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading.Tasks;
                using Microsoft.Extensions.DependencyInjection;
                using Test.Ns;
                using Test.Ns.Repositories.Sqlite;

                namespace Sample.Usage
                {
                    internal static class EditModelSyncUsage
                    {
                        /// <summary>注文 1（明細 10・11）を読み、手順を流して保存と受け入れをし、答えを返す</summary>
                        public static async Task<string> RunAsync(IServiceProvider root, string hand, bool tracked, Action<string, object[], object?> observe)
                        {
                            using var scope = root.CreateScope();
                            var services = scope.ServiceProvider;
                            var orders = services.GetRequiredService<ISyncOrderRepository>();
                            var mapper = new SyncOrderMapper();
                            var seed = mapper.CreateEditModel();
                            seed.BindingOrderId = "1";
                            seed.BindingName = "a";
                            seed.SyncLines.Add(Line("10", "p"));
                            seed.SyncLines.Add(Line("11", "q"));
                            await orders.SaveAsync(mapper.CreateEntity(seed, includeRemoved: true));

                            if (tracked)
                            {
                                await using var connection = services.GetRequiredService<ISqlConnectionFactory>().CreateConnection();
                                await connection.OpenAsync();
                                SyncLocalTracking.Ensure(connection, GeneratedSyncTables.All);
                            }

                            var before = tracked ? await SequenceAsync(services) : 0;
                            var order = mapper.CreateEditModels(await orders.Query().Include(row => row.SyncLines).ToListAsync()).Single();
                            var line = order.SyncLines.Single(row => row.BindingLineId == "10");
                            object[] seen = { order, line };
                            var showsLine = true;
                            observe("始まり", seen, null);

                            switch (hand)
                            {
                                case "none":
                                    break;
                                case "update-line":
                                    line.BindingProduct = "x";
                                    break;
                                case "update-both":
                                    line.BindingProduct = "x";
                                    order.BindingName = "b";
                                    break;
                                case "take-line-out":
                                    order.SyncLines.Remove(line);
                                    showsLine = false;
                                    break;
                                case "mark-line-removed":
                                    line.MarkRemoved();
                                    showsLine = false;
                                    break;
                                case "take-line-out-and-save-twice":
                                    order.SyncLines.Remove(line);
                                    showsLine = false;
                                    await SaveAsync();
                                    break;
                                case "take-line-out-and-put-back":
                                    order.SyncLines.Remove(line);
                                    order.SyncLines.Add(line);
                                    break;
                                case "take-line-out-save-and-put-back":
                                    order.SyncLines.Remove(line);
                                    await SaveAsync();
                                    order.SyncLines.Add(line);
                                    break;
                                case "add-line":
                                    order.SyncLines.Add(Line("12", "n"));
                                    showsLine = false;
                                    break;
                                case "add-line-and-discard":
                                    var added = Line("12", "n");
                                    order.SyncLines.Add(added);
                                    order.SyncLines.Remove(added);
                                    showsLine = false;
                                    break;
                                case "delete-order":
                                    order.MarkRemoved();
                                    break;
                                default:
                                    throw new ArgumentOutOfRangeException(nameof(hand), hand, null);
                            }

                            observe(hand, seen, null);
                            await SaveAsync();

                            var parts = new List<string>();

                            if (hand != "delete-order")
                            {
                                parts.Add($"o1={order.RowState}");

                                if (showsLine)
                                {
                                    parts.Add($"l10={line.RowState}/{(order.SyncLines.Contains(line) ? "居る" : "居ない")}");
                                }
                            }

                            if (hand != "delete-order" && order.HasGraphChanges())
                            {
                                parts.Add("変更が残る");
                            }

                            var storedOrders = mapper.CreateEditModels(await orders.GetAllAsync());
                            var storedLines = new SyncLineMapper().CreateEditModels(await services.GetRequiredService<ISyncLineRepository>().GetAllAsync());
                            parts.Add("店=" + string.Join(",", storedOrders.Select(row => $"{row.BindingOrderId}:{row.BindingName}"))
                                + "|" + string.Join(",", storedLines.OrderBy(row => row.BindingLineId, StringComparer.Ordinal).Select(row => $"{row.BindingLineId}:{row.BindingProduct}")));

                            if (tracked)
                            {
                                parts.Add("記録=" + await RecordedAsync(services));
                                parts.Add($"番号+{await SequenceAsync(services) - before}");
                            }

                            return string.Join(" ", parts);

                            async Task SaveAsync()
                            {
                                var entity = mapper.CreateEntity(order, includeRemoved: true);
                                await orders.SaveAsync(entity);
                                mapper.AcceptSaved(order, entity);
                                observe("保存と受け入れ", seen, entity);
                            }
                        }

                        private static SyncLineEditModel Line(string id, string product)
                        {
                            var line = new SyncLineMapper().CreateEditModel();
                            line.BindingLineId = id;
                            line.BindingOrderId = "1";
                            line.BindingProduct = product;
                            return line;
                        }

                        /// <summary>次の変更の番号</summary>
                        private static async Task<long> SequenceAsync(IServiceProvider services) =>
                            Convert.ToInt64((await ReadAsync(services, "SELECT next_seq FROM quicker_sync_state")).Single()[0], System.Globalization.CultureInfo.InvariantCulture);

                        /// <summary>まだ送っていない行（表・主キー・削除か）</summary>
                        private static async Task<string> RecordedAsync(IServiceProvider services) =>
                            string.Join(",", (await ReadAsync(services, "SELECT table_name, \"key\", deleted FROM quicker_sync_row WHERE dirty = 1 ORDER BY table_name, \"key\""))
                                .Select(row => $"{row[0]}:{row[1]}{(Convert.ToInt64(row[2], System.Globalization.CultureInfo.InvariantCulture) == 1 ? ":削除" : "")}"));

                        private static async Task<List<object[]>> ReadAsync(IServiceProvider services, string sql)
                        {
                            await using var connection = services.GetRequiredService<ISqlConnectionFactory>().CreateConnection();
                            await connection.OpenAsync();
                            await using var command = connection.CreateCommand();
                            command.CommandText = sql;
                            await using var reader = await command.ExecuteReaderAsync();
                            var rows = new List<object[]>();

                            while (await reader.ReadAsync())
                            {
                                var row = new object[reader.FieldCount];
                                reader.GetValues(row);
                                rows.Add(row);
                            }

                            return rows;
                        }
                    }
                }
                """,
        };
}
