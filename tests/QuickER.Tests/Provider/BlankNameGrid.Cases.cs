using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Provider;

/// <summary>名前の形を変える物</summary>
internal enum BlankNameSubject
{
    /// <summary>表の名前</summary>
    Table,

    /// <summary>スキーマで修飾した表の名前の、表の側（<c>app.</c> の後ろ）</summary>
    TableAfterSchema,

    /// <summary>スキーマで修飾した表の名前の、スキーマの側（<c>.</c> の前）</summary>
    SchemaBeforeTable,

    /// <summary>列の名前</summary>
    Column,

    /// <summary>主キーの列の名前</summary>
    KeyColumn,

    /// <summary>一意制約の名前</summary>
    UniqueConstraint,

    /// <summary>外部キーの名前</summary>
    ForeignKey,
}

/// <summary>名前を SQL へ書く入口</summary>
internal enum BlankNameEntry
{
    /// <summary>DDL の生成</summary>
    Ddl,

    /// <summary>同期：形を変えた物を持つ表を足す</summary>
    SyncNewTable,

    /// <summary>同期：DB にある表へ、形を変えた列か制約を足す</summary>
    SyncExistingTable,
}

/// <summary>同じ同期で外して付け直す、形を変えた物と関わらない物</summary>
internal enum BlankNameRebuild
{
    /// <summary>無し</summary>
    None,

    /// <summary>別の表の外部キー</summary>
    ForeignKey,

    /// <summary>別の表の一意制約（構成列を足す）</summary>
    UniqueConstraint,

    /// <summary>別の表の主キー（構成列を足す）</summary>
    PrimaryKey,
}

/// <summary>1 組</summary>
/// <param name="Dialect">方言</param>
/// <param name="Subject">名前の形を変える物</param>
/// <param name="Form">名前の形</param>
/// <param name="Entry">入口</param>
/// <param name="Rebuild">同じ同期で外して付け直す、ほかの物</param>
internal sealed record BlankNameCase(
    string Dialect,
    BlankNameSubject Subject,
    NameForm Form,
    BlankNameEntry Entry,
    BlankNameRebuild Rebuild
)
{
    public override string ToString() =>
        $"{Dialect} × {Subject}-{Form} × {Entry}{Together(Rebuild)}";

    private static string Together(BlankNameRebuild rebuild) =>
        rebuild switch
        {
            BlankNameRebuild.None => "",
            BlankNameRebuild.ForeignKey => "（外部キーの付け直しと一緒）",
            BlankNameRebuild.UniqueConstraint => "（一意制約の付け直しと一緒）",
            BlankNameRebuild.PrimaryKey => "（主キーの付け直しと一緒）",
            _ => throw new ArgumentOutOfRangeException(nameof(rebuild), rebuild, null),
        };
}

/// <summary>組・図・入口（実 DB で同じ組を流す Integration もこのファイルをリンクする）</summary>
internal static partial class BlankNameGrid
{
    /// <summary>作らない組と理由</summary>
    public static IReadOnlyList<(
        string Reason,
        Func<BlankNameCase, bool> Applies
    )> Impossible { get; } =
    [
        (
            "表と列の名前の null は図のファイルの読込が断るので、図に入らない（読込の組が流す）",
            c => c.Form == NameForm.Absent && !IsConstraint(c.Subject)
        ),
        (
            "表と列に既定の名前は無い",
            c =>
                c.Form is NameForm.SameAsDefault or NameForm.DefaultInOtherCase
                && !IsConstraint(c.Subject)
        ),
        (
            "DB にある表の名前は変えられない（別の表の追加になる）",
            c =>
                c.Entry == BlankNameEntry.SyncExistingTable
                && c.Subject
                    is BlankNameSubject.Table
                        or BlankNameSubject.TableAfterSchema
                        or BlankNameSubject.SchemaBeforeTable
        ),
        (
            "DDL は制約を付け直さない",
            c => c.Entry == BlankNameEntry.Ddl && c.Rebuild != BlankNameRebuild.None
        ),
    ];

