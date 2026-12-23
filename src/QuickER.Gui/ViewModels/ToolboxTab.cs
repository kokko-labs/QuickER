namespace QuickER.ViewModels;

/// <summary>左のパネルのタブ</summary>
public enum ToolboxTab
{
    /// <summary>作成と削除のボタン</summary>
    Tools,

    /// <summary>テーブルの一覧</summary>
    Tables,

    /// <summary>リレーションの一覧</summary>
    Relationships,
}

/// <summary>左のパネルのタブと、設定ファイルに書く文字列の対応</summary>
/// <remarks>
/// 設定ファイルには列挙でなく文字列で書く。列挙で書くと、知らない値が 1 つあるだけで JSON の読み取りが失敗し、
/// 設定ファイル全体が既定値に戻る（タブを足した新しい版の設定を、古い版が読む場合）。
/// </remarks>
internal static class ToolboxTabNames
{
    /// <summary>設定ファイルに書く文字列</summary>
    /// <param name="tab">タブ</param>
    internal static string ToName(ToolboxTab tab) =>
        tab switch
        {
            ToolboxTab.Tables => nameof(ToolboxTab.Tables),
            ToolboxTab.Relationships => nameof(ToolboxTab.Relationships),
            _ => nameof(ToolboxTab.Tools),
        };

    /// <summary>設定ファイルの文字列が指すタブ（知らない値・空は <see cref="ToolboxTab.Tools"/>）</summary>
    /// <param name="name">設定ファイルの文字列</param>
    internal static ToolboxTab Parse(string? name) =>
        name switch
        {
            nameof(ToolboxTab.Tables) => ToolboxTab.Tables,
            nameof(ToolboxTab.Relationships) => ToolboxTab.Relationships,
            _ => ToolboxTab.Tools,
        };
}
