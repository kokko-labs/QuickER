namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>条件の構文木から、最も外側の AND の項・OR 群の選択肢・使うパラメータを取り出す部品</summary>
/// <remarks>
/// <para>
/// 省略できるパラメータの置ける場所の判定（<see cref="QueryConditionParser"/>）と、省略の項の振り分け
/// （<see cref="QueryConditionCSharpEmitter"/>）が同じ数え方を通す。数え方を写すと、検証が通した形を生成が別の項として振り分ける。
/// </para>
/// <para>
/// AND の入れ子は外側の AND に、OR の入れ子は外側の OR に平らに数える（括弧で包んでも同じ）。NOT の下は平らにしない。
/// </para>
/// </remarks>
internal static class QueryConditionTerms
{
    /// <summary>AND の入れ子を平らにして項を左から並べる</summary>
    public static IEnumerable<ConditionNode> FlattenAnd(ConditionNode node) =>
        Flatten(node, LogicalOperator.And);

    /// <summary>OR の入れ子を平らにして選択肢を左から並べる（OR でない節はその節 1 つ）</summary>
    public static IEnumerable<ConditionNode> FlattenOr(ConditionNode node) =>
        Flatten(node, LogicalOperator.Or);

    /// <summary>節の中のパラメータの参照を、原文の左から並べる（同じパラメータの参照も全部）</summary>
    public static IEnumerable<ParameterOperand> ParameterOperands(ConditionNode node)
    {
        switch (node)
        {
            case LogicalNode logical:
                foreach (
                    var operand in ParameterOperands(logical.Left)
                        .Concat(ParameterOperands(logical.Right))
                )
                {
                    yield return operand;
                }

                break;

            case NotNode not:
                foreach (var operand in ParameterOperands(not.Operand))
                {
                    yield return operand;
                }

                break;

            case ComparisonNode { Operand: ParameterOperand comparisonParameter }:
                yield return comparisonParameter;
                break;

            case StringMatchNode { Operand: ParameterOperand matchParameter }:
                yield return matchParameter;
                break;

            case InNode inNode:
                yield return inNode.Parameter;
                break;
        }
    }

    /// <summary>節の中で原文の最も左にある列の参照（選択肢を名指しするのに使う）</summary>
    public static ColumnReference FirstColumn(ConditionNode node) =>
        node switch
        {
            LogicalNode logical => FirstColumn(logical.Left),
            NotNode not => FirstColumn(not.Operand),
            ComparisonNode comparison => comparison.Column,
            NullCheckNode nullCheck => nullCheck.Column,
            StringMatchNode match => match.Column,
            InNode inNode => inNode.Column,
            _ => throw new InvalidOperationException(
                $"Unknown condition node: {node.GetType().Name}"
            ),
        };

    /// <summary>指定の演算子の入れ子を平らにして左から並べる</summary>
    private static IEnumerable<ConditionNode> Flatten(ConditionNode node, LogicalOperator op)
    {
        if (node is LogicalNode logical && logical.Operator == op)
        {
            foreach (var child in Flatten(logical.Left, op).Concat(Flatten(logical.Right, op)))
            {
                yield return child;
            }

            yield break;
        }

        yield return node;
    }
}
