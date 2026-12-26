using System.Security.Cryptography;
using System.Text;
using QuickER.Dialects;

namespace QuickER.Model;

/// <summary>
/// ER 図操作ツールがリレーションを名指しし、その名前で選ばせるときの名前（図の全部のリレーションが持つ）
/// </summary>
/// <remarks>
/// <para>
/// 名前は、保存された制約名・DDL が付ける名前（<see cref="ConstraintNames.ResolveForeignKeyNamesById"/>）・どちらも無い関係
/// （外部キーを作らない名前の無い関係＝論理・多対多・列の対応なし）の「選ぶための名前」のどれか。選ぶための名前は
/// <c>unnamed-</c> ＋ リレーションの Id の SHA-256 の先頭 8 桁（16 進の小文字）で、ほかの関係の名前とぶつかる間は桁を増やす
/// （選ぶための名前どうしがぶつかれば両方を伸ばす）。
/// </para>
/// <para>
/// 選ぶための名前は図に保存せず、DDL・差分・C# 生成・GUI の画面では使わない。並び順やほかの関係の有無からでなく Id から作るのは、
/// 関係を 1 本消した後に、消した関係の名前を別の関係が引き継がないようにするため（引き継ぐと、同じ呼び出しをもう 1 度送った
/// エージェントが別の関係を消す）。
/// </para>
/// <para>
/// 示す所（要約・答え・候補の一覧・名前付きクエリの Include）と選ぶ所（<c>constraint_name</c>）は、両ホストともこの型だけを通す。
/// 片方が別に名前を求めると、示された名前で選べない関係ができる。値は作った時点の図のもので、後で図を変えても変わらない。
/// </para>
/// </remarks>
public sealed class RelationshipSelectionNames
{
    /// <summary>選ぶための名前の前置き</summary>
    private const string HandlePrefix = "unnamed-";

    /// <summary>選ぶための名前に使うハッシュの桁数の下限（ぶつかる間だけ増やす）</summary>
    private const int MinimumHashLength = 8;

    private readonly IReadOnlyList<Entry> _entries;
    private readonly Dictionary<Guid, Entry> _byId;

    private RelationshipSelectionNames(IReadOnlyList<Entry> entries)
    {
        _entries = entries;
        _byId = entries.ToDictionary(entry => entry.Id);
    }

    /// <summary>名前の出どころ</summary>
    private enum NameKind
    {
        /// <summary>図に保存された制約名</summary>
        Stored,

        /// <summary>名前の無い外部キーに DDL が付ける名前</summary>
        Default,

        /// <summary>選ぶための名前（図にも DB にも無い）</summary>
        Handle,
    }

    /// <summary>図の全部のリレーションの名前を求める（図は書き換えない）</summary>
    /// <param name="diagram">図</param>
    /// <param name="limit">既定名に使う識別子の長さの上限（図の対象 DBMS の上限）</param>
    public static RelationshipSelectionNames Resolve(ErDiagram diagram, IdentifierLengthLimit limit)
    {
        var ddlNames = ConstraintNames.ResolveForeignKeyNamesById(diagram, limit);
        var handles = ResolveHandles(
            diagram
                .Relationships.Select(relationship => relationship.Id)
                .Where(id => !ddlNames.ContainsKey(id)),
            ddlNames.Values
        );
        var tables = new Dictionary<Guid, Entity>();

        foreach (var table in diagram.Entities)
        {
            tables.TryAdd(table.Id, table);
        }

        return new RelationshipSelectionNames([
            .. diagram.Relationships.Select(relationship =>
            {
                var parent = tables.GetValueOrDefault(relationship.SourceEntityId);
                var child = tables.GetValueOrDefault(relationship.TargetEntityId);
                var hasDdlName = ddlNames.TryGetValue(relationship.Id, out var ddlName);

                return new Entry(
                    relationship.Id,
                    relationship.SourceEntityId,
                    relationship.TargetEntityId,
                    hasDdlName ? ddlName! : handles[relationship.Id],
                    !hasDdlName ? NameKind.Handle
                        : string.IsNullOrWhiteSpace(relationship.ConstraintName) ? NameKind.Default
                        : NameKind.Stored,
                    $"'{parent?.TableName}' → '{child?.TableName}'",
                    DescribePairs(relationship.ColumnPairs, parent, child)
                );
            }),
        ]);
    }

