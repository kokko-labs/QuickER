using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>どの図にも必ず入れる表（名前を試す表のとなりで、生成器の分岐を通す表）</summary>
/// <remarks>
/// <para>
/// 主キーの型が文字列・Guid・バイナリの 3 つの表を置く。生成コードは <c>Guid</c>・<c>Convert</c> などの単純名をキーの型ごとに書くので、
/// 試す表の主キーを型ごとに変えなくても、同じクラスの中で名前がぶつかる（同期の記述子の一覧）。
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

    /// <summary>図のほかの表・列から決まる識別子（派生名の型紙を <see cref="TextKeyTable"/> と <see cref="CodeColumn"/> に当てたもの）</summary>
    public static IReadOnlyList<string> DerivedIdentifiers { get; } =
    [
        "Zwidget",
        "Zwidgets",
        .. FixedNameLevels.TableTemplates.Select(template => template.Replace("{0}", "Zwidget")),
        "Zcode",
        .. FixedNameLevels.ColumnTemplates.Select(template => template.Replace("{0}", "Zcode")),
    ];

    /// <summary>必ず入れる表と名前の一部だけが同じになる綴り（zwidget は単数形が、ほかの 2 つは複数形＝DbSet の名前だけが同じになる）</summary>
    public static IReadOnlyList<FixedName> NearTables { get; } =
    [
        new("Zwidget", FixedNameGroup.FromDiagram, "zwidget"),
        new("Zmovie", FixedNameGroup.FromDiagram, "zmovie"),
        new("Zcategorie", FixedNameGroup.FromDiagram, "zcategorie"),
    ];

    /// <summary>その出どころに置くと、必ず入れる表か列と同じ名前になる綴り（図に同じ名前を 2 つ置く形なので試さない）</summary>
    /// <param name="source">出どころ</param>
    public static IReadOnlyList<string> OwnNames(FixedNameSource source) =>
        source switch
        {
            FixedNameSource.Column => [CodeColumn],
            FixedNameSource.Parameter or FixedNameSource.ResultType => [],
            _ => [TextKeyTable, GuidKeyTable, BinaryKeyTable],
        };

    /// <summary>必ず入れる表だけの図</summary>
    public static ErDiagram Create()
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };
        diagram.Entities.Add(Table(TextKeyTable, CodeColumn, "nvarchar(20)"));
        diagram.Entities.Add(Table(GuidKeyTable, "zguid", "uniqueidentifier"));
        diagram.Entities.Add(Table(BinaryKeyTable, BinaryColumn, "varbinary(16)"));
        AddHolder(diagram, QueriedTable);
        return diagram;
    }

    /// <summary>名前を試す表に、必ず入れる列と関係（文字列の外部キー・自己参照・一意制約・バイナリ・行バージョン・説明）を足した表</summary>
    /// <remarks>
    /// 親参照・子の一覧・型付きの親モデル・一意制約の表・説明の上書きがどれも出るので、条件つきで宣言される固定のメンバーも全部出る。
    /// </remarks>
    /// <param name="diagram">足す図</param>
    /// <param name="tableName">表の名前</param>
    public static Entity AddHolder(ErDiagram diagram, string tableName)
    {
        var holder = new Entity { TableName = tableName, Description = "Holder of one name." };
        var key = AddColumn(holder, "zid", "int", isKey: true);
        var code = AddColumn(holder, CodeColumn, "nvarchar(20)", isNullable: true);
        var parent = AddColumn(holder, "zparent", "int", isNullable: true);
        AddColumn(holder, BinaryColumn, "varbinary(16)");
        AddColumn(holder, "zblob", "varbinary(max)", isNullable: true);
        AddColumn(holder, "zver", "rowversion");
        holder.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [code.Id] });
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

    private static Entity Table(string name, string keyColumn, string keyType)
    {
        var table = new Entity { TableName = name };
        AddColumn(table, keyColumn, keyType, isKey: true);
        AddColumn(table, "zver", "rowversion");
        return table;
    }
}
