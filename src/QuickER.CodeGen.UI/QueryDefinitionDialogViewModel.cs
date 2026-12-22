using System.Collections;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI.Resources;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.CodeGen.UI;

/// <summary>
/// 名前付きクエリ定義エディタ（マスター・ディテール）の ViewModel
/// </summary>
/// <remarks>
/// 入力の図（<see cref="ErDiagram" />）からエンティティ一覧と既存クエリを取り込み、
/// 編集はすべて複製した <see cref="QueryItemViewModel" /> に対して行う。OK 確定でのみ
/// <see cref="Result" /> に確定リストを設定し、キャンセルは元の定義に一切影響しない。
/// </remarks>
public partial class QueryDefinitionDialogViewModel : ObservableObject
{
    /// <summary>列名解決・条件検証・シグネチャプレビューに使う図のエンティティ一覧（モデル）</summary>
    private readonly IReadOnlyList<Entity> _entities;

    /// <summary>Include の候補の解決に使う図のリレーション一覧（モデル）</summary>
    private readonly IReadOnlyList<Relationship> _relationships;

    /// <summary>型を引く口（全部のクエリが共有する）</summary>
    private readonly QueryDialogTypes _types;

    /// <summary>確定結果（OK 確定まで null。編集した定義の複製リスト）</summary>
    public List<QueryDefinition>? Result { get; private set; }

    /// <summary>ダイアログを閉じる際に呼ぶアクション（引数は確定可否）</summary>
    public Action<bool>? CloseAction { get; set; }

    /// <summary>図からエンティティ一覧・既存クエリを取り込んで ViewModel を構築する</summary>
    /// <param name="diagram">エンティティと既存クエリを含む ER 図（この参照は変更しない）</param>
    /// <param name="provider">図の方言のプロバイダ（null は型を判定しない）</param>
    public QueryDefinitionDialogViewModel(ErDiagram diagram, IDatabaseProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(diagram);

        _types = new QueryDialogTypes(diagram, provider);
        _entities = diagram.Entities.ToList();
        _relationships = diagram.Relationships.ToList();

        // 選択肢は表の名前の順（一覧のグループと同じ並べ方）
        var entitiesInTableOrder = QueryDialogTableOrder.Sort(_entities);
        Entities = new ObservableCollection<EntityChoice>(
            entitiesInTableOrder.Select(e => new EntityChoice(e.Id, e.TableName))
        );
        QueryListOrder = new QueryListComparer(
            Queries,
            entitiesInTableOrder
                .Select((entity, rank) => (entity.Id, rank))
                .ToDictionary(pair => pair.Id, pair => pair.rank)
        );

        foreach (var query in diagram.Queries)
        {
            Queries.Add(
                new QueryItemViewModel(query, _entities, Revalidate, _types, _relationships)
            );
        }

        SelectedQuery = Queries.FirstOrDefault();
        Revalidate();
    }

    /// <summary>編集中のクエリ一覧（マスター）</summary>
    public ObservableCollection<QueryItemViewModel> Queries { get; } = new();

    /// <summary>エンティティ選択ドロップダウンの選択肢（表の名前の順＝<see cref="QueryDialogTableOrder"/>）</summary>
    public ObservableCollection<EntityChoice> Entities { get; }

    /// <summary>クエリ一覧を表示する順（表の名前の順 → 同じ表の中は <see cref="Queries"/> の並び。図に無い表を指すクエリは先頭）</summary>
    /// <remarks>
    /// <para>
    /// 並べるのは表示だけ。ビュー（<c>QueryDefinitionDialog</c> のコードビハインド）がクエリ一覧の既定のビューの並べ替えに使い、
    /// <see cref="Queries"/> そのものは並べ替えない。OK で書き戻す並び（<see cref="Result"/>）は <see cref="Queries"/> の並びのまま。
    /// </para>
    /// <para>
    /// 表示の並びを <see cref="Queries"/> に書き戻すと、OK のたびに図のクエリの並び（生成コードのメソッドの並び・
    /// MCP の <c>list_queries</c> の並び）が、利用者が並べ替えていないのに変わる。
    /// </para>
    /// </remarks>
    public IComparer QueryListOrder { get; }

