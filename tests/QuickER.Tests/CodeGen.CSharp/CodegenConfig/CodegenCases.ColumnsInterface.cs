using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：表の列の読み取り専用インターフェイス <c>I{表}Columns</c>。EditModel を生成するときだけ出し、Entity と EditModel の両方が
/// 実装し、同じ規則を両方へ渡せる
/// </summary>
internal static partial class CodegenCases
{
    /// <summary>
    /// 列の読み取り専用インターフェイスの行：出す条件（EditModel）・メンバー（EditModel に載る列だけ）・Entity の明示的な実装（NOT NULL の
    /// 値型の列だけ）・利用者の partial と、Entity と EditModel を同じ規則へ渡すコードのコンパイル・名前の検査
    /// </summary>
    private static IEnumerable<ScenarioRow<CodegenCase>> ColumnsInterfaceRows()
    {
        foreach (var output in Service_Outputs)
        {
            foreach (var valueObjects in new[] { false, true })
            {
                var options = Service_TypeNameOptions(output) with
                {
                    GenerateValueObjects = valueObjects,
                    GenerateApiDocs = output == "single" && !valueObjects,
                    ApiDocsLanguage = ApiDocsLanguage.Both,
                };
                var namespaces = new CodegenNamespaces(options);

                yield return new(
                    $"compile-columns-interface-shared-rule-{output}{(valueObjects ? "-vo" : string.Empty)}",
                    null,
                    "列の読み取り専用インターフェイス：EditModel を生成すると、表ごとに I{表}Columns を Entity と同じ名前空間に出し、"
                        + "Entity と EditModel の両方が実装する。メンバーは EditModel の確定値の型で、Entity は NOT NULL の値型の列だけを明示的に"
                        + "実装する。利用者の partial が既定の実装つきのメンバーを足せ、Entity と EditModel を同じ規則へ渡すコードがコンパイルできる"
                        + $"（出力 {output}・値オブジェクト {(valueObjects ? "あり" : "なし")}）",
                    new CodegenCase(
                        CompileDiagrams.FullCoverage,
                        options,
                        DialectNames.SqlServer,
                        DiagnosticExpectation.Contains(),
                        Compile: true,
                        ExtraSources: ColumnsInterface_UsageSources(namespaces, valueObjects),
                        Code: ColumnsInterface_CustomerRules(namespaces, valueObjects),
                        Exec: output == "single" && !valueObjects
                            ? [ColumnsInterface_SameAnswerCheck()]
                            : null,
                        Markdown: output == "single" && !valueObjects
                            ? ColumnsInterface_ApiDocsRules(present: true)
                            : null
                    )
                );
            }
        }

        yield return new(
            "code-columns-interface-absent-without-editmodels",
            null,
            "列の読み取り専用インターフェイス：EditModel を生成しない構成ではインターフェイスを出さず、Entity も実装しない",
            new CodegenCase(
                CompileDiagrams.FullCoverage,
                Service_TypeNameOptions("single") with
                {
                    GenerateEditModels = false,
                    GenerateMappers = false,
                    GenerateApiDocs = true,
                    ApiDocsLanguage = ApiDocsLanguage.Both,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(),
                Compile: true,
                Code:
                [
                    NoTypes(
                        "名前が Columns で終わるインターフェイス",
                        type =>
                            type.TypeKind == Microsoft.CodeAnalysis.TypeKind.Interface
                            && type.Name.EndsWith("Columns", StringComparison.Ordinal)
                            && type.Arity == 0
                    ),
                    Type("CustomerEntity", baseType: "EntityBase", interfaces: []),
                ],
                Markdown: ColumnsInterface_ApiDocsRules(present: false)
            )
        );

        yield return new(
            "code-columns-interface-excludes-array-columns",
            null,
            "列の読み取り専用インターフェイス：EditModel に載らない配列列はメンバーにしない（PostgreSQL の integer[]・varchar(20)[]・bigint[]）",
            new CodegenCase(
                PostgreSqlArrayDiagram,
                Columns_PostgreSqlArrayOptions(editModels: true, valueObjects: false),
                DialectNames.PostgreSql,
                DiagnosticExpectation.Contains(),
                Compile: true,
                Code:
                [
                    DeclaredMembers(
                        "IArticleColumns",
                        ["int? Id { get; }", "string? Name { get; }"]
                    ),
                    ExplicitImplementations("ArticleEntity", ["IArticleColumns.int? Id { get; }"]),
                ]
            )
        );

        yield return new(
            "code-columns-interface-excludes-inet-columns",
            null,
            "列の読み取り専用インターフェイス：EditModel に載らない inet の列はメンバーにせず、cidr・interval の列は載せる（値型の NOT NULL の列は"
                + "Entity が明示的に実装する）",
            new CodegenCase(
                Columns_NetworkDiagram,
                Columns_NetworkOptions(editModels: true, valueObjects: false, inMemory: false),
                DialectNames.PostgreSql,
                DiagnosticExpectation.Contains(),
                Compile: true,
                Code:
                [
                    DeclaredMembers(
                        "IHostColumns",
                        [
                            "int? Id { get; }",
                            "IPNetwork? Net { get; }",
                            "IPNetwork? BackupNet { get; }",
                            "TimeSpan? Lease { get; }",
                            "TimeSpan? Grace { get; }",
                        ]
                    ),
                    ExplicitImplementations(
                        "HostEntity",
                        [
                            "IHostColumns.int? Id { get; }",
                            "IHostColumns.IPNetwork? Net { get; }",
                            "IHostColumns.TimeSpan? Lease { get; }",
                        ]
                    ),
                ]
            )
        );

        foreach (var output in Service_Outputs)
        {
            yield return Service_NameRow(
                $"diag-member-name-columns-interface-{output}",
                "列の読み取り専用インターフェイス：列のプロパティ名がインターフェイス名と同じになる表（orders の列 i_order_columns）は、"
                    + $"メンバー名がそれを囲む型の名前と同じ形（CS0542）なので、列を名指しするエラーになる（出力 {output}）",
                () =>
                    Service_SqlServerDiagram(
                        Service_IdTable("orders", Service_IntColumn("i_order_columns"))
                    ),
                Service_TypeNameOptions(output),
                DiagnosticExpectation.Contains(
                    ExpectedDiagnostic.ErrorMentioning(
                        nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
                        "'IOrderColumns'",
                        "'i_order_columns'"
                    )
                )
            );
        }

        yield return Service_NameRow(
            "compile-member-name-columns-interface-without-editmodels",
            "列の読み取り専用インターフェイス：同じ図も、EditModel を生成しない構成ではインターフェイスを出さないので、メンバー名の診断なしで"
                + "コンパイルできる",
            () =>
                Service_SqlServerDiagram(
                    Service_IdTable("orders", Service_IntColumn("i_order_columns"))
                ),
            Service_TypeNameOptions("single") with
            {
                GenerateEditModels = false,
                GenerateMappers = false,
            },
            DiagnosticExpectation
                .Contains()
                .Without(
                    ExpectedDiagnostic.ErrorAnyItems(
                        nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision)
                    )
                ),
            compile: true
        );
    }

