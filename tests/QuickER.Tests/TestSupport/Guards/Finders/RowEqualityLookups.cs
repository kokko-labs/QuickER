using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>
/// 行（<c>EntityBaseCore</c>・<c>EditModelBaseCore</c> とその派生）を等しさで探す呼び出しの判定
/// （規則 <c>runtime-row-equality-lookups</c> の見つける形）
/// </summary>
/// <remarks>
/// <para>
/// 拾うのは、要素が行の型で比較器を渡さない次の形：コレクションと LINQ の <c>Contains</c>・<c>Remove</c>・<c>IndexOf</c>・
/// <c>Distinct</c> など、<c>HashSet</c>・<c>Dictionary</c> の生成（コレクション式も）、行の <c>Equals</c>、
/// <c>ICollection&lt;T&gt;</c> の <c>Remove</c>・<c>Contains</c>・<c>IndexOf</c> をリフレクションで取る <c>GetMethod</c>。
/// 何かは、呼び出しを含むメンバーの名前とメソッドの名前。
/// </para>
/// <para>
/// <c>HashSet</c>・<c>Dictionary</c> の <c>Contains</c>・<c>Remove</c> は、等しさを生成のときの比較器が決めるので生成だけを拾う。
/// 読みの限界：<c>object</c> か値の組として運ばれた行の比較は拾わない（要素の型から行と分からない）。
/// </para>
/// </remarks>
internal static class RowEqualityLookups
{
    private static readonly HashSet<string> RowBases = ["EntityBaseCore", "EditModelBaseCore"];

    /// <summary>要素の等しさで探すメソッド</summary>
    private static readonly HashSet<string> LookupMethods =
    [
        "Contains",
        "Remove",
        "IndexOf",
        "LastIndexOf",
        "Distinct",
        "Except",
        "Intersect",
        "Union",
        "SequenceEqual",
        "ToHashSet",
    ];

    /// <summary>キーの等しさで引く型（最初の型引数がキー）</summary>
    private static readonly HashSet<string> KeyedTypes =
    [
        "HashSet",
        "Dictionary",
        "ConcurrentDictionary",
    ];

    private static readonly HashSet<string> ReflectedMethods = ["Remove", "Contains", "IndexOf"];

    /// <summary>節が行を等しさで探す形なら、含むメンバーとメソッドの名前</summary>
    public static string? Describe(SemanticModel model, SyntaxNode node)
    {
        var found = node switch
        {
            InvocationExpressionSyntax invocation => DescribeCall(model, invocation),
            BaseObjectCreationExpressionSyntax creation
                when model.GetTypeInfo(creation).Type is INamedTypeSymbol type
                    && IsKeyedByRow(type)
                    && !PassesComparer(model, creation.ArgumentList) => $"new {type.Name}",
            CollectionExpressionSyntax
                when model.GetTypeInfo(node).ConvertedType is INamedTypeSymbol type
                    && IsKeyedByRow(type) => $"new {type.Name}",
            _ => null,
        };
        return found is null ? null : $"{MemberName(node)}: {found}";
    }

    private static string? DescribeCall(SemanticModel model, InvocationExpressionSyntax invocation)
    {
        if (SourceSymbolScan.ResolveMethod(model, invocation) is not { } method)
        {
            return null;
        }

        if (
            method is { Name: "GetMethod", ContainingType.Name: "Type" }
            && invocation.ArgumentList.Arguments.FirstOrDefault() is { } first
            && model.GetConstantValue(first.Expression).Value is string reflected
            && ReflectedMethods.Contains(reflected)
            && first.ToString().Contains("ICollection", StringComparison.Ordinal)
        )
        {
            return $"GetMethod({reflected})";
        }

        var receiver = (invocation.Expression as MemberAccessExpressionSyntax)?.Expression;

        if (method.Name == nameof(Equals))
        {
            return
                method.ContainingType.SpecialType == SpecialType.System_Object
                && (
                    (receiver is not null && IsRow(model.GetTypeInfo(receiver).Type))
                    || (
                        method.IsStatic
                        && invocation.ArgumentList.Arguments.Any(argument =>
                            IsRow(model.GetTypeInfo(argument.Expression).Type)
                        )
                    )
                )
                ? nameof(Equals)
                : null;
        }

        if (
            !LookupMethods.Contains(method.Name)
            || PassesComparer(model, invocation.ArgumentList)
            || KeyedTypes.Contains(method.ContainingType.Name)
        )
        {
            return null;
        }

        // 型の無い一覧（IList）は要素の型を持たないので、探す行の型で見る
        var element =
            method.TypeArguments.FirstOrDefault()
            ?? method.ContainingType.TypeArguments.FirstOrDefault()
            ?? invocation
                .ArgumentList.Arguments.Select(argument =>
                    model.GetTypeInfo(argument.Expression).Type
                )
                .FirstOrDefault();
        return IsRow(element) ? method.Name : null;
    }

    private static bool IsKeyedByRow(INamedTypeSymbol type) =>
        KeyedTypes.Contains(type.Name) && IsRow(type.TypeArguments.FirstOrDefault());

    private static bool PassesComparer(SemanticModel model, ArgumentListSyntax? arguments) =>
        arguments?.Arguments.Any(argument =>
            model.GetTypeInfo(argument.Expression).Type is { } type
            && type.AllInterfaces.Prepend(type).Any(item => item.Name == "IEqualityComparer")
        ) == true;

    /// <summary>行の型か（型引数は制約で見る）</summary>
    private static bool IsRow(ITypeSymbol? type) =>
        type switch
        {
            null => false,
            ITypeParameterSymbol parameter => parameter.ConstraintTypes.Any(IsRow),
            _ => RowBases.Contains(type.Name) || IsRow(type.BaseType),
        };

    private static string MemberName(SyntaxNode node) =>
        node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText + "()",
            FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.ValueText,
            _ => "(member)",
        };
}
