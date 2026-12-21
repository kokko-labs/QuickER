namespace QuickER.Dialects;

/// <summary>QuickER が SQLite の DB に作る補助の物（双方向同期の表・索引・トリガーと、スキーマ同期の作り直しの一時の表）の名前の前置きの宣言</summary>
/// <remarks>
/// <para>
/// 生成コードの双方向同期が端末の SQLite の DB に作る物の名前は、種類（表・索引・トリガー）に依らず <see cref="Prefix"/> で始める。
/// SQLite の取込は、この前置きで始まる表を図に無い利用者の表として持ち帰らずに外す
/// （図で表せない定義の種類 <see cref="UnsupportedDefinitionKind.SystemTable"/> の位置づけ。告知しない）。
/// 外さないと、スキーマ同期が補助の表を図に無い表の削除として差分に出し、全部を選んだ同期が補助の表を消す。
/// </para>
/// <para>
/// スキーマ同期の SQLite の表の作り直しは、一時の表を <see cref="RebuildTable"/> の名前（<see cref="RebuildTablePrefix"/> で始まる）で作る。
/// 作り直しの文はその名前の表を作る前に消すので、双方向同期の補助の物の名前は <see cref="RebuildTablePrefix"/> で始めない
/// （始めると、表の作り直しが補助の表を消す）。前置きを <see cref="Prefix"/> の下に置くのは、手で流したスクリプトが途中で落ちて残った一時の表を、
/// 取込が図に無い表として持ち帰らないため。
/// </para>
/// <para>
/// 比べ方は SQLite の名前の規則に合わせて ASCII の大文字小文字を無視する（<see cref="StringComparison.OrdinalIgnoreCase"/> の前方一致）。
/// 生成ランタイムはこのアセンブリを参照できない（ランタイムのパッケージは依存ゼロ）ので、生成テンプレートは名前を直書きで持つ。
/// 対象は SQLite の取込とスキーマ同期の作り直しだけで、ほかの 4 方言はこの宣言を読まない。
/// </para>
/// </remarks>
public static class SyncAuxiliaryNames
{
    /// <summary>QuickER が SQLite の DB に作る補助の物の名前の前置き</summary>
    public const string Prefix = "quicker_sync_";

    /// <summary>スキーマ同期の表の作り直しが使う一時の表の名前の前置き（双方向同期の補助の物の名前はこれで始めない）</summary>
    public const string RebuildTablePrefix = Prefix + "rebuild_";

    /// <summary>名前が補助の物か（<see cref="Prefix"/> で始まるか。ASCII の大文字小文字を無視する）</summary>
    public static bool IsAuxiliary(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>名前が表の作り直しの一時の表の名前か（<see cref="RebuildTablePrefix"/> で始まるか。ASCII の大文字小文字を無視する）</summary>
    public static bool IsRebuildTable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(RebuildTablePrefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>表の作り直しの一時の表の名前（<see cref="RebuildTablePrefix"/> に、スキーマを除いた表の部分を続けたもの）</summary>
    /// <param name="tablePart">表の部分</param>
    public static string RebuildTable(string tablePart)
    {
        ArgumentNullException.ThrowIfNull(tablePart);
        return RebuildTablePrefix + tablePart;
    }
}
