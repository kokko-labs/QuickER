using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider.Sync.TableRebuilds;

/// <summary>テーブル再構築で rowid の別名になる写す列の NULL の守り</summary>
internal static class TableRebuildRowidAlias
{
    /// <summary>
    /// 移送の前に NULL を断る写す列（<see cref="TableRebuildPlan.RowidAliasNullGuardColumn"/>）。合成後の主キーが単一列で、その宣言の型で
    /// DB が NULL を採番の値へ置き換え、live ではその列が同じ置き換えをする主キーでなかった写す列。無ければ null
    /// </summary>
    /// <remarks>
    /// <para>
    /// live でも置き換える主キー（SQLite の rowid の別名）だった列は NULL を持てないので印さない。型の変更・主キーの移動・複合の主キーの
    /// 縮小・主キーの付与のどれで別名になっても同じ判定になる。
    /// </para>
    /// <para>
    /// live の主キーが宣言の型で別名に当たっても、取込がその列の NULL 許容を補正したと告げた列
    /// （<see cref="SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted"/>）は別名でなかった（NULL を持ちうる）とみなす。
    /// 列の制約の <c>INTEGER PRIMARY KEY DESC</c> は宣言の型だけでは別名と区別できず、取込が主キーの索引の有無で見分けて告げる。
    /// </para>
    /// </remarks>
    internal static string? NullGuardColumn(
        Entity live,
        Entity newDefinition,
        IReadOnlyList<string> copyColumns,
        SyncDialectCapabilities capabilities,
        IReadOnlyList<SchemaImportWarning> importWarnings
    )
    {
        var newKey = newDefinition.GetPrimaryKeyColumnsInOrder();

        if (
            newKey.Count != 1
            || !capabilities.SingleColumnPrimaryKeyReplacesNull(newKey[0].DataType)
            || !copyColumns.Any(c => SchemaNames.AreSame(c, newKey[0].Name))
        )
        {
            return null;
        }

        var liveKey = live.GetPrimaryKeyColumnsInOrder();
        var aliasInLive =
            liveKey.Count == 1
            && SchemaNames.AreSame(liveKey[0].Name, newKey[0].Name)
            && capabilities.SingleColumnPrimaryKeyReplacesNull(liveKey[0].DataType)
            && !importWarnings.Any(w =>
                w.Kind == SchemaImportWarningKind.PrimaryKeyNullabilityAdjusted
                && SchemaNames.AreSame(w.TableName, live.TableName)
                && SchemaNames.AreSame(w.Subject, liveKey[0].Name)
            );

        return aliasInLive ? null : newKey[0].Name;
    }
}
