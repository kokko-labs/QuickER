using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport.Engines;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>一括の置換の一覧の行の入力</summary>
/// <param name="Tables">図（<c>表(列, 列)</c> の並び）</param>
/// <param name="Query">検索語</param>
/// <param name="Replacement">置き換える文字</param>
/// <param name="Expected">
/// 一覧の行（<c>[x] 前→後</c>＝選択中・<c>[ ]</c>＝選べるが外れている・<c>[-]</c>＝選べない。注意の文があれば <c>: 文</c> を続ける）
/// </param>
/// <param name="CaseSensitive">大文字小文字を区別するか</param>
/// <param name="Conditions">先頭の表の名前付きクエリ（Q0・Q1 …）の条件</param>
/// <param name="Act">一覧を開いた後の手（元の名前で行を引く）</param>
internal sealed record ReplaceListCase(
    string[] Tables,
    string Query,
    string Replacement,
    string[] Expected,
    bool CaseSensitive = false,
    string[]? Conditions = null,
    Action<ReplaceNamesDialogViewModel, Func<string, ReplaceNamesRowViewModel>>? Act = null
);

/// <summary>改名の後に古い名前が残った箇所の行の入力</summary>
/// <param name="Renames">改名（<c>表</c> か <c>表.列</c> → 新しい名前）</param>
/// <param name="Expected">残った箇所（<c>種類 名前: 古い名前, …</c>）</param>
/// <param name="ConstraintName">Orders.CustomerId → Customers.Id の外部キーの名前</param>
/// <param name="UniqueName">Customers.Code の一意制約の名前</param>
/// <param name="Sql">Orders のクエリ Raw の生 SQL</param>
/// <param name="OtherSql">Logs（改名に関係の無い表）のクエリ Raw の生 SQL</param>
/// <param name="Condition">Orders のクエリ Dsl の条件（改名と追従の後の形）</param>
internal sealed record LeftoverCase(
    (string Element, string NewName)[] Renames,
    string[] Expected,
    string? ConstraintName = null,
    string? UniqueName = null,
    string? Sql = null,
    string? OtherSql = null,
    string? Condition = null
);

/// <summary>名前の置換の判定（一括の一覧の選択と理由・古い名前が残った箇所）を検証するテストクラス</summary>
/// <remarks>図へ当てた結果と Undo は、Undo で図が元へ戻る形なら操作の往復の表（<c>UndoOperationRows.Replace.cs</c>）が受け持つ。</remarks>
public class NameReplacementTests
{
    private static readonly ScenarioTable<ReplaceListCase> ListTable = new(
        EngineIds.DiagramEdit,
        ListRows()
    );

    private static readonly ScenarioTable<LeftoverCase> LeftoverTable = new(
        EngineIds.DiagramEdit,
        LeftoverRows()
    );

    public static TheoryData<string> ListIds() => ListTable.Ids();

    public static TheoryData<string> LeftoverIds() => LeftoverTable.Ids();

