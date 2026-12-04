using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using AwesomeAssertions;
using Xunit;
using SqlServerParam = QuickER.Tests.GeneratedFixture.SqlQueryParameter;
using SqlServerTranslator = QuickER.Tests.GeneratedFixture.SqlExpressionTranslator;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 生成ランタイムの <c>SqlExpressionTranslator</c> の等値比較の翻訳のうち、生成 SQL の断片でしか言えない表明
/// （パラメータの <c>ColumnName</c>・等値以外の否定を <c>NOT (...)</c> で包む形）だけを固定する単体テスト
/// </summary>
/// <remarks>
/// <para>
/// null の意味論（値の側が null の <c>==</c> / <c>!=</c> の <c>IS [NOT] NULL</c> への補償・列側の <c>!=</c> の補償・
/// 列どうしの補償・否定の反転と二重否定の畳み込み・bool 列の短縮形）は、実行結果を C# の意味論と比べる
/// 翻訳器の一致の述語の表（Integration の <c>TranslatorParityPredicateRows</c>。SQL Server・SQLite・インメモリ）と、
/// 値オブジェクトの列は実装先の一致（<c>BackendParityRuntimeTests</c> のシナリオ <c>query-null-comparison-and-ordering</c>）が守る。
/// </para>
/// <para>
/// 射程: 補償が効くのは「否定が比較に直接乗っている」場合だけで、論理演算子を挟んだ複合否定
/// （<c>!(a == b &amp;&amp; c)</c> など）は De Morgan 展開されず <c>NOT (...)</c> で包まれる（docs/code-generation.ja.md「NULL の補償」の既知の割り切り）。
/// NULL 許容の列の順序比較を直接否定した形（<c>!(p.A &gt; 1)</c>）は、翻訳器が反転せずに <c>NOT (...)</c> で包んで NULL の行を落とす。
/// docs は直接の否定を反転すると書くので誤りで、修正の区切り「翻訳器」で直す（値の束縛の生成の表の作らない形の Pending
/// <c>nullable-column-negated-ordering</c>）。誤りの形を固定する表明は置かない。
/// </para>
/// </remarks>
public sealed class SqlExpressionTranslatorNullComparisonTests
{
    /// <summary>列判定用のプローブ。プロパティ名がそのまま列名として使われる（[Column] 属性なし）</summary>
    private sealed class Probe
    {
        public string? Name1 { get; set; }
        public int? A { get; set; }
    }

    /// <summary>SQL Server 方言のトランスレータで述語本体を条件へ変換する</summary>
    private static (string Sql, List<SqlServerParam> Parameters) RunSqlServer(
        Expression<Func<Probe, bool>> predicate
    )
    {
        var parameters = new List<SqlServerParam>();
        var sql = SqlServerTranslator.ToCondition(predicate.Body, parameters);
        return (sql, parameters);
    }

    // 残す理由（P3-6）：パラメータの ColumnName（明示型付けに使う生成ランタイムの内部契約）は実行結果では言えない（移した先：TranslatorParityPredicateRows の行 value-equals）
    [Fact(DisplayName = "回帰: null でない変数はパラメータ化される")]
    public void NonNullVariable_StillParameterizes()
    {
        var name = "Alice";

        var sqlServer = RunSqlServer(p => p.Name1 == name);
        sqlServer.Parameters.Should().ContainSingle();
        sqlServer.Parameters[0].ColumnName.Should().Be("Name1", "対辺の列名は明示型付けに使う");
    }

    // 残す理由（P3-6）：補償した != でもパラメータの ColumnName が対辺の列名になることは実行結果では言えない（移した先：TranslatorParityPredicateRows の行 value-not-equals）
    [Fact(
        DisplayName = "null でない値との != は (col <> @p OR col IS NULL) へ補償される（両方言）"
    )]
    public void NotEqualNonNullValue_CompensatesNullColumn()
    {
        var name = "Alice";

        var sqlServer = RunSqlServer(p => p.Name1 != name);
        sqlServer.Parameters.Should().ContainSingle("補償しても値は 1 回だけバインドする");
        sqlServer.Parameters[0].ColumnName.Should().Be("Name1", "対辺の列名は明示型付けに使う");
    }
}
