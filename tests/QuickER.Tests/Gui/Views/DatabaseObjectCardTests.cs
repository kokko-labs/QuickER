using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Resources;
using QuickER.ViewModels;
using Xunit;
using static QuickER.Tests.TestSupport.WpfApplicationTestSupport;
using ObjectStrings = QuickER.Provider.Resources.Strings;

namespace QuickER.Tests.Gui.Views;

/// <summary>プロパティパネルの「データベースにだけある設定」のカード（出す文と、XAML の配線）を検証するテストクラス</summary>
/// <remarks>
/// 出す文は <see cref="DatabaseObjectCard"/> を行で見る。カードを出す条件・行の実体化・開閉は束縛の組み合わせで成り立ち、
/// 束縛が切れても WPF は何も言わずに空で出すので、画面外の実ウィンドウで見る。
/// </remarks>
public class DatabaseObjectCardTests
{
    private static readonly Guid TableId = new("77777777-0000-0000-0000-000000000001");
    private static readonly Guid OtherTableId = new("77777777-0000-0000-0000-000000000002");

    /// <summary>カードの文の行（物の並び → 出す行。見出しは <c>#</c>、印は <c>{}</c> で書く）</summary>
    private static readonly (string Name, DatabaseObject[] Objects, Func<string[]> Lines)[] Rows =
    [
        (
            "unique-index-goes-before-index",
            [
                Of(DatabaseObjectKind.Index, "ix_a", "A"),
                Of(DatabaseObjectKind.Index, "ux_b", "B", "A") with
                {
                    IsUnique = true,
                },
            ],
            () =>
                [
                    $"# {ObjectStrings.DatabaseObjects_UniqueIndex}",
                    "ux_b: B, A",
                    $"# {ObjectStrings.DatabaseObjects_Index}",
                    "ix_a: A",
                ]
        ),
        (
            "index-marks-and-expression",
            [
                Of(DatabaseObjectKind.Index, "ix_all", "A") with
                {
                    HasExpression = true,
                    IsPartial = true,
                    IsDisabled = true,
                },
                Of(DatabaseObjectKind.Index, "ix_partial", "A") with
                {
                    IsPartial = true,
                },
                Of(DatabaseObjectKind.Index, "ix_disabled", "A") with
                {
                    IsDisabled = true,
                },
                Of(DatabaseObjectKind.Index, "ix_expression") with
                {
                    HasExpression = true,
                },
                Of(DatabaseObjectKind.Index, "ix_unknown_columns"),
            ],
            () =>
                [
                    $"# {ObjectStrings.DatabaseObjects_Index}",
                    $"ix_all: A, {ObjectStrings.DatabaseObjects_Expression} {{{ObjectStrings.DatabaseObjects_Partial}}} {{{ObjectStrings.DatabaseObjects_Disabled}}}",
                    $"ix_partial: A {{{ObjectStrings.DatabaseObjects_Partial}}}",
                    $"ix_disabled: A {{{ObjectStrings.DatabaseObjects_Disabled}}}",
                    $"ix_expression: {ObjectStrings.DatabaseObjects_Expression}",
                    "ix_unknown_columns:",
                ]
        ),
        (
            "every-other-kind",
            [
                Of(DatabaseObjectKind.Trigger, "tr_on"),
                Of(DatabaseObjectKind.Trigger, "tr_off") with
                {
                    IsDisabled = true,
                },
                Of(DatabaseObjectKind.CheckConstraint, "ck_a", "A"),
                Of(DatabaseObjectKind.ColumnDefault, null, "A", "B"),
                Of(DatabaseObjectKind.InboundForeignKey, "fk_in", "A") with
                {
                    OtherTable = "sales.Lines",
                },
                Of(DatabaseObjectKind.InboundForeignKey, "fk_unknown_columns") with
                {
                    OtherTable = "sales.Lines",
                },
                Of(DatabaseObjectKind.DisabledConstraint, "pk_off", "A"),
            ],
            () =>
                [
                    $"# {ObjectStrings.DatabaseObjects_Trigger}",
                    "tr_on:",
                    $"tr_off: {{{ObjectStrings.DatabaseObjects_Disabled}}}",
                    $"# {ObjectStrings.DatabaseObjects_CheckConstraint}",
                    "ck_a: A",
                    $"# {ObjectStrings.DatabaseObjects_ColumnDefault}",
                    ": A, B",
                    $"# {ObjectStrings.DatabaseObjects_InboundForeignKey}",
                    $"fk_in: {From("sales.Lines")} / A",
                    $"fk_unknown_columns: {From("sales.Lines")}",
                    $"# {ObjectStrings.DatabaseObjects_DisabledConstraint}",
                    "pk_off: A",
                ]
        ),
    ];

