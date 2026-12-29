using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.ValuePools;
using static QuickER.Tests.Provider.DialectTypeRow;

namespace QuickER.Tests.Provider;

/// <summary>型の表記の安全性（<see cref="SqlTypeText.IsSafe"/>）の行</summary>
/// <remarks>
/// SQL Server・PostgreSQL・MySQL・Oracle が受け付ける書き方は「名前＋引数＋決まった後ろの語の並び＋配列」で、4 方言に共通。
/// SQLite は語を限らない（2 語以上の型は引用符で包んで書く）。
/// </remarks>
internal static partial class DialectTypeRows
{
    private static IEnumerable<DialectTypeRow> SafeTextRows() =>
        [
            Catalog("catalog-safe-all-data-types", "5 方言の型カタログの全表記が安全パターンを通る")
                .ExpectAll("ok all-safe=1"),
            .. SafeTextRealWorldRows(),
            .. SafeTextClauseKeywordRows(),
            .. SafeTextListedRows(),
            .. SafeTextUnlistedRows(),
            .. SafeTextOracleFirstWordRows(),
            .. SafeTextQualifiedRows(),
            .. SafeTextRejectedRows(
                "safe-unsafe",
                "SQL を壊せる型表記は安全パターンを通らない",
                [
                    ("drop-table-comment", "int'; DROP TABLE users; --"),
                    ("trailing-quote", "varchar(50)'"),
                    ("crlf", "int\r\nDROP TABLE users"),
                    ("line-comment", "int -- comment"),
                    ("block-comment", "int /* comment */"),
                    ("semicolon", "int; DELETE FROM users"),
                    ("bracket-quoted", "[int]"),
                    ("double-quoted", "\"char\""),
                    ("backtick-quoted", "`int`"),
                    ("backslash", "int\\"),
                    ("hyphenated-word", "user-defined"),
                    // 値リスト型に見せかけてリテラルを閉じる形（\ による脱出は許さない）
                    ("enum-backslash-escape", @"enum('a\','b')"),
                    ("enum-close-literal", "enum('a'; DROP TABLE users; --')"),
                ]
            ),
            SafeText(
                    "safe-too-long",
                    "長さ上限を超える型表記は安全パターンを通らない",
                    new string('a', SqlTypeText.MaxLength + 1)
                )
                .ExpectAll("unsafe"),
            .. SafeTextRejectedRows(
                "safe-hash",
                "# を含む型表記は安全パターンを通らない（MySQL の行末コメント）",
                [("trailing", "int#"), ("trailing-comment", "int# comment"), ("leading", "#int")]
            ),
            .. SafeTextRejectedRows(
                "safe-untrimmed",
                "前後に空白・改行が付いた型表記は安全パターンを通らない",
                [
                    ("newline-go", "\nGO\n"),
                    ("leading-space", " int"),
                    ("trailing-space", "int "),
                    ("both-spaces", " int "),
                    ("leading-tab", "\tint"),
                ]
            ),
            .. SafeTextRejectedRows(
                "safe-smuggled",
                "2 語目以降に列定義の句を含む型表記は安全パターンを通らない",
                [
                    ("not-null", "int NOT NULL"),
                    ("default", "int DEFAULT 0"),
                    ("primary-key", "int PRIMARY KEY"),
                    ("references", "int REFERENCES users"),
                    ("generated-always", "int GENERATED ALWAYS"),
                    ("identity", "int IDENTITY"),
                    ("collate", "varchar(50) COLLATE Latin1_General_BIN"),
                    ("unique", "int UNIQUE"),
                    ("check", "int CHECK"),
                    // 生成列の省略形・自動採番・可視性・名前付きの列制約（図に無い性質が DB 側にだけ生まれる）
                    ("as-space-paren", "int AS (price)"),
                    ("as-paren", "int AS(price)"),
                    ("auto-increment", "int AUTO_INCREMENT"),
                    ("autoincrement", "integer AUTOINCREMENT"),
                    ("invisible", "int INVISIBLE"),
                    ("visible", "int VISIBLE"),
                    ("constraint", "int CONSTRAINT foo"),
                    // 角括弧を引用した名前と読む方言（SQL Server・SQLite）では、句の後ろの配列の表記が名前になる
                    ("references-array", "int REFERENCES[]"),
                    ("references-sized-array", "int REFERENCES[3]"),
                    ("default-sized-array", "int DEFAULT[3]"),
                    ("constraint-sized-array", "int CONSTRAINT[3][3]"),
                    ("not-null-sized-array", "integer NOT NULL[3]"),
                    ("second-word-not-sized-array", "double precision NOT[1]"),
                    ("second-word-clauses-between-arrays", "double precision NOT[1] NULL[1]"),
                ]
            ),
            .. SafeTextRejectedRows(
                "safe-array-size",
                "配列の大きさは末尾の角括弧の中の ASCII の数字（10 桁まで）だけを通す",
                [
                    ("word", "integer[a]"),
                    ("semicolon", "integer[3;]"),
                    ("negative", "integer[-1]"),
                    ("bounds", "integer[1:3]"),
                    ("comma", "integer[3,3]"),
                    ("unclosed", "integer[3"),
                    ("unopened", "integer 3]"),
                    ("second-unclosed", "integer[3]["),
                    ("nested", "integer[[3]]"),
                    ("full-width-digit", "integer[\uFF13]"),
                    ("eleven-digits", "integer[12345678901]"),
                    ("two-spaces", "integer[  3]"),
                    ("followed-by-not-null", "integer[3] NOT NULL"),
                    ("followed-by-word", "integer[3] unsigned"),
                    ("followed-by-statement", "integer[3]; DROP"),
                    ("followed-by-comment", "integer[3]--"),
                    ("newline-inside", "integer[3\n]"),
                    ("newline-after", "integer[3]\n"),
                    ("leading", "[3]"),
                    // 値リスト型の後ろには配列の表記を置けない
                    ("after-enum", "enum('a')[3]"),
                    ("after-enum-unsized", "enum('a')[]"),
                    ("after-set", "set('a','b')[3]"),
                ]
            ),
        ];