    /// <summary>一覧で選んでいるクエリ（未選択・作成中のクエリを編集中は null）</summary>
    [ObservableProperty]
    private QueryItemViewModel? _selectedQuery;

    /// <summary>作成中のクエリ（表を選ぶまで <see cref="Queries"/> に入れない。無ければ null）</summary>
    private QueryItemViewModel? _draftQuery;

    /// <summary>右ペインのフォームの対象（<see cref="DraftQuery"/> ?? <see cref="SelectedQuery"/>）</summary>
    private QueryItemViewModel? _editingQuery;

    /// <summary>作成中のクエリ（「追加」で作り、表を選ぶまで一覧に出さない。無ければ null）</summary>
    /// <remarks>
    /// <para>
    /// 表を選ぶと <see cref="Queries"/> の末尾（＝その表のグループの末尾）へ入って選ばれる。
    /// 表を選ぶ前に、一覧のほかのクエリを選ぶ・もう一度「追加」・「削除」・OK のどれかで黙って捨てる（OK の結果にも入らない）。
    /// </para>
    /// <para>
    /// 一覧へ入れないのは、表の無いクエリが一覧と検証に混ざると、グループの見出しが空になり、OK が「表を選んで」で止まるため。
    /// </para>
    /// </remarks>
    public QueryItemViewModel? DraftQuery
    {
        get => _draftQuery;
        private set
        {
            var previous = _draftQuery;

            if (!SetProperty(ref _draftQuery, value))
            {
                return;
            }

            if (previous is not null)
            {
                previous.PropertyChanged -= OnDraftPropertyChanged;
            }

            if (value is not null)
            {
                value.PropertyChanged += OnDraftPropertyChanged;
            }

            RemoveQueryCommand.NotifyCanExecuteChanged();
            UpdateEditingQuery();
        }
    }

    /// <summary>右ペインのフォームの対象（作成中のクエリがあればそれ、無ければ一覧で選んでいるクエリ。どちらも無ければ null）</summary>
    /// <remarks>
    /// 作成中のクエリが一覧へ入るときは、選択を先に移してから作成中を外すので、対象は同じインスタンスのまま途中で null にならない
    /// （フォームが作り直されず、表を選んだ ComboBox と入力中の値がそのまま残る）。変更の通知は対象が変わったときだけ出す。
    /// </remarks>
    public QueryItemViewModel? EditingQuery => _editingQuery;

    /// <summary>右ペインのフォームの対象を求め直し、変わったときだけ通知する</summary>
    private void UpdateEditingQuery()
    {
        var editing = DraftQuery ?? SelectedQuery;

        if (!ReferenceEquals(editing, _editingQuery))
        {
            _editingQuery = editing;
            OnPropertyChanged(nameof(EditingQuery));
        }
    }

    /// <summary>作成中のクエリの表が図の表に決まったら一覧へ入れて選ぶ</summary>
    private void OnDraftPropertyChanged(
        object? sender,
        System.ComponentModel.PropertyChangedEventArgs e
    )
    {
        if (
            e.PropertyName != nameof(QueryItemViewModel.EntityId)
            || sender is not QueryItemViewModel draft
            || !ReferenceEquals(draft, DraftQuery)
            || !draft.IsEntityResolved
        )
        {
            return;
        }

        // 一覧へ入れて選んでから作成中を外す（フォームの対象を同じインスタンスのまま保つ）
        Queries.Add(draft);
        SelectedQuery = draft;
        DraftQuery = null;
        Revalidate();
    }

    /// <summary>入力エラーや補助メッセージ（フッタに赤字表示）</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>OK を実行できるか（全クエリがフォーム検証を満たす）</summary>
    private bool _canOk = true;

    partial void OnSelectedQueryChanged(QueryItemViewModel? value)
    {
        // 一覧のほかのクエリを選んだら作成中のクエリを捨てる（作成中のクエリが一覧へ入るときの選択は捨てない）
        if (value is not null && !ReferenceEquals(value, DraftQuery))
        {
            DraftQuery = null;
        }

        RemoveQueryCommand.NotifyCanExecuteChanged();
        NotifyMoveCommands();
        UpdateEditingQuery();
    }

