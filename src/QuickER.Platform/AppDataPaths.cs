namespace QuickER.Platform;

/// <summary>アプリ設定・作業状態と一時ファイルの置き場所の正本</summary>
public static class AppDataPaths
{
    /// <summary>置き場所のフォルダ名</summary>
    private const string FolderName = "QuickER";

    /// <summary>このプロセスの保存先</summary>
    private static readonly LocalRootSource Source = new();

    /// <summary>アプリ設定・作業状態の保存先（<c>%LOCALAPPDATA%\QuickER</c>）</summary>
    /// <remarks>
    /// ローミング（<c>%APPDATA%</c>）ではなくローカル（<c>%LOCALAPPDATA%</c>）を使う。ここに置くのは
    /// この PC に固有の作業状態（ウィンドウ状態・直近ファイル・自動保存・クラッシュログ）と DPAPI（CurrentUser）で
    /// 保護した秘密であり、ローミングプロファイルでドメイン内の他端末へ複製されると、復号できない秘密や
    /// 別端末のパスを運ぶことになるため（Windows のローミング指針どおり、機械固有のものはローカルへ置く）。
    /// </remarks>
    public static string LocalRoot => Source.Read();

    /// <summary>一時ファイル・一時フォルダの置き場所（<c>%TEMP%\QuickER</c>）</summary>
    public static string TempRoot => Path.Combine(Path.GetTempPath(), FolderName);

    /// <summary>このプロセスの <see cref="LocalRoot"/> を差し替える（テスト専用。最初に読む前に 1 回だけ呼べる）</summary>
    /// <remarks>
    /// 環境変数・設定・引数からは届かない。配布版で差し替えられると、保存した秘密を読む場所を外から選べる。
    /// </remarks>
    /// <param name="root">差し替える保存先</param>
    internal static void RedirectLocalRootForTests(string root) => Source.Redirect(root);

    /// <summary>保存先の値と、差し替えてよいかの状態</summary>
    /// <remarks>
    /// 自動保存と API キーは、保存先を静的なフィールドに控える。読んだ後の差し替えは控えた側に効かず、本物の保存先へ
    /// 書く口が黙って残るので、例外で断る。
    /// </remarks>
    internal sealed class LocalRootSource
    {
        private readonly Lock _gate = new();

        /// <summary>差し替えた保存先（差し替えていなければ null）</summary>
        private string? _replacement;

        /// <summary>保存先を読んだか</summary>
        private bool _wasRead;

        /// <summary>保存先を読む</summary>
        public string Read()
        {
            lock (_gate)
            {
                _wasRead = true;

                return _replacement
                    ?? Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        FolderName
                    );
            }
        }

        /// <summary>保存先を差し替える</summary>
        /// <param name="root">差し替える保存先</param>
        /// <exception cref="InvalidOperationException">既に読んだか、既に差し替えた</exception>
        public void Redirect(string root)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(root);

            lock (_gate)
            {
                if (_wasRead)
                {
                    throw new InvalidOperationException(
                        "The local data folder was already read, so it can no longer be redirected."
                    );
                }

                if (_replacement is not null)
                {
                    throw new InvalidOperationException(
                        "The local data folder was already redirected."
                    );
                }

                _replacement = root;
            }
        }
    }
}
