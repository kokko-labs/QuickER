using AwesomeAssertions;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using Xunit;
using SqliteMetadata = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.EntitySaveMetadata;
using SqlServerMetadata = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.EntitySaveMetadata;

namespace QuickER.Tests.GeneratedTranslatorParityFixture;

/// <summary>
/// 更新できる列が 1 本も無い表の UPDATE 文と、SQL Server の書き込みの文の形（自分の行数・版の読み戻し・自分のトランザクション）を固定する単体テスト
/// </summary>
/// <remarks>
/// <para>
/// 実 DB での更新・版の照合は <c>TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests</c> が固定する。
/// </para>
/// <para>
/// 版を読み戻す書き込みが自分のトランザクションで包まれていること（包みを外すと、自動コミットの書き込みの後の読み戻しが、
/// 間に書いた他者の版を自分の版として読む）は、実 DB では隙間に他者を割り込ませられず赤にできないので、文の形で固定する。
/// 行数を変数へ取らずに読み戻しの条件で <c>@@ROWCOUNT</c> を読む形も、ここで赤になる。
/// </para>
/// </remarks>
public sealed class UpdateSqlWithoutAssignableColumnsTests
{
    /// <summary>自分のトランザクションの包みの前半</summary>
    private const string OwnTransactionStart =
        "DECLARE @quicker_xact_abort int = @@OPTIONS & 16384; SET XACT_ABORT ON; BEGIN TRY BEGIN TRANSACTION; ";

    /// <summary>自分のトランザクションの包みの後半（失敗でも成功でも XACT_ABORT を元へ戻す）</summary>
    private const string OwnTransactionEnd =
        " COMMIT TRANSACTION; END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION; IF @quicker_xact_abort = 0 SET XACT_ABORT OFF; THROW; END CATCH; IF @quicker_xact_abort = 0 SET XACT_ABORT OFF;";

    [Fact(DisplayName = "キー列だけの表の UPDATE はキー列を自分自身へ代入する（両方言）")]
    public void KeyOnlyTable_AssignsTheKeyToItself()
    {
        SqlServerMetadata
            .For(typeof(TagEntity))
            .UpdateSql.Should()
            .Be(
                "UPDATE [tags] SET [name] = [name] WHERE [name] = @key_id; SET @quicker_row_count = @@ROWCOUNT;"
            );
        SqliteMetadata
            .For(typeof(TagEntity))
            .UpdateSql.Should()
            .Be("UPDATE \"tags\" SET \"name\" = \"name\" WHERE \"name\" = @key_id;");
    }

    [Fact(
        DisplayName = "SQL Server の版つきの表は、キー列の自己代入のまま版の照合と読み戻しを保ち、自分で書く形だけを包む"
    )]
    public void VersionOnlyTable_KeepsTheGuardAndReadsTheVersionBack()
    {
        var metadata = SqlServerMetadata.For(typeof(VersionedTagEntity));
        const string versionedUpdate =
            "UPDATE [versioned_tags] SET [name] = [name] WHERE [name] = @key_id AND [row_ver] = @original_row_version; SET @quicker_row_count = @@ROWCOUNT; SELECT @quicker_row_version = [row_ver] FROM [versioned_tags] WHERE @quicker_row_count = 1 AND [name] = @key_id;";
        const string forcedUpdate =
            "UPDATE [versioned_tags] SET [name] = [name] WHERE [name] = @key_id; SET @quicker_row_count = @@ROWCOUNT; SELECT @quicker_row_version = [row_ver] FROM [versioned_tags] WHERE @quicker_row_count = 1 AND [name] = @key_id;";
        const string insert =
            "INSERT INTO [versioned_tags] ([name]) VALUES (@Name); SET @quicker_row_count = @@ROWCOUNT; SELECT @quicker_row_version = [row_ver] FROM [versioned_tags] WHERE @quicker_row_count = 1 AND [name] = @Name;";

        metadata.UpdateVersionedEnlistedSql.Should().Be(versionedUpdate);
        metadata
            .UpdateVersionedSql.Should()
            .Be(OwnTransactionStart + versionedUpdate + OwnTransactionEnd);
        metadata.UpdateForcedEnlistedSql.Should().Be(forcedUpdate);
        metadata
            .UpdateForcedSql.Should()
            .Be(OwnTransactionStart + forcedUpdate + OwnTransactionEnd);
        metadata.InsertReturningEnlistedSql.Should().Be(insert);
        metadata.InsertReturningSql.Should().Be(OwnTransactionStart + insert + OwnTransactionEnd);
        metadata
            .DeleteVersionedSql.Should()
            .Be(
                "DELETE FROM [versioned_tags] WHERE [name] = @id AND [row_ver] = @original_row_version; SET @quicker_row_count = @@ROWCOUNT;"
            );
    }

    [Fact(DisplayName = "更新できる列がある表の UPDATE は従来どおりその列だけを代入する")]
    public void TableWithAssignableColumns_IsUnchanged()
    {
        var metadata = SqlServerMetadata.For(typeof(OrderEntity));
        metadata
            .UpdateSql.Should()
            .Be(
                "UPDATE [order] SET [group] = @Group WHERE [order_id] = @key_id; SET @quicker_row_count = @@ROWCOUNT;"
            );
        metadata
            .DeleteSql.Should()
            .Be("DELETE FROM [order] WHERE [order_id] = @id; SET @quicker_row_count = @@ROWCOUNT;");
    }
}
