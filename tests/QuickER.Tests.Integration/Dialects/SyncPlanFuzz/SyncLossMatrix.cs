using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>DB に在って図に入らない物（計画は知らないか、一部しか知らない）</summary>
internal enum LossHidden
{
    /// <summary>無い</summary>
    None,

    /// <summary>2 列を読む CHECK</summary>
    MultiColumnCheck,

    /// <summary>1 列を読む CHECK</summary>
    SingleColumnCheck,

    /// <summary>列から取込の範囲の外の表へ出る外部キー</summary>
    OutsideForeignKey,

    /// <summary>取込の範囲の外の表から参照されている</summary>
    InboundForeignKey,

    /// <summary><c>serial</c> と書いた列（DB は一意な索引を自分で付け、図には書いていない）</summary>
    SerialIndex,

    /// <summary>手で作った <c>AUTO_INCREMENT</c> の列と、それを支える一意制約 1 つ</summary>
    AutoIncrementUnique,

    /// <summary>手で作った <c>AUTO_INCREMENT</c> の列と、それを支える一意制約 2 つ（片方は列が 1 つ多い）</summary>
    AutoIncrementTwoUniques,

    /// <summary>外部キーのために DB が作った索引だけが支える <c>AUTO_INCREMENT</c> の列</summary>
    AutoIncrementOnForeignKeyIndex,

    /// <summary>外部キーと同じ名前の一意制約（別の列）</summary>
    UniqueNamedLikeForeignKey,

    /// <summary>標準でないキー（先頭の列だけが合う索引）への参照を許すサーバー</summary>
    NonStandardKeyReference,

    /// <summary>一意でない索引</summary>
    PlainIndex,

    /// <summary>カタログが定義を元の文字で返さない列</summary>
    UnreadableDefinition,

    /// <summary>カタログが返した既定値の式を、元の式へ戻せない列</summary>
    UnreadableExpression,

    /// <summary>列を読む計算列</summary>
    ComputedColumn,

    /// <summary>列を読む計算列と、その計算列を読む計算列（ほかの 3 方言は、計算列の式に計算列を書けない）</summary>
    ComputedColumnChain,

    /// <summary>1 行の大きさが上限に近い表</summary>
    NearRowLimit,

    /// <summary>既定値が使えない日付 0000-00-00 の列（表のどの列を変える文も断られる）</summary>
    UnusableDateDefault,

    /// <summary>これから作る表と同じ名前のビュー</summary>
    ViewNamedLikeNewTable,

    /// <summary>これから作る表と同じ名前のシーケンス（Oracle。取込は知らせない）</summary>
    SequenceNamedLikeNewTable,
}

/// <summary>外部キーなどを外している間に流す文（同期の変更の種類）</summary>
internal enum LossStatement
{
    /// <summary>列を消す</summary>
    DropColumn,

    /// <summary>列の型を広げる</summary>
    ChangeType,

    /// <summary>列を NOT NULL にする</summary>
    MakeNotNull,

    /// <summary>一意制約を消す</summary>
    DropUnique,

    /// <summary>主キーへ列を足す</summary>
    ChangePrimaryKey,

    /// <summary>NULL 許容の列を足す</summary>
    AddColumn,

    /// <summary>NOT NULL の列を足す（Oracle は行のある表で断り、MySQL の日時の列は後ろの文を断らせる）</summary>
    AddNotNullColumn,

    /// <summary>列の説明を変える</summary>
    Describe,

    /// <summary>列の順を変える</summary>
    Reorder,

    /// <summary>別の外部キーの参照アクションを変える</summary>
    ChangeAction,

    /// <summary>表を足す</summary>
    CreateTable,

    /// <summary>表を消す</summary>
    DropTable,

    /// <summary>外部キーを足す</summary>
    AddForeignKey,

    /// <summary>一意制約を足す</summary>
    AddUnique,

    /// <summary>主キーの無い表へ主キーを足す</summary>
    AddPrimaryKey,
}

/// <summary>途中で断られると消えたまま残りうる制約と、その外し方</summary>
internal enum LossVictim
{
    /// <summary>参照アクションを変える外部キー（1 つの項目が外して付け直す）</summary>
    RebuiltForeignKey,

    /// <summary>名前だけを変えた外部キー（削除と追加の 2 項目）</summary>
    RenamedForeignKey,

    /// <summary>参照する列を変える外部キー（1 つの項目が外して付け直し、付け直しは在る行の値で断られうる）</summary>
    RepointedForeignKey,

