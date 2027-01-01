using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>期待の行の実 DB の段の入力（DB の前提の作り方・目標の図の写し方・探針・期待）</summary>
internal sealed class RealStageInput
{
    /// <summary>流す方言（null なら行の能力の鍵のうちの実方言すべて）</summary>
    public IReadOnlyList<string>? Dialects { get; set; }

    /// <summary>網では流さない（DB を生の SQL だけで作る行・網の図と DB の図が食い違う行）</summary>
    public bool RealOnly { get; set; }

    /// <summary>DDL の前に流す文（方言 null は全方言）</summary>
    public List<(string? Dialect, string Sql)> Prepare { get; } = [];

    /// <summary>DDL の代わりに DB を作る文（方言 null は全方言。図の DDL は流さない）</summary>
    public List<(string? Dialect, string Sql)> LiveSql { get; } = [];

    /// <summary>DDL の後に流す文（行・ビュー・トリガー・DEFAULT 制約など。方言 null は全方言）</summary>
    public List<(string? Dialect, string Sql)> Setup { get; } = [];

    /// <summary>
    /// 同期の実行器を通さずに DB へ直接流す文（<see cref="Setup"/> の後。実行器が増加を断る前提＝最初から壊れたビュー・既存の外部キー違反を
    /// 作るときだけ。方言 null は全方言）
    /// </summary>
    public List<(string? Dialect, string Sql)> RawSetup { get; } = [];

    /// <summary>
    /// 行の DB の外に置くファイル（<see cref="RawSetup"/> の <c>{outside}</c> を方言の <see cref="SyncPlanFuzzDialect.OutsideFilePath"/> へ置き換える。
    /// null なら置かない）。汎用の表明 7 が、行の後にそのファイルが製品の取込・計画・実行器で作られていない・書き換えられていないことを見る
    /// </summary>
    public OutsideFileMode? OutsideFile { get; set; }

    /// <summary>管理者として DDL の前に流す文（別のユーザー・データベースの作成。<see cref="Prepare"/> より前・方言 null は全方言）</summary>
    public List<(string? Dialect, string Sql)> AdminSetup { get; } = [];

    /// <summary>探針の後に必ず管理者として流す後片付けの文（<see cref="Teardown"/> の後・方言 null は全方言）</summary>
    public List<(string? Dialect, string Sql)> AdminTeardown { get; } = [];

    /// <summary>行が持つ、管理者の接続で流す問い合わせ（名前・方言 null は全方言・SQL）。面は <c>probe:{名前}</c></summary>
    public List<(string Name, string? Dialect, string Sql)> AdminQueries { get; } = [];

    /// <summary>探針の後に必ず流す後片付けの文（方言 null は全方言。失敗は問題にする）</summary>
    public List<(string? Dialect, string Sql)> Teardown { get; } = [];

    /// <summary>
    /// 取込が読まない別の DB の名前（null なら無い）。この名前で修飾した表と、その表に触る外部キーの項目は、汎用の表明 2
    /// （選んだ項目は消える）で見ない。範囲の外の表への外部キーを告げる取込の警告も、新しい警告に数えない
    /// </summary>
    public string? UnimportedDatabase { get; set; }

    /// <summary>目標の図を、取り込んだ図と同じ Guid のまま写す（理由。null なら別の Guid＝ランナーと同じ）</summary>
    public string? PreserveIdsReason { get; set; }

    /// <summary>
    /// 計画が警告しない失敗をわざと起こす（理由。null でなければ表明 1＝失敗なら警告がある、を外す）。計画が予言できないデータの都合の失敗と、
    /// 計画が見ないモデルの外の DB の物（ビューなど）による失敗の 2 種類だけ
    /// </summary>
    public string? UnwarnedFailureReason { get; set; }

