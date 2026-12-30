using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>外部キーを足す文への、両端の型の組の DB の答え</summary>
public enum ForeignKeyAdditionAnswer
{
    /// <summary>文を断る</summary>
    Refused,

    /// <summary>文は通るが、親と同じ値の子の行を断る</summary>
    RowsRefused,

    /// <summary>文が通り、親と同じ値の子の行も入る</summary>
    RowsAccepted,
}

/// <summary>測った型の組の 1 行</summary>
/// <param name="Dialect">方言名</param>
/// <param name="Child">子の列の型</param>
/// <param name="Parent">親の列の型</param>
/// <param name="Answer">DB の答え（値の形と照合順序のうち、いちばん悪い答え）</param>
public sealed record ForeignKeyAdditionFact(
    string Dialect,
    string Child,
    string Parent,
    ForeignKeyAdditionAnswer Answer
)
{
    /// <inheritdoc />
    public override string ToString() => $"{Dialect}: {Child} -> {Parent}";
}

/// <summary>外部キーを足す文で測った型の組の表</summary>
/// <remarks>
/// <para>
/// 出典は 2026-12-30 の mysql:8.4・postgres:16・SQL Server 2022・Oracle Free 23 のコンテナでの実測。1 組と値の形ごとに、空の子の表へ外部キーを
/// 足す → 親に在る値の行を子へ入れる → 親に在る値の行を持つ別の子の表へ外部キーを足す、の 3 つを流した。文が断られた組は SQL Server の
/// 1778・1753、PostgreSQL の 42804、MySQL の 3780、Oracle の ORA-02267。行が断られた組は MySQL の 1452、Oracle の ORA-02291、PostgreSQL の 23503。
/// </para>
/// <para>
/// 行を断る組は、2 つ目と 3 つ目の答えが方言で違う。MySQL は行のある表への外部キーの追加も断る（同期が止まる）。Oracle は行のある表へは
/// 付けて、その後の行の追加だけを断る（同期は通り、後で気づく）。
/// </para>
/// <para>
/// MySQL は値を格納のバイトのまま比べるので、小数・時刻・日時は格納のバイト数が同じ組（<c>decimal(11,2)</c> と <c>decimal(10,2)</c>・
/// <c>time(5)</c> と <c>time(6)</c>）だけ行が入る。可変長の子と固定長の親の文字列は、末尾の空白を無視しない照合順序（既定の
/// utf8mb4_0900_ai_ci）だけが、長さに満たない値を断る（図は照合順序を持たないので、行を断ることがある組に数える）。
/// </para>
/// <para>
/// 外部キーを張ったまま列を変える文の答えは別の表（<c>SyncPlanFuzzOracleTests.ForeignKeyTypeFactCases</c>・<c>OracleVerdictCases</c>）にある
/// （Oracle の N 付きの型と N の無い型の組は、足す文だけを断る）。
/// </para>
/// </remarks>
internal static class SyncForeignKeyAdditionFacts
{
    /// <summary>測った答え（<c>方言 | 値の形:空の表へ足す/後から行を足す/行のある表へ足す … | 子の型 -> 親の型 [照合順序]; …</c>）</summary>
    private const string Measured = """
        sqlserver | short:refused/-/refused full:refused/-/refused | varchar(10) -> varchar(20); varchar(20) -> varchar(10); nvarchar(10) -> nvarchar(20); nvarchar(20) -> nvarchar(10)
        sqlserver | short:refused/-/refused full:refused/-/refused | char(10) -> char(20); char(20) -> char(10); nchar(10) -> nchar(20); nchar(20) -> nchar(10)
        sqlserver | short:refused/-/refused full:refused/-/refused | varchar(10) -> char(10); char(10) -> varchar(10); varchar(10) -> nvarchar(10); nvarchar(10) -> varchar(10)
        sqlserver | short:refused/-/refused full:refused/-/refused | nvarchar(10) -> nchar(10); nchar(10) -> nvarchar(10); binary(8) -> binary(16); binary(16) -> binary(8)
        sqlserver | short:refused/-/refused full:refused/-/refused | varbinary(8) -> varbinary(16); varbinary(16) -> varbinary(8); binary(8) -> varbinary(8); varbinary(8) -> binary(8)
        sqlserver | whole:refused/-/refused fraction:refused/-/refused large:refused/-/refused negative:refused/-/refused | decimal(10,2) -> decimal(12,2); decimal(12,2) -> decimal(10,2); decimal(10,2) -> decimal(12,4); decimal(12,4) -> decimal(10,2)
        sqlserver | whole:refused/-/refused fraction:refused/-/refused large:refused/-/refused negative:refused/-/refused | decimal(10,2) -> numeric(10,2); numeric(10,2) -> decimal(10,2)
        sqlserver | whole:refused/-/refused | int -> bigint; bigint -> int; float(24) -> float(53); float(53) -> float(24)
        sqlserver | whole:refused/-/refused | money -> decimal(19,4); decimal(19,4) -> money
        sqlserver | zero-fraction:refused/-/refused fraction:refused/-/refused | datetime2(3) -> datetime2(7); datetime2(7) -> datetime2(3); time(3) -> time(7); time(7) -> time(3)
        sqlserver | zero-fraction:refused/-/refused fraction:refused/-/refused | datetimeoffset(3) -> datetimeoffset(7); datetimeoffset(7) -> datetimeoffset(3); datetime -> datetime2(3); datetime2(3) -> datetime
        sqlserver | zero:refused/-/refused | smalldatetime -> datetime; datetime -> smalldatetime
        sqlserver | midnight:refused/-/refused | date -> datetime; datetime -> date
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/ok/ok | char(10) -> char(20); char(20) -> char(10); varchar(10) -> char(10); varchar(10) -> char(20)
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/ok/ok | varchar(10) -> varchar(20); varchar(10) -> text; varchar(20) -> char(10); varchar(20) -> char(20)
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/ok/ok | varchar(20) -> varchar(10); varchar(20) -> text; text -> char(10); text -> char(20)
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/ok/ok | text -> varchar(10); text -> varchar(20)
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/refused/refused | char(10) -> varchar(10); char(10) -> varchar(20); char(10) -> text; char(20) -> varchar(10)
        postgresql | short:ok/ok/ok full:ok/ok/ok trailing-space:ok/refused/refused | char(20) -> varchar(20); char(20) -> text
        postgresql | whole:ok/ok/ok | smallint -> integer; smallint -> bigint; smallint -> numeric(10,2); smallint -> numeric(12,4)
        postgresql | whole:ok/ok/ok | smallint -> numeric; smallint -> real; smallint -> double precision; integer -> smallint
        postgresql | whole:ok/ok/ok | integer -> bigint; integer -> numeric(10,2); integer -> numeric(12,4); integer -> numeric
        postgresql | whole:ok/ok/ok | integer -> real; integer -> double precision; bigint -> smallint; bigint -> integer
        postgresql | whole:ok/ok/ok | bigint -> numeric(10,2); bigint -> numeric(12,4); bigint -> numeric; bigint -> real
        postgresql | whole:ok/ok/ok | bigint -> double precision
        postgresql | whole:refused/-/refused | numeric(10,2) -> smallint; numeric(10,2) -> integer; numeric(10,2) -> bigint; numeric(12,4) -> smallint
        postgresql | whole:refused/-/refused | numeric(12,4) -> integer; numeric(12,4) -> bigint; numeric -> smallint; numeric -> integer
        postgresql | whole:refused/-/refused | numeric -> bigint; real -> smallint; real -> integer; real -> bigint
        postgresql | whole:refused/-/refused | double precision -> smallint; double precision -> integer; double precision -> bigint; integer -> text
        postgresql | whole:ok/ok/ok fraction:ok/ok/ok inexact:ok/ok/ok | numeric(10,2) -> numeric(12,4); numeric(10,2) -> numeric; numeric(10,2) -> real; numeric(10,2) -> double precision
        postgresql | whole:ok/ok/ok fraction:ok/ok/ok inexact:ok/ok/ok | numeric(12,4) -> numeric(10,2); numeric(12,4) -> numeric; numeric(12,4) -> real; numeric(12,4) -> double precision
        postgresql | whole:ok/ok/ok fraction:ok/ok/ok inexact:ok/ok/ok | numeric -> numeric(10,2); numeric -> numeric(12,4); numeric -> real; numeric -> double precision
        postgresql | whole:refused/-/refused fraction:refused/-/refused inexact:refused/-/refused | real -> numeric(10,2); real -> numeric(12,4); real -> numeric; double precision -> numeric(10,2)
        postgresql | whole:refused/-/refused fraction:refused/-/refused inexact:refused/-/refused | double precision -> numeric(12,4); double precision -> numeric
        postgresql | whole:ok/ok/ok fraction:ok/ok/ok inexact:ok/refused/refused | real -> double precision; double precision -> real
        postgresql | zero-fraction:ok/ok/ok | timestamp(0) -> timestamp(6); timestamp(6) -> timestamp(0); time(0) -> time(6); time(6) -> time(0)
        postgresql | zero-fraction:ok/ok/ok fraction:ok/ok/ok | timestamp(3) -> timestamp(6); timestamp(6) -> timestamp(3); timestamptz(3) -> timestamptz(6); timestamptz(6) -> timestamptz(3)
        postgresql | zero-fraction:ok/ok/ok fraction:ok/ok/ok | timestamp -> timestamptz; timestamptz -> timestamp; time(3) -> time(6); time(6) -> time(3)
        postgresql | zero-fraction:ok/ok/ok fraction:ok/ok/ok | time -> timetz; interval(3) -> interval(6); interval(6) -> interval(3)
        postgresql | midnight:ok/ok/ok | date -> timestamp; timestamp -> date
        postgresql | zero-fraction:refused/-/refused fraction:refused/-/refused | timetz -> time
        postgresql | full:ok/ok/ok | bit(8) -> bit varying(8); bit varying(8) -> bit(8); bit varying(8) -> bit varying(16); bit varying(16) -> bit varying(8)
        postgresql | value:refused/-/refused | uuid -> text
        mysql | value:refused/-/refused | int -> bigint; bigint -> int; smallint -> int; tinyint(1) -> int
        mysql | value:refused/-/refused | int -> int unsigned; bigint unsigned -> bigint; int -> varchar(20); decimal(10,2) -> double
        mysql | value:refused/-/refused | binary(16) -> char(36); int -> date; varchar(20) -> datetime
        mysql | value:ok/ok/- | char(36) -> varchar(36); varbinary(20) -> varbinary(16)
        mysql | short:ok/refused/refused full:ok/ok/ok | varchar(20) -> char(10) [utf8mb4_0900_ai_ci]; varchar(10) -> char(10) [utf8mb4_0900_ai_ci]; binary(16) -> varbinary(16); varbinary(16) -> binary(16)
        mysql | short:ok/ok/ok full:ok/ok/ok | char(10) -> varchar(20) [utf8mb4_0900_ai_ci]; char(10) -> char(20) [utf8mb4_0900_ai_ci]; char(20) -> char(10) [utf8mb4_0900_ai_ci]; varchar(20) -> varchar(10) [utf8mb4_0900_ai_ci]
        mysql | short:ok/ok/ok full:ok/ok/ok | varchar(10) -> varchar(20) [utf8mb4_0900_ai_ci]; char(10) -> varchar(10) [utf8mb4_0900_ai_ci]; varchar(20) -> char(10) [utf8mb4_general_ci]; char(10) -> varchar(20) [utf8mb4_general_ci]
        mysql | short:ok/ok/ok full:ok/ok/ok | char(10) -> char(20) [utf8mb4_general_ci]; char(20) -> char(10) [utf8mb4_general_ci]; varchar(20) -> varchar(10) [utf8mb4_general_ci]; varchar(10) -> varchar(20) [utf8mb4_general_ci]
        mysql | short:ok/ok/ok full:ok/ok/ok | varchar(10) -> char(10) [utf8mb4_general_ci]; char(10) -> varchar(10) [utf8mb4_general_ci]; varchar(20) -> char(10) [utf8mb4_bin]; char(10) -> varchar(20) [utf8mb4_bin]
        mysql | short:ok/ok/ok full:ok/ok/ok | char(10) -> char(20) [utf8mb4_bin]; char(20) -> char(10) [utf8mb4_bin]; varchar(20) -> varchar(10) [utf8mb4_bin]; varchar(10) -> varchar(20) [utf8mb4_bin]
        mysql | short:ok/ok/ok full:ok/ok/ok | varchar(10) -> char(10) [utf8mb4_bin]; char(10) -> varchar(10) [utf8mb4_bin]; varbinary(8) -> varbinary(16); varbinary(16) -> varbinary(8)
        mysql | short:ok/refused/refused full:ok/refused/refused | binary(8) -> binary(16); binary(16) -> binary(8)
        mysql | zero-fraction:ok/refused/refused | time -> time(6); time(6) -> time; datetime -> datetime(6); datetime(6) -> datetime
        mysql | zero-fraction:ok/refused/refused | timestamp -> timestamp(6); timestamp(6) -> timestamp; datetime -> timestamp; timestamp -> datetime
        mysql | zero-fraction:ok/refused/refused fraction:ok/refused/refused | time(3) -> time(6); time(6) -> time(3); datetime(3) -> datetime(6); datetime(6) -> datetime(3)
        mysql | zero-fraction:ok/refused/refused fraction:ok/refused/refused | timestamp(3) -> timestamp(6); timestamp(6) -> timestamp(3); datetime(6) -> timestamp(6); timestamp(6) -> datetime(6)
        mysql | zero-fraction:ok/ok/ok fraction:ok/ok/ok | time(5) -> time(6); time(6) -> time(5); datetime(5) -> datetime(6); datetime(6) -> datetime(5)
        mysql | zero-fraction:ok/ok/ok fraction:ok/ok/ok | timestamp(5) -> timestamp(6); timestamp(6) -> timestamp(5)
        mysql | midnight:refused/-/refused | date -> datetime; datetime -> date
        mysql | whole:ok/refused/refused fraction:ok/refused/refused large:ok/refused/refused negative:ok/refused/refused | decimal(12,2) -> decimal(10,2); decimal(10,2) -> decimal(12,2); decimal(12,4) -> decimal(10,2); decimal(10,2) -> decimal(12,4)
        mysql | whole:ok/refused/refused fraction:ok/refused/refused large:ok/refused/refused negative:ok/refused/refused | decimal(12,3) -> decimal(11,2); decimal(11,2) -> decimal(12,3)
        mysql | whole:ok/ok/ok fraction:ok/ok/ok large:ok/ok/ok negative:ok/ok/ok | decimal(11,2) -> decimal(10,2); decimal(10,2) -> decimal(11,2)
        mysql | whole:ok/ok/ok fraction:ok/ok/ok negative:ok/ok/ok | decimal(10,2) -> decimal(9,2); decimal(9,2) -> decimal(10,2)
        mysql | whole:ok/refused/refused large:ok/refused/refused | decimal(10,0) -> decimal(9,0); decimal(9,0) -> decimal(10,0)
        mysql | whole:ok/refused/refused | decimal(12,2) -> decimal(10,0); decimal(10,0) -> decimal(12,2)
        mysql | whole:ok/ok/ok fraction:ok/ok/ok large:ok/ok/ok | decimal(10,2) unsigned -> decimal(10,2); decimal(10,2) -> decimal(10,2) unsigned
        mysql | whole:ok/refused/refused fraction:ok/refused/refused large:ok/refused/refused | decimal(12,2) unsigned -> decimal(10,2); decimal(10,2) -> decimal(12,2) unsigned
        mysql | whole:refused/-/refused | float -> double; double -> float; decimal(19,0) -> bigint; bigint -> decimal(19,0)
        mysql | whole:refused/-/refused | int -> mediumint; mediumint -> int
        mysql | one:ok/ok/ok | bit(1) -> bit(8); bit(8) -> bit(1); bit(6) -> bit(8); bit(8) -> bit(6)
        mysql | one:refused/-/refused | year -> int; int -> year
        mysql | first:ok/ok/ok | enum('a','b') -> enum('a','b','c'); enum('a','b','c') -> enum('a','b'); set('a','b') -> set('a','b','c'); set('a','b','c') -> set('a','b')
        mysql | moved:ok/refused/refused | enum('a','b') -> enum('b','a'); enum('b','a') -> enum('a','b')
        mysql | first:refused/-/refused | enum('a','b') -> varchar(10); varchar(10) -> enum('a','b')
        oracle | value:refused/-/refused | VARCHAR2(10) -> NVARCHAR2(10); VARCHAR2(20 CHAR) -> CHAR(20 CHAR); NCHAR(20) -> NVARCHAR2(20); NUMBER(10) -> TIMESTAMP(6)
        oracle | value:refused/-/refused | RAW(16) -> NUMBER(10); NVARCHAR2(20) -> NUMBER(10)
        oracle | value:ok/ok/- | FLOAT -> NUMBER(10); NUMBER(10) -> FLOAT; REAL -> NUMBER(10,2); VARCHAR2(40) -> VARCHAR2(10)
        oracle | value:ok/ok/- | RAW(20) -> RAW(10)
        oracle | short:ok/refused/ok full:ok/refused/ok wide:ok/refused/ok | CHAR(10 CHAR) -> CHAR(20 CHAR); CHAR(20 CHAR) -> CHAR(10 CHAR); CHAR(10 BYTE) -> CHAR(20 BYTE); CHAR(20 BYTE) -> CHAR(10 BYTE)
        oracle | short:ok/refused/ok full:ok/refused/ok wide:ok/refused/ok | CHAR(10 BYTE) -> CHAR(20 CHAR); CHAR(20 CHAR) -> CHAR(10 BYTE); NCHAR(10) -> NCHAR(20); NCHAR(20) -> NCHAR(10)
        oracle | short:ok/ok/ok full:ok/ok/ok wide:ok/refused/ok | CHAR(20 BYTE) -> CHAR(20 CHAR); CHAR(20 CHAR) -> CHAR(20 BYTE)
        oracle | short:ok/ok/ok full:ok/ok/ok wide:ok/ok/ok | VARCHAR2(20 BYTE) -> VARCHAR2(20 CHAR); VARCHAR2(20 CHAR) -> VARCHAR2(20 BYTE); VARCHAR2(10 CHAR) -> VARCHAR2(20 CHAR); VARCHAR2(20 CHAR) -> VARCHAR2(10 CHAR)
        oracle | short:ok/ok/ok full:ok/ok/ok wide:ok/ok/ok | VARCHAR2(10 BYTE) -> VARCHAR2(20 BYTE); VARCHAR2(20 BYTE) -> VARCHAR2(10 BYTE); NVARCHAR2(10) -> NVARCHAR2(20); NVARCHAR2(20) -> NVARCHAR2(10)
        oracle | short:refused/-/refused full:refused/-/refused wide:refused/-/refused | VARCHAR2(20 CHAR) -> NVARCHAR2(20); NVARCHAR2(20) -> VARCHAR2(20 CHAR); CHAR(20 CHAR) -> NCHAR(20); NCHAR(20) -> CHAR(20 CHAR)
        oracle | short:refused/-/refused full:refused/-/refused wide:refused/-/refused | NVARCHAR2(20) -> CHAR(20 CHAR); CHAR(20 CHAR) -> NVARCHAR2(20); VARCHAR2(20 CHAR) -> NCHAR(20); NCHAR(20) -> VARCHAR2(20 CHAR)
        oracle | whole:ok/ok/ok fraction:ok/ok/ok large:ok/ok/ok negative:ok/ok/ok | NUMBER(10,2) -> NUMBER(12,4); NUMBER(12,4) -> NUMBER(10,2); NUMBER(10,2) -> NUMBER; NUMBER -> NUMBER(10,2)
        oracle | whole:ok/ok/ok | NUMBER(10) -> NUMBER(12,2); NUMBER(12,2) -> NUMBER(10); NUMBER(10) -> NUMBER(19); NUMBER(19) -> NUMBER(10)
        oracle | whole:ok/ok/ok fraction:ok/ok/ok large:ok/ok/ok negative:ok/ok/ok inexact:ok/ok/ok | FLOAT -> NUMBER(10,2); NUMBER(10,2) -> FLOAT
        oracle | whole:ok/ok/ok fraction:ok/ok/ok inexact:ok/ok/ok | FLOAT(24) -> NUMBER(10,2); NUMBER(10,2) -> FLOAT(24)
        oracle | zero-fraction:ok/ok/ok | TIMESTAMP(0) -> TIMESTAMP(6); TIMESTAMP(6) -> TIMESTAMP(0)
        oracle | zero-fraction:ok/ok/ok fraction:ok/ok/ok | TIMESTAMP(3) -> TIMESTAMP(6); TIMESTAMP(6) -> TIMESTAMP(3); TIMESTAMP(6) -> TIMESTAMP(9); TIMESTAMP(9) -> TIMESTAMP(6)
        oracle | zero-fraction:ok/ok/ok fraction:ok/ok/ok | TIMESTAMP(3) WITH LOCAL TIME ZONE -> TIMESTAMP(6) WITH LOCAL TIME ZONE; TIMESTAMP(6) WITH LOCAL TIME ZONE -> TIMESTAMP(3) WITH LOCAL TIME ZONE; INTERVAL DAY(2) TO SECOND(3) -> INTERVAL DAY(4) TO SECOND(6); INTERVAL DAY(4) TO SECOND(6) -> INTERVAL DAY(2) TO SECOND(3)
        oracle | zero-fraction:refused/-/refused | DATE -> TIMESTAMP(6); TIMESTAMP(6) -> DATE
        oracle | value:ok/ok/ok | INTERVAL YEAR(2) TO MONTH -> INTERVAL YEAR(4) TO MONTH; INTERVAL YEAR(4) TO MONTH -> INTERVAL YEAR(2) TO MONTH
        oracle | short:ok/ok/ok full:ok/ok/ok | RAW(8) -> RAW(16); RAW(16) -> RAW(8)
        """;

