using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>外部キーとキーの食い違いによる断りの種類</summary>
internal enum SyncKeyRefusalKind
{
    /// <summary>足す外部キーの参照先の列が、キーでない</summary>
    MissingParentKey,

    /// <summary>外すキーに、外部キーが頼っている</summary>
    KeyInUse,

    /// <summary>参照アクション SET DEFAULT の子の列が、NOT NULL で既定値を持たない</summary>
    SetDefaultWithoutDefault,
}

/// <summary>断りの判定（<paramref name="Explained"/> が偽なら <paramref name="Detail"/> は受けない理由）</summary>
/// <param name="Explained">選んだ変更が、どの順に流してもその文を断らせるか</param>
/// <param name="Detail">合わせた文と制約か、受けない理由</param>
internal sealed record SyncKeyVerdict(bool Explained, string Detail);

/// <summary>
/// 外部キーとキーの食い違いで断られた文に、テストの側の事実があるか（実 DB の表明 1・網の合格条件）
/// </summary>
/// <remarks>
/// <para>
/// 製品の警告・名指し・同期後の事実を読まない。計画から読むのは文の並びだけ。同期の後に在るはずの制約は、同期の前の DB と、利用者の選んだ変更から
/// 作る。受けるのは、断られた文が選んだ変更そのものの食い違いのときだけ：その外部キーは同期の後にも在るはずで、頼るキーは同期の後に無い。
/// </para>
/// <para>
/// キーが同期の後にも在るはずなら、断られたのは文の並びか外し忘れのせいなので受けない。外部キーが同期の後に無いはずのときも、計画が先に外せば
/// 通るので受けない。例外は、選んだ一意制約の変更（削除と作り直し）が外すキー：製品はこの変更のために外部キーを外して付け直さないので、
/// 列の集合が同じ別のキーが同期の後に在っても断られる。ただし、選んだ主キーの変更がその列を引き継ぐときは、製品が外して付け直すので受けない。
/// </para>
/// <para>
/// 断られた文の時点の DB は、文ごとに確定する方言（MySQL・Oracle）では止まった後に読み直した DB、まとめて巻き戻る方言では、同期の前の DB へ計画の文を
/// 1 つずつ当てた見立て（<see cref="SyncFailureWorld"/>）。
/// </para>
/// </remarks>
internal sealed class SyncKeyFacts
{
    /// <summary>この断りを答えるエラー（方言・エラーの文・種類）</summary>
    internal static readonly (string Dialect, string Error, SyncKeyRefusalKind Kind)[] Errors =
    [
        (DialectNames.MySql, "Missing unique key", SyncKeyRefusalKind.MissingParentKey),
        (DialectNames.MySql, "Cannot drop index", SyncKeyRefusalKind.KeyInUse),
        (DialectNames.Oracle, "ORA-02270", SyncKeyRefusalKind.MissingParentKey),
        (DialectNames.Oracle, "ORA-02273", SyncKeyRefusalKind.KeyInUse),
        (
            DialectNames.SqlServer,
            "There are no primary or candidate keys",
            SyncKeyRefusalKind.MissingParentKey
        ),
        (DialectNames.SqlServer, "is being referenced by table", SyncKeyRefusalKind.KeyInUse),
        (
            DialectNames.SqlServer,
            "with the SET DEFAULT referential action",
            SyncKeyRefusalKind.SetDefaultWithoutDefault
        ),
        (
            DialectNames.PostgreSql,
            "there is no unique constraint matching given keys",
            SyncKeyRefusalKind.MissingParentKey
        ),
        (DialectNames.PostgreSql, "cannot drop constraint", SyncKeyRefusalKind.KeyInUse),
        (DialectNames.Sqlite, "foreign key mismatch", SyncKeyRefusalKind.MissingParentKey),
        (
            DialectNames.Sqlite,
            nameof(QuickER.Provider.Resources.Strings.Sync_Error_SqliteForeignKeyWithoutKey),
            SyncKeyRefusalKind.MissingParentKey
        ),
    ];

    private readonly string _dialect;
    private readonly SyncDialectCapabilities _capabilities;
    private readonly SchemaImportResult _before;
    private readonly IReadOnlyCollection<SchemaDiffItem> _selected;
    private readonly List<SyncFailureConstraint> _settled;
    private readonly SyncFailureChoices _choices;

