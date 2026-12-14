using System.IO;
using System.Reflection;
using System.Reflection.Emit;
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
    private static readonly IReadOnlyList<(string Call, string Reason)> Known = [];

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

    /// <summary>
    /// 飛ばす判定が、製品のアセンブリのどれかの Stryker の計装を見つけ、テストのアセンブリ・製品でないアセンブリ・計装の無い製品を
    /// 数えないことを検証する（変異させる範囲に無い CodeGen の計装を見つけないと、子のプロセスが計装を受け継いでカバレッジの中継を壊す）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行ごとに、型を 1 つ置いたアセンブリを一時フォルダへ <c>{名前}.dll</c> として書き、そのファイルを判定へ渡す。型の名前が無い行は
    /// PE でない中身を書く（製品の名前のファイルがアセンブリでなくても、例外にせず数えない）。
    /// </para>
    /// </remarks>
    /// <param name="assemblyName">作るアセンブリ（ファイル）の名前</param>
    /// <param name="typeName">アセンブリに置く型の完全名（無ければ PE でない中身を書く）</param>
    /// <param name="expected">見つけるはずのアセンブリの名前（見つけないなら空）</param>
    [Theory(DisplayName = "飛ばす判定は製品の QuickER.* のどれかの計装を見つけ、ほかは数えない")]
    [InlineData(
        "QuickER.CodeGen.CSharp",
        "Stryker4Mutants.MutantControl",
        "QuickER.CodeGen.CSharp"
    )]
    [InlineData("QuickER.Model", "Stryker4Mutants.MutantControl", "QuickER.Model")]
    [InlineData("QuickER.Provider", "StrykerHelpers.Coverage", "QuickER.Provider")]
    [InlineData("QuickER.Mcp", "Injected.MutantControl", "QuickER.Mcp")]
    [InlineData("QuickER.CodeGen.CSharp", "QuickER.CodeGen.CSharp.Generator", "")]
    [InlineData("QuickER.Tests.Probe", "Stryker4Mutants.MutantControl", "")]
    [InlineData("Other.Library", "Stryker4Mutants.MutantControl", "")]
    [InlineData("QuickER.Native", null, "")]
    public void InstrumentedProduct_FindsAnyInstrumentedProduct(
        string assemblyName,
        string? typeName,
        string expected
    )
    {
        using var folder = new TestTempFolder();
        var path = Path.Combine(folder.Path, assemblyName + ".dll");

        if (typeName is null)
        {
            File.WriteAllText(path, "not a portable executable");
        }
        else
        {
            var assembly = new PersistedAssemblyBuilder(
                new AssemblyName(assemblyName),
                typeof(object).Assembly
            );
            assembly
                .DefineDynamicModule(assemblyName)
                .DefineType(
                    typeName,
                    TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed
                )
                .CreateType();
            assembly.Save(path);
        }

        (StaticInitializationProbe.InstrumentedProduct([path]) ?? "").Should().Be(expected);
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
