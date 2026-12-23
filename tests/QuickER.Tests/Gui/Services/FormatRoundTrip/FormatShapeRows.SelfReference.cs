using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>自己参照のリレーションの形の行（どの形式も、同じ表の間の 1 対多・1 対 1 を本数と種類を変えずに運ぶ）</summary>
internal static partial class FormatShapeRows
{
    private static IEnumerable<ScenarioRow<FormatShape>> SelfReferenceRows() =>
        [
            Shape(
                    "self-reference-one-to-many-one-to-one-and-graph-save-excluded",
                    "自己参照のリレーション: 1 対多・1 対 1・グラフ保存の対象にしない 1 対多の 3 本を、どの形式も 3 本として読み戻す（C# は 1 本のリレーションを子の側と親参照の側の 2 つのナビゲーションに書き、リバースが 1 本にまとめる）"
                )
                .Build(SelfReferenceDiagram)
                .Expect(
                    e =>
                    {
                        e.Imported.Count("Relationship *", 3)
                            .Count("RelationshipType * = OneToMany", 2)
                            .Count("RelationshipType * = OneToOne", 1)
                            .Count("GraphSaveExcluded *", 1);
                        // 子の側（isParentReference が false）と親参照の側（true）の両方を書く。印は子の側の cascade だけが表す
                        e.Output.Contains("\"ManagerId\", true, true, false")
                            .Contains("\"ManagerId\", false, false, true")
                            .Contains("\"SuccessorOfId\", false, true, false")
                            .Contains("\"SuccessorOfId\", false, false, true")
                            .Contains("\"MentorId\", true, false, false")
                            .Contains("\"MentorId\", false, false, true");
                        e.Warnings.Empty();
                    },
                    CSharpReverseAdapter.Value
                )
                .Expect(
                    e =>
                        e.Imported.Count("Relationship *", 3)
                            .Count("RelationshipType * = OneToMany", 2)
                            .Count("RelationshipType * = OneToOne", 1)
                            .Count("GraphSaveExcluded *", 1),
                    nameof(DiagramExportFormat.Excel)
                )
                .Expect(
                    e =>
                    {
                        e.OmissionsInclude.Add(ExportOmissionKind.GraphSaveExclusion);
                        e.Imported.Count("Relationship *", 3).None("GraphSaveExcluded *");
                    },
                    nameof(DiagramExportFormat.Dbml),
                    nameof(DiagramExportFormat.Mermaid)
                ),
        ];

    /// <summary>
    /// Employee(Id・ManagerId・SuccessorOfId・MentorId) の自己参照 3 本。ManagerId は 1 対多、SuccessorOfId は 1 対 1、
    /// MentorId はグラフ保存の対象にしない 1 対多
    /// </summary>
    internal static ErDiagram SelfReferenceDiagram()
    {
        var employee = new Entity
        {
            TableName = "Employee",
            Columns =
            [
                new Column
                {
                    Name = "Id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                .. new[] { "ManagerId", "SuccessorOfId", "MentorId" }.Select(name => new Column
                {
                    Name = name,
                    DataType = "int",
                    IsForeignKey = true,
                }),
            ],
        };
        var diagram = new ErDiagram { Entities = { employee } };

        foreach (var column in employee.Columns.Skip(1))
        {
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = employee.Id,
                    TargetEntityId = employee.Id,
                    Type =
                        column.Name == "SuccessorOfId"
                            ? RelationshipType.OneToOne
                            : RelationshipType.OneToMany,
                    ConstraintName = $"FK_Employee_{column.Name}",
                    ColumnPairs = [new(employee.Columns[0].Id, column.Id)],
                    ExcludeFromGraphSave = column.Name == "MentorId",
                }
            );
        }

        return diagram;
    }
}
