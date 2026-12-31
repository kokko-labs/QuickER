using System.Collections.Generic;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列の群（世界 × 対象 × 行の出どころ）と、判定役の最初の行</summary>
/// <remarks>
/// <para>
/// 世界は 3 つ：3 階層（<c>QueryFixture.g.cs</c> の customers → orders → order_lines。対象は注文・明細と根の顧客と、根のコレクション
/// の要素の顧客＝Mapper のコレクションの組み立てと受け入れで扱う）・版つき
/// （<c>ConcurrencyFixture.g.cs</c> の gadgets → gadget_notes。インメモリのストアが版を照合する）・単一の子
/// （<c>InMemoryFixture.g.cs</c> の customers → customer_profiles）。どれもインメモリの Repository で保存する。
/// </para>
/// <para>
/// 保存済みの対象は最初からストアにある行（キー 100・1000・10）、新しい対象は段 1 の前に画面へ足した行（キー 900・値 n900）。
/// 置き換えの新しい行はキー 901 から（値 f901…）、編集の値は e1・e2…、最初の行の値は s とキー。注文のメモは一意制約を持つので、
/// どの値も行の間で重ならない。
/// </para>
/// </remarks>
internal static class EditModelOpGroups
{
    /// <summary>顧客の表（3 階層の世界と単一の子の世界の根）</summary>
    public const string Customers = "customers";

    /// <summary>ガジェットの表（版つきの世界の根）</summary>
    public const string Gadgets = "gadgets";

    /// <summary>注文の表</summary>
    public const string Orders = "orders";

    /// <summary>明細の表</summary>
    public const string Lines = "order_lines";

    /// <summary>ノートの表</summary>
    public const string Notes = "gadget_notes";

    /// <summary>プロフィールの表</summary>
    public const string Profiles = "customer_profiles";

    /// <summary>根のコレクション（判定役の画面の一覧。店の表でない）</summary>
    public const string CustomerList = "customer-list";

    /// <summary>新しい対象のキー</summary>
    public const int NewKey = 900;

