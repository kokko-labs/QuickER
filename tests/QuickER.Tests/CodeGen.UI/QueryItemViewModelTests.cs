using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI;
using QuickER.Documents;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.Provider;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// <see cref="QueryItemViewModel" />（クエリ定義 1 件の編集用 ViewModel）の構築・派生表示・戻り形/実装方式の
/// 切替・条件/生 SQL の即時検証・子行の追加削除・モデル化（ToModel）・シグネチャプレビュー・親通知を検証する
/// テストクラス
/// </summary>
/// <remarks>
/// ダイアログ VM を介さず <see cref="QueryItemViewModel" /> を直接構築して観測可能な振る舞い（プロパティ変更・
/// 派生値・検証状態）を洗い出す。図は 2 エンティティ（Order / Product）で列構成を変えて、エンティティ変更時の
/// 陳腐化した列参照の掃除も検証できるようにする。
/// </remarks>
public class QueryItemViewModelTests
{
    /// <summary>SQL Server の図として型を引く口</summary>
    private static QueryDialogTypes SqlServerTypes(IEnumerable<Entity> entities) =>
        new(new ErDiagram { Entities = [.. entities] }, new SqlServerProvider());

    /// <summary>Order（CustomerId 主キー int・Amount decimal）と Product（ProductId 主キー int）の 2 エンティティを作る</summary>
    private static IReadOnlyList<Entity> CreateEntities(
        out Entity order,
        out Guid customerColumnId,
        out Guid amountColumnId,
        out Entity product,
        out Guid productColumnId
    )
    {
        order = new Entity { TableName = "Order" };
        var customer = new Column
        {
            Name = "CustomerId",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var amount = new Column { Name = "Amount", DataType = "decimal(12,2)" };
        order.Columns.Add(customer);
        order.Columns.Add(amount);
        customerColumnId = customer.Id;
        amountColumnId = amount.Id;

        product = new Entity { TableName = "Product" };
        var productId = new Column
        {
            Name = "ProductId",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        product.Columns.Add(productId);
        productColumnId = productId.Id;

        return new List<Entity> { order, product };
    }

    /// <summary>指定エンティティに属する既定のクエリ定義（DSL・一覧・無条件）を作る</summary>
    private static QueryDefinition CreateQuery(Guid entityId, string name = "GetOrders") =>
        new()
        {
            EntityId = entityId,
            Name = name,
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Dsl,
        };

    // ===== 構築 =====

    /// <summary>source / entities が null なら構築時に例外になることを検証する</summary>
    [Fact(DisplayName = "source・entities が null なら構築で例外")]
    public void Constructor_NullArguments_Throw()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);

        var nullSource = () => new QueryItemViewModel(null!, entities);
        var nullEntities = () => new QueryItemViewModel(CreateQuery(order.Id), null!);

        nullSource.Should().Throw<ArgumentNullException>();
        nullEntities.Should().Throw<ArgumentNullException>();
    }

    /// <summary>元定義のスカラー・子コレクション（パラメータ・並び順・射影）が複製として読み込まれることを検証する</summary>
    [Fact(DisplayName = "元定義のスカラー値と子コレクションが読み込まれる")]
    public void Constructor_LoadsSourceValuesAndChildren()
    {
        var entities = CreateEntities(
            out var order,
            out var customerColumnId,
            out var amountColumnId,
            out _,
            out _
        );

        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "GetByCustomer",
            Description = "説明",
            Returns = QueryReturnShape.Projection,
            ResultTypeName = "OrderRow",
            Condition = "CustomerId = @customerId",
            HasPaging = true,
            Implementation = QueryImplementationKind.Dsl,
            Parameters =
            {
                new QueryParameter { Name = "customerId", Type = "int32" },
            },
            OrderBy =
            {
                new QueryOrdering { ColumnId = customerColumnId, Descending = true },
            },
            Fields =
            {
                new ProjectionField { Name = "Amount", SourceColumnId = amountColumnId },
            },
        };

        var vm = new QueryItemViewModel(source, entities);

        vm.Id.Should().Be(source.Id);
        vm.EntityId.Should().Be(order.Id);
        vm.Name.Should().Be("GetByCustomer");
        vm.Description.Should().Be("説明");
        vm.Returns.Should().Be(QueryReturnShape.Projection);
        vm.ResultTypeName.Should().Be("OrderRow");
        vm.Condition.Should().Be("CustomerId = @customerId");
        vm.HasPaging.Should().BeTrue();
        vm.Parameters.Should().ContainSingle();
        vm.OrderBy.Should().ContainSingle();
        vm.Fields.Should().ContainSingle();

