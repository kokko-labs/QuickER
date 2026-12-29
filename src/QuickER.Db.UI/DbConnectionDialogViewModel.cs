using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.Db.UI.Resources;
using QuickER.Gui.Abstractions;
using QuickER.Gui.Common;
using QuickER.Provider;
using QuickER.Provider.Sqlite;

namespace QuickER.Db.UI;

/// <summary>接続ダイアログの用途（DBMS 選択の可否が変わる）</summary>
public enum DbConnectionDialogMode
{
    /// <summary>データベースから取込（DBMS を選択できる）</summary>
    Import,

    /// <summary>データベースと同期（DBMS は図の方言に固定する）</summary>
    Sync,
}

/// <summary>DB 接続ダイアログの ViewModel（多 DBMS 共通・条件表示）</summary>
/// <remarks>接続プロファイルの保存・選択・削除に対応する。方言固有フィールドは Visibility で切り替える。</remarks>
public partial class DbConnectionDialogViewModel : ObservableObject
{
    /// <summary>登録済みプロバイダのレジストリ（DBMS 選択肢・接続文字列組立に用いる）</summary>
    private readonly DatabaseProviderRegistry _providers;

    /// <summary>接続プロファイルの保存ストア</summary>
    private readonly SqlConnectionProfileStore _store;

    /// <summary>確認ダイアログの表示先（テストではスタブへ差し替える）</summary>
    private readonly IDialogService _dialogs;

    /// <summary>ファイル選択ダイアログの表示先（SQLite のファイルパス参照に用いる。テストではスタブへ差し替える）</summary>
    private readonly IFileDialogService _files;

    /// <summary>DBMS 選択肢（登録済み全プロバイダ）</summary>
    public ObservableCollection<IDatabaseProvider> Providers { get; } = new();

    /// <summary>選択中のプロバイダ（現在の方言）</summary>
    [ObservableProperty]
    private IDatabaseProvider _selectedProvider = null!;

    /// <summary>ダイアログの用途（Sync のとき DBMS 選択を無効化する）</summary>
    [ObservableProperty]
    private DbConnectionDialogMode _mode = DbConnectionDialogMode.Import;

    /// <summary>ホスト（サーバー名）</summary>
    [ObservableProperty]
    private string _host = "localhost";

    /// <summary>ポート（空欄は方言既定）。入力テキストと同期する</summary>
    [ObservableProperty]
    private string _port = string.Empty;

    /// <summary>データベース名</summary>
    [ObservableProperty]
    private string _database = string.Empty;

    /// <summary>選択中の認証方式</summary>
    [ObservableProperty]
    private DbAuthMode _authMode = DbAuthMode.Windows;

    /// <summary>ユーザー名</summary>
    [ObservableProperty]
    private string _userId = string.Empty;

    /// <summary>パスワード</summary>
    [ObservableProperty]
    private string _password = string.Empty;

    /// <summary>サーバー証明書を信頼するかどうか（SQL Server 固有）</summary>
    [ObservableProperty]
    private bool _trustServerCertificate = true;

    /// <summary>TLS（通信路の暗号化）の要求水準（PostgreSQL / MySQL 固有）</summary>
    /// <remarks>
    /// 初期値は <see cref="DbSslMode.Unspecified"/>＝接続文字列へキーワードを載せずドライバ既定に委ねる
    /// （この設定を追加する前と同じ接続になる）。
    /// </remarks>
    [ObservableProperty]
    private DbSslMode _sslMode = DbSslMode.Unspecified;

    /// <summary>コマンド実行タイムアウト（秒。<c>0</c> は無制限）。入力テキストと同期する</summary>
    /// <remarks>
    /// スキーマ取込・スキーマ同期の各 SQL に適用する（接続確立までの時間とは別物）。
    /// <see cref="Port"/> と同じく入力テキストのまま保持し、解析は
    /// <see cref="ParseCommandTimeout"/> が行う——<c>int</c> へ直接バインドすると空欄・非数値が
    /// 型変換の失敗でソースへ届かず、直前の有効値が残ったまま確定時の検証を素通りするため
    /// （画面の表示と実際に使う値が食い違う）。
    /// </remarks>
    [ObservableProperty]
    private string _commandTimeout = DbCommands.DefaultTimeoutSeconds.ToString();

    /// <summary>サービス名（Oracle 固有）</summary>
    /// <remarks>
    /// 入力欄は無い＝ダイアログからは常に空で、Oracle のサービス名は「データベース名」欄の値が担う
    /// （<c>OracleConnectionStringFactory</c> が EZConnect の <c>host:port/service</c> を組むとき、
    /// 非空の ServiceName を優先し、空なら Database で代用する）。保持するのは保存済みプロファイル
    /// （connections.json）が持ち得る値を接続設定まで運ぶため。
    /// </remarks>
    [ObservableProperty]
    private string _serviceName = string.Empty;

    /// <summary>データベースファイルのパス（SQLite 固有。サーバー系フィールドの代わりに用いる）</summary>
    [ObservableProperty]
    private string _filePath = string.Empty;

    /// <summary>
    /// 「新規作成」ボタンで選ばれた SQLite ファイルパス（未使用なら null）。
    /// この 1 パスに <see cref="FilePath"/> が一致するときだけ、確定時の存在チェックを免除する
    /// （タイプミスと新規作成の意図を区別するため。選択後に別パスへ手編集すると再び存在必須に戻る）
    /// </summary>
    private string? _creationPath;

    /// <summary>
    /// 選択時に保存済みパスワードを読み取れなかったプロファイルの Id（読めた・選び直した・保存し直したら null）
    /// </summary>
    /// <remarks>
    /// このプロファイルを「パスワードを保存」オン＋パスワード欄が空のまま上書き保存すると、
    /// 保存の正規化が空パスワードを「保存しない」へ倒して暗号ファイルを消す。一時的に読めなかっただけの
    /// パスワードを黙って消さないよう、<see cref="SaveProfile"/> はこの組み合わせを断る。
    /// </remarks>
    private Guid? _unreadablePasswordProfileId;

    /// <summary>
    /// 選択の付け替えで入力欄への再適用（<see cref="ApplyProfile"/>）を行わないか（保存・名前の変更の直後だけ立てる）
    /// </summary>
    /// <remarks>
    /// 保存・名前の変更の直後は、画面の入力内容がそのまま保存したものなので読み直す必要が無い。
    /// 読み直すと「パスワードを保存」なしのプロファイルではパスワード欄が空へ戻り、名前の変更では
    /// 未保存の編集が保存値へ戻ってしまう。
    /// </remarks>
    private bool _suppressProfileApply;

