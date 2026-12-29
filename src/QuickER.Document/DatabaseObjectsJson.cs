using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using QuickER.Model;

namespace QuickER.Documents;

/// <summary>図ファイルの「データベースにだけある物の一覧」（<see cref="DiagramDocument.DatabaseObjects"/>）の読み書きの決まり</summary>
/// <remarks>
/// <see cref="JsonStorageService"/> の読み書きの設定が使う型情報の修飾子と、読み込んだ後の正規化。Model の型に JSON の属性を付けず、決まりをここに集める。
/// </remarks>
internal static class DatabaseObjectsJson
{
    /// <summary>この版が知らない種類の名前か、種類の欠けた物を読んだときの値（<see cref="Normalize"/> が、その物を落とす）</summary>
    private const DatabaseObjectKind UnknownKind = (DatabaseObjectKind)(-1);

    /// <summary>図に在るテーブルの、物のある一覧だけを書き出す（1 つも無ければキーごと書かない）</summary>
    /// <param name="typeInfo">型情報</param>
    /// <remarks>
    /// 渡された文書は変えない。GUI・MCP・新規の保存・配置なしの書き出しのどれも同じ設定で書くので、テーブルを消した経路がどれでも、
    /// 消したテーブルの分は残らない。並びは図のテーブルの順。
    /// </remarks>
    public static void WriteOnlyTablesInDiagram(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type != typeof(DiagramDocument))
        {
            return;
        }

        PropertyOf(typeInfo, nameof(DiagramDocument.DatabaseObjects)).Get = document =>
            InDiagram((DiagramDocument)document);
    }

    /// <summary>付いていない印と空の列は、キーを書かない</summary>
    /// <param name="typeInfo">型情報</param>
    public static void OmitUnsetValues(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type != typeof(DatabaseObject))
        {
            return;
        }

        foreach (var property in typeInfo.Properties)
        {
            if (property.PropertyType == typeof(bool))
            {
                property.ShouldSerialize = static (_, value) => value is true;
            }
        }

        PropertyOf(typeInfo, nameof(DatabaseObject.Columns)).ShouldSerialize = static (_, value) =>
            value is IReadOnlyList<string> { Count: > 0 };
    }

    /// <summary>キーの欠けた一覧で、読込の全体を断らない</summary>
    /// <param name="typeInfo">型情報</param>
    /// <remarks>
    /// 型が必須と宣言した値も、読むときは欠けてよい。この一覧は表示だけの控えなので、欠けた分は <see cref="Normalize"/> が落とし、図は開く。
    /// </remarks>
    public static void AcceptMissingValues(JsonTypeInfo typeInfo)
    {
        if (
            typeInfo.Type != typeof(TableDatabaseObjects)
            && typeInfo.Type != typeof(DatabaseObject)
        )
        {
            return;
        }

        foreach (var property in typeInfo.Properties)
        {
            property.IsRequired = false;
        }
    }

    /// <summary>この版が知らない種類の名前と、種類の欠けた物で、読込の全体を断らない</summary>
    /// <param name="typeInfo">型情報</param>
    /// <remarks>
    /// ほかの列挙は、知らない名前を断る（黙って別の値にすると図の意味が変わる）。この一覧は表示だけの控えで、種類は後の版で増えるので、
    /// 知らない種類の物だけを落として図を開く。名前（文字列）でない値は、ほかの列挙と同じく断る。
    /// </remarks>
    public static void AcceptUnknownKinds(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(DatabaseObject))
        {
            PropertyOf(typeInfo, nameof(DatabaseObject.Kind)).CustomConverter = new KindConverter();

            // 種類のキーが無い物は、列挙の最初の値（インデックス）でなく、知らない種類として読む
            typeInfo.CreateObject = static () => new DatabaseObject { Kind = UnknownKind };
        }
    }

    /// <summary>読み込んだ一覧から、null の値・種類の分からない物・列の無い既定値・物の残らないテーブル・日時の欠けたテーブルを取り除く</summary>
    /// <param name="tables">エンティティ ID → 一覧（JSON に明示の null が書かれていれば、非 null の宣言でも null を含む）</param>
    /// <remarks>日時の欠けた一覧は、いつのデータベースの内容か言えないので、既定の日時（西暦 1 年）で出さずに落とす。既定値は名前を持たないので、列が無ければ画面に出す文が残らない。</remarks>
    public static Dictionary<Guid, TableDatabaseObjects> Normalize(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> tables
    )
    {
        var normalized = new Dictionary<Guid, TableDatabaseObjects>();

        foreach (var (id, table) in tables)
        {
            if (table is not { Dbms: not null, Objects: not null } || table.ReadAt == default)
            {
                continue;
            }

            var objects = table
                .Objects.Where(item => item is not null && item.Kind != UnknownKind)
                .Select(item =>
                    item with
                    {
                        Columns = item.Columns?.Where(column => column is not null).ToList() ?? [],
                    }
                )
                .Where(item =>
                    item.Kind != DatabaseObjectKind.ColumnDefault || item.Columns.Count > 0
                )
                .ToList();

            if (objects.Count > 0)
            {
                normalized[id] = new TableDatabaseObjects
                {
                    ReadAt = table.ReadAt,
                    Dbms = table.Dbms,
                    TableSchema = table.TableSchema,
                    Objects = objects,
                };
            }
        }

        return normalized;
    }

    /// <summary>図に在るテーブルの、物のある一覧（無ければ null）</summary>
    private static Dictionary<Guid, TableDatabaseObjects>? InDiagram(DiagramDocument document)
    {
        if (document.DatabaseObjects is not { Count: > 0 } tables)
        {
            return null;
        }

        var inDiagram = new Dictionary<Guid, TableDatabaseObjects>();

        foreach (var entity in document.Schema.Entities)
        {
            if (tables.TryGetValue(entity.Id, out var table) && table.Objects.Count > 0)
            {
                inDiagram[entity.Id] = table;
            }
        }

        return inDiagram.Count > 0 ? inDiagram : null;
    }

    /// <summary>型情報のプロパティを名前で引く（無ければ例外＝改名で決まりが黙って外れない）</summary>
    private static JsonPropertyInfo PropertyOf(JsonTypeInfo typeInfo, string name) =>
        typeInfo.Properties.Single(property => property.Name == name);

    /// <summary>種類を読み書きする変換器（知らない名前は <see cref="UnknownKind"/>・ほかは <see cref="DeclaredEnumNameConverter{TEnum}"/> のまま）</summary>
    private sealed class KindConverter : JsonConverter<DatabaseObjectKind>
    {
        private readonly DeclaredEnumNameConverter<DatabaseObjectKind> _declared = new();

        /// <inheritdoc />
        public override DatabaseObjectKind Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) =>
            reader.TokenType == JsonTokenType.String && !_declared.IsDeclared(reader.GetString())
                ? UnknownKind
                : _declared.Read(ref reader, typeToConvert, options);

        /// <inheritdoc />
        public override void Write(
            Utf8JsonWriter writer,
            DatabaseObjectKind value,
            JsonSerializerOptions options
        ) => _declared.Write(writer, value, options);
    }
}
