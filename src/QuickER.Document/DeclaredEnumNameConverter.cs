using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickER.Documents;

/// <summary>図ファイルの列挙を、宣言された名前だけで読み書きする変換器を作るファクトリ</summary>
/// <remarks>
/// <para>
/// 図ファイルの読み書きの設定（<see cref="JsonStorageService"/> の <c>Options</c>）が使う。読込（<see cref="JsonStorageService.TryLoad(string, out DiagramDocument?, out DocumentLoadError, out Exception?)"/>・
/// <see cref="JsonStorageService.Load"/>）も書き出しも、この変換器を通る。
/// </para>
/// <para>
/// 標準の <see cref="JsonStringEnumConverter"/> は、整数・数の文字列（<c>"1"</c>）・前後に空白のある名前・
/// カンマ区切りの名前（<c>[Flags]</c> でない列挙でも OR で読む）を受ける。整数は並び順の番号として読まれ、列挙の並びを
/// 変えると意味が黙って変わる。定義に無い値（<c>99</c>・<c>"OneToMany, ManyToMany"</c>＝3）はそのまま図に入り、
/// <c>"Cascade, SetNull"</c> は黙って <c>SetDefault</c> になる。<c>allowIntegerValues: false</c> でもカンマ区切りは通り、
/// 読んだ後の <see cref="Enum.IsDefined{TEnum}(TEnum)"/> では黙って別の値になった形を見分けられない。
/// そこで宣言された名前の辞書を引く変換器を自分で持つ。
/// </para>
/// <para>
/// 生成ランタイムの <c>RemoteJson</c> の <c>DeclaredNameEnumConverterFactory</c>（<c>_06_RemoteSaveInfraAndDI.scriban</c>）と
/// 同じ形の写し（テンプレートと Document はコードを共有できない）。違いは 2 つで、名前の比較が大文字小文字を無視すること
/// （図ファイルは人と AI が手で書き、QuickER が宣言どおりの綴りで書き戻す形式なので、宣言された名前ちょうど 1 つへ写る綴りを
/// 断る利益が無い）と、断る文言が JSON のパスを名指しすること。
/// </para>
/// </remarks>
internal sealed class DeclaredEnumNameConverterFactory : JsonConverterFactory
{
    /// <summary>列挙の型か（null 許容の列挙は、シリアライザが元の型の変換器を包んで扱う）</summary>
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    /// <summary>列挙の型ごとの変換器を作る</summary>
    public override JsonConverter CreateConverter(
        Type typeToConvert,
        JsonSerializerOptions options
    ) =>
        (JsonConverter)
            Activator.CreateInstance(
                typeof(DeclaredEnumNameConverter<>).MakeGenericType(typeToConvert)
            )!;
}