    /// <summary>パスワードも DPAPI で暗号化保存するかどうか</summary>
    [ObservableProperty]
    private bool _savePassword;

    /// <summary>接続テスト結果や状態メッセージ</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>接続テスト中かどうか</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>保存済みプロファイル一覧（全 DBMS 分・表示名に DBMS を含む）</summary>
    public ObservableCollection<ProfileListItem> Profiles { get; } = new();

    /// <summary>選択中のプロファイル項目</summary>
    [ObservableProperty]
    private ProfileListItem? _selectedProfileItem;

    /// <summary>選択中のプロファイル（本体）</summary>
    public SqlConnectionProfile? SelectedProfile => SelectedProfileItem?.Profile;

    /// <summary>
    /// 直近の一覧の読み込みで connections.json を読み取れなかったか（真の間、一覧は空で、ステータス行がそれを知らせている）
    /// </summary>
    /// <remarks>真の間に保存すると、保存の前に一覧を読み直す（<see cref="SaveProfile"/>）。</remarks>
    public bool AreProfilesUnavailable { get; private set; }

    /// <summary>プロファイルを一覧表示用に DBMS 名付き表示名でラップした項目</summary>
    /// <param name="Profile">プロファイル本体</param>
    /// <param name="Display">一覧に表示する文字列（例: [SQL Server] 本番DB）</param>
    public sealed record ProfileListItem(SqlConnectionProfile Profile, string Display);

    /// <summary>名前を付けて保存する際の名前（ComboBox の編集テキストと同期する）</summary>
    [ObservableProperty]
    private string _profileName = string.Empty;

    /// <summary>OK 押下時の確定設定（null なら未確定）</summary>
    public DbConnectionSettings? Result { get; private set; }

    /// <summary>確定時に選択されていたプロバイダ（取込時に図の TargetDbms へ反映する）</summary>
    public IDatabaseProvider? ResultProvider { get; private set; }

    /// <summary>ダイアログを閉じる際に呼ぶアクション（View が注入する）</summary>
    public Action<bool>? CloseAction { get; set; }

    /// <summary>DBMS を選択できるか（同期モードでは固定＝無効）</summary>
    public bool CanSelectDbms => Mode == DbConnectionDialogMode.Import;

    /// <summary>認証方式を選択できるか（SQL Server のみ複数の認証方式を持つ）</summary>
    public bool ShowAuthMode =>
        SelectedProvider?.Name == QuickER.Provider.SqlServer.SqlServerProvider.ProviderName;

    /// <summary>ユーザー名入力欄を表示するか（Windows 認証以外・非 SQL Server は常に表示。SQLite では非表示）</summary>
    public bool ShowUserId => ShowServerFields && (!ShowAuthMode || AuthMode != DbAuthMode.Windows);

    /// <summary>パスワード入力欄を表示するか（ユーザー名/パスワード認証時。非 SQL Server は常に表示。SQLite では非表示）</summary>
    public bool ShowPassword =>
        ShowServerFields && (!ShowAuthMode || AuthMode == DbAuthMode.UsernamePassword);

    /// <summary>サーバー証明書信頼チェックを表示するか（SQL Server 固有）</summary>
    public bool ShowTrustServerCertificate => ShowAuthMode;

    /// <summary>認証方式の選択肢（値＋ローカライズ済み表示名）</summary>
    /// <param name="Mode">認証方式</param>
    /// <param name="Display">一覧に表示する文字列（例: SQL Server 認証）</param>
    public sealed record AuthModeListItem(DbAuthMode Mode, string Display);

    /// <summary>認証方式の選択肢一覧</summary>
    public IReadOnlyList<AuthModeListItem> AuthModes { get; } =
    [
        new(DbAuthMode.Windows, Strings.DbConnection_AuthMode_Windows),
        new(DbAuthMode.UsernamePassword, Strings.DbConnection_AuthMode_UsernamePassword),
        new(DbAuthMode.EntraId, Strings.DbConnection_AuthMode_EntraId),
    ];

    /// <summary>TLS 要求水準の選択肢（値＋ローカライズ済み表示名）</summary>
    /// <param name="Mode">要求水準</param>
    /// <param name="Display">一覧に表示する文字列（例: VerifyFull（CA とホスト名を検証））</param>
    public sealed record SslModeListItem(DbSslMode Mode, string Display);

    /// <summary>TLS 要求水準の選択肢一覧</summary>
    /// <remarks>
    /// 表示名には括弧で意味を添える。<c>Require</c>（暗号化するが証明書を検証しない）と <c>VerifyCa</c> の差が
    /// この設定の存在理由で、列挙名だけではその差が読み取れないため。
    /// </remarks>
    public IReadOnlyList<SslModeListItem> SslModes { get; } =
    [
        new(DbSslMode.Unspecified, Strings.DbConnection_SslMode_Unspecified),
        new(DbSslMode.Disable, Strings.DbConnection_SslMode_Disable),
        new(DbSslMode.Prefer, Strings.DbConnection_SslMode_Prefer),
        new(DbSslMode.Require, Strings.DbConnection_SslMode_Require),
        new(DbSslMode.VerifyCa, Strings.DbConnection_SslMode_VerifyCa),
        new(DbSslMode.VerifyFull, Strings.DbConnection_SslMode_VerifyFull),
    ];

    /// <summary>TLS 要求水準の選択欄を表示するか（PostgreSQL / MySQL 固有）</summary>
    /// <remarks>
    /// この 2 方言だけが <see cref="DbSslMode"/> をそのまま表す接続文字列キーワードを持つ。
    /// SQL Server はサーバー証明書の信頼チェックが対応する面で、Oracle / SQLite には対応する面が無い
    /// （理由は <see cref="DbSslMode"/> の注記を参照）。方言名を定数でなく文字列で書くのは、
    /// このプロジェクトが PostgreSQL / MySQL のプロバイダを参照しないため（<see cref="ShowOracleEncryptionNote"/> と同じ）。
    /// </remarks>
    public bool ShowSslMode => SelectedProvider?.Name is "postgresql" or "mysql";