    /// <summary>列の並びを変える一意制約（1 つの項目が外して付け直す。名前だけの変更は差分に出ない）</summary>
    RebuiltUnique,

    /// <summary>構成列を変える主キー</summary>
    PrimaryKey,
}

/// <summary>計画が先頭へ移す文</summary>
internal enum LossMoveFirst
{
    /// <summary>無い</summary>
    None,

    /// <summary>DB が必ず断る文</summary>
    Certain,

    /// <summary>断られるとみなす文</summary>
    Presumed,

    /// <summary>残す外部キーを支えるキーを全部外す組（後ろで付け直すキーの削除を 1 つ含む）</summary>
    KeyGroup,
}

/// <summary>行列の 1 ケース</summary>
/// <param name="Dialect">方言</param>
/// <param name="Hidden">図に入らない物</param>
/// <param name="Statement">流す文</param>
/// <param name="Victim">消えうる制約</param>
/// <param name="MoveFirst">前寄せ</param>
internal sealed record SyncLossCase(
    string Dialect,
    LossHidden Hidden,
    LossStatement Statement,
    LossVictim Victim,
    LossMoveFirst MoveFirst
)
{
    /// <summary>組の Id</summary>
    public string Id => $"{Dialect}/{Hidden}/{Statement}/{Victim}/{MoveFirst}";
}

/// <summary>ケースを計画にした結果</summary>
/// <param name="Case">ケース</param>
/// <param name="Live">DB の今の図</param>
/// <param name="Plan">計画</param>
/// <param name="Script">同期スクリプト</param>
/// <param name="Losses">規則が見つけた形</param>
/// <param name="Verdicts">計画の文ごとの答え（DDL を文ごとに確定する方言だけ。DDL を流さない所を除く）</param>
internal sealed record SyncLossOutcome(
    SyncLossCase Case,
    ExpectationSchema Live,
    SyncPlan Plan,
    string Script,
    IReadOnlyList<SyncLoss> Losses,
    IReadOnlyList<StatementKey> Verdicts
);

/// <summary>「DB に在って図に入らない物 × 流す文 × 消えうる制約」の行列（DB に触れない）</summary>
/// <remarks>
/// <para>
/// 図に入らない物は、表 <c>eo</c> の列 <c>a</c> に付ける。流す文も同じ列を変え、消えうる制約は同じ計画の中で外して付け直す。
/// 製品の計画へは、取込が持ち帰る事実だけを渡す（持ち帰らない物は <see cref="SyncLossFacts"/> にだけ書く）。
/// </para>
/// <para>
/// 使えない既定値の列だけは、消えうる制約を別の表 <c>vo</c> に置く。同じ表に置くと、制約を外す文が先に断られて何も消えない。
/// </para>
/// <para>
/// トリガーとビューは水準に持たない。列の変更も削除も断らせないことを、文だけを流す行（<c>alter-trigger</c>・<c>drop-column-view</c> など）が
/// 実 DB で確かめている。
/// </para>
/// </remarks>
internal static class SyncLossMatrix
{
    private const string Emoji = "\U0001F600";

    /// <summary>作れる組の全部</summary>
    public static IEnumerable<SyncLossCase> Cases() =>
        from dialect in DialectNames.All
        from hidden in Enum.GetValues<LossHidden>()
        from statement in Enum.GetValues<LossStatement>()
        from victim in Enum.GetValues<LossVictim>()
        from moveFirst in Enum.GetValues<LossMoveFirst>()
        let built = new SyncLossCase(dialect, hidden, statement, victim, moveFirst)
        where InvalidReason(built) is null
        select built;

