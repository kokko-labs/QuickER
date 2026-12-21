using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using QuickER.Tests.Docs;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>照合の表：ClassDiagrams（docs のクラス図の類・矢印・注記を、ランタイムと生成フィクスチャの型と照らす）</summary>
/// <remarks>
/// <para>
/// 図ごとに、継承・実装の矢印（正本＝描いた類どうしの型の直接の関係）・本物のランタイムのアセンブリの矢印・フィクスチャごとの一致・
/// 類の名前と注記・制約とプロパティの矢印とメンバー・英日の図の一致の 6 行を持つ。
/// 正本はどれも型の反射から求め、図の書いた注記では引かない（注記を書き換えると引く型が変わって食い違いが隠れるため）。
/// </para>
/// <para>
/// 自己検査の行は、合成の図で読み取りの誤りを名指しすることと、実際の図を少しずつ壊した写しで、どの照合が食い違いを出すかを確かめる。
/// </para>
/// </remarks>
internal static partial class ParityRows
{
    private static IEnumerable<ParityRow> ClassDiagrams() =>
        [
            .. ClassDiagramDocs.Entries.SelectMany(ClassDiagramRows),
            new(
                "class-diagram-markers",
                "docs のクラス図の目印（<!-- class-diagram: 名前 -->）は登録とちょうど一致する（登録の無い図は照合されず、"
                    + "目印の消えた図は読み取りが失敗する）",
                ParityCompare.Multiset,
                ClassDiagramDocs.RegisteredMarkers,
                ClassDiagramDocs.FoundMarkers
            )
            {
                MinimumCanon = 6,
            },
            new(
                "class-diagram-parse-probe",
                "自己検査の行：合成の図で、右向きの矢印・継承と実装のラベル・制約とプロパティのラベルの欠け・宣言されていない類・"
                    + "同じ Id の 2 回の宣言・同じ型の 2 つの類・知らない注記・1 行目の欠け・閉じの欠けを名指しし、正しい形を通す",
                ParityCompare.Sequence,
                () => ClassDiagramProbes.ParseExpected,
                ClassDiagramProbes.ParseActual
            )
            {
                MinimumCanon = 10,
            },
            new(
                "class-diagram-compare-probe",
                "自己検査の行：実際の図を少しずつ壊した写し（矢印の向き・種類・欠け・類の改名・型引数の名前・注記・ランタイムの矢印・"
                    + "メンバー・制約・プロパティ）を、決めた照合だけが名指しし、壊していない図はどの照合も通す",
                ParityCompare.Sequence,
                () => ClassDiagramProbes.CompareExpected,
                ClassDiagramProbes.CompareActual
            )
            {
                MinimumCanon = 11,
            },
        ];

    private static IEnumerable<ParityRow> ClassDiagramRows(ClassDiagramEntry entry) =>
        [
            new(
                $"class-diagram-{entry.Name}-edges",
                $"docs の図 {entry.Name} の継承（<|--）と実装（<|..）の矢印は、描いた類どうしの型の直接の関係とちょうど一致する"
                    + "（正本はランタイムとフィクスチャの型の和。描いていない型を挟む関係・.NET の型から出る関係は数えない）",
                ParityCompare.Multiset,
                () => ClassDiagramDocs.Analysis(entry).CodeEdges,
                () => ClassDiagramDocs.Analysis(entry).DrawnEdges
            )
            {
                MinimumCanon = entry.Edges,
            },
            new(
                $"class-diagram-{entry.Name}-runtime-edges",
                $"docs の図 {entry.Name} の、両端がランタイムか .NET の型の矢印は、本物のランタイムのパッケージの型の関係と一致する",
                ParityCompare.Multiset,
                () => ClassDiagramDocs.Analysis(entry).RuntimeCodeEdges,
                () => ClassDiagramDocs.Analysis(entry).RuntimeDrawnEdges
            )
            {
                MinimumCanon = entry.RuntimeEdges,
            },
            new(
                $"class-diagram-{entry.Name}-uniform",
                $"docs の図 {entry.Name} のランタイムと拡張面の類は、その型を宣言するどのフィクスチャ・ランタイムのパッケージでも、"
                    + "描いた類への関係が同じ（和の正本が、一部のフィクスチャにしか無い関係を図に許さない。描いていない型は見ないので、"
                    + "フィクスチャに型が増えても変わらない）",
                ParityCompare.Multiset,
                () => ClassDiagramDocs.Analysis(entry).UniformCanon,
                () => ClassDiagramDocs.Analysis(entry).UniformCopy
            )
            {
                MinimumCanon = entry.Uniform,
            },
            new(
                $"class-diagram-{entry.Name}-nodes",
                $"docs の図 {entry.Name} の類は、名前と型引数の名前と注記が型と一致する（注記は、ランタイムのパッケージにある型が runtime、"
                    + "Core を継ぐ抽象クラス・インターフェイスと、拡張面を継ぐ抽象クラスが extension、ほかが generated、.NET の型は注記なし）",
                ParityCompare.Multiset,
                () => ClassDiagramDocs.Analysis(entry).CodeNodes,
                () => ClassDiagramDocs.Analysis(entry).DrawnNodes
            )
            {
                MinimumCanon = entry.Nodes,
            },
            new(
                $"class-diagram-{entry.Name}-constraints-and-members",
                $"docs の図 {entry.Name} の制約の矢印（<..）・プロパティの矢印（<--）・メンバーは、型の型引数の制約・宣言した公開のプロパティ・"
                    + "宣言したメソッドにある（明示的な実装は最後の . の後ろの名前で比べる）",
                ParityCompare.CopyWithinCanon,
                () => ClassDiagramDocs.Analysis(entry).CodeDetails,
                () => ClassDiagramDocs.Analysis(entry).DrawnDetails
            )
            {
                MinimumCanon = 10,
            },
            new(
                $"class-diagram-{entry.Name}-ja-matches-en",
                $"docs の図 {entry.Name} は、英語版と日本語版で同じ行を持つ（図のテキストは対訳しない）",
                ParityCompare.Sequence,
                () => ClassDiagramDocs.Block(entry.EnglishFile, entry.Name),
                () => ClassDiagramDocs.Block(entry.JapaneseFile, entry.Name)
            )
            {
                MinimumCanon = 20,
            },
        ];
}

