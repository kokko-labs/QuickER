using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// SQL Server の系統の乱数の保存で、実装先の行を基準の QuickER 版の行と比べる（比べ方の例外は、断る理由が 2 つ以上ある保存の 1 つ）
/// </summary>
/// <remarks>
/// <para>
/// 例外：結果の行（先頭）が、基準も実装先も「単独でも保存が断られる理由」（候補）のどれかなら同じとみなす。候補は、単独でも
/// 競合になる行の理由とキーの組（<see cref="IndependentConflicts"/>）と、保存先の断り
/// （<see cref="IsRefusedByStore"/> が真のときだけ）。どれも生成器が引いた行の役から決め、観測した結果からは決めない。
/// 違う組が両方とも候補に入るのは候補が 2 つ以上ある保存だけ（候補が 1 つなら両方がその組で、行はもともと同じ）なので、
/// 例外が効くのは「断る理由が 2 つ以上ある保存」に限られる。どの理由を報告するかは文の順で決まり、QuickER 版は
/// グラフ保存の書く順（削除しない書き込み → 削除）、EF Core は代替キーを先に書いた後の 1 回の SaveChanges の中で自分で決めた順で、
/// 最初に断られた文の理由を報告するため（docs の EF Core の節）。
/// </para>
/// <para>
/// 競合の結果としてだけ起きる保存先の断り（もう無い kit が取るはずだった code を、部品が指す形など）は候補にしない。本当の理由は
/// 1 つなので、ほかの理由を答えるのは違いのまま（<see cref="HidesGoneTaker"/>）。
/// </para>
/// <para>
/// 結果の行の後ろ（行ごとの版・保存先）は例外のときも等しさを求める。候補の外のキーや、役に合わない理由（消えた行の Modified・
/// 版の古い行の NotFound）は違いのまま。
/// </para>
/// </remarks>
internal static partial class BackendParitySqlServerSaveComparison
{
    /// <summary>
    /// 単独でも競合になる行（Before のフックが飛ばさない行のうち、insertWhenUpdateMissing なしで他者が消した行＝NotFound と、
    /// Optimistic で他者が版を進めた行＝Modified）と、その行が報告されるときの理由・キー
    /// </summary>
    public static IReadOnlyList<(
        SaveConflictReason Reason,
        string Type,
        string Key
    )> IndependentConflicts(SqlServerSaveScenario scenario) =>
        [
            .. scenario
                .Rows.Where(row => !row.Skipped && !row.IsNew())
                .Select(row =>
                    (
                        Row: row,
                        Reason: row.Condition switch
                        {
                            SaveRowCondition.Gone when !scenario.InsertWhenUpdateMissing =>
                                (SaveConflictReason?)SaveConflictReason.NotFound,
                            SaveRowCondition.Stale
                                when scenario.Mode == ConcurrencyMode.Optimistic =>
                                SaveConflictReason.Modified,
                            _ => null,
                        }
                    )
                )
                .Where(candidate => candidate.Reason is not null)
                .Select(candidate =>
                    (
                        candidate.Reason!.Value,
                        nameof(KitEntity),
                        candidate.Row.KitId.ToString(CultureInfo.InvariantCulture)
                    )
                ),
            // 部品は版を持たず Before のフックも無いので、他者が消した更新・付け替えの部品だけが NotFound になる
            .. scenario
                .Parts.Where(part =>
                    part.Condition == SaveRowCondition.Gone
                    && part.Role is SavePartRole.Update or SavePartRole.Move
                    && !scenario.InsertWhenUpdateMissing
                )
                .Select(part =>
                    (
                        SaveConflictReason.NotFound,
                        nameof(KitPartEntity),
                        part.PartId.ToString(CultureInfo.InvariantCulture)
                    )
                ),
        ];

    /// <summary>単独でも保存先が断る保存か（競合にならずに書く kit が、飛ばされて残る kit の code を取るか、2 つの kit が code を入れ替える）</summary>
    /// <remarks>ほかの行の競合が直っても断られる形だけを真にする。取る kit 自身が競合になる保存は、理由が競合の 1 つなので偽。</remarks>
    public static bool IsRefusedByStore(SqlServerSaveScenario scenario) =>
        scenario.Rows.Any(taker =>
            IsWritten(scenario, taker)
            && scenario.Rows.Any(holder =>
                !holder.IsNew()
                && holder.InitialCode == taker.TakenCode()
                && (
                    holder is { Skipped: true, Condition: not SaveRowCondition.Gone }
                    || (
                        taker.Role == SaveRowRole.SwapCode
                        // もう無い kit は保存先の code を持たないので、片方を挿入し直す入れ替えは通る
                        && taker.Condition != SaveRowCondition.Gone
                        && holder.Condition != SaveRowCondition.Gone
                        && IsWritten(scenario, holder)
                    )
                )
            )
        );