    /// <summary>全部の組</summary>
    public static IEnumerable<BlankNameCase> All() =>
        from dialect in DialectNames.All
        from subject in Enum.GetValues<BlankNameSubject>()
        from form in Enum.GetValues<NameForm>()
        from entry in Enum.GetValues<BlankNameEntry>()
        from rebuild in Enum.GetValues<BlankNameRebuild>()
        let blankCase = new BlankNameCase(dialect, subject, form, entry, rebuild)
        where !Impossible.Any(item => item.Applies(blankCase))
        select blankCase;

    /// <summary>名前の形を変えた物を 1 つ持つ図（形式の出力と図のファイルの総当たりも使う）</summary>
    public static ErDiagram Diagram(string dialect, BlankNameSubject subject, NameForm form) =>
        Diagrams(
            new BlankNameCase(dialect, subject, form, BlankNameEntry.Ddl, BlankNameRebuild.None)
        ).Target;

    /// <summary>制約の名前か（名前が無ければ製品が既定の名前を付ける）</summary>
    public static bool IsConstraint(BlankNameSubject subject) =>
        subject is BlankNameSubject.UniqueConstraint or BlankNameSubject.ForeignKey;

    /// <summary>入口の SQL と、計画の警告（DDL は警告を持たない）</summary>
    public static (string Sql, IReadOnlyList<string> Warnings) Produce(
        IDatabaseProvider provider,
        BlankNameEntry entry,
        ErDiagram live,
        ErDiagram target
    )
    {
        if (entry == BlankNameEntry.Ddl)
        {
            return (provider.DdlGenerator.Build(target), []);
        }

        var diff = new SchemaDiffService().Compute(
            live.Entities,
            live.Relationships,
            target.Entities,
            target.Relationships,
            provider.GetSyncCapabilities(null),
            []
        );
        // 利用者が全部の変更を選んだ同期（計画は選んだ印も読む）
        foreach (var item in diff.Items)
        {
            item.IsSelected = item.IsSelectable;
        }

        var plan = new SyncPlanner().BuildPlan(
            diff.Items.Where(item => item.IsSelected),
            provider.GetSyncCapabilities(null),
            new SyncPlanContext
            {
                LiveEntities = live.Entities,
                LiveRelationships = live.Relationships,
            }
        );

        return (
            provider.SyncScriptBuilder.Build(plan),
            [.. plan.Warnings.Select(w => $"{w.Kind} {w.TableName} {w.Detail}")]
        );
    }

    /// <summary>同期が外して付け直す、別の表の外部キーの名前</summary>
    private const string OtherForeignKey = "FK_Other_Master";

    /// <summary>同期が外して付け直す、別の表の一意制約の名前</summary>
    private const string OtherUniqueConstraint = "UQ_Keyed";

    /// <summary>付け直しの組のスクリプトが、付け直す物を外していないか（SQLite では、その表を作り直していないか）</summary>
    /// <remarks>
    /// 外さない組は、断られた後に物が残っても、外した物が戻ることの証拠にならない。
    /// </remarks>
    /// <param name="blankCase">組</param>
    /// <param name="sql">同期スクリプト</param>
    public static bool MissesRebuild(BlankNameCase blankCase, string sql) =>
        blankCase.Rebuild switch
        {
            BlankNameRebuild.None => false,
            BlankNameRebuild.ForeignKey => !OtherForeignKeyDrop().IsMatch(sql),
            BlankNameRebuild.UniqueConstraint => !OtherUniqueConstraintDrop().IsMatch(sql),
            BlankNameRebuild.PrimaryKey => !OtherPrimaryKeyDrop().IsMatch(sql),
            _ => throw new ArgumentOutOfRangeException(nameof(blankCase), blankCase, null),
        };

