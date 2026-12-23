using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class SelectionInvariantRows
{
    /// <summary>左のパネルのテーブルとリレーションの一覧が、図から外れた要素を残さず、戻った要素を出す</summary>
    private static IEnumerable<SelectionRow> DiagramListRows()
    {
        foreach (
            var (tab, pointer, slug) in new[]
            {
                (ToolboxTab.Tables, SelectionPointer.TableListItems, "tables"),
                (ToolboxTab.Relationships, SelectionPointer.RelationshipListItems, "relationships"),
            }
        )
        {
            yield return ListRow(
                    $"diagram-list-delete-and-undo-{slug}",
                    "一覧を開いたままテーブルを削除すると、そのテーブルとリレーションが一覧から消え、Undo で戻る",
                    tab
                )
                .Step(
                    "Orders を選んで削除する",
                    (MainViewModel vm) =>
                    {
                        vm.SelectedEntity = vm.Entities.Single(e => e.TableName == "Orders");
                        vm.RemoveSelectedEntityCommand.Execute(null);
                    }
                )
                .Expect("一覧は残った図と一致する", ExpectListMatchesDiagram)
                .Step("Undo", (MainViewModel vm) => vm.UndoCommand.Execute(null))
                .Expect("一覧は戻った図と一致する", ExpectListMatchesDiagram)
                .Covers(pointer, SelectionDetach.Delete, SelectionDetach.Undo);

            yield return ListRow(
                    $"diagram-list-replace-and-reload-{slug}",
                    "一覧を開いたまま図を置き換える・読み直すと、前の図の行が残らない",
                    tab
                )
                .Step(
                    "同じ Id の図を読み直す（旧 ViewModel は図から外れる）",
                    (MainViewModel vm) => vm.ReplaceDiagramFromModule(vm.ToDiagramModel())
                )
                .Expect("一覧は新しい図の要素だけを指す", ExpectListMatchesDiagram)
                .Step(
                    "空の図に置き換える",
                    (MainViewModel vm) => vm.ReplaceDiagramFromModule(new ErDiagram())
                )
                .Expect("一覧は空", ExpectListMatchesDiagram)
                .Covers(pointer, SelectionDetach.Replace, SelectionDetach.Reload);

            yield return ListRow(
                    $"diagram-list-direct-removal-{slug}",
                    "図の世代を進めずに要素が外れても、一覧に残らない",
                    tab
                )
                .Step(
                    "リレーションと Orders を、コマンドを通さずに図から外す",
                    (MainViewModel vm) =>
                    {
                        vm.Relationships.RemoveAt(0);
                        vm.Entities.RemoveAt(1);
                    }
                )
                .Expect("一覧は残った図と一致する", ExpectListMatchesDiagram)
                .Covers(pointer, SelectionDetach.Reset);

            yield return ListRow(
                    $"diagram-list-collapse-{slug}",
                    "パネルを畳んでいる間に消えたテーブルは、開き直した一覧に出ない",
                    tab
                )
                .Step("パネルを畳む", (MainViewModel vm) => vm.IsToolboxVisible = false)
                .Expect("一覧は空", ExpectListMatchesDiagram)
                .Step(
                    "Orders を削除する",
                    (MainViewModel vm) =>
                    {
                        vm.SelectedEntity = vm.Entities.Single(e => e.TableName == "Orders");
                        vm.RemoveSelectedEntityCommand.Execute(null);
                    }
                )
                .Expect("畳んでいる間は空のまま", ExpectListMatchesDiagram)
                .Step("パネルを開く", (MainViewModel vm) => vm.IsToolboxVisible = true)
                .Expect("一覧は今の図と一致する", ExpectListMatchesDiagram)
                .Covers(pointer, SelectionDetach.CollapsePanel);
        }
    }

    /// <summary>Customers と Orders の図で、一覧のタブを開いたところまでの行</summary>
    private static SelectionRow ListRow(string id, string description, ToolboxTab tab) =>
        Row(id, description)
            .Diagram(SelectionInvariantTests.Build)
            .Step("一覧のタブを開く", (MainViewModel vm) => vm.ToolboxTab = tab)
            .Expect(
                "一覧に行がある",
                (MainViewModel vm) =>
                {
                    (vm.TableListItems.Count + vm.RelationshipListItems.Count)
                        .Should()
                        .BePositive();
                    ExpectListMatchesDiagram(vm);
                }
            );

    private static void ExpectListMatchesDiagram(MainViewModel vm) =>
        DiagramListInvariant.Assert(vm, "一覧の行");
}
