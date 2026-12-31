using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列の生成器（<see cref="PlFamilies"/>）が作らない形の宣言</summary>
/// <remarks>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。因子で表せる形は、族が割り当てから列を作るときに同じ Id で外し、網羅しない組の一覧も
/// その Id から作る。
/// </remarks>
internal static class EditModelPlaceNotGenerated
{
    /// <summary>作らない形の受け入れの根拠の範囲（EditModel の領域の範囲の全体）</summary>
    private static readonly EvidenceScope WholeScope = EvidenceScope.All(
        ScopeBox.Of(
            ("build", ["display-build", "save-build"]),
            ("caller", ["data-binding", "code"])
        )
    );

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            nameof(PlFamilies),
            [
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelPlaces"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelMoves"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelAccepts"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelAways"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelAwayTouches"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "EditModelOrigins"),
            ],
            [
                NotGenerated
                    .Accepted(
                        "accept-changes-after-later-change",
                        "保存の後・受け入れの前に行を移すか、下の行を変えるか、削除をやめ、AcceptChanges で受け入れる",
                        "AcceptChanges は保存の結果を見ずに全部を受け入れる（docs/code-generation-saving.md「Edit model save workflow」）ので、保存に"
                            + "入っていない変更も確定する。店と画面の食い違いは仕様どおりで、判定役が表明する性質が成り立たない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "view-list-accept-changes",
                        "持ち主でない一覧（見せる一覧）の AcceptChanges を呼ぶ",
                        "AcceptChanges は片づけでなく確定の口で、一覧にある行を保存を見ずに受け入れる（docs/code-generation-saving.md「Edit model save"
                            + " workflow」）。保存していない変更が確定するのは仕様どおりで、店と画面の食い違いを判定役が言えない。片づけの口の"
                            + " AcceptRemoved は片づけの水準に入れている",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "accept-changes-only-leaves-rows-below",
                        "根だけを受け入れる AcceptChanges（includeChildren: false）の後に、根の下にある先の親を使い続ける",
                        "includeChildren: false は受け入れを根の行だけに絞る引数で、根の下の親の挿入も削除も受け入れない。次の保存が同じ挿入をもう一度送るのは"
                            + "仕様どおりで、店と状態の食い違いを判定役が言えない",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "forgotten-key-of-row-loaded-alone",
                        "親を付けずに読み込んだ行を、外部キーを直さずに別の親の下へ入れる",
                        "読み込んだ行は店での親を知らないので、ほかに書く行が無ければ、直し忘れは断られずに何も書かれない"
                            + "（docs/code-generation-saving.md「Moving a row to another parent」）。断られるかがグラフのほかの変更で決まり、判定役が言えない",
                        "`table:EditModelScenarios`（行 `loaded-alone-forgotten-foreign-key-not-reported`）"
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "key-edited-after-saved-deletion",
                        "行の削除を保存した後・受け入れの前に、その行か下の行のキーを打ち替える",
                        "店の行が消えた後の打ち替えは、新しいキーの行としての挿入になる。判定役は行をキーで見分けるので、店の行と画面の行を対にできない。"
                            + "保存の前の打ち替えは、断られることを全部の列で見る",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
                NotGenerated
                    .Accepted(
                        "state-asserted-against-the-store",
                        "列は流すが店と突き合わせない組：一覧に見えている行に、店と違う状態を言い切る（店にある行の MarkAdded・編集した行の"
                            + " MarkUnchanged・新しい行の MarkUnchanged と、同じ意味の RowState への代入）と、根だけの AcceptChanges が受け入れなかった、"
                            + "削除を保存した 1 対 1 の子の MarkUpdated",
                        "行の状態を言い切る口は、呼んだ側の言い分をそのまま行の状態にする（src/QuickER.Runtime/CLAUDE.row-state.md）。店と違う言い分なら、"
                            + "次の保存が主キーの重複で断られるか、書かずに終わるのが仕様どおりで、店と画面の食い違いを判定役が言えない。断る以外の例外を"
                            + "投げないことだけを見る。保存していない新しい行は、一覧から外しても、ほかの一覧が見せていれば、外してある行ではない。外してある行と、削除を保存した行への同じ手は突き合わせる。当たった列の数はテストの出力に出す",
                        NotGenerated.Unguarded
                    )
                    .Within(WholeScope),
            ]
        )
        {
            Area = "editmodel",
            Matrix = NotGeneratedMatrix.Outside(
                "EditModel の居場所の列の総当たりは QuickER.Tests の生成フィクスチャを DB なしで流し、行列のセル（Integration のランタイムのテストのクラスの担当）を受け持たない"
            ),
        };
}
