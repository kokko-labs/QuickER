using System.Linq.Expressions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>C# と違ってよい組の宣言（断るのが正しい形と、docs が割り切りと書いた違う答え）</summary>
/// <remarks>理由は docs の節を出典にする。docs に無い違いはここへ足さず、直す区切りの付いた既知の失敗にする。</remarks>
internal static class ConditionRewriteRefusals
{
    private const string Docs = "docs/code-generation-queries.md";

    private const string Translatable =
        $"QuickER 版が翻訳できる形の一覧に無い（{Docs}「Queries (expression tree → SQL)」）。断らずに答えるようになって赤が出たら、docs の一覧にその形が載ったかも見る";

    private const string Arithmetic =
        $"QuickER 版は算術を翻訳しない（{Docs}「Queries (expression tree → SQL)」）";

    /// <summary>QuickER 版の実装先（式の翻訳器は 1 つを共有する）</summary>
    private static readonly RuntimeTarget[] QuickEr =
    [
        RuntimeTarget.AdoSqlite,
        RuntimeTarget.AdoSqlServer,
    ];

    private static readonly RuntimeTarget[] Sqlite = [RuntimeTarget.AdoSqlite];

    /// <summary>「翻訳できない式」として断る規則と、断ってよい根拠</summary>
    private static readonly IReadOnlyDictionary<string, string> Untranslatable = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["column-coalesce"] = $"列の ?? は、{Translatable}",
        ["compare-equals-true"] = $"条件を値として true と比べる形は、{Translatable}",
        ["compare-static-object-equals"] =
            $"静的な Equals は、列に対して呼んだ Equals だけを翻訳するので断る（{Docs}「Null compensation」）",
        ["compare-static-object-equals-variable"] =
            $"静的な Equals は、列に対して呼んだ Equals だけを翻訳するので断る（{Docs}「Null compensation」）",
        ["compare-value-equals-column"] =
            $"値に対して呼んだ Equals は、列に対して呼んだ Equals だけを翻訳するので断る（{Docs}「Null compensation」）",
        ["compare-default-comparer"] = $"比較器の Equals は、{Translatable}",
        ["compare-compare-to"] = $"CompareTo は、{Translatable}",
        ["compare-string-compare-to"] = $"文字列の CompareTo は、{Translatable}",
        ["compare-string-compare"] = $"string.Compare は、{Translatable}",
        ["compare-string-lowered"] = $"列の ToLower は、{Translatable}",
        ["list-any"] = $"値の一覧の Any は、{Translatable}",
        ["list-all"] = $"値の一覧の All は、{Translatable}",
        ["list-any-wider"] = $"値の一覧の Any は、{Translatable}",
        ["list-all-wider"] = $"値の一覧の All は、{Translatable}",
        ["column-scaled"] = Arithmetic,
        ["column-divided"] = Arithmetic,
        ["column-divided-constant"] = Arithmetic,
        ["list-scaled"] = Arithmetic,
        ["mix-conditional"] =
            $"QuickER 版は条件演算子を翻訳しない（{Docs}「Queries (expression tree → SQL)」）",
    };

    /// <summary>比べ方を利用者のコードが決めるので断る一覧の規則と、断りの文の断片</summary>
    private static readonly IReadOnlyDictionary<string, string> UserComparisons = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["list-comparer"] = "the comparer decides",
        ["list-user-static-contains"] = "A user-defined Contains of RewriteSets",
        ["list-user-type-contains"] = "A Contains answered by RewriteLastOnlyList",
    };

    /// <summary>QuickER 版が条件を SQL へ訳すときに断る規則か</summary>
    /// <param name="cell">組</param>
    public static bool RefusesRule(RewriteCell cell) =>
        cell.Rule is { } rule
        && (Untranslatable.ContainsKey(rule.Id) || UserComparisons.ContainsKey(rule.Id));

    /// <summary>宣言</summary>
    public static IReadOnlyList<RewriteDeclaration> All { get; } =
    [
        Refuses(
            QuickEr,
            "ordering-condition",
            $"{TranslatorParityRuntimeTestsBase.OrderingExpressionKey}（条件をキーにした並びも、同じ判定が断る）",
            cell =>
                cell.Orders
                || cell
                    is {
                        Use: RewriteUse.OrderByKey,
                        Rule.Id: "column-scaled" or "column-divided" or "column-divided-constant"
                    },
            "Only entity properties can be specified as an ordering"
        ),
        .. Untranslatable.Select(pair =>
            Refuses(
                QuickEr,
                pair.Key,
                pair.Value,
                cell => cell.Filters && cell.Rule?.Id == pair.Key,
                "This expression cannot be translated to SQL"
            )
        ),
        .. UserComparisons.Select(pair =>
            Refuses(
                QuickEr,
                pair.Key,
                $"何で比べるかを利用者のコードが決める Contains は、名指しして断る（{Docs}「Null compensation」）",
                cell =>
                    cell.Filters && (cell.Rule?.Id == pair.Key || cell.Source?.Rule == pair.Key),
                pair.Value
            )
        ),
        Refuses(
            Sqlite,
            "ulong-ordering",
            $"SQLite は ulong を同じビットの long で持つので、大小の比較を断る（{Docs}「Letter case, whitespace, and date parts」）",
            cell =>
                cell.Filters
                && IsUlong(cell)
                && cell.Site!.Operation
                    is ExpressionType.LessThan
                        or ExpressionType.GreaterThanOrEqual
                && !RefusesRule(cell)
                && !WidensToFloat(cell)
                && !ConditionRewriteKnownFailures.DropsConversion(cell),
            "An ordering comparison of a ulong column cannot be translated to SQL"
        ),
        Refuses(
            Sqlite,
            "ulong-to-floating",
            $"SQLite は ulong を同じビットの long で持つので、float・double との比較を断る（{Docs}「Letter case, whitespace, and date parts」）",
            cell =>
                cell.Filters
                && IsUlong(cell)
                && cell.Rule!.Id
                    is "column-to-float"
                        or "column-to-double"
                        or "column-to-double-from-float",
            "A ulong column converted to float or double cannot be translated to SQL"
        ),
        Refuses(
            Sqlite,
            "integer-to-float-to-double",
            $"SQLite は広げる前に列の値を float へ丸められないので断る（{Docs}「Letter case, whitespace, and date parts」の SQLite の単精度の割り切り）",
            cell =>
                cell.Filters
                && cell.Rule?.Id == "column-to-float-to-double"
                && cell.Site!.Column.IsInteger,
            "The cast from Single to Double after a cast from an integer type to Single"
        ),
        ConditionRewriteDeclarations.Wrong(
            "integer-to-float",
            null,
            $"SQLite には単精度の型が無いので、整数の列を float と比べる式は列を丸めない（{Docs}「Letter case, whitespace, and date parts」の SQLite の単精度の割り切り）",
            [RuntimeTarget.AdoSqlite],
            cell =>
                cell.Filters
                && cell.Rule?.Id is "column-to-float" or "column-to-float-value"
                && cell.Site!.Column.Underlying == typeof(int),
            ConditionRewriteKnownFailures.ComparesUnconverted
        ),
        ConditionRewriteDeclarations.Wrong(
            "like-folds-ascii",
            null,
            $"SQLite の LIKE は ASCII の英字の大文字と小文字を同じとみなす（{Docs}「Letter case, whitespace, and date parts」）",
            [RuntimeTarget.AdoSqlite],
            cell => cell.Filters && cell.Source?.Id == "source-string-method-pattern",
            (_, condition, row) =>
                condition(new RewriteEntity { Id = row.Id, Name = row.Name?.ToLowerInvariant() })
        ),
    ];

    private static bool IsUlong(RewriteCell cell) => cell.Site?.Column.Underlying == typeof(ulong);

    private static bool WidensToFloat(RewriteCell cell) =>
        cell.Rule!.Id
            is "column-to-float"
                or "column-to-double"
                or "column-to-double-from-float"
                or "column-to-float-to-double";

    /// <summary>QuickER 版が <see cref="NotSupportedException"/> で断る組の宣言</summary>
    private static RewriteDeclaration Refuses(
        IReadOnlyList<RuntimeTarget> targets,
        string id,
        string reason,
        Func<RewriteCell, bool> applies,
        string detail
    ) => new(id, null, reason, targets, applies, nameof(NotSupportedException), _ => detail);
}
