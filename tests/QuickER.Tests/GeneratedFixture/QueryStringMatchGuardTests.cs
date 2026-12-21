using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using AwesomeAssertions;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport.Engines;
using Xunit;
using Guard = QuickER.Tests.GeneratedTranslatorParityFixture.QueryStringMatchGuard;
using QueryFixtureConnectionFactory = QuickER.Tests.GeneratedQueryFixture.SqlConnectionFactory;
using QueryFixtureMemoValue = QuickER.Tests.GeneratedQueryFixture.MemoValue;
using QueryFixtureOrderEntity = QuickER.Tests.GeneratedQueryFixture.OrderEntity;
using QueryFixtureOrderRepository = QuickER.Tests.GeneratedQueryFixture.OrderRepository;
using SqliteParam = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.SqlQueryParameter;
using SqliteTranslator = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.SqlExpressionTranslator;
using SqlServerParam = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.SqlQueryParameter;
using SqlServerTranslator = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.SqlExpressionTranslator;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 文字列一致のガードの表（単体の表の台帳の <c>table:StringMatchGuard</c>）：生成ランタイムの共有ガード <c>QueryStringMatchGuard</c>
/// （<c>SqlQuery.Where</c> から呼ばれる）が、C# が評価する位置の null のパターンだけを断ることを、C# の答えと突き合わせて固定する
/// </summary>
/// <remarks>
/// <para>
/// 判定役は期待を書かない。行の述語を C# でコンパイルし、パターンが null の列と null でない列のサンプルの行に当てて投げるかを見て、
/// その答えとガードの入口が同期で投げるかが一致することを確かめる。ガードが投げるときは、C# と同じ引数名の
/// <see cref="ArgumentNullException"/> であることも見る。C# が <see cref="ArgumentNullException"/> 以外を投げる行は行の誤りとして赤にする。
/// </para>
/// <para>
/// 入口は 3 つ。ガードそのもの（<c>TranslatorParityFixture</c> の <c>QueryStringMatchGuard.Validate</c>）、ガードの後に両方言の QuickER 版の
/// 翻訳器（ガードの範囲の外の 2 引数の多重定義の行。投げるのが翻訳器なら、行が断りの文の断片を名乗る）、DSL の名前付きクエリの生成メソッド
/// （<c>QueryFixture</c> の <c>SearchMemoAsync</c>。Task を返す前に <c>Where</c> で同期的に投げる）。
/// </para>
/// <para>
/// 述語の表（Integration の <c>table:TranslatorParityPredicates</c> の札 <c>m6-string-match-guard</c> の行）は C# が投げない形の行集合を
/// 実装先ごとに比べ、C# の例外を比べない。この表は C# 自身が投げる形（短絡の無い形・確かめを右に置いた形・左が列を読む形・C# が評価する
/// 枝の null）を持ち、ガードが右の項・枝を見なくなる変異もここで赤になる。
/// </para>
/// </remarks>
public sealed class QueryStringMatchGuardTests
{
    /// <summary>接続は張られない前提のダミー接続文字列（Where は同期で投げるので実 DB は要らない）</summary>
    private const string DummySqliteConnectionString = "Data Source=:memory:";

    /// <summary>2 引数の多重定義を QuickER 版の翻訳器が断る文の断片</summary>
    private const string UntranslatableFragment = "This expression cannot be translated to SQL";

    /// <summary>表の行</summary>
    internal static ScenarioTable<StringMatchGuardCase> Table { get; } =
        new(EngineIds.GeneratedRuntime, Rows());

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => Table.Ids();

