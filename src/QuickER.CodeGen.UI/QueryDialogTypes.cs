using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.CodeGen.UI;

/// <summary>クエリ定義ダイアログが型を引く口（型トークンの判定・列の C# の型・列の型から型トークンへの変換）</summary>
/// <remarks>
/// <para>
/// 型トークンの判定は <see cref="QueryTypeTokenResolver"/>、列の C# の型は図の方言の <see cref="IColumnTypeMapper"/> が決め、
/// どちらも生成と同じ経路を通る。画面に別の対応表を持つと、プレビューの型と生成した宣言の型が食い違う。
/// </para>
/// <para>図の方言を解決できないときは、型を判定せずに入力のまま見せる。</para>
/// </remarks>
public sealed class QueryDialogTypes
{
    /// <summary>図の方言のプロバイダ（解決できなければ null）</summary>
    private readonly IDatabaseProvider? _provider;

    /// <summary>図の列の C# の型（列の Id で引く。図はダイアログを開いている間変わらないので、作るときに 1 回解決する）</summary>
    private readonly IReadOnlyDictionary<Guid, CSharpTypeInfo> _columnTypes;

    /// <summary>図と、その方言のプロバイダから作る</summary>
    /// <param name="diagram">ER 図</param>
    /// <param name="provider">図の方言のプロバイダ（null は型を判定しない）</param>
    public QueryDialogTypes(ErDiagram diagram, IDatabaseProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        _provider = provider;
        _columnTypes =
            provider?.TypeMapper.ResolveColumnTypes(diagram)
            ?? new Dictionary<Guid, CSharpTypeInfo>();
        Candidates = provider is null ? [] : QueryTypeTokenResolver.GetCandidates(provider);
    }

    /// <summary>図の方言で使える型トークンの候補（図の方言を解決できなければ空）</summary>
    public IReadOnlyList<string> Candidates { get; }

    /// <summary>型トークンを図の方言で判定する</summary>
    /// <param name="token">型トークン</param>
    public QueryTypeTokenResolution Resolve(string token) =>
        QueryTypeTokenResolver.Resolve(_provider, token);

    /// <summary>列の C# の型の名前（図の方言を解決できなければ null）</summary>
    /// <param name="columnId">列の Id</param>
    public string? FindColumnTypeName(Guid columnId) =>
        _columnTypes.GetValueOrDefault(columnId)?.TypeName;

    /// <summary>列の DB の型の表記を型トークンへ変換する（図の方言が無い・読めない型は null）</summary>
    /// <param name="dataType">列の DB の型の表記</param>
    public string? ToTypeToken(string dataType) =>
        _provider is not null && _provider.TypeCatalog.TryParse(dataType, out var canonical)
            ? CanonicalTypeToken.Format(canonical)
            : null;
}
