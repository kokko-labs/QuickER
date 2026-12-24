using System.IO;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class SelectionInvariantRows
{
    /// <summary>リレーションの作成モードは、図を置き換えると始点の有無に依らず解け、図の中の編集では続く</summary>
    /// <remarks>
    /// 始点の有無 × 図の変わり方の表。始点を選ぶ前のモードは図の要素を指さないので、始点の解除（図から外れた要素の後始末）では解けない。
    /// 残ると、置き換えた後の図で表を 2 回クリックしただけでリレーションができる。
    /// 始点を選んだ後の削除・Undo・モジュールの置換・パネルを畳むは <see cref="RelationshipModeRows"/> と <see cref="ReloadRows"/> にある。
    /// </remarks>
    private static IEnumerable<SelectionRow> RelationshipModeRouteRows()
    {
        yield return ModeRouteRow(
            "without-source-new-diagram",
            "新規作成する",
            hasSource: false,
            SelectionDetach.Replace,
            staysInMode: false,
            vm => vm.NewDiagramCommand.Execute(null)
        );
        yield return ModeRouteRow(
            "with-source-new-diagram",
            "新規作成する",
            hasSource: true,
            SelectionDetach.Replace,
            staysInMode: false,
            vm => vm.NewDiagramCommand.Execute(null)
        );
        yield return ModeRouteRow(
            "without-source-module-replace",
            "図を丸ごと置き換える（取込と機能モジュールの経路）",
            hasSource: false,
            SelectionDetach.Replace,
            staysInMode: false,
            vm => vm.ReplaceDiagramFromModule(TwoTables("C", "D"))
        );
        yield return ModeRouteRow(
            "without-source-hide-toolbox",
            "ツールボックスを畳む",
            hasSource: false,
            SelectionDetach.CollapsePanel,
            staysInMode: false,
            vm => vm.IsToolboxVisible = false
        );
        yield return ModeRouteRow(
            "without-source-remove-table",
            "テーブルを削除する",
            hasSource: false,
            SelectionDetach.Delete,
            staysInMode: true,
            vm =>
            {
                vm.SelectedEntity = vm.Entities[1];
                vm.RemoveSelectedEntityCommand.Execute(null);
            }
        );
        yield return ModeRouteRow(
            "without-source-undo-table-addition",
            "テーブルを追加して取り消す",
            hasSource: false,
            SelectionDetach.Undo,
            staysInMode: true,
            vm =>
            {
                vm.AddEntityCommand.Execute(null);
                vm.UndoCommand.Execute(null);
            }
        );

        foreach (var hasSource in new[] { false, true })
        {
            foreach (var reload in new[] { false, true })
            {
                yield return ModeFileRow(hasSource, reload);
            }
        }
    }

    /// <summary>A・B の図で作成モードにして、図を変える行</summary>
    private static SelectionRow ModeRouteRow(
        string id,
        string route,
        bool hasSource,
        SelectionDetach detach,
        bool staysInMode,
        Action<MainViewModel> change
    ) =>
        Row(
                "relationship-mode-" + id,
                $"リレーションの作成モード（始点{(hasSource ? "あり" : "なし")}）で{route}と、モードは{(staysInMode ? "続く" : "解ける")}"
            )
            .Diagram(() =>
            {
                var vm = new MainViewModel(new StubDialogService());
                vm.ReplaceDiagramFromModule(TwoTables("A", "B"));

                return vm;
            })
            .Step("作成モードにする", (MainViewModel vm) => StartMode(vm, hasSource))
            .Step(route, change)
            .Expect(
                staysInMode ? "作成モードは続く" : "作成モードが解け、始点は無い",
                (MainViewModel vm) =>
                {
                    vm.IsRelationshipMode.Should().Be(staysInMode);
                    vm.PendingRelationshipSource.Should().BeNull();
                }
            )
            .Covers(Mode(hasSource), detach);

    /// <summary>作成モードの間に、図のファイルを開く・外部変更で自動再読込する行</summary>
    private static SelectionRow ModeFileRow(bool hasSource, bool reload)
    {
        var files = new RecordingFileDialogService();
        var route = reload ? "外部変更を自動再読込する" : "図のファイルを開く";

        return Row(
                $"relationship-mode-{(hasSource ? "with" : "without")}-source-{(reload ? "auto-reload" : "open-file")}",
                $"リレーションの作成モード（始点{(hasSource ? "あり" : "なし")}）で{route}と、モードは解ける"
            )
            .Diagram(() => new MainViewModel(new StubDialogService(), files: files))
            .Step(
                "作成モードで" + route,
                (MainViewModel vm) =>
                {
                    using var folder = new TestTempFolder();
                    var path = Path.Combine(folder.Path, "diagram.json");
                    files.OpenResult = new(path, 1);
                    vm.UsePersistenceForTests(
                        new GuiAppSettingsStore(folder.Path),
                        Path.Combine(folder.Path, "last_diagram.json")
                    );
                    vm.DisableFileWatchingForTests();
                    JsonStorageService.SaveAtomic(path, Document("A", "B"));
                    vm.OpenCommand.Execute(null);
                    StartMode(vm, hasSource);

                    var changed = JsonStorageService.SaveAtomic(path, Document("C", "D"));

                    if (reload)
                    {
                        vm.RaiseExternalChangeForTests(
                            DocumentFileChangeKind.Modified,
                            DocumentContentHash.ComputeForText(changed)
                        );
                    }
                    else
                    {
                        vm.OpenCommand.Execute(null);
                    }
                }
            )
            .Expect(
                "新しい図になり、作成モードが解け、始点は無い",
                (MainViewModel vm) =>
                {
                    vm.Entities.Select(entity => entity.TableName).Should().Equal("C", "D");
                    vm.IsRelationshipMode.Should().BeFalse();
                    vm.PendingRelationshipSource.Should().BeNull();
                }
            )
            .Covers(Mode(hasSource), SelectionDetach.Reload);

        static DiagramDocument Document(string first, string second) =>
            new() { Schema = TwoTables(first, second) };
    }

    private static SelectionPointer Mode(bool hasSource) =>
        hasSource
            ? SelectionPointer.PendingRelationshipSource
            : SelectionPointer.IsRelationshipMode;

    private static void StartMode(MainViewModel vm, bool hasSource)
    {
        vm.StartAddOneToManyCommand.Execute(null);

        if (hasSource)
        {
            vm.OnEntityClicked(vm.Entities[0]);
            vm.PendingRelationshipSource.Should().BeSameAs(vm.Entities[0]);
        }

        vm.IsRelationshipMode.Should().BeTrue();
    }

    private static ErDiagram TwoTables(string first, string second) =>
        new()
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity { TableName = first },
                new Entity { TableName = second },
            },
        };
}
