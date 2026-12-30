using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>計画の文 1 つを DB が受けるかの、テスト側の答えの確かさ</summary>
internal enum StatementAnswer
{
    /// <summary>行の値にも、図に入らない物にも依らずに通ると言い切れる</summary>
    Passes,

    /// <summary>通ることも断られることもある（行の値・図に入らない物で決まる）</summary>
    MayBeRefused,

    /// <summary>DB が必ず断る（図に入らない物を含めた DB の事実から決まる。後ろの文は流れない）</summary>
    Refused,

    /// <summary>実 DB の答えを持たない（読みだけの見立て。実 DB で流すまで「通る」に数えない）</summary>
    Unmeasured,
}

/// <summary>答えの一覧の鍵</summary>
/// <param name="Dialect">方言</param>
/// <param name="Kind">文の種類（<see cref="SyncPlanLossRules.KindOf"/>。2 本目からの DDL は別の名前）</param>
/// <param name="Answer">確かさ</param>
/// <param name="Reason">理由の名前</param>
internal readonly record struct StatementKey(
    string Dialect,
    string Kind,
    StatementAnswer Answer,
    string Reason
)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Dialect} | {Kind} | {Answer} | {Reason}";
}

/// <summary>計画の文 1 つの答え</summary>
/// <param name="Answer">確かさ</param>
/// <param name="Reason">答えの理由の名前（文を流さない所だけ空）</param>
internal readonly record struct StatementVerdict(StatementAnswer Answer, string Reason)
{
    /// <summary>DDL を流さない所の答え（断られる文が無い）</summary>
    public static StatementVerdict NoDdl { get; } = new(StatementAnswer.Passes, "");

    /// <summary>通ると言い切れる</summary>
    public static StatementVerdict Passes(string reason) => new(StatementAnswer.Passes, reason);

    /// <summary>通ることも断られることもある</summary>
    public static StatementVerdict MayBeRefused(string reason) =>
        new(StatementAnswer.MayBeRefused, reason);

    /// <summary>必ず断られる</summary>
    public static StatementVerdict Refused(string reason) => new(StatementAnswer.Refused, reason);

    /// <summary>実 DB の答えを持たない</summary>
    public static StatementVerdict Unmeasured(string reason) =>
        new(StatementAnswer.Unmeasured, reason);
}

/// <summary>計画の文を DB が必ず受けると言い切れるかの、テスト側の一覧（DDL を文ごとに確定する MySQL・Oracle）</summary>
/// <remarks>
/// <para>
/// 製品の判定（<c>Sync/Assessment</c>・方言の宣言）を読まない。読むのは、実 DB の答えを手で書いた行（<see cref="SyncColumnChangeRows"/>）と、
/// 図に入らない DB の物（<see cref="SyncLossFacts"/>）と、文の並びを当てた状態（<see cref="SyncLossState"/>）だけ。
/// </para>
/// <para>
/// 列・主キー・一意制約を消す文は、どの条件でも「通る」に入れない。図に入らない物（CHECK・トリガー・索引・範囲の外の外部キー）が
/// 断らせうるため。
/// </para>
/// </remarks>
internal static partial class SyncPassingStatements
{
    /// <summary>列・キーを消す文を「通る」に入れない理由の名前</summary>
    public const string RemovalReason = "removal";

    /// <summary>索引のキーの長さの上限（MySQL の InnoDB・バイト）</summary>
    private const int MySqlKeyBytes = 3072;

    /// <summary>索引のキーの長さの上限（Oracle の 8 KB のブロック・バイト。ORA-01450 が示す値）</summary>
    private const int OracleKeyBytes = 6398;

    /// <summary>1 行の長さの上限（MySQL・バイト）</summary>
    private const int MySqlRowBytes = 65535;

    /// <summary>DDL を文ごとに確定する方言（途中で断られると、前の文が残る）</summary>
    public static IReadOnlySet<string> CommitsEachStatement { get; } =
        new HashSet<string>(StringComparer.Ordinal) { DialectNames.MySql, DialectNames.Oracle };

    /// <summary>答えを持つ文の型（<see cref="SyncStep"/> の派生の全部とちょうど一致する）</summary>
    public static IReadOnlySet<Type> KnownSteps { get; } =
        new HashSet<Type>
        {
            typeof(CreateTableStep),
            typeof(DropTableStep),
            typeof(AddColumnStep),
            typeof(AlterColumnStep),
            typeof(DropColumnStep),
            typeof(DropPrimaryKeyStep),
            typeof(AddPrimaryKeyStep),
            typeof(DropUniqueConstraintStep),
            typeof(AddUniqueConstraintStep),
            typeof(DropForeignKeyStep),
            typeof(AddForeignKeyStep),
            typeof(SetTableDescriptionStep),
            typeof(SetColumnDescriptionStep),
            typeof(RebuildTableStep),
            typeof(MoveColumnStep),
        };

    /// <summary>どの値も入ると実 DB で確かめた、型の変え方の形（方言ごと。列の変更の総当たりの、値つきの行から作る）</summary>
    private static readonly Lazy<IReadOnlySet<(string Dialect, string Shape)>> AcceptedShapes = new(
        () =>
            SyncColumnChangeRows
                .Table.Select(row => row.Input)
                .Where(row => row.AcceptsEveryValue && row.Values.Count > 0)
                .Select(row => (row.Dialect, ShapeOf(row.From, row.To)))
                .ToHashSet()
    );

    /// <summary>入らない値があると実 DB で確かめた、型の変え方の形（列の変更の総当たりの、値つきで断られた行から作る）</summary>
    private static readonly Lazy<IReadOnlySet<(string Dialect, string Shape)>> ValueRefusedShapes =
        new(() =>
            SyncColumnChangeRows
                .Table.Select(row => row.Input)
                .Where(IsRefusedByValue)
                .Select(row => (row.Dialect, ShapeOf(row.From, row.To)))
                .ToHashSet()
        );