    /// <summary>
    /// 実 DB の計画が網の計画と違ってよい方言とその理由（取込が持ち帰る事実か並びが、網の図と違う形だけ。<see cref="RealStage.PlanDiffersFromNet"/>）
    /// </summary>
    public Dictionary<string, string> PlanDiffersFromNet { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 製品の取込と同期の実行器がつなぐ利用者（null なら方言の接続設定のまま）。前提の文・探針・問い合わせは方言の接続設定で流す
    /// </summary>
    public (string UserId, string Password)? ConnectionUser { get; set; }

    /// <summary>流すカタログの探針の名前（<see cref="SyncPlanCatalogProbes"/>）</summary>
    public List<string> Probes { get; } = [];

    /// <summary>行が持つデータの問い合わせ（名前・方言 null は全方言・SQL）。面は <c>probe:{名前}</c></summary>
    public List<(string Name, string? Dialect, string Sql)> Queries { get; } = [];

    /// <summary>
    /// コミットした後に、残った差分の選べる項目を全部選んでもう一度同期するか（面は <c>probe:again</c>＝
    /// <see cref="SyncPlanFuzzRunner.SyncAgainAsync"/>）
    /// </summary>
    public bool SyncsAgain { get; set; }

    /// <summary>
    /// 途中で止まったら、製品の「外れたままの制約」の一覧を取り、全部を戻して取り込み直すか（面は <see cref="ExpectationFacet.Missing"/> と
    /// <see cref="ExpectationFacet.Restored"/>）
    /// </summary>
    public bool RestoresAfterStop { get; set; }

    /// <summary>
    /// 保存したファイル（<see cref="SyncScriptFile"/>）の中身を、この文の後に続けて流す（null なら、画面のスクリプトをそのまま流す）。
    /// ほかのクライアントが開いた、設定の違う接続で、保存したファイルを流したときの答えを見る
    /// </summary>
    public string? SavedFileSession { get; set; }

    /// <summary>実 DB の段の期待</summary>
    public ExpectationBuilder Expect { get; } = new();

    /// <summary>方言に当たる文</summary>
    public static IEnumerable<string> For(
        IEnumerable<(string? Dialect, string Sql)> statements,
        string dialect
    ) => statements.Where(s => s.Dialect is null || s.Dialect == dialect).Select(s => s.Sql);
}

/// <summary>実 DB の段を書く（<see cref="ExpectationRow.OnRealDatabase"/> の中で使う）</summary>
internal sealed class RealStage(RealStageInput input)
{
    /// <summary>行の能力のうち、この方言だけで流す（既定は行の実方言すべて）</summary>
    public RealStage Only(params string[] dialects)
    {
        input.Dialects = dialects;
        return this;
    }

    /// <summary>網では流さない</summary>
    public RealStage RealOnly()
    {
        input.RealOnly = true;
        return this;
    }

    /// <summary>DDL の前に流す文</summary>
    public RealStage Prepare(string sql, string? dialect = null)
    {
        input.Prepare.Add((dialect, sql));
        return this;
    }

    /// <summary>DDL の代わりに DB を作る文（行は網で流さない）</summary>
    public RealStage LiveSql(string sql, string? dialect = null)
    {
        input.LiveSql.Add((dialect, sql));
        input.RealOnly = true;
        return this;
    }

    /// <summary>DDL の後に流す文</summary>
    public RealStage Setup(string sql, string? dialect = null)
    {
        input.Setup.Add((dialect, sql));
        return this;
    }

    /// <summary>
    /// 同期の実行器を通さずに DB へ直接流す文（方言の <see cref="SyncPlanFuzzDialect.CreateQueryConnection"/> へ 1 つのコマンドで流す）。
    /// 用途は、実行器の検査を通さずに置く前提（最初から壊れているビュー・既存の外部キー違反）だけ。普通の前提は <see cref="LiveSql"/> と
    /// <see cref="Setup"/> で作る。SQLite の接続は外部キーを検査するので、違反の行は文の中で <c>PRAGMA foreign_keys</c> を切り替えて入れ、元へ戻す
    /// </summary>
    public RealStage RawSetup(string sql, string? dialect = null)
    {
        input.RawSetup.Add((dialect, sql));
        return this;
    }

    /// <summary>
    /// 行の DB の外にファイルを置く（<see cref="OutsideFileMode"/>）。<see cref="RawSetup"/> の <c>{outside}</c> がそのパスになり、汎用の表明 7 が
    /// 行の後にそのファイルが作られていない（<see cref="OutsideFileMode.Absent"/>）・表が変わっていない（<see cref="OutsideFileMode.ExistingDatabase"/>）ことを見る。
    /// 行の DB の原文に足した文（<c>ATTACH</c>・<c>VACUUM INTO</c>）が製品の接続で流れないことを確かめる行だけが使う
    /// </summary>
    public RealStage OutsideFile(OutsideFileMode mode)
    {
        input.OutsideFile = mode;
        return this;
    }

    /// <summary>
    /// 管理者として DDL の前に流す文（別のユーザー・データベースの作成など、アプリの接続の権限で作れない前提だけ。Oracle は SYSTEM・
    /// MySQL は root。後片付けは <see cref="AdminTeardown"/>）
    /// </summary>
    public RealStage AdminSetup(string sql, string? dialect = null)
    {
        input.AdminSetup.Add((dialect, sql));
        return this;
    }

    /// <summary>管理者として流す後片付けの文（<see cref="AdminSetup"/> で作った物を消す。行が赤でも必ず流れる）</summary>
    public RealStage AdminTeardown(string sql, string? dialect = null)
    {
        input.AdminTeardown.Add((dialect, sql));
        return this;
    }