    /// <summary>群（次元表の水準の順）</summary>
    public static IReadOnlyList<EmGroup> All { get; } =
    [
        new(
            "order-saved",
            EmTargetKind.Element,
            NewOrigin: false,
            HasParentMove: false,
            QueryLayout(targetTable: Orders, newTarget: false),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(Orders, newTarget: false)
        )
        {
            HasUnpromotedColumn = true,

            // 削除を保存して去った要素の戻し・コレクションにある要素の戻しの断り・同じ位置への置き直し・
            // 組み立て直しの前の変換できない入力
            RequiredRunIds =
            [
                "order-saved/MR/none/AcceptSaved/Target",
                "order-saved/RS/none/AcceptSaved/None",
                "order-saved/RT/none/AcceptSaved/None",
                "order-saved/AR/none/AcceptSaved/None",
                "order-saved/RM,AR/none/AcceptSaved/None",
                "order-saved/IT/none/AcceptSaved/None",
                "order-saved/RM,IT/none/AcceptSaved/None",
                "order-saved/none/F-UC/AcceptSaved/None",
            ],
        },
        new(
            "order-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: false,
            QueryLayout(targetTable: Orders, newTarget: true),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(Orders, newTarget: true)
        )
        {
            HasUnpromotedColumn = true,

            // 捨てる行として去った要素の戻しと、その MarkAdded
            RequiredRunIds =
            [
                "order-new/MR/none/AcceptSaved/Target",
                "order-new/MR/none/AcceptSaved/Target,MT",
            ],
        },
        new(
            "line-saved",
            EmTargetKind.Element,
            NewOrigin: false,
            HasParentMove: true,
            QueryLayout(targetTable: Lines, newTarget: false),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(Lines, newTarget: false)
        ),
        new(
            "line-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: true,
            QueryLayout(targetTable: Lines, newTarget: true),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(Lines, newTarget: true)
        ),
        new(
            "note-saved",
            EmTargetKind.Element,
            NewOrigin: false,
            HasParentMove: false,
            NoteLayout(newTarget: false),
            () => new GeneratedConcurrencyFixture.EditModelOpNoteWorld(newTarget: false)
        ),
        new(
            "note-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: false,
            NoteLayout(newTarget: true),
            () => new GeneratedConcurrencyFixture.EditModelOpNoteWorld(newTarget: true)
        ),
        new(
            "profile-saved",
            EmTargetKind.Single,
            NewOrigin: false,
            HasParentMove: false,
            ProfileLayout(newTarget: false),
            () => new GeneratedInMemoryFixture.EditModelOpProfileWorld(newTarget: false)
        ),
        new(
            "profile-new",
            EmTargetKind.Single,
            NewOrigin: true,
            HasParentMove: false,
            ProfileLayout(newTarget: true),
            () => new GeneratedInMemoryFixture.EditModelOpProfileWorld(newTarget: true)
        ),
        new(
            "root-saved",
            EmTargetKind.Root,
            NewOrigin: false,
            HasParentMove: false,
            QueryLayout(targetTable: Customers, newTarget: false),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(Customers, newTarget: false)
        )
        {
            // 削除の印の根の下で追跡中の注文を、削除を保存して受け入れる・フックが削除を飛ばして受け入れる
            RequiredRunIds =
            [
                "root-saved/RC,MR/none/AcceptSaved/None",
                "root-saved/RC,MR/none/AcceptSavedSkippingDeletes/None",
            ],
        },
        new(
            "customer-collection-saved",
            EmTargetKind.Element,
            NewOrigin: false,
            HasParentMove: false,
            CustomerListLayout(newTarget: false),
            () => new GeneratedQueryFixture.EditModelOpCustomerListWorld(newTarget: false)
        )
        {
            HasDescendantMoves = true,
            IsRootCollection = true,

            // 削除を保存した顧客を戻した部分木の 2 回目の保存：印の注文を MarkAdded せずに・MarkAdded して・印の注文の下に印の明細・
            // 印の無い子孫だけ、と戻した子の取り外し
            RequiredRunIds =
            [
                "customer-collection-saved/MC,RM/none/AcceptSaved/Target",
                "customer-collection-saved/MC,RM/none/AcceptSaved/Target,MA",
                "customer-collection-saved/MS,RM/none/AcceptSaved/Target,MA",
                "customer-collection-saved/RM/none/AcceptSaved/Target",
                "customer-collection-saved/RM/none/AcceptSaved/Target,RC",
            ],
        },
        new(
            "customer-collection-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: false,
            CustomerListLayout(newTarget: true),
            () => new GeneratedQueryFixture.EditModelOpCustomerListWorld(newTarget: true)
        )
        {
            HasDescendantMoves = true,
            IsRootCollection = true,

            // 組み立ての後に外した・印を付けた新しい顧客が、ほかの顧客だけの保存の受け入れで決着しない（自分の保存の受け入れまで待つ）
            RequiredRunIds =
            [
                "customer-collection-new/none/A-RM/AcceptSavedInTwoSaves/None",
                "customer-collection-new/none/A-MR/AcceptSavedInTwoSaves/None",
            ],
        },
    ];

    /// <summary>
    /// 3 階層の世界を根のコレクションで読んだ最初の行（一覧の顧客 1・注文 100〔明細 1000・1001〕と 101、子の無い顧客 2。対象は顧客 1 で、
    /// 子孫への手は注文 100 と明細 1000 に当たる。新しい対象の群は、保存していない顧客 900・注文 900・明細 900 を足して対象にする）
    /// </summary>
    private static EmLayout CustomerListLayout(bool newTarget)
    {
        var list = EmLayout.IdOf(CustomerList, 0);
        var customer = EmLayout.IdOf(Customers, 1);
        var order = EmLayout.IdOf(Orders, 100);
        var line = EmLayout.IdOf(Lines, 1000);
        var rows = new List<EmSeedRow>
        {
            new(list, CustomerList, 0, null, EmRowKind.List, "", Stored: false),
            new(customer, Customers, 1, list, EmRowKind.Element, "s1", Stored: true),
            new(
                EmLayout.IdOf(Customers, 2),
                Customers,
                2,
                list,
                EmRowKind.Element,
                "s2",
                Stored: true
            ),
            new(order, Orders, 100, customer, EmRowKind.Element, "s100", Stored: true),
            new(
                EmLayout.IdOf(Orders, 101),
                Orders,
                101,
                customer,
                EmRowKind.Element,
                "s101",
                Stored: true
            ),
            new(line, Lines, 1000, order, EmRowKind.Element, "s1000", Stored: true),
            new(
                EmLayout.IdOf(Lines, 1001),
                Lines,
                1001,
                order,
                EmRowKind.Element,
                "s1001",
                Stored: true
            ),
        };

        if (newTarget)
        {
            customer = EmLayout.IdOf(Customers, NewKey);
            order = EmLayout.IdOf(Orders, NewKey);
            line = EmLayout.IdOf(Lines, NewKey);
            rows.Add(
                new(customer, Customers, NewKey, list, EmRowKind.Element, "n900", Stored: false)
            );
            rows.Add(
                new(order, Orders, NewKey, customer, EmRowKind.Element, "n900", Stored: false)
            );
            rows.Add(new(line, Lines, NewKey, order, EmRowKind.Element, "n900", Stored: false));
        }

        return new EmLayout(
            rows,
            customer,
            Customers,
            [Customers, Orders, Lines],
            ChildId: order,
            GrandchildId: line,
            ParentComparedTable: Lines
        );
    }

