namespace QuickER.Model;

/// <summary>
/// 図の名前（テーブル名・列名・制約名・クエリ名）と型の表記に置けない文字（改行・制御文字）の判定の正本
/// </summary>
/// <remarks>
/// <para>
/// 集合は C0 制御文字（U+0000〜U+001F）・DEL（U+007F）・Unicode の行区切り（NEL U+0085・LINE SEPARATOR U+2028・
/// PARAGRAPH SEPARATOR U+2029）。行区切り 3 種を含むのは、これらが C# の new-line であり（<c>///</c> コメントや
/// 1 行のリテラルを行またぎにして壊す）、表示系でも改行になるため。
/// </para>
/// <para>
/// DDL・同期スクリプトの入口の名前の検証と <c>--</c> コメントのサニタイズ（Provider の <c>SqlComment</c>）、C# 生成の
/// 生成前診断とリテラルのエスケープ（CodeGen.CSharp）、ツールの入口の検査（MCP のホストと内蔵チャットのツール）が、
/// この判定だけを通す。集合を写さない（写しはソースの規則 <c>name-control-character-copies</c> が禁じる）。
/// </para>
/// </remarks>
public static class NameControlCharacters
{
    /// <summary>名前に置けない文字（C0 制御文字・DEL・Unicode の行区切り 3 種）か</summary>
    /// <param name="ch">文字</param>
    /// <remarks>
    /// 集合は 1 つの式に値で書く（C0 の上限は空白 U+0020 で、空白は含まない・DEL は C0 の外だが表示が壊れるため同じく扱う）。
    /// 写しを探すソースの規則は、C0 の上限と DEL を同じ <c>||</c> の式に並べた形を数え、この式を正本の 1 件として数える。
    /// </remarks>
    public static bool IsControlCharacter(char ch) =>
        ch < ' '
        || ch == (char)0x7F
        || ch == (char)0x85
        || ch == (char)0x2028
        || ch == (char)0x2029;

    /// <summary>文字列が名前に置けない文字を含むか（null と空は含まない）</summary>
    /// <param name="text">名前か型の表記</param>
    public static bool Contains(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (var ch in text)
        {
            if (IsControlCharacter(ch))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// ツールの引数のうち名前・型の表記を運ぶものに置けない文字があれば、最初の引数を名指しする英語の 1 文を返す（無ければ null）
    /// </summary>
    /// <param name="argumentNames">名前・型の表記を運ぶ引数の名前（ツールごとの一覧は QuickER.Mcp の <c>ToolNameArguments</c>）</param>
    /// <param name="valueOf">引数の値を読む関数（無い引数は null）</param>
    /// <remarks>
    /// MCP のツールホストと内蔵チャットのツールが、どの変更よりも前に呼び、文をそのまま失敗の応答にする（同じ判定と同じ文）。
    /// 文は値そのものを書かず、引数の名前と文字のコードポイントだけを書く（値の改行で応答が行またぎにならない）。
    /// </remarks>
    public static string? DescribeArguments(
        IEnumerable<string> argumentNames,
        Func<string, string?> valueOf
    )
    {
        foreach (var argumentName in argumentNames)
        {
            var value = valueOf(argumentName);

            if (!Contains(value))
            {
                continue;
            }

            var codePoints = string.Join(
                ", ",
                value!
                    .Where(IsControlCharacter)
                    .Distinct()
                    .Select(ch =>
                        string.Create(
                            System.Globalization.CultureInfo.InvariantCulture,
                            $"U+{(int)ch:X4}"
                        )
                    )
            );

            return $"The {argumentName} argument contains a line break or control character ({codePoints}). Table, column, constraint and query names and data types cannot contain them; nothing was changed.";
        }

        return null;
    }
}
