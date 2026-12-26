using System.Collections;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の値を捕まえる箱（コンパイラがクロージャの変数を読む形＝定数のインスタンスのフィールドの読み取りを作る）</summary>
/// <typeparam name="T">値の型</typeparam>
public sealed class RewriteBox<T>
{
    /// <summary>捕まえた値</summary>
    public T Value = default!;

    /// <summary>値を返すプロパティ</summary>
    public T Property => Value;

    /// <summary>値を返すメソッド</summary>
    public T Method() => Value;
}

/// <summary>最後の要素とだけ比べる、利用者の一覧の型（列挙する要素と <see cref="Contains"/> の答えが違う）</summary>
/// <remarks>
/// 先頭の要素を持つ行は、C# では当たらない。<see cref="Contains"/> を呼ばずに要素の <c>IN</c> へ訳すと、その行まで返る。
/// </remarks>
/// <param name="items">要素</param>
/// <typeparam name="T">要素の型</typeparam>
public sealed class RewriteLastOnlyList<T>(params T[] items) : IEnumerable<T>
{
    /// <summary>最後の要素と等しいか</summary>
    /// <param name="value">値</param>
    public bool Contains(T value) => RewriteSets.ContentEquals(items[^1], value);

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator() => items.AsEnumerable().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>書式にした長さだけを比べる、利用者の比較器</summary>
/// <typeparam name="T">比べる型</typeparam>
public sealed class RewriteLengthComparer<T> : IEqualityComparer<T>
{
    /// <inheritdoc />
    public bool Equals(T? x, T? y) => Length(x) == Length(y);

    /// <inheritdoc />
    public int GetHashCode(T value) => Length(value);

    private static int Length(T? value) =>
        value switch
        {
            null => -1,
            byte[] bytes => bytes.Length,
            _ => string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0}",
                value
            ).Length,
        };
}

/// <summary>言い換えの規則が条件の中に書く、利用者のメソッドと一覧の作り方</summary>
public static class RewriteSets
{
    /// <summary>最後の要素とだけ比べる、利用者の静的な <c>Contains</c></summary>
    /// <param name="items">要素</param>
    /// <param name="value">値</param>
    /// <typeparam name="T">要素の型</typeparam>
    public static bool Contains<T>(IEnumerable<T> items, T value) =>
        ContentEquals(items.Last(), value);

    /// <summary>コレクション式で作った、要素 1 つの読み取り専用の一覧（コンパイラが作る型になる）</summary>
    /// <param name="item">要素</param>
    /// <typeparam name="T">要素の型</typeparam>
    public static IReadOnlyList<T> Single<T>(T item) => [item];

    /// <summary>コレクション式で作った、要素 2 つの読み取り専用の一覧（コンパイラが作る型になる）</summary>
    /// <param name="first">1 つめの要素</param>
    /// <param name="second">2 つめの要素</param>
    /// <typeparam name="T">要素の型</typeparam>
    public static IReadOnlyList<T> Pair<T>(T first, T second) => [first, second];

    /// <summary>コレクション式で作った <see cref="IEnumerable{T}"/></summary>
    /// <param name="first">1 つめの要素</param>
    /// <param name="second">2 つめの要素</param>
    /// <typeparam name="T">要素の型</typeparam>
    public static IEnumerable<T> Sequence<T>(T first, T second) => [first, second];

    /// <summary>値の中身が等しいか（バイナリは中身で比べる）</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    /// <typeparam name="T">型</typeparam>
    public static bool ContentEquals<T>(T left, T right) =>
        left is byte[] leftBytes && right is byte[] rightBytes
            ? leftBytes.AsSpan().SequenceEqual(rightBytes)
            : Equals(left, right);
}
