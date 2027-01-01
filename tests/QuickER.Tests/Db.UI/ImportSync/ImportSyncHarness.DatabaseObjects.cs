using System.Reflection;
using System.Text;
using QuickER.Db.UI;
using QuickER.Db.UI.Resources;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestDoubles;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>
/// データベースにだけある物の一覧が、同期の差分・計画・スクリプトへ影響しないこと（不変条件 30）と、画面のどこに出るか（不変条件 31）の見張り
/// </summary>
internal sealed partial class ImportSyncHarness
{
    private static readonly MethodInfo Clone = typeof(object).GetMethod(
        nameof(MemberwiseClone),
        BindingFlags.Instance | BindingFlags.NonPublic
    )!;

    /// <summary>同期のダイアログを作ったときの入力（同じ入力の控えのダイアログを作るため）</summary>
    private readonly Dictionary<
        SchemaSyncDialogViewModel,
        (
            DbConnectionSettings Settings,
            IReadOnlyList<Entity> Target,
            IReadOnlyList<Relationship> Relationships,
            string? TableSchema
        )
    > _inputs = [];

    /// <summary>不変条件 30（取込の結果の一覧だけを、読めなかった・無い・在るに替えても、同期の中身が同じ）</summary>
    /// <remarks>
    /// 直近の取込の結果と今の選択から、一覧だけが違う控えのダイアログを 3 つ作り、中身を比べる。今のダイアログとは別に作るので、
    /// 行の数える回数（取込・スクリプトの組み立て・モーダル）には入らない。
    /// </remarks>
    private void CheckObjectsIgnored(SchemaSyncDialogViewModel vm, string when)
    {
        var importer = _providers[vm].Importer;

        if (vm.IsBusy || importer.LastFailed || importer.LastResult is not { } live)
        {
            return;
        }

        var unread = DescribeWith(vm, live, null);
        var none = DescribeWith(vm, live, []);
        var listed = DescribeWith(vm, live, [.. live.Entities.Select(EveryObjectOf)]);

        if (unread.Text != none.Text || none.Text != listed.Text)
        {
            Violate(
                $"不変条件 30：一覧の有無で同期の中身が変わった（{when}）\n読めなかった：\n{unread.Text}\n無い：\n{none.Text}\n在る：\n{listed.Text}"
            );
        }

        // 控えが空のまま比べて緑になるのを防ぐ
        if (vm.HasDiff && !none.Text.Contains(vm.ScriptPreview, StringComparison.Ordinal))
        {
            Violate(
                $"不変条件 30：控えのダイアログのスクリプトが、今のダイアログと違う（{when}）\n控え：\n{none.Text}\n今：\n{vm.ScriptPreview}"
            );
        }

        CheckObjectsAppended(none, unread, listed, when);
    }

    /// <summary>不変条件 31 の実行の確認の側（一覧は詳細のいちばん後ろだけに付き、要約と前の知らせを変えない）</summary>
    private void CheckObjectsAppended(
        ShadowSync none,
        ShadowSync unread,
        ShadowSync listed,
        string when
    )
    {
        var summaries = new[] { none.Summary, unread.Summary, listed.Summary };
        var head =
            none.Details.Length == 0
                ? string.Empty
                : none.Details + Environment.NewLine + Environment.NewLine;
        var isListed = listed.Details != none.Details;

        if (
            summaries.Distinct().Count() != 1
            || none.Details != WithoutTableObjects(none.Details)
            || (
                isListed
                && !listed.Details.StartsWith(head + TableObjectsHead, StringComparison.Ordinal)
            )
            || unread.Details
                != (isListed ? head + Strings.SchemaSync_TableObjectsUnread : none.Details)
        )
        {
            Violate(
                $"不変条件 31：実行の確認の、変えるテーブルの設定の出し方が違う（{when}）\n無い：\n{none.Details}\n読めなかった：\n{unread.Details}\n在る：\n{listed.Details}"
            );
        }
    }

    /// <summary>不変条件 31 の止まった後の側（付けてよいときだけ、詳細のいちばん後ろに付く）</summary>
    /// <param name="allowed">実行器が断り、DB を読み直せたか</param>
    /// <param name="details">止まった後に出た知らせの詳細（出た順）</param>
    private void CheckStoppedTableObjects(bool allowed, IReadOnlyList<string> details)
    {
        for (var i = 0; i < details.Count; i++)
        {
            // 2 件目は「元に戻す」の結果で、何が付かなかったかだけを知らせる
            if (details[i] != WithoutTableObjects(details[i]) && (!allowed || i > 0))
            {
                Violate(
                    $"不変条件 31：止まった同期の、付けない知らせに、変えるテーブルの設定を付けた: {details[i]}"
                );
            }
        }
    }

    /// <summary>一覧の見出しの、数の前まで</summary>
    private static string TableObjectsHead => Strings.SchemaSync_TableObjectsHeader.Split("{0}")[0];

