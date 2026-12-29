using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>図のスキーマの名前（<c>ErDiagram.TableSchema</c>）と既定のスキーマの名前の使い方の判定（規則 <c>table-schema-*</c> の見つける形）</summary>
/// <remarks>
/// <para>
/// 走査はソース生成を通さないので、生成されるプロパティ（<c>[ObservableProperty]</c>）を起点にした式は型が決まらない。型の決まらない
/// 読み取りと呼び出しは、名前で拾う（拾わないと、画面の ViewModel の渡し忘れだけが見えない）。
/// </para>
/// <para>読みの限界：リフレクションと JSON のシリアライザでの読み書き・変数を経由して渡した <c>null</c> は拾わない。</para>
/// </remarks>
internal static partial class TableSchemaUses
{
    private const string DiagramType = "QuickER.Model.ErDiagram";

    private const string CapabilitiesType = "QuickER.Provider.SyncDialectCapabilities";

    /// <summary>節が図のスキーマの名前の読み取りなら、項目の名前</summary>
    public static string? DescribeDiagramRead(SemanticModel model, SyntaxNode node) =>
        DescribeRead(model, node, DiagramType, "TableSchema");

    /// <summary>節が、修飾の無い表のスキーマの宣言（<c>SyncDialectCapabilities.UnqualifiedTableSchema</c>）の読み取りなら、項目の名前</summary>
    public static string? DescribeCapabilityRead(SemanticModel model, SyntaxNode node) =>
        DescribeRead(model, node, CapabilitiesType, "UnqualifiedTableSchema");

    /// <summary>節が、引数 <c>tableSchema</c> へ <c>null</c> の定数を渡す実引数なら、呼び出す先の名前</summary>
    public static string? DescribeNullArgument(SemanticModel model, SyntaxNode node)
    {
        if (node is not ArgumentSyntax argument || !IsNull(model, argument.Expression))
        {
            return null;
        }

        if (model.GetOperation(argument) is IArgumentOperation { Parameter: { } parameter })
        {
            return parameter.Name == "tableSchema" ? parameter.ContainingSymbol.Name : null;
        }

        // 呼び出す先の決まらない実引数は、引数の名前か、図のスキーマの名前を受けるメソッドの引数の位置で拾う
        if (
            argument.Parent?.Parent is not InvocationExpressionSyntax call
            || model.GetSymbolInfo(call).Symbol is not null
        )
        {
            return null;
        }

        var method = call.Expression switch
        {
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            SimpleNameSyntax name => name.Identifier.ValueText,
            _ => null,
        };
        var matches = argument.NameColon is { } named
            ? named.Name.Identifier.ValueText == "tableSchema"
            : (method, call.ArgumentList.Arguments.IndexOf(argument))
                is
                    ("GetSyncCapabilities", 0)
                    or
                    ("ImportAsync", 1);

        return matches ? method : null;
    }

    /// <summary>式が <c>null</c> の定数（<c>null</c>・<c>default</c>・型の変換つき）か</summary>
    private static bool IsNull(SemanticModel model, ExpressionSyntax expression) =>
        expression.IsKind(SyntaxKind.NullLiteralExpression)
        || model.GetConstantValue(expression) is { HasValue: true, Value: null };

    /// <summary>
    /// 節が図を作る所（<c>new ErDiagram</c>・目的の型から決まる <c>new()</c>・<c>MemberwiseClone</c>）なら、その形。
    /// 初期化子がスキーマの名前を書いていれば、形に添える
    /// </summary>
    public static string? DescribeDiagramCreation(SemanticModel model, SyntaxNode node) =>
        node switch
        {
            BaseObjectCreationExpressionSyntax creation
                when model.GetTypeInfo(creation).Type?.ToDisplayString() == DiagramType =>
                WritesTableSchema(creation) ? "new ErDiagram { TableSchema }" : "new ErDiagram",
            InvocationExpressionSyntax
            {
                Expression: IdentifierNameSyntax { Identifier.ValueText: "MemberwiseClone" }
            } clone
                when model.GetEnclosingSymbol(clone.SpanStart)?.ContainingType?.ToDisplayString()
                    == DiagramType => "MemberwiseClone",
            _ => null,
        };

    /// <summary>
    /// トークンが既定のスキーマの名前を綴る文字列（<c>dbo</c>・<c>public</c> だけの文字列、または SQL の中の <c>'public'</c>・<c>[dbo]</c>）
    /// なら、その綴り
    /// </summary>
    public static string? DescribeDefaultName(SyntaxToken token)
    {
        if (
            !token.IsKind(SyntaxKind.StringLiteralToken)
            && !token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
            && !token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken)
            && !token.IsKind(SyntaxKind.InterpolatedStringTextToken)
        )
        {
            return null;
        }

        return token.ValueText is "dbo" or "public" ? token.ValueText
            : NameInSql().Match(token.ValueText) is { Success: true } match ? match.Value
            : null;
    }

    private static string? DescribeRead(
        SemanticModel model,
        SyntaxNode node,
        string type,
        string property
    ) =>
        node is IdentifierNameSyntax name
        && name.Identifier.ValueText == property
        && !ColumnNullableRawReads.IsInsideNameOf(name)
        && !ColumnNullableRawReads.IsWriteTarget(name)
        && model.GetSymbolInfo(name).Symbol is null or IPropertySymbol
        && (model.GetSymbolInfo(name).Symbol?.ContainingType?.ToDisplayString() ?? type) == type
            ? property
            : null;

    /// <summary>図を作る式の初期化子が、スキーマの名前を書いているか</summary>
    private static bool WritesTableSchema(BaseObjectCreationExpressionSyntax creation) =>
        creation.Initializer?.Expressions.Any(expression =>
            expression
                is AssignmentExpressionSyntax
                {
                    Left: IdentifierNameSyntax { Identifier.ValueText: "TableSchema" }
                }
        ) == true;

    [GeneratedRegex(@"'(?:dbo|public)'|\[dbo\]")]
    private static partial Regex NameInSql();
}
