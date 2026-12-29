using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>
/// 図の列型文字列（<see cref="Column.DataType"/>）が DDL・同期スクリプトへ素通しで出せる安全な表記かを検証する
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Column.DataType"/> は GUI の自由入力・DB 取込・DBML/Excel 取込・MCP/AI 経由の任意文字列で、
/// DDL 生成（<see cref="DdlGeneratorBase"/>）と 5 方言の同期スクリプト生成は、この文字列を
/// <b>クォートもエスケープもせず</b> SQL へ補間する（型は識別子でも文字列リテラルでもないため包む場所が無い）。
/// そのため、ここで安全な表記だけに絞ることが唯一の防壁になる。
/// </para>
/// <para>
/// 判定は <b>構造的ホワイトリスト</b>で、文を終わらせる・文字列を開く・コメントを始める文字
/// （<c>;</c> <c>'</c> <c>"</c> <c>`</c> <c>\</c> <c>--</c> <c>/*</c> と改行・制御文字）を一切通さない。
/// 一方で「意味のある型か」は判定しない＝<see cref="ITypeCatalog.TryParse"/> による型解釈は従来どおり
/// fail-soft のまま（解析不能でも取り込む）にしておく。取込は 5 方言とも実 DB の表記を verbatim に近い形で
/// 持ち帰るため、1 語の名前まで既知の名前に限ると、<c>SDO_GEOMETRY</c> や別名型の非 ASCII 名のような実在の型を弾き、
/// その 1 列で図全体の DDL・同期が止まる。限るのは、2 語以上の名前と、名前の後ろに置ける語の並びだけ。
/// </para>
/// <para>
/// 許す形（大文字小文字は問わない・前後に空白や改行が付いた表記は<b>拒否する</b>＝検証した文字列と
/// 出力する文字列を一致させる）:
/// <list type="bullet">
///   <item>名前。任意の 1 語（英字・各国語の文字で始まり、以降は文字・数字・<c>_</c> <c>$</c>）か、決まった複数語の名前
///   （<see cref="MultiWordNames"/>）。例 <c>int</c> / <c>double precision</c> / <c>LONG RAW</c>。
///   SQLite だけは任意の語の並びも名前になる（<see cref="TypeNameWords.AcceptsAnyWords"/>）。
///   型の名前として読まれない語（<see cref="TypeNameWords.NonTypeFirstWords"/>）は 1 語目に置けない。
///   列定義の句を導く語（<c>NOT</c> / <c>NULL</c> / <c>DEFAULT</c> など）は、1 語目でも 2 語目以降でも通さない
///   （型の直後は列定義の続きなので <c>int NOT NULL</c> がそのまま有効な DDL になり、型を省ける方言では <c>REFERENCES p</c> だけでも
///   外部キーになる）。型の名前にもなる語（<c>KEY</c> など）は、1 語目なら通す。
///   <c>#</c> を語の構成文字から外しているのは、MySQL では <c>#</c> が行末コメントの開始で、<c>int#</c> が
///   通ると <c>MODIFY COLUMN</c> の後続句（NOT NULL / COMMENT / AFTER）が黙って消えるため</item>
///   <item>スキーマで修飾した名前（<see cref="TypeNameWords.AcceptsSchemaQualifiedName"/> の PostgreSQL だけ）。例 <c>sales.status</c> /
///   <c>gis.geometry(Point,4326)</c>。点は 1 つだけで前後に空白を置けず、両側は 1 語ずつ。後ろに置けるのは括弧の引数と <c>[]</c> だけ。
///   列定義の句を導く語は、1 語目で通す語も含めて、点の両側で通さない</item>
///   <item>名前と引数の後ろに置ける、決まった語の並び（<see cref="Qualifiers"/>・<c>interval</c> の範囲の
///   <see cref="IntervalRanges"/>・文字集合の <see cref="CharacterSetIntroducers"/>）。その後ろに <c>array</c> も置ける。
///   例 <c>int unsigned</c> / <c>TIMESTAMP WITH TIME ZONE</c> / <c>varchar(10) character set latin1</c></item>
///   <item>名前の直後に置ける括弧引数（後ろの語の並びでは、<c>interval</c> の範囲の語だけが取る）。引数は<b>数値または語</b>（文字・数字・<c>_</c>）を 1 つか 2 つで、
///   さらに Oracle の単位語（<c>(10 BYTE)</c>）を後ろに置ける。例 <c>nvarchar(max)</c> /
///   <c>decimal(10,2)</c> / <c>TIMESTAMP(6) WITH TIME ZONE</c> / <c>INTERVAL DAY(2) TO SECOND(6)</c> /
///   <c>int(10) unsigned</c>。引数に語を許すのは <c>max</c> のためだけでなく、PostGIS の
///   <c>geometry(Point,4326)</c> / <c>geography(MultiPolygon)</c> のように<b>実在の型が語引数を取る</b>ため
///   （数値限定にすると、PostGIS を使う DB を取り込んだ図が<b>その 1 列のせいで丸ごと</b> DDL も同期も
///   生成できなくなる＝入口の検証は図全体を止める）。語には引用符・空白・記号を含めないので、
///   通す文字の集合は「語・数字・カンマ・<c>*</c>」のまま閉じている（<c>*</c> は Oracle の
///   <c>NUMBER(*,2)</c>＝「精度は最大・スケールは 2」のための 1 文字で、文を終わらせも文字列を開きもしない）</item>
///   <item>末尾の配列表記 <c>[]</c>（PostgreSQL）。多次元のため繰り返せ、角括弧の中には大きさ（ASCII の数字だけ・10 桁まで）を
///   置ける。例 <c>integer[]</c> / <c>integer[][]</c> / <c>integer[3][3]</c></item>
///   <item>MySQL の値リスト型 <c>enum('a','b')</c> / <c>set('x','y')</c>。引用符はここだけ許し、
///   中身は「<c>'</c> と <c>\</c> と制御文字を含まない文字列（<c>''</c> による <c>'</c> の表現は可）」に限る
///   （MySQL の取込は <c>COLUMN_TYPE</c> を無加工で持ち帰るため、弾くと enum 列のある実 DB が同期できなくなる）</item>
/// </list>
/// </para>
/// <para>
/// 既知の割り切り: PostgreSQL の 1 バイト char 型 <c>"char"</c>（引用符込み）と、取込が型名を解決できなかった
/// ときのフォールバック <c>user-defined</c>（ハイフン）は通さない。どちらもそのまま DDL へ出しても
/// 構文エラーになる表記で、名指しで失敗するほうが壊れた DDL を投げるより早く分かる。
/// </para>
/// </remarks>
public static partial class SqlTypeText
{
    /// <summary>受け付ける型文字列の長さ上限（値リスト型を除く。これを超える表記は実在しない）</summary>
    /// <remarks>
    /// MySQL の値リスト型（<c>enum(...)</c> / <c>set(...)</c>）には掛けない。値が 14 個程度の実在の enum でも 200 文字を
    /// 超え、掛けると取込が持ち帰ったその 1 列のせいで図全体の DDL・同期が止まる（入口の検証は図単位）。
    /// 値リストの判定（<c>ValueListTypePattern</c>）は選択肢どうしが重ならない線形の正規表現なので、長さで先に切らなくてよい。
    /// </remarks>
    public const int MaxLength = 200;

