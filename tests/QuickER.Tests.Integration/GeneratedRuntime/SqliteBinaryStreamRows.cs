using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>行の番号の別名（<c>rowid</c>・<c>oid</c>・<c>_rowid_</c>）と同じ名前の列</summary>
public enum RowNumberColumns
{
    /// <summary>無い</summary>
    None,

    /// <summary><c>rowid</c></summary>
    Rowid,

    /// <summary><c>oid</c></summary>
    Oid,

    /// <summary><c>_rowid_</c></summary>
    Underscored,

    /// <summary>大文字小文字の違う <c>RowId</c></summary>
    MixedCase,

    /// <summary>3 つの名前の全部</summary>
    All,

    /// <summary>文字列の主キーの名前が <c>rowid</c></summary>
    Key,
}

/// <summary>無制限バイナリ列を持つ表の形</summary>
public enum BinaryTableForm
{
    /// <summary>印の無い表</summary>
    Plain,

    /// <summary><c>WITHOUT ROWID</c> の表</summary>
    WithoutRowid,

    /// <summary>格納の生成列のある表</summary>
    StoredGenerated,

    /// <summary>仮想の生成列のある表</summary>
    VirtualGenerated,

    /// <summary>列が一意</summary>
    Unique,

    /// <summary>列がほかの列との組で一意</summary>
    UniqueComposite,

    /// <summary>列が一意で、重複は無視する（<c>ON CONFLICT IGNORE</c>）</summary>
    UniqueIgnore,

    /// <summary>列が一意で、重複は相手の行を消す（<c>ON CONFLICT REPLACE</c>）</summary>
    UniqueReplace,

    /// <summary>列が一意で、重複は取引ごと戻す（<c>ON CONFLICT ROLLBACK</c>）</summary>
    UniqueRollback,

    /// <summary>列に一意でない索引がある</summary>
    Indexed,

    /// <summary>列を読む式の索引がある</summary>
    ExpressionIndexed,

    /// <summary>列が外部キーの子</summary>
    ForeignKeyChild,

    /// <summary>列が外部キーに参照されている（a の行の値を子が持つ）</summary>
    ForeignKeyParent,

    /// <summary>先頭が 0 の値を断る <c>CHECK</c> がある</summary>
    CheckRefusesZeros,

    /// <summary>0 だけの値を断るトリガーがある（<c>RAISE(ABORT)</c>）</summary>
    TriggerAbortsZeros,

    /// <summary>0 だけの値を取引ごと戻すトリガーがある（<c>RAISE(ROLLBACK)</c>）</summary>
    TriggerRollsBackZeros,

    /// <summary>0 だけの値への更新を、記録の行を残して黙って飛ばすトリガーがある（<c>RAISE(IGNORE)</c>）</summary>
    TriggerIgnoresZeros,

    /// <summary>接続に付けた別の DB の表（<c>main</c> にも同じ名前の表がある）</summary>
    Attached,
}

/// <summary>b の行が列に持つ値の種類（SQLite は列の型に依らず、どの種類も持てる）</summary>
public enum StoredValueKind
{
    /// <summary>バイナリ</summary>
    Blob,

    /// <summary>ASCII の外の文字を含む文字列</summary>
    Text,

    /// <summary>整数</summary>
    Integer,

    /// <summary>実数</summary>
    Real,
}

