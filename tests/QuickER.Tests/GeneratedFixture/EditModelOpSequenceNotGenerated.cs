using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// EditModel の操作の列の生成器（<see cref="EditModelOpSequence"/>）が作らない形の宣言。Id のうち段 1〜3 の因子で表せる 4 つは、
/// 次元表の作らない形の規則（<see cref="EditModelOpDimensions.ExclusionOf"/>）が同じ Id で外し、網羅しない組の一覧もその Id から作る
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class EditModelOpSequenceNotGenerated
{
    /// <summary>
    /// 作らない形の受け入れの根拠の範囲（EditModel の領域の範囲の全体＝組み立て × 呼び出し手）。受け入れの理由はどれも製品の生成コードと
    /// docs の事実で、組み立ての種類と呼び出し手に依らない
    /// </summary>
    private static readonly EvidenceScope WholeScope = EvidenceScope.All(
        ScopeBox.Of(
            ("build", ["display-build", "save-build"]),
            ("caller", ["data-binding", "code"])
        )
    );

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "EditModelOpSequence",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelOps")],
            [
                NotGenerated
                    .Accepted(
                        "deleted-parent-with-released-children",
                        "孫の群で、明細を Clear で手放した後（または前）に親の注文を外す",
                        "Clear で手放した保存済みの明細は削除の追跡から外れ、親の注文だけを消す保存になる。インメモリは外部キーを検査しない"
                            + "（docs のインメモリの節「実 DB との既知の乖離」）ので、子を残して親を消す保存の結果が実 DB（NO ACTION で断る）と割れる",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "accept-changes-after-later-change",
                        "保存用の組み立ての後に行を変える段 2 の手（編集・Removed・コレクションから外す・戻す・もう一方の親へ移す・行の編集の取り消し）の後に AcceptChanges で受け入れる",
                        "AcceptChanges は保存の結果を見ずに全部を受け入れる別物（src/QuickER.Runtime/CLAUDE.md「AcceptSaved」）で、保存に入っていない"
                            + "変更も確定する。店と画面の食い違いは仕様どおりで、判定役が表明する性質（店が画面の意図と一致する）が成り立たない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "three-or-more-moves",
                        "段 1 の 3 手以上の列",
                        "判定役の行の状態（画面にある・追跡中・手放した・外れた × Removed の印）は 2 手の順序つきの組で全部に届き、3 手目は"
                            + "同じ状態からの同じ手になる。外している間の編集（外す・編集の 2 手）を持つ行への 3 手目（戻す・Clear・行の編集の"
                            + "取り消し）は位置 F の手が足す。手を重ねた形の深さは段 2 と段 4 が足す",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "moves-on-other-rows",
                        "対象と親のほかの行（兄弟の要素）への個別の手（編集・印・取り外し）",
                        "編集・印・取り外しは手を当てた行の値と状態と追跡だけを変え、兄弟の行を読み書きしない。兄弟の行の状態に届く操作は、一覧全体の手（Clear）と、"
                            + "一覧全体を歩く保存の受け入れの 2 つで、Clear は手に、兄弟の実体だけを渡した受け入れは段 3 の 2 回に分ける保存"
                            + "（AcceptSavedInTwoSaves）に入れている",
                        "`GeneratedRuntime/EditModelOps`"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "two-saves-without-target",
                        "2 回に分ける保存（AcceptSavedInTwoSaves）で、組み立てに対象の実体が無い列（足して消した新しい行・外した新しい行・Clear で手放した行）",
                        "2 回目に保存する実体が無いので、1 回目の保存と受け入れだけの列になり、1 回で保存する列（AcceptSaved）と同じ呼び出しになる。"
                            + "投げた保存の記録が残ったまま組み立て直しが外した新しい行（組み立ての記録があり、最後の組み立てに居ない）は、"
                            + "ほかの行の受け入れで去ることを決まった形の行が見る",
                        "`table:EditModelScenarios`（行 `rebuild-left-out-new-row-leaves` / `rebuild-left-out-tracked-new-row-leaves`）"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "moves-across-roots",
                        "別々に保存する 2 つの根の間で行を移す・子の一覧ごと差し替える手",
                        "世界は 1 つの根（か根のコレクション）を 1 回で組み立てるので、移した行の元の親と先の親はいつも同じ保存に入る。元と先を別々に保存"
                            + "して受け入れる順番と、行を入れる 6 つの入口は、決まった形の行が受け持つ",
                        "`table:EditModelScenarios`（行 `move-saved-target-first` / `move-saved-source-first` / `move-after-build-other-parent-accept-waits` / `list-replaced-after-build-settles`）"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "other-implementations",
                        "EF Core 版・QuickER 版（ADO）・リモートの Repository での保存",
                        "EditModel と Mapper は実装先に依らない同じ生成コード（_03_EditModelsAndMappers.scriban）で、Repository は組み立てた実体の行の"
                            + "状態だけを読む。受け入れが読むのは保存の後の実体の行の状態（書いた行は削除でなく変更なし＝!HasChanges、飛ばした行は"
                            + "保存の前のまま、削除は Removed）だけで、この状態は実装先どうしの一致が手ごとの観点 slots（呼び出し側のグラフの行ごとの"
                            + " RowState と列の値）でインメモリ・QuickER 版・EF Core・リモートの間で比べている。実装先ごとのグラフ保存の違いもそちらが受け持つ",
                        "`GeneratedRuntime/Parity`"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "restore-after-refused-accept",
                        "受け入れの前に保存用の組み立てをもう一度行い、Mapper の AcceptSaved で受け入れる列（段 2 の B-SB × AcceptSaved・"
                            + "AcceptSavedSkippingDeletes）の段 4（受け入れの後の戻しとその後の手）",
                        "保存した実体は最後の組み立てでないので、根の受け入れは断られ、コレクションの受け入れは記録に無い実体の要素を残す"
                            + "（src/QuickER.Runtime/CLAUDE.md「AcceptSaved」）。ランナー（EditModelOpRunner）は断りの確認と最後の組み立ての実体での"
                            + "受け入れ直しで列を止める。受け入れ直した EditModel は店と食い違い、断られた受け入れの後の戻しは製品の振る舞いに無いので、"
                            + "段 4 の判定役の期待が定義できない。断りの確認は段 3 までの列が受け持つ（作って網羅に数える）",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated.Pending(
                    "single-child-under-restored-element",
                    "削除を保存したコレクションの要素を戻すとき、その要素の単一のカスケード子に削除の印がある",
                    "（未起動）コレクションの要素が単一のカスケード子を持つ世界",
                    "3 つの世界（QueryFixture・InMemoryFixture・ConcurrencyFixture）で単一のカスケード子を持つのは根の顧客（profile）だけで、"
                        + "コレクションの要素は単一の子を持たない。戻した要素の単一の子の腕（ChildLink.ForSingle の MarkDescendantAdded）は"
                        + "コレクションの子の腕と同じ 1 手を呼ぶが、エンジンからは届かない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Pending(
                    "new-root",
                    "保存していない根（Added の根）から始める根の群",
                    "（未起動）新しい根の群",
                    "根の群は 3 階層の世界の保存済みの顧客 1 つだけで、保存していない根から始める世界が無い。新しい根を削除の印のまま"
                        + "保存用に組み立てたときの実体（コレクションの要素なら捨てる新しい行として組み立てから外れる）と、その後の取り消しの"
                        + "受け入れの期待を判定役がまだ持たない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Pending(
                    "hook-rewrites-saved-values",
                    "Save フックが保存の中で列の値を書き換える保存と、開いた行の編集を残したまま組み立ての後に削除を取り消す列の、受け入れの後の CancelEdit",
                    "後の区切り（EditModel の生成器の手）",
                    "世界の Save フックは値を書き換えないので、受け入れが組み立ての後の入力を戻すときの、確定値が勝つ腕・同じ値の別の綴りを残す"
                        + "腕は、エンジンの列では赤にならない。受け入れの後の CancelEdit（段 4 の CE）は、受け入れの直前に対象の行の編集が開いていた"
                        + "列にだけ作り、開いた編集を持つ行の削除は印で付けるので、削除を CancelEdit で取り消した後に始めた 2 つ目の行の編集"
                        + "は持たない。どちらも決まった形の行が受け持つ",
                    "`table:EditModelScenarios`（行 `undo-delete-root-abandons` / `undo-delete-child-abandons` / `undo-delete-set-aside-abandons` / `undo-delete-descendant-abandons` / `accept-saved-input-same-value-hook-rewrites` / `accept-saved-input-derived-value` / `accept-saved-input-same-value-keeps-spelling`）"
                ),
                NotGenerated.Pending(
                    "cancel-edit-begun-while-set-aside",
                    "対象を画面から外している間に行の編集を始め、戻すか移した後の、受け入れの後の CancelEdit",
                    "後の区切り（外している間の行の編集の写しの扱いを決める区切り）",
                    "行の編集の写しは外した行の状態（Removed）を持ち、行を戻しても移しても写しは変わらないので、その後の CancelEdit が行を Removed へ"
                        + "戻す。戻した形でも移した形でも、次の保存は断らずに行を黙って消す。外している間に始めた編集の CancelEdit が何へ戻すべきかを"
                        + " docs が決めていないので、判定役が期待を言えない",
                    NotGenerated.Unguarded
                ),
                NotGenerated
                    .Accepted(
                        "accept-changes-on-deleted-root",
                        "このエンジンの根の群で、根の削除を保存した後に AcceptChanges で受け入れる（居場所の列の族「受け入れの入口」は作る）",
                        "AcceptChanges は保存の結果を見ずにこのモデルを Unchanged にする（AcceptChanges の XmlDoc の「marks this model Unchanged」と"
                            + "「This accepts every change without looking at the save.」）。根には保存した削除を取り出すコレクションが無いので、"
                            + "行の消えた根と子孫が Unchanged で画面に残り、表明 9（店に無いのに Unchanged の行が無い）が成り立たない。docs も、"
                            + "削除を保存したルートが Unchanged になることを書く（docs/code-generation-saving.md「Edit model save workflow」の AcceptChanges の"
                            + "段落・docs/code-generation-saving.ja.md「EditModel の保存ワークフロー」の同じ段落）。保存の後の受け入れは Mapper の AcceptSaved で、"
                            + "根は Removed のまま残る（作って網羅に数える）。根が Unchanged になることだけを例外にして、その後に戻した行と下の行が店へ"
                            + "戻るかは、居場所の列が見る",
                        "`GeneratedRuntime/EditModelAccepts`"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "self-reference-rows",
                        "このエンジンの世界での自己参照の表の行と、行を自分の下へ入れる手（自己参照の行を別の親へ移す列は、居場所の列の族「移動」が作る）",
                        "3 つの世界の表は型の違う親子だけで、行が自分の下に来る形を作れない。輪になる手は入れる時点で例外になり、列はそこで"
                            + "終わるので、手を重ねても新しい状態に届かない（src/QuickER.Runtime/CLAUDE.edit-model.md「自己参照の輪と親の親」）。輪にならない"
                            + "自己参照の行の手のうち、別の親へ移す入口と先の親の状態は居場所の列（`GeneratedRuntime/EditModelMoves`）が流す。入口ごとの"
                            + "断りと断られた後の戻し・保存は決まった形の行が受け持つ",
                        "`table:EditModelScenarios`"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "binary-edit-after-build",
                        "組み立ての後・受け入れの前にバイナリ（byte[]）の列を編集する",
                        "組み立ての後に編集した列かの判定は setter と同じ比べ方（ConfirmedValueEquals）で、値オブジェクトは値・配列は参照で比べる。エンジンの"
                            + "編集は文字列と値オブジェクト（ConcurrencyFixture の Note）の列で、判定の形は型に依らず 1 つ（列の表 EditModelColumns の"
                            + "値を写しと比べる）。時差だけの違いは CodegenCases の exec-edit-model-stored-values* が見る。配列は新しい配列の代入だけが setter を通るので、参照の比較で setter が変わったとみなす値と食い違わない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "handwritten-navigation",
                        "組み立てた実体のナビゲーション・行の状態を手で書き換えてから保存する",
                        "エンジンは EditModel の公開の操作から組み立てた実体だけを保存する。実体を手で組むグラフ保存は Repository の契約で、EditModel の操作の列ではない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "unconvertible-input-in-stage-1",
                        "段 1（最初の保存用の組み立ての前）に変換できない入力を打つ",
                        "段 1 の入力の後ろには段 1 の 2 手目と段 2 の手が続き、行の編集の取り消し（BE・CE・BR・BN）が入力を確定値から作り直す。"
                            + "docs/code-generation-saving.md「Edit model save workflow」は「CancelEdit puts the copy back」とだけ書き、写しに入力文字列と"
                            + "変換のエラーが入るかを書かない。受け入れの後の入力の列の比べる相手（保存の外の同じ入力を受け入れの後に当てた列＝"
                            + "表明 11）は、入力が組み立てまで残るかで変わり、判定役は入力の列を持たないので、後ろの手ごとに仕様から決められない。"
                            + "組み立ての時点で変換のエラーを持つ列を受け入れが残す腕は、後ろに組み立て直しだけが続く位置 F・R の変換できない入力"
                            + "（F-UC・R-UC）が同じ組み立ての写しを通して受け持つ",
                        "`GeneratedRuntime/EditModelOps`"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "collection-constructor",
                        "初期の要素の並びを渡すコンストラクタ（EditModelCollection(IEnumerable)）で、同じインスタンスを 2 回並べる",
                        "同じインスタンスを 2 回並べた並びは入れる時点で断られ、新しいコレクションができないので、列に続きが無い。重なりの無い並びを渡す"
                            + "コンストラクタ（保存済みの行を見せるだけの一覧）は、居場所の列（`GeneratedRuntime/EditModelPlaces`）が作る",
                        "`EditModelLifecycleTests.RangeEntrances_RefuseSameInstanceTwice`（行 `constructor-duplicate`）"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "handler-inserts-during-range",
                        "範囲の操作（AddRange・InsertRange）の途中で、CollectionChanged のハンドラが要素を入れる（範囲の残りを 1 つずつの検査に戻す腕）",
                        "世界はハンドラを付けず、手は画面の公開の操作だけを持つ。ハンドラは利用者のコードで、判定役はハンドラが何を入れるかを持たない",
                        "`EditModelLifecycleTests.RangeEntrances_RefuseSameInstanceTwice`（行 `handler-inserts-later-element`）"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "concurrent-saves",
                        "別の画面・別の読み込みが同じ行を保存する（版の競合）",
                        "世界は 1 つの読み込みの EditModel だけを持つ。版の競合の検出と AcceptSaved が競合した行を確定しないことは、楽観排他の実装先ごとのテストが受け持つ",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
            ]
        )
        {
            Area = "editmodel",
            Matrix = NotGeneratedMatrix.Outside(
                "EditModel の操作の列の総当たりは QuickER.Tests の生成フィクスチャを DB なしで流し、行列のセル（Integration のランタイムのテストのクラスの担当）を受け持たない"
            ),
        };
}
