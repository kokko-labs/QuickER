using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 値の束縛の生成の表の既知の失敗（範囲は <c>{実装先}/binding</c>・署名は行の Id。載っていない失敗も、載っているのに起きない行も赤）
/// </summary>
/// <remarks>
/// <para>
/// どの行が割れるかは、docs の既知の割り切りか直す前の製品の振る舞いを C# へ写した変え方（DB が値を受け取った形・変換を外した形）で比べる値か
/// 式を変え、同じシードへ当てた C# の答えが変わる行として決める（行を手で並べない。網羅の配列の行が変わっても項目が追従する）。値に依らず必ず
/// 例外になる形は、形だけで決める。1 つの行は 1 つの項目にだけ当てる（規則の並びの前の規則が先に取る）。
/// </para>
/// <list type="bullet">
/// <item>EF Core 版の SQL Server（Accepted）：datetime・smalldatetime の列と比べる DateTime の定数（EF Core は行に依らないメソッド呼び出しの値も
/// 定数として書く）はその列の型のリテラルになり、QuickErDbContext の ExecuteUpdate の WHERE はその列の型のパラメータのまま送られる。どちらも列の
/// 刻み（1/300 秒・分）へ丸めて比べ、範囲の外は断られる（docs/code-generation-queries.md「Letter case, whitespace, and date parts」と docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の Known limitation 2 つ）。</item>
/// <item>EF Core 版の SQL Server（Accepted）：<see cref="SqlServerNonUnicodeConstantFinding"/>。Unicode でない列と比べる文字列の定数は Unicode でない
/// リテラルになり、表せない文字が ? に化ける（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の同じ Known limitation）。
/// <see cref="SqlServerExecuteUpdateListNullsFinding"/>。QuickErDbContext の ExecuteUpdate の WHERE の null を含む 1 本のパラメータの並びは列の型の
/// WITH なしで読まれ、要素を文字列から列の型へ変換して比べる（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の Known limitation）。</item>
/// <item>EF Core 版の SQLite（Accepted）：QuickErDbContext の ExecuteUpdate の WHERE の整数と decimal の等値・IN は書き換えられず、文字列で比べる
/// （docs/code-generation-backends.md の EF Core モードの SQLite の書き換えは Query() の条件だけ）。</item>
/// <item>EF Core 版の 5 方言（Pending・きっかけ待ち）：<see cref="EfCoreCharValueFinding"/>。整数の列と比べる捕捉した char の値を、EF Core が
/// 整数へ広げずに char のまま（文字列として）送る（区切り a のフェーズ 4 の値の形 implicit-char の水準で見つけた。方言ごとの形は
/// <see cref="CharValueSentAsText"/>）。</item>
/// <item>EF Core 版の SQL Server・PostgreSQL（Accepted）：date の列と比べる DateTime の定数・メソッド呼び出しは date のリテラルになり時刻が落ちる
/// （docs の同じ Known limitation）。SQL Server は日付部品（<c>CONVERT(date, …)</c>）と比べる定数も同じ（予測・Docker で確かめる）。</item>
/// <item>EF Core 版の PostgreSQL（Accepted）：timestamp の列と比べる Kind=Utc の DateTime は Npgsql が断る。割り切るのは、インターセプターが
/// 値を変えない ExecuteUpdate の WHERE（docs の EF Core モードの PostgreSQL の DateTimeKind.Utc の項：a Utc value in the WHERE of an ExecuteUpdate
/// you write on QuickErDbContext is refused）と、EF Core がリテラルで書く定数・メソッド呼び出しの値（docs の EF Core モードの PostgreSQL の列型の項：
/// a Utc DateTime written as a constant and compared with a timestamp column is refused と Known limitation）。</item>
/// <item>EF Core 版の PostgreSQL（Pending・きっかけ待ち）：timestamp の列と比べる DateTime の定数・メソッド呼び出しのリスト・配列は、翻訳が
/// NotSupportedException で断る（docs の同じ Known limitation に変数で渡す回避を書いた）。</item>
/// <item>台帳の結び済みの 5 項目（ha1・ha2・ha4・xb1・xt4）と台帳の外の quicker-in-over-date-part は区切り a のフェーズ 3 で直した（項目は修正済み・
/// 規則は無い）。パラメータで送る Query・ExecuteDelete の Kind=Utc の値（ha1）は、インターセプターが Kind を外して送る。</item>
/// <item>QuickER 版の SQLite・SQL Server（Accepted）：<see cref="QuickErNarrowingColumnCastFinding"/>。列の側の値を変える明示の変換は、翻訳器が変換を
/// 名指しした NotSupportedException で断る（docs/code-generation-queries.md の Known limitation。値に依らず必ず例外なので形だけで決める）。</item>
/// <item>台帳の外の項目（区切り a のフェーズ 2 で水準を足して見つけた）：<see cref="EfCoreNarrowingColumnCastFinding"/>（Pending・
/// きっかけ待ち＝<see cref="TriggerSlice"/>。EF Core 版の列の側の値を変える明示の変換は、予測を DB の CAST の意味で作る〔<see cref="NarrowingColumnCast"/>〕：
/// SQLite・MySQL は値を変えない変換に書いて黙って割れ、SQL Server は int・bigint の列で範囲の外の行のある表で断り、PostgreSQL・Oracle は bigint の列で
/// 断って int の列で -1 の行を折り返さずに黙って割れる。符号だけの変換は 5 方言とも折り返さずに黙って割れ、SQLite の ulong どうしの大小の比較だけは
/// 翻訳が断る〔符号だけの変換の水準の行・規則 <see cref="SignOnlyColumnCast"/>〕。docs の Known limitation に回避を書いた）。</item>
/// <item>EF Core 版の SQLite（Pending・きっかけ待ち）：<see cref="SqliteSignCastDecimalEqualityFinding"/>。符号だけの変換の列と decimal の値の等値・IN を
/// 文字列で比べる（値のプールの正本の区切りのフェーズ 3 で、符号だけの変換と decimal の値の組を作れるようにして見つけた）。</item>
/// </list>
/// </remarks>
internal static class TranslatorParityBindingKnownFailures
{
    /// <summary>EF Core 版の SQL Server の定数の割り切りの指摘の名前</summary>
    public const string SqlServerConstantFinding = "efcore-sqlserver-legacy-datetime-constant";

    /// <summary>EF Core 版の SQL Server の ExecuteUpdate の割り切りの指摘の名前</summary>
    public const string SqlServerExecuteUpdateFinding =
        "efcore-sqlserver-execute-update-legacy-datetime";

    private const string SqlServerConstantReason =
        "EF Core 版は SQL Server の datetime・smalldatetime の列と比べる DateTime の定数（行に依らないメソッド呼び出しの値も EF Core は定数として書く）をその列の型のリテラルとして SQL に書くので、列が持てない値は比べる前に列の刻みへ丸められ、範囲の外は変換のエラーになる。リテラルの書式は smalldatetime が秒まで・datetime がミリ秒までで残りの桁を切り捨て、サーバーはそのリテラルを丸める（実測：10:00:29.998 の定数を WHERE [p].[small_at] >= '2024-01-01T10:00:29' と書き、サーバーは 10:00 へ切り下げる。値のまま丸めた 10:01 とは答えが違う）（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：a constant written in hand-written LINQ is not a parameter）";

    /// <summary>EF Core 版の SQLite の ExecuteUpdate の整数と decimal の等値の割り切りの指摘の名前</summary>
    public const string SqliteExecuteUpdateFinding =
        "efcore-sqlite-execute-update-integer-decimal-equality";

    /// <summary>EF Core 版の PostgreSQL の ExecuteUpdate の値オブジェクトの IN の null の割り切りの指摘の名前</summary>
    public const string PostgreSqlExecuteUpdateValueObjectNullsFinding =
        "efcore-postgresql-execute-update-value-object-list-nulls";

    private const string PostgreSqlExecuteUpdateValueObjectNullsReason =
        "値オブジェクトの IN の null を null を除いた並びと HasNull の OR へ書き換える NpgsqlValueObjectListNulls は、実行器の ApplyPredicates（_08_EfCore.scriban の定義 2354 行）だけが当て、生成のリポジトリの入口の Query()・名前付きクエリ（ToListAsync など 1988〜2087 行）と ExecuteDeleteAsync（2107 行）はどれもそこを通る。生成のリポジトリに ExecuteUpdate の入口は無く、QuickErDbContext へ書く ExecuteUpdate の WHERE は書き換えられないので、Npgsql が配列のパラメータの要素ごとに値オブジェクトの変換を当て、null の要素で NullReferenceException になる（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の PostgreSQL の書き換えの段落：a query written on QuickErDbContext directly is not rewritten）";

    /// <summary>EF Core 版の整数の列と比べる char の値の指摘の名前（きっかけ待ち）</summary>
    public const string EfCoreCharValueFinding = "efcore-char-value-sent-as-text";

    private const string SqliteExecuteUpdateReason =
        "整数と decimal の等値・IN を整数の比較へ書き換えるのは Query() の条件だけで、QuickErDbContext へ書く ExecuteUpdate の WHERE は EF Core の SQLite プロバイダが文字列の比較にし、整数の値の decimal はどの行とも等しくない（docs/code-generation-backends.md の EF Core モードの SQLite の書き換えの段落：It applies to the conditions of Query()）";

    private const string SqlServerExecuteUpdateReason =
        "QuickErDbContext へ書く ExecuteUpdate の WHERE は、SqlServerQueryParameterInterceptor が SET と見分けられないので datetime・smalldatetime の値を列の型のパラメータのまま送り、列の刻みへ丸めて比べる（範囲の外は SqlClient が断る。docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の Known limitation：the WHERE of an ExecuteUpdate you write on QuickErDbContext yourself）";

    /// <summary>EF Core 版の SQL Server の ExecuteUpdate の null を含む 1 本のパラメータの並びの割り切りの指摘の名前</summary>
    public const string SqlServerExecuteUpdateListNullsFinding =
        "efcore-sqlserver-execute-update-list-nulls";

    private const string SqlServerExecuteUpdateListNullsReason =
        "null の要素を含む 1 本のパラメータの並び（EF.Parameter(list)）を null を除いた並びと x == null の OR へ書き換える SqlServerParameterListNulls は実行器の ApplyPredicates だけが当て、QuickErDbContext へ書く ExecuteUpdate の WHERE は書き換えられない。EF Core はその並びを OPENJSON(@Value_without_nulls) と列の型の WITH を書かずに読み、SQL Server が要素を JSON の文字列から列の型へ変換して比べる（2026-12-05 の Docker の実行：decimal(10,2) の列と精度の外の要素 '[123456789.5,123456790.5]' は Arithmetic overflow error converting nvarchar to data type numeric、date の列と時刻つきの要素は時刻を落として 11 行に当たり C# は 9 行。2026-12-07 の Docker の実行：datetime の列と小数秒 4 桁の要素 '2024-01-01T10:00:00.0068Z' は Conversion failed when converting date and/or time from character string、丸めると 9999-12-31 を超える要素と smalldatetime の範囲の外へ丸まる要素は out-of-range value、smalldatetime の列と 29.999 秒の要素は切り上げた分で比べて 8 行に当たり C# は 7 行。どれも値オブジェクトの列を含む）（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」の Known limitation：A list holding null in that WHERE ... is read without the column's type）";

    /// <summary>EF Core 版の SQL Server の Unicode でない列と比べる文字列の定数の割り切りの指摘の名前</summary>
    public const string SqlServerNonUnicodeConstantFinding =
        "efcore-sqlserver-non-unicode-constant";

    private const string SqlServerNonUnicodeConstantReason =
        "EF Core 版は SQL Server の Unicode でない列（varchar）と比べる文字列の定数（行に依らないメソッド呼び出しの値も EF Core は定数として書く）を Unicode でないリテラルとして SQL に書くので、列のコードページ（既定の照合順序は 1252）で表せない文字は比べる前に ? に化け、化けた値を持つ行に当たる（2026-12-05 の Docker の実行：x.Ansi.Equals(\"日本\") を WHERE [p].[ansi] = '日本' と書き、'??' の行に当たった。Query() と ExecuteUpdate の両方）（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：a constant written in hand-written LINQ is not a parameter）";

    /// <summary>EF Core 版の date の列の定数の割り切りの指摘の名前</summary>
    public const string DateConstantFinding = "efcore-date-constant-literal";

    private const string DateConstantReason =
        "EF Core 版は date の列と比べる DateTime の定数（行に依らないメソッド呼び出しの値も EF Core は定数として書く）を列の型の date のリテラルとして SQL に書くので、時刻が落ちて比べられる（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：a constant written in hand-written LINQ is not a parameter）";

    /// <summary>EF Core 版の PostgreSQL の定数のリストの指摘の名前（きっかけ待ち）</summary>
    public const string PostgreSqlConstantListFinding =
        "efcore-postgresql-constant-datetime-list-on-timestamp";

    /// <summary>EF Core 版の PostgreSQL の timestamp の列と Kind=Utc の値の割り切りの指摘の名前</summary>
    public const string PostgreSqlUtcOnTimestampFinding = "efcore-postgresql-utc-on-timestamp";

    private const string PostgreSqlUtcOnTimestampReason =
        "QuickErDbContext へ書く ExecuteUpdate の WHERE は、PostgreSqlQueryParameterInterceptor が SET と見分けられないので値を変えず、Npgsql は Kind=Utc の DateTime を timestamp（without time zone）の値として送らずに ArgumentException で断る（docs/code-generation-backends.md の EF Core モードの PostgreSQL の DateTimeKind.Utc の項：a Utc value in the WHERE of an ExecuteUpdate you write on QuickErDbContext is refused, as a value it writes is）";

    /// <summary>EF Core 版の PostgreSQL の timestamp の列と Kind=Utc の定数の割り切りの指摘の名前</summary>
    public const string PostgreSqlUtcLiteralOnTimestampFinding =
        "efcore-postgresql-utc-literal-on-timestamp";