    /// <summary>選択中のクエリを、同じ表の 1 つ前のクエリと入れ替える</summary>
    [RelayCommand(CanExecute = nameof(CanMoveQueryUp))]
    private void MoveQueryUp() => SwapWithSameTableNeighbor(-1);

    /// <summary>選択中のクエリを、同じ表の 1 つ後のクエリと入れ替える</summary>
    [RelayCommand(CanExecute = nameof(CanMoveQueryDown))]
    private void MoveQueryDown() => SwapWithSameTableNeighbor(+1);

    /// <summary>上へ動かせるか（選択中のクエリの前に同じ表のクエリがある）</summary>
    private bool CanMoveQueryUp() => FindSameTableNeighbor(-1) >= 0;

    /// <summary>下へ動かせるか（選択中のクエリの後に同じ表のクエリがある）</summary>
    private bool CanMoveQueryDown() => FindSameTableNeighbor(+1) >= 0;

    /// <summary>選択中のクエリから見て、向きの側で最も近い同じ表のクエリの位置（無い・未選択は -1）</summary>
    /// <param name="direction">向き（-1 は前・+1 は後）</param>
    private int FindSameTableNeighbor(int direction)
    {
        if (SelectedQuery is null)
        {
            return -1;
        }

        var entityId = SelectedQuery.EntityId;

        for (
            var index = Queries.IndexOf(SelectedQuery) + direction;
            index >= 0 && index < Queries.Count;
            index += direction
        )
        {
            if (Queries[index].EntityId == entityId)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>選択中のクエリと、向きの側で最も近い同じ表のクエリの <see cref="Queries"/> の位置を入れ替える</summary>
    /// <remarks>
    /// <para>
    /// 動くのは 2 つのクエリだけで、間に挟まったほかの表のクエリの位置は変えない（書き戻す並びの差分を入れ替えの 2 か所に留める）。
    /// 一覧の表示は同じ表の中を <see cref="Queries"/> の位置の順に並べるので、表示ではグループの中で 1 つ動いて見える。
    /// </para>
    /// <para>
    /// 入れ替えは <see cref="ObservableCollection{T}.Move"/> を 2 回で行い（項目を消さない）、選択は同じインスタンスのまま保つ。
    /// </para>
    /// </remarks>
    /// <param name="direction">向き（-1 は前・+1 は後）</param>
    private void SwapWithSameTableNeighbor(int direction)
    {
        var neighbor = FindSameTableNeighbor(direction);

        if (neighbor < 0)
        {
            return;
        }

        var selected = Queries.IndexOf(SelectedQuery!);
        var (first, second) = direction < 0 ? (neighbor, selected) : (selected, neighbor);

        // 後ろの方を前の位置へ動かし（前の方は 1 つ後ろへずれる）、ずれた前の方を後ろの位置へ戻す
        Queries.Move(second, first);
        Queries.Move(first + 1, second);
        NotifyMoveCommands();
    }

    /// <summary>上へ・下への実行可否の変更を知らせる（選択・一覧・クエリの表が変わったとき）</summary>
    private void NotifyMoveCommands()
    {
        MoveQueryUpCommand.NotifyCanExecuteChanged();
        MoveQueryDownCommand.NotifyCanExecuteChanged();
    }

    /// <summary>表を選んでいない作成中のクエリを作り、右ペインで編集する（前の作成中のクエリは捨てる）</summary>
    /// <remarks>
    /// 作成中のクエリは表を選ぶまで一覧に出さず、一覧の選択は外す（上へ・下へは押せない）。
    /// 作成中を先に置いてから選択を外すので、ビューの選択の復元は作成中のクエリがある間は選び直さない。
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanAddQuery))]
    private void AddQuery()
    {
        DraftQuery = new QueryItemViewModel(
            new QueryDefinition { EntityId = Guid.Empty },
            _entities,
            Revalidate,
            _types,
            _relationships
        );
        SelectedQuery = null;
    }

    /// <summary>追加できるか（図に表が 1 つ以上ある。表の無い図では作成中のクエリの表を選べない）</summary>
    private bool CanAddQuery() => _entities.Count > 0;

    /// <summary>選択中のクエリを削除する（作成中のクエリがあれば、それを捨てて何も選ばない）</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveQuery))]
    private void RemoveQuery()
    {
        if (DraftQuery is not null)
        {
            DraftQuery = null;
            return;
        }

        if (SelectedQuery is null)
        {
            return;
        }

        var index = Queries.IndexOf(SelectedQuery);
        Queries.Remove(SelectedQuery);
        SelectedQuery = Queries.Count == 0 ? null : Queries[Math.Min(index, Queries.Count - 1)];
        Revalidate();
    }

    /// <summary>削除できるか（クエリを選んでいるか、作成中のクエリがある）</summary>
    private bool CanRemoveQuery() => SelectedQuery is not null || DraftQuery is not null;

    /// <summary>編集結果を確定してダイアログを閉じる（不正時は閉じない）</summary>
    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok()
    {
        if (!_canOk)
        {
            return;
        }

        Result = Queries.Select(q => q.ToModel()).ToList();
        CloseAction?.Invoke(true);
    }

    /// <summary>OK 実行可否（フォーム検証結果）</summary>
    private bool CanOk() => _canOk;

    /// <summary>確定せずダイアログを閉じる（元の定義は変更しない）</summary>
    [RelayCommand]
    private void Cancel() => CloseAction?.Invoke(false);

    /// <summary>全クエリを検証し、状態メッセージと OK 可否を更新する</summary>
    /// <remarks>
    /// フォームとしての検証（名前必須・エンティティ必須・射影の DTO/フィールド・条件診断・同一エンティティ内の重複名）の後に、
    /// 生成で必ずエラーになる構造規則（予約名・識別子・メソッド名や DTO 型名の重複・戻り形と実装方式の整合）を
    /// 生成器と同じ <see cref="QueryDefinitionRules.Validate"/> で見る（文言も生成時診断と同じ）。
    /// 図の方言で使えない型は、確定を止めずに知らせる（型を直す前でも、ほかの編集を図へ残せる）。
    /// 条件式の型整合のような列の型に依る検証は、生成時診断に委ねる。
    /// </remarks>
    public void Revalidate()
    {
        var error = FindFirstError();

        StatusMessage =
            error ?? FindFirstTypeProblem() ?? FindFirstOmissionProblem() ?? string.Empty;
        _canOk = error is null;
        OkCommand.NotifyCanExecuteChanged();

        // クエリの表の変更・追加・削除はどれもここを通る（同じ表の隣の有無が変わりうる）
        NotifyMoveCommands();
    }

    /// <summary>図の方言で使えない型を持つ最初のクエリを名指しする文（なければ null）</summary>
    /// <remarks>理由と直し方は型の欄の下に出すので、ここでは場所と、直すまで生成が止まることだけを知らせる。</remarks>
    private string? FindFirstTypeProblem()
    {
        foreach (var query in Queries)
        {
            if (query.ScalarTypeProblem.Length > 0)
            {
                return string.Format(Strings.QueryDialog_Status_ScalarTypeUnusable, query.Name);
            }

            // 射影の欄を表示していないときは書き出さないので、使えない型があっても知らせない
            IEnumerable<QueryFieldViewModelBase> fields = query.ShowProjection
                ? [.. query.Fields, .. query.Parameters]
                : query.Parameters;

            if (fields.FirstOrDefault(field => field.TypeProblem.Length > 0) is { } field)
            {
                return string.Format(
                    Strings.QueryDialog_Status_TypeUnusable,
                    query.Name,
                    field.Name
                );
            }
        }

        return null;
    }

    /// <summary>「null・空なら外す」を使えないパラメータを持つ最初のクエリを名指しする文（なければ null）</summary>
    /// <remarks>
    /// 使えない型は生成の全体を止め、こちらはそのクエリだけを飛ばすので、<see cref="FindFirstTypeProblem"/> の後に見る。
    /// 印の欄を表示していないクエリは印を書き出さないので知らせない。
    /// </remarks>
    private string? FindFirstOmissionProblem()
    {
        foreach (var query in Queries.Where(query => query.ShowOmitWhen))
        {
            if (
                query.Parameters.FirstOrDefault(parameter =>
                    parameter.OmissionProblem.Length > 0
                ) is
                { } parameter
            )
            {
                return string.Format(
                    Strings.QueryDialog_Status_EmptyOmissionUnusable,
                    query.Name,
                    parameter.Name,
                    Strings.QueryDialog_ParamOmitWhenNullOrEmpty
                );
            }
        }

        return null;
    }

    /// <summary>最初に見つかったフォーム検証エラー（なければ null）を返す</summary>
    private string? FindFirstError()
    {
        foreach (var query in Queries)
        {
            if (string.IsNullOrWhiteSpace(query.Name))
            {
                return Strings.QueryDialog_Status_NameRequired;
            }

            if (_entities.All(e => e.Id != query.EntityId))
            {
                return Strings.QueryDialog_Status_EntityRequired;
            }

            if (
                query.Returns == QueryReturnShape.Projection
                && (string.IsNullOrWhiteSpace(query.ResultTypeName) || query.Fields.Count == 0)
            )
            {
                return Strings.QueryDialog_Status_ProjectionRequired;
            }

            // スカラー戻り値は簡易 DSL では成立しない（生 SQL / 手動実装 専用）。
            // ラジオ無効化だけでは、選択済みで DSL へ切替・既存定義の読み込みで到達し得るため防御する。
            if (QueryItemViewModel.IsScalarDslConflict(query.Returns, query.Implementation))
            {
                return Strings.QueryDialog_ScalarRequiresSqlOrManual;
            }

            if (!query.IsConditionValid)
            {
                return string.Format(Strings.QueryDialog_Status_ConditionInvalid, query.Name);
            }

            // 生 SQL の未宣言パラメータは実行時に必ず失敗するため OK をブロックする
            // （未使用・複文の警告はインライン表示のみで OK は通す）
            if (!query.IsRawSqlValid)
            {
                return Strings.QueryDialog_Status_RawSqlInvalid;
            }

            if (FindDanglingColumnReference(query) is { } dangling)
            {
                return dangling;
            }

            // 図に合わなくなった Include を選択したまま確定すると、生成が警告してその Include だけを外す
            if (query.HasMissingSelectedInclude)
            {
                return string.Format(Strings.QueryDialog_Status_MissingInclude, query.Name);
            }
        }

        // 同一エンティティ内でのメソッド名重複（前後の空白を除き大文字小文字を区別しない＝SchemaNames の規則）
        var duplicate = Queries
            .GroupBy(q => q.EntityId)
            .SelectMany(sameEntity => sameEntity.GroupBy(q => q.Name, SchemaNames.Comparer))
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate is not null)
        {
            return string.Format(
                Strings.QueryDialog_Status_DuplicateName,
                SchemaNames.ToStoredForm(duplicate.First().Name)
            );
        }

        return FindFirstRuleViolation();
    }

    /// <summary>
    /// 生成で必ずエラーになる構造規則の最初の違反の文言（なければ null）を返す（判定と文言は生成器と共有）
    /// </summary>
    /// <remarks>
    /// フォームの検証をすべて通った後に呼ぶ（エンティティは実在する前提）。重複の相手には、ダイアログで編集中の
    /// ほかのクエリすべて（保存すると図のクエリ一覧になるもの）を渡す。
    /// </remarks>
    private string? FindFirstRuleViolation()
    {
        var definitions = Queries.Select(query => query.ToModel()).ToList();

        for (var index = 0; index < definitions.Count; index++)
        {
            var definition = definitions[index];
            var entity = _entities.First(e => e.Id == definition.EntityId);
            var others = definitions.Where((_, otherIndex) => otherIndex != index);
            var violations = QueryDefinitionRules.Validate(entity, definition, others, _entities);

            if (violations.Count > 0)
            {
                return violations[0].Text.Format(null);
            }
        }

        return null;
    }

    /// <summary>
    /// クエリが、対象エンティティに存在しない列を参照していれば、その内容を示すエラー文言を返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 判定は生成時診断（<c>CodeGen_Query_Dangling*</c>）と同じ。並び順と射影フィールドは「対象エンティティの列 ID 集合に無い参照」、
    /// パラメータは図のどの表の列からも型を借りられるので「図に無い列の参照」（<see cref="QueryItemViewModel.ResolvesParameterSource"/>）。
    /// 生成時はそのクエリだけを警告つきで飛ばすため壊れたコードにはならないが、画面では気づけないまま
    /// 確定できてしまう。
    /// </para>
    /// <para>
    /// 参照を自動で外さずエラーにするのは、利用者が意図して選んだ参照を黙って解除しないため
    /// （エンティティを切り替えたときの掃除＝<c>ClearStaleColumnReferences</c> は、参照先が丸ごと
    /// 変わる操作なので別扱い）。列がダイアログの外で消えた図を開いた場合はこちらへ来る。
    /// </para>
    /// </remarks>
    private static string? FindDanglingColumnReference(QueryItemViewModel query)
    {
        var validIds = query.AvailableColumns.Select(column => column.Id).ToHashSet();

        // 表示していない欄（並び順・射影）は書き出さないので、切れた参照があっても確定を止めない
        if (
            query.ShowOrderBy
            && query.OrderBy.Any(ordering => !validIds.Contains(ordering.ColumnId))
        )
        {
            return string.Format(Strings.QueryDialog_Status_DanglingOrderByColumn, query.Name);
        }

        foreach (var field in query.ShowProjection ? query.Fields : [])
        {
            if (field.SourceColumnId is { } fieldColumnId && !validIds.Contains(fieldColumnId))
            {
                return string.Format(
                    Strings.QueryDialog_Status_DanglingFieldColumn,
                    query.Name,
                    field.Name
                );
            }
        }

        foreach (var parameter in query.Parameters)
        {
            if (
                parameter.SourceColumnId is { } parameterColumnId
                && !query.ResolvesParameterSource(parameterColumnId)
            )
            {
                return string.Format(
                    Strings.QueryDialog_Status_DanglingParameterColumn,
                    query.Name,
                    parameter.Name
                );
            }
        }

        return null;
    }
}

