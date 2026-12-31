using System.Text;
using QuickER.Db.UI.Resources;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;

namespace QuickER.Db.UI;

/// <summary>同期が外す制約と、外れたままの制約を画面に書く文</summary>
/// <remarks>
/// 流す前の知らせ・帯・モーダル・実行の確認の詳細が、同じ制約を同じ名前と定義で呼ぶ。制約の定義は SQL の語で書くので、表示言語に依らず同じ。
/// </remarks>
internal static class ConstraintText
{
    /// <summary>制約の名指し（<c>表.制約名</c>。名前の無い制約は表だけ）</summary>
    /// <param name="constraint">制約</param>
    public static string Name(SchemaConstraint constraint) =>
        constraint.Name is { } name ? $"{constraint.Table}.{name}" : constraint.Table;

    /// <summary>制約の定義（例：<c>FOREIGN KEY (CustomerId) → Customers (Id) ON DELETE CASCADE</c>）</summary>
    /// <param name="constraint">制約</param>
    public static string Definition(SchemaConstraint constraint)
    {
        var columns = string.Join(", ", constraint.Columns);

        return constraint.Kind switch
        {
            ConstraintNameKind.PrimaryKey => $"PRIMARY KEY ({columns})",
            ConstraintNameKind.UniqueConstraint => $"UNIQUE ({columns})",
            ConstraintNameKind.ForeignKey =>
                $"FOREIGN KEY ({columns}) → {constraint.ParentTable} ({string.Join(", ", constraint.ParentColumns)})"
                    + Action(" ON DELETE ", constraint.OnDelete)
                    + Action(" ON UPDATE ", constraint.OnUpdate),
            _ => throw new ArgumentOutOfRangeException(nameof(constraint), constraint.Kind, null),
        };
    }

    /// <summary>止まった同期が別の定義へ変える途中だったことの知らせ（途中でなければ <c>null</c>）</summary>
    /// <param name="missing">外れたままの制約</param>
    public static string? ChangeNote(MissingConstraint missing) =>
        missing.NewDefinition is { } definition
            ? string.Format(Strings.SchemaSync_MissingChangedTo, Definition(definition))
            : null;

    /// <summary>外れたままの制約と、戻らない自動採番の列の一覧（詳細の欄に出す。どちらも無ければ空）</summary>
    /// <remarks>
    /// 詳細の欄は折り返さないので、制約ごとに名指し・定義・知らせを別の行に書く（1 行に並べると、長い名前で ON DELETE が欄の外へ出る）。
    /// </remarks>
    /// <param name="missing">外れたままの制約</param>
    /// <param name="reasons">制約ごとの、戻せなかった理由（無いものは書かない）</param>
    /// <param name="lostAutoIncrements">指定が消えた自動採番の列</param>
    public static string List(
        IEnumerable<MissingConstraint> missing,
        IReadOnlyDictionary<MissingConstraint, string> reasons,
        IReadOnlyList<SchemaAutoIncrementColumn> lostAutoIncrements
    )
    {
        var sb = new StringBuilder();

        foreach (var row in missing)
        {
            sb.AppendLine($"  • {Name(row.Constraint)}");
            AppendIndented(Definition(row.Constraint));
            AppendIndented(ChangeNote(row));
            AppendIndented(reasons.GetValueOrDefault(row));
        }

        if (AutoIncrementNote(lostAutoIncrements) is { } note)
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.AppendLine(note);
        }

        return sb.ToString().TrimEnd();

        void AppendIndented(string? text)
        {
            foreach (var line in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
            {
                if (line.Length > 0)
                {
                    sb.AppendLine("    " + line);
                }
            }
        }
    }

    /// <summary>同期が外す制約の一覧（行き先ごとに小見出しと件数を付け、間を 1 行空ける。空の小見出しは書かない）</summary>
    /// <remarks>30 本を超えることがあるので、制約ごとに 1 行で書く。長い定義は横へ続くが、名前は先頭なので見える。</remarks>
    /// <param name="drops">外す制約（文の順）</param>
    public static string DetachedList(IReadOnlyList<PlannedConstraintDrop> drops)
    {
        return string.Join(
            Environment.NewLine + Environment.NewLine,
            drops
                .Select(drop => (Drop: drop, Group: GroupOf(drop.Kind)))
                .GroupBy(d => d.Group.Order)
                .OrderBy(group => group.Key)
                .Select(group =>
                    string.Join(
                        Environment.NewLine,
                        group
                            .Select(d =>
                                "  • "
                                + string.Format(
                                    d.Group.Line,
                                    $"{Name(d.Drop.Constraint)} — {Definition(d.Drop.Constraint)}"
                                )
                            )
                            .Prepend(string.Format(group.First().Group.Header, group.Count()))
                    )
                )
        );

        static (int Order, string Header, string Line) GroupOf(PlannedConstraintDropKind kind) =>
            kind switch
            {
                PlannedConstraintDropKind.Readded => (0, Strings.SchemaSync_DetachedReadded, "{0}"),
                PlannedConstraintDropKind.Renamed or PlannedConstraintDropKind.Changed => (
                    1,
                    Strings.SchemaSync_DetachedReplaced,
                    "{0}"
                ),
                PlannedConstraintDropKind.VanishesWithTableOrColumn => (
                    2,
                    Strings.SchemaSync_DetachedNotReadded,
                    Strings.SchemaSync_DetachedVanishes
                ),
                PlannedConstraintDropKind.ReplacedByPrimaryKey => (
                    2,
                    Strings.SchemaSync_DetachedNotReadded,
                    Strings.SchemaSync_DetachedReplacedByPrimaryKey
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
    }

    /// <summary>自動採番の指定が戻らないことの知らせ（消えた列が無ければ <c>null</c>）</summary>
    /// <param name="columns">指定が消えた自動採番の列</param>
    public static string? AutoIncrementNote(IReadOnlyList<SchemaAutoIncrementColumn> columns) =>
        columns.Count == 0
            ? null
            : string.Format(
                Strings.SchemaSync_AutoIncrementNotRestored,
                string.Join(", ", columns.Select(c => $"{c.TableName}.{c.ColumnName}"))
            );

    private static string Action(string keyword, ForeignKeyReferentialAction action) =>
        action == ForeignKeyReferentialAction.NoAction
            ? string.Empty
            : keyword + action.ToSqlText();
}