/// <summary>docs のクラス図 1 枚の登録</summary>
/// <param name="Name">目印の名前</param>
/// <param name="EnglishFile">英語版の docs（リポジトリのルートからのパス）</param>
/// <param name="JapaneseFile">日本語版の docs</param>
/// <param name="Fixture">テーブルごとの型（注記 generated）を引くフィクスチャの名前空間</param>
/// <param name="Edges">継承と実装の矢印の数の下限</param>
/// <param name="RuntimeEdges">両端がランタイムか .NET の型の矢印の数の下限</param>
/// <param name="Uniform">フィクスチャごとの関係の数の下限</param>
/// <param name="Nodes">類の数の下限</param>
internal sealed record ClassDiagramEntry(
    string Name,
    string EnglishFile,
    string JapaneseFile,
    string Fixture,
    int Edges,
    int RuntimeEdges,
    int Uniform,
    int Nodes
);

/// <summary>docs のクラス図の登録と、図の読み取りと型との照合</summary>
/// <remarks>
/// <para>
/// 類の型は名前と型引数の数で引く。.NET の型は決めた 4 つだけ、ランタイムの型は 7 つのランタイムのパッケージで 1 つだけ、
/// それ以外はテストのアセンブリの <c>QuickER.Tests.Generated</c> で始まる名前空間（フィクスチャ）から引く。
/// フィクスチャは名前空間の先頭 3 語でまとめ、ランタイムと拡張面の類はその型を宣言するフィクスチャの全部を、
/// テーブルごとの類は登録のフィクスチャだけを見る。
/// </para>
/// <para>
/// 型の直接の関係は、基底の型と、直接のインターフェイス（基底の型のインターフェイスと、ほかの直接のインターフェイスが継ぐものを除いたもの）。
/// クラスからインターフェイスへの関係は実装（<c>&lt;|..</c>）、ほかは継承（<c>&lt;|--</c>）。.NET の型から出る関係は図の外なので数えない。
/// </para>
/// </remarks>
internal static class ClassDiagramDocs
{
    private const string EnglishFile = "docs/code-generation-extending.md";
    private const string JapaneseFile = "docs/code-generation-extending.ja.md";
    private const string FixturePrefix = "QuickER.Tests.Generated";
    private const string RuntimeGroup = "runtime";

    /// <summary>登録した図</summary>
    internal static readonly ClassDiagramEntry[] Entries =
    [
        new(
            "value-objects",
            EnglishFile,
            JapaneseFile,
            "QuickER.Tests.GeneratedFixture",
            Edges: 15,
            RuntimeEdges: 3,
            Uniform: 200,
            Nodes: 14
        ),
        new(
            "entity-edit-model-mapper",
            EnglishFile,
            JapaneseFile,
            "QuickER.Tests.GeneratedFixture",
            Edges: 14,
            RuntimeEdges: 5,
            Uniform: 120,
            Nodes: 17
        ),
        new(
            "repositories",
            EnglishFile,
            JapaneseFile,
            "QuickER.Tests.GeneratedBackendParityFixture",
            Edges: 21,
            RuntimeEdges: 6,
            Uniform: 150,
            Nodes: 18
        ),
    ];

    private static readonly Type[] BclTypes =
    [
        typeof(INotifyPropertyChanged),
        typeof(INotifyDataErrorInfo),
        typeof(IEditableObject),
        typeof(ObservableCollection<>),
    ];

    private static readonly Assembly[] RuntimeAssemblies =
    [
        typeof(global::QuickER.Runtime.NavigationReferenceAttribute).Assembly,
        typeof(global::QuickER.Runtime.SqlServer.SqlConnectionFactory).Assembly,
        typeof(global::QuickER.Runtime.Sqlite.SqlConnectionFactory).Assembly,
        typeof(global::QuickER.Runtime.EntityFrameworkCore.EntitySaveMetadata).Assembly,
        typeof(global::QuickER.Runtime.InMemory.EntitySaveMetadata).Assembly,
        typeof(global::QuickER.Runtime.AspNetCore.RemoteServerEngine).Assembly,
        typeof(global::QuickER.Runtime.Sync.SyncEngine).Assembly,
    ];

    private static readonly Lazy<TypeIndex> LazyIndex = new(BuildIndex);

    private static readonly ConditionalWeakTable<ClassDiagramEntry, ClassDiagramAnalysis> Analyses =
        new();

    private static readonly Regex MarkerLine = new(
        @"^<!-- class-diagram: ([a-z0-9-]+) -->$",
        RegexOptions.CultureInvariant
    );

    /// <summary>登録の目印（「ファイル#名前」）</summary>
    internal static IReadOnlyList<string> RegisteredMarkers() =>
        [
            .. Entries.SelectMany(entry =>
                new[] { $"{entry.EnglishFile}#{entry.Name}", $"{entry.JapaneseFile}#{entry.Name}" }
            ),
        ];

