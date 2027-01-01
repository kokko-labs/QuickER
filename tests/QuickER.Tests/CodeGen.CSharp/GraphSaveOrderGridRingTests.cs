using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>書く順の前後が輪になる保存（どの順でも先に書けない行がある形）の答えを、形ごとに固定するテストクラス</summary>
/// <remarks>
/// <para>
/// 輪の保存は先に断らず、DB に任せる。答えは外部キーの規則で分かれ、<c>SET NULL</c> では通る形があるので、どの規則も期待の行に書く。
/// 総当たり（<see cref="GraphSaveOrderGridTests"/>）は「通る順があるのに断る組」だけを見るので、どの順も通らない形の答えと、
/// 自分を指す行・互いを指す根はここが受け持つ。
/// </para>
/// </remarks>
public sealed class GraphSaveOrderGridRingTests(ITestOutputHelper output)
{
    /// <summary>輪の形と、その行</summary>
    private static readonly Dictionary<string, GridCase> _shapes = new()
    {
        ["swap-roots"] = new([
            new(RowState.Updated, -1, -1, GridName.Taken, 1),
            new(RowState.Updated, -1, -1, GridName.Taken, 0),
        ]),
        ["swap-parent-and-child"] = new([
            new(RowState.Updated, -1, -1, GridName.Taken, 1),
            new(RowState.Updated, 0, 0, GridName.Taken, 0),
        ]),
        ["rotation-taking-the-next"] = new([
            new(RowState.Updated, -1, -1, GridName.Taken, 1),
            new(RowState.Updated, -1, -1, GridName.Taken, 2),
            new(RowState.Updated, -1, -1, GridName.Taken, 0),
        ]),
        ["rotation-taking-the-previous"] = new([
            new(RowState.Updated, -1, -1, GridName.Taken, 2),
            new(RowState.Updated, -1, -1, GridName.Taken, 0),
            new(RowState.Updated, -1, -1, GridName.Taken, 1),
        ]),
        ["new-row-takes-from-its-child"] = new([
            new(RowState.Added, -1, -1, GridName.Taken, 1),
            new(RowState.Updated, 0, -1, GridName.Free, -1),
        ]),
        ["new-row-takes-from-its-grandchild"] = new([
            new(RowState.Added, -1, -1, GridName.Taken, 2),
            new(RowState.Added, 0, -1, GridName.Free, -1),
            new(RowState.Updated, 1, -1, GridName.Free, -1),
        ]),
        ["new-parent-and-child-name-each-other"] = new([
            new(RowState.Added, -1, -1, GridName.Free, -1, Link: 1),
            new(RowState.Added, 0, -1, GridName.Free, -1),
        ]),
        ["new-roots-name-each-other"] = new([
            new(RowState.Added, -1, -1, GridName.Free, -1, Link: 1),
            new(RowState.Added, -1, -1, GridName.Free, -1, Link: 0),
        ]),
        ["deleted-parent-and-child-name-each-other"] = new([
            new(RowState.Removed, -1, -1, GridName.Kept, -1, Link: 1, StoredLink: 1),
            new(RowState.Removed, 0, 0, GridName.Kept, -1),
        ]),
        ["deleted-roots-name-each-other"] = new([
            new(RowState.Removed, -1, -1, GridName.Kept, -1, Link: 1, StoredLink: 1),
            new(RowState.Removed, -1, -1, GridName.Kept, -1, Link: 0, StoredLink: 0),
        ]),
        ["child-moves-to-the-replacing-parent-deleted-first"] = new([
            new(RowState.Removed, -1, -1, GridName.Kept, -1),
            new(RowState.Added, -1, -1, GridName.Taken, 0),
            new(RowState.Updated, 1, 0, GridName.Kept, -1),
        ]),
        ["child-moves-to-the-replacing-parent-deleted-last"] = new([
            new(RowState.Added, -1, -1, GridName.Taken, 2),
            new(RowState.Updated, 0, 2, GridName.Kept, -1),
            new(RowState.Removed, -1, -1, GridName.Kept, -1),
        ]),
        ["new-row-names-itself"] = new([new(RowState.Added, -1, -1, GridName.Free, -1, Link: 0)]),
        ["updated-row-names-itself"] = new([
            new(RowState.Updated, -1, -1, GridName.Free, -1, Link: 0, StoredLink: 0),
        ]),
        ["deleted-row-names-itself"] = new([
            new(RowState.Removed, -1, -1, GridName.Kept, -1, Link: 0, StoredLink: 0),
        ]),
    };

