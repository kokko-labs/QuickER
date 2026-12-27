using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>取り直しで失われたものの種類</summary>
internal enum MergeLossKind
{
    /// <summary>値（面の値が残らず、名指しもされない）</summary>
    Value,

    /// <summary>列の対応の無い線（代わる外部キーの数より多く消え、名指しもされない）</summary>
    Line,

    /// <summary>外部キーに代わった線に書いてあった値（代わりの外部キーに移らず、名指しもされない）</summary>
    ValueOfReplacedLine,
}

/// <summary>取り直しで、図が持つ値が残らず、名指しもされなかった 1 件</summary>
/// <param name="Case">組</param>
/// <param name="Kind">失われたものの種類</param>
/// <param name="Detail">期待した値と、取り直しの後の値</param>
internal sealed record MergeLoss(MergeCase Case, MergeLossKind Kind, string Detail);

/// <summary>1 組の結果</summary>
/// <param name="Losses">残らず、名指しもされなかったもの（空なら、全部残るか名指しされた）</param>
/// <param name="Named">残らなかったが、マージの結果が名指ししたもの</param>
internal sealed record MergeOutcome(IReadOnlyList<MergeLoss> Losses, IReadOnlyList<string> Named);

/// <summary>取り直しの 1 組を流し、図が持つ値が残るか名指しされるかを確かめる</summary>
/// <remarks>
/// <para>
/// 表明は 1 つ：図が持つ値は、取り直しの後の図に残るか、マージの結果（<see cref="DiagramMergeResult.DroppedRelationships"/>・
/// <see cref="DiagramMergeResult.RetypedRelationships"/>・<see cref="DiagramMergeResult.BrokenQueries"/>）が名指しする。
/// どちらの直し方でも通る。表を名指しする <see cref="DiagramMergeResult.DroppedDuplicateTables"/> は、同じ DB の表を指す 2 つの名前の
/// 図だけが作るので、マージの行（<c>merge-reconcile-*-both-qualified-and-plain-name-*</c>）が受け持つ。印・メモ・説明・論理の
/// 一意制約・配置には名指しする口がまだ無く、足したらこの判定にも足す。
/// </para>
/// <para>
/// DB の側の図は、図を組んだ手順をもう 1 度流して隣の外部キーだけを変え、取込の結果は <see cref="FormatSameDatabase.Imported"/> が
/// 方言の宣言から手で組む。前からの外部キー・表・列が取込のどれに当たるかも、組んだ並びで分かる（製品の照合を使わない）。
/// 手で組んだ取込を実際の取込と照らすのは SQLite の実ファイルだけ（<see cref="FormatSameDatabaseTests"/>）で、ほかの 4 方言は未確認。
/// </para>
/// </remarks>
internal static class MergeOwnershipGrid
{
    private const string ForeignKeyName = "Main link";

    private const string UniqueName = "Pair key";

    private const string DescriptionText = "written by the user";

    /// <summary>1 組を流し、失われたものと、名指しされたものを返す</summary>
    /// <param name="mergeCase">組</param>
    /// <param name="capabilities">マージへ渡す製品の方言の宣言</param>
    public static MergeOutcome Run(MergeCase mergeCase, SyncDialectCapabilities capabilities)
    {
        var dialect = FormatSameDatabase.Dialects.Single(d => d.Name == mergeCase.Dialect);
        var current = new Sides(mergeCase);
        var database = new Sides(mergeCase);
        database.ChangeInDatabase();
        var imported = FormatSameDatabase.Imported(database.Diagram, dialect);

        // 取込の外部キーは、DB の側の図の本物の外部キーと同じ並び
        var counterparts = database
            .Diagram.Relationships.Where(FormatSameDatabase.IsInDatabase)
            .Zip(imported.Relationships)
            .ToDictionary(pair => pair.First, pair => pair.Second);
        var result = DiagramMergeReconciler.Reconcile(
            current.Diagram,
            imported.Entities,
            imported.Relationships,
            preserveExistingMemo: true,
            capabilities
        );
        var childAt = database.Diagram.Entities.IndexOf(database.Child);
        var after = new After(
            current,
            database,
            result,
            imported.Entities[database.Diagram.Entities.IndexOf(database.Parent)],
            childAt < 0 ? null : imported.Entities[childAt],
            Main: database.InDatabase(database.Main) is { } main ? counterparts[main] : null,
            Twin: database.InDatabase(database.Twin) is { } twin ? counterparts[twin] : null,
            Added: database.Added.Select(added => counterparts[added]).ToList()
        );

        var named = new List<string>();

        return new MergeOutcome(Losses(mergeCase, dialect, after, named).ToList(), named);
    }

