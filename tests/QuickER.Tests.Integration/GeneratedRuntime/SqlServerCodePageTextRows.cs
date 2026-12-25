using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>列の型のバリエーションを持つ手書きのエンティティ（主キーと、Unicode でない文字列の型の全部・対照の nvarchar）</summary>
[Table("code_page_texts")]
[UniqueConstraint(nameof(Label), Name = "UQ_code_page_texts_label")]
public sealed class CodePageTextEntity : EntityBase
{
    /// <summary><c>code varchar(20)</c> の主キー</summary>
    [Key]
    [Column("code")]
    [SqlColumnType(SqlDbType.VarChar, Size = 20)]
    public string Code { get; set; } = string.Empty;

    /// <summary><c>varchar(20)</c></summary>
    [Column("name")]
    [SqlColumnType(SqlDbType.VarChar, Size = 20)]
    public string? Name { get; set; }

    /// <summary><c>char(20)</c></summary>
    [Column("fixed_name")]
    [SqlColumnType(SqlDbType.Char, Size = 20)]
    public string? FixedName { get; set; }

    /// <summary><c>varchar(8000)</c>（宣言の長さが nvarchar の上限の 4,000 字を超える）</summary>
    [Column("long_name")]
    [SqlColumnType(SqlDbType.VarChar, Size = 8000)]
    public string? LongName { get; set; }

    /// <summary><c>varchar(max)</c></summary>
    [Column("body")]
    [SqlColumnType(SqlDbType.VarChar, Size = -1)]
    public string? Body { get; set; }

    /// <summary><c>text</c></summary>
    [Column("legacy_body")]
    [SqlColumnType(SqlDbType.Text)]
    public string? LegacyBody { get; set; }

    /// <summary><c>nvarchar(20)</c>（対照）</summary>
    [Column("label")]
    [SqlColumnType(SqlDbType.NVarChar, Size = 20)]
    public string? Label { get; set; }
}

/// <summary>手書きのエンティティのリポジトリ（QuickER の SQL Server 実装）</summary>
public sealed class CodePageTextRepository(ISqlConnectionFactory connectionFactory)
    : SqlServerRepository<CodePageTextEntity, string>(connectionFactory);

/// <summary>書き込みのパラメータの型の行の入力</summary>
/// <param name="Column">値を入れる列（プロパティ名）</param>
/// <param name="Value">値</param>
/// <param name="Type">送るパラメータの型</param>
/// <param name="Size">送るパラメータの長さ</param>
public sealed record SqlServerTextParameterCase(
    string Column,
    string? Value,
    SqlDbType Type,
    int Size
);

/// <summary>Unicode でない文字列の列へ書く値の、パラメータの型の表（接続を開かない）</summary>
/// <remarks>
/// <c>varchar</c> のパラメータの文字は SqlClient が送る前にコードページへ変換するので、ASCII の外の文字は <c>nvarchar</c> で送り、
/// 列の照合順序への変換をサーバーに任せる。ASCII だけの値は列の型のまま送る（キーで引くときに索引の seek を保つ）。
/// </remarks>
public static class SqlServerTextParameterRows
{
    /// <summary>ASCII の外の文字だけの値</summary>
    internal const string Kanji = "\u65E5\u672C";

    /// <summary>表</summary>
    public static ScenarioTable<SqlServerTextParameterCase> Table { get; } =
        new(
            "SqlServerTextParameter",
            [
                Row("varchar-ascii", "Name", "abc", SqlDbType.VarChar, 20),
                Row("varchar-non-ascii", "Name", Kanji, SqlDbType.NVarChar, 20),
                Row("varchar-one-non-ascii", "Name", "ab\u00E9c", SqlDbType.NVarChar, 20),
                Row("varchar-empty", "Name", "", SqlDbType.VarChar, 20),
                Row("varchar-null", "Name", null, SqlDbType.VarChar, 20),
                Row("varchar-over-length", "Name", Many(21), SqlDbType.NVarChar, 21),
                Row("char-ascii", "FixedName", "abc", SqlDbType.Char, 20),
                Row("char-non-ascii", "FixedName", Kanji, SqlDbType.NVarChar, 20),
                Row("varchar-8000-ascii", "LongName", "abc", SqlDbType.VarChar, 8000),
                Row("varchar-8000-non-ascii", "LongName", Kanji, SqlDbType.NVarChar, 4000),
                Row("varchar-8000-at-4000", "LongName", Many(4000), SqlDbType.NVarChar, 4000),
                Row("varchar-8000-over-4000", "LongName", Many(4001), SqlDbType.NVarChar, -1),
                Row("varchar-max-ascii", "Body", "abc", SqlDbType.VarChar, -1),
                Row("varchar-max-non-ascii", "Body", Kanji, SqlDbType.NVarChar, -1),
                Row("text-ascii", "LegacyBody", "abc", SqlDbType.Text, 3),
                Row("text-non-ascii", "LegacyBody", Kanji, SqlDbType.NVarChar, 2),
                Row("nvarchar-non-ascii", "Label", Kanji, SqlDbType.NVarChar, 20),
                Row("nvarchar-ascii", "Label", "abc", SqlDbType.NVarChar, 20),
            ]
        );

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => [.. Table.Select(row => row.Id)];

    /// <summary>挿入・更新・キーの 3 つの束縛が、行の型と長さで送ることを表明する</summary>
    /// <param name="id">行の Id</param>
    public static void Run(string id)
    {
        var row = Table[id].Input;
        var metadata = EntitySaveMetadata.For(typeof(CodePageTextEntity));
        var entity = new CodePageTextEntity { Code = row.Value ?? "k" };
        typeof(CodePageTextEntity).GetProperty(row.Column)!.SetValue(entity, row.Value);

        using var insert = new SqlCommand();
        metadata.BindInsertParameters(insert, entity);
        Check(insert, $"@{row.Column}", row);

        using var update = new SqlCommand();
        metadata.BindUpdateParameters(update, entity);
        Check(update, $"@{row.Column}", row);

        // 主キーは varchar(20) なので、同じ型の列の行だけで見る
        if (row is { Column: "Name", Value: not null })
        {
            Check(update, "@key_id", row);

            using var byId = new SqlCommand();
            metadata.BindKeyParameter(byId, row.Value);
            Check(byId, "@id", row);

            using var byEntity = new SqlCommand();
            metadata.BindEntityKeyParameter(byEntity, entity);
            Check(byEntity, "@id", row);
        }
    }

    private static void Check(SqlCommand command, string name, SqlServerTextParameterCase row)
    {
        var parameter = command.Parameters[name];

        (parameter.SqlDbType, parameter.Size, parameter.Value)
            .Should()
            .Be((row.Type, row.Size, row.Value ?? (object)DBNull.Value), name);
    }

    /// <summary>ASCII の外の文字を並べた値</summary>
    private static string Many(int length) => new('\u65E5', length);

    private static ScenarioRow<SqlServerTextParameterCase> Row(
        string id,
        string column,
        string? value,
        SqlDbType type,
        int size
    ) =>
        new(
            id,
            null,
            $"{column} の列へ書く値を {type}({size}) で送る",
            new SqlServerTextParameterCase(column, value, type, size)
        );
}
