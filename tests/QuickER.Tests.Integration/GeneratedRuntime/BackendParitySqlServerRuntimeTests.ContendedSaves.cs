using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>2 つの保存が同じ行を書く形（SQL Server の QuickER 版）</summary>
/// <remarks>
/// 版を持つ行は、書く前に主キーの順に鍵つきで読む。渡した並びの順に読むか、読まずに書く形へ変わると、並びの違う 2 つの保存が
/// 互いの鍵を待ってデッドロックになる。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>2 つの保存が書く操作</summary>
    public enum ContendedOperations
    {
        /// <summary>更新だけ</summary>
        Update,

        /// <summary>削除だけ</summary>
        Delete,

        /// <summary>更新と削除を 1 行おき</summary>
        Mixed,
    }

    /// <summary>行：操作 × 2 つめの保存が行を逆の並びで渡すか × 親も更新するか</summary>
    public static MatrixTheoryData<ContendedOperations, bool, bool> ContendedRows { get; } =
        new(Enum.GetValues<ContendedOperations>(), [false, true], [false, true]);

    [Theory(
        DisplayName = "[Parity/SqlServer] 同じ行を同時に書く 2 つの保存は、行の並びが違ってもデッドロックにならない"
    )]
    [MemberData(nameof(ContendedRows))]
    public async Task Save_OfTheSameRowsAtOnce_NeverDeadlocks(
        ContendedOperations operations,
        bool reversed,
        bool withParent
    )
    {
        const int rows = 40;
        const int rounds = 25;
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        await using var provider = Build(efCore: false, withHooks: false);
        var gadgets = provider.GetRequiredService<IGadgetRepository>();
        var notes = provider.GetRequiredService<IGadgetNoteRepository>();
        var answers = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var round = 0; round < rounds; round++)
        {
            await _fixture.ExecuteAsync(
                "DELETE FROM gadget_notes; DELETE FROM gadgets; INSERT INTO gadgets (gadget_id, name) VALUES (1, 'g'); "
                    + $"INSERT INTO gadget_notes (note_id, gadget_id, note) SELECT value, 1, 'n' FROM GENERATE_SERIES(1, {rows})",
                Ct
            );
            var first = await GraphAsync("first", isReversed: false);
            var second = await GraphAsync("second", isReversed: reversed);
            using var start = new System.Threading.Barrier(2);
            var outcomes = await Task.WhenAll(AnswerAsync(first), AnswerAsync(second));

            foreach (var outcome in outcomes)
            {
                answers[outcome] = answers.GetValueOrDefault(outcome) + 1;
            }

            // 先の保存が消した行の削除は、行が無いだけなので通る
            outcomes
                .Count(outcome => outcome == "saved")
                .Should()
                .Be(operations == ContendedOperations.Delete && !withParent ? 2 : 1);

            Task<string> AnswerAsync(GadgetEntity root) =>
                Task.Run(
                    async () =>
                    {
                        start.SignalAndWait(Ct);

                        try
                        {
                            await gadgets.SaveAsync(root, cancellationToken: Ct);
                            return "saved";
                        }
                        catch (SaveConflictException ex)
                        {
                            return $"conflict {ex.Reason}";
                        }
                        catch (SqlException ex)
                        {
                            return $"SQL {ex.Number}";
                        }
                    },
                    Ct
                );
        }

        TestContext.Current.TestOutputHelper!.WriteLine(
            string.Join('・', answers.Select(answer => $"{answer.Key} {answer.Value}"))
        );
        answers
            .Keys.Should()
            .OnlyContain(answer => answer == "saved" || answer.StartsWith("conflict"));

        async Task<GadgetEntity> GraphAsync(string value, bool isReversed)
        {
            var root = (await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
            var stored = (await notes.GetAllAsync(Ct)).OrderBy(note => note.NoteId.Value);

            if (withParent)
            {
                root.Name = NameValue.Create(value);
                root.MarkUpdated();
            }

            foreach (var note in isReversed ? stored.Reverse() : stored)
            {
                if (
                    operations == ContendedOperations.Delete
                    || operations == ContendedOperations.Mixed && note.NoteId.Value % 2 == 0
                )
                {
                    note.MarkRemoved();
                }
                else
                {
                    note.Note = NoteValue.Create(value);
                    note.MarkUpdated();
                }

                root.GadgetNotes.Add(note);
            }

            return root;
        }
    }

    /// <summary>行：囲みの分離レベル × 版を持つ行か × 消すか</summary>
    public static MatrixTheoryData<IsolationLevel, bool, bool> ScopedLevelRows { get; } =
        new(
            [
                IsolationLevel.Snapshot,
                IsolationLevel.Serializable,
                IsolationLevel.RepeatableRead,
                IsolationLevel.ReadCommitted,
            ],
            [false, true],
            [false, true]
        );

    /// <remarks>
    /// 保存が始める取引は READ COMMITTED で走り、囲みの分離レベルを引き継がない。スナップショット分離の更新の競合（SQL 3960）は
    /// 保存からは起きず、版を持つ行は書く前の読みか書く文の版の照合が競合として断り、版の無い行は通る。
    /// </remarks>
    [Theory(
        DisplayName = "[Parity/SqlServer] 保存の途中にほかの接続が変えた行の答えは、囲みの分離レベルに依らず同じ"
    )]
    [MemberData(nameof(ScopedLevelRows))]
    public async Task Save_WithRowChangedMeanwhile_AnswersTheSameInEveryScopeLevel(
        IsolationLevel level,
        bool versioned,
        bool removes
    )
    {
        // 版を持つ行は 101 行ごとに読むので、最後の行は 2 つめの読みが当たる。版の無い行は読まずに書く
        var rows = versioned ? 150 : 2;
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        await _fixture.ExecuteAsync(
            "INSERT INTO gadgets (gadget_id, name) VALUES (1, 'g'); "
                + "INSERT INTO kits (kit_id, code, name) VALUES (1, 'K1', 'k'), (2, 'K2', 'k'); "
                + (
                    versioned
                        ? $"INSERT INTO gadget_notes (note_id, gadget_id, note) SELECT value, 1, 'n' FROM GENERATE_SERIES(1, {rows})"
                        : $"INSERT INTO kit_parts (part_id) SELECT value FROM GENERATE_SERIES(1, {rows})"
                ),
            Ct
        );
        await using var provider = Build(efCore: false, withHooks: false);
        var save = versioned
            ? await PrepareAsync(
                provider.GetRequiredService<IGadgetNoteRepository>().GetAllAsync,
                provider.GetRequiredService<IGadgetNoteRepository>().SaveAsync,
                note => note.NoteId.Value,
                note => note.Note = NoteValue.Create("edited")
            )
            : await PrepareAsync(
                provider.GetRequiredService<IKitPartRepository>().GetAllAsync,
                provider.GetRequiredService<IKitPartRepository>().SaveAsync,
                part => part.PartId.Value,
                part => part.KitCode = CodeValue.Create("K1")
            );
        var table = versioned ? "gadget_notes" : "kit_parts";
        var isChanged = false;
        using var observer = new SqlCommandObserver(
            table,
            _ =>
            {
                if (isChanged)
                {
                    return;
                }

                isChanged = true;
                var connectionString = new SqlConnectionStringBuilder(_fixture.ConnectionString)
                {
                    Enlist = false,
                };
                using var other = new SqlConnection(connectionString.ConnectionString);
                other.Open();
                using var change = other.CreateCommand();
                change.CommandText = versioned
                    ? $"UPDATE gadget_notes SET note = 'other' WHERE note_id = {rows}"
                    : $"UPDATE kit_parts SET kit_code = 'K2' WHERE part_id = {rows}";
                change.ExecuteNonQuery();
            }
        );
        using var scope = new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions { IsolationLevel = level },
            TransactionScopeAsyncFlowOption.Enabled
        );

        if (versioned)
        {
            (await save.Should().ThrowAsync<SaveConflictException>())
                .Which.Reason.Should()
                .Be(SaveConflictReason.Modified);
        }
        else
        {
            await save.Should().NotThrowAsync();
        }

        isChanged.Should().BeTrue();

        async Task<Func<Task>> PrepareAsync<TEntity>(
            Func<System.Threading.CancellationToken, Task<IReadOnlyList<TEntity>>> read,
            Func<
                IEnumerable<TEntity>,
                SaveOptions?,
                System.Threading.CancellationToken,
                Task<SaveResult>
            > write,
            Func<TEntity, int> keyOf,
            Action<TEntity> edit
        )
            where TEntity : EntityBase
        {
            var stored = (await read(Ct)).OrderBy(keyOf).ToList();

            foreach (var row in stored)
            {
                if (removes)
                {
                    row.MarkRemoved();
                }
                else
                {
                    edit(row);
                    row.MarkUpdated();
                }
            }

            return () => write(stored, null, Ct);
        }
    }
}
