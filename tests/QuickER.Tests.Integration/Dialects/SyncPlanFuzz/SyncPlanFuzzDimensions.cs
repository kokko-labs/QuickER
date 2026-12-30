using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの次元表・網羅しない組の一覧・台帳の行
/// </summary>
/// <remarks>
/// <para>
/// ケースは、種 1 つの結果（<see cref="FuzzSeedOutcome"/>）と、その種が目標の図へ加えた変更 1 つの組。観測は種を流し終えた
/// 結果を読むだけで、生成器の乱数を引かない（種の指紋は変わらない）。変更の種類は、生成器が書いた変更の文の頭
/// （<see cref="MutationKinds"/>）で決め、知らない頭は文の頭の語をそのまま水準にする＝宣言していない水準として観測が断る。
/// </para>
/// <para>
/// 範囲は方言の名前。網羅しない組の照合は、既定の種の数で、普段の既定の種の数が <c>ShapeCoverageMinimumSeeds</c>（50）以上の
/// 方言で行う（5 方言とも＝SQLite 2000・MySQL 150・SQL Server 100・PostgreSQL 100・Oracle 60）。
/// </para>
/// </remarks>
internal static class SyncPlanFuzzDimensions
{
    /// <summary>差分の選び方</summary>
    public const string Selection = "Selection";

    /// <summary>目標の図へ加えた変更の種類</summary>
    public const string Mutation = "Mutation";

    /// <summary>
    /// 生成器（<see cref="SyncPlanFuzzGenerator"/> の Mutate）が書く変更の文の頭（長い頭から照合する＝<c>drop tables</c> を
    /// <c>drop table</c> より先に）。<c>alter type ... (duplicated fk)</c> は同じ列に外部キー 2 本の形の型の変更として分ける
    /// </summary>
    public static IReadOnlyList<string> MutationKinds { get; } =
    [
        "rename table case",
        "rename column case",
        "add table",
        "drop table",
        "drop tables",
        "add column",
        "drop column",
        "alter type",
        "alter type duplicated fk",
        "nullable",
        "reorder pk",
        "extend pk",
        "shrink pk",
        "move pk",
        "replace pk",
        "remove pk",
        "add fk",
        "drop fk",
        "fk action",
        "add unique",
        "drop unique",
        "change unique",
        "computed type",
        "computed nullable",
        "reorder columns",
        "reorder referenced pk",
        "retarget fk",
        "drop one of duplicated fks",
        "alter type duplicated unique",
        "drop one of duplicated uniques",
        "respell type",
        "set description",
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.SyncPlan,
            [
                new Factor(
                    Selection,
                    Enum.GetValues<FuzzSelection>()
                        .Select(value => new Level(value.ToString()))
                        .ToList(),
                    "差分の選び方（種ごとに 1 つ）"
                ),
                new Factor(
                    Mutation,
                    MutationKinds
                        .Select(kind =>
                            kind switch
                            {
                                // 主キーの移動は、SQLite の rowid の別名（入れた NULL を採番の値へ置き換える主キー）へ写す列を作る
                                // （行の水準 null-data の主キーの移動は NULL を含む列へ移す＝移送の前のガードを通る）
                                "move pk" => new Level(
                                    kind,
                                    CapabilitySource(
                                        nameof(
                                            QuickER
                                                .Provider
                                                .SyncDialectCapabilities
                                                .SingleColumnPrimaryKeyReplacesNull
                                        )
                                    )
                                ),
                                // 型の変更は、外部キーを外し直さない方言の前寄せで、残す外部キーの相手の端との型の組を DB が必ず
                                // 断るか（関数の宣言＝方言の固定の水準にできない）を読む
                                "alter type" => new Level(
                                    kind,
                                    CapabilitySource(
                                        nameof(
                                            QuickER
                                                .Provider
                                                .SyncDialectCapabilities
                                                .IncompatibleForeignKeyTypeVerdict
                                        )
                                    )
                                ),
                                // 一意制約の追加は、名前の重なりの判定で修飾の無い表のスキーマ（null の方言があり、方言の固定の
                                // 水準にできない）を読む。別のスキーマの名前つきの制約の水準が、同じ名前の追加を作る
                                "add unique" => new Level(
                                    kind,
                                    CapabilitySource(
                                        nameof(
                                            QuickER
                                                .Provider
                                                .SyncDialectCapabilities
                                                .UnqualifiedTableSchema
                                        )
                                    )
                                ),
                                // 一意制約の削除は、外部キーを外し直さない方言の前寄せで、残るキーが外部キーを支えるか（null の方言が
                                // あり、方言の固定の水準にできない）を読む。外部キーを支える一意制約の削除の水準が、キーの削除の組を作る
                                "drop unique" => new Level(
                                    kind,
                                    CapabilitySource(
                                        nameof(
                                            QuickER
                                                .Provider
                                                .SyncDialectCapabilities
                                                .ForeignKeySupportAfterKeyDrop
                                        )
                                    )
                                ),
                                // 外部キーの追加は、足す文が両端の型の組を受けるか（関数の宣言＝方言の固定の水準にできない）を読む。答えごとの
                                // 組は期待の行 plan-fk-addition-* が 5 方言で流す
                                "add fk" => new Level(
                                    kind,
                                    CapabilitySource(
                                        nameof(
                                            QuickER
                                                .Provider
                                                .SyncDialectCapabilities
                                                .DifferingForeignKeyTypesOnAddition
                                        )
                                    )
                                ),
                                _ => new Level(kind),
                            }
                        )
                        .ToList(),
                    "目標の図へ加えた変更の種類（種ごとに 1〜5 個）"
                ),
            ]
        );

