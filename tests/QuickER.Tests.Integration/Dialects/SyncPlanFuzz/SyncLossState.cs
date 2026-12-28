using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>図に入らない DB の物（製品の計画は知らない。テストだけが持つ事実）</summary>
internal sealed partial class SyncLossFacts
{
    /// <summary>図に入らない物が 1 つも無い</summary>
    public static SyncLossFacts None { get; } = new();

    /// <summary>CHECK 制約（表と、式が読む列）</summary>
    public List<(string Table, IReadOnlyList<string> Columns)> Checks { get; } = [];

    /// <summary>取込の範囲の外の表へ出る外部キー（子の表と、子の列）</summary>
    public List<(string Table, IReadOnlyList<string> Columns)> OutsideForeignKeys { get; } = [];

    /// <summary>計算列（表・計算列の名前・式が読む列）</summary>
    public List<(string Table, string Name, IReadOnlyList<string> Columns)> Computed { get; } = [];

    /// <summary>既定値が使えない日付（<see cref="IsUnusableDate"/>）の列（MySQL。ほかの設定で作った表が持つ）</summary>
    public List<(string Table, string Column)> UnusableDateDefaults { get; } = [];

    /// <summary>表と同じ名前の場所を使う物のうち、取込が警告で知らせる物（ビュー）の名前</summary>
    public List<string> OtherObjects { get; } = [];

    /// <summary>表と同じ名前の場所を使う物のうち、取込が知らせない物（Oracle のシーケンスなど）の名前</summary>
    public List<string> UnreportedObjects { get; } = [];

    /// <summary>一意でない索引（表と、列の並び）</summary>
    public List<(string Table, IReadOnlyList<string> Columns)> Indexes { get; } = [];

    /// <summary><c>AUTO_INCREMENT</c> の列（表 → 列）</summary>
    public Dictionary<string, string> AutoIncrements { get; } = new(SyncLossState.Names);

    /// <summary>列を 1 つ足すと 1 行の大きさの上限を超える表</summary>
    public List<string> TablesNearRowLimit { get; } = [];

    /// <summary>図に入らない外部キーに参照されている表と、参照されている列の並び</summary>
    public List<(string Table, IReadOnlyList<string> Columns)> InboundForeignKeys { get; } = [];

    /// <summary>カタログが定義を元の文字で返さない列（表・列・取込が読む型の綴り）</summary>
    public List<(string Table, string Column, string ImportedType)> UnreadableColumns { get; } = [];

    /// <summary>カタログが返した既定値の式を、元の式へ戻せない列（表・列・カタログが返した式）</summary>
    public List<(string Table, string Column, string Expression)> UnreadableExpressions { get; } =
    [];

    /// <summary>標準でないキー（列を先頭に持つだけの索引）への参照を許すサーバーか（MySQL の設定）</summary>
    public bool AllowsNonStandardKeys { get; set; }

    /// <summary>取り込んだ図と、行が宣言した図に入らない物から事実を作る</summary>
    /// <param name="liveEntities">DB の今の図（<c>AUTO_INCREMENT</c> の列）</param>
    /// <param name="indexes">取込が落とす一意でない索引</param>
    /// <param name="hidden">図に入らない制約（外部キーの、参照されている側だけを読む）</param>
    /// <param name="defaults">取込が読んだ列の既定値</param>
    public static SyncLossFacts FromImport(
        IEnumerable<Entity> liveEntities,
        IEnumerable<(string Table, IReadOnlyList<string> Columns)>? indexes = null,
        IEnumerable<HiddenConstraint>? hidden = null,
        IEnumerable<SchemaColumnDefault>? defaults = null
    )
    {
        var facts = new SyncLossFacts();
        facts.Indexes.AddRange(indexes ?? []);
        facts.UnusableDateDefaults.AddRange(
            (defaults ?? [])
                .Where(d => IsUnusableDate(d.Expression))
                .Select(d => (d.TableName, d.ColumnName))
        );

        foreach (var constraint in hidden ?? [])
        {
            if (constraint.ReferencedTable is { } referenced)
            {
                facts.InboundForeignKeys.Add((referenced, constraint.ReferencedColumns));
            }
        }

        foreach (var entity in liveEntities)
        {
            if (entity.Columns.FirstOrDefault(c => c.IsIdentity) is { } identity)
            {
                facts.AutoIncrements.TryAdd(entity.TableName, identity.Name);
            }
        }

        return facts;
    }

