using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>DB が図と同じときに、DB の取り直しが図を変えないかを確かめる</summary>
/// <remarks>
/// <para>
/// 図と同じ中身の DB を取り込んだ結果を <see cref="Imported"/> が組み、製品のマージ（<see cref="DiagramMergeReconciler"/>）に掛けて、
/// マージの後の図を前の図と面ごとに比べる。DB が運べない面（多対多・列ペアの無い線・論理の制約・印・方言によっては説明と制約名）が
/// 消えたり変わったりすれば、利用者が図に書いたものを取り直しが黙って捨てている。
/// </para>
/// <para>
/// 取込の結果は、製品の取込やマージの関数から作らず、方言が持てない面の宣言（<see cref="Dialect"/>）から手で組む。
/// 宣言が実際の取込と合うことは、SQLite の実ファイルで確かめる（<see cref="FormatSameDatabaseTests"/>）。
/// </para>
/// </remarks>
internal static class FormatSameDatabase
{
    /// <summary>方言が DB に持てる面の宣言</summary>
    /// <param name="Name">方言名</param>
    /// <param name="DefaultSchema">DB の取込が表の名前から省くスキーマ（省かない方言は null）</param>
    /// <param name="KeepsDescriptions">表と列の説明を DB が持つか</param>
    /// <param name="KeepsForeignKeyNames">外部キーに付けた名前を DB の取込が返すか（返さない方言は、取込が組んだ名前を付ける）</param>
    /// <param name="KeepsUniqueNames">一意制約の名前を DB の取込が返すか</param>
    /// <param name="UppercasesTypes">列の型を大文字で返すか</param>
    /// <param name="OnDelete">DB が持てる ON DELETE の動き（ほかは NO ACTION で返る）</param>
    /// <param name="OnUpdate">DB が持てる ON UPDATE の動き（ほかは NO ACTION で返る）</param>
    public sealed record Dialect(
        string Name,
        string? DefaultSchema,
        bool KeepsDescriptions,
        bool KeepsForeignKeyNames,
        bool KeepsUniqueNames,
        bool UppercasesTypes,
        IReadOnlySet<ForeignKeyReferentialAction> OnDelete,
        IReadOnlySet<ForeignKeyReferentialAction> OnUpdate
    );

    private static readonly IReadOnlySet<ForeignKeyReferentialAction> AllActions =
        Enum.GetValues<ForeignKeyReferentialAction>().ToHashSet();

    private static readonly IReadOnlySet<ForeignKeyReferentialAction> WithoutSetDefault =
        new HashSet<ForeignKeyReferentialAction>
        {
            ForeignKeyReferentialAction.NoAction,
            ForeignKeyReferentialAction.Cascade,
            ForeignKeyReferentialAction.SetNull,
        };

    private static readonly IReadOnlySet<ForeignKeyReferentialAction> OnlyNoAction =
        new HashSet<ForeignKeyReferentialAction> { ForeignKeyReferentialAction.NoAction };

    /// <summary>流す方言（全方言）</summary>
    /// <remarks>
    /// <para>
    /// 参照アクションの根拠は、実 DB に流す期待の行（<c>SyncPlanExpectationRows</c>）と往復のテスト（<c>*DdlRoundTripIntegrationTests</c>）。
    /// 持てる値を流した行を次に挙げ、行の無い値は未確認と書く。
    /// </para>
    /// <list type="bullet">
    /// <item>ON DELETE の CASCADE と SET NULL：5 方言の <c>DdlToImport_RoundTrips</c>。</item>
    /// <item>SQL Server：ON DELETE SET DEFAULT は <c>realdb-fk-set-default-on-not-null-with-default-commits-without-warning</c>、ON UPDATE SET DEFAULT は <c>realdb-script-add-fk-named-with-referential-actions</c>。ON UPDATE の CASCADE と SET NULL は未確認。</item>
    /// <item>PostgreSQL：ON UPDATE SET DEFAULT は <c>realdb-pg-script-add-fk-named-with-referential-actions</c>。ON DELETE SET DEFAULT と、ON UPDATE の CASCADE と SET NULL は未確認。</item>
    /// <item>MySQL：ON UPDATE の SET NULL は <c>realdb-mysql-script-add-fk-named-with-referential-actions</c>、CASCADE は <c>realdb-mysql-script-add-fk-set-default-omitted-on-delete</c>。SET DEFAULT が DB に入らないことは <c>realdb-mysql-set-default-is-omitted-and-leaves-no-fk-diff</c>。</item>
    /// <item>Oracle：ON UPDATE が入らないことは <c>realdb-oracle-script-add-fk-on-update-omitted-with-note</c>、ON DELETE SET DEFAULT が入らないことは <c>realdb-oracle-script-add-fk-on-delete-set-default-omitted-with-note</c>。</item>
    /// <item>SQLite：ON UPDATE CASCADE は <c>realdb-rebuild-alter-one-of-duplicated-fks-keeps-other</c>。SET DEFAULT と ON UPDATE SET NULL は未確認。</item>
    /// </list>
    /// <para>MySQL と Oracle の型の表記は、取込が別の綴りで返すことがあるが、型は DB が決めるので図の綴りのまま組む。</para>
    /// </remarks>
    public static IReadOnlyList<Dialect> Dialects { get; } =
    [
        new(DialectNames.SqlServer, "dbo", true, true, true, false, AllActions, AllActions),
        new(DialectNames.PostgreSql, "public", true, true, true, false, AllActions, AllActions),
        new(
            DialectNames.MySql,
            null,
            true,
            true,
            true,
            false,
            WithoutSetDefault,
            WithoutSetDefault
        ),
        new(DialectNames.Oracle, null, true, true, true, false, WithoutSetDefault, OnlyNoAction),
        new(DialectNames.Sqlite, null, false, false, false, true, AllActions, AllActions),
    ];

