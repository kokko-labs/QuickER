using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;
using QuickER.UndoRedo;

namespace QuickER.ViewModels;

/// <summary>MainViewModel のテーブル名・カラム名の置換の部分</summary>
public partial class MainViewModel
{
    /// <summary>ステータスバーの 1 文に並べる箇所（古い名前が残った箇所・条件のクエリ）の数の上限</summary>
    private const int PlacesInStatus = 3;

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

        // 名前を変えると条件が追従するので、知らせる文は変える前に組む
        var editNote = DescribeNameEdit(
            rename.NewName,
            rename.Column is null,
            rename.Column is null ? null : rename
        );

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

        NotifyLeftoversInStatus(rename, editNote);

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

        // 条件が追従する前に探す
        var newReferences = ConditionNewReferences.Find(renames, Queries);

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

        if (leftovers.Count == 0 && newReferences.Count == 0)
        {
            NotifyStatus(string.Format(Strings.Replace_Done, renames.Count));

            return;
        }

        // 要約の「次の箇所」は古い名前が残った箇所を指すので先に並べ、条件の文は空行で分ける
        List<string> lines = [.. leftovers.Select(DescribeLeftover)];

        if (leftovers.Count > 0 && newReferences.Count > 0)
        {
            lines.Add("");
        }

        if (newReferences.Count > 0)
        {
            lines.Add(Strings.Replace_ConditionNowRefersHeading);
            lines.AddRange(newReferences.Select(DescribeConditionNewReferenceItem));
        }

        _dialogs.ShowInformationDetails(
            string.Format(
                leftovers.Count > 0
                    ? Strings.Replace_DoneWithLeftovers
                    : Strings.Replace_DoneWithConditionNotes,
                renames.Count
            ),
            string.Join(Environment.NewLine, lines),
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

        if (NameRefusals.Find(rename.OldName, rename.NewName, isTable) is { } refusal)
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

    /// <summary>1 件の改名の後、古い名前が残った箇所をステータスバーで知らせる</summary>
    /// <param name="rename">当てた改名</param>
    /// <param name="editNote">名前の確定で先に知らせた文（<see cref="DescribeNameEdit"/>。無ければ null）</param>
    private void NotifyLeftoversInStatus(ElementRename rename, string? editNote)
    {
        var leftovers = RenameLeftovers.Find([rename], ToDiagramModel());

        if (leftovers.Count == 0)
        {
            return;
        }

        var places = leftovers.Take(PlacesInStatus).Select(DescribeLeftover).ToList();

        if (leftovers.Count > PlacesInStatus)
        {
            places.Add(string.Format(Strings.Common_MoreItems, leftovers.Count - PlacesInStatus));
        }

        var message = string.Format(
            Strings.Status_RenameLeftovers,
            string.Join(Strings.Replace_LeftoverSeparator, places)
        );

        // 名前の確定の文は先に出ているので、消さずに 1 つの文へまとめる
        NotifyStatus(editNote is null ? message : message + " " + editNote);
    }

    /// <summary>条件が、改名したカラムを指すようになったことの、ステータスバーの文</summary>
    /// <remarks>名前を並べるクエリは <see cref="PlacesInStatus"/> 件までで、超えた分は件数にする。</remarks>
    private string DescribeConditionNewReference(ConditionNewReference reference)
    {
        var places = reference.Queries.Take(PlacesInStatus).Select(QualifiedQueryName).ToList();

        if (reference.Queries.Count > PlacesInStatus)
        {
            places.Add(
                string.Format(Strings.Common_MoreItems, reference.Queries.Count - PlacesInStatus)
            );
        }

        return string.Format(
            Strings.Replace_ConditionNowRefers,
            string.Join(Strings.Replace_LeftoverSeparator, places),
            reference.Rename.NewName,
            reference.Rename.Entity.TableName
        );
    }

    /// <summary>条件が、改名したカラムを指すようになったことの、完了の一覧の 1 行（クエリは全部並べる）</summary>
    /// <remarks>テーブル名は、同じ一括で変わった後のもの。一覧の幅に収まりにくいクエリの名前は、行の終わりに置く。</remarks>
    private string DescribeConditionNewReferenceItem(ConditionNewReference reference) =>
        string.Format(
            Strings.Replace_ConditionNowRefersItem,
            reference.Rename.Entity.TableName,
            reference.Rename.OldName,
            reference.Rename.NewName,
            string.Join(
                Strings.Replace_LeftoverSeparator,
                reference.Queries.Select(QualifiedQueryName)
            )
        );

    /// <summary>クエリの「テーブル.クエリ」の形の名前（テーブル名は今の図のもの）</summary>
    private string QualifiedQueryName(QueryDefinition query) =>
        QueryColumnReferences.QualifiedName(query, TableNameOf);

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
