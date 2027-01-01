using System.Text;
using QuickER.Db.UI.Resources;
using QuickER.Provider;

namespace QuickER.Db.UI;

/// <summary>DB が受け付けない変更の、理由と通し方の文</summary>
/// <remarks>
/// 差分一覧の、初めから選ばない追加の下の文（<see cref="Hold"/>）と、確認の詳細と保存した SQL の先頭の段落（<see cref="Stops"/>）が、
/// 同じ理由には同じ文を使う。理由の種類は網羅の switch で文にし、知らない種類は例外にする（黙って落とすと、止まる変更が知らされない）。
/// </remarks>
internal static class ChangeRefusalText
{
    private const string Indent = "    ";

    /// <summary>初めから選ばない理由と、追加するために一緒に選ぶ変更（理由が無ければ空）</summary>
    /// <param name="item">差分の項目</param>
    public static string Hold(SchemaDiffItem item)
    {
        var lines = item.Holds.Select(Reason).Distinct(StringComparer.Ordinal).ToList();

        // 1 つでも、この差分の変更では無くならない理由が残るなら、ほかの理由の相手だけを勧めない
        if (item.Holds.Count > 0 && item.Holds.All(hold => hold.WaitsFor.Count > 0))
        {
            lines.Add(
                string.Format(
                    Strings.SchemaSync_HoldWaitsFor,
                    string.Join(
                        " / ",
                        item.Holds.SelectMany(hold => hold.WaitsFor)
                            .Distinct()
                            .Select(waited => waited.Description)
                    )
                )
            );
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>このままでは DB が必ず断って同期が止まる変更の段落（無ければ空）</summary>
    /// <param name="changes">止まる変更</param>
    /// <param name="keepsEarlierChanges">止まる前に流れた変更が DB に残るか（DDL が巻き戻らない方言）</param>
    /// <param name="describe">変更の名指し</param>
    /// <remarks>詳細の欄は折り返さないので、変更・理由・一緒に選ぶ変更を別の行に書く。</remarks>
    public static string Stops(
        IReadOnlyList<StoppingChange> changes,
        bool keepsEarlierChanges,
        Func<SchemaDiffItem, string> describe
    )
    {
        if (changes.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(Strings.SchemaSync_StopsHeader).AppendLine();

        if (keepsEarlierChanges)
        {
            sb.AppendLine(Strings.SchemaSync_StopsKeepsEarlierChanges);
        }

        foreach (var change in changes)
        {
            sb.AppendLine("  • " + describe(change.Item));

            foreach (var reason in change.Reasons.Select(Reason).Distinct(StringComparer.Ordinal))
            {
                sb.AppendLine(Indent + reason);
            }

            if (change.PassesWith is { Count: > 0 } companions)
            {
                sb.AppendLine(Indent + Strings.SchemaSync_StopsPassesWith);

                foreach (var companion in companions)
                {
                    sb.AppendLine(Indent + "  - " + describe(companion));
                }
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>初めから選ばない理由 1 つの文</summary>
    private static string Reason(SelectionHold hold) =>
        hold.Reason switch
        {
            SelectionHoldReason.NameHeld => NameHeld(hold.ConstraintName, hold.HolderTable),
            SelectionHoldReason.NameFreedAfterSync => string.Format(
                Strings.SchemaSync_ReasonNameFreedAfterSync,
                hold.ConstraintName,
                hold.HolderTable
            ),
            SelectionHoldReason.SameForeignKeyExists => SameForeignKey(
                hold.HolderName,
                hold.HolderTable
            ),
            SelectionHoldReason.TypesRefused => TypesRefused(hold.Columns),
            SelectionHoldReason.RowsMayBeRefused => string.Format(
                Strings.SchemaSync_ReasonRowsMayBeRefused,
                TypedEnds(hold.Columns)
            ),
            SelectionHoldReason.ChildColumnNotNullable => ChildNotNullable(hold.Columns),
            _ => throw new ArgumentOutOfRangeException(nameof(hold), hold.Reason, null),
        };

    /// <summary>DB が必ず断る理由 1 つの文</summary>
    private static string Reason(RefusedChange refused) =>
        refused.Reason switch
        {
            RefusedChangeReason.NameHeld => NameHeld(refused.ConstraintName, refused.HolderTable),
            RefusedChangeReason.SameForeignKeyExists => SameForeignKey(
                refused.HolderName,
                refused.HolderTable
            ),
            RefusedChangeReason.TypesRefused => TypesRefused(refused.Columns),
            RefusedChangeReason.ChildColumnNotNullable => ChildNotNullable(refused.Columns),
            RefusedChangeReason.ComputedColumnInPrimaryKey => string.Format(
                Strings.SchemaSync_ReasonComputedColumnInPrimaryKey,
                Names(refused.Columns)
            ),
            RefusedChangeReason.ColumnHeldByForeignKey => string.Format(
                Strings.SchemaSync_ReasonColumnHeldByForeignKey,
                Names(refused.Columns),
                refused.HolderName,
                refused.HolderTable
            ),
            RefusedChangeReason.PrimaryKeyHeldByForeignKey => string.Format(
                Strings.SchemaSync_ReasonPrimaryKeyHeldByForeignKey,
                refused.HolderName,
                refused.HolderTable
            ),
            RefusedChangeReason.ReplacedConstraintKept => string.Format(
                Strings.SchemaSync_ReasonReplacedConstraintKept,
                refused.HolderName,
                refused.HolderTable
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(refused), refused.Reason, null),
        };

    private static string NameHeld(string name, string table) =>
        string.Format(Strings.SchemaSync_ReasonNameHeld, name, table);

    private static string SameForeignKey(string name, string table) =>
        string.Format(Strings.SchemaSync_ReasonSameForeignKeyExists, name, table);

    private static string TypesRefused(IReadOnlyList<SelectionHoldColumn> ends) =>
        string.Format(Strings.SchemaSync_ReasonTypesRefused, TypedEnds(ends));

    private static string ChildNotNullable(IReadOnlyList<SelectionHoldColumn> columns) =>
        string.Format(Strings.SchemaSync_ReasonChildColumnNotNullable, Names(columns));

    /// <summary>子の列と親の列を、型つきで並べる</summary>
    private static string TypedEnds(IReadOnlyList<SelectionHoldColumn> ends) =>
        string.Join(" → ", ends.Select(end => $"{end.Table}.{end.Column} {end.DataType}"));

    private static string Names(IReadOnlyList<SelectionHoldColumn> columns) =>
        string.Join(", ", columns.Select(column => $"{column.Table}.{column.Column}"));
}