    private SyncKeyFacts(
        string dialect,
        SchemaImportResult before,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities
    )
    {
        _dialect = dialect;
        _capabilities = capabilities;
        _before = before;
        _selected = selected;
        var world = SyncFailureWorld.Of(before, capabilities);
        _choices = SyncFailureChoices.Of(selected, world);
        _settled = Settle(world, _choices, selected, capabilities);
    }

    /// <summary>同期の前の DB と、選んだ変更から作る</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="before">同期の前の取込の結果</param>
    /// <param name="selected">選んだ差分の項目</param>
    /// <param name="plan">計画（外した項目だけを読む）</param>
    /// <param name="capabilities">方言の宣言</param>
    public static SyncKeyFacts Of(
        string dialect,
        SchemaImportResult before,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    ) =>
        new(
            dialect,
            before,
            [
                .. selected.Where(i =>
                    !plan.ExcludedItems.Contains(i, ReferenceEqualityComparer.Instance)
                ),
            ],
            capabilities
        );

    /// <summary>エラーが、外部キーとキーの食い違いによる断りか（違えば <c>null</c>）</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="error">DB のエラーの文</param>
    public static SyncKeyRefusalKind? KindOf(string dialect, string error) =>
        Errors
            .Where(e =>
                e.Dialect == dialect
                && error.Contains(
                    SyncRefusalReasons.TextOf(e.Error),
                    StringComparison.OrdinalIgnoreCase
                )
            )
            .Select(e => (SyncKeyRefusalKind?)e.Kind)
            .FirstOrDefault();

    /// <summary>実行が断られた文を、計画の文と DB の事実に合わせる（キーの食い違いのエラーでなければ <c>null</c>）</summary>
    /// <param name="plan">計画（文の並びだけを読む）</param>
    /// <param name="result">断られた実行の結果</param>
    /// <param name="stopped">止まった後に読み直した DB（まとめて巻き戻る方言は使わない）</param>
    public SyncKeyVerdict? Explain(
        SyncPlan plan,
        SchemaSyncResult result,
        SchemaImportResult stopped
    )
    {
        var error = SyncRefusalReasons.ErrorOf(result);

        if (KindOf(_dialect, error) is not { } kind)
        {
            return null;
        }

        if (!_capabilities.TransactionalDdl)
        {
            var statement = SyncRefusalReasons.FailedStatement(result);
            var now = SyncFailureWorld.Of(stopped, _capabilities);
            var step = plan.Steps.FirstOrDefault(s =>
                IsAbout(s, kind, statement) && IsPending(s, now)
            );

            if (step is null)
            {
                return new SyncKeyVerdict(
                    false,
                    "no statement of the plan matches the refused one"
                );
            }

            // 1 つの変更が準備の文つきの複数の実行に分かれても、断られた変更は制約を 1 つも変えていない（読み直した DB を、断られる直前の
            // DB として読んでよい前提）
            return ConstraintsOf(WorldBefore(plan, step)).SequenceEqual(ConstraintsOf(now))
                ? At(step, kind, now, error)
                : new SyncKeyVerdict(
                    false,
                    $"the constraints of the stopped database differ from the ones right before {step}"
                );
        }

        // まとめて巻き戻る方言は、断られた文を結果に持たない。同じ種類の食い違いが起きる最初の文を、名前がエラーに出ることで確かめる。キーを
        // 外す文は、外部キーが同じ列のどのキーに結び付いているかを取込が持ち帰らないので、エラーが名指しするキーの文を選ぶ
        var world = SyncFailureWorld.Of(_before, _capabilities);

        foreach (var step in plan.Steps)
        {
            if (
                IsKind(step, kind)
                && (kind != SyncKeyRefusalKind.KeyInUse || IsNamedBy(error, step, kind))
                && IsRefused(step, kind, world)
            )
            {
                return IsNamedBy(error, step, kind)
                    ? At(step, kind, world, error)
                    : new SyncKeyVerdict(false, $"the error does not name {step}");
            }

            world.Apply(step);
        }

        // 表を作り直す方言は、外部キーを文でなく作り直しの定義が持つ。終わりの状態で、エラーの名指しする子と親の組を見る
        if (kind == SyncKeyRefusalKind.MissingParentKey && plan.Rebuilds.Count > 0)
        {
            var foreignKey = world.Constraints.FirstOrDefault(c =>
                c.Kind == SyncFailureConstraintKind.ForeignKey
                && !HasParentKey(world.Constraints, c)
                && SyncRefusalReasons.Mentions(error, c.Table)
                && SyncRefusalReasons.Mentions(error, c.ParentTable!)
            );

            if (foreignKey is not null)
            {
                return MissingParentKey(foreignKey);
            }
        }

        return new SyncKeyVerdict(false, "no statement of the plan is refused by its keys");
    }

