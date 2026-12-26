using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前 × 出どころの総当たりの作らない形の宣言</summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class FixedNameGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "FixedNameGrid",
            [ProtectionNames.EnginePart(EngineIds.CodegenConfig, "FixedNames")],
            [
                NotGenerated.Pending(
                    "rowid-named-column-in-sync-engine",
                    "SQLite の rowid の別名（rowid・oid・_rowid_）と同じ名前の列を持つ表の、同期の適用（足した行のキーの読み戻しと、外部キーの違反の行の読み取り）",
                    "区切り H（特別な列）",
                    "同期のエンジンも rowid という名前で行を引く。ここは無制限バイナリの読み書きだけを動かし、同期の実行は端末とサーバーの組が要るので流さない",
                    NotGenerated.Unguarded
                ),
                NotGenerated.Pending(
                    "namespace-segment-named-like-type",
                    "名前空間の途中の語が、生成コードが単純名で使う型と同じ形（Sample.Task.Domain）",
                    "区切り G（生成コードの名前）",
                    "名前空間の語は型の単純名を全部隠すので、修飾名の先頭の語（FixedNameNamespaces）とは直し方が違う",
                    NotGenerated.Unguarded
                ),
            ]
        )
        {
            NoAreaReason =
                "名前と出どころの組の生成とコンパイルを照らし、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Outside(
                "生成とコンパイルを照らし、動かすのは rowid の別名の名前の列だけで、生成コードのランタイムの機能 × 実装先のセルを流さない"
            ),
        };
}
