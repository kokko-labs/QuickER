using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、店の同じ行を読み直した別の EditModel（写し）が画面にある形：保存済みの明細を新しい注文へ移してから、その注文を保存せずに
/// 捨てたときの答えと、明細を元の一覧から直接外したときの答え
/// </summary>
/// <remarks>
/// <para>
/// 新しい注文を捨てると、移してあった明細は元の注文が消すのを待つ行になる。元の一覧に同じ行の写しが見えていれば、その行は消さない：
/// 画面に出ている行が、知らせなしに店から消えるため。直接外した行には当てない：同じ行が 2 つ並んだ一覧で片方を消した手が、黙って
/// 効かなくなるため。
/// </para>
/// <para>
/// 居場所の列のエンジンは行をキーで見分けるので、同じ行の 2 つの EditModel はここが受け持つ。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>明細 1000 を消した店の注文と明細</summary>
    private const string RowsWithoutLine1000 = "100>1 101>1 1001>100";

    /// <summary>最初の行のままの店の注文と明細</summary>
    private const string RowsAsLoaded = "100>1 101>1 1000>100 1001>100";

    /// <summary>元の一覧に居る写しの状態</summary>
    /// <param name="Name">行の Id に入れる名前</param>
    /// <param name="Text">行の説明</param>
    /// <param name="Make">写しを作る手</param>
    /// <param name="Discarded">移した先の新しい注文を捨てたときの店（null は保存が断られる）</param>
    /// <param name="TakenOut">元の一覧から直接外したときの店（null は保存が断られる）</param>
    /// <param name="ItemName">明細 1000 が店に残るときの品名</param>
    private sealed record ReloadedCopy(
        string Name,
        string Text,
        Func<OrderLineEditModel> Make,
        string? Discarded,
        string? TakenOut,
        string ItemName
    );

    private static readonly ReloadedCopy[] ReloadedCopies =
    [
        new(
            "as-read",
            "編集していない写し",
            () => CopyOfLine1000(),
            RowsAsLoaded,
            RowsWithoutLine1000,
            "s1000"
        ),
        new(
            "edited",
            "編集した写し",
            () => CopyOfLine1000(copy => copy.BindingItemName = "edited"),
            RowsAsLoaded,
            null,
            "edited"
        ),
        new(
            "added",
            "同じキーの新しい行",
            () => EditModelOpQueryWorld.NewLine(1000, "again", 100),
            RowsAsLoaded,
            RowsAsLoaded,
            "again"
        ),
        new(
            "marked",
            "削除の印を付けた写し",
            () => CopyOfLine1000(copy => copy.MarkRemoved()),
            RowsWithoutLine1000,
            null,
            "s1000"
        ),
    ];

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> ReloadedCopyRows() =>
        [
            .. ReloadedCopies.SelectMany(copy =>
                new[] { true, false }.Select(copyFirst => DiscardedMoveRow(copy, copyFirst))
            ),
            .. ReloadedCopies.Select(TakenOutRow),
            Saved(
                "discarded-move-copy-below-another-parent-refused",
                "写しが別の注文の一覧に居て外部キーも直してあれば、消す行と書く行の 2 つになるので、書く前に名指しで断られる",
                MoveRowTag,
                async desk =>
                {
                    var copy = CopyOfLine1000(copy => copy.BindingOrderId = "101");
                    desk.Order(101).OrderLines.Add(copy);
                    DiscardMoved(desk, MoveToNewOrder(desk));

                    await RefusedSaveAsync(desk, nameof(OrderLineEntity), "1000");
                }
            ),
            Saved(
                "discarded-move-copy-in-view-deletes",
                "写しが親の無い見せるだけの一覧にだけ居れば、明細は消え、写しは見せる一覧に残る",
                MoveRowTag,
                async desk =>
                {
                    var copy = CopyOfLine1000();
                    var shown = Listed(copy);
                    DiscardMoved(desk, MoveToNewOrder(desk));

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                    shown.Should().Equal(copy);
                }
            ),
            Saved(
                "discarded-move-display-build-keeps-waiting-row",
                "表示用の組み立ては、写しが見えていても、消すのを待つ行を手放さない",
                MoveRowTag,
                desk =>
                {
                    var line = MoveToNewOrder(desk);
                    desk.Order(100).OrderLines.Add(CopyOfLine1000());
                    DiscardMoved(desk, line);

                    desk.Mapper.CreateEntities(desk.Customers, includeRemoved: false);
                    desk.Order(100).OrderLines.RemovedItems.Should().Equal(line);
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "discarded-move-built-twice-same-answer",
                "同じグラフを 2 回組み立てても、2 回とも同じ明細だけが入り、店には写しの行が残る",
                MoveRowTag,
                async desk =>
                {
                    var line = MoveToNewOrder(desk);
                    desk.Order(100).OrderLines.Add(CopyOfLine1000());
                    DiscardMoved(desk, line);

                    var first = LinesOf(desk.BuildAll());
                    first.Should().Be("1001:Unchanged 1000:Unchanged");
                    LinesOf(desk.BuildAll()).Should().Be(first);

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
            Saved(
                "discarded-move-copy-removed-after-failed-save",
                "受け入れなかった保存の後に写しを外してやり直すと、明細は 1 回だけ消える",
                MoveRowTag,
                async desk =>
                {
                    var line = MoveToNewOrder(desk);
                    var copy = CopyOfLine1000();
                    desk.Order(100).OrderLines.Add(copy);
                    DiscardMoved(desk, line);
                    desk.BuildAll();

                    desk.Order(100).OrderLines.Remove(copy);
                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsWithoutLine1000);
                    desk.Customers.HasChanges.Should().BeFalse();
                }
            ),
            Saved(
                "loaded-alone-forgotten-foreign-key-not-reported",
                "単独で読み込んだ明細を、外部キーを直さずに別の注文へ入れると、ほかに変更の無い保存は例外も出さずに何も書かない",
                MoveRowTag,
                async desk =>
                {
                    desk.Order(100).OrderLines.Clear();
                    desk.Order(101).OrderLines.Add(CopyOfLine1000());

                    await desk.SaveAllAsync();
                    (await desk.RowsAsync()).Should().Be(RowsAsLoaded);
                }
            ),
        ];

    /// <summary>明細を移した新しい注文を、保存せずに捨てる行</summary>
    /// <param name="copy">元の一覧に居る写し</param>
    /// <param name="copyFirst">写しを、注文を捨てる前に入れるか</param>
    private static ScenarioRow<EditModelSavedRowsCase> DiscardedMoveRow(
        ReloadedCopy copy,
        bool copyFirst
    ) =>
        Saved(
            $"discarded-move-copy-{copy.Name}-{(copyFirst ? "before" : "after")}",
            copyFirst
                ? $"{copy.Text}を元の一覧へ入れてから、明細を移した新しい注文を捨てた保存は、写しのとおりに店へ書く"
                : $"明細を移した新しい注文を捨ててから、{copy.Text}を元の一覧へ入れた保存は、写しのとおりに店へ書く",
            MoveRowTag,
            async desk =>
            {
                var line = MoveToNewOrder(desk);

                if (copyFirst)
                {
                    desk.Order(100).OrderLines.Add(copy.Make());
                }

                DiscardMoved(desk, line);

                if (!copyFirst)
                {
                    desk.Order(100).OrderLines.Add(copy.Make());
                }

                await SavesLine1000Async(desk, copy.Discarded, copy.ItemName);
            }
        );

    /// <summary>明細を元の一覧から直接外す行</summary>
    /// <param name="copy">元の一覧に居る写し</param>
    private static ScenarioRow<EditModelSavedRowsCase> TakenOutRow(ReloadedCopy copy) =>
        Saved(
            $"taken-out-copy-{copy.Name}",
            $"{copy.Text}が元の一覧に居ても、直接外した明細の削除は保存に入る",
            MoveRowTag,
            async desk =>
            {
                var line = desk.Line(1000);
                desk.Order(100).OrderLines.Remove(line);
                desk.Order(100).OrderLines.Add(copy.Make());

                await SavesLine1000Async(desk, copy.TakenOut, copy.ItemName);
            }
        );

    /// <summary>全部を保存し、店の行と明細 1000 の品名を確かめる（もう 1 度保存しても変わらない）</summary>
    /// <param name="desk">画面と店</param>
    /// <param name="expected">保存の後の店（null は保存が断られる）</param>
    /// <param name="itemName">明細 1000 が残るときの品名</param>
    private static async Task SavesLine1000Async(
        EditModelSavedRowsDesk desk,
        string? expected,
        string itemName
    )
    {
        if (expected is null)
        {
            await RefusedSaveAsync(desk, nameof(OrderLineEntity), "1000");
            return;
        }

        for (var i = 0; i < 2; i++)
        {
            await desk.SaveAllAsync();
            (await desk.RowsAsync()).Should().Be(expected);
            (await desk.ItemNameAsync(1000))
                .Should()
                .Be(expected == RowsWithoutLine1000 ? null : itemName);
            desk.Customers.HasChanges.Should().BeFalse();
        }
    }

    /// <summary>保存済みの明細 1000 を、まだ保存していない新しい注文 900 の下へ、外部キーを直して移す</summary>
    private static OrderLineEditModel MoveToNewOrder(EditModelSavedRowsDesk desk)
    {
        var order = EditModelOpQueryWorld.NewOrder(900, "n900");
        order.IsAdded.Should().BeTrue();
        desk.Root.Orders.Add(order);
        return MoveLine(desk, order);
    }

    /// <summary>明細を移した新しい注文 900 を、保存せずに外して捨てる</summary>
    private static void DiscardMoved(EditModelSavedRowsDesk desk, OrderLineEditModel line)
    {
        var order = desk.Order(900);
        order.OrderLines.Should().Equal(line);
        desk.Root.Orders.Remove(order);
    }

    /// <summary>店の明細 1000 を読み直した、別の EditModel</summary>
    /// <param name="change">読み直した後の手（null は何もしない）</param>
    private static OrderLineEditModel CopyOfLine1000(Action<OrderLineEditModel>? change = null)
    {
        var line = new EditModelSavedRowsDesk().Line(1000);
        var copy = new OrderLineMapper().CreateEditModel(
            new OrderLineMapper().CreateEntity(line, includeRemoved: false)
        );
        copy.RowState.Should().Be(RowState.Unchanged);
        change?.Invoke(copy);
        return copy;
    }

    /// <summary>組み立てた注文 100 の明細（<c>番号:状態</c>。組み立てた順）</summary>
    private static string LinesOf(IEnumerable<CustomerEntity> customers) =>
        string.Join(
            " ",
            customers
                .SelectMany(customer => customer.Orders)
                .Single(order => order.OrderId.Value == 100)
                .OrderLines.Select(line => $"{line.LineId.Value}:{line.RowState}")
        );
}
