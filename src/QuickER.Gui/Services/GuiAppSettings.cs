using System.IO;
using QuickER.Resources;
using QuickER.Settings;

namespace QuickER.Services;

/// <summary>GUI アプリ全体の設定（表示言語など、次回起動時に復元する永続化対象）</summary>
public class GuiAppSettings
{
    /// <summary>
    /// 表示言語コード（<c>"ja"</c> / <c>"en"</c>。<c>null</c>＝未設定で OS 言語から導出する）。
    /// 切替は再起動反映方式のため、この値は起動最初期のカルチャ適用でのみ参照する
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// 起動時に更新を確認するか（既定 <c>true</c>）。<c>false</c> にすると
    /// <see cref="UpdateService.CheckOnStartupAsync"/> は更新フィードへ一切接続しない
    /// </summary>
    /// <remarks>
    /// 既定値はプロパティ初期化子が担うため、このキーを持たない既存の設定ファイル（および
    /// 解析失敗時の既定インスタンス）は「確認する」として読み込まれる。
    /// </remarks>
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    /// <summary>ダイアグラム上の表示トグル（自動保存で書き込まれ、次回起動時に復元する）</summary>
    public DiagramViewSettings DiagramView { get; set; } = new();

    /// <summary>メイン画面の左右パネルの表示状態（自動保存で書き込まれ、次回起動時に復元する）</summary>
    public PanelVisibilitySettings Panels { get; set; } = new();

    /// <summary>
    /// 現在編集中の文書メタ（紐付くファイルパス・最終既知ファイルハッシュ・ダーティ状態）。
    /// 自動保存の作業状態（last_diagram.json）とは別に、どのファイルに紐付いているかを記録する
    /// </summary>
    public CurrentDocumentSettings CurrentDocument { get; set; } = new();
}

/// <summary>現在編集中の文書がどのファイルに紐付いているかを表す復元メタ（自動保存対象）</summary>
/// <remarks>
/// 作業状態そのもの（意味モデル＋レイアウト）は last_diagram.json 側が持つ。ここはファイルとの
/// 対応関係のみを保持する。<see cref="LastKnownHash"/> は最後に読込／上書き保存した時点のファイル内容の
/// SHA-256（16 進文字列）で、外部変更検知（ステージ B）で現ファイルとの一致判定に用いる。
/// </remarks>
public class CurrentDocumentSettings
{
    /// <summary>紐付くファイルのフルパス（未保存＝無題のときは null）</summary>
    public string? FilePath { get; set; }

    /// <summary>最後に読込／上書き保存した時点のファイル内容の SHA-256（16 進・未保存時は null）</summary>
    public string? LastKnownHash { get; set; }

    /// <summary>最終読込／上書き保存以降に未保存の変更があるか（次回起動時にタイトルの * 表示へ反映する）</summary>
    public bool IsDirty { get; set; }

    /// <summary>このメタと一緒に書いた自動保存ファイル（last_diagram.json）の内容の SHA-256（16 進）</summary>
    /// <remarks>
    /// 自動保存は図（last_diagram.json）とこのメタ（gui-settings.json）を別々のファイルへ書くので、メタだけが書けない・
    /// 2 つの書き込みの間で落ちると、別の図の内容に前のファイルのパスが付いて復元される。起動時はこの値と
    /// 自動保存ファイルの内容を照らし合わせ、食い違えばパスを捨てて無題として復元する。
    /// null（この値を持たないメタ）は照合できないので信じず、同じく無題として復元する。
    /// </remarks>
    public string? AutoSaveHash { get; set; }
}

/// <summary>ダイアグラム上の表示トグル（次回起動時に復元する自動保存対象）</summary>
public class DiagramViewSettings
{
    /// <summary>ダイアグラム上にカラム説明を表示するかどうか</summary>
    public bool ShowColumnDescriptions { get; set; }

    /// <summary>ダイアグラム上に NULL 許容を表示するかどうか</summary>
    public bool ShowNullability { get; set; } = true;

