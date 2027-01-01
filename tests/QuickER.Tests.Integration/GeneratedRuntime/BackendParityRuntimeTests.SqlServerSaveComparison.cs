using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

// SQL Server の系統の乱数の保存の比べ方の例外（BackendParitySqlServerSaveComparison）の自己検査（DB は使わない。
// 比べ方の例外の自己検査は、ほかの 2 つと同じくこのクラスに置く）
public sealed partial class BackendParityRuntimeTests
{
    /// <summary>競合の後の行（版と保存先。例外のときも等しさを求める部分）</summary>
    private static readonly string[] SqlServerSaveAfterConflict =
    [
        "kit 1 version-matches-store=False",
        "kit 2 version-matches-store=False",
        "kits/2 code=K2 name=other",
    ];

    /// <summary>kit 1 は他者が消し、kit 2 は他者が版を進めた（どちらも単独で競合になる）Optimistic の保存</summary>
    private static SqlServerSaveScenario SqlServerSaveTwoConflicts(bool skipStale = false) =>
        new(
            1,
            SaveArguments.Optimistic,
            Hooks: skipStale,
            [
                new SaveRowPlan(
                    1,
                    SaveRowRole.ChangeCode,
                    SaveRowCondition.Gone,
                    false,
                    "K1",
                    "C1",
                    0
                ),
                new SaveRowPlan(
                    2,
                    SaveRowRole.Rename,
                    SaveRowCondition.Stale,
                    skipStale,
                    "K2",
                    null,
                    0
                ),
                new SaveRowPlan(
                    3,
                    SaveRowRole.ChangeCode,
                    SaveRowCondition.Fresh,
                    false,
                    "K3",
                    "C3",
                    0
                ),
            ],
            []
        );

    private static IReadOnlyList<string> SqlServerSaveLines(
        string outcome,
        params string[] after
    ) => [outcome, .. after.Length == 0 ? SqlServerSaveAfterConflict : after];

    [Fact(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：単独で競合になる行が 2 つ以上あると、候補の行と役に合う理由の組どうしは同じ"
    )]
    public void TwoIndependentConflicts_ReportedDifferently_AreTheSame()
    {
        var scenario = SqlServerSaveTwoConflicts();

        BackendParitySqlServerSaveComparison
            .IndependentConflicts(scenario)
            .Should()
            .BeEquivalentTo([
                (SaveConflictReason.NotFound, "KitEntity", "1"),
                (SaveConflictReason.Modified, "KitEntity", "2"),
            ]);
        BackendParitySqlServerSaveComparison
            .Difference(
                scenario,
                SqlServerSaveLines(
                    "throws SaveConflictException reason=NotFound type=KitEntity key=1"
                ),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=Modified type=KitEntity key=2"
                )
            )
            .Should()
            .BeNull();

        // 更新する部品を他者が消すと、部品も候補になる（型の名前で kit と分ける）
        var withGonePart = scenario with
        {
            Parts = [GoneUpdatedPart],
        };

