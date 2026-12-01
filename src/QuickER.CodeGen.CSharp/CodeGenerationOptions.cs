using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// C# コード生成の動作を制御するオプション
/// </summary>
/// <remarks>
/// 生成対象（Entity / EditModel / Mapper / Repository）の選択と、
/// 出力先・属性付与の有無を指定する。全プロパティは <c>init</c> 専用で、生成中に変化しない。
/// <c>record</c> なのは <c>with</c> 式で「1 項目だけ変えた設定」を作れるようにするため
/// （手書きの全プロパティ複製はプロパティ追加時に写し漏れて、その構成が黙って未検証になる）。
/// </remarks>
public sealed record CodeGenerationOptions
{
    /// <summary>生成コードを配置するルート名前空間。空白の場合はビルダー側で既定値 "Generated" にフォールバックする</summary>
    public string RootNamespace { get; init; } = "Generated";

    /// <summary>出力ファイル名。".g.cs" で終わらない場合はサービス側で補正される</summary>
    public string OutputFileName { get; init; } = "QuickEREntities.g.cs";

    /// <summary>WPF バインディング向けの EditModel クラスを生成するかどうか</summary>
    public bool GenerateEditModels { get; init; } = true;

    /// <summary>Entity と EditModel を相互変換する Mapper クラスを生成するかどうか</summary>
    public bool GenerateMappers { get; init; } = true;

    /// <summary>QuickER の SQL Server 実装（<c>Microsoft.Data.SqlClient</c> 依存）の Repository クラス群を生成するかどうか（既定 false）</summary>
    /// <remarks>
    /// SqlServerRepositoryCore 基底・各エンティティ実装・接続ファクトリ・SqlExecutor・SqlExpressionTranslator・
    /// エンジン別 DI 拡張 <c>AddGenerated{方言}Repositories</c> を生成する。共通契約（インターフェイス・SqlQuery・メタデータ等）は
    /// <see cref="GenerateEfCoreRepositories"/> と共有し、どちらか一方が ON なら生成される。
    /// 既定では DB アクセスコードを生成しない（GUI の DB アクセス「なし」と同じ既定）
    /// </remarks>
    public bool GenerateRepositories { get; init; }

    /// <summary>
    /// QuickER 版 Repository を生成する方言の一覧（複数指定で 1 回の生成に複数方言実装を同梱する）。
    /// </summary>
    /// <remarks>
    /// <c>null</c> または空のときは既定 <c>"sqlserver"</c> の単一へフォールバックする。実効値の解決・正規化
    /// （重複排除・未対応方言の検証）は <see cref="ResolveRepositoryDialects"/> に 1 箇所へ集約する。
    /// 対応方言は <see cref="SupportedRepositoryDialects"/> を参照（GUI / CLI 共通）。
    /// </remarks>
    public IReadOnlyList<string>? RepositoryDialects { get; init; }

