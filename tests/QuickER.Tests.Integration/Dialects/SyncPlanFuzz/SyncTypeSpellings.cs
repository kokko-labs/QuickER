using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>型を変える列の役割</summary>
internal enum SpellingRole
{
    /// <summary>どのキーにも入らない列</summary>
    Plain,

    /// <summary>一意制約の列</summary>
    Unique,
}

/// <summary>型の綴り 1 つを DB へ渡す文（同じ形〔<see cref="SyncPassingStatements"/> の <c>ShapeOf</c>〕の代表）</summary>
/// <param name="Dialect">方言</param>
/// <param name="From">前の型（列を足す文・表を作る文では null）</param>
/// <param name="To">後の型</param>
/// <param name="Role">列の役割</param>
/// <param name="Statement">型を書く文（列の型の変更・列の追加・表の作成）</param>
internal sealed record SyncTypeSpelling(
    string Dialect,
    string? From,
    string To,
    SpellingRole Role,
    LossStatement Statement
)
{
    /// <summary>形（値を落とした綴りと、引数の大小）</summary>
    public string Shape =>
        From is null ? SyncPassingStatements.ShapeOf(To) : SyncPassingStatements.ShapeOf(From, To);

    /// <summary>組の Id</summary>
    public string Id =>
        From is null ? $"{Dialect}/{Statement}/{Shape}" : $"{Dialect}/{Role}/{Shape}";
}

/// <summary>型の綴りの総当たり：製品が警告しない変え方のうち、実 DB でどの値も入ると確かめた行の無いものを見つける</summary>
/// <remarks>
/// 綴りは、方言ごとの型の書き方（長さ・桁・符号・選択肢・単位）の端を手で並べる。全部の組（前の型 × 後の型）と、列を足す文・表を作る文に
/// 書いた型を、参照アクションを変える外部キーと一緒に計画へ入れ、規則 L1 に掛ける。製品の「必ず通る」の判定を読まないので、判定を写し間違えても緑にならない。
/// </remarks>
internal static class SyncTypeSpellings
{
    /// <summary>方言ごとの綴り</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Spellings = new Dictionary<
        string,
        string[]
    >(StringComparer.Ordinal)
    {
        [DialectNames.MySql] =
        [
            "tinyint",
            "tinyint(1)",
            "tinyint unsigned",
            "smallint",
            "smallint unsigned",
            "mediumint",
            "mediumint unsigned",
            "int",
            "int unsigned",
            "int unsigned zerofill",
            "bigint",
            "bigint unsigned",
            "decimal(10,2)",
            "decimal(12,2)",
            "decimal(12,4)",
            "decimal(10,2) unsigned",
            "decimal(12,2) unsigned",
            "decimal(66,2)",
            "float",
            "float unsigned",
            "float(6,2)",
            "float(10,2)",
            "float(6,2) unsigned",
            "float(10,2) unsigned",
            "double",
            "double unsigned",
            "double(6,2)",
            "double(10,2)",
            "double(6,2) unsigned",
            "double(10,2) unsigned",
            "bit(1)",
            "bit(8)",
            "bit(64)",
            "bit(65)",
            "year",
            "date",
            "time",
            "time(3)",
            "time(6)",
            "time(7)",
            "datetime",
            "datetime(3)",
            "datetime(6)",
            "timestamp",
            "timestamp(3)",
            "timestamp(6)",
            "char(10)",
            "char(20)",
            "char(256)",
            "varchar(10)",
            "varchar(20)",
            "varchar(20000)",
            "char(10) CHARACTER SET latin1",
            "char(20) CHARACTER SET latin1",
            "varchar(10) CHARACTER SET latin1",
            "varchar(20) CHARACTER SET latin1",
            "text CHARACTER SET latin1",
            "tinytext",
            "text",
            "text(50)",
            "text(80)",
            "mediumtext",
            "longtext",
            "binary(2)",
            "binary(4)",
            "binary(256)",
            "varbinary(2)",
            "varbinary(4)",
            "tinyblob",
            "blob",
            "blob(50)",
            "blob(80)",
            "mediumblob",
            "longblob",
            "enum('a')",
            "enum('a','b')",
            "enum('b','a')",
            "enum('a','b','B')",
            "set('a')",
            "set('a','b')",
            "set('b','a')",
            "set('a','b','B')",
            "json",
            "geometry",
            "point",
            SyncPassingStatements.UnknownType,
        ],
        [DialectNames.Oracle] =
        [
            "NUMBER",
            "NUMBER(5)",
            "NUMBER(10)",
            "NUMBER(39)",
            "NUMBER(10,2)",
            "NUMBER(12,2)",
            "NUMBER(12,4)",
            "NUMBER(*,2)",
            "NUMBER(*,4)",
            "NUMBER(10,-2)",
            "NUMBER(12,-2)",
            "FLOAT(63)",
            "FLOAT(126)",
            "FLOAT(127)",
            "BINARY_FLOAT",
            "BINARY_DOUBLE",
            "CHAR(10)",
            "CHAR(20)",
            "CHAR(20 CHAR)",
            "CHAR(40 CHAR)",
            "CHAR(2001)",
            "VARCHAR2(10)",
            "VARCHAR2(20)",
            "VARCHAR2(20 CHAR)",
            "VARCHAR2(40 CHAR)",
            "VARCHAR2(4001)",
            "NCHAR(10)",
            "NCHAR(20)",
            "NVARCHAR2(10)",
            "NVARCHAR2(20)",
            "NVARCHAR2(40)",
            "RAW(4)",
            "RAW(8)",
            "RAW(2001)",
            "DATE",
            "TIMESTAMP(3)",
            "TIMESTAMP(6)",
            "TIMESTAMP(10)",
            "TIMESTAMP(3) WITH TIME ZONE",
            "TIMESTAMP(6) WITH TIME ZONE",
            "TIMESTAMP(3) WITH LOCAL TIME ZONE",
            "TIMESTAMP(6) WITH LOCAL TIME ZONE",
            "INTERVAL DAY(2) TO SECOND(3)",
            "INTERVAL DAY(3) TO SECOND(6)",
            "INTERVAL YEAR(2) TO MONTH",
            "INTERVAL YEAR(4) TO MONTH",
            "CLOB",
            "NCLOB",
            "BLOB",
            "LONG",
            "LONG RAW",
            SyncPassingStatements.UnknownType,
        ],
    };

