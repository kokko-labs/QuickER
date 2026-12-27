using System.Collections;
using System.Reflection;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>新しい読み込みの文脈で初めて使う静的な集合の表の 1 行の入力</summary>
/// <param name="Expected">インバリアントとトルコ語のカルチャのどちらで初めて呼んでも返す答え</param>
/// <param name="Call">読み込み直した <c>QuickER.Provider</c> のアセンブリを受け、呼んだ答えを文字列で返す呼び出し</param>
internal sealed record FreshContextStaticCase(string Expected, Func<Assembly, string> Call);

/// <summary>QuickER.Provider の静的な集合を、新しい読み込みの文脈で初めて使う表の行</summary>
/// <remarks>
/// <para>
/// 対象は、静的な初期化子で語・種別の集合を作る 4 つの型（<c>TableRebuildAttributeDetector</c> の検出の正規表現・
/// <c>SqlTypeText</c> の列定義の句の語・<c>SchemaTableEntry</c> の表のキーの比較の正規表現・<c>CanonicalTypeToken</c> の種別名と
/// 引数を持つ種別）。行ごとに <c>QuickER.Provider.dll</c> を新しい読み込みの文脈へ読み込み直し、型を初めて使う呼び出しの答えを見る。
/// </para>
/// <para>
/// 語と種別名の一覧はこの表が正本で、製品の集合から写さない（写すと、製品の語を減らしたときにテストも一緒に減る）。
/// 集合の行（<c>*-set-matches-table</c>）は製品の静的なフィールドを読み、表の一覧と同じ集合であることを確かめる（製品が語を足しても減らしても赤）。
/// 語ごとの行は、その語だけで答えが変わる入力を流す。
/// </para>
/// <para>
/// 変異テストのテストサーバーは変異ごとに作り直されないので、既定の読み込みの文脈の型は、最初に初期化したときの static の変異の値を持ち続ける。
/// 読み込み直した型はその時点の変異の下で初期化し直すので、この表の行はサーバーの状態に依らず static の変異を殺す
/// （<c>tests/QuickER.Tests/TestSupport/CLAUDE.md</c>「変異テスト（Stryker.NET）」）。
/// </para>
/// <para>
/// 表の静的な初期化は製品のコードを走らせない（行は型と関数の名前と入力の値だけを持ち、呼び出しは行を流すときに組む）。
/// </para>
/// </remarks>
internal static class FreshContextStaticRows
{
    /// <summary>SQLite の再構築で失われる属性のトークン（列の属性 → 制約の句 → テーブルオプションの並び）</summary>
    private static readonly string[] DetectorTokens =
    [
        "AUTOINCREMENT",
        "DEFAULT",
        "CHECK",
        "COLLATE",
        "GENERATED",
        "ON CONFLICT",
        "DEFERRABLE",
        "WITHOUT ROWID",
        "STRICT",
    ];

    /// <summary>型表記の 2 語目以降に現れたら型表記を断る、列定義の句の語</summary>
    private static readonly string[] ColumnClauseWords =
    [
        "NOT",
        "NULL",
        "DEFAULT",
        "PRIMARY",
        "KEY",
        "REFERENCES",
        "CHECK",
        "GENERATED",
        "IDENTITY",
        "COLLATE",
        "UNIQUE",
        "ON",
        "AS",
        "AUTO_INCREMENT",
        "AUTOINCREMENT",
        "INVISIBLE",
        "VISIBLE",
        "CONSTRAINT",
        "DEFERRABLE",
    ];

    /// <summary>正規型のトークンの種別名と、往復する代表のトークン</summary>
    private static readonly (string Name, string Token)[] CanonicalTokens =
    [
        ("boolean", "boolean"),
        ("tinyint", "tinyint"),
        ("smallint", "smallint"),
        ("int32", "int32"),
        ("int64", "int64"),
        ("decimal", "decimal(10,2)"),
        ("float32", "float32"),
        ("float64", "float64"),
        ("money", "money"),
        ("string", "string(10)"),
        ("ansistring", "ansistring(10)"),
        ("fixedstring", "fixedstring(10)"),
        ("ansifixedstring", "ansifixedstring(10)"),
        ("binary", "binary(10)"),
        ("fixedbinary", "fixedbinary(10)"),
        ("date", "date"),
        ("time", "time(3)"),
        ("datetime", "datetime(3)"),
        ("datetimeoffset", "datetimeoffset(3)"),
        ("guid", "guid"),
        ("xml", "xml"),
        ("json", "json"),
        ("rowversion", "rowversion"),
    ];

    /// <summary>行の表</summary>
    public static ScenarioTable<FreshContextStaticCase> Table =>
        new(
            EngineIds.Dialect,
            [
                .. DetectorRows(),
                .. SqlTypeTextRows(),
                .. SchemaTableEntryRows(),
                .. CanonicalTypeTokenRows(),
            ]
        );