    /// <summary>片方の端の型が同じ値を持てない値の形（その値の行が断られても、組が「行を断る」とは数えない）</summary>
    /// <remarks>
    /// <c>trailing-space</c> は PostgreSQL の char が末尾の空白を捨てる値、<c>inexact</c> は real と double precision で近い値が違う 0.1。
    /// 親の長さや桁に収まらない値と同じで、子に「親と同じ値」を書けない。
    /// </remarks>
    private static readonly string[] ValuesOneEndCannotHold = ["trailing-space", "inexact"];

    /// <summary>
    /// 製品の宣言が DB の答えより慎重に答える組の数（方言・DB の答え・製品の答えごと。ここに無い食い違いは無い）
    /// </summary>
    /// <remarks>
    /// 慎重な答えでは、選んだ外部キーを付けるが「断られることがある」と知らせ、外し直さない。MySQL の格納のバイト数が同じ小数・日時・時刻と、
    /// 先頭から同じ並びの enum は、行も入るが桁や並びの違う組とまとめて「行があると断ることがある」と答え、初めから選ばない。set と bit は
    /// 「言い切れない」と答え、初めから選ぶ。慎重でない側の食い違いは 0（<c>SyncPlanFuzzOracleTests.ProductAdditionVerdict_ForMeasuredAdditions_IsNeverLessCautious</c>）。
    /// </remarks>
    public static IReadOnlyDictionary<
        (string Dialect, ForeignKeyAdditionAnswer Answer, ForeignKeyAdditionVerdict Product),
        int
    > CautiousDifferences { get; } =
        new Dictionary<(string, ForeignKeyAdditionAnswer, ForeignKeyAdditionVerdict), int>
        {
            [
                (
                    DialectNames.MySql,
                    ForeignKeyAdditionAnswer.RowsAccepted,
                    ForeignKeyAdditionVerdict.RefusesExistingRows
                )
            ] = 14,
            [
                (
                    DialectNames.MySql,
                    ForeignKeyAdditionAnswer.RowsAccepted,
                    ForeignKeyAdditionVerdict.Unknown
                )
            ] = 6,
        };

