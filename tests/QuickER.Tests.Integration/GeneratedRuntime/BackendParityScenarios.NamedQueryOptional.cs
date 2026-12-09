using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 省略できるパラメータ（<c>QueryParameter.OmitWhen</c>）を持つ名前付きクエリのシナリオ。リモート面の名前付きクエリで組むので
/// 5 つの実装先（直結の 3 つとリモートの 2 つ）で流れる
/// </summary>
/// <remarks>
/// <para>
/// 形：全部の値・全部 null・1 つだけ値（値型・列の型のリスト・文字列）・印の無い項が残ること・空文字列（null・空なら外す＝外れる）・
/// 空白（空でないので外れない）・空のリスト（null なら外す＝外れずに 0 件）・リモートで引数を省いた本文（null と同じ）。
/// クエリは Include（顧客の親参照）と並び順・ページングを持つので、印のあるクエリの組み立て（印の無い項の Where → 印の項の if →
/// Include と並びとページングの鎖）を 5 つの実装先で通る。
/// </para>
/// <para>
/// OR 群の選択肢に印を持つクエリ <c>ListAnyOf</c> は、違うパラメータの群（全部残る・一部が残る・空文字列で全部外れる・
/// 空のリストの選択肢が残る）と同じパラメータの群（値があれば群ごと残る）を、印の無い項と組んで流す（違うパラメータの群は
/// 選択肢を溜めて 1 つの <c>Where</c> で足す形を通る）。
/// </para>
/// <para>
/// リモートの実装先 Remote は通信を説明書と照らすので、null の引数と省いた引数の本文が説明書のスキーマに合うことも確かめる。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    private const string OptionalOrder10 =
        $"orders/10 customer=1 amount=100 memo='first' at=null paid=False parent=[{NamedAlice} back=0]";
    private const string OptionalOrder11 =
        $"orders/11 customer=1 amount=50 memo=null at=null paid=False parent=[{NamedAlice} back=0]";
    private const string OptionalOrder12 =
        $"orders/12 customer=2 amount=30 memo=null at=null paid=False parent=[{NamedBob} back=0]";

    private static IEnumerable<ParityScenario> NamedQueryOptionalScenarios()
    {
        // null の引数はその項を外す。印の無い項（minId）はいつも残る
        yield return new(
            "named-query-optional-null-omits-terms",
            Basic,
            [
                new NamedQueryOptionalOp(0, [1], 60m, "first"),
                ParityExpect.Outcome("named-optional-all-values", $"rows=[{OptionalOrder10}]"),
                new NamedQueryOptionalOp(0, null, null, null),
                ParityExpect.Outcome(
                    "named-optional-all-null",
                    $"rows=[{OptionalOrder10} | {OptionalOrder11} | {OptionalOrder12}]"
                ),
                new NamedQueryOptionalOp(0, null, 40m, null),
                ParityExpect.Outcome(
                    "named-optional-value-type-only",
                    $"rows=[{OptionalOrder10} | {OptionalOrder11}]"
                ),
                new NamedQueryOptionalOp(0, [2], null, null),
                ParityExpect.Outcome("named-optional-list-only", $"rows=[{OptionalOrder12}]"),
                new NamedQueryOptionalOp(0, null, null, "first"),
                ParityExpect.Outcome("named-optional-string-only", $"rows=[{OptionalOrder10}]"),
                new NamedQueryOptionalOp(11, null, null, null),
                ParityExpect.Outcome(
                    "named-optional-fixed-term-stays",
                    $"rows=[{OptionalOrder11} | {OptionalOrder12}]"
                ),
            ]
        );

        // 空の値：空文字列は null・空なら外すので外れる。空白は空でない。空のリストは null なら外すでは外れない
        yield return new(
            "named-query-optional-empty-values",
            Basic,
            [
                new NamedQueryOptionalOp(0, null, null, ""),
                ParityExpect.Outcome(
                    "named-optional-empty-string-omitted",
                    $"rows=[{OptionalOrder10} | {OptionalOrder11} | {OptionalOrder12}]"
                ),
                new NamedQueryOptionalOp(0, null, null, " "),
                ParityExpect.Outcome("named-optional-blank-string-kept", "rows=[]"),
                new NamedQueryOptionalOp(0, [], null, null),
                ParityExpect.Outcome("named-optional-empty-list-kept", "rows=[]"),
            ]
        );

        // リモートで null の引数のプロパティを本文から省いても、null を送ったときと同じに読む
        yield return new(
            "named-query-optional-omitted-arguments",
            Basic,
            [
                new NamedQueryOptionalOp(0, null, null, null, OmitNullsOnWire: true),
                ParityExpect.Outcome(
                    "named-optional-omitted-all",
                    $"rows=[{OptionalOrder10} | {OptionalOrder11} | {OptionalOrder12}]"
                ),
                new NamedQueryOptionalOp(0, [1], null, null, OmitNullsOnWire: true),
                ParityExpect.Outcome(
                    "named-optional-omitted-but-list",
                    $"rows=[{OptionalOrder10} | {OptionalOrder11}]"
                ),
            ]
        );

        // OR 群の選択肢：外れた選択肢だけを外し、全部外れたら項ごと外す。空のリストは外さずに偽の選択肢として残る。
        // 同じパラメータの群（pick）は値があれば群ごと残り、null なら群ごと外れる
        yield return new(
            "named-query-optional-or-group",
            Basic,
            [
                new NamedQueryAnyOfOp(0, null, null, null, null),
                ParityExpect.Outcome(
                    "named-anyof-all-null",
                    $"rows=[{AnyOfOrder10} | {AnyOfOrder11} | {AnyOfOrder12}]"
                ),
                new NamedQueryAnyOfOp(0, [2], 90m, null, null),
                ParityExpect.Outcome(
                    "named-anyof-some-alternatives",
                    $"rows=[{AnyOfOrder10} | {AnyOfOrder12}]"
                ),
                new NamedQueryAnyOfOp(0, null, null, "", null),
                ParityExpect.Outcome(
                    "named-anyof-empty-string-drops-group",
                    $"rows=[{AnyOfOrder10} | {AnyOfOrder11} | {AnyOfOrder12}]"
                ),
                new NamedQueryAnyOfOp(0, null, null, "first", null),
                ParityExpect.Outcome(
                    "named-anyof-string-alternative-only",
                    $"rows=[{AnyOfOrder10}]"
                ),
                new NamedQueryAnyOfOp(0, [], null, null, null),
                ParityExpect.Outcome("named-anyof-empty-list-kept", "rows=[]"),
                new NamedQueryAnyOfOp(0, [], 40m, null, null),
                ParityExpect.Outcome(
                    "named-anyof-empty-list-or-value",
                    $"rows=[{AnyOfOrder10} | {AnyOfOrder11}]"
                ),
                new NamedQueryAnyOfOp(0, null, null, null, 2),
                ParityExpect.Outcome("named-anyof-same-parameter-group", $"rows=[{AnyOfOrder12}]"),
                new NamedQueryAnyOfOp(11, [1], null, null, 1),
                ParityExpect.Outcome(
                    "named-anyof-both-groups-and-fixed-term",
                    $"rows=[{AnyOfOrder11}]"
                ),
            ]
        );

        // リモートで OR 群の選択肢の引数を本文から省いても、null を送ったときと同じに読む
        yield return new(
            "named-query-optional-or-group-omitted-arguments",
            Basic,
            [
                new NamedQueryAnyOfOp(0, null, null, null, null, OmitNullsOnWire: true),
                ParityExpect.Outcome(
                    "named-anyof-omitted-all",
                    $"rows=[{AnyOfOrder10} | {AnyOfOrder11} | {AnyOfOrder12}]"
                ),
                new NamedQueryAnyOfOp(0, null, 30m, null, 12, OmitNullsOnWire: true),
                ParityExpect.Outcome(
                    "named-anyof-omitted-but-amount-and-pick",
                    $"rows=[{AnyOfOrder12}]"
                ),
            ]
        );
    }

    private const string AnyOfOrder10 =
        "orders/10 customer=1 amount=100 memo='first' at=null paid=False";
    private const string AnyOfOrder11 =
        "orders/11 customer=1 amount=50 memo=null at=null paid=False";
    private const string AnyOfOrder12 =
        "orders/12 customer=2 amount=30 memo=null at=null paid=False";
}
