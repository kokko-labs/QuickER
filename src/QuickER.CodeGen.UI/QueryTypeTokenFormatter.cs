using System.Linq;
using System.Text;

namespace QuickER.CodeGen.UI;

/// <summary>
/// シグネチャプレビュー専用の簡易フォーマッタ（テーブル名 → Entity クラス名）
/// </summary>
/// <remarks>
/// 画面の目安の表示のための近似変換。C# の型の名前はここでは決めない（<see cref="QueryDialogTypes"/> が生成と同じ経路で引く）。
/// </remarks>
internal static class QueryTypeTokenFormatter
{
    /// <summary>テーブル名から Entity クラス名を近似生成する（PascalCase 化 ＋ Entity サフィックス）</summary>
    /// <remarks>単数形化は行わない簡易版（生成器の厳密な命名変換とは別物の目安）。</remarks>
    public static string ToEntityClassName(string tableName)
    {
        var pascal = ToPascalCase(tableName);

        if (pascal.Length == 0)
        {
            pascal = "Entity";
        }

        return pascal.EndsWith("Entity", StringComparison.Ordinal) ? pascal : pascal + "Entity";
    }

    /// <summary>区切り文字・大小境界で単語分割し、各単語を先頭大文字化して連結する</summary>
    private static string ToPascalCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        var startOfWord = true;

        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(startOfWord ? char.ToUpperInvariant(c) : c);
                startOfWord = false;
            }
            else
            {
                startOfWord = true;
            }
        }

        return builder.ToString();
    }
}
