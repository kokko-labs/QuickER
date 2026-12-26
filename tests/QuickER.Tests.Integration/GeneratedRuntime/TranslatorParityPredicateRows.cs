using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Linq.Expressions;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>述語の表の行の入力（対象の表と述語）</summary>
public abstract record TranslatorParityPredicate;

/// <summary>probes の述語（シードは <see cref="TranslatorParityRuntimeTestsBase"/> の probes のシード）</summary>
/// <param name="Predicate">述語</param>
public sealed record ProbePredicate(Expression<Func<ProbeEntity, bool>> Predicate)
    : TranslatorParityPredicate;

/// <summary>
/// probes の並び替え（述語で絞った行を、キーで並べ、同じキーの行は probe_id の昇順に並べる。シードは probes のシード）。期待は C# の
/// <c>OrderBy</c>（<c>OrderByDescending</c>）と <c>ThenBy(probe_id)</c> で、並びまで比べる
/// </summary>
/// <param name="Predicate">述語</param>
/// <param name="Key">並び替えのキー</param>
/// <param name="Descending">降順か</param>
/// <param name="Include">
/// 子の probe_notes を Include して読むか（SQL Server の QuickER 版は FOR JSON の経路を通る＝選択リストの別名と並び替えの列の名前がぶつかる形）。
/// 真なら、行の前に probe_notes のシードを入れ、読み戻した子もシードと比べる
/// </param>
/// <param name="Take">並べた後に取る行の数（null なら全部。Take は並びの先頭の何行を返すかを変えるので、並び替えの誤りが違う行になって表れる）</param>
/// <param name="BulkInsertNotes">
/// probe_notes のシードを BulkInsertAsync で入れるか（<c>[</c> で始まる列名 <c>[memo</c> を SqlBulkCopy に通す。偽なら 1 行ずつ InsertAsync）
/// </param>
/// <param name="Skip">並べた後に飛ばす行の数（null なら飛ばさない。Take と同じく、並びの誤りが違う行になって表れる）</param>
/// <param name="ThenKey">2 本目の並び替えのキー（昇順。null なら無し。1 本目のキーが同じ行の並びを決める）</param>
/// <param name="First">FirstOrDefaultAsync で先頭の 1 行だけを読むか（期待は並びの先頭の 1 行）</param>
public sealed record OrderedProbePredicate(
    Expression<Func<ProbeEntity, bool>> Predicate,
    Expression<Func<ProbeEntity, object?>> Key,
    bool Descending,
    bool Include = false,
    int? Take = null,
    bool BulkInsertNotes = false,
    int? Skip = null,
    Expression<Func<ProbeEntity, object?>>? ThenKey = null,
    bool First = false
) : TranslatorParityPredicate;

/// <summary>
/// small_child の述語（<c>big_parent_id</c> が NULL 許容の int。シードは親 3 行と子 4 行＝外部キー 1・1・2・NULL）
/// </summary>
/// <param name="Predicate">述語</param>
public sealed record SmallChildPredicate(Expression<Func<SmallChildEntity, bool>> Predicate)
    : TranslatorParityPredicate;

/// <summary>
/// big_parent の述語（主キー <c>id</c> が bigint。シードは <see cref="TranslatorParityRuntimeTestsBase.WideBigParents"/>＝
/// <c>long</c> の上限と下限・整数部が 16 桁を超える値を持つ）
/// </summary>
/// <param name="Predicate">述語</param>
public sealed record BigParentPredicate(Expression<Func<BigParentEntity, bool>> Predicate)
    : TranslatorParityPredicate;

/// <summary>
/// probes の述語で、整数部の桁の大きい行も比べるもの（シードは probes のシードに
/// <see cref="TranslatorParityRuntimeTestsBase.WideProbes"/> の行を足したもの＝<c>probe_id</c> が int の上限と下限）
/// </summary>
/// <param name="Predicate">述語</param>
/// <param name="BulkInsert">
/// 足す行を QuickER 版の BulkInsertAsync で入れるか（SQL Server は SqlBulkCopy が列名 <c>x]y</c>・<c>group</c> の対応付けを通る。偽なら 1 行ずつ InsertAsync。
/// EF Core 版の基底は読まない）
/// </param>
public sealed record WideProbePredicate(
    Expression<Func<ProbeEntity, bool>> Predicate,
    bool BulkInsert = false
) : TranslatorParityPredicate;

/// <summary>
/// 値オブジェクトのフィクスチャ（<c>TranslatorParityVoFixture</c>）の probes の述語（同じ DB の probes を値オブジェクトの列として読む。
/// シードは probes のシードを値オブジェクトへ写したもの）。EF Core 版の生成物は値オブジェクトを持たないので、EF Core 版の基底は流さない
/// </summary>
/// <param name="Predicate">述語</param>
public sealed record ValueObjectProbePredicate(Expression<Func<Vo.ProbeEntity, bool>> Predicate)
    : TranslatorParityPredicate;

/// <summary>
/// probes のシードに名前つきのシードの組（<see cref="TranslatorParityPredicateRows.SeedSet"/>）を足して比べる probes の述語
/// （組の行の <c>probe_id</c> は 100 以上で、probes のシードと整数部の大きい probes の行とぶつけない）
/// </summary>
/// <param name="Predicate">述語</param>
/// <param name="Seed">シードの組の名前</param>
public sealed record SeededProbePredicate(
    Expression<Func<ProbeEntity, bool>> Predicate,
    string Seed
) : TranslatorParityPredicate;

/// <summary>
/// 翻訳器の一致の述語の表：1 行＝1 つの述語。基底の <see cref="TranslatorParityRuntimeTestsBase.Predicate_MatchesCSharp"/> が、
/// 3 つの実装先（SQL Server・SQLite・インメモリ）で、同じ実装先から読み戻した全行へ C# のラムダを当てた結果と比べる
/// </summary>
/// <remarks>
/// <para>
/// 行は式の翻訳の NULL の補償の形ごとに並べる：値の側が null の <c>==</c> / <c>!=</c>（左右・リテラル・変数・null を返す呼び出し）、
/// 列側の <c>!=</c>、列どうし、否定の反転、否定の深さ（式の木で <c>Expression.Not</c> を重ねる＝C# のコンパイラは
/// <c>!!x</c> を畳むので書けない）、IN / NOT IN（null の要素・全 null・空・配列・List・null 許容の int）、OR、
/// NULL 許容の decimal、値引数の文字列一致、bool 列。
/// </para>
/// <para>
/// NULL 許容の列の順序比較の否定（ガードなしの <c>!(x.Amount &gt; v)</c>）は、C# の持ち上げた比較が NULL の側で偽なので、
/// NULL の行を含む。行は値・null の変数・値が左・列どうし・二重否定の形を持つ（札 <c>m6-negated-ordering</c>）。組み立てた条件の
/// 全体の否定（<c>!(x.Amount &gt; v &amp;&amp; c)</c>）は対照で、QuickER 版は否定を中へ押し下げないので割れる（docs/code-generation-queries.ja.md「NULL の補償」の
/// 既知の割り切り）。値の束縛の生成の表はこの形を作らない（作らない形の宣言 <c>nullable-column-negated-ordering</c>）。
/// </para>
/// <para>
/// 文字列一致のパターンが null の検査は、C# が評価しない右の項と、列を読まない条件の <c>test ? a : b</c> が選ばない枝を見ない（札 <c>m6-string-match-guard</c>）。行は null なら絞らない
/// 書き方・null でないときだけ絞る書き方（括弧の有無）・IsNullOrEmpty の形・列を読む左の項が短絡で決まる形（左結合の OR・否定した AND）・条件演算子の枝で、パターンの値が null のときと null でないときを持つ。
/// C# 自身が null のパターンで投げる形（短絡の無い形・確かめを右に置いた形の null）は、判定役が C# の例外を比べないので行にせず、投げるかどうかを C# と比べる単体の表
/// （QuickER.Tests の <c>QueryStringMatchGuardTests</c>）が持つ。
/// </para>
/// <para>
/// 列どうしの比較（name と group）は、NULL の 4 つの組（両方 NULL・片側だけ NULL の 2 通り・両方非 NULL の同値と異値）を
/// probes のシードが持つことを前提にする（id 1＝異値、id 10＝name だけ NULL、id 11＝同値、ほかは group が NULL）。
/// </para>
/// </remarks>
public static class TranslatorParityPredicateRows
{
    /// <summary>
    /// DateTime の列と比べる DateTimeOffset の値（行 <c>column-datetime-to-offset-greater-or-equal</c>。C# は列の値を実行する機械の時差の
    /// DateTimeOffset にして比べる）
    /// </summary>
    public static readonly DateTimeOffset ColumnOffsetInstantUtc = new(
        2024,
        1,
        15,
        2,
        0,
        0,
        TimeSpan.Zero
    );

    /// <summary>述語の表</summary>
    public static ScenarioTable<TranslatorParityPredicate> Table { get; } = Build();

    /// <summary>表の Id（Theory のデータ）</summary>
    public static TheoryData<string> Ids() => Table.Ids();

    private const string ComparerStaticEnumerableContains = "comparer-static-enumerable-contains";
    private const string ComparerArrayExtensionContains = "comparer-array-extension-contains";
    private const string ComparerSortedSetContains = "comparer-sorted-set-contains";
    private const string ComparerImmutableSetContains = "comparer-immutable-set-contains";
    private const string ComparerDictionaryKeysContains = "comparer-dictionary-keys-contains";
    private const string ComparerSetNotContains = "comparer-set-not-contains";
    private const string ComparerOrdinalStringSetContains = "comparer-ordinal-string-set-contains";
    private const string ComparerDefaultStringSortedSetContains =
        "comparer-default-string-sorted-set-contains";

    /// <summary>3 つめの引数が比較器でない静的な Contains の行（QuickER 版の翻訳器が翻訳できない式として断る）</summary>
    public const string StaticContainsNonComparerThirdArgument =
        "static-contains-non-comparer-third-argument";

    /// <summary>値オブジェクトの部分クラスに手書きした順序の演算子の行（QuickER 版の翻訳器が名指しして断る）</summary>
    public const string ValueObjectUserLessOperator = "vo-name-user-less-operator";

    /// <summary>値オブジェクトの列に手書きした operator ! の行（QuickER 版の翻訳器が名指しして断る＝4XT7）</summary>
    public const string ValueObjectUserNotOperator = "vo-is-active-user-not-operator";

    /// <summary>既定でない比較器でつながる Contains の行（QuickER 版の翻訳器が比較器の型を名指しして断る＝4XT3）</summary>
    public static IReadOnlyList<string> ComparerRefusedRowIds =>
        [
            ComparerStaticEnumerableContains,
            ComparerArrayExtensionContains,
            ComparerSortedSetContains,
            ComparerImmutableSetContains,
            ComparerDictionaryKeysContains,
            ComparerSetNotContains,
            ComparerOrdinalStringSetContains,
            ComparerDefaultStringSortedSetContains,
            ComparerReadOnlySetContains,
            ComparerReadOnlyDictionaryKeysContains,
            ComparerSortedListKeysContains,
            ComparerSortedSetViewContains,
            ComparerInterfaceSetContains,
            ComparerStaticSetContains,
        ];

    private const string ComparerStaticSetContains = "comparer-static-set-contains";

    private const string ComparerReadOnlySetContains = "comparer-readonly-set-contains";
    private const string ComparerReadOnlyDictionaryKeysContains =
        "comparer-readonly-dictionary-keys-contains";
    private const string ComparerSortedListKeysContains = "comparer-sorted-list-keys-contains";
    private const string ComparerSortedSetViewContains = "comparer-sorted-set-view-contains";
    private const string ComparerInterfaceSetContains = "comparer-interface-set-contains";

    /// <summary>値の位置に置く「評価すると null になる」メソッド呼び出し（式の木の評価を通る）</summary>
    private static string? ResolveMissing() => null;

    /// <summary>
    /// 述語の本体を <paramref name="times"/> 回だけ明示的な単項 Not で包んだ述語を返す
    /// （<c>!!x</c> と書くと C# のコンパイラが畳むので、木の形をここで決める）
    /// </summary>
    private static Expression<Func<T, bool>> Negate<T>(
        Expression<Func<T, bool>> predicate,
        int times
    )
    {
        Expression body = predicate.Body;

        for (var index = 0; index < times; index++)
        {
            body = Expression.Not(body);
        }

        return Expression.Lambda<Func<T, bool>>(body, predicate.Parameters);
    }

    /// <summary>
    /// 本体が AndAlso の述語の右の項を <paramref name="times"/> 回だけ明示的な単項 Not で包んだ述語を返す（ガードの後ろの否定の深さ）
    /// </summary>
    private static Expression<Func<T, bool>> NegateRight<T>(
        Expression<Func<T, bool>> predicate,
        int times
    )
    {
        var body = (BinaryExpression)predicate.Body;
        Expression right = body.Right;

        for (var index = 0; index < times; index++)
        {
            right = Expression.Not(right);
        }

        return Expression.Lambda<Func<T, bool>>(
            Expression.AndAlso(body.Left, right),
            predicate.Parameters
        );
    }

    private static ScenarioRow<TranslatorParityPredicate> Probe(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate
    ) => new(id, null, description, new ProbePredicate(predicate));

    private static ScenarioRow<TranslatorParityPredicate> SmallChild(
        string id,
        string description,
        Expression<Func<SmallChildEntity, bool>> predicate
    ) => new(id, null, description, new SmallChildPredicate(predicate));

    private static ScenarioRow<TranslatorParityPredicate> BigParent(
        string id,
        string description,
        Expression<Func<BigParentEntity, bool>> predicate
    ) => new(id, null, description, new BigParentPredicate(predicate));

    private static ScenarioRow<TranslatorParityPredicate> ValueObjectProbe(
        string id,
        string description,
        Expression<Func<Vo.ProbeEntity, bool>> predicate
    ) => new(id, null, description, new ValueObjectProbePredicate(predicate));

    private static ScenarioRow<TranslatorParityPredicate> WideProbe(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate,
        bool bulkInsert = false
    ) => new(id, null, description, new WideProbePredicate(predicate, bulkInsert));

    private static ScenarioRow<TranslatorParityPredicate> Seeded(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate,
        string seed
    ) => new(id, null, description, new SeededProbePredicate(predicate, seed));

    /// <summary>照合順序で重みの無い文字と ASCII の外の空白類の値を持つシードの組の名前（5S2T13）</summary>
    public const string WhitespaceCollationSeed = "whitespace-collation";

    /// <summary>ソフトハイフン・合成と分解・大文字小文字だけが違う名前を持つシードの組の名前（5S2T10・Q3）</summary>
    public const string StringEqualitySeed = "string-equality";

    /// <summary>
    /// 名前つきのシードの組（probes のシードに足す行。呼ぶたびに新しいインスタンスを返す）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="WhitespaceCollationSeed"/> は name・code（<c>nchar(10)</c>）・ansi（Unicode でない <c>varchar(20)</c>）に同じ値を書く：
    /// 照合順序で重みの無い文字だけの値（<see cref="TextEdges.CollationWeightlessCharacters"/>）・<c>char.IsWhiteSpace</c> が空白とみなす
    /// ASCII の外の文字だけの値（<see cref="TextEdges.NonAsciiWhiteSpaceCharacters"/>）・両方の混ざった値・普通の文字との混ざった値。
    /// <c>probe_id</c> は 100 から並べる。
    /// </para>
    /// <para>
    /// <see cref="StringEqualitySeed"/> は name と group を書く：name はソフトハイフンを挟んだ Alice（140）・合成済みの é の Café（141）・
    /// 分解した é の Café（142）・大文字だけの ALICE（143）、group はそれぞれ Alice・分解した é の Café・合成済みの é の Café・alice
    /// （列どうしの比べ方の行が、name と並べて比べる）。
    /// </para>
    /// </remarks>
    /// <param name="name">組の名前</param>
    public static IReadOnlyList<ProbeEntity> SeedSet(string name) =>
        name switch
        {
            WhitespaceCollationSeed => WhitespaceCollationValues()
                .Select(
                    (value, index) =>
                        new ProbeEntity
                        {
                            ProbeId = 100 + index,
                            Name = value,
                            Code = value,
                            Ansi = value,
                            IsActive = false,
                        }
                )
                .ToList(),
            StringEqualitySeed =>
            [
                new()
                {
                    ProbeId = 140,
                    Name = "Al" + TextEdges.SoftHyphen + "ice",
                    Group = "Alice",
                },
                new()
                {
                    ProbeId = 141,
                    Name = "Caf" + TextEdges.LatinSmallEAcute,
                    Group = "Caf" + TextEdges.LatinSmallEDecomposedAcute,
                },
                new()
                {
                    ProbeId = 142,
                    Name = "Caf" + TextEdges.LatinSmallEDecomposedAcute,
                    Group = "Caf" + TextEdges.LatinSmallEAcute,
                },
                new()
                {
                    ProbeId = 143,
                    Name = "ALICE",
                    Group = "alice",
                },
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "知らないシードの組"),
        };

    /// <summary>シードの組 <see cref="WhitespaceCollationSeed"/> の値（並びが <c>probe_id</c> を決める）</summary>
    private static IEnumerable<string> WhitespaceCollationValues() =>
        [
            .. TextEdges.CollationWeightlessCharacters,
            .. TextEdges.NonAsciiWhiteSpaceCharacters,
            TextEdges.RubleSign + TextEdges.NoBreakSpace,
            TextEdges.SoftHyphen + TextEdges.IdeographicSpace,
            TextEdges.GrinningFace + TextEdges.LineSeparator,
            "a" + TextEdges.SoftHyphen,
            TextEdges.NoBreakSpace + "a",
            "a" + TextEdges.RubleSign,
        ];

    private static ScenarioRow<TranslatorParityPredicate> OrderedProbe(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate,
        Expression<Func<ProbeEntity, object?>> key,
        bool descending,
        bool include = false,
        int? take = null,
        bool bulkInsertNotes = false,
        int? skip = null,
        Expression<Func<ProbeEntity, object?>>? thenKey = null,
        bool first = false
    ) =>
        new(
            id,
            null,
            description,
            new OrderedProbePredicate(
                predicate,
                key,
                descending,
                include,
                take,
                bulkInsertNotes,
                skip,
                thenKey,
                first
            )
        );

    /// <summary>指摘を直した行に分岐の軸の台帳の項目の札を付ける（3 回目の効果測定の記録 review-measure3-2026-11-26 の低の指摘は答えだけの項目）</summary>
    private static ScenarioRow<TranslatorParityPredicate> Ledgered(
        ScenarioRow<TranslatorParityPredicate> row,
        string itemId
    ) => row with { Tag = RowTag.Ledger(itemId) };

    /// <summary>P1（整数の列と REAL へ丸めると行に重なる decimal の値）の受け入れで足した行の札（台帳の答えだけの項目 p1）</summary>
    private static ScenarioRow<TranslatorParityPredicate> P1Ledgered(
        ScenarioRow<TranslatorParityPredicate> row
    ) => Ledgered(row, "p1");

