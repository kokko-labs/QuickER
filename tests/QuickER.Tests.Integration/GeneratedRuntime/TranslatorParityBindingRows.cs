using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>値の束縛の生成の表の行が比べる表（QuickER 版のフィクスチャのエンティティ）</summary>
public enum BindingEntity
{
    /// <summary>probes（日時の 4 つの列と decimal の列 amount・浮動小数点の列 ratio・money の列 price・bit の列 flag）</summary>
    Probe,

    /// <summary>small_child（NULL 許容の int の列 big_parent_id）</summary>
    SmallChild,

    /// <summary>big_parent（bigint の主キー id）</summary>
    BigParent,

    /// <summary>
    /// probes を値オブジェクトのフィクスチャ（<c>TranslatorParityVoFixture</c>）のエンティティで読む（列の側の形 value-object。DB の表は
    /// <see cref="Probe"/> と同じで、同じシードの行を値オブジェクトの列として読む）
    /// </summary>
    ValueObjectProbe,
}

/// <summary>既知の失敗の写しが、直す前の製品の振る舞いを C# で評価するために組み替える述語の形</summary>
public enum BindingVariant
{
    /// <summary>組み替えない</summary>
    None,

    /// <summary>既定でない比較器を渡した HashSet（値の形 comparer-set）を、比較器を渡さない HashSet にする（比較器を見ずに IN にした形）</summary>
    WithoutComparer,

    /// <summary>
    /// 要素の静的な型が object の並び（値の形 boxed）を、要素を比べる型へそろえた型つきの並びにする（実行時の型を見ずに値で比べた形）
    /// </summary>
    Unboxed,

    /// <summary>
    /// 要素の静的な型が object の並び（値の形 boxed）を、要素を比べる列の側の式（外した変換を除いた形）の型へ変換した（<c>Convert.ChangeType</c>＝
    /// 整数へは四捨五入〔偶数へ〕・入らなければ <see cref="OverflowException"/>）型つきの並びにする（EF Core が並びのパラメータを列の型で書く形の写し）
    /// </summary>
    UnboxedToColumn,

    /// <summary>
    /// <see cref="UnboxedToColumn"/> と同じだが、整数の型へは小数部を 0 の向きへ切り捨てて変換する（PostgreSQL の EF Core 版で、Npgsql が object の
    /// 要素を整数の配列のパラメータへ書く形の写し。入らなければ <see cref="OverflowException"/>）
    /// </summary>
    UnboxedToColumnTruncating,

    /// <summary>
    /// <see cref="UnboxedToColumn"/> と同じだが、要素は外す前の列の側の変換の型へ変換する（MySQL の EF Core 版が変換の型のパラメータに書く形の写し）
    /// </summary>
    UnboxedToCastType,

    /// <summary>
    /// 要素の静的な型が object の並び（値の形 boxed）を、要素ごとに列と要素を double で比べた等値の OR にする（SQLite の数の比べ方の写し。ulong の
    /// 要素は EF Core の SQLite プロバイダが long へ写して送るので、long として読む）
    /// </summary>
    UnboxedAsDouble,

    /// <summary>
    /// <see cref="Unboxed"/> と同じだが、整数の値の decimal の要素はどの行とも等しくない値へずらす（EF Core の SQLite プロバイダが、decimal へ
    /// 広げて object へ箱に入れた整数の列と decimal の要素を文字列で比べる形の写し。Query() の条件の整数と decimal の等値の書き換えは箱に入れた
    /// 列を読まない）
    /// </summary>
    UnboxedDecimalAsText,
}

/// <summary>一部の実装先の派生だけが流さない組（値の束縛の生成の表の行を作ったまま、その実装先の派生の Theory から外す）</summary>
/// <param name="DeclarationId">対になる作らない形の宣言の Id</param>
/// <param name="Targets">流さない実装先</param>
/// <param name="Applies">行の水準がこの組か</param>
public sealed record TranslatorParityBindingTargetExclusion(
    string DeclarationId,
    IReadOnlyList<RuntimeTarget> Targets,
    Func<IReadOnlyDictionary<string, string>, bool> Applies
);

/// <summary>値の束縛の生成の表の 1 行の入力（因子の水準の割り当てと、そこから組む述語）</summary>
/// <param name="Levels">因子 → 水準（全因子）</param>
public sealed record TranslatorParityBinding(IReadOnlyDictionary<string, string> Levels)
{
    /// <summary>列の型の水準</summary>
    public string ColumnType => Levels[TranslatorParityBindingRows.ColumnType];

    /// <summary>クエリの経路の水準</summary>
    public string QueryPath => Levels[TranslatorParityBindingRows.QueryPath];

    /// <summary>比べる表</summary>
    public BindingEntity Entity =>
        TranslatorParityBindingRows.EntityOf(
            ColumnType,
            Levels[TranslatorParityBindingRows.ColumnShape]
        );

    /// <summary>QuickER 版のフィクスチャのエンティティの型（列の側の形 value-object は値オブジェクトのフィクスチャのエンティティ）</summary>
    public Type EntityType =>
        Entity switch
        {
            BindingEntity.Probe => typeof(ProbeEntity),
            BindingEntity.SmallChild => typeof(SmallChildEntity),
            BindingEntity.ValueObjectProbe => typeof(Vo.ProbeEntity),
            _ => typeof(BigParentEntity),
        };

    /// <summary>述語（QuickER 版のフィクスチャのエンティティの型の上。EF Core 版は付け替えて使う）</summary>
    public LambdaExpression Predicate =>
        TranslatorParityBindingRows.BuildPredicate(this, null, null);

    /// <summary>
    /// 比べる値を変えた述語（既知の割り切りの写し〔docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」〕が、DB が値を受け取った形を C# で評価するのに使う）
    /// </summary>
    /// <param name="single">単一の値の変え方（null なら変えない）</param>
    /// <param name="element">リスト・配列の要素の変え方（null なら変えない）</param>
    public LambdaExpression PredicateWith(
        Func<object, object>? single,
        Func<object, object>? element
    ) => TranslatorParityBindingRows.BuildPredicate(this, single, element);

    /// <summary>
    /// 値を変える明示の変換を外した述語（列の側は変換しない列と、値の側は変換する前の値と比べる。実装先が変換を外して比べた形を C# で評価する）
    /// </summary>
    /// <param name="drop">外す側</param>
    public LambdaExpression PredicateWithout(NarrowingDrop drop) =>
        TranslatorParityBindingRows.BuildPredicate(this, null, null, drop);

    /// <summary>直す前の製品の振る舞いを写すために組み替えた述語（<see cref="BindingVariant"/>）</summary>
    /// <param name="variant">組み替え方</param>
    public LambdaExpression PredicateAs(BindingVariant variant) =>
        TranslatorParityBindingRows.BuildPredicate(this, null, null, NarrowingDrop.None, variant);

    /// <summary>比べる型（列と値を C# の 2 項の昇格でそろえた型。Nullable を外した型）</summary>
    public Type ComparedType => TranslatorParityBindingRows.ComparedTypeOf(this);
}

/// <summary>述語から外す値を変える明示の変換の側（既知の失敗の写しが、変換を外した形の C# の答えを作るのに使う）</summary>
[Flags]
public enum NarrowingDrop
{
    /// <summary>外さない</summary>
    None = 0,

    /// <summary>列の側の変換を外す</summary>
    Column = 1,

    /// <summary>値の側の変換を外す（変換する前の double の値と比べる）</summary>
    Value = 2,

    /// <summary>両方を外す</summary>
    Both = Column | Value,
}

/// <summary>述語の値の側に置く「捕捉した変数」（C# のコンパイラがクロージャのフィールドとして書く形）</summary>
/// <typeparam name="T">値の型</typeparam>
/// <param name="value">値</param>
public sealed class TranslatorParityBindingBox<T>(T value)
{
    /// <summary>値（式の木では定数のフィールドの参照）</summary>
    public readonly T Value = value;
}

/// <summary>両端の値だけを列挙し、自前の <c>Contains</c> は間の値にも真を返す、利用者の範囲の型（序数で比べる文字列の値オブジェクト）</summary>
/// <typeparam name="T">値オブジェクトの型</typeparam>
/// <param name="first">始まり</param>
/// <param name="last">終わり</param>
public sealed class TranslatorParityBindingRange<T>(T first, T last) : IEnumerable<T>
{
    /// <summary>範囲の中の値か</summary>
    /// <param name="item">値</param>
    public bool Contains(T item) =>
        TextOf(item) is { } text
        && string.CompareOrdinal(TextOf(first), text) <= 0
        && string.CompareOrdinal(text, TextOf(last)) <= 0;

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator()
    {
        yield return first;
        yield return last;
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
        GetEnumerator();

    private static string? TextOf(T item) =>
        TranslatorParityValueObjectRetarget.TryUnderlying(item, out var text)
            ? (string?)text
            : null;
}

/// <summary>述語の値の側に置く「メソッド呼び出し」（行に依らない呼び出し。式の木の評価を通る）</summary>
public static class TranslatorParityBindingValues
{
    /// <summary>受け取った値をそのまま返す（DateTime.UtcNow のような呼び出しの代わりに、決まった値を返す）</summary>
    /// <typeparam name="T">値の型</typeparam>
    /// <param name="value">値</param>
    public static T Same<T>(T value) => value;
}

/// <summary>
/// 値の形 comparer-set の HashSet に渡す既定でない比較器：値を鍵へ写して比べる（整数は 1 の位の絶対値・decimal と浮動小数点は整数部の 1 の位の
/// 絶対値・日時は日付・bool はどれも等しい・文字列は長さ・値オブジェクトは中の値の鍵。null は null とだけ等しい）
/// </summary>
/// <remarks>
/// C# の <c>HashSet&lt;T&gt;.Contains</c> はこの比較器で比べるので、シードの -1 の行は 1 の値と、200・300 の行は 100 の値と等しくなる。比較器を見ずに
/// IN にすると、値と同じ行だけに当たって答えが割れる。
/// </remarks>
/// <typeparam name="T">要素の型</typeparam>
public sealed class TranslatorParityBindingComparer<T> : IEqualityComparer<T>
{
    /// <inheritdoc/>
    public bool Equals(T? x, T? y) => object.Equals(KeyOf(x), KeyOf(y));

    /// <inheritdoc/>
    public int GetHashCode(T obj) => KeyOf(obj)?.GetHashCode() ?? 0;

    /// <summary>値の鍵</summary>
    private static object? KeyOf(object? value) =>
        value switch
        {
            null => null,
            Vo.IValueObjectCore valueObject => KeyOf(valueObject.UnderlyingValue),
            // EF Core 版の値オブジェクトの生成物の型（別の名前空間の IValueObjectCore）も中の値の鍵
            _ when TranslatorParityValueObjectRetarget.TryUnderlying(value, out var underlying) =>
                KeyOf(underlying),
            long number => Math.Abs(number % 10),
            int number => (long)Math.Abs(number % 10),
            uint number => (long)(number % 10),
            ulong number => (long)(number % 10),
            decimal number => (long)Math.Abs(decimal.Truncate(number) % 10m),
            double number => (long)Math.Abs(Math.Truncate(number) % 10d),
            DateTime day => day.Date,
            bool => true,
            string text => (long)text.Length,
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
        };
}

/// <summary>
/// 値の束縛の生成の表：列の型 × 列の側の形 × 比べ方 × 値の数 × 値のプール × Kind × 値の形 × クエリの経路を、網羅の配列（種は固定）と
/// 必ず含む行で組み、述語の表の基底 2 つ（QuickER 版・インメモリと EF Core 版）が C# の評価と照らす
/// </summary>
/// <remarks>
/// <para>
/// 因子は分岐の軸の台帳の値の束縛の標準の軸（<c>BranchAxisLedgerEntries.Areas</c> の value-binding）と 1:1。行の Id は水準の名前から作る
/// （<c>vb-{列の型}-{列の側}-{比べ方}-{値の数}-{値のプール}-{Kind}-{値の形}-{経路}</c>）。値のプールの水準の名前は値のプール
/// （tests/QuickER.Tests/TestSupport/ValuePools）の値の名前そのもの。図・フィクスチャは変えず、述語の表の図の既存の列を使う。
/// </para>
/// <para>
/// 比べる値と列の型が違うときは C# の 2 項の昇格の写しで片側を変換する（int と decimal の値なら列を decimal へ・long の列と decimal の値なら
/// 列を decimal へ・decimal の列と整数の値なら値を decimal へ）。水準「素の列」はこの暗黙の変換を含み、列の側の明示の変換は水準
/// 「値を保つ変換」だけが足す。
/// </para>
/// <para>
/// 区切り a のフェーズ 2 で足した水準（Kind の Utc・Local、日付部品、値を変える明示の変換〔列の側・値の側〕、ラムダを含む値の式、
/// 比べ方の &lt;=・&gt;、値のプールの整数の値の decimal と縮める変換の元の値）と指摘のセルの必ず含む行は、分岐の軸の台帳の項目の札
/// （<c>RowTag.Ledger</c>）を持つ。作らない形は <c>TranslatorParityBindingRowsNotGenerated</c> に宣言する。
/// </para>
/// </remarks>
public static class TranslatorParityBindingRows
{
    /// <summary>行の Id の接頭辞</summary>
    public const string IdPrefix = "vb-";

    /// <summary>台帳の部分の名前</summary>
    public const string Part = "TranslatorParityBindings";

    /// <summary>因子：列の型</summary>
    public const string ColumnType = "ColumnType";

    /// <summary>因子：列の側の形</summary>
    public const string ColumnShape = "ColumnShape";

    /// <summary>因子：比べ方</summary>
    public const string Comparison = "Comparison";

    /// <summary>因子：値の数</summary>
    public const string ValueCount = "ValueCount";

    /// <summary>因子：値のプール</summary>
    public const string ValuePool = "ValuePool";

    /// <summary>因子：比べる値の DateTimeKind</summary>
    public const string DateTimeKind = "DateTimeKind";

    /// <summary>因子：値の側の式の形</summary>
    public const string ValueShape = "ValueShape";

    /// <summary>因子：クエリの経路</summary>
    public const string QueryPath = "QueryPath";

    // ---- 水準 ----

    /// <summary>列の型：date（probes.day）</summary>
    public const string Date = "date";

    /// <summary>列の型：datetime2（probes.at）</summary>
    public const string DateTime2 = "datetime2";

    /// <summary>列の型：datetime（probes.legacy_at）</summary>
    public const string LegacyDateTime = "datetime";

    /// <summary>列の型：smalldatetime（probes.small_at）</summary>
    public const string SmallDateTime = "smalldatetime";

    /// <summary>列の型：int（small_child.big_parent_id・NULL 許容）</summary>
    public const string Int = "int";

    /// <summary>列の型：bigint（big_parent.id）</summary>
    public const string BigInt = "bigint";

    /// <summary>列の型：decimal(10,2)（probes.amount・NULL 許容）</summary>
    public const string Decimal = "decimal";

    /// <summary>列の型：NULL 許容の bit（probes.flag・bool?）</summary>
    public const string Bit = "bit";

    /// <summary>列の型：NULL 許容の float（probes.ratio・double?）</summary>
    public const string Float = "float";

    /// <summary>列の型：NULL 許容の money（probes.price・decimal?。SQL Server の money は小数 4 桁）</summary>
    public const string Money = "money";

    /// <summary>列の型：NULL 許容の Unicode でない varchar(20)（probes.ansi・string）</summary>
    public const string Ansi = "ansi";

    /// <summary>
    /// 列の側の形：値オブジェクトの列（値オブジェクトのフィクスチャのエンティティの同じ列。<c>x.Ratio &lt; RatioValue.Create(v)</c> など）
    /// </summary>
    public const string ValueObjectShape = "value-object";

    /// <summary>
    /// 列の側の形：値オブジェクトの列の中の値（値オブジェクトのフィクスチャのエンティティの同じ列の <c>.Value</c> を素の値と比べる。
    /// <c>x.Amount != null &amp;&amp; x.Amount.Value == v</c> など。NULL の行は <c>!= null</c> で外す）
    /// </summary>
    public const string ValueObjectValueShape = "value-object-value";

    /// <summary>比べ方：型つきの Equals（<c>x.Col.Equals(v)</c>。値は比べる型へそろえる。NULL 許容の列は <c>.Value</c> 越しで NULL の行を外す）</summary>
    public const string EqualsMethod = "equals-method";

    /// <summary>比べ方：Equals(object)（<c>x.Col.Equals((object)v)</c>。値は値のプールの実行時の型のまま箱に入れる）</summary>
    public const string EqualsObject = "equals-object";

    /// <summary>値の形：捕捉した HashSet に既定でない比較器（<see cref="TranslatorParityBindingComparer{T}"/>）を渡したものの Contains（List の IN とだけ組む）</summary>
    public const string ComparerSet = "comparer-set";

    /// <summary>
    /// 値の形：要素の静的な型が object の並び（配列・<c>List&lt;object&gt;</c>）の Contains。要素は値のプールの値と、2 つ目の値を違う実行時の型にした値
    /// （int の列に long など）
    /// </summary>
    public const string Boxed = "boxed";

    /// <summary>
    /// 列の側の形：符号だけの変換で uint へ（32 ビットの int の列の <c>(uint)x</c>。C# は負の値を 2^32 足して折り返す＝翻訳器は CASE で書く腕）
    /// </summary>
    public const string UIntCast = "uint-cast";

    /// <summary>
    /// 列の側の形：符号だけの変換で ulong へ（int・bigint の列の <c>(ulong)x</c>。C# は負の値を 64 ビットへ符号拡張して折り返す＝QuickER 版の
    /// 翻訳器は断る腕）
    /// </summary>
    public const string ULongCast = "ulong-cast";

    /// <summary>列の側の形：素の列</summary>
    public const string Plain = "plain";

    /// <summary>列の側の形：値を保つ変換（int → long・bigint → decimal）</summary>
    public const string PreservingConversion = "preserving-conversion";

    /// <summary>列の側の形：日付部品（日時の列の <c>.Value.Date</c>。NULL の行は <c>!= null</c> で外す）</summary>
    public const string DatePart = "date-part";

    /// <summary>
    /// 列の側の形・値の形：値を変える明示の変換（列の側は int → byte・bigint → short・decimal → int、値の側は double の値を
    /// int の列と decimal の列なら int・bigint の列なら long へ）
    /// </summary>
    public const string NarrowingCast = "narrowing-cast";

    /// <summary>比べ方：&lt;=</summary>
    public const string LessOrEqual = "less-or-equal";

    /// <summary>比べ方：&gt;</summary>
    public const string Greater = "greater";

