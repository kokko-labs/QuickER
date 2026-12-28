using System.Data.Common;
using System.Data.SqlTypes;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>カタログの行から、取り込んだ表ごとの「データベースにだけある物」を組み立てる（5 方言の共有部品）</summary>
/// <remarks>
/// <para>
/// 物は取り込んだ表のエントリで受ける。呼び出し側は <see cref="Find"/>（綴りまで一致）で引くので、大文字小文字だけ違うために捨てた表や、
/// 取込から除外した表の物は、残った表へ付かない。
/// </para>
/// <para>
/// 列は DB の綴りのまま持ち、図の列へは結び付けない。大文字小文字だけ違うために捨てた列の物も、残った列の名前に化けない。
/// </para>
/// <para>
/// 式・本文・既定値の値は受け取らない（<see cref="DatabaseObject"/> に置き場所が無い）。式の列は <c>null</c> で受ける。
/// </para>
/// </remarks>
/// <param name="tables">取り込んだ表</param>
public sealed class DatabaseObjectCollector(IReadOnlyDictionary<string, SchemaTableEntry> tables)
{
    private readonly Dictionary<Entity, List<Pending>> _byTable = new(
        ReferenceEqualityComparer.Instance
    );

    /// <summary>取り込んだ表を、綴りまで一致させて引く（取り込んでいなければ <c>null</c>）</summary>
    /// <param name="key">表のキー（書式は <see cref="SchemaTableEntry.Key"/> と同じ）</param>
    public SchemaTableEntry? Find(string key) =>
        SchemaTableEntry.TryGetExact(tables, key, out var entry) ? entry : null;

    /// <summary>インデックスの列 1 つを足す（インデックスの中の並びの順に呼ぶ）</summary>
    /// <param name="table">表</param>
    /// <param name="name">インデックスの名前</param>
    /// <param name="column">列（式なら <c>null</c>）</param>
    /// <param name="isUnique">一意のインデックスか</param>
    /// <param name="isPartial">一部の行だけを対象にするか</param>
    /// <param name="isDisabled">無効になっているか</param>
    public void AddIndexColumn(
        SchemaTableEntry table,
        string name,
        string? column,
        bool isUnique,
        bool isPartial = false,
        bool isDisabled = false
    )
    {
        var item = GetOrAdd(table.Entity, DatabaseObjectKind.Index, name);
        item.IsUnique = isUnique;
        item.IsPartial = isPartial;
        item.IsDisabled = isDisabled;

        if (column is null)
        {
            item.HasExpression = true;
        }
        else
        {
            item.Columns.Add(column);
        }
    }

    /// <summary>トリガーを足す</summary>
    /// <param name="table">表</param>
    /// <param name="name">トリガーの名前</param>
    /// <param name="isDisabled">無効になっているか</param>
    public void AddTrigger(SchemaTableEntry table, string name, bool isDisabled = false) =>
        GetOrAdd(table.Entity, DatabaseObjectKind.Trigger, name).IsDisabled = isDisabled;

    /// <summary>CHECK 制約の列 1 つを足す（列の並びは問わない）</summary>
    /// <param name="table">表</param>
    /// <param name="name">制約の名前</param>
    /// <param name="column">列（カタログから分からなければ <c>null</c>）</param>
    /// <param name="isDisabled">無効になっているか</param>
    public void AddCheckColumn(
        SchemaTableEntry table,
        string name,
        string? column,
        bool isDisabled = false
    )
    {
        var item = GetOrAdd(table.Entity, DatabaseObjectKind.CheckConstraint, name);
        item.IsDisabled = isDisabled;

        if (column is not null)
        {
            item.Columns.Add(column);
        }
    }

    /// <summary>図に入らなかった無効な制約を足す</summary>
    /// <param name="table">表</param>
    /// <param name="name">制約の名前</param>
    public void AddDisabledConstraint(SchemaTableEntry table, string name) =>
        GetOrAdd(table.Entity, DatabaseObjectKind.DisabledConstraint, name);

