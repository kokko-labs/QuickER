using System.Text;
using System.Text.RegularExpressions;
using Scriban;

namespace QuickER.CodeGen.CSharp;

/// <summary>1 ファイル分の描画スコープ。名前空間・using と、出力するバケットの選択を表す</summary>
internal sealed class RenderScope
{
    /// <summary>このファイルの名前空間</summary>
    public required string NamespaceName { get; init; }

    /// <summary>このファイル冒頭に出力する using 名前空間一覧</summary>
    public required IReadOnlyList<string> Usings { get; init; }

    /// <summary>共有基盤（属性・基底・VO 基底・RowState）を出力するか</summary>
    public required bool Runtime { get; init; }

    /// <summary>値オブジェクトの具象クラスを出力するか</summary>
    public required bool ValueObjects { get; init; }

    /// <summary>Entity クラスを出力するか</summary>
    public required bool Entities { get; init; }

    /// <summary>EditModel クラスを出力するか</summary>
    public required bool EditModels { get; init; }

    /// <summary>Mapper クラスを出力するか</summary>
    public required bool Mappers { get; init; }

    /// <summary>EF Core 用コード（DbContext・構成）を出力するか</summary>
    public required bool EfCore { get; init; }

    /// <summary>QuickER 版 Repository の方言別実装（ADO 依存）を出力するか。Repository バケット内でこのフラグにより契約と実装を出し分ける</summary>
    public required bool RepositoryImpl { get; init; }

    /// <summary>共通契約（インターフェイス・SqlQuery・メタデータ等）を出力するか</summary>
    /// <remarks>
    /// 単一方言時は Repository バケットで契約＋実装を同一スコープに出す（true）。マルチ方言時は契約スペックのみ true、
    /// 方言実装スペックは false（契約は 1 回だけ出し、実装は各方言スペックが出す）。
    /// </remarks>
    public required bool RenderContract { get; init; }

    /// <summary>DB 非依存のインメモリ Repository 群（InMemoryDataStore・InMemory{Entity}Repository・InMemorySampleData・DI）を出力するか</summary>
    /// <remarks>方言非依存のため契約を出すスペック（単一方言＝契約＋実装、マルチ方言＝契約スペック）で 1 度だけ true。方言実装スペックでは false。</remarks>
    public required bool InMemory { get; init; }

    /// <summary>リモート面の ASP.NET Core サーバー実装（MapGeneratedRemoteEndpoints）を出力するか（サーバー専用スペックのみ true）</summary>
    public bool RemoteServer { get; init; }

    /// <summary>リモートサービスの OpenAPI の説明書の変換（AddGeneratedRemoteOpenApi）を出力するか（OpenApi のスペックのみ true）</summary>
    public bool OpenApi { get; init; }

    /// <summary>双方向同期の支援コード（同期エンジンの固定部・同期記述子・直結差分ソース・DI）を出力するか</summary>
    /// <remarks>Sync バケットを含むスペックだけが true（他のスペックでは false で、同期支援のコードは 1 行も出ない）。</remarks>
    public bool Sync { get; init; }

    /// <summary>リモート面の HTTP クライアント（Http{Entity}RemoteRepository・AddGeneratedHttpRemoteRepositories・OwnedHttpClient）を出力するか</summary>
    /// <remarks>
    /// Http バケットを含むスペックだけが true（非分割は本体スペックに Http バケットが同居し従来位置へ描画・
    /// 分割は Repositories.Http.g.cs のみ）。契約（render_contract）とは別軸＝契約ファイルには HTTP 実装を出さない。
    /// クライアント固定 infra（HttpRemoteRepositoryCore 基底・RemoteJson）は render_contract && emit_shared_infra 側のまま。
    /// </remarks>
    public bool RenderHttpClient { get; init; }

    /// <summary>このスコープがレンダリングするQuickER 版 Repository の方言（"sqlserver" / "sqlite"）</summary>
    public required string Dialect { get; init; }

    /// <summary>
    /// 契約と方言別実装を別スペックへ分けるマルチ方言レイアウトかどうか（分割時は単一方言でも true）
    /// </summary>
    /// <remarks>
    /// 契約を 1 回だけ描画する判定（<c>ContractOnly || !MultiDialect</c>）に使う。DI 拡張名はエンジン別で統一されており、
    /// このフラグには依存しない。
    /// </remarks>
    public required bool MultiDialect { get; init; }

    /// <summary>名前空間をブロック形式（<c>namespace X { ... }</c>）で出力するか。非分割マルチ方言で同一ファイルへ複数 namespace を連結するときに true</summary>
    public required bool BlockNamespace { get; init; }

    /// <summary>ファイル冒頭のヘッダ（<c>// &lt;auto-generated /&gt;</c>・<c>#nullable enable</c>・using）を出力するか</summary>
    /// <remarks>1 ファイルに複数スペックを連結する場合、2 つ目以降はヘッダを出さず using は先頭スペックへ集約する。</remarks>
    public required bool RenderHeader { get; init; }

    /// <summary>
    /// ランタイム（スキーマ非依存の固定コード）を NuGet パッケージ用ソースとして書き出すモードかどうか（既定 false）
    /// </summary>
    /// <remarks>
    /// true のとき、スキーマが空でも固定 infra コードを完全に書き出せるよう、テンプレートの
    /// 「スキーマが空だと出力されない」ガード（<c>entity_classes.size &gt; 0</c> 等）を加算的に緩める。
    /// 既定 false では通常生成の出力はバイト 1 つ変わらない（<see cref="RuntimePackageSourceRenderer"/> のみが true を渡す）。
    /// </remarks>
    public bool RuntimePackageExport { get; init; }

    /// <summary>
    /// パッケージ化対象の固定 infra 型・メンバーの可視性（既定 <c>"internal"</c>）
    /// </summary>
    /// <remarks>
    /// 単一アセンブリ配置（非分割・通常分割）では <c>"internal"</c> のまま。
    /// 生成物が複数アセンブリへ分かれる配置では <c>"public"</c> を渡す＝パッケージ書き出し
    /// （<see cref="RuntimePackageSourceRenderer"/>）と層別出力（<see cref="CodeGenerationOptions.LayeredOutput"/>）の
    /// 2 経路。別アセンブリの生成物・別パッケージから固定 infra（EditModel の Owner/OwnerModel・IncludeNode・
    /// CascadeNavigation 等）を参照可能にする。
    /// </remarks>
    public string InfraVisibility { get; init; } = "internal";