    /// <summary>安全でない型表記の行（同じ説明で、表記ごとに 1 行）</summary>
    private static IEnumerable<DialectTypeRow> SafeTextRejectedRows(
        string prefix,
        string description,
        (string Id, string DataType)[] rows
    ) =>
        rows.Select(row =>
            SafeText($"{prefix}-{row.Id}", description, row.DataType).ExpectAll("unsafe")
        );

    /// <summary>複数語の型の名前（製品の一覧の写し）</summary>
    /// <remarks>
    /// 表は静的な初期化で組むので製品を読まない。一致は <see cref="DialectTypeTableTests.TypeWords_MatchSqlTypeText"/> が 2 方向に照合する。
    /// </remarks>
    public static IReadOnlyList<string> MultiWordTypeNames =>
        [
            "double precision",
            "char varying",
            "character varying",
            "national char",
            "national character",
            "national char varying",
            "national character varying",
            "nchar varying",
            "national text",
            "binary varying",
            "bit varying",
            "nchar varchar",
            "national varchar",
            "national varcharacter",
            "long varchar",
            "long varcharacter",
            "long char varying",
            "long character varying",
            "long varbinary",
            "long raw",
        ];

    /// <summary>名前と引数の後ろに置ける語の並び（製品の一覧の写し。文字集合の名前は任意の 1 語で、ここでは <c>latin1</c>）</summary>
    /// <remarks>
    /// 範囲の引数（<c>day(2) to second(6)</c>）と、並びの後ろの <c>array</c>・<c>[]</c> は <see cref="SafeTextListedRows"/> の行が持つ。
    /// </remarks>
    public static IReadOnlyList<string> TypeTails =>
        [
            .. TypeQualifiers,
            .. IntervalRanges,
            "array",
            .. CharacterSetIntroducers.Select(words => $"{words} latin1"),
            .. CharacterSetIntroducers.Select(words => $"{words} latin1 binary"),
        ];

    /// <summary>どの名前の後ろにも置ける、決まった語の並び（製品の一覧の写し）</summary>
    public static IReadOnlyList<string> TypeQualifiers =>
        [
            "unsigned",
            "signed",
            "zerofill",
            "unsigned zerofill",
            "zerofill unsigned",
            "signed zerofill",
            "zerofill signed",
            "with time zone",
            "without time zone",
            "with local time zone",
            "byte",
            "binary",
            "ascii",
            "unicode",
        ];

    /// <summary>文字集合の名前を導く語の並び（製品の一覧の写し）</summary>
    public static IReadOnlyList<string> CharacterSetIntroducers =>
        ["character set", "char set", "charset"];

