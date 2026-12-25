using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>列の型 × 列の役割の総当たりの作らない形の宣言（空）</summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class ColumnRoleGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "ColumnRoleGrid",
            [ProtectionNames.EnginePart(EngineIds.CodegenConfig, "ColumnRoles")],
            [],
            "種は夜間の組の番号で、乱数で形を作る生成器を持たない。型と役割の組は全部を流し、どの方言の図でも起こらない組だけを ColumnRoleGrid.ExclusionOf が理由つきで外す"
        )
        {
            NoAreaReason =
                "列の型と役割の組の生成・コンパイル・EF Core のモデルを照らし、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Outside(
                "生成・コンパイル・接続なしの EF Core のモデルだけを照らし、生成コードのランタイムの機能 × 実装先のセルを流さない"
            ),
        };
}