    private static IEnumerable<ScenarioRow<ReplaceListCase>> ListRows()
    {
        yield return List(
            "replaces-every-occurrence-ignoring-case",
            "1 行は 1 つの名前で、一致した箇所を大文字小文字に依らず全部置き換える。変わらない名前は並べない",
            new(
                ["Order(OrderId, note)", "ORDERorder(x)"],
                "order",
                "Sale",
                ["[x] Order→Sale", "[x] OrderId→SaleId", "[x] ORDERorder→SaleSale"]
            )
        );
        yield return List(
            "replaces-only-same-case-when-case-sensitive",
            "区別すると、同じ綴りの箇所だけを置き換える",
            new(["Order(orderId)"], "order", "sale", ["[x] orderId→saleId"], CaseSensitive: true)
        );
        yield return List(
            "same-spelling-is-not-listed",
            "置き換えても綴りが変わらない名前は並べない",
            new(["Id(ID)"], "id", "ID", ["[x] Id→ID"])
        );
        yield return List(
            "empty-name-is-refused",
            "空になる名前は選べない（空白だけになる名前も同じ）",
            new(
                ["T(tmp, tmp_a, tmp tmp)"],
                "tmp",
                "",
                [
                    "[-] tmp→: " + Strings.Replace_RefusalEmpty,
                    "[x] tmp_a→_a",
                    "[-] tmp tmp→: " + Strings.Replace_RefusalEmpty,
                ]
            )
        );
        yield return List(
            "empty-schema-or-table-part-is-refused",
            "テーブル名のスキーマかテーブルの部分が空になる名前は選べない。カラム名の「.」は部分に分けない",
            new(
                ["dbo.x(x.y)", "x.t(c)", "dbo.xy(c)"],
                "x",
                "",
                [
                    "[-] dbo.x→dbo.: " + Strings.Replace_RefusalEmptyTablePart,
                    "[x] x.y→.y",
                    "[-] x.t→.t: " + Strings.Replace_RefusalEmptyTablePart,
                    "[x] dbo.xy→dbo.y",
                ]
            )
        );
        yield return List(
            "schema-part-already-empty-is-not-refused",
            "前から空だった部分は理由にしない。置き換えた文字の「.」で新しくできる空の部分は断る",
            new(
                [".x1(c)", "x2(c)"],
                "x",
                ".",
                ["[x] .x1→..1", "[-] x2→.2: " + Strings.Replace_RefusalEmptyTablePart]
            )
        );
        yield return List(
            "control-character-is-refused",
            "改行の入る名前は選べない",
            new(["T(a)"], "a", "b\nc", ["[-] a→b\nc: " + Strings.Replace_RefusalControlCharacter])
        );
        yield return List(
            "existing-column-name-is-refused-within-its-table",
            "同じテーブルにあるカラム名は選べない（大文字小文字を区別しない）。ほかのテーブルの同じ名前は妨げない",
            new(
                ["T(a1, A2)", "U(a1)", "V(a2)"],
                "1",
                "2",
                [
                    "[-] a1→a2: " + string.Format(Strings.Replace_RefusalDuplicateColumn, "a2"),
                    "[x] a1→a2",
                ]
            )
        );
        yield return List(
            "existing-table-name-is-refused",
            "図にあるテーブル名は選べない。カラム名との重なりは妨げない",
            new(
                ["t1(c)", "T2(t2)", "u1(c)"],
                "1",
                "2",
                [
                    "[-] t1→t2: " + string.Format(Strings.Replace_RefusalDuplicateTable, "t2"),
                    "[x] u1→u2",
                ]
            )
        );
        yield return List(
            "case-only-change-is-allowed",
            "大文字小文字だけの変更は、自分の今の名前とぶつからない",
            new(["T(id, code)"], "id", "ID", ["[x] id→ID"])
        );
        yield return List(
            "case-only-change-can-be-selected-again",
            "大文字小文字だけの変更は、チェックを外した後も選べる",
            new(
                ["T(id, code)"],
                "id",
                "ID",
                ["[ ] id→ID"],
                Act: (_, row) => row("id").IsSelected = false
            )
        );
        yield return List(
            "toggling-rows-selects-only-selectable-rows",
            "まとめて切り替えると、選べる行だけを選び、同じ名前になる 2 行は先の 1 行だけになる",
            new(
                ["T(x, xa, axb, abx)"],
                "x",
                "",
                [
                    "[-] x→: " + Strings.Replace_RefusalEmpty,
                    "[x] xa→a",
                    "[x] axb→ab",
                    "[-] abx→ab: " + string.Format(Strings.Replace_RefusalSameAsSelected, "axb"),
                ],
                Act: (dialog, _) => ReplaceNamesDialogViewModel.Toggle(dialog.Rows)
            )
        );
        yield return List(
            "toggling-selected-rows-clears-them",
            "全部選んでいる行をまとめて切り替えると、全部外す",
            new(
                ["T(xa, xb)"],
                "x",
                "",
                ["[ ] xa→a", "[ ] xb→b"],
                Act: (dialog, _) => ReplaceNamesDialogViewModel.Toggle(dialog.Rows)
            )
        );
        yield return List(
            "twins-of-an-existing-name-are-both-refused",
            "同じ名前になる 2 行がどちらもほかの変わらない名前とぶつかれば、どちらも選べず、ぶつかる名前を理由に書く",
            new(
                ["T(axb, abx, ab)"],
                "x",
                "",
                [
                    "[-] axb→ab: " + string.Format(Strings.Replace_RefusalDuplicateColumn, "ab"),
                    "[-] abx→ab: " + string.Format(Strings.Replace_RefusalDuplicateColumn, "ab"),
                ]
            )
        );
        yield return List(
            "row-behind-a-refused-row",
            "ほかの変わらない名前とぶつかる行だけを断り、同じテーブルのほかの行は選ぶ",
            new(
                ["T(aXb, ab, axb2)"],
                "x",
                "",
                [
                    "[-] aXb→ab: " + string.Format(Strings.Replace_RefusalDuplicateColumn, "ab"),
                    "[x] axb2→ab2",
                ]
            )
        );
        yield return List(
            "twins-note-each-other",
            "同じ名前になる 2 行は、どちらも選べて、相手の名前を書く",
            new(
                ["T(axb, abx)"],
                "x",
                "",
                [
                    "[ ] axb→ab: " + string.Format(Strings.Replace_NoteTwin, "abx"),
                    "[ ] abx→ab: " + string.Format(Strings.Replace_NoteTwin, "axb"),
                ]
            )
        );
        yield return List(
            "selecting-one-twin-refuses-the-other",
            "同じ名前になる 2 行の片方を選ぶと、もう片方は選べない",
            new(
                ["T(axb, abx)"],
                "x",
                "",
                [
                    "[x] axb→ab",
                    "[-] abx→ab: " + string.Format(Strings.Replace_RefusalSameAsSelected, "axb"),
                ],
                Act: (_, row) => row("axb").IsSelected = true
            )
        );
        yield return List(
            "clearing-the-twin-frees-the-other",
            "選んだ片方を外すと、もう片方がまた選べる",
            new(
                ["T(axb, abx)"],
                "x",
                "",
                [
                    "[-] axb→ab: " + string.Format(Strings.Replace_RefusalSameAsSelected, "abx"),
                    "[x] abx→ab",
                ],
                Act: (_, row) =>
                {
                    row("axb").IsSelected = true;
                    row("axb").IsSelected = false;
                    row("abx").IsSelected = true;
                }
            )
        );
        yield return List(
            "chain-is-selected-together",
            "ほかの行が空ける名前は、その行と一緒なら使える",
            new(["T(a1, a11)"], "1", "11", ["[x] a1→a11", "[x] a11→a1111"])
        );
        yield return List(
            "clearing-the-chain-end-clears-the-rows-behind-it",
            "名前を空けるはずの行を外すと、その名前を使う行も外れて選べなくなる",
            new(
                ["T(a1, a11, a1111)"],
                "1",
                "11",
                [
                    "[-] a1→a11: " + string.Format(Strings.Replace_RefusalDuplicateColumn, "a11"),
                    "[-] a11→a1111: "
                        + string.Format(Strings.Replace_RefusalDuplicateColumn, "a1111"),
                    "[ ] a1111→a11111111",
                ],
                Act: (_, row) => row("a1111").IsSelected = false
            )
        );
        yield return List(
            "clear-all-and-select-all",
            "すべて解除の後のすべて選択は、置ける行だけを選ぶ",
            new(
                ["T(tmp, tmpa)"],
                "tmp",
                "",
                ["[-] tmp→: " + Strings.Replace_RefusalEmpty, "[x] tmpa→a"],
                Act: (dialog, _) =>
                {
                    dialog.ClearAllCommand.Execute(null);
                    dialog.HasSelection.Should().BeFalse();
                    dialog.SelectAllCommand.Execute(null);
                    dialog.HasSelection.Should().BeTrue();
                    dialog
                        .SelectedCountText.Should()
                        .Be(string.Format(Strings.Replace_SelectedCount, 1, 2));
                }
            )
        );
        yield return List(
            "over-limit-name-is-selectable-with-note",
            "対象 DBMS の上限を超える名前は、注意を出して選べる",
            new(["T(a)"], "a", new string('b', 129), ["[x] a→" + new string('b', 129) + ": 上限"])
        );
        yield return List(
            "condition-capture-is-refused",
            "条件に残る古い名前（ab1 → 1 は条件で読めない）を別のカラムが新しい名前に使う行は選べない",
            new(
                ["T(ab1, aabb1)"],
                "ab",
                "",
                [
                    "[x] ab1→1",
                    "[-] aabb1→ab1: "
                        + string.Format(Strings.Replace_RefusalCondition, "Q1", "ab1"),
                ],
                Conditions: ["aabb1 = @ab1", "ab1 = @p"]
            )
        );
        yield return List(
            "condition-capture-is-allowed-when-no-condition-uses-the-name",
            "古い名前を使う条件が無ければ（パラメータの同じ綴りは数えない）、同じ形でも選べる",
            new(
                ["T(ab1, aabb1)"],
                "ab",
                "",
                ["[x] ab1→1", "[x] aabb1→ab1"],
                Conditions: ["aabb1 = @ab1"]
            )
        );
        yield return List(
            "condition-broken-before-the-replacement-is-not-refused",
            "前から切れていた参照の名前（もう無いカラムの ab1 が条件に残る）を使う行は選べる",
            new(["T(x1)"], "x", "ab", ["[x] x1→ab1"], Conditions: ["ab1 = @p"])
        );
        yield return List(
            "chain-with-readable-names-is-allowed-with-condition",
            "条件が追従する改名（新しい名前を条件で読める）では、同じ名前を使う行も選べる",
            new(
                ["T(a1, a11)"],
                "1",
                "11",
                ["[x] a1→a11", "[x] a11→a1111"],
                Conditions: ["a11 = @p"]
            )
        );
    }

