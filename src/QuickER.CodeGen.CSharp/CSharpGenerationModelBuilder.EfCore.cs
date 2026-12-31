using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// EF Core 用コード（DbContext と OnModelCreating の Fluent 構成）の生成モデルを構築する部分
/// </summary>
/// <remarks>
/// 生成される DbContext は既存 Entity をそのまま既存スキーマへ接続する用途（方言非依存・1 本）。
/// スキーマ作成（HasColumnType の焼き込み・Migrations）は範囲外で、列名・必須・最大長・精度・
/// 行バージョン・VO 変換・リレーションのみを構成する。リレーションは principal（親）側にまとめて構成する。
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>EntityBase の永続化対象外メンバー（get/set 可能な公開プロパティ）。Fluent の Ignore で除外する</summary>
    /// <remarks>
    /// EF Core は get-only プロパティ（IsAdded / HasChanges 等）を既定でマップしないが、RowState は get/set のため
    /// マップ対象になり得る。get-only 派生フラグも意図を明示するため併せて Ignore する。
    /// </remarks>
    private static readonly IReadOnlyList<string> EntityBaseIgnoredMembers =
    [
        "RowState",
        "IsAdded",
        "IsUpdated",
        "IsRemoved",
        "HasChanges",
    ];

    /// <summary>DbContext の DbSet の生成モデルを、名前が重ならないように組み立てる（別の名前にした表は警告で名指しする）</summary>
    /// <remarks>
    /// <para>
    /// DbSet の名前は表の名前の複数形で、違う表が同じ名前になることがある（<c>movie</c> と <c>movies</c>）。重なったときは 1 つの表だけが
    /// その名前を使い、ほかの表は <c>{エンティティのクラス名}Set</c> にする。使うのは、表の名前がその複数形で書かれている表で、
    /// 無ければ表の名前の序数順で最初の表。図の並びでは決めない（並べ替えただけで名前が変わる）。
    /// </para>
    /// <para>
    /// <c>QuickErDbContext</c> 自身が宣言するメンバーと同じ名前になる表は、1 つでも別の名前にする。
    /// 重ならない表の名前は変えない（利用者のコードが使っている）。
    /// </para>
    /// </remarks>
    private List<CSharpEfCoreDbSetModel> BuildEfCoreDbSets(
        IReadOnlyList<Entity> mappedEntities,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var owners = mappedEntities
            .GroupBy(entity => _nameConverter.ToDbSetName(entity.TableName), StringComparer.Ordinal)
            .Where(group => !GeneratedFixedMemberNames.DbContextFixed.Contains(group.Key))
            .ToDictionary(
                group => group.Key,
                group =>
                    group
                        .OrderBy(entity =>
                            _nameConverter.ToPropertyName(entity.TableName) == group.Key ? 0 : 1
                        )
                        .ThenBy(entity => entity.TableName, StringComparer.Ordinal)
                        .First(),
                StringComparer.Ordinal
            );
        var dbSets = new List<CSharpEfCoreDbSetModel>();

        foreach (var entity in mappedEntities)
        {
            var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
            var name = _nameConverter.ToDbSetName(entity.TableName);

            if (!owners.TryGetValue(name, out var owner) || owner != entity)
            {
                var alias = $"{entityClassName}Set";
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Warning_EfCoreDbSetRenamed,
                            entity.TableName,
                            name,
                            alias
                        )
                    )
                );
                name = alias;
            }

            dbSets.Add(new() { EntityClassName = entityClassName, PropertyName = name });
        }

        return dbSets;
    }

    /// <summary>ER 図定義から EF Core（DbContext・Fluent 構成）の生成モデルを構築する（GenerateEfCoreRepositories が OFF のときは null）</summary>
    /// <remarks>
    /// 主キーの無いテーブルは DbContext から除外する（DbSet・Fluent 構成を出さず、当該テーブルが絡む
    /// リレーション構成もスキップし、<c>modelBuilder.Ignore&lt;T&gt;()</c> を明示・Warning で名指しする）。
    /// EF Core はマップされる全エンティティ型にキーを要求するため、キーの無い型が 1 つでもモデルへ入ると
    /// DbContext 全体が初回使用時に例外になる。keyless 型（HasNoKey）はリレーションの principal に
    /// なれず keyless 型へのナビゲーションも持てないため、FK で子として参加する図では結局モデル検証
    /// 例外へ戻る＝除外が QuickER 版 Repository のスキップ（単一主キーのみ）と同じ線で対称になる。
    /// </remarks>
    private CSharpEfCoreModel? BuildEfCoreModel(
        ErDiagram diagram,
        IReadOnlyList<CSharpClassModel> entityClasses,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        if (!options.GenerateEfCoreRepositories)
        {
            return null;
        }

        var mappedEntities = diagram.Entities.Where(HasAnyPrimaryKey).ToList();
        var keylessEntities = diagram.Entities.Where(entity => !HasAnyPrimaryKey(entity)).ToList();

        foreach (var entity in keylessEntities)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(
                    string.Format(
                        Strings.CodeGen_Warning_EfCoreKeylessTableExcluded,
                        entity.TableName
                    )
                )
            );
        }

        var dbSets = BuildEfCoreDbSets(mappedEntities, diagnostics);

        // principal（親）エンティティ ID → その親が持つリレーション構成の対応を先に組み立てる
        var relationshipsByPrincipal = BuildEfCoreRelationships(diagram, diagnostics);

        var classesByName = entityClasses.ToDictionary(
            entityClass => entityClass.ClassName,
            StringComparer.Ordinal
        );

        var entities = mappedEntities
            .Select(entity => new CSharpEfCoreEntityConfigModel
            {
                EntityClassName = _nameConverter.ToEntityClassName(entity.TableName),
                // EF Core の ToTable は名前を . で分けないので、スキーマで修飾された図の名前（sales.Orders）は
                // QuickER 版 Repository と同じ規則（SchemaQualifiedName＝最初の . で分ける）で分けて ToTable("Orders", "sales") にする。
                // どちらも C# リテラルとして埋め込むためエスケープする（[Table] と同じ規則）
                TableName = EscapeNameForCSharpString(
                    SchemaQualifiedName.Split(entity.TableName).Name
                ),
                SchemaName = SchemaQualifiedName.Split(entity.TableName).Schema is { } schema
                    ? EscapeNameForCSharpString(schema)
                    : null,
                // 複合キーの HasKey は並びが意味を持つため、主キー列は実効順で取り出す
                KeyPropertyNames = entity
                    .GetPrimaryKeyColumnsInOrder()
                    .Select(column => _nameConverter.ToPropertyName(column.Name))
                    .ToList(),
                IgnoredBaseMembers = ListIgnoredBaseMembers(
                    classesByName[_nameConverter.ToEntityClassName(entity.TableName)]
                ),
                Properties = entity
                    .Columns.Select(column => BuildEfCorePropertyConfig(entity, column))
                    .ToList(),
                UniqueIndexes = BuildEfCoreUniqueIndexes(entity),
                Relationships = relationshipsByPrincipal.TryGetValue(
                    entity.Id,
                    out var relationships
                )
                    ? relationships
                    : [],
            })
            .ToList();

        return new CSharpEfCoreModel
        {
            DbSets = dbSets,
            Entities = entities,
            IgnoredEntityClassNames = keylessEntities
                .Select(entity => _nameConverter.ToEntityClassName(entity.TableName))
                .ToList(),
        };
    }

    /// <summary>表ごとに Ignore する EntityBase のメンバーの名前（列・ナビゲーションが同じ名前で隠すものを除く）</summary>
    /// <remarks>
    /// <c>Ignore(e =&gt; e.IsAdded)</c> は名前で効くので、列 <c>is_added</c> のある表へ出すと、基底のメンバーでなくその列を
    /// モデルから外す。隠された基底のメンバーは、EF Core も派生クラスの宣言だけを見るので、Ignore が要らない。
    /// </remarks>
    private static IReadOnlyList<string> ListIgnoredBaseMembers(CSharpClassModel entityClass)
    {
        var declared = entityClass
            .Properties.Select(property => property.PropertyName)
            .Concat(entityClass.Navigations.Select(navigation => navigation.PropertyName))
            .ToHashSet(StringComparer.Ordinal);

        return EntityBaseIgnoredMembers.Where(name => !declared.Contains(name)).ToList();
    }

    /// <summary>一意制約ごとの EF Core の一意インデックス（構成列のプロパティ名を制約の列の並びで・制約の宣言の並びで返す）</summary>
    /// <remarks>
    /// EF Core は 1 回の SaveChanges の中で文の順を自分で決め、モデルの一意インデックスを見て、一意な値が削除する行から
    /// 別の行（更新・挿入）へ移るときに削除を先に並べる。インデックスが無いと、更新が削除より先に走って一意制約に断られる
    /// ことがある。インデックスは文の並べ方にだけ使い、DB には何も作らない（Migrations / EnsureCreated を使わない前提）。
    /// 名前（HasDatabaseName）は付けない：文の並べ方に名前は関係せず、DB に作らない名前を DDL の規則（図の名前か合成名・
    /// 対象 DBMS の上限）とそろえて保つ理由が無い。構成列を引き当てられない制約は出さない。
    /// </remarks>
    private IReadOnlyList<IReadOnlyList<string>> BuildEfCoreUniqueIndexes(Entity entity)
    {
        var indexes = new List<IReadOnlyList<string>>();

        foreach (var constraint in entity.UniqueConstraints)
        {
            var columns = constraint
                .ColumnIds.Select(id => entity.Columns.FirstOrDefault(column => column.Id == id))
                .ToList();

            if (columns.Count == 0 || columns.Any(column => column is null))
            {
                continue;
            }

            indexes.Add(
                columns.Select(column => _nameConverter.ToPropertyName(column!.Name)).ToList()
            );
        }

        return indexes;
    }

    /// <summary>主キー列を 1 つ以上持つか（EF Core の DbContext へマップできるか）</summary>
    private static bool HasAnyPrimaryKey(Entity entity) =>
        entity.Columns.Any(column => column.IsPrimaryKey);

    /// <summary>カラム定義から EF Core のスカラープロパティ構成モデルを構築する</summary>
    private CSharpEfCorePropertyConfigModel BuildEfCorePropertyConfig(Entity entity, Column column)
    {
        var typeInfo = _columnTypes[column.Id];
        var valueObject = ResolveValueObject(column);
        // 素の CLR 型が Guid か（ValueGeneratedNever を出さない主キーの判定に使う。下の IsValueGeneratedNever を参照）
        var isGuid = typeInfo.TypeName.TrimEnd('?') == "Guid";

        return new CSharpEfCorePropertyConfigModel
        {
            PropertyName = _nameConverter.ToPropertyName(column.Name),
            // Fluent の HasColumnName("...") へ C# リテラルとして埋め込むためエスケープする（[Column] と同じ規則）
            ColumnName = EscapeNameForCSharpString(column.Name),
            // 方言の既定の対応では書き込めない列だけ、型マッパーが決めた列の型を HasColumnType で教える（値はマッパーの
            // 固定の綴りだが、リテラルへ埋め込む規則は HasColumnName と同じにする）
            ColumnType = typeInfo.EfCoreColumnType is { } columnType
                ? EscapeNameForCSharpString(columnType)
                : null,
            IsRequired = !column.IsNullable,
            // 最大長・桁数は VO の列にも出す。Fluent の HasMaxLength / HasPrecision は検証ではなく列のストア型の宣言で、
            // 変換（HasConversion）の先の型にも効く。出さないと VO の列は既定のマッピング（decimal(18,2)・nvarchar(max)）になり、
            // パラメータが既定の桁へ丸められ、.Value を比べる CAST も既定の型になる（検証は VO の Create が別に行う）
            MaxLength = typeInfo.MaxLength,
            // varchar 系の列は Unicode でないことを宣言する。出さないと EF Core は nvarchar の列と見なし、パラメータと
            // 定数を Unicode で送るので、SQL Server は列の側を変換してから比べ、索引が効きにくくなる（VO の列にも出す）
            IsNonUnicode = typeInfo.IsNonUnicodeString,
            Precision = typeInfo.Precision,
            Scale = typeInfo.Scale,
            IsRowVersion = typeInfo.IsRowVersion,
            IsComputed = column.IsComputed,
            // 主キーでない ID 列も DB が値を作るので、EF Core にも書かせない（主キーはアプリが書くため対象外）
            IsIdentity = IsWriteExcludedIdentity(column),
            // EF Core が意味のある値を作れない単一列の主キー（整数など）は、アプリが決めたキーをそのまま送らせる。EF Core は
            // 整数の単一列の主キーを既定で DB が値を作る列とみなし、0 を「キー未設定」として送らない（QuickER 版は 0 もそのまま書く）。
            // 規約のままにするのは 2 つ＝採番の主キー（IsIdentity。DB の採番で動く挿入を壊さない）と Guid の主キー（EF Core は
            // Guid.Empty のとき値を作って挿入するので、付けると Guid.Empty がそのまま書かれ、EF Core の採番に頼るコードが 2 行目から
            // 主キーの重複になる）。Guid の判定は素の CLR 型で行う（値オブジェクトの Guid のキーは変換がある列で、EF Core は
            // もともと値を作らないので、付けても付けなくても同じ）。複合主キーは EF Core が値を作らないので出さない
            IsValueGeneratedNever =
                column.IsPrimaryKey
                && !column.IsIdentity
                && !isGuid
                && entity.Columns.Count(other => other.IsPrimaryKey) == 1,
            IsValueObject = valueObject is not null,
            ValueObjectClassName = valueObject?.ClassName ?? string.Empty,
        };
    }

    /// <summary>全リレーションを走査し、principal（親）エンティティ ID ごとの EF Core リレーション構成を解決する</summary>
    /// <remarks>
    /// <para>
    /// ナビゲーションを作らないリレーション（多対多・参照先が無い・複合・列を解決できない）は、
    /// <see cref="ResolveAllNavigations"/> と同じ判定 <see cref="NavigableRelationship.Classify"/> でスキップする
    /// （そこで警告は既に追加済みのため、ここでは診断を重複させない）。1 対多・1 対 1 のみを構成する。
    /// </para>
    /// </remarks>
    private Dictionary<Guid, List<CSharpEfCoreRelationshipConfigModel>> BuildEfCoreRelationships(
        ErDiagram diagram,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var result = new Dictionary<Guid, List<CSharpEfCoreRelationshipConfigModel>>();
        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);

        foreach (var relationship in diagram.Relationships)
        {
            // ナビゲーションを作るかの判定は、ナビゲーションの解決・名前付け・名前付きクエリの Include と共有する
            // （診断はナビゲーションの解決の側が 1 度だけ出す）
            if (
                NavigableRelationship.Classify(relationship, entitiesById, out var ends)
                != NavigableRelationshipKind.Navigable
            )
            {
                continue;
            }

            var (source, target, principalColumn, dependentColumn) = ends!;

            // 主キーの無いテーブルは DbContext から除外（Ignore）するため、そのテーブルが絡む
            // リレーションの Fluent 構成も出さない（Ignore された型を参照する構成はモデル構築で落ちる）
            if (!HasAnyPrimaryKey(source) || !HasAnyPrimaryKey(target))
            {
                continue;
            }

            var isCollection = relationship.Type == RelationshipType.OneToMany;
            var isSelfReference = source.Id == target.Id;

            // 親列集合が親の主キー集合と一致しないとき（UNIQUE 列参照・複合主キーの一部参照）は
            // HasPrincipalKey を明示する。EF Core の既定は「FK は親の主キーへ結合」なので、
            // 出さないと主キーへ黙って結合される（列ペアは単一ペアのみここへ来る）
            var principalKeyColumns = source.GetPrimaryKeyColumnsInOrder();
            var referencesPrimaryKey =
                principalKeyColumns.Count == 1 && principalKeyColumns[0].Id == principalColumn.Id;

            // 親の列が 1 列の主キーでも 1 列の一意制約でもない（複合主キーの 1 列・一意でない列＝MySQL だけが許す形）は、
            // EF Core では表せない：HasPrincipalKey が参照先の列を一意（代替キー）とみなし、同じ値の行を 2 つ追跡すると
            // 失敗する。生成物は変えず（ナビゲーションを外すと QuickER 版の出力まで変わる）、名指しする。
            // 親の列を一意にしているのが論理の一意制約（DB に作らない）だけのときも、EF Core 版だけが代替キーとして扱い、
            // 同じ値の行の追跡を断って EnsureCreated・マイグレーションが一意制約を作るので、別の警告で名指しする
            var principalUniques = source
                .UniqueConstraints.Where(unique =>
                    unique.ColumnIds.Count == 1 && unique.ColumnIds[0] == principalColumn.Id
                )
                .ToList();

            if (!referencesPrimaryKey && principalUniques.Count == 0)
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Warning_EfCoreNonUniquePrincipalColumn,
                            target.TableName,
                            dependentColumn.Name,
                            source.TableName,
                            principalColumn.Name
                        )
                    )
                );
            }
            else if (!referencesPrimaryKey && principalUniques.All(unique => unique.IsLogical))
            {
                diagnostics.Add(
                    GenerationDiagnostic.Warning(
                        string.Format(
                            Strings.CodeGen_Warning_EfCoreLogicalPrincipalKey,
                            target.TableName,
                            dependentColumn.Name,
                            source.TableName,
                            principalColumn.Name
                        )
                    )
                );
            }

            var config = new CSharpEfCoreRelationshipConfigModel
            {
                DependentClassName = _nameConverter.ToEntityClassName(target.TableName),
                // 親側ナビゲーション名（エンティティのナビゲーションと同じ正本＝ResolveNavigationNames）
                PrincipalNavigationName = _navigationNames[relationship.Id].Principal,
                // 子側ナビゲーション名（親への単一参照。同じ正本）
                DependentNavigationName = _navigationNames[relationship.Id].Dependent,
                IsCollection = isCollection,
                IsSelfReference = isSelfReference,
                ForeignKeyPropertyNames = [_nameConverter.ToPropertyName(dependentColumn.Name)],
                PrincipalKeyPropertyNames = referencesPrimaryKey
                    ? []
                    : [_nameConverter.ToPropertyName(principalColumn.Name)],
                // 図の参照アクション → EF Core の DeleteBehavior。CASCADE 以外は ClientNoAction（EF は追跡中の子に
                // 触れず、親の DELETE だけを送る＝結果は DB の参照アクションが決める。QuickER 版 Repository と同じ）。
                // NoAction・SetNull にすると、EF は追跡中の子の外部キーを null にして UPDATE を送るか（任意の
                // NO ACTION＝DB が断るはずの削除が通る・H5）、メモリの外部キーを書き換える（SET NULL）。SET DEFAULT は
                // EF に対応値が無い。CASCADE は EF も追跡中の子を消すが、DB も子を消すので結果は同じ。
                // 論理の外部キーは DB に制約が無く、参照アクションも起きない。CASCADE のまま渡すと EF だけが追跡中の子を消し、
                // 追跡していない子は残る
                DeleteBehavior = relationship
                    is { IsLogical: false, OnDelete: ForeignKeyReferentialAction.Cascade }
                    ? "Cascade"
                    : "ClientNoAction",
            };

            if (!result.TryGetValue(source.Id, out var list))
            {
                list = new List<CSharpEfCoreRelationshipConfigModel>();
                result[source.Id] = list;
            }

            list.Add(config);
        }

        return result;
    }
}
