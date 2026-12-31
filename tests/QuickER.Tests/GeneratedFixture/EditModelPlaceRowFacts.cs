using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>行の状態を決める 5 つの控えの組 1 つと、その組の行の見え方</summary>
/// <param name="Stored">店の行（<c>Exists</c>＝ある・<c>NotYet</c>＝まだ無い・<c>Deleted</c>＝保存が消した・<c>Lost</c>＝上の行と一緒に消えた）</param>
/// <param name="Deletes">消す印があるか</param>
/// <param name="Edited">変えた印があるか</param>
/// <param name="SetAside">一覧から外してある印があるか</param>
/// <param name="Moved">店での親と違う親の下に居る印があるか</param>
/// <param name="State">この組の行の <c>RowState</c></param>
/// <param name="Saved">次の保存が店のこの行へすること（挿入・更新・削除・なし・断る）</param>
/// <param name="Root">保存する根</param>
/// <param name="Row">組を見る行</param>
/// <param name="Steps">最初の行の並びから、この組を作る手</param>
internal sealed record PlRowFact(
    string Stored,
    bool Deletes,
    bool Edited,
    bool SetAside,
    bool Moved,
    string State,
    string Saved,
    string Root,
    string Row,
    IReadOnlyList<PlStep> Steps
)
{
    /// <summary>組の名前（例：<c>Exists+Deletes+SetAside</c>）</summary>
    public string Id =>
        PlRowFacts.IdOf(Stored, Deletes: Deletes, Edited: Edited, SetAside: SetAside, Moved: Moved);
}

/// <summary><c>ApplyToEditModel</c> で行へ読み込む Entity</summary>
internal enum PlLoad
{
    /// <summary>同じキーの、変更なしの行</summary>
    Same,

    /// <summary>別のキーの、変更なしの行</summary>
    Other,

    /// <summary>同じキーの、新しい行（<c>Added</c>）</summary>
    New,
}

/// <summary>行の側の口を呼んだ後の組（どの欄も、組の短い名前）</summary>
/// <param name="From">呼ぶ前の組</param>
/// <param name="Edit">値を変えた後</param>
/// <param name="MarkRemoved"><c>MarkRemoved()</c> の後</param>
/// <param name="MarkAdded"><c>MarkAdded()</c> の後（<c>RowState = Added</c> も同じ）</param>
/// <param name="MarkUnchanged"><c>MarkUnchanged()</c> の後（<c>RowState = Unchanged</c> も同じ）</param>
/// <param name="AssignUpdated"><c>RowState = Updated</c> の後</param>
/// <param name="Accept">行自身の <c>AcceptChanges()</c> の後（<see cref="PlRowFacts.Refused"/>＝保存に出していない削除なので断る）</param>
/// <param name="Load">同じキーの変更なしの Entity を <c>ApplyToEditModel</c> で読み込んだ後（<see cref="PlRowFacts.Refused"/>＝断る）</param>
/// <param name="LoadOther">別のキーの変更なしの Entity を読み込んだ後</param>
/// <param name="LoadNew">同じキーの <c>Added</c> の Entity を読み込んだ後</param>
internal sealed record PlRowHands(
    string From,
    string Edit,
    string MarkRemoved,
    string MarkAdded,
    string MarkUnchanged,
    string AssignUpdated,
    string Accept,
    string Load,
    string LoadOther,
    string LoadNew
)
{
    /// <summary>読み込む Entity ごとの、読み込んだ後の組</summary>
    public IReadOnlyList<(PlLoad Load, string To)> Loads =>
        [(PlLoad.Same, Load), (PlLoad.Other, LoadOther), (PlLoad.New, LoadNew)];

    /// <summary>口ごとの、当てる手と、呼んだ後の組（読み込みは手の語彙に無いので、<see cref="Loads"/> を別に見る）</summary>
    public IReadOnlyList<(PlOp Hand, string To)> Answers =>
        [
            (PlOp.Edit, Edit),
            (PlOp.MarkRemoved, MarkRemoved),
            (PlOp.MarkAdded, MarkAdded),
            (PlOp.AssignAdded, MarkAdded),
            (PlOp.MarkUnchanged, MarkUnchanged),
            (PlOp.AssignUnchanged, MarkUnchanged),
            (PlOp.AssignUpdated, AssignUpdated),
            (PlOp.AcceptRowChanges, Accept),
            (PlOp.AcceptRowChangesOnly, Accept),
        ];
}

