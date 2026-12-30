using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>計画の文 1 つを、それだけで DB へ流す行</summary>
/// <param name="Dialect">方言</param>
/// <param name="Name">行の名前（方言の中で一意）</param>
/// <param name="Answer">テスト側の一覧の答え</param>
/// <param name="Reason">答えの理由の名前</param>
/// <param name="Accepted">この行の値で DB が通す見込みか（見込みを持たなければ null）</param>
/// <param name="Build">DB の形と文の作り方</param>
internal sealed record SyncStatementRow(
    string Dialect,
    string Name,
    StatementAnswer Answer,
    string Reason,
    bool? Accepted,
    Action<StatementWorld> Build
)
{
    /// <summary>行の Id</summary>
    public string Id => $"{Dialect}/{Name}";

    /// <summary>DB の形と文を作る</summary>
    public StatementWorld World()
    {
        var world = new StatementWorld(Dialect);
        Build(world);
        return world;
    }
}

/// <summary>文 1 つを流す行の、DB の形・先に流す文・流す文</summary>
internal sealed class StatementWorld(string dialect)
{
    private static readonly StepOrigin Origin = new ImplicitOrigin(
        ImplicitStepReason.ForeignKeyRebuild,
        ""
    );

    /// <summary>範囲の外の表を置く MySQL の DB</summary>
    private const string OutsideDatabase = "quicker_outside";

    private readonly List<Action<SyncLossFacts>> _facts = [];

    /// <summary>MySQL か（違えば Oracle）</summary>
    public bool IsMySql { get; } = dialect == DialectNames.MySql;

    /// <summary>DDL で作る図</summary>
    public S Live { get; } = new();

    /// <summary>管理者の接続で、表を作る前に流す文</summary>
    public List<string> Admin { get; } = [];

    /// <summary>表を作った後に、1 つずつ流す文（行・トリガー・ビューなど）と、管理者の接続で流すか</summary>
    public List<(string Sql, bool AsAdmin)> Raw { get; } = [];

    /// <summary>流し終えた後に、1 つずつ流す文（DB を空にする処理が消さないビュー）</summary>
    public List<string> Teardown { get; } = [];

    /// <summary>管理者の接続で、流し終えた後に流す文</summary>
    public List<string> AdminTeardown { get; } = [];

    /// <summary>答えを聞く文より先に流す文</summary>
    public List<SyncStep> Before { get; } = [];

    /// <summary>先に流す文を、使えない日付を断らない接続で流すか（MySQL）</summary>
    /// <remarks>使えない日付の行がある表では、キーを外す文も断られるので、付け直す文の答えを聞けるように外しておく。</remarks>
    public bool LooseBefore { get; set; }

    /// <summary>答えを聞く文</summary>
    public SyncStep Step { get; set; } = null!;

    /// <summary>答えを聞くのが、文が 2 本目から流す DDL か</summary>
    public bool AfterFirstDdl { get; set; }

    /// <summary>整数の型</summary>
    public string Int => IsMySql ? "int" : "NUMBER(10)";

    /// <summary>広い整数の型</summary>
    public string Wide => IsMySql ? "bigint" : "NUMBER(19)";

    /// <summary>可変長の文字列の型</summary>
    public string Text(int length) => IsMySql ? $"varchar({length})" : $"VARCHAR2({length})";

    /// <summary>固定長の文字列の型</summary>
    public string Fixed(int length) => IsMySql ? $"char({length})" : $"CHAR({length})";

    /// <summary>名前を引用する</summary>
    public string Q(string name) => IsMySql ? $"`{name}`" : $"\"{name}\"";

    /// <summary>図に入らない DB の物（図から分かるものと、行が足したもの）</summary>
    public SyncLossFacts Facts()
    {
        var facts = SyncLossFacts.FromImport(
            Live.Entities,
            Live.UnimportedIndexes,
            Live.HiddenConstraints
        );
        _facts.ForEach(add => add(facts));
        return facts;
    }