    /// <summary>取込が読んだ既定値の事実から、既定値のある列を足す（値は写さない。列は図での名前）</summary>
    /// <param name="defaults">取込が読んだ既定値の事実</param>
    public void AddDefaults(IEnumerable<SchemaColumnDefault> defaults)
    {
        var entities = ByDiagramName();

        foreach (var item in defaults)
        {
            if (entities.TryGetValue(item.TableName, out var table))
            {
                GetOrAdd(table, DatabaseObjectKind.ColumnDefault, null)
                    .Columns.Add(item.ColumnName);
            }
        }
    }

    /// <summary>既定値があることだけが分かり、値の見えない列を足す</summary>
    /// <param name="table">表</param>
    /// <param name="column">列（DB の綴り）</param>
    public void AddHiddenDefault(SchemaTableEntry table, string column) =>
        GetOrAdd(table.Entity, DatabaseObjectKind.ColumnDefault, null).Columns.Add(column);

    /// <summary>取込が読んだ、図に入らない制約の事実から、無効な制約と範囲の外の表からの外部キーを足す</summary>
    /// <param name="constraints">取込が読んだ、図に入らない制約の事実</param>
    public void AddUnmodeledConstraints(IEnumerable<UnmodeledConstraint> constraints)
    {
        var entities = ByDiagramName();

        foreach (var constraint in constraints)
        {
            if (constraint.Schema is null)
            {
                if (entities.TryGetValue(constraint.Table, out var table))
                {
                    GetOrAdd(table, DatabaseObjectKind.DisabledConstraint, constraint.Name)
                        .Columns.AddRange(constraint.Columns);
                }
            }
            else if (
                constraint.ReferencedTable is { } name
                && entities.TryGetValue(name, out var referenced)
            )
            {
                // 名前はスキーマごとに別なので、同じ名前の外部キーを 2 つの表が持てる
                GetOrAdd(
                    referenced,
                    DatabaseObjectKind.InboundForeignKey,
                    constraint.Name,
                    $"{constraint.Schema}.{constraint.Table}"
                )
                    .Columns.AddRange(constraint.ReferencedColumns);
            }
        }
    }

    /// <summary>物のある表だけを、取り込んだ表の並びで返す</summary>
    /// <remarks>
    /// 並びはカタログが返す順に依らず、種類（一意のインデックスが先）→ 名前（序数）→ 相手の表で決める。並びが照合順序で変わると、
    /// 何も変わっていない取り直しで図が未保存になる。
    /// </remarks>
    public IReadOnlyList<SchemaTableObjects> Build() =>
        [
            .. tables
                .Values.Where(entry => _byTable.ContainsKey(entry.Entity))
                .Select(entry => new SchemaTableObjects(
                    entry.Entity,
                    [
                        .. _byTable[entry.Entity]
                            .OrderBy(item => item.Kind)
                            .ThenByDescending(item => item.IsUnique)
                            .ThenBy(item => item.Name, StringComparer.Ordinal)
                            .ThenBy(item => item.OtherTable, StringComparer.Ordinal)
                            .Select(item => item.ToObject(entry)),
                    ]
                )),
        ];

    /// <summary>方言の読み取りを流して組み立てる（カタログを読めなければ、取込を続けて警告で告げる）</summary>
    /// <param name="tables">取り込んだ表</param>
    /// <param name="read">方言の読み取り</param>
    /// <param name="warnings">取込警告の積み先</param>
    /// <param name="ct">キャンセルトークン</param>
    /// <returns>表ごとの物（読めなかったときは <c>null</c>）</returns>
    /// <remarks>
    /// <para>
    /// 物の一覧は表示のためだけの情報なので、読めないために図の取込まで失敗にしない。一部だけ読めたときも全部を読めなかったとする
    /// （一部だけを出すと、読めなかった物が DB に無いように見える）。
    /// </para>
    /// <para>
    /// 読めないのは、DB が問い合わせを断ったときと、値があるはずの列に NULL が返ったとき（ドライバが、DB の例外でない例外を投げる）。
    /// ほかの例外はプログラムの誤りなので、そのまま伝える。
    /// </para>
    /// <para>
    /// 警告に書くのは例外の文だけ。流した SQL と接続の情報は書かない。取り消しは、ドライバが DB の例外で知らせるときも伝える。
    /// </para>
    /// </remarks>
    public static async Task<IReadOnlyList<SchemaTableObjects>?> ReadAsync(
        IReadOnlyDictionary<string, SchemaTableEntry> tables,
        Func<DatabaseObjectCollector, Task> read,
        List<SchemaImportWarning> warnings,
        CancellationToken ct
    )
    {
        var collector = new DatabaseObjectCollector(tables);

        try
        {
            await read(collector).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsUnreadable(ex) && !ct.IsCancellationRequested)
        {
            warnings.Add(
                new SchemaImportWarning(
                    SchemaImportWarningKind.DatabaseObjectsUnavailable,
                    TableName: "",
                    Detail: ex.Message
                )
            );

            return null;
        }

        return collector.Build();
    }

