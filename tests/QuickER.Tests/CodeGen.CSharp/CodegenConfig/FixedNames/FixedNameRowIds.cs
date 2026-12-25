using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.IO;
using System.Reflection;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Runtime.Sqlite;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>SQLite の rowid の別名と同じ名前の列を持つ表 1 つ</summary>
/// <param name="Table">表の名前</param>
/// <param name="Names">別名と同じ名前の列</param>
/// <param name="IsKey">その列が主キーか（偽なら、主キーは文字列の別の列）</param>
internal sealed record FixedNameRowIdCase(string Table, IReadOnlyList<string> Names, bool IsKey)
{
    /// <summary>組の Id（既知の失敗の範囲の名前）</summary>
    public string Id => $"RowId/{string.Join('+', Names)}{(IsKey ? "/key" : "")}";

    /// <summary>主キーの列</summary>
    public string KeyColumn => IsKey ? Names[0] : FixedNameRowIds.TextKeyColumn;
}

/// <summary>rowid の別名の名前の列を持つ表で、無制限バイナリの読み書きが、キーの指す行にだけ当たるかを照らす</summary>
/// <remarks>
/// <para>
/// SQLite の blob の口は行を rowid で指す。表に別名と同じ名前の列があると、その名前は列の値を読む。値の列の組では、2 行の列の値を
/// 互いの rowid に入れ替えて置くので、隠れた名前で rowid を引く口は必ず別の行に当たる。
/// </para>
/// <para>
/// 主キーの組は、整数の主キーが rowid の別名そのものになるので、名前で引いても同じ行に当たる（対照）。
/// </para>
/// </remarks>
internal static class FixedNameRowIds
{
    /// <summary>手順：Repository の Stream の書き込み</summary>
    public const string StreamWrite = "stream-write";

    /// <summary>手順：Repository の Stream の読み取り</summary>
    public const string StreamRead = "stream-read";

    /// <summary>手順：同期のローカルの口の書き込み</summary>
    public const string StoreWrite = "store-write";

    /// <summary>手順：同期のローカルの口の読み取り</summary>
    public const string StoreRead = "store-read";

    /// <summary>手順：同期のローカルの口の長さの読み取り</summary>
    public const string StoreLength = "store-length";

    /// <summary>別名の列が主キーでない表の、主キーの列</summary>
    public const string TextKeyColumn = "zid";

    private const string PayloadColumn = "zpayload";

    private const string PayloadProperty = "Zpayload";

    /// <summary>別名と、大文字小文字だけが違う綴り（SQLite は識別子の大文字小文字を区別しない）</summary>
    private static readonly string[] Aliases = ["rowid", "RowId", "oid", "_rowid_"];

    public static IReadOnlyList<string> Steps { get; } =
    [StreamWrite, StreamRead, StoreWrite, StoreRead, StoreLength];

    private static readonly byte[] FirstContent = [1, 2, 3];

    private static readonly byte[] SecondContent = [4, 5, 6, 7];

    /// <summary>書き込む内容（隣の行の内容と同じ長さなら、長さの違いで断られずに別の行を書き換える）</summary>
    private static readonly byte[] Written = [9, 8, 7];

    /// <summary>組の全部（別名 1 つずつの値の列と主キー・別名 2 つずつの値の列）</summary>
    /// <remarks>
    /// <c>rowid</c> と <c>_rowid_</c> はプロパティの名前が同じになり、生成が断る。別名の 3 つともを隠す表は作れない。
    /// </remarks>
    public static IReadOnlyList<FixedNameRowIdCase> Cases { get; } =
    [
        .. Aliases.Select(
            (name, index) => new FixedNameRowIdCase($"zvalue{index}x", [name], false)
        ),
        .. Aliases.Select((name, index) => new FixedNameRowIdCase($"zkey{index}x", [name], true)),
        new("zpairone", ["rowid", "oid"], false),
        new("zpairtwo", ["oid", "_rowid_"], false),
    ];

    /// <summary>全部の組を流し、失敗を既知の失敗と照合する</summary>
    public static void Run()
    {
        var diagram = Diagram();
        var result = CodegenRunner.Generate(
            diagram,
            DialectNames.Sqlite,
            new CodeGenerationOptions
            {
                RootNamespace = CodegenRunner.RootNamespace,
                GenerateRepositories = true,
                RepositoryDialects = [DialectNames.Sqlite],
                UseRuntimePackages = true,
                ExcludeUnboundedBinaryColumns = true,
                GenerateValueObjects = false,
            }
        );
        result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity == GenerationDiagnosticSeverity.Error
            )
            .Select(diagnostic => diagnostic.Message)
            .Should()
            .BeEmpty("rowid の別名の名前の列を、今の生成は断らない");
        var assembly = GeneratedCodeCompiler.CompileAndLoad(result, "FixedNameRowIds");
        var failures = new List<EngineFailure>();

        ProbeKit.WithSqlite(
            assembly,
            diagram,
            async (services, connectionString) =>
            {
                foreach (var entry in Cases)
                {
                    foreach (var step in Steps)
                    {
                        if (
                            await FindProblemAsync(
                                entry,
                                step,
                                assembly,
                                services,
                                connectionString
                            ) is
                            { } problem
                        )
                        {
                            failures.Add(new EngineFailure(entry.Id, step, problem));
                        }
                    }
                }

                return [];
            }
        );

