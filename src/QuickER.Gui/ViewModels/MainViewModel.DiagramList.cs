using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;

namespace QuickER.ViewModels;

/// <summary>
/// 左のパネルのタブと、テーブルとリレーションの一覧（並び・絞り込み・図の変化への追従）を担う partial
/// </summary>
/// <remarks>
/// <para>
/// 一覧は図から作る表示で、図・履歴・未保存・図ファイルのどれにも影響しない。
/// </para>
/// <para>
/// 作り直しは <see cref="RefreshDiagramList"/> の 1 か所。図の世代が進んだとき・図を丸ごと置き換えた終わり・
/// 絞り込みかタブかパネルの表示が変わったときに呼ぶ。見えていない一覧は空にして計算しない。
/// </para>
/// </remarks>
public partial class MainViewModel
{
    /// <summary>左のパネルの幅の下限（最初の幅でもある）</summary>
    public const double MinToolboxWidth = PanelVisibilitySettings.DefaultToolboxWidth;

    /// <summary>左のパネルの幅の上限</summary>
    public const double MaxToolboxWidth = 480;

    /// <summary>左のパネルの幅のバッキングフィールド（setter で範囲に収める）</summary>
    private double _toolboxWidth = MinToolboxWidth;

    /// <summary>左のパネルで開いているタブ</summary>
    /// <remarks>状態は GUI 設定へ永続化し、次回起動時に復元する。</remarks>
    [ObservableProperty]
    private ToolboxTab _toolboxTab = ToolboxTab.Tools;

    /// <summary>一覧の絞り込みの文字（テーブルとリレーションで共通。永続化しない）</summary>
    [ObservableProperty]
    private string _diagramListFilter = string.Empty;

    /// <summary>一括更新の終わりに、一覧を作り直すか</summary>
    private bool _diagramListRefreshPending;

    /// <summary>図を丸ごと置き換えている途中か（途中では作り直さず、終わりに 1 回だけ作り直す）</summary>
    private bool _isReplacingDiagramForList;

    /// <summary>見えている一覧を作り直した後に発火する（画面が、図の選択を一覧の行へ映し直す）</summary>
    public event EventHandler? DiagramListRefreshed;

    /// <summary>リレーションの線を画面の中央へ据える要求（倍率は変えない）</summary>
    public event EventHandler<RelationshipViewModel>? ScrollToRelationshipRequested;

    /// <summary>一覧の件数の文（絞り込み中は、出ている件数と全体の件数）</summary>
    public string DiagramListCountText
    {
        get
        {
            var (shown, total) = CountDiagramList();

            return IsDiagramListFiltered
                ? string.Format(Strings.DiagramList_FilteredCount, shown, total)
                : string.Format(Strings.DiagramList_Count, total);
        }
    }

    /// <summary>一覧が空のときの文（行があれば空）</summary>
    public string DiagramListEmptyText
    {
        get
        {
            var (shown, total) = CountDiagramList();

            if (shown > 0)
            {
                return string.Empty;
            }

            return (ToolboxTab, total) switch
            {
                (ToolboxTab.Tables, 0) => Strings.DiagramList_NoTables,
                (ToolboxTab.Tables, _) => Strings.DiagramList_NoMatchingTables,
                (ToolboxTab.Relationships, 0) => Strings.DiagramList_NoRelationships,
                (ToolboxTab.Relationships, _) => Strings.DiagramList_NoMatchingRelationships,
                _ => string.Empty,
            };
        }
    }

    /// <summary>絞り込みの文字があるか（空白だけなら絞り込まない）</summary>
    private bool IsDiagramListFiltered => !string.IsNullOrWhiteSpace(DiagramListFilter);

    /// <summary>テスト専用: 一覧を図全体から作り直した回数</summary>
    internal int DiagramListRefreshCountForTests { get; private set; }