    /// <summary>
    /// スキーマ非依存の固定 infra 型（契約・方言エンジン・EF Core 共通部品・EntityBase/属性/VO 基底 等）を出力するか（既定 true）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 通常生成（インライン）では <c>true</c> で固定 infra を生成コードに同梱する。
    /// パッケージ参照モード（<see cref="CodeGenerationOptions.UseRuntimePackages"/>）の生成では <c>false</c> を渡し、
    /// 固定 infra を出力せず NuGet パッケージ <c>QuickER.Runtime.*</c> の型を <c>using</c> で参照する。
    /// </para>
    /// <para>
    /// <see cref="RuntimePackageExport"/>（パッケージ用ソースの<b>書き出し</b>）とは別軸。書き出し時は <c>true</c>（固定 infra を全出力）、
    /// 参照モードの通常生成時は <c>false</c>（固定 infra を落として per-entity・DI・DbContext のスキーマ依存物だけを残す）。
    /// スキーマ依存物（Entity/EditModel/Mapper/VO 具象/I{Entity}Repository/エンティティ別実装/DI 登録）は本フラグに依らず常に出力する。
    /// </para>
    /// </remarks>
    public bool EmitSharedInfra { get; init; } = true;

    /// <summary>
    /// スキーマ依存物（per-entity のクラス・インターフェイス、DI 登録拡張、DbContext 等）を出力するか（既定 true）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="EmitSharedInfra"/>（固定 infra 軸）と直交する第 2 軸。通常生成は <c>true</c>（スキーマ依存物も含めて全部出す）、
    /// パッケージ用ソースの書き出し（<see cref="RuntimePackageSourceRenderer"/>）は <c>false</c>（パッケージにスキーマ依存物は入らない）。
    /// </para>
    /// <para>
    /// <see cref="RuntimePackageExport"/> を流用しないのは、同フラグに「スキーマが空でも固定 infra を出す」＝機能ゲートを
    /// 加算的に緩める副作用があり、「スキーマ依存物を出すか」という軸だけを表せないため（分割生成の対称化で
    /// パッケージ書き出し以外の経路からも本軸を落とす必要がある）。
    /// </para>
    /// </remarks>
    public bool EmitSchemaDependent { get; init; } = true;

    /// <summary>
    /// パッケージ参照モードで生成ファイルの先頭コメントへ載せる案内テキスト（必要な PackageReference 等）。既定は空
    /// </summary>
    /// <remarks>
    /// 通常生成（インライン）では空リストを渡し、ヘッダに追加行は出ない。パッケージ参照モードのみ
    /// <see cref="RuntimePackageReferenceGuidance"/> の出力を渡し、各行を <c>// </c> 接頭辞でヘッダへ差し込む。
    /// </remarks>
    public IReadOnlyList<string> PackageGuidanceLines { get; init; } = [];

    /// <summary>
    /// ブロック名前空間（<see cref="BlockNamespace"/>）の内側へ出力する using（名前空間スコープ using）。既定は空
    /// </summary>
    /// <remarks>
    /// 非分割マルチ方言のパッケージ参照モードで、方言エンジンパッケージ（<c>QuickER.Runtime.SqlServer</c> /
    /// <c>QuickER.Runtime.Sqlite</c>）を各方言 namespace ブロックの内側へ限定して <c>using</c> する。
    /// ファイル先頭で両方言パッケージを開くと <c>ISqlConnectionFactory</c> 等が方言間で曖昧参照になるため、
    /// 方言別実装のブロック内でだけ自方言のパッケージを開く（インライン多方言が方言別 namespace 内で型を定義していたのと対称）。
    /// 通常生成では空（追加行なし）。
    /// </remarks>
    public IReadOnlyList<string> BlockUsings { get; init; } = [];
}

/// <summary>生成モデルを Scriban テンプレートで C# ソースコードへレンダリングするレンダラー</summary>
internal sealed class ScribanCSharpRenderer
{
    /// <summary>Entity / EditModel / Mapper / Repository を一括出力する Scriban テンプレート本文</summary>
    /// <remarks>
    /// テンプレート本文はソースに埋め込まず、埋め込みリソース（Templates/CSharpRuntime/*.scriban）として保持する。
    /// 保守性のため単一の巨大テンプレートを機能単位の部品ファイルへ物理分割し、
    /// <see cref="CSharpTemplateParts.OrderedResourceNames"/>
    /// の固定順で単純連結して 1 本のテンプレート本文へ復元する（Scriban の include は使わず、連結結果を 1 回だけ解析する）。
    /// 各部品は元テンプレートの連続した行範囲そのもの（1 バイトも編集・並べ替えをしない）で、連結結果は分割前とバイト完全一致する
    /// ＝生成コードのバイト一致という不変条件を維持する。インデントは半角スペース 4 つで統一する（タブは使用しない）。
    /// </remarks>
    private static readonly string TemplateText = LoadTemplate();

    /// <summary>埋め込みリソースの各テンプレート部品を固定順で読み込み、単純連結して 1 本のテンプレート本文へ復元する</summary>
    /// <remarks>連結時にセパレータを一切挿入しない（各部品は元テンプレートの位置にあった改行で終わる）ため、連結結果は分割前とバイト一致する。</remarks>
    private static string LoadTemplate()
    {
        var assembly = typeof(ScribanCSharpRenderer).Assembly;
        var builder = new StringBuilder();

        foreach (var resourceName in CSharpTemplateParts.OrderedResourceNames)
        {
            using var stream =
                assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException(
                    $"埋め込みリソース '{resourceName}' が見つかりません。{Environment.NewLine}"
                        + $"アセンブリ '{assembly.GetName().Name}' に Templates/CSharpRuntime/*.scriban が "
                        + "EmbeddedResource として含まれているか確認してください。"
                );
            using var reader = new StreamReader(stream, Encoding.UTF8);
            builder.Append(reader.ReadToEnd());
        }

        return builder.ToString();
    }

