using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Provider.SqlServer;
using QuickER.Tests.GeneratedSyncModelFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>端末の同期エンジンがつなぐ差分ソース 4 つ</summary>
internal interface ISyncModelSources
{
    ISyncServerSource<ModelFolderEntity, int> FolderSource { get; }

    ISyncServerSource<ModelLabelEntity, string> LabelSource { get; }

    ISyncServerSource<ModelItemEntity, int> ItemSource { get; }

    ISyncServerSource<ModelEventEntity, DateTime> EventSource { get; }
}

/// <summary>
/// サーバー役（差分ソースと、サーバーへ直接書く他者のリポジトリと、内容の読み出し）。SQLite の代役と実 SQL Server の 2 つ
/// </summary>
internal interface ISyncModelServerRole : ISyncModelSources, IAsyncDisposable
{
    IRepository<ModelFolderEntity, int> Folders { get; }

    IRepository<ModelLabelEntity, string> Labels { get; }

    IRepository<ModelItemEntity, int> Items { get; }

    IRepository<ModelEventEntity, DateTime> Events { get; }

    /// <summary>品目の除外列（サーバーの他者の blob の書き込みと、HTTP のバイナリのエンドポイントが使う）</summary>
    ISyncBinaryColumns<int> ItemBlobs { get; }

    /// <summary>
    /// 論理の制約の親の表 <c>model_logical_parents</c> の差分ソース（同期のモデルの端末のエンジンは使わない。HTTP のサーバーは
    /// 生成の同期のエンドポイントが図の全部の表の差分ソースを求めるので登録する。決まった形の行がエンジンに足す）
    /// </summary>
    ISyncServerSource<ModelLogicalParentEntity, int> LogicalParentSource { get; }

    /// <summary>論理の制約の子の表 <c>model_logical_children</c> の差分ソース（<see cref="LogicalParentSource"/> と同じ扱い）</summary>
    ISyncServerSource<ModelLogicalChildrenEntity, int> LogicalChildSource { get; }

    /// <summary>SQLite の代役なら接続文字列（外部キーの検査に使う）。実 SQL Server は null（外部キーは DB が強制する）</summary>
    string? SqliteConnectionString { get; }

    /// <summary>
    /// サーバーの一意制約が 2 つの値を同じとみなすか（一意な列の照合順序。SQLite の代役は序数、実 SQL Server は大文字小文字と
    /// 末尾の空白を区別しない）。モデルがサーバーの断りの根拠を探すときに使う
    /// </summary>
    IEqualityComparer<string> UniqueValues { get; }

    /// <summary>
    /// 取得の上限を実行（同期・洗い替え）の始めに固定するか（実 SQL Server は <c>MIN_ACTIVE_ROWVERSION()</c> を実行ごとに 1 回取る＝
    /// 実行の途中にサーバーへ書かれた行はその実行の取得に入らず、次の実行で降りる。SQLite の代役は上限を持たない）。期待の手
    /// <see cref="WhenServerFixesCeilingOp"/> がこれで枝を選ぶ
    /// </summary>
    bool FixesFetchCeilingAtRunStart { get; }

    /// <summary>内容を読む</summary>
    Task<ModelDbState> ReadStateAsync(CancellationToken ct);
}

/// <summary>モデルの世界の組み方（サーバー役・転送経路・端末の作り方）</summary>
internal sealed record SyncModelWorldOptions
{
    /// <summary>直結・SQLite のサーバー役（既定）</summary>
    public static SyncModelWorldOptions Direct { get; } = new();

    /// <summary>サーバー役を作る（既定は SQLite の代役）</summary>
    public Func<
        SyncModelFaults,
        CancellationToken,
        Task<ISyncModelServerRole>
    > CreateServer { get; init; } =
        async (faults, ct) => await SyncModelServer.CreateAsync(faults, ct);

    /// <summary>
    /// 端末の作り方（既定は新しいエンジンの端末＝<see cref="SyncModelEngineDevice.CreateAsync(SyncModelDeviceRequest, CancellationToken)"/>）。
    /// 作り方は <see cref="SyncModelDevice.OpenAsync"/> で殻を開き、<see cref="SyncModelDevice.Install"/> で部品を載せて返す
    /// </summary>
    public Func<
        SyncModelDeviceRequest,
        CancellationToken,
        Task<SyncModelDevice>
    > CreateDevice { get; init; } = SyncModelEngineDevice.CreateAsync;