/// <summary>クエリ一覧を表示する順の比較器（表の名前の順の表の位置 → 一覧の位置）</summary>
/// <remarks>
/// <para>
/// 1 段目は表を表の名前の順（<see cref="QueryDialogTableOrder"/>）に並べたときの位置。同じ名前の 2 つの表も位置が違うので、
/// そのクエリを混ぜない。図に無い表を指すクエリ（手で書いた図）は先頭に置き、表の Id で分ける。
/// 2 段目は <see cref="QueryDefinitionDialogViewModel.Queries"/> の位置（同じ表の中は一覧の並び＝利用者が並べ替えた順）。
/// </para>
/// <para>
/// 2 段目は呼ばれるたびに一覧の位置を引く。一覧の並べ替え（<c>ObservableCollection.Move</c>）はビューが比較器で
/// 並べ直すので、位置を項目に写して持つと、写し忘れで表示と確定の並びが食い違う。
/// </para>
/// </remarks>
/// <param name="queries">クエリ一覧</param>
/// <param name="entityRanks">表の Id から表の名前の順の位置への写像</param>
internal sealed class QueryListComparer(
    IList<QueryItemViewModel> queries,
    IReadOnlyDictionary<Guid, int> entityRanks
) : IComparer
{
    /// <inheritdoc />
    public int Compare(object? x, object? y)
    {
        if (x is not QueryItemViewModel left || y is not QueryItemViewModel right)
        {
            return 0;
        }

        var byEntity = CompareEntities(left.EntityId, right.EntityId);

        return byEntity != 0 ? byEntity : queries.IndexOf(left).CompareTo(queries.IndexOf(right));
    }

    /// <summary>2 つのクエリの表を比べる（表の名前の順の位置。図に無い表は先頭で、表の Id で分ける）</summary>
    private int CompareEntities(Guid left, Guid right)
    {
        if (left == right)
        {
            return 0;
        }

        var leftRank = entityRanks.TryGetValue(left, out var l) ? l : -1;
        var rightRank = entityRanks.TryGetValue(right, out var r) ? r : -1;

        return leftRank != rightRank ? leftRank.CompareTo(rightRank) : left.CompareTo(right);
    }
}

/// <summary>エンティティ選択ドロップダウンの選択肢</summary>
/// <param name="Id">エンティティ ID</param>
/// <param name="TableName">表示名（テーブル名）</param>
public sealed record EntityChoice(Guid Id, string TableName);
