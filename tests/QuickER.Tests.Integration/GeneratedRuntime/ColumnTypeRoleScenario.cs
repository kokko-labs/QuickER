using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Runtime;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>実装先ごとに違う、組の期待の決め方（docs の定め）</summary>
/// <param name="EvaluatesColumns">計算の式と採番を、保存先が評価するか（インメモリは評価しない普通の列）</param>
/// <param name="AssignsKeys">採番の主キーを保存先が決めるか（EF Core だけ。QuickER 版とインメモリはアプリの値を書く）</param>
/// <param name="AssignsRowVersions">行バージョンの値を保存先が作るか（インメモリは擬似の版。SQLite は普通の列）</param>
/// <param name="ExcludesUnbounded">無制限バイナリの除外が効くか（EF Core には効かず、Stream の読み書きも持たない）</param>
internal sealed record ColumnTypeRoleStoreTraits(
    bool EvaluatesColumns,
    bool AssignsKeys,
    bool AssignsRowVersions,
    bool ExcludesUnbounded
);

/// <summary>組 1 つの生成物を保存先で動かし、手順ごとに期待と照らす</summary>
/// <remarks>
/// <para>
/// 手順は、前の手順の失敗を持ち越さない（読めなかった行は書いた Entity で続ける）。1 つの組に欠陥が 2 つ重なっても両方が出る。
/// 1 行も書けなかった組だけは、そこで終わる。
/// </para>
/// <para>期待は書いた値と役割の水準から決め、生成物の属性・記述子と製品の判定を読まない。</para>
/// </remarks>
internal sealed class ColumnTypeRoleScenario
{
    /// <summary>手順：2 行を足す</summary>
    public const string Insert = "insert";

    /// <summary>手順：キーで読み戻す</summary>
    public const string Get = "get";

    /// <summary>手順：参照する子の行を足す</summary>
    public const string InsertKids = "insert-kids";

    /// <summary>手順：行を複製する</summary>
    public const string Clone = "clone";

    /// <summary>手順：リモートの転送の JSON を往復する</summary>
    public const string Transfer = "transfer";

    /// <summary>手順：一意性の事前チェック</summary>
    public const string Uniqueness = "uniqueness";

    /// <summary>手順：参照の事前チェック</summary>
    public const string References = "references";

    /// <summary>手順：並べ替え</summary>
    public const string Order = "order";

    /// <summary>手順：EditModel への読み込みと、Entity への書き戻し</summary>
    public const string EditModelLoad = "editmodel-load";

    /// <summary>手順：読み込んだだけの EditModel の一意性の照合</summary>
    public const string EditModelUniqueness = "editmodel-uniqueness";

    /// <summary>手順：EditModel からの参照チェック</summary>
    public const string EditModelReferences = "editmodel-references";

    /// <summary>手順：新しい 2 行の一覧の検証</summary>
    public const string EditModelList = "editmodel-list";

    /// <summary>手順：更新</summary>
    public const string Update = "update";

    /// <summary>手順：読み込んだ 2 行の一覧の検証</summary>
    public const string EditModelStoredList = "editmodel-stored-list";

    /// <summary>手順：無制限バイナリの Stream の書き込み</summary>
    public const string StreamWrite = "stream-write";

    /// <summary>手順：無制限バイナリの Stream の読み取り</summary>
    public const string StreamRead = "stream-read";

    /// <summary>手順：一意な無制限バイナリへ、別の行と同じ中身を Stream で書く</summary>
    public const string StreamDuplicate = "stream-duplicate";

    /// <summary>手順：NULL の行の読み書き</summary>
    public const string NullRow = "null-row";

    /// <summary>手順：削除</summary>
    public const string Delete = "delete";

    private const string Value = "Val";

    private readonly ColumnRoleCell _cell;
    private readonly ColumnRoleLevel _role;
    private readonly ColumnTypeRoleValues _values;
    private readonly ColumnTypeRoleStoreTraits _traits;
    private readonly Assembly _assembly;
    private readonly Type _entityType;
    private readonly object _holders;
    private readonly object? _kids;
    private readonly List<StoredRow> _rows = [];
    private bool _hasKids;
    private readonly List<(string Step, string Detail)> _problems = [];

    /// <param name="cell">組</param>
    /// <param name="assembly">読み込んだ生成物</param>
    /// <param name="services">Repository を登録したスコープ</param>
    /// <param name="traits">実装先の期待の決め方</param>
    public ColumnTypeRoleScenario(
        ColumnRoleCell cell,
        Assembly assembly,
        IServiceProvider services,
        ColumnTypeRoleStoreTraits traits
    )
    {
        _cell = cell;
        _role = cell.Role;
        _values = ColumnTypeRoleValues.Of(cell);
        _traits = traits;
        _assembly = assembly;
        _entityType = ProbeKit.Type(assembly, "HolderEntity");
        _holders = services.GetRequiredService(ProbeKit.Type(assembly, "IHolderRepository"));
        _kids =
            _role.Referenced == ColumnReference.None
                ? null
                : services.GetRequiredService(ProbeKit.Type(assembly, "IKidRepository"));
    }

