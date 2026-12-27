using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>グラフ保存の書く順の総当たり（<see cref="GraphSaveOrderGrid"/>）が作らない形の宣言</summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class GraphSaveOrderGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "GraphSaveOrderGrid",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "GraphSaveOrder")],
            [
                NotGenerated.Accepted(
                    "stored-parents-in-a-ring",
                    "保存先の行の親子が輪になる形",
                    "輪の行はどれもほかの行の下にあるので、読み込んだグラフの根になれず、保存の入力にならない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "same-value-taken-twice",
                    "2 つの行が同じ名前を取る形",
                    "どの順でも一意制約が 2 つ目を断るので、順の正しさを問えない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "taken-by-deleted-row",
                    "名前を変えてから消す行が、ほかの行の名前を取る形",
                    "消す行の書く名前は DB へ届かない。保存先の名前と違うこと（Free の水準）だけが順に効く",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "two-links",
                    "グラフの親でない外部キーを 2 行以上が持つ形",
                    "参照の向きごとの前後は 1 本ずつ決まり、2 本の組み合わせは、グラフの親の外部キーとグラフの親でない外部キーの 2 本として作っている",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "sibling-tables-referencing-each-other",
                    "2 つの子の表が、互いを参照する外部キーを両方とも持つ形",
                    "互いを指す 2 行の組は、どの順でも片方の文が断られるので順の正しさを問えない。一方だけが指す組は、外部キーが片方だけの形と同じ",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Accepted(
                    "taken-primary-key",
                    "消す行の主キーを取る新しい行",
                    "網は行の番号をそのまま主キーにするので、2 つの行が同じ主キーを持てない。決まった形の行と、置き換えのシナリオが受け持つ",
                    "`GraphSaveOrderTests`・`BackendParityRuntimeTests`"
                ),
                NotGenerated.Accepted(
                    "other-spelling-in-memory",
                    "取る名前の綴りだけを変えた組を、インメモリへ流す形",
                    "インメモリは列の照合順序を持たないので、大文字小文字だけ違う名前は別の値になり、名前の受け渡しにならない",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            Matrix = NotGeneratedMatrix.Outside(
                "順の計算（GraphSaveOrder）と手書きの型の Repository だけを使い、行列の担当のセルを持つ生成フィクスチャへは流さない"
            ),
            NoAreaReason =
                "順の計算は実装先に依らない 1 つの規則で、台帳の領域の軸（実装先・関係の形）で答える形でない",
        };
}
