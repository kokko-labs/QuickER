using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>図のスキーマの名前を持つ図の DDL の往復の、2 方言で共有する図と照合</summary>
internal static class TableSchemaDdlRoundTrip
{
    /// <summary>図のスキーマの名前（クォートの終端・文字列リテラル・PostgreSQL の <c>DO $$</c> の終わりを含む値も流す）</summary>
    public static TheoryData<string> TableSchemas() => ["sales", "a]b", "a\"b'c", "a$$b"];

    /// <summary>親 <c>p</c>・子 <c>c</c>（外部キー・一意制約・表と列の説明つき）の図</summary>
    /// <param name="dialect">方言</param>
    /// <param name="tableSchema">図のスキーマの名前</param>
    public static ErDiagram Diagram(string dialect, string tableSchema)
    {
        var type = dialect == DialectNames.SqlServer ? "int" : "integer";
        var parent = new Entity
        {
            TableName = "p",
            Description = "parent",
            Columns =
            {
                new Column
                {
                    Name = "id",
                    DataType = type,
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        var child = new Entity
        {
            TableName = "c",
            Columns =
            {
                new Column
                {
                    Name = "id",
                    DataType = type,
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Name = "p_id",
                    DataType = type,
                    Description = "to parent",
                },
                new Column
                {
                    Name = "u",
                    DataType = type,
                    IsNullable = false,
                },
            },
        };
        child.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [child.Columns[2].Id] });

        return new ErDiagram
        {
            TargetDbms = dialect,
            TableSchema = tableSchema,
            Entities = { parent, child },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = RelationshipType.OneToMany,
                    ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                },
            },
        };
    }

    /// <summary>
    /// 図のスキーマに図のとおりの表ができ、既定のスキーマの同じ名前の表（列 <c>z</c> だけ）が何も変わらない
    /// </summary>
    /// <param name="dialect">方言</param>
    /// <param name="fromSchema">図のスキーマの名前を渡した取込の結果</param>
    /// <param name="fromDefault">指定なしの取込の結果</param>
    public static void ShouldRoundTrip(
        string dialect,
        SchemaImportResult fromSchema,
        SchemaImportResult fromDefault
    )
    {
        var type = dialect == DialectNames.SqlServer ? "int" : "integer";
        TableSchemaImportAssertions
            .Describe(fromSchema)
            .Should()
            .BeEquivalentTo(
                "table p // parent",
                $"column p.id {type} pk=True null=False computed=False // ",
                "key p (id)",
                "table c // ",
                $"column c.id {type} pk=True null=False computed=False // ",
                $"column c.p_id {type} pk=False null=True computed=False // to parent",
                $"column c.u {type} pk=False null=False computed=False // ",
                "key c (id)",
                "unique c UQ_c_u (u)",
                "fk c FK_c_p -> p pairs=1 delete=NoAction",
                "key name p PK_p",
                "key name c PK_c"
            );
        TableSchemaImportAssertions
            .Describe(fromDefault)
            .Should()
            .BeEquivalentTo(
                new[] { "p", "c" }.SelectMany(table =>
                    new[]
                    {
                        $"table {table} // ",
                        $"column {table}.z {type} pk=False null=True computed=False // ",
                        $"key {table} ()",
                    }
                )
            );
    }
}
