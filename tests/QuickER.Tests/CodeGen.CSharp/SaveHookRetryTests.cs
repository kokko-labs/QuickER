using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using QuickER.Runtime;
using QuickER.Runtime.EntityFrameworkCore;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>EF Core の実行戦略がやり直した保存を、フックが前の試行で変えたグラフの形ごとに検証するテストクラス</summary>
/// <remarks>
/// やり直しは、フックを試行のたびに呼ぶ。前の試行のフックが変えた主キー・印・足した行・埋めた外部キーが残ると、次の試行がそれを
/// 始めのグラフと読み、断らずに別の行へ書くか、足した行を 2 度書く。保存をやり直すのは EF Core 版だけ（ほかの実装先は、
/// 1 回の保存で Before を 1 度だけ聞く）。
/// </remarks>
public sealed partial class SaveHookRetryTests(ITestOutputHelper output)
{
    /// <summary>フックの手（根 3 のフックが、試行のたびに根 2 に行う。採番だけは根 2 自身のフック）</summary>
    public enum Edit
    {
        /// <summary>Before が根 2 の主キーを、ほかの行のキー 9 に変え、聞く段で一時的に失敗する</summary>
        RekeysBefore,

        /// <summary>After が根 2 の主キーを、ほかの行のキー 9 に変え、COMMIT で一時的に失敗する</summary>
        RekeysAfter,

        /// <summary>After が根 2 の印を外し、COMMIT で一時的に失敗する</summary>
        UnmarksAfter,

        /// <summary>Before が根 2 の下に、試行ごとの新しい行を足し、COMMIT で一時的に失敗する</summary>
        AddsRowBefore,

        /// <summary>Before が新しい根 2 に、試行ごとのキーを採番し、COMMIT で一時的に失敗する</summary>
        AssignsKeyBefore,
    }

    /// <summary>行：フックの手・根 2 の始めの状態・一時的な失敗の回数（<see cref="Always"/> は最後まで失敗する）・期待（答え・DB の行・手元の行）</summary>
    public static TheoryData<Edit, RowState, int, string> Rows { get; } =
        new()
        {
            {
                Edit.RekeysBefore,
                RowState.Updated,
                1,
                "refused [2=row 2@- 3=row 3@- 9=other@-] <2@-/Updated 3@-/Updated>"
            },
            {
                Edit.RekeysBefore,
                RowState.Removed,
                1,
                "refused [2=row 2@- 3=row 3@- 9=other@-] <2@-/Removed 3@-/Updated>"
            },
            {
                Edit.RekeysBefore,
                RowState.Unchanged,
                1,
                "refused [2=row 2@- 3=row 3@- 9=other@-] <2@-/Unchanged 3@-/Updated>"
            },
            {
                Edit.RekeysBefore,
                RowState.Updated,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Updated 3@-/Updated>"
            },
            {
                Edit.RekeysBefore,
                RowState.Removed,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Removed 3@-/Updated>"
            },
            {
                Edit.RekeysBefore,
                RowState.Unchanged,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Unchanged 3@-/Updated>"
            },
            {
                Edit.RekeysAfter,
                RowState.Updated,
                1,
                "failed SaveRefusedException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Updated 3@-/Updated>"
            },
            {
                Edit.RekeysAfter,
                RowState.Removed,
                1,
                "failed SaveRefusedException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Removed 3@-/Updated>"
            },
            {
                Edit.RekeysAfter,
                RowState.Unchanged,
                1,
                "saved 1 [2=row 2@- 3=new 3@- 9=other@-] <9@-/Unchanged 3@-/Unchanged>"
            },
            {
                Edit.RekeysAfter,
                RowState.Removed,
                Always,
                "failed SaveRefusedException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Removed 3@-/Updated>"
            },
            {
                Edit.RekeysAfter,
                RowState.Unchanged,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Unchanged 3@-/Updated>"
            },
            {
                Edit.UnmarksAfter,
                RowState.Updated,
                1,
                "saved 2 [2=new 2@- 3=new 3@- 9=other@-] <2@-/Unchanged 3@-/Unchanged>"
            },
            {
                Edit.UnmarksAfter,
                RowState.Removed,
                1,
                "saved 2 [3=new 3@- 9=other@-] <2@-/Unchanged 3@-/Unchanged>"
            },
            {
                Edit.UnmarksAfter,
                RowState.Added,
                1,
                "saved 3 [2=row 2@- 3=new 3@- 5=new 2@- 6=below@5 9=other@-] <5@-/Unchanged(6@5/Unchanged) 3@-/Unchanged>"
            },
            // 足した行を書くのに手元のコレクションへ残さないのは、やり直しの無い保存と同じ（EF Core 版の既知の答え）
            {
                Edit.AddsRowBefore,
                RowState.Updated,
                1,
                "saved 3 [2=new 2@- 3=new 3@- 9=other@- 12=added 2@2] <2@-/Unchanged 3@-/Unchanged>"
            },
            {
                Edit.AddsRowBefore,
                RowState.Unchanged,
                1,
                "saved 2 [2=row 2@- 3=new 3@- 9=other@- 12=added 2@2] <2@-/Unchanged(12@2/Unchanged) 3@-/Unchanged>"
            },
            {
                Edit.AddsRowBefore,
                RowState.Unchanged,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <2@-/Unchanged(13@-/Added) 3@-/Updated>"
            },
            {
                Edit.AssignsKeyBefore,
                RowState.Added,
                1,
                "saved 3 [2=row 2@- 3=new 3@- 6=below@12 9=other@- 12=new 2@-] <12@-/Unchanged(6@12/Unchanged) 3@-/Unchanged>"
            },
            {
                Edit.AssignsKeyBefore,
                RowState.Added,
                Always,
                "failed RetryLimitExceededException [2=row 2@- 3=row 3@- 9=other@-] <13@-/Added(6@-/Added) 3@-/Updated>"
            },
        };

