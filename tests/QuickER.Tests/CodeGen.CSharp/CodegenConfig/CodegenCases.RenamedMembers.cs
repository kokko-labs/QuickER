using System.Net.Http;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：名前がぶつかるときに断らず、生成物の側の名前か仕組みを変えて知らせるもの（EF Core の DbSet の別の名前・要求のレコードのメンバーの別名・表示名の
/// 仕組みの省略）。どの名前へ変えるかと、ぶつからない構成で変えないことを照らす
/// </summary>
/// <remarks>
/// コンパイルできることは名前 × 出どころの総当たり（<c>FixedNames</c>）が全部の名前で確かめる。ここは、総当たりが見ない、変えた後の
/// 名前と警告の行だけを持つ。
/// </remarks>
internal static partial class CodegenCases
{
    private static IEnumerable<ScenarioRow<CodegenCase>> RenamedMemberRows()
    {
        // 表の並び順を変えても、同じ表が元の名前を使う
        foreach (var reversed in new[] { false, true })
        {
            var order = reversed ? "-reversed" : "";

            yield return RenamedMember_DbSetRow(
                $"compile-dbset-plural-spelling-keeps-name{order}",
                "表の名前が複数形で書かれた movies が Movies を使い、movie は MovieEntitySet になる",
                reversed ? ["orders", "movies", "movie"] : ["movie", "movies", "orders"],
                [
                    ("Movies", "MovyEntity"),
                    ("MovieEntitySet", "MovieEntity"),
                    ("Orders", "OrderEntity"),
                ],
                ("movie", "Movies", "MovieEntitySet")
            );
            yield return RenamedMember_DbSetRow(
                $"compile-dbset-ordinal-first-keeps-name{order}",
                "どちらも単数形なら、名前の序数順で先の categorie が Categories を使う",
                reversed ? ["category", "categorie"] : ["categorie", "category"],
                [("Categories", "CategorieEntity"), ("CategoryEntitySet", "CategoryEntity")],
                ("category", "Categories", "CategoryEntitySet")
            );
        }

        yield return RenamedMember_DbSetRow(
            "compile-dbset-context-member",
            "QuickErDbContext 自身のメンバー ConfigureConventions と同じ名前になる表は、1 つでも別の名前になる",
            ["configure_conventions", "orders"],
            [
                ("ConfigureConventionEntitySet", "ConfigureConventionEntity"),
                ("Orders", "OrderEntity"),
            ],
            ("configure_conventions", "ConfigureConventions", "ConfigureConventionEntitySet")
        );

        yield return RenamedMember_CloneRow();

        foreach (var valueObjects in new[] { false, true })
        {
            var warning = ExpectedDiagnostic.WarningAnyItems(
                nameof(Strings.CodeGen_Warning_EditModelDisplayNameCollision)
            );

            yield return Service_NameRow(
                $"compile-edit-model-display-name-navigation{(valueObjects ? "-vo" : "")}",
                "EditModel の表示名の仕組み: 親参照の名前がヘルパ GetDisplayName と同じになる表は、ヘルパを出す構成（値オブジェクトなし）でだけ"
                    + $"仕組みを省いて警告し、ヘルパを出さない構成では何も変えない（値オブジェクト {valueObjects}）",
                RenamedMember_NavigationDiagram,
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateValueObjects = valueObjects,
                },
                valueObjects
                    ? DiagnosticExpectation.Contains().Without(warning)
                    : DiagnosticExpectation.Contains(warning),
                compile: true
            );
        }
    }

    /// <summary>
    /// パラメータ <c>clone</c>：要求のレコードの中だけ別名になり、クライアントが送る本文とサーバーが読む本文の名前は <c>Clone</c> のまま
    /// </summary>
    /// <remarks>別名の候補と同じ名前になるパラメータ <c>clone_</c> を並べ、2 つの値が入れ替わらないことも照らす。</remarks>
    private static ScenarioRow<CodegenCase> RenamedMember_CloneRow() =>
        new(
            "exec-request-parameter-clone",
            null,
            "要求のレコードの別名: パラメータ clone と clone_ の値が、クライアントの本文からサーバーのレコードまで名前どおりに届く",
            new CodegenCase(
                () =>
                    Dialects_QueryDiagram(
                        Dialects_QueryOrder(),
                        _ =>
                            [
                                new QueryDefinition
                                {
                                    Name = "ListByMark",
                                    Returns = QueryReturnShape.List,
                                    Condition = "OrderId = @clone OR CustomerId = @clone_",
                                    Parameters =
                                    {
                                        new QueryParameter { Name = "clone", Type = "int32" },
                                        new QueryParameter { Name = "clone_", Type = "int32" },
                                    },
                                },
                            ]
                    ),
                FeatureText_RemoteOptions(),
                DialectNames.Sqlite,
                DiagnosticExpectation.Contains(),
                Compile: true,
                Exec: [new ExecCheck("clone-keeps-wire-name", RenamedMember_CloneProblems)]
            )
        );

    private static IEnumerable<string> RenamedMember_CloneProblems(
        System.Reflection.Assembly assembly
    )
    {
        var handler = new BodyRecorder();
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost/quicker/"),
        };

        try
        {
            // 応答は 500（本文だけを見る）
            ProbeKit.Await(
                ProbeKit.Call(
                    ProbeKit.Create(ProbeKit.Type(assembly, "HttpOrderRemoteRepository"), http),
                    "ListByMarkAsync",
                    5,
                    7,
                    CancellationToken.None
                )
            );
        }
        catch (Exception exception) when (exception.GetType().Name == "RemoteRepositoryException")
        {
            // 本文は送り終えている
        }

        if (handler.Body != """{"Clone":5,"Clone_":7}""")
        {
            yield return $"クライアントの本文が違う（{handler.Body}）";
        }

        var request = System.Text.Json.JsonSerializer.Deserialize(
            """{"Clone":5,"Clone_":7}""",
            ProbeKit.Type(assembly, "Order_ListByMarkRequest"),
            (System.Text.Json.JsonSerializerOptions)
                ProbeKit.GetStatic(ProbeKit.Type(assembly, "RemoteJson"), "Options")!
        )!;
        var read = $"{ProbeKit.Get(request, "Clone__")},{ProbeKit.Get(request, "Clone_")}";

        if (read != "5,7")
        {
            yield return $"サーバーのレコードが読んだ値が違う（{read}）";
        }
    }

    private static ScenarioRow<CodegenCase> RenamedMember_DbSetRow(
        string id,
        string description,
        IReadOnlyList<string> tables,
        IReadOnlyList<(string Name, string Entity)> dbSets,
        (string Table, string Name, string Alias) renamed
    ) =>
        new(
            id,
            null,
            $"DbSet の名前: {description}",
            new CodegenCase(
                () => Service_SqlServerDiagram([.. tables.Select(table => Service_IdTable(table))]),
                new CodeGenerationOptions
                {
                    RootNamespace = "Sample.Domain",
                    GenerateEfCoreRepositories = true,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(
                    ExpectedDiagnostic.Warning(
                        nameof(Strings.CodeGen_Warning_EfCoreDbSetRenamed),
                        renamed.Table,
                        renamed.Name,
                        renamed.Alias
                    )
                ),
                Compile: true,
                Code:
                [
                    .. dbSets.Select(dbSet =>
                        Member(
                            "QuickErDbContext",
                            dbSet.Name,
                            $"DbSet<{dbSet.Entity}> {dbSet.Name} {{ get; }}"
                        )
                    ),
                ]
            )
        );

    /// <summary>表 <c>get_display_names</c>（単数形がヘルパの名前と同じ）を参照する表</summary>
    private static ErDiagram RenamedMember_NavigationDiagram()
    {
        var parent = Service_IdTable("get_display_names");
        var child = Service_IdTable("orders", Service_IntColumn("owner_id"));
        var diagram = Service_SqlServerDiagram(parent, child);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = Guid.NewGuid(),
                Type = RelationshipType.OneToMany,
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
            }
        );
        return diagram;
    }
}
