using System.Reflection;
using Microsoft.EntityFrameworkCore;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>型 × 役割の組 1 つを流す：生成（断る組の宣言と照合）→ コンパイル → EF Core のモデル（同期の構成はキーのテキスト形の往復）</summary>
/// <remarks>
/// 前の段が失敗すると、その生成物を使う後の段は流せない。1 組 1 図なので、隠れるのは同じ組の後の段だけ。
/// </remarks>
internal static class ColumnRoleRunner
{
    /// <summary>生成の段</summary>
    public const string GenerateStage = "generate";

    /// <summary>コンパイルの段</summary>
    public const string CompileStage = "compile";

    /// <summary>EF Core のモデルの段</summary>
    public const string ModelStage = "model";

    /// <summary>同期のキーのテキスト形の段</summary>
    public const string KeyTextStage = "key-text";

    /// <summary>コンパイルの段の失敗の署名（診断の番号ごとに分ける）</summary>
    /// <param name="code">コンパイラの診断の番号</param>
    public static string CompileSignature(string code) => $"{CompileStage} {code}";

    /// <summary>組を流し、失敗を既知の失敗と照合する</summary>
    /// <param name="cell">組</param>
    public static void Run(ColumnRoleCell cell) =>
        ColumnRoleKnownFailures
            .Set.Classify(Observe(cell), scope => scope == cell.Id)
            .AssertClean(
                $"列の型 × 役割 {cell.Id}（{cell.Spelling.Dialect} の {cell.Spelling.Text}）"
            );

    private static List<EngineFailure> Observe(ColumnRoleCell cell)
    {
        var result = CodegenRunner.Generate(
            ColumnRoleGrid.Diagram(cell),
            cell.Spelling.Dialect,
            ColumnRoleGrid.Options(cell)
        );
        var failures = GenerateProblems(cell, result)
            .Select(problem => new EngineFailure(cell.Id, GenerateStage, problem))
            .ToList();

        if (result.HasErrors || failures.Count > 0)
        {
            return failures;
        }

        var compiled = GeneratedCodeCompiler.Compile(result, $"ColumnRoles.{Guid.NewGuid():N}");
        failures.AddRange(
            compiled
                .Errors.Concat(compiled.Warnings)
                .Select(diagnostic => new EngineFailure(
                    cell.Id,
                    CompileSignature(diagnostic.Id),
                    GeneratedCodeDiagnostics.Describe(diagnostic)
                ))
        );

        if (compiled.Success)
        {
            var assembly = compiled.Load();
            failures.AddRange(
                cell.HasSync
                    ? Probes
                        .Run(
                            CodegenProbe.SyncKeyText,
                            shape: null,
                            ColumnRoleGrid.Options(cell),
                            assembly,
                            facts: null
                        )
                        .Select(problem => new EngineFailure(cell.Id, KeyTextStage, problem))
                    : ModelProblems(cell, assembly)
                        .Select(problem => new EngineFailure(cell.Id, ModelStage, problem))
            );
        }

        return failures;
    }

    /// <summary>断る組の宣言と、実際のエラーの診断（種類と名指す表・列）の食い違い</summary>
    private static List<string> GenerateProblems(ColumnRoleCell cell, CodeGenerationResult result)
    {
        var expected = ColumnRoleRefusals
            .All.Where(refusal => refusal.Applies(cell))
            .Select(refusal => refusal.DiagnosticKey)
            .ToList();
        var errors = result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity == GenerationDiagnosticSeverity.Error
            )
            .Select(DiagnosticMatcher.Identify)
            .ToList();
        var problems = new List<string>();

        foreach (var error in errors)
        {
            if (error.Key is null || !expected.Contains(error.Key))
            {
                problems.Add($"宣言に無い理由で断った（{error.Key}）: {error.Message}");
            }
            else if (
                !error.Arguments.Contains(ColumnRoleGrid.ParentTable)
                || !error.Arguments.Contains(ColumnRoleGrid.ValueColumn)
            )
            {
                problems.Add($"断る文が対象の表と列を名指ししない（{error.Key}）: {error.Message}");
            }
        }

        problems.AddRange(
            expected
                .Where(key => errors.All(error => error.Key != key))
                .Select(key => $"断ると宣言した組が、その理由で断られない（{key}）")
        );

        return problems;
    }

    /// <summary>図の方言のプロバイダで、接続せずに EF Core のモデルを組む</summary>
    /// <remarks>
    /// 外部キーが図の列ペアどおりの親の列へ結ばれることも見る（src/QuickER.CodeGen.CSharp/CLAUDE.md）。型の違う列の外部キーは、
    /// モデルが組めることだけを見る。
    /// </remarks>
    private static IReadOnlyList<string> ModelProblems(ColumnRoleCell cell, Assembly assembly)
    {
        var contextType = ProbeKit.Type(assembly, "QuickErDbContext");
        var builder = (DbContextOptionsBuilder)
            Activator.CreateInstance(
                typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType)
            )!;
        UseProvider(builder, cell.Spelling.Dialect);

        using var context = (DbContext)Activator.CreateInstance(contextType, builder.Options)!;

        try
        {
            var targets = context
                .Model.GetEntityTypes()
                .SelectMany(type => type.GetDeclaredForeignKeys())
                .Select(foreignKey => foreignKey.PrincipalKey.Properties.Single().Name)
                .ToList();
            string[] expected = cell.Role.Referenced switch
            {
                ColumnReference.Same => ["Val", "Val"],
                ColumnReference.OtherUnique => ["Code", "Code"],
                _ => [],
            };

            return
                cell.Role.Referenced == ColumnReference.Narrower || targets.SequenceEqual(expected)
                ? []
                :
                [
                    $"外部キーの参照先が図と違う: [{string.Join(", ", targets)}]（期待 [{string.Join(", ", expected)}]）",
                ];
        }
        catch (Exception ex)
        {
            return [$"モデルを組めない: {ex.GetType().Name}: {ex.Message}"];
        }
    }

    /// <summary>方言のプロバイダを、接続しない接続先で指定する</summary>
    /// <param name="builder">DbContext の構成</param>
    /// <param name="dialect">方言</param>
    internal static void UseProvider(DbContextOptionsBuilder builder, string dialect)
    {
        switch (dialect)
        {
            case DialectNames.SqlServer:
                builder.UseSqlServer("Server=localhost").IgnoreServiceProviderCacheLimit();
                break;
            case DialectNames.PostgreSql:
                builder.UseNpgsql("Host=localhost").IgnoreServiceProviderCacheLimit();
                break;
            case DialectNames.MySql:
                builder.UseMySQL("Server=localhost").IgnoreServiceProviderCacheLimit();
                break;
            case DialectNames.Oracle:
                builder.UseOracle("Data Source=localhost").IgnoreServiceProviderCacheLimit();
                break;
            case DialectNames.Sqlite:
                builder.UseSqlite("Data Source=:memory:").IgnoreServiceProviderCacheLimit();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null);
        }
    }
}