    /// <summary>端末の差分ソースを HTTP 越し（in-process の Kestrel）にするか</summary>
    public bool Http { get; init; }

    /// <summary>世界の端末（既定は端末 1・2。広い世界の種は <see cref="SyncModelWorldShape.Devices"/>）</summary>
    public IReadOnlyList<ModelActor> Devices { get; init; } = SyncModelWorldShape.TwoDevices;

    /// <summary>この組み方の短い名前（出力用）</summary>
    public string Name { get; init; } = "direct";
}

/// <summary>サーバー役をリモートのエンドポイントの背後へ置くための、リモート面だけの薄いアダプタ</summary>
/// <typeparam name="TEntity">エンティティ型</typeparam>
/// <typeparam name="TKey">主キー型</typeparam>
internal abstract class SyncModelRemoteRepository<TEntity, TKey>(IRepository<TEntity, TKey> inner)
    : IRemoteRepository<TEntity, TKey>
    where TEntity : EntityBase, new()
{
    public Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default) =>
        inner.GetByIdAsync(id, cancellationToken);

    public Task<IReadOnlyList<TEntity>> GetAllAsync(
        CancellationToken cancellationToken = default
    ) => inner.GetAllAsync(cancellationToken);

    public Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
        TEntity entity,
        CancellationToken cancellationToken = default
    ) => inner.CheckUniquenessAsync(entity, cancellationToken);

    public Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
        TEntity entity,
        CancellationToken cancellationToken = default
    ) => inner.CheckReferencesAsync(entity, cancellationToken);

    public Task InsertAsync(TEntity entity, CancellationToken cancellationToken = default) =>
        inner.InsertAsync(entity, cancellationToken);

    public Task<bool> UpdateAsync(
        TEntity entity,
        ConcurrencyMode mode = ConcurrencyMode.Optimistic,
        CancellationToken cancellationToken = default
    ) => inner.UpdateAsync(entity, mode, cancellationToken);

    public Task<bool> DeleteAsync(TKey id, CancellationToken cancellationToken = default) =>
        inner.DeleteAsync(id, cancellationToken);

    public Task<SaveResult> SaveAsync(
        TEntity entity,
        SaveOptions? options = null,
        CancellationToken cancellationToken = default
    ) => inner.SaveAsync(entity, options, cancellationToken);

    public Task<SaveResult> SaveAsync(
        IEnumerable<TEntity> entities,
        SaveOptions? options = null,
        CancellationToken cancellationToken = default
    ) => inner.SaveAsync(entities, options, cancellationToken);
}

internal sealed class SyncModelFolderRemoteRepository(IRepository<ModelFolderEntity, int> inner)
    : SyncModelRemoteRepository<ModelFolderEntity, int>(inner),
        IModelFolderRemoteRepository { }

internal sealed class SyncModelLabelRemoteRepository(IRepository<ModelLabelEntity, string> inner)
    : SyncModelRemoteRepository<ModelLabelEntity, string>(inner),
        IModelLabelRemoteRepository { }

internal sealed class SyncModelEventRemoteRepository(IRepository<ModelEventEntity, DateTime> inner)
    : SyncModelRemoteRepository<ModelEventEntity, DateTime>(inner),
        IModelEventRemoteRepository { }

/// <summary>品目のリモート面アダプタ（blob の読み書きはサーバー役の除外列のアクセサへ通す＝版の採番と失敗の注入が効く）</summary>
internal sealed class SyncModelItemRemoteRepository(
    IRepository<ModelItemEntity, int> inner,
    ISyncBinaryColumns<int> blobs
) : SyncModelRemoteRepository<ModelItemEntity, int>(inner), IModelItemRemoteRepository
{
    public Task<bool> ReadPayloadAsync(
        int id,
        Stream destination,
        CancellationToken cancellationToken = default
    ) => blobs.ReadUnboundedBinaryAsync("Payload", id, destination, cancellationToken);

    public Task<bool> WritePayloadAsync(
        int id,
        Stream? source,
        long? length = null,
        CancellationToken cancellationToken = default
    ) => blobs.WriteUnboundedBinaryAsync("Payload", id, source, length, cancellationToken);
}

