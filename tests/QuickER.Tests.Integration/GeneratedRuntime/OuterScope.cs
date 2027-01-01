using System;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>保存を <see cref="TransactionScope"/> で囲む形（<see cref="OuterTransaction"/>）を流す</summary>
internal static class OuterScope
{
    /// <summary>時間切れの囲みの長さ（この間に書き込みが終わり、残りを待つ）</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>囲みの中で書き込みを流し、囲みを閉じてから答えを返す</summary>
    /// <param name="outer">囲み</param>
    /// <param name="write">書き込み</param>
    /// <param name="cancellationToken">取り消し</param>
    /// <param name="whileOpen">書き込みの後、囲みを閉じる前に呼ぶ手</param>
    public static async Task<T> RunAsync<T>(
        OuterTransaction outer,
        Func<Task<T>> write,
        CancellationToken cancellationToken,
        Action? whileOpen = null
    )
    {
        switch (outer)
        {
            case OuterTransaction.None:
                var answer = await write();
                whileOpen?.Invoke();
                return answer;
            case OuterTransaction.Completed or OuterTransaction.RolledBack:
                return await InScopeAsync(
                    TransactionScopeOption.Required,
                    outer == OuterTransaction.Completed
                );
            case OuterTransaction.RequiresNew or OuterTransaction.Suppressed:
                using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
                {
                    return await InScopeAsync(
                        outer == OuterTransaction.RequiresNew
                            ? TransactionScopeOption.RequiresNew
                            : TransactionScopeOption.Suppress,
                        completes: true
                    );
                }
            case OuterTransaction.TimedOut:
                return await InTimedScopeAsync();
            case OuterTransaction.InnerTimedOut:
                using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
                {
                    return await InTimedScopeAsync();
                }
            case OuterTransaction.InnerAbandoned:
                using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
                {
                    return await InScopeAsync(TransactionScopeOption.Required, completes: false);
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(outer));
        }

        async Task<T> InScopeAsync(TransactionScopeOption option, bool completes)
        {
            using var scope = new TransactionScope(option, TransactionScopeAsyncFlowOption.Enabled);
            var answer = await write();
            whileOpen?.Invoke();

            if (completes)
            {
                scope.Complete();
            }

            return answer;
        }

        async Task<T> InTimedScopeAsync()
        {
            using var scope = new TransactionScope(
                TransactionScopeOption.Required,
                Timeout,
                TransactionScopeAsyncFlowOption.Enabled
            );
            var ended = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Transaction.Current!.TransactionCompleted += (_, _) => ended.TrySetResult();
            var answer = await write();
            whileOpen?.Invoke();
            await ended.Task.WaitAsync(TimeSpan.FromMinutes(1), cancellationToken);
            return answer;
        }
    }
}
