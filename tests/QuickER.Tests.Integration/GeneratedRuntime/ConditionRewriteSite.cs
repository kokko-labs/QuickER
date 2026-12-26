using System.Linq.Expressions;
using System.Reflection;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>言い換える前の条件 1 つ（列 演算子 値）と、規則が書き換えに使う式の部品</summary>
/// <param name="column">列</param>
/// <param name="operation">演算子</param>
/// <param name="value">比べる値（列のプロパティの、NULL 許容を外した型）</param>
internal sealed class RewriteSite(RewriteColumn column, ExpressionType operation, object value)
{
    /// <summary>大小と等値の演算子</summary>
    public static IReadOnlyList<ExpressionType> AllOperations { get; } =
    [
        ExpressionType.Equal,
        ExpressionType.NotEqual,
        ExpressionType.LessThan,
        ExpressionType.GreaterThanOrEqual,
    ];

    /// <summary>列</summary>
    public RewriteColumn Column { get; } = column;

    /// <summary>演算子</summary>
    public ExpressionType Operation { get; } = operation;

    /// <summary>比べる値</summary>
    public object Value { get; } = value;

    /// <summary>行の引数</summary>
    public ParameterExpression Row { get; } = Expression.Parameter(typeof(RewriteEntity), "x");

    /// <summary>列の読み取り</summary>
    public Expression Member => Expression.Property(Row, Column.Property);

    /// <summary>C# が比べる型（short などは int へ広げる。列が NULL を持てれば NULL 許容）</summary>
    public Type ComparedType => Lift(Column.IsPromoted ? typeof(int) : Column.Underlying);

    /// <summary>C# が比べる型へ広げた列</summary>
    public Expression Left => As(Member, ComparedType);

    /// <summary>C# が比べる型へ広げた、クロージャの変数の値</summary>
    public Expression Right => As(Captured(Value, Column.Type), ComparedType);

    /// <summary>言い換える前の条件（列 演算子 変数）</summary>
    public Expression Plain => Compare(Left, Right);

    /// <summary>列が NULL でない条件</summary>
    public Expression NotNull =>
        Expression.NotEqual(Member, Expression.Constant(null, Column.Type));

    /// <summary>等値の演算子か</summary>
    public bool IsEquality => Operation is ExpressionType.Equal or ExpressionType.NotEqual;

    /// <summary>この条件の演算子で比べる</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    public Expression Compare(Expression left, Expression right) =>
        Expression.MakeBinary(Operation, left, right);

    /// <summary>等しいかを答える式を、この条件の向き（<c>!=</c> なら否定）にする</summary>
    /// <param name="equal">等しいかを答える式</param>
    public Expression Signed(Expression equal) =>
        Operation == ExpressionType.NotEqual ? Expression.Not(equal) : equal;

    /// <summary>列が NULL を持てるなら NULL 許容にした型</summary>
    /// <param name="type">NULL 許容でない型</param>
    public Type Lift(Type type) =>
        Column.IsNullable && type.IsValueType ? typeof(Nullable<>).MakeGenericType(type) : type;

    /// <summary>型が違うときだけ変換を付ける</summary>
    /// <param name="expression">式</param>
    /// <param name="type">型</param>
    public static Expression As(Expression expression, Type type) =>
        expression.Type == type ? expression : Expression.Convert(expression, type);

    /// <summary>値を捕まえた箱のフィールドの読み取り</summary>
    /// <param name="value">値</param>
    /// <param name="type">変数の型</param>
    public static Expression Captured(object? value, Type type) =>
        Expression.Field(Box(value, type), nameof(RewriteBox<int>.Value));

    /// <summary>値を捕まえた箱</summary>
    /// <param name="value">値</param>
    /// <param name="type">変数の型</param>
    public static ConstantExpression Box(object? value, Type type)
    {
        var boxType = typeof(RewriteBox<>).MakeGenericType(type);
        var box = Activator.CreateInstance(boxType)!;
        boxType.GetField(nameof(RewriteBox<int>.Value))!.SetValue(box, value);

        return Expression.Constant(box);
    }

    /// <summary>値を別の数の型へ変える（C# の変換と同じ）</summary>
    /// <param name="value">値</param>
    /// <param name="type">NULL 許容でない型</param>
    public static object ChangeType(object value, Type type) =>
        Expression
            .Lambda<Func<object>>(
                Expression.Convert(
                    Expression.Convert(Expression.Constant(value), type),
                    typeof(object)
                )
            )
            .Compile(preferInterpretation: true)();

    /// <summary>比べる値と違う、列の型の値（一覧の 2 つめの要素。シードのどれかの行の値で、NULL でない）</summary>
    public object Other =>
        Column
            .Seeds.OfType<object>()
            .First(seed => !RewriteSets.ContentEquals(seed, Value) && !IsDuplicate(seed));

    private bool IsDuplicate(object seed) => seed is string { Length: 0 } or byte[] { Length: 0 };

    /// <summary>要素の型の配列</summary>
    /// <param name="element">要素の型</param>
    /// <param name="items">要素</param>
    public static Array ArrayOf(Type element, params object?[] items)
    {
        var array = Array.CreateInstance(element, items.Length);

        for (var index = 0; index < items.Length; index++)
        {
            array.SetValue(items[index], index);
        }

        return array;
    }

    /// <summary>公開のジェネリックのメソッドを 1 つ引く</summary>
    /// <param name="owner">型</param>
    /// <param name="name">名前</param>
    /// <param name="parameters">引数の数</param>
    /// <param name="types">型の引数</param>
    public static MethodInfo Generic(
        Type owner,
        string name,
        int parameters,
        params Type[] types
    ) =>
        owner
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method =>
                method.Name == name
                && method.IsGenericMethodDefinition
                && method.GetGenericArguments().Length == types.Length
                && method.GetParameters().Length == parameters
                && (
                    name != nameof(Enumerable.All) && name != nameof(Enumerable.Any)
                    || method.GetParameters().Length == 2
                )
            )
            .MakeGenericMethod(types);
}
