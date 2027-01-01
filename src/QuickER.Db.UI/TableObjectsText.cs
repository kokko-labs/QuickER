using System.Text;
using QuickER.Db.UI.Resources;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Db.UI;

/// <summary>同期が変えるテーブルの、図に入らない設定（データベースにだけある物）を画面に書く文</summary>
/// <remarks>
/// <para>
/// 実行前の確認と、止まった同期の知らせが、同じ一覧を同じ形で出す。種類ごとの文言は <see cref="DatabaseObjectText"/> だけが持ち、
/// ここはテーブルごとの並べ方を決める。
/// </para>
/// <para>
/// 一覧は見せるだけで、変更が断られるとも通るとも答えない。差分・計画・スクリプトには使わず、保存するファイルにも書かない。
/// </para>
/// </remarks>
internal static class TableObjectsText
{
    /// <summary>列の名前の並びを折り返す幅（半角の字数。詳細の欄は折り返さないので、既定の幅に収まる所で行を分ける）</summary>
    private const int WrapWidth = 80;

    /// <summary>計画の文が変えるテーブルの名前（文の順。同じテーブルを重ねて返すことがある）</summary>
    /// <param name="plan">同期の計画</param>
    public static IReadOnlyList<string> ChangedTables(SyncPlan plan) =>
        [.. plan.Steps.Select(ChangedTable)];

    /// <summary>挙げたテーブルの設定の一覧（出すものが無ければ空）</summary>
    /// <param name="objects">挙げたテーブルの設定（読めなかったときは <c>null</c>）</param>
    /// <param name="dbms">読み取った DBMS の名前</param>
    public static string Describe(IReadOnlyList<SchemaTableObjects>? objects, string dbms)
    {
        if (objects is null)
        {
            return Strings.SchemaSync_TableObjectsUnread;
        }

        if (objects.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder()
            .AppendLine(
                string.Format(
                    Strings.SchemaSync_TableObjectsHeader,
                    objects.Count,
                    DatabaseObjectText.Count(objects.SelectMany(table => table.Objects))
                )
            )
            .AppendLine();

        foreach (var (table, items) in objects)
        {
            text.AppendLine(
                string.Format(
                    Strings.SchemaSync_TableObjectsTable,
                    SqlComment.Sanitize(table.TableName),
                    DatabaseObjectText.Count(items)
                )
            );

            foreach (var group in DatabaseObjectText.Group(items))
            {
                foreach (var item in group.Items)
                {
                    text.AppendLine(Line(group.Title, item));
                }
            }
        }

        if (DatabaseObjectText.UnreadNote(dbms) is { } note)
        {
            text.AppendLine().AppendLine(note);
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>文が変えるテーブル（外部キーの文は子のテーブル。親のテーブルは変えない）</summary>
    /// <exception cref="ArgumentOutOfRangeException">知らない種類の文（黙って落とすと、変えるテーブルの設定が出ない）</exception>
    private static string ChangedTable(SyncStep step) =>
        step switch
        {
            CreateTableStep s => s.TableName,
            DropTableStep s => s.TableName,
            AddColumnStep s => s.TableName,
            AlterColumnStep s => s.TableName,
            DropColumnStep s => s.TableName,
            DropPrimaryKeyStep s => s.TableName,
            AddPrimaryKeyStep s => s.TableName,
            DropUniqueConstraintStep s => s.TableName,
            AddUniqueConstraintStep s => s.TableName,
            DropForeignKeyStep s => s.ChildTable,
            AddForeignKeyStep s => s.ChildTable,
            SetTableDescriptionStep s => s.TableName,
            SetColumnDescriptionStep s => s.TableName,
            RebuildTableStep s => s.Rebuild.TableName,
            MoveColumnStep s => s.TableName,
            _ => throw new ArgumentOutOfRangeException(nameof(step), step.GetType(), null),
        };

    /// <summary>設定 1 つの行（名前の無い種類は、列の並びだけを折り返して書く）</summary>
    private static string Line(string title, DatabaseObjectTextItem item)
    {
        var target = SqlComment.Sanitize(item.Target);

        if (item.Name is not { } name)
        {
            return Wrap($"  {title}: ", target);
        }

        return $"  {title}: {SqlComment.Sanitize(name)}"
            + (target.Length == 0 ? string.Empty : $" ({target})")
            + string.Concat(item.Marks.Select(mark => $" [{mark}]"));
    }

    /// <summary>「, 」で区切った並びを、幅に収まる所で改行して字下げする</summary>
    private static string Wrap(string head, string list)
    {
        const string indent = "    ";
        var text = new StringBuilder(head);
        var used = WidthOf(head);
        var isFirst = true;

        foreach (var part in list.Split(", "))
        {
            var width = WidthOf(part) + 2;

            if (!isFirst)
            {
                text.Append(',');

                if (used + width > WrapWidth)
                {
                    text.AppendLine().Append(indent);
                    used = indent.Length;
                }
                else
                {
                    text.Append(' ');
                }
            }

            text.Append(part);
            used += width;
            isFirst = false;
        }

        return text.ToString();
    }

    /// <summary>等幅の欄での幅（半角の字数。日本語などの文字は 2 と数える）</summary>
    private static int WidthOf(string text) => text.Sum(c => c > 0xFF ? 2 : 1);
}