    /// <summary>行の名前</summary>
    public static TheoryData<string> Names() => [.. Rows.Select(row => row.Name)];

    [Theory(DisplayName = "データベースにだけある設定のカード: 種類ごとの並びと行の文")]
    [MemberData(nameof(Names))]
    public void Card_ListsObjectsByKind(string name)
    {
        var row = Rows.Single(item => item.Name == name);

        Lines(CardOf(Table("sqlserver", row.Objects), "sqlserver")).Should().Equal(row.Lines());
    }

    [Theory(
        DisplayName = "データベースにだけある設定のカード: 題の件数は、画面に並ぶ名前と既定値の列の数の和"
    )]
    [InlineData(1, 0, 1)]
    [InlineData(0, 1, 1)]
    [InlineData(0, 3, 3)]
    [InlineData(2, 3, 5)]
    public void Card_TitleCountsVisibleNames(int named, int defaultColumns, int expected)
    {
        List<DatabaseObject> objects =
        [
            .. Enumerable
                .Range(1, named)
                .Select(i => Of(DatabaseObjectKind.Index, $"ix_{i}", "A", "B")),
        ];

        if (defaultColumns > 0)
        {
            objects.Add(
                Of(
                    DatabaseObjectKind.ColumnDefault,
                    null,
                    [.. Enumerable.Range(1, defaultColumns).Select(i => $"C{i}")]
                )
            );
        }

        CardOf(Table("sqlserver", [.. objects]), "sqlserver").Title.Should().Be(Title(expected));
    }

    [Fact(DisplayName = "データベースにだけある設定のカード: どの種類にも見出しがある")]
    public void Card_HasTitleForEveryKind()
    {
        foreach (var kind in Enum.GetValues<DatabaseObjectKind>())
        {
            CardOf(Table("sqlserver", [Of(kind, "x")]), "sqlserver")
                .Groups.Should()
                .ContainSingle()
                .Which.Title.Should()
                .NotBeNullOrEmpty($"{kind} の見出しが要る");
        }
    }

    [Theory(
        DisplayName = "データベースにだけある設定のカード: 日時は現地の時刻で、DBMS の名前は図の対象と違うときだけ出す"
    )]
    [InlineData("sqlserver", "sqlserver", null)]
    [InlineData("SqlServer", "sqlserver", null)]
    [InlineData("sqlite", "sqlserver", "SQLite")]
    [InlineData("sqlserver", "sqlite", "SQL Server")]
    [InlineData("unknown-dbms", "sqlserver", "unknown-dbms")]
    public void Card_ShowsReadAt(string readFrom, string diagram, string? shownDbms)
    {
        var card = CardOf(Table(readFrom, [Of(DatabaseObjectKind.Trigger, "t")]), diagram);

        card.ReadAt.Should()
            .Be(
                shownDbms is null
                    ? string.Format(Strings.DatabaseObjects_ReadAt, "2026/01/02 12:04")
                    : string.Format(
                        Strings.DatabaseObjects_ReadAtFrom,
                        "2026/01/02 12:04",
                        shownDbms
                    )
            );
        card.UnreadNote.Should()
            .Be(readFrom == "sqlite" ? ObjectStrings.DatabaseObjects_SqliteCheckNotRead : null);
    }

