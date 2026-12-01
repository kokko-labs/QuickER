namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 生成ファイルの using を「バケット単位」で解決する唯一の正。
/// </summary>
/// <remarks>
/// ファイルの using ＝そのファイルに含まれる全バケットが必要とする外部（System.* / Microsoft.*）using の和集合
/// ＋ バケット依存グラフから導いた他ファイルの名前空間（クロス using）。
/// これによりバケットを含まないファイルへ SqlClient / EntityFrameworkCore / DependencyInjection 等が漏れない。
/// 各バケットの必要 using は <c>Templates/CSharpRuntime/*.scriban</c> の実際の型参照を根拠に確定している
/// （オプションで出力が変わるバケットはその条件も反映する）。生成コードは <c>// &lt;auto-generated /&gt;</c> のため
/// 未使用 using 警告は抑止され、和集合による軽微な過剰付与は無害。削りすぎ（＝コンパイルエラー）だけを避ける方針。
/// </remarks>
internal static class GeneratedFileUsings
{
    /// <summary>
    /// 指定ファイル（名前空間・含有バケット・クロス名前空間）とオプションから、冒頭に出力する using 一覧を解決する。
    /// </summary>
    public static IReadOnlyList<string> Resolve(
        GeneratedFileSpec spec,
        CodeGenerationOptions options
    )
    {
        var external = new HashSet<string>(StringComparer.Ordinal);

        foreach (var bucket in spec.Buckets)
        {
            foreach (var ns in FrameworkUsings(bucket, spec, options))
            {
                external.Add(ns);
            }
        }

        // System を先頭、続いて System.* を序数順、最後に Microsoft.* 等を序数順で安定的に並べる。
        // その後にクロス名前空間 using（プランナが依存グラフから解決済み・昇順）を続ける。
        var ordered = OrderExternalUsings(external);

        ordered.AddRange(spec.CrossNamespaceUsings);

        // 固定 infra 専用ファイル（スキーマ依存物を出さない）は DI 登録拡張（AddGenerated*Repositories・
        // AddSaveHook・AddGeneratedHttpRemoteRepositories）を持たないため、DI の using を落とす。
        // 分割時の Runtime 系ファイルと、パッケージ用ソース（コア・方言エンジン）が同じ規則で共有する
        // ＝コア／方言エンジンパッケージの「Microsoft.Extensions.DependencyInjection 非依存」を保つ。
        // 例外は EfCore バケット: VO 翻訳プラグインの DbContextOptions 拡張が固定 infra として
        // IDbContextOptionsExtension.ApplyServices(IServiceCollection) を実装するため DI 抽象が必須で、
        // かつ EF Core Relational が推移的に連れてくるので依存も増えない。
        // RemoteServer バケットも同じ形の例外: 固定 infra のエンジンがリポジトリ・ILoggerFactory を
        // GetRequiredService / GetService で解決するため DI 抽象が必須で、ASP.NET Core の
        // FrameworkReference（Microsoft.AspNetCore.App）が推移的に連れてくるので依存も増えない。
        if (
            !spec.EmitSchemaDependent
            && !spec.Buckets.Contains(GenerationBucket.EfCore)
            && !spec.Buckets.Contains(GenerationBucket.RemoteServer)
        )
        {
            ordered.RemoveAll(ns =>
                ns.StartsWith("Microsoft.Extensions.DependencyInjection", StringComparison.Ordinal)
            );
        }

        // パッケージ参照モード: 固定 infra（Runtime バケット・契約・方言エンジン・EF Core 部品）を出力しないため、
        // 生成コードは固定名前空間の型を using で参照する。プランナはこのモードで Runtime バケットのファイルを
        // 計画せず、Runtime を指すクロス using も付けない（PackageRuntimeUsings が唯一の供給元）。
        if (options.UseRuntimePackages)
        {
            foreach (var ns in PackageRuntimeUsings(spec, options))
            {
                if (!ordered.Contains(ns, StringComparer.Ordinal))
                {
                    ordered.Add(ns);
                }
            }
        }

        return ordered;
    }

