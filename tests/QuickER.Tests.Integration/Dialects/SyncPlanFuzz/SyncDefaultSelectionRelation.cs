using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 関係 N6：差分が初めから選ぶ追加に、DB が必ず断るか、作れても親と同じ値の子の行を断る変更が入らない
/// </summary>
/// <remarks>
/// <para>
/// 既定の選択は追加と説明だけなので、既定のまま流した同期では DB の今の制約・列の型・NULL 許容が全部残る。その状態へ、初めから選ばれている
/// 追加を 1 つずつ足せるかを見る。計画が後で外すかどうかは見ない（選ばれているのに流れない変更も、この関係の違反）。
/// </para>
/// <para>
/// 図の中の 2 つの追加どうしの重なりは数えない（図を直すほかに通す道が無く、既定のままでも止まると知らせる形）。同期後も残る DB の制約と
/// 図の追加の重なりは数える。
/// </para>
/// <para>
/// 判定は静的な規則と同じ DB の事実（<see cref="SyncPlanStaticRules.NameScopeCollides"/>・<see cref="SyncPlanFuzzDialect.RefusesForeignKeyAddition"/>）で
/// 行い、製品の宣言は読まない。例外は、答えを持たない型の組を数えて並べる欄（<see cref="Result.UnknownTypePairs"/>）だけで、合否には使わない。
/// SQLite は表を作り直して制約の名前を保存しないので、判定する形が無い。
/// </para>
/// </remarks>
internal static class SyncDefaultSelectionRelation
{
    /// <summary>足す外部キーの名前が、DB に残る制約の名前と重なる</summary>
    public const string HeldForeignKeyName = "held-name-foreign-key";

    /// <summary>足す一意制約の名前が、DB に残る制約の名前と重なる</summary>
    public const string HeldUniqueName = "held-name-unique-constraint";

    /// <summary>足す表の主キーか一意制約の名前が、DB に残る制約の名前と重なる</summary>
    public const string HeldTableKeyName = "held-name-table";

    /// <summary>同じ定義の外部キーが DB に残る（Oracle）</summary>
    public const string SameForeignKey = "same-foreign-key";

    /// <summary>両端の今の型の組を DB が断る</summary>
    public const string RefusedTypes = "refused-types";

    /// <summary>作れても、親と同じ値の子の行を断る型の組</summary>
    public const string RowRefusingTypes = "row-refusing-types";

    /// <summary>NULL にできない子の列への SET NULL（SQL Server・MySQL）</summary>
    public const string SetNullOnNotNull = "set-null-on-not-null";

    /// <summary>1 ケースの結果</summary>
    /// <param name="Findings">初めから選ばれている、断られる変更（種類と、項目・理由の文）</param>
    /// <param name="SharedNamesWithDatabase">
    /// 初めから選ばれている追加と DB に残る制約の、MySQL の同じ表の外部キーと一意制約の名前の重なり（DB の索引しだいで受けることも断ることも
    /// あるので、断られる変更に数えない）
    /// </param>
    /// <param name="SharedNamesWithinDiagram">
    /// 初めから選ばれている追加どうしの、MySQL の同じ表の外部キーと一意制約の名前の重なり（受ける形と断る形が混ざる）
    /// </param>
    /// <param name="UnknownTypePairs">初めから選ばれている外部キーの、受けるとも断るとも答えを持たない型の組（子 → 親）</param>
    internal sealed record Result(
        IReadOnlyList<(string Kind, string Detail)> Findings,
        IReadOnlyList<string> SharedNamesWithDatabase,
        IReadOnlyList<string> SharedNamesWithinDiagram,
        IReadOnlyList<string> UnknownTypePairs
    );

