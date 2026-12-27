using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using QuickER.Tests.TestSupport.Engines;
using Xunit.Sdk;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>同じ単位（<see cref="SyncLoss.Unit"/>）の失敗をまとめた 1 件</summary>
/// <param name="Source">流した所（<see cref="SyncLossKnownFailures"/> の定数）</param>
/// <param name="Unit">単位</param>
/// <param name="Cases">当たった組の Id（重なりを除いて序数で並べる）</param>
/// <param name="Example">最初の組と、具体的な文・制約</param>
internal sealed record SyncLossObservation(
    string Source,
    string Unit,
    IReadOnlyList<string> Cases,
    string Example
)
{
    /// <summary>組の本数と、組の Id の全部から作る要約値（組が 1 つ増えても減っても入れ替わっても変わる）</summary>
    public string Signature =>
        $"{Cases.Count} "
        + Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Cases)))
        )[..8];
}

/// <summary>知らされずに失われうる形（L1〜L3）の既知の失敗</summary>
/// <remarks>
/// <para>
/// 1 項目は、流した所と単位の組。当たった組の本数と要約値まで合わなければ赤にする（組が増えても、直って減っても、入れ替わっても赤）。
/// 赤の文は、そのまま一覧へ貼れる行を出す。
/// </para>
/// <para>
/// 種の網の本数と要約値は、普段の既定の種の数で流したときだけ比べる。夜間と、種の数を変えた実行では、単位だけを比べる。
/// 夜間の種でだけ起きる単位は、本数と要約値の代わりに <c>nightly</c> と書く。普段の実行で起きれば一覧に無い単位として赤になり、夜間の既定の
/// 種の数で起きなければ、直ったのに残っている項目として赤になる。
/// </para>
/// </remarks>
internal static partial class SyncLossKnownFailures
{
    /// <summary>図に入らない物の行列（<see cref="SyncLossMatrix"/>）</summary>
    public const string Matrix = "matrix";

    /// <summary>型の綴りの総当たり（<see cref="SyncTypeSpellings"/>）</summary>
    public const string Spellings = "spellings";

    /// <summary>能力の組の網の種</summary>
    public static string Seeds(string dialect) => $"seeds/{dialect}";

    /// <summary>能力の組の網の決定的な行・網羅の行</summary>
    public static string Rows(string dialect) => $"rows/{dialect}";

    /// <summary>期待の行</summary>
    public static string Expectations(string dialect) => $"expectations/{dialect}";

    /// <summary>夜間の種でだけ起きる単位の、本数と要約値の欄に書く印</summary>
    private const string NightlyOnly = "nightly";

    /// <summary>組の本数と要約値まで比べる一覧（夜間の種でだけ起きる単位は載せない）</summary>
    private static readonly Lazy<KnownFailureSet> WithCases = new(() =>
        new KnownFailureSet(EngineIds.SyncPlan, [.. Parse(Table, comparesCases: true)])
    );

    /// <summary>単位だけを比べる一覧</summary>
    private static readonly Lazy<KnownFailureSet> UnitsOnly = new(() =>
        new KnownFailureSet(EngineIds.SyncPlan, [.. Parse(Table, comparesCases: false)])
    );

    /// <summary>失敗を単位ごとにまとめる</summary>
    public static IReadOnlyList<SyncLossObservation> Observe(
        string source,
        IEnumerable<(string Id, SyncLoss Loss)> losses
    ) =>
        [
            .. losses
                .GroupBy(x => x.Loss.Unit, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g =>
                {
                    var first = g.MinBy(x => x.Id, StringComparer.Ordinal);
                    return new SyncLossObservation(
                        source,
                        g.Key,
                        [
                            .. g.Select(x => x.Id)
                                .Distinct(StringComparer.Ordinal)
                                .Order(StringComparer.Ordinal),
                        ],
                        $"{first.Id}: {first.Loss.Detail}"
                    );
                }),
        ];

    /// <summary>一覧と両方向に照合し、食い違いの文を返す（無ければ空）</summary>
    /// <param name="source">流した所</param>
    /// <param name="observed">まとめた失敗</param>
    /// <param name="seeds">流した種（決定的な組なら null）</param>
    public static IReadOnlyList<string> Problems(
        string source,
        IReadOnlyList<SyncLossObservation> observed,
        SeedPlan? seeds = null
    )
    {
        var comparesCases =
            seeds is null or { IsDefaultCount: true, Profile: EngineProfile.Regular };
        var failures = observed.Select(o => new EngineFailure(
            $"{o.Source} | {o.Unit}",
            o.Signature,
            $"{o.Signature} | {o.Unit} :: {o.Example}",
            seeds is null ? null : 0
        ));
        bool Owns(string scope) => scope.StartsWith(source + " | ", StringComparison.Ordinal);
        var known = (comparesCases ? WithCases : UnitsOnly).Value;
        var report = seeds is null
            ? known.Classify(failures, Owns)
            : known.Classify(failures, seeds, Owns);
        return
        [
            .. report.Unknown.Select(f =>
                $"{source}: 一覧に無い（または組が変わった）: {f.Detail}"
            ),
            .. report.NotObserved.Select(e =>
                $"{source}: 一覧にあるのに起きない: {e.Finding} {e.Signature} | {e.Scope}"
            ),
        ];
    }

    /// <summary>食い違いがあれば赤にする</summary>
    public static void Assert(string source, IReadOnlyList<SyncLossObservation> observed)
    {
        if (Problems(source, observed) is { Count: > 0 } problems)
        {
            throw new XunitException(string.Join("\n", problems));
        }
    }

    /// <summary>一覧の本文を読む（<c># 指摘 @ 直す区切り</c> の下に <c>流した所 | 本数 要約値 | 単位</c> を並べる）</summary>
    private static IEnumerable<KnownEntry> Parse(string table, bool comparesCases)
    {
        var (finding, fixedIn) = ("", "");

        foreach (var line in table.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (line.StartsWith('#'))
            {
                var head = line[1..].Split('@');
                (finding, fixedIn) = (head[0].Trim(), head[1].Trim());
                continue;
            }

            var parts = line.Split('|', 3);
            var (source, signature, unit) = (parts[0].Trim(), parts[1].Trim(), parts[2].Trim());
            var nightlyOnly = signature == NightlyOnly;

            if (comparesCases && nightlyOnly)
            {
                continue;
            }

            yield return new KnownEntry(
                finding,
                KnownKind.Pending,
                fixedIn,
                null,
                $"{source} | {unit}",
                comparesCases ? KnownMatch.ExactSignature : KnownMatch.KeyOnly,
                comparesCases ? signature : null,
                RandomSeeds: source.StartsWith("seeds/", StringComparison.Ordinal),
                Reproduction: nightlyOnly
                    ? KnownReproduction.NightlySeeds
                    : KnownReproduction.RegularSeeds
            );
        }
    }
}