    /// <summary>答えを聞く文の種類</summary>
    public string Kind =>
        AfterFirstDdl ? SyncPassingStatements.AfterDropForeignKey : SyncPlanLossRules.KindOf(Step);

    /// <summary>表を作った後に流す文を足す</summary>
    public void Run(string sql, bool asAdmin = false) => Raw.Add((sql, asAdmin));

    /// <summary>答えを聞く文の種類と、テスト側の一覧の答え</summary>
    public (string Kind, StatementVerdict Verdict) Judge()
    {
        var state = new SyncLossState(Live.Entities, Live.Relationships);
        var facts = Facts();
        Before.ForEach(state.Apply);

        if (!AfterFirstDdl)
        {
            return (Kind, SyncPassingStatements.Judge(dialect, Step, state, facts));
        }

        state.Apply(Step);
        return (Kind, SyncPassingStatements.JudgeAfterFirstDdl(dialect, Step, state, facts));
    }

    /// <summary>親の表 p（id・u・v）と子の表 c（id・pid・uv・s）。u は一意、pid は外部キー</summary>
    public void Pair(bool rows = true)
    {
        Live.Table("p", S.Pk("id", Int), S.NotNull("u", Int), S.Nullable("v", Text(20)));
        Live.Unique("p", "uq_p", "u");
        Live.Table(
            "c",
            S.Pk("id", Int),
            S.NotNull("pid", Int),
            S.Nullable("uv", Int),
            S.Nullable("s", Text(20))
        );
        Live.Fk("p", "c", "fk_c", ("id", "pid"));

        if (rows)
        {
            Insert("p", "id, u, v", "1, 10, 'a'", "2, 20, 'a'");
            Insert("c", "id, pid, uv, s", "1, 1, 10, 'a'", "2, 2, NULL, NULL");
        }
    }

    /// <summary>行を入れる</summary>
    public void Insert(string table, string columns, params string[] values)
    {
        var names = string.Join(", ", columns.Split(", ").Select(Q));

        foreach (var value in values)
        {
            Run($"INSERT INTO {Q(table)} ({names}) VALUES ({value})");
        }
    }

    /// <summary>使えない日付 0000-00-00 の行を持つ列 d を表へ足す（MySQL）</summary>
    /// <remarks>表の行を入れた後に呼ぶ（今ある行の値を書き換える）。</remarks>
    public void UnusableDates(string table)
    {
        Live[table].Columns.Add(S.Nullable("d", "date"));
        Run($"UPDATE IGNORE {Q(table)} SET {Q("d")} = '0000-00-00'");
    }

    /// <summary>行の値は使えるが、既定値が使えない日付 0000-00-00 の列 d を表へ足す（MySQL）</summary>
    /// <remarks>表の行を入れた後に呼ぶ（今ある行の値を書き換える）。</remarks>
    public void UnusableDateDefault(string table) => DateDefault(table, "date", "0000-00-00");

    /// <summary>行の値は使えて、既定値が <paramref name="value"/> の列 d を表へ足す（MySQL。既定の設定で使えない日付も書ける）</summary>
    /// <remarks>表の行を入れた後に呼ぶ（今ある行の値を書き換える）。</remarks>
    /// <param name="table">表</param>
    /// <param name="type">列の型</param>
    /// <param name="value">既定値</param>
    public void DateDefault(string table, string type, string value)
    {
        if (SyncLossFacts.IsUnusableDate(value))
        {
            _facts.Add(f => f.UnusableDateDefaults.Add((table, "d")));
        }

        Live[table].Columns.Add(S.Nullable("d", type));
        Run($"UPDATE {Q(table)} SET {Q("d")} = '2020-01-01'");
        Run(
            $"SET SESSION sql_mode = 'ALLOW_INVALID_DATES'; ALTER TABLE {Q(table)} MODIFY COLUMN {Q("d")} {type} NOT NULL DEFAULT '{value}'; SET SESSION sql_mode = DEFAULT;"
        );
    }