/// <summary>
/// 差分ソースを HTTP 越しにする（サーバー役の差分ソースとリポジトリを in-process の Kestrel の背後へ置き、端末は生成された
/// HTTP の差分ソースでつなぐ）
/// </summary>
/// <remarks>
/// サーバー側の失敗の注入は、Kestrel の中で例外になり、端末には 500 の <c>RemoteRepositoryException</c> として届く。
/// 注入した失敗かどうかは、実行の前後で失敗が起きた回数が変わったかで見分ける（<see cref="SyncModelRun"/>）。
/// エラーの詳細は公開する（<c>exposeErrorDetails</c>）＝サーバー側の例外の種類と文言が署名へ載る。
/// </remarks>
internal sealed class SyncModelHttpSources : ISyncModelSources, IAsyncDisposable
{
    private readonly InProcessRemoteServer _server;
    private readonly ServiceProvider _client;

    private SyncModelHttpSources(InProcessRemoteServer server, ServiceProvider client)
    {
        _server = server;
        _client = client;
    }

    public ISyncServerSource<ModelFolderEntity, int> FolderSource =>
        _client.GetRequiredService<ISyncServerSource<ModelFolderEntity, int>>();

    public ISyncServerSource<ModelLabelEntity, string> LabelSource =>
        _client.GetRequiredService<ISyncServerSource<ModelLabelEntity, string>>();

    public ISyncServerSource<ModelItemEntity, int> ItemSource =>
        _client.GetRequiredService<ISyncServerSource<ModelItemEntity, int>>();

    public ISyncServerSource<ModelEventEntity, DateTime> EventSource =>
        _client.GetRequiredService<ISyncServerSource<ModelEventEntity, DateTime>>();

    public static async Task<SyncModelHttpSources> StartAsync(
        ISyncModelServerRole role,
        CancellationToken ct
    )
    {
        var server = await InProcessRemoteServer.StartAsync(
            services =>
            {
                services.AddSingleton(role.FolderSource);
                services.AddSingleton(role.LabelSource);
                services.AddSingleton(role.ItemSource);
                services.AddSingleton(role.EventSource);
                services.AddSingleton(role.LogicalParentSource);
                services.AddSingleton(role.LogicalChildSource);
                services.AddScoped<IModelFolderRemoteRepository>(
                    _ => new SyncModelFolderRemoteRepository(role.Folders)
                );
                services.AddScoped<IModelLabelRemoteRepository>(
                    _ => new SyncModelLabelRemoteRepository(role.Labels)
                );
                services.AddScoped<IModelItemRemoteRepository>(
                    _ => new SyncModelItemRemoteRepository(role.Items, role.ItemBlobs)
                );
                services.AddScoped<IModelEventRemoteRepository>(
                    _ => new SyncModelEventRemoteRepository(role.Events)
                );
            },
            app =>
                app.MapGeneratedRemoteEndpoints(
                    RemoteAccess.AllowAnonymous,
                    exposeErrorDetails: true
                ),
            ct
        );

        var client = new ServiceCollection()
            .AddGeneratedHttpSyncSources(server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();

        return new SyncModelHttpSources(server, client);
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _server.DisposeAsync();
    }
}

/// <summary>
/// 実 SQL Server のサーバー役（生成された SQL Server 方言のリポジトリと直結の差分ソース・本物の rowversion と
/// <c>MIN_ACTIVE_ROWVERSION()</c>）。世界ごとにデータベースを 1 つ作り、破棄で消す
/// </summary>
/// <remarks>
/// サーバー側の失敗の注入と割り込みの点は、生成されたリポジトリ・差分ソース・blob のアクセサの外側の包み
/// （<see cref="SyncModelFaultingRepository{TEntity, TKey}"/>・<see cref="SyncModelFaultingSource{TEntity, TKey}"/>・
/// <see cref="SyncModelFaultingBinaryColumns"/>）が、SQLite の代役と同じ点で起こす。
/// </remarks>
internal sealed class SyncModelSqlServerServer : ISyncModelServerRole
{
    private readonly string _masterConnectionString;
    private readonly string _database;
    private readonly string _connectionString;
    private Func<string, CancellationToken, Task>? _beforeDrop;

