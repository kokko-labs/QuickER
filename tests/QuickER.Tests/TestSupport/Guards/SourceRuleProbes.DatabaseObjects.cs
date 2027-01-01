namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：データベースにだけある物の一覧と、同期の計画の入力の境界</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> DatabaseObjectBoundary() =>
        [
            // 一覧の型と一覧を持つメンバーの名前を拾い、名前の一部が同じだけの識別子・文字列・コメントは拾わない
            new SourceRuleProbe(
                "database-objects-not-read-forms",
                "database-objects-not-read",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        internal static class Probe
                        {
                            // DatabaseObjects
                            public static bool ByMember(SchemaImportResult live) => live.DatabaseObjects is null;

                            public static object ByPattern(SchemaImportResult live) => live is { DatabaseObjects: null };

                            public static int ByType(System.Collections.Generic.IReadOnlyList<DatabaseObject> items) => items.Count;

                            public static string? ByText(string dbms) => DatabaseObjectText.UnreadNote(dbms);

                            public static string ByLine(DatabaseObjectTextItem item) => item.Target;

                            public static string ByTitle(DatabaseObjectTextGroup group) => group.Title;

                            public static object Longer(SchemaImportResult live) => live.AuxiliaryObjects;

                            public static object Warning() => SchemaImportWarningKind.DatabaseObjectsUnavailable;

                            public static string Text() => "DatabaseObjects";
                        }
                        """,
                        "DatabaseObjects",
                        "DatabaseObjects",
                        "DatabaseObject",
                        "DatabaseObjectText",
                        "DatabaseObjectTextItem",
                        "DatabaseObjectTextGroup"
                    ),
                ]
            ),
            // 計画の入力の項目の読み取り（素の・?. の・パターン）を拾い、書き込み・nameof・ほかの型の同じ名前の項目は拾わない
            new SourceRuleProbe(
                "sync-plan-context-readers-forms",
                "sync-plan-context-readers",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Provider;

                        internal static class Probe
                        {
                            public static int Plain(SyncPlanContext context) => context.ImportWarnings.Count;

                            public static int? Conditional(SyncPlanContext? context) => context?.ColumnDefaults.Count;

                            public static bool Pattern(SyncPlanContext context) => context is { LiveDependentCheck: null };

                            public static SyncPlanContext Written() => new SyncPlanContext { ImportWarnings = [] };

                            public static string Named() => nameof(SyncPlanContext.ImportWarnings);

                            public static int Other(SchemaImportResult live) => live.ColumnDefaults.Count;
                        }
                        """,
                        "ImportWarnings",
                        "ColumnDefaults",
                        "LiveDependentCheck"
                    ),
                ]
            ),
        ];
}
