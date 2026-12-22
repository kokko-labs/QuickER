using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using CSharpText = QuickER.CodeGen.CSharp.Resources.Strings;
using Ui = QuickER.CodeGen.UI.Resources.Strings;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>型を入力する欄</summary>
internal enum QueryTypeField
{
    /// <summary>スカラーの戻り値の型</summary>
    Scalar,

    /// <summary>射影のフィールドの型</summary>
    ProjectionField,

    /// <summary>パラメータの型</summary>
    Parameter,

    /// <summary>パラメータの省略の印（「null・空なら外す」を使えない型）</summary>
    Omission,
}

/// <summary>使えない型・型に合わない省略の印の表示の行</summary>
/// <param name="Arrange">
/// 開く前のクエリ（表 Order の <see cref="QueryDialogTypeProblemRows.QueryName"/>）を書き換える（2 つめの引数は型を借りる int の列の Id）
/// </param>
/// <param name="Shown">理由を表示する欄（null はどの欄にも出さない）</param>
/// <param name="Switch">開いた後の操作（null は何もしない）</param>
/// <param name="WithProvider">図の方言を解決できるか</param>
/// <param name="CanOk">確定できるか</param>
/// <param name="AlsoShown">理由を一緒に表示する、もう 1 つの欄（フッタは <paramref name="Shown"/> だけを名指しする）</param>
internal sealed record QueryTypeProblemRow(
    Action<QueryDefinition, Guid> Arrange,
    QueryTypeField? Shown,
    Action<QueryItemViewModel>? Switch = null,
    bool WithProvider = true,
    bool CanOk = true,
    QueryTypeField? AlsoShown = null
)
{
    /// <summary>理由を表示する欄の全部</summary>
    public IReadOnlyList<QueryTypeField> AllShown =>
        [.. new[] { Shown, AlsoShown }.OfType<QueryTypeField>()];
}

/// <summary>使えない型の表示の行の表（VM のテストと実ウィンドウのテストが同じ行を流す）</summary>
/// <remarks>
/// 使えない型は、欄を表示していて、列から型を借りていないときだけ知らせる。「null・空なら外す」の印は、簡易 DSL のときに、
/// 型トークンか借りた列の C# の型が文字列でなければ知らせる。期待は行に値で書き、VM の表示の印から作らない。
/// </remarks>
internal static class QueryDialogTypeProblemRows
{
    /// <summary>使えない型として欄に入れる綴り（SQL Server の図では、代わりに int32 を勧める）</summary>
    public const string UnusableToken = "int";

    /// <summary>クエリの名前（フッタの文が最小の幅のウィンドウで折り返す長さ）</summary>
    public const string QueryName =
        "SearchOrdersByCustomerAndDeliveryWindowAndWarehouseAndPriorityAndStatus";

    /// <summary>クエリの表の、型を借りる文字列の列</summary>
    private static readonly Guid MemoColumnId = Guid.NewGuid();

    /// <summary>ほかの表の、型を借りる文字列でない列</summary>
    private static readonly Guid OtherTableColumnId = Guid.NewGuid();