    private SyncModelSqlServerServer(string masterConnectionString, string database)
    {
        _masterConnectionString = masterConnectionString;
        _database = database;
        _connectionString = new SqlConnectionStringBuilder(masterConnectionString)
        {
            InitialCatalog = database,
        }.ConnectionString;
    }

    public IRepository<ModelFolderEntity, int> Folders { get; private set; } = null!;

    public IRepository<ModelLabelEntity, string> Labels { get; private set; } = null!;

    public IRepository<ModelItemEntity, int> Items { get; private set; } = null!;

    public IRepository<ModelEventEntity, DateTime> Events { get; private set; } = null!;

    public ISyncBinaryColumns<int> ItemBlobs { get; private set; } = null!;

    public string? SqliteConnectionString => null;

    public IEqualityComparer<string> UniqueValues => SyncModelSqlServerUniqueValues.Instance;

    public bool FixesFetchCeilingAtRunStart => true;

    public ISyncServerSource<ModelFolderEntity, int> FolderSource { get; private set; } = null!;

    public ISyncServerSource<ModelLabelEntity, string> LabelSource { get; private set; } = null!;

    public ISyncServerSource<ModelItemEntity, int> ItemSource { get; private set; } = null!;

    public ISyncServerSource<ModelEventEntity, DateTime> EventSource { get; private set; } = null!;

    public ISyncServerSource<ModelLogicalParentEntity, int> LogicalParentSource
    {
        get;
        private set;
    } = null!;

    public ISyncServerSource<ModelLogicalChildrenEntity, int> LogicalChildSource
    {
        get;
        private set;
    } = null!;

    /// <summary>コンテナに新しいデータベースを作り、図の DDL を当てる</summary>
    /// <param name="masterConnectionString">コンテナの接続文字列</param>
    /// <param name="faults">失敗の口</param>
    /// <param name="ct">取り消し</param>
    /// <param name="afterSchema">図の DDL の後に 1 文ずつ流す文（利用者のトリガーなど。省くと何も流さない）</param>
    /// <param name="beforeDrop">データベースを消す前にその接続文字列で呼ぶ処理（省くと何もしない）</param>
    public static async Task<SyncModelSqlServerServer> CreateAsync(
        string masterConnectionString,
        SyncModelFaults faults,
        CancellationToken ct,
        IReadOnlyList<string>? afterSchema = null,
        Func<string, CancellationToken, Task>? beforeDrop = null
    )
    {
        var database = "model_" + Guid.NewGuid().ToString("N");
        var server = new SyncModelSqlServerServer(masterConnectionString, database)
        {
            _beforeDrop = beforeDrop,
        };

        await ExecuteAsync(masterConnectionString, $"CREATE DATABASE [{database}]", ct);
        await ExecuteAsync(
            server._connectionString,
            new SqlServerDdlGenerator().Build(SyncModelFixtureDefinition.Build()),
            ct
        );

        foreach (var statement in afterSchema ?? [])
        {
            await ExecuteAsync(server._connectionString, statement, ct);
        }

        await SyncModelSqlServerUniqueValues.VerifyAsync(server._connectionString, ct);

        var factory =
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.SqlConnectionFactory(
                server._connectionString
            );
        var sql = new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.SqlExecutor(
            factory
        );
        var folders =
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelFolderRepository(
                factory
            );
        var labels =
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelLabelRepository(
                factory
            );
        var items =
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelItemRepository(
                factory
            );
        var events =
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelEventRepository(
                factory
            );

        // 失敗の口（SQLite の代役と同じ点）。版なしの表の書き手は代役と同じく素のまま（ServerWrite を消費しない）
        var faultingFolders = new SyncModelFaultingRepository<ModelFolderEntity, int>(
            folders,
            e => e.FolderId,
            faults
        );
        var faultingItems = new SyncModelFaultingRepository<ModelItemEntity, int>(
            items,
            e => e.ItemId,
            faults
        );
        var faultingEvents = new SyncModelFaultingRepository<ModelEventEntity, DateTime>(
            events,
            e => e.EventAt,
            faults
        );
        var itemBlobs = new SyncModelFaultingBinaryColumns(
            new SyncRepositoryBinaryColumns<ModelItemEntity, int>(
                GeneratedSyncTables.ModelItem,
                items
            ),
            faults
        );

        server.Folders = faultingFolders;
        server.Labels = labels;
        server.Items = faultingItems;
        server.Events = faultingEvents;
        server.ItemBlobs = itemBlobs;
        server.FolderSource = new SyncModelFaultingSource<ModelFolderEntity, int>(
            new DirectSyncSource<ModelFolderEntity, int>(
                sql,
                folders,
                GeneratedSyncTables.ModelFolder
            ),
            faultingFolders,
            null,
            faults
        );
        server.LabelSource = new SyncModelFaultingSource<ModelLabelEntity, string>(
            new VersionlessDirectSyncSource<ModelLabelEntity, string>(
                sql,
                labels,
                GeneratedSyncTables.ModelLabel
            ),
            labels,
            null,
            faults
        );
        server.ItemSource = new SyncModelFaultingSource<ModelItemEntity, int>(
            new DirectSyncSource<ModelItemEntity, int>(sql, items, GeneratedSyncTables.ModelItem),
            faultingItems,
            itemBlobs,
            faults
        );
        server.EventSource = new SyncModelFaultingSource<ModelEventEntity, DateTime>(
            new DirectSyncSource<ModelEventEntity, DateTime>(
                sql,
                events,
                GeneratedSyncTables.ModelEvent
            ),
            faultingEvents,
            null,
            faults
        );

        // 論理の制約の 2 表は同期のモデルの端末が同期しない（HTTP のサーバーが登録するためだけの差分ソース。失敗の口は付けない）
        server.LogicalParentSource = new DirectSyncSource<ModelLogicalParentEntity, int>(
            sql,
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelLogicalParentRepository(
                factory
            ),
            GeneratedSyncTables.ModelLogicalParent
        );
        server.LogicalChildSource = new DirectSyncSource<ModelLogicalChildrenEntity, int>(
            sql,
            new QuickER.Tests.GeneratedSyncModelFixture.Repositories.SqlServer.ModelLogicalChildrenRepository(
                factory
            ),
            GeneratedSyncTables.ModelLogicalChildren
        );

        return server;
    }

