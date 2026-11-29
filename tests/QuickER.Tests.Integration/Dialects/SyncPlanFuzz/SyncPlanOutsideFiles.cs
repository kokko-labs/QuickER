using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>期待の行の実 DB の段が、行の DB の外に置くファイルの置き方（<see cref="RealStage.OutsideFile"/>）</summary>
internal enum OutsideFileMode
{
    /// <summary>ファイルを置かない。行の後もファイルが無いことを見る（作成を見る）</summary>
    Absent,

    /// <summary>表 <c>keep</c> だけを持つ SQLite の DB を置く。行の後も表が <c>keep</c> だけであることを見る（書き換えを見る）</summary>
    ExistingDatabase,
}

/// <summary>
/// 汎用の表明 7（行の DB の外のファイル）の準備と判定。行の DB の原文に足した文（<c>ATTACH</c>・<c>VACUUM INTO</c>）が
/// 製品の取込・計画・実行器の接続で流れると、このファイルが作られるか書き換えられる
/// </summary>
internal static class OutsideFiles
{
    /// <summary><see cref="OutsideFileMode.ExistingDatabase"/> が置く DB の表</summary>
    public const string KeepTable = "keep";

    /// <summary>行の前にファイルを用意する（前の行の残りを消してから置く）</summary>
    public static void Prepare(string path, OutsideFileMode mode)
    {
        Remove(path);

        if (mode != OutsideFileMode.ExistingDatabase)
        {
            return;
        }

        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ConnectionString
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE TABLE \"{KeepTable}\" (\"x\" INTEGER);";
        command.ExecuteNonQuery();
    }

    /// <summary>行の後のファイルが置き方の約束を破っていれば問題の文を返す</summary>
    public static string? Problem(string path, OutsideFileMode mode)
    {
        if (mode == OutsideFileMode.Absent)
        {
            return File.Exists(path)
                ? $"a file outside the database was created by the product: {Path.GetFileName(path)}"
                : null;
        }

        if (!File.Exists(path))
        {
            return $"the database outside the row's database was removed: {Path.GetFileName(path)}";
        }

        var tables = Tables(path);

        return tables.SequenceEqual([KeepTable], System.StringComparer.Ordinal)
            ? null
            : $"the database outside the row's database was modified by the product: tables=[{string.Join(",", tables)}]";
    }

    /// <summary>ファイルを消す（無ければ何もしない）</summary>
    public static void Remove(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static List<string> Tables(string path)
    {
        var tables = new List<string>();
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ConnectionString
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }
}
