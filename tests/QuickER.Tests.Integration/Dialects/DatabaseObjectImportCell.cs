using QuickER.Model;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>物の形 1 つの、方言 1 つでの答え</summary>
/// <param name="Reason">出ない理由か、方言がその形を作れない理由（出るなら <c>null</c>）</param>
/// <param name="Statements">持ち主が流す文（1 つずつ流す。方言がその形を作れないなら空）</param>
/// <param name="Expected">表の名前（図での名前）→ その表に出る物の全部（並びまで比べる）</param>
internal sealed record DatabaseObjectImportCell(
    string? Reason,
    IReadOnlyList<string> Statements,
    IReadOnlyDictionary<string, DatabaseObject[]> Expected
)
{
    /// <summary>持ち主の文の後に、管理者が流す文（ほかのスキーマの物・持ち主に作れない物）</summary>
    public IReadOnlyList<string> AdminStatements { get; init; } = [];

    /// <summary>出る</summary>
    /// <param name="table">表の名前（図での名前）</param>
    /// <param name="objects">その表に出る物の全部</param>
    /// <param name="statements">持ち主が流す文</param>
    public static DatabaseObjectImportCell Shows(
        string table,
        DatabaseObject[] objects,
        params string[] statements
    ) => new(null, statements, new Dictionary<string, DatabaseObject[]> { [table] = objects });

    /// <summary>形は作れるが、出ない（表にほかの物があれば、それだけが出る）</summary>
    /// <param name="reason">出ない理由</param>
    /// <param name="table">表の名前（図での名前）</param>
    /// <param name="objects">その表に出るほかの物</param>
    /// <param name="statements">持ち主が流す文</param>
    public static DatabaseObjectImportCell Hides(
        string reason,
        string table,
        DatabaseObject[] objects,
        params string[] statements
    ) => new(reason, statements, new Dictionary<string, DatabaseObject[]> { [table] = objects });

    /// <summary>方言がその形を作れない</summary>
    /// <param name="reason">作れない理由</param>
    public static DatabaseObjectImportCell Never(string reason) =>
        new(reason, [], new Dictionary<string, DatabaseObject[]>());
}

/// <summary>物の形 1 つと、5 方言の答え</summary>
/// <param name="Id">行の Id</param>
/// <param name="What">形</param>
/// <param name="SqlServer">SQL Server の答え</param>
/// <param name="PostgreSql">PostgreSQL の答え</param>
/// <param name="MySql">MySQL の答え</param>
/// <param name="Oracle">Oracle の答え</param>
/// <param name="Sqlite">SQLite の答え</param>
internal sealed record DatabaseObjectImportRow(
    string Id,
    string What,
    DatabaseObjectImportCell SqlServer,
    DatabaseObjectImportCell PostgreSql,
    DatabaseObjectImportCell MySql,
    DatabaseObjectImportCell Oracle,
    DatabaseObjectImportCell Sqlite
);