    /// <summary>
    /// 実効的なQuickER 版 Repository 生成方言の一覧を解決する（唯一の正）。
    /// </summary>
    /// <remarks>
    /// 解決規則:
    /// <list type="number">
    ///   <item><see cref="RepositoryDialects"/> が非空ならそれを、空/未指定なら既定 <c>"sqlserver"</c> の単一を採る</item>
    ///   <item>各要素を Trim し、空要素は除去する</item>
    ///   <item>
    ///     大文字小文字を無視して照合し、<see cref="SupportedRepositoryDialects"/> 側の正規綴りへ置換して返す
    ///     （原綴りのまま返すと、方言分岐は Ordinal 比較のため <c>"SQLite"</c> 指定で SQL Server 側の基底＋
    ///     SQLite の using が混ざったコンパイル不能な出力が診断なしで出る）
    ///   </item>
    ///   <item>大文字小文字を無視して重複を除去する（指定順を維持する）</item>
    ///   <item>
    ///     未対応方言（<see cref="SupportedRepositoryDialects"/> 外）が含まれる場合、
    ///     <see cref="GenerateRepositories"/> が <c>true</c> なら <see cref="ArgumentException"/> を投げ、
    ///     <c>false</c> なら既定 <c>"sqlserver"</c> の単一へフォールバックする
    ///     （方言指定が生成物に影響しない構成のため検証しない）
    ///   </item>
    ///   <item>結果が空になった場合は既定 <c>"sqlserver"</c> の単一を返す（従来挙動の保険）</item>
    /// </list>
    /// <para>
    /// プロパティでなくメソッドにしているのは、未対応方言で例外を投げるため。record の <c>ToString()</c> は公開プロパティを
    /// すべて読むので、投げるプロパティがあるとオプションを文字列化（デバッガ・ログ・テストの表示名）するだけで例外になる。
    /// </para>
    /// </remarks>
    public IReadOnlyList<string> ResolveRepositoryDialects()
    {
        var source = RepositoryDialects is { Count: > 0 } ? RepositoryDialects : ["sqlserver"];

        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in source)
        {
            var value = raw?.Trim();

            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            if (!SupportedRepositoryDialects.Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                if (!GenerateRepositories)
                {
                    // QuickER 版 Repository を生成しない構成では方言指定が生成物に影響しないため検証しない。
                    // CLI は --repository-dialects 未指定時に図の方言名（例 postgresql）を焼き込むため、ここで例外にすると
                    // Repository 非生成の generate まで落ちる。GUI の空リスト時と同じ既定へ倒し、出力を GUI/CLI で対称に保つ
                    return ["sqlserver"];
                }

                throw new ArgumentException(
                    string.Format(
                        Strings.CodeGen_Error_UnsupportedRepositoryDialect,
                        value,
                        string.Join(", ", SupportedRepositoryDialects)
                    )
                );
            }

            if (seen.Add(value))
            {
                // 下流の方言分岐（テンプレート・クエリ計画）は Ordinal 比較のため、正規綴りへ置換して返す
                resolved.Add(
                    SupportedRepositoryDialects.First(dialect =>
                        string.Equals(dialect, value, StringComparison.OrdinalIgnoreCase)
                    )
                );
            }
        }