    /// <summary>製品の方言の宣言（マージへ渡す）</summary>
    public static SyncDialectCapabilities CapabilitiesOf(string dbms, string? tableSchema = null) =>
        dbms switch
        {
            DialectNames.SqlServer => new SqlServerProvider().GetSyncCapabilities(tableSchema),
            DialectNames.PostgreSql => new PostgreSqlProvider().GetSyncCapabilities(tableSchema),
            DialectNames.MySql => new MySqlProvider().GetSyncCapabilities(tableSchema),
            DialectNames.Oracle => new OracleProvider().GetSyncCapabilities(tableSchema),
            DialectNames.Sqlite => new SqliteProvider().GetSyncCapabilities(tableSchema),
            _ => throw new ArgumentOutOfRangeException(nameof(dbms), dbms, null),
        };

    /// <summary>図と同じ中身の DB を取り込んだ結果（Id はすべて新しい）</summary>
    /// <param name="diagram">図</param>
    /// <param name="dialect">方言</param>
    public static ErDiagram Imported(ErDiagram diagram, Dialect dialect)
    {
        var columnIds = new Dictionary<Guid, Guid>();
        var entities = new Dictionary<Guid, Entity>();

        foreach (var source in diagram.Entities)
        {
            var entity = new Entity
            {
                TableName = WithoutDefaultSchema(source.TableName, dialect),
                Description = dialect.KeepsDescriptions ? source.Description : string.Empty,
                Columns = source
                    .Columns.Select(column => new Column
                    {
                        Name = column.Name,
                        DataType = dialect.UppercasesTypes
                            ? column.DataType.ToUpperInvariant()
                            : column.DataType,
                        IsPrimaryKey = column.IsPrimaryKey,
                        IsNullable = column.IsNullable && !column.IsPrimaryKey,
                        Description = dialect.KeepsDescriptions ? column.Description : string.Empty,
                        IsComputed = column.IsComputed,
                        IsIdentity = column.IsIdentity,
                    })
                    .ToList(),
            };

            for (var i = 0; i < source.Columns.Count; i++)
            {
                columnIds[source.Columns[i].Id] = entity.Columns[i].Id;
            }

            entity.PrimaryKeyColumnIds = source
                .PrimaryKeyColumnIds.Where(columnIds.ContainsKey)
                .Select(id => columnIds[id])
                .ToList();
            entity.UniqueConstraints = source
                .UniqueConstraints.Where(unique => !unique.IsLogical)
                .Select(unique => new UniqueConstraint
                {
                    Name = dialect.KeepsUniqueNames
                        ? DatabaseName(
                            unique.Name,
                            entity,
                            source.UniqueConstraints.IndexOf(unique)
                        )
                        : null,
                    ColumnIds = unique.ColumnIds.Select(id => columnIds[id]).ToList(),
                })
                .ToList();
            entities[source.Id] = entity;
        }

        var relationships = new List<Relationship>();

        // DB にあるのは、列ペアを持つ本物の外部キーだけ
        foreach (
            var source in diagram.Relationships.Where(relationship => IsInDatabase(relationship))
        )
        {
            var child = entities[source.TargetEntityId];
            var pairs = source
                .ColumnPairs.Select(pair => new RelationshipColumnPair(
                    columnIds[pair.SourceColumnId],
                    columnIds[pair.TargetColumnId]
                ))
                .ToList();
            var childColumns = pairs.Select(pair => pair.TargetColumnId).ToHashSet();

            foreach (var column in child.Columns.Where(c => childColumns.Contains(c.Id)))
            {
                column.IsForeignKey = true;
            }

            relationships.Add(
                new Relationship
                {
                    SourceEntityId = entities[source.SourceEntityId].Id,
                    TargetEntityId = child.Id,
                    // DB は 1 対 1 を持たないので、DB にあるキーから決まる
                    Type = TypeByKeys(child, pairs),
                    ColumnPairs = pairs,
                    ConstraintName = DatabaseName(
                        dialect.KeepsForeignKeyNames ? source.ConstraintName : null,
                        child,
                        diagram.Relationships.IndexOf(source)
                    ),
                    OnDelete = Held(source.OnDelete, dialect.OnDelete),
                    OnUpdate = Held(source.OnUpdate, dialect.OnUpdate),
                }
            );
        }

        return new ErDiagram
        {
            TargetDbms = dialect.Name,
            Entities = diagram.Entities.Select(entity => entities[entity.Id]).ToList(),
            Relationships = relationships,
        };
    }