    /// <summary>
    /// 表 customers の列の読み取り専用インターフェイスと、それを実装する Entity・EditModel の期待（メンバーは EditModel の列の並び＋
    /// 利用者の partial の <c>Label</c>）
    /// </summary>
    /// <param name="namespaces">行の名前空間</param>
    /// <param name="valueObjects">値オブジェクトを生成するか</param>
    private static IReadOnlyList<CodeRule> ColumnsInterface_CustomerRules(
        CodegenNamespaces namespaces,
        bool valueObjects
    )
    {
        // 型の表記は値オブジェクトの有無で変わる（値オブジェクトは参照型なので Entity が暗黙に実装する）
        var members = valueObjects
            ? new (string Type, string Name, bool Explicit)[]
            {
                ("CustomerIdValue?", "CustomerId", false),
                ("NameValue?", "Name", false),
                ("BalanceValue?", "Balance", false),
                ("IsActiveValue?", "IsActive", false),
                ("PhotoValue?", "Photo", false),
                ("CreatedAtValue?", "CreatedAt", false),
                ("RowVerValue?", "RowVer", false),
                ("ValidFromValue?", "ValidFrom", false),
                ("SeqNoValue?", "SeqNo", false),
            }
            : new (string Type, string Name, bool Explicit)[]
            {
                ("int?", "CustomerId", true),
                ("string?", "Name", false),
                ("decimal?", "Balance", false),
                ("bool?", "IsActive", true),
                ("byte[]?", "Photo", false),
                ("DateTime?", "CreatedAt", true),
                ("byte[]?", "RowVer", false),
                ("DateTime?", "ValidFrom", true),
                ("long?", "SeqNo", true),
            };

        return
        [
            Type(
                "ICustomerColumns",
                ns: namespaces.Entity,
                kind: "interface",
                modifiers: "public partial"
            ),
            Type(
                "CustomerEntity",
                ns: namespaces.Entity,
                baseType: "EntityBase",
                interfaces: ["ICustomerColumns"]
            ),
            Type(
                "CustomerEditModel",
                ns: namespaces.EditModel,
                baseType: "EditModelBase<CustomerEditModel>",
                interfaces:
                [
                    "IEditModelRepositoryChecks<ICustomerRemoteRepository>",
                    "ICustomerColumns",
                ]
            ),
            DeclaredMembers(
                "ICustomerColumns",
                [
                    .. members.Select(member => $"{member.Type} {member.Name} {{ get; }}"),
                    "string Label { get; }",
                ]
            ),
            ExplicitImplementations(
                "CustomerEntity",
                members
                    .Where(member => member.Explicit)
                    .Select(member => $"ICustomerColumns.{member.Type} {member.Name} {{ get; }}")
                    .ToList()
            ),
            ExplicitImplementations("CustomerEditModel", []),
        ];
    }

