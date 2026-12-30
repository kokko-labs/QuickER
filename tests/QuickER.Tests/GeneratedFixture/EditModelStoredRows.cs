using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>行が覚えている、店の行のこと</summary>
/// <param name="IsStored">店に行があると答えるか</param>
/// <param name="Parent">店の行が下に居ると覚えている親の EditModel（分からなければ null）</param>
internal readonly record struct EditModelStoredRow(bool IsStored, object? Parent)
{
    private const BindingFlags Flags =
        BindingFlags.Instance
        | BindingFlags.Public
        | BindingFlags.NonPublic
        | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<Type, Readers> ReadersOf = new();

    /// <summary>行の控えを反射で読む（控えの名前を変えると読めないと言って、作れないと宣言した組なら例外で赤になる）</summary>
    /// <param name="model">EditModel の実体</param>
    public static EditModelStoredRow Of(object model)
    {
        var readers = ReadersOf.GetOrAdd(model.GetType(), Readers.Of);
        var facts = readers.Row.GetValue(model)!;
        var below = readers.StoredBelow.GetValue(model);
        var id = PlRowFacts.ReadFacts(facts);

        if (PlRowFacts.Unreachable.TryGetValue(id, out var reason))
        {
            throw new UnreachableException($"作れないと宣言した控えの組になった: {id}（{reason}）");
        }

        return new(
            readers.Stored.GetValue(facts)!.ToString() == "Exists",
            below is null ? null : readers.Parent.GetValue(below)
        );
    }

    /// <summary>画面の親（公開の <c>ParentModel</c>。親の型ごとに狭い型で宣言し直されるので、基底の口で読む）</summary>
    /// <param name="model">EditModel の実体</param>
    public static object? ParentOf(object model) =>
        ReadersOf.GetOrAdd(model.GetType(), Readers.Of).ParentModel.GetValue(model);

    /// <summary>控えの読み口</summary>
    private sealed record Readers(
        FieldInfo Row,
        PropertyInfo Stored,
        FieldInfo StoredBelow,
        PropertyInfo Parent,
        PropertyInfo ParentModel
    )
    {
        /// <summary>型の読み口を作る</summary>
        public static Readers Of(Type type)
        {
            var row = Field(type, "_row");
            var below = Field(type, "_storedBelow");
            return new(
                row,
                Property(row.FieldType, "Stored"),
                below,
                Property(below.FieldType, "Parent"),
                Property(row.DeclaringType!, "ParentModel")
            );
        }

        private static FieldInfo Field(Type type, string name)
        {
            for (var current = type; current is not null; current = current.BaseType)
            {
                if (current.GetField(name, Flags) is { } field)
                {
                    return field;
                }
            }

            throw new InvalidOperationException($"{type} に行の控え {name} が無い");
        }

        private static PropertyInfo Property(Type type, string name) =>
            type.GetProperty(name, Flags)
            ?? throw new InvalidOperationException($"{type} に {name} が無い");
    }
}

/// <summary>突き合わせで食い違っても、赤にしない理由</summary>
internal enum EditModelNotCompared
{
    /// <summary>利用者が、店を見ずに言い切った行（<c>MarkAdded</c>・<c>MarkUnchanged</c>・<c>RowState</c> への代入・<c>AcceptChanges</c>・<c>AcceptRemoved</c>）</summary>
    Asserted,

    /// <summary>店での親が分からない行（親を通さずに読んだか保存した行。店にあるかどうかは見る）</summary>
    UnknownParent,

    /// <summary>保存したが、結果をまだ受け入れていない行（削除した行の下の行も）</summary>
    Waiting,

    /// <summary>フックが削除を飛ばした単一の子（根の Entity からは消した子と見分けられないので、消した行として受け入れる決まり）</summary>
    SkippedSingle,
}

/// <summary>突き合わせた行の数と、食い違っても赤にしなかった行の数</summary>
internal sealed class EditModelStoredRowCounts
{
    private readonly Dictionary<EditModelNotCompared, int> _notCompared = [];

    /// <summary>突き合わせた行の数</summary>
    public int Compared { get; set; }

    /// <summary>食い違っても赤にしなかった行を 1 つ数える</summary>
    /// <param name="reason">理由</param>
    public void Add(EditModelNotCompared reason) => _notCompared[reason] = this[reason] + 1;

