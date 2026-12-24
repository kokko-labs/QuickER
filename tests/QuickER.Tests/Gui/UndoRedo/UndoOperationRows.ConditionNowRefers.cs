using AwesomeAssertions;
using QuickER.Model;
using QuickER.Resources;
using QuickER.UndoRedo;

namespace QuickER.Tests.Gui.UndoRedo;

internal static partial class UndoOperationRows
{
    /// <summary>カラムを改名する入口（プロパティパネルと列一覧は同じ設定口なので 1 つに数える）</summary>
    private enum RenameEntry
    {
        /// <summary>プロパティパネル・列一覧の名前の欄</summary>
        Panel,

        /// <summary>検索の置換（1 件ずつ）</summary>
        ReplaceOne,

        /// <summary>検索の一括置換</summary>
        ReplaceAll,
    }

    /// <summary>条件に残っていた、どのカラムも指さない名前へカラムを改名したことの知らせ（入口 3 つ × 条件の形）</summary>
    private static IEnumerable<UndoRow> ConditionNowRefersRows()
    {
        var limitWarning = string.Format(
            Strings.Status_NameTooLong,
            new string('a', 129),
            string.Format(Strings.IdentifierLimit_Utf16CodeUnits, 128),
            "sqlserver"
        );

        // 知らせる形。どれも x1 を変えたカラムが、条件に前からある名前になる
        foreach (
            var (id, condition, newName, after, undone, violation) in new[]
            {
                ("dead-name", "ab1 = @p", "ab1", "ab1 = @p", "x1 = @p", null),
                ("dead-name-in-other-case", "AB1 = @p", "ab1", "AB1 = @p", "x1 = @p", null),
                (
                    "dead-name-beside-own-name",
                    "ab1 = @p AND x1 = @q",
                    "ab1",
                    "ab1 = @p AND ab1 = @q",
                    "x1 = @p AND x1 = @q",
                    null
                ),
                (
                    "dead-name-over-limit",
                    new string('a', 129) + " = @p",
                    new string('a', 129),
                    new string('a', 129) + " = @p",
                    "x1 = @p",
                    limitWarning
                ),
            }
        )
        {
            foreach (var entry in Enum.GetValues<RenameEntry>())
            {
                yield return RenameX1Row(
                    id,
                    "条件に残っていた、どのカラムも指さない名前への改名は、受け付けて、指すようになったことを知らせる",
                    entry,
                    () => QueryDiagram(["x1"], ("ByName", condition)),
                    newName,
                    after,
                        // 一括の置換は、上限の警告を出さない（名前の確定の通知を通らない）
                        entry == RenameEntry.ReplaceAll
                            ? NowRefersList(("T", "x1", newName, "T.ByName"))
                        : violation is null ? NowRefers("T.ByName", newName)
                        : violation + " " + NowRefers("T.ByName", newName),
                    ("ByName", undone)
                );
            }
        }

        // 知らせない形
        foreach (
            var (id, condition, newName, after) in new[]
            {
                ("followed-name", "x1 = @p", "ab1", "ab1 = @p"),
                ("case-only-rename", "x1 = @p", "X1", "X1 = @p"),
                ("unreadable-condition", "ab1 = = @p", "ab1", "ab1 = = @p"),
                (
                    "parameter-and-literal",
                    "x1 = @ab1 OR x1 = 'ab1'",
                    "ab1",
                    "ab1 = @ab1 OR ab1 = 'ab1'"
                ),
            }
        )
        {
            foreach (var entry in Enum.GetValues<RenameEntry>())
            {
                yield return RenameX1Row(
                    id,
                    "条件が、もう無い名前を使っていなければ、改名で何も知らせない",
                    entry,
                    () => QueryDiagram(["x1"], ("ByName", condition)),
                    newName,
                    after,
                    expected: null
                );
            }
        }

        foreach (var entry in Enum.GetValues<RenameEntry>())
        {
            yield return RenameX1Row(
                "raw-sql-query",
                "生 SQL のクエリに残っている、使わない条件は数えない",
                entry,
                () =>
                {
                    var diagram = QueryDiagram(["x1"], ("ByName", "ab1 = @p"));
                    diagram.Queries[0].Implementation = QueryImplementationKind.Sql;

                    return diagram;
                },
                "ab1",
                "ab1 = @p",
                expected: null,
                ("ByName", "x1 = @p")
            );

            yield return RenameX1Row(
                "query-of-other-table",
                "ほかのテーブルのクエリの条件は、改名したカラムを指さないので数えない",
                entry,
                () =>
                {
                    var diagram = QueryDiagram(["x1"], ("ByName", "ab1 = @p"));
                    var other = new Entity
                    {
                        TableName = "U",
                        Columns = { new Column { Name = "z" } },
                    };
                    diagram.Entities.Add(other);
                    diagram.Queries[0].EntityId = other.Id;

                    return diagram;
                },
                "ab1",
                "ab1 = @p",
                expected: null
            );

            // ステータスバーは 3 本まで、一括の一覧は全部を並べる
            yield return RenameX1Row(
                "many-queries",
                "同じ名前を使うクエリが多ければ 1 つの文にまとめ、ステータスバーでは残りを件数にする",
                entry,
                () =>
                    QueryDiagram(
                        ["x1"],
                        ("ByName", "ab1 = @p"),
                        ("B", "ab1 = @p"),
                        ("C", "ab1 = @p"),
                        ("D", "ab1 = @p"),
                        ("E", "ab1 = @p")
                    ),
                "ab1",
                "ab1 = @p",
                entry == RenameEntry.ReplaceAll
                    ? NowRefersList(
                        ("T", "x1", "ab1", Joined("T.ByName", "T.B", "T.C", "T.D", "T.E"))
                    )
                    : NowRefers(
                        Joined(
                            "T.ByName",
                            "T.B",
                            "T.C",
                            string.Format(Strings.Common_MoreItems, 2)
                        ),
                        "ab1"
                    ),
                ("ByName", "x1 = @p"),
                ("B", "x1 = @p"),
                ("C", "x1 = @p"),
                ("D", "x1 = @p"),
                ("E", "x1 = @p")
            );
        }

        yield return Row(
                "condition-now-refers-replace-one-with-leftover-and-limit",
                "1 件の置換は、残った古い名前・上限の警告・条件が指すようになったことを、消さずに 1 つの文へまとめる"
            )
            .Diagram(() =>
            {
                var diagram = QueryDiagram(["x1"], ("ByName", new string('a', 129) + " = @p"));
                diagram.Queries.Add(
                    new QueryDefinition
                    {
                        EntityId = diagram.Entities[0].Id,
                        Name = "Raw",
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = "SELECT x1 FROM T" },
                    }
                );

                return ReplaceDiagram(diagram);
            })
            .Prepare(
                "x1 を 129 字の名前に置き換える用意をする",
                vm => Find(vm, "x1", new string('a', 129))
            )
            .Operate(
                UndoEntry.Tracker,
                "ReplaceCurrentMatchCommand",
                vm => vm.ReplaceCurrentMatchCommand.Execute(null)
            )
            .Commands(typeof(PropertyChangeCommand))
            .ConditionsAfterUndo(("ByName", "x1 = @p"))
            .Check(
                UndoStage.Operated,
                "3 つとも出る",
                vm =>
                    vm.StatusMessage.Should()
                        .Be(
                            string.Join(
                                " ",
                                string.Format(
                                    Strings.Status_RenameLeftovers,
                                    string.Format(Strings.Replace_LeftoverRawSql, "T.Raw", "x1")
                                ),
                                limitWarning,
                                NowRefers("T.ByName", new string('a', 129))
                            )
                        )
            );

