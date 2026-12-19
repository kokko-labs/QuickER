using System.Collections;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.GeneratedSyncFixture;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前付きクエリ・双方向同期・重複の事前チェック（QueryGenerationTests・SyncSupportGenerationTests・UniquenessGenerationTests） の、生成テキストの文字列で判定していたテストを、宣言の期待・実行の探針・解析の判定へ言い換えたもの
/// </summary>
/// <remarks>
/// 名前付きクエリの図は <c>CodegenCases.Dialects.cs</c> の <c>Dialects_QueryDiagram</c> など（元の QueryGenerationTests の Order エンティティと同じ）を使う。
/// 同期の行の図・オプションは <see cref="SyncFixtureDefinition"/>（実 <c>quicker generate</c> と同じ経路で、実効方言ごとの型マッパで解決する）。
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>この主題の行を作る（説明は <paramref name="testClass"/> ＋ "." ＋ 元のメソッド名）</summary>
    private static ScenarioRow<CodegenCase> QueryTextRow(
        string id,
        string testClass,
        string description,
        Func<ErDiagram> diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CodeRule>? code = null,
        IReadOnlyList<ExecCheck>? exec = null,
        IReadOnlyList<FileRule>? fileRules = null,
        IReadOnlyList<CodegenProbe>? probes = null,
        bool compile = false,
        string typeDialect = DialectNames.SqlServer,
        ReducedReferences? compileWithout = null,
        IReadOnlyList<GeneratedFile>? extraSources = null
    ) =>
        new(
            id,
            null,
            testClass + "." + description,
            new CodegenCase(
                diagram,
                options,
                typeDialect,
                DiagnosticExpectation.Contains(),
                FileRules: fileRules,
                Compile: compile,
                Probes: probes,
                ExtraSources: extraSources,
                Code: code,
                CompileWithout: compileWithout,
                Exec: exec
            )
        );

    private const string QueryClass = "QueryGenerationTests";
    private const string SyncClass = "SyncSupportGenerationTests";
    private const string UniquenessClass = "UniquenessGenerationTests";

    // ===== 名前付きクエリの図 =====

    /// <summary>QueryGenerationTests.Generate_ProjectionDto_DerivesNullabilityFromColumns の図（生 SQL の射影 5 フィールド）</summary>
    private static ErDiagram QueryText_ProjectionDtoDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetRows",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "OrderRow",
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = "SELECT ..." },
                        Fields =
                        {
                            // 列参照 × 非 NULL 列 → 非 NULL の値型
                            new ProjectionField
                            {
                                Name = "CustomerId",
                                SourceColumnId = Dialects_Column(order, "CustomerId").Id,
                            },
                            // 列参照 × NULL 許容列 → NULL 許容の参照型
                            new ProjectionField
                            {
                                Name = "Memo",
                                SourceColumnId = Dialects_Column(order, "Memo").Id,
                            },
                            // 列参照 × 明示 IsNullable=true → 列が非 NULL でも NULL 許容へ上書き
                            new ProjectionField
                            {
                                Name = "OptionalId",
                                SourceColumnId = Dialects_Column(order, "CustomerId").Id,
                                IsNullable = true,
                            },
                            // 自由フィールド → 既定で NULL 許容
                            new ProjectionField { Name = "Total", Type = "decimal(12,2)" },
                            // 自由フィールド × 明示 IsNullable=false → 非 NULL（参照型は null! 初期化）
                            new ProjectionField
                            {
                                Name = "Label",
                                Type = "string(50)",
                                IsNullable = false,
                            },
                        },
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_DanglingGuidReferences_WarnAndSkip の図（ダングリング参照 4 本と孤児クエリ）</summary>
    private static ErDiagram QueryText_DanglingDiagram()
    {
        var missingColumnId = Guid.NewGuid();
        var diagram = Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "ValidQuery",
                        Returns = QueryReturnShape.Count,
                        Condition = "Amount > 0",
                    },
                    new QueryDefinition
                    {
                        Name = "DanglingParameter",
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "typedId",
                                SourceColumnId = missingColumnId,
                            },
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "DanglingField",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "DanglingRow",
                        Fields =
                        {
                            new ProjectionField
                            {
                                Name = "Ghost",
                                SourceColumnId = missingColumnId,
                            },
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "DanglingOrderBy",
                        OrderBy = { new QueryOrdering { ColumnId = missingColumnId } },
                    },
                ]
        );

        // 存在しないエンティティを参照するクエリ（削除済みエンティティの残骸）
        diagram.Queries.Add(new QueryDefinition { EntityId = Guid.NewGuid(), Name = "Orphan" });
        return diagram;
    }

    /// <summary>生 SQL の一覧クエリ 1 本だけの図（1 本ごとの違いは名前・パラメータ・SQL）</summary>
    private static ErDiagram QueryText_RawListDiagram(
        string name,
        string sql,
        params QueryParameter[] parameters
    ) =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = name,
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Parameters = [.. parameters],
                        Sql = { ["sqlserver"] = sql },
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_RawSqlUndeclaredParameter_WarnsAndSkipsQuery の図（有効な 1 本と、宣言に無い @ghost を使う 1 本）</summary>
    private static ErDiagram QueryText_UndeclaredParameterDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetGood",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Parameters =
                        {
                            new QueryParameter { Name = "customerId", Type = "int32" },
                        },
                        Sql =
                        {
                            ["sqlserver"] =
                                "SELECT * FROM [Order] WHERE [CustomerId] = @customerId",
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "GetBad",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Parameters =
                        {
                            new QueryParameter { Name = "customerId", Type = "int32" },
                        },
                        Sql = { ["sqlserver"] = "SELECT * FROM [Order] WHERE [X] = @ghost" },
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_RawSqlWithConditionAndOrder_WarnsIgnored の図</summary>
    private static ErDiagram QueryText_ConditionAndOrderDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "ListBigOrders",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Parameters =
                        {
                            new QueryParameter { Name = "minAmount", Type = "decimal(12,2)" },
                        },
                        Condition = "Amount >= @minAmount",
                        OrderBy =
                        {
                            new QueryOrdering
                            {
                                ColumnId = Dialects_Column(order, "Amount").Id,
                                Descending = true,
                            },
                        },
                        Sql =
                        {
                            ["sqlserver"] =
                                "SELECT * FROM [Order] WHERE [Amount] >= @minAmount ORDER BY [Amount] DESC",
                        },
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_ProjectionNotNullOverrideOnNullableValueColumn_SkipsWithWarning の図</summary>
    private static ErDiagram QueryText_ForcedRowsDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(withQuantity: true),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetForcedRows",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "ForcedRow",
                        Fields =
                        {
                            new ProjectionField
                            {
                                Name = "Quantity",
                                SourceColumnId = Dialects_Column(order, "Quantity").Id,
                                IsNullable = false,
                            },
                        },
                    },
                    new QueryDefinition { Name = "ListAll", Returns = QueryReturnShape.List },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_SkippedProjectionQuery_ReleasesItsResultTypeName の図</summary>
    private static ErDiagram QueryText_SkippedProjectionDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(withQuantity: true),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "Skipped",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "SharedRow",
                        Fields =
                        {
                            new ProjectionField
                            {
                                Name = "Quantity",
                                SourceColumnId = Dialects_Column(order, "Quantity").Id,
                                IsNullable = false,
                            },
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "Valid",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "SharedRow",
                        Fields =
                        {
                            new ProjectionField
                            {
                                Name = "Amount",
                                SourceColumnId = Dialects_Column(order, "Amount").Id,
                            },
                        },
                    },
                ]
        );

    // ===== 重複の事前チェックの図 =====

    /// <summary>
    /// UniquenessGenerationTests のコンストラクタと CreateDiagram の図（OrderId が主キー・Code が NOT NULL の nvarchar(20)・Memo が NULL 許容の nvarchar(200)）。
    /// <paramref name="constraints"/> は Code・Memo の列から一意制約を作る
    /// </summary>
    private static ErDiagram QueryText_UniquenessDiagram(
        Func<Column, Column, IEnumerable<UniqueConstraint>>? constraints = null,
        bool codeIsKey = false
    )
    {
        var code = new Column
        {
            Name = "Code",
            DataType = "nvarchar(20)",
            IsNullable = false,
            IsPrimaryKey = codeIsKey,
        };
        var memo = new Column { Name = "Memo", DataType = "nvarchar(200)" };
        var order = new Entity
        {
            TableName = "Order",
            Columns =
            {
                new Column
                {
                    Name = "OrderId",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                code,
                memo,
            },
        };

        foreach (var constraint in constraints?.Invoke(code, memo) ?? [])
        {
            order.UniqueConstraints.Add(constraint);
        }

        return new ErDiagram { Entities = { order } };
    }

    /// <summary>UniquenessGenerationTests.CreateOptions：QuickER 版 Repository＋EditModel の標準オプション</summary>
    private static CodeGenerationOptions QueryText_UniquenessOptions() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            GenerateEditModels = true,
        };

    /// <summary>名前つきの Memo の一意制約と、名前なしの (Code, Memo) の複合一意制約（元の Entity 属性・EditModel の制約テーブルのテスト）</summary>
    private static IEnumerable<UniqueConstraint> QueryText_MemoAndCompositeConstraints(
        Column code,
        Column memo
    ) =>
        [
            new UniqueConstraint { Name = "UQ_Order_Memo", ColumnIds = { memo.Id } },
            new UniqueConstraint { ColumnIds = { code.Id, memo.Id } },
        ];

    // ===== 同期の図 =====

    /// <summary>SyncSupportGenerationTests.SyncTables_CycleDoesNotPullOutsideChildBeforeParent の図（users ⇄ teams が循環し、comments が users を参照する）</summary>
    private static ErDiagram QueryText_SyncCycleDiagram()
    {
        static Entity Table(string name, out Column id)
        {
            id = new Column
            {
                Name = "id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            };
            return new Entity { TableName = name, Columns = [id] };
        }

        static Column AddForeignKey(Entity entity, string name)
        {
            var column = new Column { Name = name, DataType = "int" };
            entity.Columns.Add(column);
            return column;
        }

        static Relationship Reference(
            Entity parent,
            Column parentKey,
            Entity child,
            Column childKey
        ) =>
            new()
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new RelationshipColumnPair(parentKey.Id, childKey.Id)],
            };

        var comments = Table("comments", out _);
        var users = Table("users", out var userId);
        var teams = Table("teams", out var teamId);
        var commentUser = AddForeignKey(comments, "user_id");
        var userTeam = AddForeignKey(users, "team_id");
        var teamLead = AddForeignKey(teams, "lead_user_id");

        return new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities = [comments, users, teams],
            Relationships =
            [
                Reference(users, userId, comments, commentUser),
                Reference(teams, teamId, users, userTeam),
                Reference(users, userId, teams, teamLead),
            ],
        };
    }

    /// <summary>SyncSupportGenerationTests.VersionlessEndpointMap_EmittedOnlyWhenAVersionlessTableExists の版なしテーブルを外した図</summary>
    private static ErDiagram QueryText_SyncWithoutVersionlessTableDiagram()
    {
        var diagram = SyncFixtureDefinition.Build();
        var removed = diagram.Entities.Where(e => e.TableName == "sync_notes").ToList();
        diagram.Relationships.RemoveAll(r =>
            removed.Any(e => e.Id == r.SourceEntityId || e.Id == r.TargetEntityId)
        );
        diagram.Entities.RemoveAll(e => e.TableName == "sync_notes");
        return diagram;
    }

    /// <summary>SyncSupportGenerationTests.SyncSupport_AllowsAllVersionlessDiagram の図（rowversion 列を全削除）</summary>
    private static ErDiagram QueryText_SyncAllVersionlessDiagram()
    {
        var diagram = SyncFixtureDefinition.Build();

        foreach (var entity in diagram.Entities)
        {
            entity.Columns.RemoveAll(column => column.DataType == "rowversion");
        }

        return diagram;
    }

    /// <summary>SyncSupportGenerationTests.SyncKeyText_DecimalPrimaryKey_NormalizesScale の図（sync_orders.order_id を decimal(10,2) にする）</summary>
    private static ErDiagram QueryText_SyncDecimalOrderKeyDiagram()
    {
        var diagram = SyncFixtureDefinition.Build();
        diagram
            .Entities.First(e => e.TableName == "sync_orders")
            .Columns.First(c => c.Name == "order_id")
            .DataType = "decimal(10,2)";
        return diagram;
    }

    /// <summary>
    /// SyncSupportGenerationTests.ParentReferences_CoverSelfReferenceAndSkipWhatCannotBeKeyed の図（自己参照・一意制約の列を参照する外部キー・
    /// 同期対象でない親＝複合主キーへの外部キーを足す）
    /// </summary>
    private static ErDiagram QueryText_SyncParentReferenceDiagram()
    {
        var diagram = SyncFixtureDefinition.Build();
        var order = diagram.Entities.Single(entity => entity.TableName == "sync_orders");
        var note = diagram.Entities.Single(entity => entity.TableName == "sync_notes");
        var orderKey = order.Columns.Single(column => column.IsPrimaryKey);
        var orderName = order.Columns.Single(column => column.Name == "customer_name");

        // 自己参照（NULL 許容）
        var parentOrder = new Column
        {
            Id = Guid.NewGuid(),
            Name = "parent_order_id",
            DataType = "int",
            IsNullable = true,
        };
        order.Columns.Add(parentOrder);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = Guid.NewGuid(),
                SourceEntityId = order.Id,
                TargetEntityId = order.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = { new RelationshipColumnPair(orderKey.Id, parentOrder.Id) },
            }
        );

        // 一意制約の列（主キーでない）を参照する外部キー（同じ親子の 2 本目はナビゲーション名が重なるので別テーブル）
        var tagOwner = new Column
        {
            Id = Guid.NewGuid(),
            Name = "owner_name",
            DataType = "nvarchar(50)",
            IsNullable = true,
        };
        var tag = new Entity
        {
            Id = Guid.NewGuid(),
            TableName = "sync_tags",
            Columns =
            {
                new Column
                {
                    Id = Guid.NewGuid(),
                    Name = "tag_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                tagOwner,
            },
        };
        diagram.Entities.Add(tag);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = Guid.NewGuid(),
                SourceEntityId = order.Id,
                TargetEntityId = tag.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = { new RelationshipColumnPair(orderName.Id, tagOwner.Id) },
            }
        );

        // 同期対象でない親（複合主キー＝Repository 契約が無い）への外部キー
        var category = new Entity
        {
            Id = Guid.NewGuid(),
            TableName = "categories",
            Columns =
            {
                new Column
                {
                    Id = Guid.NewGuid(),
                    Name = "region",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = Guid.NewGuid(),
                    Name = "code",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        diagram.Entities.Add(category);
        var noteRegion = new Column
        {
            Id = Guid.NewGuid(),
            Name = "region",
            DataType = "int",
            IsNullable = true,
        };
        var noteCode = new Column
        {
            Id = Guid.NewGuid(),
            Name = "code",
            DataType = "int",
            IsNullable = true,
        };
        note.Columns.Add(noteRegion);
        note.Columns.Add(noteCode);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = Guid.NewGuid(),
                SourceEntityId = category.Id,
                TargetEntityId = note.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs =
                {
                    new RelationshipColumnPair(category.Columns[0].Id, noteRegion.Id),
                    new RelationshipColumnPair(category.Columns[1].Id, noteCode.Id),
                },
            }
        );

        return diagram;
    }

    // ===== 同期の実行の探針の補助（生成物の GeneratedSyncTables の記述子を反射で読む） =====

    /// <summary>生成物の <c>GeneratedSyncTables</c> の記述子 1 つ（プロパティ名は <c>SyncOrder</c> など）</summary>
    private static object QueryText_SyncDescriptor(Assembly assembly, string property) =>
        ProbeKit.GetStatic(ProbeKit.Type(assembly, "GeneratedSyncTables"), property)
        ?? throw new InvalidOperationException($"記述子 {property} が null");

    /// <summary>生成物の <c>GeneratedSyncTables</c> の全部の記述子（プロパティ名と値）</summary>
    private static IReadOnlyList<(string Name, object Descriptor)> QueryText_SyncDescriptors(
        Assembly assembly
    ) =>
        ProbeKit
            .Type(assembly, "GeneratedSyncTables")
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType.GetProperty("ParentReferences") is not null)
            .Select(property => (property.Name, property.GetValue(null)!))
            .ToList();

    /// <summary>文字列の並びのプロパティを読む</summary>
    private static IReadOnlyList<string> QueryText_Strings(object target, string property) =>
        ((IEnumerable)ProbeKit.Get(target, property)!).Cast<string>().ToList();

    /// <summary>
    /// 記述子の親参照を、<paramref name="entityType"/> の行の <paramref name="property"/> に <paramref name="value"/> を置いて読み、
    /// 親のテーブル名とキーの文字列（親が無ければ null）の組にする
    /// </summary>
    private static IReadOnlyList<(string Parent, string? Key)> QueryText_ParentKeys(
        Assembly assembly,
        object descriptor,
        string entityType,
        string property,
        object? value
    )
    {
        var entity = ProbeKit.Create(ProbeKit.Type(assembly, entityType));
        ProbeKit.Set(entity, property, value);

        return ((IEnumerable)ProbeKit.Get(descriptor, "ParentReferences")!)
            .Cast<object>()
            .Select(reference =>
                (
                    (string)ProbeKit.Get(reference, "ParentTableName")!,
                    (string?)
                        ((Delegate)ProbeKit.Get(reference, "ReadParentKeyText")!).DynamicInvoke(
                            entity
                        )
                )
            )
            .ToList();
    }

    /// <summary>名前が <paramref name="names"/> のどれかを含む型が 1 つも無い（同期の型の不在）</summary>
    private static CodeRule QueryText_NoTypeNamedLike(params string[] names) =>
        NoTypes(
            $"名前に [{string.Join(", ", names)}] のどれかを含む",
            type => names.Any(name => type.Name.Contains(name, StringComparison.Ordinal))
        );

    /// <summary>型の宣言の構文木に、単純名 <paramref name="name"/> の識別子（型・メンバーの参照）が 1 つも現れない</summary>
    private static CodeRule QueryText_NoIdentifierUse(string name) =>
        NoTypes(
            $"{name} を参照する",
            type =>
                type.DeclaringSyntaxReferences.Any(reference =>
                    reference
                        .GetSyntax()
                        .DescendantNodes()
                        .OfType<IdentifierNameSyntax>()
                        .Any(identifier => identifier.Identifier.ValueText == name)
                )
        );

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryTextRows() =>
        [
            .. QueryTextDslRows(),
            .. QueryTextUniquenessExecRows(),
            .. QueryTextSyncRows(),
            // ===== QueryGenerationTests =====
            QueryTextRow(
                "code-query-projection-dto-nullability-from-columns",
                QueryClass,
                "Generate_ProjectionDto_DerivesNullabilityFromColumns",
                QueryText_ProjectionDtoDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member(
                        "OrderRow",
                        "CustomerId",
                        "int CustomerId { get; set; }",
                        modifiers: "public"
                    ),
                    Member("OrderRow", "Memo", "string? Memo { get; set; }", modifiers: "public"),
                    Member(
                        "OrderRow",
                        "OptionalId",
                        "int? OptionalId { get; set; }",
                        modifiers: "public"
                    ),
                    Member(
                        "OrderRow",
                        "Total",
                        "decimal? Total { get; set; }",
                        modifiers: "public"
                    ),
                    Member("OrderRow", "Label", "string Label { get; set; }", modifiers: "public"),
                ]
            ),
            QueryTextRow(
                "compile-query-projection-dto-non-null-reference-initializer",
                QueryClass,
                "Generate_ProjectionDto_DerivesNullabilityFromColumns（Label の `= null!` は Nullable 有効の警告ゼロのコンパイルで担保。EF Core × 生 SQL は手動実装＝素のコンパイルが CS0535 のため EF Core を外す）",
                QueryText_ProjectionDtoDiagram,
                Dialects_QueryRepositoryOnlyOptions(),
                compile: true
            ),
            QueryTextRow(
                "code-query-dangling-references-skipped-valid-kept",
                QueryClass,
                "Generate_DanglingGuidReferences_WarnAndSkip",
                QueryText_DanglingDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "ValidQueryAsync"),
                    Text_NoTypeDeclaring("DanglingParameterAsync"),
                    Text_NoTypeDeclaring("DanglingFieldAsync"),
                    Text_NoTypeDeclaring("DanglingOrderByAsync"),
                    Text_NoTypeDeclaring("OrphanAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-blank-sql-contract-only",
                QueryClass,
                "Generate_BlankSql_IsTreatedAsManual",
                () => QueryText_RawListDiagram("GetBlank", "   \r\n  "),
                Dialects_QueryOptions(),
                code:
                [
                    Member(
                        "IOrderRepository",
                        "GetBlankAsync",
                        "Task<IReadOnlyList<OrderEntity>> GetBlankAsync(CancellationToken cancellationToken = default(CancellationToken))"
                    ),
                    Type("OrderRepository", kind: "class"),
                    NoMember("OrderRepository", "GetBlankAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-raw-sql-undeclared-parameter-skips-only-bad",
                QueryClass,
                "Generate_RawSqlUndeclaredParameter_WarnsAndSkipsQuery",
                QueryText_UndeclaredParameterDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "GetGoodAsync"),
                    Text_NoTypeDeclaring("GetBadAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-raw-sql-unused-parameter-still-generated",
                QueryClass,
                "Generate_RawSqlUnusedParameter_WarnsButGenerates",
                () =>
                    QueryText_RawListDiagram(
                        "ListEverything",
                        "SELECT * FROM [Order]",
                        new QueryParameter { Name = "unused", Type = "int32" }
                    ),
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "ListEverythingAsync"),
                    Member("OrderRepository", "ListEverythingAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-raw-sql-multiple-statements-still-generated",
                QueryClass,
                "Generate_RawSqlMultipleStatements_WarnsButGenerates",
                () =>
                    QueryText_RawListDiagram(
                        "GetTwo",
                        "SELECT * FROM [Order]; SELECT * FROM [Order]"
                    ),
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "GetTwoAsync"),
                    Member("OrderRepository", "GetTwoAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-no-queries-contract-has-no-query-members",
                QueryClass,
                "Generate_NoQueries_KeepsContractFreeOfQueryMembers",
                () => Dialects_QueryDiagram(Dialects_QueryOrder(), _ => []),
                Dialects_QueryOptions(),
                code:
                [
                    Type(
                        "IOrderRepository",
                        kind: "interface",
                        modifiers: "public partial",
                        interfaces: ["IRepository<OrderEntity, int>"]
                    ),
                    NoTypes(
                        "IOrderRepository が自分でメンバーを宣言する",
                        type =>
                            type.Name == "IOrderRepository"
                            && type.GetMembers().Any(member => !member.IsImplicitlyDeclared)
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "contract-inherits-check-uniqueness",
                        assembly =>
                        {
                            var contract = ProbeKit.Type(assembly, "IOrderRepository");
                            var found = contract
                                .GetInterfaces()
                                .SelectMany(face => face.GetMethods())
                                .Where(method => method.Name == "CheckUniquenessAsync")
                                .ToList();

                            return found.Count == 1
                                ? []
                                :
                                [
                                    $"継承した CheckUniquenessAsync が {found.Count} 個（期待 1 個）",
                                ];
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-query-raw-sql-with-condition-and-order-still-generated",
                QueryClass,
                "Generate_RawSqlWithConditionAndOrder_WarnsIgnored",
                QueryText_ConditionAndOrderDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "ListBigOrdersAsync"),
                    Member("OrderRepository", "ListBigOrdersAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-not-null-override-on-nullable-value-column-skipped",
                QueryClass,
                "Generate_ProjectionNotNullOverrideOnNullableValueColumn_SkipsWithWarning",
                QueryText_ForcedRowsDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Text_NoTypeDeclaring("GetForcedRowsAsync"),
                    NoType("ForcedRow"),
                    Member("IOrderRepository", "ListAllAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-skipped-projection-releases-result-type-name",
                QueryClass,
                "Generate_SkippedProjectionQuery_ReleasesItsResultTypeName",
                QueryText_SkippedProjectionDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member("IOrderRepository", "ValidAsync"),
                    Text_NoTypeDeclaring("SkippedAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-guidkey-string-match-skips-partial-only",
                QueryClass,
                "Generate_StringMatchOnGuidKeyColumn_SkipsOnlyPartialMatches",
                Dialects_GuidKeyTagDiagram,
                Dialects_QueryOptions() with
                {
                    GenerateValueObjects = true,
                    UseGuidKeyForStringPrimaryKey = true,
                },
                code:
                [
                    Member("ITagRepository", "ExactLikeAsync"),
                    Member("ITagRepository", "NotExactLikeAsync"),
                    Member("ITagRepository", "EqualityAsync"),
                    Member("ITagRepository", "OtherColumnStillMatchesAsync"),
                    Text_NoTypeDeclaring("PartialLikeAsync"),
                    Text_NoTypeDeclaring("ContainsMatchAsync"),
                    Text_NoTypeDeclaring("NegatedStartsWithAsync"),
                ]
            ),
            // ===== SyncSupportGenerationTests =====
            QueryTextRow(
                "code-sync-off-emits-no-sync-types",
                SyncClass,
                "SyncSupportOff_EmitsNoSyncTypes",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options with
                {
                    GenerateSyncSupport = false,
                },
                code:
                [
                    QueryText_NoTypeNamedLike("SyncEngine", "SyncTable", "SyncLocalTracking"),
                    NoType("RemoteSyncOperations"),
                    NoType("HttpSyncServerSource"),
                    Text_NoTypeDeclaring("AddGeneratedSyncSupport"),
                    Text_NoTypeDeclaring("MapSyncEndpoints"),
                    Text_NoTypeDeclaring("RequireSyncSources"),
                    Text_NoTypeDeclaring("AddGeneratedHttpSyncSources"),
                    QueryText_NoIdentifierUse("IServiceProviderIsService"),
                ],
                fileRules:
                [
                    new FileRule(
                        SyncFixtureDefinition.RemoteServerOutputFileName,
                        Count: 1,
                        AnyDirectory: true
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-without-remote-services-has-no-http-transport",
                SyncClass,
                "SyncSupportWithoutRemoteServices_EmitsNoHttpTransport",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options with
                {
                    GenerateRemoteServices = false,
                },
                code:
                [
                    Type("SyncEngine", kind: "class", modifiers: "public sealed"),
                    Type(
                        "DirectSyncSource<TEntity, TKey>",
                        kind: "class",
                        modifiers: "public sealed"
                    ),
                    Member(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedDirectSyncSources"
                    ),
                    NoType("RemoteSyncOperations"),
                    NoType("RemoteSyncChangesRequest"),
                    NoType("HttpSyncServerSource"),
                    Text_NoTypeDeclaring("AddGeneratedHttpSyncSources"),
                    Text_NoTypeDeclaring("MapSyncEndpoints"),
                    // リモートを生成しない構成の DI の説明は、直結の差分ソースだけを書き、HTTP との差し替えを書かない
                    XmlDocFragment(
                        "GeneratedSyncServiceCollectionExtensions",
                        null,
                        "remarks",
                        "registers the differential sources: <c>AddGeneratedDirectSyncSources</c>"
                    ),
                    XmlDocFragment(
                        "GeneratedSyncServiceCollectionExtensions",
                        null,
                        "remarks",
                        "either",
                        present: false
                    ),
                    XmlDocFragment(
                        "GeneratedSyncServiceCollectionExtensions",
                        null,
                        "remarks",
                        "Swapping direct for remote",
                        present: false
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-on-emits-engine-and-per-entity-code",
                SyncClass,
                "SyncSupportOn_EmitsEngineAndPerEntityCode",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    Type("SyncEngine", kind: "class", modifiers: "public sealed"),
                    Type("SyncTable", kind: "class", modifiers: "public abstract"),
                    Type("SyncTable<TEntity, TKey>", kind: "class", modifiers: "public sealed"),
                    Type(
                        "DirectSyncSource<TEntity, TKey>",
                        kind: "class",
                        modifiers: "public sealed"
                    ),
                    Type("GeneratedSyncTables", kind: "class", modifiers: "public static"),
                    Member(
                        "GeneratedSyncTables",
                        "SyncOrder",
                        "SyncTableDescriptor<SyncOrderEntity, int> SyncOrder { get; }",
                        modifiers: "public static"
                    ),
                    Member(
                        "GeneratedSyncTables",
                        "SyncOrderLine",
                        "SyncTableDescriptor<SyncOrderLineEntity, int> SyncOrderLine { get; }",
                        modifiers: "public static"
                    ),
                    Member("GeneratedSyncServiceCollectionExtensions", "AddGeneratedSyncSupport"),
                    NoType("SyncOrderSyncTable"),
                    NoType("SyncOrderDirectSyncSource"),
                    // エンジンは 1 つ：記録のジャーナル・記録のデコレータ・グラフの記録器・表の契約の型を宣言しない
                    QueryText_NoTypeNamedLike("SyncJournal", "Journaling"),
                    NoType("ISyncTable"),
                    NoType("SyncGraphRecorder"),
                    // リモートを生成する構成の DI の説明は、直結と HTTP の差分ソースと、その差し替えを書く
                    XmlDocFragment(
                        "GeneratedSyncServiceCollectionExtensions",
                        null,
                        "remarks",
                        "registers the differential sources, either <c>AddGeneratedDirectSyncSources</c>"
                    ),
                    XmlDocFragment(
                        "GeneratedSyncServiceCollectionExtensions",
                        null,
                        "remarks",
                        "Swapping direct for remote is a change of that one line"
                    ),
                ]
            ),
            QueryTextRow(
                "probe-sync-key-text-decimal-order-key-scale",
                SyncClass,
                "SyncKeyText_DecimalPrimaryKey_NormalizesScale（sync_orders.order_id を decimal(10,2) にした同じ図で、探針 SyncKeyText が往復・指数表記を使わないこと・指数表記のテキストも読むことを実行で確かめる）",
                QueryText_SyncDecimalOrderKeyDiagram,
                SyncFixtureDefinition.Options,
                probes: [CodegenProbe.SyncKeyText]
            ),
            QueryTextRow(
                "code-sync-cycle-keeps-outside-child-after-parent",
                SyncClass,
                "SyncTables_CycleDoesNotPullOutsideChildBeforeParent",
                QueryText_SyncCycleDiagram,
                SyncFixtureDefinition.Options,
                code:
                [
                    CreationOrder(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        [
                            "SyncTable<UserEntity, int>",
                            "SyncTable<CommentEntity, int>",
                            "SyncTable<TeamEntity, int>",
                        ]
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-tables-registered-in-foreign-key-order",
                SyncClass,
                "SyncTables_AreRegisteredInForeignKeyOrder",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    CreationOrder(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        ["SyncTable<SyncOrderEntity, int>", "SyncTable<SyncOrderLineEntity, int>"]
                    ),
                    // 登録はエンジンを組む：開くたびの確認・ローカルの行を読み書きする口・エンジンを作り、
                    // ローカルの接続ファクトリの登録を確認つきの包みへ差し替える
                    Creates(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        "SyncLocalTrackingGuard",
                        [
                            "synchronised",
                            "GeneratedSyncServiceCollectionExtensions.DiagramExcludedTableNames",
                        ]
                    ),
                    Creates(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        "SqliteLocalRowStore",
                        ["?"]
                    ),
                    Creates(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        "SyncEngine",
                        ["tables"]
                    ),
                    Calls(
                        "GeneratedSyncServiceCollectionExtensions",
                        "AddGeneratedSyncEngine",
                        "ObserveLocalConnections",
                        count: 1
                    ),
                    Creates(
                        "GeneratedSyncServiceCollectionExtensions",
                        "ObserveLocalConnections",
                        "ObservedSqlConnectionFactory",
                        ["?", "?"],
                        count: 2
                    ),
                    NoMember("GeneratedSyncServiceCollectionExtensions", "AddSyncTable"),
                    NoMember("GeneratedSyncServiceCollectionExtensions", "Decorate"),
                ]
            ),
            QueryTextRow(
                "code-sync-versionless-endpoint-map-with-versionless-table",
                SyncClass,
                "VersionlessEndpointMap_EmittedOnlyWhenAVersionlessTableExists（版なしテーブルが在る図）",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    Member(
                        "GeneratedRemoteEndpoints",
                        "MapVersionlessSyncEndpoints",
                        modifiers: "private static"
                    ),
                    CallArguments(
                        "GeneratedRemoteEndpoints",
                        "MapGeneratedRemoteEndpoints",
                        "MapVersionlessSyncEndpoints<SyncNoteEntity, int>",
                        ["group", "\"SyncNote\""]
                    ),
                    Calls(
                        "GeneratedRemoteEndpoints",
                        "MapGeneratedRemoteEndpoints",
                        "MapSyncEndpoints<SyncOrderEntity, int>",
                        count: 1
                    ),
                    Calls(
                        "GeneratedRemoteEndpoints",
                        "MapGeneratedRemoteEndpoints",
                        "MapVersionlessSyncEndpoints<SyncOrderEntity, int>",
                        count: 0
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-versionless-endpoint-map-absent-without-versionless-table",
                SyncClass,
                "VersionlessEndpointMap_EmittedOnlyWhenAVersionlessTableExists（版なしテーブルを外した図）",
                QueryText_SyncWithoutVersionlessTableDiagram,
                SyncFixtureDefinition.Options,
                code:
                [
                    NoMember("GeneratedRemoteEndpoints", "MapVersionlessSyncEndpoints"),
                    Member(
                        "GeneratedRemoteEndpoints",
                        "MapSyncEndpoints",
                        modifiers: "private static"
                    ),
                    CallArguments(
                        "GeneratedRemoteEndpoints",
                        "MapGeneratedRemoteEndpoints",
                        "MapSyncEndpoints<SyncOrderEntity, int>",
                        ["group", "\"SyncOrder\""]
                    ),
                    ReferencesSymbol(
                        "GeneratedRemoteEndpoints",
                        null,
                        "RemoteSyncOperations.Ceiling"
                    ),
                ]
            ),
            QueryTextRow(
                "exec-sync-all-versionless-descriptors",
                SyncClass,
                "SyncSupport_AllowsAllVersionlessDiagram",
                QueryText_SyncAllVersionlessDiagram,
                SyncFixtureDefinition.Options,
                exec:
                [
                    new ExecCheck(
                        "all-descriptors-versionless",
                        assembly =>
                        {
                            var descriptors = QueryText_SyncDescriptors(assembly);
                            var problems = new List<string>();

                            if (descriptors.Count == 0)
                            {
                                problems.Add("記述子が 1 つも無い");
                            }

                            foreach (var (name, descriptor) in descriptors)
                            {
                                if (ProbeKit.Get(descriptor, "IsVersionless") is not true)
                                {
                                    problems.Add($"{name}: IsVersionless が true でない");
                                }

                                if (ProbeKit.Get(descriptor, "ServerChangesSql") is not "")
                                {
                                    problems.Add($"{name}: ServerChangesSql が未設定でない");
                                }
                            }

                            return problems;
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-binary-columns-absent-without-excluded-columns",
                SyncClass,
                "SyncBinaryColumns_AreAbsentWithoutExcludedColumns",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options with
                {
                    ExcludeUnboundedBinaryColumns = false,
                },
                code:
                [
                    Type("ISyncBinaryColumns<TKey>", kind: "interface", modifiers: "public"),
                    Text_NoTypeDeclaring("ReadAttachmentAsync"),
                    Text_NoTypeDeclaring("WriteAttachmentAsync"),
                ],
                exec:
                [
                    new ExecCheck(
                        "descriptors-carry-no-unbounded-binary-columns",
                        assembly =>
                            QueryText_SyncDescriptors(assembly)
                                .Where(item =>
                                    QueryText_Strings(
                                        item.Descriptor,
                                        "UnboundedBinaryColumnNames"
                                    ).Count > 0
                                )
                                .Select(item =>
                                    $"{item.Name}: UnboundedBinaryColumnNames が空でない"
                                )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-sync-descriptors-carry-parent-references-and-referencing-tables",
                SyncClass,
                "Descriptors_CarryParentReferencesAndReferencingTables",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                exec:
                [
                    new ExecCheck(
                        "parent-references-and-referencing-tables",
                        assembly =>
                        {
                            var problems = new List<string>();
                            var line = QueryText_SyncDescriptor(assembly, "SyncOrderLine");
                            var order = QueryText_SyncDescriptor(assembly, "SyncOrder");

                            var lineKeys = QueryText_ParentKeys(
                                assembly,
                                line,
                                "SyncOrderLineEntity",
                                "OrderId",
                                5
                            );

                            if (!lineKeys.SequenceEqual([("sync_orders", "5")]))
                            {
                                problems.Add(
                                    $"SyncOrderLine の親参照が [{string.Join(", ", lineKeys)}]（期待 [(sync_orders, 5)]）"
                                );
                            }

                            if (
                                ((IEnumerable)ProbeKit.Get(order, "ParentReferences")!)
                                    .Cast<object>()
                                    .Any()
                            )
                            {
                                problems.Add("SyncOrder の ParentReferences が空でない");
                            }

                            if (
                                QueryText_Strings(order, "UnlistedReferencingTableNames").Count != 0
                            )
                            {
                                problems.Add(
                                    "SyncOrder の UnlistedReferencingTableNames が空でない"
                                );
                            }

                            return problems;
                        }
                    ),
                ]
            ),
            // 元の図は主キーが NULL 許容だったが、その形は今の製品では同期つきの生成物がコンパイルできない（製品の候補・別の区切りで直す）。
            // 生成物を動かして確かめるために主キーを NOT NULL にした。表明の中身（自己参照・キーにできないものを飛ばす）は元と同じ
            QueryTextRow(
                "exec-sync-parent-references-self-reference-and-unkeyable-skipped",
                SyncClass,
                "ParentReferences_CoverSelfReferenceAndSkipWhatCannotBeKeyed",
                QueryText_SyncParentReferenceDiagram,
                SyncFixtureDefinition.Options,
                exec:
                [
                    new ExecCheck(
                        "self-reference-and-skipped-references",
                        assembly =>
                        {
                            var problems = new List<string>();
                            var order = QueryText_SyncDescriptor(assembly, "SyncOrder");
                            var note = QueryText_SyncDescriptor(assembly, "SyncNote");
                            var tag = QueryText_SyncDescriptor(assembly, "SyncTag");

                            var selfKeys = QueryText_ParentKeys(
                                assembly,
                                order,
                                "SyncOrderEntity",
                                "ParentOrderId",
                                7
                            );

                            if (!selfKeys.Contains(("sync_orders", "7")))
                            {
                                problems.Add(
                                    $"SyncOrder の親参照に自己参照が無い [{string.Join(", ", selfKeys)}]"
                                );
                            }

                            var noSelf = QueryText_ParentKeys(
                                assembly,
                                order,
                                "SyncOrderEntity",
                                "ParentOrderId",
                                null
                            );

                            if (!noSelf.Contains(("sync_orders", (string?)null)))
                            {
                                problems.Add("ParentOrderId が null の行の親のキーが null でない");
                            }

                            var unlisted = QueryText_Strings(
                                order,
                                "UnlistedReferencingTableNames"
                            );

                            if (!unlisted.SequenceEqual(["sync_tags"]))
                            {
                                problems.Add(
                                    $"SyncOrder の UnlistedReferencingTableNames が [{string.Join(", ", unlisted)}]"
                                );
                            }

                            var localTables = ((IEnumerable)ProbeKit.Get(order, "LocalReferences")!)
                                .Cast<object>()
                                .Select(reference => (string)ProbeKit.Get(reference, "TableName")!)
                                .ToList();

                            if (localTables.Contains("sync_tags"))
                            {
                                problems.Add("LocalReferences に sync_tags がある");
                            }

                            var noteKeys = QueryText_ParentKeys(
                                assembly,
                                note,
                                "SyncNoteEntity",
                                "Region",
                                1
                            );

                            if (
                                noteKeys.Count != 1
                                || noteKeys.Any(item => item.Parent == "categories")
                            )
                            {
                                problems.Add(
                                    $"SyncNote の親参照が [{string.Join(", ", noteKeys)}]（主キーを単一列で参照する注文だけの 1 件）"
                                );
                            }

                            if (
                                ((IEnumerable)ProbeKit.Get(tag, "ParentReferences")!)
                                    .Cast<object>()
                                    .Any()
                            )
                            {
                                problems.Add("SyncTag の ParentReferences が空でない");
                            }

                            return problems;
                        }
                    ),
                ]
            ),
            // ===== UniquenessGenerationTests =====
            QueryTextRow(
                "code-uniqueness-no-constraints-keeps-method-and-hook",
                UniquenessClass,
                "Generate_NoConstraints_StillEmitsMethodAndHook",
                () => QueryText_UniquenessDiagram(),
                QueryText_UniquenessOptions(),
                code:
                [
                    Member(
                        "IRemoteRepositoryCore<TEntity, TKey>",
                        "CheckUniquenessAsync",
                        "Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(TEntity entity, CancellationToken cancellationToken = default(CancellationToken))"
                    ),
                    Member(
                        "OrderRepository",
                        "CollectCustomUniquenessChecks",
                        modifiers: "partial"
                    ),
                    NoType("OrderUniquenessConstraints"),
                    NoMember("OrderRepository", "UniquenessConstraints"),
                    Calls(
                        "SqlServerRepositoryCore<TEntity, TKey>",
                        "CheckUniquenessAsync",
                        "UniquenessChecker.RunCustomChecksAsync",
                        count: 1
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-contract-inherited-without-remote-contracts",
                UniquenessClass,
                "Generate_WithoutRemoteContracts_InheritsContractFromCommonFace",
                () => QueryText_UniquenessDiagram(),
                QueryText_UniquenessOptions(),
                code:
                [
                    Member(
                        "IRemoteRepositoryCore<TEntity, TKey>",
                        "CheckUniquenessAsync",
                        "Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(TEntity entity, CancellationToken cancellationToken = default(CancellationToken))"
                    ),
                    Type(
                        "IOrderRepository",
                        kind: "interface",
                        modifiers: "public partial",
                        interfaces: ["IRepository<OrderEntity, int>"]
                    ),
                    NoMember("IOrderRepository", "CheckUniquenessAsync"),
                    NoType("IOrderRemoteRepository"),
                ],
                exec:
                [
                    new ExecCheck(
                        "validate-uniqueness-takes-full-face",
                        assembly => QueryText_ValidateUniquenessFace(assembly, "IOrderRepository")
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-contract-stays-on-common-face-with-remote-contracts",
                UniquenessClass,
                "Generate_WithRemoteContracts_KeepsContractOnCommonFace",
                () => QueryText_UniquenessDiagram(),
                QueryText_UniquenessOptions() with
                {
                    GenerateRemoteContracts = true,
                },
                code:
                [
                    Member(
                        "IRemoteRepositoryCore<TEntity, TKey>",
                        "CheckUniquenessAsync",
                        "Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(TEntity entity, CancellationToken cancellationToken = default(CancellationToken))"
                    ),
                    Type(
                        "IOrderRemoteRepository",
                        kind: "interface",
                        modifiers: "public partial",
                        interfaces: ["IRemoteRepository<OrderEntity, int>"]
                    ),
                    NoMember("IOrderRemoteRepository", "CheckUniquenessAsync"),
                    NoMember("IOrderRepository", "CheckUniquenessAsync"),
                    Type(
                        "IOrderRepository",
                        kind: "interface",
                        modifiers: "public partial",
                        interfaces: ["IOrderRemoteRepository", "IRepository<OrderEntity, int>"]
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "validate-uniqueness-takes-remote-face",
                        assembly =>
                            QueryText_ValidateUniquenessFace(assembly, "IOrderRemoteRepository")
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-entity-carries-unique-constraint-attributes",
                UniquenessClass,
                "Generate_Entity_EmitsUniqueConstraintAttributes",
                () => QueryText_UniquenessDiagram(QueryText_MemoAndCompositeConstraints),
                QueryText_UniquenessOptions(),
                code:
                [
                    Type("OrderEntity", kind: "class", modifiers: "public sealed partial"),
                    Attribute(
                        "OrderEntity",
                        null,
                        "UniqueConstraint([\"Memo\"], Name = \"UQ_Order_Memo\")"
                    ),
                    Attribute(
                        "OrderEntity",
                        null,
                        "UniqueConstraint([\"Code\", \"Memo\"], Name = \"UQ_Order_Code_Memo\")"
                    ),
                    NoAttribute("OrderEditModel", null, "UniqueConstraint"),
                    XmlDoc(
                        "OrderEditModel",
                        null,
                        "summary",
                        "Edit model for on-screen editing of the Order table."
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "unique-constraint-attributes-in-declaration-order",
                        assembly =>
                        {
                            var actual = ProbeKit
                                .Type(assembly, "OrderEntity")
                                .CustomAttributes.Where(data =>
                                    data.AttributeType.Name == "UniqueConstraintAttribute"
                                )
                                .Select(data =>
                                    string.Join(
                                        ",",
                                        (
                                            (IEnumerable<CustomAttributeTypedArgument>)
                                                data.ConstructorArguments[0].Value!
                                        ).Select(argument => argument.Value)
                                    )
                                    + "|"
                                    + data.NamedArguments.Single(named =>
                                        named.MemberName == "Name"
                                    ).TypedValue.Value
                                )
                                .ToList();
                            string[] expected =
                            [
                                "Memo|UQ_Order_Memo",
                                "Code,Memo|UQ_Order_Code_Memo",
                            ];

                            return actual.SequenceEqual(expected)
                                ? []
                                : [$"属性の並びが [{string.Join("; ", actual)}]"];
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-no-constraints-omits-attribute-definition",
                UniquenessClass,
                "Generate_NoConstraints_OmitsAttributeDefinition",
                () => QueryText_UniquenessDiagram(),
                QueryText_UniquenessOptions(),
                code: [NoType("UniqueConstraintAttribute")]
            ),
            QueryTextRow(
                "code-uniqueness-edit-model-emits-constraints-table",
                UniquenessClass,
                "Generate_EditModel_EmitsUniquenessConstraintsTable",
                () => QueryText_UniquenessDiagram(QueryText_MemoAndCompositeConstraints),
                QueryText_UniquenessOptions(),
                code:
                [
                    Member(
                        "OrderEditModel",
                        "_uniquenessConstraints",
                        "IReadOnlyList<EditModelUniquenessConstraint> _uniquenessConstraints",
                        modifiers: "private static readonly"
                    ),
                    Member(
                        "OrderEditModel",
                        "UniquenessConstraints",
                        "IReadOnlyList<EditModelUniquenessConstraint> UniquenessConstraints { get; }",
                        modifiers: "public override"
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "constraints-table-names-members-and-values",
                        assembly =>
                        {
                            var model = ProbeKit.Create(ProbeKit.Type(assembly, "OrderEditModel"));
                            ProbeKit.Set(model, "Memo", "m");
                            ProbeKit.Set(model, "Code", "c");
                            var constraints = (
                                (IEnumerable)ProbeKit.Get(model, "UniquenessConstraints")!
                            )
                                .Cast<object>()
                                .Select(constraint =>
                                    (
                                        Name: (string)ProbeKit.Get(constraint, "ConstraintName")!,
                                        Members: QueryText_Strings(constraint, "PropertyNames"),
                                        Values: (
                                            (object?[])
                                                (
                                                    (Delegate)ProbeKit.Get(constraint, "GetValues")!
                                                ).DynamicInvoke(model)!
                                        )
                                            .Select(value => (string?)value)
                                            .ToList()
                                    )
                                )
                                .ToList();
                            var actual = constraints.Select(item =>
                                $"{item.Name}:{string.Join(",", item.Members)}:{string.Join(",", item.Values)}"
                            );
                            string[] expected =
                            [
                                "UQ_Order_Memo:Memo:m",
                                "UQ_Order_Code_Memo:Code,Memo:c,m",
                            ];

                            return actual.SequenceEqual(expected)
                                ? []
                                : [$"制約テーブルが [{string.Join("; ", actual)}]"];
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-edit-model-without-constraints-omits-table",
                UniquenessClass,
                "Generate_EditModelWithoutConstraints_OmitsConstraintsTable",
                () => QueryText_UniquenessDiagram(),
                QueryText_UniquenessOptions(),
                code:
                [
                    Type("OrderEditModel", kind: "class"),
                    NoMember("OrderEditModel", "_uniquenessConstraints"),
                    NoMember("OrderEditModel", "UniquenessConstraints"),
                ],
                exec:
                [
                    new ExecCheck(
                        "constraints-table-is-empty",
                        assembly =>
                        {
                            var model = ProbeKit.Create(ProbeKit.Type(assembly, "OrderEditModel"));
                            var count = ((IEnumerable)ProbeKit.Get(model, "UniquenessConstraints")!)
                                .Cast<object>()
                                .Count();

                            return count == 0 ? [] : [$"制約テーブルが {count} 件（期待 0 件）"];
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-without-repository-contract-omits-validate-uniqueness",
                UniquenessClass,
                "Generate_WithoutRepositoryContract_OmitsValidateUniquenessAsync",
                () => QueryText_UniquenessDiagram(),
                new CodeGenerationOptions { RootNamespace = "Test.Ns", GenerateEditModels = true },
                code:
                [
                    Type("OrderEditModel", kind: "class"),
                    Text_NoTypeDeclaring("ValidateUniquenessAsync"),
                    NoMember("OrderEditModel", "CheckReferencesAsync"),
                    QueryText_NoTypeImplementingRepositoryChecks(),
                    Type("EditModelUniquenessValidator", kind: "class"),
                ]
            ),
            QueryTextRow(
                "code-uniqueness-composite-key-omits-validate-uniqueness",
                UniquenessClass,
                "Generate_CompositeKey_OmitsValidateUniquenessAsync",
                () => QueryText_UniquenessDiagram(codeIsKey: true),
                QueryText_UniquenessOptions(),
                code:
                [
                    Type("OrderEditModel", kind: "class"),
                    Text_NoTypeDeclaring("ValidateUniquenessAsync"),
                    NoMember("OrderEditModel", "CheckReferencesAsync"),
                    QueryText_NoTypeImplementingRepositoryChecks(),
                ]
            ),
        ];

    /// <summary>
    /// EditModel の <c>ValidateUniquenessAsync</c>・<c>CheckReferencesAsync</c> がどちらも 1 個ずつあって最初の引数が契約の面
    /// <paramref name="face"/>、一意性の戻り値が <c>UniquenessCheckResult</c>、EditModel が同じ面を型引数に
    /// <c>IEditModelRepositoryChecks</c> を実装する
    /// </summary>
    private static IEnumerable<string> QueryText_ValidateUniquenessFace(
        Assembly assembly,
        string face
    )
    {
        var type = ProbeKit.Type(assembly, "OrderEditModel");
        var problems = new List<string>();

        foreach (
            var (name, returns) in new[]
            {
                ("ValidateUniquenessAsync", "Task`1[UniquenessCheckResult]"),
                ("CheckReferencesAsync", "Task`1[IReadOnlyList`1[ForeignKeyReference]]"),
            }
        )
        {
            var methods = type.GetMethods().Where(method => method.Name == name).ToList();

            if (methods.Count != 1)
            {
                problems.Add($"{name} が {methods.Count} 個（期待 1 個）");
                continue;
            }

            var first = methods[0].GetParameters()[0].ParameterType.Name;

            if (first != face)
            {
                problems.Add($"{name} の第 1 引数が {first}（期待 {face}）");
            }

            var returnType = QueryText_ShortName(methods[0].ReturnType);

            if (returnType != returns)
            {
                problems.Add($"{name} の戻り値が {returnType}（期待 {returns}）");
            }
        }

        var checks = type.GetInterfaces()
            .Where(item => item.Name == "IEditModelRepositoryChecks`1")
            .Select(item => item.GetGenericArguments()[0].Name)
            .ToList();

        if (checks.Count != 1 || checks[0] != face)
        {
            problems.Add(
                $"IEditModelRepositoryChecks の型引数が [{string.Join(", ", checks)}]（期待 [{face}]）"
            );
        }

        return problems;
    }

    /// <summary>型の名前を、型引数を名前空間なしの短い名前で括った形にする（<c>Task`1[UniquenessCheckResult]</c>）</summary>
    private static string QueryText_ShortName(Type type) =>
        type.IsGenericType
            ? $"{type.Name}[{string.Join(", ", type.GetGenericArguments().Select(QueryText_ShortName))}]"
            : type.Name;

    /// <summary><c>IEditModelRepositoryChecks</c> を実装する型が 1 つも無い（Repository の契約面が無い EditModel）</summary>
    private static CodeRule QueryText_NoTypeImplementingRepositoryChecks() =>
        NoTypes(
            "IEditModelRepositoryChecks を実装する",
            type => type.AllInterfaces.Any(item => item.Name == "IEditModelRepositoryChecks")
        );

    // ===== QueryGenerationTests：宣言・SQLite の実行へ移した分（条件の訳し方の文は P3-6〔簡易 DSL〕の領分で、元のメソッドに文のまま残す） =====

    private const string RepositoryContract = "IOrderRepository";

    private const string CancellationParameter =
        "CancellationToken cancellationToken = default(CancellationToken)";

    /// <summary>SQLite 方言の QuickER 版 Repository だけを出す標準オプション（生 SQL の実行の行）</summary>
    private static CodeGenerationOptions QueryText_SqliteOptions() =>
        new()
        {
            RootNamespace = "Test.Ns",
            GenerateRepositories = true,
            RepositoryDialects = [DialectNames.Sqlite],
            IncludeDataAnnotations = true,
        };

    /// <summary>QueryGenerationTests.Generate_DslListQuery_EmitsSharedBody の図</summary>
    private static ErDiagram QueryText_DslListDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetByCustomer",
                        Description = "顧客IDで注文を検索する",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter { Name = "customerId", Type = "int32" },
                        },
                        Condition = "CustomerId = @customerId",
                        OrderBy =
                        {
                            new QueryOrdering
                            {
                                ColumnId = Dialects_Column(order, "Amount").Id,
                                Descending = true,
                            },
                        },
                        HasPaging = true,
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_DslShapes_EmitBodies の図（単一・件数・文字列一致・IN）</summary>
    private static ErDiagram QueryText_DslShapesDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "FindTop",
                        Returns = QueryReturnShape.Single,
                        OrderBy =
                        {
                            new QueryOrdering
                            {
                                ColumnId = Dialects_Column(order, "Amount").Id,
                                Descending = true,
                            },
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "CountLarge",
                        Returns = QueryReturnShape.Count,
                        Parameters =
                        {
                            new QueryParameter { Name = "minAmount", Type = "decimal(12,2)" },
                        },
                        Condition = "Amount >= @minAmount",
                    },
                    new QueryDefinition
                    {
                        Name = "SearchMemo",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter { Name = "keyword", Type = "string(50)" },
                        },
                        Condition = "Memo LIKE @keyword",
                    },
                    new QueryDefinition
                    {
                        Name = "GetByIds",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "ids",
                                Type = "int32",
                                IsList = true,
                            },
                        },
                        Condition = "OrderId IN @ids",
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_DslProjection_EmitsDtoAndSelector の図（CustomerId・Amount の射影）</summary>
    private static ErDiagram QueryText_DslProjectionDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetSummaries",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "OrderSummaryRow",
                        Parameters =
                        {
                            new QueryParameter { Name = "minAmount", Type = "decimal(12,2)" },
                        },
                        Condition = "Amount >= @minAmount",
                        Fields =
                        {
                            new ProjectionField
                            {
                                Name = "CustomerId",
                                Type = "int32",
                                SourceColumnId = Dialects_Column(order, "CustomerId").Id,
                            },
                            new ProjectionField
                            {
                                Name = "Amount",
                                Type = "decimal(12,2)",
                                SourceColumnId = Dialects_Column(order, "Amount").Id,
                            },
                        },
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_SqlQuery_AdoOnlyAndEfManual の図（生 SQL の一覧・スカラーと手動実装）</summary>
    private static ErDiagram QueryText_SqlAndManualDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetRecent",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Sql =
                        {
                            ["sqlserver"] = "SELECT * FROM [Order] WHERE [Amount] > 0",
                            ["sqlite"] = "SELECT * FROM \"Order\" WHERE \"Amount\" > 0",
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "SumAmount",
                        Returns = QueryReturnShape.Scalar,
                        ScalarType = "decimal(12,2)",
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = "SELECT SUM([Amount]) FROM [Order]" },
                    },
                    new QueryDefinition
                    {
                        Name = "SpecialLookup",
                        Returns = QueryReturnShape.Single,
                        Implementation = QueryImplementationKind.Manual,
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_MultiTarget_DispatchesByDialect の図（共有の DSL と sqlserver 限定の生 SQL）</summary>
    private static ErDiagram QueryText_MultiTargetDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetByCustomer",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter { Name = "customerId", Type = "int32" },
                        },
                        Condition = "CustomerId = @customerId",
                    },
                    new QueryDefinition
                    {
                        Name = "ServerOnly",
                        Returns = QueryReturnShape.Count,
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = "SELECT COUNT(*) FROM [Order]" },
                    },
                ]
        );

    /// <summary>
    /// マルチターゲットの図に、方言で C# の型が違う列（SQL Server の real は float・SQLite の real は double）を 1 本足した図
    /// （型マッパーの無い方言が図の方言の辞書で代わりにすることを、共有 Entity の型で見る）
    /// </summary>
    private static ErDiagram QueryText_MultiTargetRealColumnDiagram()
    {
        var diagram = QueryText_MultiTargetDiagram();
        diagram
            .Entities.Single()
            .Columns.Add(
                new Column
                {
                    Name = "Ratio",
                    DataType = "real",
                    IsNullable = false,
                }
            );
        return diagram;
    }

    /// <summary>
    /// マルチターゲットの図の sqlserver 限定の生 SQL のクエリ（ServerOnly）を、SQL の無い sqlite の Repository へ利用者が書く手動の実装
    /// （src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md「構造」：SQL の無い実装先は契約だけが生成され、実装は partial クラスへ書く）
    /// </summary>
    private static GeneratedFile QueryText_MultiTargetSqliteManualSource() =>
        new()
        {
            FileName = "Manual.OrderRepository.Sqlite.cs",
            Content = """
                namespace Test.Ns.Repositories.Sqlite
                {
                    partial class OrderRepository
                    {
                        /// <summary>Hand-written implementation of the named query.</summary>
                        /// <param name="cancellationToken">The cancellation token.</param>
                        /// <returns>Always zero.</returns>
                        public global::System.Threading.Tasks.Task<int> ServerOnlyAsync(
                            global::System.Threading.CancellationToken cancellationToken = default
                        ) => global::System.Threading.Tasks.Task.FromResult(0);
                    }
                }
                """,
        };

    /// <summary>QueryGenerationTests.Generate_ColumnTypedParameter_FollowsColumnType の図（列参照で型付けしたパラメータ）</summary>
    private static ErDiagram QueryText_ColumnTypedDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetByCustomerTyped",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "customerId",
                                SourceColumnId = Dialects_Column(order, "CustomerId").Id,
                            },
                        },
                        Condition = "CustomerId = @customerId",
                    },
                ]
        );

    /// <summary>QueryGenerationTests.Generate_InOnNullableValueTypeColumn_LiftsToNullableList の図（NULL 許容の int 列 Quantity への IN）</summary>
    private static ErDiagram QueryText_InOnNullableDiagram() =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(withQuantity: true),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "GetByQuantities",
                        Returns = QueryReturnShape.List,
                        Parameters =
                        {
                            new QueryParameter
                            {
                                Name = "quantities",
                                Type = "int32",
                                IsList = true,
                            },
                        },
                        Condition = "Quantity IN @quantities",
                    },
                ]
        );

    /// <summary>生 SQL（sqlserver と sqlite に同じ文）の 1 つのクエリを持つ図（SQLite の実行の行。元のテストの SQL 文は sqlserver だけに書いていた）</summary>
    private static ErDiagram QueryText_RawSqlDiagram(
        string name,
        QueryReturnShape returns,
        string sql,
        params QueryParameter[] parameters
    ) =>
        Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = name,
                        Returns = returns,
                        Implementation = QueryImplementationKind.Sql,
                        Parameters = [.. parameters],
                        Sql = { ["sqlserver"] = sql, ["sqlite"] = sql },
                    },
                ]
        );

    /// <summary>生成物の Order の行を作る（OrderId・Memo・CustomerId・Amount を指定。Amount の既定は 1）</summary>
    private static object QueryText_NewOrder(
        Assembly assembly,
        int orderId,
        string? memo,
        int customerId = 1,
        decimal amount = 1m
    )
    {
        var order = ProbeKit.Create(ProbeKit.Type(assembly, "OrderEntity"));
        ProbeKit.Set(order, "OrderId", orderId);
        ProbeKit.Set(order, "CustomerId", customerId);
        ProbeKit.Set(order, "Amount", amount);
        ProbeKit.Set(order, "Memo", memo);
        return order;
    }

    /// <summary>DI から引いた Order の Repository へ行を挿入する</summary>
    private static async Task QueryText_InsertOrdersAsync(
        Assembly assembly,
        IServiceProvider provider,
        params object[] orders
    )
    {
        var repository = provider.GetRequiredService(ProbeKit.Type(assembly, RepositoryContract));

        foreach (var order in orders)
        {
            await (Task)ProbeKit.Call(repository, "InsertAsync", order, CancellationToken.None)!;
        }
    }

    /// <summary>生成物の Order の Repository のクエリのメソッド（<paramref name="arguments"/> の後ろに取り消しを渡す）を呼んで待つ</summary>
    private static object? QueryText_CallQuery(
        Assembly assembly,
        IServiceProvider provider,
        string method,
        params object?[] arguments
    ) =>
        ProbeKit.Await(
            ProbeKit.Call(
                provider.GetRequiredService(ProbeKit.Type(assembly, RepositoryContract)),
                method,
                [.. arguments, CancellationToken.None]
            )
        );

    /// <summary>クエリの結果（Order の列）の OrderId を並べる</summary>
    private static IReadOnlyList<int> QueryText_OrderIds(object? result) =>
        ((IEnumerable)result!)
            .Cast<object>()
            .Select(row => (int)ProbeKit.Get(row, "OrderId")!)
            .ToList();

    /// <summary>
    /// 生 SQL のクエリを SQLite で実行し、返った Order の OrderId の並びが <paramref name="expected"/> と一致する
    /// （挿入する行は <paramref name="orders"/> の（OrderId, Memo））
    /// </summary>
    private static ExecCheck QueryText_SqliteRawQuery(
        string name,
        Func<ErDiagram> diagram,
        (int OrderId, string? Memo)[] orders,
        string method,
        object?[] arguments,
        int[] expected
    ) =>
        new(
            name,
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    diagram(),
                    async (provider, _) =>
                    {
                        await QueryText_InsertOrdersAsync(
                            assembly,
                            provider,
                            [
                                .. orders.Select(order =>
                                    QueryText_NewOrder(assembly, order.OrderId, order.Memo)
                                ),
                            ]
                        );
                        var actual = QueryText_OrderIds(
                            QueryText_CallQuery(assembly, provider, method, arguments)
                        );

                        return actual.SequenceEqual(expected)
                            ? []
                            :
                            [
                                $"{method} の結果が [{string.Join(",", actual)}]（期待 [{string.Join(",", expected)}]）",
                            ];
                    }
                )
        );

    /// <summary>改行・行区切り・段落区切り・FF・NEL・CR を含む Memo の値（QueryGenerationTests.Generate_RawSqlWithLineBreaks_KeepsExactValue の SQL の文字列リテラルの中身）</summary>
    private static readonly string QueryText_LineBreakMemo =
        $"a{(char)0x2028}b{(char)0x2029}c\f{(char)0x85}d\r";

    /// <summary>QueryGenerationTests.Generate_RawSqlWithLineBreaks_KeepsExactValue の図（複数行の生 SQL 2 本と 1 行の生 SQL）</summary>
    private static ErDiagram QueryText_LineBreaksDiagram()
    {
        var multiLine =
            "SELECT *\r\nFROM [Order]\nWHERE [Memo] = '" + QueryText_LineBreakMemo + "'\r\n\r\n";
        var singleLine = "SELECT * FROM [Order] WHERE [Memo] = \"q\"";

        // SQLite は二重引用符を識別子として読む（Microsoft.Data.Sqlite は二重引用符の文字列リテラルを受け付けない）ので、SQLite の SQL だけ単一引用符にする
        var sqliteSingleLine = "SELECT * FROM [Order] WHERE [Memo] = 'q'";

        return Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "FindMultiLine",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = multiLine, ["sqlite"] = multiLine },
                    },
                    new QueryDefinition
                    {
                        Name = "CountMultiLine",
                        Returns = QueryReturnShape.Count,
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = "\n" + multiLine, ["sqlite"] = "\n" + multiLine },
                    },
                    new QueryDefinition
                    {
                        Name = "FindSingleLine",
                        Returns = QueryReturnShape.List,
                        Implementation = QueryImplementationKind.Sql,
                        Sql = { ["sqlserver"] = singleLine, ["sqlite"] = sqliteSingleLine },
                    },
                ]
        );
    }

    /// <summary>契約・QuickER 版・EF Core 版のそれぞれに載るメンバーの宣言（契約は修飾子を見ず、実装は public）</summary>
    private static IEnumerable<CodeRule> QueryText_OnAll(
        string member,
        string signature,
        params string[] types
    ) =>
        types.Select(type =>
            Member(type, member, signature, modifiers: type == RepositoryContract ? null : "public")
        );

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryTextDslRows()
    {
        const string contract = RepositoryContract;
        const string implementation = "OrderRepository";
        const string efCore = "EfCoreOrderRepository";
        const string listOfOrders = "Task<IReadOnlyList<OrderEntity>>";

        return
        [
            QueryTextRow(
                "code-query-dsl-list-contract-and-both-implementations",
                QueryClass,
                "Generate_DslListQuery_EmitsSharedBody（契約のブロック展開・3 つの宣言・説明の XmlDoc・QuickER 版と EF Core 版の本体が構文として等価。並びとページングの結果は行 exec-query-dsl-list-orders-by-amount-descending-and-pages、条件の訳し方は簡易 DSL の総当たり）",
                QueryText_DslListDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Type(
                        contract,
                        kind: "interface",
                        modifiers: "public partial",
                        interfaces: ["IRepository<OrderEntity, int>"]
                    ),
                    .. QueryText_OnAll(
                        "GetByCustomerAsync",
                        $"{listOfOrders} GetByCustomerAsync(int customerId, int take, int skip = 0, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                    XmlDocOwners(
                        "summary",
                        "顧客IDで注文を検索する",
                        [
                            $"{contract}.GetByCustomerAsync",
                            $"{implementation}.GetByCustomerAsync",
                            $"{efCore}.GetByCustomerAsync",
                        ]
                    ),
                    SameBody(implementation, "GetByCustomerAsync", efCore, "GetByCustomerAsync"),
                ]
            ),
            QueryTextRow(
                "exec-query-dsl-list-orders-by-amount-descending-and-pages",
                QueryClass,
                "Generate_DslListQuery_EmitsSharedBody（SQLite で実行：条件に合う行を Amount の降順に並べ、take・skip でページを切る。行の OrderId の並びの完全一致）",
                QueryText_DslListDiagram,
                QueryText_SqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                exec:
                [
                    new ExecCheck(
                        "list-orders-by-amount-descending-and-pages",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                QueryText_DslListDiagram(),
                                async (provider, _) =>
                                {
                                    await QueryText_InsertOrdersAsync(
                                        assembly,
                                        provider,
                                        QueryText_NewOrder(assembly, 1, null, 7, 1.5m),
                                        QueryText_NewOrder(assembly, 2, null, 7, 3.75m),
                                        QueryText_NewOrder(assembly, 3, null, 8, 9m),
                                        QueryText_NewOrder(assembly, 4, null, 7, 2.25m),
                                        QueryText_NewOrder(assembly, 5, null, 7, 5m)
                                    );
                                    var problems = new List<string>();

                                    foreach (
                                        var (take, skip, expected) in new (int, int, int[])[]
                                        {
                                            (2, 0, [5, 2]),
                                            (2, 2, [4, 1]),
                                            (10, 0, [5, 2, 4, 1]),
                                            (10, 4, []),
                                        }
                                    )
                                    {
                                        var actual = QueryText_OrderIds(
                                            QueryText_CallQuery(
                                                assembly,
                                                provider,
                                                "GetByCustomerAsync",
                                                7,
                                                take,
                                                skip
                                            )
                                        );
                                        Text_Expect(
                                            problems,
                                            actual.SequenceEqual(expected),
                                            $"GetByCustomerAsync(7, take: {take}, skip: {skip}) の結果が [{string.Join(",", actual)}]（期待 [{string.Join(",", expected)}]）"
                                        );
                                    }

                                    return problems;
                                }
                            )
                    ),
                ]
            ),
            QueryTextRow(
                "code-query-dsl-shapes-declared-on-contract-and-implementations",
                QueryClass,
                "Generate_DslShapes_EmitBodies（単一・件数・文字列一致・IN の宣言。単一の非キー列の降順は行 exec-query-dsl-single-orders-by-non-key-column-descending、件数・文字列一致・IN の条件の意味は簡易 DSL の総当たり）",
                QueryText_DslShapesDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    .. QueryText_OnAll(
                        "FindTopAsync",
                        $"Task<OrderEntity?> FindTopAsync({CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                    .. QueryText_OnAll(
                        "CountLargeAsync",
                        $"Task<int> CountLargeAsync(decimal minAmount, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                    .. QueryText_OnAll(
                        "SearchMemoAsync",
                        $"{listOfOrders} SearchMemoAsync(string keyword, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                    .. QueryText_OnAll(
                        "GetByIdsAsync",
                        $"{listOfOrders} GetByIdsAsync(IReadOnlyList<int> ids, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                ]
            ),
            QueryTextRow(
                "exec-query-dsl-single-orders-by-non-key-column-descending",
                QueryClass,
                "Generate_DslShapes_EmitBodies（SQLite で実行：条件の無い単一の FindTop は非キー列 Amount の降順の先頭の行を返し、行が無ければ null）",
                QueryText_DslShapesDiagram,
                QueryText_SqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                exec:
                [
                    new ExecCheck(
                        "single-orders-by-non-key-column-descending",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                QueryText_DslShapesDiagram(),
                                async (provider, _) =>
                                {
                                    var problems = new List<string>();
                                    var empty = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "FindTopAsync"
                                    );
                                    await QueryText_InsertOrdersAsync(
                                        assembly,
                                        provider,
                                        QueryText_NewOrder(assembly, 1, null, amount: 2.25m),
                                        QueryText_NewOrder(assembly, 2, null, amount: 9m),
                                        QueryText_NewOrder(assembly, 3, null, amount: 5m)
                                    );
                                    var top = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "FindTopAsync"
                                    );

                                    Text_Expect(
                                        problems,
                                        empty is null,
                                        "行が無いのに null にならない"
                                    );
                                    Text_Expect(
                                        problems,
                                        top is not null && Equals(ProbeKit.Get(top, "OrderId"), 2),
                                        $"Amount の降順の先頭（OrderId 2）が返らない（{(top is null ? "null" : ProbeKit.Get(top, "OrderId"))}）"
                                    );
                                    return problems;
                                }
                            )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-query-dsl-projection-dto-and-hoisted-selector",
                QueryClass,
                "Generate_DslProjection_EmitsDtoAndSelector",
                QueryText_DslProjectionDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Type("OrderSummaryRow", kind: "class", modifiers: "public sealed partial"),
                    Member(
                        "OrderSummaryRow",
                        "CustomerId",
                        "int CustomerId { get; set; }",
                        modifiers: "public"
                    ),
                    Member(
                        "OrderSummaryRow",
                        "Amount",
                        "decimal Amount { get; set; }",
                        modifiers: "public"
                    ),
                    .. new[] { implementation, efCore }.SelectMany(type =>
                        new CodeRule[]
                        {
                            Member(
                                type,
                                "_getSummariesAsyncSelector",
                                "Expression<Func<OrderEntity, OrderSummaryRow>> _getSummariesAsyncSelector",
                                modifiers: "private static readonly"
                            ),
                            // 射影終端へは巻き上げたフィールドを渡す（選択式の直書きが残らない）
                            CallArguments(
                                type,
                                "GetSummariesAsync",
                                "ToProjectionListAsync",
                                [$"{type}._getSummariesAsyncSelector", "cancellationToken"]
                            ),
                        }
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "projection-selector-copies-the-two-columns",
                        assembly =>
                        {
                            var problems = new List<string>();

                            foreach (var type in new[] { implementation, efCore })
                            {
                                var selector = (System.Linq.Expressions.LambdaExpression)
                                    ProbeKit.GetStaticField(
                                        ProbeKit.Type(assembly, type),
                                        "_getSummariesAsyncSelector"
                                    );
                                var order = ProbeKit.Create(ProbeKit.Type(assembly, "OrderEntity"));
                                ProbeKit.Set(order, "CustomerId", 7);
                                ProbeKit.Set(order, "Amount", 12.5m);
                                var row = selector.Compile().DynamicInvoke(order)!;

                                if (
                                    row.GetType().Name != "OrderSummaryRow"
                                    || !Equals(ProbeKit.Get(row, "CustomerId"), 7)
                                    || !Equals(ProbeKit.Get(row, "Amount"), 12.5m)
                                )
                                {
                                    problems.Add(
                                        $"{type} の選択式が (CustomerId, Amount) を写した OrderSummaryRow を作らない"
                                    );
                                }
                            }

                            return problems;
                        }
                    ),
                ]
            ),
            QueryTextRow(
                "code-query-sql-and-manual-contract-declared-efcore-skips-bodies",
                QueryClass,
                "Generate_SqlQuery_AdoOnlyAndEfManual（3 メソッドの契約・EF Core 版に実装が無いこと・QuickER 版が生 SQL を実行する呼び出し。SQL Server の SQL の断片と manual 注記の英文は元に残す）",
                QueryText_SqlAndManualDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    Member(
                        contract,
                        "GetRecentAsync",
                        $"{listOfOrders} GetRecentAsync({CancellationParameter})"
                    ),
                    Member(
                        contract,
                        "SumAmountAsync",
                        $"Task<decimal?> SumAmountAsync({CancellationParameter})"
                    ),
                    Member(
                        contract,
                        "SpecialLookupAsync",
                        $"Task<OrderEntity?> SpecialLookupAsync({CancellationParameter})"
                    ),
                    Calls(implementation, "GetRecentAsync", "QueryBySqlAsync", count: 1),
                    Calls(
                        implementation,
                        "SumAmountAsync",
                        "ExecuteScalarSqlAsync<decimal?>",
                        count: 1
                    ),
                    NoMember(efCore, "GetRecentAsync"),
                    NoMember(efCore, "SumAmountAsync"),
                    NoMember(efCore, "SpecialLookupAsync"),
                ]
            ),
            QueryTextRow(
                "code-query-multi-target-shared-on-both-sql-only-on-its-dialect",
                QueryClass,
                "Generate_MultiTarget_DispatchesByDialect（契約と方言ごとの Repository の宣言・共有 DSL の本体が両方言の Repository で構文として等価・sqlserver 限定の SQL は sqlserver の Repository の呼び出しの引数だけに出る）",
                QueryText_MultiTargetDiagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Test.Ns",
                    GenerateRepositories = true,
                    RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                    IncludeDataAnnotations = true,
                },
                code:
                [
                    Member(
                        contract,
                        "GetByCustomerAsync",
                        $"{listOfOrders} GetByCustomerAsync(int customerId, {CancellationParameter})"
                    ),
                    Member(
                        contract,
                        "ServerOnlyAsync",
                        $"Task<int> ServerOnlyAsync({CancellationParameter})"
                    ),
                    Member(
                        implementation,
                        "GetByCustomerAsync",
                        modifiers: "public",
                        ns: "Test.Ns.Repositories.SqlServer"
                    ),
                    Member(
                        implementation,
                        "GetByCustomerAsync",
                        modifiers: "public",
                        ns: "Test.Ns.Repositories.Sqlite"
                    ),
                    Member(
                        implementation,
                        "ServerOnlyAsync",
                        modifiers: "public async",
                        ns: "Test.Ns.Repositories.SqlServer"
                    ),
                    NoMember(implementation, "ServerOnlyAsync", ns: "Test.Ns.Repositories.Sqlite"),
                    SameBody(
                        implementation,
                        "GetByCustomerAsync",
                        implementation,
                        "GetByCustomerAsync",
                        ns: "Test.Ns.Repositories.SqlServer",
                        otherNs: "Test.Ns.Repositories.Sqlite"
                    ),
                    CallArguments(
                        implementation,
                        "ServerOnlyAsync",
                        "ExecuteScalarSqlAsync<int?>",
                        ["\"SELECT COUNT(*) FROM [Order]\"", "null", "cancellationToken"],
                        ns: "Test.Ns.Repositories.SqlServer"
                    ),
                ]
            ),
            new ScenarioRow<CodegenCase>(
                "code-query-multi-target-unmapped-dialect-uses-primary-types",
                null,
                QueryClass
                    + ".Generate_MultiTarget_DispatchesByDialect の入力（型マッパーを sqlserver の分だけ渡す）。マッパーの無い sqlite は図の方言の辞書で代わりにする"
                    + "（sqlite のマッパーなら double になる real の列が、共有 Entity で sqlserver の float のまま型の食い違いのエラーにならない。生成・sqlite の ServerOnly の手動の実装と一緒にコンパイル・共有 DSL の本体が両方言で等価）",
                new CodegenCase(
                    QueryText_MultiTargetRealColumnDiagram,
                    new CodeGenerationOptions
                    {
                        RootNamespace = "Test.Ns",
                        GenerateRepositories = true,
                        RepositoryDialects = [DialectNames.SqlServer, DialectNames.Sqlite],
                        IncludeDataAnnotations = true,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact([]),
                    Compile: true,
                    ExtraSources: [QueryText_MultiTargetSqliteManualSource()],
                    Code:
                    [
                        Member("OrderEntity", "Ratio", "float Ratio { get; set; }"),
                        Member(
                            implementation,
                            "GetByCustomerAsync",
                            modifiers: "public",
                            ns: "Test.Ns.Repositories.Sqlite"
                        ),
                        SameBody(
                            implementation,
                            "GetByCustomerAsync",
                            implementation,
                            "GetByCustomerAsync",
                            ns: "Test.Ns.Repositories.SqlServer",
                            otherNs: "Test.Ns.Repositories.Sqlite"
                        ),
                    ],
                    MapperDialects: [DialectNames.SqlServer]
                )
            ),
            QueryTextRow(
                "code-query-column-typed-parameter-follows-value-object",
                QueryClass,
                "Generate_ColumnTypedParameter_FollowsColumnType（VO 有効の図。直接比較の本体の文は P3-6〔簡易 DSL〕の領分で元に残す）",
                QueryText_ColumnTypedDiagram,
                Dialects_QueryOptions() with
                {
                    GenerateValueObjects = true,
                },
                code:
                [
                    .. QueryText_OnAll(
                        "GetByCustomerTypedAsync",
                        $"{listOfOrders} GetByCustomerTypedAsync(CustomerIdValue customerId, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                ]
            ),
            QueryTextRow(
                "code-query-column-typed-parameter-follows-primitive",
                QueryClass,
                "Generate_ColumnTypedParameter_FollowsColumnType（VO なしの図）",
                QueryText_ColumnTypedDiagram,
                Dialects_QueryOptions(),
                code:
                [
                    .. QueryText_OnAll(
                        "GetByCustomerTypedAsync",
                        $"{listOfOrders} GetByCustomerTypedAsync(int customerId, {CancellationParameter})",
                        contract,
                        implementation,
                        efCore
                    ),
                ]
            ),
            QueryTextRow(
                "compile-query-in-on-nullable-value-type-column",
                QueryClass,
                "Generate_InOnNullableValueTypeColumn_LiftsToNullableList（NULL 許容の値型列への IN がコンパイルできる）",
                QueryText_InOnNullableDiagram,
                Dialects_QueryOptions(),
                compile: true
            ),
            QueryTextRow(
                "exec-query-raw-sql-single-with-items-parameter-returns-first-or-null",
                QueryClass,
                "Generate_RawSqlSingleWithItemsParameter_RenamesLocal（SQLite で実行：引数名 items の生 SQL の単一戻り形が、一致があれば先頭の行・0 件なら null。ローカル名の綴りは行 compile-query-raw-sql-single-items-parameter のコンパイルが見る）",
                QueryText_ItemsDiagram,
                QueryText_SqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                exec:
                [
                    new ExecCheck(
                        "single-returns-first-row-or-null",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                QueryText_ItemsDiagram(),
                                async (provider, _) =>
                                {
                                    await QueryText_InsertOrdersAsync(
                                        assembly,
                                        provider,
                                        QueryText_NewOrder(assembly, 1, "a", customerId: 7),
                                        QueryText_NewOrder(assembly, 2, "b", customerId: 7),
                                        QueryText_NewOrder(assembly, 3, "c", customerId: 8)
                                    );
                                    var problems = new List<string>();
                                    var hit = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "FindByItemsAsync",
                                        8
                                    );
                                    var two = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "FindByItemsAsync",
                                        7
                                    );
                                    var miss = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "FindByItemsAsync",
                                        99
                                    );

                                    Text_Expect(
                                        problems,
                                        hit is not null && Equals(ProbeKit.Get(hit, "OrderId"), 3),
                                        "一致 1 件の行が返らない"
                                    );
                                    Text_Expect(
                                        problems,
                                        two is not null && ProbeKit.Get(two, "OrderId") is 1 or 2,
                                        "一致 2 件のとき、その 1 件が返らない"
                                    );
                                    Text_Expect(
                                        problems,
                                        miss is null,
                                        "一致 0 件が null にならない"
                                    );
                                    return problems;
                                }
                            )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-query-raw-sql-blank-lines-inside-literal-are-kept",
                QueryClass,
                "Generate_RawSqlWithBlankLines_PreservesThemInsideVerbatimLiteral（SQLite で実行：改行 3 連を含む SQL の文字列リテラルの値が変わらない＝その値の行だけが一致する。生成テキストに連続空行が無いことは元に残す）",
                QueryText_BlankLinesDiagram,
                QueryText_SqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                exec:
                [
                    QueryText_SqliteRawQuery(
                        "blank-lines-literal-keeps-its-value",
                        QueryText_BlankLinesDiagram,
                        [
                            (1, "first\n\n\nsecond"),
                            (2, "first\n\nsecond"),
                            (3, "first\n\n\n\nsecond"),
                        ],
                        "FindByBlankMemoAsync",
                        [],
                        [1]
                    ),
                ]
            ),
            QueryTextRow(
                "exec-query-raw-sql-line-breaks-and-separators-keep-exact-value",
                QueryClass,
                "Generate_RawSqlWithLineBreaks_KeepsExactValue（SQLite で実行：CRLF・LF・LS・PS・FF・NEL・CR を含む複数行の SQL の文字列リテラルの値が 1 文字も変わらない。1 行の SQL の逐語リテラルの表記は元に残す）",
                QueryText_LineBreaksDiagram,
                QueryText_SqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                exec:
                [
                    new ExecCheck(
                        "line-break-sql-keeps-every-character",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                QueryText_LineBreaksDiagram(),
                                async (provider, _) =>
                                {
                                    await QueryText_InsertOrdersAsync(
                                        assembly,
                                        provider,
                                        QueryText_NewOrder(assembly, 1, QueryText_LineBreakMemo),
                                        QueryText_NewOrder(
                                            assembly,
                                            2,
                                            QueryText_LineBreakMemo[..^1]
                                        ),
                                        QueryText_NewOrder(assembly, 3, "q")
                                    );
                                    var problems = new List<string>();
                                    var multi = QueryText_OrderIds(
                                        QueryText_CallQuery(
                                            assembly,
                                            provider,
                                            "FindMultiLineAsync"
                                        )
                                    );
                                    var count = QueryText_CallQuery(
                                        assembly,
                                        provider,
                                        "CountMultiLineAsync"
                                    );
                                    var single = QueryText_OrderIds(
                                        QueryText_CallQuery(
                                            assembly,
                                            provider,
                                            "FindSingleLineAsync"
                                        )
                                    );

                                    Text_Expect(
                                        problems,
                                        multi.SequenceEqual([1]),
                                        $"複数行の SQL の結果が [{string.Join(",", multi)}]（期待 [1]）"
                                    );
                                    Text_Expect(
                                        problems,
                                        Equals(count, 1),
                                        $"先頭が改行の複数行の SQL の結果が {count}（期待 1＝一致した行の先頭列）"
                                    );
                                    Text_Expect(
                                        problems,
                                        single.SequenceEqual([3]),
                                        $"1 行の SQL の結果が [{string.Join(",", single)}]（期待 [3]）"
                                    );
                                    return problems;
                                }
                            )
                    ),
                ]
            ),
        ];
    }

    /// <summary>QueryGenerationTests.Generate_RawSqlSingleWithItemsParameter_RenamesLocal の図（引数名 items の生 SQL の単一戻り形）</summary>
    private static ErDiagram QueryText_ItemsDiagram() =>
        QueryText_RawSqlDiagram(
            "FindByItems",
            QueryReturnShape.Single,
            "SELECT * FROM [Order] WHERE [CustomerId] = @items",
            new QueryParameter { Name = "items", Type = "int32" }
        );

    /// <summary>QueryGenerationTests.Generate_RawSqlWithBlankLines_PreservesThemInsideVerbatimLiteral の図（改行 3 連を含む文字列リテラルの生 SQL）</summary>
    private static ErDiagram QueryText_BlankLinesDiagram() =>
        QueryText_RawSqlDiagram(
            "FindByBlankMemo",
            QueryReturnShape.List,
            "SELECT * FROM [Order] WHERE [Memo] = 'first\n\n\nsecond'"
        );

    // ===== UniquenessGenerationTests：SQLite で CheckUniquenessAsync・ValidateUniquenessAsync を実行して確かめる分 =====

    /// <summary>SQLite 方言の QuickER 版 Repository と EditModel を出す重複の事前チェックのオプション</summary>
    private static CodeGenerationOptions QueryText_UniquenessSqliteOptions() =>
        QueryText_UniquenessOptions() with
        {
            RepositoryDialects = [DialectNames.Sqlite],
        };

    /// <summary>UniquenessGenerationTests の Order に NULL 許容でない値型の列 Qty を足し、Qty と Code に一意制約を付けた図（Generate_ValueTypeConstraintMember_EmitsUnsetGuard）</summary>
    private static ErDiagram QueryText_UniquenessQtyDiagram()
    {
        var diagram = QueryText_UniquenessDiagram();
        var order = diagram.Entities.Single();
        var qty = new Column
        {
            Name = "Qty",
            DataType = "int",
            IsNullable = false,
        };
        order.Columns.Add(qty);
        order.UniqueConstraints.Add(
            new UniqueConstraint { Name = "UQ_Order_Qty", ColumnIds = { qty.Id } }
        );
        order.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_Order_Code",
                ColumnIds = { order.Columns.Single(column => column.Name == "Code").Id },
            }
        );
        return diagram;
    }

    /// <summary>UniquenessGenerationTests.Generate_NullablePrimaryKey_GuardsSelfExclusion の図（主キーを文字列にし、Memo に一意制約）</summary>
    private static ErDiagram QueryText_UniquenessStringKeyDiagram()
    {
        var diagram = QueryText_UniquenessDiagram(
            (_, memo) => [new UniqueConstraint { Name = "UQ_Order_Memo", ColumnIds = { memo.Id } }]
        );
        diagram.Entities.Single().Columns.Single(column => column.Name == "OrderId").DataType =
            "nvarchar(20)";
        return diagram;
    }

    /// <summary>生成物の Order の実体を作る（<paramref name="values"/> は列名と値の組。null の値も書く）</summary>
    private static object QueryText_NewUniqueOrder(
        Assembly assembly,
        params (string Property, object? Value)[] values
    )
    {
        var order = ProbeKit.Create(ProbeKit.Type(assembly, "OrderEntity"));

        foreach (var (property, value) in values)
        {
            ProbeKit.Set(order, property, value);
        }

        return order;
    }

    /// <summary>Repository の <c>CheckUniquenessAsync</c> が返した違反を <c>制約名:構成列,…</c> の文字列に並べる</summary>
    private static IReadOnlyList<string> QueryText_Violations(
        Assembly assembly,
        IServiceProvider provider,
        object entity
    ) =>
        (
            (IEnumerable)
                ProbeKit.Await(
                    ProbeKit.Call(
                        provider.GetRequiredService(ProbeKit.Type(assembly, RepositoryContract)),
                        "CheckUniquenessAsync",
                        entity,
                        CancellationToken.None
                    )
                )!
        )
            .Cast<object>()
            .Select(violation =>
                $"{ProbeKit.Get(violation, "ConstraintName")}:{string.Join(",", QueryText_Strings(violation, "PropertyNames"))}"
            )
            .ToList();

    /// <summary>
    /// SQLite の Repository の <c>CheckUniquenessAsync</c> で、入れておいた行 <paramref name="seed"/> に対し、各 <paramref name="cases"/> の実体が返す違反が期待と一致する
    /// </summary>
    private static ExecCheck QueryText_SqliteUniqueness(
        string name,
        Func<ErDiagram> diagram,
        Func<Assembly, object[]> seed,
        params (string Case, Func<Assembly, object> Entity, string[] Expected)[] cases
    ) =>
        new(
            name,
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    diagram(),
                    async (provider, _) =>
                    {
                        var repository = provider.GetRequiredService(
                            ProbeKit.Type(assembly, RepositoryContract)
                        );

                        foreach (var row in seed(assembly))
                        {
                            await (Task)
                                ProbeKit.Call(
                                    repository,
                                    "InsertAsync",
                                    row,
                                    CancellationToken.None
                                )!;
                        }

                        return cases
                            .Select(item =>
                            {
                                var actual = QueryText_Violations(
                                    assembly,
                                    provider,
                                    item.Entity(assembly)
                                );

                                return actual.SequenceEqual(item.Expected)
                                    ? null
                                    : $"{item.Case}: 違反が [{string.Join("; ", actual)}]（期待 [{string.Join("; ", item.Expected)}]）";
                            })
                            .OfType<string>()
                            .ToList();
                    }
                )
        );

    /// <summary>型の宣言の構文木に、式 <paramref name="expression"/> への <c>is not null</c> のパターンが 1 つも現れない</summary>
    private static CodeRule QueryText_NoNotNullPatternOn(string expression) =>
        NoTypes(
            $"{expression} への is not null のパターンを含む",
            type =>
                type.DeclaringSyntaxReferences.Any(reference =>
                    reference
                        .GetSyntax()
                        .DescendantNodes()
                        .OfType<IsPatternExpressionSyntax>()
                        .Any(pattern =>
                            pattern.Expression.ToString() == expression
                            && pattern.Pattern
                                is UnaryPatternSyntax { Pattern: ConstantPatternSyntax constant }
                            && constant.Expression.Kind()
                                == Microsoft.CodeAnalysis.CSharp.SyntaxKind.NullLiteralExpression
                        )
                )
        );

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryTextUniquenessExecRows() =>
        [
            QueryTextRow(
                "exec-uniqueness-nullable-single-column-skips-null-and-excludes-self",
                UniquenessClass,
                "Generate_NullableSingleColumn_EmitsNullGuard（SQLite で CheckUniquenessAsync を実行：NULL の 2 行は違反にならず、同じ非 NULL の値は実名 UQ_Order_Memo の違反、自分の行は除外）",
                QueryText_UniquenessMemoDiagram,
                QueryText_UniquenessSqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                code:
                [
                    // 非 NULL の値型の主キーは null になり得ない：自分の除外は無条件で、`is not null` の判定（常に真＝警告）を付けない
                    QueryText_NoNotNullPatternOn("entity.OrderId"),
                ],
                exec:
                [
                    QueryText_SqliteUniqueness(
                        "memo-null-guard-and-self-exclusion",
                        QueryText_UniquenessMemoDiagram,
                        assembly =>
                            [
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 1),
                                    ("Code", "c1"),
                                    ("Memo", null)
                                ),
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 2),
                                    ("Code", "c2"),
                                    ("Memo", null)
                                ),
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 4),
                                    ("Code", "c4"),
                                    ("Memo", "m")
                                ),
                            ],
                        (
                            "Memo が NULL の新しい行（NULL は照合しない）",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 3),
                                    ("Code", "c3"),
                                    ("Memo", null)
                                ),
                            []
                        ),
                        (
                            "同じ非 NULL の Memo の別の行",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 5),
                                    ("Code", "c5"),
                                    ("Memo", "m")
                                ),
                            ["UQ_Order_Memo:Memo"]
                        ),
                        (
                            "自分自身の行（更新）",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 4),
                                    ("Code", "c4"),
                                    ("Memo", "m")
                                ),
                            []
                        )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-uniqueness-nullable-primary-key-excludes-self-only-when-set",
                UniquenessClass,
                "Generate_NullablePrimaryKey_GuardsSelfExclusion（主キーが文字列の図を SQLite で実行：主キー未設定の実体は何も除外せず重複を見逃さない・設定済みなら自分の行を除外）",
                QueryText_UniquenessStringKeyDiagram,
                QueryText_UniquenessSqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                code:
                [
                    Member(
                        "OrderUniquenessConstraints",
                        "ExcludeSelf",
                        "SqlQuery<OrderEntity> ExcludeSelf(SqlQuery<OrderEntity> query, OrderEntity entity)",
                        modifiers: "public static"
                    ),
                ],
                exec:
                [
                    QueryText_SqliteUniqueness(
                        "string-key-self-exclusion-only-when-set",
                        QueryText_UniquenessStringKeyDiagram,
                        assembly =>
                            [
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", "A"),
                                    ("Code", "c1"),
                                    ("Memo", "x")
                                ),
                            ],
                        (
                            "主キー未設定（挿入前）の実体は何も除外せず、同じ Memo を重複として見つける",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", null),
                                    ("Code", "c2"),
                                    ("Memo", "x")
                                ),
                            ["UQ_Order_Memo:Memo"]
                        ),
                        (
                            "主キー設定済みの別の行（挿入）",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", "B"),
                                    ("Code", "c2"),
                                    ("Memo", "x")
                                ),
                            ["UQ_Order_Memo:Memo"]
                        ),
                        (
                            "主キー設定済みの自分の行（更新）は除外される",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", "A"),
                                    ("Code", "c1"),
                                    ("Memo", "x")
                                ),
                            []
                        )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-uniqueness-unnamed-composite-matches-only-when-every-column-matches",
                UniquenessClass,
                "Generate_UnnamedComposite_UsesSynthesizedName（名前なしの複合制約を SQLite で実行：全構成列が一致したときだけ合成名 UQ_Order_Code_Memo の違反。EditModel の構成列は行 code-uniqueness-edit-model-emits-constraints-table が同じ複合制約で見る）",
                QueryText_UniquenessCompositeDiagram,
                QueryText_UniquenessSqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                code:
                [
                    Attribute(
                        "OrderEntity",
                        null,
                        "UniqueConstraint([\"Code\", \"Memo\"], Name = \"UQ_Order_Code_Memo\")"
                    ),
                ],
                exec:
                [
                    QueryText_SqliteUniqueness(
                        "composite-every-column-must-match",
                        QueryText_UniquenessCompositeDiagram,
                        assembly =>
                            [
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 1),
                                    ("Code", "c"),
                                    ("Memo", "m")
                                ),
                            ],
                        (
                            "Code・Memo の両方が一致",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 2),
                                    ("Code", "c"),
                                    ("Memo", "m")
                                ),
                            ["UQ_Order_Code_Memo:Code,Memo"]
                        ),
                        (
                            "Memo だけが違う",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 3),
                                    ("Code", "c"),
                                    ("Memo", "other")
                                ),
                            []
                        ),
                        (
                            "Code だけが違う",
                            assembly =>
                                QueryText_NewUniqueOrder(
                                    assembly,
                                    ("OrderId", 4),
                                    ("Code", "d"),
                                    ("Memo", "m")
                                ),
                            []
                        )
                    ),
                ]
            ),
            QueryTextRow(
                "exec-uniqueness-edit-model-drops-findings-on-unset-value-type-members",
                UniquenessClass,
                "Generate_ValueTypeConstraintMember_EmitsUnsetGuard（SQLite で EditModel の ValidateUniquenessAsync を実行：未入力の値型・NOT NULL の文字列の列の所見だけを捨て、ほかの制約は照合する）",
                QueryText_UniquenessQtyDiagram,
                QueryText_UniquenessSqliteOptions(),
                typeDialect: DialectNames.Sqlite,
                code:
                [
                    Calls(
                        "OrderEditModel",
                        "ValidateUniquenessAsync",
                        "CheckDatabaseUniquenessAsync",
                        count: 1
                    ),
                    // 未入力で実体へ写せない列（値型の Qty・NOT NULL の文字列の Code）だけが「照合できない列」に載り、NULL 許容の Memo は載らない
                    CallArguments(
                        "OrderEditModel",
                        "ValidateUniquenessAsync",
                        "List.Add",
                        ["\"Qty\""],
                        count: 1
                    ),
                    CallArguments(
                        "OrderEditModel",
                        "ValidateUniquenessAsync",
                        "List.Add",
                        ["\"Code\""],
                        count: 1
                    ),
                    CallArguments(
                        "OrderEditModel",
                        "ValidateUniquenessAsync",
                        "List.Add",
                        ["\"Memo\""],
                        count: 0
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "unset-members-drop-only-their-own-findings",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                QueryText_UniquenessQtyDiagram(),
                                async (provider, _) =>
                                {
                                    var repository = provider.GetRequiredService(
                                        ProbeKit.Type(assembly, RepositoryContract)
                                    );

                                    // Qty の既定値（0）と同じ値の行と、Code が空文字列の行（未入力の Code が実体の既定値で照合されれば当たる）
                                    foreach (
                                        var row in new[]
                                        {
                                            QueryText_NewUniqueOrder(
                                                assembly,
                                                ("OrderId", 1),
                                                ("Code", "a"),
                                                ("Qty", 0)
                                            ),
                                            QueryText_NewUniqueOrder(
                                                assembly,
                                                ("OrderId", 2),
                                                ("Code", ""),
                                                ("Qty", 9)
                                            ),
                                        }
                                    )
                                    {
                                        await (Task)
                                            ProbeKit.Call(
                                                repository,
                                                "InsertAsync",
                                                row,
                                                CancellationToken.None
                                            )!;
                                    }

                                    string Validate(string? code, int? qty)
                                    {
                                        var model = ProbeKit.Create(
                                            ProbeKit.Type(assembly, "OrderEditModel")
                                        );
                                        ProbeKit.Set(model, "Code", code);
                                        ProbeKit.Set(model, "Qty", qty);
                                        return ProbeKit
                                            .Await(
                                                ProbeKit.Call(
                                                    model,
                                                    "ValidateUniquenessAsync",
                                                    repository,
                                                    CancellationToken.None
                                                )
                                            )!
                                            .ToString()!;
                                    }

                                    var problems = new List<string>();
                                    Text_Expect(
                                        problems,
                                        Validate("b", null) == "Unique",
                                        "Qty が未入力（既定値 0 が行と重なる）でも、Qty の所見は捨てられて通る"
                                    );
                                    Text_Expect(
                                        problems,
                                        Validate("a", null) == "Duplicate",
                                        "Qty が未入力でも、別の制約 UQ_Order_Code（Code が行と重なる）は照合される"
                                    );
                                    Text_Expect(
                                        problems,
                                        Validate(null, 7) == "Unique",
                                        "Code が未入力（空文字列の行と重なる）でも、Code の所見は捨てられて通る"
                                    );
                                    return problems;
                                }
                            )
                    ),
                ]
            ),
        ];

    /// <summary>UniquenessGenerationTests の Order に、名前つきの Memo の一意制約を付けた図（Generate_NullableSingleColumn_EmitsNullGuard）</summary>
    private static ErDiagram QueryText_UniquenessMemoDiagram() =>
        QueryText_UniquenessDiagram(
            (_, memo) => [new UniqueConstraint { Name = "UQ_Order_Memo", ColumnIds = { memo.Id } }]
        );

    /// <summary>UniquenessGenerationTests の Order に、名前なしの (Code, Memo) の複合一意制約を付けた図（Generate_UnnamedComposite_UsesSynthesizedName）</summary>
    private static ErDiagram QueryText_UniquenessCompositeDiagram() =>
        QueryText_UniquenessDiagram(
            (code, memo) => [new UniqueConstraint { ColumnIds = { code.Id, memo.Id } }]
        );

    // ===== SyncSupportGenerationTests：宣言・呼び出し・生成するオブジェクト・記述子・SQLite での実行へ移した分 =====

    /// <summary>名前 <paramref name="typeName"/> の型の宣言の構文木に、単純名 <paramref name="identifier"/> の識別子が 1 つも現れない</summary>
    private static CodeRule QueryText_TypeHasNoIdentifier(string typeName, string identifier) =>
        NoTypes(
            $"{typeName} の中で {identifier} を参照する",
            type =>
                type.Name == typeName
                && type.DeclaringSyntaxReferences.Any(reference =>
                    reference
                        .GetSyntax()
                        .DescendantNodes()
                        .OfType<IdentifierNameSyntax>()
                        .Any(name => name.Identifier.ValueText == identifier)
                )
        );

    /// <summary>
    /// 生成物のサーバー側の <c>SyncSourceServices</c>（同期対象テーブルごとの差分ソースの登録を問う表）が、<paramref name="expected"/>
    /// （<c>型引数の名前:報告名</c>）と完全一致する
    /// </summary>
    private static ExecCheck QueryText_SyncSourceServices(params string[] expected) =>
        new(
            "sync-source-services-table",
            assembly =>
            {
                var actual = (
                    (IEnumerable)
                        ProbeKit.GetStaticField(
                            ProbeKit.Type(assembly, "GeneratedRemoteEndpoints"),
                            "SyncSourceServices"
                        )
                )
                    .Cast<System.Runtime.CompilerServices.ITuple>()
                    .Select(entry =>
                        $"{string.Join(",", ((Type)entry[0]!).GetGenericArguments().Select(argument => argument.Name))}:{entry[1]}"
                    )
                    .ToList();

                return actual.SequenceEqual(expected)
                    ? []
                    :
                    [
                        $"SyncSourceServices が [{string.Join("; ", actual)}]（期待 [{string.Join("; ", expected)}]）",
                    ];
            }
        );

    /// <summary>引用の要る名前の注文の表の名前（" と ' と空白を含む）</summary>
    private const string QueryText_QuotedOrdersTable = "sync \"o'rd\" ers";

    /// <summary>引用の要る名前の注文のキーの列の名前</summary>
    private const string QueryText_QuotedOrderKey = "order \"i'd";

    /// <summary>引用の要る名前の注文の除外 blob の列の名前</summary>
    private const string QueryText_QuotedAttachment = "att \"a'ch";

    /// <summary>同期の図の注文の表名・キーの列名・除外 blob の列名を、引用の要る名前へ変える（図をそのまま変えて返す）</summary>
    /// <param name="diagram">同期の図（<see cref="SyncFixtureDefinition.Build"/> か <see cref="SyncFixtureDefinition.BuildSqliteMirror"/>）</param>
    private static ErDiagram QueryText_SyncQuotedNamesDiagram(ErDiagram diagram)
    {
        var orders = diagram.Entities.First(entity => entity.TableName == "sync_orders");
        orders.TableName = QueryText_QuotedOrdersTable;
        orders.Columns.First(column => column.Name == "order_id").Name = QueryText_QuotedOrderKey;
        orders.Columns.First(column => column.Name == "attachment").Name =
            QueryText_QuotedAttachment;
        return diagram;
    }

    /// <summary>SyncFixture の図で同期の対象にしない印を付けた表の名前（ローカルの表名）</summary>
    private static readonly string[] QueryText_SyncFlaggedTables = ["sync_drafts", "sync_settings"];

    /// <summary>
    /// 生成物の登録が持つ印の表の名前（<c>DiagramExcludedTableNames</c>）を読み、図の印の表と同じ集合でなければ問題に積む
    /// </summary>
    private static string[] QueryText_SyncFlaggedNames(Assembly assembly, List<string> problems)
    {
        var extensions = ProbeKit.Type(assembly, "GeneratedSyncServiceCollectionExtensions");
        var names = (string[])ProbeKit.GetStaticField(extensions, "DiagramExcludedTableNames");

        if (!names.Order(StringComparer.Ordinal).SequenceEqual(QueryText_SyncFlaggedTables))
        {
            problems.Add(
                $"DiagramExcludedTableNames が [{string.Join(", ", names)}]（期待 [{string.Join(", ", QueryText_SyncFlaggedTables)}]）"
            );
        }

        return names;
    }

    /// <summary>接続の SQL の文 1 つを流す</summary>
    private static void QueryText_RunSql(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        string sql
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>接続の SQL の文 1 つを流し、最初の列の整数を返す</summary>
    private static long QueryText_ScalarSql(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        string sql
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(
            command.ExecuteScalar(),
            System.Globalization.CultureInfo.InvariantCulture
        );
    }

    /// <summary>印の表（大文字小文字を区別しない）の行の状態が状態の表 2 つに何行あるか</summary>
    private static long QueryText_FlaggedStateRows(
        Microsoft.Data.Sqlite.SqliteConnection connection
    ) =>
        QueryText_ScalarSql(
            connection,
            "SELECT (SELECT COUNT(*) FROM quicker_sync_row WHERE table_name COLLATE NOCASE IN ('sync_drafts', 'sync_settings')) "
                + "+ (SELECT COUNT(*) FROM quicker_sync_table WHERE table_name COLLATE NOCASE IN ('sync_drafts', 'sync_settings'))"
        );

    /// <summary>印の表（大文字小文字を区別しない）に張られた接頭辞 quicker_sync_trg_ のトリガーの数</summary>
    private static long QueryText_FlaggedPrefixTriggers(
        Microsoft.Data.Sqlite.SqliteConnection connection
    ) =>
        QueryText_ScalarSql(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' "
                + "AND tbl_name COLLATE NOCASE IN ('sync_drafts', 'sync_settings') "
                + "AND lower(substr(name, 1, 17)) = 'quicker_sync_trg_'"
        );

    /// <summary>
    /// 印の表を持つ図（SyncFixture）の生成物で、前の生成が印の表に残した接頭辞のトリガーと行の状態を、開くたびの確認
    /// （<c>SyncLocalTrackingGuard.Check</c>）が 1 回の修復で落とすことを、実際の SQLite（図の SQLite 方言の DDL）で確かめる
    /// </summary>
    private static ExecCheck QueryText_SyncFlaggedLeftoversDroppedOnOpen() =>
        new(
            "flagged-leftovers-dropped-on-open",
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    SyncFixtureDefinition.BuildSqliteMirror(),
                    (_, connectionString) =>
                    {
                        var problems = new List<string>();
                        var names = QueryText_SyncFlaggedNames(assembly, problems);
                        var all = QueryText_SyncDescriptors(assembly)
                            .Select(item => item.Descriptor)
                            .ToArray();
                        var orders = all.Single(descriptor =>
                            (string)ProbeKit.Get(descriptor, "TableName")! == "sync_orders"
                        );
                        var tracking = ProbeKit.Type(assembly, "SyncLocalTracking");
                        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                            connectionString
                        );
                        connection.Open();
                        ProbeKit.CallStatic(
                            tracking,
                            "Ensure",
                            connection,
                            QueryText_DescriptorList(assembly, all)
                        );

                        // 同期する表の行（記録される）と印の表の行を入れてから、前の生成の残りを作る：接頭辞のトリガー
                        // 2 つ（片方は大文字の表名で張る）・接頭辞の無い利用者のトリガー・行の状態 2 行（片方は大文字）
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO sync_orders (order_id, customer_name) VALUES (7, 'seven')"
                        );
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO sync_drafts (draft_id, order_id, memo) VALUES (1, 7, 'kept')"
                        );
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO sync_settings (setting_id, value) VALUES (1, 'kept')"
                        );
                        QueryText_RunSql(
                            connection,
                            "CREATE TRIGGER quicker_sync_trg_sync_drafts_ai AFTER INSERT ON sync_drafts BEGIN SELECT 1; END"
                        );
                        QueryText_RunSql(
                            connection,
                            "CREATE TRIGGER QUICKER_SYNC_TRG_sync_settings_au AFTER UPDATE ON SYNC_SETTINGS BEGIN SELECT 1; END"
                        );
                        QueryText_RunSql(
                            connection,
                            "CREATE TRIGGER drafts_user_audit AFTER DELETE ON sync_drafts BEGIN SELECT 1; END"
                        );
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO quicker_sync_row (table_name, \"key\", dirty, deleted, blob_columns, change_seq) "
                                + "VALUES ('sync_drafts', 1, 1, 0, '', 1)"
                        );
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO quicker_sync_table (table_name, anchor) VALUES ('SYNC_SETTINGS', NULL)"
                        );

                        var orderTriggers = QueryText_ScalarSql(
                            connection,
                            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND tbl_name = 'sync_orders'"
                        );
                        var guard = ProbeKit.Create(
                            ProbeKit.Type(assembly, "SyncLocalTrackingGuard"),
                            QueryText_DescriptorList(assembly, all),
                            names
                        );
                        ProbeKit.Call(guard, "Check", connection);

                        if (QueryText_FlaggedPrefixTriggers(connection) != 0)
                        {
                            problems.Add("確認の後も印の表に接頭辞のトリガーが残る");
                        }

                        if (QueryText_FlaggedStateRows(connection) != 0)
                        {
                            problems.Add("確認の後も印の表の行の状態が残る");
                        }

                        if ((int)ProbeKit.Get(guard, "RepairCount")! != 1)
                        {
                            problems.Add(
                                $"確認の修復の回数が {ProbeKit.Get(guard, "RepairCount")}（期待 1）"
                            );
                        }

                        if (
                            QueryText_ScalarSql(
                                connection,
                                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND name = 'drafts_user_audit'"
                            ) != 1
                        )
                        {
                            problems.Add("接頭辞の無い利用者のトリガーが消えた");
                        }

                        if (
                            QueryText_ScalarSql(
                                connection,
                                "SELECT (SELECT COUNT(*) FROM sync_drafts) + (SELECT COUNT(*) FROM sync_settings)"
                            ) != 2
                        )
                        {
                            problems.Add("印の表の行が消えた");
                        }

                        var expectedOrderTriggers = (
                            (IEnumerable)ProbeKit.CallStatic(tracking, "TriggersFor", orders)!
                        )
                            .Cast<object>()
                            .Count();

                        if (
                            orderTriggers != expectedOrderTriggers
                            || QueryText_ScalarSql(
                                connection,
                                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND tbl_name = 'sync_orders'"
                            ) != expectedOrderTriggers
                        )
                        {
                            problems.Add("同期する表 sync_orders のトリガーが変わった");
                        }

                        if (
                            QueryText_ScalarSql(
                                connection,
                                "SELECT COUNT(*) FROM quicker_sync_row WHERE table_name = 'sync_orders' AND \"key\" = 7"
                            ) != 1
                        )
                        {
                            problems.Add("同期する表 sync_orders の行の状態が消えた");
                        }

                        // 落とした後は印の表への書き込みが記録されない
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO sync_drafts (draft_id, order_id, memo) VALUES (2, 7, 'after')"
                        );

                        if (QueryText_FlaggedStateRows(connection) != 0)
                        {
                            problems.Add("確認の後の印の表への挿入が行の状態に残る");
                        }

                        return Task.FromResult<IEnumerable<string>>(problems);
                    }
                )
        );

    /// <summary>
    /// 印の表の名前が確認の定義のハッシュに入り、印の表の行の状態だけが残る DB（スキーマの版は動かない）を、名前を渡す確認が
    /// 覚えた組で通さずに確かめ直して落とすことを、実際の SQLite で確かめる
    /// </summary>
    private static ExecCheck QueryText_SyncFlaggedNamesInDefinitionHash() =>
        new(
            "flagged-names-in-definition-hash",
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    SyncFixtureDefinition.BuildSqliteMirror(),
                    (_, connectionString) =>
                    {
                        var problems = new List<string>();
                        var names = QueryText_SyncFlaggedNames(assembly, problems);
                        var all = QueryText_SyncDescriptors(assembly)
                            .Select(item => item.Descriptor)
                            .ToArray();
                        var guardType = ProbeKit.Type(assembly, "SyncLocalTrackingGuard");
                        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                            connectionString
                        );
                        connection.Open();

                        object NewGuard(string[] excluded) =>
                            ProbeKit.Create(
                                guardType,
                                QueryText_DescriptorList(assembly, all),
                                excluded
                            );

                        (int Full, int Repair) Run(object guard)
                        {
                            ProbeKit.Call(guard, "Check", connection);
                            return (
                                (int)ProbeKit.Get(guard, "FullCheckCount")!,
                                (int)ProbeKit.Get(guard, "RepairCount")!
                            );
                        }

                        void Expect(
                            string label,
                            (int Full, int Repair) actual,
                            int full,
                            int repair
                        )
                        {
                            if (actual != (full, repair))
                            {
                                problems.Add(
                                    $"{label}: 全体の確認 {actual.Full} 回・修復 {actual.Repair} 回（期待 {full} 回・{repair} 回）"
                                );
                            }
                        }

                        // 名前を渡さない確認が張って覚える。行の状態を足してもスキーマの版は動かないので、同じ定義の
                        // 確認は覚えた組で通す（対照）
                        Expect("名前を渡さない最初の確認", Run(NewGuard([])), 1, 1);
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO quicker_sync_row (table_name, \"key\", dirty, deleted, blob_columns, change_seq) "
                                + "VALUES ('Sync_Drafts', 1, 1, 0, '', 1)"
                        );
                        QueryText_RunSql(
                            connection,
                            "INSERT INTO quicker_sync_table (table_name, anchor) VALUES ('sync_settings', NULL)"
                        );
                        Expect("名前を渡さない 2 回目の確認", Run(NewGuard([])), 0, 0);

                        if (QueryText_FlaggedStateRows(connection) != 2)
                        {
                            problems.Add("名前を渡さない確認が印の表の行の状態に触れた");
                        }

                        // 名前を渡す確認は定義が違うので覚えた組を使わず、行の状態だけでそろっていないと判定して落とす
                        Expect("名前を渡す確認", Run(NewGuard(names)), 1, 1);

                        if (QueryText_FlaggedStateRows(connection) != 0)
                        {
                            problems.Add("名前を渡す確認の後も印の表の行の状態が残る");
                        }

                        Expect("名前を渡す 2 回目の確認", Run(NewGuard(names)), 0, 0);

                        // 行の状態が無く接頭辞のトリガーだけが残る印の表も、そろっていないと判定して落とす
                        QueryText_RunSql(
                            connection,
                            "CREATE TRIGGER quicker_sync_trg_sync_settings_ai AFTER INSERT ON sync_settings BEGIN SELECT 1; END"
                        );
                        Expect("トリガーだけが残る DB の確認", Run(NewGuard(names)), 1, 1);

                        if (QueryText_FlaggedPrefixTriggers(connection) != 0)
                        {
                            problems.Add(
                                "トリガーだけが残る DB の確認の後も印の表に接頭辞のトリガーが残る"
                            );
                        }

                        return Task.FromResult<IEnumerable<string>>(problems);
                    }
                )
        );

    /// <summary>
    /// 生成した登録の除外の検証（<c>ValidatedSyncExclusions</c>）が、図で印を付けた表の型を専用の文で名指しして断ることを確かめる
    /// </summary>
    private static ExecCheck QueryText_SyncFlaggedTypesRefusedInExclusions() =>
        new(
            "flagged-types-refused-in-exclusions",
            assembly =>
            {
                var problems = new List<string>();
                var extensions = ProbeKit.Type(
                    assembly,
                    "GeneratedSyncServiceCollectionExtensions"
                );
                var draft = ProbeKit.Type(assembly, "SyncDraftEntity");
                var setting = ProbeKit.Type(assembly, "SyncSettingEntity");
                var note = ProbeKit.Type(assembly, "SyncNoteEntity");
                var types = (Type[])
                    ProbeKit.GetStaticField(extensions, "DiagramExcludedEntityTypes");

                if (
                    !types
                        .Select(type => type.Name)
                        .Order(StringComparer.Ordinal)
                        .SequenceEqual(["SyncDraftEntity", "SyncSettingEntity"])
                )
                {
                    problems.Add(
                        $"DiagramExcludedEntityTypes が [{string.Join(", ", types.Select(type => type.Name))}]"
                    );
                }

                string? Refusal(params Type[] excluded)
                {
                    try
                    {
                        ProbeKit.CallStatic(
                            extensions,
                            "ValidatedSyncExclusions",
                            (object)excluded
                        );
                        return null;
                    }
                    catch (TargetInvocationException exception)
                        when (exception.InnerException is ArgumentException argument)
                    {
                        return argument.Message;
                    }
                }

                void ExpectRefusal(
                    string label,
                    Type[] excluded,
                    string named,
                    params string[] notNamed
                )
                {
                    var message = Refusal(excluded);

                    if (message is null || !message.Contains(named, StringComparison.Ordinal))
                    {
                        problems.Add($"{label}: 断りの文が「{message}」（期待「{named}」を含む）");
                    }
                    else if (
                        notNamed.FirstOrDefault(name =>
                            message.Contains(name, StringComparison.Ordinal)
                        ) is
                        { } extra
                    )
                    {
                        problems.Add($"{label}: 断りの文「{message}」が {extra} を名指しする");
                    }
                }

                ExpectRefusal(
                    "印の型 1 つ",
                    [draft],
                    "already excludes from sync: SyncDraftEntity."
                );
                ExpectRefusal(
                    "同期する型と印の型",
                    [note, setting],
                    "already excludes from sync: SyncSettingEntity.",
                    "SyncNoteEntity"
                );
                ExpectRefusal(
                    "同期する型でない型",
                    [typeof(string)],
                    "not synchronised entity types: String."
                );

                if (Refusal(note) is { } refused)
                {
                    problems.Add($"同期する型だけの除外が断られた（{refused}）");
                }

                return problems;
            }
        );

    /// <summary>記述子を <c>ISyncTableDescriptor</c> の配列（<c>IReadOnlyList&lt;ISyncTableDescriptor&gt;</c> として渡せる形）にする</summary>
    private static Array QueryText_DescriptorList(Assembly assembly, params object[] descriptors)
    {
        var list = Array.CreateInstance(
            ProbeKit.Type(assembly, "ISyncTableDescriptor"),
            descriptors.Length
        );

        for (var i = 0; i < descriptors.Length; i++)
        {
            list.SetValue(descriptors[i], i);
        }

        return list;
    }

    /// <summary>
    /// 引用の要る名前の図の生成物で、実際の SQLite（図の SQLite 方言の DDL）に <c>SyncLocalTracking.Ensure</c> を流し、
    /// トリガーの名前・<c>tbl_name</c> と、挿入と除外 blob の更新の記録を確かめる
    /// </summary>
    private static ExecCheck QueryText_SyncQuotedNamesTrackingOnSqlite() =>
        new(
            "quoted-names-local-tracking-on-sqlite",
            assembly =>
                ProbeKit.WithSqlite(
                    assembly,
                    QueryText_SyncQuotedNamesDiagram(SyncFixtureDefinition.BuildSqliteMirror()),
                    (_, connectionString) =>
                    {
                        var problems = new List<string>();
                        var all = QueryText_SyncDescriptors(assembly)
                            .Select(item => item.Descriptor)
                            .ToArray();
                        var orders = all.Single(descriptor =>
                            (string)ProbeKit.Get(descriptor, "TableName")!
                            == QueryText_QuotedOrdersTable
                        );
                        var tracking = ProbeKit.Type(assembly, "SyncLocalTracking");
                        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                            connectionString
                        );
                        connection.Open();

                        var changed = (
                            (IEnumerable)
                                ProbeKit.CallStatic(
                                    tracking,
                                    "Ensure",
                                    connection,
                                    QueryText_DescriptorList(assembly, all)
                                )!
                        )
                            .Cast<string>()
                            .ToList();

                        if (!changed.Contains(QueryText_QuotedOrdersTable))
                        {
                            problems.Add(
                                $"Ensure が引用の要る名前の表を張った表に含めない（{string.Join(", ", changed)}）"
                            );
                        }

                        var expected = (
                            (IEnumerable)ProbeKit.CallStatic(tracking, "TriggersFor", orders)!
                        )
                            .Cast<object>()
                            .Select(trigger => (string)ProbeKit.Get(trigger, "Name")!)
                            .Order(StringComparer.Ordinal)
                            .ToList();
                        var actual = new List<string>();

                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText =
                                "SELECT name, tbl_name FROM sqlite_master WHERE type = 'trigger' AND tbl_name = @table ORDER BY name";
                            command.Parameters.AddWithValue("@table", QueryText_QuotedOrdersTable);
                            using var reader = command.ExecuteReader();

                            while (reader.Read())
                            {
                                actual.Add(reader.GetString(0));

                                if (reader.GetString(1) != QueryText_QuotedOrdersTable)
                                {
                                    problems.Add(
                                        $"トリガー {reader.GetString(0)} の tbl_name が {reader.GetString(1)}"
                                    );
                                }
                            }
                        }

                        if (!actual.SequenceEqual(expected.Order(StringComparer.Ordinal)))
                        {
                            problems.Add(
                                $"表 {QueryText_QuotedOrdersTable} のトリガーが [{string.Join("; ", actual)}]（期待 [{string.Join("; ", expected)}]）"
                            );
                        }

                        if (
                            expected.Any(name =>
                                !name.StartsWith(
                                    "quicker_sync_trg_" + QueryText_QuotedOrdersTable + "_",
                                    StringComparison.Ordinal
                                )
                            )
                        )
                        {
                            problems.Add(
                                $"トリガーの名前が生の表の名前を含まない（[{string.Join("; ", expected)}]）"
                            );
                        }

                        static string Quote(string name) =>
                            "\"" + name.Replace("\"", "\"\"") + "\"";

                        void Run(string sql)
                        {
                            using var command = connection.CreateCommand();
                            command.CommandText = sql;
                            command.ExecuteNonQuery();
                        }

                        Run(
                            $"INSERT INTO {Quote(QueryText_QuotedOrdersTable)} ({Quote(QueryText_QuotedOrderKey)}, customer_name) VALUES (7, 'seven')"
                        );
                        Run("UPDATE quicker_sync_row SET blob_columns = ''");
                        Run(
                            $"UPDATE {Quote(QueryText_QuotedOrdersTable)} SET {Quote(QueryText_QuotedAttachment)} = x'0102' WHERE {Quote(QueryText_QuotedOrderKey)} = 7"
                        );

                        var accessor = (
                            (IEnumerable)ProbeKit.Get(orders, "UnboundedBinaryColumnNames")!
                        )
                            .Cast<string>()
                            .Single();
                        var rows = new List<string>();

                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText =
                                "SELECT table_name, \"key\", dirty, deleted, blob_columns FROM quicker_sync_row";
                            using var reader = command.ExecuteReader();

                            while (reader.Read())
                            {
                                rows.Add(
                                    $"{reader.GetString(0)}|{reader.GetValue(1)}|{reader.GetInt64(2)}|{reader.GetInt64(3)}|{reader.GetString(4)}"
                                );
                            }
                        }

                        var expectedRow = $"{QueryText_QuotedOrdersTable}|7|1|0|{accessor}";

                        if (!rows.SequenceEqual([expectedRow]))
                        {
                            problems.Add(
                                $"行の状態の表が [{string.Join("; ", rows)}]（期待 [{expectedRow}]）"
                            );
                        }

                        // 記録させずに書く（生成した WriteUntrackedAsync）：渡した接続で書いた行は記録されず、終わった後の
                        // 書き込みは記録される
                        ProbeKit.Await(
                            ProbeKit.CallStatic(
                                tracking,
                                "WriteUntrackedAsync",
                                connection,
                                (Func<System.Data.Common.DbConnection, CancellationToken, Task>)(
                                    (inside, _) =>
                                    {
                                        using var command = inside.CreateCommand();
                                        command.CommandText =
                                            $"INSERT INTO {Quote(QueryText_QuotedOrdersTable)} ({Quote(QueryText_QuotedOrderKey)}, customer_name) VALUES (8, 'eight')";
                                        command.ExecuteNonQuery();

                                        return Task.CompletedTask;
                                    }
                                ),
                                CancellationToken.None
                            )
                        );
                        Run(
                            $"INSERT INTO {Quote(QueryText_QuotedOrdersTable)} ({Quote(QueryText_QuotedOrderKey)}, customer_name) VALUES (9, 'nine')"
                        );

                        var recorded = new List<string>();

                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText =
                                "SELECT \"key\" FROM quicker_sync_row ORDER BY \"key\"";
                            using var reader = command.ExecuteReader();

                            while (reader.Read())
                            {
                                recorded.Add(
                                    Convert.ToString(
                                        reader.GetValue(0),
                                        System.Globalization.CultureInfo.InvariantCulture
                                    )!
                                );
                            }
                        }

                        if (!recorded.SequenceEqual(["7", "9"]))
                        {
                            problems.Add(
                                $"記録させずに書いた行（キー 8）の後の行の状態の表のキーが [{string.Join(", ", recorded)}]（期待 [7, 9]）"
                            );
                        }

                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText = "SELECT applying FROM quicker_sync_state";

                            if (
                                Convert.ToInt64(
                                    command.ExecuteScalar(),
                                    System.Globalization.CultureInfo.InvariantCulture
                                ) != 0
                            )
                            {
                                problems.Add("記録させずに書いた後、適用中の印が 0 に戻っていない");
                            }
                        }

                        return Task.FromResult<IEnumerable<string>>(problems);
                    }
                )
        );

    /// <summary>ローカルの口の検査の DB の接続ファクトリへ渡す接続文字列の Default Timeout（秒）</summary>
    private const int QueryText_LocalRowStoreTimeoutSeconds = 7;

    /// <summary>
    /// 図の SQLite 方言の DDL を当てた一時のファイル DB を作り、生成物の SQLite の <c>SqlConnectionFactory</c>（Pooling を書かない
    /// 接続文字列）の上に <c>SqliteLocalRowStore</c> を組んで <paramref name="run"/> を呼ぶ。終わった後、DB のファイルを移動して戻せる
    /// （ローカルの口が開いた接続がファイルを掴んでいない）ことを確かめる
    /// </summary>
    /// <param name="assembly">読み込んだ生成物</param>
    /// <param name="diagram">DDL を作る図（SQLite 方言）</param>
    /// <param name="run">ローカルの口・DB のファイルのパス・プールしない読み書き用の接続文字列を受け取って問題を返す</param>
    private static IReadOnlyList<string> QueryText_WithLocalRowStore(
        Assembly assembly,
        ErDiagram diagram,
        Func<object, string, string, IEnumerable<string>> run
    )
    {
        using var folder = new QuickER.Tests.TestSupport.TestTempFolder();
        var path = System.IO.Path.Combine(folder.Path, "local.db");
        var probeConnectionString = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = false,
        }.ToString();

        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(probeConnectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = new QuickER.Provider.Sqlite.SqliteDdlGenerator().Build(diagram);
            command.ExecuteNonQuery();
        }

        var storeType = ProbeKit.Type(assembly, "SqliteLocalRowStore");
        var factory = ProbeKit.Create(
            ProbeKit.Type(assembly, "SqlConnectionFactory", storeType.Namespace),
            $"Data Source={path};Default Timeout={QueryText_LocalRowStoreTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
        );
        var store = ProbeKit.Create(storeType, factory);
        var problems = run(store, path, probeConnectionString).ToList();

        // プールした接続はファイルを開いたまま持つので、Windows では移動が共有違反になる
        try
        {
            System.IO.File.Move(path, path + ".moved");
            System.IO.File.Move(path + ".moved", path);
        }
        catch (System.IO.IOException ex)
        {
            problems.Add(
                $"ローカルの口の接続を閉じた後に DB のファイルを移動できない（{ex.Message}）"
            );
        }

        return problems;
    }

    /// <summary>ローカルの口の総称のメソッドを、エンティティの型で閉じて呼び、タスクの結果を返す</summary>
    private static object? QueryText_CallStore(
        object store,
        string method,
        Type entityType,
        params object?[] arguments
    ) =>
        ProbeKit.Await(
            store
                .GetType()
                .GetMethod(method, BindingFlags.Public | BindingFlags.Instance)!
                .MakeGenericMethod(entityType)
                .Invoke(store, arguments)
        );

    /// <summary>ローカルの口の総称のメソッドを呼び、投げた例外（反射の包みを外したもの。投げなければ null）を返す</summary>
    private static Exception? QueryText_StoreThrows(
        object store,
        string method,
        Type entityType,
        params object?[] arguments
    )
    {
        try
        {
            QueryText_CallStore(store, method, entityType, arguments);
            return null;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            return inner;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>識別子を SQLite の引用で囲む</summary>
    private static string QueryText_QuoteSqlite(string name) =>
        "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>生成物のエンティティの型のうち、表の名前が <paramref name="table"/> のもの（<c>[Table]</c> で引く）</summary>
    private static Type QueryText_EntityOfTable(Assembly assembly, string table) =>
        assembly
            .GetTypes()
            .Single(type =>
                type.GetCustomAttribute<System.ComponentModel.DataAnnotations.Schema.TableAttribute>()?.Name
                == table
            );

    /// <summary>エンティティの型の、列名が <paramref name="column"/> のプロパティ（<c>[Column]</c> で引く）</summary>
    private static PropertyInfo QueryText_ColumnProperty(Type entityType, string column) =>
        entityType
            .GetProperties()
            .Single(property =>
                property
                    .GetCustomAttribute<System.ComponentModel.DataAnnotations.Schema.ColumnAttribute>()
                    ?.Name == column
            );

    /// <summary>
    /// 表の 1 行を、<paramref name="skipped"/> 以外の列を名前の順に「列=格納の型:値」で並べたテキストにして読む（行が無ければ null）
    /// </summary>
    private static string? QueryText_ReadRowText(
        System.Data.Common.DbConnection connection,
        string table,
        string keyColumn,
        string sqlKey,
        params string[] skipped
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT * FROM {QueryText_QuoteSqlite(table)} WHERE {QueryText_QuoteSqlite(keyColumn)} = {sqlKey}";
        using var reader = command.ExecuteReader();

        if (!reader.Read())
        {
            return null;
        }

        var parts = new List<string>();

        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (skipped.Contains(reader.GetName(i), StringComparer.Ordinal))
            {
                continue;
            }

            var value = reader.GetValue(i);
            var text = value switch
            {
                DBNull => "null:",
                long number => "integer:"
                    + number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                double real => "real:"
                    + real.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                string s => "text:" + s,
                byte[] bytes => "blob:" + Convert.ToHexString(bytes),
                _ => "other:" + value,
            };
            parts.Add($"{reader.GetName(i)}={text}");
        }

        parts.Sort(StringComparer.Ordinal);
        return string.Join(";", parts);
    }

    /// <summary>接続の上で文を 1 つ流す</summary>
    private static void QueryText_Run(System.Data.Common.DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// ローカルの口の行の操作を、呼び出し側が開いた専用の接続と <c>BEGIN IMMEDIATE</c> の中で確かめる：表に 2 行（キー
    /// <paramref name="key1"/>・<paramref name="key2"/>）を生の文で入れてから、FindAsync・ExistsAsync（ある・無い）、DeleteAsync
    /// （消す・もう無い）、読んだエンティティの InsertAsync（同じ内容で戻る）、2 行目の内容をキー 1 へ書く UpdateAsync（無いキーは false・
    /// 除外 blob の列は元のまま）を流し、コミットの後の内容を確かめる
    /// </summary>
    /// <param name="store">ローカルの口</param>
    /// <param name="readConnectionString">確かめに使うプールしない接続文字列</param>
    /// <param name="entityType">表のエンティティの型</param>
    /// <param name="table">表の名前（引用していない）</param>
    /// <param name="keyColumn">キーの列の名前（引用していない）</param>
    /// <param name="excludedColumn">除外 blob の列の名前（無ければ null）</param>
    /// <param name="seedSql">2 行（と親の行）を入れる文</param>
    /// <param name="key1">1 行目のキー（キーのプロパティの型）</param>
    /// <param name="key2">2 行目のキー（キーのプロパティの型）</param>
    /// <param name="missingKey">無い行のキー（キーのプロパティの型）</param>
    /// <param name="sqlKey1">1 行目のキーの SQL のリテラル</param>
    /// <param name="sqlKey2">2 行目のキーの SQL のリテラル</param>
    /// <param name="notWritten">書き込みが値を書かない列（計算列）。内容の比べ方から外す</param>
    private static IEnumerable<string> QueryText_LocalRowStoreCrud(
        object store,
        string readConnectionString,
        Type entityType,
        string table,
        string keyColumn,
        string? excludedColumn,
        string seedSql,
        object key1,
        object key2,
        object missingKey,
        string sqlKey1,
        string sqlKey2,
        params string[] notWritten
    )
    {
        var problems = new List<string>();
        var keyProperty = QueryText_ColumnProperty(entityType, keyColumn);
        string[] skipped =
        [
            keyColumn,
            .. excludedColumn is null ? Array.Empty<string>() : [excludedColumn],
            .. notWritten,
        ];

        string? ReadExcluded(System.Data.Common.DbConnection connection, string sqlKey)
        {
            if (excludedColumn is null)
            {
                return null;
            }

            using var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT hex({QueryText_QuoteSqlite(excludedColumn)}) FROM {QueryText_QuoteSqlite(table)} "
                + $"WHERE {QueryText_QuoteSqlite(keyColumn)} = {sqlKey}";
            return command.ExecuteScalar() as string;
        }

        using var connection = (System.Data.Common.DbConnection)
            ProbeKit.Call(store, "CreateDedicatedConnection")!;
        connection.Open();
        QueryText_Run(connection, seedSql);

        var row2Before = QueryText_ReadRowText(connection, table, keyColumn, sqlKey2, skipped);
        var excluded1Before = ReadExcluded(connection, sqlKey1);
        var ct = CancellationToken.None;

        QueryText_Run(connection, "BEGIN IMMEDIATE");

        var found1 = QueryText_CallStore(store, "FindAsync", entityType, connection, key1, ct);

        if (found1 is null || !Equals(keyProperty.GetValue(found1), key1))
        {
            problems.Add($"FindAsync({key1}) がキー {key1} の行を読まない（{found1 ?? "null"}）");
        }

        if (
            QueryText_CallStore(store, "FindAsync", entityType, connection, missingKey, ct) is
            { } ghost
        )
        {
            problems.Add($"FindAsync({missingKey}) が無い行を読んだ（{ghost}）");
        }

        if (QueryText_CallStore(store, "ExistsAsync", entityType, connection, key1, ct) is not true)
        {
            problems.Add($"ExistsAsync({key1}) が true でない");
        }

        if (
            QueryText_CallStore(store, "ExistsAsync", entityType, connection, missingKey, ct)
            is not false
        )
        {
            problems.Add($"ExistsAsync({missingKey}) が false でない");
        }

        var entity2 = QueryText_CallStore(store, "FindAsync", entityType, connection, key2, ct);

        if (entity2 is null)
        {
            problems.Add($"FindAsync({key2}) が行を読まない");
            QueryText_Run(connection, "ROLLBACK");
            return problems;
        }

        if (
            QueryText_CallStore(store, "DeleteAsync", entityType, connection, key2, ct) is not true
            || QueryText_CallStore(store, "ExistsAsync", entityType, connection, key2, ct)
                is not false
            || QueryText_CallStore(store, "DeleteAsync", entityType, connection, key2, ct)
                is not false
        )
        {
            problems.Add($"DeleteAsync({key2}) が行を消して true、もう一度は false にならない");
        }

        QueryText_CallStore(store, "InsertAsync", entityType, connection, entity2, ct);
        var row2Inserted = QueryText_ReadRowText(connection, table, keyColumn, sqlKey2, skipped);

        if (row2Inserted != row2Before)
        {
            problems.Add(
                $"読んだエンティティを InsertAsync で戻した行が元と違う（元 {row2Before}・戻した {row2Inserted ?? "無い"}）"
            );
        }

        // 2 行目の内容をキー 1 へ書く（除外 blob の列は読んでいないので空のまま渡る）
        keyProperty.SetValue(entity2, key1);

        if (
            QueryText_CallStore(store, "UpdateAsync", entityType, connection, entity2, ct)
            is not true
        )
        {
            problems.Add($"UpdateAsync（キー {key1}）が true でない");
        }

        var row1Updated = QueryText_ReadRowText(connection, table, keyColumn, sqlKey1, skipped);

        if (row1Updated != row2Before)
        {
            problems.Add(
                $"UpdateAsync の後のキー {key1} の行が 2 行目の内容でない（期待 {row2Before}・実際 {row1Updated ?? "無い"}）"
            );
        }

        if (ReadExcluded(connection, sqlKey1) != excluded1Before)
        {
            problems.Add(
                $"UpdateAsync が除外 blob の列 {excludedColumn} を変えた（元 {excluded1Before}・後 {ReadExcluded(connection, sqlKey1)}）"
            );
        }

        keyProperty.SetValue(entity2, missingKey);

        if (
            QueryText_CallStore(store, "UpdateAsync", entityType, connection, entity2, ct)
            is not false
        )
        {
            problems.Add($"無いキー {missingKey} の UpdateAsync が false でない");
        }

        QueryText_Run(connection, "COMMIT");

        using var reader = new Microsoft.Data.Sqlite.SqliteConnection(readConnectionString);
        reader.Open();

        if (
            QueryText_ReadRowText(reader, table, keyColumn, sqlKey1, skipped) != row2Before
            || QueryText_ReadRowText(reader, table, keyColumn, sqlKey2, skipped) != row2Before
        )
        {
            problems.Add("コミットの後の 2 行が、トランザクションの中で書いた内容でない");
        }

        return problems;
    }

    /// <summary>
    /// 同期の図の生成物の <c>SqliteLocalRowStore</c> を実際の SQLite で確かめる：専用の接続（プールしない・接続ファクトリの StateChange
    /// の処理）、注文の表（int のキー・除外 blob）の行の操作、除外 blob に値を持つエンティティの更新の拒否、IsUniqueViolation の分類と
    /// SAVEPOINT の後も外のトランザクションが続くこと
    /// </summary>
    /// <param name="sqliteDiagram">DDL を作る SQLite 方言の図</param>
    /// <param name="ordersTable">注文の表の名前</param>
    /// <param name="orderKey">注文のキーの列の名前</param>
    /// <param name="attachment">注文の除外 blob の列の名前</param>
    private static ExecCheck QueryText_SyncLocalRowStoreOnSqlite(
        Func<ErDiagram> sqliteDiagram,
        string ordersTable,
        string orderKey,
        string attachment
    ) =>
        new(
            "local-row-store-on-sqlite",
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    sqliteDiagram(),
                    (store, path, readConnectionString) =>
                    {
                        var problems = new List<string>();
                        var orderType = QueryText_EntityOfTable(assembly, ordersTable);
                        var markerType = QueryText_EntityOfTable(assembly, "sync_markers");
                        var orders = QueryText_QuoteSqlite(ordersTable);
                        var ct = CancellationToken.None;

                        // 専用の接続：開く前に返り、プールしない・接続ファクトリの StateChange の処理が働く
                        using (
                            var dedicated = (System.Data.Common.DbConnection)
                                ProbeKit.Call(store, "CreateDedicatedConnection")!
                        )
                        {
                            if (dedicated.State != System.Data.ConnectionState.Closed)
                            {
                                problems.Add(
                                    $"CreateDedicatedConnection が {dedicated.State} の接続を返した"
                                );
                            }

                            if (
                                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(
                                    dedicated.ConnectionString
                                ).Pooling
                            )
                            {
                                problems.Add(
                                    $"専用の接続の接続文字列がプールする（{dedicated.ConnectionString}）"
                                );
                            }

                            dedicated.Open();

                            using var pragma = dedicated.CreateCommand();
                            pragma.CommandText = "PRAGMA busy_timeout";
                            var busy = Convert.ToInt64(
                                pragma.ExecuteScalar(),
                                System.Globalization.CultureInfo.InvariantCulture
                            );

                            if (busy != QueryText_LocalRowStoreTimeoutSeconds * 1000)
                            {
                                problems.Add(
                                    $"専用の接続の busy_timeout が {busy}（期待 {QueryText_LocalRowStoreTimeoutSeconds * 1000}＝接続ファクトリが開いたときに合わせる）"
                                );
                            }

                            pragma.CommandText = "PRAGMA foreign_keys";

                            if (
                                Convert.ToInt64(
                                    pragma.ExecuteScalar(),
                                    System.Globalization.CultureInfo.InvariantCulture
                                ) != 1
                            )
                            {
                                problems.Add("専用の接続で外部キーの検査が入っていない");
                            }
                        }

                        problems.AddRange(
                            QueryText_LocalRowStoreCrud(
                                store,
                                readConnectionString,
                                orderType,
                                ordersTable,
                                orderKey,
                                attachment,
                                $"INSERT INTO {orders} ({QueryText_QuoteSqlite(orderKey)}, customer_name, {QueryText_QuoteSqlite(attachment)}, row_ver, summary) "
                                    + "VALUES (1, 'one', x'0101', x'01', 's1'), (2, 'two', x'0202', x'02', 's2');",
                                1,
                                2,
                                99,
                                "1",
                                "2",
                                // summary は図の計算列（書き込みが値を書かない）
                                "summary"
                            )
                        );

                        using var connection = (System.Data.Common.DbConnection)
                            ProbeKit.Call(store, "CreateDedicatedConnection")!;
                        connection.Open();
                        QueryText_Run(
                            connection,
                            "INSERT INTO sync_markers (marker_id, code) VALUES (1, 'A')"
                        );
                        QueryText_Run(connection, "BEGIN IMMEDIATE");

                        // 除外 blob に値を持つエンティティの更新は、書く前に断る
                        var order = QueryText_CallStore(
                            store,
                            "FindAsync",
                            orderType,
                            connection,
                            1,
                            ct
                        )!;
                        var attachmentProperty = QueryText_ColumnProperty(orderType, attachment);
                        attachmentProperty.SetValue(order, new byte[] { 9 });

                        if (
                            QueryText_StoreThrows(
                                store,
                                "UpdateAsync",
                                orderType,
                                connection,
                                order,
                                ct
                            )
                            is not InvalidOperationException
                        )
                        {
                            problems.Add(
                                "除外 blob に値を持つエンティティの UpdateAsync が InvalidOperationException で断らない"
                            );
                        }

                        attachmentProperty.SetValue(order, null);

                        // 違反の分類：SAVEPOINT の中で起こし、ROLLBACK TO で戻す
                        void Classify(string label, Exception? failure, bool expected)
                        {
                            if (failure is not System.Data.Common.DbException db)
                            {
                                problems.Add(
                                    $"{label} が DbException にならない（{failure?.GetType().Name ?? "成功した"}）"
                                );
                                return;
                            }

                            if (
                                ProbeKit.Call(store, "IsUniqueViolation", db) is not bool answer
                                || answer != expected
                            )
                            {
                                problems.Add(
                                    $"{label} の IsUniqueViolation が {expected} でない（{db.Message}）"
                                );
                            }
                        }

                        QueryText_Run(connection, "SAVEPOINT probe");
                        Classify(
                            "主キーの重なり",
                            QueryText_StoreThrows(
                                store,
                                "InsertAsync",
                                orderType,
                                connection,
                                order,
                                ct
                            ),
                            expected: true
                        );
                        QueryText_Run(connection, "ROLLBACK TO probe");

                        var marker = QueryText_CallStore(
                            store,
                            "FindAsync",
                            markerType,
                            connection,
                            1,
                            ct
                        )!;
                        QueryText_ColumnProperty(markerType, "marker_id").SetValue(marker, 2);
                        Classify(
                            "一意制約の違反",
                            QueryText_StoreThrows(
                                store,
                                "InsertAsync",
                                markerType,
                                connection,
                                marker,
                                ct
                            ),
                            expected: true
                        );
                        QueryText_Run(connection, "ROLLBACK TO probe");

                        var keyProperty = QueryText_ColumnProperty(orderType, orderKey);
                        var nameProperty = QueryText_ColumnProperty(orderType, "customer_name");
                        keyProperty.SetValue(order, 50);
                        nameProperty.SetValue(order, null);
                        Classify(
                            "NOT NULL の違反",
                            QueryText_StoreThrows(
                                store,
                                "InsertAsync",
                                orderType,
                                connection,
                                order,
                                ct
                            ),
                            expected: false
                        );
                        QueryText_Run(connection, "ROLLBACK TO probe");
                        QueryText_Run(connection, "RELEASE probe");

                        // 違反を戻した後も、外のトランザクションで書いてコミットできる
                        keyProperty.SetValue(order, 60);
                        nameProperty.SetValue(order, "sixty");
                        QueryText_CallStore(store, "InsertAsync", orderType, connection, order, ct);
                        QueryText_Run(connection, "COMMIT");

                        using var reader = new Microsoft.Data.Sqlite.SqliteConnection(
                            readConnectionString
                        );
                        reader.Open();
                        using var count = reader.CreateCommand();
                        count.CommandText =
                            $"SELECT count(*) FROM {orders} WHERE {QueryText_QuoteSqlite(orderKey)} = 60";

                        if (
                            Convert.ToInt64(
                                count.ExecuteScalar(),
                                System.Globalization.CultureInfo.InvariantCulture
                            ) != 1
                        )
                        {
                            problems.Add(
                                "違反を ROLLBACK TO で戻した後に外のトランザクションで入れた行が、コミットの後に無い"
                            );
                        }

                        return problems;
                    }
                )
        );

    /// <summary>同期の値オブジェクトの図の生成物の <c>SqliteLocalRowStore</c> で、値オブジェクトのキーの表（syncvo_lines）の行の操作を確かめる</summary>
    private static ExecCheck QueryText_SyncLocalRowStoreValueObjectKeyOnSqlite() =>
        new(
            "local-row-store-value-object-key-on-sqlite",
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    QuickER.Tests.GeneratedSyncVoFixture.SyncVoFixtureDefinition.BuildSqliteMirror(),
                    (store, _, readConnectionString) =>
                    {
                        var lineType = ProbeKit.Type(assembly, "SyncvoLineEntity");
                        var keyType = QueryText_ColumnProperty(lineType, "line_id").PropertyType;
                        object Key(int value) => ProbeKit.CallStatic(keyType, "Create", value)!;

                        return QueryText_LocalRowStoreCrud(
                            store,
                            readConnectionString,
                            lineType,
                            "syncvo_lines",
                            "line_id",
                            null,
                            "INSERT INTO syncvo_orders (order_id, title, row_ver, photo) VALUES (1, 'one', x'01', x'01'); "
                                + "INSERT INTO syncvo_lines (line_id, order_id, qty, row_ver) VALUES (1, 1, 5, x'01'), (2, 1, 6, x'02');",
                            Key(1),
                            Key(2),
                            Key(99),
                            "1",
                            "2"
                        );
                    }
                )
        );

    /// <summary>同期のモデルの図の生成物の <c>SqliteLocalRowStore</c> で、文字列のキーの表（model_labels）の行の操作を確かめる</summary>
    private static ExecCheck QueryText_SyncLocalRowStoreStringKeyOnSqlite() =>
        new(
            "local-row-store-string-key-on-sqlite",
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    QuickER.Tests.GeneratedSyncModelFixture.SyncModelFixtureDefinition.BuildSqliteMirror(),
                    (store, _, readConnectionString) =>
                        QueryText_LocalRowStoreCrud(
                            store,
                            readConnectionString,
                            ProbeKit.Type(assembly, "ModelLabelEntity"),
                            "model_labels",
                            "label_code",
                            null,
                            "INSERT INTO model_folders (folder_id, name) VALUES (1, 'root'); "
                                + "INSERT INTO model_labels (label_code, folder_id, caption) VALUES ('L1', 1, 'one'), ('L2', 1, 'two');",
                            "L1",
                            "L2",
                            "L9",
                            "'L1'",
                            "'L2'"
                        )
                )
        );

    /// <summary>同期のモデルの図の model_items に 2 行（と親のフォルダ）を入れる文（payload は NOT NULL の除外 blob）</summary>
    private const string QueryText_ModelItemsSeedSql =
        "INSERT INTO model_folders (folder_id, name) VALUES (1, 'root'); "
        + "INSERT INTO model_items (item_id, folder_id, code, title, payload) VALUES (1, 1, 'c1', 't1', x'00'), (2, 1, 'c2', 't2', x'00'); ";

    /// <summary>
    /// 同期の図の注文の表（int のキー・NULL 許容の除外 blob）で、ローカルの口のキーの読み方と除外 blob の読み書きを確かめる 2 つの検査
    /// </summary>
    /// <param name="sqliteDiagram">DDL を作る SQLite 方言の図</param>
    /// <param name="ordersTable">注文の表の名前</param>
    /// <param name="orderKey">注文のキーの列の名前</param>
    /// <param name="attachment">注文の除外 blob の列の名前</param>
    private static ExecCheck[] QueryText_SyncOrdersKeysAndBinaryOnSqlite(
        Func<ErDiagram> sqliteDiagram,
        string ordersTable,
        string orderKey,
        string attachment
    )
    {
        var seed =
            $"INSERT INTO {QueryText_QuoteSqlite(ordersTable)} ({QueryText_QuoteSqlite(orderKey)}, customer_name, {QueryText_QuoteSqlite(attachment)}, row_ver, summary) "
            + "VALUES (1, 'one', x'0101', x'01', 's1'), (2, 'two', x'0202', x'02', 's2');";

        return
        [
            QueryText_SyncLocalRowStoreKeysOnSqlite(
                "local-row-store-keys-int-on-sqlite",
                sqliteDiagram,
                null,
                ordersTable,
                orderKey,
                seed,
                _ => [1, 2]
            ),
            QueryText_SyncLocalRowStoreBinaryOnSqlite(
                "local-row-store-binary-on-sqlite",
                sqliteDiagram,
                ordersTable,
                orderKey,
                seed,
                _ => 1,
                "1",
                _ => 99,
                notNull: false
            ),
        ];
    }

    /// <summary>
    /// 生成物の <c>SqliteLocalRowStore</c> の <c>ListKeysAsync</c>・<c>ConvertKey</c> を、図の SQLite 方言の DDL を当てた DB で確かめる
    /// （<see cref="QueryText_LocalRowStoreKeys"/>）
    /// </summary>
    /// <param name="name">検査の名前</param>
    /// <param name="sqliteDiagram">DDL を作る SQLite 方言の図</param>
    /// <param name="entityTypeName">表のエンティティの型の名前（無ければ <paramref name="table"/> の <c>[Table]</c> で引く）</param>
    /// <param name="table">表の名前（引用していない）</param>
    /// <param name="keyColumn">キーの列の名前（引用していない）</param>
    /// <param name="seedSql">行（と親の行）を入れる文</param>
    /// <param name="keys">入れた行のキー（キーのプロパティの型で作る）</param>
    private static ExecCheck QueryText_SyncLocalRowStoreKeysOnSqlite(
        string name,
        Func<ErDiagram> sqliteDiagram,
        string? entityTypeName,
        string table,
        string keyColumn,
        string seedSql,
        Func<Type, object[]> keys
    ) =>
        new(
            name,
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    sqliteDiagram(),
                    (store, _, _) =>
                    {
                        var entityType = entityTypeName is null
                            ? QueryText_EntityOfTable(assembly, table)
                            : ProbeKit.Type(assembly, entityTypeName);

                        return QueryText_LocalRowStoreKeys(
                            assembly,
                            store,
                            entityType,
                            table,
                            keyColumn,
                            seedSql,
                            keys(QueryText_ColumnProperty(entityType, keyColumn).PropertyType)
                        );
                    }
                )
        );

    /// <summary>
    /// ローカルの口のキーの読み方を、ローカルの変更の記録（<c>SyncLocalTracking.Ensure</c>）を張った DB の <c>BEGIN IMMEDIATE</c> の中で
    /// 確かめる：<c>ListKeysAsync</c> が入れた全部のキーをキーのプロパティの型で返し、キーの列から読んだ生の値と行の状態の表の
    /// <c>"key"</c>（挿入の記録と、<c>DeleteAsync</c> の後の削除の記録）を <c>ConvertKey</c> で変えたキーが、その型で、入れたキーと等しく、
    /// 記述子の <c>FormatKey</c> のテキストが <c>FindAsync</c> で読んだ行から <c>ReadKey</c> → <c>FormatKey</c> したテキストと同じ
    /// </summary>
    /// <param name="assembly">読み込んだ生成物</param>
    /// <param name="store">ローカルの口</param>
    /// <param name="entityType">表のエンティティの型</param>
    /// <param name="table">表の名前（引用していない・記述子の <c>TableName</c>）</param>
    /// <param name="keyColumn">キーの列の名前（引用していない）</param>
    /// <param name="seedSql">行（と親の行）を入れる文</param>
    /// <param name="keys">入れた行のキー（キーのプロパティの型。最後のキーの行を消す）</param>
    private static IEnumerable<string> QueryText_LocalRowStoreKeys(
        Assembly assembly,
        object store,
        Type entityType,
        string table,
        string keyColumn,
        string seedSql,
        object[] keys
    )
    {
        var problems = new List<string>();
        var ct = CancellationToken.None;
        var keyType = QueryText_ColumnProperty(entityType, keyColumn).PropertyType;
        var all = QueryText_SyncDescriptors(assembly).Select(item => item.Descriptor).ToArray();
        var descriptor = all.Single(item => (string)ProbeKit.Get(item, "TableName")! == table);
        var deletedKey = keys[^1];

        string Format(object key) =>
            (string)((Delegate)ProbeKit.Get(descriptor, "FormatKey")!).DynamicInvoke(key)!;

        string FormatEntity(object entity) =>
            Format(((Delegate)ProbeKit.Get(descriptor, "ReadKey")!).DynamicInvoke(entity)!);

        string Show(IEnumerable<object> values) =>
            string.Join(
                ", ",
                values
                    .Select(value => $"{value}（{value.GetType().Name}）")
                    .Order(StringComparer.Ordinal)
            );

        using var connection = (System.Data.Common.DbConnection)
            ProbeKit.Call(store, "CreateDedicatedConnection")!;
        connection.Open();
        ProbeKit.CallStatic(
            ProbeKit.Type(assembly, "SyncLocalTracking"),
            "Ensure",
            connection,
            QueryText_DescriptorList(assembly, all)
        );
        QueryText_Run(connection, seedSql);

        List<object> ReadValues(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;

            if (sql.Contains("@table", StringComparison.Ordinal))
            {
                var tableParameter = command.CreateParameter();
                tableParameter.ParameterName = "@table";
                tableParameter.Value = table;
                command.Parameters.Add(tableParameter);
            }

            using var reader = command.ExecuteReader();
            var values = new List<object>();

            while (reader.Read())
            {
                values.Add(reader.GetValue(0));
            }

            return values;
        }

        // 生の値を ConvertKey で変え、型・入れたキーとの一致・FindAsync で引けること・キーのテキストを確かめる
        void CheckConverted(string source, IReadOnlyList<object> rawKeys, bool rowExists)
        {
            foreach (var rawKey in rawKeys)
            {
                var converted = QueryText_CallStore(store, "ConvertKey", entityType, rawKey)!;

                if (converted.GetType() != keyType)
                {
                    problems.Add(
                        $"{source} の生の値 {rawKey}（{rawKey.GetType().Name}）の ConvertKey が {converted.GetType().Name}（期待 {keyType.Name}）"
                    );
                    continue;
                }

                if (!keys.Contains(converted))
                {
                    problems.Add(
                        $"{source} の生の値 {rawKey}（{rawKey.GetType().Name}）の ConvertKey が {converted}（入れたキー [{Show(keys)}] に無い）"
                    );
                    continue;
                }

                var expectedText = Format(keys.First(key => key.Equals(converted)));

                if (Format(converted) != expectedText)
                {
                    problems.Add(
                        $"{source} の生の値 {rawKey} を変えたキーのテキストが {Format(converted)}（期待 {expectedText}）"
                    );
                }

                var found = QueryText_CallStore(
                    store,
                    "FindAsync",
                    entityType,
                    connection,
                    converted,
                    ct
                );

                if (!rowExists)
                {
                    if (found is not null)
                    {
                        problems.Add(
                            $"{source} の消した行のキー {converted} で FindAsync が行を読んだ"
                        );
                    }

                    continue;
                }

                if (found is null)
                {
                    problems.Add(
                        $"{source} の生の値 {rawKey} を変えたキー {converted} で FindAsync が行を読まない"
                    );
                }
                else if (FormatEntity(found) != Format(converted))
                {
                    problems.Add(
                        $"{source} の生の値 {rawKey} のキーのテキスト {Format(converted)} が、読んだ行の ReadKey → FormatKey（{FormatEntity(found)}）と違う"
                    );
                }
            }
        }

        QueryText_Run(connection, "BEGIN IMMEDIATE");

        var listed = (
            (IEnumerable)QueryText_CallStore(store, "ListKeysAsync", entityType, connection, ct)!
        )
            .Cast<object>()
            .ToList();

        if (
            listed.Count != keys.Length
            || listed.Any(key => key.GetType() != keyType || !keys.Contains(key))
        )
        {
            problems.Add($"ListKeysAsync が [{Show(listed)}]（期待 [{Show(keys)}]）");
        }

        var rawColumnKeys = ReadValues(
            $"SELECT {QueryText_QuoteSqlite(keyColumn)} FROM {QueryText_QuoteSqlite(table)}"
        );

        if (rawColumnKeys.Count != keys.Length)
        {
            problems.Add($"キーの列から {rawColumnKeys.Count} 行を読んだ（期待 {keys.Length}）");
        }

        CheckConverted("キーの列", rawColumnKeys, rowExists: true);

        const string recordedSql =
            "SELECT \"key\" FROM quicker_sync_row WHERE table_name = @table AND deleted = ";
        var recorded = ReadValues(recordedSql + "0");

        if (recorded.Count != keys.Length)
        {
            problems.Add(
                $"行の状態の表の挿入の記録が {recorded.Count} 行（期待 {keys.Length}＝トリガーが入れた行を記録する）"
            );
        }

        CheckConverted("行の状態の表の挿入の記録", recorded, rowExists: true);

        if (
            QueryText_CallStore(store, "DeleteAsync", entityType, connection, deletedKey, ct)
            is not true
        )
        {
            problems.Add($"DeleteAsync({deletedKey}) が true でない");
        }

        var deletions = ReadValues(recordedSql + "1");

        if (deletions.Count != 1)
        {
            problems.Add($"行の状態の表の削除の記録が {deletions.Count} 行（期待 1）");
        }

        CheckConverted("行の状態の表の削除の記録", deletions, rowExists: false);

        if (
            deletions.Count == 1
            && !QueryText_CallStore(store, "ConvertKey", entityType, deletions[0])!
                .Equals(deletedKey)
        )
        {
            problems.Add($"削除の記録のキーが消したキー {deletedKey} にならない");
        }

        // 生の値の型の誤り・DBNull は断る
        if (
            QueryText_StoreThrows(store, "ConvertKey", entityType, DBNull.Value)
            is not ArgumentException
        )
        {
            problems.Add("ConvertKey(DBNull) が ArgumentException で断らない");
        }

        QueryText_Run(connection, "ROLLBACK");
        return problems;
    }

    /// <summary>
    /// 生成物の <c>SqliteLocalRowStore</c> の除外 blob の読み書き（<c>WriteBinaryAsync</c>・<c>ReadBinaryLengthAsync</c>・
    /// <c>ReadBinaryAsync</c>）を、図の SQLite 方言の DDL を当てた DB で確かめる（<see cref="QueryText_LocalRowStoreBinary"/>）
    /// </summary>
    /// <param name="name">検査の名前</param>
    /// <param name="sqliteDiagram">DDL を作る SQLite 方言の図</param>
    /// <param name="table">表の名前（引用していない・記述子の <c>TableName</c>）</param>
    /// <param name="keyColumn">キーの列の名前（引用していない）</param>
    /// <param name="seedSql">行（と親の行）を入れる文</param>
    /// <param name="key">書く行のキーを、キーのプロパティの型から作る</param>
    /// <param name="sqlKey">書く行のキーの SQL のリテラル</param>
    /// <param name="missingKey">無い行のキーを、キーのプロパティの型から作る</param>
    /// <param name="notNull">除外 blob の列が NOT NULL か</param>
    private static ExecCheck QueryText_SyncLocalRowStoreBinaryOnSqlite(
        string name,
        Func<ErDiagram> sqliteDiagram,
        string table,
        string keyColumn,
        string seedSql,
        Func<Type, object> key,
        string sqlKey,
        Func<Type, object> missingKey,
        bool notNull
    ) =>
        new(
            name,
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    sqliteDiagram(),
                    (store, _, readConnectionString) =>
                    {
                        var entityType = QueryText_EntityOfTable(assembly, table);
                        var keyType = QueryText_ColumnProperty(entityType, keyColumn).PropertyType;

                        return QueryText_LocalRowStoreBinary(
                            assembly,
                            store,
                            readConnectionString,
                            entityType,
                            table,
                            keyColumn,
                            seedSql,
                            key(keyType),
                            sqlKey,
                            missingKey(keyType),
                            notNull
                        );
                    }
                )
        );

    /// <summary>
    /// ローカルの口の除外 blob の読み書きを、ローカルの変更の記録を張った DB の <c>BEGIN IMMEDIATE</c> の中で確かめる：数 KB と
    /// コピーのバッファをまたぐ大きさ（200 KB）と、シークできない Stream に長さを添えた書き込みが内容どおりに読み戻せ、長さと内容の
    /// 長さが食い違う書き込み（シークできる Stream の別の長さ・シークできない Stream の不足と超過）はリポジトリのアクセサと同じ
    /// <see cref="ArgumentException"/> で断って列を変えず、無い行は false／null で何も書かず、除外 blob でないプロパティの名前は
    /// <see cref="ArgumentException"/> で断り、<c>source: null</c> は NULL 許容の列を NULL にして NOT NULL の列では DB の制約の
    /// 違反になる。適用中の印を立てた書き込みは行の状態の表を変えず（印を下ろした書き込みは変える＝対照）、ROLLBACK の後は元の
    /// 内容のまま、コミットした書き込みは別の接続から読める
    /// </summary>
    /// <param name="assembly">読み込んだ生成物</param>
    /// <param name="store">ローカルの口</param>
    /// <param name="readConnectionString">確かめに使うプールしない接続文字列</param>
    /// <param name="entityType">表のエンティティの型</param>
    /// <param name="table">表の名前（引用していない・記述子の <c>TableName</c>）</param>
    /// <param name="keyColumn">キーの列の名前（引用していない）</param>
    /// <param name="seedSql">行（と親の行）を入れる文</param>
    /// <param name="key">書く行のキー（キーのプロパティの型）</param>
    /// <param name="sqlKey">書く行のキーの SQL のリテラル</param>
    /// <param name="missingKey">無い行のキー（キーのプロパティの型）</param>
    /// <param name="notNull">除外 blob の列が NOT NULL か</param>
    private static IEnumerable<string> QueryText_LocalRowStoreBinary(
        Assembly assembly,
        object store,
        string readConnectionString,
        Type entityType,
        string table,
        string keyColumn,
        string seedSql,
        object key,
        string sqlKey,
        object missingKey,
        bool notNull
    )
    {
        var problems = new List<string>();
        var ct = CancellationToken.None;
        var all = QueryText_SyncDescriptors(assembly).Select(item => item.Descriptor).ToArray();
        var descriptor = all.Single(item => (string)ProbeKit.Get(item, "TableName")! == table);
        var property = QueryText_Strings(descriptor, "UnboundedBinaryColumnNames").Single();
        var column = QueryText_Strings(descriptor, "LocalUnboundedBinaryColumnNames").Single();
        var plainProperty = QueryText_ColumnProperty(entityType, keyColumn).Name;

        static byte[] Content(int length, int seed) =>
            Enumerable.Range(0, length).Select(i => (byte)((i * 31 + seed) % 251)).ToArray();

        object? Call(string method, params object?[] arguments) =>
            QueryText_CallStore(store, method, entityType, arguments);

        Exception? Throws(string method, params object?[] arguments) =>
            QueryText_StoreThrows(store, method, entityType, arguments);

        string? StoredHex(System.Data.Common.DbConnection on)
        {
            using var command = on.CreateCommand();
            command.CommandText =
                $"SELECT hex({QueryText_QuoteSqlite(column)}) FROM {QueryText_QuoteSqlite(table)} "
                + $"WHERE {QueryText_QuoteSqlite(keyColumn)} = {sqlKey}";
            return command.ExecuteScalar() as string;
        }

        string RowStates(System.Data.Common.DbConnection on)
        {
            using var command = on.CreateCommand();
            command.CommandText =
                "SELECT table_name, \"key\", dirty, deleted, blob_columns, change_seq FROM quicker_sync_row "
                + "ORDER BY table_name, \"key\"";
            using var reader = command.ExecuteReader();
            var rows = new List<string>();

            while (reader.Read())
            {
                rows.Add(
                    $"{reader.GetValue(0)}|{reader.GetValue(1)}|{reader.GetValue(2)}|{reader.GetValue(3)}|{reader.GetValue(4)}|{reader.GetValue(5)}"
                );
            }

            return string.Join("; ", rows);
        }

        using var connection = (System.Data.Common.DbConnection)
            ProbeKit.Call(store, "CreateDedicatedConnection")!;
        connection.Open();

        // 読めたら内容、false なら null（false なのに何かを書いたら空の配列）
        byte[]? ReadBack(object rowKey)
        {
            using var copy = new System.IO.MemoryStream();

            if (Call("ReadBinaryAsync", connection, rowKey, property, copy, ct) is true)
            {
                return copy.ToArray();
            }

            return copy.Length == 0 ? null : Array.Empty<byte>();
        }

        ProbeKit.CallStatic(
            ProbeKit.Type(assembly, "SyncLocalTracking"),
            "Ensure",
            connection,
            QueryText_DescriptorList(assembly, all)
        );
        QueryText_Run(connection, seedSql);

        var seededHex = StoredHex(connection);
        var statesBefore = RowStates(connection);

        QueryText_Run(connection, "BEGIN IMMEDIATE");
        QueryText_Run(connection, "UPDATE quicker_sync_state SET applying = 1");

        // シークできる Stream（長さを添えない）：数 KB とコピーのバッファをまたぐ大きさ
        foreach (var length in new[] { 3000, 200 * 1024 })
        {
            var content = Content(length, length % 7);

            if (
                Call(
                    "WriteBinaryAsync",
                    connection,
                    key,
                    property,
                    new System.IO.MemoryStream(content),
                    null,
                    ct
                )
                is not true
            )
            {
                problems.Add($"{length} バイトの WriteBinaryAsync が true でない");
            }

            if (Call("ReadBinaryLengthAsync", connection, key, property, ct) is not long stored)
            {
                problems.Add($"{length} バイトを書いた後の ReadBinaryLengthAsync が長さを返さない");
            }
            else if (stored != length)
            {
                problems.Add($"{length} バイトを書いた後の ReadBinaryLengthAsync が {stored}");
            }

            if (ReadBack(key) is not { } read || !read.SequenceEqual(content))
            {
                problems.Add(
                    $"{length} バイトを書いた後の ReadBinaryAsync の内容が書いた内容と違う"
                );
            }
        }

        // シークできない Stream に長さを添える
        var forward = Content(5000, 3);

        if (
            Call(
                "WriteBinaryAsync",
                connection,
                key,
                property,
                new QueryTextForwardOnlyStream(forward),
                (long?)forward.Length,
                ct
            )
                is not true
            || ReadBack(key) is not { } forwardRead
            || !forwardRead.SequenceEqual(forward)
        )
        {
            problems.Add(
                "シークできない Stream に長さを添えた WriteBinaryAsync が内容どおりに書かない"
            );
        }

        // 長さと内容の長さの食い違い：リポジトリのアクセサと同じ ArgumentException で断り、列を変えない
        var lastHex = StoredHex(connection);
        var mismatches = new (string Label, Func<System.IO.Stream> Source, long Length)[]
        {
            (
                "シークできる Stream と別の長さ",
                () => new System.IO.MemoryStream(Content(100, 1)),
                101
            ),
            (
                "シークできない Stream の不足",
                () => new QueryTextForwardOnlyStream(Content(100, 1)),
                101
            ),
            (
                "シークできない Stream の超過",
                () => new QueryTextForwardOnlyStream(Content(100, 1)),
                99
            ),
        };

        foreach (var (label, source, length) in mismatches)
        {
            if (
                Throws("WriteBinaryAsync", connection, key, property, source(), (long?)length, ct)
                is not ArgumentException
            )
            {
                problems.Add($"{label} の WriteBinaryAsync が ArgumentException で断らない");
            }

            if (StoredHex(connection) != lastHex)
            {
                problems.Add($"{label} の WriteBinaryAsync が断った後に列が変わった");
            }
        }

        // 無い行は false／null で、何も書かない
        if (
            Call(
                "WriteBinaryAsync",
                connection,
                missingKey,
                property,
                new System.IO.MemoryStream(Content(10, 1)),
                null,
                ct
            )
            is not false
        )
        {
            problems.Add($"無いキー {missingKey} の WriteBinaryAsync が false でない");
        }

        if (Call("ReadBinaryLengthAsync", connection, missingKey, property, ct) is not null)
        {
            problems.Add($"無いキー {missingKey} の ReadBinaryLengthAsync が null でない");
        }

        if (ReadBack(missingKey) is not null)
        {
            problems.Add(
                $"無いキー {missingKey} の ReadBinaryAsync が false でないか、何かを書いた"
            );
        }

        // 除外 blob でないプロパティの名前は断る
        if (
            Throws("ReadBinaryLengthAsync", connection, key, plainProperty, ct)
            is not ArgumentException
        )
        {
            problems.Add(
                $"除外 blob でないプロパティ {plainProperty} の ReadBinaryLengthAsync が ArgumentException で断らない"
            );
        }

        // 適用中の印を立てたトランザクションの書き込みは、行の状態の表を変えない
        if (RowStates(connection) != statesBefore)
        {
            problems.Add(
                $"適用中の印を立てた書き込みが行の状態の表を変えた（前 [{statesBefore}]・後 [{RowStates(connection)}]）"
            );
        }

        // source: null
        if (notNull)
        {
            if (
                Throws("WriteBinaryAsync", connection, key, property, null, null, ct)
                is not System.Data.Common.DbException
            )
            {
                problems.Add(
                    "NOT NULL の列への WriteBinaryAsync(source: null) が DB の制約の違反にならない"
                );
            }

            if (StoredHex(connection) != lastHex)
            {
                problems.Add(
                    "NOT NULL の列への WriteBinaryAsync(source: null) が断った後に列が変わった"
                );
            }
        }
        else
        {
            if (
                Call("WriteBinaryAsync", connection, key, property, null, null, ct) is not true
                || Call("ReadBinaryLengthAsync", connection, key, property, ct) is not null
                || ReadBack(key) is not null
            )
            {
                problems.Add("WriteBinaryAsync(source: null) が列を NULL にしない");
            }
        }

        // 印を下ろした書き込みは記録される（上の「変えない」が空振りでないことの対照）
        QueryText_Run(connection, "UPDATE quicker_sync_state SET applying = 0");
        Call(
            "WriteBinaryAsync",
            connection,
            key,
            property,
            new System.IO.MemoryStream(Content(10, 2)),
            null,
            ct
        );

        if (RowStates(connection) == statesBefore)
        {
            problems.Add("適用中の印を下ろした書き込みが行の状態の表を変えない（対照が働かない）");
        }

        QueryText_Run(connection, "ROLLBACK");

        if (StoredHex(connection) != seededHex || RowStates(connection) != statesBefore)
        {
            problems.Add("ROLLBACK の後に、トランザクションの中で書いた内容か記録が残る");
        }

        // コミットした書き込みは別の接続から読める
        var committed = Content(4096, 5);
        QueryText_Run(connection, "BEGIN IMMEDIATE");
        Call(
            "WriteBinaryAsync",
            connection,
            key,
            property,
            new System.IO.MemoryStream(committed),
            (long?)committed.Length,
            ct
        );
        QueryText_Run(connection, "COMMIT");

        using var reader = new Microsoft.Data.Sqlite.SqliteConnection(readConnectionString);
        reader.Open();

        if (StoredHex(reader) != Convert.ToHexString(committed))
        {
            problems.Add("コミットした WriteBinaryAsync の内容を別の接続から読めない");
        }

        return problems;
    }

    /// <summary>
    /// 除外 blob の列を持たない同期の構成（<c>ExcludeUnboundedBinaryColumns</c> を切った同期の図）の生成物の <c>SqliteLocalRowStore</c>：
    /// blob の 3 つはどのプロパティの名前も <see cref="ArgumentException"/> で断り、キーの 2 つは除外のある構成と同じに通る
    /// </summary>
    private static ExecCheck QueryText_SyncLocalRowStoreWithoutExcludedColumnsOnSqlite() =>
        new(
            "local-row-store-without-excluded-columns-on-sqlite",
            assembly =>
                QueryText_WithLocalRowStore(
                    assembly,
                    SyncFixtureDefinition.BuildSqliteMirror(),
                    (store, _, _) =>
                    {
                        var orderType = QueryText_EntityOfTable(assembly, "sync_orders");
                        var problems = QueryText_LocalRowStoreKeys(
                                assembly,
                                store,
                                orderType,
                                "sync_orders",
                                "order_id",
                                "INSERT INTO sync_orders (order_id, customer_name, attachment, row_ver, summary) "
                                    + "VALUES (1, 'one', x'0101', x'01', 's1'), (2, 'two', x'0202', x'02', 's2');",
                                [1, 2]
                            )
                            .ToList();
                        var property = QueryText_ColumnProperty(orderType, "attachment").Name;
                        using var connection = (System.Data.Common.DbConnection)
                            ProbeKit.Call(store, "CreateDedicatedConnection")!;
                        connection.Open();
                        var ct = CancellationToken.None;
                        var calls = new (string Method, object?[] Arguments)[]
                        {
                            ("ReadBinaryLengthAsync", [connection, 1, property, ct]),
                            (
                                "ReadBinaryAsync",
                                [connection, 1, property, new System.IO.MemoryStream(), ct]
                            ),
                            (
                                "WriteBinaryAsync",
                                [connection, 1, property, new System.IO.MemoryStream([1]), null, ct]
                            ),
                        };

                        foreach (var (method, arguments) in calls)
                        {
                            if (
                                QueryText_StoreThrows(store, method, orderType, arguments)
                                is not ArgumentException
                            )
                            {
                                problems.Add(
                                    $"除外 blob の列の無い構成の {method}({property}) が ArgumentException で断らない"
                                );
                            }
                        }

                        return problems;
                    }
                )
        );

    /// <summary>シークできない読み取り専用の Stream（ローカルの口の blob の書き込みの長さの規則を確かめる）</summary>
    /// <param name="content">読ませる内容</param>
    private sealed class QueryTextForwardOnlyStream(byte[] content) : System.IO.Stream
    {
        /// <summary>内容を読ませる元</summary>
        private readonly System.IO.MemoryStream _inner = new(content);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            _inner.Read(buffer, offset, count);

        public override long Seek(long offset, System.IO.SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    /// <summary>同期の記述子のうち、<paramref name="property"/>（<c>SyncNote</c> など）が版を持たない・持つの宣言を読む</summary>
    private static ExecCheck QueryText_SyncVersionShapes() =>
        new(
            "mixed-diagram-descriptor-version-shapes",
            assembly =>
            {
                var note = QueryText_SyncDescriptor(assembly, "SyncNote");
                var order = QueryText_SyncDescriptor(assembly, "SyncOrder");
                var problems = new List<string>();

                // 記述子の ReadRowVersion に、RowVer 列を持つ行（無ければ何も持たない行）を渡して返る版を見る
                byte[]? ReadRowVersion(Assembly loaded, object descriptor, string entityType)
                {
                    var entity = ProbeKit.Create(ProbeKit.Type(loaded, entityType));

                    if (entity.GetType().GetProperty("RowVer") is { } rowVer)
                    {
                        rowVer.SetValue(entity, new byte[] { 7, 8 });
                    }

                    return (byte[]?)
                        ((Delegate)ProbeKit.Get(descriptor, "ReadRowVersion")!).DynamicInvoke(
                            entity
                        );
                }

                Text_Expect(
                    problems,
                    ProbeKit.Get(note, "IsVersionless") is true,
                    "SyncNote の IsVersionless が true でない"
                );
                Text_Expect(
                    problems,
                    ProbeKit.Get(note, "ServerChangesSql") is "",
                    "版なしの SyncNote に ServerChangesSql がある"
                );
                Text_Expect(
                    problems,
                    ReadRowVersion(assembly, note, "SyncNoteEntity") is null,
                    "版なしの SyncNote の ReadRowVersion が版を返す"
                );
                Text_Expect(
                    problems,
                    ProbeKit.Get(order, "IsVersionless") is false,
                    "SyncOrder の IsVersionless が false でない"
                );
                Text_Expect(
                    problems,
                    ProbeKit.Get(order, "ServerChangesSql") is string { Length: > 0 },
                    "版ありの SyncOrder に ServerChangesSql が無い"
                );
                Text_Expect(
                    problems,
                    ReadRowVersion(assembly, order, "SyncOrderEntity") is [7, 8],
                    "版ありの SyncOrder の ReadRowVersion が行の RowVer を返さない"
                );
                Text_Expect(
                    problems,
                    ProbeKit.Get(order, "ServerPageFirstSql") is "",
                    "版ありの SyncOrder に ServerPageFirstSql がある"
                );
                return problems;
            }
        );

    private static IEnumerable<ScenarioRow<CodegenCase>> QueryTextSyncRows()
    {
        const string endpoints = "GeneratedRemoteEndpoints";
        const string extensions = "GeneratedSyncServiceCollectionExtensions";

        return
        [
            QueryTextRow(
                "code-sync-remote-services-emit-endpoints-and-http-sources",
                SyncClass,
                "SyncSupportWithRemoteServices_EmitsEndpointsAndHttpSources（サーバーの同期エンドポイントと HTTP 差分ソースの登録。経路の文字列の組み立ては元に残す）",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    // 同期対象テーブルごとに 1 行ずつ（漏れたテーブルは黙って同期不能になる）
                    CallArguments(
                        endpoints,
                        "MapGeneratedRemoteEndpoints",
                        "MapSyncEndpoints<SyncOrderEntity, int>",
                        ["group", "\"SyncOrder\""]
                    ),
                    CallArguments(
                        endpoints,
                        "MapGeneratedRemoteEndpoints",
                        "MapSyncEndpoints<SyncOrderLineEntity, int>",
                        ["group", "\"SyncOrderLine\""]
                    ),
                    // 経路はクライアントと共有の定数から組み立てる
                    ReferencesSymbol(endpoints, "MapSyncEndpoints", "RemoteSyncOperations.Ceiling"),
                    ReferencesSymbol(endpoints, "MapSyncEndpoints", "RemoteSyncOperations.Changes"),
                    ReferencesSymbol(endpoints, "MapSyncEndpoints", "RemoteSyncOperations.Keys"),
                    // エンドポイントは差分ソースの薄い remoting（実装の二重化をしない）
                    Calls(endpoints, "MapSyncEndpoints", "SyncSource<TEntity, TKey>"),
                    Calls(
                        endpoints,
                        "SyncSource",
                        "GetRequiredService<ISyncServerSource<TEntity, TKey>>",
                        count: 1
                    ),
                    Type(
                        "HttpSyncServerSource<TEntity, TKey>",
                        kind: "class",
                        modifiers: "public sealed"
                    ),
                    Calls(
                        extensions,
                        "AddGeneratedHttpSyncSources",
                        "AddHttpSource<SyncOrderEntity, int>",
                        count: 1
                    ),
                    Calls(
                        extensions,
                        "AddGeneratedHttpSyncSources",
                        "AddHttpSource<SyncOrderLineEntity, int>",
                        count: 1
                    ),
                    Member(
                        extensions,
                        "AddGeneratedHttpSyncSources",
                        "IServiceCollection AddGeneratedHttpSyncSources(this IServiceCollection services, string baseAddress)",
                        modifiers: "public static"
                    ),
                    Member(
                        extensions,
                        "AddGeneratedHttpSyncSources",
                        "IServiceCollection AddGeneratedHttpSyncSources(this IServiceCollection services, Func<IServiceProvider, HttpClient> httpClientFactory)",
                        modifiers: "public static"
                    ),
                    // 転送経路の選択は DI 1 行の差でしかない（直結の登録も併存する）
                    Member(
                        extensions,
                        "AddGeneratedDirectSyncSources",
                        "IServiceCollection AddGeneratedDirectSyncSources(this IServiceCollection services, object? serverServiceKey)",
                        modifiers: "public static"
                    ),
                    Member(
                        extensions,
                        "AddGeneratedSyncEngine",
                        "IServiceCollection AddGeneratedSyncEngine(this IServiceCollection services, object? localServiceKey, IReadOnlyCollection<Type>? excludeFromSync = null)",
                        modifiers: "public static"
                    ),
                ]
            ),
            QueryTextRow(
                "code-sync-endpoints-check-source-registration-at-mapping-time",
                SyncClass,
                "SyncEndpoints_CheckSourceRegistrationAtMappingTime（マップ時の検査の宣言と、全テーブルぶんの差分ソースの表。例外の文言は元に残す）",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    // マップ側は 1 行（エンドポイントを張る前に検査する）
                    CallOrder(
                        endpoints,
                        "MapGeneratedRemoteEndpoints",
                        [
                            "RequireSyncSources",
                            "MapSyncEndpoints<SyncOrderEntity, int>",
                            "MapSyncEndpoints<SyncMarkerEntity, int>",
                            "MapSyncEndpoints<SyncOrderLineEntity, int>",
                        ]
                    ),
                    CallArguments(
                        endpoints,
                        "MapGeneratedRemoteEndpoints",
                        "RequireSyncSources",
                        ["ServiceProvider"]
                    ),
                    // 検査は「登録の有無だけを問う面」で行う＝実体を作らずスコープにも触れない。表を 1 周するだけ
                    Calls(
                        endpoints,
                        "RequireSyncSources",
                        "GetService<IServiceProviderIsService>",
                        count: 1
                    ),
                    Calls(
                        endpoints,
                        "RequireSyncSources",
                        "IServiceProviderIsService.IsService",
                        count: 1
                    ),
                    ReferencesSymbol(
                        endpoints,
                        "RequireSyncSources",
                        $"{endpoints}.SyncSourceServices"
                    ),
                ],
                exec:
                [
                    // 同期対象テーブルごとに 1 行（漏れたテーブルは検査から静かに抜ける）。報告名は型から導かず書き下ろす（Int32 ではなく int）
                    QueryText_SyncSourceServices(
                        "SyncOrderEntity,Int32:ISyncServerSource<SyncOrderEntity, int>",
                        "SyncMarkerEntity,Int32:ISyncServerSource<SyncMarkerEntity, int>",
                        "SyncOrderLineEntity,Int32:ISyncServerSource<SyncOrderLineEntity, int>",
                        "SyncNoteEntity,Int32:ISyncServerSource<SyncNoteEntity, int>"
                    ),
                ]
            ),
            new(
                "exec-sync-quoted-names-local-tracking-records-on-sqlite",
                null,
                "表名・キーの列名・除外 blob の列名に \" と ' と空白を含む図でも、生成した SyncLocalTracking.Ensure が実際の SQLite で通り、"
                    + "トリガーの名前と sqlite_master の tbl_name が生の名前と一致し、行の挿入と除外 blob の更新が quicker_sync_row に残る。"
                    + "生成した SyncLocalTracking.WriteUntrackedAsync が渡した接続で書いた行は残らず、終わった後の挿入は残り、適用中の印は 0",
                new CodegenCase(
                    () => QueryText_SyncQuotedNamesDiagram(SyncFixtureDefinition.Build()),
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryText_SyncQuotedNamesTrackingOnSqlite()]
                )
            ),
            new(
                "exec-sync-flagged-table-triggers-and-state-rows-dropped-on-open",
                null,
                "同期の対象にしない印の表を持つ図（SyncFixture の sync_drafts・sync_settings）の生成物で、前の生成が印の表に残した"
                    + "接頭辞のトリガーと行の状態（quicker_sync_row・quicker_sync_table。大文字小文字だけ違う表名を含む）を、"
                    + "生成した開くたびの確認（SyncLocalTrackingGuard.Check に登録の DiagramExcludedTableNames を渡す）が "
                    + "1 回の修復で落とす。印の表の行・接頭辞の無いトリガーと、同期する表のトリガー・行の状態は残る",
                new CodegenCase(
                    SyncFixtureDefinition.Build,
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryText_SyncFlaggedLeftoversDroppedOnOpen()]
                )
            ),
            new(
                "exec-sync-flagged-names-in-definition-hash-repair-leftover-rows",
                null,
                "印の表の名前は確認の定義のハッシュに入る：印の表の名前を渡さない確認が覚えた DB に、印の表の行の状態だけが"
                    + "残っても（スキーマの版は動かない）、名前を渡す確認は覚えた組を使わずに確かめ直し、行の状態だけで"
                    + "そろっていないと判定して落とす。名前を渡さない確認は同じ DB を覚えた組のまま通す",
                new CodegenCase(
                    SyncFixtureDefinition.Build,
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryText_SyncFlaggedNamesInDefinitionHash()]
                )
            ),
            new(
                "exec-sync-flagged-types-refused-in-exclusions",
                null,
                "生成した登録の excludeFromSync の検証は、図で印を付けた表の型（SyncDraftEntity・SyncSettingEntity）を、"
                    + "同期する型でない型と別の文で名指しして断る（印の型だけを名指しし、同期する型は名指ししない）。"
                    + "同期する型だけの除外は通り、同期する型でない型は従来の文で断る",
                new CodegenCase(
                    SyncFixtureDefinition.Build,
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryText_SyncFlaggedTypesRefusedInExclusions()]
                )
            ),
            new(
                "exec-sync-local-row-store-on-sqlite",
                null,
                "生成した SqliteLocalRowStore（ILocalRowStore）を実際の SQLite のファイル DB で動かす：CreateDedicatedConnection はプールしない"
                    + "接続を開かずに返し（閉じた直後に DB のファイルを移動できる）、接続ファクトリの StateChange の処理が働く（busy_timeout が "
                    + "Default Timeout の値・外部キーの検査が入）。呼び出し側の BEGIN IMMEDIATE の中で int のキーの FindAsync・ExistsAsync・"
                    + "InsertAsync・UpdateAsync・DeleteAsync が通り、UpdateAsync は除外 blob の列に触らず、除外 blob に値を持つエンティティの更新は "
                    + "InvalidOperationException で断る。IsUniqueViolation は主キーの重なりと一意制約の違反で true・NOT NULL の違反で false で、"
                    + "SAVEPOINT → 違反 → ROLLBACK TO の後も外のトランザクションを続けてコミットできる。int のキーの ListKeysAsync・"
                    + "ConvertKey（キーの列と行の状態の表の生の値から）と、NULL 許容の除外 blob の WriteBinaryAsync・ReadBinaryLengthAsync・"
                    + "ReadBinaryAsync（QueryText_LocalRowStoreKeys・QueryText_LocalRowStoreBinary の確かめ）が呼び出し側の BEGIN IMMEDIATE の中で通る",
                new CodegenCase(
                    SyncFixtureDefinition.Build,
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec:
                    [
                        QueryText_SyncLocalRowStoreOnSqlite(
                            SyncFixtureDefinition.BuildSqliteMirror,
                            "sync_orders",
                            "order_id",
                            "attachment"
                        ),
                        .. QueryText_SyncOrdersKeysAndBinaryOnSqlite(
                            SyncFixtureDefinition.BuildSqliteMirror,
                            "sync_orders",
                            "order_id",
                            "attachment"
                        ),
                    ]
                )
            ),
            new(
                "exec-sync-quoted-names-local-row-store-on-sqlite",
                null,
                "表名・キーの列名・除外 blob の列名に \" と ' と空白を含む図でも、生成した SqliteLocalRowStore の行の操作・接続・一意な値の"
                    + "判定と、キーの読み方・除外 blob の読み書きが、引用の要らない図と同じに通る（exec-sync-local-row-store-on-sqlite と同じ確かめ）",
                new CodegenCase(
                    () => QueryText_SyncQuotedNamesDiagram(SyncFixtureDefinition.Build()),
                    SyncFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec:
                    [
                        QueryText_SyncLocalRowStoreOnSqlite(
                            () =>
                                QueryText_SyncQuotedNamesDiagram(
                                    SyncFixtureDefinition.BuildSqliteMirror()
                                ),
                            QueryText_QuotedOrdersTable,
                            QueryText_QuotedOrderKey,
                            QueryText_QuotedAttachment
                        ),
                        .. QueryText_SyncOrdersKeysAndBinaryOnSqlite(
                            () =>
                                QueryText_SyncQuotedNamesDiagram(
                                    SyncFixtureDefinition.BuildSqliteMirror()
                                ),
                            QueryText_QuotedOrdersTable,
                            QueryText_QuotedOrderKey,
                            QueryText_QuotedAttachment
                        ),
                    ]
                )
            ),
            new(
                "exec-sync-local-row-store-without-excluded-columns-on-sqlite",
                null,
                "無制限バイナリ列の除外を切った同期の図（除外 blob の列が無い構成）でも、生成した SqliteLocalRowStore がコンパイルでき、"
                    + "ListKeysAsync・ConvertKey は除外のある構成と同じに通り、WriteBinaryAsync・ReadBinaryLengthAsync・ReadBinaryAsync は"
                    + "どのプロパティの名前も ArgumentException で断る",
                new CodegenCase(
                    SyncFixtureDefinition.Build,
                    SyncFixtureDefinition.Options with
                    {
                        ExcludeUnboundedBinaryColumns = false,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec: [QueryText_SyncLocalRowStoreWithoutExcludedColumnsOnSqlite()]
                )
            ),
            new(
                "exec-sync-local-row-store-value-object-key-on-sqlite",
                null,
                "値オブジェクトのキーの表（同期の値オブジェクトの図の syncvo_lines）でも、生成した SqliteLocalRowStore の FindAsync・"
                    + "ExistsAsync・InsertAsync・UpdateAsync・DeleteAsync が、呼び出し側の BEGIN IMMEDIATE の中で通る（キーは値オブジェクトで渡す）。"
                    + "ListKeysAsync・ConvertKey は値オブジェクトのキーを返し、値オブジェクトのキーの表（syncvo_orders）の NOT NULL の除外 blob の"
                    + "読み書きが通る",
                new CodegenCase(
                    QuickER.Tests.GeneratedSyncVoFixture.SyncVoFixtureDefinition.Build,
                    QuickER.Tests.GeneratedSyncVoFixture.SyncVoFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec:
                    [
                        QueryText_SyncLocalRowStoreValueObjectKeyOnSqlite(),
                        QueryText_SyncLocalRowStoreKeysOnSqlite(
                            "local-row-store-keys-value-object-on-sqlite",
                            QuickER
                                .Tests
                                .GeneratedSyncVoFixture
                                .SyncVoFixtureDefinition
                                .BuildSqliteMirror,
                            "SyncvoLineEntity",
                            "syncvo_lines",
                            "line_id",
                            "INSERT INTO syncvo_orders (order_id, title, row_ver, photo) VALUES (1, 'one', x'01', x'01'); "
                                + "INSERT INTO syncvo_lines (line_id, order_id, qty, row_ver) VALUES (1, 1, 5, x'01'), (2, 1, 6, x'02');",
                            keyType =>
                                [
                                    ProbeKit.CallStatic(keyType, "Create", 1)!,
                                    ProbeKit.CallStatic(keyType, "Create", 2)!,
                                ]
                        ),
                        QueryText_SyncLocalRowStoreBinaryOnSqlite(
                            "local-row-store-binary-value-object-key-not-null-on-sqlite",
                            QuickER
                                .Tests
                                .GeneratedSyncVoFixture
                                .SyncVoFixtureDefinition
                                .BuildSqliteMirror,
                            "syncvo_orders",
                            "order_id",
                            "INSERT INTO syncvo_orders (order_id, title, row_ver, photo) VALUES (1, 'one', x'01', x'01');",
                            keyType => ProbeKit.CallStatic(keyType, "Create", 1)!,
                            "1",
                            keyType => ProbeKit.CallStatic(keyType, "Create", 99)!,
                            notNull: true
                        ),
                    ]
                )
            ),
            new(
                "exec-sync-local-row-store-string-key-on-sqlite",
                null,
                "文字列のキーの表（同期のモデルの図の model_labels）でも、生成した SqliteLocalRowStore の FindAsync・ExistsAsync・InsertAsync・"
                    + "UpdateAsync・DeleteAsync が、呼び出し側の BEGIN IMMEDIATE の中で通る。ListKeysAsync・ConvertKey は文字列のキー（model_labels）"
                    + "と日時のキー（model_events）を返し、NOT NULL の除外 blob（model_items の payload）の読み書きが通る",
                new CodegenCase(
                    QuickER.Tests.GeneratedSyncModelFixture.SyncModelFixtureDefinition.Build,
                    QuickER.Tests.GeneratedSyncModelFixture.SyncModelFixtureDefinition.Options,
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Contains(),
                    Exec:
                    [
                        QueryText_SyncLocalRowStoreStringKeyOnSqlite(),
                        QueryText_SyncLocalRowStoreKeysOnSqlite(
                            "local-row-store-keys-string-on-sqlite",
                            QuickER
                                .Tests
                                .GeneratedSyncModelFixture
                                .SyncModelFixtureDefinition
                                .BuildSqliteMirror,
                            "ModelLabelEntity",
                            "model_labels",
                            "label_code",
                            "INSERT INTO model_folders (folder_id, name) VALUES (1, 'root'); "
                                + "INSERT INTO model_labels (label_code, folder_id, caption) VALUES ('L1', 1, 'one'), ('L2', 1, 'two');",
                            _ => ["L1", "L2"]
                        ),
                        QueryText_SyncLocalRowStoreKeysOnSqlite(
                            "local-row-store-keys-datetime-on-sqlite",
                            QuickER
                                .Tests
                                .GeneratedSyncModelFixture
                                .SyncModelFixtureDefinition
                                .BuildSqliteMirror,
                            null,
                            "model_events",
                            "event_at",
                            QueryText_ModelItemsSeedSql
                                + "INSERT INTO model_events (event_at, item_id, memo) VALUES "
                                + "('2026-01-02 03:04:05', 1, 'a'), ('2026-01-02 03:04:06.5', 1, 'b');",
                            _ =>
                                [
                                    new DateTime(2026, 1, 2, 3, 4, 5),
                                    new DateTime(2026, 1, 2, 3, 4, 6, 500),
                                ]
                        ),
                        QueryText_SyncLocalRowStoreBinaryOnSqlite(
                            "local-row-store-binary-not-null-on-sqlite",
                            QuickER
                                .Tests
                                .GeneratedSyncModelFixture
                                .SyncModelFixtureDefinition
                                .BuildSqliteMirror,
                            "model_items",
                            "item_id",
                            QueryText_ModelItemsSeedSql,
                            _ => 1,
                            "1",
                            _ => 99,
                            notNull: true
                        ),
                    ]
                )
            ),
            QueryTextRow(
                "code-sync-mixed-diagram-versionless-shapes",
                SyncClass,
                "MixedDiagram_EmitsVersionlessShapes（版なしテーブルの記述子・登録・ソースの形。サーバーのエンドポイントの選別は行 code-sync-versionless-endpoint-map-with-versionless-table〔同じ図〕が見る。SQL Server の SQL の断片は元に残す）",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    // ① 登録側は版の有無に依らず、版なしの表も版ありの表も同じ SyncTable<E, K> で作る（表ごとに 1 つ）
                    Creates(
                        extensions,
                        "AddGeneratedSyncEngine",
                        "SyncTable<SyncNoteEntity, int>",
                        ["GeneratedSyncTables.SyncNote", "?", "rows"]
                    ),
                    Creates(
                        extensions,
                        "AddGeneratedSyncEngine",
                        "SyncTable<SyncOrderEntity, int>",
                        ["GeneratedSyncTables.SyncOrder", "?", "rows"]
                    ),
                    // 同期する 4 表（版なしの sync_notes を含む）を、どれも SyncTable で作る
                    Creates(extensions, "AddGeneratedSyncEngine", "SyncTable", count: 4),
                    Creates(
                        extensions,
                        "AddDirectSource",
                        "VersionlessDirectSyncSource<TEntity, TKey>",
                        ["serverSqlExecutor", "serverRepository", "descriptor"]
                    ),
                    // ② 走査の形：版なし＝キー順ページングと null の ceiling
                    Member(
                        "VersionlessDirectSyncSource<TEntity, TKey>",
                        "GetFirstPageAsync",
                        modifiers: "public override async"
                    ),
                    Calls(
                        "VersionlessDirectSyncSource<TEntity, TKey>",
                        "GetChangeCeilingAsync",
                        "FromResult<byte[]?>",
                        count: 1
                    ),
                ],
                exec: [QueryText_SyncVersionShapes()]
            ),
            QueryTextRow(
                "code-sync-binary-columns-implemented-on-three-surfaces",
                SyncClass,
                "SyncBinaryColumns_AreImplementedOnAllThreeSurfaces（除外列のコピー面：記述子のアクセサ・直結・HTTP。HTTP の BinaryColumns の条件式は元に残す）",
                SyncFixtureDefinition.Build,
                SyncFixtureDefinition.Options,
                code:
                [
                    // 列ごとのアクセサは記述子が 1 度だけ運ぶ（具象契約を知るのはこのラムダだけ）
                    CallArguments(
                        "GeneratedSyncTables",
                        "SyncOrder",
                        "ISyncOrderRemoteRepository.ReadAttachmentAsync",
                        ["id", "destination", "cancellationToken"]
                    ),
                    CallArguments(
                        "GeneratedSyncTables",
                        "SyncOrder",
                        "ISyncOrderRemoteRepository.WriteAttachmentAsync",
                        ["id", "source", "length", "cancellationToken"]
                    ),
                    // 直結サーバー：同じ表をサーバーリポジトリ（＝Writer）の上で開く
                    Creates(
                        "DirectSyncSourceBase<TEntity, TKey>",
                        ".ctor",
                        "SyncRepositoryBinaryColumns<TEntity, TKey>",
                        ["descriptor", "writer"]
                    ),
                    // HTTP サーバー：既存のバイナリエンドポイント（基底のヘルパー）へ委譲
                    Calls(
                        "HttpSyncServerSource<TEntity, TKey>",
                        "ReadUnboundedBinaryAsync",
                        "DownloadUnboundedBinaryColumnAsync",
                        count: 1
                    ),
                ],
                exec:
                [
                    new ExecCheck(
                        "descriptor-names-the-excluded-column",
                        assembly =>
                        {
                            var names = QueryText_Strings(
                                QueryText_SyncDescriptor(assembly, "SyncOrder"),
                                "UnboundedBinaryColumnNames"
                            );

                            return names.SequenceEqual(["Attachment"])
                                ? []
                                :
                                [
                                    $"SyncOrder の UnboundedBinaryColumnNames が [{string.Join(", ", names)}]",
                                ];
                        }
                    ),
                ]
            ),
        ];
    }
}
