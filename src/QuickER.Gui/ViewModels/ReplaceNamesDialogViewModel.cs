using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.Model;
using QuickER.Resources;
using QuickER.Services;

namespace QuickER.ViewModels;

/// <summary>一括の置換の一覧（変更前後の名前・選択・置けない理由）の ViewModel</summary>
/// <remarks>
/// <para>
/// 1 行は 1 つの名前で、名前の中の一致した箇所は全部置き換える。前後の綴りが同じ名前は並べない。
/// </para>
/// <para>
/// <b>どの時点でも、選んだ行を全部当てた図は、名前の入力の判定（<see cref="NameInputRules"/>）が全部受け付ける。</b>
/// チェックを変えるたびに、選んだ行を全部当てた図を 1 回で判定し、断られた行のチェックを外す（途中の形を見ないので、
/// 2 つの名前を入れ替える一括も置ける）。チェックを外すと、外した行の元の名前を使うはずだった行も外れることがある。
/// </para>
/// <para>
/// 外れている行を選べるかは、同じ名前ができるかを範囲（テーブル名どうし・同じテーブルのカラムどうし）の数え上げで、
/// ほかの理由（制約名・生成する C# の名前）を、前に断られた行だけ 1 行ずつ図の判定で求め直す。前に断られた行が
/// <see cref="MaxRetriedRows"/> を超えるときは求め直さず、選べるままにして理由を出す（選べば判定し、断られれば外れる）。
/// </para>
/// </remarks>
public sealed partial class ReplaceNamesDialogViewModel : ObservableObject
{
    /// <summary>チェックを変えるたびに、選べるかを 1 行ずつ求め直す行の数の上限（1 行ごとに図全体を判定するため）</summary>
    private const int MaxRetriedRows = 30;

    /// <summary>置き換える前の図</summary>
    private readonly ErDiagram _diagram;

    /// <summary>重複を見る範囲ごとの、行と行にならない名前</summary>
    private readonly List<Scope> _scopes = [];

    /// <summary>一覧からのチェックの変更を処理している間か（連動して変えるチェックの通知を受け流す）</summary>
    private bool _isUpdatingSelection;

    /// <summary>図と検索の条件から一覧を作り、置ける行を全部選ぶ</summary>
    /// <param name="entities">図のテーブル</param>
    /// <param name="diagram">図のモデル（<paramref name="entities"/> と同じ図。変えない）</param>
    /// <param name="query">検索語（前後の空白を除いた形。空でない）</param>
    /// <param name="replacement">置き換える文字（前後の空白を除いた形。空なら消す）</param>
    /// <param name="caseSensitive">大文字小文字を区別するか</param>
    internal ReplaceNamesDialogViewModel(
        IReadOnlyCollection<EntityViewModel> entities,
        ErDiagram diagram,
        string query,
        string replacement,
        bool caseSensitive
    )
    {
        _diagram = diagram;
        Introduction =
            replacement.Length == 0
                ? string.Format(Strings.Replace_IntroductionDelete, query)
                : string.Format(Strings.Replace_Introduction, query, replacement);

        var tableScope = new Scope([]);
        _scopes.Add(tableScope);
        var rows = new List<ReplaceNamesRowViewModel>();

        foreach (var entity in entities)
        {
            AddName(tableScope, entity, null, entity.TableName);

            var columnScope = new Scope([
                .. diagram.Queries.Where(q =>
                    q.EntityId == entity.Id && q.Implementation == QueryImplementationKind.Dsl
                ),
            ]);

            foreach (var column in entity.Columns)
            {
                AddName(columnScope, entity, column, column.Name);
            }

            if (columnScope.Rows.Count > 0)
            {
                _scopes.Add(columnScope);
            }
        }

        Rows = rows;

        foreach (var scope in _scopes)
        {
            RefuseRowsCapturingConditions(scope);
        }

        SelectAll();

        void AddName(Scope scope, EntityViewModel entity, ColumnViewModel? column, string name)
        {
            var newName = NameReplacement.ReplaceAll(name, query, replacement, caseSensitive);

            if (string.Equals(name, newName, StringComparison.Ordinal))
            {
                scope.FixedNames.Add(name);

                return;
            }

            var row = new ReplaceNamesRowViewModel(
                new ElementRename(entity, column, name, newName),
                NameInputRules.FindByNameAlone(
                    column?.Id ?? entity.Id,
                    name,
                    newName,
                    column is null
                )
                    is { } refusal
                    ? Describe(refusal)
                    : null,
                OnRowSelectionChanged
            );
            scope.Rows.Add(row);
            rows.Add(row);
        }
    }