    /// <summary>計画の途中の文が、キーの食い違いで断られるときの判定（DB を使わない網）</summary>
    /// <param name="plan">計画（文の並びだけを読む）</param>
    /// <param name="step">断られる文</param>
    /// <param name="kind">断りの種類</param>
    public SyncKeyVerdict ExplainAt(SyncPlan plan, SyncStep step, SyncKeyRefusalKind kind)
    {
        return At(step, kind, WorldBefore(plan, step), error: null);
    }

    /// <summary>選んだ変更そのものの食い違いで断られる文か、断られる終わりの状態が、計画にあるか（DB を使わない網）</summary>
    /// <param name="plan">計画（文の並びだけを読む）</param>
    /// <remarks>表を作り直す方言は、同期の前から参照先のキーが無い外部キーでは断らない（増えた食い違いだけを断る）。</remarks>
    public bool ForeseesRefusal(SyncPlan plan)
    {
        var kinds = Errors.Where(e => e.Dialect == _dialect).Select(e => e.Kind).ToHashSet();
        var world = SyncFailureWorld.Of(_before, _capabilities);
        var broken = WithoutParentKey(world);

        foreach (var step in plan.Steps)
        {
            if (kinds.Any(k => IsKind(step, k) && At(step, k, world, error: null).Explained))
            {
                return true;
            }

            world.Apply(step);
        }

        return plan.Rebuilds.Count > 0
            && WithoutParentKey(world).Except(broken, StringComparer.Ordinal).Any();

        static List<string> WithoutParentKey(SyncFailureWorld state) =>
            [
                .. state
                    .Constraints.Where(c =>
                        c.Kind == SyncFailureConstraintKind.ForeignKey
                        && !HasParentKey(state.Constraints, c)
                    )
                    .Select(c => c.Definition),
            ];
    }

    /// <summary>同期の後に在るはずなのに、参照先のキーが同期の後に無い外部キーか（付け直しは、どの順でも断られる）</summary>
    /// <param name="childTable">子の表</param>
    /// <param name="name">外部キーの名前</param>
    public bool LosesParentKey(string childTable, string name) =>
        _settled.Any(c =>
            c.Kind == SyncFailureConstraintKind.ForeignKey
            && SchemaNames.AreSame(c.Table, childTable)
            && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
            && !HasParentKey(_settled, c)
        );

    /// <summary>計画の文の直前の DB の制約</summary>
    private SyncFailureWorld WorldBefore(SyncPlan plan, SyncStep step)
    {
        var world = SyncFailureWorld.Of(_before, _capabilities);

        foreach (var applied in plan.Steps.TakeWhile(s => !ReferenceEquals(s, step)))
        {
            world.Apply(applied);
        }

        return world;
    }

    private static IEnumerable<string> ConstraintsOf(SyncFailureWorld world) =>
        world.Constraints.Select(c => c.Definition).Order(StringComparer.Ordinal);

    private SyncKeyVerdict At(
        SyncStep step,
        SyncKeyRefusalKind kind,
        SyncFailureWorld world,
        string? error
    )
    {
        if (!IsRefused(step, kind, world))
        {
            return new SyncKeyVerdict(false, $"the keys of the database do not refuse {step}");
        }

        switch (kind)
        {
            case SyncKeyRefusalKind.MissingParentKey:
                return MissingParentKey(world.ConstraintAddedBy(step)!);
            case SyncKeyRefusalKind.SetDefaultWithoutDefault:
                var added = world.ConstraintAddedBy(step)!;
                return !IsSettled(added)
                        ? new SyncKeyVerdict(false, $"no selected change keeps {added}")
                    : added.Columns.Any(c => IsNotNullWithoutDefault(added.Table, c))
                        ? new SyncKeyVerdict(true, added.ToString())
                    : new SyncKeyVerdict(
                        false,
                        $"a child column of {added} accepts the default after the synchronization"
                    );
            default:
                var key = KeyDroppedBy(step, world)!;
                // SQL Server のエラーは、キーを使う外部キーも名指しする
                var holders = Holders(world.Constraints, key)
                    .Where(f =>
                        _dialect != DialectNames.SqlServer
                        || error is null
                        || SyncRefusalReasons.Mentions(error, f.Name ?? string.Empty)
                    )
                    .ToList();
                return holders.Any(f =>
                    IsSettled(f)
                    && (
                        !HasParentKey(_settled, f) || IsSelectedUnique(key) && !MovesToPrimaryKey(f)
                    )
                )
                    ? new SyncKeyVerdict(true, key.ToString())
                    : new SyncKeyVerdict(
                        false,
                        $"{string.Join(" / ", holders)} could be dropped before {key}"
                    );
        }
    }

