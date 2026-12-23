using System.Collections.Generic;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>
/// <see cref="MainViewModel"/> のエンティティ検索（Ctrl+F オーバーレイ）ロジックを検証するテストクラス
/// </summary>
/// <remarks>WPF UI スレッドに依存しない絞り込み・巡回・開閉ロジックのみを対象とする（視点適用は View 側の責務）。</remarks>
public class MainViewModelSearchTests
{
    /// <summary>テーブル名・カラムを持つエンティティを VM に直接投入する</summary>
    private static EntityViewModel AddEntity(
        MainViewModel vm,
        string tableName,
        params string[] columnNames
    )
    {
        var model = new Entity
        {
            TableName = tableName,
            Columns = columnNames.Select(name => new Column { Name = name }).ToList(),
        };
        var entity = new EntityViewModel(model);
        vm.Entities.Add(entity);

        return entity;
    }

    /// <summary>3 エンティティを持つ標準的な図を組み立てる</summary>
    private static MainViewModel BuildSampleDiagram()
    {
        var vm = new MainViewModel();
        AddEntity(vm, "Customer", "CustomerId", "Name");
        AddEntity(vm, "Order", "OrderId", "CustomerId", "OrderDate");
        AddEntity(vm, "Product", "ProductId", "Price");

        return vm;
    }

    /// <summary>絞り込みの行</summary>
    /// <param name="Tables">図のテーブル（「テーブル名: 列, 列」）</param>
    /// <param name="Query">検索語</param>
    /// <param name="CaseSensitive">大文字小文字を区別するか</param>
    /// <param name="Expected">期待する結果の表示（一致した箇所を [ ] で囲む・並びも見る）</param>
    private sealed record SearchRow(
        string[] Tables,
        string Query,
        bool CaseSensitive,
        string[] Expected
    );

    /// <summary>標準の図（<see cref="BuildSampleDiagram"/> と同じ名前）</summary>
    private static readonly string[] Sample =
    [
        "Customer: CustomerId, Name",
        "Order: OrderId, CustomerId, OrderDate",
        "Product: ProductId, Price",
    ];

    /// <summary>行の Id → 行</summary>
    private static readonly IReadOnlyDictionary<string, SearchRow> Rows = new Dictionary<
        string,
        SearchRow
    >
    {
        ["テーブル名の部分一致"] = new(
            Sample,
            "rodu",
            false,
            ["P[rodu]ct", "Product (P[rodu]ctId)"]
        ),
        ["カラム名だけの一致"] = new(Sample, "date", false, ["Order (Order[Date])"]),
        ["区別しないと大文字小文字の違いも一致する"] = new(
            Sample,
            "PRICE",
            false,
            ["Product ([Price])"]
        ),
        ["区別すると大文字小文字の違いは一致しない"] = new(Sample, "PRICE", true, []),
        ["区別すると綴りどおりの箇所だけが一致する"] = new(
            ["idTable: Id, ID, xid"],
            "id",
            true,
            ["[id]Table", "idTable (x[id])"]
        ),
        ["テーブル名と複数の列が一致すると、それぞれが 1 件になる"] = new(
            Sample,
            "order",
            false,
            ["[Order]", "Order ([Order]Id)", "Order ([Order]Date)"]
        ),
        ["別のテーブルの同じ名前の列も、それぞれが 1 件になる"] = new(
            Sample,
            "CustomerId",
            false,
            ["Customer ([CustomerId])", "Order ([CustomerId])"]
        ),
        ["1 つの名前の中の複数の箇所は、左から 1 件ずつになる"] = new(
            ["Id_ID: x_x_x"],
            "id",
            false,
            ["[Id]_ID", "Id_[ID]"]
        ),
        ["列の名前の中の複数の箇所も 1 件ずつになる"] = new(
            ["T: x_x"],
            "x",
            false,
            ["T ([x]_x)", "T (x_[x])"]
        ),
        ["重なる箇所は数えない（端数）"] = new(["aaa"], "aa", false, ["[aa]a"]),
        ["重なる箇所は数えない（ちょうど 2 つ）"] = new(
            ["aaaa"],
            "aa",
            false,
            ["[aa]aa", "aa[aa]"]
        ),
        ["検索語の前後の空白は除く"] = new(Sample, "  price ", false, ["Product ([Price])"]),
        ["一致なし"] = new(Sample, "zzz", false, []),
        ["空の検索語"] = new(Sample, "", false, []),
        ["空白だけの検索語"] = new(["a b: c d"], "  ", false, []),
    };

    /// <summary>行の Id の一覧</summary>
    public static TheoryData<string> RowIds => new(Rows.Keys);

    [Theory(DisplayName = "検索: 一致した箇所 1 つにつき 1 件を、図の並びの順で出す")]
    [MemberData(nameof(RowIds))]
    public void Search_ListsEveryOccurrence(string id)
    {
        var row = Rows[id];
        var vm = new MainViewModel();

        foreach (var table in row.Tables)
        {
            var parts = table.Split(": ");
            AddEntity(vm, parts[0], parts.Length == 1 ? [] : parts[1].Split(", "));
        }

        // 行の前に別の結果を出しておく（空になる行が、前の結果を残さないことも見る）
        vm.IsSearchCaseSensitive = row.CaseSensitive;
        vm.SearchQuery = "a";
        vm.SearchQuery = row.Query;

        vm.SearchResults.Select(result =>
                $"{result.BeforeMatch}[{result.MatchedText}]{result.AfterMatch}"
            )
            .Should()
            .Equal(row.Expected);
        vm.MatchCountText.Should()
            .Be(row.Expected.Length == 0 ? "0/0" : $"1/{row.Expected.Length}");
    }

