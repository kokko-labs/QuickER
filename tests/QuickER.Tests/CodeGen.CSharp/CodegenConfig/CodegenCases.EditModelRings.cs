using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：自己参照の表の EditModel の輪（行が自分の下に来る形）と、2 段以上の親参照の、固定フィクスチャで作れない形
/// </summary>
/// <remarks>
/// <para>
/// 固定フィクスチャに無いのは、1 対 1 の自己参照（<c>pals</c>）・利用者の partial が足した子（<c>nodes</c> の <c>Companion</c> と
/// <c>pals</c> の <c>Extras</c>）・同じ表への 2 本の外部キー（<c>lines</c>）。1 対多の自己参照の軸の全部は、値オブジェクトありの固定フィクスチャで
/// EditModel の表 <c>EditModelScenarioTests</c> の em-ring の行が見る。
/// </para>
/// <para>
/// 手順は生成物と一緒にコンパイルする利用者のコード（<see cref="EditModelRing_UsageSource"/>）に書く。値の書き込みは画面の入力の
/// プロパティ（<c>Binding…</c>）だけを使うので、同じ手順が値オブジェクトの有無の両方でコンパイルできる。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> EditModelRingRows() =>
        new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
            $"exec-edit-model-rings{(valueObjects ? "-vo" : "")}",
            null,
            "EditModel の輪：1 対 1 の自己参照の輪は木で止まるように読み、行を自分の下へ入れる代入は断る（足した子を通る形も）。"
                + "輪の行の読み込みと保存の往復、2 本の外部キーで届いた同じ親の親の親の補いと、同じ親の 2 つの一覧の間の移動は、どの実装先でも同じ答えになる"
                + $"（値オブジェクト {valueObjects}）",
            new CodegenCase(
                EditModelRing_Diagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateValueObjects = valueObjects,
                    GenerateRepositories = true,
                    RepositoryDialects = [DialectNames.Sqlite],
                    GenerateInMemoryRepositories = true,
                    GenerateEfCoreRepositories = true,
                },
                DialectNames.Sqlite,
                DiagnosticExpectation.Contains(),
                Compile: true,
                ExtraSources: [EditModelRing_UsageSource(), EditModelLink_UsageSource()],
                // 足した子を使う手順は最後：足した子が 1 つでも登録されると、「どこにも入っていない行」の近道が使われなくなる
                Exec:
                [
                    EditModelRing_Check("edit-model-ring-single-load", "SingleLoad"),
                    EditModelRing_Check("edit-model-ring-single-refuse", "SingleRefuse"),
                    EditModelRing_Check("edit-model-ring-single-swap", "SingleSwap"),
                    EditModelRing_Check("edit-model-two-lists-of-one-parent", "TwoLists"),
                    EditModelRing_StoresAgree(),
                    EditModelLink_Check(valueObjects),
                    EditModelRing_Check("edit-model-ring-extra-children", "ExtraChildren"),
                    EditModelRing_Check(
                        "edit-model-ring-extra-children-read-inside",
                        "ExtraChildrenReadInside"
                    ),
                ]
            )
        ));

    /// <summary>
    /// 1 対 1 の自己参照（pals）・1 対多の自己参照（nodes）・同じ表への 2 本の外部キー（lines → orders → customers）の図
    /// </summary>
    private static ErDiagram EditModelRing_Diagram()
    {
        var pals = new Entity { TableName = "pals" };
        var palId = MapperDisplay_Column(pals, "pal_no", "INTEGER", key: true);
        MapperDisplay_Column(pals, "name", "TEXT");
        var palSenior = MapperDisplay_Column(pals, "senior_no", "INTEGER", nullable: true);
        var palLink = MapperDisplay_Relationship(pals, palId, pals, palSenior);
        palLink.Type = RelationshipType.OneToOne;

        var nodes = new Entity { TableName = "nodes" };
        var nodeId = MapperDisplay_Column(nodes, "node_no", "INTEGER", key: true);
        MapperDisplay_Column(nodes, "name", "TEXT");
        var nodeParent = MapperDisplay_Column(nodes, "parent_no", "INTEGER", nullable: true);

        var customers = new Entity { TableName = "customers" };
        var customerId = MapperDisplay_Column(customers, "customer_no", "INTEGER", key: true);
        MapperDisplay_Column(customers, "name", "TEXT");

        var orders = new Entity { TableName = "orders" };
        var orderId = MapperDisplay_Column(orders, "order_no", "INTEGER", key: true);
        var orderCustomer = MapperDisplay_Column(orders, "customer_no", "INTEGER");

        var lines = new Entity { TableName = "lines" };
        MapperDisplay_Column(lines, "line_no", "INTEGER", key: true);
        var lineOrder = MapperDisplay_Column(lines, "order_id", "INTEGER");
        var lineSource = MapperDisplay_Column(lines, "source_order_id", "INTEGER");

        return new ErDiagram
        {
            TargetDbms = DialectNames.Sqlite,
            Entities = { pals, nodes, customers, orders, lines },
            Relationships =
            {
                palLink,
                MapperDisplay_Relationship(nodes, nodeId, nodes, nodeParent),
                MapperDisplay_Relationship(customers, customerId, orders, orderCustomer),
                MapperDisplay_Relationship(orders, orderId, lines, lineOrder),
                MapperDisplay_Relationship(orders, orderId, lines, lineSource),
            },
        };
    }

    /// <summary>利用者のコードの手順を呼び、返った問題をそのまま問題にする</summary>
    private static ExecCheck EditModelRing_Check(string name, string method) =>
        new(name, assembly => (IEnumerable<string>)EditModelRing_Call(assembly, method)!);

    private static object? EditModelRing_Call(
        Assembly assembly,
        string method,
        params object?[] arguments
    ) =>
        ProbeKit.CallStatic(
            ProbeKit.Type(assembly, "EditModelRingUsage", "Sample.Usage"),
            method,
            arguments
        );

    /// <summary>実装先（QuickER 版の SQLite・インメモリ・EF Core 版の SQLite）ごとに、輪の行の往復と 2 段の親参照の読み込みを流す</summary>
    private static ExecCheck EditModelRing_StoresAgree() =>
        new(
            "edit-model-ring-stores-agree",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var store in new[] { "Sqlite", "InMemory", "EfCore" })
                {
                    var found = ProbeKit.WithSqlite(
                        assembly,
                        EditModelRing_Diagram(),
                        async (_, connectionString) =>
                        {
                            using var provider = BaseMember_StoreServices(
                                    assembly,
                                    store,
                                    connectionString
                                )
                                .BuildServiceProvider();
                            using var scope = provider.CreateScope();

                            return await (Task<List<string>>)
                                EditModelRing_Call(assembly, "RunStore", scope.ServiceProvider)!;
                        }
                    );
                    problems.AddRange(found.Select(problem => $"{store}: {problem}"));
                }

                return problems;
            }
        );

    /// <summary>生成物と一緒にコンパイルする利用者のコード（足した子を持つ partial と、手順）</summary>
    private static GeneratedFile EditModelRing_UsageSource() =>
        new()
        {
            FileName = "EditModelRingUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading.Tasks;
                using Microsoft.Extensions.DependencyInjection;
                using Test.Ns;

                namespace Test.Ns
                {
                    public partial class NodeEditModel
                    {
                        internal NodeEditModel? Companion { get; set; }

                        internal NodeEditModel? Second { get; set; }

                        /// <summary>登録の途中で、自分の子のつながりを読むか</summary>
                        internal static bool ReadsInside { get; set; }

                        /// <inheritdoc />
                        protected override void RegisterExtraChildren()
                        {
                            AddChild(nameof(Companion), () => Companion);

                            if (ReadsInside)
                            {
                                _ = HasGraphChanges();
                            }

                            AddChild(nameof(Second), () => Second);
                        }
                    }

                    public partial class PalEditModel
                    {
                        /// <summary>足した子を使うか（使わない間は、足した子を持たない型として振る舞う）</summary>
                        internal static bool UsesExtras { get; set; }

                        internal EditModelCollection<PalEditModel> Extras { get; } = new();

                        /// <inheritdoc />
                        protected override void RegisterExtraChildren()
                        {
                            if (UsesExtras)
                            {
                                AddChildren(nameof(Extras), () => Extras);
                            }
                        }
                    }
                }

                namespace Sample.Usage
                {
                    internal static class EditModelRingUsage
                    {
                        private static string Text(int? number) =>
                            number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";

                        private static PalEditModel Pal(int number, int? senior = null) =>
                            new PalMapper().CreateEditModel(PalRow(number, senior));

                        private static PalEntity PalRow(int number, int? senior = null, RowState state = RowState.Unchanged)
                        {
                            var input = new PalMapper().CreateEditModel();
                            input.BindingPalNo = Text(number);
                            input.BindingName = "p" + number;
                            input.BindingSeniorNo = Text(senior);
                            var row = new PalMapper().CreateEntity(input, includeRemoved: false);
                            row.RowState = state;
                            return row;
                        }

                        private static NodeEntity NodeRow(int number, int? parent = null, RowState state = RowState.Unchanged)
                        {
                            var input = new NodeMapper().CreateEditModel();
                            input.BindingNodeNo = Text(number);
                            input.BindingName = "n" + number;
                            input.BindingParentNo = Text(parent);
                            var row = new NodeMapper().CreateEntity(input, includeRemoved: false);
                            row.RowState = state;
                            return row;
                        }

                        private static NodeEditModel Node(int number) => new NodeMapper().CreateEditModel(NodeRow(number));

                        private static PalEntity PalRing(int depth)
                        {
                            var rows = Enumerable.Range(1, depth).Select(n => PalRow(n, n == 1 ? depth : n - 1)).ToList();

                            for (var index = 0; index < depth; index++)
                            {
                                rows[index].Pal = rows[(index + 1) % depth];
                            }

                            return rows[0];
                        }

                        private static string Chain(PalEditModel? row)
                        {
                            var numbers = new List<string>();

                            for (; row is not null && numbers.Count < 9; row = row.Pal)
                            {
                                numbers.Add(row.BindingPalNo + "<" + row.BindingSeniorNo);
                            }

                            return string.Join(" ", numbers);
                        }

                        private static void Same(List<string> problems, string what, object? actual, object? expected)
                        {
                            if (!Equals(actual, expected))
                            {
                                problems.Add($"{what}: {actual ?? "null"}（期待 {expected ?? "null"}）");
                            }
                        }

                        private static void Refused(List<string> problems, string what, Action put)
                        {
                            try
                            {
                                put();
                                problems.Add($"{what}: 断られずに入った");
                            }
                            catch (InvalidOperationException ex) when (ex.Message.Contains("below itself"))
                            {
                            }
                        }

                        public static List<string> SingleLoad()
                        {
                            var problems = new List<string>();
                            var mapper = new PalMapper();

                            foreach (var (depth, expected) in new[] { (1, "1<1"), (2, "1<2 2<1"), (3, "1<3 2<1 3<2") })
                            {
                                var applied = mapper.CreateEditModel();
                                mapper.ApplyToEditModel(PalRing(depth), applied);
                                Same(problems, $"輪 {depth} 段の CreateEditModel", Chain(mapper.CreateEditModel(PalRing(depth))), expected);
                                Same(problems, $"輪 {depth} 段の CreateEditModels", Chain(mapper.CreateEditModels(new[] { PalRing(depth) })[0]), expected);
                                Same(problems, $"輪 {depth} 段の ApplyToEditModel", Chain(applied), expected);
                                Same(problems, $"輪 {depth} 段の変更", applied.HasGraphChanges(), false);
                            }

                            return problems;
                        }

                        public static List<string> SingleRefuse()
                        {
                            var problems = new List<string>();
                            var alone = Pal(1);
                            Refused(problems, "どこにも入っていない行を自分へ", () => alone.Pal = alone);
                            Same(problems, "断られた後の子", alone.Pal, null);

                            // 1 対 1 の子にだけ入った行（一覧に入ったことが無い）を通る輪
                            var top = Pal(1);
                            var middle = Pal(2, 1);
                            var bottom = Pal(3, 2);
                            top.Pal = middle;
                            middle.Pal = bottom;
                            var notified = new List<string?>();
                            middle.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
                            Refused(problems, "1 段下へ", () => middle.Pal = top);
                            Refused(problems, "2 段下へ", () => bottom.Pal = top);
                            Same(problems, "断られた後の木", Chain(top), "1< 2<1 3<2");
                            Same(problems, "断られた後の子の親", bottom.ParentModel, middle);
                            Same(problems, "断られた後の根の親", top.ParentModel, null);
                            Same(problems, "断られた代入の通知", notified.Count, 0);

                            // 差し替え・同じ値・null の代入
                            var other = Pal(4, 2);
                            middle.Pal = other;
                            Same(problems, "差し替えた子の親", other.ParentModel, middle);
                            Same(problems, "外れた子の親", bottom.ParentModel, null);
                            middle.Pal = other;
                            middle.Pal = null;
                            Same(problems, "null にした子の親", other.ParentModel, null);
                            Same(problems, "通知", string.Join(",", notified), "Pal,Pal");
                            return problems;
                        }

                        public static List<string> SingleSwap()
                        {
                            // 1 対 1 の子は外しても削除待ちにならないので、保存用に組み立てた後でも上下を入れ替えられる
                            var problems = new List<string>();
                            var mapper = new PalMapper();
                            var row = PalRow(1);
                            row.Pal = PalRow(2, 1);
                            var upper = mapper.CreateEditModel(row);
                            var lower = upper.Pal!;
                            mapper.CreateEntity(upper, includeRemoved: true);
                            upper.Pal = null;
                            lower.Pal = upper;
                            lower.BindingSeniorNo = "";
                            upper.BindingSeniorNo = "2";
                            Same(problems, "入れ替えた木", Chain(lower), "2< 1<2");
                            Same(problems, "検証", lower.Validate(), true);
                            var entity = mapper.CreateEntity(lower, includeRemoved: true);
                            entity.RowState = RowState.Unchanged;
                            entity.Pal!.RowState = RowState.Unchanged;
                            mapper.AcceptSaved(lower, entity);
                            Same(problems, "受け入れた後の変更", lower.HasGraphChanges(), false);
                            return problems;
                        }

                        public static List<string> TwoLists()
                        {
                            // 同じ親への 2 本の外部キーの一覧の間で行を移す：元の一覧から外しても、移した先に変更なしのまま残る
                            var problems = new List<string>();
                            var order = new OrderMapper().CreateEditModel();
                            var row = new LineEntity { RowState = RowState.Unchanged };
                            var line = new LineMapper().CreateEditModel(row);
                            order.LinesByOrder.Add(line);
                            order.LinesBySourceOrder.Add(line);
                            order.LinesByOrder.Remove(line);
                            Same(problems, "移した行の状態", line.RowState, RowState.Unchanged);
                            Same(problems, "移した行の親", ReferenceEquals(line.ParentModel, order), true);
                            Same(problems, "移した先の一覧", order.LinesBySourceOrder.Contains(line), true);
                            Same(problems, "元の一覧の削除待ち", order.LinesByOrder.RemovedItems.Count, 0);
                            return problems;
                        }

                        public static List<string> ExtraChildren()
                        {
                            var problems = new List<string>();

                            // 単独の子として足した行には、どこかに入った記録が無い
                            var root = Node(1);
                            var holder = Node(2);
                            holder.Companion = root;
                            Refused(problems, "足した単独の子の下", () => root.Nodes.Add(holder));
                            Refused(problems, "足した単独の子の下（範囲）", () => root.Nodes.AddRange(new[] { Node(8), holder }));
                            Refused(problems, "足した単独の子の下（差し替え）", () => root.Nodes = new EditModelCollection<NodeEditModel>(new[] { holder }));
                            var between = Node(3);
                            between.Nodes.Add(holder);
                            Refused(problems, "足した単独の子の 2 段下", () => root.Nodes.Add(between));
                            Same(problems, "断られた後の子の数", root.Nodes.Count, 0);

                            // 足した一覧の要素と、そこから外した行
                            PalEditModel.UsesExtras = true;
                            var listed = Pal(4);
                            var listHolder = Pal(5);
                            listHolder.Extras.Add(listed);
                            Refused(problems, "足した一覧の下", () => listed.Pal = listHolder);
                            listHolder.Extras.Remove(listed);
                            Refused(problems, "足した一覧から外した行", () => listed.Pal = listHolder);

                            // 輪にならない足した子はそのまま検証・変更の判定に加わる
                            var plain = Node(6);
                            plain.Companion = Node(7);
                            root.Nodes.Add(plain);
                            Same(problems, "足した子の検証", root.Validate(), true);

                            // どこにも入れていない行でも、足した子は最初に使うときに登録される
                            var alone = Node(9);
                            alone.Companion = Node(10);
                            alone.Companion.BindingName = "changed";
                            Same(problems, "どこにも入れていない行の足した子の変更", alone.HasGraphChanges(), true);
                            Same(problems, "足した子の変更なし", plain.HasGraphChanges(), false);
                            plain.Companion.BindingName = "changed";
                            Same(problems, "足した子の変更", plain.HasGraphChanges(), true);
                            return problems;
                        }

                        /// <summary>登録の途中で自分を読んでも、親の下へ先に入れても、生成の子と足した子のどれも落ちない</summary>
                        public static List<string> ExtraChildrenReadInside()
                        {
                            var problems = new List<string>();

                            foreach (var reads in new[] { false, true })
                            {
                                foreach (var below in new[] { false, true })
                                {
                                    foreach (var place in new[] { "Nodes", "Companion", "Second" })
                                    {
                                        NodeEditModel.ReadsInside = reads;
                                        var parent = Node(20);
                                        var row = Node(21);
                                        var child = Node(22);

                                        if (below)
                                        {
                                            parent.Nodes.Add(row);
                                        }

                                        if (place == "Nodes")
                                        {
                                            row.Nodes.Add(child);
                                        }
                                        else if (place == "Companion")
                                        {
                                            row.Companion = child;
                                        }
                                        else
                                        {
                                            row.Second = child;
                                        }

                                        var form = $"{place}（途中で読む {reads}・先に親の下 {below}）";
                                        Same(problems, form + " 変更の前", row.HasGraphChanges(), false);
                                        child.BindingName = "changed";
                                        Same(problems, form + " 子の変更", row.HasGraphChanges(), true);
                                        Same(problems, form + " 親から見た変更", parent.HasGraphChanges(), below);
                                        // 表示の変換が下る子は、生成のナビゲーションの子だけ
                                        Same(problems, form + " 表示の子の数", row.DisplayChildren.Count(), place == "Nodes" ? 1 : 0);
                                    }
                                }
                            }

                            NodeEditModel.ReadsInside = false;
                            return problems;
                        }

                        public static async Task<List<string>> RunStore(IServiceProvider services)
                        {
                            var problems = new List<string>();
                            var nodes = services.GetRequiredService<INodeRepository>();
                            var nodeMapper = new NodeMapper();

                            for (var number = 1; number <= 3; number++)
                            {
                                await nodes.InsertAsync(NodeRow(number, null, RowState.Added));
                            }

                            // 1 → 2 → 3 → 1 の輪を、外部キーの更新で作る
                            for (var number = 1; number <= 3; number++)
                            {
                                await nodes.UpdateAsync(NodeRow(number, number == 1 ? 3 : number - 1, RowState.Updated));
                            }

                            var rows = (await nodes.GetAllAsync()).OrderBy(row => nodeMapper.CreateEditModel(row).BindingNodeNo, StringComparer.Ordinal).ToList();

                            for (var index = 0; index < 3; index++)
                            {
                                rows[index].Nodes = new List<NodeEntity> { rows[(index + 1) % 3] };
                            }

                            var ring = nodeMapper.CreateEditModel(rows[0]);
                            Same(problems, "読んだ輪の変更", ring.HasGraphChanges(), false);

                            for (var round = 1; round <= 2; round++)
                            {
                                ring.BindingName = "first" + round;
                                ring.Nodes[0].Nodes[0].BindingName = "last" + round;
                                var entity = nodeMapper.CreateEntity(ring, includeRemoved: true);
                                await nodes.SaveAsync(entity);
                                nodeMapper.AcceptSaved(ring, entity);
                                Same(problems, $"{round} 回目の受け入れの後の変更", ring.HasGraphChanges(), false);
                                var stored = nodeMapper
                                    .CreateEditModels(await nodes.GetAllAsync())
                                    .OrderBy(model => model.BindingNodeNo, StringComparer.Ordinal)
                                    .Select(model => $"{model.BindingNodeNo}<{model.BindingParentNo}:{model.BindingName}");
                                Same(problems, $"{round} 回目の保存の後の行", string.Join(" ", stored), $"1<3:first{round} 2<1:n2 3<2:last{round}");
                            }

                            var customer = new CustomerMapper().CreateEditModel();
                            customer.BindingCustomerNo = "7";
                            customer.BindingName = "Alice";
                            await services.GetRequiredService<ICustomerRepository>().InsertAsync(new CustomerMapper().CreateEntity(customer, includeRemoved: false));
                            var order = new OrderMapper().CreateEditModel();
                            order.BindingOrderNo = "10";
                            order.BindingCustomerNo = "7";
                            await services.GetRequiredService<IOrderRepository>().InsertAsync(new OrderMapper().CreateEntity(order, includeRemoved: false));
                            var line = new LineMapper().CreateEditModel();
                            line.BindingLineNo = "100";
                            line.BindingOrderId = "10";
                            line.BindingSourceOrderId = "10";
                            var lines = services.GetRequiredService<ILineRepository>();
                            await lines.InsertAsync(new LineMapper().CreateEntity(line, includeRemoved: false));

                            // 同じ注文が 2 本の外部キーで届き、顧客まで読むのは片方だけ
                            foreach (var (name, found) in new[]
                            {
                                ("先の関係だけ顧客つき", await lines.Query().Include(row => row.Order).ThenInclude(parent => parent!.Customer).Include(row => row.SourceOrder).ToListAsync()),
                                ("後の関係だけ顧客つき", await lines.Query().Include(row => row.Order).Include(row => row.SourceOrder).ThenInclude(parent => parent!.Customer).ToListAsync()),
                            })
                            {
                                var loaded = new LineMapper().CreateEditModels(found)[0];
                                Same(problems, $"{name}: 2 本の関係の親", ReferenceEquals(loaded.Order, loaded.SourceOrder), true);
                                Same(problems, $"{name}: 親の親", loaded.Order?.Customer?.BindingName, "Alice");
                                Same(problems, $"{name}: 変更", loaded.HasGraphChanges(), false);
                            }

                            return problems;
                        }
                    }
                }
                """,
        };
}
