using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の 2 つの網（居場所の列・操作の列）の、手ごとの答えの書き出し</summary>
/// <remarks>
/// <para>
/// 環境変数 <see cref="Variable"/> にフォルダを入れたときだけ、範囲ごとに 1 ファイル（gzip）を書く。無ければ何も書かず、観測もしない。
/// 製品の中の持ち方を替えたときに、替える前と後のファイルを行の単位で比べ、答えが変わった手を 1 つ残らず挙げるために使う。
/// </para>
/// <para>
/// 1 行は「列の Id・手の番号と名前・答え」をタブで区切る。答えは前の手の後から変わった項目だけを書く（列の始まりの行は全部の項目。
/// 同じファイルの前の列と同じなら <c>(同じ)</c>）。
/// </para>
/// </remarks>
internal sealed class EditModelAnswers : IDisposable
{
    /// <summary>書き出すフォルダを渡す環境変数</summary>
    public const string Variable = "QUICKER_EDITMODEL_ANSWERS";

    private readonly StreamWriter _writer;
    private string? _lastStart;

    /// <summary>手ごとに GC を強制する環境変数（弱い参照で覚えたものの答えが、GC の時期で変わらないことを確かめる回に立てる）</summary>
    public const string CollectVariable = "QUICKER_EDITMODEL_ANSWERS_GC";

    private EditModelAnswers(string path) =>
        _writer = new StreamWriter(
            new GZipStream(File.Create(path), CompressionLevel.Fastest),
            new UTF8Encoding(false)
        )
        {
            NewLine = "\n",
        };

