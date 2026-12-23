using System.Linq;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Provider.SqlServer;
using Ui = QuickER.CodeGen.UI.Resources.Strings;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>
/// <see cref="QueryDefinitionDialogViewModel" /> のロード・選択・追加削除・条件即時検証・複製編集境界・
/// 射影フィールドの列由来型を検証するテストクラス
/// </summary>
public class QueryDefinitionDialogViewModelTests
{
    /// <summary>Order エンティティ（CustomerId 主キー・Amount）と既存クエリ 1 件を持つ図を作る</summary>
    private static ErDiagram CreateDiagram(
        out Guid entityId,
        out Guid customerColumnId,
        out Guid amountColumnId
    )
    {
        var entity = new Entity { TableName = "Order" };
        var customer = new Column
        {
            Name = "CustomerId",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var amount = new Column { Name = "Amount", DataType = "decimal(12,2)" };
        entity.Columns.Add(customer);
        entity.Columns.Add(amount);

        entityId = entity.Id;
        customerColumnId = customer.Id;
        amountColumnId = amount.Id;

        return new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities = { entity },
            Queries =
            {
                new QueryDefinition
                {
                    EntityId = entity.Id,
                    Name = "GetByCustomer",
                    Condition = "CustomerId = @customerId",
                    Parameters =
                    {
                        new QueryParameter { Name = "customerId", Type = "int32" },
                    },
                },
            },
        };
    }

