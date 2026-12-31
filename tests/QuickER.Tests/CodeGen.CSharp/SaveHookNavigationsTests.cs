using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>変更の無い根にフックが書かせた行のナビゲーションが、保存の後もフックの残した形のままかを検証するテストクラス</summary>
/// <remarks>
/// EF Core は、追跡した行の外部キーから、ほかの追跡した行のコレクションと参照を埋める。変更の無い根は、フックが印を付けて初めて
/// 追跡されるので、埋めた物が残ると、利用者のグラフに入れていない行を次の保存が歩く。
/// </remarks>
public sealed class SaveHookNavigationsTests
{
    /// <summary>後ろの根の Before が、変更の無い根 2 にすること</summary>
    public enum Edit
    {
        /// <summary>更新の印を付ける（根 3 の外部キーが根 2 を指す）</summary>
        MarksRootAbove,

        /// <summary>更新の印を付ける（根 2 の外部キーが根 3 を指す）</summary>
        MarksRootLinked,

        /// <summary>根 3 を指す新しい行 4 を足す</summary>
        AddsRowLinked,
    }

    /// <summary>行：フックのすること・根の並び（変更の無い根が先か）・実装先</summary>
    public static MatrixTheoryData<Edit, bool, string> Rows() =>
        new(
            Enum.GetValues<Edit>(),
            [true, false],
            [
                nameof(HookBackend.AdoSqlite),
                nameof(HookBackend.InMemory),
                nameof(HookBackend.EfCoreSqlite),
            ]
        );

    [Theory(
        DisplayName = "[Save フック] 変更の無い根にフックが書かせた行のナビゲーションは、フックの残した形のまま"
    )]
    [MemberData(nameof(Rows))]
    public async Task Save_LeavesTheNavigationsAsTheHooksDid(
        Edit edit,
        bool unchangedFirst,
        string backendName
    )
    {
        var token = TestContext.Current.CancellationToken;
        using var database = new Database();
        var store = new InMemoryDataStore();
        var (unchanged, changed) = (Row(2), Row(3));

        foreach (var row in new[] { Row(2), Row(3) })
        {
            await new HandwrittenRepositories.Memory<GridEntity>(store).InsertAsync(row, token);
        }

        changed.RowState = RowState.Updated;
        changed.AboveId = edit == Edit.MarksRootAbove ? 2 : null;
        unchanged.LinkId = edit == Edit.MarksRootLinked ? 3 : null;
        var added = Row(4);
        added.LinkId = 3;
        added.RowState = RowState.Added;

        var hooks = new SaveHookRegistry().Add<GridEntity>(
            new EditingHook(
                changed,
                () =>
                {
                    if (edit == Edit.AddsRowLinked)
                    {
                        unchanged.Below.Add(added);
                    }
                    else
                    {
                        unchanged.MarkUpdated();
                    }
                }
            )
        );
        IRepositoryCore<GridEntity, int> repository = Enum.Parse<HookBackend>(backendName) switch
        {
            HookBackend.AdoSqlite => database.Ado(hooks),
            HookBackend.EfCoreSqlite => database.Ef(hooks),
            HookBackend.InMemory => new HandwrittenRepositories.Memory<GridEntity>(store, hooks),
            _ => throw new InvalidOperationException($"流さない実装先 {backendName}"),
        };
        GridEntity[] roots = unchangedFirst ? [unchanged, changed] : [changed, unchanged];
        // 足す行を後の根に足したときだけ、同じ保存がその行に届く
        var writesAdded = edit == Edit.AddsRowLinked && !unchangedFirst;

        var result = await repository.SaveAsync(roots, cancellationToken: token);

        result.Count.Should().Be(edit == Edit.AddsRowLinked && !writesAdded ? 1 : 2);
        unchanged.Below.Should().Equal(edit == Edit.AddsRowLinked ? [added] : []);
        changed.Below.Should().BeEmpty();
        added.Below.Should().BeEmpty();
        new[] { unchanged.Link, changed.Link, added.Link }.Should().OnlyContain(row => row == null);
        added.RowState.Should().Be(writesAdded ? RowState.Unchanged : RowState.Added);
    }

    private static GridEntity Row(int id) => new() { RowId = id, Name = $"row {id}" };

    /// <summary>名指しした行の Before で、1 度だけグラフを変えるフック</summary>
    private sealed class EditingHook(GridEntity at, Action edit) : ISaveHook<GridEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            GridEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (ReferenceEquals(entity, at))
            {
                edit();
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            GridEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE grid_rows (row_id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, "
                + "above_id INTEGER REFERENCES grid_rows (row_id), "
                + "link_id INTEGER REFERENCES grid_rows (row_id)); "
                + "INSERT INTO grid_rows (row_id, name) VALUES (2, 'row 2'), (3, 'row 3')"
        )
    {
        public HandwrittenRepositories.Ado<GridEntity> Ado(ISaveHookRegistry hooks) =>
            new(new SqlConnectionFactory(ConnectionString), hooks);

        public HandwrittenRepositories.Ef<GridEntity, GridBackends.GridContext<GridClientRule>> Ef(
            ISaveHookRegistry hooks
        ) => new(ConnectionString, hooks);
    }
}