    /// <summary>同期の後に管理者の接続で問い合わせる（別のユーザー・スキーマの物を読むとき。面は <c>probe:{名前}</c>）</summary>
    public RealStage AdminQuery(string name, string sql, string? dialect = null)
    {
        input.AdminQueries.Add((name, dialect, sql));
        return this;
    }

    /// <summary>後片付けの文（リセットが消さないビュー・別スキーマのものなど）</summary>
    public RealStage Teardown(string sql, string? dialect = null)
    {
        input.Teardown.Add((dialect, sql));
        return this;
    }

    /// <summary>
    /// 目標の図が、取込が読まない別の DB の表を持つ（<see cref="RealStageInput.UnimportedDatabase"/>。反映されたことは行の問い合わせで見る）
    /// </summary>
    public RealStage UnimportedDatabase(string name)
    {
        input.UnimportedDatabase = name;
        return this;
    }

    /// <summary>目標の図を取り込んだ図と同じ Guid のまま写す（同じ Guid であること自体を確かめる行だけ。理由は必須）</summary>
    public RealStage PreserveIds(string reason)
    {
        input.PreserveIdsReason = reason;
        return this;
    }

    /// <summary>
    /// 計画が警告しない失敗をわざと起こす（理由は必須で、種類が読める文にする＝「データの都合：…」か「モデルの外の物：…」）。
    /// 種類は、計画が予言できないデータの都合の失敗（NULL を含む列の NOT NULL 化・親の無い行への外部キー）と、計画が見ないモデルの外の
    /// DB の物による失敗（実行器が後から検出して巻き戻す SQLite のビューの破損・使えるキーの無い外部キー）の 2 つだけ。表明 1（失敗なら警告がある）だけを外し、1b は当てる。期待には
    /// 失敗の形（<c>Outcome</c>）と DB が変わらないこと（<c>Unchanged</c>）を書く
    /// </summary>
    public RealStage ExpectsUnwarnedFailure(string reason)
    {
        input.UnwarnedFailureReason = reason;
        return this;
    }

    /// <summary>
    /// 実 DB の計画が、網の計画と違う（<see cref="SyncPlanExpectationRunner"/> が、この方言の実 DB の段の計画の期待を網の計画と比べない）
    /// </summary>
    /// <param name="reason">取込が持ち帰る何が網の図と違うか（必須）</param>
    /// <param name="dialects">方言</param>
    /// <remarks>宣言した方言で食い違いが 1 つも無ければ、余分な宣言として行が赤になる。</remarks>
    public RealStage PlanDiffersFromNet(string reason, params string[] dialects)
    {
        foreach (var dialect in dialects)
        {
            input.PlanDiffersFromNet.Add(dialect, reason);
        }

        return this;
    }

    /// <summary>
    /// 製品の取込と同期の実行器を、別の利用者でつなぐ（既定のスキーマがほかにある接続など。利用者は <see cref="Setup"/> で作る）
    /// </summary>
    public RealStage ConnectAs(string userId, string password)
    {
        input.ConnectionUser = (userId, password);
        return this;
    }

    /// <summary>カタログの探針を流す（同期の前と後。面は <c>probe:{名前}</c> と <c>probe-before:{名前}</c>）</summary>
    public RealStage Probe(params string[] names)
    {
        input.Probes.AddRange(names);
        return this;
    }

    /// <summary>同期の後にデータを問い合わせる（面は <c>probe:{名前}</c>。失敗したら <c>error {型}: {1 行目}</c> の行）</summary>
    public RealStage Query(string name, string sql, string? dialect = null)
    {
        input.Queries.Add((name, dialect, sql));
        return this;
    }

    /// <summary>保存したファイルの中身を、接続の設定を変える文の後に流す（<see cref="RealStageInput.SavedFileSession"/>）</summary>
    /// <param name="session">接続の設定を変える文（終端の <c>;</c> まで）</param>
    public RealStage RunSavedFileAfter(string session)
    {
        input.SavedFileSession = session;
        return this;
    }

    /// <summary>コミットした後に、残った差分をもう一度同期する（<see cref="RealStageInput.SyncsAgain"/>）</summary>
    public RealStage SyncAgain()
    {
        input.SyncsAgain = true;
        return this;
    }

    /// <summary>
    /// 途中で止まった後に、画面と同じ手順で、外れたままの制約の一覧を取って戻す（<see cref="RealStageInput.RestoresAfterStop"/>）
    /// </summary>
    public RealStage RestoresAfterStop()
    {
        input.RestoresAfterStop = true;
        return this;
    }

