using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Guards;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前の入力の判定（<see cref="NameInputRules"/>）と、生成が断る組の 2 方向の照合</summary>
/// <remarks>
/// <para>
/// 期待は「どれかの構成で生成が断る組」と「入力で断る組」がちょうど一致すること。生成が断る組は、実際の生成と 2 方向に照合した宣言
/// （<see cref="FixedNameRefusals"/> と、docs の「組み合わせで断る名前」の表）から取り、製品の判定からは取らない。
/// </para>
/// <para>
/// 総当たりの図の名前は C# の名前のほかに断る理由を持たないので、ほかの理由（長さなど）で断ったら、それも食い違いに数える。
/// </para>
/// </remarks>
internal static class FixedNameInputs
{
    /// <summary>名前が表か列の名前になる出どころ（クエリの名前は、入力の判定を通す名前の欄でない）</summary>
    private static readonly FixedNameSource[] EnteredSources =
    [
        FixedNameSource.Column,
        FixedNameSource.Table,
        FixedNameSource.ParentNavigation,
        FixedNameSource.ChildCollection,
        FixedNameSource.SingleChild,
    ];

    /// <summary>名前を表・列に置く組の全部</summary>
    public static IEnumerable<FixedNameCase> EnteredCases =>
        EnteredSources.SelectMany(FixedNameGrid.CasesOf);

    /// <summary>
    /// 親の表が 1 つだけの形でだけ生成が断る組か（総当たりの図の表は親を 2 つ以上持つので、<see cref="FixedNameRefusals"/> に現れない）
    /// </summary>
    /// <param name="entry">組</param>
    public static bool IsRefusedWithSingleParent(FixedNameCase entry) =>
        FixedNameRefusals.IsMemberOfHolder(entry)
        && FixedNameRefusals.Snake(entry) == "parent_model";

    /// <summary>1 つの名前を置いた図での、入力の判定と生成の食い違い（無ければ空）</summary>
    public static IReadOnlyList<string> Disagreements() =>
        [
            .. EnteredCases.SelectMany(entry =>
            {
                var (diagram, _) = FixedNameGrid.Diagram([entry], DialectNames.SqlServer);
                var isRefused =
                    IsRefusedWithSingleParent(entry)
                    || FixedNameRefusals.All.Any(refusal =>
                        FixedNameConfig.All.Any(config => refusal.Applies(config, entry))
                    );
                var expected =
                    !isRefused ? null
                    // 必ず入れる表と列（zwidgets・zcode）の名前から作った綴りだけが、図のほかの要素とぶつかる
                    : entry.Text.Contains("zwidget", StringComparison.Ordinal)
                    || entry.Text.Contains("zcode", StringComparison.Ordinal)
                        ? NameInputRefusalReason.GeneratedNameTaken
                    : (NameInputRefusalReason?)NameInputRefusalReason.GeneratedNameReserved;
                var actual = NameInputRules
                    .Find(diagram, new NameInputChange(IdOf(entry, diagram)))
                    ?.Reason;

                return actual == expected
                    ? Array.Empty<string>()
                    : [$"{entry}: 生成は {Text(expected)}・入力は {Text(actual)}"];
            }),
        ];

    /// <summary>射影の結果型の名前を置いた図での、表・列の名前の判定と生成の食い違い（無ければ空）</summary>
    /// <remarks>
    /// 結果型と同じ名前の型を作る表か列があれば、その名前を入力し直したときに断る。結果型が固定の名前とだけぶつかる形は、表・列の
    /// 名前のせいではないので、どの名前も断らない。
    /// </remarks>
    /// <param name="dialect">図の方言（行バージョンの列を持つかが変わる）</param>
    public static IReadOnlyList<string> ResultTypeDisagreements(string dialect) =>
        [
            .. FixedNameGrid
                .CasesOf(FixedNameSource.ResultType)
                .SelectMany(entry =>
                {
                    var (diagram, _) = FixedNameGrid.Diagram([entry], dialect);
                    var expected = diagram
                        .Entities.SelectMany(entity =>
                            entity
                                .Columns.Where(column => $"Z{column.Name[1..]}Value" == entry.Text)
                                .Select(column => column.Name)
                                .Concat(
                                    entity.TableName == "zwidgets"
                                    && FixedNameLevels.TableTemplates.Any(template =>
                                        entry.Text == template.Replace("{0}", "Zwidget")
                                    )
                                        ? [entity.TableName]
                                        : []
                                )
                        )
                        .Order(StringComparer.Ordinal)
                        .ToList();
                    var actual = NameInputRules
                        .FindAll(
                            diagram,
                            [
                                .. diagram.Entities.SelectMany(entity =>
                                    entity
                                        .Columns.Select(column => column.Id)
                                        .Prepend(entity.Id)
                                        .Select(id => new NameInputChange(id))
                                ),
                            ]
                        )
                        .Select(refusal =>
                            refusal.Counterpart == NameInputCounterpart.Query
                                ? refusal.Name
                                : refusal.ToString()
                        )
                        .Order(StringComparer.Ordinal)
                        .ToList();

                    return actual.SequenceEqual(expected)
                        ? Array.Empty<string>()
                        :
                        [
                            $"{entry}: 生成は {string.Join(", ", expected)}・入力は {string.Join(", ", actual)}",
                        ];
                }),
        ];

