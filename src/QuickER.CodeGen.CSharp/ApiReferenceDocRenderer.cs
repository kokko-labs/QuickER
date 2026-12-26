using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using QuickER.CodeGen.CSharp.Resources;
using Scriban;
using Scriban.Runtime;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// API リファレンス Markdown を 1 回の描画で使うテンプレートの言語
/// （出力する言語の組み合わせ <see cref="ApiDocsLanguage"/> を、描画単位の 1 言語へ分解したもの）
/// </summary>
internal enum ApiDocRenderLanguage
{
    /// <summary>英語（テンプレートの正本）</summary>
    English,

    /// <summary>日本語（英語テンプレートの対訳）</summary>
    Japanese,
}

/// <summary>
/// 生成モデルとオプションから、その図のスキーマに即した API リファレンス Markdown を描画するレンダラー。
/// 英語テンプレートを正本（既定）とし、言語指定で日本語版も描画できる
/// </summary>
/// <remarks>
/// <para>
/// テンプレート本文は埋め込みリソース（Templates/ApiReferenceDoc.scriban＝英語・ApiReferenceDoc.ja.scriban＝日本語）
/// として保持し、<see cref="ScribanCSharpRenderer"/> と同じ手順（読込 → <see cref="Template.Parse"/> を static キャッシュ →
/// <see cref="ScriptObject"/> で変数供給 → Render）で描画する。C# 側で組み立てる文言（ナビゲーション種別・DI 登録説明）は
/// resx から <b>明示カルチャ</b>で解決する（<see cref="CultureInfo.CurrentUICulture"/> や静的 <c>Strings.Culture</c> には依存しない）。
/// </para>
/// <para>
/// 出力に生成日時・環境依存値などの非決定的要素は一切含めない（同一入力に対して常にバイト一致し、ドリフト検証が成立する）。
/// 改行は <see cref="Environment.NewLine"/> へ正規化する。
/// </para>
/// </remarks>
internal sealed class ApiReferenceDocRenderer
{
    /// <summary>英語（正本）テンプレートのリソース名</summary>
    private const string EnglishResourceName =
        "QuickER.CodeGen.CSharp.Templates.ApiReferenceDoc.scriban";

    /// <summary>日本語（併産）テンプレートのリソース名</summary>
    private const string JapaneseResourceName =
        "QuickER.CodeGen.CSharp.Templates.ApiReferenceDoc.ja.scriban";

    /// <summary>テンプレートは固定なので言語ごとに一度だけ解析してキャッシュする</summary>
    private static readonly Template ParsedEnglishTemplate = ParseTemplate(EnglishResourceName);

    /// <summary>日本語テンプレートも同様に解析してキャッシュする</summary>
    private static readonly Template ParsedJapaneseTemplate = ParseTemplate(JapaneseResourceName);

    /// <summary>指定リソースから Scriban テンプレート本文を読み込み、解析エラーがあれば例外を投げる</summary>
    private static Template ParseTemplate(string resourceName)
    {
        var template = Template.Parse(LoadTemplate(resourceName));

        if (template.HasErrors)
        {
            var message = string.Join(
                Environment.NewLine,
                template.Messages.Select(m => m.ToString())
            );

            throw new InvalidOperationException(
                $"API リファレンステンプレート '{resourceName}' の解析に失敗しました。{Environment.NewLine}{message}"
            );
        }

        return template;
    }

