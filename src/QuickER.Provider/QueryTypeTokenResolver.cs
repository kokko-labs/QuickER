using QuickER.CodeGen.CSharp.Queries;

namespace QuickER.Provider;

/// <summary>名前付きクエリの型トークン 1 つが図の方言で使えるか・使えない理由・代わりの型トークンを答える</summary>
/// <remarks>
/// <para>
/// 使えるかと C# の型は、生成の型解決と同じ本体（<see cref="QueryParameterTypeResolver.ResolveTokens"/>）だけが決める。
/// ここは使えないときの理由と代わりの型トークンを、同じ本体へ形を変えたトークンを通して導く。方言ごとの一覧は持たない。
/// </para>
/// </remarks>
public static class QueryTypeTokenResolver
{
    /// <summary>引数の要る型の例に書く長さ</summary>
    private const int ExampleLength = 10;

    /// <summary>引数の要る decimal の例に書く精度とスケール</summary>
    private const int ExamplePrecision = 18;
    private const int ExampleScale = 2;

    /// <summary>型トークンを図の方言で解決する</summary>
    /// <param name="provider">図の方言のプロバイダ（無ければ判定できない）</param>
    /// <param name="token">型トークン</param>
    public static QueryTypeTokenResolution Resolve(IDatabaseProvider? provider, string? token)
    {
        if (provider is null)
        {
            return QueryTypeTokenResolution.Unknown;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return Unusable(QueryTypeTokenProblem.Blank, null);
        }

        if (ResolveType(provider, token) is { } type)
        {
            return QueryTypeTokenResolution.Usable(type);
        }

        if (!CanonicalTypeToken.TryParse(token, out var canonical))
        {
            return Unusable(QueryTypeTokenProblem.NotATypeName, FindAlternative(provider, token));
        }

        var sample = FindCandidate(provider, canonical.Kind);
        var hasArgument = canonical != new CanonicalType(canonical.Kind);

        return Unusable(
            sample is null ? QueryTypeTokenProblem.NotAvailable
                : hasArgument ? QueryTypeTokenProblem.ArgumentNotAllowed
                : QueryTypeTokenProblem.ArgumentRequired,
            sample
        );

        QueryTypeTokenResolution Unusable(QueryTypeTokenProblem problem, string? alternative) =>
            QueryTypeTokenResolution.Unusable(problem, token, provider.DisplayName, alternative);
    }

    /// <summary>図の方言で使える型トークンの候補（正規型の種類の並び。引数が無いと使えない型は引数つきの例）</summary>
    /// <param name="provider">図の方言のプロバイダ</param>
    public static IReadOnlyList<string> GetCandidates(IDatabaseProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        return Enum.GetValues<CanonicalTypeKind>()
            .Select(kind => FindCandidate(provider, kind))
            .OfType<string>()
            .ToList();
    }

    /// <summary>正規型の種類の、図の方言で使える型トークン（引数なし → 引数つきの例の順。どちらも使えなければ null）</summary>
    private static string? FindCandidate(IDatabaseProvider provider, CanonicalTypeKind kind)
    {
        var bare = new CanonicalType(kind);
        var example =
            CanonicalTypeToken.HasLengthArgument(kind) ? bare with { Length = ExampleLength }
            : kind == CanonicalTypeKind.Decimal
                ? bare with
                {
                    Precision = ExamplePrecision,
                    Scale = ExampleScale,
                }
            : bare;

        return new[] { bare, example }
            .Select(CanonicalTypeToken.Format)
            .FirstOrDefault(token => ResolveType(provider, token) is not null);
    }

    /// <summary>型の名前でない綴りの代わりに使える型トークン（確かな候補が無ければ null）</summary>
    /// <remarks>
    /// <para>
    /// 小文字にすると使えればそれを返す。そうでなければ、図の DBMS の型として読んだ型トークンを返す
    /// （その型の列と同じ C# の型になるので、列との比較が型の検査を通る）。
    /// </para>
    /// <para>
    /// 利用者のつもりと違う型になりうる綴りには返さない。C# の型名でもあり、読み方で C# の型が変わる綴り
    /// （SQL Server の <c>float</c>・Oracle の <c>long</c> など）と、行バージョンになる綴り
    /// （SQL Server の <c>timestamp</c>。日時のつもりで書かれやすい）が当たる。
    /// </para>
    /// </remarks>
    private static string? FindAlternative(IDatabaseProvider provider, string token)
    {
        var name = token.Trim();
        var lowered = name.ToLowerInvariant();

        if (ResolveType(provider, lowered) is not null)
        {
            return lowered;
        }

        if (
            !provider.TypeCatalog.TryParse(name, out var canonical)
            || canonical.Kind == CanonicalTypeKind.RowVersion
        )
        {
            return null;
        }

        var native = CanonicalTypeToken.Format(canonical);

        if (ResolveType(provider, native) is not { } type)
        {
            return null;
        }

        var isOtherCSharpType =
            type.TypeName != name
            && GetCandidates(provider)
                .Any(candidate => ResolveType(provider, candidate)?.TypeName == name);

        return isOtherCSharpType ? null : native;
    }

    /// <summary>型トークンの C# の型（使えなければ null）</summary>
    private static CodeGen.CSharp.CSharpTypeInfo? ResolveType(
        IDatabaseProvider provider,
        string token
    ) =>
        QueryParameterTypeResolver
            .ResolveTokens([token], provider.TypeMapper, provider.TypeCatalog)
            .GetValueOrDefault(token);
}