    /// <summary>
    /// 条件・並び順・射影フィールドをひととおり設定した後にエンティティを変更しても、
    /// 例外にならず検証エラー（旧エンティティの列参照）として扱われることを検証する
    /// </summary>
    [Fact(DisplayName = "設定済みクエリのエンティティ変更は例外にならない")]
    public void ChangingEntity_AfterFullSetup_DoesNotThrow()
    {
        var diagram = CreateDiagram(out var entityId, out var customerColumnId, out _);

        // 2 つ目のエンティティ（列構成が異なる）を追加する
        var product = new Entity { TableName = "Product" };
        product.Columns.Add(
            new Column
            {
                Name = "ProductId",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        diagram.Entities.Add(product);

        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 条件・並び順・射影までひととおり設定する
        query.Returns = QueryReturnShape.Projection;
        query.ResultTypeName = "OrderRow";
        query.HasPaging = true;
        query.AddOrderingCommand.Execute(null);
        query.AddFieldCommand.Execute(null);
        query.Fields[0].SourceColumnId = customerColumnId;

        // エンティティを別のエンティティへ変更してもクラッシュしない
        var act = () => query.EntityId = product.Id;
        act.Should().NotThrow();

        // 旧エンティティの列を参照する条件は検証エラーとして表面化する（静かに壊れない）
        query.IsConditionValid.Should().BeFalse();
        query.ConditionDiagnostics.Should().NotBeEmpty();

        // 列選択肢は新エンティティの列に入れ替わる
        vm.SelectedQuery!.AvailableColumns.Select(c => c.Name).Should().Equal("ProductId");

        // 旧エンティティの列を参照していた並び順行は取り除かれる
        query.OrderBy.Should().BeEmpty();

        // 射影フィールドの参照元列は「なし（自由フィールド）」へ解除され、名前・型は保持される
        query.Fields[0].SourceColumnId.Should().BeNull();
        query.Fields[0].Name.Should().Be("Field");
        query.Fields[0].Type.Should().NotBeNullOrEmpty();

        // OK 側の検証も例外なく機能する（押せないだけ）
        vm.OkCommand.CanExecute(null).Should().BeFalse();
    }

    /// <summary>パラメータの列参照型付け：列を選ぶと型が列由来・編集不可になり、ToModel へ載り、解除で戻ることを検証する</summary>
    [Fact(DisplayName = "パラメータの列参照型付けが編集・確定に反映される")]
    public void ParameterSourceColumn_RoundTripsThroughEditing()
    {
        var diagram = CreateDiagram(out _, out var customerColumnId, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        query.AddParameterCommand.Execute(null);
        var parameter = query.Parameters[^1];
        parameter.Name = "typedId";

        parameter.SourceColumnId = customerColumnId;

        parameter.IsTypeEditable.Should().BeFalse("列参照時は型トークンを手入力できない");
        parameter.Type.Should().Be("int", "型表示は列の宣言型由来になる");
        query.ToModel().Parameters[^1].SourceColumnId.Should().Be(customerColumnId);

        // 「なし」へ戻すとトークン型付けへ復帰する（型表示は保持）
        parameter.SourceColumnId = null;
        parameter.IsTypeEditable.Should().BeTrue();
        query.ToModel().Parameters[^1].SourceColumnId.Should().BeNull();
    }

    /// <summary>
    /// 列参照（SourceColumnId 非 null）のパラメータ・射影フィールドは、確定（ToModel）時に
    /// 表示用の型トークンを保存しない（Type=null）ことを検証する。列由来で型が決まるため、
    /// 列の宣言型（SQL ネイティブ型）が契約外の値として図ファイルへ漏れるのを防ぐ
    /// </summary>
    [Fact(DisplayName = "列参照のパラメータ・射影フィールドは Type を保存しない")]
    public void ToModel_ColumnReferencedTypeToken_IsNotPersisted()
    {
        var diagram = CreateDiagram(out _, out var customerColumnId, out var amountColumnId);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 列参照パラメータ（表示は列由来の型トークンになるが保存はされない）
        query.AddParameterCommand.Execute(null);
        var typedParameter = query.Parameters[^1];
        typedParameter.Name = "typedId";
        typedParameter.SourceColumnId = customerColumnId;

        // 射影フィールド（列参照と自由フィールドを 1 件ずつ）
        query.ReturnsProjection = true;
        query.ResultTypeName = "OrderRow";
        query.AddFieldCommand.Execute(null);
        var columnField = query.Fields[^1];
        columnField.Name = "Amount";
        columnField.SourceColumnId = amountColumnId;
        query.AddFieldCommand.Execute(null);
        var freeField = query.Fields[^1];
        freeField.Name = "Total";
        freeField.Type = "decimal(12,2)";

        var model = query.ToModel();

        // 列参照は Type=null・トークン型付けは Type を保持する
        model.Parameters[^1].Type.Should().BeNull("列参照の型は列由来のため保存しない");
        model.Parameters[0].Type.Should().Be("int32", "トークン型付けは保存する");
        model.Fields[0].Type.Should().BeNull();
        model.Fields[1].Type.Should().Be("decimal(12,2)");
    }

    /// <summary>条件の即時検証が、不正な列参照で診断を出し、修正で消えることを検証する（要件 c）</summary>
    [Fact(DisplayName = "条件の即時検証が不正列で診断を出し修正で消える")]
    public void Condition_ValidatesImmediately()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 存在しない列を参照 → 診断が出て無効・OK 不可
        query.Condition = "NoSuchColumn = @customerId";
        query.IsConditionValid.Should().BeFalse();
        query.ConditionDiagnostics.Should().NotBeEmpty();
        vm.OkCommand.CanExecute(null).Should().BeFalse();

        // 状態の文はどのクエリの条件かを名指しする（条件の診断は選んでいるクエリのパネルにしか出ないため）
        vm.StatusMessage.Should().Contain("GetByCustomer");

        // 正しい列へ修正 → 診断が消えて有効・OK 可
        query.Condition = "CustomerId = @customerId";
        query.IsConditionValid.Should().BeTrue();
        query.ConditionDiagnostics.Should().BeEmpty();
        vm.OkCommand.CanExecute(null).Should().BeTrue();
    }

    /// <summary>OK が編集結果を返し、キャンセルは元定義に影響しないことを検証する（要件 d）</summary>
    [Fact(DisplayName = "OK は編集結果を返し、キャンセルは元へ影響しない")]
    public void Ok_ReturnsResult_Cancel_DoesNotMutateSource()
    {
        // --- キャンセル: 元の QueryDefinition は変更されない ---
        var diagram = CreateDiagram(out _, out _, out _);
        var originalDefinition = diagram.Queries[0];
        var cancelVm = new QueryDefinitionDialogViewModel(diagram);
        bool? cancelClosed = null;
        cancelVm.CloseAction = result => cancelClosed = result;

        cancelVm.SelectedQuery!.Name = "Renamed";
        cancelVm.CancelCommand.Execute(null);

        cancelClosed.Should().BeFalse();
        cancelVm.Result.Should().BeNull();
        // 編集は複製に対して行われるため、入力の定義は元のまま
        originalDefinition.Name.Should().Be("GetByCustomer");

        // --- OK: 編集結果が確定リストへ反映される ---
        var okVm = new QueryDefinitionDialogViewModel(diagram);
        bool? okClosed = null;
        okVm.CloseAction = result => okClosed = result;

        okVm.SelectedQuery!.Name = "GetByCustomerId";
        okVm.OkCommand.Execute(null);

        okClosed.Should().BeTrue();
        okVm.Result.Should().NotBeNull();
        okVm.Result!.Should().ContainSingle();
        okVm.Result[0].Name.Should().Be("GetByCustomerId");
        // OK 後も元定義は不変（結果は別インスタンス）
        originalDefinition.Name.Should().Be("GetByCustomer");
    }

    /// <summary>切れた列参照の行（開く前の定義・開いた後の切り替え・確定を止める状態の文・書き出しの表明）</summary>
    /// <param name="Arrange">開く前の図のクエリの書き換え</param>
    /// <param name="Switch">開いた後の画面の切り替え（null は開いたまま）</param>
    /// <param name="BlockedStatus">確定を止めるときの状態の文をクエリ名から作る関数（null は止めずに確定できる）</param>
    /// <param name="Written">確定した定義で、切れた参照のある欄が書き出されていないことの表明（止めない行だけ）</param>
    /// <param name="ArrangeDiagram">図の組み立て（クエリのほかに表を足す行だけ。null は足さない）</param>
    private sealed record DanglingRow(
        Action<QueryDefinition> Arrange,
        Action<QueryItemViewModel>? Switch,
        Func<string, string>? BlockedStatus,
        Action<QueryDefinition>? Written,
        Action<ErDiagram>? ArrangeDiagram = null
    );

    /// <summary>並び順へ存在しない列の参照を足す</summary>
    private static void AddDanglingOrdering(QueryDefinition query) =>
        query.OrderBy.Add(new QueryOrdering { ColumnId = Guid.NewGuid() });

    /// <summary>射影のクエリにして、存在しない列を指すフィールドを足す</summary>
    private static void MakeDanglingProjection(QueryDefinition query)
    {
        query.Returns = QueryReturnShape.Projection;
        query.ResultTypeName = "OrderRow";
        query.Fields.Add(new ProjectionField { Name = "Total", SourceColumnId = Guid.NewGuid() });
    }

    /// <summary>生 SQL のクエリにする（パラメータ customerId を参照する SQL Server の SQL）</summary>
    private static void MakeRawSql(QueryDefinition query)
    {
        query.Implementation = QueryImplementationKind.Sql;
        query.Condition = null;
        query.Sql["sqlserver"] = "SELECT * FROM [Order] WHERE [CustomerId] = @customerId";
    }

    /// <summary>ほかの表（Region）の列から型を借りる行の、借りる列の Id</summary>
    private static readonly Guid BorrowedRegionCodeColumnId = Guid.Parse(
        "4d1f1a52-6b1c-4f7e-9a40-2f0c3e8b7a11"
    );

    /// <summary>切れた列参照の行の表（Id → 行。欄を表示する形は確定を止め、隠れる形は止めずに欄を空で書き出す。ほかの表の列から型を借りたパラメータは止めない）</summary>
    private static readonly Dictionary<string, DanglingRow> DanglingRows = new()
    {
        ["order-by-dsl-list-blocks"] = new(
            AddDanglingOrdering,
            null,
            name => string.Format(Ui.QueryDialog_Status_DanglingOrderByColumn, name),
            null
        ),
        ["order-by-manual-count-allows"] = new(
            query =>
            {
                AddDanglingOrdering(query);
                query.Implementation = QueryImplementationKind.Manual;
                query.Returns = QueryReturnShape.Count;
                query.Condition = null;
            },
            null,
            null,
            written => written.OrderBy.Should().BeEmpty()
        ),
        ["order-by-sql-list-allows"] = new(
            query =>
            {
                AddDanglingOrdering(query);
                MakeRawSql(query);
            },
            null,
            null,
            written => written.OrderBy.Should().BeEmpty()
        ),
        ["order-by-dsl-list-switched-to-manual-count-allows"] = new(
            AddDanglingOrdering,
            item =>
            {
                item.ImplementationManual = true;
                item.Returns = QueryReturnShape.Count;
            },
            null,
            written => written.OrderBy.Should().BeEmpty()
        ),
        ["projection-blocks"] = new(
            MakeDanglingProjection,
            null,
            name => string.Format(Ui.QueryDialog_Status_DanglingFieldColumn, name, "Total"),
            null
        ),
        ["projection-fields-on-list-allows"] = new(
            query =>
            {
                MakeDanglingProjection(query);
                query.Returns = QueryReturnShape.List;
            },
            null,
            null,
            written =>
            {
                written.Fields.Should().BeEmpty();
                written.ResultTypeName.Should().BeNull();
            }
        ),
        ["projection-switched-to-list-allows"] = new(
            MakeDanglingProjection,
            item => item.Returns = QueryReturnShape.List,
            null,
            written =>
            {
                written.Fields.Should().BeEmpty();
                written.ResultTypeName.Should().BeNull();
            }
        ),
        ["parameter-blocks"] = new(
            query => query.Parameters[0].SourceColumnId = Guid.NewGuid(),
            null,
            name =>
                string.Format(Ui.QueryDialog_Status_DanglingParameterColumn, name, "customerId"),
            null
        ),
        ["parameter-borrowed-from-other-table-allows"] = new(
            query => { },
            null,
            null,
            written =>
                written.Parameters.Single().SourceColumnId.Should().Be(BorrowedRegionCodeColumnId),
            diagram =>
            {
                diagram.Entities.Add(
                    new Entity
                    {
                        TableName = "Region",
                        Columns =
                        {
                            new Column
                            {
                                Id = BorrowedRegionCodeColumnId,
                                Name = "RegionCode",
                                DataType = "nvarchar(10)",
                                IsPrimaryKey = true,
                            },
                        },
                    }
                );
                diagram.Queries[0].Parameters[0].SourceColumnId = BorrowedRegionCodeColumnId;
            }
        ),
    };

    /// <summary>切れた列参照の行の Id</summary>
    public static TheoryData<string> DanglingRowIds => [.. DanglingRows.Keys];

    /// <summary>
    /// 図から列が消えた後のクエリ定義（存在しない列 ID への参照）を開いたとき、その欄を表示する形でだけ
    /// 確定を止めて状態の文で名指しし、欄が隠れる形では止めずに確定でき、その欄を空で書き出すことを検証する（CU1）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 参照の掃除はエンティティを切り替えたときだけ走るため、ダイアログの外で列が消えた図を開くと素通りする。
    /// 表示する欄で止めないと、画面では気づけないまま確定できてしまう。
    /// </para>
    /// <para>
    /// 隠れた欄（簡易 DSL でない並び順・件数の並び順・射影でないフィールド）は書き出さないので、そこで止めると、
    /// 画面に出ていない参照のせいで確定できなくなる。検査が表示の印（<c>ShowOrderBy</c>・<c>ShowProjection</c>）を読まないと、
    /// 隠れる形の行が赤になる。パラメータの列参照はどの形でも表示し、図のどの表の列でもよい（切れた参照は図に無い列だけ）。
    /// 検査をクエリの表の列だけで判定すると、行 <c>parameter-borrowed-from-other-table-allows</c> が赤になる。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "切れた列参照は、その欄を表示する形でだけ確定を止め、隠れた欄は空で書き出す"
    )]
    [MemberData(nameof(DanglingRowIds))]
    public void DanglingColumnReference_BlocksOkOnlyWhenFieldShown(string id)
    {
        var row = DanglingRows[id];
        var diagram = CreateDiagram(out _, out _, out _);
        row.Arrange(diagram.Queries[0]);
        row.ArrangeDiagram?.Invoke(diagram);
        var vm = new QueryDefinitionDialogViewModel(diagram) { CloseAction = _ => { } };
        row.Switch?.Invoke(vm.Queries[0]);

        if (row.BlockedStatus is { } status)
        {
            vm.OkCommand.CanExecute(null).Should().BeFalse();
            vm.StatusMessage.Should().Be(status("GetByCustomer"));
            return;
        }

        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
        vm.OkCommand.Execute(null);
        row.Written!(vm.Result!.Single());
    }