    private SyncKeyVerdict MissingParentKey(SyncFailureConstraint foreignKey) =>
        !IsSettled(foreignKey) ? new SyncKeyVerdict(false, $"no selected change keeps {foreignKey}")
        : HasParentKey(_settled, foreignKey)
            ? new SyncKeyVerdict(
                false,
                $"the parent key of {foreignKey} exists after the synchronization"
            )
        : new SyncKeyVerdict(true, foreignKey.ToString());

    /// <summary>その時点の DB の制約だけから見て、文が断られるか</summary>
    private bool IsRefused(SyncStep step, SyncKeyRefusalKind kind, SyncFailureWorld world) =>
        kind switch
        {
            SyncKeyRefusalKind.MissingParentKey => !HasParentKey(
                world.Constraints,
                world.ConstraintAddedBy(step)!
            ),
            SyncKeyRefusalKind.KeyInUse => KeyDroppedBy(step, world) is { } key
                && Holders(world.Constraints, key).Any(),
            _ => world.ConstraintAddedBy(step) is { } added
                && (
                    added.OnDelete == ForeignKeyReferentialAction.SetDefault
                    || added.OnUpdate == ForeignKeyReferentialAction.SetDefault
                ),
        };

    /// <summary>外すキーに頼る外部キー（ほかのキーが代わりにならないもの）</summary>
    /// <remarks>
    /// MySQL は、参照する列を先頭に持つ長いキーにも頼り、代わりになるのは列も並びも同じキーだけ。ほかの方言は作ったときに結び付いた
    /// キー 1 つに頼るので、代わりを数えない（Oracle・SQL Server・PostgreSQL の実測）。
    /// </remarks>
    private IEnumerable<SyncFailureConstraint> Holders(
        IReadOnlyList<SyncFailureConstraint> constraints,
        SyncFailureConstraint key
    )
    {
        var others = constraints.Where(c => !ReferenceEquals(c, key) && IsKeyOn(c, key.Table));

        return constraints.Where(f =>
            f.Kind == SyncFailureConstraintKind.ForeignKey
            && SchemaNames.AreSame(f.ParentTable, key.Table)
            && _dialect switch
            {
                DialectNames.MySql => SyncFailureWorld.SameColumns(
                    f.ParentColumns,
                    [.. key.Columns.Take(f.ParentColumns.Count)]
                ) && !others.Any(o => SyncFailureWorld.SameColumns(o.Columns, f.ParentColumns)),
                _ => SameSet(f.ParentColumns, key.Columns),
            }
        );
    }

    private bool IsSettled(SyncFailureConstraint foreignKey) =>
        _settled.Any(c => c.Definition == foreignKey.Definition);

    /// <summary>選んだ変更が削除するか作り直す一意制約か（列の削除に伴う削除は含まない）</summary>
    private bool IsSelectedUnique(SyncFailureConstraint key) =>
        key.Kind == SyncFailureConstraintKind.UniqueConstraint
        && _choices
            .Drops.Concat(_choices.Replacements.Select(r => r.Old))
            .Any(d =>
                d.Definition == key.Definition
                && string.Equals(d.Name, key.Name, StringComparison.OrdinalIgnoreCase)
            );

    /// <summary>選んだ主キーの変更が、外部キーの参照する列を引き継ぐか</summary>
    private bool MovesToPrimaryKey(SyncFailureConstraint foreignKey) =>
        _choices.Adds.Any(a =>
            a.Kind == SyncFailureConstraintKind.PrimaryKey
            && SchemaNames.AreSame(a.Table, foreignKey.ParentTable)
            && SameSet(a.Columns, foreignKey.ParentColumns)
        );