    /// <summary>テンプレートは固定なので一度だけ解析してキャッシュする（分割時は同じテンプレートを範囲を変えて複数回描画する）</summary>
    private static readonly Template ParsedTemplate = ParseTemplate();

    /// <summary>テンプレートを解析し、解析エラーがあれば例外を投げる</summary>
    private static Template ParseTemplate()
    {
        var template = Template.Parse(TemplateText);

        if (template.HasErrors)
        {
            var message = string.Join(
                Environment.NewLine,
                template.Messages.Select(m => m.ToString())
            );
            throw new InvalidOperationException(
                $"C# 生成テンプレートの解析に失敗しました。{Environment.NewLine}{message}"
            );
        }

        return template;
    }

    /// <summary>
    /// 生成モデルとオプションを、指定スコープ（名前空間・using・出力するバケット）でテンプレートへ流し込み、C# ソースコード文字列を生成する
    /// </summary>
    /// <remarks>非分割時は全バケットを 1 回で、分割時はファイルごとにバケットを絞って複数回呼び出す。</remarks>
    public string Render(
        CSharpGenerationModel model,
        CodeGenerationOptions options,
        RenderScope scope
    )
    {
        var template = ParsedTemplate;

        // 独自属性 NavigationReference は (1) Entity のナビゲーションプロパティへの付与、
        // (2) 共通契約の EntitySaveMetadata / SqlQuery によるナビゲーション除外・Include 復元（リフレクション走査）、
        // (3) EntityBaseCore 自身（GetCascadeNavigations＝グラフ操作が辿る子方向ナビの走査）の 3 箇所で参照される。
        // (3) はエンティティ生成時に常に出力されるため、リレーション・契約の有無に依らず、
        // エンティティを 1 つでも生成するなら属性定義が必要（リレーションなし・契約なしの最小構成で
        // コンパイル不能になる不具合の修正。CodegenCaseTests の行 probe-guidkey-create-generates-unique-guid が回帰を検知する）。
        var emitNavRefAttr = model.EntityClasses.Count > 0 || options.GeneratesRepositoryContract;

        // QuickER 版 Repository の生成方言に応じた原始変数群。sqlserver では識別子クォート [ ]・
        // ADO 型 SqlXxx を返し、テンプレートは細粒度置換した箇所でこれらを参照する。方言リテラルと
        // 同じ値を返すため、変数参照にしても sqlserver のレンダリング結果は変わらない。
        // 塊で異なる領域（FOR JSON プランナ vs マルチクエリ Include・OFFSET/FETCH vs LIMIT/OFFSET・
        // SqlParameter 型付け等）はテンプレート側で {{ if repository_dialect == "sqlserver" }} ／ else により出し分ける。
        // 方言はスコープから受け取る（マルチ方言時は方言実装スペックごとに異なる。単一方言時は実効単一方言）。
        var dialect = new RepositoryDialectVariables(scope.Dialect);

        // SqlColumnType 属性は Entity プロパティに DB 列のメタ情報（SqlDbType・Size・Precision・Scale）を載せる。
        // ランタイムの EntitySaveMetadata が明示 SqlParameter を組み立てるのに使うほか、利用者コードが列メタ情報
        // （最大長・桁数）を参照する用途も兼ねるため、Repository 生成時 または IncludeDataAnnotations 時のいずれか、
        // かつ SqlDbType が判明したプロパティが 1 つでもある場合に属性定義と付与を出力する。
        // [SqlColumnType]（System.Data.SqlDbType）は SQL Server 専用の意味を持つため、sqlserver が生成対象方言に
        // 含まれるときのみ出力する（SQLite は CLR 型から SqliteType を導出でき属性不要。生成物に SqlDbType 依存を出さない）。
        // マルチ方言で図の方言が非 sqlserver でも、sqlserver 実装が属性を要するため「sqlserver がターゲットに含まれるか」で判定する
        // （SqlDbTypeName は sqlserver 辞書からサービス側で共有 Entity へ補完済み）。属性の定義・付与は Entity/Runtime を
        // 出力するスペックで行うため、方言実装スペック（Entity を出さない）ではこの条件が空振りして無害。
        var sqlServerInTargets = options
            .ResolveRepositoryDialects()
            .Contains("sqlserver", StringComparer.OrdinalIgnoreCase);
        var emitSqlColumnTypeAttr =
            sqlServerInTargets
            && (options.GenerateRepositories || options.IncludeDataAnnotations)
            && model.EntityClasses.Any(c => c.Properties.Any(p => p.SqlDbTypeName is not null));

        // バイナリ列のアップロード（PUT）エンドポイントが 1 本でも出るか。出るときだけ
        // MapGeneratedRemoteEndpoints へ allowUnboundedUploads 引数を載せる（サイズ制限解除のオプトイン）。
        // 「除外オプション ON」だけでは足りない＝無制限バイナリ列が 1 つも無い図では Stream アクセサ自体が
        // 生成されず、引数だけが宙に浮くため、実際に生成されたサーバーブロックの有無で判定する。
        var hasBinaryUploadEndpoints = model.RepositoryClasses.Any(r =>
            !string.IsNullOrEmpty(r.BinaryStreamRemoteServerBlock)
        );

        // DB 定義メタ属性（[DbColumnMeta] / [DbTableMeta]）は、生成 Entity を「DB 定義の自己記述ドキュメント」に
        // するための方言中立メタ（型トークン・説明）を載せる。付与は対象 DB・Repository/EF Core 設定に依らず、
        // データアノテーション付与（[Table]/[Column] と同列）のとき。Entity は常時生成されるため、canonical 由来で
        // 可搬図では方言によらず同一メタになる。刻む中身が 1 つでもある（トークン付き列 または 説明付きテーブル/列）
        // ときだけ属性定義・付与を出力し、実体のない属性クラスは出さない。
        var emitDbMetaAttr =
            options.IncludeDataAnnotations
            && model.EntityClasses.Any(c =>
                !string.IsNullOrEmpty(c.Description)
                || !string.IsNullOrEmpty(c.PrimaryKeyOrderArgument)
                || c.Properties.Any(p =>
                    p.CanonicalTypeToken is not null || !string.IsNullOrEmpty(p.Description)
                )
            );

        // UNIQUE 制約の宣言属性 [UniqueConstraint] は、生成 Entity を「DB 定義の自己記述ドキュメント」にするための
        // 定義メタ（[DbTableMeta] / [DbColumnMeta] と同列）。付与は生成オプションに依らず「UNIQUE 制約を持つテーブル」
        // へ無条件で、刻む中身が 1 つでもあるときだけ属性型の定義を出力する（実体のない属性クラスは出さない
        // ＝emit_db_meta_attr と同じ方針）。加えてインメモリ Repository を出すときは制約の有無に依らず定義を出す
        // ＝インメモリのストアは実 DB の UNIQUE 制約の代役としてこの属性をリフレクションで読むため、
        // 制約ゼロの図でも固定 infra（InMemoryUniqueness）が参照する属性型が要る（emit_unbounded_binary_attr と同型）。
        var emitUniqueConstraintAttr =
            options.GenerateInMemoryRepositories
            || model.EntityClasses.Any(c =>
                !string.IsNullOrEmpty(c.UniqueConstraintAttributesBlock)
            );

        // 無制限バイナリ列のマーカー属性 [UnboundedBinaryColumn] は (1) オプション ON 時に Entity プロパティへ付与し、
        // (2) 共通契約の EntitySaveMetadata が SELECT / UPDATE から除外する列の識別にリフレクションで参照する。
        // 付与のみでも属性型の定義が要るため、Repository / EF Core / InMemory を生成する場合（メタデータが読む）に加え、
        // オプション ON でも定義を出す（付与のみで契約が無い構成。Entity は常時生成される）。emitNavRefAttr と同型の条件で、
        // scriban 側のゲートで || runtime_package_export を足し、パッケージ書き出し時も常に定義を出す（NavigationReference と対称）。
        var emitUnboundedBinaryAttr =
            options.GeneratesRepositoryContract || options.ExcludeUnboundedBinaryColumns;

        // 生成される QuickER 版 Repository のエンジン群で「DB が store-generated 列（rowversion）の値を採番するか」が
        // 割れているか。マルチターゲット（例 sqlserver + sqlite）では、同じ列が一方では並行トークン・他方ではただの列に
        // なるため、1 回しか出力されない共通契約の doc（ConcurrencyMode の param / enum）にその非対称を書く必要がある。
        // 単一方言では割れようがないため false ＝ 契約に非対称の記述は出ない（能力ベースの判定であり方言名で分岐しない）。
        var storeGeneratedDialectsDiffer =
            options.GenerateRepositories
            && options
                .ResolveRepositoryDialects()
                .Select(RepositoryDialectVariables.AssignsStoreGenerated)
                .Distinct()
                .Count() > 1;

        // store-generated 列のマーカー属性 [StoreGeneratedColumn] は (1) rowversion / timestamp 等の列へ生成オプションに依らず
        // 無条件で付与し、(2) 共通契約の EntitySaveMetadata が INSERT / UPDATE から除外する列の識別にリフレクションで参照する。
        // Entity は常時生成され、付与のみが起きる Entity 単独生成でも属性型の定義が要るため、定義は常に出力する
        // （scriban 側のゲートで || runtime_package_export を足しパッケージ書き出し時も常に定義する）。
        const bool emitStoreGeneratedAttr = true;

        // 計算列・生成列のマーカー属性 [ComputedColumn] も同じ扱い＝列自身の事実なので生成オプション・方言に依らず
        // 無条件で付与し、EntitySaveMetadata が INSERT / UPDATE から除外する列の識別にリフレクションで参照する。
        // [StoreGeneratedColumn] とは意図的に別属性にする（版列の解決が「その属性の先頭 1 本＝版」を前提にしているため）
        const bool emitComputedColumnAttr = true;

        // ID 列のマーカー属性 [IdentityColumn] も同じ扱い（主キーでない ID 列へ無条件で付与し、EntitySaveMetadata が
        // INSERT / UPDATE から除外する）。[StoreGeneratedColumn] / [ComputedColumn] とは別属性にする
        // （版列の解決を巻き込まず、取込が告げる事実も「式」と「採番」で別物のため）
        const bool emitIdentityColumnAttr = true;

        // using は呼び出し側（GeneratedFileUsings）がバケット単位で解決済み。EF Core など外部依存の
        // 出し分けもそこで完結するため、レンダラーでは受け取った集合をそのまま流し込む
        var scriptObject = new Scriban.Runtime.ScriptObject
        {
            ["namespace_name"] = scope.NamespaceName,
            ["usings"] = scope.Usings,
            // ファイルヘッダ（auto-generated・using）と namespace 形式（file-scoped / block）の出し分け。
            // 単一スペックのファイルは render_header=true・block_namespace=false ＝ ヘッダ＋file-scoped namespace になる。
            // 非分割マルチ方言で 1 ファイルへ複数 namespace を連結するときは、先頭スペックのみヘッダを出し
            // 各スペックを block namespace で包む。
            ["render_header"] = scope.RenderHeader,
            ["block_namespace"] = scope.BlockNamespace,
            // DI 拡張・方言別 namespace の方言別サフィックス（SqlServer / Sqlite）。DI 拡張名はエンジン別で
            // 統一されているため、単一方言・マルチ方言とも同じ AddGenerated{ここ}Repositories を出す。
            ["dialect_di_suffix"] = GeneratedFilePlanner.DialectNamespaceSuffix(scope.Dialect),
            ["entity_classes"] = model.EntityClasses,
            ["edit_model_classes"] = model.EditModelClasses,
            ["mapper_classes"] = model.MapperClasses,
            ["repository_classes"] = model.RepositoryClasses,
            // 列・ナビゲーション・DbSet の宣言が隠す基底のメンバーの名前。外から見えるものはテンプレートの関数 hiding_modifier が new を付け、
            // internal のものは、見えるかが利用者のプロジェクトの分け方で変わるので hiding_warning_off / _on が警告を止める
            ["entity_base_members"] = GeneratedFixedMemberNames.EntityBaseMembers,
            ["entity_base_internal_members"] = GeneratedFixedMemberNames.EntityBaseInternalMembers,
            ["edit_model_base_members"] = GeneratedFixedMemberNames.EditModelBaseMembers,
            ["edit_model_base_internal_members"] =
                GeneratedFixedMemberNames.EditModelBaseInternalMembers,
            ["db_context_base_members"] = GeneratedFixedMemberNames.DbContextBaseMembers,
            ["include_data_annotations"] = options.IncludeDataAnnotations,
            ["include_json_ignore_on_parent_navigation"] =
                options.IncludeJsonIgnoreOnParentNavigation,
            ["emit_nav_ref_attr"] = emitNavRefAttr,
            ["emit_sql_column_type_attr"] = emitSqlColumnTypeAttr,
            ["emit_db_meta_attr"] = emitDbMetaAttr,
            // UNIQUE 制約の宣言属性 [UniqueConstraint] の定義出力可否（付与は entity_classes 側のブロックが持つ）。
            ["emit_unique_constraint_attr"] = emitUniqueConstraintAttr,
            // 無制限バイナリ列のマーカー属性の定義出力可否（付与可否は exclude_unbounded_binary で別制御）。
            ["emit_unbounded_binary_attr"] = emitUnboundedBinaryAttr,
            // store-generated 列（rowversion 等）のマーカー属性の定義出力可否（付与は property.is_row_version により無条件）。
            ["emit_store_generated_attr"] = emitStoreGeneratedAttr,
            // 計算列・生成列のマーカー属性の定義出力可否（付与は property.is_computed により無条件）。
            ["emit_computed_column_attr"] = emitComputedColumnAttr,
            // ID 列のマーカー属性の定義出力可否（付与は property.is_identity により無条件）。
            ["emit_identity_column_attr"] = emitIdentityColumnAttr,
            // マーカー属性 [UnboundedBinaryColumn] を Entity プロパティへ付与するか（オプション ON のときのみ真）。
            ["exclude_unbounded_binary"] = options.ExcludeUnboundedBinaryColumns,
            // バイナリ列アップロード（PUT）エンドポイントが 1 本でも生成されるか（allowUnboundedUploads 引数の出力条件）。
            ["has_binary_upload_endpoints"] = hasBinaryUploadEndpoints,
            ["generate_value_objects"] = options.GenerateValueObjects,
            ["value_object_classes"] = model.ValueObjectClasses,
            ["ef_core"] = model.EfCore,
            // 出力するバケットの絞り込み（分割時はファイルごとに切り替える。非分割時は全 true）
            ["render_runtime"] = scope.Runtime,
            ["render_value_objects"] = scope.ValueObjects,
            ["render_entities"] = scope.Entities,
            ["render_edit_models"] = scope.EditModels,
            ["render_mappers"] = scope.Mappers,
            ["render_ef_core"] = scope.EfCore,
            // 共通契約（インターフェイス・SqlQuery・メタデータ・グラフセーバ・RawSqlMapper 等）を出力するか。
            // 契約は Repository バケットに属し、分割時も Repository バケットのファイルにのみ出力する（EF Core 側は using で参照）。
            // マルチ方言時は契約スペックのみ true・方言実装スペックは false（契約は 1 回だけ出す）
            ["render_contract"] = scope.RenderContract,
            // QuickER 版 Repository の方言別実装（ADO 依存）を出力するか。Repository バケット内でこのフラグにより契約と実装を出し分ける
            // （EF Core 単独出力＝false のとき ADO 依存のコードを一切生成しない）
            ["repositories"] = scope.RepositoryImpl,
            // リモート操作用インターフェイス（I{Entity}RemoteRepository）を追加生成するか。OFF（既定）では
            // per-entity 契約・DI の出力は従来と同一。ON は純粋に追加的で、リモート面と転送 DI 登録が増えるだけ
            // （I{Entity}Repository は全機能面のまま）。固定 infra の基底分割（IRemoteRepositoryCore）は常時出力する（非破壊）。
            // リモートサービス生成（remote_services）はリモート面を前提とするため自動的に含意する。
            ["remote_contracts"] = options.GeneratesRemoteContracts,
            // リモート面の HTTP クライアント／サーバー実装を生成するか。クライアント固定 infra（RemoteJson・
            // RemoteRepositoryException・HttpRemoteRepositoryCore 等）と per-entity クライアント・DI 登録の出力を制御する。
            ["remote_services"] = options.GenerateRemoteServices,
            // このスペックがサーバー実装ファイル（{ベース名}.RemoteServer.g.cs）かどうか。
            ["render_remote_server"] = scope.RemoteServer,
            // このスペックが OpenAPI の変換のファイル（{ベース名}.OpenApi.g.cs）かどうかと、その表（型・値オブジェクト・エンティティ・操作）。
            ["render_openapi"] = scope.OpenApi,
            ["openapi"] = model.OpenApi,
            // リモート面の HTTP クライアント（per-entity クライアント・DI 登録・OwnedHttpClient）を出力するか。
            // Http バケットを含むスペックだけが true（分割時は Repositories.Http.g.cs・非分割時は本体スペックに同居）。
            ["render_http_client"] = scope.RenderHttpClient,
            // 双方向同期の支援コード（固定エンジン・per-entity 記述子／直結差分ソース・DI）を出力するか。
            // Sync バケットを含むスペックだけが true。
            ["render_sync"] = scope.Sync,
            // 同期専用エンドポイント（POST {prefix}/{ルート名}/Sync*）をサーバー実装ファイルへ張るか。
            // サーバー実装スペック（Sync バケットではなく RemoteServer バケット）で同期支援が有効なときだけ true＝
            // render_sync とは別軸（render_sync を立てると同期の固定エンジンごとサーバーファイルへ出てしまう）。
            ["render_sync_endpoints"] = scope.RemoteServer && options.GenerateSyncSupport,
            // この生成が双方向同期の支援コードを生成するか（スペックに依らない機能の有効化。remote_services と同じ立場）。
            // 同期が使う他バケットの固定の部品（SQLite の方言エンジンの ObservedSqlConnectionFactory）の出力条件に使う。
            ["sync_support"] = options.GenerateSyncSupport,
            // 同期対象テーブル（Repository 契約を持つ単一主キーのテーブル＝版なしも含む）の per-entity 生成素材。FK トポロジカル順（親→子）。
            ["sync_tables"] = model.SyncTables,
            // 同期の対象にしない印で同期から外した表。登録のクラスが、登録が断る型の名指しをこの一覧から作る
            // （印の表は記述子を持たない）
            ["sync_flagged_tables"] = model.SyncFlaggedTables,
            // そのうち開くたびの確認がトリガーと行の状態を落とす表のローカルの名前（スキーマ修飾の表は main の表でないので除く）
            ["sync_flagged_local_table_names"] = model
                .SyncFlaggedTables.Where(table => table.DropsLocalTracking)
                .Select(table => table.LocalTableName)
                .ToList(),
            // 版なし（rowversion 列なし）の同期対象テーブルが 1 つでもあるか。版なし専用のエンドポイント
            // マップ（MapVersionlessSyncEndpoints）は呼び出し側が 1 つも無ければ死蔵コードになるため、
            // このフラグで出し分ける（版ありだけの図の生成物からはメソッドごと消える）。
            ["has_versionless_sync_tables"] = model.SyncTables.Any(table => table.IsVersionless),
            // クエリ糖衣の静的クラス（SqlQueryExtensions＝IncludeGraph ＋ GetByIdAsync）の整形済み全文
            // （契約が出ない構成では空文字）。ツリーの組み立ては分岐と採番を伴うためビルダー側で行い、
            // テンプレートは埋め込むだけにする。
            ["include_graph_extensions"] = model.IncludeGraphExtensions,
            // DB 非依存のインメモリ Repository 群（InMemoryDataStore・InMemory{Entity}Repository・シーダー・DI）を出力するか。
            // 方言非依存のため契約を出すスペックで 1 度だけ true
            ["in_memory"] = scope.InMemory,
            // QuickER 版 Repository の生成方言と方言別プリミティブ（識別子クォート・ADO 型名）。
            ["repository_dialect"] = dialect.Dialect,
            // このスコープの方言エンジンが「DB が store-generated 列（rowversion）の値を採番する」ものか（能力フラグ）。
            // 方言名の比較（repository_dialect == "sqlserver"）で能力を問う代わりに用いる。方言を持たないスコープ
            // （InMemory / EF Core の固定部）では repository_dialect が RepositoryDialects[0] になり意味を持たないため、
            // このフラグを見る箇所は必ず repositories（方言エンジンを出力するスコープか）と併せて判定する。
            ["dialect_assigns_store_generated"] = dialect.AssignsStoreGeneratedValues,
            // このスコープの方言の UNIQUE 制約が NULL を値として比べるか（重複事前チェックが共有の照合へ渡す規則）。
            ["dialect_unique_nulls_collide"] = dialect.UniqueConstraintNullsCollide,
            // 生成物に「値を採番するエンジン」と「採番しないエンジン」が同居するか（マルチターゲットの非対称）。
            ["store_generated_dialects_differ"] = storeGeneratedDialectsDiffer,
            ["quote_open"] = dialect.QuoteOpen,
            ["quote_close"] = dialect.QuoteClose,
            ["quote_open_char"] = dialect.QuoteOpenChar,
            ["quote_close_char"] = dialect.QuoteCloseChar,
            ["sql_connection_type"] = dialect.ConnectionType,
            ["sql_command_type"] = dialect.CommandType,
            ["sql_parameter_type"] = dialect.ParameterType,
            ["sql_data_reader_type"] = dialect.DataReaderType,
            ["sql_transaction_type"] = dialect.TransactionType,
            ["repository_base_class"] = dialect.RepositoryBaseClass,
            ["sql_query_executor_class"] = dialect.SqlQueryExecutorClass,
            // 方言の表示名（"SQL Server" / "SQLite"）。生成コードのコメント・DI 拡張の説明文で
            // インライン三項（{{ if repository_dialect == "sqlserver" }}...{{ end }}）の重複を避けるための変数。
            ["dialect_display_name"] = dialect.DisplayName,
            // ランタイムのパッケージ書き出しモードと固定 infra の可視性。通常生成では既定（false / "internal"）で
            // 供給し、パッケージ書き出し時のみ RuntimePackageSourceRenderer が true / "public" を渡す。
            // 全経路へ必ず供給する（供給漏れがあると scriban が空文字を出し、その経路の出力が壊れるため）。
            ["runtime_package_export"] = scope.RuntimePackageExport,
            ["infra_visibility"] = scope.InfraVisibility,
            // スキーマ非依存の固定 infra を出力するか。通常生成は true。パッケージ参照モードの
            // 通常生成のみ false を渡し、固定 infra を落として per-entity・DI・DbContext だけを残す。
            // 全経路へ必ず供給する（供給漏れは scriban が空文字を出し、その経路の出力を壊すため）。
            ["emit_shared_infra"] = scope.EmitSharedInfra,
            // スキーマ依存物（per-entity・DI 登録・DbContext）を出力するか。通常生成は true。
            // パッケージ用ソースの書き出しのみ false を渡し、固定 infra だけを残す（emit_shared_infra と直交する第 2 軸）。
            // 全経路へ必ず供給する（供給漏れは scriban が空文字を出し、その経路の出力を壊すため）。
            ["emit_schema_dependent"] = scope.EmitSchemaDependent,
            // パッケージ参照モードでヘッダへ載せる案内行。通常生成は空リスト（追加行なし）。
            ["package_guidance_lines"] = scope.PackageGuidanceLines,
            // ブロック名前空間の内側へ出す方言限定 using（非分割マルチ方言のパッケージ参照モードのみ非空）。
            ["block_usings"] = scope.BlockUsings,
        };

        // テンプレートは本ライブラリ内に固定で持つ信頼済みのものであり、ループ回数・出力量は ER 図の規模に
        // 応じて正当に増減する。Scriban 既定の上限のままだと大規模スキーマで出力が無言で打ち切られるため、
        // 関連する上限をすべて無効化（0 = 無制限）して全件を確実に出力する。
        //   - LoopLimit: ループ反復回数の上限（既定 1000）
        //   - LimitToString: レンダリング出力長の上限（既定 1MB = 1048576 文字。超過分は "..." で切り捨て）
        //   - StrictVariables: 未定義変数の参照を例外にする（既定 false だと黙って空文字が出て、変数名の
        //     打ち間違い・供給漏れが「その箇所だけ欠けた生成物」として静かに通る）
        var context = new TemplateContext
        {
            LoopLimit = 0,
            LimitToString = 0,
            StrictVariables = true,
        };

        context.PushGlobal(scriptObject);
        var rendered =
            template.Render(context).ReplaceLineEndings(Environment.NewLine).TrimEnd()
            + Environment.NewLine;

        // 条件ブロック（{{ if }}）のスキップ時などに生じる連続空行を 1 行へ正規化する。
        // C# では 2 行以上連続する空行は不要で、CSharpier も 1 行へ畳むため、それに合わせる。
        // ただし逐語文字列リテラル（@"..."＝自由 SQL の埋め込み）の内側は畳まない＝SQL の文字列リテラルに
        // 連続空行を含むユーザーの SQL を黙って書き換えないため（範囲は FindVerbatimStringRanges）。
        var verbatimRanges = FindVerbatimStringRanges(rendered);

        return Regex.Replace(
            rendered,
            $"(?:{Regex.Escape(Environment.NewLine)}){{3,}}",
            match =>
                verbatimRanges.Any(range => match.Index >= range.Start && match.Index < range.End)
                    ? match.Value
                    : Environment.NewLine + Environment.NewLine
        );
    }

