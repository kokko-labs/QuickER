namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：MCP とツール・AI のチャットエンジン</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> Mcp() =>
        [
            // 保存された名前の読み取り（素の・?. ・パターン）・DDL の名前の解決・印だけの文字列（素の・補間）を拾い、書き込み・nameof・
            // ほかの型の同じ名前のプロパティ・一意制約の名前の解決は拾わない
            new SourceRuleProbe(
                "tool-relationship-names-forms",
                "tool-relationship-names",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Dialects;
                        using QuickER.Model;

                        internal sealed record OtherShape(string? ConstraintName);

                        internal static class Probe
                        {
                            public static string? Plain(Relationship relationship) => relationship.ConstraintName;

                            public static string? Conditional(Relationship? relationship) => relationship?.ConstraintName;

                            public static bool Pattern(Relationship relationship) => relationship is { ConstraintName: null };

                            public static object ById(ErDiagram diagram, IdentifierLengthLimit limit) =>
                                ConstraintNames.ResolveForeignKeyNamesById(diagram, limit);

                            public static object All(ErDiagram diagram, IdentifierLengthLimit limit) =>
                                ConstraintNames.ResolveForeignKeyNames(diagram.Entities, diagram.Relationships, limit);

                            public static string Mark() => "(unnamed)";

                            public static string Interpolated(string table) => $"{table} [(unnamed)]";

                            public static void Written(Relationship relationship) => relationship.ConstraintName = "FK";

                            public static Relationship Initialized() => new Relationship { ConstraintName = "FK" };

                            public static string Named() => nameof(Relationship.ConstraintName);

                            public static string? Other(OtherShape shape) => shape.ConstraintName;

                            public static object Unique(ErDiagram diagram, IdentifierLengthLimit limit) =>
                                ConstraintNames.ResolveUniqueConstraintNames(diagram.Entities, diagram.Relationships, limit);
                        }
                        """,
                        "ConstraintName（Plain）",
                        "ConstraintName（Conditional）",
                        "ConstraintName（Pattern）",
                        "ResolveForeignKeyNamesById（ById）",
                        "ResolveForeignKeyNames（All）",
                        "(unnamed（Mark）",
                        "(unnamed（Interpolated）"
                    ),
                ]
            ),
            // シンボルで判定し、JSON の第 1 引数の宣言（NULL 許容・拡張メソッド・ローカル関数も）・種別の列挙型の Parse / TryParse /
            // GetValues（型引数・typeof・別名）・写しの名前の宣言（種別の解釈・列ペアの比較・同じ外部キーの判定）を拾う。JSON でない
            // 第 1 引数・違う名前（写しの名前に似た名前を含む）・正本の FindSameForeignKey の呼び出し・GetNames・ほかの列挙型・
            // IsDefined は拾わない
            new SourceRuleProbe(
                "tool-argument-parsing-copies-forms",
                "tool-argument-parsing-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Text.Json;
                        using System.Text.Json.Nodes;
                        using QuickER.Model;
                        using E = System.Enum;

                        internal static class Hits
                        {
                            public static string? GetString(JsonElement element, string name) => null;

                            public static bool? GetBool(JsonObject element, string name) => null;

                            public static bool? GetBool(JsonElement? element, string name) => null;

                            public static string? GetString(this JsonNode node) => null;

                            private static RelationshipType ParseRelationshipType(string text) => default;

                            private static bool HasSameColumnPairs(object a, object b) => false;

                            private static bool HaveSamePairs(object a, object b) => false;

                            private static bool HasSameRelationship(object a) => false;

                            public static Relationship? FindSameForeignKey(object a, object b) => null;

                            public static void Calls(string text)
                            {
                                _ = Enum.Parse<RelationshipType>(text);
                                _ = Enum.TryParse(typeof(RelationshipType), text, out _);
                                _ = Enum.TryParse<RelationshipType>(text, true, out _);
                                _ = Enum.GetValues<RelationshipType>();
                                _ = E.Parse(typeof(RelationshipType), text);
                                _ = Enum.GetValues(typeof(RelationshipType));

                                static string? GetString(JsonElement element) => null;
                            }
                        }

                        internal static class Misses
                        {
                            public static string? GetString(string text, string name) => null;

                            public static bool GetBool(int value) => false;

                            public static string? GetStringValue(JsonElement element) => null;

                            public static bool HaveSamePair(object a, object b) => false;

                            public static Relationship? FindForeignKey(object a) => null;

                            public static void Calls(string text)
                            {
                                _ = Relationship.FindSameForeignKey([], new Relationship());
                                _ = Enum.GetNames<RelationshipType>();
                                _ = Enum.Parse<DayOfWeek>(text);
                                _ = Enum.TryParse(typeof(DayOfWeek), text, out _);
                                _ = Enum.GetValues<DayOfWeek>();
                                _ = Enum.IsDefined(RelationshipType.OneToOne);
                            }
                        }
                        """,
                        "GetString(JsonElement) の宣言",
                        "GetBool(JsonObject) の宣言",
                        "GetBool(JsonElement) の宣言",
                        "GetString(JsonNode) の宣言",
                        "ParseRelationshipType の宣言",
                        "HasSameColumnPairs の宣言",
                        "HaveSamePairs の宣言",
                        "HasSameRelationship の宣言",
                        "FindSameForeignKey の宣言",
                        "Enum.Parse<RelationshipType>",
                        "Enum.TryParse<RelationshipType>",
                        "Enum.TryParse<RelationshipType>",
                        "Enum.GetValues<RelationshipType>",
                        "Enum.Parse<RelationshipType>",
                        "Enum.GetValues<RelationshipType>",
                        "GetString(JsonElement) の宣言"
                    ),
                ]
            ),
            // シンボルの規則は、条件コンパイルの外れる分岐（変種のコンパイル）の中の宣言も拾う
            new SourceRuleProbe(
                "tool-argument-parsing-copies-inactive-branch",
                "tool-argument-parsing-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Text.Json;

                        internal static class Probe
                        {
                        #if QUICKER_PROBE_BRANCH
                            public static string? GetString(JsonElement element, string name) => null;

                            private static bool HaveSamePairs(object a, object b) => false;
                        #endif
                        }
                        """,
                        "GetString(JsonElement) の宣言",
                        "HaveSamePairs の宣言"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 形 (d)：TryGetProperty の out で受けた値の ValueKind を、同じ式の中で String / True / False と比べる形を拾う
            // （== / != / is のパターン・型を書いた out・左右を入れ替えた比較）。Array / Object / Null との比較・別の文の比較・
            // out で受けていない値の比較は拾わない
            new SourceRuleProbe(
                "tool-argument-parsing-copies-out-value-kind-forms",
                "tool-argument-parsing-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Text.Json;

                        internal static class Probe
                        {
                            public static bool Equal(JsonElement args) =>
                                args.TryGetProperty("a", out var a) && a.ValueKind == JsonValueKind.String;

                            public static bool NotEqual(JsonElement args) =>
                                !args.TryGetProperty("b", out var b) || b.ValueKind != JsonValueKind.False;

                            public static bool Pattern(JsonElement args) =>
                                args.TryGetProperty("c", out var c) && c.ValueKind is JsonValueKind.True or JsonValueKind.False;

                            public static bool Reversed(JsonElement args) =>
                                args.TryGetProperty("d", out JsonElement d) && JsonValueKind.True == d.ValueKind;

                            public static bool ArrayKind(JsonElement args) =>
                                args.TryGetProperty("e", out var e) && e.ValueKind == JsonValueKind.Array;

                            public static bool ObjectKind(JsonElement args) =>
                                args.TryGetProperty("f", out var f) && f.ValueKind != JsonValueKind.Object;

                            public static bool NullKind(JsonElement args) =>
                                !args.TryGetProperty("g", out var g) || g.ValueKind is JsonValueKind.Null;

                            public static bool SeparateStatement(JsonElement args)
                            {
                                if (!args.TryGetProperty("h", out var h))
                                {
                                    return false;
                                }

                                return h.ValueKind == JsonValueKind.String;
                            }

                            public static bool NotOut(JsonElement element) => element.ValueKind == JsonValueKind.String;
                        }
                        """,
                        "TryGetProperty の out の値の ValueKind と String の比較",
                        "TryGetProperty の out の値の ValueKind と False の比較",
                        "TryGetProperty の out の値の ValueKind と True / False の比較",
                        "TryGetProperty の out の値の ValueKind と True の比較"
                    ),
                ]
            ),
            // 形 (d) も、条件コンパイルの外れる分岐（変種のコンパイル）の中の比較を拾う
            new SourceRuleProbe(
                "tool-argument-parsing-copies-out-value-kind-inactive-branch",
                "tool-argument-parsing-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Text.Json;

                        internal static class Probe
                        {
                            public static bool Read(JsonElement args)
                            {
                        #if QUICKER_PROBE_BRANCH
                                return args.TryGetProperty("a", out var a) && a.ValueKind == JsonValueKind.String;
                        #else
                                return false;
                        #endif
                            }
                        }
                        """,
                        "TryGetProperty の out の値の ValueKind と String の比較"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // 正本の書き方（所有の判定で外す形）を、所有の判定を通さずに拾う
            new SourceRuleProbe(
                "tool-argument-parsing-owners-forms",
                "tool-argument-parsing-owners",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Text.Json;
                        using QuickER.Model;

                        internal static class Probe
                        {
                            public static string? GetString(JsonElement element, string name) => null;

                            public static bool? GetBool(JsonElement element, string name) => null;

                            public static Array Values() => Enum.GetValues<RelationshipType>();

                            public static Relationship? FindSameForeignKey(object a, object b) => null;

                            private static bool HaveSamePairs(object a, object b) => false;
                        }
                        """,
                        "GetString(JsonElement) の宣言",
                        "GetBool(JsonElement) の宣言",
                        "Enum.GetValues<RelationshipType>",
                        "FindSameForeignKey の宣言",
                        "HaveSamePairs の宣言"
                    ),
                ]
            ),
            // 警告文の表記を 1 出現 1 件拾い、大文字小文字の違う表記は拾わない
            new SourceRuleProbe(
                "newer-format-warning-text-forms",
                "newer-format-warning-text",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static string A(int v) => $"Warning: this diagram was saved in a newer format (version {v})";
                            public static string B() => "warning: this diagram was saved in a newer format";
                        }
                        """,
                        "Warning: this diagram was saved in a newer format"
                    ),
                ]
            ),
            // ヘルパーの 2 つの呼び出しを本文の順に拾い、ヘルパーの別のメンバーは拾わない
            new SourceRuleProbe(
                "chat-engine-tool-invocation-uses-forms",
                "chat-engine-tool-invocation-uses",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        var result = ChatToolInvocation.Execute(host, dispatcher, name, () => args);
                        ChatToolInvocation.Notify(ToolActivityReceived, this, activity, status);
                        ChatToolInvocation.Describe(result);
                        """,
                        "ChatToolInvocation.Execute(",
                        "ChatToolInvocation.Notify("
                    ),
                ]
            ),
            // 生の失敗の文言と裸の通知を拾い、ヘルパーへ渡す通知の参照は拾わない
            new SourceRuleProbe(
                "chat-engine-tool-invocation-copies-forms",
                "chat-engine-tool-invocation-copies",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        return ($"Tool '{name}' threw an exception: {ex.Message}", false);
                        ToolActivityReceived?.Invoke(this, activity);
                        ChatToolInvocation.Notify(ToolActivityReceived, this, activity, status);
                        """,
                        "threw an exception:",
                        "ToolActivityReceived?.Invoke("
                    ),
                ]
            ),
        ];
}
