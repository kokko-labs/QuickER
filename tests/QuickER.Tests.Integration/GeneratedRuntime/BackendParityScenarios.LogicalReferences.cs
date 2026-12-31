using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 論理の外部キーに参照アクションを付けた表の、参照される行の削除のシナリオ。リモート面で組むので 5 つの実装先で流れる
/// </summary>
/// <remarks>
/// <para>
/// 論理の外部キーは DB に無いので、参照アクションは動かない。保存が消すのは、消すと言われた行と、<c>CascadeDelete</c> のときに
/// 消す行の下へナビゲーションで置いた行だけで、同じ保存で渡したほかの行は、古い値を持ったまま残る。EF Core は、設定が CASCADE の
/// 外部キーなら、消す行を指す追跡中の行を自分で消す。
/// </para>
/// <para>
/// 軸は、指す外部キー（<see cref="ParityFolderLink"/>）× 渡し方（<see cref="ParityFolderPath"/>）× 指す行の変更の有無 ×
/// <c>CascadeDelete</c>。1 つの外部キーを 1 本のシナリオにし、残りの組は行の番号を分けて 1 本の中に並べる（期待の名前が組を名指しする）。
/// </para>
/// <para>
/// 対照は、実際の外部キーの CASCADE（DB が子を消す。インメモリは外部キーを検査しないので残す＝受け入れた手の差）。受け入れた差は、
/// その手から後の比較を外すので、差の出る組を後ろに並べる。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    private static IEnumerable<ParityScenario> LogicalReferenceScenarios() =>
        Enum.GetValues<ParityFolderLink>().Select(LogicalReferenceScenario);

    private static ParityScenario LogicalReferenceScenario(ParityFolderLink link)
    {
        var cells = (
            from path in Enum.GetValues<ParityFolderPath>()
            where link != ParityFolderLink.ItemLogicalCascade || path != ParityFolderPath.List
            from edited in new[] { true, false }
            from cascadeDelete in new[] { false, true }
            select (path, edited, cascadeDelete)
        )
            .OrderBy(cell => DatabaseDeletesChild(link, cell.path, cell.cascadeDelete))
            .Select(
                (cell, index) =>
                    new DeleteReferencedFolderOp(
                        index + 1,
                        link,
                        cell.path,
                        cell.edited,
                        cell.cascadeDelete
                    )
            )
            .ToList();

        return new(
            $"logical-reference-delete-{Kebab(link)}",
            cells.SelectMany(cell => cell.Seeds()).ToList(),
            cells.SelectMany(ExpectChild).ToList()
        );
    }

    /// <summary>消すフォルダーを指す行を、保存でなく DB の参照アクションが消すか（実際の CASCADE が消すフォルダーを指し、保存は消さない）</summary>
    private static bool DatabaseDeletesChild(
        ParityFolderLink link,
        ParityFolderPath path,
        bool cascadeDelete
    ) =>
        link is ParityFolderLink.RealCascade or ParityFolderLink.LogicalAndRealCascade
        && !SaveDeletesChild(path, cascadeDelete);

    /// <summary>消すフォルダーを指す行を、保存が自分で消すか（消す行の下に置いて <c>CascadeDelete</c> で保存する）</summary>
    private static bool SaveDeletesChild(ParityFolderPath path, bool cascadeDelete) =>
        path == ParityFolderPath.Nested && cascadeDelete;

    /// <summary>1 つの組の手と、その後の 2 行の期待</summary>
    private static IEnumerable<ParityOp> ExpectChild(DeleteReferencedFolderOp cell)
    {
        var label =
            $"{Kebab(cell.Link)}-{Kebab(cell.Path)}-{(cell.Edited ? "edited" : "unchanged")}"
            + $"-cascade-delete-{(cell.CascadeDelete ? "on" : "off")}";
        var item = cell.Link == ParityFolderLink.ItemLogicalCascade;
        var child = $"{(item ? "folder_items" : "folders")}/{cell.ChildId}";
        var byDatabase = DatabaseDeletesChild(cell.Link, cell.Path, cell.CascadeDelete);

        yield return byDatabase
            ? new DeviatingOp(cell, ParityDeviation.ParentDeleteWithChildren)
            : cell;
        yield return ParityExpect.NoStateRow($"{label}-boss", $"folders/{cell.BossId}");

        if (byDatabase || SaveDeletesChild(cell.Path, cell.CascadeDelete))
        {
            yield return ParityExpect.NoStateRow($"{label}-child", child);
            yield break;
        }

        // 消す行の下の行は CascadeDelete のときだけ保存の対象になるので、入れ子で渡した変更は書かれない
        var written = cell.Edited && cell.Path != ParityFolderPath.Nested;

        // 残る行は、外部キーに消えたフォルダーのキーを持ったまま（SET NULL・SET DEFAULT でも変わらない）
        yield return ParityExpect.StateRow(
            $"{label}-child",
            child,
            $"{(item ? "caption" : "name")}='{(written ? "edited" : "child")}'",
            cell.Link switch
            {
                ParityFolderLink.LogicalSetNull => $"shortcut={cell.BossId}",
                ParityFolderLink.LogicalSetDefault => $"template={cell.BossId}",
                ParityFolderLink.ItemLogicalCascade => $"home={cell.BossId}",
                _ => $"parent={cell.BossId}",
            }
        );
        yield return ParityExpect.Outcome($"{label}-saved", $"saved={(written ? 2 : 1)}");
    }

    /// <summary>列挙の値の名前を、小文字と <c>-</c> でつないだ形にする</summary>
    private static string Kebab<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        string.Concat(
            value
                .ToString()
                .Select(
                    (c, i) =>
                        char.IsUpper(c)
                            ? (i == 0 ? "" : "-") + char.ToLowerInvariant(c)
                            : c.ToString()
                )
        );
}