    /// <summary>何を何に置き換えるかの文</summary>
    public string Introduction { get; }

    /// <summary>名前が変わる行（図の並びの順。テーブル名の次にそのカラム名）</summary>
    public IReadOnlyList<ReplaceNamesRowViewModel> Rows { get; }

    /// <summary>選んだ件数の文</summary>
    public string SelectedCountText =>
        string.Format(Strings.Replace_SelectedCount, Rows.Count(row => row.IsSelected), Rows.Count);

    /// <summary>1 行でも選んでいるか</summary>
    public bool HasSelection => Rows.Any(row => row.IsSelected);

    /// <summary>選んだ行の改名（図の並びの順）</summary>
    internal IReadOnlyList<ElementRename> SelectedRenames =>
        Rows.Where(row => row.IsSelected).Select(row => row.Rename).ToList();

    /// <summary>置ける行を全部選ぶ（同じ名前になる行どうしは、どちらにするか決められないので選ばない）</summary>
    [RelayCommand]
    private void SelectAll() => SetAll(isSelected: true);

    /// <summary>全部の行のチェックを外す</summary>
    [RelayCommand]
    private void ClearAll() => SetAll(isSelected: false);

    /// <summary>渡した行のチェックをまとめて切り替える（全部選んでいれば外し、そうでなければ選べる行を選ぶ）</summary>
    /// <param name="rows">切り替える行</param>
    internal void Toggle(IReadOnlyList<ReplaceNamesRowViewModel> rows)
    {
        if (rows.All(row => row.IsSelected))
        {
            UpdateSelection([], () => Clear(rows));

            return;
        }

        var added = rows.Where(row => !row.IsSelected).ToHashSet();
        UpdateSelection(
            added,
            () =>
            {
                foreach (var row in rows)
                {
                    // 前の行を選んだことで選べなくなる行があるので、同じ名前ができるかは 1 行ずつその時点で見る
                    if (!row.IsSelected && row.IsSelectable && !IsTaken(row))
                    {
                        row.IsSelected = true;
                    }
                }
            }
        );
    }

    /// <summary>断る理由の文</summary>
    private static string Describe(NameInputRefusal refusal) =>
        NameInputMessages.Describe(refusal, CultureInfo.CurrentUICulture);

    /// <summary>行のチェックが変わったとき、選択を判定し直す</summary>
    private void OnRowSelectionChanged(ReplaceNamesRowViewModel row)
    {
        if (!_isUpdatingSelection)
        {
            UpdateSelection(row.IsSelected ? [row] : [], () => { });
        }
    }

    /// <summary>全部の行のチェックを変える</summary>
    private void SetAll(bool isSelected) =>
        UpdateSelection(
            [],
            () =>
            {
                Clear(Rows);

                foreach (var row in Rows)
                {
                    row.IsSelected = isSelected && row.Refusal is null;
                }
            }
        );

    private static void Clear(IReadOnlyList<ReplaceNamesRowViewModel> rows)
    {
        foreach (var row in rows)
        {
            row.IsSelected = false;
        }
    }

