using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json.Nodes;
using QuickER.Cli.Resources;
using QuickER.CodeGen.CSharp;

namespace QuickER.Cli;

/// <summary>
/// generate / scaffold が共有する「設定キー＝kebab-case フラグ」の生成系オプション束。
/// </summary>
/// <remarks>
/// quicker.json / codegen-settings.json の各設定キーに 1:1 対応する CLI フラグを定義し、CLI で指定された
/// （＝<c>null</c> でない）値だけを設定 JSON へ上書きする表駆動の橋渡しを担う。bool フラグは三値
/// （未指定＝設定ファイルの値 / <c>--flag</c>＝true / <c>--flag false</c>＝false）で、
/// <c>Option&lt;bool?&gt;</c> と <see cref="ArgumentArity.ZeroOrOne"/> ＋カスタムパーサで表現する。
/// </remarks>
internal sealed class GenerationOptionSet
{
    /// <summary>文字列フラグ（設定キー名 → Option）。指定時は空白でなければ設定 JSON の該当キーを上書きする</summary>
    private readonly List<(string Key, Option<string?> Option)> _stringFlags = new();

    /// <summary>三値 bool フラグ（設定キー名 → Option）。値ありのとき設定 JSON の該当キーを上書きする</summary>
    private readonly List<(string Key, Option<bool?> Option)> _boolFlags = new();

    /// <summary>QuickER 版 Repository の対象方言（カンマ区切り）。未指定時の単一導出は <see cref="GenerationConfigLoader"/> の後処理が担う</summary>
    public Option<string?> RepositoryDialects { get; } =
        new("--repository-dialects") { Description = Strings.Cli_Opt_RepositoryDialects };

