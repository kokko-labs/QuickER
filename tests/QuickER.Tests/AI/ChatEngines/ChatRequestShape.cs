using System.Text.Json;
using QuickER.AI.Chat;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary>ドライバが送った要求の形の射影（どの通信の形にも同じ読み方を当てる）</summary>
/// <remarks>
/// <c>path:</c>（道）・<c>keys:</c>（最上位の欄の名前・序数順。送らないと決めた欄が増えると変わる）・<c>first:</c>（最初のメッセージの役割）・
/// <c>store:</c>・<c>strict:</c>（全部のツールの値をまとめたもの）・<c>schemas:</c>（引数の名前と必須の引数がツールの定義と同じか）。
/// 無い欄は <c>-</c>。
/// </remarks>
internal static class ChatRequestShape
{
    /// <summary>要求を射影する</summary>
    /// <param name="request">要求</param>
    public static IReadOnlyList<string> Project(FakeRequest request)
    {
        using var document = JsonDocument.Parse(request.Body);
        var root = document.RootElement;
        var tools = root.GetProperty("tools")
            .EnumerateArray()
            // Chat Completions だけは、関数の定義が 1 段内側にある
            .Select(tool => tool.TryGetProperty("function", out var function) ? function : tool)
            .ToList();
        var messages = root.TryGetProperty("input", out var input)
            ? input
            : root.GetProperty("messages");

        return
        [
            $"path:{request.Path}",
            $"keys:{string.Join(',', root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal))}",
            $"first:{messages[0].GetProperty("role").GetString()}",
            $"store:{Raw(root, "store")}",
            $"strict:{string.Join(',', tools.Select(tool => Raw(tool, "strict")).Distinct())}",
            $"schemas:{CompareSchemas(tools)}",
        ];
    }

    private static string Raw(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetRawText() : "-";

    private static string CompareSchemas(IReadOnlyList<JsonElement> tools)
    {
        var sent = tools
            .Select(tool =>
                Describe(
                    tool.GetProperty("name").GetString()!,
                    tool.TryGetProperty("parameters", out var parameters)
                        ? parameters
                        : tool.GetProperty("input_schema")
                )
            )
            .ToList();
        var defined = ErDesignProfile
            .ErDesign.Tools.Select(tool =>
                Describe(tool.Name, JsonSerializer.SerializeToElement(tool.InputSchema))
            )
            .ToList();

        return sent.SequenceEqual(defined)
            ? "same"
            : $"different({string.Join(';', sent.Except(defined).Take(3))})";
    }

    private static string Describe(string name, JsonElement schema)
    {
        var properties = schema.TryGetProperty("properties", out var defined)
            ? defined.EnumerateObject().Select(property => property.Name)
            : [];
        var required = schema.TryGetProperty("required", out var names)
            ? names.EnumerateArray().Select(value => value.GetString())
            : [];

        return $"{name}({string.Join(',', properties)})[{string.Join(',', required)}]";
    }
}
