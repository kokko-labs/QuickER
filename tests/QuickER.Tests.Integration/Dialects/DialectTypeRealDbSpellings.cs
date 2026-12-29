using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>型の書き方の総当たりの共通基底（受け付ける書き方は、どれも普通の列になる）</summary>
/// <remarks>
/// 綴りと文の形は <see cref="DialectTypeStatements"/>、判定は <see cref="DialectTypeSpellingJudge"/> が持つ。
/// </remarks>
public abstract partial class DialectTypeSpellingTestsBase
{
    /// <summary>派生クラスが受け持つ方言の軸の名前（値は <see cref="DialectNames"/>）</summary>
    public const string DialectAxis = "dialect";

    /// <summary>総当たりが 1 語目に置く語の番号（DB のカタログの語を名前の順に並べた番号）</summary>
    /// <remarks>夜間の数は、どの方言の語の数より大きい（語の数より後ろの番号は使わない）。</remarks>
    private static readonly SeedSettings KeywordSeeds = new(
        "QUICKER_TYPE_SPELLING_KEYWORDS",
        regularCount: 12,
        nightlyCount: 10_000,
        firstSeed: 0
    );

    /// <summary>方言のプロバイダ（DB には触れない）</summary>
    protected abstract IDatabaseProvider Provider { get; }

    /// <summary>方言の名前（プロバイダの名前。DB に触れないので、Docker なしで読める）</summary>
    internal string DialectName => Provider.Name;

    /// <summary>DB が使えるか（Docker の無い環境では false）</summary>
    protected abstract bool IsAvailable { get; }

    /// <summary>使えないときの理由</summary>
    protected virtual string UnavailableReason => string.Empty;

    /// <summary>DB が文を断ったときの例外の型（ドライバの例外）</summary>
    protected abstract Type RejectionException { get; }

    /// <summary>DB を空にする</summary>
    protected abstract Task ResetAsync(CancellationToken ct);

    /// <summary>開いた接続</summary>
    protected abstract Task<DbConnection> OpenAsync(CancellationToken ct);

    /// <summary>方言の語の一覧を読む問い合わせ（カタログが一覧を持たない方言は null）</summary>
    protected virtual string? KeywordQuery => null;

    /// <summary>カタログが一覧を持たない方言の、手で写した語の一覧</summary>
    protected virtual IReadOnlyList<string> ListedKeywords => [];

    /// <summary>語の一覧を読む接続（一覧を読む権限の要る方言が差し替える）</summary>
    protected virtual Task<DbConnection> OpenForKeywordsAsync(CancellationToken ct) =>
        OpenAsync(ct);

    [Fact(
        DisplayName = "[Integration] 型の書き方: 許す書き方は、表の作成・列の追加・列の変更のどれでも、普通の列になる"
    )]
    public async Task Spellings_DefineAnOrdinaryColumn()
    {
        Assert.SkipUnless(IsAvailable, UnavailableReason);

        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);
        await using var connection = await OpenAsync(ct);
        var judge = await StartJudgeAsync(connection, ct);

        foreach (var spelling in DialectTypeStatements.RegularSpellings(DialectName))
        {
            await judge.JudgeAsync(spelling, judge.Set.Forms, ct);
        }