    /// <summary>変更の種類の水準が読む方言の宣言（製品の型のプロパティ）</summary>
    private static AxisMember CapabilitySource(string member) =>
        AxisMember.Property(typeof(QuickER.Provider.SyncDialectCapabilities), member);

    /// <summary>網羅しない組の一覧（範囲は方言の名前）</summary>
    /// <remarks>
    /// 載せるのは受け入れ（製品か DB の事実）だけ。既定の種の並びで欠ける変更の種類と選び方の組は、網羅の行
    /// （<see cref="SyncPlanCoverageRows"/>）が種の前に流して埋める（網羅の行は既定の種の並びに合わせて選んだので、生成器を変えて
    /// 種の指紋が変わったら、指紋と一緒に網羅の行も選び直す）。
    /// </remarks>
    public static CoverageGapSet Gaps { get; } =
        CoverageGap.Set(
            EngineIds.SyncPlan,
            [
                // 変更の種類を作らない方言の欠け（選び方の 5 通りの全部）
                MissingMutationGap(
                    "sqlite",
                    "respell type",
                    "SQLite は宣言の型をそのまま覚え、型の正規化を持たない（製品の事実＝NormalizeTypeNotation が恒等）ので、同じ型の別の綴りが無い"
                ),
                MissingMutationGap(
                    "sqlite",
                    "set description",
                    "SQLite は表と列の説明を保存しない（製品の事実＝SupportsDescriptions が偽）ので、生成器は説明を作らない"
                ),
                // SQLite の DB は同じ列の並びの UNIQUE 制約を 1 つの索引にまとめ（取り込むと 1 つ）、目標の図の変更でも重ねない
                // （SyncPlanFuzzDialect.DistinguishesSameSetConstraints）ので、同じ列の並びの一意制約 2 つを前提にする変更は作れない
                MissingMutationGap(
                    "sqlite",
                    "alter type duplicated unique",
                    "SQLite は同じ列の並びの UNIQUE 制約を 1 つの索引にまとめ（DB の事実）、製品は名前の無い制約を同じ列集合の DB の制約で満たされるとみなす（製品の事実）ので、同じ列の並びの一意制約 2 つの形が無い"
                ),
                MissingMutationGap(
                    "sqlite",
                    "drop one of duplicated uniques",
                    "SQLite は同じ列の並びの UNIQUE 制約を 1 つの索引にまとめ（DB の事実）、製品は名前の無い制約を同じ列集合の DB の制約で満たされるとみなす（製品の事実）ので、同じ列の並びの一意制約 2 つの形が無い"
                ),
                // Oracle の DB は同じ定義の外部キー 2 本・同じ列の並びの一意制約 2 つを持てないので、生成器はその形を作らない
                // （SyncPlanFuzzDialect.AllowDuplicateForeignKeys・AllowDuplicateUniqueConstraints が偽）。2026-11-14 の実 DB の
                // 300 種の記録で 4 つの変更の種類はどれも 0 回
                MissingMutationGap(
                    "oracle",
                    "alter type duplicated fk",
                    "Oracle は同じ定義（子の表・親の表・列の組）の外部キーを 2 本持てない（DB の事実＝ORA-02275・生成器の宣言 AllowDuplicateForeignKeys が偽）ので、同じ列ペアの外部キー 2 本の形が無い"
                ),
                MissingMutationGap(
                    "oracle",
                    "drop one of duplicated fks",
                    "Oracle は同じ定義（子の表・親の表・列の組）の外部キーを 2 本持てない（DB の事実＝ORA-02275・生成器の宣言 AllowDuplicateForeignKeys が偽）ので、同じ列ペアの外部キー 2 本の形が無い"
                ),
                MissingMutationGap(
                    "oracle",
                    "alter type duplicated unique",
                    "Oracle は同じ列の並びに一意制約を 2 つ張れない（DB の事実＝ORA-02261・生成器の宣言 AllowDuplicateUniqueConstraints が偽）ので、同じ列の並びの一意制約 2 つの形が無い"
                ),
                MissingMutationGap(
                    "oracle",
                    "drop one of duplicated uniques",
                    "Oracle は同じ列の並びに一意制約を 2 つ張れない（DB の事実＝ORA-02261・生成器の宣言 AllowDuplicateUniqueConstraints が偽）ので、同じ列の並びの一意制約 2 つの形が無い"
                ),
                // SQL Server の参照アクションの変更（生成器が作らない＝AllowCascade が偽）と、MySQL・SQL Server・PostgreSQL・Oracle の
                // 変更の種類と選び方の組で既定の種の並びに出ないもの（出にくい変更 × 選び方）は、網羅の行（SyncPlanCoverageRows）が埋める
            ]
        );

