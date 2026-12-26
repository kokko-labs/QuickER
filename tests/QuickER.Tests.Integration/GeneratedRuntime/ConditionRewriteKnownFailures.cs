using System.Linq.Expressions;
using System.Numerics;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>直す区切りのある既知の失敗の宣言</summary>
/// <remarks>
/// 違う答えは、欠陥の振る舞いを C# へ写した判定（<see cref="ConditionRewriteDeclarations.Wrong"/> の <c>predicts</c>）を同じシードへ当てて決める。
/// 違う行の中身まで照合するので、別の原因の違いは新しい失敗として赤になる。
/// </remarks>
internal static class ConditionRewriteKnownFailures
{
    private const string TranslationSlice = "区切り C（式の翻訳と Include）";

    private const string InMemorySlice = "区切り F（インメモリ）";

    private static readonly RuntimeTarget[] Sqlite = [RuntimeTarget.AdoSqlite];

    private static readonly RuntimeTarget[] InMemory = [RuntimeTarget.InMemory];

    /// <summary>C# がコンパイラの型で作る一覧の <c>Contains</c> を、QuickER 版が断る規則か（7TB1）</summary>
    /// <param name="cell">組</param>
    public static bool RefusesExpressionList(RewriteCell cell) =>
        (cell.Rule?.Id ?? cell.Source?.Rule)
            is "list-expression-pair"
                or "list-expression-single"
                or "list-expression-sequence";

    /// <summary>変換してから <c>.Value</c> で読む規則か（列の側の変換が SQL から落ちる）</summary>
    /// <param name="cell">組</param>
    public static bool DropsConversion(RewriteCell cell) =>
        cell.Rule?.Id
            is "column-to-decimal-value"
                or "column-to-float-value"
                or "column-to-double-value"
                or "column-to-float-to-double-value"
                or "column-to-nullable-decimal";

    /// <summary>宣言</summary>
    public static IReadOnlyList<RewriteDeclaration> All { get; } =
    [
        // char の列は文字列で保存され、C# が int へ広げた値と比べる条件だけが、数と文字列の比較になる
        ConditionRewriteDeclarations.Wrong(
            "7TA5",
            TranslationSlice,
            null,
            Sqlite,
            cell =>
                cell.Filters
                && !ConditionRewriteRefusals.RefusesRule(cell)
                && (
                    cell.Site?.Column.Underlying == typeof(char) && WidensValue(cell)
                    || cell.Source?.Id is "source-char-literal" or "source-char-greater"
                ),
            (cell, condition, row) => condition(ReadsCharAsText(row))
        ),
        new(
            "7TB1",
            TranslationSlice,
            null,
            [RuntimeTarget.AdoSqlite, RuntimeTarget.AdoSqlServer],
            cell => cell.Filters && RefusesExpressionList(cell),
            nameof(NotSupportedException),
            _ => "A Contains answered by <>z__ReadOnly"
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TB4",
            TranslationSlice,
            null,
            Sqlite,
            cell =>
                cell.Filters
                && DropsConversion(cell)
                && cell.Site!.Column.IsInteger
                // int の列の float への変換は、.Value が無くても列を丸めない（受け入れた割り切り integer-to-float）
                && !(
                    cell.Rule!.Id == "column-to-float-value"
                    && cell.Site.Column.Underlying == typeof(int)
                ),
            ComparesUnconverted
        ),
        // 並びのキーでは変換が落ち、long で保存した同じビットの順になる（SQLite は NULL を先頭に並べる）
        new(
            "番号なし（ulong の列を float・double へ変換した並びのキーが符号つきの順になる）",
            TranslationSlice,
            null,
            Sqlite,
            cell =>
                cell.Use == RewriteUse.OrderByKey
                && cell.Site!.Column.Underlying == typeof(ulong)
                && cell.Rule!.Id is ("column-to-float" or "column-to-double"),
            ConditionRewriteDeclarations.WrongAnswer,
            cell => $"答え [{RewriteCondition.Of(cell).KeysBy(SignedBits)}]"
        ),
        ConditionRewriteDeclarations.Wrong(
            "7IA4",
            InMemorySlice,
            null,
            InMemory,
            cell => cell.Filters && IsBinary(cell) && cell.Rule!.Id == "list-comparer",
            (cell, _, row) =>
                cell.Site!.IsEquality && Signed(cell, Holds(row, cell, cell.Site.Value))
        ),
        ConditionRewriteDeclarations.Wrong(
            "7IA5",
            InMemorySlice,
            null,
            InMemory,
            cell =>
                cell.Filters
                && (
                    IsBinary(cell)
                        && cell.Rule!.Id is "list-user-static-contains" or "list-user-type-contains"
                    || cell.Source?.Id == "source-user-static-contains"
                ),
            (cell, _, row) =>
                cell.Site is null
                    ? row.Bin is [1] or [2, 3]
                    : Signed(
                        cell,
                        Holds(row, cell, cell.Site.Other) || Holds(row, cell, cell.Site.Value)
                    )
        ),
        ConditionRewriteDeclarations.Wrong(
            "7IA6",
            InMemorySlice,
            null,
            InMemory,
            cell =>
                cell.Filters
                && IsBinary(cell)
                && cell.Rule!.Id
                    is "compare-equals-object"
                        or "compare-static-object-equals-variable"
                        or "compare-default-comparer"
                        or "list-objects",
            ComparesReferences
        ),
        // 条件を並びのキーにすると、Where では中身で比べる形まで参照で比べる
        ConditionRewriteDeclarations.Wrong(
            "番号なし（バイナリの条件を並びのキーにすると参照で比べる）",
            InMemorySlice,
            null,
            InMemory,
            cell => cell.Orders && IsBinary(cell),
            ComparesReferences
        ),
        // 期待は序数の比較の答え。インメモリがこの書き方を断る形へ変わったら、宣言を断る形の一覧（ConditionRewriteRefusals）へ移す
        ConditionRewriteDeclarations.Wrong(
            "7IA7",
            InMemorySlice,
            null,
            InMemory,
            cell => (cell.Filters || cell.Orders) && cell.Rule is { ComparesOrdinally: true },
            (_, condition, row) => condition(row)
        ),
        new(
            "7IA8",
            InMemorySlice,
            null,
            InMemory,
            cell =>
                (cell.Filters || cell.Orders)
                && cell.Source?.Id == "source-list-from-navigation-query",
            nameof(NotSupportedException),
            _ => "navigation"
        ),
        new(
            "7IA11",
            InMemorySlice,
            null,
            InMemory,
            cell => cell is { Use: RewriteUse.OrderByKey, Rule.Id: "column-value" },
            nameof(InvalidOperationException),
            _ => "Nullable object must have a value"
        ),
        // 並びのキーの 7IA11 と一緒に決める（ほかの実装先は NULL の行を外して答える）
        new(
            "番号なし（NULL を持てる列の .Value の条件が、NULL の行 1 つで例外になる）",
            InMemorySlice,
            null,
            InMemory,
            cell => cell.Filters && cell.Rule?.Id == "column-value",
            nameof(InvalidOperationException),
            _ => "Nullable object must have a value"
        ),
    ];

