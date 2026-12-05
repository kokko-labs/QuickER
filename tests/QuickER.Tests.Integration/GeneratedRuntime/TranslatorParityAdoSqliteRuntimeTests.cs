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
/// QuickER 版 Repository へ流す派生（Docker 不要＝CI で常時実行）
/// </summary>
[Trait("Category", "Integration")]
[RuntimeCell(RuntimeFeatures.TranslatorOperator, RuntimeTarget.AdoSqlite)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.AdoSqlite)]
public sealed class TranslatorParityAdoSqliteRuntimeTests
    : TranslatorParityRuntimeTestsBase,
        IDisposable
{
    private readonly SqliteTempDatabase _db = CreateDatabase();

    /// <summary>この派生が使う一時 DB を作る（スキーマ準備の接続も軽いジャーナルで開く）</summary>
    /// <remarks>
    /// <para>
    /// xunit は Theory の行ごとにクラスを作り直すので、各行は新しい DB に DDL を当ててシードを入れる。DDL は CREATE TABLE
    /// ごと、シードは 1 行ごとに自動コミットし、既定のジャーナルではそのたびに fsync するので、行の時間の大半がそこに掛かる。
    /// スキーマ準備とリポジトリの接続はどちらも <see cref="SqliteLightJournal"/> で開く（<c>tests/QuickER.Tests/TestSupport/CLAUDE.md</c>
    /// 「SQLite のテストの DB」）。
    /// </para>
    /// <para>
    /// DB の作り方と下の 2 つの登録は、<see cref="SqliteLightJournalTests"/> の行も呼んで、開いた接続が軽いジャーナルであることを確かめる。
    /// </para>
    /// </remarks>
    internal static SqliteTempDatabase CreateDatabase() =>
        SqliteTempDatabase.Create(lightJournal: true);

    /// <summary>QuickER 版 Repository を、軽いジャーナルの接続ファクトリで登録したコンテナを作る</summary>
    /// <remarks>接続ファクトリは <c>AddSingleton</c> の後勝ちなので、生成の登録の後で差し替える。</remarks>
    internal static ServiceProvider BuildRepositoryProvider(string connectionString) =>
        new ServiceCollection()
            .AddGeneratedSqliteRepositories(connectionString)
            .AddSingleton<ISqlConnectionFactory>(
                _ => new LightJournalTranslatorParityConnectionFactory(connectionString)
            )
            .BuildServiceProvider();

    /// <summary>値オブジェクトの図の QuickER 版 Repository を、軽いジャーナルの接続ファクトリで登録したコンテナを作る</summary>
    internal static ServiceProvider BuildValueObjectProvider(string connectionString) =>
        QuickER
            .Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.GeneratedSqliteRepositoryServiceCollectionExtensions.AddGeneratedSqliteRepositories(
                new ServiceCollection(),
                connectionString
            )
            .AddSingleton<QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.ISqlConnectionFactory>(
                _ => new LightJournalTranslatorParityVoConnectionFactory(connectionString)
            )
            .BuildServiceProvider();

    /// <inheritdoc />
    /// <remarks>
    /// SQLite は TimeSpan を文字列（<c>hh:mm:ss.fffffff</c>・1 日以上は <c>d.hh:mm:ss</c>）で持ち、順序比較は文字列の順で比べる。
    /// 0〜24 時間未満の値どうしなら数の順と一致するが、1 日の値との比較は文字列の順で割れる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の TimeSpan の既知の割り切り）。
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
            ["wide-column-float-equals"] = SingleFloatColumnCast,
        }
            .Concat(QuickErNegatedCompositeKnown)
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>整数の列の側の (float) の行が割れる理由（SQLite に単精度の型が無い）</summary>
    private const string SingleFloatColumnCast =
        "SQLite には単精度の型が無いので、整数の列の側の (float) は REAL（倍精度）で比べ、C# が単精度へ丸める 2^24 を超える整数の行で割れる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の浮動小数点の既知の割り切り。断らないのは、名前付きクエリの float32 も SQLite では double で比べるのと同じ扱いにするため）";

    /// <summary>整数の列の側の (double)(float) の 2 段の変換の行を断る理由（5XTB4）</summary>
    private const string DoubleOfFloatColumnCast =
        "SQLite には単精度の型が無く、整数の列の側の (float) の丸めを double へ広げる比較で写せないので、QuickER 版の翻訳器が 2 段の変換を名指しして断る（修正の区切り「翻訳器」・指摘 5XTB4。docs/code-generation.md「Letter case, whitespace, and date parts」の浮動小数点の既知の割り切り）";

    /// <summary>時差の違う DateTimeOffset との比較の割り切りの理由</summary>
    private const string OffsetText =
        "SQLite は DateTimeOffset を TEXT（yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm）で持ち、等値・IN・順序比較を TEXT の比較にするので、時差の違う値どうしは瞬間の比較と割れる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の DateTimeOffset の既知の割り切り。同じ時差の値どうしは C# と同じ）";

    /// <summary>1 日の値との順序比較の割り切りの理由</summary>
    private const string OutOfDayOrdering =
        "SQLite は TimeSpan を文字列で持ち、0〜24 時間未満の値どうしの順序比較だけが数の順と一致する。1 日の値（'1.00:00:00'）とは文字列の順で比べて割れる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の TimeSpan の既知の割り切り）";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, KnownRefusal> KnownRefusals { get; } =
        QuickErTranslatorRefusals
            .Concat(
                TranslatorParityPredicateRows.DoubleOfFloatColumnCastRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            DoubleOfFloatColumnCast,
                            "SQLite has no single-precision type"
                        )
                    )
                )
            )
            .ToDictionary(StringComparer.Ordinal);

    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        await _db.ResetSchemaAsync(Ct);
        await _db.ApplyDdlAsync(TranslatorParityFixtureDefinition.Build(), Ct);

        return BuildRepositoryProvider(_db.ReadWriteCreateConnectionString);
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        BuildValueObjectProvider(_db.ReadWriteCreateConnectionString);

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