    private static IEnumerable<ScenarioRow<LeftoverCase>> LeftoverRows()
    {
        yield return Leftover(
            "constraint-names-of-renamed-elements",
            "改名した要素につながる制約の名前だけを数える（_ も区切り）",
            new(
                [("Customers", "Clients"), ("Customers.Code", "Number")],
                [
                    "ForeignKey FK_Orders_Customers: Customers",
                    "UniqueConstraint UQ_Customers_Code: Customers, Code",
                ],
                ConstraintName: "FK_Orders_Customers",
                UniqueName: "UQ_Customers_Code"
            )
        );
        yield return Leftover(
            "constraint-names-not-containing-the-word",
            "古い名前を語として含まない制約名・つながらない制約は数えない",
            new(
                [("Logs", "Traces"), ("Customers.Code", "Number")],
                [],
                ConstraintName: "FK_Logs",
                UniqueName: "UQ_CodeList"
            )
        );
        yield return Leftover(
            "constraint-name-already-has-the-new-name",
            "新しい名前の一部として含まれるだけの古い名前は数えない",
            new([("Customers", "Old_Customers")], [], ConstraintName: "FK_Orders_Old_Customers")
        );
        yield return Leftover(
            "sql-table-rename-looks-at-every-query",
            "テーブルの改名は、どのクエリの SQL も見る（引用符とスキーマの有無に依らない）",
            new(
                [("Customers", "Clients")],
                ["RawSql Orders.Raw: Customers", "RawSql Logs.Raw: Customers"],
                Sql: "SELECT * FROM [dbo].[Customers]",
                OtherSql: "select 1 from customers"
            )
        );
        yield return Leftover(
            "sql-column-rename-in-own-query",
            "カラムの改名は、そのテーブルのクエリの SQL を見て、クエリごとに 1 件へまとめる",
            new(
                [("Orders.CustomerId", "ClientId"), ("Orders.Id", "Key")],
                ["RawSql Orders.Raw: CustomerId, Id"],
                Sql: "SELECT Id FROM t WHERE CustomerId = 1 AND Id > 0"
            )
        );
        yield return Leftover(
            "sql-column-rename-in-query-mentioning-the-table",
            "ほかのテーブルのクエリは、SQL にそのテーブルの名前があるときだけ数える",
            new(
                [("Orders.Id", "Key")],
                ["RawSql Logs.Raw: Id"],
                OtherSql: "SELECT o.Id FROM Orders o"
            )
        );
        yield return Leftover(
            "sql-column-rename-in-query-mentioning-the-new-table-name",
            "テーブルも一緒に改名したときは、新しい名前で書いた SQL も数える",
            new(
                [("Orders", "Sales"), ("Orders.Id", "Key")],
                ["RawSql Logs.Raw: Id"],
                OtherSql: "SELECT s.Id FROM Sales s"
            )
        );
        yield return Leftover(
            "sql-column-rename-in-query-mentioning-the-old-table-name",
            "テーブルも一緒に改名したときは、古い名前のままの SQL の列名も、テーブル名と一緒に数える",
            new(
                [("Orders", "Sales"), ("Orders.Id", "Key")],
                ["RawSql Logs.Raw: Orders, Id"],
                OtherSql: "SELECT o.Id FROM Orders o"
            )
        );
        yield return Leftover(
            "sql-column-rename-in-unrelated-query-is-ignored",
            "そのテーブルの名前が無い、ほかのテーブルのクエリの同じ綴りは数えない",
            new([("Orders.Id", "Key")], [], OtherSql: "SELECT Id FROM Logs")
        );
        yield return Leftover(
            "sql-parameter-and-longer-word-are-ignored",
            "パラメータの名前と、古い名前を含むだけの長い語は数えない",
            new(
                [("Orders.Id", "Key")],
                [],
                Sql: "SELECT * FROM t WHERE Other_Id = @Id AND Ident = 1"
            )
        );
        yield return Leftover(
            "condition-that-cannot-follow",
            "新しい名前を条件で読めないカラムの条件は、書き換わらずに残ったと数える",
            new(
                [("Orders.CustomerId", "1st")],
                ["Condition Orders.Dsl: CustomerId"],
                Condition: "CustomerId = @p"
            )
        );
        yield return Leftover(
            "condition-that-followed",
            "追従した条件の中の同じ綴り（パラメータ・別のカラム）は数えない",
            new([("Orders.CustomerId", "ClientId")], [], Condition: "ClientId = @CustomerId")
        );
        yield return Leftover(
            "condition-using-a-column-that-took-over-the-old-name",
            "追従した条件が、古い名前を譲り受けた別のカラムを使っていても数えない",
            new(
                [("Orders.Id", "Key"), ("Orders.CustomerId", "Id")],
                [],
                Condition: "Key = @p AND Id = @q"
            )
        );
        yield return Leftover(
            "condition-with-syntax-error",
            "構文エラーで追従しなかった条件は、語の一致で数える",
            new(
                [("Orders.CustomerId", "ClientId")],
                ["Condition Orders.Dsl: CustomerId"],
                Condition: "CustomerId = = @p"
            )
        );
        yield return Leftover(
            "schema-only-rename-looks-for-the-qualified-name",
            "スキーマだけの改名は、スキーマを付けた名前で探す",
            new(
                [("Customers", "crm.Customers")],
                ["RawSql Orders.Raw: Customers"],
                Sql: "SELECT * FROM Customers JOIN crm.Customers",
                OtherSql: "SELECT * FROM [crm].[Customers]"
            )
        );
    }

