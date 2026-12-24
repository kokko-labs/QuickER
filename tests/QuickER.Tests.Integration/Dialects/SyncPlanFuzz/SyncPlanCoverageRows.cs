using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>網羅の行の入力（流す方言・ケースの作り方・強制する選び方・行が出すはずの変更の種類・流す先）</summary>
/// <param name="Dialect">流す方言（<see cref="DialectNames"/> の値）</param>
/// <param name="Create">方言の部品からケースを作る（選び方は <see cref="Selection"/> で上書きする）</param>
/// <param name="Selection">強制する差分の選び方</param>
/// <param name="ExpectedKinds">
/// 行が出すはずの変更の種類（<see cref="SyncPlanFuzzDimensions.KindOf"/>）。出さなくなったら行の問題として名指しして赤にする
/// </param>
/// <param name="RealDatabase">実 DB の総当たりで流すか</param>
/// <param name="Net">能力の組の網で流すか</param>
/// <param name="SelectionSeed">強制する選び方が引く乱数の種（1 項目・種類の集まり・項目ごとの半々。種の行は種の番号）</param>
/// <param name="ExpectedShapes">
/// 行が必ず出す図の形（<see cref="FuzzShape"/>）。出さなくなったら <see cref="SyncPlanCoverageRows.MissingKindProblems"/> が行の問題として名指しする
/// （手で書いた行の必須の形）
/// </param>
internal sealed record SyncPlanCoverageInput(
    string Dialect,
    Func<SyncPlanFuzzDialect, ISyncPlanFuzzCase> Create,
    FuzzSelection Selection,
    IReadOnlyList<string> ExpectedKinds,
    bool RealDatabase,
    bool Net,
    int SelectionSeed = 0,
    IReadOnlyList<string>? ExpectedShapes = null
);

/// <summary>
/// 同期計画の総当たりと能力の組の網の網羅の行（網羅しない組の一覧の Pending を埋めるために、種の前に必ず流す行）
/// </summary>
/// <remarks>
/// <para>
/// <b>決定的な行（<see cref="SyncPlanScenarios"/>）との違い</b>：決定的な行は指摘の形を最小にした回帰の網で、選び方を行の述語で
/// 決める（報告の表記は All か ByKinds の名ばかり）ので、網羅の計数に数えない。網羅の行は、変更の種類と差分の選び方の組を
/// 実際に流すための行で、選び方を本物の 5 通りの意味（<see cref="SyncPlanFuzzGenerator.ApplySelection"/>）のまま強制し、
/// 網羅の計数に数える（数えないと、乱数の種で欠ける組を埋められない）。違反は決定的な行と同じ範囲（方言名＋
/// <see cref="SyncPlanScenarios.ScopeSuffix"/>）で既知の失敗の照合へ渡す。Id は <see cref="IdPrefix"/> で始める。
/// </para>
/// <para>
/// 行は 2 つの形。(1) <b>種の行</b>：実 DB の種 N の DB と変更をそのまま使い、選び方だけを強制する（選び方は 1 ケースの最後に
/// 引く乱数なので、DB と変更は種 N のときと同じになる。実 DB の種なので実 DB でだけ流す）。種 N は、実 DB の総当たりを
/// 夜間の種の数で <c>QUICKER_SYNC_FUZZ_LOG</c> 付きで流した記録から、欠けている組を多く埋める種を貪欲に選んだ
/// （<see cref="CoveringArray"/> は使わない＝自由な変数が種で、次元表の因子でないため）。生成器を変えて種の指紋が変わったら、
/// 種の行も選び直す（行が出すはずの変更の種類を出さなくなると、<see cref="MissingKindProblems"/> が名指しして赤にする）。
/// (2) <b>手で書いた行</b>：生成器が作らない組（SQL Server の参照アクションの変更）を、DB が断らない形で書いた行。
/// </para>
/// </remarks>
internal static class SyncPlanCoverageRows
{
    /// <summary>網羅の行の Id の接頭辞</summary>
    public const string IdPrefix = "coverage-";

    /// <summary>網羅の行か（Id の接頭辞で決める）</summary>
    /// <param name="scenarioId">行の Id</param>
    public static bool IsCoverageRow(string? scenarioId) =>
        scenarioId?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;

