using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

// 生成フィクスチャ自身の namespace に置く＝他フィクスチャの同名型と曖昧にならないようにする
namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// インメモリ実行器の <c>byte[]</c> 等値が参照比較でなく値比較（バイト列比較）であることを、コミット済み
/// フィクスチャ（<c>InMemoryFixture.g.cs</c> の <c>blank_probes</c>）の実型で検証する（DB 不要・CI 常時実行）
/// </summary>
/// <remarks>
/// SQL 実装は列の実バイトを比較するのに対し、C# の <c>==</c> は配列を参照比較する。インメモリストアは
/// 取得のたびに複製した配列を返す設計なので、書き換え（<c>PredicateComparisonRewriter</c>）が無いと
/// 「同じ内容の blob を持つ行」への等値述語がインメモリだけ 1 件も一致しない
/// （名前付きクエリの DSL 等値・一意性チェックの byte[] 構成列も同じ経路で壊れていた）。
/// null の扱いも SQL の観測結果へ揃える＝null 値との等値は NULL 行だけに一致し、非 null 値は NULL 行に一致しない。
/// </remarks>
public sealed class InMemoryByteArrayEqualityTests
{
    /// <summary>blob 内容の異なる 4 行（1:[01 02]・2:[0A 0B]・3:NULL・4:空の配列）をシードしたリポジトリを作る</summary>
    private static InMemoryBlankProbeRepository CreateSeededRepository()
    {
        var repository = new InMemoryBlankProbeRepository(new InMemoryDataStore());

        InsertProbe(repository, 1, [0x01, 0x02]);
        InsertProbe(repository, 2, [0x0A, 0x0B]);
        InsertProbe(repository, 3, null);
        InsertProbe(repository, 4, []);

        return repository;
    }

    private static void InsertProbe(
        InMemoryBlankProbeRepository repository,
        int id,
        byte[]? chunk
    ) =>
        repository
            .InsertAsync(
                new BlankProbeEntity
                {
                    ProbeId = id,
                    Flag = true,
                    SeenAt = new DateTime(2026, 1, 2),
                    Chunk = chunk,
                    Rate = 1m,
                    LoggedAt = new DateTime(2026, 2, 3),
                    Stamp = [0xFF],
                }
            )
            .GetAwaiter()
            .GetResult();

    [Fact]
    public async Task 同じ内容の別インスタンスと等値比較すると一致する()
    {
        var repository = CreateSeededRepository();
        var probe = new byte[] { 0x01, 0x02 }; // シードとは別インスタンス

        var matched = await repository
            .Query()
            .Where(x => x.Chunk == probe)
            .ToListAsync(TestContext.Current.CancellationToken);

        matched
            .Select(x => x.ProbeId)
            .Should()
            .Equal([1], "参照でなくバイト列の内容で一致するべき（SQL 実装と同じ観測結果）");
    }

    [Fact]
    public async Task 不等値は内容の違う行とNULL行に一致する()
    {
        var repository = CreateSeededRepository();
        var probe = new byte[] { 0x01, 0x02 };

        var matched = await repository
            .Query()
            .Where(x => x.Chunk != probe)
            .ToListAsync(TestContext.Current.CancellationToken);

        // C# の値意味論（null != 値 は true）＝列側 IS NULL 補償済みの SQL と同じ観測結果
        matched.Select(x => x.ProbeId).Should().BeEquivalentTo([2, 3, 4]);
    }

    [Fact]
    public async Task Null値との等値はNULL行だけに一致する()
    {
        var repository = CreateSeededRepository();
        byte[]? probe = null;

        var matched = await repository
            .Query()
            .Where(x => x.Chunk == probe)
            .ToListAsync(TestContext.Current.CancellationToken);

        matched.Select(x => x.ProbeId).Should().Equal([3]);
    }

