using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>図が値を持つ面（DB の取り直しで消えると、利用者が図に書いたものを失う）</summary>
internal enum MergeFacet
{
    /// <summary>外部キーの ON DELETE CASCADE</summary>
    OnDeleteCascade,

    /// <summary>外部キーの ON DELETE SET NULL</summary>
    OnDeleteSetNull,

    /// <summary>外部キーの ON DELETE SET DEFAULT</summary>
    OnDeleteSetDefault,

    /// <summary>外部キーの ON UPDATE CASCADE</summary>
    OnUpdateCascade,

    /// <summary>外部キーの ON UPDATE SET NULL</summary>
    OnUpdateSetNull,

    /// <summary>外部キーの ON UPDATE SET DEFAULT</summary>
    OnUpdateSetDefault,

    /// <summary>外部キーに付けたグラフ保存の対象にしない印</summary>
    GraphSaveMarkOnForeignKey,

    /// <summary>列の対応の無い線に付けたグラフ保存の対象にしない印</summary>
    GraphSaveMarkOnPairless,

    /// <summary>論理のリレーションに付けたグラフ保存の対象にしない印</summary>
    GraphSaveMarkOnLogical,

    /// <summary>表の同期の対象にしない印</summary>
    SyncMark,

    /// <summary>表のメモ</summary>
    Memo,

    /// <summary>表と列の説明</summary>
    Description,

    /// <summary>論理のリレーション</summary>
    LogicalRelationship,

    /// <summary>論理の一意制約</summary>
    LogicalUnique,

    /// <summary>多対多の線</summary>
    ManyToMany,

    /// <summary>列の対応の無い線（数と名前）</summary>
    PairlessLine,

    /// <summary>外部キーに付けた名前</summary>
    ForeignKeyName,

    /// <summary>一意制約に付けた名前</summary>
    UniqueName,

    /// <summary>主キーの順序</summary>
    PrimaryKeyOrder,

    /// <summary>DB のキーに根拠の無い 1 対 1</summary>
    OneToOne,

    /// <summary>名前付きクエリ</summary>
    Query,

    /// <summary>外部キーを辿る名前付きクエリの Include</summary>
    QueryInclude,

    /// <summary>表と列の Id（配置と名前付きクエリが指す）</summary>
    Ids,
}

/// <summary>図が値を持つ面の隣（同じ親子の外部キーと、値が載っている列と表）が、図と DB でどう違うか</summary>
internal enum MergeNeighbour
{
    /// <summary>図と DB で同じ外部キーが 1 本</summary>
    Unchanged,

    /// <summary>同じ列の外部キーが 2 本（図にも DB にもある）</summary>
    Twin,

    /// <summary>DB の側で、子の列の名前が変わった</summary>
    Renamed,

    /// <summary>DB の側で、子の別の列へ付け替わった</summary>
    Repointed,

    /// <summary>DB から外部キーが消えた</summary>
    Removed,

    /// <summary>前からの外部キーに加えて、DB に新しい外部キーが 1 本できた</summary>
    NewOne,

    /// <summary>前からの外部キーに加えて、DB に新しい外部キーが 2 本できた</summary>
    NewTwo,

    /// <summary>前からの外部キーに加えて、DB に親と子が逆の新しい外部キーが 1 本できた</summary>
    NewReversed,

    /// <summary>図に外部キーが無く、DB に新しい外部キーが 1 本できた</summary>
    NewOnly,

    /// <summary>DB の側で、面の値が載っている列の名前が変わった</summary>
    ValueColumnRenamed,

    /// <summary>DB の側で、面の値が載っている列が消えた</summary>
    ValueColumnDropped,

    /// <summary>DB の側で、子の表の名前が変わった</summary>
    TableRenamed,

    /// <summary>DB の側で、子の表が消えた</summary>
    TableDropped,
}

/// <summary>取り直しの 1 組</summary>
/// <param name="Facet">図が値を持つ面</param>
/// <param name="Dialect">方言</param>
/// <param name="Neighbour">隣の形</param>
/// <param name="PairlessLines">列の対応の無い線の本数</param>
internal sealed record MergeCase(
    MergeFacet Facet,
    string Dialect,
    MergeNeighbour Neighbour,
    int PairlessLines
)
{
    /// <inheritdoc/>
    public override string ToString() =>
        $"{Facet} × {Dialect} × {Neighbour} × 列の対応の無い線 {PairlessLines} 本";
}

/// <summary>取り直しの総当たりの因子と、全部の組</summary>
/// <remarks>因子の値だけを持ち、図の型とマージを参照しない（分岐の軸の台帳が、ほかのアセンブリから水準を引けるようにするため）。</remarks>
internal static class MergeOwnershipDimensions
{
    /// <summary>図が値を持つ面</summary>
    public const string Facet = "Facet";

    /// <summary>方言</summary>
    public const string Dialect = "Dialect";

    /// <summary>隣の形</summary>
    public const string Neighbour = "Neighbour";

    /// <summary>列の対応の無い線の本数</summary>
    public const string PairlessLines = "PairlessLines";

    private static readonly int[] LineCounts = [0, 1, 2];