    /// <summary>左のパネルの幅（<see cref="MinToolboxWidth"/> 以上 <see cref="MaxToolboxWidth"/> 以下に収める）</summary>
    /// <remarks>状態は GUI 設定へ永続化し、次回起動時に復元する。</remarks>
    public double ToolboxWidth
    {
        get => _toolboxWidth;
        set =>
            SetProperty(
                ref _toolboxWidth,
                double.IsFinite(value)
                    ? Math.Clamp(value, MinToolboxWidth, MaxToolboxWidth)
                    : MinToolboxWidth
            );
    }

    /// <summary>テーブルの一覧（名前の順。テーブルのタブが見えていない間は空）</summary>
    public ObservableCollection<EntityViewModel> TableListItems { get; } = [];

    /// <summary>リレーションの一覧（親・子の名前の順。リレーションのタブが見えていない間は空）</summary>
    public ObservableCollection<RelationshipListItem> RelationshipListItems { get; } = [];

    /// <summary>タブが変わったら、見えなくなった一覧を空にして、見えた一覧を作る</summary>
    partial void OnToolboxTabChanged(ToolboxTab value) => RefreshDiagramList();

    /// <summary>絞り込みの文字が変わったら、一覧を作り直す</summary>
    partial void OnDiagramListFilterChanged(string value) => RefreshDiagramList();

    /// <summary>図の世代が進んだときに、一覧の作り直しを頼む</summary>
    /// <remarks>
    /// 改名・説明・種別・制約名・列ペア・対象 DBMS の変更と Undo / Redo は、どれも世代を進める。
    /// 図の一括更新と丸ごとの置き換えの中では作り直さず、最外側の終わりに 1 回だけ作り直す。
    /// </remarks>
    private void RequestDiagramListRefresh()
    {
        if (_isReplacingDiagramForList)
        {
            return;
        }

        if (_bulkDiagramUpdateDepth > 0)
        {
            _diagramListRefreshPending = true;

            return;
        }

        RefreshDiagramList();
    }

    /// <summary>図の一括更新の終わりに、頼まれていた作り直しを 1 回だけ行う</summary>
    private void RefreshDiagramListAfterBulkDiagramUpdate()
    {
        if (_diagramListRefreshPending)
        {
            _diagramListRefreshPending = false;
            RefreshDiagramList();
        }
    }

