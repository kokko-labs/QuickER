using AwesomeAssertions;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class SelectionInvariantRows
{
    /// <summary>検索結果は一致した箇所の単位で、外れた列・変わった名前を指さず、フォーカスは同じ箇所を保つ</summary>
    /// <remarks>
    /// 図は <see cref="SelectionInvariantTests.Build"/>。「Id」の一致は Customers.Id・Orders.Id・Orders.CustomerId の 3 件。
    /// </remarks>
    private static IEnumerable<SelectionRow> SearchMatchRows()
    {
        yield return Row(
                "search-column-delete-before-focus-keeps-focus-on-same-match",
                "フォーカスより前の列を削除すると、その列の結果だけが外れ、フォーカスは同じ箇所を指し続ける"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step("「Id」で検索し、3 件目まで進める", (MainViewModel vm) => SearchAndAdvance(vm, 2))
            .Expect(
                "3 件目を指す",
                (MainViewModel vm) => ExpectFocus(vm, "3/3", "Orders (CustomerId)")
            )
            .Step(
                "2 件目の列（Orders.Id）を削除する",
                (MainViewModel vm) => vm.RemoveColumnCommand.Execute(vm.Entities[1].Columns[0])
            )
            .Expect(
                "位置だけが詰まる",
                (MainViewModel vm) => ExpectFocus(vm, "2/2", "Orders (CustomerId)")
            )
            .Step("次へ進む", (MainViewModel vm) => vm.GoToNextMatchCommand.Execute(null))
            .Expect(
                "見せた箇所の次（先頭）へ進む",
                (MainViewModel vm) => ExpectFocus(vm, "1/2", "Customers (Id)")
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Delete);

        yield return Row(
                "search-column-delete-at-focus-shows-next-match-without-skipping",
                "フォーカス中の列を削除すると次の箇所へ移り、次へ進むとその箇所を飛ばさずに見せる"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step("「Id」で検索し、2 件目まで進める", (MainViewModel vm) => SearchAndAdvance(vm, 1))
            .Expect("2 件目を指す", (MainViewModel vm) => ExpectFocus(vm, "2/3", "Orders (Id)"))
            .Step(
                "その列を削除する",
                (MainViewModel vm) => vm.RemoveColumnCommand.Execute(vm.Entities[1].Columns[0])
            )
            .Expect(
                "次の箇所へ移るが、選択は動かさない",
                (MainViewModel vm) =>
                {
                    ExpectFocus(vm, "2/2", "Orders (CustomerId)");
                    vm.SelectedColumn.Should().BeNull("削除した列の選択が解けただけ");
                }
            )
            .Step("次へ進む", (MainViewModel vm) => vm.GoToNextMatchCommand.Execute(null))
            .Expect(
                "まだ見せていない箇所を見せる",
                (MainViewModel vm) =>
                {
                    ExpectFocus(vm, "2/2", "Orders (CustomerId)");
                    vm.SelectedColumn.Should().BeSameAs(vm.Entities[1].Columns[0]);
                }
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Delete);

        yield return Row(
                "search-column-delete-of-last-match-clears-focus",
                "最後の 1 件の列を削除すると、結果もフォーカスも無くなる"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step("「CustomerId」で検索する", (MainViewModel vm) => vm.SearchQuery = "CustomerId")
            .Step(
                "その列を削除する",
                (MainViewModel vm) => vm.RemoveColumnCommand.Execute(vm.Entities[1].Columns[1])
            )
            .Expect("結果は 0 件", (MainViewModel vm) => ExpectFocus(vm, "0/0", null))
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Delete);

        yield return Row(
                "search-column-add-undo-prunes-its-matches",
                "列の追加を Undo すると、その列の結果が外れる"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step(
                "Orders に列を足し、その名前で検索する",
                (MainViewModel vm) =>
                {
                    vm.SelectedEntity = vm.Entities[1];
                    vm.AddColumnCommand.Execute(null);
                    vm.SearchQuery = "NewColumn";
                }
            )
            .Expect(
                "足した列を指す",
                (MainViewModel vm) => ExpectFocus(vm, "1/1", "Orders (NewColumn)")
            )
            .Step("Undo", (MainViewModel vm) => vm.UndoCommand.Execute(null))
            .Expect("結果は 0 件", (MainViewModel vm) => ExpectFocus(vm, "0/0", null))
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Undo);

        yield return Row(
                "search-columns-reset-prunes-only-that-table",
                "列の一覧が Reset されると、そのテーブルの列の結果だけが外れ、並べ替えでは外れない"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step("「Id」で検索する", (MainViewModel vm) => vm.SearchQuery = "Id")
            .Step(
                "Orders の列を並べ替える",
                (MainViewModel vm) => vm.Entities[1].Columns.Move(1, 0)
            )
            .Expect("何も外れない", (MainViewModel vm) => ExpectFocus(vm, "1/3", "Customers (Id)"))
            .Step(
                "Orders の列の一覧を Reset する",
                (MainViewModel vm) => vm.Entities[1].Columns.Clear()
            )
            .Expect(
                "Customers の列は残る",
                (MainViewModel vm) => ExpectFocus(vm, "1/1", "Customers (Id)")
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Reset);

        yield return Row(
                "search-overlay-open-rename-and-undo-refresh-matches",
                "検索を開いている間は、名前の変更と Undo / Redo のたびに結果を取り直し、視点は動かさない"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step(
                "検索を開き、「Id」で検索して 2 件目まで進める",
                context =>
                {
                    context.Vm.OpenSearchCommand.Execute(null);
                    SearchAndAdvance(context.Vm, 1);
                    context.Remember("jumps", 0);
                    context.Vm.ScrollToEntityRequested += (_, _) =>
                        context.Remember("jumps", context.Recall<int>("jumps") + 1);
                }
            )
            .Step(
                "テーブル Orders を OrdersId に変える（フォーカスより前に一致が増える）",
                (MainViewModel vm) => vm.Entities[1].TableName = "OrdersId"
            )
            .Expect(
                "表示の名前も位置も今の図に合い、フォーカスは同じ箇所のまま",
                (MainViewModel vm) =>
                {
                    ExpectFocus(vm, "3/4", "OrdersId (Id)");
                    vm.SearchResults[1].DisplayText.Should().Be("OrdersId");
                }
            )
            .Step(
                "フォーカス中の列 Id を Code に変える（その箇所の一致が無くなる）",
                (MainViewModel vm) => vm.Entities[1].Columns[0].Name = "Code"
            )
            .Expect(
                "図の並びで次の箇所へ移る",
                (MainViewModel vm) => ExpectFocus(vm, "3/3", "OrdersId (CustomerId)")
            )
            .Step("Undo", (MainViewModel vm) => vm.UndoCommand.Execute(null))
            .Expect(
                "戻った一致が現れ、フォーカスは移った先のまま",
                (MainViewModel vm) => ExpectFocus(vm, "4/4", "OrdersId (CustomerId)")
            )
            .Step("Redo", (MainViewModel vm) => vm.RedoCommand.Execute(null))
            .Expect(
                "一致が消える",
                (MainViewModel vm) => ExpectFocus(vm, "3/3", "OrdersId (CustomerId)")
            )
            .Step(
                "最後の箇所の列 CustomerId を Buyer に変える",
                (MainViewModel vm) => vm.Entities[1].Columns[1].Name = "Buyer"
            )
            .Expect(
                "次が無いので最後の結果へ移り、どの取り直しでも視点は動いていない",
                context =>
                {
                    ExpectFocus(context.Vm, "2/2", "OrdersId");
                    context.Recall<int>("jumps").Should().Be(0);
                }
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Undo);

        yield return Row(
                "search-overlay-open-moved-focus-is-shown-before-advancing",
                "名前の変更でフォーカスが別の箇所へ移ると、次へ進むとその箇所を飛ばさずに見せる"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step(
                "検索を開いて「Id」で検索する",
                (MainViewModel vm) =>
                {
                    vm.OpenSearchCommand.Execute(null);
                    vm.SearchQuery = "Id";
                }
            )
            .Step(
                "フォーカス中の列 Customers.Id を Code に変える",
                (MainViewModel vm) => vm.Entities[0].Columns[0].Name = "Code"
            )
            .Expect(
                "次の箇所へ移るが、選択は動かさない",
                (MainViewModel vm) =>
                {
                    ExpectFocus(vm, "1/2", "Orders (Id)");
                    vm.SelectedEntity.Should().BeSameAs(vm.Entities[0]);
                }
            )
            .Step("次へ進む", (MainViewModel vm) => vm.GoToNextMatchCommand.Execute(null))
            .Expect(
                "まだ見せていない箇所を見せる",
                (MainViewModel vm) =>
                {
                    ExpectFocus(vm, "1/2", "Orders (Id)");
                    vm.SelectedEntity.Should().BeSameAs(vm.Entities[1]);
                }
            )
            .Step("もう一度次へ進む", (MainViewModel vm) => vm.GoToNextMatchCommand.Execute(null))
            .Expect(
                "見せた後は進む",
                (MainViewModel vm) => ExpectFocus(vm, "2/2", "Orders (CustomerId)")
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Reset);

        yield return Row(
                "search-bulk-delete-notifies-current-list-once",
                "複数のテーブルをまとめて削除すると、候補リストへの通知は終わりの 1 回で、そのときの一覧を渡す"
            )
            .Diagram(FourTablesDiagram)
            .Step(
                "「Table」で検索し、通知を数え始める",
                context =>
                {
                    context.Vm.SearchQuery = "Table";
                    var notified = new List<int>();
                    context.Remember("notified", notified);
                    context.Vm.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(MainViewModel.SearchResults))
                        {
                            notified.Add(context.Vm.SearchResults.Count);
                        }
                    };
                }
            )
            .Step(
                "3 つのテーブルを選んで削除する",
                (MainViewModel vm) =>
                {
                    vm.SelectAllEntitiesCommand.Execute(null);
                    vm.Entities[3].IsSelected = false;
                    vm.DeleteSelectedCommand.Execute(null);
                }
            )
            .Expect(
                "残った 1 件を 1 回だけ通知する",
                context =>
                {
                    ExpectFocus(context.Vm, "1/1", "TableD");
                    context.Recall<List<int>>("notified").Should().Equal(1);
                }
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Delete);

        yield return Row(
                "search-overlay-open-unchanged-matches-keep-list",
                "一致に関わらない変更では結果の一覧を差し替えず、検索を閉じている間は取り直さない"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step(
                "検索を開いて「Id」で検索する",
                context =>
                {
                    context.Vm.OpenSearchCommand.Execute(null);
                    context.Vm.SearchQuery = "Id";
                    context.Remember("list", context.Vm.SearchResults);
                }
            )
            .Step("説明を変える", (MainViewModel vm) => vm.Entities[0].Description = "x")
            .Expect(
                "同じ一覧のまま（候補リストのスクロール位置を保つ）",
                context =>
                    context
                        .Vm.SearchResults.Should()
                        .BeSameAs(context.Recall<IReadOnlyList<EntitySearchResult>>("list"))
            )
            .Step(
                "検索を閉じて列 CustomerId を Buyer に変える",
                (MainViewModel vm) =>
                {
                    vm.CloseSearchCommand.Execute(null);
                    vm.Entities[1].Columns[1].Name = "Buyer";
                }
            )
            .Expect(
                "閉じている間は取り直さない",
                context =>
                    context
                        .Vm.SearchResults.Should()
                        .BeSameAs(context.Recall<IReadOnlyList<EntitySearchResult>>("list"))
            )
            .Step("開き直す", (MainViewModel vm) => vm.OpenSearchCommand.Execute(null))
            .Expect(
                "開いたときに今の図で取り直す",
                (MainViewModel vm) => ExpectFocus(vm, "1/2", "Customers (Id)")
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Reset);
    }

    /// <summary>一括更新が途中の例外で終わっても、検索結果は例外の時点の図に追いつき、以後の変更にも追従する</summary>
    private static IEnumerable<SelectionRow> SearchBulkFailureRows()
    {
        yield return Row(
                "search-bulk-update-failure-still-refreshes-results",
                "一括更新の途中で例外が起きても、取り直しの保留が残らず、結果は今の図を指す"
            )
            .Diagram(SelectionInvariantTests.Build)
            .Step(
                "検索を開いて「Id」で 3 件目まで進める",
                (MainViewModel vm) =>
                {
                    vm.OpenSearchCommand.Execute(null);
                    SearchAndAdvance(vm, 2);
                }
            )
            .Step(
                "一括更新の中で、列の削除と名前の変更をしてから失敗する",
                (MainViewModel vm) =>
                {
                    var failing = () =>
                        vm.RunBulkDiagramUpdate(() =>
                        {
                            vm.RemoveColumnCommand.Execute(vm.Entities[1].Columns[0]);
                            vm.Entities[0].Columns[0].Name = "Key";

                            throw new InvalidOperationException("途中で失敗");
                        });
                    failing.Should().Throw<InvalidOperationException>();
                }
            )
            .Expect(
                "残った 1 件を指す",
                (MainViewModel vm) => ExpectFocus(vm, "1/1", "Orders (CustomerId)")
            )
            .Step(
                "一括更新の外で名前を戻す",
                (MainViewModel vm) => vm.Entities[0].Columns[0].Name = "Id"
            )
            .Expect(
                "すぐに取り直す",
                (MainViewModel vm) => ExpectFocus(vm, "2/2", "Orders (CustomerId)")
            )
            .Covers(SelectionPointer.SearchResults, SelectionDetach.Delete);
    }

    /// <summary>「Id」で検索し、指定の回数だけ次へ進める</summary>
    private static void SearchAndAdvance(MainViewModel vm, int steps)
    {
        vm.SearchQuery = "Id";

        for (var i = 0; i < steps; i++)
        {
            vm.GoToNextMatchCommand.Execute(null);
        }
    }

    /// <summary>件数の表示と、フォーカス中の結果の表示（無ければ null）を確かめる</summary>
    private static void ExpectFocus(MainViewModel vm, string count, string? display)
    {
        vm.MatchCountText.Should().Be(count);
        (vm.SelectedSearchResult?.DisplayText).Should().Be(display);
    }
}