    /// <summary>成り立たない組（条件と理由。どちらの条件にも当たらない組を全部流す）</summary>
    public static IReadOnlyList<(
        string Reason,
        Func<MergeCase, bool> Matches
    )> Impossible { get; } =
    [
        (
            "図に外部キーが無い形では、外部キーに書いた値を持てない",
            c => c.Neighbour == MergeNeighbour.NewOnly && IsOnForeignKey(c.Facet)
        ),
        (
            "列の対応の無い線が無い図では、その線に書いた値を持てない",
            c =>
                c
                    is {
                        PairlessLines: 0,
                        Facet: MergeFacet.PairlessLine or MergeFacet.GraphSaveMarkOnPairless
                    }
        ),
        (
            "Oracle は同じ定義の外部キーを 2 本持てない（ORA-02275）",
            c => c is { Neighbour: MergeNeighbour.Twin, Dialect: DialectNames.Oracle }
        ),
        (
            "表と線に付く値は列に載っていない。外部キーに付く値の列の改名は Renamed が作り、列を消すと外部キーも消える（Removed が作る）",
            c =>
                c.Neighbour
                    is MergeNeighbour.ValueColumnRenamed
                        or MergeNeighbour.ValueColumnDropped
                && !IsOnColumn(c.Facet)
        ),
        (
            "本物の一意制約と、残る列の無い主キーの順序は DB が決めるので、列か表と一緒に消えたら図が持つ値は無い",
            c =>
                c
                    is {
                            Facet: MergeFacet.UniqueName,
                            Neighbour: MergeNeighbour.ValueColumnDropped
                                or MergeNeighbour.TableDropped
                        }
                        or {
                            Facet: MergeFacet.PrimaryKeyOrder,
                            Neighbour: MergeNeighbour.TableDropped
                        }
        ),
        (
            "説明を持てる DB では、説明は列か表と一緒に DB から消える",
            c =>
                c
                    is {
                        Facet: MergeFacet.Description,
                        Dialect: not DialectNames.Sqlite,
                        Neighbour: MergeNeighbour.ValueColumnDropped or MergeNeighbour.TableDropped
                    }
        ),
        (
            "表の Id は利用者が書いた値でなく、消えた表の配置は使う相手が無い（クエリの参照は Query と QueryInclude が作る）",
            c => c is { Facet: MergeFacet.Ids, Neighbour: MergeNeighbour.TableDropped }
        ),
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                new Factor(Facet, Levels<MergeFacet>(), "図が値を持つ面"),
                new Factor(
                    Dialect,
                    DialectNames.All.Select(name => new Level(name)).ToList(),
                    "方言（DialectNames.All）"
                ),
                new Factor(Neighbour, Levels<MergeNeighbour>(), "隣の外部キー・列・表の形"),
                new Factor(
                    PairlessLines,
                    LineCounts.Select(count => new Level(LineLevel(count))).ToList(),
                    "列の対応の無い線の本数"
                ),
            ],
            null,
            IsValid
        );

    /// <summary>流す組の全部</summary>
    public static IEnumerable<MergeCase> All() =>
        from facet in Enum.GetValues<MergeFacet>()
        from dialect in DialectNames.All
        from neighbour in Enum.GetValues<MergeNeighbour>()
        from lines in LineCounts
        let mergeCase = new MergeCase(facet, dialect, neighbour, lines)
        where !Impossible.Any(rule => rule.Matches(mergeCase))
        select mergeCase;

    /// <summary>組の因子の割り当て</summary>
    public static IReadOnlyDictionary<string, string> Assign(MergeCase mergeCase) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Facet] = mergeCase.Facet.ToString(),
            [Dialect] = mergeCase.Dialect,
            [Neighbour] = mergeCase.Neighbour.ToString(),
            [PairlessLines] = LineLevel(mergeCase.PairlessLines),
        };

    /// <summary>前からの外部キーに書いた値の面か</summary>
    public static bool IsOnForeignKey(MergeFacet facet) =>
        IsReferentialAction(facet)
        || facet
            is MergeFacet.GraphSaveMarkOnForeignKey
                or MergeFacet.ForeignKeyName
                or MergeFacet.OneToOne
                or MergeFacet.QueryInclude;

    /// <summary>値が特定の列に載っている面か（外部キーに書いた値を除く）</summary>
    public static bool IsOnColumn(MergeFacet facet) =>
        facet
            is MergeFacet.Description
                or MergeFacet.LogicalRelationship
                or MergeFacet.GraphSaveMarkOnLogical
                or MergeFacet.LogicalUnique
                or MergeFacet.UniqueName
                or MergeFacet.PrimaryKeyOrder
                or MergeFacet.Query;

    /// <summary>参照アクションの面か</summary>
    public static bool IsReferentialAction(MergeFacet facet) =>
        facet
            is MergeFacet.OnDeleteCascade
                or MergeFacet.OnDeleteSetNull
                or MergeFacet.OnDeleteSetDefault
                or MergeFacet.OnUpdateCascade
                or MergeFacet.OnUpdateSetNull
                or MergeFacet.OnUpdateSetDefault;

    private static string LineLevel(int count) =>
        count switch
        {
            0 => "none",
            1 => "one",
            _ => "two",
        };

    private static List<Level> Levels<TEnum>()
        where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(value => new Level(value.ToString())).ToList();

    /// <summary>割り当て（一部の因子でもよい）を含む組が 1 つでも成り立つか</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment) =>
        All()
            .Any(mergeCase =>
            {
                var levels = Assign(mergeCase);

                return assignment.All(pair => levels[pair.Key] == pair.Value);
            });
}