    [Theory(
        DisplayName = "一括の置換の一覧は、変わる名前だけを並べ、置けない行を理由つきで選べなくする"
    )]
    [MemberData(nameof(ListIds))]
    public void List_ShowsSelectableRowsAndReasons(string id)
    {
        var input = ListTable[id].Input;
        var entities = input.Tables.Select(Parse).ToList();
        var dialog = new ReplaceNamesDialogViewModel(
            entities,
            (input.Conditions ?? [])
                .Select(
                    (condition, index) =>
                        new QueryDefinition
                        {
                            EntityId = entities[0].Id,
                            Name = "Q" + index,
                            Condition = condition,
                        }
                )
                .ToList(),
            input.Query,
            input.Replacement,
            input.CaseSensitive,
            (name, _) => name.Length > 128 ? "上限" : null
        );

        AssertNoNewDuplicate(entities, dialog);
        input.Act?.Invoke(dialog, name => dialog.Rows.Single(row => row.OldName == name));

        dialog
            .Rows.Select(row =>
                (
                    row.IsSelected ? "[x] "
                    : row.IsSelectable ? "[ ] "
                    : "[-] "
                )
                + $"{row.OldName}→{row.NewName}"
                + (row.Note is null ? "" : ": " + row.Note)
            )
            .Should()
            .Equal(input.Expected);
        dialog
            .Rows.Where(row => row.IsSelected)
            .Should()
            .OnlyContain(row => row.IsSelectable, "選んだ行はいつも選べる行");
        AssertNoNewDuplicate(entities, dialog);
    }

