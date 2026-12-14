using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>生成サーバーの拡張点 <c>OnServerError</c> のテスト実装が、要求の相関 ID ごとに受けた例外を残す記録</summary>
/// <remarks>
/// <para>
/// 記録するのは、要求が相関 ID のヘッダ（<see cref="CorrelationHeaderName"/>）を持つときだけ。フックはフィクスチャの名前空間ごとに
/// 別の partial メソッドで、ほかのテストの要求も通るので、ヘッダの無い要求は数えない（並列に流れるテストと混ざらない）。
/// </para>
/// <para>
/// 書き込むのは ConcurrencyFixture と BackendParityEfCoreOnlyFixture のフックの実装（<c>ConcurrencyFixtureServerErrorHook.cs</c>・
/// <c>BackendParityEfCoreOnlyFixtureServerErrorHook.cs</c>）。読むのは DB に届かない失敗のリモートの行（<see cref="ConnectivityRemoteRuntimeTestsBase"/>）。
/// </para>
/// </remarks>
internal static class ServerErrorHookLog
{
    /// <summary>フックの呼び出しを要求ごとに数えるための相関 ID のヘッダ名</summary>
    public const string CorrelationHeaderName = "X-QuickER-Test-Correlation";

    private static readonly ConcurrentDictionary<string, ConcurrentQueue<Exception>> Calls = new();

    /// <summary>フックが受けた例外を、要求の相関 ID の下へ残す（ヘッダの無い要求は残さない）</summary>
    /// <param name="context">要求の文脈</param>
    /// <param name="ex">フックが受けた例外</param>
    public static void Record(HttpContext context, Exception ex)
    {
        if (!context.Request.Headers.TryGetValue(CorrelationHeaderName, out var correlationId))
        {
            return;
        }

        Calls.GetOrAdd(correlationId.ToString(), _ => new ConcurrentQueue<Exception>()).Enqueue(ex);
    }

    /// <summary>相関 ID の要求でフックが受けた例外（受けた順）</summary>
    /// <param name="correlationId">相関 ID</param>
    public static IReadOnlyList<Exception> For(string correlationId) =>
        Calls.TryGetValue(correlationId, out var queue) ? queue.ToArray() : [];
}