    /// <summary>測った組の全部</summary>
    public static IReadOnlyList<ForeignKeyAdditionFact> All { get; } = Read();

    /// <summary>DB の答えに合う製品の宣言の答え</summary>
    /// <param name="fact">測った組</param>
    /// <remarks>
    /// 行を断る組は、行のある表への追加も断る MySQL と、付けてから後の行だけを断る Oracle で、付け直してよいかが逆になるので答えを分ける。
    /// </remarks>
    public static ForeignKeyAdditionVerdict Matching(ForeignKeyAdditionFact fact) =>
        fact.Answer switch
        {
            ForeignKeyAdditionAnswer.Refused => ForeignKeyAdditionVerdict.Refuses,
            ForeignKeyAdditionAnswer.RowsRefused => fact.Dialect == DialectNames.Oracle
                ? ForeignKeyAdditionVerdict.RefusesLaterRows
                : ForeignKeyAdditionVerdict.RefusesExistingRows,
            ForeignKeyAdditionAnswer.RowsAccepted => ForeignKeyAdditionVerdict.Accepts,
            _ => throw new ArgumentOutOfRangeException(nameof(fact), fact.Answer, null),
        };

    /// <summary>製品の答えが DB の答えと同じか、慎重な側に外れているか</summary>
    /// <param name="fact">測った組</param>
    /// <param name="product">製品の答え</param>
    /// <remarks>
    /// 慎重な側は、行も入る組を、言い切れないか、行があると断ることがあると答えるときだけ。DB が受ける組を「断る」と答えるのは「このままでは
    /// 止まります」の嘘になり、断る組か行を断る組を「言い切れない」と答えると初めから選ばれるので、どちらも慎重な側に数えない。
    /// </remarks>
    public static bool IsNeverLessCautious(
        ForeignKeyAdditionFact fact,
        ForeignKeyAdditionVerdict product
    ) =>
        product == Matching(fact)
        || fact.Answer == ForeignKeyAdditionAnswer.RowsAccepted
            && product
                is ForeignKeyAdditionVerdict.Unknown
                    or ForeignKeyAdditionVerdict.RefusesExistingRows;

