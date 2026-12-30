using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;
using QuickER.Provider.Sync.Steps;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期の前に保存した戻す SQL のファイルを、方言の道具で docs のとおりに流して確かめる共通基底
/// </summary>
/// <remarks>
/// <para>
/// 流す DB は 2 つ：同期が途中で止まった DB と、同期が最後まで流れた DB。QuickER の実行器を通す確かめでは、道具の決まり（断られた文の後も
/// 続けるか・接続の文字コード・名前の中の特別な文字・BOM）が分からない。
/// </para>
/// <para>
/// 計画は、そのまま付け直す外部キー（両端の列の型を変える）と、定義を変える外部キー（参照アクションを変える）を持つ。どの方言でも、
/// 前の方の文は生で、後の方の文はコメントで書かれる。
/// </para>
/// </remarks>
public abstract class SyncRestoreFileTestsBase(ITestOutputHelper output)
{
    /// <summary>派生クラスが受け持つ方言の軸の名前（値は <see cref="DialectNames"/>）</summary>
    public const string DialectAxis = "dialect";

    /// <summary>そのまま付け直す外部キー（SQL*Plus が置換変数と読む文字と、ASCII の外の文字を含む）</summary>
    private const string ReaddedForeignKey = "fk_注文&顧客";

    /// <summary>参照アクションを変える外部キー</summary>
    private const string ChangedForeignKey = "fk_明細&注文";

    /// <summary>使えないときの理由（使えるなら null）</summary>
    protected abstract string? UnavailableReason { get; }

    /// <summary>道具が、断られた文ごとに出すエラーの書き出し</summary>
    protected abstract string ErrorPattern { get; }

    /// <summary>方言の部品を作る（DB に触れないので、Docker なしで名前を読める）</summary>
    internal abstract SyncPlanFuzzDialect CreateDialect();

    /// <summary>コンテナの中の道具で、docs の「戻す SQL を保存する」の表のとおりにファイルを流し、出力を返す</summary>
    /// <param name="file">ファイルの中身</param>
    /// <param name="ct">取り消し</param>
    protected abstract Task<string> RunFileAsync(byte[] file, CancellationToken ct);

    [Fact(
        DisplayName = "[Integration] 保存した戻す SQL: 途中で止まった DB では外れた制約が戻り、最後まで流れた DB では何も変わらない"
    )]
    public async Task SavedFile_RestoresStoppedSync_AndIsHarmlessAfterFinishedSync()
    {
        Assert.SkipUnless(UnavailableReason is null, UnavailableReason ?? "");

        var ct = TestContext.Current.CancellationToken;
        var dialect = CreateDialect();

        // 1. 途中で止まった DB：外す文を全部流し、付ける文の前で止まった
        var (plan, before) = await PrepareAsync(dialect, ct);
        var drops = PlannedConstraintChanges
            .Of(plan, before, dialect.Provider.GetSyncCapabilities(null))
            .RestorableDrops;
        var readded = NamesOf(drops, PlannedConstraintDropKind.Readded);
        readded.Should().Contain(ReaddedForeignKey);
        NamesOf(drops, PlannedConstraintDropKind.Changed).Should().Equal(ChangedForeignKey);

        await ExecuteAsync(dialect, UpToFirstAdd(plan), ct);
        var stopped = await ConstraintsAsync(dialect, ct);
        Lines(before)
            .Except(Lines(stopped))
            .Should()
            .BeEquivalentTo(Lines(drops.Select(d => d.Constraint)), "外す文は全部流れた");

        var file = Compose(dialect, drops, before, includesCommented: false);
        var restoreOutput = await RunAsync("stopped", file, ct);
        Errors(restoreOutput).Should().BeEmpty("外れた制約は、どれも断られずに付く");
        Lines(await ConstraintsAsync(dialect, ct))
            .Should()
            .BeEquivalentTo(
                Lines(before.Where(c => c.Name != ChangedForeignKey)),
                "生の文の制約だけが、前と同じ名前・同じ定義で戻る"
            );

        // 2. 変える制約の文は、コメントを外すと付く。もう付いた制約の文は断られ、その後の文も流れる
        var uncommented = Compose(dialect, drops, before, includesCommented: true);
        Errors(await RunAsync("uncommented", uncommented, ct))
            .Should()
            .HaveCountGreaterThanOrEqualTo(readded.Count);
        Lines(await ConstraintsAsync(dialect, ct)).Should().BeEquivalentTo(Lines(before));

        // 3. 最後まで流れた DB：生の文は同じ名前で断られるだけで、変えた制約と前の制約が二重に付かない
        (plan, before) = await PrepareAsync(dialect, ct);
        await ExecuteAsync(dialect, plan, ct);
        var finished = await ConstraintsAsync(dialect, ct);
        Lines(finished).Should().NotBeEquivalentTo(Lines(before), "参照アクションが変わった");
        Errors(await RunAsync("finished", file, ct))
            .Should()
            .HaveCountGreaterThanOrEqualTo(readded.Count);
        Lines(await ConstraintsAsync(dialect, ct)).Should().BeEquivalentTo(Lines(finished));
    }

