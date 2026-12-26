using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>どの図にも必ず入れる表（名前を試す表のとなりで、生成器の分岐を通す表）</summary>
/// <remarks>
/// <para>
/// 主キーの型が違う表を並べ、同じ型の列を試す表にも置く。生成コードは <c>Guid</c>・<c>Convert</c>・<c>DateTime</c> などの単純名を
/// 型ごとに書くので、試す表の主キーを型ごとに変えなくても、同じクラスの中で名前がぶつかる（同期の記述子の一覧）。
/// </para>
/// <para>
/// 型の全部は置かない（1 組ずつのコンパイルが遅くなる）。置いていない型の列と主キーが、ここに無い型の名前を書かせないことは
/// <see cref="FixedNameHiding"/> が確かめる。
/// </para>
/// <para>名前は、試す名前とぶつからないよう z で始める。</para>
/// </remarks>
internal static class FixedNameContext
{
    /// <summary>文字列の列（文字列のキーの表の主キーで、試す表がその表を参照する列）</summary>
    public const string CodeColumn = "zcode";

    /// <summary>バイナリの列（バイナリのキーの表の主キー）</summary>
    public const string BinaryColumn = "zbin";

    /// <summary>必ず入れる表のうち、列・外部キー・一意制約をひととおり持つ表（名前付きクエリを持つ）</summary>
    public const string QueriedTable = "zqueried";

    private const string TextKeyTable = "zwidgets";
    private const string GuidKeyTable = "zmovies";
    private const string BinaryKeyTable = "zcategory";
    private const string VersionColumn = "zver";

    /// <summary>NULL を許さない無制限バイナリの列（同期の記述子が、値の無い行へ空の値オブジェクトを入れる）</summary>
    private const string RequiredBlobColumn = "zphoto";

    /// <summary>末尾が Value の列（バインディングのメンバー BindingZstampValue が、列 binding_zstamp の値オブジェクトの型と同じ名前になる）</summary>
    private const string ValueSuffixedColumn = "zstamp_value";

    /// <summary><see cref="ValueSuffixedColumn"/> のプロパティの名前</summary>
    public const string ValueSuffixedProperty = "ZstampValue";

    /// <summary>主キーの型ごとの表（表の名前・主キーの列・型の水準の名前）。主キーと同じ列を、試す表にも置く</summary>
    private static readonly (string Table, string Column, string Kind)[] KeyTables =
    [
        ("zmoments", "zmoment", "DateTime"),
        ("zoffsets", "zoffset", "DateTimeOffset"),
        ("zspans", "zspan", "TimeSpan"),
        ("zamounts", "zamount", "decimal"),
    ];

    /// <summary>PostgreSQL の図だけに置ける型の列（列の名前・型の水準の名前）</summary>
    private static readonly (string Column, string Kind)[] PostgreSqlColumns =
    [
        ("zlist", ColumnRoleGrid.Array),
        ("zaddress", ColumnRoleGrid.IpAddress),
        ("znetwork", ColumnRoleGrid.IpNetwork),
    ];

    /// <summary>必ず入れる列（試す列をこの名前にすると、同じ名前の列が 2 つになるか、型の違う列が 1 つの値オブジェクトを共有する）</summary>
    private static IReadOnlyList<string> OwnColumns { get; } =
    [
        CodeColumn,
        "zid",
        "zguid",
        BinaryColumn,
        VersionColumn,
        RequiredBlobColumn,
        .. KeyTables.Select(table => table.Column),
    ];

    /// <summary>必ず入れる列の値オブジェクトの型（どれかの方言の図にあるもの）</summary>
    private static IReadOnlyList<string> ValueObjectTypes { get; } =
    [.. OwnColumns.Select(column => $"Z{column[1..]}Value")];

    /// <summary>その方言の図に必ず入れる列の値オブジェクトの型（行バージョンの型を持たない方言は、その列も持たない）</summary>
    /// <param name="dialect">図の方言</param>
    public static IEnumerable<string> ValueObjectTypesOf(string dialect) =>
        SpellingOf(dialect, ColumnRoleGrid.RowVersion) is null
            ? ValueObjectTypes.Except(["ZverValue"])
            : ValueObjectTypes;

