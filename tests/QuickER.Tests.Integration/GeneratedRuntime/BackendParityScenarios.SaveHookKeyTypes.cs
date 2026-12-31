using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// Save フックの context の <c>WriteBinaryColumnAsync</c> に渡すキー（<c>object</c>）の型のシナリオ。リモートの 2 つを含む 5 つの実装先で
/// 流れる
/// </summary>
/// <remarks>
/// <para>
/// キーの引数は <c>object</c> なので、主キーの列の型と違う整数（<c>bigint</c> の列へ <c>int</c> など）もコンパイルできる。DB は値で
/// 比べて行を見つけるので、インメモリも値で比べる。書けなかったときに戻り値だけで知らせると、呼び出し側が見落とす。
/// </para>
/// <para>
/// 軸は、キーの列の型（bigint・int）× 渡すキー（同じ型・値オブジェクト・ほかの整数・decimal・ほかの種類）× 値（在る行・無い行・列の型に
/// 収まらない値）。収まらない値には、下の桁だけ見ると在る行のキーになる値（<see cref="WrapsToRow"/>）を使う。EF Core の context は
/// blob を書かない（docs に書いてある違い）ので、どのキーでも <c>NotSupportedException</c> になる。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>保存して blob を書かせる行のキー（どちらの表でも同じ値）</summary>
    private const int KeyTypeRow = 10;

    /// <summary>無い行のキー</summary>
    private const int KeyTypeMissing = 99;

    /// <summary>int へ切り詰めると <see cref="KeyTypeRow"/> になる、int に収まらない値</summary>
    private const long WrapsToRow = (1L << 32) + KeyTypeRow;

    /// <summary>渡すキー 1 つと、答え（<paramref name="Stored"/> はインメモリ・<paramref name="Database"/> は QuickER 版）</summary>
    /// <param name="Name">名前</param>
    /// <param name="Key">キー</param>
    /// <param name="Stored">インメモリの答え</param>
    /// <param name="Database">QuickER 版の答え（null はインメモリと同じ）</param>
    private sealed record KeyTypeCase(
        string Name,
        object Key,
        string Stored,
        string? Database = null
    );

    private const string KeyRefused = "throws ArgumentException param=key";

    /// <summary>どちらの列にも渡すキー</summary>
    private static IEnumerable<KeyTypeCase> SharedKeyTypeCases =>
        [
            new("int", KeyTypeRow, "True"),
            new("long", (long)KeyTypeRow, "True"),
            new("short", (short)KeyTypeRow, "True"),
            new("byte", (byte)KeyTypeRow, "True"),
            new("uint", (uint)KeyTypeRow, "True"),
            new("ulong", (ulong)KeyTypeRow, "True"),
            new("decimal", (decimal)KeyTypeRow, "True"),
            new("decimal-with-scale", 10.00m, "True"),
            new("decimal-with-fraction", 10.5m, "False"),
            new("int-missing-row", KeyTypeMissing, "False"),
            new("long-missing-row", (long)KeyTypeMissing, "False"),
            new("decimal-out-of-range", decimal.MaxValue, "False"),
            new("ulong-out-of-range", ulong.MaxValue, "False"),
            // 文字列は、SQLite が列の型（INTEGER）へ変換して比べるので行に当たる。Guid は文字列で束縛され、どの行にも当たらない
            new("text", "10", KeyRefused, Database: "True"),
            new("guid", Guid.Empty, KeyRefused, Database: "False"),
        ];

    private static IEnumerable<ParityScenario> SaveHookKeyTypeScenarios()
    {
        KeyTypeCase[] bigInt =
        [
            .. SharedKeyTypeCases,
            new("value-object", FolderItemIdValue.Create(KeyTypeRow), "True"),
            new("decimal-wraps-to-row", (decimal)ulong.MaxValue + 1 + KeyTypeRow, "False"),
        ];
        KeyTypeCase[] integer =
        [
            .. SharedKeyTypeCases,
            new("value-object", OrderIdValue.Create(KeyTypeRow), "True"),
            new("long-out-of-range", WrapsToRow, "False"),
        ];

        foreach (
            var (column, cases) in new[]
            {
                (ParityKeyColumn.BigInt, bigInt),
                (ParityKeyColumn.Int, integer),
            }
        )
        {
            foreach (var keyCase in cases)
            {
                yield return KeyTypeScenario(column, keyCase);
            }
        }
    }

    private static ParityScenario KeyTypeScenario(ParityKeyColumn column, KeyTypeCase keyCase)
    {
        var (key, seeds, blob) =
            column == ParityKeyColumn.BigInt
                ? (
                    $"folder_items/{KeyTypeRow}",
                    new ParityOp[]
                    {
                        new SeedOp(new FolderItemRow(KeyTypeRow, "first", Scan: [0xA1])),
                    },
                    "scan"
                )
                : (
                    $"orders/{KeyTypeRow}",
                    [
                        new SeedOp(new CustomerRow(1, "Alice")),
                        new SeedOp(new OrderRow(KeyTypeRow, 1, 1m, "first", Payload: [0xA1])),
                    ],
                    "payload"
                );
        var database = keyCase.Database ?? keyCase.Stored;
        const string unsupported = "write=throws NotSupportedException";

        string Blob(string answer) =>
            $"{blob}={(answer == "True" ? Convert.ToHexString(ParityHookRecorder.HookPayload) : "A1")}";

        return new(
            $"hook-write-key-type-{column.ToString().ToLowerInvariant()}-{keyCase.Name}",
            seeds,
            [
                new HookKeyWriteOp(column, KeyTypeRow, keyCase.Key),
                ParityExpect.OutcomeByKind(
                    "key-type-answer",
                    $"write={database}",
                    efCore: unsupported,
                    inMemory: $"write={keyCase.Stored}",
                    remoteEfCoreOnly: unsupported
                ),
                ParityExpect.Either(
                    "key-type-stored",
                    kind => kind == ParityBackendKind.InMemory,
                    ParityExpect.StateRow("in-memory", key, Blob(keyCase.Stored)),
                    ParityExpect.Either(
                        "database",
                        ParityBackendKinds.HasBlobStream,
                        ParityExpect.StateRow("written", key, Blob(database)),
                        ParityExpect.StateRow("not-supported", key, Blob("False"))
                    )
                ),
            ],
            CompareWithBaseline: false
        );
    }
}
