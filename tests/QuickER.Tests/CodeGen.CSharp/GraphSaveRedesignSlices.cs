namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>グラフ保存の既知の失敗を直す区切りの名前</summary>
internal static class GraphSaveRedesignSlices
{
    /// <summary>フックを全部聞いてから、書く順を 1 つの計画で決める</summary>
    public const string Order = "グラフ保存の作り直しの区切り 1";

    /// <summary>書いた後のフックと、書いた行の版・件数の記録</summary>
    public const string Record = "グラフ保存の作り直しの区切り 2";

    /// <summary>EF Core 版の保存</summary>
    public const string EfCore = "グラフ保存の作り直しの区切り 3";
}

/// <summary>グラフ保存で、直さずに docs に書いて受け入れた形</summary>
internal static class GraphSaveAcceptedShapes
{
    /// <summary>受け入れた形の番号</summary>
    public const string Finding = "GS2-5（連鎖で消える行の名前）";

    /// <summary>受け入れた形：変更なしの行が DB の連鎖の削除で消え、その行の名前を同じ保存の行が取る</summary>
    public const string Reason =
        "docs/code-generation-saving.ja.md のグラフ保存の節の制限：保存は、文を流さない行を DB の連鎖の削除が消すことを見ないので、その行の値を取る行を削除の後ろへ送らない。DB はその保存を断る";

    /// <summary>受け入れた形の名前：連鎖で消える変更なしの行から離れる行</summary>
    public const string LeavingFinding = "連鎖で消える行から離れる行";

    /// <summary>受け入れた形：変更なしの行が DB の連鎖の削除で消え、その行を指すのをやめる行が、更新の前に一緒に消える</summary>
    public const string LeavingReason =
        "docs/code-generation-saving.ja.md のグラフ保存の節の制限：保存は、文を流さない行を DB の連鎖の削除が消すことを見ないので、その行を指すのをやめる行を削除の前へ送らない。更新は行が無いと断られ、保存は何も書かない";

    /// <summary>受け入れた形の名前：互いを指す消す行から離れる行</summary>
    public const string RingFinding = "互いを指す消す行から離れる行";

    /// <summary>受け入れた形：消す行どうしが保存先で互いを指し、その片方を指すのをやめる行が、もう片方の削除の連鎖で更新の前に消える</summary>
    public const string RingReason =
        "消す行どうしの前後が輪になる保存は、先に断らずに DB に任せる決まり。更新は行が無いと断られ、保存は何も書かない";
}
