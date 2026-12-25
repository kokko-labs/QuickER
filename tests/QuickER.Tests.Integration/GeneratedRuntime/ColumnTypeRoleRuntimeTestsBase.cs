using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 列の型 × 列の役割の組の生成物を保存先で動かす段の共通基底（組ごとに生成してコンパイルし、全部の操作を <see cref="ColumnTypeRoleScenario"/> で照らす）
/// </summary>
/// <remarks>
/// <para>
/// 組と図は生成の段（QuickER.Tests の <c>ColumnRoleTests</c>）と同じ表 <see cref="ColumnRoleGrid"/> から引く。派生は、保存先の作り方と
/// 実装先ごとの期待の決め方（<see cref="Traits"/>）だけを差し込む。
/// </para>
/// <para>
/// 生成物は実装先をまたいで使い回す（QuickER 版は SQLite の方言で出し、インメモリ・EF Core も同じ出力に入れる）。
/// </para>
/// </remarks>
public abstract class ColumnTypeRoleRuntimeTestsBase
{
    /// <summary>コンパイルの段の失敗の署名</summary>
    internal const string CompileStep = "compile";

    private static readonly ConcurrentDictionary<string, Lazy<BuiltCell>> Built = new(
        StringComparer.Ordinal
    );

    /// <summary>実装先</summary>
    private protected abstract RuntimeTarget Target { get; }

    /// <summary>実装先ごとの期待の決め方</summary>
    private protected abstract ColumnTypeRoleStoreTraits Traits { get; }

    /// <summary>組の表を持つ空の保存先を作り、Repository を登録する</summary>
    /// <param name="cell">組</param>
    /// <param name="assembly">読み込んだ生成物</param>
    private protected abstract Task<IServiceCollection> OpenAsync(
        ColumnRoleCell cell,
        Assembly assembly
    );

    /// <summary>組を流し、失敗を既知の失敗と照合する</summary>
    /// <param name="id">組の Id</param>
    private protected async Task RunAsync(string id)
    {
        var cell = ColumnTypeRoleCells.Get(id);
        var scope = ColumnTypeRoleKnownFailures.ScopeOf(Target, cell);
        var failures = await ObserveAsync(cell);

        ColumnTypeRoleKnownFailures
            .Set.Classify(
                // 同じ手順の失敗は行ごとに出るので、手順ごとに 1 つへまとめる
                failures
                    .GroupBy(failure => failure.Step, StringComparer.Ordinal)
                    .Select(step => new EngineFailure(
                        scope,
                        step.Key,
                        string.Join("\n", step.Select(failure => failure.Detail))
                    )),
                candidate => candidate == scope
            )
            .AssertClean($"列の型 × 役割を {Target} で動かす {cell.Id}（{cell.Spelling.Text}）");
    }

    private async Task<IReadOnlyList<(string Step, string Detail)>> ObserveAsync(
        ColumnRoleCell cell
    )
    {
        var built = Built
            .GetOrAdd(cell.Id, _ => new Lazy<BuiltCell>(() => BuiltCell.Build(cell)))
            .Value;

        if (built.Assembly is not { } assembly)
        {
            return [(CompileStep, built.Errors)];
        }

        await using var provider = (await OpenAsync(cell, assembly)).BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        return await new ColumnTypeRoleScenario(
            cell,
            assembly,
            scope.ServiceProvider,
            Traits
        ).RunAsync();
    }

    /// <summary>組の生成物（コンパイルが通らなければ診断）</summary>
    private sealed record BuiltCell(Assembly? Assembly, string Errors)
    {
        public static BuiltCell Build(ColumnRoleCell cell)
        {
            var provider = DialectTypeAxis.Get(cell.Spelling.Dialect).Provider;
            var result = DiagramCodeGenerator.Generate(
                provider.TypeMapper,
                provider.TypeCatalog,
                ColumnRoleGrid.Diagram(cell),
                ColumnRoleGrid.Options(cell) with
                {
                    RepositoryDialects = [DialectNames.Sqlite],
                    // リモートの生成物のコンパイルは生成の段が見る。転送の形はパッケージの RemoteJson で確かめる
                    GenerateRemoteContracts = false,
                    GenerateRemoteServices = false,
                }
            );

            if (result.HasErrors)
            {
                return new BuiltCell(
                    null,
                    string.Join(
                        "\n",
                        result
                            .Diagnostics.Where(diagnostic =>
                                diagnostic.Severity == GenerationDiagnosticSeverity.Error
                            )
                            .Select(diagnostic => diagnostic.Message)
                    )
                );
            }

            var compiled = GeneratedCodeCompiler.Compile(
                result,
                $"ColumnTypeRole.{Guid.NewGuid():N}"
            );

            return compiled.Success
                ? new BuiltCell(compiled.Load(), "")
                : new BuiltCell(null, compiled.DescribeErrors());
        }
    }
}
