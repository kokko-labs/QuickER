using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリの型トークンが方言で使えるかと、借りた列の C# の型を答える口</summary>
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

    /// <summary>図の列の、図の方言での C# の型の名前（知らない方言・図に無い列は null）</summary>
    /// <param name="diagram">図（方言は <see cref="ErDiagram.TargetDbms"/>）</param>
    /// <param name="columnId">列の Id</param>
    string? FindColumnTypeName(ErDiagram diagram, Guid columnId);
}
