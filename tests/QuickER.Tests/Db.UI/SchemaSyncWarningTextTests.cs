using System.Globalization;
using System.Reflection;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI;

/// <summary>同期計画の警告が、種別ごとに実行確認の文言へ整形されることを検証するテストクラス</summary>
/// <remarks>
/// 実行確認の文言化（<c>SchemaSyncDialogViewModel.Describe</c>）は未知の種別を例外にする。
/// <see cref="SyncPlanWarningKind"/> へ種別を足して文言化を忘れると、その警告を出す同期の実行確認が例外で開けなくなる
/// （そもそも計画がその警告を出す形を作るテストが無いと気づけない）ので、全種別を反射で列挙して確かめる。
/// </remarks>
public class SchemaSyncWarningTextTests
{
    /// <summary>警告の文言化（private static）を呼ぶ</summary>
    private static string Describe(SyncPlanWarningKind kind, SyncPlanWarning warning) =>
        Describe(kind, warning, new SqlServerProvider().GetSyncCapabilities(null));

    /// <summary>警告の文言化（private static）を、方言のケーパビリティを指定して呼ぶ</summary>
    private static string Describe(
        SyncPlanWarningKind kind,
        SyncPlanWarning warning,
        SyncDialectCapabilities capabilities
    )
    {
        var method = typeof(SchemaSyncDialogViewModel).GetMethod(
            "Describe",
            BindingFlags.NonPublic | BindingFlags.Static
        );
        method
            .Should()
            .NotBeNull("the warning text is built by SchemaSyncDialogViewModel.Describe");

        return (string)
            method!.Invoke(null, [kind, new List<SyncPlanWarning> { warning }, capabilities])!;
    }

    /// <summary>
    /// すべての警告種別に確認の文言があり、中立の言語では英語だけで、保存するファイルへ書いてもコメントの外へ出ない
    /// </summary>
    /// <remarks>
    /// 名前には改行として読まれる文字を全部入れる。保存するファイル（<see cref="SyncScriptFile"/>）の先頭のコメントは、
    /// どの行も <c>--</c> で始まり、行を分ける文字を行の中に残さない。
    /// </remarks>
    [Fact(
        DisplayName = "同期計画の警告: すべての種別が確認の文言へ整形され、保存するファイルのコメントに英語で収まる"
    )]
    public void EveryWarningKind_HasConfirmText()
    {
        foreach (var kind in Enum.GetValues<SyncPlanWarningKind>())
        {
            var text = Describe(kind, new SyncPlanWarning(kind, "orders", "detail"));

            text.Should().NotBeNullOrWhiteSpace($"{kind} needs confirm text");

            var english = DescribeInEnglish(
                kind,
                new SyncPlanWarning(
                    kind,
                    "orders\r\nDROP TABLE a;\rGO",
                    "x\nGO\u0085GO\u2028GO\u2029GO"
                )
            );
            english.Should().NotMatchRegex(CjkText.Pattern, $"{kind} is written in English");

            var header = SyncScriptFile
                .Compose(
                    new SyncScriptFileContent
                    {
                        Script = "SELECT 1;",
                        DatabaseType = "SQL Server",
                        DatabaseName = "shop\r\nGO\rGO\u0085GO\u2028GO",
                        TableSchema = "sales\r\nGO\rGO\u0085GO\u2028GO",
                        ManualRunNotes = new() { Comments = [], SetupStatement = null },
                        ContainsDestructiveChanges = false,
                        Warnings = english,
                    }
                )
                .Split("\r\n\r\n")[0];

            header.Split("\r\n").Should().OnlyContain(line => line.StartsWith("--"), $"{kind}");
            header
                .Replace("\r\n", string.Empty)
                .Should()
                .NotContainAny("\r", "\n", "\u0085", "\u2028", "\u2029");
        }
    }

