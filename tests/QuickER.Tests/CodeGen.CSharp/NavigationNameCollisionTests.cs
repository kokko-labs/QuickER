using System.Reflection;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using QuickER.CodeGen.CSharp;
using QuickER.Model;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>
/// 2 つのテーブルの間に両方向のリレーションがある図と自己参照の図のナビゲーション名と、同じ列ペアの外部キーが 2 本ある図の生成時のエラーを固定するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// ナビゲーション名は通常、相手のテーブル名から作る（親側＝子の複数形〔1 対 1 は単数形〕・子側＝親の単数形）。
/// 表 customers と profiles の間に、customers を親とする 1 対 1 と、profiles を親とする 1 対 1（または 1 対多）があると、
/// customers には子側の <c>Profile</c> と親側の <c>Profile</c> が両方できて、同じ名前のメンバーが 2 つになる。
/// このときだけ、2 つのテーブルの間の全リレーションを外部キー列由来の役割名で区別する。両方向とも 1 対多の組は
/// 名前がぶつからないので、従来の名前のまま（生成物を変えない）。
/// </para>
/// <para>
/// 同じ親・子・列ペアの外部キーが 2 本ある図は、同じ定義の重複で、役割名でも区別できない。両方の制約名を名指しする
/// 専用のエラーで止める（片方を消せば直る）。このエラーは決まった行（<c>CodegenCaseTests</c> の <c>diag-duplicate-foreign-key-*</c>）が固定する。
/// </para>
/// </remarks>
public sealed class NavigationNameCollisionTests
{
    /// <summary>両方向のリレーションの形と、生成後の各エンティティのナビゲーション名</summary>
    public static TheoryData<string, string[], string[]> Shapes =>
        new()
        {
            // 両方向とも 1 対 1: 名前がぶつかるので役割名へ切り替える
            {
                "one-to-one-both",
                ["Profile", "ProfileByCustomer"],
                ["Customer", "CustomerByProfile"]
            },
            // 片方 1 対 1・片方 1 対多: customers の Profile がぶつかるので役割名へ切り替える
            {
                "one-to-one-and-many",
                ["Profile", "ProfileByCustomer"],
                ["Customer", "CustomersByProfile"]
            },
            // 両方向とも 1 対多: ぶつからないので従来の名前のまま
            { "one-to-many-both", ["Profile", "Profiles"], ["Customer", "Customers"] },
            // 同じ向きの 2 本は役割名（従来の規則）・逆向きの 1 本は従来の名前のまま
            {
                "two-and-reverse",
                ["Profile", "ProfilesByBackupCustomer", "ProfilesByCustomer"],
                ["BackupCustomer", "Customer", "Customers"]
            },
        };

    [Theory(
        DisplayName = "ナビゲーション名: 両方向のリレーションは、既定の名前がぶつかるときだけ役割名になり、生成・コンパイル・EF Core のモデル構築が通る"
    )]
    [MemberData(nameof(Shapes))]
    public void BidirectionalRelationships_GenerateWithDistinctNavigations(
        string shape,
        string[] customerNavigations,
        string[] profileNavigations
    )
    {
        var result = Generate(DiagramFor(shape));

        result.HasErrors.Should().BeFalse(Describe(result));
        var assembly = GeneratedCodeCompiler.CompileAndLoad(
            result,
            $"QuickER.NavigationNames.{Guid.NewGuid():N}"
        );

        NavigationNames(assembly, "CustomerEntity").Should().Equal(customerNavigations);
        NavigationNames(assembly, "ProfileEntity").Should().Equal(profileNavigations);

        // Model へのアクセスで EF Core のモデル構築と検証が走る（Fluent の HasOne / WithOne の組が成り立つこと）
        using var context = CreateContext(assembly);
        context.Model.FindEntityType("Sample.Domain.CustomerEntity").Should().NotBeNull();
    }