        judge.AssertClean(expectEveryAccepted: true);
    }

    [Fact(
        DisplayName = "[Integration] 型の書き方: 方言の語を置いた綴りも、許す書き方は、どれも普通の列になる"
    )]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public async Task KeywordSpellings_DefineAnOrdinaryColumn()
    {
        Assert.SkipUnless(IsAvailable, UnavailableReason);

        var ct = TestContext.Current.CancellationToken;
        var plan = SeedSource.Resolve(KeywordSeeds);
        plan.WriteWarnings();
        await ResetAsync(ct);
        var keywords = await KeywordsAsync(ct);
        await using var connection = await OpenAsync(ct);
        var judge = await StartJudgeAsync(connection, ct);
        var set = judge.Set;

        // 語と並びの組は、NULL の句の有無と、列の型を変える文だけで足りる
        var shortForms = set
            .Forms.Where(form => form.Id is "create-null" or "add-not-null" || form.Alters)
            .ToList();

        foreach (var index in plan.Seeds.TakeWhile(index => index < keywords.Count))
        {
            var word = keywords[index];

            foreach (var spelling in DialectTypeStatements.WithArguments(word))
            {
                await judge.JudgeAsync(spelling, set.Forms, ct);
            }

            foreach (var tail in DialectTypeRows.TypeTails)
            {
                await judge.JudgeAsync($"{word} {tail}", shortForms, ct);
            }

            // スキーマで修飾した名前（書ける方言だけが DB まで届く）
            foreach (var qualified in new[] { $"sales.{word}", $"{word}.status" })
            {
                await judge.JudgeAsync(qualified, set.Forms, ct);
                judge.RequireRefused($"{qualified} {word}");
            }

            // 後ろの語の並びに無い語は、語だけでも、続きがあっても、製品が受け付けない
            // （2 語以上の型を引用符で書く SQLite と、LONG RAW のような決まった名前になる組を除く）
            var listed =
                DialectName == DialectNames.Sqlite
                || DialectTypeRows.TypeTails.Contains(word, StringComparer.OrdinalIgnoreCase);

            foreach (var plain in set.PlainTypes)
            {
                if (
                    !listed
                    && !DialectTypeRows.MultiWordTypeNames.Contains(
                        $"{plain} {word}",
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                {
                    judge.RequireRefused($"{plain} {word}");
                }

                await judge.JudgeAsync($"{plain} {word}", shortForms, ct);

                foreach (var operand in DialectTypeStatements.Operands)
                {
                    await judge.JudgeAsync($"{plain} {word} {operand}", shortForms, ct);
                }
            }
        }

        if (plan.Profile == EngineProfile.Nightly)
        {
            foreach (var spelling in set.PlainTypes.SelectMany(DialectTypeStatements.Listed))
            {
                await judge.JudgeAsync(spelling, set.Forms, ct);
            }
        }

        // 普段の数の語は、どれも型の名前でないことがある
        judge.AssertClean(
            expectEveryAccepted: false,
            expectReached: plan.Profile == EngineProfile.Nightly
        );
    }

    /// <summary>方言の語（引用せずに書ける形のもの。名前の順）</summary>
    private async Task<IReadOnlyList<string>> KeywordsAsync(CancellationToken ct)
    {
        IReadOnlyList<string> words = ListedKeywords;

        if (KeywordQuery is { } query)
        {
            await using var connection = await OpenForKeywordsAsync(ct);
            words = await DialectTypeSpellingJudge.ReadAsync(connection, null, query, ct);
        }

        var sorted = words
            .Where(word => WordPattern().IsMatch(word))
            .Select(word => word.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        sorted.Count.Should().BeGreaterThan(100, "語の一覧を読めている");

        return sorted;
    }

    private Task<DialectTypeSpellingJudge> StartJudgeAsync(
        DbConnection connection,
        CancellationToken ct
    ) =>
        DialectTypeSpellingJudge.StartAsync(
            DialectTypeStatements.Of(DialectName),
            Provider,
            connection,
            RejectionException,
            ct
        );

    /// <summary>引用せずに書ける語</summary>
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern();
}

/// <summary>型の綴りを文の形へ入れて流し、普通の型で流したときの定義と比べる判定役</summary>
/// <remarks>
/// <para>
/// 結果は「製品が受け付けない」「DB が断る」「普通の列になる」のどれかで、ほかは失敗にする。
/// 普通の型と違うことが分かっている型は、文の形の宣言（<see cref="DialectTypeStatementSet.Accepted"/>）が理由つきで持つ。
/// </para>
/// </remarks>
internal sealed partial class DialectTypeSpellingJudge
{
    /// <summary>失敗の文に並べる数（残りはテストの出力へ書く）</summary>
    private const int ShownFailures = 60;

    private readonly IDatabaseProvider _provider;
    private readonly DbConnection _connection;
    private readonly Type _rejection;

    /// <summary>文の形ごとの、普通の型で流したときの定義</summary>
    private readonly Dictionary<string, IReadOnlyList<string>> _plain = new(StringComparer.Ordinal);

    private readonly List<string> _failures = [];
    private readonly SortedSet<string> _rejectedSpellings = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenAccepted = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> _originalType = [];
    private int _refused;
    private int _rejected;
    private int _same;

    private DialectTypeSpellingJudge(
        DialectTypeStatementSet set,
        IDatabaseProvider provider,
        DbConnection connection,
        Type rejection
    )
    {
        Set = set;
        _provider = provider;
        _connection = connection;
        _rejection = rejection;
    }

    /// <summary>方言の文の形</summary>
    public DialectTypeStatementSet Set { get; }

    /// <summary>相手の表を作り、普通の型の定義を読み、判定が違いを見つけることを確かめる</summary>
    public static async Task<DialectTypeSpellingJudge> StartAsync(
        DialectTypeStatementSet set,
        IDatabaseProvider provider,
        DbConnection connection,
        Type rejection,
        CancellationToken ct
    )
    {
        var judge = new DialectTypeSpellingJudge(set, provider, connection, rejection);

        foreach (var statement in set.Setup)
        {
            await judge.ExecuteAsync(null, statement, ct);
        }

        judge._originalType = await ReadAsync(connection, null, set.ColumnType, ct);

        foreach (var form in set.Forms)
        {
            var (definition, _, rejected) = await judge.RunAsync(form, form.PlainType, ct);
            rejected.Should().BeNull($"普通の型の文は通る（{form.Id}）");
            judge._plain[form.Id] = definition!;
        }

        // 対照：NULL を許す列と許さない列の定義は違うと判定できる
        judge
            ._plain["create-null"]
            .Should()
            .NotEqual(judge._plain["create-not-null"], "判定は列の定義の違いを見つける");

        return judge;
    }

    /// <summary>製品が受け付けないはずの綴り（受け付けたら失敗に数える）</summary>
    /// <param name="spelling">型の綴り</param>
    public void RequireRefused(string spelling)
    {
        if (DialectTypeRunner.IsSafe(spelling, Set.Dialect))
        {
            _failures.Add($"「{spelling}」: 決まった並びに無い綴りを受け付けている");
        }
    }

    /// <summary>綴り 1 つを文の形へ入れて判定する</summary>
    /// <param name="spelling">型の綴り</param>
    /// <param name="forms">流す文の形</param>
    /// <param name="ct">取り消し</param>
    public async Task JudgeAsync(
        string spelling,
        IReadOnlyList<DialectTypeStatementForm> forms,
        CancellationToken ct
    )
    {
        if (!DialectTypeRunner.IsSafe(spelling, Set.Dialect))
        {
            _refused++;
            return;
        }

        foreach (var form in forms)
        {
            var (definition, types, rejected) = await RunAsync(form, spelling, ct);

            if (rejected is not null)
            {
                _rejected++;
                _rejectedSpellings.Add(spelling);
                continue;
            }

            var problems = Problems(form, spelling, definition!, types!).ToList();

            if (problems.Count == 0)
            {
                _same++;
                continue;
            }

            var name = FirstWordPattern().Match(spelling.TrimStart()).Value;

            if (Set.Accepted.ContainsKey(name))
            {
                _seenAccepted.Add(name);
                continue;
            }

            _failures.Add($"{form.Id} 「{spelling}」: {string.Join(" / ", problems)}");
        }
    }

    /// <summary>失敗が無く、綴りが DB まで届いていることを確かめる</summary>
    /// <param name="expectEveryAccepted">普通の型と違うことが分かっている型の全部で違いが起きるはずか</param>
    /// <param name="expectReached">受け付けた綴りが DB まで届くはずか</param>
    public void AssertClean(bool expectEveryAccepted, bool expectReached = true)
    {
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Set.Dialect}: 製品が受け付けない綴り {_refused}・DB が断った文 {_rejected}・普通の型と同じ文 {_same}・失敗 {_failures.Count}"
            )
        );

        foreach (var failure in _failures.Skip(ShownFailures))
        {
            output?.WriteLine(failure);
        }

        output?.WriteLine($"DB が断った綴り: {string.Join(" | ", _rejectedSpellings)}");

        string.Join(Environment.NewLine, _failures.Take(ShownFailures))
            .Should()
            .BeEmpty($"失敗は全部で {_failures.Count} 件");

        if (expectReached)
        {
            _same.Should().BeGreaterThan(Set.Forms.Count, "受け付けた綴りが DB まで届いている");
        }

        _refused.Should().BePositive("決まった並びに無い綴りは、製品が受け付けない");

        if (expectEveryAccepted)
        {
            _seenAccepted
                .Should()
                .BeEquivalentTo(Set.Accepted.Keys, "違うと宣言した型は、いまも普通の型と違う");
        }
    }

    /// <summary>普通の型との違い（無ければ空）</summary>
    private IEnumerable<string> Problems(
        DialectTypeStatementForm form,
        string spelling,
        IReadOnlyList<string> definition,
        IReadOnlyList<string> types
    )
    {
        var plain = _plain[form.Id];

        if (!definition.SequenceEqual(plain, StringComparer.Ordinal))
        {
            var added = Difference(definition, plain);
            var missing = Difference(plain, definition);
            yield return $"定義が違う（増えた：{string.Join("、", added)}・無い：{string.Join("、", missing)}）";
        }

        if (form.Alters && types.SequenceEqual(_originalType, StringComparer.Ordinal))
        {
            yield return "列の型が変わっていない";
        }

        // SQLite は宣言した型の文字をそのまま持つ
        if (
            Set.Dialect == DialectNames.Sqlite
            && !types.Any(type =>
                WithoutSpaces(type).EndsWith(WithoutSpaces(spelling), StringComparison.Ordinal)
            )
        )
        {
            yield return $"列の型が綴りと違う（{string.Join("、", types)}）";
        }
    }

    /// <summary>重なりを数に入れた差</summary>
    private static List<string> Difference(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        var rest = left.ToList();

        foreach (var item in right)
        {
            rest.Remove(item);
        }

        return rest;
    }

    private static string WithoutSpaces(string text) =>
        string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>流す文（SQLite は製品のスクリプト、ほかは文の形）</summary>
    private string StatementOf(DialectTypeStatementForm form, string dataType) =>
        Set.Dialect == DialectNames.Sqlite
            ? DialectTypeStatements.ProductScript(_provider, form, dataType)
            : form.With(dataType);

    /// <summary>文を流し、定義と列の型を読んでから元へ戻す（DB が断ったら例外だけを返す）</summary>
    private async Task<(
        IReadOnlyList<string>? Definition,
        IReadOnlyList<string>? Types,
        Exception? Rejected
    )> RunAsync(DialectTypeStatementForm form, string dataType, CancellationToken ct)
    {
        var statement = StatementOf(form, dataType);
        var transaction = Set.Transactional ? await _connection.BeginTransactionAsync(ct) : null;

        try
        {
            try
            {
                await ExecuteAsync(transaction, statement, ct);
            }
            catch (DbException ex) when (ex.GetType() == _rejection)
            {
                _connection
                    .State.Should()
                    .Be(
                        System.Data.ConnectionState.Open,
                        $"断られても接続は残る（{statement}）: {ex.Message}"
                    );

                return (null, null, ex);
            }

            var definition = new List<string>();

            foreach (var query in Set.Snapshot)
            {
                definition.AddRange(await ReadAsync(_connection, transaction, query, ct));
            }

            if (Set.TableTextQuery is { } tableText)
            {
                definition.AddRange(await ReadTableOptionsAsync(tableText, form, ct));
            }

            definition.Sort(StringComparer.Ordinal);
            var types = await ReadAsync(_connection, transaction, Set.ColumnType, ct);

            if (transaction is null)
            {
                // 新しい表を作るだけで終わった文は、その表を消せば元へ戻る
                var onlyNewTable =
                    form.Creates
                    && _plain.TryGetValue(form.Id, out var plain)
                    && definition.SequenceEqual(plain, StringComparer.Ordinal);
                await RestoreAsync(onlyNewTable, ct);
            }

            return (definition, types, null);
        }
        finally
        {
            if (transaction is not null)
            {
                await RollbackAsync(transaction);
            }
        }
    }

    /// <summary>表の定義文の条件つきコメント（カタログに出ない列の属性）を読む</summary>
    private async Task<IReadOnlyList<string>> ReadTableOptionsAsync(
        string query,
        DialectTypeStatementForm form,
        CancellationToken ct
    )
    {
        var table = form.Creates
            ? DialectTypeStatements.NewTable
            : DialectTypeStatements.ExistingTable;
        await using var command = _connection.CreateCommand();
        command.CommandText = query.Replace("{TABLE}", table, StringComparison.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        (await reader.ReadAsync(ct)).Should().BeTrue($"表 {table} の定義文を読める");

        return
        [
            .. ConditionalCommentPattern()
                .Matches(reader.GetString(1))
                .Select(match => $"option {table} {match.Value}"),
        ];
    }

    /// <summary>取り消せない方言で、文が作った表を消し、相手の表を作り直す</summary>
    /// <param name="onlyNewTable">新しい表を消すだけで足りるか（後片付けの 1 つ目の文）</param>
    /// <param name="ct">取り消し</param>
    private async Task RestoreAsync(bool onlyNewTable, CancellationToken ct)
    {
        foreach (var statement in onlyNewTable ? Set.Cleanup.Take(1) : Set.Cleanup)
        {
            try
            {
                await ExecuteAsync(null, statement, ct);
            }
            catch (DbException ex) when (ex.GetType() == _rejection)
            {
                // その文の形では作らない表（残った表は、次の作り直しか次の定義の比べ合わせで表に出る）
            }
        }

        if (onlyNewTable)
        {
            return;
        }

        // 1 つ目は型の名前の相手の表で、どの文も触らない
        foreach (var statement in Set.Setup.Skip(1))
        {
            await ExecuteAsync(null, statement, ct);
        }
    }

    private static async Task RollbackAsync(DbTransaction transaction)
    {
        await using (transaction)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // DB が文を断ったときに、トランザクションごと取り消し済み
            }
        }
    }

    private async Task ExecuteAsync(
        DbTransaction? transaction,
        string statement,
        CancellationToken ct
    )
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>文字列 1 列の問い合わせを読む（並べ替えて返す）</summary>
    public static async Task<IReadOnlyList<string>> ReadAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string query,
        CancellationToken ct
    )
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = query;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string>();

        while (await reader.ReadAsync(ct))
        {
            rows.Add(reader.GetString(0));
        }

        rows.Sort(StringComparer.Ordinal);
        return rows;
    }

    /// <summary>表の定義文の条件つきコメント</summary>
    [GeneratedRegex(@"/\*!.*?\*/", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex ConditionalCommentPattern();

    /// <summary>綴りの 1 語目</summary>
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant)]
    private static partial Regex FirstWordPattern();
}

