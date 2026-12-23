using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.SqlServer;
using QuickER.Resources;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport.Engines;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>図のリレーション 1 本</summary>
/// <param name="Parent">親のテーブル名</param>
/// <param name="Child">子のテーブル名</param>
/// <param name="Name">保存された制約名</param>
/// <param name="Type">種別</param>
/// <param name="IsLogical">DB に作らないか</param>
/// <param name="IsPaired">列ペアを持つか（親の Id → 子の列）</param>
internal sealed record ListRelationship(
    string Parent,
    string Child,
    string? Name = null,
    RelationshipType Type = RelationshipType.OneToMany,
    bool IsLogical = false,
    bool IsPaired = true
);

/// <summary>一覧の行の入力</summary>
/// <param name="Tab">開くタブ</param>
/// <param name="Tables">図のテーブル（<c>名前</c> か <c>名前: 説明</c>）</param>
/// <param name="Expected">
/// 一覧の行（テーブルは名前、リレーションは <c>親 > 子 | 制約名</c>。DDL が付ける名前は括弧で囲み、名前が無ければ <c>-</c>）
/// </param>
/// <param name="Relationships">図のリレーション</param>
/// <param name="Filter">絞り込みの文字</param>
/// <param name="Act">一覧を開いて絞り込んだ後の手</param>
internal sealed record ListCase(
    ToolboxTab Tab,
    string[] Tables,
    string[] Expected,
    ListRelationship[]? Relationships = null,
    string Filter = "",
    Action<MainViewModel>? Act = null
);

/// <summary>左のパネルのテーブルとリレーションの一覧（並び・絞り込み・出す名前）を検証するテストクラス</summary>
/// <remarks>
/// 図の変化への追従は、操作の往復の表の各段（<c>DiagramListInvariant</c>）と選択の不変条件の表（行 <c>diagram-list-*</c>）が見る。
/// ここの <c>Act</c> は、その 2 つの表明が見ない絞り込みの中の変化と、名前を手で書いて確かめる形だけに使う。
/// </remarks>
public class DiagramListRowTests
{
    /// <summary>既定の外部キー名が MySQL の上限（64 字）を超え、SQL Server の上限（128 字）に収まる長さのテーブル名</summary>
    private static readonly string LongParent = "P" + new string('a', 39);

    private static readonly string LongChild = "C" + new string('b', 39);

    private static readonly ScenarioTable<ListCase> Table = new(EngineIds.DiagramEdit, Rows());

    public static TheoryData<string> Ids() => Table.Ids();

