using CommunityToolkit.Mvvm.Input;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.UndoRedo;

namespace QuickER.ViewModels;

/// <summary>MainViewModel のテーブル名・カラム名の置換の部分</summary>
public partial class MainViewModel
{
    /// <summary>ステータスバーの 1 文に並べる、古い名前が残った箇所の数の上限</summary>
    private const int LeftoversInStatus = 3;

    private bool _isReplaceVisible;

    private string _replacementText = string.Empty;

    /// <summary>1 件ずつの置換を当てている間か（その間の検索結果の取り直しを止め、終わりに 1 回だけ取り直す）</summary>
    private bool _isReplacingMatch;

    /// <summary>検索のカードに置換の欄を出しているか</summary>
    public bool IsReplaceVisible
    {
        get => _isReplaceVisible;
        set
        {
            if (SetProperty(ref _isReplaceVisible, value))
            {
                NotifyReplacePreviewChanged();
            }
        }
    }

    /// <summary>置き換える文字（前後の空白は使わない。空なら一致した箇所を消す）</summary>
    public string ReplacementText
    {
        get => _replacementText;
        set
        {
            if (SetProperty(ref _replacementText, value ?? string.Empty))
            {
                NotifyReplacePreviewChanged();
            }
        }
    }

    /// <summary>フォーカス中の一致箇所を置き換えた前後の名前（置換の欄を出していないか、一致箇所が無ければ空）</summary>
    public string ReplacePreview =>
        CurrentReplacement is { } rename
            ? string.Format(Strings.Replace_Preview, rename.OldName, rename.NewName)
            : string.Empty;

    /// <summary>フォーカス中の一致箇所を置き換えられない理由（置き換えられるか、名前が変わらないなら空）</summary>
    public string ReplaceProblem =>
        CurrentReplacement is { ChangesName: true } rename
            ? FindReplacementProblem(rename) ?? string.Empty
            : string.Empty;

    /// <summary>名前へ置く文字（<see cref="ReplacementText"/> の前後の空白を除いた形）</summary>
    private string TrimmedReplacement => _replacementText.Trim();

    /// <summary>検索の一致箇所があるか</summary>
    private bool HasSearchResults => _searchResults.Count > 0;

    /// <summary>フォーカス中の一致箇所だけを置き換える改名（置換の欄を出していないか、一致箇所が無ければ null）</summary>
    private ElementRename? CurrentReplacement =>
        _isReplaceVisible && SelectedSearchResult is { } match
            ? new ElementRename(match.Entity, match.Column, match.Name, ReplaceAt(match).NewName)
            : null;

    /// <summary>検索のカードを、置換の欄を出して開く</summary>
    [RelayCommand]
    private void OpenReplace()
    {
        IsReplaceVisible = true;
        OpenSearch();
    }

