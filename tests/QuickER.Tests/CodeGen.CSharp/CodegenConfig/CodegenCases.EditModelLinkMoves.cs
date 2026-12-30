using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行の手順：同じ親を指す 2 本の外部キー（<c>lines</c> → <c>orders</c>）の、2 つの一覧の間の移動の全積
/// </summary>
/// <remarks>
/// <para>
/// 図と生成の構成は行 <c>exec-edit-model-rings</c> のもの。因子は、移す向き × 移す手の順 × 元へ戻すか × 移した先の外部キーを直すか ×
/// 受け入れの時期 × 移した先の一覧の状態で、どの実装先でも同じ答えになる。
/// </para>
/// <para>
/// 期待は手で書く（<see cref="LinkMove.Expected"/>）。移したまま外部キーを直し忘れた保存は断られ、元へ戻した行は店と同じになる。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>移動の列 1 つ</summary>
    /// <param name="Reverse">移す向き（偽＝LinesByOrder から LinesBySourceOrder へ・真＝逆）</param>
    /// <param name="AddFirst">先の一覧へ入れてから、元の一覧から外すか</param>
    /// <param name="Back">元の一覧へ戻すか</param>
    /// <param name="Fixes">移した先の外部キーを直すか（戻す列では、直してから元の値へ戻す）</param>
    /// <param name="Accept">受け入れの時期（none＝移す前に保存しない・before＝移す前に保存と受け入れ・across＝移す前に保存し、移した後に受け入れる）</param>
    /// <param name="Other">移した先の一覧（empty＝空・occupied＝別の行が居る・replaced＝新しい一覧に差し替えてある）</param>
    private sealed record LinkMove(
        bool Reverse,
        bool AddFirst,
        bool Back,
        bool Fixes,
        string Accept,
        string Other
    )
    {
        /// <summary>移したまま、外部キーを直し忘れた列か</summary>
        public bool ForgetsKey => !Back && !Fixes;

        /// <summary>列の Id</summary>
        public string Id =>
            string.Join(
                "/",
                Reverse ? "source-to-order" : "order-to-source",
                AddFirst ? "add-first" : "remove-first",
                Back ? "back" : "moved",
                Fixes ? "key-set" : "key-left",
                Accept,
                Other
            );

        /// <summary>期待する答え（移した先の外部キーを断ったか・保存の後の行の状態・グラフの変更・店の 2 本の外部キー）</summary>
        public string Expected =>
            ForgetsKey ? "断る 店=元のまま"
            : Back ? "保存 Unchanged 変更=False 店=元のまま"
            : "保存 Unchanged 変更=False 店=両方";
    }

    /// <summary>移動の列の全積</summary>
    private static IEnumerable<LinkMove> EditModelLink_Moves() =>
        from reverse in new[] { false, true }
        from addFirst in new[] { false, true }
        from back in new[] { false, true }
        from fixes in new[] { false, true }
        from accept in new[] { "none", "before", "across" }
        from other in new[] { "empty", "occupied", "replaced" }
        select new LinkMove(reverse, addFirst, back, fixes, accept, other);

    /// <summary>移動の列の全部を実装先ごとに流し、期待と照合する</summary>
    /// <param name="valueObjects">値オブジェクトを生成した行か（書き出しの名前に使う）</param>
    private static ExecCheck EditModelLink_Check(bool valueObjects) =>
        new(
            "edit-model-move-between-links",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var store in new[] { "Sqlite", "InMemory", "EfCore" })
                {
                    using var answers = EditModelAnswers.Open(
                        $"EditModelLinks/{store}{(valueObjects ? "-vo" : "")}"
                    );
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
                            var wrong = new List<string>();

                            foreach (
                                var (move, index) in EditModelLink_Moves()
                                    .Select((move, index) => (move, index))
                            )
                            {
                                using var scope = provider.CreateScope();
                                var actual = await EditModelLink_RunAsync(
                                    assembly,
                                    scope.ServiceProvider,
                                    index + 1,
                                    move,
                                    answers?.Recorder(move.Id) ?? ((_, _, _) => { })
                                );

                                if (actual != move.Expected)
                                {
                                    wrong.Add($"{move.Id}: {actual}（期待 {move.Expected}）");
                                }
                            }

                            return wrong;
                        }
                    );
                    problems.AddRange(found.Select(problem => $"{store}: {problem}"));
                }

                return problems;
            }
        );

    /// <summary>利用者のコードの手順で、移動の列を 1 本流す</summary>
    private static Task<string> EditModelLink_RunAsync(
        Assembly assembly,
        IServiceProvider services,
        int number,
        LinkMove move,
        Action<string, object[], object?> observe
    ) =>
        (Task<string>)
            ProbeKit.CallStatic(
                ProbeKit.Type(assembly, "EditModelLinkUsage", "Sample.Usage"),
                "RunAsync",
                services,
                number,
                move.Reverse,
                move.AddFirst,
                move.Back,
                move.Fixes,
                move.Accept,
                move.Other,
                observe
            )!;

    /// <summary>生成物と一緒にコンパイルする利用者のコード（移動の手順）</summary>
    private static GeneratedFile EditModelLink_UsageSource() =>
        new()
        {
            FileName = "EditModelLinkUsage.cs",
            Content = """
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading.Tasks;
                using Microsoft.Extensions.DependencyInjection;
                using Test.Ns;

                namespace Sample.Usage
                {
                    internal static class EditModelLinkUsage
                    {
                        private static string Text(int number) =>
                            number.ToString(System.Globalization.CultureInfo.InvariantCulture);

                        private static async Task AddOrderAsync(IServiceProvider services, int customer, int number)
                        {
                            var order = new OrderMapper().CreateEditModel();
                            order.BindingOrderNo = Text(number);
                            order.BindingCustomerNo = Text(customer);
                            await services.GetRequiredService<IOrderRepository>().InsertAsync(new OrderMapper().CreateEntity(order, includeRemoved: false));
                        }

                        private static async Task AddLineAsync(IServiceProvider services, int number, int order, int source)
                        {
                            var line = new LineMapper().CreateEditModel();
                            line.BindingLineNo = Text(number);
                            line.BindingOrderId = Text(order);
                            line.BindingSourceOrderId = Text(source);
                            await services.GetRequiredService<ILineRepository>().InsertAsync(new LineMapper().CreateEntity(line, includeRemoved: false));
                        }

                        /// <summary>注文 here の行 moved を、here を指す 2 本の外部キーの一覧の間で移し、保存した答えを返す</summary>
                        public static async Task<string> RunAsync(
                            IServiceProvider services,
                            int number,
                            bool reverse,
                            bool addFirst,
                            bool back,
                            bool fixes,
                            string accept,
                            string other,
                            Action<string, object[], object?> observe)
                        {
                            var (customerNo, here, there) = (900 + number, number * 10 + 1, number * 10 + 2);
                            var (moved, resident) = (number * 10 + 3, number * 10 + 4);
                            var customer = new CustomerMapper().CreateEditModel();
                            customer.BindingCustomerNo = Text(customerNo);
                            customer.BindingName = "c";
                            await services.GetRequiredService<ICustomerRepository>().InsertAsync(new CustomerMapper().CreateEntity(customer, includeRemoved: false));
                            await AddOrderAsync(services, customerNo, here);
                            await AddOrderAsync(services, customerNo, there);
                            await AddLineAsync(services, moved, reverse ? there : here, reverse ? here : there);

                            if (other == "occupied")
                            {
                                await AddLineAsync(services, resident, reverse ? here : there, reverse ? there : here);
                            }

                            var orders = services.GetRequiredService<IOrderRepository>();
                            var mapper = new OrderMapper();
                            var order = mapper.CreateEditModels(
                                    await orders.Query().Include(row => row.LinesByOrder).Include(row => row.LinesBySourceOrder).ToListAsync())
                                .Single(row => row.BindingOrderNo == Text(here));

                            if (other == "replaced")
                            {
                                if (reverse)
                                {
                                    order.LinesByOrder = new EditModelCollection<LineEditModel>();
                                }
                                else
                                {
                                    order.LinesBySourceOrder = new EditModelCollection<LineEditModel>();
                                }
                            }

                            var from = reverse ? order.LinesBySourceOrder : order.LinesByOrder;
                            var to = reverse ? order.LinesByOrder : order.LinesBySourceOrder;
                            var line = from.Single();
                            object[] seen = { order, line };
                            observe("始まり", seen, null);
                            OrderEntity? saved = null;

                            if (accept != "none")
                            {
                                saved = mapper.CreateEntity(order, includeRemoved: true);
                                await orders.SaveAsync(saved);
                                observe("前の保存", seen, saved);
                            }

                            if (accept == "before")
                            {
                                mapper.AcceptSaved(order, saved!);
                                observe("前の受け入れ", seen, null);
                            }

                            Move(from, to, "移す");
                            SetKey(here, "外部キーを直す");

                            if (back)
                            {
                                Move(to, from, "戻す");
                                SetKey(there, "外部キーを戻す");
                            }

                            if (accept == "across")
                            {
                                mapper.AcceptSaved(order, saved!);
                                observe("前の保存の受け入れ", seen, null);
                            }

                            string answer;

                            try
                            {
                                var entity = mapper.CreateEntity(order, includeRemoved: true);
                                observe("組み立て", seen, entity);
                                await orders.SaveAsync(entity);
                                mapper.AcceptSaved(order, entity);
                                answer = $"保存 {line.RowState} 変更={order.HasGraphChanges()}";
                            }
                            catch (InvalidOperationException ex) when (ex.Message.StartsWith("The graph cannot be saved", StringComparison.Ordinal))
                            {
                                answer = "断る";
                            }

                            observe(answer, seen, null);
                            var stored = new LineMapper()
                                .CreateEditModels(await services.GetRequiredService<ILineRepository>().GetAllAsync())
                                .Single(row => row.BindingLineNo == Text(moved));
                            var keys = (stored.BindingOrderId, stored.BindingSourceOrderId);
                            return answer + " 店="
                                + (keys == (Text(reverse ? there : here), Text(reverse ? here : there)) ? "元のまま"
                                    : keys == (Text(here), Text(here)) ? "両方"
                                    : keys.ToString());

                            void Move(EditModelCollection<LineEditModel> source, EditModelCollection<LineEditModel> target, string hand)
                            {
                                if (addFirst)
                                {
                                    target.Add(line);
                                    source.Remove(line);
                                }
                                else
                                {
                                    source.Remove(line);
                                    target.Add(line);
                                }

                                observe(hand, seen, null);
                            }

                            void SetKey(int value, string hand)
                            {
                                if (!fixes)
                                {
                                    return;
                                }

                                if (reverse)
                                {
                                    line.BindingOrderId = Text(value);
                                }
                                else
                                {
                                    line.BindingSourceOrderId = Text(value);
                                }

                                observe(hand, seen, null);
                            }
                        }
                    }
                }
                """,
        };
}
