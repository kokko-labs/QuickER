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

    /// <summary>名前で挙げた表の、データベースにだけある物を引く（同期の計画の文が変える表を、画面に出すため）</summary>
    /// <param name="imported">取込の結果（読めなかったときは <c>null</c>）</param>
    /// <param name="tableNames">表の名前（図の名前か、図に無い表の DB の名前）</param>
    /// <param name="diagramTables">図の表</param>
    /// <param name="databaseTables">取り込んだ DB の表</param>
    /// <param name="defaultSchema">既定のスキーマ（名前を宣言しない方言は <c>null</c>）</param>
    /// <returns>
    /// 物のある表だけを、名前の並びの順に重ねずに並べたもの。物を読めず、DB に在る表を 1 つでも挙げたときは <c>null</c>
    /// （在る表を挙げていなければ、読めなくても空）
    /// </returns>
    /// <remarks>
    /// <para>
    /// 計画の文が持つ名前は、図の綴りか DB の綴りのそのまま。綴りまで同じ DB の表を引き、無ければ綴りまで同じ図の表と組になった
    /// DB の表を引く。大文字小文字を畳んで引くと、<c>Dup</c> と <c>dup</c> を両方持つ DB で、<c>dup</c> だけを変える同期に
    /// <c>Dup</c> の物を出す。
    /// </para>
    /// <para>
    /// 図にあって DB に相手の無い名前（足す表）と、止まった同期が先に消した表の名前からは、何も引かない。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<SchemaTableObjects>? ForTableNames(
        IReadOnlyList<SchemaTableObjects>? imported,
        IEnumerable<string> tableNames,
        IReadOnlyList<Entity> diagramTables,
        IReadOnlyList<Entity> databaseTables,
        string? defaultSchema
    )
    {
        var byDiagram = DefaultSchemaTables
            .Match(diagramTables, databaseTables, defaultSchema)
            .ToDictionary<(Entity Diagram, Entity Database), Entity, Entity>(
                pair => pair.Diagram,
                pair => pair.Database,
                ReferenceEqualityComparer.Instance
            );
        var inDiagram = LookupOf(diagramTables);
        var inDatabase = LookupOf(databaseTables);
        List<Entity> tables =
        [
            .. tableNames
                .Select(Find)
                .OfType<Entity>()
                .Distinct<Entity>(ReferenceEqualityComparer.Instance),
        ];

        if (imported is null)
        {
            return tables.Count == 0 ? [] : null;
        }

        return
        [
            .. tables
                .Select(table =>
                    imported.FirstOrDefault(item => ReferenceEquals(item.Table, table))
                )
                .OfType<SchemaTableObjects>(),
        ];

        static NameLookup<Entity> LookupOf(IReadOnlyList<Entity> tables) =>
            new(tables, table => SchemaNames.ToStoredForm(table.TableName));

        Entity? Find(string tableName)
        {
            var stored = SchemaNames.ToStoredForm(tableName);

            if (inDatabase.TryGetExact(stored, out var exact))
            {
                return exact;
            }

            return inDiagram.TryGetExact(stored, out var diagram)
                ? byDiagram.GetValueOrDefault(diagram)
                : null;
        }
    }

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