/// <summary>表の形 1 つ</summary>
/// <param name="Columns">行の番号の別名と同じ名前の列</param>
/// <param name="Form">表の形</param>
/// <param name="Stored">b の行の値の種類</param>
public sealed record SqliteBinaryStreamCase(
    RowNumberColumns Columns,
    BinaryTableForm Form,
    StoredValueKind Stored
)
{
    /// <summary>行の Id</summary>
    public string Id => $"{Columns}-{Form}-{Stored}";

    /// <summary>主キーの列の名前</summary>
    public string KeyColumn => Columns == RowNumberColumns.Key ? "rowid" : "id";

    /// <summary>列の値の重複を断るか、相手の行を消す表か</summary>
    public bool IsUnique =>
        Form
            is BinaryTableForm.Unique
                or BinaryTableForm.UniqueIgnore
                or BinaryTableForm.UniqueReplace
                or BinaryTableForm.UniqueRollback
                or BinaryTableForm.ForeignKeyParent;

    /// <summary>b の行の値の SQL</summary>
    public string StoredSql =>
        Stored switch
        {
            StoredValueKind.Text => "'日本'",
            StoredValueKind.Integer => "12345",
            StoredValueKind.Real => "1.5",
            _ => $"x'{SqliteBinaryStreamRows.StoredHex}'",
        };

    /// <summary>b の行の値の、表の写しでの書き方（バイナリは 16 進、ほかは種類を付けた値）</summary>
    public string StoredInTable =>
        Stored switch
        {
            StoredValueKind.Text => "text:日本",
            StoredValueKind.Integer => "integer:12345",
            StoredValueKind.Real => "real:1.5",
            _ => SqliteBinaryStreamRows.StoredHex,
        };

    /// <summary>b の行の値のバイト列の 16 進（口で読めない数なら null）</summary>
    public string? ReadableHex =>
        Stored switch
        {
            StoredValueKind.Text => Convert.ToHexString(Encoding.UTF8.GetBytes("日本")),
            StoredValueKind.Integer or StoredValueKind.Real => null,
            _ => SqliteBinaryStreamRows.StoredHex,
        };

    /// <summary>表と 3 行を作る文</summary>
    /// <remarks>
    /// <para>
    /// 行は a・b・c の順に入れるので、本当の行の番号は 1・2・3 になる。別名と同じ名前の列には 2・1・99 を入れ、番号と取り違えると
    /// a と b が入れ替わり、c はどの行にも当たらないようにする。
    /// </para>
    /// <para>列を書き換えた回数は、表の <c>payload_updates</c> に行の主キーで残る。</para>
    /// </remarks>
    public string Ddl()
    {
        string[] extra = Columns switch
        {
            RowNumberColumns.Rowid => ["rowid"],
            RowNumberColumns.Oid => ["oid"],
            RowNumberColumns.Underscored => ["_rowid_"],
            RowNumberColumns.MixedCase => ["RowId"],
            RowNumberColumns.All => ["rowid", "oid", "_rowid_"],
            _ => [],
        };
        var payload = Form switch
        {
            BinaryTableForm.Unique or BinaryTableForm.ForeignKeyParent => "BLOB UNIQUE",
            BinaryTableForm.UniqueIgnore => "BLOB UNIQUE ON CONFLICT IGNORE",
            BinaryTableForm.UniqueReplace => "BLOB UNIQUE ON CONFLICT REPLACE",
            BinaryTableForm.UniqueRollback => "BLOB UNIQUE ON CONFLICT ROLLBACK",
            BinaryTableForm.ForeignKeyChild => "BLOB REFERENCES payload_values(value)",
            BinaryTableForm.CheckRefusesZeros =>
                "BLOB CHECK (payload IS NULL OR hex(payload) NOT LIKE '00%')",
            _ => "BLOB",
        };
        string[] definitions =
        [
            $"\"{KeyColumn}\" TEXT NOT NULL PRIMARY KEY",
            .. extra.Select(name => $"\"{name}\" INTEGER NOT NULL"),
            "title TEXT NOT NULL",
            $"payload {payload}",
            .. Form switch
            {
                BinaryTableForm.StoredGenerated => (string[])
                    ["size INTEGER GENERATED ALWAYS AS (length(payload)) STORED"],
                BinaryTableForm.VirtualGenerated =>
                [
                    "size INTEGER GENERATED ALWAYS AS (length(payload)) VIRTUAL",
                ],
                BinaryTableForm.UniqueComposite => ["UNIQUE (title, payload)"],
                _ => [],
            },
        ];
        var names = string.Join(
            ", ",
            [$"\"{KeyColumn}\"", .. extra.Select(name => $"\"{name}\""), "title", "payload"]
        );
        string Row(string key, int number, string value) =>
            $"('{key}', {string.Concat(extra.Select(_ => $"{number}, "))}'{key.ToUpperInvariant()}', {value})";

        var whenZeros =
            "WHEN length(NEW.payload) > 0 AND NEW.payload = zeroblob(length(NEW.payload)) BEGIN";
        var zeros = $"{whenZeros} SELECT RAISE";

        return $"""
            CREATE TABLE payload_values (value BLOB NOT NULL PRIMARY KEY);
            INSERT INTO payload_values VALUES (x'{SqliteBinaryStreamRows.OtherHex}'), (x'{SqliteBinaryStreamRows.StoredHex}'), (x'{SqliteBinaryStreamRows.NewHex}'), (x'');
            CREATE TABLE payload_updates (row_key TEXT NOT NULL);
            CREATE TABLE docs ({string.Join(", ", definitions)}){(
                Form == BinaryTableForm.WithoutRowid ? " WITHOUT ROWID" : ""
            )};
            INSERT INTO docs ({names}) VALUES {Row("a", 2, $"x'{SqliteBinaryStreamRows.OtherHex}'")}, {Row("b", 1, StoredSql)}, {Row("c", 99, "NULL")};
            {Form switch
            {
                BinaryTableForm.Indexed => "CREATE INDEX ix_docs_payload ON docs (payload);",
                BinaryTableForm.ExpressionIndexed =>
                    "CREATE INDEX ix_docs_payload ON docs (length(payload));",
                BinaryTableForm.ForeignKeyParent =>
                    $"CREATE TABLE doc_uses (payload BLOB REFERENCES docs(payload)); INSERT INTO doc_uses VALUES (x'{SqliteBinaryStreamRows.OtherHex}');",
                BinaryTableForm.TriggerAbortsZeros =>
                    $"CREATE TRIGGER docs_zeros BEFORE UPDATE OF payload ON docs {zeros}(ABORT, 'zeros'); END;",
                BinaryTableForm.TriggerRollsBackZeros =>
                    $"CREATE TRIGGER docs_zeros BEFORE UPDATE OF payload ON docs {zeros}(ROLLBACK, 'zeros'); END;",
                // RAISE(IGNORE) は、トリガーがそれまでに書いた行を戻さない
                BinaryTableForm.TriggerIgnoresZeros =>
                    $"CREATE TRIGGER docs_zeros BEFORE UPDATE OF payload ON docs {whenZeros} INSERT INTO payload_updates VALUES ('ignored'); SELECT RAISE(IGNORE); END;",
                _ => "",
            }}
            CREATE TRIGGER docs_payload_updated AFTER UPDATE OF payload ON docs BEGIN INSERT INTO payload_updates VALUES (NEW."{KeyColumn}"); END;
            """;
    }
}