    /// <summary>埋め込みリソースから Scriban テンプレート本文を読み込む</summary>
    private static string LoadTemplate(string resourceName)
    {
        var assembly = typeof(ApiReferenceDocRenderer).Assembly;
        using var stream =
            assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"埋め込みリソース '{resourceName}' が見つかりません。{Environment.NewLine}"
                    + $"アセンブリ '{assembly.GetName().Name}' に対応する .scriban が "
                    + "EmbeddedResource として含まれているか確認してください。"
            );
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 生成モデルとオプションから API リファレンス Markdown 文字列を、指定言語（既定＝英語）で描画する
    /// </summary>
    public string Render(
        CSharpGenerationModel model,
        CodeGenerationOptions options,
        ApiDocRenderLanguage language = ApiDocRenderLanguage.English
    )
    {
        // C# 側で組み立てる文言（ナビゲーション種別・DI 登録説明・パッケージ案内見出し）を解決する明示カルチャ。
        // 英語（正本）は中立リソース＝不変カルチャ、日本語は ja サテライトを使う。CurrentUICulture には依存しない。
        var culture =
            language == ApiDocRenderLanguage.Japanese
                ? CultureInfo.GetCultureInfo("ja")
                : CultureInfo.InvariantCulture;

        var parsedTemplate =
            language == ApiDocRenderLanguage.Japanese
                ? ParsedJapaneseTemplate
                : ParsedEnglishTemplate;

        // 共通契約（Repository 契約・データアクセス API）が生成されるか。QuickER 版 Repository・EF Core・
        // インメモリのいずれかが有効なら契約が出るため、データアクセス節・使い方節を出力する。
        var hasContract =
            options.GenerateRepositories
            || options.GenerateEfCoreRepositories
            || options.GenerateInMemoryRepositories;

        // 契約が出るときだけ、Repository モデルを Entity クラスへ突き合わせる索引を作る（インターフェイス名・主キー型）。
        var repositoryByEntity = model.RepositoryClasses.ToDictionary(
            repository => repository.EntityClassName,
            repository => repository,
            StringComparer.Ordinal
        );

        var entities = model
            .EntityClasses.Select(entity =>
                BuildEntityView(entity, repositoryByEntity, hasContract, culture)
            )
            .ToList();

        var scriptObject = new ScriptObject
        {
            ["namespace_name"] = model.NamespaceName,
            // 生成元の版（.g.cs ヘッダーの版の行と同じ値。言語に依らず同じ英語のメタ行で出す）
            ["generator_version"] = RuntimePackages.ResolveGuidanceVersion(),
            ["entities"] = entities,
            ["has_contract"] = hasContract,
            // 値オブジェクトの生値変換・partial フックの案内を出すか（VO 生成時のみ）。
            ["generate_value_objects"] = options.GenerateValueObjects,
            // EditModel の照会を使わない検査（EditModelCollection<T>.Validate()）の案内を出すか。
            // EditModel を生成すれば図の主キーの形に依らず出る（データアクセス節＝契約の中で読む）。
            ["generate_edit_models"] = options.GenerateEditModels,
            // EditModel が Repository へ問い合わせる検査（ValidateUniquenessAsync・CheckReferencesAsync と
            // コレクションの拡張）の節を出すか。生成側と同じ条件＝EditModel を生成し、Repository を作る表
            // （契約を生成する構成で主キーが 1 列の表）が 1 つ以上ある。
            ["edit_model_checks"] = options.GenerateEditModels && model.RepositoryClasses.Count > 0,
            // 実際の生成モードに追従した DI 登録例（単一方言 / マルチ方言 keyed / EF Core / インメモリ）。
            ["di_registrations"] = hasContract
                ? BuildDiRegistrations(options, culture)
                : new List<object>(),
            // 図の実際の先頭エンティティで具体化した CRUD/クエリ例（契約が出るときのみ）。
            ["example"] = hasContract ? BuildExample(model, repositoryByEntity) : null,
            // パッケージ参照モードのときだけ必要な PackageReference 一覧を載せる（ガイダンスと同一文言）。
            ["package_guidance_lines"] =
                hasContract && options.UseRuntimePackages
                    ? RuntimePackageReferenceGuidance
                        .BuildGuidanceLines(
                            options,
                            RuntimePackages.ResolveGuidanceVersion(),
                            culture
                        )
                        .Select(EscapeCell)
                        .ToList()
                    : new List<string>(),
            // 生成ファイル構成（分割・マルチ方言時に特に有用）。プランと同じ結果を表にする。
            ["generated_files"] = BuildGeneratedFileRows(options),
        };

        var context = new TemplateContext { LoopLimit = 0, LimitToString = 0 };
        context.PushGlobal(scriptObject);

        // ScribanCSharpRenderer に倣い、改行を環境改行へ正規化し末尾を単一改行に揃える。
        // さらに 3 行以上連続する空行（条件ブロックのスキップ由来）を 1 空行へ畳む。
        var rendered =
            parsedTemplate.Render(context).ReplaceLineEndings(Environment.NewLine).TrimEnd()
            + Environment.NewLine;

        return Regex.Replace(
            rendered,
            $"(?:{Regex.Escape(Environment.NewLine)}){{3,}}",
            Environment.NewLine + Environment.NewLine
        );
    }

