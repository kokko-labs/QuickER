using System.Reflection;
using System.Text.Json.Nodes;
using QuickER.Mcp;

namespace QuickER.Tests.TestSupport;

/// <summary>ツールの定義（<see cref="ToolDefinition"/>）を公開する製品の型と、その引数を崩す総当たりの範囲の宣言</summary>
/// <remarks>
/// 総当たりは入口ごとにツールの一覧を受け取るので、入口そのものを足し忘れたツールの定義は、宣言が無ければ誰も気づかない。
/// 製品のアセンブリから持ち主を集めて宣言と 2 方向に照合する（<see cref="ToolDefinitionOwnersTests"/>）。
/// </remarks>
internal static class ToolDefinitionOwners
{
    /// <summary>持ち主（<c>型.メンバー</c>）と、引数を崩す総当たりの範囲（<see cref="ToolArgumentFuzzDimensions"/> の Scope）</summary>
    /// <remarks>範囲が空の持ち主は、引数を取らないツールだけを持つ。</remarks>
    public static IReadOnlyDictionary<string, string[]> Declared { get; } =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["ErDiagramToolCatalog.GetDefinitions"] =
            [
                ToolArgumentFuzzDimensions.McpScope,
                ToolArgumentFuzzDimensions.ChatScope,
            ],
            ["DocumentErDiagramToolSet.CreateDiagramDefinition"] =
            [
                ToolArgumentFuzzDimensions.McpScope,
            ],
            ["CodeGenToolSet.GenerateCSharpDefinition"] = [ToolArgumentFuzzDimensions.CodegenScope],
            ["CodeGenToolSet.GenerateDdlDefinition"] = [ToolArgumentFuzzDimensions.CodegenScope],
            ["CodeGenToolSet.GetGenerationConfigSchemaDefinition"] = [],
            ["MockFolderDesignTools.GetDefinitions"] = [ToolArgumentFuzzDimensions.MockDesignScope],
            ["MockProjectEmitTools.GetDefinitions"] = [ToolArgumentFuzzDimensions.MockEmitScope],
        };

    /// <summary>製品のアセンブリの、ツールの定義を返す引数なしの静的なメンバー（<c>型.メンバー</c> と定義）</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ToolDefinition>> Collect() =>
        typeof(ToolDefinitionOwners)
            .Assembly.GetReferencedAssemblies()
            .Where(name => name.Name!.StartsWith("QuickER", StringComparison.Ordinal))
            .Select(Assembly.Load)
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(OwnersIn)
            .ToDictionary(owner => owner.Name, owner => owner.Definitions, StringComparer.Ordinal);

    /// <summary>引数を 1 つでも取るツールか</summary>
    public static bool HasArguments(ToolDefinition definition) =>
        ToolArgumentFuzz.SchemaOf(definition.InputSchema)["properties"]
            is JsonObject { Count: > 0 };

    /// <summary>型の、ツールの定義を返す静的なプロパティと引数なしの静的なメソッド</summary>
    private static IEnumerable<(string Name, IReadOnlyList<ToolDefinition> Definitions)> OwnersIn(
        Type type
    )
    {
        const BindingFlags flags =
            BindingFlags.Static
            | BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;

        if (type.ContainsGenericParameters)
        {
            yield break;
        }

        foreach (var property in type.GetProperties(flags))
        {
            if (Returns(property.PropertyType) && property.GetIndexParameters().Length == 0)
            {
                yield return ($"{type.Name}.{property.Name}", Read(property.GetValue(null)));
            }
        }

        foreach (var method in type.GetMethods(flags))
        {
            if (
                !method.IsSpecialName
                && !method.ContainsGenericParameters
                && method.GetParameters().Length == 0
                && Returns(method.ReturnType)
            )
            {
                yield return ($"{type.Name}.{method.Name}", Read(method.Invoke(null, null)));
            }
        }
    }

    /// <summary>ツールの定義か、その並びを返す型か</summary>
    private static bool Returns(Type type) =>
        typeof(ToolDefinition).IsAssignableFrom(type)
        || typeof(IEnumerable<ToolDefinition>).IsAssignableFrom(type);

    /// <summary>メンバーの値から定義の並びを読む</summary>
    private static IReadOnlyList<ToolDefinition> Read(object? value) =>
        value switch
        {
            ToolDefinition definition => [definition],
            IEnumerable<ToolDefinition> definitions => definitions.ToList(),
            _ => [],
        };
}