    private static IEnumerable<ScenarioRow<ListCase>> Rows()
    {
        // ---------------- テーブル ----------------

        yield return Row(
            "tables-sorted-by-name-ignoring-case",
            "名前の順（大文字小文字を区別しない序数。同じなら序数）で並べ、図の並びには依らない",
            new(ToolboxTab.Tables, ["b", "_x", "a", "C", "A"], ["A", "a", "b", "C", "_x"])
        );
        yield return Row(
            "tables-filter-looks-at-name-and-description",
            "絞り込みは名前と説明を、大文字小文字を区別せずに見る",
            new(
                ToolboxTab.Tables,
                ["Orders", "Items: One row per ORDER line", "Users: 利用者"],
                ["Items", "Orders"],
                Filter: "order"
            )
        );
        yield return Row(
            "tables-filter-ignores-surrounding-spaces",
            "絞り込みの前後の空白は見ない",
            new(ToolboxTab.Tables, ["Orders", "Users"], ["Users"], Filter: "  use ")
        );
        yield return Row(
            "tables-filter-of-spaces-shows-all",
            "空白だけの絞り込みは、絞り込まない",
            new(ToolboxTab.Tables, ["Orders", "Users"], ["Orders", "Users"], Filter: "  ")
        );
        yield return Row(
            "tables-filter-does-not-look-at-columns",
            "カラム名は見ない（カラムを探すのは検索）",
            new(ToolboxTab.Tables, ["Orders", "Users"], [], Filter: "Ref0")
        );
        yield return Row(
            "tables-filtered-list-follows-description",
            "絞り込んだまま説明を書き換えると、一致したテーブルが出る",
            new(
                ToolboxTab.Tables,
                ["Orders: sales", "Users"],
                ["Orders", "Users"],
                Filter: "sales",
                Act: vm => vm.Entities[1].Description = "Sales staff"
            )
        );
        yield return Row(
            "tables-filtered-list-follows-rename-and-undo",
            "絞り込んだまま改名して一致しなくなり、元に戻すとまた出る",
            new(
                ToolboxTab.Tables,
                ["Orders", "Users"],
                ["Orders"],
                Filter: "ord",
                Act: vm =>
                {
                    vm.Entities[0].TableName = "Sales";
                    vm.TableListItems.Should().BeEmpty("改名したテーブルは一致しない");
                    vm.UndoCommand.Execute(null);
                }
            )
        );
        yield return Row(
            "tables-filter-is-shared-with-relationships",
            "絞り込みは 2 つのタブで共通",
            new(
                ToolboxTab.Tables,
                ["A", "B", "C"],
                ["B > C | (FK_C_B)"],
                [new("A", "A"), new("B", "C")],
                Filter: "B",
                Act: vm => vm.ToolboxTab = ToolboxTab.Relationships
            )
        );

        // ---------------- リレーション ----------------

        yield return Row(
            "relationships-sorted-by-parent-child-then-diagram",
            "親の名前・子の名前・図の並びの順に並べる",
            new(
                ToolboxTab.Relationships,
                ["b", "A", "c"],
                ["A > b | z", "A > c | second", "A > c | first", "b > A | y", "b > c | x"],
                [
                    new("b", "c", "x"),
                    new("A", "c", "second"),
                    new("b", "A", "y"),
                    new("A", "c", "first"),
                    new("A", "b", "z"),
                ]
            )
        );
        yield return Row(
            "relationships-sorted-ignoring-case-then-ordinal",
            "親も子も大文字小文字を区別しない序数で並べ、大小だけが違う名前は序数で決める",
            new(
                ToolboxTab.Relationships,
                ["B", "a", "A", "c", "C"],
                [
                    "A > a | r6",
                    "A > B | r5",
                    "A > C | r4",
                    "A > c | r3",
                    "a > B | r2",
                    "B > c | r1",
                ],
                [
                    new("B", "c", "r1"),
                    new("a", "B", "r2"),
                    new("A", "c", "r3"),
                    new("A", "C", "r4"),
                    new("A", "B", "r5"),
                    new("A", "a", "r6"),
                ]
            )
        );
        yield return Row(
            "relationships-name-of-every-kind",
            "保存された名前を出し、無ければ DDL が付ける名前を出す。外部キーを作らないリレーションに DDL の名前は無い",
            new(
                ToolboxTab.Relationships,
                ["P", "A", "B", "C", "D", "E", "F", "G", "H"],
                [
                    "P > A | FK_Own",
                    "P > B | (FK_B_P)",
                    "P > C | (FK_C_P)",
                    "P > D | Logical_Own",
                    "P > E | -",
                    "P > F | Many_Own",
                    "P > G | -",
                    "P > H | -",
                ],
                [
                    new("P", "A", "FK_Own"),
                    new("P", "B"),
                    new("P", "C", "  "),
                    new("P", "D", "Logical_Own", IsLogical: true),
                    new("P", "E", IsLogical: true),
                    new("P", "F", "Many_Own", RelationshipType.ManyToMany, IsPaired: false),
                    new("P", "G", null, RelationshipType.ManyToMany, IsPaired: false),
                    new("P", "H", IsPaired: false),
                ]
            )
        );
        yield return Row(
            "relationships-default-name-follows-other-constraint-name",
            "ほかの制約の名前が変わって既定名が空くと、名前の無いリレーションの名前が変わる",
            new(
                ToolboxTab.Relationships,
                ["P", "C"],
                ["P > C | Renamed", "P > C | (FK_C_P)"],
                [new("P", "C", "FK_C_P"), new("P", "C")],
                Act: vm =>
                {
                    vm.RelationshipListItems[1]
                        .Name.Should()
                        .NotBe("FK_C_P", "既定名は 1 本目がふさいでいる");
                    vm.Relationships[0].ConstraintName = "Renamed";
                }
            )
        );
        yield return Row(
            "relationships-default-name-follows-target-dbms",
            "対象 DBMS を切り替えると、既定名をその DBMS の上限で縮め直す",
            new(
                ToolboxTab.Relationships,
                [LongParent, LongChild],
                [$"{LongParent} > {LongChild} | (FK_{LongChild}_{LongParent})"],
                [new(LongParent, LongChild)],
                Act: vm =>
                {
                    vm.SelectedProvider = vm.Providers.Get(DialectNames.MySql);
                    var shortened = vm.RelationshipListItems.Should().ContainSingle().Which.Name;
                    shortened.Length.Should().BeLessThanOrEqualTo(64).And.BePositive();
                    vm.SelectedProvider = vm.Providers.Get(DialectNames.SqlServer);
                }
            )
        );
        yield return Row(
            "relationships-filter-looks-at-parent-child-and-shown-name",
            "絞り込みは親・子・画面に出ている制約名（DDL が付ける名前を含む）を見る",
            new(
                ToolboxTab.Relationships,
                ["Shop", "Item", "Log", "Other"],
                [
                    "Item > Log | shop_link",
                    "Item > Shop | (FK_Shop_Item)",
                    "Item > Shop | child_only",
                    "Shop > Log | (FK_Log_Shop)",
                    "Shop > Other | parent_only",
                ],
                [
                    new("Shop", "Log"),
                    new("Item", "Shop"),
                    new("Item", "Log", "shop_link"),
                    new("Item", "Other"),
                    new("Shop", "Other", "parent_only"),
                    new("Item", "Shop", "child_only"),
                ],
                Filter: "SHOP"
            )
        );
        yield return Row(
            "relationships-filter-matches-default-name",
            "DDL が付ける名前だけに一致する絞り込みでも出る",
            new(
                ToolboxTab.Relationships,
                ["P", "C"],
                ["P > C | (FK_C_P)"],
                [new("P", "C"), new("P", "C", "own")],
                Filter: "fk_c"
            )
        );
        yield return Row(
            "relationships-follow-type-and-logical",
            "論理の印を付けると、名前の無いリレーションの DDL の名前が消える",
            new(
                ToolboxTab.Relationships,
                ["P", "C"],
                ["P > C | -"],
                [new("P", "C")],
                Act: vm => vm.Relationships[0].IsLogical = true
            )
        );

        // ---------------- 見えていない間 ----------------

        yield return Row(
            "hidden-tools-tab-keeps-lists-empty",
            "作成のボタンのタブを開いている間は、どちらの一覧も空",
            new(
                ToolboxTab.Tables,
                ["P", "C"],
                [],
                [new("P", "C")],
                Act: vm => vm.ToolboxTab = ToolboxTab.Tools
            )
        );
    }

