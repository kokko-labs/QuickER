using System;
using System.Collections.Generic;

namespace QuickER.Provider.Sync.Restore;

/// <summary>同期を流す前に知らせる、途中で止まると外れたまま残りうる制約</summary>
/// <remarks>
/// <para>
/// 中身は、戻す SQL の材料（<see cref="PlannedConstraintChanges.RestorableDrops"/>）と同じ。DDL を文ごとに確定する方言だけが知らせる
/// （まとめて巻き戻る方言は、止まれば制約も元に戻る）。
/// </para>
/// <para>
/// DB が文を断るかは読まない。必ず断られる文が先頭に在る計画でも、いつも全部を知らせる。断られる見込みで省くと、見込みが外れて先へ進んだ
/// 同期で、外れたままの制約を前もって知らせていないことになる。
/// </para>
/// </remarks>
public static class DetachedConstraintNotice
{
    /// <summary>知らせる制約（文の順。知らせることが無ければ空）</summary>
    /// <param name="changes">計画が DB の制約に加える変更</param>
    /// <param name="capabilities">方言の宣言</param>
    public static IReadOnlyList<PlannedConstraintDrop> Of(
        PlannedConstraintChanges changes,
        SyncDialectCapabilities capabilities
    )
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(capabilities);

        return capabilities.TransactionalDdl ? [] : changes.RestorableDrops;
    }
}