    /// <summary>
    /// 外部（System.* / Microsoft.*）using を安定順（System 最優先 → System.* → 通常）で並べ替える唯一の正。
    /// </summary>
    /// <remarks>
    /// 生成物のバイト一致に直結する並び順規則。単一ファイル解決（<see cref="Resolve"/>）と連結ファイルの
    /// using マージ（<c>CSharpCodeGenerationService.MergeUsings</c>）で同一規則を共有するため 1 箇所へ集約する。
    /// </remarks>
    internal static List<string> OrderExternalUsings(IEnumerable<string> namespaces) =>
        namespaces
            .OrderByDescending(ns => ns == "System")
            .ThenByDescending(ns => ns.StartsWith("System", StringComparison.Ordinal))
            .ThenBy(ns => ns, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// パッケージ参照モードで、指定ファイル（含有バケット・方言・生成対象）が参照すべき固定名前空間
    /// （<see cref="RuntimePackages"/>）の一覧を返す（唯一の正）。
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    ///   <item>共有基盤・方言中立契約（EntityBaseCore・属性・VO 基底 Core・IRepositoryCore・SqlQuery・ISqlExecutor 等）→ <see cref="RuntimePackages.Core"/>。
    ///     いずれかのバケットを含むファイルに常に必要（Entity のみでも EntityBaseCore／属性を参照するため）</item>
    ///   <item>Repository バケットを含みQuickER 版 Repository 実装を出す（<c>GenerateRepositories</c>）ファイル → その方言の
    ///     方言エンジン（<see cref="RuntimePackages.SqlServer"/> / <see cref="RuntimePackages.Sqlite"/>）。
    ///     エンティティ別実装が方言 Repository 基底・接続ファクトリ・実行器を参照する</item>
    ///   <item>EfCore バケットを含むファイル → <see cref="RuntimePackages.EntityFrameworkCore"/>
    ///     （DbContext・EF Core 版実装が EF Core 共通部品を参照する）</item>
    ///   <item>InMemory バケットを含むファイル → <see cref="RuntimePackages.InMemory"/>
    ///     （InMemory{Entity}Repository・シーダー・DI がインメモリ基盤を参照する）</item>
    ///   <item>RemoteServer バケットを含むファイル → <see cref="RuntimePackages.AspNetCore"/>
    ///     （per-entity のエンドポイントがサーバー固定部 <c>RemoteServerEngine</c> ほかを参照する）</item>
    /// </list>
    /// マルチターゲット時は方言実装スペックが各自の方言エンジンだけを参照する（spec.Dialect による）。
    /// </remarks>
    private static IEnumerable<string> PackageRuntimeUsings(
        GeneratedFileSpec spec,
        CodeGenerationOptions options
    )
    {
        if (spec.Buckets.Count == 0)
        {
            yield break;
        }

        // コア（共通基盤＋方言中立契約）はいずれのバケットでも必要。
        yield return RuntimePackages.Core;

        // QuickER 版 Repository 実装を出すファイルは、その方言の方言エンジンパッケージを参照する。
        // 契約のみ（マルチ方言の契約スペック・EF Core 単独出力）は方言エンジンを参照しない（コアの契約で足りる）。
        if (
            spec.Buckets.Contains(GenerationBucket.Repository)
            && options.GenerateRepositories
            && !spec.ContractOnly
        )
        {
            yield return RuntimePackages.ForDialect(spec.Dialect);
        }

        // EF Core 生成物（DbContext・EF Core 版実装）は EF Core 共通部品パッケージを参照する。
        if (spec.Buckets.Contains(GenerationBucket.EfCore))
        {
            yield return RuntimePackages.EntityFrameworkCore;
        }

        // インメモリ生成物（InMemory{Entity}Repository・シーダー・DI）はインメモリ基盤パッケージを参照する。
        if (spec.Buckets.Contains(GenerationBucket.InMemory))
        {
            yield return RuntimePackages.InMemory;
        }

        // サーバー実装（GeneratedRemoteEndpoints の per-entity エンドポイント）は、
        // 固定部（RemoteServerEngine・エラー分類・詳細公開ポリシー）を持つ ASP.NET Core パッケージを参照する。
        if (
            spec.Buckets.Contains(GenerationBucket.RemoteServer)
            || spec.Buckets.Contains(GenerationBucket.OpenApi)
        )
        {
            yield return RuntimePackages.AspNetCore;
        }

        // 同期支援の per-entity 生成物（記述子・直結差分ソース・DI）は、固定エンジン
        // （SyncEngine・SyncTable）を持つ同期パッケージを参照する。
        // サーバー実装ファイルも同期エンドポイントを張るとき同じパッケージを参照する
        // （ISyncServerSource と同期エンベロープ＝エンドポイントは差分ソースの薄い remoting）。
        if (
            spec.Buckets.Contains(GenerationBucket.Sync)
            || (spec.Buckets.Contains(GenerationBucket.RemoteServer) && options.GenerateSyncSupport)
        )
        {
            yield return RuntimePackages.Sync;
        }

        // 同期の登録（AddGeneratedSyncEngine）は SQLite の方言エンジンの固定の型（接続ファクトリ・ローカルの行を
        // 読み書きする口）を名指しするので、同期のスキーマ依存物を出すファイルは SQLite の方言パッケージも参照する
        if (SyncRegistrationNeedsSqliteEngine(spec))
        {
            yield return RuntimePackages.Sqlite;
        }
    }

    /// <summary>
    /// このスペックが同期の登録（<c>AddGeneratedSyncEngine</c>）を出し、SQLite の方言エンジンの固定の型を名指しするか
    /// （同期のスキーマ依存物を出すスペック）
    /// </summary>
    internal static bool SyncRegistrationNeedsSqliteEngine(GeneratedFileSpec spec) =>
        spec.Buckets.Contains(GenerationBucket.Sync) && spec.EmitSchemaDependent;

    /// <summary>このスペックの方言が SQLite かどうか（ADO using の出し分けに使う）</summary>
    private static bool IsSqliteDialect(GeneratedFileSpec spec) =>
        string.Equals(spec.Dialect, "sqlite", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 1 バケットが必要とする外部（System.* / Microsoft.*）using 集合を、テンプレートの型参照を根拠に返す。
    /// </summary>
    /// <remarks>
    /// System / System.Collections.Generic / System.Linq は共有フレームワークに常時含まれ生成コードのほぼ全構成で使うため、
    /// 該当バケットへ広めに付与する（既存方針を踏襲）。オプションで出力が変わる箇所（VO 有無・DataAnnotations・
    /// QuickER 版 Repository 実装の有無）はその条件を反映する。マルチ方言時は ADO using をスペックの方言に応じて、
    /// かつ方言実装スペック（<see cref="GeneratedFileSpec.ContractOnly"/> でない）にのみ付与する。
    /// </remarks>
    private static IEnumerable<string> FrameworkUsings(
        GenerationBucket bucket,
        GeneratedFileSpec spec,
        CodeGenerationOptions options
    )
    {
        switch (bucket)
        {
            // Runtime（共有基盤）: 属性・EntityBaseCore・EditModelBaseCore・VO 基底 Core・RowState・各種 JSON コンバータ。
            //   EntityBaseCore: 値比較 StructuralComparisons（System.Collections）、値プロパティのキャッシュ
            //     （System.Collections.Concurrent / System.Reflection）、ToJson/Clone（System.Text.Json(.Serialization)）
            //   EditModelBaseCore: INotifyPropertyChanged/INotifyDataErrorInfo（System.ComponentModel）、
            //     EditModelCollection の ObservableCollection（System.Collections.ObjectModel）、GetErrors（System.Collections）
            //   SqlColumnType 属性: SqlDbType（System.Data）
            //   EntityBaseCore の列判定は [Column]（DataAnnotations.Schema）を許可リストとして読むため、
            //     DataAnnotations の出し分けに依らず .Schema を常時要求する
            case GenerationBucket.Runtime:
                yield return "System";
                yield return "System.Collections";
                yield return "System.Collections.Concurrent";
                yield return "System.Collections.Generic";
                yield return "System.Collections.ObjectModel";
                yield return "System.ComponentModel";
                yield return "System.ComponentModel.DataAnnotations.Schema";
                yield return "System.Data";
                yield return "System.Linq";
                yield return "System.Reflection";
                yield return "System.Text.Json";
                yield return "System.Text.Json.Serialization";

                // 無制限バイナリ除外の共有ヘルパー（UnboundedBinaryColumns.ResolveWriteLength）は Stream を引数に取る
                if (options.ExcludeUnboundedBinaryColumns)
                {
                    yield return "System.IO";
                }

                // 生値変換 RawValueConverter（CultureInfo / NumberStyles）は、リポジトリ契約が無く値オブジェクト
                // だけを出す構成でも ValueObjectBaseCore.TryCreateFrom の依存として Runtime 側へ出る。
                // EditModel の固定 infra（EditModelInputFormat＝秒未満を持つ日時の表示書式）も CultureInfo を使う
                if (options.GenerateValueObjects || options.GenerateEditModels)
                {
                    yield return "System.Globalization";
                }

                // 定義済みインスタンスのレジストリ（DeclaredInstanceRegistry）は [Display(Name = ...)] を読む
                if (options.GenerateValueObjects)
                {
                    yield return "System.ComponentModel.DataAnnotations";
                }

                break;

            // 値オブジェクト（共通ルート・値の形ごとの基底・具象）: 外部型は BCL の基本のみ
            //   （比較・バイナリ等値の本体は Runtime の共有ヘルパーが持ち、こちらは 1 行転送）
            case GenerationBucket.ValueObject:
                yield return "System";
                yield return "System.Collections.Generic";
                break;

            // Entity: [Column]（DataAnnotations.Schema）は永続化の構造マッピングとして常時出力するため無条件。
            //   [Table] も .Schema だが IncludeDataAnnotations 側にあり、[Key]/[Required]/[MaxLength]（DataAnnotations）と
            //   ともに文書・検証系として出し分ける。
            //   [SqlColumnType] の SqlDbType（System.Data）、親参照ナビの [JsonIgnore]（System.Text.Json.Serialization）、
            //   ICollection<T>（System.Collections.Generic）
            case GenerationBucket.Entity:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.ComponentModel.DataAnnotations.Schema";
                yield return "System.Data";
                yield return "System.Text.Json.Serialization";

                if (options.IncludeDataAnnotations)
                {
                    yield return "System.ComponentModel.DataAnnotations";
                }

                break;

            // EditModel: 生成コードは Runtime の EditModelBaseCore / EditModelCollection を使うだけで、
            //   自ファイルの外部参照は BCL の基本のみ（コレクション型は Runtime 側の名前空間で解決）。
            //   Repository 契約があるときだけ DB 照合糖衣（ValidateUniqueAsync）が非同期メソッドになるため、
            //   CancellationToken / Task の名前空間を追加する
            case GenerationBucket.EditModel:
                yield return "System";
                yield return "System.Collections.Generic";

                if (options.GeneratesRepositoryContract)
                {
                    yield return "System.Threading";
                    yield return "System.Threading.Tasks";
                }

                break;

            // Mapper: Entity↔EditModel 変換で LINQ（Select 等・System.Linq）とジェネリックコレクションを使う
            case GenerationBucket.Mapper:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Linq";
                break;

            // Repository バケット: 共通契約（インターフェイス・SqlQuery・メタデータ・グラフセーバ・RawSqlMapper 等）は
            //   常に出力され、QuickER の SQL Server 実装は options.GenerateRepositories のときのみ加わる。
            //   契約側で使う外部型:
            //     LINQ 式ツリー（System.Linq.Expressions）、リフレクション（System.Reflection）、
            //     ConcurrentDictionary（System.Collections.Concurrent）、CultureInfo（System.Globalization）、
            //     非同期（System.Threading / System.Threading.Tasks）、RawSqlMapper の DbDataReader/DbCommand（System.Data.Common）、
            //     属性参照（DataAnnotations(.Schema)）。契約のみ（EF Core 単独）では SqlClient / DI は不要。
            case GenerationBucket.Repository:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Collections.Concurrent";
                yield return "System.Data.Common";
                yield return "System.Globalization";
                yield return "System.Linq";
                yield return "System.Linq.Expressions";
                yield return "System.Reflection";
                // RawSqlMapper のコレクションパラメータ展開（IN 用の @名 書き換え）で Regex を使う
                yield return "System.Text.RegularExpressions";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";

                // Save フックの ISaveHookContext（WriteBinaryColumnAsync の Stream 引数・ファイル糖衣 DIM の File）は
                // 契約に常に含まれるため System.IO を常時要求する（無制限バイナリの Stream アクセサ・エンジンも同じ System.IO）
                yield return "System.IO";

                // Save フックの明示登録 DI 拡張（AddSaveHook）は契約と同じ「1 回だけ出力される」条件（scriban の
                // render_contract＝契約を描画するスペック）で出るため、契約を描画するファイルは方言実装を持たなくても
                // DI の using を要する（マルチ方言の契約専用ファイル・EF Core 単独出力の分割ファイルが該当）。
                // 契約が出るのは Repository / EF Core のいずれかを生成するときだけなので、DI パッケージは常に利用可能
                if (spec.ContractOnly || !spec.MultiDialect)
                {
                    yield return "Microsoft.Extensions.DependencyInjection";
                }

                // 射影セレクタの compile-once キャッシュ（QuerySelectorCache）が ConditionalWeakTable を使う。
                // 宣言は契約かつ固定 infra を出すスペックだけが持つ（テンプレートの render_contract && emit_shared_infra と同条件）
                if ((spec.ContractOnly || !spec.MultiDialect) && spec.EmitSharedInfra)
                {
                    yield return "System.Runtime.CompilerServices";
                }

                // EntitySaveMetadata の列判定は [Column]（DataAnnotations.Schema）を許可リストとして読むため常時要求する
                yield return "System.ComponentModel.DataAnnotations.Schema";

                if (options.IncludeDataAnnotations)
                {
                    yield return "System.ComponentModel.DataAnnotations";
                }

                // QuickER 版 Repository 実装（SqlExecutor / 方言別 Repository 基底 / 接続ファクトリ / AddGenerated{方言}Repositories）:
                //   ADO 型（方言依存: SQL Server=Microsoft.Data.SqlClient / SQLite=Microsoft.Data.Sqlite）、
                //   DI 登録（Microsoft.Extensions.DependencyInjection）、さらに実装が使う
                //   IStructuralEquatable（System.Collections）・DataTable 相当（System.Data）。
                //   JSON（System.Text.Json / System.Text.Json.Serialization.Metadata）は FOR JSON 復元を使う
                //   SQL Server 方言のみで必要（SQLite はプレーン SELECT＋DataReader 実体化のため不要）。
                // 契約のみのスペック（マルチ方言の契約ファイル・EF Core 単独出力）は ADO / DI を出さない。
                // 方言実装スペック（!ContractOnly）だけがその方言の ADO を出す（依存排他ガードの一般化）。
                // パッケージ参照モードでは方言 Repository 基底・実行器・接続ファクトリ（ADO を使う固定 infra）は
                // 方言エンジンパッケージが持つため、生成側の ADO / JSON 直接依存は不要。DI 登録拡張だけが残るため
                // Microsoft.Extensions.DependencyInjection のみを付ける（SqlClient / Sqlite / System.Text.Json は落とす）。
                if (options.GenerateRepositories && !spec.ContractOnly)
                {
                    yield return "Microsoft.Extensions.DependencyInjection";
                    // AddGenerated*Repositories の Save フックレジストリ既定登録（TryAddScoped）が Extensions 名前空間を使う
                    yield return "Microsoft.Extensions.DependencyInjection.Extensions";

                    if (!options.UseRuntimePackages)
                    {
                        yield return "System.Collections";
                        yield return "System.Data";

                        if (IsSqliteDialect(spec))
                        {
                            yield return "Microsoft.Data.Sqlite";
                        }
                        else
                        {
                            yield return "System.Text.Json";
                            yield return "System.Text.Json.Serialization.Metadata";
                            yield return "Microsoft.Data.SqlClient";
                        }
                    }
                }

                // リモートサービス（クライアント側の固定 infra）: RemoteJson・RemoteRepositoryException・
                // HttpRemoteRepositoryCore 基底は「契約を出すスペックのうち固定 infra も出すもの」にのみ出力される
                // （非分割の本体スペック・分割の Runtime.g.cs・パッケージソースのコア）。per-entity クライアント・
                // AddGeneratedHttpRemoteRepositories は Http バケットへ分離済みで、その using は Http ケースが持つ
                // （分割の契約ファイル Repositories.g.cs は EmitSharedInfra=false のためここでは何も足さない＝
                //   HTTP 系 using が契約だけのファイルへ漏れない）。
                // HttpClient / PostAsJsonAsync（System.Net.Http(.Json)）・JSON 設定（System.Text.Json(.Serialization)）・
                // DI 登録拡張（Microsoft.Extensions.DependencyInjection）を使う（すべて BCL＋共有フレームワーク）。
                if (
                    options.GenerateRemoteServices
                    && (spec.ContractOnly || !spec.MultiDialect)
                    && spec.EmitSharedInfra
                )
                {
                    yield return "System.Net.Http";
                    yield return "System.Net.Http.Json";
                    yield return "System.Text.Json";
                    yield return "System.Text.Json.Serialization";
                    yield return "Microsoft.Extensions.DependencyInjection";

                    // 無制限バイナリ列のストリーミング転送（クライアントの GET/PUT/DELETE）は
                    // ステータス判定（HttpStatusCode＝System.Net）と octet-stream の Content-Type
                    // （MediaTypeHeaderValue＝System.Net.Http.Headers）を使う。System.IO は除外時に上で付与済み
                    if (options.ExcludeUnboundedBinaryColumns)
                    {
                        yield return "System.Net";
                        yield return "System.Net.Http.Headers";
                    }
                }

                break;

            // EfCore: DbContext / DbSet / ModelBuilder（Microsoft.EntityFrameworkCore）、AddGeneratedEfCoreRepositories の
            //   DI（Microsoft.Extensions.DependencyInjection(.Extensions)）、ADO 実行器の DbDataReader/DbCommand（System.Data.Common）、
            //   リフレクション・LINQ 式・非同期。VO の文字列メソッド翻訳プラグイン（IMethodCallTranslatorPlugin 等）で
            //   EF Core の Query / Storage / Infrastructure / Diagnostics 名前空間も使うため、EfCore バケットには EF Core 系一式を付与する。
            //   さらに自ファイルへ EntitySaveMetadata / SaveHookSession / EntityGraphSaver（バックエンド共通のメタデータ）を
            //   出力するため（InMemory バケットと同じ流儀。ランタイムパッケージの EF Core パッケージと同じ帰属）、
            //   ConcurrentDictionary（System.Collections.Concurrent）・書式変換（System.Globalization）・
            //   パラメータ展開の Regex（System.Text.RegularExpressions）・属性参照（DataAnnotations(.Schema)）も要する
            case GenerationBucket.EfCore:
                yield return "System";
                yield return "System.Collections.Concurrent";
                yield return "System.Collections.Generic";
                yield return "System.Data.Common";
                yield return "System.Globalization";
                yield return "System.Linq";
                yield return "System.Linq.Expressions";
                yield return "System.Reflection";
                yield return "System.Text.RegularExpressions";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";

                // Save フックの EF Core context（EfCoreSaveHookContext.WriteBinaryColumnAsync）と EF Core 版 Stream アクセサの
                // Stream 引数型は常に System.IO を要求する（契約 ISaveHookContext が常に Stream を含むため、分割 EF Core ファイルでも必須）
                yield return "System.IO";
                yield return "Microsoft.EntityFrameworkCore";
                // Save フックの EF Core 経路（カスケードの閉包の EntityEntry の保持・State の落とし込み）で使う
                yield return "Microsoft.EntityFrameworkCore.ChangeTracking";
                yield return "Microsoft.EntityFrameworkCore.Diagnostics";
                yield return "Microsoft.EntityFrameworkCore.Infrastructure";
                yield return "Microsoft.EntityFrameworkCore.Query";
                yield return "Microsoft.EntityFrameworkCore.Query.SqlExpressions";
                yield return "Microsoft.EntityFrameworkCore.Storage";
                yield return "Microsoft.Extensions.DependencyInjection";
                yield return "Microsoft.Extensions.DependencyInjection.Extensions";

                // EntitySaveMetadata の列判定は [Column]（DataAnnotations.Schema）を許可リストとして読むため常時要求する
                yield return "System.ComponentModel.DataAnnotations.Schema";

                if (options.IncludeDataAnnotations)
                {
                    yield return "System.ComponentModel.DataAnnotations";
                }

                break;

            // InMemory: DB 非依存のインメモリ Repository 群（InMemoryDataStore・InMemory{Entity}Repository・シーダー・
            //   AddGeneratedInMemoryRepositories）。自ファイルへ EntitySaveMetadata / SaveHookSession / EntityGraphSaver を
            //   （in_memory ガードで）出力するため、契約バケットと同水準の共有 infra 用 using を要する。ADO・EF Core・
            //   リモート依存は一切出さない（方言非依存）。中立契約（IRepositoryCore・SqlQuery・CascadeNavigation・
            //   ISaveHookContext）は Repository 契約 namespace のクロス using で解決する。
            case GenerationBucket.InMemory:
                yield return "System";
                yield return "System.Collections";
                yield return "System.Collections.Concurrent";
                yield return "System.Collections.Generic";
                yield return "System.Data.Common";
                yield return "System.Globalization";
                yield return "System.IO";
                yield return "System.Linq";
                yield return "System.Linq.Expressions";
                yield return "System.Reflection";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";
                yield return "Microsoft.Extensions.DependencyInjection";
                // AddGeneratedInMemoryRepositories の Save フックレジストリ既定登録（TryAddScoped）が Extensions 名前空間を使う
                yield return "Microsoft.Extensions.DependencyInjection.Extensions";

                // EntitySaveMetadata の列判定は [Column]（DataAnnotations.Schema）を許可リストとして読むため常時要求する
                yield return "System.ComponentModel.DataAnnotations.Schema";

                if (options.IncludeDataAnnotations)
                {
                    yield return "System.ComponentModel.DataAnnotations";
                }

                break;

            // Http: リモート面の HTTP クライアント（Http{Entity}RemoteRepository・AddGeneratedHttpRemoteRepositories・
            //   OwnedHttpClient）。HttpClient / SocketsHttpHandler（System.Net.Http）・PostAsJsonAsync（System.Net.Http.Json）・
            //   JSON 設定（System.Text.Json(.Serialization)）・DI 登録（Microsoft.Extensions.DependencyInjection）・
            //   Task / CancellationToken・Timeout.InfiniteTimeSpan（System.Threading(.Tasks)）を使う（すべて BCL＋共有フレームワーク）。
            //   固定 infra（HttpRemoteRepositoryCore 基底・RemoteJson）は Runtime コア側＝クロス using / Core パッケージで解決する。
            case GenerationBucket.Http:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Net.Http";
                yield return "System.Net.Http.Json";
                yield return "System.Text.Json";
                yield return "System.Text.Json.Serialization";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";
                yield return "Microsoft.Extensions.DependencyInjection";

                // 無制限バイナリ列のストリーミング転送（クライアントの GET/PUT/DELETE）は Stream（System.IO）・
                // ステータス判定（HttpStatusCode＝System.Net）・octet-stream の Content-Type
                // （MediaTypeHeaderValue＝System.Net.Http.Headers）を使う
                if (options.ExcludeUnboundedBinaryColumns)
                {
                    yield return "System.IO";
                    yield return "System.Net";
                    yield return "System.Net.Http.Headers";
                }

                break;

            // RemoteServer: ASP.NET Core Minimal API のエンドポイントマッピング。
            //   MapGroup/MapPost（Microsoft.AspNetCore.Builder / Routing）、HttpContext・ReadFromJsonAsync・
            //   WriteAsJsonAsync（Microsoft.AspNetCore.Http）、リポジトリ解決（Microsoft.Extensions.DependencyInjection）、
            //   500 応答時のサーバー側ログ（ILoggerFactory／LogError＝Microsoft.Extensions.Logging・共有フレームワーク内）、
            //   ハンドラの Func<Task<object?>>（System）・非同期（System.Threading.Tasks）。
            //   このバケットのファイルは FrameworkReference（Microsoft.AspNetCore.App）を持つプロジェクトに置く前提。
            case GenerationBucket.RemoteServer:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Threading.Tasks";
                yield return "Microsoft.AspNetCore.Builder";
                yield return "Microsoft.AspNetCore.Http";
                yield return "Microsoft.AspNetCore.Routing";
                yield return "Microsoft.Extensions.DependencyInjection";
                yield return "Microsoft.Extensions.Logging";

                // 固定 infra（RemoteServerEngine）を持つファイル: 保存した行の列の値の収集（JsonElement＝System.Text.Json）
                if (spec.EmitSharedInfra && !options.ExcludeUnboundedBinaryColumns)
                {
                    yield return "System.Text.Json";
                }

                // 無制限バイナリ列のバイナリエンドポイント: 応答遅延ストリーム（Stream＝System.IO）・
                // キー復元（JsonSerializer＝System.Text.Json）・CancellationToken（System.Threading）・
                // サイズ制限解除メタデータ（IRequestSizeLimitMetadata＝Microsoft.AspNetCore.Http.Metadata）・
                // 宣言長の上限照合（IHttpMaxRequestBodySizeFeature＝Microsoft.AspNetCore.Http.Features）を使う
                if (options.ExcludeUnboundedBinaryColumns)
                {
                    yield return "System.IO";
                    yield return "System.Text.Json";
                    yield return "System.Threading";
                    yield return "Microsoft.AspNetCore.Http.Features";
                    yield return "Microsoft.AspNetCore.Http.Metadata";
                }
                break;

            // OpenApi: 説明書の変換（AddGeneratedRemoteOpenApi）。OpenApiOptions と変換器の文脈（Microsoft.AspNetCore.OpenApi）・
            //   説明書の型（Microsoft.OpenApi）・列挙の名前（JsonNode＝System.Text.Json.Nodes）・型の情報
            //   （JsonTypeInfo＝System.Text.Json.Serialization.Metadata・JsonSerializerOptions＝System.Text.Json）・
            //   CLR 名（MemberInfo＝System.Reflection）・表（System.Collections.Generic）・LINQ・非同期を使う。
            //   このバケットのファイルは Microsoft.AspNetCore.OpenApi を参照するサーバーのプロジェクトに置く前提。
            case GenerationBucket.OpenApi:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Globalization";
                yield return "System.Linq";
                yield return "System.Reflection";
                yield return "System.Text.Json";
                yield return "System.Text.Json.Nodes";
                yield return "System.Text.Json.Serialization.Metadata";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";
                yield return "Microsoft.AspNetCore.OpenApi";
                yield return "Microsoft.OpenApi";
                break;

            // Sync: 双方向同期の固定エンジンと per-entity の記述子・直結差分ソース・DI 登録。
            //   固定エンジン: AsyncLocal（System.Threading）・非同期（System.Threading.Tasks）・
            //     集合演算とグルーピング（System.Linq / System.Collections.Generic）・
            //     主キーの往復書式（System / System.Globalization）・
            //     洗い替えの所要時間計測（Stopwatch＝System.Diagnostics）。
            //   per-entity: DI 登録拡張（Microsoft.Extensions.DependencyInjection）＝キー付き解決とデコレーション。
            //   同期のコード（固定エンジンも per-entity も）は ADO のドライバ・EF Core・ASP.NET Core に依存しない
            //   （中立契約 ISqlExecutor / IRepositoryCore と、固定エンジンの変更の記録が使う BCL の System.Data.Common だけを使う）。
            //   リモートサービス併用時: HTTP 差分ソース（HttpSyncServerSource 基底・per-entity クライアント・
            //     ベースアドレス版 DI の HttpClient / SocketsHttpHandler）が System.Net.Http を使う。
            case GenerationBucket.Sync:
                yield return "System";
                yield return "System.Collections.Generic";
                yield return "System.Diagnostics";
                yield return "System.Globalization";
                // 除外列（無制限バイナリ列）のコピー（Stream・一時ファイル）は固定エンジンが常に持つため、
                // 除外オプションの有無に依らず System.IO を要求する（Repository バケットと同じ扱い）
                yield return "System.IO";
                yield return "System.Linq";
                yield return "System.Threading";
                yield return "System.Threading.Tasks";

                // 固定エンジンの変更の記録（SyncLocalTracking）は、状態の表とトリガーを ADO の抽象
                // （DbConnection / DbCommand / DbException＝System.Data.Common）で張る。固定 infra を描画するファイルだけが持つ
                // （テンプレートの emit_shared_infra と同条件＝パッケージ参照モードでは描画しない）
                if (spec.EmitSharedInfra && !options.UseRuntimePackages)
                {
                    yield return "System.Data.Common";
                }

                if (options.GenerateRemoteServices)
                {
                    yield return "System.Net.Http";
                }

                if (spec.EmitSchemaDependent)
                {
                    yield return "Microsoft.Extensions.DependencyInjection";
                }

                break;
        }
    }
}