    /// <summary>使えない型の表示の行の Id</summary>
    public static TheoryData<string> TypeProblemRowIds => QueryDialogTypeProblemRows.Ids;

    /// <summary>
    /// 図の方言で使えない型と、型に合わない「null・空なら外す」の印を、欄を表示しているときだけ、欄の理由とフッタの文で知らせ、
    /// 確定は止めないことを検証する
    /// </summary>
    /// <remarks>
    /// 確定を止めると、方言を切り替えた図のクエリを直し終えるまで、ほかのクエリの編集も保存できない。
    /// 実ウィンドウの表示は <c>QueryDefinitionDialogViewTests.TypeProblem_IsShownUnderField</c> が同じ行で見る。
    /// </remarks>
    [Theory(DisplayName = "使えない型は表示中の欄でだけ知らせ、確定は止めない")]
    [MemberData(nameof(TypeProblemRowIds))]
    public void TypeProblem_IsReportedWithoutBlockingOk(string id)
    {
        var row = QueryDialogTypeProblemRows.Rows[id];
        var vm = QueryDialogTypeProblemRows.Open(row);
        vm.CloseAction = _ => { };
        var query = vm.Queries.Single();
        var notified = new List<string?>();
        query.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        foreach (var child in query.Parameters.Cast<QueryFieldViewModelBase>().Concat(query.Fields))
        {
            child.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        }

        var before = Problems(query);
        row.Switch?.Invoke(query);
        var after = Problems(query);

        after
            .Should()
            .BeEquivalentTo(
                row.AllShown.ToDictionary(field => field, QueryDialogTypeProblemRows.ExpectedReason)
            );

        // 理由の変わった欄は、その欄の束縛か、欄の表示の印の通知を出す（ほかの欄の通知では画面が追従しない）
        foreach (
            var field in Enum.GetValues<QueryTypeField>()
                .Where(field => before.GetValueOrDefault(field) != after.GetValueOrDefault(field))
        )
        {
            string[] bindings = field switch
            {
                QueryTypeField.Scalar => [nameof(QueryItemViewModel.ScalarTypeProblem)],
                QueryTypeField.ProjectionField =>
                [
                    nameof(QueryFieldViewModelBase.TypeProblem),
                    nameof(QueryItemViewModel.ShowProjection),
                ],
                QueryTypeField.Omission =>
                [
                    nameof(QueryParameterViewModel.OmissionProblem),
                    nameof(QueryItemViewModel.ShowOmitWhen),
                ],
                _ => [nameof(QueryFieldViewModelBase.TypeProblem)],
            };
            notified.Should().Contain(name => bindings.Contains(name), field.ToString());
        }

        vm.OkCommand.CanExecute(null).Should().Be(row.CanOk);

        if (row.CanOk)
        {
            vm.StatusMessage.Should().Be(QueryDialogTypeProblemRows.ExpectedStatus(row.Shown));
        }

        // 理由の出ている欄（空の理由と、表示していない射影の欄は除く）
        static Dictionary<QueryTypeField, string> Problems(QueryItemViewModel query)
        {
            var problems = new Dictionary<QueryTypeField, string>
            {
                [QueryTypeField.Scalar] = query.ScalarTypeProblem,
                [QueryTypeField.Parameter] = string.Concat(
                    query.Parameters.Select(parameter => parameter.TypeProblem)
                ),
                [QueryTypeField.ProjectionField] = query.ShowProjection
                    ? string.Concat(query.Fields.Select(field => field.TypeProblem))
                    : string.Empty,
                [QueryTypeField.Omission] = query.ShowOmitWhen
                    ? string.Concat(query.Parameters.Select(parameter => parameter.OmissionProblem))
                    : string.Empty,
            };

            return problems
                .Where(pair => pair.Value.Length > 0)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        }
    }

    /// <summary>
    /// 並び順の削除済み列参照を、画面で生きている列へ選び直すと検証がやり直され、エラーが消えて OK が押せることを検証する
    /// （選び直しでは検証が走らず、エラーと OK の無効が残っていた）
    /// </summary>
    [Fact(DisplayName = "並び順の列を選び直すと検証がやり直され OK できる")]
    public void DanglingOrderByColumn_ReselectingColumn_Revalidates()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        diagram.Queries[0].OrderBy.Add(new QueryOrdering { ColumnId = Guid.NewGuid() });
        var vm = new QueryDefinitionDialogViewModel(diagram);
        vm.OkCommand.CanExecute(null).Should().BeFalse();

        var item = vm.Queries[0];
        item.OrderBy[0].ColumnId = item.AvailableColumns[0].Id!.Value;

        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>参照がすべて生きているクエリは従来どおり確定できることを検証する（CU1・誤検出なし）</summary>
    [Fact(DisplayName = "生きている列参照だけのクエリは確定できる")]
    public void LiveColumnReferences_AllowOk()
    {
        var diagram = CreateDiagram(out _, out var customerColumnId, out var amountColumnId);
        var query = diagram.Queries[0];
        query.OrderBy.Add(new QueryOrdering { ColumnId = amountColumnId });
        query.Parameters[0].SourceColumnId = customerColumnId;

        var vm = new QueryDefinitionDialogViewModel(diagram);

        vm.StatusMessage.Should().BeEmpty();
        vm.OkCommand.CanExecute(null).Should().BeTrue();
    }

