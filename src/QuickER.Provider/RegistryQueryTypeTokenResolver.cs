using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>登録したプロバイダから図の方言を引いて、型トークンと列の型を解決する <see cref="IQueryTypeTokenResolver"/></summary>
/// <remarks>
/// 型トークンの判定は <see cref="QueryTypeTokenResolver"/>、列の C# の型は生成と同じ <see cref="IColumnTypeMapper"/> がする。
/// ここは方言名からプロバイダを引くだけ。
/// </remarks>
/// <param name="providers">プロバイダの登録簿</param>
public sealed class RegistryQueryTypeTokenResolver(DatabaseProviderRegistry providers)
    : IQueryTypeTokenResolver
{
    /// <inheritdoc />
    public QueryTypeTokenResolution Resolve(string dialect, string? token) =>
        QueryTypeTokenResolver.Resolve(
            providers.TryGet(dialect, out var provider) ? provider : null,
            token
        );

    /// <inheritdoc />
    public string? FindColumnTypeName(ErDiagram diagram, Guid columnId)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        return providers.TryGet(diagram.TargetDbms, out var provider)
            ? provider.TypeMapper.ResolveColumnTypes(diagram).GetValueOrDefault(columnId)?.TypeName
            : null;
    }
}
