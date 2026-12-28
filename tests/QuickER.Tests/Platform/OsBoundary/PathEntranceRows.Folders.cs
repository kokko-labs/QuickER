using System.IO;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Tests.AI.Mock.Dialog;
using QuickER.Tests.Db.UI.ConnectionDialog;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Platform.OsBoundary.PathEntrance;
using static QuickER.Tests.Platform.OsBoundary.PathOutcome;
using static QuickER.Tests.Platform.OsBoundary.PathShape;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>パスの入口の表：利用者が手で打てるパスの欄（モックフォルダ・モックプロジェクトの出力フォルダ・C# 生成の出力先・SQLite のファイル）</summary>
internal static partial class PathEntranceRows
{
    /// <summary>欄 × パスの書き方の全部の組</summary>
    /// <remarks>
    /// <para>
    /// モックの 2 つの欄はフルパスだけを受ける。アプリの作業フォルダを基準に解決すると、思わぬ場所へ書くか、生成の最後の
    /// ビルドで失敗する。
    /// </para>
    /// <para>
    /// C# 生成の出力先は特性の固定（文書に定めが無い今の振る舞い）：相対パスも受け、アプリの作業フォルダを基準に書く。
    /// SQLite の行の相対パスは無いファイルなので、ファイルの有無の検査が断る。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<PathEntranceCase>> FolderRows() =>
        FieldRows()
            .Append(
                Row(
                    "field-mockoutputfolderfield-absolute-padded",
                    "モックプロジェクトの出力フォルダは、フルパスの前後に空白があっても先へ進める（生成は前後の空白を除いて使う）",
                    MockOutputFolderField,
                    Absolute,
                    Accepted,
                    o => EnterPath(o, MockOutputFolderField, Absolute, padding: "  "),
                    _ => { }
                )
            );

    private static IEnumerable<ScenarioRow<PathEntranceCase>> FieldRows() =>
        from entrance in new[]
        {
            MockFolderField,
            MockOutputFolderField,
            CodegenOutputField,
            SqliteFileField,
        }
        from shape in new[]
        {
            Absolute,
            PlainRelative,
            DriveRelative,
            RootRelative,
            EmptyOrWhitespace,
        }
        let accepted = shape is Absolute
            || (entrance is CodegenOutputField && shape is not EmptyOrWhitespace)
        select Row(
            $"field-{entrance}-{shape}".ToLowerInvariant(),
            $"利用者が {entrance} に {shape} の形のパスを入れると、{(accepted ? "先へ進める" : "始める前に断り、理由を画面に出す")}",
            entrance,
            shape,
            accepted ? Accepted : Rejected,
            o => EnterPath(o, entrance, shape),
            o =>
            {
                if (!accepted && shape is not EmptyOrWhitespace)
                {
                    o.Reason.Should().NotBeNullOrWhiteSpace("断った理由を画面に出す");
                }
            }
        );

    /// <summary>欄へパスを入れ、先へ進めるかを返す</summary>
    private static object EnterPath(
        PathObservation o,
        PathEntrance entrance,
        PathShape shape,
        string padding = ""
    )
    {
        var full = Path.Combine(o.TempFolder, "field.db");
        var path = shape switch
        {
            Absolute => full,
            PlainRelative => @"quicker-no-such-folder\field.db",
            DriveRelative => Path.GetPathRoot(full)![..2] + @"quicker-no-such-folder\field.db",
            RootRelative => @"\quicker-no-such-folder\field.db",
            _ => "  ",
        };
        path = padding + path + padding;

        switch (entrance)
        {
            case MockFolderField:
            {
                using var h = new MockDialogHarness();
                var vm = h.CreateApiKeyReady(setMockFolder: false);
                vm.MockFolder = path;
                o.Reason = vm.StatusMessage;
                return vm.StartConversationCommand.CanExecute(null);
            }
            case MockOutputFolderField:
            {
                using var h = new MockDialogHarness();
                var vm = h.Create();
                h.PrepareGenerationAsync(vm).GetAwaiter().GetResult();
                vm.OutputFolder = path;
                o.Reason = vm.MockGenDisabledReason;
                return vm.CanGenerateMockProject;
            }
            case CodegenOutputField:
            {
                var vm = new CSharpGenerationDialogViewModel(
                    new CSharpGenerationSettingsStore(Path.Combine(o.TempFolder, "settings"))
                )
                {
                    RootNamespace = "Sample",
                    OutputPath = path,
                };
                vm.OkCommand.Execute(null);
                o.Reason = vm.StatusMessage;
                return vm.Result is not null;
            }
            default:
            {
                File.WriteAllBytes(full, []);
                using var h = new ConnectionDialogHarness();
                var vm = h.CreateSqlite();
                vm.FilePath = path;
                vm.OkCommand.Execute(null);
                o.Reason = vm.StatusMessage;
                return vm.Result is not null;
            }
        }
    }
}
