using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>docs の早見表の 1 マスの答え</summary>
internal enum GraphSaveAnswer
{
    /// <summary>通り、渡した変更を全部書く</summary>
    Saved,

    /// <summary>通るが、消す親の下の新しい子は書かない</summary>
    SavedWithoutChild,

    /// <summary>通る。フックが付けた削除の印は使わず、次の保存まで残す</summary>
    KeptForNextSave,

    /// <summary>通るか断られるかが、外部キーの参照アクションで決まる</summary>
    FollowsOnDelete,

    /// <summary>参照アクションでも実装先でも答えが変わる（形を持たず、<see cref="GraphSaveCell.HeldBy"/> のテストが固定する）</summary>
    Differs,

    /// <summary>フックを呼ぶ前に断る</summary>
    RefusedBeforeHooks,

    /// <summary>Before フックを全部呼んだ後に断る</summary>
    RefusedAfterHooks,

    /// <summary>Before フックを全部呼んだ後、保存先の値を読んでから、書く前に断る</summary>
    RefusedBeforeWriting,

    /// <summary>書いている間に、保存先が断る</summary>
    RefusedByDatabase,
}

/// <summary>表の行か列の見出し</summary>
/// <param name="Id">登録の中の名前</param>
/// <param name="Japanese">日本語版の docs の見出し</param>
/// <param name="English">英語版の docs の見出し</param>
internal sealed record GraphSaveLabel(string Id, string Japanese, string English);

/// <summary>マスの答えを確かめる 1 つの形</summary>
/// <param name="Name">形の名前</param>
/// <param name="Seed">保存の前の行</param>
/// <param name="Roots">保存する根を作る関数</param>
/// <param name="Stored">通ったときに残る行（<see cref="GraphSaveAnswer.FollowsOnDelete"/> では使わない）</param>
/// <param name="Before">Before フックがすること（受けるのは、聞かれた行と保存する根）</param>
/// <param name="After">After フックがすること</param>
/// <param name="SavedInMemory">インメモリだけが通すときに、通った後に残る行（ほかと同じなら <c>null</c>）</param>
internal sealed record GraphSaveForm(
    string Name,
    string Seed,
    Func<ShelfEntity[]> Roots,
    string Stored,
    Func<EntityBaseCore, ShelfEntity[], SaveHookDecision>? Before = null,
    Action<EntityBaseCore, ShelfEntity[]>? After = null,
    string? SavedInMemory = null
);

/// <summary>表の 1 マス</summary>
/// <param name="Row">行の見出しの名前</param>
/// <param name="Column">列の見出しの名前</param>
/// <param name="Answer">答え</param>
/// <param name="Forms">答えを確かめる形（どれも同じ答えになる）</param>
/// <param name="HeldBy">形を持たないマスの答えを固定するテストのクラス（形を持つなら <c>null</c>）</param>
internal sealed record GraphSaveCell(
    string Row,
    string Column,
    GraphSaveAnswer Answer,
    IReadOnlyList<GraphSaveForm> Forms,
    Type? HeldBy = null
);

/// <summary>docs の早見表の 1 つ</summary>
/// <param name="Name">docs の目印の名前</param>
/// <param name="Rows">行の見出し（上から）</param>
/// <param name="Columns">列の見出し（左から）</param>
/// <param name="Cells">マスの全部</param>
/// <param name="HasRemarks">docs の表の右端に、答えでない注の列があるか</param>
internal sealed record GraphSaveAnswerTable(
    string Name,
    IReadOnlyList<GraphSaveLabel> Rows,
    IReadOnlyList<GraphSaveLabel> Columns,
    IReadOnlyList<GraphSaveCell> Cells,
    bool HasRemarks = false
)
{
    public override string ToString() => Name;
}

/// <summary>グラフ保存の、行の追加・更新・削除が重なる組の答えの表（docs の早見表の正本）</summary>
/// <remarks>
/// <para>
/// <see cref="GraphSaveAnswerTablesTests"/> が、どのマスの形も 3 つの実装先で保存して答えを確かめ、照合の行
/// <c>save-table-*</c> が、docs の英日の表のマスをこの答えと照らす。docs の表を変えるときは、先にここを変えて流す。
/// </para>
/// <para>
/// どの組も棚（根）と本（棚の子）の小さいグラフで組む。行の並び・深さ・外部キーの規則の総当たりは
/// <see cref="GraphSaveOrderGridBackendTests"/> が持つので、ここは読む人が表で引く形だけを持つ。
/// </para>
/// </remarks>
internal static class GraphSaveAnswerTables
{
    private static readonly GraphSaveLabel Added = new("added", "追加", "New");
    private static readonly GraphSaveLabel Updated = new("updated", "更新", "Updated");
    private static readonly GraphSaveLabel Removed = new("removed", "削除", "Deleted");
    private static readonly GraphSaveLabel Unchanged = new("unchanged", "変更なし", "Unchanged");
    private static readonly GraphSaveLabel[] States = [Added, Updated, Removed, Unchanged];