    /// <summary>docs の Markdown で見つけた目印（「ファイル#名前」）</summary>
    internal static IReadOnlyList<string> FoundMarkers()
    {
        var docs = Path.Combine(LicenseDocumentParityTests.Root, "docs");

        return
        [
            .. Directory
                .EnumerateFiles(docs, "*.md", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal)
                .SelectMany(path =>
                    File.ReadAllLines(path, Encoding.UTF8)
                        .Select(line => MarkerLine.Match(line))
                        .Where(match => match.Success)
                        .Select(match =>
                            $"{Path.GetRelativePath(LicenseDocumentParityTests.Root, path).Replace('\\', '/')}#{match.Groups[1].Value}"
                        )
                ),
        ];
    }

    /// <summary>docs の図のブロックの行（目印の次の <c>```mermaid</c> から閉じの <c>```</c> の前まで）</summary>
    internal static IReadOnlyList<string> Block(string file, string name) =>
        BlockOf(
            File.ReadAllText(Path.Combine(LicenseDocumentParityTests.Root, file), Encoding.UTF8),
            file,
            name
        );

    /// <summary>本文の中の図のブロックの行（目印がちょうど 1 つ無い・ブロックが無いときは例外）</summary>
    internal static IReadOnlyList<string> BlockOf(string text, string file, string name)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var marker = $"<!-- class-diagram: {name} -->";
        var markers = lines
            .Select((line, index) => (line, index))
            .Where(item => item.line == marker)
            .Select(item => item.index)
            .ToList();

        if (markers.Count != 1)
        {
            throw new InvalidOperationException(
                $"{file} に目印「{marker}」が {markers.Count} 個ある（ちょうど 1 個にする）"
            );
        }

        var start = markers[0] + 1;

        if (start >= lines.Length || lines[start] != "```mermaid")
        {
            throw new InvalidOperationException(
                $"{file}:{start + 1} 目印「{marker}」の次の行が ```mermaid でない"
            );
        }

        var end = Array.IndexOf(lines, "```", start + 1);

        if (end < 0)
        {
            throw new InvalidOperationException(
                $"{file}:{start + 1} 図のブロックの閉じの ``` が無い"
            );
        }

