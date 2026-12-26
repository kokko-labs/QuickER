using System.Linq.Expressions;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>どの条件にも掛けられ、答えを変えない包み方</summary>
/// <remarks>
/// 包んだ条件は、同じ実装先で包む前の条件と同じ答え（同じ行か、同じ型の例外）になる。C# の答えと比べないので、C# と割れると宣言した条件にも掛けられる。
/// </remarks>
internal static class ConditionRewriteWraps
{
    private static readonly RewriteBox<int> One = new() { Value = 1 };

    /// <summary>包み方（名前と、条件の本体の書き換え）</summary>
    public static IReadOnlyList<(string Id, Func<Expression, Expression> Wrap)> All { get; } =
    [
        ("double-negation", body => Expression.Not(Expression.Not(body))),
        ("and-local", body => Expression.AndAlso(LocalTrue(), body)),
        ("or-local", body => Expression.OrElse(body, Expression.Not(LocalTrue()))),
    ];

    /// <summary>条件を、それぞれの包み方で包んだ条件</summary>
    /// <typeparam name="TLambda">条件の式の型</typeparam>
    /// <param name="predicate">条件</param>
    public static IEnumerable<(string Id, TLambda Predicate)> Of<TLambda>(TLambda predicate)
        where TLambda : LambdaExpression =>
        All.Select(wrap =>
            (
                wrap.Id,
                (TLambda)
                    Expression.Lambda(
                        predicate.Type,
                        wrap.Wrap(predicate.Body),
                        predicate.Parameters
                    )
            )
        );

    /// <summary>列を読まない真の条件（捕捉した変数と定数の比較）</summary>
    private static Expression LocalTrue() =>
        Expression.Equal(
            Expression.Field(Expression.Constant(One), nameof(RewriteBox<int>.Value)),
            Expression.Constant(1)
        );
}
