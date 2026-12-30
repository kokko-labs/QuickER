using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>EditModel の居場所の列の自己参照の世界（<c>QueryFixture.g.cs</c> の nodes・インメモリ）</summary>
/// <remarks>根は、木の一番上の行 1 つ。</remarks>
internal sealed class PlSelfReferenceWorld : PlWorld
{
    private readonly InMemoryDataStore _store = new();
    private readonly NodeMapper _mapper = new();

    // キーを打ち替えた行の、元の Id
    private readonly Dictionary<EditModelBaseCore, string> _named = new(
        ReferenceEqualityComparer.Instance
    );

    // 1 つの行の保存なら NodeEntity、一覧の保存なら List<NodeEntity>
    private object? _saved;

    /// <summary>世界を作る</summary>
    /// <param name="root">保存する根</param>
    public PlSelfReferenceWorld(string root)
        : base(root)
    {
        var entities = new Dictionary<string, NodeEntity>(StringComparer.Ordinal);

        foreach (var seed in PlSeeds.Of(PlWorldKind.SelfReference))
        {
            var entity = new NodeEntity
            {
                NodeId = NodeIdValue.Create(PlIds.KeyOf(seed.Id)),
                ParentNodeId = seed.Parent is null
                    ? null
                    : NodeIdValue.Create(PlIds.KeyOf(seed.Parent)),
                Label = LabelValue.Create(PlOracle.SeedValue(seed.Id)),
            };
            entity.MarkAdded();
            _store.Put(entity);
        }

        // 店の写しを木につないで読む（最初の行の並びは親が先）
        foreach (var entity in _store.Snapshot<NodeEntity>().OrderBy(node => node.NodeId.Value))
        {
            entities[PlIds.Node(entity.NodeId.Value)] = entity;
        }

        foreach (var seed in PlSeeds.Of(PlWorldKind.SelfReference))
        {
            if (seed.Parent is { } parent)
            {
                entities[parent].Nodes.Add(entities[seed.Id]);
            }

            entities[seed.Id].MarkUnchanged();
        }

        Register(_mapper.CreateEditModel(entities[root]));
    }

    /// <inheritdoc/>
    public override object? SavedGraph => _saved;

    /// <inheritdoc/>
    public override IReadOnlyList<string> SavedRows()
    {
        var rows = new List<string>();

        switch (_saved)
        {
            case NodeEntity root:
                Walk(root);
                break;
            case List<NodeEntity> roots:
                roots.ForEach(Walk);
                break;
        }

        return rows;

        void Walk(NodeEntity node)
        {
            rows.Add(PlIds.Node(node.NodeId.Value));

            foreach (var child in node.Nodes)
            {
                Walk(child);
            }
        }
    }

    /// <inheritdoc/>
    public override bool HasChanges() => Model(Root).HasGraphChanges();

    /// <inheritdoc/>
    public override IReadOnlyList<(string Row, string? Parent, bool UnderRemoved)> VisibleRows()
    {
        var result = new List<(string, string?, bool)>();
        Walk(Model(Root), null, underRemoved: false);
        return result;

        void Walk(NodeEditModel node, string? parent, bool underRemoved)
        {
            result.Add((IdOf(node), parent, underRemoved));

            foreach (var child in node.Nodes)
            {
                Walk(child, IdOf(node), underRemoved || node.IsRemoved);
            }
        }
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyDictionary<string, PlStored>> ReadStoreAsync() =>
        Task.FromResult<IReadOnlyDictionary<string, PlStored>>(
            _store
                .Snapshot<NodeEntity>()
                .ToDictionary(
                    node => PlIds.Node(node.NodeId.Value),
                    node => new PlStored(
                        node.ParentNodeId is { } parent ? PlIds.Node(parent.Value) : null,
                        node.Label.Value
                    ),
                    StringComparer.Ordinal
                )
        );

    /// <inheritdoc/>
    protected override IPlList CreateList(char table, IReadOnlyList<string>? rows) =>
        Wrap(rows is null ? [] : new EditModelCollection<NodeEditModel>(rows.Select(Model)));

    /// <inheritdoc/>
    protected override IPlList LoadList(IReadOnlyList<string> rows) =>
        throw new NotSupportedException("読み直した一覧は 3 階層の世界だけが作る");

    /// <inheritdoc/>
    protected override void CreateRow(string row, string? parent)
    {
        var node = _mapper.CreateEditModel();
        node.BindingNodeId = PlIds.KeyOf(row).ToString(CultureInfo.InvariantCulture);
        node.BindingParentNodeId = PlIds.KeyOf(parent!).ToString(CultureInfo.InvariantCulture);
        node.BindingLabel = PlOracle.SeedValue(row);
        Register(node);
    }

    /// <inheritdoc/>
    protected override void EditKey(string row, int key)
    {
        var node = Model(row);
        _named[node] = row;
        node.BindingNodeId = key.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    protected override void AssignList(string parent, string list) =>
        Model(parent).Nodes = ((PlList<NodeEditModel>)Lists[list]).Inner;

    /// <inheritdoc/>
    protected override void AssignSingle(string parent, string? row) =>
        throw new NotSupportedException("自己参照の世界は単一の子を持たない");

    /// <inheritdoc/>
    protected override Task SaveAsync() => SaveRowAsync(Root);

    /// <inheritdoc/>
    protected override async Task SaveRowAsync(string row)
    {
        var entity = _mapper.CreateEntity(Model(row), includeRemoved: true);
        _saved = entity;
        await new InMemoryNodeRepository(_store).SaveAsync(entity);
    }

    /// <inheritdoc/>
    protected override void AcceptSavedRow(string row) =>
        _mapper.AcceptSaved(Model(row), (NodeEntity)_saved!);

    /// <inheritdoc/>
    protected override void AcceptSaved() => _mapper.AcceptSaved(Model(Root), (NodeEntity)_saved!);

    /// <inheritdoc/>
    protected override async Task SaveListAsync(string list)
    {
        var entities = _mapper.CreateEntities(
            ((PlList<NodeEditModel>)Lists[list]).Inner,
            includeRemoved: true
        );
        _saved = entities;
        await new InMemoryNodeRepository(_store).SaveAsync(entities);
    }

    /// <inheritdoc/>
    protected override void AcceptList(string list) =>
        throw new NotSupportedException("見せる一覧の保存は族「持ち主」だけが作る");

    /// <inheritdoc/>
    protected override void AcceptChanges(bool includeChildren) =>
        Model(Root).AcceptChanges(includeChildren);

    /// <summary>行と、その下を登録する</summary>
    private void Register(NodeEditModel node)
    {
        var id = IdOf(node);
        Rows[id] = new PlRow(
            node,
            key => node.BindingParentNodeId = key,
            value => node.BindingLabel = value
        );
        Lists[PlIds.ChildList('n', id)] = Wrap(node.Nodes);

        foreach (var child in node.Nodes)
        {
            Register(child);
        }
    }

    /// <summary>行の EditModel</summary>
    private NodeEditModel Model(string row) => (NodeEditModel)((PlRow)Rows[row]).Model;

    /// <summary>一覧を口に包む</summary>
    private PlList<NodeEditModel> Wrap(EditModelCollection<NodeEditModel> list) =>
        new(list, Model, IdOf);

    /// <summary>EditModel の行の Id</summary>
    private string IdOf(NodeEditModel node) =>
        _named.TryGetValue(node, out var row) ? row : PlIds.Node(node.NodeId!.Value);
}
