using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：基底のメンバーと同じ名前になる列・親参照・子の一覧・1 対 1 の子。どの名前でも警告 0 でコンパイルでき、生成コードは
/// 図の名前でなく基底の状態を読む
/// </summary>
/// <remarks>
/// <para>
/// 名前は名簿 <see cref="GeneratedFixedMemberNames.BaseMembers"/> の全部で、名簿が実際の基底と一致することは
/// <see cref="GeneratedFixedMemberDriftTests"/> が見る。生成が診断で断る名前（<see cref="BaseMember_RefusedColumns"/>）は入れない。
/// </para>
/// <para>
/// 埋め込みとパッケージ参照では見える基底のメンバーが違い（internal は別のアセンブリから見えない）、<c>new</c> の要る宣言も違う。
/// 余分な <c>new</c> は CS0109、足りない <c>new</c> は CS0108 の警告になるので、両方の形で同じ図をコンパイルする。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    /// <summary>基底のメンバーの名前の行</summary>
    private static IEnumerable<ScenarioRow<CodegenCase>> BaseMemberNameRows()
    {
        foreach (var output in new[] { "single", "layered" })
        {
            foreach (var package in new[] { false, true })
            {
                foreach (var valueObjects in new[] { false, true })
                {
                    yield return new ScenarioRow<CodegenCase>(
                        $"compile-base-member-names-{output}{(package ? "-package" : "")}{(valueObjects ? "-vo" : "")}",
                        null,
                        "基底のメンバーの名前: 基底のメンバーと同じ名前の列・親参照・子の一覧・1 対 1 の子を持つ図は、警告 0 でコンパイルでき、"
                            + $"EF Core のモデルにも列とナビゲーションが全部載る（出力 {output}・パッケージ参照 {package}・値オブジェクト {valueObjects}）",
                        new CodegenCase(
                            () => BaseMember_Diagram(valueObjects),
                            Service_TypeNameOptions(output) with
                            {
                                GenerateValueObjects = valueObjects,
                                UseRuntimePackages = package,
                            },
                            DialectNames.SqlServer,
                            BaseMember_Diagnostics(valueObjects),
                            FileRules: [CompileGenerated],
                            Compile: true,
                            // 探針が読み込めるのは 1 アセンブリの埋め込みの形だけ
                            Probes: package || output == "layered"
                                ? null
                                : [CodegenProbe.EfCoreModel],
                            ProbeFacts: package || output == "layered"
                                ? null
                                : new CodegenProbeFacts(
                                    ModelFacts: [EfCoreModelFact.EveryMemberMapped()]
                                ),
                            Code: BaseMember_NamesAppear(valueObjects)
                        )
                    );
                }
            }
        }

        foreach (var valueObjects in new[] { false, true })
        {
            yield return new ScenarioRow<CodegenCase>(
                $"exec-base-member-names-state-read-from-base{(valueObjects ? "-vo" : "")}",
                null,
                "基底のメンバーの名前: 列 is_added・is_removed を持つ表でも、Mapper は列の値でなく行の状態を読み、列 binding_conversion・"
                    + $"conversion を持つ EditModel の入力の変換と、列 property を持つ EditModel の変更の通知が働く（値オブジェクト {valueObjects}）",
                new CodegenCase(
                    BaseMember_StateDiagram,
                    new CodeGenerationOptions
                    {
                        RootNamespace = "Test.Ns",
                        GenerateValueObjects = valueObjects,
                    },
                    DialectNames.SqlServer,
                    DiagnosticExpectation.Exact(
                        valueObjects
                            ?
                            [
                                ExpectedDiagnostic.Info(
                                    nameof(Strings.CodeGen_Info_ValueObjectForeignKeyUnified)
                                ),
                            ]
                            : []
                    ),
                    Compile: true,
                    Exec:
                    [
                        BaseMember_LoadReadsRowState(valueObjects),
                        BaseMember_ApplyReadsRowState(),
                        BaseMember_InputConverts(),
                        BaseMember_NavigationNotifies(),
                    ]
                )
            );
        }
    }

    /// <summary>射影の結果型のフィールドが object のメンバーを隠す行</summary>
    private static IEnumerable<ScenarioRow<CodegenCase>> BaseMemberResultFieldRows()
    {
        yield return new ScenarioRow<CodegenCase>(
            "exec-base-member-names-result-fields",
            null,
            "基底のメンバーの名前: 結果型のフィールドが object のメンバーと同じ名前（ToString・Equals など）でも、簡易 DSL と生 SQL の射影が"
                + "どちらもフィールドへ値を入れ、JSON を往復しても同じ値になる",
            new CodegenCase(
                BaseMember_ResultFieldDiagram,
                QueryText_SqliteOptions(),
                DialectNames.Sqlite,
                DiagnosticExpectation.Contains(),
                Compile: true,
                Exec:
                [
                    new ExecCheck(
                        "result-fields-named-like-object-members",
                        assembly =>
                            ProbeKit.WithSqlite(
                                assembly,
                                BaseMember_ResultFieldDiagram(),
                                async (provider, _) =>
                                {
                                    await QueryText_InsertOrdersAsync(
                                        assembly,
                                        provider,
                                        QueryText_NewOrder(assembly, 3, "memo", 7, 1.5m)
                                    );

                                    return BaseMember_ResultFieldProblems(assembly, provider);
                                }
                            )
                    ),
                ]
            )
        );
    }

    /// <summary>object のメンバーと同じ名前のフィールドを、簡易 DSL と生 SQL の射影に半分ずつ置く図</summary>
    private static ErDiagram BaseMember_ResultFieldDiagram()
    {
        static ProjectionField Field(Entity order, string name, string column, string type) =>
            new()
            {
                Name = name,
                Type = type,
                SourceColumnId = Dialects_Column(order, column).Id,
            };

        return Dialects_QueryDiagram(
            Dialects_QueryOrder(),
            order =>
                [
                    new QueryDefinition
                    {
                        Name = "ListByDsl",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "DslRow",
                        Condition = "OrderId > 0",
                        Fields =
                        {
                            Field(order, "ToString", "Memo", "string(200)"),
                            Field(order, "Equals", "CustomerId", "int32"),
                            Field(order, "GetHashCode", "Amount", "decimal(12,2)"),
                        },
                    },
                    new QueryDefinition
                    {
                        Name = "ListBySql",
                        Returns = QueryReturnShape.Projection,
                        ResultTypeName = "SqlRow",
                        Implementation = QueryImplementationKind.Sql,
                        Sql =
                        {
                            [DialectNames.Sqlite] =
                                "SELECT \"Memo\" AS \"GetType\", \"CustomerId\" AS \"ReferenceEquals\", \"Amount\" AS \"MemberwiseClone\" FROM \"Order\"",
                        },
                        Fields =
                        {
                            Field(order, "GetType", "Memo", "string(200)"),
                            Field(order, "ReferenceEquals", "CustomerId", "int32"),
                            Field(order, "MemberwiseClone", "Amount", "decimal(12,2)"),
                        },
                    },
                ]
        );
    }

    private static IEnumerable<string> BaseMember_ResultFieldProblems(
        System.Reflection.Assembly assembly,
        IServiceProvider provider
    )
    {
        foreach (
            var (method, fields) in new[]
            {
                ("ListByDslAsync", new[] { "ToString", "Equals", "GetHashCode" }),
                ("ListBySqlAsync", ["GetType", "ReferenceEquals", "MemberwiseClone"]),
            }
        )
        {
            var rows = (System.Collections.IEnumerable)
                QueryText_CallQuery(assembly, provider, method)!;

            foreach (var row in rows)
            {
                var copy = System.Text.Json.JsonSerializer.Deserialize(
                    System.Text.Json.JsonSerializer.Serialize(row, row.GetType()),
                    row.GetType()
                )!;

                foreach (var (name, target) in new[] { ("読んだ行", row), ("JSON の往復", copy) })
                {
                    var actual = string.Join(
                        ",",
                        fields.Select(field =>
                            Convert.ToString(
                                ProbeKit.Get(target, field),
                                System.Globalization.CultureInfo.InvariantCulture
                            )
                        )
                    );

                    if (actual != "memo,7,1.5")
                    {
                        yield return $"{method}（{name}）が {actual}（期待 memo,7,1.5）";
                    }
                }
            }
        }
    }

    /// <summary>実装先（QuickER 版の SQLite・インメモリ・EF Core 版の SQLite）で動かす行</summary>
    private static IEnumerable<ScenarioRow<CodegenCase>> BaseMemberNameStoreRows()
    {
        foreach (var valueObjects in new[] { false, true })
        {
            yield return new ScenarioRow<CodegenCase>(
                $"exec-base-member-names-stores{(valueObjects ? "-vo" : "")}",
                null,
                "基底のメンバーの名前: 主キー is_updated と一意な列 display_name・is_added が型の違う基底のプロパティを隠す表でも、どの実装先も"
                    + $"挿入・一意な値の受け渡しのある保存・読み取りが同じ答えになる（値オブジェクト {valueObjects}）",
                new CodegenCase(
                    BaseMember_StoreDiagram,
                    new CodeGenerationOptions
                    {
                        RootNamespace = "Test.Ns",
                        GenerateValueObjects = valueObjects,
                        GenerateRepositories = true,
                        RepositoryDialects = [DialectNames.Sqlite],
                        GenerateInMemoryRepositories = true,
                        GenerateEfCoreRepositories = true,
                    },
                    DialectNames.Sqlite,
                    DiagnosticExpectation.Exact([
                        ExpectedDiagnostic.Warning(
                            nameof(Strings.CodeGen_Warning_EntityDisplayNameCollision),
                            "GaugeEntity",
                            "gauges"
                        ),
                        ExpectedDiagnostic.Info(
                            nameof(Strings.CodeGen_Info_NonCanonicalTypeSpellingColumns)
                        ),
                        .. valueObjects
                            ? new[]
                            {
                                ExpectedDiagnostic.Info(
                                    nameof(Strings.CodeGen_Info_ValueObjectForeignKeyUnified)
                                ),
                            }
                            : [],
                    ]),
                    Compile: true,
                    Exec: [BaseMember_StoresAgree()]
                )
            );
        }
    }

    /// <summary>
    /// 主キーと一意な列が、型の違う基底のプロパティ（<c>IsUpdated</c>・<c>IsAdded</c>。値オブジェクトなら <c>DisplayName</c> も）を隠し、
    /// 1 対 1 の子のナビゲーションが <c>IsRemoved</c> を隠す表
    /// </summary>
    private static ErDiagram BaseMember_StoreDiagram()
    {
        var table = new Entity { TableName = "gauges" };
        MapperDisplay_Column(table, "is_updated", "INTEGER", key: true);

        foreach (var (name, type) in new[] { ("display_name", "TEXT"), ("is_added", "INTEGER") })
        {
            var column = MapperDisplay_Column(table, name, type);
            table.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [column.Id] });
        }

        var child = new Entity { TableName = "is_removed" };
        MapperDisplay_Column(child, "child_no", "INTEGER", key: true);
        var link = MapperDisplay_Column(child, "gauge_no", "INTEGER", nullable: true);
        var single = MapperDisplay_Relationship(table, table.Columns[0], child, link);
        single.Type = RelationshipType.OneToOne;

        return new ErDiagram
        {
            TargetDbms = DialectNames.Sqlite,
            Entities = { table, child },
            Relationships = { single },
        };
    }

    /// <summary>実装先ごとに、2 行を入れ、1 行目が手放す一意な値を 2 行目が受け取る保存をし、行と 1 対 1 の子を読み戻す</summary>
    private static ExecCheck BaseMember_StoresAgree() =>
        new(
            "base-member-names-stores-agree",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var store in new[] { "Sqlite", "InMemory", "EfCore" })
                {
                    try
                    {
                        var found = ProbeKit.WithSqlite(
                            assembly,
                            BaseMember_StoreDiagram(),
                            async (_, connectionString) =>
                            {
                                using var provider = BaseMember_StoreServices(
                                        assembly,
                                        store,
                                        connectionString
                                    )
                                    .BuildServiceProvider();
                                using var scope = provider.CreateScope();

                                return await BaseMember_RunStore(assembly, scope.ServiceProvider);
                            }
                        );
                        problems.AddRange(found.Select(problem => $"{store}: {problem}"));
                    }
                    catch (Exception ex)
                    {
                        // 1 つの実装先が投げても、残りの実装先の答えを見る
                        var cause = ex.GetBaseException();
                        problems.Add($"{store}: 例外 {cause.GetType().Name}: {cause.Message}");
                    }
                }

                return problems;
            }
        );

    /// <summary>実装先の DI の登録</summary>
    private static IServiceCollection BaseMember_StoreServices(
        System.Reflection.Assembly assembly,
        string store,
        string connectionString
    ) =>
        store switch
        {
            "Sqlite" => ProbeKit.Services(
                assembly,
                "AddGeneratedSqliteRepositories",
                connectionString
            ),
            "InMemory" => ProbeKit.Services(assembly, "AddGeneratedInMemoryRepositories", false),
            _ => ProbeKit.Services(
                assembly,
                "AddGeneratedEfCoreRepositories",
                new Action<DbContextOptionsBuilder>(options =>
                    options.UseSqlite(connectionString).IgnoreServiceProviderCacheLimit()
                )
            ),
        };

    private static async Task<IEnumerable<string>> BaseMember_RunStore(
        System.Reflection.Assembly assembly,
        IServiceProvider provider
    )
    {
        var entityType = ProbeKit.Type(assembly, "GaugeEntity");
        var repository = provider.GetRequiredService(ProbeKit.Type(assembly, "IGaugeRepository"));

        object Row(long key, string name, long number)
        {
            var row = ProbeKit.Create(entityType);
            BaseMember_Write(row, "IsUpdated", key);
            BaseMember_Write(row, "DisplayName", name);
            BaseMember_Write(row, "IsAdded", number);

            return row;
        }

        var releasing = Row(1, "a", 10);
        var taking = Row(2, "b", 20);

        foreach (var row in new[] { releasing, taking })
        {
            await (Task)ProbeKit.Call(repository, "InsertAsync", row, CancellationToken.None)!;
        }

        // 1 行目が手放す一意な値を 2 行目が受け取る。取る行を先に渡すので、手放す行を先に書く順を決めるのに、保存済みの行を主キーで読む
        BaseMember_Write(releasing, "DisplayName", "z");
        BaseMember_Write(releasing, "IsAdded", 90L);
        Text_SetState(releasing, "Updated");
        BaseMember_Write(taking, "DisplayName", "a");
        BaseMember_Write(taking, "IsAdded", 10L);
        Text_SetState(taking, "Updated");
        var rows = Array.CreateInstance(entityType, 2);
        rows.SetValue(taking, 0);
        rows.SetValue(releasing, 1);
        await (Task)ProbeKit.Call(repository, "SaveAsync", rows, null, CancellationToken.None)!;

        var stored = (System.Collections.IEnumerable)
            ProbeKit.Await(ProbeKit.Call(repository, "GetAllAsync", CancellationToken.None))!;
        var actual = string.Join(
            " / ",
            stored
                .Cast<object>()
                // 複製は JSON を往復するので、隠した列がリモートの転送と同じ決まりで運ばれることも見る
                .Select(row => ProbeKit.Call(row, "Clone")!)
                .Select(row =>
                    string.Join(
                        ",",
                        new[] { "IsUpdated", "DisplayName", "IsAdded" }.Select(property =>
                            MapperDisplay_Raw(BaseMember_Read(row, property))
                        )
                    )
                )
        );

        var problems = new List<string>();

        if (actual != "1,z,90 / 2,a,10")
        {
            problems.Add($"保存の後の行が {actual}（期待 1,z,90 / 2,a,10）");
        }

        // 1 対 1 の子のナビゲーション IsRemoved を、集約をまとめて読む口が辿る
        var child = ProbeKit.Create(ProbeKit.Type(assembly, "IsRemovedEntity"));
        BaseMember_Write(child, "ChildNo", 7L);
        BaseMember_Write(child, "GaugeNo", 2L);
        await (Task)
            ProbeKit.Call(
                provider.GetRequiredService(ProbeKit.Type(assembly, "IIsRemovedRepository")),
                "InsertAsync",
                child,
                CancellationToken.None
            )!;
        var graph = ProbeKit.CallStatic(
            ProbeKit.Type(assembly, "SqlQueryExtensions"),
            "IncludeGraph",
            ProbeKit.Call(repository, "Query")
        )!;
        var loaded = (System.Collections.IEnumerable)
            ProbeKit.Await(ProbeKit.Call(graph, "ToListAsync", CancellationToken.None))!;
        var children = string.Join(
            " / ",
            loaded
                .Cast<object>()
                .Select(row => ProbeKit.Get(row, "IsRemoved"))
                .Select(found =>
                    found is null ? "-" : $"{MapperDisplay_Raw(BaseMember_Read(found, "ChildNo"))}"
                )
                .Order(StringComparer.Ordinal)
        );

        if (children != "- / 7")
        {
            problems.Add($"IncludeGraph で読んだ子が {children}（期待 - / 7）");
        }

        return problems;
    }

    /// <summary>期待する診断：列 display_name が基底の表示名を隠す知らせと、外部キーの列が親の値オブジェクトの型を使う知らせだけ</summary>
    private static DiagnosticExpectation BaseMember_Diagnostics(bool valueObjects) =>
        DiagnosticExpectation.Exact([
            .. BaseMember_ColumnTables(valueObjects)
                .Select(table =>
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Warning_EntityDisplayNameCollision),
                        $"{table.Stem}Entity",
                        table.Table
                    )
                ),
            .. valueObjects
                ? new[]
                {
                    ExpectedDiagnostic.Info(
                        nameof(Strings.CodeGen_Info_ValueObjectForeignKeyUnified)
                    ),
                }
                : [],
        ]);

    /// <summary>列の変更フック（<c>On{列}Changed</c>）が、基底の同じ名前のメソッドとぶつかる列の名前</summary>
    private static IEnumerable<string> BaseMember_HookNames =>
        GeneratedFixedMemberNames
            .BaseMembers.Select(name => Regex.Match(name, "^On(.+)Changed$"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value);

    /// <summary>列の名前として生成の診断が断る基底のメンバー（派生クラス自身が宣言するか、生成コードが名前で束縛する名前）</summary>
    private static IEnumerable<string> BaseMember_RefusedColumns =>
        GeneratedFixedMemberNames
            .EditModelAlways.Concat(GeneratedFixedMemberNames.EditModelPositionHelpers)
            .Concat(GeneratedFixedMemberNames.StateTransferReserved);

    /// <summary>ぶつける名前（名簿の全部から、断る名前を除いたもの）</summary>
    private static IReadOnlyList<string> BaseMember_Names =>
        GeneratedFixedMemberNames
            .BaseMembers.Except(BaseMember_RefusedColumns)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>親参照としてぶつける名前（型付きの親を持つ表が宣言する <c>ParentModel</c> は診断が断る）</summary>
    private static IEnumerable<string> BaseMember_ParentNames =>
        BaseMember_Names.Except(GeneratedFixedMemberNames.EditModelWithTypedParentModel);

    /// <summary>子の側のナビゲーションとしてぶつける名前（子を持つ表が宣言する <c>RegisterChildren</c> は診断が断る）</summary>
    /// <remarks>
    /// 同じ名前の表を作るので、表の名前から決まるクラス名と DbSet の名前もぶつける。<c>…Entity</c> などのクラス名で終わる基底のメンバーが
    /// 増えると、生成コードの <c>nameof(…Entity.Id)</c> がクラスでなく基底のメンバーに束縛されて、この行がコンパイルできない（CS1061）。
    /// </remarks>
    private static IEnumerable<string> BaseMember_ChildNames =>
        BaseMember_Names
            .Except(GeneratedFixedMemberNames.EditModelWithCascadeNavigations)
            .Union(BaseMember_DbSetNames);

    /// <summary>DbContext の基底のメンバーと同じ名前の DbSet になる名前（DbSet の名前は複数形なので、s で終わる名前）</summary>
    /// <remarks>
    /// <c>ConfigureConventions</c> は、生成する DbContext 自身が宣言するメンバーと重なり、<c>new</c> を付けてもコンパイルできない
    /// （CS0102）ので除く。
    /// </remarks>
    private static IEnumerable<string> BaseMember_DbSetNames =>
        GeneratedFixedMemberNames
            .DbContextBaseMembers.Where(name => name.EndsWith('s'))
            .Except(["ConfigureConventions"]);

    /// <summary>Pascal 形の名前を、同じ名前のプロパティになる列・表の名前へ直す</summary>
    private static string BaseMember_Snake(string name) =>
        Regex.Replace(name, "(?<=.)([A-Z])", "_$1").ToLowerInvariant();

    /// <summary>全部の名前を、列（整数・NULL 許容と NOT NULL の文字列・真偽値）・親参照・子の一覧（s で終わる名前）・1 対 1 の子で作る図</summary>
    /// <param name="valueObjects">値オブジェクトの列か（同じ名前の列の型がそろわない図は生成が断るので、文字列の表だけにする）</param>
    private static ErDiagram BaseMember_Diagram(bool valueObjects)
    {
        var diagram = new ErDiagram();

        foreach (var (table, _, type, nullable) in BaseMember_ColumnTables(valueObjects))
        {
            var entity = new Entity { TableName = table };
            MapperDisplay_Column(entity, "row_no", "int", key: true);

            foreach (var name in BaseMember_Names)
            {
                MapperDisplay_Column(entity, BaseMember_Snake(name), type, nullable);
            }

            // Mapper が行の状態を読む腕と、画面の入力を変換する腕（必須・NULL 許容の文字列とバイナリ）を、どの表にも出す
            MapperDisplay_Column(entity, "needed", "nvarchar(20)");
            MapperDisplay_Column(entity, "remark", "nvarchar(20)", nullable: true);
            MapperDisplay_Column(entity, "token", "varbinary(20)");
            MapperDisplay_Column(entity, "stamp", "varbinary(20)", nullable: true);
            diagram.Entities.Add(entity);
        }

        // 列から決まる派生の名前が基底とぶつかる列：画面の入力（Binding{列}）が入れ子の型 BindingConversion と、変更フックが
        // On…Changed と同じ名前になる（派生の名前と同じ名前の列とは同居できないので、表を分ける）
        var derived = new Entity { TableName = "derived_rows" };
        MapperDisplay_Column(derived, "row_no", "int", key: true);
        MapperDisplay_Column(derived, "conversion", "int");

        foreach (var name in BaseMember_HookNames)
        {
            MapperDisplay_Column(derived, BaseMember_Snake(name), "nvarchar(20)", nullable: true);
        }

        diagram.Entities.Add(derived);

        var hub = new Entity { TableName = "hubs" };
        var hubKey = MapperDisplay_Column(hub, "row_no", "int", key: true);
        var member = new Entity { TableName = "hub_members" };
        MapperDisplay_Column(member, "row_no", "int", key: true);
        diagram.Entities.Add(hub);
        diagram.Entities.Add(member);

        foreach (var name in BaseMember_ParentNames)
        {
            diagram.Relationships.Add(
                MapperDisplay_Relationship(
                    hub,
                    hubKey,
                    member,
                    MapperDisplay_Column(
                        member,
                        BaseMember_Snake(name) + "_id",
                        "int",
                        nullable: true
                    )
                )
            );
        }

        var center = new Entity { TableName = "centers" };
        var centerKey = MapperDisplay_Column(center, "row_no", "int", key: true);
        diagram.Entities.Add(center);

        // AppliedEntity は基底のメンバーではない。基底の AppliedRow が、このクラスと同じ名前に戻らないように置く
        foreach (var name in BaseMember_ChildNames.Union(["AppliedEntity"]))
        {
            var child = new Entity { TableName = BaseMember_Snake(name) };
            MapperDisplay_Column(child, "row_no", "int", key: true);
            var link = MapperDisplay_Column(child, "center_id", "int", nullable: true);
            diagram.Entities.Add(child);
            var relationship = MapperDisplay_Relationship(center, centerKey, child, link);
            relationship.Type = name.EndsWith('s')
                ? RelationshipType.OneToMany
                : RelationshipType.OneToOne;
            diagram.Relationships.Add(relationship);
        }

        return diagram;
    }

    /// <summary>全部の名前を列に持つ表（表・クラス名の前半・列の型・NULL 許容）</summary>
    private static IReadOnlyList<(
        string Table,
        string Stem,
        string Type,
        bool Nullable
    )> BaseMember_ColumnTables(bool valueObjects) =>
        [
            ("memo_rows", "MemoRow", "nvarchar(20)", true),
            ("text_rows", "TextRow", "nvarchar(20)", false),
            .. valueObjects
                ? []
                : new[]
                {
                    ("number_rows", "NumberRow", "int", false),
                    ("flag_rows", "FlagRow", "bit", false),
                },
        ];

    /// <summary>ぶつける名前のプロパティが、列・親参照・子の側のどれでも本当に宣言されている（図の作り方が名前をぶつけられている）</summary>
    /// <remarks>
    /// 名前は製品の名簿から来るので、表の静的な初期化では読まず、行を流すとき（<see cref="CodeRule.NoTypes"/> の述語の中）に読む。
    /// 名簿が空なら、どの型も当たりとして赤にする。
    /// </remarks>
    private static IReadOnlyList<CodeRule> BaseMember_NamesAppear(bool valueObjects)
    {
        var expected = new Dictionary<string, Func<IEnumerable<string>>>(StringComparer.Ordinal)
        {
            ["DerivedRow"] = () => BaseMember_HookNames.Append("Conversion"),
            ["HubMember"] = () => BaseMember_ParentNames,
            ["Center"] = () => BaseMember_ChildNames,
        };

        foreach (var table in BaseMember_ColumnTables(valueObjects))
        {
            expected[table.Stem] = () => BaseMember_Names;
        }

        return
        [
            .. from stem in expected.Keys
            from suffix in new[] { "Entity", "EditModel" }
            let names = expected[stem]
            from rule in new[]
            {
                CodeRule.Type(stem + suffix),
                CodeRule.NoTypes(
                    $"ぶつける名前のプロパティが足りない {stem}{suffix}",
                    type =>
                        type.Name == stem + suffix
                        && (
                            BaseMember_Names.Count == 0
                            || !BaseMember_HookNames.Any()
                            || names().Except(type.GetMembers().Select(member => member.Name)).Any()
                        )
                ),
            }
            select rule,
        ];
    }

    /// <summary>行の状態と同じ名前の列・入力の変換の型と同じ名前の列・変更の通知と同じ名前のフックになる列を持つ表と、その親</summary>
    private static ErDiagram BaseMember_StateDiagram()
    {
        var owner = new Entity { TableName = "owners" };
        var ownerKey = MapperDisplay_Column(owner, "owner_no", "int", key: true);

        var item = new Entity { TableName = "items" };
        MapperDisplay_Column(item, "item_no", "int", key: true);
        MapperDisplay_Column(item, "is_added", "bit");
        MapperDisplay_Column(item, "is_removed", "bit");
        MapperDisplay_Column(item, "conversion", "int", nullable: true);
        MapperDisplay_Column(item, "property", "nvarchar(20)", nullable: true);
        MapperDisplay_Column(item, "needed", "nvarchar(20)");
        MapperDisplay_Column(item, "remark", "nvarchar(20)", nullable: true);
        var link = MapperDisplay_Column(item, "keeper_no", "int", nullable: true);

        var meter = new Entity { TableName = "meters" };
        MapperDisplay_Column(meter, "meter_no", "int", key: true);
        MapperDisplay_Column(meter, "binding_conversion", "int", nullable: true);

        var label = new Entity { TableName = "labels" };
        MapperDisplay_Column(label, "label_no", "int", key: true);
        var labelled = MapperDisplay_Column(label, "item_no", "int", nullable: true);
        var single = MapperDisplay_Relationship(item, item.Columns[0], label, labelled);
        single.Type = RelationshipType.OneToOne;

        return new ErDiagram
        {
            Entities = { owner, item, meter, label },
            Relationships = { MapperDisplay_Relationship(owner, ownerKey, item, link), single },
        };
    }

    /// <summary>読み込み：空文字列を未入力として読むのは行の状態が追加の行だけで、列 is_added の値には依らない</summary>
    /// <param name="valueObjects">値オブジェクトの列か（空文字列をどちらの行でもそのまま読む）</param>
    private static ExecCheck BaseMember_LoadReadsRowState(bool valueObjects) =>
        new(
            "base-member-load-reads-row-state",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var state in new[] { "Unchanged", "Added" })
                {
                    foreach (var column in new[] { false, true })
                    {
                        var entity = Text_New(assembly, "ItemEntity");
                        BaseMember_Write(entity, "ItemNo", 1);
                        BaseMember_Write(entity, "IsAdded", column);
                        BaseMember_Write(entity, "IsRemoved", false);
                        BaseMember_Write(entity, "Needed", "");
                        BaseMember_Write(entity, "Remark", "");
                        Text_SetState(entity, state);
                        var model = ProbeKit.Call(
                            Text_New(assembly, "ItemMapper"),
                            "CreateEditModel",
                            entity
                        )!;
                        var expected = state == "Added" && !valueObjects ? null : "";

                        foreach (var property in new[] { "Needed", "Remark" })
                        {
                            var actual = MapperDisplay_Raw(BaseMember_Read(model, property));
                            Text_Expect(
                                problems,
                                Equals(actual, expected),
                                $"状態 {state}・列 is_added={column} の {property} が {actual ?? "null"}（期待 {expected ?? "null"}）"
                            );
                        }
                    }
                }

                return problems;
            }
        );

    /// <summary>書き戻し：必須の列の空欄を許すのは行の状態が削除の行だけで、列 is_removed の値には依らない</summary>
    private static ExecCheck BaseMember_ApplyReadsRowState() =>
        new(
            "base-member-apply-reads-row-state",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var removed in new[] { false, true })
                {
                    foreach (var column in new[] { false, true })
                    {
                        var model = MapperDisplay_Loaded(
                            assembly,
                            "Item",
                            ("ItemNo", "1"),
                            ("IsAdded", "false"),
                            ("IsRemoved", column ? "true" : "false")
                        );

                        if (removed)
                        {
                            Text_SetState(model, "Removed");
                        }

                        var refused = false;

                        try
                        {
                            ProbeKit.Call(
                                Text_New(assembly, "ItemMapper"),
                                "ApplyToEntity",
                                model,
                                Text_New(assembly, "ItemEntity"),
                                true
                            );
                        }
                        catch (System.Reflection.TargetInvocationException ex)
                            when (ex.InnerException is InvalidOperationException)
                        {
                            refused = true;
                        }

                        Text_Expect(
                            problems,
                            refused == !removed,
                            $"削除の行={removed}・列 is_removed={column} の必須の空欄を{(refused ? "断った" : "通した")}"
                        );
                    }
                }

                return problems;
            }
        );

    /// <summary>画面の入力：変換できる文字列は確定値になり、変換できない文字列はエラーになる</summary>
    private static ExecCheck BaseMember_InputConverts() =>
        new(
            "base-member-input-converts",
            assembly =>
            {
                var problems = new List<string>();

                foreach (
                    var (stem, property) in new[]
                    {
                        ("Meter", "BindingConversion"),
                        ("Item", "Conversion"),
                    }
                )
                {
                    var model = Text_New(assembly, stem + "EditModel");
                    BaseMember_Write(model, "Binding" + property, "12");
                    Text_Expect(
                        problems,
                        MapperDisplay_Raw(BaseMember_Read(model, property)) is 12,
                        $"{property} の入力 12 が確定値にならない"
                    );
                    BaseMember_Write(model, "Binding" + property, "x");
                    Text_Expect(
                        problems,
                        ColumnText_Errors(model, property).Count == 1,
                        $"{property} の入力 x がエラーにならない"
                    );
                }

                return problems;
            }
        );

    /// <summary>変更の通知：列 property の変更フック <c>OnPropertyChanged</c> があっても、親参照の差し替えと子の差し替えは通知を出す</summary>
    private static ExecCheck BaseMember_NavigationNotifies() =>
        new(
            "base-member-navigation-notifies",
            assembly =>
            {
                var problems = new List<string>();
                var model = Text_New(assembly, "ItemEditModel");
                var raised = new List<string?>();
                ((System.ComponentModel.INotifyPropertyChanged)model).PropertyChanged += (_, e) =>
                    raised.Add(e.PropertyName);

                foreach (var navigation in new[] { "Owner", "Label" })
                {
                    BaseMember_Write(
                        model,
                        navigation,
                        Text_New(assembly, navigation + "EditModel")
                    );
                    Text_Expect(
                        problems,
                        raised.Contains(navigation),
                        $"{navigation} の差し替えの通知が出ない（出た通知 {string.Join(", ", raised)}）"
                    );
                }

                return problems;
            }
        );

    /// <summary>生成クラス自身が宣言するプロパティを読む（同じ名前の基底のプロパティは読まない）</summary>
    private static object? BaseMember_Read(object target, string property) =>
        BaseMember_Declared(target, property).GetValue(target);

    /// <summary>生成クラス自身が宣言するプロパティへ、列の型（値オブジェクトなら中の値）に合わせて書く</summary>
    private static void BaseMember_Write(object target, string property, object? value)
    {
        var declared = BaseMember_Declared(target, property);
        var type = Nullable.GetUnderlyingType(declared.PropertyType) ?? declared.PropertyType;
        declared.SetValue(
            target,
            value is null || type.IsInstanceOfType(value)
                ? value
                : ProbeKit.CallStatic(type, "Create", value)
        );
    }

    private static System.Reflection.PropertyInfo BaseMember_Declared(
        object target,
        string property
    ) =>
        target
            .GetType()
            .GetProperty(
                property,
                System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.DeclaredOnly
            )
        ?? throw new InvalidOperationException($"{target.GetType().Name}.{property} が無い");
}
