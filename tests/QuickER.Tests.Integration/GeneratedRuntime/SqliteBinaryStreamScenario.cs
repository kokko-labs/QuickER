using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using QuickER.Runtime;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>無制限バイナリ列を持つ行の、表の形に依らない面</summary>
internal interface ISqliteBinaryStreamRow
{
    /// <summary>主キー</summary>
    string Id { get; }

    /// <summary>グラフ保存が書く列</summary>
    string Title { get; set; }
}

/// <summary>主キーの列の名前が <c>id</c> の行</summary>
[Table("docs")]
internal sealed class SqliteBinaryStreamEntity : EntityBaseCore, ISqliteBinaryStreamRow
{
    [Key]
    [Column("id")]
    public string Id { get; set; } = "";

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("payload")]
    [UnboundedBinaryColumn]
    public byte[]? Payload { get; set; }
}

/// <summary>主キーの列の名前が <c>rowid</c> の行</summary>
[Table("docs")]
internal sealed class SqliteBinaryStreamRowidKeyEntity : EntityBaseCore, ISqliteBinaryStreamRow
{
    [Key]
    [Column("rowid")]
    public string Id { get; set; } = "";

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("payload")]
    [UnboundedBinaryColumn]
    public byte[]? Payload { get; set; }
}

/// <summary>接続に付けた別の DB にある表の行</summary>
[Table(SqliteBinaryStreamScenario.AttachedName + ".docs")]
internal sealed class SqliteBinaryStreamAttachedEntity : EntityBaseCore, ISqliteBinaryStreamRow
{
    [Key]
    [Column("id")]
    public string Id { get; set; } = "";

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("payload")]
    [UnboundedBinaryColumn]
    public byte[]? Payload { get; set; }
}

/// <summary>
/// 表 <see cref="SqliteBinaryStreamRows"/> の 1 行へ流す手順：手順ごとに表を作り直し、答え（読んだ値・真偽・SQLite の拡張コード）と、
/// 手順の後の全部の行・列を書き換えた回数・DB の整合を、期待と比べる
/// </summary>
/// <remarks>
/// 期待は表の形だけから決める。断られるのが正しい書き込みは、値そのものを DB の制約が断る形（一意の重複・参照されている値）と、
/// 途中の 0 だけの値で DB が取引ごと戻す形（戻された取引の続きは書けない）だけにする。
/// </remarks>
internal static class SqliteBinaryStreamScenario
{
    /// <summary>接続に付けた別の DB の名前</summary>
    public const string AttachedName = "branch";

    /// <summary>リポジトリの読み</summary>
    public const string Read = "read";

    /// <summary>リポジトリの、NULL の列の読み</summary>
    public const string ReadNull = "read-null";

    /// <summary>リポジトリの、無い行の読み</summary>
    public const string ReadMissing = "read-missing";

    /// <summary>行の口の読み</summary>
    public const string StoreRead = "store-read";

    /// <summary>行の口の、NULL の列の読み</summary>
    public const string StoreReadNull = "store-read-null";

    /// <summary>行の口の長さ</summary>
    public const string StoreLength = "store-length";

    /// <summary>行の口の、NULL の列の長さ</summary>
    public const string StoreLengthNull = "store-length-null";

    /// <summary>リポジトリの書き込み</summary>
    public const string Write = "write";

    /// <summary>Save フックの書き込み</summary>
    public const string HookWrite = "hook-write";

    /// <summary>行の口の書き込み</summary>
    public const string StoreWrite = "store-write";

    /// <summary>リポジトリの、NULL の列への書き込み</summary>
    public const string WriteOverNull = "write-over-null";

    /// <summary>リポジトリの、空の値の書き込み</summary>
    public const string WriteEmpty = "write-empty";

    /// <summary>リポジトリの、列を NULL にする書き込み</summary>
    public const string WriteNull = "write-null";

    /// <summary>行の口の、列を NULL にする書き込み</summary>
    public const string StoreWriteNull = "store-write-null";

    /// <summary>リポジトリの、無い行への書き込み</summary>
    public const string WriteMissing = "write-missing";