    /// <summary><c>interval</c> の後ろの範囲（13 通り）</summary>
    public static IReadOnlyList<string> IntervalRanges =>
        [
            "year",
            "month",
            "day",
            "hour",
            "minute",
            "second",
            "year to month",
            "day to hour",
            "day to minute",
            "day to second",
            "hour to minute",
            "hour to second",
            "minute to second",
        ];

    /// <summary>4 方言は通さず、SQLite だけが通す行の期待を書く</summary>
    private static DialectTypeRow ExpectOnlySqliteSafe(DialectTypeRow row)
    {
        foreach (var dialect in DialectNames.All)
        {
            row.Expect(dialect, dialect == DialectNames.Sqlite ? "safe" : "unsafe");
        }

        return row;
    }

    /// <summary>受け付ける書き方の行（複数語の名前・後ろの語の並び・引数と配列の置き場所）</summary>
    private static IEnumerable<DialectTypeRow> SafeTextListedRows()
    {
        const string description =
            "名前＋引数＋決まった後ろの語の並び＋配列の書き方は、どの方言でも通る";
        var types = MultiWordTypeNames
            .SelectMany(name => new[] { name, $"{name}(10)", $"{name}[]" })
            .Concat(
                TypeTails
                    .Except(IntervalRanges)
                    .SelectMany(tail => new[] { $"foo {tail}", $"foo(3) {tail}" })
            )
            .Concat(IntervalRanges.Select(range => $"interval {range}"))
            .Concat([
                "INTERVAL DAY(2) TO SECOND",
                "INTERVAL DAY TO SECOND(6)",
                "INTERVAL DAY(3) TO SECOND(3)",
                "INTERVAL YEAR(4) TO MONTH",
                "interval second(3)",
                "timestamp(3) with time zone[]",
                "interval day to second(3)[]",
                "character varying(10)[]",
                "timestamp with time zone[3]",
                "timestamp with time zone array",
                "timestamp(3) without time zone array[3]",
                "interval day to second(3) array",
                "character varying(10) array",
                "character varying(10) character set latin1",
                "long varchar charset latin1",
                "VARCHAR(30) CHARACTER SET LATIN1",
                "Long Varchar(20)",
                "double  precision",
                "DECIMAL (10, 2) UNSIGNED ZEROFILL",
            ]);

        foreach (var type in types)
        {
            yield return SafeText($"safe-listed-{ListedSlug(type)}", description, type)
                .ExpectAll("safe");
        }
    }

    /// <summary>受け付ける書き方に無い語の並びの行（SQLite は通す）</summary>
    private static IEnumerable<DialectTypeRow> SafeTextUnlistedRows()
    {
        const string description =
            "決まった並びに無い 2 語以上の型は、2 語以上の型を引用符で書く SQLite だけが通す";
        (string Shape, string DataType)[] shapes =
        [
            ("two-words", "int SPARSE"),
            ("two-words-argument", "NUMBER ANNOTATIONS (a)"),
            ("three-words", "text STORAGE PLAIN"),
            ("three-words-argument", "my custom type(1)"),
            ("five-words", "my custom type long name"),
        ];

        foreach (var (shape, dataType) in shapes)
        {
            yield return ExpectOnlySqliteSafe(
                SafeText($"safe-unlisted-shape-{shape}", description, dataType)
            );
        }

        // 数字で始まる語は、どの方言の型の書き方にも無い
        yield return SafeText(
                "safe-unlisted-word-starting-with-digit",
                "数字で始まる語を含む型は、どの方言でも通らない",
                "point SRID 4326"
            )
            .ExpectAll("unsafe");

        string[] types =
        [
            "int COMMENT foo",
            "int STORAGE DISK",
            "int COMPRESSION lz4",
            "text COMPRESSION pglz",
            "int COLUMN_FORMAT FIXED",
            "REF person_t",
            "DOMAIN d",
            "my custom type",
            // 一覧の並びの一部・逆順・つなぎ合わせ
            "int foo",
            "int varying",
            "precision double",
            "int ZONE",
            "int TO varying",
            "with time zone",
            "timestamp with time",
            "timestamp with zone",
            "timestamp without local time zone",
            "interval to second",
            "interval day to",
            "interval second to year",
            "interval day(2) to(2) second",
            // 範囲は interval の後ろにだけ置ける
            "int day",
            "timestamp year to month",
            "int character set",
            "int charset",
            "int unsigned signed",
            "int unsigned unsigned",
            "int unsigned zerofill unsigned",
            "varchar(5) ascii binary",
            "varchar(5) charset latin1 ascii",
            "timestamp with time zone with time zone",
            "int array unsigned",
            "int array array",
            // 複数語の名前の引数は、最後の語の後ろにだけ置ける
            "double(3) precision",
            "national(3) char varying",
            "national char(3) varying",
            // 後ろの語に引数は置けない（範囲の語だけが取る）
            "int unsigned(3)",
            "timestamp with time zone(3)",
            "int array(3)",
        ];

        foreach (var type in types)
        {
            yield return ExpectOnlySqliteSafe(
                SafeText($"safe-unlisted-{ListedSlug(type)}", description, type)
            );
        }
    }

