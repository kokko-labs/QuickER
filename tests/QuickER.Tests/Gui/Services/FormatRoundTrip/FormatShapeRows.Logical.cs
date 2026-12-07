using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// DB に作らない外部キー・一意制約（論理の制約）の形の行（Excel 定義書と C# リバースは運び、DBML・Mermaid は本物の制約として書き出して告知する。src/QuickER.Gui/Services/CLAUDE.md「一意制約・主キーの順序・列ペアの入出力」）
/// </summary>
internal static partial class FormatShapeRows
{
    private static IEnumerable<ScenarioRow<FormatShape>> LogicalRows() =>
        [
            Shape(
                    "logical-relationship-carried-by-excel-reported-by-dbml-mermaid",
                    "論理のリレーション: Excel 定義書はリレーション一覧の最後の列に Logical と書いて読み戻し、C# リバースはナビゲーションの IsLogical から読み戻し、DBML・Mermaid は本物として書き出して告知する（本物のリレーションの列は空欄）"
                )
                .Build(LogicalRelationshipDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 2).Single("LogicalRelationship *");
                        e.Output.Contains("!K4=Logical")
                            .Absent("!K5=Logical")
                            .That(
                                "リレーション一覧の見出し行の TableDefinitionDocumentLayout.RelationshipDbConstraintColumn（K 列）に見出しがある",
                                lines =>
                                    TableDefinitionDocumentLayout.RelationshipDbConstraintColumn
                                        == 11
                                    && !CellIsEmpty(
                                        "Relationship List",
                                        $"K{TableDefinitionDocumentLayout.RelationshipHeaderRow}"
                                    )(lines)
                            );
                    },
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 2).Single("LogicalRelationship *");
                        // 論理のリレーションは両側のナビゲーションに印を書く。論理でも cascade は印の無いリレーションと同じ true
                        e.Output.Contains(
                                "\"ParentId\", true, true, false, ConstraintName = \"FK_Child_Parent_Logical\", IsLogical = true"
                            )
                            .Contains(
                                "\"ParentId\", false, false, true, ConstraintName = \"FK_Child_Parent_Logical\", IsLogical = true"
                            )
                            .Absent("FK_Child_Parent_Backup\", IsLogical");
                    },
                    CSharpReverseAdapter.Value
                )
                .Expect(
                    e =>
                    {
                        e.OmissionsInclude.Add(ExportOmissionKind.LogicalConstraint);
                        e.Imported.Count("Relationship *", 2).None("LogicalRelationship *");
                    },
                    nameof(DiagramExportFormat.Dbml),
                    nameof(DiagramExportFormat.Mermaid)
                ),
            Shape(
                    "logical-unique-carried-by-excel-reported-by-dbml-mermaid",
                    "論理の一意制約: Excel・HTML 定義書は本物と同じ連番で LUQ{n} と書き（Excel は読み戻す）、C# リバースは [UniqueConstraint] の IsLogical から読み戻し、DBML・Mermaid は本物として書き出して告知する"
                )
                .Build(LogicalUniqueDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("UniqueSet *", 3)
                            .Count("LogicalUnique *", 2)
                            .Single("LogicalUnique Customer(Name)")
                            .Single("LogicalUnique Customer(Name,Region)");
                        e.Output.Contains("=UQ1\n").Contains("=LUQ2,LUQ3\n").Contains("=LUQ3\n");
                    },
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e => e.Output.Contains(">UQ1<").Contains(">LUQ2,LUQ3<").Contains(">LUQ3<"),
                    nameof(DiagramExportFormat.Html)
                )
                .Expect(
                    e =>
                    {
                        e.Imported.Count("UniqueSet *", 3)
                            .Count("LogicalUnique *", 2)
                            .Single("LogicalUnique Customer(Name)")
                            .Single("LogicalUnique Customer(Name,Region)");
                        // 本物の一意制約は印を書かない
                        e.Output.Contains(
                                "[UniqueConstraint(\"Code\", Name = \"UQ_Customer_Code\")]"
                            )
                            .Contains(
                                "[UniqueConstraint(\"Name\", Name = \"UQ_Customer_Name\", IsLogical = true)]"
                            );
                    },
                    CSharpReverseAdapter.Value
                )
                .Expect(
                    e =>
                    {
                        e.OmissionsInclude.Add(ExportOmissionKind.LogicalConstraint);
                        e.Imported.None("LogicalUnique *");
                    },
                    nameof(DiagramExportFormat.Dbml),
                    nameof(DiagramExportFormat.Mermaid)
                ),
        ];

    /// <summary>
    /// Parent(Id) と Child(Id・ParentId・BackupParentId)。ParentId → Id は論理のリレーション FK_Child_Parent_Logical、
    /// BackupParentId → Id は本物のリレーション FK_Child_Parent_Backup
    /// </summary>
    internal static ErDiagram LogicalRelationshipDiagram()
    {
        var parent = new Entity
        {
            TableName = "Parent",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            ],
        };
        var child = new Entity
        {
            TableName = "Child",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Name = "ParentId",
                    DataType = "int",
                    IsForeignKey = true,
                },
                new Column
                {
                    Name = "BackupParentId",
                    DataType = "int",
                    IsForeignKey = true,
                },
            ],
        };

        return new ErDiagram
        {
            Entities = { parent, child },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    ConstraintName = "FK_Child_Parent_Logical",
                    ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                    IsLogical = true,
                },
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    ConstraintName = "FK_Child_Parent_Backup",
                    ColumnPairs = [new(parent.Columns[0].Id, child.Columns[2].Id)],
                },
            },
        };
    }

    /// <summary>
    /// Customer(Id・Code・Name・Region)。Code は本物の一意制約、Name と (Region, Name) は論理の一意制約（定義書の連番は UQ1・LUQ2・LUQ3）と、
    /// 一意制約を持たない Area(Id)（論理の一意制約を持たない表が並んでも、図が論理の制約を持つと判定することを見る）
    /// </summary>
    internal static ErDiagram LogicalUniqueDiagram()
    {
        var customer = new Entity
        {
            TableName = "Customer",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "Code", DataType = "varchar(10)" },
                new Column { Name = "Name", DataType = "varchar(50)" },
                new Column { Name = "Region", DataType = "varchar(20)" },
            ],
        };
        customer.UniqueConstraints.Add(
            new UniqueConstraint { ColumnIds = [customer.Columns[1].Id] }
        );
        customer.UniqueConstraints.Add(
            new UniqueConstraint { ColumnIds = [customer.Columns[2].Id], IsLogical = true }
        );
        customer.UniqueConstraints.Add(
            new UniqueConstraint
            {
                ColumnIds = [customer.Columns[3].Id, customer.Columns[2].Id],
                IsLogical = true,
            }
        );

        var area = new Entity
        {
            TableName = "Area",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            ],
        };

        return new ErDiagram { Entities = { customer, area } };
    }
}