    /// <summary>範囲の書き出しを始める（環境変数が無ければ null）</summary>
    /// <param name="scope">範囲の名前（ファイルの名前になる）</param>
    public static EditModelAnswers? Open(string scope)
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } folder)
        {
            return null;
        }

        Directory.CreateDirectory(folder);
        return new EditModelAnswers(Path.Combine(folder, scope.Replace('/', '.') + ".tsv.gz"));
    }

    /// <summary>居場所の列を 1 本流して書く（断られた手の後も、最後の手まで流す）</summary>
    /// <param name="run">列</param>
    public async Task WriteAsync(PlRun run)
    {
        var world = PlWorld.Create(run.World, run.Root);
        var observer = new EditModelAnswerObserver(() => world.Subjects, collectEvery: 4);
        WriteStart(run.Id, observer, "店=" + DescribeStore(await world.ReadStoreAsync()));
        var refused = false;

        for (var index = 0; index < run.Steps.Count; index++)
        {
            var step = run.Steps[index];
            var saves = step.Op is PlOp.Save or PlOp.SaveList or PlOp.SaveRow;

            // 断られた保存には受け入れる結果が無い。当てると、世界の側の誤り（無い Entity を探す）が製品の断りに見える
            if (refused && step.Op is (PlOp.AcceptSaved or PlOp.AcceptList or PlOp.AcceptSavedRow))
            {
                WriteStep(
                    run.Id,
                    index + 1,
                    step.Describe(),
                    ["受け入れ=呼ばない（保存が断られた）"]
                );
                continue;
            }

            string? error = null;

            try
            {
                await world.ApplyAsync(step);
            }
            catch (Exception ex)
            {
                error = EditModelAnswerObserver.Describe(ex);
            }

            var parts = new List<string>(observer.Observe());

            if (saves)
            {
                refused = error is not null;
                parts.Add("木=" + EditModelAnswerObserver.DescribeEntities(world.SavedGraph));
                parts.Add("店=" + DescribeStore(await world.ReadStoreAsync()));
            }

            if (error is not null)
            {
                parts.Insert(0, "断り=" + error);
            }

            WriteStep(run.Id, index + 1, step.Describe(), parts);
        }
    }

    /// <summary>操作の列の世界を、手ごとに書く世界で包む</summary>
    /// <param name="run">列</param>
    /// <param name="world">包む世界</param>
    public IEditModelOpWorld Wrap(EmRun run, IEditModelOpWorld world)
    {
        var observer = new EditModelAnswerObserver(() => world.Subjects, collectEvery: 40);
        WriteStart(run.Id, observer);
        return new EditModelAnswerOpWorld(
            world,
            observer,
            (number, hand, parts) => WriteStep(run.Id, number, hand, parts)
        );
    }

    /// <summary>生成物を読み込んで動かす手順の、手ごとの答えを書く口（手の名前・始点の行と一覧・保存した Entity）</summary>
    /// <remarks>
    /// 最初の呼び出しは、列の始まりの答えを書く。
    /// </remarks>
    /// <param name="run">列の Id</param>
    public Action<string, object[], object?> Recorder(string run)
    {
        object[] subjects = [];
        var observer = new EditModelAnswerObserver(() => NamedRoots(subjects));
        var number = 0;

        return (hand, current, graph) =>
        {
            subjects = current;

            if (number++ == 0)
            {
                WriteStart(run, observer);
                return;
            }

            var parts = new List<string>(observer.Observe());

            if (graph is not null)
            {
                parts.Add("木=" + EditModelAnswerObserver.DescribeEntities(graph));
            }

            WriteStep(run, number - 1, hand, parts);
        };
    }

    /// <summary>始点に、並びの順の名前を付ける</summary>
    /// <param name="subjects">始点の行と一覧</param>
    public static IEnumerable<(string Name, object Item)> NamedRoots(object[] subjects) =>
        subjects.Select(
            (item, index) => (string.Create(CultureInfo.InvariantCulture, $"根{index + 1}"), item)
        );

    /// <inheritdoc/>
    public void Dispose() => _writer.Dispose();

    /// <summary>列の始まりの行を書く</summary>
    /// <param name="run">列の Id</param>
    /// <param name="observer">観測</param>
    /// <param name="store">始まりの店の中身（読めない世界なら null）</param>
    private void WriteStart(string run, EditModelAnswerObserver observer, string? store = null)
    {
        IEnumerable<string> parts = observer.Observe();
        var start = string.Join(" ; ", store is null ? parts : parts.Append(store));
        _writer.WriteLine($"{run}\t0 始まり\t{(start == _lastStart ? "(同じ)" : start)}");
        _lastStart = start;
    }

    /// <summary>手の行を書く</summary>
    private void WriteStep(string run, int number, string hand, IReadOnlyList<string> parts) =>
        _writer.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{run}\t{number} {OneLine(hand)}\t{OneLine(string.Join(" ; ", parts))}"
            )
        );

    /// <summary>1 行にする</summary>
    private static string OneLine(string text) =>
        text.Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' ').Replace('\t', ' ');

    /// <summary>店の中身</summary>
    private static string DescribeStore(IReadOnlyDictionary<string, PlStored> store) =>
        string.Join(
            ",",
            store
                .OrderBy(row => row.Key, StringComparer.Ordinal)
                .Select(row => $"{row.Key}({row.Value.Parent}:{row.Value.Value})")
        );
}