    /// <summary>作れない組の理由（作れるなら null）</summary>
    public static string? InvalidReason(SyncLossCase c)
    {
        var mySql = c.Dialect == DialectNames.MySql;

        if (c.Dialect == DialectNames.Sqlite)
        {
            return "表を作り直す方言で、文を順に当てない";
        }

        if (
            !SyncPassingStatements.CommitsEachStatement.Contains(c.Dialect)
            && c is not { Hidden: LossHidden.ComputedColumn, Statement: LossStatement.DropColumn }
        )
        {
            return "DDL を全部取り消せる方言。途中で断られても制約は残るので、文の順の規則（計算列）だけを見る";
        }

        if (
            !mySql
            && (
                c.Hidden
                    is LossHidden.SerialIndex
                        or LossHidden.AutoIncrementUnique
                        or LossHidden.AutoIncrementTwoUniques
                        or LossHidden.AutoIncrementOnForeignKeyIndex
                        or LossHidden.UniqueNamedLikeForeignKey
                        or LossHidden.NonStandardKeyReference
                        or LossHidden.UnreadableDefinition
                        or LossHidden.UnreadableExpression
                        or LossHidden.ComputedColumnChain
                        or LossHidden.NearRowLimit
                        or LossHidden.UnusableDateDefault
                || c.Statement == LossStatement.Reorder
            )
        )
        {
            return "MySQL だけが持つ物か、MySQL だけが流す文";
        }

        if (c is { Statement: LossStatement.AddNotNullColumn, Hidden: not LossHidden.None })
        {
            return "図に入らない物の断り方は、足す列の NULL の可否に依らない（AddColumn の組が見る）";
        }

        if (c is { Victim: LossVictim.RepointedForeignKey, Hidden: not LossHidden.None })
        {
            return "図に入らない物の断り方は、付け直す外部キーの定義に依らない（RebuiltForeignKey の組が見る）";
        }

        if (mySql && c.Hidden == LossHidden.SequenceNamedLikeNewTable)
        {
            return "MySQL はシーケンスを持たない";
        }

        // 図に入らない物が文に関わらない組は、物の無い組と同じ計画になる
        var relates = c.Hidden switch
        {
            LossHidden.None => true,
            LossHidden.MultiColumnCheck
            or LossHidden.SingleColumnCheck
            or LossHidden.OutsideForeignKey
            or LossHidden.PlainIndex => c.Statement
                is LossStatement.DropColumn
                    or LossStatement.ChangeType
                    or LossStatement.MakeNotNull
                    or LossStatement.Describe
                    or LossStatement.Reorder,
            LossHidden.ComputedColumn => c.Statement
                is LossStatement.DropColumn
                    or LossStatement.ChangeType
                    or LossStatement.MakeNotNull,
            // 列だけの変更は、計算列 1 つの組が見る
            LossHidden.ComputedColumnChain => c.Statement is LossStatement.DropColumn,
            LossHidden.InboundForeignKey => c.Statement
                is LossStatement.DropTable
                    or LossStatement.ChangePrimaryKey
                    or LossStatement.ChangeType
                    or LossStatement.DropUnique
                    or LossStatement.DropColumn,
            LossHidden.SerialIndex
            or LossHidden.AutoIncrementUnique
            or LossHidden.AutoIncrementTwoUniques => c.Statement
                is LossStatement.DropUnique
                    or LossStatement.DropColumn,
            LossHidden.AutoIncrementOnForeignKeyIndex => c.Statement
                is LossStatement.ChangeAction
                    or LossStatement.ChangeType,
            LossHidden.UniqueNamedLikeForeignKey or LossHidden.NonStandardKeyReference =>
                c.Statement is LossStatement.DropUnique,
            LossHidden.UnreadableDefinition => c.Statement
                is LossStatement.DropColumn
                    or LossStatement.MakeNotNull
                    or LossStatement.ChangePrimaryKey
                    or LossStatement.Describe
                    or LossStatement.Reorder
                    or LossStatement.CreateTable
                    or LossStatement.AddColumn,
            // 列の削除・表と列の追加は式を書き直さない（読めない選択肢の組が見る）
            LossHidden.UnreadableExpression => c.Statement
                is LossStatement.ChangeType
                    or LossStatement.MakeNotNull
                    or LossStatement.ChangePrimaryKey
                    or LossStatement.Describe
                    or LossStatement.Reorder,
            LossHidden.NearRowLimit => c.Statement
                is LossStatement.AddColumn
                    or LossStatement.ChangeType,
            // 既定値を持つ表 eo を変える文
            LossHidden.UnusableDateDefault => c.Statement
                is not (
                    LossStatement.CreateTable
                    or LossStatement.DropTable
                    or LossStatement.AddPrimaryKey
                ),
            LossHidden.ViewNamedLikeNewTable or LossHidden.SequenceNamedLikeNewTable => c.Statement
                is LossStatement.CreateTable,
            _ => throw new ArgumentOutOfRangeException(nameof(c), c.Hidden, null),
        };

        return relates ? null : "図に入らない物が、流す文に関わらない";
    }

    /// <summary>1 ケースを計画にして、規則に掛ける</summary>
    public static SyncLossOutcome Run(SyncLossCase c)
    {
        var (world, facts) = Build(c);
        return Plan(c, world, facts);
    }

