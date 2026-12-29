using QuickER.Tests.Integration;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(ContainerCollectionOrderer))]

namespace QuickER.Tests.Integration;

/// <summary>
/// テストのコレクションを流す順：コンテナのコレクションを宣言の順（夜間を 1 つのジョブで流していた頃の長い順）に先に始め、残りは xunit の既定の順のまま
/// </summary>
/// <remarks>
/// <para>
/// xunit v3 の既定（並列のモード Collections・Conservative）は、同時に流すコレクションの数を maxParallelThreads（CPU の数）で絞り、
/// コレクションは枠を取ってから最後のテストが終わるまで枠を持つ。枠を待つコレクションは、この順で並ぶ。既定の順（一意の Id の序数の順）
/// では、コンテナ 1 つで直列に流れる長いコレクション（SQL Server）が後ろに並ぶと、それが始まってから終わるまでがジョブの終わりを決め、
/// 仕事の総量を枠に詰めた下限より大きく遅れる。長い順に先に始めると、終わりはその下限に近づく。
/// </para>
/// <para>
/// 宣言の順は、夜間を 1 つのジョブで流していた頃の実測の長い順（2026-11-20 の夜間の TRX）。夜間の Integration を絞り込みで複数のジョブへ
/// 分けた後も、順はそのままにしている。どのジョブも、そのジョブに流れる宣言したコレクションの先頭の 4 つが同時に始まるので、その 4 つの中の順では
/// 終わりが変わらず、長い 2 つの SQL Server のコレクションはその 4 つに入る（ジョブの分け方と所要は
/// <c>tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md</c>「夜間の深い実行」）。普段の CI（4 枠）でも、普段に重い SQL Server の 2 つが
/// 最初の 4 枠に入る。
/// コンテナのコレクション（<c>CollectionDefinition</c> を持ち <c>ICollectionFixture</c> を実装するクラス）は、どれも
/// <see cref="Order"/> に載せる（載せ漏れと、コンテナのコレクションでない型の宣言は、照合の表の行
/// <c>integration-container-collections-ordered</c>（QuickER.Tests の <c>ParityTests</c>）が名指しする）。
/// </para>
/// </remarks>
public sealed class ContainerCollectionOrderer : ITestCollectionOrderer
{
    /// <summary>先に始めるコンテナのコレクション（この順に始める）</summary>
    internal static readonly Type[] Order =
    [
        typeof(SqlServerContainerCollection),
        typeof(OracleContainerCollection),
        typeof(MySqlContainerCollection),
        typeof(SqlServerSecondContainerCollection),
        typeof(SqlServerDslFuzzContainerCollection),
        typeof(PostgreSqlContainerCollection),
        typeof(PostGisContainerCollection),
    ];

    /// <summary>宣言の型の名前 → 順の位置</summary>
    private static readonly Dictionary<string, int> Positions = Order
        .Select((type, index) => (type.FullName!, index))
        .ToDictionary(pair => pair.Item1, pair => pair.index, StringComparer.Ordinal);

    /// <inheritdoc/>
    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(
        IReadOnlyCollection<TTestCollection> testCollections
    )
        where TTestCollection : ITestCollection
    {
        // 宣言したコレクションを宣言の順に先頭へ、残りは既定の順のまま後ろへ
        var declared = testCollections
            .Where(collection => PositionOf(collection) is not null)
            .OrderBy(collection => PositionOf(collection));
        var rest = DefaultTestCollectionOrderer.Instance.OrderTestCollections(
            testCollections.Where(collection => PositionOf(collection) is null).ToList()
        );

        return [.. declared, .. rest];
    }

    /// <summary>宣言の順の位置（宣言に無いコレクションは null）</summary>
    private static int? PositionOf(ITestCollection collection) =>
        collection.TestCollectionClassName is { } name
        && Positions.TryGetValue(name, out var position)
            ? position
            : null;
}
