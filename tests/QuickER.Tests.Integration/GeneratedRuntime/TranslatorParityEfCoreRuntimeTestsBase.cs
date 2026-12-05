using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 述語の表（<see cref="TranslatorParityPredicateRows"/>）を EF Core 版 Repository へ流し、同じ実装先から読み戻した全行へ
/// C# のラムダを当てた結果と比べる共通基底。派生はプロバイダ（スキーマの用意と <c>Use*</c>）・生成物（<see cref="Binding"/>）と、
/// 割れると宣言する行・流せない行だけを差し込む
/// </summary>
/// <remarks>
/// <para>
/// EF Core はマルチターゲットと生成時エラーで排他になるので、<see cref="TranslatorParityRuntimeTestsBase"/> の派生にできない
/// （エンティティの型が別の名前空間に生成される）。同じ図を EF Core 単独で生成した物へ、述語の式の木を付け替えて流す
/// （<see cref="Retarget"/>＝引数と、エンティティのプロパティの参照を同じ名前のプロパティへ写す。捕捉した変数・定数はそのまま
/// 残すので、EF Core が受け取る木の形は元の行と同じ）。シードも同じ値をプロパティごとに写す（<see cref="SeedValue"/>）。
/// 生成物の型は名前空間ごとに別なので、リポジトリは <see cref="TranslatorParityEfCoreBinding"/> が名前で引いて反射で呼ぶ。
/// </para>
/// <para>
/// 生成物は 2 通り。SQL Server・SQLite の派生はチェックイン済みのフィクスチャ（SQL Server 方言で生成。SQLite の型マッパーの
/// 生成物と Fluent が同じ）を流し、PostgreSQL・MySQL・Oracle の派生は方言切替で写した図を実行時に生成した物
/// （<see cref="TranslatorParityEfCoreGenerated"/>）を流す。
/// </para>
/// <para>
/// 表の行のうち EF Core の答えが C# と割れるものは、派生の <see cref="Known"/> に理由つきで宣言する（宣言した行が一致したら赤）。
/// 宣言した行が DB の例外か EF Core の翻訳の失敗（<see cref="InvalidOperationException"/>）で終わったときも、割れたとみなす。
/// 生成物にその行の列が無い（方言切替が写せない）か型が違う行は、派生の <see cref="NotApplicable"/> に理由つきで宣言する
/// （宣言と付け替えられない行の集合が食い違えば赤＝黙って飛ばさない）。
/// </para>
/// </remarks>
public abstract class TranslatorParityEfCoreRuntimeTestsBase
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static readonly IReadOnlyDictionary<string, string> None =
        new Dictionary<string, string>();

    /// <summary>
    /// 述語の表に残した列の側の符号だけの変換の行（int の列の (uint) と int の範囲の外の decimal の値。生成の表の値のプールでは作れない）の
    /// 割れの理由。EF Core 版は 5 方言とも列の側の (uint) を負の値を折り返さない変換に書くので、C# が折り返して当てる int.MinValue の行に
    /// 当たらない（生成の表の既知の失敗の規則 SignOnlyColumnCast と同じ振る舞い。指摘
    /// <see cref="TranslatorParityBindingKnownFailures.EfCoreNarrowingColumnCastFinding"/>・Pending・きっかけ待ち）
    /// </summary>
    protected const string SignOnlyCastDecimalValue =
        "EF Core 版は列の側の (uint) を負の値を折り返さない変換に書き、C# が折り返して当てる int.MinValue の行に当たらない（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreNarrowingColumnCastFinding
        + "・Pending・きっかけ待ち。docs/code-generation.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation に、列は変換せずに値の側を変換する回避を書いた）";

    /// <summary>
    /// EF Core の答えが C# と割れると分かっている行と、その理由。宣言した行は C# と割れることを表明する（一致したら赤）
    /// </summary>
    protected abstract IReadOnlyDictionary<string, string> Known { get; }

    /// <summary>
    /// 5 方言とも EF Core の答えが C# と割れる行（C# と違う行を返す行と、翻訳できずに断る行。区切り fix-binding-m4 のフェーズ 2 と
    /// 修正の区切り「翻訳器」で QuickER 版の直しの隣に足した行で、QuickER 版を先にする方針のきっかけ待ち）。派生の <see cref="Known"/> と重ねない
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> CommonKnown = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["comparer-static-enumerable-contains"] = ComparerSet,
        ["comparer-sorted-set-contains"] = ComparerSet,
        ["comparer-immutable-set-contains"] = ComparerSet,
        ["comparer-dictionary-keys-contains"] = ComparerSet,
        ["comparer-set-not-contains"] = ComparerSet,
        ["comparer-array-extension-contains"] = SpanContainsWithComparer,
        ["comparer-default-static-contains"] = SpanContainsWithComparer,
        ["boxed-list-contains-other-type"] = BoxedElements,
        ["boxed-array-with-null-contains"] = BoxedElements,
        ["bigint-column-boxed-decimal-array-contains-long-edges"] = BoxedElements,
        [UserEqualsElementRowId] = UserEqualsObjectElement,
        ["boxed-name-equals-boxed-name-value"] = ObjectReferenceEquality,
        ["boxed-name-one-side-object-value"] = ObjectReferenceEquality,
        ["contains-receiver-lookup"] = UntranslatableContains,
        ["contains-receiver-keyed-collection"] = UntranslatableContains,
        ["contains-receiver-hashtable"] = UntranslatableContains,
        ["contains-receiver-ordered-dictionary"] = UntranslatableContains,
        ["static-contains-non-comparer-third-argument"] = UntranslatableContains,
        ["contains-receiver-array-list"] = UntranslatableArrayList,
        ["equals-method-string-columns-ignore-case"] = UntranslatableIgnoreCaseEquals,
        ["comparer-readonly-set-contains"] = ComparerSet,
        ["comparer-readonly-dictionary-keys-contains"] = ComparerSet,
        ["comparer-sorted-list-keys-contains"] = ComparerSet,
        ["comparer-sorted-set-view-contains"] = ComparerSet,
        ["comparer-interface-set-contains"] = ComparerSet,
        ["comparer-static-set-contains"] = ComparerSet,
        ["contains-receiver-user-collection-static"] = UserContains,
        ["contains-receiver-user-collection"] = UserContains,
        ["contains-receiver-list-subclass-hiding-contains"] = UserContains,
        ["contains-receiver-collection-over-user-list"] = UserContains,
        ["contains-receiver-keyed-collection-same-types"] = UserContains,
        ["contains-receiver-user-contains-method"] = UntranslatableUserContainsMethod,
        ["contains-receiver-linq-comparer-append"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-cast"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-concat"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-default-if-empty"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-distinct"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-of-type"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-order-by"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-prepend"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-reverse"] = TranslatorFixGap,
        ["contains-receiver-linq-comparer-union"] = TranslatorFixGap,
        ["contains-receiver-list-explicit-contains-static"] = TranslatorFixGap,
        ["contains-receiver-sorted-set-overriding-contains"] = TranslatorFixGap,
        ["whitespace-collation-name"] = TranslatorFixWhiteSpace,
        ["whitespace-collation-name-negated"] = TranslatorFixWhiteSpace,
        ["whitespace-collation-code"] = TranslatorFixWhiteSpace,
        ["whitespace-collation-code-negated"] = TranslatorFixWhiteSpace,
        ["whitespace-collation-ansi"] = TranslatorFixWhiteSpace,
        ["whitespace-collation-ansi-negated"] = TranslatorFixWhiteSpace,
        ["boxed-value-type-equals-self"] = TranslatorFixUntranslatable,
        ["boxed-value-type-list-contains-other-type"] = TranslatorFixUntranslatable,
        ["comparer-user-comparable-default-contains"] = TranslatorFixUntranslatable,
        ["comparer-sorted-object-set-static-null-comparer-contains"] = TranslatorFixUntranslatable,
        ["comparer-default-int-comparer-static-null-comparer-contains"] =
            TranslatorFixUntranslatable,
        ["equals-ignore-case-negated-group-column"] = TranslatorFixUntranslatable,
        ["equals-ignore-case-negated-null-variable"] = TranslatorFixUntranslatable,
        ["equals-ignore-case-negated-value"] = TranslatorFixUntranslatable,
        ["static-equals-ignore-case-negated-null-variable"] = TranslatorFixUntranslatable,
        ["static-equals-ignore-case-negated-value"] = TranslatorFixUntranslatable,
        ["user-conversion-date-part-fiscal-year"] = TranslatorFixUntranslatable,
        ["user-extension-contains-static"] = TranslatorFixUntranslatable,
        ["user-extension-contains-static-negated"] = TranslatorFixUntranslatable,
        ["contains-receiver-array-list-overriding-contains"] = TranslatorFixArrayList,
        ["contains-receiver-array-list-subclass"] = TranslatorFixArrayList,
    }
        .Concat(
            TranslatorParityPredicateRows
                .StringComparisonEqualsRowIds.Where(id => id != OrdinalColumnEqualsRowId)
                .Select(id => KeyValuePair.Create(id, TranslatorFixUntranslatable))
        )
        .ToDictionary(StringComparer.Ordinal);

    /// <summary>
    /// 列どうしの序数の string.Equals の行（MySQL の EF Core 版は C# と同じ行を返し、ほかの 4 方言は C# と割れるので、5 方言に共通の行に
    /// 入れず、4 方言の派生の <see cref="Known"/> に <see cref="TranslatorFixUntranslatable"/> で載せる）
    /// </summary>
    protected const string OrdinalColumnEqualsRowId = "string-equals-ordinal-column";

    /// <summary>
    /// StringComparison を渡す Contains の、値が null でない行（MySQL の EF Core 版は翻訳して C# と同じ行を返し、ほかの 4 方言は翻訳できずに
    /// 断るので、5 方言に共通の行に入れず、4 方言の派生の <see cref="Known"/> に <see cref="TranslatorFixUntranslatable"/> で載せる）
    /// </summary>
    protected const string OrdinalContainsValueRowId =
        TranslatorParityPredicateRows.StringMatchComparisonOverloadValue;

    /// <summary>修正の区切り「翻訳器」で見る行のうち、EF Core が C# と違う行を返す行の理由</summary>
    protected const string TranslatorFixGap =
        "EF Core は既定でない比較器（object の比較器・比較器つきの集合の上の LINQ の演算子の結果）と、利用者が上書き・再実装した Contains を見ずに値の IN にし、C# と違う行を返す（修正の区切り「翻訳器」の指摘 5XTB2・5XTB3・5S2T5 の行）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>静的な型が object の辺を持つ == と != を EF Core が値の等値に訳す理由（修正の区切り「翻訳器」の 4XT5 の隣）</summary>
    protected const string ObjectReferenceEquality =
        "静的な型が object の辺を持つ == と != は C# では参照の比較で、箱に入れた値と読み戻した文字列はどの行とも同じインスタンスにならないが、EF Core は値の等値に訳して C# と違う行を返す（docs/code-generation.md「Null compensation」。QuickER 版は断る。値型の箱どうしの行は、SQLite のプロバイダでは decimal を文字列で比べるので C# と同じ答えになり、ほかの 4 方言の派生にだけ載せる）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>
    /// 要素の型が object の並びの、利用者の Equals(object) を持つ要素を含む Contains の行（5 方言に共通の <see cref="CommonKnown"/> に載せ、
    /// ドライバが値を束縛できずに断る例外の型は方言ごとに違うので、SQLite のほかの 4 方言の派生の <see cref="KnownParameterRefusals"/> に載せる）
    /// </summary>
    protected const string UserEqualsElementRowId = "boxed-list-contains-user-equals-element";

    /// <summary>要素の型が object の並びの、利用者の Equals(object) を持つ要素を EF Core のプロバイダが束縛できない理由（4XT5 の行）</summary>
    private const string UserEqualsObjectElement =
        "要素の型が object の並びの Contains は、C# では要素の Equals(object) が答える（docs/code-generation.md「Null compensation」の要素の型が object の並び。QuickER 版は上書きした型を名指しして断る）。EF Core は並びをパラメータとして送り、5 方言ともプロバイダが利用者の型の値を束縛できずに例外で断る（SQLite は InvalidOperationException、SQL Server と MySQL は InvalidCastException、PostgreSQL は NotSupportedException、Oracle は ArgumentException）。黙って違う行を返す形ではない（指摘 4XT5 の行で見た）";

    /// <summary>箱に入れた受け手の Equals(object) を EF Core が偽に畳む理由（SQL Server・PostgreSQL・MySQL・Oracle。4XT5 の隣）</summary>
    protected const string BoxedReceiverEqualsObject =
        "decimal へ広げて object へ箱に入れた列の Equals(object) は、C# では decimal の値の等値で行に当たるが、EF Core は受け手と値の型が違うとみなして偽に畳み、どの行も返さない（値の束縛の生成の表の Equals(object) の畳み方と同じ形。SQLite のプロバイダは decimal を文字列で比べる別の理由で割れ、その派生が載せる）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>修正の区切り「翻訳器」で見る string.IsNullOrWhiteSpace の行で、EF Core が C# と違う行を返す理由（5S2T13）</summary>
    private const string TranslatorFixWhiteSpace =
        "EF Core は string.IsNullOrWhiteSpace を DB の空文字列・空白の比較に書き、照合順序で重みの無い文字だけの値・ASCII の外の空白類だけの値で char.IsWhiteSpace と違う行を返す（5 方言とも。修正の区切り「翻訳器」の指摘 5S2T13 の行）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>修正の区切り「翻訳器」で見る整数の列の側の (float)・(double)(float) の変換の行で、EF Core が C# と違う行を返す理由（5XTB4）</summary>
    protected const string TranslatorFixFloatColumnCast =
        "EF Core は整数の列の側の (float)・(double)(float) の変換を、C# の単精度への丸めを写さない SQL の型変換に書き、2^24・2^53 を超える整数の行で C# と違う行を返す（修正の区切り「翻訳器」の指摘 5XTB4 の行）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>修正の区切り「翻訳器」で見る列の側の DateTime から DateTimeOffset への変換の行で、EF Core が C# と違う行を返す理由（5S2T11）</summary>
    protected const string TranslatorFixColumnOffsetConversion =
        "EF Core は列の側の DateTime から DateTimeOffset への変換を DB の型変換に書き、C# が実行する機械の時間帯で変換するのを写さないので、時間帯の差の分だけ違う行を返す（SQL Server・PostgreSQL・MySQL で見た。Oracle は C# と一致。時間帯の差が 0 の機械〔CI の Linux のランナーの UTC〕と、差があっても比べる値をまたぐ行が無い機械では C# と一致するので、宣言は ColumnOffsetConversionSplits が真の機械でだけ数える。修正の区切り「翻訳器」の指摘 5S2T11 の行）。QuickER 版は名指しで断る。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>修正の区切り「翻訳器」で見る行のうち、EF Core が翻訳できずに断る行の理由</summary>
    protected const string TranslatorFixUntranslatable =
        "EF Core はこの式（StringComparison を渡した string.Equals と Contains・大文字小文字を無視する Equals の否定・boxed の値型の Equals と Contains・利用者の IComparable の型の Contains・比較器に null を渡した SortedSet への静的な Enumerable.Contains の 3 引数・利用者の変換の日付部品・利用者の拡張メソッドの Contains）を翻訳できずに断る（\"could not be translated\" の InvalidOperationException。MySQL の string.Equals と Equals の否定は COLLATE の式に型の対応が無い InvalidOperationException）。黙って違う行を返す形ではない（修正の区切り「翻訳器」の指摘 5S2T10・6XTA2・6XTB10・5XTB3・6XTB7・5XTA4・6S2T5 の行で見た）";

    /// <summary>修正の区切り「翻訳器」で見る行のうち、EF Core が ArrayList を継いだ型のパラメータを断る行の理由</summary>
    private const string TranslatorFixArrayList =
        "EF Core は ArrayList を継いだ型のパラメータに型の対応を付けられず（\"does not have a type mapping assigned\" の InvalidOperationException）断る。黙って違う行を返す形ではない（修正の区切り「翻訳器」の指摘 5XTB2 の行で見た）";

    private const string UserContains =
        "EF Core は、答える Contains が利用者の型（IList の実装・new で隠した Contains・利用者の IList を包む Collection・キーで答える KeyedCollection<int, int>）でも、Contains を呼ばずに要素を列挙して値の IN にする（Contains が既定の等値でなければ、黙って違う行を返す）。QuickER 版は答える型を名指しして断る（EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「QuickER 版の翻訳の取り残し」のフェーズ 3 で見つけた）";

    private const string UntranslatableUserContainsMethod =
        "EF Core は ICollection<T> でない利用者の型の自前の Contains を翻訳できずに断る（\"could not be translated\" の InvalidOperationException）。QuickER 版も答える型を名指しして断るので、黙って違う行を返す形ではない（区切り「QuickER 版の翻訳の取り残し」のフェーズ 3 で見た）";

    private const string UntranslatableIgnoreCaseEquals =
        "EF Core は列どうしの大文字小文字を無視する string.Equals(string, StringComparison) を翻訳できずに断る（SQL Server・SQLite・PostgreSQL・Oracle は \"could not be translated\"、MySQL は COLLATE の式に型の対応が無い InvalidOperationException）。QuickER 版は LOWER どうしで比べる（EF Core 版だけの空き・黙って違う行を返す形ではない・QuickER 版を先にする方針のきっかけ待ち。区切り「QuickER 版の翻訳の取り残し」のフェーズ 2 で見つけた）";

    private const string UntranslatableContains =
        "EF Core はこの Contains（ILookup・Hashtable・OrderedDictionary の Contains・利用者の拡張メソッドは \"could not be translated\" の InvalidOperationException、KeyedCollection は AsQueryable の ArgumentException）を翻訳できずに断る。QuickER 版も同じ形を翻訳できない式として断るので、黙って違う行を返す形ではない（区切り fix-binding-m4 のフェーズ 3 の受け手の形の水準で見た）";

    private const string UntranslatableArrayList =
        "EF Core は非ジェネリックの ArrayList のパラメータに型の対応を付けられず（\"does not have a type mapping assigned\" の InvalidOperationException）断る。QuickER 版は IN にする（EF Core 版だけの空き・黙って違う行を返す形ではない・QuickER 版を先にする方針のきっかけ待ち。区切り fix-binding-m4 のフェーズ 3 で見つけた）";

    private const string ComparerSet =
        "EF Core は既定でない比較器でつながる Contains を、比較器を見ずに値の IN にする（比較器を持つ集合）か翻訳できずに断る（比較器を渡した静的な Enumerable.Contains。指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreComparerSetFinding
        + "・Pending・きっかけ待ち）";

    private const string SpanContainsWithComparer =
        "C# 14 が比較器を渡した配列の Contains を MemoryExtensions.Contains(ReadOnlySpan, 値, 比較器) に解決し、EF Core はその span をパラメータとして評価できずに InvalidOperationException（中の例外は ReadOnlySpan の TypeLoadException）で断る。既定の比較器を明示しても同じ（指摘 "
        + EfCoreSpanContainsWithComparerFinding
        + "・Pending・きっかけ待ち。区切り fix-binding-m4 のフェーズ 2 で見つけた）";

    private const string BoxedElements =
        "EF Core は要素の静的な型が object の並びの Contains を、要素の実行時の型を見ずに値で比べる（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreBoxedElementsFinding
        + "・Pending・きっかけ待ち）";

    /// <summary>EF Core が比較器を渡した span の Contains を評価できない指摘の名前（きっかけ待ち）</summary>
    public const string EfCoreSpanContainsWithComparerFinding =
        "efcore-span-contains-with-comparer";

    /// <summary>割れると宣言した行の全部（5 方言に共通の行と派生の <see cref="Known"/>）</summary>
    /// <remarks>
    /// 理由が <see cref="TranslatorFixColumnOffsetConversion"/> の宣言は、実行する機械の時間帯で割れるとき
    /// （<see cref="ColumnOffsetConversionSplits"/> が真）だけ数える。割れない機械では宣言を外し、その行は C# と同じ行を返すことを表明する。
    /// </remarks>
    private IReadOnlyDictionary<string, string> AllKnown =>
        CommonKnown
            .Concat(Known)
            .Where(entry =>
                entry.Value != TranslatorFixColumnOffsetConversion
                || ColumnOffsetConversionSplits(TimeZoneInfo.Local)
            )
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>
    /// 列の側の DateTime から DateTimeOffset への変換の行が、時間帯 <paramref name="zone"/> の機械で EF Core と割れるか（シードの at の値の
    /// どれかで、その時間帯の時差で変換した値と時差 0 で変換した値が、比べる値 <see cref="TranslatorParityPredicateRows.ColumnOffsetInstantUtc"/>
    /// の違う側に来る）
    /// </summary>
    /// <remarks>
    /// <para>
    /// C# は列の値をその時刻での <paramref name="zone"/> の時差で DateTimeOffset にして比べ、EF Core の SQL Server・PostgreSQL・MySQL は
    /// 時差 0 で比べる（<see cref="TranslatorFixColumnOffsetConversion"/>）。時差が 0 の機械では両者は同じ行を返し、時差があっても
    /// 比べる値をまたぐ行が無ければ同じ行を返す（時差 +1 時間はシードのどの行もまたがない）。
    /// </para>
    /// <para>
    /// 判定はこの 1 か所だけで、<see cref="AllKnown"/> が実行する機械の時間帯（<see cref="TimeZoneInfo.Local"/>）を渡す。
    /// </para>
    /// </remarks>
    /// <param name="zone">時間帯</param>
    internal static bool ColumnOffsetConversionSplits(TimeZoneInfo zone) =>
        TranslatorParityRuntimeTestsBase
            .SeedProbes()
            .Where(probe => probe.At is not null)
            .Select(probe => probe.At!.Value)
            .Any(at =>
                new DateTimeOffset(at, zone.GetUtcOffset(at))
                    >= TranslatorParityPredicateRows.ColumnOffsetInstantUtc
                != new DateTimeOffset(at, TimeSpan.Zero)
                    >= TranslatorParityPredicateRows.ColumnOffsetInstantUtc
            );

    /// <summary>
    /// 生成物にその行の列が無いか型が違うので流せない行と、その理由（製品の事実）。付け替えられない行の集合と同じでなければ赤
    /// </summary>
    protected virtual IReadOnlyDictionary<string, string> NotApplicable => None;

    /// <summary>
    /// 流せない行の全部：派生の <see cref="NotApplicable"/> と、値オブジェクトの列の行（<see cref="ValueObjectProbePredicate"/>。EF Core 版の生成物は
    /// 値オブジェクトを持たず、列の型が違うので付け替えられない）
    /// </summary>
    private IReadOnlyDictionary<string, string> NotRunnable =>
        NotApplicable
            .Concat(
                TranslatorParityPredicateRows
                    .Table.Where(row => row.Input is ValueObjectProbePredicate)
                    .Select(row => KeyValuePair.Create(row.Id, ValueObjectRowReason))
            )
            .ToDictionary(StringComparer.Ordinal);

    private const string ValueObjectRowReason =
        "EF Core 版の生成物（TranslatorParityEfCoreFixture・方言切替の実行時の生成）は値オブジェクトを持たず、値オブジェクトの列の型が違う";

    /// <summary>流す生成物（既定はチェックイン済みのフィクスチャ）</summary>
    protected virtual TranslatorParityEfCoreBinding Binding =>
        TranslatorParityEfCoreBinding.CheckedIn;

    /// <summary>スキーマを作り直し、生成の EF Core 版 Repository を登録した DI コンテナを返す</summary>
    protected abstract Task<ServiceProvider> CreateProviderAsync();

    /// <summary>
    /// シードの値を、生成物のプロパティへ入れる値へ直す（既定はそのまま）。方言のプロバイダの規則に合わせるときだけ差し込む
    /// </summary>
    /// <param name="target">入れる先のプロパティ</param>
    /// <param name="value">翻訳器の一致のフィクスチャのシードの値</param>
    protected virtual object? SeedValue(PropertyInfo target, object? value) => value;

    /// <summary>
    /// 固定長のバイナリの列（プロパティ名 → 長さ）。期待を作るとき、これらの列と比べる値をその列へ保存したときの値へ直す
    /// （<see cref="TranslatorParityRuntimeTestsBase.ComparingBytes"/>。SQL Server の派生だけが持つ）
    /// </summary>
    protected virtual IReadOnlyDictionary<string, BinaryColumnLength>? BinaryColumnLengths => null;

    /// <summary>宣言した行が表に実在し、割れる行と流せない行が重ならないことを表明する（行の改名で宣言が黙って効かなくなるのを防ぐ）</summary>
    [Fact(DisplayName = "[翻訳パリティ/EF Core] 割れる・流せないと宣言した行は述語の表に実在する")]
    public void Known_NamesExistingRows()
    {
        var ids = TranslatorParityPredicateRows.Table.Select(row => row.Id).ToHashSet();
        Known.Keys.Intersect(CommonKnown.Keys).Should().BeEmpty();
        AllKnown.Keys.Concat(NotApplicable.Keys).Where(id => !ids.Contains(id)).Should().BeEmpty();
        AllKnown.Keys.Intersect(NotRunnable.Keys).Should().BeEmpty();
        KnownParameterRefusals.Keys.Where(id => !AllKnown.ContainsKey(id)).Should().BeEmpty();
        CommonParameterRefusals.Keys.Where(id => !CommonKnown.ContainsKey(id)).Should().BeEmpty();
    }

    /// <summary>
    /// 列の側の DateTime から DateTimeOffset への変換の行が割れるかの判定（<see cref="ColumnOffsetConversionSplits"/>）が、時間帯の時差で
    /// 答えを変えることを表明する（時差 0 と +1 時間は割れない・+9 時間と -5 時間は割れる）
    /// </summary>
    /// <param name="offsetHours">時間帯の時差（時間）</param>
    /// <param name="splits">割れるか</param>
    [Theory(
        DisplayName = "[翻訳パリティ/EF Core] 列の側の DateTimeOffset への変換の行は時差でシードの行がまたぐ機械でだけ割れる"
    )]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(9, true)]
    [InlineData(-5, true)]
    public void ColumnOffsetConversionSplits_FollowsZoneOffset(int offsetHours, bool splits)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone(
            $"quicker-test-{offsetHours}",
            TimeSpan.FromHours(offsetHours),
            $"quicker-test-{offsetHours}",
            $"quicker-test-{offsetHours}"
        );

        ColumnOffsetConversionSplits(zone).Should().Be(splits);
    }

    /// <summary>
    /// <see cref="Known"/> のうち、ドライバがパラメータの値を送れないとして断って割れる行と、断るときの例外の型（既定は無し。ほかの Known の
    /// 行は DB の例外か翻訳の失敗でだけ割れたとみなす）。例：SqlClient が time の範囲の外の TimeSpan を <see cref="OverflowException"/> で、
    /// Npgsql が時差 0 でない DateTimeOffset を <see cref="ArgumentException"/> で断る
    /// </summary>
    protected virtual IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(StringComparer.Ordinal);

    /// <summary>
    /// 5 方言に共通の、翻訳の失敗でなく引数の誤りの例外で割れる <see cref="CommonKnown"/> の行と例外の型：KeyedCollection の受け手は、EF Core が
    /// 値の並びを AsQueryable に渡そうとして <see cref="ArgumentException"/> で断る
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Type> CommonParameterRefusals =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["contains-receiver-keyed-collection"] = typeof(ArgumentException),
        };

    /// <summary>流せないと宣言した行が、生成物へ付け替えられない行とちょうど同じことを表明する</summary>
    [Fact(
        DisplayName = "[翻訳パリティ/EF Core] 流せないと宣言した行は、生成物へ付け替えられない行とちょうど同じ"
    )]
    public void NotApplicable_IsExactlyTheRowsThatCannotBeRetargeted()
    {
        var unretargetable = TranslatorParityPredicateRows
            .Table.Where(row =>
                Retarget(Input(row.Id).Predicate, Binding.Type(Input(row.Id).Entity)).Problem
                    is not null
            )
            .Select(row => row.Id);

        unretargetable.Should().BeEquivalentTo(NotRunnable.Keys);
    }

    /// <summary>
    /// 述語の表の 1 行が、EF Core 版でも C# と同じ行を返すことを検証する（<see cref="Known"/> の行は割れることを検証する）
    /// </summary>
    [Theory(DisplayName = "[翻訳パリティ/EF Core] 述語の表の行が C# と同じ行を返す")]
    [MemberData(
        nameof(TranslatorParityPredicateRows.Ids),
        MemberType = typeof(TranslatorParityPredicateRows)
    )]
    public async Task Predicate_MatchesCSharp(string id)
    {
        if (NotRunnable.TryGetValue(id, out var notApplicable))
        {
            // 流せないことは NotApplicable_IsExactlyTheRowsThatCannotBeRetargeted が表明する
            TestContext.Current.TestOutputHelper?.WriteLine($"行 {id} は流せない: {notApplicable}");

            return;
        }

        await using var provider = await CreateProviderAsync();

        List<long> expected;
        List<long> actual;
        LambdaExpression predicate;

        try
        {
            (expected, actual, predicate) = await RunRowAsync(provider, id);
        }
        catch (Exception exception)
            when (AllKnown.ContainsKey(id)
                && (
                    exception is DbException or InvalidOperationException
                    || (
                        (
                            KnownParameterRefusals.TryGetValue(id, out var refusal)
                            || CommonParameterRefusals.TryGetValue(id, out refusal)
                        ) && refusal.IsInstanceOfType(exception)
                    )
                )
            )
        {
            // 宣言した行が DB の例外か翻訳の失敗で割れた。ドライバがパラメータの値を断る例外（OverflowException・ArgumentException）は
            // KnownParameterRefusals に載せた行の、載せた型だけ（ほかの Known の行の桁あふれや引数の誤りを黙って通さない）。C# は例外にしない
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"行 {id} は宣言どおり割れた: {exception.Message}"
            );

            return;
        }

        // 並び替えの行は並びで割れる（同じ行の集まりで並びだけが違う）ので、並びまで比べて違うことを表明する
        if (
            AllKnown.TryGetValue(id, out var orderReason)
            && TranslatorParityPredicateRows.Table[id].Input is OrderedProbePredicate
        )
        {
            actual
                .Should()
                .NotEqual(
                    expected,
                    "行 {0} は EF Core で並びが割れると宣言している（{1}）。一致するようになったら宣言を消す",
                    id,
                    orderReason
                );

            return;
        }

        if (AllKnown.TryGetValue(id, out var reason))
        {
            actual
                .Should()
                .NotBeEquivalentTo(
                    expected,
                    "行 {0} は EF Core で割れると宣言している（{1}）。一致するようになったら宣言を消す",
                    id,
                    reason
                );

            return;
        }

        if (TranslatorParityPredicateRows.Table[id].Input is OrderedProbePredicate)
        {
            actual.Should().Equal(expected, "行 {0} の並びは C# の並びと同じであるべき", id);

            return;
        }

        actual
            .Should()
            .BeEquivalentTo(expected, "条件 {0} は C# の意味論と同じ行を返すべき", predicate);
    }

    // ===== 値の束縛の生成の表 =====

    /// <summary>派生が担う実装先（属性 <see cref="RuntimeCellAttribute"/> の述語の一致の実装先）</summary>
    private RuntimeTarget BindingTarget =>
        GetType()
            .GetCustomAttributes<RuntimeCellAttribute>(inherit: false)
            .Single(cell => cell.Feature == RuntimeFeatures.TranslatorParity)
            .Target;

    /// <summary>
    /// 値の束縛の生成の表（<see cref="TranslatorParityBindingRows"/>）の 1 行が、EF Core 版でも C# の評価と同じ答えを返すことを検証する
    /// （例外は不一致。既知の失敗は <see cref="TranslatorParityBindingKnownFailures"/> と厳密に照合する）
    /// </summary>
    /// <remarks>
    /// Query は当たる行のキーを、ExecuteDelete は消した数と残った行のキーを、ExecuteUpdate（QuickErDbContext に書く・SET は列を自分自身へ代入して
    /// 値を変えない）は WHERE が当てた行の数を比べる。派生は DbContext の構成に <see cref="BindingParameterCapture.EfCoreInterceptor"/> を足し、
    /// 経路の操作のコマンドのパラメータを結果に残す。
    /// </remarks>
    [Theory(DisplayName = "[翻訳パリティ/EF Core] 値の束縛の生成の表の行が C# と同じ答えを返す")]
    [MemberData(
        nameof(TranslatorParityBindingRows.EfCoreIds),
        MemberType = typeof(TranslatorParityBindingRows)
    )]
    public async Task Binding_MatchesCSharp(string id)
    {
        await using var provider = await CreateProviderAsync();
        var outcome = await RunBindingRowAsync(provider, id);

        TranslatorParityBindingKnownFailures.AssertRow(BindingTarget, id, outcome);
    }

    /// <summary>
    /// 分岐の軸の台帳の指摘のセル（この実装先を範囲に持つ、値の束縛の生成の表に結んだ項目の必ず含む行）を流し、未修正の項目はセルが C# と割れて
    /// 項目の Pending に当たり、修正済みの項目はセルで証拠が出ることを照合する（<see cref="TranslatorParityBindingEvidence.CellProblems"/>）
    /// </summary>
    [Fact(
        DisplayName = "[翻訳パリティ/EF Core] 値の束縛の台帳の指摘のセルは、未修正なら項目の Pending に当たり、修正済みなら証拠が出る"
    )]
    public async Task LedgerCells_FollowStatus()
    {
        var outcomes = new Dictionary<string, BindingRunOutcome>(StringComparer.Ordinal);

        foreach (var id in TranslatorParityBindingEvidence.CellRowIdsFor(BindingTarget))
        {
            await using var provider = await CreateProviderAsync();
            outcomes[id] = await RunBindingRowAsync(provider, id);
        }

        TranslatorParityBindingEvidence.CellProblems(BindingTarget, outcomes).Should().BeEmpty();
    }

    /// <summary>値の束縛の生成の表の既知の失敗の項目は、この実装先が流す行を名指す</summary>
    [Fact(
        DisplayName = "[翻訳パリティ/EF Core] 値の束縛の既知の失敗は、この実装先が流す生成の表の行を名指す"
    )]
    public void BindingKnown_NamesRowsTheTargetRuns() =>
        TranslatorParityBindingKnownFailures.Problems(BindingTarget).Should().BeEmpty();

    /// <summary>値の束縛の生成の表の 1 行のシードを写して入れ、経路を流して C# の評価と比べた結果を返す</summary>
    private async Task<BindingRunOutcome> RunBindingRowAsync(ServiceProvider provider, string id)
    {
        var row = TranslatorParityBindingRows.Rows[id].Input;
        var (entityName, repositoryName, seeds, setColumn) = row.Entity switch
        {
            BindingEntity.Probe => (
                "ProbeEntity",
                "IProbeRepository",
                (IEnumerable)TranslatorParityRuntimeTestsBase.SeedProbes(),
                "Name"
            ),
            BindingEntity.SmallChild => (
                "SmallChildEntity",
                "ISmallChildRepository",
                TranslatorParityRuntimeTestsBase.CrossTypeChildren(),
                "BigParentId"
            ),
            _ => (
                "BigParentEntity",
                "IBigParentRepository",
                TranslatorParityRuntimeTestsBase.WideBigParents(),
                "Label"
            ),
        };
        var entityType = Binding.Type(entityName);
        var (predicate, problem) = Retarget(row.Predicate, entityType);

        if (predicate is null)
        {
            throw new InvalidOperationException($"行 {id} を付け替えられない: {problem}");
        }

        // small_child の外部キーは big_parent を指すので、親を先に入れる
        if (row.Entity == BindingEntity.SmallChild)
        {
            var parents = provider.GetRequiredService(Binding.Type("IBigParentRepository"));

            foreach (var parent in TranslatorParityRuntimeTestsBase.CrossTypeParents())
            {
                await TranslatorParityEfCoreBinding.InsertAsync(
                    parents,
                    Copy(parent, Binding.Type("BigParentEntity")),
                    Ct
                );
            }
        }

        var repository = provider.GetRequiredService(Binding.Type(repositoryName));

        foreach (var seed in seeds)
        {
            await TranslatorParityEfCoreBinding.InsertAsync(repository, Copy(seed, entityType), Ct);
        }

        var stored = await TranslatorParityEfCoreBinding.QueryAsync(repository, null, Ct);
        var compiled = predicate.Compile();
        var hits = stored.Where(e => (bool)compiled.DynamicInvoke(e)!).Select(KeyOf).ToList();
        var path = row.QueryPath;
        var expected = path switch
        {
            TranslatorParityBindingRows.ExecuteDelete =>
                $"deleted={hits.Count} remaining={BindingRunOutcome.Keys(stored.Select(KeyOf).Except(hits))}",
            TranslatorParityBindingRows.ExecuteUpdate => $"rows={hits.Count}",
            _ => BindingRunOutcome.Keys(hits),
        };
        IReadOnlyList<CapturedParameter> parameters;
        IReadOnlyList<string> commandTexts;
        string actual;

        using (var capture = BindingParameterCapture.Begin())
        {
            try
            {
                actual = path switch
                {
                    TranslatorParityBindingRows.ExecuteDelete =>
                        $"deleted={await TranslatorParityEfCoreBinding.ExecuteDeleteAsync(repository, predicate, Ct)}",
                    TranslatorParityBindingRows.ExecuteUpdate =>
                        $"rows={await Binding.ExecuteUpdateAsync(provider, entityType, predicate, setColumn, Ct)}",
                    _ => BindingRunOutcome.Keys(
                        (
                            await TranslatorParityEfCoreBinding.QueryAsync(
                                repository,
                                predicate,
                                Ct
                            )
                        ).Select(KeyOf)
                    ),
                };
            }
            catch (Exception exception)
            {
                return BindingRunOutcome.Threw(path, expected, exception, capture.Parameters) with
                {
                    CommandTexts = capture.CommandTexts,
                };
            }

            parameters = capture.Parameters;
            commandTexts = capture.CommandTexts;
        }

        if (path == TranslatorParityBindingRows.ExecuteDelete)
        {
            var remaining = (
                await TranslatorParityEfCoreBinding.QueryAsync(repository, null, Ct)
            ).Select(KeyOf);
            actual += $" remaining={BindingRunOutcome.Keys(remaining)}";
        }

        return BindingRunOutcome.Compared(path, expected, actual, parameters) with
        {
            CommandTexts = commandTexts,
        };
    }

    /// <summary>行の入力：対象のエンティティとリポジトリの名前・シード・述語</summary>
    private static (
        string Entity,
        string Repository,
        IEnumerable Seeds,
        LambdaExpression Predicate
    ) Input(string id) =>
        TranslatorParityPredicateRows.Table[id].Input switch
        {
            ProbePredicate probe => (
                "ProbeEntity",
                "IProbeRepository",
                TranslatorParityRuntimeTestsBase.SeedProbes(),
                probe.Predicate
            ),
            OrderedProbePredicate ordered => (
                "ProbeEntity",
                "IProbeRepository",
                TranslatorParityRuntimeTestsBase.SeedProbes(),
                ordered.Predicate
            ),
            SmallChildPredicate child => (
                "SmallChildEntity",
                "ISmallChildRepository",
                TranslatorParityRuntimeTestsBase.CrossTypeChildren(),
                child.Predicate
            ),
            BigParentPredicate parent => (
                "BigParentEntity",
                "IBigParentRepository",
                TranslatorParityRuntimeTestsBase.WideBigParents(),
                parent.Predicate
            ),
            WideProbePredicate wide => (
                "ProbeEntity",
                "IProbeRepository",
                TranslatorParityRuntimeTestsBase
                    .SeedProbes()
                    .Concat(TranslatorParityRuntimeTestsBase.WideProbes())
                    .ToList(),
                wide.Predicate
            ),
            SeededProbePredicate seeded => (
                "ProbeEntity",
                "IProbeRepository",
                TranslatorParityRuntimeTestsBase
                    .SeedProbes()
                    .Concat(TranslatorParityPredicateRows.SeedSet(seeded.Seed))
                    .ToList(),
                seeded.Predicate
            ),
            ValueObjectProbePredicate valueObject => (
                "ProbeEntity",
                "IProbeRepository",
                TranslatorParityRuntimeTestsBase.SeedProbes(),
                valueObject.Predicate
            ),
            _ => throw new InvalidOperationException($"行 {id} の入力の型を扱えない"),
        };

    /// <summary>
    /// 述語の表の 1 行のシードを写して入れ、全行を読み戻して C# のラムダを当てた結果（期待）と、Query() の結果（実際）をキーで返す
    /// </summary>
    private async Task<(List<long>, List<long>, LambdaExpression)> RunRowAsync(
        ServiceProvider provider,
        string id
    )
    {
        var (entityName, repositoryName, seeds, source) = Input(id);
        var entityType = Binding.Type(entityName);
        var (predicate, problem) = Retarget(source, entityType);

        if (predicate is null)
        {
            throw new InvalidOperationException($"行 {id} を付け替えられない: {problem}");
        }

        // small_child の外部キーは big_parent を指すので、親を先に入れる
        if (TranslatorParityPredicateRows.Table[id].Input is SmallChildPredicate)
        {
            var parents = provider.GetRequiredService(Binding.Type("IBigParentRepository"));

            foreach (var parent in TranslatorParityRuntimeTestsBase.CrossTypeParents())
            {
                await TranslatorParityEfCoreBinding.InsertAsync(
                    parents,
                    Copy(parent, Binding.Type("BigParentEntity")),
                    Ct
                );
            }
        }

        var repository = provider.GetRequiredService(Binding.Type(repositoryName));
        var count = 0;

        foreach (var seed in seeds)
        {
            await TranslatorParityEfCoreBinding.InsertAsync(repository, Copy(seed, entityType), Ct);
            count++;
        }

        var stored = await TranslatorParityEfCoreBinding.QueryAsync(repository, null, Ct);
        stored.Should().HaveCount(count);

        // バイナリは docs のとおりバイトの列で比べる（TranslatorParityRuntimeTestsBase.ComparingBytes）
        var compiled = TranslatorParityRuntimeTestsBase
            .ComparingBytes(predicate, BinaryColumnLengths)
            .Compile();
        var matched = stored.Where(e => (bool)compiled.DynamicInvoke(e)!);

        // 並び替えの行は、C# の OrderBy（OrderByDescending）と ThenBy(キー) の並びを期待にし、同じ並べ方の Query() と比べる
        if (TranslatorParityPredicateRows.Table[id].Input is OrderedProbePredicate ordered)
        {
            var (key, keyProblem) = Retarget(ordered.Key, entityType);

            if (key is null)
            {
                throw new InvalidOperationException(
                    $"行 {id} のキーを付け替えられない: {keyProblem}"
                );
            }

            // Include の行は子の probe_notes を入れてから読む（QuickER 版の基底と同じシード）
            if (ordered.Include)
            {
                var notes = provider.GetRequiredService(Binding.Type("IProbeNoteRepository"));

                foreach (var note in TranslatorParityRuntimeTestsBase.SeedProbeNotes())
                {
                    await TranslatorParityEfCoreBinding.InsertAsync(
                        notes,
                        Copy(note, Binding.Type("ProbeNoteEntity")),
                        Ct
                    );
                }
            }

            LambdaExpression? thenKey = null;

            if (ordered.ThenKey is { } secondKey)
            {
                (thenKey, keyProblem) = Retarget(secondKey, entityType);

                if (thenKey is null)
                {
                    throw new InvalidOperationException(
                        $"行 {id} の 2 本目のキーを付け替えられない: {keyProblem}"
                    );
                }
            }

            var keyOf = key.Compile();
            var sortKey = (Func<object, object?>)(e => keyOf.DynamicInvoke(e));
            var sorted = ordered.Descending
                ? matched.OrderByDescending(sortKey)
                : matched.OrderBy(sortKey);

            if (thenKey is not null)
            {
                var thenKeyOf = thenKey.Compile();
                sorted = sorted.ThenBy(e => thenKeyOf.DynamicInvoke(e));
            }

            IEnumerable<object> orderedAll = sorted.ThenBy(KeyOf);
            orderedAll = ordered.Skip is { } skipped ? orderedAll.Skip(skipped) : orderedAll;
            orderedAll = ordered.Take is { } taken ? orderedAll.Take(taken) : orderedAll;
            orderedAll = ordered.First ? orderedAll.Take(1) : orderedAll;
            var orderedExpected = orderedAll.Select(KeyOf).ToList();
            var orderedRows = await TranslatorParityEfCoreBinding.QueryOrderedAsync(
                repository,
                predicate,
                key,
                ordered.Descending,
                Ct,
                ordered.Include,
                ordered.Take,
                ordered.Skip,
                thenKey,
                ordered.First
            );
            var orderedActual = orderedRows.Select(KeyOf).ToList();

            // Include の行は、読み戻した子の数がシードと同じ
            if (ordered.Include)
            {
                foreach (var row in orderedRows)
                {
                    var children = (System.Collections.IEnumerable)
                        row.GetType().GetProperty("ProbeNotes")!.GetValue(row)!;
                    children
                        .Cast<object>()
                        .Should()
                        .HaveCount(
                            TranslatorParityRuntimeTestsBase
                                .SeedProbeNotes()
                                .Count(note => note.ProbeId == KeyOf(row)),
                            "行 {0} の probe {1} の Include した子の数",
                            id,
                            KeyOf(row)
                        );
                }
            }

            return (orderedExpected, orderedActual, predicate);
        }

        var expected = matched.Select(KeyOf).ToList();
        var actual = (await TranslatorParityEfCoreBinding.QueryAsync(repository, predicate, Ct))
            .Select(KeyOf)
            .ToList();

        return (expected, actual, predicate);
    }

    /// <summary>行のキー（probes は probe_id・ほかは id）</summary>
    private static long KeyOf(object entity) =>
        Convert.ToInt64(
            (
                entity.GetType().GetProperty("ProbeId") ?? entity.GetType().GetProperty("Id")
            )!.GetValue(entity),
            System.Globalization.CultureInfo.InvariantCulture
        );

    /// <summary>翻訳器の一致のフィクスチャのエンティティを、同じ名前の列のプロパティへ写して生成物のエンティティにする</summary>
    /// <remarks>生成物に無い列（方言切替が写せず外した列）は写さない。その列を参照する行は流さない（<see cref="NotApplicable"/>）。</remarks>
    private object Copy(object source, Type targetType)
    {
        var target = Activator.CreateInstance(targetType)!;

        foreach (var property in ColumnProperties(source.GetType()))
        {
            if (targetType.GetProperty(property.Name) is { } destination)
            {
                destination.SetValue(target, SeedValue(destination, property.GetValue(source)));
            }
        }

        return target;
    }

    private static IEnumerable<PropertyInfo> ColumnProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property =>
                property.GetCustomAttribute<System.ComponentModel.DataAnnotations.Schema.ColumnAttribute>()
                    is not null
            );

    /// <summary>
    /// 述語の引数の型を <paramref name="target"/> へ替え、引数のプロパティの参照を同じ名前のプロパティへ写す。
    /// 写せない（同じ名前のプロパティが無いか型が違う）ときは述語が null で、理由を返す
    /// </summary>
    internal static (LambdaExpression? Lambda, string? Problem) Retarget(
        LambdaExpression predicate,
        Type target
    )
    {
        var parameter = Expression.Parameter(target, predicate.Parameters[0].Name);
        var retargeter = new EntityRetargeter(predicate.Parameters[0], parameter);
        var body = retargeter.Visit(predicate.Body);

        return retargeter.Problem is { } problem
            ? (null, problem)
            : (Expression.Lambda(body, parameter), null);
    }

    /// <summary>引数とそのプロパティの参照だけを付け替える。捕捉した変数・定数・メソッド呼び出しはそのまま残す</summary>
    private sealed class EntityRetargeter(ParameterExpression from, ParameterExpression to)
        : ExpressionVisitor
    {
        public string? Problem { get; private set; }

        protected override Expression VisitParameter(ParameterExpression node) =>
            node == from ? to : base.VisitParameter(node);

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != from)
            {
                return base.VisitMember(node);
            }

            var sourceType = ((PropertyInfo)node.Member).PropertyType;

            if (to.Type.GetProperty(node.Member.Name) is not { } property)
            {
                Problem ??= $"生成物に列 {node.Member.Name} が無い";
            }
            else if (property.PropertyType != sourceType)
            {
                Problem ??=
                    $"列 {node.Member.Name} の型が違う（{sourceType.Name} → {property.PropertyType.Name}）";
            }
            else
            {
                return Expression.Property(to, property);
            }

            return Expression.Default(sourceType);
        }
    }
}
