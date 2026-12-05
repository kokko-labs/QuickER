using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EF Core 版が値オブジェクトの演算子を書いた SQL の答えの写し（値の束縛の生成の表と述語の表の既知の失敗の規則が共有する）
/// </summary>
/// <remarks>
/// <para>
/// EF Core は値オブジェクトの列を値の変換で中の値の列へ写し、演算子のメソッドを呼ばずに SQL の演算子で比べる。生成の値オブジェクトの順序の
/// 演算子（基底の型が持つ）は C# では null を最小とみなすが、EF Core は NULL の項を持つ比較を偽とし、その否定を真とする
/// （<see cref="AsSqlComparison"/>）。利用者が値オブジェクトの型に手書きした演算子（<see cref="UsesHandWrittenOperator"/>）は、EF Core が
/// メソッドの意味を見ずに SQL の演算子にする。
/// </para>
/// </remarks>
internal static class EfCoreValueObjectOperators
{
    /// <summary>述語が生成の値オブジェクトの順序の演算子を持つか</summary>
    /// <param name="predicate">述語</param>
    public static bool HasGeneratedOrdering(LambdaExpression predicate) =>
        Nodes(predicate.Body)
            .OfType<BinaryExpression>()
            .Any(node => IsOrdering(node.NodeType) && IsGeneratedOperator(node.Method));

    /// <summary>述語が値オブジェクトの型に手書きした演算子を持つか</summary>
    /// <param name="predicate">述語</param>
    public static bool UsesHandWrittenOperator(LambdaExpression predicate) =>
        Nodes(predicate.Body)
            .Select(node =>
                node switch
                {
                    BinaryExpression binary => binary.Method,
                    UnaryExpression unary => unary.Method,
                    _ => null,
                }
            )
            .Any(IsHandWrittenOperator);

    /// <summary>
    /// 生成の値オブジェクトの順序の演算子を、どちらかの項が null なら偽の比較として読んだ述語（EF Core が NULL の項を持つ比較を偽とし、否定を真
    /// とする 2 値の読み方）
    /// </summary>
    /// <param name="predicate">述語</param>
    public static LambdaExpression AsSqlComparison(LambdaExpression predicate) =>
        Expression.Lambda(new NullFalseOrdering().Visit(predicate.Body), predicate.Parameters);

    /// <summary>生成の値オブジェクトの順序の演算子を「両方の項が null でなく、かつ元の比較」へ置き換える</summary>
    private sealed class NullFalseOrdering : ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node) =>
            IsOrdering(node.NodeType) && IsGeneratedOperator(node.Method)
                ? Expression.AndAlso(
                    Expression.AndAlso(IsNotNull(node.Left), IsNotNull(node.Right)),
                    node
                )
                : base.VisitBinary(node);
    }

    /// <summary>
    /// 項が null でないか（参照型は参照で比べて演算子のメソッドを通さず、Nullable は HasValue と同じ比べ、null を持てない値型の項は常に真）
    /// </summary>
    private static Expression IsNotNull(Expression operand) =>
        !operand.Type.IsValueType
            ? Expression.ReferenceNotEqual(operand, Expression.Constant(null, operand.Type))
        : Nullable.GetUnderlyingType(operand.Type) is not null
            ? Expression.NotEqual(operand, Expression.Constant(null, operand.Type))
        : Expression.Constant(true);

    /// <summary>順序の比べ方か</summary>
    private static bool IsOrdering(ExpressionType nodeType) =>
        nodeType
            is ExpressionType.LessThan
                or ExpressionType.LessThanOrEqual
                or ExpressionType.GreaterThan
                or ExpressionType.GreaterThanOrEqual;

    /// <summary>生成の値オブジェクトの演算子か（基底の型が持ち、引数が値オブジェクト）</summary>
    private static bool IsGeneratedOperator(MethodInfo? method) =>
        method is not null && IsValueObjectOperator(method) && method.DeclaringType!.IsGenericType;

    /// <summary>値オブジェクトの型に手書きした演算子か（具体の値オブジェクトの型が持つ）</summary>
    private static bool IsHandWrittenOperator(MethodInfo? method) =>
        method is not null && IsValueObjectOperator(method) && !method.DeclaringType!.IsGenericType;

    /// <summary>値オブジェクトを引数に取る演算子のメソッドか</summary>
    private static bool IsValueObjectOperator(MethodInfo method) =>
        method.IsSpecialName
        && method.Name.StartsWith("op_", StringComparison.Ordinal)
        && method
            .GetParameters()
            .Any(parameter =>
                typeof(Vo.IValueObjectCore).IsAssignableFrom(parameter.ParameterType)
            );

    /// <summary>式の木の全部の節（深さ優先）</summary>
    private static IEnumerable<Expression> Nodes(Expression root)
    {
        var collector = new NodeCollector();
        collector.Visit(root);

        return collector.Found;
    }

    private sealed class NodeCollector : ExpressionVisitor
    {
        public List<Expression> Found { get; } = [];

        public override Expression? Visit(Expression? node)
        {
            if (node is not null)
            {
                Found.Add(node);
            }

            return base.Visit(node);
        }
    }
}