    private static ScenarioRow<ListCase> Row(string id, string description, ListCase input) =>
        new(id, null, description, input);

    [Theory(DisplayName = "一覧は、決めた並びと絞り込みと名前で行を出し、履歴と未保存を変えない")]
    [MemberData(nameof(Ids))]
    public void Row_ShowsExpectedItems(string id)
    {
        var input = Table[id].Input;
        var vm = Build(input);
        var generation = vm.UndoRedo.ChangeGeneration;
        var isDirty = vm.IsDirty;

        vm.ToolboxTab = input.Tab;
        vm.DiagramListFilter = input.Filter;

        vm.UndoRedo.ChangeGeneration.Should()
            .Be(generation, "一覧を開いて絞り込んでも図は変わらない");
        vm.IsDirty.Should().Be(isDirty, "一覧を開いて絞り込んでも未保存にならない");

        input.Act?.Invoke(vm);

        Shown(vm).Should().Equal(input.Expected);
    }

    /// <summary>行を選んだ後の図の選択・作成モード・視点の要求</summary>
    /// <param name="tab">行を選ぶ一覧</param>
    /// <param name="isRelationshipMode">リレーションの作成モード中（始点を選んだ後）か</param>
    [Theory(
        DisplayName = "一覧の行を選ぶと、その 1 つだけが図で選ばれて視点を頼み、作成モードと履歴は変わらない"
    )]
    [InlineData(ToolboxTab.Tables, false)]
    [InlineData(ToolboxTab.Tables, true)]
    [InlineData(ToolboxTab.Relationships, false)]
    [InlineData(ToolboxTab.Relationships, true)]
    public void ChoosingRow_SelectsOnlyThatElement(ToolboxTab tab, bool isRelationshipMode)
    {
        var vm = Build(new(tab, ["A", "B", "C"], [], [new("A", "B"), new("B", "C")]));
        vm.ToolboxTab = tab;

        if (isRelationshipMode)
        {
            vm.StartAddOneToManyCommand.Execute(null);
            vm.OnEntityClicked(vm.Entities[0]);
        }

        // ほかの種類の要素と、同じ種類のほかの要素を選んでおく
        vm.Entities[0].IsSelected = true;
        vm.Entities[1].IsSelected = true;
        vm.Relationships[0].IsSelected = true;
        var generation = vm.UndoRedo.ChangeGeneration;
        var requested = new List<object>();
        vm.ScrollToEntityRequested += (_, entity) => requested.Add(entity);
        vm.ScrollToRelationshipRequested += (_, relationship) => requested.Add(relationship);

        if (tab == ToolboxTab.Tables)
        {
            vm.ChooseTableFromList(vm.TableListItems[2]);
        }
        else
        {
            vm.ChooseRelationshipFromList(vm.RelationshipListItems[1].Relationship);
        }

        object chosen = tab == ToolboxTab.Tables ? vm.Entities[2] : vm.Relationships[1];
        requested.Should().Equal(chosen);
        new object?[] { vm.SelectedEntity, vm.SelectedRelationship }
            .OfType<object>()
            .Should()
            .Equal(chosen);
        vm.Entities.Where(entity => entity.IsSelected)
            .Concat<object>(vm.Relationships.Where(relationship => relationship.IsSelected))
            .Should()
            .Equal(chosen);
        vm.IsRelationshipMode.Should().Be(isRelationshipMode);
        vm.PendingRelationshipSource.Should()
            .Be(isRelationshipMode ? vm.Entities[0] : null, "一覧の行は始点・終点にしない");
        vm.Relationships.Should().HaveCount(2);
        vm.UndoRedo.ChangeGeneration.Should().Be(generation);
    }