        yield return Row(
                "condition-now-refers-replace-all-lists-each-column-with-new-table-name",
                "一括の置換は、残った古い名前の後ろに、カラムごとに 1 行ずつ、変えた後のテーブル名で並べる"
            )
            .Diagram(() =>
            {
                var diagram = QueryDiagram(
                    ["x1", "x2"],
                    ("A", "ab1 = @p"),
                    ("B", "ab1 = @p AND ab2 = @q")
                );
                diagram.Entities[0].TableName = "Tx";
                diagram
                    .Entities[0]
                    .UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            Name = "UQ_x1",
                            ColumnIds = { diagram.Entities[0].Columns[0].Id },
                        }
                    );

                return ReplaceDiagram(diagram);
            })
            .Prepare("x を ab に置き換える用意をする", vm => Find(vm, "x", "ab"))
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（全部選んで確定）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(RenameElementsCommand))
            .ConditionsAfterUndo(("A", "x1 = @p"), ("B", "x1 = @p AND x2 = @q"))
            .Check(
                UndoStage.Operated,
                "一意制約名の行・空行・見出し・カラム 2 つの行",
                vm =>
                {
                    Names(vm).Should().Be("Tab(ab1, ab2)");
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
                                    Strings.Replace_LeftoverUniqueConstraint,
                                    "UQ_x1",
                                    "x1"
                                ),
                                "",
                                NowRefersList(
                                    ("Tab", "x1", "ab1", Joined("Tab.A", "Tab.B")),
                                    ("Tab", "x2", "ab2", "Tab.B")
                                )
                            )
                        );
                }
            );

        yield return Row(
                "condition-now-refers-replace-all-chain-is-silent",
                "一括の置換の連鎖（a → aa、aa → aaaa）で、改名の前にカラムとして在った名前は、もう無い名前と数えない"
            )
            .Diagram(() => ReplaceDiagram(QueryDiagram(["a", "aa"], ("ByName", "aa = @p"))))
            .Prepare("a を aa に置き換える用意をする", vm => Find(vm, "a", "aa"))
            .Operate(
                UndoEntry.Screen,
                "ReplaceAllMatchesCommand（全部選んで確定）",
                vm => vm.ReplaceAllMatchesCommand.Execute(null)
            )
            .Commands(typeof(RenameElementsCommand))
            .Check(
                UndoStage.Operated,
                "件数だけを出す",
                vm =>
                {
                    Names(vm).Should().Be("T(aa, aaaa)");
                    Condition(vm, "ByName").Should().Be("aaaa = @p");
                    Dialogs(vm).InformationDetailsMessages.Should().BeEmpty();
                    vm.StatusMessage.Should().Be(string.Format(Strings.Replace_Done, 2));
                }
            );

        // 条件の追従をつながない構成では、元に戻した後も条件が ab1 のまま残り、やり直しがもう一度同じ形になる。
        // 表の往復は履歴を直に動かすので、変更の追跡を止める画面のコマンドを、操作の直後の表明の中で流す
        foreach (var entry in Enum.GetValues<RenameEntry>())
        {
            yield return RenameX1(
                    Row(
                            "condition-now-refers-is-silent-on-undo-and-redo-" + IdOf(entry),
                            "元に戻す・やり直すは、同じ形になっても知らせない"
                        )
                        .Diagram(() =>
                            ReplaceDiagram(
                                QueryDiagram(["x1"], ("ByName", "ab1 = @p")),
                                followsRenames: false
                            )
                        ),
                    entry,
                    "ab1"
                )
                .Check(
                    UndoStage.Operated,
                    "操作では 1 回知らせ、UndoCommand・RedoCommand では何も出さない",
                    vm =>
                    {
                        var lists = Dialogs(vm).InformationDetailsMessages;

                        if (entry == RenameEntry.ReplaceAll)
                        {
                            lists
                                .Should()
                                .ContainSingle()
                                .Which.Details.Should()
                                .Be(NowRefersList(("T", "x1", "ab1", "T.ByName")));
                        }
                        else
                        {
                            vm.StatusMessage.Should().Be(NowRefers("T.ByName", "ab1"));
                        }

                        var generation = vm.StatusGenerationForTests;
                        var listCount = lists.Count;

                        vm.UndoCommand.Execute(null);
                        vm.Entities[0].Columns[0].Name.Should().Be("x1");
                        vm.RedoCommand.Execute(null);
                        vm.Entities[0].Columns[0].Name.Should().Be("ab1");

                        vm.StatusGenerationForTests.Should().Be(generation);
                        lists.Should().HaveCount(listCount);
                    }
                );
        }
    }

    /// <summary>T の x1 を、入口 1 つで新しい名前へ変える行</summary>
    /// <param name="id">条件の形の Id</param>
    /// <param name="description">行の説明</param>
    /// <param name="entry">入口</param>
    /// <param name="diagram">図（ByName のクエリを持つ）</param>
    /// <param name="newName">x1 の新しい名前</param>
    /// <param name="conditionAfter">改名の後の ByName の条件</param>
    /// <param name="expected">知らせる文か一覧の中身（知らせないなら null）</param>
    /// <param name="undone">元に戻した後に、操作の前と違う綴りになる条件</param>
    private static UndoRow RenameX1Row(
        string id,
        string description,
        RenameEntry entry,
        Func<ErDiagram> diagram,
        string newName,
        string conditionAfter,
        string? expected,
        params (string Query, string Condition)[] undone
    )
    {
        var operated = RenameX1(
            Row($"condition-now-refers-{id}-{IdOf(entry)}", description)
                .Diagram(() => ReplaceDiagram(diagram())),
            entry,
            newName
        );

        // クエリは履歴の外なので、前から新しい名前を使っていた条件は、カラム名と一緒に x1 へ変わる
        operated.ConditionsAfterUndo(undone);

        // やり直しは、x1 へ変わった条件を新しい綴りで書く（前からの綴りとは大文字小文字が違いうる）
        if (conditionAfter.StartsWith("AB1", StringComparison.Ordinal))
        {
            operated.ConditionsAfterRedo(("ByName", "ab1 = @p"));
        }

        return operated.Check(
            UndoStage.Operated,
            "条件が決まりどおりになり、知らせが 1 か所に出る（一括は完了の一覧、ほかはステータスバー）",
            vm =>
            {
                vm.Entities[0].Columns[0].Name.Should().Be(newName);
                Condition(vm, "ByName").Should().Be(conditionAfter);
                var lists = Dialogs(vm).InformationDetailsMessages;

                if (entry != RenameEntry.ReplaceAll)
                {
                    lists.Should().BeEmpty();
                    vm.StatusMessage.Should().Be(expected ?? Recall<string>(vm, "status"));
                }
                else if (expected is null)
                {
                    lists.Should().BeEmpty();
                    vm.StatusMessage.Should().Be(string.Format(Strings.Replace_Done, 1));
                }
                else
                {
                    var (message, details, _) = lists.Should().ContainSingle().Subject;
                    message.Should().Be(string.Format(Strings.Replace_DoneWithConditionNotes, 1));
                    details.Should().Be(expected);
                }
            }
        );
    }

    /// <summary>入口の、行の Id の部分</summary>
    private static string IdOf(RenameEntry entry) =>
        entry switch
        {
            RenameEntry.Panel => "panel",
            RenameEntry.ReplaceOne => "replace-one",
            _ => "replace-all",
        };

    /// <summary>T の x1 を新しい名前へ変える準備と操作を、入口に合わせて行へ足す</summary>
    private static UndoRow RenameX1(UndoRow row, RenameEntry entry, string newName)
    {
        row.Prepare(
            "x1 を新しい名前に置き換える用意をする（名前の欄では使わない）",
            vm =>
            {
                if (entry != RenameEntry.Panel)
                {
                    Find(vm, "x1", newName);
                }

                Remember(vm, "status", vm.StatusMessage);
            }
        );

        return entry switch
        {
            RenameEntry.Panel => row.Operate(
                    UndoEntry.Tracker,
                    "ColumnViewModel.Name",
                    vm => vm.Entities[0].Columns[0].Name = newName
                )
                .Commands(typeof(PropertyChangeCommand)),
            RenameEntry.ReplaceOne => row.Operate(
                    UndoEntry.Tracker,
                    "ReplaceCurrentMatchCommand",
                    vm => vm.ReplaceCurrentMatchCommand.Execute(null)
                )
                .Commands(typeof(PropertyChangeCommand)),
            _ => row.Operate(
                    UndoEntry.Screen,
                    "ReplaceAllMatchesCommand（全部選んで確定）",
                    vm => vm.ReplaceAllMatchesCommand.Execute(null)
                )
                .Commands(typeof(RenameElementsCommand)),
        };
    }

    /// <summary>並べたクエリの名前</summary>
    private static string Joined(params string[] names) =>
        string.Join(Strings.Replace_LeftoverSeparator, names);

    /// <summary>条件が指すようになったことの、ステータスバーの文</summary>
    private static string NowRefers(string queries, string newName) =>
        string.Format(Strings.Replace_ConditionNowRefers, queries, newName, "T");

    /// <summary>条件が指すようになったことの、完了の一覧（見出しと、カラムごとの 1 行）</summary>
    private static string NowRefersList(
        params (string Table, string OldName, string NewName, string Queries)[] items
    ) =>
        string.Join(
            Environment.NewLine,
            [
                Strings.Replace_ConditionNowRefersHeading,
                .. items.Select(item =>
                    string.Format(
                        Strings.Replace_ConditionNowRefersItem,
                        item.Table,
                        item.OldName,
                        item.NewName,
                        item.Queries
                    )
                ),
            ]
        );

    /// <summary>テーブル T と、T の簡易 DSL のクエリを持つ図（SQL Server）</summary>
    /// <param name="columns">T のカラム名</param>
    /// <param name="queries">クエリの名前と条件</param>
    private static ErDiagram QueryDiagram(
        string[] columns,
        params (string Name, string Condition)[] queries
    )
    {
        var table = new Entity
        {
            TableName = "T",
            Columns = [.. columns.Select(name => new Column { Name = name })],
        };

        return new ErDiagram
        {
            Entities = { table },
            Queries =
            [
                .. queries.Select(query => new QueryDefinition
                {
                    EntityId = table.Id,
                    Name = query.Name,
                    Condition = query.Condition,
                }),
            ],
        };
    }
}
