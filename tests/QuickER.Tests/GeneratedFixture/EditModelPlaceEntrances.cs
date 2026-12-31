using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の行に起きる出来事</summary>
internal enum PlEvent
{
    /// <summary>行の状態も、どの一覧に居るかも変えない</summary>
    None,

    /// <summary>新しい行を作った</summary>
    Created,

    /// <summary>店の行を読み込んだ</summary>
    Loaded,

    /// <summary>値を変えた</summary>
    ValueChanged,

    /// <summary>削除の印を付けた</summary>
    MarkedRemoved,

    /// <summary>新しい行だと言い切った</summary>
    AssertedAdded,

    /// <summary>保存済みの行だと言い切った</summary>
    AssertedUnchanged,

    /// <summary>行の編集を始めた</summary>
    EditBegun,

    /// <summary>行の編集を取り消した</summary>
    EditCanceled,

    /// <summary>行の編集を終えた</summary>
    EditEnded,

    /// <summary>一覧か、単一の子の置き場所へ入れた</summary>
    Entered,

    /// <summary>一覧から外した</summary>
    TakenOut,

    /// <summary>一覧を空にしたか、単一の子を手放した（削除ではない）</summary>
    Cleared,

    /// <summary>親の一覧を、別の一覧に差し替えた（削除ではない）</summary>
    ListReplaced,

    /// <summary>保存する実体を組み立てた</summary>
    Built,

    /// <summary>保存の結果（書いた・消した・飛ばした・届かなかった）を受け入れた</summary>
    SaveAccepted,

    /// <summary>保存の結果を見ずに、全部を受け入れた</summary>
    ChangesAccepted,

    /// <summary>外した行の分だけを片づけた</summary>
    RemovedAccepted,
}

/// <summary>EditModel の公開の口 1 つについての宣言（手がある・状態を変えない・作らない のちょうど 1 つ）</summary>
/// <param name="Entrance">口の署名（<see cref="PlEntrances.Collect"/> の表記）</param>
/// <param name="Events">
/// その口が行へ起こす出来事（行の状態を変えないと分かっている口は <see cref="PlEvent.None"/>。理由だけの口は空）
/// </param>
/// <param name="Hands">その口を通す手（<see cref="PlOp"/> か、操作の列のエンジンの <see cref="EmMove"/>・<see cref="EmAccept"/>。手が無ければ空）</param>
/// <param name="Reason">状態を変えない理由か、作らない理由（手があれば null）</param>
/// <param name="Guard">作らない口を見ているテストのクラス（手があるか、状態を変えなければ null）</param>
internal sealed record PlEntrance(
    string Entrance,
    IReadOnlyList<PlEvent> Events,
    IReadOnlyList<Enum> Hands,
    string? Reason,
    string? Guard
)
{
    /// <summary>移す前の親が行を引き取るかの答え（<see cref="PlEntrances.MovesWaiting"/> の出来事を起こす口だけが持つ）</summary>
    public PlWaiting? Waiting { get; init; }
}

/// <summary>移す前の親が、別の親へ移してある保存済みの行の削除を引き取るかを、口が決め直すかの答え</summary>
/// <param name="Columns">その口の手を通す列（手がある口は 1 つ以上）</param>
/// <param name="Reason">決め直さない理由（決め直すなら null）</param>
internal sealed record PlWaiting(IReadOnlyList<PlColumn> Columns, string? Reason);

/// <summary>居場所の列の水準 1 つ</summary>
/// <param name="Family">族の名前</param>
/// <param name="Factor">因子</param>
/// <param name="Level">水準</param>
internal sealed record PlColumn(string Family, string Factor, string Level)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Family}/{Factor}/{Level}";
}

