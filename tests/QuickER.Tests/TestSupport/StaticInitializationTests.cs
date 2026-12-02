using AwesomeAssertions;
using QuickER.Model;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// テストの型の静的な初期化が、変異させる範囲の製品の振る舞いを走らせないことを検証するテストクラス
/// </summary>
/// <remarks>
/// <para>
/// テストの表の静的な初期化が製品の関数を呼ぶと、変異テストで最初に表を触ったときの変異の下の値（か型の初期化の失敗）が
/// プロセスの寿命のあいだ残り、後の変異が網羅の照合やドリフトのテストで偽の Killed になり、毒の入った表の Theory の行は
/// 発見の段で消えて流れない（tests/QuickER.Tests/TestSupport/CLAUDE.md「変異テスト（Stryker.NET）」）。
/// </para>
/// <para>
/// このアセンブリの静的な初期化を持つ型を全部、子のプロセスの新しい読み込みの文脈で初期化して数える（登録簿から辿れない表＝方言の
/// DDL の表も見る）。数えるのは変異させる範囲（<see cref="StaticInitializationProbe.MutatedAssemblies"/>）のメソッドのうち、
/// コンストラクタ・getter・setter・record の生成メンバーでないもの。表の図を組む POCO の setter は数えない（数えると全部の表の図を
/// 遅延にすることになる）。Integration の型は <c>StaticInitializationIntegrationTests</c> が見る。
/// </para>
/// </remarks>
public sealed class StaticInitializationTests
{
    /// <summary>テストの型の静的な初期化が走らせてよい変異させる範囲の振る舞い（理由つき）</summary>
    private static readonly IReadOnlyList<(string Call, string Reason)> Known =
    [
        (
            "QuickER.Provider: QuickER.Provider.CanonicalTypeToken::HasLengthArgument",
            "DialectTypeRows が行の集合（どの種類に長さの無いトークンの行を作るか）を製品の分類で選ぶ。値の写しにすると分類の写しになる。"
                + "CanonicalTypeToken.cs は休止中の範囲 provider-type-token にだけ入るので、ほかの範囲の変異では値が変わらない"
        ),
    ];

    /// <summary>子のプロセスで求めた振る舞い（このクラスのテストが共有する。子のプロセスは 1 回だけ起動する）</summary>
    private static readonly Lazy<IReadOnlyList<StaticInitializationCall>> Behaviors = new(() =>
        StaticInitializationProbe.MutatedBehaviors(
            StaticInitializationProbe.RunInChildProcess(
                typeof(StaticInitializationTests).Assembly.Location,
                $"{typeof(StaticInitializationTests).FullName}.{nameof(ChildProcess_WritesCalls)}"
            )
        )
    );

    /// <summary>子のプロセスの入口（環境変数が無ければ何もしない）</summary>
    [Fact(DisplayName = "静的な初期化の探針：子のプロセスの入口（環境変数が無ければ何もしない）")]
    public void ChildProcess_WritesCalls() =>
        StaticInitializationProbe.WriteForChild(
            typeof(StaticInitializationTests).Assembly.Location,
            type => type.DeclaringType?.FullName == typeof(StaticInitializationTests).FullName
        );

    [Fact(
        DisplayName = "テストの型の静的な初期化は、変異させる範囲の製品の振る舞いを既知の一覧のほかに走らせない"
    )]
    public void StaticInitializers_RunNoMutatedBehaviorBeyondKnown()
    {
        SkipUnlessProbeUsable();

        StaticInitializationProbe.AssertMatchesKnown(
            [
                .. Behaviors.Value.Where(call =>
                    !call.InitializedType.StartsWith(
                        typeof(StaticInitializationTests).FullName + "+",
                        StringComparison.Ordinal
                    )
                ),
            ],
            Known
        );
    }

    /// <summary>
    /// 探針が、静的な初期化の製品の振る舞いを見つけ、POCO の組み立てだけの初期化を数えないことを検証する（証人の型 2 つ）
    /// </summary>
    /// <param name="witness">証人の型の名前（入れ子の型）</param>
    /// <param name="expected">数えるはずの振る舞い（無ければ空）</param>
    [Theory(DisplayName = "探針は静的な初期化の製品の振る舞いを見つけ、POCO の組み立ては数えない")]
    [InlineData(nameof(BehaviorWitness), "QuickER.Model: QuickER.Model.ConstraintNames::SafeName")]
    [InlineData(nameof(ConstructionWitness), "")]
    public void Probe_FindsBehaviorAndSkipsConstruction(string witness, string expected)
    {
        SkipUnlessProbeUsable();

        var witnessName = $"{typeof(StaticInitializationTests).FullName}+{witness}";

        string.Join(
                " | ",
                Behaviors
                    .Value.Where(call => call.InitializedType == witnessName)
                    .Select(call => call.Call.ToString())
            )
            .Should()
            .Be(expected);
    }

    /// <summary>探針を使えないとき（変異テストの計装・最適化つきのビルド）はテストを飛ばす（理由は <see cref="StaticInitializationProbe.SkipReason"/>）</summary>
    private static void SkipUnlessProbeUsable()
    {
        var reason = StaticInitializationProbe.SkipReason();

        Assert.SkipWhen(reason is not null, reason ?? "");
    }

    /// <summary>証人：静的な初期化で製品の関数を呼ぶ</summary>
    private static class BehaviorWitness
    {
        public static readonly string Name = ConstraintNames.SafeName("dbo.Orders");
    }

    /// <summary>証人：静的な初期化で POCO を組み立てるだけ（setter とコンストラクタ）</summary>
    private static class ConstructionWitness
    {
        public static readonly Entity Table = new()
        {
            TableName = "Orders",
            Columns =
            {
                new Column { Name = "id", IsPrimaryKey = true },
            },
        };
    }
}