    /// <summary>利用者が対象の列の値を書くか</summary>
    private bool WritesValue =>
        _role.ValueSource == ColumnValueSource.User
            ? !(_cell.Type.Name == ColumnRoleGrid.RowVersion && _traits.AssignsRowVersions)
            : _role.IsKey && !_traits.AssignsKeys;

    /// <summary>対象の列が、普通の取得と更新から外れるか</summary>
    private bool IsExcluded =>
        _cell.Type.Name == ColumnRoleGrid.Unbounded
        && _cell.Variant != ColumnRoleVariant.IncludeUnbounded
        && _traits.ExcludesUnbounded;

    /// <summary>EditModel が対象の列を持つか（配列と inet の列は載らない）</summary>
    private bool IsInEditModel =>
        _cell.Type.Name is not (ColumnRoleGrid.Array or ColumnRoleGrid.IpAddress);

    /// <summary>全部の手順を流す</summary>
    /// <returns>期待と違った手順と、その中身</returns>
    public async Task<IReadOnlyList<(string Step, string Detail)>> RunAsync()
    {
        foreach (var number in new[] { 1, 2 })
        {
            await StepAsync(Insert, () => InsertAsync(number));
        }

        if (_rows.Count == 0)
        {
            return _problems;
        }

        foreach (var row in _rows)
        {
            await StepAsync(Get, () => GetAsync(row));
        }

        if (_kids is not null && _rows[0] is { Number: 1, Value: not null })
        {
            await StepAsync(InsertKids, InsertKidsAsync);
        }

        foreach (var row in _rows)
        {
            await StepAsync(
                Clone,
                () => CheckCopy(Clone, row, ProbeKit.Call(row.Entity, "Clone")!)
            );
            await StepAsync(Transfer, () => CheckCopy(Transfer, row, RoundTrip(row.Entity)));
            await StepAsync(Uniqueness, () => CheckOwnUniquenessAsync(row));
            await StepAsync(
                References,
                () => CheckReferencesAsync(References, row, _holders, row.Entity)
            );
            // 読み込んだ行のキーは、インメモリのストアの行とインスタンスを共有する
            await StepAsync(
                References,
                () => CheckReferencesAsync(References, row, _holders, WithOwnKey(row))
            );
        }

        await StepAsync(Uniqueness, CheckDuplicateUniquenessAsync);
        await StepAsync(Order, CheckOrderAsync);

        foreach (var row in _rows)
        {
            await CheckEditModelAsync(row);
        }

        await StepAsync(EditModelList, CheckEditModelList);

        // 行を読めない組は、get の手順が報告する
        if (_rows.Count == 2 && _problems.All(problem => problem.Step != Get))
        {
            await StepAsync(EditModelStoredList, CheckStoredEditModelListAsync);
        }

        await StepAsync(Update, UpdateAsync);

        // 全部の列を書く実装先では、読み込んだ行の空の値も、更新が書く入力した値
        if (
            _cell.Type.Name == ColumnRoleGrid.Unbounded
            && !_traits.ExcludesUnbounded
            && WritesValue
            && _role.IsUnique
            && _kids is null
            && _rows.Count == 2
        )
        {
            await StepAsync(Uniqueness, CheckEnteredEmptyUniquenessAsync);
        }

        if (IsExcluded)
        {
            // 書き込みが断られても読み取りを見るので、手順を分ける
            var content = (byte[]?)_rows[0].Value;

            if (_role.ValueSource == ColumnValueSource.User)
            {
                await StepAsync(
                    StreamWrite,
                    async () => content = await WriteStreamAsync(_rows[0], content!)
                );
            }

            await StepAsync(StreamRead, () => ReadStreamAsync(_rows[0], content));

            if (WritesValue && _role.IsUnique && _rows.Count == 2)
            {
                await StepAsync(StreamDuplicate, () => WriteDuplicateStreamAsync(_rows[1]));
            }
        }

        if (_role.IsNullable && WritesValue)
        {
            await StepAsync(NullRow, CheckNullRowAsync);
        }

        await StepAsync(Delete, DeleteAsync);

        return _problems;
    }

    private async Task InsertAsync(int number)
    {
        var entity = NewHolder(number);

        if (WritesValue)
        {
            Assign(entity, Value, number == 1 ? _values.First : _values.Second);
        }

        await CallAsync(_holders, "InsertAsync", entity);
        _rows.Add(new StoredRow(number, entity, ExpectedAt(number)));
    }