    [Theory(
        DisplayName = "データベースにだけある設定のカード: 図のテーブルが今指すスキーマと違うスキーマから読んだときだけ、読んだスキーマの名前を出す"
    )]
    [InlineData("sqlserver", null, "sales", "Orders", "dbo")]
    [InlineData("sqlserver", "sales", null, "Orders", "sales")]
    [InlineData("sqlserver", "sales", "dbo", "Orders", "sales")]
    [InlineData("sqlserver", "sales", "sales", "Orders", null)]
    [InlineData("sqlserver", "sales", "Sales", "Orders", "sales")]
    [InlineData("sqlserver", null, "dbo", "Orders", null)]
    [InlineData("sqlserver", null, null, "Orders", null)]
    [InlineData("sqlserver", null, "sales", "hr.Orders", null)]
    [InlineData("postgresql", null, "sales", "Orders", "public")]
    [InlineData("postgresql", null, "public", "Orders", null)]
    [InlineData("sqlite", null, "sales", "Orders", null)]
    [InlineData("unknown-dbms", "sales", null, "Orders", null)]
    public void Card_ShowsSchemaItWasReadFrom(
        string dbms,
        string? readFrom,
        string? diagramSchema,
        string tableName,
        string? shownSchema
    )
    {
        var table = Table(dbms, [Of(DatabaseObjectKind.Trigger, "t")], readFrom);

        CardOf(table, dbms, tableName, diagramSchema)
            .ReadAt.Should()
            .Be(
                shownSchema is null
                    ? string.Format(Strings.DatabaseObjects_ReadAt, "2026/01/02 12:04")
                    : string.Format(
                        Strings.DatabaseObjects_ReadAtFromSchema,
                        "2026/01/02 12:04",
                        shownSchema
                    )
            );
    }

    [Fact(
        DisplayName = "データベースにだけある設定のカード: 違う DBMS から読んだときは、DBMS の名前だけを出す"
    )]
    public void Card_OtherDbmsGoesBeforeSchema() =>
        CardOf(
            Table("sqlite", [Of(DatabaseObjectKind.Trigger, "t")]),
            "sqlserver",
            diagramSchema: "sales"
        )
            .ReadAt.Should()
            .Be(string.Format(Strings.DatabaseObjects_ReadAtFrom, "2026/01/02 12:04", "SQLite"));

    [Fact(
        DisplayName = "データベースにだけある設定のカード: 一覧のあるテーブルでだけ出し、差し替えと開閉に追従する"
    )]
    public void Card_Wiring() => RunInIsolatedWindow(AssertCard);

    /// <summary>表示済みウィンドウの上で、カードを出す条件・行の実体化・開閉を確かめる</summary>
    private static void AssertCard(MainViewModel vm, MainWindow window)
    {
        vm.ReplaceDiagramFromModule(
            new ErDiagram
            {
                TableSchema = "sales",
                Entities =
                {
                    new Entity { Id = TableId, TableName = "Orders" },
                    new Entity { Id = OtherTableId, TableName = "Customers" },
                },
            },
            new Dictionary<Guid, TableDatabaseObjects>
            {
                [TableId] = Table(
                    "sqlserver",
                    [
                        Of(DatabaseObjectKind.Index, "ix_code", "Code") with
                        {
                            IsPartial = true,
                        },
                        Of(DatabaseObjectKind.ColumnDefault, null, "Status"),
                    ]
                ),
            }
        );

        var card = (Border)window.FindName("DatabaseObjectCardBorder")!;

        vm.SelectedEntity = vm.Entities.Single(entity => entity.Id == OtherTableId);
        Flush(window);
        card.IsVisible.Should().BeFalse("一覧の無いテーブルでは出さない");

        vm.SelectedEntity = vm.Entities.Single(entity => entity.Id == TableId);
        Flush(window);
        card.IsVisible.Should().BeTrue("一覧のあるテーブルでは出す");
        VisibleTexts(card)
            .Should()
            .ContainInOrder(
                Title(2),
                ObjectStrings.DatabaseObjects_Index,
                ObjectStrings.DatabaseObjects_Partial,
                "ix_code",
                "Code",
                ObjectStrings.DatabaseObjects_ColumnDefault,
                "Status"
            );
        Children<TextBoxBase>(card).Should().BeEmpty("読み取り専用");

        // 図のスキーマの名前（sales）と違う所から読んだ文は、テーブルの名前にスキーマを書けば消える
        // （画面は手元の時刻帯で出す）
        var readFromDefault = string.Format(
            Strings.DatabaseObjects_ReadAtFromSchema,
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).LocalDateTime.ToString(
                "yyyy/MM/dd HH:mm",
                CultureInfo.InvariantCulture
            ),
            "dbo"
        );
        VisibleTexts(card).Should().Contain(readFromDefault);
        vm.SelectedEntity!.TableName = "hr.Orders";
        Flush(window);
        VisibleTexts(card).Should().NotContain(readFromDefault);