    /// <summary>Oracle が型の名前として読まない 1 語目の語（製品の宣言の写し）</summary>
    /// <remarks>
    /// 表の作成・列の追加・列の変更のどれかの文で、型の名前でなく句の始まりとして読まれた語。語だけでなく、後ろに語の並びを続けた形も数える。
    /// 一覧に漏れた語は、夜間の総当たり（<c>OracleDialectTypeSpellingTests.KeywordSpellings_DefineAnOrdinaryColumn</c>）が、
    /// カタログの全部の語を 3 種類の文へ入れて見張る。
    /// </remarks>
    public static IReadOnlyList<string> OracleNonTypeFirstWords =>
        ["ANNOTATIONS", "OPTIONS", "ENCRYPT", "DECRYPT", "RESERVABLE", "SORT", "CONSTRAINTS"];

    /// <summary>Oracle が型の名前として読まない 1 語目の語の行（ほかの方言では 1 語の型の名前）</summary>
    private static IEnumerable<DialectTypeRow> SafeTextOracleFirstWordRows()
    {
        foreach (var word in OracleNonTypeFirstWords)
        {
            var id = $"safe-first-word-{word.ToLowerInvariant()}";
            (string Shape, string DataType)[] shapes =
            [
                ("alone", word),
                ("lower-case", word.ToLowerInvariant()),
                ("parenthesized", $"{word}(a)"),
                ("space-parenthesized", $"{word} (a)"),
                ("sized-array", $"{word}[3]"),
                ("listed-tail", $"{word} array"),
            ];

            foreach (var (shape, dataType) in shapes)
            {
                var row = SafeText(
                    $"{id}-{shape}",
                    "Oracle が型の名前として読まない語は、Oracle の型の 1 語目に置けない",
                    dataType
                );

                foreach (var dialect in DialectNames.All)
                {
                    row.Expect(dialect, dialect == DialectNames.Oracle ? "unsafe" : "safe");
                }

                yield return row;
            }

            // 語の全体で比べる（語を含むだけの名前は通す）
            yield return SafeText(
                    $"{id}-longer-word",
                    "Oracle が型の名前として読まない語を含むだけの 1 語の型は、どの方言でも通る",
                    $"{word}_t"
                )
                .ExpectAll("safe");
        }
    }

