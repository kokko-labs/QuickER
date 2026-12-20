using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickER.Tests.Docs;

public partial class ClaudeMdReferenceTests
{
    /// <summary>形の穴（補間の <c>{…}</c> と、リテラルに <c>+</c> で続く式）を表す文字</summary>
    private const char ShapeHole = '\u0001';

    /// <summary>行 Id の形として読む文字の並び（穴・ハイフン・小文字・数字だけ）</summary>
    private static readonly Regex ShapeCharacters = new(
        "^[\u0001\\-0-9a-z]+$",
        RegexOptions.CultureInvariant
    );

    /// <summary>行 Id で始まる形（最初のハイフンまでが小文字で始まる語）</summary>
    private static readonly Regex RowIdLedShape = new(
        "^[a-z][0-9a-z]*-",
        RegexOptions.CultureInvariant
    );

    /// <summary>穴の値として読むリテラル（ハイフンを 1 つ以上含む行 Id の形。先頭か末尾のハイフンは 1 つまで許す）</summary>
    private static readonly Regex HoleLiteral = new(
        "^-?[0-9a-z]+(?:-[0-9a-z]+)*-?$",
        RegexOptions.CultureInvariant
    );

    /// <summary>本文ごとの形の索引（同じ本文の文字列を何度も照合するので 1 回だけ作る）</summary>
    private static readonly ConditionalWeakTable<string, RowIdShapeIndex> ShapeIndexes = new();

    /// <summary>
    /// <c>*</c> を含む行 Id が、本文の C# の文字列リテラルのどれか 1 つの形の全体と一致するか
    /// </summary>
    /// <remarks>
    /// <para>
    /// 形は文字列リテラル（普通・逐語・補間・raw）の中身で、補間の <c>{…}</c> と、リテラルに <c>+</c> で続く式（続く式が文字列リテラル
    /// なら中身をそのままつなぐ）を穴にする。読むのは行 Id で始まる形と穴で始まる形だけ。照合では、名指しの <c>*</c> が 0 文字以上の
    /// 何にでも当たり（穴をまたいでよい）、形の穴は <c>[0-9a-z]+</c> の語 1 つ（形の先頭の穴を除く）か、同じ本文にあるハイフンを含む
    /// 行 Id の形のリテラル 1 つに当たる。形の最後の穴で名指しの残りが <c>X*</c>（<c>*</c> は末尾の 1 つだけ）なら、その穴は、固定の
    /// 先頭（リテラルは全体・形は最初の穴の前）が <c>X</c> で始まるリテラルか行 Id の形にも当たる（引数で受けた Id の後ろを
    /// 組み立てる表）。
    /// </para>
    /// <para>
    /// <c>*</c> で区切った断片を本文のどこかにそれぞれ探す形だと、断片が別々のリテラルに散っていれば通り、表の行が消えても名指しが
    /// 偶然通る。穴を何にでも当てる形にすると同じ偶然が穴で起きるので、穴は語 1 つか実在のリテラルだけにする。
    /// </para>
    /// </remarks>
    /// <param name="id">行 Id（<c>*</c> を含む）</param>
    /// <param name="source">照合する本文（tests/ の全体か持ち主のソース）</param>
    private static bool WildcardRowIdExists(string id, string source) =>
        ShapeIndexes.GetValue(source, RowIdShapeIndex.Build).Matches(id);

    /// <summary>本文の C# の文字列リテラルから作る、行 Id の形の索引</summary>
    private sealed class RowIdShapeIndex
    {
        /// <summary>先頭の文字 → 行 Id で始まる形</summary>
        private readonly Dictionary<char, List<string>> _shapesByFirst = [];

        /// <summary>穴で始まる形</summary>
        private readonly List<string> _holeLedShapes = [];

        /// <summary>先頭の文字 → 穴の値として読むリテラル</summary>
        private readonly Dictionary<char, List<string>> _holeLiteralsByFirst = [];

        /// <summary>最後の穴が当たってよい固定の先頭（リテラルの全体と、行 Id で始まる形の最初の穴の前）を序数で並べたもの</summary>
        private readonly string[] _sortedHeads;

