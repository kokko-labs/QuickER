using System.Text;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Services;

/// <summary>テーブル名・カラム名の中の検索語を探し、置き換えた名前を作って、置けるかを判定する</summary>
/// <remarks>
/// 探すのは部分一致で、名前の同一性の判定ではない（同一性は <see cref="SchemaNames"/> が決める）。
/// </remarks>
internal static class NameReplacement
{
    /// <summary>名前の中で検索語に一致する箇所の開始位置（左から順・重ならない）</summary>
    /// <param name="text">テーブル名かカラム名</param>
    /// <param name="query">検索語（空なら一致しない）</param>
    /// <param name="caseSensitive">大文字小文字を区別するか</param>
    /// <remarks>
    /// 比較は文字の並び（Ordinal）で行うので、一致した箇所の長さはいつも検索語の長さと同じになる。
    /// 一致した箇所の次の文字から探し直す（<c>aaa</c> の中の <c>aa</c> は 1 か所）。
    /// </remarks>
    public static IEnumerable<int> FindOccurrences(string? text, string query, bool caseSensitive)
    {
        if (string.IsNullOrEmpty(text) || query.Length == 0)
        {
            yield break;
        }

        var comparison = caseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        var start = text.IndexOf(query, comparison);

        while (start >= 0)
        {
            yield return start;

            start = text.IndexOf(query, start + query.Length, comparison);
        }
    }

    /// <summary>名前の中の一致した箇所をすべて置き換えた名前（前後の空白を除いた形）</summary>
    /// <param name="name">テーブル名かカラム名</param>
    /// <param name="query">検索語</param>
    /// <param name="replacement">置き換える文字（空なら一致した箇所を消す）</param>
    /// <param name="caseSensitive">大文字小文字を区別するか</param>
    public static string ReplaceAll(
        string name,
        string query,
        string replacement,
        bool caseSensitive
    )
    {
        var builder = new StringBuilder(name.Length);
        var copied = 0;

        foreach (var start in FindOccurrences(name, query, caseSensitive))
        {
            builder.Append(name, copied, start - copied).Append(replacement);
            copied = start + query.Length;
        }

        return SchemaNames.ToStoredForm(
            builder.Append(name, copied, name.Length - copied).ToString()
        );
    }

    /// <summary>名前の中の 1 か所だけを置き換えた名前（前後の空白を除いた形）と、その中の置き換えた文字の終わりの位置</summary>
    /// <param name="name">テーブル名かカラム名</param>
    /// <param name="start">置き換える箇所の開始位置</param>
    /// <param name="length">置き換える箇所の長さ</param>
    /// <param name="replacement">置き換える文字（前後の空白を除いた形。空なら一致した箇所を消す）</param>
    /// <remarks>
    /// 保存した名前と置き換える文字は前後に空白を持たないので、先頭の空白が落ちるのは先頭の一致を消したときだけで、
    /// 終わりの位置（0）はずれない。
    /// </remarks>
    public static (string NewName, int ReplacedEnd) ReplaceAt(
        string name,
        int start,
        int length,
        string replacement
    ) =>
        (
            SchemaNames.ToStoredForm(name[..start] + replacement + name[(start + length)..]),
            start + replacement.Length
        );