    /// <summary>チェックを変える処理を実行し、断られる行を外して、件数を 1 回だけ通知する</summary>
    /// <param name="added">
    /// 利用者が新しく選んだ行（断られたら、前から選んでいた行でなくこの行を外す）。全部を選ぶとき・外すときは空
    /// </param>
    /// <param name="update">チェックを変える処理</param>
    private void UpdateSelection(HashSet<ReplaceNamesRowViewModel> added, Action update)
    {
        _isUpdatingSelection = true;

        try
        {
            update();
            RemoveRefusedRows(added);
            RefreshStates();
        }
        finally
        {
            _isUpdatingSelection = false;
        }

        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>選んだ行を全部当てた図が受け付けられるまで、断られる行のチェックを外す</summary>
    private void RemoveRefusedRows(HashSet<ReplaceNamesRowViewModel> added)
    {
        // 外した行の元の名前が、ほかの行の新しい名前とぶつかることがあるので、外す行が無くなるまで繰り返す
        while (true)
        {
            _scopes.ForEach(RemoveDuplicates);

            var selected = Rows.Where(row => row.IsSelected).ToList();
            var refused = FindRefusals(selected);

            if (refused.Count == 0)
            {
                return;
            }

            var culprits = added.Where(row => row.IsSelected).ToList();

            if (culprits.Exists(refused.ContainsKey))
            {
                culprits.RemoveAll(row => !refused.ContainsKey(row));
            }
            else if (culprits.Count == 0)
            {
                culprits = [.. refused.Keys];
            }

            foreach (var row in culprits)
            {
                row.IsSelected = false;
                row.Rejection = refused.GetValueOrDefault(row) ?? refused.Values.First();
            }
        }
    }

    /// <summary>行を全部当てた図の判定が断る行と、その理由</summary>
    private Dictionary<ReplaceNamesRowViewModel, NameInputRefusal> FindRefusals(
        IReadOnlyCollection<ReplaceNamesRowViewModel> rows
    )
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var rowsById = rows.ToDictionary(row => row.ElementId);

        return NameInputRules
            .FindForRenames(
                _diagram,
                rows.ToDictionary(row => row.ElementId, row => (string?)row.NewName)
            )
            .ToDictionary(refusal => rowsById[refusal.ElementId]);
    }

    /// <summary>範囲の中で同じ名前ができる行のチェックを外す</summary>
    private static void RemoveDuplicates(Scope scope)
    {
        while (true)
        {
            var counts = CountFinalNames(scope);
            var clashing = scope
                .Rows.Where(row => row.IsSelected && counts[row.NewName] > 1)
                .ToList();

            if (clashing.Count == 0)
            {
                return;
            }

            Clear(clashing);
        }
    }

    /// <summary>今の選択のまま行を選ぶと、同じ範囲に同じ名前ができるか</summary>
    private bool IsTaken(ReplaceNamesRowViewModel row) =>
        IsTaken(row, CountFinalNames(_scopes.Find(scope => scope.Rows.Contains(row))!));

    private static bool IsTaken(ReplaceNamesRowViewModel row, Dictionary<string, int> counts)
    {
        // 自分の今の名前が新しい名前と同じ（大文字小文字だけの変更）なら、その 1 つは数えない
        var own = SchemaNames.AreSame(row.IsSelected ? row.NewName : row.OldName, row.NewName);

        return counts.GetValueOrDefault(row.NewName) > (own ? 1 : 0);
    }

    /// <summary>各行を選べるかと注意の文を求め直す</summary>
    private void RefreshStates()
    {
        _scopes.ForEach(RefreshStates);

        // 図の判定に断られたことのある行を、今の選択に 1 行ずつ足して判定し直す
        foreach (var row in Rows.Where(row => row.IsSelected))
        {
            row.Rejection = null;
        }

        var rejected = Rows.Where(row => row.Rejection is not null && row.IsSelectable).ToList();

        var reserved = rejected.Where(IsReserved).ToList();
        var retried = rejected.Except(reserved).ToList();

        if (reserved.Count > 0)
        {
            // 固定の名前とのぶつかりは、行どうしで影響しないので、まとめて 1 回で判定する
            var refusals = FindRefusals([.. Rows.Where(row => row.IsSelected), .. reserved]);
            reserved.ForEach(row =>
                row.SetState(!refusals.ContainsKey(row), Describe(row.Rejection!))
            );
        }

        if (retried.Count > MaxRetriedRows)
        {
            retried.ForEach(row => row.SetState(isSelectable: true, Describe(row.Rejection!)));

            return;
        }

        foreach (var row in retried)
        {
            var refusals = FindRefusals([.. Rows.Where(other => other.IsSelected), row]);
            var refusal = refusals.GetValueOrDefault(row) ?? refusals.Values.FirstOrDefault();
            row.SetState(refusal is null, Describe(refusal ?? row.Rejection!));
        }

        static bool IsReserved(ReplaceNamesRowViewModel row) =>
            row.Rejection is { Counterpart: NameInputCounterpart.GeneratedCode };
    }