    /// <summary>射影フィールドの参照元列切替で型トークンが列由来になり、外すと編集可能へ戻ることを検証する（要件 e）</summary>
    [Fact(DisplayName = "射影フィールドの参照元列切替で型トークンが列由来になる")]
    public void ProjectionField_SourceColumn_DrivesTypeToken()
    {
        var diagram = CreateDiagram(out _, out _, out var amountColumnId);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        query.Returns = QueryReturnShape.Projection;
        query.AddFieldCommand.Execute(null);
        var field = query.Fields.Should().ContainSingle().Subject;

        // 既定は自由フィールド（型を手入力可）
        field.IsTypeEditable.Should().BeTrue();

        // 参照元列（Amount = decimal(12,2)）を選ぶと型が列由来になり編集不可
        field.SourceColumnId = amountColumnId;
        field.IsTypeEditable.Should().BeFalse();
        field.Type.Should().Be("decimal(12,2)");

        // 「なし」へ戻すと再び手入力可（列由来の値は保持）
        field.SourceColumnId = null;
        field.IsTypeEditable.Should().BeTrue();
    }

    /// <summary>実装方式ごとに項目の出し分けフラグ（DSL 面・SQL 面・スカラー可否）が切り替わることを検証する</summary>
    [Fact(DisplayName = "実装方式で表示フラグが切り替わる")]
    public void Implementation_TogglesDisplayFlags()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 簡易 DSL: 条件・並び順（DSL 面）を表示・SQL 欄は隠す・スカラーは選べない
        query.Implementation = QueryImplementationKind.Dsl;
        query.IsDslImplementation.Should().BeTrue();
        query.ShowSqlEditors.Should().BeFalse();
        query.CanSelectScalar.Should().BeFalse();

        // 生 SQL: SQL 欄を表示・DSL 面は隠す・スカラーを選べる
        query.Implementation = QueryImplementationKind.Sql;
        query.ShowSqlEditors.Should().BeTrue();
        query.IsDslImplementation.Should().BeFalse();
        query.CanSelectScalar.Should().BeTrue();