    /// <summary>自己参照の図の形（表 categories の列・自己参照の外部キーと種類・ほかの表との関係）と、生成後の CategoryEntity・OwnerEntity のナビゲーション名</summary>
    /// <remarks>
    /// <para>
    /// 親参照は 1 本だけでも外部キーの列の役割名で、同じ表のほかのメンバーとぶつかるときだけ表の単数形（<c>Category</c>）が付く。
    /// 子へのナビゲーション（<c>Categories</c>）と、ほかの表との間のナビゲーション（<c>Owner</c>・<c>Items</c>）の名前は、
    /// どの形でも自己参照の親参照に影響されない。
    /// </para>
    /// </remarks>
    public static TheoryData<string, string[], string[]> SelfReferenceShapes =>
        new()
        {
            // ぶつからない: 1 本でも役割名
            { "parent_id", ["Categories", "Parent"], [] },
            // 2 本: 子の側は従来の役割名つき・親の側は 1 本ずつの役割名
            {
                "parent_id origin_id",
                ["CategoriesByOrigin", "CategoriesByParent", "Origin", "Parent"],
                []
            },
            // 末尾が id でない外部キー: 役割名がはじめから「列名＋表の単数形」
            { "boss", ["BossCategory", "Categories"], [] },
            // 列とぶつかる・大文字小文字だけ違う列とぶつかる
            { "parent_id +parent", ["Categories", "ParentCategory"], [] },
            { "man_ager_id +manager", ["Categories", "ManAgerCategory"], [] },
            // 列の EditModel の派生名（バインディング文字列・値変更フック）とぶつかる
            { "binding_code_id +code", ["BindingCodeCategory", "Categories"], [] },
            { "on_code_changed_id +code", ["Categories", "OnCodeChangedCategory"], [] },
            // 固定メンバー（状態・型付きの親・表示名・位置ヘルパー）とぶつかる
            { "row_state_id", ["Categories", "RowStateCategory"], [] },
            { "parent_model_id", ["Categories", "ParentModelCategory"], [] },
            { "display_name_id", ["Categories", "DisplayNameCategory"], [] },
            { "get_next_id", ["Categories", "GetNextCategory"], [] },
            // 固定メンバーとぶつかり、親参照の裏のフィールドも固定メンバーの裏のフィールド（_editModelColumns）とぶつかる
            { "edit_model_columns_id", ["Categories", "EditModelColumnsCategory"], [] },
            // 基底のメンバー（隠すと CS0108）・基底の入れ子の型（隠すとコンパイルできない）とぶつかる
            { "owner_id", ["Categories", "OwnerCategory"], [] },
            { "binding_conversion_id", ["BindingConversionCategory", "Categories"], [] },
            // クラス名とぶつかる
            { "category_entity_id", ["Categories", "CategoryEntityCategory"], [] },
            { "category_edit_model_id", ["Categories", "CategoryEditModelCategory"], [] },
            // 1 対 1 の子へのナビゲーション（表の単数形）とぶつかる
            { "category_id:1", ["Category", "CategoryCategory"], [] },
            { "successor_id:1", ["Category", "Successor"], [] },
            // ほかの表への親参照・ほかの表の子の一覧とぶつかる（動くのは自己参照の親参照だけ）
            { "owner_id >owner_ref", ["Categories", "Owner", "OwnerCategory"], ["Categories"] },
            { "owners_id <category_id", ["Categories", "Owners", "OwnersCategory"], ["Category"] },
            // 付け直した名前が別の自己参照の役割名とぶつかる: もう 1 本も付け直す
            {
                "parent_id parent_category_id +parent",
                [
                    "CategoriesByParent",
                    "CategoriesByParentCategory",
                    "ParentCategory",
                    "ParentCategoryCategory",
                ],
                []
            },
        };

    [Theory(
        DisplayName = "ナビゲーション名: 自己参照の親参照は外部キーの列の役割名で、ぶつかるときだけ表の単数形が付き、ほかの名前は変わらない（リレーションの並び順に依らない）"
    )]
    [MemberData(nameof(SelfReferenceShapes))]
    public void SelfReference_NamesParentByForeignKeyColumn(
        string shape,
        string[] categoryNavigations,
        string[] ownerNavigations
    )
    {
        foreach (var reversed in new[] { false, true })
        {
            var diagram = SelfReferenceDiagram(shape);

            if (reversed)
            {
                diagram.Relationships.Reverse();
            }

            var result = Generate(diagram);

            result.HasErrors.Should().BeFalse(Describe(result));
            var assembly = GeneratedCodeCompiler.CompileAndLoad(
                result,
                $"QuickER.SelfReferenceNames.{Guid.NewGuid():N}"
            );

            NavigationNames(assembly, "CategoryEntity").Should().Equal(categoryNavigations);
            NavigationNames(assembly, "OwnerEntity").Should().Equal(ownerNavigations);

            using var context = CreateContext(assembly);
            context.Model.FindEntityType("Sample.Domain.CategoryEntity").Should().NotBeNull();
        }
    }

