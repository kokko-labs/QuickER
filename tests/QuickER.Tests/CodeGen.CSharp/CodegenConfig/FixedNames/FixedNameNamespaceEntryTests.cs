using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Cli;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.UI;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前空間とのぶつかりで断る生成が、どの入口でも前の生成物を 1 つも変えずに止まることを検証するテストクラス</summary>
/// <remarks>
/// 断るのは生成モデルを組み終えた後（型の名前が全部決まった所）なので、書き始めた後に断る入口があれば、前の生成物と新しい生成物が
/// 混ざる。先に通る図で生成しておき、断る図で生成し直した前後のフォルダを、ファイルの名前と中身の全部で比べる。
/// </remarks>
public sealed class FixedNameNamespaceEntryTests
{
    /// <summary>ルート名前空間とプロジェクト名（表 <c>zitems</c> のエンティティと同じ名前）</summary>
    private const string Root = "ZitemEntity";

    /// <summary>入口ごとに、図を出力先へ生成して、利用者に見せる文を返す</summary>
    private static readonly Dictionary<
        string,
        Func<ErDiagram, string, Task<(bool Succeeded, string Text)>>
    > Entrances = new(StringComparer.Ordinal)
    {
        ["cli"] = RunCliAsync,
        ["mcp"] = (diagram, folder) => Task.FromResult(RunMcp(diagram, folder)),
        ["gui"] = (diagram, folder) => Task.FromResult(RunGui(diagram, folder)),
        ["mock-project"] = (diagram, folder) => Task.FromResult(RunMockProject(diagram, folder)),
    };

    /// <summary>入口の名前</summary>
    public static TheoryData<string> EntranceNames() => new(Entrances.Keys);

    /// <summary>断る図で生成し直しても、前の生成物が 1 つも変わらない</summary>
    /// <param name="entrance">入口</param>
    [Theory(
        DisplayName = "[生成の構成/名前] 名前空間とのぶつかりで断る生成は、どの入口でもファイルを 1 つも書かない"
    )]
    [MemberData(nameof(EntranceNames))]
    public async Task RefusedGeneration_WritesNothing(string entrance)
    {
        using var folder = new TestTempFolder();
        var output = Path.Combine(folder.Path, "out");
        var accepted = await Entrances[entrance](Diagram("zothers"), folder.Path);
        accepted.Succeeded.Should().BeTrue(accepted.Text);
        var before = Snapshot(output);
        before.Keys.Should().Contain(name => name.EndsWith(".g.cs", StringComparison.Ordinal));

        var refused = await Entrances[entrance](Diagram("zitems"), folder.Path);

        refused.Succeeded.Should().BeFalse("ルート名前空間がエンティティの型と同じ名前");
        refused.Text.Should().Contain($"'{Root}'").And.Contain("zitems");
        Snapshot(output).Should().BeEquivalentTo(before);
    }

    private static async Task<(bool, string)> RunCliAsync(ErDiagram diagram, string folder)
    {
        var (schema, config, output) = WriteInputs(diagram, folder);
        var text = new StringWriter();
        var exit = await CliApp.InvokeAsync(
            ["generate", "--schema", schema, "--config", config, "--out", output],
            text,
            text
        );

        return (exit == 0, text.ToString());
    }

    private static (bool, string) RunMcp(ErDiagram diagram, string folder)
    {
        var (schema, config, output) = WriteInputs(diagram, folder);
        var (text, success) = CodeGenToolSet
            .Create()
            .Execute(
                "generate_csharp",
                JsonSerializer.Serialize(
                    new
                    {
                        file = schema,
                        out_dir = output,
                        config,
                    }
                )
            );

        return (success, text);
    }

    private static (bool, string) RunGui(ErDiagram diagram, string folder)
    {
        var dialogs = new StubDialogService();
        new CSharpGenerationCommandService(
            new StubErDiagramHost
            {
                DiagramToReturn = diagram,
                ProvidersToReturn = CodegenRunner.Providers,
            },
            dialogs,
            new FixedPresenter(new(Options(), Path.Combine(folder, "out")))
        ).Run();

        return (
            dialogs.ErrorDetailsMessages.Count == 0 && dialogs.ErrorMessages.Count == 0,
            string.Join('\n', dialogs.ErrorDetailsMessages.Select(entry => entry.Details))
        );
    }

    private static (bool, string) RunMockProject(ErDiagram diagram, string folder)
    {
        var mock = Directory.CreateDirectory(Path.Combine(folder, "mock")).FullName;
        File.WriteAllText(Path.Combine(mock, "index.html"), "<!DOCTYPE html><html></html>");

        try
        {
            new MockProjectScaffoldService(CodegenRunner.Providers).Scaffold(
                diagram,
                Path.Combine(folder, "out"),
                Root,
                mock,
                MockProjectTargetProfile.Blazor
            );
            return (true, "");
        }
        catch (InvalidOperationException ex)
        {
            return (false, ex.Message);
        }
    }

    private static CodeGenerationOptions Options() =>
        new()
        {
            RootNamespace = Root,
            SplitFilesByCategory = true,
            GenerateEditModels = true,
            GenerateMappers = true,
        };

    private static (string Schema, string Config, string Output) WriteInputs(
        ErDiagram diagram,
        string folder
    )
    {
        var schema = Path.Combine(folder, "schema.json");
        var config = Path.Combine(folder, "quicker.json");
        JsonStorageService.SaveAtomic(schema, new DiagramDocument { Schema = diagram });
        File.WriteAllText(config, JsonSerializer.Serialize(Options()));
        return (schema, config, Path.Combine(folder, "out"));
    }

    private static ErDiagram Diagram(string tableName)
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };
        var table = new Entity { TableName = tableName };
        FixedNameContext.AddColumn(table, "zid", "int", isKey: true);
        diagram.Entities.Add(table);
        return diagram;
    }

    /// <summary>フォルダの中のファイルの全部（相対パスと中身）</summary>
    private static Dictionary<string, string> Snapshot(string folder) =>
        Directory
            .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(folder, path),
                path => Convert.ToHexString(File.ReadAllBytes(path)),
                StringComparer.Ordinal
            );

    /// <summary>決まった結果を返す生成ダイアログ</summary>
    private sealed class FixedPresenter(CSharpGenerationDialogResult result)
        : ICSharpGenerationDialogPresenter
    {
        public CSharpGenerationDialogResult? Show(IDatabaseProvider currentProvider) => result;
    }
}