/// <summary>行の状態を決める控え（店の行 4 × 消す印 2 × 変えた印 2 × 外してある印 2 × 違う親の下に居る印 2）の 64 通りの表</summary>
/// <remarks>
/// <para>
/// 41 通り（<see cref="All"/>）は公開の操作だけで作れ、残りの 23 通り（<see cref="Unreachable"/>）は作れない。答え（<see cref="PlRowFact.State"/> と
/// <see cref="PlRowFact.Saved"/>）は手で書く。製品の計算は使わない。
/// </para>
/// <para>
/// 控えは製品の非公開の <c>_row</c> を反射で読む。控えか水準を足すと、答えの無い組として赤になる。作れないと言った組は、居場所の列と
/// 操作の列の全部の行で、受け入れのたびに確かめる（<see cref="EditModelStoredRow.Of"/>）。
/// </para>
/// </remarks>
internal static class PlRowFacts
{
    /// <summary>答え：例外で断り、行も店も変わらない</summary>
    public const string Refused = "断る";

    /// <summary>店にある注文（親の一覧に居る）</summary>
    private const string Order = "o100";

    /// <summary>保存していない注文</summary>
    private const string Added = "o900";

    /// <summary>一覧に見えたまま、それだけを根として保存する顧客</summary>
    private const string Alone = "c4";

    /// <summary>注文の居る一覧</summary>
    private const string Orders = "o:c1";

    /// <summary>違う親の一覧</summary>
    private const string Others = "o:c2";

    /// <summary><see cref="Alone"/> の注文</summary>
    private const string Below = "o400";

    /// <summary>新しい注文を足す手</summary>
    private static readonly PlStep[] New =
    [
        new(PlOp.NewRow, Row: Added, Parent: "c1"),
        new(PlOp.Add, Orders, Added),
    ];

    /// <summary>新しい注文を足して保存用に組み立て、受け入れずに置く手</summary>
    private static readonly PlStep[] NewBuilt = [.. New, new(PlOp.Save)];

    /// <summary>読み込んだ注文の削除を受け入れずに置き、<c>MarkAdded</c> で同じキーの挿入に替えて、また受け入れずに置く手（読み込んだときの値を覚えたまま、店の行はまだ無いと言う行になる）</summary>
    private static readonly PlStep[] StoredAgainBuilt =
    [
        Mark(Order),
        new(PlOp.SaveRow, Row: Order),
        new(PlOp.MarkAdded, Row: Order),
        new(PlOp.Save),
    ];

    /// <summary>顧客 1 つの削除を、その顧客だけの保存で済ませる手（根の一覧には見えたまま残る）</summary>
    private static readonly PlStep[] DeletedAlone =
    [
        new(PlOp.MarkRemoved, Row: Alone),
        new(PlOp.Save),
        new(PlOp.AcceptSaved),
    ];

    /// <summary><see cref="StoredAgainBuilt"/> の注文を、違う親の下へ移す手（外部キーは直さない）</summary>
    private static readonly PlStep[] MovedAgainBuilt = [.. StoredAgainBuilt, .. Move()];

    /// <summary>保存していない顧客</summary>
    private const string NewAbove = "c9";

    /// <summary><see cref="StoredAgainBuilt"/> の注文を、保存していない顧客の下へ移し、その顧客を捨てる手</summary>
    private static readonly PlStep[] DiscardedAbove =
    [
        .. StoredAgainBuilt,
        new(PlOp.NewRow, Row: NewAbove),
        Put(PlIds.Roots, NewAbove),
        Out(Orders, Order),
        Put(PlIds.ChildList('o', NewAbove), Order),
        Mark(NewAbove),
    ];