    /// <summary>1 ケースの図の組と、DB の事実を組む</summary>
    public static (ExpectationWorld World, SyncLossFacts Facts) Build(SyncLossCase c)
    {
        var world = new ExpectationWorld(c.Dialect, SyncPlanExpectationCapabilities.Get(c.Dialect));
        var facts = new SyncLossFacts();
        new Builder(c, facts).Build(world.Live, world.Target);
        return (world, facts);
    }

    /// <summary>消えうる制約を置く表</summary>
    public static string VictimTable(LossHidden hidden) =>
        hidden == LossHidden.UnusableDateDefault ? "vo" : "eo";

    /// <summary>図の組から計画を作り、規則に掛ける（全部の項目を選ぶ）</summary>
    public static SyncLossOutcome Plan(SyncLossCase c, ExpectationWorld world, SyncLossFacts facts)
    {
        var items = new SchemaDiffService()
            .Compute(
                world.Live.Entities,
                world.Live.Relationships,
                world.Target.Entities,
                world.Target.Relationships,
                world.Capabilities,
                world.Live.AutoIncrementColumns
            )
            .Items;

        foreach (var item in items)
        {
            item.IsSelected = true;
        }

        var full = world.LiveContext();
        var context = new SyncPlanContext
        {
            LiveEntities = full.LiveEntities,
            LiveRelationships = full.LiveRelationships,
            ForeignKeyBindings = full.ForeignKeyBindings,
            VirtualGeneratedColumns = full.VirtualGeneratedColumns,
            IndexLeadingColumns = full.IndexLeadingColumns,
            UnmodeledConstraintNames = full.UnmodeledConstraintNames,
            UnmodeledConstraints = full.UnmodeledConstraints,
            ColumnByteLengths = full.ColumnByteLengths,
            ColumnDefaults =
            [
                .. facts.UnusableDateDefaults.Select(d => new SchemaColumnDefault(
                    d.Table,
                    d.Column,
                    "0000-00-00"
                )),
            ],
            ImportWarnings =
            [
                .. facts.OtherObjects.Select(name => new SchemaImportWarning(
                    SchemaImportWarningKind.ViewExcluded,
                    name
                )),
            ],
            ColumnRewriteCheck =
                c.Dialect == DialectNames.MySql
                    ? new MySqlColumnRewriteCheck(
                        facts.UnreadableColumns,
                        facts.UnreadableExpressions
                    )
                    : null,
        };
        var plan = new SyncPlanner().BuildPlan(items, world.Capabilities, context);
        var script = SyncPlanExpectationCapabilities
            .Provider(c.Dialect)
            .SyncScriptBuilder.Build(plan);
        return new SyncLossOutcome(
            c,
            world.Live,
            plan,
            script,
            [
                .. SyncPlanLossRules.Evaluate(
                    c.Dialect,
                    world.Live.Entities,
                    world.Live.Relationships,
                    plan,
                    SyncDetachNoticeText.Of(c.Dialect, world, plan),
                    script,
                    facts
                ),
                .. SyncDetachNoticeRelation.Run(c.Dialect, world, items, plan).Losses,
            ],
            SyncPassingStatements.CommitsEachStatement.Contains(c.Dialect)
                ?
                [
                    .. SyncPlanLossRules
                        .Walk(
                            c.Dialect,
                            plan,
                            new SyncLossState(world.Live.Entities, world.Live.Relationships),
                            facts
                        )
                        .Where(w => w.Verdict.Reason.Length > 0)
                        .Select(w => new StatementKey(
                            c.Dialect,
                            w.AfterFirstDdl
                                ? SyncPassingStatements.AfterDropForeignKey
                                : SyncPlanLossRules.KindOf(plan.Steps[w.Index]),
                            w.Verdict.Answer,
                            w.Verdict.Reason
                        )),
                ]
                : []
        );
    }

    /// <summary>整数の型</summary>
    public static string Int(string dialect) =>
        dialect switch
        {
            DialectNames.Oracle => "NUMBER(10)",
            DialectNames.PostgreSql => "integer",
            _ => "int",
        };

    /// <summary>1 ケースの図を組む部品</summary>
    private sealed class Builder(SyncLossCase c, SyncLossFacts facts)
    {
        private readonly bool _oracle = c.Dialect == DialectNames.Oracle;
        private readonly string _int = Int(c.Dialect);
        private readonly string _wide = c.Dialect == DialectNames.Oracle ? "NUMBER(19)" : "bigint";

