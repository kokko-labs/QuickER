using System.Globalization;
using System.IO;
using System.Reflection;
using AwesomeAssertions;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>メイン画面の表示の設定の 1 欄（設定ファイルの欄と、VM の対応するプロパティ）</summary>
/// <param name="Section">設定のセクションの型</param>
/// <param name="Name">セクションのプロパティの名前</param>
/// <param name="Changed">既定でない値</param>
/// <param name="Another">
/// 既定でも <paramref name="Changed"/> でもない値（真偽値の欄には無いので null にし、既定の値で代える）
/// </param>
/// <param name="Apply">VM の対応するプロパティへ、設定ファイルの欄の値を入れる</param>
internal sealed record ViewSettingsField(
    Type Section,
    string Name,
    object Changed,
    object? Another,
    Action<MainViewModel, object?> Apply
)
{
    /// <summary>欄の名前（<c>{セクションの型}.{プロパティ}</c>）</summary>
    public string Key => $"{Section.Name}.{Name}";

    /// <summary><see cref="Changed"/> と違う値</summary>
    public object? Other => Another ?? Default;

    /// <summary>設定の型の既定の値</summary>
    public object? Default => Property.GetValue(Activator.CreateInstance(Section));

    private PropertyInfo Property =>
        Section.GetProperty(Name)
        ?? throw new InvalidOperationException($"{Section.Name} に {Name} が無い");

    /// <summary>設定から欄を読む</summary>
    public object? Read(GuiAppSettings settings) => Property.GetValue(SectionOf(settings));

    /// <summary>設定の欄へ書く</summary>
    public void Write(GuiAppSettings settings, object? value) =>
        Property.SetValue(SectionOf(settings), value);

    private object SectionOf(GuiAppSettings settings) =>
        typeof(GuiAppSettings)
            .GetProperties()
            .Single(property => property.PropertyType == Section)
            .GetValue(settings)!;
}

/// <summary>
/// 自動保存が、メイン画面の表示の設定のうち、利用者が変えた欄だけを書くことを検証するテストクラス
/// </summary>
/// <remarks>
/// 自動保存は間を置いて何度も走り、設定ファイルはほかの QuickER のプロセスも書く。画面の値を全部書くと、読めなかったときの
/// 既定値や開いた時点の古い値で、触っていない欄を上書きする。欄は設定の型から数え、起きごとごとに全部の欄を流す。
/// </remarks>
public sealed class ViewSettingsPersistenceTests : IDisposable
{
    /// <summary>変えていない欄がファイルの値から変わったときの、失敗の文に出る理由</summary>
    private const string Untouched = "利用者が変えていない欄は、設定ファイルの値のまま残す";

    private readonly TestTempFolder _folder = new();

    /// <summary>欄の宣言</summary>
    internal static IReadOnlyList<ViewSettingsField> Fields { get; } =
    [
        new(
            typeof(DiagramViewSettings),
            nameof(DiagramViewSettings.ShowColumnDescriptions),
            true,
            null,
            (vm, value) => vm.ShowColumnDescriptionsInDiagram = (bool)value!
        ),
        new(
            typeof(DiagramViewSettings),
            nameof(DiagramViewSettings.ShowNullability),
            false,
            null,
            (vm, value) => vm.ShowNullabilityInDiagram = (bool)value!
        ),
        new(
            typeof(DiagramViewSettings),
            nameof(DiagramViewSettings.IsCompactView),
            true,
            null,
            (vm, value) => vm.IsCompactViewInDiagram = (bool)value!
        ),
        new(
            typeof(PanelVisibilitySettings),
            nameof(PanelVisibilitySettings.IsToolboxVisible),
            false,
            null,
            (vm, value) => vm.IsToolboxVisible = (bool)value!
        ),
        new(
            typeof(PanelVisibilitySettings),
            nameof(PanelVisibilitySettings.IsPropertyPanelVisible),
            false,
            null,
            (vm, value) => vm.IsPropertyPanelVisible = (bool)value!
        ),
        new(
            typeof(PanelVisibilitySettings),
            nameof(PanelVisibilitySettings.ToolboxTab),
            nameof(ToolboxTab.Tables),
            nameof(ToolboxTab.Relationships),
            (vm, value) => vm.ToolboxTab = Enum.Parse<ToolboxTab>((string)value!)
        ),
        new(
            typeof(PanelVisibilitySettings),
            nameof(PanelVisibilitySettings.ToolboxWidth),
            280d,
            340d,
            (vm, value) => vm.ToolboxWidth = (double)value!
        ),
        new(
            typeof(PanelVisibilitySettings),
            nameof(PanelVisibilitySettings.PropertyPanelWidth),
            420d,
            480d,
            (vm, value) => vm.PropertyPanelWidth = (double)value!
        ),
    ];

