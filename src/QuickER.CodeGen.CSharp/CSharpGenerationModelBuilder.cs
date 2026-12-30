using System.Text;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>ER 図定義からテンプレート用の C# コード生成モデルを構築するビルダー</summary>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>VO キー → 値オブジェクト生成モデルの対応。GenerateValueObjects が OFF のときは空で、VO 化しない</summary>
    private IReadOnlyDictionary<string, CSharpValueObjectModel> _valueObjects =
        new Dictionary<string, CSharpValueObjectModel>();

    /// <summary>
    /// 列 ID → その列が使う VO キーの対応（リレーションの子側は親側のキーを共有する）。
    /// GenerateValueObjects が OFF のときは空
    /// </summary>
    private IReadOnlyDictionary<Guid, string> _valueObjectKeys = new Dictionary<Guid, string>();

    /// <summary>テーブル名・カラム名を C# 識別子へ変換するコンバーター</summary>
    private readonly CSharpNameConverter _nameConverter = NameConverter;

    /// <summary>
    /// 一意制約の合成名に使う識別子の長さの上限（図の対象 DBMS の上限＝生成コードの <c>[UniqueConstraint(Name = …)]</c> を
    /// 対象 DBMS の DDL と同じ名前にする。経路は <see cref="ConstraintNames"/> の XmlDoc）
    /// </summary>
    private IdentifierLengthLimit _identifierLimit = IdentifierLengthLimit.Unlimited;

    /// <summary>
    /// 一意制約の名前（図全体で 1 回だけ決める＝<see cref="ConstraintNames.ResolveUniqueConstraintNames"/>。名前の無い
    /// 制約の合成名がほかの制約とぶつかれば番号つきで、DDL と同じ名前になる）
    /// </summary>
    private IReadOnlyDictionary<UniqueConstraint, string> _uniqueConstraintNames =
        new Dictionary<UniqueConstraint, string>();

    /// <summary>
    /// 外部キーの名前（図全体で 1 回だけ決める＝<see cref="ConstraintNames.ResolveForeignKeyNames"/>。DDL・同期と同じ名前。
    /// 載っていないリレーションは名前を持たない）
    /// </summary>
    private IReadOnlyDictionary<Relationship, string> _foreignKeyNames =
        new Dictionary<Relationship, string>();

    /// <summary>カラム ID → 解決済み C# 型情報。Build 呼び出し時に外部（SQL Server プロバイダ等）から受け取る。
    /// 生成器自体は DB 非依存で、SQL 型のマッピングは行わない</summary>
    private IReadOnlyDictionary<Guid, CSharpTypeInfo> _columnTypes =
        new Dictionary<Guid, CSharpTypeInfo>();

    /// <summary>生成する図（名前付きクエリの Include の判定に表とリレーションを渡す）。Build 呼び出し時に受け取る</summary>
    private ErDiagram _diagram = new();

    /// <summary>生成オプション（式の中で隠れる型を修飾する名前空間を決める）。Build 呼び出し時に受け取る</summary>
    private CodeGenerationOptions _options = new();

    /// <summary>ER 図定義とオプションから生成モデル全体を構築する</summary>
    /// <param name="diagnostics">生成中に検出した警告などを蓄積する出力先</param>
    /// <remarks>
    /// ナビゲーションは全エンティティ分を一度だけ解決し、Entity / EditModel / Mapper の各構築で共有する
    /// （構築ごとに <see cref="ResolveNavigations"/> を呼ぶと、同一リレーションの警告が
    /// エンティティ数 × パス数 回重複し、解決も繰り返される）。
    /// また生成対象として無効なクラス群は構築自体を行わない。
    /// </remarks>
    public CSharpGenerationModel Build(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, CSharpTypeInfo> columnTypes,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics,
        IReadOnlyDictionary<string, CSharpTypeInfo>? queryParameterTypes = null
    )
    {
        // 型マッパーが名前空間を付けて返す型は、出力では global:: から書く
        _columnTypes = columnTypes.ToDictionary(
            pair => pair.Key,
            pair => GlobalTypeNames.Qualify(pair.Value)
        );
        _diagram = diagram;
        _options = options;
        _importedTypeNames = new ImportedTypeNames(options);
        _identifierLimit = IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms);
        _uniqueConstraintNames = ConstraintNames.ResolveUniqueConstraintNames(
            diagram.Entities,
            diagram.Relationships,
            _identifierLimit
        );
        _foreignKeyNames = ConstraintNames.ResolveForeignKeyNames(
            diagram.Entities,
            diagram.Relationships,
            _identifierLimit
        );
        _queryTokenTypes = (
            queryParameterTypes ?? new Dictionary<string, CSharpTypeInfo>()
        ).ToDictionary(
            pair => pair.Key,
            pair => GlobalTypeNames.Qualify(pair.Value),
            StringComparer.Ordinal
        );
        _queryParameterSources = QueryParameterSources.Of(diagram.Entities);
        _queriesByEntity = CollectValidQueries(diagram, _queryParameterSources, diagnostics);
        _queryDtoNames.Clear();
        _nullableResultQueryOperations.Clear();
        _includedParentQueryOperations.Clear();
        _reservedTypeNames = GeneratedTypeNames.Collect(diagram.Entities);

        // ナビゲーション名は Entity / EditModel / Mapper と EF Core の Fluent 構成が共有する（先に 1 回だけ決める）
        _navigationNames = ResolveNavigationNames(diagram);
        var navigationsByEntity = ResolveAllNavigations(diagram, diagnostics);
        _valueObjects = BuildValueObjects(diagram, options, diagnostics);

        // シーダーのサンプル値は列の役割（外部キーの参照先・主キーと一意制約の構成列）と行数を先に決めてから組み立てる
        PrepareSampleData(diagram);

        // 同期支援は Repository 契約の生成モデル（インターフェイス名・主キー型）を素材にするため、先に確定させる
        var repositoryClasses = options.GeneratesRepositoryContract
            ? diagram
                .Entities.Select(entity => BuildRepositoryClass(entity, options, diagnostics))
                .Where(repository => repository is not null)
                .Cast<CSharpRepositoryModel>()
                .ToList()
            : [];

        var syncTables = BuildSyncTables(diagram, options, repositoryClasses);

        // Entity は全カテゴリの前提のため常に生成する（EF Core の構成も、Ignore する基底のメンバーを決めるのに読む）
        var entityClasses = diagram
            .Entities.Select(entity =>
                BuildEntityClass(entity, navigationsByEntity[entity.Id], options, diagnostics)
            )
            .ToList();

        var model = new CSharpGenerationModel
        {
            // API リファレンス（.g.md）の見出しに使う。既定値の規則は計画と共有する
            NamespaceName = GeneratedFilePlanner.ResolveRootNamespace(options),
            EntityClasses = entityClasses,
            EditModelClasses = options.GenerateEditModels
                ? diagram
                    .Entities.Select(entity =>
                        BuildEditModelClass(
                            entity,
                            navigationsByEntity[entity.Id],
                            options,
                            diagnostics
                        )
                    )
                    .ToList()
                : [],
            MapperClasses = options.GenerateMappers
                ? diagram
                    .Entities.Select(entity =>
                        BuildMapperClass(entity, navigationsByEntity[entity.Id], options)
                    )
                    .ToList()
                : [],
            // 共通契約（インターフェイス群・SqlQuery・メタデータ等）と各エンティティ用リポジトリインターフェイスは、
            // QuickER の SQL Server 実装（GenerateRepositories）・EF Core 実装（GenerateEfCoreRepositories）・インメモリ実装
            // （GenerateInMemoryRepositories）のいずれかが有効なら必要になる。
            // EF Core・インメモリ単独出力でも各 Repository が I{Entity}Repository を実装するため、モデルを構築しておく
            RepositoryClasses = repositoryClasses,
            ValueObjectClasses = _valueObjects
                .Values.OrderBy(vo => vo.ClassName, StringComparer.Ordinal)
                .ToList(),
            EfCore = BuildEfCoreModel(diagram, entityClasses, options, diagnostics),
            // 同期対象テーブルは「行バージョン列を持ち Repository 契約が生成されるテーブル」で、FK トポロジカル順に並べる
            // （ダウンロードの適用は親→子・削除は子→親でなければ FK 制約に触れるため、順序そのものが生成物の一部）
            SyncTables = syncTables,
            SyncSchemaQualifiedTableNames = ListSyncSchemaQualifiedTableNames(
                diagram,
                options,
                repositoryClasses
            ),
            SyncFlaggedTables = ListSyncFlaggedTables(diagram, options, repositoryClasses),
            SyncReferencesToFlaggedParents = ListSyncReferencesToFlaggedParents(
                diagram,
                options,
                repositoryClasses
            ),
            // グラフ取得糖衣（IncludeGraph）は保存側と同じカスケード閉包を Include ツリーへ写すため、
            // 同じナビゲーション解決結果から静的に組み立てる（オプションなし・契約が出る構成で常時生成）
            IncludeGraphExtensions = BuildIncludeGraphExtensions(
                diagram,
                navigationsByEntity,
                repositoryClasses,
                diagnostics
            ),
        };

        // OpenAPI の変換の表は、出来上がったモデル（エンティティ・値オブジェクト・Repository）と名前付きクエリの結果から作る
        model.OpenApi =
            options.GenerateOpenApi && options.GenerateRemoteServices
                ? BuildOpenApiModel(model, options)
                : CSharpOpenApiModel.Empty;

        // 構築直後のモデルに対し、テンプレートが発行する全メンバー名をシンボル表で突き合わせて
        // 重複（CS0102 でコンパイル不能になる出力）を検出する。ナビゲーション名と EditModel の
        // 派生名はここでしか確定しないため、生成前検証ではなくこの位置で行う
        ValidateGeneratedMemberNames(model, diagnostics);
        ValidateTypeNamesAgainstNamespaces(model, options, diagnostics);

        return model;
    }

    /// <summary>エンティティ定義と解決済みナビゲーションからエンティティクラスの生成モデルを構築する</summary>
    private CSharpClassModel BuildEntityClass(
        Entity entity,
        IReadOnlyList<NavigationInfo> navigations,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var className = _nameConverter.ToEntityClassName(entity.TableName);
        var typeNames = EntityTypeNames(entity, navigations);
        // エンティティ経路のプロパティはシーダー用サンプル式の文脈（"{クラス}.{プロパティ}"）にクラス名が要る
        var properties = entity
            .Columns.Select(column => BuildProperty(column, className, typeNames))
            .ToList();

        // 列由来プロパティ名が基底の表示名メンバー（DisplayName）と衝突する場合は、
        // そのエンティティのみ DefaultDisplayName の override を省略する（生成は完走・警告診断を出す）。
        var hasDisplayNameCollision = properties.Any(property =>
            GeneratedFixedMemberNames.EntityDisplayNameReserved.Contains(property.PropertyName)
        );

        if (hasDisplayNameCollision)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(
                        Strings.CodeGen_Warning_EntityDisplayNameCollision,
                        className,
                        entity.TableName
                    )
                )
            );
        }

        return new CSharpClassModel
        {
            ClassName = className,
            // [Table("...")] へ C# リテラルとして埋め込むためエスケープする（DB 取込では " を含むテーブル名が実在し得る）
            TableName = EscapeNameForCSharpString(entity.TableName),
            // インメモリのシーダーが投入する行数（主キー・一意制約・参照先の行数で上限より減ることがある）
            SampleRowCount = _sampleRowCounts.GetValueOrDefault(entity.Id, MaxSampleRows),
            // 説明が無いときの XmlDoc 定型文へ載せるため、XML としてエスケープした形も持つ
            TableNameXmlDoc = EscapeForXmlDocSummary(entity.TableName),
            // API リファレンス（.g.md）の表セル用は未エスケープのまま（Markdown 側の安全化は EscapeCell の責務）
            TableNameRaw = entity.TableName,
            // [DbTableMeta(Description = "...")] へ C# リテラルとして埋め込むためエスケープする（未エスケープだと " や \ でコンパイル不能になる）
            Description = EscapeForCSharpString(entity.Description),
            DescriptionXmlDoc = EscapeForXmlDocSummary(entity.Description),
            DescriptionRaw = entity.Description,
            // 表示名解決へ渡すテーブルの説明。無指定は null（override を出さず基底のクラス名フォールバックへ委ねる）
            DisplayNameDescription = string.IsNullOrWhiteSpace(entity.Description)
                ? null
                : EscapeForCSharpString(entity.Description),
            HasDisplayNameCollision = hasDisplayNameCollision,
            GeneratedDisplayNamesReference = typeNames.Of("GeneratedDisplayNames"),
            SqlDbTypeReference = typeNames.Of("SqlDbType"),
            Properties = properties,
            Navigations = navigations.Select(BuildEntityNavigation).ToList(),
            // UNIQUE 制約は DB 定義メタ属性と同じ「Entity 側の自己記述」として刻む（実行時の振る舞いは持たない）
            UniqueConstraintAttributesBlock = BuildEntityUniqueConstraintAttributes(entity),
            // 主キーの順序も同じ「Entity 側の自己記述」。C# リバースがこれを読んで順序を復元する
            PrimaryKeyOrderArgument = BuildPrimaryKeyOrderArgument(entity, properties),
            ExcludeFromSync = entity.ExcludeFromSync,
            // 列の読み取り専用インターフェイスは EditModel を生成するときだけ出す（EditModel が無いと共有する相手が無い）
            ColumnsInterfaceName = options.GenerateEditModels
                ? GeneratedTypeNames.ToColumnsInterfaceName(className)
                : string.Empty,
            ColumnsInterfaceMembers = options.GenerateEditModels
                ? BuildColumnsInterfaceMembers(entity, properties, options)
                : [],
        };
    }

    /// <summary>列の読み取り専用インターフェイスのメンバーを、EditModel に載る列（配列と inet の列を除く）から作る</summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="properties"><paramref name="entity"/> の列から作った Entity の生成プロパティ（列と 1 対 1・同じ並び）</param>
    /// <param name="options">生成オプション</param>
    /// <remarks>
    /// 型は EditModel のプロパティと同じ組み立て（<see cref="BuildEditModelProperty"/>）から読む。写しを作ると、EditModel の
    /// 確定値の型を変えたときにインターフェイスだけが取り残され、EditModel が暗黙に実装できなくなる。
    /// </remarks>
    private List<CSharpColumnsInterfaceMemberModel> BuildColumnsInterfaceMembers(
        Entity entity,
        IReadOnlyList<CSharpPropertyModel> properties,
        CodeGenerationOptions options
    ) =>
        entity
            .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
            .Select(column =>
            {
                var property = properties[entity.Columns.IndexOf(column)];
                var editModelProperty = BuildEditModelProperty(column, options);

                return new CSharpColumnsInterfaceMemberModel
                {
                    PropertyName = property.PropertyName,
                    ColumnName = property.ColumnName,
                    TypeName = editModelProperty.TypeName,
                    ColumnNameXmlDoc = property.ColumnNameXmlDoc,
                    DescriptionXmlDoc = editModelProperty.DescriptionXmlDoc,
                    // 参照型は NULL 許容の注釈だけの違いなので Entity のプロパティが暗黙に実装する
                    ImplementedExplicitlyByEntity =
                        !property.IsReferenceType
                        && !string.Equals(
                            property.TypeName,
                            editModelProperty.TypeName,
                            StringComparison.Ordinal
                        ),
                };
            })
            .ToList();

    /// <summary>
    /// 主キーの実効順が列の宣言順と食い違うときに限り、<c>[DbTableMeta]</c> の <c>PrimaryKeyOrder</c> 引数を組み立てる
    /// </summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="properties">
    /// <paramref name="entity"/> の列から作った生成プロパティ（列と 1 対 1・同じ並び）
    /// </param>
    /// <returns>整形済みの名前付き引数。食い違わなければ空文字</returns>
    /// <remarks>
    /// 値は列名でなく<b>プロパティ名</b>で書く＝<c>[UniqueConstraint]</c> の構成列と同じ形で、C# リバースは
    /// 同じ「プロパティ名 → <c>[Column]</c>」の逆写像で解決できる。プロパティ名は C# の識別子なので、
    /// 文字列リテラルとしてのエスケープは要らない。
    /// </remarks>
    private static string BuildPrimaryKeyOrderArgument(
        Entity entity,
        IReadOnlyList<CSharpPropertyModel> properties
    )
    {
        if (entity.GetReorderedPrimaryKeyColumnNames() is null)
        {
            return string.Empty;
        }

        var names = entity
            .GetPrimaryKeyColumnsInOrder()
            .Select(column => $"\"{properties[entity.Columns.IndexOf(column)].PropertyName}\"");

        return $"PrimaryKeyOrder = new[] {{ {string.Join(", ", names)} }}";
    }

    /// <summary>エンティティ定義と解決済みナビゲーションから EditModel クラスの生成モデルを構築する</summary>
    private CSharpEditModelClassModel BuildEditModelClass(
        Entity entity,
        IReadOnlyList<NavigationInfo> navigations,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var className = _nameConverter.ToEditModelClassName(entity.TableName);
        var navigationModels = EditModelNavigations(navigations)
            .Select(BuildEditModelNavigation)
            .ToList();
        var typeNames = EditModelTypeNames(entity, navigationModels);
        var properties = entity
            .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
            .Select(column => BuildEditModelProperty(column, options, typeNames))
            .ToList();
        var hasNonValueObjectProperty = properties.Any(property => !property.IsValueObject);

        // 列由来プロパティ名（確定値・バインディング両方）かナビゲーション名が表示名解決ヘルパ（GetDisplayName）と
        // 衝突する場合は、この EditModel のみ表示名機構を省略し、検証メッセージをプロパティ名で構築する
        // （生成は完走・警告診断を出す）。ナビゲーションは、ヘルパを出す EditModel（値オブジェクトでない列がある）でだけ見る
        var hasDisplayNameCollision =
            properties.Any(property =>
                GeneratedFixedMemberNames.EditModelDisplayNameHelpers.Contains(
                    property.PropertyName
                )
                || GeneratedFixedMemberNames.EditModelDisplayNameHelpers.Contains(
                    property.BindingPropertyName
                )
            )
            || hasNonValueObjectProperty
                && navigationModels.Any(navigation =>
                    GeneratedFixedMemberNames.EditModelDisplayNameHelpers.Contains(
                        navigation.PropertyName
                    )
                );

        if (hasDisplayNameCollision)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(
                        Strings.CodeGen_Warning_EditModelDisplayNameCollision,
                        className,
                        entity.TableName
                    )
                )
            );
        }

        // 各プロパティの検証メッセージへ渡す表示名式を解決する（衝突時は nameof(Prop)）
        properties = properties
            .Select(property =>
                property with
                {
                    DisplayNameExpression = ResolveEditModelDisplayNameExpression(
                        property,
                        hasDisplayNameCollision,
                        typeNames
                    ),
                }
            )
            .ToList();

        var uniquenessBlocks = BuildEditModelUniquenessBlocks(entity, options, typeNames);

        return new CSharpEditModelClassModel
        {
            ClassName = className,
            TableName = entity.TableName,
            // 説明が無いときの XmlDoc 定型文へ載せるため、XML としてエスケープした形も持つ
            TableNameXmlDoc = EscapeForXmlDocSummary(entity.TableName),
            DescriptionXmlDoc = EscapeForXmlDocSummary(entity.Description),
            Properties = properties,
            Navigations = navigationModels,
            HasCascadeNavigations = navigationModels.Any(navigation => navigation.Cascade),
            TypedParentModelTypeName = ResolveTypedParentModelTypeName(navigationModels),
            HasDisplayNameCollision = hasDisplayNameCollision,
            HasNonValueObjectProperty = hasNonValueObjectProperty,
            EditModelBaseCoreReference = typeNames.Of("EditModelBaseCore"),
            EditModelMessagesReference = typeNames.Of("EditModelMessages"),
            GeneratedDisplayNamesReference = typeNames.Of("GeneratedDisplayNames"),
            UniquenessConstraintsBlock = uniquenessBlocks.ConstraintsBlock,
            UniquenessValidationBlock = uniquenessBlocks.ValidationBlock,
            RepositoryFaceName = uniquenessBlocks.RepositoryFaceName,
            HasRepositoryFace = uniquenessBlocks.RepositoryFaceName.Length > 0,
            HasUniqueConstraints = uniquenessBlocks.HasUniqueConstraints,
            ColumnsInterfaceName = GeneratedTypeNames.ToColumnsInterfaceName(
                _nameConverter.ToEntityClassName(entity.TableName)
            ),
        };
    }

    /// <summary>エンティティのクラスの式に書く型の名前</summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="navigations"><paramref name="entity"/> のナビゲーション</param>
    private ExpressionTypeNames EntityTypeNames(
        Entity entity,
        IReadOnlyList<NavigationInfo> navigations
    ) =>
        new(
            _options,
            new HashSet<string>(
                [
                    .. entity.Columns.Select(column => _nameConverter.ToPropertyName(column.Name)),
                    .. navigations.Select(navigation =>
                        BuildEntityNavigation(navigation).PropertyName
                    ),
                    .. GeneratedFixedMemberNames.EntityAndEditModelMembers,
                ],
                StringComparer.Ordinal
            )
        );

    /// <summary>EditModel のクラスの式に書く型の名前</summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="navigations">EditModel に載るナビゲーション</param>
    /// <remarks>
    /// 基底のメンバーも型を隠す（列 <c>try_get_stored</c> の値オブジェクト <c>TryGetStoredValue</c> は、基底のメソッドと同じ名前になる）。
    /// ナビゲーションの裏のフィールドは入れない。フィールドは <c>_</c> と文字で始まり、型の名前が <c>_</c> で始まるのは次が数字のときだけなので、
    /// 同じ名前にならない。
    /// </remarks>
    private ExpressionTypeNames EditModelTypeNames(
        Entity entity,
        IReadOnlyList<CSharpNavigationModel> navigations
    ) =>
        new(
            _options,
            new HashSet<string>(
                [
                    .. entity
                        .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
                        .SelectMany(column =>
                            GeneratedMemberNames.ForEditModelColumn(
                                _nameConverter.ToPropertyName(column.Name)
                            )
                        ),
                    .. navigations.Select(navigation => navigation.PropertyName),
                    .. GeneratedFixedMemberNames.EntityAndEditModelMembers,
                ],
                StringComparer.Ordinal
            )
        );

    /// <summary>
    /// EditModel プロパティの検証メッセージへ渡す表示名の C# 式を解決する。
    /// VO 有効時は VO の静的 <c>DisplayName</c> を参照（VO 側の Customize 上書きが自動反映）、
    /// VO 無効時は列の説明を渡す <c>GetDisplayName</c> ヘルパ経由（<c>GeneratedDisplayNames.Resolve</c>＋<c>CustomizePropertyDisplayName</c> フック）。
    /// 表示名衝突（<paramref name="hasCollision"/>）のときは <c>nameof(Prop)</c> を返す
    /// </summary>
    private string ResolveEditModelDisplayNameExpression(
        CSharpEditModelPropertyModel property,
        bool hasCollision,
        ExpressionTypeNames typeNames
    )
    {
        // VO 有効時は VO 側の DisplayName を参照する（衝突は EditModel ヘルパの話で VO には無関係のため優先）
        if (property.IsValueObject)
        {
            return $"{typeNames.OfValueObject(property.ValueObjectClassName)}.DisplayName";
        }

        // 衝突時はヘルパを生成しないため、プロパティ名をそのまま渡す（メッセージは変わらない）
        if (hasCollision)
        {
            return $"nameof({property.PropertyName})";
        }

        // 既定表示名の解決はヘルパ（GeneratedDisplayNames.Resolve）へ委ね、説明の有無だけを渡す
        var description = property.DisplayNameDescription is null
            ? "null"
            : $"\"{property.DisplayNameDescription}\"";
        return $"GetDisplayName(nameof({property.PropertyName}), {description})";
    }

    /// <summary>型付き ParentModel を生成できる場合の親 EditModel 型名を解決する（親候補型がちょうど 1 つのときのみ）</summary>
    /// <remarks>
    /// <para>
    /// 親候補は、グラフ保存で自分を所有する親への参照（<see cref="CSharpNavigationModel.IsGraphSaveParent"/>）の参照先型（自己参照なら自分自身の型）。
    /// 親候補型が 2 つ以上になる場合は型付き版を生成せず、基底の EditModelBase? のみとする。
    /// </para>
    /// <para>
    /// 基底の <c>ParentModel</c> を設定するのは親の EditModel のカスケードの子コレクション・単一子だけで、
    /// グラフ保存の対象にしない印のあるリレーションの子方向は EditModel に載らない。だから印のある関係の親（マスタ参照など）は
    /// 数えない。数えると、所有する親が 1 つでもマスタ参照を持つ子に型付き版が出ず、印のある関係だけを親に持つ子には
    /// 常に null の型付き版が出る。
    /// </para>
    /// </remarks>
    private static string? ResolveTypedParentModelTypeName(
        IReadOnlyList<CSharpNavigationModel> navigationModels
    )
    {
        var parentTypeNames = navigationModels
            .Where(navigation => navigation.IsGraphSaveParent)
            .Select(navigation => navigation.TypeName)
            .ToHashSet(StringComparer.Ordinal);

        return parentTypeNames.Count == 1 ? parentTypeNames.First() : null;
    }

    /// <summary>エンティティ定義と解決済みナビゲーションから Entity ↔ EditModel 変換 Mapper の生成モデルを構築する</summary>
    private CSharpMapperModel BuildMapperClass(
        Entity entity,
        IReadOnlyList<NavigationInfo> navigations,
        CodeGenerationOptions options
    )
    {
        var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
        var editModelClassName = _nameConverter.ToEditModelClassName(entity.TableName);
        var mapperClassName = _nameConverter.ToMapperClassName(entity.TableName);

        var scalarProperties = entity
            .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
            .Select(column =>
            {
                var property = BuildProperty(column);
                var editModelProperty = BuildEditModelProperty(column, options);
                // ロードは Entity の確定値を EditModel の確定値へ直接代入する（文字列往復なし＝無損失）。
                // EditModel 側の確定値は常に NULL 許容なので、Entity 側が非 NULL でもそのまま代入できる
                return new CSharpMappingPropertyPair
                {
                    PropertyName = property.PropertyName,
                    // 削除行の列コピーで主キーだけ Required を維持するための判定材料（モデル定義側の remarks を参照）
                    IsPrimaryKey = property.IsPrimaryKey,
                    EntityTypeName = property.TypeName,
                    EditModelTypeName = editModelProperty.TypeName,
                    EditModelIsNullable = editModelProperty.IsNullable,
                    // 「入力があるときだけ代入」の 3 種で Nullable<T> → 非 NULL の値型の取り出しが要るか。
                    // 参照型は同条件でも .Value を持たない（is not null のフロー解析で素の代入が通る）
                    NullableValueNeedsUnwrap =
                        editModelProperty.IsNullable
                        && !editModelProperty.IsReferenceType
                        && !string.Equals(
                            property.TypeName,
                            editModelProperty.TypeName,
                            StringComparison.Ordinal
                        ),
                    IsBinary = editModelProperty.IsBinary,
                    EditModelLoadExpression = BuildEditModelLoadExpression(
                        property.PropertyName,
                        editModelProperty
                    ),
                    // DB 採番の行バージョン列は「入力があるときだけ代入」へ倒す（未入力を欠落として例外にしない）
                    IsRowVersion = editModelProperty.IsRowVersion,
                    // 計算列・生成列も同じく「入力があるときだけ代入」へ倒す（DB が式から作るため未入力が正常）
                    IsComputed = editModelProperty.IsComputed,
                    // 主キーでない ID 列も同じく「入力があるときだけ代入」へ倒す（DB が採番するため未入力が正常）
                    IsIdentity = editModelProperty.IsIdentity,
                    // 除外された無制限バイナリ列も同じく「入力があるときだけ代入」へ倒す。
                    // 通常フェッチでは SELECT されず未取得状態のままなので、未入力を欠落として例外にすると
                    // 「取得 → 通常列だけ編集 → 保存」の往復が成立しない
                    IsExcludedUnboundedBinary = editModelProperty.IsExcludedUnboundedBinary,
                };
            })
            .ToList();

        return new CSharpMapperModel
        {
            ClassName = mapperClassName,
            EntityClassName = entityClassName,
            EditModelClassName = editModelClassName,
            ScalarProperties = scalarProperties,
            NavigationProperties = EditModelNavigations(navigations)
                .Select(BuildMapperNavigation)
                .ToList(),
            DisplayKeyPropertyName = DisplayKeyColumn(entity) is { } keyColumn
                ? _nameConverter.ToPropertyName(keyColumn.Name)
                : null,
        };
    }

    /// <summary>Entity → EditModel のロードで確定値へ代入する式を組み立てる（バイナリ列だけ防御的コピーを挟む）</summary>
    /// <remarks>
    /// <para>
    /// <c>byte[]</c> は参照型なので素の代入だと Entity と EditModel が同じ配列を指し、EditModel 側の書き換えが
    /// ロード元のエンティティへ黙って波及する（無損失ロード＝確定値の直接代入にした副作用）。値オブジェクト列は
    /// VO 自身が配列を複製しない契約のため、写した配列から VO を作り直す（VO の Create 契約は変えない）。
    /// </para>
    /// <para>
    /// 新しい行（Added の Entity）では、値オブジェクトでない文字列の空文字列とバイナリの空配列を未入力（null）として読む。
    /// NOT NULL の列の初期化子（<c>string.Empty</c> / 空配列）や OnEntityCreated のフックが入れた空の値を入力済みと
    /// 数えると、何も入力していない新しい行が必須の検査を素通りして空の値で保存され、兄弟の重複も空の値どうしで報告される。
    /// 画面で入力して消した空欄が null になるのと同じ規則で、NULL 許容の列も同じに扱う。既存の行の空の値は保存されている値
    /// なのでそのまま読む。除外した無制限バイナリ列の空配列は、空で INSERT してから Stream で書く 2 段の書き込みのための
    /// 値なので未入力にしない。行バージョン列は DB が採番するので読み方を変えない
    /// （Mapper は入力があるときだけ書き戻すので、どちらでも同じ）。
    /// </para>
    /// </remarks>
    private static string BuildEditModelLoadExpression(
        string propertyName,
        CSharpEditModelPropertyModel editModelProperty
    )
    {
        if (!editModelProperty.IsBinary)
        {
            return
                !editModelProperty.IsValueObject
                && string.Equals(
                    editModelProperty.TypeName.TrimEnd('?'),
                    "string",
                    StringComparison.Ordinal
                )
                ? $"((EntityBaseCore)entity).IsAdded && entity.{propertyName} is \"\" ? null : entity.{propertyName}"
                : $"entity.{propertyName}";
        }

        // 値オブジェクトは基底の CopyValue()（配列を写した同値の VO を返す）で複製する。
        // VO クラス名を書かないので、分割生成で Mapper ファイルが値オブジェクト名前空間へ依存せずに済む
        if (editModelProperty.IsValueObject)
        {
            return $"entity.{propertyName}?.CopyValue()";
        }

        return editModelProperty.IsExcludedUnboundedBinary || editModelProperty.IsRowVersion
            ? $"(byte[]?)entity.{propertyName}?.Clone()"
            : $"((EntityBaseCore)entity).IsAdded && entity.{propertyName} is [] ? null : (byte[]?)entity.{propertyName}?.Clone()";
    }

    /// <summary>
    /// Entity クラス名から Repository の名前の幹（<c>I{幹}Repository</c> / <c>{幹}Repository</c> / リモートのルート名）を作る
    /// （末尾の <c>Entity</c> を外す）
    /// </summary>
    private static string ToRepositoryName(string entityClassName) =>
        GeneratedTypeNames.ToRepositoryName(entityClassName);

    /// <summary>エンティティ定義から Repository の生成モデルを構築する</summary>
    /// <returns>単一主キーを持たないテーブルは対象外として null を返す</returns>
    private CSharpRepositoryModel? BuildRepositoryClass(
        Entity entity,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var keyColumn = entity.Columns.Where(column => column.IsPrimaryKey).ToList();

        // Repository は単一主キーを前提とするため、複合・主キーなしのテーブルはスキップする
        // （同じ規則を EditModel 側の ValidateUniquenessAsync 生成判定と共有する＝HasSinglePrimaryKey）
        if (!RepositoryEntity.HasSinglePrimaryKey(entity))
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(Strings.CodeGen_Warning_RepositorySingleKeyOnly, entity.TableName)
                )
            );
            WarnQueriesWithoutRepository(entity, diagnostics);
            return null;
        }

        var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
        var repositoryName = ToRepositoryName(entityClassName);
        var keyTypeName = BuildProperty(keyColumn[0]).TypeName.TrimEnd('?');
        var queryBlocks = BuildQueryBlocks(entity, repositoryName, options, diagnostics);
        var binaryStreamBlocks = BuildBinaryStreamBlocks(
            entity,
            entityClassName,
            repositoryName,
            keyTypeName,
            options
        );
        var uniquenessBlocks = BuildUniquenessBlocks(
            entity,
            entityClassName,
            repositoryName,
            options
        );
        var referenceBlocks = BuildReferenceBlocks(
            entity,
            entityClassName,
            repositoryName,
            options,
            diagnostics
        );

        return new CSharpRepositoryModel
        {
            InterfaceName = $"I{repositoryName}Repository",
            RemoteInterfaceName = $"I{repositoryName}RemoteRepository",
            ClassName = $"{repositoryName}Repository",
            EntityClassName = entityClassName,
            KeyTypeName = keyTypeName,
            QueryInterfaceBlock = queryBlocks.InterfaceBlock,
            QuerySharedImplBlock = queryBlocks.SharedImplBlock,
            QueryImplBlocksByDialect = queryBlocks.ImplBlocksByDialect,
            QueryDtoBlock = queryBlocks.DtoBlock,
            RemoteClientClassName = $"Http{repositoryName}RemoteRepository",
            RemoteRouteName = repositoryName,
            QueryRemoteClientBlock = queryBlocks.RemoteClientBlock,
            QueryRemoteServerBlock = queryBlocks.RemoteServerBlock,
            QueryRemoteServerRecordsBlock = queryBlocks.RemoteServerRecordsBlock,
            BinaryStreamContractBlock = binaryStreamBlocks.ContractBlock,
            BinaryStreamThinImplBlock = binaryStreamBlocks.ThinImplBlock,
            BinaryStreamEfImplBlock = binaryStreamBlocks.EfImplBlock,
            BinaryStreamFileExtensionsBlock = binaryStreamBlocks.FileExtensionsBlock,
            BinaryStreamRemoteClientBlock = binaryStreamBlocks.RemoteClientBlock,
            BinaryStreamRemoteServerBlock = binaryStreamBlocks.RemoteServerBlock,
            UniquenessConstraintsClassBlock = uniquenessBlocks.ConstraintsClassBlock,
            UniquenessBindingBlock = uniquenessBlocks.BindingBlock,
            ReferenceChecksClassBlock = referenceBlocks.ChecksClassBlock,
            ReferenceBindingBlock = referenceBlocks.BindingBlock,
        };
    }

    /// <summary>
    /// Repository を作らない表に定義された名前付きクエリを、1 件ずつ警告で名指しする（クエリは生成しない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 名前付きクエリは表の Repository のメソッドとして出るので、Repository を作らない表（主キーが 1 列でない）の
    /// クエリは生成されない。表の警告だけでは利用者がクエリの消えたことに気づけないので、クエリを飛ばすほかの警告
    /// （参照の切れ・生 SQL の未宣言など）と同じく「クエリ 1 件＝診断 1 件」で名指しする。生成は止めない。
    /// </para>
    /// <para>
    /// 対象は参照の検証を通った有効なクエリだけ（参照の切れたクエリは <c>CollectValidQueries</c> が別の警告で名指し済み）。
    /// 呼ぶのは Repository 契約を生成する構成で表の警告を出したときだけで、表の警告と条件を揃える
    /// （契約を生成しない構成ではどの表にも Repository が無く、構成として Repository を作らないことを選んでいる）。
    /// </para>
    /// </remarks>
    private void WarnQueriesWithoutRepository(
        Entity entity,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        if (!_queriesByEntity.TryGetValue(entity.Id, out var queries))
        {
            return;
        }

        foreach (var query in queries)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(
                        Strings.CodeGen_Query_SkippedWithoutRepository,
                        query.Name,
                        entity.TableName
                    )
                )
            );
        }
    }

    /// <summary>
    /// 書き込みから外す ID 列か（<see cref="Column.IsIdentity"/> かつ主キーでない列）を判定する
    /// </summary>
    /// <remarks>
    /// <c>[IdentityColumn]</c> の付与・EF Core の <c>ValueGeneratedOnAddOrUpdate</c>・EditModel の必須除外は
    /// すべてこの判定に従う。主キーの ID 列は生成 Repository がアプリ側でキーを書く前提のため外さない
    /// （書き込みを拒む DB では挿入が失敗するので、生成時に警告で知らせる）。
    /// </remarks>
    /// <param name="column">対象のカラム定義</param>
    /// <returns>書き込みから外す ID 列なら <c>true</c></returns>
    internal static bool IsWriteExcludedIdentity(Column column) =>
        column.IsIdentity && !column.IsPrimaryKey;

    /// <summary>カラム定義からエンティティのスカラープロパティ生成モデルを構築する</summary>
    /// <param name="column">対象のカラム定義</param>
    /// <param name="entityClassName">
    /// エンティティクラス名（シーダー用サンプル式の失敗文脈 <c>"{クラス}.{プロパティ}"</c> に使う）。
    /// エンティティ本体の構築経路だけが渡し、キー型解決など SampleValueExpression を使わない経路は省略でよい
    /// </param>
    /// <param name="typeNames">
    /// 初期化子の式に書く型の名前。エンティティ本体の構築経路だけが渡し、初期化子を使わない経路は省略でよい
    /// </param>
    private CSharpPropertyModel BuildProperty(
        Column column,
        string? entityClassName = null,
        ExpressionTypeNames? typeNames = null
    )
    {
        var typeInfo = _columnTypes[column.Id];
        var valueObject = ResolveValueObject(column);

        // 値オブジェクト生成時は列の C# 型を VO 型へ置き換える（VO は参照型）。
        var typeName = valueObject?.ClassName ?? typeInfo.TypeName;
        var isReferenceType = valueObject is not null || typeInfo.IsReferenceType;

        // NULL 許容列は型へ ? を付与する。値型は Nullable<T>、参照型（string / byte[] / VO）は nullable 注釈となる。
        // 非 NULL の string / byte[] は ? を付けず、後段の初期化子で空既定値を与えて CS8618 を回避する
        if (column.IsNullable)
        {
            typeName += "?";
        }

        return new CSharpPropertyModel
        {
            PropertyName = _nameConverter.ToPropertyName(column.Name),
            // [Column("...")] へ C# リテラルとして埋め込むためエスケープする（DB 取込では " を含む列名が実在し得る）
            ColumnName = EscapeNameForCSharpString(column.Name),
            // 説明が無いときの XmlDoc 定型文へ載せるため、XML としてエスケープした形も持つ
            ColumnNameXmlDoc = EscapeForXmlDocSummary(column.Name),
            TypeName = typeName,
            IsNullable = column.IsNullable,
            IsReferenceType = isReferenceType,
            IsPrimaryKey = column.IsPrimaryKey,
            IsForeignKey = column.IsForeignKey,
            // VO は [MaxLength] を出さない（長さ検証は VO 内部で行う。非 string 型に [MaxLength] を付けない安全策にもなる）
            MaxLength = valueObject is not null ? null : typeInfo.MaxLength,
            // [SqlColumnType] の Precision/Scale に載せる DB カラムのメタ情報。VO 抑制なしの生値。decimal は precision 指定時に scale 既定 0
            FacetPrecision = typeInfo.Precision,
            FacetScale = typeInfo.Precision is not null ? typeInfo.Scale ?? 0 : null,
            // SQL パラメータ型明示化（[SqlColumnType]）用。VO 有無に関わらず DB 由来の生値を載せる（束縛は素値へ開いてから）
            SqlDbTypeName = typeInfo.SqlDbTypeName,
            SqlDeclaredLength = typeInfo.SqlDeclaredLength,
            // [SqlColumnType] の Scale に載せる小数秒の桁（SqlBulkCopy へ渡す値をこの桁へ丸める。VO 有無に関わらず DB 由来の生値）
            SqlFractionalSecondsScale = typeInfo.SqlFractionalSecondsScale,
            // 無制限バイナリ列のマーカー（[UnboundedBinaryColumn] 付与判定用）。付与可否はテンプレート側の
            // グローバル変数（exclude_unbounded_binary）で制御するため、ここでは options 条件を掛けず常時転記する
            IsUnboundedBinary = typeInfo.IsUnboundedBinary,
            // store-generated 列（rowversion / timestamp 等）のマーカー（[StoreGeneratedColumn] 付与判定用）。
            // バグ修正のため付与はオプション非依存・常時（is_row_version 自体が判定材料）
            IsRowVersion = typeInfo.IsRowVersion,
            // 計算列・生成列のマーカー（[ComputedColumn] 付与判定用）。列自身の事実なのでオプション・方言に依らず常時転記する
            IsComputed = column.IsComputed,
            // 主キーでない ID 列のマーカー（[IdentityColumn] 付与判定用）。計算列と同じく常時転記する
            IsIdentity = IsWriteExcludedIdentity(column),
            // DB 定義メタ属性（[DbColumnMeta]）用。方言中立トークンと列の説明（型解決とは独立にモデルから引く）
            CanonicalTypeToken = typeInfo.CanonicalTypeToken,
            // 中立トークンでは綴りが復元できない列だけに載る元の型表記。C# リテラルとして埋め込むためエスケープする
            VerbatimDbType = typeInfo.VerbatimDbType is { } verbatim
                ? EscapeForCSharpString(verbatim)
                : null,
            // [DbColumnMeta(..., Description = "...")] へ C# リテラルとして埋め込むためエスケープする（未エスケープだと " や \ でコンパイル不能になる）
            Description = EscapeForCSharpString(column.Description),
            DescriptionXmlDoc = EscapeForXmlDocSummary(column.Description),
            // API リファレンス（.g.md）の表セル用は未エスケープのまま（Markdown 側の安全化は EscapeCell の責務）
            DescriptionRaw = column.Description,
            // 非 NULL の VO は妥当な空既定値を作れないため null! でロード前提を表明（NULL 許容 VO は初期化不要）
            Initializer = valueObject is not null
                ? (column.IsNullable ? string.Empty : " = null!;")
                : BuildEntityInitializer(
                    typeName,
                    column.IsNullable,
                    typeInfo,
                    typeNames?.Of("Array") ?? "Array"
                ),
            // インメモリ Repository のシーダー用の決定的サンプル値式
            SampleValueExpression = BuildSampleValueExpression(
                column,
                typeInfo,
                valueObject,
                entityClassName
            ),
        };
    }

    /// <summary>
    /// その列を EditModel・Mapper・値オブジェクトの対象外にするか（<see cref="CSharpTypeInfo.IsExcludedFromEditModel"/>）
    /// </summary>
    /// <remarks>
    /// 対象は配列列（PostgreSQL の <c>integer[]</c> 等）と、テキスト入力で扱えない型の列（PostgreSQL の <c>inet</c>）。
    /// EditModel は 1 列＝1 テキスト入力の投影で、配列を表す記法が無く、<c>IPAddress</c> のような参照型は入力文字列を
    /// そのまま代入する形になる（どちらもコンパイルできない）。Entity のプロパティ・EF Core・インメモリ・リモート転送では
    /// 通常どおり扱う。外した列は生成時 Info（<c>CodeGen_Info_ArrayColumnsNotEditable</c> /
    /// <c>CodeGen_Info_TextInputUnsupportedColumns</c>）で名指しする。
    /// </remarks>
    private bool IsExcludedFromEditModelColumn(Column column) =>
        _columnTypes.TryGetValue(column.Id, out var typeInfo) && typeInfo.IsExcludedFromEditModel;

    /// <summary>カラム定義から EditModel のプロパティ生成モデルを構築する</summary>
    /// <remarks>
    /// EditModel は入力途中の不正値も保持するため、値型・文字列・バイナリは原則 NULL 許容とし、
    /// 確定値プロパティと UI バインディング用文字列プロパティの両方の情報を組み立てる。
    /// </remarks>
    /// <param name="column">対象のカラム定義</param>
    /// <param name="options">生成オプション</param>
    /// <param name="typeNames">
    /// 文字列へ戻す式に書く型の名前。EditModel 本体の構築経路だけが渡し、プロパティの名前と型だけを読む経路は省略でよい
    /// </param>
    private CSharpEditModelPropertyModel BuildEditModelProperty(
        Column column,
        CodeGenerationOptions options,
        ExpressionTypeNames? typeNames = null
    )
    {
        var typeInfo = _columnTypes[column.Id];
        var valueObject = ResolveValueObject(column);

        if (valueObject is not null)
        {
            return BuildValueObjectEditModelProperty(column, valueObject, options, typeNames);
        }

        var typeName = typeInfo.TypeName;

        var isBytes = typeName == "byte[]";
        var editModelIsNullable =
            column.IsNullable || !typeInfo.IsReferenceType || typeName == "string" || isBytes;

        // 値型・参照型を問わず、EditModel が NULL 許容にする列は型名へ ? を付ける（入力途中の未確定値を保持するため）
        if (editModelIsNullable)
        {
            typeName += "?";
        }

        var propertyName = _nameConverter.ToPropertyName(column.Name);
        var fieldName = ToFieldName(propertyName);
        var bindingPropertyName = ToBindingPropertyName(propertyName);
        var bindingFieldName = ToFieldName(bindingPropertyName);

        var needsParse = !typeInfo.IsReferenceType && !isBytes;
        var parseTypeName = needsParse ? typeName.TrimEnd('?') : string.Empty;

        var bindingFieldInitializer = "string.Empty";

        // 除外された無制限バイナリ列（オプション ON かつ無制限バイナリ）は通常フェッチで未取得のまま届くため、
        // 行バージョン列と同じく「必須にしない・入力があるときだけ実体へ書く」規則を適用する
        var isExcludedUnboundedBinary =
            options.ExcludeUnboundedBinaryColumns && typeInfo.IsUnboundedBinary;

        return new CSharpEditModelPropertyModel
        {
            PropertyName = propertyName,
            ColumnName = column.Name,
            // 表示名解決へ渡す列の説明。無指定は null（ヘルパ側でプロパティ名へフォールバックする）
            DisplayNameDescription = string.IsNullOrWhiteSpace(column.Description)
                ? null
                : EscapeForCSharpString(column.Description),
            DescriptionXmlDoc = EscapeForXmlDocSummary(column.Description),
            TypeName = typeName,
            FieldName = fieldName,
            BindingPropertyName = bindingPropertyName,
            BindingFieldName = bindingFieldName,
            NeedsParse = needsParse,
            ParseTypeName = parseTypeName,
            BindingFieldInitializer = bindingFieldInitializer,
            IsNullable = editModelIsNullable,
            IsReferenceType = typeInfo.IsReferenceType,
            IsBinary = isBytes,
            // Entity 側が非 NULL（必須）で EditModel 側は入力途中を許容して NULL 許容にした項目を必須とみなす。
            // ただし行バージョン列は DB が採番するため非 NULL でも入力必須にしない（新規行は未入力が正常）。
            // 計算列・生成列も同じく非 NULL でも入力必須にしない（DB が式から作るため未入力が正常）。
            // 主キーでない ID 列も同じく非 NULL でも入力必須にしない（DB が採番するため未入力が正常）。
            // 除外された無制限バイナリ列も同じく非 NULL でも入力必須にしない（通常フェッチでは未取得が正常）
            IsRequired =
                editModelIsNullable
                && !column.IsNullable
                && !typeInfo.IsRowVersion
                && !column.IsComputed
                && !IsWriteExcludedIdentity(column)
                && !isExcludedUnboundedBinary,
            IsPrimaryKey = column.IsPrimaryKey,
            IsRowVersion = typeInfo.IsRowVersion,
            IsComputed = column.IsComputed,
            IsIdentity = IsWriteExcludedIdentity(column),
            IsExcludedUnboundedBinary = isExcludedUnboundedBinary,
            // NOT NULL の除外列だけは新規行（Added）で必須にする。未入力のまま INSERT すると DB の
            // NOT NULL 違反で必ず落ちるため、行が DB に無い間だけ画面で止める（rowversion 列は
            // 無制限バイナリ判定が偽なのでここには入らない）
            IsRequiredWhenAdded = isExcludedUnboundedBinary && !column.IsNullable,
            ToInputExpression = BuildBindingExpression(
                "model." + propertyName,
                isBytes,
                typeInfo,
                typeNames?.Of("Convert") ?? "Convert",
                typeNames?.Of("EditModelInputFormat") ?? "EditModelInputFormat"
            ),
        };
    }

    /// <summary>確定値から UI バインディング文字列へ戻す式を生成する（バイナリは Base64 化・日付のみ列は短い日付書式）</summary>
    /// <remarks>
    /// <para>
    /// 日付のみの列（SQL の <c>date</c>）は既定の <c>ToString()</c> だと時刻部 "0:00:00" が常に付いて画面に出るため、
    /// カルチャ依存の短い日付書式（"d"）で導出する。入力側は無変更で往復する（<c>DateTime.TryParse</c> は
    /// 日付のみの文字列をそのまま受ける）。
    /// </para>
    /// <para>
    /// 秒未満を持ち得る型（<c>DateTime</c> / <c>DateTimeOffset</c> / <c>TimeSpan</c> / <c>TimeOnly</c>）は固定 infra の
    /// <c>EditModelInputFormat.Format</c> へ委ねる。カルチャ既定の書式は秒未満を落とすため、そのまま表示すると
    /// 「同じ行の別の列を編集しただけで切り捨てた値が確定値へ戻る」（バインド setter は入力文字列から確定値を作り直す）。
    /// 秒未満がゼロの値は従来と同一文字列を返すため、既存の画面表示は変わらない。
    /// </para>
    /// </remarks>
    /// <param name="valueAccess">確定値を読む式（列テーブルのラムダ本体になるため <c>model.{プロパティ}</c> の形で渡す）</param>
    /// <param name="isBinary">バイナリ列かどうか</param>
    /// <param name="typeInfo">列の解決済み C# 型情報（日付のみ判定・秒未満を持ち得る型の判定に使う）</param>
    /// <param name="convertType">式に書く <c>Convert</c> の名前（<see cref="ExpressionTypeNames"/>）</param>
    /// <param name="inputFormatType">式に書く <c>EditModelInputFormat</c> の名前（<see cref="ExpressionTypeNames"/>）</param>
    private static string BuildBindingExpression(
        string valueAccess,
        bool isBinary,
        CSharpTypeInfo typeInfo,
        string convertType,
        string inputFormatType
    )
    {
        if (isBinary)
        {
            return $"{valueAccess} is null ? string.Empty : {convertType}.ToBase64String({valueAccess})";
        }

        if (IsDateOnly(typeInfo))
        {
            return $"{valueAccess}?.ToString(\"d\") ?? string.Empty";
        }

        if (HasSubSecondPart(typeInfo))
        {
            return $"{inputFormatType}.Format({valueAccess})";
        }

        return $"{valueAccess}?.ToString() ?? string.Empty";
    }

    /// <summary>秒未満（1 秒より細かい端数）を持ち得る C# 型かどうかを判定する</summary>
    /// <remarks>
    /// 判定は解決済みの C# 型名だけで行う（方言の型表記は見ない＝生成器の DB 非依存を保つ）。日付のみの列は
    /// <see cref="IsDateOnly"/> が先に引き当てるため、ここへは落ちてこない。
    /// </remarks>
    private static bool HasSubSecondPart(CSharpTypeInfo typeInfo) =>
        typeInfo.TypeName is "DateTime" or "DateTimeOffset" or "TimeSpan" or "TimeOnly";

    /// <summary>日付のみ（時刻部を持たない）の列かどうかを判定する</summary>
    /// <remarks>
    /// 判定材料は方言中立トークン（<see cref="CSharpTypeInfo.CanonicalTypeToken"/>）の <c>date</c> で、生成器は
    /// DB 非依存を保つため方言の型表記そのものは見ない。トークンが載らない経路（型カタログで解析できない自由記述型・
    /// トークン付加を通していない呼び出し）では false ＝日付のみ扱いをせず既定書式で表示する。
    /// </remarks>
    private static bool IsDateOnly(CSharpTypeInfo typeInfo) =>
        typeInfo.TypeName == "DateTime"
        && string.Equals(typeInfo.CanonicalTypeToken, "date", StringComparison.Ordinal);

    /// <summary>非 NULL の string / byte[] プロパティに対する空既定値の初期化子を生成する</summary>
    /// <param name="typeName">プロパティの C# の型</param>
    /// <param name="isNullable">列が NULL を許すか</param>
    /// <param name="typeInfo">列の解決済み C# 型情報</param>
    /// <param name="arrayType">式に書く <c>Array</c> の名前（<see cref="ExpressionTypeNames"/>）</param>
    private static string BuildEntityInitializer(
        string typeName,
        bool isNullable,
        CSharpTypeInfo typeInfo,
        string arrayType
    )
    {
        if (typeName == "string" && !isNullable)
        {
            return " = string.Empty;";
        }

        if (typeName == "byte[]" && !isNullable)
        {
            return $" = {arrayType}.Empty<byte>();";
        }

        // 配列列（integer[] 等）も NOT NULL なら空配列で始める。EditModel に載らない列なので、
        // EditModel から組み立てた Entity を挿入するときに null のまま DB の NOT NULL 違反へ行かせない
        if (!isNullable && typeName.EndsWith("[]", StringComparison.Ordinal))
        {
            return $" = {arrayType}.Empty<{typeName[..^2]}>();";
        }

        // テキスト入力で扱えない参照型（inet＝IPAddress）は妥当な空既定値が無い。非 NULL の VO と同じく null! で
        // ロード前提を表明する（架空のアドレスを既定値にすると、EditModel を経ずに作った行へ黙って入る）
        if (!isNullable && typeInfo.IsTextInputUnsupported && typeInfo.IsReferenceType)
        {
            return " = null!;";
        }

        return string.Empty;
    }

    /// <summary>解決済みナビゲーション情報からエンティティのナビゲーションプロパティ生成モデルを構築する</summary>
    private CSharpNavigationModel BuildEntityNavigation(NavigationInfo nav)
    {
        var targetEntityTypeName = _nameConverter.ToEntityClassName(nav.TargetTableName);
        var xmlDoc = NavigationXmlDoc(nav);
        return new CSharpNavigationModel
        {
            TargetDescriptionXmlDoc = xmlDoc.Description,
            TargetTableNameXmlDoc = xmlDoc.TableName,
            ForeignKeyColumnXmlDoc = xmlDoc.ForeignKeyColumn,
            PropertyName = nav.PropertyName,
            TypeName = targetEntityTypeName,
            IsCollection = nav.IsCollection,
            IsNullable = nav.IsNullable,
            IsParentReference = nav.IsParentReference,
            SelfReferenceForeignKeyColumnName = nav.IsSelfReferenceParent
                ? nav.DependentColumnName
                : null,
            // グラフ保存が辿る子（子方向で印の無いもの）だけをカスケード保存/削除の対象とする。
            // 印のある子方向は Cascade も IsParentReference も偽になり、Include だけが子として読む
            Cascade = nav.IsGraphSaveChild,
            IsLogical = nav.IsLogical,
            IsExcludedFromGraphSave = !nav.IsParentReference && !nav.IsGraphSaveChild,
            DisplayTypeName = nav.IsCollection
                ? $"ICollection<{targetEntityTypeName}>"
                : (nav.IsNullable ? targetEntityTypeName + "?" : targetEntityTypeName),
            Initializer = nav.IsCollection
                ? $" = new List<{targetEntityTypeName}>();"
                : (nav.IsNullable ? string.Empty : " = null!;"),
            // [NavigationReference("親表", "親列", "子表", "子列")] へ C# リテラルとして埋め込むためエスケープする
            PrincipalTableName = EscapeNameForCSharpString(nav.PrincipalTableName),
            PrincipalColumnName = EscapeNameForCSharpString(nav.PrincipalColumnName),
            DependentTableName = EscapeNameForCSharpString(nav.DependentTableName),
            DependentColumnName = EscapeNameForCSharpString(nav.DependentColumnName),
            ForeignKeyMetadataArguments = BuildForeignKeyMetadataArguments(nav),
        };
    }

    /// <summary>
    /// <c>[NavigationReference]</c> へ追記する外部キーメタデータの名前付き引数を組み立てる（既定値のみなら空文字）
    /// </summary>
    /// <remarks>
    /// 制約名は非 <c>null</c> のとき、参照アクションは <see cref="ForeignKeyReferentialAction.NoAction"/> 以外のとき、
    /// <c>IsLogical</c> は論理の外部キーのときだけ出力する（既定値を毎行書かない＝説明なし列で <c>Description</c> を省くのと同じ流儀）。
    /// 参照アクションの値は列挙体名そのまま（方言 SQL 表記ではない）で、C# リバースが同じ列挙体へ復元する。
    /// </remarks>
    private static string BuildForeignKeyMetadataArguments(NavigationInfo nav)
    {
        var arguments = new List<string>();

        if (nav.ConstraintName is { } constraintName && !string.IsNullOrWhiteSpace(constraintName))
        {
            arguments.Add($"ConstraintName = \"{EscapeForCSharpString(constraintName)}\"");
        }

        if (nav.OnDelete != ForeignKeyReferentialAction.NoAction)
        {
            arguments.Add($"OnDelete = \"{nav.OnDelete}\"");
        }

        if (nav.OnUpdate != ForeignKeyReferentialAction.NoAction)
        {
            arguments.Add($"OnUpdate = \"{nav.OnUpdate}\"");
        }

        // 論理の外部キーは DB に作らない印を両側のナビゲーションへ刻む（論理でなければ既定の false を書かない）
        if (nav.IsLogical)
        {
            arguments.Add("IsLogical = true");
        }

        return arguments.Count == 0 ? string.Empty : ", " + string.Join(", ", arguments);
    }

    /// <summary>解決済みナビゲーション情報から EditModel のナビゲーションプロパティ生成モデルを構築する</summary>
    private CSharpNavigationModel BuildEditModelNavigation(NavigationInfo nav)
    {
        var targetEditModelTypeName = _nameConverter.ToEditModelClassName(nav.TargetTableName);

        // 親参照は読み込みがエンティティに親があるときだけ埋め、無ければ null のまま残す。非 NULL 宣言＋ null! で
        // 「初期化済みのふり」をするとコンパイラの NULL 解析が黙るだけなので、NULL 許容で宣言して初期化子も付けない
        // （カスケード親の実体は ParentModel が持つ）
        var declaresNullable = nav.IsNullable || nav.IsParentReference;
        var xmlDoc = NavigationXmlDoc(nav);

        return new CSharpNavigationModel
        {
            TargetDescriptionXmlDoc = xmlDoc.Description,
            TargetTableNameXmlDoc = xmlDoc.TableName,
            ForeignKeyColumnXmlDoc = xmlDoc.ForeignKeyColumn,
            PropertyName = nav.PropertyName,
            TypeName = targetEditModelTypeName,
            IsCollection = nav.IsCollection,
            IsNullable = nav.IsNullable,
            IsParentReference = nav.IsParentReference,
            SelfReferenceForeignKeyColumnName = nav.IsSelfReferenceParent
                ? nav.DependentColumnName
                : null,
            IsGraphSaveParent = nav.IsGraphSaveParent,
            // EditModelNavigations が印のある子方向を外した後なので、親参照でなければグラフ保存が辿る子
            Cascade = nav.IsGraphSaveChild,
            DisplayTypeName = nav.IsCollection
                ? $"EditModelCollection<{targetEditModelTypeName}>"
                : (declaresNullable ? targetEditModelTypeName + "?" : targetEditModelTypeName),
            // どのナビゲーションもバッキングフィールドを持つ（子は所有者のリンクを張り、単数の子と親参照は同じものの代入で通知しない）
            FieldName = ToFieldName(nav.PropertyName),
            Initializer = nav.IsCollection
                ? $" = new EditModelCollection<{targetEditModelTypeName}>();"
                : (declaresNullable ? string.Empty : " = null!;"),
            // C# リテラルへ埋まる名前なので Entity 側と同じ規則でエスケープする
            // （EditModel のナビゲーションに [NavigationReference] は出ない＝載る先は Entity 側の属性引数のみ）
            PrincipalTableName = EscapeNameForCSharpString(nav.PrincipalTableName),
            PrincipalColumnName = EscapeNameForCSharpString(nav.PrincipalColumnName),
            DependentTableName = EscapeNameForCSharpString(nav.DependentTableName),
            DependentColumnName = EscapeNameForCSharpString(nav.DependentColumnName),
        };
    }

    /// <summary>解決済みナビゲーション情報から Mapper が扱うナビゲーションプロパティ生成モデルを構築する</summary>
    private CSharpMapperNavigationModel BuildMapperNavigation(NavigationInfo nav) =>
        new()
        {
            PropertyName = nav.PropertyName,
            EditModelTypeName = _nameConverter.ToEditModelClassName(nav.TargetTableName),
            MapperClassName = _nameConverter.ToMapperClassName(nav.TargetTableName),
            IsCollection = nav.IsCollection,
            IsNullable = nav.IsNullable,
            // グラフ保存が辿る子だけをカスケード変換の対象とし、親をたどる無限再帰を防ぐ
            IsCascade = nav.IsGraphSaveChild,
            PrincipalColumnName = nav.PrincipalColumnName,
            DependentColumnName = nav.DependentColumnName,
            ParentKeyPropertyName = _nameConverter.ToPropertyName(nav.ParentKeyColumnName),
            DependentPropertyName = _nameConverter.ToPropertyName(nav.DependentColumnName),
            PrincipalPropertyName = _nameConverter.ToPropertyName(nav.PrincipalColumnName),
            WritesDisplayParent = nav.IsParentReference && nav.ForeignKeyOnEditModels,
        };

    /// <summary>EditModel と Mapper に載せるナビゲーション（親参照と、グラフ保存が辿る子）</summary>
    /// <remarks>
    /// <para>
    /// グラフ保存の対象にしない印のある子方向は載せない。EditModel は保存の単位（<c>RegisterChildren</c>・<c>CollectChanges</c>）を
    /// カスケードの子だけで組むので、載せると編集した子が保存されないまま確定したように見える。
    /// 印のあるリレーションの子の側の親参照は載せる（親の EditModel の読み込みは保存の閉包と関係しない）。
    /// </para>
    /// </remarks>
    private static IEnumerable<NavigationInfo> EditModelNavigations(
        IEnumerable<NavigationInfo> navigations
    ) =>
        navigations.Where(navigation =>
            navigation.IsParentReference || navigation.IsGraphSaveChild
        );

    /// <summary>ナビゲーション解決の中間結果（生成側の表現に依存しない情報）</summary>
    /// <remarks>
    /// <para>
    /// <c>ConstraintName</c>・<c>OnDelete</c>・<c>OnUpdate</c> は外部キー定義のメタデータ（DDL と同じ正本＝リレーションの値）で、
    /// <c>[NavigationReference]</c> の名前付き引数として双方向ナビの両側へ同値を刻む。<c>ParentKeyColumnName</c> は親参照の
    /// EditModel をまとめる鍵の列（<see cref="ParentKeyColumnName(Entity, Column)"/>）。
    /// </para>
    /// <para>
    /// <c>IsGraphSaveChild</c> はグラフ保存が辿る子か（子方向で、リレーションに <see cref="Relationship.ExcludeFromGraphSave"/> の印が無い）の
    /// 正本で、属性の <c>Cascade</c>・EditModel と Mapper に載せるか・<c>IncludeGraph()</c> の閉包の辺が読む。親参照はいつも偽。
    /// <c>IsGraphSaveParent</c> はその親の側で、グラフ保存で自分を所有する親への参照か（親参照で、リレーションに同じ印が無い）の正本。
    /// 型付き <c>ParentModel</c> の判定が読み、子方向はいつも偽。
    /// <c>IsLogical</c> はリレーションが論理の外部キー（<see cref="Relationship.IsLogical"/>）か。
    /// </para>
    /// <para>
    /// <c>TargetDescription</c> は相手の表の説明（生のまま）で、XmlDoc の summary のラベルになる（<see cref="NavigationXmlDoc"/>）。
    /// </para>
    /// </remarks>
    private sealed record NavigationInfo(
        string PropertyName,
        string TargetTableName,
        string? TargetDescription,
        bool IsCollection,
        bool IsNullable,
        bool IsParentReference,
        bool IsGraphSaveChild,
        bool IsGraphSaveParent,
        bool IsLogical,
        string PrincipalTableName,
        string PrincipalColumnName,
        string DependentTableName,
        string DependentColumnName,
        string? ConstraintName,
        ForeignKeyReferentialAction OnDelete,
        ForeignKeyReferentialAction OnUpdate,
        string ParentKeyColumnName
    )
    {
        /// <summary>この表のナビゲーションの中に、同じ相手の表へのものがほかにもあるか（<see cref="MarkSharedTargetTables"/> が決める）</summary>
        public bool SharesTargetTable { get; init; }

        /// <summary>外部キーの列と親の側の列がどちらも EditModel に載るか（親参照だけが立てる。配列列・inet の列は載らない）</summary>
        public bool ForeignKeyOnEditModels { get; init; }

        /// <summary>自己参照の親参照か（親参照で、相手が自分の表）</summary>
        public bool IsSelfReferenceParent { get; init; }
    }

    /// <summary>診断メッセージ用のリレーション表示名を組み立てる</summary>
    /// <remarks>
    /// 利用者が図の上で対象を特定できるよう「親テーブル → 子テーブル」で表す
    /// （制約名より図上の見た目と直結するため。Guid はそのまま見せない）。
    /// 端点エンティティが解決できない壊れた参照のときだけ、最後の識別手段として Id へフォールバックする。
    /// </remarks>
    private static string DescribeRelationship(ErDiagram diagram, Relationship relationship)
    {
        var source = diagram.Entities.FirstOrDefault(item =>
            item.Id == relationship.SourceEntityId
        );
        var target = diagram.Entities.FirstOrDefault(item =>
            item.Id == relationship.TargetEntityId
        );

        if (source is null || target is null)
        {
            return relationship.Id.ToString();
        }

        return $"{source.TableName} → {target.TableName}";
    }

    /// <summary>全リレーションを一度だけ走査し、エンティティ ID ごとのナビゲーション情報を解決する</summary>
    /// <remarks>
    /// 多対多や参照先・キーが解決できないリレーションは警告を出して生成対象外とする。
    /// 警告はリレーション単位で 1 回だけ追加されるため、従来のような重複は発生しない。
    /// </remarks>
    private Dictionary<Guid, List<NavigationInfo>> ResolveAllNavigations(
        ErDiagram diagram,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var navigationsByEntity = diagram.Entities.ToDictionary(
            entity => entity.Id,
            _ => new List<NavigationInfo>()
        );

        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);

        foreach (var relationship in diagram.Relationships)
        {
            // ナビゲーションを作るかの判定は名前付け・名前付きクエリの Include と共有する（NavigableRelationship）
            var kind = NavigableRelationship.Classify(relationship, entitiesById, out var ends);

            if (kind != NavigableRelationshipKind.Navigable || ends is null)
            {
                var format = kind switch
                {
                    // 多対多は中間テーブルを介する設計のため C# 生成では直接ナビゲーションを作らない
                    NavigableRelationshipKind.ManyToMany =>
                        Strings.CodeGen_Warning_ManyToManySkipped,
                    NavigableRelationshipKind.EndpointMissing =>
                        Strings.CodeGen_Warning_RelationshipTargetNotFound,

                    // 複合外部キー（列ペア 2 組以上）は生成 Repository が単一キー前提のため対象外
                    NavigableRelationshipKind.Composite =>
                        Strings.CodeGen_Warning_RelationshipCompositeSkipped,
                    _ => Strings.CodeGen_Warning_RelationshipKeyUnknown,
                };

                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(format, DescribeRelationship(diagram, relationship))
                    )
                );
                continue;
            }

            var (source, target, principalColumn, dependentColumn) = ends;
            var isCollection = relationship.Type == RelationshipType.OneToMany;
            var navigationNames = _navigationNames[relationship.Id];

            // source 側（親）は子へのナビゲーション（1 対多なら collection）を持つ
            navigationsByEntity[source.Id]
                .Add(
                    new NavigationInfo(
                        PropertyName: navigationNames.Principal,
                        TargetTableName: target.TableName,
                        TargetDescription: target.Description,
                        IsCollection: isCollection,
                        // 1 対 1 の子は行が無くても成立する（本質的に 0..1）ため nullable。
                        // 1 対多はこの方向が IsCollection: true になり IsNullable は使われないため影響しない
                        IsNullable: true,
                        IsParentReference: false,
                        // 印のあるリレーションの子方向は、グラフ保存・IncludeGraph()・EditModel の閉包から外す
                        IsGraphSaveChild: !relationship.ExcludeFromGraphSave,
                        IsGraphSaveParent: false,
                        IsLogical: relationship.IsLogical,
                        PrincipalTableName: source.TableName,
                        PrincipalColumnName: principalColumn.Name,
                        DependentTableName: target.TableName,
                        DependentColumnName: dependentColumn.Name,
                        ConstraintName: relationship.ConstraintName,
                        OnDelete: relationship.OnDelete,
                        OnUpdate: relationship.OnUpdate,
                        // 子へのナビゲーションは親の EditModel を作らないので、鍵の列は使わない
                        ParentKeyColumnName: principalColumn.Name
                    )
                );

            // target 側（子）は親への単一参照ナビゲーションを持つ（自己参照では、子へのナビゲーションと同じ表に並ぶ）
            navigationsByEntity[target.Id]
                .Add(
                    new NavigationInfo(
                        PropertyName: navigationNames.Dependent,
                        TargetTableName: source.TableName,
                        TargetDescription: source.Description,
                        IsCollection: false,
                        IsNullable: dependentColumn.IsNullable,
                        IsParentReference: true,
                        IsGraphSaveChild: false,
                        // 印のあるリレーションの親は子方向が EditModel に載らず、子の ParentModel を設定しない
                        IsGraphSaveParent: !relationship.ExcludeFromGraphSave,
                        IsLogical: relationship.IsLogical,
                        PrincipalTableName: source.TableName,
                        PrincipalColumnName: principalColumn.Name,
                        DependentTableName: target.TableName,
                        DependentColumnName: dependentColumn.Name,
                        ConstraintName: relationship.ConstraintName,
                        OnDelete: relationship.OnDelete,
                        OnUpdate: relationship.OnUpdate,
                        ParentKeyColumnName: ParentKeyColumnName(source, principalColumn)
                    )
                    {
                        // 表示用の変換が外部キーと親の参照先の列を EditModel の確定値で比べるので、両方が EditModel に載るか
                        ForeignKeyOnEditModels =
                            !IsExcludedFromEditModelColumn(dependentColumn)
                            && !IsExcludedFromEditModelColumn(principalColumn),
                        IsSelfReferenceParent = source.Id == target.Id,
                    }
                );
        }

        MarkSharedTargetTables(navigationsByEntity.Values);
        return navigationsByEntity;
    }

    /// <summary>表ごとに、同じ相手の表へのナビゲーションが 2 つ以上あるものへ <see cref="NavigationInfo.SharesTargetTable"/> を立てる</summary>
    /// <remarks>
    /// <para>
    /// 数えるのは Entity に出る全部のナビゲーション（グラフ保存の対象にしない印のある子方向も含む）。EditModel は印のある子方向を
    /// 載せないので 1 つしか見えないことがあるが、同じプロパティの XmlDoc の外部キーの句が Entity と EditModel で割れないよう、
    /// EditModel の側で数え直さない。自己参照の子方向と親参照・2 つの表の間の両方向の関係もここで数える。
    /// </para>
    /// <para>
    /// 句は XmlDoc の summary で、同じ表を指すナビゲーションどうしを外部キーの列で見分けるためのもの
    /// （ナビゲーションの名前が役割名になる条件〔<c>ResolveNavigationNames</c>〕とは別に、この表の中だけで数える）。
    /// </para>
    /// </remarks>
    /// <param name="navigationsByTable">表ごとのナビゲーション</param>
    private static void MarkSharedTargetTables(IEnumerable<List<NavigationInfo>> navigationsByTable)
    {
        foreach (var navigations in navigationsByTable)
        {
            var sharedTargets = navigations
                .GroupBy(navigation => navigation.TargetTableName, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToHashSet(StringComparer.Ordinal);

            for (var index = 0; index < navigations.Count; index++)
            {
                navigations[index] = navigations[index] with
                {
                    SharesTargetTable = sharedTargets.Contains(navigations[index].TargetTableName),
                };
            }
        }
    }

    /// <summary>ナビゲーションの XmlDoc の summary に載せる 3 つの値（相手の表の説明・相手の表の名前・外部キーの列）を XML エスケープして返す</summary>
    /// <remarks>
    /// <para>Entity と EditModel のナビゲーションの生成モデルがどちらもここを通る（同じプロパティの文が割れないため）。</para>
    /// </remarks>
    /// <param name="nav">ナビゲーション</param>
    private static (string Description, string TableName, string ForeignKeyColumn) NavigationXmlDoc(
        NavigationInfo nav
    ) =>
        (
            EscapeForXmlDocSummary(nav.TargetDescription),
            EscapeForXmlDocSummary(nav.TargetTableName),
            nav.SharesTargetTable ? EscapeForXmlDocSummary(nav.DependentColumnName) : string.Empty
        );

    /// <summary>親参照の EditModel を 1 回の読み込みの中でまとめる鍵の列（親の表の主キーが 1 列ならその列、そうでなければ関係の親側の列）</summary>
    /// <remarks>
    /// <para>
    /// 主キーで引くので、同じ親の行を主キーへの関係と一意な列への関係の 2 本で指す行どうしは 1 つの EditModel を共有する。
    /// 鍵には列の名前も入る（<c>LoadParentEditModel</c> の <c>keyName</c>）ので、違う列の値が偶然等しい別の親の行と取り違えない。
    /// </para>
    /// <para>主キーが 1 列でない親は関係の親側の列で引くので、2 本の関係で同じ行を指す行どうしは別々の EditModel になる。</para>
    /// </remarks>
    /// <param name="parent">親の表</param>
    /// <param name="principalColumn">関係の親側の列</param>
    private static string ParentKeyColumnName(Entity parent, Column principalColumn) =>
        RepositoryEntity.HasSinglePrimaryKey(parent)
            ? parent.GetPrimaryKeyColumnsInOrder().Single().Name
            : principalColumn.Name;

    /// <summary>表示用の変換が根と子の Entity をキーでも共有する鍵の列（主キーが 1 列で EditModel に載るならその列、そうでなければ null）</summary>
    /// <remarks>
    /// 親の側の鍵（<see cref="ParentKeyColumnName(Entity, Column)"/>）と同じ主キーの列なので、根として変換した行と、ほかの行の
    /// 親参照がキーで指す同じ行が 1 つの Entity になる。null の表の行は、同じ EditModel の実体どうしだけで共有する。
    /// </remarks>
    /// <param name="entity">表</param>
    private Column? DisplayKeyColumn(Entity entity) =>
        RepositoryEntity.HasSinglePrimaryKey(entity)
        && entity.GetPrimaryKeyColumnsInOrder().Single() is var key
        && !IsExcludedFromEditModelColumn(key)
            ? key
            : null;

    /// <summary>列のプロパティ名から、EditModel のバインディング文字列のプロパティ名を導出する</summary>
    internal static string ToBindingPropertyName(string propertyName) => "Binding" + propertyName;

    /// <summary>プロパティ名から先頭小文字・アンダースコア始まりのフィールド名を導出する</summary>
    internal static string ToFieldName(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return "_field";
        }

        // 逐語的識別子の @ を除いた先頭文字を小文字化し _ を前置する
        var stripped = propertyName.TrimStart('@');
        return "_" + char.ToLowerInvariant(stripped[0]) + stripped[1..];
    }

    /// <summary>XML doc の summary へ説明文を安全に埋め込めるようエスケープする（&amp;/&lt;/&gt; エスケープ、改行は空白 1 つへ畳む）。空・空白のみは空文字列を返す</summary>
    private static string EscapeForXmlDocSummary(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // & は最初にエスケープする（&lt; 等を二重エスケープしないため）
        var escaped = text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        // 改行はすべて空白 1 つへ畳む（summary は 1 行前提）
        return FoldNewLines(escaped);
    }

    /// <summary>
    /// 文字列を C# の通常文字列リテラル（<c>"..."</c>）へ安全に埋め込めるようエスケープする。
    /// バックスラッシュと二重引用符をエスケープし、改行は空白 1 つへ畳む（リテラルは 1 行前提）。
    /// 空・空白のみは空文字列を返す。<c>[DbColumnMeta]</c> / <c>[DbTableMeta]</c> の Description や DisplayName 既定値に共用する
    /// </summary>
    private static string EscapeForCSharpString(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : EscapeCSharpStringCore(text);

    /// <summary>
    /// 図の名前（テーブル名・列名・制約名）を C# の通常文字列リテラルへ安全に埋め込めるようエスケープする
    /// </summary>
    /// <remarks>
    /// 説明用の <see cref="EscapeForCSharpString"/> と違い、<b>空白のみの入力を空文字へ畳まない</b>。
    /// 名前は「空にしてよい値」ではなく、空へ倒すと <c>[Column("")]</c> のように別の名前を名乗る生成物が出る。
    /// 図の名前は GUI の自由入力・DB 取込・DBML/Excel 取込・MCP/AI 経由の任意文字列で、<c>"</c> や <c>\</c> を
    /// 含み得る（DB 取込では実在し得る）。未エスケープだと生成コードがコンパイル不能になる。
    /// </remarks>
    private static string EscapeNameForCSharpString(string? name) =>
        string.IsNullOrEmpty(name) ? string.Empty : EscapeCSharpStringCore(name);

    /// <summary>
    /// 図の名前を C# の<b>補間</b>文字列（<c>$"..."</c>）のリテラル部へ埋め込めるようエスケープする
    /// </summary>
    /// <remarks>
    /// 通常のエスケープに加えて <c>{</c> / <c>}</c> を二重化する。補間文字列では波括弧が式の開始・終了を表すため、
    /// 名前に <c>{</c> が含まれると生成コードが「存在しない識別子の補間」になりコンパイル不能になる。
    /// </remarks>
    private static string EscapeForCSharpInterpolatedString(string? name) =>
        EscapeNameForCSharpString(name).Replace("{", "{{").Replace("}", "}}");

    /// <summary>C# の通常文字列リテラル用のエスケープ本体（改行は空白 1 つへ畳み、ほかはエスケープして書く）</summary>
    /// <remarks>
    /// 改行の畳み込みは <see cref="FoldNewLines"/> と同じ規則（CRLF も空白 1 つ）。改行以外の制御文字と
    /// 対になっていないサロゲートはエスケープで書く（UTF-8 のファイルで U+FFFD に化けて、列名などの値が変わるため）。
    /// 文字ごとの扱いの正本は <see cref="GeneratedLiteralText"/>。
    /// </remarks>
    private static string EscapeCSharpStringCore(string text)
    {
        var builder = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            if (GeneratedLiteralText.IsLineBreak(text[i]))
            {
                // CRLF は 1 つの改行として空白 1 つへ畳む（2 つの空白にしない）
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                builder.Append(' ');
                continue;
            }

            if (!GeneratedLiteralText.MustEscape(text, i, out var length) && length == 2)
            {
                builder.Append(text, i, 2);
                i++;
                continue;
            }

            GeneratedLiteralText.AppendRegularLiteralChar(builder, text[i]);
        }

        return builder.ToString();
    }

    /// <summary>生成出力で改行になり得る文字をすべて空白 1 つへ畳む（1 行リテラル・1 行 summary 前提）</summary>
    /// <remarks>
    /// 対象は <see cref="string.ReplaceLineEndings(string)"/> が改行として認識する集合＝CRLF / LF / CR に加えて
    /// NEL（U+0085）・FORM FEED（U+000C）・LINE SEPARATOR（U+2028）・PARAGRAPH SEPARATOR（U+2029）。
    /// 描画後のレンダラーが同メソッドで改行を正規化するため、C# 言語仕様の new-line 5 種だけを畳むと
    /// FF が実改行へ化けて通常リテラルや <c>///</c> コメントが行をまたいで壊れる。
    /// API リファレンス（<c>.g.md</c>）の表のセルも、同じ理由でこの関数で畳む（行が割れて表が崩れるため）。
    /// </remarks>
    internal static string FoldNewLines(string text)
    {
        var builder = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            if (!GeneratedLiteralText.IsLineBreak(text[i]))
            {
                builder.Append(text[i]);
                continue;
            }

            // CRLF は 1 つの改行として空白 1 つへ畳む（2 つの空白にしない）
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            builder.Append(' ');
        }

        return builder.ToString();
    }
}
