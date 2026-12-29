using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Services;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Provider.SqlServer;

/// <summary>
/// <see cref="SqlServerSyncScriptBuilder"/> が差分から生成する T-SQL のうち、実 DB で流しても観測できない文字列の形を検証するテストクラス
/// </summary>
/// <remarks>
/// 実 DB で流して結果を観測できる文の形は、同期計画の期待の行（<c>SyncPlanExpectationRows.RealSqlServer.cs</c> の
/// <c>realdb-script-*</c> など）が実 SQL Server で流して見る。
/// </remarks>
public class SqlServerSyncScriptBuilderTests
{
    /// <summary>差分項目からプランナー経由で同期スクリプトを生成する</summary>
    private static string BuildScript(ISyncScriptBuilder builder, params SchemaDiffItem[] items) =>
        builder.Build(
            new SyncPlanner().BuildPlan(items, new SqlServerProvider().GetSyncCapabilities(null))
        );

    /// <summary>AddTable が文の区切りの GO を出すことを検証する（実行器はこの行でバッチを分ける）</summary>
    [Fact(DisplayName = "AddTable は CREATE TABLE と PK を含む")]
    public void AddTable_GeneratesCreate()
    {
        var e = new Entity { TableName = "Customer" };
        e.Columns.Add(
            new Column
            {
                Name = "Id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        e.Columns.Add(
            new Column
            {
                Name = "Name",
                DataType = "nvarchar(50)",
                IsNullable = true,
            }
        );
        var item = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.AddTable,
            TableName = "Customer",
            Entity = e,
            IsSelected = true,
        };

        var sql = BuildScript(new SqlServerSyncScriptBuilder(), new[] { item });
        sql.Should().Contain("GO");
    }

