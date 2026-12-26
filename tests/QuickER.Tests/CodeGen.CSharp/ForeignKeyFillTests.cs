using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>グラフ保存が、新しい子の未設定の外部キーを親のキーで埋めることを、キーの型 × 未設定の書き方 × 子の持ち方の総当たりで検証するテストクラス</summary>
/// <remarks>
/// 埋めるかを決める部品（<c>GraphConsistency</c>）は全部の実装先に共通なので、インメモリの Repository だけで見る。
/// </remarks>
public sealed class ForeignKeyFillTests(ITestOutputHelper output)
{
    /// <summary>エンジンの部分の名前</summary>
    internal const string Part = "ForeignKeyFill";

    private const string TypeFactor = "KeyType";
    private const string ValueFactor = "Value";
    private const string HolderFactor = "Holder";
    private const string NullLevel = "null";
    private const string DefaultLevel = "default";
    private const string EmptyLevel = "empty";
    private const string SameLevel = "same-as-parent";
    private const string OtherLevel = "other";
    private const string CollectionLevel = "collection";
    private const string SingleLevel = "single";

    private static readonly IReadOnlyList<KeyKind> Kinds =
    [
        KeyKind.Of<int, int>("int", 7, 8, (DefaultLevel, 0)),
        KeyKind.Of<int, int?>("int?", 7, 8, (NullLevel, null), (DefaultLevel, 0)),
        KeyKind.Of<Guid, Guid>(
            "Guid",
            new Guid(7, 0, 0, new byte[8]),
            new Guid(8, 0, 0, new byte[8]),
            (DefaultLevel, Guid.Empty)
        ),
        KeyKind.Of<Guid, Guid?>(
            "Guid?",
            new Guid(7, 0, 0, new byte[8]),
            new Guid(8, 0, 0, new byte[8]),
            (NullLevel, null),
            (DefaultLevel, Guid.Empty)
        ),
        KeyKind.Of<string, string?>("string", "k7", "k8", (NullLevel, null), (EmptyLevel, "")),
        KeyKind.Of<byte[], byte[]?>(
            "byte[]",
            [7, 7],
            [8, 8],
            (NullLevel, null),
            (EmptyLevel, Array.Empty<byte>())
        ),
    ];

