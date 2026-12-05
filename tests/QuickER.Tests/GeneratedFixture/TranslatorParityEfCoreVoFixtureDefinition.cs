using System;
using System.Collections.Generic;
using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Tests.GeneratedTranslatorParityEfCoreVoFixture;

/// <summary>
/// 値オブジェクトのフィクスチャ（<see cref="Tests.GeneratedTranslatorParityVoFixture.TranslatorParityVoFixtureDefinition"/>）と同じ図（probes と probe_notes）を、
/// 値オブジェクトを有効にして<b>SQL Server 方言の EF Core 版 Repository 単独</b>で生成する固定フィクスチャの単一ソース
/// </summary>
/// <remarks>
/// <para>
/// 値の束縛の生成の表の列の側の形 <c>value-object</c> の行と、述語の表の値オブジェクトの列の行（<c>ValueObjectProbePredicate</c>）を EF Core 版で流すために使う。
/// <c>TranslatorParityEfCoreRuntimeTestsBase</c> が値オブジェクトの述語の型（エンティティ・値オブジェクト・その並び）をこの名前空間へ付け替え、
/// SQL Server と SQLite の派生が、述語の表の EF Core のフィクスチャと同じスキーマの probes を値オブジェクトの列として読む
/// （生成の EF Core のコードはプロバイダに依らないので、SQL Server 方言で生成したこのフィクスチャを SQLite でも流す）。
/// </para>
/// <para>
/// 残した表の定義は翻訳器の一致のフィクスチャの図と同じなので、DB の表も同じで、スキーマは述語の表の EF Core のフィクスチャの DDL のまま使える。
/// </para>
/// </remarks>
public static class TranslatorParityEfCoreVoFixtureDefinition
{
    /// <summary>生成フィクスチャの契約 namespace（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedTranslatorParityEfCoreVoFixture";

    /// <summary>コミット済みフィクスチャファイル名</summary>
    public const string OutputFileName = "TranslatorParityEfCoreVoFixture.g.cs";

    /// <summary>
    /// フィクスチャ生成に用いる決定的なオプション。値オブジェクトを有効にした SQL Server 方言の EF Core 版 Repository 単独の最小構成
    /// </summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = false,
            GenerateMappers = false,
            GenerateRepositories = false,
            GenerateValueObjects = true,
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = false,
            SplitFilesByCategory = false,
        };

    /// <summary>値オブジェクトのフィクスチャと同じ図（翻訳器の一致のフィクスチャの probes と probe_notes）を返す</summary>
    public static ErDiagram Build() =>
        Tests.GeneratedTranslatorParityVoFixture.TranslatorParityVoFixtureDefinition.Build();

    /// <summary>値オブジェクトのフィクスチャと同じ型解決（主辞書と方言ごとの辞書）</summary>
    public static (
        IReadOnlyDictionary<Guid, CSharpTypeInfo> Primary,
        IReadOnlyDictionary<string, IReadOnlyDictionary<Guid, CSharpTypeInfo>> ByDialect
    ) ResolveColumnTypes(ErDiagram diagram) =>
        Tests.GeneratedTranslatorParityVoFixture.TranslatorParityVoFixtureDefinition.ResolveColumnTypes(
            diagram
        );
}
