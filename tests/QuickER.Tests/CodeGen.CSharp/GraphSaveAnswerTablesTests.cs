using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>docs の早見表の答え（<see cref="GraphSaveAnswerTables"/>）を、3 つの実装先の保存で確かめるテストクラス</summary>
/// <remarks>
/// どのマスの形も、外部キーの規則 3 つと実装先 3 つの全部で保存する。docs の表との照合は、照合の行 <c>save-table-*</c> が持つ。
/// </remarks>
public sealed class GraphSaveAnswerTablesTests(ITestOutputHelper output)
{
    private static readonly HookBackend[] Backends =
    [
        HookBackend.AdoSqlite,
        HookBackend.InMemory,
        HookBackend.EfCoreSqlite,
    ];

    /// <summary>表の名前</summary>
    public static TheoryData<string> Tables { get; } =
    [.. GraphSaveAnswerTables.All.Append(GraphSaveAnswerTables.Notes).Select(table => table.Name)];

    [Theory(
        DisplayName = "[グラフ保存] docs の早見表のマスは、どの実装先・どの参照アクションでも書いてある答えになる"
    )]
    [MemberData(nameof(Tables))]
    public async Task Save_AnswersEveryCellAsWritten(string name)
    {
        var table = GraphSaveAnswerTables
            .All.Append(GraphSaveAnswerTables.Notes)
            .Single(one => one.Name == name);
        var problems = new List<string>();

        foreach (var cell in table.Cells)
        {
            foreach (var form in cell.Forms)
            {
                foreach (var rule in Enum.GetValues<GridForeignKeyRule>())
                {
                    foreach (var backend in Backends)
                    {
                        using var world = new GraphSaveAnswerWorld(rule, form.Seed);
                        var seen = await world.SaveAsync(
                            backend,
                            form,
                            TestContext.Current.CancellationToken
                        );
                        var (actual, stored) = (AnswerOf(seen), seen.Stored);
                        var (expected, expectedStored) = Expected(cell.Answer, form, rule, backend);
                        var id = $"{cell.Row} x {cell.Column} {form.Name} {rule} {backend}";
                        output.WriteLine($"{id}: {actual} [{stored}] {seen.Thrown?.Message}");

                        if (actual != expected || stored != expectedStored)
                        {
                            problems.Add(
                                $"{id}：期待 {expected} [{expectedStored}]・実際 {actual} [{stored}] {seen.Thrown?.Message}"
                            );
                        }
                    }
                }
            }
        }

        problems.Should().BeEmpty();
    }

    [Fact(
        DisplayName = "[グラフ保存] docs の早見表は、どの行と列の組にも、確かめる形を持つマスをちょうど 1 つ持つ"
    )]
    public void EveryTableIsFull()
    {
        foreach (var table in GraphSaveAnswerTables.All)
        {
            table
                .Cells.Select(cell => (cell.Row, cell.Column))
                .Should()
                .BeEquivalentTo(
                    from row in table.Rows
                    from column in table.Columns
                    select (row.Id, column.Id),
                    table.Name
                );
            table
                .Cells.Should()
                .OnlyContain(
                    cell => (cell.Forms.Count > 0) == (cell.HeldBy == null),
                    $"{table.Name} のマスは、確かめる形か、答えを固定するテストの片方だけを持つ"
                );
        }
    }

    /// <summary>保存で起きたことを、表の答えへ直す</summary>
    private static string AnswerOf(GraphSaveObservation seen)
    {
        if (seen.Thrown is { } thrown)
        {
            var isGraph =
                thrown is InvalidOperationException
                && thrown.Message.StartsWith("The graph cannot be saved", StringComparison.Ordinal);

            SaveRefusalRows.Verify(thrown);

            return thrown switch
            {
                InvalidOperationException refusal when GridPlan.IsRefusedReference(refusal) =>
                    nameof(GraphSaveAnswer.RefusedBeforeWriting),
                _ when isGraph && seen.Hooked == 0 => nameof(GraphSaveAnswer.RefusedBeforeHooks),
                _ when isGraph => nameof(GraphSaveAnswer.RefusedAfterHooks),
                _ when seen.Hooked > 0 && GraphSaveAnswerWorld.IsRefusedByStore(thrown) => nameof(
                    GraphSaveAnswer.RefusedByDatabase
                ),
                _ => thrown.GetType().Name,
            };
        }

        // 消した行も、保存の後に削除の印を持つ。残る印かどうかは、行が残っているかで見分ける
        if (
            seen.Roots.Any(shelf =>
                shelf is { Name: GraphSaveAnswerTables.Marked, IsRemoved: true }
            ) && seen.Stored.StartsWith("1=", StringComparison.Ordinal)
        )
        {
            return nameof(GraphSaveAnswer.KeptForNextSave);
        }

        return seen.Roots.SelectMany(shelf => shelf.Books).Any(book => book.IsAdded)
            ? nameof(GraphSaveAnswer.SavedWithoutChild)
            : nameof(GraphSaveAnswer.Saved);
    }

    private static (string Answer, string Stored) Expected(
        GraphSaveAnswer answer,
        GraphSaveForm form,
        GridForeignKeyRule rule,
        HookBackend backend
    ) =>
        answer switch
        {
            _ when backend == HookBackend.InMemory && form.SavedInMemory is { } saved => (
                nameof(GraphSaveAnswer.Saved),
                saved
            ),
            GraphSaveAnswer.RefusedBeforeHooks
            or GraphSaveAnswer.RefusedAfterHooks
            or GraphSaveAnswer.RefusedBeforeWriting
            or GraphSaveAnswer.RefusedByDatabase => (answer.ToString(), form.Seed),
            // インメモリは外部キーを持たないので、どの規則でも値が残る
            GraphSaveAnswer.FollowsOnDelete when backend == HookBackend.InMemory => (
                nameof(GraphSaveAnswer.Saved),
                "3>1=three"
            ),
            GraphSaveAnswer.FollowsOnDelete => rule switch
            {
                GridForeignKeyRule.Cascade => (nameof(GraphSaveAnswer.Saved), ""),
                GridForeignKeyRule.SetNull => (nameof(GraphSaveAnswer.Saved), "3=three"),
                _ => (nameof(GraphSaveAnswer.RefusedByDatabase), form.Seed),
            },
            _ => (answer.ToString(), form.Stored),
        };
}