    /// <summary>表</summary>
    public static IReadOnlyList<PlRowFact> All { get; } =
    [
        // 店に行がある
        Stored("Exists", "", "Unchanged", "なし"),
        Stored("Exists", "E", "Updated", "更新", Edit(Order)),
        Stored("Exists", "D", "Removed", "削除", Mark(Order)),
        Stored("Exists", "DE", "Removed", "削除", Edit(Order), Mark(Order)),
        Stored("Exists", "S", "Removed", "削除", Out(Orders, Order)),
        Stored("Exists", "ES", "Removed", "削除", Edit(Order), Out(Orders, Order)),
        Stored("Exists", "DS", "Removed", "削除", Mark(Order), Out(Orders, Order)),
        Stored("Exists", "DES", "Removed", "削除", Edit(Order), Mark(Order), Out(Orders, Order)),
        // 同じく、店での親と違う親の下に居る。外部キーを直していないので、書く保存は断られる。消す行は、どの親の下からでも消える
        Stored("Exists", "M", "Updated", Refused, [.. Move()]),
        Stored("Exists", "EM", "Updated", Refused, [Edit(Order), .. Move()]),
        Stored("Exists", "DM", "Removed", "削除", [.. Move(), Mark(Order)]),
        Stored("Exists", "DEM", "Removed", "削除", [Edit(Order), .. Move(), Mark(Order)]),
        Stored("Exists", "SM", "Removed", "削除", [.. Move(), Out(Others, Order)]),
        Stored("Exists", "ESM", "Removed", "削除", [Edit(Order), .. Move(), Out(Others, Order)]),
        Stored("Exists", "DSM", "Removed", "削除", [.. Move(), Mark(Order), Out(Others, Order)]),
        Stored(
            "Exists",
            "DESM",
            "Removed",
            "削除",
            [Edit(Order), .. Move(), Mark(Order), Out(Others, Order)]
        ),
        // 店にまだ行が無い。印があれば捨てる行で、保存に出ない（E は、保存が書いた後・受け入れの前に戻した行なので、もう一度の挿入になって断られる）
        NotYet("", "Added", "挿入", New),
        NotYet(
            "E",
            "Added",
            Refused,
            [.. NewBuilt, Out(Orders, Added), Edit(Added), new(PlOp.Add, Orders, Added)]
        ),
        NotYet("D", "Removed", "なし", [.. New, Mark(Added)]),
        NotYet("DE", "Removed", "なし", [.. New, Mark(Added), Edit(Added)]),
        NotYet("S", "Removed", "なし", [.. NewBuilt, Out(Orders, Added)]),
        NotYet("ES", "Removed", "なし", [.. NewBuilt, Out(Orders, Added), Edit(Added)]),
        Fact(
            "NotYet",
            "DS",
            "Removed",
            "なし",
            PlIds.Roots,
            Order,
            [.. StoredAgainBuilt, Mark(Order), Out(Orders, Order)]
        ),
        NotYet(
            "DES",
            "Removed",
            "なし",
            [.. NewBuilt, Mark(Added), Edit(Added), Out(Orders, Added)]
        ),
        // 同じく、読み込んだときの親を覚えたまま、違う親の下に居る
        Again("M", "Added", Refused),
        Again("EM", "Added", Refused, Out(Others, Order), Edit(Order), Put(Others, Order)),
        Again("DM", "Removed", "なし", Mark(Order)),
        Again("DEM", "Removed", "なし", Mark(Order), Edit(Order)),
        Again("SM", "Removed", "なし", Out(Others, Order)),
        Again("ESM", "Removed", "なし", Out(Others, Order), Edit(Order)),
        Again("DSM", "Removed", "なし", Mark(Order), Out(Others, Order)),
        Again("DESM", "Removed", "なし", Mark(Order), Edit(Order), Out(Others, Order)),
        // 保存が行を消した。どこにも戻していない間は、値を変えても言い切っても、この組のまま（MarkAdded のほかは何もしない）
        Fact("Deleted", "", "Removed", "なし", Alone, Alone, DeletedAlone),
        // 上の行の削除と一緒に店から消え、上の行はまだ戻っていない
        Lost(""),
        Lost("E", Edit(Below)),
        Lost("D", Mark(Below)),
        Lost("DE", Edit(Below), Mark(Below)),
        // 捨てた新しい行の下の、まだ店に無い行も同じ。読み込んだときの親を覚えていれば、違う親の下に居る印が付く
        Abandoned("M"),
        Abandoned("EM", Edit(Order)),
        Abandoned("DM", Mark(Order)),
        Abandoned("DEM", Edit(Order), Mark(Order)),
    ];