    private bool IsNotNullWithoutDefault(string table, string column)
    {
        var changed = _selected.Where(i => SchemaNames.AreSame(i.TableName, table)).ToList();
        var joinsPrimaryKey = changed.Any(i =>
            i.Kind == SchemaDiffKind.AlterPrimaryKey
            && i.Entity!.GetPrimaryKeyColumnsInOrder().Any(c => SchemaNames.AreSame(c.Name, column))
        );
        var settled =
            changed
                .Where(i =>
                    i.Kind is SchemaDiffKind.AlterColumn or SchemaDiffKind.AddColumn
                    && SchemaNames.AreSame(i.ColumnName, column)
                )
                .Select(i => i.Column)
                .FirstOrDefault()
            ?? ColumnOf(
                changed.Where(i => i.Kind == SchemaDiffKind.AddTable).Select(i => i.Entity!),
                table,
                column
            )
            ?? ColumnOf(_before.Entities, table, column);

        return settled is not null
            && (joinsPrimaryKey || !ColumnNullability.AllowsNull(settled))
            && !_before.ColumnDefaults.Any(d =>
                SchemaNames.AreSame(d.TableName, table) && SchemaNames.AreSame(d.ColumnName, column)
            );
    }

    private static Column? ColumnOf(IEnumerable<Entity> entities, string table, string column) =>
        entities
            .FirstOrDefault(e => SchemaNames.AreSame(e.TableName, table))
            ?.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, column));

    private static SyncFailureConstraint? KeyDroppedBy(SyncStep step, SyncFailureWorld world) =>
        step switch
        {
            DropPrimaryKeyStep s => world.Constraints.Find(c =>
                c.Kind == SyncFailureConstraintKind.PrimaryKey && IsKeyOn(c, s.TableName)
            ),
            DropUniqueConstraintStep s => world.Constraints.Find(c =>
                IsUniqueOf(c, s) && string.Equals(c.Name, s.Name, StringComparison.Ordinal)
            )
                ?? world.Constraints.Find(c =>
                    IsUniqueOf(c, s)
                    && (
                        s.Name is null
                        || string.Equals(c.Name, s.Name, StringComparison.OrdinalIgnoreCase)
                    )
                ),
            _ => null,
        };

    private static bool IsUniqueOf(
        SyncFailureConstraint constraint,
        DropUniqueConstraintStep step
    ) =>
        constraint.Kind == SyncFailureConstraintKind.UniqueConstraint
        && IsKeyOn(constraint, step.TableName)
        && SyncFailureWorld.SameColumns(constraint.Columns, step.Columns);

    private static bool IsKind(SyncStep step, SyncKeyRefusalKind kind) =>
        kind == SyncKeyRefusalKind.KeyInUse
            ? step is DropPrimaryKeyStep or DropUniqueConstraintStep
            : step is AddForeignKeyStep;

    /// <summary>断られた SQL の文が、計画のその文か（表と、名前の在る制約は名前が書かれている）</summary>
    private bool IsAbout(SyncStep step, SyncKeyRefusalKind kind, string statement)
    {
        var written = SyncRefusalReasons.KindOf(statement);

        return IsKind(step, kind)
            && step switch
            {
                AddForeignKeyStep s => written == RefusedStatementKind.AddForeignKey
                    && SyncRefusalReasons.Mentions(statement, s.ChildTable)
                    && SyncRefusalReasons.Mentions(statement, s.ParentTable)
                    && SyncRefusalReasons.Creates(
                        statement,
                        SyncScriptBuilderHelper.ForeignKeyNameToAdd(
                            s,
                            _capabilities.IdentifierLengthLimit
                        )
                    ),
                // 名前で外す文は、主キーでも一意制約と同じ綴りになる
                DropPrimaryKeyStep s => written
                    is RefusedStatementKind.DropPrimaryKey
                        or RefusedStatementKind.DropConstraint
                    && SyncRefusalReasons.Mentions(statement, s.TableName),
                DropUniqueConstraintStep s => written == RefusedStatementKind.DropConstraint
                    && SyncRefusalReasons.Mentions(statement, s.TableName)
                    && (s.Name is null || SyncRefusalReasons.Mentions(statement, s.Name)),
                _ => false,
            };
    }

    /// <summary>文がまだ DB に効いていないか（同じ名前の外す文と付ける文が並ぶ計画で、断られた方を選ぶ）</summary>
    private static bool IsPending(SyncStep step, SyncFailureWorld now) =>
        step is AddForeignKeyStep
            ? now.ConstraintAddedBy(step) is { } added
                && !now.Constraints.Any(c =>
                    c.Definition == added.Definition
                    && string.Equals(c.Name, added.Name, StringComparison.Ordinal)
                )
            : KeyDroppedBy(step, now) is not null;

    /// <summary>まとめて巻き戻る方言のエラーが、その文の制約か表を名指しするか</summary>
    private bool IsNamedBy(string error, SyncStep step, SyncKeyRefusalKind kind)
    {
        return step switch
        {
            // PostgreSQL は、参照先の列がキーでない断りで親の表だけを名指しする
            AddForeignKeyStep s => _dialect == DialectNames.PostgreSql
            && kind == SyncKeyRefusalKind.MissingParentKey
                ? SyncRefusalReasons.Mentions(error, s.ParentTable)
                : SyncRefusalReasons.Mentions(
                    error,
                    SyncScriptBuilderHelper.ForeignKeyNameToAdd(
                        s,
                        _capabilities.IdentifierLengthLimit
                    )
                ),
            // PostgreSQL の制約名は表ごとなので、表も見る（エラーは表も名指しする）
            DropUniqueConstraintStep { Name: { } name } s => SyncRefusalReasons.Mentions(
                error,
                name
            ) && IsOnNamedTable(s.TableName),
            DropPrimaryKeyStep s => _before
                .PrimaryKeyNames.Where(n => SchemaNames.AreSame(n.Table, s.TableName))
                .Any(n => SyncRefusalReasons.Mentions(error, n.Name))
                && IsOnNamedTable(s.TableName),
            _ => false,
        };

        bool IsOnNamedTable(string table) =>
            _dialect != DialectNames.PostgreSql || SyncRefusalReasons.Mentions(error, table);
    }

    private static bool IsKeyOn(SyncFailureConstraint constraint, string table) =>
        constraint.Kind != SyncFailureConstraintKind.ForeignKey
        && SchemaNames.AreSame(constraint.Table, table);

    private static bool HasParentKey(
        IEnumerable<SyncFailureConstraint> constraints,
        SyncFailureConstraint foreignKey
    ) =>
        constraints.Any(c =>
            IsKeyOn(c, foreignKey.ParentTable!) && SameSet(c.Columns, foreignKey.ParentColumns)
        );

    private static bool SameSet(IReadOnlyList<string> first, IReadOnlyList<string> second) =>
        first
            .Select(SchemaNames.Key)
            .Order(StringComparer.Ordinal)
            .SequenceEqual(
                second.Select(SchemaNames.Key).Order(StringComparer.Ordinal),
                StringComparer.Ordinal
            );

    /// <summary>同期の後に在るはずの制約（同期の前の制約から、選んだ変更が外すものを引き、足すものを足す）</summary>
    private static List<SyncFailureConstraint> Settle(
        SyncFailureWorld world,
        SyncFailureChoices choices,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities
    )
    {
        var settled = world.Constraints.ToList();

        foreach (var old in choices.Drops.Concat(choices.Replacements.Select(r => r.Old)))
        {
            // 同じ定義が 2 本ある表では、名前も同じものを先に外す
            var index = settled.FindIndex(c =>
                c.Definition == old.Definition
                && string.Equals(c.Name, old.Name, StringComparison.Ordinal)
            );
            index = index >= 0 ? index : settled.FindIndex(c => c.Definition == old.Definition);

            if (index >= 0)
            {
                settled.RemoveAt(index);
            }
        }

        foreach (var item in selected)
        {
            switch (item.Kind)
            {
                case SchemaDiffKind.DropTable:
                    settled.RemoveAll(c =>
                        SchemaNames.AreSame(c.Table, item.TableName)
                        || SchemaNames.AreSame(c.ParentTable, item.TableName)
                    );
                    break;
                case SchemaDiffKind.DropColumn:
                    settled.RemoveAll(c =>
                        Uses(c.Table, c.Columns, item)
                        || c.ParentTable is { } parent && Uses(parent, c.ParentColumns, item)
                    );
                    break;
            }
        }

        settled.AddRange(choices.Adds);
        settled.AddRange(
            SyncFailureWorld
                .Of(
                    new SchemaImportResult
                    {
                        AutoIncrementColumns = [],
                        DatabaseObjects = [],
                        PrimaryKeyNames = [],
                        Entities =
                        [
                            .. selected
                                .Where(i => i.Kind == SchemaDiffKind.AddTable)
                                .Select(i => i.Entity!),
                        ],
                    },
                    capabilities
                )
                .Constraints
        );
        return settled;

        static bool Uses(string table, IReadOnlyList<string> columns, SchemaDiffItem dropped) =>
            SchemaNames.AreSame(table, dropped.TableName)
            && columns.Any(c => SchemaNames.AreSame(c, dropped.ColumnName));
    }
}