    /// <summary>Oracle の「既定は平文接続」注記を表示するか（Oracle 固有）</summary>
    /// <remarks>
    /// Oracle だけ暗号化について画面上の手掛かりが何も無いと、他方言と同じく暗号化されていると
    /// 誤解したまま資格情報を平文で流すことになる。設定できない以上、せめて既定がどうなっているかは
    /// 他方言（TLS 欄・証明書信頼チェック）と対称に画面へ出す。
    /// </remarks>
    public bool ShowOracleEncryptionNote => SelectedProvider?.Name == "oracle";

    /// <summary>ファイルパス入力欄を表示するか（SQLite 固有。ファイル型 DB の接続に用いる）</summary>
    public bool ShowFilePath => SelectedProvider?.Name == SqliteProvider.ProviderName;

    /// <summary>新規 SQLite ファイル作成を許可するか（DB 同期の文脈でのみ有効。取込では無意味なため既定 false）</summary>
    public bool AllowSqliteFileCreation { get; }

    /// <summary>「新規作成」ボタンを表示するか（SQLite 選択時かつ新規作成が許可されているとき）</summary>
    public bool ShowCreateNewFile => ShowFilePath && AllowSqliteFileCreation;

    /// <summary>サーバー系フィールド（ホスト・ポート・DB 名・認証・証明書）を表示するか（SQLite では非表示）</summary>
    public bool ShowServerFields => !ShowFilePath;

    /// <summary>依存を注入して ViewModel を生成し、前回接続を復元する</summary>
    /// <param name="providers">プロバイダレジストリ</param>
    /// <param name="mode">ダイアログの用途</param>
    /// <param name="fixedProvider">同期モードで固定する方言（Import では初期選択に用いる）</param>
    /// <param name="store">プロファイル保存ストア（省略時は既定パスを使用）</param>
    /// <param name="dialogService">確認ダイアログの表示先（省略時は MessageBox、テストではスタブを注入）</param>
    /// <param name="fileDialogService">ファイル選択ダイアログの表示先（SQLite の参照ボタン用。省略時は WPF 実装、テストではスタブを注入）</param>
    /// <param name="allowSqliteFileCreation">新規 SQLite ファイル作成を許可するか（DB 同期のみ true。取込では既定 false）</param>
    public DbConnectionDialogViewModel(
        DatabaseProviderRegistry providers,
        DbConnectionDialogMode mode = DbConnectionDialogMode.Import,
        IDatabaseProvider? fixedProvider = null,
        SqlConnectionProfileStore? store = null,
        IDialogService? dialogService = null,
        IFileDialogService? fileDialogService = null,
        bool allowSqliteFileCreation = false
    )
    {
        _providers = providers;
        _store = store ?? new SqlConnectionProfileStore();
        _dialogs = dialogService ?? new MessageBoxDialogService();
        _files = fileDialogService ?? new WpfFileDialogService();
        AllowSqliteFileCreation = allowSqliteFileCreation;
        Mode = mode;

        foreach (var provider in _providers.All)
        {
            Providers.Add(provider);
        }

        _selectedProvider =
            fixedProvider ?? Providers.FirstOrDefault() ?? _providers.Get("sqlserver");

        // 先頭プロファイルの自動選択は、直後に復元する前回接続情報を上書きするため初期選択は行わない。
        // 一覧と前回接続は同じ 1 回の読み取りから取る。読めなかった・壊れていたときは、読めていない前回接続を復元しない
        var read = ReloadProfiles();

        if (!ProfilesNotListed)
        {
            RestoreLastConnection(read.LastUsed);
        }
    }

    /// <summary>ストアからプロファイル一覧を再読込する（取込モードは全 DBMS 分・同期モードは固定した方言の分だけ）</summary>
    /// <returns>読み取り結果（前回接続の復元に使う）</returns>
    /// <remarks>
    /// <para>
    /// 同期モードは方言を図に固定し、別方言のプロファイルは当てない。当てないものを一覧に並べると、選んだときに
    /// 選択だけが残り（入力欄は前のプロファイルのまま）、名前の変更・削除が入力欄に出ていないプロファイルに効く。
    /// 並べなければ、一覧から選べるものはどれも当てられる。
    /// </para>
    /// <para>
    /// connections.json を読み取れなかったとき（別プロセスのロックなど）は、一覧と選択を空にし、
    /// <see cref="AreProfilesUnavailable"/> を立ててステータス行で知らせる。読めなかった一覧を「保存されたものが無い」と
    /// 同じ空として黙って出すと、ディスクに残っているプロファイルが無いように見え、その一覧を前提にした保存が
    /// 確認なしに同じ名前のプロファイルを作る（保存は読み直してから上書き先を探す＝<see cref="SaveProfile"/>）。
    /// </para>
    /// <para>
    /// 壊れていたとき（JSON として読めない・旧配列形式＝分類 Corrupt）も、一覧と選択を空にしてステータス行で知らせる。
    /// 文には、壊れたファイルの場所と、最初に壊れていたファイルの写しの場所（ストアは保存の前に 1 回だけ退避する＝
    /// <see cref="SqlConnectionProfileStore.CorruptBackupPath"/>）を入れる。黙って空で出すと、保存済みの接続が消えたように見え、
    /// 次の保存で退避されたことにも気づけない。保存は止めない（書けばファイルは正常に戻る）。
    /// </para>
    /// </remarks>
    private ConnectionProfilesRead ReloadProfiles()
    {
        var read = _store.Read();
        Profiles.Clear();
        AreProfilesUnavailable = read.Status == ConnectionFileStatus.Unavailable;
        _profilesCorrupt = read.Status == ConnectionFileStatus.Corrupt;

        foreach (var p in read.Profiles)
        {
            if (Mode == DbConnectionDialogMode.Sync && !IsSameDbms(p.Dbms))
            {
                continue;
            }

            Profiles.Add(new ProfileListItem(p, GetProfileDisplayName(p)));
        }

        if (AreProfilesUnavailable)
        {
            SelectProfileWithoutApplying(null);
            StatusMessage = Strings.DbConnection_ProfilesUnavailable;
        }
        else if (_profilesCorrupt)
        {
            SelectProfileWithoutApplying(null);
            StatusMessage = string.Format(
                Strings.DbConnection_ProfilesCorrupt,
                _store.ConnectionsPath,
                _store.CorruptBackupPath
            );
        }

        return read;
    }

    /// <summary>直前の一覧の読み込みで connections.json が壊れていたか（ストアの分類 Corrupt）</summary>
    private bool _profilesCorrupt;

