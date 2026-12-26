using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の公開の口 1 つについての宣言（手がある・状態を変えない・作らない のちょうど 1 つ）</summary>
/// <param name="Entrance">口の署名（<see cref="PlEntrances.Collect"/> の表記）</param>
/// <param name="Hands">その口を通す手（<see cref="PlOp"/> か、操作の列のエンジンの <see cref="EmMove"/>・<see cref="EmAccept"/>。手が無ければ空）</param>
/// <param name="Reason">状態を変えない理由か、作らない理由（手があれば null）</param>
/// <param name="Guard">作らない口を見ているテストのクラス（手があるか、状態を変えなければ null）</param>
internal sealed record PlEntrance(
    string Entrance,
    IReadOnlyList<Enum> Hands,
    string? Reason,
    string? Guard
);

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
        Hand("EditModelCollection<T>.ctor()", PlOp.NewList),
        Hand("EditModelCollection<T>.ctor(IEnumerable<T>)", PlOp.NewListOf),
        Hand(
            "EditModelCollection<T>.OwnerModel { get; set; }",
            PlOp.AssignList,
            PlOp.AssignEmptyList
        ),
        Hand("EditModelCollection<T>.AcceptChanges(Boolean)", PlOp.AcceptChanges),
        Hand("EditModelCollection<T>.AcceptRemoved()", PlOp.AcceptRemoved),
        Hand("EditModelCollection<T>.AddRange(IEnumerable<T>)", PlOp.AddRange),
        Hand("EditModelCollection<T>.InsertRange(Int32, IEnumerable<T>)", PlOp.InsertRange),
        Hand("EditModelCollection<T>.RemoveAll()", PlOp.RemoveAll),
        Hand("EditModelCollection<T>.RemoveRange(Int32, Int32)", PlOp.RemoveRange),
        Reads("EditModelCollection<T>.RemovedItems { get; }"),
        Reads("EditModelCollection<T>.HasChanges { get; }"),
        Errors("EditModelCollection<T>.CollectErrors(Boolean)"),
        Errors("EditModelCollection<T>.Validate(Boolean)"),
        SameListMove("EditModelCollection<T>.MoveTo(T, Int32)"),
        // 一覧（BCL から継承した口）
        SameListMove("ObservableCollection<T>.Move(Int32, Int32)"),
        Subscribes("ObservableCollection<T>.CollectionChanged"),
        Hand("Collection<T>.Add(T)", PlOp.Add),
        Hand("Collection<T>.Clear()", PlOp.Clear),
        Hand("Collection<T>.Remove(T)", PlOp.Remove),
        Hand("Collection<T>.Item[Int32] { get; set; }", PlOp.SetItem),
        NotMade(
            "Collection<T>.Insert(Int32, T)",
            "Add と同じ InsertItem を、位置を変えて呼ぶ BCL の口。位置を渡す入口は InsertRange の手が通す",
            nameof(EditModelScenarioTables)
        ),
        NotMade(
            "Collection<T>.RemoveAt(Int32)",
            "Remove と同じ RemoveItem を、位置で呼ぶ BCL の口。位置で外す入口は RemoveRange の手が通す",
            nameof(EditModelLifecycleTests)
        ),
        Reads("Collection<T>.Count { get; }"),
        Reads("Collection<T>.Contains(T)"),
        Reads("Collection<T>.CopyTo(T[], Int32)"),
        Reads("Collection<T>.GetEnumerator()"),
        Reads("Collection<T>.IndexOf(T)"),
        // 行（ランタイムの型が宣言する口）
        Hand("EditModelBaseCore.RemoveFromParent()", PlOp.RemoveFromParent),
        Hand("EditModelBaseCore.MarkRemoved()", PlOp.MarkRemoved, EmMove.MarkRemoved),
        Hand("EditModelBaseCore.MarkAdded()", PlOp.MarkAdded, EmMove.MarkTargetAdded),
        Hand("EditModelBaseCore.MarkUnchanged()", PlOp.MarkUnchanged),
        Hand(
            "EditModelBaseCore.AcceptChanges(Boolean)",
            PlOp.AcceptChanges,
            PlOp.AcceptChangesOnly,
            PlOp.AcceptRowChanges,
            EmAccept.AcceptChanges
        ),
        Hand("EditModelBaseCore.BeginEdit()", EmMove.BeginEditCancel, EmMove.BeginMark),
        Hand("EditModelBaseCore.CancelEdit()", EmMove.BeginEditCancel, EmMove.CancelEdit),
        Hand("EditModelBaseCore.EndEdit()", EmMove.MoveToOtherParent),
        Hand("EditModelBaseCore.MarkUpdated()", PlOp.Edit, EmMove.Edit),
        Hand(
            "EditModelBaseCore.RowState { get; set; }",
            PlOp.MarkRemoved,
            PlOp.MarkAdded,
            PlOp.MarkUnchanged
        ),
        Hand("EditModelBaseCore.Owner { get; set; }", PlOp.Add, PlOp.Remove),
        Hand(
            "EditModelBaseCore.SetParentModel(EditModelBaseCore)",
            PlOp.Add,
            PlOp.AssignList,
            PlOp.AssignSingle
        ),
        SameListMove("EditModelBaseCore.MoveToFirst()"),
        SameListMove("EditModelBaseCore.MoveToLast()"),
        SameListMove("EditModelBaseCore.MoveToNext()"),
        SameListMove("EditModelBaseCore.MoveToPrevious()"),
        Loads("EditModelBaseCore.BeginLoad()", nameof(EditModelLifecycleTests)),
        Loads("EditModelBaseCore.EndLoad()", nameof(EditModelLifecycleTests)),
        Loads("EditModelBaseCore.ExecuteLoad(Action)", nameof(EditModelLifecycleTests)),
        NotMade(
            "EditModelBaseCore.RevertInput()",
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
            PlOp.AcceptSaved,
            EmAccept.AcceptSaved,
            EmAccept.AcceptSavedSkippingDeletes
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.AcceptSaved(EditModelCollection<TEditModel>, IEnumerable<TEntity>, Func<TEntity, Boolean>)",
            PlOp.AcceptSaved,
            EmAccept.AcceptSavedInTwoSaves
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEntity(TEditModel, Boolean)",
            PlOp.Save,
            EmMove.SaveBuild,
            EmMove.DisplayBuild
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEntities(EditModelCollection<TEditModel>, Boolean)",
            PlOp.Save
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.ApplyToEntity(TEditModel, TEntity, Boolean)",
            PlOp.Save,
            EmMove.SaveBuild,
            EmMove.DisplayBuild
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModels(IEnumerable<TEntity>)",
            PlOp.LoadList
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModels(IEnumerable<TEntity>, EditModelLoadContext)",
            PlOp.LoadList
        ),
        Hand(
            "MapperBaseCore<TEntity, TEditModel>.CreateEditModel(TEntity, EditModelLoadContext)",
            PlOp.LoadList
        ),
        Hand("MapperBaseCore<TEntity, TEditModel>.CreateEditModel()", PlOp.NewRow),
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
        Hand("生成：子の一覧の setter", PlOp.AssignList, PlOp.AssignEmptyList),
        Hand("生成：列の入力文字列の setter", PlOp.Edit, PlOp.SetForeignKey, EmMove.Edit),
        Hand(
            "生成：単一の子 CustomerEditModel.CustomerProfile の setter",
            PlOp.AssignSingle,
            PlOp.ClearSingle
        ),
        ParentReference("OrderEditModel.Customer"),
        ParentReference("OrderLineEditModel.Order"),
        ParentReference("CustomerProfileEditModel.Customer"),
        ParentReference("NodeEditModel.ParentNode"),
    ];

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
            .. declarations.SelectMany(item =>
                item.Hands.Where(hand => !used.Contains(hand))
                    .Select(hand =>
                        $"どの列も流さない手: {item.Entrance} の {hand.GetType().Name}.{hand}"
                    )
            ),
        ];
    }

    /// <summary>手がある口</summary>
    private static PlEntrance Hand(string entrance, params Enum[] hands) =>
        new(entrance, hands, null, null);

    /// <summary>読むだけの口</summary>
    private static PlEntrance Reads(string entrance) =>
        new(entrance, [], "行と一覧の今の状態を答えるだけで、書かない", null);

    /// <summary>エラーだけを扱う口</summary>
    private static PlEntrance Errors(string entrance) =>
        new(entrance, [], "検証とエラーの枠だけを扱い、行の状態と一覧を書かない", null);

    /// <summary>購読の口</summary>
    private static PlEntrance Subscribes(string entrance) =>
        new(entrance, [], "通知を購読するだけで、行の状態と一覧を書かない", null);

    /// <summary>保存しない実体を組む口</summary>
    private static PlEntrance BuildsForDisplay(string entrance) =>
        new(entrance, [], "表示用か空の実体を新しく作り、EditModel を書かない", null);

    /// <summary>作らない口</summary>
    private static PlEntrance NotMade(string entrance, string reason, string guard) =>
        new(entrance, [], reason, guard);

    /// <summary>同じ一覧の中で並びを変える口</summary>
    private static PlEntrance SameListMove(string entrance) =>
        NotMade(
            entrance,
            "同じ一覧の中で並びだけを変える口で、行はその一覧に居たまま（持ち主と削除の予定の列に、新しい居場所を足さない）",
            nameof(EditModelLifecycleTests)
        );

    /// <summary>読み込みの口</summary>
    private static PlEntrance Loads(string entrance, string guard) =>
        NotMade(
            entrance,
            "読み込みの途中の口か、既にある行への読み直しで、列の始まりより前の手。居場所を変えた後の読み直しは作っていない",
            guard
        );

    /// <summary>親参照のナビゲーションの setter</summary>
    private static PlEntrance ParentReference(string property) =>
        NotMade(
            $"生成：単一の子 {property} の setter",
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
