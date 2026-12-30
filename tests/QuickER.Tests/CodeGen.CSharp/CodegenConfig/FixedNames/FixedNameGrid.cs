using System.Globalization;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前の出どころ（図のどこに置いた名前か）</summary>
internal enum FixedNameSource
{
    /// <summary>列</summary>
    Column,

    /// <summary>表（EF Core を生成する構成では DbSet、同期を生成する構成では同期の記述子のプロパティにもなる）</summary>
    Table,

    /// <summary>親参照のナビゲーション（参照する表の側。参照される表の名前から決まる）</summary>
    ParentNavigation,

    /// <summary>子の一覧のナビゲーション（参照される表の側）</summary>
    ChildCollection,

    /// <summary>1 対 1 の子のナビゲーション（参照される表の側）</summary>
    SingleChild,

    /// <summary>名前付きクエリのパラメータ</summary>
    Parameter,

    /// <summary>名前付きクエリの射影の結果型</summary>
    ResultType,

    /// <summary>名前付きクエリの射影の結果型のフィールド</summary>
    ResultField,
}

/// <summary>1 つの図にまとめて流す出どころの組</summary>
internal enum FixedNameSheet
{
    /// <summary>列</summary>
    Columns,

    /// <summary>表と、その表が相手になる 3 種類のナビゲーション（同じ表を共有する）</summary>
    Tables,

    /// <summary>名前付きクエリの、列から型を借りるパラメータと、射影の結果型とそのフィールド</summary>
    Queries,

    /// <summary>名前付きクエリの、自分の型か省略の印を持つパラメータ</summary>
    OmittableQueries,
}