    /// <summary>最後の試行まで失敗する回数</summary>
    private const int Always = 9;

    [Theory(
        DisplayName = "[Save フック] EF Core のやり直しは、前の試行のフックが変えたグラフでなく、始めのグラフから始める"
    )]
    [MemberData(nameof(Rows))]
    public async Task Save_StartsEveryAttemptFromTheGivenGraph(
        Edit edit,
        RowState state,
        int failures,
        string expected
    )
    {
        using var database = new Database();
        var target = new GridEntity
        {
            RowId = state == RowState.Added ? 5 : 2,
            Name = state is RowState.Added or RowState.Updated ? "new 2" : "row 2",
            RowState = state,
        };
        var asker = new GridEntity
        {
            RowId = 3,
            Name = "new 3",
            RowState = RowState.Updated,
        };

        if (state == RowState.Added)
        {
            target.Below.Add(
                new GridEntity
                {
                    RowId = 6,
                    Name = "below",
                    RowState = RowState.Added,
                }
            );
        }

        var failure = new TransientFailures(failures);
        var hook = new RepeatingHook(edit, target, asker, failure);
        var repository = database.Ef(
            new SaveHookRegistry().Add<GridEntity>(hook),
            edit == Edit.RekeysBefore ? new TransientFailures(0) : failure
        );
        string answer;

        try
        {
            var result = await repository.SaveAsync(
                // 足した行に同じ保存が届くように、足すフックの行を先に並べる
                edit == Edit.AddsRowBefore
                    ? [asker, target]
                    : [target, asker],
                cancellationToken: TestContext.Current.CancellationToken
            );
            answer = $"saved {result.Count}";
        }
        catch (InvalidOperationException ex)
            when (ex.Message.Contains("changed the primary key", StringComparison.Ordinal))
        {
            answer = "refused";
        }
        catch (Exception ex)
        {
            answer = $"failed {ex.GetType().Name}";
        }

        var actual =
            $"{answer} [{string.Join(' ', database.Rows())}] <{Text(target)} {Text(asker)}>";
        output.WriteLine($"{edit}｜{state}｜{failures}｜{actual}");
        actual.Should().Be(expected);
    }