        return lines[(start + 1)..end];
    }

    /// <summary>登録した図の英語版の照合（読み取りは 1 回だけ）</summary>
    internal static ClassDiagramAnalysis Analysis(ClassDiagramEntry entry) =>
        Analyses.GetValue(
            entry,
            key => Analyze(key, ClassDiagramParser.Parse(Block(key.EnglishFile, key.Name)))
        );

    /// <summary>図を型と照らす</summary>
    internal static ClassDiagramAnalysis Analyze(ClassDiagramEntry entry, ClassDiagram diagram)
    {
        var index = LazyIndex.Value;
        var resolved = diagram.Nodes.ToDictionary(
            node => node.Id,
            node => Resolve(index, entry, node)
        );
        var nodeOf = new Dictionary<Type, string>();

        foreach (var (id, node) in resolved)
        {
            foreach (var (type, _) in node.Types)
            {
                nodeOf[type] = id;
            }
        }

        var groupsOf = resolved.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Types.Select(item => item.Group).ToHashSet(StringComparer.Ordinal)
        );
        var edges = new List<(string Source, string Group, string Target, string Text)>();

        foreach (var (id, node) in resolved)
        {
            if (node.Kind is NodeKind.Bcl or NodeKind.Unresolved)
            {
                continue;
            }

            foreach (var (type, group) in node.Types)
            {
                foreach (var target in DirectRelations(type))
                {
                    if (nodeOf.TryGetValue(Definition(target), out var targetId))
                    {
                        var arrow = !type.IsInterface && target.IsInterface ? "<|.." : "<|--";
                        edges.Add((id, group, targetId, $"{targetId} {arrow} {id}"));
                    }
                }
            }
        }

        var codeEdges = edges.Select(edge => edge.Text).Distinct(StringComparer.Ordinal).ToList();
        var hierarchy = diagram.Relations.Where(relation => relation.IsHierarchy).ToList();
        bool IsRuntimeSide(string id) => resolved[id].Kind is NodeKind.Runtime or NodeKind.Bcl;
        var uniformCanon = new List<string>();
        var uniformCopy = new List<string>();

        foreach (var (id, node) in resolved)
        {
            if (node.Kind is not (NodeKind.Runtime or NodeKind.Extension))
            {
                continue;
            }

            var union = edges
                .Where(edge => edge.Source == id)
                .Select(edge => (edge.Target, edge.Text))
                .Distinct()
                .ToList();

            foreach (var group in groupsOf[id])
            {
                uniformCanon.AddRange(
                    union
                        .Where(edge =>
                            resolved[edge.Target].Kind == NodeKind.Bcl
                            || groupsOf[edge.Target].Contains(group)
                        )
                        .Select(edge => $"{group}: {edge.Text}")
                );
                uniformCopy.AddRange(
                    edges
                        .Where(edge => edge.Source == id && edge.Group == group)
                        .Select(edge => $"{group}: {edge.Text}")
                );
            }
        }

        return new(
            CodeEdges: codeEdges,
            DrawnEdges: [.. hierarchy.Select(relation => relation.Text)],
            RuntimeCodeEdges:
            [
                .. edges
                    .Where(edge => edge.Group == RuntimeGroup)
                    .Select(edge => edge.Text)
                    .Distinct(StringComparer.Ordinal),
            ],
            RuntimeDrawnEdges:
            [
                .. hierarchy
                    .Where(relation =>
                        IsRuntimeSide(relation.Source) && IsRuntimeSide(relation.Target)
                    )
                    .Select(relation => relation.Text),
            ],
            UniformCanon: uniformCanon,
            UniformCopy: uniformCopy,
            CodeNodes: [.. diagram.Nodes.Select(node => resolved[node.Id].Describe(node))],
            DrawnNodes: [.. diagram.Nodes.Select(node => Describe(node.Display, node.Stereotype))],
            CodeDetails: [.. CodeDetails(resolved, nodeOf)],
            DrawnDetails:
            [
                .. diagram
                    .Relations.Where(relation => !relation.IsHierarchy)
                    .Select(relation => relation.Text),
                .. diagram.Nodes.SelectMany(node =>
                    node.Members.Select(member => $"{node.Id} member {member}")
                ),
            ]
        );
    }

    private static IEnumerable<string> CodeDetails(
        Dictionary<string, ResolvedNode> resolved,
        Dictionary<Type, string> nodeOf
    )
    {
        var result = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (id, node) in resolved)
        {
            foreach (var (type, _) in node.Types)
            {
                foreach (
                    var parameter in type.IsGenericTypeDefinition ? type.GetGenericArguments() : []
                )
                {
                    foreach (var constraint in parameter.GetGenericParameterConstraints())
                    {
                        if (nodeOf.TryGetValue(Definition(constraint), out var target))
                        {
                            result.Add($"{target} <.. {id} : {parameter.Name}");
                        }
                    }
                }

                const BindingFlags declared =
                    BindingFlags.DeclaredOnly
                    | BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.Instance
                    | BindingFlags.Static;

                foreach (var property in type.GetProperties(declared))
                {
                    if (
                        property.GetMethod?.IsPublic == true
                        && nodeOf.TryGetValue(Definition(property.PropertyType), out var target)
                    )
                    {
                        result.Add($"{target} <-- {id} : {property.Name}");
                    }
                }

                foreach (var method in type.GetMethods(declared))
                {
                    if (!method.IsSpecialName && !method.Name.StartsWith('<'))
                    {
                        result.Add($"{id} member {FormatMethod(method)}");
                    }
                }
            }
        }

        return result.Order(StringComparer.Ordinal);
    }

    private static string FormatMethod(MethodInfo method)
    {
        var name = method.Name[(method.Name.LastIndexOf('.') + 1)..];
        var parameters = string.Join(
            ", ",
            method.GetParameters().Select(parameter => parameter.Name)
        );
        var returns = method.ReturnType == typeof(void) ? "" : " " + DisplayName(method.ReturnType);

        return $"{name}({parameters}){(method.IsStatic ? "$" : "")}{returns}";
    }

    private static string DisplayName(Type type) =>
        type.IsGenericParameter ? type.Name : BareName(type);

    /// <summary>型の直接の関係（基底の型と直接のインターフェイス）</summary>
    private static IEnumerable<Type> DirectRelations(Type type)
    {
        var interfaces = type.GetInterfaces().ToHashSet();

        if (type.BaseType is { } baseType)
        {
            if (baseType != typeof(object))
            {
                yield return baseType;
            }

            interfaces.ExceptWith(baseType.GetInterfaces());
        }

        foreach (var candidate in interfaces)
        {
            if (
                !interfaces.Any(other =>
                    other != candidate && other.GetInterfaces().Contains(candidate)
                )
            )
            {
                yield return candidate;
            }
        }
    }

    private static Type Definition(Type type) =>
        type.IsGenericType && !type.IsGenericTypeDefinition
            ? type.GetGenericTypeDefinition()
            : type;

    private static string BareName(Type type)
    {
        var tick = type.Name.IndexOf('`', StringComparison.Ordinal);

        return tick < 0 ? type.Name : type.Name[..tick];
    }

    private static int Arity(Type type) =>
        type.IsGenericTypeDefinition ? type.GetGenericArguments().Length : 0;

    private static string Key(string name, int arity) => $"{name}`{arity}";

    private static string Describe(string display, string? stereotype) =>
        stereotype is null ? display : $"{display} <<{stereotype}>>";

    private static ResolvedNode Resolve(
        TypeIndex index,
        ClassDiagramEntry entry,
        ClassDiagramNode node
    )
    {
        var key = Key(node.Name, node.TypeParameters.Count);
        var bcl = BclTypes.Where(type => Key(BareName(type), Arity(type)) == key).ToList();

        if (bcl.Count == 1)
        {
            return new(NodeKind.Bcl, [(bcl[0], "bcl")]);
        }

        var fixtures = index.Fixtures.GetValueOrDefault(key) ?? [];

        if (index.Runtime.TryGetValue(key, out var runtime))
        {
            if (runtime.Count != 1)
            {
                throw new InvalidOperationException(
                    $"ランタイムのパッケージに {node.Display} が {runtime.Count} 個ある（類の型が決まらない）"
                );
            }

            return new(NodeKind.Runtime, [(runtime[0], RuntimeGroup), .. fixtures]);
        }

        if (fixtures.Count == 0)
        {
            return new(NodeKind.Unresolved, []);
        }

        if (fixtures.All(item => IsExtension(item.Type)))
        {
            return new(NodeKind.Extension, fixtures);
        }

        var own = fixtures.Where(item => item.Group == entry.Fixture).ToList();

        if (own.Count > 1)
        {
            throw new InvalidOperationException(
                $"フィクスチャ {entry.Fixture} に {node.Display} が {own.Count} 個ある（類の型が決まらない）"
            );
        }

        return own.Count == 0 ? new(NodeKind.Unresolved, []) : new(NodeKind.Generated, own);
    }

    /// <summary>拡張面の型か（抽象クラスかインターフェイスで、直接の基底か直接のインターフェイスが同じ名前の Core の型か、クラスの直接の基底が拡張面の型）</summary>
    private static bool IsExtension(Type type)
    {
        if (!type.IsInterface && !type.IsAbstract)
        {
            return false;
        }

        var core = Key(BareName(type) + "Core", Arity(type));

        if (
            DirectRelations(type)
                .Any(relation =>
                    Key(BareName(relation), relation.GetGenericArguments().Length) == core
                )
        )
        {
            return true;
        }

        return !type.IsInterface
            && type.BaseType is { } baseType
            && IsExtension(Definition(baseType));
    }

    private static TypeIndex BuildIndex()
    {
        var runtime = RuntimeAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type =>
                !type.IsNested
                && type.Namespace?.StartsWith("QuickER.Runtime", StringComparison.Ordinal) == true
            )
            .GroupBy(type => Key(BareName(type), Arity(type)), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<Type>)[.. group],
                StringComparer.Ordinal
            );
        var fixtures = typeof(ClassDiagramDocs)
            .Assembly.GetTypes()
            .Where(type =>
                !type.IsNested
                && type.Namespace?.StartsWith(FixturePrefix, StringComparison.Ordinal) == true
            )
            .GroupBy(type => Key(BareName(type), Arity(type)), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                    (IReadOnlyList<(Type Type, string Group)>)
                        [
                            .. group
                                .Select(type =>
                                    (type, string.Join('.', type.Namespace!.Split('.').Take(3)))
                                )
                                .OrderBy(item => item.Item2, StringComparer.Ordinal),
                        ],
                StringComparer.Ordinal
            );

        return new(runtime, fixtures);
    }

    private sealed record TypeIndex(
        IReadOnlyDictionary<string, IReadOnlyList<Type>> Runtime,
        IReadOnlyDictionary<string, IReadOnlyList<(Type Type, string Group)>> Fixtures
    );

    private enum NodeKind
    {
        Unresolved,
        Bcl,
        Runtime,
        Extension,
        Generated,
    }

    private sealed record ResolvedNode(
        NodeKind Kind,
        IReadOnlyList<(Type Type, string Group)> Types
    )
    {
        /// <summary>型から求めた類の名指し（解決できない類は「unresolved: 図の名前」）</summary>
        public string Describe(ClassDiagramNode node)
        {
            if (Kind == NodeKind.Unresolved)
            {
                return $"unresolved: {node.Display}";
            }

            var type = Types[0].Type;
            var parameters = type.IsGenericTypeDefinition ? type.GetGenericArguments() : [];
            var display =
                parameters.Length == 0
                    ? BareName(type)
                    : $"{BareName(type)}<{string.Join(", ", parameters.Select(parameter => parameter.Name))}>";
            var stereotype = Kind switch
            {
                NodeKind.Runtime => "runtime",
                NodeKind.Extension => "extension",
                NodeKind.Generated => "generated",
                _ => null,
            };

            return ClassDiagramDocs.Describe(display, stereotype);
        }
    }
}