    /// <summary>
    /// 図のほかの表・列から決まる識別子（派生名の型紙を <see cref="TextKeyTable"/> と <see cref="CodeColumn"/> に当てたものと、
    /// 残りの列の値オブジェクトの型）
    /// </summary>
    /// <remarks>
    /// 値オブジェクトの型は、列の型ごとに違う式の中で使われるので、列の全部から作る。ほかの型紙は、列 1 本で足りる。
    /// </remarks>
    public static IReadOnlyList<string> DerivedIdentifiers { get; } =
    [
        "Zwidget",
        "Zwidgets",
        .. FixedNameLevels.TableTemplates.Select(template => template.Replace("{0}", "Zwidget")),
        "Zcode",
        .. FixedNameLevels.ColumnTemplates.Select(template => template.Replace("{0}", "Zcode")),
        .. ValueObjectTypes.Except(["ZcodeValue"]),
    ];

    /// <summary>必ず入れる表と名前の一部だけが同じになる綴り（zwidget は単数形が、ほかの 2 つは複数形＝DbSet の名前だけが同じになる）</summary>
    public static IReadOnlyList<FixedName> NearTables { get; } =
    [
        new("Zwidget", FixedNameGroup.FromDiagram, "zwidget"),
        new("Zmovie", FixedNameGroup.FromDiagram, "zmovie"),
        new("Zcategorie", FixedNameGroup.FromDiagram, "zcategorie"),
    ];

    /// <summary>値オブジェクトの型が、必ず入れる列から作るメンバーと同じ名前になる列の綴り（<see cref="ValueSuffixedColumn"/>）</summary>
    public static IReadOnlyList<FixedName> NearColumns { get; } =
    [new("BindingZstamp", FixedNameGroup.FromDiagram, "binding_zstamp")];

    /// <summary>その出どころに置くと、必ず入れる表か列と同じ名前になる綴り（図に同じ名前を 2 つ置く形なので試さない）</summary>
    /// <param name="source">出どころ</param>
    public static IReadOnlyList<string> OwnNames(FixedNameSource source) =>
        source switch
        {
            FixedNameSource.Column => OwnColumns,
            FixedNameSource.Parameter
            or FixedNameSource.ResultType
            or FixedNameSource.ResultField => [],
            _ =>
            [
                TextKeyTable,
                GuidKeyTable,
                BinaryKeyTable,
                .. KeyTables.Select(table => table.Table),
            ],
        };

    /// <summary>必ず入れる表だけの図</summary>
    /// <param name="dialect">図の方言</param>
    public static ErDiagram Create(string dialect)
    {
        var diagram = new ErDiagram { TargetDbms = dialect };
        diagram.Entities.Add(Table(dialect, TextKeyTable, CodeColumn, "string"));
        diagram.Entities.Add(Table(dialect, GuidKeyTable, "zguid", "Guid"));
        diagram.Entities.Add(Table(dialect, BinaryKeyTable, BinaryColumn, "byte[]"));
        diagram.Entities.AddRange(
            KeyTables.Select(table => Table(dialect, table.Table, table.Column, table.Kind))
        );
        AddHolder(diagram, QueriedTable);
        return diagram;
    }

    /// <summary>型の水準の、その方言の綴り（その方言に無い型は int の綴り）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="kind">型の水準の名前（<see cref="ColumnRoleGrid.Types"/>）</param>
    public static string TypeText(string dialect, string kind) =>
        SpellingOf(dialect, kind) ?? SpellingOf(dialect, "int")!;

    private static string? SpellingOf(string dialect, string kind) =>
        ColumnRoleGrid
            .Types.Single(type => type.Name == kind)
            .Spellings.FirstOrDefault(spelling => spelling.Dialect == dialect)
            ?.Text;