    /// <summary>変更の種類が一度も出ない方言の欠け（選び方の 5 通りの全部・受け入れ＝製品か DB の事実）</summary>
    private static CoverageGapEntry MissingMutationGap(
        string dialect,
        string mutation,
        string reason
    ) =>
        CoverageGap.AcceptedMatching(
            dialect,
            "P2-4",
            reason,
            Selection,
            Mutation,
            (_, kind) => kind == mutation
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.SyncPlan,
            "Fuzz",
            "同期計画の総当たり（5 方言の実 DB）",
            Table,
            SyncPlanScenarios.Table.Count + SyncPlanCoverageRows.Table.Count,
            [
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanCoverageRows.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzDialect.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzDimensions.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzGenerator.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzKnownFailures.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzRunner.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanFuzzTestsBase.cs",
                "tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanScenarios.cs",
            ],
            [
                "src/QuickER.Provider/SchemaDiffService.cs",
                "src/QuickER.Provider/SyncPlanner.cs",
                "src/QuickER.Provider/SyncPlanContext.cs",
                "src/QuickER.Provider/Sync",
                "src/QuickER.Provider/SyncPlan.cs",
                "src/QuickER.Provider/SyncDialectCapabilities.cs",
                "src/QuickER.Provider/SyncScriptBuilderBase.cs",
                "src/QuickER.Provider/SyncScriptBuilderHelper.cs",
                "src/QuickER.Provider.MySql",
                "src/QuickER.Provider.Oracle",
                "src/QuickER.Provider.PostgreSql",
                "src/QuickER.Provider.SqlServer",
                "src/QuickER.Provider.Sqlite",
            ]
        );

    /// <summary>種 1 つの結果を、変更ごとのケースとして数える（結果を読むだけで乱数を引かない）</summary>
    /// <param name="counter">数える先</param>
    /// <param name="outcome">種 1 つの結果</param>
    public static void Observe(CoverageCounter counter, FuzzSeedOutcome outcome)
    {
        foreach (var mutation in outcome.Mutations)
        {
            counter.Observe(
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [Selection] = outcome.Selection.ToString(),
                    [Mutation] = KindOf(mutation),
                }
            );
        }
    }

    /// <summary>変更の文の種類（知らない頭は文の頭の 2 語を返す＝宣言していない水準）</summary>
    internal static string KindOf(string mutation)
    {
        if (mutation.StartsWith("alter type ", StringComparison.Ordinal))
        {
            if (mutation.EndsWith(" (duplicated fk)", StringComparison.Ordinal))
            {
                return "alter type duplicated fk";
            }

            if (mutation.EndsWith(" (duplicated unique)", StringComparison.Ordinal))
            {
                return "alter type duplicated unique";
            }
        }

        var kind = MutationKinds
            .Where(kind => mutation.StartsWith(kind + " ", StringComparison.Ordinal))
            .OrderByDescending(kind => kind.Length)
            .FirstOrDefault();

        return kind ?? $"(unknown: {string.Join(' ', mutation.Split(' ').Take(2))})";
    }
}