    private const string PostgreSqlUtcLiteralOnTimestampReason =
        "EF Core は定数（行に依らないメソッド呼び出しの値も）を SQL のリテラルとして書き、Npgsql は Kind=Utc の DateTime から timestamp（without time zone）のリテラルを作れずに ArgumentException で断る。パラメータでないのでインターセプターの外（docs/code-generation-backends.md の EF Core モードの PostgreSQL の列型の項：a Utc DateTime written as a constant and compared with a timestamp column is refused と、docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：a constant written in hand-written LINQ is not a parameter）";

    /// <summary>QuickER 版の列の側の値を変える明示の変換を翻訳器が断る割り切りの指摘の名前</summary>
    public const string QuickErNarrowingColumnCastFinding = "quicker-narrowing-column-cast";

    private const string QuickErNarrowingColumnCastReason =
        "QuickER 版の翻訳器は、列の側に書いた値を変える明示の変換（縮める整数の変換・小数から整数への変換）を、変換を名指しした NotSupportedException で断る。C# は行ごとに値を折り返すか小数部を落とし、SQL の CAST は同じにならないので翻訳しない（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：the QuickER Repository refuses a cast written on a column that can change the column's value）";

    /// <summary>EF Core 版の列の側の値を変える明示の変換の指摘の名前（台帳の外・区切り a のフェーズ 2 で見つけた）</summary>
    public const string EfCoreNarrowingColumnCastFinding = "efcore-narrowing-column-cast";

    /// <summary>直す区切りの決まっていない Pending の直す区切り（<c>RuntimeMatrixRows.Trigger</c> と同じ綴り）</summary>
    public const string TriggerSlice = RuntimeMatrixRows.Trigger;

    /// <summary>台帳の EF Core 版の Pending を解く後の区切り（値オブジェクトの列の EF Core 版の割れを直すか Accepted にするかを実測で決める）</summary>
    public const string EfCoreLedgerReleaseSlice = "区切り「台帳の EF Core の Pending の解除」";

    /// <summary>EF Core 版が値オブジェクトの順序の演算子を SQL の比較で書き、NULL の行を落とす指摘の名前（台帳 4xt2 の EF Core の枝）</summary>
    public const string EfCoreValueObjectOrderingNullsFinding =
        "efcore-value-object-ordering-nulls";

    /// <summary>EF Core 版が値オブジェクトと中の値を混ぜた object の並びの Contains を断る指摘の名前</summary>
    public const string EfCoreValueObjectMixedBoxedFinding =
        "efcore-value-object-mixed-boxed-elements";

    /// <summary>EF Core 版が値オブジェクトに手書きした演算子の意味を見ずに SQL の演算子にする指摘の名前（台帳 4xt2 の EF Core の枝）</summary>
    public const string EfCoreValueObjectHandWrittenOperatorFinding =
        "efcore-value-object-hand-written-operator";

    /// <summary>値オブジェクトの順序の演算子の割れの理由（値の束縛の生成の表と述語の表が共有する）</summary>
    public const string EfCoreValueObjectOrderingNullsReason =
        "EF Core は値オブジェクトの列を値の変換で中の値の列へ写し、生成の値オブジェクトの順序の演算子（< <= > >=）を呼ばずに SQL の比較で書く。C# の演算子は null を最小とみなすが、EF Core は NULL の項を持つ比較を偽とし、その否定を真とする（2026-12-05 の実測：SQLite で !(x.Ratio < v) が NULL の行に当たり、x.Ratio < v は NULL の行に当たらない）。QuickER 版は null を最小とみなす順で訳す（台帳 4xt2 の EF Core の枝）";

    /// <summary>値オブジェクトに手書きした演算子の割れの理由（述語の表の行が使う）</summary>
    public const string EfCoreValueObjectHandWrittenOperatorReason =
        "EF Core は値オブジェクトの型に利用者が手書きした演算子（operator !・序数で比べる operator <）のメソッドの意味を見ずに、列の SQL の演算子にする（operator ! は値そのものを返す意味を無視し、operator < は列の照合順序で比べる）。QuickER 版は手書きの演算子を名指しして断る（台帳 4xt2 の EF Core の枝）";

    /// <summary>EF Core 版が値オブジェクトの型に利用者が書いた等値・Equals・明示の変換の意味を見ずに中の値で比べる指摘の名前</summary>
    public const string EfCoreValueObjectUserCodeFinding = "efcore-value-object-user-code";

    /// <summary>値オブジェクトの型に利用者が書いた等値・Equals・明示の変換の割れの理由（述語の表の行が使う）</summary>
    public const string EfCoreValueObjectUserCodeReason =
        "EF Core は値オブジェクトの型に利用者が書いた == と !=・Equals（型つきの上書き・Equals(string)）・string と bool への明示の変換のメソッドの意味を見ずに、値の変換で写した中の値の比較にし、C# と違う行を返す（大文字小文字を無視する等値を中の値の等値に、値の後ろに ! を足す変換と値が Alice のときだけ真にする変換を列の値そのものに書く。上書きした Equals を呼ぶ List・HashSet の Contains も中の値の IN にする。5 方言の EF Core 版で見た。大文字小文字を無視する等値の行は、既定の照合順序が大文字小文字を無視する SQL Server・MySQL では C# と同じ行を返す）。QuickER 版は利用者のコードを名指しして断る（修正の区切り「翻訳器」）";

    /// <summary>EF Core 版が値オブジェクトの列と比べる値を値オブジェクトの変換に通せずに断る指摘の名前</summary>
    public const string EfCoreValueObjectRawParameterFinding = "efcore-value-object-raw-parameter";

    /// <summary>値オブジェクトの列と比べる値を EF Core が値オブジェクトの変換に通せずに断る理由（述語の表の行が使う）</summary>
    public const string EfCoreValueObjectRawParameterReason =
        "EF Core は値オブジェクトの列と比べるパラメータを列の値の変換（ValueConverter）に通し、列の値の型でない値（基底に手書きした operator <(基底, double) の double・object の並びの、列と別の型の値オブジェクト）を Convert.ChangeType で写せずに InvalidCastException で断る（ドライバに渡る前の EF Core のパラメータの組み立てで出る。5 方言の EF Core 版で見た）。黙って違う行を返す形ではない";

    /// <summary>
    /// 値オブジェクトの順序の演算子の規則（Pending・EF Core 版の 5 方言）：生成の値オブジェクトの順序の演算子を、どちらかの項が null なら偽の
    /// SQL の比較として読んだ答え（<see cref="EfCoreValueObjectOperators.AsSqlComparison"/>）が C# と違う行
    /// </summary>
    private static readonly Rule EfCoreValueObjectOrderingNulls = new(
        row =>
            row.Levels[TranslatorParityBindingRows.ColumnShape]
                == TranslatorParityBindingRows.ValueObjectShape
            && EfCoreValueObjectOperators.HasGeneratedOrdering(row.Predicate)
            && DivergesFrom(row, EfCoreValueObjectOperators.AsSqlComparison(row.Predicate)),
        EfCoreValueObjectOrderingNullsFinding,
        KnownKind.Pending,
        EfCoreLedgerReleaseSlice,
        EfCoreValueObjectOrderingNullsReason
    );

    /// <summary>
    /// 値オブジェクトと中の値を混ぜた object の並びの規則（Pending・EF Core 版の 5 方言）：値オブジェクトの列の object の並びは、2 つ目の要素が
    /// 中の値（値オブジェクトでない）で、EF Core は要素ごとに値オブジェクトの変換を当てて <see cref="InvalidCastException"/> で断る（値のプールが
    /// null の行は要素が null だけで、型の違う要素が無い）
    /// </summary>
    private static readonly Rule EfCoreValueObjectMixedBoxed = new(
        row =>
            row.Levels[TranslatorParityBindingRows.ColumnShape]
                == TranslatorParityBindingRows.ValueObjectShape
            && row.Levels[TranslatorParityBindingRows.ValueShape]
                == TranslatorParityBindingRows.Boxed
            && row.Levels[TranslatorParityBindingRows.ValuePool] != NullPool.NullValueObject,
        EfCoreValueObjectMixedBoxedFinding,
        KnownKind.Pending,
        EfCoreLedgerReleaseSlice,
        "EF Core は値オブジェクトの列と比べる object の並びの Contains で、要素ごとに値オブジェクトの値の変換を当てるので、値オブジェクトでない要素（中の値）を値オブジェクトへ変換できずに InvalidCastException で断る（C# は値オブジェクトと中の値を等しいとみなさず、型の違う要素に当てない）。直すか Accepted にするかは後の区切りが実測で決める"
    );

    /// <summary>実装先の範囲</summary>
    /// <param name="target">実装先</param>
    public static string ScopeOf(RuntimeTarget target) => $"{target}/binding";

    /// <summary>実装先の既知の失敗の項目</summary>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<KnownEntry> EntriesFor(RuntimeTarget target) =>
        Entries.Value.TryGetValue(target, out var entries) ? entries : [];

