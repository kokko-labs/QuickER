using System.Collections.Specialized;
using System.ComponentModel;
using QuickER.Db.UI;
using QuickER.Db.UI.Resources;
using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>同期のダイアログの、選択の引き継ぎ（不変条件 19）・破壊的な変更の知らせ（不変条件 20）・自動の選択（不変条件 27）・止まる変更の知らせ（不変条件 28）・外す制約の知らせ（不変条件 29）の見張り</summary>
internal sealed partial class ImportSyncHarness
{
    private readonly Dictionary<SchemaSyncDialogViewModel, HashSet<string>> _deselected = [];

    /// <summary>差分の項目の選択の変化を覚える（外した変更を足し、入れ直した変更を除く）</summary>
    /// <remarks>
    /// 項目が最初から持つ既定の選択は変化でないので数えない。全解除も、実際に外れた項目だけが変化として届く（待つ追加は
    /// <see cref="MarkWaitingDeselected"/> が足す）。
    /// </remarks>
    private void WatchSelection(SchemaSyncDialogViewModel vm)
    {
        var deselected = new HashSet<string>(StringComparer.Ordinal);
        _deselected[vm] = deselected;
        vm.DiffItems.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
            {
                return;
            }

            foreach (SchemaDiffItem item in e.NewItems!)
            {
                item.PropertyChanged += (_, change) => OnItemChanged(deselected, item, change);
            }
        };
    }

    private static void OnItemChanged(
        HashSet<string> deselected,
        SchemaDiffItem item,
        PropertyChangedEventArgs change
    )
    {
        if (change.PropertyName != nameof(SchemaDiffItem.IsSelected))
        {
            return;
        }

        if (item.IsSelected)
        {
            deselected.Remove(SelectionKey(item));
        }
        else
        {
            deselected.Add(SelectionKey(item));
        }
    }

    /// <summary>全解除の手を覚える（初めから外れている待つ追加も、利用者が外した変更に数える）</summary>
    private void MarkWaitingDeselected(SchemaSyncDialogViewModel vm) =>
        _deselected[vm].UnionWith(vm.DiffItems.Where(i => AwaitedBy(i).Any()).Select(SelectionKey));

    /// <summary>項目が待つ相手の変更（行が宣言する。既定は無し＝自動で選ばれてよい項目が無い）</summary>
    public Func<SchemaDiffItem, IEnumerable<SchemaDiffItem>> AwaitedBy { get; set; } = _ => [];

    /// <summary>利用者が項目 1 つの選択を変える（不変条件 27）</summary>
    /// <remarks>この手の間に選択が変わったほかの項目は、画面が自動で変えたもの。</remarks>
    /// <param name="vm">同期のダイアログ</param>
    /// <param name="item">利用者が触る項目</param>
    /// <param name="selected">選ぶか外すか</param>
    public void Choose(SchemaSyncDialogViewModel vm, SchemaDiffItem item, bool selected)
    {
        var before = vm.DiffItems.ToDictionary(other => other, other => other.IsSelected);
        var deselected = _deselected[vm].ToHashSet(StringComparer.Ordinal);

        item.IsSelected = selected;

        foreach (var other in vm.DiffItems.Where(o => o != item && o.IsSelected != before[o]))
        {
            var key = SelectionKey(other);
            var awaited = AwaitedBy(other).ToList();

            if (!other.IsSelected)
            {
                Violate($"不変条件 27：選択を変えていない項目が自動で外れた: {key}");
            }
            else if (deselected.Contains(key))
            {
                Violate($"不変条件 27：利用者が外した項目が自動で選ばれた: {key}");
            }
            else if (awaited.Count == 0 || awaited.Any(a => !a.IsSelected))
            {
                Violate(
                    $"不変条件 27：待つ相手が全部は選ばれていないのに、項目が自動で選ばれた: {key}"
                );
            }
        }

        CheckObjectsIgnored(vm, "選択");
    }

    /// <summary>同じ変更かを決める鍵（型・説明の中身は入れない。中身が変わっても、外した意思は同じ）</summary>
    private static string SelectionKey(SchemaDiffItem item) =>
        string.Join(
            " | ",
            item.Kind,
            item.TableName,
            item.ColumnName,
            item.ForeignKeyName,
            item.ParentEntity?.TableName,
            string.Join(
                ",",
                item.ForeignKeyColumnPairs.Select(p => $"{p.ParentColumn}>{p.ChildColumn}")
            ),
            item.UniqueConstraintName,
            string.Join(",", item.UniqueConstraintColumns)
        );

    /// <summary>既定で外れている種類（失敗しうるか取り消せない変更・列の並び・案内だけの項目）</summary>
    private static bool IsOffByDefault(SchemaDiffItem item) =>
        item.Kind
            is SchemaDiffKind.AlterColumn
                or SchemaDiffKind.AlterPrimaryKey
                or SchemaDiffKind.DropColumn
                or SchemaDiffKind.DropTable
                or SchemaDiffKind.DropForeignKey
                or SchemaDiffKind.AlterForeignKey
                or SchemaDiffKind.DropUniqueConstraint
                or SchemaDiffKind.AlterUniqueConstraint
                or SchemaDiffKind.ReorderColumns
                or SchemaDiffKind.RebuildTable;

    /// <summary>不変条件 19（取り直した直後の選択は、既定の選択から利用者が外した変更を引いたもの）</summary>
    private void CheckSelectionKept(SchemaSyncDialogViewModel vm, string op)
    {
        foreach (var item in vm.DiffItems)
        {
            var key = SelectionKey(item);
            // 待つ相手がある追加は、相手（既定で外れている変更）が選ばれるまで外れている
            var expected =
                !IsOffByDefault(item) && !AwaitedBy(item).Any() && !_deselected[vm].Contains(key);

            if (item.IsSelected != expected)
            {
                Violate(
                    $"不変条件 19：取り直した後（{op}）の選択が {item.IsSelected}（期待 {expected}）: {key}"
                );
            }
        }
    }

    /// <summary>スクリプトに残る破壊的な変更（<see cref="ExcludedByPlan"/> に宣言した変更を除く）</summary>
    private List<SchemaDiffItem> DestructiveInScript(SchemaSyncDialogViewModel vm) =>
        vm
            .DiffItems.Where(item => item.IsSelected && item.IsDestructive && !ExcludedByPlan(item))
            .ToList();

    /// <summary>計画が外すと行が宣言した変更（既定は無し）</summary>
    public Func<SchemaDiffItem, bool> ExcludedByPlan { get; set; } = _ => false;

    /// <summary>DB が必ず断ると行が宣言した変更（既定は無し）</summary>
    public Func<SchemaDiffItem, bool> RefusedByDatabase { get; set; } = _ => false;

    /// <summary>選んだままの、DB が必ず断る変更の、差分一覧での文</summary>
    private List<string> RefusedInScript(SchemaSyncDialogViewModel vm) =>
        vm
            .DiffItems.Where(item => item.IsSelected && RefusedByDatabase(item))
            .Select(item => item.Description)
            .ToList();

    /// <summary>不変条件 28（止まる変更は要約と詳細の先頭で知らせ、無ければ知らせない）</summary>
    /// <param name="refused">確認を出す前に写した、選んだままの断られる変更</param>
    /// <param name="summary">確認の要約</param>
    /// <param name="details">確認の詳細（無ければ空）</param>
    /// <param name="op">手の名前</param>
    private void CheckStopsNotice(
        IReadOnlyList<string> refused,
        string summary,
        string details,
        string op
    )
    {
        var notice = string.Format(Strings.SchemaSync_StopsSummary, refused.Count);
        var told =
            refused.Count == 0
                ? !summary.Contains(
                    Strings.SchemaSync_StopsSummary.Split("{0}")[1],
                    StringComparison.Ordinal
                )
                : summary.StartsWith(notice, StringComparison.Ordinal);

        if (!told)
        {
            Violate(
                $"不変条件 28：{op}の確認の要約が、止まる変更 {refused.Count} 件と食い違う: {summary}"
            );
        }

        var paragraphs = Paragraphs(details.ReplaceLineEndings("\n").Split('\n'));
        var at = paragraphs.FindIndex(p => p[0] == Strings.SchemaSync_StopsHeader);
        var named =
            at < 0
                ? []
                : Bullets([paragraphs[at]]).Select(line => line.TrimStart(' ', '•')).ToList();

        if (
            !named
                .Order(StringComparer.Ordinal)
                .SequenceEqual(refused.Order(StringComparer.Ordinal))
        )
        {
            Violate(
                $"不変条件 28：{op}の確認の詳細が名指しした止まる変更が食い違う: {string.Join(" / ", named)}"
            );
        }

        if (
            at > 0
            && paragraphs
                .Take(at)
                .Any(p =>
                    p[0] == Strings.SchemaSync_ExecuteConfirmMissing
                    || p[0] == Strings.SchemaSync_ExecuteConfirmRebuildTablesHeader
                    || p[0] == Strings.SchemaSync_ExecuteConfirmDroppedTablesHeader
                    || p[0] == Strings.SchemaSync_ExecuteConfirmDroppedColumnsHeader
                )
        )
        {
            Violate(
                $"不変条件 28：{op}の確認の詳細で、止まる変更が前の同期の一覧か失われるものより後ろにある"
            );
        }
    }

    /// <summary>確認の詳細が、前の同期で外れたままの制約の一覧で始まるか（止まる変更の段落があれば、その次）</summary>
    private static bool StartsWithMissing(string details) =>
        Paragraphs(details.ReplaceLineEndings("\n").Split('\n'))
            .SkipWhile(p => p[0] == Strings.SchemaSync_StopsHeader)
            .FirstOrDefault()
            ?[0] == Strings.SchemaSync_ExecuteConfirmMissing;

    /// <summary>スクリプトが、途中で止まると外れたまま残りうる制約を外すか（DDL を文ごとに確定する方言だけ）</summary>
    private bool Detaches(SchemaSyncDialogViewModel vm) =>
        _providers[vm].Name is DialectNames.MySql or DialectNames.Oracle
        && vm.Restore.SavePlannedCommand.CanExecute(null);

    /// <summary>不変条件 29（外す制約は詳細のいちばん後ろで知らせ、無ければ知らせない）</summary>
    /// <param name="detaches">確認を出す前に写した、制約を外すか</param>
    /// <param name="details">確認の詳細（無ければ空）</param>
    /// <param name="header">知らせの見出し</param>
    /// <param name="op">手の名前</param>
    private void CheckDetachedNotice(bool detaches, string details, string header, string op)
    {
        var paragraphs = Paragraphs(details.ReplaceLineEndings("\n").Split('\n'));
        var at = FindDetached(paragraphs, header);
        var notice = TakeDetached(paragraphs, header);

        if (notice is not null != detaches)
        {
            Violate(
                $"不変条件 29：{op}の確認が外す制約を知らせたかどうかが {notice is not null}（期待 {detaches}）"
            );
        }

        if (notice is null)
        {
            return;
        }

        if (at != paragraphs.Count)
        {
            Violate($"不変条件 29：{op}の確認で、外す制約の知らせがいちばん後ろに無い");
        }

        // 小見出しの件数は、続く行の数と同じ
        var counts = new List<int>();

        foreach (var line in notice)
        {
            if (line.StartsWith("  • ", StringComparison.Ordinal))
            {
                counts[^1]--;
            }
            else
            {
                counts.Add(int.Parse(line[(line.LastIndexOfAny(['（', '(']) + 1)..^2]));
            }
        }

        if (notice.Count == 0 || counts.Exists(rest => rest != 0))
        {
            Violate($"不変条件 29：{op}の確認の、外す制約の小見出しの件数が行の数と違う");
        }
    }

    /// <summary>外す制約の見出しの位置（無ければ -1）</summary>
    private static int FindDetached(List<List<string>> paragraphs, string header) =>
        paragraphs.FindIndex(p => string.Join('\n', p) == header.ReplaceLineEndings("\n"));

    /// <summary>外す制約の見出しと、続く一覧の段落を並びから取り出し、一覧の行を返す（無ければ <c>null</c>）</summary>
    /// <remarks>一覧の段落は、行き先の小見出し（<c>（件数）:</c> か <c>(件数):</c> で終わる行）で始まる。</remarks>
    private static List<string>? TakeDetached(List<List<string>> paragraphs, string header)
    {
        var at = FindDetached(paragraphs, header);

        if (at < 0)
        {
            return null;
        }

        var list = paragraphs
            .Skip(at + 1)
            .TakeWhile(p =>
                p[0].EndsWith("）:", StringComparison.Ordinal)
                || p[0].EndsWith("):", StringComparison.Ordinal)
            )
            .ToList();
        paragraphs.RemoveRange(at, 1 + list.Count);
        return [.. list.SelectMany(p => p)];
    }

    /// <summary>一覧の行の、制約の名指しと定義（付け直さない制約の添え書きを除く）</summary>
    private static IEnumerable<string> DetachedNames(List<string>? list) =>
        (list ?? [])
            .Where(line => line.StartsWith("  • ", StringComparison.Ordinal))
            .Select(line =>
                line.Replace(" (will be ", "（", StringComparison.Ordinal).Split('（')[0]
            );

    /// <summary>不変条件 20（破壊的な変更が残る確認は、いつもそう知らせ、消える表・列を名指しする）</summary>
    /// <param name="destructive">確認を出す前に写した、スクリプトに残る破壊的な変更</param>
    /// <param name="summary">確認の要約</param>
    /// <param name="details">確認の詳細（無ければ空）</param>
    /// <param name="op">手の名前</param>
    private void CheckDestructiveNotice(
        IReadOnlyList<SchemaDiffItem> destructive,
        string summary,
        string details,
        string op
    )
    {
        var told =
            summary.Contains("破壊的な変更", StringComparison.Ordinal)
            || summary.Contains("destructive changes", StringComparison.OrdinalIgnoreCase);

        if (told != destructive.Count > 0)
        {
            Violate(
                $"不変条件 20：{op}の確認の要約が破壊的な変更を知らせたかどうかが {told}（期待 {destructive.Count > 0}）: {summary}"
            );
        }

        var bullets = Bullets(Paragraphs(details.ReplaceLineEndings("\n").Split('\n')))
            .Select(line => line.TrimStart(' ', '•'))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var item in destructive)
        {
            var name = item.Kind switch
            {
                SchemaDiffKind.DropTable => item.TableName,
                SchemaDiffKind.DropColumn => $"{item.TableName} / {item.ColumnName}",
                _ => null,
            };

            if (name is not null && !bullets.Contains(name))
            {
                Violate($"不変条件 20：{op}の確認の詳細が、消える {name} を名指ししていない");
            }
        }
    }
}