    /// <summary>整数の列の側の変換を落とし、保存した整数を、実数で送った値とそのまま比べた答え</summary>
    public static bool ComparesUnconverted(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        var site = cell.Site!;

        if (site.Column.Property.GetValue(row) is not { } stored)
        {
            // NULL を守る条件を持つ規則は偽、持たない規則は C# の答えのまま
            return condition(row);
        }

        // SQLite は ulong を同じビットの long で持つ
        var left = stored is ulong bits
            ? cell.Target == RuntimeTarget.EfCoreMySql
                ? new BigInteger(bits)
                : new BigInteger(unchecked((long)bits))
            : new BigInteger(Convert.ToInt64(stored));
        var right = new BigInteger(
            cell.Rule!.Id is "column-to-double-from-float"
            || cell.Rule.Id.StartsWith("column-to-float", StringComparison.Ordinal)
                ? Convert.ToSingle(site.Value)
                : Convert.ToDouble(site.Value)
        );

        return site.Operation switch
        {
            ExpressionType.Equal => left == right,
            ExpressionType.NotEqual => left != right,
            ExpressionType.LessThan => left < right,
            _ => left >= right,
        };
    }

    /// <summary>C# の条件をそのまま当てた答え（バイナリを参照で比べる）</summary>
    private static bool ComparesReferences(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    ) => condition(row);

    /// <summary>
    /// 文字列の列と数の比較：数は文字列の数字になるので、どの文字とも等しくなく、<c>'9'</c> より前の文字だけが小さい
    /// </summary>
    private static RewriteEntity ReadsCharAsText(RewriteEntity row) =>
        new()
        {
            Id = row.Id,
            Mark =
                row.Mark is not { } mark ? null
                : mark < '9' ? char.MinValue
                : char.MaxValue,
        };

    /// <summary>C# が char を int へ広げて比べる規則か（<c>Equals</c> と char の要素の一覧は char のまま比べる）</summary>
    private static bool WidensValue(RewriteCell cell) =>
        cell.Rule is { Family: not ConditionRewriteRules.List } rule
            ? rule.Id is not ("compare-equals-method" or "compare-equals-object")
            : cell.Rule!.Id
                is "list-empty"
                    or "list-wider-elements"
                    or "list-wider-nullable-elements";

    /// <summary>ulong の値を、SQLite が持つ同じビットの long で読んだ値</summary>
    /// <param name="value">ulong の値</param>
    public static object SignedBits(object value) => unchecked((long)(ulong)value);

    private static bool IsBinary(RewriteCell cell) => cell.Site is { Column.IsBinary: true };

    private static bool Holds(RewriteEntity row, RewriteCell cell, object value) =>
        RewriteSets.ContentEquals(cell.Site!.Column.Property.GetValue(row), value);

    private static bool Signed(RewriteCell cell, bool holds) =>
        cell.Site!.Operation == ExpressionType.NotEqual ? !holds : holds;
}