/// <summary>図 1 枚の照合の正本と写し</summary>
/// <param name="CodeEdges">型の継承と実装の関係</param>
/// <param name="DrawnEdges">図の継承と実装の矢印</param>
/// <param name="RuntimeCodeEdges">本物のランタイムのパッケージの型の関係</param>
/// <param name="RuntimeDrawnEdges">図の、両端がランタイムか .NET の型の矢印</param>
/// <param name="UniformCanon">フィクスチャごとに期待する関係（和を、そのフィクスチャにある類へ絞ったもの）</param>
/// <param name="UniformCopy">フィクスチャごとの実際の関係</param>
/// <param name="CodeNodes">型から求めた類の名前と注記</param>
/// <param name="DrawnNodes">図の類の名前と注記</param>
/// <param name="CodeDetails">型の制約・プロパティ・メソッド</param>
/// <param name="DrawnDetails">図の制約とプロパティの矢印とメンバー</param>
internal sealed record ClassDiagramAnalysis(
    IReadOnlyList<string> CodeEdges,
    IReadOnlyList<string> DrawnEdges,
    IReadOnlyList<string> RuntimeCodeEdges,
    IReadOnlyList<string> RuntimeDrawnEdges,
    IReadOnlyList<string> UniformCanon,
    IReadOnlyList<string> UniformCopy,
    IReadOnlyList<string> CodeNodes,
    IReadOnlyList<string> DrawnNodes,
    IReadOnlyList<string> CodeDetails,
    IReadOnlyList<string> DrawnDetails
);

/// <summary>図の類 1 つ</summary>
/// <param name="Id">図の Id</param>
/// <param name="Name">型の名前（型引数を除く）</param>
/// <param name="TypeParameters">型引数の名前</param>
/// <param name="Stereotype">注記（runtime・extension・generated。.NET の型は無し）</param>
/// <param name="Members">メンバー（「名前(引数の名前)$ 戻り値」に整えたもの）</param>
internal sealed record ClassDiagramNode(
    string Id,
    string Name,
    IReadOnlyList<string> TypeParameters,
    string? Stereotype,
    IReadOnlyList<string> Members
)
{
    /// <summary>型引数つきの名前</summary>
    public string Display =>
        TypeParameters.Count == 0 ? Name : $"{Name}<{string.Join(", ", TypeParameters)}>";
}