    /// <summary>保存した値の期待（書いた値・式の値・採番。保存先が決めない列は null＝読んだ値に任せる）</summary>
    private object? ExpectedAt(int number)
    {
        if (WritesValue)
        {
            return number == 1 ? _values.First : _values.Second;
        }

        if (!_traits.EvaluatesColumns)
        {
            return null;
        }

        return _role.ValueSource == ColumnValueSource.Computed
            ? _values.ComputedAt(number)
            : Convert.ChangeType(number, _values.First.GetType(), CultureInfo.InvariantCulture);
    }

    private async Task GetAsync(StoredRow row)
    {
        var read = await ReadAsync(row);

        if (read is null)
        {
            Problem(Get, $"{row.Number} 行目を、書いたキーで読めない");
            return;
        }

        row.Entity = read;
        var stored = await StoredValueAsync(row, read);

        if (row.Value is not null && !ColumnTypeRoleValues.Same(stored, row.Value))
        {
            Problem(
                Get,
                $"{row.Number} 行目の値が {ColumnTypeRoleValues.Text(stored)}（期待 {ColumnTypeRoleValues.Text(row.Value)}）"
            );
        }

        row.Value ??= stored;
    }

    private Task<object?> ReadAsync(StoredRow row) =>
        CallAsync(_holders, "GetByIdAsync", KeyOf(row));

    /// <summary>保存されている値（除外した列は、列を読む取得で読む）</summary>
    private async Task<object?> StoredValueAsync(StoredRow row, object read)
    {
        if (!IsExcluded)
        {
            return ValueOf(read);
        }

        var query = ProbeKit.Call(ProbeKit.Call(_holders, "Query")!, "WithUnboundedBinary")!;
        var rows = (IEnumerable)(await CallAsync(query, "ToListAsync"))!;

        return ValueOf(
            rows.Cast<object>().Single(entity => Equals(Raw(entity, "RowNo"), row.Number))
        );
    }

    private async Task InsertKidsAsync()
    {
        var parent = _rows[0];

        foreach (var number in new[] { 1, 2 })
        {
            var kid = Activator.CreateInstance(ProbeKit.Type(_assembly, "KidEntity"))!;
            Assign(kid, "KidNo", number);
            Assign(kid, "RequiredLink", LinkTo(parent, kid));

            if (number == 1)
            {
                Assign(kid, "OptionalLink", LinkTo(parent, kid));
            }

            await CallAsync(_kids!, "InsertAsync", kid);
        }

        _hasKids = true;
    }

    private object LinkTo(StoredRow parent, object kid) =>
        _role.Referenced switch
        {
            ColumnReference.OtherUnique => CodeOf(parent.Number),
            ColumnReference.Narrower => Convert.ChangeType(
                parent.Value!,
                ContentType(kid.GetType().GetProperty("RequiredLink")!.PropertyType),
                CultureInfo.InvariantCulture
            ),
            _ => parent.Value!,
        };

    private Task CheckCopy(string step, StoredRow row, object copy)
    {
        var (expected, actual) = (ValueOf(row.Entity), ValueOf(copy));

        if (!ColumnTypeRoleValues.Same(expected, actual))
        {
            Problem(
                step,
                $"{ColumnTypeRoleValues.Text(expected)} が {ColumnTypeRoleValues.Text(actual)} になった"
            );
        }

        return Task.CompletedTask;
    }

    private object RoundTrip(object entity) =>
        JsonSerializer.Deserialize(
            JsonSerializer.Serialize(entity, _entityType, RemoteJson.Options),
            _entityType,
            RemoteJson.Options
        )!;

    private async Task CheckOwnUniquenessAsync(StoredRow row)
    {
        var found = await ViolationsOfAsync(row.Entity);

        if (found.Count > 0)
        {
            Problem(Uniqueness, $"自分の行を重複と答えた: {string.Join(" / ", found)}");
        }
    }

    /// <summary>1 行目と同じ値の新しい行は、一意な列だけを重複と答える（NULL どうしは <see cref="CheckNullRowAsync"/> が見る）</summary>
    private async Task CheckDuplicateUniquenessAsync()
    {
        if (!WritesValue || _role.IsKey)
        {
            return;
        }

        var entity = NewHolder(9);
        Assign(entity, Value, _values.First);
        var found = await ViolationsOfAsync(entity);
        string[] expected = _role.IsUnique ? [Value] : [];

        if (!found.SequenceEqual(expected))
        {
            Problem(
                Uniqueness,
                $"1 行目と同じ値の新しい行の重複が [{string.Join(" / ", found)}]（期待 [{string.Join(" / ", expected)}]）"
            );
        }

        if (_role.IsUniqueWithNote)
        {
            await CheckCompositeUniquenessAsync(entity);
        }
    }

