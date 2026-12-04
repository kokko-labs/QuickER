using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// EditModel の操作の列の生成器（<see cref="EditModelOpSequence"/>）が作らない形の宣言。Id のうち段 1〜3 の因子で表せる 3 つは、
/// 次元表の作らない形の規則（<see cref="EditModelOpDimensions.ExclusionOf"/>）が同じ Id で外し、網羅しない組の一覧もその Id から作る
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class EditModelOpSequenceNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "EditModelOpSequence",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelOps")],
            [
                NotGenerated.Pending(
                    "restore-while-in-collection",
                    "コレクションにある要素をもう一度 Add する（段 1 の戻し・外していない要素の戻し）",
                    "（未起動）EditModel の重複 Add の仕様",
                    "今の製品は、Unchanged の行なら画面に 2 回出たまま保存が通り、書く状態（Added・Updated・Removed）の行なら同じ行を 2 回書く"
                        + "グラフとして GraphConsistency が保存を断る。同じ EditModel を 2 回持つコレクションの保存・受け入れ・RemovedItems の意味は"
                        + " docs にも XmlDoc にも無く、判定役が期待を決められない。Collection<T> は重複を断らないので型として呼べる。"
                        + "外していた要素を戻す（Remove → 戻し）は作り、網羅に数える",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "deleted-parent-with-released-children",
                    "孫の群で、明細を Clear で手放した後（または前）に親の注文を外す",
                    "Clear で手放した保存済みの明細は削除の追跡から外れ、親の注文だけを消す保存になる。インメモリは外部キーを検査しない"
                        + "（docs のインメモリの節「実 DB との既知の乖離」）ので、子を残して親を消す保存の結果が実 DB（NO ACTION で断る）と割れる",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "accept-changes-after-later-change",
                    "保存の後に行を変える段 2 の手（編集・Removed・コレクションから外す）の後に AcceptChanges で受け入れる",
                    "AcceptChanges は保存の結果を見ずに全部を受け入れる別物（src/QuickER.Runtime/CLAUDE.md「AcceptSaved」）で、保存に入っていない"
                        + "変更も確定する。店と画面の食い違いは仕様どおりで、判定役が表明する性質（店が画面の意図と一致する）が成り立たない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Pending(
                    "restore-departed-row",
                    "受け入れでコレクションから外れた新しい行（Removed の新しい行）を段 4 で戻す",
                    "（未起動）EditModel の重複 Add の仕様",
                    "受け入れで捨てた新しい行の EditModel をもう一度足したときに新しい行として保存するかが文書に無く、判定役が期待を決められない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "three-or-more-moves",
                    "段 1 の 3 手以上の列",
                    "判定役の行の状態（画面にある・追跡中・手放した・外れた × Removed の印）は 2 手の順序つきの組で全部に届き、3 手目は"
                        + "同じ状態からの同じ手になる。手を重ねた形の深さは段 2 と段 4 が足す",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "moves-on-other-rows",
                    "対象と親のほかの行（兄弟の要素）への個別の手",
                    "コレクションは要素ごとに独立に追跡し（削除の追跡は要素ごと）、兄弟への手は対象の行の状態を変えない。兄弟を巻き込む Clear は手に入れている",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "other-implementations",
                    "EF Core 版・QuickER 版（ADO）・リモートの Repository での保存",
                    "EditModel と Mapper は実装先に依らない同じ生成コード（_03_EditModelsAndMappers.scriban）で、Repository は組み立てた実体の行の"
                        + "状態だけを読む。受け入れが読むのは保存の後の実体の行の状態（書いた行は削除でなく変更なし＝!HasChanges、飛ばした行は"
                        + "保存の前のまま、削除は Removed）だけで、この状態は実装先どうしの一致が手ごとの観点 slots（呼び出し側のグラフの行ごとの"
                        + " RowState と列の値）でインメモリ・QuickER 版・EF Core・リモートの間で比べている。実装先ごとのグラフ保存の違いもそちらが受け持つ",
                    "`GeneratedRuntime/Parity`"
                ),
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
                    "move-after-restore",
                    "段 4 で戻した要素の子孫を、次の保存用の組み立ての前に Remove する",
                    "（未起動）段 4 の後の手",
                    "列は段 4 の戻しで終わる（戻した後の手は 2 回目の組み立てだけ）。削除を保存した部分木の記録を捨てる腕"
                        + "（EditModelBaseCore.MarkSubtreeAdded の ForgetApplied）は、戻した子孫を組み立て直す前に外したときだけ、"
                        + "古い記録で保存用の組み立ての後の新しい行として追跡するか（RemovedItems・HasChanges）に現れる",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Pending(
                    "collection-accept-saved",
                    "Mapper のコレクションの AcceptSaved（EditModel の一覧と保存した実体の一覧）で受け入れる",
                    "（未起動）段 3 のコレクションの受け入れ",
                    "受け入れの手は根の AcceptSaved と AcceptChanges で、コレクションの要素は親の Entity のカスケードの子に残っているかで"
                        + "削除が飛ばされたかを決める（書いた要素は必ず残る）。削除が保存されたかに組み立てた実体の削除を足す腕"
                        + "（DeletionSaved の AppliedEntity.IsRemoved）は、飛ばした削除を数えないコレクションの受け入れにだけ現れる",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "binary-edit-after-build",
                    "組み立ての後・受け入れの前にバイナリ（byte[]）の列を編集する",
                    "組み立ての後に編集した列かの判定は setter と同じ比べ方（object.Equals）で、値オブジェクトは値・配列は参照で比べる。エンジンの"
                        + "編集は文字列と値オブジェクト（ConcurrencyFixture の Note）の列で、判定の形は型に依らず 1 つ（列の表 EditModelColumns の"
                        + "値を写しと比べる）。配列は新しい配列の代入だけが setter を通るので、参照の比較で setter が変わったとみなす値と食い違わない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "handwritten-navigation",
                    "組み立てた実体のナビゲーション・行の状態を手で書き換えてから保存する",
                    "エンジンは EditModel の公開の操作から組み立てた実体だけを保存する。実体を手で組むグラフ保存は Repository の契約で、EditModel の操作の列ではない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "concurrent-saves",
                    "別の画面・別の読み込みが同じ行を保存する（版の競合）",
                    "世界は 1 つの読み込みの EditModel だけを持つ。版の競合の検出と AcceptSaved が競合した行を確定しないことは、楽観排他の実装先ごとのテストが受け持つ",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            NoAreaReason =
                "EditModel の操作の列のエンジンで、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Outside(
                "EditModel の操作の列の総当たりは QuickER.Tests の生成フィクスチャを DB なしで流し、行列のセル（Integration のランタイムのテストのクラスの担当）を受け持たない"
            ),
        };
}
