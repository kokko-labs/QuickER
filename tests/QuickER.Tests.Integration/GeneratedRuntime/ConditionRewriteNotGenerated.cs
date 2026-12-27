using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 条件の言い換えの総当たりが作らない形の宣言
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class ConditionRewriteNotGenerated
{
    private static readonly string[] Feature = ["ConditionRewrite"];

    private static readonly string[] Targets =
    [
        "InMemory",
        "AdoSqlite",
        "EfCoreSqlite",
        "AdoSqlServer",
        "EfCoreSqlServer",
        "EfCorePostgreSql",
        "EfCoreMySql",
        "EfCoreOracle",
    ];

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "ConditionRewriteCells",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ConditionRewrites")],
            [
                NotGenerated
                    .Accepted(
                        "navigation-condition",
                        "ナビゲーションを辿る条件（親の列・子の Any）",
                        "書き換えの対象は 1 つの表の列の条件で、ナビゲーションを読む条件は読み込む行の範囲まで変わり、同じ意味の別の書き方を機械で決められない。別の問い合わせの一覧の要素がナビゲーションを読む形だけは C# のソースの行が持つ",
                        NotGenerated.Unguarded
                    )
                    .InCells(Feature, Targets),
                NotGenerated
                    .Accepted(
                        "value-object-column",
                        "値オブジェクトの列の条件",
                        "手書きの表の列は素の型だけにし、値オブジェクトの列の条件は、値オブジェクトを有効にした図のフィクスチャで値の束縛の表と述語の表が同じ実装先へ流す",
                        "`GeneratedRuntime/TranslatorParityBindings`"
                    )
                    .InCells(Feature, Targets),
                NotGenerated
                    .Accepted(
                        "arithmetic-condition",
                        "列どうしの算術と、整数のままの算術を含む条件（列 + 1・列 * 列）",
                        "QuickER 版は列の算術を翻訳しないと docs が書き、インメモリは式木をそのまま C# として評価する。EF Core 版で型の対応が変わる decimal の計算（定数の倍率・除算）は規則が持ち、整数のままの算術は桁あふれの扱いが DB ごとに違うので、同じ意味の書き換えにならない",
                        NotGenerated.Unguarded
                    )
                    .InCells(Feature, Targets),
                NotGenerated
                    .Accepted(
                        "unreadable-column-type",
                        "SQL Server の QuickER 版の、char・sbyte・符号なしの整数の列の条件",
                        "SQL Server の列からドライバーが返す型と違い、列の値をプロパティへ入れられない。SQL Server の型の対応（SqlServerCSharpTypeMapper）は整数の型を byte・short・int・long、文字の型をどれも string にし、この 5 つを返さないので、SQL Server の図から生成したエンティティには無い形",
                        NotGenerated.Unguarded
                    )
                    .InCells(Feature, ["AdoSqlServer"]),
                NotGenerated
                    .Accepted(
                        "process-crash-outside-windows",
                        "Windows 以外での、EF Core 版の SQLite で char の列を decimal へ変えて並べ替える組（1 組だけ）",
                        "EF Core の SQLite の照合順序 EF_DECIMAL は、並べ替えの値を decimal.Parse で読む。数字でない文字の例外は SQLite のネイティブのコードを越えて戻り、Windows 以外ではテストのプロセスごと落ちて、同じ実行の残りのテストも流れない。Windows では普段の組として流し、FormatException になることを確かめる",
                        "`ConditionRewriteEfCoreSqliteRuntimeTests`・`ConditionRewriteGridTests`"
                    )
                    .InCells(Feature, ["EfCoreSqlite"]),
            ]
        )
        {
            NoAreaReason =
                "条件の書き方（規則）と列の型と使う場所の組を照らし、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