    /// <summary>一覧の上の件数と、一覧が空のときの文</summary>
    /// <param name="tab">開くタブ</param>
    /// <param name="isEmpty">図が空か（空でなければ 2 テーブル・1 リレーション）</param>
    /// <param name="filter">絞り込みの文字</param>
    /// <param name="count">件数の文に出る数（絞り込み中は「出ている件数/全体」）</param>
    /// <param name="emptyKey">空のときの文のリソース名（行があれば null）</param>
    [Theory(DisplayName = "一覧は件数を出し、空のときは図に無いのか一致しないのかを出す")]
    [InlineData(ToolboxTab.Tables, false, "", "2", null)]
    [InlineData(ToolboxTab.Tables, false, "  ", "2", null)]
    [InlineData(ToolboxTab.Tables, false, "a", "1/2", null)]
    [InlineData(ToolboxTab.Tables, false, "x", "0/2", "DiagramList_NoMatchingTables")]
    [InlineData(ToolboxTab.Tables, true, "", "0", "DiagramList_NoTables")]
    [InlineData(ToolboxTab.Tables, true, "x", "0/0", "DiagramList_NoTables")]
    [InlineData(ToolboxTab.Relationships, false, "", "1", null)]
    [InlineData(ToolboxTab.Relationships, false, "x", "0/1", "DiagramList_NoMatchingRelationships")]
    [InlineData(ToolboxTab.Relationships, true, "", "0", "DiagramList_NoRelationships")]
    public void Summary_ShowsCountAndEmptyText(
        ToolboxTab tab,
        bool isEmpty,
        string filter,
        string count,
        string? emptyKey
    )
    {
        var vm = Build(
            isEmpty ? new(tab, [], []) : new(tab, ["A", "B"], [], [new("A", "B", "own")])
        );
        vm.ToolboxTab = tab;
        var notified = new List<string?>();
        vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        vm.DiagramListFilter = "-";
        notified
            .Should()
            .Contain([nameof(vm.DiagramListCountText), nameof(vm.DiagramListEmptyText)]);

        vm.DiagramListFilter = filter;

        var numbers = count.Split('/').Cast<object>().ToArray();
        vm.DiagramListCountText.Should()
            .Be(
                string.Format(
                    numbers.Length == 1
                        ? Strings.DiagramList_Count
                        : Strings.DiagramList_FilteredCount,
                    numbers
                )
            );
        vm.DiagramListEmptyText.Should()
            .Be(
                emptyKey is null
                    ? string.Empty
                    : Strings.ResourceManager.GetString(emptyKey, Strings.Culture)
            );
    }

