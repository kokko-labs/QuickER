using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Tests.GeneratedTranslatorParityVoFixture;

/// <summary>
/// 翻訳器の一致のフィクスチャ（<see cref="Tests.GeneratedTranslatorParityFixture.TranslatorParityFixtureDefinition"/>）の図の probes と probe_notes を、
/// 値オブジェクトを有効にして（<c>GenerateValueObjects=true</c>）「SQL Server ＋ SQLite のマルチターゲット ＋ インメモリ」で生成するフィクスチャの単一ソース
/// </summary>
/// <remarks>
/// <para>
/// 値の束縛の生成の表の列の側の形 <c>value-object</c>（値オブジェクトの列の比べ方）を流すために使う。残した表は元の図と同じなので DB の表も同じで、
/// QuickER 版の派生は同じ接続に、このフィクスチャのリポジトリをもう 1 つ作るだけで同じシードの行を値オブジェクトの列として読む。
/// </para>
/// <para>
/// EF Core は含めない（マルチターゲットと生成時エラーで排他）。EF Core 版は同じ図を EF Core 単独で生成する
/// <see cref="GeneratedTranslatorParityEfCoreVoFixture.TranslatorParityEfCoreVoFixtureDefinition"/> が持つ。
/// </para>
/// </remarks>
public static class TranslatorParityVoFixtureDefinition
{
    /// <summary>生成フィクスチャの契約 namespace（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedTranslatorParityVoFixture";

    /// <summary>コミット済みフィクスチャファイル名</summary>
    public const string OutputFileName = "TranslatorParityVoFixture.g.cs";

    /// <summary>
    /// フィクスチャ生成に用いる決定的なオプション（値オブジェクトを有効にするほかは翻訳器の一致のフィクスチャと同じ）
    /// </summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = false,
            GenerateMappers = false,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            GenerateEfCoreRepositories = false,
            GenerateInMemoryRepositories = true,
            RepositoryDialects = ["sqlserver", "sqlite"],
            SplitFilesByCategory = false,
        };

    /// <summary>
    /// 翻訳器の一致のフィクスチャの図から、probes と probe_notes（とその間のリレーション）だけを残した図
    /// </summary>
    /// <remarks>
    /// 同じ綴りの列は 1 つの値オブジェクトを共有するので、big_parent.id（bigint）と small_child.id（int）を持つ図のままでは生成が止まる
    /// （src/QuickER.CodeGen.CSharp/CLAUDE.md「FK 列の値オブジェクト型統一」）。残した表の定義は元の図と同じなので、DB の表は翻訳器の一致の
    /// フィクスチャのスキーマのまま使える。
    /// </remarks>
    public static ErDiagram Build()
    {
        var diagram =
            Tests.GeneratedTranslatorParityFixture.TranslatorParityFixtureDefinition.Build();
        string[] kept = ["probes", "probe_notes"];
        var removed = diagram.Entities.Where(entity => !kept.Contains(entity.TableName)).ToList();

        foreach (var entity in removed)
        {
            diagram.Entities.Remove(entity);
        }

        var removedIds = removed.Select(entity => entity.Id).ToHashSet();

        foreach (
            var relationship in diagram
                .Relationships.Where(r =>
                    removedIds.Contains(r.SourceEntityId) || removedIds.Contains(r.TargetEntityId)
                )
                .ToList()
        )
        {
            diagram.Relationships.Remove(relationship);
        }

        return diagram;
    }

    /// <summary>翻訳器の一致のフィクスチャと同じ型解決（主辞書と方言ごとの辞書）</summary>
    public static (
        IReadOnlyDictionary<Guid, CSharpTypeInfo> Primary,
        IReadOnlyDictionary<string, IReadOnlyDictionary<Guid, CSharpTypeInfo>> ByDialect
    ) ResolveColumnTypes(ErDiagram diagram) =>
        Tests.GeneratedTranslatorParityFixture.TranslatorParityFixtureDefinition.ResolveColumnTypes(
            diagram
        );
}