    /// <summary>2 行目が持つ空の値を、読み込んだ 1 行目へ入れると、重複と答える（保存した値へ読み替えない）</summary>
    private async Task CheckEnteredEmptyUniquenessAsync()
    {
        var other = (await ReadAsync(_rows[1]))!;
        Assign(other, Value, Array.Empty<byte>());
        await CallAsync(_holders, "UpdateAsync", other);

        var entity = (await ReadAsync(_rows[0]))!;
        Assign(entity, Value, Array.Empty<byte>());
        var found = await ViolationsOfAsync(entity);

        if (!found.SequenceEqual([Value]))
        {
            Problem(
                Uniqueness,
                $"2 行目と同じ空の値を入れた 1 行目の重複が [{string.Join(" / ", found)}]（期待 [{Value}]）"
            );
        }
    }

    /// <summary>複合の一意制約は、両方の列が同じ行だけを重複と答える（片方だけ同じ行は、読み込んだ行を直した形も含めて答えない）</summary>
    /// <param name="sameValue">対象の列が 1 行目と同じ新しい行</param>
    private async Task CheckCompositeUniquenessAsync(object sameValue)
    {
        Assign(sameValue, "Note", NoteOf(1));
        var both = await ViolationsOfAsync(sameValue);

        if (!both.SequenceEqual([$"{Value},Note"]))
        {
            Problem(
                Uniqueness,
                $"1 行目と両方の列が同じ新しい行の重複が [{string.Join(" / ", both)}]（期待 [{Value},Note]）"
            );
        }

        if (_rows.Count < 2 || await ReadAsync(_rows[0]) is not { } read)
        {
            return;
        }

        Assign(read, "Note", NoteOf(2));
        var noteOnly = await ViolationsOfAsync(read);

        if (noteOnly.Count > 0)
        {
            Problem(
                Uniqueness,
                $"2 行目と note だけが同じ 1 行目を重複と答えた: {string.Join(" / ", noteOnly)}"
            );
        }
    }

    private async Task<List<string>> ViolationsOfAsync(object entity) =>
        [
            .. ((IEnumerable)(await CallAsync(_holders, "CheckUniquenessAsync", entity))!)
                .Cast<object>()
                .Select(violation =>
                    string.Join(",", (IEnumerable<string>)ProbeKit.Get(violation, "PropertyNames")!)
                ),
        ];

    /// <summary>参照されている行は、参照する 2 つの外部キーを答え、参照されていない行は何も答えない</summary>
    private async Task CheckReferencesAsync(
        string step,
        StoredRow row,
        object target,
        params object[] arguments
    )
    {
        var found = ((IEnumerable)(await CallAsync(target, "CheckReferencesAsync", arguments))!)
            .Cast<object>()
            .Select(reference =>
                string.Join(
                    ",",
                    (IEnumerable<string>)ProbeKit.Get(reference, "ChildPropertyNames")!
                )
            )
            .Order(StringComparer.Ordinal)
            .ToList();
        string[] expected = IsReferenced(row) ? ["OptionalLink", "RequiredLink"] : [];

        if (!found.SequenceEqual(expected))
        {
            Problem(
                step,
                $"{row.Number} 行目の参照が [{string.Join(" / ", found)}]（期待 [{string.Join(" / ", expected)}]）"
            );
        }
    }

    /// <summary>行が参照されているか（列の C# の型が違う外部キーと NULL の値は、どの実装先でも数えない。子の行を足せなかった組は数えない）</summary>
    private bool IsReferenced(StoredRow row) =>
        _hasKids
        && _role.Referenced switch
        {
            ColumnReference.Same => row.Value is not null
                && ColumnTypeRoleValues.Same(row.Value, _rows[0].Value),
            ColumnReference.OtherUnique => row.Number == 1,
            _ => false,
        };

    private async Task CheckOrderAsync()
    {
        var parameter = Expression.Parameter(_entityType);
        var selector = Expression.Lambda(
            typeof(Func<,>).MakeGenericType(_entityType, typeof(object)),
            Expression.Convert(Expression.Property(parameter, Value), typeof(object)),
            parameter
        );
        var query = ProbeKit.Call(_holders, "Query")!;
        var ordered = query.GetType().GetMethod("OrderBy")!.Invoke(query, [selector])!;
        var found = ((IEnumerable)(await CallAsync(ordered, "ToListAsync"))!)
            .Cast<object>()
            .Select(entity => Raw(entity, "Note"))
            .ToList();

        // 値を保存先が決めない列は、どの行も同じ既定値のままなので並びを問わない
        if (!WritesValue && !_traits.EvaluatesColumns)
        {
            return;
        }

        var expected = _rows.Select(row => (object?)NoteOf(row.Number)).ToList();

        if (_values.SecondSortsFirst && WritesValue)
        {
            expected.Reverse();
        }

        if (!found.SequenceEqual(expected))
        {
            Problem(
                Order,
                $"並びが [{string.Join(",", found)}]（期待 [{string.Join(",", expected)}]）"
            );
        }
    }

