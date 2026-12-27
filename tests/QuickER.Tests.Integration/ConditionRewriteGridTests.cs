using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Runtime;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.Integration.GeneratedRuntime;
using QuickER.Tests.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>条件の言い換えの総当たりの、規則・組・表・宣言がそろっていることを検証するテストクラス</summary>
/// <remarks>実装先の担当を持たないので、行列の走査（<c>GeneratedRuntime</c> の名前空間）の外に置く。</remarks>
public sealed class ConditionRewriteGridTests
{
    /// <summary>流す組は、次元表の網羅すべき組をすべて含む</summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 普段と夜間に流す組は、次元表の網羅すべき組をすべて含む"
    )]
    public void Coverage_MatchesGaps()
    {
        var counter = new CoverageCounter(ConditionRewriteDimensions.Table);

        foreach (var cell in RuleRows().SelectMany(AllCells))
        {
            counter.Observe(ConditionRewriteDimensions.LevelsOf(cell));
        }

        var report = counter.Report();
        report.WriteSummary();
        report.AssertGaps(ConditionRewriteDimensions.Gaps, "ConditionRewrites");
    }

    /// <summary>
    /// 当たると答えた規則 × 列 × 演算子は、普段の <c>Where</c> で必ず流れる。規則 × 使う場所と列 × 使う場所も、普段に 1 組以上流れる
    /// </summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 規則 × 列 × 演算子は普段の Where で間引かずに流れ、使う場所も規則と列のどちらでも 1 組以上流れる"
    )]
    public void Regular_CoversEveryRuleColumnAndUse()
    {
        var regular = ConditionRewriteCells
            .AllRegular()
            .Where(cell => cell.Rule is not null)
            .ToList();

        regular
            .Where(cell => cell.Use == RewriteUse.Where)
            .Select(cell => (cell.Row, cell.Column, cell.Site!.Operation))
            .Distinct()
            .Should()
            .BeEquivalentTo(
                from rule in ConditionRewriteRules.All
                from column in ConditionRewriteTable.Columns
                where rule.Inapplicable(column) is null
                from operation in rule.Operations(column)
                select (rule.Id, column.Name, operation)
            );

        var everything = RuleRows().SelectMany(AllCells).ToList();
        regular
            .Select(cell => (cell.Row, cell.Use))
            .Distinct()
            .Should()
            .BeEquivalentTo(everything.Select(cell => (cell.Row, cell.Use)).Distinct());
        regular
            .Select(cell => (cell.Column, cell.Use))
            .Distinct()
            .Should()
            .BeEquivalentTo(everything.Select(cell => (cell.Column, cell.Use)).Distinct());
        everything.Select(cell => cell.Id).Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// どの実装先も、流せる組の全部を普段か夜間のちょうど一方で流す。夜間が受け持つと宣言した実装先も、使う場所のどれにも、代表の組を普段に
    /// 持つ（C# と同じ答えになるはずの組があれば、それを含む）
    /// </summary>
    /// <remarks>
    /// 夜間の設定で流す行は、夜間の組を持つ行の全部。どれかが欠けると、普段から外した組が夜間にも流れずに抜ける。
    /// </remarks>
    [Fact(
        DisplayName = "[ConditionRewrite] 実装先へ流せる組は普段か夜間のちょうど一方で流れ、夜間が受け持つ使う場所も普段に代表の組を持つ"
    )]
    public void Nightly_OwnsWhatRegularLeavesOut()
    {
        foreach (var target in ConditionRewriteDeclarations.Targets)
        {
            var regular = Runs(target, ConditionRewriteCells.Regular);
            var nightly = Runs(target, ConditionRewriteCells.Nightly);
            var runnable = ConditionRewriteCells
                .Rows.SelectMany(AllCells)
                .Where(cell => cell.RunsOn(target))
                .ToList();

            // 組は数万あるので、順を問わない等価の表明（件数の 2 乗）でなく、集合の差で比べる
            var regularIds = IdsOf(regular);
            var nightlyIds = IdsOf(nightly);
            var runnableIds = IdsOf(runnable);
            string[] problems =
            [
                .. regularIds.Intersect(nightlyIds).Select(id => $"両方で流れる: {id}"),
                .. runnableIds
                    .Except(regularIds)
                    .Except(nightlyIds)
                    .Select(id => $"どちらでも流れない: {id}"),
                .. regularIds
                    .Union(nightlyIds)
                    .Except(runnableIds)
                    .Select(id => $"流せない組が流れる: {id}"),
            ];
            string.Join("\n", problems.Take(20))
                .Should()
                .BeEmpty(
                    "{0} へ流せる組は、普段か夜間のちょうど一方で流れる（外れた組は {1}）",
                    target,
                    problems.Length
                );
            (regular.Count + nightly.Count)
                .Should()
                .Be(runnableIds.Count, "{0} の同じ組は 1 回だけ流れる", target);

            var deferred = ConditionRewriteCells
                .AllRegular()
                .Where(cell => cell.RunsOn(target))
                .Select(cell => cell.Id)
                .Except(regularIds)
                .ToHashSet(StringComparer.Ordinal);
            deferred
                .Any()
                .Should()
                .Be(
                    ConditionRewriteDeclarations.NightlyOwnsUses.ContainsKey(target),
                    "{0} が普段の組を夜間へ回すかは、夜間が受け持つ実装先の宣言と一致する",
                    target
                );
            nightly
                .Count(cell => cell.Use == RewriteUse.Where && deferred.Contains(cell.Id))
                .Should()
                .Be(0, "{0} の Where の普段の組は、夜間へ回さない", target);

            var declarations = ConditionRewriteDeclarations
                .All.Where(declaration => declaration.Targets.Contains(target))
                .ToList();
            bool Answers(RewriteCell cell) =>
                !declarations.Any(declaration => declaration.Applies(cell));

            // 普段から回す前の組のどれかが同じ答えになる使う場所は、同じ答えになる組を普段に残す
            runnable
                .Select(cell => cell.Use)
                .Distinct()
                .Where(use =>
                    !regular.Any(cell => cell.Use == use)
                    || (
                        !regular.Any(cell => cell.Use == use && Answers(cell))
                        && ConditionRewriteCells
                            .AllRegular()
                            .Where(cell => cell.Use == use && cell.RunsOn(target))
                            .Any(cell => Answers(cell with { Target = target }))
                    )
                )
                .Should()
                .BeEmpty(
                    "{0} のどの使う場所も普段に流れ、C# と同じ答えになる組があればそれを含む",
                    target
                );

            var seeds = ConditionRewriteCells.NightlySeeds;
            Enumerable
                .Range(0, seeds.NightlyCount)
                .Where(seed => seed < ConditionRewriteCells.Rows.Count)
                .Select(seed => ConditionRewriteCells.Rows[seed])
                .Should()
                .Contain(
                    nightly.Select(cell => cell.Row).Distinct(),
                    "{0} の夜間の組を持つ行は、夜間の設定でどれも流れる",
                    target
                );

            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{target}: 普段 {regular.Count}（Where でない組 {regular.Count(cell => cell.Use != RewriteUse.Where)}）・夜間 {nightly.Count}（普段から回した組 {deferred.Count}）"
            );
        }
    }

    /// <summary>Windows でだけ流す組はちょうど 1 つで、普段の組に入る</summary>
    /// <remarks>
    /// 外す条件が広がると、Linux の夜間から組が黙って抜ける。流す OS に依らず両方の OS の組を数えるので、どちらの OS でも同じ答えになる。
    /// </remarks>
    [Fact(
        DisplayName = "[ConditionRewrite] Windows でだけ流す組はちょうど 1 つで、CI の Windows のジョブが流す普段の組に入る"
    )]
    public void WindowsOnlyCells_AreOneRegularCell()
    {
        var windowsOnly = (
            from target in ConditionRewriteDeclarations.Targets
            from cell in ConditionRewriteCells.Rows.SelectMany(AllCells)
            where cell.RunsOn(target, isWindows: true) != cell.RunsOn(target, isWindows: false)
            select (Target: target, Cell: cell)
        ).ToList();

        windowsOnly
            .Select(run => ConditionRewriteDeclarations.ScopeOf(run.Target, run.Cell))
            .Should()
            .Equal("EfCoreSqlite/column-to-decimal/Mark/Equal/v0/OrderByKey");

        var (crashing, only) = windowsOnly.Single();
        only.RunsOn(crashing, isWindows: true).Should().BeTrue("Windows では流す");
        ConditionRewriteCells
            .Regular(only.Row)
            .Select(cell => cell.Id)
            .Should()
            .Contain(only.Id, "夜間のジョブは Linux だけなので、普段の組に無いとどこでも流れない");
        ConditionRewriteCells
            .IsDeferred(only, crashing)
            .Should()
            .BeFalse("夜間へ回すと、自動ではどこでも流れない");
    }

    /// <summary>
    /// 書き換えた条件は、書き換える前と C# の答えが同じ。答えが変わると宣言した列だけで変わり、宣言した列のどれでも 1 組以上で変わる
    /// </summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 規則は C# の答えを変えず、変わると宣言した列だけがちょうど変わる"
    )]
    public void Rules_KeepCSharpAnswer()
    {
        var seeds = ConditionRewriteTable.Seed();
        var changed = new Dictionary<(string Rule, string Column), string>();

        foreach (var cell in RuleRows().SelectMany(AllCells).Where(IsWhere))
        {
            // C# では評価できない書き方の期待は、書き換える前の式の答え
            if (cell.Rule!.OnlyEfCore)
            {
                continue;
            }

            // バイナリの == は C# では参照の比較で、期待は書き換える前の式の中身の比較で決める
            if (cell.Site!.Column.IsBinary && !cell.Rule.ComparesContentInCSharp)
            {
                continue;
            }

            using var culture = cell.Culture is null ? null : new CultureScope(cell.Culture);
            var condition = RewriteCondition.Of(cell);
            var original = condition.Compile(condition.Original);
            var rewritten = condition.Compile(condition.Predicate);

            if (seeds.Where(condition.Compares).Any(row => original(row) != rewritten(row)))
            {
                changed.TryAdd((cell.Row, cell.Column), cell.Id);
            }
        }

        changed
            .Keys.Should()
            .BeEquivalentTo(
                from rule in ConditionRewriteRules.All
                from column in rule.ChangesAnswerOn
                select (rule.Id, column),
                "変わった組の例は {0}",
                string.Join(" / ", changed.Values)
            );
    }

    /// <summary>どの規則も、当たる列の全部で、元の条件と違う形の式を作る</summary>
    /// <remarks>
    /// 書き換えを忘れた規則は、C# の答えも実装先の答えも元の条件と同じになる。既知の失敗を持たない規則だと、ほかの照合では見えない。
    /// </remarks>
    [Fact(
        DisplayName = "[ConditionRewrite] どの規則も、当たる列の全部で元の条件と違う形の式を作る"
    )]
    public void Rules_ChangeTheExpression() =>
        RuleRows()
            .SelectMany(AllCells)
            .Where(IsWhere)
            .Where(cell =>
            {
                var (rule, site) = (cell.Rule!, cell.Site!);

                // 組の式（RewriteCondition）はバイナリの列の元の条件だけを直すので、規則の式どうしを比べる
                return rule.Rewrite(site).ToString() == rule.Original(site).ToString();
            })
            .Select(cell => $"{cell.Row} / {cell.Column}")
            .Distinct()
            .Should()
            .BeEmpty("元の条件のままの規則は、書き方を何も確かめない");

    /// <summary>規則 × 列のどれにも、一部の行だけが当たる普段の <c>Where</c> の組がある（0 行か全行だけの組は、答えが違っても気づきにくい）</summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 規則 × 列のどれにも、一部の行だけが当たる組が 1 つ以上ある"
    )]
    public void Cells_SeparateSomeRows()
    {
        var seeds = ConditionRewriteTable.Seed();
        var vacuous = 0;
        var all = 0;
        var separated = new HashSet<(string, string)>();
        var expected = new HashSet<(string, string)>();

        foreach (var cell in ConditionRewriteCells.AllRegular().Where(IsWhere))
        {
            using var culture = cell.Culture is null ? null : new CultureScope(cell.Culture);
            var condition = RewriteCondition.Of(cell);
            var compared = seeds.Where(condition.Compares).ToList();
            var hits = compared.Count(condition.Expects);
            // C# のソースの行は、行ごとに見る
            var key = (cell.Row, cell.Rule is null ? cell.Id : cell.Column);
            all++;
            expected.Add(key);

            if (hits == 0 || hits == compared.Count)
            {
                vacuous++;
            }
            else
            {
                separated.Add(key);
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"普段の Where の組 {all}・そのうち 0 行か全行が当たる組 {vacuous}・普段の組の全部 {ConditionRewriteCells.AllRegular().Count()}"
            )
        );
        expected.Except(separated).Should().BeEquivalentTo(ConditionRewriteCells.Unseparated);
    }

    /// <summary>コンパイラだけが作る形を持つと答えた規則は C# のソースの行を持ち、行が名指す規則はそう答えた規則だけ</summary>
    [Fact(
        DisplayName = "[ConditionRewrite] C# のソースの行が要る規則と、行が名指す規則は 2 方向に一致する"
    )]
    public void SourceRows_MatchRules()
    {
        ConditionRewriteSourceRows
            .All.Select(row => row.Rule)
            .OfType<string>()
            .Distinct()
            .Should()
            .BeEquivalentTo(
                ConditionRewriteRules.All.Where(rule => rule.NeedsSourceRow).Select(rule => rule.Id)
            );
        ConditionRewriteSourceRows.All.Select(row => row.Id).Should().OnlyHaveUniqueItems();
    }

    /// <summary>型マッパーが返す C# の型の種類は、対象の列か、列を持たない理由のちょうど一方にある</summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 型マッパーが返す C# の型の種類は、対象の列か列を持たない理由のちょうど一方にある"
    )]
    public void ColumnTypes_MatchTypeMappers()
    {
        ConditionRewriteTable
            .Columns.Where(column => column.Underlying != typeof(char))
            .Select(column => CSharpName(column.Underlying))
            .Distinct()
            .Concat(ConditionRewriteTable.KindsWithoutColumn.Keys)
            .Should()
            .BeEquivalentTo(ColumnRoleGrid.Types.Select(type => type.Name));
        ConditionRewriteTable
            .Columns.Should()
            .OnlyContain(column => column.Seeds.Count == ConditionRewriteTable.RowCount)
            .And.OnlyContain(column => column.IsNullable == column.Seeds.Contains(null));
        typeof(RewriteEntity)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .Should()
            .BeEquivalentTo(
                ConditionRewriteTable
                    .Columns.Select(column => column.Name)
                    .Append(nameof(RewriteEntity.Id))
                    .Append(nameof(RewriteEntity.RewriteNotes))
            );
    }

    /// <summary>
    /// 手書きのエンティティは、同じ図から生成したエンティティと、プロパティの型も属性も同じ（生成器が作れないと宣言した列は、型が違う）
    /// </summary>
    [Fact(
        DisplayName = "[ConditionRewrite] 手書きのエンティティのプロパティの型と属性は、同じ図から生成したものと同じ"
    )]
    public void Entity_MatchesGeneratedEntity()
    {
        var provider = DialectTypeAxis.Get(DialectNames.SqlServer).Provider;
        var result = DiagramCodeGenerator.Generate(
            provider.TypeMapper,
            provider.TypeCatalog,
            ConditionRewriteTable.Diagram(),
            new CodeGenerationOptions
            {
                RootNamespace = "RewriteGenerated",
                GenerateRepositories = true,
                UseRuntimePackages = true,
                RepositoryDialects = [DialectNames.SqlServer],
            }
        );
        var compiled = GeneratedCodeCompiler.Compile(result, "ConditionRewrite.Entity");
        compiled.Success.Should().BeTrue("{0}", compiled.DescribeErrors());
        var generated = compiled
            .Load()
            .GetTypes()
            .Single(type => type.Name == nameof(RewriteEntity) && type.IsClass);
        var hand = typeof(RewriteEntity);
        using var scope = new AssertionScope();

        foreach (
            var property in hand.GetProperties(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
            )
        )
        {
            if (property.Name == nameof(RewriteEntity.RewriteNotes))
            {
                continue;
            }

            var column = ConditionRewriteTable.Columns.SingleOrDefault(candidate =>
                candidate.Name == property.Name
            );
            var other = generated.GetProperty(property.Name);
            other.Should().NotBeNull("生成したエンティティは {0} を持つ", property.Name);

            if (column?.HandWritten is not null)
            {
                other!
                    .PropertyType.Should()
                    .NotBe(property.PropertyType, "{0} は手書きでしか作れない列", property.Name);
                continue;
            }

            other!.PropertyType.Should().Be(property.PropertyType, "{0} の型", property.Name);
            Attributes(property)
                .Should()
                .BeEquivalentTo(Attributes(other), "{0} の属性", property.Name);
        }
    }

    /// <summary>
    /// EF Core 版の手書きの DbContext は、同じ図から生成した DbContext と、モデルの構成も登録が足すインターセプターも同じ
    /// </summary>
    /// <param name="dialect">方言</param>
    [Theory(
        DisplayName = "[ConditionRewrite] EF Core 版の手書きの DbContext のモデルとインターセプターは、同じ図から生成したものと同じ"
    )]
    [InlineData(DialectNames.SqlServer)]
    [InlineData(DialectNames.Sqlite)]
    [InlineData(DialectNames.PostgreSql)]
    [InlineData(DialectNames.MySql)]
    [InlineData(DialectNames.Oracle)]
    public void EfCoreContext_MatchesGeneratedContext(string dialect)
    {
        var provider = DialectTypeAxis.Get(dialect).Provider;
        var result = DiagramCodeGenerator.Generate(
            provider.TypeMapper,
            provider.TypeCatalog,
            ConditionRewriteEfCore.DiagramFor(dialect),
            new CodeGenerationOptions
            {
                RootNamespace = "RewriteGenerated",
                GenerateEfCoreRepositories = true,
                UseRuntimePackages = true,
            }
        );
        var compiled = GeneratedCodeCompiler.Compile(result, $"ConditionRewrite.EfCore.{dialect}");
        compiled.Success.Should().BeTrue("{0}", compiled.DescribeErrors());
        var types = compiled.Load().GetTypes();
        var contextType = types.Single(type => typeof(DbContext).IsAssignableFrom(type));
        var services = new ServiceCollection();
        types
            .Single(type => type.Name == "GeneratedEfCoreRepositoryServiceCollectionExtensions")
            .GetMethod("AddGeneratedEfCoreRepositories")!
            .Invoke(
                null,
                [services, (Action<DbContextOptionsBuilder>)(options => Use(options, dialect))]
            );
        using var root = services.BuildServiceProvider();
        var factoryType = typeof(IDbContextFactory<>).MakeGenericType(contextType);
        using var generated = (DbContext)
            factoryType
                .GetMethod(nameof(IDbContextFactory<DbContext>.CreateDbContext))!
                .Invoke(root.GetRequiredService(factoryType), null)!;
        using var hand = ConditionRewriteEfCore.CreateContext(options => Use(options, dialect));

        var generatedEntity = types.Single(type =>
            type.Name == nameof(RewriteEntity) && type.IsClass
        );
        var otherTypes = ConditionRewriteEfCore
            .OtherClrTypes.Where(other => other.Dialect == dialect)
            .Select(other => other.Column)
            .ToHashSet();
        using var scope = new AssertionScope();
        ConditionRewriteTable
            .Columns.Where(column => column.HandWritten is null)
            .Where(column => !ConditionRewriteEfCore.IsMissing(dialect, column))
            .Where(column => generatedEntity.GetProperty(column.Name)!.PropertyType != column.Type)
            .Select(column => column.Name)
            .Should()
            .BeEquivalentTo(otherTypes, "方言へ切り替えた図で C# の型が変わる列");
        var handLines = Describe(hand, otherTypes);
        var generatedLines = Describe(generated, otherTypes);
        handLines.Except(generatedLines).Should().BeEmpty("手書きの側だけの構成");
        generatedLines.Except(handLines).Should().BeEmpty("生成の側だけの構成");
        InterceptorsOf(hand).Should().Equal(InterceptorsOf(generated));
    }

    /// <summary>
    /// 宣言は、名指す実装先のどれでも流す組の 1 つ以上に当たり、同じ組に 2 つの宣言が当たらない。対照を名指す宣言は、対照の組が断られずに流れる（断られるか違う答えになる対照は、数と要約値を固定した一覧と同じ）
    /// </summary>
    /// <remarks>使う場所の側を夜間が受け持つ実装先は、普段と夜間を合わせた組で見る。宣言ごとの当たる組の数を出力へ書く。</remarks>
    [Fact(
        DisplayName = "[ConditionRewrite] 既知の失敗と断る形の宣言は、名指す実装先のどれでも流す組に当たり、同じ組に重ならない"
    )]
    public void Declarations_ApplyToSomeRegularCellOnce()
    {
        var failingControls = new List<RewriteFailingControls>();

        foreach (var target in ConditionRewriteDeclarations.Targets)
        {
            var regular = ConditionRewriteCells
                .Rows.SelectMany(row => ConditionRewriteCells.Regular(row, target))
                .ToList();
            var everything = regular
                .Concat(
                    ConditionRewriteCells.Rows.SelectMany(row =>
                        ConditionRewriteCells.Nightly(row, target)
                    )
                )
                .ToList();
            var declarations = ConditionRewriteDeclarations
                .All.Where(declaration => declaration.Targets.Contains(target))
                .ToList();

            // 当たるかは予測まで計算して決めるので、組ごとに 1 回だけ調べる
            var applied = everything
                .Select(
                    (cell, index) =>
                        (
                            Cell: cell,
                            IsRegular: index < regular.Count,
                            Declarations: declarations
                                .Where(declaration => declaration.Applies(cell))
                                .ToList()
                        )
                )
                .Where(run => run.Declarations.Count > 0)
                .ToList();
            var needsRegular = !ConditionRewriteDeclarations.NightlyOwnsUses.ContainsKey(target);

            foreach (var declaration in declarations)
            {
                var hits = applied.Where(run => run.Declarations.Contains(declaration)).ToList();
                var regularHits = hits.Count(run => run.IsRegular);

                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{target} | {declaration.Id}: 普段 {regularHits}・夜間 {hits.Count - regularHits}"
                );
                (needsRegular ? regularHits : hits.Count)
                    .Should()
                    .BePositive(
                        "{0} の宣言 {1} は、流す組の 1 つ以上に当たる",
                        target,
                        declaration.Id
                    );
            }

            applied
                .Where(run => run.Declarations.Count > 1)
                .Select(run =>
                    $"{run.Cell.Id}: {string.Join(" と ", run.Declarations.Select(declaration => declaration.Id))}"
                )
                .Should()
                .BeEmpty("{0} の同じ組に 2 つの宣言は当たらない", target);

            var runs = everything.ToDictionary(cell => cell.Id, StringComparer.Ordinal);
            var uncontrolled =
                from declaration in declarations
                where declaration.Control is not null
                from cell in applied
                    .Where(run => run.Declarations.Contains(declaration))
                    .Select(run => run.Cell)
                let control = declaration.Control!(cell)
                where
                    !runs.TryGetValue(control.Id, out var run)
                    || declarations.Any(other =>
                        // 直す区切りのある既知の失敗で断られる対照は、下で一覧と照合する
                        other.FixedIn
                            is null
                        && other.Signature != ConditionRewriteDeclarations.WrongAnswer
                        && other.Applies(run)
                    )
                    || WithoutListMarker(cell) != WithoutListMarker(run)
                select $"{cell.Id} → {control.Id}";

            uncontrolled
                .Should()
                .BeEmpty(
                    "{0} の断る組には、書き方だけを外した同じ条件が、断られない組として流れる",
                    target
                );

            foreach (
                var declaration in declarations.Where(declaration =>
                    declaration.Control is not null
                )
            )
            {
                applied
                    .Where(run => run.Declarations.Contains(declaration))
                    .Select(run => runs[declaration.Control!(run.Cell).Id])
                    .Should()
                    .Contain(
                        control => !declarations.Any(other => other.Applies(control)),
                        "{0} の宣言 {1} は、書き方だけを外すと正しい行を返す組を 1 つ以上持つ",
                        target,
                        declaration.Id
                    );
            }

            // 宣言の当たる対照は、断る形を外しても正しい行にならない
            failingControls.AddRange(
                from declaration in declarations
                where declaration.Control is not null
                from run in applied
                where run.Declarations.Contains(declaration)
                let control = runs[declaration.Control!(run.Cell).Id]
                from other in declarations
                where other.Applies(control)
                group $"{run.Cell.Id} → {control.Id}" by (
                    declaration.Id,
                    Other: other.Id,
                    IsRefused: other.Signature != ConditionRewriteDeclarations.WrongAnswer
                ) into pairs
                select new RewriteFailingControls(
                    target,
                    pairs.Key.Id,
                    pairs.Key.Other,
                    pairs.Key.IsRefused,
                    pairs.Count(),
                    DigestOf(pairs)
                )
            );
        }

        var allowed = ConditionRewriteContainerDeclarations.FailingControls;

        string.Join('\n', failingControls.Except(allowed))
            .Should()
            .BeEmpty("断られるか違う答えになる対照は、FailingControls の一覧にある組だけ");
        string.Join('\n', allowed.Except(failingControls))
            .Should()
            .BeEmpty(
                "FailingControls の許しは余らない（正しい行を返すようになった対照の分は消す）"
            );
    }

    /// <summary>組の並びの要約値（順序に依らない）</summary>
    private static string DigestOf(IEnumerable<string> pairs) =>
        Convert.ToHexStringLower(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(string.Join('\n', pairs.Order(StringComparer.Ordinal)))
            )
        )[..16];

    /// <summary>条件の式から <c>EF.Parameter</c> の包みを外した文字列</summary>
    private static string WithoutListMarker(RewriteCell cell) =>
        new ListMarkerRemover().Visit(RewriteCondition.Of(cell).Predicate).ToString();

    private sealed class ListMarkerRemover : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            node.Method.DeclaringType == typeof(EF) && node.Method.Name == nameof(EF.Parameter)
                ? Visit(node.Arguments[0])
                : base.VisitMethodCall(node);
    }

    /// <summary>接続を開かずにモデルだけを組む構成</summary>
    private static void Use(DbContextOptionsBuilder options, string dialect)
    {
        _ = dialect switch
        {
            DialectNames.SqlServer => options
                .UseSqlServer("Server=unused")
                .IgnoreServiceProviderCacheLimit(),
            DialectNames.Sqlite => options
                .UseSqlite("Data Source=unused")
                .IgnoreServiceProviderCacheLimit(),
            DialectNames.PostgreSql => options
                .UseNpgsql("Host=unused")
                .IgnoreServiceProviderCacheLimit(),
            DialectNames.MySql => options
                .UseMySQL("Server=unused")
                .IgnoreServiceProviderCacheLimit(),
            DialectNames.Oracle => options
                .UseOracle("Data Source=unused")
                .IgnoreServiceProviderCacheLimit(),
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };
    }

    private static List<string> InterceptorsOf(DbContext context) =>
        [
            .. context
                .GetService<IDbContextOptions>()
                .FindExtension<CoreOptionsExtension>()!
                .Interceptors!.Select(interceptor => interceptor.GetType().FullName!),
        ];

    /// <summary>
    /// モデルの構成の一覧（生成器が作れない列は列の名前だけ、方言の切り替えで C# の型が変わる列は書いた構成だけ。子から親へのナビゲーションは手書きの側に無いので比べない）
    /// </summary>
    private static List<string> Describe(DbContext context, IReadOnlySet<string> otherTypes)
    {
        var handWritten = ConditionRewriteTable
            .Columns.Where(column => column.HandWritten is not null)
            .Select(column => column.Name)
            .ToHashSet();
        var model = context.GetService<IDesignTimeModel>().Model;
        var number = model.FindTypeMappingConfiguration(typeof(decimal));
        var lines = new List<string>
        {
            $"decimal の既定 {number?.GetPrecision()},{number?.GetScale()}",
        };

        foreach (var entity in model.GetEntityTypes())
        {
            var name = entity.ClrType.Name;
            lines.Add($"{name} {Annotations(entity)}");
            lines.AddRange(
                entity
                    .GetKeys()
                    .Select(key =>
                        $"{name} キー {string.Join(",", key.Properties.Select(p => p.Name))}"
                    )
            );
            lines.AddRange(
                entity
                    .GetForeignKeys()
                    .Select(key =>
                        $"{name} 外部キー {string.Join(",", key.Properties.Select(p => p.Name))} {key.DeleteBehavior} {key.PrincipalToDependent?.Name}"
                    )
            );
            lines.AddRange(
                entity
                    .GetProperties()
                    .Select(property =>
                        handWritten.Contains(property.Name)
                            ? $"{name}.{property.Name} {property.GetColumnName()}"
                        : otherTypes.Contains(property.Name)
                            ? $"{name}.{property.Name} {property.IsNullable} {property.ValueGenerated} {property.GetMaxLength()} {Annotations(property)}"
                        : $"{name}.{property.Name} {property.ClrType} {property.IsNullable} {property.ValueGenerated} {property.GetColumnType()} {property.GetMaxLength()} {property.IsUnicode()} {property.GetPrecision()},{property.GetScale()} {Annotations(property)}"
                    )
            );
        }

        return lines;
    }

    private static string Annotations(IReadOnlyAnnotatable source) =>
        string.Join(
            " ",
            source
                .GetAnnotations()
                .Where(annotation => annotation.Value is null or string or bool or int or Enum)
                .Select(annotation => $"{annotation.Name}={annotation.Value}")
                .Order(StringComparer.Ordinal)
        );

    /// <summary>組の名前の集合</summary>
    private static HashSet<string> IdsOf(IEnumerable<RewriteCell> cells) =>
        cells.Select(cell => cell.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>実装先へ流す普段か夜間の組の全部</summary>
    private static List<RewriteCell> Runs(
        RuntimeTarget target,
        Func<string, RuntimeTarget, IReadOnlyList<RewriteCell>> cells
    ) => [.. ConditionRewriteCells.Rows.SelectMany(row => cells(row, target))];

    private static bool IsWhere(RewriteCell cell) => cell.Use == RewriteUse.Where;

    private static IEnumerable<string> RuleRows() =>
        ConditionRewriteRules.All.Select(rule => rule.Id);

    private static IEnumerable<RewriteCell> AllCells(string row) =>
        ConditionRewriteCells.Regular(row).Concat(ConditionRewriteCells.Nightly(row));

    private static IEnumerable<string> Attributes(PropertyInfo property) =>
        property
            .GetCustomAttributesData()
            .Where(attribute =>
                // コンパイラが付ける NULL 許容の注記は、書いた属性でない
                attribute.AttributeType.Namespace != "System.Runtime.CompilerServices"
            )
            .Select(attribute => attribute.ToString());

    private static string CSharpName(Type type) =>
        type == typeof(bool) ? "bool"
        : type == typeof(byte) ? "byte"
        : type == typeof(sbyte) ? "sbyte"
        : type == typeof(short) ? "short"
        : type == typeof(ushort) ? "ushort"
        : type == typeof(int) ? "int"
        : type == typeof(uint) ? "uint"
        : type == typeof(long) ? "long"
        : type == typeof(ulong) ? "ulong"
        : type == typeof(float) ? "float"
        : type == typeof(double) ? "double"
        : type == typeof(decimal) ? "decimal"
        : type == typeof(string) ? "string"
        : type == typeof(byte[]) ? "byte[]"
        : type.Name;
}