    /// <summary>実 DB の段の期待を書く</summary>
    public RealStage Expect(Action<ExpectationBuilder> expect)
    {
        expect(input.Expect);
        return this;
    }
}

/// <summary>
/// 期待の行 1 つを総当たりのランナー（<see cref="SyncPlanFuzzRunner.RunCaseAsync"/>）へ渡す形にしたもの
/// </summary>
/// <remarks>
/// DB 側の図は行の <c>Live</c>（QuickER の DDL）か <see cref="RealStageInput.LiveSql"/>（生の SQL）で作る。目標の図は、行の
/// <c>Target</c>（独立に組む）か <c>TargetFromLive</c>（ランナーが渡す取り込んだ図の複製へ同じ編集を当てる）で作る。
/// </remarks>
internal sealed class ExpectationRealCase(
    SyncPlanExpectationInput input,
    SyncPlanFuzzDialect dialect
) : ISyncPlanFuzzCase
{
    private readonly RealStageInput _real = input.Real!;
    private readonly List<(string Table, string Name, string[] Columns)> _uniquesOnFreedKeyNames =
    [];
    private SchemaImportResult? _before;

    public List<string> Mutations { get; } = [];

    public string? TableSchema => input.TableSchema;

    /// <summary>選び方を当てる前の差分の行（網の差分の面と同じく初めの選択のまま）</summary>
    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    /// <summary>行の DB の外に置いたファイルのパス（<see cref="RealStageInput.OutsideFile"/> が null なら null）</summary>
    public string? OutsidePath { get; private set; }

    /// <summary>同期の前の探針の行（探針の名前ごと）</summary>
    public Dictionary<string, IReadOnlyList<string>> ProbesBefore { get; } =
        new(StringComparer.Ordinal);

    public FuzzLiveSchema BuildLive()
    {
        var live = new FuzzLiveSchema();
        var world = NewWorld();

        if (_real.OutsideFile is { } mode)
        {
            OutsidePath =
                dialect.OutsideFilePath
                ?? throw new InvalidOperationException(
                    $"[{dialect.Name}] the dialect cannot place a file outside the database (OutsideFile)"
                );
            OutsideFiles.Prepare(OutsidePath, mode);
        }

        if (input.LiveIsModel)
        {
            input.Live(world);
        }

        DeferUniquesOnFreedKeyNames(world.Live);
        live.Diagram.Entities.AddRange(world.Live.Entities);
        live.Diagram.Relationships.AddRange(world.Live.Relationships);
        live.UnimportedIndexes.AddRange(world.Live.UnimportedIndexes);
        live.InsertStatements.AddRange(
            dialect.RenamePrimaryKeyStatements(world.Live.PrimaryKeyNames)
        );
        live.InsertStatements.AddRange(
            _uniquesOnFreedKeyNames.Select(unique =>
                $"ALTER TABLE {dialect.Quote(unique.Table)} ADD CONSTRAINT {dialect.Quote(unique.Name)} "
                + $"UNIQUE ({string.Join(", ", unique.Columns.Select(dialect.Quote))});"
            )
        );
        live.AdminStatements.AddRange(RealStageInput.For(_real.AdminSetup, dialect.Name));
        live.PrepareStatements.AddRange(RealStageInput.For(_real.Prepare, dialect.Name));
        live.InsertStatements.AddRange(RealStageInput.For(_real.LiveSql, dialect.Name));
        live.InsertStatements.AddRange(RealStageInput.For(_real.Setup, dialect.Name));
        live.RawStatements.AddRange(
            RealStageInput
                .For(_real.RawSetup, dialect.Name)
                .Select(sql =>
                    OutsidePath is null
                        ? sql
                        : sql.Replace("{outside}", OutsidePath, StringComparison.Ordinal)
                )
        );

        // 取込が持ち帰らない索引は、DDL の後に生の文で作る（名前は表と列から）
        live.RawStatements.AddRange(
            world.Live.UnimportedIndexes.Select(index =>
                $"CREATE INDEX {dialect.Quote($"ix_{index.Table}_{string.Join("_", index.Columns)}")} "
                + $"ON {dialect.Quote(index.Table)} ({string.Join(", ", index.Columns.Select(dialect.Quote))});"
            )
        );
        return live;
    }

    /// <summary>
    /// 主キーに別名を付けて空く既定の主キー名を持つ一意制約を DDL の図から外し、別名を付けた後に足す一覧へ移す
    /// </summary>
    /// <param name="live">DB 側の図</param>
    /// <remarks>
    /// DDL の図は主キーの別名を持たないので、製品の DDL の入口は、既定の主キー名と同じ名前の一意制約がある図を断る。DB には、別名を付けた後なら
    /// 作れる。主キーが名前を持たない方言では、名前が重ならないので DDL のまま作る。
    /// </remarks>
    private void DeferUniquesOnFreedKeyNames(ExpectationSchema live)
    {
        if (!dialect.RenamePrimaryKeyStatements(live.PrimaryKeyNames).Any())
        {
            return;
        }

        var freed = live
            .PrimaryKeyNames.Keys.Select(table =>
                ConstraintNames.PrimaryKey(table, IdentifierLengthLimits.ForDbms(dialect.Name))
            )
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entity in live.Entities)
        {
            foreach (
                var unique in entity
                    .UniqueConstraints.Where(u => u.Name is { } name && freed.Contains(name))
                    .ToList()
            )
            {
                _uniquesOnFreedKeyNames.Add(
                    (entity.TableName, unique.Name!, ColumnNames(entity, unique))
                );
                entity.UniqueConstraints.Remove(unique);
            }
        }
    }

