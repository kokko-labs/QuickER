using QuickER.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>利用者の名前空間の途中の語が、生成コードの修飾名の先頭の語と同じ形を照らす</summary>
/// <remarks>
/// <para>
/// 名前空間 <c>Sample.System.Domain</c> の中では、<c>System.Convert</c> の先頭が <c>Sample.System</c> に当たる。射影の結果型が同じ語を
/// 隠す形（<see cref="FixedNameSource.ResultType"/>）と、隠し方が同じで、隠す物が違う。
/// </para>
/// <para>
/// 名前空間の語が型の単純名と同じ形（<c>Sample.Task.Domain</c>）は流さない（<see cref="FixedNameGridNotGenerated"/>）。
/// </para>
/// </remarks>
internal static class FixedNameNamespaces
{
    /// <summary>名前空間の途中に置く語（生成コードが書く修飾名の先頭の語）</summary>
    public static IReadOnlyList<string> Segments { get; } = ["System", "Microsoft", "QuickER"];

    /// <summary>構成と語の Id（既知の失敗の範囲の名前）</summary>
    /// <param name="config">構成</param>
    /// <param name="segment">語</param>
    public static string Scope(FixedNameConfig config, string segment) =>
        $"Namespace/{config}/{segment}";

    /// <summary>語の全部を流し、失敗を既知の失敗と照合する</summary>
    /// <param name="config">構成</param>
    public static void Run(FixedNameConfig config)
    {
        var failures = new List<EngineFailure>();

        foreach (var segment in Segments)
        {
            var options = FixedNameGrid.Options(config, $"Sample.{segment}.Domain");
            var result = CodegenRunner.Generate(
                FixedNameHiding.GridDiagram(config.Dialect),
                config.Dialect,
                options
            );

            if (FixedNameRunner.CompileProblem(result) is { } problem)
            {
                failures.Add(
                    new EngineFailure(Scope(config, segment), FixedNameRunner.CompileStage, problem)
                );
            }
        }

        var scopes = Segments
            .Select(segment => Scope(config, segment))
            .ToHashSet(StringComparer.Ordinal);
        FixedNameKnownFailures
            .Set.Classify(failures, scopes.Contains)
            .AssertClean($"名前空間の途中の語 {config}");
    }
}
