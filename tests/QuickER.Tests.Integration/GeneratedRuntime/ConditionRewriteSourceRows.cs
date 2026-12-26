using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport.ValuePools;
using Condition = System.Linq.Expressions.Expression<System.Func<
    QuickER.Tests.Integration.GeneratedRuntime.RewriteEntity,
    bool
>>;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>C# のソースに書いた条件 1 つ（コンパイラだけが作る式の木を流す）</summary>
/// <param name="Id">行の名前</param>
/// <param name="Rule">同じ形を実行時に組む規則の名前（どの規則も作らない形なら null）</param>
/// <param name="Condition">流す条件（流すときに組む）</param>
/// <param name="Expected">C# が中身で比べるか C# で評価できる、同じ意味の条件（<see cref="Condition"/> の C# の答えが期待なら null）</param>
/// <param name="OnlyEfCore">EF Core だけが読む書き方か（EF Core 版だけへ流す）</param>
internal sealed record RewriteSourceRow(
    string Id,
    string? Rule,
    Func<Condition> Condition,
    Func<Condition>? Expected = null,
    bool OnlyEfCore = false
);

/// <summary>C# のソースに書いた条件の一覧</summary>
/// <remarks>
/// 実行時に組む木では出ない形（コレクション式の受け手の型・配列の <c>Contains</c> の解決先・クロージャのクラス・定数の畳み込み・
/// 別の問い合わせのラムダ）を受け持つ。
/// </remarks>
internal static class ConditionRewriteSourceRows
{
    /// <summary>行</summary>
    public static IReadOnlyList<RewriteSourceRow> All { get; } =
    [
        new(
            "source-pair-int",
            "list-expression-pair",
            () =>
            {
                IReadOnlyList<int> ids = [10, 7];

                return x => ids.Contains(x.IntReq);
            }
        ),
        new(
            "source-pair-int-nullable",
            "list-expression-pair",
            () =>
            {
                IReadOnlyList<int?> ids = [10, null];

                return x => ids.Contains(x.IntA);
            }
        ),
        new(
            "source-pair-string",
            "list-expression-pair",
            () =>
            {
                IReadOnlyList<string?> names = ["id", "a"];

                return x => names.Contains(x.Name);
            }
        ),
        new(
            "source-single-int",
            "list-expression-single",
            () =>
            {
                IReadOnlyList<int> ids = [10];

                return x => ids.Contains(x.IntReq);
            }
        ),
        new(
            "source-single-string",
            "list-expression-single",
            () =>
            {
                IReadOnlyList<string?> names = ["id"];

                return x => names.Contains(x.Name);
            }
        ),
        new(
            "source-sequence-int",
            "list-expression-sequence",
            () =>
            {
                IEnumerable<int> ids = [10, 7];

                return x => ids.Contains(x.IntReq);
            }
        ),
        new(
            "source-array-int",
            "list-array",
            () =>
            {
                int[] ids = [10, 7];

                return x => ids.Contains(x.IntReq);
            }
        ),
        new(
            "source-array-int-negated",
            "list-array",
            () =>
            {
                int?[] ids = [10, 7];

                return x => !ids.Contains(x.IntA);
            }
        ),
        new(
            "source-array-string",
            "list-array",
            () =>
            {
                string?[] names = ["id", "a"];

                return x => names.Contains(x.Name);
            }
        ),
        new(
            "source-local-array",
            "mix-and-local-contains",
            () =>
            {
                int[] modes = [1, 2];
                var mode = 2;

                return x => modes.Contains(mode) && x.IntReq == 10;
            }
        ),
        new(
            "source-nullable-decimal",
            "column-to-nullable-decimal",
            () =>
            {
                decimal? limit = 10m;

                return x => x.IntReq == limit;
            }
        ),
        new(
            "source-nullable-decimal-list",
            "list-wider-nullable-elements",
            () =>
            {
                List<decimal?> limits = [10m, 7m];

                return x => limits.Contains(x.IntReq);
            }
        ),
        new("source-short-literal", null, () => x => x.ShortA == 10),
        new("source-char-literal", null, () => x => x.Mark == 'b'),
        new("source-char-greater", null, () => x => x.Mark > 'a'),
        new(
            "source-interpolated-string",
            null,
            () =>
            {
                var suffix = "d";

                return x => x.Name == $"i{suffix}";
            }
        ),
        new("source-folded-constant", null, () => x => x.LongA > 2 * 3 && x.Name != "i" + "d"),
        // 一覧を、別の行のナビゲーションを読む問い合わせから作る
        new(
            "source-list-from-navigation-query",
            null,
            () =>
            {
                var captured = new List<RewriteEntity>
                {
                    new()
                    {
                        Id = 2,
                        RewriteNotes = [new RewriteNoteEntity { NoteId = 1, RewriteId = 2 }],
                    },
                    new() { Id = 3 },
                };

                return x =>
                    captured
                        .Where(row => row.RewriteNotes.Count > 0)
                        .Select(row => row.Id)
                        .ToList()
                        .Contains(x.Id);
            }
        ),
        new(
            "source-user-static-contains",
            "list-user-static-contains",
            () =>
            {
                List<byte[]?> values =
                [
                    [1],
                    [2, 3],
                ];

                return x => RewriteSets.Contains(values, x.Bin);
            }
        ),
        new(
            "source-string-method-pattern",
            null,
            () =>
            {
                var pattern = "d";

                return x => x.Name != null && x.Name.Contains(pattern);
            }
        ),
        new(
            "source-non-ascii-value",
            null,
            () =>
            {
                var value = TextEdges.KanjiNihon;

                return x => x.Ansi == value;
            },
            () => x => false
        ),
        new(
            "source-ef-constant-pattern",
            null,
            () =>
            {
                var pattern = "d";

                return x => x.Name != null && x.Name.Contains(EF.Constant(pattern));
            },
            () => x => x.Name != null && x.Name.Contains("d"),
            OnlyEfCore: true
        ),
        new(
            "source-ef-parameter-pattern",
            null,
            () =>
            {
                var pattern = "d";

                return x => x.Name != null && x.Name.Contains(EF.Parameter(pattern));
            },
            () => x => x.Name != null && x.Name.Contains("d"),
            OnlyEfCore: true
        ),
    ];
}
