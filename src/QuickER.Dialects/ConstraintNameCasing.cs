using System.Collections.ObjectModel;

namespace QuickER.Dialects;

/// <summary>DB が制約名（主キー・一意制約・外部キー）の大文字小文字を区別するかの、方言ごとの宣言</summary>
/// <remarks>
/// <para>
/// DB が大文字小文字だけが違う 2 つの名前を別の名前として持てるかの事実で、制約名が重なるかの判定（同期の計画・DDL の入口）だけが読む。
/// 図の名前の同一性（いつも大文字小文字を区別しない）とは別の規則で、図の制約と DB の制約を組にする判定・名前の入口の判定は読まない。
/// </para>
/// <para>
/// 既定値を持たない（5 方言を明示して書き、知らない方言名は例外にする）。docs の方言の表 <c>sync-capabilities</c> の行と
/// <c>DialectDocsTableTests.SyncCapabilitiesTable_MatchesDeclarations</c> が照合する。
/// </para>
/// </remarks>
public static class ConstraintNameCasing
{
    /// <summary>方言名（<see cref="DialectNames"/> の正規の綴り）→ DB が制約名の大文字小文字を区別するか</summary>
    /// <remarks>
    /// PostgreSQL・Oracle は、引用した識別子の綴りをそのまま持つ（QuickER はいつも引用して書く）。MySQL は制約名と索引名を区別しない。
    /// SQL Server は DB の照合順序で決まり、既定の照合順序は区別しない。区別する照合順序の DB では、受ける組も重なるとみなす（保守側）。
    /// SQLite は制約名を保存しないので、判定に届かない。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, bool> DistinguishesCaseByDialect =
        new ReadOnlyDictionary<string, bool>(
            new Dictionary<string, bool>
            {
                { DialectNames.SqlServer, false },
                { DialectNames.PostgreSql, true },
                { DialectNames.MySql, false },
                { DialectNames.Oracle, true },
                { DialectNames.Sqlite, false },
            }
        );

    /// <summary>DB が制約名の大文字小文字を区別するか</summary>
    /// <param name="dialect">方言名（大文字小文字を問わない）</param>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static bool DistinguishesCase(string dialect)
    {
        var name =
            DialectNames.Find(dialect)
            ?? throw new ArgumentException($"Unknown dialect name: '{dialect}'.", nameof(dialect));

        return DistinguishesCaseByDialect[name];
    }
}
