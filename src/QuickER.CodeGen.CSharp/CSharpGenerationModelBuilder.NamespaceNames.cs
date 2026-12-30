using System.Text.RegularExpressions;
using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.CodeGen.CSharp;

/// <summary>図から決まる型の名前と、生成コードの名前空間のぶつかりの検証</summary>
/// <remarks>
/// <para>
/// 名前空間の語が図から決まる型と同じ名前だと、2 つの形でコンパイルできない。型を宣言する名前空間の中に同じ名前の名前空間がある形
/// （CS0101。同じ名前を 2 度宣言することになる）と、型を書くファイルから外側へ探したときに、型より先に同じ名前の名前空間に当たる形
/// （CS0118）。どちらも出力の分け方と利用者が決めた名前空間で変わるので、出力の計画（<see cref="GeneratedFilePlanner.Plan"/>）と、
/// 組み終えた生成モデルの型を照らして決める。
/// </para>
/// <para>
/// 名前空間が 1 つの出力では、型がいつも先に見つかるので、どちらも起きない。射影の結果型は、書く側で修飾すれば CS0118 の形を避けられる
/// （<see cref="ImportedTypeNames"/>）ので、修飾しても避けられない CS0101 の形だけを断る。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>図から決まる型 1 つと、それを宣言するバケット・単純名で書くバケット</summary>
    /// <param name="Name">型の名前</param>
    /// <param name="Origin">出どころ（診断の文面）</param>
    /// <param name="DeclaredIn">宣言するバケット</param>
    /// <param name="IsImplementation">宣言するのが契約のファイルでなく、方言ごとの実装のファイルか</param>
    /// <param name="WrittenIn">宣言する所のほかに、単純名で書くバケット（<see cref="GenerationBucket.Repository"/> は契約と実装の両方）</param>
    private sealed record NamespacedType(
        string Name,
        string Origin,
        GenerationBucket DeclaredIn,
        bool IsImplementation,
        params GenerationBucket[] WrittenIn
    )
    {
        /// <summary>実装のファイルには書かず、Repository の契約のファイルにだけ単純名で書くか</summary>
        public bool IsWrittenInContract { get; init; }
    }

    /// <summary>図から決まる型の名前が、生成コードの名前空間の語とぶつからないことを検証する</summary>
    /// <param name="model">組み終えた生成モデル</param>
    /// <param name="options">生成オプション</param>
    /// <param name="diagnostics">診断の追加先</param>
    private void ValidateTypeNamesAgainstNamespaces(
        CSharpGenerationModel model,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var specs = GeneratedFilePlanner.Plan(options);
        var namespaces = specs.Select(spec => spec.NamespaceName).Distinct().ToList();

        if (namespaces.Count == 1)
        {
            return;
        }

        var schemaSpecs = specs.Where(spec => spec.EmitSchemaDependent).ToList();

        foreach (var type in NamespacedTypes(model, options))
        {
            var declaring = schemaSpecs
                .Where(spec =>
                    spec.Buckets.Contains(type.DeclaredIn)
                    && (!type.IsImplementation || !spec.ContractOnly)
                )
                .Select(spec => spec.NamespaceName)
                .ToList();

            // 契約と実装は同じバケットの別のスペックで、契約の側が先に並ぶ
            if (!type.IsImplementation)
            {
                declaring = declaring.Take(1).ToList();
            }

            var collision =
                declaring
                    .Select(name => NamespaceLookup.FindNamed($"{name}.{type.Name}", namespaces))
                    .FirstOrDefault(found => found is not null)
                ?? schemaSpecs
                    .Where(spec =>
                        type.WrittenIn.Any(spec.Buckets.Contains)
                        || (
                            type.IsWrittenInContract
                            && spec.Buckets.Contains(GenerationBucket.Repository)
                            && (spec.ContractOnly || !spec.MultiDialect)
                        )
                    )
                    .Select(spec =>
                        NamespaceLookup
                            .Find(spec.NamespaceName, declaring, type.Name, namespaces)
                            .HiddenBy
                    )
                    .FirstOrDefault(found => found is not null);

            if (collision is not null)
            {
                diagnostics.Add(
                    GenerationDiagnostic.Error(
                        string.Format(
                            Strings.CodeGen_Error_GeneratedTypeNameIsNamespace,
                            type.Origin,
                            type.Name,
                            collision
                        )
                    )
                );
            }
        }
    }

    /// <summary>出力に出る、図から決まる型の全部</summary>
    private IEnumerable<NamespacedType> NamespacedTypes(
        CSharpGenerationModel model,
        CodeGenerationOptions options
    )
    {
        var repositories = model.RepositoryClasses.ToDictionary(
            repository => repository.EntityClassName,
            StringComparer.Ordinal
        );
        var synced = model
            .SyncTables.Select(table => table.EntityClassName)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var entity in model.EntityClasses)
        {
            var origin = string.Format(Strings.CodeGen_Origin_Table, entity.TableNameRaw);
            var repository = repositories.GetValueOrDefault(entity.ClassName);

            yield return new(
                entity.ClassName,
                origin,
                GenerationBucket.Entity,
                false,
                [
                    GenerationBucket.Mapper,
                    GenerationBucket.EfCore,
                    .. repository is null
                        ? Array.Empty<GenerationBucket>()
                        :
                        [
                            GenerationBucket.EditModel,
                            GenerationBucket.Repository,
                            GenerationBucket.InMemory,
                            GenerationBucket.Http,
                            GenerationBucket.RemoteServer,
                        ],
                    .. synced.Contains(entity.ClassName)
                        ? [GenerationBucket.Sync]
                        : Array.Empty<GenerationBucket>(),
                ]
            );

            if (entity.ColumnsInterfaceName.Length > 0)
            {
                yield return new(
                    entity.ColumnsInterfaceName,
                    origin,
                    GenerationBucket.Entity,
                    false,
                    GenerationBucket.EditModel
                );
            }

            if (repository is null)
            {
                continue;
            }

            // EditModel が受ける契約面は、リモート面を生成するときはリモート面
            yield return new(
                repository.InterfaceName,
                origin,
                GenerationBucket.Repository,
                false,
                [
                    GenerationBucket.Repository,
                    GenerationBucket.EfCore,
                    GenerationBucket.InMemory,
                    GenerationBucket.Sync,
                    .. options.GeneratesRemoteContracts
                        ? Array.Empty<GenerationBucket>()
                        : [GenerationBucket.EditModel],
                ]
            );

            if (options.GeneratesRemoteContracts)
            {
                yield return new(
                    repository.RemoteInterfaceName,
                    origin,
                    GenerationBucket.Repository,
                    false,
                    GenerationBucket.EditModel,
                    GenerationBucket.Http,
                    GenerationBucket.RemoteServer
                );
            }

            if (options.GenerateRepositories)
            {
                yield return new(repository.ClassName, origin, GenerationBucket.Repository, true);
            }

            // 一意制約の重複チェックと参照チェックの記述子は、契約のファイルが宣言し、各実装が読む
            foreach (
                var (suffix, block) in new[]
                {
                    ("UniquenessConstraints", repository.UniquenessConstraintsClassBlock),
                    ("ReferenceChecks", repository.ReferenceChecksClassBlock),
                }
            )
            {
                if (block.Length > 0)
                {
                    yield return new(
                        ToRepositoryName(entity.ClassName) + suffix,
                        origin,
                        GenerationBucket.Repository,
                        false,
                        GenerationBucket.Repository,
                        GenerationBucket.EfCore,
                        GenerationBucket.InMemory
                    );
                }
            }

            if (repository.BinaryStreamFileExtensionsBlock.Length > 0)
            {
                yield return new(
                    $"{repository.ClassName}BinaryStreamExtensions",
                    origin,
                    GenerationBucket.Repository,
                    false
                );
            }

            yield return new(
                repository.RemoteClientClassName,
                origin,
                GenerationBucket.Http,
                false
            );
            yield return new(
                $"InMemory{repository.ClassName}",
                origin,
                GenerationBucket.InMemory,
                false
            );
            yield return new(
                $"EfCore{repository.ClassName}",
                origin,
                GenerationBucket.EfCore,
                false
            );
        }

        foreach (var editModel in model.EditModelClasses)
        {
            yield return new(
                editModel.ClassName,
                string.Format(Strings.CodeGen_Origin_Table, editModel.TableName),
                GenerationBucket.EditModel,
                false,
                GenerationBucket.Mapper
            );
        }

        foreach (var (mapper, entity) in model.MapperClasses.Zip(model.EntityClasses))
        {
            yield return new(
                mapper.ClassName,
                string.Format(Strings.CodeGen_Origin_Table, entity.TableNameRaw),
                GenerationBucket.Mapper,
                false
            );
        }

        foreach (var valueObject in model.ValueObjectClasses)
        {
            yield return new(
                valueObject.ClassName,
                DescribeValueObjectColumns(valueObject),
                GenerationBucket.ValueObject,
                false,
                [.. BucketsWriting(valueObject.ClassName, model)]
            )
            {
                IsWrittenInContract = model.RepositoryClasses.Any(repository =>
                    Writes(repository.QueryInterfaceBlock, valueObject.ClassName)
                    || Writes(repository.QueryDtoBlock, valueObject.ClassName)
                ),
            };
        }

        foreach (var (resultType, query) in _queryDtoNames)
        {
            yield return new(
                resultType,
                string.Format(Strings.CodeGen_Origin_QueryResultType, query),
                GenerationBucket.Repository,
                false
            );
        }
    }

    /// <summary>値オブジェクトの型を単純名で書くバケット</summary>
    /// <remarks>
    /// エンティティ・EditModel・EF Core のモデルには使う列の全部が現れる。ほかのファイルに現れるのは、主キーの型・クエリのパラメータ・
    /// インメモリの見本の値・同期の行バージョンだけで、どれにも当たらない列の型を断ると、コンパイルできる名前空間を断ることになる。
    /// HTTP クライアントは、契約と同じ名前空間に、契約と同じ型を書くので、契約の答えに含まれる。
    /// </remarks>
    private static IEnumerable<GenerationBucket> BucketsWriting(
        string valueObject,
        CSharpGenerationModel model
    )
    {
        yield return GenerationBucket.Entity;
        yield return GenerationBucket.EditModel;
        yield return GenerationBucket.EfCore;

        var isKey = model.RepositoryClasses.Any(repository =>
            repository.KeyTypeName == valueObject
        );

        if (
            isKey
            || AnyWrites(repository => string.Concat(repository.QueryImplBlocksByDialect.Values))
        )
        {
            yield return GenerationBucket.Repository;
        }

        if (
            isKey
            || AnyWrites(repository => repository.QuerySharedImplBlock)
            || model.EntityClasses.Any(entity =>
                entity.SampleRowCount > 0
                && entity.Properties.Any(property =>
                    Writes(property.SampleValueExpression, valueObject)
                )
            )
        )
        {
            yield return GenerationBucket.InMemory;
        }

        if (
            isKey
            || AnyWrites(repository =>
                repository.QueryRemoteServerBlock + repository.QueryRemoteServerRecordsBlock
            )
        )
        {
            yield return GenerationBucket.RemoteServer;
        }

        if (
            model.SyncTables.Any(table =>
                table.KeyTypeName == valueObject
                || Writes(table.RowVersionWriteExpression, valueObject)
            )
        )
        {
            yield return GenerationBucket.Sync;
        }

        bool AnyWrites(Func<CSharpRepositoryModel, string> block) =>
            model.RepositoryClasses.Any(repository => Writes(block(repository), valueObject));
    }

    /// <summary>生成する文が型を単純名で書くか（XmlDoc の行と、メンバーとして書く同じ名前は数えない）</summary>
    /// <param name="code">生成する文</param>
    /// <param name="typeName">型の単純名</param>
    private static bool Writes(string code, string typeName) =>
        Regex.IsMatch(
            code,
            $@"^(?!\s*///).*(?<![\w.:]){Regex.Escape(typeName)}(?!\w)",
            RegexOptions.Multiline | RegexOptions.CultureInvariant
        );

    /// <summary>値オブジェクトを使う列の出どころ（診断の文面）</summary>
    private string DescribeValueObjectColumns(CSharpValueObjectModel valueObject) =>
        string.Join(
            ", ",
            _diagram.Entities.SelectMany(entity =>
                entity
                    .Columns.Where(column =>
                        !IsExcludedFromEditModelColumn(column)
                        && _valueObjects.TryGetValue(ResolveValueObjectKey(column), out var used)
                        && ReferenceEquals(used, valueObject)
                    )
                    .Select(column =>
                        string.Format(
                            Strings.CodeGen_Origin_TableColumn,
                            entity.TableName,
                            column.Name
                        )
                    )
            )
        );
}
