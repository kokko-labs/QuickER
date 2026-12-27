using System.Collections.ObjectModel;

namespace QuickER.Dialects;

/// <summary>型の名前に使える語の、方言ごとの宣言</summary>
/// <remarks>
/// 型の表記を SQL へ書けるかの判定と、SQLite の列の型の書き方だけが読む。4 方言に共通の、複数語の名前と後ろに置ける語の並びは、
/// 判定の側が持つ。既定値を持たない（5 方言を明示して書き、知らない方言名は例外にする）。
/// </remarks>
public static class TypeNameWords
{
    /// <summary>方言名（<see cref="DialectNames"/> の正規の綴り）→ 任意の 2 語以上の型を書けるか</summary>
    /// <remarks>
    /// SQLite の列の型は任意の語の並びで、宣言した文字のまま持つ（QuickER は 2 語以上の型を二重引用符で包んで書く）。
    /// ほかの 4 方言の複数語の型は、決まった名前だけ。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, bool> AcceptsAnyWordsByDialect =
        new ReadOnlyDictionary<string, bool>(
            new Dictionary<string, bool>
            {
                { DialectNames.SqlServer, false },
                { DialectNames.PostgreSql, false },
                { DialectNames.MySql, false },
                { DialectNames.Oracle, false },
                { DialectNames.Sqlite, true },
            }
        );

    /// <summary>方言名（<see cref="DialectNames"/> の正規の綴り）→ 型の 1 語目に来ても、型の名前として読まれない語</summary>
    /// <remarks>
    /// 表の作成・列の追加・列の変更のどれか 1 つの文でも、型の名前として読まれない語を持つ。Oracle だけにある。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> NonTypeByDialect =
        new ReadOnlyDictionary<string, IReadOnlySet<string>>(
            new Dictionary<string, IReadOnlySet<string>>
            {
                { DialectNames.SqlServer, Words() },
                { DialectNames.PostgreSql, Words() },
                { DialectNames.MySql, Words() },
                {
                    DialectNames.Oracle,
                    Words(
                        "ANNOTATIONS",
                        "OPTIONS",
                        "ENCRYPT",
                        "DECRYPT",
                        "RESERVABLE",
                        "SORT",
                        "CONSTRAINTS"
                    )
                },
                { DialectNames.Sqlite, Words() },
            }
        );

    /// <summary>任意の 2 語以上の型を書けるか</summary>
    /// <param name="dialect">方言名（大文字小文字を問わない）</param>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static bool AcceptsAnyWords(string dialect) => AcceptsAnyWordsByDialect[Find(dialect)];

    /// <summary>型の 1 語目に来ても、型の名前として読まれない語（大文字小文字を問わずに比べる）</summary>
    /// <param name="dialect">方言名（大文字小文字を問わない）</param>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static IReadOnlySet<string> NonTypeFirstWords(string dialect) =>
        NonTypeByDialect[Find(dialect)];

    private static string Find(string dialect) =>
        DialectNames.Find(dialect)
        ?? throw new ArgumentException($"Unknown dialect name: '{dialect}'.", nameof(dialect));

    private static HashSet<string> Words(params string[] words) =>
        new(words, StringComparer.OrdinalIgnoreCase);
}
