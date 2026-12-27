using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// 名前の総当たり（<see cref="NameFuzz"/>）の名前をテーブル名・列名・一意制約名・名前付きクエリ名・パラメータ名に置いた図から
/// C# を生成し、生成時エラーで名指しして断るか、生成物がエラー 0・警告 0 でコンパイルできることを確かめるテストクラス
/// </summary>
/// <remarks>
/// <para>
/// 図はモデルを直に組む（<see cref="NameFuzzDiagrams.BuildAll"/>＝DB から取り込んだ名前と同じ扱い。手で入力すると断られる名前も
/// 図に入れ、生成が名指しして断るか、コンパイルできることを見る）。
/// 黙ったコンパイル失敗（生成時の診断が無いのにコンパイルできない）と、生成コードの警告を失敗として数える。
/// 名前ごとの生成・コンパイルは遅いので、名前は 1 つの図にまとめ、構成 3 つでだけ流す。
/// </para>
/// <para>結果は既知の失敗の一覧（<see cref="NameFuzzKnownFailures"/>）と厳密に照合する。</para>
/// </remarks>
public sealed class NameFuzzCompilationTests
{
    /// <summary>生成の構成</summary>
    public enum Config
    {
        /// <summary>SQL Server の QuickER 版 Repository・EF Core・インメモリ・値オブジェクト・EditModel・Mapper・リモートサービス</summary>
        SqlServerFull,

        /// <summary>SQLite の QuickER 版 Repository・インメモリ・EditModel（値オブジェクトなし）</summary>
        SqlitePlain,

        /// <summary>
        /// sqlserver と sqlite のマルチターゲットの QuickER 版 Repository・双方向同期・インメモリ・値オブジェクト・EditModel・Mapper・リモートサービス
        /// （同期の記述子の一覧 <c>GeneratedSyncTables</c> のメンバー名を名前に晒す）
        /// </summary>
        SyncBoth,
    }

    [Theory(
        DisplayName = "名前の総当たり: 生成物は生成時エラーで断るか、エラー 0・警告 0 でコンパイルできる"
    )]
    [InlineData(Config.SqlServerFull)]
    [InlineData(Config.SqlitePlain)]
    [InlineData(Config.SyncBoth)]
    [Trait(NightlyEngineTrait.Name, NightlyEngineTrait.Selected)]
    public void GeneratedCode_CompilesWithoutWarnings(Config config)
    {
        var ledger = new FuzzFailureLog(NameFuzzKnownFailures.Set);
        var entrance = $"compile:{config}";
        var (dialect, provider, options) = Configure(config);
        IReadOnlyList<string> given =
        [
            .. NameFuzzDiagrams.NamesForRun(SeedSource.Resolve(NameFuzz.SeedSettings)),
            .. CaseOnlyNames,
            .. FixedMemberNames,
        ];
        var (diagram, names, sameAsEarlier) = NameFuzzDiagrams.BuildAll(dialect, given);
        AddQueries(diagram, names);

        // 図に入れない名前は、先に入れた名前と規則上同じ名前だけ（1 つの図に同じ名前の表は 2 つ置けない）
        sameAsEarlier
            .Should()
            .Equal(
                given.Where(
                    (name, index) =>
                        given
                            .Take(index)
                            .Any(earlier => NameIdentityRule.AreSame(NameKind.Table, earlier, name))
                )
            );
        CoverageGuard.AtLeast("図に入った名前", names.Count, given.Count - sameAsEarlier.Count);

        var (result, removed) = GenerateDroppingNamedCollisions(provider, diagram, options);
        var example =
            "names: "
            + string.Join(", ", names.Select(NameFuzz.Describe))
            + " / dropped by named errors: "
            + string.Join(", ", removed.Select(NameFuzz.Describe));

        if (result.HasErrors)
        {
            ledger.Record(
                new(entrance, "generation-error", null),
                example
                    + " / "
                    + string.Join(
                        " / ",
                        result
                            .Diagnostics.Where(d =>
                                d.Severity == GenerationDiagnosticSeverity.Error
                            )
                            .Select(d => d.Message)
                    )
            );
        }
        else
        {
            var compiled = GeneratedCodeCompiler.Compile(
                result,
                $"QuickER.NameFuzz.{config}.{Guid.NewGuid():N}"
            );

            foreach (var group in compiled.Errors.GroupBy(error => error.Id))
            {
                ledger.Record(
                    new(entrance, "compile-error", group.Key),
                    $"{example} / {group.First()}"
                );
            }

            foreach (var group in compiled.Warnings.GroupBy(warning => warning.Id))
            {
                ledger.Record(
                    new(entrance, "compile-warning", group.Key),
                    $"{example} / {group.First()} / {SourceLine(result, group.First())}"
                );
            }

            // コンパイルでは分からない実行時の失敗（大文字小文字を区別しない JSON とルーティング）も見る
            if (config == Config.SqlServerFull && compiled.Success)
            {
                RecordRuntimeProblems(ledger, entrance, result, config, example);
            }
        }

        ledger.AssertMatchesKnown(entrance);
    }