    /// <summary>フォーカス中の一致箇所を置き換え、次の一致箇所へ進む</summary>
    /// <remarks>
    /// <para>
    /// 利用者にまだ見せていない一致箇所は置き換えず、それを見せるだけにする（見ていない名前を変えない）。
    /// 置けない名前になるときは動かず、理由（<see cref="ReplaceProblem"/>）を出したままにする。
    /// </para>
    /// <para>
    /// 名前はプロパティパネルと同じ設定口へ代入するので、履歴は 1 件ずつ積まれ、条件の追従も同じ経路を通る。
    /// 置き換えた文字の中の一致は飛ばす（<c>Id → SaleId</c> で、同じ名前を続けて置き換えない）。
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(HasSearchResults))]
    private void ReplaceCurrentMatch()
    {
        RefreshSearchResults();

        if (SelectedSearchResult is not { } match || !_isCurrentMatchShown)
        {
            GoToNextMatch();

            return;
        }

        if (CurrentReplacement is not { } rename)
        {
            return;
        }

        if (!rename.ChangesName)
        {
            GoToNextMatch();

            return;
        }

        if (FindReplacementProblem(rename) is not null)
        {
            NotifyReplacePreviewChanged();

            return;
        }

        var replacedEnd = ReplaceAt(match).ReplacedEnd;

        _isReplacingMatch = true;

        try
        {
            if (rename.Column is { } column)
            {
                column.Name = rename.NewName;
            }
            else
            {
                rename.Entity.TableName = rename.NewName;
            }
        }
        finally
        {
            _isReplacingMatch = false;
        }

        NotifyLeftoversInStatus(rename);

        var results = CollectSearchResults();
        var next = FindFirstAtOrAfter(results, rename.Entity, rename.Column, replacedEnd);

        // 最後まで来たら先頭へ折り返す
        SetSearchResults(results, next < 0 && results.Count > 0 ? 0 : next, isShown: false);
        JumpToCurrentMatch();
    }

    /// <summary>変わる名前の一覧を出し、選んだ名前をまとめて置き換える（元に戻すのは 1 回）</summary>
    [RelayCommand(CanExecute = nameof(HasSearchResults))]
    private void ReplaceAllMatches()
    {
        var query = _searchQuery.Trim();

        if (query.Length == 0)
        {
            return;
        }

        var revision = DiagramRevision;
        var dialog = new ReplaceNamesDialogViewModel(
            Entities,
            Queries,
            query,
            TrimmedReplacement,
            _isSearchCaseSensitive,
            DescribeNameLimitViolation
        );

        if (dialog.Rows.Count == 0)
        {
            NotifyStatus(Strings.Replace_NothingChanges);

            return;
        }

        if (!_appDialogs.ShowReplaceNamesDialog(dialog))
        {
            return;
        }

        // 一覧を開いている間の自動再読込・チャットの編集で図が変わっていれば、古い図から作った改名を当てない
        if (DiagramRevision != revision)
        {
            _dialogs.ShowInformation(Strings.Replace_DiagramChanged, Strings.Replace_DialogTitle);

            return;
        }

        var renames = dialog.SelectedRenames;

        if (renames.Count == 0)
        {
            return;
        }

        RunBulkDiagramUpdate(() =>
            UndoRedo.Execute(
                new RenameElementsCommand(
                    renames,
                    _changeTracker.RunWithoutTracking,
                    NotifyColumnsRenamed
                )
            )
        );

        var leftovers = RenameLeftovers.Find(renames, ToDiagramModel());

        if (leftovers.Count == 0)
        {
            NotifyStatus(string.Format(Strings.Replace_Done, renames.Count));

            return;
        }

        _dialogs.ShowInformationDetails(
            string.Format(Strings.Replace_DoneWithLeftovers, renames.Count),
            string.Join(Environment.NewLine, leftovers.Select(DescribeLeftover)),
            Strings.Replace_DialogTitle
        );
    }

    /// <summary>一致箇所 1 つだけを置き換えた名前と、置き換えた文字の終わりの位置</summary>
    private (string NewName, int ReplacedEnd) ReplaceAt(EntitySearchResult match) =>
        NameReplacement.ReplaceAt(match.Name, match.Start, match.Length, TrimmedReplacement);

    /// <summary>1 件の改名を図に置けない理由（置けるなら null）</summary>
    private string? FindReplacementProblem(ElementRename rename)
    {
        var isTable = rename.Column is null;

        if (NameReplacement.FindRefusal(rename.OldName, rename.NewName, isTable) is { } refusal)
        {
            return ReplaceNamesDialogViewModel.Describe(refusal);
        }

        var clash = rename.Column is { } column
            ? rename
                .Entity.Columns.FirstOrDefault(other =>
                    other != column && SchemaNames.AreSame(other.Name, rename.NewName)
                )
                ?.Name
            : Entities
                .FirstOrDefault(other =>
                    other != rename.Entity && SchemaNames.AreSame(other.TableName, rename.NewName)
                )
                ?.TableName;

        return clash is null ? null : ReplaceNamesDialogViewModel.DescribeDuplicate(clash, isTable);
    }

    /// <summary>1 件の改名の後、古い名前が残った箇所をステータスバーで知らせる（名前の上限の警告があれば続ける）</summary>
    private void NotifyLeftoversInStatus(ElementRename rename)
    {
        var leftovers = RenameLeftovers.Find([rename], ToDiagramModel());

        if (leftovers.Count == 0)
        {
            return;
        }

        var places = leftovers.Take(LeftoversInStatus).Select(DescribeLeftover).ToList();

        if (leftovers.Count > LeftoversInStatus)
        {
            places.Add(
                string.Format(Strings.Common_MoreItems, leftovers.Count - LeftoversInStatus)
            );
        }

        var message = string.Format(
            Strings.Status_RenameLeftovers,
            string.Join(Strings.Replace_LeftoverSeparator, places)
        );

        // 上限の警告は改名の確定で先に出ているので、消さずに 1 つの文へまとめる
        NotifyStatus(
            DescribeNameLimitViolation(rename.NewName, rename.Column is null) is { } violation
                ? message + " " + violation
                : message
        );
    }

    /// <summary>古い名前が残った箇所 1 件の文</summary>
    private static string DescribeLeftover(RenameLeftover leftover) =>
        string.Format(
            leftover.Kind switch
            {
                RenameLeftoverKind.ForeignKey => Strings.Replace_LeftoverForeignKey,
                RenameLeftoverKind.UniqueConstraint => Strings.Replace_LeftoverUniqueConstraint,
                RenameLeftoverKind.RawSql => Strings.Replace_LeftoverRawSql,
                RenameLeftoverKind.Condition => Strings.Replace_LeftoverCondition,
                _ => throw new ArgumentOutOfRangeException(nameof(leftover)),
            },
            leftover.Name,
            string.Join(Strings.Replace_LeftoverSeparator, leftover.OldNames)
        );

    /// <summary>置き換えた前後の名前と、置き換えられない理由の表示を読み直させる</summary>
    private void NotifyReplacePreviewChanged()
    {
        OnPropertyChanged(nameof(ReplacePreview));
        OnPropertyChanged(nameof(ReplaceProblem));
    }
}
