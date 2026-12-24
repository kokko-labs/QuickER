using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.UndoRedo;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>
    /// テーブル名・カラム名の置換：1 件ずつは名前 1 つにつき履歴 1 件、一括は選んだ数に依らず履歴 1 件で、
    /// 名前付きクエリの条件も名前と一緒に戻る。置けない名前・取り消し・見せていない一致では何も変わらない
    /// </summary>
    private static IEnumerable<UndoRow> ReplaceRows()
    {
        yield return Row(
                "replace-all-renames-tables-columns-and-conditions-in-one-step",
                "一括の置換は、テーブル名・カラム名をまとめて履歴 1 件で変え、条件も追従し、古い名前が残った箇所を全部知らせる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "Customer を Client（前後に空白つき）に置き換える用意をする",
                vm =>
                {
                    Find(vm, " customer ", " Client ");
                    Remember(vm, "scans", vm.SearchScanCountForTests);
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（全部選んで確定）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(RenameElementsCommand))
            .Check(
                UndoStage.Operated,
                "一致した名前と条件だけが変わり、制約名と生 SQL は変わらずに知らせる",
                vm =>
                {
                    (vm.SearchScanCountForTests - Recall<int>(vm, "scans"))
                        .Should()
                        .Be(1, "名前の数にもクエリの差し替えにも依らず、取り直しは 1 回");
                    Names(vm).Should().Be("Client(Id, ClientCode) Order(Id, ClientId, Note)");
                    Condition(vm, "ByCustomer").Should().Be("ClientId = @CustomerId");
                    vm.Relationships[0].ConstraintName.Should().Be("FK_Order_Customer");
                    vm.Entities[0].UniqueConstraints[0].Name.Should().Be("UQ_CustomerCode");
                    var (message, details, _) = Dialogs(vm)
                        .InformationDetailsMessages.Should()
                        .ContainSingle()
                        .Subject;
                    message.Should().Be(string.Format(Strings.Replace_DoneWithLeftovers, 3));
                    details
                        .Should()
                        .Be(
                            string.Join(
                                Environment.NewLine,
                                string.Format(
                                    Strings.Replace_LeftoverForeignKey,
                                    "FK_Order_Customer",
                                    "Customer"
                                ),
                                string.Format(
                                    Strings.Replace_LeftoverUniqueConstraint,
                                    "UQ_CustomerCode",
                                    "CustomerCode"
                                ),
                                string.Format(
                                    Strings.Replace_LeftoverRawSql,
                                    "Order.Raw",
                                    "Customer" + Strings.Replace_LeftoverSeparator + "CustomerId"
                                )
                            )
                        );
                }
            )
            .Check(
                UndoStage.Undone,
                "Undo 1 回で全部の名前と条件が戻る",
                vm =>
                {
                    Names(vm).Should().Be("Customer(Id, CustomerCode) Order(Id, CustomerId, Note)");
                    Condition(vm, "ByCustomer").Should().Be("CustomerId = @CustomerId");
                }
            );

        yield return Row(
                "replace-all-applies-only-selected-names",
                "一括の置換は、チェックを外した名前を変えず、何も残らなければステータスバーに件数だけを出す"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "o を 0 に置き換え、Note の行だけを選ぶ用意をする",
                vm =>
                {
                    Find(vm, "o", "0");
                    AppDialogs(vm).OnReplaceNames = dialog =>
                    {
                        foreach (var row in dialog.Rows)
                        {
                            row.IsSelected = row.OldName == "Note";
                        }

                        return true;
                    };
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（Note だけ選んで確定）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(RenameElementsCommand))
            .Check(
                UndoStage.Operated,
                "Note だけが変わる",
                vm =>
                {
                    Names(vm).Should().Be("Customer(Id, CustomerCode) Order(Id, CustomerId, N0te)");
                    vm.StatusMessage.Should().Be(string.Format(Strings.Replace_Done, 1));
                    Dialogs(vm).InformationDetailsMessages.Should().BeEmpty();
                }
            );

        yield return Row(
                "replace-all-chain-keeps-conditions-on-the-same-columns",
                "a1 → a11 と a11 → a1111 を同時に当てても、条件は元と同じ列を指し、Undo で戻る"
            )
            .Diagram(() =>
                ReplaceDiagram(
                    new ErDiagram
                    {
                        Entities =
                        {
                            new Entity
                            {
                                Id = ReplaceCustomerId,
                                TableName = "T",
                                Columns =
                                {
                                    new Column { Name = "a1" },
                                    new Column { Name = "a11" },
                                },
                            },
                        },
                        Queries =
                        {
                            new QueryDefinition
                            {
                                EntityId = ReplaceCustomerId,
                                Name = "Chain",
                                Condition = "a1 = @p AND a11 = @q",
                            },
                        },
                    }
                )
            )
            .Prepare("1 を 11 に置き換える用意をする", vm => Find(vm, "1", "11"))
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（全部選んで確定）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(RenameElementsCommand))
            .Check(
                UndoStage.Operated,
                "条件の列が入れ替わらない",
                vm =>
                {
                    Names(vm).Should().Be("T(a11, a1111)");
                    Condition(vm, "Chain").Should().Be("a11 = @p AND a1111 = @q");
                }
            );

        yield return Row("replace-all-canceled-changes-nothing", "一覧を取り消すと何も変わらない")
            .Diagram(ReplaceDiagram)
            .Prepare(
                "一覧を取り消す",
                vm =>
                {
                    Find(vm, "Customer", "Client");
                    AppDialogs(vm).OnReplaceNames = _ => false;
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（取り消し）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "一覧は 1 回出た",
                vm => AppDialogs(vm).ReplaceNamesDialogCount.Should().Be(1)
            );

        yield return Row(
                "replace-all-confirmed-without-selection-changes-nothing",
                "1 つも選ばずに確定しても、空の履歴を積まない"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "全部外して確定する",
                vm =>
                {
                    Find(vm, "Customer", "Client");
                    AppDialogs(vm).OnReplaceNames = dialog =>
                    {
                        dialog.ClearAllCommand.Execute(null);

                        return true;
                    };
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（選択なし）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .NoHistory();

        yield return Row(
                "replace-all-without-changing-name-shows-no-list",
                "変わる名前が 1 つも無ければ、一覧を出さずに知らせる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare("同じ綴りに置き換える", vm => Find(vm, "Customer", "Customer"))
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "ステータスバーで知らせる",
                vm =>
                {
                    AppDialogs(vm).ReplaceNamesDialogCount.Should().Be(0);
                    vm.StatusMessage.Should().Be(Strings.Replace_NothingChanges);
                }
            );

        yield return Row(
                "replace-all-diagram-changed-while-open-is-abandoned",
                "一覧を開いている間に図が変わったら、古い図から作った改名を当てずに知らせる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "一覧を開いている間に別の編集が入るようにする",
                vm =>
                {
                    Find(vm, "Customer", "Client");
                    AppDialogs(vm).OnReplaceNames = _ =>
                    {
                        vm.Entities[1].Columns[2].Name = "Edited";

                        return true;
                    };
                }
            )
            .Operate(
                UndoEntry.Tracker,
                "ReplaceAllMatchesCommand（開いている間に Note を Edited にする）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "別の編集だけが残る",
                vm =>
                {
                    Names(vm)
                        .Should()
                        .Be("Customer(Id, CustomerCode) Order(Id, CustomerId, Edited)");
                    Dialogs(vm).InformationMessages.Should().Equal(Strings.Replace_DiagramChanged);
                }
            );

        yield return Row(
                "replace-one-renames-column-follows-condition-and-moves-on",
                "1 件の置換は今の一致箇所だけを履歴 1 件で変え、条件が追従し、次の一致箇所を見せる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "区別して CustomerId を探し、見せる",
                vm =>
                {
                    Find(vm, "Id", " Key ");
                    Advance(vm, 2);
                    vm.ReplacePreview.Should()
                        .Be(string.Format(Strings.Replace_Preview, "CustomerId", "CustomerKey"));
                    Remember(vm, "scans", vm.SearchScanCountForTests);
                }
            )
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "CustomerId だけが変わり、先頭へ折り返して見せ、生 SQL に残った名前を知らせる",
                vm =>
                {
                    // 押したときの取り直しと、当てた後の取り直しの 2 回（名前の変更の通知では取り直さない）
                    (vm.SearchScanCountForTests - Recall<int>(vm, "scans"))
                        .Should()
                        .Be(2);
                    Names(vm)
                        .Should()
                        .Be("Customer(Id, CustomerCode) Order(Id, CustomerKey, Note)");
                    Condition(vm, "ByCustomer").Should().Be("CustomerKey = @CustomerId");
                    vm.SelectedSearchResult!.DisplayText.Should().Be("Customer (Id)");
                    vm.SelectedColumn.Should().BeSameAs(vm.Entities[0].Columns[0]);
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RenameLeftovers,
                                string.Format(
                                    Strings.Replace_LeftoverRawSql,
                                    "Order.Raw",
                                    "CustomerId"
                                )
                            )
                        );
                }
            );

        yield return Row(
                "replace-one-table-skips-matches-inside-the-replaced-text",
                "置き換えた文字の中の一致（Customer → OldCustomer）は飛ばして、後ろの一致箇所を見せる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "Customer を OldCustomer に置き換える用意をし、テーブル名を見せる",
                vm =>
                {
                    Find(vm, "Customer", "OldCustomer");
                }
            )
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "テーブル名の次のカラムを見せる",
                vm =>
                {
                    vm.Entities[0].TableName.Should().Be("OldCustomer");
                    vm.SelectedSearchResult!.DisplayText.Should().Be("OldCustomer (CustomerCode)");
                    vm.MatchCountText.Should().Be("2/3");
                }
            );

        yield return Row(
                "replace-one-over-limit-keeps-both-messages",
                "長さの上限を超える名前は受け付け、上限の警告と残った古い名前の両方を 1 つの文で知らせる"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "Customer を 129 文字の名前に置き換える用意をする",
                vm =>
                {
                    Find(vm, "Customer", new string('x', 129));
                }
            )
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "2 つの文がつながる",
                vm =>
                    vm.StatusMessage.Should()
                        .Contain("FK_Order_Customer")
                        .And.Contain("Order.Raw")
                        .And.Contain(new string('x', 129))
            );

        yield return Row(
                "replace-one-not-shown-only-shows-it",
                "見せていた一致箇所が図の編集で消えて別の箇所へ移ったら、置き換えずに見せるだけにする"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "見せていたテーブル名を、置換の前に別の名前へ変える",
                vm =>
                {
                    Find(vm, "Customer", "Client");
                    vm.Entities[0].TableName = "Buyer";
                    vm.SelectedEntity = null;
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "次の一致箇所を見せる",
                vm =>
                {
                    vm.MatchCountText.Should().Be("1/2");
                    vm.SelectedColumn.Should().BeSameAs(vm.Entities[0].Columns[1]);
                }
            );

        yield return Row(
                "replace-one-without-changing-name-moves-to-next",
                "置き換えても名前が変わらない一致箇所は、履歴を積まずに次の一致箇所へ進む"
            )
            .Diagram(ReplaceDiagram)
            .Prepare(
                "Customer を同じ綴りに置き換える用意をする",
                vm => Find(vm, "Customer", "Customer")
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "2 つ目の一致箇所を見せる",
                vm =>
                {
                    vm.MatchCountText.Should().Be("2/3");
                    vm.SelectedColumn.Should().BeSameAs(vm.Entities[0].Columns[1]);
                }
            );

        yield return Row(
                "replace-one-without-changing-duplicated-name-moves-to-next",
                "元から同じ名前のカラムがあっても、名前が変わらない一致箇所は理由を出さずに次へ進む"
            )
            .Diagram(() =>
                ReplaceDiagram(
                    new ErDiagram
                    {
                        Entities =
                        {
                            new Entity
                            {
                                TableName = "Log",
                                Columns =
                                {
                                    new Column { Name = "Code" },
                                    new Column { Name = "Code" },
                                },
                            },
                        },
                    }
                )
            )
            .Prepare(
                "Code を同じ綴りに置き換える用意をする",
                vm =>
                {
                    Find(vm, "Code", "Code");
                    vm.ReplaceProblem.Should().BeEmpty();
                }
            )
            .Operate(
                UndoEntry.Screen,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .NoHistory()
            .Check(
                UndoStage.Operated,
                "2 つ目の一致箇所を見せる",
                vm => vm.MatchCountText.Should().Be("2/2")
            );

        yield return Row(
                "replace-one-leaving-old-name-in-condition-reports-it",
                "新しい名前を条件で読めない 1 件の置換は、条件を書き換えず、残った古い名前を知らせる"
            )
            .Diagram(() => ConditionDiagram("ab1"))
            .Prepare("ab1 の ab を消す用意をする", vm => Find(vm, "ab", ""))
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "条件は ab1 のままで、ステータスバーに出る",
                vm =>
                {
                    Names(vm).Should().Be("T(1)");
                    Condition(vm, "ByName").Should().Be("ab1 = @p");
                    vm.StatusMessage.Should()
                        .Be(
                            string.Format(
                                Strings.Status_RenameLeftovers,
                                string.Format(Strings.Replace_LeftoverCondition, "T.ByName", "ab1")
                            )
                        );
                }
            );

        yield return Row(
                "replace-one-case-only-change-is-allowed",
                "大文字小文字だけの 1 件の置換は、自分の今の名前とぶつからずに置ける"
            )
            .Diagram(ReplaceDiagram)
            .Prepare("Note を NOTE に置き換える用意をする", vm => Find(vm, "note", "NOTE"))
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .Check(
                UndoStage.Operated,
                "Note だけが変わる",
                vm => vm.Entities[1].Columns[2].Name.Should().Be("NOTE")
            );

        // 置けない理由は、名前の設定口へ代入する前に置換の側が同じ判定（NameRefusals）で断り、置換の欄に出す
        foreach (
            var (id, table, column, query, replacement, problem) in new[]
            {
                ("empty", "T", "Id", "Id", "", Strings.Replace_RefusalEmpty),
                (
                    "empty-table-part",
                    "dbo.Orders",
                    "x",
                    "Orders",
                    "",
                    Strings.Replace_RefusalEmptyTablePart
                ),
                (
                    "control-character",
                    "T",
                    "Id",
                    "Id",
                    "a\nb",
                    Strings.Replace_RefusalControlCharacter
                ),
                (
                    "duplicate-column",
                    "T",
                    "Id",
                    "Id",
                    "OTHER",
                    string.Format(Strings.Replace_RefusalDuplicateColumn, "Other")
                ),
                (
                    "duplicate-table",
                    "Tab",
                    "Id",
                    "Tab",
                    "u",
                    string.Format(Strings.Replace_RefusalDuplicateTable, "U")
                ),
            }
        )
        {
            yield return Row(
                    "replace-one-refused-" + id,
                    "置けない名前になる 1 件の置換は、名前も履歴も変えず、理由を出してその場に留まる"
                )
                .Diagram(() =>
                    ReplaceDiagram(
                        new ErDiagram
                        {
                            Entities =
                            {
                                new Entity
                                {
                                    TableName = table,
                                    Columns =
                                    {
                                        new Column { Name = column },
                                        new Column { Name = "Other" },
                                    },
                                },
                                new Entity
                                {
                                    TableName = "U",
                                    Columns = { new Column { Name = "z" } },
                                },
                            },
                        }
                    )
                )
                .Prepare("一致箇所を見せる", vm => Find(vm, query, replacement))
                .Operate(
                    UndoEntry.Screen,
                    "ReplaceCurrentMatchCommand",
                    vm => vm.ReplaceCurrentMatchCommand.Execute(null)
                )
                .NoHistory()
                .Check(
                    UndoStage.Operated,
                    "理由が出て、フォーカスは動かない",
                    vm =>
                    {
                        vm.ReplaceProblem.Should().Be(problem);
                        vm.MatchCountText.Should().Be("1/1");
                    }
                );
        }
    }

    /// <summary>Customer の Id（<see cref="ReplaceDiagram()"/>）</summary>
    private static readonly Guid ReplaceCustomerId = new("5a0d3c1e-72b4-4f0e-8d16-0c9b7e2f4a01");

    /// <summary>
    /// Customer(Id, CustomerCode〔名前つきの一意制約〕) → Order(Id, CustomerId, Note)（名前つきの外部キー）と、
    /// CustomerId を条件に使うクエリ・生 SQL のクエリを持つ図
    /// </summary>
    private static MainViewModel ReplaceDiagram()
    {
        var customer = new Entity
        {
            Id = ReplaceCustomerId,
            TableName = "Customer",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "CustomerCode" },
            },
        };
        customer.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_CustomerCode",
                ColumnIds = { customer.Columns[1].Id },
            }
        );
        var order = new Entity
        {
            TableName = "Order",
            Columns =
            {
                new Column
                {
                    Name = "Id",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "CustomerId" },
                new Column { Name = "Note" },
            },
        };

        return ReplaceDiagram(
            new ErDiagram
            {
                Entities = { customer, order },
                Relationships =
                {
                    new Relationship
                    {
                        SourceEntityId = customer.Id,
                        TargetEntityId = order.Id,
                        ConstraintName = "FK_Order_Customer",
                        ColumnPairs = [new(customer.Columns[0].Id, order.Columns[1].Id)],
                    },
                },
                Queries =
                {
                    new QueryDefinition
                    {
                        EntityId = order.Id,
                        Name = "ByCustomer",
                        Condition = "CustomerId = @CustomerId",
                    },
                    new QueryDefinition
                    {
                        EntityId = order.Id,
                        Name = "Raw",
                        Implementation = QueryImplementationKind.Sql,
                        Sql =
                        {
                            ["sqlserver"] =
                                "SELECT * FROM [Order] o JOIN Customer c ON o.CustomerId = c.Id",
                        },
                    },
                },
            }
        );
    }

    /// <summary>カラム 1 つの T と、条件が <c>ab1</c> を使うクエリ ByName を持つ図</summary>
    /// <param name="columnName">T のカラム名（<c>ab1</c> 以外なら、条件の参照は切れている）</param>
    private static MainViewModel ConditionDiagram(string columnName)
    {
        var table = new Entity { TableName = "T", Columns = { new Column { Name = columnName } } };

        return ReplaceDiagram(
            new ErDiagram
            {
                Entities = { table },
                Queries =
                {
                    new QueryDefinition
                    {
                        EntityId = table.Id,
                        Name = "ByName",
                        Condition = "ab1 = @p",
                    },
                },
            }
        );
    }

    /// <summary>ダイアログを差し替えた ViewModel へ図を載せる</summary>
    /// <param name="diagram">図</param>
    /// <param name="followsRenames">列名の条件の追従をつなぐか（コード生成のモジュールを外した構成では偽）</param>
    private static MainViewModel ReplaceDiagram(ErDiagram diagram, bool followsRenames = true)
    {
        var dialogs = new StubDialogService();
        var appDialogs = new StubAppDialogService();
        var vm = new MainViewModel(dialogs, appDialogs);

        Remember(vm, "dialogs", dialogs);
        Remember(vm, "app-dialogs", appDialogs);

        if (followsRenames)
        {
            new QueryConditionRenameFollower(new MainViewModelErDiagramHost(vm)).Attach();
        }

        vm.ReplaceDiagramFromModule(diagram);

        return vm;
    }

    private static StubDialogService Dialogs(MainViewModel vm) =>
        Recall<StubDialogService>(vm, "dialogs");

    private static StubAppDialogService AppDialogs(MainViewModel vm) =>
        Recall<StubAppDialogService>(vm, "app-dialogs");

    /// <summary>置換の欄を開き、検索語と置き換える文字を入れる</summary>
    private static void Find(MainViewModel vm, string query, string replacement)
    {
        vm.OpenReplaceCommand.Execute(null);
        vm.SearchQuery = query;
        vm.ReplacementText = replacement;
    }

    /// <summary>次の一致箇所へ、指定した回数だけ進む（検索した時点で先頭を見せている）</summary>
    private static void Advance(MainViewModel vm, int count)
    {
        for (var i = 0; i < count; i++)
        {
            vm.GoToNextMatchCommand.Execute(null);
        }
    }

    /// <summary>図の全部の名前</summary>
    private static string Names(MainViewModel vm) =>
        string.Join(
            " ",
            vm.Entities.Select(entity =>
                $"{entity.TableName}({string.Join(", ", entity.Columns.Select(column => column.Name))})"
            )
        );

    /// <summary>名前付きクエリの条件</summary>
    private static string? Condition(MainViewModel vm, string queryName) =>
        vm.Queries.Single(query => query.Name == queryName).Condition;
}