    /// <summary>型文字列が DDL へ素通しで出せる安全な表記か</summary>
    /// <remarks>
    /// <para>
    /// 空・空白のみは「型が未設定」であって注入ではないため安全側（true）とする（従来どおり素通しする）。
    /// </para>
    /// <para>
    /// 一方で<b>前後に空白・改行が付いた表記は拒否する</b>。生成側は <see cref="Column.DataType"/> を
    /// そのまま補間するため、Trim 後の姿だけを見て通すと「検証した文字列」と「出力する文字列」が食い違う。
    /// 例えば <c>"\nGO\n"</c> は Trim 後は語 1 つの <c>GO</c> に見えるが、出力されると SQL Server の
    /// バッチ分割（<c>^\s*GO\s*$</c>）を誤作動させ得る。
    /// </para>
    /// </remarks>
    /// <param name="dataType">型文字列</param>
    /// <param name="dialect">SQL を書き出す方言の名前（図の方言でなく、書き出す先の方言）</param>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static bool IsSafe(string? dataType, string dialect)
    {
        var acceptsAnyWords = TypeNameWords.AcceptsAnyWords(dialect);
        var nonTypeFirstWords = TypeNameWords.NonTypeFirstWords(dialect);

        if (string.IsNullOrWhiteSpace(dataType))
        {
            return true;
        }

        // 検証した文字列と出力する文字列を一致させる（前後の空白・改行は呼び出し側で落としてもらう）
        if (dataType != dataType.Trim())
        {
            return false;
        }

        // 値リスト型は長さの上限より先に見る（長い enum も実在の宣言）
        if (ValueListTypePattern().IsMatch(dataType))
        {
            return true;
        }

        if (dataType.Length > MaxLength)
        {
            return false;
        }

        // スキーマで修飾した名前は 1 つの名前として見る（語へ分けると 2 語の型に見え、後ろの語の並びを続けられてしまう）
        if (SchemaQualifiedTypePattern().Match(dataType) is { Success: true } qualified)
        {
            return TypeNameWords.AcceptsSchemaQualifiedName(dialect)
                && !ColumnClauseKeywords.Contains(qualified.Groups["schema"].Value)
                && !ColumnClauseKeywords.Contains(qualified.Groups["name"].Value);
        }

        if (!SafeTypePattern().IsMatch(dataType) || ContainsSmuggledColumnClause(dataType))
        {
            return false;
        }

        var words = TypeWordPattern()
            .Matches(BracketedSizePattern().Replace(dataType, string.Empty))
            .Select(match => new TypeWord(
                match.Groups["word"].Value,
                match.Groups["arguments"].Success
            ))
            .ToList();

        return !nonTypeFirstWords.Contains(words[0].Text)
            && (acceptsAnyWords || IsNameWithQualifiers(words));
    }

