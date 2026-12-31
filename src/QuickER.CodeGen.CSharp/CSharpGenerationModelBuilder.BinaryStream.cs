using System.Text;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 無制限バイナリ列（<see cref="CSharpTypeInfo.IsUnboundedBinary"/>）の Stream アクセサ（<c>Read/Write{Column}Async</c>）の
/// テンプレート用ブロックを構築する部分
/// </summary>
/// <remarks>
/// <para>
/// 名前付きクエリと同じく「整形済みのメンバーテキスト」を組み立て、テンプレートは差し込むだけにする
/// （Scriban 側のロジックを増やさない）。生成条件は <c>GenerateRepositories &amp;&amp; ExcludeUnboundedBinaryColumns</c>
/// かつ除外列（無制限バイナリ列）が存在すること。この 3 条件を満たさない場合は全ブロックを空文字にし、
/// テンプレートは（名前付きクエリブロックと同様に）非空のときだけ出力する。
/// </para>
/// <para>
/// 契約はリモート契約生成（<c>GenerateRemoteContracts</c> または <c>GenerateRemoteServices</c>）の有無で挿入先が変わる
/// （リモート面 ON なら <c>I{Entity}RemoteRepository</c>＝ネットワーク境界を越えられる操作・OFF なら全機能面 <c>I{Entity}Repository</c>。
/// 全機能面はリモート面を継承するため、移設しても既存の実装クラス・利用コードはコンパイル無変更で通る）。実装は
/// QuickER 版 Repository 2 方言・インメモリを固定 infra のエンジンへ委譲する薄いメソッドで賄い、EF Core は方言固有ストリーミングを
/// 持てないため <c>NotSupportedException</c> を投げる。ファイル糖衣（<c>Read/Write{Column}ToFile/FromFile</c>）は各実装クラスへ
/// 重複させず、契約面（リモート面 ON ならリモート面）への拡張メソッド静的クラス 1 本にする。
/// </para>
/// <para>
/// リモートサービス生成時は HTTP + JSON の専用エンドポイント（<c>GET/PUT/DELETE {prefix}/{エンティティ}/{列名}?id=</c>）で
/// ストリーミング転送する。クライアント（<c>Http{Entity}RemoteRepository</c>）は固定 infra の共通ヘルパーへ委譲し、
/// サーバー（<c>Map{Entity}Endpoints</c>）は除外列ごとに固定エンジンの <c>MapBinaryColumn</c> を 1 回呼ぶ
/// （3 動詞の中身は列アクセサのデリゲートだけが per-entity）。
/// </para>
/// <para>
/// 計算列（<see cref="Column.IsComputed"/>）には読む側だけを作る（<c>Write{Column}Async</c>・ファイルからの書き込み・PUT・DELETE を
/// 作らず、サーバーは <c>MapReadOnlyBinaryColumn</c> を呼ぶ）。値は DB が作り、書き込みは DB が断るので、口を作ると、インメモリだけが
/// 黙って書ける。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>EF Core で Stream アクセサが使えないことを示す例外メッセージ（生成コードへ埋め込む）</summary>
    private const string EfCoreStreamNotSupportedMessage =
        "Stream accessors (reading/writing unbounded binary columns) are not supported in EF Core mode. Use the QuickER Repository, or implement them in a partial class.";

    /// <summary>1 エンティティ分の Stream アクセサブロック（テンプレートへ渡す整形済みテキスト群）</summary>
    private sealed record BinaryStreamBlocks(
        string ContractBlock,
        string ThinImplBlock,
        string EfImplBlock,
        string FileExtensionsBlock,
        string RemoteClientBlock,
        string RemoteServerBlock
    );

    /// <summary>ブロックが空のときの既定値（除外列なし・オプション OFF・Repository 非生成）</summary>
    private static readonly BinaryStreamBlocks EmptyBinaryStreamBlocks = new(
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty
    );

    /// <summary>エンティティの無制限バイナリ列から Stream アクセサのテンプレート用ブロックを構築する</summary>
    private BinaryStreamBlocks BuildBinaryStreamBlocks(
        Entity entity,
        string entityClassName,
        string repositoryName,
        string keyTypeName,
        CodeGenerationOptions options
    )
    {
        // 生成条件: QuickER 版 Repository を生成し、無制限バイナリ除外オプションが ON で、除外列が実在すること。
        // どれか一つでも欠ければ Stream アクセサは生成しない（契約にも現れない）。
        if (!options.GenerateRepositories || !options.ExcludeUnboundedBinaryColumns)
        {
            return EmptyBinaryStreamBlocks;
        }

        // 除外列（無制限バイナリ列）とその C# プロパティ名・元カラム名を定義順に集める。
        // 列名は XmlDoc の定型文（summary）にしか使わないため、ここで XML エスケープ＋改行畳み込み済みの
        // 形にする（生のまま載せると名前の < で CS1570・行区切り文字で /// 行が壊れる）
        var columns = entity
            .Columns.Where(column => _columnTypes[column.Id].IsUnboundedBinary)
            .Select(column =>
                (
                    ColumnNameXmlDoc: EscapeForXmlDocSummary(column.Name),
                    PropertyName: _nameConverter.ToPropertyName(column.Name),
                    IsWritable: !column.IsComputed
                )
            )
            .ToList();

        if (columns.Count == 0)
        {
            return EmptyBinaryStreamBlocks;
        }

        // キーが参照型（文字列・値オブジェクト・byte[]）なら null を渡され得る。契約の XmlDoc とファイル糖衣の入口の検査は
        // そのときだけ出す（値型のキーに null の検査を書くと、常に偽の比較として警告になる）
        var keyColumn = entity.Columns.First(column => column.IsPrimaryKey);
        var keyCanBeNull =
            ResolveValueObject(keyColumn) is not null || _columnTypes[keyColumn.Id].IsReferenceType;

        // リモート契約が生成される構成では契約とファイル糖衣の対象をリモート面へ移す
        // （リモート面 ON はネットワーク境界を越えられる操作の定義に合致。全機能面はリモート面を継承）。
        var remoteContracts = options.GeneratesRemoteContracts;
        var interfaceName = $"I{repositoryName}Repository";
        var remoteInterfaceName = $"I{repositoryName}RemoteRepository";
        var fileExtensionsTarget = remoteContracts ? remoteInterfaceName : interfaceName;

        var contractMembers = new List<string>();
        var thinMembers = new List<string>();
        var efMembers = new List<string>();
        var fileMethods = new List<string>();
        var remoteClientMembers = new List<string>();
        var remoteServerMembers = new List<string>();

        foreach (var (columnNameXmlDoc, propertyName, isWritable) in columns)
        {
            contractMembers.Add(
                BuildBinaryStreamContractMember(
                    columnNameXmlDoc,
                    propertyName,
                    keyTypeName,
                    keyCanBeNull,
                    isWritable
                )
            );
            thinMembers.Add(
                BuildBinaryStreamThinImplMember(
                    entityClassName,
                    propertyName,
                    keyTypeName,
                    isWritable
                )
            );
            efMembers.Add(BuildBinaryStreamEfImplMember(propertyName, keyTypeName, isWritable));
            fileMethods.Add(
                BuildBinaryStreamFileMethods(
                    columnNameXmlDoc,
                    propertyName,
                    fileExtensionsTarget,
                    keyTypeName,
                    keyCanBeNull,
                    isWritable
                )
            );
            remoteClientMembers.Add(
                BuildBinaryStreamRemoteClientMember(propertyName, keyTypeName, isWritable)
            );
            remoteServerMembers.Add(
                BuildBinaryStreamRemoteServerMember(
                    propertyName,
                    remoteInterfaceName,
                    repositoryName,
                    keyTypeName,
                    isWritable
                )
            );
        }

        return new BinaryStreamBlocks(
            string.Join("\n\n", contractMembers),
            string.Join("\n\n", thinMembers),
            string.Join("\n\n", efMembers),
            BuildBinaryStreamFileExtensionsClass(entityClassName, repositoryName, fileMethods),
            string.Join("\n\n", remoteClientMembers),
            string.Join("\n\n", remoteServerMembers)
        );
    }

    /// <summary>Stream アクセサの契約メンバー（全機能インターフェイス本体・Read/Write の 2 宣言）を構築する</summary>
    private static string BuildBinaryStreamContractMember(
        string columnNameXmlDoc,
        string propertyName,
        string keyTypeName,
        bool keyCanBeNull,
        bool isWritable
    )
    {
        // 参照型のキーの null は、Stream アクセサを持つ実装（EF Core 版は NotSupportedException）が読み書きの前に断る
        var nullKey = keyCanBeNull
            ? "    /// <exception cref=\"ArgumentNullException\"><paramref name=\"id\"/> is null (refused before anything is read, written or sent).</exception>\n"
            : string.Empty;
        var builder = new StringBuilder();
        builder
            .Append("    /// <summary>Reads the ")
            .Append(columnNameXmlDoc)
            .Append(
                " column into the destination stream (unbounded binary column, O(chunk) streaming; true = written, false = no row or NULL).</summary>\n"
            )
            .Append(nullKey)
            .Append("    Task<bool> Read")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(" id, Stream destination, CancellationToken cancellationToken = default);");

        if (!isWritable)
        {
            return builder.ToString();
        }

        builder
            .Append("\n\n")
            .Append("    /// <summary>Writes the ")
            .Append(columnNameXmlDoc)
            .Append(
                " column from a stream (unbounded binary column, O(chunk) streaming; source = null sets NULL, non-seekable streams require an explicit length, and a stream that does not yield exactly that many bytes fails; true = updated, false = no row).</summary>\n"
            )
            .Append(nullKey)
            .Append("    Task<bool> Write")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(
                " id, Stream? source, long? length = null, CancellationToken cancellationToken = default);"
            );
        return builder.ToString();
    }

    /// <summary>Stream アクセサの薄い実装メンバー（固定 infra のエンジンへ委譲。QuickER 2 方言・インメモリ共通）を構築する</summary>
    private static string BuildBinaryStreamThinImplMember(
        string entityClassName,
        string propertyName,
        string keyTypeName,
        bool isWritable
    )
    {
        var nameOf = $"nameof({entityClassName}.{propertyName})";
        var builder = new StringBuilder();
        builder
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Read")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(" id, Stream destination, CancellationToken cancellationToken = default) =>\n")
            .Append("        ReadUnboundedBinaryColumnAsync(")
            .Append(nameOf)
            .Append(", id, destination, cancellationToken);");

        if (!isWritable)
        {
            return builder.ToString();
        }

        builder
            .Append("\n\n")
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Write")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(
                " id, Stream? source, long? length = null, CancellationToken cancellationToken = default) =>\n"
            )
            .Append("        WriteUnboundedBinaryColumnAsync(")
            .Append(nameOf)
            .Append(", id, source, length, cancellationToken);");
        return builder.ToString();
    }

    /// <summary>Stream アクセサの EF Core 実装メンバー（NotSupportedException を投げる）を構築する</summary>
    private static string BuildBinaryStreamEfImplMember(
        string propertyName,
        string keyTypeName,
        bool isWritable
    )
    {
        var throwBody =
            $"        throw new NotSupportedException(\n            \"{EfCoreStreamNotSupportedMessage}\"\n        );";
        var builder = new StringBuilder();
        builder
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Read")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(" id, Stream destination, CancellationToken cancellationToken = default) =>\n")
            .Append(throwBody);

        if (!isWritable)
        {
            return builder.ToString();
        }

        builder
            .Append("\n\n")
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Write")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(
                " id, Stream? source, long? length = null, CancellationToken cancellationToken = default) =>\n"
            )
            .Append(throwBody);
        return builder.ToString();
    }

    /// <summary>ファイル糖衣の 2 メソッド（Read...ToFile / Write...FromFile。拡張メソッド）を構築する</summary>
    private static string BuildBinaryStreamFileMethods(
        string columnNameXmlDoc,
        string propertyName,
        string interfaceName,
        string keyTypeName,
        bool keyCanBeNull,
        bool isWritable
    )
    {
        // null のキーは、ファイルに触れる前に断る（Stream 版へ委譲する前に一時ファイルを作り、書き込み元のファイルを開くため）
        var nullKeyCheck = keyCanBeNull
            ? "        ArgumentNullException.ThrowIfNull(id);\n"
            : string.Empty;
        var builder = new StringBuilder();
        builder
            .Append("    /// <summary>Reads the ")
            .Append(columnNameXmlDoc)
            .Append(
                " column into a file (delegates to the Stream overload; true = written, false = no row or NULL, in which case an existing file is left untouched).</summary>\n"
            )
            .Append("    public static async Task<bool> Read")
            .Append(propertyName)
            .Append("ToFileAsync(\n")
            .Append("        this ")
            .Append(interfaceName)
            .Append(" repository,\n")
            .Append("        ")
            .Append(keyTypeName)
            .Append(" id,\n")
            .Append("        string path,\n")
            .Append("        CancellationToken cancellationToken = default\n")
            .Append("    )\n    {\n")
            .Append("        ArgumentNullException.ThrowIfNull(repository);\n")
            .Append(nullKeyCheck)
            .Append("        return await UnboundedBinaryColumns\n")
            .Append("            .ReadToFileAsync(path, destination => repository.Read")
            .Append(propertyName)
            .Append("Async(id, destination, cancellationToken))\n")
            .Append("            .ConfigureAwait(false);\n    }");

        if (!isWritable)
        {
            return builder.ToString();
        }

        builder
            .Append("\n\n")
            .Append("    /// <summary>Writes the ")
            .Append(columnNameXmlDoc)
            .Append(
                " column from a file (delegates to the Stream overload; true = updated, false = no row).</summary>\n"
            )
            .Append("    public static async Task<bool> Write")
            .Append(propertyName)
            .Append("FromFileAsync(\n")
            .Append("        this ")
            .Append(interfaceName)
            .Append(" repository,\n")
            .Append("        ")
            .Append(keyTypeName)
            .Append(" id,\n")
            .Append("        string path,\n")
            .Append("        CancellationToken cancellationToken = default\n")
            .Append("    )\n    {\n")
            .Append("        ArgumentNullException.ThrowIfNull(repository);\n")
            .Append(nullKeyCheck)
            .Append("        await using var source = File.OpenRead(path);\n")
            .Append("        return await repository.Write")
            .Append(propertyName)
            .Append(
                "Async(id, source, source.Length, cancellationToken).ConfigureAwait(false);\n    }"
            );
        return builder.ToString();
    }

    /// <summary>Stream アクセサの HTTP クライアント転送メンバー（固定 infra の GET/PUT/DELETE ヘルパーへ委譲）を構築する</summary>
    private static string BuildBinaryStreamRemoteClientMember(
        string propertyName,
        string keyTypeName,
        bool isWritable
    )
    {
        // 列名（プロパティ名）はサーバーの列ルートセグメントと同一文字列を使う（クライアント・サーバーで一致）
        var builder = new StringBuilder();
        builder
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Read")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(" id, Stream destination, CancellationToken cancellationToken = default) =>\n")
            .Append("        DownloadUnboundedBinaryColumnAsync(\"")
            .Append(propertyName)
            .Append("\", id, destination, cancellationToken);");

        if (!isWritable)
        {
            return builder.ToString();
        }

        builder
            .Append("\n\n")
            .Append("    /// <inheritdoc />\n")
            .Append("    public Task<bool> Write")
            .Append(propertyName)
            .Append("Async(")
            .Append(keyTypeName)
            .Append(
                " id, Stream? source, long? length = null, CancellationToken cancellationToken = default) =>\n"
            )
            .Append("        UploadUnboundedBinaryColumnAsync(\"")
            .Append(propertyName)
            .Append("\", id, source, length, cancellationToken);");
        return builder.ToString();
    }

    /// <summary>
    /// Stream アクセサのサーバー側バイナリエンドポイント（固定エンジンの <c>MapBinaryColumn</c> 呼び出し 1 つ＝GET/PUT/DELETE の 3 動詞。
    /// 計算列は <c>MapReadOnlyBinaryColumn</c>＝GET だけ）を構築する
    /// </summary>
    /// <remarks>
    /// インデントはサーバーテンプレートのメソッド本体（8 スペース起点）に合わせる。ルートは <c>{エンティティ}/{列名}</c>。
    /// per-entity なのは列アクセサ（<c>Read{列}Async</c> / <c>Write{列}Async</c>）の名前だけなので、それをデリゲートで渡し、
    /// キー復元・404 marker・411・サイズ制限解除のメタデータ付与は固定エンジンが 1 回だけ持つ。
    /// DELETE は「source=null の書き込み」としてアップロードと同じデリゲートを使う。
    /// </remarks>
    private static string BuildBinaryStreamRemoteServerMember(
        string propertyName,
        string remoteInterfaceName,
        string repositoryName,
        string keyTypeName,
        bool isWritable
    )
    {
        var resolve = $"RemoteServerEngine.Repository<{remoteInterfaceName}>(context)";

        var builder = new StringBuilder();
        builder
            .Append("        RemoteServerEngine.")
            .Append(isWritable ? "MapBinaryColumn" : "MapReadOnlyBinaryColumn")
            .Append('<')
            .Append(keyTypeName)
            .Append(">(\n            group,\n            \"")
            .Append(repositoryName)
            .Append('/')
            .Append(propertyName)
            .Append("\",\n")
            .Append(isWritable ? "            allowUnboundedUploads,\n" : string.Empty)
            .Append("            static (context, id, destination) =>\n                ")
            .Append(resolve)
            .Append("\n                    .Read")
            .Append(propertyName)
            .Append("Async(id, destination, context.RequestAborted)");

        if (!isWritable)
        {
            return builder.Append("\n        );").ToString();
        }

        builder
            .Append(",\n")
            .Append("            static (context, id, source, length) =>\n                ")
            .Append(resolve)
            .Append("\n                    .Write")
            .Append(propertyName)
            .Append("Async(id, source, length, context.RequestAborted)\n        );");
        return builder.ToString();
    }

    /// <summary>ファイル糖衣メソッド群を拡張メソッド静的クラスへ包む</summary>
    private static string BuildBinaryStreamFileExtensionsClass(
        string entityClassName,
        string repositoryName,
        IReadOnlyList<string> fileMethods
    )
    {
        var builder = new StringBuilder();
        builder
            .Append(
                "/// <summary>File convenience methods for the unbounded binary column accessors of "
            )
            .Append(entityClassName)
            .Append(
                " (transfer blobs between the database and files in a single call; delegates to the Stream overloads).</summary>\n"
            )
            .Append("public static class ")
            .Append(repositoryName)
            .Append("RepositoryBinaryStreamExtensions\n{\n")
            .Append(string.Join("\n\n", fileMethods))
            .Append("\n}");
        return builder.ToString();
    }
}