    /// <summary>docs の表の全部</summary>
    public static IReadOnlyList<GraphSaveAnswerTable> All { get; } =
    [Examples(), SameRow(), SameRowMarkedByHook(), ParentAndChild(), DeletedRowNamed(), Handover()];

    /// <summary>表の下の注が書く形（docs の表には無い）</summary>
    public static GraphSaveAnswerTable Notes { get; } =
        new(
            "notes",
            [],
            [],
            [
                new(
                    "new parent",
                    "unchanged child whose foreign key was changed",
                    GraphSaveAnswer.Saved,
                    [
                        new(
                            "foreign-key-changed",
                            "2=two 5@2=old",
                            () =>
                                [Shelf(3, "three", RowState.Added, Book(5, 3, RowState.Unchanged))],
                            "2=two 3=three 5@2=old"
                        ),
                    ]
                ),
            ]
        );

    private static ShelfEntity Shelf(
        int id,
        string name,
        RowState state,
        params BookEntity[] books
    ) =>
        new()
        {
            ShelfId = id,
            Name = name,
            Books = [.. books],
            RowState = state,
        };

    private static BookEntity Book(int id, int shelfId, RowState state) =>
        new()
        {
            BookId = id,
            ShelfId = shelfId,
            Title = state == RowState.Unchanged ? "old" : "new",
            RowState = state,
        };

    private static RowState StateOf(GraphSaveLabel label) =>
        label.Id switch
        {
            "added" => RowState.Added,
            "updated" => RowState.Updated,
            "removed" => RowState.Removed,
            _ => RowState.Unchanged,
        };

