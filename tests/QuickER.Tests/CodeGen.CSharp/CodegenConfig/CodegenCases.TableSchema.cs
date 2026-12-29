using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：図がスキーマの名前を持つとき。生成コードはまだスキーマを書けないので、どの入口でもエラーで止めて 1 ファイルも出さない
/// （書かずに生成すると、既定のスキーマの同じ名前の表を読み書きする）
/// </summary>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> TableSchemaRows() =>
        [
            .. Enum.GetValues<CodegenEntrance>()
                .Select(entrance =>
                    TableSchemaRow(
                        $"diag-table-schema-refused-{CodegenEntrances.NameOf(entrance)}",
                        "図がスキーマの名前を持てば、どの入口でもエラーで止めて 1 ファイルも出さない",
                        DialectNames.SqlServer,
                        "sales",
                        repositories: null,
                        refused: true,
                        entrance,
                        // 生成ダイアログは、Repository を生成しなくても図の方言を出力先に入れる
                        leftoverDialects: entrance == CodegenEntrance.Gui
                            ? [DialectNames.SqlServer]
                            : null
                    )
                ),
            TableSchemaRow(
                "diag-table-schema-refused-postgresql",
                "PostgreSQL の図も、スキーマの名前を持てばエラーで止める",
                DialectNames.PostgreSql,
                "sales",
                repositories: null,
                refused: true
            ),
            TableSchemaRow(
                "diag-table-schema-refused-explicit-default",
                "既定のスキーマの名前を図に書いた値も、空とは別の値としてエラーで止める",
                DialectNames.SqlServer,
                "dbo",
                repositories: null,
                refused: true
            ),
            TableSchemaRow(
                "diag-table-schema-refused-repository-dialect-uses-it",
                "図の方言がスキーマの名前を使わなくても、QuickER 版 Repository の出力先の方言が使えばエラーで止める",
                DialectNames.Sqlite,
                "sales",
                repositories: [DialectNames.Sqlite, DialectNames.SqlServer],
                refused: true
            ),
            TableSchemaRow(
                "compile-table-schema-ignored-repository-dialects-unused",
                "QuickER 版 Repository を生成しなければ、オプションに残った出力先の方言では止めない",
                DialectNames.Sqlite,
                "sales",
                repositories: null,
                refused: false,
                leftoverDialects: [DialectNames.SqlServer]
            ),
            .. new[] { DialectNames.MySql, DialectNames.Oracle, DialectNames.Sqlite }.Select(
                dialect =>
                    TableSchemaRow(
                        $"compile-table-schema-ignored-{dialect}",
                        "スキーマの名前を使わない方言の図は、値が残っていても生成できる",
                        dialect,
                        "sales",
                        repositories: null,
                        refused: false
                    )
            ),
        ];

    private static ScenarioRow<CodegenCase> TableSchemaRow(
        string id,
        string description,
        string dialect,
        string tableSchema,
        IReadOnlyList<string>? repositories,
        bool refused,
        CodegenEntrance entrance = CodegenEntrance.Direct,
        IReadOnlyList<string>? leftoverDialects = null
    ) =>
        new(
            id,
            null,
            description,
            new CodegenCase(
                () => TableSchemaDiagram(dialect, tableSchema),
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateRepositories = repositories is not null,
                    RepositoryDialects = repositories ?? leftoverDialects,
                },
                dialect,
                refused
                    ? DiagnosticExpectation.Contains(
                        ExpectedDiagnostic.Error(
                            nameof(Strings.CodeGen_Error_TableSchemaNotSupported),
                            tableSchema
                        )
                    )
                    : DiagnosticExpectation.Contains(),
                entrance,
                FileRules: refused
                    ? [new FileRule(string.Empty, Count: 0)]
                    : [new FileRule(".g.cs", NonEmpty: true)],
                Compile: !refused
            )
        );

    /// <summary>主キーだけの表 1 つと、スキーマの名前を持つ図</summary>
    private static ErDiagram TableSchemaDiagram(string dialect, string tableSchema) =>
        new()
        {
            TargetDbms = dialect,
            TableSchema = tableSchema,
            Entities =
            {
                new Entity
                {
                    TableName = "orders",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = dialect == DialectNames.Oracle ? "NUMBER(10)" : "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
}
