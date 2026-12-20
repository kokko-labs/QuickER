using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 顧客の別の表への 1 対 1 の子 <c>customer_profiles</c>（一意な外部キー・ON DELETE CASCADE・グラフ保存の子）のシナリオ。リモート面で
/// 組むので 5 つの実装先（直結の 3 つとリモートの 2 つ）で流れる
/// </summary>
/// <remarks>
/// <para>
/// 1 対 1 の主の側のナビゲーション <c>CustomerProfile</c> を、名前付きクエリの Include（単一・一覧・子から親への親参照・集約の印）で
/// 読み、グラフ保存で付ける（外部キーを書く・書かない）・中の列を変える・外す・付け替える・顧客ごと消す。子の型が親と別なので、
/// 自己参照の 1 対 1（<c>self-reference-*</c>）と違って、子の表の SQL・子の主キー・子の型の追跡を通る。
/// </para>
/// <para>
/// 一意な外部キーが 1 対 1 を保つので、子を持つ顧客へ 2 つ目の子を付ける保存と、子を持つ顧客へ別の顧客の子を付け替える保存は、
/// どの実装先も一意制約で断る（インメモリも一意制約は検査する）。子を読まずに顧客を消す保存と <c>DeleteAsync</c> は DB の
/// ON DELETE CASCADE が子を消し、インメモリは子を残す（受け入れた手の差 <see cref="ParityDeviation.ParentDeleteWithChildren"/>）ので、
/// 列の最後に置く。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>顧客 1〜5 とプロフィールの種まき（1・2・5 がプロフィールを持ち、3・4 は持たない）</summary>
    private static ParityOp[] OneToOneSeeds =>
        [
            new SeedOp(new CustomerRow(1, "Ann")),
            new SeedOp(new CustomerRow(2, "Bob", "vip")),
            new SeedOp(new CustomerRow(3, "Cid")),
            new SeedOp(new CustomerRow(4, "Dee")),
            new SeedOp(new CustomerRow(5, "Eve")),
            new SeedOp(new CustomerProfileRow(501, 1, "tea", Tier: 2)),
            new SeedOp(new CustomerProfileRow(502, 2, "jazz")),
            new SeedOp(new CustomerProfileRow(505, 5, "chess", Tier: 1)),
        ];

    private const string OneToOneCustomer1 =
        "customers/1 name=Ann note=null code='K1' referrer=null";
    private const string OneToOneCustomer2 =
        "customers/2 name=Bob note='vip' code='K2' referrer=null";
    private const string OneToOneCustomer3 =
        "customers/3 name=Cid note=null code='K3' referrer=null";
    private const string OneToOneCustomer4 =
        "customers/4 name=Dee note=null code='K4' referrer=null";
    private const string OneToOneCustomer5 =
        "customers/5 name=Eve note=null code='K5' referrer=null";
    private const string Profile501 = "customer_profiles/501 customer=1 bio='tea' tier=2";
    private const string Profile502 = "customer_profiles/502 customer=2 bio='jazz' tier=null";
    private const string Profile505 = "customer_profiles/505 customer=5 bio='chess' tier=1";

    private static IEnumerable<ParityScenario> OneToOneScenarios()
    {
        // 名前付きクエリの Include：顧客 1 件と一覧の 1 対 1 の子（子の無い顧客・無い顧客を含む）・子から親への親参照・集約の印
        yield return new(
            "one-to-one-include-profile-single-list-parent-and-graph",
            OneToOneSeeds,
            [
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithProfile, 1),
                ParityExpect.Outcome(
                    "one-to-one-single-with-profile",
                    $"{OneToOneCustomer1} profile=[{Profile501} up=none]"
                ),
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithProfile, 3),
                ParityExpect.Outcome(
                    "one-to-one-single-without-profile",
                    $"{OneToOneCustomer3} profile=none"
                ),
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithProfile, 99),
                ParityExpect.Outcome("one-to-one-single-missing", "null"),
                OneToOneOps.Read(ParityOneToOneRead.CustomersWithProfile, 2),
                ParityExpect.Outcome(
                    "one-to-one-list-with-profile",
                    "rows=["
                        + $"{OneToOneCustomer2} profile=[{Profile502} up=none] | "
                        + $"{OneToOneCustomer3} profile=none | "
                        + $"{OneToOneCustomer4} profile=none | "
                        + $"{OneToOneCustomer5} profile=[{Profile505} up=none]]"
                ),
                OneToOneOps.Read(ParityOneToOneRead.ProfilesWithCustomer, 502),
                ParityExpect.Outcome(
                    "one-to-one-profiles-with-parent",
                    "rows=["
                        + $"{Profile502} parent=[{OneToOneCustomer2} back=none] | "
                        + $"{Profile505} parent=[{OneToOneCustomer5} back=none]]"
                ),
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithGraph, 1),
                ParityExpect.Outcome(
                    "one-to-one-include-graph-reads-profile",
                    $"{OneToOneCustomer1} profile=[{Profile501} up=none]"
                ),
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithGraph, 4),
                ParityExpect.Outcome(
                    "one-to-one-include-graph-without-profile",
                    $"{OneToOneCustomer4} profile=none"
                ),
            ]
        );

        // グラフ保存：新しい子を付ける（外部キーを書く・書かずに親のキーで埋めさせる）→ 中の列を変える → 外す
        yield return new(
            "one-to-one-graph-save-attach-edit-remove",
            OneToOneSeeds,
            [
                OneToOneOps.Save(ParityOneToOneSave.AttachNew, 3, 503, "new"),
                ParityExpect.Outcome(
                    "one-to-one-attach-new",
                    "rows=1 profile=customer_profiles/503(Unchanged)"
                ),
                ParityExpect.StateRow(
                    "one-to-one-attach-new-state",
                    "customer_profiles/503",
                    "customer=3",
                    "bio='new'",
                    "tier=null"
                ),
                OneToOneOps.Save(ParityOneToOneSave.Edit, 1, bio: "coffee"),
                ParityExpect.Outcome(
                    "one-to-one-edit",
                    "rows=1 profile=customer_profiles/501(Unchanged)"
                ),
                ParityExpect.StateRow(
                    "one-to-one-edit-state",
                    "customer_profiles/501",
                    "customer=1",
                    "bio='coffee'",
                    "tier=2"
                ),
                OneToOneOps.Save(ParityOneToOneSave.Remove, 2),
                ParityExpect.Outcome(
                    "one-to-one-remove",
                    "rows=1 profile=customer_profiles/502(Removed)"
                ),
                ParityExpect.StateKeys(
                    "one-to-one-remove-state",
                    "customers/1",
                    "customers/2",
                    "customers/3",
                    "customers/4",
                    "customers/5",
                    "customer_profiles/501",
                    "customer_profiles/503",
                    "customer_profiles/505"
                ),
            ]
        );

        // 新しい子の外部キーを書かずに付ける：整合の検査が親のキーで埋める（直結の 3 つの実装先だけ）
        yield return new(
            "one-to-one-graph-save-attach-new-unset-key",
            OneToOneSeeds,
            [
                OneToOneOps.Save(ParityOneToOneSave.AttachNewUnsetKey, 4, 504, "unset"),
                ParityExpect.Outcome(
                    "one-to-one-attach-new-unset-key",
                    "rows=1 profile=customer_profiles/504(Unchanged)"
                ),
                ParityExpect.StateRow(
                    "one-to-one-attach-new-unset-key-state",
                    "customer_profiles/504",
                    "customer=4",
                    "bio='unset'"
                ),
                OneToOneOps.Save(ParityOneToOneSave.AttachNewUnsetKey, 1, 507, "unset"),
                ParityExpect.Outcome(
                    "one-to-one-attach-new-unset-key-second-is-refused",
                    ParityStep.StoreRejected
                ),
            ]
        );

        // 付け替え：子を持つ顧客へ 2 つ目の子は一意制約で断る → 外してから付け直す → 別の顧客の子を子の無い顧客へ動かす →
        // 子を持つ顧客へ動かすのは一意制約で断る
        yield return new(
            "one-to-one-graph-save-replace-and-move",
            OneToOneSeeds,
            [
                OneToOneOps.Save(ParityOneToOneSave.AttachNew, 1, 506, "second"),
                ParityExpect.Outcome(
                    "one-to-one-second-profile-is-refused",
                    ParityStep.StoreRejected
                ),
                ParityExpect.StateRow(
                    "one-to-one-second-profile-keeps-first",
                    "customer_profiles/501",
                    "customer=1",
                    "bio='tea'"
                ),
                OneToOneOps.Save(ParityOneToOneSave.Remove, 1),
                ParityExpect.Outcome(
                    "one-to-one-replace-remove",
                    "rows=1 profile=customer_profiles/501(Removed)"
                ),
                OneToOneOps.Save(ParityOneToOneSave.AttachNew, 1, 506, "second"),
                ParityExpect.Outcome(
                    "one-to-one-replace-attach",
                    "rows=1 profile=customer_profiles/506(Unchanged)"
                ),
                OneToOneOps.Save(ParityOneToOneSave.Move, 3, 502),
                ParityExpect.Outcome(
                    "one-to-one-move-to-customer-without-profile",
                    "rows=1 profile=customer_profiles/502(Unchanged)"
                ),
                ParityExpect.StateRow(
                    "one-to-one-move-state",
                    "customer_profiles/502",
                    "customer=3",
                    "bio='jazz'"
                ),
                OneToOneOps.Read(ParityOneToOneRead.CustomerWithProfile, 2),
                ParityExpect.Outcome(
                    "one-to-one-moved-from-customer-has-none",
                    $"{OneToOneCustomer2} profile=none"
                ),
                OneToOneOps.Save(ParityOneToOneSave.Move, 1, 502),
                ParityExpect.Outcome(
                    "one-to-one-move-to-customer-with-profile-is-refused",
                    ParityStep.StoreRejected
                ),
                ParityExpect.StateKeys(
                    "one-to-one-replace-and-move-state",
                    "customers/1",
                    "customers/2",
                    "customers/3",
                    "customers/4",
                    "customers/5",
                    "customer_profiles/502",
                    "customer_profiles/505",
                    "customer_profiles/506"
                ),
                ParityExpect.StateRow(
                    "one-to-one-refused-move-keeps-customer",
                    "customer_profiles/502",
                    "customer=3"
                ),
            ]
        );

        // 顧客ごと消す：子を読んだグラフ保存の削除はカスケードで子も消す → 子を読まないグラフ保存の削除と DeleteAsync は DB の
        // ON DELETE CASCADE が子を消す（インメモリは子を残す＝受け入れた手の差なので列の最後）
        yield return new(
            "one-to-one-cascade-delete-of-customer",
            OneToOneSeeds,
            [
                OneToOneOps.Save(ParityOneToOneSave.DeleteRootWithProfile, 1),
                ParityExpect.Outcome(
                    "one-to-one-delete-root-with-profile",
                    "rows=2 profile=customer_profiles/501(Unchanged)"
                ),
                ParityExpect.StateKeys(
                    "one-to-one-delete-root-with-profile-state",
                    "customers/2",
                    "customers/3",
                    "customers/4",
                    "customers/5",
                    "customer_profiles/502",
                    "customer_profiles/505"
                ),
                new DeviatingOp(
                    OneToOneOps.Save(ParityOneToOneSave.DeleteRootWithoutProfile, 2),
                    ParityDeviation.ParentDeleteWithChildren
                ),
                ParityExpect.Outcome(
                    "one-to-one-delete-root-without-profile",
                    "rows=1 profile=none"
                ),
                new DeviatingOp(
                    new DeleteOp("customers", 5),
                    ParityDeviation.ParentDeleteWithChildren
                ),
                ParityExpect.Outcome(
                    "one-to-one-delete-async-customer-with-profile",
                    "deleted=True"
                ),
                ParityExpect.StateKeys(
                    "one-to-one-cascade-delete-state",
                    "customers/3",
                    "customers/4"
                ),
            ]
        );
    }
}