    /// <summary>
    /// もう無いカラムの名前が条件に残っているとき（<c>ab1 = @p</c>）、別のカラムをその名前へ変える入口は、どれも断らず、
    /// 条件のことを知らせず、同じ結果になる
    /// </summary>
    /// <remarks>
    /// 変えた後の条件はそのカラムを指すので、元に戻すと条件もカラム名と一緒に <c>x1</c> へ変わり、操作の前の綴りへは戻らない
    /// （クエリは Undo の履歴の外）。図が元へ戻ることを求める操作の往復の表には置けないので、ここに入口を並べる。
    /// </remarks>
    [Theory(
        DisplayName = "条件に残った、もう無いカラムの名前へ変える置換は、プロパティパネルの改名と同じ結果になる"
    )]
    [InlineData("panel")]
    [InlineData("one")]
    [InlineData("all")]
    public void RenameOntoNameLeftInCondition_BehavesTheSameFromEveryEntrance(string entrance)
    {
        var table = new Entity { TableName = "T", Columns = { new Column { Name = "x1" } } };
        var dialogs = new StubDialogService();
        var vm = new MainViewModel(dialogs, new StubAppDialogService());
        new QueryConditionRenameFollower(new MainViewModelErDiagramHost(vm)).Attach();
        vm.ReplaceDiagramFromModule(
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
        vm.OpenReplaceCommand.Execute(null);
        vm.SearchQuery = "x";
        vm.ReplacementText = "ab";

        switch (entrance)
        {
            case "panel":
                vm.Entities[0].Columns[0].Name = "ab1";
                break;
            case "one":
                vm.ReplaceProblem.Should().BeEmpty();
                vm.ReplaceCurrentMatchCommand.Execute(null);
                break;
            default:
                vm.ReplaceAllMatchesCommand.Execute(null);
                break;
        }

        State().Should().Be(("ab1", "ab1 = @p"));
        (vm.StatusMessage ?? "").Should().NotContain("ByName");
        dialogs.InformationDetailsMessages.Should().BeEmpty();

        vm.UndoRedo.Undo();
        State().Should().Be(("x1", "x1 = @p"));

        vm.UndoRedo.Redo();
        State().Should().Be(("ab1", "ab1 = @p"));

        (string Column, string? Condition) State() =>
            (vm.Entities[0].Columns[0].Name, vm.Queries.Single().Condition);
    }

    [Theory(
        DisplayName = "改名の後に古い名前が残った箇所を、制約 1 つ・クエリ 1 つにつき 1 件で並べる"
    )]
    [MemberData(nameof(LeftoverIds))]
    public void Leftovers_AreListedOncePerPlace(string id)
    {
        var input = LeftoverTable[id].Input;
        var customers = Parse("Customers(Id, Code)");
        var orders = Parse("Orders(Id, CustomerId)");
        var logs = Parse("Logs(Id)");
        var entities = new[] { customers, orders, logs };
        var renames = input
            .Renames.Select(rename =>
            {
                var parts = rename.Element.Split('.');
                var entity = entities.Single(e => e.TableName == parts[0]);
                var column =
                    parts.Length == 1 ? null : entity.Columns.Single(c => c.Name == parts[1]);

                return new ElementRename(entity, column, parts[^1], rename.NewName);
            })
            .ToList();

        foreach (var rename in renames)
        {
            if (rename.Column is { } column)
            {
                column.Name = rename.NewName;
            }
            else
            {
                rename.Entity.TableName = rename.NewName;
            }
        }

        var diagram = new ErDiagram();
        diagram.Entities.AddRange(entities.Select(entity => entity.ToModel()));
        diagram.Relationships.Add(
            new Relationship
            {
                SourceEntityId = customers.Id,
                TargetEntityId = orders.Id,
                ConstraintName = input.ConstraintName,
                ColumnPairs = [new(customers.Columns[0].Id, orders.Columns[1].Id)],
            }
        );
        diagram
            .Entities[0]
            .UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = input.UniqueName,
                    ColumnIds = { customers.Columns[1].Id },
                }
            );
        AddQuery("Raw", orders, sql: input.Sql);
        AddQuery("Raw", logs, sql: input.OtherSql);
        AddQuery("Dsl", orders, condition: input.Condition);