    /// <summary>再構築で失われる属性の検出の行</summary>
    private static IEnumerable<ScenarioRow<FreshContextStaticCase>> DetectorRows()
    {
        yield return Row(
            "detector-tokens-set-matches-table",
            "検出の 3 つの表（列の属性・制約の句・テーブルオプション）のトークンが表の一覧と同じ",
            string.Join(",", DetectorTokens),
            assembly =>
                string.Join(
                    ",",
                    new[] { "Keywords", "ClauseKeywords", "TableOptionKeywords" }.SelectMany(
                        field =>
                            (
                                (IEnumerable)StaticField(
                                    assembly,
                                    "TableRebuildAttributeDetector",
                                    field
                                )
                            )
                                .Cast<object>()
                                .Select(entry =>
                                    (string)entry.GetType().GetField("Item1")!.GetValue(entry)!
                                )
                    )
                )
        );

        // 入力は小文字で書く（大文字小文字を無視する比較が書式のカルチャに依ると、トルコ語では i と I が対応しない）
        (string Id, string Sql, string Expected)[] cases =
        [
            (
                "autoincrement",
                "create table t (a integer primary key autoincrement)",
                "AUTOINCREMENT"
            ),
            ("default", "create table t (a int default 1)", "DEFAULT"),
            ("check", "create table t (a int check (a > 0))", "CHECK"),
            ("collate", "create table t (a text collate nocase)", "COLLATE"),
            ("generated", "create table t (a int generated always as (1))", "GENERATED"),
            ("shorthand-generated", "create table t (a int, b int as (a + 1))", "GENERATED"),
            ("on-conflict", "create table t (a int unique on conflict replace)", "ON CONFLICT"),
            (
                "deferrable",
                "create table t (a int references p(id) deferrable initially deferred)",
                "DEFERRABLE"
            ),
            ("without-rowid", "create table t (a int primary key) without rowid", "WITHOUT ROWID"),
            ("strict", "create table t (a int) strict", "STRICT"),
            (
                "set-default-is-not-default",
                "create table t (a int references p(id) on delete set default)",
                ""
            ),
            (
                "not-deferrable-is-not-deferred",
                "create table t (a int references p(id) not deferrable initially deferred)",
                ""
            ),
            // 本体の中の 1 つだけの - はコメントの始まりでない（コメントは -- だけ。その後ろの属性も見る）
            (
                "lone-minus-is-not-comment",
                "create table t (a int check (a > -1) collate nocase)",
                "CHECK,COLLATE"
            ),
            // ブロックのコメントを取り除いた跡は空白 1 つだけで、閉じの / を本体に残さない（省略形の生成列の AS ( をつなぐ）
            (
                "block-comment-leaves-only-separator",
                "create table t (a int, b int as/*c*/(a + 1))",
                "GENERATED"
            ),
            (
                "all-groups",
                "create table t (a integer primary key autoincrement, b text collate nocase, c int, "
                    + "foreign key (c) references p(id) deferrable initially deferred) without rowid, strict",
                "AUTOINCREMENT,COLLATE,DEFERRABLE,WITHOUT ROWID,STRICT"
            ),
        ];

        foreach (var (id, sql, expected) in cases)
        {
            yield return Row(
                $"detector-{id}",
                $"検出は {sql} から {(expected.Length == 0 ? "何も" : expected + " を")}見つける",
                expected,
                assembly =>
                    string.Join(
                        ",",
                        (IReadOnlyList<string>)
                            Invoke(assembly, "TableRebuildAttributeDetector", "Detect", sql)!
                    )
            );
        }
    }