    /// <summary>範囲の中の同じ名前だけで、各行を選べるかと注意の文を求め直す</summary>
    private static void RefreshStates(Scope scope)
    {
        var counts = CountFinalNames(scope);
        var rowsByNewName = scope.Rows.ToLookup(row => row.NewName, SchemaNames.Comparer);

        foreach (var row in scope.Rows)
        {
            if (row.Refusal is not null)
            {
                row.SetState(isSelectable: false, row.Refusal);

                continue;
            }

            var twin = rowsByNewName[row.NewName]
                .FirstOrDefault(other => other != row && other.Refusal is null);

            if (IsTaken(row, counts))
            {
                row.SetState(
                    isSelectable: false,
                    twin is { IsSelected: true }
                        ? string.Format(Strings.Replace_RefusalSameAsSelected, twin.OldName)
                        : Describe(
                            new NameInputRefusal(
                                row.ElementId,
                                row.NewName,
                                NameInputRefusalReason.Duplicate,
                                row.IsTable
                                    ? NameInputCounterpart.Table
                                    : NameInputCounterpart.Column,
                                FindHolder(scope, row)
                            )
                        )
                );

                continue;
            }

            row.SetState(
                isSelectable: true,
                twin is not null && !row.IsSelected
                    ? string.Format(Strings.Replace_NoteTwin, twin.OldName)
                    : null
            );
        }
    }

    /// <summary>今の選択を当てた後に、行の新しい名前を持っているほかの要素の名前（そのままの綴り）</summary>
    private static string FindHolder(Scope scope, ReplaceNamesRowViewModel row) =>
        scope
            .FixedNames.Concat(
                scope
                    .Rows.Where(other => other != row)
                    .Select(other => other.IsSelected ? other.NewName : other.OldName)
            )
            .First(name => SchemaNames.AreSame(name, row.NewName));

