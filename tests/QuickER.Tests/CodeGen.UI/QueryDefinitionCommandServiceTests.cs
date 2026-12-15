using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestDoubles;
using CodeGenStrings = QuickER.CodeGen.UI.Resources.Strings;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// <see cref="QueryDefinitionCommandService"/> が、ダイアログの確定結果を、変わったときだけ、開いている間に図が変わっていなければ
/// ホストのクエリへ当てることを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// ホストは <see cref="StubErDiagramHost"/>、ダイアログ提示はテスト内フェイクに差し替える。フェイクはダイアログと同じく、
/// 開いた図のクエリを複製して編集した一覧を返す。開いている間の図の変化（外部変更の自動再読込・内蔵チャットのツールの編集）は、
/// フェイクの中でホストの世代を進めて模す。列の名前の変更の追従は、ホストの図のクエリの定義をその場で書き換えて世代を進める。
/// </para>
/// </remarks>
public class QueryDefinitionCommandServiceTests
{
    /// <summary>ダイアログでの編集</summary>
    public enum DialogEdit
    {
        /// <summary>キャンセル（結果なし）</summary>
        Cancel,

        /// <summary>何も変えずに OK</summary>
        Unchanged,

        /// <summary>1 つのクエリの説明を変えて OK</summary>
        Changed,

        /// <summary>クエリの並びだけを変えて OK</summary>
        Reordered,
    }

    /// <summary>ダイアログを開いている間に図に起きること</summary>
    public enum DuringDialog
    {
        /// <summary>何も起きない</summary>
        None,

        /// <summary>図の世代が進む（外部変更の自動再読込・内蔵チャットのツールの編集）</summary>
        RevisionAdvances,

        /// <summary>ホストの図のクエリの定義がその場で書き換わり、世代が進む（列の名前の変更の追従）</summary>
        RewrittenInPlace,
    }

    /// <summary>行の期待</summary>
    public enum Outcome
    {
        /// <summary>ReplaceQueries を呼ばず、何も知らせない</summary>
        Nothing,

        /// <summary>ダイアログの結果で ReplaceQueries を呼ぶ</summary>
        Replaced,

        /// <summary>ReplaceQueries を呼ばず、取りやめをダイアログで知らせる</summary>
        Abandoned,
    }

    /// <summary>確定の行（編集 × 開いている間の図の変化 → 期待）</summary>
    /// <param name="Edit">ダイアログでの編集</param>
    /// <param name="During">開いている間に図に起きること</param>
    /// <param name="Expected">期待</param>
    public sealed record Row(DialogEdit Edit, DuringDialog During, Outcome Expected);

    /// <summary>確定の行の表（編集 4 種 × 図の変化 3 種の全部の組。期待は値で書く）</summary>
    private static readonly IReadOnlyDictionary<string, Row> Rows = new Dictionary<string, Row>
    {
        ["cancel-unchanged-diagram"] = new(DialogEdit.Cancel, DuringDialog.None, Outcome.Nothing),
        ["cancel-revision-advances"] = new(
            DialogEdit.Cancel,
            DuringDialog.RevisionAdvances,
            Outcome.Nothing
        ),
        ["cancel-rewritten-in-place"] = new(
            DialogEdit.Cancel,
            DuringDialog.RewrittenInPlace,
            Outcome.Nothing
        ),
        // 何も変えない OK は呼ばない（ReplaceQueries は呼ばれるたびに図を未保存にする）
        ["unchanged-ok-unchanged-diagram"] = new(
            DialogEdit.Unchanged,
            DuringDialog.None,
            Outcome.Nothing
        ),
        // 図が変わっていても、捨てる編集が無いので取りやめを知らせない
        ["unchanged-ok-revision-advances"] = new(
            DialogEdit.Unchanged,
            DuringDialog.RevisionAdvances,
            Outcome.Nothing
        ),
        // 開く前のクエリは値で控えるので、ホストの定義がその場で書き換わっても「変えた」にならない
        ["unchanged-ok-rewritten-in-place"] = new(
            DialogEdit.Unchanged,
            DuringDialog.RewrittenInPlace,
            Outcome.Nothing
        ),
        ["changed-ok-unchanged-diagram"] = new(
            DialogEdit.Changed,
            DuringDialog.None,
            Outcome.Replaced
        ),
        ["changed-ok-revision-advances"] = new(
            DialogEdit.Changed,
            DuringDialog.RevisionAdvances,
            Outcome.Abandoned
        ),
        ["changed-ok-rewritten-in-place"] = new(
            DialogEdit.Changed,
            DuringDialog.RewrittenInPlace,
            Outcome.Abandoned
        ),
        // 並びだけの違いも変えた結果（生成コードのメソッドの並びが変わる）
        ["reordered-ok-unchanged-diagram"] = new(
            DialogEdit.Reordered,
            DuringDialog.None,
            Outcome.Replaced
        ),
        ["reordered-ok-revision-advances"] = new(
            DialogEdit.Reordered,
            DuringDialog.RevisionAdvances,
            Outcome.Abandoned
        ),
        ["reordered-ok-rewritten-in-place"] = new(
            DialogEdit.Reordered,
            DuringDialog.RewrittenInPlace,
            Outcome.Abandoned
        ),
    };