    /// <summary>欄の名前</summary>
    public static TheoryData<string> FieldKeys()
    {
        var keys = new TheoryData<string>();

        foreach (var field in Fields)
        {
            keys.Add(field.Key);
        }

        return keys;
    }

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Fact(DisplayName = "表示の設定の欄の宣言は、設定の型から数えた欄と一致する")]
    public void Fields_MatchSettingsTypes()
    {
        Type[] sections = [typeof(DiagramViewSettings), typeof(PanelVisibilitySettings)];

        Fields
            .Select(field => field.Key)
            .Should()
            .BeEquivalentTo(
                sections.SelectMany(section =>
                    section
                        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .Select(property => $"{section.Name}.{property.Name}")
                ),
                "設定に欄を足したら、ここへ宣言を足す"
            );
        Fields
            .Where(field =>
                Equals(field.Changed, field.Default) || Equals(field.Changed, field.Other)
            )
            .Select(field => field.Key)
            .Should()
            .BeEmpty("既定か、もう 1 つの値と同じだと、上書きされたことが見えない");
    }

    [Theory(
        DisplayName = "開くときに設定を読めなかった画面は、何も変えなければ、自動保存で欄を書き換えない"
    )]
    [MemberData(nameof(FieldKeys))]
    public void OpenUnreadable_KeepsField(string key) =>
        Check(
            key,
            field =>
            {
                Seed();
                var vm = OpenWhileUnreadable();

                vm.AutoSave();

                field.Read(Load()).Should().Be(field.Changed, Untouched);
            }
        );

    [Theory(
        DisplayName = "開くときに設定を読めなかった画面で 1 つの欄を変えると、自動保存はその欄だけを書く"
    )]
    [MemberData(nameof(FieldKeys))]
    public void OpenUnreadableThenEdit_WritesOnlyThatField(string key) =>
        Check(
            key,
            field =>
            {
                Seed();
                Rewrite(field, field.Other);
                var vm = OpenWhileUnreadable();
                field.Apply(vm, field.Changed);

                vm.AutoSave();

                var saved = Load();
                field.Read(saved).Should().Be(field.Changed, "変えた欄は書く");
                Fields
                    .Where(other => other != field)
                    .Select(other => Describe(other, other.Read(saved)))
                    .Should()
                    .Equal(
                        Fields
                            .Where(other => other != field)
                            .Select(other => Describe(other, other.Changed)),
                        Untouched
                    );
            }
        );

    [Theory(
        DisplayName = "開いた後にほかから書き換えられた欄は、画面で変えなければ、自動保存で元へ戻さない"
    )]
    [MemberData(nameof(FieldKeys))]
    public void ChangedElsewhere_KeepsField(string key) =>
        Check(
            key,
            field =>
            {
                Seed();
                var vm = Open();
                Rewrite(field, field.Other);

                vm.AutoSave();

                field.Read(Load()).Should().Be(field.Other, Untouched);
            }
        );

    [Theory(
        DisplayName = "変えた欄は自動保存で書かれ、その後にほかから書き換えられたら、次の自動保存で戻さない"
    )]
    [MemberData(nameof(FieldKeys))]
    public void SavedThenChangedElsewhere_KeepsField(string key) =>
        Check(
            key,
            field =>
            {
                Seed();
                var vm = Open();
                field.Apply(vm, field.Other);

                vm.AutoSave();

                field.Read(Load()).Should().Be(field.Other, "変えた欄は書く");
                Rewrite(field, field.Changed);

                vm.AutoSave();

                field.Read(Load()).Should().Be(field.Changed, Untouched);
            }
        );

    [Theory(DisplayName = "書けなかった自動保存の変更は、書けるようになった後の自動保存で書かれる")]
    [MemberData(nameof(FieldKeys))]
    public void SaveFailedThenRetried_WritesField(string key) =>
        Check(
            key,
            field =>
            {
                Seed();
                var vm = Open();
                field.Apply(vm, field.Other);

                using (LockSettings())
                {
                    vm.AutoSave();
                }

                field.Read(Load()).Should().Be(field.Changed, "読めない間は書かない");

                vm.AutoSave();

                field
                    .Read(Load())
                    .Should()
                    .Be(field.Other, "書けなかった変更は、変えたままとして残す");
            }
        );

    [Fact(
        DisplayName = "開いている文書の情報は、開くときに設定を読めなかった画面でも、自動保存のたびに書かれる"
    )]
    public void OpenUnreadable_WritesCurrentDocument()
    {
        Seed(
            new CurrentDocumentSettings
            {
                FilePath = Path.Combine(_folder.Path, "before.json"),
                LastKnownHash = "before",
                IsDirty = true,
                AutoSaveHash = "before",
            }
        );
        var vm = OpenWhileUnreadable();

        vm.AutoSave();

        Load()
            .CurrentDocument.Should()
            .BeEquivalentTo(
                new CurrentDocumentSettings
                {
                    FilePath = null,
                    LastKnownHash = null,
                    IsDirty = false,
                    AutoSaveHash = DocumentContentHash.ComputeForBytes(
                        File.ReadAllBytes(AutoSavePath)
                    ),
                },
                "自動保存の図と対の情報なので、図を書くたびに書く"
            );
    }

    private string AutoSavePath => Path.Combine(_folder.Path, "last_diagram.json");

    private string SettingsPath => Path.Combine(_folder.Path, GuiAppSettingsStore.DefaultFileName);

    /// <summary>欄の名前から宣言を引いて流す</summary>
    private static void Check(string key, Action<ViewSettingsField> body) =>
        body(Fields.Single(field => field.Key == key));

    /// <summary>全部の欄が既定でない値の設定ファイルを書く</summary>
    private void Seed(CurrentDocumentSettings? currentDocument = null)
    {
        var settings = new GuiAppSettings();

        if (currentDocument is not null)
        {
            settings.CurrentDocument = currentDocument;
        }

        foreach (var field in Fields)
        {
            field.Write(settings, field.Changed);
        }

        Save(settings);
    }

    /// <summary>設定ファイルの 1 欄だけを、画面を通さずに書き換える</summary>
    private void Rewrite(ViewSettingsField field, object? value)
    {
        var settings = Load();
        field.Write(settings, value);
        Save(settings);
    }

    private void Save(GuiAppSettings settings) =>
        new GuiAppSettingsStore(_folder.Path).Save(settings).Should().BeTrue();

    /// <summary>設定ファイルを、画面とは別のストアで読み直す</summary>
    private GuiAppSettings Load()
    {
        var store = new GuiAppSettingsStore(_folder.Path);
        var settings = store.Load();
        store.LastLoadUnavailable.Should().BeFalse("確かめる側は読める");
        return settings;
    }

    /// <summary>設定ファイルを読み書きできない間を作る</summary>
    private FileStream LockSettings() =>
        new(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);

    /// <summary>設定ファイルを読めない間に開き、開いた後に読めるようにする</summary>
    private MainViewModel OpenWhileUnreadable()
    {
        using (LockSettings())
        {
            return Open();
        }
    }

    /// <summary>起動と同じ順で VM を作り、設定を復元する</summary>
    private MainViewModel Open()
    {
        var vm = new MainViewModel(new StubDialogService());
        vm.UsePersistenceForTests(new GuiAppSettingsStore(_folder.Path), AutoSavePath);
        vm.DisableFileWatchingForTests();
        vm.Initialize();
        return vm;
    }

    private static string Describe(ViewSettingsField field, object? value) =>
        $"{field.Key}={Convert.ToString(value, CultureInfo.InvariantCulture)}";
}