    /// <summary>スキーマで修飾した型の名前の行（PostgreSQL だけが通す形と、どの方言も断る形）</summary>
    private static IEnumerable<DialectTypeRow> SafeTextQualifiedRows()
    {
        (string Id, string DataType)[] accepted =
        [
            ("enum", "sales.status"),
            ("upper-case", "SALES.STATUS"),
            ("non-ascii", TextEdges.KanjiNihon + "." + TextEdges.KanjiGo),
            ("digits-and-symbols", "s_1.t$2"),
            ("array", "sales.status[]"),
            ("sized-array", "sales.status[3][3]"),
            ("spaced-array", "sales.status []"),
            ("number-argument", "sales.code(3)"),
            ("spaced-argument", "sales.code (3)"),
            ("postgis", "gis.geometry(Point,4326)"),
            ("postgis-array", "gis.geometry(Point,4326)[]"),
            // 組み込みの型の別名・複数語の名前・後ろの語と同じ綴りも、修飾があれば利用者定義の型
            ("alias-name", "sales.int4"),
            ("auto-number-name", "sales.serial"),
            ("qualifier-name", "sales.unsigned"),
            // 句の語を含むだけの名前
            ("longer-clause-word", "not_sales.default_status"),
            ("max-length", $"s.{new string('a', SqlTypeText.MaxLength - 2)}"),
        ];

        foreach (var (id, dataType) in accepted)
        {
            var row = SafeText(
                $"safe-qualified-{id}",
                "スキーマで修飾した型の名前は、取込がその形で持ち帰る PostgreSQL だけが通す",
                dataType
            );

            foreach (var dialect in DialectNames.All)
            {
                row.Expect(dialect, dialect == DialectNames.PostgreSql ? "safe" : "unsafe");
            }

            yield return row;
        }

        (string Id, string DataType)[] rejected =
        [
            // 点は 1 つだけで、前後に空白を置かず、両側に 1 語ずつ置く
            ("three-parts", "a.b.c"),
            ("space-after-dot", "sales. status"),
            ("space-before-dot", "sales .status"),
            ("spaces-around-dot", "sales . status"),
            ("no-schema", ".status"),
            ("no-name", "sales."),
            ("two-dots", "sales..status"),
            ("only-dot", "."),
            ("digit-schema", "1sales.status"),
            ("digit-name", "sales.1status"),
            ("argument-before-dot", "sales(1).status"),
            ("array-before-dot", "sales[].status"),
            ("dot-in-argument", "sales.code(a.b)"),
            ("too-long", $"s.{new string('a', SqlTypeText.MaxLength - 1)}"),
            // 後ろに置けるのは括弧の引数と [] だけ
            ("time-zone", "sales.status with time zone"),
            ("argument-time-zone", "sales.timestamp(3) with time zone"),
            ("unsigned", "sales.status unsigned"),
            ("array-word", "sales.status array"),
            ("interval-range", "sales.interval day to second"),
            ("character-set", "sales.status character set latin1"),
            ("multi-word-name", "sales.double precision"),
            ("qualified-second-word", "double sales.precision"),
            ("qualified-qualifier", "int sales.unsigned"),
            ("not-null", "sales.status NOT NULL"),
            ("default", "sales.status DEFAULT 0"),
            ("array-not-null", "sales.status[] NOT NULL"),
            ("two-arguments", "sales.code(1)(2)"),
            // 値リスト型の名前は修飾できない
            ("value-list", "sales.enum('a')"),
            // 文を終わらせる・文字列を開く・コメントを始める文字
            ("semicolon-schema", "sales;.status"),
            ("semicolon-name", "sales.;status"),
            ("semicolon-end", "sales.status;DROP"),
            ("double-quoted-schema", "\"sales\".status"),
            ("double-quoted-name", "sales.\"status\""),
            ("single-quote-schema", "sales'.status"),
            ("single-quote-name", "sales.'status"),
            ("backtick-schema", "`sales`.status"),
            ("backtick-name", "sales.`status`"),
            ("bracket-schema", "[sales].status"),
            ("bracket-name", "sales.[status]"),
            ("line-comment-schema", "sales--.status"),
            ("line-comment-name", "sales.--status"),
            ("block-comment-schema", "sales/**/.status"),
            ("block-comment-name", "sales./**/status"),
            ("hash-schema", "sales#.status"),
            ("hash-name", "sales.#status"),
            ("backslash-schema", "sales\\.status"),
            ("backslash-name", "sales.\\status"),
            ("newline-schema", "sales\n.status"),
            ("newline-name", "sales.\nstatus"),
            ("newline-end", "sales.status\n"),
            ("tab-name", "sales.\tstatus"),
            // 点に見える別の文字
            ("full-width-dot", "sales\uFF0Estatus"),
        ];

        foreach (var (id, dataType) in rejected)
        {
            yield return SafeText(
                    $"safe-qualified-rejected-{id}",
                    "スキーマで修飾した型の名前は、点 1 つ・両側に 1 語ずつ・後ろは引数と [] だけを通す",
                    dataType
                )
                .ExpectAll("unsafe");
        }

        // 句の語は、修飾の無い 1 語目で通す語も含めて、点の両側で断る
        foreach (var word in ClauseOnlyKeywords.Concat(ClauseKeywordsUsableAsTypeName))
        {
            foreach (
                var (side, dataType) in new[]
                {
                    ("schema", $"{word}.status"),
                    ("name", $"sales.{word}"),
                    ("lower-case-name", $"sales.{word.ToLowerInvariant()}(3)"),
                }
            )
            {
                yield return SafeText(
                        $"safe-qualified-clause-{word.ToLowerInvariant()}-{side}",
                        "列定義の句の語は、スキーマで修飾した型の名前の点の両側で通らない",
                        dataType
                    )
                    .ExpectAll("unsafe");
            }
        }
    }