    /// <summary>
    /// C# ソーステキスト中の逐語文字列リテラル（<c>@"..."</c>・<c>$@"..."</c> / <c>@$"..."</c>）の
    /// 範囲（開始・終了オフセット）を列挙する
    /// </summary>
    /// <remarks>
    /// 連続空行の畳み込みから逐語リテラルの中身を除外するための軽量な字句走査。誤認しないために
    /// 行コメント・ブロックコメント・文字リテラル・通常文字列（<c>\</c> エスケープ）・補間文字列
    /// （穴 <c>{...}</c> の内側はコードとして再帰的に走査＝穴の中の文字列も正しく素通りする）を
    /// 認識して読み飛ばす。逐語リテラル内の <c>""</c> はエスケープとして扱う。XmlDoc コメント内の
    /// <c>@"</c>（説明由来）は行コメント扱いで素通りするので範囲にならない。
    /// </remarks>
    private static List<(int Start, int End)> FindVerbatimStringRanges(string text)
    {
        var ranges = new List<(int Start, int End)>();
        // 補間文字列の穴の入れ子（$"...{ code }..."）をコードとして再帰走査するための波括弧深さスタック。
        // 要素 1 つ＝補間文字列 1 段。値は現在の穴の波括弧深さ（0 = 文字列部分を走査中）
        var interpolationHoles = new Stack<int>();
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            // 補間文字列の文字列部分を走査中（穴の外）
            if (interpolationHoles.Count > 0 && interpolationHoles.Peek() == 0)
            {
                if (c == '\\' && i + 1 < text.Length)
                {
                    i += 2;
                    continue;
                }

                if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }

                if (c == '}' && i + 1 < text.Length && text[i + 1] == '}')
                {
                    i += 2;
                    continue;
                }

                if (c == '{')
                {
                    // 穴の開始＝以降はコードとして走査する（深さ 1）
                    interpolationHoles.Pop();
                    interpolationHoles.Push(1);
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    interpolationHoles.Pop();
                    i++;
                    continue;
                }

                i++;
                continue;
            }