    private static string[] ColumnNames(Entity entity, UniqueConstraint unique) =>
        [.. unique.ColumnIds.Select(id => entity.Columns.Single(c => c.Id == id).Name)];

    public DbConnectionSettings ConnectionSettings(SyncPlanFuzzDialect target)
    {
        var settings = target.Settings;

        if (_real.ConnectionUser is var (userId, password))
        {
            settings.UserId = userId;
            settings.Password = password;
        }

        return settings;
    }

    public string ImportConnectionString(SyncPlanFuzzDialect target) =>
        _real.ConnectionUser is null
            ? target.ImportConnectionString
            : target.Provider.BuildConnectionString(ConnectionSettings(target));

    public async Task OnImportedAsync(
        SyncPlanFuzzDialect dialect,
        SchemaImportResult before,
        CancellationToken ct
    )
    {
        _before = before;

        // 取込が落とすと、名前の重なりの無い DB の行になって別の理由で緑になる
        foreach (var (table, name, columns) in _uniquesOnFreedKeyNames)
        {
            var entity = before.Entities.Single(e => e.TableName == table);

            if (
                !entity.UniqueConstraints.Any(u =>
                    u.Name == name && ColumnNames(entity, u).SequenceEqual(columns)
                )
            )
            {
                throw new InvalidOperationException(
                    $"[{dialect.Name}] the import lost the unique constraint {name} of {table}"
                );
            }
        }

        foreach (var name in _real.Probes)
        {
            ProbesBefore[name] = await SyncPlanCatalogProbes
                .RunAsync(dialect, name, ct)
                .ConfigureAwait(false);
        }
    }

    public void Mutate(List<Entity> entities, List<Relationship> relationships, FuzzLiveSchema live)
    {
        var world = NewWorld();
        world.TargetPreservesIds = _real.PreserveIdsReason is not null;

        if (world.TargetPreservesIds)
        {
            world.Live.Adopt(_before!.Entities, _before.Relationships);
        }
        else
        {
            world.Live.Adopt(entities, relationships);
        }

        input.Target!(world);
        entities.Clear();
        entities.AddRange(world.Target.Entities);
        relationships.Clear();
        relationships.AddRange(world.Target.Relationships);
    }

    public FuzzSelection Select(IReadOnlyList<SchemaDiffItem> items)
    {
        DiffLines = SyncPlanProjection.Diff(
            items,
            new Dictionary<SchemaDiffItem, int>(ReferenceEqualityComparer.Instance)
        );
        input.Select?.Invoke(items);
        return input.Select is null ? FuzzSelection.Default : FuzzSelection.ByKinds;
    }

    public string ScriptToRun(string script) =>
        _real.SavedFileSession is not { } session
            ? script
            : session
                + "\n"
                + SyncScriptFile.Compose(
                    new SyncScriptFileContent
                    {
                        Script = script,
                        DatabaseType = dialect.Provider.DisplayName,
                        DatabaseName = "saved",
                        TableSchema = null,
                        ManualRunNotes = dialect.Provider.SyncScriptBuilder.ManualRunNotes,
                        ContainsDestructiveChanges = false,
                        Warnings = string.Empty,
                    }
                );

    public bool IsOutsideImport(SchemaDiffItem item) =>
        _real.UnimportedDatabase is { } database
        && new[] { item.TableName, item.ParentEntity?.TableName, item.ChildEntity?.TableName }.Any(
            table => table?.StartsWith(database + ".", StringComparison.OrdinalIgnoreCase) == true
        );

    public bool IsOutsideImport(SchemaImportWarning warning) =>
        _real.UnimportedDatabase is not null
        && warning.Kind == SchemaImportWarningKind.ForeignKeyOutsideScope;

    private ExpectationWorld NewWorld() =>
        new(dialect.Name, dialect.Provider.GetSyncCapabilities(input.TableSchema));
}