    private async Task CheckEditModelAsync(StoredRow row)
    {
        object? model = null;
        await StepAsync(
            EditModelLoad,
            () =>
            {
                var mapper = Activator.CreateInstance(ProbeKit.Type(_assembly, "HolderMapper"))!;
                model = Invoke(mapper, "CreateEditModel", row.Entity)!;
                var back = Invoke(mapper, "CreateEntity", model, true)!;

                if (!IsInEditModel || (IsExcluded && !WritesValue))
                {
                    return Task.CompletedTask;
                }

                if (IsExcluded)
                {
                    // 除外した列は取得で空になるので、値を持たせた行で往復を見る
                    var filled = NewHolder(row.Number);
                    Assign(filled, Value, _values.NewPair.Left);
                    var copy = Invoke(
                        mapper,
                        "CreateEntity",
                        Invoke(mapper, "CreateEditModel", filled)!,
                        true
                    )!;

                    return CheckCopy(EditModelLoad, new StoredRow(row.Number, filled, null), copy);
                }

                var loaded = ValueOf(model);

                if (!ColumnTypeRoleValues.Same(loaded, ValueOf(row.Entity)))
                {
                    Problem(
                        EditModelLoad,
                        $"読み込んだ値が {ColumnTypeRoleValues.Text(loaded)}（期待 {ColumnTypeRoleValues.Text(ValueOf(row.Entity))}）"
                    );
                }

                return CheckCopy(EditModelLoad, row, back);
            }
        );

        if (model is null)
        {
            return;
        }

        await StepAsync(
            EditModelUniqueness,
            async () =>
            {
                var answer = await CallAsync(model, "ValidateUniquenessAsync", _holders);

                if (answer?.ToString() != nameof(UniquenessCheckResult.Unique))
                {
                    Problem(
                        EditModelUniqueness,
                        $"読み込んだだけの {row.Number} 行目の答えが {answer}"
                    );
                }
            }
        );
        await StepAsync(
            EditModelReferences,
            () => CheckReferencesAsync(EditModelReferences, row, model, _holders)
        );
    }

    /// <summary>違う値の新しい 2 行と、NULL の新しい 2 行の一覧は検証を通り、一意な列が同じ値の 2 行は通らない</summary>
    private Task CheckEditModelList()
    {
        var (left, right) = _values.NewPair;

        if (NewList(left, right) is { Count: > 0 } errors)
        {
            Problem(EditModelList, $"違う値の新しい 2 行を断った: {string.Join(" / ", errors)}");
        }

        if (WritesValue && _role.IsUnique && IsInEditModel && NewList(left, left).Count == 0)
        {
            Problem(EditModelList, "一意な列が同じ値の新しい 2 行を通した");
        }

        // 新しい行の空の値は、取得していない値ではなく入力した値
        if (
            IsExcluded
            && WritesValue
            && _role.IsUnique
            && IsInEditModel
            && NewList(Array.Empty<byte>(), Array.Empty<byte>()).Count == 0
        )
        {
            Problem(EditModelList, "一意な列が空の新しい 2 行を通した");
        }

        if (
            WritesValue
            && _role.IsNullable
            && NewList(left: null, right: null) is { Count: > 0 } nullErrors
        )
        {
            Problem(EditModelList, $"NULL の新しい 2 行を断った: {string.Join(" / ", nullErrors)}");
        }

        return Task.CompletedTask;
    }

    /// <summary>新しい 2 行を画面の一覧へ足して検証したエラー</summary>
    private List<string> NewList(object? left, object? right)
    {
        var mapper = Activator.CreateInstance(ProbeKit.Type(_assembly, "HolderMapper"))!;
        var modelType = ProbeKit.Type(_assembly, "HolderEditModel");
        var list = Activator.CreateInstance(
            typeof(EditModelCollection<>).MakeGenericType(modelType)
        )!;

        foreach (var (number, value) in new[] { (7, left), (8, right) })
        {
            // 挿入する行の印（印の無い行は、保存した行とみなされる）
            var entity = NewHolder(number);
            ((EntityBaseCore)entity).RowState = RowState.Added;

            if (WritesValue && value is not null)
            {
                Assign(entity, Value, value);
            }

            ((IList)list).Add(Invoke(mapper, "CreateEditModel", entity));
        }

        return (bool)Invoke(list, "Validate")!
            ? []
            :
            [
                .. ((IEnumerable)Invoke(list, "CollectErrors")!)
                    .Cast<object>()
                    .Select(error => $"{ProbeKit.Get(error, "Property")}"),
            ];
    }