        /// <summary>消えうる制約を置く表</summary>
        private readonly string _victimTable = VictimTable(c.Hidden);

        /// <summary>DB の今の図を組み、写しへ変更を当てる</summary>
        public void Build(S live, S target)
        {
            BuildLive(live);
            target.CopyFrom(live, preserveIds: false);
            ApplyVictim(target);
            ApplyStatement(target);
            ApplyMoveFirst(target);
        }

        private void BuildLive(S s)
        {
            s.Table("ep", S.Pk("id", _int));
            var a =
                c.Statement == LossStatement.MakeNotNull
                    ? S.Nullable("a", _int)
                    : S.NotNull("a", _int);
            s.Table(
                "eo",
                S.Pk("id", _int),
                S.NotNull("pid", _int),
                a,
                S.NotNull("b", _int),
                S.NotNull("u", _int)
            );

            if (_victimTable != "eo")
            {
                s.Table(
                    _victimTable,
                    S.Pk("id", _int),
                    S.NotNull("pid", _int),
                    S.NotNull("u", _int)
                );
            }

            if (
                c.Victim
                is LossVictim.RebuiltForeignKey
                    or LossVictim.RenamedForeignKey
                    or LossVictim.RepointedForeignKey
            )
            {
                s.Fk("ep", _victimTable, "fk_e", ("id", "pid"));
            }

            if (c.Victim == LossVictim.RebuiltUnique)
            {
                s.Unique(_victimTable, "uq_e", "u", "pid");
            }

            switch (c.Statement)
            {
                case LossStatement.DropUnique
                    when c.Hidden
                        is not (
                            LossHidden.UniqueNamedLikeForeignKey
                            or LossHidden.NonStandardKeyReference
                        ):
                    s.Unique("eo", c.Hidden == LossHidden.SerialIndex ? "a" : "uq_s", "a");

                    if (c.Hidden == LossHidden.AutoIncrementTwoUniques)
                    {
                        s.Unique("eo", "uq_t", "a", "b");
                    }

                    break;
                case LossStatement.ChangeAction:
                    s.Table("sp", S.Pk("id", _int));
                    s.Fk("sp", "eo", "fk_s", ("id", "a"));
                    break;
                case LossStatement.DropTable:
                    s.Table("gone", S.Pk("id", _int));
                    break;
                case LossStatement.AddForeignKey:
                    s.Table("ap", S.Pk("id", _int));
                    break;
                case LossStatement.AddPrimaryKey:
                    s.Table("np", S.NotNull("id", _int), S.NotNull("v", _int));
                    break;
            }

            AddHidden(s);

            // 先頭へ移す文の材料（残す外部キーの両端）
            if (c.MoveFirst == LossMoveFirst.Certain)
            {
                s.Table("kp", S.Pk("id", _int));
                s.Table("kc", S.Pk("id", _int), S.NotNull("k", _int));
                s.Fk("kp", "kc", "fk_k", ("id", "k"));
            }
            else if (c.MoveFirst == LossMoveFirst.Presumed)
            {
                if (_oracle)
                {
                    // RAW の親に NUMBER の子は、測っていない系統の組
                    s.Table("kp", S.Pk("t", "RAW(4)"));
                    s.Table("kq", S.Pk("t", "RAW(4)"));
                    s.Table("kc", S.Pk("id", _int), S.NotNull("x", "RAW(4)"));
                    s.Fk("kp", "kc", "fk_k", ("t", "x"));
                    s.Fk("kq", "kc", "fk_q", ("t", "x"));
                }
                else
                {
                    s.Table("kp", S.Pk("k", "varbinary(10)"));
                    s.Table("kq", S.Pk("x", "binary(10)"), S.Pk("y", _int));
                    s.Table(
                        "kc",
                        S.Pk("id", _int),
                        S.NotNull("x", "binary(10)"),
                        S.NotNull("y", _int)
                    );
                    s.Fk("kp", "kc", "fk_k", ("k", "x"));
                    s.Fk("kq", "kc", "fk_q", ("x", "x"), ("y", "y"));
                    s.Unique("kc", "uq_k", "x", "y");
                }
            }
            else if (c.MoveFirst == LossMoveFirst.KeyGroup)
            {
                var type = _oracle ? "VARCHAR2(10 CHAR)" : _int;
                // 支えるキーが 2 つ：Oracle は主キー (a, b) と一意制約 (b, a)、MySQL は同じ並びの一意制約 2 つ
                s.Table(
                    "kp",
                    _oracle ? S.Pk("a", _int) : S.NotNull("a", _int),
                    _oracle ? S.Pk("b", type) : S.NotNull("b", type),
                    S.NotNull("c", _int)
                );

                if (_oracle)
                {
                    s.Unique("kp", "uq_kb", "b", "a");
                }
                else
                {
                    s.Unique("kp", "uq_ka", "a", "b");
                    s.Unique("kp", "uq_kb", "a", "b");
                }

                s.Table("kc", S.Pk("id", _int), S.NotNull("ca", _int), S.NotNull("cb", type));
                s.Fk("kp", "kc", "fk_k", ("a", "ca"), ("b", "cb"));
            }
        }