    /// <summary>確定の行の Id</summary>
    public static TheoryData<string> RowIds => new(Rows.Keys);

    /// <summary>
    /// 確定の行ごとに、<see cref="IErDiagramHost.ReplaceQueries"/> に渡した一覧（か呼ばないこと）と、知らせたダイアログ
    /// （か知らせないこと）を検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 表は編集 × 図の変化の全部の組を持つ（<see cref="Rows_CoverEveryCombination"/>）。何も変えない OK を当てると
    /// 何も変えない行が赤、世代を比べないと変えた × 図の変化の行が赤、世代を何も変えない比較より前に比べると
    /// 何も変えない × 図の変化の行が赤、開く前のクエリを参照のまま控えるとその場の書き換えの行が赤になる。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "クエリ定義ダイアログの確定は、変わったときだけ、開いている間に図が変わっていなければ当てる"
    )]
    [MemberData(nameof(RowIds))]
    public void Run_AppliesOnlyChangedResultToUnchangedDiagram(string id)
    {
        var row = Rows[id];
        var diagram = CreateDiagram();
        var host = new StubErDiagramHost { DiagramToReturn = diagram, DiagramRevisionToReturn = 7 };
        var dialogs = new StubDialogService();
        var presenter = new EditingPresenter(host, row.Edit, row.During);

        new QueryDefinitionCommandService(host, presenter, dialogs).Run();

        presenter.ShowCallCount.Should().Be(1);
        presenter.LastDiagram.Should().BeSameAs(diagram);

        switch (row.Expected)
        {
            case Outcome.Nothing:
                host.LastReplacedQueries.Should().BeNull();
                dialogs.InformationMessages.Should().BeEmpty();
                break;

            case Outcome.Replaced:
                host.LastReplacedQueries.Should().BeSameAs(presenter.LastResult);
                dialogs.InformationMessages.Should().BeEmpty();
                break;

            case Outcome.Abandoned:
                host.LastReplacedQueries.Should().BeNull();
                dialogs
                    .InformationMessages.Should()
                    .Equal(CodeGenStrings.QueryDialog_DiagramChangedWhileOpen);
                break;
        }
    }

    /// <summary>確定の行の表が、編集 × 図の変化の全部の組をちょうど 1 回ずつ持つことを検証する</summary>
    [Fact(DisplayName = "クエリ定義ダイアログの確定の行は、編集と図の変化の全部の組を持つ")]
    public void Rows_CoverEveryCombination()
    {
        var expected =
            from edit in Enum.GetValues<DialogEdit>()
            from during in Enum.GetValues<DuringDialog>()
            select (edit, during);

        Rows.Values.Select(row => (row.Edit, row.During))
            .Should()
            .BeEquivalentTo(expected, options => options.WithoutStrictOrdering());
        Rows.Values.Select(row => (row.Edit, row.During)).Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// ダイアログへ図の方言の型カタログを渡し（列で型付けした行を「なし」へ戻したときの型トークンの変換に使う）、
    /// 方言を解決できなければ null を渡すことを検証する
    /// </summary>
    [Fact(DisplayName = "クエリ定義ダイアログへ図の方言の型カタログを渡す")]
    public void Run_PassesTypeCatalogOfDiagramDialect()
    {
        var sqlServer = new SqlServerProvider();
        var host = new StubErDiagramHost
        {
            ProvidersToReturn = new DatabaseProviderRegistry([sqlServer]),
            DiagramToReturn = new ErDiagram { TargetDbms = SqlServerProvider.ProviderName },
        };
        var presenter = new EditingPresenter(host, DialogEdit.Cancel, DuringDialog.None);

        new QueryDefinitionCommandService(host, presenter, new StubDialogService()).Run();

        presenter.LastTypeCatalog.Should().BeSameAs(sqlServer.TypeCatalog);

        var unknown = new StubErDiagramHost
        {
            ProvidersToReturn = new DatabaseProviderRegistry([sqlServer]),
            DiagramToReturn = new ErDiagram { TargetDbms = "unknown" },
        };

        new QueryDefinitionCommandService(unknown, presenter, new StubDialogService()).Run();

        presenter.LastTypeCatalog.Should().BeNull();
    }

    /// <summary>表 1 つとクエリ 2 つの図（条件の列名がその場の書き換えの対象になる）</summary>
    private static ErDiagram CreateDiagram()
    {
        var entity = new Entity
        {
            TableName = "Order",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "CustomerId", DataType = "int" },
            ],
        };

        return new ErDiagram
        {
            TargetDbms = SqlServerProvider.ProviderName,
            Entities = [entity],
            Queries =
            [
                new QueryDefinition
                {
                    EntityId = entity.Id,
                    Name = "ByCustomer",
                    Condition = "CustomerId = @customerId",
                    Parameters = [new QueryParameter { Name = "customerId", Type = "int32" }],
                },
                new QueryDefinition { EntityId = entity.Id, Name = "All" },
            ],
        };
    }

    /// <summary>
    /// ダイアログと同じく開いた図のクエリを複製して編集した一覧を返し、開いている間の図の変化を模すダイアログ提示フェイク
    /// </summary>
    private sealed class EditingPresenter(
        StubErDiagramHost host,
        DialogEdit edit,
        DuringDialog during
    ) : IQueryDefinitionDialogPresenter
    {
        /// <summary><see cref="Show"/> が呼ばれた回数</summary>
        public int ShowCallCount { get; private set; }

        /// <summary>直近の <see cref="Show"/> に渡された図</summary>
        public ErDiagram? LastDiagram { get; private set; }

        /// <summary>直近の <see cref="Show"/> に渡された型カタログ</summary>
        public ITypeCatalog? LastTypeCatalog { get; private set; }

        /// <summary>直近の <see cref="Show"/> が返した一覧</summary>
        public List<QueryDefinition>? LastResult { get; private set; }

        public List<QueryDefinition>? Show(ErDiagram diagram, ITypeCatalog? typeCatalog)
        {
            ShowCallCount++;
            LastDiagram = diagram;
            LastTypeCatalog = typeCatalog;

            // ダイアログは開いた時点の定義を写して編集する
            var copy = JsonSerializer.Deserialize<List<QueryDefinition>>(
                JsonSerializer.Serialize(diagram.Queries)
            )!;

            switch (during)
            {
                case DuringDialog.RevisionAdvances:
                    host.DiagramRevisionToReturn++;
                    break;

                case DuringDialog.RewrittenInPlace:
                    host.DiagramToReturn.Queries[0].Condition = "Customer = @customerId";
                    host.DiagramRevisionToReturn++;
                    break;
            }

            LastResult = edit switch
            {
                DialogEdit.Cancel => null,
                DialogEdit.Unchanged => copy,
                DialogEdit.Changed => Edited(copy),
                DialogEdit.Reordered => Enumerable.Reverse(copy).ToList(),
                _ => throw new InvalidOperationException($"知らない編集 {edit}"),
            };

            return LastResult;
        }

        private static List<QueryDefinition> Edited(List<QueryDefinition> queries)
        {
            queries[1].Description = "edited";

            return queries;
        }
    }
}