    private async Task<string> RunAsync(string stage, byte[] file, CancellationToken ct)
    {
        var text = await RunFileAsync(file, ct);
        output.WriteLine($"== {stage}");
        output.WriteLine(text);
        return text;
    }

    private IReadOnlyList<string> Errors(string toolOutput) =>
        [
            .. Regex
                .Matches(toolOutput, ErrorPattern, RegexOptions.CultureInvariant)
                .Select(m => m.Value),
        ];

    /// <summary>同期の前の DB を作り、目標の図との計画と、DB の制約を返す</summary>
    private static async Task<(SyncPlan Plan, IReadOnlyList<SchemaConstraint> Before)> PrepareAsync(
        SyncPlanFuzzDialect dialect,
        CancellationToken ct
    )
    {
        await dialect.ResetAsync(ct);
        await dialect.ExecuteSetupAsync(dialect.Provider.DdlGenerator.Build(Live(dialect)), ct);
        var live = await SyncPlanFuzzRunner.ImportAsync(dialect, null, ct);
        var (entities, relationships) = SyncPlanFuzzRunner.CloneWithFreshIds(live);

        // 両端の列の型を変える：片方だけ変えた途中では外部キーの両端が合わないので、どの方言も外して付け直す
        foreach (
            var column in entities
                .SelectMany(e => e.Columns)
                .Where(c => c.Name is "customer_key" or "customer_ref")
        )
        {
            column.DataType = dialect.TypeName(FuzzTypeKind.VarChar, 20);
        }

        var changed = relationships.Single(r => r.ConstraintName == ChangedForeignKey);
        changed.OnDelete = ForeignKeyReferentialAction.Cascade;

        var capabilities = dialect.Provider.GetSyncCapabilities(null);
        var items = new SchemaDiffService()
            .Compute(
                live.Entities,
                live.Relationships,
                entities,
                relationships,
                capabilities,
                live.AutoIncrementColumns
            )
            .Items;

        foreach (var item in items)
        {
            item.IsSelected = true;
        }

        return (
            new SyncPlanner().BuildPlan(items, capabilities, SyncPlanContext.FromImport(live)),
            SchemaConstraints.Of(live, capabilities)
        );
    }

    private static ErDiagram Live(SyncPlanFuzzDialect dialect)
    {
        var integer = dialect.TypeName(FuzzTypeKind.Int, 0);
        var customers = Table("customers", Column("customer_key", isPrimaryKey: true));
        var orders = Table("orders", Column("id", isPrimaryKey: true), Column("customer_ref"));
        var details = Table("details", Column("id", isPrimaryKey: true), Column("order_ref"));
        var diagram = new ErDiagram { TargetDbms = dialect.Provider.Name };
        diagram.Entities.AddRange([customers, orders, details]);
        diagram.Relationships.AddRange([
            ForeignKey(ReaddedForeignKey, customers, orders),
            ForeignKey(ChangedForeignKey, orders, details),
        ]);
        return diagram;

        Entity Table(string name, params Column[] columns) =>
            new() { TableName = name, Columns = [.. columns] };

        Column Column(string name, bool isPrimaryKey = false) =>
            new()
            {
                Name = name,
                DataType = integer,
                IsPrimaryKey = isPrimaryKey,
                IsNullable = !isPrimaryKey,
            };

        static Relationship ForeignKey(string name, Entity parent, Entity child) =>
            new()
            {
                ConstraintName = name,
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs =
                [
                    new RelationshipColumnPair
                    {
                        SourceColumnId = parent.Columns[0].Id,
                        TargetColumnId = child.Columns[1].Id,
                    },
                ],
            };
    }