    /// <summary>理由ごとの数</summary>
    /// <param name="reason">理由</param>
    public int this[EditModelNotCompared reason] => _notCompared.GetValueOrDefault(reason);

    /// <inheritdoc/>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"突き合わせた行 {Compared}・赤にしない食い違い（言い切り {this[EditModelNotCompared.Asserted]}・親が不明 {this[EditModelNotCompared.UnknownParent]}・待ち {this[EditModelNotCompared.Waiting]}・飛ばした単一の子 {this[EditModelNotCompared.SkippedSingle]}）"
        );
}

/// <summary>受け入れのたびに、全部の行が覚えている店の行と店での親を、本当の店と突き合わせる</summary>
/// <remarks>
/// <para>
/// 行の状態と次の保存は、行が覚えている 2 つのことから決まる。受け入れの読み違いと移動の覚え忘れは、次の保存を待たずにここで赤になる。
/// </para>
/// <para>
/// 見るのは、店から読み直した中身だけ。食い違っても赤にしない行は、理由（<see cref="EditModelNotCompared"/>）ごとに数えて、範囲ごとの宣言と
/// 照合する。理由は、テストが当てた手と保存した Entity の行だけから決め、製品には聞かない。
/// </para>
/// </remarks>
/// <param name="counts">数を足す先（列をまたいで同じもの）</param>
internal sealed class EditModelStoredRowCheck(EditModelStoredRowCounts counts)
{
    private readonly HashSet<string> _asserted = new(StringComparer.Ordinal);
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> _skippedSingles = new(StringComparer.Ordinal);

    /// <summary>利用者が状態を言い切った</summary>
    /// <param name="rows">言い切った行</param>
    public void Assert(IEnumerable<string> rows)
    {
        foreach (var row in rows)
        {
            _asserted.Add(row);
            _waiting.Remove(row);
        }
    }

    /// <summary>保存が通った</summary>
    /// <param name="rows">保存した Entity の行と、その下の行</param>
    public void Save(IEnumerable<string> rows) => _waiting.UnionWith(rows);

    /// <summary>フックが、単一の子の削除を飛ばした</summary>
    /// <param name="rows">飛ばした行</param>
    public void Skip(IEnumerable<string> rows) => _skippedSingles.UnionWith(rows);

    /// <summary>保存の結果を受け入れた（言い切りも、本当の結果で上書きされる）</summary>
    /// <param name="rows">受け入れた行</param>
    public void Accept(IEnumerable<string> rows)
    {
        foreach (var row in rows)
        {
            _asserted.Remove(row);
            _waiting.Remove(row);
            _skippedSingles.Remove(row);
        }
    }

    /// <summary>突き合わせる</summary>
    /// <param name="rows">行と、行が覚えていること（親は行の Id。分からなければ null）</param>
    /// <param name="store">本当の店の行と、その親（根は null）</param>
    /// <returns>理由の無い食い違い（並びは Id の順）</returns>
    public IReadOnlyList<(string Row, string Detail)> Compare(
        IEnumerable<(string Row, bool IsStored, string? Parent)> rows,
        IReadOnlyDictionary<string, string?> store
    )
    {
        var wrong = new List<(string Row, string Detail)>();

        foreach (var (row, isStored, parent) in rows)
        {
            counts.Compared++;
            var exists = store.TryGetValue(row, out var storedParent);
            string detail;

            if (isStored != exists)
            {
                detail = $"{row} を店に{(isStored ? "ある" : "無い")}と覚えている";
            }
            else if (!exists || parent == storedParent)
            {
                continue;
            }
            else if (parent is null)
            {
                counts.Add(EditModelNotCompared.UnknownParent);
                continue;
            }
            else
            {
                detail = $"{row} の店での親を {parent} と覚えている（店は {storedParent ?? "-"}）";
            }

            if (_waiting.Contains(row))
            {
                counts.Add(EditModelNotCompared.Waiting);
            }
            else if (_asserted.Contains(row))
            {
                counts.Add(EditModelNotCompared.Asserted);
            }
            else if (_skippedSingles.Contains(row))
            {
                counts.Add(EditModelNotCompared.SkippedSingle);
            }
            else
            {
                wrong.Add((row, detail));
            }
        }

        wrong.Sort();
        return wrong;
    }
}
