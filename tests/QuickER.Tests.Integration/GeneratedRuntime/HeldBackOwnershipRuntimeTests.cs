using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.GeneratedTranslatorParityEfCoreFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EF Core 版 Repository の 2 つめの文脈（<c>EfCoreRepositoryCore.HeldBackContext</c>）を戻した後に、同じファクトリが貸し出す文脈が
/// 使える状態かを、ドライバ × 作り方 × 貸し出しの形の表（<see cref="HeldBackOwnershipRows"/>）で検証するテストクラス（DB に接続しない）
/// </summary>
/// <remarks>
/// <para>
/// 1 行の流れ：ファクトリから最初の文脈と 2 つめの文脈を借り、最初の文脈の接続を共有の接続にして 2 つめの文脈から
/// <c>HeldBackContext</c> を作り（private の入れ子なので反射で作る）、破棄し、同じファクトリから次の文脈を借りる。表明は 3 つ：
/// 次の文脈の接続文字列が 2 つめの文脈を借りたときと同じ設定（<see cref="SameConnectionString"/>）・次の文脈の接続が開ける・
/// 利用者が持ち続ける接続を破棄していない。
/// </para>
/// <para>
/// 「開ける」は開いたときの例外の型で決める（<see cref="OpenProblem"/>）。接続先はどれも繋がらない宛先（ループバックのポート 1・
/// SQLite はメモリの DB）で、サーバーが無いことによる失敗は開けた扱い、破棄済み（<see cref="ObjectDisposedException"/>）と
/// 接続文字列を失った・破棄された接続（<see cref="InvalidOperationException"/>）は開けない扱いにする。破棄しても開ける
/// Microsoft.Data.Sqlite の接続は、この判定では破棄を見分けられない（接続文字列の表明だけが効く）。ドライバの接続のプールは
/// 使わない（失敗した宛先へ並べて開くと、プールの待ちの <see cref="InvalidOperationException"/> が破棄と見分けられない）。
/// </para>
/// <para>
/// 生成物は SQL Server 方言の翻訳パリティのフィクスチャで、同じ DbContext の型をどのプロバイダでも構成する。モデルは組まない
/// （接続を取り出すだけで、問い合わせを流さない）。
/// </para>
/// </remarks>
[RuntimeCell(RuntimeFeatures.HeldBackOwnership, RuntimeTarget.EfCoreSqlServer)]
[RuntimeCell(RuntimeFeatures.HeldBackOwnership, RuntimeTarget.EfCoreSqlite)]
[RuntimeCell(RuntimeFeatures.HeldBackOwnership, RuntimeTarget.EfCorePostgreSql)]
[RuntimeCell(RuntimeFeatures.HeldBackOwnership, RuntimeTarget.EfCoreMySql)]
[RuntimeCell(RuntimeFeatures.HeldBackOwnership, RuntimeTarget.EfCoreOracle)]
public sealed class HeldBackOwnershipRuntimeTests
{
    /// <summary>行 Id（Theory のデータ）</summary>
    public static TheoryData<string> Ids => HeldBackOwnershipRows.Table.Ids();

    /// <summary>ドライバ（Theory のデータ）</summary>
    public static TheoryData<HeldBackDriver> Drivers => [.. Enum.GetValues<HeldBackDriver>()];