    /// <summary>型の表記の語 1 つ</summary>
    /// <param name="Text">語</param>
    /// <param name="HasArguments">直後に括弧の引数を持つか</param>
    private readonly record struct TypeWord(string Text, bool HasArguments);

    /// <summary>語の並びが「名前 ＋ 決まった後ろの語の並び ＋ <c>array</c>」か（引数は名前の最後の語の後ろにだけ置ける）</summary>
    private static bool IsNameWithQualifiers(IReadOnlyList<TypeWord> words)
    {
        var count = words.Count;

        if (
            count > 1
            && !words[^1].HasArguments
            && string.Equals(words[^1].Text, "array", StringComparison.OrdinalIgnoreCase)
        )
        {
            count--;
        }

        for (var nameLength = 1; nameLength <= count; nameLength++)
        {
            var name = words.Take(nameLength).ToList();

            if (
                nameLength > 1
                && (
                    name.SkipLast(1).Any(word => word.HasArguments)
                    || !MultiWordNames.Contains(Join(name))
                )
            )
            {
                continue;
            }

            if (IsQualifier(name, [.. words.Take(count).Skip(nameLength)]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>名前の後ろに置ける語の並びか（空も可）</summary>
    private static bool IsQualifier(IReadOnlyList<TypeWord> name, IReadOnlyList<TypeWord> words)
    {
        if (words.Count == 0)
        {
            return true;
        }

        var text = Join(words);

        // 範囲の語だけが引数を取る（day(2) to second(6)）
        if (
            string.Equals(Join(name), "interval", StringComparison.OrdinalIgnoreCase)
            && IntervalRanges.Contains(text)
        )
        {
            return words.All(word =>
                !word.HasArguments
                || !string.Equals(word.Text, "to", StringComparison.OrdinalIgnoreCase)
            );
        }

        if (words.Any(word => word.HasArguments))
        {
            return false;
        }

        if (Qualifiers.Contains(text))
        {
            return true;
        }

        // 文字集合の指定は、名前（任意の 1 語）と、省ける binary を続ける
        var rest =
            words.Count > 2
            && string.Equals(words[^1].Text, "binary", StringComparison.OrdinalIgnoreCase)
            && CharacterSetIntroducers.Contains(Join(words.SkipLast(2)))
                ? words.SkipLast(2)
                : words.SkipLast(1);

        return CharacterSetIntroducers.Contains(Join(rest));
    }

    /// <summary>語を空白 1 個でつなぐ</summary>
    private static string Join(IEnumerable<TypeWord> words) =>
        string.Join(' ', words.Select(word => word.Text));

    /// <summary>複数語の型の名前（SQLite 以外の 4 方言に共通）</summary>
    /// <remarks>方言ごとに分けない。その方言に無い名前は DB が断る。</remarks>
    internal static readonly IReadOnlySet<string> MultiWordNames = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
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
    };

    /// <summary>名前と引数の後ろに置ける語の並び（語ごとでなく並びごとに持つ。SQLite 以外の 4 方言に共通）</summary>
    internal static readonly IReadOnlySet<string> Qualifiers = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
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
    };

    /// <summary><c>interval</c> の後ろに置ける範囲（<c>to</c> のほかの語は引数を取れる）</summary>
    internal static readonly IReadOnlySet<string> IntervalRanges = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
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
    };

    /// <summary>文字集合の名前を導く語の並び（後ろに文字集合の名前 1 語と、省ける <c>binary</c> が続く）</summary>
    internal static readonly IReadOnlySet<string> CharacterSetIntroducers = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "character set",
        "char set",
        "charset",
    };