    /// <summary>することの例（注文を棚・明細を本・伝票番号を名前・元の注文を隣の棚で組む）</summary>
    private static GraphSaveAnswerTable Examples()
    {
        (GraphSaveLabel Label, GraphSaveCell Cell)[] rows =
        [
            Example(
                "replace",
                "注文 A を消し、同じ主キーの新しい注文を足す",
                "Delete order A and add a new order with the same primary key",
                GraphSaveAnswer.Saved,
                InEitherOrder(
                    "1=one",
                    () => [Shelf(1, "one", RowState.Removed), Shelf(1, "one", RowState.Added)],
                    "1=one"
                )
            ),
            Example(
                "move-line",
                "注文 A を消し、A の明細を注文 B へ移す",
                "Delete order A and move its line to order B",
                GraphSaveAnswer.Saved,
                InEitherOrder(
                    "1=one 2=two 5@1=old",
                    () =>
                        [
                            Shelf(1, "one", RowState.Removed),
                            Shelf(2, "two", RowState.Unchanged, Book(5, 2, RowState.Updated)),
                        ],
                    "2=two 5@2=new"
                )
            ),
            Example(
                "name-deleted",
                "注文 A を消し、A を元の注文として指す新しい注文を足す",
                "Delete order A and add a new order that names A as its original order",
                GraphSaveAnswer.RefusedBeforeWriting,
                InEitherOrder(
                    "1=one",
                    () =>
                        [
                            Shelf(1, "one", RowState.Removed),
                            new()
                            {
                                ShelfId = 2,
                                Name = "two",
                                BesideId = 1,
                                RowState = RowState.Added,
                            },
                        ],
                    ""
                )
            ),
            Example(
                "replace-with-line",
                "注文 A を消し、同じ主キーの新しい注文と、その新しい明細を足す",
                "Delete order A and add a new order with the same primary key and a new line",
                GraphSaveAnswer.Saved,
                InEitherOrder(
                    "1=one",
                    () =>
                        [
                            Shelf(1, "one", RowState.Removed),
                            Shelf(1, "one", RowState.Added, Book(5, 1, RowState.Added)),
                        ],
                    "1=one 5@1=new"
                )
            ),
            Example(
                "replace-over-line",
                "注文 A を消し、同じ主キーの新しい注文に、A の保存済みの明細を付ける",
                "Delete order A and attach its stored line to a new order with the same primary key",
                GraphSaveAnswer.Differs,
                [],
                typeof(GraphSaveReplacedKeyTests)
            ),
            Example(
                "swap",
                "注文 2 件の伝票番号を入れ替える",
                "Swap the slip numbers of two orders",
                GraphSaveAnswer.RefusedByDatabase,
                InEitherOrder(
                    "1=one 2=two",
                    () => [Shelf(1, "two", RowState.Updated), Shelf(2, "one", RowState.Updated)],
                    "",
                    savedInMemory: "1=two 2=one"
                )
            ),
            Example(
                "giver-skipped",
                "消す注文 A の伝票番号を新しい注文が取り、A の Before が削除を飛ばす",
                "Give the slip number of the deleted order A to a new order, and have the Before hook of A skip the deletion",
                GraphSaveAnswer.RefusedByDatabase,
                InEitherOrder(
                    "1=one",
                    () => [Shelf(1, "one", RowState.Removed), Shelf(2, "one", RowState.Added)],
                    "",
                    (asked, _) =>
                        asked.IsRemoved ? SaveHookDecision.Skip("kept") : SaveHookDecision.Proceed
                )
            ),
            Example(
                "unmark-unasked",
                "明細の Before が、まだ聞いていない注文の印を `MarkUnchanged()` で外す",
                "The Before hook of a line takes the mark off an order that has not been asked yet, with `MarkUnchanged()`",
                GraphSaveAnswer.RefusedAfterHooks,
                [
                    new(
                        "unasked-root",
                        "1=one 2=two",
                        () =>
                            [
                                Shelf(1, "new", RowState.Updated, Book(5, 1, RowState.Added)),
                                Shelf(2, "edited", RowState.Updated),
                            ],
                        "",
                        (asked, roots) =>
                        {
                            if (asked is BookEntity)
                            {
                                roots[1].MarkUnchanged();
                            }

                            return SaveHookDecision.Proceed;
                        }
                    ),
                ]
            ),
            Example(
                "unmark-itself",
                "新しい注文の Before が、自分の印を `MarkUnchanged()` で外す",
                "The Before hook of a new order takes the order's own mark off with `MarkUnchanged()`",
                GraphSaveAnswer.Saved,
                [
                    new(
                        "own-mark",
                        "",
                        () => [Shelf(1, "one", RowState.Added)],
                        "1=one",
                        (asked, _) =>
                        {
                            asked.MarkUnchanged();
                            return SaveHookDecision.Proceed;
                        }
                    ),
                ]
            ),
            Example(
                "assign-key",
                "新しい注文の Before が、注文の主キーを決める",
                "The Before hook of a new order assigns its primary key",
                GraphSaveAnswer.Saved,
                [
                    new(
                        "key-of-new-row",
                        "",
                        () =>
                            [
                                Shelf(
                                    0,
                                    "one",
                                    RowState.Added,
                                    new BookEntity
                                    {
                                        BookId = 5,
                                        Title = "new",
                                        RowState = RowState.Added,
                                    }
                                ),
                            ],
                        "4=one 5@4=new",
                        SetKey(4)
                    ),
                ]
            ),
            Example(
                "change-key",
                "保存済みの注文の Before が、注文の主キーを変える",
                "The Before hook of a stored order changes its primary key",
                GraphSaveAnswer.RefusedAfterHooks,
                [
                    new(
                        "key-of-stored-row",
                        "1=one",
                        () => [Shelf(1, "new", RowState.Updated)],
                        "",
                        SetKey(4)
                    ),
                ]
            ),
            Example(
                "update-and-delete",
                "同じ注文を 2 回読み、片方を更新し、もう片方を消す",
                "Load the same order twice, update one instance and delete the other",
                GraphSaveAnswer.RefusedBeforeHooks,
                InEitherOrder(
                    "1=one",
                    () => [Shelf(1, "new", RowState.Updated), Shelf(1, "one", RowState.Removed)],
                    ""
                )
            ),
            Example(
                "delete-by-before",
                "片方を更新し、Before がもう片方に削除の印を付ける",
                "Update one instance, and have a Before hook mark the other one as deleted",
                GraphSaveAnswer.RefusedAfterHooks,
                [
                    new(
                        "marked-second",
                        "1=one",
                        () =>
                            [
                                Shelf(1, "new", RowState.Updated),
                                Shelf(1, Marked, RowState.Unchanged),
                            ],
                        "",
                        (_, roots) =>
                        {
                            Mark(roots);
                            return SaveHookDecision.Proceed;
                        }
                    ),
                ]
            ),
            Example(
                "delete-by-after",
                "片方を更新し、After がもう片方に削除の印を付ける",
                "Update one instance, and have an After hook mark the other one as deleted",
                GraphSaveAnswer.KeptForNextSave,
                InEitherOrder(
                    "1=one",
                    () => [Shelf(1, "new", RowState.Updated), Shelf(1, Marked, RowState.Unchanged)],
                    "1=new",
                    after: (_, roots) => Mark(roots)
                )
            ),
        ];

        return new(
            "examples",
            [.. rows.Select(row => row.Label)],
            [new("result", "結果", "Result")],
            [.. rows.Select(row => row.Cell)],
            HasRemarks: true
        );

        static (GraphSaveLabel Label, GraphSaveCell Cell) Example(
            string id,
            string japanese,
            string english,
            GraphSaveAnswer answer,
            IReadOnlyList<GraphSaveForm> forms,
            Type? heldBy = null
        ) => (new(id, japanese, english), new(id, "result", answer, forms, heldBy));

        static Func<EntityBaseCore, ShelfEntity[], SaveHookDecision> SetKey(int key) =>
            (asked, _) =>
            {
                if (asked is ShelfEntity shelf)
                {
                    shelf.ShelfId = key;
                }

                return SaveHookDecision.Proceed;
            };
    }

