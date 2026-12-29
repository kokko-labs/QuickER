namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：図のスキーマの名前の渡し忘れと、既定のスキーマの名前の綴り</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> TableSchemas() =>
        [
            // 図の値の読み取り（素の・?. の・パターン）を拾い、書き込み・nameof・ほかの型の同じ名前の項目は拾わない
            new SourceRuleProbe(
                "table-schema-diagram-readers-forms",
                "table-schema-diagram-readers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Model;

                        internal static class Probe
                        {
                            public static string? Plain(ErDiagram diagram) => diagram.TableSchema;

                            public static string? Conditional(ErDiagram? diagram) => diagram?.TableSchema;

                            public static bool Pattern(ErDiagram diagram) => diagram is { TableSchema: null };

                            public static ErDiagram Written() => new ErDiagram { TableSchema = "app" };

                            public static void Assigned(ErDiagram diagram) => diagram.TableSchema = "app";

                            public static string Named() => nameof(ErDiagram.TableSchema);

                            public static string? Other(Holder holder) => holder.TableSchema;
                        }

                        internal sealed class Holder
                        {
                            public string? TableSchema { get; set; }
                        }
                        """,
                        "TableSchema",
                        "TableSchema",
                        "TableSchema"
                    ),
                ]
            ),
            // 宣言の読み取り（素の・?. の）を拾い、with の書き込み・nameof は拾わない
            new SourceRuleProbe(
                "table-schema-capability-readers-forms",
                "table-schema-capability-readers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Provider;

                        internal static class Probe
                        {
                            public static string? Plain(SyncDialectCapabilities dialect) => dialect.UnqualifiedTableSchema;

                            public static string? Conditional(SyncDialectCapabilities? dialect) => dialect?.UnqualifiedTableSchema;

                            public static SyncDialectCapabilities Written(SyncDialectCapabilities dialect) =>
                                dialect with { UnqualifiedTableSchema = "app" };

                            public static string Named() => nameof(SyncDialectCapabilities.UnqualifiedTableSchema);
                        }
                        """,
                        "UnqualifiedTableSchema",
                        "UnqualifiedTableSchema"
                    ),
                ]
            ),
            // null の直渡し（位置・名前つき・default・型の変換つき）を拾い、値・変数・ほかの引数への null は拾わない
            new SourceRuleProbe(
                "table-schema-null-arguments-forms",
                "table-schema-null-arguments",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Provider;

                        internal sealed class Probe
                        {
                            public Probe(string? tableSchema, string? other) { }

                            public static object Position(IDatabaseProvider provider) => provider.GetSyncCapabilities(null);

                            public static object Named(IDatabaseProvider provider) => provider.GetSyncCapabilities(tableSchema: null);

                            public static object Default(IDatabaseProvider provider) => provider.GetSyncCapabilities(default);

                            public static object Cast(IDatabaseProvider provider) => provider.SchemaImporter.ImportAsync("c", (string?)null, 1);

                            public static object Constructed() => new Probe(null, "x");

                            public static object Value(IDatabaseProvider provider, string? value) => provider.GetSyncCapabilities(value);

                            public static object Literal(IDatabaseProvider provider) => provider.GetSyncCapabilities("app");

                            public static object Other() => new Probe("app", null);
                        }
                        """,
                        "GetSyncCapabilities",
                        "GetSyncCapabilities",
                        "GetSyncCapabilities",
                        "ImportAsync",
                        ".ctor"
                    ),
                ]
            ),
            // 型の決まらない呼び出し（ソース生成のプロパティを起点にした式）も、引数の名前か位置で拾う。決まらない読み取りも拾う
            new SourceRuleProbe(
                "table-schema-null-arguments-unresolved",
                "table-schema-null-arguments",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static void Named() => Generated.SchemaImporter.ImportAsync("c", tableSchema: null, 1);

                            public static void Position() => Generated.SchemaImporter.ImportAsync("c", null, 1);

                            public static void Capabilities() => Generated.GetSyncCapabilities(null);

                            public static void Value(string? value) => Generated.GetSyncCapabilities(value);

                            public static void OtherPosition() => Generated.SchemaImporter.ImportAsync(null, "app", 1);

                            public static void OtherMethod() => Generated.Show(null);
                        }
                        """,
                        "ImportAsync",
                        "ImportAsync",
                        "GetSyncCapabilities"
                    ),
                ]
            )
            {
                // CS0103：Generated はソース生成のプロパティの代わりで、わざと宣言しない
                IgnoredDiagnostics = ["CS0103"],
            },
            new SourceRuleProbe(
                "table-schema-diagram-readers-unresolved",
                "table-schema-diagram-readers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            public static object? Read() => Generated.TableSchema;
                        }
                        """,
                        "TableSchema"
                    ),
                ]
            )
            {
                // CS0103：Generated はソース生成のプロパティの代わりで、わざと宣言しない
                IgnoredDiagnostics = ["CS0103"],
            },
            // 名前だけの文字列と SQL の中の引用つきの名前を拾い、修飾つきの例・名前の一部・コメント・C# の修飾子は拾わない
            new SourceRuleProbe(
                "table-schema-default-name-literals-forms",
                "table-schema-default-name-literals",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """"
                        internal static class Probe
                        {
                            // "dbo" 'public'
                            public const string Plain = "dbo";

                            public const string Verbatim = @"WHERE n.nspname = 'public'";

                            public const string Raw = """SELECT 1 FROM [dbo].[T]""";

                            public static string Interpolated(string name) => $"{name} = 'dbo'";

                            public const string Example = "public.orders";

                            public const string Longer = "dbowner";

                            public const string Upper = "DBO";
                        }
                        """",
                        "dbo",
                        "'public'",
                        "[dbo]",
                        "'dbo'"
                    ),
                ]
            ),
            // 図を作る式（型つき・目的の型・戻り値の型）を拾い、初期化子がスキーマの名前を書くかを分ける。ほかの型は拾わない
            new SourceRuleProbe(
                "table-schema-diagram-creations-forms",
                "table-schema-diagram-creations",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Model;

                        internal sealed class Probe
                        {
                            private ErDiagram _field = new();

                            public static ErDiagram Typed() => new ErDiagram { TargetDbms = "sqlite" };

                            public static ErDiagram Carried(ErDiagram current) => new() { TableSchema = current.TableSchema };

                            public static ErDiagram Assigned(ErDiagram current)
                            {
                                ErDiagram copy = new ErDiagram() { TableSchema = current.TableSchema, TargetDbms = "sqlite" };
                                return copy;
                            }

                            public static Entity Other() => new() { TableName = "T" };

                            public object Clone() => MemberwiseClone();
                        }
                        """,
                        "new ErDiagram",
                        "new ErDiagram",
                        "new ErDiagram { TableSchema }",
                        "new ErDiagram { TableSchema }"
                    ),
                ]
            ),
        ];
}
