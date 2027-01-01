using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>同期が変えるテーブルの、データベースにだけある物を画面に出す行</summary>
/// <remarks>一覧が差分・計画・スクリプトへ影響しないことは、不変条件 30 がどの行の手の後にも見る。</remarks>
internal static partial class ImportSyncRows
{
    /// <summary>同期が変えるテーブルの物の行</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncObjectRows() =>
        [
            .. SyncObjectConfirmRows(),
            .. SyncObjectStoppedRows(),
            .. new (
                string Id,
                string Description,
                string? DefaultSchema,
                string[] Diagram,
                string[] Database,
                string[] Names,
                string[] Expected
            )[]
            {
                (
                    "same-name-once-in-order",
                    "名前の並びの順に、同じ表を重ねずに引き、挙げていない表は引かない",
                    null,
                    ["A", "B", "C"],
                    ["A", "B", "C"],
                    ["C", "A", "C"],
                    ["C", "A"]
                ),
                (
                    "default-schema-in-diagram",
                    "図が既定のスキーマを書いた表は、図の名前からも DB の名前からも同じ表に着く",
                    "dbo",
                    ["dbo.Orders"],
                    ["Orders"],
                    ["dbo.Orders", "Orders"],
                    ["Orders"]
                ),
                (
                    "other-schema",
                    "既定でないスキーマを書いた表は、同じ名前の既定のスキーマの表と取り違えない",
                    "dbo",
                    ["sales.Orders", "Orders"],
                    ["Orders", "sales.Orders"],
                    ["sales.Orders"],
                    ["sales.Orders"]
                ),
                (
                    "both-spellings-in-diagram",
                    "図に Orders と dbo.Orders の両方があれば、DB に相手の無い方（足す表）では何も引かない",
                    "dbo",
                    ["dbo.Orders", "Orders"],
                    ["Orders"],
                    ["dbo.Orders"],
                    []
                ),
                (
                    "case-differs",
                    "大文字小文字だけが違う名前は、図の名前からも DB の名前からも同じ表に着く",
                    null,
                    ["orders"],
                    ["ORDERS"],
                    ["orders", "ORDERS"],
                    ["ORDERS"]
                ),
                (
                    "dropped-table",
                    "図に無い表（消す表）は DB の名前で引く",
                    "dbo",
                    ["A"],
                    ["A", "Gone"],
                    ["Gone"],
                    ["Gone"]
                ),
                (
                    "dropped-table-differs-only-in-case",
                    "大文字小文字だけが違う 2 つの表の片方を消すとき、残す方の物を引かない",
                    null,
                    ["Dup"],
                    ["Dup", "dup"],
                    ["dup"],
                    ["dup"]
                ),
                (
                    "gone-table-differs-only-in-case",
                    "先に消した表と大文字小文字だけが違う表が残っていても、変えていない残った表の物を引かない",
                    null,
                    ["Dup"],
                    ["Dup"],
                    ["dup"],
                    []
                ),
                (
                    "added-table-differs-only-in-case",
                    "大文字小文字だけが違う表を足すとき、DB に在る方の物を引かない",
                    null,
                    ["Dup", "dup"],
                    ["dup"],
                    ["Dup"],
                    []
                ),
                (
                    "table-already-gone",
                    "途中で止まった同期が先に消した表は、読み直した DB に無いので何も引かない",
                    "dbo",
                    ["A"],
                    ["A"],
                    ["Gone", "A"],
                    ["A"]
                ),
                (
                    "table-already-added",
                    "途中で止まった同期が先に足した表は、読み直した DB に在るので引く",
                    "dbo",
                    ["dbo.Added", "A"],
                    ["A", "Added"],
                    ["dbo.Added"],
                    ["Added"]
                ),
            }.Select(shape =>
                Row(
                    $"sync-dialog-objects-lookup-{shape.Id}",
                    shape.Description,
                    [(SyncDiff, Select)],
                    _ =>
                    {
                        Entity[] database = [.. shape.Database.Select(name => TableOf(name))];

                        SchemaDatabaseObjects
                            .ForTableNames(
                                [
                                    .. database.Select(table => new SchemaTableObjects(
                                        table,
                                        [Index($"ix_{table.TableName}")]
                                    )),
                                ],
                                shape.Names,
                                [.. shape.Diagram.Select(name => TableOf(name))],
                                database,
                                shape.DefaultSchema
                            )!
                            .Select(item => $"{item.Table.TableName}: {item.Objects.Single().Name}")
                            .Should()
                            .Equal(shape.Expected.Select(name => $"{name}: ix_{name}"));
                    }
                )
            ),
            Row(
                "sync-dialog-objects-lookup-unread-and-none",
                "一覧を読めなければ「読んでいない」を返し、物の無い表だけか、DB に在る表を挙げていなければ空を返す",
                [(SyncDiff, Select)],
                _ =>
                {
                    Entity[] tables = [TableOf("A")];

                    SchemaDatabaseObjects
                        .ForTableNames(null, ["A"], tables, tables, null)
                        .Should()
                        .BeNull();
                    SchemaDatabaseObjects
                        .ForTableNames([], ["A"], tables, tables, null)
                        .Should()
                        .BeEmpty();
                    SchemaDatabaseObjects
                        .ForTableNames(null, ["Added"], tables, tables, null)
                        .Should()
                        .BeEmpty("足す表だけなら、読めなかった物は無い");
                }
            ),
        ];
}
