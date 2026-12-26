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
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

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
/// 値オブジェクトの列の行（述語の表の <see cref="ValueObjectProbePredicate"/>・値の束縛の生成の表の列の形 <c>value-object</c>）は、同じ図の
/// probes と probe_notes を値オブジェクトありで生成した物（<see cref="ValueObjectBinding"/>）へ、式の中の型・メソッド・捕捉した値ごと付け替えて
/// 流す（<see cref="TranslatorParityValueObjectRetarget"/>）。シードは列ごとに値オブジェクトの <c>Create</c> で包む。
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
        + "・Pending・きっかけ待ち。docs/code-generation-queries.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation に、列は変換せずに値の側を変換する回避を書いた）";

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
        ["ordering-sign-cast-negative-key"] = OrderingSignOnlyCast,
        ["user-decimal-tolerance-contains-int-column"] = UntranslatableUserContainsMethod,
        [TranslatorParityPredicateRows.ValueObjectUserNotOperator] = ValueObjectHandWrittenOperator,
        ["vo-xy-user-equals-string"] = ValueObjectUserCode,
        ["vo-xy-user-equals-string-negated"] = ValueObjectUserCode,
        ["vo-xy-user-conversion-to-string"] = ValueObjectUserCode,
        ["vo-xy-user-conversion-to-string-like"] = ValueObjectUserCode,
        ["vo-name-user-bool"] = ValueObjectUserCode,
        ["vo-name-user-bool-not"] = ValueObjectUserCode,
        ["vo-name-user-bool-double-not"] = ValueObjectUserCode,
        ["vo-ratio-user-ordered-raw-less"] = ValueObjectRawParameter,
        ["vo-ratio-user-ordered-raw-greater"] = ValueObjectRawParameter,
        ["vo-ratio-user-ordered-raw-less-negated"] = ValueObjectRawParameter,
        ["vo-ratio-user-ordered-raw-greater-negated"] = ValueObjectRawParameter,
        ["vo-boxed-list-contains-generated-other-type"] = ValueObjectRawParameter,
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
                .StringComparisonEqualsRowIds.Where(id =>
                    id is not OrdinalColumnEqualsRowId
                    && !TranslatorParityPredicateRows.CultureComparisonRowIds.Contains(id)
                )
                .Select(id => KeyValuePair.Create(id, TranslatorFixUntranslatable))
        )
        .Concat(
            TranslatorParityPredicateRows.CultureComparisonRowIds.Select(id =>
                KeyValuePair.Create(id, CultureComparisonRefused)
            )
        )
        .ToDictionary(StringComparer.Ordinal);

    /// <summary>カルチャの StringComparison を渡した string のメソッドを、生成の実行器が SQL の前に断る理由（API レビューの指摘 J3）</summary>
    private const string CultureComparisonRefused =
        "カルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）を渡した string のメソッド（Equals・Contains・StartsWith・EndsWith・IndexOf・Compare）は、C# ではカルチャの規則（無視できる文字・合成と分解）で比べ、DB の照合順序はそれに従わない。EF Core 版は生成の実行器（CultureStringComparisonRefusal）が SQL の前に比べ方を名指しした InvalidOperationException で断る（QuickER 版の翻訳器と同じ。MySQL のプロバイダが列どうしをバイナリの照合順序で黙って訳す形もこれで断る。docs/code-generation-queries.md「Letter case, whitespace, and date parts」）";

    /// <summary>生成の実行器のカルチャの比べ方の断り（<see cref="CultureComparisonRefused"/>）の例外の文の断片</summary>
    private const string CultureComparisonRefusalMessage = "the culture's rules decide";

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
        "静的な型が object の辺を持つ == と != は C# では参照の比較で、箱に入れた値と読み戻した文字列はどの行とも同じインスタンスにならないが、EF Core は値の等値に訳して C# と違う行を返す（docs/code-generation-queries.md「Null compensation」。QuickER 版は断る。値型の箱どうしの行は、SQLite のプロバイダでは decimal を文字列で比べるので C# と同じ答えになり、ほかの 4 方言の派生にだけ載せる）。EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「台帳の EF Core の Pending の解除」で見る";

    /// <summary>
    /// 要素の型が object の並びの、利用者の Equals(object) を持つ要素を含む Contains の行（5 方言に共通の <see cref="CommonKnown"/> に載せ、
    /// ドライバが値を束縛できずに断る例外の型は方言ごとに違うので、SQLite のほかの 4 方言の派生の <see cref="KnownParameterRefusals"/> に載せる）
    /// </summary>
    protected const string UserEqualsElementRowId = "boxed-list-contains-user-equals-element";

    /// <summary>要素の型が object の並びの、利用者の Equals(object) を持つ要素を EF Core のプロバイダが束縛できない理由（4XT5 の行）</summary>
    private const string UserEqualsObjectElement =
        "要素の型が object の並びの Contains は、C# では要素の Equals(object) が答える（docs/code-generation-queries.md「Null compensation」の要素の型が object の並び。QuickER 版は上書きした型を名指しして断る）。EF Core は並びをパラメータとして送り、5 方言ともプロバイダが利用者の型の値を束縛できずに例外で断る（SQLite は InvalidOperationException、SQL Server と MySQL は InvalidCastException、PostgreSQL は NotSupportedException、Oracle は ArgumentException）。黙って違う行を返す形ではない（指摘 4XT5 の行で見た）";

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
        "EF Core はこの式（StringComparison を渡した string.Equals と Contains・大文字小文字を無視する Equals の否定・boxed の値型の Equals と Contains・利用者の IComparable の型の Contains・比較器に null を渡した SortedSet への静的な Enumerable.Contains の 3 引数・利用者の変換の日付部品・利用者の拡張メソッドの Contains）を翻訳できずに断る（\"could not be translated\" の InvalidOperationException。MySQL は序数の StringComparison を渡した string.Equals を相手の側に COLLATE utf8mb4_bin を付けて訳し、相手が値・関数の形〔大文字小文字を無視する比べ方は列どうしも〕と Equals の否定は、その COLLATE の式に型の対応が無い InvalidOperationException。カルチャの比べ方の行は生成の実行器が先に断るので、この理由に入れない）。黙って違う行を返す形ではない（修正の区切り「翻訳器」の指摘 5S2T10・6XTA2・6XTB10・5XTB3・6XTB7・5XTA4・6S2T5 の行で見た）";

    /// <summary>修正の区切り「翻訳器」で見る行のうち、EF Core が ArrayList を継いだ型のパラメータを断る行の理由</summary>
    private const string TranslatorFixArrayList =
        "EF Core は ArrayList を継いだ型のパラメータに型の対応を付けられず（\"does not have a type mapping assigned\" の InvalidOperationException）断る。黙って違う行を返す形ではない（修正の区切り「翻訳器」の指摘 5XTB2 の行で見た）";

    /// <summary>値オブジェクトに手書きした演算子の割れの理由（派生の <see cref="Known"/> も使う）</summary>
    protected const string ValueObjectHandWrittenOperator =
        TranslatorParityBindingKnownFailures.EfCoreValueObjectHandWrittenOperatorReason
        + "（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreValueObjectHandWrittenOperatorFinding
        + "・Pending・"
        + TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice
        + "）";

    /// <summary>値オブジェクトの型に利用者が書いた等値・Equals・明示の変換を EF Core が見ずに中の値で比べる割れの理由</summary>
    private const string ValueObjectUserCode =
        TranslatorParityBindingKnownFailures.EfCoreValueObjectUserCodeReason
        + "（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreValueObjectUserCodeFinding
        + "・Pending・"
        + TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice
        + "）";

    /// <summary>
    /// 値オブジェクトの型に利用者が書いた大文字小文字を無視する等値（手書きの ==・上書きした型つきの Equals）の行で、DB が文字列を大文字小文字を
    /// 区別して比べる方言でだけ割れる行（<see cref="ComparesTextIgnoringCase"/> が偽の派生だけが数える）
    /// </summary>
    /// <remarks>
    /// EF Core は利用者の比べ方を見ずに中の値の等値を SQL に書き、答えは DB の照合順序で決まる。SQL Server・MySQL の既定の照合順序は大文字小文字を
    /// 無視するので、利用者の比べ方と同じ行を返す。SQLite・PostgreSQL・Oracle は区別するので、大文字だけ違う行を落とす。
    /// </remarks>
    private static readonly IReadOnlyDictionary<
        string,
        string
    > CaseSensitiveValueObjectUserCodeKnown = new[]
    {
        "vo-xy-user-equality-value",
        "vo-xy-user-equality-not-equals-value",
        "vo-xy-user-equality-negated-value",
        "vo-group-user-equals-operator",
        "vo-group-user-equals-object",
        "vo-group-user-equals-method",
        "vo-group-user-equals-list-contains",
        "vo-group-user-equals-hash-set-contains",
    }.ToDictionary(id => id, _ => ValueObjectUserCode, StringComparer.Ordinal);

    /// <summary>
    /// DB の既定の照合順序が文字列を大文字小文字を無視して比べるか（SQL Server・MySQL の派生が真にする。既定は偽）
    /// </summary>
    protected virtual bool ComparesTextIgnoringCase => false;

    /// <summary>値オブジェクトの列と比べる値を EF Core が値オブジェクトの変換に通せずに断る割れの理由</summary>
    private const string ValueObjectRawParameter =
        TranslatorParityBindingKnownFailures.EfCoreValueObjectRawParameterReason
        + "（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreValueObjectRawParameterFinding
        + "・Pending・"
        + TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice
        + "）";

    /// <summary>
    /// 5 方言とも、生成の値オブジェクトの順序の演算子を SQL の比較で書いて割れる述語の表の行（値の束縛の生成の表の規則と同じ写し
    /// <see cref="EfCoreValueObjectOperators.AsSqlComparison"/> で、値オブジェクトのシードへ当てた答えが C# と違う行を選ぶ）。
    /// <see cref="CommonKnown"/>・派生の <see cref="Known"/> と重ねない
    /// </summary>
    private static readonly Lazy<IReadOnlyDictionary<string, string>> ValueObjectOrderingKnown =
        new(() =>
        {
            var seeds = TranslatorParityRuntimeTestsBase.SeedValueObjectProbes().ToList();
            var reason =
                TranslatorParityBindingKnownFailures.EfCoreValueObjectOrderingNullsReason
                + "（指摘 "
                + TranslatorParityBindingKnownFailures.EfCoreValueObjectOrderingNullsFinding
                + "・Pending・"
                + TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice
                + "）";

            return TranslatorParityPredicateRows
                .Table.Where(row =>
                    row.Input is ValueObjectProbePredicate input
                    && EfCoreValueObjectOperators.HasGeneratedOrdering(input.Predicate)
                    && HitsOf(input.Predicate, seeds)
                        != HitsOf(
                            EfCoreValueObjectOperators.AsSqlComparison(input.Predicate),
                            seeds
                        )
                )
                .ToDictionary(row => row.Id, _ => reason, StringComparer.Ordinal);
        });

    /// <summary>述語が当たる値オブジェクトのシードの主キー（昇順・コンマ区切り）</summary>
    private static string HitsOf(LambdaExpression predicate, IReadOnlyList<Vo.ProbeEntity> seeds)
    {
        var compiled = predicate.Compile();

        return string.Join(
            ",",
            seeds
                .Where(seed => (bool)compiled.DynamicInvoke(seed)!)
                .Select(seed => seed.ProbeId.Value)
                .Order()
        );
    }

    /// <summary>
    /// 並びのキーの列の側の符号だけの変換（(uint)・(ulong)）の割れの理由。並びの組み立ては変換を残すが、EF Core 版は 5 方言とも負の値を
    /// 折り返さない変換に書くので、C# が折り返して後ろへ回す負の値の行が前に並ぶ（生成の表の既知の失敗の規則 SignOnlyColumnCast と同じ振る舞い）
    /// </summary>
    protected const string OrderingSignOnlyCast =
        "EF Core 版は並びのキーの列の側の符号だけの変換を負の値を折り返さない変換に書き、C# が折り返して後ろへ回す負の値の行を前に並べる（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreNarrowingColumnCastFinding
        + "・Pending・きっかけ待ち。docs/code-generation-queries.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation に、列は変換せずに値の側を変換する回避を書いた）";

    private const string UserContains =
        "EF Core は、答える Contains が利用者の型（IList の実装・new で隠した Contains・利用者の IList を包む Collection・キーで答える KeyedCollection<int, int>）でも、Contains を呼ばずに要素を列挙して値の IN にする（Contains が既定の等値でなければ、黙って違う行を返す）。QuickER 版は答える型を名指しして断る（EF Core 版だけの空き・QuickER 版を先にする方針のきっかけ待ち。区切り「QuickER 版の翻訳の取り残し」のフェーズ 3 で見つけた）";

    private const string UntranslatableUserContainsMethod =
        "EF Core は ICollection<T> でない利用者の型の自前の Contains を翻訳できずに断る（\"could not be translated\" の InvalidOperationException）。QuickER 版も答える型を名指しして断るので、黙って違う行を返す形ではない（区切り「QuickER 版の翻訳の取り残し」のフェーズ 3 で見た）";

    /// <summary>値オブジェクトの列を、利用者の範囲の型の自前の Contains で比べる行</summary>
    protected const string UserRangeRowId = "vo-name-user-range-contains";

    /// <summary>利用者の範囲の型の自前の Contains を、値オブジェクトの列で値の IN へ書き換える実装先か（PostgreSQL の派生が真にする）</summary>
    protected virtual bool RewritesUserRange => false;

    private string UserRangeReason =>
        RewritesUserRange
            ? "値オブジェクトの列の Contains から NULL を外す PostgreSQL の書き換えが、受け手の型を見ずに利用者の Contains まで値の IN にし、両端の値だけの一致に変える（指摘 7FB8・Pending・区切り D（EF Core のモデル））"
            : UntranslatableUserContainsMethod;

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
            .Concat(ValueObjectOrderingKnown.Value)
            .Concat(ComparesTextIgnoringCase ? None : CaseSensitiveValueObjectUserCodeKnown)
            .Append(new(UserRangeRowId, UserRangeReason))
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

    /// <summary>流す生成物（既定はチェックイン済みのフィクスチャ）</summary>
    protected virtual TranslatorParityEfCoreBinding Binding =>
        TranslatorParityEfCoreBinding.CheckedIn;

    /// <summary>値オブジェクトの列の行を流す生成物（既定はチェックイン済みの値オブジェクトのフィクスチャ）</summary>
    protected virtual TranslatorParityEfCoreBinding ValueObjectBinding =>
        TranslatorParityEfCoreBinding.CheckedInValueObjects;

    /// <summary>スキーマを作り直し、生成の EF Core 版 Repository を登録した DI コンテナを返す</summary>
    protected abstract Task<ServiceProvider> CreateProviderAsync();

    /// <summary>
    /// <see cref="CreateProviderAsync"/> が作り直した同じ DB へ、<see cref="ValueObjectBinding"/> の EF Core 版 Repository を登録した DI コンテナを返す
    /// （スキーマは作り直さない）
    /// </summary>
    protected abstract ServiceProvider CreateValueObjectProvider();

    /// <summary>スキーマを作り直し、行が使う生成物（値オブジェクトの列の行なら <see cref="ValueObjectBinding"/>）の DI コンテナを返す</summary>
    /// <param name="valueObject">値オブジェクトの列の行か</param>
    private async Task<ServiceProvider> CreateProviderAsync(bool valueObject)
    {
        var provider = await CreateProviderAsync();

        if (!valueObject)
        {
            return provider;
        }

        await provider.DisposeAsync();

        return CreateValueObjectProvider();
    }

    /// <summary>行が使う生成物（値オブジェクトの列の行なら <see cref="ValueObjectBinding"/>）</summary>
    /// <param name="valueObject">値オブジェクトの列の行か</param>
    private TranslatorParityEfCoreBinding BindingFor(bool valueObject) =>
        valueObject ? ValueObjectBinding : Binding;

    /// <summary>述語を行が使う生成物のエンティティへ付け替える（値オブジェクトの列の行は式の中の型・捕捉した値ごと写す）</summary>
    /// <param name="source">述語の表・値の束縛の生成の表の述語</param>
    /// <param name="valueObject">値オブジェクトの列の行か</param>
    /// <param name="entityName">生成物のエンティティの型名</param>
    private (LambdaExpression? Lambda, string? Problem) RetargetRow(
        LambdaExpression source,
        bool valueObject,
        string entityName
    ) =>
        valueObject
            ? TranslatorParityValueObjectRetarget.Retarget(source, ValueObjectBinding)
            : Retarget(source, Binding.Type(entityName));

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
        Known.Keys.Intersect(ValueObjectOrderingKnown.Value.Keys).Should().BeEmpty();
        CommonKnown.Keys.Intersect(ValueObjectOrderingKnown.Value.Keys).Should().BeEmpty();
        AllKnown.Keys.Concat(NotApplicable.Keys).Where(id => !ids.Contains(id)).Should().BeEmpty();
        AllKnown.Keys.Intersect(NotApplicable.Keys).Should().BeEmpty();
        KnownParameterRefusals.Keys.Where(id => !AllKnown.ContainsKey(id)).Should().BeEmpty();
        CommonParameterRefusals.Keys.Where(id => !CommonKnown.ContainsKey(id)).Should().BeEmpty();
        KnownRefusalsOnly.Where(id => !AllKnown.ContainsKey(id)).Should().BeEmpty();
        CommonRefusalsOnly.Where(id => !CommonKnown.ContainsKey(id)).Should().BeEmpty();
    }

    /// <summary>
    /// <see cref="Known"/> のうち、割れ方を断ること（翻訳の失敗・DB の例外・<see cref="KnownParameterRefusals"/> に載せた型の例外）に限る行
    /// （既定は無し。載せた行が例外にならずに答えを返したら、C# と割れていても赤）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 理由がプロバイダの断りを言い切る行に載せる。ほかの Known の行は割れ方を問わないので、断るはずの式を生成の書き換えが別の式に変えて
    /// 黙って違う答えを返しても、同じ割れとして通ってしまう。
    /// </para>
    /// </remarks>
    protected virtual IReadOnlySet<string> KnownRefusalsOnly { get; } =
        new HashSet<string>(StringComparer.Ordinal);

    /// <summary>5 方言に共通の、割れ方を断ることに限る <see cref="CommonKnown"/> の行（理由が翻訳の失敗だけを言う行）</summary>
    /// <remarks>
    /// <para>
    /// 理由が <see cref="UntranslatableContains"/>・<see cref="UntranslatableArrayList"/>・<see cref="UntranslatableIgnoreCaseEquals"/>・
    /// <see cref="UntranslatableUserContainsMethod"/>・<see cref="SpanContainsWithComparer"/>・<see cref="ValueObjectRawParameter"/>・
    /// <see cref="TranslatorFixUntranslatable"/>・<see cref="TranslatorFixArrayList"/> の行を、理由から機械的に選ぶ。比較器を見ずに IN にする
    /// こともある <see cref="ComparerSet"/> と、黙って違う答えを返す理由の行は選ばない。
    /// </para>
    /// <para>
    /// 利用者の型の自前の Contains と比べる int の列（<c>user-decimal-tolerance-contains-int-column</c>）は、5 方言とも EF Core が LINQ の式を
    /// 翻訳できずに断る。SQLite の整数と decimal の等値の書き換えが、この Contains を値の IN に変えると、利用者の Contains の ±0.5 の幅を落とした
    /// 答えを黙って返す（書き換えは IN に訳される受け手だけに掛ける）。
    /// </para>
    /// </remarks>
    private static readonly IReadOnlySet<string> CommonRefusalsOnly = CommonKnown
        .Where(pair =>
            pair.Value
                is UntranslatableContains
                    or UntranslatableArrayList
                    or UntranslatableIgnoreCaseEquals
                    or UntranslatableUserContainsMethod
                    or SpanContainsWithComparer
                    or ValueObjectRawParameter
                    or TranslatorFixUntranslatable
                    or TranslatorFixArrayList
                    or CultureComparisonRefused
        )
        .Select(pair => pair.Key)
        .ToHashSet(StringComparer.Ordinal);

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
    /// 値の並びを AsQueryable に渡そうとして <see cref="ArgumentException"/> で断り、値オブジェクトの列と比べる値オブジェクトでない値は、EF Core がパラメータを列の値の変換に通そうとして <see cref="InvalidCastException"/> で断る（<see cref="ValueObjectRawParameter"/>）
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Type> CommonParameterRefusals =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["contains-receiver-keyed-collection"] = typeof(ArgumentException),
            ["vo-ratio-user-ordered-raw-less"] = typeof(InvalidCastException),
            ["vo-ratio-user-ordered-raw-greater"] = typeof(InvalidCastException),
            ["vo-ratio-user-ordered-raw-less-negated"] = typeof(InvalidCastException),
            ["vo-ratio-user-ordered-raw-greater-negated"] = typeof(InvalidCastException),
            ["vo-boxed-list-contains-generated-other-type"] = typeof(InvalidCastException),
        };

    /// <summary>流せないと宣言した行が、生成物へ付け替えられない行とちょうど同じことを表明する</summary>
    [Fact(
        DisplayName = "[翻訳パリティ/EF Core] 流せないと宣言した行は、生成物へ付け替えられない行とちょうど同じ"
    )]
    public void NotApplicable_IsExactlyTheRowsThatCannotBeRetargeted()
    {
        var unretargetable = TranslatorParityPredicateRows
            .Table.Where(row =>
                RetargetRow(
                    Input(row.Id).Predicate,
                    row.Input is ValueObjectProbePredicate,
                    Input(row.Id).Entity
                ).Problem
                    is not null
            )
            .Select(row => row.Id);

        unretargetable.Should().BeEquivalentTo(NotApplicable.Keys);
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
        if (NotApplicable.TryGetValue(id, out var notApplicable))
        {
            // 流せないことは NotApplicable_IsExactlyTheRowsThatCannotBeRetargeted が表明する
            TestContext.Current.TestOutputHelper?.WriteLine($"行 {id} は流せない: {notApplicable}");

            return;
        }

        await using var provider = await CreateProviderAsync(
            TranslatorParityPredicateRows.Table[id].Input is ValueObjectProbePredicate
        );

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
            // カルチャの比べ方の断りは、その理由の行でだけ起き、その理由の行では必ずそれで断る（プロバイダの翻訳の失敗と取り違えない）
            (
                exception is InvalidOperationException
                && exception.Message.Contains(
                    CultureComparisonRefusalMessage,
                    StringComparison.Ordinal
                )
            )
                .Should()
                .Be(
                    AllKnown[id] == CultureComparisonRefused,
                    "行 {0} の断り（{1}）は、生成の実行器のカルチャの比べ方の断りかが宣言の理由と合うべき",
                    id,
                    exception.Message
                );

            // 宣言した行が DB の例外か翻訳の失敗で割れた。ドライバがパラメータの値を断る例外（OverflowException・ArgumentException）は
            // KnownParameterRefusals に載せた行の、載せた型だけ（ほかの Known の行の桁あふれや引数の誤りを黙って通さない）。C# は例外にしない
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"行 {id} は宣言どおり割れた: {exception.Message}"
            );

            return;
        }

        // 断って割れると宣言した行は、例外にならずに答えを返したら（C# と割れていても）赤
        if (
            KnownRefusalsOnly.Contains(id)
            || CommonRefusalsOnly.Contains(id)
            || (id == UserRangeRowId && !RewritesUserRange)
        )
        {
            Assert.Fail(
                $"行 {id} は断って割れると宣言している（{AllKnown[id]}）のに、例外にならずに答えを返した（実際 [{string.Join(", ", actual)}]・C# [{string.Join(", ", expected)}]）"
            );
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
    private RuntimeTarget BindingTarget => TargetOf(GetType());

    /// <summary>派生の型が担う実装先（属性 <see cref="RuntimeCellAttribute"/> の述語の一致の実装先）</summary>
    /// <param name="testClass">派生の型</param>
    private static RuntimeTarget TargetOf(Type testClass) =>
        testClass
            .GetCustomAttributes<RuntimeCellAttribute>(inherit: false)
            .Single(cell => cell.Feature == RuntimeFeatures.TranslatorParity)
            .Target;

    /// <summary>
    /// 派生の値の束縛の Theory が流す行（派生が担う実装先で <see cref="TranslatorParityBindingRows.RunsOn"/> が真の行。派生は
    /// <c>BindingIds</c> をこの関数で返す）
    /// </summary>
    /// <typeparam name="TSelf">派生の型</typeparam>
    protected static TheoryData<string> BindingIdsOf<TSelf>()
        where TSelf : TranslatorParityEfCoreRuntimeTestsBase =>
        TranslatorParityBindingRows.IdsFor(TargetOf(typeof(TSelf)));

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
    [MemberData("BindingIds")]
    public async Task Binding_MatchesCSharp(string id)
    {
        await using var provider = await CreateProviderAsync(IsValueObjectBindingRow(id));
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
            await using var provider = await CreateProviderAsync(IsValueObjectBindingRow(id));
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

    /// <summary>値の束縛の生成の表の行が値オブジェクトの列の行か（列の形 <c>value-object</c>）</summary>
    /// <param name="id">行の Id</param>
    private static bool IsValueObjectBindingRow(string id) =>
        TranslatorParityBindingRows.Rows[id].Input.Entity == BindingEntity.ValueObjectProbe;

    /// <summary>値の束縛の生成の表の 1 行のシードを写して入れ、経路を流して C# の評価と比べた結果を返す</summary>
    private async Task<BindingRunOutcome> RunBindingRowAsync(ServiceProvider provider, string id)
    {
        var row = TranslatorParityBindingRows.Rows[id].Input;
        var (entityName, repositoryName, seeds, setColumn) = row.Entity switch
        {
            BindingEntity.Probe or BindingEntity.ValueObjectProbe => (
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
        var valueObject = row.Entity == BindingEntity.ValueObjectProbe;
        var binding = BindingFor(valueObject);
        var entityType = binding.Type(entityName);
        var (predicate, problem) = RetargetRow(row.Predicate, valueObject, entityName);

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

        var repository = provider.GetRequiredService(binding.Type(repositoryName));

        foreach (var seed in seeds)
        {
            await TranslatorParityEfCoreBinding.InsertAsync(repository, Copy(seed, entityType), Ct);
        }

        var stored = await TranslatorParityEfCoreBinding.QueryAsync(repository, null, Ct);
        var compiled = TranslatorParityBindingRows.ForCSharp(predicate).Compile();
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
                        $"rows={await binding.ExecuteUpdateAsync(provider, entityType, predicate, setColumn, Ct)}",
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
        var valueObject =
            TranslatorParityPredicateRows.Table[id].Input is ValueObjectProbePredicate;
        var binding = BindingFor(valueObject);
        var entityType = binding.Type(entityName);
        var (predicate, problem) = RetargetRow(source, valueObject, entityName);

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

        var repository = provider.GetRequiredService(binding.Type(repositoryName));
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

        // 答えの変わらない形で包んでも、包む前と同じ行を返す（C# と割れる行も）
        foreach (var (wrap, wrapped) in ConditionRewriteWraps.Of(predicate))
        {
            (await TranslatorParityEfCoreBinding.QueryAsync(repository, wrapped, Ct))
                .Select(KeyOf)
                .Should()
                .BeEquivalentTo(actual, "行 {0} を {1} で包んでも同じ行を返すべき", id, wrap);
        }

        return (expected, actual, predicate);
    }

    /// <summary>行のキー（probes は probe_id・ほかは id。値オブジェクトのキーは中の値）</summary>
    private static long KeyOf(object entity)
    {
        var key = (
            entity.GetType().GetProperty("ProbeId") ?? entity.GetType().GetProperty("Id")
        )!.GetValue(entity);

        return Convert.ToInt64(
            TranslatorParityValueObjectRetarget.TryUnderlying(key, out var underlying)
                ? underlying
                : key,
            System.Globalization.CultureInfo.InvariantCulture
        );
    }

    /// <summary>翻訳器の一致のフィクスチャのエンティティを、同じ名前の列のプロパティへ写して生成物のエンティティにする</summary>
    /// <remarks>
    /// <para>生成物に無い列（方言切替が写せず外した列）は写さない。その列を参照する行は流さない（<see cref="NotApplicable"/>）。</para>
    /// <para>値オブジェクトの列へは、<see cref="SeedValue"/> で直した値を値オブジェクトの <c>Create</c> で包んで入れる（null は null）。</para>
    /// </remarks>
    private object Copy(object source, Type targetType)
    {
        var target = Activator.CreateInstance(targetType)!;

        foreach (var property in ColumnProperties(source.GetType()))
        {
            if (targetType.GetProperty(property.Name) is { } destination)
            {
                var value = SeedValue(destination, property.GetValue(source));
                destination.SetValue(
                    target,
                    TranslatorParityValueObjectRetarget.IsValueObject(destination.PropertyType)
                        ? TranslatorParityValueObjectRetarget.Create(
                            destination.PropertyType,
                            value
                        )
                        : value
                );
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