    private static ScenarioTable<TranslatorParityPredicate> Build()
    {
        // 変数（クロージャの捕捉＝式の木では MemberExpression）で渡す値。リテラルの null とは木の形が違う
        string? missing = null;
        int? missingNumber = null;
        var name = "Alice";
        // name と同じインスタンス・内容の同じ別のインスタンス・string でない値（object との == は参照の比較）
        object sameNameBoxed = name;
        object otherNameBoxed = new string(name.AsSpan());
        object boxedInt = 5;
        const int outsideNumber = -1;
        var boxedNumber = outsideNumber;
        var names = new List<string?> { "Alice", "label" };
        var namesWithNull = new List<string?> { "Alice", null };
        var onlyNulls = new List<string?> { null, null };
        var oneNull = new List<string?> { null };
        var noNames = new List<string?>();
        var arrayWithNull = new string?[] { "Alice", null };
        var ids = new[] { 2, 4 };
        var noIds = Array.Empty<int>();
        var numbersWithNull = new List<int?> { 1, null, 3 };
        var longsBeyondInt = new List<long?> { 1, 3000000000L };
        var uintsBeyondInt = new List<uint> { 10u, 3000000000u };
        var finerThanCentisecond = new DateTime(2024, 1, 1, 10, 0, 0).AddTicks(1_200_001);
        var finerClock = new TimeSpan(0, 10, 0, 0, 120).Add(TimeSpan.FromTicks(1));
        var oneDay = TimeSpanEdges.OneDay;
        var negativeHour = TimeSpan.FromHours(-1);
        var clocksWithOutOfDay = new List<TimeSpan?> { oneDay, new TimeSpan(0, 10, 0, 0, 120) };
        var onlyOutOfDayClocks = new List<TimeSpan?> { oneDay, negativeHour };
        // probes の legacy_at（datetime）：id 1・2・3＝基準の値に .000・.003・.007（1/300 秒の 0・1・2 単位を読み戻した値）・
        // id 5＝翌日の 0 時・ほかは NULL。SQL Server は互換レベル 130 以上で 1 単位を .0033333、
        // 2 単位を .0066667 として datetime2 と比べるので、.003 と .0033333 の間・.0066667 と .007 の間の値（窓）を持つ
        var legacyBase = TranslatorParityRuntimeTestsBase.LegacyAtBase;
        var legacyReadBack = legacyBase.AddMilliseconds(3);
        var legacyBetweenReadBacks = legacyBase.AddMilliseconds(4);
        var legacyBeforeReadBack = legacyBase.AddTicks(
            DateTimeEdges.LegacyWindowBeforeReadBackTicks
        );
        var legacyMixed = new List<DateTime?>
        {
            legacyReadBack,
            legacyBetweenReadBacks,
            legacyBeforeReadBack,
        };
        // probes の small_at（smalldatetime）：id 1＝基準の 10:00・id 2＝10:01・id 3＝範囲の最後の値・id 5＝範囲の最初の値・
        // ほかは NULL。SQL Server は秒を 29.998 秒以下なら切り下げ、29.999 秒以上なら切り上げて分へ丸めるので、列の型で束縛すると
        // 10:00:30 は 10:01、10:00:29.998 は 10:00 として比べる。範囲の外の値は列の型で束縛すると例外になる
        var smallBase = TranslatorParityRuntimeTestsBase.SmallAtBase;
        var smallNextMinute = smallBase.AddMinutes(1);
        var smallHalfMinute = smallBase.AddSeconds(30);
        var smallPastLast = TranslatorParityRuntimeTestsBase.SmallAtLast.AddSeconds(30);
        var smallMixed = new List<DateTime?> { smallNextMinute, smallHalfMinute, smallPastLast };
        // probes の at_offset：id 1＝2024-01-01 05:00+09:00（12/31 20:00Z）・id 2＝2023-12-31 22:00-03:00（1/1 01:00Z）・
        // id 3＝2024-06-30 23:30Z・id 5＝2024-01-01 00:00+09:00（12/31 15:00Z）・ほかは NULL。局所の時刻の順と瞬間の順が逆の組を持つ
        var sameInstantAsFirstUtc = new DateTimeOffset(2023, 12, 31, 20, 0, 0, TimeSpan.Zero);
        var sameInstantAsSecondTokyo = new DateTimeOffset(
            2024,
            1,
            1,
            10,
            0,
            0,
            TimeSpan.FromHours(9)
        );
        var halfPastMidnightUtc = new DateTimeOffset(2024, 1, 1, 0, 30, 0, TimeSpan.Zero);
        var offsetsMixed = new List<DateTimeOffset?>
        {
            sameInstantAsFirstUtc,
            sameInstantAsSecondTokyo,
        };
        var offsetsUtcWithNull = new List<DateTimeOffset?>
        {
            new DateTimeOffset(2024, 6, 30, 23, 30, 0, TimeSpan.Zero),
            null,
        };
        var amountBeyondScale = 100.004m;
        var belowLong = DecimalPool.BelowLong.Value;
        var nearLongMaxFraction = DecimalPool.NearLongMaxFractionValue.Value;
        var beyondDoubleFraction = DecimalPool.BeyondDoubleFractionValue.Value;
        var beyondDoubleIntegral = DecimalPool.BeyondDoubleIntegralValue.Value;
        var uintSignBoundary = (decimal)IntegerPool.SignBoundaryOf(typeof(uint)).Value;
        // bigint の列を decimal へ広げて比べる、long の端の値の並び：long の最小（long のまま）・long の最小の 1 つ下と long の上限の近くの小数
        // （REAL へ丸めると long の最小・上限の行に重なる）・行 1 に当たる整数
        var longTypeMin = IntegerPool.TypeMinOf(long.MinValue).Value;
        var bigintHit = (decimal)IntegerPool.Named(1, long.MaxValue, IntegerPool.Integral).Value;
        object?[] boxedLongEdges = [longTypeMin, belowLong, nearLongMaxFraction, bigintHit];
        decimal[] decimalLongEdges = [longTypeMin, belowLong, nearLongMaxFraction, bigintHit];
        var amountsBeyondScale = new List<decimal?> { 100.004m, 300m };
        var nonAscii = TextEdges.KanjiNihon;
        var nonAsciiPart = TextEdges.KanjiHon;
        var decimalsForBigint = new List<decimal> { 1m, 1.5m, 10000000000000000m };
        var decimalsForInt = new List<decimal?> { 2m, 1.5m, null };
        decimal?[] decimalArrayForInt = [2m, 1.5m, null];
        byte[] bin01 = [0x01];
        byte[] bin0100 = [0x01, 0x00];
        byte[] bin01000000 = [0x01, 0x00, 0x00, 0x00];
        byte[] bin0100000000 = [0x01, 0x00, 0x00, 0x00, 0x00];
        byte[] bin0100000001 = [0x01, 0x00, 0x00, 0x00, 0x01];
        List<byte[]?> shortBinaries = [new byte[] { 0x01 }, new byte[] { 0x01, 0x00 }];
        List<byte[]?> binaries = [new byte[] { 0x01 }, new byte[] { 0xFF }];
        List<byte[]?> binariesWithNull = [new byte[] { 0x01 }, null];
        List<byte[]?> zeroExcessBinaries =
        [
            new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0xFF, 0x00, 0x00, 0x00, 0x00 },
        ];
        byte[]?[] zeroExcessBinaryArray = [.. zeroExcessBinaries];
        // 配列のインスタンスの Contains は C# 14 で MemoryExtensions.Contains（span）に束ねられる（指摘 D14'）
        byte[]?[] binaryArray = [.. binaries];
        byte[]?[] binaryArrayWithNull = [.. binariesWithNull];
        byte[]?[] shortBinaryArray = [.. shortBinaries];
        // 値オブジェクトの列 ratio と比べる値（ratio のシードは 10.5・9.25・-1.5・100・0.125 と NULL）
        // 既定でない比較器（下 1 桁の絶対値で比べる）でつながる Contains の値：13 は比較器で 3 と等しく、IN (2, 13) は 3 の行に当たらない
        // Equals と要素の型が object の並びの値（amount のシードは 100・200・300・100・250 と NULL、ratio は 10.5、price は 1000.5）
        var amountHundred = 100m;
        var keyFraction = DecimalPool
            .Around(3m, 0)
            .Single(value => value.Name == DecimalPool.Fraction)
            .Value;
        List<object?> boxedKeys = [2, 3L];
        // 要素の型が object の並びの、利用者の Equals(object) を持つ要素（3 と等しいと答える）と、生成の別の値オブジェクトの要素
        List<object?> userEqualsKeys = [new IntEqualKey(3)];
        List<object?> generatedOtherTypeKeys = [Vo.ProbeNoteIdValue.Create(3)];
        object?[] boxedAmountsWithNull = [100m, null, 200L];
        var ratioAsDecimal = 10.5m;
        var priceAsDouble = 1000.5d;
        int[] comparerIds = [2, 13];
        var modTenComparer = new TranslatorParityBindingComparer<int>();
        var modTenSet = new HashSet<int>(comparerIds, modTenComparer);
        var modTenSortedSet = new SortedSet<int>(
            comparerIds,
            Comparer<int>.Create(
                (left, right) => Math.Abs(left % 10).CompareTo(Math.Abs(right % 10))
            )
        );
        var modTenImmutableSet = ImmutableHashSet.Create<int>(modTenComparer, comparerIds);
        var modTenDictionary = comparerIds.ToDictionary(id => id, id => id, modTenComparer);
        var nullComparerSet = new HashSet<int>(comparerIds, null);
        var defaultSortedSet = new SortedSet<int>(comparerIds);
        var defaultDictionary = comparerIds.ToDictionary(id => id, id => id);
        var ordinalNames = new HashSet<string>(StringComparer.Ordinal) { "Alice" };
        // 中身の比較器へ委ねる包みと、比較器を持つ集合の派生・インターフェイスの型の受け手（台帳 tl2）
        var modTenOrder = Comparer<int>.Create(
            (left, right) => Math.Abs(left % 10).CompareTo(Math.Abs(right % 10))
        );
        var modTenReadOnlySet = new System.Collections.ObjectModel.ReadOnlySet<int>(modTenSet);
        var modTenReadOnlyKeys = modTenDictionary.AsReadOnly().Keys;
        var modTenSortedListKeys = new SortedList<int, int>(modTenOrder)
        {
            [2] = 2,
            [13] = 13,
        }.Keys;
        var modTenSortedSetView = new SortedSet<int>(comparerIds, modTenOrder).GetViewBetween(0, 9);
        ICollection<int> modTenInterfaceSet = modTenSet;
        var defaultReadOnlySet = new System.Collections.ObjectModel.ReadOnlySet<int>(
            new HashSet<int>(comparerIds)
        );
        var defaultReadOnlyKeys = defaultDictionary.AsReadOnly().Keys;
        var defaultSortedListKeys = new SortedList<int, int> { [2] = 2, [13] = 13 }.Keys;
        var defaultStringSortedSet = new SortedSet<string> { "Alice" };
        var voNameMiddle = Vo.NameValue.Create("M");
        var voRatioOne = Vo.RatioValue.Create(1d);
        var voRatioSeed = Vo.RatioValue.Create(10.5d);
        Vo.RatioValue? voRatioNull = null;
        List<Vo.RatioValue?> voRatiosWithNull = [voRatioSeed, null];
        // 区切り「翻訳器」の行の値。値オブジェクトの手書きの部品（TranslatorParityVoFixtureManualImplementations）は、xy の == と
        // Equals(string)・group の Equals(GroupValue) が大文字小文字を無視し、ansi の Equals(object) は基底へ委ねるだけ（xy のシードは id 1 の a]b だけ、
        // group は g1・g10・Alicia、ansi は abc・??・?）
        var voNameRange = new TranslatorParityBindingRange<Vo.NameValue?>(
            Vo.NameValue.Create("A"),
            Vo.NameValue.Create("M")
        );
        var voXyUpper = Vo.XYValue.Create("A]B");
        Vo.XYValue? voXyNull = null;
        var voGroupUpper = Vo.GroupValue.Create("G1");
        List<Vo.GroupValue?> voGroupsUpper = [voGroupUpper];
        var voGroupSetUpper = new HashSet<Vo.GroupValue?> { voGroupUpper };
        var voAnsiAbc = Vo.AnsiValue.Create("abc");
        List<Vo.AnsiValue?> voAnsis = [voAnsiAbc];
        var voAnsiSet = new HashSet<Vo.AnsiValue?> { voAnsiAbc };
        var voBin01 = Vo.BinValue.Create(bin01);
        List<Vo.BinValue?> voBins = [voBin01];
        var ratioLimit = 5.0;
        // 利用者の型の受け手（大文字小文字を無視する拡張メソッド・Contains を上書きした派生・明示で再実装した ICollection<int>.Contains・
        // 要素を絞る暗黙の変換・object に入れた List）と、比較器の受け手の反変・既定の比較器
        string[] upperNames = ["ALICE", "LABEL"];
        var ignoreCaseArrayList = new IgnoreCaseArrayList { "ALICE", "LABEL" };
        var plainArrayList = new PlainArrayList { "Alice", "label" };
        var neighborSet = new NeighborSortedSet { 2, 13 };
        var plainSortedSet = new PlainSortedSet { 2, 13 };
        var explicitContainsList = new ExplicitContainsList { 2, 13 };
        var tagBag = new TagBag([1, 2, 3], [2]);
        object boxedList = new List<int> { 2, 13 };
        List<ValueType> boxedLongs = [1L];
        var softHyphenAlice = "Al" + TextEdges.SoftHyphen + "ice";
        var contravariantComparerSet = new SortedSet<string>(Comparer<object>.Default)
        {
            softHyphenAlice,
        };
        var objectSortedSet = new SortedSet<object> { softHyphenAlice };
        var defaultComparerIntSet = new SortedSet<int>(Comparer<int>.Default) { 2, 13 };
        var defaultComparerDateSet = new SortedSet<DateTime>(Comparer<DateTime>.Default)
        {
            new DateTime(2024, 1, 16),
        };
        var modTenKeys = new SortedSet<ModTenKey> { new(2), new(13) };
        var enumComparerSet = new SortedSet<DayOfWeek>(Comparer<DayOfWeek>.Default)
        {
            DayOfWeek.Tuesday,
            (DayOfWeek)13,
        };
        var boolComparerSet = new SortedSet<bool>(Comparer<bool>.Default) { true };
        var defaultComparerOffsetSet = new SortedSet<DateTimeOffset>(
            Comparer<DateTimeOffset>.Default
        )
        {
            new DateTimeOffset(2024, 1, 1, 5, 0, 0, TimeSpan.FromHours(9)),
        };
        var defaultComparerClockSet = new SortedSet<TimeSpan>(Comparer<TimeSpan>.Default)
        {
            new TimeSpan(0, 10, 0, 0, 120),
        };
        var voRatioSortedSet = new SortedSet<Vo.RatioValue?> { voRatioSeed };
        // 列の側の 2 段の変換（float は 2^24 を超える整数を丸める。int の上限は 2147483648f、10^16 と 10^16-1 は同じ float になる）
        var floatIntMax = (float)int.MaxValue;
        var doubleFloatIntMax = (double)(float)int.MaxValue;
        var doubleFloatBigId = (double)(float)10_000_000_000_000_000L;
        // long の上限を超える ulong の値
        var ulongMax = IntegerPool.UnsignedMaxOf(typeof(ulong)).Value;
        var ulongSignBoundary = IntegerPool.SignBoundaryOf(typeof(ulong)).Value;
        List<decimal> ulongsAsDecimal = [(decimal)ulongMax, (decimal)ulongSignBoundary, 2m];
        List<ulong> ulongsBeyondLong = [ulongMax, ulongSignBoundary, 2UL];
        // long に収まる ulong の値（行 5 に当たる値・int の上限を超え uint に入る値）と、int の列と比べる long の値（行 5 に当たる値・int の上限を 1 超える値）
        var ulongHit = (ulong)IntegerPool.Named(5, int.MaxValue, IntegerPool.Integral).Value;
        var ulongUintSignBoundary = IntegerPool.SignBoundaryOf(typeof(uint)).Value;
        var longHit = IntegerPool.Named(5, int.MaxValue, IntegerPool.Integral).Value;
        var longBeyondInt = IntegerPool.Named(5, int.MaxValue, IntegerPool.BeyondColumnRange).Value;
        List<long> longsAroundInt = [longHit, longBeyondInt];
        // NULL 許容の列の順序比較の否定と比べる値（amount は 100・200・300・100・250 と NULL、at は 2024-01-14〜2025-01-15 と NULL）
        decimal? missingAmount = null;
        var atCut = new DateTime(2024, 1, 15);
        // 大文字小文字を無視して比べる値（name のシードは Alice・label ほか。group は id 1・10・11 だけが値を持つ）
        var upperAlice = "ALICE";