    /// <summary>形ごとの代表 1 つ（役割ごと。綴りの並びで最初の組）</summary>
    public static IReadOnlyList<SyncTypeSpelling> All { get; } =
    [
        .. Spellings
            .SelectMany(entry =>
                from role in Enum.GetValues<SpellingRole>()
                from oldType in entry.Value
                from newType in entry.Value
                where
                    oldType != newType
                    // 知らない型の列は DB に在りえない
                    && oldType != SyncPassingStatements.UnknownType
                    && (role == SpellingRole.Plain || Indexable(oldType))
                select new SyncTypeSpelling(
                    entry.Key,
                    oldType,
                    newType,
                    role,
                    LossStatement.ChangeType
                )
            )
            .Concat(
                from entry in Spellings
                from statement in new[] { LossStatement.AddColumn, LossStatement.CreateTable }
                from type in entry.Value
                select new SyncTypeSpelling(entry.Key, null, type, SpellingRole.Plain, statement)
            )
            .DistinctBy(s => s.Id, StringComparer.Ordinal),
    ];

    /// <summary>1 つの変え方を、参照アクションを変える外部キーと一緒に計画にして、規則に掛ける</summary>
    public static SyncLossOutcome Run(SyncTypeSpelling spelling)
    {
        var world = new ExpectationWorld(
            spelling.Dialect,
            SyncPlanExpectationCapabilities.Get(spelling.Dialect)
        );
        var type = SyncLossMatrix.Int(spelling.Dialect);
        world.Live.Table("ep", S.Pk("id", type));
        world.Live.Table("eo", S.Pk("id", type), S.NotNull("pid", type));

        if (spelling.From is { } from)
        {
            world.Live["eo"].Columns.Add(S.NotNull("st", from));
        }

        world.Live.Fk("ep", "eo", "fk_e", ("id", "pid"));

        if (spelling.Role == SpellingRole.Unique)
        {
            world.Live.Unique("eo", "uq_st", "st");
        }

        world.Target.CopyFrom(world.Live, preserveIds: false);

        switch (spelling.Statement)
        {
            case LossStatement.ChangeType:
                world.Target.Col("eo", "st").DataType = spelling.To;
                break;
            case LossStatement.AddColumn:
                world.Target["eo"].Columns.Add(S.Nullable("st", spelling.To));
                break;
            case LossStatement.CreateTable:
                world.Target.Table("fresh", S.Pk("id", type), S.Nullable("st", spelling.To));
                break;
            default:
                throw new InvalidOperationException(spelling.Statement.ToString());
        }

        world.Target.Relationships[0].OnDelete = ForeignKeyReferentialAction.Cascade;
        return SyncLossMatrix.Plan(
            new SyncLossCase(
                spelling.Dialect,
                LossHidden.None,
                spelling.Statement,
                LossVictim.RebuiltForeignKey,
                LossMoveFirst.None
            ),
            world,
            new SyncLossFacts()
        );
    }

    /// <summary>長さの指定なしに索引を張れる型か（張れない型に一意制約は作れない）</summary>
    internal static bool Indexable(string type) =>
        SyncColumnChangeRows.TypeName(type)
            is not (
                "tinytext"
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
                or "timestamp with time zone"
            )
        && !type.Contains("20000", StringComparison.Ordinal);
}
