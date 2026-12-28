using System.Reflection;
using QuickER.Provider;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：同期の計画の入力の項目と、読む規則の宣言</summary>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> SyncPlanInputs() =>
        [
            new(
                "sync-plan-context-members-declared",
                "同期の計画の入力（SyncPlanContext）の公開の項目は、どれも読む所を規則 sync-plan-context-readers に宣言する"
                    + "（計画のどの規則も読まない項目を足すと、画面に出すだけの情報が計画の入力に入り、境界が崩れる）",
                ParityCompare.Set,
                () =>
                    [
                        .. typeof(SyncPlanContext)
                            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                            .Select(property => property.Name),
                    ],
                () =>
                    [
                        .. SourceRules
                            .ById(SourceRules.SyncPlanContextReadersId)
                            .Known.Select(known => known.What)
                            .Distinct(StringComparer.Ordinal),
                    ]
            )
            {
                MinimumCanon = 15,
            },
        ];
}