    /// <summary>空白の数・括弧・角括弧の違いを残して、型の表記を Id に使える形にする</summary>
    private static string ListedSlug(string text) =>
        Slug(
            text.Replace("  ", " 2sp ", StringComparison.Ordinal)
                .Replace("[]", " unsized", StringComparison.Ordinal)
        );

    /// <summary>1 語目でも 2 語目以降でも断る句の語（型の名前として読む方言が無い語）</summary>
    /// <remarks>
    /// 製品の一覧（<see cref="SqlTypeText.ColumnClauseKeywords"/> から <see cref="SqlTypeText.ColumnClauseKeywordsUsableAsTypeName"/> を
    /// 除いたもの）の写し。表は静的な初期化で組むので製品を読まず、一致は
    /// <see cref="DialectTypeTableTests.ClauseKeywords_MatchSqlTypeText"/> が 2 方向に照合する。
    /// </remarks>
    public static IReadOnlyList<string> ClauseOnlyKeywords =>
        [
            "NOT",
            "NULL",
            "DEFAULT",
            "PRIMARY",
            "REFERENCES",
            "CHECK",
            "COLLATE",
            "UNIQUE",
            "ON",
            "AS",
            "CONSTRAINT",
            "INVISIBLE",
            "VISIBLE",
            "DEFERRABLE",
        ];

    /// <summary>1 語目なら通し、2 語目以降なら断る句の語（型の名前にもなる語。製品の一覧の写し）</summary>
    public static IReadOnlyList<string> ClauseKeywordsUsableAsTypeName =>
        ["KEY", "GENERATED", "IDENTITY", "AUTO_INCREMENT", "AUTOINCREMENT"];

    /// <summary>句の語の全部を、1 語目（素・小文字・配列の大きさつき・括弧つき・後ろに語）と 2 語目に置く行</summary>
    /// <remarks>
    /// 型を省ける方言（SQLite・Oracle）では、1 語目の句がそのまま制約・既定値・生成列になり、Oracle の列の変更では
    /// 列の可視性も変わる。型の名前にもなる語は、利用者定義の型の名前か SQLite の型の名前として実在しうるので、1 語目では通す。
    /// </remarks>
    private static IEnumerable<DialectTypeRow> SafeTextClauseKeywordRows()
    {
        var words = ClauseOnlyKeywords
            .Select(word => (Word: word, First: "unsafe"))
            .Concat(ClauseKeywordsUsableAsTypeName.Select(word => (Word: word, First: "safe")));

        foreach (var (word, first) in words)
        {
            var id = $"safe-clause-{word.ToLowerInvariant().Replace('_', '-')}";
            (string Shape, string DataType)[] shapes =
            [
                ("alone", word),
                ("lower-case", word.ToLowerInvariant()),
                ("sized-array", $"{word}[3]"),
                ("parenthesized", $"{word}(1)"),
                ("space-parenthesized", $"{word} (a)"),
            ];

            foreach (var (shape, dataType) in shapes)
            {
                yield return SafeText(
                        $"{id}-first-{shape}",
                        "型の 1 語目の句の語は、型の名前にもなる語だけを通す",
                        dataType
                    )
                    .ExpectAll(first);
            }

            // 1 語目に置ける語でも、後ろに語が続けば 2 語以上の型
            var followed = SafeText(
                $"{id}-first-followed-by-name",
                "型の 1 語目の句の語に語が続く型は、型の名前にもなる語でも、2 語以上の型を引用符で書く SQLite だけが通す",
                $"{word} p(id)"
            );
            yield return first == "safe"
                ? ExpectOnlySqliteSafe(followed)
                : followed.ExpectAll("unsafe");

            yield return SafeText(
                    $"{id}-second",
                    "型の 2 語目の句の語は、型の名前にもなる語でも通さない",
                    $"int {word}"
                )
                .ExpectAll("unsafe");
        }
    }