    /// <summary>どの操作でも作れない組の名前と理由</summary>
    public static IReadOnlyDictionary<string, string> Unreachable { get; } =
        (
            from stored in new[] { "Deleted", "Lost" }
            from marks in new[] { "", "D", "E", "DE", "S", "DS", "ES", "DES" }
            from moved in new[] { "", "M" }
            where stored == "Deleted" ? marks + moved != "" : marks.Contains('S')
            select (
                Id: IdOf(stored, marks + moved),
                Reason: marks.Contains('S') ? "店に無い行の削除を、待つ一覧は無い"
                : moved != "" ? "店の行が消えると、店での親も忘れる"
                : "消した行は、新しい行だと言うか一覧へ戻すまで、印も値の変更も受けない"
            )
        ).ToDictionary(row => row.Id, row => row.Reason, StringComparer.Ordinal);

    /// <summary>行の側の口の表（有＝店に行がある・未＝まだ無い・消＝保存が消した・失＝上の行と一緒に消えた。D＝消す印・E＝変えた印・S＝外してある印・M＝違う親の下に居る印）</summary>
    /// <remarks>
    /// 外してある行（S）は、一覧が消すのを待っているので、状態を言い切る口では変わらない。変えた印だけが付く。
    /// 消した行（消）は、<c>MarkAdded</c> だけが新しい行へ戻し、ほかの口は何もしない。上の行と一緒に消えた行（失）は、上の行を待つ間も自分の印を
    /// 受ける。捨てる新しい行（未D）への <c>MarkUnchanged</c> は、印を外すだけ。
    /// 行自身の <c>AcceptChanges</c> は、保存に出していない削除（有D）を断り、外してある行と捨てる行はそのままにする。
    /// 読み込みは、一覧が消すのを待っている店の行そのものだけを受け、外してある印を残す。別の行を受けると、一覧の次の保存が、消すと言った行で
    /// なく読み込んだ行を消す。
    /// 違う親の下に居る印（M）を消すのは、店のとおりだという言い切りと、覚えている値と違う値の読み込み（どの親の下にあるかが分からなくなる。
    /// 表の Entity は注文の備考と金額を持たないので、同じキーでもこれに当たる）。
    /// </remarks>
    public static IReadOnlyList<PlRowHands> Hands { get; } =
    [
        new("有", "有E", "有D", "未", "有", "有E", "有", "有", "有", "未"),
        new("有E", "有E", "有DE", "未", "有", "有E", "有", "有", "有", "未"),
        new("有D", "有DE", "有D", "未", "有", "有E", Refused, "有", "有", "未"),
        new("有DE", "有DE", "有DE", "未", "有", "有E", Refused, "有", "有", "未"),
        new("有S", "有ES", "有S", "有S", "有S", "有ES", "有S", "有S", Refused, Refused),
        new("有ES", "有ES", "有ES", "有ES", "有ES", "有ES", "有ES", "有S", Refused, Refused),
        new("有DS", "有DES", "有DS", "有DS", "有DS", "有DES", "有DS", "有S", Refused, Refused),
        new("有DES", "有DES", "有DES", "有DES", "有DES", "有DES", "有DES", "有S", Refused, Refused),
        new("未", "未", "未D", "未", "有", "有E", "有", "有", "有", "未"),
        new("未E", "未E", "未DE", "未", "有", "有E", "有", "有", "有", "未"),
        new("未D", "未DE", "未D", "未", "未", "有E", "未D", "有", "有", "未"),
        new("未DE", "未DE", "未DE", "未", "未E", "有E", "未DE", "有", "有", "未"),
        new("未S", "未ES", "未S", "未S", "未S", "未ES", "未S", Refused, Refused, Refused),
        new("未ES", "未ES", "未ES", "未ES", "未ES", "未ES", "未ES", Refused, Refused, Refused),
        new("未DS", "未DES", "未DS", "未DS", "未DS", "未DES", "未DS", Refused, Refused, Refused),
        new(
            "未DES",
            "未DES",
            "未DES",
            "未DES",
            "未DES",
            "未DES",
            "未DES",
            Refused,
            Refused,
            Refused
        ),
        new("消", "消", "消", "未", "消", "消", "消", "有", "有", "未"),
        new("有M", "有EM", "有DM", "未M", "有", "有EM", "有", "有", "有", "未M"),
        new("有EM", "有EM", "有DEM", "未M", "有", "有EM", "有", "有", "有", "未M"),
        new("有DM", "有DEM", "有DM", "未M", "有", "有EM", Refused, "有", "有", "未M"),
        new("有DEM", "有DEM", "有DEM", "未M", "有", "有EM", Refused, "有", "有", "未M"),
        new("有SM", "有ESM", "有SM", "有SM", "有SM", "有ESM", "有SM", "有S", Refused, Refused),
        new("有ESM", "有ESM", "有ESM", "有ESM", "有ESM", "有ESM", "有ESM", "有S", Refused, Refused),
        new(
            "有DSM",
            "有DESM",
            "有DSM",
            "有DSM",
            "有DSM",
            "有DESM",
            "有DSM",
            "有S",
            Refused,
            Refused
        ),
        new(
            "有DESM",
            "有DESM",
            "有DESM",
            "有DESM",
            "有DESM",
            "有DESM",
            "有DESM",
            "有S",
            Refused,
            Refused
        ),
        new("未M", "未M", "未DM", "未M", "有", "有EM", "有", "有", "有", "未M"),
        new("未EM", "未EM", "未DEM", "未M", "有", "有EM", "有", "有", "有", "未M"),
        new("未DM", "未DEM", "未DM", "未M", "未M", "有EM", "未D", "有", "有", "未M"),
        new("未DEM", "未DEM", "未DEM", "未M", "未EM", "有EM", "未DE", "有", "有", "未M"),
        new("未SM", "未ESM", "未SM", "未SM", "未SM", "未ESM", "未SM", Refused, Refused, Refused),
        new(
            "未ESM",
            "未ESM",
            "未ESM",
            "未ESM",
            "未ESM",
            "未ESM",
            "未ESM",
            Refused,
            Refused,
            Refused
        ),
        new(
            "未DSM",
            "未DESM",
            "未DSM",
            "未DSM",
            "未DSM",
            "未DESM",
            "未DSM",
            Refused,
            Refused,
            Refused
        ),
        new(
            "未DESM",
            "未DESM",
            "未DESM",
            "未DESM",
            "未DESM",
            "未DESM",
            "未DESM",
            Refused,
            Refused,
            Refused
        ),
        new("失", "失E", "失D", "未", "失", "失", "失", "有", "有", "未"),
        new("失E", "失E", "失DE", "未", "失E", "失E", "失E", "有", "有", "未"),
        new("失D", "失DE", "失D", "未", "失", "失D", "失D", "有", "有", "未"),
        new("失DE", "失DE", "失DE", "未", "失E", "失DE", "失DE", "有", "有", "未"),
        new("失M", "失EM", "失DM", "未M", "失M", "失M", "失M", "有", "有", "未M"),
        new("失EM", "失EM", "失DEM", "未M", "失EM", "失EM", "失EM", "有", "有", "未M"),
        new("失DM", "失DEM", "失DM", "未M", "失M", "失DM", "失DM", "有", "有", "未M"),
        new("失DEM", "失DEM", "失DEM", "未M", "失EM", "失DEM", "失DEM", "有", "有", "未M"),
    ];

