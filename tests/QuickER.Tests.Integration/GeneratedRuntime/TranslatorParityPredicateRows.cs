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
/// NULL 許容の列の順序比較の否定（ガードなしの <c>!(x.Amount &gt; v)</c>）は行にしない。翻訳器は直接の否定を反転せず
/// <c>NOT (...)</c> で包むので NULL の行が C# と割れる。docs の「NULL の補償」に反する誤りで、修正の区切り「翻訳器」で直す
/// （値の束縛の生成の表の作らない形の Pending <c>nullable-column-negated-ordering</c>）。順序比較の否定は NOT NULL の列か、
/// <c>!= null</c> のガードを付けた形で書く。
/// </para>
/// <para>
/// 列どうしの比較（name と group）は、NULL の 4 つの組（両方 NULL・片側だけ NULL の 2 通り・両方非 NULL の同値と異値）を
/// probes のシードが持つことを前提にする（id 1＝異値、id 10＝name だけ NULL、id 11＝同値、ほかは group が NULL）。
/// </para>
/// </remarks>
public static class TranslatorParityPredicateRows
{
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

    /// <summary>NULL 許容の列の Equals(null) の行（QuickER 版は docs/code-generation.ja.md「NULL の補償」の既知の割り切りで割れる）</summary>
    public const string EqualsMethodNullableNull = "equals-method-nullable-null";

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
        // 値オブジェクトの列 ratio と比べる値（ratio のシードは 10.5・9.25・-1.5・100・0.125 と NULL）
        // 既定でない比較器（下 1 桁の絶対値で比べる）でつながる Contains の値：13 は比較器で 3 と等しく、IN (2, 13) は 3 の行に当たらない
        // Equals と要素の型が object の並びの値（amount のシードは 100・200・300・100・250 と NULL、ratio は 10.5、price は 1000.5）
        var amountHundred = 100m;
        var keyFraction = DecimalPool
            .Around(3m, 0)
            .Single(value => value.Name == DecimalPool.Fraction)
            .Value;
        List<object?> boxedKeys = [2, 3L];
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
            //      Equals（null は今の振る舞い＝普通のパラメータで束縛してどの行にも当たらない docs/code-generation.ja.md「NULL の補償」の既知の割り切り）----
            Ledgered(
                Probe(
                    EqualsMethodNullableNull,
                    "NULL 許容の列の Equals(null) は、C# では NULL の行で真（QuickER 版は docs/code-generation.ja.md「NULL の補償」の既知の割り切りでどの行にも当たらない）",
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

    /// <summary>インスタンスの Contains の受け手の形の行の、QuickER 版の翻訳器が翻訳できない式として断る行</summary>
    public static IReadOnlyList<string> ContainsReceiverRefusedRowIds =>
        [
            .. ContainsReceiverShapes([2, 13])
                .Where(shape => shape.Refused && !shape.UnknownContains)
                .Select(shape => shape.Id),
        ];

    /// <summary>インスタンスの Contains の受け手の形の行の、QuickER 版の翻訳器が答える型を名指しして断る行（許可リストの外）</summary>
    public static IReadOnlyList<string> UnknownContainsRefusedRowIds =>
        [
            .. ContainsReceiverShapes([2, 13])
                .Where(shape => shape.UnknownContains)
                .Select(shape => shape.Id),
        ];

    /// <summary>インスタンスの Contains の受け手の形の水準</summary>
    /// <param name="Id">行の Id</param>
    /// <param name="Description">説明</param>
    /// <param name="Predicate">述語</param>
    /// <param name="Refused">QuickER 版の翻訳器が断るか</param>
    /// <param name="Ledger">行の札の台帳の項目</param>
    /// <param name="UnknownContains">許可リストの外の Contains として、答える型を名指しして断るか</param>
    private sealed record ContainsReceiverShape(
        string Id,
        string Description,
        Expression<Func<ProbeEntity, bool>> Predicate,
        bool Refused,
        string Ledger = "4xt5",
        bool UnknownContains = false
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
