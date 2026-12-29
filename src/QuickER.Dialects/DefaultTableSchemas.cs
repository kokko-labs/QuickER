using System.Collections.ObjectModel;

namespace QuickER.Dialects;

/// <summary>スキーマを書いていないテーブルが属する、既定のスキーマの名前の方言ごとの宣言</summary>
/// <remarks>
/// <para>
/// 図がスキーマの名前（<c>ErDiagram.TableSchema</c>）を指定していないときに、取込が素の名前で図へ入れるスキーマ・同期の SQL が付ける
/// スキーマの正本。<c>dbo</c> と <c>public</c> の綴りは、ここだけに書く。
/// </para>
/// <para>
/// <c>null</c> は、既定のスキーマの名前を図が持たない方言（MySQL＝接続のデータベース・Oracle＝接続のユーザー・SQLite）。この方言では、図の
/// スキーマの名前も使わない。既定値を持たない（5 方言を明示して書き、知らない方言名は例外にする）。
/// </para>
/// </remarks>
public static class DefaultTableSchemas
{
    /// <summary>方言名（<see cref="DialectNames"/> の正規の綴り）→ 既定のスキーマの名前</summary>
    private static readonly IReadOnlyDictionary<string, string?> SchemaByDialect =
        new ReadOnlyDictionary<string, string?>(
            new Dictionary<string, string?>
            {
                { DialectNames.SqlServer, "dbo" },
                { DialectNames.PostgreSql, "public" },
                { DialectNames.MySql, null },
                { DialectNames.Oracle, null },
                { DialectNames.Sqlite, null },
            }
        );

    /// <summary>既定のスキーマの名前（名前を図が持たない方言は <c>null</c>）</summary>
    /// <param name="dialect">方言名（大文字小文字を問わない）</param>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static string? Find(string dialect)
    {
        var name =
            DialectNames.Find(dialect)
            ?? throw new ArgumentException($"Unknown dialect name: '{dialect}'.", nameof(dialect));

        return SchemaByDialect[name];
    }

    /// <summary>図のスキーマの名前のうち、この方言で使う値（指定が無いか、既定のスキーマの名前を図が持たない方言なら <c>null</c>）</summary>
    /// <param name="dialect">方言名（大文字小文字を問わない）</param>
    /// <param name="tableSchema">図のスキーマの名前（<c>ErDiagram.TableSchema</c>）</param>
    /// <remarks>図の値は対象の方言を切り替えても残るので、書き出す側は図の値をそのまま使わず、必ずここを通す。</remarks>
    /// <exception cref="ArgumentException">知らない方言名</exception>
    public static string? Resolve(string dialect, string? tableSchema) =>
        Find(dialect) is null ? null : tableSchema;
}
