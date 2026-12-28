using System.IO;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.UI;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI.UI;

/// <summary>
/// 接続設定の表の 1 ケースの組（一時フォルダの設定ストア・API キーの読み書きの差し込み・作った VM）と、
/// どの手の後にも掛ける不変条件の見張り
/// </summary>
/// <remarks>
/// <para>不変条件（モデルとは独立に判定し、行の本体の後に <see cref="AssertInvariants"/> がまとめて表明する）：</para>
/// <list type="number">
/// <item>API キーが読めない間（<see cref="ChatConnectionSettingsViewModel.IsSavedApiKeyUnreadable"/>）は、新しいキーが入力されるまで保存の関数を呼ばない（上書きも削除もしない）。</item>
/// <item>API キー（保存の関数へ渡した値と VM の入力欄の値）は設定 JSON に入らない。</item>
/// <item>エンドポイントの上書きの実効値は LocalLlm のときだけ持つ（VM のどのプロパティの変化の後も）。</item>
/// <item>設定の保存（<see cref="SaveSettings"/> を通したもの）は、戻ったら、読み込み（か最後に戻った保存）から画面の値が変わった欄だけが JSON で画面と一致し、変わっていない欄は保存の直前の JSON のまま残る。投げたら JSON を変えない。</item>
/// </list>
/// </remarks>
internal sealed class ConnectionSettingsHarness : IDisposable
{
    private readonly TestTempFolder _folder = new();
    private readonly List<string> _violations = [];
    private readonly List<(ChatConnectionSettingsViewModel Vm, AiDialogKind Kind)> _vms = [];

    /// <summary>VM ごとの、読み込み（か最後に戻った保存）の時点の画面の値（欄の場所 → 値。読み込む前の VM は無い）</summary>
    private readonly Dictionary<
        ChatConnectionSettingsViewModel,
        Dictionary<string, string>
    > _savedScreens = [];

    /// <summary>設定ストアのフォルダ（一時フォルダの下の settings。作るのは保存の時）</summary>
    public string Folder => Path.Combine(_folder.Path, "settings");

    /// <summary>設定ファイルのパス</summary>
    public string SettingsPath => Store().SettingsPath;

    /// <summary>同じフォルダの設定ストア（直接読み書きする行が使う）</summary>
    public AiSettingsStore Store() => new(Folder);

    /// <summary>API キーの読み込み（既定は保存なし＝空文字）</summary>
    public Func<string, SavedApiKey?> ApiKeyLoader { get; set; } = _ => string.Empty;

    /// <summary>API キーの保存の前に呼ぶ処理（失敗を起こす行が投げる。投げたら保存の記録に積まない）</summary>
    public Action<string, string>? ApiKeySaverHook { get; set; }

    /// <summary>保存の関数へ渡され、投げずに戻った (スロット, 値)</summary>
    public List<(string Slot, string Value)> Saves { get; } = [];

    /// <summary>Codex の config.toml の読み込み（既定は空）</summary>
    public Func<CodexConfigToml> CodexConfig { get; set; } = () => new CodexConfigToml();

    /// <summary>VM を作る（不変条件の見張りを付ける）</summary>
    /// <param name="kind">ダイアログの種類</param>
    public ChatConnectionSettingsViewModel Create(AiDialogKind kind = AiDialogKind.AiChat)
    {
        ChatConnectionSettingsViewModel? created = null;
        var vm = new ChatConnectionSettingsViewModel(
            kind,
            settingsStore: Store(),
            codexConfigReader: () => CodexConfig(),
            apiKeyLoader: slot => ApiKeyLoader(slot),
            apiKeySaver: (slot, value) =>
            {
                // 読めないキーを、新しいキーの入力が無いまま上書き・削除しない（新しいキーを入れた上書きは正しい）
                if (
                    created?.IsSavedApiKeyUnreadable == true
                    && slot == SlotOf(created.ApiProvider)
                    && string.IsNullOrEmpty(created.ApiKey)
                )
                {
                    _violations.Add(
                        $"不変条件 1：読めない API キーを、新しいキーの入力が無いまま保存の関数へ渡した（{slot}）"
                    );
                }

                ApiKeySaverHook?.Invoke(slot, value);
                Saves.Add((slot, value));
            }
        );
        created = vm;
        vm.PropertyChanged += (_, _) => CheckEndpoint(vm);
        _vms.Add((vm, kind));
        return vm;
    }

    /// <summary>接続先のキーの保存名（読めない印は今の接続先のものなので、渡った保存名と比べる）</summary>
    private static string SlotOf(AiProvider provider) => $"{provider}ApiKey";

    /// <summary>VM の PropertyChanged の名前を記録する</summary>
    public static List<string> RecordChanges(ChatConnectionSettingsViewModel vm)
    {
        var changed = new List<string>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
        return changed;
    }

