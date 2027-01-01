using System;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>総当たりの生成器が扱う列の型の種類（方言ごとの型名は <see cref="SyncPlanFuzzDialect.TypeName"/>）</summary>
internal enum FuzzTypeKind
{
    /// <summary>32 ビット整数</summary>
    Int,

    /// <summary>64 ビット整数</summary>
    BigInt,

    /// <summary>可変長の文字列（長さつき）</summary>
    VarChar,

    /// <summary>固定小数点数（精度つき・スケール 2）</summary>
    Decimal,

    /// <summary>日時（長さは秒の小数部の精度。方言の既定の精度は精度を書かない綴り）</summary>
    DateTime,

    /// <summary>固定長の文字列（長さつき）</summary>
    FixedChar,

    /// <summary>可変長のバイト列（長さつき。長さを持たない方言は長さを書かない）</summary>
    Binary,
}

/// <summary>
/// 同期計画の総当たり（<see cref="SyncPlanFuzzTestsBase"/>）が方言ごとに差し替える部分
/// </summary>
/// <remarks>
/// 図の DB への作成・データの投入・計算列の追加は、すべて方言の同期の実行器（<see cref="ISchemaSyncExecutor"/>）へ
/// スクリプトとして渡す（方言ごとの文の区切り・トランザクションの扱いを総当たりの側で持たない）。
/// </remarks>
internal abstract partial class SyncPlanFuzzDialect
{
    /// <summary>
    /// 外部キーの両端の型の組（子の型・親の型）を DB が必ず断るか（静的な規則 R7・R8 が失敗を予言する組）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    /// <remarks>
    /// <para>
    /// 製品の宣言（<see cref="SyncDialectCapabilities.AreForeignKeyCompatibleTypes"/>）は「真なら DB が必ず受け入れる」保守側（名指し・除外・外し直し）なので、
    /// 偽の組の一部を DB は受け入れる。宣言が偽で、ここに書いた測った事実が「断る」とする組だけを断ると答える。測っていない型の組は
    /// 断るとは言わない（予言しない側に倒す）。宣言が真の組は断らない。
    /// </para>
    /// <list type="bullet">
    ///   <item>PostgreSQL（42804）：数値と文字列の組・子が小数（numeric / decimal）で親が整数・子が浮動小数点数で親が整数か小数。文字列どうし
    ///   （char・varchar・text）と、子が整数か小数で親が小数か浮動小数点数の組は、両方向とも外部キーの追加も張ったままの列の変更も受け入れる。</item>
    ///   <item>Oracle（ORA-02267）：測った違う系統の組（<c>OracleRefusedFamilyPairs</c>＝NUMBER と文字列・固定長と可変長の文字列・日時の系統どうし・
    ///   区間・BINARY_FLOAT / BINARY_DOUBLE・RAW・ROWID / UROWID の組。行は <c>SyncPlanFuzzOracleTests.OracleVerdictCases</c> で、実 Oracle が毎回
    ///   確かめ直す）。同じ系統の組（NUMBER どうしの精度・スケール、CHAR の単位語、CHAR と NCHAR・VARCHAR2 と NVARCHAR2）は断るとは言わない
    ///   （N 付きの型と N の無い型の組は、外部キーの追加は断るが張ったままの列の変更は通す）。</item>
    ///   <item>MySQL（3780）：小数（decimal / numeric）どうしは精度・スケールを問わず受け入れ（decimal(12,2) と decimal(10,2)・decimal(10,3) と
    ///   decimal(10,2)）、char と varchar・binary と varbinary・datetime と timestamp・time どうし・enum どうし・set どうし・bit どうしのどの組も受け入れる。ほかの組は断る（測った断る組は int と decimal・decimal(10,0) と int・varchar と int・
    ///   double と decimal・int unsigned と int。測っていない組も、宣言の否定と同じく断る側に置く＝予言を受ける組だけ減らす）。精度の違う小数の
    ///   外部キーは、作れても親と同じ値の子の行を断る（子の値が NULL の行だけを持てる。期待の行
    ///   realdb-fk-add-with-type-difference の witness-decimal-matching-row）ので、値のある子の行への追加は
    ///   データで断られる。「必ず断る」組ではないので予言しない（データの失敗はケースの宣言＝R10 の受け持ち）。</item>
    ///   <item>SQL Server・SQLite：製品の宣言の否定のまま（SQL Server 1778 / 1753 は宣言と同じ範囲で断る。SQLite は静的な規則が判定しない）。</item>
    /// </list>
    /// <para>
    /// 出典はコンテナでの実測（外部キーの追加と、外部キーを張ったまま片方の端の型を変える文。行を 1 つずつ入れた。MySQL は 2026-11-30 の
    /// mysql:8.4 での外部キーの追加）。製品の宣言（<see cref="SyncDialectCapabilities.IncompatibleForeignKeyTypeVerdict"/>）は読まない。
    /// </para>
    /// </remarks>
    public static bool RefusesForeignKeyTypes(
        string dialect,
        SyncDialectCapabilities capabilities,
        string childType,
        string parentType
    )
    {
        // MySQL の列ごとの文字集合の指定（形の行の latin1 の水準の DB 側の図だけが書く）は比べない：取込は列の型に文字集合を持ち帰らず、
        // 同期は列の照合順序を読み直して保つ。生成器・形の行は文字集合の違う外部キーの組を作らない
        if (dialect == DialectNames.MySql)
        {
            childType = MySqlCharacterSetClause().Replace(childType, string.Empty);
            parentType = MySqlCharacterSetClause().Replace(parentType, string.Empty);
        }

        if (capabilities.AreForeignKeyCompatibleTypes(childType, parentType))
        {
            return false;
        }

        var child = TypeFamilyOf(dialect, childType);
        var parent = TypeFamilyOf(dialect, parentType);

        return dialect switch
        {
            DialectNames.PostgreSql => (child, parent) switch
            {
                (ForeignKeyTypeFamily.Unknown, _) or (_, ForeignKeyTypeFamily.Unknown) => false,
                _ when IsString(child) != IsString(parent) => true,
                (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.Integer) => true,
                (
                    ForeignKeyTypeFamily.Float,
                    ForeignKeyTypeFamily.Integer
                        or ForeignKeyTypeFamily.Decimal
                ) => true,
                _ => false,
            },
            DialectNames.Oracle => OracleRefusedFamilyPairs.Contains((child, parent)),
            DialectNames.MySql => MySqlForeignKeyAnswer(childType, parentType)
                == ForeignKeyAdditionAnswer.Refused,
            _ => true,
        };

        static bool IsString(ForeignKeyTypeFamily family) =>
            family
                is ForeignKeyTypeFamily.String
                    or ForeignKeyTypeFamily.FixedString
                    or ForeignKeyTypeFamily.VariableString;
    }

    /// <summary>外部キーを足す文を、両端の型の組で DB が断るか（関係 N6）</summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    /// <remarks>
    /// 張ったままの列の変更も断る組（<see cref="RefusesForeignKeyTypes"/>）に、Oracle が足す文だけを断ると測った組（文字列の N 付きの型と N の
    /// 無い型）と、足す文でだけ測った違う系統の組（Oracle と PostgreSQL）を加える。測った組は <see cref="SyncForeignKeyAdditionFacts"/>。
    /// </remarks>
    public static bool RefusesForeignKeyAddition(
        string dialect,
        SyncDialectCapabilities capabilities,
        string childType,
        string parentType
    )
    {
        if (RefusesForeignKeyTypes(dialect, capabilities, childType, parentType))
        {
            return true;
        }

        if (dialect == DialectNames.PostgreSql)
        {
            return (childType, parentType) is ("timetz", "time") or ("uuid", "text");
        }

        if (dialect != DialectNames.Oracle)
        {
            return false;
        }

        var pair = (TypeFamilyOf(dialect, childType), TypeFamilyOf(dialect, parentType));

        return pair
                is
                    (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.Timestamp)
                    or
                    (ForeignKeyTypeFamily.Raw, ForeignKeyTypeFamily.Decimal)
            || pair
                is
                    (ForeignKeyTypeFamily.FixedString, ForeignKeyTypeFamily.FixedString)
                    or
                    (ForeignKeyTypeFamily.VariableString, ForeignKeyTypeFamily.VariableString)
                && IsNational(childType) != IsNational(parentType);

        static bool IsNational(string type) =>
            type.TrimStart().StartsWith('N') || type.TrimStart().StartsWith('n');
    }

    /// <summary>外部キーは作れるのに、親と同じ値の子の行を DB が断ることのある型の組か（MySQL と Oracle）</summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    /// <remarks>
    /// 測った組は <see cref="SyncForeignKeyAdditionFacts"/>。MySQL は <see cref="MySqlForeignKeyAnswer"/>。Oracle は、長さか単位の違う CHAR
    /// どうしと、長さの違う NCHAR どうし（単位だけが違う組は、1 文字が 2 バイト以上の値だけを断る）。
    /// </remarks>
    public static bool RefusesRowsOfForeignKeyTypes(
        string dialect,
        string childType,
        string parentType
    )
    {
        if (dialect == DialectNames.MySql)
        {
            return MySqlForeignKeyAnswer(childType, parentType)
                == ForeignKeyAdditionAnswer.RowsRefused;
        }

        var (child, childArguments, _) = SplitType(childType);
        var (parent, parentArguments, _) = SplitType(parentType);

        return dialect == DialectNames.Oracle
            && child is "char" or "nchar"
            && child == parent
            && WithUnit(childArguments) != WithUnit(parentArguments);

        // 単位の無い長さは、Oracle の既定の BYTE とみなす
        static string WithUnit(string arguments) =>
            arguments.Length > 0 && char.IsAsciiDigit(arguments[^1])
                ? arguments + "byte"
                : arguments;
    }

    /// <summary>MySQL の文字列とバイト列の違う型の組で、親と同じ値の子の行まで入ると測った組か（規則 L1 の付け直し）</summary>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    /// <remarks>
    /// 文字集合か照合順序の指定が片方だけ違う組は、測っていないので偽（MySQL は文字集合の違う組を断る）。文字列とバイト列のほかの型の組も偽。
    /// </remarks>
    public static bool AcceptsRowsOfMySqlStringTypes(string childType, string parentType)
    {
        var (child, _, childSuffix) = SplitType(childType);
        var (parent, _, parentSuffix) = SplitType(parentType);

        return IsString(child)
            && IsString(parent)
            && childSuffix == parentSuffix
            && MySqlForeignKeyAnswer(childType, parentType)
                == ForeignKeyAdditionAnswer.RowsAccepted;

        static bool IsString(string name) =>
            name is "char" or "varchar" or "nchar" or "nvarchar" or "binary" or "varbinary";
    }

