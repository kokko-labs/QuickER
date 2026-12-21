using AwesomeAssertions;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.Model;

/// <summary><see cref="ForeignKeyColumnResolver"/> の優先順位・除外・タイブレークの判定を検証するテストクラス</summary>
public class ForeignKeyColumnResolverTests
{
    /// <summary>候補列を簡潔に生成する</summary>
    private static ForeignKeyColumnResolver.CandidateColumn Col(
        string name,
        bool isPk = false,
        bool isFk = false,
        string? dataType = "int",
        bool isUsed = false
    ) => new(name, isPk, isFk, dataType, isUsed);

    /// <summary>既定引数（Customer テーブル、PK Id:int、非自己参照）で解決する</summary>
    private static int? Resolve(
        IReadOnlyList<ForeignKeyColumnResolver.CandidateColumn> columns,
        string sourceTable = "Customer",
        string? pkName = "Id",
        string? pkType = "int",
        bool selfRef = false
    ) =>
        ForeignKeyColumnResolver.ResolveTargetColumnIndex(
            sourceTable,
            pkName,
            pkType,
            columns,
            selfRef
        );

    /// <summary>①: 親テーブル名+Id（パスカルケース）と一致する列が選ばれることを検証する</summary>
    [Fact(DisplayName = "①: 親テーブル名+Id の列が最優先で選ばれる")]
    public void Rank1_TableNameIdConvention_IsPreferred()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("OrderDate", dataType: "datetime2"),
            Col("CustomerId"),
        };

        Resolve(columns).Should().Be(2);
    }

    /// <summary>①: スネークケース（親テーブル名_id）でも一致することを検証する</summary>
    [Fact(DisplayName = "①: スネークケースの customer_id も一致する")]
    public void Rank1_SnakeCaseConvention_Matches()
    {
        var columns = new[] { Col("id", isPk: true), Col("customer_id") };

        Resolve(columns, sourceTable: "customer", pkName: "id").Should().Be(1);
    }

    /// <summary>①: 複数形テーブル名（Customers）でも単数形化した CustomerId に一致することを検証する</summary>
    [Fact(DisplayName = "①: 複数形テーブル名 Customers でも CustomerId に一致する")]
    public void Rank1_PluralTableName_MatchesSingularizedFkName()
    {
        var columns = new[] { Col("Id", isPk: true), Col("CustomerId") };

        Resolve(columns, sourceTable: "Customers").Should().Be(1);
    }

    /// <summary>②: ①が無い場合に参照元キー列と同名の列が選ばれることを検証する</summary>
    [Fact(DisplayName = "②: 参照元キー列と同名の列が選ばれる")]
    public void Rank2_SameNameAsSourceKey_IsSelected()
    {
        var columns = new[] { Col("OrderId", isPk: true), Col("CustomerKey") };

        Resolve(columns, pkName: "CustomerKey").Should().Be(1);
    }

    /// <summary>③: 名前一致が無い場合に IsForeignKey=true の列が選ばれることを検証する</summary>
    [Fact(DisplayName = "③: 外部キーとしてマーク済みの列が選ばれる")]
    public void Rank3_ForeignKeyFlaggedColumn_IsSelected()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("Name", dataType: "nvarchar(50)"),
            Col("OwnerId", isFk: true),
        };

        Resolve(columns).Should().Be(2);
    }

    /// <summary>④: ロール付き FK 名（BillingCustomerId）が後方一致で選ばれることを検証する</summary>
    [Fact(DisplayName = "④: ロール付き FK 名が後方一致で選ばれる")]
    public void Rank4_RolePrefixedFkName_MatchesBySuffix()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("OrderDate", dataType: "datetime2"),
            Col("BillingCustomerId"),
        };

        Resolve(columns).Should().Be(2);
    }

    /// <summary>①が④より優先されることを検証する（完全一致 > 後方一致）</summary>
    [Fact(DisplayName = "完全一致（①）は後方一致（④）より優先される")]
    public void ExactMatch_BeatsSuffixMatch()
    {
        var columns = new[] { Col("BillingCustomerId"), Col("CustomerId") };

        Resolve(columns).Should().Be(1);
    }

    /// <summary>①（親テーブル名から導いた名前）では、子の主キー列も候補になることを検証する（識別関係）</summary>
    [Fact(DisplayName = "①: 親テーブル名から導いた名前なら主キー列も選ばれる")]
    public void Rank1_PrimaryKeyColumn_IsSelected()
    {
        var columns = new[]
        {
            Col("CustomerId", isPk: true),
            Col("Note", dataType: "nvarchar(100)"),
        };

        Resolve(columns).Should().Be(0);
    }

    /// <summary>②〜④では、子の主キー列は名前・印が一致しても候補にならないことを検証する</summary>
    /// <param name="name">主キー列の名前</param>
    /// <param name="isFk">外部キーの印が付いているか</param>
    [Theory(DisplayName = "②〜④では主キー列は選ばれない")]
    [InlineData("Id", false)]
    [InlineData("Code", true)]
    [InlineData("BillingCustomerId", false)]
    public void Ranks2To4_PrimaryKeyColumn_IsNotSelected(string name, bool isFk)
    {
        var columns = new[] { Col(name, isPk: true, isFk: isFk) };

        Resolve(columns).Should().BeNull();
    }

    /// <summary>①の名前に一致する主キー列は、③（外部キー印）の主キーでない列より優先されることを検証する</summary>
    [Fact(DisplayName = "①の主キー列は③の外部キー印の列より優先される")]
    public void Rank1_PrimaryKeyColumn_BeatsForeignKeyMarker()
    {
        var columns = new[]
        {
            Col("ProductId", isFk: true),
            Col("CustomerId", isPk: true),
            Col("LineNo", isPk: true),
        };

        Resolve(columns).Should().Be(1);
    }

    /// <summary>自己参照では、①の名前に一致しても主キー列（自分自身）を選ばないことを検証する</summary>
    [Fact(DisplayName = "自己参照では①の名前でも主キー列は選ばれない")]
    public void SelfReference_PrimaryKeyColumn_IsNotSelected()
    {
        var columns = new[]
        {
            Col("EmployeeId", isPk: true),
            Col("Name", dataType: "nvarchar(50)"),
        };

        Resolve(columns, sourceTable: "Employee", pkName: "EmployeeId", selfRef: true)
            .Should()
            .BeNull();
    }

    /// <summary>他リレーションで使用済みの列が除外され、次点の列が選ばれることを検証する</summary>
    [Fact(DisplayName = "使用済みの列は除外され次点の候補が選ばれる")]
    public void UsedColumns_AreExcluded()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("CustomerId", isUsed: true),
            Col("OwnerCustomerId"),
        };

        Resolve(columns).Should().Be(2);
    }

    /// <summary>どの規則にも該当しない場合は null（未割当）となることを検証する</summary>
    [Fact(DisplayName = "該当列が無ければ未割当（null）となる")]
    public void NoMatch_ReturnsNull()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("Quantity"),
            Col("Note", dataType: "nvarchar(100)"),
        };

        Resolve(columns).Should().BeNull();
    }

    /// <summary>同率の場合に参照元キー列とデータ型が一致する列が優先されることを検証する</summary>
    [Fact(DisplayName = "同率時はデータ型が一致する列が優先される")]
    public void Tie_IsBrokenByDataTypeMatch()
    {
        // 両方とも③（FK マーク済み）で同率だが、型一致する 2 番目が優先される
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("RegionCode", isFk: true, dataType: "nvarchar(10)"),
            Col("OwnerId", isFk: true, dataType: "bigint"),
        };

        Resolve(columns, pkType: "bigint").Should().Be(2);
    }

    /// <summary>同率かつ型も同じ場合は宣言順で先の列が選ばれることを検証する</summary>
    [Fact(DisplayName = "同率かつ同型なら宣言順で先の列が選ばれる")]
    public void Tie_FallsBackToDeclarationOrder()
    {
        var columns = new[]
        {
            Col("Id", isPk: true),
            Col("OwnerId", isFk: true),
            Col("ManagerId", isFk: true),
        };

        Resolve(columns).Should().Be(1);
    }

    /// <summary>
    /// 自己参照の外部キー列の期待名（ParentId・parent_id・Parent+キー列名）の 1 行（表 Employee の主キー列名・列の並びと、選ばれる位置）
    /// </summary>
    /// <param name="Id">行の名前</param>
    /// <param name="KeyName">参照元のキー列名（主キー列。無ければ null）</param>
    /// <param name="Columns">表の列名（先頭はキー列名の主キー列。キー列名が空なら主キーの Id 列）</param>
    /// <param name="Expected">選ばれる列の位置（無ければ null）</param>
    public sealed record SelfReferenceRow(
        string Id,
        string? KeyName,
        string[] Columns,
        int? Expected
    )
    {
        public override string ToString() => Id;
    }

    /// <summary>
    /// 自己参照の期待名の行。期待名どうしが互いを覆わないよう、キー列名は既定の Id でない名前にする
    /// （キー列名 Id だと Parent+キー列名が ParentId になり、ParentId の期待名を外しても気づかない）
    /// </summary>
    public static TheoryData<SelfReferenceRow> SelfReferenceRows =>
        new()
        {
            // ParentId は①の候補（キー列名に依らない）
            new SelfReferenceRow("parent-id", "Code", ["Code", "Name", "ParentId"], 2),
            // スネークケースの parent_id も①の候補
            new SelfReferenceRow("parent-id-snake", "Code", ["Code", "parent_id"], 1),
            // Parent+キー列名（ParentCode）も①の候補で、後方一致（④）の OwnerCode より先に選ばれる
            new SelfReferenceRow(
                "parent-plus-key-name",
                "Code",
                ["Code", "OwnerCode", "ParentCode"],
                2
            ),
            // Parent+キー列名の形（ParentEmployeeId）
            new SelfReferenceRow(
                "parent-plus-key-name-employee-id",
                "EmployeeId",
                ["EmployeeId", "ParentEmployeeId"],
                1
            ),
            // キー列名が無い・空白だけなら Parent+キー列名を期待名にしない（列 Parent は選ばれない）
            new SelfReferenceRow("no-key-name", null, ["Id", "Parent"], null),
            new SelfReferenceRow("blank-key-name", "  ", ["Id", "Parent"], null),
        };

    /// <summary>自己参照では ParentId・parent_id・Parent+キー列名が①の候補として選ばれることを検証する</summary>
    [Theory(DisplayName = "自己参照では ParentId・parent_id・Parent+キー列名が選ばれる")]
    [MemberData(nameof(SelfReferenceRows))]
    public void SelfReference_ParentNames_AreSelected(SelfReferenceRow row)
    {
        var columns = row
            .Columns.Select(
                (name, index) =>
                    index == 0
                        ? Col(name, isPk: true)
                        : Col(name, dataType: name == "Name" ? "nvarchar(50)" : "int")
            )
            .ToArray();

        Resolve(columns, sourceTable: "Employee", pkName: row.KeyName, selfRef: true)
            .Should()
            .Be(row.Expected);
    }

    /// <summary>
    /// 期待 FK 名の一覧にパスカル・スネーク・単数形化の変体が含まれ、語が 1 つも無い名前では空になることを検証する
    /// </summary>
    /// <param name="table">参照元のテーブル名</param>
    /// <param name="expected">含まれる名前（空なら一覧そのものが空）</param>
    [Theory(DisplayName = "期待 FK 名にパスカル・スネーク・単数形化の変体が含まれる")]
    [InlineData(
        "customer_orders",
        new[] { "CustomerOrdersId", "customer_orders_id", "CustomerOrderId", "customer_order_id" }
    )]
    // 記号だけの名前は語が 1 つも無いので、期待名を作らない
    [InlineData("__", new string[0])]
    public void BuildExpectedForeignKeyNames_ContainsAllVariants(string table, string[] expected)
    {
        var names = ForeignKeyColumnResolver.BuildExpectedForeignKeyNames(table);

        if (expected.Length == 0)
        {
            names.Should().BeEmpty();
        }
        else
        {
            names.Should().Contain(expected);
        }
    }

    /// <summary>親の複合主キー（列宣言順 TenantId, RegionCode）と、同名の外部キー列を持つ子を組み立てる</summary>
    private static (Entity Parent, Entity Child) BuildCompositeKeyPair()
    {
        var tenantId = new Column
        {
            Name = "TenantId",
            DataType = "int",
            IsPrimaryKey = true,
        };
        var regionCode = new Column
        {
            Name = "RegionCode",
            DataType = "nvarchar(10)",
            IsPrimaryKey = true,
        };
        var parent = new Entity { TableName = "TenantRegion", Columns = { tenantId, regionCode } };
        var child = new Entity
        {
            TableName = "TenantUser",
            Columns =
            {
                new Column
                {
                    Name = "TenantUserId",
                    DataType = "int",
                    IsPrimaryKey = true,
                },
                new Column { Name = "TenantId", DataType = "int" },
                new Column { Name = "RegionCode", DataType = "nvarchar(10)" },
            },
        };

        // 主キーの実効順を列宣言順の逆（RegionCode, TenantId）へ上書きする
        parent.PrimaryKeyColumnIds = [regionCode.Id, tenantId.Id];

        return (parent, child);
    }

    /// <summary>
    /// ViewModel を写した意味モデル（GUI の呼び方）でも、自動ペア化が親主キーの実効順に従うことを検証する
    /// </summary>
    /// <remarks>
    /// GUI は ViewModel を <c>ToModel()</c> で写して渡すので、写しが主キーの順序を運ぶことまでを確かめる。
    /// </remarks>
    [Fact(DisplayName = "自動ペア化（ViewModel 版）は親主キーの実効順で列ペアを作る")]
    public void ResolveColumnPairs_ViewModel_FollowsPrimaryKeyOrder()
    {
        var (parentModel, childModel) = BuildCompositeKeyPair();
        var parent = new EntityViewModel(parentModel);
        var child = new EntityViewModel(childModel);

        var pairs = ForeignKeyColumnResolver.ResolveColumnPairs(
            parent.ToModel(),
            child.ToModel(),
            Array.Empty<Relationship>()
        );

        pairs
            .Select(pair => parent.Columns.Single(c => c.Id == pair.SourceColumnId).Name)
            .Should()
            .Equal("RegionCode", "TenantId");
    }

    /// <summary>自動ペア化（意味モデル版）が親主キーの実効順に従うことを検証する</summary>
    [Fact(DisplayName = "自動ペア化（意味モデル版）は親主キーの実効順で列ペアを作る")]
    public void ResolveColumnPairs_Model_FollowsPrimaryKeyOrder()
    {
        var (parent, child) = BuildCompositeKeyPair();

        var pairs = ForeignKeyColumnResolver.ResolveColumnPairs(
            parent,
            child,
            Array.Empty<Relationship>()
        );

        pairs
            .Select(pair => parent.Columns.Single(c => c.Id == pair.SourceColumnId).Name)
            .Should()
            .Equal("RegionCode", "TenantId");
    }

    /// <summary>テスト用の列を作る</summary>
    private static Column NewColumn(
        string name,
        bool isPk = false,
        bool isFk = false,
        string dataType = "int"
    ) =>
        new()
        {
            Name = name,
            DataType = dataType,
            IsPrimaryKey = isPk,
            IsForeignKey = isFk,
        };

    /// <summary>親と子の 2 テーブルで自動ペア化し、列ペアを「親列→子列」の名前で返す</summary>
    private static List<string> PairNames(Entity parent, Entity child) =>
        ForeignKeyColumnResolver
            .ResolveColumnPairs(parent, child, Array.Empty<Relationship>())
            .Select(pair =>
                $"{parent.Columns.Single(c => c.Id == pair.SourceColumnId).Name}→{child.Columns.Single(c => c.Id == pair.TargetColumnId).Name}"
            )
            .ToList();

    /// <summary>
    /// 複合主キーの 2 列目が、親テーブル名由来の名前（①）で 1 列目と同じ子列を引かないことを検証する
    /// </summary>
    [Fact(
        DisplayName = "複合主キーの各列は同名の子列へ付く（2 列目が親テーブル名由来の列を引かない）"
    )]
    public void ResolveColumnPairs_CompositeKey_SecondColumnDoesNotReuseTableDerivedColumn()
    {
        var parent = new Entity
        {
            TableName = "Orders",
            Columns = { NewColumn("OrderId", isPk: true), NewColumn("Revision", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "OrderNotes",
            Columns =
            {
                NewColumn("NoteId", isPk: true),
                NewColumn("OrderId"),
                NewColumn("Revision"),
            },
        };

        PairNames(parent, child).Should().Equal("OrderId→OrderId", "Revision→Revision");
    }

    /// <summary>
    /// 複合主キーの 1 列目が、親テーブル名由来の名前（①）で 2 列目の同名の子列を取り違えないことを検証する
    /// </summary>
    [Fact(DisplayName = "複合主キーの 1 列目が後ろの列の同名の子列を取り違えない")]
    public void ResolveColumnPairs_CompositeKey_FirstColumnDoesNotTakeLaterColumnsSameName()
    {
        var parent = new Entity
        {
            TableName = "Projects",
            Columns = { NewColumn("TenantId", isPk: true), NewColumn("ProjectId", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Tasks",
            Columns =
            {
                NewColumn("TaskId", isPk: true),
                NewColumn("TenantId"),
                NewColumn("ProjectId"),
            },
        };

        PairNames(parent, child).Should().Equal("TenantId→TenantId", "ProjectId→ProjectId");
    }

    /// <summary>
    /// 複合主キーでは、前の列が下位の順位（③の外部キー印）で後ろの列の同名の子列を奪わないことを検証する
    /// </summary>
    [Fact(DisplayName = "複合主キーでは同名の子列への割り当てを全列について先に済ませる")]
    public void ResolveColumnPairs_CompositeKey_SameNameIsAssignedBeforeLowerRanks()
    {
        // Code は同名の子列を持たず、③（外部キー印）で解く。印は TenantId と AccountCode の両方にあり、
        // 型も同じなので宣言順なら TenantId が先に来る＝同名の割り当てを先に済ませないと TenantId を奪う
        var parent = new Entity
        {
            TableName = "Accounts",
            Columns = { NewColumn("Code", isPk: true), NewColumn("TenantId", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Ledgers",
            Columns =
            {
                NewColumn("LedgerId", isPk: true),
                NewColumn("TenantId", isFk: true),
                NewColumn("AccountCode", isFk: true),
            },
        };

        PairNames(parent, child).Should().Equal("Code→AccountCode", "TenantId→TenantId");
    }

    /// <summary>このペア化で既に選んだ子列が、後ろの列の候補から外れることを検証する</summary>
    [Fact(DisplayName = "このペア化で既に選んだ子列は後ろの列の候補から外れる")]
    public void ResolveColumnPairs_CompositeKey_ChosenColumnIsExcludedFromLaterColumns()
    {
        // Id は①で OrderId を取る。Revision は同名の子列が無く、①で再び OrderId を引けると
        // 使用済みとして捨てられる＝候補から外れていれば③（外部キー印）で OrderRevision に付く
        var parent = new Entity
        {
            TableName = "Orders",
            Columns = { NewColumn("Id", isPk: true), NewColumn("Revision", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "OrderNotes",
            Columns =
            {
                NewColumn("NoteId", isPk: true),
                NewColumn("OrderId", isFk: true),
                NewColumn("OrderRevision", isFk: true),
            },
        };

        PairNames(parent, child).Should().Equal("Id→OrderId", "Revision→OrderRevision");
    }

    /// <summary>主キーが 1 列のときは、同名の列より親テーブル名由来の名前（①）を先に見ることを検証する</summary>
    [Fact(
        DisplayName = "主キーが 1 列なら同名の列より親テーブル名由来の列を先に見る（従来どおり）"
    )]
    public void ResolveColumnPairs_SingleKey_PrefersTableDerivedNameOverSameName()
    {
        var parent = new Entity
        {
            TableName = "Customer",
            Columns = { NewColumn("CustomerKey", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                NewColumn("OrderId", isPk: true),
                NewColumn("CustomerKey"),
                NewColumn("CustomerId"),
            },
        };

        PairNames(parent, child).Should().Equal("CustomerKey→CustomerId");
    }

    /// <summary>既存のリレーション 1 本（その子列の名前と、親が新しいリレーションと同じか）</summary>
    /// <param name="ChildColumns">既存のリレーションが使う子列の名前（列ペアの並び）</param>
    /// <param name="SameParent">親が新しいリレーションと同じか（偽なら図の別の表）</param>
    public sealed record ExistingUse(string[] ChildColumns, bool SameParent);

    /// <summary>既存のリレーションが使う子列を避ける自動ペア化の行</summary>
    /// <param name="Id">行の名前</param>
    /// <param name="ParentTable">親の表の名前</param>
    /// <param name="ParentKeys">親の主キー列の名前（実効順）</param>
    /// <param name="ChildColumns">子の列の名前（先頭は子の主キー列）</param>
    /// <param name="Existing">同じ子を参照する既存のリレーション</param>
    /// <param name="Expected">選ばれる子列の名前（列ペアの並び）</param>
    public sealed record ExistingUseRow(
        string Id,
        string ParentTable,
        string[] ParentKeys,
        string[] ChildColumns,
        ExistingUse[] Existing,
        string[] Expected
    )
    {
        public override string ToString() => Id;
    }

    /// <summary>
    /// 既存のリレーションが使う子列を避ける行。親が同じ 2 本目（ロール名の後方一致・候補の尽きた空）・別の親・
    /// 複合の外部キーの全構成列を数えることを並べる
    /// </summary>
    public static TheoryData<ExistingUseRow> ExistingUseRows =>
        new()
        {
            // 複合主キーの同名の割り当てでも、別の親の外部キーが使う TenantId は取らない
            new ExistingUseRow(
                "composite-same-name-skips-column-used-by-other-parent",
                "Projects",
                ["TenantId", "ProjectId"],
                ["TaskId", "TenantId", "ProjectId"],
                [new ExistingUse(["TenantId"], SameParent: false)],
                ["ProjectId"]
            ),
            // 同じ親子の 2 本目は、1 本目のロール名の列（EntryUserId）を避けて次の後方一致（UpdateUserId）を引く
            new ExistingUseRow(
                "same-parent-second-takes-next-role-column",
                "User",
                ["UserId"],
                ["OrderId", "EntryUserId", "UpdateUserId"],
                [new ExistingUse(["EntryUserId"], SameParent: true)],
                ["UpdateUserId"]
            ),
            // ロール名の列を使い切った 3 本目は列ペアなし（無関係な列を外部キーにしない）
            new ExistingUseRow(
                "same-parent-without-candidate-is-empty",
                "User",
                ["UserId"],
                ["OrderId", "EntryUserId", "UpdateUserId"],
                [
                    new ExistingUse(["EntryUserId"], SameParent: true),
                    new ExistingUse(["UpdateUserId"], SameParent: true),
                ],
                []
            ),
            // 別の親の外部キーが使う列も避ける（使用済みは子の列で数え、親を問わない）
            new ExistingUseRow(
                "column-used-by-other-parent-is-excluded",
                "User",
                ["UserId"],
                ["OrderId", "EntryUserId", "UpdateUserId"],
                [new ExistingUse(["EntryUserId"], SameParent: false)],
                ["UpdateUserId"]
            ),
            // 既存の複合の外部キーは全構成列を使用済みにする（先頭の列だけでなく ProjectId も）
            new ExistingUseRow(
                "existing-composite-excludes-every-column",
                "Projects",
                ["TenantId", "ProjectId"],
                ["TaskId", "TenantId", "ProjectId"],
                [new ExistingUse(["TenantId", "ProjectId"], SameParent: true)],
                []
            ),
        };

    /// <summary>
    /// 既定の列ペアが、同じ子を参照する既存のリレーションの子列を使わないことを検証する（同じ親子の 2 本目が既存の外部キーと
    /// 同じ列ペアにならない根拠。GUI のリレーション作成モードはこの性質を頼りに重複を判定しない）
    /// </summary>
    [Theory(DisplayName = "既存リレーションが使う子列は既定の列ペアに使わない")]
    [MemberData(nameof(ExistingUseRows))]
    public void ResolveColumnPairs_ColumnsUsedByExistingRelationships_AreExcluded(
        ExistingUseRow row
    )
    {
        var parent = new Entity { TableName = row.ParentTable };

        foreach (var key in row.ParentKeys)
        {
            parent.Columns.Add(NewColumn(key, isPk: true));
        }

        var child = new Entity { TableName = "Child" };

        for (var i = 0; i < row.ChildColumns.Length; i++)
        {
            child.Columns.Add(NewColumn(row.ChildColumns[i], isPk: i == 0));
        }

        Guid ChildColumnId(string name) => child.Columns.Single(c => c.Name == name).Id;

        var existing = row
            .Existing.Select(use => new Relationship
            {
                SourceEntityId = use.SameParent ? parent.Id : Guid.NewGuid(),
                TargetEntityId = child.Id,
                ColumnPairs = use
                    .ChildColumns.Select(name => new RelationshipColumnPair(
                        Guid.NewGuid(),
                        ChildColumnId(name)
                    ))
                    .ToList(),
            })
            .ToList();

        var pairs = ForeignKeyColumnResolver.ResolveColumnPairs(parent, child, existing);

        pairs
            .Select(pair => child.Columns.Single(c => c.Id == pair.TargetColumnId).Name)
            .Should()
            .Equal(row.Expected);

        // どの行でも：既存の子列と重ならず、同じ子列を 2 度使わない
        var used = existing.SelectMany(r => r.ColumnPairs).Select(p => p.TargetColumnId);
        pairs
            .Select(pair => pair.TargetColumnId)
            .Should()
            .NotIntersectWith(used)
            .And.OnlyHaveUniqueItems();
    }

    /// <summary>識別関係（明細の主キー (OrderId, LineNo) の OrderId）が名前一致で自動ペア化されることを検証する</summary>
    [Fact(DisplayName = "識別関係: 明細の主キー (OrderId, LineNo) の OrderId に付く")]
    public void ResolveColumnPairs_IdentifyingRelationship_PairsPrimaryKeyColumn()
    {
        var parent = new Entity
        {
            TableName = "Orders",
            Columns =
            {
                NewColumn("OrderId", isPk: true),
                NewColumn("OrderedAt", dataType: "date"),
            },
        };
        var child = new Entity
        {
            TableName = "OrderLines",
            Columns =
            {
                NewColumn("OrderId", isPk: true),
                NewColumn("LineNo", isPk: true),
                NewColumn("Quantity"),
            },
        };

        PairNames(parent, child).Should().Equal("OrderId→OrderId");
    }

    /// <summary>子の主キーが単独の id のとき、親の id と取り違えないことを検証する</summary>
    /// <param name="parentKey">親の主キー列名</param>
    /// <param name="childKey">子の主キー列名（単独）</param>
    [Theory(DisplayName = "子の主キーが単独の id なら、親の id と対応づけない")]
    [InlineData("id", "id")]
    [InlineData("Id", "Id")]
    public void ResolveColumnPairs_SingleIdPrimaryKey_IsNotPaired(string parentKey, string childKey)
    {
        var parent = new Entity
        {
            TableName = "Customers",
            Columns = { NewColumn(parentKey, isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Orders",
            Columns = { NewColumn(childKey, isPk: true), NewColumn("total") },
        };

        PairNames(parent, child).Should().BeEmpty();
    }

    /// <summary>複合主キーの親からの識別関係で、子の主キー列が同名の割り当てで全列ペアになることを検証する</summary>
    [Fact(
        DisplayName = "識別関係: 複合主キーの親 (TenantId, ProjectId) から子の主キー列へ全列付く"
    )]
    public void ResolveColumnPairs_CompositeIdentifyingRelationship_PairsAllKeyColumns()
    {
        var parent = new Entity
        {
            TableName = "Projects",
            Columns = { NewColumn("TenantId", isPk: true), NewColumn("ProjectId", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Tasks",
            Columns =
            {
                NewColumn("TenantId", isPk: true),
                NewColumn("ProjectId", isPk: true),
                NewColumn("TaskId", isPk: true),
            },
        };

        PairNames(parent, child).Should().Equal("TenantId→TenantId", "ProjectId→ProjectId");
    }

    /// <summary>
    /// 複合主キーの親の同名の割り当てで、子の主キーのうち単独の id は親の id と対応づけず、
    /// 親テーブル名由来の列（①）で解くことを検証する（意味のある名前の主キー列は従来どおり付く）
    /// </summary>
    /// <param name="key">親子とも主キーに持つ代理キーの列名</param>
    [Theory(
        DisplayName = "複合主キーの親でも、子の主キーの単独の id は親の id と対応づけず親テーブル名由来の列へ付ける"
    )]
    [InlineData("Id")]
    [InlineData("id")]
    [InlineData("ID")]
    public void ResolveColumnPairs_CompositeKey_BareIdPrimaryKeyIsNotPairedBySameName(string key)
    {
        var parent = new Entity
        {
            TableName = "Projects",
            Columns = { NewColumn("TenantId", isPk: true), NewColumn(key, isPk: true) },
        };
        var child = new Entity
        {
            TableName = "Tasks",
            Columns =
            {
                NewColumn("TenantId", isPk: true),
                NewColumn(key, isPk: true),
                NewColumn("ProjectId"),
            },
        };

        PairNames(parent, child).Should().Equal("TenantId→TenantId", $"{key}→ProjectId");
    }

    /// <summary>
    /// 子の主キーでない列なら、名前が id でも複合主キーの同名の割り当てで付くことを検証する
    /// （除くのは子自身の代理キー＝主キーの id だけで、それ以外の挙動は変えない。
    /// 同名の割り当てから外すと、後の段で親テーブル名由来の ProjectId に付く）
    /// </summary>
    [Fact(DisplayName = "複合主キーの同名の割り当ては、子の主キーでない id 列には付く")]
    public void ResolveColumnPairs_CompositeKey_NonKeyIdColumnIsPairedBySameName()
    {
        var parent = new Entity
        {
            TableName = "Projects",
            Columns = { NewColumn("TenantId", isPk: true), NewColumn("Id", isPk: true) },
        };
        var child = new Entity
        {
            TableName = "ProjectSnapshots",
            Columns =
            {
                NewColumn("SnapshotNo", isPk: true),
                NewColumn("TenantId"),
                NewColumn("Id"),
                NewColumn("ProjectId"),
            },
        };

        PairNames(parent, child).Should().Equal("TenantId→TenantId", "Id→Id");
    }

    /// <summary>複合主キーの自己参照では、同名の割り当てでも自分自身の主キー列を選ばないことを検証する</summary>
    [Fact(DisplayName = "複合主キーの自己参照は同名の主キー列（自分自身）へ付かない")]
    public void ResolveColumnPairs_CompositeSelfReference_DoesNotPairOwnPrimaryKey()
    {
        var entity = new Entity
        {
            TableName = "Nodes",
            Columns =
            {
                NewColumn("TenantId", isPk: true),
                NewColumn("NodeId", isPk: true),
                NewColumn("Label", dataType: "nvarchar(50)"),
            },
        };

        ForeignKeyColumnResolver
            .ResolveColumnPairs(entity, entity, Array.Empty<Relationship>())
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// 単数形が語尾から 1 つに決まらないテーブル名でも、親テーブル名_id の列が名前一致で選ばれることを検証する
    /// （外部キー印の付いた別の列が先にあっても、順位 3 へ落ちて取り違えない）
    /// </summary>
    [Theory(
        DisplayName = "①: courses / warehouses / statuses / movies なども単数形の列名に一致する"
    )]
    [InlineData("courses", "course_id")]
    [InlineData("purchases", "purchase_id")]
    [InlineData("responses", "response_id")]
    [InlineData("warehouses", "warehouse_id")]
    [InlineData("statuses", "status_id")]
    [InlineData("caches", "cache_id")]
    [InlineData("Courses", "CourseId")]
    [InlineData("movies", "movie_id")]
    [InlineData("Cookies", "CookieId")]
    [InlineData("categories", "category_id")]
    public void Rank1_AmbiguousPluralTableName_MatchesSingularColumn(
        string sourceTable,
        string expectedColumn
    )
    {
        var columns = new[]
        {
            Col("id", isPk: true),
            Col("other_ref", isFk: true),
            Col(expectedColumn),
        };

        Resolve(columns, sourceTable: sourceTable, pkName: "id").Should().Be(2);
    }
}