    /// <summary>ダイアグラム上で簡易表示（PK/FK カラムのみ）を行うかどうか</summary>
    public bool IsCompactView { get; set; }
}

/// <summary>メイン画面の左右パネルの表示状態と幅、左のパネルのタブ（次回起動時に復元する自動保存対象）</summary>
/// <remarks>
/// 図の描き方を変える <see cref="DiagramViewSettings"/> とは別概念（画面の広さの話）のため、
/// セクションを分けている。キーを持たない設定ファイルは、両パネルが既定の幅で出て、左のパネルが
/// 作成のボタンのタブの状態で読み込まれる。
/// </remarks>
public class PanelVisibilitySettings
{
    /// <summary>左のパネルの既定の幅</summary>
    public const double DefaultToolboxWidth = 200;

    /// <summary>右のプロパティパネルの既定の幅</summary>
    public const double DefaultPropertyPanelWidth = 560;

    /// <summary>左のツールボックスを表示するかどうか</summary>
    public bool IsToolboxVisible { get; set; } = true;

    /// <summary>右のプロパティパネルを表示するかどうか</summary>
    public bool IsPropertyPanelVisible { get; set; } = true;

    /// <summary>左のパネルで開いているタブの名前（知らない値は作成のボタンのタブとして読む）</summary>
    /// <remarks>列挙で持つと、知らない値が 1 つあるだけで設定ファイル全体が既定値に戻る。</remarks>
    public string? ToolboxTab { get; set; }

    /// <summary>左のパネルの幅（範囲の外の値は、画面が範囲に収めて使う）</summary>
    public double ToolboxWidth { get; set; } = DefaultToolboxWidth;

    /// <summary>右のプロパティパネルの幅（下限に満たない値は、画面が下限に収めて使う）</summary>
    public double PropertyPanelWidth { get; set; } = DefaultPropertyPanelWidth;
}

/// <summary>
/// GUI アプリ設定を JSON ファイル（%LOCALAPPDATA%\QuickER\gui-settings.json）へ保存・読込するストア。
/// GUI 全体の設定と UI 状態を 1 ファイルへ集約し、書き込みは Load → 該当セクションのみ変更 → Save の
/// read-modify-write で行う（他のセクションを消さないため）
/// </summary>
public class GuiAppSettingsStore : JsonSettingsStore<GuiAppSettings>
{
    /// <summary>既定の保存ファイル名</summary>
    public const string DefaultFileName = "gui-settings.json";

    /// <summary>既定の保存先（%LOCALAPPDATA%\QuickER）で設定ストアを生成する</summary>
    public GuiAppSettingsStore()
        : base(DefaultFileName) { }

    /// <summary>保存先フォルダを指定して設定ストアを生成する（テスト用）</summary>
    public GuiAppSettingsStore(string folder)
        : base(DefaultFileName, folder) { }

    /// <summary>
    /// 設定を読み直して 1 か所を変えて保存する（利用者の 1 操作を保存する用途。他の設定は消さない）
    /// </summary>
    /// <param name="change">読み直した設定へ当てる変更</param>
    /// <param name="failureReason">保存できなかった理由（表示用。保存できたときは空）</param>
    /// <returns>保存できたら <c>true</c></returns>
    /// <remarks>
    /// 保存できないのは 2 通り。書き込みの失敗（アクセス拒否・保存先フォルダの位置に同名のファイルがある等）と、
    /// 読めない既存ファイルを既定値で塗り潰さないためにストアが書かずに戻ったとき（<see cref="JsonSettingsStore{TSettings}.Save"/>
    /// の戻り値が <c>false</c>）。呼び出し側はどちらでも表示を元に戻して知らせ、表示と保存の食い違いを残さないこと。
    /// </remarks>
    public bool TryUpdate(Action<GuiAppSettings> change, out string failureReason)
    {
        if (TryUpdate(change, out _, out var failure))
        {
            failureReason = string.Empty;
            return true;
        }

        failureReason = failure?.Message ?? Strings.Settings_FileUnreadable;
        return false;
    }
}