    /// <summary>
    /// 読み込んだ 2 行の一覧は検証を通る（除外した列はどの行も同じ空に見えるので、一意な列では 2 行の値を同じと取り違えうる）
    /// </summary>
    private async Task CheckStoredEditModelListAsync()
    {
        var read = new List<object>();

        foreach (var row in _rows)
        {
            read.Add((await ReadAsync(row))!);
        }

        if (StoredListErrors(read) is { Count: > 0 } errors)
        {
            Problem(
                EditModelStoredList,
                $"読み込んだだけの 2 行を断った: {string.Join(" / ", errors)}"
            );
        }

        if (!IsExcluded || !_role.IsUnique)
        {
            return;
        }

        // 列を読む取得の行は値を持つので、違う値の 2 行は通り、同じ値の 2 行は通らない
        var query = ProbeKit.Call(ProbeKit.Call(_holders, "Query")!, "WithUnboundedBinary")!;
        var filled = ((IEnumerable)(await CallAsync(query, "ToListAsync"))!)
            .Cast<object>()
            .Where(entity => _rows.Any(row => Equals(Raw(entity, "RowNo"), row.Number)))
            .ToList();

        if (StoredListErrors(filled) is { Count: > 0 } filledErrors)
        {
            Problem(
                EditModelStoredList,
                $"列も読み込んだ、値の違う 2 行を断った: {string.Join(" / ", filledErrors)}"
            );
        }

        var value = filled[0].GetType().GetProperty(Value)!;
        value.SetValue(filled[1], value.GetValue(filled[0]));

        if (value.GetValue(filled[0]) is not null && StoredListErrors(filled).Count == 0)
        {
            Problem(EditModelStoredList, "列も読み込んだ、値が同じ 2 行を通した");
        }
    }

    /// <summary>読み込んだ行を画面の一覧へ足して検証したエラーのプロパティの名前</summary>
    private List<string> StoredListErrors(IEnumerable<object> entities)
    {
        var mapper = Activator.CreateInstance(ProbeKit.Type(_assembly, "HolderMapper"))!;
        var list = Activator.CreateInstance(
            typeof(EditModelCollection<>).MakeGenericType(
                ProbeKit.Type(_assembly, "HolderEditModel")
            )
        )!;

        foreach (var entity in entities)
        {
            ((IList)list).Add(Invoke(mapper, "CreateEditModel", entity));
        }

        return (bool)Invoke(list, "Validate")!
            ? []
            :
            [
                .. ((IEnumerable)Invoke(list, "CollectErrors")!)
                    .Cast<object>()
                    .Select(error => $"{ProbeKit.Get(error, "Property")}"),
            ];
    }

    private async Task UpdateAsync()
    {
        var row = _rows[0];
        var entity = await ReadAsync(row);

        if (entity is null)
        {
            // 読めないことは get の手順が報告する
            return;
        }

        Assign(entity, "Note", 77);
        var changed = ChangedValue();

        if (changed is not null)
        {
            Assign(entity, Value, changed);
        }

        if (!Equals(await CallAsync(_holders, "UpdateAsync", entity), true))
        {
            Problem(Update, "行に当たらない");
        }

        var read = (await ReadAsync(row))!;
        var stored = await StoredValueAsync(row, read);
        var expected = changed ?? row.Value;

        if (!Equals(Raw(read, "Note"), 77))
        {
            Problem(Update, "変えた列が保存されない");
        }

        // 行バージョンは更新のたびに変わる
        if (WritesValue && !ColumnTypeRoleValues.Same(stored, expected))
        {
            Problem(
                Update,
                $"更新の後の値が {ColumnTypeRoleValues.Text(stored)}（期待 {ColumnTypeRoleValues.Text(expected)}）"
            );
        }
    }

    /// <summary>更新で書く値（主キー・参照されている列・行バージョン・除外した列は変えない）</summary>
    private object? ChangedValue() =>
        !WritesValue
        || _role.IsKey
        || _role.Referenced == ColumnReference.Same
        || _cell.Type.Name == ColumnRoleGrid.RowVersion
        || IsExcluded
            ? null
            : _values.Third ?? (_role.IsUnique ? null : _values.Second);

    /// <summary>除外した列へ Stream で書き、書いた内容を返す（参照されている列には同じ値を書く）</summary>
    private async Task<byte[]> WriteStreamAsync(StoredRow row, byte[] current)
    {
        byte[] content = _role.Referenced == ColumnReference.Same ? current : [7, 8, 9];
        using var source = new MemoryStream(content);

        if (!Equals(await CallAsync(_holders, "WriteValAsync", KeyOf(row), source), true))
        {
            Problem(StreamWrite, "書き込みが行に当たらない");
        }

        return content;
    }