/// <summary>1 つの列挙の型を、宣言された名前で読み書きする変換器</summary>
/// <remarks>
/// <para>
/// 読むのは、宣言された名前と大文字小文字を無視して一致する文字列だけ。整数・数の文字列・定義に無い名前・カンマ区切り・
/// 前後に空白のある名前・空文字・真偽値・<c>null</c>・オブジェクト・配列は、どれも <see cref="DeclaredEnumNameException"/> で断る
/// （<see cref="JsonStorageService.TryLoad(string, out DiagramDocument?, out DocumentLoadError, out Exception?)"/> は
/// <see cref="DocumentLoadError.InvalidJson"/> として持ち帰る）。
/// </para>
/// <para>
/// 書くのは宣言された名前（<see cref="JsonStringEnumConverter"/> と同じ出力）。定義に無い値は名前が無いので書かずに
/// <see cref="JsonException"/> で断る（QuickER 自身が読めない図ファイルを書かない。直列化は書き込みより前なので、
/// 既存のファイルは変わらない）。製品のどの経路も定義に無い値を作らない。
/// </para>
/// <para>
/// <c>[Flags]</c> の列挙も名前 1 つだけを読む（今の図ファイルのモデルに <c>[Flags]</c> の列挙は無い。足すときはカンマ区切りを受けるかを決める）。
/// 大文字小文字だけ違う名前の組を持つ列挙は、名前の辞書が作れずに型の初期化で失敗する。
/// </para>
/// </remarks>
/// <typeparam name="TEnum">列挙の型</typeparam>
internal sealed class DeclaredEnumNameConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    /// <summary>宣言された名前（大文字小文字を無視して引く）</summary>
    private static readonly Dictionary<string, TEnum> ByName = Enum.GetNames<TEnum>()
        .ToDictionary(name => name, Enum.Parse<TEnum>, StringComparer.OrdinalIgnoreCase);

    /// <summary>宣言された名前か（大文字小文字は無視する）</summary>
    /// <param name="name">図ファイルに書かれた文字列</param>
    internal bool IsDeclared(string? name) => name is not null && ByName.ContainsKey(name);

    /// <summary>宣言された名前と大文字小文字を無視して一致する文字列を読む（ほかは <see cref="DeclaredEnumNameException"/>）</summary>
    public override TEnum Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        if (
            reader.TokenType == JsonTokenType.String
            && reader.GetString() is { } name
            && ByName.TryGetValue(name, out var value)
        )
        {
            return value;
        }

        throw new DeclaredEnumNameException(
            typeof(TEnum).Name,
            DescribeToken(ref reader),
            Enum.GetNames<TEnum>()
        );
    }

    /// <summary>宣言された名前を書く（定義に無い値は <see cref="JsonException"/>）</summary>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(
            Enum.IsDefined(value)
                ? value.ToString()
                : throw new JsonException(
                    $"{typeof(TEnum).Name} has no declared name for the value {value}, so the diagram cannot be written."
                )
        );

    /// <summary>断った値の文言での書き方（文字列は JSON の引用付きの原文・数と真偽値は原文・オブジェクトと配列は種類）</summary>
    private static string DescribeToken(ref Utf8JsonReader reader) =>
        reader.TokenType switch
        {
            JsonTokenType.String => $"\"{RawText(ref reader)}\"",
            JsonTokenType.StartObject => "an object",
            JsonTokenType.StartArray => "an array",
            _ => RawText(ref reader),
        };

    /// <summary>今のトークンの原文（文字列は引用符の内側のエスケープしたままの綴り）</summary>
    private static string RawText(ref Utf8JsonReader reader) =>
        Encoding.UTF8.GetString(
            reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan.ToArray()
        );
}

/// <summary>図ファイルの列挙の値が宣言された名前でないことを、JSON のパスと値と書ける名前で名指しする例外</summary>
/// <remarks>
/// <para>
/// 変換器は自分の場所を知らない。System.Text.Json は変換器が投げた <see cref="JsonException"/> の <see cref="JsonException.Path"/>
/// を埋めるが、文言を持つ例外の文言にはパスを足さない（文言の無い例外は既定の文言にパスを足すが、値と書ける名前が出ない）。
/// そこで <see cref="Message"/> を上書きし、パスが埋まっていれば文言に入れる。
/// </para>
/// <para>
/// 文言は英語固定（例外のメッセージと同じ扱い）。表示側（GUI・CLI・MCP）は <see cref="DocumentLoadError.InvalidJson"/> の
/// 例外のメッセージをそのまま見せる。
/// </para>
/// </remarks>
internal sealed class DeclaredEnumNameException : JsonException
{
    /// <summary>列挙の型の名前</summary>
    private readonly string _enumName;

    /// <summary>断った値の文言での書き方</summary>
    private readonly string _value;

    /// <summary>宣言された名前（宣言の順）</summary>
    private readonly IReadOnlyList<string> _names;

    /// <summary>断った値を名指しする例外を作る</summary>
    /// <param name="enumName">列挙の型の名前</param>
    /// <param name="value">断った値の文言での書き方</param>
    /// <param name="names">宣言された名前</param>
    public DeclaredEnumNameException(string enumName, string value, IReadOnlyList<string> names)
        : base(Compose(enumName, value, names, path: null))
    {
        _enumName = enumName;
        _value = value;
        _names = names;
    }

    /// <summary>パス（埋まっていれば）・値・列挙の型の名前・書ける名前を含む文言</summary>
    public override string Message => Compose(_enumName, _value, _names, Path);

    /// <summary>文言を組む</summary>
    private static string Compose(
        string enumName,
        string value,
        IReadOnlyList<string> names,
        string? path
    ) =>
        path is null
            ? $"The value {value} is not a name of {enumName}. Write one of: {string.Join(", ", names)}."
            : $"The value {value} at {path} is not a name of {enumName}. Write one of: {string.Join(", ", names)}.";
}