    /// <summary>組の短い名前（<see cref="Hands"/> の書き方）</summary>
    /// <param name="id">組の名前</param>
    public static string ShortOf(string id)
    {
        var parts = id.Split('+');
        var stored = parts[0] switch
        {
            "Exists" => "有",
            "NotYet" => "未",
            "Deleted" => "消",
            "Lost" => "失",
            _ => throw new InvalidOperationException($"短い名前の無い店の行の水準 {parts[0]}"),
        };
        return stored + string.Concat(parts.Skip(1).Select(mark => mark[0]));
    }

    /// <summary>組の名前</summary>
    public static string IdOf(
        string stored,
        bool Deletes,
        bool Edited,
        bool SetAside,
        bool Moved
    ) =>
        stored
        + (Deletes ? "+Deletes" : "")
        + (Edited ? "+Edited" : "")
        + (SetAside ? "+SetAside" : "")
        + (Moved ? "+Moved" : "");

    /// <summary>組の名前（<paramref name="marks"/> は印の頭文字。D＝消す・E＝変えた・S＝外してある・M＝違う親の下に居る）</summary>
    private static string IdOf(string stored, string marks) =>
        IdOf(
            stored,
            Deletes: marks.Contains('D'),
            Edited: marks.Contains('E'),
            SetAside: marks.Contains('S'),
            Moved: marks.Contains('M')
        );

