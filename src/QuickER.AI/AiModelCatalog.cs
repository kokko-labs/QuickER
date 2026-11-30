namespace QuickER.AI;

/// <summary>AI 機能で共通利用するモデル名候補のカタログ</summary>
/// <remarks>
/// 各社のモデル世代は数か月単位で入れ替わるため、候補一覧は定期的に見直す
/// （見直したら各一覧の XmlDoc にある「時点」も更新する）。
/// </remarks>
public static class AiModelCatalog
{
    /// <summary>OpenAI の既定モデル名（GPT-6 ファミリーの中位＝知能とコストのバランス型）</summary>
    public const string DefaultOpenAiModel = "gpt-6.2-sol";

    /// <summary>
    /// OpenAI の候補モデル一覧（2026-11 末時点。GPT-6 ファミリーの 6.2-astra=最上位・6.2-sol=バランス・
    /// 6.1-terra=視覚・コンピューター操作・文章向けの速く効率的な段・luna=低コスト大量処理向けで、
    /// 公式の一覧と同じく上位から順に並べる。既定を Sol とするのは、OpenAI のモデル一覧が
    /// 知能とコストの釣り合いを取るモデルとして Sol を挙げているため＝段の名前ではなく位置づけで選ぶ）。
    /// **並び順は表示順であって既定ではない**＝既定は <see cref="DefaultOpenAiModel"/> が正本で、
    /// プロバイダー切替時もそちらが選ばれる。旧世代は API で引き続き利用可能なので、
    /// 必要なら手入力すれば MRU 履歴として候補に残る。
    /// </summary>
    public static readonly IReadOnlyList<string> OpenAiModels =
    [
        "gpt-6.2-astra",
        "gpt-6.2-sol", // = DefaultOpenAiModel
        "gpt-6.1-terra",
        "gpt-6-luna",
    ];

    /// <summary>Anthropic (Claude) の既定モデル名（速度と知能のバランス型）</summary>
    public const string DefaultClaudeModel = "claude-sonnet-5-5";

    /// <summary>
    /// Anthropic (Claude) の候補モデル一覧（2026-11 末時点。fable-5-2=最上位・opus-5-5=長時間のエージェント作業と
    /// コーディング向け・sonnet-5-5=速度と知能のバランス・haiku-5-5=最速で、上位から順に並べる）。
    /// 並び順と既定の関係・旧世代の扱いは <see cref="OpenAiModels"/> と同じ。
    /// </summary>
    public static readonly IReadOnlyList<string> ClaudeModels =
    [
        "claude-fable-5-2",
        "claude-opus-5-5",
        "claude-sonnet-5-5", // = DefaultClaudeModel
        "claude-haiku-5-5",
    ];

    /// <summary>Claude Code（CLI）の既定モデル（空＝Claude Code の既定に従う）</summary>
    public const string DefaultClaudeCodeModel = "";

    /// <summary>
    /// Claude Code（CLI）の候補モデル。ここだけは API のモデル ID ではなく CLI の
    /// <c>--model</c> エイリアスで、上位から順に並べる（<see cref="ClaudeModels"/> と同じ流儀）。
    /// 先頭の空文字だけは表示順ではなく既定＝<see cref="DefaultClaudeCodeModel"/> の意味で、
    /// 選ぶと <c>--model</c> を渡さず Claude Code 側の既定に従う。
    /// エイリアスは常に「その系列の最新」を指すため、世代が上がっても書き換え不要
    /// （特定世代へ固定したいときは <c>claude-fable-5-2</c> のようなフルネームを手入力する）。
    /// </summary>
    public static readonly IReadOnlyList<string> ClaudeCodeModels =
    [
        DefaultClaudeCodeModel,
        "fable",
        "opus",
        "sonnet",
        "haiku",
    ];
}