    /// <summary>MySQL の外部キーを足す文と、親と同じ値の子の行への答え</summary>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    /// <remarks>
    /// <para>
    /// 値は格納のバイトのまま比べられる。固定長の値（小数・日時・時刻・binary）は、格納のバイト数が同じ組だけ行が入る：小数は整数部と小数部の
    /// それぞれのバイト数、日時と時刻は秒の小数のバイト数（2 桁ごとに 1 バイト）。datetime と timestamp は形が違うのでどの行も断る。binary は
    /// 足りないバイトを 0 で埋めるので、長さか種類の違う組は値が合わない。
    /// </para>
    /// <para>
    /// 文字列は、可変長の子と固定長の親だけが、末尾の空白を無視しない照合順序で断る（照合順序は図に無いので、断ることがある組とする）。
    /// enum と set は番号で比べるので、片方の並びがもう片方の先頭と同じ組だけ行が入る。
    /// </para>
    /// </remarks>
    private static ForeignKeyAdditionAnswer MySqlForeignKeyAnswer(
        string childType,
        string parentType
    )
    {
        var (child, childArguments, childSuffix) = SplitType(childType);
        var (parent, parentArguments, parentSuffix) = SplitType(parentType);

        return (Alias(child), Alias(parent)) switch
        {
            ("decimal", "decimal") => RowsWhen(
                DecimalBytes(childArguments) == DecimalBytes(parentArguments)
            ),
            ("varchar", "char") => ForeignKeyAdditionAnswer.RowsRefused,
            ("char" or "varchar", "char" or "varchar") => ForeignKeyAdditionAnswer.RowsAccepted,
            ("varbinary", "varbinary") => ForeignKeyAdditionAnswer.RowsAccepted,
            ("binary" or "varbinary", "binary" or "varbinary") => RowsWhen(
                child == parent && childArguments == parentArguments
            ),
            ("datetime", "datetime") or ("timestamp", "timestamp") or ("time", "time") => RowsWhen(
                FractionBytes(childArguments) == FractionBytes(parentArguments)
            ),
            ("datetime", "timestamp") or ("timestamp", "datetime") =>
                ForeignKeyAdditionAnswer.RowsRefused,
            ("enum", "enum")
            or ("set", "set")
                when IsHead(childArguments, parentArguments)
                    || IsHead(parentArguments, childArguments) =>
                ForeignKeyAdditionAnswer.RowsAccepted,
            // 並べ替えは enum だけを測った。選択肢の違う組と set の並べ替えは測っていないので、断る側に置く
            ("enum", "enum") when SameMembers(childArguments, parentArguments) =>
                ForeignKeyAdditionAnswer.RowsRefused,
            ("bit", "bit") => ForeignKeyAdditionAnswer.RowsAccepted,
            // 引数だけが違うほかの型（float(10,2) と float など）は測っていないので、断る側に置く
            _ when child == parent
                    && childArguments == parentArguments
                    && childSuffix == parentSuffix => ForeignKeyAdditionAnswer.RowsAccepted,
            _ => ForeignKeyAdditionAnswer.Refused,
        };

        static ForeignKeyAdditionAnswer RowsWhen(bool accepted) =>
            accepted ? ForeignKeyAdditionAnswer.RowsAccepted : ForeignKeyAdditionAnswer.RowsRefused;

        static string Alias(string name) => name is "numeric" or "dec" ? "decimal" : name;

        static bool IsHead(string head, string list) =>
            (list + ",").StartsWith(head + ",", StringComparison.Ordinal);

        static bool SameMembers(string first, string second) =>
            first.Split(',').Order().SequenceEqual(second.Split(',').Order());

        static int FractionBytes(string arguments) =>
            arguments.Length == 0
                ? 0
                : (int.Parse(arguments, CultureInfo.InvariantCulture) + 1) / 2;

        // 省いた引数は MySQL の既定（10,0）
        static (int Whole, int Fraction) DecimalBytes(string arguments)
        {
            var parts = (arguments.Length == 0 ? "10" : arguments).Split(',');
            var precision = int.Parse(parts[0], CultureInfo.InvariantCulture);
            var scale = parts.Length < 2 ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture);
            return (Bytes(precision - scale), Bytes(scale));
        }

