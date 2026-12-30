using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Restore;

/// <summary>DB の制約 1 つ（主キー・一意制約・外部キー）の、図の部品から切り離した記述</summary>
/// <remarks>
/// 読み直した DB の図とは部品の参照も Id も違うので、同期の前と後の制約は、この記述の種類・表・定義・名前で見分ける。
/// 作るのは <see cref="SchemaConstraints"/> と <see cref="PlannedConstraintChanges"/> だけ。
/// </remarks>
public sealed class SchemaConstraint
{
    private string? _definition;

    /// <summary>制約の種類</summary>
    public required ConstraintNameKind Kind { get; init; }

    /// <summary>制約の表（外部キーは子の表。取込の表名のまま）</summary>
    public required string Table { get; init; }

    /// <summary>制約名（DB が名前を持たない制約は <c>null</c>）</summary>
    public required string? Name { get; init; }

    /// <summary>構成列（制約の中の並びの順。外部キーは子の列）</summary>
    public required IReadOnlyList<string> Columns { get; init; }

    /// <summary>参照先の表（外部キーだけ）</summary>
    public string? ParentTable { get; init; }

    /// <summary>参照先の列（外部キーだけ。<see cref="Columns"/> と同じ並び）</summary>
    public IReadOnlyList<string> ParentColumns { get; init; } = [];

    /// <summary>親の行の削除のときの参照アクション（方言が表せる形へ畳んだ値）</summary>
    public ForeignKeyReferentialAction OnDelete { get; init; }

    /// <summary>親のキーの更新のときの参照アクション（方言が表せる形へ畳んだ値）</summary>
    public ForeignKeyReferentialAction OnUpdate { get; init; }

    /// <summary>列の組（外部キーだけ）</summary>
    internal IEnumerable<ForeignKeyColumnNamePair> ColumnPairs =>
        ParentColumns.Zip(Columns, (parent, child) => new ForeignKeyColumnNamePair(parent, child));

    /// <summary>名前を除いた定義の照合キー（主キー・一意制約は列の並び、外部キーは親の表・列の組の集合・参照アクション）</summary>
    /// <remarks>比べ方は差分と同じ（<see cref="SchemaDiffService"/>）。違えると、DB に在る制約を「無い」と答える。</remarks>
    internal string Definition =>
        _definition ??=
            $"{Kind}:{SignatureText.Part(SchemaNames.Key(Table))}"
            + (
                ParentTable is { } parent
                    ? $"{SignatureText.Part(SchemaNames.Key(parent))}{PlanIdentity.ForeignKeyPairSet(ColumnPairs)}:{OnDelete}:{OnUpdate}"
                    : UniqueConstraintNaming.ColumnListSignature(Columns)
            );

    /// <summary>同じ定義か（名前は見ない）</summary>
    /// <param name="other">比べる制約</param>
    internal bool HasSameDefinition(SchemaConstraint other) =>
        string.Equals(Definition, other.Definition, StringComparison.Ordinal);

    /// <summary>同じ名前か（綴りまで同じ。名前の無い制約どうしは同じとみなす）</summary>
    /// <remarks>
    /// どちらも DB から読んだ綴りなので、方言が大文字小文字を区別するかに依らず綴りのまま比べる。大文字小文字を畳むと、区別する方言で、
    /// 名前の大文字小文字だけが違う同じ定義の 2 本のうち、消えたのと違う方を答える。
    /// </remarks>
    /// <param name="other">比べる制約</param>
    internal bool HasSameName(SchemaConstraint other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal);

    /// <summary>表の中で同じ役目の制約か（主キーどうし・同じ名前の一意制約・同じ名前か同じ親と列の組の外部キー）</summary>
    /// <remarks>
    /// 定義の違う制約が、無くなった制約の代わりかを決める。図の定義で付けた制約が前の定義と違っても、同じ役目なら代わりとみなす。
    /// </remarks>
    /// <param name="other">比べる制約</param>
    internal bool HasSameRole(SchemaConstraint other)
    {
        if (Kind != other.Kind || !SchemaNames.AreSame(Table, other.Table))
        {
            return false;
        }

        return Kind switch
        {
            ConstraintNameKind.PrimaryKey => true,
            ConstraintNameKind.UniqueConstraint => HasSameName(other),
            _ => HasSameName(other)
                || (
                    SchemaNames.AreSame(ParentTable!, other.ParentTable!)
                    && string.Equals(
                        PlanIdentity.ForeignKeyPairSet(ColumnPairs),
                        PlanIdentity.ForeignKeyPairSet(other.ColumnPairs),
                        StringComparison.Ordinal
                    )
                ),
        };
    }

    /// <summary>名前と定義の短い文（デバッグとテストの失敗の文のためだけに使う）</summary>
    public override string ToString() =>
        $"{Name ?? "(no name)"} {Kind} {Table} ({string.Join(", ", Columns)})"
        + (
            ParentTable is null
                ? string.Empty
                : $" -> {ParentTable} ({string.Join(", ", ParentColumns)}) {OnDelete}/{OnUpdate}"
        );
}