    /// <summary>docs の「組み合わせで断る名前」の例での、入力の判定と生成の食い違い（無ければ空）</summary>
    /// <remarks>
    /// 例の 2 つの名前のどちらを後から入力しても、生成が止まる組は断り、生成が警告だけで通す組は断らない。
    /// </remarks>
    public static IReadOnlyList<string> CombinationDisagreements() =>
        [
            .. RefusedNameDocs
                .CombinationExamples()
                .SelectMany(example =>
                    example
                        .Names.Select(name =>
                            (
                                Name: name,
                                Refusal: NameInputRules.Find(
                                    example.Diagram,
                                    new NameInputChange(IdOf(example.Diagram, name))
                                )
                            )
                        )
                        .Where(entered => entered.Refusal is not null != example.Stops)
                        .Select(entered =>
                            $"{example.Combination}（{entered.Name} を入力）: 生成は {(example.Stops ? "止まる" : "通す")}・入力は {Text(entered.Refusal?.Reason)}"
                        )
                ),
        ];

    /// <summary>親の表が 1 つだけの表に名前を置いた図</summary>
    /// <param name="entry">組（<see cref="IsRefusedWithSingleParent"/> が真の組）</param>
    public static ErDiagram SingleParentDiagram(FixedNameCase entry)
    {
        var diagram = new ErDiagram { TargetDbms = DialectNames.SqlServer };
        var isParent = entry.Source == FixedNameSource.ParentNavigation;
        var parent = AddTable(isParent ? entry.Text : "zowner");
        var holder = AddTable("zholder");
        Relate(parent, holder, RelationshipType.OneToMany);

        if (entry.Source == FixedNameSource.Column)
        {
            FixedNameContext.AddColumn(holder, entry.Text, "int", isNullable: true);
        }
        else if (!isParent)
        {
            Relate(holder, AddTable(entry.Text), RelationshipType.OneToOne);
        }

        return diagram;

        Entity AddTable(string name)
        {
            var table = new Entity { TableName = name };
            FixedNameContext.AddColumn(table, "zid", "int", isKey: true);
            diagram.Entities.Add(table);
            return table;
        }

        void Relate(Entity from, Entity to, RelationshipType type) =>
            FixedNameContext.Relate(
                diagram,
                from,
                from.Columns[0],
                to,
                FixedNameContext.AddColumn(to, "zlink", "int", isNullable: true),
                type
            );
    }

    /// <summary>組の名前を持つ要素の Id（列の組は名前を集める表の列、ほかは表）</summary>
    private static Guid IdOf(FixedNameCase entry, ErDiagram diagram) =>
        entry.Source == FixedNameSource.Column
            ? diagram
                .Entities.Single(entity =>
                    entity.TableName.StartsWith(
                        FixedNameGrid.HolderOf(entry.Source)!,
                        StringComparison.Ordinal
                    )
                )
                .Columns.Single(column => column.Name == entry.Text)
                .Id
            : diagram.Entities.Single(entity => entity.TableName == entry.Text).Id;

    /// <summary>図のただ 1 つの、その名前の表か列の Id</summary>
    private static Guid IdOf(ErDiagram diagram, string name) =>
        diagram
            .Entities.Where(entity => entity.TableName == name)
            .Select(entity => entity.Id)
            .Concat(
                diagram
                    .Entities.SelectMany(entity => entity.Columns)
                    .Where(column => column.Name == name)
                    .Select(column => column.Id)
            )
            .Single();

    private static string Text(NameInputRefusalReason? reason) => reason?.ToString() ?? "通す";
}
