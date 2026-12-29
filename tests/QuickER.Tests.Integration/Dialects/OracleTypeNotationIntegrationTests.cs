using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Oracle;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// Oracle で「同期しても消えない差分」が出ないこと（型表記の閉包・Oracle が持たない参照アクション）を
/// 実 DB で確かめる統合テスト
/// </summary>
[Trait("Category", "Integration")]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class OracleTypeNotationIntegrationTests(OracleContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 選択肢と TryFormat の全表記で表を作って取り込み直すと、正規化した図の表記と取込の表記が一致し、
    /// 差分に AlterColumn が残らないことを検証する（判定の本体は <see cref="TypeNotationClosure"/>）
    /// </summary>
    [Fact(DisplayName = "[Integration] Oracle: 選択肢と TryFormat の全表記で同期→再取込→差分 0")]
    public async Task TypeNotation_IsClosedUnderSyncAndImport()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var provider = new OracleProvider();
        // 選択肢と TryFormat の表記に加え、指摘で実際に食い違った綴り（図に手で書かれ得る別表記）も確かめる
        var types = TypeNotationClosure
            .CandidateTypes(provider.TypeCatalog, TypeNotationClosure.DefaultSamples)
            .Concat([
                "TIMESTAMP",
                "TIMESTAMP WITH TIME ZONE",
                "TIMESTAMP WITH LOCAL TIME ZONE",
                "INTEGER",
                "SMALLINT",
                "NUMBER(10,0)",
                "NUMBER(*)",
                "FLOAT",
                // 型カタログが解析する非推奨の型も、取込の表記のまま閉じること（LONG は 1 表に 1 列までで、表は型ごとに作る）
                "LONG",
                "LONG RAW",
                // 型カタログが解析しない行の番号の型。既定の長さを書いた UROWID(4000) は正規化が UROWID へ寄せないので入れない
                "ROWID",
                "UROWID",
                "UROWID(1)",
                "UROWID(100)",
                "UROWID(3999)",
            ])
            // 型名の別名の全部（表に別名を足せば実 DB でも確かめる）。長さを省いた可変長の文字列は Oracle が断るので、長さを付ける
            .Concat(
                OracleTypeNotation.TypeNameAliases.Select(alias =>
                    alias.Value.Name is "VARCHAR2" or "NVARCHAR2" ? $"{alias.Key}(10)" : alias.Key
                )
            )
            // 引数を付けるか省いた別表記・単位語・空白だけが違う別表記・区間の桁
            .Concat([
                "DECIMAL(10)",
                "DECIMAL(10,0)",
                "DECIMAL(10,2)",
                "DECIMAL(10,-2)",
                "DECIMAL(*)",
                "DECIMAL(*,0)",
                "DEC(*,2)",
                "NUMERIC(10,2)",
                "DEC( 10 , 2 )",
                "double  precision",
                "CHAR",
                "NCHAR",
                "CHARACTER(10)",
                "NATIONAL CHARACTER(10)",
                "NATIONAL CHAR(10)",
                "VARCHAR(10 CHAR)",
                "CHARACTER VARYING(10 BYTE)",
                "VARCHAR2(50 BYTE)",
                "VARCHAR2(50 CHAR)",
                "VARCHAR2( 50 CHAR )",
                "VARCHAR2(50  CHAR)",
                "CHAR(10 BYTE)",
                "CHAR(10 CHAR)",
                "VARCHAR2 (50)",
                "VARCHAR2( 50 )",
                "RAW (16)",
                "FLOAT ( 63 )",
                "LONG  RAW",
                "INTERVAL DAY TO SECOND",
                "INTERVAL DAY(3) TO SECOND",
                "INTERVAL DAY TO SECOND(3)",
                "INTERVAL DAY (3) TO SECOND ( 0 )",
                "INTERVAL YEAR TO MONTH",
                "INTERVAL YEAR ( 4 ) TO MONTH",
            ])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await TypeNotationClosure.AssertClosedAsync(
            provider,
            fixture.ToDbConnectionSettings(),
            types,
            "tn_",
            Ct
        );
    }

    /// <summary>
    /// ON UPDATE と ON DELETE SET DEFAULT を持つ図を同期しても、取り込み直した後の差分に外部キーの項目が
    /// 残らないことを検証する
    /// </summary>
    /// <remarks>
    /// Oracle はどちらも持たないので DDL・同期は句を省いて外部キーを作る。比べるときに図のそれらを
    /// NO ACTION へ畳まないと、DB は NO ACTION のまま差分が出続け、既定どおり追加だけを選ぶと同じ名前の
    /// 外部キーで ORA-02275 になる。表せる ON DELETE CASCADE は畳まずに比べる（同期で DB に入るので差分 0）。
    /// </remarks>
    [Fact(
        DisplayName = "[Integration] Oracle: ON UPDATE・ON DELETE SET DEFAULT の図を同期しても外部キーの差分が残らない"
    )]
    public async Task UnsupportedReferentialActions_LeaveNoForeignKeyDiff()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var parent = new Entity
        {
            TableName = "FKA_PARENT",
            Columns =
            {
                new Column
                {
                    Name = "ID",
                    DataType = "NUMBER(10)",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        var child = new Entity
        {
            TableName = "FKA_CHILD",
            Columns =
            {
                new Column
                {
                    Name = "ID",
                    DataType = "NUMBER(10)",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column { Name = "P1", DataType = "NUMBER(10)" },
                new Column { Name = "P2", DataType = "NUMBER(10)" },
            },
        };
        List<Relationship> relationships =
        [
            new()
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                ConstraintName = "FK_FKA_UPDATE",
                OnDelete = ForeignKeyReferentialAction.Cascade,
                OnUpdate = ForeignKeyReferentialAction.Cascade,
            },
            new()
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[2].Id)],
                ConstraintName = "FK_FKA_SETDEFAULT",
                OnDelete = ForeignKeyReferentialAction.SetDefault,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            },
        ];

        var provider = new OracleProvider();
        var settings = fixture.ToDbConnectionSettings();
        var connectionString = provider.BuildConnectionString(settings);
        var live = await provider.SchemaImporter.ImportAsync(
            connectionString,
            tableSchema: null,
            60,
            Ct
        );
        var create = new SchemaDiffService().Compute(
            live.Entities,
            live.Relationships,
            [parent, child],
            relationships,
            provider.GetSyncCapabilities(null),
            live.AutoIncrementColumns
        );

        foreach (var item in create.Items)
        {
            item.IsSelected = true;
        }

        var script = provider.SyncScriptBuilder.Build(
            new SyncPlanner().BuildPlan(
                create.Items,
                provider.GetSyncCapabilities(null),
                new SyncPlanContext
                {
                    LiveEntities = live.Entities,
                    LiveRelationships = live.Relationships,
                }
            )
        );
        var result = await provider.SyncExecutor.ExecuteAsync(settings, script, Ct);
        result.Committed.Should().BeTrue($"同期に失敗: {result.Error}\n{script}");

        var reimported = await provider.SchemaImporter.ImportAsync(
            connectionString,
            tableSchema: null,
            60,
            Ct
        );
        reimported
            .Relationships.Single(r => r.ConstraintName == "FK_FKA_UPDATE")
            .OnDelete.Should()
            .Be(ForeignKeyReferentialAction.Cascade, "表せる ON DELETE CASCADE は DB に入ること");

        var after = new SchemaDiffService().Compute(
            reimported.Entities,
            reimported.Relationships,
            [parent, child],
            relationships,
            provider.GetSyncCapabilities(null),
            reimported.AutoIncrementColumns
        );

        after
            .Items.Where(i =>
                i.Kind
                    is SchemaDiffKind.AddForeignKey
                        or SchemaDiffKind.DropForeignKey
                        or SchemaDiffKind.AlterForeignKey
            )
            .Select(i => i.Description)
            .Should()
            .BeEmpty("Oracle が持たない参照アクションは、同期した後の差分に残らないこと");
    }
}
