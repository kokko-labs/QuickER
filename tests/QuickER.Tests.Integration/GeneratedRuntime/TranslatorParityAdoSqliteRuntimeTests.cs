using System;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityRuntimeTestsBase"/> の共通シナリオを、実ファイルの SQLite の
/// QuickER 版 Repository へ流す派生（Docker 不要＝CI で常時実行）。
/// </summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.TranslatorOperator, RuntimeTarget.AdoSqlite)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.AdoSqlite)]
public sealed class TranslatorParityAdoSqliteRuntimeTests
    : TranslatorParityRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    /// <inheritdoc />
    /// <remarks>
    /// SQLite は TimeSpan を文字列（<c>hh:mm:ss.fffffff</c>・1 日以上は <c>d.hh:mm:ss</c>）で持ち、順序比較は文字列の順で比べる。
    /// 0〜24 時間未満の値どうしなら数の順と一致するが、1 日の値との比較は文字列の順で割れる（docs の TimeSpan の既知の割り切り）。
    /// </remarks>
    protected override IReadOnlyDictionary<string, string> Known { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["time-out-of-day-less"] = OutOfDayOrdering,
            ["time-out-of-day-greater"] = OutOfDayOrdering,
            ["time-out-of-day-value-on-left"] = OutOfDayOrdering,
            ["offset-equals-same-instant-other-offset"] = OffsetText,
            ["offset-not-equals-same-instant-other-offset"] = OffsetText,
            ["offset-less-instant-order-differs-from-local"] = OffsetText,
            ["offset-greater-or-equal-instant"] = OffsetText,
            ["offset-value-on-left"] = OffsetText,
            ["offset-negated-equals"] = OffsetText,
            ["offset-in-mixed-offsets"] = OffsetText,
            [TranslatorParityPredicateRows.EqualsMethodNullableNull] = EqualsNullValue,
        };

    /// <summary>時差の違う DateTimeOffset との比較の割り切りの理由</summary>
    private const string OffsetText =
        "SQLite は DateTimeOffset を TEXT（yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm）で持ち、等値・IN・順序比較を TEXT の比較にするので、時差の違う値どうしは瞬間の比較と割れる（docs の DateTimeOffset の既知の割り切り。同じ時差の値どうしは C# と同じ）";

    /// <summary>1 日の値との順序比較の割り切りの理由</summary>
    private const string OutOfDayOrdering =
        "SQLite は TimeSpan を文字列で持ち、0〜24 時間未満の値どうしの順序比較だけが数の順と一致する。1 日の値（'1.00:00:00'）とは文字列の順で比べて割れる（docs の TimeSpan の既知の割り切り）";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, KnownRefusal> KnownRefusals =>
        QuickErTranslatorRefusals;

    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        await _db.ResetSchemaAsync(Ct);
        await _db.ApplyDdlAsync(TranslatorParityFixtureDefinition.Build(), Ct);

        return new ServiceCollection()
            .AddGeneratedSqliteRepositories(_db.ReadWriteCreateConnectionString)
            .BuildServiceProvider();
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        QuickER
            .Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.GeneratedSqliteRepositoryServiceCollectionExtensions.AddGeneratedSqliteRepositories(
                new ServiceCollection(),
                _db.ReadWriteCreateConnectionString
            )
            .BuildServiceProvider();

    /// <summary>
    /// 値オブジェクトなしの SQLite で、格納値の文字列が型の形式に合わないとき（Guid の列に Guid でない文字列）、
    /// 生 SQL のエンティティ取得は素の FormatException でなく、SQLite の文言の InvalidOperationException
    /// （内側が FormatException）で失敗する。CoerceScalar が変換を RawValueConverter へ委ね、失敗を包むため
    /// </summary>
    [Fact(
        DisplayName = "[SQLite] 生 SQL の取得で形式の合わない格納値は InvalidOperationException（内側 FormatException）になる"
    )]
    public async Task RawSqlEntity_MalformedStoredText_ThrowsInvalidOperationWithFormatInner()
    {
        var executor = new SqlExecutor(
            new SqlConnectionFactory(_db.ReadWriteCreateConnectionString)
        );
        await executor.ExecuteSqlAsync(
            "CREATE TABLE \"guid_probes\" (\"probe_id\" INTEGER NOT NULL PRIMARY KEY, \"session_id\" TEXT NOT NULL);",
            cancellationToken: Ct
        );
        await executor.ExecuteSqlAsync(
            "INSERT INTO \"guid_probes\" VALUES (1, 'not-a-guid');",
            cancellationToken: Ct
        );

        var read = async () =>
            await executor.QueryBySqlAsync<GuidProbeEntity>(
                "SELECT \"probe_id\", \"session_id\" FROM \"guid_probes\";",
                cancellationToken: Ct
            );

        var failure = (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).Which;
        failure.Message.Should().Contain("SQLite").And.Contain(nameof(Guid));
        failure.InnerException.Should().BeOfType<FormatException>();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>手書きの、Guid の列を素の CLR 型で受けるエンティティ</summary>
    [System.ComponentModel.DataAnnotations.Schema.Table("guid_probes")]
    public sealed class GuidProbeEntity : EntityBase
    {
        /// <summary>probe_id 列</summary>
        [System.ComponentModel.DataAnnotations.Key]
        [System.ComponentModel.DataAnnotations.Schema.Column("probe_id")]
        public int ProbeId { get; set; }

        /// <summary>session_id 列</summary>
        [System.ComponentModel.DataAnnotations.Schema.Column("session_id")]
        public Guid SessionId { get; set; }
    }
}