    /// <summary>値の数：単一の値</summary>
    public const string Single = "single";

    /// <summary>値の数：List の IN</summary>
    public const string List = "list";

    /// <summary>値の数：配列の IN（Enumerable.Contains）</summary>
    public const string Array = "array";

    /// <summary>Kind：Unspecified</summary>
    public const string Unspecified = "unspecified";

    /// <summary>Kind：Utc</summary>
    public const string Utc = "utc";

    /// <summary>Kind：Local</summary>
    public const string Local = "local";

    /// <summary>Kind：日時でない値</summary>
    public const string NoKind = "none";

    /// <summary>値の形：捕捉した変数</summary>
    public const string Captured = "captured";

    /// <summary>値の形：定数</summary>
    public const string Constant = "constant";

    /// <summary>値の形：メソッド呼び出し</summary>
    public const string MethodCall = "method-call";

    /// <summary>
    /// 値の形：ラムダを含む式（単一の値は捕捉したリストの <c>Max(p =&gt; p)</c>、リスト・配列は捕捉したものの
    /// <c>Select(p =&gt; p).ToList()</c>・<c>ToArray()</c>。どれも行に依らない）
    /// </summary>
    public const string Lambda = "lambda";

    /// <summary>値の形：値の側の暗黙の変換（捕捉した char の変数を整数の列と比べる＝C# は char を int・long へ広げる）</summary>
    public const string ImplicitChar = "implicit-char";

    /// <summary>値の形：捕捉した <c>ImmutableArray&lt;T&gt;</c>（値型のコレクション）のインスタンスの <c>Contains</c>（List の IN とだけ組む）</summary>
    public const string ImmutableArrayShape = "immutable-array";

    /// <summary>
    /// 値の形：1 本のパラメータで送る値の並び（<c>EF.Parameter(list).Contains(x.Col)</c>。SQL Server は OPENJSON の JSON・SQLite は json_each。
    /// EF Core 版の 5 方言だけが流す）
    /// </summary>
    public const string JsonCollection = "json-collection";

    /// <summary>
    /// 値の形：<see cref="JsonCollection"/> の並びの後ろに null の要素を 1 つ足したもの（<c>[値, 次の値, null]</c>。EF Core 版の 5 方言だけが流す。
    /// 比べる型が null を持てる組だけ）
    /// </summary>
    public const string JsonCollectionNull = "json-collection-null";

    /// <summary>値の形が 1 本のパラメータで送る値の並び（null の要素を含む形を含む）か</summary>
    /// <param name="valueShape">値の形の水準</param>
    internal static bool IsJsonCollectionShape(string? valueShape) =>
        valueShape is JsonCollection or JsonCollectionNull;

    /// <summary>経路：Query()</summary>
    public const string Query = "query";

    /// <summary>経路：Query().ExecuteDeleteAsync（cascadeDelete なし）</summary>
    public const string ExecuteDelete = "execute-delete";

    /// <summary>経路：QuickErDbContext の ExecuteUpdate（SET は列を自分自身へ代入して値を変えず、WHERE だけを比べる。EF Core 版だけ）</summary>
    public const string ExecuteUpdate = "execute-update";

    /// <summary>比べ方の水準（演算子の水準は単一の値と、IN・NOT IN はリスト・配列と組む）</summary>
    private static readonly string[] Comparisons =
    [
        "equal",
        "not-equal",
        "less",
        "greater-or-equal",
        "in",
        "not-in",
    ];

    /// <summary>台帳の項目の札（区切り a のフェーズ 2・4 で足した水準と必ず含む行。低の指摘は答えだけの項目）</summary>
    private static RowTag Ledger(string itemId) => RowTag.Ledger(itemId);

    /// <summary>数値の値のプールのうち、値を変える明示の変換の元の値（縮める変換の形とだけ組む）</summary>
    private static bool IsNarrowingPool(string pool) => NarrowingPool.Names.Contains(pool);

    /// <summary>網羅の配列の種</summary>
    private const int ArraySeed = 20261127;

    /// <summary>日時の列の型</summary>
    private static readonly string[] DateTimeColumns =
    [
        Date,
        DateTime2,
        LegacyDateTime,
        SmallDateTime,
    ];

    /// <summary>数値の列の型</summary>
    private static readonly string[] NumericColumns = [Int, BigInt, Decimal];

    /// <summary>数値の値のプールの名前（整数の値・小数の値・列の型の外の値）</summary>
    private static readonly string[] NumericPools =
    [
        DecimalPool.Integral,
        DecimalPool.Fraction,
        DecimalPool.BeyondColumnRange,
    ];

    /// <summary>値のプールの正本で足した値のプールの水準が対照にする既存の水準（同じ製品の腕を通す前からある水準）</summary>
    private static string CanonControlOf(string pool) =>
        $"{ValuePool}="
        + pool switch
        {
            DateTimePool.SmallRangeFirst or DateTimePool.SmallBeforeFirst =>
                DateTimePool.BeforeSqlDateTimeMin,
            DateTimePool.SmallRangeLast or DateTimePool.SmallPastLast =>
                DateTimePool.PastSqlDateTimeMax,
            DateTimePool.LegacyReadBackFirst
            or DateTimePool.LegacyWindowAfterReadBack
            or DateTimePool.LegacyWindowBeforeReadBack
            or DateTimePool.LegacyOffGridLowBand
            or DateTimePool.LegacyOffGridHighBand
            or DateTimePool.SmallRoundsDown
            or DateTimePool.SmallRoundsUp => DateTimePool.BetweenLegacyReadBacks,
            DecimalPool.Zero
            or DecimalPool.Negative
            or DecimalPool.SmallestUnit
            or DecimalPool.BeyondPrecision
            or DecimalPool.FractionBelowOne
            or DecimalPool.BeyondDoubleFraction
            or DecimalPool.NearLongMaxFraction => DecimalPool.Fraction,
            IntegerPool.TypeMin
            or IntegerPool.BelowTypeMin
            or IntegerPool.SignBoundary
            or IntegerPool.UnsignedMax => IntegerPool.BeyondColumnRange,
            _ => throw new ArgumentOutOfRangeException(
                nameof(pool),
                pool,
                "値のプールの正本の水準でない"
            ),
        };

    /// <summary>値のプールの正本の決定の名前（札の理由に書く）</summary>
    private const string CanonDecision = "value-pool-canon-phase3-decisions";

    /// <summary>値のプールの正本で足した水準の札（既存の水準の対照。理由はどの製品の腕を通すか）</summary>
    private static RowTag Canon(string controlOf, string reason) =>
        RowTag.Control(controlOf, $"値のプールの正本（決定 {CanonDecision}）：{reason}");

    /// <summary>述語の表から移した必ず含む行の札（改名。Id は述語の表の行の Id のまま）</summary>
    private static RowTag MovedFromPredicates(string reason) =>
        RowTag.Reason(
            RowTagKind.Rename,
            $"値のプールの正本（決定 {CanonDecision}）：述語の表（TranslatorParityPredicateRows）の同じ Id の行から移した（値のプールの正本）。{reason}"
        );

    /// <summary>値のプールの正本で足した値のプールの水準と、通す製品の腕（札の理由）</summary>
    private static readonly IReadOnlyDictionary<string, string> CanonPoolReasons = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        [DateTimePool.LegacyReadBackFirst] =
            "datetime が読み戻す値 .003。FitsDateTime の刻みの腕（ミリ秒の 1 の位が 3）が真で、列の型のまま束縛する",
        [DateTimePool.LegacyWindowAfterReadBack] =
            "読み戻す値 .003 と刻み .0033333 の間の窓。FitsDateTime が偽で BetweenDateTimeReadBacks が読み戻す値の間へ置き直す腕（互換レベル 130 以上の比べ方）",
        [DateTimePool.LegacyWindowBeforeReadBack] =
            "刻み .0066667 と読み戻す値 .007 の間の窓。BetweenDateTimeReadBacks の置き直しの腕",
        [DateTimePool.LegacyOffGridLowBand] =
            "ミリ秒の 1 の位が 0〜2 の刻みの外の値。BetweenDateTimeReadBacks が直前の読み戻す値を .000 から取る帯",
        [DateTimePool.LegacyOffGridHighBand] =
            "ミリ秒の 1 の位が 7〜9 の刻みの外の値。BetweenDateTimeReadBacks が直前の読み戻す値を .007 から取る帯",
        [DateTimePool.SmallRoundsDown] =
            "smalldatetime が切り下げる 29.998 秒。FitsSmallDateTime の分ちょうどの腕が偽で datetime2 で束縛する",
        [DateTimePool.SmallRoundsUp] =
            "smalldatetime が切り上げる 29.999 秒。FitsSmallDateTime の分ちょうどの腕が偽で datetime2 で束縛する",
        [DateTimePool.SmallRangeFirst] =
            "smalldatetime の範囲の最初の値ちょうど。FitsSmallDateTime の範囲の下限の比較（>=）が真で列の型のまま束縛する",
        [DateTimePool.SmallRangeLast] =
            "smalldatetime の範囲の最後の値ちょうど。FitsSmallDateTime の範囲の上限の比較（<=）が真で列の型のまま束縛する",
        [DateTimePool.SmallPastLast] =
            "smalldatetime の範囲の最後の値 +30 秒（分へ丸めると範囲の外へあふれる）。FitsSmallDateTime の範囲の上限の比較が偽で datetime2 で束縛する",
        [DateTimePool.SmallBeforeFirst] =
            "smalldatetime の範囲の最初の値 -1 秒（分へ丸めると範囲の最初の値になる）。FitsSmallDateTime の範囲の下限の比較が偽で datetime2 で束縛する",
        [DecimalPool.FractionBelowOne] =
            "1 未満の小数 0.999（整数へ丸めると 1 になる）。IsIntegralWithin・FitsDecimal の整数部 0 の腕と、SQLite の整数の列と decimal の比較の小数の腕",
        [DecimalPool.BeyondDoubleFraction] =
            "2^53 を超える整数の間の小数（bigint の列の 10^16 の行の隣）。SQLite の整数の列と decimal の比較で、REAL へ丸めずに C# の答えへ畳む小数の腕",
        [DecimalPool.NearLongMaxFraction] =
            "long の上限の近くの小数（REAL へ丸めると 2^63）。SQLite の整数の列と decimal の比較で、大小を floor・ceil の整数で比べる腕",
        [IntegerPool.UnsignedMax] =
            "符号なしの型の最大（-1 を折り返した値）。列の側の符号だけの変換が -1 の行を折り返したときだけ等しくなる値",
        [DecimalPool.Zero] =
            "0。FitsDecimal の整数部の桁の数え方の 0 の腕（integral == 0m）と、整数の列の IsIntegralWithin",
        [DecimalPool.Negative] =
            "当たる値の符号を変えた負の値。FitsDecimal の Math.Abs の腕と、整数の列の IsIntegralWithin の下限の側",
        [DecimalPool.SmallestUnit] =
            "decimal(10,2) のスケールちょうどの最小の単位 0.01。FitsDecimal の整数部 0 の腕と、小数の桁がスケールに等しい境目",
        [DecimalPool.BeyondPrecision] =
            "decimal(10,2) の精度の外（整数部 9 桁）。FitsDecimal の整数部の桁の比較が偽で、値の型で束縛する",
        [IntegerPool.TypeMin] =
            "整数の列の型の最小。IsIntegralWithin の下限の比較（number >= min）が真で列の型のまま束縛する",
        [IntegerPool.BelowTypeMin] =
            "整数の列の型の最小の 1 つ下（int の列は long の値・bigint の列は decimal の値）。IsIntegralWithin の下限の比較が偽で値の型で束縛する",
        [IntegerPool.SignBoundary] =
            "符号だけの変換の境目（uint の 2147483648・ulong の 2^63）。列の側の符号だけの変換が負の値を折り返したときだけ当たる値",
    };

    /// <summary>値のプールの正本で足した数値の値のプールの名前（宣言の順）</summary>
    private static readonly string[] CanonNumericPools =
    [
        DecimalPool.Zero,
        DecimalPool.Negative,
        DecimalPool.SmallestUnit,
        DecimalPool.BeyondPrecision,
        DecimalPool.FractionBelowOne,
        DecimalPool.BeyondDoubleFraction,
        DecimalPool.NearLongMaxFraction,
        IntegerPool.TypeMin,
        IntegerPool.BelowTypeMin,
        IntegerPool.SignBoundary,
        IntegerPool.UnsignedMax,
    ];

    /// <summary>decimal(10,2) の列（probes.amount）の精度とスケール（図の宣言）</summary>
    private const int AmountPrecision = 10;

    private const int AmountScale = 2;

    /// <summary>列の側の形が符号だけの変換か</summary>
    private static bool IsSignCast(string? shape) => shape is UIntCast or ULongCast;

    /// <summary>列の側の形が符号だけの変換か（既知の失敗の規則が使う）</summary>
    /// <param name="shape">列の側の形の水準</param>
    internal static bool IsSignCastShape(string? shape) => IsSignCast(shape);

    /// <summary>符号だけの変換の変換先の型</summary>
    private static Type SignCastTargetOf(string shape) =>
        shape == UIntCast ? typeof(uint) : typeof(ulong);