        private void AddHidden(S s)
        {
            switch (c.Hidden)
            {
                case LossHidden.None:
                    break;
                case LossHidden.MultiColumnCheck:
                    facts.Checks.Add(("eo", ["a", "b"]));
                    break;
                case LossHidden.SingleColumnCheck:
                    facts.Checks.Add(("eo", ["a"]));
                    break;
                case LossHidden.OutsideForeignKey:
                    facts.OutsideForeignKeys.Add(("eo", ["a"]));
                    s.ExcludedConstraints.Add(
                        new SchemaImportWarning(
                            SchemaImportWarningKind.ForeignKeyOutsideScope,
                            "eo",
                            "fk_out",
                            "outside.x"
                        )
                    );
                    break;
                case LossHidden.InboundForeignKey:
                    var (referenced, key) = c.Statement switch
                    {
                        LossStatement.DropTable => ("gone", "id"),
                        LossStatement.ChangePrimaryKey => ("eo", "id"),
                        _ => ("eo", "a"),
                    };

                    // 参照される列のキー（一意制約を消す組は、消す一意制約が支える）
                    if (c.Statement is LossStatement.ChangeType or LossStatement.DropColumn)
                    {
                        s.Unique("eo", "uq_in", "a");
                    }

                    facts.InboundForeignKeys.Add((referenced, [key]));
                    s.HiddenConstraints.Add(
                        HiddenConstraint.ForeignKey("ox", "fk_in", ["x"], referenced, [key]) with
                        {
                            OutsideSchema = "outside",
                        }
                    );
                    break;
                case LossHidden.SerialIndex:
                case LossHidden.AutoIncrementUnique:
                case LossHidden.AutoIncrementTwoUniques:
                    s.Col("eo", "a").IsIdentity = true;
                    facts.AutoIncrements["eo"] = "a";
                    s.AutoIncrementColumns.Add(
                        new SchemaAutoIncrementColumn(
                            "eo",
                            "a",
                            c.Hidden switch
                            {
                                LossHidden.SerialIndex => ["a"],
                                LossHidden.AutoIncrementUnique => ["uq_s"],
                                _ => ["uq_s", "uq_t"],
                            }
                        )
                    );

                    if (c.Statement == LossStatement.DropColumn)
                    {
                        s.Unique("eo", c.Hidden == LossHidden.SerialIndex ? "a" : "uq_s", "a");

                        if (c.Hidden == LossHidden.AutoIncrementTwoUniques)
                        {
                            s.Unique("eo", "uq_t", "a", "b");
                        }
                    }

                    break;
                case LossHidden.AutoIncrementOnForeignKeyIndex:
                    s.Col("eo", "a").IsIdentity = true;
                    facts.AutoIncrements["eo"] = "a";
                    s.AutoIncrementColumns.Add(new SchemaAutoIncrementColumn("eo", "a", ["fk_s"]));

                    if (c.Statement != LossStatement.ChangeAction)
                    {
                        s.Table("sp", S.Pk("id", _int));
                        s.Fk("sp", "eo", "fk_s", ("id", "a"));
                    }

                    break;
                case LossHidden.UniqueNamedLikeForeignKey:
                    s.Table("sp", S.Pk("id", _int));
                    s.Unique("eo", "n1", "b");
                    s.Unique("eo", "uq_s", "a", "u");
                    s.Fk("sp", "eo", "n1", ("id", "a"));
                    break;
                case LossHidden.NonStandardKeyReference:
                    facts.AllowsNonStandardKeys = true;
                    s.Table("rp", S.Pk("id", _int), S.NotNull("a", _int), S.NotNull("b", _int));
                    s.Unique("rp", "uq_ab", "a", "b");
                    s.Unique("rp", "uq_abx", "a", "b", "id");
                    s.Table("rc", S.Pk("id", _int), S.NotNull("a", _int), S.NotNull("b", _int));
                    s.Fk("rp", "rc", "fk_r", ("a", "a"), ("b", "b"));
                    break;
                case LossHidden.PlainIndex:
                    facts.Indexes.Add(("eo", ["a"]));
                    s.UnimportedIndex("eo", "a");
                    break;
                case LossHidden.UnreadableDefinition:
                    if (c.Statement is LossStatement.CreateTable or LossStatement.AddColumn)
                    {
                        break;
                    }

                    var column = s.Col("eo", "a");
                    column.DataType = "enum('?','b')";
                    column.IsNullable =
                        c.Statement is LossStatement.ChangePrimaryKey or LossStatement.MakeNotNull;
                    facts.UnreadableColumns.Add(("eo", "a", column.DataType));
                    break;
                case LossHidden.UnreadableExpression:
                    s.Col("eo", "a").IsNullable =
                        c.Statement is LossStatement.ChangePrimaryKey or LossStatement.MakeNotNull;
                    facts.UnreadableExpressions.Add(("eo", "a", "concat(_latin1 0xE9)"));
                    break;
                case LossHidden.ComputedColumn:
                    AddComputed(s, "total", "a");
                    break;
                case LossHidden.ComputedColumnChain:
                    // MySQL の計算列は、自分より前に定義した計算列だけを読める
                    AddComputed(s, "total", "a");
                    AddComputed(s, "grand", "total");
                    break;
                case LossHidden.NearRowLimit:
                    for (var i = 1; i <= 31; i++)
                    {
                        s["eo"].Columns.Add(S.NotNull($"w{i}", "binary(255)"));
                    }

                    facts.TablesNearRowLimit.Add("eo");
                    break;
                case LossHidden.UnusableDateDefault:
                    s["eo"].Columns.Add(S.NotNull("d", "date"));
                    facts.UnusableDateDefaults.Add(("eo", "d"));
                    break;
                case LossHidden.ViewNamedLikeNewTable:
                    facts.OtherObjects.Add("fresh");
                    break;
                case LossHidden.SequenceNamedLikeNewTable:
                    facts.UnreportedObjects.Add("fresh");
                    break;
                default:
                    throw new InvalidOperationException(c.Hidden.ToString());
            }
        }

