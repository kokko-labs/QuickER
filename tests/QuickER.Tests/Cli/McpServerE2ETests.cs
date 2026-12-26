using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Cli;

/// <summary>
/// <c>quicker mcp</c>（stdio MCP サーバ）を実プロセスとして起動し、ModelContextProtocol のクライアントで
/// stdio 越しに往復する end-to-end テスト。プロトコル純度（標準出力に JSON-RPC 以外が混入しないこと）の実証を兼ねる
/// </summary>
/// <remarks>
/// モック不可（実プロセス起動が本テストの主眼）。1 プロセスで ListTools → create_diagram → add_entity →
/// add_column → get_diagram_summary → generate_ddl の全シナリオを流す。
/// </remarks>
public class McpServerE2ETests
{
    /// <summary>既知の失敗（32-4-P1 の現状）。直したら外し、区切りの最後に空にする</summary>
    private static readonly KnownCaseLedger Ledger = new("McpServerE2ETests", []);

    /// <summary>CJK 文字の検出パターン（TestSupport.CjkText の範囲。ツール定義の英語の検査は PhraseTests の英語の行 tool-definitions-*）</summary>
    private static readonly System.Text.RegularExpressions.Regex CjkPattern = TestSupport
        .CjkText
        .Pattern;

    /// <summary>テストのクライアントの設定（server/discover の probe の上限を延ばす）</summary>
    /// <remarks>
    /// 既定の 5 秒では、負荷の下でサーバーの起動が間に合わず initialize へ切り替わり、テストが新しいプロトコルの経路を通らない。
    /// </remarks>
    private static McpClientOptions ClientOptions =>
        new() { DiscoverProbeTimeout = TimeSpan.FromSeconds(60) };

