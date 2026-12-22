using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Mcp.Tools;
using QuickER.Model;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>
/// 図の対象 DBMS が知らない方言名（手で編集した図の "foo" など）でも、MCP のツールが例外にならないことを検証する
/// </summary>
/// <remarks>
/// ツールホストは上限を <c>IdentifierLengthLimits.ForDiagramTarget</c> で引き、知らない方言名なら上限を検査しない
/// （何も断らず、注意文も添えない）。
/// </remarks>
public sealed class DocumentErDiagramUnknownTargetDbmsTests : IDisposable
{
    private readonly string _file = Path.Combine(
        Path.GetTempPath(),
        "quicker-unknown-dbms-" + Guid.NewGuid().ToString("N") + ".json"
    );

    public void Dispose()
    {
        try
        {
            File.Delete(_file);
        }
        catch (IOException)
        {
            // 後始末の失敗はテスト結果に影響させない
        }
    }

    private (string Result, bool Success) Exec(string tool, object args) =>
        DocumentErDiagramToolHost.Execute(
            tool,
            _file,
            JsonSerializer.SerializeToElement(args),
            QueryTypeTokens.All
        );

    [Fact(
        DisplayName = "知らない方言名の図を MCP のツールで変更しても例外にならず、上限の注意文と型の警告を添えない"
    )]
    public void UnknownDbms_DoesNotThrowAndSkipsLimitNotes()
    {
        JsonStorageService.SaveAtomic(
            _file,
            new DiagramDocument { Schema = new ErDiagram { TargetDbms = "foo" } }
        );
        var longName = new string('t', 300);

        var added = Exec("add_entity", new { table_name = longName });
        var column = Exec(
            "add_column",
            new
            {
                table_name = longName,
                column_name = "id",
                data_type = "int",
                is_primary_key = true,
            }
        );
        var query = Exec(
            "set_query",
            new
            {
                table_name = longName,
                query_name = "X",
                returns = "scalar",
                implementation = "manual",
                scalar_type = "no_such_type",
            }
        );
        // 型を引けないので、文字列でない型の null_or_empty も判定しない
        var omittable = Exec(
            "set_query",
            new
            {
                table_name = longName,
                query_name = "Y",
                returns = "list",
                condition = "id = @token AND id = @borrowed",
                parameters = new object[]
                {
                    new
                    {
                        name = "token",
                        type = "int32",
                        omit_when = "null_or_empty",
                    },
                    new
                    {
                        name = "borrowed",
                        source_column = "id",
                        omit_when = "null_or_empty",
                    },
                },
            }
        );
        var summary = Exec("get_diagram_summary", new { });

        query.Success.Should().BeTrue(query.Result);
        query.Result.Should().NotContain("Warning", "方言が分からないので型が使えるかを判定しない");
        omittable.Success.Should().BeTrue(omittable.Result);
        omittable.Result.Should().NotContain("Warning", "方言が分からないので列の型を判定しない");
        added.Success.Should().BeTrue(added.Result);
        added.Result.Should().NotContain("would refuse", "方言が分からないので上限を検査しない");
        column.Success.Should().BeTrue(column.Result);
        summary.Success.Should().BeTrue(summary.Result);
        summary.Result.Should().Contain(longName);
    }
}