        /// <summary>表 <c>eo</c> の最後へ、列 1 つを読む計算列を足す</summary>
        private void AddComputed(S s, string name, string source)
        {
            var computed = S.Nullable(name, _int);
            computed.IsComputed = true;
            s["eo"].Columns.Add(computed);
            facts.Computed.Add(("eo", name, [source]));
        }

        private void ApplyVictim(S s)
        {
            switch (c.Victim)
            {
                case LossVictim.RebuiltForeignKey:
                    s.Relationships.Single(r => r.ConstraintName == "fk_e").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                    break;
                case LossVictim.RenamedForeignKey:
                    s.Relationships.Single(r => r.ConstraintName == "fk_e").ConstraintName =
                        "fk_e2";
                    break;
                case LossVictim.RepointedForeignKey:
                    s.Relationships.RemoveAll(r => r.ConstraintName == "fk_e");
                    s.Fk("ep", _victimTable, "fk_e", ("id", "u"));
                    break;
                case LossVictim.RebuiltUnique:
                    s[_victimTable]
                        .UniqueConstraints.Single(u => u.Name == "uq_e")
                        .ColumnIds.Reverse();
                    break;
                case LossVictim.PrimaryKey:
                    s.Col(_victimTable, "u").IsPrimaryKey = true;
                    break;
                default:
                    throw new InvalidOperationException(c.Victim.ToString());
            }
        }