    /// <summary>1 エンティティ分の表示モデル（プロパティ表・ナビゲーション表・Repository 契約）を組み立てる</summary>
    private static ScriptObject BuildEntityView(
        CSharpClassModel entity,
        IReadOnlyDictionary<string, CSharpRepositoryModel> repositoryByEntity,
        bool hasContract,
        CultureInfo culture
    )
    {
        // ナビゲーション種別（親参照 / 子コレクション）の表示文言を明示カルチャで解決する。
        var parentReferenceLabel = Localize(
            nameof(Strings.ApiDoc_Navigation_ParentReference),
            culture
        );
        var childCollectionLabel = Localize(
            nameof(Strings.ApiDoc_Navigation_ChildCollection),
            culture
        );

        var properties = entity
            .Properties.Select(property => new ScriptObject
            {
                ["name"] = property.PropertyName,
                ["type_name"] = GlobalTypeNames.ForDisplay(property.TypeName),
                ["canonical_type_token"] = EscapeCell(property.CanonicalTypeToken ?? string.Empty),
                ["is_primary_key"] = property.IsPrimaryKey,
                // 非 NULL（参照型なら「必須」の意味）を必須とみなす
                ["is_required"] = !property.IsNullable,
                ["description"] = EscapeCell(property.DescriptionRaw),
            })
            .ToList();

        var navigations = entity
            .Navigations.Select(navigation => new ScriptObject
            {
                ["name"] = navigation.PropertyName,
                // 親参照（FK 先の 1 側）か子コレクション（1 対多の多側）かを言語別文言で示す
                ["kind"] = navigation.IsParentReference
                    ? parentReferenceLabel
                    : childCollectionLabel,
                ["target"] = navigation.TypeName,
                // 種別の注記（グラフ保存の対象外・論理の外部キー）の文面は言語別のテンプレートが持つ
                ["is_excluded_from_graph_save"] = navigation.IsExcludedFromGraphSave,
                ["is_logical"] = navigation.IsLogical,
            })
            .ToList();

        var view = new ScriptObject
        {
            ["class_name"] = entity.ClassName,
            ["table_name"] = EscapeCell(entity.TableNameRaw),
            ["description"] = EscapeCell(entity.DescriptionRaw),
            ["properties"] = properties,
            ["navigations"] = navigations,
        };

        // 契約が出るときは、対応する Repository インターフェイス名・主キー型を載せる（対応がなければ空）
        if (hasContract && repositoryByEntity.TryGetValue(entity.ClassName, out var repository))
        {
            view["repository_interface"] = repository.InterfaceName;
            view["key_type_name"] = GlobalTypeNames.ForDisplay(repository.KeyTypeName);
        }
        else
        {
            view["repository_interface"] = string.Empty;
            view["key_type_name"] = string.Empty;
        }

        return view;
    }