    private static IEnumerable<MergeLoss> Losses(
        MergeCase mergeCase,
        FormatSameDatabase.Dialect dialect,
        After after,
        List<string> named
    )
    {
        var current = after.Current;
        var database = after.Database;

        switch (mergeCase.Facet)
        {
            case MergeFacet.PairlessLine:
            case MergeFacet.GraphSaveMarkOnPairless:
                return LineLosses(mergeCase, after, named);
            case MergeFacet.QueryInclude:
                return Value(
                    after.Queries.Any(query =>
                        query.Includes.Any(include =>
                            after.Result.Relationships.Any(r => r.Id == include.RelationshipId)
                        )
                    ),
                    after.IsNamed(current.Main!) || after.Result.BrokenQueries.Count > 0,
                    "Include の指す外部キー"
                );
        }

        if (MergeOwnershipDimensions.IsOnForeignKey(mergeCase.Facet))
        {
            // 前からの外部キーが DB から消えたら、書いた値の置き場所も DB が決めたとおりに無くなる
            if (after.Main is null)
            {
                return Value(
                    after.Survivor(current.Main!) is null,
                    false,
                    "DB から消えた外部キーが図に残った"
                );
            }

            // 名前を返さない DB では、同じ列の 2 本を見分けられないので、どちらに残ってもよい
            Relationship[] candidates =
                after.Twin is { } twin && !dialect.KeepsForeignKeyNames
                    ? [after.Main, twin]
                    : [after.Main];
            var expected = ForeignKeyValue(mergeCase.Facet, current.Main!);

            return Value(
                candidates.Any(c => ForeignKeyValue(mergeCase.Facet, c) == expected),
                after.IsNamed(current.Main!)
                    || mergeCase.Facet == MergeFacet.OneToOne && after.IsRetyped(current.Main!),
                $"{expected} → {ForeignKeyValue(mergeCase.Facet, after.Main)}"
            );
        }

        switch (mergeCase.Facet)
        {
            case MergeFacet.LogicalRelationship:
            case MergeFacet.GraphSaveMarkOnLogical:
                return Kept(current.Logical!);
            case MergeFacet.ManyToMany:
                return Kept(current.ManyToMany!);
            case MergeFacet.Query:
                return Value(
                    after.Queries.Any(query =>
                        query.OrderBy.All(ordering =>
                            after.Child?.Columns.Any(c => c.Id == ordering.ColumnId) == true
                        )
                    ),
                    after.Result.BrokenQueries.Count == 1,
                    "クエリ"
                );
        }

        var parent = after.Parent;

        if (after.Child is not { } child)
        {
            return Value(false, false, "消えた表に書いてあった値");
        }

        return mergeCase.Facet switch
        {
            MergeFacet.SyncMark => Value(
                child.ExcludeFromSync && !parent.ExcludeFromSync,
                false,
                "印"
            ),
            MergeFacet.Memo => Value(
                child.Memo == current.Child.Memo && parent.Memo == current.Parent.Memo,
                false,
                $"{child.Memo}・{parent.Memo}"
            ),
            MergeFacet.Description => Value(
                child.Description == DescriptionText
                    && ValueColumnIn(child, database)?.Description == DescriptionText,
                false,
                $"表 {child.Description}・列 {ValueColumnIn(child, database)?.Description ?? "無し"}"
            ),
            MergeFacet.LogicalUnique => Value(
                database.Child.UniqueConstraints.SingleOrDefault() is { } unique
                    && child.UniqueConstraints.Any(u =>
                        u is { IsLogical: true, Name: UniqueName }
                        && NamesOf(child, u.ColumnIds)
                            .SequenceEqual(NamesOf(database.Child, unique.ColumnIds))
                    ),
                false,
                "論理の一意制約"
            ),
            MergeFacet.UniqueName => Value(
                child.UniqueConstraints.Any(u => u is { IsLogical: false, Name: UniqueName }),
                false,
                $"{UniqueName} → {string.Join(",", child.UniqueConstraints.Select(u => u.Name ?? "名前なし"))}"
            ),
            MergeFacet.PrimaryKeyOrder => Value(
                child
                    .GetPrimaryKeyColumnsInOrder()
                    .Select(c => c.Name)
                    .SequenceEqual(
                        database.Child.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)
                    ),
                false,
                string.Join(",", child.GetPrimaryKeyColumnsInOrder().Select(c => c.Name))
            ),
            MergeFacet.Ids => Value(
                parent.Id == current.Parent.Id
                    && child.Id == current.Child.Id
                    && parent
                        .Columns.Select(c => c.Id)
                        .SequenceEqual(IdsOf(current.Parent, _ => true))
                    && child
                        .Columns.Skip(2)
                        .Select(c => c.Id)
                        .SequenceEqual(IdsOf(current.Child, i => i >= 2)),
                false,
                "表か列の Id"
            ),
            _ => throw new ArgumentOutOfRangeException(
                nameof(mergeCase),
                mergeCase.Facet,
                "判定の無い面"
            ),
        };

