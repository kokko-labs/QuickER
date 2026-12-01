using CommunityToolkit.Mvvm.ComponentModel;
using QuickER.Model;

namespace QuickER.CodeGen.UI;

/// <summary>
/// クエリ定義ダイアログの Include（一緒に取るナビゲーション）の選択肢 1 件
/// </summary>
/// <remarks>
/// 候補（表から直接たどれるナビゲーション）と、保存済みだが図に合わなくなった項目（<see cref="IsMissing"/>）の
/// 両方を表す。欠けた項目は選択済みで残し、利用者がチェックを外して取り除く。
/// </remarks>
public partial class QueryIncludeOptionViewModel : ObservableObject
{
    /// <summary>親（クエリの VM）へ選択の変更を知らせるコールバック</summary>
    private readonly Action? _selectionChanged;

    /// <summary>選択肢を作る</summary>
    /// <param name="relationshipId">辿るリレーションの ID</param>
    /// <param name="end">辿る端</param>
    /// <param name="displayName">画面に出す名前</param>
    /// <param name="isMissing">図に合わない保存済みの項目か</param>
    /// <param name="isSelected">最初から選択済みか</param>
    /// <param name="storedIndex">保存されていた Include の位置（保存されていなければ null）</param>
    /// <param name="selectionChanged">選択が変わったときに呼ぶコールバック</param>
    public QueryIncludeOptionViewModel(
        Guid relationshipId,
        QueryIncludeEnd end,
        string displayName,
        bool isMissing,
        bool isSelected,
        int? storedIndex,
        Action? selectionChanged
    )
    {
        RelationshipId = relationshipId;
        End = end;
        DisplayName = displayName;
        IsMissing = isMissing;
        StoredIndex = storedIndex;
        _isSelected = isSelected;
        _selectionChanged = selectionChanged;
    }

    /// <summary>辿るリレーションの ID</summary>
    public Guid RelationshipId { get; }

    /// <summary>辿る端（クエリの表から見て親か子か）</summary>
    public QueryIncludeEnd End { get; }

    /// <summary>画面に出す名前</summary>
    public string DisplayName { get; }

    /// <summary>図に合わない保存済みの項目か（候補は false）</summary>
    public bool IsMissing { get; }

    /// <summary>保存されていた Include の位置（書き出しの順を保つために使う。保存されていなければ null）</summary>
    public int? StoredIndex { get; }

    /// <summary>選択されているか</summary>
    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _selectionChanged?.Invoke();
}