    private static IReadOnlyList<ScenarioRow<StringMatchGuardCase>> Rows()
    {
        string? missing = null;
        var name = "b";

        // 内容は同じで別のインスタンス（string と object の == は参照で比べる）
        var text = "b";
        object boxed = new string('b', 1);

#pragma warning disable CS0252, CS0253 // 参照の比較は行の意図（C# の答えと突き合わせる）
        return
        [
            // ---- 短絡で評価されない右の項（C# は投げない）----
            Guarded(
                "contains-or-null-left-null",
                "null なら絞らない書き方（missing == null || Contains(missing)）は、左で決まるので右の null のパターンを評価しない",
                x => missing == null || (x.Name != null && x.Name.Contains(missing))
            ),
            Guarded(
                "starts-with-or-null-left-null",
                "null なら絞らない書き方の右の StartsWith は評価しない",
                x => missing == null || (x.Name != null && x.Name.StartsWith(missing))
            ),
            Guarded(
                "contains-or-null-left-value",
                "null なら絞らない書き方の値が null でないときは、右の Contains を評価しても投げない",
                x => name == null || (x.Name != null && x.Name.Contains(name))
            ),
            Guarded(
                "contains-and-not-null-null",
                "null でないときだけ絞る書き方（missing != null && Contains(missing)）は、左で決まるので右を評価しない",
                x => missing != null && (x.Name != null && x.Name.Contains(missing))
            ),
            Guarded(
                "contains-is-null-or-empty-null",
                "IsNullOrEmpty で絞らない書き方（IsNullOrEmpty(missing) || Contains(missing)）は、左で決まるので右を評価しない",
                x => string.IsNullOrEmpty(missing) || (x.Name != null && x.Name.Contains(missing))
            ),
            Guarded(
                "contains-left-associative-or-null",
                "括弧の無い左結合の OR（missing == null || Name == null || Contains(missing)）は、最初の項で決まるので最後の項を評価しない",
                x => missing == null || x.Name == null || x.Name.Contains(missing)
            ),
            Guarded(
                "contains-left-associative-and-null",
                "括弧の無い左結合の AND（missing != null && Name != null && Contains(missing)）は、最初の項で決まるので最後の項を評価しない",
                x => missing != null && x.Name != null && x.Name.Contains(missing)
            ),
            Guarded(
                "contains-negated-and-null",
                "否定した AND の左（!(missing != null && Name != null) || Contains(missing)）は、否定の中が最初の項で決まるので右を評価しない",
                x => !(missing != null && x.Name != null) || x.Name.Contains(missing)
            ),
            // ---- C# が評価する null のパターン（C# は投げる）----
            Guarded(
                "contains-or-not-null-left-null",
                "左が畳めても結果を決めない OR（missing != null || Contains(missing)）は、C# が右を評価するので投げる",
                x => missing != null || (x.Name != null && x.Name.Contains(missing!))
            ),
            Guarded(
                "contains-and-null-left-null",
                "左が畳めても結果を決めない AND（missing == null && (Name != null && Contains(missing))）は、C# が右を評価するので投げる",
                x => missing == null && (x.Name != null && x.Name.Contains(missing!))
            ),
            Guarded(
                "contains-no-short-circuit-null",
                "短絡の無い形（Name != null && Contains(missing)）は投げる",
                x => x.Name != null && x.Name.Contains(missing!)
            ),
            Guarded(
                "starts-with-no-short-circuit-null",
                "短絡の無い StartsWith は投げる",
                x => x.Name != null && x.Name.StartsWith(missing!)
            ),
            Guarded(
                "ends-with-no-short-circuit-null",
                "短絡の無い EndsWith は投げる",
                x => x.Name != null && x.Name.EndsWith(missing!)
            ),
            Guarded(
                "contains-left-reads-column-null",
                "左が列を読む OR（Name == null || Contains(missing)）は、列が null でない行で C# が右を評価するので投げる",
                x => x.Name == null || x.Name.Contains(missing!)
            ),
            Guarded(
                "contains-or-null-right-null",
                "null の確かめを右に置いた形（Contains(missing) || missing == null）は、C# が左を先に評価するので投げる",
                x => (x.Name != null && x.Name.Contains(missing!)) || missing == null
            ),
            // ---- 右の項で決まる短絡（C# は左を評価する）----
            Guarded(
                "contains-column-left-associative-and-null",
                "列を読む項を先に置いた左結合の AND（Name != null && missing != null && Contains(missing)）は、2 つめの項が偽に決まるので最後の項を評価しない",
                x => x.Name != null && missing != null && x.Name.Contains(missing)
            ),
            Guarded(
                "contains-column-left-associative-or-null",
                "列を読む項を先に置いた左結合の OR（Name == null || missing == null || Contains(missing)）は、2 つめの項が真に決まるので最後の項を評価しない",
                x => x.Name == null || missing == null || x.Name.Contains(missing)
            ),
            Guarded(
                "contains-right-folds-left-still-evaluated-null",
                "右の項で真に決まる OR を左に置いた AND（((Name != null && Contains(missing)) || missing == null) && Name != null）は、"
                    + "C# が左の OR の Contains を先に評価するので投げる",
                x =>
                    ((x.Name != null && x.Name.Contains(missing!)) || missing == null)
                    && x.Name != null
            ),
            // ---- 値だけの等値（C# の参照の比較）----
            Guarded(
                "contains-or-boxed-string-other-instance-null",
                "string と object の == は参照の比較なので、内容の同じ別のインスタンスとの OR（text == boxed || Contains(missing)）は"
                    + "左が偽に決まり、C# が右を評価するので投げる",
                x => text == boxed || (x.Name != null && x.Name.Contains(missing!))
            ),
            // ---- 条件演算子の枝 ----
            Guarded(
                "contains-conditional-false-branch-null",
                "test が列を読まずに真に決まる条件演算子（missing == null ? true : Contains(missing)）は、評価しない偽の枝を見ない",
                x => missing == null ? true : x.Name != null && x.Name.Contains(missing)
            ),
            Guarded(
                "contains-conditional-true-branch-null",
                "test が列を読まずに偽に決まる条件演算子（missing != null ? Contains(missing) : true）は、評価しない真の枝を見ない",
                x => missing != null ? x.Name != null && x.Name.Contains(missing) : true
            ),
            Guarded(
                "contains-conditional-taken-branch-null",
                "test が列を読まずに真に決まり、選ぶ枝に null のパターンがある条件演算子（missing == null ? Contains(missing) : true）は投げる",
                x => missing == null ? x.Name != null && x.Name.Contains(missing!) : true
            ),
            Guarded(
                "contains-conditional-column-test-null",
                "test が列を読む条件演算子（Name == null ? true : Contains(missing)）は、列が null でない行で C# が偽の枝を評価するので投げる",
                x => x.Name == null ? true : x.Name.Contains(missing!)
            ),
            Guarded(
                "contains-conditional-right-folds-test-still-evaluated-null",
                "右の項で真に決まる OR を test に置いた条件演算子（((Name != null && Contains(missing)) || missing == null) ? true : false）は、"
                    + "C# が test の Contains を先に評価するので投げる",
                x =>
                    ((x.Name != null && x.Name.Contains(missing!)) || missing == null)
                        ? x.Name != null
                        : false
            ),
            // ---- ガードの範囲の外の 2 引数の多重定義 ----
            Translated(
                "contains-ordinal-no-short-circuit-null",
                "StringComparison を渡す Contains の null のパターンは、C# と同じく投げる。ガードは見ず、両方言の QuickER 版の翻訳器が"
                    + "式を名指しで断る（docs/code-generation-queries.md「Queries (expression tree → SQL)」の Supported の一覧に無い形）",
                x => x.Name != null && x.Name.Contains(missing!, StringComparison.Ordinal),
                UntranslatableFragment
            ),
            Translated(
                "contains-ordinal-or-null-left-null",
                "StringComparison を渡す Contains の null なら絞らない書き方は、C# と同じく投げない（翻訳器も左で畳み、右を翻訳しない）",
                x =>
                    missing == null
                    || (x.Name != null && x.Name.Contains(missing, StringComparison.Ordinal)),
                null
            ),
            // ---- DSL の名前付きクエリの生成メソッド ----
            new(
                "dsl-contains-param-null",
                null,
                "DSL の CONTAINS(@param) の生成メソッド（SearchMemoAsync）は、Task を返す前に Where で同期的に投げる",
                new StringMatchGuardCase(
                    "DSL の生成メソッド",
                    () =>
                        CSharpException<QueryFixtureOrderEntity>(
                            e => e.Memo != null && e.Memo.Contains(missing!),
                            () =>
                                [
                                    new QueryFixtureOrderEntity { Memo = null },
                                    new QueryFixtureOrderEntity
                                    {
                                        Memo = QueryFixtureMemoValue.Create("abc"),
                                    },
                                ]
                        ),
                    () =>
                        Capture(() =>
                            new QueryFixtureOrderRepository(
                                new QueryFixtureConnectionFactory(DummySqliteConnectionString)
                            ).SearchMemoAsync(missing!)
                        ),
                    null
                )
            )
            {
                Tag = RowTag.Ledger("m6-string-match-guard"),
            },
        ];
#pragma warning restore CS0252, CS0253
    }