    public Task<ModelDbState> ReadStateAsync(CancellationToken ct) =>
        SyncModelSqlServerState.ReadAsync(_connectionString, ct);

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_beforeDrop is { } beforeDrop)
            {
                await beforeDrop(_connectionString, CancellationToken.None);
            }
        }
        finally
        {
            using (var connection = new SqlConnection(_connectionString))
            {
                SqlConnection.ClearPool(connection);
            }

            await ExecuteAsync(
                _masterConnectionString,
                $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]",
                CancellationToken.None
            );
        }
    }

    private static async Task ExecuteAsync(
        string connectionString,
        string sql,
        CancellationToken ct
    )
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>実 SQL Server の内容の読み出し（SQLite と同じ正規の文字列へそろえる）</summary>
internal static class SyncModelSqlServerState
{
    public static async Task<ModelDbState> ReadAsync(string connectionString, CancellationToken ct)
    {
        var state = new ModelDbState();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using (
            var command = new SqlCommand(
                "SELECT folder_id, parent_id, name, pinned_item_id FROM model_folders",
                connection
            )
        )
        await using (var r = await command.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                state.Folders[r.GetInt32(0)] = (
                    r.IsDBNull(1) ? null : r.GetInt32(1),
                    r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetInt32(3)
                );
            }
        }

        await using (
            var command = new SqlCommand(
                "SELECT label_code, folder_id, caption FROM model_labels",
                connection
            )
        )
        await using (var r = await command.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                state.Labels[r.GetString(0)] = (r.GetInt32(1), r.GetString(2));
            }
        }

        await using (
            var command = new SqlCommand(
                "SELECT item_id, folder_id, label_code, code, title, payload FROM model_items",
                connection
            )
        )
        await using (var r = await command.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                state.Items[r.GetInt32(0)] = (
                    r.GetInt32(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.GetString(3),
                    r.GetString(4),
                    r.IsDBNull(5) ? "NULL" : Convert.ToHexString((byte[])r.GetValue(5))
                );
            }
        }

        await using (
            var command = new SqlCommand(
                "SELECT event_at, item_id, memo FROM model_events",
                connection
            )
        )
        await using (var r = await command.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var at = r.GetDateTime(0);
                state.Events[ModelTables.EventKeyText(at)] = (at, r.GetInt32(1), r.GetString(2));
            }
        }

        return state;
    }
}

