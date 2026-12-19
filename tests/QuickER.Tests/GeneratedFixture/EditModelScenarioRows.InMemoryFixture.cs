using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using EditModelInputSlotArmCase = QuickER.Tests.GeneratedFixture.EditModelInputSlotArmCase;
using InputSlotArmProbe = QuickER.Tests.GeneratedFixture.InputSlotArmProbe;
using ValidationHookRule = QuickER.Tests.GeneratedFixture.ValidationHookRule;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// <see cref="EditModelScenarioTests"/> の表と行・行を書くための部品
/// </summary>
/// <remarks>表は式形式のプロパティで、引くたびに作る。</remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-blank-null：NULL 許容列の空欄は確定値を null にする</summary>
    internal static ScenarioTable<EditModelBlankNullCase> BlankNulls =>
        new(EngineIds.GeneratedRuntime, BlankNullRows());

    /// <summary>em-blank-required：非 NULL 列の空欄は必須エラー</summary>
    internal static ScenarioTable<EditModelBlankRequiredCase> BlankRequireds =>
        new(EngineIds.GeneratedRuntime, BlankRequiredRows());

    /// <summary>em-blank-parse：解析できない入力は変換エラー</summary>
    internal static ScenarioTable<EditModelBlankParseCase> BlankParses =>
        new(EngineIds.GeneratedRuntime, BlankParseRows());

    /// <summary>em-removed-graph：削除行の保存グラフ</summary>
    internal static ScenarioTable<EditModelRemovedGraphCase> RemovedGraphs =>
        new(EngineIds.GeneratedRuntime, RemovedGraphRows());

    /// <summary>em-removed-accept：削除確定行の受理</summary>
    internal static ScenarioTable<EditModelRemovedAcceptCase> RemovedAccepts =>
        new(EngineIds.GeneratedRuntime, RemovedAcceptRows());

    /// <summary>em-input-slot-arm：セッターの値オブジェクトでない腕ごとの変換の枠（手順は GeneratedFixture の表と共有）</summary>
    internal static ScenarioTable<EditModelInputSlotArmCase> InputSlotArms =>
        new(EngineIds.GeneratedRuntime, InputSlotArmRows());

    /// <summary>em-row-edit：行の編集中の印 IsEditing と、行の編集を打ち切る入口（読み込み・書いた行の AcceptSaved・組み立ての後に削除を取り消した行の AcceptSaved・AcceptChanges・コレクションからの取り外し）と、AcceptSaved が組み立ての後の入力を戻すときの値</summary>
    internal static ScenarioTable<EditModelRowEditCase> RowEdits =>
        new(EngineIds.GeneratedRuntime, RowEditRows());

    /// <summary>全列に値が入った Unchanged な BlankProbeEntity を作る</summary>
    private static BlankProbeEntity BuildEntity() =>
        new()
        {
            ProbeId = 1,
            Flag = true,
            SeenAt = new DateTime(2026, 1, 2, 3, 4, 5),
            Chunk = [0x01, 0x02],
            Rate = 12.5m,
            LoggedAt = new DateTime(2026, 2, 3),
            Stamp = [0x0A, 0x0B],
        };

    /// <summary>ロード済み（Unchanged）の EditModel を作る</summary>
    internal static BlankProbeEditModel BuildLoadedModel()
    {
        var entity = BuildEntity();
        entity.MarkUnchanged();
        return new BlankProbeMapper().CreateEditModel(entity);
    }

    /// <summary>
    /// 確定値を比べる形にする（null は <c>null</c>・decimal は末尾のゼロを落としたインバリアント・
    /// byte[] は <c>0x</c>＋大文字の 16 進）
    /// </summary>
    /// <remarks>
    /// decimal の等値はスケールを見ず、byte[] の Equal は要素の並びを比べるので、それと同じ強さにする。
    /// </remarks>
    internal static string RenderValue(object? value) =>
        value switch
        {
            null => "null",
            decimal d => (d / 1.0000000000000000000000000000m).ToString(
                CultureInfo.InvariantCulture
            ),
            byte[] bytes => "0x" + Convert.ToHexString(bytes),
            _ => throw new NotSupportedException(
                $"写せない値の型 {value.GetType().FullName}（形を足すなら書式を決めてから）"
            ),
        };

    // ===== em-blank-null =====

    private static IEnumerable<ScenarioRow<EditModelBlankNullCase>> BlankNullRows() =>
        [
            new(
                "blank-null-nullable-bool",
                null,
                "空欄入力はNULL許容のbool列の確定値をnullへ戻す",
                new(
                    (model, text) => model.BindingFlag = text,
                    model => model.Flag,
                    nameof(BlankProbeEditModel.BindingFlag),
                    RowState.Updated
                )
            ),
            new(
                "blank-null-nullable-datetime",
                null,
                "空欄入力はNULL許容の日時列の確定値をnullへ戻す",
                new(
                    (model, text) => model.BindingSeenAt = text,
                    model => model.SeenAt,
                    nameof(BlankProbeEditModel.BindingSeenAt),
                    null
                )
            ),
            new(
                "blank-null-nullable-decimal",
                null,
                "空欄入力はNULL許容のdecimal列の確定値をnullへ戻す",
                new(
                    (model, text) => model.BindingRate = text,
                    model => model.Rate,
                    nameof(BlankProbeEditModel.BindingRate),
                    null
                )
            ),
            new(
                "blank-null-nullable-binary",
                null,
                "空欄入力はNULL許容のバイナリ列の確定値をnullへ戻す",
                new(
                    (model, text) => model.BindingChunk = text,
                    model => model.Chunk,
                    nameof(BlankProbeEditModel.BindingChunk),
                    null
                )
            ),
        ];

    // ===== em-blank-required =====

    private static IEnumerable<ScenarioRow<EditModelBlankRequiredCase>> BlankRequiredRows() =>
        [
            new(
                "blank-required-not-null-datetime",
                null,
                "非NULLの日時列の空欄は必須エラーになり変換エラーにはならない",
                new(
                    BuildLoadedModel,
                    model => model.BindingLoggedAt = string.Empty,
                    model => model.LoggedAt,
                    nameof(BlankProbeEditModel.BindingLoggedAt),
                    nameof(BlankProbeEditModel.LoggedAt),
                    model => model.BindingLoggedAt = "2026-02-03"
                )
            ),
            // 旧挙動は空欄→空配列（非 null）で必須検証を素通りしていた
            new(
                "blank-required-not-null-binary",
                null,
                "非NULLのバイナリ列の空欄は必須エラーになり空配列で素通りしない",
                new(
                    BuildLoadedModel,
                    model => model.BindingStamp = string.Empty,
                    model => model.Stamp,
                    nameof(BlankProbeEditModel.BindingStamp),
                    nameof(BlankProbeEditModel.Stamp),
                    null
                )
            ),
            new(
                "blank-required-new-row-empty-binary",
                null,
                "新しい行の除外していないバイナリ列の空配列は未入力として読み必須エラーになる",
                new(
                    () => new BlankProbeMapper().CreateEditModel(),
                    null,
                    model => model.Stamp,
                    nameof(BlankProbeEditModel.BindingStamp),
                    nameof(BlankProbeEditModel.Stamp),
                    null
                )
            ),
        ];

    // ===== em-blank-parse =====

    private static IEnumerable<ScenarioRow<EditModelBlankParseCase>> BlankParseRows() =>
        [
            new(
                "blank-parse-decimal-then-blank-clears",
                null,
                "解析不能な入力は従来どおり変換エラーになり空欄で取り下がる",
                new(
                    (model, text) => model.BindingRate = text,
                    "abc",
                    model => model.Rate,
                    "12.5",
                    nameof(BlankProbeEditModel.BindingRate),
                    nameof(BlankProbeEditModel.Rate),
                    "decimal",
                    true
                )
            ),
            new(
                "blank-parse-invalid-base64",
                null,
                "不正なBase64は従来どおり変換エラーになる",
                new(
                    (model, text) => model.BindingChunk = text,
                    "@@not-base64@@",
                    model => model.Chunk,
                    "0x0102",
                    nameof(BlankProbeEditModel.BindingChunk),
                    nameof(BlankProbeEditModel.Chunk),
                    "byte[]",
                    false
                )
            ),
        ];

    // ===== em-removed-graph =====

    private static IEnumerable<ScenarioRow<EditModelRemovedGraphCase>> RemovedGraphRows() =>
        [
            new(
                "removed-graph-removed-from-collection",
                null,
                "削除行の必須欄が空でも保存用のグラフ生成は失敗せずキーが載る",
                new((model, row) => model.Orders.Remove(row))
            ),
            new(
                "removed-graph-marked-in-collection",
                null,
                "コレクションに残した削除マーク行も未入力の非キー列で保存グラフ生成が止まらない",
                new((_, row) => row.MarkRemoved())
            ),
        ];

    // ===== em-removed-accept =====

    private static IEnumerable<ScenarioRow<EditModelRemovedAcceptCase>> RemovedAcceptRows() =>
        [
            new(
                "removed-accept-collection-accept-changes",
                null,
                "AcceptChangesは削除確定行をコレクションから外しRemovedのまま追跡にも残さない",
                new(model => model.Orders.AcceptChanges())
            ),
            new(
                "removed-accept-parent-accept-changes",
                null,
                "親のAcceptChanges経由でも削除確定行はコレクションから外れる",
                new(model => model.AcceptChanges(includeChildren: true))
            ),
        ];

    // ===== em-input-slot-arm =====

    /// <summary>プロパティの GetErrors</summary>
    private static List<string> ErrorsOf(EditModelBaseCore model, string binding) =>
        ((IEnumerable)model.GetErrors(binding)).Cast<string>().ToList();

    /// <summary>読み込んだ BlankCodeEditModel を作る</summary>
    private static BlankCodeEditModel BuildLoadedCode()
    {
        var entity = new BlankCodeEntity
        {
            Code = "A",
            Label = "label",
            Note = "note",
        };
        entity.MarkUnchanged();
        return new BlankCodeMapper().CreateEditModel(entity);
    }

    /// <summary>読み込んだ EditModel の 1 つのバインディングを操作する探針</summary>
    private static InputSlotArmProbe Probe<TModel>(
        Func<TModel> load,
        string binding,
        Action<TModel, string> set,
        Action<TModel, IReadOnlyList<ValidationHookRule>> setHook
    )
        where TModel : EditModelBaseCore
    {
        var model = load();

        return new(
            binding,
            text => set(model, text),
            rules => setHook(model, rules),
            () => model.Validate(),
            () => ErrorsOf(model, binding),
            () => model.HasErrors,
            text =>
            {
                var fresh = load();
                set(fresh, text);
                return ErrorsOf(fresh, binding);
            }
        );
    }

    /// <summary>BlankProbeEditModel の 1 つのバインディングの探針</summary>
    private static InputSlotArmProbe ProbeOf(
        string binding,
        Action<BlankProbeEditModel, string> set
    ) => Probe(BuildLoadedModel, binding, set, (model, rules) => model.ValidationHookRules = rules);

    /// <summary>BlankCodeEditModel の 1 つのバインディングの探針</summary>
    private static InputSlotArmProbe CodeProbeOf(
        string binding,
        Action<BlankCodeEditModel, string> set
    ) => Probe(BuildLoadedCode, binding, set, (model, rules) => model.ValidationHookRules = rules);

    private static IEnumerable<ScenarioRow<EditModelInputSlotArmCase>> InputSlotArmRows() =>
        [
            new(
                "arm-parsed-int-parse-failed",
                null,
                "解析の腕（int）は変換の枠だけを付け外しする",
                new(
                    () =>
                        ProbeOf(
                            nameof(BlankProbeEditModel.BindingProbeId),
                            (model, text) => model.BindingProbeId = text
                        ),
                    "x",
                    "2"
                )
            ),
            new(
                "arm-parsed-decimal-parse-failed",
                null,
                "解析の腕（NULL 許容の decimal）は変換の枠だけを付け外しする",
                new(
                    () =>
                        ProbeOf(
                            nameof(BlankProbeEditModel.BindingRate),
                            (model, text) => model.BindingRate = text
                        ),
                    "abc",
                    "3.5"
                )
            ),
            new(
                "arm-parsed-datetime-parse-failed",
                null,
                "解析の腕（NOT NULL の日時）は変換の枠だけを付け外しする",
                new(
                    () =>
                        ProbeOf(
                            nameof(BlankProbeEditModel.BindingLoggedAt),
                            (model, text) => model.BindingLoggedAt = text
                        ),
                    "not-a-date",
                    "2026-03-04"
                )
            ),
            new(
                "arm-parsed-bool-parse-failed",
                null,
                "解析の腕（NULL 許容の bool）は変換の枠だけを付け外しする",
                new(
                    () =>
                        ProbeOf(
                            nameof(BlankProbeEditModel.BindingFlag),
                            (model, text) => model.BindingFlag = text
                        ),
                    "maybe",
                    "false"
                )
            ),
            new(
                "arm-binary-invalid-base64",
                null,
                "バイナリの腕（NULL 許容）は変換の枠だけを付け外しする",
                new(
                    () =>
                        ProbeOf(
                            nameof(BlankProbeEditModel.BindingChunk),
                            (model, text) => model.BindingChunk = text
                        ),
                    "@@not-base64@@",
                    "AwQ="
                )
            ),
            new(
                "arm-string-not-null",
                null,
                "文字列の腕（NOT NULL）の確定はフックの枠を外さない",
                new(
                    () =>
                        CodeProbeOf(
                            nameof(BlankCodeEditModel.BindingLabel),
                            (model, text) => model.BindingLabel = text
                        ),
                    null,
                    "label-2"
                )
            ),
            new(
                "arm-string-nullable",
                null,
                "文字列の腕（NULL 許容）の確定はフックの枠を外さない",
                new(
                    () =>
                        CodeProbeOf(
                            nameof(BlankCodeEditModel.BindingNote),
                            (model, text) => model.BindingNote = text
                        ),
                    null,
                    "note-2"
                )
            ),
        ];

    // ===== em-row-edit =====

    /// <summary>根</summary>
    private const RowEditTarget R = RowEditTarget.Root;

    /// <summary>単一のカスケードの子（CustomerProfile）</summary>
    private const RowEditTarget P = RowEditTarget.Profile;

    /// <summary>コレクションのカスケードの子（Orders[0]）</summary>
    private const RowEditTarget O = RowEditTarget.Order;

    /// <summary>手の後の期待（IsEditing と、その手で上がった IsEditing の通知の数）</summary>
    private static RowEditExpect Expect(RowEditTarget target, bool isEditing, int notified) =>
        new(target, isEditing, notified);

    /// <summary>行の編集を始める手</summary>
    private static RowEditStep Begin(RowEditTarget target, params RowEditExpect[] expects) =>
        new($"BeginEdit({target})", world => world.Model(target).BeginEdit(), false, expects);

    /// <summary>行の編集を確定する手</summary>
    private static RowEditStep End(RowEditTarget target, params RowEditExpect[] expects) =>
        new($"EndEdit({target})", world => world.Model(target).EndEdit(), false, expects);

    /// <summary>行の編集を取り消す手</summary>
    private static RowEditStep Cancel(RowEditTarget target, params RowEditExpect[] expects) =>
        new($"CancelEdit({target})", world => world.Model(target).CancelEdit(), false, expects);

    /// <summary>欄へ入力する手（IsEditing の通知は出ず、確定値は入力の値になる）</summary>
    private static RowEditStep Edit(RowEditTarget target, string text) =>
        new($"Edit({target}, {text})", world => world.Edit(target, text), false, [])
        {
            ValueAfter = new(target, text),
        };

    /// <summary>根へ Mapper で読み込み直す手（子のコレクションと単一の子は作り直され、根の確定値は読み込んだ値になる）</summary>
    private static RowEditStep Load(decimal balance, params RowEditExpect[] expects) =>
        new($"Load({balance})", world => world.Load(balance), false, expects)
        {
            ValueAfter = new(R, RenderValue(balance)),
        };

    /// <summary>根から作った Entity のグラフを全部書いた行として受け入れる手（Mapper の AcceptSaved）</summary>
    private static RowEditStep AcceptSaved(params RowEditExpect[] expects) =>
        new("AcceptSaved(written)", world => world.AcceptSaved(rootWritten: true), false, expects);

    /// <summary>根の行だけを保存のフックが飛ばした行として受け入れる手（子は書いた行）</summary>
    private static RowEditStep AcceptSavedRootSkipped(params RowEditExpect[] expects) =>
        new(
            "AcceptSaved(root skipped)",
            world => world.AcceptSaved(rootWritten: false),
            false,
            expects
        );

    /// <summary>根の AcceptChanges の手</summary>
    private static RowEditStep AcceptChanges(
        bool includeChildren,
        params RowEditExpect[] expects
    ) =>
        new(
            $"AcceptChanges({includeChildren})",
            world => world.Root.AcceptChanges(includeChildren),
            false,
            expects
        );

    /// <summary>根の Orders のコレクションの AcceptChanges の手</summary>
    private static RowEditStep CollectionAcceptChanges(params RowEditExpect[] expects) =>
        new("Orders.AcceptChanges()", world => world.Root.Orders.AcceptChanges(), false, expects);

    /// <summary>根の行の編集のフックを投げるようにしてから、行の編集の 3 つのメソッドの 1 つを呼ぶ手（投げることを期待する）</summary>
    private static RowEditStep Throwing(
        string name,
        Action<CustomerEditModel> act,
        params RowEditExpect[] expects
    ) =>
        new(
            $"{name}(hook throws)",
            world =>
            {
                world.Root.ThrowInRowEditHooks = true;
                act(world.Root);
            },
            true,
            expects
        );

    /// <summary>手の対象の要素を Orders から外す手（Remove）</summary>
    private static RowEditStep RemoveOrder(params RowEditExpect[] expects) =>
        new("Orders.Remove(order)", world => world.Root.Orders.Remove(world.Order), false, expects);

    /// <summary>手の対象の要素をインデクサで新しい行（注文 102）へ置き換える手</summary>
    private static RowEditStep ReplaceOrder(params RowEditExpect[] expects) =>
        new(
            "Orders[i] = new",
            world =>
                world.Root.Orders[world.Root.Orders.IndexOf(world.Order)] = RowEditWorld.NewOrder(
                    102
                ),
            false,
            expects
        );

    /// <summary>Orders を空にする手（Clear）</summary>
    private static RowEditStep ClearOrders(params RowEditExpect[] expects) =>
        new("Orders.Clear()", world => world.Root.Orders.Clear(), false, expects);

    /// <summary>
    /// 実 WPF の ListCollectionView で手の対象の要素の行の編集を始め（EditItem）、Memo を入力してから、元のコレクションから外す手
    /// （ビューは編集中の要素が外れたとき自分で CancelEdit を呼ぶ）
    /// </summary>
    private static RowEditStep ViewEditItemThenRemove(params RowEditExpect[] expects) =>
        new(
            "ListCollectionView.EditItem → Orders.Remove",
            world =>
                WpfApplicationTestSupport.RunSta(() =>
                {
                    var view = new System.Windows.Data.ListCollectionView(world.Root.Orders);
                    view.EditItem(world.Order);
                    world.Edit(RowEditTarget.Order, "memo-2");
                    world.Root.Orders.Remove(world.Order);
                    world.Observed.Add($"view-editing={view.IsEditingItem}");
                }),
            false,
            expects
        )
        {
            ValueAfter = new(O, "memo-2"),
        };

    /// <summary>対象に削除の印を付ける手（MarkRemoved）</summary>
    private static RowEditStep Mark(RowEditTarget target, params RowEditExpect[] expects) =>
        new($"MarkRemoved({target})", world => world.Model(target).MarkRemoved(), false, expects);

    /// <summary>外した手の対象の要素を Orders へ戻す手（同じインスタンスの Add＝削除の取り消し）</summary>
    private static RowEditStep RestoreOrder(params RowEditExpect[] expects) =>
        new("Orders.Add(order)", world => world.Root.Orders.Add(world.Order), false, expects);

    /// <summary>根を保存用に組み立てる手</summary>
    private static RowEditStep BuildForSave() =>
        new("BuildForSave", world => world.BuildForSave(), false, []);

    /// <summary>組み立てを店へ保存する手（フックなし）</summary>
    private static RowEditStep Save() => new("Save", world => world.Save(), false, []);

    /// <summary>組み立てを店へ保存する手（Before フックが書く顧客の Balance を値に書き換える＝DB に画面と違う値を書く）</summary>
    private static RowEditStep SaveRewritingBalance(decimal balance) =>
        new(
            $"Save(hook writes balance {RenderValue(balance)})",
            world =>
                world.Save(
                    new SaveHookRegistry().Add(
                        new RewritingHook<CustomerEntity>(customer => customer.Balance = balance)
                    )
                ),
            false,
            []
        );

    /// <summary>組み立てを保存した結果として Mapper の AcceptSaved で受け入れる手</summary>
    private static RowEditStep AcceptBuilt(params RowEditExpect[] expects) =>
        new("AcceptSaved(built)", world => world.AcceptBuilt(), false, expects);

    /// <summary>次の保存の手（組み立て直してフックなしで保存する。受け入れない）</summary>
    private static RowEditStep SaveNext() => new("SaveNext", world => world.SaveNext(), false, []);

    /// <summary>欄へ入力する手（確定値の期待を書かない。同じ値の別の綴り・変換できない入力に使う）</summary>
    private static RowEditStep Type(RowEditTarget target, string text) =>
        new($"Type({target}, {text})", world => world.Edit(target, text), false, []);

    /// <summary>根の Name の欄へ入力する手</summary>
    private static RowEditStep EditName(string text) =>
        new($"EditName({text})", world => world.Root.BindingName = text, false, []);

    /// <summary>根の Name の確定値が変わるたびに Balance の確定値へ値を書かせる手（OnConfirmedValueChanged）</summary>
    private static RowEditStep DeriveBalanceOnNameEdit(decimal balance) =>
        new(
            $"BalanceOnNameEdit = {RenderValue(balance)}",
            world => world.Root.BalanceOnNameEdit = balance,
            false,
            []
        );

    /// <summary>
    /// 組み立ての後に削除を取り消した行の受け入れ（6 回目の効果測定の API の区切り F-a1 の #7：受け入れが行の編集を打ち切らず、
    /// 後の CancelEdit が Added を写しへ戻していた）で足した行の札（台帳の項目 m6api-a1-undo-delete-abandon-edit）
    /// </summary>
    private static readonly RowTag UndoDeleteAbandon = RowTag.Ledger(
        "m6api-a1-undo-delete-abandon-edit"
    );

    /// <summary>
    /// 受け入れが組み立ての後の入力を戻すときの値の扱い（6 回目の効果測定の API の区切り F-a1 の #1：戻した入力が読み戻した値・
    /// コードが書いた値を上書きしていた）で足した行の札（台帳の項目 m6api-a1-accept-restore-input）
    /// </summary>
    private static readonly RowTag AcceptRestoreInput = RowTag.Ledger(
        "m6api-a1-accept-restore-input"
    );

    /// <summary>手の後の値と RowState の期待</summary>
    private static RowEditFinal Final(RowEditTarget target, string value, RowState rowState) =>
        new(target, value, rowState);

    private static IEnumerable<ScenarioRow<EditModelRowEditCase>> RowEditRows() =>
        [
            new(
                "begin",
                null,
                "BeginEditで IsEditing が true になり通知が 1 回出る",
                new([Begin(R, Expect(R, true, 1))], [Final(R, "100", RowState.Unchanged)])
            ),
            new(
                "begin-twice",
                null,
                "編集中の BeginEdit は印を変えず通知を出さない",
                new([Begin(R, Expect(R, true, 1)), Begin(R, Expect(R, true, 0))], [])
            ),
            new(
                "end",
                null,
                "EndEditで IsEditing が false になり通知が 1 回出て値は残る",
                new(
                    [Begin(R, Expect(R, true, 1)), Edit(R, "50"), End(R, Expect(R, false, 1))],
                    [Final(R, "50", RowState.Updated)]
                )
            ),
            new(
                "end-without-begin",
                null,
                "編集中でない EndEdit は通知を出さない",
                new([End(R, Expect(R, false, 0))], [])
            ),
            new(
                "cancel",
                null,
                "CancelEditで IsEditing が false になり通知が 1 回出て値と RowState が戻る",
                new(
                    [Begin(R, Expect(R, true, 1)), Edit(R, "50"), Cancel(R, Expect(R, false, 1))],
                    [Final(R, "100", RowState.Unchanged)]
                )
            ),
            new(
                "cancel-without-begin",
                null,
                "編集中でない CancelEdit は通知を出さない",
                new([Cancel(R, Expect(R, false, 0))], [])
            ),
            new(
                "load-abandons",
                null,
                "行の編集中の読み込みは編集を打ち切り、後の CancelEdit は読み込んだ値を巻き戻さない",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        Load(99m, Expect(R, false, 1)),
                        Cancel(R, Expect(R, false, 0)),
                    ],
                    [Final(R, "99", RowState.Unchanged)]
                )
            ),
            new(
                "load-without-edit",
                null,
                "編集中でない読み込みは IsEditing の通知を出さない",
                new([Load(99m, Expect(R, false, 0))], [Final(R, "99", RowState.Unchanged)])
            ),
            new(
                "restart-after-load",
                null,
                "読み込みの後に始めた行の編集の CancelEdit は読み込んだ値へ戻る",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        Load(99m, Expect(R, false, 1)),
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "70"),
                        Cancel(R, Expect(R, false, 1)),
                    ],
                    [Final(R, "99", RowState.Unchanged)]
                )
            ),
            new(
                "accept-saved-abandons",
                null,
                "書いた行の AcceptSaved は行の編集を打ち切り、後の CancelEdit は受け入れを巻き戻さない",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        AcceptSaved(Expect(R, false, 1)),
                        Cancel(R, Expect(R, false, 0)),
                    ],
                    [Final(R, "50", RowState.Unchanged)]
                )
            ),
            new(
                "accept-saved-skipped-keeps",
                null,
                "フックが飛ばした行の AcceptSaved は状態を変えないので行の編集を打ち切らず、CancelEdit は戻す",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        AcceptSavedRootSkipped(Expect(R, true, 0)),
                        Cancel(R, Expect(R, false, 1)),
                    ],
                    [Final(R, "100", RowState.Unchanged)]
                )
            ),
            new(
                "accept-saved-without-edit",
                null,
                "編集中でない AcceptSaved は IsEditing の通知を出さない",
                new([AcceptSaved(Expect(R, false, 0))], [Final(R, "100", RowState.Unchanged)])
            ),
            new(
                "accept-saved-abandons-child",
                null,
                "AcceptSaved は書いた単一の子の行の編集も打ち切る",
                new(
                    [
                        Begin(P, Expect(P, true, 1)),
                        Edit(P, "bio-2"),
                        AcceptSaved(Expect(P, false, 1)),
                        Cancel(P, Expect(P, false, 0)),
                    ],
                    [Final(P, "bio-2", RowState.Unchanged)]
                )
            ),
            new(
                "accept-changes-abandons",
                null,
                "AcceptChanges は行の編集を打ち切り、後の CancelEdit は受け入れを巻き戻さない",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        AcceptChanges(true, Expect(R, false, 1)),
                        Cancel(R, Expect(R, false, 0)),
                    ],
                    [Final(R, "50", RowState.Unchanged)]
                )
            ),
            new(
                "accept-changes-abandons-updated-row",
                null,
                "編集を始める前から Updated の行でも、AcceptChanges の後の CancelEdit は値も RowState も編集前へ戻さない",
                new(
                    [
                        Edit(R, "40"),
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        AcceptChanges(true, Expect(R, false, 1)),
                        Cancel(R, Expect(R, false, 0)),
                    ],
                    [Final(R, "50", RowState.Unchanged)]
                )
            ),
            new(
                "accept-changes-without-edit",
                null,
                "編集中でない AcceptChanges は IsEditing の通知を出さない",
                new([AcceptChanges(true, Expect(R, false, 0))], [])
            ),
            new(
                "restart-after-accept-changes",
                null,
                "AcceptChanges の後に始めた行の編集の CancelEdit は受け入れた値へ戻る",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        AcceptChanges(true, Expect(R, false, 1)),
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "70"),
                        Cancel(R, Expect(R, false, 1)),
                    ],
                    [Final(R, "50", RowState.Unchanged)]
                )
            ),
            new(
                "accept-changes-abandons-children",
                null,
                "子も受け入れる AcceptChanges は単一の子とコレクションの要素の行の編集を打ち切る",
                new(
                    [
                        Begin(P, Expect(P, true, 1)),
                        Edit(P, "bio-2"),
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        AcceptChanges(true, Expect(P, false, 1), Expect(O, false, 1)),
                        Cancel(P, Expect(P, false, 0)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(P, "bio-2", RowState.Unchanged), Final(O, "memo-2", RowState.Unchanged)]
                )
            ),
            new(
                "accept-changes-without-children-keeps",
                null,
                "子を受け入れない AcceptChanges は子の行の編集を打ち切らず、子の CancelEdit は戻す",
                new(
                    [
                        Begin(P, Expect(P, true, 1)),
                        Edit(P, "bio-2"),
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        AcceptChanges(false, Expect(P, true, 0), Expect(O, true, 0)),
                        Cancel(P, Expect(P, false, 1)),
                        Cancel(O, Expect(O, false, 1)),
                    ],
                    [Final(P, "bio", RowState.Unchanged), Final(O, "memo", RowState.Unchanged)]
                )
            ),
            new(
                "collection-accept-changes-abandons",
                null,
                "コレクションの AcceptChanges は要素の行の編集を打ち切る",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        CollectionAcceptChanges(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(O, "memo-2", RowState.Unchanged)]
                )
            ),
            new(
                "begin-hook-throws",
                null,
                "BeginEdit のフックが投げても IsEditing は true で通知は 1 回出る",
                new([Throwing("BeginEdit", model => model.BeginEdit(), Expect(R, true, 1))], [])
            ),
            new(
                "end-hook-throws",
                null,
                "EndEdit のフックが投げても IsEditing は false で通知は 1 回出る",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Throwing("EndEdit", model => model.EndEdit(), Expect(R, false, 1)),
                    ],
                    []
                )
            ),
            new(
                "cancel-hook-throws",
                null,
                "CancelEdit のフックが投げても IsEditing は false で通知は 1 回出る",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Edit(R, "50"),
                        Throwing("CancelEdit", model => model.CancelEdit(), Expect(R, false, 1)),
                    ],
                    []
                )
            ),
            new(
                "begin-notifies-after-snapshot",
                null,
                "BeginEdit の通知はスナップショットの後に出るので、通知で変えた値も CancelEdit で戻る",
                new(
                    [Begin(R, Expect(R, true, 1)), Cancel(R, Expect(R, false, 1))],
                    [Final(R, "100", RowState.Unchanged)],
                    world =>
                    {
                        if (world.Root.IsEditing)
                        {
                            world.Observed.Add("changed-on-begin");
                            world.Root.BindingBalance = "7";
                        }
                    },
                    ["changed-on-begin"]
                )
            ),
            new(
                "cancel-notifies-after-restore",
                null,
                "CancelEdit の通知は値を戻した後に出る",
                new(
                    [Begin(R, Expect(R, true, 1)), Edit(R, "50"), Cancel(R, Expect(R, false, 1))],
                    [Final(R, "100", RowState.Unchanged)],
                    world =>
                    {
                        if (!world.Root.IsEditing)
                        {
                            world.Observed.Add(RenderValue(world.Root.Balance));
                        }
                    },
                    ["100"]
                )
            ),
            new(
                "remove-abandons-saved-row",
                null,
                "保存済みの要素を行の編集中に外すと編集を打ち切り、後の CancelEdit は削除の印も入力も戻さない",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        RemoveOrder(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(O, "memo-2", RowState.Removed)],
                    ExpectedRemovedCount: 1
                )
            ),
            new(
                "remove-abandons-new-row",
                null,
                "新しい行を行の編集中に外すと編集を打ち切り、後の CancelEdit は入力を戻さない（追跡しない）",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        RemoveOrder(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(O, "memo-2", RowState.Added)],
                    NewOrder: true,
                    ExpectedRemovedCount: 0
                )
            ),
            new(
                "remove-without-edit",
                null,
                "編集中でない要素を外しても IsEditing の通知は出ない",
                new(
                    [RemoveOrder(Expect(O, false, 0))],
                    [Final(O, "memo", RowState.Removed)],
                    ExpectedRemovedCount: 1
                )
            ),
            new(
                "replace-abandons-replaced-row",
                null,
                "インデクサで置き換えた要素の行の編集を打ち切り、後の CancelEdit は削除の印も入力も戻さない",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        ReplaceOrder(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(O, "memo-2", RowState.Removed)],
                    ExpectedRemovedCount: 1
                )
            ),
            new(
                "clear-abandons",
                null,
                "Clear は外した要素の行の編集を打ち切り、後の CancelEdit は入力も RowState も戻さない（Clear は追跡しない）",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Edit(O, "memo-2"),
                        ClearOrders(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                    ],
                    [Final(O, "memo-2", RowState.Updated)],
                    ExpectedRemovedCount: 0
                )
            ),
            new(
                "view-edit-item-remove",
                null,
                "実 WPF の ListCollectionView が編集中の要素の取り外しで呼ぶ CancelEdit は、削除の印も入力も戻さない",
                new(
                    [ViewEditItemThenRemove(Expect(O, false, 2))],
                    [Final(O, "memo-2", RowState.Removed)],
                    ExpectedObserved: ["view-editing=False"],
                    ExpectedRemovedCount: 1
                )
            ),
            new(
                "undo-delete-root-abandons",
                null,
                "組み立ての後に削除を取り消した根の受け入れは行の編集を打ち切り、後の CancelEdit は Added を戻さず次の保存が挿入する",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Mark(R),
                        BuildForSave(),
                        Cancel(R, Expect(R, false, 1)),
                        Begin(R, Expect(R, true, 1)),
                        Save(),
                        AcceptBuilt(Expect(R, false, 1)),
                        Cancel(R, Expect(R, false, 0)),
                        SaveNext(),
                    ],
                    [Final(R, "100", RowState.Added)],
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = UndoDeleteAbandon,
            },
            new(
                "undo-delete-root-without-edit",
                null,
                "組み立ての後に削除を取り消した根の受け入れは、行の編集が無くても根を Added にし次の保存が挿入する",
                new(
                    [
                        Begin(R, Expect(R, true, 1)),
                        Mark(R),
                        BuildForSave(),
                        Cancel(R, Expect(R, false, 1)),
                        Save(),
                        AcceptBuilt(),
                        SaveNext(),
                    ],
                    [Final(R, "100", RowState.Added)],
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = RowTag.Control(
                    "undo-delete-root-abandons",
                    "削除を取り消した根に行の編集が開いていない受け入れ（打ち切る編集が無い）は、根を Added にして次の保存が挿入する"
                ),
            },
            new(
                "undo-delete-child-abandons",
                null,
                "組み立ての後に戻した要素の受け入れは行の編集を打ち切り、後の CancelEdit は Added を戻さず次の保存が挿入する",
                new(
                    [
                        RemoveOrder(),
                        BuildForSave(),
                        RestoreOrder(),
                        Begin(O, Expect(O, true, 1)),
                        Save(),
                        AcceptBuilt(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                        SaveNext(),
                    ],
                    [Final(O, "memo", RowState.Added)],
                    ExpectedRemovedCount: 0,
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = UndoDeleteAbandon,
            },
            new(
                "undo-delete-child-without-edit",
                null,
                "組み立ての後に戻した要素の受け入れは、行の編集が無くても要素を Added にし次の保存が挿入する",
                new(
                    [
                        RemoveOrder(),
                        BuildForSave(),
                        RestoreOrder(),
                        Save(),
                        AcceptBuilt(),
                        SaveNext(),
                    ],
                    [Final(O, "memo", RowState.Added)],
                    ExpectedRemovedCount: 0,
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = RowTag.Control(
                    "undo-delete-child-abandons",
                    "戻した要素に行の編集が開いていない受け入れ（打ち切る編集が無い）は、要素を Added にして次の保存が挿入する"
                ),
            },
            new(
                "undo-delete-set-aside-abandons",
                null,
                "削除を保存した外した要素の受け入れは行の編集を打ち切り、戻した後の CancelEdit は Added を戻さず次の保存が挿入する",
                new(
                    [
                        RemoveOrder(),
                        BuildForSave(),
                        Begin(O, Expect(O, true, 1)),
                        Save(),
                        AcceptBuilt(Expect(O, false, 1)),
                        RestoreOrder(),
                        Cancel(O, Expect(O, false, 0)),
                        SaveNext(),
                    ],
                    [Final(O, "memo", RowState.Added)],
                    ExpectedRemovedCount: 0,
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = UndoDeleteAbandon,
            },
            new(
                "undo-delete-descendant-abandons",
                null,
                "削除を取り消した根の下の削除の印の要素の受け入れは行の編集を打ち切り、後の CancelEdit は捨てる新しい行の印を戻さない",
                new(
                    [
                        Begin(O, Expect(O, true, 1)),
                        Mark(O),
                        Begin(R, Expect(R, true, 1)),
                        Mark(R),
                        BuildForSave(),
                        Cancel(R, Expect(R, false, 1)),
                        Save(),
                        AcceptBuilt(Expect(O, false, 1)),
                        Cancel(O, Expect(O, false, 0)),
                        SaveNext(),
                    ],
                    [Final(R, "100", RowState.Added), Final(O, "memo", RowState.Removed)],
                    ExpectedStore: ["customers/1 balance=100", "profiles/10"]
                )
            )
            {
                Tag = UndoDeleteAbandon,
            },
            new(
                "undo-delete-descendant-without-edit",
                null,
                "削除を取り消した根の下の削除の印の要素は、行の編集が無くても捨てる新しい行になり次の保存が挿入しない",
                new(
                    [
                        Mark(O),
                        Begin(R, Expect(R, true, 1)),
                        Mark(R),
                        BuildForSave(),
                        Cancel(R, Expect(R, false, 1)),
                        Save(),
                        AcceptBuilt(),
                        SaveNext(),
                    ],
                    [Final(R, "100", RowState.Added), Final(O, "memo", RowState.Removed)],
                    ExpectedStore: ["customers/1 balance=100", "profiles/10"]
                )
            )
            {
                Tag = RowTag.Control(
                    "undo-delete-descendant-abandons",
                    "削除の印の要素に行の編集が開いていない受け入れ（打ち切る編集が無い）は、要素を捨てる新しい行にし次の保存が挿入しない"
                ),
            },
            new(
                "accept-saved-input-same-value-hook-rewrites",
                null,
                "組み立ての後に打った同じ値の別の綴りは、保存のフックが DB に別の値を書いたら受け入れで DB の値に負け、入力も DB の値になる",
                new(
                    [
                        EditName("customer-2"),
                        BuildForSave(),
                        Type(R, "100.0"),
                        SaveRewritingBalance(99m),
                        AcceptBuilt(),
                    ],
                    [Final(R, "99", RowState.Unchanged) with { Input = "99", InputError = false }],
                    ExpectedStore: ["customers/1 balance=99", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = AcceptRestoreInput,
            },
            new(
                "accept-saved-input-same-value-keeps-spelling",
                null,
                "組み立ての後に打った同じ値の別の綴りは、DB も同じ値なら受け入れの後も綴りのまま残る",
                new(
                    [
                        EditName("customer-2"),
                        BuildForSave(),
                        Type(R, "100.0"),
                        Save(),
                        AcceptBuilt(),
                    ],
                    [
                        Final(R, "100", RowState.Unchanged) with
                        {
                            Input = "100.0",
                            InputError = false,
                        },
                    ],
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = RowTag.Control(
                    "accept-saved-input-same-value-hook-rewrites",
                    "DB が画面と同じ値を持つとき、同じ値になる別の綴りの入力は受け入れの後も綴りのまま残る"
                ),
            },
            new(
                "accept-saved-input-unconvertible-keeps-error",
                null,
                "組み立ての後に打った変換できない入力は、DB の値を読み戻した後も入力と変換のエラーのまま残る",
                new(
                    [
                        EditName("customer-2"),
                        BuildForSave(),
                        Type(R, "abc"),
                        SaveRewritingBalance(99m),
                        AcceptBuilt(),
                    ],
                    [Final(R, "99", RowState.Unchanged) with { Input = "abc", InputError = true }],
                    ExpectedStore: ["customers/1 balance=99", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = RowTag.Control(
                    "accept-saved-input-same-value-hook-rewrites",
                    "変換できない入力は確定値を変えないので、保存のフックが DB に別の値を書いても受け入れの後に入力と変換のエラーが残る"
                ),
            },
            new(
                "accept-saved-input-derived-value",
                null,
                "OnConfirmedValueChanged が値を書いた列の古い入力は、受け入れで書いた値に負け、入力もその値になる",
                new(
                    [
                        DeriveBalanceOnNameEdit(50m),
                        BuildForSave(),
                        Type(R, "80"),
                        EditName("customer-2"),
                        Save(),
                        AcceptBuilt(),
                    ],
                    [Final(R, "50", RowState.Updated) with { Input = "50", InputError = false }],
                    ExpectedStore: ["customers/1 balance=100", "orders/100", "profiles/10"]
                )
            )
            {
                Tag = AcceptRestoreInput,
            },
        ];
}
