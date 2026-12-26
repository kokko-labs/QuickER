using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>既知の失敗の原因 1 つ（当たる組の全部で起きる）</summary>
/// <param name="Finding">指摘の番号</param>
/// <param name="FixedIn">直す区切り（受け入れた差なら null）</param>
/// <param name="Stage">失敗の段（<see cref="FixedNameRunner"/>）</param>
/// <param name="Applies">当たる組か</param>
/// <param name="DetailContains">失敗の文に含まれる断片（UI カルチャに依らない部分）</param>
/// <param name="AcceptedReason">受け入れた理由（受け入れた差だけ）</param>
internal sealed record FixedNameCause(
    string Finding,
    string? FixedIn,
    string Stage,
    Func<FixedNameConfig, FixedNameCase, bool> Applies,
    string DetailContains,
    string? AcceptedReason = null
);

/// <summary>名前 × 出どころの組の既知の失敗（原因ごとに 1 項目で書き、当たる組 1 つずつの項目へ展開して照合する）</summary>
/// <remarks>
/// 当たる組のどれか 1 つでも失敗しなくなれば赤になる（直ったのに残っている）。当たる組に無い組の失敗と、断片を含まない失敗も赤になる
/// （別の原因を同じ番号へ吸い込まない）。
/// </remarks>
internal static class FixedNameKnownFailures
{
    /// <summary>原因</summary>
    public static IReadOnlyList<FixedNameCause> Causes { get; } =
    [
        new(
            "値オブジェクトのクラス名と同じパラメータ",
            FixedIn: null,
            FixedNameRunner.CompileStage,
            (config, entry) =>
                config.HasValueObjects
                && entry
                    is { Source: FixedNameSource.Parameter, Text: "ZcodeValue", HasOwnType: true },
            "'Create'",
            "クラス名は図と生成オプションから決まるので、パラメータ名の予約に載せない（docs/code-generation-queries.ja.md「簡易 DSL と名前付きクエリの制約」の既知の割り切り）"
        ),
    ];

    /// <summary>直す区切り：特別な列</summary>
    private const string SpecialColumnsSlice = "区切り H（特別な列）";

    /// <summary>rowid の別名の名前の列（<see cref="FixedNameRowIds"/>）の既知の失敗：製品が rowid を引く名前を、値の列が隠す</summary>
    private static IEnumerable<KnownEntry> RowIdEntries =>
        from entry in FixedNameRowIds.Cases
        where !entry.IsKey && entry.Names.Contains("rowid", StringComparer.OrdinalIgnoreCase)
        from step in FixedNameRowIds.Steps
        select new KnownEntry(
            "7CA1",
            KnownKind.Pending,
            SpecialColumnsSlice,
            null,
            entry.Id,
            KnownMatch.ExactSignature,
            step,
            ReasonContains: "（期待 "
        );

    /// <summary>一覧（原因 × 当たる組と、rowid の別名の組）</summary>
    /// <remarks>
    /// 1 つの組に原因が 2 つ当たるときは、先に書いた原因だけを載せる。先の原因だけが
    /// 直ると、断片が合わないか失敗が残るので赤になり、残りの原因へ書き直すことになる。
    /// 組は製品の名簿から作るので、静的な初期化では組み立てず、最初に照合するときに組み立てる。
    /// </remarks>
    public static KnownFailureSet Set => LazySet.Value;

    private static readonly Lazy<KnownFailureSet> LazySet = new(() =>
        new KnownFailureSet(
            EngineIds.CodegenConfig,
            [
                .. (
                    from cause in Causes
                    from config in FixedNameConfig.All
                    from source in Enum.GetValues<FixedNameSource>()
                    from entry in FixedNameGrid.CasesOf(source)
                    where cause.Applies(config, entry)
                    select new KnownEntry(
                        cause.Finding,
                        cause.AcceptedReason is null ? KnownKind.Pending : KnownKind.Accepted,
                        cause.FixedIn,
                        cause.AcceptedReason,
                        FixedNameGrid.Scope(config, entry),
                        KnownMatch.ExactSignature,
                        cause.Stage,
                        ReasonContains: cause.DetailContains
                    )
                ).DistinctBy(entry => (entry.Scope, entry.Signature)),
                .. RowIdEntries,
            ]
        )
    );
}