    /// <summary>設定を読み込む（不変条件 4 が比べる、変える前の画面の値を控える）</summary>
    /// <param name="vm">読み込む VM（<see cref="Create"/> で作ったもの）</param>
    public void LoadSettings(ChatConnectionSettingsViewModel vm)
    {
        vm.LoadSettings();
        var screen = ScreenOf(vm);

        // 読み込みは接続方式を選ばず、親が表示の時に InitialBackend を選ぶ。その選択は利用者の変更ではない
        foreach (
            var field in FieldsOf(vm)
                .Where(field => field.Path.EndsWith(".LastBackend", StringComparison.Ordinal))
        )
        {
            screen[field.Path] = vm.InitialBackend.ToString();
        }

        _savedScreens[vm] = screen;
    }

    /// <summary>VM の画面が持つ設定の欄</summary>
    private IEnumerable<SettingsField> FieldsOf(ChatConnectionSettingsViewModel vm)
    {
        var kind = _vms.Single(entry => ReferenceEquals(entry.Vm, vm)).Kind;
        return ConnectionSettingsRows.SettingsFields.Where(field =>
            field.IsShared || field.Kind == kind
        );
    }

    /// <summary>画面の値（欄の場所 → 前後の空白を除いた値）</summary>
    private Dictionary<string, string> ScreenOf(ChatConnectionSettingsViewModel vm) =>
        FieldsOf(vm).ToDictionary(field => field.Path, field => field.Get(vm).Trim());

    /// <summary>設定を保存する（不変条件 4 を確かめる。投げた例外はそのまま投げ直す）</summary>
    /// <param name="vm">保存する VM（<see cref="Create"/> で作ったもの）</param>
    public void SaveSettings(ChatConnectionSettingsViewModel vm)
    {
        var (beforeReadable, before) = ReadSettingsBytes();
        var fileBefore = Store().Load();

        try
        {
            vm.SaveSettings();
        }
        catch
        {
            var (afterReadable, after) = ReadSettingsBytes();

            // 行が設定ファイルを排他で開いている間は読めないので、比べない（その行が自分で中身を表明する）
            if (
                beforeReadable
                && afterReadable
                && !(
                    before is null
                        ? after is null
                        : after is not null && before.SequenceEqual(after)
                )
            )
            {
                _violations.Add("不変条件 4：投げた設定の保存が設定 JSON を変えた");
            }

            throw;
        }

        var fileAfter = Store().Load();
        var screen = ScreenOf(vm);
        var saved = _savedScreens.GetValueOrDefault(vm);

        // 読み込む前の VM は、何を変えたか分からないので、どの欄も変えていないものとして比べる
        bool IsChanged(string path) => saved is not null && saved[path] != screen[path];

        foreach (var field in FieldsOf(vm))
        {
            var changed =
                IsChanged(field.Path) || (field.WrittenWith is { } pair && IsChanged(pair));
            var expected = changed ? screen[field.Path] : field.Read(fileBefore);
            var actual = field.Read(fileAfter);

            if (actual != expected)
            {
                _violations.Add(
                    changed
                        ? $"不変条件 4：変えた欄 {field.Path} が画面の値 {expected} でなく {actual} で残った"
                        : $"不変条件 4：変えていない欄 {field.Path} を、保存の直前の値 {expected} から {actual} へ書き換えた"
                );
            }
        }

        if (saved is not null)
        {
            _savedScreens[vm] = screen;
        }
    }

    /// <summary>設定ファイルのバイト列を読む（無ければ null・排他で開かれていて読めなければ読めない印）</summary>
    private (bool Readable, byte[]? Bytes) ReadSettingsBytes()
    {
        try
        {
            return (true, File.Exists(SettingsPath) ? File.ReadAllBytes(SettingsPath) : null);
        }
        catch (IOException)
        {
            return (false, null);
        }
    }

    /// <summary>行の本体の後に、見張った不変条件と設定 JSON の中身の不変条件をまとめて表明する</summary>
    public void AssertInvariants()
    {
        if (File.Exists(SettingsPath))
        {
            var json = File.ReadAllText(SettingsPath);
            var keys = Saves
                .Select(save => save.Value)
                .Concat(_vms.Select(entry => entry.Vm.ApiKey))
                .Where(key => !string.IsNullOrEmpty(key))
                .Distinct();

            foreach (var key in keys)
            {
                if (json.Contains(key, StringComparison.Ordinal))
                {
                    _violations.Add($"不変条件 2：API キー {key} が設定 JSON に入った");
                }
            }
        }

        _violations.Should().BeEmpty();
    }

    public void Dispose()
    {
        if (File.Exists(SettingsPath))
        {
            File.SetAttributes(SettingsPath, FileAttributes.Normal);
        }

        _folder.Dispose();
    }

    private void CheckEndpoint(ChatConnectionSettingsViewModel vm)
    {
        if (vm.ApiProvider != AiProvider.LocalLlm && vm.EffectiveEndpointOverride is not null)
        {
            _violations.Add(
                $"不変条件 3：{vm.ApiProvider} でエンドポイントの上書きの実効値 {vm.EffectiveEndpointOverride} を持つ"
            );
        }
    }
}
