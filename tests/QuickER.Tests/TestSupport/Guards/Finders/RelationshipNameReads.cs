using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// リレーションを名指しする名前を <c>RelationshipSelectionNames</c> を通さずに求める書き方の判定
/// （規則 <c>tool-relationship-names</c> の見つける形）
/// </summary>
/// <remarks>
/// <para>拾うのは 3 つ。どれも、何かは <c>{形}（{含むメソッド}）</c>。</para>
/// <list type="bullet">
/// <item>保存された制約名（<c>Relationship</c>・<c>RelationshipViewModel</c> の <c>ConstraintName</c>）の読み取り。書き込みと <c>nameof</c> は拾わない</item>
/// <item>DDL が付ける名前の解決（<c>ConstraintNames.ResolveForeignKeyNames</c>・<c>ResolveForeignKeyNamesById</c>）の呼び出し</item>
/// <item><c>(unnamed</c> を含む文字列（補間の中を含む）。名前の無い関係を、選べない印だけで示す書き方</item>
/// </list>
/// <para>読みの限界：resx の文字列と、表示の側へ名前を渡さずに落とす書き方は拾わない（往復の行 <c>relationship-selectable-*</c> が見る）。</para>
/// </remarks>
internal static class RelationshipNameReads
{
    private const string Property = "ConstraintName";

    private const string UnnamedMark = "(unnamed";

    private static readonly HashSet<string> Owners = new(StringComparer.Ordinal)
    {
        "QuickER.Model.Relationship",
        "QuickER.ViewModels.RelationshipViewModel",
    };

    private static readonly HashSet<string> Resolvers = new(StringComparer.Ordinal)
    {
        "ResolveForeignKeyNames",
        "ResolveForeignKeyNamesById",
    };

    /// <summary>節が名前を直に求める書き方なら、その形と含むメソッドの名前</summary>
    public static string? Describe(SemanticModel model, SyntaxNode node)
    {
        var form = node switch
        {
            IdentifierNameSyntax { Identifier.ValueText: Property } name
                when model.GetSymbolInfo(name).Symbol is IPropertySymbol property
                    && Owners.Contains(property.ContainingType?.ToDisplayString() ?? "")
                    && !ColumnNullableRawReads.IsInsideNameOf(name)
                    && !ColumnNullableRawReads.IsWriteTarget(name) => Property,
            IdentifierNameSyntax name
                when Resolvers.Contains(name.Identifier.ValueText)
                    && model.GetSymbolInfo(name).Symbol
                        is IMethodSymbol { ContainingType.Name: "ConstraintNames" }
                    && !ColumnNullableRawReads.IsInsideNameOf(name) => name.Identifier.ValueText,
            LiteralExpressionSyntax literal when HasMark(literal.Token.ValueText) => UnnamedMark,
            InterpolatedStringTextSyntax text when HasMark(text.TextToken.ValueText) => UnnamedMark,
            _ => null,
        };

        if (form is null)
        {
            return null;
        }

        var member =
            node.Ancestors()
                .OfType<MethodDeclarationSyntax>()
                .FirstOrDefault()
                ?.Identifier.ValueText
            ?? "メソッドの外";

        return $"{form}（{member}）";
    }

    private static bool HasMark(string text) =>
        text.Contains(UnnamedMark, StringComparison.OrdinalIgnoreCase);
}