        BackendParitySqlServerSaveComparison
            .IndependentConflicts(withGonePart)
            .Should()
            .BeEquivalentTo([
                (SaveConflictReason.NotFound, "KitEntity", "1"),
                (SaveConflictReason.Modified, "KitEntity", "2"),
                (SaveConflictReason.NotFound, "KitPartEntity", "1"),
            ]);
        BackendParitySqlServerSaveComparison
            .Difference(
                withGonePart,
                SqlServerSaveLines(
                    "throws SaveConflictException reason=NotFound type=KitPartEntity key=1"
                ),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=Modified type=KitEntity key=2"
                )
            )
            .Should()
            .BeNull();
    }

    /// <summary>kit 2 の下で更新する部品 1 を、読んだ後に他者が消した</summary>
    private static SavePartPlan GoneUpdatedPart =>
        new(1, 2, SavePartRole.Update, SaveRowCondition.Gone, 2, SavePartForeignKey.Explicit);

    [Fact(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：単独で競合になる行が 1 つの保存では、理由とキーの違いは違い"
    )]
    public void SingleIndependentConflict_ReportedDifferently_Differs()
    {
        // kit 2 は Before のフックが飛ばすので、単独で競合になるのは kit 1 だけ
        var scenario = SqlServerSaveTwoConflicts(skipStale: true);

        BackendParitySqlServerSaveComparison.IndependentConflicts(scenario).Should().HaveCount(1);
        BackendParitySqlServerSaveComparison
            .Difference(
                scenario,
                SqlServerSaveLines(
                    "throws SaveConflictException reason=NotFound type=KitEntity key=1"
                ),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=Modified type=KitEntity key=2"
                )
            )
            .Should()
            .NotBeNull();
    }

    [Theory(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：候補の外のキー・型・役に合わない理由・競合でない結果は違い"
    )]
    [InlineData("throws SaveConflictException reason=Modified type=KitEntity key=3")]
    [InlineData("throws SaveConflictException reason=Modified type=KitPartEntity key=2")]
    [InlineData("throws SaveConflictException reason=Modified type=KitEntity key=1")]
    [InlineData("throws SaveConflictException reason=NotFound type=KitEntity key=2")]
    [InlineData("throws SaveConflictException reason=Unknown type=KitEntity key=1")]
    [InlineData("throws store-rejected")]
    public void OutsideTheCandidates_Differs(string reported)
    {
        BackendParitySqlServerSaveComparison
            .Difference(
                SqlServerSaveTwoConflicts(),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=NotFound type=KitEntity key=1"
                ),
                SqlServerSaveLines(reported)
            )
            .Should()
            .NotBeNull();
    }

    /// <summary>断る理由の数を変える形</summary>
    public enum RefusalShape
    {
        /// <summary>もう無い kit と、フックが飛ばす kit の code を取る kit（理由は 2 つ）</summary>
        TakesHeldCode,

        /// <summary>もう無い kit と、code を入れ替える 2 つの kit（理由は 2 つ）</summary>
        Swaps,

        /// <summary>insertWhenUpdateMissing で挿入する、もう無い kit が取り、ほかの kit の版が古い（理由は 2 つ）</summary>
        InsertedTakesHeldCode,

        /// <summary>code を手放す kit を飛ばさない（理由は競合だけ）</summary>
        HolderIsWritten,

        /// <summary>code を取る kit を飛ばす（理由は競合だけ）</summary>
        TakerIsSkipped,

        /// <summary>code を取る kit も、もう無い（理由は競合だけ）</summary>
        TakerIsGone,

        /// <summary>code を取る kit の版が古い（理由は競合だけ）</summary>
        TakerIsStale,

        /// <summary>飛ばす kit が、もう無い（理由は競合だけ）</summary>
        HolderIsGone,

        /// <summary>飛ばす kit が新しい kit で、保存先に無い（理由は競合だけ）</summary>
        HolderIsNew,

        /// <summary>入れ替える相手が、もう無い（理由は競合だけ）</summary>
        SwapPartnerIsGone,

        /// <summary>入れ替える相手の版が古い（理由は競合だけ）</summary>
        SwapPartnerIsStale,

        /// <summary>入れ替える相手がもう無く、insertWhenUpdateMissing で挿入する（ほかの kit の版が古い。理由は競合だけ）</summary>
        SwapPartnerIsInserted,

        /// <summary>競合になる kit が無い（理由は保存先の断りだけ）</summary>
        NoConflict,

        /// <summary>もう無い kit が取るはずだった code を部品が指す（理由は競合だけ。保存先の断りはその結果）</summary>
        PartsPointAtGoneTaker,

        /// <summary>もう無い kit が取るはずだった code を、もう無い部品が指す（理由は競合だけ）</summary>
        GonePartPointsAtGoneTaker,

        /// <summary>もう無い kit が取るはずだった code を、消す部品が指す（理由は競合だけ）</summary>
        DeletedPartPointsAtGoneTaker,

        /// <summary>もう無い kit のほかの kit を部品が指す（理由は競合だけ）</summary>
        PartPointsAtOtherKit,

        /// <summary>もう無い kit が、誰も持たない code へ変えるはずだった（理由は競合だけ）</summary>
        PartPointsAtGoneChanger,

        /// <summary>もう無い kit の代わりに、飛ばす kit を部品が指す（理由は競合だけ）</summary>
        PartPointsAtSkippedTaker,

        /// <summary>書ける kit が取る code を部品が指す（理由は競合だけ）</summary>
        PartPointsAtWrittenTaker,
    }

    /// <summary>行：形・理由が 2 つあるか</summary>
    public static TheoryData<RefusalShape, bool> RefusalShapes { get; } =
        new(
            Enum.GetValues<RefusalShape>()
                .Select(shape =>
                    (
                        shape,
                        shape
                            is RefusalShape.TakesHeldCode
                                or RefusalShape.Swaps
                                or RefusalShape.InsertedTakesHeldCode
                    )
                )
        );

    [Theory(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：競合と保存先の断りは、ケースの中身から両方の理由が成り立つときだけ同じ"
    )]
    [MemberData(nameof(RefusalShapes))]
    public void ConflictAndStoreRejection_AreTheSameOnlyWhenBothHold(
        RefusalShape shape,
        bool bothHold
    )
    {
        var scenario = RefusalOf(shape);
        var conflict = SqlServerSaveLines(
            shape is RefusalShape.InsertedTakesHeldCode or RefusalShape.SwapPartnerIsInserted
                ? "throws SaveConflictException reason=Modified type=KitEntity key=4"
                : "throws SaveConflictException reason=NotFound type=KitEntity key=1"
        );
        var refused = SqlServerSaveLines("throws store-rejected");

        foreach (var (baseline, actual) in new[] { (conflict, refused), (refused, conflict) })
        {
            (BackendParitySqlServerSaveComparison.Difference(scenario, baseline, actual) is null)
                .Should()
                .Be(bothHold, $"{baseline[0]} と {actual[0]}");

            // 理由が 2 つでも、後ろの行と、断り以外の結果は等しさを求める
            BackendParitySqlServerSaveComparison
                .Difference(
                    scenario,
                    baseline,
                    SqlServerSaveLines(actual[0], "kit 1 version-matches-store=True")
                )
                .Should()
                .NotBeNull();
            BackendParitySqlServerSaveComparison
                .Difference(scenario, baseline, SqlServerSaveLines("rows=3"))
                .Should()
                .NotBeNull();
        }

        // 既知の失敗に当たるのは、もう無い kit を隠した断りだけ（逆向きの違い・後ろの行の違い・候補でない競合は当たらない）
        BackendParitySqlServerSaveComparison
            .HidesGoneTaker(new(scenario, conflict, refused))
            .Should()
            .Be(shape == RefusalShape.PartsPointAtGoneTaker);
        BackendParitySqlServerSaveComparison
            .HidesGoneTaker(new(scenario, refused, conflict))
            .Should()
            .BeFalse();
        BackendParitySqlServerSaveComparison
            .HidesGoneTaker(
                new(
                    scenario,
                    conflict,
                    SqlServerSaveLines(refused[0], "kit 1 version-matches-store=True")
                )
            )
            .Should()
            .BeFalse();
        BackendParitySqlServerSaveComparison
            .HidesGoneTaker(
                new(
                    scenario,
                    SqlServerSaveLines(
                        "throws SaveConflictException reason=NotFound type=KitEntity key=9"
                    ),
                    refused
                )
            )
            .Should()
            .BeFalse();
    }

    /// <summary>kit 1 はもう無く、kit 2 が kit 3 の code を取る保存を、形に合わせて変える</summary>
    private static SqlServerSaveScenario RefusalOf(RefusalShape shape)
    {
        var gone = new SaveRowPlan(
            1,
            SaveRowRole.ChangeCode,
            SaveRowCondition.Gone,
            false,
            "K1",
            "C1",
            0
        );
        var taker = new SaveRowPlan(
            2,
            SaveRowRole.TakeDeletedCode,
            SaveRowCondition.Fresh,
            false,
            "K2",
            "K3",
            0
        );
        var holder = new SaveRowPlan(
            3,
            SaveRowRole.Delete,
            SaveRowCondition.Fresh,
            true,
            "K3",
            null,
            0
        );
        var stale = new SaveRowPlan(
            4,
            SaveRowRole.Rename,
            SaveRowCondition.Stale,
            false,
            "K4",
            null,
            0
        );
        var first = taker with { Role = SaveRowRole.SwapCode };
        var second = first with { KitId = 3, InitialCode = "K3", NewCode = "K2" };
        var arguments = SaveArguments.Optimistic;
        List<SavePartPlan> parts = [];
        SaveRowPlan[] rows;

        switch (shape)
        {
            case RefusalShape.Swaps:
                rows = [gone, first, second];
                break;
            case RefusalShape.SwapPartnerIsGone:
                rows = [gone, first, second with { Condition = SaveRowCondition.Gone }];
                break;
            case RefusalShape.SwapPartnerIsStale:
                rows = [gone, first, second with { Condition = SaveRowCondition.Stale }];
                break;
            case RefusalShape.InsertedTakesHeldCode:
                arguments = SaveArguments.OptimisticInsertWhenMissing;
                rows = [taker with { Condition = SaveRowCondition.Gone }, holder, stale];
                break;
            case RefusalShape.HolderIsWritten:
                rows = [gone, taker, holder with { Skipped = false }];
                break;
            case RefusalShape.HolderIsGone:
                rows = [gone, taker, holder with { Condition = SaveRowCondition.Gone }];
                break;
            case RefusalShape.HolderIsNew:
                rows = [gone, taker, holder with { Role = SaveRowRole.New }];
                break;
            case RefusalShape.TakerIsSkipped:
                rows = [gone, taker with { Skipped = true }, holder];
                break;
            case RefusalShape.TakerIsGone:
                rows = [gone, taker with { Condition = SaveRowCondition.Gone }, holder];
                break;
            case RefusalShape.TakerIsStale:
                rows = [gone, taker with { Condition = SaveRowCondition.Stale }, holder];
                break;
            case RefusalShape.NoConflict:
                rows = [taker, holder];
                break;
            case RefusalShape.SwapPartnerIsInserted:
                arguments = SaveArguments.OptimisticInsertWhenMissing;
                rows = [first, second with { Condition = SaveRowCondition.Gone }, stale];
                break;
            case RefusalShape.PartsPointAtGoneTaker
            or RefusalShape.GonePartPointsAtGoneTaker
            or RefusalShape.DeletedPartPointsAtGoneTaker
            or RefusalShape.PartPointsAtOtherKit
            or RefusalShape.PartPointsAtGoneChanger
            or RefusalShape.PartPointsAtSkippedTaker
            or RefusalShape.PartPointsAtWrittenTaker:
                var pointed = taker with
                {
                    Skipped = shape == RefusalShape.PartPointsAtSkippedTaker,
                    Condition =
                        shape == RefusalShape.PartPointsAtWrittenTaker
                            ? SaveRowCondition.Fresh
                            : SaveRowCondition.Gone,
                };
                rows =
                [
                    gone,
                    shape == RefusalShape.PartPointsAtGoneChanger
                        ? pointed with
                        {
                            Role = SaveRowRole.ChangeCode,
                            NewCode = "C2",
                        }
                        : pointed,
                    holder with
                    {
                        Skipped = false,
                    },
                    stale with
                    {
                        Condition = SaveRowCondition.Fresh,
                    },
                ];
                parts.Add(
                    new(
                        1,
                        4,
                        shape == RefusalShape.DeletedPartPointsAtGoneTaker
                            ? SavePartRole.Delete
                            : SavePartRole.Move,
                        shape == RefusalShape.GonePartPointsAtGoneTaker
                            ? SaveRowCondition.Gone
                            : SaveRowCondition.Fresh,
                        shape == RefusalShape.PartPointsAtOtherKit ? 4 : 2,
                        SavePartForeignKey.Explicit
                    )
                );
                break;
            default:
                rows = [gone, taker, holder];
                break;
        }

        return new(1, arguments, Hooks: true, rows, parts);
    }

    [Fact(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：例外のときも、競合の後の版と保存先は等しさを求める"
    )]
    public void TwoIndependentConflicts_DifferentState_Differs()
    {
        BackendParitySqlServerSaveComparison
            .Difference(
                SqlServerSaveTwoConflicts(),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=NotFound type=KitEntity key=1"
                ),
                SqlServerSaveLines(
                    "throws SaveConflictException reason=Modified type=KitEntity key=2",
                    "kit 1 version-matches-store=False",
                    "kit 2 version-matches-store=True",
                    "kits/2 code=K2 name=other"
                )
            )
            .Should()
            .NotBeNull();
    }

    [Fact(
        DisplayName = "[Parity/SqlServer] 乱数の保存の比べ方：insertWhenUpdateMissing の消えた行と ForceOverwrite の版の古い行は候補にならない"
    )]
    public void InsertWhenMissingAndForceOverwrite_AreNotCandidates()
    {
        foreach (
            var arguments in new[]
            {
                SaveArguments.OptimisticInsertWhenMissing,
                SaveArguments.ForceOverwrite,
                SaveArguments.ForceOverwriteInsertWhenMissing,
            }
        )
        {
            var scenario = SqlServerSaveTwoConflicts() with
            {
                Arguments = arguments,
                Parts = [GoneUpdatedPart],
            };

            // 他者が消した部品も、insertWhenUpdateMissing なら挿入へ切り替わるので候補にならない（ForceOverwrite だけなら候補）
            BackendParitySqlServerSaveComparison
                .IndependentConflicts(scenario)
                .Should()
                .HaveCountLessThan(
                    arguments == SaveArguments.ForceOverwrite ? 3 : 2,
                    arguments.ToString()
                );
            BackendParitySqlServerSaveComparison
                .Difference(
                    scenario,
                    SqlServerSaveLines(
                        "throws SaveConflictException reason=NotFound type=KitEntity key=1"
                    ),
                    SqlServerSaveLines(
                        "throws SaveConflictException reason=Modified type=KitEntity key=2"
                    )
                )
                .Should()
                .NotBeNull(arguments.ToString());
        }
    }
}
