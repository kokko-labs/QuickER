using System.Collections.Generic;

namespace QuickER.Provider;

/// <summary>差分の追加を初めから選ばない理由の種類</summary>
public enum SelectionHoldReason
{
    /// <summary>足す制約の名前を、DB に残る制約が使っている</summary>
    NameHeld,

    /// <summary>
    /// 足す表の制約の名前を、この同期で主キーを無くせる表の主キーが使っている（主キーを外す文は表の追加より後なので、同期の後に空く）
    /// </summary>
    NameFreedAfterSync,

    /// <summary>同じ定義の外部キーが DB に残っている（同じ定義を 2 本持てない方言）</summary>
    SameForeignKeyExists,

    /// <summary>両端の列の型の組を DB が受け付けない</summary>
    TypesRefused,

    /// <summary>両端の列の型の組では、足せても、親と同じ値の子の行を DB が断ることがある</summary>
    RowsMayBeRefused,

    /// <summary>SET NULL の外部キーの子の列が NULL を持てない</summary>
    ChildColumnNotNullable,
}

/// <summary>差分の追加を初めから選ばない理由 1 つ（<see cref="InitialSelection.Apply"/> が付ける）</summary>
/// <remarks>
/// 理由の種類ごとに埋まる材料が違う。名前と定義の理由は <see cref="HolderTable"/>・<see cref="HolderName"/>、型と NULL の理由は
/// <see cref="Columns"/> を持つ。画面はこの材料から文を組み立てる（警告の文字列には畳まない）。
/// </remarks>
public sealed record SelectionHold
{
    /// <summary>理由の種類</summary>
    public required SelectionHoldReason Reason { get; init; }

    /// <summary>足す制約の名前（スクリプトが付ける名前）</summary>
    public required string ConstraintName { get; init; }

    /// <summary>名前か定義を持つ DB の制約の表（型と NULL の理由では空）</summary>
    public string HolderTable { get; init; } = string.Empty;

    /// <summary>名前か定義を持つ DB の制約の名前（型と NULL の理由では空）</summary>
    public string HolderName { get; init; } = string.Empty;

    /// <summary>断られる列（型の理由は子の列と親の列の 2 つ、NULL の理由は NULL を持てない子の列。ほかの理由では空）</summary>
    public IReadOnlyList<SelectionHoldColumn> Columns { get; init; } = [];

    /// <summary>一緒に選ぶとこの理由が無くなる変更（空なら、この同期で選べる変更では無くならない）</summary>
    /// <remarks>
    /// 無くす道が 2 つ以上あるとき（表の削除と制約の削除など）は、そのうちの 1 つ。どの道でも無くなったかは
    /// <see cref="InitialSelection.ItemsToFollow"/> が選ばれた変更から判定し直す。
    /// </remarks>
    public IReadOnlyList<SchemaDiffItem> WaitsFor { get; init; } = [];
}

/// <summary>理由が名指しする列</summary>
/// <param name="Table">表</param>
/// <param name="Column">列</param>
/// <param name="DataType">いま選んでいる変更を流した後の型</param>
public sealed record SelectionHoldColumn(string Table, string Column, string DataType);