            // 行コメント（/// の XmlDoc も含む）
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            // ブロックコメント
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;

                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                {
                    i++;
                }

                i = Math.Min(i + 2, text.Length);
                continue;
            }

            // 文字リテラル（'\'' などのエスケープを許す）
            if (c == '\'')
            {
                i++;

                while (i < text.Length && text[i] != '\'')
                {
                    i += text[i] == '\\' ? 2 : 1;
                }

                i++;
                continue;
            }

            // 逐語文字列（@" / $@" / @$"）
            var isVerbatim =
                (c == '@' && i + 1 < text.Length && text[i + 1] == '"')
                || (
                    (c == '@' || c == '$')
                    && i + 2 < text.Length
                    && (text[i + 1] == '@' || text[i + 1] == '$')
                    && text[i + 1] != c
                    && text[i + 2] == '"'
                );

            if (isVerbatim)
            {
                var start = i;
                i += text[i + 1] == '"' ? 2 : 3;

                while (i < text.Length)
                {
                    if (text[i] == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            i += 2;
                            continue;
                        }

                        i++;
                        break;
                    }

                    i++;
                }

                ranges.Add((start, i));
                continue;
            }

            // 補間文字列の開始（$"。$@" は上の逐語側で処理済み）
            if (c == '$' && i + 1 < text.Length && text[i + 1] == '"')
            {
                interpolationHoles.Push(0);
                i += 2;
                continue;
            }

            // 通常文字列（\ エスケープ）
            if (c == '"')
            {
                i++;

                while (i < text.Length && text[i] != '"')
                {
                    i += text[i] == '\\' ? 2 : 1;
                }

                i++;
                continue;
            }

            // 補間文字列の穴の内側＝コードとしての波括弧の入れ子を追う（文字列・コメントの検出より後に
            // 置く＝穴の中のリテラルに含まれる { } を深さとして数えない）。深さ 0 へ戻ったら文字列部分へ復帰
            if (interpolationHoles.Count > 0)
            {
                if (c == '{')
                {
                    interpolationHoles.Push(interpolationHoles.Pop() + 1);
                }
                else if (c == '}')
                {
                    interpolationHoles.Push(interpolationHoles.Pop() - 1);
                }
            }

            i++;
        }

        return ranges;
    }
}