/// <summary>期待の行の実 DB の段を流して照合する</summary>
internal static class SyncPlanRealRunner
{
    /// <summary>行を方言 1 つの実 DB で流し、問題の文を返す（汎用の表明 1〜5 の違反も問題）</summary>
    /// <param name="row">期待の行</param>
    /// <param name="dialect">方言</param>
    /// <param name="ct">取り消し</param>
    /// <param name="projections">先回りの並びの表明が照らした集合の数を足す先（空振りの検知に使う。要らなければ null）</param>
    public static async Task<IReadOnlyList<string>> RunAsync(
        ScenarioRow<SyncPlanExpectationInput> row,
        SyncPlanFuzzDialect dialect,
        CancellationToken ct,
        StrongBox<int>? projections = null
    )
    {
        var real = row.Input.Real!;
        var problems = new List<string>();
        var testCase = new ExpectationRealCase(row.Input, dialect);
        var facets = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        FuzzSeedOutcome outcome;

        try
        {
            outcome = await SyncPlanFuzzRunner
                .RunGuardedAsync(
                    dialect.Name,
                    0,
                    () =>
                        SyncPlanFuzzRunner.RunCaseAsync(
                            dialect,
                            testCase,
                            new FuzzSeedOutcome
                            {
                                Seed = 0,
                                Dialect = dialect.Name,
                                ScenarioId = row.Id,
                            },
                            ct
                        ),
                    row.Id
                )
                .ConfigureAwait(false);

            if (projections is not null)
            {
                projections.Value += outcome.LiveDependentProjections;
            }

            foreach (var name in real.Probes)
            {
                facets[ExpectationFacet.ProbePrefix + name] = await SyncPlanCatalogProbes
                    .RunAsync(dialect, name, ct)
                    .ConfigureAwait(false);
                facets[ExpectationFacet.ProbeBeforePrefix + name] =
                    testCase.ProbesBefore.TryGetValue(name, out var before) ? before : [];
            }

            foreach (
                var (name, _, sql) in real.Queries.Where(q =>
                    q.Dialect is null || q.Dialect == dialect.Name
                )
            )
            {
                facets[ExpectationFacet.ProbePrefix + name] = await SyncPlanCatalogProbes
                    .QueryAsync(dialect, sql, ct)
                    .ConfigureAwait(false);
            }

            if (real.SyncsAgain && outcome.Committed)
            {
                facets[ExpectationFacet.ProbePrefix + "again"] = await SyncPlanFuzzRunner
                    .SyncAgainAsync(dialect, outcome, row.Input.TableSchema, ct)
                    .ConfigureAwait(false);
            }

            foreach (
                var (name, _, sql) in real.AdminQueries.Where(q =>
                    q.Dialect is null || q.Dialect == dialect.Name
                )
            )
            {
                facets[ExpectationFacet.ProbePrefix + name] = await SyncPlanCatalogProbes
                    .QueryAsync(dialect, sql, ct, admin: true)
                    .ConfigureAwait(false);
            }

            if (real.RestoresAfterStop && !outcome.Committed)
            {
                await RestoreAsync(dialect, testCase, outcome, facets, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (var sql in RealStageInput.For(real.Teardown, dialect.Name))
            {
                await dialect.ExecuteSetupAsync(sql, ct).ConfigureAwait(false);
            }

            foreach (var sql in RealStageInput.For(real.AdminTeardown, dialect.Name))
            {
                await dialect.ExecuteAdminAsync(sql, ct).ConfigureAwait(false);
            }
        }

        // 汎用の表明 6：行の後に、製品の取込・実行器が DB のファイルを掴んでいない（ファイルの DB の方言だけ。
        // 掴んだままだと、取込・同期の直後に利用者がファイルを移動・削除できない）
        if (dialect.HeldFileProblem() is { } held)
        {
            problems.Add($"[{dialect.Name}] generic assertion: {held}");
        }

        // 汎用の表明 7：行の DB の外に置いたファイルが、製品の取込・計画・実行器で作られていない・書き換えられていない
        // （行の DB の原文に足した ATTACH・VACUUM INTO が製品の接続で流れない）
        if (testCase.OutsidePath is { } outside && real.OutsideFile is { } outsideMode)
        {
            if (OutsideFiles.Problem(outside, outsideMode) is { } outsideProblem)
            {
                problems.Add($"[{dialect.Name}] generic assertion 7: {outsideProblem}");
            }

            OutsideFiles.Remove(outside);
        }

        // 汎用の表明 1〜5 の違反はすべて行の問題（計画が警告しない失敗をわざと起こす行だけ、表明 1 を外す）
        foreach (var violation in outcome.Violations)
        {
            if (
                real.UnwarnedFailureReason is not null
                && violation.StartsWith(FailedWithoutReasonPrefix, StringComparison.Ordinal)
            )
            {
                continue;
            }

            problems.Add($"[{dialect.Name}] generic assertion: {violation}");
        }

        facets[ExpectationFacet.Outcome] =
        [
            outcome.Committed ? "committed" : "failed: " + FirstLine(outcome.Error),
        ];
        facets[ExpectationFacet.Error] = outcome.Committed
            ? []
            :
            [
                .. (outcome.Error ?? string.Empty)
                    .ReplaceLineEndings("\n")
                    .Split('\n')
                    .Select(l => l.TrimEnd())
                    .Where(l => l.Length > 0),
            ];
        facets[ExpectationFacet.Script] =
        [
            .. outcome
                .Script.ReplaceLineEndings("\n")
                .Split('\n')
                .Select(l => l.TrimEnd())
                .Where(l => l.Length > 0),
        ];
        facets[ExpectationFacet.Diff] = testCase.DiffLines;

        if (outcome.Plan is { } plan)
        {
            var labels = new Dictionary<SchemaDiffItem, int>(ReferenceEqualityComparer.Instance);

            foreach (
                var (facet, lines) in SyncPlanProjection.Plan(
                    plan,
                    labels,
                    outcome.Before?.Entities ?? []
                )
            )
            {
                facets[facet] = lines;
            }

            facets[ExpectationFacet.Detached] = outcome.Before is { } imported
                ?
                [
                    .. SyncDetachNoticeText
                        .Of(plan, imported, dialect.Provider.GetSyncCapabilities(null))
                        .Select(SyncDetachNoticeText.Line),
                ]
                : [];
        }

        facets[ExpectationFacet.Before] = outcome.Before is { } b
            ? SyncPlanRealProjection.Schema(b)
            : [];
        facets[ExpectationFacet.After] = outcome.After is { } a
            ? SyncPlanRealProjection.Schema(a)
            : [];
        facets[ExpectationFacet.AfterDiff] = outcome.AfterDiffItems is { } afterDiff
            ? SyncPlanProjection.Diff(
                afterDiff,
                new Dictionary<SchemaDiffItem, int>(ReferenceEqualityComparer.Instance)
            )
            : [];

        foreach (
            var expectation in real.Expect.Expectations.Where(e =>
                e.Capability is null || e.Capability == dialect.Name
            )
        )
        {
            var lines = facets.TryGetValue(expectation.Facet, out var found) ? found : [];
            var problem =
                expectation.Match == ExpectationMatch.SameAs
                    ? expectation.CheckSame(
                        lines,
                        facets.TryGetValue(expectation.Patterns[0], out var other) ? other : []
                    )
                    : expectation.Check(lines);

            if (problem is not null)
            {
                problems.Add($"[{dialect.Name}] {problem}");
            }
        }

        if (problems.Count > 0 && outcome.Error is { Length: > 0 } error)
        {
            problems.Add($"[{dialect.Name}] error: {FirstLine(error)}");
        }

        return [.. problems.Select(p => $"{row.Id}: {p}")];
    }

    /// <summary>
    /// 途中で止まった同期の後に、画面と同じ手順で、外れたままの制約の一覧を取り、1 つずつ戻して取り込み直す
    /// </summary>
    /// <remarks>
    /// 何が外れたままか・どの文で戻すかは製品（<see cref="MissingConstraintTracker"/> と <see cref="ConstraintRestorePlans"/>）に
    /// 答えさせ、合っているかは行の期待が前後の図で見る。
    /// </remarks>
    private static async Task RestoreAsync(
        SyncPlanFuzzDialect dialect,
        ExpectationRealCase testCase,
        FuzzSeedOutcome outcome,
        Dictionary<string, IReadOnlyList<string>> facets,
        CancellationToken ct
    )
    {
        // 計画の前に失敗した行（seed threw）は、違反として別に出る
        if (outcome is not { Plan: { } plan, Before: { } before, After: { } stopped })
        {
            return;
        }

        var provider = dialect.Provider;
        var capabilities = provider.GetSyncCapabilities(testCase.TableSchema);
        var tracker = new MissingConstraintTracker(capabilities);
        tracker.Begin(before, plan);
        IReadOnlyList<SchemaConstraint> missing =
        [
            .. tracker.Observe(stopped).Select(m => m.Constraint),
        ];
        var refused = new List<string>();

        foreach (var restore in ConstraintRestorePlans.Of(missing, tracker.Present, capabilities))
        {
            var result = await provider
                .SyncExecutor.ExecuteAsync(
                    testCase.ConnectionSettings(dialect),
                    provider.SyncScriptBuilder.Build(restore.Plan),
                    ct
                )
                .ConfigureAwait(false);

            if (!result.Committed)
            {
                refused.Add(
                    $"refused {SyncFailureWorld.Describe(restore.Constraint)}: {FirstLine(result.Error)}"
                );
            }
        }

        var restored = await SyncPlanFuzzRunner
            .ImportAsync(
                dialect,
                testCase.TableSchema,
                ct,
                testCase.ImportConnectionString(dialect)
            )
            .ConfigureAwait(false);
        facets[ExpectationFacet.Missing] = [.. missing.Select(SyncFailureWorld.Describe)];
        facets[ExpectationFacet.Restored] =
        [
            .. SyncPlanRealProjection.Schema(restored),
            .. refused,
        ];
    }

    /// <summary>表明 1（失敗したのに警告が無い）の違反の文の頭</summary>
    private const string FailedWithoutReasonPrefix = "failed without a reason:";

    private static string FirstLine(string? text) =>
        text?.ReplaceLineEndings("\n").Split('\n', 2)[0].Trim() ?? string.Empty;
}

/// <summary>取り込んだ図を、実 DB の段の面の行へ写す</summary>
internal static class SyncPlanRealProjection
{
    /// <summary>
    /// 取り込んだ図の行（表の名前の序数順に、表ごとに <c>table</c>・<c>col</c>（列の並び）・<c>pk</c>・<c>uq</c>（名前の序数順）・
    /// <c>desc</c> の行、続けて <c>fk</c>・<c>aux</c>・<c>import-warning</c> の行をそれぞれ序数順に）
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>table {表}</c></item>
    /// <item><c>col {表}.{列} {型} null|notnull[ pk][ computed][ identity]</c></item>
    /// <item><c>pk {表} ({列},…)</c>（実効順・主キーがあるときだけ）</item>
    /// <item><c>uq {表} {名前|-} ({列},…)</c></item>
    /// <item><c>desc {表}[.{列}] "{説明}"</c>（説明があるときだけ）</item>
    /// <item><c>fk {子} {名前|-} ({子の列},…) -&gt; {親}({親の列},…) del={OnDelete} upd={OnUpdate}</c></item>
    /// <item><c>aux {表} {種類} {名前}</c></item>
    /// <item><c>import-warning {種類}({表})[: {対象} {補足}]</c></item>
    /// </list>
    /// </remarks>
    public static IReadOnlyList<string> Schema(SchemaImportResult import)
    {
        var lines = new List<string>();
        var byId = import.Entities.ToDictionary(e => e.Id);

        foreach (var entity in import.Entities.OrderBy(e => e.TableName, StringComparer.Ordinal))
        {
            var t = entity.TableName;
            lines.Add("table " + t);

            foreach (var column in entity.Columns)
            {
                lines.Add($"col {t}.{column.Name} {SyncPlanProjection.ColumnText(column)}");
            }

            var pk = entity.GetPrimaryKeyColumnsInOrder();

            if (pk.Count > 0)
            {
                lines.Add($"pk {t} ({string.Join(",", pk.Select(c => c.Name))})");
            }

            foreach (
                var unique in entity
                    .UniqueConstraints.Select(u =>
                        $"uq {t} {u.Name ?? "-"} ({string.Join(",", u.ColumnIds.Select(id => entity.Columns.FirstOrDefault(c => c.Id == id)?.Name ?? "?"))})"
                    )
                    .OrderBy(l => l, StringComparer.Ordinal)
            )
            {
                lines.Add(unique);
            }

            if (DescriptionText.IsPresent(entity.Description))
            {
                lines.Add($"desc {t} \"{entity.Description}\"");
            }

            foreach (
                var column in entity.Columns.Where(c => DescriptionText.IsPresent(c.Description))
            )
            {
                lines.Add($"desc {t}.{column.Name} \"{column.Description}\"");
            }
        }

        lines.AddRange(
            import
                .Relationships.Select(r =>
                {
                    var parent = byId[r.SourceEntityId];
                    var child = byId[r.TargetEntityId];
                    string Name(Entity e, Guid id) =>
                        e.Columns.FirstOrDefault(c => c.Id == id)?.Name ?? "?";
                    return $"fk {child.TableName} {r.ConstraintName ?? "-"} "
                        + $"({string.Join(",", r.ColumnPairs.Select(p => Name(child, p.TargetColumnId)))}) -> "
                        + $"{parent.TableName}({string.Join(",", r.ColumnPairs.Select(p => Name(parent, p.SourceColumnId)))}) "
                        + $"del={r.OnDelete} upd={r.OnUpdate}";
                })
                .OrderBy(l => l, StringComparer.Ordinal)
        );
        lines.AddRange(
            import
                .AuxiliaryObjects.Select(a => $"aux {a.TableName} {a.Kind} {a.Name}")
                .OrderBy(l => l, StringComparer.Ordinal)
        );
        lines.AddRange(
            import
                .Warnings.Select(w =>
                    $"import-warning {w.Kind}({w.TableName})"
                    + (
                        w.Subject.Length > 0 || w.Detail.Length > 0
                            ? $": {w.Subject} {w.Detail}".TrimEnd()
                            : ""
                    )
                )
                .OrderBy(l => l, StringComparer.Ordinal)
        );

        return lines;
    }
}
