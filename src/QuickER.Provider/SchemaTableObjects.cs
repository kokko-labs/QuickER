using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>取り込んだ表 1 つの、データベースにだけある物</summary>
/// <param name="Table">取り込んだ表</param>
/// <param name="Objects">物の一覧（並べる順。空にはならない）</param>
/// <remarks>
/// 表を名前や Id でなく取り込んだ <see cref="Entity"/> そのもので指す。DB 取込のマージは同じインスタンスの Id を図の側の Id へ書き換えるので、
/// 名前や先に読んだ Id で指すと、マージの後に相手を失う。
/// </remarks>
public sealed record SchemaTableObjects(Entity Table, IReadOnlyList<DatabaseObject> Objects);

/// <summary>取込の結果の「データベースにだけある物」を、図の側の Id で引く形へ直す</summary>
public static class SchemaDatabaseObjects
{
    /// <summary>DB 取込の結果を、マージの後の表の Id で引く形へ直す（マージの後に呼ぶ）</summary>
    /// <param name="imported">取込の結果（読めなかったときは <c>null</c>）</param>
    /// <param name="dbms">読み取った DBMS の名前</param>
    /// <param name="tableSchema">取込に渡した、図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    /// <param name="readAt">読み取った日時</param>
    /// <returns>表の Id → 一覧（読めなかったときは <c>null</c>）</returns>
    public static IReadOnlyDictionary<Guid, TableDatabaseObjects>? ForImportedTables(
        IReadOnlyList<SchemaTableObjects>? imported,
        string dbms,
        string? tableSchema,
        DateTimeOffset readAt
    ) =>
        imported is null
            ? null
            : ByDiagramId(
                imported,
                imported.Select(item => (item.Table, item.Table)),
                dbms,
                tableSchema,
                readAt
            );

    /// <summary>DB の取り直しの結果を、図の表の Id で引く形へ直す（図に相手の無い表の分は捨てる）</summary>
    /// <param name="imported">取込の結果（読めなかったときは <c>null</c>）</param>
    /// <param name="diagramTables">図の表</param>
    /// <param name="databaseTables">取り直した DB の表</param>
    /// <param name="defaultSchema">既定のスキーマ（名前を宣言しない方言は <c>null</c>）</param>
    /// <param name="dbms">読み取った DBMS の名前</param>
    /// <param name="tableSchema">取込に渡した、図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    /// <param name="readAt">読み取った日時</param>
    /// <returns>表の Id → 一覧（読めなかったときは <c>null</c>）</returns>
    public static IReadOnlyDictionary<Guid, TableDatabaseObjects>? ForDiagramTables(
        IReadOnlyList<SchemaTableObjects>? imported,
        IReadOnlyList<Entity> diagramTables,
        IReadOnlyList<Entity> databaseTables,
        string? defaultSchema,
        string dbms,
        string? tableSchema,
        DateTimeOffset readAt
    ) =>
        imported is null
            ? null
            : ByDiagramId(
                imported,
                DefaultSchemaTables.Match(diagramTables, databaseTables, defaultSchema),
                dbms,
                tableSchema,
                readAt
            );

    /// <summary>図の側の Id へ直す（2 つの入口が共有する 1 か所）</summary>
    private static Dictionary<Guid, TableDatabaseObjects> ByDiagramId(
        IReadOnlyList<SchemaTableObjects> imported,
        IEnumerable<(Entity Diagram, Entity Database)> pairs,
        string dbms,
        string? tableSchema,
        DateTimeOffset readAt
    )
    {
        var objects = imported.ToDictionary<
            SchemaTableObjects,
            Entity,
            IReadOnlyList<DatabaseObject>
        >(item => item.Table, item => item.Objects, ReferenceEqualityComparer.Instance);
        // 秒より下は比べる意味が無く、図のファイルを読みにくくするだけなので落とす
        var utc = readAt.ToUniversalTime();
        var seconds = new DateTimeOffset(
            utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond,
            TimeSpan.Zero
        );
        var usedSchema = DefaultTableSchemas.Resolve(dbms, tableSchema);
        var result = new Dictionary<Guid, TableDatabaseObjects>();

        foreach (var (diagram, database) in pairs)
        {
            if (objects.TryGetValue(database, out var list))
            {
                result[diagram.Id] = new TableDatabaseObjects
                {
                    ReadAt = seconds,
                    Dbms = dbms,
                    TableSchema = SchemaQualifiedName.IsQualified(diagram.TableName)
                        ? null
                        : usedSchema,
                    Objects = list,
                };
            }
        }

        return result;
    }
}