/// <summary>
/// QuickER 版 Repository の生成方言ごとに変わるプリミティブ（識別子クォート文字・ADO 型名）を保持する
/// </summary>
/// <remarks>
/// テンプレートはこれらを細粒度置換した箇所で参照する。sqlserver は識別子クォート <c>[</c> <c>]</c>・
/// <c>SqlConnection</c> 等を返す。
/// sqlite は識別子クォート <c>"</c> と Microsoft.Data.Sqlite の <c>SqliteConnection</c> 等を返す。
/// 未知方言は sqlserver 相当へフォールバックする（塊で異なる SQL は
/// テンプレート側の <c>{{ if repository_dialect == "sqlserver" }}</c> ／ <c>else</c> で出し分ける）。
/// </remarks>
internal sealed class RepositoryDialectVariables
{
    /// <summary>
    /// その方言の DB が store-generated 列（<c>rowversion</c> / <c>timestamp</c>）の値を採番するか（能力フラグ）
    /// </summary>
    /// <remarks>
    /// 採番する方言では当該列が並行トークンになり、Repository が INSERT / UPDATE の対象から外して版ガードを掛ける。
    /// 採番しない方言では同じ列がただのバイナリ列で、書き込み除外も版ガードも無い（マルチターゲットのミラー置き場）。
    /// テンプレート側はこの能力を <c>dialect_assigns_store_generated</c> として受け取り、方言名の比較を避ける。
    /// </remarks>
    public static bool AssignsStoreGenerated(string? dialect) =>
        !string.Equals(dialect?.Trim(), "sqlite", StringComparison.OrdinalIgnoreCase);

