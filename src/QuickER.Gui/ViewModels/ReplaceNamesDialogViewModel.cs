using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
/// 行を選べるかは、今の選択のままその行を選ぶと同じ名前ができるかで決める。チェックを変えるたびに、同じ範囲
/// （テーブル名どうし・同じテーブルのカラムどうし）の行だけを求め直す。チェックを外すと、外した行の元の名前を使うはずだった行も
/// 選べなくなるので、その行のチェックも外す。どの時点でも、選んだ行を全部当てた図に、新しくできる重複は無い。
/// </para>
/// </remarks>
public sealed partial class ReplaceNamesDialogViewModel : ObservableObject
{
    /// <summary>重複を見る範囲ごとの、行と行にならない名前</summary>
    private readonly List<Scope> _scopes = [];

    /// <summary>一覧からのチェックの変更を処理している間か（連動して変えるチェックの通知を受け流す）</summary>
    private bool _isUpdatingSelection;

    /// <summary>図と検索の条件から一覧を作り、置ける行を全部選ぶ</summary>
    /// <param name="entities">図のテーブル</param>
    /// <param name="queries">図の名前付きクエリ</param>
    /// <param name="query">検索語（前後の空白を除いた形。空でない）</param>
    /// <param name="replacement">置き換える文字（前後の空白を除いた形。空なら消す）</param>
    /// <param name="caseSensitive">大文字小文字を区別するか</param>
    /// <param name="describeLimitViolation">対象 DBMS が受け付けない名前の説明（名前・テーブル名か。受け付けるなら null）</param>
    internal ReplaceNamesDialogViewModel(
        IReadOnlyCollection<EntityViewModel> entities,
        IReadOnlyList<QueryDefinition> queries,
        string query,
        string replacement,
        bool caseSensitive,
        Func<string, bool, string?> describeLimitViolation
    )
    {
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
                .. queries.Where(q =>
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
                NameReplacement.FindRefusal(name, newName, column is null) is { } refusal
                    ? Describe(refusal)
                    : null,
                describeLimitViolation(newName, column is null),
                OnRowSelectionChanged
            );
            row.Scope = scope;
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
    internal static void Toggle(IReadOnlyList<ReplaceNamesRowViewModel> rows)
    {
        var isSelected = !rows.All(row => row.IsSelected);

        foreach (var row in rows)
        {
            // 前の行を選んだことで選べなくなる行があるので、選べるかは 1 行ずつその時点で見る
            if (!isSelected || row.IsSelectable)
            {
                row.IsSelected = isSelected;
            }
        }
    }

    /// <summary>置けない理由の文</summary>
    internal static string Describe(NameReplacementRefusal refusal) =>
        refusal switch
        {
            NameReplacementRefusal.Empty => Strings.Replace_RefusalEmpty,
            NameReplacementRefusal.EmptyTablePart => Strings.Replace_RefusalEmptyTablePart,
            NameReplacementRefusal.ControlCharacter => Strings.Replace_RefusalControlCharacter,
            _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
        };

    /// <summary>同じ名前がすでにあるために置けないことの文</summary>
    internal static string DescribeDuplicate(string name, bool isTable) =>
        string.Format(
            isTable
                ? Strings.Replace_RefusalDuplicateTable
                : Strings.Replace_RefusalDuplicateColumn,
            name
        );

    /// <summary>行のチェックが変わったとき、同じ範囲の行だけを求め直す</summary>
    private void OnRowSelectionChanged(ReplaceNamesRowViewModel row)
    {
        if (_isUpdatingSelection)
        {
            return;
        }

        UpdateSelection(() => Refresh((Scope)row.Scope!));
    }

    /// <summary>全部の行のチェックを変え、全部の範囲を求め直す</summary>
    private void SetAll(bool isSelected) =>
        UpdateSelection(() =>
        {
            foreach (var row in Rows)
            {
                row.IsSelected = isSelected && row.Refusal is null;
            }

            foreach (var scope in _scopes)
            {
                Refresh(scope);
            }
        });

    /// <summary>チェックを連動して変える処理を実行し、件数を 1 回だけ通知する</summary>
    private void UpdateSelection(Action update)
    {
        _isUpdatingSelection = true;

        try
        {
            update();
        }
        finally
        {
            _isUpdatingSelection = false;
        }

        OnPropertyChanged(nameof(SelectedCountText));
        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>範囲の中で重複ができるチェックを外し、各行を選べるかと注意の文を求め直す</summary>
    private static void Refresh(Scope scope)
    {
        var counts = CountFinalNames(scope);

        // 外した行の元の名前が、ほかの行の新しい名前とぶつかることがあるので、外す行が無くなるまで繰り返す
        while (true)
        {
            var clashing = scope
                .Rows.Where(row => row.IsSelected && counts[row.NewName] > 1)
                .ToList();

            if (clashing.Count == 0)
            {
                break;
            }

            foreach (var row in clashing)
            {
                row.IsSelected = false;
            }

            counts = CountFinalNames(scope);
        }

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

            // 自分の今の名前が新しい名前と同じ（大文字小文字だけの変更）なら、その 1 つは数えない
            var own = SchemaNames.AreSame(row.IsSelected ? row.NewName : row.OldName, row.NewName);
            var isTaken = counts.GetValueOrDefault(row.NewName) > (own ? 1 : 0);

            if (isTaken)
            {
                row.SetState(
                    isSelectable: false,
                    twin is { IsSelected: true }
                        ? string.Format(Strings.Replace_RefusalSameAsSelected, twin.OldName)
                        : DescribeDuplicate(row.NewName, row.IsTable)
                );

                continue;
            }

            row.SetState(
                isSelectable: true,
                twin is not null && !row.IsSelected
                    ? string.Format(Strings.Replace_NoteTwin, twin.OldName)
                    : row.LimitViolation
            );
        }
    }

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
    /// <param name="limitViolation">対象 DBMS が新しい名前を受け付けないことの説明（受け付けるなら null）</param>
    /// <param name="onSelectionChanged">チェックが変わったときに呼ぶ通知先</param>
    internal ReplaceNamesRowViewModel(
        ElementRename rename,
        string? refusal,
        string? limitViolation,
        Action<ReplaceNamesRowViewModel> onSelectionChanged
    )
    {
        Rename = rename;
        Refusal = refusal;
        LimitViolation = limitViolation;
        TableName = rename.Entity.TableName;
        _onSelectionChanged = onSelectionChanged;
    }

    /// <summary>この行の改名</summary>
    internal ElementRename Rename { get; }

    /// <summary>重複を見る範囲（一覧だけが使う）</summary>
    internal object? Scope { get; set; }

    /// <summary>ほかの行の選択に依らず置けない理由（置けるなら null）</summary>
    internal string? Refusal { get; set; }

    /// <summary>対象 DBMS が新しい名前を受け付けないことの説明（受け付けるなら null。選ぶのは妨げない）</summary>
    internal string? LimitViolation { get; }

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