    /// <summary>行の表</summary>
    public static ScenarioTable<SyncPlanCoverageInput> Table { get; } =
        new(
            EngineIds.SyncPlan,
            [
                .. SqlServerReferentialActionRows(),
                .. ComputedSourceDropCollateralRows(),
                MySqlOnUpdateNoActionRow(),
                // ---- SQL Server の変更の種類と選び方の組（SyncPlanFuzzDimensions の SamplingGaps に書いていた 52 組）。種は実 DB の
                // 総当たりを夜間の 1000 種で流した記録から貪欲に選んだ（2026-11-02・行の並びは埋める組の多い順）。行の変更の種類が
                // 埋める組で、選び方との組になる ----
                SeedRow(
                    DialectNames.SqlServer,
                    314,
                    FuzzSelection.Random,
                    [
                        "alter type duplicated fk",
                        "alter type duplicated unique",
                        "drop one of duplicated fks",
                        "drop one of duplicated uniques",
                        "retarget fk",
                    ]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    316,
                    FuzzSelection.Default,
                    [
                        "alter type duplicated unique",
                        "computed type",
                        "drop one of duplicated uniques",
                        "respell type",
                    ]
                ),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で種 473 の Random（4 組）の形が変わったので、水準を
                // 足した後の夜間の 1000 種の記録から選び直した（2026-12-01）。4 つの変更の種類を 1 つの種で出す種が無いので、元の
                // 1 行を種 500 と種 200 の 2 行に分けた（extend pk と shrink pk を両方出す種 141 は、shrink pk が水準の部品の表 uo_t に
                // 当たるので選ばない。水準の部品の表 uo_t を変更に含まない種を選ぶ＝後でその水準を変えても崩れにくい）
                SeedRow(
                    DialectNames.SqlServer,
                    500,
                    FuzzSelection.Random,
                    ["reorder columns", "shrink pk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    200,
                    FuzzSelection.Random,
                    ["drop fk", "extend pk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    3,
                    FuzzSelection.Single,
                    ["drop fk", "extend pk", "rename column case"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    574,
                    FuzzSelection.Default,
                    ["extend pk", "replace pk", "retarget fk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    101,
                    FuzzSelection.Single,
                    ["add unique", "retarget fk"]
                ),
                // 別のスキーマの名前つきの制約の水準（12 本目の乱数の列）で種 639 の形が変わり（computed type を出さなくなった）、水準を
                // 足した後の 300 種の記録から、2 つの変更の種類を両方持つ種 6 に選び直した（2026-11-29）
                SeedRow(
                    DialectNames.SqlServer,
                    6,
                    FuzzSelection.All,
                    ["computed type", "retarget fk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    212,
                    FuzzSelection.ByKinds,
                    ["drop unique", "shrink pk"]
                ),
                SeedRow(DialectNames.SqlServer, 113, FuzzSelection.Single, ["rename table case"]),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で種 149 の形が変わった（reorder referenced pk を出さなく
                // なった）ので、種 149 の 5 行を、水準を足した後の夜間の 1000 種の記録から、変更に水準の部品の表 uo_t を含まない種 186 に
                // 選び直した（2026-12-01）
                SeedRow(
                    DialectNames.SqlServer,
                    186,
                    FuzzSelection.Single,
                    ["reorder referenced pk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    897,
                    FuzzSelection.All,
                    ["replace pk", "shrink pk"]
                ),
                SeedRow(DialectNames.SqlServer, 22, FuzzSelection.Random, ["replace pk"]),
                SeedRow(DialectNames.SqlServer, 81, FuzzSelection.Random, ["reorder pk"]),
                SeedRow(DialectNames.SqlServer, 81, FuzzSelection.Single, ["reorder pk"]),
                // 種 186 の残りの 4 行（種 149 から選び直した。2026-12-01・上の Single の注を参照）
                SeedRow(DialectNames.SqlServer, 186, FuzzSelection.All, ["reorder referenced pk"]),
                SeedRow(
                    DialectNames.SqlServer,
                    186,
                    FuzzSelection.Default,
                    ["reorder referenced pk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    186,
                    FuzzSelection.Random,
                    ["reorder referenced pk"]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    186,
                    FuzzSelection.ByKinds,
                    ["reorder referenced pk"]
                ),
                SeedRow(DialectNames.SqlServer, 212, FuzzSelection.Default, ["shrink pk"]),
                SeedRow(DialectNames.SqlServer, 212, FuzzSelection.Single, ["shrink pk"]),
                // 生成器に後から足した水準（別の乱数の列）で普段の種のケースが変わり、普段の 100 種から欠けた 3 組を埋める（2026-11-09・
                // 水準を足した後の普段の種の記録から、変更の種類を両方持つ種 56 を選んだ）
                SeedRow(
                    DialectNames.SqlServer,
                    56,
                    FuzzSelection.Random,
                    ["add unique", "drop table"]
                ),
                SeedRow(DialectNames.SqlServer, 56, FuzzSelection.Default, ["add unique"]),
                // 制約の形の水準（6 本目の乱数の列）で普段の種のケースが変わり、普段の 100 種から欠けた 1 組を埋める（2026-11-11・水準を
                // 足した後の夜間の 1000 種の記録から、変更の種類を持つ種 112 を選んだ）
                SeedRow(DialectNames.SqlServer, 112, FuzzSelection.All, ["respell type"]),
                // 属性の形の水準（8 本目の乱数の列）で普段の種のケースが変わり（変更の種類 set description も増えた）、普段の 100 種から
                // 欠けた 3 組を埋める（2026-11-12・水準を足した後の夜間の 1000 種の記録から、種 6 と種 5 を選んだ）
                SeedRow(DialectNames.SqlServer, 6, FuzzSelection.Default, ["set description"]),
                SeedRow(
                    DialectNames.SqlServer,
                    5,
                    FuzzSelection.Single,
                    ["alter type duplicated fk", "drop one of duplicated fks"]
                ),
                // 除外の連鎖の水準（9 本目の乱数の列）で形が変わった 7 行（種 85 の All・ByKinds、種 556 の Random・Single・ByKinds、
                // 種 133 の All・Default）を、水準を足した後の夜間の 1000 種の記録から選び直した（2026-11-16・欠けた 11 組を種 440・
                // 275・109 の 4 行で埋める。種 440 の Single は、種 556 の Single が埋めていた remove pk も埋める）
                SeedRow(
                    DialectNames.SqlServer,
                    440,
                    FuzzSelection.Single,
                    [
                        "alter type duplicated unique",
                        "computed nullable",
                        "drop one of duplicated uniques",
                        "remove pk",
                    ]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    440,
                    FuzzSelection.All,
                    [
                        "alter type duplicated unique",
                        "computed nullable",
                        "drop one of duplicated uniques",
                    ]
                ),
                SeedRow(
                    DialectNames.SqlServer,
                    275,
                    FuzzSelection.ByKinds,
                    ["add table", "alter type duplicated unique", "drop one of duplicated uniques"]
                ),
                // 別のスキーマの名前つきの制約の水準（12 本目の乱数の列）で種 109 の形が変わり（computed nullable を出さなくなった）、
                // 水準を足した後の 300 種の記録から種 138 に選び直した（2026-11-29）
                SeedRow(DialectNames.SqlServer, 138, FuzzSelection.Default, ["computed nullable"]),
                // 同じ水準で普段の種のケースが変わり、普段の 100 種から欠けた 2 組（Default × add table・Random × rename column case）を、
                // 300 種の記録から 2 つの変更の種類を両方持つ種 160 で埋める（2026-11-29）
                SeedRow(DialectNames.SqlServer, 160, FuzzSelection.Default, ["add table"]),
                SeedRow(DialectNames.SqlServer, 160, FuzzSelection.Random, ["rename column case"]),
                // ---- MySQL の変更の種類と選び方の組（SamplingGaps に書いていた 31 組）。種は実 DB の総当たりを夜間の 1500 種で流した
                // 記録から貪欲に選んだ（2026-11-02・並びは埋める組の多い順） ----
                SeedRow(
                    DialectNames.MySql,
                    923,
                    FuzzSelection.Random,
                    [
                        "alter type duplicated fk",
                        "alter type duplicated unique",
                        "drop one of duplicated fks",
                        "drop one of duplicated uniques",
                    ]
                ),
                SeedRow(
                    DialectNames.MySql,
                    375,
                    FuzzSelection.Single,
                    ["computed nullable", "extend pk", "fk action"]
                ),
                // 種 525 の ByKinds（3 組）は、一部が NULL の重複の水準（10 本目の乱数の列）で形が変わったので、水準を足した後の夜間の
                // 1500 種の記録から、3 つの変更の種類を 1 つの種で出す種 668 に選び直した（2026-11-26）
                SeedRow(
                    DialectNames.MySql,
                    668,
                    FuzzSelection.ByKinds,
                    ["alter type duplicated unique", "drop one of duplicated uniques", "move pk"]
                ),
                // 種 925 の Default（3 組）は、属性の形の水準（8 本目の乱数の列）で形が変わったので、水準を足した後の夜間の 1500 種の
                // 記録から選び直した（2026-11-12・1 つの種で 3 組を出す種が無いので、種 32 と種 38 に分けた）
                SeedRow(
                    DialectNames.MySql,
                    32,
                    FuzzSelection.Default,
                    ["alter type duplicated unique", "drop one of duplicated uniques"]
                ),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で種 38 の形が変わった（shrink pk・rename table case を
                // 出さなくなった）ので、種 38 の 3 行（この Default・Single と下の Random）を、水準を足した後の夜間の 600 種の記録から、
                // 2 つの変更の種類を両方持ち（600 種で種 327 だけ）、変更に水準の部品の表 uo_t を含まない種 327 に選び直した（2026-12-01）
                SeedRow(DialectNames.MySql, 327, FuzzSelection.Default, ["shrink pk"]),
                SeedRow(
                    DialectNames.MySql,
                    327,
                    FuzzSelection.Single,
                    ["rename table case", "shrink pk"]
                ),
                SeedRow(
                    DialectNames.MySql,
                    159,
                    FuzzSelection.Random,
                    ["reorder pk", "replace pk"]
                ),
                SeedRow(
                    DialectNames.MySql,
                    159,
                    FuzzSelection.Single,
                    ["reorder pk", "replace pk"]
                ),
                SeedRow(
                    DialectNames.MySql,
                    159,
                    FuzzSelection.ByKinds,
                    ["reorder pk", "replace pk"]
                ),
                SeedRow(DialectNames.MySql, 544, FuzzSelection.Default, ["replace pk"]),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で種 153 の形が変わった（respell type を出さなくなった）
                // ので、水準を足した後の夜間の 600 種の記録から、変更に水準の部品の表 uo_t を含まない種 176 に選び直した（2026-12-01）
                SeedRow(DialectNames.MySql, 176, FuzzSelection.Default, ["respell type"]),
                // 同じ水準で普段の種のケースが変わり、普段の 150 種から欠けた 1 組（Default × reorder referenced pk）を埋める
                // （2026-12-01・全件では崩れた網羅の行の赤が先に投げて、網羅しない組の照合まで届かず隠れていた）。同じ 600 種の記録から、
                // 変更に水準の部品の表 uo_t を含まない種 200（普段の 150 種の外）を選んだ
                SeedRow(DialectNames.MySql, 200, FuzzSelection.Default, ["reorder referenced pk"]),
                SeedRow(DialectNames.MySql, 5, FuzzSelection.Random, ["drop tables"]),
                // 生成器に後から足した水準（別の乱数の列）で普段の種のケースが変わり、普段の 150 種から欠けた 1 組を埋める（2026-11-09・
                // 水準を足した後の普段の種の記録から、変更の種類を持つ種 16 を選んだ）
                SeedRow(DialectNames.MySql, 16, FuzzSelection.Random, ["add unique"]),
                SeedRow(DialectNames.MySql, 21, FuzzSelection.All, ["computed type"]),
                SeedRow(DialectNames.MySql, 21, FuzzSelection.ByKinds, ["computed type"]),
                SeedRow(DialectNames.MySql, 23, FuzzSelection.ByKinds, ["extend pk"]),
                SeedRow(DialectNames.MySql, 55, FuzzSelection.All, ["retarget fk"]),
                SeedRow(DialectNames.MySql, 55, FuzzSelection.Single, ["retarget fk"]),
                SeedRow(DialectNames.MySql, 98, FuzzSelection.Random, ["computed nullable"]),
                SeedRow(DialectNames.MySql, 156, FuzzSelection.All, ["replace pk"]),
                // 行の水準（4 本目の乱数の列）で普段の種のケースが変わり、普段の 150 種から欠けた 1 組を埋める（変更の種類を持つ
                // 既存の種の行の種 38 を、選び方だけ変えて使う。2026-12-01 に種 38 の形が変わったので、上の Default・Single と同じく
                // 種 327 に選び直した）
                SeedRow(DialectNames.MySql, 327, FuzzSelection.Random, ["shrink pk"]),
                // 制約の形の水準（6 本目の乱数の列）で普段の種のケースが変わり、普段の 150 種から欠けた 2 組を埋める（2026-11-11・水準を
                // 足した後の夜間の 1500 種の記録から、変更の種類を両方持つ種 196 を選んだ）
                SeedRow(
                    DialectNames.MySql,
                    196,
                    FuzzSelection.ByKinds,
                    ["alter type duplicated fk", "drop one of duplicated fks"]
                ),
                // ---- PostgreSQL の変更の種類と選び方の組（普段の 100 種で欠ける 36 組）。種は実 DB の総当たりを夜間の 600 種で流した
                // 記録から、選び方ごとに欠ける変更の種類を最も少ない種で覆うように選んだ（2026-11-14・並びは種の番号順）。
                // 計算列が参照する列を広げない直し（WidenDefaultColumn）でケースが変わった種 221・242・281・554 は選ばない ----
                SeedRow(
                    DialectNames.PostgreSql,
                    12,
                    FuzzSelection.Default,
                    ["reorder referenced pk"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    53,
                    FuzzSelection.ByKinds,
                    ["add fk", "alter type duplicated fk", "drop one of duplicated fks"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    90,
                    FuzzSelection.ByKinds,
                    ["move pk", "retarget fk"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    107,
                    FuzzSelection.All,
                    ["computed nullable", "shrink pk"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    107,
                    FuzzSelection.Single,
                    ["computed nullable", "shrink pk"]
                ),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で普段の種のケースが変わり、普段の 100 種から欠けた
                // 1 組（ByKinds × shrink pk）を埋める（2026-12-01・水準を足した後の夜間の 600 種の記録から、変更の種類を持ち、変更に
                // 水準の部品の表 uo_t を含まない種 107 を、選び方だけ変えて使う）
                SeedRow(DialectNames.PostgreSql, 107, FuzzSelection.ByKinds, ["shrink pk"]),
                SeedRow(DialectNames.PostgreSql, 138, FuzzSelection.All, ["move pk"]),
                SeedRow(
                    DialectNames.PostgreSql,
                    157,
                    FuzzSelection.ByKinds,
                    [
                        "alter type duplicated unique",
                        "drop one of duplicated uniques",
                        "drop tables",
                    ]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    157,
                    FuzzSelection.Random,
                    [
                        "alter type duplicated unique",
                        "drop one of duplicated uniques",
                        "drop tables",
                    ]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    205,
                    FuzzSelection.Default,
                    ["drop fk", "replace pk"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    270,
                    FuzzSelection.Single,
                    ["extend pk", "reorder pk"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    273,
                    FuzzSelection.Single,
                    [
                        "alter type duplicated fk",
                        "drop one of duplicated fks",
                        "fk action",
                        "replace pk",
                    ]
                ),
                SeedRow(DialectNames.PostgreSql, 519, FuzzSelection.Random, ["shrink pk"]),
                SeedRow(
                    DialectNames.PostgreSql,
                    552,
                    FuzzSelection.Default,
                    ["alter type duplicated unique", "drop one of duplicated uniques", "shrink pk"]
                ),
                // 除外の連鎖の水準（9 本目の乱数の列）で形が変わった 4 行（種 156 の All、種 159 の ByKinds・Random、種 183 の Random）を、
                // 水準を足した後の夜間の 600 種の記録から選び直した（2026-11-16・欠けた 8 組を種 157・245・123 の 6 行で埋める。
                // reorder pk と replace pk を両方出す種が無いので、replace pk は種 123 の 3 行に分けた）
                SeedRow(
                    DialectNames.PostgreSql,
                    157,
                    FuzzSelection.Single,
                    ["alter type duplicated unique", "drop one of duplicated uniques"]
                ),
                SeedRow(
                    DialectNames.PostgreSql,
                    245,
                    FuzzSelection.Random,
                    ["reorder pk", "reorder referenced pk"]
                ),
                SeedRow(DialectNames.PostgreSql, 245, FuzzSelection.ByKinds, ["reorder pk"]),
                SeedRow(DialectNames.PostgreSql, 123, FuzzSelection.All, ["replace pk"]),
                SeedRow(DialectNames.PostgreSql, 123, FuzzSelection.ByKinds, ["replace pk"]),
                SeedRow(DialectNames.PostgreSql, 123, FuzzSelection.Random, ["replace pk"]),
                // ---- Oracle の変更の種類と選び方の組（普段の 60 種と形の種 102 で欠ける 50 組・受け入れの 20 組は除く）。種は実 DB の
                // 総当たりを 300 種で流した記録から、選び方ごとに欠ける変更の種類を最も少ない種で覆うように選んだ（2026-11-14・並びは
                // 種の番号順）。計算列が参照する列を広げない直しでケースが変わった種 221・242 は選ばない ----
                SeedRow(DialectNames.Oracle, 23, FuzzSelection.Random, ["add fk", "extend pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    24,
                    FuzzSelection.Default,
                    ["add table", "drop tables", "remove pk", "replace pk"]
                ),
                SeedRow(DialectNames.Oracle, 25, FuzzSelection.Default, ["extend pk", "move pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    43,
                    FuzzSelection.All,
                    ["extend pk", "fk action", "reorder pk"]
                ),
                SeedRow(DialectNames.Oracle, 43, FuzzSelection.Single, ["fk action", "reorder pk"]),
                SeedRow(DialectNames.Oracle, 43, FuzzSelection.Random, ["reorder pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    59,
                    FuzzSelection.Default,
                    ["add fk", "computed type", "drop fk", "reorder columns", "reorder pk"]
                ),
                // 一意制約の列の並びの水準（13 本目の乱数の列 UniqueOrderSeed）で種 60 の形が変わった（computed nullable・drop fk を
                // 出さなくなった）ので、種 60 の 2 行を、水準を足した後の 300 種の記録から、2 つの変更の種類を両方持ち、変更に水準の部品の
                // 表 uo_t を含まない種 93（普段の 60 種の外）に選び直した（2026-12-01）
                SeedRow(DialectNames.Oracle, 93, FuzzSelection.Default, ["computed nullable"]),
                SeedRow(
                    DialectNames.Oracle,
                    93,
                    FuzzSelection.Single,
                    ["computed nullable", "drop fk"]
                ),
                // 同じ水準で普段の種のケースが変わり、普段の 60 種から欠けた 2 組（ByKinds × computed nullable・ByKinds × drop tables）を
                // 埋める（2026-12-01・全件では崩れた網羅の行の赤が先に投げて、網羅しない組の照合まで届かず隠れていた）。同じ 300 種の
                // 記録から、変更に水準の部品の表 uo_t を含まない種を選んだ。2 つの変更の種類を両方持つ種が無いので、種 93 を選び方だけ
                // 変えて使い、drop tables は種 105（普段の 60 種の外）の行に分けた
                SeedRow(DialectNames.Oracle, 93, FuzzSelection.ByKinds, ["computed nullable"]),
                SeedRow(DialectNames.Oracle, 105, FuzzSelection.ByKinds, ["drop tables"]),
                SeedRow(DialectNames.Oracle, 97, FuzzSelection.Random, ["computed nullable"]),
                SeedRow(
                    DialectNames.Oracle,
                    168,
                    FuzzSelection.All,
                    ["computed nullable", "move pk"]
                ),
                // 除外の連鎖の水準（9 本目の乱数の列）で形が変わった 10 行（種 50 の 4 行、種 113 の Default・Single・Random、種 184 の
                // ByKinds、種 190 の Single、種 207 の All）を、水準を足した後の 300 種の記録から選び直した（2026-11-16・選び方ごとに
                // 欠ける変更の種類を最も少ない種で覆う。種 113 の 3 行と種 190 の Single は、同じ種が今も出す種類で欠けを埋めるので
                // 埋める組を書き換えて残し、種 50・184・207 の 6 行は消した。欠けた 14 組を残す 4 行と新しい 10 行で埋める）
                SeedRow(DialectNames.Oracle, 113, FuzzSelection.Default, ["shrink pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    113,
                    FuzzSelection.Single,
                    ["rename table case", "shrink pk"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    113,
                    FuzzSelection.Random,
                    ["rename table case", "shrink pk"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    190,
                    FuzzSelection.Single,
                    ["computed type", "respell type"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    113,
                    FuzzSelection.All,
                    ["add fk", "rename table case", "shrink pk"]
                ),
                SeedRow(DialectNames.Oracle, 115, FuzzSelection.All, ["reorder referenced pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    89,
                    FuzzSelection.Default,
                    ["rename column case", "respell type"]
                ),
                SeedRow(DialectNames.Oracle, 115, FuzzSelection.Default, ["reorder referenced pk"]),
                SeedRow(DialectNames.Oracle, 65, FuzzSelection.ByKinds, ["move pk", "replace pk"]),
                SeedRow(
                    DialectNames.Oracle,
                    87,
                    FuzzSelection.ByKinds,
                    ["rename table case", "respell type"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    241,
                    FuzzSelection.ByKinds,
                    ["reorder referenced pk", "set description"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    211,
                    FuzzSelection.Random,
                    ["drop fk", "rename column case", "respell type"]
                ),
                SeedRow(
                    DialectNames.Oracle,
                    186,
                    FuzzSelection.Random,
                    ["drop fk", "reorder referenced pk"]
                ),
                SeedRow(DialectNames.Oracle, 115, FuzzSelection.Single, ["reorder referenced pk"]),
                // 一部が NULL の重複の水準（10 本目の乱数の列）で普段の種 22 の形が変わり、普段の 60 種から欠けた 2 組を埋める
                // （2026-11-26・水準を足した後の 300 種の記録から、2 つの変更の種類を 1 つの種で出す種 100 を選んだ）
                SeedRow(
                    DialectNames.Oracle,
                    100,
                    FuzzSelection.ByKinds,
                    ["rename column case", "retarget fk"]
                ),
            ]
        );

    /// <summary>実 DB の総当たりで流す方言の行</summary>
    /// <param name="dialect">方言名</param>
    public static IEnumerable<ScenarioRow<SyncPlanCoverageInput>> ForRealDatabase(string dialect) =>
        Table.Where(row => row.Input.Dialect == dialect && row.Input.RealDatabase);

    /// <summary>能力の組の網で流す方言の行</summary>
    /// <param name="dialect">方言名</param>
    public static IEnumerable<ScenarioRow<SyncPlanCoverageInput>> ForNet(string dialect) =>
        Table.Where(row => row.Input.Dialect == dialect && row.Input.Net);

    /// <summary>行のケースを作る（選び方を強制する）</summary>
    /// <param name="row">行</param>
    /// <param name="dialect">方言の部品</param>
    public static ISyncPlanFuzzCase Create(
        ScenarioRow<SyncPlanCoverageInput> row,
        SyncPlanFuzzDialect dialect
    ) =>
        new SelectionOverrideCase(
            row.Input.Create(dialect),
            row.Input.Selection,
            row.Input.SelectionSeed
        );

    /// <summary>
    /// 行が出すはずの変更の種類を出さなかった行（生成器を変えて種の形が変わった・手で書いた行が変わった）を名指しする
    /// </summary>
    /// <param name="outcomes">網羅の行の結果</param>
    public static IEnumerable<string> MissingKindProblems(IEnumerable<FuzzSeedOutcome> outcomes)
    {
        foreach (var outcome in outcomes)
        {
            var row = Table[outcome.ScenarioId!];
            var kinds = outcome
                .Mutations.Select(SyncPlanFuzzDimensions.KindOf)
                .ToHashSet(StringComparer.Ordinal);
            var missing = row.Input.ExpectedKinds.Where(kind => !kinds.Contains(kind)).ToList();

            if (missing.Count > 0)
            {
                yield return $"coverage row {row.Id}: expected mutation kinds [{string.Join(", ", missing)}], "
                    + $"got [{string.Join(", ", outcome.Mutations)}] "
                    + "(the generator changed the seed's shape: pick the seed rows again with the fingerprints)";
            }

            if (outcome.Selection != row.Input.Selection)
            {
                yield return $"coverage row {row.Id}: expected selection {row.Input.Selection}, got {outcome.Selection}";
            }

            var missingShapes = (row.Input.ExpectedShapes ?? [])
                .Where(shape => !outcome.Shapes.Contains(shape))
                .ToList();

            if (missingShapes.Count > 0)
            {
                yield return $"coverage row {row.Id}: expected shapes [{string.Join(", ", missingShapes)}], "
                    + $"got [{string.Join(", ", outcome.Shapes.Order(StringComparer.Ordinal))}]";
            }
        }
    }

    /// <summary>
    /// 種の行（実 DB の種 <paramref name="seed"/> の DB と変更をそのまま使い、選び方だけを <paramref name="selection"/> にする）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="seed">実 DB の総当たりの種</param>
    /// <param name="selection">強制する選び方</param>
    /// <param name="kinds">この行で埋める組の変更の種類（種の変更に含まれるはずの種類）</param>
    private static ScenarioRow<SyncPlanCoverageInput> SeedRow(
        string dialect,
        int seed,
        FuzzSelection selection,
        IReadOnlyList<string> kinds
    ) =>
        new(
            $"{IdPrefix}{dialect}-seed{seed}-{selection}",
            null,
            $"実 DB の種 {seed} の変更（{string.Join("・", kinds)}）を選び方 {selection} で流す",
            new SyncPlanCoverageInput(
                dialect,
                fuzzDialect => SyncPlanFuzzGenerator.ForSeed(seed, fuzzDialect),
                selection,
                kinds,
                RealDatabase: true,
                Net: false,
                SelectionSeed: seed
            )
        );

    /// <summary>
    /// SQL Server の参照アクションの変更（項目 fk action と ReferentialAction の欠け）。生成器は SQL Server で参照アクションを
    /// 変えない（<see cref="SyncPlanFuzzDialect.AllowCascade"/> が偽＝連鎖の経路の重なりを CREATE で断る DB の制約を避ける）ので、
    /// 互いに独立した親子の組 8 つ（どの子も親を 1 つだけ参照する＝連鎖の経路が重ならない。子の列は NULL を許す＝SET NULL と
    /// SET DEFAULT の前提）の外部キーを、ON DELETE / ON UPDATE の 4 つの行き先へそれぞれ変え、5 つの選び方で流す。別の行で、子の列が
    /// NOT NULL の組 2 つずつを SET NULL・SET DEFAULT へ変える（行も SET NULL と SET DEFAULT で分ける。SET NULL は計画が外して警告し、SET DEFAULT は列の DEFAULT 制約が要ると計画が
    /// 警告して DB が断る＝宣言 <see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/>・
    /// <see cref="SyncDialectCapabilities.SetDefaultRequiresColumnDefault"/> の分岐）
    /// </summary>
    private static IEnumerable<ScenarioRow<SyncPlanCoverageInput>> SqlServerReferentialActionRows()
    {
        // 行き先ごとの（句・元のアクション・行き先）。元のアクションは行き先と違うものにする
        (
            bool OnUpdate,
            ForeignKeyReferentialAction From,
            ForeignKeyReferentialAction To
        )[] changes =
        [
            (false, ForeignKeyReferentialAction.Cascade, ForeignKeyReferentialAction.NoAction),
            (false, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.Cascade),
            (false, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetNull),
            (false, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetDefault),
            (true, ForeignKeyReferentialAction.Cascade, ForeignKeyReferentialAction.NoAction),
            (true, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.Cascade),
            (true, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetNull),
            (true, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetDefault),
        ];

        // 子の列が NOT NULL の組（SET NULL は作れない方言なので計画が外して警告し、SET DEFAULT は列の DEFAULT 制約が要るので計画が警告して
        // DB が断る）。NULL を許す組と同じ行に入れると、断られる SET DEFAULT が巻き戻しでほかの組の適用まで消すので、行を分ける。
        // SET NULL と SET DEFAULT も行を分ける（同じ行だと SET NULL の警告が SET DEFAULT の失敗の予告に数えられ、SET DEFAULT の警告が
        // 抜けても表明 1 が赤にならない）
        (
            bool OnUpdate,
            ForeignKeyReferentialAction From,
            ForeignKeyReferentialAction To
        )[] notNullChildSetNullChanges =
        [
            (false, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetNull),
            (true, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetNull),
        ];
        (
            bool OnUpdate,
            ForeignKeyReferentialAction From,
            ForeignKeyReferentialAction To
        )[] notNullChildSetDefaultChanges =
        [
            (false, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetDefault),
            (true, ForeignKeyReferentialAction.NoAction, ForeignKeyReferentialAction.SetDefault),
        ];

        foreach (
            var (suffix, rowChanges, nullableChild, what) in new[]
            {
                (
                    "fk-actions",
                    changes,
                    true,
                    "8 つ（ON DELETE / ON UPDATE × NO ACTION・CASCADE・SET NULL・SET DEFAULT）"
                ),
                (
                    "fk-actions-not-null-child-set-null",
                    notNullChildSetNullChanges,
                    false,
                    "2 つ（子の列が NOT NULL・ON DELETE / ON UPDATE × SET NULL）"
                ),
                (
                    "fk-actions-not-null-child-set-default",
                    notNullChildSetDefaultChanges,
                    false,
                    "2 つ（子の列が NOT NULL・ON DELETE / ON UPDATE × SET DEFAULT）"
                ),
            }
        )
        foreach (var selection in Enum.GetValues<FuzzSelection>())
        {
            yield return new(
                $"{IdPrefix}{DialectNames.SqlServer}-{suffix}-{selection}",
                null,
                $"SQL Server の参照アクションの変更 {what}を選び方 {selection} で流す",
                new SyncPlanCoverageInput(
                    DialectNames.SqlServer,
                    dialect => new SyncPlanScenarioCase(
                        dialect,
                        live =>
                        {
                            for (var i = 0; i < rowChanges.Length; i++)
                            {
                                var (onUpdate, from, _) = rowChanges[i];
                                var parent = live.Table($"p{i}_parents");
                                live.Int(parent, "id", pk: true);
                                var child = live.Table($"c{i}_children");
                                live.Int(child, "id", pk: true);
                                live.Ref(
                                    child,
                                    parent,
                                    "parent_id",
                                    $"fk_c{i}_p{i}",
                                    onDelete: onUpdate
                                        ? ForeignKeyReferentialAction.NoAction
                                        : from,
                                    nullable: nullableChild,
                                    onUpdate: onUpdate ? from : ForeignKeyReferentialAction.NoAction
                                );
                            }
                        },
                        target =>
                        {
                            for (var i = 0; i < rowChanges.Length; i++)
                            {
                                var (onUpdate, _, to) = rowChanges[i];
                                var relationship = target.ForeignKey($"c{i}_children", "parent_id");

                                if (onUpdate)
                                {
                                    target.SetOnUpdate(relationship, to);
                                }
                                else
                                {
                                    target.SetOnDelete(relationship, to);
                                }
                            }
                        },
                        select: null
                    ),
                    selection,
                    ["fk action"],
                    RealDatabase: true,
                    Net: true
                )
            );
        }
    }

    /// <summary>
    /// MySQL の ON UPDATE を NO ACTION へ変える変更を、選び方 Random で流す行（網でだけ）
    /// </summary>
    /// <remarks>
    /// 生成器はこの変更を 5000 種に 12 件ほどしか作らず、選び方 Random との組は 0〜2 件で、水準を足すだけで欠ける。
    /// </remarks>
    private static ScenarioRow<SyncPlanCoverageInput> MySqlOnUpdateNoActionRow() =>
        new(
            $"{IdPrefix}{DialectNames.MySql}-on-update-no-action-Random",
            null,
            "MySQL の外部キーの ON UPDATE を CASCADE から NO ACTION へ変える変更を、選び方 Random で流す",
            new SyncPlanCoverageInput(
                DialectNames.MySql,
                dialect => new SyncPlanScenarioCase(
                    dialect,
                    live =>
                    {
                        var parent = live.Table("ou_parents");
                        live.Int(parent, "id", pk: true);
                        var child = live.Table("ou_children");
                        live.Int(child, "id", pk: true);
                        live.Ref(
                            child,
                            parent,
                            "parent_id",
                            "fk_ou",
                            nullable: true,
                            onUpdate: ForeignKeyReferentialAction.Cascade
                        );
                    },
                    target =>
                        target.SetOnUpdate(
                            target.ForeignKey("ou_children", "parent_id"),
                            ForeignKeyReferentialAction.NoAction
                        ),
                    select: null
                ),
                FuzzSelection.Random,
                ["fk action"],
                RealDatabase: false,
                Net: true
            )
        )
        {
            Tag = RowTag.Control(
                $"{IdPrefix}{DialectNames.SqlServer}-fk-actions-Random",
                "網の種では 0〜2 件しか出ない組（MySQL の ON UPDATE の NO ACTION × 選び方 Random）を、水準を足しても欠けないように決まった形で流す（答えは変わらない）"
            ),
        };

    /// <summary>
    /// 計算列の式が読む列の削除（既存の行とモデルの外の依存で断られうる文 <see cref="FuzzDataFailureKind.DropComputedSource"/>）と、その文の前で外して
    /// 後ろで付け直す巻き添えの外部キーの作り直しを同じ同期に持つ行（4 回目の効果測定の 4PE3・台帳の項目 m4-pe3）。DB が計算列が読む列の削除を断る
    /// 逐次 DDL の 4 方言（測った事実 <see cref="SyncPlanFuzzDialect.RefusesDropOfComputedSource"/>）で、全部を選んで流す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 親 gp(id) と子 gt(id, a, x, calc)。calc は a を読む計算列（DDL の後に方言の文で足す）、外部キー fk_gt（gt.x → gp.id）。目標の図は a を消し、
    /// fk_gt の ON DELETE を CASCADE へ変える（作り直しの外す文は列の削除より前、付ける文は後ろ）。生成器の行の水準 <c>computed-source-drop</c> は
    /// 巻き添えの制約を持つ種が少なく（2026-11-29 の普段の網で MySQL 2 種・Oracle 0 種）網の赤が弱いので、決まった形で必ず流す（必須の形
    /// <see cref="FuzzShape.ComputedSourceDrop"/>）。
    /// </para>
    /// <para>
    /// 暗黙コミットの方言（MySQL・Oracle）では、静的な規則 R10 が列の削除を予言し、名指しの無い fk_gt を D9 が数える（製品が
    /// <c>ConstraintRebuildAroundRowDependentChange</c> で名指しするまで赤）。トランザクションの方言（SQL Server・PostgreSQL）は巻き戻るので D9 を掛けず、
    /// R10 の予言は予告の警告を求めない（行は形と網羅の組を流すだけで赤にならない）。SQLite は製品の再構築が生成列を普通の列にしてコミットする
    /// （<c>docs/database.md</c>「Modeling fidelity」）ので、断られる文が無く作らない。
    /// </para>
    /// </remarks>
    private static IEnumerable<
        ScenarioRow<SyncPlanCoverageInput>
    > ComputedSourceDropCollateralRows()
    {
        string[] dialects =
        [
            DialectNames.SqlServer,
            DialectNames.PostgreSql,
            DialectNames.MySql,
            DialectNames.Oracle,
        ];

        foreach (var dialectName in dialects)
        {
            yield return new(
                $"{IdPrefix}{dialectName}-computed-source-drop-collateral-fk-All",
                null,
                "計算列が読む列の削除と、その前で外して後ろで付け直す巻き添えの外部キーの作り直しを、選び方 All で流す",
                new SyncPlanCoverageInput(
                    dialectName,
                    dialect => new SyncPlanScenarioCase(
                        dialect,
                        live =>
                        {
                            var parent = live.Table("gp");
                            live.Int(parent, "id", pk: true);
                            var child = live.Table("gt");
                            live.Int(child, "id", pk: true);
                            var source = live.Int(child, "a", nullable: true);
                            live.Ref(child, parent, "x", "fk_gt", nullable: true);
                            live.Computed(child, "calc", source);

                            if (SyncPlanFuzzDialect.RefusesDropOfComputedSource(dialect.Name))
                            {
                                live.ExpectDataFailure(
                                    FuzzDataFailureKind.DropComputedSource,
                                    "gt",
                                    "a"
                                );
                            }
                        },
                        target =>
                        {
                            target.DropColumn("gt", "a");
                            target.SetOnDelete(
                                target.ForeignKey("gt", "x"),
                                ForeignKeyReferentialAction.Cascade
                            );
                        },
                        select: null
                    ),
                    FuzzSelection.All,
                    ["drop column", "fk action"],
                    RealDatabase: true,
                    Net: true,
                    ExpectedShapes: [FuzzShape.Computed, FuzzShape.ComputedSourceDrop]
                )
            )
            {
                Tag = RowTag.Ledger("m4-pe3"),
            };
        }
    }
}

/// <summary>
/// 中身のケースの DB 側の図と変更をそのまま使い、差分の選び方だけを強制するケース（選び方の意味は生成器と同じ
/// <see cref="SyncPlanFuzzGenerator.ApplySelection"/>）
/// </summary>
/// <param name="inner">中身のケース（Select は呼ばない）</param>
/// <param name="selection">強制する選び方</param>
/// <param name="selectionSeed">選び方が引く乱数の種（1 項目・種類の集まり・項目ごとの半々）</param>
internal sealed class SelectionOverrideCase(
    ISyncPlanFuzzCase inner,
    FuzzSelection selection,
    int selectionSeed
) : ISyncPlanFuzzCase
{
    /// <inheritdoc/>
    public List<string> Mutations => inner.Mutations;

    /// <inheritdoc/>
    public FuzzLiveSchema BuildLive() => inner.BuildLive();

    /// <inheritdoc/>
    public void Mutate(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    ) => inner.Mutate(entities, relationships, live);

    /// <inheritdoc/>
    public FuzzSelection Select(IReadOnlyList<SchemaDiffItem> items)
    {
        SyncPlanFuzzGenerator.ApplySelection(new Random(selectionSeed), selection, items);
        return selection;
    }
}