    /// <summary>取り直しの前の図と後の図の違い（空なら同じ）</summary>
    /// <param name="build">図を組む</param>
    /// <param name="dialect">方言</param>
    public static List<string> Differences(Func<ErDiagram> build, Dialect dialect)
    {
        var current = build();
        var imported = Imported(current, dialect);
        var reconciled = DiagramMergeReconciler.Reconcile(
            current,
            imported.Entities,
            imported.Relationships,
            preserveExistingMemo: true,
            CapabilitiesOf(dialect.Name)
        );
        var merged = new ErDiagram
        {
            TargetDbms = dialect.Name,
            Entities = reconciled.Entities.ToList(),
            Relationships = reconciled.Relationships.ToList(),
            Queries = reconciled.SurvivingQueries.ToList(),
        };
        var canSkipConfirmation = DiagramReplacementCheck.CanSkipConfirmation(
            hasNothingToLose: false,
            current,
            reconciled,
            reconciled.Relationships
        );
        var untouched = Lines(current, FormatPairing.Identity(current));

        // 取り直しの後の鍵は、前の図の要素との組で引く（並びが変わっただけの線を、違う線と数えない）
        var after = Lines(merged, FormatPairing.Pair(current, merged));
        ApplyDatabaseDecisions(current, dialect);
        var before = Lines(current, FormatPairing.Identity(current));
        var problems = new List<string>();
        problems.AddRange(before.Except(after).Select(line => $"消えた: {line}"));
        problems.AddRange(after.Except(before).Select(line => $"増えた: {line}"));

        if (reconciled.DescriptionOverwriteCount != 0)
        {
            problems.Add($"説明の上書きを {reconciled.DescriptionOverwriteCount} 件と数えた");
        }

        if (problems.Count == 0 && untouched.SequenceEqual(before) && !canSkipConfirmation)
        {
            problems.Add("図が変わらないのに、置き換えの確認を出す");
        }

        return problems;
    }

    /// <summary>DB が決める面を、前の図に当てる（取り直しで変わってよいのはこの 5 つだけ）</summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>主キーの列は NOT NULL。</item>
    /// <item>型の綴りは、大文字で返す方言では大文字になる。</item>
    /// <item>名前の無い外部キーは、取込が付けた名前になる。名前の無い一意制約は、名前を返す方言では DB の名前になる。利用者が付けた名前は、DB が名前を持てない方言でも残る。</item>
    /// <item>1 対 1 か 1 対多かは、子の列が主キーか一意制約（図の論理の一意制約を含む）とちょうど同じかで決まる。根拠の無い 1 対 1 は 1 対多になる。</item>
    /// <item>外部キーの印は、DB の外部キーの子の列に付く。論理の線の子の列の印は残り、線の無い列に手で付けた印は消える。</item>
    /// </list>
    /// </remarks>
    private static void ApplyDatabaseDecisions(ErDiagram diagram, Dialect dialect)
    {
        var realChildColumns = ChildColumns(diagram.Relationships.Where(IsInDatabase));
        var logicalChildColumns = ChildColumns(
            diagram.Relationships.Where(relationship =>
                relationship.IsLogical && HasForeignKeyShape(relationship)
            )
        );

        foreach (var entity in diagram.Entities)
        {
            foreach (var column in entity.Columns)
            {
                column.IsNullable &= !column.IsPrimaryKey;

                if (dialect.UppercasesTypes)
                {
                    column.DataType = column.DataType.ToUpperInvariant();
                }

                column.IsForeignKey =
                    realChildColumns.Contains(column.Id)
                    || column.IsForeignKey && logicalChildColumns.Contains(column.Id);
            }

            if (dialect.KeepsUniqueNames)
            {
                foreach (var unique in entity.UniqueConstraints.Where(u => !u.IsLogical))
                {
                    unique.Name = DatabaseName(
                        unique.Name,
                        entity,
                        entity.UniqueConstraints.IndexOf(unique)
                    );
                }
            }
        }

        foreach (var relationship in diagram.Relationships.Where(IsInDatabase))
        {
            var child = diagram.Entities.Single(e => e.Id == relationship.TargetEntityId);
            relationship.Type = TypeByKeys(child, relationship.ColumnPairs);

            relationship.ConstraintName = DatabaseName(
                relationship.ConstraintName,
                child,
                diagram.Relationships.IndexOf(relationship)
            );
        }
    }