    /// <summary>自己参照の図を形の綴りから組む</summary>
    /// <remarks>
    /// <para>
    /// 語は空白で区切る。<c>列</c>＝自己参照の外部キー（1 対多）・<c>列:1</c>＝1 対 1・<c>+列</c>＝外部キーでない列・
    /// <c>&gt;列</c>＝表 owners への外部キー・<c>&lt;列</c>＝表 owners から categories への外部キー。
    /// </para>
    /// </remarks>
    private static ErDiagram SelfReferenceDiagram(string shape)
    {
        var words = shape.Split(' ');
        var categories = Table(
            "categories",
            [.. words.Where(word => word[0] != '<').Select(ColumnOf)]
        );
        var owners = Table("owners", [.. words.Where(word => word[0] == '<').Select(ColumnOf)]);
        var diagram = Diagram(categories, owners);

        foreach (var word in words.Where(word => word[0] != '+'))
        {
            var (parent, child) = word[0] switch
            {
                '>' => (owners, categories),
                '<' => (categories, owners),
                _ => (categories, categories),
            };
            diagram.Relationships.Add(
                Reference(
                    parent,
                    child,
                    ColumnOf(word),
                    word.EndsWith(":1", StringComparison.Ordinal)
                        ? RelationshipType.OneToOne
                        : RelationshipType.OneToMany
                )
            );
        }

        return diagram;

        static string ColumnOf(string word) =>
            word.TrimStart('+', '<', '>').Replace(":1", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>生成する（QuickER 版 Repository・EF Core・インメモリ・値オブジェクト・EditModel・Mapper・リモートサービス）</summary>
    private static CodeGenerationResult Generate(ErDiagram diagram) =>
        new CSharpCodeGenerationService().Generate(
            diagram,
            SqlServerCSharpTypeMapper.ResolveColumnTypes(diagram),
            new CodeGenerationOptions
            {
                RootNamespace = "Sample.Domain",
                GenerateEditModels = true,
                GenerateMappers = true,
                GenerateValueObjects = true,
                GenerateRepositories = true,
                RepositoryDialects = ["sqlserver"],
                GenerateInMemoryRepositories = true,
                GenerateEfCoreRepositories = true,
                GenerateRemoteServices = true,
            }
        );

    /// <summary>形ごとの図（表 customers と profiles の間のリレーション）</summary>
    private static ErDiagram DiagramFor(string shape)
    {
        var (customers, profiles) = Tables();
        var diagram = Diagram(customers, profiles);
        var relationships = shape switch
        {
            "one-to-one-both" => new[]
            {
                Reference(customers, profiles, "customer_id", RelationshipType.OneToOne),
                Reference(profiles, customers, "profile_id", RelationshipType.OneToOne),
            },
            "one-to-one-and-many" =>
            [
                Reference(customers, profiles, "customer_id", RelationshipType.OneToOne),
                Reference(profiles, customers, "profile_id", RelationshipType.OneToMany),
            ],
            "one-to-many-both" =>
            [
                Reference(customers, profiles, "customer_id", RelationshipType.OneToMany),
                Reference(profiles, customers, "profile_id", RelationshipType.OneToMany),
            ],
            "two-and-reverse" =>
            [
                Reference(customers, profiles, "customer_id", RelationshipType.OneToMany),
                Reference(customers, profiles, "backup_customer_id", RelationshipType.OneToMany),
                Reference(profiles, customers, "profile_id", RelationshipType.OneToMany),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };
        diagram.Relationships.AddRange(relationships);
        return diagram;
    }

    /// <summary>表 customers（列 profile_id）と profiles（列 customer_id・backup_customer_id）</summary>
    private static (Entity Customers, Entity Profiles) Tables() =>
        (Table("customers", "profile_id"), Table("profiles", "customer_id", "backup_customer_id"));

    private static ErDiagram Diagram(params Entity[] entities)
    {
        var diagram = new ErDiagram { TargetDbms = "sqlserver" };
        diagram.Entities.AddRange(entities);
        return diagram;
    }

    /// <summary>主キー <c>id</c> と、指定した int の列を持つ表</summary>
    private static Entity Table(string name, params string[] columns)
    {
        var entity = new Entity { TableName = name };
        entity.Columns.Add(
            new Column
            {
                Name = "id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );

        foreach (var column in columns)
        {
            entity.Columns.Add(
                new Column
                {
                    Name = column,
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = true,
                }
            );
        }

        return entity;
    }

    /// <summary>子の列から親の主キーへのリレーション</summary>
    private static Relationship Reference(
        Entity parent,
        Entity child,
        string childColumn,
        RelationshipType type,
        string? constraintName = null
    ) =>
        new()
        {
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            Type = type,
            ConstraintName = constraintName,
            ColumnPairs =
            [
                new RelationshipColumnPair(
                    parent.Columns.Single(column => column.IsPrimaryKey).Id,
                    child.Columns.Single(column => column.Name == childColumn).Id
                ),
            ],
        };

    /// <summary>生成したエンティティのナビゲーションプロパティの名前（名前順）</summary>
    private static string[] NavigationNames(Assembly assembly, string entityName) =>
        assembly
            .GetTypes()
            .Single(type => type.Name == entityName)
            .GetProperties()
            .Where(property =>
                property
                    .GetCustomAttributesData()
                    .Any(attribute =>
                        attribute.AttributeType.Name == "NavigationReferenceAttribute"
                    )
            )
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>生成アセンブリから QuickErDbContext を Sqlite 構成で作る（実接続はしない）</summary>
    private static DbContext CreateContext(Assembly assembly)
    {
        var contextType = assembly.GetTypes().Single(type => type.Name == "QuickErDbContext");
        var builder = (DbContextOptionsBuilder)
            Activator.CreateInstance(
                typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType)
            )!;
        builder.UseSqlite("Data Source=:memory:").IgnoreServiceProviderCacheLimit();

        return (DbContext)Activator.CreateInstance(contextType, builder.Options)!;
    }

    private static string Describe(CodeGenerationResult result) =>
        string.Join(
            " / ",
            result.Diagnostics.Select(diagnostic => $"{diagnostic.Severity}: {diagnostic.Message}")
        );
}