        // 手動実装: DSL 面・SQL 面ともに隠す・スカラーを選べる
        query.Implementation = QueryImplementationKind.Manual;
        query.IsDslImplementation.Should().BeFalse();
        query.ShowSqlEditors.Should().BeFalse();
        query.CanSelectScalar.Should().BeTrue();
    }

    /// <summary>スカラー選択中に DSL へ切り替えると、戻り値の型が既定（一覧）へリセットされることを検証する</summary>
    [Fact(DisplayName = "スカラー選択中の DSL 切替は戻り値の型を一覧へリセットする")]
    public void ScalarReturn_SwitchingToDsl_ResetsReturnsToList()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 生 SQL + スカラーは成立する（OK 可能）
        query.Implementation = QueryImplementationKind.Sql;
        query.Returns = QueryReturnShape.Scalar;
        query.ScalarType = "int32";
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();

        // DSL へ切り替えるとスカラーが解除され一覧へ戻る（不正な組合せのまま残らない）
        query.Implementation = QueryImplementationKind.Dsl;
        query.Returns.Should().Be(QueryReturnShape.List);
        query.ReturnsScalar.Should().BeFalse();
        query.ShowScalarType.Should().BeFalse();
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>
    /// 既存図にスカラー×DSL の不正な定義が保存されていた場合（読み込みはフィールド直接代入で
    /// リセットを通らない）、フォーム検証が OK を防ぐことを検証する
    /// </summary>
    [Fact(DisplayName = "読み込んだスカラー×DSL 定義はフォームエラーで OK 不可になる")]
    public void LoadedScalarDslDefinition_BlocksOk()
    {
        var diagram = CreateDiagram(out var entityId, out _, out _);
        diagram.Queries.Add(
            new QueryDefinition
            {
                EntityId = entityId,
                Name = "SumAmounts",
                Returns = QueryReturnShape.Scalar,
                ScalarType = "decimal(12,2)",
                Implementation = QueryImplementationKind.Dsl,
            }
        );

        var vm = new QueryDefinitionDialogViewModel(diagram);
        vm.SelectedQuery = vm.Queries.Single(q => q.Name == "SumAmounts");

        // 不正な組合せのまま読み込まれ、OK は専用メッセージで防がれる
        vm.SelectedQuery.Returns.Should().Be(QueryReturnShape.Scalar);
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        vm.StatusMessage.Should()
            .Be(QuickER.CodeGen.UI.Resources.Strings.QueryDialog_ScalarRequiresSqlOrManual);

        // 生 SQL へ切り替えれば（スカラーのまま）解消する
        vm.SelectedQuery.Implementation = QueryImplementationKind.Sql;
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>
    /// 生 SQL の未宣言パラメータがインライン診断として表示され、OK をブロックすること・
    /// パラメータを宣言すると解消することを検証する
    /// </summary>
    [Fact(DisplayName = "生 SQL 未宣言パラメータはインライン表示され OK をブロックする")]
    public void RawSql_UndeclaredParameter_ShowsInlineAndBlocksOk()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 既存の条件付き DSL クエリを生 SQL へ切り替え、宣言に無い @ghost を参照する
        query.Implementation = QueryImplementationKind.Sql;
        query.SqlServerSql = "SELECT * FROM [Order] WHERE [X] = @ghost";

        query.IsRawSqlValid.Should().BeFalse();
        query.SqlDiagnostics.Should().Contain(m => m.Contains("ghost"));
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        vm.StatusMessage.Should()
            .Be(QuickER.CodeGen.UI.Resources.Strings.QueryDialog_Status_RawSqlInvalid);

        // @ghost を参照する SQL を、宣言済み @customerId を使うものに直すと解消する
        query.SqlServerSql = "SELECT * FROM [Order] WHERE [CustomerId] = @customerId";
        query.IsRawSqlValid.Should().BeTrue();
        query.SqlDiagnostics.Should().BeEmpty();
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>生 SQL の未使用パラメータ・複文はインライン表示のみで OK をブロックしないことを検証する</summary>
    [Fact(DisplayName = "生 SQL 未使用・複文はインライン表示のみで OK を通す")]
    public void RawSql_UnusedAndMultiStatement_DoNotBlockOk()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // 既存クエリは @customerId を宣言済み。使わない SQL ＋ 複文にする
        query.Implementation = QueryImplementationKind.Sql;
        query.SqlServerSql = "SELECT * FROM [Order]; SELECT 1";

        // 未使用（customerId）と複文の 2 件がインライン表示される
        query.SqlDiagnostics.Should().HaveCount(2);
        // どちらも OK はブロックしない
        query.IsRawSqlValid.Should().BeTrue();
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>実装方式を生 SQL 以外へ戻すと SQL 診断がクリアされ有効扱いになることを検証する</summary>
    [Fact(DisplayName = "生 SQL 以外へ切り替えると SQL 診断はクリアされる")]
    public void RawSql_SwitchingAwayFromSql_ClearsDiagnostics()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        query.Implementation = QueryImplementationKind.Sql;
        query.SqlServerSql = "SELECT * FROM [Order] WHERE [X] = @ghost";
        query.IsRawSqlValid.Should().BeFalse();

        // 手動実装へ戻すと SQL 検証はスキップ（有効扱い）・診断はクリア
        query.Implementation = QueryImplementationKind.Manual;
        query.IsRawSqlValid.Should().BeTrue();
        query.SqlDiagnostics.Should().BeEmpty();
    }

    /// <summary>非表示になる項目（条件・並び順・SQL 本文）が実装方式の往復でクリアされず保持されることを検証する</summary>
    [Fact(DisplayName = "実装方式の往復で入力値が保持される")]
    public void SwitchingImplementation_RetainsInputs()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // DSL 面（条件・並び順）と SQL 面（本文）をひととおり入力する
        query.Implementation = QueryImplementationKind.Dsl;
        query.Condition = "CustomerId = @customerId";
        query.AddOrderingCommand.Execute(null);
        query.SqlServerSql = "SELECT * FROM [Order]";

        query.OrderBy.Should().ContainSingle();

        // 手動実装へ切り替えても入力は失われない
        query.Implementation = QueryImplementationKind.Manual;
        query.Condition.Should().Be("CustomerId = @customerId");
        query.OrderBy.Should().ContainSingle();
        query.SqlServerSql.Should().Be("SELECT * FROM [Order]");

        // DSL へ戻すと条件・並び順が残っている
        query.Implementation = QueryImplementationKind.Dsl;
        query.Condition.Should().Be("CustomerId = @customerId");
        query.OrderBy.Should().ContainSingle();

        // 生 SQL へ戻すと SQL 本文が残っている
        query.Implementation = QueryImplementationKind.Sql;
        query.SqlServerSql.Should().Be("SELECT * FROM [Order]");
    }

    /// <summary>
    /// 生成で必ずエラーになる定義（標準メンバーと衝突するメソッド名）は、確定する前にフォーム検証で止まり、
    /// 生成時診断と同じ文言が状態欄に出ることを検証する
    /// </summary>
    [Fact(DisplayName = "標準メンバーと衝突するクエリ名は生成時診断と同じ文言で確定を止める")]
    public void ReservedMethodName_BlocksOkWithGeneratorMessage()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        query.Name = "GetById";

        vm.OkCommand.CanExecute(null).Should().BeFalse();
        var expected = QueryDefinitionRules
            .Validate(diagram.Entities[0], query.ToModel(), [])
            .Single()
            .Text.Format(null);
        vm.StatusMessage.Should().Be(expected);
        vm.StatusMessage.Should().Contain("GetByIdAsync");

        query.Name = "FindById";

        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
    }

    /// <summary>
    /// ページング・スカラーの型・パラメータ名の変更でもフォーム検証をやり直し、構造規則の違反を確定前に止めることを検証する
    /// （これらの変更は従来フォーム検証の対象でなく、親へ再検証を知らせていなかった）
    /// </summary>
    [Fact(DisplayName = "ページング・スカラーの型・パラメータ名の変更でも構造規則を検証し直す")]
    public void PagingScalarTypeAndParameterChanges_RevalidateRules()
    {
        var diagram = CreateDiagram(out _, out _, out _);
        var vm = new QueryDefinitionDialogViewModel(diagram);
        var query = vm.SelectedQuery!;

        // ページングの take / skip とパラメータ名は重ねられない
        query.Implementation = QueryImplementationKind.Manual;
        query.Parameters[0].Name = "take";
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        query.HasPaging = true;
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        query.HasPaging = false;
        vm.OkCommand.CanExecute(null).Should().BeTrue();
        query.Parameters[0].Name = "customerId";

        // スカラーは型が要る（型を入れた時点で確定できるようになる）
        query.Returns = QueryReturnShape.Scalar;
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        query.ScalarType = "int32";
        vm.OkCommand.CanExecute(null).Should().BeTrue();

        // リモートのリクエストの record のメンバーとぶつかる名前のパラメータは使えない
        query.Parameters[0].Name = "ToString";
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        query.Parameters[0].Name = "toStringValue";
        vm.OkCommand.CanExecute(null).Should().BeTrue();
    }

    // ===== Include（一緒に取るナビゲーション） =====

    /// <summary>Include の検証用の図の部品（表・リレーションの Id を取り出せる）</summary>
    private sealed class IncludeFixture
    {
        public Entity Customer { get; } = new() { TableName = "Customer" };
        public Entity Order { get; } = new() { TableName = "Order" };
        public Entity Employee { get; } = new() { TableName = "Employee" };
        public Entity Tag { get; } = new() { TableName = "Tag" };
        public Entity Left { get; } = new() { TableName = "Left" };
        public Entity Right { get; } = new() { TableName = "Right" };
        public Entity Line { get; } = new() { TableName = "Line" };
        public Relationship CustomerOrder { get; }
        public Relationship EmployeeManager { get; }
        public Relationship OrderTag { get; }
        public Relationship Composite { get; }
        public Relationship OrderLine { get; }
        public ErDiagram Diagram { get; }

        public IncludeFixture()
        {
            var customerId = Pk(Customer, "Id");
            var orderId = Pk(Order, "Id");
            var orderCustomerId = Fk(Order, "CustomerId");
            var orderTagFk = Fk(Order, "TagId");
            var employeeId = Pk(Employee, "Id");
            var managerId = Fk(Employee, "ManagerId");
            var tagId = Pk(Tag, "Id");
            var l1 = Pk(Left, "A");
            var l2 = Pk(Left, "B");
            var r1 = Fk(Right, "A");
            var r2 = Fk(Right, "B");
            var lineOrderId = Pk(Line, "OrderId");
            Pk(Line, "No");

            CustomerOrder = Rel(
                Customer,
                Order,
                RelationshipType.OneToMany,
                (customerId, orderCustomerId)
            );
            CustomerOrder.ConstraintName = "FK_Order_Customer";
            EmployeeManager = Rel(
                Employee,
                Employee,
                RelationshipType.OneToMany,
                (employeeId, managerId)
            );
            OrderTag = Rel(Tag, Order, RelationshipType.ManyToMany, (tagId, orderTagFk));
            Composite = Rel(Left, Right, RelationshipType.OneToMany, (l1, r1), (l2, r2));
            OrderLine = Rel(Order, Line, RelationshipType.OneToMany, (orderId, lineOrderId));

            Diagram = new ErDiagram
            {
                TargetDbms = "sqlserver",
                Entities = { Customer, Order, Employee, Tag, Left, Right, Line },
                Relationships = { CustomerOrder, EmployeeManager, OrderTag, Composite, OrderLine },
            };
        }

        /// <summary>表に対するクエリを図へ足す</summary>
        public QueryDefinition AddQuery(Entity entity, string name)
        {
            var query = new QueryDefinition { EntityId = entity.Id, Name = name };
            Diagram.Queries.Add(query);
            return query;
        }

        private static Guid Pk(Entity entity, string name)
        {
            var column = new Column
            {
                Name = name,
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };
            entity.Columns.Add(column);
            return column.Id;
        }

        private static Guid Fk(Entity entity, string name)
        {
            var column = new Column { Name = name, DataType = "int" };
            entity.Columns.Add(column);
            return column.Id;
        }

        private static Relationship Rel(
            Entity source,
            Entity target,
            RelationshipType type,
            params (Guid Source, Guid Target)[] pairs
        )
        {
            var relationship = new Relationship
            {
                SourceEntityId = source.Id,
                TargetEntityId = target.Id,
                Type = type,
            };
            relationship.ColumnPairs.AddRange(
                pairs.Select(pair => new RelationshipColumnPair(pair.Source, pair.Target))
            );
            return relationship;
        }
    }

    /// <summary>子の表は親参照、親の表は子の一覧を候補に出し、自己参照は両方の端を候補に出し、多対多・複合・辿った先の主キーが 1 列でないものは出さないことを検証する</summary>
    [Fact(DisplayName = "Include の候補は表から直接たどれるナビゲーションだけ")]
    public void IncludeOptions_ListNavigableCandidatesOnly()
    {
        var fixture = new IncludeFixture();
        fixture.AddQuery(fixture.Order, "OrderQ");
        fixture.AddQuery(fixture.Customer, "CustomerQ");
        fixture.AddQuery(fixture.Employee, "EmployeeQ");
        fixture.AddQuery(fixture.Right, "RightQ");
        fixture.AddQuery(fixture.Tag, "TagQ");
        fixture.AddQuery(fixture.Line, "LineQ");
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);

        // Order の子の一覧のうち Line（複合主キー）は、辿った先の主キーが 1 列でないので候補に出さない
        var order = vm.Queries.Single(q => q.Name == "OrderQ");
        order.IncludeOptions.Should().ContainSingle();
        order.IncludeOptions[0].RelationshipId.Should().Be(fixture.CustomerOrder.Id);
        order.IncludeOptions[0].End.Should().Be(QueryIncludeEnd.Parent);
        order
            .IncludeOptions[0]
            .DisplayName.Should()
            .Contain("Customer")
            .And.Contain("FK_Order_Customer");
        order.IncludeOptions[0].IsMissing.Should().BeFalse();
        order.IncludeOptions[0].IsSelected.Should().BeFalse();

        var customer = vm.Queries.Single(q => q.Name == "CustomerQ");
        customer.IncludeOptions.Should().ContainSingle();
        customer.IncludeOptions[0].End.Should().Be(QueryIncludeEnd.Child);
        customer.IncludeOptions[0].DisplayName.Should().Contain("Order");

        var employee = vm.Queries.Single(q => q.Name == "EmployeeQ");
        employee
            .IncludeOptions.Select(option => (option.End, option.DisplayName))
            .Should()
            .Equal(
                (QueryIncludeEnd.Child, string.Format(Ui.QueryDialog_IncludeChildren, "Employee")),
                (QueryIncludeEnd.Parent, string.Format(Ui.QueryDialog_IncludeParent, "Employee"))
            );

        // 複合主キーの表のクエリでも、辿った先（Order）の主キーが 1 列なら親参照は候補に出る
        var line = vm.Queries.Single(q => q.Name == "LineQ");
        line.IncludeOptions.Should().ContainSingle();
        line.IncludeOptions[0].RelationshipId.Should().Be(fixture.OrderLine.Id);
        line.IncludeOptions[0].End.Should().Be(QueryIncludeEnd.Parent);

        // 複合外部キーと多対多は候補に出さない（選択肢が無い欄は空にせず理由を出す）
        vm.Queries.Single(q => q.Name == "RightQ").IncludeOptions.Should().BeEmpty();
        vm.Queries.Single(q => q.Name == "TagQ").IncludeOptions.Should().BeEmpty();
        vm.Queries.Single(q => q.Name == "RightQ").HasNoIncludeOptions.Should().BeTrue();
        vm.Queries.Single(q => q.Name == "TagQ").HasNoIncludeOptions.Should().BeTrue();
        order.HasNoIncludeOptions.Should().BeFalse();
        customer.HasNoIncludeOptions.Should().BeFalse();
        employee.HasNoIncludeOptions.Should().BeFalse();
    }

    /// <summary>読み込んだ Include は選択済みで始まり、ToModel は保存順のあとに新しく選んだものを候補順で足すことを検証する</summary>
    [Fact(DisplayName = "Include は読込で選択済みになり保存順を保って往復する")]
    public void Includes_RoundTripInStoredOrder_NewOnesAppended()
    {
        var fixture = new IncludeFixture();
        var query = fixture.AddQuery(fixture.Order, "OrderQ");

        // Order に親参照の候補をもう 1 つ足し、候補を 2 つにする（Employee → Order）
        var second = new Relationship
        {
            SourceEntityId = fixture.Employee.Id,
            TargetEntityId = fixture.Order.Id,
            Type = RelationshipType.OneToMany,
        };
        second.ColumnPairs.Add(
            new RelationshipColumnPair(
                fixture.Employee.Columns[0].Id,
                fixture.Order.Columns.First(c => c.Name == "TagId").Id
            )
        );
        fixture.Diagram.Relationships.Add(second);
        query.Includes.Add(
            new QueryInclude { RelationshipId = second.Id, End = QueryIncludeEnd.Parent }
        );

        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);
        var item = vm.SelectedQuery!;

        item.IncludeOptions.Should().HaveCount(2);
        item.IncludeOptions.Single(o => o.IsSelected).RelationshipId.Should().Be(second.Id);

        item.IncludeOptions.Single(o => o.RelationshipId == fixture.CustomerOrder.Id).IsSelected =
            true;

        var model = item.ToModel();

        model
            .Includes.Select(i => i.RelationshipId)
            .Should()
            .Equal(second.Id, fixture.CustomerOrder.Id);
        vm.OkCommand.CanExecute(null).Should().BeTrue();
    }

    /// <summary>自己参照の 2 つの端は、同じリレーションでも別々に選べて、選んだ端のまま往復することを検証する</summary>
    /// <param name="stored">保存済みの端</param>
    /// <param name="added">ダイアログで足して選ぶ端</param>
    [Theory(DisplayName = "自己参照の Include は親と子の端を別々に選べる")]
    [InlineData(QueryIncludeEnd.Parent, QueryIncludeEnd.Child)]
    [InlineData(QueryIncludeEnd.Child, QueryIncludeEnd.Parent)]
    public void Includes_SelfReference_SelectsEachEndSeparately(
        QueryIncludeEnd stored,
        QueryIncludeEnd added
    )
    {
        var fixture = new IncludeFixture();
        var query = fixture.AddQuery(fixture.Employee, "EmployeeQ");
        query.Includes.Add(
            new QueryInclude { RelationshipId = fixture.EmployeeManager.Id, End = stored }
        );
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);
        var item = vm.SelectedQuery!;

        item.IncludeOptions.Single(option => option.IsSelected).End.Should().Be(stored);
        item.ToModel().Includes.Select(include => include.End).Should().Equal(stored);

        item.IncludeOptions.Single(option => option.End == added).IsSelected = true;
        item.ToModel().Includes.Select(include => include.End).Should().Equal(stored, added);
        vm.OkCommand.CanExecute(null).Should().BeTrue();

        item.IncludeOptions.Single(option => option.End == stored).IsSelected = false;
        item.ToModel().Includes.Select(include => include.End).Should().Equal(added);
    }

    /// <summary>一覧・単一の簡易 DSL だけ編集でき、それ以外では ToModel が Includes を空にしつつ画面の選択は保つことを検証する</summary>
    [Fact(
        DisplayName = "Include は一覧・単一の簡易 DSL のときだけ編集でき、外れても選択は保たれる"
    )]
    public void IncludeEditable_FollowsShape_AndKeepsSelection()
    {
        var fixture = new IncludeFixture();
        var query = fixture.AddQuery(fixture.Order, "OrderQ");
        query.Includes.Add(
            new QueryInclude
            {
                RelationshipId = fixture.CustomerOrder.Id,
                End = QueryIncludeEnd.Parent,
            }
        );
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);
        var item = vm.SelectedQuery!;

        item.IsIncludeEditable.Should().BeTrue();
        item.Returns = QueryReturnShape.Single;
        item.IsIncludeEditable.Should().BeTrue();

        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        item.Returns = QueryReturnShape.Count;
        item.IsIncludeEditable.Should().BeFalse();
        changed.Should().Contain(nameof(QueryItemViewModel.IsIncludeEditable));
        item.ToModel().Includes.Should().BeEmpty();
        item.IncludeOptions[0].IsSelected.Should().BeTrue();

        item.Returns = QueryReturnShape.Projection;
        item.IsIncludeEditable.Should().BeFalse();

        item.Returns = QueryReturnShape.List;
        item.Implementation = QueryImplementationKind.Sql;
        item.IsIncludeEditable.Should().BeFalse();
        item.Implementation = QueryImplementationKind.Manual;
        item.IsIncludeEditable.Should().BeFalse();
        item.ToModel().Includes.Should().BeEmpty();

        item.Implementation = QueryImplementationKind.Dsl;
        item.IsIncludeEditable.Should().BeTrue();
        item.ToModel().Includes.Should().ContainSingle();
    }

    /// <summary>表を変えると、新しい表の候補で選択なしから作り直されることを検証する</summary>
    [Fact(DisplayName = "表を変えると Include の候補が選択なしで作り直される")]
    public void ChangingEntity_RebuildsIncludeOptionsUnselected()
    {
        var fixture = new IncludeFixture();
        var query = fixture.AddQuery(fixture.Order, "OrderQ");
        query.Includes.Add(
            new QueryInclude
            {
                RelationshipId = fixture.CustomerOrder.Id,
                End = QueryIncludeEnd.Parent,
            }
        );
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);
        var item = vm.SelectedQuery!;
        item.IncludeOptions.Single().IsSelected.Should().BeTrue();

        item.EntityId = fixture.Customer.Id;

        item.IncludeOptions.Should().ContainSingle();
        item.IncludeOptions[0].End.Should().Be(QueryIncludeEnd.Child);
        item.IncludeOptions[0].IsSelected.Should().BeFalse();
        item.IncludeOptions[0].IsMissing.Should().BeFalse();
        item.ToModel().Includes.Should().BeEmpty();
    }

    /// <summary>
    /// 候補に当たらない保存済みの Include（図に無い・ナビゲーションを作らない・端が合わない・辿った先の主キーが 1 列でない・重複）は
    /// 理由を書き分けた欠けた選択肢として残り、クエリ名つきで OK を止め、外すと通ることを検証する
    /// </summary>
    [Fact(DisplayName = "候補に当たらない Include は理由つきの欠けた選択肢になり OK を止める")]
    public void MissingInclude_BlocksOk_UntilUnchecked()
    {
        var fixture = new IncludeFixture();
        var query = fixture.AddQuery(fixture.Order, "OrderQ");
        query.Includes.AddRange([
            new QueryInclude { RelationshipId = Guid.NewGuid(), End = QueryIncludeEnd.Parent },
            new QueryInclude { RelationshipId = fixture.OrderTag.Id, End = QueryIncludeEnd.Child },
            new QueryInclude
            {
                RelationshipId = fixture.CustomerOrder.Id,
                End = QueryIncludeEnd.Child,
            },
            new QueryInclude { RelationshipId = fixture.OrderLine.Id, End = QueryIncludeEnd.Child },
            new QueryInclude
            {
                RelationshipId = fixture.CustomerOrder.Id,
                End = QueryIncludeEnd.Parent,
            },
            new QueryInclude
            {
                RelationshipId = fixture.CustomerOrder.Id,
                End = QueryIncludeEnd.Parent,
            },
        ]);
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram);
        var item = vm.SelectedQuery!;

        // 候補は Customer の親参照の 1 件（保存済みの 5 件目で選択済み）で、ほかの 5 件は欠けた選択肢
        item.IncludeOptions.Should().HaveCount(6);
        item.IncludeOptions.Single(o => !o.IsMissing).StoredIndex.Should().Be(4);
        var missing = item.IncludeOptions.Where(o => o.IsMissing).ToList();
        missing.Should().OnlyContain(o => o.IsSelected);
        missing
            .Select(o => (o.StoredIndex, o.DisplayName))
            .Should()
            .Equal(
                (0, Ui.QueryDialog_IncludeMissingUnknown),
                (1, string.Format(Ui.QueryDialog_IncludeNotNavigable, "Tag → Order")),
                (2, string.Format(Ui.QueryDialog_IncludeEndMismatch, "Customer → Order")),
                (3, string.Format(Ui.QueryDialog_IncludeRelatedKeyNotSingle, "Order → Line")),
                (5, string.Format(Ui.QueryDialog_IncludeDuplicate, "Customer → Order"))
            );
        vm.OkCommand.CanExecute(null).Should().BeFalse();
        vm.StatusMessage.Should().Contain("OrderQ");

        // 選択を残したままの ToModel は欠けた Include も書く（OK は止まっている）
        item.ToModel().Includes.Should().HaveCount(6);

        foreach (var option in missing)
        {
            option.IsSelected = false;
        }

        vm.OkCommand.CanExecute(null).Should().BeTrue();
        vm.StatusMessage.Should().BeEmpty();
        item.ToModel().Includes.Should().ContainSingle();
    }

    // ===== 操作の列（一覧の並び） =====

    /// <summary>行 Id（<see cref="QueryDialogOperationRows"/>）</summary>
    public static TheoryData<string> OperationRowIds => QueryDialogOperationRows.RowIds;

    /// <summary>
    /// 操作の列の行ごとに、エンティティの選択肢が表の名前の順に並び、一覧の表示の順（<see cref="QueryDefinitionDialogViewModel.QueryListOrder"/>）が
    /// 表ごとに続けて並んで同じ表の中は一覧の並びを保ち、OK で書き戻す並びが一覧（<see cref="QueryDefinitionDialogViewModel.Queries"/>）の並びのままであることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 共通の表明（開いた直後とどの操作の後も）：同じ表のクエリは表示の順で続けて並び、同じ表の中の表示の順は一覧の位置の順。
    /// 上へ・下への実行可否が操作で変わったら、そのコマンドが変わったことを知らせている。
    /// 最後に、選択肢・表示の順・書き戻す並びを行の値と比べる。
    /// </para>
    /// <para>
    /// 実行可否の通知は VM の行で見る。実ウィンドウでは、表の変更がグループの入れ直しで選択を一度外し、
    /// 選択の復元が通知を出すので、<see cref="QueryDefinitionDialogViewModel.Revalidate"/> の通知を外しても緑のまま残る。
    /// </para>
    /// <para>
    /// 表示の順は、一覧を逆にしてから安定に並べて求める（比較器が同じ表の 2 つのクエリを等しいとみなすと、逆の並びが残って赤になる）。
    /// 比較器の一覧の位置の段を外すと、行 <c>open-groups-in-table-name-order</c>・<c>entity-change-joins-group-at-list-position</c> が赤になる。
    /// 表示の並べ替えを <see cref="QueryDefinitionDialogViewModel.Queries"/> へ書き戻すと、書き戻す並びが赤になる。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "クエリ一覧は表の名前の順に表示し、書き戻す並びは一覧の並びのまま")]
    [MemberData(nameof(OperationRowIds))]
    public void Operations_KeepListOrderAndResult(string id)
    {
        var row = QueryDialogOperationRows.Rows[id];
        var fixture = new QueryDialogOperationRows.Fixture(row);
        var vm = new QueryDefinitionDialogViewModel(fixture.Diagram, new SqlServerProvider());

        AssertListInvariants(vm, "開いた直後");
        var upNotified = false;
        var downNotified = false;
        vm.MoveQueryUpCommand.CanExecuteChanged += (_, _) => upNotified = true;
        vm.MoveQueryDownCommand.CanExecuteChanged += (_, _) => downNotified = true;
        var editingSeen = new List<QueryItemViewModel?>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QueryDefinitionDialogViewModel.EditingQuery))
            {
                editingSeen.Add(vm.EditingQuery);
            }
        };
        AssertDraftInvariants(vm, "開いた直後", fixture);

        foreach (var op in row.Ops)
        {
            var (canUp, canDown) = (
                vm.MoveQueryUpCommand.CanExecute(null),
                vm.MoveQueryDownCommand.CanExecute(null)
            );
            (upNotified, downNotified) = (false, false);
            var editingBefore = vm.EditingQuery;
            editingSeen.Clear();
            op.Apply(vm, fixture);
            AssertListInvariants(vm, op.ToString());
            AssertDraftInvariants(vm, op.ToString(), fixture);
            QueryDialogOperationRows.AssertRowMoves(vm.EditingQuery, op.ToString());

            // 右ペインの対象は、変わったときだけ知らせ、変わらない操作（作成中のクエリが一覧へ入るときを含む）では途中で null にならない
            if (ReferenceEquals(vm.EditingQuery, editingBefore))
            {
                editingSeen.Should().BeEmpty($"{op}：右ペインの対象が変わらないなら知らせない");
            }
            else
            {
                editingSeen.Should().NotBeEmpty($"{op}：右ペインの対象が変わったら知らせる");
                editingSeen[^1].Should().BeSameAs(vm.EditingQuery, $"{op}：最後の通知は今の対象");
            }

            // 上へ・下への実行可否が変わったら、変わったことを知らせている（ボタンの押せる・押せないが追従する）
            if (vm.MoveQueryUpCommand.CanExecute(null) != canUp)
            {
                upNotified.Should().BeTrue($"{op}：上へが押せるかが変わったら知らせる");
            }

            if (vm.MoveQueryDownCommand.CanExecute(null) != canDown)
            {
                downNotified.Should().BeTrue($"{op}：下へが押せるかが変わったら知らせる");
            }
        }

        vm.Entities.Select(choice => choice.TableName).Should().Equal(row.Entities);
        DisplayOrder(vm)
            .Select(query => $"{fixture.LabelOf(query.EntityId)}/{query.Name}")
            .Should()
            .Equal(row.Display);

        if (row.Result is null)
        {
            vm.Result.Should().BeNull();
        }
        else
        {
            vm.Result.Should().NotBeNull("OK で確定する行");
            vm.Result!.Select(query => query.Name).Should().Equal(row.Result);
            vm.Result.Select(query => query.Id)
                .Should()
                .Equal(vm.Queries.Select(query => query.Id), "書き戻す並びは一覧の並び");
        }
    }

    /// <summary>一覧の表示の順（一覧を逆にしてから比較器で安定に並べる＝比較器が等しいとみなした組は逆の並びで残る）</summary>
    private static List<QueryItemViewModel> DisplayOrder(QueryDefinitionDialogViewModel vm) =>
        vm
            .Queries.Reverse()
            .Cast<object>()
            .Order(Comparer<object>.Create(vm.QueryListOrder.Compare))
            .Cast<QueryItemViewModel>()
            .ToList();

    /// <summary>作成中のクエリと右ペインの対象・追加・削除・上へ・下への実行可否の関係を表明する</summary>
    /// <remarks>
    /// <para>
    /// 作成中のクエリは一覧に無く、ある間は一覧の選択が無い（上へ・下へは押せない）。右ペインの対象は作成中 ?? 選択。
    /// 追加は図に表があるときだけ、削除は選択か作成中のクエリがあるときだけ押せる。
    /// </para>
    /// </remarks>
    private static void AssertDraftInvariants(
        QueryDefinitionDialogViewModel vm,
        string step,
        QueryDialogOperationRows.Fixture fixture
    )
    {
        vm.EditingQuery.Should()
            .BeSameAs(vm.DraftQuery ?? vm.SelectedQuery, $"{step}：右ペインの対象");
        vm.AddQueryCommand.CanExecute(null)
            .Should()
            .Be(fixture.Diagram.Entities.Count > 0, $"{step}：追加を押せるか");
        vm.RemoveQueryCommand.CanExecute(null)
            .Should()
            .Be(
                vm.SelectedQuery is not null || vm.DraftQuery is not null,
                $"{step}：削除を押せるか"
            );

        if (vm.DraftQuery is not null)
        {
            vm.Queries.Should().NotContain(vm.DraftQuery, $"{step}：作成中のクエリは一覧に無い");
            vm.SelectedQuery.Should().BeNull($"{step}：作成中のクエリがある間は一覧の選択が無い");
            vm.MoveQueryUpCommand.CanExecute(null)
                .Should()
                .BeFalse($"{step}：作成中は上へを押せない");
            vm.MoveQueryDownCommand.CanExecute(null)
                .Should()
                .BeFalse($"{step}：作成中は下へを押せない");
        }
    }

    /// <summary>表示の順で、同じ表のクエリが続けて並び、同じ表の中は一覧の位置の順であることを表明する</summary>
    private static void AssertListInvariants(QueryDefinitionDialogViewModel vm, string step)
    {
        var display = DisplayOrder(vm);
        var closed = new HashSet<Guid>();

        for (var index = 0; index < display.Count; index++)
        {
            var entityId = display[index].EntityId;

            if (index > 0 && display[index - 1].EntityId != entityId)
            {
                closed.Add(display[index - 1].EntityId);
            }

            closed.Should().NotContain(entityId, $"{step}：同じ表のクエリは続けて並ぶ");
        }

        foreach (var group in display.GroupBy(query => query.EntityId))
        {
            group
                .Select(query => vm.Queries.IndexOf(query))
                .Should()
                .BeInAscendingOrder($"{step}：同じ表の中は一覧の並び");
        }
    }
}
