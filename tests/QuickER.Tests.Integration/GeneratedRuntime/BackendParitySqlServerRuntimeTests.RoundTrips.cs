using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>グラフ保存 1 回が DB へ送る文の数（SQL Server の QuickER 版）</summary>
/// <remarks>
/// 実装先どうしの一致でなく、QuickER 版が書く文と、書く前に読む文の数そのものを固定するので、ケースの表とは別に置く。書く文は 1 行に
/// 1 つで、読む文は 101 行ごとに 1 つ。行ごとに読む形へ変わると、行の多い保存が往復の数だけ遅くなる。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>保存の中の操作</summary>
    public enum RoundTripOperations
    {
        /// <summary>挿入だけ</summary>
        Insert,

        /// <summary>更新だけ</summary>
        Update,

        /// <summary>削除だけ</summary>
        Delete,

        /// <summary>3 行ごとに挿入・更新・削除</summary>
        Mixed,
    }

    /// <summary>行：版を持つ表か（<c>gadget_notes</c>。持たないのは <c>kit_parts</c>）× 操作 × 行の数</summary>
    public static MatrixTheoryData<bool, RoundTripOperations, int> RoundTripRows { get; } =
        new([true, false], Enum.GetValues<RoundTripOperations>(), [1, 10, 100, 1000]);

    [Theory(
        DisplayName = "[Parity/SqlServer] グラフ保存は 1 行に 1 つの文で書き、書く前の読みは 101 行ごとに 1 往復で、版を持つ表の更新と削除だけが送る"
    )]
    [MemberData(nameof(RoundTripRows))]
    public async Task Save_SendsOneStatementPerRow(
        bool versioned,
        RoundTripOperations operations,
        int rows
    )
    {
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        await _fixture.ExecuteAsync(
            versioned
                ? "INSERT INTO gadgets (gadget_id, name) VALUES (1, 'g'); "
                    + $"INSERT INTO gadget_notes (note_id, gadget_id, note) SELECT value, 1, 'n' FROM GENERATE_SERIES(1, {rows})"
                : $"INSERT INTO kit_parts (part_id) SELECT value FROM GENERATE_SERIES(1, {rows})",
            Ct
        );
        await using var provider = Build(efCore: false, withHooks: false);
        var marks = Enumerable
            .Range(0, rows)
            .Select(index =>
                operations == RoundTripOperations.Mixed
                    ? (RoundTripOperations)(index % 3)
                    : operations
            )
            .ToArray();

        var (saved, commands) = versioned
            ? await SaveCountedAsync(
                provider.GetRequiredService<IGadgetNoteRepository>().GetAllAsync,
                note => note.NoteId.Value,
                id => NewNote(id, 1, "added"),
                note => note.Note = NoteValue.Create("edited"),
                provider.GetRequiredService<IGadgetNoteRepository>().SaveAsync,
                marks,
                "gadget_notes"
            )
            : await SaveCountedAsync(
                provider.GetRequiredService<IKitPartRepository>().GetAllAsync,
                part => part.PartId.Value,
                id => new KitPartEntity { PartId = PartIdValue.Create(id) },
                _ => { },
                provider.GetRequiredService<IKitPartRepository>().SaveAsync,
                marks,
                "kit_parts"
            );

        saved.Should().Be(rows);
        var reads = commands.Count(text => text.StartsWith("SELECT", StringComparison.Ordinal));
        TestContext.Current.TestOutputHelper!.WriteLine($"文 {commands.Count}（読み {reads}）");
        commands.Count.Should().Be(rows + reads);

        // 読む行が最初に書く 1 行だけなら、前もって読まない
        var read = marks.Count(mark => mark != RoundTripOperations.Insert);
        reads.Should().Be(versioned && rows > 1 ? (read + 100) / 101 : 0);
    }

    /// <summary>読んだ行に印を付けて 1 回保存し、書いた行の数と、保存の間に送った文を返す</summary>
    private static async Task<(
        int Saved,
        IReadOnlyList<string> Commands
    )> SaveCountedAsync<TEntity>(
        Func<System.Threading.CancellationToken, Task<IReadOnlyList<TEntity>>> read,
        Func<TEntity, int> keyOf,
        Func<int, TEntity> create,
        Action<TEntity> edit,
        Func<
            IEnumerable<TEntity>,
            SaveOptions?,
            System.Threading.CancellationToken,
            Task<SaveResult>
        > save,
        IReadOnlyList<RoundTripOperations> marks,
        string table
    )
        where TEntity : EntityBase
    {
        var stored = (await read(Ct)).OrderBy(keyOf).ToArray();
        var rows = marks
            .Select(
                (mark, index) =>
                {
                    var row =
                        mark == RoundTripOperations.Insert ? create(10_000 + index) : stored[index];

                    switch (mark)
                    {
                        case RoundTripOperations.Insert:
                            row.MarkAdded();
                            break;
                        case RoundTripOperations.Update:
                            edit(row);
                            row.MarkUpdated();
                            break;
                        default:
                            row.MarkRemoved();
                            break;
                    }

                    return row;
                }
            )
            .ToArray();
        using var observer = new SqlCommandObserver(table);

        return ((await save(rows, null, Ct)).Count, observer.Commands);
    }
}