    [Theory(
        DisplayName = "文字列一致のガードの表：C# が評価する位置の null のパターンだけを、C# と同じ引数名で断る"
    )]
    [MemberData(nameof(Ids))]
    public void Guard_ThrowsExactlyWhereCSharpThrows(string id)
    {
        var row = Table[id].Input;
        var expected = row.CSharp();
        var actual = row.Pipeline();

        expected
            ?.Should()
            .BeOfType<ArgumentNullException>(
                $"{id}：C# が投げるのは null のパターンの ArgumentNullException だけのはず（行の誤り）"
            );

        (actual is not null)
            .Should()
            .Be(
                expected is not null,
                $"{id}：入口（{row.Entry}）が投げるかは C# と同じ（C# の答え：{Describe(expected)}・入口の答え：{Describe(actual)}）"
            );

        if (actual is ArgumentNullException guard)
        {
            row.BeyondGuard.Should().BeNull($"{id}：ガードが投げた（{Describe(actual)}）");
            guard
                .ParamName.Should()
                .Be(((ArgumentNullException)expected!).ParamName, $"{id}：引数名は C# と同じ");
        }
        else if (actual is not null)
        {
            row.BeyondGuard.Should()
                .NotBeNull(
                    $"{id}：ガードの外が投げた（{Describe(actual)}）のに、行が断る所を名乗っていない"
                );
            actual.Message.Should().Contain(row.BeyondGuard!, id);
        }
    }