    /// <summary>名前を試す表に、必ず入れる列と関係（文字列の外部キー・自己参照・DB と論理の一意制約・バイナリ・行バージョン・説明）を足した表</summary>
    /// <remarks>
    /// 親参照・子の一覧・型付きの親モデル・一意制約の表・説明の上書きがどれも出るので、条件つきで宣言される固定のメンバーも全部出る。
    /// </remarks>
    /// <param name="diagram">足す図</param>
    /// <param name="tableName">表の名前</param>
    public static Entity AddHolder(ErDiagram diagram, string tableName)
    {
        var dialect = diagram.TargetDbms;
        var holder = new Entity { TableName = tableName, Description = "Holder of one name." };
        var key = AddColumn(holder, "zid", "int", isKey: true);
        var code = AddColumn(holder, CodeColumn, TypeText(dialect, "string"), isNullable: true);
        var parent = AddColumn(holder, "zparent", "int", isNullable: true);
        AddColumn(holder, BinaryColumn, TypeText(dialect, "byte[]"));
        AddColumn(holder, "zblob", TypeText(dialect, ColumnRoleGrid.Unbounded), isNullable: true);
        AddColumn(holder, RequiredBlobColumn, TypeText(dialect, ColumnRoleGrid.Unbounded));
        AddColumn(holder, ValueSuffixedColumn, TypeText(dialect, "string"), isNullable: true);
        AddVersion(holder, dialect);

        foreach (var (_, column, kind) in KeyTables)
        {
            AddColumn(holder, column, TypeText(dialect, kind));
        }

        if (dialect == DialectNames.PostgreSql)
        {
            foreach (var (column, kind) in PostgreSqlColumns)
            {
                AddColumn(holder, column, TypeText(dialect, kind));
            }
        }

        holder.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [code.Id] });
        holder.UniqueConstraints.Add(
            new UniqueConstraint { ColumnIds = [parent.Id], IsLogical = true }
        );
        diagram.Entities.Add(holder);

        var widgets = diagram.Entities.First(entity => entity.TableName == TextKeyTable);
        Relate(diagram, widgets, widgets.Columns[0], holder, code, RelationshipType.OneToMany);
        Relate(diagram, holder, key, holder, parent, RelationshipType.OneToMany);
        return holder;
    }

    /// <summary>列を足す</summary>
    /// <param name="table">表</param>
    /// <param name="name">名前</param>
    /// <param name="type">型</param>
    /// <param name="isKey">主キーか</param>
    /// <param name="isNullable">NULL を許すか</param>
    public static Column AddColumn(
        Entity table,
        string name,
        string type,
        bool isKey = false,
        bool isNullable = false
    )
    {
        var column = new Column
        {
            Name = name,
            DataType = type,
            IsPrimaryKey = isKey,
            IsNullable = isNullable,
        };
        table.Columns.Add(column);
        return column;
    }

    /// <summary>外部キーを足す</summary>
    /// <param name="diagram">図</param>
    /// <param name="parent">参照される表</param>
    /// <param name="parentColumn">参照される列</param>
    /// <param name="child">参照する表</param>
    /// <param name="childColumn">参照する列</param>
    /// <param name="type">関係の種類</param>
    public static void Relate(
        ErDiagram diagram,
        Entity parent,
        Column parentColumn,
        Entity child,
        Column childColumn,
        RelationshipType type
    )
    {
        childColumn.IsForeignKey = true;
        diagram.Relationships.Add(
            new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = type,
                ColumnPairs = [new RelationshipColumnPair(parentColumn.Id, childColumn.Id)],
            }
        );
    }

    private static Entity Table(string dialect, string name, string keyColumn, string keyKind)
    {
        var table = new Entity { TableName = name };
        AddColumn(table, keyColumn, TypeText(dialect, keyKind), isKey: true);

        // NULL を許す行バージョンは、許さない列（名前を試す表が持つ）と別の式で書く
        AddVersion(table, dialect, isNullable: true);
        return table;
    }

    /// <summary>行バージョンの列を足す（型を持たない方言では足さない）</summary>
    /// <param name="table">表</param>
    /// <param name="dialect">方言</param>
    /// <param name="isNullable">NULL を許すか</param>
    private static void AddVersion(Entity table, string dialect, bool isNullable = false)
    {
        if (SpellingOf(dialect, ColumnRoleGrid.RowVersion) is { } type)
        {
            AddColumn(table, VersionColumn, type, isNullable: isNullable);
        }
    }
}
