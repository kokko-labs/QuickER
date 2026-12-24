using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.Cli;
using QuickER.CodeGen.CSharp;
using QuickER.Documents;
using QuickER.Model;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;

namespace QuickER.Tests.Cli;

/// <summary>
/// <see cref="CodeGenToolSet"/>（MCP のコード生成ツール）の <c>generate_csharp</c> の実行デリゲートを直接叩いて挙動を検証するテストクラス
/// </summary>
/// <remarks>
/// <c>generate_ddl</c> は、DDL の入口の表（<c>DdlEntranceTests</c>）が見る。書くバイト・省略した方言・既にある出力先の上書き・
/// 結果の文は共通の行が 5 方言で、出力先の柵（拡張子・親フォルダを掘らない）と図・方言の引数の誤りは出力先の方針の行が
/// CLI の <c>quicker ddl</c> の隣の行で見る。
/// </remarks>
public class CodeGenToolSetTests
{
    /// <summary>ツールセットの実行デリゲート（ツール名・引数 JSON → 結果テキストと成否）</summary>
    private static readonly System.Func<string, string, (string Result, bool Success)> Execute =
        CodeGenToolSet.Create().Execute;

    /// <summary>一時フォルダに保存形式の ER 図 JSON を作成する（指定方言）</summary>
    private static (string file, string root) CreateDiagram(string targetDbms = "sqlite")
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "QuickERCodeGenTool",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "diagram.json");

        var document = new DiagramDocument { Schema = { TargetDbms = targetDbms } };
        var entity = new Entity { TableName = "Customer" };
        entity.Columns.Add(
            new Column
            {
                Name = "Id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        entity.Columns.Add(new Column { Name = "Name", DataType = "nvarchar(100)" });
        document.Schema.Entities.Add(entity);
        JsonStorageService.SaveAtomic(file, document);

        return (file, root);
    }

    /// <summary>引数 JSON を組み立てる（file を含む）ヘルパー</summary>
    private static string Args(object obj) => JsonSerializer.Serialize(obj);

    /// <summary>generate_csharp は既定オプションで出力ディレクトリに .g.cs を生成することを検証する</summary>
    [Fact(DisplayName = "generate_csharp は既定オプションで .g.cs を生成する")]
    public void GenerateCSharp_WritesCode_WithDefaults()
    {
        var (file, root) = CreateDiagram("sqlite");
        var outDir = Path.Combine(root, "out");

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(new { file, out_dir = outDir })
            );

            success.Should().BeTrue(result);
            var files = Directory.GetFiles(outDir, "*.g.cs");
            files.Should().NotBeEmpty();
            var code = string.Join("\n", files.Select(File.ReadAllText));
            code.Should().Contain("class Customer");
            // WriteResult の診断（生成ファイル一覧）が結果テキストへ含まれる
            result.Should().Contain(".g.cs");
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>generate_csharp は config JSON（GenerateRepositories=true）を反映することを検証する</summary>
    [Fact(DisplayName = "generate_csharp は config JSON を反映する")]
    public void GenerateCSharp_AppliesConfigJson()
    {
        var (file, root) = CreateDiagram("sqlite");
        var outDir = Path.Combine(root, "out");
        var configPath = Path.Combine(root, "quicker.json");
        File.WriteAllText(configPath, """{ "GenerateRepositories": true }""");

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(
                    new
                    {
                        file,
                        out_dir = outDir,
                        config = configPath,
                    }
                )
            );

            success.Should().BeTrue(result);
            var code = string.Join(
                "\n",
                Directory.GetFiles(outDir, "*.g.cs").Select(File.ReadAllText)
            );
            // sqlite 図＋GenerateRepositories で QuickER 版 Repository（ADO=Microsoft.Data.Sqlite）が出る
            code.Should().Contain("using Microsoft.Data.Sqlite;");
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// QuickER 版 Repository を持たない 3 方言（postgresql / mysql / oracle）の図でも、provider 引数を
    /// 省略した <c>generate_csharp</c> が成功することを検証する
    /// </summary>
    /// <remarks>
    /// provider 省略時は <c>ResolveProviderArg</c> が図の <see cref="ErDiagram.TargetDbms"/> を採り、
    /// その方言名が Repository 方言として焼き込まれる。Repository 非生成なら未対応方言でも生成が
    /// 通ること（＝既定 sqlserver へのフォールバックが効いていること）を MCP 側入口で固定する。
    /// </remarks>
    [Theory(
        DisplayName = "generate_csharp は provider 省略でも 3 方言（Repository 未対応）で生成できる"
    )]
    [InlineData("postgresql")]
    [InlineData("mysql")]
    [InlineData("oracle")]
    public void GenerateCSharp_UnsupportedRepositoryDialect_SucceedsWithoutRepositories(
        string targetDbms
    )
    {
        var (file, root) = CreateDiagram(targetDbms);
        var outDir = Path.Combine(root, "out");

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(new { file, out_dir = outDir })
            );

            success.Should().BeTrue(result);
            Directory.GetFiles(outDir, "*.g.cs").Should().NotBeEmpty();
            result.Should().Contain(targetDbms);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Repository 未対応方言の図で <c>GenerateRepositories=true</c> を指定すると、対応方言を列挙した
    /// 専用メッセージ付きで失敗することを検証する
    /// </summary>
    /// <remarks>
    /// 設定検証エラー（生成前）は診断バッファへ乗らないため、<c>generate_csharp</c> は
    /// 設定エラーの基底 <c>GenerationConfigException</c> の catch で「C# code generation failed:」を前置する。
    /// この catch を外すと総括 catch（<c>Error: …</c>）に拾われて前置が消えるため、前置と本文の両方を固定する。
    /// </remarks>
    [Fact(
        DisplayName = "generate_csharp は Repository 未対応方言＋GenerateRepositories=true で失敗する"
    )]
    public void GenerateCSharp_UnsupportedRepositoryDialect_WithRepositories_ReturnsError()
    {
        var (file, root) = CreateDiagram("postgresql");
        var outDir = Path.Combine(root, "out");
        var configPath = Path.Combine(root, "quicker.json");
        File.WriteAllText(configPath, """{ "GenerateRepositories": true }""");

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(
                    new
                    {
                        file,
                        out_dir = outDir,
                        config = configPath,
                    }
                )
            );

            success.Should().BeFalse(result);
            result.Should().Contain("C# code generation failed:");
            result
                .Should()
                .Contain(
                    string.Format(
                        // MCP の結果は英語（中立 resx）に固定されるため、テストスレッドの言語でなく中立で引く
                        CodeGenStrings.ResourceManager.GetString(
                            nameof(CodeGenStrings.CodeGen_Error_UnsupportedRepositoryDialect),
                            CultureInfo.InvariantCulture
                        )!,
                        "postgresql",
                        string.Join(", ", CodeGenerationOptions.SupportedRepositoryDialects)
                    )
                );
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// 設定ファイルの値の型違い（生成前の設定エラー）でも、generate_csharp は前置つきの失敗を返し、
    /// 捕捉バッファの未知キー警告を失わないことを検証する
    /// </summary>
    /// <remarks>
    /// 設定エラーの catch が未対応方言の派生型だけだと、型違いは総括 catch（<c>Error: …</c>）へ落ち、
    /// 先にバッファへ書かれた未知キーの警告ごと消える。
    /// </remarks>
    [Fact(
        DisplayName = "generate_csharp は設定の型違いで前置つきの失敗を返し、未知キーの警告を残す"
    )]
    public void GenerateCSharp_ConfigValueInvalid_KeepsBufferedWarnings()
    {
        var (file, root) = CreateDiagram("sqlite");
        var outDir = Path.Combine(root, "out");
        var configPath = Path.Combine(root, "quicker.json");
        File.WriteAllText(
            configPath,
            """{ "NoSuchKeyForTest": 1, "GenerateRepositories": "yes" }"""
        );

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(
                    new
                    {
                        file,
                        out_dir = outDir,
                        config = configPath,
                    }
                )
            );

            success.Should().BeFalse(result);
            result.Should().StartWith("C# code generation failed:");
            result.Should().NotContain("Error: ");
            result.Should().Contain("NoSuchKeyForTest", "未知キーの警告がバッファから返る");
            result.Should().Contain("GenerateRepositories", "型違いのキーが名指しされる");
            Directory.Exists(outDir).Should().BeFalse("設定エラーでは何も書かない");
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>DiagramDocument でない JSON（Version/Schema を持たない）はエラーになることを検証する</summary>
    [Fact(DisplayName = "非 DiagramDocument JSON はエラーになる")]
    public void NonDiagramJson_ReturnsError()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "QuickERCodeGenTool",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "unrelated.json");
        File.WriteAllText(file, """{ "hello": "world" }""");

        try
        {
            var (result, success) = Execute(
                "generate_csharp",
                Args(new { file, out_dir = Path.Combine(root, "out") })
            );

            success.Should().BeFalse();
            result.Should().Contain("not a DiagramDocument");
        }
        finally
        {
            Cleanup(root);
        }
    }

    private static void Cleanup(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
