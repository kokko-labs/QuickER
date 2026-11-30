using AwesomeAssertions;
using Microsoft.Copilot;
using QuickER.AI;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI;

/// <summary>
/// <see cref="CopilotRuntimeClient"/> のセッション設定（使わせるツールの範囲と、宣言ツールの許可）を検証するテストクラス。
/// </summary>
/// <remarks>
/// 組込みツールを許可するセッション（<see cref="CopilotSessionOptions.AllowWorkspaceTools"/>）と宣言ツールは併用できる
/// という契約を守る。今の呼び出し元（モック生成はツールを渡さず、ER 設計チャットは組込みツールを許可しない）では
/// 併用は起きないが、併用したときに組込みツールも宣言ツールも使えなくなる形で静かに壊れないようにする
/// </remarks>
public class CopilotRuntimeClientSessionTests
{
    /// <summary>組込みツールを許可しないセッションは、宣言ツールだけに絞る</summary>
    [Fact(DisplayName = "組込みツールを許可しないセッションは宣言ツールだけに絞る")]
    public void ResolveAvailableTools_WithoutWorkspaceTools_LimitsToDeclaredTools()
    {
        CopilotRuntimeClient
            .ResolveAvailableTools(allowWorkspaceTools: false, ["add_entity"])
            .Should()
            .Equal("add_entity");
    }

    /// <summary>組込みツールを許可するセッションは、宣言ツールがあっても絞らない</summary>
    [Fact(DisplayName = "組込みツールを許可するセッションは宣言ツールがあっても絞らない")]
    public void ResolveAvailableTools_WithWorkspaceTools_DoesNotLimit()
    {
        CopilotRuntimeClient
            .ResolveAvailableTools(allowWorkspaceTools: true, ["add_entity"])
            .Should()
            .BeNull();
    }

    /// <summary>宣言ツールが無いセッションは絞らない（SDK の既定のまま）</summary>
    [Fact(DisplayName = "宣言ツールが無いセッションは絞らない")]
    public void ResolveAvailableTools_WithoutDeclaredTools_DoesNotLimit()
    {
        CopilotRuntimeClient
            .ResolveAvailableTools(allowWorkspaceTools: false, [])
            .Should()
            .BeNull();
    }

    /// <summary>宣言したツールの呼び出しだけを宣言ツールとして承認対象にする</summary>
    [Fact(DisplayName = "宣言したツールの呼び出しだけを承認対象にする")]
    public void IsDeclaredTool_MatchesOnlyDeclaredCustomTools()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal) { "add_entity" };

        CopilotRuntimeClient.IsDeclaredTool(CustomTool("add_entity"), declared).Should().BeTrue();
        CopilotRuntimeClient.IsDeclaredTool(CustomTool("rm_rf"), declared).Should().BeFalse();
        CopilotRuntimeClient
            .IsDeclaredTool(
                new PermissionRequestMcp
                {
                    ToolName = "add_entity",
                    ToolTitle = "add_entity",
                    ServerName = "s",
                    ReadOnly = true,
                },
                declared
            )
            .Should()
            .BeFalse("同名でも MCP の要求は宣言ツールではない");
    }

    /// <summary>
    /// 組込みツール許可セッションでも、宣言したツールの呼び出しは承認することを検証する
    /// （作業フォルダの判定だけだとカスタムツールの要求は拒否され、宣言したツールそのものが使えない）。
    /// </summary>
    [Fact(DisplayName = "組込みツール許可セッションでも宣言したツールの呼び出しは承認する")]
    public void IsApprovedInWorkspaceSession_ApprovesDeclaredTool()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal) { "add_entity" };
        var root = CopilotWorkspacePermissionPolicy.NormalizeRoot(
            System.IO.Path.Combine(TestTempFolder.Root, "copilot-session")
        );

        CopilotRuntimeClient
            .IsApprovedInWorkspaceSession(CustomTool("add_entity"), declared, root)
            .Should()
            .BeTrue();
        CopilotRuntimeClient
            .IsApprovedInWorkspaceSession(CustomTool("rm_rf"), declared, root)
            .Should()
            .BeFalse("宣言していないツールは作業フォルダの判定どおり拒否する");
    }

    /// <summary>
    /// モデル欄の文字列とセッションの設定（モデル・Copilot Fusion の強度）の対応の表。
    /// 列は Id・モデル欄の文字列・セッションのモデル（null＝CLI 既定）・強度（null＝CAPI の設定に触れない）。
    /// </summary>
    public static TheoryData<string, string, string?, string?> ModelRows =>
        new()
        {
            { "empty-is-cli-default", "  ", null, null },
            { "plain-model-is-trimmed", " gpt-6.2-sol ", "gpt-6.2-sol", null },
            { "auto-typed-by-hand-stays-without-tier", "auto", "auto", null },
            { "fusion-without-tier", "fusion", "fusion", null },
            { "fusion-standard", "fusion:standard", "fusion", "standard" },
            { "fusion-high", "fusion:high", "fusion", "high" },
            { "fusion-max-case-and-spaces", " Fusion: MAX ", "fusion", "max" },
            { "fusion-empty-tier-stays-model", "fusion: ", "fusion:", null },
            { "tier-only-after-fusion", "auto:high", "auto:high", null },
        };

    /// <summary>モデル欄の文字列を、セッションのモデルと Copilot Fusion の強度として設定へ書くことを検証する</summary>
    [Theory(DisplayName = "モデル欄の文字列をセッションのモデルと Fusion の強度へ分ける")]
    [MemberData(nameof(ModelRows))]
    public void ApplyModel_SplitsModelAndFusionTier(
        string id,
        string model,
        string? expectedModel,
        string? expectedTier
    )
    {
        var config = new CreateSessionOptions();

        CopilotRuntimeClient.ApplyModel(config, model);

        config.Model.Should().Be(expectedModel, id);
#pragma warning disable MCPSDK001 // FusionTier は SDK の試験的 API（製品側の ApplyModel と同じ）
        string? tier = config.GitHub.Capi?.FusionTier?.Value;
#pragma warning restore MCPSDK001
        tier.Should().Be(expectedTier, id);

        if (expectedTier is null)
        {
            config.GitHub.Capi.Should().BeNull(id);
        }
    }

    /// <summary>カスタムツールの許可要求を組み立てる</summary>
    private static PermissionRequestCustomTool CustomTool(string toolName) =>
        new() { ToolName = toolName, ToolDescription = "test" };
}