    /// <summary>
    /// 初めから選ばない理由と必ず断られる理由の全部に、材料（制約の名前・相手の表・列と型）を名指しする文があり、中立の言語では英語だけで書く
    /// </summary>
    [Fact(
        DisplayName = "DB が受け付けない変更: 理由の全種類が、名前と列を名指しする文になり、英語にほかの言語が混ざらない"
    )]
    public void EveryRefusalReason_HasText()
    {
        var item = new SchemaDiffItem { TableName = "orders", Description = "the change" };
        IReadOnlyList<SelectionHoldColumn> columns =
        [
            new("orders", "customer_ref", "type_a"),
            new("customers", "id", "type_b"),
        ];

        foreach (var reason in Enum.GetValues<SelectionHoldReason>())
        {
            var hasColumns =
                reason
                is SelectionHoldReason.TypesRefused
                    or SelectionHoldReason.RowsMayBeRefused
                    or SelectionHoldReason.ChildColumnNotNullable;
            var held = new SchemaDiffItem { TableName = "orders" };
            HoldsProperty.SetValue(
                held,
                new List<SelectionHold>
                {
                    new()
                    {
                        Reason = reason,
                        ConstraintName = "held_name",
                        HolderTable = hasColumns ? string.Empty : "holders",
                        HolderName = hasColumns ? string.Empty : "held_name",
                        Columns = hasColumns ? columns : [],
                        WaitsFor = [item],
                    },
                }
            );
            CheckText(
                $"{reason}",
                () =>
                    (string)
                        new SelectionHoldTextConverter().Convert(
                            held,
                            typeof(string),
                            null,
                            CultureInfo.InvariantCulture
                        ),
                hasColumns ? ["orders.customer_ref"] : ["held_name", "holders"]
            );
        }

        foreach (var reason in Enum.GetValues<RefusedChangeReason>())
        {
            var hasColumns =
                reason
                is RefusedChangeReason.TypesRefused
                    or RefusedChangeReason.ChildColumnNotNullable
                    or RefusedChangeReason.ComputedColumnInPrimaryKey
                    or RefusedChangeReason.ColumnHeldByForeignKey;
            var hasHolder = !hasColumns || reason == RefusedChangeReason.ColumnHeldByForeignKey;
            var refused = new RefusedChange
            {
                Reason = reason,
                Item = item,
                ConstraintName = "held_name",
                HolderTable = hasHolder ? "holders" : string.Empty,
                HolderName = hasHolder ? "held_name" : string.Empty,
                Columns = hasColumns ? columns : [],
            };
            CheckText(
                $"{reason}",
                () => DescribeStops([new StoppingChange(item, [refused], [item])]),
                [
                    .. hasHolder ? ["held_name", "holders"] : Array.Empty<string>(),
                    .. hasColumns ? ["orders.customer_ref"] : Array.Empty<string>(),
                ]
            );
        }

        static void CheckText(string reason, Func<string> compose, string[] names)
        {
            compose().Should().ContainAll([.. names, "the change"], reason);
            InEnglish(compose)
                .Should()
                .ContainAll([.. names, "the change"], reason)
                .And.NotMatchRegex(CjkText.Pattern, reason);
        }
    }

    private static readonly PropertyInfo HoldsProperty = typeof(SchemaDiffItem).GetProperty(
        nameof(SchemaDiffItem.Holds)
    )!;

    /// <summary>止まる変更の段落（内部の型の関数）を呼ぶ</summary>
    private static string DescribeStops(IReadOnlyList<StoppingChange> changes) =>
        (string)
            typeof(SchemaSyncDialogViewModel)
                .Assembly.GetType("QuickER.Db.UI.ChangeRefusalText", throwOnError: true)!
                .GetMethod("Stops")!
                .Invoke(null, [changes, true, (Func<SchemaDiffItem, string>)(i => i.Description)])!;

    /// <summary>UI の言語を中立（英語）にして警告を文言化する</summary>
    private static string DescribeInEnglish(SyncPlanWarningKind kind, SyncPlanWarning warning) =>
        InEnglish(() => Describe(kind, warning));

    /// <summary>UI の言語を中立（英語）にして組み立てる</summary>
    private static string InEnglish(Func<string> compose)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        try
        {
            return compose();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// SET NULL の外部キーの NOT NULL の子の列は、作れない方言（計画から外す）と作れる方言（親の削除・更新で失敗する）で
    /// 文言を出し分ける。選ぶのはケーパビリティの宣言で、方言名ではない
    /// </summary>
    [Theory(
        DisplayName = "同期計画の警告: SET NULL の NOT NULL の子の列は、作れるかの宣言で文言を出し分ける"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public void SetNullOnNotNullColumn_TextFollowsCapability(bool requiresNullable)
    {
        var capabilities = TestDialectCapabilities.Neutral with
        {
            SetNullRequiresNullableChildColumn = requiresNullable,
        };
        var warning = new SyncPlanWarning(
            SyncPlanWarningKind.SetNullOnNotNullColumn,
            "orders",
            "FK_orders_customer (customer_id)"
        );

        Describe(SyncPlanWarningKind.SetNullOnNotNullColumn, warning, capabilities)
            .Should()
            .Be(
                string.Format(
                    requiresNullable
                        ? DbStrings.SchemaSync_ExecuteConfirmSetNullOnNotNullColumnExcluded
                        : DbStrings.SchemaSync_ExecuteConfirmSetNullOnNotNullColumn,
                    "  • orders / FK_orders_customer (customer_id)"
                )
            );
    }

    /// <summary>選んでいない変更に依存して外した項目は、表と「対象 (足りないもの)」を箇条書きで名指しする</summary>
    [Fact(
        DisplayName = "同期計画の警告: 選んでいない変更に依存して外した項目を表と対象で名指しする"
    )]
    public void SelectedItemRequiresUnselected_ListsTableAndDetail()
    {
        var text = Describe(
            SyncPlanWarningKind.SelectedItemRequiresUnselectedItem,
            new SyncPlanWarning(
                SyncPlanWarningKind.SelectedItemRequiresUnselectedItem,
                "orders",
                "FK_orders_customer (orders.customer_ref)"
            )
        );

        text.Should()
            .Be(
                string.Format(
                    DbStrings.SchemaSync_ExecuteConfirmSelectedItemRequiresUnselected,
                    "  • orders / FK_orders_customer (orders.customer_ref)"
                )
            );
    }
}