        return resolved.Count > 0 ? resolved : ["sqlserver"];
    }

    /// <summary>
    /// QuickER 版 Repository が対応する生成方言の一覧（プロバイダ名と同一の識別子。例: <c>"sqlserver"</c>, <c>"sqlite"</c>）。
    /// </summary>
    /// <remarks>
    /// GUI（生成ダイアログの選択可否判定）と CLI（未対応方言の早期エラー）が単一ソースとして参照する。
    /// PostgreSQL / MySQL / Oracle は将来対応予定のためここには含めない。<c>QuickER.CodeGen.CSharp</c> は DB 非依存を保つため、
    /// ここに置くのは文字列識別子の一覧のみで、各プロバイダの実装や型情報は一切参照しない。
    /// </remarks>
    public static IReadOnlyList<string> SupportedRepositoryDialects { get; } =
    ["sqlserver", "sqlite"];

    /// <summary>
    /// リモート操作用の Repository インターフェイス（<c>I{Entity}RemoteRepository</c>）を追加生成するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、ネットワーク境界を越えられる操作（CRUD・保存・名前付きクエリ）だけを持つ
    /// <c>I{Entity}RemoteRepository</c>（<c>IRemoteRepository&lt;TEntity, TKey&gt;</c> 相当の基底を継承）を追加生成し、
    /// 既存の <c>I{Entity}Repository</c> はそれを継承する全機能面（<c>Query()</c>・生 SQL・一括追加も持つ）になる。
    /// 純粋に追加的な変更のため、ON にしても既存の利用コードは一切壊れない。
    /// </para>
    /// <para>
    /// アプリ本体がリモート面だけに依存すれば、将来その実体を Web サービス経由の実装（3 階層化）へ差し替えても
    /// コンパイル時に安全が保証される。DI はリモート面を同一実装インスタンスへの転送として追加登録する
    /// （keyed 版も同様）。実装クラス・ランタイムエンジンに分岐はなく、間仕切りは純粋にインターフェイス水準。
    /// </para>
    /// </remarks>
    public bool GenerateRemoteContracts { get; init; }

    /// <summary>
    /// リモート面を HTTP + JSON で提供するクライアント／サーバー実装を生成するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、(1) リモート面の HTTP クライアント実装（<c>Http{Entity}RemoteRepository</c>＝BCL の
    /// <c>HttpClient</c> のみ使用・<c>AddGeneratedHttpRemoteRepositories</c> で DI 登録）を本体生成物へ同梱し、
    /// (2) ASP.NET Core Minimal API のサーバー実装（<c>MapGeneratedRemoteEndpoints</c>）を別ファイル
    /// <c>{ベース名}.RemoteServer.g.cs</c> へ追加出力する。サーバーファイルは ASP.NET Core の
    /// FrameworkReference（<c>Microsoft.AspNetCore.App</c>）を持つプロジェクトに置くこと。
    /// </para>
    /// <para>
    /// リモート面（<see cref="GenerateRemoteContracts"/>）が前提のため、本オプション ON はリモート面の生成を自動的に含意する。
    /// 直列化はランタイム既存の JSON 設定（VO コンバータ・RowState 込み）を使い、
    /// <c>SaveConflictException</c> は HTTP 409 を介して型ごと復元される（直結⇔リモートで catch が変わらない）。
    /// </para>
    /// </remarks>
    public bool GenerateRemoteServices { get; init; }

    /// <summary>
    /// リモートサービスの OpenAPI の説明書を通信の形に直す変換を生成するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、別ファイル <c>{ベース名}.OpenApi.g.cs</c> を追加出力する。中身は ASP.NET Core の説明書の生成器
    /// （<c>Microsoft.AspNetCore.OpenApi</c>）へ足す変換（<c>AddGeneratedRemoteOpenApi</c>）で、自動の型の説明を通信の形
    /// （プロパティ名・値オブジェクト・列挙・<c>Values</c> の辞書・operationId）へ直す。ファイルはサーバーのプロジェクトに置き、
    /// そのプロジェクトが <c>Microsoft.AspNetCore.OpenApi</c> を参照すること（ランタイムパッケージには入れない）。
    /// </para>
    /// <para>
    /// エンドポイントの型の宣言（タグ・要求と応答の型・状態コード）はこのオプションに依らずサーバー実装へ常に出る。
    /// HTTP サーバー（<see cref="GenerateRemoteServices"/>）を生成しない構成で指定すると生成時エラー。
    /// </para>
    /// </remarks>
    public bool GenerateOpenApi { get; init; }

    /// <summary>
    /// EF Core 用コード（DbContext・Fluent API 構成・EF Core 版 Repository 実装）を生成するかどうか。
    /// </summary>
    /// <remarks>
    /// 生成される DbContext は既存 Entity をそのまま既存スキーマへ接続する用途（方言非依存・1 本）で、
    /// スキーマ作成（Migrations / EnsureCreated）は範囲外とする。<see cref="GenerateRepositories"/> とは独立に選べ、
    /// EF Core 単独出力時はQuickER の SQL Server 実装（<c>Microsoft.Data.SqlClient</c> 依存）を一切含まない。
    /// 共通契約（インターフェイス・SqlQuery・メタデータ等）は <see cref="GenerateRepositories"/> と共有する
    /// </remarks>
    public bool GenerateEfCoreRepositories { get; init; }

    /// <summary>
    /// DB 非依存のインメモリ Repository 群（<c>InMemory{Entity}Repository</c>・<c>InMemoryDataStore</c>・
    /// <c>InMemorySampleData</c>・<c>AddGeneratedInMemoryRepositories</c>）を生成するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 実 DB を使わず、共通契約（<c>I{Entity}Repository</c> / <c>IRepository</c> / <c>SqlQuery</c> 等）と同じ API を
    /// メモリ上の辞書で満たす。プロトタイピング・UI 検証・単体テスト向けで、生 SQL 系メソッドは
    /// <see cref="NotSupportedException"/> を投げる（実 DB の Repository へ切り替える案内）。共通契約は
    /// <see cref="GenerateRepositories"/> / <see cref="GenerateEfCoreRepositories"/> と共有する（どれか一つでも ON なら契約を生成）。
    /// </para>
    /// <para>
    /// 方言に依存しないため、QuickER 版 Repository のマルチターゲット・<see cref="GenerateEfCoreRepositories"/>・
    /// <see cref="UseRuntimePackages"/> のいずれとも併用できる（パッケージ参照モードではインメモリ基盤の固定 infra を
    /// <c>QuickER.Runtime.InMemory</c> パッケージが担い、per-entity 実装・シーダー・DI 登録だけが生成側に残る）。
    /// </para>
    /// </remarks>
    public bool GenerateInMemoryRepositories { get; init; }

    /// <summary>
    /// サーバー（SQL Server）とローカル（SQLite）のハイブリッド構成で双方向の差分同期を行う支援コード
    /// （同期エンジン・同期記述子・差分ソース・DI 登録）を生成するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、<see cref="RepositoryDialects"/> がちょうど <c>"sqlserver"</c> と <c>"sqlite"</c> の 2 方言で、
    /// かつ同期可能テーブル（Repository 契約を持つ単一主キーのテーブルで、名前がスキーマ修飾でないもの）が 1 つ以上あることを要求する
    /// （満たさない指定は生成時の診断エラー）。<c>rowversion</c>（<c>timestamp</c>）列の有無は対象でなく
    /// モードを決める＝版あり＝増分ダウンロード＋競合検出／版なし＝後勝ち・全量スキャン。
    /// </para>
    /// <para>
    /// サーバー側には追加スキーマを一切作らない。ローカル（SQLite）にだけ状態のテーブル 3 つ
    /// （<c>quicker_sync_state</c>・行ごとの状態 <c>quicker_sync_row</c>・表ごとの再開点 <c>quicker_sync_table</c>）と、
    /// 同期するテーブルの変更を記録するトリガーを実行時に用意する。
    /// ローカルの変更はそのトリガーが業務の書き込みと同じトランザクションで記録する。
    /// </para>
    /// <para>
    /// <see cref="GenerateRepositories"/> が前提（QuickER 版 Repository の実装が同期の読み書き経路になる）。
    /// <see cref="GenerateEfCoreRepositories"/> とはマルチターゲットの排他規則により自動的に併用できない。
    /// </para>
    /// </remarks>
    public bool GenerateSyncSupport { get; init; }

    /// <summary>
    /// リモート面（<c>I{Entity}RemoteRepository</c>）を生成するか（<see cref="GenerateRemoteContracts"/>、またはそれを含意する
    /// <see cref="GenerateRemoteServices"/>）。リモート面を生成する構成では、エンティティ固有の契約（Stream アクセサ・
    /// EditModel の DB 照合の引数）もリモート面へ置く
    /// </summary>
    public bool GeneratesRemoteContracts => GenerateRemoteContracts || GenerateRemoteServices;

    /// <summary>Repository 契約（共通契約バケット）の生成が必要か（QuickER 版 / EF Core / インメモリのいずれかが有効）</summary>
    public bool GeneratesRepositoryContract =>
        GenerateRepositories || GenerateEfCoreRepositories || GenerateInMemoryRepositories;

    /// <summary>[Table] [Key] [Required] [MaxLength] などの文書・検証系の属性（DB 定義メタ属性を含む）を付与するかどうか</summary>
    /// <remarks>
    /// <c>[Column]</c> はこのオプションの対象外で、永続化の構造マッピングとして常時付与する
    /// （生成ランタイムの列判定＝<c>EntityBaseCore</c> の値プロパティと <c>EntitySaveMetadata</c> の列集合が
    /// <c>[Column]</c> を許可リストとして読むため。付いていないプロパティは列ではない）。
    /// </remarks>
    public bool IncludeDataAnnotations { get; init; } = true;

    /// <summary>親参照ナビゲーションへ [JsonIgnore] を付与するかどうか（JSON シリアライズ時の循環参照対策）</summary>
    public bool IncludeJsonIgnoreOnParentNavigation { get; init; } = true;

    /// <summary>全カラムを値オブジェクト（Value Object）として生成するかどうか。ON で Entity/EditModel/Mapper/Repository のプロパティ型が VO になる</summary>
    public bool GenerateValueObjects { get; init; }

    /// <summary>string 型の主キーを GuidKey 値オブジェクト（GUID を文字列保持・無引数生成で自動採番）にするかどうか。<see cref="GenerateValueObjects"/> が ON かつ PK が string のときのみ適用</summary>
    public bool UseGuidKeyForStringPrimaryKey { get; init; }

    /// <summary>
    /// 出力をカテゴリ（Entity / EditModel / Mapper / Repository / ValueObject / Runtime）ごとに別ファイル・別名前空間へ分割するかどうか
    /// </summary>
    /// <remarks>
    /// false（既定）: 全クラスを <see cref="RootNamespace"/> の単一ファイル（<see cref="OutputFileName"/>）へ出力する（従来動作）。
    /// true: 生成対象カテゴリと共有基盤（Runtime）をそれぞれ 1 カテゴリ 1 ファイルへ出力し、各ファイルに個別の名前空間を与える
    /// </remarks>
    public bool SplitFilesByCategory { get; init; }

    /// <summary>
    /// 生成ファイルを層別フォルダ（ドメイン／プレゼンテーション／インフラストラクチャ／サーバー）へ振り分けて出力するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき <see cref="SplitFilesByCategory"/> を自動的に含意し（リモートサービスがリモート面を含意するのと同じ流儀）、
    /// 分割された各ファイルを出力ディレクトリ直下の層別サブフォルダへ書き出す。バケット→層の対応は固定:
    /// ドメイン層＝Entity / ValueObject / Repository 契約 / Runtime コア（インライン時）、
    /// プレゼンテーション層＝EditModel / Mapper、
    /// インフラ層＝方言別実装 / EF Core / インメモリ / 同期 / HTTP クライアントと各固定 infra、
    /// サーバー層＝リモートサーバー実装＋ASP.NET Core 固定部。
    /// API リファレンス Markdown（.g.md）はどの csproj にも属さないため既定では出力ディレクトリ直下のまま
    /// （<see cref="ApiDocsSubdirectory"/> で任意のサブフォルダへ移せる）。
    /// </para>
    /// <para>
    /// 名前空間の既定も層フォルダへ追従する（層ルート＝フォルダパスの <c>/</c> を <c>.</c> へ変換した値。
    /// 例 <c>MyApp.Domain/Generated</c> なら Entity は <c>MyApp.Domain.Generated.Entities</c>）。
    /// <see cref="EntityNamespace"/> 等の明示指定があればそちらが優先される。層分けの ON/OFF で変わるのは
    /// ファイル配置と名前空間宣言・using 行だけで、それ以外の生成テキストは <see cref="SplitFilesByCategory"/> 単独時と一致する。
    /// </para>
    /// </remarks>
    public bool LayeredOutput { get; init; }

    /// <summary>層別出力時のドメイン層フォルダ（出力ディレクトリからの相対パス）。空なら <c>Domain</c>。<c>MyApp.Domain/Generated</c> のような複数階層も可（絶対パス・<c>..</c> は診断エラー）</summary>
    public string? DomainLayerDirectory { get; init; }

    /// <summary>層別出力時のプレゼンテーション層フォルダ（出力ディレクトリからの相対パス）。空なら <c>Presentation</c></summary>
    public string? PresentationLayerDirectory { get; init; }

    /// <summary>層別出力時のインフラストラクチャ層フォルダ（出力ディレクトリからの相対パス）。空なら <c>Infrastructure</c></summary>
    public string? InfrastructureLayerDirectory { get; init; }

    /// <summary>層別出力時のサーバー層フォルダ（出力ディレクトリからの相対パス）。空なら <c>Server</c>。リモートサービス生成時のみ使われる</summary>
    public string? ServerLayerDirectory { get; init; }

    /// <summary>
    /// 生成コード（<c>.g.cs</c>）の出力先サブフォルダ（既定 null＝サブフォルダを作らない）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 層別出力（<see cref="LayeredOutput"/>）のときは層フォルダの下、そうでなければ出力ディレクトリの下へ
    /// 1 段掘る（例: <c>Generated</c> なら <c>Domain/Generated/Entities.g.cs</c>・<c>Generated/EcOrder.g.cs</c>）。
    /// 分割・非分割を問わず全出力モードで有効で、生成コードと手書きコードを同じプロジェクト内で分けるために使う。
    /// </para>
    /// <para>
    /// <b>名前空間には一切影響しない</b>（層フォルダと違い <see cref="GeneratedFilePlanner.LayerNamespaceRoot"/> の
    /// 導出には入らない）。手書きの partial 実装を生成物と同じ名前空間・別フォルダへ置けるようにするための設計で、
    /// 名前空間に現れない以上 C# 識別子である必要もない（<c>generated-code</c> のような名前も許す）。
    /// </para>
    /// <para>
    /// 複数階層（<c>Generated/QuickER</c>）可で、絶対パス・ドライブ指定・<c>..</c> は生成時診断エラー
    /// （層フォルダ・<see cref="ApiDocsSubdirectory"/> と同じ規則＝<see cref="LayerDirectoryValidator"/> を共有）。
    /// API リファレンス Markdown（<c>.g.md</c>）はこのサブフォルダに追随しない＝置き場は
    /// <see cref="ApiDocsSubdirectory"/> だけが決める。
    /// </para>
    /// </remarks>
    public string? CodeSubdirectory { get; init; }

    /// <summary>分割出力が実際に有効か（<see cref="SplitFilesByCategory"/> の明示指定、または <see cref="LayeredOutput"/> による含意）</summary>
    /// <remarks>生成側の分割判定はすべて本プロパティを読む（単一ファイルは層へ割れないため、層別出力は分割を構造的に前提とする）</remarks>
    public bool EffectiveSplitFilesByCategory => SplitFilesByCategory || LayeredOutput;

    /// <summary>分割時の共有基盤（基底クラス・属性・VO 基底・JSON コンバータ）の名前空間。空なら <c>{RootNamespace}.Runtime</c> へフォールバックする</summary>
    public string? RuntimeNamespace { get; init; }

    /// <summary>分割時の Entity クラスの名前空間。空なら <c>{RootNamespace}.Entities</c>（層別出力では層ルート由来）へフォールバックする</summary>
    public string? EntityNamespace { get; init; }

    /// <summary>分割時の EditModel クラスの名前空間。空なら <c>{RootNamespace}.EditModels</c>（層別出力では層ルート由来）へフォールバックする</summary>
    public string? EditModelNamespace { get; init; }

    /// <summary>分割時の Mapper クラスの名前空間。空なら <c>{RootNamespace}.Mappers</c>（層別出力では層ルート由来）へフォールバックする</summary>
    public string? MapperNamespace { get; init; }

    /// <summary>分割時の Repository クラス群の名前空間。空なら <c>{RootNamespace}.Repositories</c>（層別出力では層ルート由来）へフォールバックする。非分割のマルチ方言レイアウトでも契約 namespace として使われる</summary>
    public string? RepositoryNamespace { get; init; }

    /// <summary>分割時の値オブジェクトクラスの名前空間。空なら <c>{RootNamespace}.ValueObjects</c>（層別出力では層ルート由来）へフォールバックする</summary>
    public string? ValueObjectNamespace { get; init; }

    /// <summary>
    /// スキーマ非依存の固定コード（ランタイム）を生成コードへ同梱せず、NuGet パッケージ <c>QuickER.Runtime.*</c> への参照で賄うかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、固定 infra（<c>EntityBase</c>・属性・VO 基底・<c>IRepository</c>・<c>SqlQuery</c>・<c>ISqlExecutor</c>・
    /// 方言 Repository 基底・式木翻訳・実行器・接続ファクトリ等）を出力せず、生成コードは
    /// <see cref="RuntimePackages.Core"/> / <see cref="RuntimePackages.SqlServer"/> / <see cref="RuntimePackages.Sqlite"/> /
    /// <see cref="RuntimePackages.EntityFrameworkCore"/> の型を <c>using</c> で参照する。スキーマ依存物
    /// （Entity / EditModel / Mapper / VO 具象 / I{Entity}Repository / エンティティ別実装 / DI 登録）はそのまま出力する。
    /// </para>
    /// <para>
    /// 分割時（<see cref="SplitFilesByCategory"/>）の共有基盤名前空間 <see cref="RuntimeNamespace"/> は本モードでは無視される
    /// （固定 infra を出力しないため）。必要なパッケージ参照は <see cref="RuntimePackageReferenceGuidance"/> が案内する。
    /// </para>
    /// <para>
    /// <see cref="GenerateEfCoreRepositories"/>・<see cref="GenerateInMemoryRepositories"/>・
    /// <see cref="GenerateSyncSupport"/>・リモート対応のいずれとも併用できる（EF Core 固定 infra は
    /// <c>TContext : DbContext</c> のジェネリック化により具象 <c>QuickErDbContext</c> 非依存で、
    /// <c>QuickErDbContext</c>・Fluent 構成・DI 登録は本モードでも常に生成側に出る）。
    /// </para>
    /// </remarks>
    public bool UseRuntimePackages { get; init; }

    /// <summary>
    /// 生成コード（.g.cs）と一緒に、その図のスキーマに即した API リファレンス Markdown を出力するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、<see cref="OutputFileName"/> のベース名から作った Markdown を追加出力する
    /// （例: <c>EcOrder.g.cs</c> → 英語版 <c>EcOrder.g.md</c>／日本語版 <c>EcOrder.ja.g.md</c>）。
    /// どの言語で出すかは <see cref="ApiDocsLanguage"/> が決める。
    /// 内容は「スキーマ依存部（Entity 一覧・各エンティティのプロパティ／ナビゲーション・Repository 契約）＋その図のエンティティ名で
    /// 具体化した使い方例」で、固定ランタイム API の詳細は <c>docs/code-generation.md</c> へのリンクで済ませる（本文へ複製しない）。
    /// </para>
    /// <para>
    /// <see cref="SplitFilesByCategory"/>（カテゴリ別分割）でも Markdown は言語ごとに 1 ファイルのみで、名前は <c>Entities.g.cs</c> 等の
    /// カテゴリ別固定名と同じ流儀の固定名 <c>ApiDocs.g.md</c> / <c>ApiDocs.ja.g.md</c> になる（分割時は <see cref="OutputFileName"/> が
    /// .cs / .md とも出力名に関与しない）。生成日時など非決定的な要素は一切含めないため、同一入力に対して常にバイト一致する。
    /// 検証エラーで生成ファイルが空になる場合は Markdown も出さない。
    /// </para>
    /// </remarks>
    public bool GenerateApiDocs { get; init; }

    /// <summary>
    /// API リファレンス Markdown を出力する言語（既定 <see cref="CSharp.ApiDocsLanguage.English"/>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 英語版は <c>{ベース名}.g.md</c>、日本語版は <c>{ベース名}.ja.g.md</c>（分割時は固定名 <c>ApiDocs.g.md</c> /
    /// <c>ApiDocs.ja.g.md</c>）。日本語版だけを出すときも名前は <c>.ja.g.md</c> のままで、言語を切り替えても
    /// 各言語のファイル名は変わらない。日本語版の内容・構成は英語版と同一で、見出し・本文・C# 側で組み立てる文言
    /// （ナビゲーション種別・DI 登録説明）だけが日本語になる。
    /// </para>
    /// <para>
    /// <see cref="GenerateApiDocs"/> が <c>false</c> のときは意味を持たない（Markdown を一切出さない）。
    /// 未定義の値は生成時診断エラー。
    /// </para>
    /// </remarks>
    public ApiDocsLanguage ApiDocsLanguage { get; init; } = ApiDocsLanguage.English;

    /// <summary>
    /// API リファレンス Markdown（<c>.g.md</c> / <c>.ja.g.md</c>）の出力先サブフォルダ（出力ディレクトリからの相対パス。既定 null＝直下）。
    /// </summary>
    /// <remarks>
    /// <see cref="GenerateApiDocs"/> が ON のときだけ意味を持つ。複数階層（<c>docs/api</c>）可で、
    /// 絶対パス・ドライブ指定・<c>..</c> は生成時診断エラー（層フォルダと同じ規則＝<see cref="LayerDirectoryValidator"/> を共有）。
    /// 層別出力（<see cref="LayeredOutput"/>）に依らず全出力モードで有効（既定は出力ディレクトリ直下）。
    /// ドキュメントはどの csproj にも属さないため、層フォルダへの自動振り分け対象にはしない＝置き場は本オプションだけが決める。
    /// </remarks>
    public string? ApiDocsSubdirectory { get; init; }

    /// <summary>
    /// API リファレンス Markdown の出力ファイル名（既定 null＝<see cref="OutputFileName"/> ／固定名からの導出）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="GenerateApiDocs"/> が ON のときだけ意味を持つ。空白なら既定の規則で導出する
    /// （非分割＝<see cref="OutputFileName"/> のベース名 + <c>.g.md</c>／分割＝固定名 <c>ApiDocs.g.md</c>）。
    /// 指定した場合は出力モードに依らずその名前が勝ち、日本語版（<see cref="ApiDocsLanguage"/>）は
    /// そのベース名 + <c>.ja.g.md</c> になる。
    /// </para>
    /// <para>
    /// 末尾は <c>.g.md</c> へ正規化する（<c>EcOrder</c> / <c>EcOrder.md</c> / <c>EcOrder.g.cs</c> はいずれも
    /// <c>EcOrder.g.md</c>）。<see cref="GeneratedFileWriter"/> が手書きファイル保護のため <c>.g.md</c> 以外の
    /// 書き出しを拒否するため、拡張子はユーザー入力に委ねない。ディレクトリ要素（<c>/</c> <c>\</c> <c>:</c>）・
    /// ファイル名に使えない文字は生成時診断エラー（置き場は <see cref="ApiDocsSubdirectory"/> だけが決める）。
    /// </para>
    /// </remarks>
    public string? ApiDocsFileName { get; init; }

    /// <summary>
    /// 無制限バイナリ列（<c>varbinary(max)</c> / <c>image</c> / 長さ宣言なし BLOB / <c>bytea</c> 等）を、生成 Entity のプロパティに
    /// マーカー属性 <c>[UnboundedBinaryColumn]</c> で印付けし、QuickER 版 Repository の SELECT / UPDATE 対象から除外するかどうか（既定 false）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>true</c> のとき、無制限バイナリ列の Entity プロパティへ <c>[UnboundedBinaryColumn]</c> を付与する。ランタイム
    /// （<c>EntitySaveMetadata</c>）はこの属性をリフレクションで読み、QuickER 版 Repository の SELECT（列読み出し）・UPDATE
    /// （更新列）から当該列を外す。INSERT / BulkInsert は全列のまま（初回書き込みは通常どおり値を渡せる）。
    /// </para>
    /// <para>
    /// 大きな BLOB を一覧・更新のたびに往復させないための最適化で、除外列の値の更新は生 SQL（<c>ExecuteSqlAsync</c>）で行う。
    /// 除外列に値を設定したまま UPDATE を試みると実行時例外になる（黙ってデータを取りこぼさない）。
    /// EF Core モードの <c>DbSet</c> 経由クエリ / <c>SaveChanges</c> には適用されない（EF Core の列選択は EF Core の責務）。
    /// </para>
    /// </remarks>
    public bool ExcludeUnboundedBinaryColumns { get; init; }
}