/// <summary>EditModel の公開の面だけを読む観測（行・一覧・Entity の木・通知）</summary>
/// <remarks>
/// <para>
/// フィクスチャごとに名前空間の違う同じ形の型を、反射で読む。中の控えは読まないので、持ち方を替えた前と後で同じコードが動く。
/// </para>
/// <para>
/// 見つけた行と一覧は、列の終わりまで強い参照で掴む。製品は見せた一覧を弱い参照で覚えるので、掴まないと GC の時期で答えが揺れる。
/// </para>
/// </remarks>
/// <param name="subjects">始点（名前と、行か一覧）。手のたびに読み直す</param>
/// <param name="collectEvery">GC を強制する回に、手ごとに集める列の間隔（1 ならどの列でも集める）</param>
internal sealed class EditModelAnswerObserver(
    Func<IEnumerable<(string Name, object Item)>> subjects,
    int collectEvery = 1
)
{
    private static readonly ConcurrentDictionary<Type, Shape> Shapes = new();

    private readonly Dictionary<object, string> _names = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);
    private readonly List<object> _items = [];
    private readonly List<string> _notifications = [];
    private readonly SortedDictionary<string, string> _last = new(StringComparer.Ordinal);

    /// <summary>手ごとに集める GC の世代（集めないときは null。集める列の 50 に 1 つは全部の世代を集める）</summary>
    private readonly int? _collects = Environment.GetEnvironmentVariable(
        EditModelAnswers.CollectVariable
    )
        is not { Length: > 0 }
        ? null
        : (Interlocked.Increment(ref _observers) % (collectEvery * 50)) switch
        {
            0 => GC.MaxGeneration,
            var number when number % collectEvery == 0 => 1,
            _ => null,
        };

    private static int _observers;

    /// <summary>前の観測から変わった項目と、間に出た通知</summary>
    public IReadOnlyList<string> Observe()
    {
        // 観測が読む前に、手の間の通知を取り出す
        var notifications = _notifications.ToList();
        _notifications.Clear();

        foreach (
            var (name, item) in subjects().OrderBy(subject => subject.Name, StringComparer.Ordinal)
        )
        {
            Find(item, name);
        }

        // 見つけた順に辿る（辿る間に増える）
        for (var index = 0; index < _items.Count; index++)
        {
            FindBelow(_items[index]);
        }

        var changed = new List<string>();

        foreach (var item in _items)
        {
            var (name, text) = (_names[item], DescribeItem(item));

            if (!_last.TryGetValue(name, out var before) || before != text)
            {
                _last[name] = text;
                changed.Add($"{name}={text}");
            }
        }

        changed.Sort(StringComparer.Ordinal);

        if (notifications.Count > 0)
        {
            changed.Add("通知=" + string.Join(">", notifications));
        }

        if (_collects is { } generation)
        {
            GC.Collect(generation, GCCollectionMode.Forced, blocking: true);
        }

        return changed;
    }

    /// <summary>Entity の木（行か、行の並び）の、列の値と状態と子</summary>
    /// <param name="graph">根の Entity か、その並び</param>
    public static string DescribeEntities(object? graph)
    {
        var text = new StringBuilder();
        Append(graph);
        return text.ToString();

        void Append(object? node)
        {
            switch (node)
            {
                case null:
                    text.Append("(なし)");
                    return;
                case IEnumerable rows:
                    text.Append('[');

                    foreach (var row in rows)
                    {
                        Append(row);
                    }

                    text.Append(']');
                    return;
            }

            var shape = ShapeOf(node.GetType());
            text.Append(ShortName(node.GetType(), "Entity"))
                .Append('(')
                .Append(shape.RowState!.GetValue(node))
                .Append('|')
                .AppendJoin(',', shape.Values.Select(value => Text(value.GetValue(node))));

            foreach (var child in shape.Children)
            {
                if (child.GetValue(node) is { } below && below is not ICollection { Count: 0 })
                {
                    text.Append('|').Append(child.Name).Append(':');
                    Append(below);
                }
            }

            text.Append(')');
        }
    }

    /// <summary>始点から公開の面で届く行（一覧の削除の予定も辿る）</summary>
    /// <param name="roots">始点の行と一覧</param>
    public static IReadOnlyList<object> RowsFrom(IEnumerable<object> roots)
    {
        var found = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>(roots);

        while (queue.TryDequeue(out var item))
        {
            if (!found.Add(item))
            {
                continue;
            }

            var below = item is IEnumerable rows
                ? rows.Cast<object>().Concat(RemovedOf(item))
                : ShapeOf(item.GetType())
                    .Children.Select(child => child.GetValue(item))
                    .OfType<object>();

            foreach (var next in below)
            {
                queue.Enqueue(next);
            }
        }

        return [.. found.Where(item => item is not IEnumerable)];
    }

    /// <summary>Entity の木（行か、行の並び）にある行の名前</summary>
    /// <param name="graph">根の Entity か、その並び</param>
    public static IReadOnlyList<string> NamesIn(object graph) =>
        [.. EntitiesIn(graph).Select(entity => NameOfRow(entity.Row))];

    /// <summary>Entity の木（行か、行の並び）にある、削除する単一の子の名前</summary>
    /// <param name="graph">根の Entity か、その並び</param>
    public static IReadOnlyList<string> RemovedSinglesIn(object graph) =>
        [
            .. EntitiesIn(graph)
                .Where(entity =>
                    entity.IsSingle
                    && ShapeOf(entity.Row.GetType()).RowState!.GetValue(entity.Row)!.ToString()
                        == "Removed"
                )
                .Select(entity => NameOfRow(entity.Row)),
        ];

    /// <summary>Entity の木にある行と、行が単一の子か（木をたどった順）</summary>
    private static List<(object Row, bool IsSingle)> EntitiesIn(object graph)
    {
        var found = new List<(object Row, bool IsSingle)>();
        Append(graph, isSingle: false);
        return found;

        void Append(object? node, bool isSingle)
        {
            if (node is IEnumerable rows)
            {
                foreach (var row in rows)
                {
                    Append(row, isSingle: false);
                }
            }
            else if (node is not null)
            {
                found.Add((node, isSingle));

                foreach (var child in ShapeOf(node.GetType()).Children)
                {
                    Append(child.GetValue(node), isSingle: true);
                }
            }
        }
    }

    /// <summary>行の名前（EditModel と Entity で同じ。型の短い名前と主キーの値。例：<c>Order100</c>）</summary>
    /// <param name="row">EditModel か Entity の行</param>
    public static string NameOfRow(object row) =>
        ShortName(row.GetType(), row is INotifyPropertyChanged ? "EditModel" : "Entity")
        + Text(ShapeOf(row.GetType()).Values[0].GetValue(row));

    /// <summary>例外の型と文（包んだ例外は中まで）</summary>
    /// <param name="ex">例外</param>
    public static string Describe(Exception ex) =>
        $"{ex.GetType().Name}: {ex.Message}"
        + (ex.InnerException is { } inner ? " <- " + Describe(inner) : "");

    /// <summary>行か一覧を、初めて見たときだけ覚えて通知を受ける</summary>
    private void Find(object item, string name)
    {
        if (_names.ContainsKey(item))
        {
            return;
        }

        var unique = name;

        for (var number = 2; !_used.Add(unique); number++)
        {
            unique = string.Create(CultureInfo.InvariantCulture, $"{name}'{number}");
        }

        _names[item] = unique;
        _items.Add(item);

        if (item is INotifyCollectionChanged list)
        {
            list.CollectionChanged += (_, args) =>
                _notifications.Add(
                    $"{unique}.{args.Action}(+{ItemsOf(args.NewItems)}-{ItemsOf(args.OldItems)})"
                );
        }
        else if (item is INotifyPropertyChanged row)
        {
            var state = ShapeOf(item.GetType()).RowState!;
            row.PropertyChanged += (_, args) =>
                _notifications.Add($"{unique}.{args.PropertyName}@{state.GetValue(item)}");
        }

        string ItemsOf(IList? rows) =>
            rows is null
                ? ""
                : string.Join(
                    "+",
                    rows.Cast<object>()
                        .Select(row =>
                            $"{NameOf(row)}@{ShapeOf(row.GetType()).RowState!.GetValue(row)}"
                        )
                );
    }

    /// <summary>行か一覧から、公開の面で届く行と一覧を覚える</summary>
    private void FindBelow(object item)
    {
        if (item is IEnumerable rows)
        {
            foreach (var row in rows.Cast<object>().Concat(RemovedOf(item)))
            {
                Find(row, KeyName(row));
            }

            return;
        }

        foreach (var child in ShapeOf(item.GetType()).Children)
        {
            if (child.GetValue(item) is { } below)
            {
                Find(below, below is IEnumerable ? $"{_names[item]}.{child.Name}" : KeyName(below));
            }
        }
    }

    /// <summary>行か一覧の今の答え</summary>
    private string DescribeItem(object item)
    {
        var shape = ShapeOf(item.GetType());

        if (item is IEnumerable rows)
        {
            return $"[{string.Join(",", rows.Cast<object>().Select(NameOf))}]"
                + $"-[{string.Join(",", RemovedOf(item).Select(NameOf))}]"
                + (Flag(shape.HasChanges, item) ? "*" : "");
        }

        var state = shape.RowState!.GetValue(item)!.ToString()!;
        var text = new StringBuilder(state)
            .Append(Flag(shape.HasGraphChanges!, item) ? "*" : "")
            .Append(Flag(shape.IsEditing!, item) ? "/編集中" : "")
            .Append(Flag(shape.HasErrors!, item) ? "/エラー" : "")
            .Append('@')
            .Append(NameOf(shape.ParentCollection!.GetValue(item)))
            .Append('^')
            .Append(NameOf(shape.ParentModel!.GetValue(item)))
            .Append('(')
            .AppendJoin(',', ValuesOf(shape, item))
            .Append(')');

        // 状態から決まるはずの読むだけの口が、状態と食い違ったら書く
        foreach (var (name, flag) in shape.StateFlags)
        {
            if (
                Flag(flag, item)
                != (name == "HasChanges" ? state != "Unchanged" : "Is" + state == name)
            )
            {
                text.Append('!').Append(name);
            }
        }

        return text.ToString();
    }

    /// <summary>覚えた名前（まだ見ていない行は主キーの名前に ? を付ける）</summary>
    private string NameOf(object? item) =>
        item is null ? ""
        : _names.TryGetValue(item, out var name) ? name
        : (item is IEnumerable ? "一覧" : KeyName(item)) + "?";

    /// <summary>型の短い名前と、最初の列（主キー）の値</summary>
    private static string KeyName(object row) =>
        ShortName(row.GetType(), "EditModel")
        + Text(ShapeOf(row.GetType()).Values[0].GetValue(row));

    /// <summary>後ろの決まった語を除いた型の名前</summary>
    private static string ShortName(Type type, string suffix) =>
        type.Name.EndsWith(suffix, StringComparison.Ordinal)
            ? type.Name[..^suffix.Length]
            : type.Name;

    /// <summary>一覧の <c>RemovedItems</c></summary>
    private static IEnumerable<object> RemovedOf(object list) =>
        ((IEnumerable)ShapeOf(list.GetType()).RemovedItems!.GetValue(list)!).Cast<object>();

    /// <summary>真偽値の口</summary>
    private static bool Flag(MemberInfo member, object item) =>
        member is PropertyInfo property
            ? (bool)property.GetValue(item)!
            : (bool)((MethodInfo)member).Invoke(item, [true])!;

    /// <summary>列ごとの確定値と、確定値の文字列と違う入力文字列</summary>
    private static IEnumerable<string> ValuesOf(Shape shape, object item)
    {
        var texts = shape.Values.ToDictionary(
            value => value.Name,
            value => Text(value.GetValue(item)),
            StringComparer.Ordinal
        );

        foreach (var (name, text) in texts)
        {
            if (!name.StartsWith("Binding", StringComparison.Ordinal))
            {
                var input = texts.GetValueOrDefault("Binding" + name, text);
                yield return input == text || (text == "∅" && input.Length == 0)
                    ? text
                    : $"{text}←{input}";
            }
        }
    }

    /// <summary>列の値の文字列（カルチャに依らない）</summary>
    private static string Text(object? value) =>
        value switch
        {
            null => "∅",
            byte[] bytes => Convert.ToHexString(bytes),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
        };

    /// <summary>型の形</summary>
    private static Shape ShapeOf(Type type) => Shapes.GetOrAdd(type, Shape.Of);

    /// <summary>読む口の束（行の EditModel・一覧・Entity のどれか）</summary>
    private sealed class Shape
    {
        /// <summary>行の状態</summary>
        public PropertyInfo? RowState { get; private init; }

        /// <summary>変更があるか</summary>
        public PropertyInfo HasChanges { get; private init; } = null!;

        /// <summary>下の行も含めて変更があるか</summary>
        public MethodInfo? HasGraphChanges { get; private init; }

        /// <summary>行の編集が開いているか</summary>
        public PropertyInfo? IsEditing { get; private init; }

        /// <summary>入力のエラーがあるか</summary>
        public PropertyInfo? HasErrors { get; private init; }

        /// <summary>持ち主の一覧</summary>
        public PropertyInfo? ParentCollection { get; private init; }

        /// <summary>画面の親</summary>
        public PropertyInfo? ParentModel { get; private init; }

        /// <summary>一覧の削除の予定</summary>
        public PropertyInfo? RemovedItems { get; private init; }

        /// <summary>状態から決まる読むだけの口</summary>
        public IReadOnlyList<(string Name, PropertyInfo Flag)> StateFlags { get; private init; } =
        [];

        /// <summary>生成された型が宣言する、列の値の口（宣言の順）</summary>
        public IReadOnlyList<PropertyInfo> Values { get; private init; } = [];

        /// <summary>生成された型が宣言する、子と親の参照の口（宣言の順）</summary>
        public IReadOnlyList<PropertyInfo> Children { get; private init; } = [];

        /// <summary>型の形を作る</summary>
        public static Shape Of(Type type)
        {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;
            var declared = type.GetProperties(Flags | BindingFlags.DeclaredOnly)
                .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
                .OrderBy(property => property.MetadataToken)
                .ToList();
            var isList = typeof(IEnumerable).IsAssignableFrom(type);

            return new Shape
            {
                RowState = Property("RowState"),
                HasChanges = Property("HasChanges")!,
                HasGraphChanges = type.GetMethod("HasGraphChanges", Flags, [typeof(bool)]),
                IsEditing = Property("IsEditing"),
                HasErrors = Property("HasErrors"),
                ParentCollection = Property("ParentCollection"),
                ParentModel = Property("ParentModel"),
                RemovedItems = Property("RemovedItems"),
                StateFlags =
                [
                    .. new[] { "HasChanges", "IsAdded", "IsUpdated", "IsRemoved" }
                        .Select(name => (name, Property(name)!))
                        .Where(flag => flag.Item2 is not null),
                ],
                Values = isList ? [] : [.. declared.Where(IsColumn)],
                Children = isList ? [] : [.. declared.Where(IsNavigation)],
            };

            // 型引数つきの基底が同じ名前を狭い型で宣言し直すことがあるので、派生に近いものを選ぶ
            PropertyInfo? Property(string name)
            {
                for (var current = type; current is not null; current = current.BaseType)
                {
                    if (current.GetProperty(name, Flags | BindingFlags.DeclaredOnly) is { } found)
                    {
                        return found;
                    }
                }

                return null;
            }
        }

        /// <summary>列の値の口か（ナビゲーションと、一意制約の宣言の配列を除く）</summary>
        private static bool IsColumn(PropertyInfo property) =>
            !IsNavigation(property)
            && (!property.PropertyType.IsArray || property.PropertyType == typeof(byte[]))
            && property.Name != "UniquenessConstraints";

        /// <summary>行か、行の一覧を持つ口か</summary>
        private static bool IsNavigation(PropertyInfo property)
        {
            var type = property.PropertyType;
            var element =
                type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type)
                    ? type.GetGenericArguments()[0]
                    : type;

            for (var current = element; current is not null; current = current.BaseType)
            {
                if (current.Name is "EditModelBaseCore" or "EntityBaseCore")
                {
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>操作の列の世界の、手ごとに答えを書く包み</summary>
/// <param name="inner">包む世界</param>
/// <param name="observer">観測</param>
/// <param name="write">手の番号・名前・答えを書く</param>
internal sealed class EditModelAnswerOpWorld(
    IEditModelOpWorld inner,
    EditModelAnswerObserver observer,
    Action<int, string, IReadOnlyList<string>> write
) : IEditModelOpWorld
{
    private int _number;

    /// <inheritdoc/>
    public bool RefusesStaleAccept => inner.RefusesStaleAccept;

    /// <inheritdoc/>
    public IEnumerable<(string Name, object Item)> Subjects => inner.Subjects;

    /// <inheritdoc/>
    public string TargetKeyInput
    {
        get => inner.TargetKeyInput;
        set => Record("主キー " + value, () => inner.TargetKeyInput = value);
    }

    /// <inheritdoc/>
    public void Apply(EmStep step) => Record(step.Move.ToString(), () => inner.Apply(step));

    /// <inheritdoc/>
    public object BuildForSave()
    {
        object? graph = null;
        Record("組み立て", () => graph = inner.BuildForSave(), () => graph);
        return graph!;
    }

    /// <inheritdoc/>
    public void BuildForDisplay() => Record("表示の組み立て", inner.BuildForDisplay);

    /// <inheritdoc/>
    public Task SaveAsync(object graph) => RecordAsync("保存", () => inner.SaveAsync(graph), graph);

    /// <inheritdoc/>
    public Task SaveFailingAsync(object graph, bool rejected) =>
        RecordAsync("投げる保存", () => inner.SaveFailingAsync(graph, rejected), graph);

    /// <inheritdoc/>
    public Task SaveSkippingDeletesAsync(object graph) =>
        RecordAsync("削除を飛ばす保存", () => inner.SaveSkippingDeletesAsync(graph), graph);

    /// <inheritdoc/>
    public void AcceptSaved(object graph, bool deletionsSkipped) =>
        Record("受け入れ", () => inner.AcceptSaved(graph, deletionsSkipped));

    /// <inheritdoc/>
    public void AcceptChanges() => Record("AcceptChanges", inner.AcceptChanges);

    /// <inheritdoc/>
    public void Restore(EmRestore restore) =>
        Record("戻し " + restore, () => inner.Restore(restore));

    /// <inheritdoc/>
    public (object Others, object Target) SplitByTarget(object graph) => inner.SplitByTarget(graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph) =>
        inner.DeletionsIn(graph);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>> ReadStoreAsync() =>
        inner.ReadStoreAsync();

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync() =>
        inner.ReadParentsAsync();

    /// <inheritdoc/>
    public bool HasGraphChanges() => inner.HasGraphChanges();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems() =>
        inner.RemovedItems();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows() => inner.LiveRows();

    /// <inheritdoc/>
    public EmInputObservation ObserveInput() => inner.ObserveInput();

    /// <summary>手を呼び、答えを書く（投げた手も書いてから投げ直す）</summary>
    private void Record(string hand, Action apply, Func<object?>? graph = null)
    {
        try
        {
            apply();
        }
        catch (Exception ex)
        {
            Write(hand, ["断り=" + EditModelAnswerObserver.Describe(ex), .. observer.Observe()]);
            throw;
        }

        var parts = observer.Observe();
        Write(
            hand,
            graph is null
                ? parts
                : [.. parts, "木=" + EditModelAnswerObserver.DescribeEntities(graph())]
        );
    }

    /// <summary>保存を呼び、答えと、保存の後の Entity と店を書く</summary>
    private async Task RecordAsync(string hand, Func<Task> apply, object graph)
    {
        string? error = null;

        try
        {
            await apply();
        }
        catch (Exception ex)
        {
            error = "断り=" + EditModelAnswerObserver.Describe(ex);
            throw;
        }
        finally
        {
            var store = await inner.ReadStoreAsync();
            Write(
                hand,
                [
                    .. error is null ? [] : new[] { error },
                    .. observer.Observe(),
                    "木=" + EditModelAnswerObserver.DescribeEntities(graph),
                    "店="
                        + string.Join(
                            ",",
                            store
                                .OrderBy(table => table.Key, StringComparer.Ordinal)
                                .SelectMany(table =>
                                    table
                                        .Value.OrderBy(row => row.Key)
                                        .Select(row =>
                                            string.Create(
                                                CultureInfo.InvariantCulture,
                                                $"{table.Key}{row.Key}({row.Value})"
                                            )
                                        )
                                )
                        ),
                ]
            );
        }
    }

    /// <summary>次の番号で書く</summary>
    private void Write(string hand, IReadOnlyList<string> parts) => write(++_number, hand, parts);
}
