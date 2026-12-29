using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの、列の変え方</summary>
internal enum ColumnChange
{
    /// <summary>説明だけを変える</summary>
    Describe,

    /// <summary>列の順だけを変える（表の最後へ動かす）</summary>
    Reorder,

    /// <summary>NULL の可否だけを変える</summary>
    Nullability,

    /// <summary>同じ種類の型のまま、どの値も入る形へ広げる</summary>
    Widen,

    /// <summary>同じ種類の型のまま、入らない値のある形へ狭める</summary>
    Narrow,

    /// <summary>別の種類の型へ変える</summary>
    OtherKind,

    /// <summary>列を足す（DB に列が無い）</summary>
    Add,
}

/// <summary>列の変更の総当たりの、列の既定値の種類</summary>
internal enum ColumnDefault
{
    /// <summary>既定値なし</summary>
    None,

    /// <summary>ASCII だけの、空でないリテラル</summary>
    Literal,

    /// <summary>空のリテラル</summary>
    Empty,

    /// <summary>0x00 を含むバイト列のリテラル</summary>
    ZeroBytes,

    /// <summary>ASCII の外で、基本多言語面の中の文字のリテラル</summary>
    NonAscii,

    /// <summary>基本多言語面の外の文字（絵文字）のリテラル</summary>
    Emoji,

    /// <summary>今の時刻</summary>
    CurrentTime,

    /// <summary>今の時刻と、更新のたびに今の時刻を入れる指定（MySQL の <c>ON UPDATE</c>）</summary>
    CurrentTimeOnUpdate,

    /// <summary>ASCII だけの式</summary>
    Expression,

    /// <summary>ASCII の外の文字を含む式</summary>
    ExpressionNonAscii,
}

/// <summary>列の変更の総当たりの、表にある行の値</summary>
internal enum ColumnData
{
    /// <summary>行なし</summary>
    None,

    /// <summary>変えた後の列に入る値</summary>
    Fits,

    /// <summary>変えた後の列に入らない値か、行があるだけで DB が変更を断る形</summary>
    DoesNotFit,
}

/// <summary>同期がこの列をどうするか</summary>
internal enum ColumnOutcome
{
    /// <summary>変更が DB に入る</summary>
    Applied,

    /// <summary>計画が名指しして外し、列は同期の前のまま残る</summary>
    Withheld,

    /// <summary>DB が断り、列は同期の前のまま残る</summary>
    Refused,
}

/// <summary>列の変更の総当たりの 1 行</summary>
/// <remarks>期待の値（既定値・選択肢・断られるときのエラー）は実 DB の答えを手で書く。製品の関数から作らない。</remarks>
internal sealed record SyncColumnChangeRow
{
    /// <summary>行の Id（方言の頭が付く。表の中で一意）</summary>
    public required string Id { get; init; }

    /// <summary>方言</summary>
    public required string Dialect { get; init; }

    /// <summary>変え方</summary>
    public required ColumnChange Change { get; init; }

    /// <summary>DB の列の型（列を足す行は空）</summary>
    public string From { get; init; } = "";

    /// <summary>目標の図の型（型を変えない行は空。NULL の可否だけを変える行では、同じ型の別の綴り）</summary>
    public string To { get; init; } = "";

    /// <summary>DB の列の、型の後ろの定義（既定値・NOT NULL など）</summary>
    public string Attributes { get; init; } = "";

    /// <summary>既定値の種類</summary>
    public ColumnDefault Default { get; init; }

    /// <summary>同期の後に、既定値だけの行を入れて読んだ値（書き方は <see cref="SyncColumnChangeRunner"/>）</summary>
    public string DefaultValue { get; init; } = SyncColumnChangeRunner.NullValue;

    /// <summary>同期の前に、既定値だけの行を入れて読んだ値（null なら同期の後と同じ）</summary>
    public string? DefaultValueBefore { get; init; }

    /// <summary>行の値（SQL のリテラル。1 つで 1 行）</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>
    /// 行の値を <c>INSERT IGNORE</c> で入れるか（MySQL の既定の設定が断る値＝使えない日付 <c>0000-00-00</c>。設定の違うサーバーや古い版が
    /// 入れた値の代わり）
    /// </summary>
    public bool IgnoresInsertErrors { get; init; }

    /// <summary>行の値の種類（<see cref="Values"/> が空なら <see cref="ColumnData.None"/>）</summary>
    public ColumnData Data { get; init; }

