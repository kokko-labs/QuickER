using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using AwesomeAssertions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Provider;

/// <summary>QuickER.Provider の静的な集合を、新しい読み込みの文脈で初めて使って検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 行ごとに <c>QuickER.Provider.dll</c> を新しい読み込みの文脈へ読み込み直し、書式のカルチャを tr-TR にしてから型を初めて使う
/// （<see cref="FreshContextStaticRows"/>）。行の期待はインバリアントの答えなので、検出の正規表現から
/// <c>RegexOptions.CultureInvariant</c> を外すと、トルコ語では <c>i</c> と <c>I</c> が対応せずに行が赤になる。
/// 規則そのもの（src の全正規表現）は <see cref="QuickER.Tests.Docs.RegexCultureGuardTests"/> の走査が守る。
/// </para>
/// <para>
/// 読み込み直したアセンブリはほかのテストから見えてしまうので、並列に走らせず、回収を確かめてから戻る
/// （<see cref="IsolatedAssemblyLoadTestCollection"/>）。WPF を含むアセンブリは読み込み直さない。
/// </para>
/// </remarks>
[Collection(IsolatedAssemblyLoadTestCollection.Name)]
public sealed class FreshContextStaticTests
{
    /// <summary>型を初めて使うときの書式のカルチャ</summary>
    private const string Culture = "tr-TR";

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => FreshContextStaticRows.Table.Ids();

    [Theory(
        DisplayName = "静的な集合の表：新しい読み込みの文脈・トルコ語のカルチャで初めて使っても表の答えを返す"
    )]
    [MemberData(nameof(Ids))]
    public void Row_Holds(string id)
    {
        var row = FreshContextStaticRows.Table[id];
        var (result, context) = CallInFreshContext(id, row.Input);

        for (var i = 0; i < 20 && context.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        context
            .IsAlive.Should()
            .BeFalse("読み込み直したアセンブリを回収してからほかのテストへ戻ること");
        result.Should().Be(row.Input.Expected, row.Description);
    }

    /// <summary>新しい読み込みの文脈で、<see cref="Culture"/> のもとで行の呼び出しを初めて流し、答えと文脈の弱い参照を返す</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string Result, WeakReference Context) CallInFreshContext(
        string id,
        FreshContextStaticCase input
    )
    {
        var directory = Path.GetDirectoryName(typeof(FreshContextStaticTests).Assembly.Location)!;
        var context = new AssemblyLoadContext("fresh-static-" + id, isCollectible: true);
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(Culture);

        try
        {
            var assembly = context.LoadFromAssemblyPath(
                Path.Combine(directory, "QuickER.Provider.dll")
            );

            return (input.Call(assembly), new WeakReference(context));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            context.Unload();
        }
    }
}
