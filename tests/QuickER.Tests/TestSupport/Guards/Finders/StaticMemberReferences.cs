using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>静的なメンバーへの参照（受け手を型の名前で書いた呼び出しとメソッドグループ）を見る形</summary>
/// <remarks>
/// 読むのは構文だけ。受け手を <c>型</c> と書いた参照を、名前空間で修飾したもの・別名の修飾（<c>global::</c>）も拾う。
/// <c>using static</c> で受け手を省いた参照と、別名の <c>using</c> で型の名前を変えた参照は拾わない。
/// </remarks>
internal static class StaticMemberReferences
{
    /// <summary>
    /// <paramref name="typeName"/>.<paramref name="memberName"/> への参照（何かは「含むメソッド: 型.メンバー」。
    /// メソッドの外なら「(member outside a method): 型.メンバー」）
    /// </summary>
    /// <param name="node">構文の節</param>
    /// <param name="typeName">受け手の型の名前（名前空間を除いた右端）</param>
    /// <param name="memberName">メンバーの名前</param>
    public static string? Describe(SyntaxNode node, string typeName, string memberName)
    {
        if (
            node
                is not MemberAccessExpressionSyntax
                {
                    Name.Identifier.ValueText: var name,
                    Expression: var receiver
                }
            || name != memberName
        )
        {
            return null;
        }

        var receiverName = receiver switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax qualified => qualified.Name.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            _ => null,
        };

        if (receiverName != typeName)
        {
            return null;
        }

        var method = node.Ancestors()
            .OfType<MethodDeclarationSyntax>()
            .FirstOrDefault()
            ?.Identifier.ValueText;

        return $"{method ?? "(member outside a method)"}: {typeName}.{memberName}";
    }
}
