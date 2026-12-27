namespace QuickER.CodeGen.CSharp;

/// <summary>期間の型の列（PostgreSQL の <c>interval</c>）が、月と年の成分をどう持つか</summary>
public enum IntervalMonthPart
{
    /// <summary>期間の型の列でない</summary>
    NotInterval,

    /// <summary>日・時刻だけの値も、月や年の成分のある値も入る</summary>
    Possible,

    /// <summary>月と年の成分だけを保存する（0 でない値は必ず月か年の成分を持つ）</summary>
    Only,
}