    /// <summary>同じ同期で、別の表の外部キーを 1 本付け直すか</summary>
    public bool RebuildsForeignKey { get; init; }

    /// <summary>enum・set の列の選択肢（同期の後も全部入ること。ほかの型は空）</summary>
    public IReadOnlyList<string> Members { get; init; } = [];

    /// <summary>同期の結果</summary>
    public ColumnOutcome Outcome { get; init; }

    /// <summary>DB が断るときのエラーの文の断片（<see cref="ColumnOutcome.Refused"/> の行だけ）</summary>
    public string? Error { get; init; }

    /// <summary>
    /// 型の後ろの定義のうち、型と一緒に変わるカタログの項目（型そのものの項目は <see cref="SyncColumnChangeRunner"/> が変え方から決める）
    /// </summary>
    public IReadOnlyList<string> AlsoChanges { get; init; } = [];

    /// <summary>足す列・NULL の可否を変えた後の列が NULL を許すか</summary>
    public bool TargetNullable { get; init; } = true;

    /// <summary>
    /// 変えた後の型に、変える前の型のどの値も入ると言い切れるか（null なら変え方から決める＝広げる行は真、ほかは言い切らない）
    /// </summary>
    public bool? FitsEveryValue { get; init; }

    /// <summary>
    /// どの値も入るが、型の種類が違うので計画は証明せず、余計な名指しを許すか（<see cref="FitsEveryValue"/> が真の行だけに付ける）
    /// </summary>
    public bool PlanMayOverWarn { get; init; }

    /// <summary>行を受け入れとする台帳の項目（行の表の写しにある行は null）</summary>
    public string? LedgerItem { get; init; }

    /// <summary>
    /// 同じ同期で外部キーを付け直すとき、計画がこの変更の前後で外す外部キーを名指しするか（真＝必ず・偽＝してはいけない・null＝どちらでもよい）
    /// </summary>
    /// <remarks>
    /// 行に書いた実 DB の答えから決める。断られる行は必ず名指しする。どの値も入る変更と、行のある表へ足せた列は名指ししない。
    /// 説明・列順・NULL を許す変更は行の値を読まないので、名指ししない。値が入ったので通っただけの変更は、計画が行の値を見ないので、
    /// どちらでもよい。
    /// </remarks>
    public bool? PlanAnnounces =>
        Outcome switch
        {
            ColumnOutcome.Refused => true,
            ColumnOutcome.Withheld => null,
            _ => Change switch
            {
                ColumnChange.Describe or ColumnChange.Reorder => false,
                ColumnChange.Nullability => TargetNullable ? false : null,
                ColumnChange.Add => TargetNullable || Values.Count > 0 ? false : null,
                _ => AcceptsEveryValue && !PlanMayOverWarn ? false : null,
            },
        };

    /// <summary>型を変えた後の列に、変える前の型のどの値も入ると言い切る行か</summary>
    public bool AcceptsEveryValue =>
        Outcome == ColumnOutcome.Applied
        && Change is ColumnChange.Widen or ColumnChange.Narrow or ColumnChange.OtherKind
        && (FitsEveryValue ?? Change == ColumnChange.Widen);

    /// <summary>計画の名指しを照らさない理由（<see cref="PlanAnnounces"/> が null の行）</summary>
    public string UnjudgedReason =>
        Outcome switch
        {
            ColumnOutcome.Withheld => "計画が変更そのものを外す",
            _ when Change == ColumnChange.Nullability =>
                "NOT NULL への変更（DB が断るのは NULL の行があるときだけで、計画は行の値を見ない）",
            _ when Change == ColumnChange.Add =>
                "空の表への NOT NULL の列の追加（計画は行の有無を見ない）",
            _ when Values.Count == 0 => "空の表の型の変更（計画は行の有無を見ない）",
            _ when AcceptsEveryValue =>
                "どの値も入る、型の種類の変更（計画は証明しないので、余計な名指しを許す）",
            _ => "行の値が入ったので通った型の変更（ほかの値なら断られうる）",
        };

    /// <summary>スクリプトの文そのものが壊れていて、行の値に依らず断られるか</summary>
    public bool BrokenStatement { get; init; }

