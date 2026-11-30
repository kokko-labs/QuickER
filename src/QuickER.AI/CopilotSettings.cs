namespace QuickER.AI;

/// <summary>GitHub Copilot 接続の設定（<see cref="AiSettings.Copilot"/> セクションとして保持する）</summary>
public class CopilotSettings
{
    /// <summary>
    /// モデル MRU 履歴（<see cref="AiSettings.CopilotModelHistory"/>）で使うプロバイダーキー。
    /// Copilot はプロバイダーが 1 つなので固定キーで持つ（API キー接続の "openai" 等に相当）。
    /// </summary>
    public const string HistoryProviderKey = "copilot";

    /// <summary>
    /// 使用するモデル ID（例 <c>gpt-6.2-sol</c>, <c>claude-sonnet-5.5</c>）。
    /// 空なら Copilot CLI の既定モデルに任せる（Claude Code 接続と同じ思想）。
    /// Copilot Fusion の強度は <c>fusion:high</c> の形でモデルの文字列に含める（<see cref="CopilotModelSelection"/>）。
    /// </summary>
    public string Model { get; set; } = string.Empty;
}
