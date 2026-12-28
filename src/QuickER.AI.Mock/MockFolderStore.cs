using System.IO;
using System.Text;
using System.Text.Json;
using QuickER.AI.Mock.Resources;
using QuickER.Model;
using QuickER.Platform;

namespace QuickER.AI.Mock;

/// <summary>
/// 1 つのモックフォルダ（フラット構成: <c>mock.json</c>＋<c>*.html</c>＋<c>style.css</c>）への読み書きを担うストア。
/// 1 インスタンス = 1 フォルダで、マニフェストと各ファイルの整合を保ちながらライブ保存する
/// </summary>
/// <remarks>
/// 書き出しはすべて BOM なし UTF-8 で、<see cref="AtomicFile"/> 経由の原子的書き込み（途中で落ちても
/// 書き込み前か書き込み後の内容しか残らない）。変更は複製したマニフェストへ適用し、ファイルと
/// <c>mock.json</c> の書き込みが成功してから保持中のマニフェストへ反映する（書き込みに失敗した変更が
/// メモリだけに残って次の保存へ紛れ込まないため）。時刻は <see cref="Func{DateTimeOffset}"/> をコンストラクタ注入して
/// テスト可能にしている（改訂履歴のタイムスタンプに用いる）。
/// <para>
/// 変更する手はどれも <see cref="_gate"/> を持って直列に流す（AI のツールの保存と、画面のスレッドの設計書の記録が重なると、
/// 後から書いた側が先の変更を消すため）。ロックの中で行うのはファイルの読み書きと時計の読み取りだけで、通知はセッションが
/// ロックの外で発火する。画面の HTML と共有 CSS の読み取り（<see cref="GetScreenHtml"/>・<see cref="GetStylesheet"/>）も
/// 同じロックを通す（開いている間に別のスレッドが消す・置き換えると、どちらかが共有違反で失敗する）。
/// <see cref="Manifest"/> はメモリの写しを返すだけなので待たない。
/// </para>
/// <para>
/// 利用者が置いた同名のファイルは上書きしない。QuickER の物かどうかは、画面の HTML は <c>mock.json</c> の画面の一覧、
/// 共有 CSS は <see cref="MockManifest.StylesheetWritten"/> で決め、まだ QuickER の物でない名前へは置き換えない書き込みで作る
/// （<see cref="WriteFirst"/>）。
/// </para>
/// </remarks>
public sealed class MockFolderStore
{
    /// <summary>BOM なし UTF-8 エンコーディング（全書き出しで共用）</summary>
    private static readonly Encoding Utf8NoBom = TextEncodings.Utf8NoBomLenient;

    /// <summary>対象フォルダ</summary>
    private readonly string _folder;

    /// <summary>現在時刻の供給元（改訂履歴用・テスト差し替え可能）</summary>
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>変更する手を直列にするロック</summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 確定済みの状態（<c>mock.json</c> へ書き込めた内容）。確定後はその場で書き換えず、
    /// 変更は複製へ適用してから <see cref="Commit"/> で差し替える
    /// </summary>
    private volatile Confirmed _confirmed;

    /// <summary>確定済みのマニフェストと、その読み取り用の複製（最初に読まれたときに 1 回だけ作る）</summary>
    /// <remarks>2 つを 1 つの参照で差し替えるので、確定と重なった読み取りが古い複製を残すことが無い。</remarks>
    private sealed class Confirmed(MockManifest manifest)
    {
        private readonly Lazy<MockManifest> _snapshot = new(() => CloneManifest(manifest));

        /// <summary>確定済みのマニフェスト</summary>
        public MockManifest Manifest => manifest;

        /// <summary>読み取り用の複製</summary>
        public MockManifest Snapshot => _snapshot.Value;
    }

    /// <summary>
    /// 最初の書き込み（<see cref="WriteFirst"/>）がファイルを書いてから <c>mock.json</c> を書くまでの間に呼ぶ処理
    /// （テストが、その間のほかの書き手を再現するため。null なら何もしない）
    /// </summary>
    internal Action? BeforeFirstWriteCommit { get; set; }

    private MockFolderStore(string folder, MockManifest manifest, Func<DateTimeOffset> clock)
    {
        _folder = folder;
        _confirmed = new Confirmed(manifest);
        _clock = clock;
    }

    /// <summary>対象フォルダのフルパス</summary>
    public string Folder => _folder;

    /// <summary>現在のマニフェスト（読み取り用スナップショット）</summary>
    /// <remarks>
    /// 次の変更（画面・CSS の保存、画面の削除、スキーマの更新）までは同じインスタンスを返す
    /// （読むたびにスキーマ本文と全改訂を複製しないため）。読み取り専用として扱うこと。
    /// 書き換えても内部状態と <c>mock.json</c> には影響しないが、同じインスタンスを受け取った
    /// 他の読み手にはその書き換えが見える。
    /// </remarks>
    public MockManifest Manifest => _confirmed.Snapshot;

