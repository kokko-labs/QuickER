using CommunityToolkit.Mvvm.Input;
using QuickER.Services;

namespace QuickER.ViewModels;

/// <summary>
/// エンティティ検索（Ctrl+F オーバーレイ）の状態とコマンドを担う partial
/// </summary>
/// <remarks>
/// <para>
/// テーブル名・カラム名の部分一致で絞り込み、一致した箇所 1 つを結果 1 件として並べる。
/// 最初の一致箇所へ即座に視点移動＋選択する。Enter で次の一致箇所へ巡回、Esc で閉じる。
/// </para>
/// <para>
/// 視点移動そのものは <see cref="ScrollToEntityRequested"/> で View（コードビハインド）へ委譲する。
/// スクロールオフセットとビューポート実寸を持つのは View 側のため、座標適用はそこで行う。
/// </para>
/// </remarks>
public partial class MainViewModel
{
    /// <summary>検索オーバーレイの表示状態のバッキングフィールド</summary>
    private bool _isSearchOverlayVisible;

    /// <summary>検索クエリのバッキングフィールド（setter で絞り込みを実行する）</summary>
    private string _searchQuery = string.Empty;

    /// <summary>大文字小文字を区別するかのバッキングフィールド（setter で絞り込みを実行する）</summary>
    private bool _isSearchCaseSensitive;

    /// <summary>検索結果のバッキングフィールド（変えるときは一覧ごと差し替える）</summary>
    private IReadOnlyList<EntitySearchResult> _searchResults = [];

    /// <summary>現在フォーカスしている検索結果のインデックス（未確定・0 件時は -1）</summary>
    private int _currentMatchIndex = -1;

    /// <summary>フォーカス中の検索結果を、選択と視点移動で利用者に見せたか</summary>
    /// <remarks>
    /// 取り除き・取り直しは視点を動かさないので、フォーカスが別の結果へ移ると偽になる。
    /// 偽の間の「次へ」は、進まずにその結果を見せる（見せないまま飛ばさない）。
    /// </remarks>
    private bool _isCurrentMatchShown;

    /// <summary>一括更新の終わりに、検索結果の変更をまとめて通知するか</summary>
    private bool _searchNotificationPending;

    /// <summary>検索結果の一覧の差し替えを通知している途中か（<see cref="NotifySearchResultsReplaced"/>）</summary>
    private bool _isNotifyingSearchResults;

    /// <summary>一括更新の終わりに、検索結果を取り直すか</summary>
    private bool _searchRefreshPending;

    /// <summary>テスト専用: 検索結果を図全体から取り直した回数</summary>
    internal int SearchScanCountForTests { get; private set; }

    /// <summary>指定エンティティへ視点移動するよう View（コードビハインド）へ要求するイベント</summary>
    /// <remarks>現在の倍率を保ったまま該当エンティティをビューポート中央へ据える処理は View 側が行う。</remarks>
    public event EventHandler<EntityViewModel>? ScrollToEntityRequested;

    /// <summary>検索オーバーレイを表示中かどうか</summary>
    public bool IsSearchOverlayVisible
    {
        get => _isSearchOverlayVisible;
        set => SetProperty(ref _isSearchOverlayVisible, value);
    }