        // 列参照フィールドは型トークンが列由来（decimal(12,2)）に導出される
        vm.Fields[0].SourceColumnId.Should().Be(amountColumnId);
        vm.Fields[0].Type.Should().Be("decimal(12,2)");
        vm.Fields[0].IsTypeEditable.Should().BeFalse();
    }

    /// <summary>生 SQL 実装の定義から方言別 SQL（sqlserver / sqlite）が読み込まれることを検証する</summary>
    [Fact(DisplayName = "生 SQL 実装の方言別 SQL が読み込まれる")]
    public void Constructor_LoadsDialectSql()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "RawQuery",
            Implementation = QueryImplementationKind.Sql,
            Sql = new Dictionary<string, string>
            {
                ["sqlserver"] = "SELECT 1",
                ["sqlite"] = "SELECT 2",
            },
        };

        var vm = new QueryItemViewModel(source, entities);

        vm.SqlServerSql.Should().Be("SELECT 1");
        vm.SqliteSql.Should().Be("SELECT 2");
    }

    /// <summary>構築時に対象エンティティの列から選択肢が作られ、「なし」付き選択肢は先頭に None が入ることを検証する</summary>
    [Fact(DisplayName = "利用可能列の選択肢が構築される（None 付きは先頭が None）")]
    public void Constructor_BuildsAvailableColumns()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.AvailableColumns.Select(c => c.Name).Should().Equal("CustomerId", "Amount");
        vm.AvailableColumnsWithNone[0].Id.Should().BeNull("先頭は「なし＝自由フィールド」");
        vm.AvailableColumnsWithNone.Skip(1)
            .Select(c => c.Name)
            .Should()
            .Equal("CustomerId", "Amount");
    }

    // ===== 派生表示 =====

    /// <summary>生成メソッド名が Async サフィックス付与ルールに従うことを検証する</summary>
    [Theory(DisplayName = "生成メソッド名は Async サフィックスを付与する")]
    [InlineData("GetOrders", "GetOrdersAsync")]
    [InlineData("GetOrdersAsync", "GetOrdersAsync")] // 既に Async なら重ねない
    [InlineData("find_by_status", "FindByStatusAsync")] // 区切り文字のある名前は生成と同じ形に整える
    [InlineData("1st", "_1StAsync")] // 数字で始まる名前も生成と同じ形に整える
    [InlineData("", "")] // 空名は空（生成の仮の名前を見せない）
    [InlineData(" ", "")]
    public void GeneratedMethodName_AppliesAsyncSuffix(string name, string expected)
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities) { Name = name };

        vm.GeneratedMethodName.Should().Be(expected);
    }

    /// <summary>EntityName が選択中エンティティの表示名を返すことを検証する</summary>
    [Fact(DisplayName = "EntityName は選択中エンティティ名を返す")]
    public void EntityName_ReflectsSelectedEntity()
    {
        var entities = CreateEntities(out var order, out _, out _, out var product, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.EntityName.Should().Be("Order");

        vm.EntityId = product.Id;
        vm.EntityName.Should().Be("Product");
    }

    /// <summary>戻り形に応じてスカラー型欄・射影設定の表示フラグが切り替わることを検証する</summary>
    [Fact(DisplayName = "戻り形でスカラー型欄・射影設定の表示が切り替わる")]
    public void Returns_TogglesShowFlags()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Returns = QueryReturnShape.Scalar;
        vm.ShowScalarType.Should().BeTrue();
        vm.ShowProjection.Should().BeFalse();

        vm.Returns = QueryReturnShape.Projection;
        vm.ShowScalarType.Should().BeFalse();
        vm.ShowProjection.Should().BeTrue();
    }

    /// <summary>実装方式に応じて DSL 面・SQL 面の表示フラグが切り替わることを検証する</summary>
    [Fact(DisplayName = "実装方式で DSL 面・SQL 面の表示が切り替わる")]
    public void Implementation_TogglesShowFlags()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Implementation = QueryImplementationKind.Dsl;
        vm.IsDslImplementation.Should().BeTrue();
        vm.ShowSqlEditors.Should().BeFalse();

        vm.Implementation = QueryImplementationKind.Sql;
        vm.IsDslImplementation.Should().BeFalse();
        vm.ShowSqlEditors.Should().BeTrue();

        vm.Implementation = QueryImplementationKind.Manual;
        vm.IsDslImplementation.Should().BeFalse();
        vm.ShowSqlEditors.Should().BeFalse();
    }

    /// <summary>スカラー×DSL の不正組合せ判定（静的述語）と CanSelectScalar を検証する</summary>
    [Theory(DisplayName = "スカラー×DSL の不正判定と CanSelectScalar")]
    [InlineData(QueryReturnShape.Scalar, QueryImplementationKind.Dsl, true)]
    [InlineData(QueryReturnShape.Scalar, QueryImplementationKind.Sql, false)]
    [InlineData(QueryReturnShape.Scalar, QueryImplementationKind.Manual, false)]
    [InlineData(QueryReturnShape.List, QueryImplementationKind.Dsl, false)]
    public void IsScalarDslConflict_And_CanSelectScalar(
        QueryReturnShape returns,
        QueryImplementationKind implementation,
        bool expectedConflict
    )
    {
        QueryItemViewModel
            .IsScalarDslConflict(returns, implementation)
            .Should()
            .Be(expectedConflict);

        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);
        // CanSelectScalar は「スカラー×現在の実装方式」の不正述語の否定＝DSL のときだけ選べない
        // （現在の戻り形には依存しないため returns ではなく implementation だけで決まる）
        vm.Implementation = implementation;
        vm.CanSelectScalar.Should().Be(implementation != QueryImplementationKind.Dsl);
    }

    /// <summary>戻り形ラジオ（bool プロキシ）が true 代入でその戻り形を選び、他が排他的に false になることを検証する</summary>
    [Fact(DisplayName = "戻り形ラジオが排他的に切り替わる")]
    public void ReturnRadios_SwitchExclusively()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.ReturnsSingle = true;
        vm.Returns.Should().Be(QueryReturnShape.Single);
        vm.ReturnsList.Should().BeFalse();
        vm.ReturnsSingle.Should().BeTrue();

        vm.ReturnsCount = true;
        vm.Returns.Should().Be(QueryReturnShape.Count);
        vm.ReturnsSingle.Should().BeFalse();

        // false 代入は無視される（ラジオの流儀＝true のときだけ選択）
        vm.ReturnsCount = false;
        vm.Returns.Should().Be(QueryReturnShape.Count);
    }

    /// <summary>実装方式ラジオ（bool プロキシ）が true 代入でその方式を選ぶことを検証する</summary>
    [Fact(DisplayName = "実装方式ラジオが排他的に切り替わる")]
    public void ImplementationRadios_SwitchExclusively()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.ImplementationSql = true;
        vm.Implementation.Should().Be(QueryImplementationKind.Sql);
        vm.ImplementationDsl.Should().BeFalse();

        vm.ImplementationManual = true;
        vm.Implementation.Should().Be(QueryImplementationKind.Manual);
        vm.ImplementationSql.Should().BeFalse();
    }

    // ===== 実装方式切替時のリセット =====

    /// <summary>スカラー選択中に DSL へ切り替えると戻り形が一覧へリセットされることを検証する（不正組合せの防止）</summary>
    [Fact(DisplayName = "スカラー選択中の DSL 切替は戻り形を一覧へ戻す")]
    public void SwitchingToDsl_WhileScalar_ResetsReturnsToList()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Implementation = QueryImplementationKind.Sql;
        vm.Returns = QueryReturnShape.Scalar;

        vm.Implementation = QueryImplementationKind.Dsl;
        vm.Returns.Should().Be(QueryReturnShape.List);
    }

    // ===== エンティティ変更に伴う列参照の掃除 =====

    /// <summary>
    /// エンティティ変更時に、利用可能列が入れ替わり、旧エンティティの列を参照していた並び順は行ごと除去され、
    /// 射影フィールドの列参照は「なし」へ解除され、パラメータは図に無い列の参照だけが解除されることを検証する
    /// </summary>
    /// <remarks>
    /// パラメータは図のどの表の列からも型を借りられるので、切り替え前の表の列の参照は残す。図に無い列の参照を
    /// 残すと、ドロップダウンが空欄のまま確定の検査で止まる。図にある列の参照まで解除すると、表を切り替えただけで
    /// 借りた型が消える。
    /// </remarks>
    [Fact(
        DisplayName = "エンティティ変更で陳腐化した列参照が掃除され、パラメータの図にある借り先は残る"
    )]
    public void ChangingEntity_ClearsStaleColumnReferences()
    {
        var entities = CreateEntities(
            out var order,
            out var customerColumnId,
            out var amountColumnId,
            out var product,
            out _
        );

        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "GetByCustomer",
            Returns = QueryReturnShape.Projection,
            OrderBy = { new QueryOrdering { ColumnId = customerColumnId } },
            Fields =
            {
                new ProjectionField { Name = "Amount", SourceColumnId = amountColumnId },
            },
            Parameters =
            {
                new QueryParameter { Name = "typedId", SourceColumnId = customerColumnId },
                new QueryParameter
                {
                    Name = "goneId",
                    Type = "int64",
                    SourceColumnId = Guid.NewGuid(),
                },
            },
        };
        var vm = new QueryItemViewModel(source, entities);

        vm.EntityId = product.Id;

        vm.AvailableColumns.Select(c => c.Name).Should().Equal("ProductId");
        vm.OrderBy.Should().BeEmpty("旧列参照の並び順行は行ごと除去される");
        vm.Fields[0].SourceColumnId.Should().BeNull("射影フィールドの列参照は解除される");
        vm.Fields[0].Name.Should().Be("Amount", "名前は保持される");
        vm.Parameters[0]
            .SourceColumnId.Should()
            .Be(customerColumnId, "図にある列の参照は、切り替え前の表の列でも残る");
        vm.Parameters[1].SourceColumnId.Should().BeNull("図に無い列の参照は解除される");
        vm.Parameters[1].Type.Should().Be("int64", "解除した型は読み込んだ型トークンへ戻る");
    }

    /// <summary>
    /// エンティティを切り替えて列参照を解除した射影フィールドの型は、外した列の型を中立トークンへ
    /// 変換した値になり、保存される型トークンに DB の型表記（nvarchar(50) など）が残らないことを検証する
    /// </summary>
    [Fact(DisplayName = "エンティティ変更で解除した列参照の型は、列の型の中立トークンで保存される")]
    public void ChangingEntity_ClearedColumnReference_SavesCanonicalToken()
    {
        var entities = CreateEntities(
            out var order,
            out _,
            out var amountColumnId,
            out var product,
            out _
        );
        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "GetByCustomer",
            Returns = QueryReturnShape.Projection,
            Fields =
            {
                new ProjectionField { Name = "Amount", SourceColumnId = amountColumnId },
            },
        };
        var vm = new QueryItemViewModel(source, entities, types: SqlServerTypes(entities));

        vm.EntityId = product.Id;

        var model = vm.ToModel();
        model.Fields.Single().Type.Should().Be("decimal(12,2)");
    }

    // ===== パラメータの型の参照元列（図のどの表の列からも借りる） =====

    /// <summary>パラメータの参照元列の行</summary>
    /// <param name="QueryTable">クエリの表</param>
    /// <param name="SourceTable">パラメータ typedId が型を借りる列の表（null は借りない）</param>
    /// <param name="SourceColumn">借りる列</param>
    /// <param name="SwitchTo">開いた後に切り替えるクエリの表（null は切り替えない）</param>
    /// <param name="Choices">選択肢の表示名の並び（先頭の「なし」を除く）</param>
    /// <param name="Argument">シグネチャのプレビューの引数（null は表明しない）</param>
    /// <param name="ExtraTables">図の Order・Product の後ろに足す表（「表.列」。図の並びで、列は 1 つ）</param>
    private sealed record ParameterSourceRow(
        string QueryTable,
        string? SourceTable,
        string? SourceColumn,
        string? SwitchTo,
        string[] Choices,
        string? Argument,
        string[]? ExtraTables = null
    );

    /// <summary>
    /// 表の名前の順を見る足す表（図の並び）。大文字小文字を無視した順と序数の順が食い違う組（<c>alpha</c> と <c>Beta</c>・
    /// <c>zeta</c> と <c>Product</c>）、大文字小文字だけ違う組（<c>Alpha</c> と <c>alpha</c>）、名前がまったく同じ組（2 つの <c>Beta</c>）を持つ
    /// </summary>
    private static readonly string[] TableOrderTables =
    [
        "zeta.Z",
        "Beta.B2",
        "alpha.A1",
        "Alpha.A2",
        "Beta.B1",
    ];

    /// <summary>パラメータの参照元列の行の表（Id → 行）</summary>
    private static readonly Dictionary<string, ParameterSourceRow> ParameterSourceRows = new()
    {
        ["own-table-columns-first"] = new(
            "Order",
            null,
            null,
            null,
            ["CustomerId", "Amount", "Product.ProductId"],
            null
        ),
        ["borrowed-other-table-column-types-argument"] = new(
            "Order",
            "Product",
            "ProductId",
            null,
            ["CustomerId", "Amount", "Product.ProductId"],
            "int typedId"
        ),
        ["switch-reorders-and-keeps-borrowed-column"] = new(
            "Order",
            "Product",
            "ProductId",
            "Product",
            ["ProductId", "Order.CustomerId", "Order.Amount"],
            "int typedId"
        ),
        ["switch-keeps-own-column-as-borrowed"] = new(
            "Order",
            "Order",
            "Amount",
            "Product",
            ["ProductId", "Order.CustomerId", "Order.Amount"],
            "decimal typedId"
        ),

        // ほかの表は表の名前の順（大文字小文字を区別しない序数 → 序数 → 図の並び）。自分の表の列は先頭のまま
        ["other-tables-in-table-name-order"] = new(
            "Order",
            null,
            null,
            null,
            [
                "CustomerId",
                "Amount",
                "Alpha.A2",
                "alpha.A1",
                "Beta.B2",
                "Beta.B1",
                "Product.ProductId",
                "zeta.Z",
            ],
            null,
            TableOrderTables
        ),
        ["switch-keeps-table-name-order"] = new(
            "Order",
            "alpha",
            "A1",
            "Product",
            [
                "ProductId",
                "Alpha.A2",
                "alpha.A1",
                "Beta.B2",
                "Beta.B1",
                "Order.CustomerId",
                "Order.Amount",
                "zeta.Z",
            ],
            "int typedId",
            TableOrderTables
        ),
    };

    /// <summary>パラメータの参照元列の行の Id</summary>
    public static TheoryData<string> ParameterSourceRowIds => [.. ParameterSourceRows.Keys];

    /// <summary>
    /// パラメータの参照元列の選択肢が「なし」→ クエリの表の列（列名だけ）→ ほかの表の列（「表.列」。表は表の名前の順）で並び、
    /// ほかの表の列を選べ、クエリの表を切り替えても借りた列の参照と選択肢のインスタンスが残り、
    /// シグネチャのプレビューが借りた列の型で引数を書くことを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 選択肢をクエリの表の列だけに戻すとほかの表の列が選べず、表の切り替えで選択肢を作り直すと、選択中の項目が
    /// ItemsSource から外れて ComboBox が参照を消す（実ウィンドウは <c>QueryDefinitionDialogEntityChangeViewTests</c>）。
    /// 型の欄（パラメータの <c>Type</c>）を作るときの引き当てをクエリの表の列だけに戻すと、借りた列の型が表示されない。
    /// プレビューの型をクエリの表の列だけから引くと、借りた列の引数が読み込んだ型トークン（string）のまま出る
    /// （読み込む型を借りる列の型と違う string にして、借りた型が表示に出ることを見分ける）。
    /// </para>
    /// <para>
    /// ほかの表の並べ方（<c>QueryDialogTableOrder</c>）を外すと図の並びになり、序数だけにすると <c>Beta</c> が <c>alpha</c> の前に、
    /// 大文字小文字を区別しない序数だけにすると <c>alpha</c> が <c>Alpha</c> の前（図の並び）に来て、行 <c>other-tables-in-table-name-order</c> が赤になる。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "パラメータの参照元列は図のどの表の列からも選べ、表を切り替えても残る")]
    [MemberData(nameof(ParameterSourceRowIds))]
    public void ParameterSource_ListsEveryTableAndSurvivesTableSwitch(string id)
    {
        var row = ParameterSourceRows[id];
        var entities = CreateEntities(out _, out _, out _, out _, out _).ToList();

        foreach (var extra in row.ExtraTables ?? [])
        {
            var parts = extra.Split('.');
            var table = new Entity { TableName = parts[0] };
            table.Columns.Add(new Column { Name = parts[1], DataType = "int" });
            entities.Add(table);
        }

        Entity Table(string name) => entities.Single(entity => entity.TableName == name);
        var borrowedColumn = row.SourceTable is { } sourceTable
            ? Table(sourceTable).Columns.Single(column => column.Name == row.SourceColumn)
            : null;
        var borrowed = borrowedColumn?.Id;
        var source = CreateQuery(Table(row.QueryTable).Id);
        source.Parameters.Add(
            new QueryParameter
            {
                Name = "typedId",
                Type = "string",
                SourceColumnId = borrowed,
            }
        );
        var vm = new QueryItemViewModel(source, entities, types: SqlServerTypes(entities));
        var instances = vm.ParameterColumnChoices.ToList();

        if (row.SwitchTo is { } switchTo)
        {
            vm.EntityId = Table(switchTo).Id;
        }

        vm.ParameterColumnChoices.Select(choice => choice.Name)
            .Should()
            .Equal([
                QuickER.CodeGen.UI.Resources.Strings.QueryDialog_FieldSourceNone,
                .. row.Choices,
            ]);
        vm.ParameterColumnChoices.Should()
            .BeEquivalentTo(instances, options => options.WithoutStrictOrdering())
            .And.OnlyContain(choice => instances.Any(item => ReferenceEquals(item, choice)));
        vm.Parameters.Single().SourceColumnId.Should().Be(borrowed);
        vm.Parameters.Single()
            .Type.Should()
            .Be(borrowedColumn?.DataType ?? "string", "型の欄は借りた列の型を表示する");
        vm.ToModel().Parameters.Single().SourceColumnId.Should().Be(borrowed);

        if (row.Argument is { } argument)
        {
            vm.SignaturePreview.Should().Contain(argument);
        }
    }

    /// <summary>
    /// 自由 SQL の読み込み時に、この画面が編集しない方言（sqlserver / sqlite 以外）の SQL を保存時に戻すことを検証する
    /// （MCP の set_query は 5 方言を受け付けるため、別のクエリだけを触って OK しても消えてはいけない）
    /// </summary>
    [Fact(DisplayName = "画面が編集しない方言の自由 SQL は ToModel で保持される")]
    public void ToModel_KeepsSqlOfDialectsNotEditedHere()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "FindRaw",
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Sql,
            Sql =
            {
                ["sqlserver"] = "SELECT 1",
                ["postgresql"] = "SELECT 2",
                ["oracle"] = "SELECT 3 FROM dual",
            },
        };
        var vm = new QueryItemViewModel(source, entities) { SqlServerSql = "SELECT 10" };

        vm.ToModel()
            .Sql.Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["sqlserver"] = "SELECT 10",
                    ["postgresql"] = "SELECT 2",
                    ["oracle"] = "SELECT 3 FROM dual",
                }
            );

        // 生 SQL 以外の実装方式では、ほかの方言の SQL も今の 2 方言と同じく保存しない
        vm.ImplementationDsl = true;
        vm.ToModel().Sql.Should().BeEmpty();
    }

    // ===== 条件の即時検証（DSL） =====

    /// <summary>DSL 実装で不正な列を参照する条件は診断が出て無効・修正で有効になることを検証する</summary>
    [Fact(DisplayName = "DSL 条件は不正列で無効・修正で有効になる")]
    public void Condition_ValidatesImmediately()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Parameters.Add(new QueryParameter { Name = "customerId", Type = "int32" });
        var vm = new QueryItemViewModel(source, entities);

        vm.Condition = "NoSuchColumn = @customerId";
        vm.IsConditionValid.Should().BeFalse();
        vm.ConditionDiagnostics.Should().NotBeEmpty();

        vm.Condition = "CustomerId = @customerId";
        vm.IsConditionValid.Should().BeTrue();
        vm.ConditionDiagnostics.Should().BeEmpty();
    }

    /// <summary>DSL 以外・空条件のときは条件検証をスキップ（有効扱い）することを検証する</summary>
    [Fact(DisplayName = "DSL 以外・空条件は検証をスキップして有効")]
    public void Condition_SkippedWhenNotDslOrEmpty()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        // 生 SQL 実装では条件欄の検証はスキップ（不正列を書いても有効扱い）
        vm.Implementation = QueryImplementationKind.Sql;
        vm.Condition = "NoSuchColumn = 1";
        vm.IsConditionValid.Should().BeTrue();
        vm.ConditionDiagnostics.Should().BeEmpty();
    }

    // ===== 生 SQL の静的検証 =====

    /// <summary>生 SQL の未宣言パラメータが方言ラベル付きで診断され、IsRawSqlValid=false になることを検証する</summary>
    [Fact(DisplayName = "生 SQL の未宣言パラメータは無効になる")]
    public void RawSql_UndeclaredParameter_IsInvalid()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Implementation = QueryImplementationKind.Sql;
        vm.SqlServerSql = "SELECT * FROM [Order] WHERE [X] = @ghost";

        vm.IsRawSqlValid.Should().BeFalse();
        vm.SqlDiagnostics.Should().Contain(m => m.Contains("ghost"));

        // 宣言済みパラメータを使う SQL に直すと解消する
        vm.Parameters.Add(new QueryParameterViewModel(_ => null) { Name = "customerId" });
        vm.SqlServerSql = "SELECT * FROM [Order] WHERE [CustomerId] = @customerId";
        vm.IsRawSqlValid.Should().BeTrue();
        vm.SqlDiagnostics.Should().BeEmpty();
    }

    /// <summary>生 SQL の未使用パラメータ・複文は診断のみで OK をブロックしない（IsRawSqlValid=true）ことを検証する</summary>
    [Fact(DisplayName = "生 SQL の未使用・複文は診断のみで有効のまま")]
    public void RawSql_UnusedAndMultiStatement_StayValid()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Parameters.Add(new QueryParameter { Name = "customerId", Type = "int32" });
        var vm = new QueryItemViewModel(source, entities);

        vm.Implementation = QueryImplementationKind.Sql;
        vm.SqlServerSql = "SELECT 1; SELECT 2"; // customerId 未使用 ＋ 複文

        vm.SqlDiagnostics.Should().HaveCount(2);
        vm.IsRawSqlValid.Should().BeTrue();
    }

    /// <summary>ページング有効時は take / skip が宣言済み扱いになり、SQL からの参照で未宣言にならないことを検証する</summary>
    [Fact(DisplayName = "ページング有効で take・skip は宣言済み扱いになる")]
    public void RawSql_Paging_DeclaresTakeAndSkip()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Implementation = QueryImplementationKind.Sql;
        vm.HasPaging = true;
        vm.SqlServerSql =
            "SELECT * FROM [Order] ORDER BY [CustomerId] OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY";

        vm.IsRawSqlValid.Should().BeTrue("take / skip はページング時に宣言済み扱い");
        vm.SqlDiagnostics.Should().NotContain(m => m.Contains("take") || m.Contains("skip"));
    }

    /// <summary>生 SQL 以外へ戻すと SQL 診断がクリアされ有効扱いになることを検証する</summary>
    [Fact(DisplayName = "生 SQL 以外へ戻すと SQL 診断はクリアされる")]
    public void RawSql_SwitchingAway_ClearsDiagnostics()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.Implementation = QueryImplementationKind.Sql;
        vm.SqlServerSql = "SELECT * FROM [Order] WHERE [X] = @ghost";
        vm.IsRawSqlValid.Should().BeFalse();

        vm.Implementation = QueryImplementationKind.Manual;
        vm.IsRawSqlValid.Should().BeTrue();
        vm.SqlDiagnostics.Should().BeEmpty();
    }

    // ===== 子行の追加・削除コマンド =====

    /// <summary>
    /// パラメータ行の追加・削除がコレクションへ反映され、どちらの後も条件の検証・プレビュー・親への通知がやり直されることを検証する
    /// </summary>
    [Fact(DisplayName = "パラメータ行を追加・削除できる")]
    public void AddRemoveParameter()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Condition = "CustomerId = @param";
        var notifications = 0;
        var vm = new QueryItemViewModel(source, entities, () => notifications++);
        vm.IsConditionValid.Should().BeFalse("条件の @param がまだ無い");
        var signatures = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QueryItemViewModel.SignaturePreview))
            {
                signatures.Add(vm.SignaturePreview);
            }
        };

        notifications = 0;
        vm.AddParameterCommand.Execute(null);
        vm.Parameters.Should().ContainSingle();
        var added = vm.Parameters[0];
        added.Name.Should().Be("param");
        vm.IsConditionValid.Should().BeTrue("足したパラメータで条件を検証し直す");
        notifications.Should().BePositive("追加で親へ通知する");
        signatures.Should().NotBeEmpty().And.Subject.Last().Should().Contain(" param,");

        notifications = 0;
        vm.RemoveParameterCommand.Execute(added);
        vm.Parameters.Should().BeEmpty();
        vm.IsConditionValid.Should().BeFalse("削除で条件を検証し直す");
        notifications.Should().BePositive("削除で親へ通知する");
        signatures.Last().Should().NotContain(" param,");
    }

    /// <summary>並び順行の追加は先頭列を既定にし、削除で除去されることを検証する</summary>
    [Fact(DisplayName = "並び順行を追加・削除できる（既定は先頭列）")]
    public void AddRemoveOrdering()
    {
        var entities = CreateEntities(out var order, out var customerColumnId, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.AddOrderingCommand.Execute(null);
        vm.OrderBy.Should().ContainSingle();
        vm.OrderBy[0].ColumnId.Should().Be(customerColumnId, "既定は利用可能列の先頭");

        vm.RemoveOrderingCommand.Execute(vm.OrderBy[0]);
        vm.OrderBy.Should().BeEmpty();
    }

    /// <summary>射影フィールド行の追加・削除がコレクションへ反映されることを検証する</summary>
    [Fact(DisplayName = "射影フィールド行を追加・削除できる")]
    public void AddRemoveField()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.AddFieldCommand.Execute(null);
        vm.Fields.Should().ContainSingle();
        vm.Fields[0].Name.Should().Be("Field");

        vm.RemoveFieldCommand.Execute(vm.Fields[0]);
        vm.Fields.Should().BeEmpty();
    }

    // ===== モデル化（ToModel） =====

    /// <summary>ToModel が Id を保持し、名前・スカラー型をトリムして返すことを検証する</summary>
    [Fact(DisplayName = "ToModel は Id を保持し名前・スカラー型をトリムする")]
    public void ToModel_PreservesIdAndTrims()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities)
        {
            Name = "  GetOrders  ",
            Implementation = QueryImplementationKind.Sql,
            Returns = QueryReturnShape.Scalar,
            ScalarType = "  decimal(12,2)  ",
        };

        var model = vm.ToModel();

        model.Id.Should().Be(vm.Id);
        model.Name.Should().Be("GetOrders");
        model.ScalarType.Should().Be("decimal(12,2)");
    }

    /// <summary>Condition は DSL 実装かつ非空のときだけ保存され、それ以外は null になることを検証する</summary>
    [Fact(DisplayName = "Condition は DSL かつ非空のときだけ保存される")]
    public void ToModel_ConditionOnlyWhenDslAndNonEmpty()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Parameters.Add(new QueryParameter { Name = "customerId", Type = "int32" });
        var vm = new QueryItemViewModel(source, entities)
        {
            Condition = "CustomerId = @customerId",
        };

        vm.ToModel().Condition.Should().Be("CustomerId = @customerId");

        // 生 SQL へ切り替えると（条件テキストは残るが）保存されない
        vm.Implementation = QueryImplementationKind.Sql;
        vm.ToModel().Condition.Should().BeNull();
    }

    /// <summary>Sql 辞書は生 SQL 実装かつ非空のときだけキーが載ることを検証する</summary>
    [Fact(DisplayName = "Sql 辞書は生 SQL かつ非空のときだけ載る")]
    public void ToModel_SqlDictionaryOnlyWhenSqlAndNonEmpty()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities)
        {
            SqlServerSql = "SELECT 1",
            SqliteSql = "   ", // 空白のみは載らない
        };

        // DSL 実装のときは SQL 本文があっても辞書は空
        vm.ToModel().Sql.Should().BeEmpty();

        vm.Implementation = QueryImplementationKind.Sql;
        var model = vm.ToModel();
        model.Sql.Should().ContainKey("sqlserver");
        model.Sql["sqlserver"].Should().Be("SELECT 1");
        model.Sql.Should().NotContainKey("sqlite", "空白のみの方言 SQL は保存しない");
    }

    /// <summary>列参照のパラメータ・射影フィールドは ToModel で Type を保存せず（null）、トークン型付けは保持することを検証する</summary>
    [Fact(DisplayName = "列参照のパラメータ・射影は Type を保存しない")]
    public void ToModel_ColumnReferencedType_NotPersisted()
    {
        var entities = CreateEntities(
            out var order,
            out var customerColumnId,
            out var amountColumnId,
            out _,
            out _
        );
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities)
        {
            Returns = QueryReturnShape.Projection,
        };

        // 列参照パラメータ ＋ トークン型付けパラメータ
        vm.AddParameterCommand.Execute(null);
        vm.Parameters[0].SourceColumnId = customerColumnId; // 列由来
        vm.AddParameterCommand.Execute(null);
        vm.Parameters[1].Type = "int32"; // トークン型付け

        // 列参照フィールド ＋ 自由フィールド
        vm.AddFieldCommand.Execute(null);
        vm.Fields[0].SourceColumnId = amountColumnId;
        vm.AddFieldCommand.Execute(null);
        vm.Fields[1].Type = "decimal(12,2)";

        var model = vm.ToModel();

        model.Parameters[0].Type.Should().BeNull("列参照は列由来のため型を保存しない");
        model.Parameters[0].SourceColumnId.Should().Be(customerColumnId);
        model.Parameters[1].Type.Should().Be("int32");
        model.Fields[0].Type.Should().BeNull();
        model.Fields[1].Type.Should().Be("decimal(12,2)");
    }

    /// <summary>並び順・ページングが ToModel に反映されることを検証する</summary>
    [Fact(DisplayName = "並び順・ページングが ToModel に反映される")]
    public void ToModel_OrderByAndPaging()
    {
        var entities = CreateEntities(out var order, out var customerColumnId, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities) { HasPaging = true };

        vm.AddOrderingCommand.Execute(null);
        vm.OrderBy[0].Descending = true;

        var model = vm.ToModel();

        model.HasPaging.Should().BeTrue();
        model.OrderBy.Should().ContainSingle();
        model.OrderBy[0].ColumnId.Should().Be(customerColumnId);
        model.OrderBy[0].Descending.Should().BeTrue();
    }

    // ===== シグネチャプレビュー =====

    /// <summary>プレビューと生成した宣言を比べる図（表 1 つの列は方言が書ける種類を 1 つずつ・クエリは欄の形と型を 1 つずつ）</summary>
    /// <param name="dialect">図の方言</param>
    private static ErDiagram CreatePreviewDiagram(string dialect)
    {
        var provider = DialectTypeAxis.Get(dialect).Provider;
        var natives = DialectTypeRows.DeclaredNatives(dialect);
        var order = new Entity { TableName = "order" };
        order.Columns.Add(
            new Column
            {
                Name = "id",
                DataType = natives.Single(item => item.Kind == CanonicalTypeKind.Int64).Native,
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        order.Columns.AddRange(
            natives.Select(item => new Column { Name = $"c_{item.Kind}", DataType = item.Native })
        );

        // 型トークンに無い DB の型（列のまま型マッパーで解決しないと、借りた型を見せられない）
        if (dialect == QuickER.Dialects.DialectNames.PostgreSql)
        {
            order.Columns.Add(new Column { Name = "c_array", DataType = "integer[]" });
            order.Columns.Add(new Column { Name = "c_inet", DataType = "inet" });
        }

        var diagram = new ErDiagram { TargetDbms = dialect, Entities = { order } };

        void Add(
            string name,
            QueryReturnShape returns,
            Action<QueryDefinition>? arrange = null,
            params QueryParameter[] parameters
        )
        {
            var query = new QueryDefinition
            {
                EntityId = order.Id,
                Name = name,
                Returns = returns,
                Implementation = QueryImplementationKind.Manual,
                Parameters = [.. parameters],
            };
            arrange?.Invoke(query);
            diagram.Queries.Add(query);
        }

        // 戻り形とページング
        Add("ShapeList", QueryReturnShape.List);
        Add("ShapeListPagedAsync", QueryReturnShape.List, query => query.HasPaging = true);
        Add("ShapeSingle", QueryReturnShape.Single);
        Add("ShapeCount", QueryReturnShape.Count);

        // 区切り文字のある名前（生成が整える）
        Add("find_by_status", QueryReturnShape.List);
        Add(
            "ShapeProjection",
            QueryReturnShape.Projection,
            query =>
            {
                query.ResultTypeName = "OrderRow";
                query.HasPaging = true;
                query.Fields.Add(new ProjectionField { Name = "Total", Type = "int32" });
            }
        );

        // 型トークン × 3 つの欄の書き方（素・リスト・null を許す）とスカラーの戻り値
        var candidates = QueryTypeTokenResolver.GetCandidates(provider);

        for (var i = 0; i < candidates.Count; i++)
        {
            var token = candidates[i];
            Add(
                $"Token{i}",
                QueryReturnShape.Scalar,
                query => query.ScalarType = token,
                new QueryParameter { Name = "plain", Type = token },
                new QueryParameter
                {
                    Name = "many",
                    Type = token,
                    IsList = true,
                },
                new QueryParameter
                {
                    Name = "nullable",
                    Type = token,
                    AllowNull = true,
                }
            );
        }

        // 型を借りた列（方言が書ける種類の全部）
        foreach (var column in order.Columns)
        {
            Add(
                $"Borrow{order.Columns.IndexOf(column)}",
                QueryReturnShape.Count,
                null,
                new QueryParameter { Name = "plain", SourceColumnId = column.Id },
                new QueryParameter
                {
                    Name = "many",
                    SourceColumnId = column.Id,
                    IsList = true,
                },
                new QueryParameter
                {
                    Name = "nullable",
                    SourceColumnId = column.Id,
                    AllowNull = true,
                }
            );
        }

        // 条件を外す印（簡易 DSL だけ）
        Add(
            "Omittable",
            QueryReturnShape.List,
            query =>
            {
                query.Implementation = QueryImplementationKind.Dsl;
                query.Condition = "id = @one AND id IN @many AND c_String = @text";
            },
            new QueryParameter
            {
                Name = "one",
                Type = "int64",
                OmitWhen = QueryParameterOmission.WhenNull,
            },
            new QueryParameter
            {
                Name = "many",
                Type = "int64",
                IsList = true,
                OmitWhen = QueryParameterOmission.WhenNull,
            },
            new QueryParameter
            {
                Name = "text",
                Type = "string",
                OmitWhen = QueryParameterOmission.WhenNullOrEmpty,
            }
        );

        return diagram;
    }

    /// <summary>方言（プレビューと生成した宣言を比べる）</summary>
    public static TheoryData<string> PreviewDialects => new(QuickER.Dialects.DialectNames.All);

    /// <summary>
    /// シグネチャのプレビューが、同じ図から生成した契約（リポジトリのインターフェイス）の宣言と同じ文になることを検証する
    /// （戻り形・ページング・候補の型の全部と、書ける列の型の全部を、素・リスト・null 許容で）
    /// </summary>
    /// <remarks>
    /// 期待は生成したコードから読む。プレビューが別の対応表を持つ・借りた列を中立の綴りで解決する・スカラーの <c>?</c> を落とすと、
    /// その方言の行が赤になる。値オブジェクトを生成する構成の型は、プレビューの対象ではないので生成しない。
    /// 生成コードの修飾名の先頭の <c>global::</c> は、画面では見せないので、外して比べる。
    /// </remarks>
    [Theory(DisplayName = "シグネチャプレビューは生成した契約の宣言と同じ")]
    [MemberData(nameof(PreviewDialects))]
    public void SignaturePreview_MatchesGeneratedDeclaration(string dialect)
    {
        var provider = DialectTypeAxis.Get(dialect).Provider;
        var diagram = CreatePreviewDiagram(dialect);
        var result = DiagramCodeGenerator.Generate(
            provider.TypeMapper,
            provider.TypeCatalog,
            diagram,
            new CodeGenerationOptions
            {
                RootNamespace = "Sample",
                GenerateInMemoryRepositories = true,
            }
        );
        result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity != GenerationDiagnosticSeverity.Info
            )
            .Should()
            .BeEmpty("どのクエリも飛ばさずに生成する");

        // 契約の宣言だけを拾う（実装は ; で終わらない）。改行して書いた引数は 1 行へ戻す
        var declarations = Regex
            .Matches(
                string.Join("\n", result.Files.Select(file => file.Content)),
                @"^\s*(Task<[^;{}=]*?>\??\s+(\w+Async)\([^;{}]*?\));",
                RegexOptions.Multiline
            )
            .GroupBy(match => match.Groups[2].Value)
            .ToDictionary(
                group => group.Key,
                group => group.Select(match => OneLine(match.Groups[1].Value)).ToList()
            );
        var types = new QueryDialogTypes(diagram, provider);
        var problems = new List<string>();

        foreach (var query in diagram.Queries)
        {
            var vm = new QueryItemViewModel(query, diagram.Entities, types: types);
            var generated = declarations.GetValueOrDefault(vm.GeneratedMethodName) ?? [];

            if (!generated.Contains(vm.SignaturePreview))
            {
                problems.Add(
                    $"{query.Name}：プレビュー {vm.SignaturePreview} ／ 生成 {string.Join(" | ", generated)}"
                );
            }
        }

        problems.Should().BeEmpty(string.Join("\n", problems));

        static string OneLine(string text) =>
            Regex
                .Replace(text, @"\s+", " ")
                .Replace("( ", "(")
                .Replace(" )", ")")
                .Replace("global::", "");
    }

    /// <summary>書きかけのクエリでもプレビューが例外にならず、決まらない所を目印の文で見せることを検証する</summary>
    /// <param name="withProvider">図の方言を解決できるか</param>
    /// <param name="type">パラメータの型の欄の値</param>
    /// <param name="argument">期待するプレビューの引数</param>
    [Theory(
        DisplayName = "書きかけのクエリのプレビューは、使えない型を ??? にし、方言が無ければ入力のまま見せる"
    )]
    [InlineData(true, "int", "??? p")]
    [InlineData(true, " int32 ", "int p")]
    [InlineData(true, " ", "??? p")]
    [InlineData(false, " int32 ", "int32 p")]
    [InlineData(false, " ", "??? p")]
    public void SignaturePreview_WhileIncomplete(bool withProvider, string type, string argument)
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Returns = QueryReturnShape.Projection;
        source.Parameters.Add(new QueryParameter { Name = "p", Type = type });

        var vm = new QueryItemViewModel(
            source,
            entities,
            types: withProvider ? SqlServerTypes(entities) : null
        );

        vm.SignaturePreview.Should()
            .StartWith("Task<IReadOnlyList<Row>> ", "DTO 型名の未指定は Row")
            .And.Contain($"({argument}, ");
    }

    // ===== 条件を外す印 =====

    /// <summary>条件を外す印の行（パラメータの形・条件・期待するプレビューの引数と条件の検証の結果）</summary>
    /// <param name="OmitWhen">印</param>
    /// <param name="Type">型トークン（列で型付けする行は無視）</param>
    /// <param name="IsList">リスト型か</param>
    /// <param name="FromColumn">Order の CustomerId 列で型付けするか</param>
    /// <param name="Condition">条件式</param>
    /// <param name="PreviewArgument">プレビューの引数</param>
    /// <param name="ConditionValid">条件の検証が通るか</param>
    private sealed record OmissionRow(
        QueryParameterOmission OmitWhen,
        string Type,
        bool IsList,
        bool FromColumn,
        string Condition,
        string PreviewArgument,
        bool ConditionValid
    );

    /// <summary>条件を外す印の行の表（Id → 行）</summary>
    private static readonly Dictionary<string, OmissionRow> OmissionRows = new()
    {
        ["never-int"] = new(
            QueryParameterOmission.Never,
            "int32",
            false,
            false,
            "CustomerId = @p",
            "int p",
            true
        ),
        ["when-null-int"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            false,
            "CustomerId = @p",
            "int? p",
            true
        ),
        ["when-null-list"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            true,
            false,
            "CustomerId IN @p",
            "IReadOnlyList<int>? p",
            true
        ),
        ["when-null-or-empty-string"] = new(
            QueryParameterOmission.WhenNullOrEmpty,
            "string(20)",
            false,
            false,
            "CustomerId > 0 AND CustomerId = @p",
            "string? p",
            true
        ),
        ["when-null-column-typed"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            true,
            "CustomerId = @p",
            "int? p",
            true
        ),
        ["when-null-nested-and"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            false,
            "(CustomerId > 0 AND (CustomerId = @p AND Amount > 1))",
            "int? p",
            true
        ),
        ["when-null-or-group-alternatives"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            false,
            "(CustomerId = @p OR (Amount > 1 AND CustomerId > @p)) AND Amount > 0",
            "int? p",
            true
        ),
        ["when-null-or-literal-alternative"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            false,
            "CustomerId = 1 OR CustomerId = @p",
            "int? p",
            false
        ),
        ["when-null-inside-not"] = new(
            QueryParameterOmission.WhenNull,
            "int32",
            false,
            false,
            "NOT (CustomerId = @p)",
            "int? p",
            false
        ),
        ["never-inside-or"] = new(
            QueryParameterOmission.Never,
            "int32",
            false,
            false,
            "CustomerId = 1 OR CustomerId = @p",
            "int p",
            true
        ),
    };

    /// <summary>条件を外す印の行の Id</summary>
    public static TheoryData<string> OmissionRowIds => [.. OmissionRows.Keys];

    /// <summary>
    /// 条件を外す印が読込・ToModel で往復し、シグネチャプレビューを null 許容にし、置き場所（最も外側の AND の項と、項になっている OR 群の選択肢）を
    /// 条件の検証で知らせることを検証する
    /// </summary>
    /// <remarks>
    /// 印を戻すとプレビューが元の型へ戻ることも確かめる（プレビューが印の変更に追従する）。
    /// 印を ToModel へ写し忘れると保存で印が消え、検証へ渡し忘れると NOT の下や OR 群のリテラルだけの選択肢と並ぶ印をダイアログが通して生成で初めて飛ぶ。
    /// </remarks>
    [Theory(DisplayName = "条件を外す印の往復・プレビュー・置き場所")]
    [MemberData(nameof(OmissionRowIds))]
    public void OmitWhen_RoundTripPreviewAndPlacement(string id)
    {
        var row = OmissionRows[id];
        var entities = CreateEntities(out var order, out var customerColumnId, out _, out _, out _);
        var source = CreateQuery(order.Id);
        source.Condition = row.Condition;
        source.Parameters.Add(
            new QueryParameter
            {
                Name = "p",
                Type = row.FromColumn ? null : row.Type,
                IsList = row.IsList,
                SourceColumnId = row.FromColumn ? customerColumnId : null,
                OmitWhen = row.OmitWhen,
            }
        );

        var vm = new QueryItemViewModel(source, entities, types: SqlServerTypes(entities));

        vm.Parameters.Should().ContainSingle().Which.OmitWhen.Should().Be(row.OmitWhen);
        vm.SignaturePreview.Should().Contain(row.PreviewArgument);
        vm.IsConditionValid.Should()
            .Be(row.ConditionValid, string.Join(" / ", vm.ConditionDiagnostics));

        if (!row.ConditionValid)
        {
            vm.ConditionDiagnostics.Should().Contain(d => d.Contains("@p"));
        }

        vm.ToModel().Parameters.Should().ContainSingle().Which.OmitWhen.Should().Be(row.OmitWhen);

        // 印を戻すとプレビューは元の型・置き場所の診断は消える
        vm.Parameters[0].OmitWhen = QueryParameterOmission.Never;
        vm.SignaturePreview.Should().NotContain("? p");
        vm.IsConditionValid.Should().BeTrue();
        vm.ToModel().Parameters[0].OmitWhen.Should().Be(QueryParameterOmission.Never);
    }

    /// <summary>新しく足したパラメータの印は「常に使う」で、選択肢は 3 つの印をこの順に並べることを検証する</summary>
    [Fact(DisplayName = "新しいパラメータの印は常に使う・選択肢は 3 つ")]
    public void NewParameter_OmitWhenDefaultsToNever()
    {
        var entities = CreateEntities(out var order, out _, out _, out _, out _);
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities);

        vm.AddParameterCommand.Execute(null);

        var parameter = vm.Parameters.Should().ContainSingle().Subject;
        parameter.OmitWhen.Should().Be(QueryParameterOmission.Never);
        parameter
            .OmissionOptions.Select(o => o.Value)
            .Should()
            .Equal(
                QueryParameterOmission.Never,
                QueryParameterOmission.WhenNull,
                QueryParameterOmission.WhenNullOrEmpty
            );
        parameter.OmissionOptions.Should().OnlyContain(o => !string.IsNullOrWhiteSpace(o.Label));
    }

    // ===== 使えるときだけ表示する欄 =====

    /// <summary>欄の表示の行（実装方式・戻り形と、表示する欄）</summary>
    /// <param name="Implementation">実装方式</param>
    /// <param name="Returns">戻り形</param>
    /// <param name="Paging">ページング</param>
    /// <param name="OrderBy">並び順</param>
    /// <param name="Include">Include と IncludeGraph の印</param>
    /// <param name="Projection">射影のフィールドと型名</param>
    /// <param name="Scalar">スカラーの型</param>
    /// <param name="AllowNull">パラメータの null を許す印</param>
    /// <param name="OmitWhen">パラメータの条件を外す印</param>
    private sealed record FieldUsabilityRow(
        QueryImplementationKind Implementation,
        QueryReturnShape Returns,
        bool Paging,
        bool OrderBy,
        bool Include,
        bool Projection,
        bool Scalar,
        bool AllowNull,
        bool OmitWhen
    );

    /// <summary>欄の表示の行の表（Id → 行。実装方式 × 戻り形の全部。簡易 DSL × スカラーは手で書いた図だけが持つ形）</summary>
    private static readonly Dictionary<string, FieldUsabilityRow> FieldUsabilityRows = new()
    {
        ["dsl-list"] = new(
            QueryImplementationKind.Dsl,
            QueryReturnShape.List,
            Paging: true,
            OrderBy: true,
            Include: true,
            Projection: false,
            Scalar: false,
            AllowNull: false,
            OmitWhen: true
        ),
        ["dsl-single"] = new(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Single,
            Paging: false,
            OrderBy: true,
            Include: true,
            Projection: false,
            Scalar: false,
            AllowNull: false,
            OmitWhen: true
        ),
        ["dsl-count"] = new(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Count,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: false,
            OmitWhen: true
        ),
        ["dsl-scalar"] = new(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Scalar,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: true,
            AllowNull: false,
            OmitWhen: true
        ),
        ["dsl-projection"] = new(
            QueryImplementationKind.Dsl,
            QueryReturnShape.Projection,
            Paging: true,
            OrderBy: true,
            Include: false,
            Projection: true,
            Scalar: false,
            AllowNull: false,
            OmitWhen: true
        ),
        ["sql-list"] = new(
            QueryImplementationKind.Sql,
            QueryReturnShape.List,
            Paging: true,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["sql-single"] = new(
            QueryImplementationKind.Sql,
            QueryReturnShape.Single,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["sql-count"] = new(
            QueryImplementationKind.Sql,
            QueryReturnShape.Count,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["sql-scalar"] = new(
            QueryImplementationKind.Sql,
            QueryReturnShape.Scalar,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: true,
            AllowNull: true,
            OmitWhen: false
        ),
        ["sql-projection"] = new(
            QueryImplementationKind.Sql,
            QueryReturnShape.Projection,
            Paging: true,
            OrderBy: false,
            Include: false,
            Projection: true,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["manual-list"] = new(
            QueryImplementationKind.Manual,
            QueryReturnShape.List,
            Paging: true,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["manual-single"] = new(
            QueryImplementationKind.Manual,
            QueryReturnShape.Single,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["manual-count"] = new(
            QueryImplementationKind.Manual,
            QueryReturnShape.Count,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
        ["manual-scalar"] = new(
            QueryImplementationKind.Manual,
            QueryReturnShape.Scalar,
            Paging: false,
            OrderBy: false,
            Include: false,
            Projection: false,
            Scalar: true,
            AllowNull: true,
            OmitWhen: false
        ),
        ["manual-projection"] = new(
            QueryImplementationKind.Manual,
            QueryReturnShape.Projection,
            Paging: true,
            OrderBy: false,
            Include: false,
            Projection: true,
            Scalar: false,
            AllowNull: true,
            OmitWhen: false
        ),
    };

    /// <summary>欄の表示の行の Id</summary>
    public static TheoryData<string> FieldUsabilityRowIds => [.. FieldUsabilityRows.Keys];

    /// <summary>
    /// 全部の欄に値を持つ定義を読み込むと、欄は使える形でだけ表示され、使えない欄は図のファイルへ書き出されず（画面の値は保つ）、
    /// プレビューと生 SQL の検証が使えるページング・2 つの印（null を許す・条件を外す）だけを読むことを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 表示の判定と書き出しの判定が別々だと、隠れた欄の値が図に残る。並び順のある簡易 DSL の一覧を手動実装の件数へ切り替えると、
    /// 残った並び順を保存の前の規則（<c>OrderByRequiresList</c>）が断り、画面から消す手段が無い（行 <c>manual-count</c>）。
    /// </para>
    /// <para>期待は行に値で書き、判定の関数（<c>QueryDefinitionRules</c>）を呼んで作らない。</para>
    /// </remarks>
    [Theory(DisplayName = "欄は使える形でだけ表示し、使えない欄は書き出さない")]
    [MemberData(nameof(FieldUsabilityRowIds))]
    public void Fields_ShownAndWrittenOnlyWhenUsable(string id)
    {
        var row = FieldUsabilityRows[id];
        var entities = CreateEntities(out var order, out var customerColumnId, out _, out _, out _);
        var source = new QueryDefinition
        {
            EntityId = order.Id,
            Name = "Q",
            Returns = row.Returns,
            Implementation = row.Implementation,
            HasPaging = true,
            ScalarType = "int32",
            ResultTypeName = "QRow",
            IncludeGraph = true,
        };
        source.Parameters.Add(
            new QueryParameter
            {
                Name = "p",
                Type = "int32",
                AllowNull = true,
            }
        );
        source.Parameters.Add(
            new QueryParameter
            {
                Name = "q",
                Type = "int32",
                OmitWhen = QueryParameterOmission.WhenNull,
            }
        );
        source.OrderBy.Add(new QueryOrdering { ColumnId = customerColumnId });
        source.Fields.Add(new ProjectionField { Name = "F", SourceColumnId = customerColumnId });

        if (row.Implementation == QueryImplementationKind.Sql)
        {
            source.Sql["sqlite"] = "SELECT * FROM \"Order\" LIMIT @take OFFSET @skip";
        }

        var vm = new QueryItemViewModel(source, entities, types: SqlServerTypes(entities));

        vm.ShowPaging.Should().Be(row.Paging);
        vm.ShowOrderBy.Should().Be(row.OrderBy);
        vm.IsIncludeEditable.Should().Be(row.Include);
        vm.ShowProjection.Should().Be(row.Projection);
        vm.ShowScalarType.Should().Be(row.Scalar);
        vm.ShowAllowNull.Should().Be(row.AllowNull);
        vm.ShowOmitWhen.Should().Be(row.OmitWhen);

        var document = new DiagramDocument();
        document.Schema.Entities.AddRange(entities);
        document.Schema.Queries.Add(vm.ToModel());
        var query = JsonNode.Parse(JsonStorageService.ToJson(document))!["Schema"]!["Queries"]![0]!;

        query["HasPaging"]!.GetValue<bool>().Should().Be(row.Paging);
        query["OrderBy"]!.AsArray().Count.Should().Be(row.OrderBy ? 1 : 0);
        query["Fields"]!.AsArray().Count.Should().Be(row.Projection ? 1 : 0);
        (query["ResultTypeName"] is not null).Should().Be(row.Projection);
        (query["ScalarType"] is not null).Should().Be(row.Scalar);
        (query["IncludeGraph"] is not null).Should().Be(row.Include);
        (query["Parameters"]![0]!["AllowNull"] is not null).Should().Be(row.AllowNull);
        (query["Parameters"]![1]!["OmitWhen"] is not null).Should().Be(row.OmitWhen);

        // 書き出した定義を開き直して何も変えずに書き出すと、保存の形が同じ（何も変えない OK が図を未保存にしない前提。
        // QueryDefinitionCommandService は保存の形の前後で比べる）
        var written = vm.ToModel();
        var reopened = new QueryItemViewModel(written, entities).ToModel();
        JsonStorageService
            .QueriesToJson([reopened])
            .Should()
            .Be(JsonStorageService.QueriesToJson([written]));

        // 書き出した定義は、欄に関わる保存の前の規則（ページング・並び順・2 つの印）に断られない。
        // 並び順のある簡易 DSL の一覧を手動実装の件数へ切り替えた形（manual-count）も、隠れた並び順で止まらない
        QueryDefinitionRules
            .Validate(order, vm.ToModel(), [], entities)
            .Select(v => v.Kind)
            .Should()
            .NotContain([
                QueryRuleKind.PagingRequiresList,
                QueryRuleKind.OrderByRequiresList,
                QueryRuleKind.OmissionRequiresDsl,
                QueryRuleKind.AllowNullRequiresSqlOrManual,
            ]);

        // 画面の値は保つ（形を戻せば元の値が見える）
        vm.HasPaging.Should().BeTrue();
        vm.OrderBy.Should().ContainSingle();
        vm.Fields.Should().ContainSingle();
        vm.ResultTypeName.Should().Be("QRow");
        vm.ScalarType.Should().Be("int32");
        vm.IncludeGraph.Should().BeTrue();
        vm.Parameters[0].AllowNull.Should().BeTrue();
        vm.Parameters[1].OmitWhen.Should().Be(QueryParameterOmission.WhenNull);

        // プレビューと生 SQL の検証は、使えるページングと 2 つの印だけを読む
        vm.SignaturePreview.Contains("int take", StringComparison.Ordinal).Should().Be(row.Paging);
        vm.SignaturePreview.Contains("int? p", StringComparison.Ordinal).Should().Be(row.AllowNull);
        vm.SignaturePreview.Contains("int? q", StringComparison.Ordinal).Should().Be(row.OmitWhen);

        if (row.Implementation == QueryImplementationKind.Sql)
        {
            vm.IsRawSqlValid.Should().Be(row.Paging, string.Join(" / ", vm.SqlDiagnostics));
        }
    }

    // ===== 親通知 =====

    /// <summary>名前・エンティティ・戻り形などの変更で親コールバックが呼ばれることを検証する（OK 可否の再評価トリガ）</summary>
    [Fact(DisplayName = "編集内容の変更で親コールバックが呼ばれる")]
    public void NotifiesParent_OnEdits()
    {
        var entities = CreateEntities(out var order, out _, out _, out var product, out _);
        var count = 0;
        var vm = new QueryItemViewModel(CreateQuery(order.Id), entities, () => count++);

        vm.Name = "Renamed";
        count.Should().BeGreaterThan(0, "名前変更で親へ通知する");

        var afterName = count;
        vm.EntityId = product.Id;
        count.Should().BeGreaterThan(afterName, "エンティティ変更で親へ通知する");

        var afterEntity = count;
        vm.Returns = QueryReturnShape.Single;
        count.Should().BeGreaterThan(afterEntity, "戻り形変更で親へ通知する");
    }
}
