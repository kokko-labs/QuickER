using System.Collections;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：参照の事前チェック（<c>CheckReferencesAsync</c>）の宣言・記述子・数えない外部キーの警告と、
/// SQLite の QuickER 版 Repository で実際に呼んだ答え
/// </summary>
/// <remarks>
/// 図は <see cref="ReferenceCheck_Diagram"/> の 1 つ（単一列の外部キー・同じ親への 2 本・一意な列への外部キー・自己参照・
/// 複合の外部キー・主キーが文字列の自己参照・複合主キーの子・型の違う外部キー）。数える外部キーの集合の規則は
/// <c>src/QuickER.CodeGen.CSharp/CLAUDE.md</c>「参照チェックが数える外部キー」、EditModel からの入口が渡す値の規則は
/// <c>src/QuickER.Runtime/CLAUDE.edit-model.md</c>「保存先の値と参照チェック・一括の一意性検証」。
/// </remarks>
internal static partial class CodegenCases
{
    private const string ReferenceCheckClass = "ReferenceCheckGenerationTests";

    /// <summary>参照の事前チェックの行を作る（説明は <see cref="ReferenceCheckClass"/> ＋ "." ＋ 説明）</summary>
    private static ScenarioRow<CodegenCase> ReferenceCheckRow(
        string id,
        string description,
        Func<ErDiagram> diagram,
        CodeGenerationOptions options,
        DiagnosticExpectation? diagnostics = null,
        IReadOnlyList<CodeRule>? code = null,
        IReadOnlyList<ExecCheck>? exec = null,
        bool compile = false,
        string typeDialect = DialectNames.Sqlite,
        IReadOnlyList<GeneratedFile>? extraSources = null
    ) =>
        new(
            id,
            null,
            ReferenceCheckClass + "." + description,
            new CodegenCase(
                diagram,
                options,
                typeDialect,
                diagnostics ?? DiagnosticExpectation.Contains(),
                Compile: compile,
                ExtraSources: extraSources,
                Code: code,
                Exec: exec
            )
        );