    /// <summary>
    /// 列定義の句（<c>NOT NULL</c> / <c>DEFAULT</c> 等）を導く語が現れるか
    /// </summary>
    /// <remarks>
    /// <para>
    /// 語の空白区切りの並びは <c>double precision</c> / <c>LONG RAW</c> / <c>TIMESTAMP WITH TIME ZONE</c> の
    /// ような実在の型のために許しているが、その隙間からは<b>句</b>を密輸できる。型は列定義の途中へ補間されるので
    /// <c>int NOT NULL</c> のような表記はそのまま有効な DDL になり、NULL 許容・既定値・照合順序・制約が
    /// 図の宣言と食い違ったまま通る（構文エラーにならないので気付けない）。
    /// </para>
    /// <para>
    /// 1 語目も見るのは、SQLite と Oracle が型の無い列の定義を受け付けるため。SQLite では <c>REFERENCES p</c> が外部キー、
    /// <c>UNIQUE</c> が一意制約、<c>CHECK(a)</c> が検査制約、<c>DEFAULT(1)</c> が既定値、<c>AS (a)</c> が生成列になり、
    /// Oracle でも <c>REFERENCES p</c> が外部キー、<c>AS(1)</c> が仮想列になり、列の変更の <c>INVISIBLE</c> が列を隠す。
    /// 1 語目に限り、型の名前にもなる語（<see cref="ColumnClauseKeywordsUsableAsTypeName"/>）は通す。
    /// </para>
    /// <para>
    /// 判定は「括弧の引数と配列の角括弧を除いた語」単位で行う（<c>VARCHAR2(100 CHAR)</c> の単位語や <c>DECIMAL(10,2)</c> の
    /// 引数を語として数えない）。角括弧を除かないと <c>int REFERENCES[3]</c> の 2 語目が <c>REFERENCES[3]</c> に見えて通り、
    /// 角括弧を引用した名前と読む SQLite では表 <c>3</c> への外部キーになる。拒否語は 5 方言の型カタログ・取込が組み立てる
    /// 実在表記のどれとも衝突しないものだけに絞ってあり、全数の照合は <c>DialectTypeTableTests</c> が固定する。
    /// </para>
    /// </remarks>
    private static bool ContainsSmuggledColumnClause(string dataType)
    {
        var withoutArguments = BracketedPartPattern().Replace(dataType, " ");
        var words = withoutArguments.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );

