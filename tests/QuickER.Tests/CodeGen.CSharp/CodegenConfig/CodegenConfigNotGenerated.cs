using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>生成の構成のエンジンの網羅の配列（Errors・Success）の作らない形の宣言</summary>
/// <remarks>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。種は夜間の網羅の配列の行の番号で、乱数で形を作る生成器を持たない。行は次元表の水準の
/// 組だけで、水準の外の形は次元表の isValid・網羅しない組の一覧・領域の述語が持つので、ここには、図のほかの面に足りない形だけを書く。
/// </remarks>
internal static class CodegenConfigNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "CodegenConfigDimensions",
            [
                ProtectionNames.EnginePart(EngineIds.CodegenConfig, "Errors"),
                ProtectionNames.EnginePart(EngineIds.CodegenConfig, "Success"),
            ],
            [
                NotGenerated.Pending(
                    "diagram-table-schema",
                    "図がスキーマの名前（sales）を持つ生成物（[Table(\"Order\", Schema = \"sales\")] が出てコンパイルできる）",
                    "区切り「スキーマの入力欄の後半」",
                    "生成コードはまだ図のスキーマの名前を書けないので、生成がエラーで止める（決まった行 diag-table-schema-refused-* が断ることを見る）",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            NoAreaReason =
                "生成の構成のエンジンは生成のテキスト・診断・コンパイルを照らし、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Outside(
                "生成の構成のエンジンは生成のテキスト・診断・コンパイルを照らし、生成コードのランタイムの機能 × 実装先のセルを流さない"
            ),
        };
}