    /// <summary>一意な列へ、1 行目が持つ中身を Stream で書くと一意制約が断り、行の中身は前のまま残る</summary>
    /// <param name="row">書く行（2 行目）</param>
    private async Task WriteDuplicateStreamAsync(StoredRow row)
    {
        using var stored = new MemoryStream();
        await CallAsync(_holders, "ReadValAsync", KeyOf(_rows[0]), stored);
        using var source = new MemoryStream(stored.ToArray());
        var refusal = await Record.ExceptionAsync(() =>
            CallAsync(_holders, "WriteValAsync", KeyOf(row), source)
        );

        if (refusal is null)
        {
            Problem(StreamDuplicate, "1 行目と同じ中身の書き込みが通った");
        }
        else if (!refusal.ToString().Contains("UNIQUE constraint", StringComparison.Ordinal))
        {
            Problem(StreamDuplicate, $"一意制約でない理由で断った: {refusal.Message}");
        }

        using var kept = new MemoryStream();
        await CallAsync(_holders, "ReadValAsync", KeyOf(row), kept);

        if (!kept.ToArray().SequenceEqual((byte[])row.Value!))
        {
            Problem(
                StreamDuplicate,
                $"書き込みの後の中身が {ColumnTypeRoleValues.Text(kept.ToArray())}（期待 {ColumnTypeRoleValues.Text(row.Value)}）"
            );
        }
    }

    /// <summary>除外した列を Stream で読む（書き込みが断られた後は、前の内容のまま）</summary>
    private async Task ReadStreamAsync(StoredRow row, byte[]? content)
    {
        using var destination = new MemoryStream();
        var found = await CallAsync(_holders, "ReadValAsync", KeyOf(row), destination);

        // 値の無い列は、内容を書かずに false を返す
        if (
            !Equals(found, content is not null)
            || !destination.ToArray().SequenceEqual(content ?? [])
        )
        {
            Problem(
                StreamRead,
                $"読んだ内容が {ColumnTypeRoleValues.Text(destination.ToArray())}（期待 {ColumnTypeRoleValues.Text(content)}）"
            );
        }
    }

    private async Task CheckNullRowAsync()
    {
        var entity = NewHolder(3);
        await CallAsync(_holders, "InsertAsync", entity);
        var row = new StoredRow(3, entity, null);
        var read = await ReadAsync(row);

        if (read is null || ValueOf(read) is not null)
        {
            Problem(NullRow, "NULL の行を NULL のまま読めない");
            return;
        }

        row.Entity = read;
        Assign(read, "Note", 78);

        if (!Equals(await CallAsync(_holders, "UpdateAsync", read), true))
        {
            Problem(NullRow, "更新が行に当たらない");
        }

        await CheckOwnUniquenessAsync(row);
        var references = (IEnumerable)
            (await CallAsync(_holders, "CheckReferencesAsync", row.Entity))!;

        if (references.Cast<object>().Any())
        {
            Problem(NullRow, "NULL の行を参照されていると答えた");
        }

        // NULL どうしは重複にならない。保存した NULL の行があるので、事前チェックも書き込みも比べる相手を持つ
        var other = NewHolder(4);
        var found = await ViolationsOfAsync(other);

        if (found.Count > 0)
        {
            Problem(NullRow, $"NULL の新しい行を重複と答えた: {string.Join(" / ", found)}");
        }

        await CallAsync(_holders, "InsertAsync", other);

        if (await ReadAsync(new StoredRow(4, other, null)) is null)
        {
            Problem(NullRow, "2 つ目の NULL の行を読めない");
        }
    }

    private async Task DeleteAsync()
    {
        if (_rows.SingleOrDefault(row => row.Number == 2) is not { } row)
        {
            return;
        }

        if (!Equals(await CallAsync(_holders, "DeleteAsync", KeyOf(row)), true))
        {
            Problem(Delete, "書いたキーの削除が行に当たらない");
        }
        else if (await ReadAsync(row) is not null)
        {
            Problem(Delete, "削除した行を読めた");
        }
    }

    /// <summary>対象の列のほかを埋めた行</summary>
    private object NewHolder(int number)
    {
        var entity = Activator.CreateInstance(_entityType)!;
        Assign(entity, "Note", NoteOf(number));

        if (!_role.IsKey)
        {
            Assign(entity, "RowNo", number);
        }

        if (_role.HasOtherUnique || _role.Referenced == ColumnReference.OtherUnique)
        {
            Assign(entity, "Code", CodeOf(number));
        }

        return entity;
    }

    private static int NoteOf(int number) => 100 + number;