    /// <summary>
    /// 実際の生成モードに追従した DI 登録例（説明＋コード）の一覧を組み立てる
    /// </summary>
    /// <remarks>
    /// 出し分けはテンプレート <c>Templates/CSharpRuntime/*.scriban</c> の DI 登録リージョンと拡張メソッド名を一致させる:
    /// QuickER 版 Repository → エンジン別 <c>AddGeneratedSqlServerRepositories</c> / <c>AddGeneratedSqliteRepositories</c>
    /// （単一方言・マルチ方言とも同名。マルチ方言は keyed 版あり）、EF Core → <c>AddGeneratedEfCoreRepositories</c>、
    /// インメモリ → <c>AddGeneratedInMemoryRepositories</c>。複数モードが同時に有効なら該当ぶんをすべて載せる。
    /// </remarks>
    private static List<ScriptObject> BuildDiRegistrations(
        CodeGenerationOptions options,
        CultureInfo culture
    )
    {
        var registrations = new List<ScriptObject>();

        if (options.GenerateRepositories)
        {
            var dialects = options.ResolveRepositoryDialects();

            // QuickER 版 Repository の DI 登録はエンジン別（AddGenerated{方言}Repositories）で統一。
            // 単一方言でも方言別名を使い、マルチ方言（実効方言 2 つ以上）では keyed 解決の例も添える。
            foreach (var dialect in dialects)
            {
                var suffix = GeneratedFilePlanner.DialectNamespaceSuffix(dialect);
                registrations.Add(
                    Registration(
                        string.Format(
                            culture,
                            Localize(nameof(Strings.ApiDoc_Di_QuickerRepository), culture),
                            suffix
                        ),
                        $"services.AddGenerated{suffix}Repositories(connectionString);"
                    )
                );
            }

            if (dialects.Count >= 2)
            {
                registrations.Add(
                    Registration(
                        Localize(nameof(Strings.ApiDoc_Di_KeyedMultiDialect), culture),
                        string.Join(
                            Environment.NewLine,
                            dialects.Select(dialect =>
                            {
                                var suffix = GeneratedFilePlanner.DialectNamespaceSuffix(dialect);
                                return $"services.AddGenerated{suffix}Repositories(\"{suffix.ToLowerInvariant()}\", connectionString);";
                            })
                        )
                    )
                );
            }
        }

        if (options.GenerateEfCoreRepositories)
        {
            registrations.Add(
                Registration(
                    Localize(nameof(Strings.ApiDoc_Di_EfCore), culture),
                    "services.AddGeneratedEfCoreRepositories(options => options.UseSqlServer(connectionString));"
                )
            );
        }

        if (options.GenerateInMemoryRepositories)
        {
            registrations.Add(
                Registration(
                    Localize(nameof(Strings.ApiDoc_Di_InMemory), culture),
                    "services.AddGeneratedInMemoryRepositories();"
                )
            );
        }

        return registrations;
    }

    /// <summary>
    /// resx リソースを明示カルチャで解決する。<see cref="CultureInfo.CurrentUICulture"/> や静的
    /// <c>Strings.Culture</c> には依存しない（テストの並列実行でフレークさせないため）
    /// </summary>
    private static string Localize(string key, CultureInfo culture) =>
        Strings.ResourceManager.GetString(key, culture)!;

    /// <summary>DI 登録例（説明＋コード）の 1 項目を作る</summary>
    private static ScriptObject Registration(string description, string code) =>
        new() { ["description"] = description, ["code"] = code };

