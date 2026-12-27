using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>示された名前で選ぶ総当たり（<see cref="ToolNameFormGrid"/>）が作らない形の宣言</summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class ToolNameFormGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "ToolNameFormGrid",
            [ProtectionNames.EnginePart(EngineIds.DiagramEdit, "ToolNameForms")],
            [
                NotGenerated.Accepted(
                    "three-relationships",
                    "同じ 2 表の間の 3 本以上のリレーションから、示された名前で 1 本を選ぶ形",
                    "選べない形は 2 本の名前のぶつかりで決まり、2 本の全部の組を流す。番号の付いた既定名を含む 3 本の組は、"
                        + "操作の後に名前が変わらないことを見る行が流す",
                    "`DiagramEdit/Tools`"
                ),
                NotGenerated.Pending(
                    "self-reference",
                    "自己参照のリレーション 2 本から、示された名前で 1 本を選ぶ形",
                    "round2-second-fixes",
                    "名前の決め方が表の組に依らないことはコードを読んだだけで、流していない",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            NoAreaReason =
                "台帳のリレーションを名指しする名前の領域（tool-line-name）の軸は線の種類・名前の形・向きで、線の本数と自己参照の軸を持たない",
            Matrix = NotGeneratedMatrix.Outside(
                "MCP のツールの名前の総当たりで、生成コードのランタイムの機能 × 実装先と関係が無い"
            ),
        };
}