    /// <summary>絞り込み時に最初の一致へジャンプ（選択更新＋ScrollToEntityRequested 発火）することを検証する</summary>
    [Fact(DisplayName = "検索: 絞り込みと大文字小文字の切り替えで最初の一致へジャンプ")]
    public void Search_JumpsToFirstMatch_OnQueryChange()
    {
        var vm = BuildSampleDiagram();
        var jumped = new List<EntityViewModel>();
        vm.ScrollToEntityRequested += (_, entity) => jumped.Add(entity);

        vm.SearchQuery = "date";

        vm.MatchCountText.Should().Be("1/1");
        vm.SelectedEntity.Should().Be(vm.Entities[1]);
        vm.SelectedColumn.Should().Be(vm.Entities[1].Columns[2], "列の一致では列も選ぶ");
        jumped.Should().Equal(vm.Entities[1]);

        vm.SearchQuery = "order";
        vm.SelectedColumn.Should().BeNull("テーブル名の一致では列の選択を解く");

        vm.IsSearchCaseSensitive = true;
        vm.MatchCountText.Should().Be("0/0");

        vm.IsSearchCaseSensitive = false;
        vm.MatchCountText.Should().Be("1/3");
        jumped.Should().HaveCount(3, "一致が 0 件ならジャンプしない");
    }

    /// <summary>Enter 相当（GoToNextMatch）で次の一致箇所へ進み、末尾で先頭へラップすることを検証する</summary>
    [Fact(DisplayName = "巡回: 同じ名前の中・同じテーブルの列も 1 件ずつ進み、末尾で先頭へラップ")]
    public void GoToNextMatch_CyclesAndWraps()
    {
        var vm = new MainViewModel();
        AddEntity(vm, "x_x", "a", "x");
        AddEntity(vm, "T", "x");
        var jumped = new List<(EntityViewModel?, ColumnViewModel?)>();
        vm.ScrollToEntityRequested += (_, _) => jumped.Add((vm.SelectedEntity, vm.SelectedColumn));
        var counts = new List<string>();

        vm.SearchQuery = "x";
        counts.Add(vm.MatchCountText);

        for (var i = 0; i < 4; i++)
        {
            vm.GoToNextMatchCommand.Execute(null);
            counts.Add(vm.MatchCountText);
        }

        counts.Should().Equal("1/4", "2/4", "3/4", "4/4", "1/4");
        jumped
            .Should()
            .Equal(
                (vm.Entities[0], null),
                (vm.Entities[0], null),
                (vm.Entities[0], vm.Entities[0].Columns[1]),
                (vm.Entities[1], vm.Entities[1].Columns[0]),
                (vm.Entities[0], null)
            );
    }

    /// <summary>候補選択（クリック相当）でそのエンティティへジャンプすることを検証する</summary>
    [Fact(DisplayName = "巡回: 候補選択でそのエンティティへジャンプ")]
    public void SelectedSearchResult_JumpsToChosenEntity()
    {
        var vm = BuildSampleDiagram();
        var jumped = new List<EntityViewModel>();
        vm.SearchQuery = "id"; // CustomerId / OrderId / CustomerId / ProductId
        vm.ScrollToEntityRequested += (_, entity) => jumped.Add(entity);

        vm.SelectedSearchResult = vm.SearchResults[2];

        vm.MatchCountText.Should().Be("3/4");
        vm.SelectedEntity.Should().Be(vm.Entities[1]);
        vm.SelectedColumn.Should().Be(vm.Entities[1].Columns[1]);
        jumped.Should().Equal(vm.Entities[1]);
    }

    /// <summary>OpenSearch で表示され、既存クエリが再評価されることを検証する</summary>
    [Fact(DisplayName = "開閉: Open で表示＋既存クエリ再評価")]
    public void OpenSearch_ShowsOverlayAndReevaluatesQuery()
    {
        var vm = new MainViewModel();
        AddEntity(vm, "Customer", "Code");
        vm.SearchQuery = "custo";
        vm.SearchResults.Should().ContainSingle();

        // 開く前にエンティティを追加しても、Open で再評価すれば反映される
        AddEntity(vm, "CustomerSegment", "SegmentId");

        vm.OpenSearchCommand.Execute(null);

        vm.IsSearchOverlayVisible.Should().BeTrue();
        vm.SearchResults.Should().HaveCount(2);
    }

    /// <summary>CloseSearch で非表示になることを検証する</summary>
    [Fact(DisplayName = "開閉: Close で非表示")]
    public void CloseSearch_HidesOverlay()
    {
        var vm = BuildSampleDiagram();
        vm.OpenSearchCommand.Execute(null);

        vm.CloseSearchCommand.Execute(null);

        vm.IsSearchOverlayVisible.Should().BeFalse();
    }
}