    /// <summary>カタログを読めなかったことを表す例外か（DB のエラーか、想定の外の NULL）</summary>
    /// <remarks>
    /// 型を指定した読み取りが NULL に当たると、SQL Server のドライバは <see cref="SqlNullValueException"/>、ほかの 3 方言のドライバは
    /// <see cref="InvalidCastException"/> を投げる。
    /// </remarks>
    private static bool IsUnreadable(Exception ex) =>
        ex is DbException or InvalidCastException or SqlNullValueException;

    /// <summary>図での名前から取り込んだ表を引く辞書</summary>
    private Dictionary<string, Entity> ByDiagramName()
    {
        var entities = new Dictionary<string, Entity>(SchemaNames.Comparer);

        foreach (var entry in tables.Values)
        {
            entities.TryAdd(entry.Entity.TableName, entry.Entity);
        }

        return entities;
    }

    private Pending GetOrAdd(
        Entity table,
        DatabaseObjectKind kind,
        string? name,
        string? otherTable = null
    )
    {
        if (!_byTable.TryGetValue(table, out var items))
        {
            _byTable[table] = items = [];
        }

        // カタログの行は物ごとに続けて来るので、後ろから探す（1 つの表に多くの物があっても遅くならない）
        var found = items.FindLast(item =>
            item.Kind == kind
            && string.Equals(item.Name, name, StringComparison.Ordinal)
            && string.Equals(item.OtherTable, otherTable, StringComparison.Ordinal)
        );

        if (found is null)
        {
            found = new Pending(kind, name, otherTable);
            items.Add(found);
        }

        return found;
    }

    private sealed class Pending(DatabaseObjectKind kind, string? name, string? otherTable)
    {
        public DatabaseObjectKind Kind => kind;

        public string? Name => name;

        public string? OtherTable => otherTable;

        public List<string> Columns { get; } = [];

        public bool IsUnique { get; set; }

        public bool IsPartial { get; set; }

        public bool HasExpression { get; set; }

        public bool IsDisabled { get; set; }

        public DatabaseObject ToObject(SchemaTableEntry table) =>
            new()
            {
                Kind = kind,
                Name = name,
                Columns = kind
                    is DatabaseObjectKind.CheckConstraint
                        or DatabaseObjectKind.ColumnDefault
                    ? InTableOrder(table)
                    : Columns,
                IsUnique = IsUnique,
                IsPartial = IsPartial,
                HasExpression = HasExpression,
                IsDisabled = IsDisabled,
                OtherTable = otherTable,
            };

        /// <summary>表の列の並び（CHECK と既定値の列には並びの意味が無く、カタログの返す順が決まっていない）</summary>
        private List<string> InTableOrder(SchemaTableEntry table) =>
            [
                .. Columns
                    .OrderBy(column => PositionOf(table, column))
                    .ThenBy(column => column, StringComparer.Ordinal),
            ];

        /// <summary>図の列の並びの中の位置（図に無い列は最後）</summary>
        private static int PositionOf(SchemaTableEntry table, string column)
        {
            var columns = table.Entity.Columns;
            var position = table.TryGetColumnExact(column, out var found)
                ? columns.IndexOf(found)
                : columns.FindIndex(c => SchemaNames.AreSame(c.Name, column));

            return position < 0 ? int.MaxValue : position;
        }
    }
}
