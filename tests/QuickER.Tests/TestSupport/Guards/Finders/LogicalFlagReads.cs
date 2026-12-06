using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// 論理の印（<c>QuickER.Model.Relationship.IsLogical</c>・<c>QuickER.Model.UniqueConstraint.IsLogical</c>）の読み取りの判定
/// （規則 <c>logical-constraint-reads</c> の見つける形）
/// </summary>
/// <remarks>
/// <para>
/// 拾うのは <c>IsLogical</c> の名前の節で、2 つの型の <c>IsLogical</c> に解決する読み取り
/// （<c>r.IsLogical</c>・<c>!r.IsLogical</c>・<c>r?.IsLogical</c>・パターン <c>{ IsLogical: true }</c>・代入と初期化子の右辺）。
/// 書き込み（代入の左辺・オブジェクト初期化子と <c>with</c> の左辺）は拾わない（判定は <see cref="ColumnNullableRawReads"/> と共有）。
/// 何かは読み取りを含むメソッド（ローカル関数・ラムダは外側のメソッド）の名前。
/// </para>
/// <para>読みの限界：<c>nameof</c> とリフレクションでの読み取りは拾わない（シンボルの読み取りでない）。</para>
/// </remarks>
internal static class LogicalFlagReads
{
    private const string Logical = "IsLogical";

    private static readonly HashSet<string> OwnerTypes =
    [
        "QuickER.Model.Relationship",
        "QuickER.Model.UniqueConstraint",
    ];

    /// <summary>節が論理の印の読み取りなら、それを含むメソッドの名前</summary>
    public static string? Describe(SemanticModel model, SyntaxNode node)
    {
        if (
            node is not IdentifierNameSyntax { Identifier.ValueText: Logical } name
            || model.GetSymbolInfo(name).Symbol is not IPropertySymbol { Name: Logical } property
            || property.ContainingType?.ToDisplayString() is not { } owner
            || !OwnerTypes.Contains(owner)
            || ColumnNullableRawReads.IsInsideNameOf(name)
            || ColumnNullableRawReads.IsWriteTarget(name)
        )
        {
            return null;
        }

        return node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method
            ? method.Identifier.ValueText
            : "(member outside a method)";
    }
}