    /// <summary>
    /// 1 行の結果を、その行の項目だけの一覧と照合する（一致しない行が一覧に無ければ赤・一覧にある行が一致すれば赤）
    /// </summary>
    /// <param name="target">実装先</param>
    /// <param name="id">行の Id</param>
    /// <param name="outcome">結果</param>
    public static void AssertRow(RuntimeTarget target, string id, BindingRunOutcome outcome)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{target} {id}\n  述語: {TranslatorParityBindingRows.Rows[id].Input.Predicate}\n{outcome.Describe()}"
        );

        var set = new KnownFailureSet(
            EngineIds.GeneratedRuntime,
            [.. EntriesFor(target).Where(entry => entry.Signature == id)]
        );
        IReadOnlyList<EngineFailure> failures = outcome.Matched
            ? []
            : [new EngineFailure(ScopeOf(target), id, outcome.Describe(), Source: outcome)];

        set.Classify(failures, _ => true).AssertClean($"値の束縛の生成の表（{target}）");
    }

    /// <summary>一覧の項目の問題（実装先が流さない行・表に無い行を名指す。項目の整合は一覧を作るときに検査する）</summary>
    /// <param name="target">実装先</param>
    public static IEnumerable<string> Problems(RuntimeTarget target)
    {
        _ = new KnownFailureSet(EngineIds.GeneratedRuntime, EntriesFor(target));

        foreach (var entry in EntriesFor(target))
        {
            if (entry.Scope != ScopeOf(target))
            {
                yield return $"{entry.Signature}: 範囲 {entry.Scope} が {ScopeOf(target)} でない";
            }

            if (
                entry.Signature is not { } id
                || !TranslatorParityBindingRows.Rows.Any(row =>
                    row.Id == id && TranslatorParityBindingRows.RunsOn(target, row.Input.Levels)
                )
            )
            {
                yield return $"{entry.Signature}: {target} が流す生成の表の行に無い";
            }
        }
    }

    // ===== 規則 =====

    /// <summary>1 つの規則（当てはまる行・指摘の名前・種類・直す区切りか理由）</summary>
    private sealed record Rule(
        Func<TranslatorParityBinding, bool> Applies,
        string Finding,
        KnownKind Kind,
        string? FixedIn,
        string? Reason
    );

    /// <summary>実装先ごとの規則（前の規則が先に行を取る）</summary>
    private static IReadOnlyList<Rule> RulesFor(RuntimeTarget target) =>
        target switch
        {
            RuntimeTarget.AdoSqlite =>
            [
                QuickErNarrowingColumnCast,
                QuickErUlongColumnCast,
                QuickErComparerSetRefused,
            ],
            RuntimeTarget.AdoSqlServer =>
            [
                QuickErNarrowingColumnCast,
                QuickErUlongColumnCast,
                QuickErComparerSetRefused,
            ],
            RuntimeTarget.EfCoreSqlite =>
            [
                EfCoreValueObjectOrderingNulls,
                EfCoreValueObjectMixedBoxed,
                // 1 本のパラメータで送る ulong の値の並び（null の要素を含む形を含む）は、long の範囲の外の値を JSON の符号なしの数で送り、
                // json_each が REAL として返すので、列の側の (ulong) を外した整数の列とどの行も等しくならない（捕捉した並びは ulong の値を long へ
                // 写して送り、C# と一致する。null の要素を含む形も、2026-12-05 の Docker の実行で同じく割れた）
                new(
                    row =>
                        TranslatorParityBindingRows.IsJsonCollectionShape(
                            row.Levels[TranslatorParityBindingRows.ValueShape]
                        )
                        && row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.ULongCast
                        && row.ComparedType == typeof(ulong)
                        && DivergesFrom(row, row.PredicateWithout(NarrowingDrop.Column)),
                    SqliteUlongJsonCollectionFinding,
                    KnownKind.Pending,
                    EfCoreLedgerReleaseSlice,
                    SqliteJsonCollectionUlongReason
                ),
                EfCoreSqliteEqualsDecimalText,
                new(
                    row =>
                        row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                        && IsIntegerDecimalEquality(row)
                        && Diverges(row, NeverEqual, NeverEqual),
                    SqliteExecuteUpdateFinding,
                    KnownKind.Accepted,
                    null,
                    SqliteExecuteUpdateReason
                ),
                CharValueSentAsText(RuntimeTarget.EfCoreSqlite),
                // UInt64 どうしの大小の比較は、EF Core の SQLite プロバイダが翻訳できずに断る（値に依らず必ず例外なので形だけで決める。
                // 比べる型が decimal〔decimal・符号つきの値と比べる〕なら ef_compare で数として比べ、断らない）
                new(
                    row =>
                        row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.ULongCast
                        && row.ComparedType == typeof(ulong)
                        && IsOrdering(row),
                    SqliteUlongOrderingFinding,
                    KnownKind.Accepted,
                    null,
                    SqliteUlongOrderingReason
                ),
                // 符号だけの変換の列と decimal の値の等値・IN は、Query() の条件の書き換え（SqliteIntegralDecimalEquality）が ulong への変換の列を
                // 書き換えず、uint への変換の列は書き換えを通らない ExecuteUpdate の WHERE で、EF Core の SQLite プロバイダが文字列で比べる（整数の
                // 値の decimal はどの行とも等しくない）
                new(
                    row =>
                        TranslatorParityBindingRows.IsSignCastShape(
                            row.Levels[TranslatorParityBindingRows.ColumnShape]
                        )
                        && IsSqliteSignCastDecimalText(row)
                        && Diverges(row, NeverEqual, NeverEqual),
                    SqliteSignCastDecimalEqualityFinding,
                    KnownKind.Pending,
                    TriggerSlice,
                    SqliteSignCastDecimalEqualityReason
                ),
                SignOnlyColumnCast(SignOnlySqliteReason, sqlite: true),
                // money の列の (int) は CAST(列 AS INTEGER) が小数部を切り捨て、C# と同じ値になる（2026-11-29 の Docker の実行）
                NarrowingColumnCast(
                    _ => false,
                    row =>
                        row.ColumnType != TranslatorParityBindingRows.Money
                        && WithoutColumnCast(row),
                    NarrowingSqliteReason
                ),
                EfCoreComparerSet(RuntimeTarget.EfCoreSqlite),
                EfCoreBoxedElements(row => BoxedDiverges(row, RuntimeTarget.EfCoreSqlite)),
            ],
            RuntimeTarget.EfCoreSqlServer =>
            [
                EfCoreValueObjectOrderingNulls,
                EfCoreValueObjectMixedBoxed,
                new(
                    row =>
                        row.Levels[TranslatorParityBindingRows.ColumnShape]
                            != TranslatorParityBindingRows.DatePart
                        && row.ColumnType
                            is TranslatorParityBindingRows.LegacyDateTime
                                or TranslatorParityBindingRows.SmallDateTime
                        && IsLiteralOnEfCore(row)
                        && Diverges(
                            row,
                            SqlServerLiteralRounding(row),
                            SqlServerLiteralRounding(row)
                        ),
                    SqlServerConstantFinding,
                    KnownKind.Accepted,
                    null,
                    SqlServerConstantReason
                ),
                // ExecuteUpdate の WHERE は列の型のパラメータのまま送る（日付部品と比べるパラメータも、元の列の型で送られる。EF Core がリテラル
                // として書く値〔定数・行に依らないメソッド呼び出し〕はパラメータでないので入れない：日時の列と比べるリテラルは前の定数の規則、日付
                // 部品と比べるリテラルは後ろの date の定数の規則が取る。1 本の JSON のパラメータで送る値の並びは、null の要素を含む形も含めて、
                // パラメータが nvarchar の JSON で列の型のパラメータでないので入れない）
                new(
                    row =>
                        !TranslatorParityBindingRows.IsJsonCollectionShape(
                            row.Levels[TranslatorParityBindingRows.ValueShape]
                        )
                        && !IsLiteralOnEfCore(row)
                        && row.ColumnType
                            is TranslatorParityBindingRows.LegacyDateTime
                                or TranslatorParityBindingRows.SmallDateTime
                        && row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                        && Diverges(row, SqlServerRounding(row), SqlServerRounding(row)),
                    SqlServerExecuteUpdateFinding,
                    KnownKind.Accepted,
                    null,
                    SqlServerExecuteUpdateReason
                ),
                // ExecuteUpdate の WHERE の、null の要素を含む 1 本のパラメータの並びは、EF Core が OPENJSON に列の型の WITH を書かず、SQL Server が
                // 要素を JSON の文字列から列の型へ変換して比べる（実行器の ApplyPredicates の書き換え SqlServerParameterListNulls を通らない直接の入口）。
                // 値オブジェクトの列も、値変換の後の値を同じ JSON の書き方で送るので同じ
                new(
                    row =>
                        row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                        && row.Levels[TranslatorParityBindingRows.ValueShape]
                            == TranslatorParityBindingRows.JsonCollectionNull
                        && row.Levels[TranslatorParityBindingRows.ColumnShape]
                            is TranslatorParityBindingRows.Plain
                                or TranslatorParityBindingRows.ValueObjectShape
                        && SqlServerJsonTextConversion(row) is { } conversion
                        && Diverges(row, null, conversion),
                    SqlServerExecuteUpdateListNullsFinding,
                    KnownKind.Accepted,
                    null,
                    SqlServerExecuteUpdateListNullsReason
                ),
                DateConstant(datePartIsDate: true, valueObjectValueReadsAsDateTime: true),
                // Unicode でない列（probes.ansi）と比べる文字列の定数・行に依らないメソッド呼び出しの値は、EF Core が Unicode でないリテラル
                // （'日本'）で書き、SQL Server がコードページ 1252 で表せない文字を ? に変えて比べる
                new(
                    row =>
                        row.ColumnType == TranslatorParityBindingRows.Ansi
                        && IsLiteralOnEfCore(row)
                        && Diverges(row, SqlServerNonUnicodeText, SqlServerNonUnicodeText),
                    SqlServerNonUnicodeConstantFinding,
                    KnownKind.Accepted,
                    null,
                    SqlServerNonUnicodeConstantReason
                ),
                CharValueSentAsText(RuntimeTarget.EfCoreSqlServer),
                SignOnlyColumnCast(SignOnlySqlServerReason),
                // int の列の (byte) は tinyint への CAST で -1 の行が、bigint の列の (short) は smallint への CAST で long の上限・下限の行が
                // 範囲の外になり、どの形も断る（decimal の列の (int) は小数部を切り捨て、C# と同じ値になる）
                NarrowingColumnCast(
                    row =>
                        row.ColumnType
                            is TranslatorParityBindingRows.Int
                                or TranslatorParityBindingRows.BigInt,
                    row =>
                        row.ColumnType == TranslatorParityBindingRows.Money
                            ? DivergesOnRoundedPrice(row)
                            : WithoutColumnCast(row),
                    NarrowingSqlServerReason
                ),
                EfCoreComparerSet(RuntimeTarget.EfCoreSqlServer),
                EfCoreBoxedElements(row => BoxedDiverges(row, RuntimeTarget.EfCoreSqlServer)),
            ],
            RuntimeTarget.EfCorePostgreSql =>
            [
                EfCoreValueObjectOrderingNulls,
                EfCoreValueObjectMixedBoxed,
                EfCorePostgreSqlNegativeMoneyLiteral,
                EfCorePostgreSqlNegativeValueObjectMoneyLiteral,
                // 値オブジェクトの列の ExecuteUpdate の WHERE の、null を含む並びをパラメータで送る形（値のプールが null-value-object の並びと、
                // EF.Parameter(list) の後ろに null の要素を足した並び。定数・メソッド呼び出しのリテラルと、要素が null だけの boxed の並びは割れない。
                // EF.Parameter の並びも 2026-12-05 の Docker の実行で同じ NullReferenceException になった）
                new(
                    row =>
                        row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                        && row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.ValueObjectShape
                        && (
                            row.Levels[TranslatorParityBindingRows.ValuePool]
                                == NullPool.NullValueObject
                            || row.Levels[TranslatorParityBindingRows.ValueShape]
                                == TranslatorParityBindingRows.JsonCollectionNull
                        )
                        && row.Levels[TranslatorParityBindingRows.ValueCount]
                            != TranslatorParityBindingRows.Single
                        && row.Levels[TranslatorParityBindingRows.ValueShape]
                            != TranslatorParityBindingRows.Boxed
                        && !IsLiteralOnEfCore(row),
                    PostgreSqlExecuteUpdateValueObjectNullsFinding,
                    KnownKind.Accepted,
                    null,
                    PostgreSqlExecuteUpdateValueObjectNullsReason
                ),
                DateConstant(datePartIsDate: false, valueObjectValueReadsAsDateTime: false),
                // PostgreSQL の timestamp の列（datetime・datetime2・smalldatetime を写した列）と比べる DateTime の定数・メソッド呼び出しの
                // リスト・配列は、EF Core の Npgsql の翻訳が timestamptz の配列とみなして NotSupportedException で断る（値に依らず必ず割れる。
                // 捕まえた変数のリストはパラメータになって通る）。新しい指摘・きっかけ待ち。値オブジェクトの列は、EF Core が列の値の変換から
                // timestamp のリテラル（TIMESTAMP '…'）を書き、null の要素を IS NULL へ畳むので割れない（2026-12-05 の Docker の実行で読んだ。
                // Kind=Utc の値は後ろの Utc の規則が取る）
                new(
                    row =>
                        IsTimestampColumn(row)
                        && row.Levels[TranslatorParityBindingRows.ValueCount]
                            != TranslatorParityBindingRows.Single
                        && IsLiteralOnEfCore(row)
                        && row.Levels[TranslatorParityBindingRows.ColumnShape]
                            != TranslatorParityBindingRows.ValueObjectShape,
                    PostgreSqlConstantListFinding,
                    KnownKind.Pending,
                    TriggerSlice,
                    null
                ),
                // timestamp の列と Kind=Utc の値：ExecuteUpdate の WHERE（インターセプターは SET と見分けられないので値を変えない）は書く規則の
                // 割り切り、定数・メソッド呼び出しの値は EF Core が書くリテラル（インターセプターの外）の割り切り。パラメータで送る Query・
                // ExecuteDelete はインターセプターが Kind を外して送る（ha1・区切り a で直した）
                new(
                    row =>
                        IsTimestampColumn(row)
                        && row.Levels[TranslatorParityBindingRows.DateTimeKind]
                            == TranslatorParityBindingRows.Utc
                        && row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate,
                    PostgreSqlUtcOnTimestampFinding,
                    KnownKind.Accepted,
                    null,
                    PostgreSqlUtcOnTimestampReason
                ),
                new(
                    row =>
                        IsTimestampColumn(row)
                        && row.Levels[TranslatorParityBindingRows.DateTimeKind]
                            == TranslatorParityBindingRows.Utc
                        && IsLiteralOnEfCore(row),
                    PostgreSqlUtcLiteralOnTimestampFinding,
                    KnownKind.Accepted,
                    null,
                    PostgreSqlUtcLiteralOnTimestampReason
                ),
                CharValueSentAsText(RuntimeTarget.EfCorePostgreSql),
                SignOnlyColumnCast(SignOnlyPostgreSqlReason),
                // money の列の (int) と Equals(object)：値の実行時の型が int（受け手と同じ型）なら EF Core は列の変換をそのまま書き、PostgreSQL が
                // money を integer へ CAST できずに断る（値に依らず必ず例外なので形だけで決める。型の違う値は偽の定数に畳み、CAST を書かない）
                new(
                    row =>
                        row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.NarrowingCast
                        && IsEqualsObject(row)
                        && row.ColumnType == TranslatorParityBindingRows.Money
                        && row.ComparedType == typeof(int),
                    EfCoreNarrowingColumnCastFinding,
                    KnownKind.Pending,
                    TriggerSlice,
                    NarrowingPostgreSqlReason
                ),
                // bigint の列の (short) は smallint に入らない行で断り、int の列の (byte) は smallint への CAST で -1 の行を折り返さない
                NarrowingColumnCast(
                    row =>
                        row.ColumnType
                            is TranslatorParityBindingRows.BigInt
                                or TranslatorParityBindingRows.Money
                        || CastValueOverflowsColumnCastOnUpdate(row),
                    WithoutColumnCast,
                    NarrowingPostgreSqlReason
                ),
                EfCoreComparerSet(RuntimeTarget.EfCorePostgreSql),
                EfCoreBoxedElements(row => BoxedDiverges(row, RuntimeTarget.EfCorePostgreSql)),
            ],
            RuntimeTarget.EfCoreMySql =>
            [
                EfCoreJsonCollectionNotTranslated("MySql.EntityFrameworkCore 10.0.12"),
                EfCoreValueObjectOrderingNulls,
                EfCoreValueObjectMixedBoxed,
                CharValueSentAsText(RuntimeTarget.EfCoreMySql),
                SignOnlyColumnCast(SignOnlyMySqlReason),
                NarrowingColumnCast(
                    CastValueOverflowsColumnCastOnUpdate,
                    WithoutColumnCast,
                    NarrowingMySqlReason
                ),
                EfCoreComparerSet(RuntimeTarget.EfCoreMySql),
                EfCoreBoxedElements(row => BoxedDiverges(row, RuntimeTarget.EfCoreMySql)),
            ],
            RuntimeTarget.EfCoreOracle =>
            [
                EfCoreJsonCollectionNotTranslated("Oracle.EntityFrameworkCore 10.23.26400"),
                EfCoreValueObjectOrderingNulls,
                EfCoreValueObjectMixedBoxed,
                CharValueSentAsText(RuntimeTarget.EfCoreOracle),
                SignOnlyColumnCast(SignOnlyOracleReason),
                // bigint の列の (short) は NUMBER(5) に入らない行で断り、int の列の (byte) は TO_NUMBER(列, 'xx') で列の 10 進の綴りを
                // 16 進として読む
                NarrowingColumnCast(
                    row => row.ColumnType == TranslatorParityBindingRows.BigInt,
                    row =>
                        row.ColumnType == TranslatorParityBindingRows.Int
                            ? DivergesOnColumnImage(row, OracleHexImage)
                        : row.ColumnType == TranslatorParityBindingRows.Money
                            ? DivergesOnRoundedPrice(row)
                        : WithoutColumnCast(row),
                    NarrowingOracleReason
                ),
                EfCoreComparerSet(RuntimeTarget.EfCoreOracle),
                EfCoreBoxedElements(row => BoxedDiverges(row, RuntimeTarget.EfCoreOracle)),
            ],
            _ => [],
        };

    /// <summary>
    /// EF Core 版の数の列と比べる捕捉した char の値（Pending・きっかけ待ち）：EF Core は char を数へ広げる変換を外し、値を char のまま
    /// （文字列として）送る。どの行が割れるかは方言の扱いで決める（Docker の実行で読んだもの）
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>SQLite：ExecuteUpdate の WHERE と ExecuteDelete の条件で、変換を書かない int の列（素の列）と比べる値を TEXT で送り、SQLite は
    /// 整数の列をどの TEXT よりも小さいとみなす（例外にならず黙って割れる。値を整数の上限へ置き換えた C# の答えになる行。ExecuteDelete は
    /// 値のプールの正本の区切りで網羅の配列の並びが変わり、初めて出た組で確かめた）。列の側に変換を書いた形は EF Core が
    /// <c>CAST(unicode(@Value) AS INTEGER)</c> で数にして送るので C# と一致する。Query() の条件も C# と一致する。</item>
    /// <item>bigint の列（5 方言）：C# が char を long へ広げ（値を保つ変換では decimal へ）、EF Core はその型のパラメータ（Int64・decimal）で
    /// 送るので C# と一致する（値の束縛の生成の表で、bigint の列の ExecuteUpdate・値を保つ変換の ExecuteDelete の行を確かめた）。以下の方言の
    /// 振る舞いはどれも int の列のもの。</item>
    /// <item>PostgreSQL：ExecuteUpdate の WHERE は integer のパラメータに char を書けず InvalidCastException、列の側に値を保つ変換を書いた形は
    /// 文字列のパラメータを integer へ変換して 22P02（どちらも値に依らず必ず例外なので形だけで決める）。</item>
    /// <item>SQL Server・Oracle：列の側に値を保つ変換を書いた形は文字列のパラメータを int・NUMBER へ変換して断る（変換のエラー・ORA-01722。
    /// 形だけで決める）。変換の無い列の ExecuteUpdate は C# と一致する。SQL Server の float の素の列は、C# の char から double への変換を
    /// <c>CAST(CAST(@Value AS int) AS float)</c> と訳し、文字列のパラメータを int へ変換して断る（比べ方・経路に依らず必ず例外なので形だけで
    /// 決める）。</item>
    /// <item>float の素の列（SQLite のほかの 4 方言）：EF Core は C# の char から double への変換を、char のまま送った値を整数へ変換する
    /// CAST と訳す。SQL Server・PostgreSQL・Oracle は断り、MySQL は書き込みの文で断って Query() の条件では値を 0 と読む。</item>
    /// <item>MySQL：列の側に値を保つ変換を書いた形は、文字列のパラメータを数へ変換する。書き込みの文（ExecuteDelete・ExecuteUpdate）は厳格の
    /// モードで Truncated incorrect DOUBLE value の例外、Query() は警告だけで値を 0 として比べ黙って割れうる（値を 0 へ置き換えた C# の答えに
    /// なる行。今のシードでは 0 を持つ行が無く一致する）。</item>
    /// </list>
    /// 回避は docs/code-generation-queries.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation（値を <c>(int)c</c> か int の変数にして渡す）。
    /// </remarks>
    /// <param name="target">EF Core の実装先</param>
    private static Rule CharValueSentAsText(RuntimeTarget target) =>
        new(
            row =>
            {
                if (
                    row.Levels[TranslatorParityBindingRows.ValueShape]
                    != TranslatorParityBindingRows.ImplicitChar
                )
                {
                    return false;
                }

                // char のまま object へ箱詰めして渡す Equals(object) は、EF Core が受け手の型と違う型の Equals(object) を偽の定数に畳み
                // （ComparedLikeColumnCast の remarks）、C# の Equals(object) も型の違いで偽なので割れない（2026-12-05 の Docker の実行で、
                // PostgreSQL の行 vb-int-ulong-cast-equals-object-single-integral-none-implicit-char-execute-update が C# と一致した）
                if (IsEqualsObject(row) && EqualsObjectValueType(row) == typeof(char))
                {
                    return false;
                }

                // bigint の列は、C# が char を long（値を保つ変換なら decimal）へ広げた値を EF Core がそのまま Int64・decimal のパラメータで
                // 送るので割れない（2026-11-27 の Docker の実行で 5 方言とも C# と一致した：@p Int64/Bigint 1・@p Decimal/Numeric 1 ほか）
                var update = row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate;
                var plain =
                    row.Levels[TranslatorParityBindingRows.ColumnShape]
                    == TranslatorParityBindingRows.Plain;

                // float・decimal・money の列の型つきの Equals（区切り fix-binding-m4 で char の暗黙の変換を数の列へ広げて見つけた）：C# が char を
                // 列の型へ広げた値を、EF Core は値を保つ変換の形と同じく char のまま（文字列として）送り、列の型へ変換させる（2026-11-29 の Docker の
                // 実行：SQL Server の変換のエラー・Oracle の ORA-01722・PostgreSQL の 22P02・MySQL の書き込みの文の Truncated incorrect DOUBLE value。
                // SQLite は C# と一致した）
                // SQL Server の float の素の列は、C# が char を double へ広げる変換を EF Core が CAST(CAST(@Value AS int) AS float) と訳し、char の
                // まま（nvarchar で）送った値を int へ変換できずに断る（2026-12-04 の Docker の実行：行
                // vb-float-plain-greater-single-integral-none-implicit-char-execute-update の Conversion failed when converting the nvarchar
                // value 'd' to data type int。比べ方と経路に依らない訳し方なので、比べ方・経路で絞らない。decimal・money の列は C# の
                // op_Implicit を EF Core が評価した decimal のパラメータで送り、同じ実行の行が一致した）。PostgreSQL・Oracle・MySQL も同じ訳し方で、
                // 同じ行が char のまま送った値を整数へ変換できずに断る（2026-12-05 の Docker の実行：PostgreSQL の 22P02 invalid input syntax for
                // type integer: "d"・Oracle の ORA-01722・MySQL の書き込みの文の Truncated incorrect DOUBLE value: 'd'。表の float の素の列の
                // char の行はこの ExecuteUpdate の 1 行だけで、Query() の条件は確かめていない。MySQL の SELECT は変換できない文字列を 0 と読むので、
                // Query() の条件は値を 0 と読んで答えが変わる行だけにする）。値オブジェクトの中の値（x.Ratio.Value）と比べる形も同じ訳し方で、
                // 2026-12-05 の Docker の実行の行 vb-float-value-object-value-greater-or-equal-single-integral-none-implicit-char-query で、
                // SQL Server が Conversion failed when converting the nvarchar value 'd' to data type int・PostgreSQL が 22P02・Oracle が
                // ORA-01722 で断り、MySQL の Query() が値を 0 と読んで黙って割れた
                if (
                    target != RuntimeTarget.EfCoreSqlite
                    && row.ColumnType == TranslatorParityBindingRows.Float
                    && (
                        plain
                        || row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.ValueObjectValueShape
                    )
                )
                {
                    return target != RuntimeTarget.EfCoreMySql
                        || row.QueryPath != TranslatorParityBindingRows.Query
                        || Diverges(row, _ => 0, null);
                }

                if (row.ColumnType != TranslatorParityBindingRows.Int)
                {
                    return row.ColumnType != TranslatorParityBindingRows.BigInt
                        && row.Levels[TranslatorParityBindingRows.Comparison]
                            == TranslatorParityBindingRows.EqualsMethod
                        && target switch
                        {
                            RuntimeTarget.EfCoreSqlServer
                            or RuntimeTarget.EfCoreOracle
                            or RuntimeTarget.EfCorePostgreSql => true,
                            RuntimeTarget.EfCoreMySql => row.QueryPath
                                != TranslatorParityBindingRows.Query
                                || Diverges(row, _ => 0, null),
                            _ => false,
                        };
                }

                var preserving =
                    row.Levels[TranslatorParityBindingRows.ColumnShape]
                    == TranslatorParityBindingRows.PreservingConversion;

                // SQLite の Query() の条件と PostgreSQL の Query() の素の列は、区切り fix-binding-m4 の必ず含む行（int の列の != と char の値）で、
                // SQLite が TEXT で比べて黙って割れ、PostgreSQL が integer のパラメータに char を書けずに断ると確かめた（2026-11-29 の Docker の実行）
                return target switch
                {
                    RuntimeTarget.EfCoreSqlite => plain && Diverges(row, _ => int.MaxValue, null),
                    RuntimeTarget.EfCorePostgreSql => update
                        || preserving
                        || (row.QueryPath == TranslatorParityBindingRows.Query && plain),
                    RuntimeTarget.EfCoreSqlServer or RuntimeTarget.EfCoreOracle => preserving,
                    RuntimeTarget.EfCoreMySql => preserving
                        && (
                            row.QueryPath != TranslatorParityBindingRows.Query
                            || Diverges(row, _ => 0, null)
                        ),
                    _ => false,
                };
            },
            EfCoreCharValueFinding,
            KnownKind.Pending,
            TriggerSlice,
            CharValueReason
        );

    private const string CharValueReason =
        "EF Core は int の列と比べる捕捉した char の値を整数へ広げずに char のまま（文字列として）送る（bigint の列は C# が広げた long・decimal のパラメータで送り割れない）。SQLite は ExecuteUpdate の WHERE と ExecuteDelete の条件で変換を書かない int の列と TEXT で比べて黙って割れ、PostgreSQL は ExecuteUpdate で char を integer のパラメータに書けず、列の側に値を保つ変換を書いた形は 22P02、SQL Server・Oracle はその形で文字列を数へ変換できずに断り、MySQL はその形の書き込みの文が厳格のモードで断り、Query() は警告だけで 0 として比べ黙って割れうる（回避は値を (int)c か int の変数にして渡す：docs/code-generation-queries.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation）";

    /// <summary>
    /// QuickER 版の列の側の値を変える明示の変換（Accepted）：翻訳器が変換を名指しした NotSupportedException で断る（値に依らず必ず例外なので
    /// 形だけで決める。値の側の変換は C# と同じに評価して束縛するので割れない）
    /// </summary>
    private static readonly Rule QuickErNarrowingColumnCast = new(
        row =>
            row.Levels[TranslatorParityBindingRows.ColumnShape]
            == TranslatorParityBindingRows.NarrowingCast,
        QuickErNarrowingColumnCastFinding,
        KnownKind.Accepted,
        null,
        QuickErNarrowingColumnCastReason
    );

    /// <summary>
    /// QuickER 版の列の側の ulong への変換（Accepted）：翻訳器が変換を名指しした NotSupportedException で断る（値に依らず必ず例外なので形だけで
    /// 決める。述語の表の QuickER 版の KnownRefusals から移した）
    /// </summary>
    private static readonly Rule QuickErUlongColumnCast = new(
        row =>
            row.Levels[TranslatorParityBindingRows.ColumnShape]
            == TranslatorParityBindingRows.ULongCast,
        QuickErUlongColumnCastFinding,
        KnownKind.Accepted,
        null,
        QuickErUlongColumnCastReason
    );

    // ===== 区切り fix-binding-m4（4 回目の効果測定の値の束縛の直し残し。直す前の製品の振る舞いを C# へ写した変え方で決める）=====

    /// <summary>
    /// EF Core 版の既定でない比較器の HashSet の Contains の指摘の名前（きっかけ待ち。QuickER 版の 4XT3 と同じ形を EF Core 版で見つけたもの。
    /// EF Core 版だけの空きはきっかけ待ちにする方針）
    /// </summary>
    public const string EfCoreComparerSetFinding = "efcore-comparer-set";

    /// <summary>EF Core 版の要素の型が object の並びの Contains の指摘の名前（きっかけ待ち。QuickER 版の XT2・4XT5 と同じ形）</summary>
    public const string EfCoreBoxedElementsFinding = "efcore-boxed-elements";

    /// <summary>EF Core 版の SQLite の整数の列を decimal へ広げた Equals の指摘の名前（きっかけ待ち。QuickER 版の 4XT4 と同じ形）</summary>
    public const string EfCoreSqliteEqualsDecimalTextFinding = "efcore-sqlite-equals-decimal-text";

    /// <summary>QuickER 版の既定でない比較器でつながる Contains を翻訳器が断る指摘の名前（4XT3 を直した形）</summary>
    public const string QuickErComparerSetRefusedFinding = "quicker-comparer-set-refused";

    /// <summary>
    /// 4XT3 を直した形（Accepted）：既定でない比較器を持つ集合の Contains を、翻訳器が比較器の型を名指しした NotSupportedException で断る
    /// （値に依らず必ず例外なので形だけで決める。<see cref="QuickErNarrowingColumnCast"/> と同じ扱い）
    /// </summary>
    private static readonly Rule QuickErComparerSetRefused = new(
        row =>
            row.Levels[TranslatorParityBindingRows.ValueShape]
            == TranslatorParityBindingRows.ComparerSet,
        QuickErComparerSetRefusedFinding,
        KnownKind.Accepted,
        null,
        "QuickER 版の翻訳器は、既定でない比較器でつながる Contains（比較器を持つ集合・比較器を渡した静的な Contains）を、比較器の型を名指しした NotSupportedException で断る。比較器は SQL で走らせられず、値の IN は比較器が等しいとみなす行を落とすので翻訳しない（docs/code-generation-queries.md「Null compensation」に断りを書いた）"
    );

    /// <summary>
    /// 4XT3（Pending・EF Core 版の 5 方言）：既定でない比較器を渡した HashSet の Contains を、EF Core も比較器を見ずに値の IN にし、列の側の値を
    /// 変える変換（縮める変換・符号だけの変換）も書かない（2026-11-29 の Docker の実行で 5 方言とも例外にならずに黙って割れた）。写しは比較器を
    /// 渡さない HashSet と列の側の変換を外した列（SQLite の符号だけの変換の列と decimal の値は、さらに文字列で比べてどの行とも等しくない）
    /// </summary>
    /// <param name="target">EF Core の実装先</param>
    private static Rule EfCoreComparerSet(RuntimeTarget target) =>
        new(
            row =>
                row.Levels[TranslatorParityBindingRows.ValueShape]
                    == TranslatorParityBindingRows.ComparerSet
                && ComparerSetDiverges(row, target),
            EfCoreComparerSetFinding,
            KnownKind.Pending,
            TriggerSlice,
            "EF Core は既定でない比較器を渡した HashSet の Contains を、比較器を見ずに値の IN にし、列の側の縮める変換・符号だけの変換も書かない（C# は比較器で等しい行にも当て、列の値を変換して比べる。SQLite は符号だけの変換の列と decimal の値を文字列で比べる）"
        );

    /// <summary>
    /// XT2・4XT5（Pending・EF Core 版の 5 方言）：要素の静的な型が object の並びの Contains を、EF Core は要素の実行時の型を見ずに値で比べる。
    /// 方言ごとの写しは <paramref name="diverges"/>（2026-11-29 の Docker の実行で読んだもの）
    /// </summary>
    /// <param name="diverges">その方言で答えが C# と割れるか</param>
    private static Rule EfCoreBoxedElements(Func<TranslatorParityBinding, bool> diverges) =>
        new(
            row =>
                row.Levels[TranslatorParityBindingRows.ValueShape]
                    == TranslatorParityBindingRows.Boxed
                && diverges(row),
            EfCoreBoxedElementsFinding,
            KnownKind.Pending,
            TriggerSlice,
            "EF Core は要素の静的な型が object の並びの Contains を、要素の実行時の型を見ずに値で比べ、列の側の縮める変換・符号だけの変換も書かない（C# は列と実行時の型の違う要素を等しいとみなさない）。SQL Server・PostgreSQL・MySQL・Oracle は要素を列の側の式の型へ変換して比べ（入らなければ例外）、PostgreSQL は浮動小数点・money・符号だけの変換の列で要素を列の型のパラメータに書けずに断り、SQL Server は money の範囲の外の要素を断り、SQLite は要素を数として比べる"
        );

    /// <summary>
    /// 既定でない比較器の HashSet と要素の型が object の並びの行か（列の側の変換の写しを組み込んだ EF Core 版の専用の規則 <see cref="EfCoreComparerSet"/>・
    /// <see cref="EfCoreBoxedElements"/> が受けるので、列の側の変換の規則の割れの写しに当てない。例外になる形〔refuses〕は前の規則が取る）
    /// </summary>
    private static bool IsCollectionShapeOfOwnRule(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.ValueShape]
            is TranslatorParityBindingRows.ComparerSet
                or TranslatorParityBindingRows.Boxed;

    /// <summary>
    /// 既定でない比較器の HashSet の Contains の答えが C# と違うか：比較器を渡さない HashSet で、EF Core が SQL に書かない列の側の変換を外し
    /// （<see cref="ColumnCastDropOf"/>）、方言が値を受け取った形へ要素を変える（SQLite の符号だけの変換の列と decimal の値は文字列で比べて
    /// どの行とも等しくない・SQL Server の datetime・smalldatetime の列は ExecuteUpdate の WHERE と定数で列の刻みへ丸める）。丸めで範囲の外へ
    /// 出る要素は例外（違う）
    /// </summary>
    private static bool ComparerSetDiverges(TranslatorParityBinding row, RuntimeTarget target)
    {
        Func<object, object>? element =
            target == RuntimeTarget.EfCoreSqlite
            && TranslatorParityBindingRows.IsSignCastShape(
                row.Levels[TranslatorParityBindingRows.ColumnShape]
            )
            && IsSqliteSignCastDecimalText(row)
                ? NeverEqual
            : target == RuntimeTarget.EfCoreSqlServer
            && row.ColumnType
                is TranslatorParityBindingRows.LegacyDateTime
                    or TranslatorParityBindingRows.SmallDateTime
            && (
                row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate || IsLiteralOnEfCore(row)
            )
                ? SqlServerRounding(row)
            : null;

        try
        {
            return DivergesFrom(
                row,
                TranslatorParityBindingRows.BuildPredicate(
                    row,
                    null,
                    element,
                    ColumnCastDropOf(row, target),
                    BindingVariant.WithoutComparer
                )
            );
        }
        catch (OverflowException)
        {
            return true;
        }
    }

    /// <summary>
    /// EF Core が SQL に書かない列の側の変換を外すか：符号だけの変換はどの方言も外す（SQLite の ulong への変換は、ulong の値を long へ写して
    /// 送るので C# と同じに当たり、外さない）。縮める変換は int・bigint の列と MySQL で外す（SQLite・SQL Server・Oracle の money と PostgreSQL の
    /// float の列の (int) は DB が CAST して C# と同じ値で比べた＝2026-11-29 の Docker の実行）
    /// </summary>
    private static NarrowingDrop ColumnCastDropOf(TranslatorParityBinding row, RuntimeTarget target)
    {
        var shape = row.Levels[TranslatorParityBindingRows.ColumnShape];

        if (TranslatorParityBindingRows.IsSignCastShape(shape))
        {
            return
                target == RuntimeTarget.EfCoreSqlite
                && shape == TranslatorParityBindingRows.ULongCast
                && row.Levels[TranslatorParityBindingRows.ValueShape]
                    == TranslatorParityBindingRows.ComparerSet
                ? NarrowingDrop.None
                : NarrowingDrop.Column;
        }

        return
            shape == TranslatorParityBindingRows.NarrowingCast
            && (
                row.ColumnType
                    is TranslatorParityBindingRows.Int
                        or TranslatorParityBindingRows.BigInt
                || target == RuntimeTarget.EfCoreMySql
            )
            ? NarrowingDrop.Column
            : NarrowingDrop.None;
    }

    /// <summary>
    /// 要素の型が object の並びの Contains の答えが C# と違うか（方言ごとの写し・2026-11-29 の Docker の実行で読んだもの）：
    /// <list type="bullet">
    /// <item>SQL Server・PostgreSQL・Oracle：要素を比べる列（外した変換を除いた列）の型へ変換して比べる（入らなければ例外）。SQL Server・Oracle の
    /// 符号だけの変換の列は、MySQL と同じく要素を変換の型へ変換して変換を外した列と比べる。</item>
    /// <item>MySQL：要素を外す前の列の側の変換の型へ変換し（入らなければ例外）、変換を外した列と比べる。</item>
    /// <item>PostgreSQL：浮動小数点・money の列（縮める変換の無い形）と符号だけの変換の列は、Npgsql が違う型の要素を列の型のパラメータに書けずに
    /// 断る（形だけで決める）。浮動小数点の列の (int) は DB が CAST して C# と一致した。値のプールが null-value-object の並びは要素が null
    /// だけで、書けない要素が無く C# と一致する（2026-12-05 の Docker の実行で読んだ）。整数の列へ変換する小数の要素は、Npgsql が小数部を 0 の
    /// 向きへ切り捨てて書く（2026-12-05 の Docker の実行：bigint の列と要素 [1.5, 2.5] の NOT IN が id 1 の行を残した。偶数への四捨五入なら
    /// [2, 2] でどの行も残らない）。</item>
    /// <item>SQL Server：money の列と money の範囲の外の要素は算術の桁あふれで断る（形だけで決める）。</item>
    /// <item>SQLite：素の列は要素を比べる型へそろえた並び、縮める変換の列は要素を比べる列の型へ変換した並び、符号だけの変換の列は要素を double で
    /// 比べた等値（ulong の要素は long として読む）。値を保つ変換の列は要素を比べる型へそろえた並びで、decimal へ広げた列（bigint の列）は
    /// 整数の値の decimal の要素を文字列で比べてどの行とも等しくない（2026-12-04 に、網羅の配列の組み替えで出た 3 行で読んだもの）。long へ
    /// 広げた列（int の列）は CAST(列 AS INTEGER) が INTEGER のアフィニティを持ち、TEXT で送った decimal の要素も数として比べる（2026-12-05
    /// に読んだもの）。</item>
    /// </list>
    /// </summary>
    private static bool BoxedDiverges(TranslatorParityBinding row, RuntimeTarget target)
    {
        var shape = row.Levels[TranslatorParityBindingRows.ColumnShape];
        var drop = ColumnCastDropOf(row, target);

        return target switch
        {
            RuntimeTarget.EfCoreSqlite => shape switch
            {
                TranslatorParityBindingRows.PreservingConversion => DivergesFrom(
                    row,
                    row.PredicateAs(
                        row.ColumnType == TranslatorParityBindingRows.BigInt
                            ? BindingVariant.UnboxedDecimalAsText
                            : BindingVariant.Unboxed
                    )
                ),
                TranslatorParityBindingRows.NarrowingCast => DivergesOrThrows(
                    row,
                    BindingVariant.UnboxedToColumn,
                    drop
                ),
                _ when TranslatorParityBindingRows.IsSignCastShape(shape) => DivergesOrThrows(
                    row,
                    BindingVariant.UnboxedAsDouble,
                    drop
                ),
                _ => DivergesFrom(row, row.PredicateAs(BindingVariant.Unboxed)),
            },
            RuntimeTarget.EfCorePostgreSql => row.ColumnType
                is TranslatorParityBindingRows.Float
                    or TranslatorParityBindingRows.Money
                ? shape != TranslatorParityBindingRows.NarrowingCast
                    && row.Levels[TranslatorParityBindingRows.ValuePool] != NullPool.NullValueObject
                : TranslatorParityBindingRows.IsSignCastShape(shape)
                    || DivergesOrThrows(row, BindingVariant.UnboxedToColumnTruncating, drop),
            RuntimeTarget.EfCoreSqlServer => (
                row.ColumnType == TranslatorParityBindingRows.Money
                && row.Levels[TranslatorParityBindingRows.ValuePool] == DecimalPool.BeyondPrecision
            ) || DivergesOrThrows(row, ToColumnOrCastType(shape), drop),
            RuntimeTarget.EfCoreMySql => DivergesOrThrows(
                row,
                BindingVariant.UnboxedToCastType,
                drop
            ),
            // int の素の列と型の最小の 1 つ下の要素：EF Core（Oracle）は要素 -2147483649 を変換せずに Int32 の型のパラメータで送り、例外に
            // ならずに数として比べた（2026-12-05 の Docker の実行で読んだ）。ODP.NET が範囲を検査しない理由と、ほかの範囲の外の整数の要素も
            // 同じかは、原因を確かめていない（この 1 つの形だけを外す）
            RuntimeTarget.EfCoreOracle
                when shape == TranslatorParityBindingRows.Plain
                    && row.ColumnType == TranslatorParityBindingRows.Int
                    && row.Levels[TranslatorParityBindingRows.ValuePool]
                        == IntegerPool.BelowTypeMin => DivergesFrom(
                row,
                row.PredicateAs(BindingVariant.Unboxed)
            ),
            _ => DivergesOrThrows(row, ToColumnOrCastType(shape), drop),
        };
    }

    /// <summary>SQL Server・Oracle の写し：符号だけの変換の列は要素を変換の型へ変換して変換を外した列と比べ（MySQL と同じ）、ほかは要素を比べる列の型へ変換する</summary>
    private static BindingVariant ToColumnOrCastType(string shape) =>
        TranslatorParityBindingRows.IsSignCastShape(shape)
            ? BindingVariant.UnboxedToCastType
            : BindingVariant.UnboxedToColumn;

    /// <summary>組み替えた述語の答えが C# と違うか（組み替えで値が列の型に入らなければ、実装先は例外＝違う）</summary>
    private static bool DivergesOrThrows(
        TranslatorParityBinding row,
        BindingVariant variant,
        NarrowingDrop drop
    )
    {
        try
        {
            return DivergesFrom(
                row,
                TranslatorParityBindingRows.BuildPredicate(row, null, null, drop, variant)
            );
        }
        catch (OverflowException)
        {
            return true;
        }
    }

    /// <summary>
    /// 4XT4（Pending・EF Core 版の SQLite）：整数の列を decimal へ広げた Equals（型つき・Equals(object)）は、Query() の条件の整数と decimal の等値の
    /// 書き換え（SqliteIntegralDecimalEquality＝== と Contains だけ）を通らず、EF Core の SQLite プロバイダが文字列で比べる（整数の値の decimal は
    /// どの行とも等しくない）
    /// </summary>
    private static readonly Rule EfCoreSqliteEqualsDecimalText = new(
        row =>
            IsEqualsMethodForm(row)
            && row.ColumnType
                is TranslatorParityBindingRows.Int
                    or TranslatorParityBindingRows.BigInt
            && row.ComparedType == typeof(decimal)
            && Diverges(row, NeverEqual, NeverEqual),
        EfCoreSqliteEqualsDecimalTextFinding,
        KnownKind.Pending,
        TriggerSlice,
        "EF Core の SQLite プロバイダは整数の列を decimal へ広げた Equals を文字列の比較にし（Query() の条件の書き換えは == と Contains だけ）、整数の値の decimal がどの行とも等しくならない"
    );

    /// <summary>EF Core 版の PostgreSQL の負の money のリテラルの指摘の名前（きっかけ待ち）</summary>
    public const string PostgreSqlNegativeMoneyLiteralFinding =
        "efcore-postgresql-negative-money-literal";

    /// <summary>
    /// EF Core 版の PostgreSQL（Pending・きっかけ待ち）：money の列と比べる負の値の定数（行に依らないメソッド呼び出しの値も）を、EF Core が
    /// 単項のマイナスのついた money のリテラルで書き、PostgreSQL が「operator does not exist: - money」（42883）で断る（値に依らず負の値なら
    /// 必ず例外。2026-11-29 の Docker の実行で見つけた）
    /// </summary>
    private static readonly Rule EfCorePostgreSqlNegativeMoneyLiteral = new(
        row =>
            row.ColumnType == TranslatorParityBindingRows.Money
            && IsLiteralOnEfCore(row)
            && row.Levels[TranslatorParityBindingRows.ColumnShape]
                == TranslatorParityBindingRows.Plain
            && row.Levels[TranslatorParityBindingRows.ValuePool] == DecimalPool.Negative,
        PostgreSqlNegativeMoneyLiteralFinding,
        KnownKind.Pending,
        TriggerSlice,
        "EF Core の Npgsql は money の列と比べる負の定数を単項のマイナスのついた money のリテラルで書き、PostgreSQL が money の単項のマイナスを持たずに断る（42883: operator does not exist: - money）"
    );

    /// <summary>
    /// 値オブジェクトの money の列と比べる負の値の定数（Pending・EF Core 版の PostgreSQL）：素の列の <see cref="EfCorePostgreSqlNegativeMoneyLiteral"/>
    /// と同じ原因で、値オブジェクトの列と、その <c>.Value</c> と比べる値も、EF Core が値の変換を通した money のリテラルを単項のマイナスつきで書く
    /// （2026-12-05 の Docker の実行で、値オブジェクトの列の 2 行と <c>.Value</c> の 1 行を読んだ）
    /// </summary>
    private static readonly Rule EfCorePostgreSqlNegativeValueObjectMoneyLiteral = new(
        row =>
            row.ColumnType == TranslatorParityBindingRows.Money
            && IsLiteralOnEfCore(row)
            && row.Levels[TranslatorParityBindingRows.ColumnShape]
                is TranslatorParityBindingRows.ValueObjectShape
                    or TranslatorParityBindingRows.ValueObjectValueShape
            && row.Levels[TranslatorParityBindingRows.ValuePool] == DecimalPool.Negative,
        PostgreSqlNegativeMoneyLiteralFinding,
        KnownKind.Pending,
        EfCoreLedgerReleaseSlice,
        "EF Core の Npgsql は値オブジェクトの money の列と比べる負の定数を、値の変換を通した money のリテラルに単項のマイナスを付けて書き（WHERE p.price >= -1000.0::money・IN (-1000.0::money, -999.0::money)）、PostgreSQL が money の単項のマイナスを持たずに断る（42883: operator does not exist: - money）。直すか Accepted にするかは後の区切りが決める"
    );

    /// <summary>比べ方が Equals(object) か</summary>
    private static bool IsEqualsObject(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.Comparison]
        == TranslatorParityBindingRows.EqualsObject;

    /// <summary>
    /// 列の側の値を変える変換の規則で答えを予測する行（Equals(object) は、値の型が変換先の型と同じなら同じ水準の == の行、違えば null）
    /// </summary>
    /// <remarks>
    /// <para>
    /// EF Core は Equals(object) の値の型が受け手（変換した列）の型と同じなら列の変換をそのまま書いて == と同じ SQL にし、違えば偽の定数
    /// （<c>WHERE 0 = 1</c>）に畳む（2026-12-05 の Docker の実行で 5 方言とも読んだ）。畳んだ形は C# の Equals(object) も型の違いで偽になるので、
    /// 答えが割れない。
    /// </para>
    /// <para>
    /// 列の側の変換を外した写しは受け手の型が変わって畳み方が変わるので、Equals(object) の行のまま写しを作らず、== の行で予測する
    /// （money の列の (int) と int の値の Equals(object) は、SQL Server・Oracle が四捨五入の CAST で、MySQL が変換を書かずに割れる）。
    /// </para>
    /// </remarks>
    private static TranslatorParityBinding? ComparedLikeColumnCast(TranslatorParityBinding row)
    {
        if (!IsEqualsObject(row))
        {
            return row;
        }

        if (EqualsObjectValueType(row) != TranslatorParityBindingRows.ColumnCastTypeOf(row))
        {
            return null;
        }

        return row with
        {
            Levels = new Dictionary<string, string>(row.Levels, StringComparer.Ordinal)
            {
                [TranslatorParityBindingRows.Comparison] = "equal",
            },
        };
    }

    /// <summary>述語の Equals(object) に渡す値の、object へ箱詰めする前の型</summary>
    private static Type EqualsObjectValueType(TranslatorParityBinding row)
    {
        var finder = new ObjectEqualsFinder();
        finder.Visit(row.Predicate.Body);

        return
            finder.Found?.Arguments[0]
                is UnaryExpression { NodeType: ExpressionType.Convert } boxing
            ? boxing.Operand.Type
            : throw new InvalidOperationException(
                $"Equals(object) の行の述語に、object へ箱詰めした値を渡す Equals(object) の呼び出しが無い：{row.Predicate}"
            );
    }

    /// <summary>式の中の最初の Equals(object) の呼び出しを探す訪問者</summary>
    private sealed class ObjectEqualsFinder : ExpressionVisitor
    {
        /// <summary>見つけた呼び出し（無ければ null）</summary>
        public MethodCallExpression? Found { get; private set; }

        /// <inheritdoc />
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (
                Found is null
                && node.Method.Name == nameof(Equals)
                && node.Arguments.Count == 1
                && node.Arguments[0].Type == typeof(object)
            )
            {
                Found = node;

                return node;
            }

            return base.VisitMethodCall(node);
        }
    }

    /// <summary>
    /// EF Core の SQLite プロバイダが符号だけの変換の列と decimal の値の等値・IN を文字列で比べる形：ulong への変換の列はどの値の形も文字列で
    /// 比べる。uint への変換の列は、Query() の条件の書き換え（SqliteIntegralDecimalEquality が uint から decimal への広げを整数の比較にする＝
    /// Query() と ExecuteDelete）を通らない ExecuteUpdate の WHERE で、値をパラメータで送る形だけ（定数・メソッド呼び出しは EF Core が数の
    /// リテラルで書き、捕捉した ImmutableArray は C# と一致した＝2026-11-29 の Docker の実行。Query() の uint への変換の列は 2026-12-05 の
    /// Docker の実行で C# と一致した）
    /// </summary>
    private static bool IsSqliteSignCastDecimalText(TranslatorParityBinding row) =>
        row.ComparedType == typeof(decimal)
        && IsEquality(row)
        && (
            row.Levels[TranslatorParityBindingRows.ColumnShape]
                == TranslatorParityBindingRows.ULongCast
            || (
                row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                && !IsLiteralOnEfCore(row)
                && row.Levels[TranslatorParityBindingRows.ValueShape]
                    != TranslatorParityBindingRows.ImmutableArrayShape
            )
        );

    /// <summary>
    /// ExecuteUpdate の WHERE で、値の側の縮める変換の値が列の側の縮める変換の型に入らない形（EF Core が値を列の側の変換の型のパラメータへ
    /// 手元で変換して OverflowException で断る＝PostgreSQL・MySQL。2026-11-29 の Docker の実行）
    /// </summary>
    private static bool CastValueOverflowsColumnCastOnUpdate(TranslatorParityBinding row) =>
        row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
        && TranslatorParityBindingRows.ColumnCastTypeOf(row) is { } castType
        && TranslatorParityBindingRows
            .CastValuesOf(row)
            .Any(value =>
            {
                var number = Convert.ToDecimal(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );

                return castType == typeof(byte) ? number is < byte.MinValue or > byte.MaxValue
                    : castType == typeof(short) ? number is < short.MinValue or > short.MaxValue
                    : number is < int.MinValue or > int.MaxValue;
            });

    /// <summary>
    /// money の列の (int) を DB が四捨五入（0 から離れる向き）の CAST で書いた答えが C# の答え（小数部の切り捨て）と違うか（SQL Server・Oracle）
    /// </summary>
    private static bool DivergesOnRoundedPrice(TranslatorParityBinding row)
    {
        if (IsCollectionShapeOfOwnRule(row))
        {
            return false;
        }

        var compiled = TranslatorParityBindingRows
            .ForCSharp(row.PredicateWithout(NarrowingDrop.Column))
            .Compile();
        var hits = TranslatorParityRuntimeTestsBase
            .SeedProbes()
            .Select(seed =>
            {
                seed.Price = seed.Price is { } price
                    ? Math.Round(price, 0, MidpointRounding.AwayFromZero)
                    : null;
                return seed;
            })
            .Where(seed => (bool)compiled.DynamicInvoke(seed)!)
            .Select(seed => (long)seed.ProbeId)
            .ToList();
        var answer =
            row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                ? $"rows={hits.Count}"
                : BindingRunOutcome.Keys(hits);

        return AnswerOf(row, row.Predicate) != answer;
    }

    /// <summary>比べ方が Equals のメソッドの形（型つき・Equals(object)）か</summary>
    private static bool IsEqualsMethodForm(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.Comparison]
            is TranslatorParityBindingRows.EqualsMethod
                or TranslatorParityBindingRows.EqualsObject;

    /// <summary>QuickER 版の列の側の ulong への変換を翻訳器が断る割り切りの指摘の名前</summary>
    public const string QuickErUlongColumnCastFinding = "quicker-ulong-column-cast";

    private const string QuickErUlongColumnCastReason =
        "QuickER 版の翻訳器は、列の側に書いた ulong への変換を、変換を名指しした NotSupportedException で断る。C# が折り返した値は bigint に入らず、SQL で同じ値を作れないので翻訳しない（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation：A cast to ulong is refused because its wrapped value does not fit a bigint）";

    /// <summary>
    /// EF Core 版の列の側の符号だけの変換（(uint)・(ulong)）：5 方言とも負の値を折り返さない変換に書く（例外にならない）ので、変換を外した形の
    /// 答えになり、C# が折り返して当てる行と黙って割れる（述語の表の EF Core の派生の Known から移した。縮める変換と同じ指摘・きっかけ待ち）
    /// </summary>
    /// <param name="reason">実装先の振る舞い（2026-11-27 の Docker の実行で読んだもの）</param>
    /// <param name="sqlite">
    /// EF Core の SQLite の形か：ulong どうしの等値・IN は ulong の値を long へ写して送るので負の値の行と当たって C# と一致し（大小の比較は
    /// 前の規則が断る）、decimal の値との等値・IN と Equals（decimal）は文字列の比較になる（変換の列を TEXT へ CAST した値と decimal の
    /// 綴りを比べ、整数の値の decimal がどの行とも等しくない）ので、どれもこの規則に当てない
    /// </param>
    private static Rule SignOnlyColumnCast(string reason, bool sqlite = false) =>
        new(
            row =>
                TranslatorParityBindingRows.IsSignCastShape(
                    row.Levels[TranslatorParityBindingRows.ColumnShape]
                )
                && !(
                    sqlite
                    && (
                        (
                            row.Levels[TranslatorParityBindingRows.ColumnShape]
                                == TranslatorParityBindingRows.ULongCast
                            && row.ComparedType == typeof(ulong)
                        )
                        || (row.ComparedType == typeof(decimal) && IsSqliteSignCastDecimalText(row))
                        || (IsEqualsMethodForm(row) && row.ComparedType == typeof(decimal))
                    )
                )
                && WithoutColumnCast(row),
            EfCoreNarrowingColumnCastFinding,
            KnownKind.Pending,
            TriggerSlice,
            reason
        );

    /// <summary>EF Core 版の SQLite の UInt64 の大小の比較の割り切りの指摘の名前</summary>
    public const string SqliteUlongOrderingFinding = "efcore-sqlite-ulong-ordering";

    private const string SqliteUlongOrderingReason =
        "EF Core の SQLite プロバイダは UInt64 の大小の比較を翻訳できず、InvalidOperationException で断る（プロバイダの文書の Query limitations：SQLite が持たない型の比較と並び替えはクライアントの評価が要る）";

    /// <summary>EF Core 版の SQLite で EF.Parameter の ulong の値の並びが列の側の (ulong) を外した整数の列と等しくならない指摘の名前（きっかけ待ち）</summary>
    public const string SqliteUlongJsonCollectionFinding = "efcore-sqlite-ulong-json-collection";

    /// <summary>EF Core 版の MySQL・Oracle で EF.Parameter の値の並びの Contains をプロバイダが翻訳できずに断る指摘の名前（Accepted）</summary>
    public const string JsonCollectionNotTranslatedFinding =
        "efcore-json-collection-not-translated";

    /// <summary>
    /// 値の形 json-collection・json-collection-null の規則（Accepted・EF Core 版の MySQL・Oracle）：EF.Parameter(list) の値の並びの Contains は、
    /// プロバイダが 1 本のコレクションのパラメータを翻訳できず、値・null の要素の有無・列の形・経路に依らず InvalidOperationException
    /// （could not be translated）で断る（形だけで決める）
    /// </summary>
    /// <param name="provider">プロバイダのパッケージの名前と版</param>
    private static Rule EfCoreJsonCollectionNotTranslated(string provider) =>
        new(
            row =>
                TranslatorParityBindingRows.IsJsonCollectionShape(
                    row.Levels[TranslatorParityBindingRows.ValueShape]
                ),
            JsonCollectionNotTranslatedFinding,
            KnownKind.Accepted,
            null,
            $"{provider} は、EF.Parameter(list) で渡した値の並びを 1 本のコレクションのパラメータとして SQL に書けず、その Contains の述語を翻訳できないので、EF Core が InvalidOperationException（The LINQ expression ... could not be translated）で断る（2026-12-05 の Docker の実行で、値オブジェクトの列と素の列の json-collection の 100 行すべてと、並びの後ろに null の要素を足した json-collection-null の行すべてで読んだ）。捕捉した並び・定数の並びは IN へ展開されて通るので、EF.Parameter で包まずに渡す"
        );

    private const string SqliteJsonCollectionUlongReason =
        "EF Core の SQLite プロバイダは、EF.Parameter(list) の ulong の値を JSON の配列の符号なしの数で送り（long の範囲の外は 9223372036854775808 など）、json_each が REAL として返すので、列の側の (ulong) を CAST(列 AS INTEGER) に書いた整数の列と等しくならず、C# が折り返して当てる負の値の行が割れる（捕捉した並びは ulong の値を long へ写して送るので C# と一致する）。並びの後ろに null の要素を足した形は、null を除いた並び（@Value_without_nulls）を同じ JSON で送り、同じく割れる（2026-12-05 の Docker の実行）。EF Core 版だけの割れで、QuickER 版（ADO の SQLite）は EF.Parameter を持たないので当たらない。同じ ulong の割れの残り（大小の比較）と同じく、台帳の EF Core の Pending を解く区切りが、ulong の並びを long へ写して送る書き換えで直すかを決める";

    /// <summary>EF Core 版の SQLite の符号だけの変換の列と decimal の値の等値・IN の指摘の名前（きっかけ待ち）</summary>
    public const string SqliteSignCastDecimalEqualityFinding =
        "efcore-sqlite-sign-cast-decimal-equality";

    private const string SqliteSignCastDecimalEqualityReason =
        "EF Core の SQLite プロバイダは、列の側に (uint)・(ulong) を書いた整数の列と decimal の値の等値・IN を CAST(CAST(列 AS INTEGER) AS TEXT) IN (@Value1, @Value2) と書き、decimal のパラメータを TEXT（Decimal/Text の 1・2、-1・0 ほか）で送るので文字列で比べ、整数の値の decimal がどの行とも等しくならない（2026-11-27 の Docker の実行で Query() と ExecuteDelete の 6 行）。Query() と ExecuteDelete の条件の整数と decimal の等値の書き換え（SqliteIntegralDecimalEquality）は uint への変換の列を整数の比較にするので、uint への変換の列が文字列で比べるのは書き換えを通らない ExecuteUpdate の WHERE だけで、ulong への変換の列は書き換えず、どの経路も文字列で比べる（2026-12-05 の Docker の実行で、Query() の uint への変換の列は C# と一致した）";

    private const string SignOnlySqliteReason =
        "EF Core の SQLite プロバイダは列の側の (uint) などを値を変えない変換に書き、負の値を折り返さないので、C# が折り返して当てる行と黙って答えが割れる（例外にならない）";

    private const string SignOnlySqlServerReason =
        "EF Core の SQL Server プロバイダは列の側の (uint)・(ulong) を負の値を折り返さない変換に書くので、C# が折り返して当てる行と黙って答えが割れる（例外にならない。縮める変換と違い、変換先の型の範囲に入らない行が無い）";

    private const string SignOnlyPostgreSqlReason =
        "EF Core の PostgreSQL プロバイダは列の側の (uint)・(ulong) を負の値を折り返さない変換に書くので、C# が折り返して当てる行と黙って答えが割れる（例外にならない。縮める変換と違い、変換先の型の範囲に入らない行が無い）";

    private const string SignOnlyMySqlReason =
        "EF Core の MySQL プロバイダは列の側の (uint)・(ulong) を値を変えない形で比べ、負の値を折り返さない（MySQL の CAST(… AS unsigned) の 64 ビットの折り返しも起きない）ので、C# が折り返して当てる行と黙って答えが割れる（例外にならない）";

    private const string SignOnlyOracleReason =
        "EF Core の Oracle プロバイダは列の側の (uint)・(ulong) を負の値を折り返さない変換に書くので、C# が折り返して当てる行と黙って答えが割れる（例外にならない。縮める変換と違い、変換先の型の範囲に入らない行が無い）";

    /// <summary>
    /// EF Core 版の列の側の値を変える明示の変換：DB の CAST の意味で答えを作る。シードの行を変換先の DB の型に入れられない方言・列の型は
    /// 例外になり（形だけで決める）、入れられる行は DB が CAST した値（多くは元の値のまま＝折り返さない）で比べた答えになる（値を手元で評価する
    /// 値の側の変換は割れない）。直す区切りは決まっていない（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation に、列は変換せずに値の側を
    /// 広げる回避を書いた）
    /// </summary>
    /// <param name="refuses">変換先の DB の型に入らない行（int の列の -1・bigint の列の long の上限と下限）で例外になる列の型か</param>
    /// <param name="diverges">例外にならない列の型で、DB の CAST の答えが C# の答えと違うか</param>
    /// <param name="reason">実装先の振る舞い（Docker の実行で読んだもの）</param>
    private static Rule NarrowingColumnCast(
        Func<TranslatorParityBinding, bool> refuses,
        Func<TranslatorParityBinding, bool> diverges,
        string reason
    ) =>
        new(
            row =>
                row.Levels[TranslatorParityBindingRows.ColumnShape]
                    == TranslatorParityBindingRows.NarrowingCast
                && ComparedLikeColumnCast(row) is { } compared
                && (refuses(compared) || diverges(compared)),
            EfCoreNarrowingColumnCastFinding,
            KnownKind.Pending,
            TriggerSlice,
            reason
        );

    /// <summary>
    /// 列の側の変換を外した形の答え（DB の CAST がシードの値を変えない形）が C# の答えと違うか（シードの decimal の列の値はどれも整数で、
    /// 小数部の切り捨て〔SQL Server・SQLite〕と丸め〔PostgreSQL・Oracle〕のどちらでも値が変わらない）。既定でない比較器の HashSet と要素の型が object の並び
    /// は、列の側の変換を書いても 5 方言とも C# と一致した〔2026-11-29 の Docker の実行〕ので当てない）
    /// </summary>
    private static bool WithoutColumnCast(TranslatorParityBinding row) =>
        !IsCollectionShapeOfOwnRule(row)
        && DivergesFrom(row, row.PredicateWithout(NarrowingDrop.Column));

    /// <summary>
    /// 列の値を DB の CAST の値 <paramref name="image"/> に置き換えたシードへ、列の側の変換を外した述語を当てた答えが C# の答えと違うか
    /// （int の列＝small_child の big_parent_id の行だけ）
    /// </summary>
    private static bool DivergesOnColumnImage(TranslatorParityBinding row, Func<int, int> image)
    {
        if (IsCollectionShapeOfOwnRule(row))
        {
            return false;
        }

        if (row.Entity != BindingEntity.SmallChild)
        {
            throw new InvalidOperationException(
                $"{row.ColumnType} の列は列の値の置き換えを持たない（int の列だけ）"
            );
        }

        var imaged = TranslatorParityRuntimeTestsBase
            .CrossTypeChildren()
            .Select(seed => new SmallChildEntity
            {
                Id = seed.Id,
                BigParentId = seed.BigParentId is { } value ? image(value) : null,
            })
            .ToList<object>();
        var compiled = TranslatorParityBindingRows
            .ForCSharp(row.PredicateWithout(NarrowingDrop.Column))
            .Compile();
        var hits = imaged
            .Where(seed => (bool)compiled.DynamicInvoke(seed)!)
            .Select(seed => (long)((SmallChildEntity)seed).Id)
            .ToList();
        var answer =
            row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
                ? $"rows={hits.Count}"
                : BindingRunOutcome.Keys(hits);

        return AnswerOf(row, row.Predicate) != answer;
    }

    /// <summary>
    /// EF Core の Oracle プロバイダが int の列の (byte) に書く <c>TO_NUMBER(列, 'xx')</c> の値：0 以上の値は 10 進の綴りを 16 進として読み
    /// （シードの 1・2 は変わらない）、負の値の行は折り返した値（255）でなく、比べるどの値（1・2・255・256）とも等しくなく 2 より大きい値に
    /// なる（2026-11-27 の Docker の実行の観測。値そのものは確かめていないので、byte の範囲の外の int の上限の 1 つ下で表す。値の側の縮める変換が
    /// 範囲の端に止めた int の上限との >= にも当たらない＝2026-11-29 の Docker の実行）
    /// </summary>
    private static int OracleHexImage(int value) =>
        value >= 0
            ? int.Parse(
                value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture
            )
            : int.MaxValue - 1;

    private const string NarrowingSqliteReason =
        "EF Core の SQLite プロバイダは列の側の (short) などを CAST(列 AS INTEGER) と書き、値を縮めないので、C# が折り返して当てる行・当てない行と黙って答えが割れる（例外にならない。符号だけの変換の (uint) なども同じく負の値を折り返さない＝符号だけの変換の水準の行・規則 SignOnlyColumnCast）";

    private const string NarrowingMySqlReason =
        "EF Core の MySQL プロバイダは列の側の (short) などを SQL に書かず変換の無い列と比べるので、C# が折り返して当てる行・当てない行と黙って答えが割れる（例外にならない）"
        + SignOnlyCastSilent;

    /// <summary>
    /// 符号だけの変換の振る舞い（2026-11-27 の Docker の実行で 5 方言とも確かめた。SQLite の ulong の大小の比較だけは翻訳が断る）
    /// </summary>
    private const string SignOnlyCastSilent =
        "。符号だけの変換の (uint)・(ulong) も負の値を折り返さず、例外にならずに黙って割れる（符号だけの変換の水準の行・規則 SignOnlyColumnCast）";

    private const string NarrowingSqlServerReason =
        "EF Core の SQL Server プロバイダは列の側の (byte)・(short) を CAST(列 AS tinyint)・CAST(列 AS smallint) と書き、変換先の型に入らない行（int の列の -1 の行・bigint の列の long の上限と下限の行）があると Arithmetic overflow の例外で失敗する（2026-11-27 の Docker の実行：Arithmetic overflow error for data type tinyint, value = -1。例外にならない実行計画〔捕まえた値との等値で観測〕でも、C# が折り返して当てる行を当てない）。等値の単一の値は、主キーの seek に書き換わる実行計画では範囲の外の行を評価せずに断られないことがあり、結果が決まらない（SQL Server 2022 RTM-CU25 で確かめた：主キーの表の CAST(id AS smallint) = 値 は Clustered Index Seek で 1 行を返し、索引の無い表と FORCESCAN では断られる）。decimal の列の (int) は小数部を切り捨て、C# と同じ値になる"
        + SignOnlyCastSilent;

    private const string NarrowingPostgreSqlReason =
        "EF Core の PostgreSQL プロバイダは列の側の (byte)・(short) を ::smallint と書く。smallint に入らない行（bigint の列の long の上限・下限）がある表では 22003: smallint out of range の例外で必ず失敗し、int の列の (byte) は -1 の行を 255 へ折り返さず -1 のまま比べて黙って割れる（2026-11-27 の Docker の実行：DELETE … WHERE s.big_parent_id::smallint < 1 が -1 の行を消す）。money の列の (int) は ::integer と書き、PostgreSQL が money を integer へ CAST できずに必ず断る（2026-12-05 の Docker の実行：42846: cannot cast type money to integer。Equals(object) も、値の実行時の型が int なら同じ CAST を書いて断る）"
        + SignOnlyCastSilent;

    private const string NarrowingOracleReason =
        "EF Core の Oracle プロバイダは列の側の (short) を NUMBER(5) への CAST と書き、5 桁に入らない行（bigint の列の long の上限・下限）がある表では ORA-01438 の例外で必ず失敗する。int の列の (byte) は TO_NUMBER(列, 'xx') と書いて列の 10 進の綴りを 16 進として読み、-1 の行は 255 にならず黙って割れる（2026-11-27 の Docker の実行：= 255・IN (255, 256) が -1 の行に当たらず、< 1 にも <= 1 にも当たらない）"
        + SignOnlyCastSilent;

    /// <summary>等値・IN の比べ方か</summary>
    private static bool IsEquality(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.Comparison]
            is "equal"
                or "not-equal"
                or "in"
                or "not-in";

    /// <summary>大小の比べ方か</summary>
    private static bool IsOrdering(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.Comparison]
            is "less"
                or "greater-or-equal"
                or TranslatorParityBindingRows.LessOrEqual
                or TranslatorParityBindingRows.Greater;

    /// <summary>
    /// date の列（SQL Server は日付部品も）と比べる定数・メソッド呼び出しの値で、値の時刻を落とすと C# の答えが変わる行（EF Core が date の
    /// リテラルで書く）
    /// </summary>
    /// <param name="datePartIsDate">日付部品も date のリテラルと比べる方言か</param>
    /// <param name="valueObjectValueReadsAsDateTime">
    /// 値オブジェクトの <c>.Value</c> の date の列を日時の型へ CAST して読む方言か（SQL Server は <c>CAST([day] AS datetime2)</c> で、値も
    /// datetime2 のリテラルになり時刻が落ちない。PostgreSQL は <c>day::date</c> のまま date のリテラルと比べる。2026-12-05 の Docker の実行で読んだ）
    /// </param>
    private static Rule DateConstant(bool datePartIsDate, bool valueObjectValueReadsAsDateTime) =>
        new(
            row =>
                (
                    (
                        row.ColumnType == TranslatorParityBindingRows.Date
                        && !(
                            valueObjectValueReadsAsDateTime
                            && row.Levels[TranslatorParityBindingRows.ColumnShape]
                                == TranslatorParityBindingRows.ValueObjectValueShape
                        )
                    )
                    || (
                        datePartIsDate
                        && row.Levels[TranslatorParityBindingRows.ColumnShape]
                            == TranslatorParityBindingRows.DatePart
                    )
                )
                && IsLiteralOnEfCore(row)
                && Diverges(row, DropTime, DropTime),
            DateConstantFinding,
            KnownKind.Accepted,
            null,
            DateConstantReason
        );

    private static readonly Lazy<
        IReadOnlyDictionary<RuntimeTarget, IReadOnlyList<KnownEntry>>
    > Entries = new(() =>
        TranslatorParityBindingRows
            .Targets.Select(Enum.Parse<RuntimeTarget>)
            .ToDictionary(target => target, target => Assign(target, RulesFor(target)))
    );

    /// <summary>実装先が流す行を、規則の並びの最初に当てはまった規則の項目にする</summary>
    private static IReadOnlyList<KnownEntry> Assign(RuntimeTarget target, IReadOnlyList<Rule> rules)
    {
        var entries = new List<KnownEntry>();

        foreach (
            var row in TranslatorParityBindingRows.Rows.Where(row =>
                TranslatorParityBindingRows.RunsOn(target, row.Input.Levels)
            )
        )
        {
            var rule = rules.FirstOrDefault(rule => rule.Applies(row.Input));

            if (rule is not null)
            {
                entries.Add(
                    new KnownEntry(
                        rule.Finding,
                        rule.Kind,
                        rule.FixedIn,
                        rule.Reason,
                        ScopeOf(target),
                        KnownMatch.ExactSignature,
                        Signature: row.Id
                    )
                );
            }
        }

        return entries;
    }

    // ===== 行の形と値の変え方 =====

    /// <summary>
    /// EF Core が値を SQL のリテラルとして書く値の形（定数と、行に依らないメソッド呼び出し＝EF Core は呼び出しを評価した値を定数として書く）
    /// </summary>
    private static bool IsLiteralOnEfCore(TranslatorParityBinding row) =>
        row.Levels[TranslatorParityBindingRows.ValueShape]
            is TranslatorParityBindingRows.Constant
                or TranslatorParityBindingRows.MethodCall;

    /// <summary>PostgreSQL で timestamp になる列（datetime・datetime2・smalldatetime を写した列）</summary>
    private static bool IsTimestampColumn(TranslatorParityBinding row) =>
        row.ColumnType
            is TranslatorParityBindingRows.LegacyDateTime
                or TranslatorParityBindingRows.DateTime2
                or TranslatorParityBindingRows.SmallDateTime;

    /// <summary>
    /// 整数の列（int・bigint）と decimal の値の等値・IN（EF Core の SQLite プロバイダが文字列で比べる形。要素の型が object の並びは専用の規則
    /// <see cref="EfCoreBoxedElements"/> が受ける）
    /// </summary>
    private static bool IsIntegerDecimalEquality(TranslatorParityBinding row) =>
        row.ColumnType is TranslatorParityBindingRows.Int or TranslatorParityBindingRows.BigInt
        && row.ComparedType == typeof(decimal)
        && IsEquality(row)
        && row.Levels[TranslatorParityBindingRows.ValueShape] != TranslatorParityBindingRows.Boxed;

    /// <summary>SQL Server の datetime・smalldatetime が値を受け取った形</summary>
    private static Func<object, object> SqlServerRounding(TranslatorParityBinding row) =>
        row.ColumnType == TranslatorParityBindingRows.LegacyDateTime
            ? value => SqlServerDateTimes.ToDateTime((DateTime)value)
            : value => SqlServerDateTimes.ToSmallDateTime((DateTime)value);

    /// <summary>
    /// SQL Server の EF Core 版が datetime・smalldatetime の列と比べる DateTime の定数を書いたリテラルを、サーバーが受け取った形（リテラルの書式で
    /// 小数秒を切り、列の刻みへ丸める）
    /// </summary>
    /// <remarks>
    /// EF Core の SQL Server プロバイダは、smalldatetime のリテラルを秒まで（<c>'2024-01-01T10:00:29'</c>）、datetime のリテラルをミリ秒まで
    /// （<c>'2024-01-01T10:00:00.003'</c>）の書式で書き、書式は残りの桁を切り捨てる。サーバーはそのリテラルを列の刻み（分・1/300 秒）へ丸める。
    /// </remarks>
    private static Func<object, object> SqlServerLiteralRounding(TranslatorParityBinding row) =>
        row.ColumnType == TranslatorParityBindingRows.LegacyDateTime
            ? value =>
                SqlServerDateTimes.ToDateTime(
                    TruncateTicks((DateTime)value, TimeSpan.TicksPerMillisecond)
                )
            : value =>
                SqlServerDateTimes.ToSmallDateTime(
                    TruncateTicks((DateTime)value, TimeSpan.TicksPerSecond)
                );

    /// <summary>日時の tick を単位の倍数へ切り捨てた値（Kind は保つ）</summary>
    private static DateTime TruncateTicks(DateTime value, long unit) =>
        new(value.Ticks - value.Ticks % unit, value.Kind);

    /// <summary>date のリテラルが落とす時刻</summary>
    private static object DropTime(object value) => ((DateTime)value).Date;

    /// <summary>
    /// SQL Server が Unicode でないリテラルを列のコードページ（1252）で読んだ形（表せない文字は ?。近い文字への置き換え〔Ā → A〕は写さない＝
    /// 表の値のプールの ASCII の外の値は日本で、近い文字が無い）
    /// </summary>
    private static object SqlServerNonUnicodeText(object value) =>
        NonUnicodeCodePage.GetString(NonUnicodeCodePage.GetBytes((string)value));

    /// <summary>コードページ 1252（表せない文字は ?）</summary>
    private static readonly System.Text.Encoding NonUnicodeCodePage =
        System.Text.CodePagesEncodingProvider.Instance.GetEncoding(
            1252,
            new System.Text.EncoderReplacementFallback("?"),
            System.Text.DecoderFallback.ReplacementFallback
        )!;

    /// <summary>
    /// SQL Server が列の型の WITH の無い OPENJSON の要素（JSON の文字列）を素の列の型へ変換した形（確かめた列の型だけ。ほかの列の型は null）
    /// </summary>
    /// <remarks>
    /// <para>
    /// decimal(10,2) の列（probes.amount）は、整数部が 8 桁に入らない要素を桁あふれの例外（Arithmetic overflow error converting nvarchar to data
    /// type numeric）で断り、入る要素を小数 2 桁へ四捨五入する。date の列は要素の時刻を落とす。どちらも 2026-12-05 の Docker の実行で読んだ。
    /// </para>
    /// <para>
    /// datetime・smalldatetime の列（素の列と値オブジェクトの列。値オブジェクトも値変換の後の DateTime を同じ JSON の書き方で書く）は、
    /// <see cref="SqlServerLegacyDateTimeText"/> が、EF Core が書く JSON の文字列を SQL Server の文字列からの変換の規則で読んだ形を作る。
    /// 時差つきの文字列（Kind が Local の値）は、文字列からの変換の答えを文書で決められないので予測しない。
    /// </para>
    /// <para>
    /// ほかの列の型（整数の列と小数の要素など）は変換の答えを確かめていないので予測しない（割れれば新しい失敗として名指しされる）。
    /// </para>
    /// </remarks>
    private static Func<object, object>? SqlServerJsonTextConversion(TranslatorParityBinding row) =>
        row.ColumnType switch
        {
            TranslatorParityBindingRows.LegacyDateTime
            or TranslatorParityBindingRows.SmallDateTime
                when row.Levels[TranslatorParityBindingRows.DateTimeKind]
                    != TranslatorParityBindingRows.Local => value =>
                SqlServerLegacyDateTimeText(row.ColumnType, (DateTime)value),
            TranslatorParityBindingRows.Decimal => value =>
            {
                var number = Convert.ToDecimal(
                    value,
                    System.Globalization.CultureInfo.InvariantCulture
                );

                return Math.Abs(decimal.Truncate(number)) >= 100_000_000m
                    ? throw new OverflowException(
                        "decimal(10,2) の列に入らない要素は、SQL Server が文字列からの変換で断る"
                    )
                    : Math.Round(number, 2, MidpointRounding.AwayFromZero);
            },
            TranslatorParityBindingRows.Date => DropTime,
            _ => null,
        };

    /// <summary>
    /// EF Core が JSON の要素として書いた DateTime の文字列を、SQL Server が datetime・smalldatetime の列の型へ変換した値（日時と認めない文字列は
    /// <see cref="FormatException"/>・丸めた値が範囲の外なら <see cref="OverflowException"/>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// EF Core は要素を System.Text.Json の書き方で書く：<c>yyyy-MM-ddTHH:mm:ss</c> に 0 でない小数秒の桁だけを続け、Kind が Utc の値は末尾に
    /// <c>Z</c> を付ける（パラメータの例 <c>"2024-01-01T10:00:00.0068Z"</c>・<c>"2079-06-06T23:59:30"</c>）。この関数も同じ書き方
    /// （<see cref="System.Text.Json.JsonSerializer"/>）で文字列を作る。
    /// </para>
    /// <para>
    /// SQL Server は列の型の優先順位で文字列の側を列の型へ変換する。datetime の文字列の書式（ISO 8601 の <c>yyyy-MM-ddTHH:mm:ss[.mmm]</c>）の
    /// 小数秒は 0〜3 桁で、4 桁以上の文字列は日時と認めずに変換のエラーにする（Microsoft Learn「datetime (Transact-SQL)」の Element ranges と
    /// Character length、「Convert date and time data」の rejects all values it can't recognize）。smalldatetime も同じ文字列の書式を読む
    /// （smalldatetime の文書は書式の表を持たず、例は datetime の書式の文字列。小数秒が 4 桁以上の smalldatetime の文字列は確かめていない）。
    /// 末尾の <c>Z</c> は UTC を表す印として読み、時刻は書いたまま（「CAST and CONVERT (Transact-SQL)」の style 127 の注 9）。
    /// </para>
    /// <para>
    /// 読んだ値は列の刻みへ丸め（datetime は 1/300 秒、smalldatetime は 29.999 秒以上を切り上げ）、丸めた値が列の範囲の外なら変換のエラーにする
    /// （<see cref="SqlServerDateTimes"/>＝それぞれの文書の Accuracy・Element ranges・Date range）。
    /// </para>
    /// <para>
    /// 小数秒 4 桁の判定は、どの行の照合でも区別されない（4 桁の小数秒は 1/300 秒への丸めでも C# の答えを変えるので、判定が無くても同じ行が
    /// 割れる）。判定の根拠は上の Microsoft Learn の書式の記述と、2026-12-07 の測定の例外の文だけなので、判定を変えるときは文書を読み直す。
    /// </para>
    /// </remarks>
    private static object SqlServerLegacyDateTimeText(string columnType, DateTime value)
    {
        var text = System.Text.Json.JsonSerializer.Serialize(value).Trim('"');
        var point = text.IndexOf('.', text.IndexOf('T'));
        var fractionDigits =
            point < 0 ? 0 : text.Skip(point + 1).TakeWhile(char.IsAsciiDigit).Count();

        if (fractionDigits > 3)
        {
            throw new FormatException(
                $"SQL Server は小数秒が {fractionDigits} 桁の文字列 {text} を日時と認めない"
            );
        }

        return columnType == TranslatorParityBindingRows.LegacyDateTime
            ? SqlServerDateTimes.ToDateTime(value)
            : SqlServerDateTimes.ToSmallDateTime(value);
    }

    /// <summary>
    /// EF Core の SQLite プロバイダが整数と decimal の等値を文字列で比べた形：整数の値の decimal はどの整数の行とも等しくない
    /// （小数の値は元からどの行とも等しくない）ので、値を整数でない値へずらす
    /// </summary>
    private static object NeverEqual(object value)
    {
        var number = Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);

        return number == decimal.Truncate(number) ? number + 0.5m : number;
    }

    /// <summary>
    /// 比べる値を DB が受け取った形へ変えると、同じシードへ当てた C# の答えが変わるか（変えると送れない値・DB が読めない値は例外＝変わる）
    /// </summary>
    private static bool Diverges(
        TranslatorParityBinding row,
        Func<object, object>? single,
        Func<object, object>? element
    )
    {
        try
        {
            return DivergesFrom(row, row.PredicateWith(single, element));
        }
        catch (Exception e) when (e is OverflowException or FormatException)
        {
            return true;
        }
    }

    /// <summary>行の述語と、変えた述語 <paramref name="changed"/> の答え（同じシードへ当てた C# の答え）が違うか</summary>
    private static bool DivergesFrom(TranslatorParityBinding row, LambdaExpression changed) =>
        AnswerOf(row, row.Predicate) != AnswerOf(row, changed);

    /// <summary>
    /// 行の経路の答えを、シード（実装先から読み戻す前の値）へ述語を当てて作る（シードは述語の引数の型の表のもの＝値オブジェクトの列を
    /// 組み替えた述語は値オブジェクトでない probes のシード）
    /// </summary>
    private static string AnswerOf(TranslatorParityBinding row, LambdaExpression predicate)
    {
        var parameterType = predicate.Parameters[0].Type;
        var (seeds, key) = SeedsOf(
            parameterType == typeof(Vo.ProbeEntity) ? BindingEntity.ValueObjectProbe
            : parameterType == typeof(ProbeEntity) ? BindingEntity.Probe
            : row.Entity
        );
        var compiled = TranslatorParityBindingRows.ForCSharp(predicate).Compile();
        var hits = seeds.Where(seed => (bool)compiled.DynamicInvoke(seed)!).Select(key).ToList();

        return row.QueryPath == TranslatorParityBindingRows.ExecuteUpdate
            ? $"rows={hits.Count}"
            : BindingRunOutcome.Keys(hits);
    }

    private static (IReadOnlyList<object> Seeds, Func<object, long> Key) SeedsOf(
        BindingEntity entity
    ) =>
        entity switch
        {
            BindingEntity.Probe => (
                [.. TranslatorParityRuntimeTestsBase.SeedProbes()],
                seed => ((ProbeEntity)seed).ProbeId
            ),
            BindingEntity.SmallChild => (
                [.. TranslatorParityRuntimeTestsBase.CrossTypeChildren()],
                seed => ((SmallChildEntity)seed).Id
            ),
            BindingEntity.ValueObjectProbe => (
                [.. TranslatorParityRuntimeTestsBase.SeedValueObjectProbes()],
                seed => ((Vo.ProbeEntity)seed).ProbeId.Value
            ),
            _ => (
                [.. TranslatorParityRuntimeTestsBase.WideBigParents()],
                seed => ((BigParentEntity)seed).Id
            ),
        };
}