    /// <summary>行の口の、無い行への書き込み</summary>
    public const string StoreWriteMissing = "store-write-missing";

    /// <summary>同じ長さの 0 だけの値を別の行が持つときの書き込み</summary>
    public const string WriteBesideZeros = "write-beside-zeros";

    /// <summary>行の口の、同じ長さの 0 だけの値を別の行が持つときの書き込み</summary>
    public const string StoreWriteBesideZeros = "store-write-beside-zeros";

    /// <summary>別の行と同じ値の書き込み</summary>
    public const string WriteDuplicate = "write-duplicate";

    /// <summary>Save フックの、別の行と同じ値の書き込み</summary>
    public const string HookWriteDuplicate = "hook-write-duplicate";

    /// <summary>行の口の、別の行と同じ値の書き込み</summary>
    public const string StoreWriteDuplicate = "store-write-duplicate";

    /// <summary>外部キーに参照されている行への書き込み</summary>
    public const string WriteReferenced = "write-referenced";

    /// <summary>長さより短い Stream の書き込み</summary>
    public const string WriteShort = "write-short";

    /// <summary>行の口の、長さより短い Stream の書き込み</summary>
    public const string StoreWriteShort = "store-write-short";

    /// <summary>SQLite の拡張コード：一意制約</summary>
    private const int UniqueCode = 2067;

    /// <summary>SQLite の拡張コード：外部キー</summary>
    private const int ForeignKeyCode = 787;

    /// <summary>SQLite の拡張コード：トリガーの <c>RAISE</c></summary>
    private const int TriggerCode = 1811;

    /// <summary>SQLite の拡張コード：数の値は blob の口で開けない</summary>
    private const int CannotOpenCode = 1;

    /// <summary>全部の手順（名前・どの口か・何を書くか）</summary>
    private static readonly IReadOnlyList<Step> Steps =
    [
        new(Read, Door.Repository, "b", IsRead: true),
        new(ReadNull, Door.Repository, "c", IsRead: true),
        new(ReadMissing, Door.Repository, "z", IsRead: true),
        new(StoreRead, Door.Store, "b", IsRead: true),
        new(StoreReadNull, Door.Store, "c", IsRead: true),
        new(StoreLength, Door.StoreLength, "b", IsRead: true),
        new(StoreLengthNull, Door.StoreLength, "c", IsRead: true),
        new(Write, Door.Repository, "b", SqliteBinaryStreamRows.NewHex),
        new(HookWrite, Door.Hook, "b", SqliteBinaryStreamRows.NewHex),
        new(StoreWrite, Door.Store, "b", SqliteBinaryStreamRows.NewHex),
        new(WriteOverNull, Door.Repository, "c", SqliteBinaryStreamRows.NewHex),
        new(WriteEmpty, Door.Repository, "b", ""),
        new(WriteNull, Door.Repository, "b", null),
        new(StoreWriteNull, Door.Store, "b", null),
        new(WriteMissing, Door.Repository, "z", SqliteBinaryStreamRows.NewHex),
        new(StoreWriteMissing, Door.Store, "z", SqliteBinaryStreamRows.NewHex),
        new(WriteBesideZeros, Door.Repository, "b", SqliteBinaryStreamRows.NewHex)
        {
            BesideZeros = true,
        },
        new(StoreWriteBesideZeros, Door.Store, "b", SqliteBinaryStreamRows.NewHex)
        {
            BesideZeros = true,
        },
        new(WriteDuplicate, Door.Repository, "b", SqliteBinaryStreamRows.OtherHex),
        new(HookWriteDuplicate, Door.Hook, "b", SqliteBinaryStreamRows.OtherHex),
        new(StoreWriteDuplicate, Door.Store, "b", SqliteBinaryStreamRows.OtherHex),
        new(WriteReferenced, Door.Repository, "a", SqliteBinaryStreamRows.NewHex),
        new(WriteShort, Door.Repository, "b", SqliteBinaryStreamRows.NewHex) { IsShort = true },
        new(StoreWriteShort, Door.Store, "b", SqliteBinaryStreamRows.NewHex) { IsShort = true },
    ];