    /// <summary>その名前がリレーションを選ぶか（前後の空白を除き、大文字小文字を区別しない）</summary>
    /// <param name="relationshipId">リレーションの Id</param>
    /// <param name="name">ツールの引数の名前</param>
    public bool Selects(Guid relationshipId, string? name) =>
        SchemaNames.AreSame(_byId[relationshipId].Name, name);

    /// <summary>リレーションを選ぶ名前（印を付けない）</summary>
    /// <param name="relationshipId">リレーションの Id</param>
    public string NameOf(Guid relationshipId) => _byId[relationshipId].Name;

    /// <summary>
    /// ツールの答えに書く英語の表記（保存された名前はそのまま・DDL が付ける名前は <c>(default name)</c> を添える・
    /// 選ぶための名前は <c>(unnamed; select it with "…")</c>）
    /// </summary>
    /// <param name="relationshipId">リレーションの Id</param>
    /// <remarks>印は表示言語に依らず英語。エージェントが読んで引数に書き戻す記録の一部で、ホストごとに変えると読み方が割れる。</remarks>
    public string Describe(Guid relationshipId) => Describe(_byId[relationshipId]);

    /// <summary>変更の後の表記と、名前が替わったときは前の名前</summary>
    /// <param name="before">変更の前の図の名前</param>
    /// <param name="relationshipId">変更の後も残るリレーションの Id</param>
    /// <remarks>
    /// 名前の無い外部キーは、列の対応が外れると外部キーを作らなくなり、選ぶ名前も替わる。前の名前だけを示すと、続けて直す呼び出しが
    /// その名前で選べないか、名前を引き継いだ別の関係に当たる。前の名前は、読み手が知っている名前と結び付けるために添える。
    /// </remarks>
    public string DescribeSince(RelationshipSelectionNames before, Guid relationshipId)
    {
        var current = Describe(relationshipId);

        return
            before._byId.TryGetValue(relationshipId, out var old)
            && !SchemaNames.AreSame(old.Name, NameOf(relationshipId))
            ? $"{current} (was '{old.Name}' before this call)"
            : current;
    }

    /// <summary>候補のリレーションの表記を並べる（<see cref="Describe(Guid)"/> を「, 」で区切る）</summary>
    /// <param name="relationshipIds">リレーションの Id</param>
    public string DescribeAll(IEnumerable<Guid> relationshipIds) =>
        string.Join(", ", relationshipIds.Select(Describe));

    /// <summary>列の対応の英語の表記（<c>Id → CustomerId</c>・無ければ <c>no column pairs</c>）</summary>
    /// <param name="relationshipId">リレーションの Id</param>
    public string DescribeColumns(Guid relationshipId) => _byId[relationshipId].Columns;

    /// <summary>同じ親子の間にあるリレーションを、選ぶ名前と列の対応で並べる英語の文（無ければ null）</summary>
    /// <param name="sourceEntityId">親のテーブルの Id</param>
    /// <param name="targetEntityId">子のテーブルの Id</param>
    /// <remarks>
    /// 1 本消した答えに添える。残った関係の名前は消したことで変わりうるので、前に読んだ要約の名前のまま次を選ぶと違う関係に当たる。
    /// </remarks>
    public string? DescribeRemaining(Guid sourceEntityId, Guid targetEntityId)
    {
        var remaining = _entries
            .Where(entry =>
                entry.SourceEntityId == sourceEntityId && entry.TargetEntityId == targetEntityId
            )
            .Select(entry => $"{Describe(entry)}: {entry.Columns}")
            .ToList();

        return remaining.Count == 0
            ? null
            : $"Still between these tables in this direction: {string.Join("; ", remaining)}.";
    }

