using System;
using System.Linq;

namespace QuickER.Tests.Integration.GeneratedRuntime.TranslatorParityUserExtensions;

/// <summary>
/// 大文字小文字を無視して比べる、利用者の拡張メソッドの Contains（述語の表の行 <c>user-extension-contains-static</c> の入力）
/// </summary>
/// <remarks>
/// 述語の表の名前空間と別の名前空間に置き、述語の表のほかの行の配列の Contains が <see cref="Enumerable.Contains{TSource}(System.Collections.Generic.IEnumerable{TSource}, TSource)"/> へ解決されたままにする。
/// </remarks>
internal static class IgnoreCaseStringArrayExtensions
{
    /// <summary>並びに大文字小文字を無視して等しい値があるか（値が null なら null の要素があるか）</summary>
    /// <param name="source">値の並び</param>
    /// <param name="value">探す値</param>
    public static bool Contains(this string[] source, string? value) =>
        source.Any(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
}