/// <summary>図の矢印 1 本（向かう先 記号 型 [: ラベル]）</summary>
/// <param name="Target">矢印の向かう先の類の Id</param>
/// <param name="Arrow">記号（<c>&lt;|--</c>・<c>&lt;|..</c>・<c>&lt;..</c>・<c>&lt;--</c>）</param>
/// <param name="Source">矢印の出る類の Id</param>
/// <param name="Label">ラベル（制約の型引数の名前かプロパティの名前）</param>
internal sealed record ClassDiagramRelation(
    string Target,
    string Arrow,
    string Source,
    string? Label
)
{
    /// <summary>継承か実装の矢印か</summary>
    public bool IsHierarchy => Arrow is "<|--" or "<|..";

    /// <summary>図に書いた形の行</summary>
    public string Text =>
        Label is null ? $"{Target} {Arrow} {Source}" : $"{Target} {Arrow} {Source} : {Label}";
}

/// <summary>読み取ったクラス図</summary>
/// <param name="Nodes">類（宣言の順）</param>
/// <param name="Relations">矢印（書いた順）</param>
internal sealed record ClassDiagram(
    IReadOnlyList<ClassDiagramNode> Nodes,
    IReadOnlyList<ClassDiagramRelation> Relations
);

/// <summary>クラス図の読み取りの失敗（図のブロックの中の行の番号つき）</summary>
/// <param name="line">行（ブロックの中で 1 始まり）</param>
/// <param name="message">失敗の説明</param>
internal sealed class ClassDiagramFormatException(int line, string message)
    : InvalidOperationException($"クラス図の {line} 行目：{message}")
{
    /// <summary>失敗した行（ブロックの中で 1 始まり）</summary>
    public int Line { get; } = line;
}

/// <summary>docs のクラス図を、決めた形の行だけで読む</summary>
/// <remarks>
/// <para>
/// 読む行は、1 行目の <c>classDiagram</c>・<c>direction</c>・類の宣言（<c>class Id</c>・<c>class Id~A, B~</c>・
/// <c>class Id["名前#lt;A, B#gt;"]</c>。後ろに <c> {</c> で本体を開いてよい）・本体の注記とメンバー・閉じの <c>}</c>・
/// 左向きの矢印（<c>向かう先 記号 型 [: ラベル]</c>）・空行だけ。
/// 知らない行は行の番号つきの例外にする（読めない行を飛ばすと、その行の矢印が照合から黙って消える）。
/// </para>
/// <para>
/// 継承と実装の矢印はラベルを持てず、制約とプロパティの矢印はラベルが要る。
/// 宣言されていない類への矢印・同じ Id の 2 回の宣言・同じ名前と型引数の数の 2 つの類も断る。
/// </para>
/// </remarks>
internal static class ClassDiagramParser
{
    private static readonly Regex ClassLine = new(
        @"^class (\w+)(?:~([\w, ]+)~)?( \{)?$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex LabelledClassLine = new(
        @"^class (\w+)\[""([^""]+)""\]( \{)?$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex LabelName = new(
        @"^(\w+)(?:<([\w, ]+)>)?$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex StereotypeLine = new(
        @"^<<(runtime|extension|generated)>>$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex MemberLine = new(
        @"^(\w+)\(([^)]*)\)(\$)?(?: (\w+))?$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex RelationLine = new(
        @"^(\w+) (<\|--|<\|\.\.|<\.\.|<--) (\w+)(?: : (\w+))?$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex DirectionLine = new(
        @"^direction (?:TB|BT|LR|RL)$",
        RegexOptions.CultureInvariant
    );

    /// <summary>図のブロックの行を読む（読めない行は <see cref="ClassDiagramFormatException"/>）</summary>
    internal static ClassDiagram Parse(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0 || lines[0].Trim() != "classDiagram")
        {
            throw new ClassDiagramFormatException(1, "1 行目が classDiagram でない");
        }

        var nodes = new List<(ClassDiagramNode Node, int Line)>();
        var relations = new List<(ClassDiagramRelation Relation, int Line)>();
        OpenBody? open = null;
        var directionSeen = false;

        for (var index = 1; index < lines.Count; index++)
        {
            var line = lines[index].Trim();
            var number = index + 1;

            if (open is not null)
            {
                if (line == "}")
                {
                    nodes.Add((open.Build(), open.Line));
                    open = null;
                    continue;
                }

                var stereotype = StereotypeLine.Match(line);

                if (stereotype.Success)
                {
                    if (open.Stereotype is not null)
                    {
                        throw new ClassDiagramFormatException(number, "注記が 2 つある");
                    }

                    open.Stereotype = stereotype.Groups[1].Value;
                    continue;
                }

                var member = MemberLine.Match(line);

                if (!member.Success)
                {
                    throw new ClassDiagramFormatException(
                        number,
                        $"類の本体の行として読めない：{line}"
                    );
                }

                open.Members.Add(FormatMember(member));
                continue;
            }

            if (line.Length == 0)
            {
                continue;
            }

            if (DirectionLine.IsMatch(line))
            {
                if (directionSeen)
                {
                    throw new ClassDiagramFormatException(number, "direction が 2 つある");
                }

                directionSeen = true;
                continue;
            }

            if (ReadClass(line, number) is { } declared)
            {
                if (declared.OpensBody)
                {
                    open = new OpenBody(
                        declared.Id,
                        declared.Name,
                        declared.TypeParameters,
                        number
                    );
                }
                else
                {
                    nodes.Add(
                        (new(declared.Id, declared.Name, declared.TypeParameters, null, []), number)
                    );
                }

                continue;
            }

            relations.Add((ReadRelation(line, number), number));
        }