    /// <summary>2 つの根を、書いた並びと逆の並びで保存する形</summary>
    private static IReadOnlyList<GraphSaveForm> InEitherOrder(
        string seed,
        Func<ShelfEntity[]> roots,
        string stored,
        Func<EntityBaseCore, ShelfEntity[], SaveHookDecision>? before = null,
        Action<EntityBaseCore, ShelfEntity[]>? after = null,
        string? savedInMemory = null
    ) =>
        [
            new("as-listed", seed, roots, stored, before, after, savedInMemory),
            new(
                "reversed",
                seed,
                () => [.. roots().Reverse()],
                stored,
                before,
                after,
                savedInMemory
            ),
        ];

    /// <summary>同じ棚の 2 つのインスタンス（始めからの印）</summary>
    private static GraphSaveAnswerTable SameRow()
    {
        return new(
            "same-row",
            States,
            States,
            [
                .. from row in States
                from column in States
                let answer = AnswerOf(StateOf(row), StateOf(column))
                select new GraphSaveCell(
                    row.Id,
                    column.Id,
                    answer.Answer,
                    [Form(row, column, answer.Stored)]
                ),
            ]
        );

        static (GraphSaveAnswer Answer, string Stored) AnswerOf(RowState one, RowState other) =>
            (one, other) switch
            {
                (RowState.Added, RowState.Removed) => (GraphSaveAnswer.Saved, "1=first"),
                (RowState.Removed, RowState.Added) => (GraphSaveAnswer.Saved, "1=second"),
                (RowState.Added, RowState.Unchanged) or (RowState.Unchanged, RowState.Added) => (
                    GraphSaveAnswer.RefusedByDatabase,
                    ""
                ),
                (RowState.Updated, RowState.Unchanged) => (GraphSaveAnswer.Saved, "1=first"),
                (RowState.Unchanged, RowState.Updated) => (GraphSaveAnswer.Saved, "1=second"),
                (RowState.Removed, RowState.Unchanged) or (RowState.Unchanged, RowState.Removed) =>
                    (GraphSaveAnswer.Saved, ""),
                (RowState.Unchanged, RowState.Unchanged) => (GraphSaveAnswer.Saved, "1=one"),
                _ => (GraphSaveAnswer.RefusedBeforeHooks, ""),
            };

        static GraphSaveForm Form(GraphSaveLabel row, GraphSaveLabel column, string stored)
        {
            var (one, other) = (StateOf(row), StateOf(column));
            // 2 つとも新しい行なら、同じ主キーの行はまだ保存先に無い
            var isStored = one != RowState.Added || other != RowState.Added;

            return new(
                "two-roots",
                isStored ? "1=one" : "",
                () => [Shelf(1, "first", one), Shelf(1, "second", other)],
                stored
            );
        }
    }