    /// <summary>取込が組み立てる実在の型表記（カタログ外を含む）が通る</summary>
    private static IEnumerable<DialectTypeRow> SafeTextRealWorldRows()
    {
        const string description = "取込が組み立てる実在の型表記が安全パターンを通る";
        (string Group, string[] Types)[] groups =
        [
            (
                "sqlserver",
                [
                    "nvarchar(max)",
                    "varbinary(max)",
                    "decimal(10,2)",
                    "decimal(18)",
                    "datetime2",
                    "uniqueidentifier",
                    "sql_variant",
                    "hierarchyid",
                    "rowversion",
                ]
            ),
            (
                "postgresql",
                [
                    "double precision",
                    "timestamp with time zone",
                    "timestamp without time zone",
                    "time with time zone",
                    "character varying(255)",
                    "bit varying",
                    "timestamptz(6)",
                    "numeric(10, 2)",
                    // 負のスケール（100 の倍数へ丸める）は PostgreSQL / Oracle の実在宣言で、取込がそのまま持ち帰る
                    "numeric(10,-2)",
                    "bit(8)",
                    "bit varying(16)",
                    "interval day to second(3)",
                    "time(3) with time zone",
                    "varchar(20)[]",
                    // 多次元配列（format_type は次元を出さないが、図の型は手入力・他ツール由来でもあり得る）
                    "integer[][]",
                    // 配列の大きさ（PostgreSQL は受け付けて無視する。format_type は返さない）
                    "integer[3]",
                    "integer[3][3]",
                    "integer[][3]",
                    "integer ARRAY[3]",
                    "varchar(10)[3]",
                    "integer[ 3 ]",
                    "integer[1234567890]",
                    // PostGIS の型は括弧引数に語を取る。数値限定だと、この 1 列のせいで図全体の DDL 生成が止まる
                    "geometry",
                    "geometry(Point,4326)",
                    "geometry(MultiPolygon)",
                    "geography(Point,4326)",
                    "geometry(PointZ,4326)",
                    "_int4",
                    "jsonb",
                    "integer[]",
                ]
            ),
            (
                "mysql",
                [
                    "tinyint(1)",
                    "int unsigned",
                    "decimal(10,2) unsigned",
                    "bigint(20) unsigned zerofill",
                    "enum('a','b')",
                    "set('x', 'y')",
                    "longblob",
                ]
            ),
            (
                "oracle",
                [
                    "NUMBER(10,2)",
                    "NUMBER(10,-2)",
                    "NUMBER(*,2)",
                    "TIMESTAMP(6) WITH TIME ZONE",
                    "TIMESTAMP(6) WITH LOCAL TIME ZONE",
                    "INTERVAL DAY(2) TO SECOND(6)",
                    "INTERVAL YEAR(2) TO MONTH",
                    "LONG RAW",
                    "VARCHAR2(100 CHAR)",
                    "CHAR(10 BYTE)",
                    "SDO_GEOMETRY",
                    "XMLTYPE",
                ]
            ),
            // SQLite（外部 DB 由来の宣言型を verbatim に持ち帰る）
            ("sqlite", ["NVARCHAR(MAX)", "DOUBLE PRECISION"]),
        ];

        foreach (var (group, types) in groups)
        {
            foreach (var type in types)
            {
                yield return SafeText($"safe-real-{group}-{Slug(type)}", description, type)
                    .ExpectAll("safe");
            }
        }

        // SQLite の宣言型のうち、語の並びが決まった並びに無いもの
        foreach (
            var type in new[]
            {
                "UNSIGNED BIG INT",
                "VARYING CHARACTER(255)",
                "NATIVE CHARACTER(70)",
            }
        )
        {
            yield return ExpectOnlySqliteSafe(
                SafeText($"safe-real-sqlite-{Slug(type)}", description, type)
            );
        }

        // 型未設定は「注入」ではないので安全側
        yield return SafeText("safe-real-unset-empty", description, "").ExpectAll("safe");
        yield return SafeText("safe-real-unset-blank", description, "   ").ExpectAll("safe");
    }

    /// <summary>型の表記を Id に使える形（英小文字・数字・ハイフン）にする（記号は語に置き換えて衝突を避ける）</summary>
    private static string Slug(string text)
    {
        var replaced = text.Replace("*", "star", StringComparison.Ordinal)
            .Replace("-", "neg", StringComparison.Ordinal)
            .Replace("[", "arr", StringComparison.Ordinal)
            .Replace("'", "q", StringComparison.Ordinal);

        return Regex.Replace(replaced.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
    }
}