    /// <summary>行の表（Id → 行）</summary>
    public static IReadOnlyDictionary<string, QueryTypeProblemRow> Rows { get; } =
        new Dictionary<string, QueryTypeProblemRow>
        {
            ["parameter-shows"] = new(
                (query, _) => AddParameter(query, UnusableToken),
                QueryTypeField.Parameter
            ),
            ["parameter-corrected-clears"] = new(
                (query, _) => AddParameter(query, UnusableToken),
                null,
                vm => vm.Parameters[0].Type = "int32"
            ),
            ["parameter-mistyped-later-shows"] = new(
                (query, _) => AddParameter(query, "int32"),
                QueryTypeField.Parameter,
                vm => vm.Parameters[0].Type = UnusableToken
            ),
            // 借りている間の型の欄は列の DB の型（int）を見せるだけで、型トークンではない
            ["parameter-borrowed-hides"] = new(
                (query, columnId) => AddParameter(query, null, columnId),
                null
            ),
            ["parameter-borrowing-later-clears"] = new(
                (query, columnId) =>
                {
                    AddParameter(query, UnusableToken);
                    query.Parameters.Add(
                        new QueryParameter { Name = "q", SourceColumnId = columnId }
                    );
                },
                null,
                vm => vm.Parameters[0].SourceColumnId = vm.Parameters[1].SourceColumnId
            ),
            ["parameter-without-dialect-hides"] = new(
                (query, _) => AddParameter(query, UnusableToken),
                null,
                WithProvider: false
            ),
            ["projection-shows"] = new(
                (query, _) => AddField(query, UnusableToken),
                QueryTypeField.ProjectionField
            ),
            ["projection-borrowed-hides"] = new(
                (query, columnId) => AddField(query, null, columnId),
                null
            ),
            ["projection-not-shown-hides"] = new(
                (query, _) => AddField(query, UnusableToken),
                null,
                vm => vm.Returns = QueryReturnShape.List
            ),
            ["scalar-shows"] = new(
                (query, _) => MakeScalar(query, UnusableToken),
                QueryTypeField.Scalar
            ),
            ["scalar-mistyped-later-shows"] = new(
                (query, _) => MakeScalar(query, "int32"),
                QueryTypeField.Scalar,
                vm => vm.ScalarType = UnusableToken
            ),
            ["scalar-not-shown-hides"] = new(
                (query, _) => MakeScalar(query, UnusableToken),
                null,
                vm => vm.Returns = QueryReturnShape.List
            ),
            // 空欄は保存の前の規則が知らせて確定を止めるので、欄の下では重ねない
            ["scalar-blank-blocks-instead"] = new(
                (query, _) => MakeScalar(query, "int32"),
                null,
                vm => vm.ScalarType = " ",
                CanOk: false
            ),
            ["omission-token-not-string-shows"] = new(
                (query, _) => AddOmittable(query, "int32"),
                QueryTypeField.Omission
            ),
            ["omission-token-string-hides"] = new(
                (query, _) => AddOmittable(query, "string(50)"),
                null
            ),
            ["omission-borrowed-not-string-shows"] = new(
                (query, columnId) => AddOmittable(query, null, columnId),
                QueryTypeField.Omission
            ),
            ["omission-borrowed-string-hides"] = new(
                (query, _) => AddOmittable(query, null, MemoColumnId),
                null
            ),
            ["omission-borrowed-from-other-table-shows"] = new(
                (query, _) => AddOmittable(query, null, OtherTableColumnId),
                QueryTypeField.Omission
            ),
            ["omission-token-changed-later-shows"] = new(
                (query, _) => AddOmittable(query, "string"),
                QueryTypeField.Omission,
                vm => vm.Parameters[0].Type = "int32"
            ),
            ["omission-token-corrected-clears"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                vm => vm.Parameters[0].Type = "ansistring"
            ),
            ["omission-borrowing-later-shows"] = new(
                (query, _) => AddOmittable(query, "string"),
                QueryTypeField.Omission,
                vm => vm.Parameters[0].SourceColumnId = OtherTableColumnId
            ),
            ["omission-borrowing-string-later-clears"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                vm => vm.Parameters[0].SourceColumnId = MemoColumnId
            ),
            ["omission-chosen-later-shows"] = new(
                (query, _) => AddOmittable(query, "int32", omission: QueryParameterOmission.Never),
                QueryTypeField.Omission,
                vm => vm.Parameters[0].OmitWhen = QueryParameterOmission.WhenNullOrEmpty
            ),
            ["omission-only-null-later-clears"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                vm => vm.Parameters[0].OmitWhen = QueryParameterOmission.WhenNull
            ),
            // 印の欄は簡易 DSL のときだけ出て、隠れた印は書き出さない
            ["omission-not-shown-hides"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                vm => vm.ImplementationManual = true
            ),
            ["omission-shown-again-shows"] = new(
                (query, _) => AddOmittable(query, "int32"),
                QueryTypeField.Omission,
                vm =>
                {
                    vm.ImplementationManual = true;
                    vm.ImplementationDsl = true;
                }
            ),
            // 使えない型は型の欄だけが知らせる（C# の型が決まらないので、印には重ねない）
            ["omission-unusable-type-shows-only-type"] = new(
                (query, _) => AddOmittable(query, UnusableToken),
                QueryTypeField.Parameter
            ),
            // 使えない型は生成の全体を止めるので、並びが後でもフッタが先に名指しする
            ["omission-footer-names-unusable-type-first"] = new(
                (query, _) =>
                {
                    AddOmittable(query, "int32");
                    query.Parameters[0].Name = "first";
                    query.Condition = "CustomerId = @first AND CustomerId = @p";
                    AddParameter(query, UnusableToken);
                },
                QueryTypeField.Parameter,
                AlsoShown: QueryTypeField.Omission
            ),
            // リストの印は保存の前の規則が知らせて確定を止めるので、欄の下では重ねない
            ["omission-list-blocks-instead"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                vm => vm.Parameters[0].IsList = true,
                CanOk: false
            ),
            ["omission-without-dialect-hides"] = new(
                (query, _) => AddOmittable(query, "int32"),
                null,
                WithProvider: false
            ),
            ["omission-borrowed-without-dialect-hides"] = new(
                (query, columnId) => AddOmittable(query, null, columnId),
                null,
                WithProvider: false
            ),
        };

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids => [.. Rows.Keys];

