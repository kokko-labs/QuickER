using System;
using Microsoft.AspNetCore.Http;
using QuickER.Tests.Integration.GeneratedRuntime;

namespace QuickER.Tests.GeneratedBackendParityEfCoreOnlyFixture;

/// <summary>生成サーバー（BackendParityEfCoreOnlyFixture.RemoteServer.g.cs）の partial 拡張点 <c>OnServerError</c> のテスト実装</summary>
/// <remarks>
/// partial クラスの実装部は生成物と同一 namespace・同一アセンブリに置く必要があるため、フォルダ規約（namespace はフォルダ追従）から
/// 意図的に外れて GeneratedBackendParityEfCoreOnlyFixture namespace を使う。受けた例外は相関 ID のヘッダごとに
/// <see cref="ServerErrorHookLog"/> へ残す。
/// </remarks>
public static partial class GeneratedRemoteEndpoints
{
    static partial void OnServerError(HttpContext context, Exception ex) =>
        ServerErrorHookLog.Record(context, ex);
}