        // 見出しの開閉：畳むと中身だけが消え、開くと戻る
        var toggle = Children<ToggleButton>(card).Should().ContainSingle().Subject;
        toggle.IsChecked = false;
        Flush(window);
        VisibleTexts(card)
            .Should()
            .NotContain("ix_code")
            .And.Contain(Title(2), "件数は畳んでいる間も出す");
        toggle.IsChecked = true;
        Flush(window);

        // 選んだままの差し替え（同期の後の更新）
        vm.UpdateDatabaseObjects(
            new Dictionary<Guid, TableDatabaseObjects>
            {
                [TableId] = Table("sqlite", [Of(DatabaseObjectKind.Trigger, "tr_new")]),
            }
        );
        Flush(window);
        VisibleTexts(card)
            .Should()
            .Contain([Title(1), "tr_new", ObjectStrings.DatabaseObjects_SqliteCheckNotRead])
            .And.NotContain("ix_code");

        vm.UpdateDatabaseObjects(new Dictionary<Guid, TableDatabaseObjects>());
        Flush(window);
        card.IsVisible.Should().BeFalse("物が無くなれば消える");

        vm.SelectedEntity = null;
        Flush(window);
        card.IsVisible.Should().BeFalse("テーブルを選んでいない間は出さない");
    }

    /// <summary>束縛とレイアウトを流し切る</summary>
    private static void Flush(MainWindow window)
    {
        window.UpdateLayout();
        DoEvents();
    }

    /// <summary>物 1 つ</summary>
    private static DatabaseObject Of(
        DatabaseObjectKind kind,
        string? name,
        params string[] columns
    ) =>
        new()
        {
            Kind = kind,
            Name = name,
            Columns = columns,
        };

    /// <summary>1 つのテーブルの一覧</summary>
    private static TableDatabaseObjects Table(
        string dbms,
        DatabaseObject[] objects,
        string? tableSchema = null
    ) =>
        new()
        {
            TableSchema = tableSchema,
            ReadAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Dbms = dbms,
            Objects = objects,
        };

    /// <summary>カードの中身（協定世界時より 9 時間進んだ所で見る）</summary>
    private static DatabaseObjectCard CardOf(
        TableDatabaseObjects table,
        string diagramDbms,
        string tableName = "Orders",
        string? diagramSchema = null
    ) =>
        DatabaseObjectCard.Create(
            table,
            tableName,
            diagramDbms,
            diagramSchema,
            new IDatabaseProvider[] { new SqlServerProvider(), new SqliteProvider() },
            TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), null, null)
        );

    /// <summary>件数つきの題</summary>
    private static string Title(int count) =>
        string.Format(Strings.Property_DatabaseObjectsHeader, count);

    /// <summary>参照元の文</summary>
    private static string From(string table) =>
        string.Format(ObjectStrings.DatabaseObjects_FromTable, table);

    /// <summary>カードの中身を 1 件 1 行で書く</summary>
    private static List<string> Lines(DatabaseObjectCard card) =>
        [
            .. card.Groups.SelectMany(group =>
                group
                    .Items.Select(item =>
                        $"{item.Name}: {item.Target} {string.Join(" ", item.Marks.Select(mark => $"{{{mark}}}"))}"
                            .Replace("  ", " ")
                            .TrimEnd()
                    )
                    .Prepend($"# {group.Title}")
            ),
        ];

    /// <summary>見えている文（木の順。印は名前より先に並ぶ）</summary>
    private static List<string> VisibleTexts(DependencyObject root) =>
        [
            .. Children<TextBlock>(root)
                .Where(text => text.IsVisible && text.Text.Length > 0)
                .Select(text => text.Text),
        ];

    /// <summary>視覚ツリーの指定型の子孫を、木の順に並べる</summary>
    private static IEnumerable<T> Children<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Children<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