    /// <summary>
    /// 直前の一覧の読み込みが一覧を出せなかったか（読めない・壊れている。どちらもステータス行で知らせ済み）
    /// </summary>
    /// <remarks>
    /// 書き込みの後の読み直しでこれが真なら、ステータス行を成功・失敗の文で上書きせずに戻る（一覧が空のまま
    /// 「保存しました」と言わない）。保存の前の読み直しは、読めないときだけ（壊れていれば書けば正常化するので止めない）。
    /// </remarks>
    private bool ProfilesNotListed => AreProfilesUnavailable || _profilesCorrupt;

    partial void OnSelectedProviderChanged(IDatabaseProvider value)
    {
        // 方言に応じた条件表示を更新する
        OnPropertyChanged(nameof(ShowAuthMode));
        OnPropertyChanged(nameof(ShowUserId));
        OnPropertyChanged(nameof(ShowPassword));
        OnPropertyChanged(nameof(ShowTrustServerCertificate));
        OnPropertyChanged(nameof(ShowSslMode));
        OnPropertyChanged(nameof(ShowOracleEncryptionNote));
        OnPropertyChanged(nameof(ShowFilePath));
        OnPropertyChanged(nameof(ShowCreateNewFile));
        OnPropertyChanged(nameof(ShowServerFields));

        // SQLite 以外へ切り替えると「参照」「新規作成」ボタンは実行不可になるため CanExecute を再評価する
        BrowseFileCommand.NotifyCanExecuteChanged();
        BrowseNewFileCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value) => OkCommand.NotifyCanExecuteChanged();

    partial void OnModeChanged(DbConnectionDialogMode value)
    {
        OnPropertyChanged(nameof(CanSelectDbms));
    }

    partial void OnAuthModeChanged(DbAuthMode value)
    {
        OnPropertyChanged(nameof(ShowUserId));
        OnPropertyChanged(nameof(ShowPassword));
    }

    /// <summary>前回接続情報があれば入力欄へ復元する</summary>
    /// <remarks>
    /// 同期モードは方言を図に固定するため、別方言の前回接続は復元しない。方言が違えば欄の意味も変わり
    /// （SQLite のファイルパス・Oracle のサービス名・サーバー系の欄）、固定した方言では接続できない値を
    /// 入力欄へ置くことになるため。取込モードは方言ごと復元するのでこの制限は無い。
    /// </remarks>
    /// <param name="lastUsed">一覧と同じ読み取りで得た前回接続（無ければ null）</param>
    private void RestoreLastConnection(
        (SqlConnectionProfile Profile, SavedPassword Password)? lastUsed
    )
    {
        if (lastUsed is null)
        {
            return;
        }

        if (
            Mode == DbConnectionDialogMode.Sync
            && !string.Equals(
                lastUsed.Value.Profile.Dbms,
                SelectedProvider.Name,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return;
        }

        var password = lastUsed.Value.Password;
        ApplyProfile(lastUsed.Value.Profile, password.Value, updateProfileName: false);

        // 読めなかったパスワードを、保存されていないのと同じ空欄として黙って出さない
        StatusMessage =
            password.Status == SavedPasswordStatus.Unreadable
                ? Strings.DbConnection_RestoredPasswordUnreadable
                : Strings.DbConnection_Restored;
    }

    /// <summary>プロファイルまたは前回接続情報の内容を入力欄へ反映する</summary>
    private void ApplyProfile(SqlConnectionProfile profile, string password, bool updateProfileName)
    {
        // 同期モードでは方言は固定のまま、それ以外のフィールドのみ反映する
        if (
            Mode == DbConnectionDialogMode.Import
            && _providers.TryGet(profile.Dbms, out var provider)
        )
        {
            SelectedProvider = provider;
        }

        Host = profile.Server;
        Port = profile.Port?.ToString() ?? string.Empty;
        Database = profile.Database;
        AuthMode = profile.AuthMode;
        UserId = profile.UserId;
        TrustServerCertificate = profile.TrustServerCertificate;
        SslMode = profile.SslMode;
        ServiceName = profile.ServiceName;
        FilePath = profile.FilePath;
        CommandTimeout = profile.CommandTimeoutSeconds.ToString();
        SavePassword = profile.SavePassword;
        Password = password;

        if (updateProfileName)
        {
            ProfileName = profile.Name;
        }
    }

    /// <summary>現在の入力内容から接続プロファイルを生成する</summary>
    private SqlConnectionProfile CreateCurrentProfile(Guid? id = null, string? name = null) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            Name = name ?? string.Empty,
            Dbms = SelectedProvider.Name,
            Server = Host,
            Port = ParsePort(),
            Database = Database,
            AuthMode = AuthMode,
            UserId = UserId,
            TrustServerCertificate = TrustServerCertificate,
            SslMode = SslMode,
            ServiceName = ServiceName,
            FilePath = FilePath,
            CommandTimeoutSeconds = ParseCommandTimeout() ?? DbCommands.DefaultTimeoutSeconds,
            SavePassword = SavePassword,
        };

    /// <summary>コマンドタイムアウト入力を秒数へ解析する（空欄・非数値・負値は不正＝null）</summary>
    /// <remarks>
    /// <c>0</c> は ADO.NET の規約どおり「無制限」を意味するため有効値として通す。空欄に
    /// 「未指定」の意味は与えない——<see cref="Port"/> と違い <c>0</c> が既に別の意味を持っており、
    /// 空欄を既定値へ倒すと入力と違う値で動くことになるため、不正として確定を止める。
    /// </remarks>
    private int? ParseCommandTimeout() =>
        int.TryParse(CommandTimeout, out var value) && value >= 0 ? value : null;

    /// <summary>ポート入力を数値へ解析する（空欄・不正値は null＝方言既定）</summary>
    /// <remarks>不正値を既定へ倒すのは検証（<see cref="ValidateNumericInputs"/>）を通った後だけ＝実際には空欄のときだけ。</remarks>
    private int? ParsePort() =>
        int.TryParse(Port, out var value) && value is >= 1 and <= 65535 ? value : null;