        // 9 桁ごとに 4 バイト、余りの桁は 2 桁ごとに 1 バイト（7 桁以上は 4 バイト）
        static int Bytes(int digits) => digits / 9 * 4 + (digits % 9 + 1) / 2;
    }

    /// <summary>型の表記を、括弧より前の名前・空白を除いた引数・括弧の後ろの語に分ける（どれも小文字）</summary>
    /// <param name="type">型の表記</param>
    private static (string Name, string Arguments, string Suffix) SplitType(string type)
    {
        var text = type.Trim().ToLowerInvariant();
        var open = text.IndexOf('(', StringComparison.Ordinal);
        var close = text.LastIndexOf(')');

        if (open < 0 || close < open)
        {
            var space = text.IndexOf(' ', StringComparison.Ordinal);
            return space < 0
                ? (text, string.Empty, string.Empty)
                : (text[..space], string.Empty, text[(space + 1)..].Trim());
        }

        return (
            text[..open].Trim(),
            text[(open + 1)..close].Replace(" ", string.Empty, StringComparison.Ordinal),
            text[(close + 1)..].Trim()
        );
    }

    /// <summary>
    /// 列の変更が作る残す外部キーの組（子の型と親の型）が 1 つ以上あり、どれも測っていない組か（静的な規則 M1 が前寄せを判定しない形）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="pairs">列の変更の後の組の並び</param>
    /// <remarks>
    /// <para>
    /// 静的な規則 M1 が読む：測っていない組への列の変更は、判定役も断られるかを予言できないので、その変更の前寄せを判定しない（製品も
    /// 断られるとみなす文として前寄せする）。同じ系統の組（精度・長さだけの違い）は受けると測ったものとみなし、前寄せを判定する
    /// （4 回目の効果測定の 4PE2 の形）。
    /// </para>
    /// <para>
    /// 測った組（断る・受ける・並べられる）を 1 つでも含む列の変更は判定する。「1 つでも測っていない組を含めば判定しない」へ広げると、
    /// 測った組と測っていない組を一緒に作る変更を誤って前寄せしても M1 が黙って通す。
    /// </para>
    /// </remarks>
    public static bool OnlyUnmeasuredForeignKeyTypes(
        string dialect,
        SyncDialectCapabilities capabilities,
        IReadOnlyCollection<(string Child, string Parent)> pairs
    ) =>
        pairs.Count > 0
        && pairs.All(p => UnmeasuredForeignKeyTypes(dialect, capabilities, p.Child, p.Parent));

    /// <summary>
    /// Oracle で、外部キーの子の型と親の型の組を DB が受けるか断るかを測っていないか（違う系統で <see cref="RefusesForeignKeyTypes"/> の断る組に
    /// 無いか、どちらかの系統が分からない。ほかの方言は偽）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="childType">子の列の型</param>
    /// <param name="parentType">親の列の型</param>
    public static bool UnmeasuredForeignKeyTypes(
        string dialect,
        SyncDialectCapabilities capabilities,
        string childType,
        string parentType
    )
    {
        if (
            dialect != DialectNames.Oracle
            || capabilities.AreForeignKeyCompatibleTypes(childType, parentType)
        )
        {
            return false;
        }

        var child = TypeFamilyOf(dialect, childType);
        var parent = TypeFamilyOf(dialect, parentType);

        return child == ForeignKeyTypeFamily.Unknown
            || parent == ForeignKeyTypeFamily.Unknown
            || child != parent && !OracleRefusedFamilyPairs.Contains((child, parent));
    }

    /// <summary>Oracle が外部キーを張ったまま片方の端の列を変える文を ORA-02267 で断ると測った、違う系統の組（子の系統・親の系統の向き）</summary>
    private static readonly HashSet<(
        ForeignKeyTypeFamily Child,
        ForeignKeyTypeFamily Parent
    )> OracleRefusedFamilyPairs =
    [
        (ForeignKeyTypeFamily.FixedString, ForeignKeyTypeFamily.VariableString),
        (ForeignKeyTypeFamily.VariableString, ForeignKeyTypeFamily.FixedString),
        (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.FixedString),
        (ForeignKeyTypeFamily.FixedString, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.VariableString),
        (ForeignKeyTypeFamily.VariableString, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.BinaryDouble, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.BinaryDouble),
        (ForeignKeyTypeFamily.BinaryFloat, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.BinaryFloat, ForeignKeyTypeFamily.BinaryDouble),
        (ForeignKeyTypeFamily.BinaryDouble, ForeignKeyTypeFamily.BinaryFloat),
        (ForeignKeyTypeFamily.Date, ForeignKeyTypeFamily.Timestamp),
        (ForeignKeyTypeFamily.Timestamp, ForeignKeyTypeFamily.Date),
        (ForeignKeyTypeFamily.TimestampLtz, ForeignKeyTypeFamily.Timestamp),
        (ForeignKeyTypeFamily.Timestamp, ForeignKeyTypeFamily.TimestampLtz),
        (ForeignKeyTypeFamily.TimestampTz, ForeignKeyTypeFamily.Timestamp),
        (ForeignKeyTypeFamily.TimestampTz, ForeignKeyTypeFamily.Date),
        (ForeignKeyTypeFamily.Date, ForeignKeyTypeFamily.TimestampLtz),
        (ForeignKeyTypeFamily.Timestamp, ForeignKeyTypeFamily.VariableString),
        (ForeignKeyTypeFamily.VariableString, ForeignKeyTypeFamily.Timestamp),
        (ForeignKeyTypeFamily.IntervalYearToMonth, ForeignKeyTypeFamily.IntervalDayToSecond),
        (ForeignKeyTypeFamily.IntervalDayToSecond, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.Raw, ForeignKeyTypeFamily.VariableString),
        (ForeignKeyTypeFamily.VariableString, ForeignKeyTypeFamily.Raw),
        (ForeignKeyTypeFamily.FixedString, ForeignKeyTypeFamily.Raw),
        (ForeignKeyTypeFamily.Date, ForeignKeyTypeFamily.VariableString),
        (ForeignKeyTypeFamily.Decimal, ForeignKeyTypeFamily.Date),
        (ForeignKeyTypeFamily.Date, ForeignKeyTypeFamily.Decimal),
        (ForeignKeyTypeFamily.Rowid, ForeignKeyTypeFamily.Urowid),
        (ForeignKeyTypeFamily.Urowid, ForeignKeyTypeFamily.Rowid),
        (ForeignKeyTypeFamily.Rowid, ForeignKeyTypeFamily.VariableString),
    ];

    /// <summary>
    /// 外部キーを張ったままの列の型の変更を、外部キーを外し直す方言（<see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/>）の
    /// DB が受けるか（静的な規則 R2 の外部キーの枝が予言しない変更）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="oldType">変える前の型</param>
    /// <param name="newType">変えた後の型</param>
    /// <remarks>
    /// <para>出典は 2026-11-26 のコンテナでの実測（外部キーを張ったまま子の端・親の端の列を MODIFY。行の有無で結果は変わらない）。</para>
    /// <list type="bullet">
    ///   <item>MySQL：可変長の型（varchar・varbinary）を伸ばし、長さの頭のバイト数が変わらない変更だけを受ける（255 バイト以下どうしか
    ///   256 バイト以上どうし。varchar は文字集合の最大のバイト数を掛ける＝コンテナの既定 utf8mb4 は 4 バイトなので 63 文字までが 1 バイトの頭）。
    ///   varchar(20) → (30)・(63)、varchar(100) → (200)、varbinary(20) → (30) は受け、varchar(20) → (64)・(300)、縮小、char・binary の長さの
    ///   変更、varchar と char の入れ替えは 1832 で断る（型の種類の変更・整数の幅は 3780）。</item>
    ///   <item>SQL Server：外部キーを張ったままの列の型の変更をどれも断る（varchar(20) → (30) も Msg 5074）。NULL 許容だけの変更は受ける
    ///   （R2 は型を変える文だけを見る）。</item>
    /// </list>
    /// </remarks>
    public static bool AcceptsForeignKeyColumnChangeInPlace(
        string dialect,
        string oldType,
        string newType,
        SchemaColumnByteLength? oldColumn = null
    )
    {
        if (dialect != DialectNames.MySql)
        {
            return false;
        }

        var before = MySqlStringTypePattern().Match(oldType);
        var after = MySqlStringTypePattern().Match(newType);

        if (
            !before.Success
            || !after.Success
            || !before.Groups["base"].Value.StartsWith("var", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(
                before.Groups["base"].Value,
                after.Groups["base"].Value,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        // 列の文字集合：DB の列の事実（取込の事実の代わり）があればそれ、無ければ型の表記の指定、無ければコンテナの既定 utf8mb4。
        // 変えた後の型が別の文字集合を書いていれば文字集合の変更（MySQL は外部キーを張ったまま断る）。書かなければ、同期は列の照合順序を
        // 読み直して保つので文字集合も変わらない
        var characterSet =
            oldColumn?.CharacterSet
            ?? NullIfEmpty(before.Groups["charset"].Value)
            ?? MySqlDefaultCharacterSet;
        var newCharacterSet = NullIfEmpty(after.Groups["charset"].Value);

        if (
            newCharacterSet is not null
            && !string.Equals(newCharacterSet, characterSet, StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        var bytesPerUnit = BytesPerUnit(before.Groups["base"].Value, characterSet);
        var oldBytes =
            oldColumn?.OctetLength
            ?? int.Parse(before.Groups["length"].Value, CultureInfo.InvariantCulture)
                * bytesPerUnit;
        var newBytes =
            int.Parse(after.Groups["length"].Value, CultureInfo.InvariantCulture) * bytesPerUnit;

        return newBytes > oldBytes && oldBytes <= 255 == newBytes <= 255;

        static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
    }

    /// <summary>
    /// MySQL の仮想の生成列（取込が読む事実の代わり。MySQL だけ・ほかの方言は空）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="entities">DB 側の図の表</param>
    /// <param name="stored">永続（STORED）の生成列（省くと無し＝図の計算列は全部仮想）</param>
    public static IReadOnlyList<SchemaVirtualGeneratedColumn> VirtualGeneratedColumns(
        string dialect,
        IEnumerable<Entity> entities,
        IReadOnlyCollection<(string Table, string Column)>? stored = null
    ) =>
        dialect != DialectNames.MySql
            ? []
            :
            [
                .. entities.SelectMany(e =>
                    e.Columns.Where(c =>
                            c.IsComputed && stored?.Contains((e.TableName, c.Name)) != true
                        )
                        .Select(c => new SchemaVirtualGeneratedColumn(e.TableName, c.Name))
                ),
            ];

    /// <summary>
    /// MySQL の、主キーのほかの索引の先頭の列（取込が読む索引の事実の代わり。MySQL だけ・ほかの方言は読めないとみなして <c>null</c>）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="entities">DB 側の図の表（QuickER の DDL で作る＝表を作る文が主キーと一意制約を先に作る）</param>
    /// <param name="relationships">DB 側の図の外部キー（表を作った後に足す）</param>
    /// <param name="unimported">取込が持ち帰らない索引（省くと無し）</param>
    /// <remarks>MySQL は、子の列を同じ並びで先頭に持つ索引が無い外部キーを足すとき、子の列の索引を自分で作る。</remarks>
    public static IReadOnlyList<SchemaIndexLeadingColumn>? IndexLeadingColumns(
        string dialect,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        IEnumerable<(string Table, IReadOnlyList<string> Columns)>? unimported = null
    )
    {
        if (dialect != DialectNames.MySql)
        {
            return null;
        }

        var indexes = entities
            .SelectMany(e =>
                e.UniqueConstraints.Select(u =>
                    (Table: e, Columns: ColumnNames(e, u.ColumnIds).ToList())
                )
            )
            .ToList();
        var given = (unimported ?? [])
            .Select(i => new SchemaIndexLeadingColumn(i.Table, i.Columns[0]))
            .ToList();

        foreach (var relationship in relationships.Where(r => r.ColumnPairs.Count > 0))
        {
            var child = entities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

            if (child is null)
            {
                continue;
            }

            var columns = ColumnNames(child, relationship.ColumnPairs.Select(p => p.TargetColumnId))
                .ToList();
            var primaryKey = child.GetPrimaryKeyColumnsInOrder().Select(c => c.Name);

            if (
                !primaryKey.Take(columns.Count).SequenceEqual(columns)
                && !indexes.Any(i =>
                    i.Table == child && i.Columns.Take(columns.Count).SequenceEqual(columns)
                )
            )
            {
                indexes.Add((child, columns));
            }
        }

        return
        [
            .. given,
            .. indexes.Select(i => new SchemaIndexLeadingColumn(i.Table.TableName, i.Columns[0])),
        ];

        static IEnumerable<string> ColumnNames(Entity entity, IEnumerable<Guid> ids) =>
            ids.Select(id => entity.Columns.First(c => c.Id == id).Name);
    }

    /// <summary>
    /// Oracle の DB の外部キーが結び付いた親のキー（取込が読む <c>R_CONSTRAINT_NAME</c> の事実の代わり。Oracle だけ・ほかの方言は空）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="entities">DB 側の図の表（QuickER の DDL で作る＝表を作る文が主キーを先に、一意制約を宣言順に作る）</param>
    /// <param name="relationships">DB 側の図の外部キー（表を作った後に足す）</param>
    /// <remarks>
    /// 2026-12-03 の実測（Oracle 23）：外部キーは作ったときに列集合の同じキーのうち作った順で最初のものへ結び付く。表を作る文の中では
    /// 主キーが先・一意制約は宣言順。名前は DDL が書く名前（名前の無い一意制約は図全体で決めた合成名）。列集合の同じキーが無い外部キー
    /// （DB が作れない）は数えない。製品の宣言を読まない（判定役と網の入力が製品と独立であることが守りの意味）。
    /// </remarks>
    public static IReadOnlyList<SchemaForeignKeyBinding> ForeignKeyBindings(
        string dialect,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships
    )
    {
        if (dialect != DialectNames.Oracle)
        {
            return [];
        }

        var limit = IdentifierLengthLimits.ForDbms(DialectNames.Oracle);
        var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
            entities,
            relationships,
            limit
        );
        var foreignKeyNames = ConstraintNames.ResolveForeignKeyNames(
            entities,
            relationships,
            limit
        );
        var facts = new List<SchemaForeignKeyBinding>();

        foreach (var relationship in relationships)
        {
            var parent = entities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
            var child = entities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

            if (
                parent is null
                || child is null
                || ForeignKeyColumnPairResolver.Resolve(relationship, parent, child)
                    is not { } pairs
            )
            {
                continue;
            }

            var referenced = pairs
                .Select(p => p.ParentColumn)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var primaryKey = parent.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();
            string? boundUnique = null;
            var boundToPrimaryKey =
                primaryKey.Count == referenced.Count && referenced.SetEquals(primaryKey);

            if (!boundToPrimaryKey)
            {
                boundUnique = UniqueConstraintNaming
                    .ResolveAll(parent, uniqueNames, limit)
                    .FirstOrDefault(u =>
                        u.ColumnNames.Count == referenced.Count
                        && referenced.SetEquals(u.ColumnNames)
                    )
                    ?.Name;

                if (boundUnique is null)
                {
                    continue;
                }
            }

            facts.Add(
                new SchemaForeignKeyBinding(
                    child.TableName,
                    foreignKeyNames[relationship],
                    boundToPrimaryKey,
                    boundUnique
                )
            );
        }

        return facts;
    }

    /// <summary>
    /// DB の主キーの制約名（取込が読む事実の代わり。主キーが名前を持つ SQL Server・PostgreSQL・Oracle だけ・ほかの方言は空）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="entities">DB 側の図の表</param>
    /// <param name="names">QuickER の DDL が付ける既定名と違う名前を持つ主キー（キーは表名・大文字小文字非依存）</param>
    /// <remarks>製品の宣言を読まない（判定役と網の入力が製品と独立であることが守りの意味）。</remarks>
    public static IReadOnlyList<ConstraintNameUse> PrimaryKeyNames(
        string dialect,
        IReadOnlyList<Entity> entities,
        IReadOnlyDictionary<string, string> names
    ) =>
        dialect is DialectNames.SqlServer or DialectNames.PostgreSql or DialectNames.Oracle
            ?
            [
                .. entities
                    .Where(e => e.GetPrimaryKeyColumnsInOrder().Count > 0)
                    .Select(e => new ConstraintNameUse(
                        names.TryGetValue(e.TableName, out var name)
                            ? name
                            : ConstraintNames.PrimaryKey(
                                e.TableName,
                                IdentifierLengthLimits.ForDbms(dialect)
                            ),
                        e.TableName,
                        ConstraintNameKind.PrimaryKey
                    )),
            ]
            : [];

    /// <summary>
    /// QuickER の DDL が作った主キーの名前を <paramref name="names"/> の名前へ変える文（Oracle は主キーの索引の名前も変える。主キーの名前を持たない
    /// 方言は空）
    /// </summary>
    /// <param name="names">変える主キー（キーは表名）</param>
    public IEnumerable<string> RenamePrimaryKeyStatements(
        IReadOnlyDictionary<string, string> names
    ) =>
        names.SelectMany(pair =>
        {
            var current = ConstraintNames.PrimaryKey(
                pair.Key,
                IdentifierLengthLimits.ForDbms(Name)
            );
            return Name switch
            {
                DialectNames.SqlServer =>
                [
                    $"EXEC sp_rename N'{Quote(current)}', N'{pair.Value}', N'OBJECT';",
                ],
                DialectNames.PostgreSql =>
                [
                    $"ALTER TABLE {Quote(pair.Key)} RENAME CONSTRAINT {Quote(current)} TO {Quote(pair.Value)};",
                ],
                DialectNames.Oracle => new[]
                {
                    $"ALTER TABLE {Quote(pair.Key)} RENAME CONSTRAINT {Quote(current)} TO {Quote(pair.Value)};",
                    $"ALTER INDEX {Quote(current)} RENAME TO {Quote(pair.Value)};",
                },
                _ => [],
            };
        });

    /// <summary>
    /// MySQL の DB の文字列の列の最大バイト数と文字集合（取込が読む information_schema の事実の代わり。MySQL だけ・ほかの方言は空）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="entities">DB 側の図の表（型の表記に <c>CHARACTER SET</c> を書いた列はその文字集合、書かない列はコンテナの既定 utf8mb4）</param>
    public static IReadOnlyList<SchemaColumnByteLength> ColumnByteLengths(
        string dialect,
        IReadOnlyList<Entity> entities
    )
    {
        if (dialect != DialectNames.MySql)
        {
            return [];
        }

        var facts = new List<SchemaColumnByteLength>();

        foreach (var entity in entities)
        {
            foreach (var column in entity.Columns)
            {
                if (MySqlStringTypePattern().Match(column.DataType) is not { Success: true } type)
                {
                    continue;
                }

                var characterSet = type.Groups["charset"].Value is { Length: > 0 } declared
                    ? declared
                    : MySqlDefaultCharacterSet;
                facts.Add(
                    new SchemaColumnByteLength(
                        entity.TableName,
                        column.Name,
                        characterSet,
                        int.Parse(type.Groups["length"].Value, CultureInfo.InvariantCulture)
                            * BytesPerUnit(type.Groups["base"].Value, characterSet)
                    )
                );
            }
        }

        return facts;
    }

    /// <summary>コンテナの MySQL の既定の文字集合</summary>
    private const string MySqlDefaultCharacterSet = "utf8mb4";

    /// <summary>MySQL の長さの 1 単位のバイト数（binary 系は 1、文字列は文字集合の最大バイト数）</summary>
    private static int BytesPerUnit(string baseType, string characterSet) =>
        baseType.EndsWith("binary", StringComparison.OrdinalIgnoreCase)
            ? 1
            : characterSet.ToLowerInvariant() switch
            {
                "latin1" or "ascii" or "binary" => 1,
                "utf8" or "utf8mb3" => 3,
                _ => 4,
            };

    /// <summary>MySQL の型の表記の後ろの文字集合の指定</summary>
    [GeneratedRegex(
        @"\s+(?:CHARACTER\s+SET|CHARSET)\s+[A-Za-z0-9_]+\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex MySqlCharacterSetClause();

    /// <summary>MySQL の長さを持つ文字列・バイト列の型の表記（基本の型・長さ・あれば文字集合）</summary>
    [GeneratedRegex(
        @"^\s*(?<base>varchar|varbinary|char|binary)\s*\(\s*(?<length>[0-9]+)\s*\)(?:\s+(?:CHARACTER\s+SET|CHARSET)\s+(?<charset>[A-Za-z0-9_]+))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex MySqlStringTypePattern();

    /// <summary>
    /// 参照アクション SET DEFAULT の外部キーを、子の列が NOT NULL で既定値を持たないとき DB が作らないか（静的な規則 R13）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// 出典は 2026-11-26 のコンテナでの実測。SQL Server は Msg 1762 で断る（ON DELETE・ON UPDATE のどちらも。NULL 許容で既定値の無い列を
    /// NOT NULL にしてから付け直しても断り、列に DEFAULT 制約があれば受ける。外部キーを張ったままの NOT NULL 化は受ける）。
    /// PostgreSQL・SQLite は作る（削除のときに断られるだけ）。MySQL・Oracle は SET DEFAULT を作らない（製品が実効値へ畳む）。
    /// </remarks>
    public static bool RefusesSetDefaultOnNotNullColumnWithoutDefault(string dialect) =>
        dialect == DialectNames.SqlServer;

    /// <summary>
    /// 計算列（生成列）の式が読む列の削除を DB が断るか（生成器の行の水準 computed-source-drop の宣言と静的な規則 R10）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// 出典は 2026-11-29 のコンテナでの実測（式 <c>a + 1</c> の計算列のある表の <c>ALTER TABLE … DROP COLUMN a</c>）。SQL Server は Msg 5074
    /// （非永続・永続のどちらも）、PostgreSQL は 2BP01（STORED）、MySQL は 3108（VIRTUAL・STORED のどちらも）、Oracle は ORA-54031 で断る。
    /// SQLite の DB も断るが、製品の同期は表を作り直し、生成列を普通の列にして（式を落とすと警告して）コミットする
    /// （docs/database.md「Modeling fidelity」）ので断るとは言わない。
    /// </remarks>
    public static bool RefusesDropOfComputedSource(string dialect) =>
        dialect is not DialectNames.Sqlite;

    /// <summary>既定値の無い NOT NULL の列の追加を、行のある表で DB が断るか（静的な規則 R10）</summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <param name="type">足す列の型</param>
    /// <remarks>
    /// 出典は列の変更の総当たりの実測の行。MySQL だけは型で割れ、<c>date</c>・<c>datetime</c>・<c>geometry</c> を断り（行
    /// <c>mysql-add-date</c>・<c>mysql-add-datetime</c>・<c>mysql-add-geometry</c>）、ほかの型は埋めて通す。
    /// </remarks>
    public static bool RefusesAddedNotNullColumn(string dialect, string type) =>
        dialect is not DialectNames.MySql
        || type.Split('(')[0].Trim().ToLowerInvariant() is "date" or "datetime" or "geometry";

    /// <summary>計算列への ALTER COLUMN を DB が断るか（静的な規則 R14）</summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// 出典は 2026-11-29 のコンテナでの実測。SQL Server は計算列の ALTER COLUMN を Msg 4928 で断る（非永続・永続のどちらも。NOT NULL 化も）。
    /// PostgreSQL（<c>SET NOT NULL</c>）・MySQL（式を書き直す <c>MODIFY</c>）・Oracle（<c>MODIFY (c NOT NULL)</c>）は NOT NULL 化を受ける。
    /// </remarks>
    public static bool RefusesAlterOfComputedColumn(string dialect) =>
        dialect == DialectNames.SqlServer;

    /// <summary>
    /// 主キーへ入れる計算列が、その時点で NULL 許容なら主キーの付与を DB が断るか（静的な規則 R14）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// 出典は 2026-11-29 のコンテナでの実測。SQL Server は NULL 許容の計算列（非永続・永続のどちらも）を含む主キーの付与を Msg 8111 で断り、
    /// NOT NULL の永続化計算列なら受ける。PostgreSQL・MySQL・Oracle は主キーの付与が列を NOT NULL にする（MySQL は仮想の生成列を別の理由で
    /// 断る＝<see cref="RefusesPrimaryKeyOnVirtualColumn"/>）。
    /// </remarks>
    public static bool RefusesPrimaryKeyOnNullableComputedColumn(string dialect) =>
        dialect == DialectNames.SqlServer;

    /// <summary>
    /// 仮想の生成列を含む主キーの付与を、列の NULL 許容に依らず DB が断るか（静的な規則 R14）
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// 出典は 2026-11-29 のコンテナでの実測。MySQL は仮想の生成列（VIRTUAL）を含む主キーを 3106 で断り、STORED の生成列なら受ける。
    /// PostgreSQL（STORED だけ・VIRTUAL は構文エラー）と Oracle（VIRTUAL）は受ける。
    /// </remarks>
    public static bool RefusesPrimaryKeyOnVirtualColumn(string dialect) =>
        dialect == DialectNames.MySql;

    /// <summary>
    /// 網でだけ使う別のスキーマ（生成器の制約の名前の形 other-schema-named-constraint。実 DB の取込は既定のスキーマだけを読むので、実 DB の
    /// 種では作らない方言の値。<see cref="OtherSchema"/> を持つ方言は実 DB でもそれを使う）
    /// </summary>
    public virtual string? NetOtherSchema => null;

    /// <summary>
    /// 網でだけ付ける、図のスキーマの名前（生成器の形 diagram-table-schema。方言の既定のスキーマとも <see cref="OtherSchema"/>・
    /// <see cref="NetOtherSchema"/> とも違う名前）。図のスキーマの名前を使わない方言は null
    /// </summary>
    public virtual string? NetTableSchema => null;

    /// <summary>
    /// 網の別のスキーマの名前つきの制約の形で、既定の側の表を修飾するスキーマ（<see cref="NetOtherSchema"/> と違う名前）。既定のスキーマの
    /// 名前を図が持たない方言（Oracle＝接続のユーザー・MySQL＝接続のデータベース）では、修飾の無い名前と修飾した名前が同じスキーマかが
    /// 決まらないので、両方を修飾する。既定のスキーマの名前が決まる方言（SQL Server の dbo・PostgreSQL の public）は null（修飾しない）
    /// </summary>
    public virtual string? NetDefaultSideSchema => null;

    /// <summary>
    /// 網の普段の種と決定的な行・網羅の行で、製品の計画器がこの方言の計画へ足す文の理由（<see cref="ImplicitStepReason"/>）。
    /// 能力の組の網の空振りの検査が、宣言した理由を持つ計画が 1 つ以上あり、宣言に無い理由を持つ計画が無いことを表明し、5 方言の宣言の
    /// 和が列挙の全値と一致することを DB なしの行が表明する
    /// </summary>
    /// <param name="dialect">方言名（<see cref="DialectNames"/> の値）</param>
    /// <remarks>
    /// テーブル再構築の方言（SQLite）は足す文を表の作り直しへ畳むので持たない。主キー・一意制約の外し直しは列の変更で鍵の制約を外し直す
    /// 方言（<see cref="SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild"/>＝SQL Server）だけ、主キーが置き換える一意制約は
    /// 主キーと同じ列集合の一意制約を持てない逐次 DDL の方言（Oracle）だけ。2026-11-26 の網の普段の 5,000 種で数えた。
    /// </remarks>
    public static IReadOnlySet<ImplicitStepReason> ImplicitStepReasonsPlannedFor(string dialect)
    {
        HashSet<ImplicitStepReason> common =
        [
            ImplicitStepReason.PrimaryKeyColumnNotNull,
            ImplicitStepReason.VanishingForeignKey,
            ImplicitStepReason.VanishingUniqueConstraint,
            ImplicitStepReason.ForeignKeyRebuild,
        ];

        return dialect switch
        {
            DialectNames.Sqlite => new HashSet<ImplicitStepReason>(),
            DialectNames.SqlServer =>
            [
                .. common,
                ImplicitStepReason.PrimaryKeyRebuild,
                ImplicitStepReason.UniqueConstraintRebuild,
            ],
            DialectNames.Oracle =>
            [
                .. common,
                ImplicitStepReason.UniqueConstraintReplacedByPrimaryKey,
            ],
            _ => common,
        };
    }

    /// <summary>外部キーの型の事実（<see cref="RefusesForeignKeyTypes"/>）で見分ける型の系統</summary>
    private enum ForeignKeyTypeFamily
    {
        /// <summary>測っていない型</summary>
        Unknown,

        /// <summary>整数</summary>
        Integer,

        /// <summary>小数（PostgreSQL・MySQL の numeric / decimal・Oracle の NUMBER）</summary>
        Decimal,

        /// <summary>浮動小数点数（PostgreSQL・MySQL）</summary>
        Float,

        /// <summary>文字列（PostgreSQL の char・varchar・text と MySQL の char・varchar。どの組も受け入れる）</summary>
        String,

        /// <summary>固定長の文字列（Oracle）</summary>
        FixedString,

        /// <summary>可変長の文字列（Oracle）</summary>
        VariableString,

        /// <summary>DATE（Oracle）</summary>
        Date,

        /// <summary>TIMESTAMP（Oracle）</summary>
        Timestamp,

        /// <summary>TIMESTAMP WITH TIME ZONE（Oracle）</summary>
        TimestampTz,

        /// <summary>TIMESTAMP WITH LOCAL TIME ZONE（Oracle）</summary>
        TimestampLtz,

        /// <summary>INTERVAL YEAR TO MONTH（Oracle）</summary>
        IntervalYearToMonth,

        /// <summary>INTERVAL DAY TO SECOND（Oracle）</summary>
        IntervalDayToSecond,

        /// <summary>BINARY_FLOAT（Oracle）</summary>
        BinaryFloat,

        /// <summary>BINARY_DOUBLE（Oracle）</summary>
        BinaryDouble,

        /// <summary>RAW（Oracle）</summary>
        Raw,

        /// <summary>ROWID（Oracle）</summary>
        Rowid,

        /// <summary>UROWID（Oracle）</summary>
        Urowid,
    }

    /// <summary>型の表記の系統（括弧より前の基本の名前で見分ける）</summary>
    private static ForeignKeyTypeFamily TypeFamilyOf(string dialect, string type)
    {
        var paren = type.IndexOf('(', StringComparison.Ordinal);
        var name = (paren < 0 ? type : type[..paren]).Trim().ToLowerInvariant();

        return dialect switch
        {
            DialectNames.PostgreSql => name switch
            {
                "smallint" or "integer" or "int" or "bigint" or "int2" or "int4" or "int8" =>
                    ForeignKeyTypeFamily.Integer,
                "numeric" or "decimal" => ForeignKeyTypeFamily.Decimal,
                "real" or "double precision" or "float4" or "float8" or "float" =>
                    ForeignKeyTypeFamily.Float,
                "char" or "character" or "bpchar" or "varchar" or "character varying" or "text" =>
                    ForeignKeyTypeFamily.String,
                _ => ForeignKeyTypeFamily.Unknown,
            },
            DialectNames.Oracle => OracleTypeFamilyOf(type, name),
            _ => ForeignKeyTypeFamily.Unknown,
        };
    }

    /// <summary>Oracle の型の表記の系統（日時と区間は括弧の後ろの語まで、ほかは括弧より前の基本の名前で見分ける）</summary>
    /// <param name="type">型の表記</param>
    /// <param name="name">括弧より前の基本の名前（小文字）</param>
    private static ForeignKeyTypeFamily OracleTypeFamilyOf(string type, string name)
    {
        var text = string.Join(' ', type.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToLowerInvariant();

        if (name == "timestamp")
        {
            return text.EndsWith(" with local time zone", StringComparison.Ordinal)
                    ? ForeignKeyTypeFamily.TimestampLtz
                : text.EndsWith(" with time zone", StringComparison.Ordinal)
                    ? ForeignKeyTypeFamily.TimestampTz
                : ForeignKeyTypeFamily.Timestamp;
        }

        if (text.StartsWith("interval year", StringComparison.Ordinal))
        {
            return ForeignKeyTypeFamily.IntervalYearToMonth;
        }

        if (text.StartsWith("interval day", StringComparison.Ordinal))
        {
            return ForeignKeyTypeFamily.IntervalDayToSecond;
        }

        return name switch
        {
            "number"
            or "decimal"
            or "numeric"
            or "dec"
            or "integer"
            or "int"
            or "smallint"
            or "float"
            or "real"
            or "double precision" => ForeignKeyTypeFamily.Decimal,
            "char" or "nchar" => ForeignKeyTypeFamily.FixedString,
            "varchar" or "varchar2" or "nvarchar2" => ForeignKeyTypeFamily.VariableString,
            "date" => ForeignKeyTypeFamily.Date,
            "binary_float" => ForeignKeyTypeFamily.BinaryFloat,
            "binary_double" => ForeignKeyTypeFamily.BinaryDouble,
            "raw" => ForeignKeyTypeFamily.Raw,
            "rowid" => ForeignKeyTypeFamily.Rowid,
            "urowid" => ForeignKeyTypeFamily.Urowid,
            _ => ForeignKeyTypeFamily.Unknown,
        };
    }

    /// <summary>報告に出す方言名（<see cref="DialectNames"/> の値）</summary>
    public abstract string Name { get; }

    /// <summary>方言のプロバイダ（取込・差分の能力・DDL・同期スクリプト・実行器）</summary>
    public abstract IDatabaseProvider Provider { get; }

    /// <summary>取込に使う接続文字列</summary>
    public abstract string ImportConnectionString { get; }

    /// <summary>同期の実行器へ渡す接続設定</summary>
    public abstract DbConnectionSettings Settings { get; }

    /// <summary>
    /// 参照アクション（CASCADE / SET NULL）を生成してよいか。SQL Server は循環・複数経路の連鎖を
    /// CREATE の時点で断る（QuickER の外の制約）ため、NO ACTION だけを使う
    /// </summary>
    public virtual bool AllowCascade => true;

    /// <summary>
    /// 同じ列ペアから同じ親へ外部キーを 2 本張れるか。Oracle は ORA-02275 で断る（QuickER の外の制約）
    /// </summary>
    public virtual bool AllowDuplicateForeignKeys => true;

    /// <summary>
    /// 同じ列の並びに一意制約を 2 つ張れるか。Oracle は ORA-02261 で断る（QuickER の外の制約）
    /// </summary>
    public virtual bool AllowDuplicateUniqueConstraints => true;

    /// <summary>
    /// 同じ列の並びの制約（一意制約・外部キー）を名前で見分けるか。SQLite は取込が制約の名前を持ち帰らず、製品は名前の無い制約を
    /// 同じ列集合の DB の制約で満たされるとみなす（仕様）ので、目標の図の変更で同じ列の並びの制約を重ねない（重ねた 2 つは 1 つと
    /// 区別できない）
    /// </summary>
    public virtual bool DistinguishesSameSetConstraints => true;

    /// <summary>日時の型の既定の精度（<see cref="TypeName"/> は、この精度なら精度を書かない綴りを返す）</summary>
    public abstract int DefaultDateTimePrecision { get; }

    /// <summary>
    /// 方言の上限ちょうどの長さを持つ型の種類と長さ（上限が無い方言は null）。DB が型として受け付ける上限ちょうどの型を、
    /// 型の変更の行き先に混ぜる（取込の表記の正規化と型の比較が上限の表記でも閉じているかを見る）
    /// </summary>
    public abstract (FuzzTypeKind Kind, int Length)? LimitType { get; }

    /// <summary>
    /// 同じ型の別の綴り（既定の精度を明示した綴り。無ければ null）。差分は両側を正規化して比べるので、
    /// 綴りだけを変えた目標の図は差分を出してはいけない
    /// </summary>
    public virtual string? RespelledTypeName(FuzzTypeKind kind, int length) => null;

    /// <summary>
    /// 識別子の引用の中で特別な扱いが要る文字（識別子の引用符・文字列の引用符）。列の名前に混ぜて、計画の文と
    /// 動的 SQL が名前を正しく引用しているかを見る
    /// </summary>
    public abstract char SymbolCharacter { get; }

    /// <summary>
    /// 既定と別のスキーマ（同じ名前の表を置いて、名前の逆引きが表の所有者で絞られているかを見る。使わない方言は null）
    /// </summary>
    public virtual string? OtherSchema => null;

    /// <summary>
    /// 精度を書かない小数の型名（DB が精度なしのまま覚える方言だけ。SQL Server・MySQL の素の decimal は (18,0)・(10,0) に正規化されるので
    /// null＝生成器はこの方言で精度なしの列を作らない）
    /// </summary>
    public virtual string? PrecisionlessDecimalTypeName => null;

    /// <summary>
    /// 一意制約が NULL を何行でも許すか（SQL Server は NULL どうしを重なりとみなして 2 行目の NULL で断る）。偽の方言では、行のある表に足した
    /// NULL 許容の列への一意制約を、既存の行で断られる文として宣言する
    /// </summary>
    public virtual bool UniqueAllowsRepeatedNull => true;

    /// <summary>
    /// 一意制約が、構成列の全部が NULL の行だけを検査の外に置き、一部が NULL の行は残りの列で比べるか（Oracle。2026-11-26 の実測：
    /// uq(v) の下の (v, w) = (NULL, 5) の 2 行に (v, w) の一意制約を足すと ORA-02299、PostgreSQL・MySQL・SQLite は受ける）。
    /// 真の方言では、NULL 許容の列の一意制約の上位集合の一意制約を、その列が NULL で残りが同じ行のある表に足す文を、既存の行で断られる
    /// 文として宣言する
    /// </summary>
    public virtual bool UniqueComparesPartiallyNullKeys => false;

    /// <summary>
    /// 網の決定的な行（形の行）が、前寄せの組から一意制約の作り直しを取り下げる形を必ず出すか（MySQL は形の行の必ず含む行 ah2-two-readded-uniques の
    /// 一意制約の双子を両方作り直す形）。真の方言では、決定的な行を流した網の関係 N4 が取り下げのあるケースを 1 つ以上照らしたことを表明する
    /// </summary>
    public virtual bool ScenarioRowsWithdrawUniqueRebuild => false;

    /// <summary>
    /// 製品の計画器が、この方言の計画をテーブル再構築で組むか（SQLite だけ真）。真の方言では、普段の種を流した網の関係 N4 が、既存の表の
    /// 再構築・表を作るだけの再構築・再構築と畳まれずに残ったセクションの両方を持つ計画を、それぞれ 1 つ以上照らしたことを表明する
    /// </summary>
    public virtual bool PlansTableRebuilds => false;

    /// <summary>精度とスケールを指定した小数の型名（<see cref="TypeName"/> の小数はスケール 2）</summary>
    public string DecimalTypeName(int precision, int scale) =>
        TypeName(FuzzTypeKind.Decimal, precision)
            .Replace(",2)", $",{scale})", StringComparison.Ordinal);

    /// <summary>
    /// 同じ系統の固定長と可変長を入れ替えた文字列の型名（<paramref name="kind"/> が可変長なら固定長、固定長なら可変長。長さは同じ）
    /// </summary>
    public virtual string SwappedLengthTypeName(FuzzTypeKind kind, int length) =>
        TypeName(
            kind == FuzzTypeKind.FixedChar ? FuzzTypeKind.VarChar : FuzzTypeKind.FixedChar,
            length
        );

    /// <summary>表の名前を引用する（スキーマで修飾した名前は方言の規則で分けて引用する）</summary>
    public virtual string QuoteTable(string table) => Quote(table);

    /// <summary>日時のリテラル（行の番号から作る）</summary>
    public virtual string DateTimeLiteral(int row) =>
        $"'2024-01-{row.ToString("00", CultureInfo.InvariantCulture)} 10:00:00'";

    /// <summary>バイト列のリテラル（16 進の文字列から作る）</summary>
    public abstract string BinaryLiteral(string hex);

    /// <summary>行数を数えるための接続を作る（開くのは呼び出し側）</summary>
    public abstract DbConnection CreateConnection();

    /// <summary>
    /// 期待の行の実 DB の段の問い合わせ（同期の後の DML を含む）を流す接続を作る（開くのは呼び出し側。既定は
    /// <see cref="CreateConnection"/>＝読み取り専用の接続を作る方言だけが上書きする）
    /// </summary>
    public virtual DbConnection CreateQueryConnection() => CreateConnection();

    /// <summary>
    /// 管理者の接続を作る（開くのは呼び出し側）。期待の行の実 DB の段が、別のユーザー・スキーマの物を読むのに使う（持たない方言は
    /// <see cref="NotSupportedException"/>）
    /// </summary>
    public virtual DbConnection CreateAdminConnection() =>
        throw new NotSupportedException($"[{Name}] 管理者の接続を持たない");

    /// <summary>
    /// 管理者としてスクリプトを流す（失敗は例外）。期待の行の実 DB の段が、別のユーザー・データベースを作る・消すのに使う（持たない方言は
    /// <see cref="NotSupportedException"/>）
    /// </summary>
    public virtual Task ExecuteAdminAsync(string sql, CancellationToken ct) =>
        throw new NotSupportedException($"[{Name}] 管理者の実行を持たない");

    /// <summary>DB を空にする（種ごとに呼ぶ）</summary>
    public abstract Task ResetAsync(CancellationToken ct);

    /// <summary>
    /// 期待の行の実 DB の段の後に、製品の取込・実行器が DB のファイルを掴んだままなら問題の文を返す（掴んでいなければ
    /// <see langword="null"/>）。ファイルの DB を持たない方言は常に <see langword="null"/>
    /// </summary>
    public virtual string? HeldFileProblem() => null;

    /// <summary>
    /// 行の DB の外に置くファイルのパス（期待の行の <see cref="RealStage.OutsideFile"/>。行ごとの DB と同じフォルダに置き、DB と一緒に消える）。
    /// ファイルの DB を持たない方言は null
    /// </summary>
    public virtual string? OutsideFilePath => null;

    /// <summary>
    /// DB のトリガーのうち、今は発火できないものの名前（汎用の表明 5d が同期の前後で比べる）。トリガーの判定を持たない方言は
    /// <see langword="null"/>（比べない）
    /// </summary>
    /// <remarks>判定は製品の実行器の最後の守りと同じ部品を通す（写しを作らない）。</remarks>
    public virtual System.Collections.Generic.IReadOnlySet<string>? BrokenTriggers() => null;

    /// <summary>
    /// DB のビューの出力の列の名前と元の列（「表.列」・式の列は <see langword="null"/>・出力の列の順）。汎用の表明 5f が同期の前後で比べる。
    /// 元の列を読めない方言は <see langword="null"/>（比べない）。読めないビューは載せない
    /// </summary>
    public virtual System.Collections.Generic.IReadOnlyDictionary<
        string,
        System.Collections.Generic.IReadOnlyList<(string Name, string? Origin)>
    >? ViewColumnOrigins() => null;

    /// <summary>識別子を引用する</summary>
    public abstract string Quote(string identifier);

    /// <summary>種類と長さ（精度）から方言の型名を作る</summary>
    public abstract string TypeName(FuzzTypeKind kind, int length);

    /// <summary>
    /// 整数の列 <paramref name="source"/> に 1 を足す計算列（生成列）を後から足す文。
    /// QuickER の DDL は式を持たないので、計算列は DB を作った後でこの文で足す
    /// </summary>
    public abstract string AddComputedColumnSql(string table, string column, string source);

    /// <summary>
    /// 既存の列に既定値を足す文（<paramref name="literal"/> はその列の型のリテラル）。ALTER で既定値を足せない方言は null
    /// </summary>
    public abstract string? AddColumnDefaultSql(string table, string column, string literal);

    /// <summary>文字列のリテラル</summary>
    public virtual string StringLiteral(string value) => $"'{value.Replace("'", "''")}'";

    /// <summary>
    /// 文を同期の実行器を通さずに 1 つのコマンドで流す（<see cref="CreateQueryConnection"/> の接続・失敗は例外）。実行器の検査
    /// （SQLite の壊れたビュー・外部キー違反の増加）を通らない前提を作るためにだけ使う
    /// </summary>
    public async Task ExecuteRawAsync(string sql, CancellationToken ct)
    {
        await using var connection = CreateQueryConnection();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>セットアップのスクリプトを同期の実行器で流す（失敗は例外）</summary>
    public async Task ExecuteSetupAsync(string script, CancellationToken ct)
    {
        var result = await Provider
            .SyncExecutor.ExecuteAsync(Settings, script, ct)
            .ConfigureAwait(false);

        if (!result.Committed)
        {
            throw new InvalidOperationException(
                $"[{Name}] setup script failed: {result.Error}\n{script}"
            );
        }
    }
}

/// <summary>SQLite（実ファイル・Docker 不要）</summary>
/// <remarks>
/// テストの側の接続（行数・探針・問い合わせ・空のファイルの作成）はプールしない。製品の取込・実行器も同じ組み方の接続文字列で
/// ファイルを開くので、テストの側がプールすると、製品がファイルを掴んだままでもテストの接続と区別できない
/// （<see cref="HeldFileProblem"/> が測れない）。
/// </remarks>
internal sealed class SqliteSyncPlanFuzzDialect : SyncPlanFuzzDialect, IDisposable
{
    private SqliteTempDatabase _db = SqliteTempDatabase.Create();

    public override string Name => DialectNames.Sqlite;

    public override IDatabaseProvider Provider { get; } = new SqliteProvider();

    public override bool PlansTableRebuilds => true;

    /// <summary>画面の取込と同じ接続文字列（接続プロファイルのパスから <see cref="SqliteConnectionStringFactory"/> で組む）</summary>
    public override string ImportConnectionString => SqliteConnectionStringFactory.Build(Settings);

    public override DbConnectionSettings Settings => new() { FilePath = _db.FilePath };

    /// <inheritdoc />
    public override string? OutsideFilePath => _db.FilePath + ".outside.db";

    /// <summary>
    /// 行の数・探針の読み取りの接続（照合順序 <see cref="TestCollation"/> と関数 <see cref="TestFunction"/> を登録する＝DB の外の関数を使う
    /// 仮想の生成列も読める。製品の取込・実行器の接続は登録しない）
    /// </summary>
    public override DbConnection CreateConnection() =>
        WithTestDefinitions(new SqliteConnection(NonPooled(_db.ReadOnlyConnectionString)));

    /// <summary>
    /// 問い合わせ・生の準備の接続（照合順序 <see cref="TestCollation"/> と関数 <see cref="TestFunction"/> を登録する＝DB の外で登録した
    /// 照合順序・関数を使う索引・生成列を、期待の行の生の準備で作れる。製品の取込・実行器の接続は登録しない）
    /// </summary>
    public override DbConnection CreateQueryConnection() =>
        WithTestDefinitions(new SqliteConnection(NonPooled(_db.ReadWriteConnectionString)));

    /// <summary>テストの側の接続に照合順序 <see cref="TestCollation"/> と関数 <see cref="TestFunction"/> を登録する</summary>
    /// <remarks>
    /// 関数は開いた後に登録する（開く前の登録は決定的の印を落とし、索引の式・生成列で non-deterministic functions prohibited になる）。
    /// </remarks>
    private static SqliteConnection WithTestDefinitions(SqliteConnection connection)
    {
        connection.CreateCollation(TestCollation, (a, b) => string.CompareOrdinal(a, b));
        connection.StateChange += (_, e) =>
        {
            if (e.CurrentState == System.Data.ConnectionState.Open)
            {
                connection.CreateFunction(TestFunction, (string? s) => s, isDeterministic: true);
            }
        };
        return connection;
    }

    /// <summary>テストの側の接続だけが登録する照合順序の名前（製品の接続には無い）</summary>
    public const string TestCollation = "quicker_test_collation";

    /// <summary>テストの側の接続だけが登録する関数の名前（引数の文字列をそのまま返す・製品の接続には無い）</summary>
    public const string TestFunction = "quicker_test_function";

    /// <summary>
    /// 種ごとに新しいファイルを作る（前の種のジャーナルを持ち越さない）。
    /// 同期の実行器は既存のファイルしか開かないので、ここで空のファイルを作っておく
    /// </summary>
    public override async Task ResetAsync(CancellationToken ct)
    {
        _db.Dispose();
        _db = SqliteTempDatabase.Create();
        await using var connection = new SqliteConnection(
            NonPooled(_db.ReadWriteCreateConnectionString)
        );
        await connection.OpenAsync(ct).ConfigureAwait(false);
    }

    /// <summary>DB のファイルを排他で開けなければ問題の文を返す（テストの側の接続はプールしないので、掴んでいるのは製品の接続）</summary>
    /// <remarks>
    /// Windows では掴まれたファイルを排他で開けず、移動・削除と同じ答えになる。Linux の排他（flock）は SQLite のロック（fcntl）と
    /// 関係しないので常に開け、この表明は Windows でだけ効く（掴んだファイルを移動・削除できないのは Windows の問題）。
    /// </remarks>
    public override string? HeldFileProblem()
    {
        try
        {
            using var exclusive = File.Open(
                _db.FilePath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None
            );
            return null;
        }
        catch (IOException ex)
        {
            return $"the database file is still held by a product connection after the row ({ex.Message})";
        }
    }

    /// <summary>DB のトリガーのうち今は発火できないもの（製品の <see cref="SqliteTriggers.CollectBroken"/> を通す）</summary>
    public override System.Collections.Generic.IReadOnlySet<string>? BrokenTriggers()
    {
        using var connection = new SqliteConnection(NonPooled(_db.ReadWriteConnectionString));
        connection.Open();

        return SqliteTriggers.CollectBroken(connection, null, DbCommands.DefaultTimeoutSeconds);
    }

    /// <summary>DB のビューの出力の列の名前と元の列（SQLite の列のメタデータ＝<c>GetSchemaTable</c> の ColumnName・BaseTableName・BaseColumnName）</summary>
    public override System.Collections.Generic.IReadOnlyDictionary<
        string,
        System.Collections.Generic.IReadOnlyList<(string Name, string? Origin)>
    >? ViewColumnOrigins()
    {
        using var connection = new SqliteConnection(NonPooled(_db.ReadWriteConnectionString));
        connection.Open();

        return ReadViewColumnOrigins(connection);
    }

    /// <summary>開いた接続の DB のビューの出力の列の名前と元の列（読めないビューは載せない）</summary>
    /// <param name="connection">開いた SQLite の接続</param>
    public static System.Collections.Generic.IReadOnlyDictionary<
        string,
        System.Collections.Generic.IReadOnlyList<(string Name, string? Origin)>
    > ReadViewColumnOrigins(SqliteConnection connection)
    {
        var views = new System.Collections.Generic.List<string>();

        using (var list = connection.CreateCommand())
        {
            list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'view';";
            using var reader = list.ExecuteReader();

            while (reader.Read())
            {
                views.Add(reader.GetString(0));
            }
        }

        var origins = new System.Collections.Generic.Dictionary<
            string,
            System.Collections.Generic.IReadOnlyList<(string Name, string? Origin)>
        >(StringComparer.Ordinal);

        foreach (var view in views)
        {
            try
            {
                using var probe = connection.CreateCommand();
                probe.CommandText =
                    $"SELECT * FROM {QuickER.Provider.Sqlite.SqliteIdentifier.QuoteSimple(view)} LIMIT 0;";
                using var reader = probe.ExecuteReader();
                var schema = reader.GetSchemaTable();
                var columns = new System.Collections.Generic.List<(string Name, string? Origin)>();

                foreach (System.Data.DataRow row in schema.Rows)
                {
                    columns.Add(
                        (
                            (string)row["ColumnName"],
                            row["BaseTableName"] is string table
                            && row["BaseColumnName"] is string column
                                ? $"{table}.{column}"
                                : null
                        )
                    );
                }

                origins[view] = columns;
            }
            catch (SqliteException)
            {
                // 読めないビューは載せない（読めなくなったビューは製品の実行器と表明 1 が見る）
            }
        }

        return origins;
    }

    /// <summary>接続文字列にプールなしを立てる</summary>
    private static string NonPooled(string connectionString) =>
        new SqliteConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;

    public override string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    public override string TypeName(FuzzTypeKind kind, int length) =>
        kind switch
        {
            FuzzTypeKind.Int => "INTEGER",
            FuzzTypeKind.BigInt => "BIGINT",
            FuzzTypeKind.VarChar => $"VARCHAR({length})",
            FuzzTypeKind.Decimal => $"NUMERIC({length},2)",
            FuzzTypeKind.DateTime => "DATETIME",
            FuzzTypeKind.FixedChar => $"CHAR({length})",
            FuzzTypeKind.Binary => "BLOB",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public override bool DistinguishesSameSetConstraints => false;

    /// <inheritdoc/>
    public override string? PrecisionlessDecimalTypeName => "NUMERIC";

    /// <summary>SQLite は宣言の型をそのまま覚え、精度を持たない（既定の精度の別の綴りも無い）</summary>
    public override int DefaultDateTimePrecision => 0;

    /// <summary>SQLite は型の長さに上限を持たない（宣言は検査されない）</summary>
    public override (FuzzTypeKind Kind, int Length)? LimitType => null;

    public override char SymbolCharacter => '"';

    public override string BinaryLiteral(string hex) => $"X'{hex}'";

    public override string AddComputedColumnSql(string table, string column, string source) =>
        $"ALTER TABLE {Quote(table)} ADD COLUMN {Quote(column)} INTEGER GENERATED ALWAYS AS ({Quote(source)} + 1) VIRTUAL;";

    /// <summary>SQLite は ALTER で既定値を足せない（表を作り直すしかない）</summary>
    public override string? AddColumnDefaultSql(string table, string column, string literal) =>
        null;

    public void Dispose() => _db.Dispose();
}

/// <summary>MySQL 8.4（Testcontainers）</summary>
internal sealed class MySqlSyncPlanFuzzDialect(MySqlContainerFixture fixture) : SyncPlanFuzzDialect
{
    public override string Name => DialectNames.MySql;

    public override bool ScenarioRowsWithdrawUniqueRebuild => true;

    public override IDatabaseProvider Provider { get; } = new MySqlProvider();

    public override string ImportConnectionString => fixture.ConnectionString;

    public override DbConnectionSettings Settings => fixture.ToDbConnectionSettings();

    public override DbConnection CreateConnection() =>
        new MySqlConnection(fixture.ConnectionString);

    public override DbConnection CreateAdminConnection() =>
        new MySqlConnection(fixture.RootConnectionString);

    public override Task ExecuteAdminAsync(string sql, CancellationToken ct) =>
        fixture.ExecuteAsRootAsync(sql, ct);

    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    public override string Quote(string identifier) => $"`{identifier.Replace("`", "``")}`";

    public override string TypeName(FuzzTypeKind kind, int length) =>
        kind switch
        {
            FuzzTypeKind.Int => "int",
            FuzzTypeKind.BigInt => "bigint",
            FuzzTypeKind.VarChar => $"varchar({length})",
            FuzzTypeKind.Decimal => $"decimal({length},2)",
            FuzzTypeKind.DateTime when length == DefaultDateTimePrecision => "datetime",
            FuzzTypeKind.DateTime => $"datetime({length})",
            FuzzTypeKind.FixedChar => $"char({length})",
            FuzzTypeKind.Binary => $"varbinary({length})",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public override int DefaultDateTimePrecision => 0;

    /// <summary>
    /// <c>char(255)</c>（固定長の文字列の上限）。可変長の文字列の上限（<c>varchar(16383)</c>）は主キーの列と合わせると
    /// 行の上限 65,535 バイトを超えるので、主キーの列を必ず持つ総当たりの表では作れない（DB の事実）
    /// </summary>
    public override (FuzzTypeKind Kind, int Length)? LimitType => (FuzzTypeKind.FixedChar, 255);

    public override string? RespelledTypeName(FuzzTypeKind kind, int length) =>
        kind == FuzzTypeKind.DateTime && length == DefaultDateTimePrecision ? "datetime(0)" : null;

    public override char SymbolCharacter => '`';

    public override string BinaryLiteral(string hex) => $"X'{hex}'";

    public override string AddComputedColumnSql(string table, string column, string source) =>
        $"ALTER TABLE {Quote(table)} ADD COLUMN {Quote(column)} int GENERATED ALWAYS AS ({Quote(source)} + 1) VIRTUAL;";

    public override string? AddColumnDefaultSql(string table, string column, string literal) =>
        $"ALTER TABLE {Quote(table)} ALTER COLUMN {Quote(column)} SET DEFAULT {literal};";

    /// <inheritdoc/>
    /// <remarks>MySQL の「スキーマ」はデータベース（外部キーの名前の範囲）。</remarks>
    public override string? NetOtherSchema => "fz";

    /// <inheritdoc/>
    public override string? NetDefaultSideSchema => "fy";
}

/// <summary>SQL Server 2022（Testcontainers）</summary>
internal sealed class SqlServerSyncPlanFuzzDialect(SqlServerContainerFixture fixture)
    : SyncPlanFuzzDialect
{
    public override string Name => DialectNames.SqlServer;

    public override IDatabaseProvider Provider { get; } = new SqlServerProvider();

    public override string ImportConnectionString => fixture.ConnectionString;

    public override DbConnectionSettings Settings => fixture.ToDbConnectionSettings();

    public override bool AllowCascade => false;

    /// <inheritdoc/>
    public override bool UniqueAllowsRepeatedNull => false;

    public override DbConnection CreateConnection() => new SqlConnection(fixture.ConnectionString);

    /// <summary>表を全部消し、別のスキーマ（<see cref="OtherSchema"/>）が無ければ作る（スキーマは消さずに使い回す）</summary>
    public override async Task ResetAsync(CancellationToken ct)
    {
        await fixture.ResetSchemaAsync(ct).ConfigureAwait(false);
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"IF SCHEMA_ID(N'{OtherSchema}') IS NULL EXEC(N'CREATE SCHEMA {Quote(OtherSchema)}');";
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public override string Quote(string identifier) => $"[{identifier.Replace("]", "]]")}]";

    public override string OtherSchema => "fz";

    /// <inheritdoc/>
    public override string? NetTableSchema => "fs";

    public override string QuoteTable(string table) =>
        SchemaQualifiedName.Split(table) is ({ } schema, var name)
            ? $"{Quote(schema)}.{Quote(name)}"
            : Quote(table);

    public override string TypeName(FuzzTypeKind kind, int length) =>
        kind switch
        {
            FuzzTypeKind.Int => "int",
            FuzzTypeKind.BigInt => "bigint",
            FuzzTypeKind.VarChar => $"nvarchar({length})",
            FuzzTypeKind.Decimal => $"decimal({length},2)",
            FuzzTypeKind.DateTime when length == DefaultDateTimePrecision => "datetime2",
            FuzzTypeKind.DateTime => $"datetime2({length})",
            FuzzTypeKind.FixedChar => $"nchar({length})",
            FuzzTypeKind.Binary => $"varbinary({length})",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public override int DefaultDateTimePrecision => 7;

    /// <summary>
    /// <c>nvarchar(4000)</c>（可変長の Unicode 文字列の上限）。固定長の <c>nchar(4000)</c> は 8,000 バイトの固定長の列で、
    /// ほかの列と合わせると行の上限 8,060 バイトを CREATE の時点で超えるので使わない（DB の事実）
    /// </summary>
    public override (FuzzTypeKind Kind, int Length)? LimitType => (FuzzTypeKind.VarChar, 4000);

    public override string? RespelledTypeName(FuzzTypeKind kind, int length) =>
        kind == FuzzTypeKind.DateTime && length == DefaultDateTimePrecision ? "datetime2(7)" : null;

    public override char SymbolCharacter => ']';

    public override string BinaryLiteral(string hex) => $"0x{hex}";

    public override string StringLiteral(string value) => "N" + base.StringLiteral(value);

    public override string AddComputedColumnSql(string table, string column, string source) =>
        $"ALTER TABLE {QuoteTable(table)} ADD {Quote(column)} AS ({Quote(source)} + 1);";

    public override string? AddColumnDefaultSql(string table, string column, string literal) =>
        $"ALTER TABLE {QuoteTable(table)} ADD CONSTRAINT {Quote($"DF_{table}_{column}")} DEFAULT ({literal}) FOR {Quote(column)};";
}

/// <summary>PostgreSQL（Testcontainers）</summary>
internal sealed class PostgreSqlSyncPlanFuzzDialect(PostgreSqlContainerFixture fixture)
    : SyncPlanFuzzDialect
{
    public override string Name => DialectNames.PostgreSql;

    public override IDatabaseProvider Provider { get; } = new PostgreSqlProvider();

    public override DbConnection CreateConnection() =>
        new NpgsqlConnection(fixture.ConnectionString);

    /// <inheritdoc/>
    public override string? PrecisionlessDecimalTypeName => "numeric";

    public override string ImportConnectionString => fixture.ConnectionString;

    public override DbConnectionSettings Settings => fixture.ToDbConnectionSettings();

    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    public override string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    public override string TypeName(FuzzTypeKind kind, int length) =>
        kind switch
        {
            FuzzTypeKind.Int => "integer",
            FuzzTypeKind.BigInt => "bigint",
            FuzzTypeKind.VarChar => $"varchar({length})",
            FuzzTypeKind.Decimal => $"numeric({length},2)",
            FuzzTypeKind.DateTime when length == DefaultDateTimePrecision => "timestamp",
            FuzzTypeKind.DateTime => $"timestamp({length})",
            FuzzTypeKind.FixedChar => $"char({length})",
            FuzzTypeKind.Binary => "bytea",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public override int DefaultDateTimePrecision => 6;

    /// <summary><c>varchar(10485760)</c>（長さの上限）</summary>
    public override (FuzzTypeKind Kind, int Length)? LimitType => (FuzzTypeKind.VarChar, 10485760);

    public override string? RespelledTypeName(FuzzTypeKind kind, int length) =>
        kind == FuzzTypeKind.DateTime && length == DefaultDateTimePrecision ? "timestamp(6)" : null;

    public override char SymbolCharacter => '"';

    public override string BinaryLiteral(string hex) => $"decode('{hex}', 'hex')";

    public override string AddComputedColumnSql(string table, string column, string source) =>
        $"ALTER TABLE {Quote(table)} ADD COLUMN {Quote(column)} integer GENERATED ALWAYS AS ({Quote(source)} + 1) STORED;";

    public override string? AddColumnDefaultSql(string table, string column, string literal) =>
        $"ALTER TABLE {Quote(table)} ALTER COLUMN {Quote(column)} SET DEFAULT {literal};";

    /// <inheritdoc/>
    public override string? NetOtherSchema => "fz";

    /// <inheritdoc/>
    public override string? NetTableSchema => "fs";
}

/// <summary>Oracle（Testcontainers・既定では流さない＝<see cref="OracleSyncPlanFuzzTests"/> を参照）</summary>
internal sealed class OracleSyncPlanFuzzDialect(OracleContainerFixture fixture)
    : SyncPlanFuzzDialect
{
    public override string Name => DialectNames.Oracle;

    /// <inheritdoc/>
    public override bool UniqueComparesPartiallyNullKeys => true;

    public override bool AllowDuplicateForeignKeys => false;

    public override bool AllowDuplicateUniqueConstraints => false;

    /// <inheritdoc/>
    public override string? PrecisionlessDecimalTypeName => "NUMBER";

    /// <inheritdoc/>
    /// <remarks>固定長は <c>CHAR(n CHAR)</c>・可変長は <c>NVARCHAR2(n)</c> で系統が違うので、同じ系統の相手（<c>VARCHAR2(n CHAR)</c>・<c>NCHAR(n)</c>）を返す。</remarks>
    public override string SwappedLengthTypeName(FuzzTypeKind kind, int length) =>
        kind == FuzzTypeKind.FixedChar ? $"VARCHAR2({length} CHAR)" : $"NCHAR({length})";

    public override IDatabaseProvider Provider { get; } = new OracleProvider();

    public override DbConnection CreateConnection() =>
        new OracleConnection(fixture.ConnectionString);

    public override DbConnection CreateAdminConnection() =>
        new OracleConnection(fixture.SystemConnectionString);

    public override Task ExecuteAdminAsync(string sql, CancellationToken ct) =>
        fixture.ExecuteAsSystemAsync(sql, ct);

    public override string ImportConnectionString => fixture.ConnectionString;

    public override DbConnectionSettings Settings => fixture.ToDbConnectionSettings();

    public override Task ResetAsync(CancellationToken ct) => fixture.ResetSchemaAsync(ct);

    public override string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    public override string TypeName(FuzzTypeKind kind, int length) =>
        kind switch
        {
            FuzzTypeKind.Int => "NUMBER(10)",
            FuzzTypeKind.BigInt => "NUMBER(19)",
            FuzzTypeKind.VarChar => $"NVARCHAR2({length})",
            FuzzTypeKind.Decimal => $"NUMBER({length},2)",
            FuzzTypeKind.DateTime when length == DefaultDateTimePrecision => "TIMESTAMP",
            FuzzTypeKind.DateTime => $"TIMESTAMP({length})",
            // 長さの単位語つき（取込は char_used = 'C' の列にだけ単位語を書く）
            FuzzTypeKind.FixedChar => $"CHAR({length} CHAR)",
            FuzzTypeKind.Binary => $"RAW({length})",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    public override int DefaultDateTimePrecision => 6;

    /// <summary><c>NVARCHAR2(2000)</c>（<c>MAX_STRING_SIZE = STANDARD</c> の上限）</summary>
    public override (FuzzTypeKind Kind, int Length)? LimitType => (FuzzTypeKind.VarChar, 2000);

    public override string? RespelledTypeName(FuzzTypeKind kind, int length) =>
        kind == FuzzTypeKind.DateTime && length == DefaultDateTimePrecision ? "TIMESTAMP(6)" : null;

    public override char SymbolCharacter => '\'';

    public override string DateTimeLiteral(int row) => "TIMESTAMP " + base.DateTimeLiteral(row);

    public override string BinaryLiteral(string hex) => $"HEXTORAW('{hex}')";

    public override string AddComputedColumnSql(string table, string column, string source) =>
        $"ALTER TABLE {Quote(table)} ADD ({Quote(column)} NUMBER(10) GENERATED ALWAYS AS ({Quote(source)} + 1) VIRTUAL);";

    public override string? AddColumnDefaultSql(string table, string column, string literal) =>
        $"ALTER TABLE {Quote(table)} MODIFY ({Quote(column)} DEFAULT {literal});";

    /// <inheritdoc/>
    /// <remarks>Oracle の「スキーマ」は別のユーザー（制約の名前は所有者ごと）。</remarks>
    public override string? NetOtherSchema => "fz";

    /// <inheritdoc/>
    public override string? NetDefaultSideSchema => "fy";
}