    /// <summary>一覧の行の文字（形は <see cref="ListCase.Expected"/>）</summary>
    private static IEnumerable<string> Shown(MainViewModel vm) =>
        vm
            .TableListItems.Select(entity => entity.TableName)
            .Concat(
                vm.RelationshipListItems.Select(item =>
                    $"{item.Relationship.Source.TableName} > {item.Relationship.Target.TableName} | "
                    + (
                        !item.HasName ? "-"
                        : item.IsDefaultName ? $"({item.Name})"
                        : item.Name
                    )
                )
            );

    private static MainViewModel Build(ListCase input)
    {
        var relationships = input.Relationships ?? [];
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };

        foreach (var table in input.Tables)
        {
            var parts = table.Split(": ");
            var entity = new Entity
            {
                TableName = parts[0],
                Description = parts.Length > 1 ? parts[1] : string.Empty,
            };
            entity.Columns.Add(
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                }
            );

            // リレーションごとに別の子の列を使う（同じ列ペアの 2 本にしない）
            for (var i = 0; i < Math.Max(1, relationships.Length); i++)
            {
                entity.Columns.Add(new Column { Name = "Ref" + i, DataType = "int" });
            }

            diagram.Entities.Add(entity);
        }

        for (var i = 0; i < relationships.Length; i++)
        {
            var row = relationships[i];
            var parent = diagram.Entities.Single(entity => entity.TableName == row.Parent);
            var child = diagram.Entities.Single(entity => entity.TableName == row.Child);
            var relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = row.Type,
                ConstraintName = row.Name,
                IsLogical = row.IsLogical,
            };

            if (row.IsPaired)
            {
                relationship.ColumnPairs.Add(
                    new RelationshipColumnPair
                    {
                        SourceColumnId = parent.Columns[0].Id,
                        TargetColumnId = child.Columns[1 + i].Id,
                    }
                );
            }

            diagram.Relationships.Add(relationship);
        }

        var vm = new MainViewModel(
            new StubDialogService(),
            providers: new DatabaseProviderRegistry([new SqlServerProvider(), new MySqlProvider()])
        );
        vm.ReplaceDiagramFromModule(diagram);

        return vm;
    }
}
