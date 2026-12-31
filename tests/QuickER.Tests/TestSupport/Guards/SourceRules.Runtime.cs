namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：生成コードのランタイム</summary>
internal static partial class SourceRules
{
    private static IEnumerable<SourceRule> Runtime() =>
        [
            // 行の等しさは利用者が partial で主キーの等しさへ変えられるので、同じ主キーの別の行（消した行と、その代わりの新しい行）を
            // 等しさで探すと、別の行に当たる
            SourceRule.Forbid(
                "runtime-row-equality-lookups",
                "ランタイムは、エンティティと EditModel の行を参照で探す（比較器の ReferenceEqualityComparer か参照の比較を使い、行の等しさに頼らない）",
                Src.Within("QuickER.Runtime"),
                GuardFinder.Symbols(RowEqualityLookups.Describe)
            ) with
            {
                MinimumFiles = 7,
            },
        ];
}