        private RowIdShapeIndex(IReadOnlyCollection<string> shapes)
        {
            var heads = new SortedSet<string>(StringComparer.Ordinal);

            foreach (var shape in shapes)
            {
                if (!ShapeCharacters.IsMatch(shape))
                {
                    continue;
                }

                var hasHole = shape.Contains(ShapeHole, StringComparison.Ordinal);

                if (
                    !hasHole
                    && shape.Contains('-', StringComparison.Ordinal)
                    && HoleLiteral.IsMatch(shape)
                )
                {
                    Add(_holeLiteralsByFirst, shape);
                    heads.Add(shape);
                }

                if (shape[0] == ShapeHole)
                {
                    _holeLedShapes.Add(shape);
                }
                else if (RowIdLedShape.IsMatch(shape))
                {
                    Add(_shapesByFirst, shape);

                    if (hasHole)
                    {
                        heads.Add(shape[..shape.IndexOf(ShapeHole, StringComparison.Ordinal)]);
                    }
                }
            }

            _sortedHeads = [.. heads];
        }

        /// <summary>本文の文字列リテラルを読んで索引を作る</summary>
        public static RowIdShapeIndex Build(string source) =>
            new(CSharpStringShapes.Read(source).ToHashSet(StringComparer.Ordinal));

        /// <summary>名指しがどれかの形の全体と一致するか</summary>
        public bool Matches(string pattern)
        {
            // 先頭の固定の部分が食い違う形は、照合の前に外す（形は十数万あるので、全部を照合すると遅い）
            if (
                _shapesByFirst.TryGetValue(pattern[0], out var led)
                && led.Any(shape =>
                    HeadsAgree(pattern, 0, shape, 0) && Match(pattern, 0, shape, 0, [])
                )
            )
            {
                return true;
            }

            // 穴で始まる形は少ないので、絞らずに照合する（先頭の穴を語に当てない規則は Match が持つ）
            return _holeLedShapes.Any(shape => Match(pattern, 0, shape, 0, []));
        }

        /// <summary>名指しと形の固定の先頭（名指しの <c>*</c> か形の穴まで）が食い違わないか</summary>
        private static bool HeadsAgree(string pattern, int i, string shape, int j)
        {
            for (; i < pattern.Length && j < shape.Length; i++, j++)
            {
                if (pattern[i] == '*' || shape[j] == ShapeHole)
                {
                    return true;
                }

                if (pattern[i] != shape[j])
                {
                    return false;
                }
            }

            return i == pattern.Length
                ? j == shape.Length || shape[j] == ShapeHole
                : pattern[i] == '*';
        }

        /// <summary>名指しの <paramref name="i"/> から先と形の <paramref name="j"/> から先が一致するか</summary>
        private bool Match(
            string pattern,
            int i,
            string shape,
            int j,
            Dictionary<(int, int), bool> memo
        )
        {
            if (memo.TryGetValue((i, j), out var known))
            {
                return known;
            }

            bool result;

            if (i == pattern.Length && j == shape.Length)
            {
                result = true;
            }
            else if (i < pattern.Length && pattern[i] == '*')
            {
                // * は 0 文字（次へ進む）か、形の 1 文字（穴を含む）を食べる
                result =
                    Match(pattern, i + 1, shape, j, memo)
                    || (j < shape.Length && Match(pattern, i, shape, j + 1, memo));
            }
            else if (j < shape.Length && shape[j] == ShapeHole)
            {
                result =
                    (j > 0 && MatchWordHole(pattern, i, shape, j, memo))
                    || MatchLiteralHole(pattern, i, shape, j, memo)
                    || (j == shape.Length - 1 && MatchTrailingHead(pattern, i));
            }
            else
            {
                result =
                    i < pattern.Length
                    && j < shape.Length
                    && pattern[i] == shape[j]
                    && Match(pattern, i + 1, shape, j + 1, memo);
            }

            memo[(i, j)] = result;

            return result;
        }