    /// <summary>今の選択を当てた後の名前ごとの数</summary>
    private static Dictionary<string, int> CountFinalNames(Scope scope)
    {
        var counts = new Dictionary<string, int>(SchemaNames.Comparer);

        foreach (
            var name in scope.FixedNames.Concat(
                scope.Rows.Select(row => row.IsSelected ? row.NewName : row.OldName)
            )
        )
        {
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        return counts;
    }

    /// <summary>条件に残る古い名前を新しい名前として使う行を、置けない行にする</summary>
    /// <remarks>
    /// 新しい名前が条件で読めない改名（<c>ab1 → 1</c>）では、名前付きクエリの条件は書き換わらずに <c>ab1</c> のまま残る。
    /// 同じ一括で別のカラムが <c>ab1</c> になると、その条件は黙って別のカラムを指す。古い名前を使う条件が無ければ置ける。
    /// </remarks>
    private static void RefuseRowsCapturingConditions(Scope scope)
    {
        foreach (
            var kept in scope.Rows.Where(row =>
                !row.IsTable && !QueryConditionParser.IsReadableColumnName(row.NewName)
            )
        )
        {
            var capturing = scope
                .Rows.Where(row =>
                    row != kept
                    && row.Refusal is null
                    && SchemaNames.AreSame(row.NewName, kept.OldName)
                )
                .ToList();

            if (capturing.Count == 0)
            {
                continue;
            }

            var query = scope.ConditionQueries.FirstOrDefault(q =>
                q.Condition is { } condition
                && QueryColumnReferences.FindInCondition(condition, kept.OldName) is { Count: > 0 }
            );

            if (query is null)
            {
                continue;
            }

            foreach (var row in capturing)
            {
                row.Refusal = string.Format(
                    Strings.Replace_RefusalCondition,
                    query.Name,
                    kept.OldName
                );
            }
        }
    }

    /// <summary>重複を見る範囲 1 つ（テーブル名どうしか、1 つのテーブルのカラム名どうし）</summary>
    /// <param name="ConditionQueries">範囲のカラム名を条件に使いうる名前付きクエリ（テーブル名の範囲では空）</param>
    private sealed record Scope(IReadOnlyList<QueryDefinition> ConditionQueries)
    {
        /// <summary>名前が変わる行</summary>
        public List<ReplaceNamesRowViewModel> Rows { get; } = [];

        /// <summary>この置換では変わらない名前</summary>
        public List<string> FixedNames { get; } = [];
    }
}

/// <summary>一括の置換の一覧の 1 行（1 つの名前）</summary>
public sealed class ReplaceNamesRowViewModel : ObservableObject
{
    /// <summary>チェックが変わったときに呼ぶ通知先</summary>
    private readonly Action<ReplaceNamesRowViewModel> _onSelectionChanged;

    private bool _isSelected;

    private bool _isSelectable;

    private string? _note;

    /// <summary>行を作る</summary>
    /// <param name="rename">改名</param>
    /// <param name="refusal">ほかの行に依らず置けない理由（置けるなら null）</param>
    /// <param name="onSelectionChanged">チェックが変わったときに呼ぶ通知先</param>
    internal ReplaceNamesRowViewModel(
        ElementRename rename,
        string? refusal,
        Action<ReplaceNamesRowViewModel> onSelectionChanged
    )
    {
        Rename = rename;
        Refusal = refusal;
        TableName = rename.Entity.TableName;
        _onSelectionChanged = onSelectionChanged;
    }

    /// <summary>この行の改名</summary>
    internal ElementRename Rename { get; }

    /// <summary>名前を変える要素の Id</summary>
    internal Guid ElementId => Rename.Column?.Id ?? Rename.Entity.Id;

    /// <summary>ほかの行の選択に依らず置けない理由（置けるなら null）</summary>
    internal string? Refusal { get; set; }

    /// <summary>選んだときに図の判定が断った、最後の理由（断られたことが無いか、今は選んでいるなら null）</summary>
    internal NameInputRefusal? Rejection { get; set; }

    /// <summary>テーブル名の行か（偽ならカラム名の行）</summary>
    public bool IsTable => Rename.Column is null;

    /// <summary>種類の表示（テーブルかカラム）</summary>
    public string KindText => IsTable ? Strings.Replace_KindTable : Strings.Replace_KindColumn;

    /// <summary>テーブル名（カラムの行なら、そのカラムを持つテーブル。変更前の名前）</summary>
    public string TableName { get; }

    /// <summary>変更前の名前</summary>
    public string OldName => Rename.OldName;

    /// <summary>変更後の名前</summary>
    public string NewName => Rename.NewName;

    /// <summary>この行を置き換えるか</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _onSelectionChanged(this);
            }
        }
    }

    /// <summary>今の選択のまま、この行を選べるか</summary>
    public bool IsSelectable
    {
        get => _isSelectable;
        private set => SetProperty(ref _isSelectable, value);
    }

    /// <summary>選べない理由か、選ぶときの注意（無ければ null）</summary>
    public string? Note
    {
        get => _note;
        private set => SetProperty(ref _note, value);
    }

    /// <summary>選べるかと注意の文を当てる</summary>
    internal void SetState(bool isSelectable, string? note)
    {
        IsSelectable = isSelectable;
        Note = note;
    }
}