    /// <summary>
    /// 値の組（手書きの期待つき）。値はシードと別のインスタンスで、期待の列は順に
    /// 「含む」「含まない」「先頭の値と等しい」「長さだけで比べて含む」
    /// </summary>
    private static readonly (
        string Name,
        byte[]?[] Values,
        int[] In,
        int[] NotIn,
        int[] EqualsFirst,
        int[] LengthIn
    )[] ValueSets =
    [
        (
            "one-value",
            [
                [0x01, 0x02],
            ],
            [1],
            [2, 3, 4],
            [1],
            [1, 2]
        ),
        (
            "value-and-null",
            [
                [0x0A, 0x0B],
                null,
            ],
            [2, 3],
            [1, 4],
            [2],
            [1, 2, 3]
        ),
        (
            "empty-array",
            [
                [],
            ],
            [4],
            [1, 2, 3],
            [4],
            [4]
        ),
        (
            "no-match",
            [
                [0x09],
            ],
            [],
            [1, 2, 3, 4],
            [],
            []
        ),
    ];

    /// <summary>
    /// 述語の形。答えは「含む」「含まない」「先頭の値と等しい」「長さだけで比べて含む」のどの列を期待するかと、
    /// 式が <see cref="MemoryExtensions"/> の呼び出しを含むか（配列を受け手にした span の形）
    /// </summary>
    private static readonly (string Name, string Expect, bool Span)[] Shapes =
    [
        ("list-instance", "in", false),
        ("array-span", "in", true),
        ("enumerable-two-arguments", "in", false),
        ("enumerable-null-comparer", "in", false),
        ("enumerable-default-comparer", "in", false),
        ("span-default-comparer", "in", true),
        ("span-length-comparer", "length-in", true),
        ("enumerable-length-comparer", "length-in", false),
        ("equals-column-receiver", "equals-first", false),
        ("equals-value-receiver", "equals-first", false),
        ("not-array-span", "not-in", true),
        ("enumerable-throwing-property-comparer", "throws", false),
        ("enumerable-throwing-field-comparer", "throws", false),
    ];

    /// <summary>形と値の組の全部の組み合わせ（比較器の読み取りが投げる形は値に依らないので先頭の値の組だけ）</summary>
    public static TheoryData<string, string> ShapeAndValueRows()
    {
        var rows = new TheoryData<string, string>();

        foreach (var shape in Shapes)
        {
            foreach (var set in shape.Expect == "throws" ? ValueSets.Take(1) : ValueSets)
            {
                rows.Add(shape.Name, set.Name);
            }
        }

        return rows;
    }

    /// <summary>
    /// 配列の <c>Contains</c>（span の形・<see cref="Enumerable"/> の 2・3 引数）と <c>byte[]</c> の <c>Equals</c> は、
    /// 比較器が無いか既定のときバイト列の内容で比べ、既定でない比較器は C# の答えのまま
    /// </summary>
    /// <remarks>
    /// <para>
    /// C# 14 は配列を受け手にした <c>Contains</c> を <see cref="MemoryExtensions"/> の 3 引数（比較器は null）へ束縛する。
    /// インメモリの書き換えがこの形・<see cref="Enumerable"/> の 3 引数・<c>Equals</c> を見落とすと、配列の参照比較に
    /// なり、同じ内容の別のインスタンスの値が 1 行にも当たらない（List の <c>Contains</c> と 2 引数の形は当たる）。
    /// </para>
    /// <para>
    /// 既定でない比較器（長さだけで比べる）は利用者が比べ方を決めた形なので、書き換えずに C# に評価させる。
    /// 期待はどれも手書きで、製品の書き換えを写さない。
    /// </para>
    /// <para>
    /// 比較器を読むプロパティ・静的フィールドの型の初期化子が投げる形は、書き換えが比較器を前もって読むときに、
    /// 同じ述語をコンパイルして行に当てたときと同じ型の例外で失敗する（<c>TargetInvocationException</c> で包まない）。
    /// プロパティの読み取りの包みを外すか、フィールドの読み取りの包みを解かないと、その行が赤になる。
    /// </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(ShapeAndValueRows))]
    public async Task 配列のContainsとEqualsはバイト列の内容で比べる(
        string shapeName,
        string setName
    )
    {
        var shape = Shapes.Single(candidate => candidate.Name == shapeName);
        var set = ValueSets.Single(candidate => candidate.Name == setName);
        var predicate = Predicate(shapeName, set.Values);

        ContainsMemoryExtensionsCall(predicate)
            .Should()
            .Be(
                shape.Span,
                "形の名前が式の形と合っている（span の形は MemoryExtensions へ束縛される）"
            );

        var repository = CreateSeededRepository();

        if (shape.Expect == "throws")
        {
            var compiled = Record.Exception(() => predicate.Compile()(new BlankProbeEntity()));
            var thrown = await Record.ExceptionAsync(async () =>
                await repository
                    .Query()
                    .Where(predicate)
                    .ToListAsync(TestContext.Current.CancellationToken)
            );

            compiled.Should().NotBeNull("C# で行に当てると比較器の読み取りが投げる（行の誤り）");
            compiled.Should().NotBeOfType<System.Reflection.TargetInvocationException>();
            thrown.Should().NotBeNull();
            thrown!.GetType().Should().Be(compiled!.GetType());
            return;
        }

        var matched = await repository
            .Query()
            .Where(predicate)
            .ToListAsync(TestContext.Current.CancellationToken);

        int[] expected = shape.Expect switch
        {
            "in" => set.In,
            "not-in" => set.NotIn,
            "equals-first" => set.EqualsFirst,
            "length-in" => set.LengthIn,
            _ => throw new InvalidOperationException(shape.Expect),
        };

        matched.Select(x => x.ProbeId).Order().Should().Equal(expected);
    }