    /// <summary>既定値の日付が、MySQL の既定の設定で使えないか（月か日が 0・その月に無い日）</summary>
    public static bool IsUnusableDate(string expression) =>
        DatePattern().Match(expression) is { Success: true } date
        && (
            Part(date, "month") is < 1 or > 12
            || Part(date, "day") < 1
            // 年が 0 の日付も書ける。.NET は 0 年を持たないので、うるう年の 2000 年で読む
            || Part(date, "day")
                > DateTime.DaysInMonth(
                    Part(date, "year") is var y and > 0 ? y : 2000,
                    Part(date, "month")
                )
        );

    private static int Part(Match date, string name) =>
        int.Parse(date.Groups[name].ValueSpan, CultureInfo.InvariantCulture);

    [GeneratedRegex(
        "(?<year>[0-9]{4})-(?<month>[0-9]{2})-(?<day>[0-9]{2})",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex DatePattern();

    /// <summary>列が、範囲の外へ出る外部キーの子の列か</summary>
    /// <param name="table">表</param>
    /// <param name="column">列</param>
    /// <param name="minimumColumns">数える外部キーの列の数の下限</param>
    public bool UsesOutsideForeignKey(string table, string column, int minimumColumns = 1) =>
        OutsideForeignKeys.Any(f =>
            f.Columns.Count >= minimumColumns
            && SyncLossState.Same(f.Table, table)
            && f.Columns.Contains(column, SyncLossState.Names)
        );

    /// <summary>列が、図に入らない外部キーに参照されているか</summary>
    public bool IsReferencedFromOutside(string table, string column) =>
        InboundForeignKeys.Any(f =>
            SyncLossState.Same(f.Table, table) && f.Columns.Contains(column, SyncLossState.Names)
        );

    /// <summary>表の、一意でない索引の列の並び</summary>
    public IEnumerable<IReadOnlyList<string>> IndexesOf(string table) =>
        Indexes.Where(i => SyncLossState.Same(i.Table, table)).Select(i => i.Columns);

    /// <summary>列を読む CHECK の列の並び</summary>
    public IEnumerable<IReadOnlyList<string>> ChecksOn(string table, string column) =>
        Checks
            .Where(c =>
                SyncLossState.Same(c.Table, table)
                && c.Columns.Contains(column, SyncLossState.Names)
            )
            .Select(c => c.Columns);

    /// <summary>今も在る計算列が、列を読むか（同じ計画が先に消した計算列は数えない）</summary>
    public bool IsReadByComputedColumn(string table, string column, SyncLossState state) =>
        Computed.Any(c =>
            SyncLossState.Same(c.Table, table)
            && c.Columns.Contains(column, SyncLossState.Names)
            && (state.LiveColumn(table, c.Name) is null || state.Column(table, c.Name) is not null)
        );
}

/// <summary>外部キーの定義（参照アクションと名前は比べない）</summary>
/// <param name="ChildTable">子の表</param>
/// <param name="ParentTable">親の表</param>
/// <param name="ParentColumns">親の列の並び</param>
/// <param name="ChildColumns">子の列の並び</param>
internal sealed record LossForeignKey(
    string ChildTable,
    string ParentTable,
    IReadOnlyList<string> ParentColumns,
    IReadOnlyList<string> ChildColumns
)
{
    /// <summary>外す文の外部キー</summary>
    public static LossForeignKey Of(DropForeignKeyStep step) =>
        Of(step.ChildTable, step.ParentTable, step.ColumnPairs);

    /// <summary>付ける文の外部キー</summary>
    public static LossForeignKey Of(AddForeignKeyStep step) =>
        Of(step.ChildTable, step.ParentTable, step.ColumnPairs);

    private static LossForeignKey Of(
        string child,
        string parent,
        IReadOnlyList<ForeignKeyColumnNamePair> pairs
    ) =>
        new(
            child,
            parent,
            [.. pairs.Select(p => p.ParentColumn)],
            [.. pairs.Select(p => p.ChildColumn)]
        );

    /// <summary>子の表・親の表・列の組の集合が同じか</summary>
    public bool HasSameDefinition(LossForeignKey other) =>
        SyncLossState.Same(ChildTable, other.ChildTable)
        && SyncLossState.Same(ParentTable, other.ParentTable)
        && SyncLossState.SameSet(Pairs(this), Pairs(other));

    /// <summary>列が、どちらかの端に入るか</summary>
    public bool Uses(string table, string column) =>
        SyncLossState.Same(ChildTable, table) && ChildColumns.Contains(column, SyncLossState.Names)
        || SyncLossState.Same(ParentTable, table)
            && ParentColumns.Contains(column, SyncLossState.Names);

    private static List<string> Pairs(LossForeignKey key) =>
        [.. key.ParentColumns.Zip(key.ChildColumns, (p, c) => $"{p}>{c}")];
}

/// <summary>計画の文を順に当てたときの、DB の表・列・制約の状態（テスト側の写し。製品の歩きを読まない）</summary>
internal sealed class SyncLossState
{
    /// <summary>列 1 つの状態</summary>
    /// <param name="Name">列の名前</param>
    /// <param name="Type">型の綴り</param>
    /// <param name="AllowsNull">NULL を持てるか</param>
    internal sealed record ColumnState(string Name, string Type, bool AllowsNull);

    private sealed record UniqueState(string? Name, IReadOnlyList<string> Columns);

    private readonly Dictionary<string, Dictionary<string, ColumnState>> _columns = new(Names);
    private readonly Dictionary<string, Dictionary<string, ColumnState>> _liveColumns = new(Names);
    private readonly Dictionary<string, IReadOnlyList<string>> _primaryKeys = new(Names);
    private readonly Dictionary<string, List<UniqueState>> _uniques = new(Names);
    private readonly Dictionary<string, List<IReadOnlyList<string>>> _liveKeys = new(Names);

    /// <summary>DB の今の図から状態を作る</summary>
    public SyncLossState(IReadOnlyList<Entity> entities, IReadOnlyList<Relationship> relationships)
    {
        foreach (var entity in entities)
        {
            AddTable(entity);
            _liveColumns[entity.TableName] = new(_columns[entity.TableName], Names);
            _liveKeys[entity.TableName] = [.. Keys(entity.TableName)];
        }

        var byId = entities.ToDictionary(e => e.Id);

        foreach (var relationship in relationships)
        {
            if (
                relationship.IsLogical
                || relationship.Type == RelationshipType.ManyToMany
                || relationship.ColumnPairs.Count == 0
                || !byId.TryGetValue(relationship.SourceEntityId, out var parent)
                || !byId.TryGetValue(relationship.TargetEntityId, out var child)
            )
            {
                continue;
            }

            ForeignKeys.Add(
                new LossForeignKey(
                    child.TableName,
                    parent.TableName,
                    [
                        .. relationship.ColumnPairs.Select(p =>
                            parent.Columns.Single(c => c.Id == p.SourceColumnId).Name
                        ),
                    ],
                    [
                        .. relationship.ColumnPairs.Select(p =>
                            child.Columns.Single(c => c.Id == p.TargetColumnId).Name
                        ),
                    ]
                )
            );
        }

        LiveForeignKeys = [.. ForeignKeys];
    }

    /// <summary>名前の比べ方</summary>
    public static StringComparer Names => StringComparer.OrdinalIgnoreCase;

    /// <summary>今在る外部キー</summary>
    public List<LossForeignKey> ForeignKeys { get; } = [];

    /// <summary>同期の前に在った外部キー</summary>
    public IReadOnlyList<LossForeignKey> LiveForeignKeys { get; }

    /// <summary>名前が同じか</summary>
    public static bool Same(string a, string b) => Names.Equals(a.Trim(), b.Trim());

    /// <summary>並びを問わずに同じ列の集まりか</summary>
    public static bool SameSet(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b) =>
        a.Count == b.Count && a.All(x => b.Contains(x, Names));

    /// <summary>並びの先頭が、渡した列の並びと同じか</summary>
    public static bool StartsWith(IReadOnlyList<string> key, IReadOnlyList<string> lead) =>
        lead.Count > 0
        && key.Count >= lead.Count
        && key.Take(lead.Count).SequenceEqual(lead, Names);

    /// <summary>主キーの列（無ければ null）</summary>
    public IReadOnlyList<string>? PrimaryKey(string table) =>
        _primaryKeys.TryGetValue(table, out var key) ? key : null;

    /// <summary>主キーと一意制約の列の並び</summary>
    public IEnumerable<IReadOnlyList<string>> Keys(string table) =>
        (PrimaryKey(table) is { } primary ? new[] { primary } : []).Concat(
            _uniques.TryGetValue(table, out var uniques) ? uniques.Select(u => u.Columns) : []
        );

    /// <summary>同期の前に在った主キーと一意制約の列の並び</summary>
    public IReadOnlyList<IReadOnlyList<string>> LiveKeys(string table) =>
        _liveKeys.TryGetValue(table, out var keys) ? keys : [];

    /// <summary>渡した列の並びのキーを 1 つ除いた残り</summary>
    public List<IReadOnlyList<string>> OtherKeys(string table, IReadOnlyList<string> columns)
    {
        var keys = Keys(table).ToList();
        var index = keys.FindIndex(k => k.SequenceEqual(columns, Names));

        if (index >= 0)
        {
            keys.RemoveAt(index);
        }

        return keys;
    }

    /// <summary>列を含むキー</summary>
    public IEnumerable<IReadOnlyList<string>> KeysWith(string table, string column) =>
        Keys(table).Where(k => k.Contains(column, Names));

    /// <summary>列がどれかのキーに入るか</summary>
    public bool IsInKey(string table, string column) => KeysWith(table, column).Any();

    /// <summary>一意制約の名前（名前の無いものを除く）</summary>
    public IEnumerable<string> UniqueNames(string table) =>
        _uniques.TryGetValue(table, out var uniques)
            ? uniques.Select(u => u.Name).OfType<string>()
            : [];

    /// <summary>列の今の状態（無ければ null）</summary>
    public ColumnState? Column(string table, string column) => Find(_columns, table, column);

    /// <summary>列の同期の前の状態（無ければ null）</summary>
    public ColumnState? LiveColumn(string table, string column) =>
        Find(_liveColumns, table, column);

    /// <summary>同期の前から在る表か</summary>
    public bool HasLiveTable(string table) => _liveColumns.ContainsKey(table);

    /// <summary>列の型が、同期の前と同じ綴りか</summary>
    public bool HasLiveType(string table, string column) =>
        LiveColumn(table, column) is { } live && Column(table, column)?.Type == live.Type;

    /// <summary>表の列</summary>
    public IEnumerable<ColumnState> ColumnsOf(string table) =>
        _columns.TryGetValue(table, out var columns) ? columns.Values : [];

    /// <summary>表の列の型</summary>
    public IEnumerable<string> TypesOf(string table) => ColumnsOf(table).Select(c => c.Type);

    /// <summary>文 1 つを当てる（知らない文の型は断る）</summary>
    public void Apply(SyncStep step)
    {
        switch (step)
        {
            case CreateTableStep create:
                AddTable(create.Definition, create.TableName);
                break;
            case DropTableStep drop:
                _columns.Remove(drop.TableName);
                _primaryKeys.Remove(drop.TableName);
                _uniques.Remove(drop.TableName);
                ForeignKeys.RemoveAll(f =>
                    Same(f.ChildTable, drop.TableName) || Same(f.ParentTable, drop.TableName)
                );
                break;
            case AddColumnStep add:
                SetColumn(add.TableName, add.Column);
                break;
            case AlterColumnStep alter:
                SetColumn(alter.TableName, alter.Column);
                break;
            case DropColumnStep drop:
                _columns.GetValueOrDefault(drop.TableName)?.Remove(drop.ColumnName);
                break;
            case DropPrimaryKeyStep drop:
                _primaryKeys.Remove(drop.TableName);
                break;
            case AddPrimaryKeyStep add:
                _primaryKeys[add.TableName] = add.Columns;
                break;
            case DropUniqueConstraintStep drop:
                RemoveUnique(drop);
                break;
            case AddUniqueConstraintStep add:
                UniquesOf(add.TableName).Add(new UniqueState(add.Name, add.Columns));
                break;
            case DropForeignKeyStep drop:
            {
                var index = ForeignKeys.FindIndex(LossForeignKey.Of(drop).HasSameDefinition);

                if (index >= 0)
                {
                    ForeignKeys.RemoveAt(index);
                }

                break;
            }
            case AddForeignKeyStep add:
                ForeignKeys.Add(LossForeignKey.Of(add));
                break;
            case SetTableDescriptionStep or SetColumnDescriptionStep or MoveColumnStep:
                break;
            default:
                throw new InvalidOperationException($"文の型 {step.GetType().Name} の当て方が無い");
        }
    }

    private static ColumnState? Find(
        Dictionary<string, Dictionary<string, ColumnState>> tables,
        string table,
        string column
    ) =>
        tables.TryGetValue(table, out var columns) && columns.TryGetValue(column, out var found)
            ? found
            : null;

    private void AddTable(Entity entity, string? name = null)
    {
        var table = name ?? entity.TableName;
        _columns[table] = new(Names);

        foreach (var column in entity.Columns)
        {
            SetColumn(table, column);
        }

        var primary = entity.GetPrimaryKeyColumnsInOrder();

        if (primary.Count > 0)
        {
            _primaryKeys[table] = [.. primary.Select(c => c.Name)];
        }

        var byId = entity.Columns.ToDictionary(c => c.Id, c => c.Name);
        _uniques[table] =
        [
            .. entity
                .UniqueConstraints.Where(u => !u.IsLogical && u.ColumnIds.All(byId.ContainsKey))
                .Select(u => new UniqueState(u.Name, [.. u.ColumnIds.Select(id => byId[id])])),
        ];
    }

    private void SetColumn(string table, Column column)
    {
        if (!_columns.TryGetValue(table, out var columns))
        {
            _columns[table] = columns = new(Names);
        }

        columns[column.Name] = new ColumnState(
            column.Name,
            column.DataType,
            ColumnNullability.AllowsNull(column)
        );
    }

    private List<UniqueState> UniquesOf(string table)
    {
        if (!_uniques.TryGetValue(table, out var uniques))
        {
            _uniques[table] = uniques = [];
        }

        return uniques;
    }

    private void RemoveUnique(DropUniqueConstraintStep drop)
    {
        var uniques = UniquesOf(drop.TableName);
        var index = uniques.FindIndex(u =>
            drop.Name is not null && u.Name is not null && Same(u.Name, drop.Name)
        );

        if (index < 0)
        {
            index = uniques.FindIndex(u => SameSet(u.Columns, drop.Columns));
        }

        if (index >= 0)
        {
            uniques.RemoveAt(index);
        }
    }
}