    /// <summary>画面の「戻す SQL を保存」と同じ内容のファイル（<paramref name="includesCommented"/> なら、コメントの文も生で書く）</summary>
    private static byte[] Compose(
        SyncPlanFuzzDialect dialect,
        IReadOnlyList<PlannedConstraintDrop> drops,
        IReadOnlyList<SchemaConstraint> before,
        bool includesCommented
    )
    {
        var builder = dialect.Provider.SyncScriptBuilder;
        var readded = drops
            .Where(d => d.Kind == PlannedConstraintDropKind.Readded)
            .Select(d => d.Constraint)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, ConstraintRestoreScriptFile.DefaultFileName);
        ConstraintRestoreScriptFile.Write(
            new ConstraintRestoreScriptContent
            {
                Statements =
                [
                    .. ConstraintRestorePlans
                        .Of(
                            drops.Select(d => d.Constraint),
                            before,
                            dialect.Provider.GetSyncCapabilities(null)
                        )
                        .Select(p => new ConstraintRestoreStatement(
                            builder.Build(p.Plan),
                            !includesCommented && !readded.Contains(p.Constraint)
                        )),
                ],
                DatabaseType = dialect.Provider.DisplayName,
                DatabaseName = "saved",
                TableSchema = null,
                RunNotes = builder.RestoreRunNotes!,
                IsBeforeSync = true,
            },
            path
        );
        return File.ReadAllBytes(path);
    }

    /// <summary>制約を付ける最初の文の前までの計画（どの方言でも、流した所までが確定する）</summary>
    private static SyncPlan UpToFirstAdd(SyncPlan plan) =>
        new()
        {
            Steps =
            [
                .. plan.Steps.TakeWhile(s =>
                    s is not (AddPrimaryKeyStep or AddUniqueConstraintStep or AddForeignKeyStep)
                ),
            ],
        };

    private static async Task ExecuteAsync(
        SyncPlanFuzzDialect dialect,
        SyncPlan plan,
        CancellationToken ct
    )
    {
        var result = await dialect.Provider.SyncExecutor.ExecuteAsync(
            dialect.Settings,
            dialect.Provider.SyncScriptBuilder.Build(plan),
            ct
        );
        result.Committed.Should().BeTrue(result.Error);
    }

    private static async Task<IReadOnlyList<SchemaConstraint>> ConstraintsAsync(
        SyncPlanFuzzDialect dialect,
        CancellationToken ct
    ) =>
        SchemaConstraints.Of(
            await SyncPlanFuzzRunner.ImportAsync(dialect, null, ct),
            dialect.Provider.GetSyncCapabilities(null)
        );

    private static IReadOnlyList<string> Lines(IEnumerable<SchemaConstraint> constraints) =>
        [.. constraints.Select(SyncFailureWorld.Describe)];

    private static IReadOnlyList<string?> NamesOf(
        IEnumerable<PlannedConstraintDrop> drops,
        PlannedConstraintDropKind kind
    ) => [.. drops.Where(d => d.Kind == kind).Select(d => d.Constraint.Name)];
}

/// <summary>SQL Server 2022（Testcontainers）の <c>sqlcmd</c></summary>
[MatrixAxisValue(SyncRestoreFileTestsBase.DialectAxis, DialectNames.SqlServer)]
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncRestoreFileSqlServerTests(
    SqlServerContainerFixture fixture,
    ITestOutputHelper output
) : SyncRestoreFileTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    protected override string ErrorPattern => @"Msg \d+, Level 1[1-9]";

    internal override SyncPlanFuzzDialect CreateDialect() =>
        new SqlServerSyncPlanFuzzDialect(fixture);

    protected override Task<string> RunFileAsync(byte[] file, CancellationToken ct) =>
        fixture.RunSqlcmdFileAsync(file, ct);
}

/// <summary>PostgreSQL（Testcontainers）の <c>psql</c></summary>
[MatrixAxisValue(SyncRestoreFileTestsBase.DialectAxis, DialectNames.PostgreSql)]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncRestoreFilePostgreSqlTests(
    PostgreSqlContainerFixture fixture,
    ITestOutputHelper output
) : SyncRestoreFileTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    protected override string ErrorPattern => @"\b(ERROR|FATAL|error):";

    internal override SyncPlanFuzzDialect CreateDialect() =>
        new PostgreSqlSyncPlanFuzzDialect(fixture);

    protected override Task<string> RunFileAsync(byte[] file, CancellationToken ct) =>
        fixture.RunPsqlFileAsync(file, ct);
}

/// <summary>MySQL 8.4（Testcontainers）の <c>mysql</c></summary>
[MatrixAxisValue(SyncRestoreFileTestsBase.DialectAxis, DialectNames.MySql)]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncRestoreFileMySqlTests(
    MySqlContainerFixture fixture,
    ITestOutputHelper output
) : SyncRestoreFileTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    protected override string ErrorPattern => @"ERROR( \d+|:)";

    internal override SyncPlanFuzzDialect CreateDialect() => new MySqlSyncPlanFuzzDialect(fixture);

    protected override Task<string> RunFileAsync(byte[] file, CancellationToken ct) =>
        fixture.RunMySqlFileAsync(file, ct);
}

/// <summary>Oracle（Testcontainers）の SQL*Plus</summary>
[MatrixAxisValue(SyncRestoreFileTestsBase.DialectAxis, DialectNames.Oracle)]
[Collection(OracleContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class SyncRestoreFileOracleTests(
    OracleContainerFixture fixture,
    ITestOutputHelper output
) : SyncRestoreFileTestsBase(output)
{
    protected override string? UnavailableReason =>
        fixture.IsAvailable ? null : fixture.UnavailableReason;

    // BOM のある 1 行目の SP2-0734 は、docs に書いた害の無い知らせなので数えない
    protected override string ErrorPattern => @"\b(ORA-\d+|SP2-(?!0734)\d+)";

    internal override SyncPlanFuzzDialect CreateDialect() => new OracleSyncPlanFuzzDialect(fixture);

    protected override Task<string> RunFileAsync(byte[] file, CancellationToken ct) =>
        fixture.RunSqlPlusFileAsync(file, ct);
}