    /// <summary>指定フォルダがモックフォルダ（<c>mock.json</c> を持つ）かどうかを返す</summary>
    public static bool IsMockFolder(string folder) =>
        File.Exists(Path.Combine(folder, MockManifest.ManifestFileName));

    /// <summary>
    /// 新規モックフォルダを作成し、初期マニフェストを書き出してストアを返す。
    /// 既に <c>mock.json</c> が存在する場合は <see cref="InvalidOperationException"/>
    /// </summary>
    /// <param name="folder">作成先フォルダ</param>
    /// <param name="title">モックの表題</param>
    /// <param name="sourceSchema">元になった ER スキーマ記述テキスト</param>
    /// <param name="clock">現在時刻の供給元（省略時は <see cref="DateTimeOffset.Now"/>）</param>
    public static MockFolderStore CreateNew(
        string folder,
        string title,
        string sourceSchema,
        Func<DateTimeOffset>? clock = null
    ) => CreateNew(folder, title, sourceSchema, clock, beforeManifestWrite: null);

    /// <summary>
    /// <see cref="CreateNew(string, string, string, Func{DateTimeOffset}?)"/> の本体。存在の確認と
    /// <c>mock.json</c> の書き込みの間に処理を差し込めるようにしたもの（テストが別のプロセスの作成を再現するため）
    /// </summary>
    /// <param name="folder">作成先フォルダ</param>
    /// <param name="title">モックの表題</param>
    /// <param name="sourceSchema">元になった ER スキーマ記述テキスト</param>
    /// <param name="clock">現在時刻の供給元（null なら <see cref="DateTimeOffset.Now"/>）</param>
    /// <param name="beforeManifestWrite"><c>mock.json</c> を書く直前に呼ぶ処理（null なら何もしない）</param>
    internal static MockFolderStore CreateNew(
        string folder,
        string title,
        string sourceSchema,
        Func<DateTimeOffset>? clock,
        Action? beforeManifestWrite
    )
    {
        var manifestPath = Path.Combine(folder, MockManifest.ManifestFileName);

        if (File.Exists(manifestPath))
        {
            throw AlreadyExists(folder);
        }

        Directory.CreateDirectory(folder);

        var manifest = new MockManifest
        {
            Version = MockManifest.CurrentVersion,
            Title = title ?? string.Empty,
            SourceSchema = sourceSchema ?? string.Empty,
            StylesheetWritten = false,
        };

        beforeManifestWrite?.Invoke();

        // 置き換えない書き込みで作る。存在の確認と書き込みの間に別のプロセスが作った mock.json を上書きしない
        try
        {
            AtomicFile.CreateText(
                manifestPath,
                JsonSerializer.Serialize(manifest, MockManifest.SerializerOptions),
                Utf8NoBom
            );
        }
        catch (IOException) when (File.Exists(manifestPath))
        {
            throw AlreadyExists(folder);
        }

        return new MockFolderStore(folder, manifest, clock ?? (() => DateTimeOffset.Now));
    }

    /// <summary>作成先に mock.json が既にあることを伝える例外</summary>
    private static InvalidOperationException AlreadyExists(string folder) =>
        new(
            string.Format(
                Strings.Mock_FolderAlreadyExistsFormat,
                MockManifest.ManifestFileName,
                folder
            )
        );

    /// <summary>
    /// 既存のモックフォルダを開く。<c>mock.json</c> 不在・JSON 破損・新フォーマット（Version 超過）・
    /// 画面ファイル名の不正（手編集による <c>".."</c> やパス区切りの混入等）・同じ画面ファイルの重複（大文字小文字を無視）は
    /// 呼び出し側でユーザー提示できる明確なメッセージ（UI 言語に追従）の例外を投げる。
    /// 手編集で入り得る <c>null</c> は、文字列なら空文字へ補い、リストの要素そのものが <c>null</c> なら
    /// 黙って捨てる（要素は何の情報も持たないため。図ファイルの読み込みと同じ扱い）。
    /// 画面の <c>entities</c> は保存の経路と同じ <see cref="NormalizeEntities"/> に通して直す（断らない・警告しない）
    /// </summary>
    /// <param name="folder">開くフォルダ</param>
    /// <param name="clock">現在時刻の供給元（省略時は <see cref="DateTimeOffset.Now"/>）</param>
    public static MockFolderStore Open(string folder, Func<DateTimeOffset>? clock = null)
    {
        var manifestPath = Path.Combine(folder, MockManifest.ManifestFileName);

        if (!File.Exists(manifestPath))
        {
            throw new InvalidOperationException(
                string.Format(
                    Strings.Mock_FolderNotMockFormat,
                    MockManifest.ManifestFileName,
                    folder
                )
            );
        }

        MockManifest? manifest;

        try
        {
            var json = File.ReadAllText(manifestPath);
            manifest = JsonSerializer.Deserialize<MockManifest>(
                json,
                MockManifest.SerializerOptions
            );
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                string.Format(
                    Strings.Mock_ManifestParseFailedFormat,
                    MockManifest.ManifestFileName,
                    ex.Message
                ),
                ex
            );
        }