    /// <summary>ガードの入口で確かめる行を作る</summary>
    private static ScenarioRow<StringMatchGuardCase> Guarded(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate
    ) =>
        new(
            "string-match-guard-" + id,
            null,
            description,
            new StringMatchGuardCase(
                "ガード",
                () => CSharpException(predicate, ProbeSamples),
                () => Capture(() => Guard.Validate(predicate.Body)),
                null
            )
        )
        {
            Tag = RowTag.Ledger("m6-string-match-guard"),
        };

    /// <summary>ガードの後に両方言の翻訳器を通す行を作る</summary>
    private static ScenarioRow<StringMatchGuardCase> Translated(
        string id,
        string description,
        Expression<Func<ProbeEntity, bool>> predicate,
        string? beyondGuard
    ) =>
        new(
            "string-match-guard-" + id,
            null,
            description,
            new StringMatchGuardCase(
                "ガードと両方言の翻訳器",
                () => CSharpException(predicate, ProbeSamples),
                () => GuardThenTranslators(predicate.Body),
                beyondGuard
            )
        )
        {
            Tag = RowTag.Ledger("m6-string-match-guard"),
        };

    /// <summary>名前が null の行と null でない行（C# の評価に当てるサンプル）</summary>
    private static IReadOnlyList<ProbeEntity> ProbeSamples() =>
        [new ProbeEntity { Name = null }, new ProbeEntity { Name = "abc" }];

    /// <summary>述語をコンパイルしてサンプルの行に順に当て、最初に投げた例外（投げなければ null）</summary>
    private static Exception? CSharpException<T>(
        Expression<Func<T, bool>> predicate,
        Func<IReadOnlyList<T>> samples
    )
    {
        var compiled = predicate.Compile();

        foreach (var sample in samples())
        {
            if (Capture(() => compiled(sample)) is { } thrown)
            {
                return thrown;
            }
        }

        return null;
    }

    /// <summary>ガードの後に両方言の翻訳器で条件を作り、最初に投げた例外（両方言の答えは同じ型）</summary>
    private static Exception? GuardThenTranslators(Expression body)
    {
        if (Capture(() => Guard.Validate(body)) is { } guard)
        {
            return guard;
        }

        var sqlServer = Capture(() =>
            SqlServerTranslator.ToCondition(body, new List<SqlServerParam>())
        );
        var sqlite = Capture(() => SqliteTranslator.ToCondition(body, new List<SqliteParam>()));
        (sqlite?.GetType()).Should().Be(sqlServer?.GetType(), "両方言の翻訳器は同じ答えを返す");
        return sqlServer;
    }

    /// <summary>同期で投げた例外（投げなければ null）</summary>
    private static Exception? Capture(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <summary>例外の型と文（null は「投げない」）</summary>
    private static string Describe(Exception? exception) =>
        exception is null ? "投げない" : $"{exception.GetType().Name}: {exception.Message}";
}

/// <summary>文字列一致のガードの表の 1 行の入力</summary>
/// <param name="Entry">入口の名前（失敗の文に出す）</param>
/// <param name="CSharp">C# の答え（述語を C# で評価して投げた例外）</param>
/// <param name="Pipeline">入口の答え（入口が同期で投げた例外）</param>
/// <param name="BeyondGuard">ガードの外が断るときの断りの文の断片（ガードが断る行・投げない行は null）</param>
internal sealed record StringMatchGuardCase(
    string Entry,
    Func<Exception?> CSharp,
    Func<Exception?> Pipeline,
    string? BeyondGuard
);