/// <summary>SQL Server の datetime・smalldatetime が値を受け取った形（docs の datetime・smalldatetime の段落の写し）</summary>
internal static class SqlServerDateTimes
{
    private static readonly DateTime DateTimeMin = new(1753, 1, 1);
    private static readonly DateTime DateTimeMax = new(9999, 12, 31, 23, 59, 59, 997);
    private static readonly DateTime SmallDateTimeMin = new(1900, 1, 1);
    private static readonly DateTime SmallDateTimeMax = new(2079, 6, 6, 23, 59, 0);

    /// <summary>
    /// datetime：1/300 秒の刻みへ丸め、読み戻す値（.000・.003・.007）で返す。丸めた値が範囲の外なら <see cref="OverflowException"/>
    /// </summary>
    public static DateTime ToDateTime(DateTime value)
    {
        var second = value.Ticks - value.Ticks % TimeSpan.TicksPerSecond;
        var units = (long)
            Math.Round(
                value.Ticks % TimeSpan.TicksPerSecond * 300m / TimeSpan.TicksPerSecond,
                MidpointRounding.AwayFromZero
            );
        var milliseconds = (long)Math.Round(units * 1000m / 300m, MidpointRounding.AwayFromZero);
        var rounded = second + milliseconds * TimeSpan.TicksPerMillisecond;

        return rounded < DateTimeMin.Ticks || rounded > DateTimeMax.Ticks
            ? throw new OverflowException($"{value:o} は datetime の範囲の外")
            : new DateTime(rounded, value.Kind);
    }

    /// <summary>
    /// smalldatetime：29.998 秒以下は切り下げ、29.999 秒以上は切り上げて分へ丸める。丸めた値が範囲の外なら <see cref="OverflowException"/>
    /// </summary>
    public static DateTime ToSmallDateTime(DateTime value)
    {
        var minute = value.Ticks - value.Ticks % TimeSpan.TicksPerMinute;
        var rest = value.Ticks % TimeSpan.TicksPerMinute;
        var rounded =
            rest >= 29_999 * TimeSpan.TicksPerMillisecond
                ? minute + TimeSpan.TicksPerMinute
                : minute;

        return rounded < SmallDateTimeMin.Ticks || rounded > SmallDateTimeMax.Ticks
            ? throw new OverflowException($"{value:o} は smalldatetime の範囲の外")
            : new DateTime(rounded, value.Kind);
    }
}
