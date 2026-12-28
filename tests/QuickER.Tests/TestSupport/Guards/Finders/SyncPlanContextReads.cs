using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// 同期の計画の入力（<c>QuickER.Provider.SyncPlanContext</c>）の項目の読み取りの判定（規則 <c>sync-plan-context-readers</c> の見つける形）
/// </summary>
/// <remarks>
/// <para>
/// 拾うのは、計画の入力のインスタンスのプロパティに解決する名前の読み取り（<c>context.ImportWarnings</c>・<c>context?.ImportWarnings</c>・
/// パターン <c>{ ImportWarnings: … }</c>）で、何かはプロパティの名前。書き込み（初期化子の左辺）と <c>nameof</c> は拾わない
/// （判定は <see cref="ColumnNullableRawReads"/> と共有）。
/// </para>
/// <para>読みの限界：リフレクションでの読み取りは拾わない。</para>
/// </remarks>
internal static class SyncPlanContextReads
{
    /// <summary>節が計画の入力の項目の読み取りなら、項目の名前</summary>
    public static string? Describe(SemanticModel model, SyntaxNode node) =>
        node is IdentifierNameSyntax name
        && !ColumnNullableRawReads.IsInsideNameOf(name)
        && !ColumnNullableRawReads.IsWriteTarget(name)
        && model.GetSymbolInfo(name).Symbol is IPropertySymbol { IsStatic: false } property
        && property.ContainingType?.ToDisplayString() == "QuickER.Provider.SyncPlanContext"
            ? property.Name
            : null;
}