    /// <summary>3 階層の世界の最初の行（顧客 1・注文 100〔明細 1000・1001〕と 101）</summary>
    private static EmLayout QueryLayout(string targetTable, bool newTarget)
    {
        var customer = EmLayout.IdOf(Customers, 1);
        var order = EmLayout.IdOf(Orders, 100);
        var rows = new List<EmSeedRow>
        {
            new(customer, Customers, 1, null, EmRowKind.Root, "s1", Stored: true),
            new(order, Orders, 100, customer, EmRowKind.Element, "s100", Stored: true),
            new(
                EmLayout.IdOf(Orders, 101),
                Orders,
                101,
                customer,
                EmRowKind.Element,
                "s101",
                Stored: true
            ),
            new(
                EmLayout.IdOf(Lines, 1000),
                Lines,
                1000,
                order,
                EmRowKind.Element,
                "s1000",
                Stored: true
            ),
            new(
                EmLayout.IdOf(Lines, 1001),
                Lines,
                1001,
                order,
                EmRowKind.Element,
                "s1001",
                Stored: true
            ),
        };

        if (newTarget)
        {
            rows.Add(
                new(
                    EmLayout.IdOf(targetTable, NewKey),
                    targetTable,
                    NewKey,
                    targetTable == Orders ? customer : order,
                    EmRowKind.Element,
                    "n900",
                    Stored: false
                )
            );
        }

        var target =
            newTarget ? EmLayout.IdOf(targetTable, NewKey)
            : targetTable == Customers ? customer
            : EmLayout.IdOf(targetTable, targetTable == Orders ? 100 : 1000);

        // 根が対象の群は根の行も店と比べ（根の削除・編集が店に出る）、根の注文 100 を外す手の子を持つ
        return new EmLayout(
            rows,
            target,
            targetTable,
            targetTable == Customers ? [Customers, Orders, Lines] : [Orders, Lines],
            ChildId: targetTable == Customers ? order : null,
            ParentComparedTable: Lines,
            MoveParentIds: targetTable == Lines ? [order, EmLayout.IdOf(Orders, 101)] : null
        );
    }

    /// <summary>版つきの世界の最初の行（ガジェット 1・ノート 10 と 11）</summary>
    private static EmLayout NoteLayout(bool newTarget)
    {
        var gadget = EmLayout.IdOf(Gadgets, 1);
        var rows = new List<EmSeedRow>
        {
            new(gadget, Gadgets, 1, null, EmRowKind.Root, "s1", Stored: true),
            new(
                EmLayout.IdOf(Notes, 10),
                Notes,
                10,
                gadget,
                EmRowKind.Element,
                "s10",
                Stored: true
            ),
            new(
                EmLayout.IdOf(Notes, 11),
                Notes,
                11,
                gadget,
                EmRowKind.Element,
                "s11",
                Stored: true
            ),
        };

        if (newTarget)
        {
            rows.Add(
                new(
                    EmLayout.IdOf(Notes, NewKey),
                    Notes,
                    NewKey,
                    gadget,
                    EmRowKind.Element,
                    "n900",
                    Stored: false
                )
            );
        }

        return new EmLayout(rows, EmLayout.IdOf(Notes, newTarget ? NewKey : 10), Notes, [Notes]);
    }

    /// <summary>単一の子の世界の最初の行（顧客 1・プロフィール 10。新しい対象の群はプロフィールを持たない顧客に 900 を付ける）</summary>
    private static EmLayout ProfileLayout(bool newTarget)
    {
        var customer = EmLayout.IdOf(Customers, 1);
        var key = newTarget ? NewKey : 10;
        var rows = new List<EmSeedRow>
        {
            new(customer, Customers, 1, null, EmRowKind.Root, "s1", Stored: true),
            new(
                EmLayout.IdOf(Profiles, key),
                Profiles,
                key,
                customer,
                EmRowKind.Single,
                newTarget ? "n900" : "s10",
                Stored: !newTarget
            ),
        };

        return new EmLayout(rows, EmLayout.IdOf(Profiles, key), Profiles, [Profiles]);
    }
}
