namespace QuickER.Provider;

/// <summary>名前を持つ制約の種類（制約名が重なるかの判定に使う）</summary>
public enum ConstraintNameKind
{
    /// <summary>主キー</summary>
    PrimaryKey,

    /// <summary>一意制約</summary>
    UniqueConstraint,

    /// <summary>外部キー</summary>
    ForeignKey,
}

/// <summary>制約 1 つが使う名前（<see cref="ConstraintNameCollisions.Collide"/> が比べる単位）</summary>
/// <param name="Name">制約名（DB にある名前か、DDL・同期が付ける実効名）</param>
/// <param name="Table">制約の表（外部キーは子の表）</param>
/// <param name="Kind">制約の種類</param>
public readonly record struct ConstraintNameUse(string Name, string Table, ConstraintNameKind Kind)
{
    /// <summary>
    /// 外部キーの列（並びのとおり）を先頭に持つキーが、外部キーを付ける時点の表にあると分かっているか（分からなければ偽）
    /// </summary>
    /// <remarks>
    /// MySQL は、そのキーがあれば外部キーと同じ名前の索引を作らないので、同じ表の一意制約と名前を共有できる。ほかの方言と、外部キーでない
    /// 制約の答えは変わらない。
    /// </remarks>
    public bool UsesExistingIndex { get; init; }
}