    /// <summary>
    /// Repository を持つ最初のエンティティ（図の並び順）で CRUD/クエリ例を具体化する。Repository を持つエンティティが無い場合は null を返す
    /// （複合主キーなど Repository の無いエンティティで例を作ると、存在しない Repository の呼び出しを示してしまう）
    /// </summary>
    private static ScriptObject? BuildExample(
        CSharpGenerationModel model,
        IReadOnlyDictionary<string, CSharpRepositoryModel> repositoryByEntity
    )
    {
        var firstEntity = model.EntityClasses.FirstOrDefault(entity =>
            repositoryByEntity.ContainsKey(entity.ClassName)
        );

        if (firstEntity is null)
        {
            return null;
        }

        // 例に使う主キー型は Repository の主キー型、並べ替えプロパティは図から取る
        var keyProperty = firstEntity.Properties.FirstOrDefault(property => property.IsPrimaryKey);
        var keyTypeName = GlobalTypeNames.ForDisplay(
            repositoryByEntity[firstEntity.ClassName].KeyTypeName
        );

        // 並べ替えに使う代表プロパティ（主キーがあれば主キー、なければ先頭プロパティ）
        var orderProperty =
            keyProperty?.PropertyName
            ?? firstEntity.Properties.FirstOrDefault()?.PropertyName
            ?? "Id";

        return new ScriptObject
        {
            ["entity_class"] = firstEntity.ClassName,
            ["key_type_name"] = keyTypeName,
            // 実装差し替えを避けるためローカル変数名は Repository インターフェイス由来ではなく汎用の "repository"
            ["repository_field"] = "repository",
            ["order_property"] = orderProperty,
            ["sample_key_literal"] = SampleKeyLiteral(keyTypeName, model.ValueObjectClasses),
        };
    }

    /// <summary>
    /// 主キー型に応じた例示リテラル（`int` → 1、`string` → "..."、`Guid` → Guid.Empty 等）を返す。
    /// 値オブジェクト型のキーは内包型のリテラルを `Create` で包む（素のリテラルではコンパイルできない例になるため）
    /// </summary>
    private static string SampleKeyLiteral(
        string keyTypeName,
        IReadOnlyList<CSharpValueObjectModel> valueObjects
    )
    {
        var normalized = keyTypeName.TrimEnd('?');
        var valueObject = valueObjects.FirstOrDefault(vo => vo.ClassName == normalized);

        if (valueObject is not null)
        {
            return $"{normalized}.Create({ScalarSampleLiteral(valueObject.ValueTypeName)})";
        }

        return ScalarSampleLiteral(normalized);
    }

    /// <summary>スカラー型名に応じた例示リテラルを返す（未知の型は 1）</summary>
    private static string ScalarSampleLiteral(string typeName) =>
        typeName.TrimEnd('?') switch
        {
            "string" => "\"...\"",
            "Guid" => "Guid.Empty",
            "long" => "1L",
            _ => "1",
        };

    /// <summary>生成ファイル構成の表行（ファイル名・名前空間・含むバケット）を組み立てる</summary>
    private static List<ScriptObject> BuildGeneratedFileRows(CodeGenerationOptions options)
    {
        // Plan はプレビューでも呼ばれ例外を投げない（未対応方言は sqlserver 相当へフォールバック）。
        // 同一 OutputFileName のスペックは 1 ファイルへ連結されるため、ファイル名でまとめて重複を除く。
        var rows = new List<ScriptObject>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var spec in GeneratedFilePlanner.Plan(options))
        {
            if (!seen.Add(spec.FileName))
            {
                continue;
            }

            rows.Add(
                new ScriptObject
                {
                    ["file_name"] = spec.FileName,
                    ["namespace_name"] = spec.NamespaceName,
                    ["buckets"] = EscapeCell(
                        string.Join(" / ", spec.Buckets.Select(bucket => bucket.ToString()))
                    ),
                }
            );
        }

        return rows;
    }

    /// <summary>
    /// Markdown 表のセルへ入れる値を安全化する（<c>|</c> をエスケープし、改行を空白へ潰す）
    /// </summary>
    private static string EscapeCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        // 改行を半角空白へ、パイプをエスケープする（表の行・列崩れを防ぐ）。改行として畳む文字は、描画後の
        // ReplaceLineEndings が改行にする集合すべて（CR / LF だけだと NEL・FF・LINE SEPARATOR・PARAGRAPH SEPARATOR が
        // 実改行になり表の行が割れる）
        return CSharpGenerationModelBuilder
            .FoldNewLines(value)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Trim();
    }
}
