using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>DB の取り直しのマージが、図が持つ値を残すか名指しすることを検証するテストクラス</summary>
public sealed class MergeOwnershipTests(ITestOutputHelper output)
{
    [Fact(
        DisplayName = "取り直し：図の型の公開プロパティは、どれも持ち主の宣言を持ち、図が持つ値は流して確かめる面を持つ"
    )]
    public void Declarations_CoverEveryDiagramProperty() =>
        MergeOwnershipDeclarations.Problems().Should().BeEmpty();

    [Fact(
        DisplayName = "取り直し：参照アクションと説明の持てる値を手で書いた表は、5 方言の製品の宣言と一致する"
    )]
    public void Dialects_MatchProductDeclarations()
    {
        FormatSameDatabase
            .Dialects.Select(dialect => dialect.Name)
            .Should()
            .BeEquivalentTo(DialectNames.All);

        foreach (var dialect in FormatSameDatabase.Dialects)
        {
            var product = FormatSameDatabase.CapabilitiesOf(dialect.Name);
            product.SupportsDescriptions.Should().Be(dialect.KeepsDescriptions, dialect.Name);
            product
                .PersistsForeignKeyConstraintNames.Should()
                .Be(dialect.KeepsForeignKeyNames, dialect.Name);
            product.UnqualifiedTableSchema.Should().Be(dialect.DefaultSchema, dialect.Name);

            // 図のスキーマの名前は、既定のスキーマの名前を持つ方言でだけ宣言へ入り、ほかのスキーマの表を図の外とみなす。ほかの宣言は変えない
            var inSchema = FormatSameDatabase.CapabilitiesOf(dialect.Name, "app");
            var usesSchema = dialect.DefaultSchema is not null;
            inSchema.Should().Be(product.ForTableSchema("app"), dialect.Name);
            inSchema.UnqualifiedTableSchema.Should().Be(usesSchema ? "app" : null, dialect.Name);
            inSchema.IsOutsideDiagramSchema("hr.t").Should().Be(usesSchema, dialect.Name);
            inSchema.IsOutsideDiagramSchema("t").Should().BeFalse(dialect.Name);
            product.IsOutsideDiagramSchema("hr.t").Should().BeFalse(dialect.Name);
            FormatSameDatabase
                .CapabilitiesOf(dialect.Name)
                .Should()
                .BeSameAs(product, dialect.Name);

            foreach (var action in Enum.GetValues<ForeignKeyReferentialAction>())
            {
                (product.EffectiveOnDelete(action) == action)
                    .Should()
                    .Be(dialect.OnDelete.Contains(action), $"{dialect.Name} ON DELETE {action}");
                (product.EffectiveOnUpdate(action) == action)
                    .Should()
                    .Be(dialect.OnUpdate.Contains(action), $"{dialect.Name} ON UPDATE {action}");
            }
        }
    }

    [Fact(
        DisplayName = "取り直し：図が持つ値は、5 方言 × 隣の外部キー・列・表の形 × 列の対応の無い線の本数の全部で、残るか名指しされる"
    )]
    public void DiagramOwnedValues_SurviveOrAreNamed()
    {
        var capabilities = DialectNames.All.ToDictionary(
            name => name,
            name => FormatSameDatabase.CapabilitiesOf(name)
        );
        var coverage = new CoverageCounter(MergeOwnershipDimensions.Table);
        var report = new EngineReport(EngineIds.FormatRoundTrip);
        var failures = new List<EngineFailure>();
        var spreads = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);
        var cases = 0;
        var named = new Dictionary<string, KnownSpread>(StringComparer.Ordinal);

        foreach (var mergeCase in MergeOwnershipDimensions.All())
        {
            cases++;
            coverage.Observe(MergeOwnershipDimensions.Assign(mergeCase));

            var (losses, namedLosses) = MergeOwnershipGrid.Run(
                mergeCase,
                capabilities[mergeCase.Dialect]
            );

            foreach (var line in namedLosses)
            {
                var facet = mergeCase.Facet.ToString();
                named[facet] = named.GetValueOrDefault(facet).With(line);
            }

            foreach (var loss in losses)
            {
                var signature = $"{mergeCase}：{loss.Kind}";
                var failure = new EngineFailure(
                    MergeOwnershipKnownFailures.Scope,
                    signature,
                    $"{signature} ｜ {loss.Detail}",
                    Source: loss
                );
                failures.Add(failure);
                spreads.Add(signature, default(KnownSpread).With(failure.Detail));
                report.Add(failure, "同じテストを流す（決定的）");
            }
        }

        var known = MergeOwnershipKnownFailures.Set.Classify(
            failures,
            scope => scope == MergeOwnershipKnownFailures.Scope
        );
        output.WriteLine($"組 {cases}・失われた {failures.Count}");

        // 新しい失敗は、報告が打ち切る前に面と隣の形ごとの数で出す
        foreach (
            var group in known
                .Unknown.Select(failure => (MergeLoss)failure.Source!)
                .GroupBy(loss => (loss.Case.Facet, loss.Kind, loss.Case.Neighbour))
        )
        {
            output.WriteLine(
                $"  {group.Key.Facet}/{group.Key.Kind} × {group.Key.Neighbour}：{group.Count()} 件（{string.Join(",", group.Select(loss => loss.Case.Dialect).Distinct())}・線 {string.Join(",", group.Select(loss => loss.Case.PairlessLines).Distinct())} 本）・例 {group.First().Detail}"
            );
        }

        foreach (var group in known.Matched.GroupBy(match => match.Entry.Finding))
        {
            output.WriteLine($"{group.Key}：{group.Count()} 件・例 {group.First().Failure.Detail}");
        }

        known.AssertClean("DB の取り直しのマージ", report);
        KnownSpread.AssertDeclared(known.Matched, spreads, MergeOwnershipKnownFailures.Spreads);

        // 名指しで緑になった組も固定する（名指しが値の残る組へ変わったときも、名指しする組が増減したときも赤になる）
        named
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToString())
            .Should()
            .BeEquivalentTo(MergeOwnershipKnownFailures.NamedSpreads);

        coverage
            .Report()
            .AssertGaps(
                CoverageGap.Set(EngineIds.FormatRoundTrip, []),
                MergeOwnershipKnownFailures.Scope,
                output: output
            );
    }
}
