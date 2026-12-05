namespace QuickER.Tests.GeneratedTranslatorParityEfCoreVoFixture;

// 値オブジェクトに利用者が演算子を手書きする形（partial クラス）を、利用者がそうするのと同じ形で足す。

/// <summary>
/// bool の値オブジェクトに手書きした <c>operator !</c>（述語の表の行 <c>vo-is-active-user-not-operator</c>＝4XT7 の入力）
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
/// 文字列の値オブジェクトに手書きした順序の演算子（述語の表の行 <c>vo-name-user-less-operator</c> の入力）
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

/// <summary>
/// 大文字小文字を無視して比べる、利用者が手書きした等値の演算子と文字列との Equals（述語の表の行 <c>vo-xy-user-equality-*</c>・<c>vo-xy-user-equals-string-*</c> の入力）
/// </summary>
/// <remarks>
/// 生成の基底の等値（序数）と違う比べ方を利用者が書く形。SQL で走らせられない利用者のコードに答えを委ねる式で、
/// 翻訳器が序数の比較として訳すと C# と違う行を返す。
/// Equals と GetHashCode は基底の値の等値のまま（演算子だけを書き換える）。
/// </remarks>
public sealed partial class XYValue
{
    /// <summary>大文字小文字を無視した等値（両方が null なら等しい）</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    public static bool operator ==(XYValue? left, XYValue? right) =>
        left is null
            ? right is null
            : right is not null
                && string.Equals(
                    left.Value,
                    right.Value,
                    System.StringComparison.OrdinalIgnoreCase
                );

    /// <summary>大文字小文字を無視した不等（等値の否定）</summary>
    /// <param name="left">左</param>
    /// <param name="right">右</param>
    public static bool operator !=(XYValue? left, XYValue? right) => !(left == right);

    /// <summary>文字列と大文字小文字を無視して等しいか（文字列が null なら等しくない）</summary>
    /// <param name="text">比べる文字列</param>
    public bool Equals(string? text) =>
        text is not null && string.Equals(Value, text, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>基底の値の等値</summary>
    /// <param name="obj">比べる値</param>
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <summary>基底の値のハッシュ</summary>
    public override int GetHashCode() => base.GetHashCode();

    /// <summary>値の後ろに ! を足した文字列（null は ! だけ。述語の表の行 <c>vo-xy-user-conversion-to-string-*</c> の入力）</summary>
    /// <param name="value">値オブジェクト</param>
    public static explicit operator string(XYValue? value) => (value?.Value ?? string.Empty) + "!";
}

/// <summary>
/// 大文字小文字を無視して比べる、利用者が手書きした型つきの Equals（述語の表の行 <c>vo-group-user-equals-*</c> の入力）
/// </summary>
/// <remarks>
/// 基底の <c>Equals(object)</c>・<c>==</c>・既定の等値比較子はどれも型つきの Equals を通るので、
/// この 1 つの書き換えで値オブジェクトの等値・Contains の答えが大文字小文字を無視する比べ方になる。
/// </remarks>
public sealed partial class GroupValue
{
    /// <summary>大文字小文字を無視した等値（相手が null なら等しくない）</summary>
    /// <param name="other">比べる値オブジェクト</param>
    public override bool Equals(GroupValue? other) =>
        other is not null
        && string.Equals(Value, other.Value, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>大文字小文字を無視したハッシュ（型つきの Equals と組）</summary>
    public override int GetHashCode() => System.StringComparer.OrdinalIgnoreCase.GetHashCode(Value);
}

/// <summary>
/// 基底へ委ねるだけの Equals の書き換え（述語の表の行 <c>vo-ansi-base-only-equals-*</c> の入力・GroupValue の対照）
/// </summary>
/// <remarks>
/// 書き換えは比べ方を変えないので、答えは書き換えの無い値オブジェクトと同じになる。
/// </remarks>
public sealed partial class AnsiValue
{
    /// <summary>基底の値の等値</summary>
    /// <param name="obj">比べる値</param>
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <summary>基底の値のハッシュ</summary>
    public override int GetHashCode() => base.GetHashCode();
}

/// <summary>
/// 利用者が手書きした bool への明示の変換（述語の表の行 <c>vo-name-user-bool-*</c> の入力）
/// </summary>
/// <remarks>
/// 値が <c>Alice</c> のときだけ真。SQL で走らせられない利用者のコードに答えを委ねる式。
/// </remarks>
public sealed partial class NameValue
{
    /// <summary>値が Alice か</summary>
    /// <param name="value">値オブジェクト</param>
    public static explicit operator bool(NameValue value) => value.Value == "Alice";
}

/// <summary>
/// 内包型の値と比べる、利用者が手書きした順序の演算子（述語の表の行 <c>vo-ratio-user-ordered-raw-*</c> の入力）
/// </summary>
/// <remarks>
/// 生成の基底の順序の演算子（値オブジェクトどうし・null を最小）と別の多重定義。左が null なら偽。
/// 値オブジェクトどうしの比較の多重定義の解決は変わらない（値オブジェクトから内包型への変換は無い）。
/// </remarks>
public abstract partial class ValueObjectOrderedBase<TSelf, TValue>
{
    /// <summary>内包型の値より小さいか（左が null なら偽）</summary>
    /// <param name="left">左</param>
    /// <param name="right">内包型の値</param>
    public static bool operator <(ValueObjectOrderedBase<TSelf, TValue>? left, TValue right) =>
        left is not null && left.Value.CompareTo(right) < 0;

    /// <summary>内包型の値より大きいか（左が null なら偽）</summary>
    /// <param name="left">左</param>
    /// <param name="right">内包型の値</param>
    public static bool operator >(ValueObjectOrderedBase<TSelf, TValue>? left, TValue right) =>
        left is not null && left.Value.CompareTo(right) > 0;
}
