namespace QuickER.CodeGen.CSharp;

/// <summary>生成するクラス 1 つの中で、式に書く型の名前（同じ名前のメンバーに隠れるときだけ <c>global::</c> で修飾する）</summary>
/// <remarks>
/// <para>
/// 式の中の <c>Convert.ToHexString(…)</c> の先頭は、型の名前より先に、同じクラスのメンバーの名前を探す。列・ナビゲーション・表から決まる
/// メンバーが型と同じ名前になると、型でなくメンバーに束縛され、生成物がコンパイルできない。図の名前のメンバーを持つクラスの式に型を
/// 書くときは、必ずここを通す。
/// </para>
/// <para>
/// 隠れないときは単純名のまま書く。いつも修飾すると、名前のぶつからない図の生成物まで変わる。型だけが来る場所（<c>new X()</c>・型引数・
/// 宣言の型・属性の名前）はメンバーに隠れないので、通さなくてよい。
/// </para>
/// </remarks>
/// <param name="options">生成オプション（値オブジェクトとランタイムの名前空間を決める）</param>
/// <param name="members">クラスのメンバーの名前（継いだメンバーを含む）</param>
internal sealed class ExpressionTypeNames(
    CodeGenerationOptions options,
    IReadOnlySet<string> members
)
{
    /// <summary>名前空間が生成オプションで変わらない型（型の名前 → 名前空間）</summary>
    private static readonly IReadOnlyDictionary<string, string> PlatformTypes = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["Array"] = "System",
        ["Convert"] = "System",
        ["CultureInfo"] = "System.Globalization",
        ["DateTime"] = "System",
        ["DateTimeKind"] = "System",
        ["DateTimeOffset"] = "System",
        ["DateTimeStyles"] = "System.Globalization",
        ["Guid"] = "System",
        ["SqlDbType"] = "System.Data",
        ["StringComparer"] = "System",
        ["TimeOnly"] = "System",
        ["TimeSpan"] = "System",
    };

    /// <summary>ランタイムの固定部が宣言する型（型の名前 → 固定部のバケット）</summary>
    private static readonly IReadOnlyDictionary<string, GenerationBucket> RuntimeTypes =
        new Dictionary<string, GenerationBucket>(StringComparer.Ordinal)
        {
            ["EditModelBaseCore"] = GenerationBucket.Runtime,
            ["EditModelInputFormat"] = GenerationBucket.Runtime,
            ["EditModelMessages"] = GenerationBucket.Runtime,
            ["GeneratedDisplayNames"] = GenerationBucket.Runtime,
            ["SyncKeyText"] = GenerationBucket.Sync,
        };

    /// <summary>標準ライブラリかランタイムの型の名前</summary>
    /// <param name="typeName">型の単純名（この型の表にあるもの）</param>
    public string Of(string typeName) =>
        Qualify(
            typeName,
            () =>
                PlatformTypes.TryGetValue(typeName, out var platformNamespace)
                    ? platformNamespace
                    : GeneratedFilePlanner.ResolveFixedRuntimeNamespace(
                        options,
                        RuntimeTypes[typeName]
                    )
        );

    /// <summary>値オブジェクトの型の名前</summary>
    /// <param name="valueObject">値オブジェクト</param>
    public string Of(CSharpValueObjectModel valueObject) => OfValueObject(valueObject.ClassName);

    /// <summary>値オブジェクトの型の名前</summary>
    /// <param name="className">値オブジェクトのクラス名</param>
    public string OfValueObject(string className) =>
        Qualify(className, () => GeneratedFilePlanner.ResolveValueObjectNamespace(options));

    /// <summary>エンティティの型の名前</summary>
    /// <remarks>EditModel の入力欄の名前（<c>Binding{列}</c>）は、表 <c>binding_x</c> の列 <c>x_entity</c> でその表のエンティティの型と同じになる。</remarks>
    /// <param name="className">エンティティのクラス名</param>
    public string OfEntity(string className) =>
        Qualify(
            className,
            () =>
                GeneratedFilePlanner
                    .Plan(options)
                    .First(spec => spec.Buckets.Contains(GenerationBucket.Entity))
                    .NamespaceName
        );

    private string Qualify(string typeName, Func<string> namespaceOf) =>
        members.Contains(typeName) ? $"global::{namespaceOf()}.{typeName}" : typeName;
}