    /// <summary>手順の名前の全部</summary>
    public static IReadOnlyList<string> StepNames { get; } = [.. Steps.Select(step => step.Name)];

    /// <summary>全部の手順を流し、期待と違った手順を返す</summary>
    /// <param name="input">表の形</param>
    /// <param name="ct">取り消し</param>
    public static Task<IReadOnlyList<EngineFailure>> RunAsync(
        SqliteBinaryStreamCase input,
        CancellationToken ct
    ) =>
        input switch
        {
            { Form: BinaryTableForm.Attached } => RunAsync<SqliteBinaryStreamAttachedEntity>(
                input,
                ct
            ),
            { Columns: RowNumberColumns.Key } => RunAsync<SqliteBinaryStreamRowidKeyEntity>(
                input,
                ct
            ),
            _ => RunAsync<SqliteBinaryStreamEntity>(input, ct),
        };

    private static async Task<IReadOnlyList<EngineFailure>> RunAsync<TEntity>(
        SqliteBinaryStreamCase input,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, ISqliteBinaryStreamRow, new()
    {
        var failures = new List<EngineFailure>();

        foreach (var step in Steps)
        {
            // 0 だけの値を CHECK が断る表には、0 だけの値を持つ行が無い
            if (step.BesideZeros && input.Form == BinaryTableForm.CheckRefusesZeros)
            {
                continue;
            }

            using var main = SqliteTempDatabase.Create(lightJournal: true);
            using var attached = SqliteTempDatabase.Create(lightJournal: true);
            var isAttached = input.Form == BinaryTableForm.Attached;
            var holder = isAttached ? attached : main;
            await holder.ApplyDdlAsync(input.Ddl(), ct);

            if (isAttached)
            {
                await main.ApplyDdlAsync(
                    new SqliteBinaryStreamCase(
                        RowNumberColumns.None,
                        BinaryTableForm.Plain,
                        StoredValueKind.Blob
                    ).Ddl(),
                    ct
                );
            }

            if (step.BesideZeros)
            {
                // 隣の行の値を 0 だけにする（書き込みのトリガーが動かないよう、外してから書く）
                await holder.ApplyDdlAsync(
                    $"PRAGMA foreign_keys = OFF; DROP TRIGGER docs_payload_updated; DROP TRIGGER IF EXISTS docs_zeros; UPDATE docs SET payload = x'{SqliteBinaryStreamRows.ZerosHex}' WHERE title = 'C';",
                    ct
                );
                await RestoreTriggersAsync(holder, input, ct);
            }

            var connections = new Factory(
                main.ReadWriteCreateConnectionString,
                isAttached ? attached.FilePath : null
            );
            var (answer, message) = await PerformAsync<TEntity>(step, connections, ct);
            var actual = answer + "\n" + await SnapshotAsync(holder, input, ct);
            var expected = Expect(input, step);

            if (actual != expected)
            {
                failures.Add(
                    new EngineFailure(
                        input.Id,
                        step.Name,
                        $"期待:\n{expected}\n実際:\n{actual}\n例外: {message}"
                    )
                );
            }

            if (isAttached && await DecoyAsync(main, ct) is { } touched)
            {
                failures.Add(
                    new EngineFailure(
                        input.Id,
                        step.Name,
                        $"main の同じ名前の表を書いた: {touched}"
                    )
                );
            }
        }

        return failures;
    }

    /// <summary>手順を流し、答えを文字列にする</summary>
    private static async Task<(string Answer, string? Message)> PerformAsync<TEntity>(
        Step step,
        Factory connections,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, ISqliteBinaryStreamRow, new()
    {
        try
        {
            return (await AnswerAsync<TEntity>(step, connections, ct), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            for (var cause = exception; cause is not null; cause = cause.InnerException)
            {
                if (cause is SqliteException sqlite)
                {
                    return (Refused(sqlite.SqliteExtendedErrorCode), sqlite.Message);
                }
            }

            return (exception.GetType().Name, exception.Message);
        }
    }

    /// <summary>手順を流した答え</summary>
    private static async Task<string> AnswerAsync<TEntity>(
        Step step,
        Factory connections,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, ISqliteBinaryStreamRow, new()
    {
        switch (step.Door)
        {
            case Door.Repository when step.IsRead:
            {
                var destination = new MemoryStream();
                var found = await new Repository<TEntity>(connections).ReadAsync(
                    step.Key,
                    destination,
                    ct
                );

                return Describe(found, destination);
            }
            case Door.Repository:
                return Describe(
                    await new Repository<TEntity>(connections).WriteAsync(
                        step.Key,
                        step.Source(),
                        step.Length,
                        ct
                    )
                );
            case Door.Hook:
            {
                var hook = new WritingHook<TEntity>(step);
                var repository = new Repository<TEntity>(
                    connections,
                    new SaveHookRegistry().Add(hook)
                );
                var row = (await repository.GetByIdAsync(step.Key, ct))!;
                row.Title = "B2";
                row.MarkUpdated();
                await repository.SaveAsync(row, cancellationToken: ct);

                return Describe(hook.Answer!.Value);
            }
            default:
            {
                var store = new SqliteLocalRowStore(connections);
                await using var connection = store.CreateDedicatedConnection();
                await connection.OpenAsync(ct);

                if (step.Door == Door.StoreLength)
                {
                    var length = await store.ReadBinaryLengthAsync<TEntity>(
                        connection,
                        step.Key,
                        PayloadName,
                        ct
                    );

                    return length?.ToString(CultureInfo.InvariantCulture) ?? "null";
                }

                if (step.IsRead)
                {
                    var destination = new MemoryStream();
                    var found = await store.ReadBinaryAsync<TEntity>(
                        connection,
                        step.Key,
                        PayloadName,
                        destination,
                        ct
                    );

                    return Describe(found, destination);
                }

                return Describe(
                    await store.WriteBinaryAsync<TEntity>(
                        connection,
                        step.Key,
                        PayloadName,
                        step.Source(),
                        step.Length,
                        ct
                    )
                );
            }
        }
    }

    /// <summary>期待する答えと、手順の後の表</summary>
    private static string Expect(SqliteBinaryStreamCase input, Step step)
    {
        var rows = new SortedDictionary<string, (string Title, string? Payload)>(
            StringComparer.Ordinal
        )
        {
            ["a"] = ("A", SqliteBinaryStreamRows.OtherHex),
            ["b"] = ("B", input.StoredInTable),
            ["c"] = ("C", step.BesideZeros ? SqliteBinaryStreamRows.ZerosHex : null),
        };

        if (step.IsRead)
        {
            var value = step.Key switch
            {
                "b" => input.ReadableHex,
                _ => null,
            };
            var answer = step switch
            {
                { Key: "b" } when value is null => Refused(CannotOpenCode),
                { Door: Door.StoreLength } => value is null
                    ? "null"
                    : (value.Length / 2).ToString(CultureInfo.InvariantCulture),
                _ => value is null ? "false" : $"true:{value}",
            };

            return Render(answer, rows, []);
        }

        if (!rows.TryGetValue(step.Key, out var target))
        {
            return Render("false", rows, []);
        }

        if (RefusalOf(input, step) is { } refusal)
        {
            return Render(refusal, rows, []);
        }

        var duplicate =
            step.Hex is { } hex && input.IsUnique
                ? rows.FirstOrDefault(row => row.Key != step.Key && row.Value.Payload == hex).Key
                : null;

        // 重複を無視する表は、行を 1 つも変えずに成功する。フックの後の保存はほかの列を書く
        var written = duplicate is null || input.Form == BinaryTableForm.UniqueReplace;

        if (written && duplicate is not null)
        {
            rows.Remove(duplicate);
        }

        rows[step.Key] = (
            step.Door == Door.Hook ? "B2" : target.Title,
            written ? step.Hex : target.Payload
        );

        return Render(written ? "true" : "false", rows, written ? [step.Key] : []);
    }

    /// <summary>断られるのが正しい書き込みの答え（書けるなら null）</summary>
    private static string? RefusalOf(SqliteBinaryStreamCase input, Step step)
    {
        var writesContent = !string.IsNullOrEmpty(step.Hex);

        // 途中の 0 だけの値で DB が取引ごと戻すと、書き直す取引が残らない
        if (writesContent && input.Form == BinaryTableForm.TriggerRollsBackZeros)
        {
            return Refused(TriggerCode);
        }

        if (step.BesideZeros && input.Form == BinaryTableForm.UniqueRollback)
        {
            return Refused(UniqueCode);
        }

        if (step.IsShort)
        {
            return nameof(ArgumentException);
        }

        if (step.Key == "a" && input.Form == BinaryTableForm.ForeignKeyParent)
        {
            return Refused(ForeignKeyCode);
        }

        return
            step.Hex == SqliteBinaryStreamRows.OtherHex
            && input.IsUnique
            && input.Form is not (BinaryTableForm.UniqueIgnore or BinaryTableForm.UniqueReplace)
            ? Refused(UniqueCode)
            : null;
    }

    private static string Render(
        string answer,
        IReadOnlyDictionary<string, (string Title, string? Payload)> rows,
        IReadOnlyList<string> updates
    ) =>
        $"{answer}\n{string.Join(" ", rows.OrderBy(row => row.Key, StringComparer.Ordinal).Select(row => $"{row.Key}={row.Value.Title}/{row.Value.Payload ?? "null"}"))}\nupdates={string.Join(",", updates)}\nintegrity=ok";

    /// <summary>手順の後の全部の行・列を書き換えた行・DB の整合</summary>
    private static async Task<string> SnapshotAsync(
        SqliteTempDatabase database,
        SqliteBinaryStreamCase input,
        CancellationToken ct
    )
    {
        await using var connection = new SqliteConnection(database.ReadWriteConnectionString);
        await connection.OpenAsync(ct);
        var rows = await ScalarAsync(
            connection,
            $"SELECT group_concat(line, ' ') FROM (SELECT \"{input.KeyColumn}\" || '=' || title || '/' || coalesce(CASE typeof(payload) WHEN 'blob' THEN hex(payload) ELSE typeof(payload) || ':' || payload END, 'null') AS line FROM docs ORDER BY \"{input.KeyColumn}\")",
            ct
        );
        var updates = await ScalarAsync(
            connection,
            "SELECT coalesce(group_concat(row_key, ','), '') FROM payload_updates",
            ct
        );
        var integrity = await ScalarAsync(connection, "PRAGMA integrity_check", ct);

        return $"{rows}\nupdates={updates}\nintegrity={integrity}";
    }

    /// <summary><c>main</c> の同じ名前の表が変わっていれば、その行（変わっていなければ null）</summary>
    private static async Task<string?> DecoyAsync(SqliteTempDatabase main, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(main.ReadWriteConnectionString);
        await connection.OpenAsync(ct);
        var rows = await ScalarAsync(
            connection,
            "SELECT group_concat(id || '=' || coalesce(hex(payload), 'null'), ' ') FROM docs",
            ct
        );
        var expected =
            $"a={SqliteBinaryStreamRows.OtherHex} b={SqliteBinaryStreamRows.StoredHex} c=";

        return rows == expected ? null : rows;
    }

    /// <summary>0 だけの値を置く間だけ外したトリガーを、表の文から戻す</summary>
    private static Task RestoreTriggersAsync(
        SqliteTempDatabase database,
        SqliteBinaryStreamCase input,
        CancellationToken ct
    ) =>
        database.ApplyDdlAsync(
            string.Join(
                "\n",
                input
                    .Ddl()
                    .Split('\n')
                    .Where(line =>
                        line.TrimStart().StartsWith("CREATE TRIGGER", StringComparison.Ordinal)
                    )
            ),
            ct
        );

    private static async Task<string> ScalarAsync(
        SqliteConnection connection,
        string sql,
        CancellationToken ct
    )
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return Convert.ToString(await command.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture)
            ?? "";
    }

    private static string Describe(bool written) => written ? "true" : "false";

    private static string Describe(bool found, MemoryStream content) =>
        found ? $"true:{Convert.ToHexString(content.ToArray())}"
        : content.Length == 0 ? "false"
        : $"false:{Convert.ToHexString(content.ToArray())}";

    private static string Refused(int code) =>
        string.Create(CultureInfo.InvariantCulture, $"sqlite:{code}");

    private const string PayloadName = nameof(SqliteBinaryStreamEntity.Payload);

    /// <summary>Stream の口</summary>
    private enum Door
    {
        /// <summary>リポジトリの単独の口</summary>
        Repository,

        /// <summary>グラフ保存の After フックの口</summary>
        Hook,

        /// <summary>同期が使うローカルの行の口</summary>
        Store,

        /// <summary>ローカルの行の口の長さ</summary>
        StoreLength,
    }

    /// <summary>手順 1 つ</summary>
    /// <param name="Name">名前（失敗の署名）</param>
    /// <param name="Door">口</param>
    /// <param name="Key">名指す行</param>
    /// <param name="Hex">書く値（null は列を NULL にする。読みでは使わない）</param>
    /// <param name="IsRead">読みか</param>
    private sealed record Step(
        string Name,
        Door Door,
        string Key,
        string? Hex = null,
        bool IsRead = false
    )
    {
        /// <summary>書く値と同じ長さの 0 だけの値を、先に c の行へ置くか</summary>
        public bool BesideZeros { get; init; }

        /// <summary>Stream が長さより短いか</summary>
        public bool IsShort { get; init; }

        /// <summary>渡す長さ</summary>
        public long? Length => Hex?.Length / 2;

        /// <summary>渡す Stream（読み直せない Stream にし、2 度読む作りを見逃さない）</summary>
        public Stream? Source() =>
            Hex is null
                ? null
                : new FailingBlobStream(
                    Convert.FromHexString(IsShort ? Hex[..^4] : Hex),
                    throwAtEnd: false
                );
    }

    private sealed class Repository<TEntity>(
        ISqlConnectionFactory connections,
        ISaveHookRegistry? hooks = null
    ) : SqliteRepositoryCore<TEntity, string>(connections, hooks)
        where TEntity : EntityBaseCore, new()
    {
        public Task<bool> ReadAsync(string id, Stream destination, CancellationToken ct) =>
            ReadUnboundedBinaryColumnAsync(PayloadName, id, destination, ct);

        public Task<bool> WriteAsync(
            string id,
            Stream? source,
            long? length,
            CancellationToken ct
        ) => WriteUnboundedBinaryColumnAsync(PayloadName, id, source, length, ct);
    }

    private sealed class WritingHook<TEntity>(Step step) : ISaveHook<TEntity>
        where TEntity : EntityBaseCore, ISqliteBinaryStreamRow, new()
    {
        public bool? Answer { get; private set; }

        public async Task AfterSaveAsync(
            TEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) =>
            Answer = await context.WriteBinaryColumnAsync(
                PayloadName,
                entity.Id,
                step.Source(),
                step.Length,
                cancellationToken
            );
    }

    /// <summary>開くたびに別の DB を付ける接続ファクトリ（付けるファイルが無ければ、製品のファクトリのまま）</summary>
    private sealed class Factory(string connectionString, string? attachedFile)
        : ISqlConnectionFactory
    {
        private readonly SqlConnectionFactory _inner = new(connectionString);

        public SqliteConnection CreateConnection()
        {
            var connection = SqliteLightJournal.Apply(_inner.CreateConnection());

            if (attachedFile is not null)
            {
                connection.StateChange += Attach;
            }

            return connection;
        }

        private void Attach(object sender, StateChangeEventArgs e)
        {
            if (e.CurrentState != ConnectionState.Open || e.OriginalState == ConnectionState.Open)
            {
                return;
            }

            var connection = (SqliteConnection)sender;
            using var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT count(*) FROM pragma_database_list WHERE name = '{AttachedName}'";

            // プールから戻った接続には、前に付けた DB が残っている
            if ((long)command.ExecuteScalar()! != 0)
            {
                return;
            }

            command.CommandText = $"ATTACH DATABASE @file AS {AttachedName}";
            command.Parameters.AddWithValue("@file", attachedFile);
            command.ExecuteNonQuery();
        }
    }
}