    /// <summary>検索クエリ。設定するたびに現在の <see cref="Entities"/> から再評価する</summary>
    /// <remarks>
    /// 絞り込みは常に現在の Entities を走査する。結果の一覧は、図から外れたエンティティと列を
    /// <see cref="PruneSearchResults"/> が取り除く。図に増えた一致と名前の変更は、オーバーレイの表示中は
    /// 図の世代が進むたびに（<see cref="RefreshVisibleSearchResults"/>）、それ以外は入力・Enter 時の再評価で拾う。
    /// </remarks>
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                RunSearch();
            }
        }
    }

    /// <summary>検索で大文字小文字を区別するか（既定は区別しない・保存しない）</summary>
    public bool IsSearchCaseSensitive
    {
        get => _isSearchCaseSensitive;
        set
        {
            if (SetProperty(ref _isSearchCaseSensitive, value))
            {
                RunSearch();
            }
        }
    }

    /// <summary>検索結果（一致した箇所 1 つにつき 1 件）</summary>
    /// <remarks>
    /// 並びは図のエンティティの順で、エンティティの中はテーブル名・列の順、名前の中は左から。
    /// 件数は列の数より多くなり得るので、1 件ずつ足さずに一覧ごと差し替える。
    /// </remarks>
    public IReadOnlyList<EntitySearchResult> SearchResults => _searchResults;

    /// <summary>件数表示文字列（例 "2/5"。0 件時は "0/0"）</summary>
    public string MatchCountText
    {
        get
        {
            if (SearchResults.Count == 0)
            {
                return "0/0";
            }

            // インデックスは 0 始まりのため、表示は 1 始まりへ補正する
            return $"{_currentMatchIndex + 1}/{SearchResults.Count}";
        }
    }

    /// <summary>ListBox の選択に双方向バインドする、現在フォーカス中の検索結果（未確定時は null）</summary>
    /// <remarks>候補クリック時はこの setter 経由で該当エンティティへジャンプする。</remarks>
    public EntitySearchResult? SelectedSearchResult
    {
        get =>
            !_isNotifyingSearchResults
            && _currentMatchIndex >= 0
            && _currentMatchIndex < SearchResults.Count
                ? SearchResults[_currentMatchIndex]
                : null;
        set
        {
            // クリック等で結果が選ばれたら、そのインデックスへフォーカスを移してジャンプする
            if (value is null)
            {
                return;
            }

            var index = IndexOfSearchResult(value);

            if (index < 0 || index == _currentMatchIndex)
            {
                return;
            }

            _currentMatchIndex = index;
            NotifyCurrentMatchChanged();
            JumpToCurrentMatch();
        }
    }

    /// <summary>検索オーバーレイを表示する（既存クエリがあれば再評価して視点も合わせる）</summary>
    [RelayCommand]
    private void OpenSearch()
    {
        IsSearchOverlayVisible = true;

        // 既にクエリが入っている状態で開き直したときも最新の図で絞り込み直す
        if (!string.IsNullOrEmpty(_searchQuery))
        {
            RunSearch();
        }
    }

    /// <summary>検索オーバーレイを閉じる（クエリ・結果は保持する）</summary>
    [RelayCommand]
    private void CloseSearch()
    {
        IsSearchOverlayVisible = false;
    }

    /// <summary>次の一致箇所へフォーカスを移す（末尾の次は先頭へラップ）</summary>
    [RelayCommand]
    private void GoToNextMatch()
    {
        // 図が変わった（削除・再読込・取込）場合に備え、現在の図で結果を取り直してから進む
        RefreshSearchResults();

        if (SearchResults.Count == 0)
        {
            return;
        }

        // フォーカスがまだ見せていない結果へ移っているときは、進まずにそれを見せる。末尾で押されたら先頭へ折り返す
        if (_currentMatchIndex < 0 || _isCurrentMatchShown)
        {
            _currentMatchIndex = (_currentMatchIndex + 1) % SearchResults.Count;
        }

        NotifyCurrentMatchChanged();
        JumpToCurrentMatch();
    }

    /// <summary>現在のクエリで <see cref="Entities"/> を再評価し、結果の一覧と視点を更新する</summary>
    private void RunSearch()
    {
        // 絞り込みのたびにフォーカスを先頭へ戻す（0 件時は -1）
        var results = CollectSearchResults();
        SetSearchResults(results, results.Count > 0 ? 0 : -1, isShown: false);

        // インクリメンタル検索: 最初の一致へ即座に視点移動＋選択する
        JumpToCurrentMatch();
    }

    /// <summary>現在のクエリで <see cref="Entities"/> を走査し、一致した箇所を並べる</summary>
    private List<EntitySearchResult> CollectSearchResults()
    {
        var results = new List<EntitySearchResult>();
        var query = _searchQuery?.Trim() ?? string.Empty;

        if (query.Length == 0)
        {
            return results;
        }

        SearchScanCountForTests++;

        foreach (var entity in Entities)
        {
            AddOccurrences(entity, null, entity.TableName);

            foreach (var column in entity.Columns)
            {
                AddOccurrences(entity, column, column.Name);
            }
        }

        return results;

        void AddOccurrences(EntityViewModel entity, ColumnViewModel? column, string? name)
        {
            foreach (
                var start in NameReplacement.FindOccurrences(name, query, _isSearchCaseSensitive)
            )
            {
                results.Add(
                    new EntitySearchResult(
                        entity,
                        column,
                        name!,
                        entity.TableName ?? string.Empty,
                        start,
                        query.Length
                    )
                );
            }
        }
    }

    /// <summary>オーバーレイの表示中に図の世代が進んだとき、結果を取り直す（視点移動・選択はしない）</summary>
    /// <remarks>
    /// 取り直さないと、名前の変更・Undo の後に古い名前と一致箇所が一覧に残る。
    /// 図の一括更新の中では取り直さず、最外側の終わりに 1 回だけ取り直す（<see cref="RefreshSearchAfterBulkDiagramUpdate"/>）。
    /// </remarks>
    private void RefreshVisibleSearchResults()
    {
        if (!_isSearchOverlayVisible || _isReplacingMatch)
        {
            return;
        }

        if (_bulkDiagramUpdateDepth > 0)
        {
            _searchRefreshPending = true;

            return;
        }

        RefreshSearchResults();

        // 一致箇所が変わらなくても、ほかの名前の変更で置けるかが変わることがある
        NotifyReplacePreviewChanged();
    }

    /// <summary>図の一括更新の終わりに、結果の取り直しと、止めていた変更の通知を 1 回だけ行う</summary>
    private void RefreshSearchAfterBulkDiagramUpdate()
    {
        if (_searchNotificationPending)
        {
            _searchNotificationPending = false;
            NotifySearchResultsReplaced();
        }

        if (_searchRefreshPending)
        {
            _searchRefreshPending = false;
            RefreshVisibleSearchResults();
        }
    }

    /// <summary>現在の図で結果を取り直す（視点移動・選択はしない）</summary>
    /// <remarks>
    /// フォーカス中の一致箇所（同じ要素の同じ位置）が残っていればそれを指し続ける。無くなっていれば、
    /// その要素が図に居る限り、図の並びでその次の一致箇所（無ければ最後の結果）へ移す。
    /// 結果が変わらなければ一覧を差し替えない（候補リストのスクロール位置を保つ）。
    /// </remarks>
    private void RefreshSearchResults()
    {
        var focused = SelectedSearchResult;
        var results = CollectSearchResults();

        if (results.SequenceEqual(_searchResults))
        {
            return;
        }

        var index = focused is null ? -1 : FindFocusAfterRefresh(results, focused);
        SetSearchResults(
            results,
            index,
            isShown: _isCurrentMatchShown && index >= 0 && results[index].IsSamePlaceAs(focused!)
        );
    }

    /// <summary>取り直した結果の中で、フォーカスを移す先の位置（移す先が無ければ -1）</summary>
    /// <param name="results">取り直した結果</param>
    /// <param name="focused">取り直す前にフォーカスしていた結果</param>
    private int FindFocusAfterRefresh(List<EntitySearchResult> results, EntitySearchResult focused)
    {
        var same = results.FindIndex(result => result.IsSamePlaceAs(focused));

        if (same >= 0 || results.Count == 0)
        {
            return same;
        }

        // 要素が図から外れていれば位置を決められない（外れた要素の結果は PruneSearchResults が先に取り除く）
        if (!Entities.Contains(focused.Entity))
        {
            return -1;
        }

        var next = FindFirstAtOrAfter(results, focused.Entity, focused.Column, focused.Start + 1);

        return next >= 0 ? next : results.Count - 1;
    }

    /// <summary>図の並びで、指定した名前の指定した位置か、それより後ろにある最初の結果の位置（無ければ -1）</summary>
    /// <param name="results">図の並びの順の結果</param>
    /// <param name="entity">図に居るテーブル</param>
    /// <param name="column">カラム（テーブル名なら null）</param>
    /// <param name="start">名前の中の位置</param>
    private int FindFirstAtOrAfter(
        List<EntitySearchResult> results,
        EntityViewModel entity,
        ColumnViewModel? column,
        int start
    )
    {
        var entityOrder = Entities.IndexOf(entity);
        var columnOrder = ColumnOrder(column);

        // テーブルの並びの中の位置は 1 回だけ引く（結果ごとに探すと、大きな図で結果の数 × テーブルの数になる）
        var laterEntities = Entities.Skip(entityOrder + 1).ToHashSet();

        return results.FindIndex(result =>
            result.Entity == entity
                ? (ColumnOrder(result.Column), result.Start).CompareTo((columnOrder, start)) >= 0
                : laterEntities.Contains(result.Entity)
        );

        int ColumnOrder(ColumnViewModel? target) =>
            target is null ? -1 : entity.Columns.IndexOf(target);
    }

    /// <summary>図から外れた要素の結果を取り除き、フォーカス位置を補正する（視点移動・選択はしない）</summary>
    /// <param name="isDetached">図から外れた要素の結果か</param>
    private void PruneSearchResults(Predicate<EntitySearchResult> isDetached)
    {
        var remaining = new List<EntitySearchResult>(_searchResults.Count);
        var index = _currentMatchIndex;
        var isShown = _isCurrentMatchShown;

        for (var i = 0; i < _searchResults.Count; i++)
        {
            if (!isDetached(_searchResults[i]))
            {
                remaining.Add(_searchResults[i]);

                continue;
            }

            if (i < _currentMatchIndex)
            {
                // フォーカスより前を取り除くときは、同じ結果を指し続けるよう位置を 1 つ詰める
                index--;
            }
            else if (i == _currentMatchIndex)
            {
                isShown = false;
            }
        }

        if (remaining.Count == _searchResults.Count)
        {
            return;
        }

        // フォーカス中の結果が外れたときは、同じ位置の次の結果（末尾なら最後の結果）へ寄せる
        SetSearchResults(remaining, Math.Min(index, remaining.Count - 1), isShown);
    }

    /// <summary>結果の一覧とフォーカス位置を差し替えて通知する</summary>
    /// <param name="results">新しい結果</param>
    /// <param name="currentIndex">フォーカスする位置（無ければ -1）</param>
    /// <param name="isShown">フォーカスする結果を、もう利用者に見せているか</param>
    /// <remarks>
    /// 図の一括更新の中では値だけを差し替え、通知は最外側の終わりの 1 回へまとめる
    /// （テーブルを 1 つ外すたびに候補リストを作り直さない）。
    /// </remarks>
    private void SetSearchResults(
        IReadOnlyList<EntitySearchResult> results,
        int currentIndex,
        bool isShown
    )
    {
        _searchResults = results;
        _currentMatchIndex = currentIndex;
        _isCurrentMatchShown = isShown;

        if (_bulkDiagramUpdateDepth > 0)
        {
            _searchNotificationPending = true;

            return;
        }

        NotifySearchResultsReplaced();
    }

    /// <summary>検索結果の一覧が差し替わったことを通知し、差し替えの後で候補リストの選択を当て直す</summary>
    /// <remarks>
    /// 候補リスト（ListBox）は一覧を差し替える途中で選択を読み直す。そこで新しい結果を返すと、行の無い選択だけが残り、
    /// 後の通知は同じ値なので無視されて、選択中の行に色が付かず見える範囲にも入らない。差し替えの間は選択なしを返す。
    /// </remarks>
    private void NotifySearchResultsReplaced()
    {
        _isNotifyingSearchResults = true;

        try
        {
            OnPropertyChanged(nameof(SearchResults));
        }
        finally
        {
            _isNotifyingSearchResults = false;
        }

        NotifyCurrentMatchChanged();
    }

    /// <summary>フォーカス中の検索結果が変わったことを通知する</summary>
    private void NotifyCurrentMatchChanged()
    {
        OnPropertyChanged(nameof(SelectedSearchResult));
        OnPropertyChanged(nameof(MatchCountText));
        ReplaceCurrentMatchCommand.NotifyCanExecuteChanged();
        ReplaceAllMatchesCommand.NotifyCanExecuteChanged();
        NotifyReplacePreviewChanged();
    }

    /// <summary>検索結果の位置（無ければ -1）</summary>
    private int IndexOfSearchResult(EntitySearchResult result)
    {
        for (var i = 0; i < _searchResults.Count; i++)
        {
            if (_searchResults[i] == result)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>現在フォーカス中の一致箇所のエンティティと列を選択し、視点移動を要求する</summary>
    private void JumpToCurrentMatch()
    {
        if (SelectedSearchResult is not { } match)
        {
            return;
        }

        _isCurrentMatchShown = true;

        // 既存の選択ハイライトを流用する（単一選択＋他の選択解除）。テーブル名の一致なら列の選択は解く
        SelectSingleEntity(match.Entity);
        SelectedColumn = match.Column;

        // 現在の倍率を保ったまま該当エンティティをビューポート中央へ据えるよう View へ要求する
        ScrollToEntityRequested?.Invoke(this, match.Entity);
    }
}

/// <summary>エンティティ検索の 1 候補（一致した箇所 1 つにつき 1 件）</summary>
/// <param name="Entity">ジャンプ対象のエンティティ</param>
/// <param name="Column">名前が一致した列（テーブル名の一致なら null）</param>
/// <param name="Name">一致した時点の、テーブル名かカラム名</param>
/// <param name="TableName">一致した時点のテーブル名</param>
/// <param name="Start">名前の中の一致箇所の開始位置</param>
/// <param name="Length">一致箇所の長さ</param>
public sealed record EntitySearchResult(
    EntityViewModel Entity,
    ColumnViewModel? Column,
    string Name,
    string TableName,
    int Start,
    int Length
)
{
    /// <summary>候補リストに表示する文字列（テーブル名か「テーブル名 (カラム名)」）</summary>
    public string DisplayText => BeforeMatch + MatchedText + AfterMatch;

    /// <summary>表示する文字列のうち、一致した箇所より前</summary>
    public string BeforeMatch => (Column is null ? string.Empty : TableName + " (") + Name[..Start];

    /// <summary>表示する文字列のうち、一致した箇所</summary>
    public string MatchedText => Name.Substring(Start, Length);

    /// <summary>表示する文字列のうち、一致した箇所より後ろ</summary>
    public string AfterMatch => Name[(Start + Length)..] + (Column is null ? string.Empty : ")");

    /// <summary>同じ要素の同じ位置を指すか（名前が変わっていても位置が同じなら真）</summary>
    public bool IsSamePlaceAs(EntitySearchResult other) =>
        ReferenceEquals(Entity, other.Entity)
        && ReferenceEquals(Column, other.Column)
        && Start == other.Start;

    /// <summary>候補リストの読み上げと文字入力による選択に使う文字列</summary>
    public override string ToString() => DisplayText;
}