        if (open is not null)
        {
            throw new ClassDiagramFormatException(open.Line, "類の本体の閉じの } が無い");
        }

        CheckDeclarations(nodes, relations);

        return new(
            [.. nodes.Select(item => item.Node)],
            [.. relations.Select(item => item.Relation)]
        );
    }

    private static (
        string Id,
        string Name,
        IReadOnlyList<string> TypeParameters,
        bool OpensBody
    )? ReadClass(string line, int number)
    {
        var plain = ClassLine.Match(line);

        if (plain.Success)
        {
            return (
                plain.Groups[1].Value,
                plain.Groups[1].Value,
                SplitParameters(plain.Groups[2].Value),
                plain.Groups[3].Success
            );
        }

        var labelled = LabelledClassLine.Match(line);

        if (!labelled.Success)
        {
            return null;
        }

        var label = labelled
            .Groups[2]
            .Value.Replace("#lt;", "<", StringComparison.Ordinal)
            .Replace("#gt;", ">", StringComparison.Ordinal);
        var name = LabelName.Match(label);

        if (!name.Success)
        {
            throw new ClassDiagramFormatException(
                number,
                $"類のラベルが型の名前として読めない：{label}"
            );
        }

        return (
            labelled.Groups[1].Value,
            name.Groups[1].Value,
            SplitParameters(name.Groups[2].Value),
            labelled.Groups[3].Success
        );
    }

    private static ClassDiagramRelation ReadRelation(string line, int number)
    {
        var match = RelationLine.Match(line);

        if (!match.Success)
        {
            throw new ClassDiagramFormatException(
                number,
                $"行として読めない（矢印は「向かう先 記号 型 [: ラベル]」の左向きで書く）：{line}"
            );
        }

        var relation = new ClassDiagramRelation(
            match.Groups[1].Value,
            match.Groups[2].Value,
            match.Groups[3].Value,
            match.Groups[4].Success ? match.Groups[4].Value : null
        );

        if (relation.IsHierarchy && relation.Label is not null)
        {
            throw new ClassDiagramFormatException(number, "継承と実装の矢印にラベルを付けない");
        }

        if (!relation.IsHierarchy && relation.Label is null)
        {
            throw new ClassDiagramFormatException(
                number,
                "制約とプロパティの矢印には、型引数かプロパティの名前のラベルが要る"
            );
        }

        return relation;
    }

    private static void CheckDeclarations(
        List<(ClassDiagramNode Node, int Line)> nodes,
        List<(ClassDiagramRelation Relation, int Line)> relations
    )
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var types = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (node, line) in nodes.OrderBy(item => item.Line))
        {
            if (!ids.Add(node.Id))
            {
                throw new ClassDiagramFormatException(line, $"類 {node.Id} を 2 回宣言している");
            }

            if (!types.Add($"{node.Name}`{node.TypeParameters.Count}"))
            {
                throw new ClassDiagramFormatException(line, $"型 {node.Display} の類が 2 つある");
            }
        }

        foreach (var (relation, line) in relations)
        {
            foreach (var id in new[] { relation.Target, relation.Source })
            {
                if (!ids.Contains(id))
                {
                    throw new ClassDiagramFormatException(
                        line,
                        $"宣言されていない類 {id} への矢印"
                    );
                }
            }
        }
    }

    private static IReadOnlyList<string> SplitParameters(string text) =>
        text.Length == 0
            ? []
            :
            [
                .. text.Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                ),
            ];

    private static string FormatMember(Match member)
    {
        var parameters = member
            .Groups[2]
            .Value.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
            )
            .Select(parameter => parameter.Split(' ')[^1]);
        var returns = member.Groups[4].Success ? " " + member.Groups[4].Value : "";

        return $"{member.Groups[1].Value}({string.Join(", ", parameters)}){(member.Groups[3].Success ? "$" : "")}{returns}";
    }

    private sealed class OpenBody(
        string id,
        string name,
        IReadOnlyList<string> typeParameters,
        int line
    )
    {
        public int Line { get; } = line;

        public string? Stereotype { get; set; }

        public List<string> Members { get; } = [];

        public ClassDiagramNode Build() => new(id, name, typeParameters, Stereotype, Members);
    }
}

/// <summary>クラス図の照合の自己検査の入力</summary>
/// <remarks>
/// <para>
/// 読み取りの自己検査は、合成の図ごとに「名前:ok」か「名前:失敗した行」を返す。
/// 照合の自己検査は、実際の docs の図の行を 1 か所だけ書き換えた写しを照らし、食い違いを出した照合の名前を返す。
/// </para>
/// </remarks>
internal static class ClassDiagramProbes
{
    /// <summary>読み取りの自己検査の期待（名前:ok か 名前:行）</summary>
    internal static readonly string[] ParseExpected =
    [
        "valid:ok",
        "valid-body:ok",
        "right-arrow:4",
        "label-on-inheritance:4",
        "constraint-without-label:4",
        "undeclared:4",
        "duplicate-id:3",
        "duplicate-type:3",
        "unknown-stereotype:3",
        "no-header:1",
        "unclosed:2",
    ];