    /// <summary>1 つの図に全部の名前を入れるとき、生成が断るのでツールも断る名前</summary>
    private static readonly string[] RefusedByGeneration =
    [
        // 先に入れた q"x と同じクラス名になる
        "q]x",
        "q`x",
        "q'x",
        // 列 Id・基底の RowState と大文字小文字だけ違うメンバー名、case_route と大文字小文字だけ違うクラス名、同期の一覧の固定の All
        "i_d",
        "rowstate",
        "caseroute",
        "all",
    ];

    /// <summary>
    /// 総当たりが直に組む図（<see cref="NameFuzzDiagrams"/>）が、ツールの受け付ける名前では、ツールで組んだ図と Id を除いて同じか
    /// </summary>
    /// <remarks>
    /// 直に組む側は、ツールが図へ書く形（保存形の名前・NOT NULL・外部キーの列の印・名前を省いたリレーションの既定名）の写しなので、
    /// ずれると総当たりが実際に作れない図を流す。名前 1 つずつの場面で比べられないのは、手で入力する名前の上限（63 バイト・BMP の
    /// 文字だけ）を外れる名前を持つ場面だけで、それ以外の場面をツールが断るか、上限を外れる名前を受け付ければ赤にする。
    /// </remarks>
    [Theory(DisplayName = "名前の総当たりが直に組む図は、ツールで組んだ図と Id を除いて同じ")]
    [InlineData(DialectNames.SqlServer)]
    [InlineData(DialectNames.PostgreSql)]
    [InlineData(DialectNames.MySql)]
    [InlineData(DialectNames.Oracle)]
    [InlineData(DialectNames.Sqlite)]
    public void DirectDiagrams_EqualToolDiagrams(string dialect)
    {
        IReadOnlyList<string> given =
        [
            .. NameFuzzDiagrams.CoverageNames,
            .. NameFuzzDiagrams.Representative,
            .. CaseOnlyNames,
            .. FixedMemberNames,
        ];
        var comparison = NameFuzzDiagrams.CompareWithTools(dialect, given);

        comparison.Differences.Should().BeEmpty();
        comparison
            .Scenes.Where(scene => scene.Accepted == scene.Names.Any(IsBeyondInputLimits))
            .Select(scene => $"{scene.Scene}: accepted={scene.Accepted}")
            .Should()
            .BeEmpty();
        // 全部の名前を 1 つに入れた図で比べられないのは、上限を外れる名前・先の名前と同じ名前と、生成が断る次の名前だけ
        comparison
            .CombinedNames.Should()
            .Equal(
                NameFuzzDiagrams
                    .BuildAll(dialect, given)
                    .Names.Where(name =>
                        !IsBeyondInputLimits(name) && !RefusedByGeneration.Contains(name)
                    )
            );

        static bool IsBeyondInputLimits(string name) =>
            System.Text.Encoding.UTF8.GetByteCount(name.Trim()) > 63 || name.Any(char.IsSurrogate);
    }

    /// <summary>
    /// どの種でも必ず図へ置く、大文字小文字だけ違う生成名（エンティティのメンバー名・リモートのルート名）を作る名前
    /// </summary>
    /// <remarks>
    /// 図の表は列 <c>Id</c> と、表と同じ名前の列を持つ。<c>i_d</c> は <c>Id</c> と大小だけ違う <c>ID</c> を、<c>rowstate</c> は基底の
    /// <c>RowState</c> と大小だけ違う <c>Rowstate</c> を作り、<c>case_route</c> と <c>caseroute</c> はルート名 <c>CaseRoute</c> と
    /// <c>Caseroute</c> を作る。生成時のエラーが表を名指しして外すのが正しく、止めないと実行時の段
    /// （<see cref="RecordRuntimeProblems"/>）が JSON の設定の組み立ての失敗・エンドポイントの重なりとして記録する。
    /// </remarks>
    private static readonly string[] CaseOnlyNames = ["i_d", "rowstate", "case_route", "caseroute"];

    /// <summary>
    /// どの種でも必ず図へ置く、生成コードの固定のメンバーと同じ名前を作る名前
    /// </summary>
    /// <remarks>
    /// <c>all</c> は、同期の記述子の一覧 <c>GeneratedSyncTables</c> で、表の記述子のプロパティ名（リポジトリ名 <c>All</c>）を固定の一覧
    /// <c>All</c> と同じにする。構成 <see cref="Config.SyncBoth"/> で、生成時のエラーが表を名指しして外すのが正しく、止めないとコンパイルの
    /// エラー（CS0102）として記録する。
    /// </remarks>
    private static readonly string[] FixedMemberNames = ["all"];

