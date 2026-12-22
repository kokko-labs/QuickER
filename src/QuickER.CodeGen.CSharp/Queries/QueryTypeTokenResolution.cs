using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>名前付きクエリの型トークンが図の方言で使えない理由</summary>
public enum QueryTypeTokenProblem
{
    /// <summary>空欄（空白だけを含む）</summary>
    Blank,

    /// <summary>型トークンとして読めない（知らない名前・大文字を含む名前・引数の書き間違い）</summary>
    NotATypeName,

    /// <summary>引数（長さか精度）を付けると使える</summary>
    ArgumentRequired,

    /// <summary>型は使えるが、この引数の値が図の DBMS の範囲に入らない</summary>
    ArgumentNotAllowed,

    /// <summary>図の DBMS に無い型（どの引数でも使えない）</summary>
    NotAvailable,
}

/// <summary>名前付きクエリの型トークン 1 つを図の方言で解決した結果（使える・使えない・判定できない）</summary>
/// <remarks>
/// <para>
/// 判定の本体はプロバイダ層（<c>QuickER.Provider</c> の <c>QueryTypeTokenResolver</c>）にあり、生成の型解決と同じ経路を通る。
/// 結果の形と文だけをここに置くのは、このプロジェクトが DB に依存せず、クエリ定義ダイアログと MCP のツールの両方から参照できるため。
/// </para>
/// </remarks>
public sealed record QueryTypeTokenResolution
{
    private QueryTypeTokenResolution() { }

    /// <summary>判定できない（図の方言のプロバイダが無い）</summary>
    public static QueryTypeTokenResolution Unknown { get; } = new();

    /// <summary>解決した C# の型（使えるときだけ）</summary>
    public CSharpTypeInfo? Type { get; private init; }

    /// <summary>使えない理由（使えないときだけ）</summary>
    public QueryTypeTokenProblem? Problem { get; private init; }

    /// <summary>代わりに使える型トークン（使えないときだけ。確かな候補が無ければ null）</summary>
    public string? Alternative { get; private init; }

    /// <summary>利用者へ見せる理由と直し方の文（使えないときだけ）</summary>
    public QueryDiagnosticText? Message { get; private init; }

    /// <summary>使える型トークンの結果を作る</summary>
    /// <param name="type">解決した C# の型</param>
    public static QueryTypeTokenResolution Usable(CSharpTypeInfo type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return new QueryTypeTokenResolution { Type = type };
    }

    /// <summary>使えない型トークンの結果を作る</summary>
    /// <remarks>
    /// 文は利用者の次の手で分ける。型の名前でないものと DBMS に無い型は、どちらも別の型を選ぶので同じ文、
    /// 引数が要るものと引数の値が範囲の外のものは、どちらも引数を直すので同じ文にする。
    /// </remarks>
    /// <param name="problem">理由</param>
    /// <param name="token">入力された型トークン</param>
    /// <param name="dialectDisplayName">図の DBMS の表示名</param>
    /// <param name="alternative">代わりに使える型トークン</param>
    public static QueryTypeTokenResolution Unusable(
        QueryTypeTokenProblem problem,
        string? token,
        string dialectDisplayName,
        string? alternative
    )
    {
        var shown = token?.Trim() ?? string.Empty;
        var message = problem switch
        {
            QueryTypeTokenProblem.Blank => new QueryDiagnosticText(
                nameof(Strings.CodeGen_Query_TypeTokenBlank)
            ),
            QueryTypeTokenProblem.ArgumentRequired or QueryTypeTokenProblem.ArgumentNotAllowed =>
                new QueryDiagnosticText(
                    nameof(Strings.CodeGen_Query_TypeTokenArgument),
                    shown,
                    dialectDisplayName,
                    alternative
                ),
            _ when alternative is not null => new QueryDiagnosticText(
                nameof(Strings.CodeGen_Query_TypeTokenUnusableWithAlternative),
                shown,
                dialectDisplayName,
                alternative
            ),
            _ => new QueryDiagnosticText(
                nameof(Strings.CodeGen_Query_TypeTokenUnusable),
                shown,
                dialectDisplayName
            ),
        };

        return new QueryTypeTokenResolution
        {
            Problem = problem,
            Alternative = alternative,
            Message = message,
        };
    }
}
