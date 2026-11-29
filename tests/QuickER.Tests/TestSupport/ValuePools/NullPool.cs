using System.Collections.Generic;

namespace QuickER.Tests.TestSupport.ValuePools;

/// <summary>null の値のプール：値オブジェクトの型の null（null の値オブジェクトの変数）</summary>
/// <remarks>
/// 値オブジェクトの順序の演算子は null を最小とみなして比べ（<c>x.Ratio &gt; null</c> は NULL でない全行に当たる）、SQL の 3 値の論理と答えが
/// 割れる。値オブジェクトの型の null という定義なので、値の束縛の生成の表では列の側の形 value-object とだけ組む（値オブジェクトでない列と
/// null の比べは手書きの述語の表の行が持つ）。
/// </remarks>
public static class NullPool
{
    /// <summary>値オブジェクトの型の null</summary>
    public const string NullValueObject = "null-value-object";

    /// <summary>値オブジェクトの型の null の値</summary>
    public static PoolValue<object?> NullValueObjectValue { get; } =
        new(
            NullValueObject,
            null,
            "値オブジェクトの型の null（順序の演算子は null を最小とみなし、等値は IS NULL になる）"
        );

    /// <summary>プールの値の名前（宣言の順）</summary>
    public static IReadOnlyList<string> Names { get; } = [NullValueObject];
}
