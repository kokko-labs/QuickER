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
}

/// <summary>使えない型の表示の行</summary>
/// <param name="Arrange">開く前のクエリ（表 Order の <see cref="QueryDialogTypeProblemRows.QueryName"/>）を書き換える（2 つめの引数は型を借りる列の Id）</param>
/// <param name="Shown">理由を表示する欄（null はどの欄にも出さない）</param>
/// <param name="Switch">開いた後の操作（null は何もしない）</param>
/// <param name="WithProvider">図の方言を解決できるか</param>
/// <param name="CanOk">確定できるか</param>
internal sealed record QueryTypeProblemRow(
    Action<QueryDefinition, Guid> Arrange,
    QueryTypeField? Shown,
    Action<QueryItemViewModel>? Switch = null,
    bool WithProvider = true,
    bool CanOk = true
);

/// <summary>使えない型の表示の行の表（VM のテストと実ウィンドウのテストが同じ行を流す）</summary>
/// <remarks>
/// 使えない型は、欄を表示していて、列から型を借りていないときだけ知らせる。期待は行に値で書き、VM の表示の印から作らない。
/// </remarks>
internal static class QueryDialogTypeProblemRows
{
    /// <summary>使えない型として欄に入れる綴り（SQL Server の図では、代わりに int32 を勧める）</summary>
    public const string UnusableToken = "int";

    /// <summary>クエリの名前（フッタの文が最小の幅のウィンドウで折り返す長さ）</summary>
    public const string QueryName =
        "SearchOrdersByCustomerAndDeliveryWindowAndWarehouseAndPriorityAndStatus";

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
        };

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids => [.. Rows.Keys];

    /// <summary>欄の下に出す理由</summary>
    public static string ExpectedReason =>
        string.Format(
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
            new ErDiagram { Entities = { entity }, Queries = { query } },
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