    /// <summary>次元表</summary>
    internal static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new(TypeFactor, [.. Kinds.Select(kind => new Level(kind.Name))], "キーの型"),
                new(
                    ValueFactor,
                    [
                        new(NullLevel),
                        new(DefaultLevel),
                        new(EmptyLevel),
                        new(SameLevel),
                        new(OtherLevel),
                    ],
                    "新しい子の外部キーの値"
                ),
                new(HolderFactor, [new(CollectionLevel), new(SingleLevel)], "親が子を持つ形"),
            ],
            [new FactorGroup(TypeFactor, ValueFactor, HolderFactor)],
            levels =>
                !levels.TryGetValue(TypeFactor, out var type)
                || !levels.TryGetValue(ValueFactor, out var value)
                || value switch
                {
                    NullLevel => type is not ("int" or "Guid"),
                    DefaultLevel => type is not ("string" or "byte[]"),
                    EmptyLevel => type is "string" or "byte[]",
                    _ => true,
                }
        );

    /// <summary>台帳の行</summary>
    internal static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "グラフ保存が未設定の外部キーを親のキーで埋める形（キーの型 × 外部キーの値 × 子の持ち方）",
            Table,
            ScenarioCount: 0,
            ["tests/QuickER.Tests/CodeGen.CSharp/ForeignKeyFillTests.cs"],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_02_Entities.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.InMemory",
            ]
        );

    private static readonly KnownFailureSet Known = new(
        EngineIds.GeneratedRuntime,
        [
            new(
                "R2EN6",
                KnownKind.Pending,
                "round2-fixes",
                null,
                Part,
                KnownMatch.Predicate,
                Predicate: failure => failure.Source is ("byte[]", EmptyLevel)
            ),
        ]
    );

    [Fact(
        DisplayName = "[外部キーを埋める] 新しい子の未設定の外部キーには、どの型・どの書き方でも親のキーが入る"
    )]
    public async Task Save_FillsUnsetForeignKeys()
    {
        var coverage = new CoverageCounter(Table);
        var report = new EngineReport(EngineIds.GeneratedRuntime);
        var failures = new List<EngineFailure>();

        foreach (var kind in Kinds)
        {
            foreach (var (value, foreignKey) in kind.Values)
            {
                foreach (var isCollection in new[] { true, false })
                {
                    var holder = isCollection ? CollectionLevel : SingleLevel;
                    coverage.Observe(
                        new Dictionary<string, string>
                        {
                            [TypeFactor] = kind.Name,
                            [ValueFactor] = value,
                            [HolderFactor] = holder,
                        }
                    );
                    var actual = await kind.SaveAsync(foreignKey, isCollection);
                    var expected = value == OtherLevel ? "refused" : "parent's key";

                    if (actual != expected)
                    {
                        var failure = new EngineFailure(
                            Part,
                            $"{kind.Name} {value} {holder}",
                            $"期待 {expected}・実際 {actual}",
                            Source: (kind.Name, value)
                        );
                        failures.Add(failure);
                        report.Add(failure, "このテストを流す");
                        output.WriteLine($"{failure.Signature}：{failure.Detail}");
                    }
                }
            }
        }

        Known
            .Classify(failures, scope => scope == Part)
            .AssertClean("外部キーを親のキーで埋める保存", report);
        coverage
            .Report()
            .AssertGaps(CoverageGap.Set(EngineIds.GeneratedRuntime, []), Part, output: output);
    }

    /// <summary>キーの型の 1 つ</summary>
    /// <param name="Name">名前</param>
    /// <param name="Values">新しい子の外部キーに入れる値</param>
    /// <param name="SaveAsync">外部キーの値と持ち方（コレクションか）で保存し、結果を返す関数</param>
    private sealed record KeyKind(
        string Name,
        IReadOnlyList<(string Level, object? Value)> Values,
        Func<object?, bool, Task<string>> SaveAsync
    )
    {
        public static KeyKind Of<TKey, TForeignKey>(
            string name,
            TKey key,
            TKey other,
            params (string Level, object? Value)[] unset
        )
            where TKey : notnull =>
            new(
                name,
                [.. unset, (SameLevel, key), (OtherLevel, other)],
                (foreignKey, isCollection) =>
                    SaveOneAsync<TKey, TForeignKey>(key, foreignKey, isCollection)
            );

        private static async Task<string> SaveOneAsync<TKey, TForeignKey>(
            TKey key,
            object? foreignKey,
            bool isCollection
        )
            where TKey : notnull
        {
            var child = new ChildEntity<TForeignKey>
            {
                ChildId = 1,
                ParentId = (TForeignKey)foreignKey!,
            };
            var parent = new ParentEntity<TKey, TForeignKey> { ParentId = key };

            if (isCollection)
            {
                parent.Children.Add(child);
            }
            else
            {
                parent.Only = child;
            }

            parent.MarkAdded(includeChildren: true);

            try
            {
                await new Repository<TKey, TForeignKey>(new InMemoryDataStore()).SaveAsync(
                    parent,
                    cancellationToken: TestContext.Current.CancellationToken
                );
            }
            catch (InvalidOperationException)
            {
                return "refused";
            }

            return StructuralComparisons.StructuralEqualityComparer.Equals(child.ParentId, key)
                ? "parent's key"
                : "another value";
        }
    }

    private sealed class Repository<TKey, TForeignKey>(InMemoryDataStore store)
        : InMemoryRepositoryCore<ParentEntity<TKey, TForeignKey>, TKey>(store)
        where TKey : notnull;

    [Table("parents")]
    private sealed class ParentEntity<TKey, TForeignKey> : EntityBaseCore
    {
        [Key]
        [Column("parent_id")]
        public TKey ParentId { get; set; } = default!;

        [NavigationReference("parents", "parent_id", "children", "parent_id", true, true, false)]
        public List<ChildEntity<TForeignKey>> Children { get; set; } = [];

        [NavigationReference("parents", "parent_id", "children", "parent_id", false, true, false)]
        public ChildEntity<TForeignKey>? Only { get; set; }
    }

    [Table("children")]
    private sealed class ChildEntity<TForeignKey> : EntityBaseCore
    {
        [Key]
        [Column("child_id")]
        public int ChildId { get; set; }

        [Column("parent_id")]
        public TForeignKey ParentId { get; set; } = default!;
    }
}