    [GeneratedRegex(
        "DROP (CONSTRAINT|FOREIGN KEY) (IF EXISTS )?.?" + OtherForeignKey + "|DROP TABLE \"Other\"",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex OtherForeignKeyDrop();

    [GeneratedRegex(
        "DROP (CONSTRAINT|INDEX) .?" + OtherUniqueConstraint + "|DROP TABLE \"Keyed\"",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex OtherUniqueConstraintDrop();

    /// <remarks>主キーの名前は DB から引いて文を組む方言があるので、表の名前と外す文の組で見る。</remarks>
    [GeneratedRegex(
        "ALTER TABLE [^\r\n]*Keyed[^\r\n]* DROP (CONSTRAINT|PRIMARY KEY)|DROP TABLE \"Keyed\"",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex OtherPrimaryKeyDrop();

    /// <summary>図に在る表・列・主キー・一意制約・外部キーの名前</summary>
    public static IEnumerable<string> Things(ErDiagram diagram) =>
        diagram
            .Entities.SelectMany(entity =>
                entity
                    .Columns.Select(column => $"列 {entity.TableName}.{column.Name}")
                    .Append($"表 {entity.TableName}")
                    .Concat(
                        entity
                            .GetPrimaryKeyColumnsInOrder()
                            .Select(column => $"主キー {entity.TableName}.{column.Name}")
                    )
                    .Concat(
                        entity.UniqueConstraints.Select(constraint => $"一意制約 {constraint.Name}")
                    )
            )
            .Concat(
                diagram.Relationships.Select(relationship =>
                    $"外部キー {relationship.ConstraintName}"
                )
            );

    /// <summary>同期の前に在って、残るはずなのに後に無い物</summary>
    /// <param name="before">同期の前の DB の図</param>
    /// <param name="target">同期の先の図（DB が断った同期では null＝前に在った物が全部残る）</param>
    /// <param name="after">同期の後の DB の図</param>
    public static IReadOnlyList<string> LostThings(
        ErDiagram before,
        ErDiagram? target,
        ErDiagram after
    )
    {
        var kept = target is null ? Things(before) : Things(before).Intersect(Things(target));

        return [.. kept.Except(Things(after)).Order(StringComparer.Ordinal)];
    }

    private static string Name(BlankNameCase blankCase)
    {
        var (fallback, ordinary) = blankCase.Subject switch
        {
            // 既定の名前は文字で書く（製品の関数で求めない）
            BlankNameSubject.UniqueConstraint => ("UQ_Child_code", "UQ_Written"),
            BlankNameSubject.ForeignKey => ("FK_Child_Parent", "FK_Written"),
            BlankNameSubject.Column => ("", "extra"),
            BlankNameSubject.KeyColumn => ("", "child_key"),
            _ => ("", "Child"),
        };
        var name = NameForms.Write(blankCase.Form, fallback, ordinary);

        return IsConstraint(blankCase.Subject) && NameForms.IsBlank(blankCase.Form)
            ? fallback
            : name!;
    }

    /// <summary>
    /// DB の図と、同期の先の図。子の表 Child（id・parent_id・code・extra）が形を変えた物を持ち、別の表 Other の外部キーは
    /// 参照先の列の型を変えると外して付け直しになる。型を広げても外部キーを外さない PostgreSQL と Oracle では、参照アクションも変える。
    /// 一意制約と主キーの付け直しの組は、どの外部キーとも関わらない表 Keyed を足し、その制約の構成列を増やす
    /// </summary>
    public static (ErDiagram Live, ErDiagram Target) Diagrams(BlankNameCase blankCase)
    {
        var (small, large) =
            blankCase.Dialect == DialectNames.Oracle
                ? ("NUMBER(9)", "NUMBER(18)")
                : ("int", "bigint");
        var live = Build(isTarget: false);
        var target = Build(isTarget: true);

        return blankCase.Entry == BlankNameEntry.Ddl
            ? (new ErDiagram { TargetDbms = blankCase.Dialect }, target)
            : (live, target);

        ErDiagram Build(bool isTarget)
        {
            var written = Name(blankCase);
            var hasSubject = isTarget;
            var rebuildsForeignKey = blankCase.Rebuild == BlankNameRebuild.ForeignKey;
            var keyType = isTarget && rebuildsForeignKey ? large : small;
            var parent = Table("Parent", Column("id", small, isKey: true));
            var master = Table("Master", Column("id", keyType, isKey: true));
            var other = Table(
                "Other",
                Column("id", small, isKey: true),
                Column("master_id", keyType)
            );
            var diagram = new ErDiagram
            {
                TargetDbms = blankCase.Dialect,
                Entities = [parent, master, other],
                Relationships = [Link(master, other, OtherForeignKey)],
            };

            if (
                isTarget
                && rebuildsForeignKey
                && blankCase.Dialect is DialectNames.PostgreSql or DialectNames.Oracle
            )
            {
                diagram.Relationships[0].OnDelete = ForeignKeyReferentialAction.Cascade;
            }

            if (
                blankCase.Rebuild
                is BlankNameRebuild.UniqueConstraint
                    or BlankNameRebuild.PrimaryKey
            )
            {
                diagram.Entities.Add(Keyed(isTarget));
            }

            if (!isTarget && blankCase.Entry == BlankNameEntry.SyncNewTable)
            {
                return diagram;
            }

            var child = Table(
                (hasSubject ? blankCase.Subject : (BlankNameSubject?)null) switch
                {
                    BlankNameSubject.Table => written,
                    BlankNameSubject.TableAfterSchema => $"app.{written}",
                    BlankNameSubject.SchemaBeforeTable =>
                        $"{(NameForms.IsBlank(blankCase.Form) ? written : "app")}.Child",
                    _ => "Child",
                },
                Column(
                    hasSubject && blankCase.Subject == BlankNameSubject.KeyColumn ? written : "id",
                    small,
                    isKey: true
                ),
                Column("parent_id", small),
                Column("code", small)
            );
            diagram.Entities.Add(child);

            if (hasSubject && blankCase.Subject == BlankNameSubject.KeyColumn)
            {
                // DB にある表へは後ろに足されるので、図でも後ろに置く（並べ替えの差分を混ぜない）
                child.Columns.Add(child.Columns[0]);
                child.Columns.RemoveAt(0);
            }

            if (hasSubject && blankCase.Subject == BlankNameSubject.Column)
            {
                child.Columns.Add(Column(written, small));
            }

            if (hasSubject && blankCase.Subject == BlankNameSubject.UniqueConstraint)
            {
                child.UniqueConstraints.Add(
                    new UniqueConstraint
                    {
                        Name = NameForms.Write(blankCase.Form, "UQ_Child_code", "UQ_Written"),
                        ColumnIds = { child.Columns[2].Id },
                    }
                );
            }

            if (hasSubject && blankCase.Subject == BlankNameSubject.ForeignKey)
            {
                diagram.Relationships.Add(
                    Link(
                        parent,
                        child,
                        NameForms.Write(blankCase.Form, "FK_Child_Parent", "FK_Written")
                    )
                );
            }

            return diagram;
        }

        // 主キー (id) と一意制約 (code) を持つ表。同期の先では、付け直す側の構成列を 1 つ増やす
        Entity Keyed(bool isTarget)
        {
            var id = Column("id", small, isKey: true);
            var code = Column("code", small);
            var part = Column("part", small);
            code.IsNullable = part.IsNullable = false;
            var unique = new UniqueConstraint
            {
                Name = OtherUniqueConstraint,
                ColumnIds = { code.Id },
            };

            if (isTarget && blankCase.Rebuild == BlankNameRebuild.UniqueConstraint)
            {
                unique.ColumnIds.Add(part.Id);
            }

            part.IsPrimaryKey = isTarget && blankCase.Rebuild == BlankNameRebuild.PrimaryKey;
            var keyed = Table("Keyed", id, code, part);
            keyed.UniqueConstraints.Add(unique);

            return keyed;
        }

        static Entity Table(string name, params Column[] columns) =>
            new() { TableName = name, Columns = [.. columns] };

        static Column Column(string name, string type, bool isKey = false) =>
            new()
            {
                Name = name,
                DataType = type,
                IsPrimaryKey = isKey,
                IsNullable = !isKey,
            };

        static Relationship Link(Entity parent, Entity child, string? name) =>
            new()
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                ConstraintName = name,
                ColumnPairs =
                [
                    new RelationshipColumnPair(parent.Columns[0].Id, child.Columns[1].Id),
                ],
            };
    }
}

/// <summary>食い違い 1 件</summary>
/// <param name="Case">組</param>
/// <param name="Detail">食い違いの中身</param>
internal sealed record BlankNameProblem(BlankNameCase Case, string Detail);