    /// <summary>1 ケースを見る</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="tableSchema">図のスキーマの名前（無ければ null）</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="liveEntities">DB 側の図の表</param>
    /// <param name="liveRelationships">DB 側の図の外部キー</param>
    /// <param name="unmodeledNames">図に入らない制約の名前（主キーの名前を含む）</param>
    /// <param name="selected">差分が初めから選んだ項目（選び方を当てる前）</param>
    public static Result Run(
        string dialect,
        string? tableSchema,
        SyncDialectCapabilities capabilities,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        IReadOnlyCollection<ConstraintNameUse> unmodeledNames,
        IReadOnlyList<SchemaDiffItem> selected
    )
    {
        if (dialect == DialectNames.Sqlite)
        {
            return new Result([], [], [], []);
        }

        var limit = capabilities.IdentifierLengthLimit;
        var held = SyncPlanStaticRules.LiveConstraintNames(
            liveEntities,
            liveRelationships,
            unmodeledNames,
            limit
        );
        var findings = new List<(string, string)>();
        var sharedWithDatabase = new List<string>();
        var unknownTypes = new List<string>();
        var created = new List<(SchemaDiffItem Item, string Name, bool IsForeignKey)>();

        foreach (var item in selected)
        {
            foreach (
                var (name, isForeignKey) in SyncPlanStaticRules.CreatedNames(
                    dialect,
                    liveEntities,
                    unmodeledNames,
                    limit,
                    item
                )
            )
            {
                created.Add((item, name, isForeignKey));
                findings.AddRange(HeldNames(item, name, isForeignKey));
            }

            if (item.Kind == SchemaDiffKind.AddForeignKey)
            {
                findings.AddRange(ForeignKeyProblems(item));
            }
        }

        var shared =
            dialect == DialectNames.MySql
                ? created
                    .Where(c => c.IsForeignKey)
                    .SelectMany(f =>
                        created
                            .Where(u =>
                                !u.IsForeignKey
                                && SchemaNames.AreSame(u.Item.TableName, f.Item.TableName)
                                && SyncPlanStaticRules.SameConstraintName(dialect, u.Name, f.Name)
                            )
                            .Select(u => $"{f.Item.TableName}: {f.Name}")
                    )
                    .Distinct(StringComparer.Ordinal)
                    .ToList()
                : [];
        return new Result(findings, sharedWithDatabase, shared, unknownTypes);

        // DB に残る制約と名前が重なる形（1 つの名前に 1 件。必ず断られる相手を、受けることもある相手より先に答える）
        IEnumerable<(string, string)> HeldNames(SchemaDiffItem item, string name, bool isForeignKey)
        {
            var same = held.Where(h =>
                    SyncPlanStaticRules.SameConstraintName(dialect, h.Name, name)
                )
                .ToList();
            ConstraintNameUse? Holder(bool foreignKeyIndexCollides) =>
                same.Where(h =>
                        SyncPlanStaticRules.NameScopeCollides(
                            dialect,
                            tableSchema,
                            isForeignKey,
                            item.TableName,
                            h.Kind == ConstraintNameKind.ForeignKey,
                            h.Table,
                            foreignKeyIndexCollides
                        )
                    )
                    .Select(h => (ConstraintNameUse?)h)
                    .FirstOrDefault();

            if (Holder(false) is { } holder)
            {
                yield return (
                    item.Kind switch
                    {
                        SchemaDiffKind.AddForeignKey => HeldForeignKeyName,
                        SchemaDiffKind.AddUniqueConstraint => HeldUniqueName,
                        _ => HeldTableKeyName,
                    },
                    $"{item.Kind} {item.TableName}: {name} is held by {holder.Kind} of {holder.Table}"
                );
            }
            else if (Holder(true) is { Kind: not ConstraintNameKind.PrimaryKey } index)
            {
                sharedWithDatabase.Add(
                    $"{item.Kind} {item.TableName}: {name} is also {index.Kind} of {index.Table}"
                );
            }
        }

        IEnumerable<(string, string)> ForeignKeyProblems(SchemaDiffItem item)
        {
            var what =
                $"{item.Kind} {item.TableName}: {SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, limit)}";

            foreach (var pair in item.ForeignKeyColumnPairs)
            {
                var child = CurrentColumn(item.ChildEntity!, pair.ChildColumn);
                var parent = CurrentColumn(item.ParentEntity!, pair.ParentColumn);

                if (child is null || parent is null)
                {
                    continue;
                }

                if (
                    SyncPlanFuzzDialect.RefusesForeignKeyAddition(
                        dialect,
                        capabilities,
                        child.DataType,
                        parent.DataType
                    )
                )
                {
                    yield return (
                        RefusedTypes,
                        $"{what} pairs {child.Name} ({child.DataType}) with {parent.Name} ({parent.DataType})"
                    );
                }
                else if (
                    SyncPlanFuzzDialect.RefusesRowsOfForeignKeyTypes(
                        dialect,
                        child.DataType,
                        parent.DataType
                    )
                )
                {
                    yield return (
                        RowRefusingTypes,
                        $"{what} pairs {child.Name} ({child.DataType}) with {parent.Name} ({parent.DataType})"
                    );
                }
                else if (
                    capabilities.ForeignKeyAdditionVerdictOf(child.DataType, parent.DataType)
                    == ForeignKeyAdditionVerdict.Unknown
                )
                {
                    unknownTypes.Add($"{child.DataType} -> {parent.DataType}");
                }

                if (
                    dialect is DialectNames.SqlServer or DialectNames.MySql
                    && item.Relationship is { } relationship
                    && (
                        relationship.OnDelete == ForeignKeyReferentialAction.SetNull
                        || relationship.OnUpdate == ForeignKeyReferentialAction.SetNull
                    )
                    && !ColumnNullability.AllowsNull(child)
                )
                {
                    yield return (SetNullOnNotNull, $"{what} sets {child.Name} to NULL");
                }
            }

            if (dialect == DialectNames.Oracle && ExistingDefinition(item) is { } existing)
            {
                yield return (SameForeignKey, $"{what} has the same definition as {existing}");
            }
        }

        // 既定のまま流した後の列：DB に在ればその今の列（列の変更は初めから選ばれない）、無ければ図の列（足す表・足す列）
        Column? CurrentColumn(Entity entity, string name) =>
            liveEntities
                .FirstOrDefault(e => SchemaNames.AreSame(e.TableName, entity.TableName))
                ?.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, name))
            ?? entity.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, name));

        // 子の表・親の表・列の組の集合が同じ DB の外部キー
        string? ExistingDefinition(SchemaDiffItem item)
        {
            var wanted = item
                .ForeignKeyColumnPairs.Select(p => PairKey(p.ParentColumn, p.ChildColumn))
                .ToHashSet(StringComparer.Ordinal);

            foreach (var relationship in liveRelationships)
            {
                var child = liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);
                var parent = liveEntities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);

                if (
                    child is null
                    || parent is null
                    || !SchemaNames.AreSame(child.TableName, item.ChildEntity!.TableName)
                    || !SchemaNames.AreSame(parent.TableName, item.ParentEntity!.TableName)
                )
                {
                    continue;
                }

                var pairs = relationship.ColumnPairs.Select(p =>
                    PairKey(
                        parent.Columns.FirstOrDefault(c => c.Id == p.SourceColumnId)?.Name ?? "",
                        child.Columns.FirstOrDefault(c => c.Id == p.TargetColumnId)?.Name ?? ""
                    )
                );

                if (wanted.SetEquals(pairs))
                {
                    return relationship.ConstraintName ?? "(unnamed)";
                }
            }

            return null;
        }

        static string PairKey(string parent, string child) =>
            $"{parent.Trim().ToLowerInvariant()}>{child.Trim().ToLowerInvariant()}";
    }

    /// <summary>種で流した所の範囲</summary>
    public static string Seeds(string dialect) => $"seeds/{dialect}";

    /// <summary>決定的な行・網羅の行で流した所の範囲</summary>
    public static string Rows(string dialect) => $"rows/{dialect}";

    /// <summary>期待の行で流した所の範囲</summary>
    public static string Expectations(string dialect) => $"expectations/{dialect}";

    /// <summary>種・行の結果から、この関係の結果だけを取り出す（関係を掛けなかったケースは除く）</summary>
    /// <param name="outcomes">ケースの結果</param>
    public static IReadOnlyList<(string Id, Result Result)> ResultsOf(
        IEnumerable<FuzzSeedOutcome> outcomes
    ) =>
        [
            .. outcomes
                .Where(o => o.DefaultSelection is not null)
                .Select(o =>
                    (
                        o.ScenarioId ?? o.Seed.ToString(CultureInfo.InvariantCulture),
                        o.DefaultSelection!
                    )
                ),
        ];

    /// <summary>初めから選ばれている、断られる変更（種類ごとに 1 件。最初のケースを名指しする）</summary>
    /// <param name="source">流した所（<see cref="Seeds"/>・<see cref="Rows"/>・<see cref="Expectations"/>）</param>
    /// <param name="cases">ケースの Id と結果</param>
    public static IReadOnlyList<string> Problems(
        string source,
        IReadOnlyList<(string Id, Result Result)> cases
    ) =>
        [
            .. ByKind(cases)
                .Select(g =>
                    $"relation N6: {source}: selected by default, but the database refuses it: {g.Kind} in {g.Cases.Count} cases, first {g.Cases[0]}"
                ),
        ];

    /// <summary>種類ごとの件数・答えを持たない型の組・図の中の外部キーと一意制約の名前の重なりを 1 行ずつ書く</summary>
    /// <param name="source">流した所</param>
    /// <param name="cases">ケースの Id と結果</param>
    public static IEnumerable<string> Describe(
        string source,
        IReadOnlyList<(string Id, Result Result)> cases
    )
    {
        yield return $"{source}: relation N6 on {cases.Count} cases; refused changes selected by default: "
            + string.Join(
                ", ",
                ByKind(cases)
                    .Select(g =>
                        string.Create(CultureInfo.InvariantCulture, $"{g.Kind}={g.Cases.Count}")
                    )
            )
            + $"; MySQL foreign key and unique constraint of one table sharing a name: with the database {cases.Count(c => c.Result.SharedNamesWithDatabase.Count > 0)}, within the diagram {cases.Count(c => c.Result.SharedNamesWithinDiagram.Count > 0)}";

        foreach (
            var pair in cases
                .SelectMany(c => c.Result.UnknownTypePairs.Distinct(StringComparer.Ordinal))
                .CountBy(p => p, StringComparer.Ordinal)
                .OrderBy(p => p.Key, StringComparer.Ordinal)
        )
        {
            yield return $"{source}: relation N6 types without an answer, selected by default: {pair.Key} ({pair.Value})";
        }
    }

    private static IEnumerable<(string Kind, IReadOnlyList<string> Cases)> ByKind(
        IReadOnlyList<(string Id, Result Result)> cases
    ) =>
        cases
            .SelectMany(c =>
                c.Result.Findings.DistinctBy(f => f.Kind)
                    .Select(f => (f.Kind, Case: $"{c.Id}: {f.Detail}"))
            )
            .GroupBy(f => f.Kind, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, (IReadOnlyList<string>)[.. g.Select(f => f.Case)]));
}
