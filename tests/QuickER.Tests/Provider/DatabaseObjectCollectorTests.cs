using System.Data.Common;
using System.Data.SqlTypes;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;

namespace QuickER.Tests.Provider;

/// <summary>「データベースにだけある物」の読み取りの、DB を使わずに決まる振る舞いを検証するテストクラス</summary>
/// <remarks>
/// 方言 × 物の形は実 DB の表（Integration の <c>DatabaseObjectImportRows</c>）が受け持つ。ここに置くのは、実 DB では起こせない形
/// （問い合わせが断られる・想定の外の NULL が返る・取り消される・対応の範囲の古い版）だけ。
/// </remarks>
public sealed class DatabaseObjectCollectorTests
{
    private const string ReadMessage = "the catalog cannot be read";

    /// <summary>読み取りの終わり方</summary>
    public enum Ending
    {
        /// <summary>全部を読めた</summary>
        Completed,

        /// <summary>途中で DB が断った</summary>
        Refused,

        /// <summary>想定の外の NULL を読んだ（SQL Server のほかのドライバ）</summary>
        UnexpectedNull,

        /// <summary>想定の外の NULL を読んだ（SQL Server のドライバ）</summary>
        UnexpectedNullInSqlServer,

        /// <summary>取り消しを、ドライバが DB の例外で知らせた</summary>
        CanceledAsDatabaseError,

        /// <summary>取り消しの例外</summary>
        Canceled,

        /// <summary>プログラムの誤り</summary>
        Defect,
    }

    [Theory(
        DisplayName = "一覧の読み取り: DB が断ったときと想定の外の NULL を読んだときだけ、読めた分も捨てて警告 1 件で続ける（取り消しとほかの誤りは伝える）"
    )]
    [InlineData(Ending.Completed, false)]
    [InlineData(Ending.Refused, false)]
    [InlineData(Ending.UnexpectedNull, false)]
    [InlineData(Ending.UnexpectedNullInSqlServer, false)]
    [InlineData(Ending.CanceledAsDatabaseError, true)]
    [InlineData(Ending.Canceled, true)]
    [InlineData(Ending.Defect, true)]
    public async Task ReadAsync_ReportsOnlyUnreadableCatalogs(Ending ending, bool throws)
    {
        using var cancellation = new CancellationTokenSource();
        var table = new SchemaTableEntry
        {
            Entity = new Entity { TableName = "t" },
            Key = "t",
        };
        var warnings = new List<SchemaImportWarning>();

        var read = () =>
            DatabaseObjectCollector.ReadAsync(
                new Dictionary<string, SchemaTableEntry>(SchemaTableEntry.KeyComparer)
                {
                    ["t"] = table,
                },
                async objects =>
                {
                    objects.AddTrigger(objects.Find("t")!, "tr");
                    await Task.Yield();

                    switch (ending)
                    {
                        case Ending.Refused:
                            throw new RefusedException();
                        case Ending.UnexpectedNull:
                            throw new InvalidCastException(ReadMessage);
                        case Ending.UnexpectedNullInSqlServer:
                            throw new SqlNullValueException(ReadMessage);
                        case Ending.CanceledAsDatabaseError:
                            await cancellation.CancelAsync();
                            throw new RefusedException();
                        case Ending.Canceled:
                            throw new OperationCanceledException();
                        case Ending.Defect:
                            throw new InvalidOperationException();
                    }
                },
                warnings,
                cancellation.Token
            );

        if (throws)
        {
            await read.Should().ThrowAsync<Exception>();
            warnings.Should().BeEmpty();
            return;
        }

        var result = await read();

        if (ending == Ending.Completed)
        {
            result.Should().ContainSingle().Which.Objects.Should().ContainSingle();
            warnings.Should().BeEmpty();
            return;
        }

        result.Should().BeNull("一部だけを出すと、読めなかった物が DB に無いように見える");
        var warning = warnings.Should().ContainSingle().Subject;
        warning.Kind.Should().Be(SchemaImportWarningKind.DatabaseObjectsUnavailable);
        warning.Detail.Should().Be(ReadMessage);
    }

    [Theory(
        DisplayName = "MySQL の CHECK 制約を問い合わせる版は 8.0.16 から（前の版はカタログに列が無い）"
    )]
    [InlineData("8.0.15", false)]
    [InlineData("8.0.16", true)]
    [InlineData("8.0.36-0ubuntu0.22.04.1", true)]
    [InlineData("8.0.9-log", false)]
    [InlineData("8.4.0", true)]
    [InlineData("10.0.1", true)]
    [InlineData("5.7.44", false)]
    [InlineData("8.0", false)]
    [InlineData("", false)]
    [InlineData("unknown", false)]
    public void HasCheckConstraints_StartsAt8016(string serverVersion, bool expected) =>
        MySqlDatabaseObjectReader.HasCheckConstraints(serverVersion).Should().Be(expected);

    private sealed class RefusedException() : DbException(ReadMessage);
}
