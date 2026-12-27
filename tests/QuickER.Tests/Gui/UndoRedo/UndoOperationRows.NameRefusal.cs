using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Tests.TestDoubles;
using QuickER.UndoRedo;
using QuickER.ViewModels;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// プロパティパネルと列一覧の名前の欄が置けない名前を断ること（判定は検索の置換・ツールと同じ
    /// <c>NameInputRules</c>）と、前から置けない名前を持つ図の扱い
    /// </summary>
    /// <remarks>入力欄の表示が元の名前へ戻ることは、実ウィンドウの <c>PropertyPanelNameEditTests</c> が見る。</remarks>
    private static IEnumerable<UndoRow> NameRefusalRows()
    {
        foreach (
            var (id, input, reason) in new[]
            {
                ("empty", "", CodeGenStrings.NameInput_Empty),
                ("spaces", "   ", CodeGenStrings.NameInput_Empty),
                ("empty-table-part", "dbo.", CodeGenStrings.NameInput_EmptyTablePart),
                ("empty-schema-part", ".T", CodeGenStrings.NameInput_EmptyTablePart),
                ("control-character", "a\nb", CodeGenStrings.NameInput_ControlCharacter),
            }
        )
        {
            yield return Row(
                    "name-refused-table-" + id,
                    "置けないテーブル名への書き換えは、名前も履歴も変えず、理由をステータスバーに出す"
                )
                .Diagram(() => NamedDiagram("Orders", "Id"))
                .Operate(
                    UndoEntry.Tracker,
                    "EntityViewModel.TableName",
                    vm => vm.Entities[0].TableName = input
                )
                .NoHistory()
                .Check(
                    UndoStage.Operated,
                    "名前は元のまま、理由が出る",
                    vm =>
                    {
                        vm.Entities[0].TableName.Should().Be("Orders");
                        vm.StatusMessage.Should()
                            .Be(string.Format(Strings.Status_TableNameRefused, reason));
                    }
                );
        }

        foreach (
            var (id, input, reason) in new[]
            {
                ("empty", "", CodeGenStrings.NameInput_Empty),
                ("spaces", "   ", CodeGenStrings.NameInput_Empty),
                ("control-character", "a\nb", CodeGenStrings.NameInput_ControlCharacter),
            }
        )
        {
            yield return Row(
                    "name-refused-column-" + id,
                    "置けないカラム名への書き換えは、名前も履歴も変えず、理由をステータスバーに出す"
                )
                .Diagram(() => NamedDiagram("Orders", "Id"))
                .Operate(
                    UndoEntry.Tracker,
                    "ColumnViewModel.Name",
                    vm => vm.Entities[0].Columns[0].Name = input
                )
                .NoHistory()
                .Check(
                    UndoStage.Operated,
                    "名前は元のまま、テーブルとカラムを名指しした理由が出る",
                    vm =>
                    {
                        vm.Entities[0].Columns[0].Name.Should().Be("Id");
                        vm.StatusMessage.Should()
                            .Be(
                                string.Format(
                                    Strings.Status_ColumnNameRefused,
                                    reason,
                                    "Orders",
                                    "Id"
                                )
                            );
                    }
                );
        }

        yield return Row(
                "name-column-with-dot-is-allowed",
                "カラム名の . は区切りではないので、片側が空でも書き換えられる"
            )
            .Diagram(() => NamedDiagram("Orders", "Id"))
            .Operate(
                UndoEntry.Tracker,
                "ColumnViewModel.Name",
                vm => vm.Entities[0].Columns[0].Name = "Id."
            )
            .Commands(typeof(PropertyChangeCommand));

        foreach (
            var (id, table, column) in new[]
            {
                ("empty", "", ""),
                ("empty-table-part", "dbo.", "Id"),
                ("control-character", "a\nb", "c\nd"),
            }
        )
        {
            yield return Row(
                    "name-refusal-same-stored-name-is-silent-" + id,
                    "前から置けない名前を持つ図は開け、名前を変えずに確定しても断る文を出さない"
                )
                .Diagram(() => NamedDiagram(table, column))
                .Operate(
                    UndoEntry.Tracker,
                    "同じ名前（前後に空白を足した形も）で確定する",
                    vm =>
                    {
                        vm.Entities[0].TableName = table;
                        vm.Entities[0].TableName = $" {table} ";
                        vm.Entities[0].Columns[0].Name = column;
                        vm.Entities[0].Columns[0].Name = $" {column} ";
                    }
                )
                .NoHistory()
                .Check(
                    UndoStage.Operated,
                    "名前もステータスバーも変わらない",
                    vm =>
                    {
                        vm.Entities[0].TableName.Should().Be(table);
                        vm.Entities[0].Columns[0].Name.Should().Be(column);
                        vm.StatusMessage.Should().Be(NamedDiagram(table, column).StatusMessage);
                    }
                );
        }

        yield return Row(
                "name-refusal-part-empty-before-is-not-a-reason",
                "前から空だった部分は断る理由にしない（ほかの部分だけを直せる）"
            )
            .Diagram(() => NamedDiagram("dbo.", "Id"))
            .Operate(
                UndoEntry.Tracker,
                "EntityViewModel.TableName",
                vm => vm.Entities[0].TableName = "sales."
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "スキーマの部分が変わる",
                vm => vm.Entities[0].TableName.Should().Be("sales.")
            );
    }

    /// <summary>名前を指定した 1 テーブル・1 カラムの図</summary>
    private static MainViewModel NamedDiagram(string table, string column)
    {
        var vm = new MainViewModel(new StubDialogService());
        vm.ReplaceDiagramFromModule(
            new ErDiagram
            {
                Entities =
                {
                    new Entity
                    {
                        TableName = table,
                        Columns =
                        {
                            new Column { Name = column, DataType = "int" },
                        },
                    },
                },
            }
        );

        return vm;
    }
}
