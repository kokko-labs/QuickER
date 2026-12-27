using QuickER.Model;

namespace QuickER.Provider.Sqlite;

/// <summary>SQLite の STRICT の表が受ける列の型の判定</summary>
/// <remarks>
/// <para>
/// STRICT の表は、列の宣言の型が INT・INTEGER・REAL・TEXT・BLOB・ANY のどれか（大文字小文字は問わない・引数なし）でなければ、表を作る文も
/// <c>ALTER TABLE … ADD COLUMN</c> も断る（型の無い列も断る）。同期スクリプトは図の型の表記（<see cref="Column.DataType"/>）をそのまま書き、
/// 2 語以上の表記と、引数が数値でない表記だけを二重引用符で包む（<see cref="SqliteDdlGenerator.BuildColumnDefinition"/>）。受ける 6 つはどれも包まない形なので、
/// 判定は図の型の表記で行う。
/// </para>
/// <para>
/// 前後に空白のある型の表記は、DDL・同期の入口（<c>SqlTypeText</c>）が先に断るので、この判定へ届かない（空白を除かずに比べる）。
/// </para>
/// </remarks>
internal static class SqliteStrictTypes
{
    private static readonly string[] Accepted = ["INT", "INTEGER", "REAL", "TEXT", "BLOB", "ANY"];

    /// <summary>STRICT の表がこの型の表記の列を受けるか（6 つの型の名前のどれかと大文字小文字を無視して同じ）</summary>
    /// <param name="dataType">図の型の表記</param>
    internal static bool Accepts(string? dataType) =>
        dataType is not null
        && Array.Exists(
            Accepted,
            name => string.Equals(name, dataType, StringComparison.OrdinalIgnoreCase)
        );
}

/// <summary>取込が持ち帰る、SQLite の STRICT の表の事実（足す列の型を限る）</summary>
/// <param name="TableName">STRICT の表の名前（DB の綴り）</param>
internal sealed record SqliteStrictTable(string TableName) : ITableColumnTypeRestriction
{
    /// <inheritdoc/>
    public string? RefusedTypeOf(Column column) =>
        SqliteStrictTypes.Accepts(column.DataType) ? null : column.DataType;
}
