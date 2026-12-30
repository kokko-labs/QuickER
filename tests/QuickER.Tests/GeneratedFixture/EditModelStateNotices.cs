using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>行の状態が変わったら、変わった後の状態で <c>RowState</c> の変更通知が届くかを見る</summary>
/// <remarks>
/// <para>
/// 状態は控えから計算するので、控えを書いた所が通知を出し忘れても、読めば正しい状態が返る。画面は通知でしか読み直さないので、ここで赤にする。
/// </para>
/// <para>
/// 受け入れは 1 行を 1 度で決着させるので、状態の通知は 1 行に 1 回まで。控えを書く順を誤ると、途中の状態（店に無い行の「変更なし」など）が画面へ届く。
/// </para>
/// </remarks>
internal sealed class EditModelStateNotices
{
    private readonly Dictionary<object, string> _states = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, List<string>> _notified = new(
        ReferenceEqualityComparer.Instance
    );

    /// <summary>前に見たときからの状態の通知が正しくない行（初めて見る行は覚えるだけ）</summary>
    /// <param name="rows">画面の全部の行と、その状態の読み口</param>
    /// <param name="settlesOnce">前に見たときからの手が受け入れ 1 回か（状態の通知は 1 行に 1 回まで）</param>
    public IReadOnlyList<string> Wrong(
        IEnumerable<(string Row, object Model, Func<string> State)> rows,
        bool settlesOnce
    )
    {
        var wrong = new List<string>();

        foreach (var (row, model, state) in rows)
        {
            var now = state();

            if (!_states.TryGetValue(model, out var before))
            {
                ((INotifyPropertyChanged)model).PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == "RowState")
                    {
                        if (!_notified.TryGetValue(model, out var states))
                        {
                            _notified[model] = states = [];
                        }

                        states.Add(state());
                    }
                };
            }
            else
            {
                var notified = _notified.GetValueOrDefault(model) ?? [];

                if (now != before && (notified.Count == 0 || notified[^1] != now))
                {
                    wrong.Add($"{row}: {before} → {now} が届いていない");
                }

                if (settlesOnce && notified.Count > 1)
                {
                    wrong.Add(
                        $"{row}: {before} → {string.Join(" → ", notified)} と {notified.Count} 回届いた"
                    );
                }
            }

            _states[model] = now;
        }

        _notified.Clear();
        wrong.Sort(StringComparer.Ordinal);
        return wrong;
    }
}
