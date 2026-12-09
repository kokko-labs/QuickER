using AwesomeAssertions;
using QuickER.Model;

namespace QuickER.Tests.Model;

/// <summary>
/// 参照アクションと文字列表現の相互変換（<see cref="ForeignKeyReferentialActionHelper"/>）の規則を検証するテストクラス
/// </summary>
/// <remarks>
/// 取込（5 方言）・差分・DBML と Excel 定義書の入出力が共有する正本なので、ここで規則を固定する。
/// SQL Server の取込は <c>SET_NULL</c> の形、DBML は小文字の <c>set null</c> の形を読む。
/// </remarks>
public class ForeignKeyReferentialActionTests
{
    /// <summary>SQL 表記の往復の 1 行（参照アクションの数値と、書く SQL 表記・読み戻した参照アクション）</summary>
    /// <param name="Id">行の名前</param>
    /// <param name="Value">参照アクションの数値（範囲外の値を含む）</param>
    /// <param name="SqlText">書く SQL 表記（画面表示も同じ）</param>
    /// <param name="ReadBack">SQL 表記を読み戻した参照アクション</param>
    public sealed record SqlTextRow(
        string Id,
        int Value,
        string SqlText,
        ForeignKeyReferentialAction ReadBack
    )
    {
        public override string ToString() => Id;
    }

    /// <summary>列挙のどの値も書いて読み戻すと元の値になり、範囲外の値は NO ACTION と書く</summary>
    public static TheoryData<SqlTextRow> SqlTextRows =>
        new()
        {
            new SqlTextRow(
                "no-action",
                (int)ForeignKeyReferentialAction.NoAction,
                "NO ACTION",
                ForeignKeyReferentialAction.NoAction
            ),
            new SqlTextRow(
                "cascade",
                (int)ForeignKeyReferentialAction.Cascade,
                "CASCADE",
                ForeignKeyReferentialAction.Cascade
            ),
            new SqlTextRow(
                "set-null",
                (int)ForeignKeyReferentialAction.SetNull,
                "SET NULL",
                ForeignKeyReferentialAction.SetNull
            ),
            new SqlTextRow(
                "set-default",
                (int)ForeignKeyReferentialAction.SetDefault,
                "SET DEFAULT",
                ForeignKeyReferentialAction.SetDefault
            ),
            // 範囲外の値は NO ACTION と書く（読み戻すと NoAction）
            new SqlTextRow("out-of-range", 99, "NO ACTION", ForeignKeyReferentialAction.NoAction),
        };

    [Theory(
        DisplayName = "参照アクションは SQL 表記へ書いて読み戻すと元の値になる（範囲外は NO ACTION）"
    )]
    [MemberData(nameof(SqlTextRows))]
    public void SqlText_RoundTrips(SqlTextRow row)
    {
        var action = (ForeignKeyReferentialAction)row.Value;

        action.ToSqlText().Should().Be(row.SqlText);
        action.ToDisplayText().Should().Be(row.SqlText);
        ForeignKeyReferentialActionHelper.Parse(row.SqlText).Should().Be(row.ReadBack);
    }

    /// <summary>
    /// 表記ゆれの読みの 1 行（取込値などの文字列表現と、<see cref="ForeignKeyReferentialActionHelper.TryParse"/> の真偽と値・
    /// <see cref="ForeignKeyReferentialActionHelper.Parse"/> の値）
    /// </summary>
    /// <param name="Id">行の名前</param>
    /// <param name="Value">文字列表現</param>
    /// <param name="Recognized">TryParse の真偽</param>
    /// <param name="TryParsed">TryParse が返す値</param>
    /// <param name="Parsed">Parse の値</param>
    public sealed record ParseRow(
        string Id,
        string? Value,
        bool Recognized,
        ForeignKeyReferentialAction TryParsed,
        ForeignKeyReferentialAction Parsed
    )
    {
        public override string ToString() => Id;
    }

    /// <summary>
    /// 前後の空白・アンダースコア・ハイフン・大文字小文字を吸収する。
    /// TryParse は列挙の 4 つの値だけを真で読み、Parse は解釈できない値を NoAction へ倒す
    /// </summary>
    public static TheoryData<ParseRow> ParseRows =>
        new()
        {
            // 列挙の 4 つの値の SQL 表記
            Read("no-action", "NO ACTION", ForeignKeyReferentialAction.NoAction),
            Read("cascade", "CASCADE", ForeignKeyReferentialAction.Cascade),
            Read("set-null", "SET NULL", ForeignKeyReferentialAction.SetNull),
            Read("set-default", "SET DEFAULT", ForeignKeyReferentialAction.SetDefault),
            // 表記ゆれ（SQL Server の取込〔sys.foreign_keys〕の _ の形・DBML の小文字の形を含む）
            Read("underscore", "SET_NULL", ForeignKeyReferentialAction.SetNull),
            Read("hyphen-lower", "set-null", ForeignKeyReferentialAction.SetNull),
            Read("padded-mixed-case", " Set Default ", ForeignKeyReferentialAction.SetDefault),
            Read("underscore-set-default", "SET_DEFAULT", ForeignKeyReferentialAction.SetDefault),
            Read("lower", "cascade", ForeignKeyReferentialAction.Cascade),
            Read("lower-no-action", "no action", ForeignKeyReferentialAction.NoAction),
            Read("underscore-no-action", "NO_ACTION", ForeignKeyReferentialAction.NoAction),
            Read("hyphen-no-action", "No-Action", ForeignKeyReferentialAction.NoAction),
            // 列挙に無い動作・空は TryParse が偽で、Parse は NoAction
            Unread("misspelled", "CASACDE"),
            Unread("unknown", "RESTRICT"),
            Unread("empty", ""),
            Unread("blank", "   "),
            Unread("null", null),
        };

    private static ParseRow Read(string id, string value, ForeignKeyReferentialAction action) =>
        new(id, value, Recognized: true, TryParsed: action, Parsed: action);

    private static ParseRow Unread(string id, string? value) =>
        new(
            id,
            value,
            Recognized: false,
            TryParsed: ForeignKeyReferentialAction.NoAction,
            Parsed: ForeignKeyReferentialAction.NoAction
        );

    [Theory(
        DisplayName = "参照アクションの読みは表記ゆれを吸収し、TryParse は列挙の値だけを読み、Parse は解釈できない値を NoAction にする"
    )]
    [MemberData(nameof(ParseRows))]
    public void Parse_AbsorbsSpellingVariants(ParseRow row)
    {
        var recognized = ForeignKeyReferentialActionHelper.TryParse(row.Value, out var action);

        recognized.Should().Be(row.Recognized);
        action.Should().Be(row.TryParsed);
        ForeignKeyReferentialActionHelper.Parse(row.Value).Should().Be(row.Parsed);
    }
}