    /// <summary>
    /// 利用者のコード 2 つ：Entity と同じ名前空間の partial（既定の実装つきのメンバー <c>Label</c>）と、Entity と EditModel を同じ規則へ渡す
    /// 画面側のコード（層別の出力では、それぞれ domain・presentation のプロジェクトに入れる）
    /// </summary>
    /// <param name="namespaces">行の名前空間</param>
    /// <param name="valueObjects">値オブジェクトを生成するか（しないときだけ、Entity を組んで Mapper で読み込む <c>Run</c> を置く）</param>
    private static IReadOnlyList<GeneratedFile> ColumnsInterface_UsageSources(
        CodegenNamespaces namespaces,
        bool valueObjects
    )
    {
        var usings = string.Join(
            "\n",
            new[] { namespaces.Entity, namespaces.EditModel, namespaces.Mapper }
                .Distinct(StringComparer.Ordinal)
                .Select(ns => $"using {ns};")
        );

        // 値オブジェクトの列は素の値を代入できないので、Entity を組んで読み込む実行の口は値オブジェクトなしの構成にだけ置く
        var run = valueObjects
            ? string.Empty
            : """
                    public static string[] Run()
                    {
                        var entity = new CustomerEntity
                        {
                            CustomerId = 7,
                            Name = "n",
                            Balance = 1.50m,
                            IsActive = true,
                            CreatedAt = new System.DateTime(2026, 1, 2, 3, 4, 5),
                        };

                        return Both(entity, new CustomerMapper().CreateEditModel(entity));
                    }
                """;

        return
        [
            new GeneratedFile
            {
                FileName = "CustomerColumns.Partial.cs",
                RelativeDirectory = namespaces.InfrastructureDirectory is null
                    ? null
                    : namespaces.DomainDirectory,
                Content = $$"""
                    #nullable enable
                    namespace {{namespaces.Entity}};

                    public partial interface ICustomerColumns
                    {
                        /// <summary>A rule written once against the columns</summary>
                        string Label => System.FormattableString.Invariant($"{CustomerId}:{Name}");
                    }
                    """,
            },
            new GeneratedFile
            {
                FileName = "CustomerColumnsUsage.cs",
                RelativeDirectory = namespaces.InfrastructureDirectory is null
                    ? null
                    : namespaces.PresentationDirectory,
                Content = $$"""
                    #nullable enable
                    {{usings}}

                    namespace Sample.Usage;

                    // internal: 公開型だと XmlDoc 診断（DocumentationMode.Diagnose）の CS1591 がこのテスト自作の利用例に出る
                    internal static class CustomerColumnsUsage
                    {
                        public static string Describe(ICustomerColumns columns) =>
                            System.FormattableString.Invariant(
                                $"{columns.Label}|{columns.IsActive}|{columns.Balance}|{columns.CreatedAt:O}"
                            );

                        public static string[] Both(CustomerEntity entity, CustomerEditModel model) =>
                            [Describe(entity), Describe(model)];

                    {{run}}
                    }
                    """,
            },
        ];
    }

    /// <summary>API リファレンス（英日）の段落が列のインターフェイスの名前 <c>I{Name}Columns</c> を書く（<paramref name="present"/> が false なら書かない）</summary>
    /// <param name="present">書くか</param>
    private static IReadOnlyList<MarkdownRule> ColumnsInterface_ApiDocsRules(bool present) =>
        [
            MarkdownRule.ParagraphCode(ApiDocsEnglish, "I{Name}Columns", present),
            MarkdownRule.ParagraphCode(ApiDocsJapanese, "I{Name}Columns", present),
        ];

    /// <summary>Entity と、それを Mapper で読み込んだ EditModel が、同じ規則に同じ答えを返すことの実行の期待</summary>
    private static ExecCheck ColumnsInterface_SameAnswerCheck() =>
        new(
            "columns-interface-same-answer",
            assembly =>
            {
                var answers = (string[])
                    assembly
                        .GetType("Sample.Usage.CustomerColumnsUsage", throwOnError: true)!
                        .GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!
                        .Invoke(null, null)!;
                const string Expected = "7:n|True|1.50|2026-01-02T03:04:05.0000000";

                return answers.All(answer => answer == Expected)
                    ? []
                    :
                    [
                        $"Entity と EditModel の答えが [{string.Join(" | ", answers)}]（期待 どちらも {Expected}）",
                    ];
            }
        );
}