    /// <summary>列を使う CHECK 制約</summary>
    public void Check(string table, params string[] columns)
    {
        _facts.Add(f => f.Checks.Add((table, columns)));
        Run(
            $"ALTER TABLE {Q(table)} ADD CONSTRAINT {Q("ck_h")} CHECK ({string.Join(" AND ", columns.Select(c => $"{Q(c)} > 0"))})"
        );
    }

    /// <summary>列を読むトリガー（どの文の答えも変えないので、事実には足さない）</summary>
    /// <remarks>
    /// MySQL は管理者の接続で作る（バイナリログが有効だと、SUPER を持たない利用者のトリガーの作成を 1419 で断る）。
    /// </remarks>
    /// <param name="table">表</param>
    /// <param name="column">列</param>
    /// <param name="onColumn">その列の更新だけに付ける（Oracle の <c>UPDATE OF</c>）</param>
    public void Trigger(string table, string column, bool onColumn = false)
    {
        Run(
            IsMySql
                ? $"CREATE TRIGGER {Q("tr_h")} BEFORE UPDATE ON {Q(table)} FOR EACH ROW SET NEW.{Q(column)} = OLD.{Q(column)}"
                : $"CREATE TRIGGER {Q("tr_h")} BEFORE UPDATE{(onColumn ? $" OF {Q(column)}" : "")} ON {Q(table)} FOR EACH ROW BEGIN :NEW.{Q(column)} := :OLD.{Q(column)}; END;",
            asAdmin: IsMySql
        );
    }

    /// <summary>表と名前の場所を分け合う、ビューのほかの物（Oracle。管理者の接続で作り、流し終えた後に消す）</summary>
    /// <param name="kind">物の種類（<c>SEQUENCE</c> など）</param>
    /// <param name="name">名前</param>
    /// <param name="definition">名前の後ろに書く定義</param>
    public void OtherObject(string kind, string name, string definition = "")
    {
        _facts.Add(f => f.UnreportedObjects.Add(name));
        Run($"CREATE {kind} ORACLE.{Q(name)}{definition}", asAdmin: true);
        AdminTeardown.Add($"DROP {kind} ORACLE.{Q(name)}");
    }

    /// <summary>列を読むビュー（流し終えた後に消す）</summary>
    /// <param name="table">表</param>
    /// <param name="column">列</param>
    /// <param name="name">ビューの名前</param>
    public void View(string table, string column, string name = "vw_h")
    {
        _facts.Add(f => f.OtherObjects.Add(name));
        Run($"CREATE VIEW {Q(name)} AS SELECT {Q(column)} FROM {Q(table)}");
        Teardown.Add($"DROP VIEW IF EXISTS {Q(name)}");
    }

    /// <summary>列を読む計算列</summary>
    public void Computed(string table, string column)
    {
        _facts.Add(f => f.Computed.Add((table, "g_h", [column])));
        Run(
            IsMySql
                ? $"ALTER TABLE {Q(table)} ADD COLUMN {Q("g_h")} bigint GENERATED ALWAYS AS ({Q(column)} + 1) VIRTUAL"
                : $"ALTER TABLE {Q(table)} ADD ({Q("g_h")} NUMBER GENERATED ALWAYS AS ({Q(column)} + 1) VIRTUAL)"
        );
    }

    /// <summary>一意でない索引</summary>
    public void Index(string table, params string[] columns)
    {
        Live.UnimportedIndex(table, columns);
        Run($"CREATE INDEX {Q("ix_h")} ON {Q(table)} ({string.Join(", ", columns.Select(Q))})");
    }

    /// <summary>1 行の大きさの上限まで使い切った表 w（MySQL）</summary>
    public void FullRow()
    {
        Live.Table("w", S.Pk("id", "int"), S.Nullable("big", "varchar(16382)"));
        _facts.Add(f => f.TablesNearRowLimit.Add("w"));
    }