/// <summary>SQLite の型の書き方の総当たり（実ファイル・Docker 不要）</summary>
[Trait("Category", "Integration")]
[MatrixAxisValue(DialectTypeSpellingTestsBase.DialectAxis, DialectNames.Sqlite)]
public sealed class SqliteDialectTypeSpellingTests : DialectTypeSpellingTestsBase, IDisposable
{
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    protected override IDatabaseProvider Provider { get; } = new SqliteProvider();

    protected override IReadOnlyList<string> ListedKeywords => DialectTypeStatements.SqliteKeywords;

    protected override bool IsAvailable => true;

    protected override Type RejectionException => typeof(SqliteException);

    protected override Task ResetAsync(CancellationToken ct) => _db.ResetSchemaAsync(ct);

    protected override async Task<DbConnection> OpenAsync(CancellationToken ct)
    {
        var connection = _db.CreateSetupConnection();
        await connection.OpenAsync(ct);
        return connection;
    }

    public void Dispose() => _db.Dispose();
}

/// <summary>SQL Server の型の書き方の総当たり</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerSecondContainerCollection.Name)]
[MatrixAxisValue(DialectTypeSpellingTestsBase.DialectAxis, DialectNames.SqlServer)]
public sealed class SqlServerDialectTypeSpellingTests(SqlServerContainerFixture fixture)
    : DialectTypeSpellingTestsBase
{
    protected override IDatabaseProvider Provider { get; } = new SqlServerProvider();

    protected override IReadOnlyList<string> ListedKeywords =>
        DialectTypeStatements.SqlServerKeywords;

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override Type RejectionException => typeof(SqlException);

    protected override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    protected override async Task<DbConnection> OpenAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);
}

