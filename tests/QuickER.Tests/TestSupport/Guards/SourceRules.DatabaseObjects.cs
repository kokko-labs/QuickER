using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の表：データベースにだけある物の一覧（画面に出すためだけの情報）と、同期の計画の入力の境界</summary>
internal static partial class SourceRules
{
    /// <summary>計画の入力（<c>SyncPlanContext</c>）の項目を読む所を数える規則の Id</summary>
    public const string SyncPlanContextReadersId = "sync-plan-context-readers";

    /// <summary>一覧の型と、一覧を持つメンバーの名前</summary>
    private static readonly HashSet<string> DatabaseObjectIdentifiers = new(StringComparer.Ordinal)
    {
        "DatabaseObject",
        "DatabaseObjectKind",
        "DatabaseObjects",
        "TableDatabaseObjects",
        "SchemaTableObjects",
        "SchemaDatabaseObjects",
        "DatabaseObjectCollector",
    };

    /// <summary>方言のプロジェクトの、クラスの名前の前置き</summary>
    private static readonly string[] DialectClassPrefixes =
    [
        "SqlServer",
        "PostgreSql",
        "MySql",
        "Oracle",
        "Sqlite",
    ];

    private static IEnumerable<SourceRule> DatabaseObjectBoundary() =>
        [
            // 一覧は「画面で見せるための情報」で、計画が読む事実（SyncPlanContext の項目）とは境界を分ける。差分・計画・DDL・生成が
            // 一覧を読むと、読めなかった取込（一覧が null）と物の無い DB で同期や DDL の結果が割れる。読んでよいのは、一覧を作る所
            // （取込・読み取り・組み立て・結果の型）だけ。新しいファイルも自動で範囲に入る
            SourceRule.Forbid(
                "database-objects-not-read",
                "データベースにだけある物の一覧は画面に出すためだけの情報で、差分・同期の計画・DDL の生成・コードの生成は読まない",
                DatabaseObjectConsumers(),
                GuardFinder.Tokens(token =>
                    token.IsKind(SyntaxKind.IdentifierToken)
                    && DatabaseObjectIdentifiers.Contains(token.ValueText)
                        ? token.ValueText
                        : null
                )
            ) with
            {
                // 差分・計画・DDL・方言の同期スクリプト・C# 生成のファイルが範囲に入っていること
                MinimumFiles = 200,
                Witness = new(
                    SourceScope.Files("src", "src/QuickER.Provider/IDatabaseProvider.cs"),
                    [
                        new(
                            "src/QuickER.Provider/IDatabaseProvider.cs",
                            "SchemaTableObjects",
                            1,
                            "取込の結果の項目（走査が空振りしていないことの確認）"
                        ),
                        new(
                            "src/QuickER.Provider/IDatabaseProvider.cs",
                            "DatabaseObjects",
                            1,
                            "取込の結果の項目（走査が空振りしていないことの確認）"
                        ),
                    ]
                ),
            },
            // 計画の入力の項目は、計画のどこかの規則が読む事実だけにする。項目ごとに読む所を宣言し、件数まで照合する。項目を足して読む所を
            // 宣言しないと、照合の行 sync-plan-context-members-declared が赤になる（画面に出すだけの情報が計画の入力へ入り込むのを止める）
            SourceRule.Require(
                SyncPlanContextReadersId,
                "同期の計画の入力（SyncPlanContext）の項目は、読む規則を宣言したものだけにする",
                SrcProjectsWhere(
                    "計画の入力を読む QuickER.Provider* だけを見る",
                    name => name.StartsWith("QuickER.Provider", StringComparison.Ordinal)
                ),
                GuardFinder.Symbols(SyncPlanContextReads.Describe),
                new(
                    "src/QuickER.Provider/Sync/Assessment/AssessmentRules.DefaultsOnColumnTypeKindChange.cs",
                    "ColumnDefaults",
                    2,
                    "既定値のある列の型の種類の変更を警告する"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/AssessmentRules.SetDefaultOnNotNullColumns.cs",
                    "ColumnDefaults",
                    1,
                    "SET DEFAULT の外部キーの子の列に既定値があるか"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/AssessmentRules.TableRebuildsDroppingColumnAttributes.cs",
                    "TableCreateSql",
                    2,
                    "再構築で失われる属性の検出の材料"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/Refusals.cs",
                    "ForeignKeyBindings",
                    1,
                    "残す外部キーが結び付いた親のキー"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/Refusals.cs",
                    "ColumnByteLengths",
                    1,
                    "外部キーを張ったまま列を伸ばせるか"
                ),
                new(
                    "src/QuickER.Provider/Sync/Assessment/RefusedChanges.cs",
                    "UnmodeledConstraintNames",
                    1,
                    "必ず断られる変更：DB にある制約の名前との重なり"
                ),
                new(
                    "src/QuickER.Provider/Sync/State/PlanFacts.cs",
                    "VirtualGeneratedColumns",
                    1,
                    "主キーへ入れられない生成列（MySQL の仮想の生成列）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                    "ImportWarnings",
                    1,
                    "取込が捨てた物のある表を作り直さない（種別で絞る）"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/PlanSelection.cs",
                    "RebuildBlockers",
                    2,
                    "QuickER の接続では作り直せない表"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.AddColumnsRefusedByTableTypes.cs",
                    "ColumnTypeRestrictions",
                    1,
                    "足す列の型を限る表"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesBlockedByUnmodeledConstraints.cs",
                    "UnmodeledConstraints",
                    1,
                    "図に入らない制約に断られる変更"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesBlockedByUnmodeledConstraints.cs",
                    "ColumnByteLengths",
                    1,
                    "図に入らない外部キーを張ったまま列を伸ばせるか"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesBreakingLiveDependents.cs",
                    "LiveDependentCheck",
                    1,
                    "ビュー・トリガー・索引を壊す変更"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesRewritingUnreadableColumns.cs",
                    "ColumnRewriteCheck",
                    1,
                    "書き直すと壊れる列の定義"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ChangesShiftingPositionalDependents.cs",
                    "LiveDependentCheck",
                    1,
                    "列を位置で読む物が別の列を指す変更"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/SelectionRules.ForeignKeysToUncheckableParentKeys.cs",
                    "UncheckableParentKeys",
                    1,
                    "検査できない親のキーへの外部キー"
                ),
                new(
                    "src/QuickER.Provider/Sync/Selection/ConstraintNameHolders.cs",
                    "UnmodeledConstraintNames",
                    1,
                    "DB にある制約の名前との重なり"
                ),
                new(
                    "src/QuickER.Provider/Sync/State/LiveSchema.cs",
                    "LiveEntities",
                    1,
                    "DB の今の図の土台"
                ),
                new(
                    "src/QuickER.Provider/Sync/State/LiveSchema.cs",
                    "LiveRelationships",
                    1,
                    "DB の今の外部キー"
                ),
                new(
                    "src/QuickER.Provider/Sync/State/LiveSchema.cs",
                    "UnmodeledConstraintNames",
                    1,
                    "DB の主キーの今の名前（同期は主キーをこの名前のまま付け直す）"
                ),
                new(
                    "src/QuickER.Provider/Sync/TableRebuilds/TableRebuildSynthesis.cs",
                    "AuxiliaryObjects",
                    1,
                    "再構築で作り直すインデックス・トリガー"
                ),
                new(
                    "src/QuickER.Provider/Sync/TableRebuilds/TableRebuildSynthesis.cs",
                    "ImportWarnings",
                    1,
                    "取込が捨てた物のある表を作り直さない（種別で絞る）"
                )
            ),
        ];

    /// <summary>一覧を作る所を除いた、Provider と C# 生成の全部のファイル</summary>
    private static SourceScope DatabaseObjectConsumers()
    {
        var scope = SourceScope
            .Under("src")
            .Within("QuickER.Provider")
            .Within("QuickER.CodeGen.CSharp/")
            .Except("QuickER.Provider/IDatabaseProvider.cs", "取込の結果が一覧を持つ")
            .Except("QuickER.Provider/SchemaTableObjects.cs", "一覧の型と、図の Id へ直す関数")
            .Except("QuickER.Provider/DatabaseObjectCollector.cs", "一覧の組み立て");

        return DialectClassPrefixes.Aggregate(
            scope,
            (current, dialect) =>
                current
                    .Except(
                        $"QuickER.Provider.{dialect}/{dialect}SchemaImporter.cs",
                        "取込が一覧を結果へ入れる"
                    )
                    .Except(
                        $"QuickER.Provider.{dialect}/{dialect}DatabaseObjectReader.cs",
                        "一覧の読み取り"
                    )
        );
    }
}
