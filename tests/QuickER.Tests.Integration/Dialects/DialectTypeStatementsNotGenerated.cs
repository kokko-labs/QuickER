using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// 型の書き方の総当たりが作らない綴りと文の宣言（QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class DialectTypeStatementsNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "DialectTypeStatements",
            [ProtectionNames.EnginePart(EngineIds.Dialect, "TypesRealDb")],
            [
                NotGenerated.Accepted(
                    "sqlite-rebuild",
                    "SQLite の表の作り直しの文",
                    "作り直しの文は表の作成と同じ関数で列の定義を組むので、型の書き方は表の作成の文と同じになる。文面は DDL の表の行が照合する",
                    "`Dialect/DdlText`"
                ),
                NotGenerated.Accepted(
                    "keyword-with-tail-in-every-form",
                    "1 語目に語を置いて後ろの語の並びを付けた綴りの、照合順序つきの変更の文と、NULL の句だけが違う文",
                    "同じ綴りを表の作成・列の追加・列の変更へ 1 つずつ入れる。後ろの並びの無い綴りは、全部の文へ入れる",
                    "`Dialect/TypesRealDb`"
                ),
                NotGenerated.Accepted(
                    "quoted-type-name",
                    "引用符で包んだ型の名前",
                    "型の表記の安全性の判定が引用符を断るので、文にならない。断ることは型の表の安全性の行が照合する",
                    "`Dialect/Types`"
                ),
            ]
        )
        {
            NoAreaReason =
                "型の書き方の綴りの組で、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Outside(
                "DDL と同期のスクリプトの文を流し、生成コードの実装先を動かさない"
            ),
        };
}