/// <summary>PostgreSQL の型の書き方の総当たり</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(PostgreSqlContainerCollection.Name)]
[MatrixAxisValue(DialectTypeSpellingTestsBase.DialectAxis, DialectNames.PostgreSql)]
public sealed class PostgreSqlDialectTypeSpellingTests(PostgreSqlContainerFixture fixture)
    : DialectTypeSpellingTestsBase
{
    protected override IDatabaseProvider Provider { get; } = new PostgreSqlProvider();

    protected override string KeywordQuery => "SELECT word FROM pg_get_keywords()";

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override Type RejectionException => typeof(PostgresException);

    protected override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    protected override async Task<DbConnection> OpenAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);
}

/// <summary>MySQL の型の書き方の総当たり</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(MySqlContainerCollection.Name)]
[MatrixAxisValue(DialectTypeSpellingTestsBase.DialectAxis, DialectNames.MySql)]
public sealed class MySqlDialectTypeSpellingTests(MySqlContainerFixture fixture)
    : DialectTypeSpellingTestsBase
{
    protected override IDatabaseProvider Provider { get; } = new MySqlProvider();

    protected override string KeywordQuery => "SELECT WORD FROM information_schema.KEYWORDS";

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override Type RejectionException => typeof(MySqlException);

    protected override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    protected override async Task<DbConnection> OpenAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);
}

/// <summary>Oracle の型の書き方の総当たり</summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(OracleContainerCollection.Name)]
[MatrixAxisValue(DialectTypeSpellingTestsBase.DialectAxis, DialectNames.Oracle)]
public sealed class OracleDialectTypeSpellingTests(OracleContainerFixture fixture)
    : DialectTypeSpellingTestsBase
{
    protected override IDatabaseProvider Provider { get; } = new OracleProvider();

    protected override string KeywordQuery =>
        "SELECT keyword FROM v$reserved_words WHERE keyword IS NOT NULL";

    protected override bool IsAvailable => fixture.IsAvailable;

    protected override string UnavailableReason => fixture.UnavailableReason;

    protected override Type RejectionException => typeof(OracleException);

    protected override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    protected override async Task<DbConnection> OpenAsync(CancellationToken ct) =>
        await fixture.OpenConnectionAsync(ct);

    /// <summary>語の一覧のビューは管理ユーザーだけが読める</summary>
    protected override async Task<DbConnection> OpenForKeywordsAsync(CancellationToken ct)
    {
        var connection = new OracleConnection(fixture.SystemConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}