        IEnumerable<MergeLoss> Value(bool kept, bool isNamed, string detail)
        {
            if (kept)
            {
                return [];
            }

            if (isNamed)
            {
                named.Add($"{mergeCase} ｜ {detail}");
                return [];
            }

            return [new MergeLoss(mergeCase, MergeLossKind.Value, detail)];
        }

        IEnumerable<MergeLoss> Kept(Relationship line) =>
            Value(
                after.Survivor(line) is { } survivor && Text(survivor) == Text(line),
                after.IsNamed(line),
                $"{Text(line)} → {(after.Survivor(line) is { } found ? Text(found) : "無し")}"
            );
    }

    /// <summary>列の対応の無い線の、数と印を確かめる</summary>
    /// <remarks>
    /// 新しい外部キー 1 本につき、同じ親子の線 1 本は代わってよい（<c>docs/database.md</c>）。どの線が代わるかは決めない。
    /// </remarks>
    private static IEnumerable<MergeLoss> LineLosses(
        MergeCase mergeCase,
        After after,
        List<string> named
    )
    {
        var lines = after.Current.Lines;
        named.AddRange(
            lines.Where(after.IsNamed).Select(line => $"{mergeCase} ｜ {line.ConstraintName}")
        );
        var changed = lines
            .Where(line => after.Survivor(line) is { } s && Text(s) != Text(line))
            .ToList();
        var gone = lines.Count(line => after.Survivor(line) is null && !after.IsNamed(line));
        var sameDirection = after.Added.Count(added =>
            added.SourceEntityId == after.Current.Parent.Id
        );
        var replaced = Math.Min(gone, sameDirection);

        if (changed.Count > 0)
        {
            yield return new MergeLoss(
                mergeCase,
                MergeLossKind.Value,
                $"{Text(changed[0])} → {Text(after.Survivor(changed[0])!)}"
            );
        }

        if (gone > replaced)
        {
            yield return new MergeLoss(
                mergeCase,
                MergeLossKind.Line,
                $"線 {lines.Count} 本のうち {gone} 本が消え、代わる新しい外部キーは {sameDirection} 本"
            );
        }

        var marked = after.Added.Count(added => added.ExcludeFromGraphSave);

        if (mergeCase.Facet == MergeFacet.GraphSaveMarkOnPairless && marked < replaced)
        {
            yield return new MergeLoss(
                mergeCase,
                MergeLossKind.ValueOfReplacedLine,
                $"印の付いた線 {replaced} 本が外部キーに代わり、印は {marked} 本に付いた"
            );
        }
    }

    /// <summary>外部キーに書いた値</summary>
    private static string ForeignKeyValue(MergeFacet facet, Relationship relationship) =>
        facet switch
        {
            MergeFacet.OnDeleteCascade
            or MergeFacet.OnDeleteSetNull
            or MergeFacet.OnDeleteSetDefault => $"ON DELETE {relationship.OnDelete}",
            MergeFacet.OnUpdateCascade
            or MergeFacet.OnUpdateSetNull
            or MergeFacet.OnUpdateSetDefault => $"ON UPDATE {relationship.OnUpdate}",
            MergeFacet.GraphSaveMarkOnForeignKey => relationship.ExcludeFromGraphSave
                ? "印あり"
                : "印なし",
            MergeFacet.ForeignKeyName => relationship.ConstraintName ?? "名前なし",
            MergeFacet.OneToOne => relationship.Type.ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(facet), facet, "外部キーの面でない"),
        };

    /// <summary>線の中身（Id と両端は、同じ Id で引くので比べない）</summary>
    private static string Text(Relationship line) =>
        $"{line.Type} 名前={line.ConstraintName} 論理={line.IsLogical} 印={line.ExcludeFromGraphSave} 列={line.ColumnPairs.Count}";

    /// <summary>DB の側の図で面の値が載っている列に当たる、取り直しの後の列（DB から消えた列は null）</summary>
    private static Column? ValueColumnIn(Entity child, Sides database) =>
        child.Columns.SingleOrDefault(c => c.Name == database.ValueColumn.Name);

    private static IEnumerable<string> NamesOf(Entity entity, IEnumerable<Guid> columnIds) =>
        columnIds.Select(id => entity.Columns.Single(c => c.Id == id).Name);

    private static IEnumerable<Guid> IdsOf(Entity entity, Func<int, bool> include) =>
        entity.Columns.Where((_, index) => include(index)).Select(column => column.Id);

    /// <summary>取り直しの後の図と、前からの表・外部キー・新しい外部キーに当たる取込の表と外部キー</summary>
    private sealed record After(
        Sides Current,
        Sides Database,
        DiagramMergeResult Result,
        Entity Parent,
        Entity? Child,
        Relationship? Main,
        Relationship? Twin,
        IReadOnlyList<Relationship> Added
    )
    {
        public IReadOnlyList<QueryDefinition> Queries => Result.SurvivingQueries;

        /// <summary>同じ Id で残った線</summary>
        public Relationship? Survivor(Relationship line) =>
            Result.Relationships.SingleOrDefault(r => r.Id == line.Id);

        public bool IsNamed(Relationship line) =>
            Result.DroppedRelationships.Any(r => r.Id == line.Id);

        public bool IsRetyped(Relationship line) =>
            Result.RetypedRelationships.Any(r => r.Id == line.Id);
    }

    /// <summary>1 組の図（同じ組からは同じ中身になる。Id は毎回違う）</summary>
    private sealed class Sides
    {
        private readonly MergeCase _case;

        /// <summary>面の値が載る列（論理の線は親の側・論理の一意制約は 2 列目・ほかは子の最後の列）</summary>
        private readonly (Column OfLine, Column OfUnique, Column Other) _valueColumns;

        public Sides(MergeCase mergeCase)
        {
            _case = mergeCase;
            Parent = Table("Parent", "Id", "a", "b");
            Child = Table("Child", "Id", "a", "b", "c", "d", "e", "f");
            _valueColumns = (Parent.Columns[2], Child.Columns[5], Child.Columns[6]);
            Diagram = new ErDiagram
            {
                TargetDbms = mergeCase.Dialect,
                Entities = { Parent, Child },
            };

            // 外部キーが指せるように、親の列をそれぞれ一意にする
            foreach (var column in Parent.Columns.Skip(1))
            {
                Parent.UniqueConstraints.Add(
                    new UniqueConstraint
                    {
                        Name = $"Parent {column.Name}",
                        ColumnIds = { column.Id },
                    }
                );
            }

            if (mergeCase.Neighbour != MergeNeighbour.NewOnly)
            {
                Main = ForeignKey(ForeignKeyName, "a", "a");
            }

            if (mergeCase.Neighbour == MergeNeighbour.Twin)
            {
                Twin = ForeignKey("Second link", "a", "a");
            }

            for (var i = 0; i < mergeCase.PairlessLines; i++)
            {
                Lines.Add(Line($"Draft {i + 1}", RelationshipType.OneToMany));
            }

            WriteFacet();
        }

        public ErDiagram Diagram { get; }

        public Entity Parent { get; }

        public Entity Child { get; }

        /// <summary>前からの外部キー</summary>
        public Relationship? Main { get; }

        /// <summary>前からの外部キーと同じ列の 2 本目</summary>
        public Relationship? Twin { get; }

        /// <summary>論理のリレーション</summary>
        public Relationship? Logical { get; private set; }

        /// <summary>多対多の線</summary>
        public Relationship? ManyToMany { get; private set; }

        /// <summary>列の対応の無い線</summary>
        public List<Relationship> Lines { get; } = [];

        /// <summary>面の値が載っている列</summary>
        public Column ValueColumn =>
            _case.Facet switch
            {
                MergeFacet.LogicalRelationship or MergeFacet.GraphSaveMarkOnLogical =>
                    _valueColumns.OfLine,
                MergeFacet.LogicalUnique => _valueColumns.OfUnique,
                _ => _valueColumns.Other,
            };

        /// <summary>DB にだけある新しい外部キー</summary>
        public List<Relationship> Added { get; } = [];

        /// <summary>図にある線なら返す（DB から消した外部キーは null）</summary>
        public Relationship? InDatabase(Relationship? line) =>
            line is not null && Diagram.Relationships.Contains(line) ? line : null;

        /// <summary>隣の外部キーを、DB の側の形に変える</summary>
        public void ChangeInDatabase()
        {
            switch (_case.Neighbour)
            {
                case MergeNeighbour.Unchanged:
                case MergeNeighbour.Twin:
                    break;
                case MergeNeighbour.Renamed:
                    Child.Columns[1].Name = "a_renamed";
                    break;
                case MergeNeighbour.Repointed:
                    Main!.ColumnPairs[0].TargetColumnId = Child.Columns[2].Id;
                    break;
                case MergeNeighbour.Removed:
                    Diagram.Relationships.Remove(Main!);
                    break;
                case MergeNeighbour.NewOne:
                    Added.Add(ForeignKey("New link 1", "b", "c"));
                    break;
                case MergeNeighbour.NewTwo:
                    Added.Add(ForeignKey("New link 1", "b", "c"));
                    Added.Add(ForeignKey("New link 2", "a", "d"));
                    break;
                case MergeNeighbour.NewReversed:
                    Added.Add(ForeignKey("Reversed link", "Id", "b", reversed: true));
                    break;
                case MergeNeighbour.NewOnly:
                    Added.Add(ForeignKey("New link 1", "a", "a"));
                    break;
                case MergeNeighbour.ValueColumnRenamed:
                    ValueColumn.Name += "_renamed";
                    break;
                case MergeNeighbour.ValueColumnDropped:
                    Drop(ValueColumn);
                    break;
                case MergeNeighbour.TableRenamed:
                    Child.TableName = "Child_renamed";
                    break;
                case MergeNeighbour.TableDropped:
                    Diagram.Entities.Remove(Child);
                    Diagram.Relationships.Clear();
                    break;
                default:
                    throw new InvalidOperationException($"知らない形 {_case.Neighbour}");
            }
        }

        /// <summary>列と、その列を使う制約・線を DB から消す（主キーは残りの列で組み直す）</summary>
        private void Drop(Column column)
        {
            foreach (var entity in Diagram.Entities.Where(e => e.Columns.Remove(column)))
            {
                entity.PrimaryKeyColumnIds.Remove(column.Id);
                entity.UniqueConstraints.RemoveAll(u => u.ColumnIds.Contains(column.Id));
            }

            Diagram.Relationships.RemoveAll(r =>
                r.ColumnPairs.Any(pair =>
                    pair.SourceColumnId == column.Id || pair.TargetColumnId == column.Id
                )
            );
        }

        /// <summary>面の値を図に書く</summary>
        private void WriteFacet()
        {
            switch (_case.Facet)
            {
                case MergeFacet.OnDeleteCascade:
                    Main!.OnDelete = ForeignKeyReferentialAction.Cascade;
                    break;
                case MergeFacet.OnDeleteSetNull:
                    Main!.OnDelete = ForeignKeyReferentialAction.SetNull;
                    break;
                case MergeFacet.OnDeleteSetDefault:
                    Main!.OnDelete = ForeignKeyReferentialAction.SetDefault;
                    break;
                case MergeFacet.OnUpdateCascade:
                    Main!.OnUpdate = ForeignKeyReferentialAction.Cascade;
                    break;
                case MergeFacet.OnUpdateSetNull:
                    Main!.OnUpdate = ForeignKeyReferentialAction.SetNull;
                    break;
                case MergeFacet.OnUpdateSetDefault:
                    Main!.OnUpdate = ForeignKeyReferentialAction.SetDefault;
                    break;
                case MergeFacet.GraphSaveMarkOnForeignKey:
                    Main!.ExcludeFromGraphSave = true;
                    break;
                case MergeFacet.GraphSaveMarkOnPairless:
                    Lines.ForEach(line => line.ExcludeFromGraphSave = true);
                    break;
                case MergeFacet.LogicalRelationship:
                case MergeFacet.GraphSaveMarkOnLogical:
                    // 改名の形では子の列が消えるので、線は残らずに名指しされる
                    Logical = ForeignKey("Rule link", "b", "a");
                    Logical.IsLogical = true;
                    Logical.ExcludeFromGraphSave = _case.Facet == MergeFacet.GraphSaveMarkOnLogical;
                    break;
                case MergeFacet.SyncMark:
                    Child.ExcludeFromSync = true;
                    break;
                case MergeFacet.Memo:
                    Parent.Memo = "parent memo";
                    Child.Memo = "child memo";
                    break;
                case MergeFacet.Description:
                    Child.Description = DescriptionText;
                    Child.Columns[6].Description = DescriptionText;
                    break;
                case MergeFacet.LogicalUnique:
                    AddUnique(logical: true, 4, 5);
                    break;
                case MergeFacet.ManyToMany:
                    ManyToMany = Line("Many link", RelationshipType.ManyToMany);
                    break;
                case MergeFacet.UniqueName:
                    AddUnique(logical: false, 1, 6);
                    break;
                case MergeFacet.PrimaryKeyOrder:
                    // 1 列が消えても順序が列の並びと違うように、3 列にする
                    foreach (var index in new[] { 5, 6 })
                    {
                        Child.Columns[index].IsPrimaryKey = true;
                        Child.Columns[index].IsNullable = false;
                    }

                    Child.PrimaryKeyColumnIds =
                    [
                        Child.Columns[6].Id,
                        Child.Columns[5].Id,
                        Child.Columns[0].Id,
                    ];
                    break;
                case MergeFacet.OneToOne:
                    Main!.Type = RelationshipType.OneToOne;
                    break;
                case MergeFacet.Query:
                    Diagram.Queries.Add(
                        new QueryDefinition
                        {
                            EntityId = Child.Id,
                            Name = "ListByLink",
                            OrderBy =
                            {
                                new QueryOrdering { ColumnId = Child.Columns[1].Id },
                                new QueryOrdering { ColumnId = Child.Columns[6].Id },
                            },
                        }
                    );
                    break;
                case MergeFacet.QueryInclude:
                    Diagram.Queries.Add(
                        new QueryDefinition
                        {
                            EntityId = Child.Id,
                            Name = "ListWithParent",
                            Includes = { new QueryInclude { RelationshipId = Main!.Id } },
                        }
                    );
                    break;
                case MergeFacet.PairlessLine:
                case MergeFacet.ForeignKeyName:
                case MergeFacet.Ids:
                    break;
                default:
                    throw new InvalidOperationException($"書き方の無い面 {_case.Facet}");
            }
        }

        private void AddUnique(bool logical, params int[] columns) =>
            Child.UniqueConstraints.Add(
                new UniqueConstraint
                {
                    Name = UniqueName,
                    IsLogical = logical,
                    ColumnIds = columns.Select(index => Child.Columns[index].Id).ToList(),
                }
            );

        /// <summary>外部キーを足す（既定は親の列 → 子の列）</summary>
        private Relationship ForeignKey(string name, string from, string to, bool reversed = false)
        {
            var (source, target) = reversed ? (Child, Parent) : (Parent, Child);
            var column = target.Columns.Single(c => c.Name == to);
            column.IsForeignKey = true;
            var relationship = new Relationship
            {
                SourceEntityId = source.Id,
                TargetEntityId = target.Id,
                ConstraintName = name,
                ColumnPairs =
                {
                    new RelationshipColumnPair(
                        source.Columns.Single(c => c.Name == from).Id,
                        column.Id
                    ),
                },
            };
            Diagram.Relationships.Add(relationship);

            return relationship;
        }

        private Relationship Line(string name, RelationshipType type)
        {
            var line = new Relationship
            {
                SourceEntityId = Parent.Id,
                TargetEntityId = Child.Id,
                Type = type,
                ConstraintName = name,
            };
            Diagram.Relationships.Add(line);

            return line;
        }

        private static Entity Table(string name, params string[] columns) =>
            new()
            {
                TableName = name,
                Columns = columns
                    .Select(
                        (column, index) =>
                            new Column
                            {
                                Name = column,
                                DataType = "int",
                                IsPrimaryKey = index == 0,
                                IsNullable = index != 0,
                            }
                    )
                    .ToList(),
            };
    }
}