    /// <summary>
    /// QuickER.Cli 自身のビルド出力（<c>src/QuickER.Cli/bin/&lt;Config&gt;/net10.0/QuickER.Cli.dll</c>）の絶対パス
    /// </summary>
    /// <remarks>
    /// テスト出力にコピーされる QuickER.Cli.dll は使わない。WPF テストホストが AspNetCore 共有フレームワークを
    /// 取り込む結果 <c>Microsoft.Extensions.Hosting.dll</c> 等がテスト出力から重複排除され、単体プロセスとして
    /// 起動する CLI（NETCore.App のみ参照）が依存を解決できないため。CLI 自身の bin には全依存が配置される。
    /// ProjectReference により <c>dotnet test</c> 実行時に CLI も最新へビルドされる。
    /// </remarks>
    private static string CliDllPath
    {
        get
        {
            var netDir = new DirectoryInfo(AppContext.BaseDirectory); // .../bin/<Config>/net10.0-windows
            var config = netDir.Parent?.Name ?? "Debug";

            var dir = netDir;

            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "QuickER.slnx")))
            {
                dir = dir.Parent;
            }

            if (dir is null)
            {
                throw new InvalidOperationException(
                    "リポジトリルート（QuickER.slnx を含む）が見つかりませんでした。"
                );
            }

            return Path.Combine(
                dir.FullName,
                "src",
                "QuickER.Cli",
                "bin",
                config,
                "net10.0",
                "QuickER.Cli.dll"
            );
        }
    }

    [Fact(DisplayName = "quicker mcp は stdio で往復し 20 ツールを公開する")]
    public async Task McpServer_RoundTripsOverStdio()
    {
        File.Exists(CliDllPath)
            .Should()
            .BeTrue($"QuickER.Cli.dll がテスト出力に存在するはず: {CliDllPath}");

        var workDir = Path.Combine(
            Path.GetTempPath(),
            "QuickERMcpE2E",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(workDir);
        var diagramFile = Path.Combine(workDir, "diagram.json");
        var sqlFile = Path.Combine(workDir, "schema.sql");

        // サーバ側 stderr を捕捉（失敗時の診断用）
        var stderrLines = new ConcurrentQueue<string>();

        // プロセス起動と各操作にゆとりを持たせたタイムアウト（dotnet の起動を含む）
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));

        var transport = new StdioClientTransport(
            new StdioClientTransportOptions
            {
                Name = "quicker-mcp",
                Command = "dotnet",
                Arguments = [CliDllPath, "mcp"],
                WorkingDirectory = workDir,
                StandardErrorLines = line => stderrLines.Enqueue(line),
            }
        );

        McpClient client = await McpClient.CreateAsync(
            transport,
            ClientOptions,
            cancellationToken: cts.Token
        );

        try
        {
            // --- 初期化: サーバ使用指針（instructions）が届いていること ---
            client
                .ServerInstructions.Should()
                .Contain("PascalCase", "初期化時にサーバ使用指針（設計既定ルール）が返される");

            // --- ListTools: 20 ツール（ER 10 ＋ 主キー 1 ＋ 一意制約 2 ＋ create_diagram ＋ クエリ定義 3 ＋ generate_csharp ＋ generate_ddl ＋ get_generation_config_schema） ---
            var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
            var toolNames = tools.Select(t => t.Name).ToHashSet();

            toolNames
                .Should()
                .BeEquivalentTo(
                    new[]
                    {
                        "get_diagram_summary",
                        "add_entity",
                        "remove_entity",
                        "add_column",
                        "remove_column",
                        "set_entity_property",
                        "set_column_property",
                        "add_relationship",
                        "remove_relationship",
                        "set_relationship_property",
                        "set_primary_key",
                        "set_unique_constraint",
                        "remove_unique_constraint",
                        "create_diagram",
                        "set_query",
                        "list_queries",
                        "remove_query",
                        "generate_csharp",
                        "generate_ddl",
                        "get_generation_config_schema",
                    },
                    Diagnostics(stderrLines)
                );

            // 情報系ツール get_generation_config_schema だけは file 引数を取らず、他 19 ツールは file 必須
            const string schemaTool = "get_generation_config_schema";

            foreach (var tool in tools)
            {
                tool.JsonSchema.TryGetProperty("properties", out var props)
                    .Should()
                    .BeTrue($"tool '{tool.Name}' has a properties object");

                if (tool.Name == schemaTool)
                {
                    props
                        .TryGetProperty("file", out _)
                        .Should()
                        .BeFalse($"tool '{tool.Name}' must not expose a 'file' parameter");
                }
                else
                {
                    props
                        .TryGetProperty("file", out _)
                        .Should()
                        .BeTrue($"tool '{tool.Name}' exposes a 'file' parameter");
                }
            }

            // --- get_generation_config_schema: file 引数なしで呼べ、keys を含む JSON を返す ---
            var schema = await CallAsync(client, schemaTool, new(), cts.Token);
            schema.isError.Should().BeFalse(Diagnostics(stderrLines) + " schema: " + schema.text);
            schema.text.Should().Contain("\"keys\"");
            schema.text.Should().Contain("GenerateRepositories");

            // --- 失敗したツール呼び出しは isError で返る（図ファイル不在の変更系ツール） ---
            // 外部エージェントが応答本文を解釈せずに成否を判定できることの実証
            var missing = await CallAsync(
                client,
                "add_entity",
                new()
                {
                    ["file"] = Path.Combine(workDir, "no-such-diagram.json"),
                    ["table_name"] = "Customer",
                },
                cts.Token
            );
            missing
                .isError.Should()
                .BeTrue(Diagnostics(stderrLines) + " add_entity(missing file): " + missing.text);
            missing.text.Should().Contain("not found");

            // --- create_diagram ---
            var create = await CallAsync(
                client,
                "create_diagram",
                new() { ["file"] = diagramFile, ["target_dbms"] = "sqlite" },
                cts.Token
            );
            create
                .isError.Should()
                .BeFalse(Diagnostics(stderrLines) + " create_diagram: " + create.text);
            File.Exists(diagramFile).Should().BeTrue();

            // --- add_entity ---
            var addEntity = await CallAsync(
                client,
                "add_entity",
                new() { ["file"] = diagramFile, ["table_name"] = "Customer" },
                cts.Token
            );
            addEntity.isError.Should().BeFalse(addEntity.text);

            // --- add_column (PK) ---
            var addColumn = await CallAsync(
                client,
                "add_column",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Customer",
                    ["column_name"] = "Id",
                    ["data_type"] = "int",
                    ["is_primary_key"] = true,
                    ["is_nullable"] = false,
                },
                cts.Token
            );
            addColumn.isError.Should().BeFalse(addColumn.text);

            // --- add_column (一意制約の対象列) ---
            var addEmail = await CallAsync(
                client,
                "add_column",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Customer",
                    ["column_name"] = "Email",
                    ["data_type"] = "nvarchar(100)",
                    ["is_nullable"] = false,
                },
                cts.Token
            );
            addEmail.isError.Should().BeFalse(addEmail.text);

            // --- set_unique_constraint: 列名配列で一意制約を定義 ---
            var setUnique = await CallAsync(
                client,
                "set_unique_constraint",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Customer",
                    ["columns"] = new[] { "Email" },
                },
                cts.Token
            );
            setUnique.isError.Should().BeFalse(setUnique.text);

            // --- add_relationship: 複合外部キー（並行配列）を stdio 越しに定義できる ---
            var addOrder = await CallAsync(
                client,
                "add_entity",
                new() { ["file"] = diagramFile, ["table_name"] = "Order" },
                cts.Token
            );
            addOrder.isError.Should().BeFalse(addOrder.text);

            foreach (
                var (column, type) in new[]
                {
                    ("OrderId", "int"),
                    ("CustomerId", "int"),
                    ("CustomerEmail", "nvarchar(100)"),
                }
            )
            {
                var added = await CallAsync(
                    client,
                    "add_column",
                    new()
                    {
                        ["file"] = diagramFile,
                        ["table_name"] = "Order",
                        ["column_name"] = column,
                        ["data_type"] = type,
                        ["is_primary_key"] = column == "OrderId",
                        ["is_nullable"] = false,
                    },
                    cts.Token
                );
                added.isError.Should().BeFalse(added.text);
            }

            var addRelationship = await CallAsync(
                client,
                "add_relationship",
                new()
                {
                    ["file"] = diagramFile,
                    ["source_table"] = "Customer",
                    ["source_columns"] = new[] { "Id", "Email" },
                    ["target_table"] = "Order",
                    ["target_columns"] = new[] { "CustomerId", "CustomerEmail" },
                    ["relationship_type"] = "OneToMany",
                },
                cts.Token
            );
            addRelationship.isError.Should().BeFalse(addRelationship.text);

            // --- set_primary_key: 列宣言順と食い違う複合主キーを stdio 越しに定義できる ---
            var setPrimaryKey = await CallAsync(
                client,
                "set_primary_key",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Order",
                    ["columns"] = new[] { "CustomerId", "OrderId" },
                },
                cts.Token
            );
            setPrimaryKey.isError.Should().BeFalse(setPrimaryKey.text);

            // --- get_diagram_summary: 内容確認 ---
            var summary = await CallAsync(
                client,
                "get_diagram_summary",
                new() { ["file"] = diagramFile },
                cts.Token
            );
            summary.isError.Should().BeFalse(summary.text);
            summary.text.Should().Contain("Customer");
            summary.text.Should().Contain("Id");
            summary.text.Should().Contain("PK");
            // 一意制約は名前なしなら DDL 生成と同じ合成名で並ぶ
            summary.text.Should().Contain("Unique constraints:");
            summary.text.Should().Contain("UQ_Customer_Email (default name) (Email)");
            // 複合外部キーは列ペアが宣言順で並ぶ
            summary.text.Should().Contain("FK: (Id → CustomerId, Email → CustomerEmail)");
            // 複合主キーの並びは列宣言順と食い違うときだけ注記される
            summary.text.Should().Contain("Primary key order: CustomerId, OrderId");

            // --- set_query: 図の方言で使えない型は、代わりを添えて警告し保存する（合成ルートが渡す型の判定） ---
            var unusableType = await CallAsync(
                client,
                "set_query",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Customer",
                    ["query_name"] = "CountById",
                    ["returns"] = "count",
                    ["condition"] = "Id = @id",
                    ["parameters"] = new object[]
                    {
                        new Dictionary<string, object?> { ["name"] = "id", ["type"] = "bigint" },
                    },
                },
                cts.Token
            );
            unusableType.isError.Should().BeFalse(unusableType.text);
            unusableType.text.Should().Contain("Warning").And.Contain("'int64'");

            // --- set_query: 名前付きクエリ定義（DSL・件数・パラメータ付き） ---
            var setQuery = await CallAsync(
                client,
                "set_query",
                new()
                {
                    ["file"] = diagramFile,
                    ["table_name"] = "Customer",
                    ["query_name"] = "CountById",
                    ["returns"] = "count",
                    ["condition"] = "Id = @id",
                    ["parameters"] = new object[]
                    {
                        new Dictionary<string, object?> { ["name"] = "id", ["type"] = "int32" },
                    },
                },
                cts.Token
            );
            setQuery.isError.Should().BeFalse(setQuery.text);
            setQuery.text.Should().NotContain("Warning");

            // --- list_queries: 定義したクエリが一覧に出る ---
            var listQueries = await CallAsync(
                client,
                "list_queries",
                new() { ["file"] = diagramFile },
                cts.Token
            );
            listQueries.isError.Should().BeFalse(listQueries.text);
            listQueries.text.Should().Contain("CountById");
            listQueries.text.Should().Contain("Customer");

            // --- generate_ddl: SQL ファイル生成確認 ---
            var ddl = await CallAsync(
                client,
                "generate_ddl",
                new() { ["file"] = diagramFile, ["out_file"] = sqlFile },
                cts.Token
            );
            ddl.isError.Should().BeFalse(ddl.text);
            File.Exists(sqlFile).Should().BeTrue();
            File.ReadAllText(sqlFile).Should().Contain("-- DDL auto-generated by QuickER");

            // --- generate_csharp: 結果（ファイル一覧・件数・生成器の診断）は OS の言語に依らず英語 ---
            // 生成コアは CLI と resx を共有するため、固定しないと日本語の OS では日本語の行が混ざる
            var csharp = await CallAsync(
                client,
                "generate_csharp",
                new() { ["file"] = diagramFile, ["out_dir"] = Path.Combine(workDir, "Generated") },
                cts.Token
            );
            csharp.isError.Should().BeFalse(csharp.text);
            csharp.text.Should().Contain("Generated: ");
            CjkPattern
                .IsMatch(csharp.text)
                .Should()
                .BeFalse("MCP の結果は英語に統一する: " + csharp.text);
        }
        finally
        {
            await client.DisposeAsync();

            // サーバープロセス（WorkingDirectory=workDir を掴んでいる）の終了と OS のハンドル解放は
            // 非同期のため、直後の一括削除は稀に競合で負ける（CI の遅いランナーで顕在化・2026-08-02 の CI 失敗）。
            // 短いリトライで解放を待ち、それでも消せなければ放置する（一時フォルダはランナー側で回収される。
            // 検証本体が通ったテストを後始末の失敗で赤にしない）

            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(workDir))
                    {
                        Directory.Delete(workDir, recursive: true);
                    }

                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 4)
                    {
                        break;
                    }

                    await Task.Delay(200, TestContext.Current.CancellationToken);
                }
            }
        }
    }

    /// <summary>
    /// 作業フォルダ（＝エージェントが開いている利用者のプロジェクト）にある設定ファイルを読まないことを検証する
    /// </summary>
    /// <remarks>
    /// 汎用ホストの既定の構成は作業フォルダの <c>appsettings.json</c> を読み、変更の監視を張る。壊れた
    /// <c>appsettings.json</c> を置いた作業フォルダで起動して、初期化とツールの一覧が通ることで確かめる
    /// （読めば起動の時点で例外になり、サーバが立ち上がらない）。
    /// </remarks>
    [Fact(
        DisplayName = "quicker mcp は作業フォルダの appsettings.json を読まない（壊れていても起動する）"
    )]
    public Task McpServer_IgnoresAppSettingsInWorkingDirectory() =>
        Ledger.RunAsync(
            "McpServer_IgnoresAppSettingsInWorkingDirectory",
            McpServer_IgnoresAppSettingsInWorkingDirectoryCore
        );

    private async Task McpServer_IgnoresAppSettingsInWorkingDirectoryCore()
    {
        var workDir = Path.Combine(
            Path.GetTempPath(),
            "QuickERMcpE2E",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(workDir);
        File.WriteAllText(Path.Combine(workDir, "appsettings.json"), "{ this is not json");
        var stderrLines = new ConcurrentQueue<string>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));

        var transport = new StdioClientTransport(
            new StdioClientTransportOptions
            {
                Name = "quicker-mcp",
                Command = "dotnet",
                Arguments = [CliDllPath, "mcp"],
                WorkingDirectory = workDir,
                StandardErrorLines = line => stderrLines.Enqueue(line),
            }
        );

        try
        {
            McpClient client;

            try
            {
                client = await McpClient.CreateAsync(
                    transport,
                    ClientOptions,
                    cancellationToken: cts.Token
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new Xunit.Sdk.XunitException(
                    $"サーバが起動しなかった（{ex.GetType().Name}: {ex.Message}）。{Diagnostics(stderrLines)}"
                );
            }

            await using (client)
            {
                var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
                tools.Should().NotBeEmpty(Diagnostics(stderrLines));
            }
        }
        finally
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(workDir))
                    {
                        Directory.Delete(workDir, recursive: true);
                    }

                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 4)
                    {
                        break;
                    }

                    await Task.Delay(200, TestContext.Current.CancellationToken);
                }
            }
        }
    }

    /// <summary>ツールを呼び出し、結果テキストとエラーフラグを取り出す</summary>
    private static async Task<(string text, bool isError)> CallAsync(
        McpClient client,
        string name,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken
    )
    {
        var result = await client.CallToolAsync(
            name,
            arguments,
            cancellationToken: cancellationToken
        );
        var text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

        return (text, result.IsError ?? false);
    }

    /// <summary>失敗時のアサーションメッセージにサーバ側 stderr を添える</summary>
    private static string Diagnostics(ConcurrentQueue<string> stderrLines) =>
        stderrLines.IsEmpty
            ? "(no server stderr)"
            : "server stderr:\n" + string.Join("\n", stderrLines);
}
