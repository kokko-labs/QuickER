using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Xunit.Sdk;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>行 1 本を流し、表明の失敗を既知の失敗の一覧と照合する（種を持たない表のテストが使う）</summary>
/// <remarks>
/// <para>
/// 範囲と署名は行の Id。一覧に載っていない行の失敗は赤、載っている行が失敗しなくても赤（直ったのに外していない）。
/// 一覧に載っていない行は、失敗の文をそのまま投げ直すので、表の無い照合を通さないときと同じに読める。
/// </para>
/// <para>
/// 表明の失敗（<see cref="XunitException"/>）だけを既知の失敗と照合する。ほかの例外は、行が狙った理由でないのでそのまま投げる。
/// </para>
/// </remarks>
internal static class KnownRows
{
    /// <summary>行を流して照合する</summary>
    /// <param name="known">既知の失敗の一覧</param>
    /// <param name="id">行の Id</param>
    /// <param name="body">行の本体（不変条件の表明まで含める）</param>
    public static async Task RunAsync(KnownFailureSet known, string id, Func<Task> body)
    {
        ArgumentNullException.ThrowIfNull(known);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(body);

        XunitException? failure = null;

        try
        {
            await body();
        }
        catch (XunitException ex) when (known.Entries.Any(entry => entry.Scope == id))
        {
            failure = ex;
        }

        EngineFailure[] observed = failure is null
            ? []
            : [new EngineFailure(id, id, failure.Message)];

        var report = known.Classify(observed, scope => scope == id);
        report.AssertClean($"{known.EngineId}：行 {id}");

        // 緑の実行でも、既知として数えた失敗の中身を読めるようにする
        foreach (var matched in report.Matched)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"既知の失敗 {matched.Entry.Describe()}\n{matched.Failure.Detail}"
            );
        }
    }

    /// <summary>直す区切りのある既知の失敗の項目を作る（行の Id で当てる）</summary>
    /// <param name="finding">欠陥の短い名前</param>
    /// <param name="fixedIn">直す区切り</param>
    /// <param name="id">行の Id</param>
    /// <param name="reasonContains">失敗の文に含まれるはずの断片（別の理由の失敗を既知と数えない）</param>
    public static KnownEntry Pending(
        string finding,
        string fixedIn,
        string id,
        string reasonContains
    ) =>
        new(
            finding,
            KnownKind.Pending,
            fixedIn,
            null,
            id,
            KnownMatch.ExactSignature,
            Signature: id,
            ReasonContains: reasonContains
        );
}