        /// <summary>穴を <c>[0-9a-z]+</c> の語 1 つとして読む</summary>
        private bool MatchWordHole(
            string pattern,
            int i,
            string shape,
            int j,
            Dictionary<(int, int), bool> memo
        )
        {
            for (var end = i; end < pattern.Length && IsWordChar(pattern[end]); )
            {
                end++;

                if (Match(pattern, end, shape, j + 1, memo))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>穴を本文にあるリテラル 1 つ（名指しのその位置にそのまま現れるもの）として読む</summary>
        private bool MatchLiteralHole(
            string pattern,
            int i,
            string shape,
            int j,
            Dictionary<(int, int), bool> memo
        )
        {
            if (
                i >= pattern.Length
                || !_holeLiteralsByFirst.TryGetValue(pattern[i], out var literals)
            )
            {
                return false;
            }

            return literals.Any(literal =>
                i + literal.Length <= pattern.Length
                && string.CompareOrdinal(pattern, i, literal, 0, literal.Length) == 0
                && Match(pattern, i + literal.Length, shape, j + 1, memo)
            );
        }

        /// <summary>
        /// 形の最後の穴で、名指しの残りが <c>X*</c>（<c>*</c> は末尾の 1 つだけ）のとき、固定の先頭が <c>X</c> で始まるリテラルか形があるか
        /// </summary>
        private bool MatchTrailingHead(string pattern, int i)
        {
            if (i >= pattern.Length - 1 || pattern.IndexOf('*', i) != pattern.Length - 1)
            {
                return false;
            }

            var head = pattern[i..^1];
            var index = Array.BinarySearch(_sortedHeads, head, StringComparer.Ordinal);
            var start = index >= 0 ? index : ~index;

            return start < _sortedHeads.Length
                && _sortedHeads[start].StartsWith(head, StringComparison.Ordinal);
        }

        private static bool IsWordChar(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'z');

        private static void Add(Dictionary<char, List<string>> map, string value)
        {
            if (!map.TryGetValue(value[0], out var list))
            {
                list = [];
                map[value[0]] = list;
            }

            list.Add(value);
        }
    }

    /// <summary>C# の本文から文字列リテラルの形を読む（コメントと文字リテラルは読まない・構文木は作らない）</summary>
    /// <remarks>
    /// 読むのは文字列リテラルの中身だけで、補間の <c>{…}</c> と、リテラルに <c>+</c> で続く式を穴（<see cref="ShapeHole"/>）にする。
    /// <c>+</c> の後ろが文字列リテラルなら、その中身をそのままつなぐ。<c>+</c> で続く式の中の文字列リテラル（<c>switch</c> の腕など）は、
    /// それぞれ別の形として読む。本文は複数のファイルをつないだものでよい（宣言の途中で切れても、読み取りは止まらない）。
    /// </remarks>
    private static class CSharpStringShapes
    {
        /// <summary>本文のすべての文字列リテラルの形</summary>
        public static List<string> Read(string text)
        {
            var result = new List<string>();
            var index = 0;

            while (index < text.Length)
            {
                if (!SkipNonString(text, ref index))
                {
                    ReadChain(text, ref index, result);
                }
            }

            return result;
        }

        /// <summary>
        /// 位置がコメント・文字リテラル・ほかの文字なら読み飛ばして true、文字列リテラルの始まりなら位置を動かさずに false
        /// </summary>
        private static bool SkipNonString(string text, ref int index)
        {
            var c = text[index];

            if (c == '/' && index + 1 < text.Length && text[index + 1] == '/')
            {
                var end = text.IndexOf('\n', index);
                index = end < 0 ? text.Length : end + 1;

                return true;
            }

            if (c == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = end < 0 ? text.Length : end + 2;

                return true;
            }

            if (c == '\'')
            {
                SkipCharLiteral(text, ref index);

                return true;
            }

            if (IsStringStart(text, index))
            {
                return false;
            }

            index++;

            return true;
        }

        /// <summary>位置が文字列リテラルの始まり（<c>"</c>・<c>$"</c>・<c>@"</c>・<c>$@"</c>・<c>@$"</c>・<c>$$"""</c> など）か</summary>
        private static bool IsStringStart(string text, int index)
        {
            var c = text[index];

            if (c == '"')
            {
                return true;
            }

            if ((c != '$' && c != '@') || (index > 0 && IsIdentifierChar(text[index - 1])))
            {
                return false;
            }

            var k = index;

            while (k < text.Length && (text[k] == '$' || text[k] == '@'))
            {
                k++;
            }

            return k < text.Length && text[k] == '"';
        }

        private static void SkipCharLiteral(string text, ref int index)
        {
            index++;

            while (index < text.Length && text[index] != '\'' && text[index] != '\n')
            {
                if (text[index] == '\\')
                {
                    index++;
                }

                index++;
            }

            index++;
        }

        /// <summary>文字列リテラルと、それに <c>+</c> で続く式の鎖を 1 つの形として読む</summary>
        private static void ReadChain(string text, ref int index, List<string> result)
        {
            var shape = new StringBuilder(ReadString(text, ref index));

            while (TryConsumePlus(text, ref index))
            {
                SkipWhitespace(text, ref index);

                if (index < text.Length && IsStringStart(text, index))
                {
                    shape.Append(ReadString(text, ref index));

                    continue;
                }

                shape.Append(ShapeHole);
                SkipOperand(text, ref index, result);
            }

            result.Add(shape.ToString());
        }

        /// <summary>空白の後ろが単独の <c>+</c>（<c>++</c>・<c>+=</c> でない）なら、それを読んで true</summary>
        private static bool TryConsumePlus(string text, ref int index)
        {
            var k = index;
            SkipWhitespace(text, ref k);

            if (
                k < text.Length
                && text[k] == '+'
                && (k + 1 >= text.Length || (text[k + 1] != '+' && text[k + 1] != '='))
            )
            {
                index = k + 1;

                return true;
            }

            return false;
        }

        /// <summary>
        /// <c>+</c> で続く式を読み飛ばす（括弧の対応を数え、深さ 0 の <c>+ , ; ) ] }</c> の手前で止まる。中の文字列リテラルは別の形として読む）
        /// </summary>
        private static void SkipOperand(string text, ref int index, List<string> result)
        {
            var depth = 0;

            while (index < text.Length)
            {
                var c = text[index];

                if (
                    depth == 0
                    && (
                        c is ',' or ';' or ')' or ']' or '}'
                        || (c == '+' && IsSinglePlus(text, index))
                    )
                )
                {
                    return;
                }

                if (c is '(' or '[' or '{')
                {
                    depth++;
                    index++;
                }
                else if (c is ')' or ']' or '}')
                {
                    depth--;
                    index++;
                }
                else if (!SkipNonString(text, ref index))
                {
                    ReadChain(text, ref index, result);
                }
            }
        }

        private static bool IsSinglePlus(string text, int index) =>
            index + 1 >= text.Length || (text[index + 1] != '+' && text[index + 1] != '=');

        private static void SkipWhitespace(string text, ref int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }
        }

        /// <summary>文字列リテラル 1 つを読み、穴を <see cref="ShapeHole"/> にした中身を返す</summary>
        private static string ReadString(string text, ref int index)
        {
            var dollars = 0;
            var verbatim = false;

            while (index < text.Length && (text[index] == '$' || text[index] == '@'))
            {
                if (text[index] == '$')
                {
                    dollars++;
                }
                else
                {
                    verbatim = true;
                }

                index++;
            }

            var quotes = 0;

            while (index + quotes < text.Length && text[index + quotes] == '"')
            {
                quotes++;
            }

            var content = new StringBuilder();

            if (quotes >= 3 && !verbatim)
            {
                index += quotes;
                var close = new string('"', quotes);

                while (
                    index < text.Length && string.CompareOrdinal(text, index, close, 0, quotes) != 0
                )
                {
                    if (
                        dollars > 0
                        && string.CompareOrdinal(text, index, new string('{', dollars), 0, dollars)
                            == 0
                    )
                    {
                        index += dollars;
                        SkipInterpolation(text, ref index);
                        index += dollars - 1;
                        content.Append(ShapeHole);

                        continue;
                    }

                    content.Append(text[index]);
                    index++;
                }

                index += quotes;

                return content.ToString();
            }

            if (quotes == 2 && !verbatim)
            {
                index += 2;

                return "";
            }

            index++;

            while (index < text.Length)
            {
                var c = text[index];

                if (verbatim)
                {
                    if (c == '"')
                    {
                        if (index + 1 < text.Length && text[index + 1] == '"')
                        {
                            content.Append('"');
                            index += 2;

                            continue;
                        }

                        index++;

                        break;
                    }
                }
                else
                {
                    if (c == '\\')
                    {
                        content.Append(index + 1 < text.Length ? text[index + 1] : ' ');
                        index += 2;

                        continue;
                    }

                    if (c == '"')
                    {
                        index++;

                        break;
                    }

                    if (c == '\n')
                    {
                        break;
                    }
                }

                if (dollars > 0 && c == '{')
                {
                    if (index + 1 < text.Length && text[index + 1] == '{')
                    {
                        content.Append('{');
                        index += 2;

                        continue;
                    }

                    index++;
                    SkipInterpolation(text, ref index);
                    content.Append(ShapeHole);

                    continue;
                }

                if (dollars > 0 && c == '}' && index + 1 < text.Length && text[index + 1] == '}')
                {
                    content.Append('}');
                    index += 2;

                    continue;
                }

                content.Append(c);
                index++;
            }

            return content.ToString();
        }

        /// <summary>補間の穴の中を、閉じる <c>}</c> の後ろまで読み飛ばす（中の文字列リテラルと文字リテラルも読み飛ばす）</summary>
        private static void SkipInterpolation(string text, ref int index)
        {
            var depth = 1;

            while (index < text.Length && depth > 0)
            {
                if (IsStringStart(text, index))
                {
                    ReadString(text, ref index);

                    continue;
                }

                if (text[index] == '\'')
                {
                    SkipCharLiteral(text, ref index);

                    continue;
                }

                if (text[index] == '{')
                {
                    depth++;
                }
                else if (text[index] == '}')
                {
                    depth--;
                }

                index++;
            }
        }
    }
}