        private void ApplyStatement(S s)
        {
            var eo = s["eo"];

            switch (c.Statement)
            {
                case LossStatement.DropColumn:
                    // 計算列は、読む列と一緒に消す
                    if (c.Hidden is LossHidden.ComputedColumn or LossHidden.ComputedColumnChain)
                    {
                        eo.Columns.RemoveAll(column => column.IsComputed);
                    }

                    eo.UniqueConstraints.RemoveAll(u => u.ColumnIds.Contains(s.Col("eo", "a").Id));
                    eo.Columns.Remove(s.Col("eo", "a"));
                    break;
                case LossStatement.ChangeType:
                    s.Col("eo", "a").DataType = _wide;
                    break;
                case LossStatement.MakeNotNull:
                    s.Col("eo", "a").IsNullable = false;
                    break;
                case LossStatement.DropUnique:
                    var (table, name) = c.Hidden switch
                    {
                        LossHidden.NonStandardKeyReference => ("rp", "uq_ab"),
                        LossHidden.SerialIndex => ("eo", "a"),
                        _ => ("eo", "uq_s"),
                    };
                    s[table].UniqueConstraints.RemoveAll(u => u.Name == name || u.Name == "uq_t");
                    break;
                case LossStatement.ChangePrimaryKey:
                    var added = s.Col("eo", "a");
                    added.IsPrimaryKey = true;
                    added.IsNullable = false;
                    break;
                case LossStatement.AddColumn:
                    eo.Columns.Add(
                        S.Nullable(
                            "z",
                            c.Hidden switch
                            {
                                LossHidden.NearRowLimit => "binary(255)",
                                LossHidden.UnreadableDefinition => $"enum('{Emoji}','b')",
                                _ => _int,
                            }
                        )
                    );

                    if (c.Hidden == LossHidden.UnreadableDefinition)
                    {
                        s.Col("eo", "z").Description = "choice";
                    }

                    break;
                case LossStatement.AddNotNullColumn:
                    // MySQL の timestamp は、在る行を使えない日付で埋める。後ろの、行を写し直す文が断られる
                    eo.Columns.Add(S.NotNull("z", _oracle ? _int : "timestamp"));
                    break;
                case LossStatement.Describe:
                    s.Col("eo", "a").Description = "changed";
                    break;
                case LossStatement.Reorder:
                    var moved = s.Col("eo", "a");
                    eo.Columns.Remove(moved);
                    eo.Columns.Add(moved);
                    break;
                case LossStatement.ChangeAction:
                    s.Relationships.Single(r => r.ConstraintName == "fk_s").OnDelete =
                        ForeignKeyReferentialAction.Cascade;
                    break;
                case LossStatement.CreateTable:
                    var choice = S.Nullable(
                        "e",
                        c.Hidden == LossHidden.UnreadableDefinition ? $"enum('{Emoji}','b')" : _int
                    );
                    choice.Description = "choice";
                    s.Table("fresh", S.Pk("id", _int), choice);
                    break;
                case LossStatement.DropTable:
                    s.Entities.Remove(s["gone"]);
                    break;
                case LossStatement.AddForeignKey:
                    s.Fk("ap", "eo", "fk_a", ("id", "b"));
                    break;
                case LossStatement.AddUnique:
                    s.Unique("eo", "uq_a", "b");
                    break;
                case LossStatement.AddPrimaryKey:
                    s.Col("np", "id").IsPrimaryKey = true;
                    break;
                default:
                    throw new InvalidOperationException(c.Statement.ToString());
            }
        }

        private void ApplyMoveFirst(S s)
        {
            if (c.MoveFirst == LossMoveFirst.Certain)
            {
                s.Col("kc", "k").DataType = _oracle ? "VARCHAR2(10)" : _wide;
            }
            else if (c.MoveFirst == LossMoveFirst.Presumed)
            {
                s.Relationships.Single(r => r.ConstraintName == "fk_q").ConstraintName = "fk_q2";

                if (_oracle)
                {
                    s.Col("kq", "t").DataType = _int;
                    s.Col("kc", "x").DataType = _int;
                }
                else
                {
                    s.Col("kp", "k").DataType = "varbinary(20)";
                    s["kc"].UniqueConstraints.RemoveAll(u => u.Name == "uq_k");
                }
            }
            else if (c.MoveFirst == LossMoveFirst.KeyGroup)
            {
                var kp = s["kp"];
                // 片方は外すだけ、もう片方は 1 列足して付け直す（外したキーと同じ列の組のキーは、同期後に残さない）
                kp.UniqueConstraints.RemoveAll(u => u.Name == "uq_ka");
                kp.UniqueConstraints.Single().ColumnIds.Add(s.Col("kp", "c").Id);

                if (_oracle)
                {
                    foreach (var column in kp.Columns)
                    {
                        column.IsPrimaryKey = false;
                        column.IsNullable = false;
                    }

                    // 子の列を N 付きの型へ変えると、張ったままなら受けるが付け直せないので、外部キーを外し直さずに残す
                    s.Col("kc", "cb").DataType = "NVARCHAR2(20)";
                }
            }
        }
    }
}
