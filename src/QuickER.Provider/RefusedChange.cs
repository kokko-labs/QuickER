using System.Collections.Generic;

namespace QuickER.Provider;

/// <summary>選んだ変更を DB が必ず断る理由の種類</summary>
public enum RefusedChangeReason
{
    /// <summary>作る制約の名前を、その文を流す時点の DB の制約か、同じ計画が先に作る制約が使っている</summary>
    NameHeld,

    /// <summary>同じ定義の外部キーが、その文を流す時点の DB に在る（同じ定義を 2 本持てない方言）</summary>
    SameForeignKeyExists,

    /// <summary>両端の列の型の組を DB が受け付けない</summary>
    TypesRefused,

    /// <summary>SET NULL の外部キーの子の列が NULL を持てない</summary>
    ChildColumnNotNullable,

    /// <summary>主キーへ入れられない計算列を、新しい主キーが含む</summary>
    ComputedColumnInPrimaryKey,

    /// <summary>計画が残す外部キーが、列の変更を断らせる</summary>
    ColumnHeldByForeignKey,

    /// <summary>計画が残す外部キーが、主キーを外す文を断らせる（ほかに使える索引が無い。MySQL）</summary>
    PrimaryKeyHeldByForeignKey,

    /// <summary>
    /// 作り直しの新しい側が通ると言い切れず、外すと元へも戻せないので、同じ名前の古い側を外さずに残す
    /// </summary>
    ReplacedConstraintKept,
}

/// <summary>選んだ変更のうち、このまま流すと DB が必ず断るもの 1 つ（<see cref="SyncPlan.RefusedChanges"/>）</summary>
/// <remarks>
/// 計画はその変更を外さず、文も流す（DB がそこで断って止まる）。画面と保存した SQL が、流す前に別の欄で知らせる。理由の種類ごとに埋まる
/// 材料が違う：名前と定義の理由・列の変更の理由・主キーの理由・残した古い側の理由は <see cref="HolderTable"/>・<see cref="HolderName"/>、型と NULL と計算列の
/// 理由・列の変更の理由は <see cref="Columns"/> を持つ。
/// </remarks>
public sealed record RefusedChange
{
    /// <summary>理由の種類</summary>
    public required RefusedChangeReason Reason { get; init; }

    /// <summary>断られる変更（利用者が選んだ項目。計画が足した文が断られるときは、その文の元になった選んだ項目）</summary>
    public required SchemaDiffItem Item { get; init; }

    /// <summary>作る制約の名前（スクリプトが付ける名前。列の変更と主キーの理由では空）</summary>
    public string ConstraintName { get; init; } = string.Empty;

    /// <summary>相手の制約の表（外部キーは子の表。相手が無い理由では空）</summary>
    public string HolderTable { get; init; } = string.Empty;

    /// <summary>相手の制約の名前（相手が無い理由では空）</summary>
    public string HolderName { get; init; } = string.Empty;

    /// <summary>断られる列と、流した後の型（型の理由は子の列と親の列の 2 つ。名前と定義の理由では空）</summary>
    public IReadOnlyList<SelectionHoldColumn> Columns { get; init; } = [];
}
