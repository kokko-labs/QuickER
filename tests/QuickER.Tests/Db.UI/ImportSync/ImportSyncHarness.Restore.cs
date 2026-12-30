using System.Text;
using QuickER.Db.UI;
using QuickER.Db.UI.Resources;
using QuickER.Gui.Abstractions;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>止まった同期の後の手（元に戻す・一覧から外す・戻す SQL の保存）と、その不変条件</summary>
internal sealed partial class ImportSyncHarness
{
    /// <summary>帯の「元に戻す」を押す（止めた取込か実行器なら最中のまま返る。不変条件 23・25・26 を終わった後に見る）</summary>
    public Task RestoreAsync(SchemaSyncDialogViewModel vm) => Track(RestoreCoreAsync(vm));

    /// <summary>名前が <paramref name="constraint"/> の行を一覧から外す（不変条件 26）</summary>
    public void Dismiss(SchemaSyncDialogViewModel vm, string constraint)
    {
        var provider = _providers[vm];
        var before = (
            Counts(),
            provider.Executor.Calls,
            provider.Importer.Calls,
            _closes[vm].Count
        );
        var rows = vm.Restore.Rows.Count;

        vm.Restore.DismissCommand.Execute(
            vm.Restore.Rows.Single(row => row.Missing.Constraint.Name == constraint)
        );

        if (
            before
            != (Counts(), provider.Executor.Calls, provider.Importer.Calls, _closes[vm].Count)
        )
        {
            Violate("不変条件 26：一覧から外しただけで、DB に触れたか、知らせを出したか、閉じた");
        }

        if (vm.Restore.Rows.Count != rows - 1 || vm.Restore.HasMissing != rows > 1)
        {
            Violate("不変条件 25：一覧から外した行だけが消えなかった");
        }

        if (!_dismissed.TryGetValue(vm, out var names))
        {
            _dismissed[vm] = names = new HashSet<string>(StringComparer.Ordinal);
        }

        names.Add(constraint);
    }

    /// <summary>戻す SQL を <paramref name="path"/> へ保存し、先頭のコメントと本文に分けて返す</summary>
    /// <param name="vm">同期のダイアログの VM</param>
    /// <param name="path">選ぶ保存先（null＝保存先の選択を取り消す）</param>
    /// <param name="isBeforeSync">これから流す同期の分か（偽なら、外れたままの制約の分）</param>
    /// <returns>先頭のコメントと本文（書かなければ null）</returns>
    public (string Header, string Body)? SaveRestore(
        SchemaSyncDialogViewModel vm,
        string? path,
        bool isBeforeSync
    )
    {
        var provider = _providers[vm];
        var command = isBeforeSync ? vm.Restore.SavePlannedCommand : vm.Restore.SaveMissingCommand;
        var before = Counts();
        var calls = (provider.Executor.Calls, provider.Importer.Calls, _closes[vm].Count);
        var state = (vm.ScriptPreview, vm.Restore.Rows.Count, vm.DiffItems.Count);
        var picks = Files.SaveDialogCallCount;
        var enabled = command.CanExecute(null);
        var bytes = ReadOrNull(path);
        Files.SaveResult = path is null ? null : new FileDialogResult(path, 1);

        command.Execute(null);

        if (
            calls != (provider.Executor.Calls, provider.Importer.Calls, _closes[vm].Count)
            || state != (vm.ScriptPreview, vm.Restore.Rows.Count, vm.DiffItems.Count)
        )
        {
            Violate("不変条件 26：戻す SQL の保存が、DB に触れたか、画面を変えたか、閉じた");
        }

        if (Files.SaveDialogCallCount - picks != (enabled ? 1 : 0))
        {
            Violate("不変条件 26：戻す SQL の保存先を選ばせた回数が、ボタンの有効・無効と食い違う");
        }

        var after = Counts();
        var saved = after.Information - before.Information;
        var attempted = enabled && path is not null;

        if (
            after with { Information = before.Information, Error = before.Error } != before
            || saved + after.Error - before.Error != (attempted ? 1 : 0)
        )
        {
            Violate("不変条件 18：戻す SQL の保存の終端の通知が、書いたかどうかと食い違う");
        }

        if (saved == 0)
        {
            if (!Same(bytes, ReadOrNull(path)))
            {
                Violate("不変条件 18：保存しなかったのに、選んだ場所のファイルが変わった");
            }

            return null;
        }

        var file = ReadOrNull(path)!;
        var preamble = Encoding.UTF8.GetPreamble();

        if (!file.AsSpan().StartsWith(preamble))
        {
            Violate("不変条件 17：保存した戻す SQL に BOM が無い");
        }

        var text = Encoding.UTF8.GetString(file).TrimStart('\uFEFF');
        var boundary = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        if (
            boundary < 0
            || text[..boundary]
                .Split("\r\n")
                .Any(line => !line.StartsWith("--", StringComparison.Ordinal))
        )
        {
            Violate("不変条件 17：戻す SQL の最初の空行より前に -- で始まらない行がある");
            return (text, string.Empty);
        }

        return (text[..boundary], text[(boundary + 4)..]);
    }

