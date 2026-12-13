using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>
/// C# リバースが図だけの印（論理の制約の印 IsLogical・グラフ保存の対象にしない印＝子の側のナビゲーションの cascade の false・
/// 同期の対象にしない印＝エンティティクラスの [ExcludedFromSync]）を
/// 読む規則の行（手書きの C# のソース。src/QuickER.CodeReverse.CSharp の CSharpReverseParser）
/// </summary>
/// <remarks>
/// 印として読むのは <c>true</c>／<c>false</c> のリテラルだけで、引数の足りない属性とリテラルでない式は印の無い形
/// （グラフ保存が辿る・DB に作る）として読む。リテラルでない式の行はこの読み方を固定する
/// （印を付けない向きは、読めない式を本物の制約・辿るリレーションとして扱い、図の側で印を付け直せる）。
/// </remarks>
internal static partial class FormatRuleRows
{
    private static IEnumerable<ScenarioRow<FormatRule>> CSharpDiagramOnlyFlagRules() =>
        [
            CSharpRule(
                    "csharp-rule-graph-save-cascade-false-on-child-navigation-is-excluded",
                    "子の側のナビゲーション（isParentReference が false）の cascade が false なら、グラフ保存の対象にしないリレーションとして読む"
                )
                .Text(FlagNavigationSource(childNavigation: "true, false, false"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("GraphSaveExcluded customers->orders#0")
                        .None("LogicalRelationship *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-cascade-false-child-side-alone-is-excluded",
                    "親参照の側のナビゲーションが無くても、子の側の cascade の false だけで印を読む"
                )
                .Text(
                    FlagNavigationSource(
                        childNavigation: "true, false, false",
                        parentReference: null
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("GraphSaveExcluded customers->orders#0");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-cascade-false-one-to-one-is-excluded",
                    "1 対 1 の子の側のナビゲーション（isCollection も false）の cascade の false も印として読む"
                )
                .Text(FlagNavigationSource(childNavigation: "false, false, false"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("RelationshipType customers->orders#0 = OneToOne")
                        .Single("GraphSaveExcluded customers->orders#0");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-cascade-true-is-not-excluded",
                    "子の側の cascade が true なら印を持たない（親参照の側の cascade の false は印に数えない）"
                )
                .Text(FlagNavigationSource(childNavigation: "true, true, false"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1).None("GraphSaveExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-parent-reference-side-alone-is-not-excluded",
                    "親参照の側のナビゲーション（cascade はいつも false）だけのリレーションは印を持たない"
                )
                .Text(FlagNavigationSource(childNavigation: null))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1).None("GraphSaveExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-non-literal-cascade-is-not-excluded",
                    "子の側の cascade がリテラルでない式（!true）なら読めないので、印の無いリレーション（グラフ保存が辿る）として読む"
                )
                .Text(FlagNavigationSource(childNavigation: "true, !true, false"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1).None("GraphSaveExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-graph-save-five-arguments-is-not-excluded",
                    "cascade と isParentReference を省いた 5 引数の属性（旧形式）は印の無いリレーションとして読む"
                )
                .Text(FlagNavigationSource(childNavigation: "true", parentReference: "false"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1).None("GraphSaveExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-on-both-navigations-is-logical",
                    "両側のナビゲーションの IsLogical = true は論理のリレーションとして読む（グラフ保存の印とは独立）"
                )
                .Text(
                    FlagNavigationSource(
                        childExtra: ", IsLogical = true",
                        parentExtra: ", IsLogical = true"
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("LogicalRelationship customers->orders#0")
                        .None("GraphSaveExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-on-parent-reference-only-is-logical",
                    "片側（親参照の側）だけの IsLogical = true も論理のリレーションとして読む"
                )
                .Text(FlagNavigationSource(parentExtra: ", IsLogical = true"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("LogicalRelationship customers->orders#0");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-on-child-only-is-logical",
                    "片側（子の側）だけの IsLogical = true も論理のリレーションとして読む"
                )
                .Text(FlagNavigationSource(childExtra: ", IsLogical = true"))
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1)
                        .Single("LogicalRelationship customers->orders#0");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-false-or-non-literal-is-not-logical",
                    "IsLogical = false とリテラルでない式（!false）は論理の印として読まない（DB に作るリレーション）"
                )
                .Text(
                    FlagNavigationSource(
                        childExtra: ", IsLogical = false",
                        parentExtra: ", IsLogical = !false"
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("Relationship *", 1).None("LogicalRelationship *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-unique-next-to-real-unique",
                    "[UniqueConstraint] の IsLogical = true は論理の一意制約として読み、隣の本物の一意制約は論理にしない"
                )
                .Text(
                    FlagNavigationSource(
                        orderUniques: """
                        [UniqueConstraint("CustomerId", Name = "UQ_orders_customer", IsLogical = true)]
                        [UniqueConstraint("OrderId", "CustomerId", Name = "UQ_orders_pair")]
                        """
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("UniqueSet *", 2)
                        .Count("LogicalUnique *", 1)
                        .Single("LogicalUnique orders(customer_id)");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-logical-unique-false-or-non-literal-is-not-logical",
                    "[UniqueConstraint] の IsLogical = false とリテラルでない式（!false）は論理の印として読まない"
                )
                .Text(
                    FlagNavigationSource(
                        orderUniques: """
                        [UniqueConstraint("CustomerId", Name = "UQ_orders_customer", IsLogical = false)]
                        [UniqueConstraint("OrderId", "CustomerId", Name = "UQ_orders_pair", IsLogical = !false)]
                        """
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("UniqueSet *", 2).None("LogicalUnique *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-sync-exclusion-class-attribute-is-read",
                    "エンティティクラスの [ExcludedFromSync] は、その表の同期の対象にしない印として読む（ほかの表には付けない）"
                )
                .Text(FlagNavigationSource(orderUniques: "[ExcludedFromSync]"))
                .Expect(e =>
                {
                    e.Imported.Count("SyncExcluded *", 1).Single("SyncExcluded orders");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-sync-exclusion-qualified-attribute-name-is-read",
                    "名前空間で修飾した綴り・Attribute を付けた綴り（[QuickER.Runtime.ExcludedFromSyncAttribute]）も同じ印として読む"
                )
                .Text(
                    FlagNavigationSource(
                        orderUniques: "[QuickER.Runtime.ExcludedFromSyncAttribute]"
                    )
                )
                .Expect(e =>
                {
                    e.Imported.Count("SyncExcluded *", 1).Single("SyncExcluded orders");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-sync-exclusion-absent-attribute-is-not-excluded",
                    "[ExcludedFromSync] の無いクラスは印を持たない（同期の対象の表として読む）"
                )
                .Text(FlagNavigationSource())
                .Expect(e =>
                {
                    e.Imported.None("SyncExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-sync-exclusion-property-attribute-is-not-read",
                    "プロパティに付けた [ExcludedFromSync] は表の印として読まない（読むのはクラスに付けたリテラルの属性だけ）"
                )
                .Text(
                    FlagNavigationSource()
                        .Replace(
                            "[Column(\"order_id\")]",
                            "[ExcludedFromSync]\n    [Column(\"order_id\")]",
                            StringComparison.Ordinal
                        )
                )
                .Expect(e =>
                {
                    e.Imported.None("SyncExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
            CSharpRule(
                    "csharp-rule-sync-exclusion-other-partial-declaration-is-not-read",
                    "[Table] の無い別の partial の宣言に付けた [ExcludedFromSync] は読まない（[Table] のある宣言の属性だけから読む）"
                )
                .Text(
                    FlagNavigationSource()
                        + "\n\n[ExcludedFromSync]\npublic partial class OrderEntity\n{\n}\n"
                )
                .Expect(e =>
                {
                    e.Imported.None("SyncExcluded *");
                    e.ImportedResult.Add(NoWarnings());
                }),
        ];

    /// <summary>
    /// customers と orders の外部キー 1 本のソース。子の側（customers が持つ orders への）と親参照の側（orders が持つ customers への）の
    /// ナビゲーションの、5 つ目からの位置引数と名前付き引数を受ける（null の側はナビゲーションを書かない）
    /// </summary>
    /// <param name="childNavigation">子の側の isCollection・cascade・isParentReference</param>
    /// <param name="childExtra">子の側の名前付き引数（先頭のカンマを含む）</param>
    /// <param name="parentReference">親参照の側の isCollection・cascade・isParentReference</param>
    /// <param name="parentExtra">親参照の側の名前付き引数（先頭のカンマを含む）</param>
    /// <param name="orderUniques">orders のクラスに付ける [UniqueConstraint] の行</param>
    private static string FlagNavigationSource(
        string? childNavigation = "true, true, false",
        string childExtra = "",
        string? parentReference = "false, false, true",
        string parentExtra = "",
        string orderUniques = ""
    )
    {
        var childProperty = childNavigation is null
            ? string.Empty
            : $$"""
                    [NavigationReference("customers", "customer_id", "orders", "customer_id", {{childNavigation}}{{childExtra}})]
                    public ICollection<OrderEntity> Orders { get; set; }
                """;
        var parentProperty = parentReference is null
            ? string.Empty
            : $$"""
                    [NavigationReference("customers", "customer_id", "orders", "customer_id", {{parentReference}}{{parentExtra}})]
                    public CustomerEntity Customer { get; set; }
                """;

        return $$"""
            using System.Collections.Generic;

            namespace Sample;

            [Table("customers")]
            public partial class CustomerEntity
            {
                [Key]
                [Column("customer_id")]
                [DbColumnMeta("int32")]
                public int CustomerId { get; set; }

            {{childProperty}}
            }

            [Table("orders")]
            {{orderUniques}}
            public partial class OrderEntity
            {
                [Key]
                [Column("order_id")]
                [DbColumnMeta("int32")]
                public int OrderId { get; set; }

                [Column("customer_id")]
                [DbColumnMeta("int32")]
                public int CustomerId { get; set; }

            {{parentProperty}}
            }
            """;
    }
}
