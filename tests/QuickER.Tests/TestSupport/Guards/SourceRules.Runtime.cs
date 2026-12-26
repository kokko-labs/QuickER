namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：生成コードのランタイム</summary>
internal static partial class SourceRules
{
    /// <summary>ランタイムの本体（エンティティ・EditModel・グラフ保存の共通の部品）</summary>
    private const string RuntimeCode = "src/QuickER.Runtime/Runtime.g.cs";

    private static IEnumerable<SourceRule> Runtime() =>
        [
            // 行の等しさは利用者が partial で主キーの等しさへ変えられるので、同じ主キーの別の行（消した行と、その代わりの新しい行）を
            // 等しさで探すと、別の行に当たる
            SourceRule.Forbid(
                "runtime-row-equality-lookups",
                "ランタイムは、エンティティと EditModel の行を参照で探す（比較器の ReferenceEqualityComparer か参照の比較を使い、行の等しさに頼らない）",
                Src.Within("QuickER.Runtime"),
                GuardFinder.Symbols(RowEqualityLookups.Describe),
                new GuardKnown(
                    RuntimeCode,
                    "MembersOf: GetMethod(Remove)",
                    1,
                    "保存の後に消した子を、コレクションから等しさで外す（R2EN4。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "GetNext: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "GetPrevious: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "IndexInParent: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "RemoveFromParent: Contains",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "RemoveFromParent: Remove",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "MoveSelfTo: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "TakeOutDiscarded: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                ),
                new GuardKnown(
                    RuntimeCode,
                    "MoveTo: IndexOf",
                    1,
                    "EditModel の一覧が自分の行を等しさで探す（R2EN4 の隣。round2-fixes で参照へ直す）"
                )
            ) with
            {
                MinimumFiles = 7,
            },
        ];
}