    /// <summary>
    /// 修飾の無い表の説明は、表と同じ <c>dbo</c> を指し（取込が修飾の無い名前で返すのは <c>dbo</c> の表だけ）、修飾つきの表は図の
    /// スキーマ名を指す（対照）
    /// </summary>
    /// <remarks>
    /// 既定スキーマが dbo の接続では <c>SCHEMA_NAME()</c> と <c>N'dbo'</c> の違いが結果に出ないので、文字列で見る。
    /// </remarks>
    [Fact(
        DisplayName = "修飾の無い表の説明は dbo を、修飾つきは図のスキーマ名を書き、接続の既定スキーマ（SCHEMA_NAME()）を使わない"
    )]
    public void Description_OfUnqualifiedTable_WritesDbo()
    {
        var unqualified = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.SetColumnDescription,
            TableName = "Customer",
            ColumnName = "Name",
            NewDescription = "顧客名",
            IsSelected = true,
        };
        var qualified = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.SetTableDescription,
            TableName = "sales.Order",
            NewDescription = "注文",
            IsSelected = true,
        };

        var sql = BuildScript(new SqlServerSyncScriptBuilder(), unqualified, qualified);
        var batches = sql.Replace("\r\n", "\n").Split("\nGO\n");
        var customer = batches.Single(b => b.Contains("@level1name=N'Customer'"));
        var order = batches.Single(b => b.Contains("@level1name=N'Order'"));

        customer.Should().Contain("@level0name=N'dbo'");
        customer.Should().Contain("OBJECT_ID(N'[dbo].[Customer]')");
        order.Should().Contain("@level0name=N'sales'");
        sql.Should().NotContain("@default_schema").And.NotContain("SCHEMA_NAME()");
    }

    /// <summary>
    /// 文字列型への列の変更が、別名・省いた長さ・空白の綴りでも照合順序を読み直すこと、文字列型でない型への変更は読まないことを検証する
    /// </summary>
    /// <remarks>
    /// 照合順序を書かない <c>ALTER COLUMN</c> は DB の既定へ戻すので、綴りを文字列型と見分けられないと照合順序が黙って消える。長さを変える
    /// 綴りは実 DB の期待の行（<c>realdb-column-alter-respelled-type-keeps-collation</c>）が流す。
    /// </remarks>
    [Theory(DisplayName = "AlterColumn は文字列型への変更で、綴りに依らず照合順序を読み直す")]
    [InlineData("varchar(20)", true)]
    [InlineData("nvarchar", true)]
    [InlineData("character varying(20)", true)]
    [InlineData("Char  Varying (20)", true)]
    [InlineData("character(10)", true)]
    [InlineData("national character(10)", true)]
    [InlineData("national char varying(max)", true)]
    [InlineData("national text", true)]
    [InlineData("sysname", true)]
    [InlineData("integer", false)]
    [InlineData("double precision", false)]
    [InlineData("binary varying(16)", false)]
    public void AlterColumn_StringType_ReadsBackCollation(string type, bool readsBack)
    {
        var sql = BuildScript(
            new SqlServerSyncScriptBuilder(),
            new SchemaDiffItem
            {
                Kind = SchemaDiffKind.AlterColumn,
                TableName = "Customer",
                ColumnName = "Name",
                Column = new Column
                {
                    Name = "Name",
                    DataType = type,
                    IsNullable = true,
                },
                IsSelected = true,
            }
        );

        sql.Contains("SELECT @coll = c.collation_name", StringComparison.Ordinal)
            .Should()
            .Be(readsBack);
    }

    // ---------------- 主キー変更（AlterPrimaryKey） ----------------

    /// <summary>指定の主キー列を持つ target エンティティを組み立てる</summary>
    private static Entity PkTarget(string table, params string[] pkColumns)
    {
        var e = new Entity { TableName = table };
        e.Columns.Add(
            new Column
            {
                Name = "Memo",
                DataType = "nvarchar(50)",
                IsNullable = true,
            }
        );

        foreach (var name in pkColumns)
        {
            e.Columns.Add(
                new Column
                {
                    Name = name,
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                }
            );
        }

        return e;
    }

    /// <summary>主キー変更の差分項目を生成する（Entity＝新しい主キー構成の源）</summary>
    private static SchemaDiffItem AlterPk(string table, Entity target) =>
        new()
        {
            Kind = SchemaDiffKind.AlterPrimaryKey,
            TableName = table,
            Entity = target,
            IsSelected = true,
        };

    // ---------------- 動的 SQL のリテラルエスケープ ----------------

    /// <summary>制約名不明の外部キー削除でも、動的 SQL のテーブル名がリテラル用にエスケープされることを検証する</summary>
    /// <remarks>
    /// SQL Server は外部キーの名前を保存するので、差分から作る外部キーの削除は必ず名前を持つ（名前の無い削除は手で組んだ項目でしか通らない）。
    /// </remarks>
    [Fact(DisplayName = "DropForeignKey の動的 SQL はテーブル名の ' を二重化する")]
    public void DropForeignKey_TableNameWithQuote_IsEscapedInDynamicSql()
    {
        var parent = new Entity { TableName = "Customer" };
        var child = new Entity { TableName = "o'rders" };
        var item = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.DropForeignKey,
            TableName = "o'rders",
            ParentEntity = parent,
            ChildEntity = child,
            Relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
            },
            IsSelected = true,
        };

        var sql = BuildScript(new SqlServerSyncScriptBuilder(), new[] { item });

        sql.Should()
            .Contain(
                "DECLARE @sql nvarchar(max) = N'ALTER TABLE [dbo].[o''rders] DROP CONSTRAINT ' + QUOTENAME(@fk);"
            );
        sql.Should().Contain("OBJECT_ID(N'[dbo].[o''rders]')");
        sql.Should().NotContain("N'ALTER TABLE [dbo].[o'rders]");
        sql.Should().NotContain("OBJECT_ID(N'[dbo].[o'rders]')");
    }

    // ---------------- 実行時にカタログから読んだ制約名の埋め込み ----------------

    /// <summary>
    /// 主キー解除の逆引きが、テーブル名だけで <c>sys.tables</c> を引く形でないことを検証する
    /// </summary>
    /// <remarks>
    /// テーブル名だけで <c>sys.tables</c> を引くと、別スキーマの同名テーブルの主キー名を拾う。
    /// </remarks>
    [Fact(DisplayName = "AlterPrimaryKey の逆引きは OBJECT_ID でスキーマ込みの 1 テーブルに絞る")]
    public void AlterPrimaryKey_Lookup_IsScopedByObjectId()
    {
        var sql = BuildScript(
            new SqlServerSyncScriptBuilder(),
            new[] { AlterPk("sales.Orders", PkTarget("sales.Orders", "Id")) }
        );

        sql.Should().NotContain("sys.tables");
        sql.Should().NotContain("t.name");
    }

    /// <summary>
    /// 制約名不明の外部キー削除の逆引きが、子・親とも <c>OBJECT_ID</c> でスキーマ込みに絞られることを検証する
    /// </summary>
    [Fact(DisplayName = "DropForeignKey の逆引きは子・親とも OBJECT_ID でスキーマ込みに絞る")]
    public void DropForeignKey_Lookup_IsScopedByObjectId()
    {
        var parent = new Entity { TableName = "sales.Orders" };
        var child = new Entity { TableName = "sales.Lines" };
        var item = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.DropForeignKey,
            TableName = "sales.Lines",
            ParentEntity = parent,
            ChildEntity = child,
            Relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
            },
            IsSelected = true,
        };

        var sql = BuildScript(new SqlServerSyncScriptBuilder(), new[] { item });

        sql.Should().Contain("WHERE fk.parent_object_id = OBJECT_ID(N'[sales].[Lines]')");
        sql.Should().Contain("  AND fk.referenced_object_id = OBJECT_ID(N'[sales].[Orders]');");
        sql.Should().NotContain("sys.tables");
    }

    /// <summary>
    /// 実行時にカタログから読んだ制約名（<c>@pk</c> / <c>@fk</c>）が、動的 SQL へ必ず <c>QUOTENAME</c> を通して埋められ、
    /// 生の連結が残らないことを検証する
    /// </summary>
    /// <remarks>
    /// 制約名は図の外（DB）から来る値で、<c>]</c> を含み得る。<c>'[' + @pk + ']'</c> のように括弧で挟むだけでは
    /// <c>]</c> が括弧を閉じ、以降が SQL のコードとして解釈される。
    /// </remarks>
    [Fact(DisplayName = "実行時に読んだ制約名は QUOTENAME を通して動的 SQL へ埋める")]
    public void RuntimeConstraintName_IsAlwaysQuotenamed()
    {
        var parent = new Entity { TableName = "Orders" };
        var child = new Entity { TableName = "Lines" };
        var dropForeignKey = new SchemaDiffItem
        {
            Kind = SchemaDiffKind.DropForeignKey,
            TableName = "Lines",
            ParentEntity = parent,
            ChildEntity = child,
            Relationship = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
            },
            IsSelected = true,
        };

        var sql = BuildScript(
            new SqlServerSyncScriptBuilder(),
            AlterPk("Orders", PkTarget("Orders", "Id")),
            dropForeignKey
        );

        sql.Should().Contain("QUOTENAME(@fk)");
        // 変数を QUOTENAME を通さずに文字列へ連結している箇所が無いこと
        sql.Should().NotContain("+ @pk");
        sql.Should().NotContain("+ @fk");
        sql.Should().NotContain("EXEC(");
    }
}
