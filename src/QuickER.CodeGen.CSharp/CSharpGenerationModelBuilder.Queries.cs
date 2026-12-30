using System.Text;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>名前付きクエリ（<see cref="ErDiagram.Queries"/>）から Repository メソッドの生成モデルを構築する部分</summary>
/// <remarks>
/// <para>
/// 出力は「整形済みのメンバーテキスト」（契約メンバー・実装メンバー・射影 DTO）で、テンプレート側は
/// それを差し込むだけにする（Scriban 側のロジックを増やさない）。実装の出し分けは統一規則
/// 「<b>SQL（または DSL 由来の共有本体）が与えられていない実装先は manual</b>＝契約宣言のみ生成し、
/// 実装はユーザーの partial クラスが担う（漏れはコンパイルエラーで検出）」に従う：
/// </para>
/// <list type="bullet">
///   <item>ミニ DSL（<see cref="QueryImplementationKind.Dsl"/>）→ 単一の共有本体を
///     QuickER 版 Repository（全方言）・EF Core・インメモリのすべてへ出力</item>
///   <item>自由 SQL（<see cref="QueryImplementationKind.Sql"/>）→ SQL 辞書にある方言の
///     QuickER 版 Repository のみへ出力（EF Core・インメモリ・辞書にない方言は manual 扱い）</item>
///   <item>manual（<see cref="QueryImplementationKind.Manual"/>）→ 契約宣言のみ</item>
/// </list>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>型トークン → 解決済み C# 型情報（クエリパラメータ・スカラー・射影フィールドの型解決に使う）。
    /// 列型辞書と同じく Build 呼び出し時に外部（プロバイダ側）から受け取る</summary>
    private IReadOnlyDictionary<string, CSharpTypeInfo> _queryTokenTypes = new Dictionary<
        string,
        CSharpTypeInfo
    >(StringComparer.Ordinal);

    /// <summary>エンティティ ID → そのエンティティの名前付きクエリ定義（定義順）</summary>
    private Dictionary<Guid, List<QueryDefinition>> _queriesByEntity = new();

    /// <summary>パラメータが型を借りる列の引き当て（図のどの表の列でもよい）。Build 呼び出し時に図から作る</summary>
    private QueryParameterSources _queryParameterSources = QueryParameterSources.Of([]);

    /// <summary>ビルド全体で射影 DTO 名の重複を検出するための表（DTO 名 → 宣言するクエリの名前。namespace 単位で一意が必要）</summary>
    private readonly Dictionary<string, string> _queryDtoNames = new(StringComparer.Ordinal);

    /// <summary>図から決まる型の名前の、書くファイルごとの綴り</summary>
    private ImportedTypeNames _importedTypeNames = new(new CodeGenerationOptions());

    /// <summary>
    /// 結果が null になりうる参照型の名前付きクエリの operationId（<c>{ルート}_{操作}</c>。単一戻り形のエンティティと参照型のスカラー）。
    /// OpenAPI の変換が 200 の本文を null 許容にする表の素材（エンドポイントの <c>typeof</c> には参照型の <c>?</c> を書けないため）
    /// </summary>
    private readonly List<string> _nullableResultQueryOperations = [];

    /// <summary>リモートの名前付きクエリのうち、行が親参照を運ぶもの（操作 → 親参照のナビゲーションと親のエンティティ。説明書の変換が読む）</summary>
    private readonly List<(
        string Operation,
        IReadOnlyList<(string Navigation, string Parent)> Parents
    )> _includedParentQueryOperations = [];

    /// <summary>
    /// 図から決まる生成型名（<see cref="GeneratedTypeNames.Collect"/>）。射影 DTO の型名がこれや
    /// <see cref="GeneratedFixedTypeNames"/> と衝突しないことを確かめる
    /// </summary>
    private HashSet<string> _reservedTypeNames = [];

    /// <summary>1 エンティティ分のクエリブロック（テンプレートへ渡す整形済みテキスト群）</summary>
    private sealed record QueryBlocks(
        string InterfaceBlock,
        string SharedImplBlock,
        IReadOnlyDictionary<string, string> ImplBlocksByDialect,
        string DtoBlock,
        string RemoteClientBlock,
        string RemoteServerBlock,
        string RemoteServerRecordsBlock
    );

    /// <summary>クエリメソッドのペイロードパラメータ（HTTP 転送のエンベロープに載る引数。CancellationToken は含まない）</summary>
    /// <param name="TypeName">生成コード上の宣言型（リストは <c>IReadOnlyList&lt;T&gt;</c>）</param>
    /// <param name="Name">パラメータ名（camelCase）</param>
    /// <param name="IsReferenceType">
    /// 参照型か（＝リクエストボディが省略したときに null のまま奥へ渡る型か）。サーバー側ハンドラが
    /// <c>RemoteServerEngine.Required</c> で包むかどうかの判定に使う（値型は省略形を持たないため素通し）
    /// </param>
    /// <param name="IsPaging">
    /// ページング引数（<c>take</c> / <c>skip</c>）か。サーバー側ハンドラはこの 2 つを
    /// <c>RemoteServerEngine.ValidatedPaging</c> へ通してからリポジトリへ渡す
    /// （クエリパイプラインが拒否する値＝クライアント側の不備を 500 でなく 400 として分類するため）
    /// </param>
    /// <param name="AcceptsNull">
    /// 引数に null を受けるか（省略の印か null を許す印がある）。null（省略）が正当な値なので、サーバー側ハンドラは <c>RemoteServerEngine.Required</c> で包まない
    /// </param>
    private sealed record QueryPayloadParameter(
        string TypeName,
        string Name,
        bool IsReferenceType,
        bool IsPaging = false,
        bool AcceptsNull = false
    );

    /// <summary>1 クエリ分のメソッド形状（リモート転送メソッド・サーバーハンドラの生成素材）</summary>
    /// <remarks><c>ReturnTypeName</c> はクライアントに書く綴り。<c>ResponseTypeName</c> はサーバーのエンドポイントが説明書に宣言する 200 の本文の型（<c>typeof</c> に書ける綴り＝参照型の <c>?</c> を外す）。<c>HasIncludes</c> は Include のあるクエリか（応答を <c>RemoteJson.WithParentReferences</c> で書いて読む）。</remarks>
    private sealed record QueryMethodShape(
        string MethodName,
        string ParameterList,
        string ReturnTypeName,
        string Summary,
        IReadOnlyList<QueryPayloadParameter> PayloadParameters,
        string ResponseTypeName,
        bool HasIncludes,
        IReadOnlyList<(string Navigation, string Parent)> IncludedParents
    );

    /// <summary>1 クエリ分の生成済みメンバー（出し分け前の素材）</summary>
    private sealed record QueryMethodMembers(
        string InterfaceMember,
        string? SharedImplMember,
        IReadOnlyDictionary<string, string> DialectImplMembers,
        string? DtoClass,
        QueryMethodShape Shape
    );

    /// <summary>ブロックが空のときの既定値</summary>
    private static readonly QueryBlocks EmptyQueryBlocks = new(
        string.Empty,
        string.Empty,
        CSharpRepositoryModel.EmptyQueryImplBlocks,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty
    );

    /// <summary>
    /// 図の名前付きクエリ定義の Guid 参照整合性（エンティティ・列参照のダングリング）を検証し、
    /// 有効な定義だけをエンティティ別（定義順）に分類して返す
    /// </summary>
    /// <remarks>
    /// エンティティ・列は Guid 参照のためリネームには追従するが、参照先が図から削除されると
    /// 定義が残骸（ダングリング）として残る。生成前のセーフティネットとしてここで一括検出し、
    /// 該当クエリはローカライズ済みの警告診断を出してスキップする（他のクエリと生成全体は継続する）。
    /// メソッド構築時の列不在エラーは多重防御としてそのまま残す。
    /// </remarks>
    private static Dictionary<Guid, List<QueryDefinition>> CollectValidQueries(
        ErDiagram diagram,
        QueryParameterSources parameterSources,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);
        var result = new Dictionary<Guid, List<QueryDefinition>>();

        // 列 ID の集合はエンティティだけで決まるので、クエリごとに作り直さない
        var columnIdsByEntity = new Dictionary<Guid, HashSet<Guid>>();

        foreach (var query in diagram.Queries)
        {
            // 参照先エンティティが存在しないクエリ定義（削除済みエンティティの残骸等）
            if (!entitiesById.TryGetValue(query.EntityId, out var entity))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(Strings.CodeGen_Query_UnknownEntity, query.Name)
                    )
                );
                continue;
            }

            if (!columnIdsByEntity.TryGetValue(entity.Id, out var columnIds))
            {
                columnIds = entity.Columns.Select(column => column.Id).ToHashSet();
                columnIdsByEntity[entity.Id] = columnIds;
            }

            var valid = true;

            // 列参照型付けパラメータの参照先列（図のどの表の列でもよい。射影フィールド・並び順はクエリの表の列に限る）
            foreach (var parameter in query.Parameters)
            {
                if (!parameterSources.Resolves(parameter))
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Warning(
                            string.Format(
                                Strings.CodeGen_Query_DanglingParameterColumn,
                                query.Name,
                                parameter.Name
                            )
                        )
                    );
                    valid = false;
                }
            }

            // 射影フィールドの参照元列
            foreach (var field in query.Fields)
            {
                if (field.SourceColumnId is { } fieldColumnId && !columnIds.Contains(fieldColumnId))
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Warning(
                            string.Format(
                                Strings.CodeGen_Query_DanglingFieldColumn,
                                query.Name,
                                field.Name
                            )
                        )
                    );
                    valid = false;
                }
            }

            // 並び順の参照列
            if (query.OrderBy.Any(ordering => !columnIds.Contains(ordering.ColumnId)))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(Strings.CodeGen_Query_DanglingOrderByColumn, query.Name)
                    )
                );
                valid = false;
            }

            if (!valid)
            {
                continue;
            }

            if (!result.TryGetValue(query.EntityId, out var list))
            {
                result[query.EntityId] = list = new List<QueryDefinition>();
            }

            list.Add(query);
        }

        return result;
    }

    /// <summary>エンティティの名前付きクエリからテンプレート用ブロックを構築する</summary>
    private QueryBlocks BuildQueryBlocks(
        Entity entity,
        string repositoryName,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        if (!_queriesByEntity.TryGetValue(entity.Id, out var queries) || queries.Count == 0)
        {
            return EmptyQueryBlocks;
        }

        var interfaceMembers = new List<string>();
        var sharedMembers = new List<string>();
        var dialectMembers = CodeGenerationOptions.SupportedRepositoryDialects.ToDictionary(
            dialect => dialect,
            _ => new List<string>(),
            StringComparer.Ordinal
        );
        var dtoClasses = new List<string>();
        var remoteClientMembers = new List<string>();
        var remoteServerMaps = new List<string>();
        var remoteServerRecords = new List<string>();
        // 予約名と同じく大小無視で照合する（大小だけ違うメソッド名は C# としては共存できるが、
        // リモートのルートは大小を区別しないため同じパスへの 2 本目のハンドラになる）
        var usedMethodNames = new HashSet<string>(
            QueryDefinitionRules.ReservedMethodNames,
            StringComparer.OrdinalIgnoreCase
        );

        // 列バインディング（プロパティ名・値オブジェクトの解決）はエンティティだけで決まるので、クエリごとに作り直さない
        var columnBindings = BuildQueryColumnBindings(entity);

        // この生成で生 SQL の実装を出す方言（QuickER 版 Repository を生成しないなら無い＝生 SQL のクエリは手動実装）。
        // 生 SQL の未宣言パラメータでクエリを飛ばすのは、これらの方言の SQL だけ
        var emittedSqlDialects = options.GenerateRepositories
            ? options.ResolveRepositoryDialects().ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        foreach (var query in queries)
        {
            var members = BuildQueryMethod(
                entity,
                query,
                columnBindings,
                emittedSqlDialects,
                usedMethodNames,
                diagnostics
            );

            if (members is null)
            {
                continue;
            }

            interfaceMembers.Add(members.InterfaceMember);

            if (members.SharedImplMember is { } shared)
            {
                // ミニ DSL 系の共有本体は全方言のQuickER 版 Repository にも同一テキストで出力する
                foreach (var list in dialectMembers.Values)
                {
                    list.Add(shared);
                }

                sharedMembers.Add(shared);
            }

            foreach (var (dialect, member) in members.DialectImplMembers)
            {
                if (dialectMembers.TryGetValue(dialect, out var list))
                {
                    list.Add(member);
                }
            }

            if (members.DtoClass is { } dto)
            {
                dtoClasses.Add(dto);
            }

            // リモートサービス生成時: クエリの実装方式に依らず、クライアントは同一シグネチャの転送メソッド・
            // サーバーはリクエスト復元→リモート面呼び出しのハンドラを生成する（実装の実体はサーバー側リポジトリ）
            if (options.GenerateRemoteServices)
            {
                remoteClientMembers.Add(BuildRemoteClientMember(members.Shape));
                remoteServerMaps.Add(BuildRemoteServerMap(members.Shape, repositoryName));

                if (
                    StripTaskType(members.Shape.ReturnTypeName).EndsWith('?')
                    && !members.Shape.ResponseTypeName.EndsWith('?')
                )
                {
                    _nullableResultQueryOperations.Add(
                        $"{repositoryName}_{TrimAsyncSuffix(members.Shape.MethodName)}"
                    );
                }

                if (members.Shape.IncludedParents.Count > 0)
                {
                    _includedParentQueryOperations.Add(
                        (
                            $"{repositoryName}_{TrimAsyncSuffix(members.Shape.MethodName)}",
                            members.Shape.IncludedParents
                        )
                    );
                }

                if (BuildRemoteServerRecord(members.Shape, repositoryName) is { } record)
                {
                    remoteServerRecords.Add(record);
                }
            }
        }

        return new QueryBlocks(
            string.Join("\n\n", interfaceMembers),
            string.Join("\n\n", sharedMembers),
            dialectMembers.ToDictionary(
                pair => pair.Key,
                pair => string.Join("\n\n", pair.Value),
                StringComparer.Ordinal
            ),
            string.Join("\n\n", dtoClasses),
            string.Join("\n\n", remoteClientMembers),
            string.Join("\n\n", remoteServerMaps),
            string.Join("\n\n", remoteServerRecords)
        );
    }

    /// <summary>
    /// 1 クエリ分の検証済み生成計画（検証フェーズの成果物）。
    /// テキスト組み立て（エミットフェーズ）に必要な素材だけを運ぶ
    /// </summary>
    /// <remarks>
    /// 射影の結果型は、契約・実装・クライアント・サーバーのファイルで名前空間が分かれると書き方が変わる（<see cref="ImportedTypeNames"/>）。
    /// <c>ReturnTypeName</c> は契約、<c>ImplementationReturnTypeName</c> と <c>ResultTypeName</c> は実装、<c>ClientReturnTypeName</c> は
    /// クライアントに書く綴り。
    /// </remarks>
    private sealed record QueryMethodPlan(
        string MethodName,
        string EntityClassName,
        string ResultTypeName,
        string ReturnTypeName,
        string ImplementationReturnTypeName,
        string ClientReturnTypeName,
        string ParameterList,
        string Summary,
        IReadOnlyList<string> BoundArgumentNames,
        IReadOnlyList<QueryPayloadParameter> PayloadParameters,
        QueryConditionCSharpEmitter.EmitResult? Condition,
        IReadOnlyList<string> OrderCalls,
        string? DtoClass,
        string? ProjectionSelector,
        string ResponseTypeName,
        IReadOnlyList<string> IncludeCalls,
        bool HasIncludes,
        IReadOnlyList<(string Navigation, string Parent)> IncludedParents,
        IReadOnlyDictionary<string, string> OmissionPatterns
    );

    /// <summary>1 クエリ定義から契約・実装・DTO のメンバーテキストを構築する（検証エラー時は null）</summary>
    /// <remarks>
    /// 「検証フェーズ（診断収集 → <see cref="QueryMethodPlan"/>）」と「エミットフェーズ（テキスト組み立て）」の
    /// 2 相に分かれており、検証エラーは計画 null（＝このクエリをスキップ）として表す。
    /// </remarks>
    private QueryMethodMembers? BuildQueryMethod(
        Entity entity,
        QueryDefinition query,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columnBindings,
        IReadOnlySet<string> emittedSqlDialects,
        HashSet<string> usedMethodNames,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var plan = PlanQueryMethod(
            entity,
            query,
            columnBindings,
            emittedSqlDialects,
            usedMethodNames,
            diagnostics
        );

        return plan is null ? null : EmitQueryMethod(query, plan, diagnostics);
    }

    /// <summary>検証フェーズ: クエリ定義を検証し、エミットに必要な素材（生成計画）を組み立てる（エラー時は null）</summary>
    private QueryMethodPlan? PlanQueryMethod(
        Entity entity,
        QueryDefinition query,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columnBindings,
        IReadOnlySet<string> emittedSqlDialects,
        HashSet<string> usedMethodNames,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var hasError = false;

        // ---- メソッド名（PascalCase ＋ Async。既存メンバー・他クエリとの衝突を弾く） ----
        // 規則の部品と文言の正本は QueryDefinitionRules（保存前に同じ判定を通す set_query・クエリ定義ダイアログと共有）
        if (
            QueryDefinitionRules.CheckMethodName(
                query,
                entity.TableName,
                usedMethodNames.Add,
                out var claimedMethodName
            ) is
            { } methodNameViolation
        )
        {
            AddRuleError(diagnostics, methodNameViolation);
            return null;
        }

        var methodName = claimedMethodName!;

        // ---- 戻り形と実装方式の整合 ----
        foreach (var violation in QueryDefinitionRules.CheckShape(query))
        {
            AddRuleError(diagnostics, violation);
            hasError = true;
        }

        // ---- パラメータ（識別子・予約・重複は規則の部品、型トークン解決はここ） ----
        var parameterDecls = new List<string>();
        var argumentNames = new List<string>();
        var payloadParameters = new List<QueryPayloadParameter>();
        var seenParameterNames = QueryDefinitionRules.NewParameterNameSet(query.HasPaging);

        // VO 型で型付けされたパラメータ（列参照）の「名前 → VO クラス名」対応（エミッタの直接比較判定用）
        var parameterValueObjects = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );

        // パラメータ名 → 生成メソッドの引数型（条件式の型整合検査用。エミッタと同じ解決結果を渡す）
        var parameterTypes = new Dictionary<string, QueryConditionTypeChecker.ParameterTypeInfo>(
            StringComparer.OrdinalIgnoreCase
        );

        // 省略の印のあるパラメータの「名前 → 印」と「名前 → 値があるかの判定のパターン」（エミッタの項の振り分けと本体の if 用）
        var parameterOmissions = new Dictionary<string, QueryParameterOmission>(
            StringComparer.OrdinalIgnoreCase
        );
        var omissionPatterns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var parameter in query.Parameters)
        {
            if (
                QueryDefinitionRules.CheckParameterName(
                    query.Name,
                    parameter.Name,
                    seenParameterNames,
                    QueryDefinitionRules.SelectorFieldNameFor(query, methodName)
                ) is
                { } parameterViolation
            )
            {
                AddRuleError(diagnostics, parameterViolation);
                hasError = true;
                continue;
            }

            string typeName;
            bool isReferenceType;
            string underlyingTypeName;

            if (parameter.SourceColumnId is { } sourceColumnId)
            {
                // 列参照型付け: その列の生成型（VO 有効なら VO クラス・無効ならプリミティブ）を使う。
                // 列はクエリの表に限らず図のどの表の列でもよい（QueryParameterSources）
                if (!TryGetParameterSourceBinding(sourceColumnId, out var sourceBinding))
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Error(
                            string.Format(
                                Strings.CodeGen_Query_ParameterColumnNotFound,
                                query.Name,
                                parameter.Name
                            )
                        )
                    );
                    hasError = true;
                    continue;
                }

                typeName = sourceBinding.ValueObjectClassName ?? sourceBinding.UnderlyingTypeName;
                underlyingTypeName = sourceBinding.UnderlyingTypeName;
                isReferenceType =
                    sourceBinding.ValueObjectClassName is not null
                    || sourceBinding.IsUnderlyingReferenceType;

                if (sourceBinding.ValueObjectClassName is { } vo)
                {
                    parameterValueObjects[parameter.Name] = vo;
                }
            }
            else
            {
                if (!TryResolveTokenInfo(query, parameter.Type, diagnostics, out var tokenInfo))
                {
                    hasError = true;
                    continue;
                }

                typeName = tokenInfo.TypeName;
                underlyingTypeName = tokenInfo.TypeName;
                isReferenceType = tokenInfo.IsReferenceType;
            }

            parameterTypes[parameter.Name] = new QueryConditionTypeChecker.ParameterTypeInfo(
                typeName,
                parameterValueObjects.GetValueOrDefault(parameter.Name),
                parameter.IsList
            );

            // 省略の印のあるパラメータは null 許容の型にし（値型は T?）、値があるときだけ項を足す if の判定の形を決める。
            // 「空」の印は文字列（文字列の値オブジェクトは中身）にだけ意味がある。使えない型は、保存のときは知らせるだけなので、
            // ここで Warning でこのクエリだけ飛ばす（条件の検証の失敗と同じ流儀）
            var isOptional = parameter.OmitWhen != QueryParameterOmission.Never;

            if (isOptional)
            {
                var isValueObject = parameterValueObjects.ContainsKey(parameter.Name);

                if (
                    QueryDefinitionRules.IsEmptyOmissionUnusable(
                        parameter.OmitWhen,
                        parameter.IsList,
                        underlyingTypeName
                    )
                )
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Warning(
                            string.Format(
                                Strings.CodeGen_Query_EmptyOmissionRequiresString,
                                query.Name,
                                parameter.Name,
                                typeName
                            )
                        )
                    );
                    hasError = true;
                }

                omissionPatterns[parameter.Name] = parameter.OmitWhen switch
                {
                    QueryParameterOmission.WhenNullOrEmpty when isValueObject =>
                        "{ Value.Length: > 0 }",
                    QueryParameterOmission.WhenNullOrEmpty => "{ Length: > 0 }",
                    _ => "{ }",
                };
                parameterOmissions[parameter.Name] = parameter.OmitWhen;
            }

            // 省略の印のあるパラメータと null を許す印のあるパラメータは、引数に null を受ける（値型は T?）
            var acceptsNull = isOptional || parameter.AllowNull;

            // IN 展開のリストは IReadOnlyList<T>＝参照型（欠落すると転送先で null 参照になるため必須扱いの対象）
            var declaredType =
                (parameter.IsList ? $"IReadOnlyList<{typeName}>" : typeName)
                + (acceptsNull ? "?" : string.Empty);
            parameterDecls.Add($"{declaredType} {parameter.Name}");
            argumentNames.Add(parameter.Name);
            payloadParameters.Add(
                new QueryPayloadParameter(
                    declaredType,
                    parameter.Name,
                    parameter.IsList || isReferenceType,
                    AcceptsNull: acceptsNull
                )
            );
        }

        var pagingNames = query.HasPaging
            ? QueryDefinitionRules.PagingParameterNames
            : (IReadOnlyList<string>)[];

        if (query.HasPaging)
        {
            parameterDecls.Add($"int {pagingNames[0]}");
            parameterDecls.Add($"int {pagingNames[1]} = 0");

            foreach (var pagingName in pagingNames)
            {
                payloadParameters.Add(
                    new QueryPayloadParameter("int", pagingName, false, IsPaging: true)
                );
            }
        }

        parameterDecls.Add("CancellationToken cancellationToken = default");

        // メソッドの実引数のうち、生 SQL の束縛と委譲で渡す名前（宣言順＝パラメータの後にページング）
        var boundArgumentNames = argumentNames.Concat(pagingNames).ToList();

        // ---- 自由 SQL の静的検証（レベル 1・方言非依存。未宣言＝スキップ・未使用/複文＝警告のみ） ----
        // 宣言済みとして数えるのは、名前が識別子として正しいパラメータすべて。型の解決などの別の理由で
        // ここまでに落ちたパラメータを未宣言と報告すると、本当の原因と違う問題を探させることになる
        var declaredNames = query
            .Parameters.Select(parameter => parameter.Name)
            .Where(QueryDefinitionRules.IsValidIdentifier)
            .Concat(pagingNames)
            .ToList();

        if (!ValidateRawSql(query, declaredNames, emittedSqlDialects, diagnostics))
        {
            hasError = true;
        }

        // ラムダ変数は、ページングの有無に依らず生成メソッドが持ちうる引数名すべてと衝突しない名前にする
        var lambdaNames = argumentNames
            .Concat(QueryDefinitionRules.PagingParameterNames)
            .Append("cancellationToken")
            .ToList();
        var lambdaVar = QueryConditionCSharpEmitter.PickLambdaVariable(lambdaNames);

        // ---- 条件（ミニ DSL のみ） ----
        QueryConditionCSharpEmitter.EmitResult? condition = null;

        if (
            query.Implementation == QueryImplementationKind.Dsl
            && !string.IsNullOrWhiteSpace(query.Condition)
        )
        {
            var parsed = QueryConditionParser.ParseAndValidate(
                query.Condition,
                entity,
                query.Parameters
            );

            // 条件の検証の失敗（構文・未知の列やパラメータ・IN とリスト・NULL 非許容の列への IS NULL）は、
            // どれもこのクエリの中で完結するので Warning にしてこのクエリだけ飛ばす（型整合の違反・生 SQL の
            // 未宣言パラメータ・Id の参照の切れと同じ流儀）。Error にすると、列 1 本の削除や NOT NULL への変更で
            // 生成全体が止まる。飛ばさずに続けると条件なしのメソッド（全件取得）が出るので、hasError は必ず立てる
            if (!parsed.Success)
            {
                foreach (var diagnostic in parsed.Diagnostics)
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Warning(
                            string.Format(
                                Strings.CodeGen_Query_ConditionInvalid,
                                query.Name,
                                diagnostic.Message
                            )
                        )
                    );
                }

                hasError = true;
            }
            else
            {
                // 型整合検査（列の生成型 × 演算子 × オペランド）。違反はエミットされる C# が必ず
                // コンパイルエラーになる組み合わせと、答えが実行する機械の時間帯で変わる DateTime と DateTimeOffset の混在なので、
                // Warning 診断＋このクエリだけスキップする
                // （Guid 参照切れ・生 SQL の未宣言パラメータと同じ流儀＝他クエリと生成全体は無傷）
                var violations = QueryConditionTypeChecker.Check(
                    parsed.Root!,
                    columnBindings,
                    parameterTypes
                );

                if (violations.Count > 0)
                {
                    foreach (var violation in violations)
                    {
                        diagnostics.Add(
                            GenerationDiagnostic.Warning(
                                string.Format(
                                    violation.Kind switch
                                    {
                                        QueryConditionTypeChecker
                                            .ViolationKind
                                            .OrderedOperatorUnsupported =>
                                            Strings.CodeGen_Query_ConditionOrderedOperatorUnsupported,
                                        QueryConditionTypeChecker
                                            .ViolationKind
                                            .StringMatchUnsupported =>
                                            Strings.CodeGen_Query_ConditionStringMatchUnsupported,
                                        QueryConditionTypeChecker
                                            .ViolationKind
                                            .TimeZoneDependentOperand =>
                                            Strings.CodeGen_Query_ConditionTimeZoneDependentOperand,
                                        _ => Strings.CodeGen_Query_ConditionOperandTypeMismatch,
                                    },
                                    query.Name,
                                    violation.ColumnName,
                                    violation.ColumnTypeText,
                                    violation.Detail,
                                    entity.TableName
                                )
                            )
                        );
                    }

                    return null;
                }

                condition = QueryConditionCSharpEmitter.Emit(
                    parsed.Root!,
                    columnBindings,
                    lambdaNames,
                    parameterValueObjects,
                    parameterTypes
                        .Where(pair => pair.Value.ValueObjectClassName is null)
                        .ToDictionary(
                            pair => pair.Key,
                            pair => pair.Value.TypeName,
                            StringComparer.OrdinalIgnoreCase
                        ),
                    parameterOmissions
                );
            }
        }

        // ---- 生 SQL / 手動実装では条件・並び順が本体へ乗らないことを告げる（黙って無視しない） ----
        // WHERE / ORDER BY は SQL 側（または手動実装側）の責務なので生成は続行する（警告のみ）。
        // GUI で実装方式を切り替えたとき、残った条件・並び順が効いていると誤解されるのを防ぐ
        if (query.Implementation != QueryImplementationKind.Dsl)
        {
            if (!string.IsNullOrWhiteSpace(query.Condition))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Query_ConditionIgnoredForImplementation,
                            query.Name
                        )
                    )
                );
            }

            if (query.OrderBy.Count > 0)
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Query_OrderByIgnoredForImplementation,
                            query.Name
                        )
                    )
                );
            }
        }

        // ---- 並び順（列 ID 参照） ----
        var orderCalls = new List<string>();

        foreach (var ordering in query.OrderBy)
        {
            if (!columnBindings.TryGetValue(ordering.ColumnId, out var binding))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Error(
                        string.Format(Strings.CodeGen_Query_OrderByColumnNotFound, query.Name)
                    )
                );
                hasError = true;
                continue;
            }

            var method = ordering.Descending ? "OrderByDescending" : "OrderBy";
            orderCalls.Add($".{method}({lambdaVar} => {lambdaVar}.{binding.PropertyName})");
        }

        // ---- 射影 DTO と選択式 ----
        string? dtoClass = null;
        string? projectionSelector = null;
        var resultTypeName = query.ResultTypeName ?? string.Empty;
        var implementationResultTypeName = resultTypeName;

        if (query.Returns == QueryReturnShape.Projection)
        {
            if (
                QueryDefinitionRules.CheckProjectionHeader(
                    query,
                    _reservedTypeNames,
                    name => _queryDtoNames.TryAdd(name, methodName)
                ) is
                { } headerViolation
            )
            {
                AddRuleError(diagnostics, headerViolation);
                return null;
            }

            implementationResultTypeName = _importedTypeNames.Of(
                resultTypeName,
                GenerationBucket.Repository,
                GenerationBucket.Repository,
                GenerationBucket.EfCore,
                GenerationBucket.InMemory
            );

            dtoClass = BuildProjectionDto(
                entity,
                query,
                resultTypeName,
                columnBindings,
                diagnostics
            );

            if (dtoClass is null)
            {
                hasError = true;
            }

            if (query.Implementation == QueryImplementationKind.Dsl)
            {
                projectionSelector = BuildProjectionSelector(
                    entity,
                    query,
                    implementationResultTypeName,
                    columnBindings,
                    lambdaVar,
                    diagnostics
                );

                if (projectionSelector is null)
                {
                    hasError = true;
                }
            }
        }

        if (hasError)
        {
            // 射影の型名はここまでに登録済み。飛ばすクエリの DTO は出ないので、名前を返す
            // （残すと、後に来る有効なクエリが同じ型名を使えず、存在しない DTO との重複で生成全体が止まる）
            if (query.Returns == QueryReturnShape.Projection)
            {
                _queryDtoNames.Remove(resultTypeName);
            }

            return null;
        }

        // ---- 一緒に取るナビゲーション（判定の正本は QueryIncludeRules。違反はその Include だけ外して警告し、クエリは生成する） ----
        var (includeCalls, includedParents, hasIncludes, includeGraph) = PlanQueryIncludes(
            entity,
            query,
            lambdaVar,
            diagnostics
        );

        // ---- 戻り値型（スカラーのみ型トークン解決を伴うため表に載せず個別に解決する） ----
        var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
        var returnTypeName =
            query.Returns == QueryReturnShape.Scalar
                ? BuildScalarReturnType(query, diagnostics)
                : ReturnTypeWith(resultTypeName);

        if (returnTypeName is null)
        {
            return null;
        }

        // 結果型を持つ射影だけが、書くファイルごとに戻り値の型の綴りを変える
        string ReturnTypeWith(string resultType) =>
            string.Format(
                GetReturnShapeInfo(query.Returns).ReturnTypeFormat,
                query.Returns == QueryReturnShape.Projection ? resultType : entityClassName
            );

        string ReturnTypeIn(GenerationBucket bucket) =>
            query.Returns == QueryReturnShape.Projection
                ? ReturnTypeWith(
                    _importedTypeNames.Of(resultTypeName, GenerationBucket.Repository, bucket)
                )
                : returnTypeName;

        var parameterList = string.Join(", ", parameterDecls);
        var summary = string.IsNullOrWhiteSpace(query.Description)
            ? $"Named query {methodName}."
            : EscapeForXmlDocSummary(query.Description);

        if (includeGraph)
        {
            summary +=
                " Also loads the aggregate that graph save writes (IncludeGraph): every child collection it cascades to, recursively. The parents of the loaded children are not loaded.";
        }

        return new QueryMethodPlan(
            methodName,
            entityClassName,
            implementationResultTypeName,
            returnTypeName,
            query.Returns == QueryReturnShape.Projection
                ? ReturnTypeWith(implementationResultTypeName)
                : returnTypeName,
            ReturnTypeIn(GenerationBucket.Http),
            parameterList,
            summary,
            boundArgumentNames,
            payloadParameters,
            condition,
            orderCalls,
            dtoClass,
            projectionSelector,
            ResponseTypeOf(query, ReturnTypeIn(GenerationBucket.RemoteServer)),
            includeCalls,
            hasIncludes,
            includedParents,
            omissionPatterns
        );
    }

    /// <summary>
    /// クエリの Include を判定し、使える Include の呼び出し（<c>.Include(x =&gt; x.Nav)</c>・指定順）を返す。違反は Warning で名指しし、
    /// その Include だけを外す（クエリは生成する）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 集約をまとめて読む印（<see cref="QueryDefinition.IncludeGraph"/>）が使えるなら、呼び出しの先頭に <c>.IncludeGraph()</c> を置く。
    /// 使えない形なら Warning で印だけを外す。<c>HasIncludes</c> は Include が 1 つ以上あるか（印だけのクエリは親参照を運ばないので偽）。
    /// </para>
    /// <para>
    /// 判定の正本は <see cref="QueryIncludeRules.Resolve"/>（GUI のクエリ定義ダイアログ・<c>set_query</c> と共有）。使えない形
    /// （一覧・単一でない・簡易 DSL でない）はクエリにつき 1 件、ほかの違反は Include ごとに 1 件。Warning でそのクエリの Include
    /// だけを外すのは「条件の検証の失敗はそのクエリだけ飛ばす」と同じ流儀（列やリレーションの削除 1 つで生成全体を止めない）。
    /// ナビゲーションのプロパティ名は生成した名前（<c>_navigationNames</c>）で引く：親参照は子の表の親参照の名前、子の一覧は
    /// 親の表の子の名前。
    /// </para>
    /// </remarks>
    private (
        IReadOnlyList<string> Calls,
        IReadOnlyList<(string Navigation, string Parent)> Parents,
        bool HasIncludes,
        bool IncludeGraph
    ) PlanQueryIncludes(
        Entity entity,
        QueryDefinition query,
        string lambdaVar,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var resolution = QueryIncludeRules.Resolve(
            _diagram.Entities,
            _diagram.Relationships,
            entity,
            query
        );

        if (resolution.IncludeGraphRefused)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(Strings.CodeGen_Query_IncludeGraphUnsupportedShape, query.Name)
                )
            );
        }

        if (resolution.Violations.Any(v => v.Kind == QueryIncludeViolationKind.UnsupportedShape))
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(
                        Strings.CodeGen_Query_IncludeUnsupportedShape,
                        query.Name,
                        query.Includes.Count
                    )
                )
            );
        }

        foreach (var violation in resolution.Violations)
        {
            var format = violation.Kind switch
            {
                QueryIncludeViolationKind.UnsupportedShape => null,
                QueryIncludeViolationKind.UnknownRelationship =>
                    Strings.CodeGen_Query_IncludeUnknownRelationship,
                QueryIncludeViolationKind.NotNavigable => Strings.CodeGen_Query_IncludeNotNavigable,
                QueryIncludeViolationKind.EndMismatch => Strings.CodeGen_Query_IncludeEndMismatch,
                QueryIncludeViolationKind.RelatedKeyNotSingle =>
                    Strings.CodeGen_Query_IncludeRelatedKeyNotSingle,
                QueryIncludeViolationKind.Duplicate => Strings.CodeGen_Query_IncludeDuplicate,
                _ => throw new InvalidOperationException(
                    $"Unknown include violation kind: {violation.Kind}"
                ),
            };

            if (format is null)
            {
                continue;
            }

            // 同じ 2 つの表の間の役割名のリレーションを見分けられるよう、制約名があれば添える
            var relationship = violation.Relationship is { } related
                ? string.IsNullOrWhiteSpace(related.ConstraintName)
                    ? DescribeRelationship(_diagram, related)
                    : $"{DescribeRelationship(_diagram, related)} ({related.ConstraintName})"
                : violation.Include.RelationshipId.ToString();

            // 端は列挙の名前でなく UI の言語の語で書く（判定の正本と同じく、親でない端は子の端として読む）
            var end =
                violation.Include.End == QueryIncludeEnd.Parent
                    ? Strings.CodeGen_Query_IncludeEndParent
                    : Strings.CodeGen_Query_IncludeEndChild;
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(format, query.Name, relationship, end, entity.TableName)
                )
            );
        }

        var calls = new List<string>();
        var parents = new List<(string Navigation, string Parent)>();

        // 集約の木を先に置き、後ろの Include は同じナビゲーションの節へ合流する（SqlQuery の MergeInclude）
        if (resolution.IncludeGraph)
        {
            calls.Add(".IncludeGraph()");
        }

        foreach (var target in resolution.Targets)
        {
            var names = _navigationNames[target.Relationship.Id];
            var property = target.End == QueryIncludeEnd.Parent ? names.Dependent : names.Principal;
            calls.Add($".Include({lambdaVar} => {lambdaVar}.{property})");

            // 親参照は応答の JSON に載り、説明書の変換が行のコンポーネントへ足す（子の一覧はエンティティの説明に元からある）
            if (target.End == QueryIncludeEnd.Parent)
            {
                parents.Add((property, _nameConverter.ToEntityClassName(target.Related.TableName)));
            }
        }

        return (calls, parents, resolution.Targets.Count > 0, resolution.IncludeGraph);
    }

    /// <summary>
    /// 自由 SQL（<see cref="QueryImplementationKind.Sql"/>）の静的検証（レベル 1・方言非依存）を行い、
    /// 方言別 SQL 辞書の各エントリを走査して未宣言パラメータ・未使用パラメータ・複文を診断する
    /// </summary>
    /// <remarks>
    /// 未宣言パラメータは実行時に必ず失敗するため「警告＋該当クエリのみ生成スキップ」（Guid 参照検証と同じ方針）、
    /// 未使用パラメータ・複文は「警告のみ・生成継続」。診断は方言名を含む（GUI / CLI 双方に効く）。
    /// クエリを飛ばすのは、この生成で実装を出す方言の SQL の未宣言パラメータだけ。ほかの方言の SQL（対応しない方言・
    /// この生成で選んでいない方言・QuickER 版 Repository を生成しない構成のすべて）は出力されないので、
    /// その誤りは警告にとどめ、使われる方言の実装と契約まで止めない。
    /// </remarks>
    /// <param name="declared">SQL から参照できる名前（宣言したパラメータとページングの引数）</param>
    /// <param name="emittedSqlDialects">この生成で生 SQL の実装を出す方言</param>
    /// <returns>実装を出す方言の SQL に未宣言パラメータが 1 件でもあれば false（このクエリはスキップする）</returns>
    private static bool ValidateRawSql(
        QueryDefinition query,
        IReadOnlyList<string> declared,
        IReadOnlySet<string> emittedSqlDialects,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        if (query.Implementation != QueryImplementationKind.Sql || query.Sql.Count == 0)
        {
            return true;
        }

        var ok = true;

        foreach (var (dialect, sql) in query.Sql)
        {
            foreach (var finding in RawSqlAnalyzer.Analyze(sql, declared))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Query_RawSqlIssue,
                            query.Name,
                            dialect,
                            RawSqlAnalyzer.Describe(finding)
                        )
                    )
                );

                if (
                    finding.Kind == RawSqlAnalyzer.RawSqlIssueKind.UndeclaredParameter
                    && emittedSqlDialects.Contains(dialect)
                )
                {
                    ok = false;
                }
            }
        }

        return ok;
    }

    /// <summary>エミットフェーズ: 検証済みの生成計画から契約・実装・DTO のメンバーテキストを組み立てる</summary>
    /// <remarks>SQL 辞書の未知方言はここで警告してスキップする（検証エラーではなく縮退＝該当方言のみ manual 扱い）。</remarks>
    private static QueryMethodMembers EmitQueryMethod(
        QueryDefinition query,
        QueryMethodPlan plan,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var interfaceMember = BuildInterfaceMember(query, plan);

        string? sharedImplMember = null;
        var dialectImplMembers = new Dictionary<string, string>(StringComparer.Ordinal);

        if (query.Implementation == QueryImplementationKind.Dsl)
        {
            sharedImplMember = BuildDslImplMember(query, plan);
        }
        else if (query.Implementation == QueryImplementationKind.Sql)
        {
            foreach (var (dialect, sql) in query.Sql)
            {
                // 空・空白だけの SQL は「その方言の SQL は無い」と同じ扱い（手動実装＝契約宣言のみ）。
                // 手書きの図ファイルにはあり得る（GUI のダイアログと MCP のツールは保存しない）
                if (string.IsNullOrWhiteSpace(sql))
                {
                    continue;
                }

                if (
                    !CodeGenerationOptions.SupportedRepositoryDialects.Contains(
                        dialect,
                        StringComparer.Ordinal
                    )
                )
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Warning(
                            string.Format(
                                Strings.CodeGen_Query_UnknownSqlDialect,
                                query.Name,
                                dialect
                            )
                        )
                    );
                    continue;
                }

                dialectImplMembers[dialect] = BuildSqlImplMember(query, plan, sql);
            }
        }

        return new QueryMethodMembers(
            interfaceMember,
            sharedImplMember,
            dialectImplMembers,
            plan.DtoClass,
            new QueryMethodShape(
                plan.MethodName,
                plan.ParameterList,
                plan.ClientReturnTypeName,
                plan.Summary,
                plan.PayloadParameters,
                plan.ResponseTypeName,
                plan.HasIncludes,
                plan.IncludedParents
            )
        );
    }

    /// <summary>
    /// サーバーのエンドポイントが説明書（OpenAPI）に宣言する 200 の本文の型を、<c>typeof</c> に書ける綴りで返す
    /// </summary>
    /// <remarks>
    /// 戻り値の内側の型（<c>Task&lt;X&gt;</c> の X）のうち、参照型の <c>?</c>（単一戻り形のエンティティ・参照型のスカラー）は
    /// <c>typeof</c> に書けない（CS8639）ので外す。値型のスカラーの <c>?</c>（<c>Nullable&lt;T&gt;</c>）は残す。
    /// </remarks>
    private string ResponseTypeOf(QueryDefinition query, string returnTypeName)
    {
        var inner = StripTaskType(returnTypeName);

        return
            query.Returns == QueryReturnShape.Scalar
            && !string.IsNullOrWhiteSpace(query.ScalarType)
            && _queryTokenTypes.TryGetValue(query.ScalarType, out var info)
            && !info.IsReferenceType
            ? inner
            : inner.TrimEnd('?');
    }

    /// <summary>スカラー戻り形の戻り値型（Task&lt;T?&gt;）を構築する（トークン解決不能は null）</summary>
    private string? BuildScalarReturnType(
        QueryDefinition query,
        ICollection<GenerationDiagnostic> diagnostics
    ) =>
        TryResolveTokenType(query, query.ScalarType, diagnostics, out var type)
            ? $"Task<{type}?>"
            : null;

    /// <summary>型トークンを C# 型名へ解決する（解決不能・トークン欠落は診断エラー）</summary>
    private bool TryResolveTokenType(
        QueryDefinition query,
        string? token,
        ICollection<GenerationDiagnostic> diagnostics,
        out string typeName
    )
    {
        if (TryResolveTokenInfo(query, token, diagnostics, out var info))
        {
            typeName = info.TypeName;
            return true;
        }

        typeName = string.Empty;
        return false;
    }

    /// <summary>型トークンを解決済み C# 型情報へ解決する（解決不能・トークン欠落は診断エラー）</summary>
    /// <remarks>列参照でない（トークン型付けの）パラメータ・フィールドはトークンが必須で、null / 空白は解決不能として扱う。</remarks>
    private bool TryResolveTokenInfo(
        QueryDefinition query,
        string? token,
        ICollection<GenerationDiagnostic> diagnostics,
        out CSharpTypeInfo typeInfo
    )
    {
        if (!string.IsNullOrWhiteSpace(token) && _queryTokenTypes.TryGetValue(token, out var info))
        {
            typeInfo = info;
            return true;
        }

        diagnostics.Add(
            GenerationDiagnostic.Error(
                string.Format(
                    Strings.CodeGen_Query_UnresolvedTypeToken,
                    query.Name,
                    token ?? string.Empty
                )
            )
        );
        typeInfo = null!;
        return false;
    }

    /// <summary>エンティティ全列の「生成コード上の姿」（プロパティ名・素の型・VO・NULL 許容）を引けるようにする</summary>
    private Dictionary<Guid, QueryColumnBinding> BuildQueryColumnBindings(Entity entity)
    {
        var bindings = new Dictionary<Guid, QueryColumnBinding>();

        foreach (var column in entity.Columns)
        {
            if (BuildQueryColumnBinding(column) is { } binding)
            {
                bindings[column.Id] = binding;
            }
        }

        return bindings;
    }

    /// <summary>パラメータが型を借りる列（図のどの表の列でもよい）の「生成コード上の姿」を引く（図に無い・型の無い列なら false）</summary>
    private bool TryGetParameterSourceBinding(Guid columnId, out QueryColumnBinding binding)
    {
        if (
            _queryParameterSources.TryFind(columnId, out _, out var column)
            && BuildQueryColumnBinding(column) is { } found
        )
        {
            binding = found;
            return true;
        }

        binding = null!;
        return false;
    }

    /// <summary>列 1 本の「生成コード上の姿」（型の辞書に無い列は null）</summary>
    private QueryColumnBinding? BuildQueryColumnBinding(Column column)
    {
        if (!_columnTypes.TryGetValue(column.Id, out var typeInfo))
        {
            return null;
        }

        var valueObject = ResolveValueObject(column);
        return new QueryColumnBinding(
            _nameConverter.ToPropertyName(column.Name),
            typeInfo.TypeName,
            valueObject?.ClassName,
            column.IsNullable,
            typeInfo.IsReferenceType,
            valueObject?.IsGuidKey ?? false
        );
    }

    /// <summary>
    /// 戻り形ごとの表駆動部分（スカラー以外）。戻り値型は {0}＝要素型（エンティティまたは射影 DTO）、
    /// DSL 終端呼び出しは {0}＝射影セレクタで埋める。スカラーは型トークン解決（診断あり）を伴うため
    /// 表に載せない（<see cref="BuildScalarReturnType"/> が担当し、DSL とは組み合わせ不可）
    /// </summary>
    private static readonly IReadOnlyDictionary<
        QueryReturnShape,
        (string ReturnTypeFormat, string DslTerminalFormat)
    > ReturnShapeTable = new Dictionary<
        QueryReturnShape,
        (string ReturnTypeFormat, string DslTerminalFormat)
    >
    {
        [QueryReturnShape.List] = ("Task<IReadOnlyList<{0}>>", ".ToListAsync(cancellationToken)"),
        [QueryReturnShape.Single] = ("Task<{0}?>", ".FirstOrDefaultAsync(cancellationToken)"),
        [QueryReturnShape.Count] = ("Task<int>", ".CountAsync(cancellationToken)"),
        [QueryReturnShape.Projection] = (
            "Task<IReadOnlyList<{0}>>",
            ".ToProjectionListAsync({0}, cancellationToken)"
        ),
    };

    /// <summary>戻り形の表駆動部分を引く（表にない戻り形は未知として例外）</summary>
    private static (string ReturnTypeFormat, string DslTerminalFormat) GetReturnShapeInfo(
        QueryReturnShape returns
    ) =>
        ReturnShapeTable.TryGetValue(returns, out var info)
            ? info
            : throw new InvalidOperationException($"未知の戻り形です: {returns}");

    /// <summary>XML doc の summary 行（インデント込み・改行付き）を追記する</summary>
    private static StringBuilder AppendDocSummary(StringBuilder builder, string summary) =>
        builder.Append("    /// <summary>").Append(summary).Append("</summary>\n");

    /// <summary>メソッドヘッダ（インデント＋修飾子＋戻り値型＋メソッド名＋引数リスト＋閉じ括弧）を追記する</summary>
    /// <param name="modifiers">アクセス修飾子等（例: <c>"public "</c> / <c>"public async "</c>。契約宣言は空文字列）</param>
    private static StringBuilder AppendMethodHeader(
        StringBuilder builder,
        string modifiers,
        string returnTypeName,
        string methodName,
        string parameterList
    ) =>
        builder
            .Append("    ")
            .Append(modifiers)
            .Append(returnTypeName)
            .Append(' ')
            .Append(methodName)
            .Append('(')
            .Append(parameterList)
            .Append(')');

    /// <summary>生成計画のシグネチャで実装のメソッドヘッダを追記する（<see cref="AppendMethodHeader(StringBuilder, string, string, string, string)"/> の糖衣）</summary>
    private static StringBuilder AppendMethodHeader(
        StringBuilder builder,
        string modifiers,
        QueryMethodPlan plan
    ) =>
        AppendMethodHeader(
            builder,
            modifiers,
            plan.ImplementationReturnTypeName,
            plan.MethodName,
            plan.ParameterList
        );

    /// <summary>契約（インターフェイス）メンバーのテキストを構築する</summary>
    private static string BuildInterfaceMember(QueryDefinition query, QueryMethodPlan plan)
    {
        var builder = AppendDocSummary(new StringBuilder(), plan.Summary);

        if (query.Implementation != QueryImplementationKind.Dsl)
        {
            // manual／自由 SQL は「実装が生成されない実装先がある」ことを契約側に明示する
            builder.Append(
                "    /// <remarks>Implementation targets that do not get a generated body (EF Core, dialects without a SQL definition, and in-memory) require an implementation in a partial class.</remarks>\n"
            );
        }

        return AppendMethodHeader(
                builder,
                string.Empty,
                plan.ReturnTypeName,
                plan.MethodName,
                plan.ParameterList
            )
            .Append(';')
            .ToString();
    }

    /// <summary>ミニ DSL の共有実装メンバー（Query() パイプライン経由・全実装先共通）を構築する</summary>
    /// <remarks>
    /// 射影の選択式はメソッド本体へ直書きせず <c>static readonly</c> フィールドへ巻き上げる。C# は式ツリーを
    /// キャッシュしないため、メソッド内に書いたラムダは呼び出しのたびに新しい <c>Expression</c> インスタンスになり、
    /// 実行器側の参照同一性キーの compile-once キャッシュ（<c>QuerySelectorCache</c>）が一度もヒットしない。
    /// 選択式は「ラムダ変数のプロパティ参照だけ」で組み立てる（<see cref="BuildProjectionSelector"/>）ため
    /// クロージャを持たず、巻き上げても意味は変わらない。
    /// </remarks>
    private static string BuildDslImplMember(QueryDefinition query, QueryMethodPlan plan)
    {
        var optionalBlocks = plan.Condition?.OptionalBlocks ?? [];

        // 省略できるパラメータの項があるクエリは、クエリを局所変数に置いて if で項を足してから、最後の鎖で Include・並び・ページング・終端を
        // 書く（Include の戻りの IncludableSqlQuery へは代入できないので、Where を全部足した後に Include する。Include と Where は
        // 組み立て役へ足すだけなので、呼ぶ順は答えを変えない）。印の無いクエリは Include を Query() の直後に置く今の 1 本の鎖のまま
        var chain = new StringBuilder(
            optionalBlocks.Count > 0
                ? plan.Condition!.QueryVariable
                // 生成本体が呼ぶメンバーは this. で修飾する（同名のパラメータがメンバーを隠さないため。予約名を増やさずに済む）
                : "this.Query()"
        );

        // 一緒に取るナビゲーションは Query() の直後に置く（Include の戻りも Where・OrderBy・Skip・Take と終端を持つ）
        foreach (var includeCall in plan.IncludeCalls)
        {
            chain.Append(includeCall);
        }

        if (optionalBlocks.Count == 0 && plan.Condition is not null)
        {
            chain.Append(".Where(").Append(plan.Condition.Lambda).Append(')');
        }

        foreach (var orderCall in plan.OrderCalls)
        {
            chain.Append(orderCall);
        }

        if (query.HasPaging)
        {
            chain.Append(".Skip(skip).Take(take)");
        }

        // 射影のときだけ選択式フィールドを立て、終端呼び出しにはフィールド名を渡す（射影以外は書式に {0} が無く未使用）
        var selectorField = plan.ProjectionSelector is null
            ? null
            : QueryDefinitionRules.ProjectionSelectorFieldName(plan.MethodName);

        chain.Append(
            string.Format(
                GetReturnShapeInfo(query.Returns).DslTerminalFormat,
                selectorField ?? plan.ProjectionSelector
            )
        );

        var builder = new StringBuilder();

        if (selectorField is not null)
        {
            builder
                .Append("    /// <summary>The projection selector of ")
                .Append(plan.MethodName)
                .Append(
                    ", hoisted into a field so that every call hands the same expression tree instance to the executor (which compiles it once).</summary>\n"
                )
                .Append("    private static readonly Expression<Func<")
                .Append(plan.EntityClassName)
                .Append(", ")
                .Append(plan.ResultTypeName)
                .Append(">> ")
                .Append(selectorField)
                .Append(" = ")
                .Append(plan.ProjectionSelector)
                .Append(";\n\n");
        }

        AppendDocSummary(builder, plan.Summary);

        if (optionalBlocks.Count > 0)
        {
            var condition = plan.Condition!;
            AppendMethodHeader(builder, "public ", plan).Append("\n    {\n");

            foreach (var line in condition.PreludeLines)
            {
                builder.Append("        ").Append(line).Append('\n');
            }

            builder
                .Append("        var ")
                .Append(condition.QueryVariable)
                .Append(" = this.Query()");

            if (condition.Lambda is not null)
            {
                builder.Append(".Where(").Append(condition.Lambda).Append(')');
            }

            builder.Append(";\n");

            foreach (var block in optionalBlocks)
            {
                switch (block)
                {
                    case QueryConditionCSharpEmitter.OptionalTermBlock term:
                        AppendOptionalTermBlock(
                            builder,
                            plan,
                            term,
                            $"{condition.QueryVariable} = {condition.QueryVariable}.Where({term.Lambda});"
                        );
                        break;

                    // OR 群は、値のある選択肢だけを拡張メソッド OrAlternative で 1 つの述語へ溜め（メンバーアクセスなので同じ名前の引数に隠されない）、1 つでも溜まったときだけ Where で足す
                    case QueryConditionCSharpEmitter.OptionalAnyOfBlock anyOf:
                        builder
                            .Append("\n        Expression<Func<")
                            .Append(plan.EntityClassName)
                            .Append(", bool>>? ")
                            .Append(anyOf.Variable)
                            .Append(" = null;\n");

                        foreach (var alternative in anyOf.Alternatives)
                        {
                            AppendOptionalTermBlock(
                                builder,
                                plan,
                                alternative,
                                $"{anyOf.Variable} = {anyOf.Variable}.OrAlternative({alternative.Lambda});"
                            );
                        }

                        builder
                            .Append("\n        if (")
                            .Append(anyOf.Variable)
                            .Append(" is not null)\n        {\n            ")
                            .Append(condition.QueryVariable)
                            .Append(" = ")
                            .Append(condition.QueryVariable)
                            .Append(".Where(")
                            .Append(anyOf.Variable)
                            .Append(");\n        }\n");
                        break;

                    default:
                        throw new InvalidOperationException(
                            $"Unknown optional block: {block.GetType().Name}"
                        );
                }
            }

            builder.Append("\n        return ").Append(chain).Append(";\n    }");
        }
        else if (plan.Condition is { PreludeLines.Count: > 0 })
        {
            AppendMethodHeader(builder, "public ", plan).Append("\n    {\n");

            foreach (var line in plan.Condition.PreludeLines)
            {
                builder.Append("        ").Append(line).Append('\n');
            }

            builder.Append("        return ").Append(chain).Append(";\n    }");
        }
        else
        {
            AppendMethodHeader(builder, "public ", plan)
                .Append(" =>\n        ")
                .Append(chain)
                .Append(';');
        }

        return builder.ToString();
    }

    /// <summary>省略できるパラメータ 1 つ分の <c>if</c>（値があるときだけ持ち上げと文を実行する）を書く</summary>
    /// <param name="builder">書き込み先</param>
    /// <param name="plan">クエリのメソッドの計画（パラメータごとのパターン）</param>
    /// <param name="block">省略できるパラメータの項</param>
    /// <param name="statement">if の中で持ち上げの後に置く文</param>
    private static void AppendOptionalTermBlock(
        StringBuilder builder,
        QueryMethodPlan plan,
        QueryConditionCSharpEmitter.OptionalTermBlock block,
        string statement
    )
    {
        builder
            .Append("\n        if (")
            .Append(block.ParameterName)
            .Append(" is ")
            .Append(plan.OmissionPatterns[block.ParameterName])
            .Append(' ')
            .Append(block.ValueVariable)
            .Append(")\n        {\n");

        foreach (var line in block.PreludeLines)
        {
            builder.Append("            ").Append(line).Append('\n');
        }

        builder.Append("            ").Append(statement).Append("\n        }\n");
    }

    /// <summary>自由 SQL の方言別実装メンバー（生 SQL API へ委譲）を構築する</summary>
    private static string BuildSqlImplMember(
        QueryDefinition query,
        QueryMethodPlan plan,
        string sql
    )
    {
        var sqlLiteral = RenderSqlLiteral(sql);

        // 匿名オブジェクトの束縛引数（ページング有効時は take / skip も SQL から @take / @skip で参照できる）
        var boundNames = plan.BoundArgumentNames;
        var args = boundNames.Count == 0 ? "null" : $"new {{ {string.Join(", ", boundNames)} }}";

        var builder = AppendDocSummary(new StringBuilder(), plan.Summary);

        switch (query.Returns)
        {
            case QueryReturnShape.List:
                AppendMethodHeader(builder, "public ", plan)
                    .Append(" =>\n        this.QueryBySqlAsync(\n            ")
                    .Append(sqlLiteral)
                    .Append(",\n            ")
                    .Append(args)
                    .Append(",\n            cancellationToken\n        );");
                break;

            case QueryReturnShape.Single:
                // ローカル名は引数名と衝突しない名前を選ぶ（クエリの引数が items だと CS0136。
                // IN 持ち上げ変数の PickListVariable と同じ「衝突する限り _ を後置」の決定的規則）
                var itemsVar = "items";

                while (boundNames.Contains(itemsVar))
                {
                    itemsVar += "_";
                }

                AppendMethodHeader(builder, "public async ", plan)
                    .Append("\n    {\n        var ")
                    .Append(itemsVar)
                    .Append(" = await this.QueryBySqlAsync(\n            ")
                    .Append(sqlLiteral)
                    .Append(",\n            ")
                    .Append(args)
                    .Append(
                        ",\n            cancellationToken\n        ).ConfigureAwait(false);\n        return "
                    )
                    .Append(itemsVar)
                    .Append(".Count > 0 ? ")
                    .Append(itemsVar)
                    .Append("[0] : null;\n    }");
                break;

            case QueryReturnShape.Count:
                AppendMethodHeader(builder, "public async ", plan)
                    .Append(" =>\n        await this.ExecuteScalarSqlAsync<int?>(\n            ")
                    .Append(sqlLiteral)
                    .Append(",\n            ")
                    .Append(args)
                    .Append(
                        ",\n            cancellationToken\n        ).ConfigureAwait(false) ?? 0;"
                    );
                break;

            case QueryReturnShape.Scalar:
                // 非制約ジェネリックの TResult? は値型に効かないため、Nullable 型を明示して Task<T?> に合わせる
                AppendMethodHeader(builder, "public ", plan)
                    .Append(" =>\n        this.ExecuteScalarSqlAsync<")
                    .Append(ScalarElementType(plan.ReturnTypeName))
                    .Append("?>(\n            ")
                    .Append(sqlLiteral)
                    .Append(",\n            ")
                    .Append(args)
                    .Append(",\n            cancellationToken\n        );");
                break;

            case QueryReturnShape.Projection:
                AppendMethodHeader(builder, "public ", plan)
                    .Append(" =>\n        this.QueryProjectionBySqlAsync<")
                    .Append(plan.ResultTypeName)
                    .Append(">(\n            ")
                    .Append(sqlLiteral)
                    .Append(",\n            ")
                    .Append(args)
                    .Append(",\n            cancellationToken\n        );");
                break;

            default:
                throw new InvalidOperationException($"未知の戻り形です: {query.Returns}");
        }

        return builder.ToString();
    }

    /// <summary>自由 SQL を C# の文字列式として書く（値は元の SQL と 1 文字も違わない）</summary>
    /// <remarks>
    /// 改行を含まない SQL は逐語的文字列リテラル 1 つ（<c>"</c> は <c>""</c>）。改行を含む SQL は、行ごとの逐語的
    /// 文字列リテラルと、元の改行文字をエスケープで書いた通常の文字列リテラルを <c>+</c> でつなぐ（定数として畳まれる）。
    /// 逐語リテラルの中に改行を生のまま書くと、描画後のレンダラーの <see cref="string.ReplaceLineEndings(string)"/> が
    /// 生成する OS の改行へ書き換え、LINE SEPARATOR などの文字まで改行に変えるため、SQL の文字列リテラルの値が変わる。
    /// 改行として扱う文字は同メソッドが認識する集合（CR / LF / NEL / FORM FEED / LINE SEPARATOR / PARAGRAPH SEPARATOR）。
    /// 制御文字と対になっていないサロゲートも同じく通常のリテラルの断片へ回す（UTF-8 のファイルで U+FFFD に化けないよう
    /// エスケープで書く）。文字ごとの扱いの正本は <see cref="GeneratedLiteralText"/>。
    /// </remarks>
    private static string RenderSqlLiteral(string sql)
    {
        static string Verbatim(string text) => "@\"" + text.Replace("\"", "\"\"") + "\"";

        var lines = new List<string>();
        var text = new StringBuilder();
        var breaks = new StringBuilder();

        void Flush()
        {
            var parts = new List<string>(2);

            if (text.Length > 0)
            {
                parts.Add(Verbatim(text.ToString()));
            }

            if (breaks.Length > 0)
            {
                parts.Add("\"" + breaks + "\"");
            }

            lines.Add(string.Join(" + ", parts));
            text.Clear();
            breaks.Clear();
        }

        for (var i = 0; i < sql.Length; i++)
        {
            // 改行になる文字・制御文字・対になっていないサロゲートは逐語リテラルに生のまま書けないので、
            // エスケープで書く通常のリテラルの断片へ回す（文字ごとの扱いの正本は GeneratedLiteralText）
            if (GeneratedLiteralText.MustEscape(sql, i, out var length))
            {
                GeneratedLiteralText.AppendRegularLiteralChar(breaks, sql[i]);
                continue;
            }

            // エスケープの連続の後に文字が来たら、そこまでを 1 行として閉じる
            if (breaks.Length > 0)
            {
                Flush();
            }

            text.Append(sql, i, length);
            i += length - 1;
        }

        if (lines.Count == 0 && breaks.Length == 0)
        {
            return Verbatim(text.ToString());
        }

        if (text.Length > 0 || breaks.Length > 0)
        {
            Flush();
        }

        return string.Join("\n            + ", lines);
    }

    /// <summary>Task&lt;T?&gt; 形式の戻り値型からスカラー要素型 T（末尾の NULL 許容 ? を除いた素の型）を取り出す</summary>
    private static string ScalarElementType(string returnTypeName) =>
        StripTaskType(returnTypeName).TrimEnd('?');

    /// <summary>
    /// 射影 DTO クラスのテキストを構築する（寛容マッパー互換: 引数なしコンストラクタ＋settable プロパティ）。
    /// フィールドに検証エラーがあれば全件を診断へ収集したうえで null を返す
    /// </summary>
    private string? BuildProjectionDto(
        Entity entity,
        QueryDefinition query,
        string resultTypeName,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columnBindings,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var hasError = false;
        var properties = new List<string>();
        var seenFieldNames = QueryDefinitionRules.NewFieldNameSet();

        foreach (var field in query.Fields)
        {
            // フィールド名の規則の部品と文言の正本は QueryDefinitionRules（Validate と共有）
            if (
                QueryDefinitionRules.CheckFieldName(
                    query.Name,
                    field.Name,
                    resultTypeName,
                    seenFieldNames
                ) is
                { } fieldViolation
            )
            {
                AddRuleError(diagnostics, fieldViolation);
                hasError = true;
                continue;
            }

            string baseType;
            bool isNullable;
            bool isReferenceType;

            if (field.SourceColumnId is { } columnId)
            {
                if (!columnBindings.TryGetValue(columnId, out var binding))
                {
                    diagnostics.Add(
                        GenerationDiagnostic.Error(
                            string.Format(
                                Strings.CodeGen_Query_FieldColumnNotFound,
                                query.Name,
                                field.Name
                            )
                        )
                    );
                    hasError = true;
                    continue;
                }

                // 列由来フィールドは列の生成型（VO 含む）を使い、NULL 許容も列から引き当てる（明示指定があれば優先）
                baseType = binding.ValueObjectClassName ?? binding.UnderlyingTypeName;
                isNullable = field.IsNullable ?? binding.IsNullable;
                isReferenceType =
                    binding.ValueObjectClassName is not null || binding.IsUnderlyingReferenceType;
            }
            else
            {
                if (!TryResolveTokenInfo(query, field.Type, diagnostics, out var tokenInfo))
                {
                    hasError = true;
                    continue;
                }

                // 自由フィールド（自由 SQL 由来）は列の裏付けがないため、既定で NULL 許容にする
                // （寛容マッパーの列欠落・集計 NULL を安全に受ける。明示指定があれば優先）
                baseType = tokenInfo.TypeName;
                isNullable = field.IsNullable ?? true;
                isReferenceType = tokenInfo.IsReferenceType;
            }

            // 非 NULL の参照型（VO 含む）は生成エンティティと同じく null! で初期化して警告を抑止する
            var typeText = isNullable ? baseType + "?" : baseType;
            var initializer = !isNullable && isReferenceType ? " = null!;" : string.Empty;
            var hiding = GeneratedFixedMemberNames.ResultTypeBaseMembers.Contains(field.Name)
                ? "new "
                : string.Empty;
            properties.Add(
                $"    /// <summary>{EscapeForXmlDocSummary(field.Name)}</summary>\n"
                    + $"    public {hiding}{typeText} {field.Name} {{ get; set; }}{initializer}"
            );
        }

        if (hasError)
        {
            return null;
        }

        var builder = new StringBuilder();
        builder
            .Append("/// <summary>Projection DTO for the named query ")
            .Append(EscapeForXmlDocSummary(query.Name))
            .Append(" (")
            .Append(EscapeForXmlDocSummary(entity.TableName))
            .Append(").</summary>\n")
            .Append("public sealed partial class ")
            .Append(resultTypeName)
            .Append("\n{\n")
            .Append(string.Join("\n\n", properties))
            .Append("\n}");
        return builder.ToString();
    }

    /// <summary>ミニ DSL 射影の選択式（{v} =&gt; new Dto { F = {v}.Prop, ... }）を構築する（検証エラーは null）</summary>
    private static string? BuildProjectionSelector(
        Entity entity,
        QueryDefinition query,
        string resultTypeName,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columnBindings,
        string lambdaVar,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var assignments = new List<string>();

        foreach (var field in query.Fields)
        {
            if (
                field.SourceColumnId is not { } columnId
                || !columnBindings.TryGetValue(columnId, out var binding)
            )
            {
                AddRuleError(
                    diagnostics,
                    QueryRuleViolation.ProjectionDslRequiresColumns(query.Name)
                );
                return null;
            }

            // NULL 許容の値型列を非 NULL（IsNullable=false 明示）のフィールドへ写す選択式は
            // int? → int の暗黙変換が無く必ず CS0266 になる。エミットされる C# がコンパイル不能な
            // 組み合わせなので、Warning＋このクエリだけスキップ（DSL の型整合検査と同じ流儀）。
            // 参照型（string / VO）は null 許容性の警告どまりでコンパイルは通るため対象外
            // （NULL を除いてから非 NULL で受ける使い方は正当なので、代入に ! を付けて警告を抑止する）
            var fieldIsNullable = field.IsNullable ?? binding.IsNullable;
            var isReference =
                binding.ValueObjectClassName is not null || binding.IsUnderlyingReferenceType;

            if (!fieldIsNullable && binding.IsNullable && !isReference)
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Query_ProjectionFieldNotNullOverride,
                            query.Name,
                            field.Name,
                            // 利用者が図で見る名前（DB の列名）で名指しする（C# のプロパティ名は図に無い）
                            entity.Columns.First(column => column.Id == columnId).Name
                        )
                    )
                );
                return null;
            }

            var suppression = !fieldIsNullable && binding.IsNullable ? "!" : string.Empty;
            assignments.Add($"{field.Name} = {lambdaVar}.{binding.PropertyName}{suppression}");
        }

        return $"{lambdaVar} => new {resultTypeName} {{ {string.Join(", ", assignments)} }}";
    }

    /// <summary>構造規則の違反をエラー診断として積む（文言は保存前の検証と同じ <see cref="QueryRuleViolation.Text"/>）</summary>
    private static void AddRuleError(
        ICollection<GenerationDiagnostic> diagnostics,
        QueryRuleViolation violation
    ) => diagnostics.Add(GenerationDiagnostic.Error(violation.Text.Format(null)));
}
