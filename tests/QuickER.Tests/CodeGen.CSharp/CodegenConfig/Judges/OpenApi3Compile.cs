using QuickER.CodeGen.CSharp;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;

/// <summary>
/// 生成物を Microsoft.OpenApi 3.x（Microsoft.AspNetCore.OpenApi 11・net11.0）の参照でもコンパイルする判定
/// </summary>
/// <remarks>
/// <para>
/// 生成の OpenApi.g.cs は Microsoft.OpenApi 2.x（10.0.x）と 3.x（11.0.x）の両方でコンパイルできなければならない。
/// 2.x の側は同じ行のふつうのコンパイル（<see cref="CompileJudge"/>・ホストの参照）が見るので、この判定は 3.x の側だけを見る。
/// 参照の組は <see cref="OpenApi3ReferenceSet"/>。エラーと警告（CS1701/CS1702 を除く）を問題として返す。
/// </para>
/// <para>
/// インライン出力（パッケージ参照モードでない）・層別でない行で使う（<c>.g.cs</c> と手動実装のソースを 1 アセンブリへまとめる）。
/// OpenApi.g.cs の固定のコードはテンプレートの分岐を持たず（分岐は出すかどうかの 1 つだけ）、図で変わるのは Microsoft.OpenApi の API を
/// 使わないデータの表だけなので、OpenAPI を出す行 1 本のコンパイルが固定のコードの API の使い方を全部通る。生成の構成の網羅の配列・
/// パッケージ参照モード・層別の行には掛けない（同じテンプレートの同じ固定のコード）。
/// </para>
/// <para>
/// 確かめるのはコンパイルだけで、3.x のホストが作る説明書の中身は見ない（テストのプロジェクトは net10.0 のホストしか動かせない）。
/// </para>
/// </remarks>
internal static class OpenApi3Compile
{
    /// <summary>コンパイルする（問題を返す）</summary>
    /// <param name="result">生成結果</param>
    /// <param name="manualSources">手動実装のソース</param>
    public static IReadOnlyList<string> Check(
        CodeGenerationResult result,
        IReadOnlyList<GeneratedFile> manualSources
    )
    {
        var emitted = GeneratedCodeCompiler.Emit(
            result
                .Files.Where(file => file.FileName.EndsWith(".g.cs", StringComparison.Ordinal))
                .Concat(manualSources)
                .Select(file => (FileLayoutOracle.PathOf(file), file.Content)),
            $"QuickER.CodegenConfig.OpenApi3.{Guid.NewGuid():N}",
            OpenApi3ReferenceSet.Build()
        );

        var problems = new List<string>();

        if (!emitted.Success)
        {
            problems.Add(
                $"Microsoft.OpenApi 3.x の参照でのコンパイル: エラー{Environment.NewLine}{emitted.DescribeErrors()}"
            );
        }

        if (emitted.Warnings.Count > 0)
        {
            problems.Add(
                $"Microsoft.OpenApi 3.x の参照でのコンパイル: 警告{Environment.NewLine}{emitted.DescribeWarnings()}"
            );
        }

        return problems;
    }
}