        if (manifest is null)
        {
            throw new InvalidOperationException(
                string.Format(
                    Strings.Mock_ManifestEmptyFormat,
                    MockManifest.ManifestFileName,
                    folder
                )
            );
        }

        if (manifest.Version > MockManifest.CurrentVersion)
        {
            throw new InvalidOperationException(
                string.Format(
                    Strings.Mock_ManifestNewerFormat,
                    manifest.Version,
                    MockManifest.CurrentVersion,
                    folder
                )
            );
        }

        // null 耐性: 古い/部分的な JSON・手編集の null を、後段が前提にする形へ整える
        NormalizeLoaded(manifest);

        // 画面ファイル名は保存経路（SaveScreen/RemoveScreen/GetScreenHtml）と同じ規則で読み込み時にも検証し、
        // ".." やパス区切りを含む不正な名前は破損として開いた時点で拒否する
        // （後段のエクスポートが GetScreenHtml 経由の未処理例外で落ちる形にしないため）。
        // 同じ画面（ファイル名が大文字小文字を無視して一致）が 2 回あるものも破損として拒否する。ストアは画面を
        // この比較で同定するので、開くと保存は先頭だけを更新し、削除は両方を消す。どちらを残すかは決められない
        var screenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var screen in manifest.Screens)
        {
            try
            {
                ValidateScreenFileName(screen.File);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException(
                    string.Format(
                        Strings.Mock_ManifestInvalidScreenFileFormat,
                        MockManifest.ManifestFileName,
                        ex.Message
                    ),
                    ex
                );
            }

            if (!screenFiles.Add(screen.File))
            {
                throw new InvalidOperationException(
                    string.Format(
                        Strings.Mock_ManifestDuplicateScreenFileFormat,
                        MockManifest.ManifestFileName,
                        screen.File
                    )
                );
            }
        }

        // 記録の無い mock.json（この記録を持たない版が作った物）では、開いた時点である共有 CSS をモックの物とみなす。
        // 断ると、共有 CSS を直せなくなる
        manifest.StylesheetWritten ??= File.Exists(
            Path.Combine(folder, MockManifest.StylesheetFileName)
        );

        return new MockFolderStore(folder, manifest, clock ?? (() => DateTimeOffset.Now));
    }

    /// <summary>
    /// 画面 HTML を書き出し、マニフェストの画面・遷移・改訂を更新して保存する
    /// </summary>
    /// <remarks>
    /// 検証エラーの例外文言は<b>英語で固定</b>する。<c>save_screen</c> ツールの失敗結果として
    /// そのまま AI へ返る機械向けメッセージであり、UI 表示文言ではないため（言語方針＝機械向け診断は英語固定）。
    /// </remarks>
    /// <param name="file">画面ファイル名（フォルダ直下・<c>.html</c>・パス区切りや <c>".."</c> 不可）</param>
    /// <param name="name">画面の表示名（空は拒否）</param>
    /// <param name="description">
    /// 画面の役割説明。<c>null</c>＝既存の説明を維持（新しい画面は空）・空文字＝消去
    /// </param>
    /// <param name="html">画面 HTML 全体（空・<c>&lt;html</c> を含まない場合は拒否）</param>
    /// <param name="transitions">この画面を起点とする遷移（既存の同起点遷移を差し替える）</param>
    /// <param name="revisionNote">改訂メモ</param>
    /// <param name="entities">
    /// この画面が扱うエンティティと CRUD 操作の宣言。<c>null</c>＝既存宣言を維持・空リスト＝宣言を消去・
    /// 非空＝正規化して全置換（transitions の毎回全置換とは意図的に非対称。付け忘れで宣言が剝がれるのを防ぐ）
    /// </param>
    /// <returns>機械検証の警告一覧（保存は拒否しない）</returns>
    /// <exception cref="ArgumentException">引数の値を断る（ファイル名・表示名・HTML）</exception>
    /// <exception cref="InvalidOperationException">一覧に無い同名のファイルが、保存する内容と違う（利用者の物を上書きしない）</exception>
    public IReadOnlyList<string> SaveScreen(
        string file,
        string name,
        string? description,
        string html,
        IReadOnlyList<MockTransition> transitions,
        string revisionNote,
        IReadOnlyList<MockScreenEntity>? entities = null
    )
    {
        ValidateScreenFileName(file);

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "name is empty. Provide the display name of the screen.",
                nameof(name)
            );
        }

        if (string.IsNullOrWhiteSpace(html))
        {
            throw new ArgumentException(
                "html is empty. Provide the complete HTML document.",
                nameof(html)
            );
        }

        if (!html.Contains("<html", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "html is not a complete HTML document. Provide a single self-contained HTML document that includes <html>.",
                nameof(html)
            );
        }

        var normalizedTransitions = transitions ?? Array.Empty<MockTransition>();

        MockManifest saved;

        lock (_gate)
        {
            saved = SaveScreenCore(
                file,
                name,
                description,
                html,
                normalizedTransitions,
                revisionNote,
                entities
            );
        }

        // 検証は警告を作るだけなので、ロックの外で行う（ほかの画面は 1 つずつロックを取って読む）。
        // 他の画面が宣言した遷移の To も「予告済み」のリンク先として渡す（保存後のマニフェスト＝
        // いま保存した画面自身の遷移を含む）。既知の画面の集合へは混ぜない＝「宣言と実装の乖離」の
        // 検査は実在する画面だけを見る
        return
        [
            .. MockContentValidator.ValidateScreen(
                file,
                html,
                normalizedTransitions,
                CollectKnownScreenFiles(saved),
                saved.Transitions.Select(t => t.To).ToList()
            ),
            .. MockContentValidator.DetectScriptNameCollisions(
                file,
                saved.Screens.Select(screen => (screen.File, ReadForValidation(screen.File)))
            ),
        ];
    }

    /// <summary>検証のために画面 HTML を読む（無い・読めないなら空＝保存は済んでいるので、警告を作れないだけで失敗にしない）</summary>
    private string ReadForValidation(string file)
    {
        try
        {
            return GetScreenHtml(file) ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    /// <summary><see cref="SaveScreen"/> の本体（引数の検査の後・ロックの中）。確定したマニフェストを返す</summary>
    private MockManifest SaveScreenCore(
        string file,
        string name,
        string? description,
        string html,
        IReadOnlyList<MockTransition> transitions,
        string revisionNote,
        IReadOnlyList<MockScreenEntity>? entities
    )
    {
        // 変更は複製へ適用し、ファイルの書き込みが成功してから確定する
        var next = CloneManifest(_confirmed.Manifest);

        // 画面を upsert（ファイル名一致・大文字小文字無視）
        var existing = next.Screens.FirstOrDefault(s =>
            string.Equals(s.File, file, StringComparison.OrdinalIgnoreCase)
        );

        if (existing is null)
        {
            var added = new MockScreen
            {
                File = file,
                Name = name,
                Description = description ?? string.Empty,
            };
            // 新規画面は entities 省略（null）なら宣言なし・指定ありなら正規化して設定する
            added.Entities = ResolveEntities(added.Entities, entities);
            next.Screens.Add(added);
        }
        else
        {
            existing.File = file;
            existing.Name = name;
            // null=既存維持・空文字=消去（entities と同じ。付け忘れで説明が消えるのを防ぐ）
            existing.Description = description ?? existing.Description;
            // upsert 意味論: null=既存維持・空=消去・非空=正規化して全置換
            existing.Entities = ResolveEntities(existing.Entities, entities);
        }

        // この画面を起点（From）とする遷移を差し替える
        next.Transitions.RemoveAll(t =>
            string.Equals(t.From, file, StringComparison.OrdinalIgnoreCase)
        );
        next.Transitions.AddRange(
            transitions.Select(t => new MockTransition
            {
                From = string.IsNullOrWhiteSpace(t.From) ? file : t.From,
                To = t.To,
                Trigger = t.Trigger,
            })
        );

        AppendRevision(
            next,
            string.IsNullOrWhiteSpace(revisionNote) ? $"Saved screen '{file}'." : revisionNote
        );

        // HTML→mock.json の順に書き出す。HTML だけ書けて mock.json で失敗した場合、mock.json と
        // メモリは変更前のまま一致する。新しい画面なら書いた HTML を消し（WriteFirst）、既存の画面なら
        // 「HTML は新しい内容・名前・遷移・改訂は前のまま」の食い違いが残って、次の save_screen で解消する
        if (existing is null)
        {
            WriteFirst(
                file,
                html,
                next,
                $"A file named '{file}' already exists in the mock folder and is not a screen of this mock. "
                    + "It was not overwritten because it may belong to the user. Save the screen under a different file name."
            );
        }
        else
        {
            WriteOwned(file, html, next);
        }

        return next;
    }

    /// <summary>
    /// 画面を削除する。HTML 削除・画面除去・その画面が From/To の遷移除去・改訂追記・保存を行う
    /// </summary>
    /// <param name="file">削除する画面ファイル名</param>
    public void RemoveScreen(string file)
    {
        ValidateScreenFileName(file);

        lock (_gate)
        {
            RemoveScreenCore(file);
        }
    }

    /// <summary><see cref="RemoveScreen"/> の本体（引数の検査の後・ロックの中）</summary>
    private void RemoveScreenCore(string file)
    {
        var existing = _confirmed.Manifest.Screens.FirstOrDefault(s =>
            string.Equals(s.File, file, StringComparison.OrdinalIgnoreCase)
        );

        if (existing is null)
        {
            // 機械向けの文言（呼び出し側が捕まえて画面一覧つきの結果へ差し替える）なので英語で固定する
            throw new InvalidOperationException($"The screen was not found: {file}");
        }

        // HTML を先に消す。mock.json の書き込みが失敗しても、宣言だけ残った画面へ remove を
        // やり直せば（HTML が無ければ削除を飛ばして）自己回復する。逆の順序だと HTML の削除に
        // 失敗したときに宣言の無い HTML が残り、やり直しは「見つからない」になる。
        var path = Path.Combine(_folder, file);

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var next = CloneManifest(_confirmed.Manifest);

        next.Screens.RemoveAll(s =>
            string.Equals(s.File, file, StringComparison.OrdinalIgnoreCase)
        );

        // 起点・終点いずれかがこの画面である遷移を除去する
        next.Transitions.RemoveAll(t =>
            string.Equals(t.From, file, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.To, file, StringComparison.OrdinalIgnoreCase)
        );

        AppendRevision(next, $"Removed screen '{file}'.");
        Commit(next);
    }

    /// <summary>共有 CSS（<c>style.css</c>）を書き出し、改訂追記・保存する</summary>
    /// <remarks>例外の文言は <see cref="SaveScreen"/> と同じく英語で固定する（ツールの失敗結果として AI へ返る）。</remarks>
    /// <param name="css">CSS 全体（空・空白だけは拒否）</param>
    /// <param name="revisionNote">改訂メモ</param>
    /// <returns>機械検証の警告一覧（保存は拒否しない）</returns>
    /// <exception cref="ArgumentException">CSS が空</exception>
    /// <exception cref="InvalidOperationException">QuickER が書いていない <c>style.css</c> が、保存する内容と違う（利用者の物を上書きしない）</exception>
    public IReadOnlyList<string> SaveStylesheet(string css, string revisionNote)
    {
        if (string.IsNullOrWhiteSpace(css))
        {
            throw new ArgumentException(
                "css is empty. Provide the entire CSS content.",
                nameof(css)
            );
        }

        lock (_gate)
        {
            var next = CloneManifest(_confirmed.Manifest);
            AppendRevision(
                next,
                string.IsNullOrWhiteSpace(revisionNote) ? "Saved shared stylesheet." : revisionNote
            );

            // CSS→mock.json の順。最初の保存が mock.json で失敗したら書いた CSS を消し（WriteFirst）、
            // 2 回目からは新しい CSS が残って、次の save_stylesheet で解消する
            if (next.StylesheetWritten == true)
            {
                WriteOwned(MockManifest.StylesheetFileName, css, next);
            }
            else
            {
                next.StylesheetWritten = true;
                WriteFirst(
                    MockManifest.StylesheetFileName,
                    css,
                    next,
                    $"'{MockManifest.StylesheetFileName}' already exists in the mock folder but was not saved by this tool. "
                        + "It was not overwritten because it may belong to the user. "
                        + $"Read it with {MockFolderDesignTools.GetStylesheetToolName}; to replace it, the user has to move or rename the file first."
                );
            }
        }

        return MockContentValidator.ValidateStylesheet(css);
    }

    /// <summary>既に QuickER の物のファイルを書き換え、変更を確定する（ロックの中で呼ぶ）</summary>
    private void WriteOwned(string fileName, string content, MockManifest next)
    {
        Directory.CreateDirectory(_folder);
        AtomicFile.WriteAllText(Path.Combine(_folder, fileName), content, Utf8NoBom);
        Commit(next);
    }

    /// <summary>
    /// まだ QuickER の物でない名前のファイルを、置き換えずに作って変更を確定する（ロックの中で呼ぶ）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 先に有無を見て分けず、置き換えない書き込みの失敗で見分ける（見てから書くまでの間に利用者が置いた物も上書きしない）。
    /// 同名のファイルの中身が書く内容と同じなら、失う物が無いので書かずに通す。
    /// </para>
    /// <para>
    /// <c>mock.json</c> で失敗したら、作ったファイルを消す（残すと、次の保存が自分の残り物を利用者の物と見て断る）。
    /// 消すのは、この呼び出しが作り、中身が書いたままのときだけ。
    /// </para>
    /// </remarks>
    /// <param name="fileName">フォルダ直下のファイル名</param>
    /// <param name="content">書く内容</param>
    /// <param name="next">確定する変更</param>
    /// <param name="refusal">利用者の物があったときの例外の文言（英語）</param>
    private void WriteFirst(string fileName, string content, MockManifest next, string refusal)
    {
        var path = Path.Combine(_folder, fileName);
        var created = false;
        Directory.CreateDirectory(_folder);

        try
        {
            AtomicFile.CreateText(path, content, Utf8NoBom);
            created = true;
        }
        catch (IOException) when (File.Exists(path))
        {
            if (!HasContent(path, content))
            {
                throw new InvalidOperationException(refusal);
            }
        }

        try
        {
            BeforeFirstWriteCommit?.Invoke();
            Commit(next);
        }
        catch
        {
            if (created)
            {
                DeleteIfUnchanged(path, content);
            }

            throw;
        }
    }

    /// <summary>ファイルの中身が、この内容を書いたときのバイト列と同じか</summary>
    private static bool HasContent(string path, string content) =>
        AtomicFile.ReadAllBytes(path).AsSpan().SequenceEqual(Utf8NoBom.GetBytes(content));

    /// <summary>中身が書いたままのときだけ消す（消せなくても、元の失敗を隠さない）</summary>
    private static void DeleteIfUnchanged(string path, string content)
    {
        try
        {
            if (HasContent(path, content))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 残っても、同じ内容の保存は通る。違う内容の保存は利用者の物と見て断る（上書きしない側）
        }
    }

    /// <summary>画面 HTML を読む（未存在なら null）</summary>
    /// <param name="file">画面ファイル名</param>
    public string? GetScreenHtml(string file)
    {
        ValidateScreenFileName(file);

        var path = Path.Combine(_folder, file);

        lock (_gate)
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }

    /// <summary>共有 CSS が存在するか</summary>
    public bool HasStylesheet =>
        File.Exists(Path.Combine(_folder, MockManifest.StylesheetFileName));

    /// <summary>共有 CSS を読む（未存在なら null）</summary>
    public string? GetStylesheet()
    {
        var path = Path.Combine(_folder, MockManifest.StylesheetFileName);

        lock (_gate)
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }

    /// <summary>会話で作った物（画面か共有 CSS）がフォルダにあるか</summary>
    public bool HasSavedContent => _confirmed.Manifest.Screens.Count > 0 || HasStylesheet;

    /// <summary>再開時などに、スキーマスナップショットを現在図の内容へ更新して保存する</summary>
    /// <param name="schema">最新の ER スキーマ記述テキスト</param>
    public void UpdateSourceSchema(string schema)
    {
        lock (_gate)
        {
            var next = CloneManifest(_confirmed.Manifest);
            next.SourceSchema = schema ?? string.Empty;
            Commit(next);
        }
    }

    /// <summary>書いた設計書の内容のハッシュを記録する（改訂履歴には積まない）</summary>
    /// <param name="hash">ハッシュ（<see cref="MockDesignDocFile"/> が作る）</param>
    internal void RecordDesignDoc(string hash)
    {
        lock (_gate)
        {
            if (string.Equals(_confirmed.Manifest.DesignDocHash, hash, StringComparison.Ordinal))
            {
                return;
            }

            var next = CloneManifest(_confirmed.Manifest);
            next.DesignDocHash = hash;
            Commit(next);
        }
    }

    /// <summary>フォルダ内の実 HTML ファイル ∪ マニフェスト宣言画面を既知画面集合として集める</summary>
    private IReadOnlyCollection<string> CollectKnownScreenFiles(MockManifest manifest)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(_folder))
        {
            foreach (var path in Directory.EnumerateFiles(_folder, "*.html"))
            {
                known.Add(Path.GetFileName(path));
            }
        }

        foreach (var screen in manifest.Screens)
        {
            if (!string.IsNullOrWhiteSpace(screen.File))
            {
                known.Add(screen.File);
            }
        }

        return known;
    }

    /// <summary>
    /// upsert 意味論に従って画面の entities を解決する。
    /// <paramref name="incoming"/> が <c>null</c> なら現状（<paramref name="current"/>）を維持し、
    /// 空なら消去（<c>null</c>）・非空なら正規化した結果で置換する（全置換で空になる場合も <c>null</c>）
    /// </summary>
    /// <param name="current">画面が現在保持している宣言</param>
    /// <param name="incoming">保存呼び出しで渡された宣言（null＝未指定）</param>
    private static List<MockScreenEntity>? ResolveEntities(
        List<MockScreenEntity>? current,
        IReadOnlyList<MockScreenEntity>? incoming
    )
    {
        if (incoming is null)
        {
            return current;
        }

        var normalized = NormalizeEntities(incoming).Entities;

        // 宣言が無くなった（消去・全破棄）ときは null で保持し、mock.json に entities キーを残さない
        return normalized.Count == 0 ? null : normalized.ToList();
    }

    /// <summary>
    /// CRUD 操作文字列を正規化する。大文字化し、C/R/U/D 以外を除去・重複除去して C→R→U→D の正順へ並べ替える
    /// </summary>
    /// <param name="operations">生の操作文字列（例 <c>"urc"</c>・<c>"CRUDX"</c>）</param>
    /// <returns>正規化済み文字列（例 <c>"CRU"</c>）。有効文字が無ければ空文字</returns>
    public static string NormalizeOperations(string? operations)
    {
        if (string.IsNullOrEmpty(operations))
        {
            return string.Empty;
        }

        // 正順の並び。含まれるかを固定順で走査するため位置索引として使う
        const string order = "CRUD";
        var present = new bool[order.Length];

        foreach (var ch in operations)
        {
            var index = order.IndexOf(char.ToUpperInvariant(ch));

            if (index >= 0)
            {
                present[index] = true;
            }
        }

        var builder = new StringBuilder(order.Length);

        for (var i = 0; i < order.Length; i++)
        {
            if (present[i])
            {
                builder.Append(order[i]);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// エンティティ宣言一覧を正規化する。各エントリの名前を Trim し、名前が空のものは黙って除外する。
    /// 同じ名前（<see cref="SchemaNames"/> の規則＝大文字小文字だけの違いを含む）のエントリは、操作の和で 1 つにまとめ
    /// （綴りと位置は初出）、その名前を <see cref="MockScreenEntityNormalization.MergedNames"/> に残す。
    /// 操作は <see cref="NormalizeOperations"/> で正規化し、まとめた後に操作が空のエントリは破棄して、
    /// その名前を <see cref="MockScreenEntityNormalization.DiscardedNames"/> に残す
    /// </summary>
    /// <remarks>
    /// 保存の経路（<see cref="SaveScreen"/>）と、手で書いた <c>mock.json</c> の読み込み（<see cref="Open"/>）が同じ規則を共有する。
    /// 同じ名前が 2 つあると、設計書の CRUD 表は 1 列にまとめて先頭の操作だけを出し、再開のプロンプトには 2 回出る。
    /// どちらの操作も利用者の申告なので、片方を捨てずに和を取る。
    /// </remarks>
    /// <param name="entities">正規化対象の宣言一覧（null は空として扱う）</param>
    /// <returns>正規化済みの宣言一覧と、操作が空で破棄された名前・まとめた名前の一覧</returns>
    public static MockScreenEntityNormalization NormalizeEntities(
        IReadOnlyList<MockScreenEntity>? entities
    )
    {
        // 初出順の名前ごとに、生の操作を連結して持つ（和は最後に NormalizeOperations でとる）
        var groups = new List<(string Name, StringBuilder Operations, int Count)>();
        var indexByName = new Dictionary<string, int>(SchemaNames.Comparer);

        foreach (var entity in entities ?? [])
        {
            var entityName = entity?.Name?.Trim() ?? string.Empty;

            // 名前が無いものは同定できないため黙って除外する（壊れた要素の警告は呼び出し側の責務）
            if (string.IsNullOrEmpty(entityName))
            {
                continue;
            }

            if (indexByName.TryGetValue(entityName, out var index))
            {
                var group = groups[index];
                group.Operations.Append(entity!.Operations);
                groups[index] = (group.Name, group.Operations, group.Count + 1);
                continue;
            }

            indexByName[entityName] = groups.Count;
            groups.Add((entityName, new StringBuilder(entity!.Operations), 1));
        }

        var normalized = new List<MockScreenEntity>();
        var discarded = new List<string>();
        var merged = new List<string>();

        foreach (var (name, rawOperations, count) in groups)
        {
            if (count > 1)
            {
                merged.Add(name);
            }

            var operations = NormalizeOperations(rawOperations.ToString());

            // 有効な CRUD 文字が 1 つも無いエントリは破棄して名前を控える（警告用）
            if (operations.Length == 0)
            {
                discarded.Add(name);
                continue;
            }

            normalized.Add(new MockScreenEntity { Name = name, Operations = operations });
        }

        return new MockScreenEntityNormalization(normalized, discarded, merged);
    }

    /// <summary>改訂履歴へ 1 件追記する</summary>
    private void AppendRevision(MockManifest target, string note)
    {
        target.Revisions.Add(
            new MockRevision { Timestamp = _clock(), Note = note ?? string.Empty }
        );
    }

    /// <summary>
    /// 変更を適用した複製を <c>mock.json</c> へ書き出し、成功したときだけ保持中のマニフェストを差し替える
    /// （書き込みが例外で終われば、保持中のマニフェストと読み取り用の複製は変更前のまま）。ロックの中で呼ぶ
    /// </summary>
    private void Commit(MockManifest next)
    {
        WriteManifest(_folder, next);
        _confirmed = new Confirmed(next);
    }

    /// <summary>マニフェストを <c>mock.json</c> へ BOM なし UTF-8 で原子的に書き出す</summary>
    private static void WriteManifest(string folder, MockManifest manifest)
    {
        var json = JsonSerializer.Serialize(manifest, MockManifest.SerializerOptions);
        AtomicFile.WriteAllText(
            Path.Combine(folder, MockManifest.ManifestFileName),
            json,
            Utf8NoBom
        );
    }

    /// <summary>
    /// 読み込んだマニフェストの <c>null</c> を整える。リストの <c>null</c> は空リストへ、リストの要素の
    /// <c>null</c> は除去、文字列の <c>null</c> は空文字へ（JSON の <c>null</c> は宣言上 NULL 非許容の
    /// プロパティにも入るため、後段の文字列処理が NRE にならないよう読み込み時に補う）
    /// </summary>
    private static void NormalizeLoaded(MockManifest manifest)
    {
        manifest.Title ??= string.Empty;
        manifest.SourceSchema ??= string.Empty;
        manifest.Screens = (manifest.Screens ?? new List<MockScreen>())
            .Where(s => s is not null)
            .ToList();
        manifest.Transitions = (manifest.Transitions ?? new List<MockTransition>())
            .Where(t => t is not null)
            .ToList();
        manifest.Revisions = (manifest.Revisions ?? new List<MockRevision>())
            .Where(r => r is not null)
            .ToList();

        foreach (var screen in manifest.Screens)
        {
            screen.File ??= string.Empty;
            screen.Name ??= string.Empty;
            screen.Description ??= string.Empty;

            // 宣言は保存の経路と同じ正規化に通す（断らずに直す。宣言の意味は正規化した後の形で決まる）。
            // 何も残らなければ、保存の経路と同じく宣言なし（null）にする。Open は書かないので、mock.json は次の保存で直る
            if (screen.Entities is not null)
            {
                var entities = NormalizeEntities(screen.Entities).Entities;
                screen.Entities = entities.Count == 0 ? null : entities.ToList();
            }
        }

        foreach (var transition in manifest.Transitions)
        {
            transition.From ??= string.Empty;
            transition.To ??= string.Empty;
            transition.Trigger ??= string.Empty;
        }

        foreach (var revision in manifest.Revisions)
        {
            revision.Note ??= string.Empty;
        }
    }

    /// <summary>マニフェストのスナップショット複製を JSON ラウンドトリップで作る</summary>
    private static MockManifest CloneManifest(MockManifest source)
    {
        var json = JsonSerializer.Serialize(source, MockManifest.SerializerOptions);

        return JsonSerializer.Deserialize<MockManifest>(json, MockManifest.SerializerOptions)
            ?? new MockManifest();
    }

    /// <summary>画面ファイル名の妥当性を検証する（<see cref="CheckScreenFileName"/> が断る名前は例外）</summary>
    /// <exception cref="ArgumentException">断る名前（文言は <see cref="CheckScreenFileName"/>）</exception>
    private static void ValidateScreenFileName(string file)
    {
        if (CheckScreenFileName(file) is { } reason)
        {
            throw new ArgumentException(reason, nameof(file));
        }
    }

    /// <summary>
    /// 画面ファイル名を断る理由を返す（フォルダ直下の 1 区間の名前＝<see cref="PathSegments.CheckSegment"/>・<c>.html</c>。断らないなら <c>null</c>）
    /// </summary>
    /// <remarks>
    /// 保存・削除・読み取り・マニフェストの読み込みと、マニフェストの画面を読む API キー方式の素材読み
    /// （<see cref="ApiKeyMockProjectAgent"/>）が共有する。文言はツール結果として AI へ返る機械向けメッセージのため英語で固定する。
    /// </remarks>
    /// <param name="file">画面ファイル名</param>
    internal static string? CheckScreenFileName(string? file)
    {
        if (string.IsNullOrWhiteSpace(file))
        {
            return "The screen file name is empty.";
        }

        // 1 区間の名前の判定の正本（パス区切り・'.' と '..'・使えない文字・先頭と末尾の空白・'~'・予約名・長さ）
        if (PathSegments.CheckSegment(file) is { } violation)
        {
            return $"The screen file name is invalid ({PathSegments.Describe(violation, System.Globalization.CultureInfo.InvariantCulture)}): {file}";
        }

        if (!file.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            return $"The screen file name must end with .html: {file}";
        }

        return null;
    }
}

/// <summary>
/// <see cref="MockFolderStore.NormalizeEntities"/> の結果。正規化済みの宣言一覧と、
/// 操作が空で破棄された名前・同じ名前を 1 つにまとめた名前の一覧（警告文言の材料）を持つ
/// </summary>
/// <param name="Entities">正規化済みのエンティティ宣言一覧</param>
/// <param name="DiscardedNames">正規化で操作が空になり破棄されたエンティティ名の一覧</param>
/// <param name="MergedNames">2 回以上宣言され、操作の和で 1 つにまとめたエンティティ名の一覧（綴りは初出）</param>
public sealed record MockScreenEntityNormalization(
    IReadOnlyList<MockScreenEntity> Entities,
    IReadOnlyList<string> DiscardedNames,
    IReadOnlyList<string> MergedNames
);