        // 表示の名前は改名の後のテーブル名になるので、期待の側をそろえる
        RenameLeftovers
            .Find(renames, diagram)
            .Select(leftover =>
                $"{leftover.Kind} {leftover.Name}: {string.Join(", ", leftover.OldNames)}"
            )
            .Should()
            .Equal(input.Expected);

        void AddQuery(
            string name,
            EntityViewModel entity,
            string? sql = null,
            string? condition = null
        )
        {
            if (sql is null && condition is null)
            {
                return;
            }

            var query = new QueryDefinition
            {
                EntityId = entity.Id,
                Name = name,
                Condition = condition,
                Implementation = sql is null
                    ? QueryImplementationKind.Dsl
                    : QueryImplementationKind.Sql,
            };

            if (sql is not null)
            {
                query.Sql["sqlserver"] = sql;
            }

            diagram.Queries.Add(query);
        }
    }

    /// <summary>選んだ行を全部当てた図に、テーブル名の重複も同じテーブルのカラム名の重複も無い</summary>
    private static void AssertNoNewDuplicate(
        List<EntityViewModel> entities,
        ReplaceNamesDialogViewModel dialog
    )
    {
        var renamed = dialog.SelectedRenames.ToDictionary(
            rename => (object?)rename.Column ?? rename.Entity,
            rename => rename.NewName
        );

        entities
            .Select(entity => renamed.GetValueOrDefault(entity, entity.TableName))
            .Should()
            .OnlyHaveUniqueItems();

        foreach (var entity in entities)
        {
            entity
                .Columns.Select(column =>
                    renamed.GetValueOrDefault(column, column.Name).ToUpperInvariant()
                )
                .Should()
                .OnlyHaveUniqueItems();
        }
    }

    /// <summary><c>表(列, 列)</c> の表を作る</summary>
    private static EntityViewModel Parse(string text)
    {
        var open = text.IndexOf('(');
        var entity = new Entity { TableName = text[..open] };

        foreach (var name in text[(open + 1)..^1].Split(", "))
        {
            entity.Columns.Add(new Column { Name = name });
        }

        return new EntityViewModel(entity);
    }

    private static ScenarioRow<ReplaceListCase> List(
        string id,
        string description,
        ReplaceListCase input
    ) => new(id, null, description, input);

    private static ScenarioRow<LeftoverCase> Leftover(
        string id,
        string description,
        LeftoverCase input
    ) => new(id, null, description, input);
}