    private static List<ForeignKeyAdditionFact> Read()
    {
        return Rows(Measured)
            .Select(row =>
                (row.Dialect, Pair: row.Pair.Split(" [")[0], Answer: AnswerOf(row.Middle))
            )
            .GroupBy(row => (row.Dialect, row.Pair))
            .Select(group =>
            {
                // 列挙の並びは、悪い答えが先
                var answer = group.Min(row => row.Answer);
                var types = group.Key.Pair.Split(" -> ");
                return new ForeignKeyAdditionFact(group.Key.Dialect, types[0], types[1], answer);
            })
            .ToList();
    }

    private static IEnumerable<(string Dialect, string Middle, string Pair)> Rows(string table) =>
        from line in table.Split(
            '\n',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
        )
        let parts = line.Split(" | ")
        from pair in parts[2].Split("; ")
        select (parts[0], parts[1], pair);

    private static ForeignKeyAdditionAnswer AnswerOf(string forms)
    {
        var answers = forms
            .Split(' ')
            .Select(form => form.Split(':'))
            .Select(form => (Form: form[0], Steps: form[1].Split('/')))
            .ToList();

        return answers.Any(a => a.Steps[0] == "refused") ? ForeignKeyAdditionAnswer.Refused
            : answers.Any(a => a.Steps[1] == "refused" && !ValuesOneEndCannotHold.Contains(a.Form))
                ? ForeignKeyAdditionAnswer.RowsRefused
            : ForeignKeyAdditionAnswer.RowsAccepted;
    }
}