        var scopes = Cases.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        FixedNameKnownFailures
            .Set.Classify(failures, scopes.Contains)
            .AssertClean("rowid の別名の名前の列と、無制限バイナリの読み書き");
    }

    private static ErDiagram Diagram()
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.Sqlite };

        foreach (var entry in Cases)
        {
            var table = new Entity { TableName = entry.Table };

            if (!entry.IsKey)
            {
                FixedNameContext.AddColumn(table, TextKeyColumn, "TEXT", isKey: true);
            }

            foreach (var name in entry.Names)
            {
                FixedNameContext.AddColumn(table, name, "INTEGER", isKey: entry.IsKey);
            }

            FixedNameContext.AddColumn(table, PayloadColumn, "BLOB", isNullable: true);
            diagram.Entities.Add(table);
        }

        return diagram;
    }

    /// <summary>2 行を入れ直して手順を流し、期待と違えばその説明を返す（合っていれば null）</summary>
    private static async Task<string?> FindProblemAsync(
        FixedNameRowIdCase entry,
        string step,
        Assembly assembly,
        IServiceProvider services,
        string connectionString
    )
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await SeedAsync(connection, entry);

        var entityType = assembly
            .GetTypes()
            .Single(type => type.GetCustomAttribute<TableAttribute>()?.Name == entry.Table);
        var repository = services.GetService(
            ProbeKit.Type(
                assembly,
                $"I{entityType.Name.Replace("Entity", "Repository", StringComparison.Ordinal)}"
            )
        )!;
        var store = new SqliteLocalRowStore(new SqlConnectionFactory(connectionString));
        var key = entry.IsKey
            ? Convert.ChangeType(
                2,
                entityType
                    .GetProperties()
                    .Single(property => property.IsDefined(typeof(KeyAttribute)))
                    .PropertyType,
                CultureInfo.InvariantCulture
            )
            : "b";
        using var source = new MemoryStream(Written);
        using var destination = new MemoryStream();

        try
        {
            object? answer = step switch
            {
                StreamWrite => ProbeKit.Await(
                    ProbeKit.Call(
                        repository,
                        $"Write{PayloadProperty}Async",
                        key,
                        source,
                        null,
                        default(CancellationToken)
                    )
                ),
                StreamRead => ProbeKit.Await(
                    ProbeKit.Call(
                        repository,
                        $"Read{PayloadProperty}Async",
                        key,
                        destination,
                        default(CancellationToken)
                    )
                ),
                StoreWrite => CallStore("WriteBinaryAsync", source, null),
                StoreRead => CallStore("ReadBinaryAsync", destination),
                _ => CallStore("ReadBinaryLengthAsync"),
            };
            var isWrite = step is StreamWrite or StoreWrite;
            var expected = Describe(
                step == StoreLength ? (long)SecondContent.Length : true,
                step is StreamRead or StoreRead ? SecondContent : [],
                FirstContent,
                isWrite ? Written : SecondContent
            );
            var actual = Describe(
                answer,
                destination.ToArray(),
                await ContentAsync(connection, entry, isSecond: false),
                await ContentAsync(connection, entry, isSecond: true)
            );

            return actual == expected ? null : $"{actual}（期待 {expected}）";
        }
        catch (Exception ex)
        {
            var cause = ex.GetBaseException();
            return $"例外 {cause.GetType().Name}: {cause.Message}";
        }

        object? CallStore(string method, params object?[] arguments) =>
            ProbeKit.Await(
                typeof(SqliteLocalRowStore)
                    .GetMethod(method)!
                    .MakeGenericMethod(entityType)
                    .Invoke(
                        store,
                        [connection, key, PayloadProperty, .. arguments, default(CancellationToken)]
                    )
            );
    }

    private static string Describe(object? answer, byte[] read, byte[] first, byte[] second) =>
        $"答え {answer}・読んだ内容 {Convert.ToHexString(read)}・1 行目 {Convert.ToHexString(first)}・2 行目 {Convert.ToHexString(second)}";

    /// <summary>2 行を入れ直す（rowid は 1 と 2。値の列には、もう一方の行の rowid を置く）</summary>
    private static async Task SeedAsync(SqliteConnection connection, FixedNameRowIdCase entry)
    {
        var columns = string.Join(", ", entry.Names);
        string Row(int number, string key) =>
            entry.IsKey
                ? $"({number}, @content{number})"
                : $"('{key}', {string.Join(", ", entry.Names.Select(_ => 3 - number))}, @content{number})";

        await using var command = connection.CreateCommand();
        command.CommandText =
            $"DELETE FROM {entry.Table}; INSERT INTO {entry.Table} ("
            + (entry.IsKey ? "" : $"{TextKeyColumn}, ")
            + $"{columns}, {PayloadColumn}) VALUES {Row(1, "a")}, {Row(2, "b")};";
        command.Parameters.AddWithValue("@content1", FirstContent);
        command.Parameters.AddWithValue("@content2", SecondContent);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<byte[]> ContentAsync(
        SqliteConnection connection,
        FixedNameRowIdCase entry,
        bool isSecond
    )
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT {PayloadColumn} FROM {entry.Table} WHERE {entry.KeyColumn} = @key";
        object key = entry.IsKey ? (isSecond ? 2 : 1) : (isSecond ? "b" : "a");
        command.Parameters.AddWithValue("@key", key);

        return await command.ExecuteScalarAsync() as byte[] ?? [];
    }
}