    /// <summary>同じ棚の 2 つのインスタンスの、変更の無い片方に Before が削除の印を付ける</summary>
    private static GraphSaveAnswerTable SameRowMarkedByHook()
    {
        const int Opening = 8;
        const int Closing = 9;

        return new(
            "same-row-marked-by-hook",
            [
                new("before", "保存がその行を通り過ぎる前", "Before the save has passed the row"),
                new("after", "通り過ぎた後", "After it has"),
            ],
            [Updated, Unchanged],
            [
                Cell("before", Updated, GraphSaveAnswer.RefusedAfterHooks, ""),
                Cell("before", Unchanged, GraphSaveAnswer.Saved, "8=opened 9=closed"),
                Cell(
                    "after",
                    Updated,
                    GraphSaveAnswer.KeptForNextSave,
                    "1=other 8=opened 9=closed"
                ),
                Cell(
                    "after",
                    Unchanged,
                    GraphSaveAnswer.KeptForNextSave,
                    "1=one 8=opened 9=closed"
                ),
            ]
        );

        static GraphSaveCell Cell(
            string row,
            GraphSaveLabel other,
            GraphSaveAnswer answer,
            string stored
        ) =>
            new(
                row,
                other.Id,
                answer,
                [
                    .. new[] { true, false }.Select(markedFirst => new GraphSaveForm(
                        markedFirst ? "marked-first" : "marked-second",
                        "1=one 8=eight 9=nine",
                        () =>
                        {
                            var marked = Shelf(1, Marked, RowState.Unchanged);
                            var beside = Shelf(1, "other", StateOf(other));

                            return
                            [
                                Shelf(Opening, "opened", RowState.Updated),
                                .. markedFirst ? new[] { marked, beside } : [beside, marked],
                                Shelf(Closing, "closed", RowState.Updated),
                            ];
                        },
                        stored,
                        (asked, roots) =>
                        {
                            if (
                                asked is ShelfEntity shelf
                                && shelf.ShelfId == (row == "before" ? Opening : Closing)
                            )
                            {
                                Mark(roots);
                            }

                            return SaveHookDecision.Proceed;
                        }
                    )),
                ]
            );
    }

    /// <summary>フックが削除の印を付ける棚の名前</summary>
    public const string Marked = "marked";

    private static void Mark(ShelfEntity[] roots) =>
        roots.Single(shelf => shelf.Name == Marked).MarkRemoved();

    /// <summary>棚と、その棚のコレクションにいる本</summary>
    private static GraphSaveAnswerTable ParentAndChild()
    {
        return new(
            "parent-and-child",
            States,
            States,
            [
                .. from row in States
                from column in States
                let answer = AnswerOf(StateOf(row), StateOf(column))
                select new GraphSaveCell(
                    row.Id,
                    column.Id,
                    answer.Answer,
                    [Form(row, column, answer.Stored)]
                ),
            ]
        );

        static (GraphSaveAnswer Answer, string Stored) AnswerOf(RowState parent, RowState child) =>
            (parent, child) switch
            {
                (RowState.Added, RowState.Unchanged) => (GraphSaveAnswer.RefusedBeforeHooks, ""),
                (RowState.Removed, RowState.Added) => (GraphSaveAnswer.SavedWithoutChild, "2=two"),
                (RowState.Removed, _) => (GraphSaveAnswer.Saved, "2=two"),
                _ => (
                    GraphSaveAnswer.Saved,
                    (parent == RowState.Unchanged ? "1=one" : "1=new")
                        + " 2=two"
                        + child switch
                        {
                            RowState.Removed => "",
                            RowState.Unchanged => " 5@1=old",
                            _ => " 5@1=new",
                        }
                ),
            };

        static GraphSaveForm Form(GraphSaveLabel row, GraphSaveLabel column, string stored)
        {
            var (parent, child) = (StateOf(row), StateOf(column));
            // 保存済みの本は、新しい棚の下ではまだ棚 2 の本。更新する本だけが、外部キーを新しい棚へ変えてある
            var home = parent == RowState.Added ? 2 : 1;
            var seed =
                (parent == RowState.Added ? "2=two" : "1=one 2=two")
                + (child == RowState.Added ? "" : $" 5@{home}=old");
            var named = child is RowState.Added or RowState.Updated ? 1 : home;

            return new(
                "child-in-collection",
                seed,
                () =>
                    [
                        Shelf(
                            1,
                            parent == RowState.Unchanged ? "one" : "new",
                            parent,
                            Book(5, named, child)
                        ),
                    ],
                stored
            );
        }
    }

