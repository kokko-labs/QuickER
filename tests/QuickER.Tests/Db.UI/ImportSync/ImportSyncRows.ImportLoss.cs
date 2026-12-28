using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>DB の取り直しで落ちる線・種類の変わる線を、置き換えの確認が名指しする行</summary>
internal static partial class ImportSyncRows
{
    /// <summary>取り直しで線に起きること</summary>
    private sealed record LineLoss(
        string Slug,
        string Description,
        bool Named,
        Func<ErDiagram> Current,
        Func<IReadOnlyList<Entity>> Imported,
        bool ForeignKeyInDatabase = false,
        string? Text = null
    );

    private static IEnumerable<LineLoss> LineLosses()
    {
        foreach (var type in new[] { RelationshipType.ManyToMany, RelationshipType.OneToMany })
        {
            var slug = type == RelationshipType.ManyToMany ? "many-to-many" : "pairless";

            yield return new(
                $"{slug}-line-whose-table-is-gone",
                "片方の表が DB から消えて落ちる線を名指しする",
                true,
                () => Linked(type),
                () => [LossTable("Parent"), LossTable("Extra")]
            );
            yield return new(
                $"kept-{slug}-line",
                "両方の表が DB に残る線は落ちないので名指ししない",
                false,
                () => Linked(type),
                () => [LossTable("Parent"), LossTable("Child"), LossTable("Extra")]
            );
        }

        yield return new(
            "logical-line-whose-column-is-gone",
            "子の列が DB から消えて落ちる論理のリレーションを名指しする",
            true,
            () => Linked(RelationshipType.OneToMany, pair: true, logical: true),
            () => [LossTable("Parent"), TableOf("Child", Col("Id", "int", pk: true))]
        );
        yield return new(
            "one-to-one-line-that-becomes-one-to-many",
            "一意にするキーが図にも DB にも無い 1 対 1 が 1 対多に変わるとき、その線を名指しする",
            true,
            () => Linked(RelationshipType.OneToOne, pair: true),
            () => [LossTable("Parent"), LossTable("Child")],
            ForeignKeyInDatabase: true
        );
        yield return new(
            "line-of-qualified-name-beside-plain-name",
            "同じ表を指す 2 つの名前が図にあり、修飾した名前の表が消えるとき、その表に付いていた線を名指しする",
            true,
            () =>
            {
                var diagram = Linked(RelationshipType.ManyToMany);
                diagram.Entities[1].TableName = "dbo.Child";
                diagram.Entities.Add(LossTable("Child"));

                return diagram;
            },
            () => [LossTable("Parent"), LossTable("Child")]
        );
        yield return new(
            "qualified-table-beside-plain-name",
            "同じ表を指す 2 つの名前が図にあるとき、消えるほうの表を名指しする",
            true,
            () =>
                new ErDiagram
                {
                    TargetDbms = DialectNames.SqlServer,
                    Entities = { LossTable("Child"), LossTable("dbo.Child") },
                },
            () => [LossTable("Child")],
            Text: "- dbo.Child"
        );
        yield return new(
            "table-missing-from-database",
            "DB から消えた表は DB が決めるので、同じ表を指す名前が残るときの一覧には出さない",
            false,
            () =>
                new ErDiagram
                {
                    TargetDbms = DialectNames.SqlServer,
                    Entities = { LossTable("Child"), LossTable("dbo.Gone") },
                },
            () => [LossTable("Child")],
            Text: "dbo.Gone"
        );
    }

    private static IEnumerable<ScenarioRow<ImportSyncCase>> ImportLossRows()
    {
        foreach (var loss in LineLosses())
        {
            yield return Row(
                $"import-confirm-{loss.Slug}",
                loss.Description,
                [(ImportClean, Confirm)],
                async h =>
                {
                    var current = loss.Current();
                    var host = ImportSyncHarness.Host(current, target: DialectNames.SqlServer);
                    var line =
                        loss.Text
                        ?? $"{current.Entities[0].TableName} → {current.Entities[1].TableName}";
                    h.Dialogs.ConfirmResult = false;
                    var presenter = ImportSyncHarness.Presenter(host);
                    var imported = loss.Imported();
                    presenter.Result = Picked(
                        ImportSyncHarness.SyncProvider(
                            new SqlServerProvider(),
                            new SchemaImportResult
                            {
                                PrimaryKeyNames = [],
                                AutoIncrementColumns = [],
                                DatabaseObjects = [],
                                Entities = imported,
                                Relationships = loss.ForeignKeyInDatabase
                                    ? [ForeignKey(imported[0], imported[1], 1, null)]
                                    : [],
                            }
                        )
                    );

                    await h.RunImportAsync(host, presenter);

                    var message = h.Dialogs.ConfirmMessages.Should().ContainSingle().Subject;
                    message.Should().StartWith(DbStrings.Db_ImportReplaceConfirm);

                    if (loss.Named)
                    {
                        message.Should().Contain(line);
                    }
                    else
                    {
                        message.Should().NotContain(line);
                    }
                }
            );
        }
    }

    private static Entity LossTable(string name) =>
        TableOf(name, Col("Id", "int", pk: true), Col("ParentId", "int"));

    /// <summary>Parent と Child と、その間の 1 本の線の図</summary>
    private static ErDiagram Linked(RelationshipType type, bool pair = false, bool logical = false)
    {
        var parent = LossTable("Parent");
        var child = LossTable("Child");

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities = { parent, child },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = type,
                    IsLogical = logical,
                    ColumnPairs = pair ? [new(parent.Columns[0].Id, child.Columns[1].Id)] : [],
                },
            },
        };
    }
}