    private static HashSet<Guid> ChildColumns(IEnumerable<Relationship> relationships) =>
        relationships
            .SelectMany(relationship => relationship.ColumnPairs)
            .Select(pair => pair.TargetColumnId)
            .ToHashSet();

    /// <summary>列ペアで子の列を指す線か（多対多と列ペアの無い線は指さない）</summary>
    private static bool HasForeignKeyShape(Relationship relationship) =>
        relationship.Type != RelationshipType.ManyToMany && relationship.ColumnPairs.Count > 0;

    /// <summary>DB に外部キーとしてある線か</summary>
    public static bool IsInDatabase(Relationship relationship) =>
        HasForeignKeyShape(relationship) && !relationship.IsLogical;

    /// <summary>DB の取込が返す参照アクション（DB が持てない動きは、句を省いて作るので NO ACTION）</summary>
    private static ForeignKeyReferentialAction Held(
        ForeignKeyReferentialAction action,
        IReadOnlySet<ForeignKeyReferentialAction> held
    ) => held.Contains(action) ? action : ForeignKeyReferentialAction.NoAction;

    /// <summary>子の列が、子の表の主キーか一意制約とちょうど同じなら 1 対 1</summary>
    private static RelationshipType TypeByKeys(
        Entity child,
        IEnumerable<RelationshipColumnPair> pairs
    )
    {
        var columns = pairs.Select(pair => pair.TargetColumnId).ToHashSet();

        return
            columns.SetEquals(child.Columns.Where(c => c.IsPrimaryKey).Select(c => c.Id))
            || child.UniqueConstraints.Any(unique => columns.SetEquals(unique.ColumnIds))
            ? RelationshipType.OneToOne
            : RelationshipType.OneToMany;
    }

    /// <summary>DB が持つ制約の名前（図に名前が無ければ、DB が付けた名前）</summary>
    private static string DatabaseName(string? name, Entity owner, int index) =>
        string.IsNullOrEmpty(name) ? $"db_named_{owner.Columns.Count}_{index}" : name;

    /// <summary>図の写しと、要素ごとの Id（Id が変わると名前付きクエリと配置が切れる）</summary>
    private static List<string> Lines(ErDiagram diagram, FormatPairing keys)
    {
        var lines = FormatSchemaProjection
            .Lines(diagram, keys)
            .Select(line => line.ToString())
            .ToList();
        lines.AddRange(diagram.Entities.Select(e => $"Id table {keys.Table(e.Id)} = {e.Id}"));
        lines.AddRange(
            diagram
                .Entities.SelectMany(e => e.Columns)
                .Select(c => $"Id column {keys.Column(c.Id)} = {c.Id}")
        );
        lines.AddRange(
            diagram.Relationships.Select(r => $"Id relationship {keys.Relationship(r.Id)} = {r.Id}")
        );

        return lines;
    }

    private static string WithoutDefaultSchema(string tableName, Dialect dialect)
    {
        var prefix = dialect.DefaultSchema + ".";

        // 残りに「.」がある名前は、スキーマの付いた名前ではない（dbo.a.b は表 a.b）ので、そのまま返す
        return
            dialect.DefaultSchema is not null
            && tableName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && !tableName[prefix.Length..].Contains('.')
            ? tableName[prefix.Length..]
            : tableName;
    }
}
