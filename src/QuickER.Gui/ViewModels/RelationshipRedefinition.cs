using QuickER.Model;

namespace QuickER.ViewModels;

/// <summary>リレーションの定義（<see cref="MainViewModel.ApplyRelationshipRedefinition"/> が当てる、変更の後の値）</summary>
/// <param name="Type">種別</param>
/// <param name="ColumnPairs">列ペア（宣言順。多対多なら空）</param>
/// <param name="ConstraintName">制約名（前後の空白を除いた形。<c>null</c>＝名前なし）</param>
/// <param name="OnDelete">ON DELETE の参照アクション</param>
/// <param name="OnUpdate">ON UPDATE の参照アクション</param>
/// <param name="IsLogical">論理のリレーションか</param>
/// <param name="ExcludeFromGraphSave">グラフ保存の対象にしないか</param>
internal sealed record RelationshipRedefinition(
    RelationshipType Type,
    IReadOnlyList<RelationshipColumnPair> ColumnPairs,
    string? ConstraintName,
    ForeignKeyReferentialAction OnDelete,
    ForeignKeyReferentialAction OnUpdate,
    bool IsLogical,
    bool ExcludeFromGraphSave
);
