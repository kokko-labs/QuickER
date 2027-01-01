using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Runtime;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>保存の断りの文に出る行と、例外が名指しする行（<see cref="SaveRefusedException.Rows"/>）の照合</summary>
/// <remarks>
/// サーバーは、名指しした行が全部クライアントの送った行のときだけ文を返す。文に出る行が一覧に無いと、サーバーの中だけの行のキーが
/// クライアントへ漏れる。断りの答えを読む網（保存の順・フックの総当たり・早見表）が、どの断りでも通す。
/// </remarks>
internal static partial class SaveRefusalRows
{
    /// <summary>断りの例外なら、文に出る行を過不足なく名指ししていることを確かめる</summary>
    /// <remarks>答えの文字にすると、どの実装先も同じように漏れたときに、実装先を比べる網が見逃すので、その場で失敗させる。</remarks>
    /// <param name="thrown">保存の投げた例外</param>
    public static void Verify(Exception? thrown)
    {
        // サーバーが理由を伏せた断りは、行を名指ししない
        if (
            thrown is SaveRefusedException refusal
            && !(
                refusal.Rows.Count == 0
                && refusal.Message.StartsWith(Withheld, StringComparison.Ordinal)
            )
            && MissingFrom(refusal) is { } missing
        )
        {
            Assert.Fail($"断りの例外の行の一覧が文と合わない（{missing}）: {refusal.Message}");
        }
    }

    private const string Withheld = "The save was refused: ";

    /// <summary>文に「型 with key キー」で出るのに一覧に無い行か、一覧の誤り（空・同じ行が 2 回・文の言うインスタンスの数と違う）。無ければ <c>null</c></summary>
    /// <remarks>
    /// 断った保存は、フックの変えた主キーを元へ戻す。キーは戻った後の行と比べるので、文がフックの変えたキーで名指しする断りは、
    /// 型だけを比べる。
    /// </remarks>
    /// <param name="refusal">断りの例外</param>
    private static string? MissingFrom(SaveRefusedException refusal)
    {
        var comparesKeys = !refusal.Message.Contains(
            "with the marks the save hooks made",
            StringComparison.Ordinal
        );

        foreach (Match named in NamedRow().Matches(refusal.Message))
        {
            var type = named.Groups["type"].Value;
            var key = named.Groups["key"].Value;

            if (
                !refusal.Rows.Any(row =>
                    row.GetType().Name == type
                    && (!comparesKeys || Describe(GraphConsistency.KeyValueOf(row)) == key)
                )
            )
            {
                return named.Value;
            }
        }

        if (
            Instances().Match(refusal.Message) is { Success: true } counted
            && int.Parse(counted.Groups[1].Value, CultureInfo.InvariantCulture)
                != refusal.Rows.Count
        )
        {
            return $"{counted.Value} に {refusal.Rows.Count} 行";
        }

        return refusal.Rows.Count == 0 ? "行を 1 つも名指ししない"
            : refusal.Rows.Distinct<EntityBaseCore>(ReferenceEqualityComparer.Instance).Count()
            < refusal.Rows.Count
                ? "同じ行を 2 回名指しする"
            : null;
    }

    /// <summary>文と同じ書き方の主キー</summary>
    private static string Describe(object? key) =>
        key switch
        {
            null => "null",
            object?[] parts => $"({string.Join(", ", parts.Select(Describe))})",
            string text => $"'{text}'",
            byte[] bytes => Convert.ToHexString(bytes),
            _ => Convert.ToString(key, CultureInfo.InvariantCulture)!,
        };

    [GeneratedRegex(@"(?<type>\S+)(?: instance)? with key (?<key>\((?:[^()])*\)|'[^']*'|[^\s,]+)")]
    private static partial Regex NamedRow();

    [GeneratedRegex(@"is reached through (\d+) instances")]
    private static partial Regex Instances();
}