    /// <summary>
    /// 生成物を読み込み、全エンティティの JSON の設定（リモート・SQL Server の FOR JSON）の組み立てと、
    /// リモートのエンドポイントの大文字小文字だけ違うパターンを確かめる
    /// </summary>
    private static void RecordRuntimeProblems(
        FuzzFailureLog ledger,
        string entrance,
        CodeGenerationResult result,
        Config config,
        string example
    )
    {
        var assembly = GeneratedCodeCompiler.CompileAndLoad(
            result,
            $"QuickER.NameFuzz.Runtime.{config}.{Guid.NewGuid():N}"
        );

        foreach (var (kind, detail) in GeneratedRuntimeProbe.FindJsonProblems(assembly))
        {
            ledger.Record(new(entrance, kind, null), $"{example} / {detail}");
        }

        foreach (var collision in GeneratedRuntimeProbe.FindRouteCaseCollisions(assembly))
        {
            ledger.Record(new(entrance, "route-case-collision", null), $"{example} / {collision}");
        }
    }

    /// <summary>診断の位置の生成コードの行（報告用）</summary>
    private static string SourceLine(
        CodeGenerationResult result,
        Microsoft.CodeAnalysis.Diagnostic diagnostic
    )
    {
        var span = diagnostic.Location.GetLineSpan();
        var file = result.Files.FirstOrDefault(f => f.FileName == span.Path);
        var lines = file?.Content.Split((char)10);

        return lines is not null && span.StartLinePosition.Line < lines.Length
            ? lines[span.StartLinePosition.Line].Trim()
            : string.Empty;
    }

    /// <summary>
    /// 生成し、生成時エラーがテーブルを名指ししていれば（生成する識別子が衝突する名前の組＝名指しして断るのは正しい）、
    /// 名指しされた最後のテーブルを図から外して生成し直す。名指しの無いエラーが残れば、その結果を返す
    /// </summary>
    /// <returns>最後の生成結果と、外したテーブル名</returns>
    private static (
        CodeGenerationResult Result,
        List<string> Removed
    ) GenerateDroppingNamedCollisions(
        IDatabaseProvider provider,
        ErDiagram diagram,
        CodeGenerationOptions options
    )
    {
        var removed = new List<string>();

        while (true)
        {
            var result = DiagramCodeGenerator.Generate(
                provider.TypeMapper,
                provider.TypeCatalog,
                diagram,
                options
            );
            var named = result
                .Diagnostics.Where(d => d.Severity == GenerationDiagnosticSeverity.Error)
                .Select(d =>
                    diagram.Entities.LastOrDefault(e =>
                        d.Message.Contains($"'{e.TableName}'", StringComparison.Ordinal)
                    )
                )
                .FirstOrDefault(entity => entity is not null);

            if (!result.HasErrors || named is null)
            {
                return (result, removed);
            }

            diagram.Entities.Remove(named);
            diagram.Queries.RemoveAll(query => query.EntityId == named.Id);
            removed.Add(named.TableName);
        }
    }

    /// <summary>名前ごとに、その名前のクエリ（その名前のパラメータを 1 つ持つ一覧の戻り形）を足す（定義の規則で断られる名前は飛ばす）</summary>
    private static void AddQueries(ErDiagram diagram, IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            var entity = diagram.Entities.Single(e => e.TableName == name.Trim());
            var query = new QueryDefinition
            {
                EntityId = entity.Id,
                Name = name,
                Returns = QueryReturnShape.List,
                Parameters = [new QueryParameter { Name = name, Type = "int32" }],
                Condition = null,
            };
            var violations = QuickER.CodeGen.CSharp.Queries.QueryDefinitionRules.Validate(
                entity,
                query,
                diagram.Queries
            );

            if (violations.Count == 0)
            {
                diagram.Queries.Add(query);
            }
        }
    }

    private static (
        string Dialect,
        IDatabaseProvider Provider,
        CodeGenerationOptions Options
    ) Configure(Config config) =>
        config switch
        {
            Config.SqlServerFull => (
                "sqlserver",
                new SqlServerProvider(),
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateRepositories = true,
                    RepositoryDialects = ["sqlserver"],
                    GenerateEfCoreRepositories = true,
                    GenerateInMemoryRepositories = true,
                    GenerateValueObjects = true,
                    GenerateEditModels = true,
                    GenerateMappers = true,
                    GenerateRemoteServices = true,
                }
            ),
            Config.SyncBoth => (
                "sqlserver",
                new SqlServerProvider(),
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateRepositories = true,
                    RepositoryDialects = ["sqlserver", "sqlite"],
                    GenerateSyncSupport = true,
                    GenerateInMemoryRepositories = true,
                    GenerateValueObjects = true,
                    GenerateEditModels = true,
                    GenerateMappers = true,
                    GenerateRemoteServices = true,
                }
            ),
            _ => (
                "sqlite",
                new SqliteProvider(),
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateRepositories = true,
                    RepositoryDialects = ["sqlite"],
                    GenerateInMemoryRepositories = true,
                    GenerateValueObjects = false,
                    GenerateEditModels = true,
                    GenerateMappers = true,
                }
            ),
        };
}