    /// <summary>型表記の安全の判定の行</summary>
    private static IEnumerable<ScenarioRow<FreshContextStaticCase>> SqlTypeTextRows()
    {
        yield return Row(
            "sql-type-text-words-set-matches-table",
            "列定義の句の語の集合が表の一覧と同じ",
            string.Join(",", ColumnClauseWords.Order(StringComparer.Ordinal)),
            assembly =>
                string.Join(
                    ",",
                    (
                        (IEnumerable<string>)
                            StaticField(assembly, "SqlTypeText", "ColumnClauseKeywords")
                    ).Order(StringComparer.Ordinal)
                )
        );

        // 後ろに置ける語の並び・複数語の名前の集合も、読み込み直した型で写しと比べる
        foreach (
            var (field, words) in new (string, IReadOnlyList<string>)[]
            {
                ("MultiWordNames", DialectTypeRows.MultiWordTypeNames),
                ("Qualifiers", DialectTypeRows.TypeQualifiers),
                ("IntervalRanges", DialectTypeRows.IntervalRanges),
                ("CharacterSetIntroducers", DialectTypeRows.CharacterSetIntroducers),
            }
        )
        {
            yield return Row(
                $"sql-type-text-{field.ToLowerInvariant()}-matches-table",
                $"型の書き方の集合 {field} が表の一覧と同じ",
                string.Join(",", words.Order(StringComparer.Ordinal)),
                assembly =>
                    string.Join(
                        ",",
                        ((IEnumerable<string>)StaticField(assembly, "SqlTypeText", field)).Order(
                            StringComparer.Ordinal
                        )
                    )
            );
        }

        // 2 語目に語を置いた表記がどれも型表記の形には当たること（語の集合だけが断る）を、語でない 2 語目の対照の行で確かめる。
        // 方言は、任意の語の並びを受ける SQLite（ほかの方言は、語の集合を見る前の並びの一覧でも断る）
        foreach (var neutral in new[] { "varying", "with_zone" })
        {
            yield return SafeRow(
                $"sql-type-text-neutral-{neutral}",
                $"int {neutral}",
                true,
                "語でない 2 語目は通す（対照）"
            );
        }

        foreach (var word in ColumnClauseWords)
        {
            yield return SafeRow(
                $"sql-type-text-word-{word.ToLowerInvariant()}",
                $"int {word.ToLowerInvariant()}",
                false,
                $"2 語目の {word} は列定義の句として断る"
            );
        }
    }

    /// <summary>テーブル辞書のキーの比較の行</summary>
    private static IEnumerable<ScenarioRow<FreshContextStaticCase>> SchemaTableEntryRows()
    {
        (string Id, string Left, string Right, bool Expected, string Description)[] cases =
        [
            (
                "bracket-padding-ignored",
                "[ a ]",
                "[a]",
                true,
                "角括弧の内側の前後の空白を無視して同じキーとみなす"
            ),
            ("different-names-differ", "[a]", "[b]", false, "名前が違えば別のキー（対照）"),
        ];

        foreach (var (id, left, right, expected, description) in cases)
        {
            yield return Row(
                $"schema-table-entry-{id}",
                description,
                expected.ToString(),
                assembly =>
                {
                    var comparer = assembly
                        .GetType("QuickER.Provider.SchemaTableEntry", throwOnError: true)!
                        .GetProperty("KeyComparer")!
                        .GetValue(null)!;

                    return ((IEqualityComparer<string>)comparer).Equals(left, right).ToString();
                }
            );
        }
    }

    /// <summary>正規型のトークンの往復の行</summary>
    private static IEnumerable<ScenarioRow<FreshContextStaticCase>> CanonicalTypeTokenRows()
    {
        yield return Row(
            "canonical-type-token-names-set-matches-table",
            "トークンの種別名の集合が表の一覧と同じ",
            string.Join(
                ",",
                CanonicalTokens.Select(token => token.Name).Order(StringComparer.Ordinal)
            ),
            assembly =>
                string.Join(
                    ",",
                    ((IEnumerable)StaticField(assembly, "CanonicalTypeToken", "KindNames"))
                        .Cast<object>()
                        .Select(pair =>
                            (string)pair.GetType().GetProperty("Value")!.GetValue(pair)!
                        )
                        .Order(StringComparer.Ordinal)
                )
        );

        foreach (var (name, token) in CanonicalTokens)
        {
            yield return Row(
                $"canonical-type-token-{name}",
                $"トークン {token} を読んで書くと同じトークンに戻る",
                token,
                assembly =>
                {
                    object?[] arguments = [token, null];

                    return (bool)Invoke(assembly, "CanonicalTypeToken", "TryParse", arguments)!
                        ? (string)Invoke(assembly, "CanonicalTypeToken", "Format", arguments[1])!
                        : "parse-failed";
                }
            );
        }
    }

    private static ScenarioRow<FreshContextStaticCase> SafeRow(
        string id,
        string dataType,
        bool expected,
        string description
    ) =>
        Row(
            id,
            $"型表記 {dataType}：{description}",
            expected.ToString(),
            assembly =>
                ((bool)Invoke(assembly, "SqlTypeText", "IsSafe", dataType, "sqlite")!).ToString()
        );

    private static ScenarioRow<FreshContextStaticCase> Row(
        string id,
        string description,
        string expected,
        Func<Assembly, string> call
    ) => new(id, null, description, new FreshContextStaticCase(expected, call));

    /// <summary>読み込み直したアセンブリの型の公開の静的な関数を呼ぶ（out の引数は配列に書き戻る）</summary>
    private static object? Invoke(
        Assembly assembly,
        string type,
        string method,
        params object?[] arguments
    ) =>
        assembly
            .GetType("QuickER.Provider." + type, throwOnError: true)!
            .GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments);

    /// <summary>読み込み直したアセンブリの型の非公開の静的なフィールドの値</summary>
    private static object StaticField(Assembly assembly, string type, string field) =>
        assembly
            .GetType("QuickER.Provider." + type, throwOnError: true)!
            .GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
}
