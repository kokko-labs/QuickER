namespace QuickER.CodeGen.CSharp;

/// <summary>名前空間を付けて書く標準ライブラリの型名（<c>System.Net.IPAddress</c>）の、生成コードと画面での書き方</summary>
/// <remarks>
/// <para>
/// 生成コードでは <c>global::</c> から書く。付けないと、先頭の <c>System</c> が、利用者の名前空間の途中の語
/// （<c>MyApp.System.Domain</c>）や同じ名前の結果型に当たってコンパイルできない。テンプレートと生成器が直に書く名前も同じ決まりで、
/// ここは型マッパーが返す型名だけを受け持つ。
/// </para>
/// <para>型マッパーの戻り値は変えない（画面の型の表記・生成の診断・ドキュメントの対応表が同じ文字列を使う）。</para>
/// </remarks>
internal static class GlobalTypeNames
{
    private const string Global = "global::";

    /// <summary>生成コードに書く型情報（名前空間の付いた型名だけを <c>global::</c> から書く）</summary>
    /// <param name="typeInfo">型マッパーが返した型情報</param>
    public static CSharpTypeInfo Qualify(CSharpTypeInfo typeInfo) =>
        typeInfo.TypeName.StartsWith("System.", StringComparison.Ordinal)
            ? typeInfo with
            {
                TypeName = Global + typeInfo.TypeName,
            }
            : typeInfo;

    /// <summary>画面・診断・API リファレンスに出す型名（<c>global::</c> を外す）</summary>
    /// <param name="typeName">生成コードに書く型名</param>
    public static string ForDisplay(string typeName) =>
        typeName.Replace(Global, "", StringComparison.Ordinal);
}
