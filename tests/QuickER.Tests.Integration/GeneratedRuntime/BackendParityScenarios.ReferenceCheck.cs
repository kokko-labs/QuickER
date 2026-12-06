using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 参照の照会（<c>CheckReferencesAsync</c>）のシナリオ。リモート面で呼ぶので 5 つの実装先（直結の 3 つとリモートの 2 つ）で流れる
/// </summary>
/// <remarks>
/// <para>
/// 図の外部キーの照会（参照アクションごとの削除の動作・代替キーへの外部キー・自己参照で自分の行を数えない）と、複合の外部キー
/// <c>FK_depot_visits_depots</c> の全列一致と NULL の守り（親の値に NULL があれば照会しない・NULL を持つ子を数えない）と、
/// 拡張点のフックの参照が図の参照の後ろに制約名と削除の動作 null で並ぶことを、実装先をまたいで同じ戻り値で比べる。
/// </para>
/// <para>
/// NULL の守りを外すと、インメモリは C# の <c>null == null</c> で、QuickER 版は NULL の補償（<c>IS NULL</c>）で、EF Core は
/// EF Core の NULL の意味論で、親の値に NULL のある拠点に NULL の子を数える（行 <c>depot-null-site-*</c> が赤になる）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>顧客の参照の照会の種まき（顧客 1 は注文・紹介・連絡先の 5 本の外部キーから参照される。顧客 5 は自分を紹介者にする）</summary>
    private static ParityOp[] ReferenceCheckCustomerSeeds =>
        [
            new SeedOp(new CustomerRow(1, "A")),
            new SeedOp(new CustomerRow(2, "B", Referrer: 1)),
            new SeedOp(new CustomerRow(3, "C")),
            new SeedOp(new CustomerRow(4, "D")),
            new SeedOp(new CustomerRow(5, "E", Referrer: 5)),
            new SeedOp(new OrderRow(100, 1, 10m)),
            new SeedOp(
                new ContactRow(200, "x", 2, Watcher: 1, Backup: 1, Fallback: 1, CustomerCode: "K1")
            ),
        ];

    /// <summary>
    /// 複合の外部キーの種まき（拠点 1 は全列が一致する訪問 11 を持つ・拠点 2 は site が NULL・拠点 3 は country だけが一致する
    /// 訪問 13 を持ち、訪問 13 は拠点 4 の子・訪問 12 は site が NULL・訪問 14 は site だけが拠点 3 と一致する）
    /// </summary>
    private static ParityOp[] ReferenceCheckDepotSeeds =>
        [
            new SeedOp(new DepotRow(1, "JP", 10)),
            new SeedOp(new DepotRow(2, "JP")),
            new SeedOp(new DepotRow(3, "US", 20)),
            new SeedOp(new DepotRow(4, "US", 21)),
            new SeedOp(new DepotVisitRow(11, "JP", 10)),
            new SeedOp(new DepotVisitRow(12, "JP")),
            new SeedOp(new DepotVisitRow(13, "US", 21)),
            new SeedOp(new DepotVisitRow(14, null, 20)),
        ];

    /// <summary>顧客を参照する図の外部キーの参照（照会の戻り値の 1 行）</summary>
    private const string OrdersRef =
        "FK_orders_customers:orders:(CustomerId)->(CustomerId):Cascade";
    private const string ReferrerRef =
        "FK_customers_referrer:customers:(ReferrerId)->(CustomerId):NoAction";
    private const string OwnerRef = "FK_contacts_owner:contacts:(OwnerId)->(CustomerId):NoAction";
    private const string WatcherRef =
        "FK_contacts_watcher:contacts:(WatcherId)->(CustomerId):NoAction";
    private const string BackupRef = "FK_contacts_backup:contacts:(BackupId)->(CustomerId):SetNull";
    private const string FallbackRef =
        "FK_contacts_fallback:contacts:(FallbackId)->(CustomerId):SetDefault";
    private const string CustomerCodeRef =
        "FK_contacts_customer_code:contacts:(CustomerCode)->(Code):NoAction";

    /// <summary>拠点を参照する複合の外部キーの参照</summary>
    private const string DepotVisitRef =
        "FK_depot_visits_depots:depot_visits:(VisitCountry,VisitSite)->(DepotCountry,DepotSite):NoAction";

    /// <summary>社員を参照する自己参照の外部キーの参照と、拡張点のフックの参照（制約名・削除の動作が null）</summary>
    private const string ManagerRef = "FK_employees_manager:employees:(ManagerId)->(Id):NoAction";
    private const string MentorRef = "FK_employees_mentor:employees:(MentorId)->(Id):NoAction";
    private const string SuccessorRef =
        "FK_employees_successor:employees:(SuccessorId)->(Id):NoAction";
    private const string HookRef = "(null):payroll:()->(Id):(null):kept for payroll";

    /// <summary>参照の並びの戻り値</summary>
    private static string Refs(params string[] references) =>
        $"refs=[{string.Join(" | ", references)}]";

    private static IEnumerable<ParityScenario> ReferenceCheckScenarios()
    {
        // 図の外部キー：参照アクション（CASCADE・NO ACTION・SET NULL・SET DEFAULT）・代替キーへの外部キー・自己参照。
        // 参照は図の外部キーの順に並ぶ。自分を紹介者にする顧客 5 は自分の行を数えない。保存していない顧客 6 は値（code）で照会する
        yield return new(
            "reference-check-customer-foreign-keys",
            ReferenceCheckCustomerSeeds,
            [
                new CheckReferencesOp(new CustomerRow(1, "A")),
                ParityExpect.Outcome(
                    "customer-referenced-by-every-action",
                    Refs(
                        OrdersRef,
                        ReferrerRef,
                        WatcherRef,
                        BackupRef,
                        FallbackRef,
                        CustomerCodeRef
                    )
                ),
                new CheckReferencesOp(new CustomerRow(2, "B")),
                ParityExpect.Outcome("customer-referenced-by-required-owner", Refs(OwnerRef)),
                new CheckReferencesOp(new CustomerRow(3, "C")),
                ParityExpect.Outcome("customer-not-referenced", Refs()),
                new CheckReferencesOp(new CustomerRow(5, "E")),
                ParityExpect.Outcome("customer-own-row-not-counted", Refs()),
                new CheckReferencesOp(new CustomerRow(6, "F", Code: "K1"), Stored: false),
                ParityExpect.Outcome("unsaved-customer-checked-by-values", Refs(CustomerCodeRef)),
                new CheckReferencesOp(new CustomerRow(9, "Z")),
                ParityExpect.Outcome("customer-missing", "missing"),
                ParityExpect.StateRows("customer-check-changes-nothing", 7),
            ]
        );

        // 複合の外部キー：全列が一致する子だけを数え（拠点 3 は country だけ・site だけが一致する子を持つ）、親の値に NULL があれば
        // 照会しない（拠点 2 と保存していない拠点 98 は、site が NULL の訪問 12 を数えない）
        yield return new(
            "reference-check-composite-foreign-key",
            ReferenceCheckDepotSeeds,
            [
                new CheckReferencesOp(new DepotRow(1, "JP", 10)),
                ParityExpect.Outcome("depot-every-column-matches", Refs(DepotVisitRef)),
                new CheckReferencesOp(new DepotRow(2, "JP")),
                ParityExpect.Outcome("depot-null-site-stored", Refs()),
                new CheckReferencesOp(new DepotRow(3, "US", 20)),
                ParityExpect.Outcome("depot-partial-match-not-counted", Refs()),
                new CheckReferencesOp(new DepotRow(4, "US", 21)),
                ParityExpect.Outcome("depot-other-parent-of-partial-match", Refs(DepotVisitRef)),
                new CheckReferencesOp(new DepotRow(99, "JP", 10), Stored: false),
                ParityExpect.Outcome("unsaved-depot-checked-by-values", Refs(DepotVisitRef)),
                new CheckReferencesOp(new DepotRow(98, "JP"), Stored: false),
                ParityExpect.Outcome("depot-null-site-unsaved", Refs()),
                ParityExpect.StateRows("depot-check-changes-nothing", 8),
            ]
        );

        // 自己参照の 3 本の外部キーと拡張点のフック（名前が Keeper の社員に、図の参照の後ろへ制約名と削除の動作が null の参照。
        // 自分を上司にする社員 9 は自分の行を数えず、フックの参照だけを返す）
        yield return new(
            "reference-check-self-reference-and-hook",
            [
                .. EmployeeSeeds,
                new SeedOp(new EmployeeRow(7, EmployeeReferenceHookNames.Keeper)),
                new SeedOp(new EmployeeRow(8, "Fay", Manager: 7, Mentor: 7)),
                new SeedOp(new EmployeeRow(9, EmployeeReferenceHookNames.Keeper, Manager: 9)),
            ],
            [
                new CheckReferencesOp(new EmployeeRow(1, "Boss")),
                ParityExpect.Outcome(
                    "employee-manager-and-successor",
                    Refs(ManagerRef, SuccessorRef)
                ),
                new CheckReferencesOp(new EmployeeRow(2, "Ann")),
                ParityExpect.Outcome(
                    "employee-every-self-reference",
                    Refs(ManagerRef, MentorRef, SuccessorRef)
                ),
                new CheckReferencesOp(new EmployeeRow(6, "Eve")),
                ParityExpect.Outcome("employee-not-referenced", Refs()),
                new CheckReferencesOp(new EmployeeRow(7, EmployeeReferenceHookNames.Keeper)),
                ParityExpect.Outcome(
                    "employee-hook-after-diagram-references",
                    Refs(ManagerRef, MentorRef, HookRef)
                ),
                new CheckReferencesOp(new EmployeeRow(9, EmployeeReferenceHookNames.Keeper)),
                ParityExpect.Outcome("employee-own-row-not-counted-hook-only", Refs(HookRef)),
                new CheckReferencesOp(
                    new EmployeeRow(10, EmployeeReferenceHookNames.Keeper),
                    Stored: false
                ),
                ParityExpect.Outcome("unsaved-employee-hook-only", Refs(HookRef)),
                ParityExpect.StateRows("employee-check-changes-nothing", 9),
            ]
        );
    }
}

/// <summary>フックが参照を返す社員の名前（正本は生成フィクスチャの手書きの部分）</summary>
internal static class EmployeeReferenceHookNames
{
    /// <summary>名前が この値の社員に、フックが参照を返す</summary>
    public const string Keeper = QuickER
        .Tests
        .GeneratedBackendParityFixture
        .EmployeeReferenceHook
        .KeeperName;
}