    /// <summary>新しい制約名として渡された名前が、図の中の関係の選ぶための名前なら、断る理由の英語の文（そうでなければ null）</summary>
    /// <param name="argument">引数の名前</param>
    /// <param name="name">渡された名前（省略・空は null を返す）</param>
    /// <remarks>
    /// 答えに出た選ぶための名前を新しい名前として渡すと、DB に作る制約名として図に残り、別の関係に渡せばその名前が指す関係も替わる。
    /// 図の中で今使っているものだけを断り、形が似ているだけの名前は通す（示す側がぶつからない桁数にする）。
    /// </remarks>
    public string? DescribeHandleAsNewName(string argument, string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && _entries.Any(entry =>
            entry.Kind == NameKind.Handle && SchemaNames.AreSame(entry.Name, name)
        )
            ? $"{argument} '{SchemaNames.ToStoredForm(name)}' only selects a relationship that has no constraint name; it is not a constraint name. Omit {argument} to leave the name as it is, or give another name."
            : null;

    /// <summary>
    /// 変更の前は別のリレーションを選んでいた名前を、変更の後に引き継いだリレーションを名指しする英語の注意文（無ければ null）
    /// </summary>
    /// <param name="before">変更の前の図の名前</param>
    /// <param name="after">変更の後の図の名前</param>
    /// <remarks>
    /// 名前の無い外部キーに DDL が付ける名前は並び順で決まるので、前の関係を消す・名付けると、次の関係がその名前になる。
    /// DDL の名前は変えられないので、替わったことを答えで知らせる。ただ名前が変わっただけの関係は挙げない。
    /// </remarks>
    public static string? DescribeHandovers(
        RelationshipSelectionNames before,
        RelationshipSelectionNames after
    )
    {
        var holders = before._entries.ToLookup(
            entry => entry.Name,
            entry => entry.Id,
            SchemaNames.Comparer
        );
        var items = after
            ._entries.Where(entry =>
                holders[entry.Name].Any() && !holders[entry.Name].Contains(entry.Id)
            )
            .Select(entry =>
                $"'{entry.Name}' now selects {entry.Tables} ({entry.Columns}), which "
                + (
                    before._byId.TryGetValue(entry.Id, out var old)
                        ? $"was '{old.Name}' before this call"
                        : "this call added"
                )
            )
            .ToList();

        return items.Count == 0 ? null : $"Note: {string.Join("; ", items)}.";
    }

    private static string Describe(Entry entry) =>
        entry.Kind switch
        {
            NameKind.Stored => entry.Name,
            NameKind.Default => $"{entry.Name} (default name)",
            _ => $"(unnamed; select it with \"{entry.Name}\")",
        };

    /// <summary>選ぶための名前を、ほかの名前とぶつからない桁数で決める</summary>
    /// <param name="relationshipIds">名前の無い、外部キーを作らないリレーションの Id</param>
    /// <param name="takenNames">ほかのリレーションの名前（保存された名前と DDL が付ける名前）</param>
    private static Dictionary<Guid, string> ResolveHandles(
        IEnumerable<Guid> relationshipIds,
        IEnumerable<string> takenNames
    )
    {
        var hashes = relationshipIds.ToDictionary(
            id => id,
            id =>
                Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id.ToString("D"))))
        );
        var taken = takenNames.ToHashSet(SchemaNames.Comparer);

        return hashes.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var length = MinimumHashLength;

                while (length < pair.Value.Length && IsAmbiguous(pair.Key, pair.Value, length))
                {
                    length++;
                }

                return HandlePrefix + pair.Value[..length];
            }
        );

        bool IsAmbiguous(Guid id, string hash, int length) =>
            taken.Contains(HandlePrefix + hash[..length])
            || hashes.Any(other =>
                other.Key != id
                && other.Value.AsSpan(0, length).SequenceEqual(hash.AsSpan(0, length))
            );
    }

    private static string DescribePairs(
        IReadOnlyList<RelationshipColumnPair> pairs,
        Entity? parent,
        Entity? child
    ) =>
        pairs.Count == 0
            ? "no column pairs"
            : string.Join(
                ", ",
                pairs.Select(pair =>
                    $"{ColumnName(parent, pair.SourceColumnId)} → {ColumnName(child, pair.TargetColumnId)}"
                )
            );

    private static string ColumnName(Entity? table, Guid columnId) =>
        table?.Columns.FirstOrDefault(column => column.Id == columnId)?.Name ?? "?";

    private sealed record Entry(
        Guid Id,
        Guid SourceEntityId,
        Guid TargetEntityId,
        string Name,
        NameKind Kind,
        string Tables,
        string Columns
    );
}