    /// <summary>置き換えた後の名前を、ほかの名前に依らず置けない理由（置けるなら null）</summary>
    /// <param name="oldName">置き換える前の名前</param>
    /// <param name="newName">置き換えた後の名前（前後の空白を除いた形）</param>
    /// <param name="isTable">テーブル名か（カラム名なら偽）</param>
    /// <remarks>
    /// <para>
    /// 名前の設定口（<see cref="ViewModels.EntityViewModel.TableName"/>・<see cref="ViewModels.ColumnViewModel.Name"/>）は
    /// 重複だけを断るので、ここを先に通さないと DDL の入口が断る名前が図に入る。1 件ずつの置換と一括の置換が同じ判定を通す。
    /// </para>
    /// <para>
    /// 置き換える前から空だったスキーマ・テーブルの部分は理由にしない（この置換が空にしたのではないため）。
    /// 識別子の長さの上限と表せない文字も理由にしない（プロパティパネルと同じく、受け付けて知らせる）。
    /// </para>
    /// </remarks>
    public static NameReplacementRefusal? FindRefusal(string oldName, string newName, bool isTable)
    {
        if (newName.Length == 0)
        {
            return NameReplacementRefusal.Empty;
        }

        if (NameControlCharacters.Contains(newName))
        {
            return NameReplacementRefusal.ControlCharacter;
        }

        if (!isTable)
        {
            return null;
        }

        var (oldSchema, oldTable) = SchemaQualifiedName.Split(oldName);
        var (newSchema, newTable) = SchemaQualifiedName.Split(newName);

        return BecomesEmpty(oldSchema, newSchema) || BecomesEmpty(oldTable, newTable)
            ? NameReplacementRefusal.EmptyTablePart
            : null;

        // スキーマの部分が無い（null）のは空ではない。無かった所に空の部分ができるのは、この置換が作った空
        static bool BecomesEmpty(string? before, string? after) =>
            after is not null
            && string.IsNullOrWhiteSpace(after)
            && (before is null || !string.IsNullOrWhiteSpace(before));
    }

    /// <summary>改名を、名前付きクエリの条件へ当ててよい順に並べる</summary>
    /// <param name="renames">まとめて当てる改名</param>
    /// <remarks>
    /// 条件の中の列名は 1 件ずつ書き換えるので、<c>a1 → a2</c> と <c>a2 → a3</c> を同時に当てるときは後者を先にする。
    /// 逆の順だと、<c>a1</c> を指す条件が <c>a3</c> になって別の列を指す。元に戻すときは、この逆の順に逆の向きで当てる。
    /// 新しい名前が旧名の輪になることは、同じ置換を全部の名前に当てる限り無い（輪が来ても、どれも 1 回ずつ返す）。
    /// </remarks>
    public static IReadOnlyList<ElementRename> InConditionOrder(
        IReadOnlyList<ElementRename> renames
    )
    {
        var ordered = new List<ElementRename>(renames.Count);

        foreach (var group in renames.GroupBy(rename => (rename.Entity, rename.Column is null)))
        {
            var byOldName = new Dictionary<string, ElementRename>(SchemaNames.Comparer);

            foreach (var rename in group)
            {
                byOldName.TryAdd(rename.OldName, rename);
            }

            var visited = new HashSet<ElementRename>(ReferenceEqualityComparer.Instance);
            var waiting = new Stack<ElementRename>();

            foreach (var rename in group)
            {
                // 新しい名前を旧名に持つ改名を先に当てる。その改名も同じ理由で待つので、鎖の端までたどってから戻る
                var next = rename;

                while (next is not null && visited.Add(next))
                {
                    waiting.Push(next);
                    byOldName.TryGetValue(next.NewName, out next);
                }

                while (waiting.TryPop(out var ready))
                {
                    ordered.Add(ready);
                }
            }
        }

        return ordered;
    }
}

/// <summary>置き換えた後の名前を置けない理由</summary>
internal enum NameReplacementRefusal
{
    /// <summary>名前が空になる</summary>
    Empty,

    /// <summary>テーブル名のスキーマの部分か、テーブルの部分が空になる</summary>
    EmptyTablePart,

    /// <summary>改行などの、名前に置けない文字が入る</summary>
    ControlCharacter,
}

/// <summary>テーブルかカラムの改名 1 件</summary>
/// <param name="Entity">改名するテーブル（カラムの改名ならそのカラムを持つテーブル）</param>
/// <param name="Column">改名するカラム（テーブルの改名なら null）</param>
/// <param name="OldName">改名の前の名前</param>
/// <param name="NewName">改名の後の名前</param>
internal sealed record ElementRename(
    EntityViewModel Entity,
    ColumnViewModel? Column,
    string OldName,
    string NewName
)
{
    /// <summary>名前が変わるか（大文字小文字だけの違いも変わると数える）</summary>
    public bool ChangesName => !string.Equals(OldName, NewName, StringComparison.Ordinal);
}
