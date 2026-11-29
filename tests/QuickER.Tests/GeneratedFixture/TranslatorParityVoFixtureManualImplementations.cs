namespace QuickER.Tests.GeneratedTranslatorParityVoFixture;

// 値オブジェクトに利用者が演算子を手書きする形（partial クラス）を、利用者がそうするのと同じ形で足す。

/// <summary>
/// bool の値オブジェクトに手書きした <c>operator !</c>（述語の表の行 <c>vo-is-active-user-not-operator</c>＝4XT7 の入力）。
/// </summary>
/// <remarks>
/// SQL で走らせられない利用者のコードの見本として、わざと否定でない意味（値そのもの）を持たせる。翻訳器が列の否定（<c>[col] = 0</c>）と読むと
/// C#（インメモリ）と違う行を返すので、QuickER 版の翻訳器が operator を名指しして断ることを照らせる。
/// 生成の値オブジェクト（<c>ValueObjectBooleanBase</c>）は <c>operator !</c> を持たないので、手書きしない限り <c>!x.IsActive</c> はコンパイルできない。
/// </remarks>
public sealed partial class IsActiveValue
{
    /// <summary>否定でない利用者の演算子（値そのものを返す）</summary>
    /// <param name="value">値オブジェクト</param>
    public static bool operator !(IsActiveValue value) => value.Value;
}

/// <summary>
/// 文字列の値オブジェクトに手書きした順序の演算子（述語の表の行 <c>vo-name-user-less-operator</c> の入力）。
/// </summary>
/// <remarks>
/// 生成の文字列の値オブジェクト（<c>ValueObjectStringBase</c>）は順序の演算子を持たない。利用者のコードの見本として、片側が null なら偽・
/// 序数で比べる意味を持たせる。生成の順（null が最小）で訳すと NULL の行が当たり、SQL の演算子は照合順序で比べるので、どちらでも C# と割れる。
/// </remarks>
public sealed partial class NameValue
{
    /// <summary>片側が null なら偽、ほかは序数で小さいか</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    public static bool operator <(NameValue? left, NameValue? right) =>
        left is not null && right is not null && string.CompareOrdinal(left.Value, right.Value) < 0;

    /// <summary>片側が null なら偽、ほかは序数で大きいか</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    public static bool operator >(NameValue? left, NameValue? right) =>
        left is not null && right is not null && string.CompareOrdinal(left.Value, right.Value) > 0;
}