    /// <summary>
    /// どの値も入ると確かめた行と、入らない値で断られた行の両方が在る形（形が粗く、断られる変え方を「通る」と答えてしまう）
    /// </summary>
    public static IReadOnlyList<string> AmbiguousShapes =>
        [
            .. AcceptedShapes
                .Value.Intersect(ValueRefusedShapes.Value)
                .Select(s => $"{s.Dialect}: {s.Shape}")
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>DB が値か行の有無を理由に断った型の変え方の行か</summary>
    private static bool IsRefusedByValue(SyncColumnChangeRow row) =>
        row.Change is ColumnChange.Widen or ColumnChange.Narrow or ColumnChange.OtherKind
        && row.Outcome == ColumnOutcome.Refused
        && row.Values.Count > 0
        && !row.BrokenStatement;

    /// <summary>その名前と書き方の型を実 DB が受けたと確かめた型の形（方言ごと。列の変更の総当たりと、端の値を入れた行から作る）</summary>
    private static readonly Lazy<IReadOnlySet<(string Dialect, string Form)>> ExistingTypes = new(
        ReadExistingTypes
    );

    /// <summary>知らない型の名前を書いた、文だけを流す行の Id の終わり</summary>
    private const string UnknownTypeRowSuffix = "-unknown-type";

    /// <summary>断られた列の変更の行が、後の型の名前を DB が受けた証拠になるか（MySQL の、値を理由に断られた行）</summary>
    /// <remarks>
    /// <para>
    /// MySQL は、知らない型の名前を構文エラーで断るので、ほかのエラーは型の名前を受けた後に出る。
    /// </para>
    /// <para>
    /// Oracle は、実在する型への変更と同じ番号（ORA-22858）で、知らない型の名前も断ることがある。ほかの番号が出ないとは確かめていないので、
    /// 断られた行はどれも数えず、通った行と前の型だけを証拠にする。数えると、知らない型の列の追加と表の作成に「通る」と答える。
    /// </para>
    /// </remarks>
    private static bool ProvesTypeName(SyncColumnChangeRow row) =>
        row.Dialect == DialectNames.MySql
        && IsRefusedByValue(row)
        && !Measured.Any(pair =>
            pair.Key.StartsWith(row.Dialect + "/", StringComparison.Ordinal)
            && pair.Key.EndsWith(UnknownTypeRowSuffix, StringComparison.Ordinal)
            && row.Error?.Contains(pair.Value, StringComparison.Ordinal) != false
        );

    private static IReadOnlySet<(string Dialect, string Form)> ReadExistingTypes() =>
        ReadExistingTypes(SyncColumnChangeRows.Table.Select(row => row.Input));

    /// <summary>列の変更の行と、端の値を入れた行から、実 DB が受けた型の形を集める（行を差し替えて照合できるように、行を引数で受ける）</summary>
    public static IReadOnlySet<(string Dialect, string Form)> ReadExistingTypes(
        IEnumerable<SyncColumnChangeRow> rows
    ) =>
        rows.Where(row => !row.BrokenStatement)
            .SelectMany(row =>
                new[]
                {
                    row.Change == ColumnChange.Add ? null : row.From,
                    row.Outcome == ColumnOutcome.Applied || ProvesTypeName(row) ? row.To : null,
                }
                    .OfType<string>()
                    .Select(type => (row.Dialect, ShapeOf(type)))
            )
            .Concat(
                SyncTypeChangeValues
                    .All.Where(change =>
                        Measured.GetValueOrDefault($"{change.Dialect}/{change.Row}")
                        == SyncStatementRunner.Committed
                    )
                    .SelectMany(change =>
                        new[] { change.From, change.To }.Select(type =>
                            (change.Dialect, ShapeOf(type))
                        )
                    )
            )
            .ToHashSet();

    /// <summary>行のある表へ NOT NULL の列を足す行の Id の頭（後ろは型の名前）</summary>
    private const string NotNullRowPrefix = "mysql/add-column-not-null-";

    /// <summary>
    /// 行のある表へ、既定値の無い NOT NULL の列として足した型の名前と、DB が受けたか（列の変更の総当たりの行と、文だけを流す行
    /// <c>add-column-not-null-*</c> で確かめた型。確かめていない型は載せない）
    /// </summary>
    private static readonly Lazy<
        IReadOnlyDictionary<(string Dialect, string Type), bool>
    > NotNullTypes = new(ReadNotNullTypes);

    private static IReadOnlyDictionary<(string Dialect, string Type), bool> ReadNotNullTypes() =>
        SyncColumnChangeRows
            .Table.Select(row => row.Input)
            .Where(row =>
                row.Change == ColumnChange.Add
                && !row.TargetNullable
                && row.Outcome is ColumnOutcome.Applied or ColumnOutcome.Refused
                && row.Values.Count > 0
            )
            .Select(row =>
                (
                    (row.Dialect, SyncColumnChangeRows.TypeName(row.To)),
                    row.Outcome == ColumnOutcome.Applied
                )
            )
            .Concat(
                Measured
                    .Where(pair => pair.Key.StartsWith(NotNullRowPrefix, StringComparison.Ordinal))
                    .Select(pair =>
                        (
                            (DialectNames.MySql, pair.Key[NotNullRowPrefix.Length..]),
                            pair.Value == SyncStatementRunner.Committed
                        )
                    )
            )
            .GroupBy(x => x.Item1, x => x.Item2)
            .ToDictionary(g => g.Key, g => g.All(accepted => accepted));

    /// <summary>文 1 つの答え（文を当てる直前の状態で決める）</summary>
    /// <param name="dialect">方言（<see cref="CommitsEachStatement"/> のどれか）</param>
    /// <param name="step">文</param>
    /// <param name="state">文を当てる直前の状態</param>
    /// <param name="facts">図に入らない DB の物</param>
    public static StatementVerdict Judge(
        string dialect,
        SyncStep step,
        SyncLossState state,
        SyncLossFacts facts
    ) =>
        Declared(
            dialect,
            SyncPlanLossRules.KindOf(step),
            JudgeStatement(dialect, step, state, facts)
        );

    private static StatementVerdict JudgeStatement(
        string dialect,
        SyncStep step,
        SyncLossState state,
        SyncLossFacts facts
    ) =>
        IsRefusedByDateDefault(dialect, step, state, facts)
            ? StatementVerdict.Refused("unusable-date-default")
            : step switch
            {
                SetTableDescriptionStep => StatementVerdict.Passes("table-description"),
                SetColumnDescriptionStep describe => StatementVerdict.Passes(
                    BesideDates(dialect, "column-description", describe.TableName, state)
                ),
                MoveColumnStep move => StatementVerdict.Passes(
                    BesideDates(dialect, "move-column", move.TableName, state)
                ),
                // 外部キーを外す 1 本目の DDL は通る。続けて流れる索引の片付けは JudgeAfterFirstDdl が答える
                DropForeignKeyStep => StatementVerdict.Passes("drop-foreign-key"),
                CreateTableStep create => JudgeCreate(dialect, create, facts),
                DropTableStep drop => JudgeDropTable(drop, state, facts),
                AddColumnStep add => JudgeAddColumn(dialect, add, state, facts),
                AlterColumnStep alter => JudgeAlterColumn(dialect, alter, state, facts),
                DropColumnStep drop => JudgeDropColumn(dialect, drop, state, facts),
                // 主キーの無い表では、文が DB の主キーを確かめて何もしない
                DropPrimaryKeyStep drop => state.PrimaryKey(drop.TableName) is { } columns
                    ? JudgeDropKey(
                        dialect,
                        drop.TableName,
                        columns,
                        state,
                        facts,
                        removesAutoIncrement: true
                    )
                    : StatementVerdict.Passes("no-primary-key"),
                DropUniqueConstraintStep drop => JudgeDropKey(
                    dialect,
                    drop.TableName,
                    drop.Columns,
                    state,
                    facts,
                    removesAutoIncrement: drop.LeadingColumnDropped
                ),
                AddPrimaryKeyStep add => JudgeAddKey(
                    dialect,
                    add.TableName,
                    add.Columns,
                    true,
                    state
                ),
                AddUniqueConstraintStep add => JudgeAddKey(
                    dialect,
                    add.TableName,
                    add.Columns,
                    false,
                    state
                ),
                AddForeignKeyStep add => JudgeAddForeignKey(dialect, add, state, facts),
                _ => throw new InvalidOperationException(
                    $"文の型 {step.GetType().Name} に、通ると言い切れるかの答えが無い（{dialect}）"
                ),
            };

    /// <summary>
    /// 既定値が使えない日付 0000-00-00 の列を持つ表を変える文か（MySQL は、その列に触らない文も、表の定義を作り直すときに 1067 で断る）
    /// </summary>
    /// <remarks>その列自身を消す文と、主キーの無い表から主キーを外す文（何も流さない）は除く。</remarks>
    private static bool IsRefusedByDateDefault(
        string dialect,
        SyncStep step,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        var table = step switch
        {
            SetTableDescriptionStep s => s.TableName,
            SetColumnDescriptionStep s => s.TableName,
            MoveColumnStep s => s.TableName,
            AddColumnStep s => s.TableName,
            AlterColumnStep s => s.TableName,
            DropColumnStep s => s.TableName,
            DropPrimaryKeyStep s when state.PrimaryKey(s.TableName) is not null => s.TableName,
            AddPrimaryKeyStep s => s.TableName,
            DropUniqueConstraintStep s => s.TableName,
            AddUniqueConstraintStep s => s.TableName,
            DropForeignKeyStep s => s.ChildTable,
            AddForeignKeyStep s => s.ChildTable,
            _ => null,
        };
        return dialect == DialectNames.MySql
            && table is not null
            && facts.UnusableDateDefaults.Any(d =>
                SyncLossState.Same(d.Table, table)
                && state.Column(table, d.Column) is not null
                && !(step is DropColumnStep drop && SyncLossState.Same(drop.ColumnName, d.Column))
            );
    }

    /// <summary>
    /// 1 つの文が流す 2 本目からの DDL の答え（MySQL の外部キーの削除に続く、同じ名前の索引の削除。ほかの文は 2 本目を持たないので通る）
    /// </summary>
    public static StatementVerdict JudgeAfterFirstDdl(
        string dialect,
        SyncStep step,
        SyncLossState state,
        SyncLossFacts facts
    ) =>
        dialect == DialectNames.MySql && step is DropForeignKeyStep drop
            ? Declared(
                dialect,
                AfterDropForeignKey,
                LosesAutoIncrementIndex(
                    drop.ChildTable,
                    [.. drop.ColumnPairs.Select(p => p.ChildColumn)],
                    state,
                    facts,
                    withoutForeignKey: drop
                )
                    ? StatementVerdict.Refused("auto-increment-loses-index")
                    : StatementVerdict.Passes("foreign-key-index-cleanup")
            )
            : StatementVerdict.NoDdl;

    /// <summary>MySQL で、使えない日付の行を持ちうる表への文なら、理由の名前を分ける（行を写し直す文は、触らない列の値でも断られる）</summary>
    private static string BesideDates(
        string dialect,
        string reason,
        string table,
        SyncLossState state
    ) =>
        dialect == DialectNames.MySql && HasDateColumn(state, table)
            ? $"{reason}-beside-dates"
            : reason;

    /// <summary>どの版の DB も知らない型の名前（打ち間違いと、DB の版が持たない型の代表）</summary>
    public const string UnknownType = "no_such_type";

    /// <summary>型の綴りだけで DB が必ず断る列の定義か（列の変更・列の追加・表の作成の 3 つの文が通す。断らなければ null）</summary>
    private static StatementVerdict? JudgeDefinition(string type) =>
        SyncColumnChangeRows.TypeName(type) == UnknownType
            ? StatementVerdict.Refused("unknown-type")
        : ExceedsTypeLimit(type) ? StatementVerdict.Refused("type-over-limit")
        : HasCaseTwins(FormOf(type).Arguments)
            ? StatementVerdict.Refused("members-differ-only-by-case")
        : null;

    /// <summary>新しく作る列の型の答え（実 DB が受けたと確かめた型なら null）</summary>
    /// <remarks>確かめていない型は「通る」と答えない。DB の版が知らない型の名前は構文エラーで断られ、先に外した制約が消えたまま残る。</remarks>
    private static StatementVerdict? JudgeNewColumn(string dialect, string type) =>
        JudgeDefinition(type)
        ?? (
            ExistingTypes.Value.Contains((dialect, ShapeOf(type)))
                ? null
                : StatementVerdict.Unmeasured(TypeSpellingReason)
        );

    /// <summary>行の無い型の変え方の理由の名前（形は綴りの数だけ在るので、答えの一覧と行は持たなくてよい）</summary>
    public const string TypeSpellingReason = "type-spelling";

    /// <summary>型の変え方の形の答え（どの値も入ると確かめた形なら null）</summary>
    /// <remarks>
    /// 端の値を入れた行（<see cref="SyncTypeChangeValues"/>）が通った形は、どの値も入る形に数える。記録の無い形は答えを持たない。
    /// </remarks>
    private static StatementVerdict? JudgeShape(
        string dialect,
        string oldType,
        string newType,
        bool inKey
    )
    {
        var shape = ShapeOf(oldType, newType);
        return AcceptedShapes.Value.Contains((dialect, shape)) ? null
            : NarrowingReason(oldType, newType) is { } narrowing
                ? StatementVerdict.MayBeRefused(narrowing)
            : ValueRefusedShapes.Value.Contains((dialect, shape))
            || IsSpatial(newType) && !IsSpatial(oldType)
                ? StatementVerdict.MayBeRefused("value-does-not-fit")
            : Measured.GetValueOrDefault(
                $"{dialect}/{SyncTypeChangeValues.RowName(shape, inKey)}"
            ) switch
            {
                null => StatementVerdict.Unmeasured(TypeSpellingReason),
                SyncStatementRunner.Committed => null,
                _ => StatementVerdict.MayBeRefused("value-does-not-fit"),
            };
    }

    /// <summary>図形の型か（ほかの型の値は、図形のバイト列でなければ入らない）</summary>
    private static bool IsSpatial(string type) =>
        SyncColumnChangeRows.TypeName(type) is "point" or "geometry";

    /// <summary>一意制約を張れる型の変更で、末尾の空白・0x00 だけが違う 2 つの値を同じ値にしないか</summary>
    public static bool KeepsKeyValues(string oldType, string newType) =>
        SyncTypeSpellings.Indexable(oldType)
        && SyncTypeSpellings.Indexable(newType)
        && (IsFixedLength(oldType) || !IsFixedLength(newType));

    private static StatementVerdict JudgeCreate(
        string dialect,
        CreateTableStep create,
        SyncLossFacts facts
    )
    {
        if (facts.OtherObjects.Contains(create.TableName, SyncLossState.Names))
        {
            return StatementVerdict.Refused("object-name-taken");
        }

        if (facts.UnreportedObjects.Contains(create.TableName, SyncLossState.Names))
        {
            return StatementVerdict.Refused("unreported-object-name-taken");
        }

        if (
            create
                .Definition.Columns.Select(c => JudgeNewColumn(dialect, c.DataType))
                .Where(v => v is not null)
                // 必ず断られる列が 1 つでも在れば、表の作成は断られる
                .OrderByDescending(v => v!.Value.Answer == StatementAnswer.Refused)
                .FirstOrDefault() is
            { } refused
        )
        {
            return refused;
        }

        if (dialect != DialectNames.MySql)
        {
            return StatementVerdict.Passes("create-table");
        }

        var types = create.Definition.Columns.ToDictionary(
            c => c.Name,
            c => c.DataType,
            SyncLossState.Names
        );
        var ids = create.Definition.Columns.ToDictionary(c => c.Id, c => c.DataType);
        var overKey =
            create.Definition.GetPrimaryKeyColumnsInOrder().Sum(c => StringBytes(c.DataType))
                > MySqlKeyBytes
            || create.Definition.UniqueConstraints.Any(u =>
                u.ColumnIds.Sum(id => ids.TryGetValue(id, out var type) ? StringBytes(type) : 0)
                > MySqlKeyBytes
            );

        return overKey || types.Values.Sum(StringBytes) > MySqlRowBytes
            ? StatementVerdict.MayBeRefused("length-limit")
            : StatementVerdict.Passes("create-table");
    }

    private static StatementVerdict JudgeDropTable(
        DropTableStep drop,
        SyncLossState state,
        SyncLossFacts facts
    ) =>
        state.ForeignKeys.Any(f =>
            SyncLossState.Same(f.ParentTable, drop.TableName)
            && !SyncLossState.Same(f.ChildTable, drop.TableName)
        )
            ? StatementVerdict.Refused("referenced-table")
        : facts.InboundForeignKeys.Any(f => SyncLossState.Same(f.Table, drop.TableName))
            ? StatementVerdict.Refused("inbound-foreign-key")
        : StatementVerdict.Passes("drop-table");

    private static StatementVerdict JudgeAddColumn(
        string dialect,
        AddColumnStep add,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        if (facts.TablesNearRowLimit.Contains(add.TableName, SyncLossState.Names))
        {
            return StatementVerdict.Refused("row-size");
        }

        if (JudgeNewColumn(dialect, add.Column.DataType) is { } refused)
        {
            return refused;
        }

        if (
            dialect == DialectNames.MySql
            && state.TypesOf(add.TableName).Sum(StringBytes) + StringBytes(add.Column.DataType)
                > MySqlRowBytes
        )
        {
            return StatementVerdict.MayBeRefused("length-limit");
        }

        if (ColumnNullability.AllowsNull(add.Column))
        {
            return StatementVerdict.Passes("add-nullable-column");
        }

        if (dialect != DialectNames.MySql)
        {
            return StatementVerdict.MayBeRefused("not-null-column");
        }

        return !NotNullTypes.Value.TryGetValue(
                (dialect, SyncColumnChangeRows.TypeName(add.Column.DataType)),
                out var accepted
            )
                ? StatementVerdict.Unmeasured("not-null-column-type")
            : accepted ? StatementVerdict.Passes("add-not-null-column")
            : StatementVerdict.MayBeRefused("not-null-column-type");
    }

    private static StatementVerdict JudgeAlterColumn(
        string dialect,
        AlterColumnStep alter,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        var (table, column) = (alter.TableName, alter.Column.Name);
        var before = state.Column(table, column);
        var oldType = alter.OldColumn?.DataType ?? before?.Type ?? "";
        var newType = alter.Column.DataType;
        var changesType = !string.Equals(
            Squeeze(oldType),
            Squeeze(newType),
            StringComparison.OrdinalIgnoreCase
        );

        if (changesType)
        {
            var sameName =
                SyncColumnChangeRows.TypeName(oldType) == SyncColumnChangeRows.TypeName(newType);

            // 外部キーを残したまま変えられるのは、Oracle は同じ名前の型（列の変更では文字集合の違いを検査し直さないので、N の有無だけが違う
            // 型も同じ名前とみなす）、MySQL は長さを書くバイト数が変わらない可変長の型
            var keepsForeignKeys =
                dialect == DialectNames.MySql
                    ? sameName && KeepsLengthBytes(oldType, newType)
                    : WithoutNational(oldType) == WithoutNational(newType);

            if (!keepsForeignKeys)
            {
                if (facts.UsesOutsideForeignKey(table, column))
                {
                    return StatementVerdict.Refused("outside-foreign-key");
                }

                if (facts.IsReferencedFromOutside(table, column))
                {
                    return StatementVerdict.Refused("inbound-foreign-key");
                }

                if (state.ForeignKeys.Any(f => f.Uses(table, column)))
                {
                    return StatementVerdict.Refused("kept-foreign-key");
                }
            }

            if (facts.IsReadByComputedColumn(table, column, state))
            {
                if (dialect == DialectNames.Oracle)
                {
                    return StatementVerdict.Refused("computed-column");
                }

                if (!KeepsExpressions(oldType, newType))
                {
                    return StatementVerdict.MayBeRefused("computed-column");
                }
            }

            if (
                facts.ChecksOn(table, column).ToList() is { Count: > 0 } checks
                && !(dialect == DialectNames.Oracle ? sameName : KeepsExpressions(oldType, newType))
            )
            {
                var reason = checks.Any(c => c.Count > 1)
                    ? "multi-column-check"
                    : "single-column-check";
                return dialect == DialectNames.Oracle
                    ? StatementVerdict.Refused(reason)
                    : StatementVerdict.MayBeRefused(reason);
            }

            if (
                IsUnindexable(dialect, newType)
                && (
                    state.IsInKey(table, column)
                    || dialect == DialectNames.MySql
                        && facts.IndexesOf(table).Any(i => i.Contains(column, SyncLossState.Names))
                )
            )
            {
                return StatementVerdict.Refused("unindexable-type");
            }

            // 末尾の空白・0x00 だけが違う 2 つの値が、固定長では同じ値になる
            if (state.IsInKey(table, column) && !IsFixedLength(oldType) && IsFixedLength(newType))
            {
                return StatementVerdict.MayBeRefused("padding-in-key");
            }

            if (JudgeDefinition(newType) is { } refused)
            {
                return refused;
            }

            if (
                JudgeShape(dialect, oldType, newType, state.IsInKey(table, column)) is
                { } unaccepted
            )
            {
                return unaccepted;
            }

            var indexed = state
                .KeysWith(table, column)
                .Concat(facts.IndexesOf(table).Where(i => i.Contains(column, SyncLossState.Names)));

            // Oracle は宣言の長さでなく値の長さで断る。値のバイト数が変わらない変更（同じ名前の型）なら、在る行のキーは伸びない
            if (
                dialect == DialectNames.Oracle
                && !sameName
                && indexed.Any(key =>
                    OracleKeyLength(table, key, state, column, newType) > OracleKeyBytes
                )
            )
            {
                return StatementVerdict.MayBeRefused("length-limit");
            }

            if (dialect == DialectNames.MySql)
            {
                var otherTypes = state
                    .ColumnsOf(table)
                    .Where(c => !SyncLossState.Same(c.Name, column))
                    .ToList();

                if (
                    otherTypes.Sum(c => StringBytes(c.Type)) + StringBytes(newType) > MySqlRowBytes
                    || indexed.Any(key =>
                        key.Sum(c =>
                            StringBytes(
                                SyncLossState.Same(c, column)
                                    ? newType
                                    : state.Column(table, c)?.Type ?? ""
                            )
                        ) > MySqlKeyBytes
                    )
                )
                {
                    return StatementVerdict.MayBeRefused("length-limit");
                }

                if (HasUnusableDates(state, table))
                {
                    // 可変長の列を伸ばす変更は、長さを書くバイト数が同じなら行を写さない
                    if (KeepsLengthBytes(oldType, newType))
                    {
                        return
                            !ColumnNullability.AllowsNull(alter.Column)
                            && before is { AllowsNull: true }
                            ? StatementVerdict.MayBeRefused("not-null")
                            : StatementVerdict.Passes("longer-text-beside-dates");
                    }

                    return StatementVerdict.MayBeRefused("row-copy");
                }
            }
        }

        return !ColumnNullability.AllowsNull(alter.Column) && before is { AllowsNull: true }
                ? StatementVerdict.MayBeRefused("not-null")
            : changesType
                ? StatementVerdict.Passes(
                    dialect == DialectNames.MySql && HasDateColumn(state, table)
                        ? "measured-type-change-beside-new-dates"
                        : "measured-type-change"
                )
            : StatementVerdict.Passes(
                BesideDates(
                    dialect,
                    before is { AllowsNull: false } && ColumnNullability.AllowsNull(alter.Column)
                        ? "allow-null"
                        : "same-type",
                    table,
                    state
                )
            );
    }

    /// <remarks>
    /// トリガー・ビュー・一意でない索引・1 列だけを読む CHECK は、列の削除を断らせない（<see cref="SyncStatementRows"/> の
    /// <c>drop-column-*</c>）。それでも「通る」には入れない（<see cref="RemovalReason"/>）。
    /// </remarks>
    private static StatementVerdict JudgeDropColumn(
        string dialect,
        DropColumnStep drop,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        var (table, column) = (drop.TableName, drop.ColumnName);

        // Oracle は、1 列だけの外部キーなら列と一緒に消す
        if (facts.UsesOutsideForeignKey(table, column, dialect == DialectNames.Oracle ? 2 : 1))
        {
            return StatementVerdict.Refused("outside-foreign-key");
        }

        if (facts.IsReferencedFromOutside(table, column))
        {
            return StatementVerdict.Refused("inbound-foreign-key");
        }

        if (facts.ChecksOn(table, column).Any(c => c.Count > 1))
        {
            return StatementVerdict.Refused("multi-column-check");
        }

        return facts.IsReadByComputedColumn(table, column, state)
            ? StatementVerdict.Refused("computed-column")
            : StatementVerdict.MayBeRefused(RemovalReason);
    }

    private static StatementVerdict JudgeDropKey(
        string dialect,
        string table,
        IReadOnlyList<string> columns,
        SyncLossState state,
        SyncLossFacts facts,
        bool removesAutoIncrement
    )
    {
        var others = state.OtherKeys(table, columns);

        // 範囲の外の表からの参照を支えるキーが、ほかに残らない
        if (
            facts.InboundForeignKeys.Any(f =>
                SyncLossState.Same(f.Table, table)
                && (
                    dialect == DialectNames.Oracle
                        ? SyncLossState.SameSet(f.Columns, columns)
                            && !others.Any(k => SyncLossState.SameSet(k, columns))
                        : SyncLossState.StartsWith(columns, f.Columns)
                            && !others.Any(k => LeadsTo(k, f.Columns))
                )
            )
        )
        {
            return StatementVerdict.Refused("inbound-foreign-key");
        }

        if (dialect == DialectNames.Oracle)
        {
            return
                state.ForeignKeys.Any(f =>
                    SyncLossState.Same(f.ParentTable, table)
                    && SyncLossState.SameSet(f.ParentColumns, columns)
                )
                // 同じ列の集合のキーがほかに在れば、外部キーはそちらに結んでいるかもしれない
                && !others.Any(k => SyncLossState.SameSet(k, columns))
                ? StatementVerdict.Refused("referenced-key")
                : StatementVerdict.MayBeRefused(RemovalReason);
        }

        // 主キーを外す文と、先頭の列も消す同期の一意制約を外す文は、支えを失う AUTO_INCREMENT を同じ文で外す
        if (
            !removesAutoIncrement
            && LosesAutoIncrementIndex(table, columns, state, facts, withoutKey: columns)
        )
        {
            return StatementVerdict.Refused("auto-increment-loses-index");
        }

        // 参照先のキー：参照する列とちょうど同じキーがほかに残らなければ断られる。標準でないキーの参照を許すサーバーでは、先頭に持つキーでよい
        var losesParent = state.ForeignKeys.Any(f =>
            SyncLossState.Same(f.ParentTable, table)
            && SyncLossState.StartsWith(columns, f.ParentColumns)
            && !others.Any(k => LeadsTo(k, f.ParentColumns))
        );
        // 子の端：外部キーの列を先頭に持つ索引がほかに残らなければ断られる
        var losesChild = state.ForeignKeys.Any(f =>
            SyncLossState.Same(f.ChildTable, table)
            && SyncLossState.StartsWith(columns, f.ChildColumns)
            && !others
                .Concat(facts.IndexesOf(table))
                .Any(k => SyncLossState.StartsWith(k, f.ChildColumns))
        );

        return losesParent || losesChild
            ? StatementVerdict.Refused("supports-foreign-key")
            : StatementVerdict.MayBeRefused(RemovalReason);

        bool LeadsTo(IReadOnlyList<string> key, IReadOnlyList<string> referenced) =>
            SyncLossState.StartsWith(key, referenced)
            && (facts.AllowsNonStandardKeys || key.Count == referenced.Count);
    }

    private static StatementVerdict JudgeAddKey(
        string dialect,
        string table,
        IReadOnlyList<string> columns,
        bool primary,
        SyncLossState state
    )
    {
        if (columns.Any(c => IsUnindexable(dialect, state.Column(table, c)?.Type ?? "")))
        {
            return StatementVerdict.Refused("unindexable-type");
        }

        if (columns.Count > (dialect == DialectNames.MySql ? 16 : 32))
        {
            return StatementVerdict.MayBeRefused("key-column-count");
        }

        if (
            dialect == DialectNames.MySql
            && columns.Sum(c => StringBytes(state.Column(table, c)?.Type ?? "")) > MySqlKeyBytes
        )
        {
            return StatementVerdict.MayBeRefused("length-limit");
        }

        if (primary && columns.Any(c => state.Column(table, c) is not { AllowsNull: false }))
        {
            return StatementVerdict.MayBeRefused("nullable-key-column");
        }

        if (
            columns.Any(c =>
                state.LiveColumn(table, c) is { } live
                && state.Column(table, c) is { } now
                && !IsFixedLength(live.Type)
                && IsFixedLength(now.Type)
            )
        )
        {
            return StatementVerdict.MayBeRefused("padding-in-key");
        }

        // DB に在ったキーの列を全部含めば、行の値は重ならない。Oracle は一部が NULL の組も比べるので、在ったキーの列が全部 NULL を許すなら、
        // 列の集合がちょうど同じときだけ数える（前の文が NOT NULL にした列は、その文が通っているので NULL の行が無い）
        var overLiveKey = state
            .LiveKeys(table)
            .Any(key =>
                key.All(c => columns.Contains(c, SyncLossState.Names))
                && (
                    dialect != DialectNames.Oracle
                    || key.Count == columns.Count
                    || key.Any(c =>
                        state.LiveColumn(table, c) is { AllowsNull: false }
                        || state.Column(table, c) is { AllowsNull: false }
                    )
                )
            );

        return !overLiveKey ? StatementVerdict.MayBeRefused("new-key")
            : dialect == DialectNames.Oracle
            && OracleKeyLength(table, columns, state) > OracleKeyBytes
            && !KeepsKeyLengths()
                ? StatementVerdict.MayBeRefused("length-limit")
            : StatementVerdict.Passes(BesideDates(dialect, "key-over-live-key", table, state));

        // 在る行の値が、ちょうど同じ列のキーに、同じ名前の型で入っていた
        bool KeepsKeyLengths() =>
            state.LiveKeys(table).Any(key => SyncLossState.SameSet(key, columns))
            && columns.All(c =>
                SyncColumnChangeRows.TypeName(state.LiveColumn(table, c)?.Type ?? "")
                == SyncColumnChangeRows.TypeName(state.Column(table, c)?.Type ?? "")
            );
    }

    private static StatementVerdict JudgeAddForeignKey(
        string dialect,
        AddForeignKeyStep add,
        SyncLossState state,
        SyncLossFacts facts
    )
    {
        var foreignKey = LossForeignKey.Of(add);

        if (
            (
                add.OnDelete == ForeignKeyReferentialAction.SetNull
                || add.OnUpdate == ForeignKeyReferentialAction.SetNull
            )
            && foreignKey.ChildColumns.Any(c =>
                state.Column(add.ChildTable, c) is { AllowsNull: false }
            )
            && dialect == DialectNames.MySql
        )
        {
            return StatementVerdict.Refused("set-null-on-not-null");
        }

        foreach (var pair in add.ColumnPairs)
        {
            var parent = state.Column(add.ParentTable, pair.ParentColumn)?.Type ?? "";
            var child = state.Column(add.ChildTable, pair.ChildColumn)?.Type ?? "";
            // Oracle は、同じ名前の型なら長さ・桁が違っても行のある表へ付く。MySQL は、違う型なら、行まで入ると測った文字列の組だけ
            var fits =
                dialect == DialectNames.Oracle
                    ? SyncColumnChangeRows.TypeName(parent) == SyncColumnChangeRows.TypeName(child)
                    : Squeeze(parent) == Squeeze(child)
                        || SyncPlanFuzzDialect.AcceptsRowsOfMySqlStringTypes(child, parent);

            // DB が今も持つ組（両端とも型を変えていない）は、型の綴りが違っても DB が受けている
            if (
                !fits
                && !(
                    state.HasLiveType(add.ParentTable, pair.ParentColumn)
                    && state.HasLiveType(add.ChildTable, pair.ChildColumn)
                    && state.LiveForeignKeys.Any(foreignKey.HasSameDefinition)
                )
            )
            {
                return StatementVerdict.MayBeRefused("foreign-key-types");
            }
        }

        if (
            !state
                .Keys(add.ParentTable)
                .Any(k =>
                    SyncLossState.SameSet(k, foreignKey.ParentColumns)
                    || dialect == DialectNames.MySql
                        && facts.AllowsNonStandardKeys
                        && SyncLossState.StartsWith(k, foreignKey.ParentColumns)
                )
        )
        {
            return StatementVerdict.MayBeRefused("no-candidate-key");
        }

        // MySQL は、支える索引が無ければ外部キーと同じ名前の索引を作る。同じ名前の一意制約の索引が在れば断る（1061）
        if (
            dialect == DialectNames.MySql
            && !state
                .Keys(add.ChildTable)
                .Concat(facts.IndexesOf(add.ChildTable))
                .Concat(
                    state
                        .ForeignKeys.Where(f => SyncLossState.Same(f.ChildTable, add.ChildTable))
                        .Select(f => f.ChildColumns)
                )
                .Any(k => SyncLossState.StartsWith(k, foreignKey.ChildColumns))
            && add.Name is { } name
            && state.UniqueNames(add.ChildTable).Contains(name, SyncLossState.Names)
        )
        {
            return StatementVerdict.Refused("index-name-taken");
        }

        var isLive = state.LiveForeignKeys.Any(foreignKey.HasSameDefinition);

        // 作ったばかりの表と、足したばかりの NULL の列には、断られる行が無い
        if (
            !isLive
            && !foreignKey.ChildColumns.Any(c =>
                state.LiveColumn(add.ChildTable, c) is null
                && (
                    state.Column(add.ChildTable, c) is { AllowsNull: true }
                    || !state.HasLiveTable(add.ChildTable)
                )
            )
        )
        {
            return StatementVerdict.MayBeRefused("new-foreign-key");
        }

        return dialect == DialectNames.MySql && HasUnusableDates(state, add.ChildTable)
                ? StatementVerdict.MayBeRefused("row-copy")
            : isLive ? StatementVerdict.Passes("live-foreign-key")
            : StatementVerdict.Passes("new-foreign-key-without-rows");
    }

    /// <summary>
    /// 索引を 1 つ外すと、<c>AUTO_INCREMENT</c> の列を先頭に持つ索引が表から無くなるか（MySQL は 1075 で断る）
    /// </summary>
    private static bool LosesAutoIncrementIndex(
        string table,
        IReadOnlyList<string> indexColumns,
        SyncLossState state,
        SyncLossFacts facts,
        IReadOnlyList<string>? withoutKey = null,
        DropForeignKeyStep? withoutForeignKey = null
    )
    {
        if (
            !facts.AutoIncrements.TryGetValue(table, out var column)
            || !SyncLossState.StartsWith(indexColumns, [column])
        )
        {
            return false;
        }

        var remaining = (
            withoutKey is null ? state.Keys(table) : state.OtherKeys(table, withoutKey)
        ).Concat(facts.IndexesOf(table));

        // 外部キーのために MySQL が作った索引（この外部キーのものを除く）
        remaining = remaining.Concat(
            state
                .ForeignKeys.Where(f =>
                    SyncLossState.Same(f.ChildTable, table)
                    && (
                        withoutForeignKey is null
                        || !LossForeignKey.Of(withoutForeignKey).HasSameDefinition(f)
                    )
                )
                .Select(f => f.ChildColumns)
        );
        return !remaining.Any(k => SyncLossState.StartsWith(k, [column]));
    }

    /// <summary>使えない日付（0000-00-00）を既に持ちうる日時の列があるか（同期の前から日時の列か、この同期が足した列。ほかの型から変えた列の値は、変える文が確かめている。この同期が作った表は行を持たない）</summary>
    private static bool HasDateColumn(SyncLossState state, string table) =>
        state.HasLiveTable(table)
        && state
            .ColumnsOf(table)
            .Any(c =>
                IsDate(c.Type)
                && (state.LiveColumn(table, c.Name) is not { } live || IsDate(live.Type))
            );

    /// <summary><see cref="HasDateColumn"/> のうち、NULL を許す列として足したばかりの列（値は全部 NULL）を除いても残るか</summary>
    private static bool HasUnusableDates(SyncLossState state, string table) =>
        state.HasLiveTable(table)
        && state
            .ColumnsOf(table)
            .Any(c =>
                IsDate(c.Type)
                && (state.LiveColumn(table, c.Name) is { } live ? IsDate(live.Type) : !c.AllowsNull)
            );

    private static bool IsDate(string type) =>
        SyncColumnChangeRows.TypeName(type) is "date" or "datetime" or "timestamp";

    private static bool IsInteger(string type) =>
        SyncColumnChangeRows.TypeName(type)
            is "tinyint"
                or "smallint"
                or "mediumint"
                or "int"
                or "bigint";

    /// <summary>MySQL で、同じ名前の可変長の型どうしで、長さを書くバイト数（255 バイトまでは 1、超えると 2）が同じか</summary>
    private static bool KeepsLengthBytes(string oldType, string newType) =>
        SyncColumnChangeRows.TypeName(newType) is "varchar" or "varbinary"
        && SyncColumnChangeRows.TypeName(oldType) == SyncColumnChangeRows.TypeName(newType)
        && StringBytes(oldType) > 255 == StringBytes(newType) > 255;

    /// <summary>MySQL で、値が残る型の変更なら、列を読む式（CHECK・計算列）の答えも残ると言い切れるか（同じ名前の型か、整数どうし）</summary>
    /// <remarks>選択肢の型を文字列へ変えると、数と比べる式の答えが番号から文字の値に変わる。</remarks>
    private static bool KeepsExpressions(string oldType, string newType) =>
        SyncColumnChangeRows.TypeName(oldType) == SyncColumnChangeRows.TypeName(newType)
        || IsInteger(oldType) && IsInteger(newType);

    /// <summary>長さの指定なしにはキーの列にできない型か（MySQL は索引にも）</summary>
    private static bool IsUnindexable(string dialect, string type) =>
        SyncColumnChangeRows.TypeName(type)
            is "tinytext"
                or "text"
                or "mediumtext"
                or "longtext"
                or "tinyblob"
                or "blob"
                or "mediumblob"
                or "longblob"
                or "json"
                or "geometry"
                or "point"
                or "clob"
                or "nclob"
                or "long"
                or "long raw"
        || dialect == DialectNames.Oracle
            && SyncColumnChangeRows.TypeName(type) == "timestamp with time zone";

    /// <summary>Oracle のキーの列の最大の長さの和（バイト。文字列とバイト列だけを数える）</summary>
    /// <param name="table">表</param>
    /// <param name="key">キーの列</param>
    /// <param name="state">文を当てる直前の状態</param>
    /// <param name="changed">この文が型を変える列（無ければ null）</param>
    /// <param name="newType">変えた後の型</param>
    private static int OracleKeyLength(
        string table,
        IReadOnlyList<string> key,
        SyncLossState state,
        string? changed = null,
        string? newType = null
    )
    {
        return key.Sum(c =>
            Bytes(
                changed is not null && SyncLossState.Same(c, changed)
                    ? newType!
                    : state.Column(table, c)?.Type ?? ""
            )
        );

        static int Bytes(string type)
        {
            var width = SyncColumnChangeRows.TypeName(type) switch
            {
                "char" or "varchar2" => type.Contains("CHAR)", StringComparison.OrdinalIgnoreCase)
                    ? 4
                    : 1,
                "nchar" or "nvarchar2" => 2,
                "raw" => 1,
                _ => 0,
            };
            return width == 0 ? 0 : width * NumbersOf(FormOf(type).Arguments).FirstOrDefault(1);
        }
    }

    private static bool IsFixedLength(string type) =>
        SyncColumnChangeRows.TypeName(type) is "char" or "binary" or "nchar";

    /// <summary>Oracle の型の名前から、文字列の型の頭の N を除いた名前</summary>
    private static string WithoutNational(string type) =>
        SyncColumnChangeRows.TypeName(type) switch
        {
            "nvarchar2" => "varchar2",
            "nchar" => "char",
            var name => name,
        };

    /// <summary>MySQL の文字列・バイト列の型が使う最大のバイト数（文字コードを書かない型は 1 文字 4 バイト。ほかの型は 0）</summary>
    private static int StringBytes(string type)
    {
        var name = SyncColumnChangeRows.TypeName(type);
        var width = name switch
        {
            "char" or "varchar" or "national varchar" or "nchar" or "nvarchar" => CharacterSet()
                .Match(type)
                .Groups[1]
                .Value.ToLowerInvariant() switch
            {
                "latin1" or "ascii" => 1,
                "sjis" or "gbk" or "ucs2" => 2,
                "utf8" or "utf8mb3" => 3,
                _ => 4,
            },
            "binary" or "varbinary" => 1,
            _ => 0,
        };
        var digits = Numbers().Match(type);
        return width == 0 ? 0
            : digits.Success ? width * int.Parse(digits.Value, CultureInfo.InvariantCulture)
            : width;
    }

    /// <summary>
    /// 型の変え方の形：前後の型の名前・引数の数・修飾語と、引数の大小（長さ・桁・整数部。選択肢の型は、前の選択肢を先頭に全部残すか、並びを変えて全部残すか）
    /// </summary>
    /// <remarks>値そのものは落とすので、<c>varchar(10)</c> → <c>varchar(20)</c> と <c>varchar(50)</c> → <c>varchar(80)</c> は同じ形になる。</remarks>
    public static string ShapeOf(string oldType, string newType)
    {
        var (oldForm, oldArguments) = FormOf(oldType);
        var (newForm, newArguments) = FormOf(newType);
        var relation = "";

        if (oldArguments.Contains('\'') || newArguments.Contains('\''))
        {
            relation =
                newArguments.StartsWith(oldArguments, StringComparison.Ordinal) ? "keeps members"
                : HasAllMembers(oldArguments, newArguments) ? "moves members"
                : "changes members";

            if (HasCaseTwins(newArguments))
            {
                relation += CaseTwins;
            }
        }
        else
        {
            var before = NumbersOf(oldArguments);
            var after = NumbersOf(newArguments);
            var compared = before
                .Zip(
                    after,
                    (o, n) =>
                        n > o ? "<"
                        : n < o ? ">"
                        : "="
                )
                .ToList();

            if (before.Count == 2 && after.Count == 2)
            {
                var (o, n) = (before[0] - before[1], after[0] - after[1]);
                compared.Add(
                    n > o ? "int<"
                    : n < o ? "int>"
                    : "int="
                );
            }

            // 文字の単位の長さは、UTF-16 の単位で数える各国語の型では 2 倍まで要る
            if (
                before.Count == 1
                && after.Count == 1
                && oldForm.EndsWith("(n char)", StringComparison.Ordinal)
                && newForm.StartsWith('n')
            )
            {
                compared.Add(after[0] >= 2 * before[0] ? "double" : "under double");
            }

            if (
                after.Count == 0
                && OmittedDigits(newForm) is { } omitted
                && (
                    before.Count != omitted.Length
                    || before.Zip(omitted).Any(p => p.First > p.Second)
                )
            )
            {
                compared.Add("over the default");
            }

            relation = string.Join(",", compared);
        }

        return $"{oldForm} -> {newForm} [{relation}]{(ExceedsTypeLimit(newType) ? " over the limit" : "")}";
    }

    /// <summary>桁を省いた Oracle の時刻と期間の型の桁（桁を持たない型・ほかの型は null）</summary>
    private static int[]? OmittedDigits(string form) =>
        form.StartsWith("timestamp", StringComparison.Ordinal) ? [6]
        : form == "interval day to second" ? [2, 6]
        : form == "interval year to month" ? [2]
        : null;

    /// <summary>型 1 つの形（<see cref="ShapeOf(string, string)"/> の片側）</summary>
    public static string ShapeOf(string type)
    {
        var (form, arguments) = FormOf(type);
        return form
            + (HasCaseTwins(arguments) ? CaseTwins : "")
            + (ExceedsTypeLimit(type) ? " over the limit" : "");
    }

    /// <summary>大文字小文字だけが違う選択肢を持つ形の印</summary>
    private const string CaseTwins = ", case twins";

    /// <summary>入らない値がありうると分かっている縮め方の理由（同じ名前の型のまま、長さか桁を縮める。どちらでもなければ null）</summary>
    /// <remarks>
    /// <c>float</c>・<c>double</c> は、符号を変えずに桁だけを縮める変更では値を確かめないので、符号も変えるときだけ数える。
    /// </remarks>
    private static string? NarrowingReason(string oldType, string newType)
    {
        var name = SyncColumnChangeRows.TypeName(oldType);

        if (name != SyncColumnChangeRows.TypeName(newType) || newType.Contains('*'))
        {
            return null;
        }

        var before = NumbersOf(FormOf(oldType).Arguments);
        var after = NumbersOf(FormOf(newType).Arguments);

        switch (name)
        {
            case "text" or "blob":
                return after.Count > 0 && (before.Count == 0 || after[0] < before[0])
                    ? "narrowed-length"
                    : null;
            case "char"
            or "varchar"
            or "binary"
            or "varbinary"
            or "varchar2"
            or "nchar"
            or "nvarchar2"
            or "raw":
                return after.Count > 0 && before.Count > 0 && after[0] < before[0]
                    ? "narrowed-length"
                    : null;
            case "decimal" or "number":
                return
                    after.Count > 0
                    && (
                        before.Count == 0
                        || Digits(after) < Digits(before)
                        || after.Skip(1).FirstOrDefault() < before.Skip(1).FirstOrDefault()
                    )
                    ? "narrowed-digits"
                    : null;
            case "float" or "double":
                return
                    after.Count == 2
                    && (before.Count == 0 || Digits(after) < Digits(before))
                    && IsUnsigned(oldType)
                    && !IsUnsigned(newType)
                    ? "narrowed-digits"
                    : null;
            default:
                return null;
        }

        static int Digits(List<int> arguments) =>
            arguments[0] - (arguments.Count > 1 ? arguments[1] : 0);

        static bool IsUnsigned(string type) =>
            type.Contains("unsigned", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>前の選択肢が、並びを問わず全部残るか（どちらも選択肢の並びのとき）</summary>
    private static bool HasAllMembers(string oldMembers, string newMembers) =>
        oldMembers.Contains('\'')
        && Members(oldMembers).ToHashSet(StringComparer.Ordinal).IsSubsetOf(Members(newMembers));

    private static IEnumerable<string> Members(string arguments) =>
        arguments.Split(',').Select(m => m.Trim());

    /// <summary>大文字小文字だけが違う選択肢を持つか（DB の既定の照合順序は同じ選択肢とみなして断る。選択肢でない引数は false）</summary>
    private static bool HasCaseTwins(string members)
    {
        if (!members.Contains('\''))
        {
            return false;
        }

        var values = Members(members).ToList();
        return values.Distinct(StringComparer.OrdinalIgnoreCase).Count() < values.Count;
    }

    /// <summary>型の 1 つ目の引数が、DB の受ける上限を超えるか（DB の文書の上限を手で書く）</summary>
    private static bool ExceedsTypeLimit(string type)
    {
        var open = type.IndexOf('(', StringComparison.Ordinal);
        var limit = SyncColumnChangeRows.TypeName(type) switch
        {
            "bit" => 64,
            "decimal" => 65,
            "char" when type.StartsWith("CHAR", StringComparison.Ordinal) => 2000,
            "char" or "binary" => 255,
            "time" or "datetime" => 6,
            "timestamp" when type.StartsWith("timestamp", StringComparison.Ordinal) => 6,
            "number" => 38,
            "float" when type.StartsWith("FLOAT", StringComparison.Ordinal) => 126,
            "varchar2" => 4000,
            "nchar" => 1000,
            "nvarchar2" or "raw" => 2000,
            "timestamp" or "timestamp with time zone" or "timestamp with local time zone" => 9,
            _ => int.MaxValue,
        };
        return open >= 0 && NumbersOf(type[open..]).FirstOrDefault() > limit;
    }

    private static List<int> NumbersOf(string arguments) =>
        [
            .. Numbers()
                .Matches(arguments)
                .Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)),
        ];

    /// <summary>型の名前・引数の数・修飾語（引数の値を落とした綴り）と、引数の文字列</summary>
    private static (string Form, string Arguments) FormOf(string type)
    {
        var open = type.IndexOf('(', StringComparison.Ordinal);
        var close = type.LastIndexOf(')');

        if (open < 0 || close < open)
        {
            return (Squeeze(type), "");
        }

        var arguments = type[(open + 1)..close];
        var count = arguments.Contains('\'')
            ? "members"
            : string.Join(",", arguments.Split(',').Select(a => Numbers().Replace(a.Trim(), "n")));
        return (Squeeze($"{type[..open]}({count}){type[(close + 1)..]}"), arguments);
    }

    private static string Squeeze(string type) =>
        Spaces().Replace(type.Trim(), " ").ToLowerInvariant();

    [GeneratedRegex("-?[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    [GeneratedRegex(
        @"(?:character\s+set|charset)\s+(\w+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex CharacterSet();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