    /// <summary>同じ保存で消す棚を、ほかの根の棚が指す</summary>
    private static GraphSaveAnswerTable DeletedRowNamed()
    {
        return new(
            "deleted-row-named",
            [new("answer", "答え", "Answer")],
            [
                new("new", "新しい行", "A new row"),
                new(
                    "changed",
                    "この保存で外部キーを変えた行",
                    "A row whose foreign key this save changes"
                ),
                new("kept", "前から指している行", "A row that named it before"),
            ],
            [
                Cell("new", GraphSaveAnswer.RefusedBeforeWriting, "1=one", RowState.Added),
                Cell(
                    "changed",
                    GraphSaveAnswer.RefusedBeforeWriting,
                    "1=one 3=three",
                    RowState.Updated
                ),
                Cell(
                    "kept",
                    GraphSaveAnswer.FollowsOnDelete,
                    "1=one 3>1=three",
                    RowState.Updated,
                    RowState.Unchanged
                ),
            ]
        );

        static GraphSaveCell Cell(
            string column,
            GraphSaveAnswer answer,
            string seed,
            params RowState[] states
        ) =>
            new(
                "answer",
                column,
                answer,
                [
                    .. from state in states
                    from deletedFirst in new[] { true, false }
                    select new GraphSaveForm(
                        $"{state}-{(deletedFirst ? "deleted-first" : "deleted-last")}",
                        seed,
                        () =>
                        {
                            var deleted = Shelf(1, "one", RowState.Removed);
                            var naming = Shelf(3, "three", state);
                            naming.BesideId = 1;
                            return deletedFirst ? [deleted, naming] : [naming, deleted];
                        },
                        ""
                    ),
                ]
            );
    }

    /// <summary>主キーか一意な名前の受け渡し</summary>
    private static GraphSaveAnswerTable Handover()
    {
        GraphSaveLabel kept = new("kept", "手放さない", "Keeps it");

        return new(
            "handover",
            [Removed, Updated, kept],
            [Added, Updated],
            [
                new(
                    Removed.Id,
                    Added.Id,
                    GraphSaveAnswer.Saved,
                    [
                        .. Forms(
                            "name",
                            "1=one",
                            RowState.Removed,
                            "one",
                            2,
                            RowState.Added,
                            "2=one"
                        ),
                        .. Forms(
                            "key",
                            "1=one",
                            RowState.Removed,
                            "one",
                            1,
                            RowState.Added,
                            "1=one"
                        ),
                    ]
                ),
                new(
                    Removed.Id,
                    Updated.Id,
                    GraphSaveAnswer.Saved,
                    Forms(
                        "name",
                        "1=one 2=two",
                        RowState.Removed,
                        "one",
                        2,
                        RowState.Updated,
                        "2=one"
                    )
                ),
                new(
                    Updated.Id,
                    Added.Id,
                    GraphSaveAnswer.Saved,
                    Forms(
                        "name",
                        "1=one",
                        RowState.Updated,
                        "moved",
                        2,
                        RowState.Added,
                        "1=moved 2=one"
                    )
                ),
                new(
                    Updated.Id,
                    Updated.Id,
                    GraphSaveAnswer.Saved,
                    Forms(
                        "name",
                        "1=one 2=two",
                        RowState.Updated,
                        "moved",
                        2,
                        RowState.Updated,
                        "1=moved 2=one"
                    )
                ),
                new(
                    kept.Id,
                    Added.Id,
                    GraphSaveAnswer.RefusedByDatabase,
                    [
                        .. Forms("name", "1=one", RowState.Unchanged, "one", 2, RowState.Added, ""),
                        .. Forms("key", "1=one", RowState.Unchanged, "one", 1, RowState.Added, ""),
                    ]
                ),
                new(
                    kept.Id,
                    Updated.Id,
                    GraphSaveAnswer.RefusedByDatabase,
                    Forms("name", "1=one 2=two", RowState.Unchanged, "one", 2, RowState.Updated, "")
                ),
            ]
        );

        static IReadOnlyList<GraphSaveForm> Forms(
            string what,
            string seed,
            RowState giver,
            string giverName,
            int takerId,
            RowState taker,
            string stored
        ) =>
            [
                .. new[] { true, false }.Select(takerFirst => new GraphSaveForm(
                    $"{what}-{(takerFirst ? "taker-first" : "giver-first")}",
                    seed,
                    () =>
                    {
                        var giving = Shelf(1, giverName, giver);
                        var taking = Shelf(takerId, "one", taker);
                        return takerFirst ? [taking, giving] : [giving, taking];
                    },
                    stored
                )),
            ];
    }
}