    private static string Text(GridEntity row) =>
        $"{row.RowId}@{row.AboveId?.ToString() ?? "-"}/{row.RowState}"
        + (row.Below.Count == 0 ? "" : $"({string.Join(' ', row.Below.Select(Text))})");

    /// <summary>試行のたびに同じ手を入れるフック</summary>
    private sealed class RepeatingHook(
        Edit edit,
        GridEntity target,
        GridEntity asker,
        TransientFailures failures
    ) : ISaveHook<GridEntity>
    {
        private int _attempts;

        public Task<SaveHookDecision> BeforeSaveAsync(
            GridEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        )
        {
            if (edit == Edit.AssignsKeyBefore && ReferenceEquals(entity, target))
            {
                target.RowId = 10 + ++_attempts;
            }

            if (ReferenceEquals(entity, asker))
            {
                switch (edit)
                {
                    case Edit.RekeysBefore:
                        target.RowId = 9;
                        failures.Next();
                        break;
                    case Edit.AddsRowBefore:
                        _attempts++;
                        target.Below.Add(
                            new GridEntity
                            {
                                RowId = 10 + _attempts,
                                Name = $"added {_attempts}",
                                RowState = RowState.Added,
                            }
                        );
                        break;
                }
            }

            return Task.FromResult(SaveHookDecision.Proceed);
        }

        public Task AfterSaveAsync(
            GridEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (ReferenceEquals(entity, asker))
            {
                switch (edit)
                {
                    case Edit.RekeysAfter:
                        target.RowId = 9;
                        break;
                    case Edit.UnmarksAfter:
                        target.MarkUnchanged();
                        break;
                }
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>テストが起こす一時的な失敗（<see cref="RetryingStrategy"/> だけがやり直す）</summary>
    private sealed class TransientFailure() : Exception("transient");

    /// <summary>始めの何回かだけ、一時的に失敗する</summary>
    private sealed class TransientFailures(int count) : DbTransactionInterceptor
    {
        private int _left = count;

        public void Next()
        {
            if (_left-- > 0)
            {
                throw new TransientFailure();
            }
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            Next();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class RetryingStrategy(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 2, TimeSpan.FromMilliseconds(1))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientFailure;
    }

    private sealed class RetryingRepository(
        IDbContextFactory<GridBackends.GridContext<GridClientRule>> contexts,
        ISaveHookRegistry hooks
    )
        : EfCoreRepositoryCore<GridEntity, int, GridBackends.GridContext<GridClientRule>>(
            contexts,
            hooks
        );

    private sealed class Contexts(string connectionString, IInterceptor interceptor)
        : IDbContextFactory<GridBackends.GridContext<GridClientRule>>
    {
        public GridBackends.GridContext<GridClientRule> CreateDbContext() =>
            new(
                new DbContextOptionsBuilder<GridBackends.GridContext<GridClientRule>>()
                    .UseSqlite(
                        connectionString,
                        sqlite =>
                            sqlite.ExecutionStrategy(dependencies => new RetryingStrategy(
                                dependencies
                            ))
                    )
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(interceptor)
                    .Options
            );
    }

    private sealed class Database()
        : GridDatabase(
            "CREATE TABLE grid_rows (row_id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, "
                + "above_id INTEGER REFERENCES grid_rows (row_id), "
                + "link_id INTEGER REFERENCES grid_rows (row_id)); "
                + "INSERT INTO grid_rows (row_id, name) VALUES (2, 'row 2'), (3, 'row 3'), (9, 'other')"
        )
    {
        public RetryingRepository Ef(ISaveHookRegistry hooks, IInterceptor interceptor) =>
            new(new Contexts(ConnectionString, interceptor), hooks);

        public IReadOnlyList<string> Rows() =>
            Query(
                "SELECT row_id || '=' || name || '@' || COALESCE(above_id, '-') FROM grid_rows ORDER BY row_id",
                reader => reader.GetString(0)
            );
    }
}