    /// <summary>
    /// 計画が見ない行の値で断られる文か（汎用の表明の「失敗は警告が予告する」を、この列の文だけ外す）
    /// </summary>
    /// <remarks>外部キーを付け直す行では外さない：断られると外部キーが付かないまま残るので、計画が前もって名指しする。</remarks>
    public bool DataFailure =>
        Outcome == ColumnOutcome.Refused && !RebuildsForeignKey && !BrokenStatement;

    /// <summary>同期の後の列の型（外れる行・断られる行は前の型のまま）</summary>
    public string TypeAfter =>
        Outcome == ColumnOutcome.Applied
        && To.Length > 0
        && Change is not (ColumnChange.Reorder or ColumnChange.Nullability)
            ? To
            : From;
}

/// <summary>列の変更の総当たりの 1 行を、同期計画の総当たりと同じランナーで流すケース</summary>
/// <remarks>
/// <para>
/// 表は <see cref="Table"/>（主キー <c>id</c>・調べる列 <c>c</c>・ほかの列 <c>y</c> と <c>z</c>）1 つ。列順の行は <c>c</c> を最後へ動かす
/// （ほかの列が 2 つあるので、動く列は <c>c</c> だけに決まる）。DB は生の文で作る：DDL の生成器は既定値・文字集合・<c>ON UPDATE</c> を書かない。
/// </para>
/// <para>
/// 外部キーを付け直す行は、親 <c>cc_parent</c> と子 <c>cc_child</c> を足し、目標の図で子の外部キーの <c>ON DELETE</c> を変える。
/// 列の変更が断られたときに、外した外部キーが付かないまま残る形を作る。
/// </para>
/// </remarks>
internal sealed class SyncColumnChangeCase(SyncColumnChangeRow row, SyncPlanFuzzDialect dialect)
    : ISyncPlanFuzzCase
{
    /// <summary>調べる列のある表</summary>
    public const string Table = "cc";

    /// <summary>調べる列</summary>
    public const string Column = "c";

    /// <summary>付け直す外部キーの親の表</summary>
    private const string ParentTable = "cc_parent";

    /// <summary>付け直す外部キーの子の表</summary>
    private const string ChildTable = "cc_child";

    /// <summary>付け直す外部キーの名前</summary>
    public const string ForeignKey = "fk_cc_child";

    /// <summary>同期の前に取り込んだ直後に呼ぶ手（既定値などを同期の前に読む）</summary>
    public Func<CancellationToken, Task>? OnImported { get; init; }

    /// <inheritdoc/>
    public List<string> Mutations { get; } = [];

    /// <inheritdoc/>
    public FuzzLiveSchema BuildLive()
    {
        var live = new FuzzLiveSchema();
        var q = dialect.Quote;
        var number = dialect.Name == DialectNames.Oracle ? "NUMBER(10)" : "int";
        var column =
            row.Change == ColumnChange.Add
                ? ""
                : $"{q(Column)} {row.From}{(row.Attributes.Length > 0 ? " " + row.Attributes : "")}, ";

        live.RawStatements.Add(
            $"CREATE TABLE {q(Table)} ({q("id")} {number} NOT NULL, {column}{q("y")} {number}, {q("z")} {number}, "
                + $"CONSTRAINT {q("pk_cc")} PRIMARY KEY ({q("id")}))"
        );

        if (row.RebuildsForeignKey)
        {
            live.RawStatements.Add(
                $"CREATE TABLE {q(ParentTable)} ({q("id")} {number} NOT NULL, CONSTRAINT {q("pk_cc_parent")} PRIMARY KEY ({q("id")}))"
            );
            live.RawStatements.Add(
                $"CREATE TABLE {q(ChildTable)} ({q("id")} {number} NOT NULL, {q("parent_id")} {number}, "
                    + $"CONSTRAINT {q("pk_cc_child")} PRIMARY KEY ({q("id")}), "
                    + $"CONSTRAINT {q(ForeignKey)} FOREIGN KEY ({q("parent_id")}) REFERENCES {q(ParentTable)} ({q("id")}))"
            );
        }

        var insert = row.IgnoresInsertErrors ? "INSERT IGNORE INTO" : "INSERT INTO";

        for (var i = 0; i < row.Values.Count; i++)
        {
            // 列を足す行の値は、列の無い表の行そのもの（値は使わない）
            live.RawStatements.Add(
                row.Change == ColumnChange.Add
                    ? FormattableString.Invariant(
                        $"INSERT INTO {q(Table)} ({q("id")}) VALUES ({i + 1})"
                    )
                    : FormattableString.Invariant(
                        $"{insert} {q(Table)} ({q("id")}, {q(Column)}) VALUES ({i + 1}, {row.Values[i]})"
                    )
            );
        }

        if (row.DataFailure)
        {
            live.DataFailures.Add(
                new FuzzDataFailure(
                    row.Change == ColumnChange.Add
                        ? FuzzDataFailureKind.AddColumn
                        : FuzzDataFailureKind.AlterColumn,
                    Table,
                    Column
                )
            );
        }

        return live;
    }

    /// <summary>
    /// <see cref="BuildLive"/> の表を取り込んだ形の図（DB に触れずに計画を作るため。列の型は方言の取込の表記にする）
    /// </summary>
    public (List<Entity> Entities, List<Relationship> Relationships) BuildLiveDiagram()
    {
        var normalize = dialect.Provider.GetSyncCapabilities(null).NormalizeTypeNotation;
        var number = normalize(dialect.Name == DialectNames.Oracle ? "NUMBER(10)" : "int");
        var table = Entity(Table, Number("y"), Number("z"));

        if (row.Change != ColumnChange.Add)
        {
            table.Columns.Insert(
                1,
                new Column
                {
                    Name = Column,
                    DataType = normalize(row.From),
                    IsNullable = !row.Attributes.Contains("NOT NULL", StringComparison.Ordinal),
                }
            );
        }

        if (!row.RebuildsForeignKey)
        {
            return ([table], []);
        }

        var parent = Entity(ParentTable);
        var child = Entity(ChildTable, Number("parent_id"));

        return (
            [table, parent, child],
            [
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    Type = RelationshipType.OneToMany,
                    ConstraintName = ForeignKey,
                    ColumnPairs =
                    [
                        new RelationshipColumnPair
                        {
                            SourceColumnId = parent.Columns[0].Id,
                            TargetColumnId = child.Columns[1].Id,
                        },
                    ],
                },
            ]
        );

        Column Number(string name) =>
            new()
            {
                Name = name,
                DataType = number,
                IsNullable = true,
            };

        Entity Entity(string name, params Column[] columns) =>
            new()
            {
                TableName = name,
                Columns =
                [
                    new Column
                    {
                        Name = "id",
                        DataType = number,
                        IsPrimaryKey = true,
                        IsNullable = false,
                    },
                    .. columns,
                ],
            };
    }

    /// <inheritdoc/>
    public Task OnImportedAsync(
        SyncPlanFuzzDialect fuzzDialect,
        SchemaImportResult before,
        CancellationToken ct
    ) => OnImported?.Invoke(ct) ?? Task.CompletedTask;

    /// <inheritdoc/>
    public void Mutate(List<Entity> entities, List<Relationship> relationships, FuzzLiveSchema live)
    {
        var target = new ScenarioTarget(entities, relationships, dialect, Mutations);
        var table = target.Table(Table);

        switch (row.Change)
        {
            case ColumnChange.Add:
                table.Columns.Add(
                    new Column
                    {
                        Name = Column,
                        DataType = row.To,
                        IsNullable = row.TargetNullable,
                    }
                );
                break;

            case ColumnChange.Describe:
                target.Column(Table, Column).Description = "changed";
                break;

            case ColumnChange.Reorder:
            {
                var column = target.Column(Table, Column);
                table.Columns.Remove(column);
                table.Columns.Add(column);
                break;
            }

            case ColumnChange.Nullability:
            {
                var column = target.Column(Table, Column);
                column.IsNullable = row.TargetNullable;

                if (row.To.Length > 0)
                {
                    column.DataType = row.To;
                }

                break;
            }

            default:
                target.Column(Table, Column).DataType = row.To;
                break;
        }

        Mutations.Add($"{row.Change} {Table}.{Column}: {row.From} -> {row.To}");

        if (row.RebuildsForeignKey)
        {
            target.SetOnDelete(
                target.ForeignKey(ChildTable, "parent_id"),
                ForeignKeyReferentialAction.Cascade
            );
        }
    }

    /// <inheritdoc/>
    public FuzzSelection Select(IReadOnlyList<SchemaDiffItem> items)
    {
        foreach (var item in items.Where(i => i.IsSelectable))
        {
            item.IsSelected = true;
        }

        return FuzzSelection.All;
    }
}