    /// <summary>コマンドタイムアウトとポートの入力を検証する（問題があればステータスへ出す文言、無ければ null）</summary>
    /// <remarks>
    /// ポートは空欄だけを方言既定とし、非数値・範囲外は不正として止める——黙って既定ポートへ倒すと、
    /// 打ち間違えただけで既定ポートの別インスタンスへつながり、同期なら別の DB へ DDL を流し得る。
    /// 確定・接続テスト・プロファイルの保存の 3 経路で同じ検証を通す（保存だけ緩いと、不正値が null として
    /// 保存され、読み込んだときに空欄＝既定ポートへ化けて同じ取り違えが残るため）。
    /// </remarks>
    private string? ValidateNumericInputs()
    {
        if (ParseCommandTimeout() is null)
        {
            return Strings.DbConnection_CommandTimeoutInvalid;
        }

        if (!string.IsNullOrWhiteSpace(Port) && ParsePort() is null)
        {
            return Strings.DbConnection_PortInvalid;
        }

        return null;
    }

    /// <summary>プロファイルの書き込み側（JSON の差し替え・暗号ファイルの読み書き）で起きる例外か</summary>
    /// <remarks>
    /// 読み取りの中止（<see cref="ConnectionProfileStoreUnavailableException"/>）と違い、書き込みが途中まで
    /// 進んでいる可能性がある（JSON は書けたが暗号ファイルで失敗した等）。捕まえないとコマンドから抜けて
    /// アプリが終了するため、利用者へ伝えて一覧をディスクから読み直す。
    /// </remarks>
    private static bool IsStoreWriteFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or CryptographicException;

    /// <summary>プロファイルの書き込みに失敗したことを伝え、一覧をディスクの実体へ揃え直す</summary>
    /// <param name="ex">書き込みで起きた例外</param>
    /// <param name="reselectId">読み直した一覧で選び直すプロファイルの Id（無ければ選択を外す）</param>
    private void ReportStoreWriteFailure(Exception ex, Guid? reselectId)
    {
        ReloadProfiles();

        // 読み直せなかった（読めない・壊れている）ときは、一覧を出し直せていないので「読み直した」とは言わず、その文を残す
        if (ProfilesNotListed)
        {
            return;
        }

        SelectProfileWithoutApplying(reselectId);
        StatusMessage = string.Format(Strings.DbConnection_ProfileWriteFailed, ex.Message);
    }

    /// <summary>入力欄へ再適用せずに一覧の選択だけを付け替える（保存・名前の変更・失敗後の読み直し用）</summary>
    private void SelectProfileWithoutApplying(Guid? id)
    {
        _suppressProfileApply = true;

        try
        {
            SelectedProfileItem = id is { } profileId
                ? Profiles.FirstOrDefault(p => p.Profile.Id == profileId)
                : null;
        }
        finally
        {
            _suppressProfileApply = false;
        }
    }

