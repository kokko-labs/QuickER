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
                NotGenerated.Pending(
                    "restore-while-in-collection",
                    "コレクションにある要素をもう一度 Add する（段 1 の戻し・外していない要素の段 1 と段 2 の戻し）",
                    "（未起動）EditModel の重複 Add の仕様",
                    "今の製品は、Unchanged の行なら画面に 2 回出たまま保存が通り、書く状態（Added・Updated・Removed）の行なら同じ行を 2 回書く"
                        + "グラフとして GraphConsistency が保存を断る。同じ EditModel を 2 回持つコレクションの保存・受け入れ・RemovedItems の意味は"
                        + " docs にも XmlDoc にも無く、判定役が期待を決められない。Collection<T> は重複を断らないので型として呼べる。"
                        + "外していた要素を戻す（Remove → 戻し）は作り、網羅に数える",
                    NotGenerated.Unguarded
                ),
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
                        "保存用の組み立ての後に行を変える段 2 の手（編集・Removed・コレクションから外す・戻す・行の編集の取り消し）の後に AcceptChanges で受け入れる",
                        "AcceptChanges は保存の結果を見ずに全部を受け入れる別物（src/QuickER.Runtime/CLAUDE.md「AcceptSaved」）で、保存に入っていない"
                            + "変更も確定する。店と画面の食い違いは仕様どおりで、判定役が表明する性質（店が画面の意図と一致する）が成り立たない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated.Pending(
                    "restore-departed-row",
                    "受け入れでコレクションから外れた新しい行（Removed の新しい行）を段 4 で戻す",
                    "（未起動）EditModel の重複 Add の仕様",
                    "受け入れで捨てた新しい行の EditModel をもう一度足したときに新しい行として保存するかが文書に無く、判定役が期待を決められない",
                    NotGenerated.Unguarded
                ),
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
                        "対象と親のほかの行（兄弟の要素）への個別の手",
                        "コレクションは要素ごとに独立に追跡し（削除の追跡は要素ごと）、兄弟への手は対象の行の状態を変えない。兄弟を巻き込む Clear は手に入れている",
                        NotGenerated.Unguarded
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
                    "remove-child-under-deleted-element",
                    "段 4 で戻した要素に削除の印があるとき、その子を次の保存用の組み立ての前に Remove する",
                    "（未起動）削除を保存して去った要素の子孫の追跡",
                    "子の Remove は保存済みの子を要素の子のコレクションの削除の追跡に入れ、次の保存が要素ごと子孫を消す。受け入れは削除を"
                        + "保存した印の要素をコレクションから外すだけで子孫に触らない（XmlDoc：the deletion took the subtree with it）ので、去った要素の"
                        + "子のコレクションの RemovedItems に店に無い子が残る（表明 5）。去った要素の子孫の追跡を受け入れが外すべきかは文書に無く、"
                        + "判定役が期待を決められない",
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
                    "cancel-edit-after-accept-and-hook-rewrite",
                    "受け入れの後の行の編集の取り消し（CancelEdit）と、Save フックが保存の中で列の値を書き換える保存",
                    "後の区切り（EditModel の生成器の手）",
                    "エンジンの手は受け入れの後に CancelEdit を呼ばず、世界の Save フックは値を書き換えない。だから削除を保存した行を挿入し直す"
                        + "受け入れが行の編集を打ち切る腕（MarkSubtreeAdded の先頭・MarkDescendantAdded の削除の印の枝）と、受け入れが組み立ての"
                        + "後の入力を戻すときの、確定値が勝つ腕・同じ値の別の綴りを残す腕は、エンジンの列では赤にならない。決まった形の行が受け持つ",
                    "`table:EditModelScenarios`（行 `undo-delete-root-abandons` / `undo-delete-child-abandons` / `undo-delete-set-aside-abandons` / `undo-delete-descendant-abandons` / `accept-saved-input-same-value-hook-rewrites` / `accept-saved-input-derived-value` / `accept-saved-input-same-value-keeps-spelling`）"
                ),
                NotGenerated
                    .Accepted(
                        "accept-changes-on-deleted-root",
                        "根の群で、根の削除を保存した後に AcceptChanges で受け入れる",
                        "AcceptChanges は保存の結果を見ずにこのモデルを Unchanged にする（AcceptChanges の XmlDoc の「marks this model Unchanged」と"
                            + "「This accepts every change without looking at the save.」）。根には保存した削除を取り出すコレクションが無いので、"
                            + "行の消えた根と子孫が Unchanged で画面に残り、表明 9（店に無いのに Unchanged の行が無い）が成り立たない。docs も、"
                            + "削除を保存したルートが Unchanged になることを書く（docs/code-generation.md「Edit model save workflow」の AcceptChanges の"
                            + "段落・docs/code-generation.ja.md「EditModel の保存ワークフロー」の同じ段落）。保存の後の受け入れは Mapper の AcceptSaved で、"
                            + "根は Removed のまま残る（作って網羅に数える）",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "binary-edit-after-build",
                        "組み立ての後・受け入れの前にバイナリ（byte[]）の列を編集する",
                        "組み立ての後に編集した列かの判定は setter と同じ比べ方（object.Equals）で、値オブジェクトは値・配列は参照で比べる。エンジンの"
                            + "編集は文字列と値オブジェクト（ConcurrencyFixture の Note）の列で、判定の形は型に依らず 1 つ（列の表 EditModelColumns の"
                            + "値を写しと比べる）。配列は新しい配列の代入だけが setter を通るので、参照の比較で setter が変わったとみなす値と食い違わない",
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
