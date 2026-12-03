using System.Collections.Generic;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列の群（世界 × 対象 × 行の出どころ）と、判定役の最初の行</summary>
/// <remarks>
/// <para>
/// 世界は 3 つ：3 階層（<c>QueryFixture.g.cs</c> の customers → orders → order_lines。対象は注文と明細）・版つき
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
    /// <summary>注文の表</summary>
    public const string Orders = "orders";

    /// <summary>明細の表</summary>
    public const string Lines = "order_lines";

    /// <summary>ノートの表</summary>
    public const string Notes = "gadget_notes";

    /// <summary>プロフィールの表</summary>
    public const string Profiles = "customer_profiles";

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
            () =>
                new GeneratedQueryFixture.EditModelOpQueryWorld(lineTarget: false, newTarget: false)
        ),
        new(
            "order-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: false,
            QueryLayout(targetTable: Orders, newTarget: true),
            () =>
                new GeneratedQueryFixture.EditModelOpQueryWorld(lineTarget: false, newTarget: true)
        ),
        new(
            "line-saved",
            EmTargetKind.Element,
            NewOrigin: false,
            HasParentMove: true,
            QueryLayout(targetTable: Lines, newTarget: false),
            () =>
                new GeneratedQueryFixture.EditModelOpQueryWorld(lineTarget: true, newTarget: false)
        ),
        new(
            "line-new",
            EmTargetKind.Element,
            NewOrigin: true,
            HasParentMove: true,
            QueryLayout(targetTable: Lines, newTarget: true),
            () => new GeneratedQueryFixture.EditModelOpQueryWorld(lineTarget: true, newTarget: true)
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
    ];

    /// <summary>3 階層の世界の最初の行（顧客 1・注文 100〔明細 1000・1001〕と 101）</summary>
    private static EmLayout QueryLayout(string targetTable, bool newTarget)
    {
        var customer = EmLayout.IdOf("customers", 1);
        var order = EmLayout.IdOf(Orders, 100);
        var rows = new List<EmSeedRow>
        {
            new(customer, "customers", 1, null, EmRowKind.Root, "s1", Stored: true),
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

        var target = newTarget
            ? EmLayout.IdOf(targetTable, NewKey)
            : EmLayout.IdOf(targetTable, targetTable == Orders ? 100 : 1000);
        return new EmLayout(rows, target, targetTable, [Orders, Lines]);
    }

    /// <summary>版つきの世界の最初の行（ガジェット 1・ノート 10 と 11）</summary>
    private static EmLayout NoteLayout(bool newTarget)
    {
        var gadget = EmLayout.IdOf("gadgets", 1);
        var rows = new List<EmSeedRow>
        {
            new(gadget, "gadgets", 1, null, EmRowKind.Root, "s1", Stored: true),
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
        var customer = EmLayout.IdOf("customers", 1);
        var key = newTarget ? NewKey : 10;
        var rows = new List<EmSeedRow>
        {
            new(customer, "customers", 1, null, EmRowKind.Root, "s1", Stored: true),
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