    /// <summary>2 つのファイルパスが同一を指すか（Windows のため大文字小文字は無視・正規化して比較する）</summary>
    private static bool IsSamePath(string a, string b)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(a),
                Path.GetFullPath(b),
                StringComparison.OrdinalIgnoreCase
            );
        }
        catch (Exception)
        {
            // 手編集で無効なパスになった場合は正規化できないため、素の文字列比較へフォールバックする
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>一覧での表示名（DBMS を含める。例: [SQL Server] 本番DB）</summary>
    public string GetProfileDisplayName(SqlConnectionProfile profile)
    {
        var dbmsLabel = _providers.TryGet(profile.Dbms, out var provider)
            ? provider.DisplayName
            : profile.Dbms;
        return $"[{dbmsLabel}] {profile.Name}";
    }

    /// <summary>プロファイル選択時に、その内容（必要なら復号パスワード）を入力欄へ反映する</summary>
    partial void OnProfileNameChanged(string value) =>
        RenameProfileCommand.NotifyCanExecuteChanged();

    partial void OnSelectedProfileItemChanged(ProfileListItem? value)
    {
        OnPropertyChanged(nameof(SelectedProfile));
        RenameProfileCommand.NotifyCanExecuteChanged();

        // 保存・名前の変更の直後は選択を付け替えるだけ（入力欄は保存した内容そのもの）
        if (_suppressProfileApply)
        {
            return;
        }

        _unreadablePasswordProfileId = null;

        if (value is null)
        {
            return;
        }

        // 同期モードの一覧には固定した方言のプロファイルしか並ばない（ReloadProfiles）ので、選んだものはそのまま当てる
        var profile = value.Profile;
        var password = profile.SavePassword
            ? _store.LoadPassword(profile.Id)
            : SavedPassword.Missing;
        ApplyProfile(profile, password.Value, updateProfileName: true);

        // 読めなかったパスワードは空欄で出すが、黙らない（保存されていないのと区別して知らせ、
        // 空欄のままの上書き保存で消えないよう覚えておく）
        if (password.Status == SavedPasswordStatus.Unreadable)
        {
            _unreadablePasswordProfileId = profile.Id;
            StatusMessage = string.Format(
                Strings.DbConnection_ProfileLoadedPasswordUnreadable,
                profile.Name
            );
            return;
        }

        StatusMessage = string.Format(Strings.DbConnection_ProfileLoaded, profile.Name);
    }

    /// <summary>指定 DBMS 名が現在の選択方言と一致するか（大文字小文字無視）</summary>
    private bool IsSameDbms(string dbms) =>
        string.Equals(dbms, SelectedProvider.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>現在の入力から <see cref="DbConnectionSettings"/> を構築する</summary>
    public DbConnectionSettings ToSettings() =>
        new()
        {
            Host = Host,
            Port = ParsePort(),
            Database = Database,
            AuthMode = AuthMode,
            UserId = UserId,
            Password = Password,
            TrustServerCertificate = TrustServerCertificate,
            SslMode = SslMode,
            ServiceName = ServiceName,
            FilePath = FilePath,
            CommandTimeoutSeconds = ParseCommandTimeout() ?? DbCommands.DefaultTimeoutSeconds,
        };

    /// <summary>現在の入力で接続テストを行い、結果をステータスへ表示する</summary>
    /// <remarks>プロバイダの接続文字列でスキーマ取込を試み、接続可否とテーブル数を確認する。</remarks>
    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        // 確定と同じ値でテストするため、ここでも先にタイムアウト・ポートの入力を検証する
        if (ValidateNumericInputs() is { } invalid)
        {
            StatusMessage = invalid;
            return;
        }

        var commandTimeoutSeconds = ParseCommandTimeout()!.Value;

        IsBusy = true;
        StatusMessage = Strings.DbConnection_Connecting;

        try
        {
            var connectionString = SelectedProvider.BuildConnectionString(ToSettings());
            var result = await SelectedProvider
                .SchemaImporter.ImportAsync(
                    connectionString,
                    // 接続できるかを確かめるだけで、図の値を持たない
                    tableSchema: null,
                    commandTimeoutSeconds
                )
                .ConfigureAwait(true);
            StatusMessage = string.Format(
                Strings.DbConnection_ConnectSucceeded,
                result.Entities.Count
            );
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.DbConnection_ConnectFailed, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>現在の入力内容を名前付きプロファイルとして保存する（同名があれば上書きする）</summary>
    /// <remarks>
    /// 保存名がキー＝「現在の入力内容を保存名で保存する」（ボタンのツールチップのとおり）。
    /// 上書き先が<b>選択中でない別のプロファイル</b>になるときだけ、上書き前に確認する——
    /// 保存名を打ち間違えた・使い回しただけで、本番の接続先と保存済みパスワードが警告なく失われるため
    /// （プロファイルに履歴も取り消しも無く、同じダイアログの削除には確認がある）。
    /// 選択中のプロファイル自身の上書き（読み込んで直して保存）は従来どおり確認しない。
    /// 保存名は前後の空白を除いてから照合する（保存する名前と同じ値で探さないと、空白を付けただけで
    /// 上書き確認も上書きもすり抜け、同じ名前のプロファイルが 2 つできる）。
    /// 一覧は開いたときに読んだものなので、その後にほかのプロセスが同じ名前で保存していると上書き先を見つけられない。
    /// そのときはストアが書き込みを断り、読み直して確認する（<see cref="ResolveNameConflict"/>）。
    /// </remarks>
    [RelayCommand]
    private void SaveProfile()
    {
        if (string.IsNullOrWhiteSpace(ProfileName))
        {
            StatusMessage = Strings.DbConnection_ProfileNameRequired;
            return;
        }

        if (ValidateNumericInputs() is { } invalid)
        {
            StatusMessage = invalid;
            return;
        }

        var name = ProfileName.Trim();

        // 一覧を読めていないまま上書き先を探すと、ディスクにある同名のプロファイルを見つけられず、確認なしに
        // 同じ名前のプロファイルをもう 1 つ作る。先に読み直し、まだ読めなければ何も書かずに中止する
        if (AreProfilesUnavailable)
        {
            ReloadProfiles();

            if (AreProfilesUnavailable)
            {
                StatusMessage = Strings.DbConnection_ProfileStoreUnavailable;
                return;
            }
        }

        // 同名かつ同一方言のプロファイルのみ上書き対象とする
        var existing = Profiles.FirstOrDefault(p =>
            p.Profile.HasEntryKey(SelectedProvider.Name, name)
        );

        // 保存済みパスワードを読み取れなかったプロファイルを、空欄のまま「パスワードを保存」付きで上書きすると、
        // 保存の正規化がパスワードを「保存しない」へ倒して暗号ファイルを消す。一時的に読めなかっただけの
        // パスワードを黙って失わないよう、入力し直すかチェックを外すかを利用者に決めてもらう
        if (
            existing is not null
            && existing.Profile.Id == _unreadablePasswordProfileId
            && SavePassword
            && string.IsNullOrEmpty(Password)
        )
        {
            StatusMessage = Strings.DbConnection_SaveRefusedPasswordUnreadable;
            return;
        }

        if (!ConfirmOverwriteOtherProfile(existing?.Profile))
        {
            return;
        }

        var profile = CreateCurrentProfile(existing?.Profile.Id, name);
        Guid? replacedId = null;
        var retried = false;

        while (true)
        {
            try
            {
                _store.Upsert(profile, Password, replacedId);
                break;
            }
            catch (ConnectionProfileNameConflictException ex)
            {
                // 開いた後にほかのプロセスが同じ名前で保存していた（一覧が古い）。読み直して上書きを確かめ、
                // 続行なら衝突したプロファイルを置き換え先にして 1 回だけ書き直す
                if (
                    ResolveNameConflict(ex, name, retried, SelectedProfile?.Id) is not { } confirmed
                )
                {
                    return;
                }

                replacedId = confirmed;
                retried = true;
            }
            catch (ConnectionProfileStoreUnavailableException)
            {
                // 保存は行われておらず、登録済みの内容も無傷。利用者が明示的に頼んだ操作なので
                // 何も変えないまま「できなかった」ことだけを伝える（このダイアログの他の失敗と同じ流儀）
                StatusMessage = Strings.DbConnection_ProfileStoreUnavailable;
                return;
            }
            catch (Exception ex) when (IsStoreWriteFailure(ex))
            {
                ReportStoreWriteFailure(ex, profile.Id);
                return;
            }
        }

        // 保存したので、読めなかったパスワードは入力し直した値か「保存しない」で置き換わった
        _unreadablePasswordProfileId = null;
        ReloadProfiles();

        // 保存の直後に読み直せなかった（ほかのプロセスが掴んだ・壊した）ときは、その文をステータス行に残す
        if (ProfilesNotListed)
        {
            return;
        }

        SelectProfileWithoutApplying(profile.Id);
        ProfileName = profile.Name;
        StatusMessage = string.Format(Strings.DbConnection_ProfileSaved, profile.Name);
    }

    /// <summary>
    /// 上書き先が選択中でない別のプロファイルなら確認を取る（続行してよければ <c>true</c>）
    /// </summary>
    /// <param name="target">上書き先のプロファイル。新規保存なら <c>null</c></param>
    /// <remarks>
    /// 失うのは本番の接続先と保存済みパスワードで、取り消す手段が無い。
    /// 削除と同じ <see cref="IDialogService.ConfirmWarning"/>（警告つき）で出す。
    /// </remarks>
    private bool ConfirmOverwriteOtherProfile(SqlConnectionProfile? target)
    {
        if (target is null || target.Id == SelectedProfile?.Id)
        {
            return true;
        }

        return _dialogs.ConfirmWarning(
            string.Format(Strings.DbConnection_OverwriteProfileConfirm, target.Name),
            Strings.Common_Confirm
        );
    }

    /// <summary>
    /// ストアが同じ（DBMS, 名前）の衝突で書き込みを断ったとき、一覧を読み直して上書きを確かめる
    /// （続行して書き直すなら置き換え先＝衝突したプロファイルの Id、やめるなら <c>null</c>）
    /// </summary>
    /// <param name="conflict">ストアが投げた衝突の例外</param>
    /// <param name="name">書こうとした名前</param>
    /// <param name="retried">衝突の後の書き直しでも断られたか（なら確かめずにやめる）</param>
    /// <param name="reselectId">読み直した一覧で選び直すプロファイルの Id</param>
    /// <remarks>
    /// <para>
    /// ダイアログの一覧は開いたとき（と書き込みの後）に読んだもので、その後にほかのプロセス（別の QuickER のウィンドウなど）が
    /// 同じ（DBMS, 名前）のプロファイルを保存していると、上書き先を見つけられずに別のプロファイルとして書こうとする。
    /// ストアはこれを書き込み用の 1 回の読み取りで見つけて断る（<see cref="ConnectionProfileNameConflictException"/>）。
    /// ここでは一覧をディスクの実体へ読み直し、通常の上書きと同じ警告つきの確認を出す。衝突したのが選択中のプロファイルでも
    /// 確かめる（ほかのプロセスが選択中のプロファイルの名前を変えていることがある）。
    /// </para>
    /// <para>
    /// 書き直しでも断られた（確認の間にさらに別の同名が保存された・以前の版でできた同名が 3 つ以上ある）ときは、確認を
    /// 繰り返さずに何も書かずにやめて知らせる（<c>DbConnection_ProfileNameConflict</c>）。読み直しで一覧を出せなかった（読めない・
    /// 壊れている）ときは、その文を残したままやめる。
    /// </para>
    /// </remarks>
    private Guid? ResolveNameConflict(
        ConnectionProfileNameConflictException conflict,
        string name,
        bool retried,
        Guid? reselectId
    )
    {
        ReloadProfiles();

        if (ProfilesNotListed)
        {
            return null;
        }

        SelectProfileWithoutApplying(reselectId);

        if (retried)
        {
            StatusMessage = string.Format(Strings.DbConnection_ProfileNameConflict, name);
            return null;
        }

        var confirmed = _dialogs.ConfirmWarning(
            string.Format(
                Strings.DbConnection_OverwriteProfileConfirm,
                conflict.ConflictingProfile.Name
            ),
            Strings.Common_Confirm
        );
        return confirmed ? conflict.ConflictingProfile.Id : null;
    }

    /// <summary>名前の変更を実行できるか（プロファイルを選んでいて、保存名が現在の名前と違う）</summary>
    private bool CanRenameProfile() =>
        SelectedProfile is { } profile
        && !string.IsNullOrWhiteSpace(ProfileName)
        && !string.Equals(ProfileName.Trim(), profile.Name, StringComparison.Ordinal);

    /// <summary>選択中プロファイルの名前だけを、保存名の欄の値へ変更する</summary>
    /// <remarks>
    /// <para>
    /// 保存ボタンは「現在の入力内容を保存名で保存する」＝名前がキーなので、名前を打ち替えて保存すると
    /// 名前の変更ではなく複製になる。名前の変更はこちらの専用操作で行う。
    /// </para>
    /// <para>
    /// 変えるのは名前だけで、接続の設定値には触れない（入力欄の編集内容は反映しない）。
    /// Id が変わらないためパスワードの暗号ファイルはそのまま引き継がれ、古いファイルは生まれない。
    /// 変更後の名前が別のプロファイルと衝突するときは、保存と同じ確認のうえでそちらを置き換える
    /// （同じ名前のプロファイルが 2 つ並ぶと、名前で上書き先を決める保存がどちらを指すか決まらなくなる）。
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanRenameProfile))]
    private void RenameProfile()
    {
        if (SelectedProfile is not { } target || !CanRenameProfile())
        {
            return;
        }

        var newName = ProfileName.Trim();
        var conflict = Profiles
            .Select(item => item.Profile)
            .FirstOrDefault(profile =>
                profile.Id != target.Id && profile.HasEntryKey(target.Dbms, newName)
            );

        if (!ConfirmOverwriteOtherProfile(conflict))
        {
            return;
        }

        var oldName = target.Name;
        var replacedId = conflict?.Id;
        var retried = false;
        bool renamed;

        while (true)
        {
            try
            {
                // 名前だけを書き換える専用経路を使う（パスワードを読み戻して書き戻すと、一時的に読めなかった
                // パスワードが空値として書き戻されて消えるため）。置き換え先の削除と改名は 1 回の読み書きで行う
                // （別々に呼ぶと、2 回目が読めなかったときに置き換え先だけが消えて対象は変わらない状態が残る）
                renamed = _store.Rename(target.Id, newName, replacedId);
                break;
            }
            catch (ConnectionProfileNameConflictException ex)
            {
                // 開いた後にほかのプロセスが同じ名前で保存していた。保存と同じく読み直して確かめ、1 回だけ書き直す
                if (ResolveNameConflict(ex, newName, retried, target.Id) is not { } confirmed)
                {
                    return;
                }

                replacedId = confirmed;
                retried = true;
            }
            catch (ConnectionProfileStoreUnavailableException)
            {
                // 何も書いていないので、一覧も選択もそのままにして伝えるだけにする
                StatusMessage = Strings.DbConnection_ProfileStoreUnavailable;
                return;
            }
            catch (Exception ex) when (IsStoreWriteFailure(ex))
            {
                ReportStoreWriteFailure(ex, target.Id);
                return;
            }
        }

        ReloadProfiles();

        if (ProfilesNotListed)
        {
            return;
        }

        if (!renamed)
        {
            // 別のプログラムが消していた。読み直した一覧には居ないので選択を外して伝える
            SelectProfileWithoutApplying(null);
            StatusMessage = string.Format(Strings.DbConnection_ProfileNotFound, oldName);
            return;
        }

        SelectProfileWithoutApplying(target.Id);
        ProfileName = newName;
        StatusMessage = string.Format(Strings.DbConnection_ProfileRenamed, oldName, newName);
    }

    /// <summary>選択中プロファイルを確認のうえ削除する</summary>
    /// <remarks>
    /// 接続先と保存済みパスワードの暗号ファイルごと消え、取り消せないため警告つき
    /// （<see cref="IDialogService.ConfirmWarning"/>）で確認する＝別のプロファイルへの上書きと同じ水準。
    /// </remarks>
    [RelayCommand]
    private void DeleteProfile()
    {
        if (SelectedProfile is null)
        {
            StatusMessage = Strings.DbConnection_SelectProfileToDelete;
            return;
        }

        if (
            !_dialogs.ConfirmWarning(
                string.Format(Strings.DbConnection_DeleteProfileConfirm, SelectedProfile.Name),
                Strings.Common_Confirm
            )
        )
        {
            return;
        }

        var name = SelectedProfile.Name;
        var id = SelectedProfile.Id;

        try
        {
            _store.Delete(id);
        }
        catch (ConnectionProfileStoreUnavailableException)
        {
            // 削除は行われておらず、登録済みの内容も無傷。選択も一覧もそのままにして伝えるだけにする
            StatusMessage = Strings.DbConnection_ProfileStoreUnavailable;
            return;
        }
        catch (Exception ex) when (IsStoreWriteFailure(ex))
        {
            // 暗号ファイルを消せなければ何も書いていない。消した後で JSON を書けなければ、パスワードの無い
            // プロファイルが一覧に残る。どちらでもディスクの実体で一覧を出し直す
            ReportStoreWriteFailure(ex, id);
            return;
        }

        ReloadProfiles();

        if (ProfilesNotListed)
        {
            return;
        }

        SelectedProfileItem = null;
        StatusMessage = string.Format(Strings.DbConnection_ProfileDeleted, name);
    }

    /// <summary>「参照」ボタンを実行できるか（ファイルのパスの欄が出ている＝SQLite 選択時）</summary>
    private bool CanBrowseFile() => ShowFilePath;

    /// <summary>ファイル選択ダイアログで SQLite のデータベースファイルを選ぶ（取込専用のため既存ファイルのみ）</summary>
    [RelayCommand(CanExecute = nameof(CanBrowseFile))]
    private void BrowseFile()
    {
        var picked = _files.PickOpenFile(Strings.DbConnection_SqliteFileFilter);

        if (picked is null)
        {
            return;
        }

        FilePath = picked.Path;
    }

    /// <summary>「新規作成」ボタンを実行できるか（SQLite 選択時かつ新規作成が許可されているとき）</summary>
    private bool CanBrowseNewFile() => ShowCreateNewFile;

    /// <summary>
    /// 保存ダイアログで新規 SQLite ファイルのパスを指定し、<see cref="FilePath"/> へ反映する（DB 同期専用）
    /// </summary>
    /// <remarks>
    /// ここで選んだパスを「新規作成で選ばれたパス」として記憶し、確定時の存在チェックを免除する。
    /// 実ファイルの作成は確定（OK）時に行う（検証通過後）。
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanBrowseNewFile))]
    private void BrowseNewFile()
    {
        var picked = _files.PickSaveFile(Strings.DbConnection_SqliteFileFilter, "db");

        if (picked is null)
        {
            return;
        }

        FilePath = picked.Path;
        _creationPath = picked.Path;
    }

    /// <summary>接続テスト中でないか（確定できるか）</summary>
    private bool CanOk() => !IsBusy;

    /// <summary>入力を検証して確定し、前回接続として保存したうえでダイアログを閉じる</summary>
    /// <remarks>
    /// 接続テスト中は確定できない。テストは取り消せないため、確定して閉じるとテストだけが
    /// 接続を掴んだまま走り続け、呼び出し側の取込・同期と同時に同じ DB を叩くことになるため。
    /// 取り消し（閉じる）は常にできる。
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok()
    {
        // タイムアウトは方言に依らず効くため、方言別の検証より先に見る。
        // 0 は ADO.NET の規約どおり「無制限」として通し、空欄・非数値・負値を弾く（黙って既定へ
        // 丸めると「入れた値と違う値で動く」ため）。ポートも同じ理由で、空欄以外の不正値を弾く
        if (ValidateNumericInputs() is { } invalid)
        {
            StatusMessage = invalid;
            return;
        }

        // SQLite はファイル型 DB のためファイルパスのみを検証する（ホスト・DB 名検証はスキップ）
        if (ShowFilePath)
        {
            if (string.IsNullOrWhiteSpace(FilePath))
            {
                StatusMessage = Strings.DbConnection_FilePathRequired;
                return;
            }

            // 「新規作成」ボタンで選ばれたパスと現在の入力が一致するときだけ、新規作成の意図として存在チェックを免除する
            var isCreationPath =
                AllowSqliteFileCreation
                && _creationPath is not null
                && IsSamePath(FilePath, _creationPath);

            // 手入力・「参照」経由・選択後に別パスへ手編集した場合は、存在しないファイルを拒否する
            if (!isCreationPath && !File.Exists(FilePath))
            {
                StatusMessage = Strings.DbConnection_FileNotFound;
                return;
            }

            // 新規作成パスなら、確定直前に空 DB ファイルを実際に作成する（作成失敗時は閉じずにエラーを表示する）
            if (isCreationPath)
            {
                try
                {
                    SqliteDatabaseFile.CreateEmpty(FilePath);
                }
                catch (Exception ex)
                {
                    StatusMessage = string.Format(
                        Strings.DbConnection_CreateFileFailed,
                        ex.Message
                    );
                    return;
                }
            }
        }
        else if (string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(Database))
        {
            StatusMessage = Strings.DbConnection_HostAndDatabaseRequired;
            return;
        }

        // 確定内容を前回接続として記録し、次回起動時に復元できるようにする
        var currentProfile = CreateCurrentProfile();

        try
        {
            _store.SaveLastUsed(currentProfile, Password);
        }
        catch (Exception ex)
            when (ex is ConnectionProfileStoreUnavailableException || IsStoreWriteFailure(ex))
        {
            // ここでの保存は確定の「ついで」の記録で、書けなくても失うのは前回接続の記録だけ
            // （次回ダイアログの初期値が前々回のものになるか、パスワードが空で復元されるだけ。別の接続先の
            // パスワードと組になることはストアの書き込み順が防ぐ）。利用者が頼んだのは接続の確定なので、
            // 確定そのものは止めない。ダイアログはこの直後に閉じてステータスを読む場所が無いため、
            // 記録できなかったことは閉じる前にエラーで知らせる
            _dialogs.ShowError(
                string.Format(Strings.DbConnection_LastUsedSaveFailed, ex.Message),
                Strings.DbConnection_Title
            );
        }

        Result = ToSettings();
        ResultProvider = SelectedProvider;
        CloseAction?.Invoke(true);
    }

    /// <summary>確定せずダイアログを閉じる</summary>
    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        ResultProvider = null;
        CloseAction?.Invoke(false);
    }
}