    /// <summary>整数の列（int・bigint）</summary>
    private static bool IsIntegerColumn(string? column) => column is Int or BigInt;

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    ColumnType,
                    [
                        .. DateTimeColumns.Concat(NumericColumns).Select(name => new Level(name)),
                        new Level(Bit) { Tag = Ledger("xt5") },
                        new Level(Float) { Tag = Ledger("old-758cbbf") },
                        new Level(Money) { Tag = Ledger("fix-ct") },
                        new Level(Ansi) { Tag = Ledger("m6-json-collection") },
                    ],
                    "比べる列の型（述語の表の図の列。ansi は Unicode でない文字列の列）"
                ),
                new Factor(
                    ColumnShape,
                    [
                        new Level(Plain),
                        new Level(PreservingConversion),
                        new Level(DatePart) { Tag = Ledger("xb1") },
                        new Level(NarrowingCast) { Tag = Ledger("xt4") },
                        new Level(UIntCast)
                        {
                            Tag = Canon(
                                $"{ColumnShape}={NarrowingCast}",
                                "列の側の符号だけの変換 (uint)。ColumnConversionsSql が SignWrapModulus の 2^32 で CASE の折り返しを書く腕（区切り a の XT4 の直し）"
                            ),
                        },
                        new Level(ULongCast)
                        {
                            Tag = Canon(
                                $"{ColumnShape}={NarrowingCast}",
                                "列の側の符号だけの変換 (ulong)。ChangesColumnValue が符号つきから ulong への変換を断る腕（折り返した値が bigint に入らない）"
                            ),
                        },
                        new Level(ValueObjectShape) { Tag = Ledger("4xt2") },
                        new Level(ValueObjectValueShape) { Tag = Ledger("ha4") },
                    ],
                    "列の側の式の形（素の列・値を保つ明示の変換・日付部品・値を変える明示の変換・符号だけの変換・値オブジェクトの列・値オブジェクトの列の中の値）"
                ),
                new Factor(
                    Comparison,
                    [
                        .. Comparisons.Select(name => new Level(name)),
                        new Level(LessOrEqual) { Tag = Ledger("xb1") },
                        new Level(Greater) { Tag = Ledger("xb1") },
                        new Level(EqualsMethod) { Tag = Ledger("4xt4") },
                        new Level(EqualsObject) { Tag = Ledger("4xt5") },
                    ],
                    "比べ方（等値・否定・順序の 4 つ・IN・NOT IN・型つきの Equals・Equals(object)）"
                ),
                new Factor(
                    ValueCount,
                    [new Level(Single), new Level(List), new Level(Array)],
                    "値の数（単一の値・List・配列）"
                ),
                new Factor(
                    ValuePool,
                    [
                        .. DateTimePool
                            .Names.Concat(NumericPools)
                            .Select(name =>
                                CanonPoolReasons.TryGetValue(name, out var reason)
                                    ? new Level(name) { Tag = Canon(CanonControlOf(name), reason) }
                                    : new Level(name)
                            ),
                        .. CanonNumericPools.Select(name => new Level(name)
                        {
                            Tag = Canon(CanonControlOf(name), CanonPoolReasons[name]),
                        }),
                        new Level(DecimalPool.IntegralDecimal) { Tag = Ledger("ha4") },
                        .. NarrowingPool.Names.Select(name => new Level(name)
                        {
                            Tag = Ledger("xt4"),
                        }),
                        .. BooleanPool.Names.Select(name => new Level(name)
                        {
                            Tag = Ledger("xt5"),
                        }),
                        new Level(NullPool.NullValueObject) { Tag = Ledger("4xt2") },
                        .. TextPool.Names.Select(name => new Level(name)
                        {
                            Tag = Ledger("m6-json-collection"),
                        }),
                    ],
                    "値のプールの値（tests/QuickER.Tests/TestSupport/ValuePools の名前）"
                ),
                new Factor(
                    DateTimeKind,
                    [
                        new Level(Unspecified),
                        new Level(Utc) { Tag = Ledger("ha1") },
                        new Level(Local) { Tag = Ledger("ha1") },
                        new Level(NoKind),
                    ],
                    "比べる値の DateTimeKind（日時でない値は none）"
                ),
                new Factor(
                    ValueShape,
                    [
                        new Level(Captured),
                        new Level(Constant),
                        new Level(MethodCall),
                        new Level(Lambda) { Tag = Ledger("ha4") },
                        new Level(NarrowingCast) { Tag = Ledger("xt4") },
                        new Level(ImplicitChar) { Tag = Ledger("xb3") },
                        new Level(ImmutableArrayShape) { Tag = Ledger("ha3") },
                        new Level(ComparerSet) { Tag = Ledger("4xt3") },
                        new Level(Boxed) { Tag = Ledger("4xt5") },
                        new Level(JsonCollection) { Tag = Ledger("m6-json-collection") },
                        new Level(JsonCollectionNull) { Tag = Ledger("m6-json-collection") },
                    ],
                    "値の側の式の形（捕捉した変数・定数・メソッド呼び出し・ラムダを含む式・値を変える明示の変換・char の暗黙の変換・ImmutableArray の Contains・既定でない比較器の HashSet・要素の型が object の並び・1 本のパラメータで送る値の並びと、その並びに null を足したもの）"
                ),
                new Factor(
                    QueryPath,
                    [new Level(Query), new Level(ExecuteDelete), new Level(ExecuteUpdate)],
                    "クエリの経路（Query・ExecuteDelete・EF Core 版の ExecuteUpdate の WHERE）"
                ),
            ],
            [
                new FactorGroup(ColumnType, ColumnShape, ValuePool),
                new FactorGroup(ColumnType, ValueCount, ValuePool),
                new FactorGroup(ColumnType, DateTimeKind, ValuePool),
                new FactorGroup(ColumnType, ValueShape, ValuePool),
            ],
            IsValid
        );

    /// <summary>
    /// 網羅の配列に必ず含める完全な行（3 回目の効果測定の指摘のセル＝分岐の軸の台帳の ha1・ha2・ha4・xb1・xt4 の再現の入力。どれも台帳の札を持つ）
    /// </summary>
    public static IReadOnlyList<RequiredRow> RequiredRows { get; } =
    [
        // HA1：PostgreSQL の EF Core 版で、date の列と Kind=Utc の時刻つきの値を比べると、インターセプターが timestamp で送り直し、Npgsql が断る
        Required(
            "ha1-date-less-utc-time-of-day",
            "ha1",
            Date,
            Plain,
            "less",
            Single,
            DateTimePool.TimeOfDay,
            Utc,
            Captured,
            Query
        ),
        Required(
            "ha1-date-equal-utc-time-of-day",
            "ha1",
            Date,
            Plain,
            "equal",
            Single,
            DateTimePool.TimeOfDay,
            Utc,
            Captured,
            Query
        ),
        // HA1 の隣（再現の入力でない）：順序の向き・値のプール・経路を変えても同じ腕で断る（網羅の配列は ha1 の水準と ExecuteDelete の組を持たない）
        Required(
            "ha1-date-greater-or-equal-utc-tick-before-midnight-execute-delete",
            "ha1",
            Date,
            Plain,
            "greater-or-equal",
            Single,
            DateTimePool.TickBeforeMidnight,
            Utc,
            Captured,
            ExecuteDelete
        ),
        // HA2：PostgreSQL の EF Core 版で、date の列への時刻つきの値のリストは配列のパラメータで送り直されず、時刻が落ちる
        Required(
            "ha2-date-in-list-time-of-day",
            "ha2",
            Date,
            Plain,
            "in",
            List,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Required(
            "ha2-date-not-in-list-time-of-day",
            "ha2",
            Date,
            Plain,
            "not-in",
            List,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        // HA4：SQLite の EF Core 版で、比べる値の式がラムダを含むと書き換えを飛ばし、整数の列と整数の値の decimal の IN を文字列で比べる
        Required(
            "ha4-int-in-decimal-lambda-list",
            "ha4",
            Int,
            Plain,
            "in",
            List,
            DecimalPool.IntegralDecimal,
            NoKind,
            Lambda,
            Query
        ),
        // HA4 の隣（再現の入力でない）：bigint の列と、ラムダを含む式で作った単一の値の等値（網羅の配列はラムダの値と整数の値の decimal の
        // 等値を、セルの IN のほかに持たない）
        Required(
            "ha4-bigint-equal-decimal-lambda-single",
            "ha4",
            BigInt,
            Plain,
            "equal",
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Lambda,
            Query
        ),
        // XB1：SQL Server の QuickER 版で、日付部品と比べる値が datetime で束縛され、1/300 秒へ丸められる（1753 年より前は例外）
        Required(
            "xb1-date-part-equal-tick-before-midnight",
            "xb1",
            DateTime2,
            DatePart,
            "equal",
            Single,
            DateTimePool.TickBeforeMidnight,
            Unspecified,
            Captured,
            Query
        ),
        Required(
            "xb1-date-part-less-or-equal-end-of-day",
            "xb1",
            DateTime2,
            DatePart,
            LessOrEqual,
            Single,
            DateTimePool.TickBeforeMidnight,
            Unspecified,
            Captured,
            Query
        ),
        Required(
            "xb1-date-part-greater-before-1753",
            "xb1",
            DateTime2,
            DatePart,
            Greater,
            Single,
            DateTimePool.BeforeSqlDateTimeMin,
            Unspecified,
            Captured,
            Query
        ),
        // XB1 の隣（再現の入力でない）：日付部品 × 値の数（単一・List・配列）× 値の形（捕捉・定数・メソッド呼び出し・ラムダ）の組を、QuickER 版が
        // 流す経路（Query・ExecuteDelete）にそろえる。網羅の配列が持たない組は配列 × メソッド呼び出しだけ（IN の日付部品は区切り a のフェーズ 3 で翻訳できるようにした）
        Required(
            "xb1-date-part-in-array-method-call",
            "xb1",
            DateTime2,
            DatePart,
            "in",
            Array,
            DateTimePool.TimeOfDay,
            Unspecified,
            MethodCall,
            Query
        ),
        // XT4：式の翻訳器が値を変える明示の変換を外す（値の側の (int)ratio・列の側の (short)x.Id）
        Required(
            "xt4-value-narrowing-cast-equal",
            "xt4",
            Int,
            Plain,
            "equal",
            Single,
            NarrowingPool.FractionCutByCast,
            NoKind,
            NarrowingCast,
            Query
        ),
        Required(
            "xt4-column-narrowing-cast-equal",
            "xt4",
            BigInt,
            NarrowingCast,
            "equal",
            Single,
            NarrowingPool.BeyondCastRange,
            NoKind,
            Captured,
            Query
        ),
        // XT4 の隣（再現の入力でない・今は緑）：IN の並び（List の初期化子・配列の初期化子）の要素に書いた値の側の変換は、並びの式ごと
        // 評価するので外さない。直すときに並びの中の変換を外す退行を見張る
        Required(
            "xt4-value-narrowing-cast-in-list",
            "xt4",
            Int,
            Plain,
            "in",
            List,
            NarrowingPool.FractionCutByCast,
            NoKind,
            NarrowingCast,
            Query
        ),
        // XT4 の隣：Equals のメソッドと Equals(object) の引数に書いた値の側の変換（台帳の xt4 が比べ方の水準 equals-method・equals-object を
        // 値の形 narrowing-cast と組んで入れる。網羅の配列はこの組を持たないことがある）
        Required(
            "xt4-value-narrowing-cast-equals-method",
            "xt4",
            Int,
            Plain,
            EqualsMethod,
            Single,
            NarrowingPool.FractionCutByCast,
            NoKind,
            NarrowingCast,
            Query
        ),
        Required(
            "xt4-value-narrowing-cast-equals-object",
            "xt4",
            Int,
            Plain,
            EqualsObject,
            Single,
            NarrowingPool.FractionCutByCast,
            NoKind,
            NarrowingCast,
            Query
        ),
        // ---- XT4 の列の側の符号だけの変換（述語の表から移した 6 行。Id は述語の表の行のまま・札は台帳の xt4 のまま。列は small_child の
        //      big_parent_id〔-1 の子の行を持つ〕と big_parent の id〔-1・long の下限の行を持つ〕。述語の表は probes の probe_id の int の下限の行
        //      で比べていた）----
        // int の列を uint へ変換した ==：負の値を折り返し、-1 の行が 4294967295 に一致する（述語の表は int の下限の行が 2147483648 に一致する形）
        Required(
            "int-column-sign-cast-equals-uint-beyond-int",
            "xt4",
            Int,
            UIntCast,
            "equal",
            Single,
            IntegerPool.UnsignedMax,
            NoKind,
            Constant,
            Query
        ),
        // int の列を uint へ変換した順序比較：負の値を int の上限より大きい値へ折り返して比べる（述語の表は > 2147483647u。境目の >= と同じ行）
        Required(
            "int-column-sign-cast-greater-uint-max-int",
            "xt4",
            Int,
            UIntCast,
            "greater-or-equal",
            Single,
            IntegerPool.SignBoundary,
            NoKind,
            Constant,
            Query
        ),
        // uint のリスト・配列と uint へ変換した int の列の IN：折り返した -1 の行に一致する
        Required(
            "in-uint-list-sign-cast-column",
            "xt4",
            Int,
            UIntCast,
            "in",
            List,
            IntegerPool.UnsignedMax,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "in-uint-array-sign-cast-column",
            "xt4",
            Int,
            UIntCast,
            "in",
            Array,
            IntegerPool.UnsignedMax,
            NoKind,
            Captured,
            Query
        ),
        // bigint・int の列を ulong へ変換した順序比較：負の値を 2^63 以上へ折り返して比べる（QuickER 版は断る）
        Required(
            "bigint-column-ulong-cast-greater",
            "xt4",
            BigInt,
            ULongCast,
            "greater-or-equal",
            Single,
            IntegerPool.SignBoundary,
            NoKind,
            Constant,
            Query
        ),
        Required(
            "int-column-ulong-cast-greater",
            "xt4",
            Int,
            ULongCast,
            "greater-or-equal",
            Single,
            IntegerPool.SignBoundary,
            NoKind,
            Constant,
            Query
        ),
        // ---- 述語の表から移した値の束縛の行（Id は述語の表の行のまま・札は改名）----
        Moved(
            "date-less-time-of-day",
            "date の列と時刻つきの DateTime の < は時刻を落とさずに比べる（述語の表の値は 12:00・プールの値は 10:00。どちらも QueryValueFits の date の時刻の腕）",
            Date,
            Plain,
            "less",
            Single,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "date-equals-time-of-day",
            "date の列と時刻つきの DateTime の == はどの行にも一致しない",
            Date,
            Plain,
            "equal",
            Single,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-equals-read-back",
            "datetime の列と読み戻す値（.003）の == はその行に一致する",
            LegacyDateTime,
            Plain,
            "equal",
            Single,
            DateTimePool.LegacyReadBackFirst,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-equals-between-read-backs",
            "datetime の列と読み戻せない値（.004）の == はどの行にも一致しない",
            LegacyDateTime,
            Plain,
            "equal",
            Single,
            DateTimePool.BetweenLegacyReadBacks,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-less-between-read-back-and-step",
            "datetime の列と、読み戻す値 .003 と 1/300 秒 .0033333 の間の値の < は読み戻す値で比べる",
            LegacyDateTime,
            Plain,
            "less",
            Single,
            DateTimePool.LegacyWindowAfterReadBack,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-greater-between-step-and-read-back",
            "datetime の列と、2/300 秒 .0066667 と読み戻す値 .007 の間の値の > は読み戻す値で比べる",
            LegacyDateTime,
            Plain,
            Greater,
            Single,
            DateTimePool.LegacyWindowBeforeReadBack,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-less-or-equal-between-step-and-read-back",
            "datetime の列と、2/300 秒 .0066667 と読み戻す値 .007 の間の値の <= は読み戻す値で比べる",
            LegacyDateTime,
            Plain,
            LessOrEqual,
            Single,
            DateTimePool.LegacyWindowBeforeReadBack,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-less-past-max",
            "datetime の列と、範囲の最後の値を超え丸めると範囲の外になる値の < は範囲の外の値のまま比べる",
            LegacyDateTime,
            Plain,
            "less",
            Single,
            DateTimePool.PastSqlDateTimeMax,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "legacy-greater-before-min",
            "datetime の列と、範囲の最初の値より前の値の > は NULL でない全行に一致する",
            LegacyDateTime,
            Plain,
            Greater,
            Single,
            DateTimePool.BeforeSqlDateTimeMin,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-equals-exact",
            "smalldatetime の列と分ちょうどの値の == はその行に一致する（述語の表の値は 10:01・プールの値は 10:00。どちらも FitsSmallDateTime が真の腕）",
            SmallDateTime,
            Plain,
            "equal",
            Single,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-equals-half-minute",
            "smalldatetime の列と切り上げの秒のある値の == はどの行にも一致しない（分へ丸めて比べない。述語の表の値は 30 秒・プールの値は 29.999 秒。どちらも切り上げの腕）",
            SmallDateTime,
            Plain,
            "equal",
            Single,
            DateTimePool.SmallRoundsUp,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-not-equals-half-minute",
            "smalldatetime の列と切り上げの秒のある値の != は NULL の行を含む全行に一致する（述語の表の値は 30 秒・プールの値は 29.999 秒）",
            SmallDateTime,
            Plain,
            "not-equal",
            Single,
            DateTimePool.SmallRoundsUp,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-greater-half-minute",
            "smalldatetime の列と切り上げの秒のある値の > は次の分の行を含む（切り上げた分と比べない。述語の表の値は 30 秒・プールの値は 29.999 秒）",
            SmallDateTime,
            Plain,
            Greater,
            Single,
            DateTimePool.SmallRoundsUp,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-greater-or-equal-rounding-down-seconds",
            "smalldatetime の列と 29.998 秒の値の >= は基準の分の行を含まない（切り下げた分と比べない）",
            SmallDateTime,
            Plain,
            "greater-or-equal",
            Single,
            DateTimePool.SmallRoundsDown,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-less-past-last",
            "smalldatetime の列と、範囲の最後の値 +30 秒（丸めると範囲の外へあふれる値）の < は範囲の最後の値の行を含む",
            SmallDateTime,
            Plain,
            "less",
            Single,
            DateTimePool.SmallPastLast,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-greater-past-last",
            "smalldatetime の列と、範囲の最後の値より後ろの値の > はどの行にも一致しない",
            SmallDateTime,
            Plain,
            Greater,
            Single,
            DateTimePool.SmallPastLast,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "small-greater-before-first",
            "smalldatetime の列と、範囲の最初の値 -1 秒の > は NULL でない全行に一致する",
            SmallDateTime,
            Plain,
            Greater,
            Single,
            DateTimePool.SmallBeforeFirst,
            Unspecified,
            Captured,
            Query
        ),
        Moved(
            "decimal-equals-beyond-scale",
            "decimal(10,2) の列と桁の多い decimal の定数の == は値を列の桁へ丸めない",
            Decimal,
            Plain,
            "equal",
            Single,
            DecimalPool.BeyondColumnRange,
            NoKind,
            Constant,
            Query
        ),
        Moved(
            "decimal-equals-beyond-scale-variable",
            "decimal(10,2) の列と桁の多い decimal の変数の == は値を列の桁へ丸めない",
            Decimal,
            Plain,
            "equal",
            Single,
            DecimalPool.BeyondColumnRange,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "decimal-equals-beyond-precision-variable",
            "decimal(10,2) の列と整数部の桁が列に入らない decimal の変数の == はどの行にも一致しない（例外にしない）",
            Decimal,
            Plain,
            "equal",
            Single,
            DecimalPool.BeyondPrecision,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "int-column-less-or-equal-decimal-fraction-variable",
            "int の列と 1 未満の decimal の変数（0.999）の <= は値を丸めずに数として比べる（整数へ丸めると 1 になる値）",
            Int,
            Plain,
            LessOrEqual,
            Single,
            DecimalPool.FractionBelowOne,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "int-column-less-long-beyond-int",
            "int の列と int の範囲の外の long の定数の < は数として比べる（例外にしない）",
            Int,
            Plain,
            "less",
            Single,
            IntegerPool.BeyondColumnRange,
            NoKind,
            Constant,
            Query
        ),
        Moved(
            "int-column-equals-long-beyond-int",
            "int の列と int の範囲の外の long の定数の == はどの行にも一致しない",
            Int,
            Plain,
            "equal",
            Single,
            IntegerPool.BeyondColumnRange,
            NoKind,
            Constant,
            Query
        ),
        Moved(
            "int-column-equals-decimal-integral-variable",
            "int の列と整数の値の decimal の変数の == は、同じ値の行に一致する",
            Int,
            Plain,
            "equal",
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "int-column-not-equals-decimal-integral-variable",
            "int の列と整数の値の decimal の変数の != は、同じ値の行を除き NULL の行を含める",
            Int,
            Plain,
            "not-equal",
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "int-column-equals-decimal-integral-constant",
            "int の列と整数の値の decimal の定数の == は、同じ値の行に一致する",
            Int,
            Plain,
            "equal",
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Constant,
            Query
        ),
        Moved(
            "bigint-column-greater-decimal-fraction-variable",
            "bigint の列と小数の decimal の変数の > は、整数部の大きい行も数として比べる",
            BigInt,
            Plain,
            Greater,
            Single,
            DecimalPool.Fraction,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "bigint-column-equals-decimal-integral-variable",
            "bigint の列と整数の値の decimal の変数の == は、同じ値の行に一致する",
            BigInt,
            Plain,
            "equal",
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "bigint-column-not-equals-decimal-fraction-variable",
            "bigint の列と小数の decimal の変数の != は全行に一致する",
            BigInt,
            Plain,
            "not-equal",
            Single,
            DecimalPool.Fraction,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "bigint-column-less-decimal-beyond-long-variable",
            "bigint の列と long の範囲の外の decimal の変数の < は全行に一致する",
            BigInt,
            Plain,
            "less",
            Single,
            DecimalPool.BeyondColumnRange,
            NoKind,
            Captured,
            Query
        ),
        Moved(
            "bigint-column-greater-decimal-fraction-constant",
            "bigint の列と小数の decimal の定数の > は、整数部の大きい行も数として比べる",
            BigInt,
            Plain,
            Greater,
            Single,
            DecimalPool.Fraction,
            NoKind,
            Constant,
            Query
        ),
        Moved(
            "nullable-bool-equals-true",
            "NULL 許容の bool の列と true の定数の == は、true の行に一致する（.Value を通らない対照。.Value の素の述語と並び替えは手書きの述語の表の XT5 の行が受け持つ）",
            Bit,
            Plain,
            "equal",
            Single,
            BooleanPool.True,
            NoKind,
            Constant,
            Query
        ),
        // ---- P1：整数の列と、REAL へ丸めると行に重なる decimal の値（QuickER 版の SQLite。値が左の形は手書きの述語の表の行）----
        P1(
            "p1-bigint-not-equal-below-long",
            BigInt,
            Plain,
            "not-equal",
            Single,
            IntegerPool.BelowTypeMin,
            Constant,
            Query
        ),
        P1(
            "p1-bigint-preserving-greater-below-long-execute-delete",
            BigInt,
            PreservingConversion,
            Greater,
            Single,
            IntegerPool.BelowTypeMin,
            MethodCall,
            ExecuteDelete
        ),
        P1(
            "p1-bigint-equal-beyond-double-fraction",
            BigInt,
            Plain,
            "equal",
            Single,
            DecimalPool.BeyondDoubleFraction,
            Captured,
            Query
        ),
        P1(
            "p1-bigint-greater-or-equal-beyond-double-fraction-execute-delete",
            BigInt,
            Plain,
            "greater-or-equal",
            Single,
            DecimalPool.BeyondDoubleFraction,
            Captured,
            ExecuteDelete
        ),
        P1(
            "p1-bigint-less-near-long-max-fraction",
            BigInt,
            Plain,
            "less",
            Single,
            DecimalPool.NearLongMaxFraction,
            Captured,
            Query
        ),
        P1(
            "p1-bigint-in-list-beyond-double-fraction",
            BigInt,
            Plain,
            "in",
            List,
            DecimalPool.BeyondDoubleFraction,
            Captured,
            Query
        ),
        P1(
            "p1-bigint-not-in-array-beyond-double-fraction-execute-delete",
            BigInt,
            Plain,
            "not-in",
            Array,
            DecimalPool.BeyondDoubleFraction,
            Constant,
            ExecuteDelete
        ),
        P1(
            "p1-int-not-equal-fraction-null-row",
            Int,
            Plain,
            "not-equal",
            Single,
            DecimalPool.Fraction,
            Captured,
            Query
        ),
        P1(
            "p1-bigint-in-list-below-long",
            BigInt,
            Plain,
            "in",
            List,
            IntegerPool.BelowTypeMin,
            Captured,
            Query
        ),
        // ---- 区切り fix-binding-m4（4 回目の効果測定の値の束縛の直し残し）：台帳の Pending を入れるのに要る行 ----
        // XT5：bit の列と ImmutableArray の IN（QuickER 版の経路。網羅の配列に無い組）
        Required(
            "xt5-bit-in-immutable-array",
            "xt5",
            Bit,
            Plain,
            "in",
            List,
            BooleanPool.True,
            NoKind,
            ImmutableArrayShape,
            Query
        ),
        // XT5 の隣：bit の列とメソッド呼び出しの値（台帳の xt5 の入れる水準 method-call を EF Core 版でも作る。網羅の配列は bit の列 × メソッド
        // 呼び出しを値オブジェクトの列〔EF Core 版で流さない〕でしか持たない）
        Required(
            "xt5-bit-equal-method-call",
            "xt5",
            Bit,
            Plain,
            "equal",
            Single,
            BooleanPool.True,
            NoKind,
            MethodCall,
            Query
        ),
        // XT5 の隣：bit の列の型つきの Equals（台帳の xt5 の入れる水準 equals-method を bit の列と組んで EF Core 版でも作る。網羅の配列は
        // bit の列 × 型つきの Equals を EF Core 版の流す行に持たない）
        Required(
            "xt5-bit-equals-method",
            "xt5",
            Bit,
            Plain,
            EqualsMethod,
            Single,
            BooleanPool.True,
            NoKind,
            Captured,
            Query
        ),
        // XB3：int の列と char の暗黙の変換の !=
        Required(
            "xb3-int-not-equal-implicit-char",
            "xb3",
            Int,
            Plain,
            "not-equal",
            Single,
            IntegerPool.Integral,
            NoKind,
            ImplicitChar,
            Query
        ),
        // XB3：long へ広げた int の列と char の暗黙の変換の !=（台帳の項目 xb3 の列の側の値を保つ変換の水準を、網羅の配列の種に依らず QuickER 版とインメモリで流す）
        Required(
            "xb3-int-preserving-not-equal-implicit-char",
            "xb3",
            Int,
            PreservingConversion,
            "not-equal",
            Single,
            IntegerPool.Integral,
            NoKind,
            ImplicitChar,
            Query
        ),
        // P1：int の列と、整数の値の decimal の ImmutableArray の IN
        P1(
            "p1-int-in-immutable-array-integral-decimal",
            Int,
            Plain,
            "in",
            List,
            DecimalPool.IntegralDecimal,
            ImmutableArrayShape,
            Query
        ),
        // 4XT4：decimal へ広げた bigint の列と整数の値の decimal の型つきの Equals（SQLite の IntegralDecimalComparison の腕を通るべき形）
        Required(
            "4xt4-bigint-preserving-equals-method-integral-decimal",
            "4xt4",
            BigInt,
            PreservingConversion,
            EqualsMethod,
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Captured,
            Query
        ),
        // ---- 4XT2：値オブジェクトの列の順序の演算子（null を最小とみなす）。どれも NULL の行を持つ列 ----
        Required(
            "4xt2-vo-ratio-less-value",
            "4xt2",
            Float,
            ValueObjectShape,
            "less",
            Single,
            IntegerPool.Integral,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "4xt2-vo-ratio-greater-null",
            "4xt2",
            Float,
            ValueObjectShape,
            Greater,
            Single,
            NullPool.NullValueObject,
            NoKind,
            Captured,
            Query
        ),
        // 4XT2 の隣：decimal の列の <= と、日時の列の null との >=
        Required(
            "4xt2-vo-amount-less-or-equal-value",
            "4xt2",
            Decimal,
            ValueObjectShape,
            LessOrEqual,
            Single,
            IntegerPool.Integral,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "4xt2-vo-day-greater-or-equal-null",
            "4xt2",
            Date,
            ValueObjectShape,
            "greater-or-equal",
            Single,
            NullPool.NullValueObject,
            NoKind,
            Captured,
            Query
        ),
        // 4XT2 の隣の腕（直した区切りのフェーズ 2）：null との < はどの行にも当たらず、<= は NULL の行だけに当たる（ExecuteDelete の経路も）
        Required(
            "4xt2-vo-ratio-less-null",
            "4xt2",
            Float,
            ValueObjectShape,
            "less",
            Single,
            NullPool.NullValueObject,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "4xt2-vo-amount-less-or-equal-null-execute-delete",
            "4xt2",
            Decimal,
            ValueObjectShape,
            LessOrEqual,
            Single,
            NullPool.NullValueObject,
            NoKind,
            Captured,
            ExecuteDelete
        ),
        // ---- 区切り fix-binding-m4 のフェーズ 2 の隣の腕：4XT4 の Equals（decimal へ広げた bigint の列と小数・日付部品を受け手にした
        //      Equals(object)）と、4XT5 の要素の型が object の並び（List・NOT IN・数の列の型）----
        Required(
            "4xt4-bigint-preserving-equals-method-fraction",
            "4xt4",
            BigInt,
            PreservingConversion,
            EqualsMethod,
            Single,
            DecimalPool.Fraction,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "4xt4-date-equals-object-date-part",
            "4xt4",
            Date,
            DatePart,
            EqualsObject,
            Single,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Required(
            "4xt5-int-in-boxed-list",
            "4xt5",
            Int,
            Plain,
            "in",
            List,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        Required(
            "4xt5-bigint-not-in-boxed-array",
            "4xt5",
            BigInt,
            Plain,
            "not-in",
            Array,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        Required(
            "4xt5-decimal-in-boxed-list",
            "4xt5",
            Decimal,
            Plain,
            "in",
            List,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        Required(
            "4xt5-float-in-boxed-list",
            "4xt5",
            Float,
            Plain,
            "in",
            List,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        Required(
            "4xt5-money-not-in-boxed-list",
            "4xt5",
            Money,
            Plain,
            "not-in",
            List,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        // ---- 4XT3：既定でない比較器を渡した HashSet の Contains ----
        Required(
            "4xt3-int-in-comparer-set",
            "4xt3",
            Int,
            Plain,
            "in",
            List,
            IntegerPool.Integral,
            NoKind,
            ComparerSet,
            Query
        ),
        Required(
            "4xt3-bigint-not-in-comparer-set",
            "4xt3",
            BigInt,
            Plain,
            "not-in",
            List,
            IntegerPool.Integral,
            NoKind,
            ComparerSet,
            Query
        ),
        // ---- 4XT4：型つきの Equals（int の列と整数の値の decimal＝SQLite の整数と decimal の比べ方・float の列・datetime の列＝SQL Server の束縛）----
        Required(
            "4xt4-int-equals-method-integral-decimal",
            "4xt4",
            Int,
            Plain,
            EqualsMethod,
            Single,
            DecimalPool.IntegralDecimal,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "4xt4-float-equals-method-integral",
            "4xt4",
            Float,
            Plain,
            EqualsMethod,
            Single,
            IntegerPool.Integral,
            NoKind,
            Captured,
            Query
        ),
        // 4XT4 の指摘のセル：日付部品を受け手にした型つきの Equals（QuickER 版の SQLite・SQL Server は翻訳器が断る＝== は日付部品を翻訳する）
        Required(
            "4xt4-date-equals-method-date-part",
            "4xt4",
            Date,
            DatePart,
            EqualsMethod,
            Single,
            DateTimePool.TimeOfDay,
            Unspecified,
            Captured,
            Query
        ),
        Required(
            "4xt4-datetime-equals-method-between-read-backs",
            "4xt4",
            LegacyDateTime,
            Plain,
            EqualsMethod,
            Single,
            DateTimePool.BetweenLegacyReadBacks,
            Unspecified,
            Captured,
            Query
        ),
        // ---- XT2・4XT5：要素の型が object の並びと Equals(object) の違う型の値 ----
        Required(
            "xt2-object-array-other-type",
            "4xt5",
            Int,
            Plain,
            "in",
            Array,
            IntegerPool.Integral,
            NoKind,
            Boxed,
            Query
        ),
        Required(
            "xt2-int-equals-object-long",
            "4xt5",
            Int,
            Plain,
            EqualsObject,
            Single,
            IntegerPool.BeyondColumnRange,
            NoKind,
            Captured,
            Query
        ),
        // ---- m6-json-collection：1 本のパラメータ（SQL Server は OPENJSON の JSON）で送る値の並び。SQL Server のインターセプターが送り直さない
        // 列の刻み・桁・範囲の外の値（6S2H04 の指摘のセル）----
        Required(
            "m6-json-datetime-in-json-list-between-read-backs",
            "m6-json-collection",
            LegacyDateTime,
            Plain,
            "in",
            List,
            DateTimePool.BetweenLegacyReadBacks,
            Unspecified,
            JsonCollection,
            Query
        ),
        Required(
            "m6-json-decimal-in-json-list-beyond-precision",
            "m6-json-collection",
            Decimal,
            Plain,
            "in",
            List,
            DecimalPool.BeyondPrecision,
            NoKind,
            JsonCollection,
            Query
        ),
        Required(
            "m6-json-money-not-in-json-array-beyond-precision",
            "m6-json-collection",
            Money,
            Plain,
            "not-in",
            Array,
            DecimalPool.BeyondPrecision,
            NoKind,
            JsonCollection,
            Query
        ),
        // m6-json-collection の隣：null の要素を含む並び（JSON の null の要素と、列の型に入らない要素を外す腕の組）
        Required(
            "m6-json-decimal-in-json-list-with-null-beyond-precision",
            "m6-json-collection",
            Decimal,
            Plain,
            "in",
            List,
            DecimalPool.BeyondPrecision,
            NoKind,
            JsonCollectionNull,
            Query
        ),
        Required(
            "m6-json-datetime-not-in-json-list-with-null-between-read-backs",
            "m6-json-collection",
            LegacyDateTime,
            Plain,
            "not-in",
            List,
            DateTimePool.BetweenLegacyReadBacks,
            Unspecified,
            JsonCollectionNull,
            Query
        ),
        Required(
            "m6-json-money-in-json-array-with-null-beyond-precision-execute-delete",
            "m6-json-collection",
            Money,
            Plain,
            "in",
            Array,
            DecimalPool.BeyondPrecision,
            NoKind,
            JsonCollectionNull,
            ExecuteDelete
        ),
        Required(
            "m6-json-decimal-in-json-list-with-null-beyond-precision-execute-update",
            "m6-json-collection",
            Decimal,
            Plain,
            "in",
            List,
            DecimalPool.BeyondPrecision,
            NoKind,
            JsonCollectionNull,
            ExecuteUpdate
        ),
        // m6-json-collection の隣：Unicode でない列（probes.ansi）と、ASCII の外の文字（Unicode でない列の型で束縛すると ? に化ける）・列の長さより
        // 1 文字長い値（列の長さで切ると長さちょうどの行に当たる）を、単一の値（捕捉した変数）と 1 本のパラメータで送る並びで比べる
        Required(
            "m6-ansi-equal-single-non-ascii-captured",
            "m6-json-collection",
            Ansi,
            Plain,
            "equal",
            Single,
            TextPool.NonAscii,
            NoKind,
            Captured,
            Query
        ),
        Required(
            "m6-ansi-in-json-list-non-ascii",
            "m6-json-collection",
            Ansi,
            Plain,
            "in",
            List,
            TextPool.NonAscii,
            NoKind,
            JsonCollection,
            Query
        ),
        Required(
            "m6-ansi-in-json-list-longer-than-length",
            "m6-json-collection",
            Ansi,
            Plain,
            "in",
            List,
            TextPool.BeyondLength,
            NoKind,
            JsonCollection,
            Query
        ),
        Required(
            "m6-ansi-equal-single-longer-than-length-captured",
            "m6-json-collection",
            Ansi,
            Plain,
            "equal",
            Single,
            TextPool.BeyondLength,
            NoKind,
            Captured,
            Query
        ),
    ];

    /// <summary>P1 の受け入れの必ず含む行（数の値・日時でない値。札は台帳の答えだけの項目 p1）</summary>
    private static RequiredRow P1(
        string id,
        string columnType,
        string columnShape,
        string comparison,
        string count,
        string pool,
        string valueShape,
        string path
    ) =>
        Tagged(
            id,
            Ledger("p1"),
            columnType,
            columnShape,
            comparison,
            count,
            pool,
            NoKind,
            valueShape,
            path
        );

    /// <summary>述語の表から移した必ず含む行（全因子の水準を宣言の順に並べ、改名の札を付ける）</summary>
    private static RequiredRow Moved(
        string id,
        string reason,
        string columnType,
        string columnShape,
        string comparison,
        string count,
        string pool,
        string kind,
        string valueShape,
        string path
    ) =>
        Tagged(
            id,
            MovedFromPredicates(reason),
            columnType,
            columnShape,
            comparison,
            count,
            pool,
            kind,
            valueShape,
            path
        );

    /// <summary>必ず含む行（全因子の水準を宣言の順に並べ、台帳の札を付ける）</summary>
    private static RequiredRow Required(
        string id,
        string ledgerItem,
        string columnType,
        string columnShape,
        string comparison,
        string count,
        string pool,
        string kind,
        string valueShape,
        string path
    ) =>
        Tagged(
            id,
            Ledger(ledgerItem),
            columnType,
            columnShape,
            comparison,
            count,
            pool,
            kind,
            valueShape,
            path
        );

    /// <summary>必ず含む行（全因子の水準を宣言の順に並べ、札 <paramref name="tag"/> を付ける）</summary>
    private static RequiredRow Tagged(
        string id,
        RowTag tag,
        string columnType,
        string columnShape,
        string comparison,
        string count,
        string pool,
        string kind,
        string valueShape,
        string path
    ) =>
        new(
            id,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ColumnType] = columnType,
                [ColumnShape] = columnShape,
                [Comparison] = comparison,
                [ValueCount] = count,
                [ValuePool] = pool,
                [DateTimeKind] = kind,
                [ValueShape] = valueShape,
                [QueryPath] = path,
            }
        )
        {
            Tag = tag,
        };

    /// <summary>必ず含む行の Id から、その行の水準の割り当て（網羅の配列の行の Id）を引く</summary>
    /// <param name="requiredId">必ず含む行の Id</param>
    public static string? RowIdOfRequired(string requiredId) =>
        RequiredRows.FirstOrDefault(row => row.Id == requiredId) is { } required
            ? IdOf(required.Assignment)
            : null;

    /// <summary>網羅の配列（全行）。配列に含まれない必ず含む行は後ろへ足す</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> AllRows { get; } =
        WithRequiredRows(CoveringArray.Generate(Table, ArraySeed));

    /// <summary>行の表（Id は水準の名前から作る）</summary>
    public static ScenarioTable<TranslatorParityBinding> Rows { get; } =
        new(
            EngineIds.GeneratedRuntime,
            AllRows.Select(levels => new ScenarioRow<TranslatorParityBinding>(
                IdOf(levels),
                null,
                Describe(levels),
                new TranslatorParityBinding(levels)
            ))
        );

    /// <summary>表を流す実装先（RuntimeTarget の名前・述語の表の派生を持つ 8 つ）</summary>
    public static IReadOnlyList<string> Targets { get; } =
    [
        nameof(RuntimeTarget.AdoSqlServer),
        nameof(RuntimeTarget.AdoSqlite),
        nameof(RuntimeTarget.InMemory),
        nameof(RuntimeTarget.EfCoreSqlServer),
        nameof(RuntimeTarget.EfCoreSqlite),
        nameof(RuntimeTarget.EfCorePostgreSql),
        nameof(RuntimeTarget.EfCoreMySql),
        nameof(RuntimeTarget.EfCoreOracle),
    ];

    /// <summary>台帳の部分の名前（<c>GeneratedRuntime/TranslatorParityBindings</c>）</summary>
    public static string TablePart { get; } =
        ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, Part);

    /// <summary>台帳の行（宣言は全行の後に置く＝静的な初期化の順）</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "値の束縛の生成の表（列の型・列の側の形・比べ方・値の数・値のプール・Kind・値の形・クエリの経路を、QuickER 版・インメモリ・EF Core 版の 5 方言で C# の評価と照らす）",
            Table,
            AllRows.Count,
            [
                Runtime + "TranslatorParityBindingRows.cs",
                Runtime + "TranslatorParityBindingRun.cs",
                Runtime + "TranslatorParityBindingKnownFailures.cs",
                Runtime + "TranslatorParityBindingEvidence.cs",
                Runtime + "TranslatorParityRuntimeTestsBase.cs",
                Runtime + "TranslatorParityAdoSqlServerRuntimeTests.cs",
                Runtime + "TranslatorParityAdoSqliteRuntimeTests.cs",
                Runtime + "TranslatorParityInMemoryRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreRuntimeTestsBase.cs",
                Runtime + "TranslatorParityEfCoreBinding.cs",
                Runtime + "TranslatorParityEfCoreSqlServerRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreSqliteRuntimeTests.cs",
                Runtime + "TranslatorParityEfCorePostgreSqlRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreMySqlRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreOracleRuntimeTests.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/PoolValue.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/DateTimePool.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/IntegerPool.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/DecimalPool.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/NarrowingPool.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/TextPool.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.InMemory",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.Sqlite",
            ]
        );

    private const string Runtime = "tests/QuickER.Tests.Integration/GeneratedRuntime/";

    /// <summary>QuickER 版とインメモリの派生が流す行（ExecuteUpdate の経路は EF Core 版だけ）</summary>
    public static TheoryData<string> QuickErIds() => IdsFor(RuntimeTarget.AdoSqlite);

    /// <summary>
    /// 一部の実装先の派生だけが流さない組（作らない形の宣言 <c>TranslatorParityBindingRowsNotGenerated.TargetExclusionShapes</c> の対。宣言の Id
    /// で引く）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 除外と宣言の 1 対 1 は <see cref="NotGeneratedGuardTests"/> が照合する。除外は行を作ったまま、その実装先の派生の Theory の行から外す
    /// （<see cref="IdsFor"/>）。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<TranslatorParityBindingTargetExclusion> TargetExclusions { get; } =
    [
        // SQL Server は主キーの seek に書き換わる実行計画で範囲の外の行を評価せず、答えが計画で決まる（== と Equals のメソッドはどちらも = と書く）
        new(
            TranslatorParityBindingRowsNotGenerated.SqlServerNarrowingCastEqualityId,
            [RuntimeTarget.EfCoreSqlServer],
            levels =>
                levels[ColumnType] == BigInt
                && levels[ColumnShape] == NarrowingCast
                && levels[Comparison] is "equal" or EqualsMethod
                && levels[ValueCount] == Single
        ),
        // MySQL・Oracle は money の列を decimal(19,4) にし、値オブジェクトの Create がその型に入らない値を断る（利用者がその値を作れない）
        new(
            TranslatorParityBindingRowsNotGenerated.MoneyValueObjectBeyondDecimalId,
            [RuntimeTarget.EfCoreMySql, RuntimeTarget.EfCoreOracle],
            levels =>
                levels[ColumnType] == Money
                && levels[ColumnShape] == ValueObjectShape
                && levels[ValuePool] is DecimalPool.BeyondPrecision or DecimalPool.BeyondColumnRange
        ),
    ];

    /// <summary>
    /// 実装先がその行を流すか（EF Core 版は <see cref="TargetExclusions"/> の組のほかの全行を流す。ExecuteUpdate の経路は EF Core 版の
    /// QuickErDbContext だけが持ち、1 本のパラメータで送る値の並び（null の要素を含む形を含む）は EF Core の関数 EF.Parameter で書くので、どちらも EF Core 版だけが流す。
    /// 作らない形の宣言 json-collection-outside-efcore）
    /// </summary>
    /// <param name="target">実装先</param>
    /// <param name="levels">行の水準</param>
    public static bool RunsOn(RuntimeTarget target, IReadOnlyDictionary<string, string> levels) =>
        (
            IsEfCore(target)
            || levels[QueryPath] != ExecuteUpdate && !IsJsonCollectionShape(levels[ValueShape])
        )
        && !TargetExclusions.Any(exclusion =>
            exclusion.Targets.Contains(target) && exclusion.Applies(levels)
        );

    /// <summary>
    /// 実装先が流す行のうち、水準の組（因子 → 水準）をすべて持つ行があるか（分岐の軸の台帳の「項目の水準が出る実装先」）
    /// </summary>
    /// <param name="target">実装先の名前（<see cref="Targets"/> のどれか）</param>
    /// <param name="levels">水準の組</param>
    public static bool CreatesLevels(string target, IReadOnlyDictionary<string, string> levels)
    {
        var runtimeTarget = Enum.Parse<RuntimeTarget>(target);

        return AllRows.Any(row =>
            RunsOn(runtimeTarget, row)
            && levels.All(pair => row.TryGetValue(pair.Key, out var level) && level == pair.Value)
        );
    }

    /// <summary>行の Id（水準を因子の宣言の順に並べる）</summary>
    /// <param name="levels">全因子の水準</param>
    public static string IdOf(IReadOnlyDictionary<string, string> levels) =>
        IdPrefix + string.Join("-", Table.Factors.Select(factor => levels[factor.Name]));

    /// <summary>列の型と列の側の形が比べる表</summary>
    /// <param name="columnType">列の型の水準</param>
    /// <param name="columnShape">列の側の形の水準</param>
    public static BindingEntity EntityOf(string columnType, string columnShape) =>
        columnType switch
        {
            Int => BindingEntity.SmallChild,
            BigInt => BindingEntity.BigParent,
            _ when columnShape is ValueObjectShape or ValueObjectValueShape =>
                BindingEntity.ValueObjectProbe,
            _ => BindingEntity.Probe,
        };

    private static bool IsEfCore(RuntimeTarget target) =>
        target.ToString().StartsWith("EfCore", StringComparison.Ordinal);

    /// <summary>実装先の派生が流す行の Id（<see cref="RunsOn"/> が真の行）</summary>
    /// <param name="target">実装先</param>
    public static TheoryData<string> IdsFor(RuntimeTarget target)
    {
        var data = new TheoryData<string>();

        foreach (var row in Rows.Where(row => RunsOn(target, row.Input.Levels)))
        {
            data.Add(row.Id);
        }

        return data;
    }

    /// <summary>行の説明</summary>
    private static string Describe(IReadOnlyDictionary<string, string> levels) =>
        $"{levels[ColumnType]} の列（{levels[ColumnShape]}）と {levels[ValueCount]} の {levels[ValuePool]}（{levels[DateTimeKind]}・{levels[ValueShape]}）を {levels[Comparison]} で比べ、{levels[QueryPath]} の経路で C# の評価と照らす";

    // ===== 起こり得ない組 =====

    /// <summary>
    /// 起こり得ない組（部分の割り当てでも、判断に要る因子が無ければ真）
    /// </summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        // 値のプール・Kind・列の側と値の側の形は列の型の系統（日時・数・bool）を決める：系統の違う列と値は C# で比べられず、Kind は日時の値だけが
        // 持ち、値を保つ変換（int → long・bigint → decimal）・縮める明示の変換・符号だけの変換・char の暗黙の変換は数の上に、日付部品は日時の列の
        // 上にしか無い。
        // 系統を決める因子どうしが食い違う組は起こり得ない
        var families = new List<IReadOnlySet<string>>();

        if (assignment.TryGetValue(ColumnType, out var column))
        {
            families.Add(Only(FamilyOfColumn(column)));
        }

        string? pool = assignment.TryGetValue(ValuePool, out var poolLevel) ? poolLevel : null;
        string? shape = assignment.TryGetValue(ColumnShape, out var shapeLevel) ? shapeLevel : null;
        string? valueShape = assignment.TryGetValue(ValueShape, out var valueShapeLevel)
            ? valueShapeLevel
            : null;

        // 値オブジェクトの型の null は、値オブジェクトの型の null という定義なので列の側の形 value-object とだけ組み、どの系統の列の値オブジェクト
        // にもある（系統を決めない）。null は DateTimeKind を持たない
        var nullValue = pool == NullPool.NullValueObject;

        if (nullValue && shape is not null && shape != ValueObjectShape)
        {
            return false;
        }

        // 値オブジェクトの列は int・bigint・ansi の列を持たない（下の値オブジェクトの規則）ので、値オブジェクトの型の null も、int・bigint の列の値で
        // 決まる値のプール（型の最小とその 1 つ下・2^53 を超える整数の間の小数・long の上限の近くの小数）も、値オブジェクトの列とその中の値と
        // 組まない
        if (
            (nullValue && column is Int or BigInt or Ansi)
            || (
                shape is ValueObjectShape or ValueObjectValueShape
                && pool
                    is IntegerPool.TypeMin
                        or IntegerPool.BelowTypeMin
                        or DecimalPool.BeyondDoubleFraction
                        or DecimalPool.NearLongMaxFraction
            )
        )
        {
            return false;
        }

        if (pool is not null && !nullValue)
        {
            families.Add(Only(FamilyOfPool(pool)));
        }

        if (assignment.TryGetValue(DateTimeKind, out var kind))
        {
            if (kind != NoKind)
            {
                if (nullValue)
                {
                    return false;
                }

                families.Add(Only(DateTimeFamily));
            }
            else if (pool is not null ? !nullValue : shape is not null && shape != ValueObjectShape)
            {
                // Kind の無い日時の値は、null の値オブジェクトのほかに無い
                families.Add(NotDateTime);
            }
        }

        if (shape == PreservingConversion)
        {
            families.Add(Only(NumberFamily));

            // 値を保って広げる変換が無い列の型（decimal・money の列はより広い数の型を持たず、float の列は double より広い型が無い。日時の列は
            // 上の系統で外れる）
            if (column is Decimal or Money or Float)
            {
                return false;
            }
        }

        // 値オブジェクトのフィクスチャは probes の列だけを持つ（同じ綴りの id 列が bigint と int で値オブジェクトを共有できず、ほかの表を
        // 外した＝TranslatorParityVoFixtureDefinition）。列の中の値（.Value）は素の値と比べるので、下の値オブジェクトの列だけの規則（値の側の
        // 変換・作れない値オブジェクト）は当てない
        if (shape is ValueObjectShape or ValueObjectValueShape && column is Int or BigInt)
        {
            return false;
        }

        // Unicode でない文字列の列 ansi は、素の列の形だけで作る：日付部品・数の変換（値を保つ変換・縮める変換・符号だけの変換）は文字列に無く
        // （上の系統で外れる）、値オブジェクトの列（AnsiValue）とその中の値は作らない（作らない形の宣言 ansi-value-object-column）
        if (
            shape is ValueObjectShape or ValueObjectValueShape
            && (column == Ansi || (pool is not null && TextPool.Names.Contains(pool)))
        )
        {
            return false;
        }

        if (shape == ValueObjectShape)
        {
            // 数・char の値から値オブジェクトへの暗黙の変換は無い（値オブジェクトの列は値オブジェクトとだけ比べられる）
            if (valueShape is NarrowingCast or ImplicitChar)
            {
                return false;
            }

            // decimal(10,2) の値オブジェクト（AmountValue）の Create はスケールと精度の外の値（1 未満の小数 0.999 の小数 3 桁を含む）を検証で
            // 断る（作れない値オブジェクト）
            if (
                column == Decimal
                && pool
                    is DecimalPool.BeyondColumnRange
                        or DecimalPool.BeyondPrecision
                        or DecimalPool.FractionBelowOne
            )
            {
                return false;
            }
        }

        // float の列（double）は decimal の値と C# で比べられない（double と decimal の間に暗黙の変換が無い）：整数の値の decimal と、
        // 列の型の外の値（double の範囲の外の数は decimal の値でしか書けない）は浮動小数点の列と組まない
        if (column == Float && pool is DecimalPool.IntegralDecimal or DecimalPool.BeyondColumnRange)
        {
            return false;
        }

        if (shape == DatePart)
        {
            families.Add(Only(DateTimeFamily));
        }

        if (
            shape == NarrowingCast
            || IsSignCast(shape)
            || valueShape is NarrowingCast or ImplicitChar
        )
        {
            families.Add(Only(NumberFamily));
        }

        if (
            families.Count > 0
            && !families
                .Skip(1)
                .Aggregate(
                    new HashSet<string>(families[0], StringComparer.Ordinal),
                    (common, next) =>
                    {
                        common.IntersectWith(next);
                        return common;
                    }
                )
                .Any()
        )
        {
            return false;
        }

        // 縮める変換の元の値のプールは、縮める変換の元の値という定義なので、列の側か値の側に縮める変換がある組にだけあり、
        // 縮める変換は元の値をこのプールから取る（ほかのプールの値は変換の元の値でない）
        if (pool is not null)
        {
            var narrowingPool = IsNarrowingPool(pool);

            if (!narrowingPool && (shape == NarrowingCast || valueShape == NarrowingCast))
            {
                return false;
            }

            if (
                narrowingPool
                && shape is not null
                && valueShape is not null
                && shape != NarrowingCast
                && valueShape != NarrowingCast
            )
            {
                return false;
            }

            // 値オブジェクトの列は列の側にも値の側にも縮める変換を持たない（値の側の変換は値オブジェクトへ暗黙に変換できない）
            if (narrowingPool && shape == ValueObjectShape)
            {
                return false;
            }
        }

        // 符号だけの変換は、符号つきの整数の列を同じ幅か広い符号なしの型へ変える形：uint への変換は 32 ビットの int の列だけ（bigint → uint は
        // 縮める変換）、ulong への変換は int・bigint の列だけ（decimal の列からは整数への変換で、符号だけの変換でない）
        if (
            IsSignCast(shape)
            && column is not null
            && !(shape == UIntCast ? column == Int : IsIntegerColumn(column))
        )
        {
            return false;
        }

        // 値の側の縮める変換は元の値を縮める変換の値のプールから取る（縮める変換の元の値という定義）ので、列の側の符号だけの変換と値の側の
        // 縮める変換は組めない（列の側の縮める変換と符号だけの変換は同じ因子の別の水準）
        if (IsSignCast(shape) && valueShape == NarrowingCast)
        {
            return false;
        }

        if (pool is not null)
        {
            // 縮める変換の元の値のプールは縮める変換の元の値という定義なので、符号だけの変換とは組まない
            if (IsSignCast(shape) && IsNarrowingPool(pool))
            {
                return false;
            }

            // ulong と符号つきの整数（int・long）は C# で比べられない（どちらの型へも暗黙に変換できない）：型の最小は列の型の整数、int の列の
            // 型の最小の 1 つ下は long の値（bigint の列の 1 つ下は decimal の値なので組める）。符号だけの変換と decimal の値は、C# が符号なしの
            // 値を decimal へ広げて比べる（P4 の組）
            if (
                shape == ULongCast
                && (
                    pool == IntegerPool.TypeMin
                    || (pool == IntegerPool.BelowTypeMin && column is not (null or BigInt))
                )
            )
            {
                return false;
            }

            // 符号の境目と符号なしの型の最大は、符号だけの変換の変換先の型で決まる値という定義なので、列の側に符号だけの変換がある組
            // （つまり整数の列）にだけある
            if (
                pool is IntegerPool.SignBoundary or IntegerPool.UnsignedMax
                && (
                    (shape is not null && !IsSignCast(shape))
                    || (column is not null && !IsIntegerColumn(column))
                )
            )
            {
                return false;
            }

            // 2^53 を超える整数の間の小数と long の上限の近くの小数は、bigint の列の値の範囲（2^53 を超える行）で決まる値なので bigint の列と
            // だけ組む（uint への変換は int の列の上にしか無い）
            if (
                pool is DecimalPool.BeyondDoubleFraction or DecimalPool.NearLongMaxFraction
                && (column is not (null or BigInt) || shape == UIntCast)
            )
            {
                return false;
            }

            // 列の型から決まる値のプールは、その列の型とだけ組む（ほかの列の型と組むと、その水準の値でなくなる）：型の最小とその 1 つ下は
            // 整数の列の型の最小、スケールちょうどの最小の単位と精度の外は decimal(10,2) のスケールと精度、読み戻す値・窓・置き直しの帯は
            // datetime の刻み、丸めの境目と範囲の端ちょうどは smalldatetime の分と範囲で決まる値。decimal の列は値を保って広げる変換を持たない
            // ので、decimal の列だけと組む値のプールは値を保つ変換とも組まない（符号だけの変換も整数の列の上にしか無い）
            if (
                pool is DecimalPool.SmallestUnit or DecimalPool.BeyondPrecision
                && (shape == PreservingConversion || IsSignCast(shape))
            )
            {
                return false;
            }

            if (column is not null)
            {
                if (
                    pool is IntegerPool.TypeMin or IntegerPool.BelowTypeMin
                    && !IsIntegerColumn(column)
                )
                {
                    return false;
                }

                // スケールちょうどの最小の単位と精度の外は、精度とスケールを宣言する decimal(10,2) の列と money（19,4）の列の値
                if (
                    pool is DecimalPool.SmallestUnit or DecimalPool.BeyondPrecision
                    && column is not (Decimal or Money)
                )
                {
                    return false;
                }

                if (DateTimePool.LegacyNames.Contains(pool) && column != LegacyDateTime)
                {
                    return false;
                }

                if (DateTimePool.SmallNames.Contains(pool) && column != SmallDateTime)
                {
                    return false;
                }
            }
        }

        assignment.TryGetValue(ValueCount, out var count);
        assignment.TryGetValue(Comparison, out var comparison);

        // 単一の値は演算子とだけ、リスト・配列は IN・NOT IN とだけ組む（リストを == で比べる・単一の値の Contains は書けない）
        if (
            count is not null
            && comparison is not null
            && (count == Single) == (comparison is "in" or "not-in")
        )
        {
            return false;
        }

        // bool は順序で比べられない（C# の bool に < は無い）
        if (
            (column == Bit || (pool is not null && BooleanPool.Names.Contains(pool)))
            && comparison
                is not (
                    null
                    or "equal"
                    or "not-equal"
                    or "in"
                    or "not-in"
                    or EqualsMethod
                    or EqualsObject
                )
        )
        {
            return false;
        }

        // 文字列は順序の演算子で比べられない（C# の string に < は無い）
        if (
            (column == Ansi || (pool is not null && TextPool.Names.Contains(pool)))
            && comparison
                is not (
                    null
                    or "equal"
                    or "not-equal"
                    or "in"
                    or "not-in"
                    or EqualsMethod
                    or EqualsObject
                )
        )
        {
            return false;
        }

        // char の暗黙の変換は、char を広げられる数の列（int・bigint・decimal・money・float＝C# は char を整数・decimal・double へ広げる）と
        // char に入る整数の値（行に当たる整数）の単一の値の上にしか無い（char のリストを数の並びとして Contains に渡すことは C# で書けない）
        if (valueShape == ImplicitChar)
        {
            if (column is not (null or Int or BigInt or Decimal or Money or Float))
            {
                return false;
            }

            if (pool is not (null or IntegerPool.Integral))
            {
                return false;
            }

            if (count is not (null or Single))
            {
                return false;
            }

            if (comparison is "in" or "not-in")
            {
                return false;
            }

            // 列の側の縮める変換は元の値を縮める変換の値のプールから取るので、char の値（行に当たる整数）とは組めない
            if (shape == NarrowingCast)
            {
                return false;
            }
        }

        // ImmutableArray の Contains はインスタンスの Contains（List の IN と同じ呼び出しの形）とだけ組む
        if (
            valueShape == ImmutableArrayShape
            && (count is not (null or List) || comparison is not (null or "in" or "not-in"))
        )
        {
            return false;
        }

        // 既定でない比較器の HashSet はインスタンスの Contains（List の IN と同じ呼び出しの形）とだけ組む
        if (
            valueShape == ComparerSet
            && (count is not (null or List) || comparison is not (null or "in" or "not-in"))
        )
        {
            return false;
        }

        // 要素の型が object の並びはコレクション（List・配列）の Contains とだけ組む
        if (
            valueShape == Boxed
            && (count == Single || comparison is not (null or "in" or "not-in"))
        )
        {
            return false;
        }

        // 1 本のパラメータで送る値の並びは、並び（List・配列）を EF.Parameter に渡したものの Contains（IN・NOT IN）だけを作る（単一の値と
        // 比べ方の演算子・Equals には並びが無い）
        if (
            IsJsonCollectionShape(valueShape)
            && (count == Single || comparison is not (null or "in" or "not-in"))
        )
        {
            return false;
        }

        // null の要素を含む並びは、比べる型が null を持てる組にしか無い（null を持てない値型の並びに null を入れられない）：bigint の列
        // big_parent.id は NOT NULL の主キー（long・値を保つ変換の decimal・符号だけの変換の ulong）、日付部品と値オブジェクトの列の中の値は
        // .Value 越しの値型（DateTime・decimal・double・bool）。bigint の列の値の範囲で決まる値のプール（2^53 を超える整数の間の小数・long の上限の
        // 近くの小数）も bigint の列とだけ組むので外れる
        if (
            valueShape == JsonCollectionNull
            && (
                column == BigInt
                || shape is DatePart or ValueObjectValueShape
                || pool is DecimalPool.BeyondDoubleFraction or DecimalPool.NearLongMaxFraction
            )
        )
        {
            return false;
        }

        return true;
    }

    /// <summary>列の型の系統：日時</summary>
    private const string DateTimeFamily = "datetime";

    /// <summary>列の型の系統：数</summary>
    private const string NumberFamily = "number";

    /// <summary>列の型の系統：bool</summary>
    private const string BoolFamily = "bool";

    /// <summary>列の型の系統：文字列</summary>
    private const string StringFamily = "string";

    /// <summary>日時でない系統（Kind が無い値。式の本体で返す＝静的な初期化の順に依らない）</summary>
    private static IReadOnlySet<string> NotDateTime =>
        new HashSet<string>([NumberFamily, BoolFamily, StringFamily], StringComparer.Ordinal);

    private static IReadOnlySet<string> Only(string family) =>
        new HashSet<string>([family], StringComparer.Ordinal);

    private static string FamilyOfColumn(string column) =>
        DateTimeColumns.Contains(column) ? DateTimeFamily
        : column == Bit ? BoolFamily
        : column == Ansi ? StringFamily
        : NumberFamily;

    private static string FamilyOfPool(string pool) =>
        DateTimePool.Names.Contains(pool) ? DateTimeFamily
        : BooleanPool.Names.Contains(pool) ? BoolFamily
        : TextPool.Names.Contains(pool) ? StringFamily
        : NumberFamily;

    /// <summary>網羅の配列に、含まれていない必ず含む行を後ろへ足す（足す行が起こり得ない割り当てなら宣言の誤り）</summary>
    private static IReadOnlyList<IReadOnlyDictionary<string, string>> WithRequiredRows(
        IReadOnlyList<IReadOnlyDictionary<string, string>> generated
    )
    {
        var rows = generated.ToList();

        foreach (var required in RequiredRows.Select(row => row.Assignment))
        {
            if (
                required.Count != Table.Factors.Count
                || Table.Factors.Any(factor => !required.ContainsKey(factor.Name))
                || !Table.IsValid(required)
            )
            {
                throw new InvalidOperationException(
                    $"必ず含む行は全因子の起こり得る割り当て: {string.Join(", ", required.Select(p => $"{p.Key}={p.Value}"))}"
                );
            }

            if (!rows.Any(row => required.All(pair => row[pair.Key] == pair.Value)))
            {
                rows.Add(
                    Table.Factors.ToDictionary(
                        factor => factor.Name,
                        factor => required[factor.Name]
                    )
                );
            }
        }

        return rows;
    }

    // ===== 述語 =====

    /// <summary>列の型の列（QuickER 版のエンティティのプロパティ名）</summary>
    private static string PropertyOf(string columnType) =>
        columnType switch
        {
            Date => nameof(ProbeEntity.Day),
            DateTime2 => nameof(ProbeEntity.At),
            LegacyDateTime => nameof(ProbeEntity.LegacyAt),
            SmallDateTime => nameof(ProbeEntity.SmallAt),
            Decimal => nameof(ProbeEntity.Amount),
            Bit => nameof(ProbeEntity.Flag),
            Float => nameof(ProbeEntity.Ratio),
            Money => nameof(ProbeEntity.Price),
            Ansi => nameof(ProbeEntity.Ansi),
            Int => nameof(SmallChildEntity.BigParentId),
            BigInt => nameof(BigParentEntity.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(columnType), columnType, null),
        };

    /// <summary>
    /// 列の型と値のプールの水準から、比べる値（日時は列のシードの日を基準の日にする：day・legacy_at・small_at は 2024-01-01、at は 2024-01-15）
    /// </summary>
    private static object? PoolValueOf(string columnType, string pool, string kind)
    {
        if (pool == NullPool.NullValueObject)
        {
            return NullPool.NullValueObjectValue.Value;
        }

        if (pool == DecimalPool.IntegralDecimal)
        {
            return DecimalPool.IntegralDecimalOf(HitOf(columnType)).Value;
        }

        if (columnType == Bit)
        {
            return BooleanPool.Named(pool).Value;
        }

        if (columnType == Ansi)
        {
            return TextPool.Named(AnsiHit, TranslatorParityRuntimeTestsBase.AnsiLength, pool).Value;
        }

        object value = columnType switch
        {
            Date or LegacyDateTime or SmallDateTime => DateTimePool
                .Named(new DateTime(2024, 1, 1), pool)
                .WithKind(KindOf(kind))
                .Value,
            DateTime2 => DateTimePool
                .Named(new DateTime(2024, 1, 15), pool)
                .WithKind(KindOf(kind))
                .Value,
            // 腕を object へそろえる（そろえないと switch の型が decimal になり、整数の値が decimal へ広がる）
            Int => pool switch
            {
                IntegerPool.Integral => (object)(int)IntegerPool.Named(1, int.MaxValue, pool).Value,
                IntegerPool.BeyondColumnRange => (object)
                    IntegerPool.Named(1, int.MaxValue, pool).Value,
                IntegerPool.TypeMin => (object)(int)IntegerPool.TypeMinOf(int.MinValue).Value,
                IntegerPool.BelowTypeMin => (object)IntegerPool.BelowTypeMinOf(int.MinValue).Value,
                _ => (object)DecimalPool.Named(1m, 0, pool).Value,
            },
            BigInt => pool switch
            {
                IntegerPool.Integral => (object)IntegerPool.Named(1, long.MaxValue, pool).Value,
                DecimalPool.BeyondColumnRange => (object)DecimalPool.BeyondLong.Value,
                IntegerPool.TypeMin => (object)IntegerPool.TypeMinOf(long.MinValue).Value,
                IntegerPool.BelowTypeMin => (object)DecimalPool.BelowLong.Value,
                DecimalPool.BeyondDoubleFraction => (object)
                    DecimalPool.BeyondDoubleFractionValue.Value,
                DecimalPool.NearLongMaxFraction => (object)
                    DecimalPool.NearLongMaxFractionValue.Value,
                _ => (object)DecimalPool.Named(1m, 0, pool).Value,
            },
            Decimal => pool == DecimalPool.BeyondPrecision
                ? DecimalPool.BeyondPrecisionOf(AmountPrecision, AmountScale).Value
                : DecimalPool.Named(HitOf(Decimal), AmountScale, pool).Value,
            Money => pool == DecimalPool.BeyondPrecision
                ? DecimalPool.BeyondPrecisionOf(MoneyPrecision, MoneyScale).Value
                : DecimalPool.Named(HitOf(Money), MoneyScale, pool).Value,
            // float の列（double）：行に当たる整数は int のまま（C# が double へ広げて比べる）、ほかの値は double（decimal の値は double と
            // 比べられない）
            Float => pool == IntegerPool.Integral
                ? (object)(int)HitOf(Float)
                : (object)(double)DecimalPool.Named(HitOf(Float), 0, pool).Value,
            _ => throw new ArgumentOutOfRangeException(nameof(columnType), columnType, null),
        };

        return value;
    }

    /// <summary>
    /// 数の列の行に当たる整数の値（int の列 big_parent_id と bigint の列 id は 1・decimal の列 amount と float の列 ratio は 100・money の列 price は
    /// 1000＝行の値は 1000.5 で、小数の値が当たる）
    /// </summary>
    private static decimal HitOf(string columnType) =>
        columnType switch
        {
            Decimal or Float => 100m,
            Money => 1000m,
            _ => 1m,
        };

    /// <summary>Unicode でない列 ansi の行に当たる ASCII の値（シードの id 1 の値）</summary>
    private const string AnsiHit = "abc";

    /// <summary>money の列（probes.price）の精度とスケール（SQL Server の money）</summary>
    private const int MoneyPrecision = 19;

    private const int MoneyScale = 4;

    private static System.DateTimeKind KindOf(string kind) =>
        kind switch
        {
            Unspecified => System.DateTimeKind.Unspecified,
            Utc => System.DateTimeKind.Utc,
            Local => System.DateTimeKind.Local,
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "日時の値の Kind ではない"
            ),
        };

    // ===== 値を変える明示の変換 =====

    /// <summary>列の側の縮める変換の型（int の列は byte・bigint の列は short・decimal・money・float の列は int）</summary>
    private static Type ColumnCastOf(string columnType) =>
        columnType switch
        {
            Int => typeof(byte),
            BigInt => typeof(short),
            Decimal or Money or Float => typeof(int),
            _ => throw new ArgumentOutOfRangeException(nameof(columnType), columnType, null),
        };

    /// <summary>値の側の縮める変換の型（double の値を、int の列と decimal の列は int・bigint の列は long へ）</summary>
    private static Type ValueCastOf(string columnType) =>
        columnType == BigInt ? typeof(long) : typeof(int);

    /// <summary>
    /// 縮める変換の元の値（プールの値）。範囲の外の値は、列の側は列の型の上限（bigint の long の上限はシードの行。decimal(10,2) は int の範囲を
    /// 超えないので列の上限）、値の側は変換先の型の上限を超える値（double から整数への変換は範囲の端に止まる）
    /// </summary>
    private static decimal NarrowingSourceOf(string columnType, string pool, bool valueSide)
    {
        var beyond = (valueSide, columnType) switch
        {
            (true, BigInt) => 100000000000000000000m,
            (true, _) => HitOf(columnType) + 4294967296m,
            (false, Int) => int.MaxValue,
            (false, BigInt) => long.MaxValue,
            // float の列の (int) は double から int への変換で、int の範囲の外の行は範囲の端に止まる
            (false, Float) => HitOf(columnType) + 4294967296m,
            _ => 99999999.99m,
        };

        return NarrowingPool.Named(HitOf(columnType), beyond, pool).Value;
    }

    /// <summary>列の側の縮める変換が行の値 <paramref name="source"/> を写す値（C# の unchecked の変換と同じ。比べる値にする）</summary>
    private static int ColumnCastImage(string columnType, decimal source) =>
        columnType switch
        {
            Int => unchecked((byte)(long)decimal.Truncate(source)),
            BigInt => unchecked((short)(long)decimal.Truncate(source)),
            Float => (int)CastValue((double)source, typeof(int)),
            _ => (int)decimal.Truncate(source),
        };

    // ===== 型の昇格 =====

    /// <summary>C# の 2 項の昇格の順位（同じ系統の型だけを比べる。byte・short は int へ昇格する）</summary>
    private static int RankOf(Type type) =>
        type == typeof(byte) || type == typeof(short) ? 0
        : type == typeof(int) ? 1
        : type == typeof(long) ? 2
        : type == typeof(decimal) ? 3
        : type == typeof(double) ? 4
        : type == typeof(uint) || type == typeof(ulong) ? 5
        : type == typeof(DateTime) ? 10
        : type == typeof(bool) ? 20
        : type == typeof(string) ? 30
        : throw new ArgumentOutOfRangeException(nameof(type), type, null);

    /// <summary>2 つの型を C# の 2 項の昇格でそろえた型（decimal と double は変換を外した形の C# の評価だけが使い、double で比べる）</summary>
    private static Type Promote(Type left, Type right)
    {
        if (left == right)
        {
            return RankOf(left) == 0 ? typeof(int) : left;
        }

        // 符号なしの値（符号だけの変換の変換先と比べる値）：C# は uint と符号つきの整数を long へ広げる。ulong と符号つきの整数は C# で直に
        // 比べられないので、変換を外した形の評価（数として比べる）だけが decimal で比べる
        if (IsUnsigned(left) || IsUnsigned(right))
        {
            var other = IsUnsigned(left) ? right : left;
            var unsigned = IsUnsigned(left) ? left : right;

            return other == typeof(decimal) ? typeof(decimal)
                : IsUnsigned(other) ? typeof(ulong)
                : unsigned == typeof(uint) && (other == typeof(int) || other == typeof(long))
                    ? typeof(long)
                : typeof(decimal);
        }

        var promoted = RankOf(left) >= RankOf(right) ? left : right;

        return RankOf(promoted) == 0 ? typeof(int) : promoted;
    }

    /// <summary>行の値の側の組み立て（比べる値と型。値の側の縮める変換は元の値の double を持つ）</summary>
    private sealed record ValueSide(object? Value, Type Type, bool CastsValue);

    /// <summary>列の側の縮める変換の型（列の側に縮める変換が無い行は null）</summary>
    /// <param name="row">行</param>
    internal static Type? ColumnCastTypeOf(TranslatorParityBinding row) =>
        row.Levels[ColumnShape] == NarrowingCast ? ColumnCastOf(row.ColumnType) : null;

    /// <summary>列の側の符号だけの変換の変換先の型（符号だけの変換の行でなければ null）</summary>
    /// <param name="row">行</param>
    internal static Type? SignCastTypeOf(TranslatorParityBinding row) =>
        IsSignCast(row.Levels[ColumnShape]) ? SignCastTargetOf(row.Levels[ColumnShape]) : null;

    /// <summary>行の列の、シードの行の値（基底が入れるシード。NULL を含む）</summary>
    /// <param name="row">行</param>
    internal static IEnumerable<object?> SeedColumnValues(TranslatorParityBinding row) =>
        row.Entity switch
        {
            BindingEntity.SmallChild => TranslatorParityRuntimeTestsBase
                .CrossTypeChildren()
                .Select(seed => (object?)seed.BigParentId),
            BindingEntity.BigParent => TranslatorParityRuntimeTestsBase
                .WideBigParents()
                .Select(seed => (object?)seed.Id),
            _ => TranslatorParityRuntimeTestsBase
                .SeedProbes()
                .Select(seed =>
                    typeof(ProbeEntity).GetProperty(PropertyOf(row.ColumnType))!.GetValue(seed)
                ),
        };

    /// <summary>値の側の縮める変換が作る値（単一の値は 1 つ・リスト・配列は要素の 2 つ。値の側に縮める変換が無い行は空）</summary>
    /// <param name="row">行</param>
    internal static IReadOnlyList<object> CastValuesOf(TranslatorParityBinding row)
    {
        var side = ValueSideOf(row, NarrowingDrop.None);

        if (!side.CastsValue)
        {
            return [];
        }

        return row.Levels[ValueCount] == Single
            ? [CastValue(side.Value!, side.Type)]
            : [CastValue(side.Value!, side.Type), CastValue(NextOf(side.Value)!, side.Type)];
    }

    /// <summary>行の値の側（<paramref name="drop"/> が値の側を含むなら値の側の変換を外し、元の値の double をそのまま比べる）</summary>
    private static ValueSide ValueSideOf(TranslatorParityBinding row, NarrowingDrop drop)
    {
        var levels = row.Levels;
        var pool = levels[ValuePool];

        if (IsSignCast(levels[ColumnShape]))
        {
            var unsigned = SignCastValueOf(
                levels[ColumnType],
                levels[ColumnShape],
                pool,
                levels[DateTimeKind]
            );
            return new ValueSide(unsigned, unsigned.GetType(), false);
        }

        if (!IsNarrowingPool(pool))
        {
            var value = PoolValueOf(levels[ColumnType], pool, levels[DateTimeKind]);

            // null の値は列の型で比べる（値オブジェクトの列を値オブジェクトでない同じ列へ組み替えた形だけが持つ）
            return new ValueSide(value, value?.GetType() ?? ColumnValueTypeOf(row, drop), false);
        }

        if (levels[ValueShape] == NarrowingCast)
        {
            var source = (double)NarrowingSourceOf(levels[ColumnType], pool, valueSide: true);
            return drop.HasFlag(NarrowingDrop.Value)
                ? new ValueSide(source, typeof(double), false)
                : new ValueSide(source, ValueCastOf(levels[ColumnType]), true);
        }

        var image = ColumnCastImage(
            levels[ColumnType],
            NarrowingSourceOf(levels[ColumnType], pool, valueSide: false)
        );

        return new ValueSide(image, typeof(int), false);
    }

    /// <summary>符号なしの型か</summary>
    private static bool IsUnsigned(Type type) => type == typeof(uint) || type == typeof(ulong);

    /// <summary>
    /// 符号だけの変換の行の比べる値：符号の境目と符号なしの型の最大は変換先の型の値、ほかの値のプールは列の型の値（<see cref="PoolValueOf"/>）で、
    /// 変換先の型で表せる 0 以上の整数は変換先の型の値にする（C# の符号なしどうしの比較）。小数・負の整数・decimal の値はそのまま C# の
    /// 2 項の昇格で比べる（uint と int・long は long、uint・ulong と decimal は decimal）
    /// </summary>
    private static object SignCastValueOf(string columnType, string shape, string pool, string kind)
    {
        var target = SignCastTargetOf(shape);
        object value = pool switch
        {
            IntegerPool.SignBoundary => IntegerPool.SignBoundaryOf(target).Value,
            IntegerPool.UnsignedMax => IntegerPool.UnsignedMaxOf(target).Value,
            // 符号だけの変換は整数の列の上にしか無く、null の値（値オブジェクトの列だけ）と組まない
            _ => PoolValueOf(columnType, pool, kind)!,
        };

        // 腕を object へそろえる（そろえないと条件式の型が ulong になり、uint の値が ulong へ広がる）
        return value switch
        {
            ulong number => target == typeof(uint) ? (object)checked((uint)number) : (object)number,
            int number when number >= 0 => target == typeof(uint)
                ? (object)(uint)number
                : (object)(ulong)number,
            long number when number >= 0 && (target == typeof(ulong) || number <= uint.MaxValue) =>
                target == typeof(uint) ? (object)(uint)number : (object)(ulong)number,
            _ => value,
        };
    }

    /// <summary>列の側の式（列と、列の側の形。日付部品は NULL の行を外す条件 <paramref name="guard"/> を返す）</summary>
    private static Expression ColumnExpression(
        TranslatorParityBinding row,
        ParameterExpression parameter,
        NarrowingDrop drop,
        out Expression? guard
    )
    {
        var property = Expression.Property(parameter, PropertyOf(row.ColumnType));
        Expression column = property;
        guard = null;

        switch (row.Levels[ColumnShape])
        {
            case ValueObjectValueShape:
                // 値オブジェクトの列の中の値（NULL の行は値オブジェクトの != null で外す）
                guard = ValueObjectNotNull(property);

                return Expression.Property(property, "Value");

            case PreservingConversion:
            {
                var widened = row.ColumnType == Int ? typeof(long) : typeof(decimal);

                return Expression.Convert(column, Lifted(column.Type, widened));
            }

            case DatePart:
                guard = Expression.NotEqual(column, Expression.Constant(null, column.Type));

                return Expression.Property(
                    Expression.Property(column, nameof(Nullable<DateTime>.Value)),
                    nameof(DateTime.Date)
                );

            case NarrowingCast when !drop.HasFlag(NarrowingDrop.Column):
                return Expression.Convert(
                    column,
                    Lifted(column.Type, ColumnCastOf(row.ColumnType))
                );

            case UIntCast
            or ULongCast when !drop.HasFlag(NarrowingDrop.Column):
                return Expression.Convert(
                    column,
                    Lifted(column.Type, SignCastTargetOf(row.Levels[ColumnShape]))
                );

            default:
                return column;
        }
    }

    /// <summary>元の型が Nullable なら <paramref name="type"/> の Nullable、そうでなければ <paramref name="type"/></summary>
    private static Type Lifted(Type source, Type type) =>
        Nullable.GetUnderlyingType(source) is not null
            ? typeof(Nullable<>).MakeGenericType(type)
            : type;

    /// <summary>比べる型（列の側の式の型と値の型を C# の 2 項の昇格でそろえた型。Nullable を外した型）</summary>
    internal static Type ComparedTypeOf(TranslatorParityBinding row) =>
        ComparedTypeOf(row, NarrowingDrop.None);

    private static Type ComparedTypeOf(TranslatorParityBinding row, NarrowingDrop drop)
    {
        // 値オブジェクトの列は値オブジェクトの型で比べる
        if (row.Levels[ColumnShape] == ValueObjectShape)
        {
            return ColumnValueTypeOf(row, drop);
        }

        return Promote(ColumnValueTypeOf(row, drop), ValueSideOf(row, drop).Type);
    }

    /// <summary>列の側の式の型（Nullable を外した型。値オブジェクトの列は値オブジェクトの型）</summary>
    private static Type ColumnValueTypeOf(TranslatorParityBinding row, NarrowingDrop drop)
    {
        var column = ColumnExpression(row, Expression.Parameter(row.EntityType, "x"), drop, out _);

        return Nullable.GetUnderlyingType(column.Type) ?? column.Type;
    }

    /// <summary>double の値を C# の明示の変換で <paramref name="castType"/> へ変える（浮動小数点から整数への変換は範囲の端に止まる）</summary>
    private static object CastValue(object source, Type castType) =>
        Expression
            .Lambda(Expression.Convert(Expression.Constant(source, typeof(double)), castType))
            .Compile()
            .DynamicInvoke()!;

    /// <summary>
    /// 行の述語を組む（値を変える関数を渡すと、変えた値で組む。<paramref name="drop"/> の側の値を変える明示の変換を外して組む。
    /// <paramref name="variant"/> は直す前の製品の振る舞いを写すための組み替え）
    /// </summary>
    /// <remarks>
    /// 値の側の縮める変換の行に値を変える関数を渡すと、変換した値に関数を当て、捕捉した値として比べる（DB が受け取った値の写し）。
    /// </remarks>
    internal static LambdaExpression BuildPredicate(
        TranslatorParityBinding row,
        Func<object, object>? single,
        Func<object, object>? element,
        NarrowingDrop drop = NarrowingDrop.None,
        BindingVariant variant = BindingVariant.None
    )
    {
        var levels = row.Levels;

        if (levels[ColumnShape] == ValueObjectShape)
        {
            return BuildValueObjectPredicate(row, single, element, variant);
        }

        var parameter = Expression.Parameter(row.EntityType, "x");
        var shaped = ColumnExpression(row, parameter, drop, out var guard);
        var valueSide = ValueSideOf(row, drop);
        var target = ComparedTypeOf(row, drop);
        var nullable =
            Nullable.GetUnderlyingType(shaped.Type) is not null || valueSide.Value is null;
        var operandType = nullable ? typeof(Nullable<>).MakeGenericType(target) : target;

        if (levels[Comparison] is EqualsMethod or EqualsObject)
        {
            var equals = EqualsBody(row, shaped, ref guard, valueSide, target, single);

            return Expression.Lambda(
                guard is null ? equals : Expression.AndAlso(guard, equals),
                parameter
            );
        }

        var column = shaped.Type == operandType ? shaped : Expression.Convert(shaped, operandType);
        Expression body;

        if (levels[ValueCount] == Single)
        {
            var valueExpression = SingleValueExpression(valueSide, single, levels[ValueShape]);

            if (valueExpression.Type != operandType)
            {
                valueExpression = Expression.Convert(valueExpression, operandType);
            }

            body = levels[Comparison] switch
            {
                "equal" => Expression.Equal(column, valueExpression),
                "not-equal" => Expression.NotEqual(column, valueExpression),
                "less" => Expression.LessThan(column, valueExpression),
                LessOrEqual => Expression.LessThanOrEqual(column, valueExpression),
                Greater => Expression.GreaterThan(column, valueExpression),
                "greater-or-equal" => Expression.GreaterThanOrEqual(column, valueExpression),
                var other => throw new InvalidOperationException(
                    $"単一の値と比べ方 {other} は組まない"
                ),
            };
        }
        else
        {
            // null の要素を含む並びは、2 つの値の後ろに null を足す
            var sources =
                levels[ValueShape] == JsonCollectionNull
                    ? new[] { valueSide.Value, NextOf(valueSide.Value), null }
                    : new[] { valueSide.Value, NextOf(valueSide.Value) };
            var items = sources
                .Select(item =>
                    valueSide.CastsValue && item is not null
                        ? CastValue(item, valueSide.Type)
                        : item
                )
                .Select(item => element is null || item is null ? item : element(item))
                .ToList();
            var contains = levels[ValueShape] switch
            {
                ComparerSet => ComparerSetContains(
                    [.. items.Select(item => ConvertTo(item, target))],
                    operandType,
                    column,
                    withComparer: variant != BindingVariant.WithoutComparer
                ),
                // 要素の型が object の並び：2 つ目の要素を違う実行時の型にする（列は昇格させずに列の側の式の型のまま箱に入れる。組み替えると、
                // 要素を比べる型へそろえた型つきの並び）
                // 要素は列の側の式（外す前の変換を含む）の型へ変換し、比べるのは列の側の式（drop が外した形）
                Boxed when variant == BindingVariant.UnboxedToColumn => ToColumnContains(
                    [items[0], OtherTypeOf(items[1])],
                    levels[ValueCount],
                    shaped,
                    shaped.Type
                ),
                Boxed when variant == BindingVariant.UnboxedToColumnTruncating => ToColumnContains(
                    [items[0], OtherTypeOf(items[1])],
                    levels[ValueCount],
                    shaped,
                    shaped.Type,
                    truncate: true
                ),
                Boxed when variant == BindingVariant.UnboxedToCastType => ToColumnContains(
                    [items[0], OtherTypeOf(items[1])],
                    levels[ValueCount],
                    shaped,
                    ColumnExpression(row, parameter, NarrowingDrop.None, out _).Type
                ),
                Boxed when variant == BindingVariant.UnboxedAsDouble => PerElementEquals(
                    [items[0], OtherTypeOf(items[1])],
                    shaped,
                    asDouble: true
                ),
                Boxed when variant == BindingVariant.UnboxedDecimalAsText => CapturedContains(
                    [
                        ConvertTo(TextualDecimal(items[0]), target),
                        ConvertTo(TextualDecimal(OtherTypeOf(items[1])), target),
                    ],
                    operandType,
                    levels[ValueCount],
                    Captured,
                    column
                ),
                Boxed when variant != BindingVariant.Unboxed => BoxedContains(
                    [items[0], OtherTypeOf(items[1])],
                    levels[ValueCount],
                    shaped
                ),
                Boxed => CapturedContains(
                    [ConvertTo(items[0], target), ConvertTo(OtherTypeOf(items[1]), target)],
                    operandType,
                    levels[ValueCount],
                    Captured,
                    column
                ),
                _ when valueSide.CastsValue && element is null => CastElementsContains(
                    [.. sources.Select(item => item!)],
                    valueSide.Type,
                    operandType,
                    levels[ValueCount],
                    column
                ),
                _ => CapturedContains(
                    [.. items.Select(item => ConvertTo(item, target))],
                    operandType,
                    levels[ValueCount],
                    CapturedIfCast(levels[ValueShape]),
                    column
                ),
            };

            body = levels[Comparison] switch
            {
                "in" => contains,
                "not-in" => Expression.Not(contains),
                var other => throw new InvalidOperationException(
                    $"リストと比べ方 {other} は組まない"
                ),
            };
        }

        return Expression.Lambda(guard is null ? body : Expression.AndAlso(guard, body), parameter);
    }

    /// <summary>単一の値の式（値の側の縮める変換・値を変える関数・値の形を当てる。型は値の型のまま）</summary>
    private static Expression SingleValueExpression(
        ValueSide valueSide,
        Func<object, object>? single,
        string valueShape
    )
    {
        if (valueSide.CastsValue && single is not null)
        {
            // DB が受け取った値を写す：変換した値（C# の変換と同じ）を変えて、捕捉した値として比べる
            var changed = single(CastValue(valueSide.Value!, valueSide.Type));
            return CapturedField(changed, changed.GetType());
        }

        if (valueSide.CastsValue)
        {
            return Expression.Convert(
                CapturedField(valueSide.Value!, typeof(double)),
                valueSide.Type
            );
        }

        if (valueSide.Value is null)
        {
            // null の値（値オブジェクトの列を組み替えた形だけ）は列の型の Nullable の変数
            return ValueExpression(
                null,
                typeof(Nullable<>).MakeGenericType(valueSide.Type),
                CapturedIfCast(valueShape)
            );
        }

        var bound = single is null ? valueSide.Value : single(valueSide.Value);

        return ValueExpression(bound, bound.GetType(), CapturedIfCast(valueShape));
    }

    /// <summary>
    /// 型つきの Equals（<c>x.Col.Equals(v)</c>）と Equals(object)（<c>x.Col.Equals((object)v)</c>）の本体。型つきの Equals は受け手と値を比べる型へ
    /// そろえ、NULL 許容の列は <c>.Value</c> 越しにして NULL の行を <paramref name="guard"/> で外す。Equals(object) は値を値のプールの実行時の型の
    /// まま箱に入れ（char の暗黙の変換の形は char のまま）、NULL 許容の列も Nullable の Equals(object) をそのまま呼ぶ（C# が書く形）
    /// </summary>
    private static Expression EqualsBody(
        TranslatorParityBinding row,
        Expression shaped,
        ref Expression? guard,
        ValueSide valueSide,
        Type target,
        Func<object, object>? single
    )
    {
        var valueShape = row.Levels[ValueShape];

        // 参照型の列（文字列）の受け手は、NULL の行を != null で外す（C# は null の受け手の Equals を呼べない）
        if (!shaped.Type.IsValueType)
        {
            var notNull = Expression.NotEqual(shaped, Expression.Constant(null, shaped.Type));
            guard = guard is null ? notNull : Expression.AndAlso(guard, notNull);
        }

        if (row.Levels[Comparison] == EqualsObject)
        {
            Expression argument;

            if (valueSide.CastsValue && single is null)
            {
                argument = Expression.Convert(
                    CapturedField(valueSide.Value!, typeof(double)),
                    valueSide.Type
                );
            }
            else
            {
                var bound = valueSide.CastsValue
                    ? CastValue(valueSide.Value!, valueSide.Type)
                    : valueSide.Value!;
                bound = single is null ? bound : single(bound);
                argument =
                    valueShape == ImplicitChar
                    && Convert.ToInt64(bound, CultureInfo.InvariantCulture)
                        is >= char.MinValue
                            and <= char.MaxValue
                        ? CapturedField(
                            (char)Convert.ToInt32(bound, CultureInfo.InvariantCulture),
                            typeof(char)
                        )
                        : ValueExpression(
                            bound,
                            bound.GetType(),
                            valueShape == ImplicitChar ? Captured : CapturedIfCast(valueShape)
                        );
            }

            return Expression.Call(
                shaped,
                ObjectEquals,
                Expression.Convert(argument, typeof(object))
            );
        }

        var receiver = NonNullable(shaped, ref guard);

        if (receiver.Type != target)
        {
            receiver = Expression.Convert(receiver, target);
        }

        var value = SingleValueExpression(valueSide, single, valueShape);

        if (value.Type != target)
        {
            value = Expression.Convert(value, target);
        }

        return Expression.Call(receiver, target.GetMethod(nameof(Equals), [target])!, value);
    }

    /// <summary>NULL 許容の列の式を <c>.Value</c> 越しの式にし、NULL の行を外す条件を <paramref name="guard"/> へ足す（NULL 許容でなければそのまま）</summary>
    private static Expression NonNullable(Expression expression, ref Expression? guard)
    {
        if (Nullable.GetUnderlyingType(expression.Type) is not { } underlying)
        {
            return expression;
        }

        // 持ち上げた変換（(long?)x.Col）は、変換の前の列を .Value 越しに変換する（((long)x.Col.Value)）
        var source =
            expression is UnaryExpression { NodeType: ExpressionType.Convert } lifted
            && Nullable.GetUnderlyingType(lifted.Operand.Type) is not null
                ? lifted.Operand
                : expression;
        var notNull = Expression.NotEqual(source, Expression.Constant(null, source.Type));
        guard = guard is null ? notNull : Expression.AndAlso(guard, notNull);
        Expression value = Expression.Property(source, nameof(Nullable<int>.Value));

        return value.Type == underlying ? value : Expression.Convert(value, underlying);
    }

    /// <summary>object.Equals(object)（C# が Nullable と参照型の受け手の Equals((object)v) に書くメソッド）</summary>
    private static readonly MethodInfo ObjectEquals = typeof(object).GetMethod(
        nameof(Equals),
        [typeof(object)]
    )!;

    /// <summary>既定でない比較器（か比較器なし）の HashSet の Contains（捕捉した変数）</summary>
    private static Expression ComparerSetContains(
        IReadOnlyList<object?> items,
        Type operandType,
        Expression column,
        bool withComparer
    )
    {
        var setType = typeof(HashSet<>).MakeGenericType(operandType);
        var comparerType = typeof(IEqualityComparer<>).MakeGenericType(operandType);
        var set = setType
            .GetConstructor([comparerType])!
            .Invoke([
                Activator.CreateInstance(
                    typeof(TranslatorParityBindingComparer<>).MakeGenericType(operandType)
                ),
            ]);
        var add = setType.GetMethod(nameof(HashSet<int>.Add))!;

        foreach (var item in items)
        {
            add.Invoke(set, [item]);
        }

        // 比較器を渡さない形は、比較器の HashSet が持つ要素（比較器で重なる要素は 1 つ）をそのまま持つ HashSet（比較器を見ずに要素の IN に
        // した形の写し）
        if (!withComparer)
        {
            set = setType
                .GetConstructor([typeof(IEnumerable<>).MakeGenericType(operandType)])!
                .Invoke([set]);
        }

        return Expression.Call(
            CapturedField(set, setType),
            setType.GetMethod(nameof(HashSet<int>.Contains), [operandType])!,
            column
        );
    }

    /// <summary>
    /// 要素ごとに、列と要素を C# の 2 項の昇格でそろえた型で比べた等値の OR（要素の静的な型が object の並びを、要素ごとの型のまま値で比べた形の
    /// 写し。SQL Server は bigint の列と float の値を float で比べる）
    /// </summary>
    private static Expression PerElementEquals(
        IReadOnlyList<object?> items,
        Expression column,
        bool asDouble = false
    )
    {
        var columnType = Nullable.GetUnderlyingType(column.Type) ?? column.Type;
        Expression body = Expression.Constant(false);

        foreach (var item in items)
        {
            Expression equal;

            if (item is null)
            {
                equal = Nullable.GetUnderlyingType(column.Type) is not null
                    ? Expression.Equal(column, Expression.Constant(null, column.Type))
                    : Expression.Constant(false);
            }
            else
            {
                // asDouble：数の列と数の要素を、要素を double（REAL）へ丸めた値で丸めずに比べる（SQLite が INTEGER と REAL・数の TEXT を比べる形の写し。
                // ulong の要素は EF Core の SQLite プロバイダが long へ写して送るので long として読む）
                var numeric =
                    asDouble && item is not (bool or DateTime) && columnType != typeof(bool);
                var promoted = typeof(Nullable<>).MakeGenericType(
                    numeric ? typeof(decimal) : Promote(columnType, item.GetType())
                );
                var operand = numeric
                    ? item is ulong unsigned
                        ? (decimal)unchecked((long)unsigned)
                        : ExactDecimal((double)ConvertTo(item, typeof(double))!)
                    : ConvertTo(item, Nullable.GetUnderlyingType(promoted)!);
                equal = Expression.Equal(
                    Expression.Convert(column, promoted),
                    Expression.Constant(operand, promoted)
                );
            }

            body = Expression.OrElse(body, equal);
        }

        return body;
    }

    /// <summary>要素を列の側の式の型へ変換した型つきの並びの Contains（変換できない要素は <see cref="OverflowException"/> を投げる）</summary>
    /// <param name="items">要素</param>
    /// <param name="count">値の並びの形</param>
    /// <param name="column">比べる列の側の式</param>
    /// <param name="elementType">要素を変換する型</param>
    /// <param name="truncate">整数の型へ小数部を 0 の向きへ切り捨てて変換するか（偽なら偶数への四捨五入）</param>
    private static Expression ToColumnContains(
        IReadOnlyList<object?> items,
        string count,
        Expression column,
        Type elementType,
        bool truncate = false
    )
    {
        var element = Nullable.GetUnderlyingType(elementType) ?? elementType;
        var columnType = Nullable.GetUnderlyingType(column.Type) ?? column.Type;
        var target = Promote(columnType, element);
        var operandType = target.IsValueType ? typeof(Nullable<>).MakeGenericType(target) : target;

        return CapturedContains(
            [
                .. items.Select(item =>
                    ConvertTo(
                        ConvertTo(truncate ? TruncatedFor(item, element) : item, element),
                        target
                    )
                ),
            ],
            operandType,
            count,
            Captured,
            column.Type == operandType ? column : Expression.Convert(column, operandType)
        );
    }

    /// <summary>
    /// 整数の型へ変換する小数の値の小数部を 0 の向きへ切り捨てた値（整数の型でない変換先と、小数でない値はそのまま。Npgsql が整数の型へ書く
    /// <c>CreateChecked</c> の写し）
    /// </summary>
    /// <param name="value">要素</param>
    /// <param name="target">変換先の型</param>
    private static object? TruncatedFor(object? value, Type target) =>
        target == typeof(long)
        || target == typeof(int)
        || target == typeof(short)
        || target == typeof(byte)
        || target == typeof(sbyte)
        || target == typeof(ushort)
        || target == typeof(uint)
        || target == typeof(ulong)
            ? value switch
            {
                decimal number => decimal.Truncate(number),
                double number => Math.Truncate(number),
                float number => MathF.Truncate(number),
                _ => value,
            }
            : value;

    /// <summary>double の値をちょうど同じ decimal にする（整数の double は桁を落とさずに写す。decimal への明示の変換は 15 桁へ丸める）</summary>
    private static decimal ExactDecimal(double value) =>
        Math.Floor(value) == value && Math.Abs(value) < 7.9e28
            ? (decimal)new System.Numerics.BigInteger(value)
            : (decimal)value;

    /// <summary>要素の静的な型が object の並び（List&lt;object&gt; か object[]）の Contains（列は object へ箱に入れる）</summary>
    private static Expression BoxedContains(
        IReadOnlyList<object?> items,
        string count,
        Expression column
    )
    {
        var boxed = Expression.Convert(column, typeof(object));

        if (count == List)
        {
            var list = new List<object?>(items);

            return Expression.Call(
                CapturedField(list, typeof(List<object?>)),
                typeof(List<object?>).GetMethod(nameof(List<object>.Contains), [typeof(object)])!,
                boxed
            );
        }

        return Expression.Call(
            EnumerableContains.MakeGenericMethod(typeof(object)),
            CapturedField(items.ToArray(), typeof(object[])),
            boxed
        );
    }

    /// <summary>整数の値の decimal を、どの整数の行とも等しくない値（0.5 を足した値）へずらす（ほかの値はそのまま）</summary>
    private static object? TextualDecimal(object? value) =>
        value is decimal number && number == decimal.Truncate(number) ? number + 0.5m : value;

    /// <summary>
    /// 値を、比べると数として同じでも実行時の型の違う値にする（int は long・long は int〔入らなければ decimal〕・uint は long・ulong は decimal・
    /// decimal は long〔整数で入れば〕か double・double は decimal・bool は 0 / 1 の int・値オブジェクトは中の値）。日時と文字列は違う型にしない
    /// （作らない形の宣言 boxed-datetime-other-type・boxed-string-other-type）
    /// </summary>
    private static object? OtherTypeOf(object? value) =>
        value switch
        {
            null => null,
            Vo.IValueObjectCore valueObject => valueObject.UnderlyingValue,
            int number => (long)number,
            long number => number is >= int.MinValue and <= int.MaxValue
                ? (object)(int)number
                : (object)(decimal)number,
            uint number => (long)number,
            ulong number => (decimal)number,
            decimal number => number == decimal.Truncate(number)
            && number is >= long.MinValue and <= long.MaxValue
                ? (object)(long)number
                : (object)(double)number,
            double number => (decimal)number,
            bool flag => flag ? 1 : 0,
            DateTime day => day,
            string text => text,
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
        };

    // ===== 値オブジェクトの列 =====

    /// <summary>
    /// 値オブジェクトの列の述語（値オブジェクトのフィクスチャのエンティティの列と、値のプールの値から作った値オブジェクトを、値オブジェクトの
    /// 演算子・Equals・コレクションの Contains で比べる。C# が書く形のまま：演算子は基底の型のメソッドで変換を挟まない）
    /// </summary>
    private static LambdaExpression BuildValueObjectPredicate(
        TranslatorParityBinding row,
        Func<object, object>? single,
        Func<object, object>? element,
        BindingVariant variant
    )
    {
        var levels = row.Levels;
        var parameter = Expression.Parameter(typeof(Vo.ProbeEntity), "x");
        var column = Expression.Property(parameter, PropertyOf(row.ColumnType));
        var valueObjectType = column.Type;
        var underlying = valueObjectType.GetProperty(nameof(Vo.RatioValue.Value))!.PropertyType;
        var raw = PoolValueOf(row.ColumnType, levels[ValuePool], levels[DateTimeKind]);
        raw = raw is null ? null : ConvertTo(raw, underlying);
        Expression? guard = null;
        Expression body;

        if (levels[ValueCount] == Single)
        {
            raw = raw is null || single is null ? raw : single(raw);
            var value = ValueExpression(
                ValueObjectOf(valueObjectType, raw),
                valueObjectType,
                levels[ValueShape]
            );

            switch (levels[Comparison])
            {
                case EqualsMethod:
                    guard = ValueObjectNotNull(column);
                    body = Expression.Call(
                        column,
                        valueObjectType.GetMethod(nameof(Equals), [valueObjectType])!,
                        value
                    );
                    break;

                case EqualsObject:
                    guard = ValueObjectNotNull(column);
                    body = Expression.Call(
                        column,
                        ObjectEquals,
                        Expression.Convert(value, typeof(object))
                    );
                    break;

                default:
                    var (nodeType, operatorName) = levels[Comparison] switch
                    {
                        "equal" => (ExpressionType.Equal, "op_Equality"),
                        "not-equal" => (ExpressionType.NotEqual, "op_Inequality"),
                        "less" => (ExpressionType.LessThan, "op_LessThan"),
                        LessOrEqual => (ExpressionType.LessThanOrEqual, "op_LessThanOrEqual"),
                        Greater => (ExpressionType.GreaterThan, "op_GreaterThan"),
                        "greater-or-equal" => (
                            ExpressionType.GreaterThanOrEqual,
                            "op_GreaterThanOrEqual"
                        ),
                        var other => throw new InvalidOperationException(
                            $"単一の値と比べ方 {other} は組まない"
                        ),
                    };
                    body = Expression.MakeBinary(
                        nodeType,
                        column,
                        value,
                        false,
                        ValueObjectOperator(valueObjectType, operatorName)
                    );
                    break;
            }
        }
        else
        {
            var raws = (
                levels[ValueShape] == JsonCollectionNull
                    ? new[] { raw, NextOf(raw), null }
                    : new[] { raw, NextOf(raw) }
            )
                .Select(item => element is null || item is null ? item : element(item))
                .ToList();
            var items = raws.Select(item => ValueObjectOf(valueObjectType, item)).ToList();
            var contains = levels[ValueShape] switch
            {
                ComparerSet => ComparerSetContains(
                    items,
                    valueObjectType,
                    column,
                    withComparer: variant != BindingVariant.WithoutComparer
                ),
                // 要素の型が object の並び：2 つ目の要素は値オブジェクトでない中の値（組み替えると、中の値から作った値オブジェクト）
                Boxed when variant is not BindingVariant.Unboxed => BoxedContains(
                    [items[0], raws[1]],
                    levels[ValueCount],
                    column
                ),
                Boxed => CapturedContains(
                    items,
                    valueObjectType,
                    levels[ValueCount],
                    Captured,
                    column
                ),
                var shape => CapturedContains(
                    items,
                    valueObjectType,
                    levels[ValueCount],
                    shape,
                    column
                ),
            };

            body = levels[Comparison] switch
            {
                "in" => contains,
                "not-in" => Expression.Not(contains),
                var other => throw new InvalidOperationException(
                    $"リストと比べ方 {other} は組まない"
                ),
            };
        }

        return Expression.Lambda(guard is null ? body : Expression.AndAlso(guard, body), parameter);
    }

    /// <summary>値から値オブジェクトを作る（null は null。値オブジェクトの Create を通す）</summary>
    private static object? ValueObjectOf(Type valueObjectType, object? raw) =>
        raw is null
            ? null
            : valueObjectType
                .GetMethod(
                    nameof(Vo.RatioValue.Create),
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy,
                    [raw.GetType()]
                )!
                .Invoke(null, [raw]);

    /// <summary>値オブジェクトの基底の型が宣言する、値オブジェクトどうしの演算子のメソッド（利用者が足した内包型の値との演算子を選ばない）</summary>
    private static MethodInfo ValueObjectOperator(Type valueObjectType, string name) =>
        valueObjectType
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Single(method =>
                method.Name == name
                && method.DeclaringType != valueObjectType
                && method
                    .GetParameters()
                    .All(parameter => parameter.ParameterType.IsAssignableFrom(valueObjectType))
            );

    /// <summary>値オブジェクトの列が null でない条件（<c>x.Col != null</c>。C# が書く値オブジェクトの演算子のまま）</summary>
    private static Expression ValueObjectNotNull(MemberExpression column) =>
        Expression.MakeBinary(
            ExpressionType.NotEqual,
            column,
            Expression.Constant(null, column.Type),
            false,
            ValueObjectOperator(column.Type, "op_Inequality")
        );

    /// <summary>
    /// 値の式を組む形（値の側の縮める変換を式に書かない組み立て＝変換を外した形と、変換した値を変えて比べる形は、捕捉した変数として組む）
    /// </summary>
    private static string CapturedIfCast(string shape) => shape == NarrowingCast ? Captured : shape;

    /// <summary>値の並び（List か配列）を値の形で組み、列を含むかを問う式</summary>
    private static Expression CapturedContains(
        IReadOnlyList<object?> items,
        Type operandType,
        string count,
        string shape,
        Expression column
    )
    {
        if (count == List && shape == ImmutableArrayShape)
        {
            var elementList = (IList)
                Activator.CreateInstance(typeof(List<>).MakeGenericType(operandType))!;

            foreach (var item in items)
            {
                elementList.Add(item);
            }

            var immutable = typeof(System.Collections.Immutable.ImmutableArray)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(method =>
                    method.Name == nameof(System.Collections.Immutable.ImmutableArray.CreateRange)
                    && method.GetParameters() is [{ ParameterType.IsGenericType: true } parameter]
                    && parameter.ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                )
                .MakeGenericMethod(operandType)
                .Invoke(null, [elementList])!;
            var immutableType = immutable.GetType();

            return Expression.Call(
                CapturedField(immutable, immutableType),
                immutableType.GetMethod(
                    nameof(System.Collections.Immutable.ImmutableArray<int>.Contains),
                    [operandType]
                )!,
                column
            );
        }

        if (count == List)
        {
            var listType = typeof(List<>).MakeGenericType(operandType);
            var list = (IList)Activator.CreateInstance(listType)!;

            foreach (var item in items)
            {
                list.Add(item);
            }

            return Expression.Call(
                ValueExpression(list, listType, shape),
                listType.GetMethod(nameof(List<int>.Contains), [operandType])!,
                column
            );
        }

        var array = System.Array.CreateInstance(operandType, items.Count);

        for (var index = 0; index < items.Count; index++)
        {
            array.SetValue(items[index], index);
        }

        return Expression.Call(
            EnumerableContains.MakeGenericMethod(operandType),
            ValueExpression(array, array.GetType(), shape),
            column
        );
    }

    /// <summary>
    /// 要素ごとに値の側の縮める変換を書いた並び（<c>new List&lt;int?&gt; { (int)r0, (int)r1 }</c>・<c>new int?[] { … }</c>。r は捕捉した double）が、
    /// 列を含むかを問う式
    /// </summary>
    private static Expression CastElementsContains(
        IReadOnlyList<object> sources,
        Type castType,
        Type operandType,
        string count,
        Expression column
    )
    {
        var elements = sources
            .Select(source =>
            {
                Expression cast = Expression.Convert(
                    CapturedField(source, typeof(double)),
                    castType
                );

                return cast.Type == operandType ? cast : Expression.Convert(cast, operandType);
            })
            .ToList();

        if (count == List)
        {
            var listType = typeof(List<>).MakeGenericType(operandType);

            return Expression.Call(
                Expression.ListInit(Expression.New(listType), elements),
                listType.GetMethod(nameof(List<int>.Contains), [operandType])!,
                column
            );
        }

        return Expression.Call(
            EnumerableContains.MakeGenericMethod(operandType),
            Expression.NewArrayInit(operandType, elements),
            column
        );
    }

    /// <summary>リスト・配列の 2 つ目の要素（同じ形の値を 1 単位ずらす：日時は 1 日〔最後の日なら前の日〕・数は 1・文字列は最後の文字を次の文字へ）</summary>
    private static object? NextOf(object? value) =>
        value switch
        {
            // null の値（値オブジェクトの型の null）の並びは null の 2 つ
            null => null,
            DateTime day when day.Date < DateTime.MaxValue.Date => day.AddDays(1),
            DateTime day => day.AddDays(-1),
            int number => number + 1,
            long number => number + 1,
            // 符号なしの型の最大は 1 つ前へずらす（足すと 0 へ折り返す）
            uint number => number == uint.MaxValue ? number - 1 : number + 1,
            ulong number => number == ulong.MaxValue ? number - 1 : number + 1,
            decimal number => number + 1m,
            double number => number + 1d,
            bool flag => !flag,
            // 文字列は最後の文字を次の文字にする（長さ・先頭の文字の並び・ASCII の外の文字を含むかを保つ）
            string text => text[..^1] + (char)(text[^1] + 1),
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
        };

    /// <summary>Enumerable.Contains(IEnumerable&lt;T&gt;, T)</summary>
    private static readonly MethodInfo EnumerableContains = typeof(Enumerable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method =>
            method.Name == nameof(Enumerable.Contains) && method.GetParameters().Length == 2
        );

    /// <summary>EF.Parameter&lt;T&gt;(T)（値を 1 本のパラメータで送らせる EF Core の関数。クライアントで呼ぶと例外になる）</summary>
    private static readonly MethodInfo EfParameter = typeof(EF).GetMethod(nameof(EF.Parameter))!;

    /// <summary>
    /// C# で評価する形の述語（<c>EF.Parameter(v)</c> を <c>v</c> に置き換える。EF.Parameter はクエリの中だけの印で、クライアントで呼ぶと例外になる）
    /// </summary>
    /// <remarks>
    /// <para>C# の答え（読み戻した全行へ述語を当てた評価）と既知の失敗の写しの評価は、実装先へ渡す述語でなくこの形をコンパイルする。</para>
    /// </remarks>
    /// <param name="predicate">述語</param>
    public static LambdaExpression ForCSharp(LambdaExpression predicate) =>
        (LambdaExpression)new EfParameterRemover().Visit(predicate);

    /// <summary>EF.Parameter の呼び出しを引数そのものに置き換える</summary>
    private sealed class EfParameterRemover : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            node.Method.IsGenericMethod && node.Method.GetGenericMethodDefinition() == EfParameter
                ? Visit(node.Arguments[0])
                : base.VisitMethodCall(node);
    }

    /// <summary>Enumerable.Select(IEnumerable&lt;TSource&gt;, Func&lt;TSource, TResult&gt;)</summary>
    private static readonly MethodInfo EnumerableSelect = typeof(Enumerable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method =>
            method.Name == nameof(Enumerable.Select)
            && method.GetParameters()[1].ParameterType.GetGenericTypeDefinition() == typeof(Func<,>)
        );

    /// <summary>捕捉した変数（C# のコンパイラがクロージャのフィールドとして書く形）</summary>
    private static MemberExpression CapturedField(object? value, Type type) =>
        Expression.Field(
            Expression.Constant(
                Activator.CreateInstance(
                    typeof(TranslatorParityBindingBox<>).MakeGenericType(type),
                    value
                )
            ),
            nameof(TranslatorParityBindingBox<int>.Value)
        );

    /// <summary>値の側の式（捕捉した変数・定数・メソッド呼び出し・ラムダを含む式）</summary>
    private static Expression ValueExpression(object? value, Type type, string shape) =>
        shape switch
        {
            Captured => CapturedField(value, type),
            Constant => Expression.Constant(value, type),
            MethodCall => Expression.Call(
                typeof(TranslatorParityBindingValues)
                    .GetMethod(nameof(TranslatorParityBindingValues.Same))!
                    .MakeGenericMethod(type),
                Expression.Constant(value, type)
            ),
            Lambda => LambdaExpressionOf(value, type),
            JsonCollection or JsonCollectionNull => Expression.Call(
                EfParameter.MakeGenericMethod(type),
                CapturedField(value, type)
            ),
            // char に入らない値（既知の失敗の写しが DB の受け取った形へ変えた値）は捕捉した値のまま比べる
            ImplicitChar
                when Convert.ToInt64(value, CultureInfo.InvariantCulture)
                    is >= char.MinValue
                        and <= char.MaxValue => Expression.Convert(
                CapturedField(
                    (char)Convert.ToInt32(value, CultureInfo.InvariantCulture),
                    typeof(char)
                ),
                type
            ),
            ImplicitChar => CapturedField(value, type),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };

    /// <summary>
    /// ラムダを含む値の式：リストは <c>captured.Select(p =&gt; p).ToList()</c>、配列は <c>captured.Select(p =&gt; p).ToArray()</c>、単一の値は
    /// 値 1 つの捕捉したリストの <c>captured.Select(p =&gt; p).First()</c>（集計 <c>Max(p =&gt; p)</c> は作らない＝作らない形の宣言
    /// <c>lambda-aggregate-over-captured-collection</c>）
    /// </summary>
    private static Expression LambdaExpressionOf(object? value, Type type)
    {
        if (type.IsArray)
        {
            var element = type.GetElementType()!;

            return Expression.Call(
                typeof(Enumerable)
                    .GetMethod(nameof(Enumerable.ToArray))!
                    .MakeGenericMethod(element),
                SelectIdentity(CapturedField(value, type), element)
            );
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var element = type.GetGenericArguments()[0];

            return Expression.Call(
                typeof(Enumerable).GetMethod(nameof(Enumerable.ToList))!.MakeGenericMethod(element),
                SelectIdentity(CapturedField(value, type), element)
            );
        }

        var listType = typeof(List<>).MakeGenericType(type);
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(value);

        return Expression.Call(
            typeof(Enumerable)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(method =>
                    method.Name == nameof(Enumerable.First) && method.GetParameters().Length == 1
                )
                .MakeGenericMethod(type),
            SelectIdentity(CapturedField(list, listType), type)
        );
    }

    /// <summary><c>source.Select(p =&gt; p)</c></summary>
    private static MethodCallExpression SelectIdentity(Expression source, Type element)
    {
        var p = Expression.Parameter(element, "p");

        return Expression.Call(
            EnumerableSelect.MakeGenericMethod(element, element),
            source,
            Expression.Lambda(p, p)
        );
    }

    /// <summary>リストの要素を昇格した型の値にする（C# の暗黙の数値の変換と同じ値）</summary>
    private static object? ConvertTo(object? value, Type target) =>
        value is null || value.GetType() == target
            ? value
            : Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
}
