using QuickER.CodeGen.CSharp.Queries;

namespace QuickER.Provider;

/// <summary>登録したプロバイダから図の方言を引いて、型トークンを解決する <see cref="IQueryTypeTokenResolver"/></summary>
/// <remarks>判定は <see cref="QueryTypeTokenResolver"/> がする。ここは方言名からプロバイダを引くだけ。</remarks>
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
}