    /// <summary>詳細から、変えるテーブルの設定の一覧（読めなかった知らせを含む）から後ろを除く</summary>
    private static string WithoutTableObjects(string details)
    {
        var at = new[] { TableObjectsHead, Strings.SchemaSync_TableObjectsUnread }
            .Select(text => details.IndexOf(text, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .DefaultIfEmpty(details.Length)
            .Min();

        return details[..at].TrimEnd('\r', '\n');
    }

    /// <summary>一覧を差し替えた取込の結果で控えのダイアログを作り、初めの選択・今の選択のスクリプト・保存の確認の文と、実行の確認を書く</summary>
    private ShadowSync DescribeWith(
        SchemaSyncDialogViewModel vm,
        SchemaImportResult live,
        IReadOnlyList<SchemaTableObjects>? objects
    )
    {
        // 取込の結果の項目を写し落とさないよう、丸ごと写してから一覧だけを替える
        var result = (SchemaImportResult)Clone.Invoke(live, null)!;
        typeof(SchemaImportResult)
            .GetProperty(nameof(SchemaImportResult.DatabaseObjects))!
            .SetValue(result, objects);

        var (settings, target, relationships, tableSchema) = _inputs[vm];
        var dialogs = new StubDialogService { ConfirmResult = false };
        var shadow = new SchemaSyncDialogViewModel(
            new ImportSyncProvider(
                _providers[vm].Dialect,
                new ImportSyncImporter(result),
                new ImportSyncExecutor()
            ),
            settings,
            tableSchema,
            target,
            relationships,
            _ => { },
            dialogs,
            new RecordingFileDialogService()
        );
        var refreshed = shadow.RefreshCommand.ExecuteAsync(null);

        if (!refreshed.IsCompletedSuccessfully)
        {
            throw new InvalidOperationException("偽の取込は待たずに終わる", refreshed.Exception);
        }

        var text = new StringBuilder().AppendLine(shadow.StatusMessage);

        foreach (var item in shadow.DiffItems)
        {
            text.AppendLine(
                $"{SelectionKey(item)} | {item.Description} | {item.IsSelected} | {item.IsSelectable} | {item.Holds.Count}"
            );
        }

        // 待つ追加は相手を選ぶと続けて選ばれるので、今の選択へそろうまで 2 回当てる
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (
                var (item, current) in shadow
                    .DiffItems.Zip(vm.DiffItems)
                    .Where(pair => pair.First.IsSelectable)
            )
            {
                item.IsSelected = current.IsSelected;
            }
        }

        text.AppendLine(shadow.StatusMessage).AppendLine(shadow.ScriptPreview);

        // 確認の文が、計画の警告・止まる変更・消える物・外す制約の全部を持つ
        shadow.SaveScriptCommand.Execute(null);

        foreach (var message in dialogs.WarningConfirmMessages)
        {
            text.AppendLine(message);
        }

        foreach (var (message, saved, _) in dialogs.WarningConfirmDetailsMessages)
        {
            text.AppendLine(message).AppendLine(saved);
        }

        var (simple, detailed) = (
            dialogs.WarningConfirmMessages.Count,
            dialogs.WarningConfirmDetailsMessages.Count
        );
        // 確認を断るので、実行器は呼ばない
        shadow.ExecuteCommand.Execute(null);
        var (summary, details, _) = dialogs
            .WarningConfirmDetailsMessages.Skip(detailed)
            .SingleOrDefault();

        return new ShadowSync(
            text.ToString(),
            summary ?? dialogs.WarningConfirmMessages.Skip(simple).SingleOrDefault(),
            details ?? string.Empty
        );
    }

    /// <summary>控えのダイアログの中身</summary>
    /// <param name="Text">差分・初めの選択・スクリプト・保存の確認の文</param>
    /// <param name="Summary">実行の確認の要約（流すスクリプトが無ければ <c>null</c>）</param>
    /// <param name="Details">実行の確認の詳細（無ければ空）</param>
    private sealed record ShadowSync(string Text, string? Summary, string Details);

    /// <summary>どの種類の物も、どの印も持つ表</summary>
    private static SchemaTableObjects EveryObjectOf(Entity table)
    {
        string[] columns = [.. table.Columns.Select(column => column.Name)];

        return new SchemaTableObjects(
            table,
            [
                .. Enum.GetValues<DatabaseObjectKind>()
                    .Select(kind => new DatabaseObject
                    {
                        Kind = kind,
                        Name = kind == DatabaseObjectKind.ColumnDefault ? null : $"{kind}_x",
                        Columns = columns,
                        IsUnique = kind == DatabaseObjectKind.Index,
                        IsPartial = true,
                        HasExpression = true,
                        IsDisabled = true,
                        OtherTable =
                            kind == DatabaseObjectKind.InboundForeignKey ? "other.Lines" : null,
                    }),
            ]
        );
    }
}
