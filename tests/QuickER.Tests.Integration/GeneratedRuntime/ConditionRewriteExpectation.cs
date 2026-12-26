using System.Globalization;
using System.Linq.Expressions;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>組の条件の式と、C# の答え</summary>
/// <remarks>
/// 期待は、保存先が持つ行（<see cref="ConditionRewriteTable.Stored"/>）へ C# で当てた答え。バイナリの列だけは、C# の <c>==</c> が参照の比較になるので、中身で比べる形へ直してから当てる。
/// </remarks>
internal sealed class RewriteCondition
{
    private readonly IReadOnlyList<RewriteEntity> _rows;
    private readonly Func<RewriteEntity, bool> _expected;
    private readonly bool _interprets;

    private readonly int? _projectedDigits;

    private RewriteCondition(
        IReadOnlyList<RewriteEntity> rows,
        Expression<Func<RewriteEntity, bool>> predicate,
        Expression<Func<RewriteEntity, bool>> original,
        Expression<Func<RewriteEntity, bool>> expected,
        bool skipsNull,
        bool interprets,
        RewriteColumn? column,
        Expression<Func<RewriteEntity, object?>>? key,
        LambdaExpression? projected,
        int? projectedDigits = null
    )
    {
        _rows = rows;
        Predicate = predicate;
        Original = original;
        _interprets = interprets;
        _expected = Compile(expected);
        SkipsNull = skipsNull;
        Column = column;
        Key = key;
        Projected = projected;
        _projectedDigits = projectedDigits;
    }

    /// <summary>実装先へ渡す条件</summary>
    public Expression<Func<RewriteEntity, bool>> Predicate { get; }

    /// <summary>書き換える前の条件（C# で当てられる形）</summary>
    public Expression<Func<RewriteEntity, bool>> Original { get; }

    /// <summary>列が NULL の行を、比べる対象から外すか（C# がその行で例外になる）</summary>
    public bool SkipsNull { get; }

    /// <summary>列（C# のソースの行なら null）</summary>
    public RewriteColumn? Column { get; }

    /// <summary>並びのキー（持たなければ null）</summary>
    public Expression<Func<RewriteEntity, object?>>? Key { get; }

    /// <summary>射影で読む値（持たなければ null）</summary>
    public LambdaExpression? Projected { get; }

    /// <summary>行が比べる対象か</summary>
    /// <param name="row">行</param>
    public bool Compares(RewriteEntity row) =>
        !SkipsNull || Column!.Property.GetValue(row) is not null;

    /// <summary>行に当たるべきか</summary>
    /// <param name="row">行</param>
    public bool Expects(RewriteEntity row) => _expected(row);

    /// <summary>条件を C# で当てられる形にする</summary>
    /// <param name="condition">条件</param>
    /// <remarks>C# のソースの配列の <c>Contains</c> は <c>ReadOnlySpan</c> を受け、式の木の解釈実行では動かないので、ソースの行だけは IL へコンパイルする。</remarks>
    public Func<RewriteEntity, bool> Compile(Expression<Func<RewriteEntity, bool>> condition) =>
        condition.Compile(preferInterpretation: _interprets);

    /// <summary>判定で行を選ぶか並べた答え（失敗の文に出す形）</summary>
    /// <param name="use">使う場所</param>
    /// <param name="holds">行に当たるかの判定</param>
    /// <remarks>並びの答えは、判定で安定に並べた行の、C# の答え（1 か 0）の列。</remarks>
    public string Answer(RewriteUse use, Func<RewriteEntity, bool> holds)
    {
        var compared = _rows.Where(Compares);

        return use switch
        {
            RewriteUse.Where or RewriteUse.Project or RewriteUse.WhereOneParameter => Ids(
                compared.Where(holds)
            ),
            RewriteUse.Delete => Ids(compared.Where(row => !holds(row))),
            RewriteUse.OrderByCondition => Flags(compared.OrderBy(holds).ThenBy(row => row.Id)),
            RewriteUse.OrderByConditionTop => Flags(
                compared.OrderByDescending(holds).ThenBy(row => row.Id).Take(1)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(use), use, null),
        };
    }

    /// <summary>行の順の、C# の答え（1 か 0）の列</summary>
    /// <param name="rows">行</param>
    public string Flags(IEnumerable<RewriteEntity> rows) =>
        string.Concat(rows.Select(row => Expects(row) ? '1' : '0'));

