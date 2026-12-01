using System;
using System.Collections.Generic;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary><see cref="EditModelScenarioTests"/> の表と行</summary>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-sibling：コレクション内の重複の検出</summary>
    internal static ScenarioTable<EditModelSiblingCase> Siblings =>
        new(EngineIds.GeneratedRuntime, SiblingRows());

    /// <summary>em-db-error：確定値の編集で DB 照合の重複エラーが取り下げられる</summary>
    internal static ScenarioTable<EditModelDbErrorCase> DbErrors =>
        new(EngineIds.GeneratedRuntime, DbErrorRows());

    private const string BindingMemo = nameof(OrderEditModel.BindingMemo);
    private const string BindingCustomerId = nameof(OrderEditModel.BindingCustomerId);
    private const string BindingAmount = nameof(OrderEditModel.BindingAmount);

    // フィクスチャの orders には単一列制約 UQ_orders_memo（NULL 許容列）と複合制約（customer_id＋amount）がある
    private static IEnumerable<ScenarioRow<EditModelSiblingCase>> SiblingRows() =>
        [
            // 同じ値の組を持つ要素すべてに重複エラーが登録される（登録先は構成列のバインディングプロパティ）。
            // 重複していない列（確定値プロパティそのもの）には登録しない
            new(
                "sibling-duplicate-registers-on-every-member",
                null,
                "コレクション内の重複が全要素へ登録される",
                new(
                    [
                        new(10, 1, 100m, "apple pie"),
                        new(11, 2, 50m, "apple pie"),
                        new(12, 3, 20m, "banana"),
                    ],
                    null,
                    false,
                    [
                        new(0, BindingMemo, 1),
                        new(1, BindingMemo, 1),
                        new(2, BindingMemo, 0),
                        new(0, nameof(OrderEditModel.Memo), 0),
                    ]
                )
            ),
            // 複合制約は構成列すべてが一致したときだけ、全構成列のバインディングプロパティへ登録される。
            // 単一列制約（memo）は重複していないのでエラーなし
            new(
                "sibling-composite-registers-on-all-columns",
                null,
                "複合制約の重複は全構成列へ登録される",
                new(
                    [new(10, 1, 100m, "apple pie"), new(11, 1, 100m, "banana")],
                    null,
                    false,
                    [
                        new(0, BindingCustomerId, 1),
                        new(0, BindingAmount, 1),
                        new(1, BindingCustomerId, 1),
                        new(0, BindingMemo, 0),
                    ]
                )
            ),
            // 構成列の値に null を含む組は判定対象外（未入力の memo が並んでも重複にならない）
            new(
                "sibling-null-member-not-duplicate",
                null,
                "NULL を含む組は重複判定から外れる",
                new(
                    [new(10, 1, 100m, string.Empty), new(11, 2, 50m, string.Empty)],
                    null,
                    true,
                    [new(0, BindingMemo, 0), new(1, BindingMemo, 0)]
                )
            ),
            // 削除対象（RowState.Removed）の要素は比較から外れる
            new(
                "sibling-removed-element-excluded",
                null,
                "削除対象の要素は重複判定から外れる",
                new(
                    [new(10, 1, 100m, "apple pie"), new(11, 2, 50m, "apple pie")],
                    1,
                    true,
                    [new(0, BindingMemo, 0)]
                )
            ),
            // ===== 比較子の差し替え（大文字小文字だけが違う値・複数列の制約・上書きの順） =====
            // 既定（比較子なし）は序数の構造の等価なので、大文字小文字だけが違う値は重複にならない
            new(
                "sibling-comparer-default-case-only-difference-not-duplicate",
                null,
                "比較子を差し替えなければ、大文字小文字だけが違う値は重複にならない（序数）",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc")],
                    null,
                    true,
                    [new(0, BindingMemo, 0), new(1, BindingMemo, 0)]
                )
            ),
            // 全体の比較子で大文字小文字を無視すると両行に重複が付く。序数のハッシュは "ABC" と "abc" で違うので、
            // 組の比較子が列の比較子のハッシュを使わなければ同じ組に入らず、この行が赤になる
            new(
                "sibling-comparer-global-ignore-case-registers-on-both",
                null,
                "全体の比較子（ForStrings・大文字小文字を無視）で、大文字小文字だけが違う値の両行に重複が付く",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc"), new(12, 3, 20m, "abd")],
                    null,
                    false,
                    [new(0, BindingMemo, 1), new(1, BindingMemo, 1), new(2, BindingMemo, 0)],
                    new(Global: IgnoreCase)
                )
            ),
            new(
                "sibling-comparer-global-null-member-not-duplicate",
                null,
                "全体の比較子を設定しても、NULL を含む組は重複判定から外れる",
                new(
                    [new(10, 1, 100m, string.Empty), new(11, 2, 50m, string.Empty)],
                    null,
                    true,
                    [new(0, BindingMemo, 0), new(1, BindingMemo, 0)],
                    new(Global: IgnoreCase)
                )
            ),
            new(
                "sibling-comparer-global-removed-element-excluded",
                null,
                "全体の比較子を設定しても、削除対象の要素は重複判定から外れる",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc")],
                    1,
                    true,
                    [new(0, BindingMemo, 0)],
                    new(Global: IgnoreCase)
                )
            ),
            // 複合制約（customer_id＋amount）は、全列が比較子の下で一致したときだけ重複になる
            new(
                "sibling-comparer-global-composite-all-members-match",
                null,
                "全体の比較子（decimal を整数部で比べる）の下で複合制約の全列が一致すると、全構成列へ重複が付く",
                new(
                    [new(10, 1, 100.2m, "apple"), new(11, 1, 100.7m, "banana")],
                    null,
                    false,
                    [
                        new(0, BindingCustomerId, 1),
                        new(0, BindingAmount, 1),
                        new(1, BindingAmount, 1),
                        new(0, BindingMemo, 0),
                    ],
                    new(Global: IntegralPartDecimalComparer.Instance)
                )
            ),
            new(
                "sibling-comparer-global-composite-one-member-differs",
                null,
                "全体の比較子の下で一致するのが複合制約の一部の列だけなら、重複にならない",
                new(
                    [new(10, 1, 100.2m, "apple"), new(11, 2, 100.7m, "banana")],
                    null,
                    true,
                    [new(0, BindingAmount, 0), new(1, BindingAmount, 0)],
                    new(Global: IntegralPartDecimalComparer.Instance)
                )
            ),
            // 設定してから戻すと、既定の行（sibling-comparer-default-case-only-difference-not-duplicate）と同じ結果になる
            new(
                "sibling-comparer-global-restored-returns-default",
                null,
                "全体の比較子を設定してから null へ戻すと、元の挙動（大文字小文字だけが違う値は重複でない）に戻る",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc")],
                    null,
                    true,
                    [new(0, BindingMemo, 0), new(1, BindingMemo, 0)],
                    new(Global: IgnoreCase, RestoreBeforeValidate: true)
                )
            ),
            // EditModel の上書きは制約と列ごとに比較子を選べる：memo の制約だけ大文字小文字を無視する
            new(
                "sibling-comparer-per-model-member-ignore-case",
                null,
                "EditModel の上書きが memo の制約の列にだけ返した比較子で、大文字小文字だけが違う memo が重複になる",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc")],
                    null,
                    false,
                    [new(0, BindingMemo, 1), new(1, BindingMemo, 1)],
                    new(
                        PerModel: static (constraint, memberIndex) =>
                            constraint.ConstraintName == "UQ_orders_memo" && memberIndex == 0
                                ? IgnoreCase
                                : null
                    )
                )
            ),
            // 上書きは全体の比較子より優先する：全体で大文字小文字を無視しても、上書きが null（構造の等価）を返せば重複でない
            new(
                "sibling-comparer-per-model-overrides-global",
                null,
                "EditModel の上書きが null を返すと、全体の比較子があっても既定の構造の等価で比べる",
                new(
                    [new(10, 1, 100m, "ABC"), new(11, 2, 50m, "abc")],
                    null,
                    true,
                    [new(0, BindingMemo, 0), new(1, BindingMemo, 0)],
                    new(Global: IgnoreCase, PerModel: static (_, _) => null)
                )
            ),
        ];

    /// <summary>大文字小文字を無視して文字列を比べる比較子（既製の ForStrings）</summary>
    private static readonly IEqualityComparer<object?> IgnoreCase =
        EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase);

    // 照合したのは編集前の値なので、値が変われば結論は無効になる。複合制約は構成列すべての組で判定して
    // いるため、1 列でも変われば同じモデルの DB 由来所見はすべて取り下げる
    private static IEnumerable<ScenarioRow<EditModelDbErrorCase>> DbErrorRows() =>
        [
            // 重複していた欄そのものを編集する（バインディング経由＝確定値まで変わる）
            new(
                "db-error-cleared-by-editing-same-column",
                null,
                "確定値を編集すると DB 由来の重複エラーが解消される",
                new(BindingMemo, model => model.BindingMemo = "banana", true)
            ),
            // 複合制約（customer_id + amount）の違反は先頭の構成列へ載る。組のもう一方の列を編集する
            new(
                "db-error-cleared-by-editing-other-column",
                null,
                "複合制約の別列を編集しても DB 由来の重複エラーが残らない",
                new(BindingCustomerId, model => model.BindingAmount = "999", false)
            ),
        ];
}