    /// <summary>製品の控えの水準の全部の組の名前（控えの宣言を反射で読むので、控えか水準が増えると増える）</summary>
    public static IReadOnlyList<string> EveryCombination()
    {
        var facts = typeof(GeneratedQueryFixture.OrderEditModel);
        FieldInfo? field = null;

        for (var type = facts; type is not null && field is null; type = type.BaseType!)
        {
            field = type.GetField("_row", BindingFlags.Instance | BindingFlags.NonPublic);
        }

        var levels = field!
            .FieldType.GetConstructors()
            .Single(constructor => constructor.GetParameters().Length > 0)
            .GetParameters();
        IEnumerable<string> ids = levels[0].ParameterType.GetEnumNames();

        foreach (var mark in levels.Skip(1))
        {
            ids =
                mark.ParameterType == typeof(bool)
                    ? ids.SelectMany(id => new[] { id, $"{id}+{mark.Name}" })
                    : throw new InvalidOperationException($"組み合わせられない控え {mark.Name}");
        }

        return [.. ids];
    }

    /// <summary>行のいまの組の名前</summary>
    /// <param name="model">EditModel の実体</param>
    public static string Read(object model)
    {
        const BindingFlags Flags =
            BindingFlags.Instance
            | BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;
        FieldInfo? field = null;

        for (var type = model.GetType(); type is not null && field is null; type = type.BaseType)
        {
            field = type.GetField("_row", Flags);
        }

        return ReadFacts(
            field?.GetValue(model)
                ?? throw new InvalidOperationException($"{model.GetType()} に行の控え _row が無い")
        );
    }

    /// <summary>控えの組の名前</summary>
    /// <param name="facts">控えの実体</param>
    public static string ReadFacts(object facts)
    {
        const BindingFlags Flags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return IdOf(
            Value("Stored").ToString()!,
            Deletes: (bool)Value("Deletes"),
            Edited: (bool)Value("Edited"),
            SetAside: (bool)Value("SetAside"),
            Moved: (bool)Value("Moved")
        );

        object Value(string name) =>
            facts.GetType().GetProperty(name, Flags)?.GetValue(facts)
            ?? throw new InvalidOperationException($"行の控えに {name} が無い");
    }

    /// <summary>店に行がある組</summary>
    private static PlRowFact Stored(
        string stored,
        string marks,
        string state,
        string saved,
        params PlStep[] steps
    ) => Fact(stored, marks, state, saved, PlIds.Roots, Order, steps);

    /// <summary>店にまだ行が無い組</summary>
    private static PlRowFact NotYet(string marks, string state, string saved, PlStep[] steps) =>
        Fact("NotYet", marks, state, saved, PlIds.Roots, Added, steps);

    /// <summary>消して入れ直した行を、違う親の下へ移した組</summary>
    private static PlRowFact Again(
        string marks,
        string state,
        string saved,
        params PlStep[] steps
    ) => Fact("NotYet", marks, state, saved, PlIds.Roots, Order, [.. MovedAgainBuilt, .. steps]);

    /// <summary>上の行の削除と一緒に店から消えた組（どれも Removed で、保存は何もしない）</summary>
    private static PlRowFact Lost(string marks, params PlStep[] steps) =>
        Fact("Lost", marks, "Removed", "なし", Alone, Below, [.. DeletedAlone, .. steps]);

    /// <summary>捨てた新しい行の下で、その行を待つ組</summary>
    private static PlRowFact Abandoned(string marks, params PlStep[] steps) =>
        Fact("Lost", marks, "Removed", "なし", PlIds.Roots, Order, [.. DiscardedAbove, .. steps]);

    /// <summary>組（<paramref name="marks"/> は <see cref="IdOf(string, string)"/> と同じ）</summary>
    private static PlRowFact Fact(
        string stored,
        string marks,
        string state,
        string saved,
        string root,
        string row,
        IReadOnlyList<PlStep> steps
    ) =>
        new(
            stored,
            marks.Contains('D'),
            marks.Contains('E'),
            marks.Contains('S'),
            marks.Contains('M'),
            state,
            saved,
            root,
            row,
            steps
        );

    private static PlStep Edit(string row) => new(PlOp.Edit, Row: row);

    private static PlStep Mark(string row) => new(PlOp.MarkRemoved, Row: row);

    private static PlStep Out(string list, string row) => new(PlOp.Remove, list, row);

    private static PlStep Put(string list, string row) => new(PlOp.Add, list, row);

    /// <summary>注文を、違う親の下へ移す手（外部キーは直さない）</summary>
    private static PlStep[] Move() => [Out(Orders, Order), Put(Others, Order)];

    private static PlStep Back() => Put(PlIds.Roots, Alone);
}