/// <summary>
/// 無制限バイナリ列の Stream の読み書きが、SQLite のどの形の表でも、主キーで名指した行の値だけを読み書きすることの表
/// </summary>
/// <remarks>
/// <para>
/// SQLite の Stream は、行の番号で行を引いて blob の口を開く。行の番号の別名は同じ名前の列に隠れ、blob の口は索引・生成列・
/// 外部キーのある列や <c>WITHOUT ROWID</c> の表を断る。どちらも図からは分からない（DB にだけある列・索引でも起きる）ので、表は
/// 手書きの DDL で作る。
/// </para>
/// <para>
/// 1 行が表の形 1 つで、<see cref="SqliteBinaryStreamScenario"/> の全部の手順を、手順ごとに作り直した表へ流す。
/// </para>
/// </remarks>
public static class SqliteBinaryStreamRows
{
    /// <summary>a の行の値</summary>
    public const string OtherHex = "010203";

    /// <summary>b の行の値（バイナリの形）</summary>
    public const string StoredHex = "04050607";

    /// <summary>書く値</summary>
    public const string NewHex = "08090A0B0C";

    /// <summary>書く値と同じ長さの 0 だけの値</summary>
    public const string ZerosHex = "0000000000";

    private static readonly BinaryTableForm[] CrossedForms =
    [
        BinaryTableForm.Plain,
        BinaryTableForm.WithoutRowid,
        BinaryTableForm.Unique,
    ];

    /// <summary>表</summary>
    public static ScenarioTable<SqliteBinaryStreamCase> Table { get; } =
        new("SqliteBinaryStream", Cases().Select(Row));

    /// <summary>Theory のデータ</summary>
    public static TheoryData<string> Ids() => Table.Ids();

    private static IEnumerable<SqliteBinaryStreamCase> Cases()
    {
        // 列の名前は、行の番号で引く道（印の無い表）・主キーで引く道（番号の無い表・口が断る表）のそれぞれで交差させる
        foreach (var columns in Enum.GetValues<RowNumberColumns>())
        {
            foreach (var form in CrossedForms)
            {
                yield return new(columns, form, StoredValueKind.Blob);
            }
        }

        foreach (var form in Enum.GetValues<BinaryTableForm>().Except(CrossedForms))
        {
            yield return new(RowNumberColumns.None, form, StoredValueKind.Blob);
        }

        // main の同じ名前の表は _rowid_ の列を持たないので、DB の名前を渡さずに列を調べると取り違える
        yield return new(
            RowNumberColumns.Underscored,
            BinaryTableForm.Attached,
            StoredValueKind.Blob
        );

        foreach (
            var stored in new[]
            {
                StoredValueKind.Text,
                StoredValueKind.Integer,
                StoredValueKind.Real,
            }
        )
        {
            yield return new(RowNumberColumns.None, BinaryTableForm.Plain, stored);
            yield return new(RowNumberColumns.None, BinaryTableForm.WithoutRowid, stored);
        }
    }

    private static ScenarioRow<SqliteBinaryStreamCase> Row(SqliteBinaryStreamCase input) =>
        new(
            input.Id,
            input.Columns == RowNumberColumns.None ? "7CB6" : "7CA1",
            $"行の番号の別名と同じ名前の列 {input.Columns}・表の形 {input.Form}・値の種類 {input.Stored} の表で、Stream のどの口も名指した行の値だけを読み書きする",
            input
        )
        {
            Tag = RowTag.Ledger(
                input.Columns == RowNumberColumns.None
                    ? "m7-blob-handle-refused"
                    : "m7-rowid-hidden-from-stream"
            ),
        };
}
