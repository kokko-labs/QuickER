using QuickER.Runtime;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>足した行に、ほかのフックが返す答え</summary>
internal enum HookAnswer
{
    Proceed,
    Skip,
    Throw,
}

/// <summary>フックが足す行の形</summary>
/// <param name="State">足す行の印（更新・削除は、グラフに無い保存済みの行）</param>
/// <param name="Answer">足した行に、ほかのフックが返す答え</param>
/// <param name="AnswersFirst">答えるフックを、足すフックより先に登録するか</param>
/// <param name="RequiresAll">保存がすべての操作を必須にするか</param>
internal sealed record HookAddedRow(
    RowState State,
    HookAnswer Answer,
    bool AnswersFirst,
    bool RequiresAll
)
{
    /// <summary>飛ばすフックが渡す理由</summary>
    public const string SkipReason = "not-now";

    public override string ToString() =>
        $"足す行 {State}・ほかのフックは{(AnswersFirst ? "先に" : "後で")} {Answer}{(RequiresAll ? "・全部必須" : "")}";
}