    /// <summary>欄の下に出す理由</summary>
    /// <param name="shown">理由を表示する欄</param>
    public static string ExpectedReason(QueryTypeField shown) =>
        shown == QueryTypeField.Omission
            ? string.Format(
                Ui.QueryDialog_ParamEmptyOmissionUnusable,
                "int",
                Ui.QueryDialog_ParamOmitWhenNullOrEmpty,
                Ui.QueryDialog_ParamOmitWhenNull
            )
            : string.Format(
                CSharpText.CodeGen_Query_TypeTokenUnusableWithAlternative,
                UnusableToken,
                "SQL Server",
                "int32"
            );

    /// <summary>フッタに出す文（どの欄にも理由が無ければ空）</summary>
    /// <param name="shown">理由を表示する欄</param>
    public static string ExpectedStatus(QueryTypeField? shown) =>
        shown switch
        {
            null => string.Empty,
            QueryTypeField.Scalar => string.Format(
                Ui.QueryDialog_Status_ScalarTypeUnusable,
                QueryName
            ),
            QueryTypeField.Omission => string.Format(
                Ui.QueryDialog_Status_EmptyOmissionUnusable,
                QueryName,
                "p",
                Ui.QueryDialog_ParamOmitWhenNullOrEmpty
            ),
            _ => string.Format(Ui.QueryDialog_Status_TypeUnusable, QueryName, "p"),
        };

    /// <summary>行のクエリを開いたダイアログの ViewModel（開いた後の操作は済んでいない）</summary>
    /// <param name="row">行</param>
    public static QueryDefinitionDialogViewModel Open(QueryTypeProblemRow row)
    {
        var entity = new Entity { TableName = "Order" };
        var column = new Column
        {
            Name = "CustomerId",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        entity.Columns.Add(column);
        entity.Columns.Add(
            new Column
            {
                Id = MemoColumnId,
                Name = "Memo",
                DataType = "nvarchar(50)",
            }
        );
        var other = new Entity { TableName = "Shipment" };
        other.Columns.Add(
            new Column
            {
                Id = OtherTableColumnId,
                Name = "ShipmentId",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        var query = new QueryDefinition
        {
            EntityId = entity.Id,
            Name = QueryName,
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Manual,
        };
        row.Arrange(query, column.Id);
        IDatabaseProvider? provider = row.WithProvider ? new SqlServerProvider() : null;

        return new QueryDefinitionDialogViewModel(
            new ErDiagram { Entities = { entity, other }, Queries = { query } },
            provider
        );
    }

    private static void AddParameter(QueryDefinition query, string? type, Guid? columnId = null) =>
        query.Parameters.Add(
            new QueryParameter
            {
                Name = "p",
                Type = type,
                SourceColumnId = columnId,
            }
        );

    /// <summary>簡易 DSL の条件で使う、省略の印の付いたパラメータを足す</summary>
    private static void AddOmittable(
        QueryDefinition query,
        string? type,
        Guid? columnId = null,
        QueryParameterOmission omission = QueryParameterOmission.WhenNullOrEmpty
    )
    {
        query.Implementation = QueryImplementationKind.Dsl;
        query.Condition = "CustomerId = @p";
        AddParameter(query, type, columnId);
        query.Parameters[0].OmitWhen = omission;
    }

    private static void AddField(QueryDefinition query, string? type, Guid? columnId = null)
    {
        query.Returns = QueryReturnShape.Projection;
        query.ResultTypeName = "OrderRow";
        query.Fields.Add(
            new ProjectionField
            {
                Name = "p",
                Type = type,
                SourceColumnId = columnId,
            }
        );
    }

    private static void MakeScalar(QueryDefinition query, string type)
    {
        query.Returns = QueryReturnShape.Scalar;
        query.ScalarType = type;
    }
}