    /// <summary>行と索引ができた後に、列を <c>AUTO_INCREMENT</c> に変える（MySQL。DDL は主キーでない列に書かない）</summary>
    /// <remarks>外部キーが使う列も変えるので、外部キーの検査を切って流す（接続を返すと元に戻る）。</remarks>
    public void AutoIncrementLater(string table, string column)
    {
        _facts.Add(f => f.AutoIncrements[table] = column);
        Run(
            $"SET FOREIGN_KEY_CHECKS = 0; ALTER TABLE {Q(table)} MODIFY COLUMN {Q(column)} int NOT NULL AUTO_INCREMENT;"
        );
    }

    /// <summary>範囲の外の表 ox から、表の列を参照する外部キー</summary>
    /// <param name="table">参照される表</param>
    /// <param name="column">参照される列</param>
    /// <param name="type">参照する列の型（省けば整数）</param>
    public void Inbound(string table, string column, string? type = null)
    {
        Outside();
        Live.HiddenConstraints.Add(
            HiddenConstraint.ForeignKey("ox", "fk_in", ["x"], table, [column]) with
            {
                OutsideSchema = IsMySql ? OutsideDatabase : "OTHER",
            }
        );

        if (IsMySql)
        {
            // 修飾の無い親は子の表の DB から探されるので、接続先の DB の名前を実行時に入れる
            Run(
                $"SET @s = CONCAT('CREATE TABLE `{OutsideDatabase}`.`ox` (`id` int NOT NULL PRIMARY KEY, `x` {type ?? Int} NOT NULL, CONSTRAINT `fk_in` FOREIGN KEY (`x`) REFERENCES `', DATABASE(), '`.`{table}` (`{column}`))'); PREPARE s FROM @s; EXECUTE s; DEALLOCATE PREPARE s;"
            );
            return;
        }

        Admin.Add(
            $"CREATE TABLE OTHER.\"ox\" (\"id\" NUMBER(10) NOT NULL PRIMARY KEY, \"x\" {type ?? Int} NOT NULL);\nGRANT ALTER, SELECT ON OTHER.\"ox\" TO ORACLE;"
        );
        Run($"GRANT REFERENCES ON \"{table}\" TO OTHER");
        Run(
            $"ALTER TABLE OTHER.\"ox\" ADD CONSTRAINT \"fk_in\" FOREIGN KEY (\"x\") REFERENCES ORACLE.\"{table}\" (\"{column}\")"
        );
    }

    /// <summary>表の整数の列から、範囲の外の表 op を参照する外部キー</summary>
    public void Outbound(string table, params string[] columns) => OutboundOf(Int, table, columns);

    /// <summary>表の列から、範囲の外の表 op を参照する外部キー（参照される列の型を選ぶ）</summary>
    public void OutboundOf(string type, string table, params string[] columns)
    {
        Outside();
        _facts.Add(f => f.OutsideForeignKeys.Add((table, columns)));
        var outside = IsMySql ? OutsideDatabase : "OTHER";
        var keys = columns.Select((_, i) => Q($"id{i}")).ToList();
        Admin.Add(
            $"CREATE TABLE {Outer(outside)}.{Q("op")} ({string.Join(", ", keys.Select(k => $"{k} {type} NOT NULL"))}, PRIMARY KEY ({string.Join(", ", keys)}));"
                + (IsMySql ? "" : $"\nGRANT SELECT, REFERENCES ON OTHER.{Q("op")} TO ORACLE;")
        );
        Run(
            $"ALTER TABLE {Q(table)} ADD CONSTRAINT {Q("fk_out")} FOREIGN KEY ({string.Join(", ", columns.Select(Q))}) REFERENCES {Outer(outside)}.{Q("op")} ({string.Join(", ", keys)})"
        );

        string Outer(string name) => IsMySql ? Q(name) : name;
    }