    /// <summary>形 × 外部キーの規則の期待（QuickER 版 SQLite・インメモリ・EF Core 版の、答えと残った行）</summary>
    /// <remarks>残った行は <see cref="GridStore.Dump"/> の形（番号:名前:親:参照）。</remarks>
    private static readonly Dictionary<
        (string Shape, GridForeignKeyRule Rule),
        (string Ado, string InMemory, string EfCore)
    > _answers = new()
    {
        [("child-moves-to-the-replacing-parent-deleted-first", GridForeignKeyRule.Cascade)] = (
            "no-row [0:0:-1:-1 2:2:0:-1]",
            "accepted [1:0:-1:-1 2:2:1:-1]",
            "circular [0:0:-1:-1 2:2:0:-1]"
        ),
        [("child-moves-to-the-replacing-parent-deleted-first", GridForeignKeyRule.NoAction)] = (
            "foreign-key [0:0:-1:-1 2:2:0:-1]",
            "accepted [1:0:-1:-1 2:2:1:-1]",
            "circular [0:0:-1:-1 2:2:0:-1]"
        ),
        [("child-moves-to-the-replacing-parent-deleted-first", GridForeignKeyRule.SetNull)] = (
            "accepted [1:0:-1:-1 2:2:1:-1]",
            "accepted [1:0:-1:-1 2:2:1:-1]",
            "circular [0:0:-1:-1 2:2:0:-1]"
        ),
        [("child-moves-to-the-replacing-parent-deleted-last", GridForeignKeyRule.Cascade)] = (
            "no-row [1:1:2:-1 2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:1:0:-1]",
            "circular [1:1:2:-1 2:2:-1:-1]"
        ),
        [("child-moves-to-the-replacing-parent-deleted-last", GridForeignKeyRule.NoAction)] = (
            "foreign-key [1:1:2:-1 2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:1:0:-1]",
            "circular [1:1:2:-1 2:2:-1:-1]"
        ),
        [("child-moves-to-the-replacing-parent-deleted-last", GridForeignKeyRule.SetNull)] = (
            "accepted [0:2:-1:-1 1:1:0:-1]",
            "accepted [0:2:-1:-1 1:1:0:-1]",
            "circular [1:1:2:-1 2:2:-1:-1]"
        ),
        [("deleted-parent-and-child-name-each-other", GridForeignKeyRule.Cascade)] = (
            "accepted []",
            "accepted []",
            "circular [0:0:-1:1 1:1:0:-1]"
        ),
        [("deleted-parent-and-child-name-each-other", GridForeignKeyRule.NoAction)] = (
            "foreign-key [0:0:-1:1 1:1:0:-1]",
            "accepted []",
            "circular [0:0:-1:1 1:1:0:-1]"
        ),
        [("deleted-parent-and-child-name-each-other", GridForeignKeyRule.SetNull)] = (
            "accepted []",
            "accepted []",
            "circular [0:0:-1:1 1:1:0:-1]"
        ),
        [("deleted-roots-name-each-other", GridForeignKeyRule.Cascade)] = (
            "accepted []",
            "accepted []",
            "circular [0:0:-1:1 1:1:-1:0]"
        ),
        [("deleted-roots-name-each-other", GridForeignKeyRule.NoAction)] = (
            "foreign-key [0:0:-1:1 1:1:-1:0]",
            "accepted []",
            "circular [0:0:-1:1 1:1:-1:0]"
        ),
        [("deleted-roots-name-each-other", GridForeignKeyRule.SetNull)] = (
            "accepted []",
            "accepted []",
            "circular [0:0:-1:1 1:1:-1:0]"
        ),
        [("deleted-row-names-itself", GridForeignKeyRule.Cascade)] = (
            "accepted []",
            "accepted []",
            "accepted []"
        ),
        [("deleted-row-names-itself", GridForeignKeyRule.NoAction)] = (
            "accepted []",
            "accepted []",
            "accepted []"
        ),
        [("deleted-row-names-itself", GridForeignKeyRule.SetNull)] = (
            "accepted []",
            "accepted []",
            "accepted []"
        ),
        [("new-parent-and-child-name-each-other", GridForeignKeyRule.Cascade)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:0:-1]",
            "circular []"
        ),
        [("new-parent-and-child-name-each-other", GridForeignKeyRule.NoAction)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:0:-1]",
            "circular []"
        ),
        [("new-parent-and-child-name-each-other", GridForeignKeyRule.SetNull)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:0:-1]",
            "circular []"
        ),
        [("new-roots-name-each-other", GridForeignKeyRule.Cascade)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:-1:0]",
            "circular []"
        ),
        [("new-roots-name-each-other", GridForeignKeyRule.NoAction)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:-1:0]",
            "circular []"
        ),
        [("new-roots-name-each-other", GridForeignKeyRule.SetNull)] = (
            "foreign-key []",
            "accepted [0:2:-1:1 1:3:-1:0]",
            "circular []"
        ),
        [("new-row-names-itself", GridForeignKeyRule.Cascade)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
        [("new-row-names-itself", GridForeignKeyRule.NoAction)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
        [("new-row-names-itself", GridForeignKeyRule.SetNull)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
        [("new-row-takes-from-its-child", GridForeignKeyRule.Cascade)] = (
            "unique [1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:3:0:-1]",
            "circular [1:1:-1:-1]"
        ),
        [("new-row-takes-from-its-child", GridForeignKeyRule.NoAction)] = (
            "unique [1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:3:0:-1]",
            "circular [1:1:-1:-1]"
        ),
        [("new-row-takes-from-its-child", GridForeignKeyRule.SetNull)] = (
            "unique [1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:3:0:-1]",
            "circular [1:1:-1:-1]"
        ),
        [("new-row-takes-from-its-grandchild", GridForeignKeyRule.Cascade)] = (
            "unique [2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:4:0:-1 2:5:1:-1]",
            "circular [2:2:-1:-1]"
        ),
        [("new-row-takes-from-its-grandchild", GridForeignKeyRule.NoAction)] = (
            "unique [2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:4:0:-1 2:5:1:-1]",
            "circular [2:2:-1:-1]"
        ),
        [("new-row-takes-from-its-grandchild", GridForeignKeyRule.SetNull)] = (
            "unique [2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:4:0:-1 2:5:1:-1]",
            "circular [2:2:-1:-1]"
        ),
        [("rotation-taking-the-next", GridForeignKeyRule.Cascade)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:1:-1:-1 1:2:-1:-1 2:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("rotation-taking-the-next", GridForeignKeyRule.NoAction)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:1:-1:-1 1:2:-1:-1 2:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("rotation-taking-the-next", GridForeignKeyRule.SetNull)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:1:-1:-1 1:2:-1:-1 2:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("rotation-taking-the-previous", GridForeignKeyRule.Cascade)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:0:-1:-1 2:1:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("rotation-taking-the-previous", GridForeignKeyRule.NoAction)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:0:-1:-1 2:1:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("rotation-taking-the-previous", GridForeignKeyRule.SetNull)] = (
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]",
            "accepted [0:2:-1:-1 1:0:-1:-1 2:1:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1 2:2:-1:-1]"
        ),
        [("swap-parent-and-child", GridForeignKeyRule.Cascade)] = (
            "unique [0:0:-1:-1 1:1:0:-1]",
            "accepted [0:1:-1:-1 1:0:0:-1]",
            "unique [0:0:-1:-1 1:1:0:-1]"
        ),
        [("swap-parent-and-child", GridForeignKeyRule.NoAction)] = (
            "unique [0:0:-1:-1 1:1:0:-1]",
            "accepted [0:1:-1:-1 1:0:0:-1]",
            "unique [0:0:-1:-1 1:1:0:-1]"
        ),
        [("swap-parent-and-child", GridForeignKeyRule.SetNull)] = (
            "unique [0:0:-1:-1 1:1:0:-1]",
            "accepted [0:1:-1:-1 1:0:0:-1]",
            "unique [0:0:-1:-1 1:1:0:-1]"
        ),
        [("swap-roots", GridForeignKeyRule.Cascade)] = (
            "unique [0:0:-1:-1 1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1]"
        ),
        [("swap-roots", GridForeignKeyRule.NoAction)] = (
            "unique [0:0:-1:-1 1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1]"
        ),
        [("swap-roots", GridForeignKeyRule.SetNull)] = (
            "unique [0:0:-1:-1 1:1:-1:-1]",
            "accepted [0:1:-1:-1 1:0:-1:-1]",
            "unique [0:0:-1:-1 1:1:-1:-1]"
        ),
        [("updated-row-names-itself", GridForeignKeyRule.Cascade)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
        [("updated-row-names-itself", GridForeignKeyRule.NoAction)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
        [("updated-row-names-itself", GridForeignKeyRule.SetNull)] = (
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]",
            "accepted [0:1:-1:0]"
        ),
    };

    public static TheoryData<string, string> Rings { get; } =
        new(
            _shapes.Keys.SelectMany(shape =>
                Enum.GetNames<GridForeignKeyRule>().Select(rule => (shape, rule))
            )
        );

    [Theory(
        DisplayName = "[保存の順] 前後が輪になる保存の答えは、形と外部キーの規則ごとに決まっている"
    )]
    [MemberData(nameof(Rings))]
    public async Task Save_AnswersRings(string shape, string ruleName)
    {
        var rule = Enum.Parse<GridForeignKeyRule>(ruleName);
        var gridCase = _shapes[shape];
        using var world = new GridBackends(rule);
        using var log = SaveAnswerLog.Open($"rings-{shape}-{rule}");
        var actual = new List<string>();

        foreach (var backend in Enum.GetValues<GridBackend>())
        {
            var save = await world.SaveAsync(
                backend,
                gridCase,
                TestContext.Current.CancellationToken
            );
            log.Write(() =>
                (
                    $"{backend}｜{rule}｜{shape}",
                    $"{save.Answer} [{save.Stored}]",
                    $"Before {Show(save.Before)} After {Show(save.After)}",
                    ""
                )
            );
            actual.Add($"{save.Answer} [{save.Stored}]");

            // 件数は、文を流した行の数（同じ保存の連鎖で先に消えた行も数える）
            if (save.IsAccepted)
            {
                save.Count.Should().Be(gridCase.StatementRows().Length, $"{backend} の件数");
            }
        }

        output.WriteLine(
            $"[(\"{shape}\", GridForeignKeyRule.{rule})] = (\"{string.Join("\", \"", actual)}\"),"
        );
        var (ado, inMemory, efCore) = _answers.GetValueOrDefault((shape, rule));
        actual.Should().Equal(ado, inMemory, efCore);
    }

    [Fact(DisplayName = "[保存の順] 輪の形の期待は、流す形の分だけを持つ")]
    public void Answers_HaveNoUnusedRow() =>
        _answers.Keys.Select(key => key.Shape).Should().BeSubsetOf(_shapes.Keys);

    private static string Show(IEnumerable<int> order) =>
        $"[{string.Join(',', order.Select(row => row + 1))}]";
}