    public RepositoryDialectVariables(string? dialect)
    {
        Dialect = string.IsNullOrWhiteSpace(dialect) ? "sqlserver" : dialect;
        AssignsStoreGeneratedValues = AssignsStoreGenerated(Dialect);

        // 方言ごとに ADO 型名・識別子クォート・基底クラス名を切り替える。方言固有の SQL の塊
        // （FOR JSON プランナ vs マルチクエリ Include 等）はテンプレートの if 分岐が担うため、
        // ここは細粒度プリミティブ（型名・クォート）に留める。未知方言は sqlserver 相当へフォールバックする。
        switch (Dialect)
        {
            // SQLite: 識別子は二重引用符（"）、ADO 型は Microsoft.Data.Sqlite の Sqlite 系。
            // クォートは通常の C# 補間文字列 $"..." 内へ埋め込むため、バックスラッシュでエスケープした \" の形で持つ
            // （$"..." では "" は無効。エスケープは \" が正しい）。文字リテラル 'x' 比較用には素の 1 文字（"）を別変数で持つ。
            case "sqlite":
                QuoteOpen = "\\\"";
                QuoteClose = "\\\"";
                QuoteOpenChar = "\"";
                QuoteCloseChar = "\"";
                ConnectionType = "SqliteConnection";
                CommandType = "SqliteCommand";
                ParameterType = "SqliteParameter";
                DataReaderType = "SqliteDataReader";
                TransactionType = "SqliteTransaction";
                RepositoryBaseClass = "SqliteRepository";
                SqlQueryExecutorClass = "SqliteSqlQueryExecutor";
                DisplayName = "SQLite";
                UniqueConstraintNullsCollide = false;
                break;

            default:
                QuoteOpen = "[";
                QuoteClose = "]";
                QuoteOpenChar = "[";
                QuoteCloseChar = "]";
                ConnectionType = "SqlConnection";
                CommandType = "SqlCommand";
                ParameterType = "SqlParameter";
                DataReaderType = "SqlDataReader";
                TransactionType = "SqlTransaction";
                RepositoryBaseClass = "SqlServerRepository";
                SqlQueryExecutorClass = "SqlServerSqlQueryExecutor";
                DisplayName = "SQL Server";
                UniqueConstraintNullsCollide = true;
                break;
        }
    }