    private static readonly (string Name, string[] Lines)[] ParseCases =
    [
        ("valid", ["classDiagram", "class A", "class B~T~", "A <|-- B", "A <.. B : T"]),
        (
            "valid-body",
            [
                "classDiagram",
                "direction RL",
                "class A {",
                "  <<runtime>>",
                "  New(TValue value)$ A",
                "}",
            ]
        ),
        ("right-arrow", ["classDiagram", "class A", "class B", "B --|> A"]),
        ("label-on-inheritance", ["classDiagram", "class A", "class B", "A <|-- B : x"]),
        ("constraint-without-label", ["classDiagram", "class A", "class B", "A <.. B"]),
        ("undeclared", ["classDiagram", "class A", "class B", "A <|-- C"]),
        ("duplicate-id", ["classDiagram", "class A", "class A"]),
        ("duplicate-type", ["classDiagram", "class A~T~", "class B[\"A#lt;U#gt;\"]"]),
        ("unknown-stereotype", ["classDiagram", "class A {", "  <<abstract>>", "}"]),
        ("no-header", ["class A"]),
        ("unclosed", ["classDiagram", "class A {", "  <<runtime>>"]),
    ];

    /// <summary>照合の自己検査の期待（名前:食い違いを出した照合）</summary>
    internal static readonly string[] CompareExpected =
    [
        "original-value-objects:none",
        "original-entity-edit-model-mapper:none",
        "reverse:edges",
        "kind:edges",
        "drop:edges",
        "rename:edges+nodes+details",
        "type-parameter:nodes",
        "stereotype:nodes",
        "runtime-edge:edges+runtime-edges",
        "member:details",
        "constraint:details",
        "property:details",
    ];

    private static readonly (string Name, string Diagram, string From, string To)[] CompareCases =
    [
        ("original-value-objects", "value-objects", "", ""),
        ("original-entity-edit-model-mapper", "entity-edit-model-mapper", "", ""),
        (
            "reverse",
            "value-objects",
            "ValueObjectBaseCore <|-- ValueObjectBase",
            "ValueObjectBase <|-- ValueObjectBaseCore"
        ),
        (
            "kind",
            "value-objects",
            "ValueObjectBaseCore <|-- ValueObjectBase",
            "ValueObjectBaseCore <|.. ValueObjectBase"
        ),
        ("drop", "value-objects", "IStringMatchValueObject <|.. ValueObjectStringBase", ""),
        ("rename", "value-objects", "NameValue", "NameValues"),
        (
            "type-parameter",
            "value-objects",
            "class ValueObjectStringBase~TSelf~",
            "class ValueObjectStringBase~TValue~"
        ),
        (
            "stereotype",
            "entity-edit-model-mapper",
            "class CustomerMapper {\n  <<generated>>",
            "class CustomerMapper {\n  <<extension>>"
        ),
        (
            "runtime-edge",
            "value-objects",
            "IValueObjectCore <|-- IValueObjectOfSelf",
            "IValueObjectOfSelf <|-- IValueObjectCore"
        ),
        (
            "member",
            "value-objects",
            "New(string value)$ NameValue",
            "Make(string value)$ NameValue"
        ),
        (
            "constraint",
            "entity-edit-model-mapper",
            "EditModelBaseCore <.. EditModelCollection : T",
            "EditModelBaseCore <.. EditModelCollection : TItem"
        ),
        (
            "property",
            "entity-edit-model-mapper",
            "EditModelCollection <-- CustomerEditModel : Orders",
            "EditModelCollection <-- CustomerEditModel : Items"
        ),
    ];

    /// <summary>読み取りの自己検査の結果</summary>
    internal static IReadOnlyList<string> ParseActual() =>
        [
            .. ParseCases.Select(item =>
            {
                try
                {
                    ClassDiagramParser.Parse(item.Lines);
                    return $"{item.Name}:ok";
                }
                catch (ClassDiagramFormatException exception)
                {
                    return $"{item.Name}:{exception.Line}";
                }
            }),
        ];

    /// <summary>照合の自己検査の結果</summary>
    internal static IReadOnlyList<string> CompareActual() =>
        [
            .. CompareCases.Select(item =>
            {
                var entry = ClassDiagramDocs.Entries.Single(entry => entry.Name == item.Diagram);
                var text = string.Join("\n", ClassDiagramDocs.Block(entry.EnglishFile, entry.Name));

                if (item.From.Length > 0)
                {
                    if (!text.Contains(item.From, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"自己検査 {item.Name} の書き換える元「{item.From}」が図 {item.Diagram} に無い"
                        );
                    }

                    text = text.Replace(item.From, item.To, StringComparison.Ordinal);
                }

                var analysis = ClassDiagramDocs.Analyze(
                    entry,
                    ClassDiagramParser.Parse(text.Split('\n'))
                );
                var failed = new List<string>();

                void Check(
                    string name,
                    ParityCompare compare,
                    IReadOnlyList<string> canon,
                    IReadOnlyList<string> copy
                )
                {
                    if (ParityTests.Problems(compare, canon, copy).Count > 0)
                    {
                        failed.Add(name);
                    }
                }

                Check("edges", ParityCompare.Multiset, analysis.CodeEdges, analysis.DrawnEdges);
                Check(
                    "runtime-edges",
                    ParityCompare.Multiset,
                    analysis.RuntimeCodeEdges,
                    analysis.RuntimeDrawnEdges
                );
                Check(
                    "uniform",
                    ParityCompare.Multiset,
                    analysis.UniformCanon,
                    analysis.UniformCopy
                );
                Check("nodes", ParityCompare.Multiset, analysis.CodeNodes, analysis.DrawnNodes);
                Check(
                    "details",
                    ParityCompare.CopyWithinCanon,
                    analysis.CodeDetails,
                    analysis.DrawnDetails
                );

                return $"{item.Name}:{(failed.Count == 0 ? "none" : string.Join("+", failed))}";
            }),
        ];
}
