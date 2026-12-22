namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリの型トークン 1 つが、名前で指した方言で使えるかを答える口</summary>
/// <remarks>
/// <para>
/// DB に依存しないツールの実行コア（<c>QuickER.Mcp.Tools</c>）が、プロバイダ層の判定を受け取るための契約。実装は
/// <c>QuickER.Provider</c> の <c>RegistryQueryTypeTokenResolver</c> で、生成の型解決・クエリ定義ダイアログと同じ本体を通る。
/// </para>
/// </remarks>
public interface IQueryTypeTokenResolver
{
    /// <summary>型トークンを方言で解決する</summary>
    /// <param name="dialect">図の方言名（知らない方言なら、結果は「判定できない」）</param>
    /// <param name="token">型トークン</param>
    QueryTypeTokenResolution Resolve(string dialect, string? token);
}