    [Theory(
        DisplayName = "2 つめの文脈を戻した後に、同じファクトリが貸し出す文脈の接続が使え、利用者の接続を破棄しない"
    )]
    [MemberData(nameof(Ids))]
    public async Task HeldBackContext_LeavesNextLeaseUsable(string id)
    {
        var row = HeldBackOwnershipRows.Table[id].Input;
        await using var factory = new HeldBackFactory(row);
        List<string> problems = [];
        DbConnection? userConnection = null;
        string? expectedConnectionString = null;
        var saves = row.Sequence == HeldBackSequence.TwoSaves ? 2 : 1;

        for (var save = 1; save <= saves; save++)
        {
            var first = factory.CreateDbContext();
            var second = factory.CreateDbContext();
            var shared = first.Database.GetDbConnection();
            userConnection = row.UserKeepsConnection ? factory.UserConnectionOf(second) : null;
            expectedConnectionString = second.Database.GetConnectionString();
            var own = second.Database.GetDbConnection();
            var switched = 0;
            var nested = row.Sequence == HeldBackSequence.Nested ? factory.ArmNested(second) : null;

            await using (CreateHeldBack(second, shared))
            {
                switched = factory.Disposals.Count;

                // 最初の文脈を先に戻すと、プールするファクトリの 2 回目の保存は同じ 2 つめの文脈をもう一度差し替える
                if (row.Sequence == HeldBackSequence.TwoSaves)
                {
                    await first.DisposeAsync();
                }
            }

            if (nested is not null)
            {
                problems.AddRange(await nested.ProblemsAsync());
            }

            if (
                row.Interception == HeldBackInterception.Added
                && factory.Disposals.ForReal(own, 0, switched)
            )
            {
                problems.Add(
                    $"{save} 回目：共有の接続へ差し替えるときに、EF Core が文脈の接続を破棄した"
                );
            }

            // HeldBackContext は戻した後に文脈を破棄する：プールしないファクトリでは本当の破棄で、文脈は元の持ち主のとおりに接続を扱う
            if (
                row.Interception == HeldBackInterception.Added
                && row.Pooling == HeldBackPooling.NotPooled
            )
            {
                var disposed = factory.Disposals.ForReal(own, switched);

                if (row.ContextOwnsConnection && !disposed)
                {
                    problems.Add(
                        $"{save} 回目：普通に破棄した文脈が自分の接続を破棄していない（接続が漏れる）"
                    );
                }

                if (!row.ContextOwnsConnection && disposed)
                {
                    problems.Add($"{save} 回目：普通に破棄した文脈が利用者の接続を破棄した");
                }
            }
        }

        var next = factory.CreateDbContext();
        var nextConnectionString = next.Database.GetConnectionString();

        if (!SameConnectionString(row.Driver, expectedConnectionString, nextConnectionString))
        {
            problems.Add(
                $"次の文脈の接続文字列が借りる前と違う：前 '{expectedConnectionString}'・後 '{nextConnectionString}'"
            );
        }

        // 開くのは繋がらない宛先への待ちなので、次の文脈の接続と利用者の接続を並べて開く（同じ接続なら 1 回だけ開く）
        var nextConnection = next.Database.GetDbConnection();
        var nextOpen = Task.Run(() => OpenProblem(nextConnection));
        var userOpen = Task.Run(() =>
            userConnection is null || ReferenceEquals(userConnection, nextConnection)
                ? null
                : OpenProblem(userConnection)
        );

        if (await nextOpen is { } nextProblem)
        {
            problems.Add($"次の文脈の接続が開けない：{nextProblem}");
        }

        if (await userOpen is { } userProblem)
        {
            problems.Add($"利用者が持ち続ける接続が開けない：{userProblem}");
        }

        if (HeldBackOwnershipRows.Known.TryGetValue(id, out var known))
        {
            problems
                .Should()
                .NotBeEmpty($"{id} は既知の失敗（{known}）なのに直っている。Known から消す");
            return;
        }

        problems.Should().BeEmpty($"{id}：{string.Join(" / ", problems)}");
    }