        return words
            .Where(
                (word, index) => index > 0 || !ColumnClauseKeywordsUsableAsTypeName.Contains(word)
            )
            .Any(ColumnClauseKeywords.Contains);
    }

    /// <summary>列定義の句を導くキーワード（型表記の 2 語目以降には現れ得ない）</summary>
    internal static readonly IReadOnlySet<string> ColumnClauseKeywords = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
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
        // 生成列の省略形（MySQL の int AS (price)・SQLite の … AS (expr)）。通すと図は「計算列でない」と言うのに
        // DB 側は生成列になり、生成コードの INSERT が実行時に失敗する
        "AS",
        // 自動採番（MySQL / SQLite）。同じく図に無い採番が DB 側にだけ生まれる
        "AUTO_INCREMENT",
        "AUTOINCREMENT",
        // 列の可視性（MySQL / Oracle）と、名前付きの列制約の開始
        "INVISIBLE",
        "VISIBLE",
        "CONSTRAINT",
        // 制約の検査の時機（SQLite は 1 語の型の場所でも型の名前として読まない）
        "DEFERRABLE",
    };

    /// <summary><see cref="ColumnClauseKeywords"/> のうち、型表記の 1 語目に置けるもの（型の名前にもなる語）</summary>
    /// <remarks>
    /// <para>
    /// PostgreSQL と SQL Server は、この名前の利用者定義の型を引用符なしで参照でき（SQL Server では <c>KEY</c> と <c>IDENTITY</c> を除く）、
    /// SQLite は型の名前としてそのまま受け付ける（<c>AUTOINCREMENT</c> を除く）。断ると、この型の列を持つ図の全体が DDL も同期も作れなくなる。
    /// </para>
    /// <para>
    /// 1 語目に来たとき句として働く方言は無い（5 方言の実測。型として読むか、エラーで断る）。残りの語は 1 語目でも通さない。
    /// 型を省ける文で制約・既定値・生成列になるか、列の可視性を変える（Oracle は列の変更でも型を省け、<c>MODIFY (c INVISIBLE)</c> が
    /// 列を隠す）。<c>INVISIBLE</c> と <c>VISIBLE</c> は型の名前にもなるが、句として働く方言があるので通さない。
    /// </para>
    /// </remarks>
    internal static readonly IReadOnlySet<string> ColumnClauseKeywordsUsableAsTypeName =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "KEY",
            "GENERATED",
            "IDENTITY",
            "AUTO_INCREMENT",
            "AUTOINCREMENT",
        };

    /// <summary>図の全列の型文字列を検証し、安全でない表記があれば名指しで例外を投げる（DDL 生成の入口）</summary>
    /// <param name="diagram">図</param>
    /// <param name="dialect">DDL を書き出す方言の名前</param>
    /// <exception cref="InvalidOperationException">安全でない型文字列を含む列がある場合</exception>
    public static void Validate(ErDiagram diagram, string dialect) =>
        ThrowIfAnyUnsafe(
            diagram.Entities.SelectMany(entity =>
                entity.Columns.Select(column => (entity.TableName, column))
            ),
            dialect
        );

    /// <summary>実行計画が書き出す列の型文字列を検証し、安全でない表記があれば名指しで例外を投げる（同期生成の入口）</summary>
    /// <remarks>
    /// 列定義を書き出す文をすべて拾う＝表を作る文（<see cref="CreateTableStep.Definition"/> の全列）、列を足す文・列を変える文の
    /// 新しい定義（<see cref="AddColumnStep.Column"/>・<see cref="AlterColumnStep.Column"/>）、テーブル再構築の合成後定義。並びは計画の文の順で、
    /// 再構築は最後。
    /// 型を書き出さない文（表・列・制約を消す文、列を変える文の旧い定義、実行時に DB から列定義を読み直して並べ替える列を動かす文）は
    /// 見ない。見ると、取込が持ち帰った安全でない型の表・列を、同期で消すことも並べ替えることもできなくなる。
    /// </remarks>
    /// <param name="plan">実行計画</param>
    /// <param name="dialect">同期スクリプトを書き出す方言の名前</param>
    /// <exception cref="InvalidOperationException">安全でない型文字列を含む列がある場合</exception>
    public static void Validate(SyncPlan plan, string dialect)
    {
        var columns = new List<(string TableName, Column Column)>();

        foreach (var step in plan.Steps)
        {
            switch (step)
            {
                case CreateTableStep create:
                    columns.AddRange(
                        create.Definition.Columns.Select(column => (create.TableName, column))
                    );
                    break;

                case AddColumnStep add:
                    columns.Add((add.TableName, add.Column));
                    break;

                case AlterColumnStep alter:
                    columns.Add((alter.TableName, alter.Column));
                    break;
            }
        }

        foreach (var rebuild in plan.Rebuilds)
        {
            columns.AddRange(
                rebuild.NewDefinition.Columns.Select(column => (rebuild.TableName, Column: column))
            );
        }

        ThrowIfAnyUnsafe(columns, dialect);
    }

    /// <summary>安全でない型文字列を持つ列を「テーブル.列 → 型文字列」の形で名指しして例外を投げる</summary>
    /// <remarks>
    /// 例外文は英語が正本（生成 SQL に乗る固定文と同じ流儀＝方言中立・カルチャ非依存）。型文字列・テーブル名・
    /// 列名を文面へ載せるが、制御文字はここでも空白へ畳んでからにする（例外文を表示する側の行構造を壊さないため。
    /// 型の検証は名前の検証より先に走るので、改行を含む名前もここへ届く）。
    /// </remarks>
    private static void ThrowIfAnyUnsafe(
        IEnumerable<(string TableName, Column Column)> columns,
        string dialect
    )
    {
        var offenders = columns
            .Where(pair => !IsSafe(pair.Column.DataType, dialect))
            .Select(pair =>
                $"{SqlComment.Sanitize(pair.TableName)}.{SqlComment.Sanitize(pair.Column.Name)} = '{SqlComment.Sanitize(pair.Column.DataType)}'"
            )
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (offenders.Count == 0)
        {
            return;
        }

        throw new InvalidOperationException(
            "The following columns have a data type that cannot be written into SQL safely: "
                + string.Join(", ", offenders)
                + ". "
                + DescribeAcceptedForm(dialect)
                + "A MySQL value list such as enum('a','b') also works. Leading and trailing whitespace is not allowed, "
                + "and column clauses (NOT NULL, DEFAULT, COLLATE, ...) belong in the diagram, not in the data type. "
                + "Fix the data type in the diagram."
        );
    }

    /// <summary>その方言で受け付ける型の書き方の説明（例外文の一部。末尾に空白を付ける）</summary>
    private static string DescribeAcceptedForm(string dialect)
    {
        if (TypeNameWords.AcceptsAnyWords(dialect))
        {
            return "SQLite takes any words separated by single spaces, optionally with arguments such as (max), (50) or (10,2), "
                + "and with [] or [3] at the end. ";
        }

        var nonTypeWords = TypeNameWords.NonTypeFirstWords(dialect);

        return "Use a one-word type name or a built-in multi-word name (double precision, national char varying, long raw, ...), "
            + "optionally followed by arguments such as (max), (50) or (10,2), by type words such as unsigned, "
            + "with time zone or character set utf8mb4, and by [] or [3]. "
            + (
                TypeNameWords.AcceptsSchemaQualifiedName(dialect)
                    ? "A type in another schema can be written as schema.type, optionally followed by arguments and by [] or [3]. "
                    : string.Empty
            )
            + (
                nonTypeWords.Count == 0
                    ? string.Empty
                    : $"In {dialect}, a word that starts a column clause, such as {nonTypeWords.Order(StringComparer.Ordinal).Last()}, cannot be the type name. "
            );
    }

    /// <summary>語 1 つの正規表現</summary>
    private const string Word = @"[\p{L}_][\p{L}\p{Nd}_$]*";

    /// <summary>名前の直後の、省略可能な括弧引数の正規表現</summary>
    private const string Arguments =
        @"(?: ?\( ?(?:[+-]?[0-9]{1,10}|\*|[\p{L}_][\p{L}\p{Nd}_]*)(?: ?, ?(?:[+-]?[0-9]{1,10}|\*|[\p{L}_][\p{L}\p{Nd}_]*))?(?: +[\p{L}][\p{L}\p{Nd}_]*)? ?\))?";

    /// <summary>末尾の、省略可能な配列表記の正規表現</summary>
    private const string ArraySizes = @"(?: ?\[ ?(?:[0-9]{1,10} ?)?\])*";

    // 語 ＋ 省略可能な括弧引数（数値 / 語＝max・PostGIS の Point 等・Oracle の BYTE / CHAR 単位語つき）の
    // 空白区切りの並び、末尾に省略可能な配列表記 [] / [3]（多次元のため繰り返し可。大きさは ASCII の数字だけ）。
    // 区切りは空白のみ（改行・タブは通さない＝1 行で書ける表記だけを許す）。
    [GeneratedRegex(
        "^" + Word + Arguments + "(?: +" + Word + Arguments + ")*" + ArraySizes + "$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex SafeTypePattern();

    // スキーマで修飾した名前（点は 1 つ・前後に空白なし）＋ 省略可能な括弧引数 ＋ 省略可能な配列表記
    [GeneratedRegex(
        "^(?<schema>" + Word + @")\.(?<name>" + Word + ")" + Arguments + ArraySizes + "$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex SchemaQualifiedTypePattern();

    // MySQL の値リスト型 enum('a','b') / set('x','y')。リテラルの中身は ' と \ と制御文字を含まない
    // （'' による ' の表現は許す）。取込が COLUMN_TYPE を無加工で持ち帰るため、この形だけ引用符を通す。
    [GeneratedRegex(
        @"^(?:enum|set) ?\( ?'(?:[^'\\\p{Cc}]|'')*'(?: ?, ?'(?:[^'\\\p{Cc}]|'')*')* ?\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex ValueListTypePattern();

    // 語の直後に置かれた括弧引数と配列の角括弧（句の密輸判定で語の一部として数えないために取り除く）。
    // 中身は SafeTypePattern が既に検証済みなので、ここでは括弧の対応だけを見れば足りる。
    [GeneratedRegex(@"\([^()]*\)|\[[^\[\]]*\]", RegexOptions.CultureInvariant)]
    private static partial Regex BracketedPartPattern();

    // 配列の角括弧（語へ分ける前に取り除く）
    [GeneratedRegex(@"\[[^\[\]]*\]", RegexOptions.CultureInvariant)]
    private static partial Regex BracketedSizePattern();

    // 語と、直後の括弧引数（引数の中の語を、型の表記の語として数えない）
    [GeneratedRegex(
        @"(?<word>[\p{L}_][\p{L}\p{Nd}_$]*)(?<arguments> ?\([^()]*\))?",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex TypeWordPattern();
}