    /// <summary>もう無い kit が、消す kit の code を取り、書く部品がその code を指す保存で、競合の代わりに保存先の断りを答えたか</summary>
    /// <remarks>
    /// EF Core 版は、部品の更新を code を手放す kit の削除より先に送る。取る kit がもう無いと、削除が外部キーに断られて、
    /// 無いことを報告する前に止まる。
    /// </remarks>
    public static bool HidesGoneTaker(SaveDifference difference) =>
        difference.Actual.FirstOrDefault() == StoreRejected
        && difference.Baseline.Count > 0
        && difference
            .Actual.Skip(1)
            .SequenceEqual(difference.Baseline.Skip(1), StringComparer.Ordinal)
        && ParseConflict(difference.Baseline[0]) is { Reason: SaveConflictReason.NotFound } reported
        && IndependentConflicts(difference.Scenario).Contains(reported)
        && difference.Scenario.Rows.Any(taker =>
            taker
                is {
                    Role: SaveRowRole.TakeDeletedCode,
                    Condition: SaveRowCondition.Gone,
                    Skipped: false
                }
            && difference.Scenario.Parts.Any(part =>
                part.TargetKitId == taker.KitId
                && part.Role is SavePartRole.Move or SavePartRole.New
                && part.Condition != SaveRowCondition.Gone
            )
        );

    /// <summary>この kit の文を、競合にならずに流すか</summary>
    private static bool IsWritten(SqlServerSaveScenario scenario, SaveRowPlan row) =>
        !row.Skipped
        && row.Condition switch
        {
            SaveRowCondition.Gone => scenario.InsertWhenUpdateMissing,
            SaveRowCondition.Stale => scenario.Mode == ConcurrencyMode.ForceOverwrite,
            _ => true,
        };

    /// <summary>
    /// 実装先の行が基準の行と違えば違いの説明を、同じ（例外の条件で同じとみなすときも含む）なら null を返す
    /// </summary>
    public static string? Difference(
        SqlServerSaveScenario scenario,
        IReadOnlyList<string> baseline,
        IReadOnlyList<string> actual
    )
    {
        if (baseline.SequenceEqual(actual, StringComparer.Ordinal))
        {
            return null;
        }

        var candidates = IndependentConflicts(scenario);

        if (
            baseline.Count > 0
            && actual.Count == baseline.Count
            && IsCandidate(baseline[0])
            && IsCandidate(actual[0])
            && baseline.Skip(1).SequenceEqual(actual.Skip(1), StringComparer.Ordinal)
        )
        {
            return null;
        }

        return "differs";

        bool IsCandidate(string outcome) =>
            outcome == StoreRejected
                ? IsRefusedByStore(scenario)
                : ParseConflict(outcome) is { } reported && candidates.Contains(reported);
    }

    /// <summary>保存先が制約で断った結果の行</summary>
    private const string StoreRejected = "throws store-rejected";

    /// <summary>結果の行の書き方（競合は型とキーまで書く）</summary>
    public static string ConflictLine(SaveConflictException conflict) =>
        $"throws SaveConflictException reason={conflict.Reason} type={conflict.EntityTypeName} key={conflict.Key}";

    /// <summary>競合の結果の行から理由と型とキーを読む（競合の行でなければ null）</summary>
    private static (SaveConflictReason Reason, string Type, string Key)? ParseConflict(
        string line
    ) =>
        ConflictPattern().Match(line) is { Success: true } match
        && Enum.TryParse<SaveConflictReason>(match.Groups[1].Value, out var reason)
            ? (reason, match.Groups[2].Value, match.Groups[3].Value)
            : null;

    /// <summary>基準と違った 1 つの保存</summary>
    /// <param name="Scenario">保存</param>
    /// <param name="Baseline">基準の行</param>
    /// <param name="Actual">実装先の行</param>
    public sealed record SaveDifference(
        SqlServerSaveScenario Scenario,
        IReadOnlyList<string> Baseline,
        IReadOnlyList<string> Actual
    );

    [GeneratedRegex(
        "^throws SaveConflictException reason=([A-Za-z]+) type=([A-Za-z]*) key=(.*)$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex ConflictPattern();
}