    private async Task RestoreCoreAsync(SchemaSyncDialogViewModel vm)
    {
        var provider = _providers[vm];
        var before = Counts();
        var executorCalls = provider.Executor.Calls;
        var importCalls = provider.Importer.Calls;
        var closes = _closes[vm].Count;
        var blocked = vm.IsBusy || !vm.Restore.HasMissing;
        var listed = string.Concat(vm.Restore.Rows.Select(row => row.Name));

        await vm.Restore.RestoreCommand.ExecuteAsync(null);

        var after = Counts();
        var ran = provider.Executor.Calls - executorCalls;
        var results =
            (after.Error - before.Error)
            + (after.ErrorDetails - before.ErrorDetails)
            + (after.Information - before.Information);

        if (blocked && (ran != 0 || provider.Importer.Calls != importCalls || after != before))
        {
            Violate("不変条件 26：一覧が空か最中なのに、「元に戻す」の手が進んだ");
        }

        if (!blocked)
        {
            _allowedExecutorCalls[vm] = _allowedExecutorCalls.GetValueOrDefault(vm) + ran;
            TrackUnchecked(vm, stopped: false);

            if (
                results != 1
                || after.Warning + after.WarningDetails != before.Warning + before.WarningDetails
            )
            {
                Violate(
                    $"不変条件 23：「元に戻す」の結果の知らせが {results} 件（ちょうど 1 件のはず）"
                );
            }

            CheckDismissedNotRestored(vm, executorCalls, listed);
        }

        if (_closes[vm].Count != closes)
        {
            Violate("不変条件 26：「元に戻す」がダイアログを閉じた");
        }

        CheckClearedAfterFailedRefresh(vm, "元に戻す");
    }

    /// <summary>不変条件 25（一覧から外したままの制約を付ける文を流さない）</summary>
    /// <param name="vm">同期のダイアログの VM</param>
    /// <param name="firstCall">「元に戻す」の最初の実行器の呼び出しの番号</param>
    /// <param name="listed">戻す前に見せた一覧（ここに在る名前は、また外れて改めて出たもの）</param>
    private void CheckDismissedNotRestored(
        SchemaSyncDialogViewModel vm,
        int firstCall,
        string listed
    )
    {
        foreach (var name in _dismissed.GetValueOrDefault(vm) ?? [])
        {
            if (
                !listed.Contains(name, StringComparison.Ordinal)
                && _providers[vm]
                    .Executor.Scripts.Skip(firstCall)
                    .Any(script => script.Contains(name, StringComparison.OrdinalIgnoreCase))
            )
            {
                Violate($"不変条件 25：一覧から外した {name} を付ける文を流した");
            }
        }
    }

    /// <summary>不変条件 26（承知していない実行器の呼び出しが無い）</summary>
    private void CheckExecutorCalls(SchemaSyncDialogViewModel vm)
    {
        if (_providers[vm].Executor.Calls != _allowedExecutorCalls.GetValueOrDefault(vm))
        {
            Violate("不変条件 26：実行の確認にも「元に戻す」にも依らずに実行器を呼んだ");
        }
    }

    /// <summary>止まった後に DB を読めたかを控える（読めない間は、閉じる前に聞くはず）</summary>
    /// <param name="vm">同期のダイアログの VM</param>
    /// <param name="stopped">いま同期が止まったか</param>
    private void TrackUnchecked(SchemaSyncDialogViewModel vm, bool stopped)
    {
        if (!_providers[vm].Importer.LastFailed)
        {
            _unchecked.Remove(vm);
        }
        else if (stopped && vm.Restore.CanWriteRestoreSql)
        {
            _unchecked.Add(vm);
        }
    }
}
