using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>参照チェック（<c>CheckReferencesAsync</c>）が数える外部キーの集合の正本</summary>
/// <remarks>
/// <para>
/// 数えるのは、DDL が作る外部キー（<see cref="ConstraintNames.DefinesForeignKey"/>＝多対多でなく、列ペアが 1 組以上で、
/// 両端の列を親子の表から引ける）のうち、参照先（親）が与えた表のものすべて。論理の外部キーかどうかは読まない
/// （DB に制約が無くても、子の行が親の値を使っていれば削除の判断に要るため）。列ペア 0 件・図に無い列を指す
/// リレーションは DDL と同じく黙って数えない（列ペアが正本で、推測で補わない）。
/// </para>
/// <para>
/// 外部キーの形としては数えられても、4 つの実装先（QuickER 版・EF Core・インメモリ・リモート）で同じ答えを
/// 出せないものは外し、理由を返す。子の表の主キーが 1 列でない（複合・主キーなし）ものは、QuickER 版のクエリの土台
/// （<c>EntitySaveMetadata</c>）とインメモリのストアが主キー 1 列の行しか扱えないため外す（判定は
/// <see cref="RepositoryEntity.HasSinglePrimaryKey"/>）。子の列と親の列の C# の型が違う列ペアを持つものは、等値の
/// 式に型の変換が入り、変換が列の側に乗ると翻訳器が断るか、値の側の縮める変換が別の行に当たるため外す。
/// </para>
/// <para>
/// Repository の生成モデル（per-entity の記述子と警告）だけがここを通す。<see cref="ConstraintNames.DefinesForeignKey"/>
/// を C# 生成の中で直接呼ぶのはここだけで、写しを作ると記述子と警告が数える集合と食い違う。
/// </para>
/// </remarks>
internal static class ReferenceCheckForeignKeys
{
    /// <summary>数えない理由</summary>
    public enum SkipReason
    {
        /// <summary>子の表の主キーが 1 列でない（複合・主キーなし）</summary>
        ChildWithoutSingleKey,

        /// <summary>子の列と親の列の C# の型が違う列ペアがある</summary>
        ColumnTypeMismatch,
    }

    /// <summary>数える外部キー 1 本</summary>
    /// <param name="Relationship">リレーション</param>
    /// <param name="Child">子の表</param>
    /// <param name="Pairs">列ペア（親の列と子の列・宣言順）</param>
    public sealed record Counted(
        Relationship Relationship,
        Entity Child,
        IReadOnlyList<(Column Parent, Column Child)> Pairs
    );

    /// <summary>数えない外部キー 1 本</summary>
    /// <param name="Relationship">リレーション</param>
    /// <param name="Child">子の表</param>
    /// <param name="Reason">数えない理由</param>
    /// <param name="MismatchedPair">型の違う最初の列ペア（<see cref="SkipReason.ColumnTypeMismatch"/> のときだけ）</param>
    public sealed record Skipped(
        Relationship Relationship,
        Entity Child,
        SkipReason Reason,
        (Column Parent, Column Child)? MismatchedPair
    );

    /// <summary>1 つの親の表について解決した結果</summary>
    /// <param name="Counted">数える外部キー（図のリレーションの並び順）</param>
    /// <param name="Skipped">外部キーの形だが数えないもの（図のリレーションの並び順）</param>
    public sealed record Resolution(IReadOnlyList<Counted> Counted, IReadOnlyList<Skipped> Skipped);

    /// <summary>親の表を参照する外部キーを、数えるものと理由つきで外すものに分ける</summary>
    /// <param name="diagram">図</param>
    /// <param name="parent">親（参照される側）の表</param>
    /// <param name="propertyTypeName">列の生成プロパティの型名（NULL 許容の <c>?</c> を除いたもの・値オブジェクトはその型名）</param>
    public static Resolution Resolve(
        ErDiagram diagram,
        Entity parent,
        Func<Column, string> propertyTypeName
    )
    {
        var counted = new List<Counted>();
        var skipped = new List<Skipped>();

        foreach (var relationship in diagram.Relationships)
        {
            if (relationship.SourceEntityId != parent.Id)
            {
                continue;
            }

            var child = diagram.Entities.FirstOrDefault(entity =>
                entity.Id == relationship.TargetEntityId
            );

            // DDL が作らない外部キー（多対多・列ペア 0 件・図に無い列・子の表が無い）は黙って数えない
            if (child is null || !ConstraintNames.DefinesForeignKey(relationship, parent, child))
            {
                continue;
            }

            if (!RepositoryEntity.HasSinglePrimaryKey(child))
            {
                skipped.Add(
                    new Skipped(relationship, child, SkipReason.ChildWithoutSingleKey, null)
                );
                continue;
            }

            var pairs = relationship
                .ColumnPairs.Select(pair =>
                    (
                        Parent: parent.Columns.First(column => column.Id == pair.SourceColumnId),
                        Child: child.Columns.First(column => column.Id == pair.TargetColumnId)
                    )
                )
                .ToList();

            var mismatched = pairs.FirstOrDefault(pair =>
                propertyTypeName(pair.Parent) != propertyTypeName(pair.Child)
            );

            if (mismatched != default)
            {
                skipped.Add(
                    new Skipped(relationship, child, SkipReason.ColumnTypeMismatch, mismatched)
                );
                continue;
            }

            counted.Add(new Counted(relationship, child, pairs));
        }

        return new Resolution(counted, skipped);
    }
}