    public GenerationOptionSet()
    {
        // 出力モード
        AddBool(
            "SplitFilesByCategory",
            "--split-files-by-category",
            Strings.Cli_Opt_SplitFilesByCategory
        );
        AddBool("LayeredOutput", "--layered-output", Strings.Cli_Opt_LayeredOutput);

        // 層別出力フォルダ（LayeredOutput のときのみ使用。出力ディレクトリからの相対パス）
        AddString(
            "DomainLayerDirectory",
            "--domain-layer-dir",
            Strings.Cli_Opt_DomainLayerDirectory
        );
        AddString(
            "PresentationLayerDirectory",
            "--presentation-layer-dir",
            Strings.Cli_Opt_PresentationLayerDirectory
        );
        AddString(
            "InfrastructureLayerDirectory",
            "--infrastructure-layer-dir",
            Strings.Cli_Opt_InfrastructureLayerDirectory
        );
        AddString(
            "ServerLayerDirectory",
            "--server-layer-dir",
            Strings.Cli_Opt_ServerLayerDirectory
        );

        // 生成コードの出力先サブフォルダ（層フォルダ／出力ディレクトリの 1 段下。名前空間には影響しない）
        AddString("CodeSubdirectory", "--code-subdir", Strings.Cli_Opt_CodeSubdirectory);

        // 名前空間
        AddString("RootNamespace", "--root-namespace", Strings.Cli_Opt_RootNamespace);
        AddString("RuntimeNamespace", "--runtime-namespace", Strings.Cli_Opt_RuntimeNamespace);
        AddString("EntityNamespace", "--entity-namespace", Strings.Cli_Opt_EntityNamespace);
        AddString(
            "EditModelNamespace",
            "--edit-model-namespace",
            Strings.Cli_Opt_EditModelNamespace
        );
        AddString("MapperNamespace", "--mapper-namespace", Strings.Cli_Opt_MapperNamespace);
        AddString(
            "RepositoryNamespace",
            "--repository-namespace",
            Strings.Cli_Opt_RepositoryNamespace
        );
        AddString(
            "ValueObjectNamespace",
            "--value-object-namespace",
            Strings.Cli_Opt_ValueObjectNamespace
        );

        // 生成対象
        AddBool("GenerateEditModels", "--generate-edit-models", Strings.Cli_Opt_GenerateEditModels);
        AddBool("GenerateMappers", "--generate-mappers", Strings.Cli_Opt_GenerateMappers);

        // 値オブジェクト
        AddBool(
            "GenerateValueObjects",
            "--generate-value-objects",
            Strings.Cli_Opt_GenerateValueObjects
        );
        AddBool(
            "UseGuidKeyForStringPrimaryKey",
            "--use-guid-key-for-string-primary-key",
            Strings.Cli_Opt_UseGuidKeyForStringPrimaryKey
        );

        // DB アクセス
        AddBool(
            "GenerateRepositories",
            "--generate-repositories",
            Strings.Cli_Opt_GenerateRepositories
        );
        AddBool(
            "ExcludeUnboundedBinaryColumns",
            "--exclude-unbounded-binary-columns",
            Strings.Cli_Opt_ExcludeUnboundedBinaryColumns
        );
        AddBool(
            "GenerateEfCoreRepositories",
            "--generate-ef-core-repositories",
            Strings.Cli_Opt_GenerateEfCoreRepositories
        );
        AddBool(
            "GenerateInMemoryRepositories",
            "--generate-in-memory-repositories",
            Strings.Cli_Opt_GenerateInMemoryRepositories
        );
        AddBool(
            "GenerateSyncSupport",
            "--generate-sync-support",
            Strings.Cli_Opt_GenerateSyncSupport
        );

        // リモート対応
        AddBool(
            "GenerateRemoteContracts",
            "--generate-remote-contracts",
            Strings.Cli_Opt_GenerateRemoteContracts
        );
        AddBool(
            "GenerateRemoteServices",
            "--generate-remote-services",
            Strings.Cli_Opt_GenerateRemoteServices
        );
        AddBool("GenerateOpenApi", "--generate-openapi", Strings.Cli_Opt_GenerateOpenApi);

        // ランタイム・ドキュメント
        AddBool("UseRuntimePackages", "--use-runtime-packages", Strings.Cli_Opt_UseRuntimePackages);
        AddBool("GenerateApiDocs", "--generate-api-docs", Strings.Cli_Opt_GenerateApiDocs);
        AddString(
            "ApiDocsLanguage",
            "--api-docs-lang",
            Strings.Cli_Opt_ApiDocsLanguage,
            Enum.GetNames<ApiDocsLanguage>()
        );
        AddString("ApiDocsSubdirectory", "--api-docs-subdir", Strings.Cli_Opt_ApiDocsSubdirectory);
        AddString("ApiDocsFileName", "--api-docs-file", Strings.Cli_Opt_ApiDocsFileName);

        // 属性
        AddBool(
            "IncludeDataAnnotations",
            "--include-data-annotations",
            Strings.Cli_Opt_IncludeDataAnnotations
        );
        AddBool(
            "IncludeJsonIgnoreOnParentNavigation",
            "--include-json-ignore-on-parent-navigation",
            Strings.Cli_Opt_IncludeJsonIgnoreOnParentNavigation
        );

        // 出力先（設定キー OutputPath と同義＝普通の文字列フラグ。CLI はそのファイル名部分のみを出力ファイル名として使う）
        AddString("OutputPath", "--output-path", Strings.Cli_Opt_OutputPath);
    }

    /// <summary>
    /// このオプション束が扱う「設定キー ↔ CLI フラグ」の全対応（文字列 → bool → RepositoryDialects の順）。
    /// </summary>
    /// <remarks>
    /// 表そのものを 1 箇所から見せるための読み出し口（正本はコンストラクタが組み立てる <see cref="_stringFlags"/> /
    /// <see cref="_boolFlags"/> ＋ <see cref="RepositoryDialects"/>）。設定キーを綴り間違えると
    /// <see cref="ApplyOverrides"/> が書いた値をデシリアライズが未知メンバーとして捨て、未知キー警告も
    /// （ユーザーが書いたキーだけを見るため）出ないまま、そのフラグだけが静かに無効化される。
    /// <c>GenerationOptionSetParityTests</c> がここを <c>CodeGenerationOptions</c> と照合してそれを防ぐ。
    /// </remarks>
    public IEnumerable<(string Key, string Flag)> ConfigKeyFlags =>
        _stringFlags
            .Select(entry => (entry.Key, entry.Option.Name))
            .Concat(_boolFlags.Select(entry => (entry.Key, entry.Option.Name)))
            .Append(("RepositoryDialects", RepositoryDialects.Name));