    private static int CodeOf(int number) => 10 + number;

    /// <summary>行のキー（同じ値の、別のインスタンス）</summary>
    private object KeyOf(StoredRow row)
    {
        var holder = Activator.CreateInstance(_entityType)!;
        var name = _role.IsKey ? Value : "RowNo";
        Assign(holder, name, _role.IsKey ? row.Value! : row.Number);

        return ProbeKit.Get(holder, name)!;
    }

    /// <summary>行の写し（キーは同じ値の、別のインスタンス。画面や通信から届いた行の形）</summary>
    /// <remarks>列を 1 つずつ写す。JSON を通す複製は、動かない型を手順 <see cref="Clone"/> が別に見張る。</remarks>
    private object WithOwnKey(StoredRow row)
    {
        var copy = Activator.CreateInstance(_entityType)!;

        // 定義メタの属性は、中立の型で表せない列（rowversion・cidr）に付かないので、列の目印に使わない
        foreach (var property in _entityType.GetProperties())
        {
            if (
                property.DeclaringType == _entityType
                && property.CanWrite
                && !property.IsDefined(typeof(NavigationReferenceAttribute), inherit: true)
            )
            {
                property.SetValue(copy, property.GetValue(row.Entity));
            }
        }

        _entityType.GetProperty(_role.IsKey ? Value : "RowNo")!.SetValue(copy, KeyOf(row));
        ((EntityBaseCore)copy).RowState = ((EntityBaseCore)row.Entity).RowState;

        return copy;
    }

    private object? ValueOf(object target) => Raw(target, Value);

    /// <summary>プロパティの値（値オブジェクトは中身）</summary>
    private object? Raw(object target, string name)
    {
        var value = ProbeKit.Get(target, name);

        return value is not null && value.GetType().Assembly == _assembly
            ? ProbeKit.Get(value, "Value")
            : value;
    }

    /// <summary>プロパティへ値の写しを書く（値オブジェクトの列は中身から作る）</summary>
    private void Assign(object target, string name, object value)
    {
        var property = target.GetType().GetProperty(name)!;
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        var fresh = ColumnTypeRoleValues.Fresh(value);
        property.SetValue(
            target,
            type.Assembly == _assembly ? ProbeKit.CallStatic(type, "Create", fresh) : fresh
        );
    }

    /// <summary>プロパティの中身の型（NULL 許容と値オブジェクトを外す）</summary>
    private Type ContentType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        return type.Assembly == _assembly ? type.GetProperty("Value")!.PropertyType : type;
    }

    private void Problem(string step, string detail) => _problems.Add((step, detail));

    private async Task StepAsync(string step, Func<Task> body)
    {
        try
        {
            await body();
        }
        catch (Exception ex)
        {
            var cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            var root = cause.GetBaseException();
            Problem(
                step,
                $"{cause.GetType().Name}: {cause.Message}"
                    + (
                        ReferenceEquals(root, cause)
                            ? ""
                            : $" ← {root.GetType().Name}: {root.Message}"
                    )
            );
        }
    }

    private static async Task<object?> CallAsync(
        object target,
        string name,
        params object?[] arguments
    )
    {
        var task = (Task)Invoke(target, name, arguments)!;
        await task;

        return task.GetType().GetProperty("Result")?.GetValue(task);
    }

    /// <summary>公開のメソッドを呼ぶ（末尾の省略できる引数は既定値で埋める）</summary>
    private static object? Invoke(object target, string name, params object?[] arguments)
    {
        var type = target.GetType();
        var method =
            type.GetInterfaces()
                .Prepend(type)
                .SelectMany(owner => owner.GetMethods())
                .FirstOrDefault(candidate =>
                    candidate.Name == name
                    && candidate.GetParameters() is var parameters
                    && parameters.Length >= arguments.Length
                    && parameters.Skip(arguments.Length).All(parameter => parameter.IsOptional)
                    && parameters
                        .Zip(arguments)
                        .All(pair => pair.First.ParameterType.IsInstanceOfType(pair.Second))
                )
            ?? throw new InvalidOperationException(
                $"{type.Name}.{name}（引数 {arguments.Length} 個）が無い"
            );
        var defaults = method
            .GetParameters()
            .Skip(arguments.Length)
            .Select(parameter =>
                parameter.ParameterType == typeof(CancellationToken)
                    ? CancellationToken.None
                    : parameter.DefaultValue
            );

        return method.Invoke(target, [.. arguments, .. defaults]);
    }

    /// <summary>保存した行（番号・手元の Entity・保存した値）</summary>
    private sealed class StoredRow(int number, object entity, object? value)
    {
        public int Number { get; } = number;

        public object Entity { get; set; } = entity;

        public object? Value { get; set; } = value;
    }
}