    /// <summary>範囲の外の表を置く場所を作り、流し終えた後に消す</summary>
    /// <remarks>MySQL は、ほかの DB の外部キーが参照する表を持つ DB を断るので、外部キーの検査を切って消す。</remarks>
    private void Outside()
    {
        if (IsMySql)
        {
            Admin.Add(
                $"SET FOREIGN_KEY_CHECKS = 0;DROP DATABASE IF EXISTS `{OutsideDatabase}`;CREATE DATABASE `{OutsideDatabase}`;GRANT ALL PRIVILEGES ON `{OutsideDatabase}`.* TO 'mysql'@'%';"
            );
            AdminTeardown.Add(
                $"SET FOREIGN_KEY_CHECKS = 0;DROP DATABASE IF EXISTS `{OutsideDatabase}`;REVOKE ALL PRIVILEGES ON `{OutsideDatabase}`.* FROM 'mysql'@'%';"
            );
            return;
        }

        Admin.Add(RealOracleScenarios.DropOtherSchemaSql);
        Admin.Add(RealOracleScenarios.CreateOtherSchemaSql);
        AdminTeardown.Add(RealOracleScenarios.DropOtherSchemaSql);
    }

    /// <summary>列を足す文</summary>
    public static AddColumnStep AddColumn(string table, Column column) =>
        new(Origin, table, column);

    /// <summary>列を消す文</summary>
    public static DropColumnStep DropColumn(string table, string column) =>
        new(Origin, table, column);

    /// <summary>列を変える文（前の定義は、DB の今の図から取る）</summary>
    public AlterColumnStep Alter(string table, string column, string? type, bool? nullable = null)
    {
        var old = Live.Col(table, column);
        return new AlterColumnStep(
            Origin,
            table,
            new Column
            {
                Name = old.Name,
                DataType = type ?? old.DataType,
                IsPrimaryKey = old.IsPrimaryKey,
                IsNullable = nullable ?? old.IsNullable,
            },
            old
        );
    }

    /// <summary>外部キーを付ける文</summary>
    public static AddForeignKeyStep AddForeignKey(
        string parent,
        string child,
        string name,
        string parentColumn,
        string childColumn,
        ForeignKeyReferentialAction onDelete = ForeignKeyReferentialAction.NoAction
    ) =>
        new(
            Origin,
            child,
            parent,
            name,
            [new ForeignKeyColumnNamePair(parentColumn, childColumn)],
            onDelete,
            ForeignKeyReferentialAction.NoAction
        );

    /// <summary>外部キーを外す文</summary>
    public static DropForeignKeyStep DropForeignKey(
        string parent,
        string child,
        string name,
        string parentColumn,
        string childColumn
    ) =>
        new(
            Origin,
            child,
            parent,
            name,
            [new ForeignKeyColumnNamePair(parentColumn, childColumn)],
            ForeignKeyReferentialAction.NoAction,
            ForeignKeyReferentialAction.NoAction
        );

    /// <summary>主キー（名前が null）か一意制約を付ける文</summary>
    public static SyncStep AddKey(string table, string? unique, params string[] columns) =>
        unique is null
            ? new AddPrimaryKeyStep(Origin, table, null, columns)
            : new AddUniqueConstraintStep(Origin, table, unique, columns);

    /// <summary>主キー（名前が null）か一意制約を外す文</summary>
    public static SyncStep DropKey(string table, string? unique, params string[] columns) =>
        unique is null
            ? new DropPrimaryKeyStep(Origin, table)
            : new DropUniqueConstraintStep(Origin, table, unique, columns, false);

    /// <summary>表を作る文</summary>
    public static CreateTableStep Create(string table, params Column[] columns) =>
        new(Origin, table, S.Detached(table, columns), null);

    /// <summary>表を消す文</summary>
    public static DropTableStep DropTable(string table) => new(Origin, table);

    /// <summary>表の説明を書く文</summary>
    public static SetTableDescriptionStep DescribeTable(string table) =>
        new(Origin, table, "described");

    /// <summary>列の説明を書く文</summary>
    public static SetColumnDescriptionStep Describe(string table, string column) =>
        new(Origin, table, column, "described");

    /// <summary>列を表の先頭へ動かす文</summary>
    public MoveColumnStep MoveFirst(string table, string column) =>
        new(Origin, table, Live.Col(table, column), null);
}