    /// <summary>コマンドへ登録すべき全 Option を列挙する（文字列 → bool → RepositoryDialects の順）</summary>
    public IEnumerable<Option> Options
    {
        get
        {
            foreach (var (_, option) in _stringFlags)
            {
                yield return option;
            }

            foreach (var (_, option) in _boolFlags)
            {
                yield return option;
            }

            yield return RepositoryDialects;
        }
    }

    /// <summary>
    /// CLI で指定された各フラグの値だけを設定 JSON へ上書きする（文字列は空白なら無視・bool は値ありのみ）。
    /// RepositoryDialects の特例は <see cref="GenerationConfigLoader"/> の後処理が扱うためここでは触らない。
    /// </summary>
    public void ApplyOverrides(ParseResult parseResult, JsonObject node)
    {
        foreach (var (key, option) in _stringFlags)
        {
            var value = parseResult.GetValue(option);

            if (!string.IsNullOrWhiteSpace(value))
            {
                GenerationConfigLoader.SetNodeValue(node, key, JsonValue.Create(value));
            }
        }

        foreach (var (key, option) in _boolFlags)
        {
            var value = parseResult.GetValue(option);

            if (value.HasValue)
            {
                GenerationConfigLoader.SetNodeValue(node, key, JsonValue.Create(value.Value));
            }
        }
    }

    /// <summary>文字列フラグを追加する</summary>
    /// <param name="key">上書きする設定キー</param>
    /// <param name="flag">CLI フラグ名</param>
    /// <param name="description">ヘルプに出す説明</param>
    /// <param name="allowedValues">
    /// 取り得る値が決まっているキー（列挙値）の値一覧。指定するとヘルプに候補が出て、それ以外の値は
    /// パース時点でエラーになる（設定 JSON のデシリアライズまで持ち越さない）
    /// </param>
    private void AddString(
        string key,
        string flag,
        string description,
        IReadOnlyList<string>? allowedValues = null
    )
    {
        var option = new Option<string?>(flag) { Description = description };

        if (allowedValues is not null)
        {
            option.AcceptOnlyFromAmong([.. allowedValues]);
        }

        _stringFlags.Add((key, option));
    }

    /// <summary>三値 bool フラグを追加する</summary>
    private void AddBool(string key, string flag, string description) =>
        _boolFlags.Add((key, BuildBoolFlag(flag, description)));

    /// <summary>
    /// 三値 bool フラグ（<c>--flag</c> 単独＝true / <c>--flag false</c>＝false / 未指定＝null）の Option を作る。
    /// </summary>
    private static Option<bool?> BuildBoolFlag(string flag, string description) =>
        new(flag)
        {
            Description = description,
            Arity = ArgumentArity.ZeroOrOne,
            CustomParser = ParseNullableBool,
        };

    /// <summary>
    /// 三値 bool フラグの値を解釈する。値トークンが無ければ true（<c>--flag</c> 単独）、あれば <c>true</c>/<c>false</c> を採る。
    /// フラグ自体が未指定のときはこのパーサは呼ばれず、既定 <c>null</c>（＝設定ファイルの値を使う）になる。
    /// </summary>
    private static bool? ParseNullableBool(ArgumentResult result)
    {
        if (result.Tokens.Count == 0)
        {
            return true;
        }

        var token = result.Tokens[0].Value;

        if (bool.TryParse(token, out var value))
        {
            return value;
        }

        result.AddError(string.Format(Strings.Cli_InvalidBooleanFlag, token));
        return null;
    }
}
