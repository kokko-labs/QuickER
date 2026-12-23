using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// グラフ取得糖衣が展開しない辺（edge-skip）を、<b>子行が実在する状態で</b>実行器ごとに観測する共通基底
/// </summary>
/// <remarks>
/// <para>
/// 生成側の閉包は、ルートからのパス上に既に現れたテーブルへ向かう辺を展開しない（自己参照は辿ると無限に深くなり、
/// 実行器も有限のツリーしか受け取れない）。生成テキストに「現れない」ことは単体テスト
/// （<c>CodegenCaseTests</c> の行 <c>code-include-graph-self-reference-is-skipped</c>）が固定するが、それが実行時にどう見えるか——<b>親を指す子行が実際に
/// あるのに、コレクションは空のまま返る</b>——は実行器を通さないと分からない。シードが空だと「落としている」のか
/// 「そもそも無い」のかを区別できないため、ここでは先に子行の実在を裏取りしてから空であることを表明する。
/// </para>
/// <para>
/// 値オブジェクト有効の図でも <b>EF Core を含む</b>: 子側の列が参照先の列の VO 型を共有するようになり
/// （自己参照 FK <c>parent_node_id</c> の型は主キーと同じ <c>NodeIdValue</c>）、生成された <c>DbContext</c> の
/// モデル検証が通るようになったため。EF Core は Include ツリーを自前の <c>Include</c>/<c>ThenInclude</c> へ
/// 組み替える別実装なので、edge-skip がそこでも成り立つことはここでしか表明できない。
/// </para>
/// </remarks>
/// <typeparam name="TNode">自己参照エンティティ型（フィクスチャごとに別型）</typeparam>
[Trait("Category", "Integration")]
public abstract class IncludeGraphSelfReferenceRuntimeTestsBase<TNode>
    where TNode : class
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>保存先を用意し、親 1=("root", 親なし) と子 2=("child", 親=1) を投入する</summary>
    protected abstract Task ResetAndSeedAsync();

    /// <summary><c>Query().IncludeGraph()</c> で 1 件取得する（行なしは null）</summary>
    protected abstract Task<TNode?> FetchNodeWithGraphAsync(int nodeId);

    /// <summary>テーブルの行数を返す（子行が実在することの裏取り）</summary>
    protected abstract Task<int> CountNodesAsync();

    /// <summary>自己参照の子コレクションを取り出す</summary>
    protected abstract IReadOnlyList<TNode> ChildNodesOf(TNode node);

    /// <summary>親キーを取り出す（親なしは null）</summary>
    protected abstract int? ParentNodeIdOf(TNode node);

    /// <summary>自己参照ナビは、子行が実在していても IncludeGraph の後で空のまま</summary>
    [Fact(DisplayName = "[IncludeGraph] 自己参照ナビは子行が実在しても空のまま（edge-skip）")]
    public async Task SelfReference_StaysEmptyEvenWhenChildRowsExist()
    {
        await ResetAndSeedAsync();

        // 前提の裏取り: 子行は実在し、親を指している
        var rowCount = await CountNodesAsync();
        rowCount.Should().Be(2);

        var child = await FetchNodeWithGraphAsync(2);
        child.Should().NotBeNull();
        ParentNodeIdOf(child!).Should().Be(1, "子行は親 1 を指している");

        var parent = await FetchNodeWithGraphAsync(1);
        parent.Should().NotBeNull();
        ParentNodeIdOf(parent!).Should().BeNull();

        ChildNodesOf(parent!)
            .Should()
            .BeEmpty("自己参照辺は閉包に含まれない（IncludeGraph は展開しない）");
    }

    /// <summary>行を親なしで足し、足し終えてから親を書く（自分自身・互いを指す行は、挿入の時点では相手の行が無い）</summary>
    protected abstract Task AddLinkedNodesAsync(
        params (int NodeId, int ParentNodeId, string Label)[] nodes
    );

    /// <summary><c>Query().Include</c> で全行をキーの順に取得する</summary>
    /// <param name="parent">親参照を Include するか</param>
    /// <param name="children">子コレクションを Include するか</param>
    protected abstract Task<IReadOnlyList<TNode>> FetchNodesAsync(bool parent, bool children);

    /// <summary>親参照を取り出す</summary>
    protected abstract TNode? ParentNodeOf(TNode node);

    /// <summary>主キーとラベル（着いた行を見分ける）</summary>
    protected abstract string Describe(TNode node);

    /// <summary>
    /// 自己参照の Include は、指定した端だけを、根・子・自分が親の行・互いを指す行のどれでも埋める（着いた行の先は空）
    /// </summary>
    [Theory(DisplayName = "[Include] 自己参照の親参照・子コレクションは、指定した端だけが埋まる")]
    [InlineData(false, false, "1:root|2:child|3:self|4:left|5:right")]
    [InlineData(
        true,
        false,
        "1:root|2:child ^1:root|3:self ^3:self|4:left ^5:right|5:right ^4:left"
    )]
    [InlineData(
        false,
        true,
        "1:root >2:child|2:child|3:self >3:self|4:left >5:right|5:right >4:left"
    )]
    [InlineData(
        true,
        true,
        "1:root >2:child|2:child ^1:root|3:self ^3:self >3:self|4:left ^5:right >5:right|5:right ^4:left >4:left"
    )]
    public async Task SelfReference_IncludeFillsOnlyTheIncludedEnds(
        bool parent,
        bool children,
        string expected
    )
    {
        await ResetAndSeedAsync();
        await AddLinkedNodesAsync((3, 3, "self"), (4, 5, "left"), (5, 4, "right"));

        var nodes = await FetchNodesAsync(parent, children);

        string.Join("|", nodes.Select(node => Describe(node) + Ends(node, Reached)))
            .Should()
            .Be(expected);

        string Ends(TNode node, Func<TNode, string> reached) =>
            (ParentNodeOf(node) is { } parentNode ? $" ^{reached(parentNode)}" : string.Empty)
            + string.Concat(ChildNodesOf(node).Select(child => $" >{reached(child)}"));

        // 着いた行の先は Include の木の外なので、何か入っていれば続けて書き、期待と食い違わせる
        string Reached(TNode node) => Describe(node) + Ends(node, Describe);
    }
}