    /// <summary>生成方言（既定 "sqlserver"）</summary>
    public string Dialect { get; }

    /// <summary>この方言の DB が store-generated 列の値を採番するか（<see cref="AssignsStoreGenerated"/> の結果）</summary>
    public bool AssignsStoreGeneratedValues { get; }

    /// <summary>
    /// この方言の UNIQUE 制約が NULL を値として比べるか（SQL Server＝true＝同じ組の 2 行目の NULL を断る・SQLite＝false＝NULL の行は
    /// いくつでも入る）。QuickER 版 Repository の重複事前チェック（<c>CheckUniquenessAsync</c>）が、共有の照合へこの規則を渡す。
    /// テンプレート側は <c>dialect_unique_nulls_collide</c> として受け取る
    /// </summary>
    public bool UniqueConstraintNullsCollide { get; }

    /// <summary>識別子クォート開始（C# 文字列リテラル埋め込み用。SQL Server: <c>[</c>、SQLite: <c>""</c>）</summary>
    public string QuoteOpen { get; }

    /// <summary>識別子クォート終了（C# 文字列リテラル埋め込み用。SQL Server: <c>]</c>、SQLite: <c>""</c>）</summary>
    public string QuoteClose { get; }

    /// <summary>識別子クォート開始の 1 文字（C# 文字リテラル <c>'x'</c> 用。SQL Server: <c>[</c>、SQLite: <c>"</c>）</summary>
    public string QuoteOpenChar { get; }

    /// <summary>識別子クォート終了の 1 文字（C# 文字リテラル <c>'x'</c> 用。SQL Server: <c>]</c>、SQLite: <c>"</c>）</summary>
    public string QuoteCloseChar { get; }

    /// <summary>接続型名（SQL Server: <c>SqlConnection</c>）</summary>
    public string ConnectionType { get; }

    /// <summary>コマンド型名（SQL Server: <c>SqlCommand</c>）</summary>
    public string CommandType { get; }

    /// <summary>パラメータ型名（SQL Server: <c>SqlParameter</c>）</summary>
    public string ParameterType { get; }

    /// <summary>データリーダー型名（SQL Server: <c>SqlDataReader</c>）</summary>
    public string DataReaderType { get; }

    /// <summary>トランザクション型名（SQL Server: <c>SqlTransaction</c>）</summary>
    public string TransactionType { get; }

    /// <summary>
    /// Repository 基底クラス名（SQL Server: <c>SqlServerRepository</c>、SQLite: <c>SqliteRepository</c>）。
    /// 拡張シム層の現行名（＝利用者が partial を書く面）で、実装の置き場である固定ランタイム側の型名は
    /// テンプレートがこの値へ <c>Core</c> を連結して組み立てる
    /// </summary>
    public string RepositoryBaseClass { get; }

    /// <summary>SqlQuery の ADO 実行器クラス名（SQL Server: <c>SqlServerSqlQueryExecutor</c>、SQLite: <c>SqliteSqlQueryExecutor</c>）</summary>
    public string SqlQueryExecutorClass { get; }

    /// <summary>方言の表示名（SQL Server: <c>SQL Server</c>、SQLite: <c>SQLite</c>）。生成コードのコメント・DI 拡張の説明文に用いる</summary>
    public string DisplayName { get; }
}
