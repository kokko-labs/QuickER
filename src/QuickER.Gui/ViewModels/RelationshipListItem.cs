using CommunityToolkit.Mvvm.ComponentModel;

namespace QuickER.ViewModels;

/// <summary>リレーションの一覧の 1 行</summary>
/// <remarks>
/// 親と子の名前・種別・論理の印は、<see cref="Relationship"/> の通知がそのまま画面へ届く。
/// 行が持つのは制約名だけ。名前の無いリレーションの名前は図全体と対象 DBMS で決まり、
/// リレーション 1 本からは求められないので、一覧の作り直しがまとめて求めて入れる。
/// </remarks>
public sealed partial class RelationshipListItem : ObservableObject
{
    /// <summary>制約名（保存された名前、無ければ DDL が付ける名前。どちらも無ければ空）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasName))]
    private string _name = string.Empty;

    /// <summary><see cref="Name"/> が、保存された名前でなく DDL が付ける名前か</summary>
    [ObservableProperty]
    private bool _isDefaultName;

    /// <summary>行を作る</summary>
    /// <param name="relationship">図のリレーション</param>
    internal RelationshipListItem(RelationshipViewModel relationship) =>
        Relationship = relationship;

    /// <summary>図のリレーション</summary>
    public RelationshipViewModel Relationship { get; }

    /// <summary>出す制約名があるか（名前が無く、DB に外部キーを作らないリレーションは無い）</summary>
    public bool HasName => Name.Length > 0;
}