        List<ScenarioRow<TranslatorParityPredicate>> rows =
        [
            // ---- 値の側が null の == / != は IS [NOT] NULL へ補償する ----
            Probe(
                "null-variable-equals",
                "null 変数との == は IS NULL へ補償される",
                x => x.Name == missing
            ),
            Probe(
                "null-variable-not-equals",
                "null 変数との != は IS NOT NULL へ補償される",
                x => x.Name != missing
            ),
            Probe(
                "null-variable-equals-left",
                "null 変数が左にある == も補償される",
                x => missing == x.Name
            ),
            Probe(
                "null-variable-not-equals-left",
                "null 変数が左にある != も補償される",
                x => missing != x.Name
            ),
            Probe(
                "literal-null-equals",
                "リテラル null の == は IS NULL のまま",
                x => x.Name == null
            ),
            Probe(
                "literal-null-not-equals",
                "リテラル null の != は IS NOT NULL のまま",
                x => x.Name != null
            ),
            Probe(
                "null-returning-call-equals",
                "null を返すメソッド呼び出しも評価の結果で補償される",
                x => x.Name == ResolveMissing()
            ),
            SmallChild(
                "relational-null-variable-greater",
                "関係演算子（>）の null は補償せずパラメータのまま（NULL 許容の int の列。C# の持ち上げた比較も偽）",
                c => c.BigParentId > missingNumber
            ),
            Probe(
                "null-variable-negated-equals",
                "!(== null 変数) は IS NOT NULL へ畳まれる",
                x => !(x.Name == missing)
            ),
            Probe(
                "literal-null-negated-not-equals",
                "!(!= リテラル null) は IS NULL へ畳まれる",
                x => !(x.Name != null)
            ),
            // ---- 列側の != の補償と、== の対照 ----
            Probe(
                "value-equals",
                "null でない値との == は列側を補償しない（NULL の行は元から不一致で C# と同じ）",
                x => x.Name == name
            ),
            Probe(
                "value-not-equals",
                "null でない値との != は (col <> @p OR col IS NULL) へ補償される",
                x => x.Name != name
            ),
            Probe(
                "value-not-equals-left",
                "!= の列側の補償は列が右にあっても働く",
                x => name != x.Name
            ),
            Probe(
                "value-negated-equals",
                "!(==) は != と同じ補償の形になる（NOT で包まない）",
                x => !(x.Name == name)
            ),
            Probe(
                "value-negated-not-equals",
                "!(!=) は == と同じ形になる（否定の深さ 1）",
                x => !(x.Name != name)
            ),
            Probe(
                "value-not-equals-negated-2",
                "!= の二重否定は畳まれ、素の比較と同じ補償の形になる",
                Negate<ProbeEntity>(x => x.Name != name, 2)
            ),
            Probe(
                "value-equals-negated-2",
                "== の二重否定は畳まれ、素の == と同じ形になる",
                Negate<ProbeEntity>(x => x.Name == name, 2)
            ),
            Probe(
                "value-not-equals-negated-3",
                "!= の三重否定は 1 回の否定（==）と同じ形になる",
                Negate<ProbeEntity>(x => x.Name != name, 3)
            ),
            Probe(
                "value-not-equals-negated-4",
                "!= の四重否定は素の比較へ戻る",
                Negate<ProbeEntity>(x => x.Name != name, 4)
            ),
            // ---- 列どうしは両側の NULL を明示した形へ補償する ----
            Probe(
                "column-not-equals",
                "列どうしの != は片側だけ NULL の行を含め、両側 NULL の行を含めない",
                x => x.Name != x.Group
            ),
            Probe(
                "column-equals",
                "列どうしの == は両側 NULL の行を含める",
                x => x.Name == x.Group
            ),
            Probe(
                "column-negated-equals",
                "!(列 == 列) は列どうしの != の補償の形になる",
                x => !(x.Name == x.Group)
            ),
            Probe(
                "column-negated-not-equals",
                "!(列 != 列) は列どうしの == の補償の形になる",
                x => !(x.Name != x.Group)
            ),
            Probe(
                "column-not-equals-negated-2",
                "列どうしの != の二重否定も畳まれ、補償の形が保たれる",
                Negate<ProbeEntity>(x => x.Name != x.Group, 2)
            ),
            Probe(
                "column-equals-negated-2",
                "列どうしの == の二重否定も畳まれ、補償の形が保たれる",
                Negate<ProbeEntity>(x => x.Name == x.Group, 2)
            ),
            Probe(
                "column-not-equals-negated-3",
                "列どうしの != の三重否定は 1 回の否定（列どうしの ==）と同じ行を返す",
                Negate<ProbeEntity>(x => x.Name != x.Group, 3)
            ),
            // ---- 等値以外の否定（NOT NULL の列） ----
            Probe(
                "relational-negated-greater-not-null-column",
                "等値以外の否定は NOT (...) で包まれる（NOT NULL の列）",
                x => !(x.ProbeId > 3)
            ),
            // ---- IN / NOT IN ----
            Probe(
                "in-list",
                "null を含まないリストの IN は素の IN (...) のまま（補償を足さない）",
                x => names.Contains(x.Name)
            ),
            Probe(
                "in-list-with-null",
                "null の要素を含む IN は (IN (...) OR IS NULL) へ補償される",
                x => namesWithNull.Contains(x.Name)
            ),
            Probe(
                "in-list-only-null",
                "全要素が null の IN は IS NULL 単独になる",
                x => onlyNulls.Contains(x.Name)
            ),
            Probe(
                "in-list-empty",
                "空のリストの IN は 1 = 0（全行不一致）",
                x => noNames.Contains(x.Name)
            ),
            Probe(
                "not-in-list",
                "null を含まないリストの NOT IN は (NOT IN (...) OR IS NULL) へ補償される",
                x => !names.Contains(x.Name)
            ),
            Probe(
                "not-in-list-with-null",
                "null の要素を含む NOT IN は (NOT IN (...) AND IS NOT NULL) になる（null は一致なので否定では落とす）",
                x => !namesWithNull.Contains(x.Name)
            ),
            Probe(
                "not-in-list-only-null",
                "全要素が null の NOT IN は IS NOT NULL 単独になる",
                x => !oneNull.Contains(x.Name)
            ),
            Probe(
                "not-in-list-empty",
                "空のリストの NOT IN は 1 = 1（全行一致）",
                x => !noNames.Contains(x.Name)
            ),
            Probe(
                "in-list-negated-2",
                "IN の二重否定は畳まれ、素の IN と同じ形になる",
                Negate<ProbeEntity>(x => names.Contains(x.Name), 2)
            ),
            Probe(
                "in-list-negated-3",
                "IN の三重否定は 1 回の否定（補償つきの NOT IN）と同じ形になる",
                Negate<ProbeEntity>(x => names.Contains(x.Name), 3)
            ),
            Probe(
                "in-array-with-null",
                "配列（span 経由の Contains）の null の要素も IS NULL へ畳まれる",
                x => arrayWithNull.Contains(x.Name)
            ),
            Probe(
                "not-in-array-with-null",
                "配列（span 経由の Contains）の NOT IN も null の要素を落とす形になる",
                x => !arrayWithNull.Contains(x.Name)
            ),
            Probe(
                "in-int-array-span",
                "int の配列の Contains（C# 14 の Span 形）が IN へ翻訳される",
                x => ids.Contains(x.ProbeId)
            ),
            Probe(
                "in-int-array-static",
                "int の配列の静的 Enumerable.Contains（2 引数）が IN へ翻訳される",
                x => Enumerable.Contains(ids, x.ProbeId)
            ),
            Probe(
                "in-int-array-empty",
                "空の int の配列の IN は 1 = 0（0 件）",
                x => noIds.Contains(x.ProbeId)
            ),
            Probe(
                "not-in-int-array-empty",
                "空の int の配列の NOT IN は 1 = 1（全行）",
                x => !noIds.Contains(x.ProbeId)
            ),
            SmallChild(
                "in-nullable-int-list-with-null",
                "null 許容の値型（int?）のリストでも null の要素が IS NULL へ畳まれる",
                c => numbersWithNull.Contains(c.BigParentId)
            ),
            // ---- 列の型に入らない値との比較（整数の列と小数・int の範囲の外・decimal の桁の外）は、C# と同じく数として比べる ----
            //      単一の値と同じ種類の 2 つの値のリストは、値の束縛の生成の表の必ず含む行（同じ Id）へ移した（値のプールの正本）。ここに
            //      残すのは、生成の表の水準で表せない形（double の値・.Value 越しの比較・要素の種類を混ぜたリスト・null を含むリスト）
            SmallChild(
                "int-column-equals-fraction",
                "int の列と小数の == はどの行にも一致しない（値を列の型へ切り捨てない）",
                c => c.BigParentId == 1.5
            ),
            SmallChild(
                "int-column-not-equals-fraction",
                "int の列と小数の != は NULL の行を含む全行に一致する",
                c => c.BigParentId != 1.5
            ),
            SmallChild(
                "int-column-less-fraction",
                "int の列と小数の < は数として比べる",
                c => c.BigParentId < 1.5
            ),
            SmallChild(
                "int-column-greater-or-equal-negative-fraction",
                "int の列と負の小数の >= は数として比べる",
                c => c.BigParentId >= -0.5
            ),
            SmallChild(
                "int-key-negated-less-fraction",
                "NOT NULL の int の列と小数の順序比較の否定",
                c => !(c.Id < 10.5)
            ),
            SmallChild(
                "in-long-list-beyond-int",
                "int の列と long のリストの IN は、int の範囲の外の要素があっても数として比べる",
                c => longsBeyondInt.Contains(c.BigParentId)
            ),
            SmallChild(
                "in-uint-list-beyond-int",
                "int の列と uint のリストの IN は、int の範囲の外の要素があっても数として比べる（符号なしの値も束縛できる）",
                c => uintsBeyondInt.Contains((uint)c.Id)
            ),
            SmallChild(
                "int-key-equals-method-long-beyond-int",
                "int の列の Equals(object) と int の範囲の外の long はどの行にも一致しない（型の違う値は等しくない）",
                c => c.Id.Equals(3000000000L)
            ),
            Probe(
                "decimal-greater-or-equal-beyond-scale",
                "decimal(10,2) の列と桁の多い decimal の >= は値を列の桁へ丸めない",
                x => x.Amount != null && x.Amount.Value >= 100.004m
            ),
            Probe(
                "datetime2-scaled-equals-finer",
                "datetime2(2) の列と 1/100 秒より細かい DateTime の == はどの行にも一致しない",
                x => x.At2 == finerThanCentisecond
            ),
            Probe(
                "datetime2-scaled-less-finer",
                "datetime2(2) の列と 1/100 秒より細かい DateTime の < は端数を落とさずに比べる",
                x => x.At2 < finerThanCentisecond
            ),
            Probe(
                "time-scaled-equals-finer",
                "time(2) の列と 1/100 秒より細かい TimeSpan の == はどの行にも一致しない",
                x => x.Clock == finerClock
            ),
            Probe(
                "time-scaled-less-finer",
                "time(2) の列と 1/100 秒より細かい TimeSpan の < は端数を落とさずに比べる",
                x => x.Clock < finerClock
            ),
            // ---- datetime の列（1/300 秒を .000・.003・.007 で読み戻す）と、読み戻せない値・範囲の外の値 ----
            Probe(
                "legacy-in-mixed",
                "datetime の列の IN は、読み戻した値の要素だけに一致し、読み戻せない要素はどの行にも一致しない",
                x => legacyMixed.Contains(x.LegacyAt)
            ),
            // ---- smalldatetime の列（分ちょうど）と、秒のある値・範囲の外の値 ----
            Probe(
                "small-in-mixed",
                "smalldatetime の列の IN は、分ちょうどの要素だけに一致し、秒のある要素・範囲の外の要素はどの行にも一致しない",
                x => smallMixed.Contains(x.SmallAt)
            ),
            // ---- time の列と 0〜24 時間の外の TimeSpan（SQL Server の time の範囲の外。C# の答えは、等しくなく大小は決まる） ----
            Probe(
                "time-out-of-day-equals",
                "time の列と 1 日の == はどの行にも一致しない",
                x => x.Clock == oneDay
            ),
            // 4XT4：Equals のメソッドの形も == と同じく範囲の外の TimeSpan を C# の答えへ畳む（SQL Server の time の列。NULL の行はガードで外す）
            Ledgered(
                Probe(
                    "time-out-of-day-equals-method",
                    "time の列の .Value の Equals のメソッドの形と 1 日は、どの行にも一致しない",
                    x => x.Clock != null && x.Clock.Value.Equals(oneDay)
                ),
                "4xt4"
            ),
            // 4XT4 の隣：object へ箱詰めした受け手の Equals(object) も、箱詰めを外した列の型と値の型が同じなら == として畳む
            Ledgered(
                Probe(
                    "time-out-of-day-boxed-receiver-equals-method",
                    "object へ箱詰めした time の列の Equals(object) と 1 日は、どの行にも一致しない",
                    x => x.Clock != null && ((object)x.Clock.Value).Equals(oneDay)
                ),
                "4xt4"
            ),
            Probe(
                "time-out-of-day-not-equals-negative",
                "time の列と負の値の != は NULL の行を含む全行に一致する",
                x => x.Clock != negativeHour
            ),
            Probe(
                "time-out-of-day-less",
                "time の列と 1 日の < は NULL でない全行に一致する",
                x => x.Clock < oneDay
            ),
            Probe(
                "time-out-of-day-greater",
                "time の列と 1 日の > はどの行にも一致しない",
                x => x.Clock > oneDay
            ),
            Probe(
                "time-out-of-day-greater-or-equal-negative",
                "time の列と負の値の >= は NULL でない全行に一致する",
                x => x.Clock >= negativeHour
            ),
            Probe(
                "time-out-of-day-less-or-equal-negative",
                "time の列と負の値の <= はどの行にも一致しない",
                x => x.Clock <= negativeHour
            ),
            Probe(
                "time-out-of-day-value-on-left",
                "値が左の 1 日 > time の列は、列 < 1 日と同じく NULL でない全行に一致する",
                x => oneDay > x.Clock
            ),
            Probe(
                "time-out-of-day-negated-equals",
                "time の列と 1 日の == の否定（式の木の Not）は NULL の行を含む全行に一致する",
                Negate<ProbeEntity>(x => x.Clock == oneDay, 1)
            ),
            Probe(
                "time-out-of-day-in-mixed",
                "1 日と範囲の中の値を持つリストの IN は、範囲の中の値の行にだけ一致する",
                x => clocksWithOutOfDay.Contains(x.Clock)
            ),
            Probe(
                "time-out-of-day-not-in-only",
                "範囲の外の値だけのリストの NOT IN は NULL の行を含む全行に一致する",
                x => !onlyOutOfDayClocks.Contains(x.Clock)
            ),
            // ---- DateTimeOffset は瞬間で比べる（時差の違う同じ瞬間は等しく、大小は局所の時刻でなく瞬間の順） ----
            Probe(
                "offset-equals-same-instant-other-offset",
                "時差の違う同じ瞬間との == は一致する（id 1 の 05:00+09:00 と 20:00Z）",
                x => x.AtOffset == sameInstantAsFirstUtc
            ),
            Probe(
                "offset-not-equals-same-instant-other-offset",
                "時差の違う同じ瞬間との != は、その行を除き NULL の行を含む全行に一致する",
                x => x.AtOffset != sameInstantAsFirstUtc
            ),
            Probe(
                "offset-less-instant-order-differs-from-local",
                "< は局所の時刻でなく瞬間で比べる（id 2 の 1/1 01:00Z は 00:30Z より後・id 1 の局所の 05:00 は前）",
                x => x.AtOffset < halfPastMidnightUtc
            ),
            Probe(
                "offset-greater-or-equal-instant",
                ">= は時差の違う同じ瞬間も含む（10:00+09:00 は id 2 の 01:00Z と同じ瞬間）",
                x => x.AtOffset >= sameInstantAsSecondTokyo
            ),
            Probe(
                "offset-value-on-left",
                "値が左の 00:30Z > 列は、列 < 00:30Z と同じく瞬間で比べる",
                x => halfPastMidnightUtc > x.AtOffset
            ),
            Probe(
                "offset-negated-equals",
                "時差の違う同じ瞬間との == の否定（式の木の Not）は、その行を除き NULL の行を含む全行に一致する",
                Negate<ProbeEntity>(x => x.AtOffset == sameInstantAsSecondTokyo, 1)
            ),
            Probe(
                "offset-in-mixed-offsets",
                "時差の違う値のリストの IN は、同じ瞬間の行に一致する（id 1・2）",
                x => offsetsMixed.Contains(x.AtOffset)
            ),
            Probe(
                "offset-not-in-with-null",
                "時差 0 の値と null のリストの NOT IN は、NULL でなくリストの瞬間でない行に一致する",
                x => !offsetsUtcWithNull.Contains(x.AtOffset)
            ),
            Probe(
                "varchar-equals-non-ascii",
                "Unicode でない列と ASCII の外の文字の == は、化けた '??' の行に一致しない",
                x => x.Ansi == TextEdges.KanjiNihon
            ),
            Probe(
                "varchar-not-equals-non-ascii",
                "Unicode でない列と ASCII の外の文字の != は NULL の行を含む全行に一致する",
                x => x.Ansi != TextEdges.KanjiNihon
            ),
            Probe(
                "varchar-equals-ascii",
                "Unicode でない列と ASCII の値の == は列の型のまま比べる",
                x => x.Ansi == "??"
            ),
            // ---- 同じ値を変数で渡す形（EF Core は定数を SQL のリテラルにし、変数をパラメータにするので、
            //      列の型で束縛するかの判定はこちらの形にだけ掛かる） ----
            Probe(
                "decimal-greater-or-equal-beyond-scale-variable",
                "decimal(10,2) の列と桁の多い decimal の変数の >= は値を列の桁へ丸めない",
                x => x.Amount != null && x.Amount.Value >= amountBeyondScale
            ),
            Probe(
                "in-decimal-list-beyond-scale",
                "decimal(10,2) の列と桁の多い要素を持つ decimal のリストの IN は要素を列の桁へ丸めない",
                x => amountsBeyondScale.Contains(x.Amount)
            ),
            // ---- 整数の列と整数の値の decimal の等値・IN（C# は列の値を decimal へ広げ、数として比べる） ----
            SmallChild(
                "in-decimal-list-int-column",
                "int の列と、整数の値・小数・null を持つ decimal のリストの IN は、整数の値の行と NULL の行に一致する",
                c => decimalsForInt.Contains(c.BigParentId)
            ),
            SmallChild(
                "in-decimal-array-int-column",
                "int の列と、整数の値・小数・null を持つ decimal の配列の Contains は、整数の値の行と NULL の行に一致する",
                c => decimalArrayForInt.Contains(c.BigParentId)
            ),
            // ---- bigint の列と decimal の値（C# は列の値を decimal へ広げる。シードは整数部が 16 桁を超える行を持つ） ----
            BigParent(
                "in-decimal-list-bigint-column",
                "bigint の列と decimal のリストの IN は、整数部の大きい行も数として比べる",
                p => decimalsForBigint.Contains(p.Id)
            ),
            // P1：値が左の比較（値の束縛の生成の表の述語は列を左に置く形だけ）
            P1Ledgered(
                BigParent(
                    "bigint-column-value-left-not-equal-below-long",
                    "long の下限の 1 つ下の decimal と bigint の列の !=（値が左）は、long の下限の行を含む全行に一致する",
                    p => belowLong != p.Id
                )
            ),
            P1Ledgered(
                BigParent(
                    "bigint-column-value-left-greater-near-long-max-fraction",
                    "long の上限の近くの小数と bigint の列の >（値が左）は、long の上限の行を含まない",
                    p => nearLongMaxFraction > p.Id
                )
            ),
            P1Ledgered(
                BigParent(
                    "bigint-column-value-left-less-or-equal-beyond-double-fraction",
                    "2^53 を超える整数の間の小数と bigint の列の <=（値が左）は、10^16 の行から上に一致する",
                    p => beyondDoubleFraction <= p.Id
                )
            ),
            P1Ledgered(
                BigParent(
                    "bigint-column-value-left-equals-beyond-double-integral",
                    "2^53 を超える整数でスケールを持つ decimal と bigint の列の ==（値が左）は、その整数の行だけに一致する（小数部つきの綴りのまま比べると隣の 10^16 の行に当たる）",
                    p => beyondDoubleIntegral == p.Id
                )
            ),
            // P1：要素の型が object の並びと、decimal へ広げて箱に入れた bigint の列（箱に入れる変換の内側の範囲で束縛する）と、箱に入れない対照
            P1Ledgered(
                BigParent(
                    "bigint-column-boxed-decimal-array-contains-long-edges",
                    "要素の型が object の配列の Contains と decimal へ広げて箱に入れた bigint の列は、long の要素を飛ばし、long の範囲の外と小数の decimal を丸めずに比べて行 1 だけに当たる",
                    p => boxedLongEdges.Contains((object)(decimal)p.Id)
                )
            ),
            P1Ledgered(
                BigParent(
                    "bigint-column-decimal-array-contains-long-edges",
                    "decimal の配列の Contains と decimal へ広げた bigint の列は、long の最小の行と行 1 に当たり、long の範囲の外と小数の decimal を丸めずに比べる",
                    p => decimalLongEdges.Contains((decimal)p.Id)
                )
            ),
            // P1：uint への符号だけの変換の値の範囲（int の範囲の外の decimal の値が、折り返した int.MinValue の行に当たる）。生成の表の
            // 値のプールは、符号だけの変換と組む値を変換先の型の値（uint）で作るので、int の範囲の外の decimal の値を作れない
            P1Ledgered(
                WideProbe(
                    "int-key-sign-cast-equals-decimal-sign-boundary",
                    "int の列の (uint) と uint の符号の境目の decimal の == は、折り返した int.MinValue の行に一致する",
                    x => (decimal)(uint)x.ProbeId == uintSignBoundary
                )
            ),
            // ---- 整数の列と decimal の列（列どうし。シードは整数部の桁が decimal(10,2) の整数部に入らない行を持つ） ----
            WideProbe(
                "int-column-greater-decimal-column",
                "int の列と decimal(10,2) の列の > は、int の値を列の型へ切り詰めずに数として比べる",
                x => x.ProbeId > x.Amount
            ),
            WideProbe(
                "int-column-equals-decimal-column",
                "int の列と decimal(10,2) の列の == は、同じ値の行に一致する",
                x => x.ProbeId == x.Amount
            ),
            // ---- Unicode でない列と ASCII の外の文字の変数 ----
            Probe(
                "varchar-equals-non-ascii-variable",
                "Unicode でない列と ASCII の外の文字の変数の == は、化けた '??' の行に一致しない",
                x => x.Ansi == nonAscii
            ),
            Probe(
                "varchar-contains-non-ascii-variable",
                "Unicode でない列と ASCII の外の文字の変数の Contains は、化けた '?' を含む行に一致しない",
                x => x.Ansi != null && x.Ansi.Contains(nonAsciiPart)
            ),
            // ---- バイナリ（docs のバイナリの段落：バイトの列で比べ、SQL Server の QuickER 版は長さも比べる） ----
            Probe(
                "binary-equals-value",
                "バイナリの列と値の == は、末尾の 0x00 だけが違う行（0x0100・0x01000000）に一致しない",
                x => x.Bin == bin01
            ),
            Probe(
                "binary-not-equals-value",
                "バイナリの列と値の != は、末尾の 0x00 だけが違う行と NULL の行に一致する",
                x => x.Bin != bin01
            ),
            Probe(
                "binary-equals-trailing-zero-value",
                "末尾が 0x00 の値との == は、0x00 の数まで同じ行だけに一致する",
                x => x.Bin == bin0100
            ),
            Probe(
                "binary-fixed-equals-short-value",
                "固定長の列と短い値の == は、比べる値をその列へ保存したときの値（0x00 で詰めた値）に直して比べ、詰めた値が同じ行に一致する（詰めない実装先では長さまで同じ行）",
                x => x.BinFixed == bin01
            ),
            Probe(
                "binary-fixed-equals-padded-value",
                "固定長の列と、詰めた長さの値の == は、詰めた値が同じ行に一致する",
                x => x.BinFixed == bin01000000
            ),
            Probe(
                "binary-fixed-equals-zero-excess-value",
                "固定長の列と、列の長さを超えた分が 0x00 だけの値の == は、超えた分を切った値が同じ行に一致する（詰めない実装先では長さまで同じ行）",
                x => x.BinFixed == bin0100000000
            ),
            Probe(
                "binary-fixed-equals-overlong-value",
                "固定長の列と、列の長さを超えた分が 0x00 でない値の == は、どの行にも一致しない",
                x => x.BinFixed == bin0100000001
            ),
            Probe(
                "binary-fixed-not-equals-overlong-value",
                "固定長の列と、列の長さを超えた分が 0x00 でない値の != は、NULL の行を含む全行に一致する",
                x => x.BinFixed != bin0100000001
            ),
            Probe(
                "binary-fixed-in-short-values",
                "固定長の列と短い値のリストの IN は、要素ごとに保存したときの値に直して比べる（詰めない実装先では長さまで同じ行）",
                x => shortBinaries.Contains(x.BinFixed)
            ),
            Probe(
                "binary-in-list",
                "バイナリの列の IN は、要素ごとに長さまで同じ行だけに一致する",
                x => binaries.Contains(x.Bin)
            ),
            Probe(
                "binary-not-in-list",
                "バイナリの列の NOT IN は、末尾の 0x00 だけが違う行と NULL の行に一致する",
                x => !binaries.Contains(x.Bin)
            ),
            Probe(
                "binary-in-list-with-null",
                "null を含むバイナリのリストの IN は、長さまで同じ行と NULL の行に一致する",
                x => binariesWithNull.Contains(x.Bin)
            ),
            Probe(
                "binary-column-equals-column",
                "バイナリの列どうしの == は、長さまで同じ行と両方 NULL の行に一致する",
                x => x.Bin == x.BinFixed
            ),
            Probe(
                "binary-column-not-equals-column",
                "バイナリの列どうしの != は、末尾の 0x00 だけが違う行と片方だけ NULL の行に一致する",
                x => x.Bin != x.BinFixed
            ),
            // ---- bool 列の短縮形と否定の深さ ----
            Probe("bool-column", "bool 列（col = 1）", x => x.IsActive),
            Probe("bool-column-not", "bool 列の NOT（col = 0・否定の深さ 1）", x => !x.IsActive),
            Probe(
                "bool-column-negated-2",
                "二重否定の中身が比較でなくても畳まれる（bool 列）",
                Negate<ProbeEntity>(x => x.IsActive, 2)
            ),
            Probe(
                "bool-column-and-equals",
                "bool 列と == を AND で組み合わせる",
                x => x.IsActive && x.Name == "Alice"
            ),
            // ---- OR ----
            Probe(
                "or-else-equals",
                "列どうしでない 2 つの等値の OR が和集合を返す",
                x => x.Name == "Alice" || x.Name == "label"
            ),
            // ---- NULL 許容の decimal ----
            Probe(
                "decimal-not-equals",
                "NULL 許容の decimal の != は等値の行を除き、NULL の行を含める",
                x => x.Amount != 100m
            ),
            Probe(
                "decimal-greater-guarded",
                "NULL 許容の decimal の > が正しい範囲を返す（!= null のガードつき）",
                x => x.Amount != null && x.Amount.Value > 150m
            ),
            Probe(
                "decimal-less-guarded",
                "NULL 許容の decimal の < が正しい範囲を返す（!= null のガードつき）",
                x => x.Amount != null && x.Amount.Value < 250m
            ),
            Probe(
                "decimal-less-or-equal-guarded",
                "NULL 許容の decimal の <= が境界の値を含む（!= null のガードつき）",
                x => x.Amount != null && x.Amount.Value <= 200m
            ),
            Probe(
                "decimal-negated-greater-guarded",
                "NULL 許容の decimal の順序比較の否定（!= null のガードつき）",
                x => x.Amount != null && !(x.Amount.Value > 150m)
            ),
            // ---- 値引数の文字列一致 ----
#pragma warning disable CA1309 // 翻訳器が受け付ける呼び出しの形（Equals(string)）そのものを式の木で確かめる
            Probe(
                "value-argument-equals",
                "値引数の Equals(string) がパラメータ化された等値へ翻訳される",
                x => x.Name != null && x.Name.Equals("Alice")
            ),
#pragma warning restore CA1309
            Probe(
                "value-argument-starts-with",
                "値引数の StartsWith(string) が LIKE へ翻訳される",
                x => x.Name != null && x.Name.StartsWith("Al")
            ),
            Probe(
                "value-argument-ends-with",
                "値引数の EndsWith(string) が LIKE へ翻訳される",
                x => x.Name != null && x.Name.EndsWith("ce")
            ),
            // ---- 3 回目の効果測定の低の指摘（記録 review-measure3-2026-11-26 の v10・XB4／XT1／XT2／XT5。台帳の答えだけの項目 xb4・xt1・xt2・xt5） ----
            Ledgered(
                Probe(
                    "binary-equals-zero-excess-value",
                    "長さを宣言した可変長の列（varbinary(4)）と、列の長さを超えた分が 0x00 だけの値の == は、超えた分を切った値（保存したときの値）が同じ行に一致する（長さを宣言しない実装先では長さまで同じ行）",
                    x => x.Bin == bin0100000000
                ),
                "xb4"
            ),
            Ledgered(
                Probe(
                    "binary-not-equals-zero-excess-value",
                    "長さを宣言した可変長の列と、超えた分が 0x00 だけの値の != は、保存したときの値と違う行と NULL の行に一致する",
                    x => x.Bin != bin0100000000
                ),
                "xb4"
            ),
            Ledgered(
                Probe(
                    "binary-in-zero-excess-values",
                    "長さを宣言した可変長の列と、超えた分が 0x00 だけの値のリストの IN は、要素ごとに保存したときの値に直して比べる",
                    x => zeroExcessBinaries.Contains(x.Bin)
                ),
                "xb4"
            ),
            // xb4 の隣（区切り fix-binding-m4 で Pending を入れた形）：配列（Enumerable.Contains）の IN
            Ledgered(
                Probe(
                    "binary-in-array-zero-excess-values",
                    "長さを宣言した可変長の列と、超えた分が 0x00 だけの値の配列の IN（Enumerable.Contains）は、要素ごとに保存したときの値に直して比べる",
                    x => Enumerable.Contains(zeroExcessBinaryArray, x.Bin)
                ),
                "xb4"
            ),
            Ledgered(
                Probe(
                    "binary-equals-overlong-value",
                    "長さを宣言した可変長の列と、超えた分が 0x00 でない値の == は、どの行にも一致しない（切らずに比べる）",
                    x => x.Bin == bin0100000001
                ),
                "xb4"
            ),
            // ---- バイナリの span の Contains と Equals のメソッド（指摘 D14'）：配列のインスタンスの Contains は MemoryExtensions.Contains
            //      （span）、x.Bin.Equals(v) は Object.Equals(Object)。どちらもバイトの列で比べ、SQL Server の QuickER 版は長さも比べる ----
            Ledgered(
                Probe(
                    "binary-in-array-span",
                    "バイナリの列と配列のインスタンスの Contains（span）は、要素ごとに長さまで同じ行だけに一致する",
                    x => binaryArray.Contains(x.Bin)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-in-array-span-with-null",
                    "null を含む配列のインスタンスの Contains（span）は、長さまで同じ行と NULL の行に一致する",
                    x => binaryArrayWithNull.Contains(x.Bin)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-not-in-array-span",
                    "配列のインスタンスの Contains（span）の否定は、末尾の 0x00 だけが違う行と NULL の行に一致する",
                    x => !binaryArray.Contains(x.Bin)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-fixed-in-array-span-short-values",
                    "固定長の列と短い値の配列のインスタンスの Contains（span）は、要素ごとに保存したときの値に直して比べる（詰めない実装先では長さまで同じ行）",
                    x => shortBinaryArray.Contains(x.BinFixed)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-in-array-span-zero-excess-values",
                    "長さを宣言した可変長の列と、超えた分が 0x00 だけの値の配列のインスタンスの Contains（span）は、要素ごとに保存したときの値に直して比べる",
                    x => zeroExcessBinaryArray.Contains(x.Bin)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-equals-method-value",
                    "バイナリの列の Equals(値) は、末尾の 0x00 だけが違う行に一致しない（NULL の行は != null で外す）",
                    x => x.Bin != null && x.Bin.Equals(bin01)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-not-equals-method-value",
                    "バイナリの列の Equals(値) の否定は、末尾の 0x00 だけが違う行に一致する（NULL の行は != null で外す）",
                    x => x.Bin != null && !x.Bin.Equals(bin01)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-fixed-equals-method-short-value",
                    "固定長の列の Equals(短い値) は、比べる値をその列へ保存したときの値に直して比べる（詰めない実装先では長さまで同じ行）",
                    x => x.BinFixed != null && x.BinFixed.Equals(bin01)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-equals-method-zero-excess-value",
                    "長さを宣言した可変長の列の Equals(超えた分が 0x00 だけの値) は、超えた分を切った値（保存したときの値）が同じ行に一致する（長さを宣言しない実装先では長さまで同じ行）",
                    x => x.Bin != null && x.Bin.Equals(bin0100000000)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-columns-equals-method",
                    "バイナリの列どうしの Equals は、長さまで同じ行に一致する（受け手の NULL の行は != null で外す。引数の列が NULL の行は偽）",
                    x => x.Bin != null && x.Bin.Equals(x.BinFixed)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-columns-equals-method-negated",
                    "バイナリの列どうしの Equals の否定は、末尾の 0x00 だけが違う行と引数の列が NULL の行に一致する（受け手の NULL の行は != null で外す）",
                    x => x.Bin != null && !x.Bin.Equals(x.BinFixed)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "binary-value-equals-method-column",
                    "値が受け手のバイナリの Equals（v.Equals(x.Bin)）は、QuickER 版の翻訳器が翻訳できない式として断る（インメモリは C# のまま評価する）",
                    x => x.Bin != null && bin01.Equals(x.Bin)
                ),
                "m6api-a2-binary-span-equals"
            ),
            Ledgered(
                Probe(
                    "string-column-not-contains-column",
                    "列どうしの Contains の否定は、肯定の LIKE を NOT で包む（どちらかが NULL の行は C# で例外になるので述語のガードで外す）",
                    x => x.Name != null && x.Group != null && !x.Name.Contains(x.Group)
                ),
                "xt1"
            ),
            Ledgered(
                Probe(
                    "string-column-not-starts-with-column",
                    "列どうしの StartsWith の否定",
                    x => x.Name != null && x.Group != null && !x.Name.StartsWith(x.Group)
                ),
                "xt1"
            ),
            Ledgered(
                Probe(
                    "string-column-not-ends-with-column",
                    "列どうしの EndsWith の否定",
                    x => x.Name != null && x.Group != null && !x.Name.EndsWith(x.Group)
                ),
                "xt1"
            ),
            Ledgered(
                SmallChild(
                    "int-key-equals-object-long",
                    "int の列の Equals(object) と long の値は、C# ではどの行にも一致しない（実行時の型が違う）",
                    c => c.Id.Equals(10L)
                ),
                "xt2"
            ),
            // 4XT5：列どうしの Equals(object) も、引数の列の CLR 型が受け手と違えば C# ではどの行にも一致しない（実行時の型が違う）
            Ledgered(
                Probe(
                    "int-key-equals-object-own-column-widened",
                    "int の列の Equals(object) と、同じ列を long へ広げた列（どの行も実行時の型が違う）は、C# ではどの行にも一致しない",
                    x => x.ProbeId.Equals((long)x.ProbeId)
                ),
                "4xt5"
            ),
            // old-758cbbf（区切り DF）の隣：整数の列と浮動小数点の列の比べ（SQLite は整数の列を REAL へ広げる AsFloatingColumn の列どうしの腕）
            Ledgered(
                Probe(
                    "int-key-less-ratio-column",
                    "int の列と浮動小数点の列の < は、C# と同じく整数を double へ広げて比べる（NULL の ratio の行は一致しない）",
                    x => x.ProbeId < x.Ratio
                ),
                "old-758cbbf"
            ),
            Ledgered(
                SmallChild(
                    "int-key-not-equals-object-long",
                    "int の列の Equals(object) と long の値の否定は全行に一致する",
                    c => !c.Id.Equals(10L)
                ),
                "xt2"
            ),
            Ledgered(
                SmallChild(
                    "nullable-int-equals-object-long",
                    "NULL 許容の int の列の Equals(object) と long の値は、C# ではどの行にも一致しない（NULL の行も）",
                    c => c.BigParentId.Equals(1L)
                ),
                "xt2"
            ),
            Ledgered(
                SmallChild(
                    "nullable-int-equals-object-int",
                    "NULL 許容の int の列の Equals(object) と同じ型の値は、等しい行に一致する（畳まない対照）",
                    c => c.BigParentId.Equals(1)
                ),
                "xt2"
            ),
            Ledgered(
                SmallChild(
                    "int-key-object-receiver-equals-long",
                    "object へ箱詰めした int の列の Equals(object) と long の値は、C# ではどの行にも一致しない（箱詰めは実行時の型を保つ）",
                    c => ((object)c.Id).Equals(10L)
                ),
                "xt2"
            ),
            Ledgered(
                Probe(
                    "nullable-bool-value",
                    "NULL 許容の bool の列の .Value を素の述語に書くと col = 1 へ翻訳する（NULL の行はガードで外す）",
                    x => x.Flag != null && x.Flag.Value
                ),
                "xt5"
            ),
            Ledgered(
                Probe(
                    "nullable-bool-value-not",
                    "NULL 許容の bool の列の .Value の否定は col = 0 へ翻訳する",
                    x => x.Flag != null && !x.Flag.Value
                ),
                "xt5"
            ),
            Ledgered(
                OrderedProbe(
                    "nullable-bool-value-ordering",
                    "NULL 許容の bool の列の .Value で昇順に並べる（false が先）",
                    x => x.Flag != null,
                    x => x.Flag!.Value,
                    descending: false
                ),
                "xt5"
            ),
            Ledgered(
                OrderedProbe(
                    "nullable-bool-value-ordering-descending",
                    "NULL 許容の bool の列の .Value で降順に並べる（true が先）",
                    x => x.Flag != null,
                    x => x.Flag!.Value,
                    descending: true
                ),
                "xt5"
            ),
            // ---- 4 回目の効果測定の 4XT1：SQL Server の Include のある取得（FOR JSON）は浮動小数点の列を選択リストで
            //      CONVERT(varchar(30), …, 3) AS [Ratio] と書くので、ORDER BY の素の [ratio] が大文字小文字を区別しない別名に結び付いて
            //      文字列の順で並ぶ。Include の無い取得（対照）・money の列（CONVERT しない＝対照）・.Value 越しのキー・降順と Take の隣 ----
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-include",
                    "浮動小数点の列で昇順に並べ、子を Include して読む（SQL Server の FOR JSON の経路）",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: false,
                    include: true
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-include-descending-take",
                    "浮動小数点の列で降順に並べ、子を Include して先頭の 3 行を取る（並びの誤りが違う行になる）",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: true,
                    include: true,
                    take: 3
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-value-include-take",
                    "NULL でない浮動小数点の列の .Value で昇順に並べ、子を Include して先頭の 2 行を取る（.Value を外した素の列の腕）",
                    x => x.Ratio != null,
                    x => x.Ratio!.Value,
                    descending: false,
                    include: true,
                    take: 2
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-plain-take",
                    "浮動小数点の列で昇順に並べて先頭の 3 行を取る（Include の無い取得＝対照）",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: false,
                    take: 3
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-price-include",
                    "money の列で昇順に並べ、子を Include して読む（選択リストで CONVERT しない列＝対照）",
                    x => x.Price != null,
                    x => x.Price,
                    descending: false,
                    include: true
                ),
                "4xt1"
            ),
            // 4XT1 の隣の腕：ページングの Skip だけ・Skip と Take、NULL の行を含むキー（C# の OrderBy は null を最小に置く）、2 本目のキー、
            // FirstOrDefaultAsync（FOR JSON の経路の ORDER BY を通る取得の形）
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-include-skip",
                    "浮動小数点の列で昇順に並べ、子を Include して先頭の 1 行を飛ばす（OFFSET だけの形）",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: false,
                    include: true,
                    skip: 1
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-include-descending-skip-take",
                    "浮動小数点の列で降順に並べ、子を Include して 1 行を飛ばして 2 行を取る",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: true,
                    include: true,
                    take: 2,
                    skip: 1
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-with-nulls-include",
                    "NULL の行を含む浮動小数点の列で昇順に並べ、子を Include して読む（NULL の行が先）",
                    x => x.ProbeId > 0,
                    x => x.Ratio,
                    descending: false,
                    include: true
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-with-nulls-include-descending",
                    "NULL の行を含む浮動小数点の列で降順に並べ、子を Include して読む（NULL の行が後）",
                    x => x.ProbeId > 0,
                    x => x.Ratio,
                    descending: true,
                    include: true
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-active-then-ratio-include",
                    "bool の列で並べ、同じ値の行を浮動小数点の列で並べて子を Include して読む（浮動小数点の列が 2 本目のキー）",
                    x => x.Ratio != null,
                    x => x.IsActive,
                    descending: false,
                    include: true,
                    thenKey: x => x.Ratio
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-ratio-include-descending-first",
                    "浮動小数点の列で降順に並べ、子を Include して FirstOrDefaultAsync で先頭の 1 行を読む",
                    x => x.Ratio != null,
                    x => x.Ratio,
                    descending: true,
                    include: true,
                    first: true
                ),
                "4xt1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-sign-cast-value-include",
                    "符号だけの変換を .Value 越しに読むキーで並べ、子を Include して読む（SQL に包んだ列は表の別名で修飾しない腕）",
                    x => x.ProbeId > 0,
                    x => ((uint?)x.ProbeId)!.Value,
                    descending: true,
                    include: true
                ),
                "4xt1"
            ),
            // ---- 並びの重複キー（台帳 tl1）：SqlQuery の OrderBy は前の並びの後ろへ足す（ThenBy と同じ）ので、同じキーを 2 回並べると
            //      SQL Server が ORDER BY の重複（Msg 169）で断っていた。2 本目の同じキーは並びを変えないので SQL へ出さない。
            //      基底は最後に probe_id で並べるので、キーが probe_id の行はそれだけで重複になる。向き・離れた重複・同じ列に読む別の式・
            //      Include（FOR JSON の別名）・ページング・First の隣 ----
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-same-direction",
                    "probe_id で昇順に並べ、同じ値の行をもう一度 probe_id の昇順に並べる（同じキー・同じ向きの重複）",
                    x => x.ProbeId > 0,
                    x => x.ProbeId,
                    descending: false
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-opposite-direction",
                    "probe_id で降順に並べ、同じ値の行を probe_id の昇順に並べる（同じキー・逆の向きの重複。2 本目は並びを変えない）",
                    x => x.ProbeId > 0,
                    x => x.ProbeId,
                    descending: true
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-include",
                    "probe_id で並べて子を Include して読む（SQL Server の FOR JSON の経路＝根の表の別名で修飾した列の重複）",
                    x => x.ProbeId > 0,
                    x => x.ProbeId,
                    descending: false,
                    include: true
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-non-adjacent-take",
                    "probe_id・bool の列・probe_id の順に並べて先頭の 3 行を取る（離れた重複とページング）",
                    x => x.ProbeId > 0,
                    x => x.ProbeId,
                    descending: true,
                    take: 3,
                    thenKey: x => x.IsActive
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-include-skip-take",
                    "bool の列・probe_id・probe_id の順に並べ、子を Include して 1 行飛ばして 3 行を取る（FOR JSON の経路の OFFSET FETCH）",
                    x => x.ProbeId > 0,
                    x => x.IsActive,
                    descending: true,
                    include: true,
                    take: 3,
                    skip: 1,
                    thenKey: x => x.ProbeId
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-first",
                    "probe_id で降順に並べ、FirstOrDefaultAsync で先頭の 1 行を読む（重複したキーと TOP の経路）",
                    x => x.ProbeId > 0,
                    x => x.ProbeId,
                    descending: true,
                    first: true
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-preserving-conversion",
                    "long へ広げた probe_id で並べる（値を保つ変換は素の列と同じ列名に読み、最後の probe_id と重なる）",
                    x => x.ProbeId > 0,
                    x => (long)x.ProbeId,
                    descending: true
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-nullable-bool-value",
                    "NULL 許容の bool の列の .Value と素の列で 2 回並べる（どちらも同じ列名に読む。NULL の行は != null で外す）",
                    x => x.Flag != null,
                    x => x.Flag!.Value,
                    descending: true,
                    thenKey: x => x.Flag
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-duplicate-key-sign-cast",
                    "符号だけの変換のキー（CASE の式）で 2 回並べる（同じ式の重複）",
                    x => x.ProbeId > 0,
                    x => (uint)x.ProbeId,
                    descending: true,
                    thenKey: x => (uint)x.ProbeId
                ),
                "tl1"
            ),
            // ---- 5HA1（台帳 tl1）：値を変える変換を外に持つ並びのキー（負の値を持つ式の符号だけの変換・小数を落とす変換・変換だけのキー）は、
            //      C# の並び（負の値を折り返して後ろへ回す・同じ整数へ落ちた行を同じキーとみなす）で並べる。object への箱詰めだけのキーは対照 ----
            Ledgered(
                OrderedProbe(
                    "ordering-sign-cast-negative-key",
                    "probe_id - 5 を uint へ変換したキーで昇順に並べる（C# は負の値を折り返して後ろへ回す）",
                    x => x.ProbeId > 0,
                    x => (uint)(x.ProbeId - 5),
                    descending: false
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-truncating-cast-then-id",
                    "ratio の 1/10 を int へ落としたキーで並べ、同じ値の行を probe_id の降順に並べる（C# は -0.15・0.0125・0.925 を同じ 0 とみなす）",
                    x => x.Ratio != null,
                    x => (int)(x.Ratio!.Value * 0.1),
                    descending: false,
                    thenKey: x => -x.ProbeId
                ),
                "tl1"
            ),
            Ledgered(
                OrderedProbe(
                    "ordering-cast-only-key",
                    "ratio を long へ落としてから ulong へ変換したキーで昇順に並べる（列どうしの式を持たない変換だけのキー。C# は -1 を ulong の上限へ折り返す）",
                    x => x.Ratio != null,
                    x => (ulong)(long)x.Ratio!.Value,
                    descending: false
                ),
                "tl1"
            ),
            OrderedProbe(
                "ordering-boxing-only-key",
                "probe_id で降順に並べる（キーの外にあるのは object への箱詰めだけで、値を変える変換を持たない）",
                x => x.ProbeId > 0,
                x => x.ProbeId,
                descending: true
            ) with
            {
                Tag = RowTag.Control(
                    "ordering-sign-cast-negative-key",
                    "並びのキーの外の object への箱詰めだけをはがす形は、値を変える変換を外に持たないので素の列で並べた答えのまま（値を変える変換を残す直しが箱詰めまで残さないことを照らす）"
                ),
            },
            // ---- 5HA2（台帳 tl2）：ICollection<T> でない利用者の型の自前の Contains（IEnumerable<decimal> を列挙でき、±0.5 の幅で比べる）× int の列。
            //      C# は利用者の Contains で比べる ----
            Ledgered(
                Probe(
                    "user-decimal-tolerance-contains-int-column",
                    "IEnumerable<decimal> と ±0.5 で比べる自前の Contains を持つ利用者の型（ICollection<T> でない）× int の列",
                    x => ToleranceSet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            // ---- 6HA2（台帳 ha4）：整数と decimal の等値・Contains の整数の側の中に、整数と decimal の等値（条件式の条件）を持つ形。
            //      外が整数どうしの等値の形は対照 ----
            Ledgered(
                Probe(
                    "int-conditional-with-decimal-equality-equals-decimal",
                    "条件式の中の probe_id == 3m を整数の側に持つ、整数と decimal の等値（外も中も整数と decimal の等値）",
                    x => (x.ProbeId == 3m ? 1 : 0) == 1m
                ),
                "ha4"
            ),
            Ledgered(
                Probe(
                    "decimal-list-contains-int-conditional-with-decimal-equality",
                    "条件式の中の probe_id == 3m を項目に持つ、decimal のリストの Contains",
                    x => OneDecimal.Contains(x.ProbeId == 3m ? 1 : 0)
                ),
                "ha4"
            ),
            Probe(
                "int-conditional-with-decimal-equality-equals-int",
                "条件式の中の probe_id == 3m を整数の側に持つ、整数どうしの等値",
                x => (x.ProbeId == 3m ? 1 : 0) == 1
            ) with
            {
                Tag = RowTag.Control(
                    "int-conditional-with-decimal-equality-equals-decimal",
                    "外の等値が整数どうしなら、中の整数と decimal の等値だけが整数と decimal の比べになる（外の書き換えが中の等値を書き換えずに残す形と見分ける）"
                ),
            },
            // ---- 4XB3：[ で始まる列名 [memo の子を BulkInsertAsync で入れ（SqlBulkCopy は宛先の列名の角括弧を外す）、Include で読み戻す ----
            Ledgered(
                OrderedProbe(
                    "ordering-probe-id-include-bulk-inserted-memo",
                    "[ で始まる列名の子を BulkInsertAsync で入れ、bool の列で並べ（同じ値は probe_id の昇順）、Include で読み戻す",
                    x => x.ProbeId > 0,
                    x => x.IsActive,
                    descending: false,
                    include: true,
                    bulkInsertNotes: true
                ),
                "4xb3"
            ),
            // ---- 4XB3 の隣の腕：probes 自体を BulkInsertAsync で入れる（列名 x]y・group を SqlBulkCopy の対応付けに通す）----
            Ledgered(
                WideProbe(
                    "wide-probes-bulk-inserted",
                    "整数部の大きい probes の行を BulkInsertAsync で入れ、全行を読み戻す（列名 x]y・予約語 group の対応付け）",
                    x => x.ProbeId != 0,
                    bulkInsert: true
                ),
                "4xb3"
            ),
            // ---- 4XT3 の隣の腕：既定でない比較器でつながる Contains の形（QuickER 版は比較器の型を名指しして断る＝ComparerRefusedRowIds）と、
            //      既定の比較器の対照（断らずに IN になる）----
            Ledgered(
                Probe(
                    ComparerStaticEnumerableContains,
                    "比較器を渡した静的な Enumerable.Contains（C# は比較器で 13 と 3 を等しいとみなす）",
                    x => Enumerable.Contains(comparerIds, x.ProbeId, modTenComparer)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerArrayExtensionContains,
                    "配列の拡張メソッドの形で比較器を渡した Contains（C# 14 では MemoryExtensions.Contains に解決される 3 引数の形）",
                    x => comparerIds.Contains(x.ProbeId, modTenComparer)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerSortedSetContains,
                    "比較器を渡した SortedSet の Contains",
                    x => modTenSortedSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerImmutableSetContains,
                    "比較器を持つ ImmutableHashSet の Contains",
                    x => modTenImmutableSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerDictionaryKeysContains,
                    "比較器を渡した Dictionary の Keys の Contains（キーは辞書の比較器で比べる）",
                    x => modTenDictionary.Keys.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerSetNotContains,
                    "比較器を渡した HashSet の Contains の否定",
                    x => !modTenSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-static-contains",
                    "既定の比較器を明示した 3 引数の Contains は IN になる（断りすぎの対照）",
                    x => comparerIds.Contains(x.ProbeId, EqualityComparer<int>.Default)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-null-set-contains",
                    "比較器に null を渡した HashSet（既定の比較器）の Contains は IN になる",
                    x => nullComparerSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-sorted-set-contains",
                    "比較器を渡さない SortedSet の Contains は IN になる",
                    x => defaultSortedSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-dictionary-keys-contains",
                    "比較器を渡さない Dictionary の Keys の Contains は IN になる",
                    x => defaultDictionary.Keys.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    ComparerOrdinalStringSetContains,
                    "既定と同じ比べ方の比較器（StringComparer.Ordinal）を渡した HashSet<string> の Contains も、既定のインスタンスでないので断る（DB は照合順序で比べ、比較器とそろう保証が無い）",
                    x => ordinalNames.Contains(x.Name!)
                ),
                "4xt3"
            ),
            // ---- 比較器を委ねる包み（台帳 tl2）：中身の比較器へ委ねる包み（ReadOnlySet・ReadOnlyDictionary のキー）・SortedList のキー・
            //      SortedSet の範囲のビュー・インターフェイスの型の受け手は、答える Contains の比較器で判定し、既定でない比較器は名指しして断る
            //      （ComparerRefusedRowIds）。既定の比較器の対照は IN になる ----
            Ledgered(
                Probe(
                    ComparerReadOnlySetContains,
                    "比較器を渡した HashSet を包む ReadOnlySet の Contains（中身の比較器で比べる）",
                    x => modTenReadOnlySet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    ComparerReadOnlyDictionaryKeysContains,
                    "比較器を渡した Dictionary の AsReadOnly().Keys の Contains（辞書の比較器で比べる）",
                    x => modTenReadOnlyKeys.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    ComparerSortedListKeysContains,
                    "比較器を渡した SortedList の Keys の Contains（SortedList の比較器で比べる）",
                    x => modTenSortedListKeys.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    ComparerSortedSetViewContains,
                    "比較器を渡した SortedSet の範囲のビュー（GetViewBetween）の Contains（SortedSet の派生で、同じ比較器で比べる）",
                    x => modTenSortedSetView.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    ComparerInterfaceSetContains,
                    "比較器を渡した HashSet を ICollection<int> の変数で受けた Contains（実行時の型の実装で判定する）",
                    x => modTenInterfaceSet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    ComparerStaticSetContains,
                    "比較器を渡した HashSet への静的な Enumerable.Contains（.NET は ICollection<T> の Contains を呼ぶので、集合の比較器で比べる）",
                    x => Enumerable.Contains(modTenSet, x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "comparer-default-readonly-set-contains",
                    "比較器を渡さない HashSet を包む ReadOnlySet の Contains は IN になる（包みの非公開のフィールドを読めることの守りも兼ねる）",
                    x => defaultReadOnlySet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "comparer-default-readonly-dictionary-keys-contains",
                    "比較器を渡さない Dictionary の AsReadOnly().Keys の Contains は IN になる（包みの非公開のフィールドを読めることの守りも兼ねる）",
                    x => defaultReadOnlyKeys.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "comparer-default-sorted-list-keys-contains",
                    "比較器を渡さない SortedList の Keys の Contains は IN になる（非公開のフィールドを読めることの守りも兼ねる）",
                    x => defaultSortedListKeys.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            // ---- 4XT7：利用者が手書きした operator !（値オブジェクトの IsActiveValue に手書きの部分クラスで足した。否定でない意味を持たせ、
            //      [col] = 0 と読むと C# と割れる形にした）は SQL で走らせられないので、QuickER 版の翻訳器が名指しして断る。隣の腕の対照：
            //      NULL 許容の bool の列を bool へ変換した否定（operator ! を持たない）は今までどおり [col] = 0 ----
            Ledgered(
                ValueObjectProbe(
                    ValueObjectUserNotOperator,
                    "値オブジェクトの列に手書きした operator ! は、QuickER 版の翻訳器が名指しして断る（インメモリは C# の operator ! をそのまま実行する）",
                    x => !x.IsActive
                ),
                "4xt7"
            ),
            Ledgered(
                Probe(
                    "nullable-bool-cast-not",
                    "NULL 許容の bool の列を bool へ変換した否定（NULL の行は != null で外す）は operator ! を持たず、[col] = 0 のまま",
                    x => x.Flag != null && !(bool)x.Flag
                ),
                "4xt7"
            ),
            // ---- 4XT4 の隣の腕：Equals のメソッドの形を == として翻訳する腕の、否定・値オブジェクト・SQLite の小数の decimal と、null の値の
            //      Equals（null は束縛せずに受け手の型で決める。受け手と否定の残りの組は下の指摘 #2 の行）----
            Ledgered(
                Probe(
                    "equals-method-nullable-null",
                    "NULL 許容の列の Equals(null) は、C# では NULL の行で真",
                    x => x.Amount.Equals(null)
                ),
                "4xt4"
            ),
            Ledgered(
                Probe(
                    "equals-method-nullable-negated",
                    "NULL 許容の列の !x.Col.Equals(v) は、C# では NULL の行で真（!= と同じ補償）",
                    x => !x.Amount.Equals(amountHundred)
                ),
                "4xt4"
            ),
            // ---- 大文字小文字を区別する Equals と null の値（API レビューの指摘 #2）：受け手（Nullable・NULL にならない値型・値オブジェクト）
            //      × 肯定・否定 × 定数の null・null の変数。文字列の受け手と静的な 2 引数は札 tl3 の大文字小文字を無視する行の隣 ----
            Ledgered(
                Probe(
                    "equals-method-nullable-negated-null",
                    "NULL 許容の列の !x.Col.Equals(null) は、C# では NULL でない行で真",
                    x => !x.Amount.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-nullable-null-variable",
                    "NULL 許容の列と null の変数の Equals は、C# では NULL の行で真",
                    x => x.Amount.Equals(missingAmount)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-nullable-negated-null-variable",
                    "NULL 許容の列と null の変数の Equals の否定は、C# では NULL でない行で真",
                    x => !x.Amount.Equals(missingAmount)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-int-null",
                    "NULL にならない値型の列の Equals(null) は、C# ではどの行でも偽（対照）",
                    x => x.ProbeId.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-int-negated-null",
                    "NULL にならない値型の列の !x.Col.Equals(null) は、C# では全行で真",
                    x => !x.ProbeId.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-equals-method-null",
                    "値オブジェクトの列の Equals(null) は、C# ではどの行でも偽（NULL の行は != null で外す・対照）",
                    x => x.Ratio != null && x.Ratio.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-equals-method-negated-null",
                    "値オブジェクトの列の !x.Col.Equals(null) は、C# では NULL でない行で真（NULL の行は != null で外す）",
                    x => x.Ratio != null && !x.Ratio.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-date-part-negated-null",
                    "日付部品（NULL にならない DateTime）の !Equals(null) は、C# では列が NULL でない行で真（NULL の行は != null で外す）",
                    x => x.At != null && !x.At.Value.Date.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-widened-key-negated-null",
                    "long へ広げた int の列の !Equals(null) は、C# では全行で真",
                    x => !((long)x.ProbeId).Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-widened-key-fraction",
                    "decimal へ広げた int の列と小数の decimal の Equals は、どの行にも当たらない（SQLite は整数と decimal の比べ方を通す）",
                    x => ((decimal)x.ProbeId).Equals(keyFraction)
                ),
                "4xt4"
            ),
            // ---- Equals の引数の日付部品と列どうしの Equals（台帳 tl3）：引数が SQL の側に残る形（列か日付部品）の同じ型の Equals は == と同じ
            //      経路で訳す。日付部品の引数は前は値として評価しようとして断られ、NULL 許容の列どうしは素の a = b で両方 NULL の行
            //      （C# の Nullable<T>.Equals では真）を落としていた。受け手・引数の形・否定・別の型の Equals(object)・IgnoreCase の隣。
            //      C# が例外になる行（.Value の NULL・文字列の受け手の NULL）は != null で外す ----
            Ledgered(
                Probe(
                    "equals-method-date-part-argument-column-receiver",
                    "NULL 許容の日付の列の Equals に、別の日時の列の日付部品（.Value.Date）を渡す",
                    x => x.LegacyAt != null && x.Day.Equals(x.LegacyAt.Value.Date)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-date-part-argument-int-receiver",
                    "int の列の型つきの Equals(int) に、日時の列の日付部品（.Value.Month）を渡す",
                    x => x.At != null && x.ProbeId.Equals(x.At.Value.Month)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-date-part-both-sides",
                    "日付部品（.Value.Year）を受け手にした Equals に、別の列の日付部品を渡す",
                    x =>
                        x.At != null
                        && x.LegacyAt != null
                        && x.At.Value.Year.Equals(x.LegacyAt.Value.Year)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-date-part-receiver-column-argument",
                    "日付部品（.Value.Date）を受け手にした Equals に、NULL 許容の日付の列を渡す（Equals(object)・列が NULL の行は偽）",
                    x => x.LegacyAt != null && x.LegacyAt.Value.Date.Equals(x.Day)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-date-part-argument-negated",
                    "日付部品を引数にした Equals の否定は、受け手の列が NULL の行で真（!= と同じ補償）",
                    x => x.LegacyAt != null && !x.Day.Equals(x.LegacyAt.Value.Date)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-object-date-part-argument-other-type",
                    "int の列の Equals(object) に long へ広げた日付部品を渡すと、C# は型が違うのでどの行にも当たらない（1 = 0 の対照）",
                    x => x.At != null && x.ProbeId.Equals((object)(long)x.At.Value.Month)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-nullable-columns",
                    "NULL 許容の日時の列どうしの Equals は、両方 NULL の行で真（C# の Nullable<T>.Equals）",
                    x => x.At.Equals(x.At2)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-nullable-columns-negated",
                    "NULL 許容の日時の列どうしの Equals の否定は、片側だけ NULL の行で真",
                    x => !x.At.Equals(x.At2)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-string-columns",
                    "文字列の列どうしの Equals(object)（同じ型の引数は == として訳す。受け手の NULL の行は != null で外す。引数の列が NULL の行は偽）",
                    x => x.Name != null && x.Name.Equals((object?)x.Group)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-method-string-columns-ignore-case",
                    "文字列の列どうしの大文字小文字を無視する Equals は、今までどおり LOWER どうしの比べ（== の経路に入れない対照）",
                    x =>
                        x.Name != null && x.Name.Equals(x.Group, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-equals-method-other-value-object-column",
                    "値オブジェクトの列の Equals に型の違う値オブジェクトの列を渡すと、C# は型が違うのでどの行にも当たらない（値オブジェクトの列の型は列ごとに違う）",
                    x => x.Name != null && x.Name.Equals(x.Group)
                ),
                "tl3"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-equals-method",
                    "値オブジェクトの列の型つきの Equals（NULL の行は != null で外す）",
                    x => x.Ratio != null && x.Ratio.Equals(voRatioSeed)
                ),
                "4xt4"
            ),
            // ---- 4XT5 の隣の腕：要素の型が object の並び（List・null の要素）と、Equals(object) の別の型の値・同じ型の列（畳まない対照）----
            Ledgered(
                Probe(
                    "boxed-list-contains-other-type",
                    "要素の型が object の List の Contains は、実行時の型の違う要素（int の列と long の 3）に当たらない",
                    x => boxedKeys.Contains(x.ProbeId)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-list-contains-user-equals-element",
                    "要素の型が object の List の Contains は要素の Equals(object) を呼ぶので、3 と等しいと答える利用者の型の要素が 3 の行に当たる",
                    x => userEqualsKeys.Contains(x.ProbeId)
                ),
                "4xt5"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-boxed-list-contains-generated-other-type",
                    "要素の型が object の List の Contains は、生成の別の値オブジェクト（同じ値の 3）の要素に当たらない（生成の Equals(object) は型の違う値を等しくしない）",
                    x => generatedOtherTypeKeys.Contains(x.ProbeId)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-array-with-null-contains",
                    "null の要素を含む要素の型が object の配列の Contains は、NULL の行と同じ型の要素に当たり、別の型の要素（long）に当たらない",
                    x => boxedAmountsWithNull.Contains(x.Amount)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "nullable-float-equals-object-decimal",
                    "NULL 許容の浮動小数点の列の Equals(object) と decimal の値は、どの行にも当たらない",
                    x => x.Ratio.Equals((object)ratioAsDecimal)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "nullable-money-equals-object-double",
                    "NULL 許容の money の列の Equals(object) と double の値は、どの行にも当たらない",
                    x => x.Price.Equals((object)priceAsDouble)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "int-key-equals-object-own-column-same-type",
                    "同じ型の列を箱詰めした Equals(object) は、どの行でも真（畳まない対照）",
                    x => x.ProbeId.Equals((object)x.ProbeId)
                ),
                "4xt5"
            ),
            // 4XT5 の隣：両辺の静的な型が object の == / != は C# では参照の比較で、箱に入れた値はどの行でも等しくなく、読み戻した文字列は
            // 比べる値と別のインスタンスなので、型の種類を見ずに断る（片側だけ object の形も参照の比較）。null の定数との比較（左右）・Equals の腕は断らない対照
            Ledgered(
                BigParent(
                    "boxed-decimal-bigint-equals-boxed-value",
                    "decimal へ広げて箱に入れた bigint の列と箱に入れた decimal の値の == は、C# では参照の比較（どの行にも当たらない）なので断る",
                    p => (object)(decimal)p.Id == (object)bigintHit
                ),
                "4xt5"
            ),
            Ledgered(
                BigParent(
                    "boxed-decimal-bigint-not-equals-boxed-value",
                    "decimal へ広げて箱に入れた bigint の列と箱に入れた decimal の値の != は、C# では参照の比較（全行に当たる）なので断る",
                    p => (object)(decimal)p.Id != (object)bigintHit
                ),
                "4xt5"
            ),
            Ledgered(
                BigParent(
                    "boxed-decimal-bigint-equals-method-boxed-value",
                    "decimal へ広げて箱に入れた bigint の列の Equals と箱に入れた decimal の値は、値の等値で行 1 に当たる（断らない対照）",
                    p => ((object)(decimal)p.Id).Equals((object)bigintHit)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-nullable-amount-equals-null",
                    "箱に入れた NULL 許容の decimal の列と null の == は、NULL の行に当たる（断らない対照）",
                    x => (object?)x.Amount == null
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-nullable-amount-not-equals-null",
                    "箱に入れた NULL 許容の decimal の列と null の != は、NULL でない行に当たる（断らない対照）",
                    x => (object?)x.Amount != null
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "null-equals-boxed-nullable-amount",
                    "null と箱に入れた NULL 許容の decimal の列の ==（null の定数が左）は、NULL の行に当たる（断らない対照）",
                    x => null == (object?)x.Amount
                ),
                "4xt5"
            ),
#pragma warning disable CS0252, CS0253 // 片側だけ object の == は参照の比較になる（この行が確かめる形そのもの）
            Ledgered(
                Probe(
                    "boxed-name-one-side-object-value",
                    "文字列の列と object へ上げた文字列の値の ==（片側だけ object）は、式木の左は文字列のままでも C# では参照の比較（読み戻した文字列はどの行にも当たらない）なので断る",
                    x => x.Name == (object)name
                ),
                "4xt5"
            ),
            // ---- 7QF1：列を読まない配列の Contains（C# 14 では ReadOnlySpan への変換と MemoryExtensions.Contains の呼び出しになる）を、
            //      条件の && の左・|| の左・! の中・条件演算子で畳む ----
            Ledgered(
                Probe(
                    "value-only-array-contains-and",
                    "列を読まない配列の Contains が && の左で真なら、右の列の条件だけで行が決まる",
                    x => names.ToArray().Contains(name) && x.ProbeId >= 2
                ),
                "m7-qf1-value-only-span"
            ),
            Ledgered(
                Probe(
                    "value-only-array-contains-or",
                    "列を読まない配列の Contains が || の左で偽なら、右の列の条件だけで行が決まる",
                    x => ids.Contains(boxedNumber) || x.ProbeId == 1
                ),
                "m7-qf1-value-only-span"
            ),
            Ledgered(
                Probe(
                    "value-only-array-contains-not",
                    "列を読まない配列の Contains の ! が真なら、右の列の条件だけで行が決まる",
                    x => !ids.Contains(boxedNumber) && x.ProbeId == 1
                ),
                "m7-qf1-value-only-span"
            ),
            Ledgered(
                Probe(
                    "value-only-array-contains-conditional",
                    "列を読まない配列の Contains で値を選ぶ条件演算子は、選んだ値で列と比べる",
                    x => x.ProbeId == (ids.Contains(boxedNumber) ? 1 : 2)
                ),
                "m7-qf1-value-only-span"
            ),
            Ledgered(
                Probe(
                    "value-only-list-contains-and",
                    "列を読まない List の Contains（span を使わない形）が && の左で真なら、右の列の条件だけで行が決まる（対照）",
                    x => names.Contains(name) && x.ProbeId >= 2
                ),
                "m7-qf1-value-only-span"
            ),
            Ledgered(
                Probe(
                    "value-only-string-equals-boxed-other-instance",
                    "列を読まない文字列と object の ==（内容の同じ別のインスタンス）は C# では参照の比較で偽になり、どの行も返さない",
                    x => name == otherNameBoxed
                ),
                "m6api-a2-value-only-string-reference"
            ),
            Ledgered(
                Probe(
                    "value-only-string-equals-boxed-same-instance",
                    "列を読まない文字列と object の ==（同じインスタンス）は真になり、全行を返す（対照）",
                    x => name == sameNameBoxed
                ),
                "m6api-a2-value-only-string-reference"
            ),
            Ledgered(
                Probe(
                    "value-only-string-equals-boxed-int",
                    "列を読まない文字列と箱に入れた int の == は C# では参照の比較で偽になり、どの行も返さない（例外にしない）",
                    x => name == boxedInt
                ),
                "m6api-a2-value-only-string-reference"
            ),
            Ledgered(
                Probe(
                    "value-only-boxed-other-instance-equals-string",
                    "列を読まない object と文字列の ==（左が object・内容の同じ別のインスタンス）は参照の比較で偽になる（式木の左が object の対照）",
                    x => otherNameBoxed == name
                ),
                "m6api-a2-value-only-string-reference"
            ),
#pragma warning restore CS0252, CS0253
            Ledgered(
                Probe(
                    "boxed-name-equals-boxed-name-value",
                    "object へ上げた文字列の列と object へ上げた文字列の値の == は、C# では参照の比較（読み戻した文字列はどの行にも当たらない）なので断る",
                    x => (object?)x.Name == (object)name
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-name-equals-boxed-same-column",
                    "object へ上げた文字列の列どうし（同じ列）の == も、両辺の静的な型が object なので断る（C# では同じ参照で全行に当たるが、型の種類を見ずに断る）",
                    x => (object?)x.Name == (object?)x.Name
                ),
                "4xt5"
            ),
            // ---- 4XT2 の隣の腕：値オブジェクトの列の順序の演算子（null を最小とみなす）の、値が左・否定・列どうし、と値オブジェクトの
            //      要素に null を含む IN・NOT IN（ratio は NULL の行を持つ） ----
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-value-left-greater",
                    "値が左の > は列が小さい側（v > col＝col < v）なので、NULL の行にも当たる",
                    x => voRatioOne > x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-value-left-less-or-equal",
                    "値が左の <= は列が大きい側（v <= col＝col >= v）なので、NULL の行に当たらない",
                    x => voRatioOne <= x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-null-left-greater-or-equal",
                    "null が左の >= は col <= null と同じで、NULL の行だけに当たる",
                    x => voRatioNull >= x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-null-left-less",
                    "null が左の < は col > null と同じで、NULL でない行に当たる",
                    x => voRatioNull < x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-negated-greater",
                    "値オブジェクトの順序の否定 !(col > v) は col <= v と同じで、NULL の行にも当たる",
                    x => !(x.Ratio > voRatioSeed)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-negated-less",
                    "値オブジェクトの順序の否定 !(col < v) は col >= v と同じで、NULL の行に当たらない（v はシードの値＝等しい行が境目）",
                    x => !(x.Ratio < voRatioSeed)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-negated-greater-or-equal",
                    "値オブジェクトの順序の否定 !(col >= v) は col < v と同じで、NULL の行にも当たり、等しい行に当たらない",
                    x => !(x.Ratio >= voRatioSeed)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-negated-less-or-equal",
                    "値オブジェクトの順序の否定 !(col <= v) は col > v と同じで、NULL の行にも等しい行にも当たらない",
                    x => !(x.Ratio <= voRatioSeed)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-negated-less-or-equal-null",
                    "null との <= の否定 !(col <= null) は col > null と同じで、NULL でない行に当たる",
                    x => !(x.Ratio <= voRatioNull)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-column-less-or-equal-itself",
                    "同じ列どうしの <= は、NULL の行どうしも等しいのでどの行にも当たる",
                    x => x.Ratio <= x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-column-greater-or-equal-itself",
                    "同じ列どうしの >= も、どの行にも当たる",
                    x => x.Ratio >= x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-column-less-itself",
                    "同じ列どうしの < は、NULL の行どうしでも当たらない",
                    x => x.Ratio < x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-column-greater-itself",
                    "同じ列どうしの > は、NULL の行どうしでも当たらない",
                    x => x.Ratio > x.Ratio
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-in-list-with-null",
                    "null の要素を含む値オブジェクトのリストの IN は、NULL の行にも当たる",
                    x => voRatiosWithNull.Contains(x.Ratio)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-not-in-list-with-null",
                    "null の要素を含む値オブジェクトのリストの NOT IN は、NULL の行に当たらない",
                    x => !voRatiosWithNull.Contains(x.Ratio)
                ),
                "4xt2"
            ),
            // ---- 4XT2 の隣の腕：値オブジェクトの部分クラスに利用者が手書きした順序の演算子は、生成の順（null が最小）でも SQL の演算子でもない
            //      利用者のコードなので、QuickER 版の翻訳器が名指しして断る（フェーズ 3 の小さな隣のレビューの 4）----
            Ledgered(
                ValueObjectProbe(
                    ValueObjectUserLessOperator,
                    "文字列の値オブジェクトに手書きした operator <（片側が null なら偽・序数で比べる）は、QuickER 版の翻訳器が名指しして断る",
                    x => x.Name < voNameMiddle
                ),
                "4xt2"
            ),
            // ---- 4XT3 の隣の腕：string の Comparer<string>.Default はカルチャで比べるので既定の等値でなく断る。静的な 3 引数の Contains の
            //      3 つめが比較器でない利用者の拡張メソッドは、比較器の断りに通さず翻訳できない式として断る（フェーズ 3 の小さな隣のレビューの 3・6）----
            Ledgered(
                Probe(
                    ComparerDefaultStringSortedSetContains,
                    "比較器を渡さない SortedSet<string> の Contains（Comparer<string>.Default はカルチャで比べ、既定の等値でない）は断る",
                    x => defaultStringSortedSet.Contains(x.Name!)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    StaticContainsNonComparerThirdArgument,
                    "3 つめの引数が比較器でない利用者の拡張メソッドの Contains は、比較器の断りでなく翻訳できない式として断る",
                    x => comparerIds.Contains(x.ProbeId, true)
                ),
                "4xt3"
            ),
            // ---- 4XT5 の直しの退行の受け入れ：インスタンスの Contains の受け手の形。受け手が比べる値を列挙する形（IEnumerable<T>・
            //      非ジェネリックの IList）は IN、列挙しても key が出ない形（ILookup・KeyedCollection・非ジェネリックの辞書）は断る ----
            .. ContainsReceiverShapes(comparerIds)
                .Select(shape =>
                    Ledgered(Probe(shape.Id, shape.Description, shape.Predicate), shape.Ledger)
                ),
            // ---- 比較器つきの集合と既定の比較器の配列の上の LINQ の演算子の結果の Contains（5S2T5）----
            .. ComparerLinqReceiverShapes(modTenSet, comparerIds)
                .Select(shape =>
                    Ledgered(Probe(shape.Id, shape.Description, shape.Predicate), "4xt3")
                ),
            // ---- 値オブジェクトの部分クラスに手書きした ==・!=（大文字小文字を無視）と Equals(string)（5XTA1・5XTA2）----
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-value",
                    "大文字小文字を無視する手書きの == と値（A]B は a]b の行に当たる）",
                    x => x.XY == voXyUpper
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-not-equals-value",
                    "大文字小文字を無視する手書きの != と値",
                    x => x.XY != voXyUpper
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-negated-value",
                    "大文字小文字を無視する手書きの == と値の否定",
                    x => !(x.XY == voXyUpper)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-null-variable",
                    "手書きの == と null の変数（両方 null なら真）",
                    x => x.XY == voXyNull
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-not-equals-null-variable",
                    "手書きの != と null の変数",
                    x => x.XY != voXyNull
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equality-negated-null-variable",
                    "手書きの == と null の変数の否定",
                    x => !(x.XY == voXyNull)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equals-string",
                    "大文字小文字を無視する手書きの Equals(string)（ガードは組み込みの参照の比較で、手書きの != を通らない）",
                    x => (object?)x.XY != null && x.XY.Equals("A]B")
                ),
                "4xt4"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-equals-string-negated",
                    "大文字小文字を無視する手書きの Equals(string) の否定",
                    x => (object?)x.XY != null && !x.XY.Equals("A]B")
                ),
                "4xt4"
            ),
            // ---- 値オブジェクトの Equals(TSelf) の上書き（大文字小文字を無視）と、Equals(object) を基底へ委ねるだけの上書きの対照（6S2T8）----
            // Equals の行のガードは (object?) の参照の比較にする（生成の != は上書きした Equals を通るので、ガードのまま書くと != が先に断られ、
            // Equals の経路を見ない。QuickER 版の断片は断る式 x.….Equals( まで見る）
            Ledgered(
                ValueObjectProbe(
                    "vo-group-user-equals-operator",
                    "Equals(GroupValue) を上書きした値オブジェクトの ==（基底の == は Equals を通るので大文字小文字を無視する）",
                    x => x.Group == voGroupUpper
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-group-user-equals-method",
                    "Equals(GroupValue) を上書きした値オブジェクトの Equals",
                    x => (object?)x.Group != null && x.Group.Equals(voGroupUpper)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-group-user-equals-object",
                    "Equals(GroupValue) を上書きした値オブジェクトの Equals(object)",
                    x => (object?)x.Group != null && x.Group.Equals((object)voGroupUpper)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-equals-object",
                    "上書きの無い生成の値オブジェクトの Equals(object)（同じ型の値。== と同じに訳す）",
                    x => x.Ratio != null && x.Ratio.Equals((object)voRatioSeed)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-group-user-equals-list-contains",
                    "Equals(GroupValue) を上書きした値オブジェクトの List の Contains（既定の比較器は上書きした Equals を呼ぶ）",
                    x => voGroupsUpper.Contains(x.Group)
                ),
                "tl2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-group-user-equals-hash-set-contains",
                    "Equals(GroupValue) を上書きした値オブジェクトの HashSet の Contains",
                    x => voGroupSetUpper.Contains(x.Group)
                ),
                "tl2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ansi-base-only-equals-operator",
                    "Equals(object) を基底へ委ねるだけの値オブジェクトの ==（素の等値と同じ）",
                    x => x.Ansi == voAnsiAbc
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ansi-base-only-equals-method",
                    "Equals(object) を基底へ委ねるだけの値オブジェクトの Equals",
                    x => (object?)x.Ansi != null && x.Ansi.Equals(voAnsiAbc)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ansi-base-only-equals-list-contains",
                    "Equals(object) を基底へ委ねるだけの値オブジェクトの List の Contains",
                    x => voAnsis.Contains(x.Ansi)
                ),
                "tl2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ansi-base-only-equals-hash-set-contains",
                    "Equals(object) を基底へ委ねるだけの値オブジェクトの HashSet の Contains",
                    x => voAnsiSet.Contains(x.Ansi)
                ),
                "tl2"
            ),
            // ---- 生成のバイナリの値オブジェクトの == と IN（基底 ValueObjectBinaryBase が上書きする型つきの Equals は生成のコードで、
            // 利用者の Equals として断らない。末尾の 0x00 だけが違う行には当たらない）----
            Ledgered(
                ValueObjectProbe(
                    "vo-bin-generated-equals-value",
                    "生成のバイナリの値オブジェクトの == は、バイトの列が同じ行だけに当たる",
                    x => x.Bin == voBin01
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-bin-generated-list-contains",
                    "生成のバイナリの値オブジェクトの List の Contains は、バイトの列が同じ行だけに当たる",
                    x => voBins.Contains(x.Bin)
                ),
                "4xt2"
            ),
            // ---- 順序の値オブジェクトの基底の partial に手書きした値オブジェクトと素の値の < と >（片側が null なら偽。6S2T2）----
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-user-ordered-raw-less",
                    "基底に手書きした operator <(基底, double)",
                    x => x.Ratio < ratioLimit
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-user-ordered-raw-greater",
                    "基底に手書きした operator >(基底, double)",
                    x => x.Ratio > ratioLimit
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-user-ordered-raw-less-negated",
                    "基底に手書きした operator <(基底, double) の否定（NULL の行で真）",
                    x => !(x.Ratio < ratioLimit)
                ),
                "4xt2"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-user-ordered-raw-greater-negated",
                    "基底に手書きした operator >(基底, double) の否定",
                    x => !(x.Ratio > ratioLimit)
                ),
                "4xt2"
            ),
            // ---- 値オブジェクトに手書きした explicit operator bool（Alice だけが真。6S2T3）----
            Ledgered(
                ValueObjectProbe(
                    "vo-name-user-bool",
                    "文字列の値オブジェクトに手書きした explicit operator bool",
                    x => x.Name != null && (bool)x.Name!
                ),
                "4xt7"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-name-user-bool-double-not",
                    "文字列の値オブジェクトに手書きした explicit operator bool の二重否定",
                    NegateRight<Vo.ProbeEntity>(x => x.Name != null && (bool)x.Name!, 2)
                ),
                "4xt7"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-name-user-bool-not",
                    "文字列の値オブジェクトに手書きした explicit operator bool の否定",
                    x => x.Name != null && !(bool)x.Name!
                ),
                "4xt7"
            ),
            // 両端だけを列挙する型なので、値の IN へ書き換えると、間の値の行が黙って落ちる
            Ledgered(
                ValueObjectProbe(
                    "vo-name-user-range-contains",
                    "値オブジェクトの列を、利用者の範囲の型の自前の Contains で比べる",
                    x => voNameRange.Contains(x.Name)
                ),
                "tl2"
            ),
            // ---- 利用者の拡張メソッドの Contains（大文字小文字を無視）と Queryable.Contains（5XTA4）----
            Ledgered(
                Probe(
                    "user-extension-contains-static",
                    "大文字小文字を無視する利用者の拡張メソッド Contains(string[], string?) を静的に呼ぶ",
                    x =>
                        TranslatorParityUserExtensions.IgnoreCaseStringArrayExtensions.Contains(
                            upperNames,
                            x.Name
                        )
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "user-extension-contains-static-negated",
                    "大文字小文字を無視する利用者の拡張メソッドの否定",
                    x =>
                        !TranslatorParityUserExtensions.IgnoreCaseStringArrayExtensions.Contains(
                            upperNames,
                            x.Name
                        )
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "queryable-contains-over-list",
                    "List を AsQueryable にした受け手の Queryable.Contains",
                    x => names.AsQueryable().Contains(x.Name)
                ),
                "tl2"
            ),
            // ---- Contains を上書き・明示で再実装した派生と、上書きしない派生の対照（5XTB2）----
            Ledgered(
                Probe(
                    "contains-receiver-array-list-overriding-contains",
                    "Contains(object) を大文字小文字を無視するように上書きした ArrayList の派生",
                    x => ignoreCaseArrayList.Contains(x.Name)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-array-list-subclass",
                    "Contains を上書きしない ArrayList の派生（IN のまま）",
                    x => plainArrayList.Contains(x.Name)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-sorted-set-overriding-contains",
                    "Contains を 1 つ前の値も当てるように上書きした SortedSet<int> の派生",
                    x => neighborSet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-sorted-set-subclass",
                    "Contains を上書きしない SortedSet<int> の派生（IN のまま）",
                    x => plainSortedSet.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-list-explicit-contains-instance",
                    "ICollection<int>.Contains を明示で再実装した List<int> の派生のインスタンスの Contains（List<int>.Contains を呼ぶ）",
                    x => explicitContainsList.Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-list-explicit-contains-static",
                    "ICollection<int>.Contains を明示で再実装した List<int> の派生の静的な Enumerable.Contains（再実装した Contains を呼ぶ）",
                    x => Enumerable.Contains(explicitContainsList, x.ProbeId)
                ),
                "tl2"
            ),
            // ---- 利用者の暗黙の変換と下向きの変換を通した受け手（5XTB5）----
            Ledgered(
                Probe(
                    "contains-receiver-user-conversion-to-list",
                    "要素を絞る暗黙の変換で List<int> にした利用者の型の Contains",
                    x => ((List<int>)tagBag).Contains(x.ProbeId)
                ),
                "tl2"
            ),
            Ledgered(
                Probe(
                    "contains-receiver-downcast-from-object",
                    "object に入れた List<int> を下向きに変換した Contains",
                    x => ((List<int>)boxedList).Contains(x.ProbeId)
                ),
                "tl2"
            ),
            // ---- 利用者の変換演算子を通した日付部品（4 月始まりの年度。6XTB7）----
            Ledgered(
                Probe(
                    "user-conversion-date-part-fiscal-year",
                    "DateTime から 4 月始まりの年度の型への暗黙の変換を通した Year",
                    x => x.At != null && ((FiscalDate)x.At.Value).Year == 2023
                ),
                "xt4"
            ),
            // ---- 列の側の数でない変換：DateTime から DateTimeOffset（C# は列を実行する機械の時差で変換する）と値オブジェクトの利用者の変換（5S2T11）----
            Ledgered(
                Probe(
                    "column-datetime-to-offset-greater-or-equal",
                    "DateTime の列と DateTimeOffset の値の >=（列の側の BCL の暗黙の変換）",
                    x => x.At >= ColumnOffsetInstantUtc
                ),
                "xt4"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-conversion-to-string",
                    "値オブジェクトの列に利用者が書いた明示の変換 (string)（値の後ろに ! を足す・null は ! だけ）",
                    x => (string)x.XY == "a]b!"
                ),
                "xt4"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-xy-user-conversion-to-string-like",
                    "値オブジェクトの列に利用者が書いた明示の変換 (string) を受け手にした EndsWith",
                    x => ((string)x.XY).EndsWith("]b!")
                ),
                "xt4"
            ),
            // ---- ValueType へ箱詰めした列（6XTB10）----
            Ledgered(
                Probe(
                    "boxed-value-type-equals-self",
                    "ValueType へ箱詰めした自分自身との Equals",
                    x => x.ProbeId.Equals((ValueType)x.ProbeId)
                ),
                "4xt5"
            ),
            Ledgered(
                Probe(
                    "boxed-value-type-list-contains-other-type",
                    "要素が ValueType の List（long の 1）の Contains と ValueType へ箱詰めした int の列（型が違うので等しくない）",
                    x => boxedLongs.Contains((ValueType)x.ProbeId)
                ),
                "4xt5"
            ),
            // ---- 比較器の受け手の反変と既定の比較器（5XTB3）----
            Ledgered(
                Probe(
                    "comparer-contravariant-object-comparer-contains",
                    "Comparer<object>.Default（カルチャで比べる）を反変で渡した SortedSet<string> の Contains",
                    x => contravariantComparerSet.Contains(x.Name!)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-sorted-object-set-contains",
                    "比較器を渡さない SortedSet<object>（Comparer<object>.Default）の Contains",
                    x => objectSortedSet.Contains((object)x.Name!)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-int-comparer-contains",
                    "Comparer<int>.Default を渡した SortedSet<int> の Contains（既定の等値と同じ）",
                    x => defaultComparerIntSet.Contains(x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-date-comparer-contains",
                    "Comparer<DateTime>.Default を渡した SortedSet<DateTime> の Contains（既定の等値と同じ）",
                    x => x.At != null && defaultComparerDateSet.Contains(x.At.Value)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-user-comparable-default-contains",
                    "利用者の IComparable の型（10 で割った余りで比べる）の既定の比較器の SortedSet の Contains",
                    x => modTenKeys.Contains(new ModTenKey(x.ProbeId))
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-enum-comparer-contains",
                    "Comparer<DayOfWeek>.Default（列挙は値の順）を渡した SortedSet<DayOfWeek> と列の側の列挙への変換の Contains",
                    x => enumComparerSet.Contains((DayOfWeek)x.ProbeId)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-bool-comparer-contains",
                    "Comparer<bool>.Default（値の順）を渡した SortedSet<bool> の Contains",
                    x => boolComparerSet.Contains(x.IsActive)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-offset-comparer-contains",
                    "Comparer<DateTimeOffset>.Default（値の順）を渡した SortedSet<DateTimeOffset> の Contains",
                    x => x.AtOffset != null && defaultComparerOffsetSet.Contains(x.AtOffset.Value)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-clock-comparer-contains",
                    "Comparer<TimeSpan>.Default（値の順）を渡した SortedSet<TimeSpan> の Contains",
                    x => x.Clock != null && defaultComparerClockSet.Contains(x.Clock.Value)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-sorted-object-set-static-null-comparer-contains",
                    "比較器を渡さない SortedSet<object> への静的な Enumerable.Contains の 3 引数（比較器は null。.NET 10 は列挙して既定の等値で比べるが、翻訳器は .NET の答え方に依らず集合の比較器で決める）",
                    x => Enumerable.Contains(objectSortedSet, (object)x.Name!, null)
                ),
                "4xt3"
            ),
            Ledgered(
                Probe(
                    "comparer-default-int-comparer-static-null-comparer-contains",
                    "Comparer<int>.Default を渡した SortedSet<int> への静的な Enumerable.Contains の 3 引数（比較器は null）",
                    x => Enumerable.Contains(defaultComparerIntSet, x.ProbeId, null)
                ),
                "4xt3"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-ratio-sorted-set-contains",
                    "比較器を渡さない SortedSet<RatioValue>（生成の値オブジェクトの CompareTo で比べる）の Contains",
                    x => x.Ratio != null && voRatioSortedSet.Contains(x.Ratio)
                ),
                "4xt3"
            ),
            // ---- 列の側の 2 段の変換（5XTB4）----
            Ledgered(
                WideProbe(
                    "wide-column-double-of-float-equals",
                    "列の側の (double)(float) と int の上限の float を double にした値",
                    x => (double)(float)x.ProbeId == doubleFloatIntMax
                ),
                "xt4"
            ),
            Ledgered(
                WideProbe(
                    "wide-column-float-equals",
                    "列の側の (float) と int の上限の float（対照）",
                    x => (float)x.ProbeId == floatIntMax
                ),
                "xt4"
            ),
            Ledgered(
                BigParent(
                    "bigint-column-double-of-float-equals",
                    "bigint の列の側の (double)(float) と 10^16 の float を double にした値",
                    x => (double)(float)x.Id == doubleFloatBigId
                ),
                "xt4"
            ),
            // ---- long の上限を超える ulong の値と整数の列（5XB4）----
            Ledgered(
                Probe(
                    "ulong-beyond-long-decimal-less",
                    "int の列と、long の上限を超える ulong を decimal にした値の <",
                    x => x.ProbeId < (decimal)ulongMax
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-beyond-long-sign-cast-less",
                    "(uint) の列と、long の上限を超える ulong の値の <",
                    x => (uint)x.ProbeId < ulongMax
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-beyond-long-decimal-in",
                    "decimal へ広げた int の列と、long の上限を超える ulong を decimal にした値を含むリストの IN",
                    x => ulongsAsDecimal.Contains(x.ProbeId)
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-beyond-long-sign-cast-in",
                    "(uint) の列と、long の上限を超える ulong の値を含むリストの IN",
                    x => ulongsBeyondLong.Contains((uint)x.ProbeId)
                ),
                "xt4"
            ),
            // ---- 整数の値の範囲の畳み（SQLite の QuickER 版は、列の元の型の範囲の外の整数を C# の答えへ畳み、範囲の中の整数を long で束縛する）----
            // decimal へ広げた int の列：long に収まる ulong・long を超える ulong・ulong の最大 × 等値・不等・順序（IN は上の行）と、値を左に置く形
            Ledgered(
                Probe(
                    "ulong-value-decimal-equals-hit",
                    "int の列と、行 5 に当たる long に収まる ulong を decimal にした値の ==",
                    x => x.ProbeId == (decimal)ulongHit
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-decimal-equals-beyond-long",
                    "int の列と、long の上限を超える ulong を decimal にした値の ==（どの行にも等しくない）",
                    x => x.ProbeId == (decimal)ulongSignBoundary
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-decimal-not-equals-max",
                    "int の列と、ulong の最大を decimal にした値の !=（どの行でも真）",
                    x => x.ProbeId != (decimal)ulongMax
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-decimal-less-beyond-int",
                    "int の列と、int の上限を超え long に収まる ulong を decimal にした値の <（どの行でも真）",
                    x => x.ProbeId < (decimal)ulongUintSignBoundary
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-decimal-greater-or-equal-beyond-long",
                    "int の列と、long の上限を超える ulong を decimal にした値の >=（どの行でも偽）",
                    x => x.ProbeId >= (decimal)ulongSignBoundary
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-decimal-value-on-left",
                    "ulong の最大を decimal にした値を左に置いた、int の列との >（どの行でも真）",
                    x => (decimal)ulongMax > x.ProbeId
                ),
                "xt4"
            ),
            // uint への符号だけの変換をした int の列：long に収まる ulong・long を超える ulong・ulong の最大 × 等値・不等・順序（IN は上の行）
            Ledgered(
                Probe(
                    "ulong-value-sign-cast-equals-hit",
                    "(uint) の列と、行 5 に当たる long に収まる ulong の値の ==",
                    x => (uint)x.ProbeId == ulongHit
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-sign-cast-equals-max",
                    "(uint) の列と、ulong の最大の値の ==（どの行にも等しくない。折り返すと -1 と比べる）",
                    x => (uint)x.ProbeId == ulongMax
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-sign-cast-not-equals-beyond-long",
                    "(uint) の列と、long の上限を超える ulong の値の !=（どの行でも真）",
                    x => (uint)x.ProbeId != ulongSignBoundary
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-sign-cast-greater-beyond-long",
                    "(uint) の列と、long の上限を超える ulong の値の >（どの行でも偽）",
                    x => (uint)x.ProbeId > ulongSignBoundary
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "ulong-value-sign-cast-less-or-equal-in-uint",
                    "(uint) の列と、int の上限を超え uint に入る ulong の値の <=（どの行でも真）",
                    x => (uint)x.ProbeId <= ulongUintSignBoundary
                ),
                "xt4"
            ),
            // decimal の列（money の price）と long を超える ulong の値：C# は値を decimal へ広げて比べる（SQLite は decimal で束縛する）
            Ledgered(
                Probe(
                    "decimal-column-ulong-value-equals-max",
                    "decimal の列と、ulong の最大の値の ==（どの行にも等しくない）",
                    x => x.Price == ulongMax
                ),
                "m6api-a2-decimal-column-ulong-value"
            ),
            Ledgered(
                Probe(
                    "decimal-column-ulong-value-not-equals-max",
                    "decimal の列と、ulong の最大の値の !=（どの行でも真。C# の持ち上げた != は NULL の行でも真）",
                    x => x.Price != ulongMax
                ),
                "m6api-a2-decimal-column-ulong-value"
            ),
            Ledgered(
                Probe(
                    "decimal-column-ulong-value-less-sign-boundary",
                    "decimal の列と、long の上限を超える ulong の値の <（NULL でない行で真）",
                    x => x.Price < ulongSignBoundary
                ),
                "m6api-a2-decimal-column-ulong-value"
            ),
            // 素の int の列（C# は int と ulong を比べられないので long の値）：行に当たる値・int の上限を超える値 × 等値・不等・順序・IN
            Ledgered(
                Probe(
                    "long-value-int-column-equals-beyond-int",
                    "int の列と、int の上限を 1 超える long の値の ==（どの行にも等しくない）",
                    x => x.ProbeId == longBeyondInt
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "long-value-int-column-not-equals-beyond-int",
                    "int の列と、int の上限を 1 超える long の値の !=（どの行でも真）",
                    x => x.ProbeId != longBeyondInt
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "long-value-int-column-less-beyond-int",
                    "int の列と、int の上限を 1 超える long の値の <（どの行でも真）",
                    x => x.ProbeId < longBeyondInt
                ),
                "xt4"
            ),
            Ledgered(
                Probe(
                    "long-value-int-column-in",
                    "int の列と、行 5 に当たる値と int の上限を 1 超える値の long のリストの IN",
                    x => longsAroundInt.Contains(x.ProbeId)
                ),
                "xt4"
            ),
            // ---- string.Equals(…, StringComparison) の 6 つの比べ方 × ソフトハイフン・分解・大文字小文字だけ（5S2T10・Q3）----
            .. StringComparisonEqualsRows().Select(row => Ledgered(row, "4xt4")),
            // ---- Contains・StartsWith・EndsWith・IndexOf・string.Compare × カルチャの比べ方 4 つ × 値・列（API レビューの指摘 J3）----
            .. CultureStringMatchRows()
                .Select(row => Ledgered(row, "m6api-a2-efcore-culture-comparison")),
            // ---- 大文字小文字を無視する Equals の否定（group が NULL の行・null の変数・値・静的な形。6XTA2）----
            Ledgered(
                Probe(
                    "equals-ignore-case-negated-group-column",
                    "列どうしの大文字小文字を無視する Equals の否定（group が NULL の行は真）",
                    x =>
                        x.Name != null
                        && !x.Name.Equals(x.Group, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-ignore-case-negated-null-variable",
                    "大文字小文字を無視する Equals と null の変数の否定",
                    x =>
                        x.Name != null
                        && !x.Name.Equals(missing, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "equals-ignore-case-negated-value",
                    "大文字小文字を無視する Equals と値の否定",
                    x =>
                        x.Name != null
                        && !x.Name.Equals(upperAlice, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "static-equals-ignore-case-negated-value",
                    "静的な string.Equals（大文字小文字を無視）と値の否定（NULL の行は真）",
                    x => !string.Equals(x.Name, upperAlice, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
            Ledgered(
                Probe(
                    "static-equals-ignore-case-negated-null-variable",
                    "静的な string.Equals（大文字小文字を無視）と null の変数の否定（NULL の行は偽）",
                    x => !string.Equals(x.Name, missing, StringComparison.OrdinalIgnoreCase)
                ),
                "tl3"
            ),
#pragma warning disable CA1309 // 翻訳器が受け付ける呼び出しの形（Equals(string)・string.Equals の 2 引数）そのものを式の木で確かめる
            // ---- 大文字小文字を区別する Equals と null の値の文字列の受け手と静的な 2 引数（指摘 #2。上の大文字小文字を無視する行と対）----
            Ledgered(
                Probe(
                    "equals-method-string-null-variable",
                    "文字列の列と null の変数の Equals は、C# ではどの行でも偽（NULL の行は != null で外す・対照）",
                    x => x.Name != null && x.Name.Equals(missing)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-string-negated-null-variable",
                    "文字列の列と null の変数の Equals の否定は、C# では NULL でない行で真（NULL の行は != null で外す）",
                    x => x.Name != null && !x.Name.Equals(missing)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "equals-method-string-negated-null",
                    "文字列の列の !x.Col.Equals(null) は、C# では NULL でない行で真（NULL の行は != null で外す）",
                    x => x.Name != null && !x.Name.Equals(null)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "static-equals-null-variable",
                    "静的な string.Equals（2 引数）と null の変数は、C# では NULL の行で真",
                    x => string.Equals(x.Name, missing)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
            Ledgered(
                Probe(
                    "static-equals-negated-null-variable",
                    "静的な string.Equals（2 引数）と null の変数の否定は、C# では NULL でない行で真",
                    x => !string.Equals(x.Name, missing)
                ),
                "m6api-a2-equals-null-sensitive"
            ),
#pragma warning restore CA1309
            // ---- ガードの無い NULL 許容の列の順序比較の否定（C# の持ち上げた比較は NULL の行で偽なので、否定は真。6XTA1）----
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-value",
                    "NULL 許容の decimal の > と値の否定",
                    x => !(x.Amount > 150m)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-or-equal-value",
                    "NULL 許容の decimal の >= と値の否定",
                    x => !(x.Amount >= 150m)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-less-value",
                    "NULL 許容の decimal の < と値の否定",
                    x => !(x.Amount < 150m)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-less-or-equal-value",
                    "NULL 許容の decimal の <= と値の否定",
                    x => !(x.Amount <= 150m)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-null-variable",
                    "NULL 許容の decimal の > と null の変数の否定（どの行でも真）",
                    x => !(x.Amount > missingAmount)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-or-equal-null-variable",
                    "NULL 許容の decimal の >= と null の変数の否定",
                    x => !(x.Amount >= missingAmount)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-less-null-variable",
                    "NULL 許容の decimal の < と null の変数の否定",
                    x => !(x.Amount < missingAmount)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-less-or-equal-null-variable",
                    "NULL 許容の decimal の <= と null の変数の否定",
                    x => !(x.Amount <= missingAmount)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-double-negated-greater",
                    "NULL 許容の double の > の否定",
                    x => !(x.Ratio > ratioLimit)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-double-negated-less-or-equal",
                    "NULL 許容の double の <= の否定",
                    x => !(x.Ratio <= ratioLimit)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-datetime-negated-less",
                    "NULL 許容の DateTime の < の否定",
                    x => !(x.At < atCut)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-datetime-negated-greater-or-equal",
                    "NULL 許容の DateTime の >= の否定",
                    x => !(x.At >= atCut)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-columns-negated-greater",
                    "NULL 許容の列どうし（at と at2）の > の否定",
                    x => !(x.At > x.At2)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-columns-negated-less",
                    "NULL 許容の列どうし（at と at2）の < の否定",
                    x => !(x.At < x.At2)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                SmallChild(
                    "nullable-int-negated-greater",
                    "NULL 許容の int の外部キーの > の否定",
                    x => !(x.BigParentId > 1)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                SmallChild(
                    "nullable-int-negated-less-or-equal",
                    "NULL 許容の int の外部キーの <= の否定",
                    x => !(x.BigParentId <= 1)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-twice-greater-value",
                    "NULL 許容の decimal の > の二重否定（対照：否定を畳むと元の比較）",
                    Negate<ProbeEntity>(x => x.Amount > 150m, 2)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-value-on-left",
                    "値を左に置いた NULL 許容の decimal の順序の否定（!(150 < Amount)）は NULL の行を含む",
                    Negate<ProbeEntity>(x => 150m < x.Amount, 1)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-columns-negated-greater",
                    "NULL 許容の decimal の列どうしの順序の否定（!(Amount > Price)）は、どちらかが NULL の行を含む",
                    Negate<ProbeEntity>(x => x.Amount > x.Price, 1)
                ),
                "m6-negated-ordering"
            ),
            Ledgered(
                Probe(
                    "nullable-decimal-negated-greater-inside-and",
                    "AND の全体の否定（!(Amount > 150 && Name != null)）の中の順序は反転しない（対照：否定が比較の直上でない形）",
                    Negate<ProbeEntity>(x => x.Amount > 150m && x.Name != null, 1)
                ),
                "m6-negated-ordering"
            ),
            // ---- 文字列一致のパターンの null の検査 × 短絡で評価されない右の項（6S2T5）----
            Ledgered(
                Probe(
                    "string-match-guard-contains-or-null-left-null",
                    "null なら絞らない書き方の右の Contains（missing == null || Contains(missing)）は、左で決まるので null のパターンを評価しない",
                    x => missing == null || (x.Name != null && x.Name.Contains(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-starts-with-or-null-left-null",
                    "null なら絞らない書き方の右の StartsWith は、左で決まるので null のパターンを評価しない",
                    x => missing == null || (x.Name != null && x.Name.StartsWith(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-ends-with-or-null-left-null",
                    "null なら絞らない書き方の右の EndsWith は、左で決まるので null のパターンを評価しない",
                    x => missing == null || (x.Name != null && x.Name.EndsWith(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-or-null-left-value",
                    "null なら絞らない書き方の値が null でないとき（name == null || Contains(name)）は右の Contains で絞る",
                    x => name == null || (x.Name != null && x.Name.Contains(name))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-or-null-right-value",
                    "null の確かめを右に置いた形（Contains(name) || name == null）の値が null でないときは Contains で絞る",
                    x => (x.Name != null && x.Name.Contains(name)) || name == null
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-and-not-null-null",
                    "null でないときだけ絞る書き方（missing != null && Contains(missing)）は、左で決まるので null のパターンを評価しない",
                    x => missing != null && (x.Name != null && x.Name.Contains(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-and-not-null-value",
                    "null でないときだけ絞る書き方の値が null でないときは Contains で絞る",
                    x => name != null && (x.Name != null && x.Name.Contains(name))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-left-associative-and-null",
                    "括弧の無い左結合の AND（missing != null && Name != null && Contains(missing)）は、最初の項で決まるので null のパターンを評価しない",
                    x => missing != null && x.Name != null && x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-left-associative-and-value",
                    "括弧の無い左結合の AND の値が null でないときは Contains で絞る",
                    x => name != null && x.Name != null && x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-is-null-or-empty-null",
                    "IsNullOrEmpty で絞らない書き方（IsNullOrEmpty(missing) || Contains(missing)）は、左で決まるので null のパターンを評価しない",
                    x =>
                        string.IsNullOrEmpty(missing)
                        || (x.Name != null && x.Name.Contains(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-left-associative-or-null",
                    "括弧の無い左結合の OR（missing == null || Name == null || Contains(missing)）は、列を読む左の項が最初の項で決まるので null のパターンを評価しない",
                    x => missing == null || x.Name == null || x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-left-associative-or-value",
                    "括弧の無い左結合の OR の値が null でないときは Contains で絞る",
                    x => name == null || x.Name == null || x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-column-left-and-not-null-null",
                    "列を読む項を先に置いた左結合の AND（Name != null && missing != null && Contains(missing)）は、2 つめの項が偽に決まるので null のパターンを評価しない",
                    x => x.Name != null && missing != null && x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-column-left-and-not-null-value",
                    "列を読む項を先に置いた左結合の AND の値が null でないときは Contains で絞る",
                    x => x.Name != null && name != null && x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-column-left-or-null-null",
                    "列を読む項を先に置いた左結合の OR（Name == null || missing == null || Contains(missing)）は、2 つめの項が真に決まるので null のパターンを評価しない",
                    x => x.Name == null || missing == null || x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-column-left-or-null-value",
                    "列を読む項を先に置いた左結合の OR の値が null でないときは Contains で絞る",
                    x => x.Name == null || name == null || x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-negated-and-not-null-null",
                    "否定した AND の左（!(missing != null && Name != null) || Contains(missing)）は、否定の中が最初の項で決まるので null のパターンを評価しない",
                    x => !(missing != null && x.Name != null) || x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-negated-and-not-null-value",
                    "否定した AND の左の値が null でないときは Contains で絞る",
                    x => !(name != null && x.Name != null) || x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    "string-match-guard-contains-ordinal-or-null-left-null",
                    "StringComparison を渡す Contains の null なら絞らない書き方は、左で決まるので右を評価しない",
                    x =>
                        missing == null
                        || (x.Name != null && x.Name.Contains(missing, StringComparison.Ordinal))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    StringMatchComparisonOverloadValue,
                    "StringComparison を渡す Contains の値が null でないとき（右の Contains を翻訳するかどうか）",
                    x =>
                        name == null
                        || (x.Name != null && x.Name.Contains(name, StringComparison.Ordinal))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    StringMatchConditionalFalseBranchNull,
                    "条件演算子の test が列を読まずに真に決まる形（missing == null ? true : Contains(missing)）は、評価しない偽の枝の null のパターンを評価しない",
                    x => missing == null ? true : x.Name != null && x.Name.Contains(missing)
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    StringMatchConditionalTrueBranchNull,
                    "条件演算子の test が列を読まずに偽に決まる形（missing != null ? Contains(missing) : true）は、評価しない真の枝の null のパターンを評価しない",
                    x => missing != null ? x.Name != null && x.Name.Contains(missing) : true
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                Probe(
                    StringMatchConditionalFalseBranchValue,
                    "条件演算子の test が偽に決まり値が null でないときは、偽の枝の Contains で絞る",
                    x => name == null ? true : x.Name != null && x.Name.Contains(name)
                ),
                "m6-string-match-guard"
            ),
            // ---- 生成の文字列の値オブジェクトの Contains（IStringMatchValueObject の写像の先）の null なら絞らない書き方 ----
            Ledgered(
                ValueObjectProbe(
                    "vo-string-match-guard-contains-or-null-left-null",
                    "文字列の値オブジェクトの列の生成の Contains の null なら絞らない書き方（missing == null || Contains(missing)）は、左で決まるので null のパターンを評価しない",
                    x => missing == null || (x.Name != null && x.Name.Contains(missing))
                ),
                "m6-string-match-guard"
            ),
            Ledgered(
                ValueObjectProbe(
                    "vo-string-match-guard-contains-or-null-left-value",
                    "文字列の値オブジェクトの列の生成の Contains の null なら絞らない書き方の値が null でないとき（name == null || Contains(name)）は右の Contains で絞る",
                    x => name == null || (x.Name != null && x.Name.Contains(name))
                ),
                "m6-string-match-guard"
            ),
            // ---- string.IsNullOrWhiteSpace × 照合順序で重みの無い文字・ASCII の外の空白類（5S2T13）----
            .. WhiteSpaceCollationRows().Select(row => Ledgered(row, "m6-whitespace-collation")),
        ];

        return new ScenarioTable<TranslatorParityPredicate>(EngineIds.GeneratedRuntime, rows);
    }

    /// <summary>インスタンスの Contains の受け手の形の水準（Id・説明・述語・QuickER 版の翻訳器が断るか）</summary>
    /// <param name="ids">受け手が持つキー（2 と 13）</param>
    private static IEnumerable<ContainsReceiverShape> ContainsReceiverShapes(int[] ids)
    {
        var list = new List<int>(ids);
        var readOnly = new System.Collections.ObjectModel.ReadOnlyCollection<int>(ids);
        var arrayList = new System.Collections.ArrayList(ids);
        var lookup = ids.ToLookup(id => id);
        var keyed = new ProbeIdKeyedCollection();
        var hashtable = new System.Collections.Hashtable();
        var ordered = new System.Collections.Specialized.OrderedDictionary();

        foreach (var id in ids)
        {
            keyed.Add(new KeyedProbe(id));
            hashtable.Add(id, id);
            ordered.Add(id, id);
        }

        yield return new(
            "contains-receiver-list",
            "List<int> の Contains は IN になる（受け手が IEnumerable<int>）",
            x => list.Contains(x.ProbeId),
            Refused: false
        );
        yield return new(
            "contains-receiver-readonly-collection",
            "ReadOnlyCollection<int> の Contains は IN になる（受け手が IEnumerable<int>）",
            x => readOnly.Contains(x.ProbeId),
            Refused: false
        );
        yield return new(
            "contains-receiver-array-list",
            "非ジェネリックの ArrayList の Contains(object) は IN になる（受け手が IList で、比べる値を列挙する）",
            x => arrayList.Contains(x.ProbeId),
            Refused: false
        );
        yield return new(
            "contains-receiver-lookup",
            "ILookup<int, int> の Contains(key) は、列挙すると IGrouping が出るので断る（C# はキーがあれば真）",
            x => lookup.Contains(x.ProbeId),
            Refused: true
        );
        yield return new(
            "contains-receiver-keyed-collection",
            "KeyedCollection<int, T> の Contains(key) は、列挙すると要素 T が出るので断る",
            x => keyed.Contains(x.ProbeId),
            Refused: true
        );
        yield return new(
            "contains-receiver-hashtable",
            "Hashtable の Contains(object) はキーで答え、列挙すると DictionaryEntry が出るので断る",
            x => hashtable.Contains(x.ProbeId),
            Refused: true
        );
        yield return new(
            "contains-receiver-ordered-dictionary",
            "OrderedDictionary の Contains(object) はキーで答え、列挙すると DictionaryEntry が出るので断る",
            x => ordered.Contains(x.ProbeId),
            Refused: true
        );

        // ---- 許可リスト（台帳 tl2）：IN にするのは、答える Contains が既定の等値と分かる型・比較器を読める型・包み（中を辿る）・
        //      ICollection<T> でない列挙だけ。IN の側は断りすぎの守り（今まで通っていた普通のコレクションが断られないこと）、
        //      断る側は答える型の分からない Contains ----
        var linkedList = new LinkedList<int>(ids);
        var queue = new Queue<int>(ids);
        var stack = new Stack<int>(ids);
        var segment = new ArraySegment<int>(ids);
        var immutableList = ImmutableList.Create(ids);
        var collection = new System.Collections.ObjectModel.Collection<int>(new List<int>(ids));
        var observable = new System.Collections.ObjectModel.ObservableCollection<int>(ids);
        var readOnlyObservable =
            new System.Collections.ObjectModel.ReadOnlyObservableCollection<int>(
                new System.Collections.ObjectModel.ObservableCollection<int>(ids)
            );
        var bindingList = new System.ComponentModel.BindingList<int>(new List<int>(ids));
        var dictionaryValues = ids.ToDictionary(id => -id, id => id).Values;
        var frozenKeys = System
            .Collections.Frozen.FrozenDictionary.ToFrozenDictionary(ids, id => id, id => id)
            .Keys;
        var concurrentKeys = new System.Collections.Concurrent.ConcurrentDictionary<int, int>(
            ids.Select(id => KeyValuePair.Create(id, id))
        ).Keys;
        var immutableKeys = ids.ToImmutableDictionary(id => id, id => id).Keys;
        var selected = ids.Select(id => id);
        var skipped = list.Skip(0);
        var grouping = ids.GroupBy(_ => 0).First();
        var bag = new System.Collections.Concurrent.ConcurrentBag<int>(ids);
        var sortedSetView = new SortedSet<int>(ids).GetViewBetween(0, 100);
        ICollection<int> interfaceSet = new HashSet<int>(ids);
        var userCollection = new ModTenList(ids);
        var userEnumerable = new ModTenEnumerable(ids);
        var hidingList = new ModTenHidingList(ids);
        var collectionOverUser = new System.Collections.ObjectModel.Collection<int>(
            new ModTenList(ids)
        );
        var keyedSameTypes = new ModTenKeyedCollection();

        foreach (var id in ids)
        {
            keyedSameTypes.Add(id);
        }

        foreach (
            var (id, description, predicate) in new (
                string,
                string,
                Expression<Func<ProbeEntity, bool>>
            )[]
            {
                ("linked-list", "LinkedList<int>", x => linkedList.Contains(x.ProbeId)),
                (
                    "queue",
                    "Queue<int>（ICollection<T> でなく、自前の Contains）",
                    x => queue.Contains(x.ProbeId)
                ),
                (
                    "stack",
                    "Stack<int>（ICollection<T> でなく、自前の Contains）",
                    x => stack.Contains(x.ProbeId)
                ),
                (
                    "array-segment",
                    "ArraySegment<int>（ICollection<T> の明示の実装）",
                    x => segment.Contains(x.ProbeId)
                ),
                ("immutable-list", "ImmutableList<int>", x => immutableList.Contains(x.ProbeId)),
                (
                    "collection",
                    "Collection<int>（List を包む。非公開のフィールド items を辿る）",
                    x => collection.Contains(x.ProbeId)
                ),
                (
                    "observable-collection",
                    "ObservableCollection<int>（Collection<T> の派生）",
                    x => observable.Contains(x.ProbeId)
                ),
                (
                    "readonly-observable-collection",
                    "ReadOnlyObservableCollection<int>（ReadOnlyCollection<T> の派生。非公開のフィールド list を辿る）",
                    x => readOnlyObservable.Contains(x.ProbeId)
                ),
                (
                    "binding-list",
                    "BindingList<int>（Collection<T> の派生）",
                    x => bindingList.Contains(x.ProbeId)
                ),
                (
                    "dictionary-values",
                    "Dictionary の Values（既定の等値で比べる）",
                    x => dictionaryValues.Contains(x.ProbeId)
                ),
                (
                    "frozen-dictionary-keys",
                    "FrozenDictionary の Keys（ImmutableArray）",
                    x => frozenKeys.Contains(x.ProbeId)
                ),
                (
                    "concurrent-dictionary-keys",
                    "ConcurrentDictionary の Keys（List の写しを包む ReadOnlyCollection）",
                    x => concurrentKeys.Contains(x.ProbeId)
                ),
                (
                    "immutable-dictionary-keys",
                    "ImmutableDictionary の Keys（ICollection<T> でない列挙）",
                    x => immutableKeys.Contains(x.ProbeId)
                ),
                (
                    "concurrent-bag",
                    "ConcurrentBag<int>（ICollection<T> でない列挙）",
                    x => bag.Contains(x.ProbeId)
                ),
                (
                    "sorted-set-view",
                    "比較器を渡さない SortedSet の範囲のビュー（SortedSet の派生・既定の比較器）",
                    x => sortedSetView.Contains(x.ProbeId)
                ),
                (
                    "interface-hash-set",
                    "ICollection<int> の変数で受けた比較器なしの HashSet（実行時の型の実装で判定する）",
                    x => interfaceSet.Contains(x.ProbeId)
                ),
            }
        )
        {
            yield return new(
                $"contains-receiver-{id}",
                $"{description} の Contains は IN になる",
                predicate,
                Refused: false,
                Ledger: "tl2"
            );
        }

        foreach (
            var (id, description, predicate) in new (
                string,
                string,
                Expression<Func<ProbeEntity, bool>>
            )[]
            {
                (
                    "linq-select",
                    "LINQ の Select の結果（ICollection<T> でない列挙）",
                    x => selected.Contains(x.ProbeId)
                ),
                (
                    "linq-skip",
                    "LINQ の Skip の結果（System.Linq の ICollection<T>）",
                    x => skipped.Contains(x.ProbeId)
                ),
                (
                    "grouping",
                    "GroupBy の 1 つのグループ（System.Linq の ICollection<T>）",
                    x => grouping.Contains(x.ProbeId)
                ),
            }
        )
        {
            yield return new(
                $"contains-receiver-{id}",
                $"{description} の Contains は、LINQ の演算子の結果として名指しして断る",
                predicate,
                Refused: true,
                Ledger: "tl2",
                LinqResult: true
            );
        }

        foreach (
            var (id, description, predicate) in new (
                string,
                string,
                Expression<Func<ProbeEntity, bool>>
            )[]
            {
                (
                    "user-collection",
                    "利用者が IList<int> を実装した型（Contains は 10 で割った余りで比べる）",
                    x => userCollection.Contains(x.ProbeId)
                ),
                (
                    "user-collection-static",
                    "利用者が IList<int> を実装した型への静的な Enumerable.Contains（.NET は利用者の Contains を呼ぶ）",
                    x => Enumerable.Contains(userCollection, x.ProbeId)
                ),
                (
                    "user-contains-method",
                    "IEnumerable<int> と自前の Contains を持つ利用者の型（ICollection<T> でない）",
                    x => userEnumerable.Contains(x.ProbeId)
                ),
                (
                    "list-subclass-hiding-contains",
                    "List<int> を継いで new で Contains を隠した利用者の型",
                    x => hidingList.Contains(x.ProbeId)
                ),
                (
                    "collection-over-user-list",
                    "利用者の IList<int> を包む Collection<int>（中を辿ると答える型が分からない）",
                    x => collectionOverUser.Contains(x.ProbeId)
                ),
                (
                    "keyed-collection-same-types",
                    "キーと要素が同じ int の KeyedCollection（Contains(key) はキーで答え、列挙すると要素が出る。キーは 10 で割った余り）",
                    x => keyedSameTypes.Contains(x.ProbeId)
                ),
            }
        )
        {
            yield return new(
                $"contains-receiver-{id}",
                $"{description} の Contains は、既定の等値で比べると分からないので、答える型を名指しして断る",
                predicate,
                Refused: true,
                Ledger: "tl2",
                UnknownContains: true
            );
        }
    }

    /// <summary>
    /// 比較器つきの集合と、既定の比較器の配列の上の LINQ の演算子の結果を受け手にした Contains の水準（Id・説明・述語）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 演算子は OrderBy・Reverse・Distinct・Union・Append・Prepend・DefaultIfEmpty・Cast・Concat・Where・Select・Skip・Take・OfType の 14 個で、
    /// どれも静的な型が <see cref="IEnumerable{T}"/> の変数へ入れ、<see cref="Enumerable.Contains{TSource}(IEnumerable{TSource}, TSource)"/> で引く。
    /// 比較器つきの集合（10 で割った余りで比べる HashSet）の上の結果が、受け手の集合の比較器を使うか既定の等値を使うかは .NET の作りで決まり、
    /// 版で変わりうる。確かめた .NET は global.json の SDK 10.0.404（ランタイム 10.0.15）で、OrderBy・Reverse・Distinct・Union・Append・
    /// Prepend・DefaultIfEmpty の結果は受け手の集合の比較器へ回し、Where・Select・Skip・Take の結果は列挙して既定の等値で比べ、
    /// Cast・Concat（空の並びと）・OfType は受け手そのものを返す。行の説明に、流した .NET の答え（<see cref="LinqRouting"/>）を書く。
    /// </para>
    /// <para>
    /// 行の期待は .NET の答え方に依らない。実行時の型が System.Linq の型の結果は、どの受け手の上でも LINQ の演算子の結果として名指しして断り
    /// （<see cref="ContainsReceiverShape.LinqResult"/>）、受け手そのものが返った結果は受け手として扱う（比較器つきの集合は比較器を名指しして断り、
    /// 配列は IN になって C# と一致する）。.NET が答え方を変えても、比較器つきの集合の上の行はどれも断られたまま残る。
    /// </para>
    /// </remarks>
    /// <param name="comparerSet">10 で割った余りで比べる比較器つきの HashSet（2 と 13）</param>
    /// <param name="ids">既定の比較器の配列（2 と 13）</param>
    private static IEnumerable<ContainsReceiverShape> ComparerLinqReceiverShapes(
        HashSet<int> comparerSet,
        int[] ids
    )
    {
        foreach (
            var (op, description, apply) in new (
                string,
                string,
                Func<IEnumerable<int>, IEnumerable<int>>
            )[]
            {
                ("order-by", "OrderBy", source => source.OrderBy(value => value)),
                ("reverse", "Reverse", source => source.Reverse()),
                ("distinct", "Distinct", source => source.Distinct()),
                ("union", "Union（空の並びと）", source => source.Union(Array.Empty<int>())),
                ("append", "Append（0 を足す）", source => source.Append(0)),
                ("prepend", "Prepend（0 を足す）", source => source.Prepend(0)),
                ("default-if-empty", "DefaultIfEmpty", source => source.DefaultIfEmpty()),
                ("cast", "Cast<int>", source => source.Cast<int>()),
                ("concat", "Concat（空の並びと）", source => source.Concat(Array.Empty<int>())),
                ("where", "Where（どれも通す）", source => source.Where(_ => true)),
                ("select", "Select（そのまま）", source => source.Select(value => value)),
                ("skip", "Skip(0)", source => source.Skip(0)),
                ("take", "Take(10)", source => source.Take(10)),
                ("of-type", "OfType<int>", source => source.OfType<int>()),
            }
        )
        {
            var overComparer = apply(comparerSet);
            var overDefault = apply(ids);
            var comparerIsLinq = IsLinqResult(overComparer);
            var defaultIsLinq = IsLinqResult(overDefault);

            yield return new(
                $"contains-receiver-linq-comparer-{op}",
                $"比較器つきの HashSet の {description} の結果の Contains（{LinqRouting(overComparer)}）",
                x => overComparer.Contains(x.ProbeId),
                Refused: true,
                LinqResult: comparerIsLinq
            );
            yield return new(
                $"contains-receiver-linq-default-{op}",
                $"既定の比較器の配列の {description} の結果の Contains（{LinqRouting(overDefault)}）",
                x => overDefault.Contains(x.ProbeId),
                Refused: defaultIsLinq,
                LinqResult: defaultIsLinq
            );
        }
    }

    /// <summary>並びの実行時の型が System.Linq の型か（LINQ の演算子が作った結果で、受け手そのものでない）</summary>
    /// <param name="sequence">LINQ の演算子の結果</param>
    private static bool IsLinqResult(IEnumerable<int> sequence) =>
        sequence.GetType().Assembly == typeof(Enumerable).Assembly;

    /// <summary>
    /// 実行している .NET が LINQ の演算子の結果の Contains をどう答えるかの記述（実行時の型と、10 で割った余りで 2 と等しい 12 を含むと答えるか）
    /// </summary>
    /// <remarks>
    /// 比較器つきの集合（10 で割った余りで比べる）の上の結果が 12 を含むと答えれば、.NET は受け手の集合の比較器の Contains へ回している。
    /// 既定の比較器の配列の上の結果はどれも含まないと答える。行の期待（断るか・どの文で断るか）はこの答えに依らず、実行時の型だけで決める。
    /// </remarks>
    /// <param name="sequence">LINQ の演算子の結果</param>
    private static string LinqRouting(IEnumerable<int> sequence) =>
        $".NET {Environment.Version} の結果は {sequence.GetType().Name}・Contains(12) は {(sequence.Contains(12) ? "比較器で答える" : "既定の等値で答える")}";

    /// <summary>
    /// string の Equals（インスタンスと静的）を 6 つの比べ方 × ソフトハイフン・分解・大文字小文字だけの値で比べる行（シードの組 <see cref="StringEqualitySeed"/>）
    /// </summary>
    /// <remarks>
    /// 比べ方は式の木の定数で渡す（捕捉した変数でない）。値はソフトハイフンを挟んだ Alice・分解した é の Café・大文字だけの ALICE で、
    /// シードの組が合成済みの é の Café・分解した é の Café・ソフトハイフンを挟んだ Alice・ALICE を持つ。
    /// カルチャの比べ方の期待は、テストを流すスレッドの今のカルチャで C# が比べた答え。
    /// 比べ方ごとに、否定の形（値はソフトハイフンを挟んだ Alice）と列どうしの形（name と group）も持つ。
    /// </remarks>
    private static IEnumerable<ScenarioRow<TranslatorParityPredicate>> StringComparisonEqualsRows()
    {
        foreach (
            var (comparisonId, comparison) in new (string, StringComparison)[]
            {
                ("ordinal", StringComparison.Ordinal),
                ("ordinal-ignore-case", StringComparison.OrdinalIgnoreCase),
                ("current-culture", StringComparison.CurrentCulture),
                ("invariant-culture", StringComparison.InvariantCulture),
                ("current-culture-ignore-case", StringComparison.CurrentCultureIgnoreCase),
                ("invariant-culture-ignore-case", StringComparison.InvariantCultureIgnoreCase),
            }
        )
        {
            foreach (
                var (valueId, value) in new (string, string)[]
                {
                    ("soft-hyphen", "Al" + TextEdges.SoftHyphen + "ice"),
                    ("decomposed", "Caf" + TextEdges.LatinSmallEDecomposedAcute),
                    ("upper-case", "ALICE"),
                }
            )
            {
                yield return Seeded(
                    $"string-equals-{comparisonId}-{valueId}",
                    $"x.Name != null && x.Name.Equals(値, {comparison})（値は {valueId}）",
                    WithComparison<ProbeEntity>(
                        x => x.Name != null && x.Name.Equals(value, StringComparison.Ordinal),
                        comparison
                    ),
                    StringEqualitySeed
                );
                yield return Seeded(
                    $"static-string-equals-{comparisonId}-{valueId}",
                    $"string.Equals(x.Name, 値, {comparison})（値は {valueId}）",
                    WithComparison<ProbeEntity>(
                        x => string.Equals(x.Name, value, StringComparison.Ordinal),
                        comparison
                    ),
                    StringEqualitySeed
                );
            }

            yield return Seeded(
                $"string-equals-{comparisonId}-negated-soft-hyphen",
                $"x.Name != null && !x.Name.Equals(値, {comparison})（値は soft-hyphen）",
                WithComparison<ProbeEntity>(
                    x =>
                        x.Name != null
                        && !x.Name.Equals(
                            "Al" + TextEdges.SoftHyphen + "ice",
                            StringComparison.Ordinal
                        ),
                    comparison
                ),
                StringEqualitySeed
            );
            yield return Seeded(
                $"string-equals-{comparisonId}-column",
                $"x.Name != null && x.Name.Equals(x.Group, {comparison})（列どうし）",
                WithComparison<ProbeEntity>(
                    x => x.Name != null && x.Name.Equals(x.Group, StringComparison.Ordinal),
                    comparison
                ),
                StringEqualitySeed
            );
        }
    }

    /// <summary>
    /// string の Contains・StartsWith・EndsWith・IndexOf と静的な string.Compare にカルチャの比べ方 4 つを渡し、値（Alice）と列（group）で比べる行（シードの組 <see cref="StringEqualitySeed"/>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// シードの組のソフトハイフンを挟んだ Alice・合成済みと分解した é の Café・大文字だけの ALICE は、カルチャの比べ方では一致し、序数では一致しない。
    /// IndexOf は <c>&gt;= 0</c>、string.Compare は <c>== 0</c> で書く。期待はテストを流すスレッドの今のカルチャで C# が比べた答え。
    /// </para>
    /// <para>
    /// 序数の比べ方の対照は、同じシードの組の Equals の行（<c>string-equals-ordinal-*</c>）と Contains の行
    /// <see cref="StringMatchComparisonOverloadValue"/> が持つ。
    /// </para>
    /// </remarks>
    private static IEnumerable<ScenarioRow<TranslatorParityPredicate>> CultureStringMatchRows()
    {
        const string value = "Alice";
        (string Id, StringComparison Comparison)[] comparisons =
        [
            ("current-culture", StringComparison.CurrentCulture),
            ("invariant-culture", StringComparison.InvariantCulture),
            ("current-culture-ignore-case", StringComparison.CurrentCultureIgnoreCase),
            ("invariant-culture-ignore-case", StringComparison.InvariantCultureIgnoreCase),
        ];
        (
            string Id,
            Expression<Func<ProbeEntity, bool>> Value,
            Expression<Func<ProbeEntity, bool>> Column
        )[] methods =
        [
            (
                "contains",
                x => x.Name != null && x.Name.Contains(value, StringComparison.Ordinal),
                x =>
                    x.Name != null
                    && x.Group != null
                    && x.Name.Contains(x.Group, StringComparison.Ordinal)
            ),
            (
                "starts-with",
                x => x.Name != null && x.Name.StartsWith(value, StringComparison.Ordinal),
                x =>
                    x.Name != null
                    && x.Group != null
                    && x.Name.StartsWith(x.Group, StringComparison.Ordinal)
            ),
            (
                "ends-with",
                x => x.Name != null && x.Name.EndsWith(value, StringComparison.Ordinal),
                x =>
                    x.Name != null
                    && x.Group != null
                    && x.Name.EndsWith(x.Group, StringComparison.Ordinal)
            ),
            (
                "index-of",
                x => x.Name != null && x.Name.IndexOf(value, StringComparison.Ordinal) >= 0,
                x =>
                    x.Name != null
                    && x.Group != null
                    && x.Name.IndexOf(x.Group, StringComparison.Ordinal) >= 0
            ),
            (
                "compare",
                x => x.Name != null && string.Compare(x.Name, value, StringComparison.Ordinal) == 0,
                x =>
                    x.Name != null
                    && x.Group != null
                    && string.Compare(x.Name, x.Group, StringComparison.Ordinal) == 0
            ),
        ];

        foreach (var (methodId, valueForm, columnForm) in methods)
        {
            foreach (var (comparisonId, comparison) in comparisons)
            {
                yield return Seeded(
                    $"string-match-{methodId}-{comparisonId}-value",
                    $"x.Name の {methodId} を値 Alice と {comparison} で比べる",
                    WithComparison(valueForm, comparison),
                    StringEqualitySeed
                );
                yield return Seeded(
                    $"string-match-{methodId}-{comparisonId}-column",
                    $"x.Name の {methodId} を列 group と {comparison} で比べる",
                    WithComparison(columnForm, comparison),
                    StringEqualitySeed
                );
            }
        }

        // 比べ方を定数でなく捕捉した変数で渡す形（EF Core 版の断りは、行に依らない比べ方の式を評価して読む）
        var captured = StringComparison.CurrentCulture;
        yield return Seeded(
            "string-match-contains-current-culture-captured-comparison",
            "x.Name の contains を値 Alice と、捕捉した変数に入れた CurrentCulture で比べる",
            x => x.Name != null && x.Name.Contains(value, captured),
            StringEqualitySeed
        );
    }

    /// <summary>
    /// カルチャの比べ方を渡した Contains・StartsWith・EndsWith・IndexOf・string.Compare の行（QuickER 版の翻訳器は翻訳できない式として断り、
    /// EF Core 版は生成の実行器が比べ方を名指しして断る）
    /// </summary>
    public static IReadOnlyList<string> CultureStringMatchRowIds =>
        [.. CultureStringMatchRows().Select(row => row.Id)];

    /// <summary>述語の中の <see cref="StringComparison"/> の定数を <paramref name="comparison"/> へ差し替えた述語</summary>
    /// <param name="predicate">述語</param>
    /// <param name="comparison">比べ方</param>
    private static Expression<Func<T, bool>> WithComparison<T>(
        Expression<Func<T, bool>> predicate,
        StringComparison comparison
    ) => (Expression<Func<T, bool>>)new ComparisonReplacer(comparison).Visit(predicate);

    /// <summary><see cref="StringComparison"/> の定数を差し替える式の木の書き換え</summary>
    /// <param name="comparison">差し替える比べ方</param>
    private sealed class ComparisonReplacer(StringComparison comparison) : ExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node) =>
            node.Type == typeof(StringComparison) ? Expression.Constant(comparison) : node;
    }

    /// <summary>
    /// string.IsNullOrWhiteSpace とその否定を name（nvarchar）・code（nchar(10)）・ansi（varchar）の 3 列で比べる行（シードの組 <see cref="WhitespaceCollationSeed"/>）
    /// </summary>
    private static IEnumerable<ScenarioRow<TranslatorParityPredicate>> WhiteSpaceCollationRows() =>
        [
            Seeded(
                "whitespace-collation-name",
                "照合順序で重みの無い文字・ASCII の外の空白類の値の name の string.IsNullOrWhiteSpace",
                x => string.IsNullOrWhiteSpace(x.Name),
                WhitespaceCollationSeed
            ),
            Seeded(
                "whitespace-collation-name-negated",
                "name の string.IsNullOrWhiteSpace の否定",
                x => !string.IsNullOrWhiteSpace(x.Name),
                WhitespaceCollationSeed
            ),
            Seeded(
                "whitespace-collation-code",
                "固定長の code（nchar(10)）の string.IsNullOrWhiteSpace",
                x => string.IsNullOrWhiteSpace(x.Code),
                WhitespaceCollationSeed
            ),
            Seeded(
                "whitespace-collation-code-negated",
                "code の string.IsNullOrWhiteSpace の否定",
                x => !string.IsNullOrWhiteSpace(x.Code),
                WhitespaceCollationSeed
            ),
            Seeded(
                "whitespace-collation-ansi",
                "Unicode でない ansi（varchar(20)）の string.IsNullOrWhiteSpace",
                x => string.IsNullOrWhiteSpace(x.Ansi),
                WhitespaceCollationSeed
            ),
            Seeded(
                "whitespace-collation-ansi-negated",
                "ansi の string.IsNullOrWhiteSpace の否定",
                x => !string.IsNullOrWhiteSpace(x.Ansi),
                WhitespaceCollationSeed
            ),
        ];

    /// <summary>インスタンスの Contains の受け手の形の行の、QuickER 版の翻訳器が翻訳できない式として断る行</summary>
    public static IReadOnlyList<string> ContainsReceiverRefusedRowIds =>
        [
            .. ContainsReceiverShapes([2, 13])
                .Where(shape => shape.Refused && !shape.UnknownContains && !shape.LinqResult)
                .Select(shape => shape.Id),
        ];

    /// <summary>インスタンスの Contains の受け手の形の行の、QuickER 版の翻訳器が答える型を名指しして断る行（許可リストの外）</summary>
    public static IReadOnlyList<string> UnknownContainsRefusedRowIds =>
        [
            .. ContainsReceiverShapes([2, 13])
                .Where(shape => shape.UnknownContains)
                .Select(shape => shape.Id),
        ];

    /// <summary>
    /// 修正の区切り「翻訳器」で見る行のうち、QuickER 版の翻訳器が今は翻訳できない式として断る行（静的な string.Equals の 2 引数・3 引数・
    /// 値が受け手の Equals・利用者の IComparable の型の Contains）
    /// </summary>
    public static IReadOnlyList<string> TranslatorFixUntranslatedRowIds =>
        [
            .. StringComparisonEqualsRowIds.Where(id =>
                id.StartsWith("static-", StringComparison.Ordinal)
            ),
            "static-equals-ignore-case-negated-value",
            "static-equals-ignore-case-negated-null-variable",
            "static-equals-null-variable",
            "static-equals-negated-null-variable",
            "binary-value-equals-method-column",
            "comparer-user-comparable-default-contains",
        ];

    /// <summary>StringComparison を渡した string.Equals の行（インスタンスと静的の 2 つの書き方 × 比べ方 6 つ × 値 3 つ）</summary>
    public static IReadOnlyList<string> StringComparisonEqualsRowIds =>
        [.. StringComparisonEqualsRows().Select(row => row.Id)];

    /// <summary>
    /// インスタンスの string.Equals にカルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）を渡した行
    /// （QuickER 版の翻訳器が比べ方を名指しして断る。否定と列どうしの形を含む）
    /// </summary>
    public static IReadOnlyList<string> CultureStringComparisonRowIds =>
        [
            .. StringComparisonEqualsRowIds.Where(id =>
                id.StartsWith("string-equals-", StringComparison.Ordinal)
                && !id.StartsWith("string-equals-ordinal-", StringComparison.Ordinal)
            ),
        ];

    /// <summary>
    /// カルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）を渡した string のメソッドの行（インスタンスと静的の
    /// string.Equals と、<see cref="CultureStringMatchRowIds"/>。EF Core 版は生成の実行器が SQL の前に比べ方を名指しして断る）
    /// </summary>
    public static IReadOnlyList<string> CultureComparisonRowIds =>
        [
            .. StringComparisonEqualsRowIds.Where(id =>
                id.Contains("-culture-", StringComparison.Ordinal)
            ),
            .. CultureStringMatchRowIds,
        ];

    /// <summary>整数の列の側の (double)(float) の 2 段の変換の行（QuickER 版の SQLite の翻訳器が名指しして断る・SQL Server は CAST(列 AS real) で比べる）</summary>
    public static IReadOnlyList<string> DoubleOfFloatColumnCastRowIds =>
        ["wide-column-double-of-float-equals", "bigint-column-double-of-float-equals"];

    /// <summary>
    /// 値の順で比べる型でない既定の順序の比較器でつながる Contains の行（QuickER 版の翻訳器が比較器を名指しして断る：Comparer&lt;object&gt;.Default
    /// の反変・SortedSet&lt;object&gt; とその静的な 3 引数・生成の値オブジェクトの SortedSet）
    /// </summary>
    public static IReadOnlyList<string> ValueOrderedComparerRefusedRowIds =>
        [
            "comparer-contravariant-object-comparer-contains",
            "comparer-sorted-object-set-contains",
            "comparer-sorted-object-set-static-null-comparer-contains",
            "vo-ratio-sorted-set-contains",
        ];

    /// <summary>比較器つきの集合の上の LINQ の演算子の結果の Contains のうち、QuickER 版の翻訳器が比較器を名指しして断る行（.NET が受け手そのものを返す演算子＝.NET 10 では Cast・Concat・OfType）</summary>
    public static IReadOnlyList<string> ComparerLinqRefusedRowIds =>
        [
            .. ComparerLinqReceiverShapes(LinqComparerSet(), [2, 13])
                .Where(shape => shape.Refused && !shape.LinqResult)
                .Select(shape => shape.Id),
        ];

    /// <summary>受け手が System.Linq の演算子の結果の Contains の行（QuickER 版の翻訳器が LINQ の演算子の結果として名指しして断る）</summary>
    public static IReadOnlyList<string> LinqResultRefusedRowIds =>
        [
            .. ContainsReceiverShapes([2, 13])
                .Concat(ComparerLinqReceiverShapes(LinqComparerSet(), [2, 13]))
                .Where(shape => shape.LinqResult)
                .Select(shape => shape.Id),
        ];

    /// <summary>Id の一覧を作るための、10 で割った余りで比べる比較器つきの HashSet（2 と 13）</summary>
    private static HashSet<int> LinqComparerSet() =>
        new([2, 13], new TranslatorParityBindingComparer<int>());

    /// <summary>明示で再実装した ICollection の Contains を答える型の、静的な Enumerable.Contains の行（QuickER 版の翻訳器が答える型を名指しして断る）</summary>
    public const string ExplicitContainsStatic = "contains-receiver-list-explicit-contains-static";

    /// <summary>StringComparison を渡す Contains の、値が null でない行（QuickER 版の翻訳器は翻訳できない式として断り、EF Core は翻訳できずに断る）</summary>
    public const string StringMatchComparisonOverloadValue =
        "string-match-guard-contains-ordinal-or-null-left-value";

    /// <summary>条件演算子の偽の枝に null のパターンを持ち、test が真に決まる行</summary>
    public const string StringMatchConditionalFalseBranchNull =
        "string-match-guard-contains-conditional-false-branch-null";

    /// <summary>条件演算子の真の枝に null のパターンを持ち、test が偽に決まる行</summary>
    public const string StringMatchConditionalTrueBranchNull =
        "string-match-guard-contains-conditional-true-branch-null";

    /// <summary>条件演算子の test が偽に決まり、偽の枝の値が null でない行</summary>
    public const string StringMatchConditionalFalseBranchValue =
        "string-match-guard-contains-conditional-false-branch-value";

    /// <summary>条件演算子の行（QuickER 版の翻訳器は条件演算子を翻訳できない式として断る）</summary>
    public static IReadOnlyList<string> StringMatchConditionalRowIds { get; } =
    [
        StringMatchConditionalFalseBranchNull,
        StringMatchConditionalTrueBranchNull,
        StringMatchConditionalFalseBranchValue,
    ];

    /// <summary>インスタンスの Contains の受け手の形の水準</summary>
    /// <param name="Id">行の Id</param>
    /// <param name="Description">説明</param>
    /// <param name="Predicate">述語</param>
    /// <param name="Refused">QuickER 版の翻訳器が断るか</param>
    /// <param name="Ledger">行の札の台帳の項目</param>
    /// <param name="UnknownContains">許可リストの外の Contains として、答える型を名指しして断るか</param>
    /// <param name="LinqResult">受け手が System.Linq の演算子の結果（実行時の型が System.Linq の型）として、名指しして断るか</param>
    private sealed record ContainsReceiverShape(
        string Id,
        string Description,
        Expression<Func<ProbeEntity, bool>> Predicate,
        bool Refused,
        string Ledger = "4xt5",
        bool UnknownContains = false,
        bool LinqResult = false
    );

    /// <summary>10 で割った余りで比べる Contains を持つ、利用者の IList（許可リストの外の Contains）</summary>
    private sealed class ModTenList(IEnumerable<int> values) : IList<int>
    {
        private readonly List<int> _values = [.. values];

        public int this[int index]
        {
            get => _values[index];
            set => _values[index] = value;
        }

        public int Count => _values.Count;

        public bool IsReadOnly => false;

        public void Add(int item) => _values.Add(item);

        public void Clear() => _values.Clear();

        public bool Contains(int item) => _values.Exists(value => value % 10 == item % 10);

        public void CopyTo(int[] array, int arrayIndex) => _values.CopyTo(array, arrayIndex);

        public IEnumerator<int> GetEnumerator() => _values.GetEnumerator();

        public int IndexOf(int item) => _values.IndexOf(item);

        public void Insert(int index, int item) => _values.Insert(index, item);

        public bool Remove(int item) => _values.Remove(item);

        public void RemoveAt(int index) => _values.RemoveAt(index);

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>10 で割った余りで比べる自前の Contains を持つ、ICollection でない利用者の列挙</summary>
    private sealed class ModTenEnumerable(IEnumerable<int> values) : IEnumerable<int>
    {
        private readonly List<int> _values = [.. values];

        public bool Contains(int item) => _values.Exists(value => value % 10 == item % 10);

        public IEnumerator<int> GetEnumerator() => _values.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>行 user-decimal-tolerance-contains-int-column の利用者の型の値（2.4 と 5）</summary>
    private static readonly ToleranceEnumerable ToleranceSet = new([2.4m, 5m]);

    /// <summary>行 decimal-list-contains-int-conditional-with-decimal-equality の decimal のリスト（1 だけ）</summary>
    private static readonly List<decimal> OneDecimal = [1m];

    /// <summary>IEnumerable&lt;decimal&gt; を列挙でき、±0.5 の幅で比べる自前の Contains を持つ、ICollection でない利用者の型</summary>
    private sealed class ToleranceEnumerable(IEnumerable<decimal> values) : IEnumerable<decimal>
    {
        private readonly List<decimal> _values = [.. values];

        public bool Contains(decimal item) =>
            _values.Exists(value => Math.Abs(value - item) <= 0.5m);

        public IEnumerator<decimal> GetEnumerator() => _values.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>List を継いで、10 で割った余りで比べる Contains を new で隠した利用者の型</summary>
    private sealed class ModTenHidingList(IEnumerable<int> values) : List<int>(values)
    {
        public new bool Contains(int item) => Exists(value => value % 10 == item % 10);
    }

    /// <summary>キーと要素が同じ int で、キーを 10 で割った余りにする KeyedCollection</summary>
    private sealed class ModTenKeyedCollection
        : System.Collections.ObjectModel.KeyedCollection<int, int>
    {
        protected override int GetKeyForItem(int item) => item % 10;
    }

    /// <summary>KeyedCollection の受け手の形の要素（キーは Id）</summary>
    /// <param name="Id">キー</param>
    private sealed record KeyedProbe(int Id);

    /// <summary>キーで答え、要素を列挙する KeyedCollection</summary>
    private sealed class ProbeIdKeyedCollection
        : System.Collections.ObjectModel.KeyedCollection<int, KeyedProbe>
    {
        protected override int GetKeyForItem(KeyedProbe item) => item.Id;
    }

    /// <summary>Contains(object) を、文字列なら大文字小文字を無視して比べるように上書きした ArrayList の派生</summary>
    private sealed class IgnoreCaseArrayList : System.Collections.ArrayList
    {
        public override bool Contains(object? item) =>
            item is string text
                ? this.OfType<string>()
                    .Any(value => string.Equals(value, text, StringComparison.OrdinalIgnoreCase))
                : base.Contains(item);
    }

    /// <summary>Contains を上書きしない ArrayList の派生（対照）</summary>
    private sealed class PlainArrayList : System.Collections.ArrayList;

    /// <summary>Contains を、要素の 1 つ前の値も含むと答えるように上書きした SortedSet&lt;int&gt; の派生</summary>
    private sealed class NeighborSortedSet : SortedSet<int>
    {
        public override bool Contains(int item) => base.Contains(item) || base.Contains(item + 1);
    }

    /// <summary>Contains を上書きしない SortedSet&lt;int&gt; の派生（対照）</summary>
    private sealed class PlainSortedSet : SortedSet<int>;

    /// <summary>
    /// <see cref="ICollection{T}.Contains"/> を 10 で割った余りで比べるように明示で再実装した List&lt;int&gt; の派生
    /// （インスタンスの Contains は List&lt;int&gt; のまま、インターフェイス越しの Contains だけが変わる）
    /// </summary>
    private sealed class ExplicitContainsList : List<int>, ICollection<int>
    {
        bool ICollection<int>.Contains(int item) => Exists(value => value % 10 == item % 10);
    }

    /// <summary>
    /// 列挙すると全部の値を出し、List&lt;int&gt; への暗黙の変換では残す値だけにする利用者の型
    /// </summary>
    /// <param name="all">列挙する値</param>
    /// <param name="kept">変換で残す値</param>
    private sealed class TagBag(IEnumerable<int> all, IEnumerable<int> kept) : IEnumerable<int>
    {
        private readonly List<int> _all = [.. all];

        private readonly List<int> _kept = [.. kept];

        public static implicit operator List<int>(TagBag bag) => [.. bag._kept];

        public IEnumerator<int> GetEnumerator() => _all.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>4 月始まりの年度を Year に持つ利用者の日付の型（DateTime からの暗黙の変換を持つ）</summary>
    /// <param name="Value">日時</param>
    private readonly record struct FiscalDate(DateTime Value)
    {
        /// <summary>年度（1〜3 月は前の年）</summary>
        public int Year => Value.Month >= 4 ? Value.Year : Value.Year - 1;

        public static implicit operator FiscalDate(DateTime value) => new(value);
    }

    /// <summary>10 で割った余りで順序を決める利用者の IComparable の型（既定の比較器の SortedSet で余りが同じ値を等しいとみなす）</summary>
    /// <param name="Value">値</param>
    private readonly record struct ModTenKey(int Value) : IComparable<ModTenKey>
    {
        public int CompareTo(ModTenKey other) =>
            Math.Abs(Value % 10).CompareTo(Math.Abs(other.Value % 10));
    }

    /// <summary>
    /// 同じ値の int を等しいと答える Equals(object) を持つ利用者の型（要素の型が object の並びの Contains は要素の Equals を呼ぶので、
    /// C# は int の列の行に当たる）
    /// </summary>
    /// <param name="value">等しいと答える int の値</param>
    private sealed class IntEqualKey(int value)
    {
        public override bool Equals(object? obj) => obj is int other && other == value;

        public override int GetHashCode() => value;
    }
}

/// <summary>3 つめの引数が比較器でない利用者の拡張メソッドの Contains（述語の表の行 static-contains-non-comparer-third-argument の入力）</summary>
internal static class TranslatorParityContainsExtensions
{
    /// <summary>値を含むかを返し、<paramref name="expected"/> が偽なら否定する（比較器でない 3 つめの引数の見本）</summary>
    /// <param name="source">値の並び</param>
    /// <param name="value">探す値</param>
    /// <param name="expected">含むときに返す値</param>
    public static bool Contains(this IEnumerable<int> source, int value, bool expected) =>
        Enumerable.Contains(source, value) == expected;
}