/// <summary>EditModel の公開の口の全部と、総当たりの手の対応</summary>
/// <remarks>
/// <para>
/// 母集団は、状態を変えそうな口に絞らない公開の口の全部。絞ると、足した口を見落とす。ランタイムのパッケージの型（生成フィクスチャでは
/// <c>internal</c> になる基盤の口も公開）と、生成される側（EditModel の列とナビゲーション・Mapper）から集める。
/// </para>
/// <para>
/// 明示的なインターフェイスの実装（<c>IList.Add</c> など）は集めない。集めた公開の口へ渡すだけの BCL のコードで、別の入口にならない。
/// </para>
/// </remarks>
internal static class PlEntrances
{
    /// <summary>宣言</summary>
    public static IReadOnlyList<PlEntrance> Declarations { get; } =
    [
        // 一覧（ランタイムの型が宣言する口）
        Hand("EditModelCollection<T>.ctor()", [PlEvent.None], PlOp.NewList),
        Hand("EditModelCollection<T>.ctor(IEnumerable<T>)", [PlEvent.Entered], PlOp.NewListOf) with
        {
            Waiting = Keeps(
                "親の無い一覧へ見せるだけで、行の下にも上にも親を足さない",
                At(PlFamilies.Moves, PlFamilies.View, "before-move")
            ),
        },
        Hand(
            "EditModelCollection<T>.OwnerModel { get; set; }",
            [PlEvent.ListReplaced],
            PlOp.AssignList,
            PlOp.AssignEmptyList
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Entrance, "list-give-first")),
        },
        Hand(
            "EditModelCollection<T>.AcceptChanges(Boolean)",
            [PlEvent.ChangesAccepted],
            PlOp.AcceptChanges
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Accept, "AcceptChanges")),
        },
        Hand(
            "EditModelCollection<T>.AcceptRemoved()",
            [PlEvent.RemovedAccepted],
            PlOp.AcceptRemoved
        ) with
        {
            Waiting = Keeps(
                "その一覧が待つ行を手放すだけで、行の居場所も上の行の状態も変えない",
                At(PlFamilies.Owners, PlFamilies.Cleanup, "V.AcceptRemoved")
            ),
        },
        Hand(
            "EditModelCollection<T>.AddRange(IEnumerable<T>)",
            [PlEvent.Entered],
            PlOp.AddRange
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Entrance, "remove-add-range")),
        },
        Hand(
            "EditModelCollection<T>.InsertRange(Int32, IEnumerable<T>)",
            [PlEvent.Entered],
            PlOp.InsertRange
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Entrance, "remove-insert-range")),
        },
        Hand("EditModelCollection<T>.RemoveAll()", [PlEvent.TakenOut], PlOp.RemoveAll) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "all")),
        },
        Hand(
            "EditModelCollection<T>.RemoveRange(Int32, Int32)",
            [PlEvent.TakenOut],
            PlOp.RemoveRange
        ) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "range")),
        },
        Reads("EditModelCollection<T>.RemovedItems { get; }"),
        Reads("EditModelCollection<T>.HasChanges { get; }"),
        Errors("EditModelCollection<T>.CollectErrors(Boolean)"),
        Errors("EditModelCollection<T>.Validate(Boolean)"),
        SameListMove("EditModelCollection<T>.MoveTo(T, Int32)"),
        // 一覧（BCL から継承した口）
        SameListMove("ObservableCollection<T>.Move(Int32, Int32)"),
        Subscribes("ObservableCollection<T>.CollectionChanged"),
        Hand("Collection<T>.Add(T)", [PlEvent.Entered], PlOp.Add) with
        {
            Waiting = Settles(
                At(PlFamilies.Moves, PlFamilies.Entrance, "remove-add"),
                At(PlFamilies.Moves, PlFamilies.After, "parent-remove-add")
            ),
        },
        Hand("Collection<T>.Clear()", [PlEvent.Cleared], PlOp.Clear) with
        {
            Waiting = Keeps(
                "画面から降ろすだけで、削除ではない（移す前の親を降ろしても、待つ一覧は変わらない）",
                At(PlFamilies.Origins, PlFamilies.Source, "clear"),
                At(PlFamilies.Origins, PlFamilies.Source, "clear-orders")
            ),
        },
        Hand("Collection<T>.Remove(T)", [PlEvent.TakenOut], PlOp.Remove) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "remove")),
        },
        Hand(
            "Collection<T>.Item[Int32] { get; set; }",
            [PlEvent.TakenOut, PlEvent.Entered],
            PlOp.SetItem
        ) with
        {
            Waiting = Settles(
                At(PlFamilies.Moves, PlFamilies.Entrance, "remove-set-item"),
                At(PlFamilies.Origins, PlFamilies.Kill, "set-item")
            ),
        },
        NotMade(
            "Collection<T>.Insert(Int32, T)",
            [PlEvent.Entered],
            "Add と同じ InsertItem を、位置を変えて呼ぶ BCL の口。位置を渡す入口は InsertRange の手が通す",
            nameof(EditModelScenarioTables)
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Entrance, "remove-add")),
        },
        NotMade(
            "Collection<T>.RemoveAt(Int32)",
            [PlEvent.TakenOut],
            "Remove と同じ RemoveItem を、位置で呼ぶ BCL の口。位置で外す入口は RemoveRange の手が通す",
            nameof(EditModelLifecycleTests)
        ) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "remove")),
        },
        Reads("Collection<T>.Count { get; }"),
        Reads("Collection<T>.Contains(T)"),
        Reads("Collection<T>.CopyTo(T[], Int32)"),
        Reads("Collection<T>.GetEnumerator()"),
        Reads("Collection<T>.IndexOf(T)"),
        // 行（ランタイムの型が宣言する口）
        Hand("EditModelBaseCore.RemoveFromParent()", [PlEvent.TakenOut], PlOp.RemoveFromParent) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "from-parent")),
        },
        Hand(
            "EditModelBaseCore.MarkRemoved()",
            [PlEvent.MarkedRemoved],
            PlOp.MarkRemoved,
            EmMove.MarkRemoved
        ) with
        {
            Waiting = Settles(At(PlFamilies.Origins, PlFamilies.Kill, "mark")),
        },
        Hand(
            "EditModelBaseCore.MarkAdded()",
            [PlEvent.AssertedAdded],
            PlOp.MarkAdded,
            EmMove.MarkTargetAdded
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.After, "revive")),
        },
        Hand(
            "EditModelBaseCore.MarkUnchanged()",
            [PlEvent.AssertedUnchanged],
            PlOp.MarkUnchanged
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.After, "revive")),
        },
        Hand(
            "EditModelBaseCore.AcceptChanges(Boolean)",
            [PlEvent.ChangesAccepted],
            PlOp.AcceptChanges,
            PlOp.AcceptChangesOnly,
            PlOp.AcceptRowChanges,
            PlOp.AcceptRowChangesOnly,
            EmAccept.AcceptChanges
        ) with
        {
            Waiting = Settles(
                At(PlFamilies.Moves, PlFamilies.Accept, "AcceptChanges"),
                At(PlFamilies.Moves, PlFamilies.Accept, "AcceptChangesOnly")
            ),
        },
        Hand(
            "EditModelBaseCore.BeginEdit()",
            [PlEvent.EditBegun],
            PlOp.BeginEdit,
            EmMove.BeginEditCancel,
            EmMove.BeginMark
        ),
        Hand(
            "EditModelBaseCore.CancelEdit()",
            [PlEvent.EditCanceled],
            PlOp.CancelEdit,
            EmMove.BeginEditCancel,
            EmMove.CancelEdit
        ) with
        {
            Waiting = Settles(At(PlFamilies.Aways, PlFamilies.Hand, "edit-mark-added-cancel-back")),
        },
        Hand("EditModelBaseCore.EndEdit()", [PlEvent.EditEnded], EmMove.MoveToOtherParent),
        Hand("EditModelBaseCore.MarkUpdated()", [PlEvent.ValueChanged], PlOp.Edit, EmMove.Edit),
        Hand(
            "EditModelBaseCore.RowState { get; set; }",
            [
                PlEvent.MarkedRemoved,
                PlEvent.AssertedAdded,
                PlEvent.AssertedUnchanged,
                PlEvent.ValueChanged,
            ],
            PlOp.AssignAdded,
            PlOp.AssignUnchanged,
            PlOp.AssignUpdated,
            EmMove.MarkRemoved
        ) with
        {
            Waiting = Settles(At(PlFamilies.Aways, PlFamilies.Hand, "assign-unchanged")),
        },
        Hand("EditModelBaseCore.Owner { get; }", [PlEvent.None], PlOp.Add, PlOp.Remove),
        Hand(
            "EditModelBaseCore.SetParentModel(EditModelBaseCore)",
            [PlEvent.Entered],
            PlOp.Add,
            PlOp.AssignList,
            PlOp.AssignSingle
        ) with
        {
            Waiting = Settles(
                At(PlFamilies.Moves, PlFamilies.Entrance, "remove-add"),
                At(PlFamilies.Moves, PlFamilies.Entrance, "list-give-first")
            ),
        },
        SameListMove("EditModelBaseCore.MoveToFirst()"),
        SameListMove("EditModelBaseCore.MoveToLast()"),
        SameListMove("EditModelBaseCore.MoveToNext()"),
        SameListMove("EditModelBaseCore.MoveToPrevious()"),
        Loads("EditModelBaseCore.BeginLoad()", nameof(EditModelLifecycleTests)),
        Loads("EditModelBaseCore.EndLoad()", nameof(EditModelLifecycleTests)),
        Loads("EditModelBaseCore.ExecuteLoad(Action)", nameof(EditModelLifecycleTests)),
        NotMade(
            "EditModelBaseCore.RevertInput()",
            [PlEvent.None],
            "入力文字列とエラーを確定値から作り直す口で、行を持つ一覧を引数にも結果にも持たない。居場所と組にした列は作っていない",
            nameof(EditModelLifecycleTests)
        ),
        Reads("EditModelBaseCore.ParentModel { get; }"),
        Reads("EditModelBaseCore.HasChanges { get; }"),
        Reads("EditModelBaseCore.HasErrors { get; }"),
        Reads("EditModelBaseCore.HasGraphChanges(Boolean)"),
        Reads("EditModelBaseCore.IsAdded { get; }"),
        Reads("EditModelBaseCore.IsEditing { get; }"),
        Reads("EditModelBaseCore.IsFirstInParent { get; }"),
        Reads("EditModelBaseCore.IsLastInParent { get; }"),
        Reads("EditModelBaseCore.IsRemoved { get; }"),
        Reads("EditModelBaseCore.IsUpdated { get; }"),
        Reads("EditModelBaseCore.IndexInParent { get; }"),
        Reads("EditModelBaseCore.UniquenessConstraints { get; }"),
        Reads("EditModelBaseCore.GetNext()"),
        Reads("EditModelBaseCore.GetPrevious()"),
        Reads("EditModelBaseCore<TSelf>.ParentCollection { get; }"),
        Reads("EditModelBaseCore<TSelf>.GetNext()"),
        Reads("EditModelBaseCore<TSelf>.GetPrevious()"),
        Errors("EditModelBaseCore.CollectErrors(Boolean)"),
        Errors("EditModelBaseCore.GetErrors(String)"),
        Errors("EditModelBaseCore.Validate(Boolean)"),
        Errors("EditModelBaseCore.ClearDuplicateErrors()"),
        Errors("EditModelBaseCore.ClearDuplicateErrors(DuplicateErrorSource)"),
        Errors("EditModelBaseCore.SetDuplicateError(String, String, DuplicateErrorSource)"),
        Errors(
            "EditModelBaseCore.RegisterDuplicateError(IReadOnlyList<String>, String, DuplicateErrorSource)"
        ),
        Errors(
            "EditModelBaseCore<TSelf>.RegisterDuplicateError(IReadOnlyList<String>, String, DuplicateErrorSource)"
        ),
        Subscribes("EditModelBaseCore.PropertyChanged"),
        Subscribes("EditModelBaseCore.ErrorsChanged"),
        // Mapper（ランタイムの型が宣言する口）
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.AcceptSaved(TEditModel, TEntity, Boolean)",
            [PlEvent.SaveAccepted],
            PlOp.AcceptSaved,
            EmAccept.AcceptSaved,
            EmAccept.AcceptSavedSkippingDeletes
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Accept, "AcceptSaved")),
        },
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.AcceptSaved(EditModelCollection<TEditModel>, IEnumerable<TEntity>, Func<TEntity, Boolean>)",
            [PlEvent.SaveAccepted],
            PlOp.AcceptSaved,
            EmAccept.AcceptSavedInTwoSaves
        ) with
        {
            Waiting = Settles(At(PlFamilies.Moves, PlFamilies.Accept, "AcceptSaved")),
        },
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEntity(TEditModel, Boolean)",
            [PlEvent.Built],
            PlOp.Save,
            EmMove.SaveBuild,
            EmMove.DisplayBuild
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEntities(EditModelCollection<TEditModel>, Boolean)",
            [PlEvent.Built],
            PlOp.Save
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.ApplyToEntity(TEditModel, TEntity, Boolean)",
            [PlEvent.Built],
            PlOp.Save,
            EmMove.SaveBuild,
            EmMove.DisplayBuild
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModels(IEnumerable<TEntity>)",
            [PlEvent.Loaded],
            PlOp.LoadList
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModels(IEnumerable<TEntity>, EditModelLoadContext)",
            [PlEvent.Loaded],
            PlOp.LoadList
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModel(TEntity, EditModelLoadContext)",
            [PlEvent.Loaded],
            PlOp.LoadList
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModel()",
            [PlEvent.Created],
            PlOp.NewRow,
            PlOp.NewRowWithoutKey
        ),
        Loads(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModel(TEntity)",
            nameof(EditModelScenarioTables)
        ),
        Loads(
            "MapperBaseCore<TEntity, TEditModel>.ApplyToEditModel(TEntity, TEditModel)",
            nameof(EditModelScenarioTables)
        ),
        Loads(
            "MapperBaseCore<TEntity, TEditModel>.ApplyToEditModel(TEntity, TEditModel, EditModelLoadContext)",
            nameof(EditModelScenarioTables)
        ),
        Loads(
            "MapperBaseCore<TEntity, TEditModel>.LoadChildEditModel(TEntity, EditModelLoadContext)",
            nameof(EditModelScenarioTables)
        ),
        Loads(
            "MapperBaseCore<TEntity, TEditModel>.LoadParentEditModel(TEntity, String, Func<TEntity, Object>, EditModelLoadContext)",
            nameof(EditModelScenarioTables)
        ),
        BuildsForDisplay("MapperBaseCore<TEntity, TEditModel>.CreateEntity()"),
        BuildsForDisplay("MapperBaseCore<TEntity, TEditModel>.CreateDisplayEntity(TEditModel)"),
        BuildsForDisplay(
            "MapperBaseCore<TEntity, TEditModel>.CreateDisplayEntity(TEditModel, DisplayEntityContext)"
        ),
        BuildsForDisplay(
            "MapperBaseCore<TEntity, TEditModel>.CreateDisplayEntities(IEnumerable<TEditModel>)"
        ),
        BuildsForDisplay(
            "MapperBaseCore<TEntity, TEditModel>.CreateDisplayEntities(IEnumerable<TEditModel>, DisplayEntityContext)"
        ),
        BuildsForDisplay(
            "MapperBaseCore<TEntity, TEditModel>.CreateDisplayParentEntity(TEditModel, String, Func<TEditModel, Object>, DisplayEntityContext)"
        ),
        // 生成される EditModel（一覧・列は形で 1 つにまとめ、単一のナビゲーションは子か親かで意味が違うので名指しする）
        Hand(
            "生成：子の一覧の setter",
            [PlEvent.ListReplaced],
            PlOp.AssignList,
            PlOp.AssignEmptyList
        ) with
        {
            Waiting = Settles(
                At(PlFamilies.Moves, PlFamilies.Entrance, "list-give-first"),
                At(PlFamilies.Origins, PlFamilies.Source, "replace-orders")
            ),
        },
        Hand(
            "生成：列の入力文字列の setter",
            [PlEvent.ValueChanged],
            PlOp.Edit,
            PlOp.EditKey,
            PlOp.SetForeignKey,
            EmMove.Edit
        ),
        Hand(
            "生成：単一の子 CustomerEditModel.CustomerProfile の setter",
            [PlEvent.Cleared, PlEvent.Entered],
            PlOp.AssignSingle,
            PlOp.ClearSingle
        ) with
        {
            Waiting = Keeps(
                "1 対 1 の欄は消すのを待つ一覧を持たないので、移す前の親は引き取らず、行は店に残る",
                At(PlFamilies.Moves, PlFamilies.Entrance, "single-give-first")
            ),
        },
        ParentReference("OrderEditModel.Customer"),
        ParentReference("OrderLineEditModel.Order"),
        ParentReference("CustomerProfileEditModel.Customer"),
        ParentReference("NodeEditModel.ParentNode"),
    ];

    /// <summary>行の居場所か、行の上の親の状態を変える出来事（起こす口は、引き取りを決め直すかを必ず答える）</summary>
    /// <remarks>
    /// 引き取りは、移した先の親が捨てられたときに始まり、戻るか保存されたときに終わる。どちらも、ここに並べた出来事でしか起きない。
    /// </remarks>
    public static IReadOnlySet<PlEvent> MovesWaiting { get; } =
        new HashSet<PlEvent>
        {
            PlEvent.Entered,
            PlEvent.TakenOut,
            PlEvent.MarkedRemoved,
            PlEvent.AssertedAdded,
            PlEvent.AssertedUnchanged,
            PlEvent.EditCanceled,
            PlEvent.Cleared,
            PlEvent.ListReplaced,
            PlEvent.SaveAccepted,
            PlEvent.ChangesAccepted,
            PlEvent.RemovedAccepted,
        };

    /// <summary>公開の口の署名の全部</summary>
    public static IReadOnlyList<string> Collect() =>
        [
            .. new[]
            {
                typeof(QuickER.Runtime.EditModelCollection<>),
                typeof(System.Collections.ObjectModel.ObservableCollection<>),
                typeof(System.Collections.ObjectModel.Collection<>),
                typeof(QuickER.Runtime.EditModelBaseCore),
                typeof(QuickER.Runtime.EditModelBaseCore<>),
                typeof(QuickER.Runtime.MapperBaseCore<,>),
            }
                .SelectMany(DeclaredOf)
                .Concat(GeneratedEditModels().SelectMany(GeneratedSettersOf))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>居場所の列と操作の列のどれかが流す手</summary>
    public static IReadOnlySet<Enum> UsedHands()
    {
        var used = new HashSet<Enum>();

        foreach (var family in PlFamilies.All)
        {
            foreach (var run in family.Scopes.SelectMany(family.Runs))
            {
                used.UnionWith(run.Steps.Select(step => (Enum)step.Op));
            }
        }

        foreach (var run in EditModelOpGroups.All.SelectMany(EditModelOpSequence.Runs))
        {
            used.UnionWith([run.Move1, run.Move2, run.Stage2Move, run.AfterRestore, run.Accept]);
        }

        return used;
    }

    /// <summary>口と宣言の食い違い（宣言の無い口・実在しない口・2 つある宣言・1 つに決まらない宣言・どの列も流さない手）</summary>
    /// <param name="entrances">実在する口の署名</param>
    /// <param name="declarations">宣言</param>
    /// <param name="used">列が流す手</param>
    public static IReadOnlyList<string> Problems(
        IReadOnlyList<string> entrances,
        IReadOnlyList<PlEntrance> declarations,
        IReadOnlySet<Enum> used
    )
    {
        var declared = declarations.Select(item => item.Entrance).ToList();
        return
        [
            .. entrances
                .Except(declared, StringComparer.Ordinal)
                .Select(entrance =>
                    $"宣言の無い口: {entrance}（総当たりの手を足すか、状態を変えない・作らない理由を宣言する）"
                ),
            .. declared
                .Except(entrances, StringComparer.Ordinal)
                .Select(entrance => $"実在しない口の宣言: {entrance}"),
            .. declared
                .GroupBy(entrance => entrance, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => $"宣言が 2 つ以上ある口: {group.Key}"),
            .. declarations
                .Where(item => (item.Hands.Count > 0) == (item.Reason is not null))
                .Select(item => $"手と理由のちょうど一方を持たない宣言: {item.Entrance}"),
            .. declarations
                .Where(item =>
                    (item.Hands.Count > 0 || item.Guard is not null) != (item.Events.Count > 0)
                )
                .Select(item =>
                    $"出来事の欄が空か、理由だけの口に出来事がある宣言: {item.Entrance}（行へ起こす出来事を PlEvent で答える）"
                ),
            .. Enum.GetValues<PlEvent>()
                .Except(declarations.SelectMany(item => item.Events))
                .Select(item => $"どの口も起こさない出来事: {item}"),
            .. declarations.SelectMany(item =>
                item.Hands.Where(hand => !used.Contains(hand))
                    .Select(hand =>
                        $"どの列も流さない手: {item.Entrance} の {hand.GetType().Name}.{hand}"
                    )
            ),
        ];
    }

    /// <summary>
    /// 引き取りの答えの食い違い（答えの無い口・要らない答え・列を名指さない口・無い水準・口の手を流さない列）
    /// </summary>
    /// <param name="declarations">宣言</param>
    /// <param name="handsOf">水準を含む列が流す手（水準が無ければ null）</param>
    public static IReadOnlyList<string> WaitingProblems(
        IReadOnlyList<PlEntrance> declarations,
        Func<PlColumn, IReadOnlySet<Enum>?> handsOf
    )
    {
        var problems = new List<string>();

        foreach (var item in declarations)
        {
            var needed = item.Events.Any(MovesWaiting.Contains);

            if (item.Waiting is not { } waiting)
            {
                if (needed)
                {
                    problems.Add(
                        $"引き取りの答えが無い口: {item.Entrance}（移す前の親が行を引き取るかを決め直すなら Settles、決め直さないなら理由つきの Keeps で答える）"
                    );
                }

                continue;
            }

            if (!needed)
            {
                problems.Add($"引き取りに関わらない口の答え: {item.Entrance}");
            }

            if (waiting.Columns.Count == 0)
            {
                problems.Add($"引き取りの答えが列を名指さない口: {item.Entrance}");
            }

            foreach (var column in waiting.Columns)
            {
                if (handsOf(column) is not { } hands)
                {
                    problems.Add($"引き取りの答えが名指す水準が無い: {item.Entrance} の {column}");
                }
                else if (item.Hands.Count > 0 && !item.Hands.Any(hands.Contains))
                {
                    problems.Add(
                        $"引き取りの答えが名指す列が、口の手を流さない: {item.Entrance} の {column}"
                    );
                }
            }
        }

        return problems;
    }

    /// <summary>居場所の列のうち、水準を含む列が流す手（族か水準が無いか、列が 1 本も無ければ null）</summary>
    public static IReadOnlySet<Enum>? HandsOf(PlColumn column)
    {
        if (PlFamilies.All.SingleOrDefault(family => family.Name == column.Family) is not { } found)
        {
            return null;
        }

        var hands = found
            .Scopes.SelectMany(found.Runs)
            .Where(run => run.Assignment.GetValueOrDefault(column.Factor) == column.Level)
            .SelectMany(run => run.Steps)
            .Select(step => (Enum)step.Op)
            .ToHashSet();
        return hands.Count == 0 ? null : hands;
    }

    /// <summary>引き取りを決め直す口の答え</summary>
    private static PlWaiting Settles(params PlColumn[] columns) => new(columns, null);

    /// <summary>引き取りを決め直さない口の答え</summary>
    private static PlWaiting Keeps(string reason, params PlColumn[] columns) =>
        new(columns, reason);

    /// <summary>居場所の列の水準</summary>
    private static PlColumn At(PlFamily family, string factor, string level) =>
        new(family.Name, factor, level);

    /// <summary>手がある口</summary>
    private static PlEntrance Hand(
        string entrance,
        IReadOnlyList<PlEvent> events,
        params Enum[] hands
    ) => new(entrance, events, hands, null, null);

    /// <summary>読むだけの口</summary>
    private static PlEntrance Reads(string entrance) =>
        new(entrance, [], [], "行と一覧の今の状態を答えるだけで、書かない", null);

    /// <summary>エラーだけを扱う口</summary>
    private static PlEntrance Errors(string entrance) =>
        new(entrance, [], [], "検証とエラーの枠だけを扱い、行の状態と一覧を書かない", null);

    /// <summary>購読の口</summary>
    private static PlEntrance Subscribes(string entrance) =>
        new(entrance, [], [], "通知を購読するだけで、行の状態と一覧を書かない", null);

    /// <summary>保存しない実体を組む口</summary>
    private static PlEntrance BuildsForDisplay(string entrance) =>
        new(entrance, [], [], "表示用か空の実体を新しく作り、EditModel を書かない", null);

    /// <summary>作らない口</summary>
    private static PlEntrance NotMade(
        string entrance,
        IReadOnlyList<PlEvent> events,
        string reason,
        string guard
    ) => new(entrance, events, [], reason, guard);

    /// <summary>同じ一覧の中で並びを変える口</summary>
    private static PlEntrance SameListMove(string entrance) =>
        NotMade(
            entrance,
            [PlEvent.None],
            "同じ一覧の中で並びだけを変える口で、行はその一覧に居たまま（持ち主と削除の予定の列に、新しい居場所を足さない）",
            nameof(EditModelLifecycleTests)
        );

    /// <summary>読み込みの口</summary>
    private static PlEntrance Loads(string entrance, string guard) =>
        NotMade(
            entrance,
            [PlEvent.Loaded],
            "読み込みの途中の口か、既にある行への読み直しで、列の始まりより前の手。居場所を変えた後の読み直しは作っていない",
            guard
        );

    /// <summary>親参照のナビゲーションの setter</summary>
    private static PlEntrance ParentReference(string property) =>
        NotMade(
            $"生成：単一の子 {property} の setter",
            [PlEvent.None],
            "Include で読んだ親を載せる表示用のプロパティで、行を親の下へ入れない",
            nameof(EditModelScenarioTables)
        );

    /// <summary>型が自分で宣言する公開の口</summary>
    private static IEnumerable<string> DeclaredOf(Type type)
    {
        const BindingFlags Flags =
            BindingFlags.Public
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;
        var owner = NameOf(type);

        // 一覧の基底のコンストラクタは、派生のコンストラクタだけが呼ぶ
        if (type.Namespace != typeof(System.Collections.ObjectModel.Collection<>).Namespace)
        {
            foreach (var constructor in type.GetConstructors(Flags))
            {
                yield return $"{owner}.ctor({ParametersOf(constructor)})";
            }
        }

        foreach (var method in type.GetMethods(Flags).Where(method => !method.IsSpecialName))
        {
            yield return $"{owner}.{method.Name}({ParametersOf(method)})";
        }

        foreach (var property in type.GetProperties(Flags))
        {
            var index = property.GetIndexParameters();
            var accessors = string.Join(
                " ",
                new[]
                {
                    property.GetGetMethod() is null ? null : "get;",
                    property.GetSetMethod() is null ? null : "set;",
                }.Where(accessor => accessor is not null)
            );
            yield return $"{owner}.{property.Name}"
                + (index.Length == 0 ? "" : $"[{string.Join(", ", index.Select(TypeOf))}]")
                + $" {{ {accessors} }}";
        }

        foreach (var item in type.GetEvents(Flags))
        {
            yield return $"{owner}.{item.Name}";
        }
    }

    /// <summary>居場所の列の世界が使うフィクスチャの、生成された EditModel</summary>
    private static IEnumerable<Type> GeneratedEditModels() =>
        new[]
        {
            typeof(GeneratedQueryFixture.CustomerEditModel),
            typeof(GeneratedInMemoryFixture.CustomerEditModel),
        }.SelectMany(anchor =>
            anchor
                .Assembly.GetTypes()
                .Where(type =>
                    type is { IsAbstract: false, IsClass: true }
                    && type.Namespace == anchor.Namespace
                    && type.Name.EndsWith("EditModel", StringComparison.Ordinal)
                )
        );

    /// <summary>生成された EditModel の setter の形</summary>
    private static IEnumerable<string> GeneratedSettersOf(Type model) =>
        model
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.GetSetMethod() is not null)
            .Select(property =>
                property.PropertyType is { IsGenericType: true } type
                && type.Name.StartsWith("EditModelCollection", StringComparison.Ordinal)
                    ? "生成：子の一覧の setter"
                : property.PropertyType.Name.EndsWith("EditModel", StringComparison.Ordinal)
                    ? $"生成：単一の子 {model.Name}.{property.Name} の setter"
                : property.Name.StartsWith("Binding", StringComparison.Ordinal)
                    ? "生成：列の入力文字列の setter"
                : "生成：列の確定値の setter"
            );

    /// <summary>引数の型の並び</summary>
    private static string ParametersOf(MethodBase method) =>
        string.Join(", ", method.GetParameters().Select(TypeOf));

    /// <summary>引数の型の名前</summary>
    private static string TypeOf(ParameterInfo parameter) => NameOf(parameter.ParameterType);

    /// <summary>型の名前（名前空間なし・型引数つき）</summary>
    private static string NameOf(Type type) =>
        type.IsArray ? NameOf(type.GetElementType()!) + "[]"
        : type.IsGenericType
            ? type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]
                + "<"
                + string.Join(", ", type.GetGenericArguments().Select(NameOf))
                + ">"
        : type.Name;
}