/// <summary>
/// 実 SQL Server の一意な列の同じさ（末尾の空白を除き、大文字小文字を区別しない。アクセントは区別する）の写し。
/// 写しが実際の照合順序とずれないことは、世界を作るたびに <see cref="VerifyAsync"/> が実 DB の <c>=</c> と突き合わせる
/// </summary>
internal sealed class SyncModelSqlServerUniqueValues : IEqualityComparer<string>
{
    /// <summary>唯一のインスタンス</summary>
    public static SyncModelSqlServerUniqueValues Instance { get; } = new();

    private SyncModelSqlServerUniqueValues() { }

    public bool Equals(string? x, string? y) =>
        x is null || y is null
            ? x is null && y is null
            : string.Equals(x.TrimEnd(' '), y.TrimEnd(' '), StringComparison.OrdinalIgnoreCase);

    public int GetHashCode(string obj) =>
        StringComparer.OrdinalIgnoreCase.GetHashCode(obj.TrimEnd(' '));

    /// <summary>
    /// 突き合わせる値の組（生成器が作る別表記の形ごとに、同じになる組と、違うままの組）。値は生成器の別表記の関数から作る
    /// </summary>
    internal static IReadOnlyList<(string A, string B)> ProbePairs()
    {
        var bases = new List<string> { "f12", "c1-2005", "" };

        foreach (var prefix in SyncModelGenerator.NonAsciiPrefixes)
        {
            bases.Add(prefix + "f12");
        }

        var pairs = new List<(string A, string B)>();

        foreach (var value in bases)
        {
            if (SyncModelGenerator.FlipAsciiCase(value) is { } ascii)
            {
                pairs.Add((value, ascii));
            }

            if (SyncModelGenerator.FlipNonAsciiCase(value) is { } nonAscii)
            {
                pairs.Add((value, nonAscii));
            }

            pairs.Add((value, value + " "));
            pairs.Add((value, " " + value));
            pairs.Add((value, value + "x"));
        }

        // アクセントの有無は別の値（照合順序がアクセントを区別すること）
        pairs.Add(("ef12", "éf12"));

        return pairs;
    }

    /// <summary>
    /// 一意な列（フォルダーの name・品目の code）の照合順序で、<see cref="ProbePairs"/> の各組を実 DB の <c>=</c> で比べ、
    /// この写しの答えと食い違えば例外にする（世界を作れない＝そのテストが赤になる）
    /// </summary>
    public static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var problems = new List<string>();

        foreach (
            var (table, column) in new[] { ("model_folders", "name"), ("model_items", "code") }
        )
        {
            string collation;

            await using (
                var read = new SqlCommand(
                    "SELECT collation_name FROM sys.columns WHERE object_id = OBJECT_ID(@table) AND name = @column",
                    connection
                )
            )
            {
                read.Parameters.AddWithValue("@table", table);
                read.Parameters.AddWithValue("@column", column);
                collation =
                    await read.ExecuteScalarAsync(ct) as string
                    ?? throw new InvalidOperationException($"{table}.{column} has no collation");
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(collation, "^[A-Za-z0-9_]+$"))
            {
                throw new InvalidOperationException($"unexpected collation name {collation}");
            }

            foreach (var (a, b) in ProbePairs())
            {
                await using var compare = new SqlCommand(
                    $"SELECT CASE WHEN @a COLLATE {collation} = @b COLLATE {collation} THEN 1 ELSE 0 END",
                    connection
                );
                compare.Parameters.Add("@a", System.Data.SqlDbType.NVarChar, 40).Value = a;
                compare.Parameters.Add("@b", System.Data.SqlDbType.NVarChar, 40).Value = b;
                var database = (int)(await compare.ExecuteScalarAsync(ct) ?? 0) == 1;

                if (database != Instance.Equals(a, b))
                {
                    problems.Add(
                        $"{table}.{column} ({collation}): '{a}' = '{b}' is {database} on the server, {!database} in the copy"
                    );
                }
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "the copy of the server's unique-value comparison disagrees with SQL Server:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, problems)
            );
        }
    }
}
