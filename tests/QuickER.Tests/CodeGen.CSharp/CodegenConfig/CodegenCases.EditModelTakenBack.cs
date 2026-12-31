using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：新しい親の下へ移してからその親を捨てた保存済みの行の削除が、手で外した行の削除と同じ答え（通る・保存先が断る・競合で断る）になる形
/// </summary>
/// <remarks>
/// <para>
/// 行は、どこからも参照されない・保存の対象にしない表が NO ACTION で参照している・ほかの利用者が先に更新した、の 3 通り。手の 2 通り
/// （手で外す・移して捨てる）と掛けて、QuickER 版の SQLite・インメモリ・EF Core 版の SQLite で流す。インメモリは外部キーを見ないので、
/// 参照されていても通る。版の列を持てるのは SQL Server の型だけなので、列の型は SQL Server の表記で解決し、SQLite の版は手順が自分で進める。
/// QuickER 版の SQLite は版を比べないので、手で外しても移して捨てても通る。
/// </para>
/// <para>
/// 捨てた新しい親の下に足した新しい行を、その行だけを見せる一覧が保存する形も、同じ図で見る（外部キーの NULL 許容 × 書いたか）。
/// 親と一緒に捨てた行なので、どの実装先でも保存は通り、行は書かれない。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>流す実装先</summary>
    private static readonly string[] EditModelTakenBack_Stores = ["Sqlite", "InMemory", "EfCore"];

    private static IEnumerable<ScenarioRow<CodegenCase>> EditModelTakenBackRows() =>
        new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
            $"exec-edit-model-taken-back{(valueObjects ? "-vo" : "")}",
            null,
            "新しい親へ移してから捨てた保存済みの行の削除は、手で外した行の削除と同じ答えになる。保存先が参照を理由に断れば行と変更が残り、参照を外した次の保存で消える。"
                + $"版が古ければ、版を比べる実装先は競合で断る（値オブジェクト {valueObjects}）",
            new CodegenCase(
                EditModelTakenBack_Diagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateValueObjects = valueObjects,
                    GenerateRepositories = true,
                    RepositoryDialects = [DialectNames.Sqlite],
                    GenerateInMemoryRepositories = true,
                    GenerateEfCoreRepositories = true,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(),
                Compile: true,
                ExtraSources: [EditModelTakenBack_UsageSource()],
                Exec:
                [
                    EditModelTakenBack_Check(
                        "edit-model-taken-back-delete",
                        "DeleteAsync",
                        from discarded in new[] { false, true }
                        from row in new[] { "plain", "referenced", "stale" }
                        select ((object[])[discarded, row], EditModelTakenBack_Deleted(row))
                    ),
                    EditModelTakenBack_Check(
                        "edit-model-new-row-below-discarded",
                        "InsertAsync",
                        from nullable in new[] { false, true }
                        from written in new[] { false, true }
                        select (
                            (object[])[nullable, written],
                            (Func<string, string>)(_ => "通る 行=無い")
                        )
                    ),
                ]
            )
        )
        {
            Tag = RowTag.Ledger("editmodel-move-between-parents"),
        });

    /// <summary>保存済みの行の削除の、実装先ごとの期待</summary>
    private static Func<string, string> EditModelTakenBack_Deleted(string row) =>
        store =>
            row switch
            {
                "stale" when store != "Sqlite" => "競合で断る 行=残る 変更=True",
                "referenced" when store != "InMemory" =>
                    "保存先が断る 行=残る 変更=True → 参照を外すと 通る 行=消える 変更=False",
                _ => "通る 行=消える 変更=False",
            };

    /// <summary>orders ← order_lines（必須・版つき）・order_notes（NULL 許容）と、order_lines を NO ACTION で参照する、保存の対象にしない shipments</summary>
    private static ErDiagram EditModelTakenBack_Diagram()
    {
        var orders = new Entity { TableName = "orders" };
        var orderNo = MapperDisplay_Column(orders, "order_no", "int", key: true);
        MapperDisplay_Column(orders, "name", "nvarchar(50)");

        var lines = new Entity { TableName = "order_lines" };
        var lineNo = MapperDisplay_Column(lines, "line_no", "int", key: true);
        var lineOrder = MapperDisplay_Column(lines, "order_no", "int");
        MapperDisplay_Column(lines, "memo", "nvarchar(50)");
        MapperDisplay_Column(lines, "row_ver", "rowversion", nullable: true);

        var notes = new Entity { TableName = "order_notes" };
        MapperDisplay_Column(notes, "note_no", "int", key: true);
        var noteOrder = MapperDisplay_Column(notes, "order_no", "int", nullable: true);

        var shipments = new Entity { TableName = "shipments" };
        MapperDisplay_Column(shipments, "shipment_no", "int", key: true);
        var shipmentLine = MapperDisplay_Column(shipments, "line_no", "int");
        var shipped = MapperDisplay_Relationship(lines, lineNo, shipments, shipmentLine);
        shipped.OnDelete = ForeignKeyReferentialAction.NoAction;
        shipped.ExcludeFromGraphSave = true;

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities = { orders, lines, notes, shipments },
            Relationships =
            {
                MapperDisplay_Relationship(orders, orderNo, lines, lineOrder),
                MapperDisplay_Relationship(orders, orderNo, notes, noteOrder),
                shipped,
            },
        };
    }

    /// <summary>利用者のコードの手順を、実装先 × 形ごとに流して、期待と照合する</summary>
    /// <param name="name">検査の名前</param>
    /// <param name="method">手順</param>
    /// <param name="cases">形（手順の引数）と、実装先ごとの期待</param>
    private static ExecCheck EditModelTakenBack_Check(
        string name,
        string method,
        IEnumerable<(object[] Arguments, Func<string, string> Expected)> cases
    ) =>
        new(
            name,
            assembly =>
                EditModelTakenBack_Stores
                    .SelectMany(store =>
                        ProbeKit
                            .WithSqlite(
                                assembly,
                                EditModelTakenBack_Diagram(),
                                (_, connectionString) =>
                                    EditModelTakenBack_RunAsync(
                                        assembly,
                                        store,
                                        connectionString,
                                        method,
                                        cases
                                    )
                            )
                            .Select(problem => $"{store}: {problem}")
                    )
                    .ToList()
        );

    private static async Task<IEnumerable<string>> EditModelTakenBack_RunAsync(
        Assembly assembly,
        string store,
        string connectionString,
        string method,
        IEnumerable<(object[] Arguments, Func<string, string> Expected)> cases
    )
    {
        using var provider = BaseMember_StoreServices(assembly, store, connectionString)
            .BuildServiceProvider();
        var problems = new List<string>();
        var number = 0;

        foreach (var (arguments, expected) in cases)
        {
            var actual = await (Task<string>)
                ProbeKit.CallStatic(
                    ProbeKit.Type(assembly, "EditModelTakenBackUsage", "Sample.Usage"),
                    method,
                    [
                        provider,
                        store == "InMemory" ? null : (Func<string, Task>)ExecuteAsync,
                        ++number,
                        .. arguments,
                    ]
                )!;

            if (actual != expected(store))
            {
                problems.Add($"{string.Join("/", arguments)}: {actual}（期待 {expected(store)}）");
            }
        }

        return problems;

        async Task ExecuteAsync(string sql)
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
    }

    /// <summary>利用者のコード（手順）</summary>
    private static GeneratedFile EditModelTakenBack_UsageSource() =>
        new()
        {
            FileName = "EditModelTakenBackUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Globalization;
                using System.Linq;
                using System.Threading.Tasks;
                using Microsoft.Extensions.DependencyInjection;
                using Test.Ns;

                namespace Sample.Usage
                {
                    internal static class EditModelTakenBackUsage
                    {
                        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

                        /// <summary>Takes a stored line off its order, by hand or by discarding the new order it was moved to, and saves</summary>
                        public static async Task<string> DeleteAsync(IServiceProvider services, Func<string, Task>? sql, int number, bool discarded, string row)
                        {
                            var (orderNo, lineNo, shipmentNo) = (number * 10, number * 10 + 1, number * 10 + 2);
                            await InsertRowsAsync(services, orderNo, lineNo, row == "referenced" ? shipmentNo : null);

                            if (sql is not null)
                            {
                                await sql($"UPDATE order_lines SET row_ver = X'01' WHERE line_no = {Text(lineNo)}");
                            }

                            var mapper = new OrderMapper();
                            EditModelCollection<OrderEditModel> orders;

                            using (var scope = services.CreateScope())
                            {
                                orders = mapper.CreateEditModels(
                                    (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().Query().Include(order => order.OrderLines).ToListAsync())
                                        .Where(order => mapper.CreateEditModel(order).BindingOrderNo == Text(orderNo)));
                            }

                            var home = orders.Single();
                            var line = home.OrderLines.Single();
                            home.OrderLines.Remove(line);

                            if (discarded)
                            {
                                var fresh = mapper.CreateEditModel();
                                fresh.BindingOrderNo = Text(orderNo + 5);
                                fresh.BindingName = "fresh";
                                orders.Add(fresh);
                                line.BindingOrderNo = Text(orderNo + 5);
                                fresh.OrderLines.Add(line);
                                orders.Remove(fresh);
                            }

                            if (row == "stale")
                            {
                                await UpdateByAnotherUserAsync(services, sql, lineNo);
                            }

                            var answer = await SaveAsync();

                            if (row == "referenced" && !answer.StartsWith("通る", StringComparison.Ordinal))
                            {
                                await sql!($"DELETE FROM shipments WHERE shipment_no = {Text(shipmentNo)}");
                                answer += " → 参照を外すと " + await SaveAsync();
                            }

                            return answer;

                            async Task<string> SaveAsync()
                            {
                                var result = await TryAsync(
                                    services,
                                    () => mapper.CreateEntities(orders, includeRemoved: true),
                                    (scope, entities) => scope.GetRequiredService<IOrderRepository>().SaveAsync(entities),
                                    entities => mapper.AcceptSaved(orders, entities));
                                var stored = (await LinesAsync(services)).Any(item => item.BindingLineNo == Text(lineNo));
                                return $"{result} 行={(stored ? "残る" : "消える")} 変更={orders.HasChanges}";
                            }
                        }

                        /// <summary>Adds a new row below a new order, discards the order, and saves the row through a list that shows only such rows</summary>
                        public static async Task<string> InsertAsync(IServiceProvider services, Func<string, Task>? sql, int number, bool nullable, bool written)
                        {
                            var (orderNo, rowNo) = (number * 10, number * 10 + 1);
                            var orders = new EditModelCollection<OrderEditModel>();
                            var fresh = new OrderMapper().CreateEditModel();
                            fresh.BindingOrderNo = Text(orderNo);
                            fresh.BindingName = "fresh";
                            orders.Add(fresh);
                            string result;
                            IEnumerable<string> parents;

                            if (nullable)
                            {
                                var mapper = new OrderNoteMapper();
                                var note = mapper.CreateEditModel();
                                note.BindingNoteNo = Text(rowNo);
                                note.BindingOrderNo = written ? Text(orderNo) : "";
                                fresh.OrderNotes.Add(note);
                                var shown = new EditModelCollection<OrderNoteEditModel> { note };
                                orders.Remove(fresh);
                                result = await TryAsync(
                                    services,
                                    () => mapper.CreateEntities(shown, includeRemoved: true),
                                    (scope, entities) => scope.GetRequiredService<IOrderNoteRepository>().SaveAsync(entities),
                                    entities => mapper.AcceptSaved(shown, entities));
                                using var scope = services.CreateScope();
                                parents = mapper.CreateEditModels(await scope.ServiceProvider.GetRequiredService<IOrderNoteRepository>().GetAllAsync())
                                    .Where(item => item.BindingNoteNo == Text(rowNo))
                                    .Select(item => item.BindingOrderNo)
                                    .ToList();
                            }
                            else
                            {
                                var mapper = new OrderLineMapper();
                                var line = mapper.CreateEditModel();
                                line.BindingLineNo = Text(rowNo);
                                line.BindingOrderNo = written ? Text(orderNo) : "";
                                line.BindingMemo = "new";
                                fresh.OrderLines.Add(line);
                                var shown = new EditModelCollection<OrderLineEditModel> { line };
                                orders.Remove(fresh);
                                result = await TryAsync(
                                    services,
                                    () => mapper.CreateEntities(shown, includeRemoved: true),
                                    (scope, entities) => scope.GetRequiredService<IOrderLineRepository>().SaveAsync(entities),
                                    entities => mapper.AcceptSaved(shown, entities));
                                parents = (await LinesAsync(services))
                                    .Where(item => item.BindingLineNo == Text(rowNo))
                                    .Select(item => item.BindingOrderNo)
                                    .ToList();
                            }

                            return result + " 行=" + (parents.SingleOrDefault() switch
                            {
                                null => "無い",
                                "" => "親なし",
                                _ => "居ない親を指す",
                            });
                        }

                        /// <summary>Builds, saves and accepts, and says who refused</summary>
                        private static async Task<string> TryAsync<TEntity>(
                            IServiceProvider services,
                            Func<List<TEntity>> build,
                            Func<IServiceProvider, List<TEntity>, Task> save,
                            Action<List<TEntity>> accept)
                        {
                            List<TEntity> entities;

                            try
                            {
                                entities = build();
                            }
                            catch (InvalidOperationException)
                            {
                                return "組み立てが断る";
                            }

                            using var scope = services.CreateScope();

                            try
                            {
                                await save(scope.ServiceProvider, entities);
                            }
                            catch (SaveConflictException)
                            {
                                return "競合で断る";
                            }
                            catch (Exception ex) when (ex.GetBaseException() is System.Data.Common.DbException)
                            {
                                return "保存先が断る";
                            }

                            accept(entities);
                            return "通る";
                        }

                        private static async Task<EditModelCollection<OrderLineEditModel>> LinesAsync(IServiceProvider services)
                        {
                            using var scope = services.CreateScope();
                            return new OrderLineMapper().CreateEditModels(
                                await scope.ServiceProvider.GetRequiredService<IOrderLineRepository>().GetAllAsync());
                        }

                        private static async Task InsertRowsAsync(IServiceProvider services, int orderNo, int lineNo, int? shipmentNo)
                        {
                            using var scope = services.CreateScope();
                            var order = new OrderMapper().CreateEditModel();
                            order.BindingOrderNo = Text(orderNo);
                            order.BindingName = "stored";
                            await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
                                .InsertAsync(new OrderMapper().CreateEntity(order, includeRemoved: false));

                            var line = new OrderLineMapper().CreateEditModel();
                            line.BindingLineNo = Text(lineNo);
                            line.BindingOrderNo = Text(orderNo);
                            line.BindingMemo = "stored";
                            await scope.ServiceProvider.GetRequiredService<IOrderLineRepository>()
                                .InsertAsync(new OrderLineMapper().CreateEntity(line, includeRemoved: false));

                            if (shipmentNo is { } number)
                            {
                                var shipment = new ShipmentMapper().CreateEditModel();
                                shipment.BindingShipmentNo = Text(number);
                                shipment.BindingLineNo = Text(lineNo);
                                await scope.ServiceProvider.GetRequiredService<IShipmentRepository>()
                                    .InsertAsync(new ShipmentMapper().CreateEntity(shipment, includeRemoved: false));
                            }
                        }

                        /// <summary>SQLite does not advance the version by itself, so the other user writes it; the in-memory store advances its own</summary>
                        private static async Task UpdateByAnotherUserAsync(IServiceProvider services, Func<string, Task>? sql, int lineNo)
                        {
                            if (sql is not null)
                            {
                                await sql($"UPDATE order_lines SET memo = 'other', row_ver = X'02' WHERE line_no = {Text(lineNo)}");
                                return;
                            }

                            using var scope = services.CreateScope();
                            var lines = scope.ServiceProvider.GetRequiredService<IOrderLineRepository>();
                            var mapper = new OrderLineMapper();
                            var entity = (await lines.GetAllAsync()).Single(item => mapper.CreateEditModel(item).BindingLineNo == Text(lineNo));
                            var line = mapper.CreateEditModel(entity);
                            line.BindingMemo = "other";
                            mapper.ApplyToEntity(line, entity, includeRemoved: true);
                            await lines.UpdateAsync(entity);
                        }
                    }
                }
                """,
        };
}