    /// <summary>SQLite 方言の QuickER 版 Repository を出すオプション</summary>
    private static CodeGenerationOptions ReferenceCheck_Options() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            RepositoryDialects = [DialectNames.Sqlite],
        };

    private static Column ReferenceCheck_Column(
        Entity table,
        string name,
        string type,
        bool nullable = true,
        bool key = false
    )
    {
        var column = new Column
        {
            Name = name,
            DataType = type,
            IsNullable = nullable,
            IsPrimaryKey = key,
        };
        table.Columns.Add(column);
        return column;
    }

    private static Relationship ReferenceCheck_Relationship(
        string name,
        Entity parent,
        Entity child,
        params (Column Parent, Column Child)[] pairs
    ) =>
        new()
        {
            Type = RelationshipType.OneToMany,
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            ColumnPairs =
            [
                .. pairs.Select(pair => new RelationshipColumnPair(pair.Parent.Id, pair.Child.Id)),
            ],
            ConstraintName = name,
        };

    /// <summary>リレーションの参照アクション（ON DELETE）を置き換えたもの</summary>
    private static Relationship ReferenceCheck_OnDelete(
        Relationship relationship,
        ForeignKeyReferentialAction onDelete
    )
    {
        relationship.OnDelete = onDelete;
        return relationship;
    }

    /// <summary>参照の事前チェックの図</summary>
    /// <remarks>
    /// <para>
    /// customers：主キー customer_id・一意な code・自己参照の referrer_id。orders は customers の主キーへ 2 本（customer_id・approver_id）と
    /// 一意な列 code へ 1 本（customer_code）。regions は一意制約 (country, city) を持ち、stores が複合の外部キーで参照する（city は NULL 許容）。
    /// tags は主キーが文字列（null を取り得る型）で、parent_code が一意な列 code を参照する自己参照。
    /// </para>
    /// <para>
    /// 数えない外部キー：order_lines（複合主キー）→ orders と、logs.customer_ref（bigint）→ customers.customer_id（int）の 2 本。
    /// 関係の並びは図の順で、記述子の並び（＝答えの並び）もこの順になる。
    /// </para>
    /// </remarks>
    private static ErDiagram ReferenceCheck_Diagram()
    {
        var customers = new Entity { TableName = "customers" };
        var customerId = ReferenceCheck_Column(customers, "customer_id", "int", false, key: true);
        var customerCode = ReferenceCheck_Column(customers, "code", "nvarchar(20)", false);
        var referrer = ReferenceCheck_Column(customers, "referrer_id", "int");
        customers.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_customers_code", ColumnIds = { customerCode.Id } }
        );

        var orders = new Entity { TableName = "orders" };
        ReferenceCheck_Column(orders, "order_id", "int", false, key: true);
        var orderCustomer = ReferenceCheck_Column(orders, "customer_id", "int");
        var orderApprover = ReferenceCheck_Column(orders, "approver_id", "int");
        var orderCode = ReferenceCheck_Column(orders, "customer_code", "nvarchar(20)");

        var regions = new Entity { TableName = "regions" };
        ReferenceCheck_Column(regions, "region_id", "int", false, key: true);
        var regionCountry = ReferenceCheck_Column(regions, "country", "nvarchar(10)", false);
        var regionCity = ReferenceCheck_Column(regions, "city", "nvarchar(10)");
        regions.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_regions_country_city",
                ColumnIds = { regionCountry.Id, regionCity.Id },
            }
        );

        var stores = new Entity { TableName = "stores" };
        ReferenceCheck_Column(stores, "store_id", "int", false, key: true);
        var storeCountry = ReferenceCheck_Column(stores, "country", "nvarchar(10)");
        var storeCity = ReferenceCheck_Column(stores, "city", "nvarchar(10)");

        var tags = new Entity { TableName = "tags" };
        ReferenceCheck_Column(tags, "tag_id", "nvarchar(20)", false, key: true);
        var tagCode = ReferenceCheck_Column(tags, "code", "nvarchar(20)", false);
        var tagParent = ReferenceCheck_Column(tags, "parent_code", "nvarchar(20)");
        tags.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_tags_code", ColumnIds = { tagCode.Id } }
        );

        var lines = new Entity { TableName = "order_lines" };
        var lineOrder = ReferenceCheck_Column(lines, "order_id", "int", false, key: true);
        ReferenceCheck_Column(lines, "line_no", "int", false, key: true);

        var logs = new Entity { TableName = "logs" };
        ReferenceCheck_Column(logs, "log_id", "int", false, key: true);
        var logCustomer = ReferenceCheck_Column(logs, "customer_ref", "bigint");

        var orderKey = orders.Columns[0];

        return new ErDiagram
        {
            Entities = { customers, orders, regions, stores, tags, lines, logs },
            Relationships =
            {
                ReferenceCheck_Relationship(
                    "FK_customers_referrer",
                    customers,
                    customers,
                    (customerId, referrer)
                ),
                ReferenceCheck_OnDelete(
                    ReferenceCheck_Relationship(
                        "FK_orders_customer",
                        customers,
                        orders,
                        (customerId, orderCustomer)
                    ),
                    ForeignKeyReferentialAction.Cascade
                ),
                ReferenceCheck_OnDelete(
                    ReferenceCheck_Relationship(
                        "FK_orders_approver",
                        customers,
                        orders,
                        (customerId, orderApprover)
                    ),
                    ForeignKeyReferentialAction.SetNull
                ),
                ReferenceCheck_OnDelete(
                    ReferenceCheck_Relationship(
                        "FK_orders_customer_code",
                        customers,
                        orders,
                        (customerCode, orderCode)
                    ),
                    ForeignKeyReferentialAction.SetDefault
                ),
                ReferenceCheck_Relationship(
                    "FK_stores_regions",
                    regions,
                    stores,
                    (regionCountry, storeCountry),
                    (regionCity, storeCity)
                ),
                ReferenceCheck_Relationship("FK_tags_parent", tags, tags, (tagCode, tagParent)),
                ReferenceCheck_Relationship(
                    "FK_order_lines_orders",
                    orders,
                    lines,
                    (orderKey, lineOrder)
                ),
                ReferenceCheck_Relationship(
                    "FK_logs_customers",
                    customers,
                    logs,
                    (customerId, logCustomer)
                ),
            },
        };
    }

    /// <summary>
    /// 数えない形の図：列ペアが 0 件の関係と、図に無い列を指す関係だけを持つ（DDL が作らない外部キーは警告もせずに数えない）
    /// </summary>
    private static ErDiagram ReferenceCheck_UndefinedForeignKeysDiagram()
    {
        var customers = new Entity { TableName = "customers" };
        var customerId = ReferenceCheck_Column(customers, "customer_id", "int", false, key: true);
        var orders = new Entity { TableName = "orders" };
        ReferenceCheck_Column(orders, "order_id", "int", false, key: true);
        var orderCustomer = ReferenceCheck_Column(orders, "customer_id", "int");

        return new ErDiagram
        {
            Entities = { customers, orders },
            Relationships =
            {
                new Relationship
                {
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ConstraintName = "FK_orders_no_pairs",
                },
                new Relationship
                {
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ColumnPairs = [new(customerId.Id, Guid.NewGuid())],
                    ConstraintName = "FK_orders_missing_column",
                },
                new Relationship
                {
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ColumnPairs = [new(Guid.NewGuid(), orderCustomer.Id)],
                    ConstraintName = "FK_orders_missing_parent_column",
                },
            },
        };
    }

    /// <summary>参照の事前チェックの図を参照する名前付きクエリ <c>CheckReferences</c>（予約したメソッド名 CheckReferencesAsync になる）を足した図</summary>
    private static ErDiagram ReferenceCheck_ReservedQueryDiagram()
    {
        var diagram = ReferenceCheck_UndefinedForeignKeysDiagram();
        diagram.Queries.Add(
            new QueryDefinition
            {
                EntityId = diagram.Entities[0].Id,
                Name = "CheckReferences",
                Returns = QueryReturnShape.List,
            }
        );
        return diagram;
    }

    /// <summary>
    /// 利用者のフック：customer_id が 2 の行に、図に無い表 archive からの参照を足す（図の外部キーの答えの後ろに並ぶ）
    /// </summary>
    private static GeneratedFile ReferenceCheck_HookSource() =>
        new()
        {
            FileName = "Manual.CustomerRepository.cs",
            Content = """
                #nullable enable
                namespace Test.Ns;

                partial class CustomerRepository
                {
                    partial void CollectCustomReferenceChecks(
                        ref global::System.Collections.Generic.List<ReferenceCheck<CustomerEntity>>? checks
                    ) =>
                        (checks ??= new()).Add(
                            (entity, cancellationToken) =>
                                global::System.Threading.Tasks.Task.FromResult<ForeignKeyReference?>(
                                    entity.CustomerId == 2
                                        ? new ForeignKeyReference(
                                            "archive_customer",
                                            "archive",
                                            global::System.Array.Empty<string>(),
                                            new[] { "CustomerId" },
                                            Message: "kept in the archive"
                                        )
                                        : null
                                )
                        );
                }
                """,
        };

    /// <summary>除外した無制限バイナリの一意な列を外部キーが参照する図（通常の取得では、参照される値が行に無い）</summary>
    private static ErDiagram ReferenceCheck_UnfetchedDiagram()
    {
        var owners = new Entity { TableName = "owners" };
        ReferenceCheck_Column(owners, "owner_id", "INTEGER", nullable: false, key: true);
        var payload = ReferenceCheck_Column(owners, "payload", "BLOB", nullable: false);
        owners.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_owners_payload", ColumnIds = [payload.Id] }
        );
        var kids = new Entity { TableName = "kids" };
        ReferenceCheck_Column(kids, "kid_id", "INTEGER", nullable: false, key: true);
        var link = ReferenceCheck_Column(kids, "owner_payload", "BLOB", nullable: false);

        return new ErDiagram
        {
            TargetDbms = DialectNames.Sqlite,
            Entities = [owners, kids],
            Relationships =
            [
                ReferenceCheck_Relationship("FK_kids_owner", owners, kids, (payload, link)),
            ],
        };
    }

    /// <summary>利用者のコード：主キーの値オブジェクトに、同じ型どうしの等値の演算子を足す（基底の演算子と候補が 2 つになる）</summary>
    private static GeneratedFile ReferenceCheck_KeyEqualitySource() =>
        new()
        {
            FileName = "Manual.OwnerIdValue.cs",
            Content = """
                #nullable enable
                #pragma warning disable CS0660, CS0661
                namespace Test.Ns;

                partial class OwnerIdValue
                {
                    public static bool operator ==(OwnerIdValue? left, OwnerIdValue? right) =>
                        left is null ? right is null : left.Equals(right);

                    public static bool operator !=(OwnerIdValue? left, OwnerIdValue? right) => !(left == right);
                }
                """,
        };

    /// <summary>
    /// 読み込んだ行（除外した列は未取得）のキーを、同じ値の別のインスタンスへ替えても、参照する子を答える（SQLite とインメモリ）
    /// </summary>
    private static ExecCheck ReferenceCheck_UnfetchedRow() =>
        new(
            "unfetched-value-is-read-by-an-equal-key",
            assembly =>
            {
                return ProbeKit.WithSqlite(
                    assembly,
                    ReferenceCheck_UnfetchedDiagram(),
                    async (provider, _) =>
                    {
                        var store = ProbeKit.Create(ProbeKit.Type(assembly, "InMemoryDataStore"));
                        var problems = new List<string>();

                        foreach (
                            var (name, owners, kids) in new[]
                            {
                                (
                                    "SQLite",
                                    provider.GetRequiredService(
                                        ProbeKit.Type(assembly, "IOwnerRepository")
                                    ),
                                    provider.GetRequiredService(
                                        ProbeKit.Type(assembly, "IKidRepository")
                                    )
                                ),
                                (
                                    "インメモリ",
                                    ProbeKit.Create(
                                        ProbeKit.Type(assembly, "InMemoryOwnerRepository"),
                                        store,
                                        null
                                    ),
                                    ProbeKit.Create(
                                        ProbeKit.Type(assembly, "InMemoryKidRepository"),
                                        store,
                                        null
                                    )
                                ),
                            }
                        )
                        {
                            await CallAsync(
                                owners,
                                "InsertAsync",
                                New("Owner", ("OwnerId", 1), ("Payload", new byte[] { 1, 2 }))
                            );
                            await CallAsync(
                                kids,
                                "InsertAsync",
                                New("Kid", ("KidId", 1), ("OwnerPayload", new byte[] { 1, 2 }))
                            );
                            var row = (await CallAsync(owners, "GetByIdAsync", Key()))!;
                            ProbeKit.Set(row, "OwnerId", Key());
                            var found = (
                                (IEnumerable)(await CallAsync(owners, "CheckReferencesAsync", row))!
                            )
                                .Cast<object>()
                                .Select(reference => ProbeKit.Get(reference, "ConstraintName"))
                                .ToList();

                            if (!found.SequenceEqual(new object?[] { "FK_kids_owner" }))
                            {
                                problems.Add(
                                    $"{name}: 参照が [{string.Join("; ", found)}]（期待 [FK_kids_owner]）"
                                );
                            }
                        }

                        return problems;
                    }
                );

                object Key() =>
                    ProbeKit.CallStatic(ProbeKit.Type(assembly, "OwnerIdValue"), "Create", 1L)!;

                object New(string entity, params (string Property, object Value)[] values)
                {
                    var row = ProbeKit.Create(ProbeKit.Type(assembly, entity + "Entity"));

                    foreach (var (property, value) in values)
                    {
                        var type = row.GetType().GetProperty(property)!.PropertyType;
                        ProbeKit.Set(
                            row,
                            property,
                            ProbeKit.CallStatic(
                                type,
                                "Create",
                                value is int number ? (long)number : value
                            )
                        );
                    }

                    return row;
                }

                static async Task<object?> CallAsync(object target, string method, object argument)
                {
                    var task = (Task)
                        ProbeKit.Call(target, method, argument, CancellationToken.None)!;
                    await task;

                    return task.GetType().GetProperty("Result")?.GetValue(task);
                }
            }
        );

    /// <summary>生成物の実体を作る（<paramref name="values"/> は列名と値の組。null の値も書く）</summary>
    private static object ReferenceCheck_New(
        Assembly assembly,
        string entity,
        params (string Property, object? Value)[] values
    )
    {
        var row = ProbeKit.Create(ProbeKit.Type(assembly, entity + "Entity"));

        foreach (var (property, value) in values)
        {
            ProbeKit.Set(row, property, value);
        }

        return row;
    }

    /// <summary>図の表へ入れておく行（親から順。外部キーは SQLite が検査する）</summary>
    private static IEnumerable<(string Entity, object Row)> ReferenceCheck_Seed(Assembly assembly)
    {
        (string, object) Customer(int id, string code, int? referrer) =>
            (
                "Customer",
                ReferenceCheck_New(
                    assembly,
                    "Customer",
                    ("CustomerId", id),
                    ("Code", code),
                    ("ReferrerId", referrer)
                )
            );
        (string, object) Order(int id, int? customer, int? approver, string? code) =>
            (
                "Order",
                ReferenceCheck_New(
                    assembly,
                    "Order",
                    ("OrderId", id),
                    ("CustomerId", customer),
                    ("ApproverId", approver),
                    ("CustomerCode", code)
                )
            );
        (string, object) Region(int id, string country, string? city) =>
            (
                "Region",
                ReferenceCheck_New(
                    assembly,
                    "Region",
                    ("RegionId", id),
                    ("Country", country),
                    ("City", city)
                )
            );
        (string, object) Store(int id, string? country, string? city) =>
            (
                "Store",
                ReferenceCheck_New(
                    assembly,
                    "Store",
                    ("StoreId", id),
                    ("Country", country),
                    ("City", city)
                )
            );
        (string, object) Tag(string id, string code, string? parent) =>
            (
                "Tag",
                ReferenceCheck_New(
                    assembly,
                    "Tag",
                    ("TagId", id),
                    ("Code", code),
                    ("ParentCode", parent)
                )
            );

        yield return Customer(1, "C1", null);
        yield return Customer(2, "C2", 1);
        yield return Customer(3, "C3", 3);
        yield return Customer(4, "C4", null);
        yield return Order(100, 1, 1, null);
        yield return Order(101, null, 2, "C2");
        // 外部キーの列が NULL の子の行（参照に数えない）
        yield return Order(102, null, null, null);
        yield return Region(1, "JP", "Tokyo");
        yield return Region(2, "JP", "Osaka");
        yield return Region(3, "US", "Tokyo");
        yield return Region(4, "JP", null);
        yield return Store(10, "JP", "Osaka");
        // 親の側の値が null の組（JP, NULL）と同じ値の子：NULL を IS NULL で照合すると参照に数えてしまう
        yield return Store(11, "JP", null);
        yield return Store(12, "US", "Tokyo");
        yield return Tag("A", "a", null);
        yield return Tag("B", "b", "a");
        yield return Tag("S", "s", "s");
    }

    /// <summary>Repository の <c>CheckReferencesAsync</c> が返した参照を <c>制約名:子の表:子の列,…->親の列,…:ON DELETE</c> の文字列に並べる</summary>
    private static async Task<IReadOnlyList<string>> ReferenceCheck_ReferencesAsync(
        Assembly assembly,
        IServiceProvider provider,
        string entity,
        object row
    )
    {
        var repository = provider.GetRequiredService(
            ProbeKit.Type(assembly, $"I{entity}Repository")
        );
        var task = (Task)
            ProbeKit.Call(repository, "CheckReferencesAsync", row, CancellationToken.None)!;
        await task;

        return ((IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!)
            .Cast<object>()
            .Select(reference =>
                $"{ProbeKit.Get(reference, "ConstraintName") ?? "(null)"}:{ProbeKit.Get(reference, "ChildTableName")}:"
                + $"{string.Join(",", QueryText_Strings(reference, "ChildPropertyNames"))}->"
                + string.Join(",", QueryText_Strings(reference, "PropertyNames"))
                + $":{ProbeKit.Get(reference, "OnDelete") ?? "(null)"}"
            )
            .ToList();
    }

    /// <summary>
    /// SQLite の Repository の <c>CheckReferencesAsync</c> で、図の表へ <see cref="ReferenceCheck_Seed"/> の行を入れた後に、
    /// 各 <paramref name="cases"/> の実体が返す参照が期待と並びまで一致する
    /// </summary>
    private static ExecCheck ReferenceCheck_Sqlite(
        string name,
        params (string Case, string Entity, Func<Assembly, object> Row, string[] Expected)[] cases
    ) =>
        new(
            name,
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    ReferenceCheck_Diagram(),
                    async (provider, _) =>
                    {
                        foreach (var (entity, row) in ReferenceCheck_Seed(assembly))
                        {
                            var repository = provider.GetRequiredService(
                                ProbeKit.Type(assembly, $"I{entity}Repository")
                            );
                            await (Task)
                                ProbeKit.Call(
                                    repository,
                                    "InsertAsync",
                                    row,
                                    CancellationToken.None
                                )!;
                        }

                        var problems = new List<string>();

                        foreach (var item in cases)
                        {
                            var actual = await ReferenceCheck_ReferencesAsync(
                                assembly,
                                provider,
                                item.Entity,
                                item.Row(assembly)
                            );

                            if (!actual.SequenceEqual(item.Expected))
                            {
                                problems.Add(
                                    $"{item.Case}: 参照が [{string.Join("; ", actual)}]（期待 [{string.Join("; ", item.Expected)}]）"
                                );
                            }
                        }

                        return problems;
                    }
                )
        );

    private const string ReferrerReference =
        "FK_customers_referrer:customers:ReferrerId->CustomerId:NoAction";
    private const string OrderCustomerReference =
        "FK_orders_customer:orders:CustomerId->CustomerId:Cascade";
    private const string OrderApproverReference =
        "FK_orders_approver:orders:ApproverId->CustomerId:SetNull";
    private const string OrderCodeReference =
        "FK_orders_customer_code:orders:CustomerCode->Code:SetDefault";
    private const string StoreRegionReference =
        "FK_stores_regions:stores:Country,City->Country,City:NoAction";
    private const string TagParentReference = "FK_tags_parent:tags:ParentCode->Code:NoAction";

    /// <summary>数えない 2 本の外部キーの警告（複合主キーの子・型の違う列）</summary>
    private static ExpectedDiagnostic[] ReferenceCheck_SkipWarnings() =>
        [
            ExpectedDiagnostic.Warning(
                nameof(Strings.CodeGen_Warning_ReferenceCheckChildWithoutSingleKey),
                "orders → order_lines (FK_order_lines_orders)",
                "orders",
                "order_lines"
            ),
            ExpectedDiagnostic.Warning(
                nameof(Strings.CodeGen_Warning_ReferenceCheckColumnTypeMismatch),
                "customers → logs (FK_logs_customers)",
                "customers",
                "logs.customer_ref",
                "long",
                "customers.customer_id",
                "int"
            ),
        ];

    private static IEnumerable<ScenarioRow<CodegenCase>> ReferenceCheckRows() =>
        [
            ReferenceCheckRow(
                "code-reference-check-contract-and-descriptors",
                "CheckReferencesAsync は共通面に 1 回だけ宣言し、実装は方言の基底が共有エンジンへ渡す。数える外部キーを持つ表だけが記述子を持ち、フックはどの表にも出る",
                ReferenceCheck_Diagram,
                ReferenceCheck_Options(),
                diagnostics: DiagnosticExpectation.Contains(ReferenceCheck_SkipWarnings()),
                compile: true,
                code:
                [
                    Member(
                        "IRemoteRepositoryCore<TEntity, TKey>",
                        "CheckReferencesAsync",
                        "Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(TEntity entity, CancellationToken cancellationToken = default(CancellationToken))"
                    ),
                    NoMember("ICustomerRepository", "CheckReferencesAsync"),
                    Calls(
                        "SqliteRepositoryCore<TEntity, TKey>",
                        "CheckReferencesAsync",
                        "ReferenceChecker.CheckAsync",
                        count: 1
                    ),
                    Type("CustomerReferenceChecks", kind: "class", modifiers: "internal static"),
                    Type("RegionReferenceChecks", kind: "class", modifiers: "internal static"),
                    Type("TagReferenceChecks", kind: "class", modifiers: "internal static"),
                    // 参照されない表と、数えない外部キー（複合主キーの子 order_lines）でしか参照されない表 orders
                    NoType("OrderReferenceChecks"),
                    NoMember("OrderRepository", "ReferenceConstraints"),
                    Member("OrderRepository", "CollectCustomReferenceChecks", modifiers: "partial"),
                    NoType("StoreReferenceChecks"),
                    NoType("LogReferenceChecks"),
                    NoMember("StoreRepository", "ReferenceConstraints"),
                    Member("CustomerRepository", "ReferenceConstraints"),
                    Member("StoreRepository", "CollectCustomReferenceChecks", modifiers: "partial"),
                    Member(
                        "CustomerRepository",
                        "CollectCustomReferenceChecks",
                        modifiers: "partial"
                    ),
                    // 主キーが null を取り得ない int の自己参照：自分の行の除外は無条件で、`is not null` の判定（常に真＝警告）を付けない
                    QueryText_NoNotNullPatternOn("entity.CustomerId"),
                ]
            ),
            ReferenceCheckRow(
                "code-reference-check-descriptors-public-when-layered",
                "層別出力では記述子を public にする（固定 infra と同じ規則。別の層の生成物が参照する）",
                ReferenceCheck_Diagram,
                ReferenceCheck_Options() with
                {
                    LayeredOutput = true,
                },
                diagnostics: DiagnosticExpectation.Contains(ReferenceCheck_SkipWarnings()),
                code: [Type("CustomerReferenceChecks", kind: "class", modifiers: "public static")]
            ),
            ReferenceCheckRow(
                "code-reference-check-inmemory-and-efcore-bases-share-engine",
                "インメモリと EF Core の基底も CheckReferencesAsync を共有エンジンへ渡す（記述子は契約の隣に 1 つで、実装先が共有する）",
                ReferenceCheck_Diagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateInMemoryRepositories = true,
                    GenerateEfCoreRepositories = true,
                },
                diagnostics: DiagnosticExpectation.Contains(ReferenceCheck_SkipWarnings()),
                compile: true,
                code:
                [
                    Calls(
                        "InMemoryRepositoryCore<TEntity, TKey>",
                        "CheckReferencesAsync",
                        "ReferenceChecker.CheckAsync",
                        count: 1
                    ),
                    Calls(
                        "EfCoreRepositoryCore<TEntity, TKey, TContext>",
                        "CheckReferencesAsync",
                        "ReferenceChecker.CheckAsync",
                        count: 1
                    ),
                    Type("CustomerReferenceChecks", kind: "class", modifiers: "internal static"),
                ]
            ),
            ReferenceCheckRow(
                "diag-reference-check-undefined-foreign-keys-not-counted-without-warning",
                "DDL が作らない外部キー（列ペア 0 件・図に無い子の列・図に無い親の列）は、警告もせずに数えない（記述子を出さず、フックは出す）",
                ReferenceCheck_UndefinedForeignKeysDiagram,
                ReferenceCheck_Options(),
                diagnostics: DiagnosticExpectation
                    .Contains()
                    .Without(
                        ExpectedDiagnostic.WarningAnyItems(
                            nameof(Strings.CodeGen_Warning_ReferenceCheckChildWithoutSingleKey)
                        ),
                        ExpectedDiagnostic.WarningAnyItems(
                            nameof(Strings.CodeGen_Warning_ReferenceCheckColumnTypeMismatch)
                        )
                    ),
                compile: true,
                code:
                [
                    NoType("CustomerReferenceChecks"),
                    NoMember("CustomerRepository", "ReferenceConstraints"),
                    Member(
                        "CustomerRepository",
                        "CollectCustomReferenceChecks",
                        modifiers: "partial"
                    ),
                ]
            ),
            ReferenceCheckRow(
                "diag-query-named-check-references-reserved-method-name",
                "名前付きクエリ CheckReferences は生成メソッド CheckReferencesAsync とぶつかるのでエラー",
                ReferenceCheck_ReservedQueryDiagram,
                ReferenceCheck_Options(),
                diagnostics: DiagnosticExpectation.Contains(
                    ExpectedDiagnostic.ErrorMentioning(
                        nameof(Strings.CodeGen_Query_ReservedMethodName),
                        "CheckReferencesAsync"
                    )
                )
            ),
            ReferenceCheckRow(
                "exec-reference-check-sqlite-answers",
                "SQLite で CheckReferencesAsync を実行：参照する外部キーごとに 1 件を図の順に返す（同じ親への 2 本・一意な列・複合の全列一致・自己参照の自分の行の除外・親の値が null の組と子の NULL の行は数えない・型の違う外部キーは数えない）",
                ReferenceCheck_Diagram,
                ReferenceCheck_Options(),
                diagnostics: DiagnosticExpectation.Contains(ReferenceCheck_SkipWarnings()),
                exec:
                [
                    ReferenceCheck_Sqlite(
                        "check-references",
                        (
                            "主キーへの 3 本（紹介・注文の顧客・承認者）",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 1),
                                    ("Code", "C1")
                                ),
                            [ReferrerReference, OrderCustomerReference, OrderApproverReference]
                        ),
                        (
                            "承認者と一意な列 code",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 2),
                                    ("Code", "C2")
                                ),
                            [OrderApproverReference, OrderCodeReference]
                        ),
                        (
                            "自分だけを参照する自己参照は数えない",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 3),
                                    ("Code", "C3")
                                ),
                            []
                        ),
                        (
                            "型の違う外部キー（logs）だけが参照する行は数えない",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 4),
                                    ("Code", "C4")
                                ),
                            []
                        ),
                        (
                            "まだ入れていない行も値で照合する（code が C2）",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 9),
                                    ("Code", "C2")
                                ),
                            [OrderCodeReference]
                        ),
                        (
                            "複合の外部キーの片方の列だけが一致する子は数えない",
                            "Region",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Region",
                                    ("RegionId", 1),
                                    ("Country", "JP"),
                                    ("City", "Tokyo")
                                ),
                            []
                        ),
                        (
                            "複合の外部キーの全列が一致する子",
                            "Region",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Region",
                                    ("RegionId", 2),
                                    ("Country", "JP"),
                                    ("City", "Osaka")
                                ),
                            [StoreRegionReference]
                        ),
                        (
                            "親の側の値に null を含む組は照合しない（同じ (JP, NULL) の子があっても）",
                            "Region",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Region",
                                    ("RegionId", 4),
                                    ("Country", "JP"),
                                    ("City", null)
                                ),
                            []
                        ),
                        (
                            "主キーが文字列の自己参照：ほかの行の参照",
                            "Tag",
                            assembly =>
                                ReferenceCheck_New(assembly, "Tag", ("TagId", "A"), ("Code", "a")),
                            [TagParentReference]
                        ),
                        (
                            "主キーが文字列の自己参照：自分の行だけの参照は数えない",
                            "Tag",
                            assembly =>
                                ReferenceCheck_New(assembly, "Tag", ("TagId", "S"), ("Code", "s")),
                            []
                        ),
                        (
                            "主キーが null の新しい行は自分の行として除外しない",
                            "Tag",
                            assembly =>
                                ReferenceCheck_New(assembly, "Tag", ("TagId", null), ("Code", "s")),
                            [TagParentReference]
                        )
                    ),
                ]
            ),
            ReferenceCheckRow(
                "exec-reference-check-unfetched-value-with-user-key-equality",
                "取得していない除外列を参照する外部キーは、保存した値を主キーで引いて数える（主キーの値オブジェクトに利用者が自分の == を足し、行のキーが別のインスタンスでも）",
                ReferenceCheck_UnfetchedDiagram,
                ReferenceCheck_Options() with
                {
                    GenerateValueObjects = true,
                    GenerateInMemoryRepositories = true,
                    ExcludeUnboundedBinaryColumns = true,
                },
                extraSources: [ReferenceCheck_KeyEqualitySource()],
                exec: [ReferenceCheck_UnfetchedRow()]
            ),
            ReferenceCheckRow(
                "exec-reference-check-sqlite-custom-hook-follows-diagram-checks",
                "利用者のフックが足した参照は、図の外部キーの答えの後ろに並び、メッセージをそのまま運ぶ（フックが null を返す行には何も足さない）",
                ReferenceCheck_Diagram,
                ReferenceCheck_Options(),
                diagnostics: DiagnosticExpectation.Contains(ReferenceCheck_SkipWarnings()),
                extraSources: [ReferenceCheck_HookSource()],
                exec:
                [
                    ReferenceCheck_Sqlite(
                        "check-references-with-hook",
                        (
                            "フックが足す行",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 2),
                                    ("Code", "C2")
                                ),
                            [
                                OrderApproverReference,
                                OrderCodeReference,
                                "archive_customer:archive:->CustomerId:(null)",
                            ]
                        ),
                        (
                            "フックが null を返す行",
                            "Customer",
                            assembly =>
                                ReferenceCheck_New(
                                    assembly,
                                    "Customer",
                                    ("CustomerId", 3),
                                    ("Code", "C3")
                                ),
                            []
                        )
                    ),
                    new ExecCheck(
                        "hook-message-is-carried",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                ReferenceCheck_Diagram(),
                                async (provider, _) =>
                                {
                                    var repository = provider.GetRequiredService(
                                        ProbeKit.Type(assembly, "ICustomerRepository")
                                    );
                                    var task = (Task)
                                        ProbeKit.Call(
                                            repository,
                                            "CheckReferencesAsync",
                                            ReferenceCheck_New(
                                                assembly,
                                                "Customer",
                                                ("CustomerId", 2),
                                                ("Code", "C2")
                                            ),
                                            CancellationToken.None
                                        )!;
                                    await task;
                                    var messages = (
                                        (IEnumerable)
                                            task.GetType().GetProperty("Result")!.GetValue(task)!
                                    )
                                        .Cast<object>()
                                        .Select(reference => ProbeKit.Get(reference, "Message"))
                                        .ToList();

                                    return messages.SequenceEqual(
                                        new object?[] { "kept in the archive" }
                                    )
                                        ? []
                                        :
                                        [
                                            $"メッセージが [{string.Join("; ", messages)}]（期待 [kept in the archive]）",
                                        ];
                                }
                            )
                    ),
                ]
            ),
        ];
}
