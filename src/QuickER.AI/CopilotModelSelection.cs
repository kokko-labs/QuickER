using System.Globalization;

namespace QuickER.AI;

/// <summary>
/// Copilot のモデル欄の文字列と、Copilot Fusion の強度の対応を決める（純関数）。
/// </summary>
/// <remarks>
/// <para>
/// Copilot Fusion は 1 つのモデルではなく、モデル <c>fusion</c>（ランタイムの中では合成のモデル <c>auto</c>）に
/// 強度（Standard / High / Max）を添えて選ぶ。強度を添えない <c>auto</c> と <c>fusion</c> は既定の段（Standard）で動く。
/// </para>
/// <para>
/// QuickER は強度を <c>fusion:high</c> の形でモデルの文字列に含める。設定・モデルの履歴・モック生成の要求は
/// 文字列 1 つのまま流れ、セッションを作るときに <see cref="Split"/> がモデルと強度に分ける（CLI の
/// <c>--model fusion --fusion-tier high</c> と同じ指定になる）。
/// </para>
/// <para>
/// 接続後のモデルの一覧（SDK の <c>ListModelsAsync</c>）は <c>fusion</c> を返さず合成の <c>auto</c> を返すので、
/// <see cref="WithFusionTiers"/> は <c>auto</c> があるときだけ、それを強度の候補（<c>fusion:standard</c>・
/// <c>fusion:high</c>・<c>fusion:max</c>）に置き換え、3 つの強度を同じ書き方で並べる。
/// High と Max を使えるかはプランで決まり、使えないプランではランタイムが断る。
/// </para>
/// </remarks>
public static class CopilotModelSelection
{
    /// <summary>ランタイムが一覧に返す合成のモデル（強度を添えなければ Fusion Standard）</summary>
    public const string AutoModel = "auto";

    /// <summary>強度を添えて選ぶときのモデル（CLI の <c>--model fusion</c>）</summary>
    public const string FusionModel = "fusion";

    /// <summary>モデルと強度の区切り（<c>fusion:high</c>）</summary>
    private const string TierSeparator = ":";

    /// <summary>一覧で <see cref="AutoModel"/> の代わりに並べる強度（弱い順）</summary>
    private static readonly string[] Tiers = ["standard", "high", "max"];

    /// <summary>
    /// モデル欄の文字列を、セッションへ渡すモデルと Copilot Fusion の強度に分ける。
    /// </summary>
    /// <param name="model">モデル欄の文字列（前後の空白を除いて読む）</param>
    /// <returns>
    /// <c>fusion:&lt;強度&gt;</c>（大文字小文字を問わない・強度が空でない）なら、モデル <c>fusion</c> と小文字にした強度。
    /// それ以外は、空白を除いた文字列と強度なし（null）。
    /// </returns>
    public static (string Model, string? FusionTier) Split(string model)
    {
        var trimmed = model.Trim();
        var prefix = FusionModel + TierSeparator;

        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return (trimmed, null);
        }

        var tier = trimmed[prefix.Length..].Trim();

        if (tier.Length == 0)
        {
            return (trimmed, null);
        }

        return (FusionModel, tier.ToLower(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// ランタイムが返したモデルの一覧の <see cref="AutoModel"/> を、Copilot Fusion の強度の候補
    /// （<c>fusion:standard</c>・<c>fusion:high</c>・<c>fusion:max</c>）に置き換える。
    /// </summary>
    /// <param name="models">ランタイムが返したモデル ID の一覧</param>
    /// <returns>
    /// <see cref="AutoModel"/> があればその位置へ強度の候補を並べた一覧（一覧に既にある文字列は並べない）。無ければ元の一覧。
    /// </returns>
    public static IReadOnlyList<string> WithFusionTiers(IReadOnlyList<string> models)
    {
        var autoIndex = -1;

        for (var i = 0; i < models.Count; i++)
        {
            if (string.Equals(models[i], AutoModel, StringComparison.Ordinal))
            {
                autoIndex = i;
                break;
            }
        }

        if (autoIndex < 0)
        {
            return models;
        }

        var tiers = Tiers
            .Select(tier => FusionModel + TierSeparator + tier)
            .Where(candidate => !models.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            .ToList();

        return [.. models.Take(autoIndex), .. tiers, .. models.Skip(autoIndex + 1)];
    }
}