    /// <summary>見えている一覧を今の図から作り直し、見えていない一覧を空にする</summary>
    /// <remarks>
    /// 今の行との違いだけを当てる（<see cref="CandidateListSync.SyncTo"/>）。一覧ごと差し替えると、
    /// 1 か所の改名でスクロールの位置と行のフォーカスが失われる。
    /// </remarks>
    private void RefreshDiagramList()
    {
        var showsTables = IsToolboxVisible && ToolboxTab == ToolboxTab.Tables;
        var showsRelationships = IsToolboxVisible && ToolboxTab == ToolboxTab.Relationships;

        if (!showsTables)
        {
            TableListItems.Clear();
        }

        if (!showsRelationships)
        {
            RelationshipListItems.Clear();
        }

        if (!showsTables && !showsRelationships)
        {
            return;
        }

        DiagramListRefreshCountForTests++;

        // 前後の空白を除くのと一致の判定は、検索（Ctrl+F）と同じ
        var filter = DiagramListFilter?.Trim() ?? string.Empty;

        if (showsTables)
        {
            CandidateListSync.SyncTo(TableListItems, CollectTableListItems(filter));
        }
        else
        {
            CandidateListSync.SyncTo(RelationshipListItems, CollectRelationshipListItems(filter));
        }

        OnPropertyChanged(nameof(DiagramListCountText));
        OnPropertyChanged(nameof(DiagramListEmptyText));
        DiagramListRefreshed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>開いているタブの一覧に出ている件数と、図の全体の件数（ツールのタブは 0）</summary>
    private (int Shown, int Total) CountDiagramList() =>
        ToolboxTab switch
        {
            ToolboxTab.Tables => (TableListItems.Count, Entities.Count),
            ToolboxTab.Relationships => (RelationshipListItems.Count, Relationships.Count),
            _ => (0, 0),
        };

    /// <summary>一覧で選んだテーブルを図で選び、画面の中央へ据えるよう頼む</summary>
    /// <param name="entity">選んだテーブル</param>
    /// <remarks>
    /// 検索のジャンプと同じ道を通す。<see cref="OnEntityClicked"/> を通すと、リレーションの作成モードの間は
    /// 始点・終点の確定になり、一覧で行を選んだだけでリレーションができる。
    /// </remarks>
    public void ChooseTableFromList(EntityViewModel entity)
    {
        SelectSingleEntity(entity);
        ScrollToEntityRequested?.Invoke(this, entity);
    }

    /// <summary>一覧で選んだリレーションを図で選び、画面の中央へ据えるよう頼む</summary>
    /// <param name="relationship">選んだリレーション</param>
    /// <remarks>リレーションの作成モードは続ける。</remarks>
    public void ChooseRelationshipFromList(RelationshipViewModel relationship)
    {
        OnRelationshipClicked(relationship);
        ScrollToRelationshipRequested?.Invoke(this, relationship);
    }

    /// <summary>テーブルの一覧に出すテーブルを、出す順に求める</summary>
    /// <param name="filter">絞り込みの文字（空なら全部）</param>
    private IEnumerable<EntityViewModel> CollectTableListItems(string filter) =>
        Entities
            .Where(entity => MatchesDiagramListFilter(filter, entity.TableName, entity.Description))
            .OrderBy(entity => entity.TableName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entity => entity.TableName, StringComparer.Ordinal);

    /// <summary>リレーションの一覧に出す行を、出す順に求める（今の行は使い回す）</summary>
    /// <param name="filter">絞り込みの文字（空なら全部）</param>
    private List<RelationshipListItem> CollectRelationshipListItems(string filter)
    {
        var current = RelationshipListItems.ToDictionary(item => item.Relationship);
        var defaultNames = ConstraintNames.ResolveForeignKeyNamesById(
            ToDiagramModel(),
            CurrentIdentifierLimit()
        );
        var items = new List<RelationshipListItem>();

        var ordered = Relationships
            .OrderBy(
                relationship => relationship.Source.TableName,
                StringComparer.OrdinalIgnoreCase
            )
            .ThenBy(relationship => relationship.Source.TableName, StringComparer.Ordinal)
            .ThenBy(relationship => relationship.Target.TableName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(relationship => relationship.Target.TableName, StringComparer.Ordinal);

        foreach (var relationship in ordered)
        {
            var isDefaultName = string.IsNullOrWhiteSpace(relationship.ConstraintName);
            var name = isDefaultName
                ? defaultNames.GetValueOrDefault(relationship.Id)
                : relationship.ConstraintName;

            if (
                !MatchesDiagramListFilter(
                    filter,
                    relationship.Source.TableName,
                    relationship.Target.TableName,
                    name
                )
            )
            {
                continue;
            }

            if (!current.TryGetValue(relationship, out var item))
            {
                item = new RelationshipListItem(relationship);
            }

            item.Name = name ?? string.Empty;
            item.IsDefaultName = isDefaultName && item.HasName;
            items.Add(item);
        }

        return items;
    }

    /// <summary>どれかの文字が絞り込みに一致するか（絞り込みが空なら真）</summary>
    /// <param name="filter">絞り込みの文字</param>
    /// <param name="texts">行に出ている文字</param>
    private static bool MatchesDiagramListFilter(string filter, params string?[] texts) =>
        filter.Length == 0
        || texts.Any(text =>
            NameReplacement.FindOccurrences(text, filter, caseSensitive: false).Any()
        );

    /// <summary>図から外れたテーブルを一覧から外す</summary>
    /// <param name="entity">図から外れたテーブル</param>
    private void RemoveFromDiagramList(EntityViewModel entity) => TableListItems.Remove(entity);

    /// <summary>図から外れたリレーションを一覧から外す</summary>
    /// <param name="relationship">図から外れたリレーション</param>
    private void RemoveFromDiagramList(RelationshipViewModel relationship)
    {
        for (var i = RelationshipListItems.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(RelationshipListItems[i].Relationship, relationship))
            {
                RelationshipListItems.RemoveAt(i);
            }
        }
    }
}