    private static Expression<Func<BlankProbeEntity, bool>> Predicate(
        string shape,
        byte[]?[] values
    )
    {
        var array = values;
        var list = values.ToList();
        var first = values[0];

        return shape switch
        {
            "list-instance" => x => list.Contains(x.Chunk),
            "array-span" => x => array.Contains(x.Chunk),
            "enumerable-two-arguments" => x => Enumerable.Contains(array, x.Chunk),
            "enumerable-null-comparer" => x => Enumerable.Contains(array, x.Chunk, null),
            "enumerable-default-comparer" => x =>
                Enumerable.Contains(array, x.Chunk, EqualityComparer<byte[]?>.Default),
            "span-default-comparer" => x =>
                array.Contains(x.Chunk, EqualityComparer<byte[]?>.Default),
            "span-length-comparer" => x => array.Contains(x.Chunk, LengthComparer.Instance),
            "enumerable-length-comparer" => x =>
                Enumerable.Contains(array, x.Chunk, LengthComparer.Instance),
            "equals-column-receiver" => x => x.Chunk != null && x.Chunk.Equals(first),
            "equals-value-receiver" => x => first!.Equals(x.Chunk),
            "not-array-span" => x => !array.Contains(x.Chunk),
            "enumerable-throwing-property-comparer" => x =>
                Enumerable.Contains(array, x.Chunk, ThrowingComparers.Property),
            "enumerable-throwing-field-comparer" => x =>
                Enumerable.Contains(array, x.Chunk, ThrowingComparerField.Instance),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };
    }

    /// <summary>読むと投げる比較器の静的プロパティ</summary>
    private static class ThrowingComparers
    {
        public static IEqualityComparer<byte[]?> Property =>
            throw new InvalidOperationException("comparer getter");
    }

    /// <summary>型の初期化子が投げる比較器の静的フィールド</summary>
    private static class ThrowingComparerField
    {
        public static readonly IEqualityComparer<byte[]?> Instance = Create();

        private static IEqualityComparer<byte[]?> Create() =>
            throw new InvalidOperationException("comparer type initializer");
    }

    private static bool ContainsMemoryExtensionsCall(Expression expression)
    {
        var finder = new MemoryExtensionsCallFinder();
        finder.Visit(expression);
        return finder.Found;
    }

    /// <summary>式の中の <see cref="MemoryExtensions"/> の呼び出しを探す訪問者</summary>
    private sealed class MemoryExtensionsCallFinder : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Found |= node.Method.DeclaringType == typeof(MemoryExtensions);
            return base.VisitMethodCall(node);
        }
    }

    /// <summary>長さだけで比べる比較器（NULL どうしは等しい・NULL と値は等しくない）</summary>
    private sealed class LengthComparer : IEqualityComparer<byte[]?>
    {
        public static readonly LengthComparer Instance = new();

        public bool Equals(byte[]? x, byte[]? y) => x?.Length == y?.Length;

        public int GetHashCode(byte[]? obj) => obj?.Length ?? -1;
    }
}