/// <summary>生成の構成</summary>
/// <param name="HasSync">双方向同期を生成するか（真なら SQL Server と SQLite の両方。偽なら EF Core の版を生成する。2 つは併用できない）</param>
/// <param name="HasValueObjects">値オブジェクトを使うか</param>
/// <param name="HasInlineRuntime">ランタイムを生成物に含めるか（偽ならパッケージ参照）</param>
/// <param name="Dialect">図の方言（列の型を決める）</param>
/// <param name="Layout">出力の分け方（<see cref="FixedNameLayouts.Layouts"/> の名前。null なら名前空間が 1 つの 1 ファイル）</param>
internal sealed record FixedNameConfig(
    bool HasSync,
    bool HasValueObjects,
    bool HasInlineRuntime,
    string Dialect = DialectNames.SqlServer,
    string? Layout = null
)
{
    /// <summary>構成の全部（SQL Server の図は 3 つの選び方の組の全部で、ランタイムを含めない形が先。PostgreSQL の図は値オブジェクトの有無だけ）</summary>
    /// <remarks>
    /// 生成コードが書く型の名前は、方言でなく列の C# の型で決まる。PostgreSQL の図は、SQL Server の図に置けない型（配列と inet・cidr）の
    /// ために流す。ほかの 3 方言の図が新しい名前を書かないことは <see cref="FixedNameHiding"/> が確かめる。
    /// </remarks>
    public static IReadOnlyList<FixedNameConfig> All { get; } =
    [
        .. from inline in (bool[])[false, true]
        from sync in (bool[])[false, true]
        from valueObjects in (bool[])[true, false]
        select new FixedNameConfig(sync, valueObjects, inline),
        .. from valueObjects in (bool[])[true, false]
        select new FixedNameConfig(false, valueObjects, false, DialectNames.PostgreSql),
    ];

    /// <summary>構成の名前（行と組の Id の先頭）</summary>
    public string Name =>
        $"{(HasSync ? "Sync" : "EfCore")}{(HasValueObjects ? "Vo" : "Plain")}{(HasInlineRuntime ? "Inline" : "")}{(Dialect == DialectNames.SqlServer ? "" : $"@{Dialect}")}{(Layout is null ? "" : $"+{Layout}")}";

    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>パラメータを使う条件の形</summary>
internal enum FixedNameParameterShape
{
    /// <summary>等値の比較 1 つ</summary>
    Comparison,

    /// <summary>IN のリスト</summary>
    List,

    /// <summary>省略できるパラメータ 2 つを選択肢に持つ OR 群</summary>
    AnyOf,
}

/// <summary>名前 × 出どころの組 1 つ（構成を掛ける前）</summary>
/// <param name="Source">出どころ</param>
/// <param name="Name">名前</param>
/// <param name="Text">図に書く綴り</param>
/// <param name="IsOmittable">パラメータが「null なら条件を外す」印を持つか（パラメータの組だけ）</param>
/// <param name="HasOwnType">パラメータの型を列から借りずに書くか（パラメータの組だけ）</param>
/// <param name="Shape">パラメータを使う条件の形（パラメータの組だけ）</param>
internal sealed record FixedNameCase(
    FixedNameSource Source,
    FixedName Name,
    string Text,
    bool IsOmittable = false,
    bool HasOwnType = false,
    FixedNameParameterShape Shape = FixedNameParameterShape.Comparison
)
{
    /// <summary>組の Id（構成を除く）</summary>
    public string Id =>
        $"{Source}/{Text}{(IsOmittable ? "/omittable" : "")}{(HasOwnType ? "/own-type" : "")}{(Shape == FixedNameParameterShape.Comparison ? "" : $"/{Shape}")}";

    /// <inheritdoc />
    public override string ToString() => Id;
}

/// <summary>診断が組を名指すときの名前</summary>
/// <param name="Names">組の名前（どれか 1 つが診断の引数にあれば名指し）</param>
/// <param name="Holder">名前を集めた表（診断がこの種の表を名指すときは、これも一致しなければ別の組。表の組は null）</param>
internal sealed record FixedNameHandle(IReadOnlyList<string> Names, string? Holder);

/// <summary>名前 × 出どころの総当たりの表（組と、組から作る図）</summary>
internal static class FixedNameGrid
{
    private static readonly Lazy<
        IReadOnlyDictionary<FixedNameSource, IReadOnlyList<FixedNameCase>>
    > Cases = new(() =>
        Enum.GetValues<FixedNameSource>()
            .ToDictionary(
                source => source,
                source =>
                    (IReadOnlyList<FixedNameCase>)
                        [.. CasesFor(source).DistinctBy(entry => entry.Id, StringComparer.Ordinal)]
            )
    );

    /// <summary>名前を集める 1 つの表が受け持つ組の数</summary>
    private const int CasesPerHolder = 100;

    /// <summary>型紙の語幹の列だけを集める表の番号</summary>
    private const int StemHolder = 900;

    /// <summary>出どころに置く名前の全部</summary>
    /// <param name="source">出どころ</param>
    public static IReadOnlyList<FixedNameCase> CasesOf(FixedNameSource source) =>
        Cases.Value[source];

    /// <summary>1 つの図にまとめて流す組</summary>
    /// <param name="sheet">出どころの組</param>
    public static IReadOnlyList<FixedNameCase> CasesOf(FixedNameSheet sheet) =>
        [
            .. Enum.GetValues<FixedNameSource>()
                .SelectMany(CasesOf)
                .Where(entry => SheetOf(entry) == sheet),
        ];

    private static FixedNameSheet SheetOf(FixedNameCase entry) =>
        entry switch
        {
            { Source: FixedNameSource.Column } => FixedNameSheet.Columns,
            { Source: FixedNameSource.ResultType or FixedNameSource.ResultField } =>
                FixedNameSheet.Queries,
            { Source: FixedNameSource.Parameter, IsOmittable: false, HasOwnType: false } =>
                FixedNameSheet.Queries,
            { Source: FixedNameSource.Parameter } => FixedNameSheet.OmittableQueries,
            _ => FixedNameSheet.Tables,
        };

    /// <summary>同じ型の名前を必ず作り合う表の綴りを、別の図へ分ける</summary>
    /// <remarks>
    /// 単数形と複数形の綴り（<c>file</c> と <c>files</c>）と、I の付く名前と付かない名前（<c>list</c> の契約と <c>i_list</c> の
    /// Repository がどちらも <c>IListRepository</c>）を分ける。ここで分け損ねたぶつかりは、<see cref="FixedNameRunner"/> が
    /// 見分けて次の図へ回す。
    /// </remarks>
    /// <param name="cases">組</param>
    public static IReadOnlyList<IReadOnlyList<FixedNameCase>> SplitByTable(
        IReadOnlyList<FixedNameCase> cases
    )
    {
        var sheets = new List<(Dictionary<string, string> Texts, List<FixedNameCase> Cases)>();

        foreach (var entry in cases)
        {
            var stem = entry.Text.EndsWith('s') ? entry.Text[..^1] : entry.Text;
            stem = stem.StartsWith("i_", StringComparison.Ordinal) ? stem[2..] : stem;
            var sheet = sheets.Find(candidate =>
                !HasTable(entry)
                || candidate.Texts.GetValueOrDefault(stem, entry.Text) == entry.Text
            );

            if (sheet.Cases is null)
            {
                sheet = (new(StringComparer.Ordinal), []);
                sheets.Add(sheet);
            }

            sheet.Cases.Add(entry);

            if (HasTable(entry))
            {
                sheet.Texts[stem] = entry.Text;
            }
        }

        return [.. sheets.Select(sheet => sheet.Cases)];
    }

    /// <summary>構成と組の Id（既知の失敗の範囲の名前）</summary>
    /// <param name="config">構成</param>
    /// <param name="entry">組</param>
    public static string Scope(FixedNameConfig config, FixedNameCase entry) =>
        $"{config}/{entry.Id}";

    /// <summary>生成のオプション</summary>
    /// <param name="config">構成</param>
    /// <param name="rootNamespace">ルート名前空間</param>
    public static CodeGenerationOptions Options(
        FixedNameConfig config,
        string rootNamespace = CodegenRunner.RootNamespace
    )
    {
        var options = new CodeGenerationOptions
        {
            RootNamespace = rootNamespace,
            GenerateEditModels = true,
            GenerateMappers = true,
            GenerateRepositories = true,
            RepositoryDialects = config switch
            {
                { HasSync: true } => [DialectNames.SqlServer, DialectNames.Sqlite],
                { Dialect: DialectNames.SqlServer } => [DialectNames.SqlServer],
                _ => [DialectNames.Sqlite],
            },
            GenerateInMemoryRepositories = true,
            GenerateEfCoreRepositories = !config.HasSync,
            GenerateSyncSupport = config.HasSync,
            GenerateRemoteContracts = true,
            GenerateRemoteServices = true,
            GenerateOpenApi = true,
            UseRuntimePackages = !config.HasInlineRuntime,
            GenerateValueObjects = config.HasValueObjects,
            ExcludeUnboundedBinaryColumns = true,
        };

        return config.Layout is { } layout ? FixedNameLayouts.Apply(layout, options) : options;
    }

    /// <summary>組をまとめた図と、診断が組を名指すときの名前</summary>
    /// <remarks>
    /// <para>
    /// 列・ナビゲーション・クエリは、出どころごとの表へ集める。綴りの同じ表は 1 つだけ置き、表とナビゲーションの組が共有する。
    /// </para>
    /// <para>
    /// 型紙の語幹の列（<c>try_get_stored</c>）は、名前そのものの列（<c>try_get_stored_value</c>）と別の表に置く。同じ表に並べると、
    /// 名前そのものの列が型を隠すので、語幹の値オブジェクトを固定のメンバーが隠す誤りが見えない。
    /// </para>
    /// </remarks>
    /// <param name="cases">組</param>
    /// <param name="dialect">図の方言</param>
    public static (ErDiagram Diagram, IReadOnlyList<FixedNameHandle> Handles) Diagram(
        IReadOnlyList<FixedNameCase> cases,
        string dialect
    )
    {
        var diagram = FixedNameContext.Create(dialect);
        var holders = new Dictionary<string, Entity>(StringComparer.Ordinal);
        var tables = new Dictionary<string, Entity>(StringComparer.Ordinal);
        var handles = new List<FixedNameHandle>();

        Entity Named(string name)
        {
            if (!tables.TryGetValue(name, out var table))
            {
                table = new Entity { TableName = name };
                FixedNameContext.AddColumn(table, "zid", "int", isKey: true);
                FixedNameContext.AddColumn(
                    table,
                    "znote",
                    FixedNameContext.TypeText(dialect, "string"),
                    isNullable: true
                );
                tables.Add(name, table);
                diagram.Entities.Add(table);
            }

            return table;
        }

        // 1 つのクラスのメンバーが増えすぎるとコンパイルが遅いので、決まった数ごとに表を分ける
        Entity Holder(FixedNameSource source, int index)
        {
            var name =
                $"{HolderOf(source)}{(IsStem(cases[index]) ? StemHolder : index / CasesPerHolder)}x";

            if (!holders.TryGetValue(name, out var holder))
            {
                holder = FixedNameContext.AddHolder(diagram, name);
                holders.Add(name, holder);
            }

            return holder;
        }

        Column Link(Entity table, string name) =>
            FixedNameContext.AddColumn(table, name, "int", isNullable: true);

        for (var index = 0; index < cases.Count; index++)
        {
            var entry = cases[index];
            var number = index.ToString(CultureInfo.InvariantCulture);

            switch (entry.Source)
            {
                case FixedNameSource.Column:
                {
                    var holder = Holder(entry.Source, index);
                    Link(holder, entry.Text);
                    handles.Add(new([entry.Text], holder.TableName));
                    break;
                }
                case FixedNameSource.Table:
                    Named(entry.Text);
                    handles.Add(new([entry.Text], null));
                    break;
                case FixedNameSource.ParentNavigation:
                {
                    var (named, holder) = (Named(entry.Text), Holder(entry.Source, index));
                    FixedNameContext.Relate(
                        diagram,
                        named,
                        named.Columns[0],
                        holder,
                        Link(holder, $"zlink{number}"),
                        RelationshipType.OneToMany
                    );
                    handles.Add(new([entry.Text, entry.Name.Identifier], holder.TableName));
                    break;
                }
                case FixedNameSource.ChildCollection:
                case FixedNameSource.SingleChild:
                {
                    var (named, holder) = (Named(entry.Text), Holder(entry.Source, index));
                    FixedNameContext.Relate(
                        diagram,
                        holder,
                        holder.Columns[0],
                        named,
                        Link(named, $"zlink{number}"),
                        entry.Source == FixedNameSource.SingleChild
                            ? RelationshipType.OneToOne
                            : RelationshipType.OneToMany
                    );
                    handles.Add(new([entry.Text, entry.Name.Identifier], holder.TableName));
                    break;
                }
                default:
                {
                    var name = $"query{number}x";
                    diagram.Queries.Add(Query(entry, Holder(entry.Source, index), name));
                    handles.Add(new([name], null));
                    break;
                }
            }
        }

        return (diagram, handles);
    }

    /// <summary>型紙の語幹を綴りに持つ列か（現れてほしい識別子は、プロパティでなく派生名）</summary>
    /// <param name="entry">組</param>
    private static bool IsStem(FixedNameCase entry) =>
        entry is { Source: FixedNameSource.Column, Name.RawText: null }
        && entry.Text != FixedNameLevels.Snake(entry.Name.Identifier);

    /// <summary>名前の付いた表を置く組か（表と、ナビゲーションの相手の表）</summary>
    /// <param name="entry">組</param>
    public static bool HasTable(FixedNameCase entry) =>
        entry.Source
            is FixedNameSource.Table
                or FixedNameSource.ParentNavigation
                or FixedNameSource.ChildCollection
                or FixedNameSource.SingleChild;

    /// <summary>同じ表のほかの名前の結果まで変える列かナビゲーションか（表示名の仕組みを省かせるので、ほかの名前と同じ表に並べない）</summary>
    /// <param name="entry">組</param>
    public static bool ChangesTableShape(FixedNameCase entry) =>
        entry is { Source: FixedNameSource.Column, Text: "display_name" or "get_display_name" }
        || FixedNameRefusals.IsMemberOfHolder(entry) && entry.Name.Identifier == "GetDisplayName";

    /// <summary>名前を集める表の名前の前置き（後ろに番号と x が付く。表の組は null）</summary>
    /// <param name="source">出どころ</param>
    public static string? HolderOf(FixedNameSource source) =>
        source switch
        {
            FixedNameSource.Column => "zcolumned",
            FixedNameSource.ParentNavigation => "zreferring",
            FixedNameSource.ChildCollection => "zcollecting",
            FixedNameSource.SingleChild => "zpairing",
            FixedNameSource.Parameter
            or FixedNameSource.ResultType
            or FixedNameSource.ResultField => "zasking",
            _ => null,
        };

    private static QueryDefinition Query(FixedNameCase entry, Entity table, string name)
    {
        var code = table.Columns.First(column => column.Name == FixedNameContext.CodeColumn);
        var query = new QueryDefinition { EntityId = table.Id, Name = name };

        if (entry.Source is FixedNameSource.ResultType or FixedNameSource.ResultField)
        {
            var isField = entry.Source == FixedNameSource.ResultField;
            query.Returns = QueryReturnShape.Projection;
            query.ResultTypeName = isField ? $"Zresult{name["query".Length..^1]}X" : entry.Text;
            query.Fields.Add(
                new ProjectionField
                {
                    Name = isField ? entry.Text : "Zfield",
                    SourceColumnId = code.Id,
                }
            );
            return query;
        }

        query.Returns = QueryReturnShape.List;
        query.Condition = entry.Shape switch
        {
            FixedNameParameterShape.List => $"{FixedNameContext.CodeColumn} IN @{entry.Text}",
            FixedNameParameterShape.AnyOf =>
                $"({FixedNameContext.CodeColumn} = @{entry.Text} OR {FixedNameContext.CodeColumn} = @zother)",
            _ => $"{FixedNameContext.CodeColumn} = @{entry.Text}",
        };
        query.Parameters.Add(
            new QueryParameter
            {
                Name = entry.Text,
                SourceColumnId = entry.HasOwnType ? null : code.Id,
                Type = entry.HasOwnType ? "string(20)" : null,
                IsList = entry.Shape == FixedNameParameterShape.List,
                OmitWhen = entry.IsOmittable
                    ? QueryParameterOmission.WhenNull
                    : QueryParameterOmission.Never,
            }
        );

        if (entry.Shape == FixedNameParameterShape.AnyOf)
        {
            query.Parameters.Add(
                new QueryParameter
                {
                    Name = "zother",
                    Type = "string(20)",
                    OmitWhen = QueryParameterOmission.WhenNull,
                }
            );
        }

        return query;
    }

    private static IEnumerable<FixedNameCase> CasesFor(FixedNameSource source)
    {
        foreach (var name in FixedNameLevels.Names)
        {
            foreach (
                var text in TextsOf(source, name)
                    .Where(text => !FixedNameContext.OwnNames(source).Contains(text))
            )
            {
                yield return new FixedNameCase(source, name, text);

                if (source != FixedNameSource.Parameter)
                {
                    continue;
                }

                yield return new FixedNameCase(
                    source,
                    name,
                    text,
                    IsOmittable: true,
                    HasOwnType: true
                );

                // 列から決まる名前は、印と型の片方だけの形と、リスト・OR 群の形も置く（条件の式の組み立てが、印・型の出どころ・
                // 列の名前・条件の形の 4 つで分かれる）
                if (name.Group == FixedNameGroup.FromDiagram)
                {
                    yield return new FixedNameCase(source, name, text, IsOmittable: true);
                    yield return new FixedNameCase(source, name, text, HasOwnType: true);

                    foreach (
                        var shape in (FixedNameParameterShape[])
                            [FixedNameParameterShape.List, FixedNameParameterShape.AnyOf]
                    )
                    {
                        yield return new FixedNameCase(
                            source,
                            name,
                            text,
                            IsOmittable: true,
                            HasOwnType: true,
                            Shape: shape
                        );
                    }
                }
            }
        }
    }

    /// <summary>名前がその出どころで現れるように図へ書く綴り（どう書いても現れなければ空）</summary>
    private static IEnumerable<string> TextsOf(FixedNameSource source, FixedName name)
    {
        switch (source)
        {
            case FixedNameSource.Column:
                return name.RawText is { } rawColumn
                    ? [rawColumn]
                    :
                    [
                        FixedNameLevels.Snake(name.Identifier),
                        .. StemsOf(name.Identifier, FixedNameLevels.ColumnTemplates),
                    ];
            case FixedNameSource.Table:
                return name.RawText is { } rawTable
                    ? [rawTable]
                    :
                    [
                        TableNamed(name.Identifier, plural: false)
                            ?? FixedNameLevels.Snake(name.Identifier),
                        .. StemsOf(name.Identifier, FixedNameLevels.TableTemplates),
                    ];
            case FixedNameSource.Parameter:
                return name.RawText is { } rawParameter
                    ? [rawParameter]
                    :
                    [
                        name.Identifier,
                        char.ToLowerInvariant(name.Identifier[0]) + name.Identifier[1..],
                    ];
            case FixedNameSource.ResultType:
            case FixedNameSource.ResultField:
                return [name.RawText ?? name.Identifier];
            default:
                return
                    name.RawText is null
                    && TableNamed(name.Identifier, source == FixedNameSource.ChildCollection)
                        is { } table
                    ? [table]
                    : [];
        }
    }

    private static IEnumerable<string> StemsOf(
        string identifier,
        IReadOnlyList<string> templates
    ) =>
        templates
            .Select(template => FixedNameLevels.StemOf(identifier, template))
            .OfType<string>()
            .Select(FixedNameLevels.Snake);

    /// <summary>単数形（複数形）がこの識別子になる表の名前（英語の簡易な規則で作れない識別子は null）</summary>
    /// <remarks>
    /// 単数形は末尾の s を落とすので、s 1 つか ie で終わる識別子は単数形にならない。複数形は必ず s で終わり、末尾の y を ies に変えるので、
    /// s で終わらない識別子と ys で終わる識別子は複数形にならない。
    /// </remarks>
    private static string? TableNamed(string identifier, bool plural)
    {
        var text = FixedNameLevels.Snake(identifier);

        if (plural)
        {
            return
                text.EndsWith('s')
                && !text.EndsWith("ys", StringComparison.Ordinal)
                && text.Length > 1
                ? text
                : null;
        }

        if (text.EndsWith("ss", StringComparison.Ordinal))
        {
            return text;
        }

        return text.EndsWith('s') || text.EndsWith("ie", StringComparison.Ordinal)
            ? null
            : text + "s";
    }
}