    /// <summary>
    /// EF Core が接続の破棄を頼んだ記録（接続と、頼みがインターセプターに止められたか。インターセプターの並びの最後に足す）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 文脈が自分の接続を破棄したかは、ドライバの破棄の見え方でなく、EF Core が破棄を頼んだか（止められずに通ったか）で見る。
    /// Npgsql と ODP.NET は破棄で <see cref="System.ComponentModel.Component.Disposed"/> を鳴らさず、Microsoft.Data.Sqlite は
    /// 破棄しても開け、MySql.Data は <c>DisposeAsync</c> で接続を破棄しない（<c>DbContext.DisposeAsync</c> の経路では、
    /// HeldBackContext を通らない文脈でも接続が開けるまま残る）ので、どれもドライバの側からは見分けられない。
    /// </para>
    /// </remarks>
    private sealed class DisposalRecorder
        : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
    {
        private readonly List<(DbConnection Connection, bool Suppressed)> _records = [];
        private readonly Lock _gate = new();

        /// <summary>今までの記録の数（記録の位置の印）</summary>
        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _records.Count;
                }
            }
        }

        /// <summary>
        /// 位置 <paramref name="from"/> から <paramref name="to"/> の手前（null は最後）までに、EF Core が接続を止められずに破棄したか
        /// </summary>
        /// <param name="connection">接続</param>
        /// <param name="from">記録の位置の始め</param>
        /// <param name="to">記録の位置の終わり</param>
        public bool ForReal(DbConnection connection, int from = 0, int? to = null)
        {
            lock (_gate)
            {
                var end = to ?? _records.Count;

                for (var index = from; index < end; index++)
                {
                    if (
                        ReferenceEquals(_records[index].Connection, connection)
                        && !_records[index].Suppressed
                    )
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult ConnectionDisposing(
            DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result
        )
        {
            Record(connection, result);
            return result;
        }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> ConnectionDisposingAsync(
            DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result
        )
        {
            Record(connection, result);
            return new(result);
        }

        private void Record(
            DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result
        )
        {
            lock (_gate)
            {
                _records.Add((connection, result.IsSuppressed));
            }
        }
    }

    /// <summary>入れ子の流れの結果（2 つめの文脈の接続の破棄の最中に、ほかの文脈を破棄し、別の文脈を差し替えた）</summary>
    private sealed class NestedRun(HeldBackOwnershipCase row, DisposalRecorder disposals)
    {
        /// <summary>入れ子の流れが始まったか</summary>
        public bool Fired { get; set; }

        /// <summary>普通に破棄したほかの文脈の接続</summary>
        public DbConnection? Bystander { get; set; }

        /// <summary>入れ子で差し替えた文脈とその元の接続と、差し替えた HeldBackContext</summary>
        public (
            QuickErDbContext Context,
            DbConnection Own,
            IAsyncDisposable HeldBack
        )? Other { get; set; }

        public async Task<IReadOnlyList<string>> ProblemsAsync()
        {
            List<string> problems = [];

            if (!Fired || Bystander is null || Other is null)
            {
                problems.Add(
                    "入れ子の流れが始まらなかった（2 つめの文脈の接続の破棄が呼ばれていない）"
                );
                return problems;
            }

            if (!disposals.ForReal(Bystander))
            {
                problems.Add(
                    "入れ子：差し替えの最中に普通に破棄したほかの文脈が、自分の接続を破棄していない"
                );
            }

            var (context, own, heldBack) = Other.Value;
            await heldBack.DisposeAsync();

            if (row.Pooling == HeldBackPooling.Pooled)
            {
                if (!ReferenceEquals(context.Database.GetDbConnection(), own))
                {
                    problems.Add("入れ子：同時に差し替えた別の文脈が元の接続に戻っていない");
                }
                else if (OpenProblem(own) is { } problem)
                {
                    problems.Add($"入れ子：同時に差し替えた別の文脈の接続が開けない：{problem}");
                }
            }
            else if (!disposals.ForReal(own))
            {
                problems.Add(
                    "入れ子：同時に差し替えた別の文脈を戻して破棄しても、自分の接続を破棄していない"
                );
            }

            return problems;
        }
    }

    /// <summary>
    /// 入れ子の流れを始めるインターセプター（狙った文脈の接続の破棄が呼ばれた 1 回目に、ほかの文脈を普通に破棄し、別の文脈を差し替える）
    /// </summary>
    private sealed class NestingInterceptor(HeldBackFactory factory)
        : Microsoft.EntityFrameworkCore.Diagnostics.DbConnectionInterceptor
    {
        public QuickErDbContext? Target { get; set; }

        public NestedRun? Run { get; set; }

        public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult ConnectionDisposing(
            DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.ConnectionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result
        )
        {
            if (Run is not { Fired: false } run || !ReferenceEquals(eventData.Context, Target))
            {
                return result;
            }

            run.Fired = true;
            var bystander = factory.CreateDbContext();
            run.Bystander = bystander.Database.GetDbConnection();
            HeldBackFactory.DisposeNow(bystander);

            var otherFirst = factory.CreateDbContext();
            var other = factory.CreateDbContext();
            var otherOwn = other.Database.GetDbConnection();
            run.Other = (
                other,
                otherOwn,
                CreateHeldBack(other, otherFirst.Database.GetDbConnection())
            );
            return result;
        }
    }

    /// <summary>
    /// 2 つの接続文字列が同じ設定か（ドライバの接続文字列のビルダーで正規化したキーと値の集合が同じ。MySql.Data の接続はキーを正規化した綴りで返す。EF Core の SQL Server のプロバイダが接続文字列から接続を作るときに足す
    /// 既定の <c>Application Name</c>＝<c>EFCore/</c> で始まる値は数えない。どちらも null か空なら同じ）
    /// </summary>
    private static bool SameConnectionString(
        HeldBackDriver driver,
        string? expected,
        string? actual
    )
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(actual))
        {
            return string.IsNullOrEmpty(expected) && string.IsNullOrEmpty(actual);
        }

        return Settings(driver, expected).EquivalentTo(Settings(driver, actual));

        static DbConnectionStringBuilder Settings(HeldBackDriver driver, string connectionString)
        {
            var builder = new DbConnectionStringBuilder
            {
                ConnectionString = DriverBuilder(driver, connectionString).ConnectionString,
            };

            if (
                builder.TryGetValue("Application Name", out var name)
                && name is string text
                && text.StartsWith("EFCore/", StringComparison.Ordinal)
            )
            {
                builder.Remove("Application Name");
            }

            return builder;
        }

        static DbConnectionStringBuilder DriverBuilder(
            HeldBackDriver driver,
            string connectionString
        ) =>
            driver switch
            {
                HeldBackDriver.SqlClient => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(
                    connectionString
                ),
                HeldBackDriver.Sqlite => new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(
                    connectionString
                ),
                HeldBackDriver.Npgsql => new Npgsql.NpgsqlConnectionStringBuilder(connectionString),
                HeldBackDriver.MySqlData => new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(
                    connectionString
                ),
                HeldBackDriver.OdpNet =>
                    new Oracle.ManagedDataAccess.Client.OracleConnectionStringBuilder(
                        connectionString
                    ),
                _ => throw new ArgumentOutOfRangeException(nameof(driver)),
            };
    }

    [Theory(
        DisplayName = "開けたかの判定は、新しい接続を開けた扱いにし、破棄した接続を開けない扱いにする（Sqlite は破棄しても開ける）"
    )]
    [MemberData(nameof(Drivers))]
    public void OpenProblem_SeparatesFreshFromDisposed(HeldBackDriver driver)
    {
        OpenProblem(HeldBackFactory.NewConnection(driver)).Should().BeNull();

        var disposed = HeldBackFactory.NewConnection(driver);
        disposed.Dispose();
        var problem = OpenProblem(disposed);

        if (driver == HeldBackDriver.Sqlite)
        {
            problem
                .Should()
                .BeNull("Microsoft.Data.Sqlite の接続は破棄しても接続文字列を保ち、開ける");
        }
        else
        {
            problem.Should().NotBeNull();
        }
    }

    [Fact(
        DisplayName = "ドライバ × 作り方の全組が、どちらの貸し出しの形の行か、理由つきの作らない組のちょうど一方にある"
    )]
    public void Rows_CoverEveryCombinationOrExclusion()
    {
        List<string> problems = [];

        foreach (var driver in Enum.GetValues<HeldBackDriver>())
        {
            foreach (var construction in Enum.GetValues<HeldBackConstruction>())
            {
                var exclusions = HeldBackOwnershipRows
                    .Excluded.Where(exclusion =>
                        exclusion.Driver == driver && exclusion.Construction == construction
                    )
                    .ToList();
                var rows = HeldBackOwnershipRows
                    .Table.Where(row =>
                        row.Input.Driver == driver && row.Input.Construction == construction
                    )
                    .Select(row => (row.Input.Pooling, row.Input.Interception, row.Input.Sequence))
                    .ToList();
                var expected = (
                    from interception in Enum.GetValues<HeldBackInterception>()
                    from sequence in Enum.GetValues<HeldBackSequence>()
                    where HeldBackOwnershipRows.SequenceRuns(construction, interception, sequence)
                    from pooling in Enum.GetValues<HeldBackPooling>()
                    select (pooling, interception, sequence)
                ).ToList();

                if (exclusions.Count > 1)
                {
                    problems.Add($"{driver} × {construction} の作らない組が重複している");
                }

                if (exclusions.Count == 1 && rows.Count > 0)
                {
                    problems.Add($"{driver} × {construction} は作らない組なのに行がある");
                }

                if (exclusions.Count == 0 && !rows.Order().SequenceEqual(expected.Order()))
                {
                    problems.Add(
                        $"{driver} × {construction} の行が、貸し出しの形 × 流す組（インターセプター × 流れ）の全部とちょうど同じでない"
                    );
                }

                if (
                    exclusions.Count == 1
                    && FactorInventoryGuard.IsVagueReason(exclusions[0].Reason)
                )
                {
                    problems.Add($"{driver} × {construction} の作らない理由が具体的でない");
                }
            }
        }

        var ids = HeldBackOwnershipRows
            .Table.Select(row => row.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (id, reason) in HeldBackOwnershipRows.Known)
        {
            if (!ids.Contains(id))
            {
                problems.Add($"既知の失敗 {id} は表に無い行を名指している");
            }
            else if (
                HeldBackOwnershipRows.Table[id].Input.Interception != HeldBackInterception.Absent
            )
            {
                problems.Add(
                    $"既知の失敗 {id} はインターセプターがある行（既知の失敗はインターセプターが無い構成の割り切りだけ）"
                );
            }

            if (FactorInventoryGuard.IsVagueReason(reason))
            {
                problems.Add($"既知の失敗 {id} の理由が具体的でない");
            }
        }

        problems.Should().BeEmpty(string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// 接続を開いたときの問題（開けた・サーバーが無いことで失敗したなら null、破棄済み・接続文字列を失った接続なら例外の型と文の先頭）
    /// </summary>
    /// <param name="connection">接続</param>
    internal static string? OpenProblem(DbConnection connection)
    {
        try
        {
            connection.Open();
            connection.Close();
            return null;
        }
        catch (Exception exception)
            when (exception is ObjectDisposedException or InvalidOperationException)
        {
            return $"{exception.GetType().Name}: {exception.Message.Split('\n')[0].Trim()}";
        }
        catch (Exception)
        {
            // サーバーが無いことによる接続の失敗は、接続そのものは使える扱い
            return null;
        }
    }

    /// <summary>2 つめの文脈を共有の接続へ差し替えた <c>HeldBackContext</c>（反射で作る）</summary>
    private static IAsyncDisposable CreateHeldBack(QuickErDbContext context, DbConnection shared)
    {
        var type = typeof(EfCoreRepositoryCore<,,>)
            .GetNestedType("HeldBackContext", BindingFlags.NonPublic)!
            .MakeGenericType(typeof(ProbeEntity), typeof(int), typeof(QuickErDbContext));

        return (IAsyncDisposable)Activator.CreateInstance(type, context, shared)!;
    }

    /// <summary>行のドライバ・作り方・貸し出しの形で文脈を貸し出すファクトリ（作った文脈と接続は破棄で片付ける）</summary>
    private sealed class HeldBackFactory(HeldBackOwnershipCase row)
        : IDbContextFactory<QuickErDbContext>,
            IAsyncDisposable
    {
        private readonly Queue<PooledContext> _returned = new();
        private readonly List<PooledContext> _pooled = [];
        private readonly List<QuickErDbContext> _created = [];
        private readonly List<DbConnection> _connections = [];
        private readonly Dictionary<QuickErDbContext, DbConnection> _userConnections = [];
        private DbConnection[]? _alternating;
        private DbDataSource? _dataSource;
        private NestingInterceptor? _nesting;

        /// <summary>EF Core が接続の破棄を頼んだ記録（ファクトリが作る全部の文脈）</summary>
        public DisposalRecorder Disposals { get; } = new();
        private int _leases;

        /// <summary>繋がらない宛先の接続文字列</summary>
        public static string ConnectionStringOf(HeldBackDriver driver) =>
            driver switch
            {
                HeldBackDriver.SqlClient =>
                    "Data Source=tcp:127.0.0.1,1;Connect Timeout=1;Encrypt=False;Pooling=False",
                HeldBackDriver.Sqlite => "Data Source=:memory:",
                HeldBackDriver.Npgsql => "Host=127.0.0.1;Port=1;Timeout=1;Pooling=False",
                HeldBackDriver.MySqlData =>
                    "Server=127.0.0.1;Port=1;Connect Timeout=1;Pooling=False",
                HeldBackDriver.OdpNet =>
                    "Data Source=127.0.0.1:1/quicker;Connection Timeout=1;Pooling=False",
                _ => throw new ArgumentOutOfRangeException(nameof(driver)),
            };

        /// <summary>ドライバの新しい接続（繋がらない宛先）</summary>
        public static DbConnection NewConnection(HeldBackDriver driver)
        {
            var connectionString = ConnectionStringOf(driver);

            return driver switch
            {
                HeldBackDriver.SqlClient => new Microsoft.Data.SqlClient.SqlConnection(
                    connectionString
                ),
                HeldBackDriver.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection(
                    connectionString
                ),
                HeldBackDriver.Npgsql => new Npgsql.NpgsqlConnection(connectionString),
                HeldBackDriver.MySqlData => new MySql.Data.MySqlClient.MySqlConnection(
                    connectionString
                ),
                HeldBackDriver.OdpNet => new Oracle.ManagedDataAccess.Client.OracleConnection(
                    connectionString
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(driver)),
            };
        }

        /// <summary>文脈に渡した利用者の接続</summary>
        public DbConnection UserConnectionOf(QuickErDbContext context) => _userConnections[context];

        public QuickErDbContext CreateDbContext()
        {
            var lease = _leases++;

            if (row.Pooling == HeldBackPooling.Pooled && _returned.TryDequeue(out var reused))
            {
                return reused;
            }

            var connection = ConnectionFor(lease);
            var options = OptionsWith(
                row.Construction switch
                {
                    HeldBackConstruction.PassedNotOwned => (connection, false),
                    HeldBackConstruction.PassedOwned => (connection, true),
                    _ => (null, false),
                }
            );
            QuickErDbContext context;

            if (row.Pooling == HeldBackPooling.Pooled)
            {
                var pooled = new PooledContext(options, _returned);
                _pooled.Add(pooled);
                context = pooled;
            }
            else
            {
                context = new QuickErDbContext(options);
                _created.Add(context);
            }

            switch (row.Construction)
            {
                case HeldBackConstruction.RuntimeConnectionString:
                    context.Database.SetConnectionString(ConnectionStringOf(row.Driver));
                    break;

                case HeldBackConstruction.AttachedNotOwned:
                    context.Database.SetDbConnection(connection, contextOwnsConnection: false);
                    break;

                case HeldBackConstruction.AttachedOwned:
                    context.Database.SetDbConnection(connection, contextOwnsConnection: true);
                    break;
            }

            if (row.UserKeepsConnection)
            {
                _userConnections[context] = connection!;
            }

            return context;
        }

        /// <summary>
        /// 貸し出しに使う接続（利用者が持ち続ける接続は、プールしないなら 2 本を交互に、プールするなら文脈ごとに 1 本。
        /// 文脈に持たせる接続は文脈ごとに新しく作る）
        /// </summary>
        private DbConnection? ConnectionFor(int lease)
        {
            switch (row.Construction)
            {
                case HeldBackConstruction.PassedNotOwned
                or HeldBackConstruction.AttachedNotOwned
                    when row.Pooling == HeldBackPooling.NotPooled:
                    _alternating ??=
                    [
                        Track(NewConnection(row.Driver)),
                        Track(NewConnection(row.Driver)),
                    ];
                    return _alternating[lease & 1];

                case HeldBackConstruction.PassedNotOwned
                or HeldBackConstruction.AttachedNotOwned
                or HeldBackConstruction.PassedOwned
                or HeldBackConstruction.AttachedOwned:
                    return Track(NewConnection(row.Driver));

                default:
                    return null;
            }
        }

        private DbConnection Track(DbConnection connection)
        {
            _connections.Add(connection);
            return connection;
        }

        private DbContextOptions<QuickErDbContext> OptionsWith(
            (DbConnection? Connection, bool Owned) passed
        )
        {
            var builder = new DbContextOptionsBuilder<QuickErDbContext>();
            var connectionString =
                row.Construction == HeldBackConstruction.ConnectionString
                    ? ConnectionStringOf(row.Driver)
                    : null;

            if (row.Construction == HeldBackConstruction.DataSource)
            {
                _dataSource ??= Npgsql.NpgsqlDataSource.Create(ConnectionStringOf(row.Driver));
                builder.UseNpgsql(_dataSource).IgnoreServiceProviderCacheLimit();
                return WithInterceptors(builder);
            }

            switch (row.Driver)
            {
                case HeldBackDriver.SqlClient:
                    _ =
                        passed.Connection is not null
                            ? builder
                                .UseSqlServer(passed.Connection, passed.Owned)
                                .IgnoreServiceProviderCacheLimit()
                        : connectionString is not null
                            ? builder
                                .UseSqlServer(connectionString)
                                .IgnoreServiceProviderCacheLimit()
                        : builder.UseSqlServer().IgnoreServiceProviderCacheLimit();
                    break;

                case HeldBackDriver.Sqlite:
                    _ =
                        passed.Connection is not null
                            ? builder
                                .UseSqlite(passed.Connection, passed.Owned)
                                .IgnoreServiceProviderCacheLimit()
                        : connectionString is not null
                            ? builder.UseSqlite(connectionString).IgnoreServiceProviderCacheLimit()
                        : builder.UseSqlite().IgnoreServiceProviderCacheLimit();
                    break;

                case HeldBackDriver.Npgsql:
                    _ =
                        passed.Connection is not null
                            ? builder
                                .UseNpgsql(passed.Connection, passed.Owned)
                                .IgnoreServiceProviderCacheLimit()
                        : connectionString is not null
                            ? builder.UseNpgsql(connectionString).IgnoreServiceProviderCacheLimit()
                        : builder.UseNpgsql().IgnoreServiceProviderCacheLimit();
                    break;

                case HeldBackDriver.MySqlData:
                    // UseMySQL は渡した接続を文脈に持たせない（contextOwnsConnection を受けない＝作らない組）
                    _ =
                        passed.Connection is not null
                            ? builder.UseMySQL(passed.Connection).IgnoreServiceProviderCacheLimit()
                        : connectionString is not null
                            ? builder.UseMySQL(connectionString).IgnoreServiceProviderCacheLimit()
                        : builder.UseMySQL().IgnoreServiceProviderCacheLimit();
                    break;

                case HeldBackDriver.OdpNet:
                    _ =
                        passed.Connection is not null
                            ? builder
                                .UseOracle(passed.Connection, passed.Owned)
                                .IgnoreServiceProviderCacheLimit()
                        : connectionString is not null
                            ? builder.UseOracle(connectionString).IgnoreServiceProviderCacheLimit()
                        : builder.UseOracle().IgnoreServiceProviderCacheLimit();
                    break;
            }

            return WithInterceptors(builder);
        }

        /// <summary>行のインターセプターの有無と流れに合わせてインターセプターを足したオプション</summary>
        private DbContextOptions<QuickErDbContext> WithInterceptors(
            DbContextOptionsBuilder<QuickErDbContext> builder
        )
        {
            if (row.Interception == HeldBackInterception.Added)
            {
                builder.AddInterceptors(HeldBackConnectionInterceptor.Instance);
            }

            if (row.Sequence == HeldBackSequence.Nested)
            {
                _nesting ??= new NestingInterceptor(this);
                builder.AddInterceptors(_nesting);
            }

            // 記録は並びの最後：前のインターセプターが破棄を止めたかを見る
            builder.AddInterceptors(Disposals);

            return builder.Options;
        }

        /// <summary>狙った文脈の接続の破棄が呼ばれた 1 回目に、入れ子の流れを始めるようにする</summary>
        /// <param name="target">狙う文脈</param>
        public NestedRun ArmNested(QuickErDbContext target)
        {
            var run = new NestedRun(row, Disposals);
            _nesting!.Target = target;
            _nesting.Run = run;
            return run;
        }

        /// <summary>文脈を本当に破棄する（プールの文脈も貸し出しの列へ戻さない）</summary>
        /// <param name="context">文脈</param>
        public static void DisposeNow(QuickErDbContext context)
        {
            if (context is PooledContext pooled)
            {
                pooled.DisposeForGood();
            }
            else
            {
                context.Dispose();
            }
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var context in _pooled)
            {
                await context.DisposeForGoodAsync();
            }

            foreach (var context in _created)
            {
                await context.DisposeAsync();
            }

            foreach (var connection in _connections)
            {
                await connection.DisposeAsync();
            }

            if (_dataSource is not null)
            {
                await _dataSource.DisposeAsync();
            }
        }
    }

    /// <summary>破棄されると、破棄せずにファクトリの貸し出しの列へ戻る文脈（プールの観測できる振る舞い）</summary>
    private sealed class PooledContext(
        DbContextOptions<QuickErDbContext> options,
        Queue<PooledContext> returned
    ) : QuickErDbContext(options)
    {
        public override ValueTask DisposeAsync()
        {
            returned.Enqueue(this);
            return ValueTask.CompletedTask;
        }

        public override void Dispose() => returned.Enqueue(this);

        /// <summary>テストの終わりに本当に破棄する</summary>
        public ValueTask DisposeForGoodAsync() => base.DisposeAsync();

        /// <summary>本当に破棄する（同期）</summary>
        public void DisposeForGood() => base.Dispose();
    }
}