    /// <summary>行の順の、並びのキーの値の列（列が NULL の行は <c>null</c>）</summary>
    /// <param name="rows">行</param>
    public string Keys(IEnumerable<RewriteEntity> rows)
    {
        var key = Key!.Compile(preferInterpretation: true);

        return string.Join(
            ",",
            rows.Select(row =>
                Column!.Property.GetValue(row) is null
                    ? "null"
                    : Convert.ToString(key(row), CultureInfo.InvariantCulture)
            )
        );
    }

    /// <summary>射影で読む値を C# で計算した、行ごとの答え</summary>
    public string ProjectedValues() => ProjectedValues((row, value) => value(row));

    /// <summary>射影で読む値を、行の読み方を替えて計算した、行ごとの答え</summary>
    /// <param name="read">行と、C# の計算から値を決める関数</param>
    public string ProjectedValues(Func<RewriteEntity, Func<RewriteEntity, object?>, object?> read)
    {
        var value = Expression
            .Lambda<Func<RewriteEntity, object?>>(
                Expression.Convert(Projected!.Body, typeof(object)),
                Projected.Parameters
            )
            .Compile(preferInterpretation: true);

        return Values(_rows.Where(Compares).Select(row => (row.Id, read(row, value))));
    }

    /// <summary>行ごとの値の答え（失敗の文に出す形。小数の末尾の 0 と、同じ時刻のオフセットは比べない）</summary>
    /// <param name="values">行の主キーと値</param>
    public string Values(IEnumerable<(int Id, object? Value)> values) =>
        string.Join(
            ",",
            values
                .OrderBy(pair => pair.Id)
                .Select(pair =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{pair.Id}={ConditionRewriteTable.DescribeValue(Rounded(pair.Value))}"
                    )
                )
        );

    private object? Rounded(object? value) =>
        _projectedDigits is { } digits && value is decimal number
            ? decimal.Round(number, digits)
            : value;

    /// <summary>列の値を別の順で並べたときの、並びのキーの値の列（NULL の行は先頭）</summary>
    /// <param name="order">列の値（NULL でない）を並べる値</param>
    public string KeysBy(Func<object, object> order) =>
        Keys(
            _rows.OrderBy(row => Column!.Property.GetValue(row) is { } value ? order(value) : null)
        );

    /// <summary>行の主キーの並び</summary>
    /// <param name="rows">行</param>
    public static string Ids(IEnumerable<RewriteEntity> rows) =>
        string.Join(",", rows.Select(row => row.Id).Order());

    /// <summary>組の条件を組む</summary>
    /// <param name="cell">組</param>
    public static RewriteCondition Of(RewriteCell cell)
    {
        var rows = ConditionRewriteTable.Stored(cell.Target);

        if (cell.Source is { } source)
        {
            var condition = source.Condition();

            return new(
                rows,
                condition,
                source.Expected?.Invoke() ?? condition,
                source.Expected?.Invoke() ?? condition,
                skipsNull: false,
                interprets: false,
                null,
                null,
                null
            );
        }

        var (rule, site) = (cell.Rule!, cell.Site!);
        var predicate = Lambda(site, rule.Rewrite(site));
        var original = Lambda(site, rule.Original(site));
        var comparable =
            (Expression<Func<RewriteEntity, bool>>)new BinaryContents().Visit(original)!;

        return new(
            rows,
            predicate,
            comparable,
            rule.ComparesOrdinally
            || rule.OnlyEfCore
            || (site.Column.IsBinary && !rule.ComparesContentInCSharp)
                ? comparable
                : predicate,
            rule.ThrowsOnNull && site.Column.IsNullable,
            interprets: true,
            site.Column,
            rule.Key is null
                ? null
                : Expression.Lambda<Func<RewriteEntity, object?>>(
                    Expression.Convert(rule.Key(site), typeof(object)),
                    site.Row
                ),
            rule.Projected is null ? null : Expression.Lambda(rule.Projected(site), site.Row),
            rule.ProjectedDigits
        );
    }

    private static Expression<Func<RewriteEntity, bool>> Lambda(
        RewriteSite site,
        Expression body
    ) => Expression.Lambda<Func<RewriteEntity, bool>>(body, site.Row);

    /// <summary>バイナリどうしの <c>==</c>・<c>!=</c> を、中身の比較へ直す</summary>
    private sealed class BinaryContents : ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (
                node.Left.Type != typeof(byte[])
                || node.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual)
            )
            {
                return base.VisitBinary(node);
            }

            var equal = Expression.Call(
                typeof(RewriteSets),
                nameof(RewriteSets.ContentEquals),
                [typeof(byte[])],
                node.Left,
                node.Right
            );

            return node.NodeType == ExpressionType.Equal ? equal : Expression.Not(equal);
        }
    }
}
