using System.Data.Common;
using QuickER.Dialects;
using QuickER.Provider.Resources;

namespace QuickER.Provider;

/// <summary>取込が素の名前で図へ入れるスキーマの、DB での名前</summary>
/// <remarks>
/// 図のスキーマの名前（<c>ErDiagram.TableSchema</c>）が DB に無ければ、表を 1 つも読まずに例外で止める。止めないと、同期の差分が図の全部の表を
/// 「追加」と見て、DB 取込が図を空にする。取込の中で確かめるので、同期・DB 取込・CLI のどれも同じに止まる。QuickER はスキーマを作らない。
/// </remarks>
public static class ImportedTableSchema
{
    /// <summary>DB にあるスキーマの名前を、DB の綴りで返す</summary>
    /// <param name="conn">取込の接続</param>
    /// <param name="dialect">方言名（既定のスキーマの名前を持つ方言）</param>
    /// <param name="limit">方言の識別子の長さの上限</param>
    /// <param name="findSql">
    /// <c>@schema</c> と同じ名前のスキーマの綴りを 1 件返し、無ければ 0 件を返すクエリ（システムのスキーマは返さない）
    /// </param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ <c>null</c>）</param>
    /// <param name="commandTimeoutSeconds">実行タイムアウト（秒）</param>
    /// <param name="ct">キャンセルトークン</param>
    /// <remarks>
    /// 指定が無ければ、DB へ問い合わせずに方言の既定のスキーマを返す。表の振り分けには、図の綴りでなくここが返す DB の綴りを使う
    /// （大文字小文字を区別しない DB では、図の <c>Sales</c> が DB の <c>sales</c> を指す）。
    /// </remarks>
    /// <exception cref="InvalidOperationException">スキーマの名前を SQL に書けないとき、DB に無いとき</exception>
    public static async Task<string> FindAsync(
        DbConnection conn,
        string dialect,
        IdentifierLengthLimit limit,
        string findSql,
        string? tableSchema,
        int commandTimeoutSeconds,
        CancellationToken ct
    )
    {
        if (tableSchema is null)
        {
            return DefaultTableSchemas.Find(dialect)
                ?? throw new ArgumentException(
                    $"The dialect '{dialect}' has no default schema name.",
                    nameof(dialect)
                );
        }

        SqlNameText.ValidateTableSchema(tableSchema, limit);

        await using var cmd = DbCommands.CreateForSchema(
            conn,
            findSql,
            tableSchema,
            commandTimeoutSeconds
        );

        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string
            ?? throw new InvalidOperationException(
                string.Format(Strings.Import_TableSchemaNotFound, tableSchema)
            );
    }
}
