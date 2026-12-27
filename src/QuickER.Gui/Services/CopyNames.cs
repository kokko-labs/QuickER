using QuickER.CodeGen.CSharp;
using QuickER.Dialects;

namespace QuickER.Services;

/// <summary>表の複製・貼り付けと、列の貼り付けで付ける名前</summary>
/// <remarks>
/// <para>
/// 複製と貼り付けは断らず、使える名前に直して必ず通す。取り込んだ図には、手では入力できない名前の表・列があり、断ると
/// それを複製できなくなる。
/// </para>
/// <para>
/// 名前は <c>元の名前_Copy</c>・<c>元の名前_Copy2</c>…。長すぎれば元の名前（テーブル名は表の部分）の後ろを切る。
/// 文字や前置きのために番号を付けても使えない名前は、元の名前を捨てて QuickER が付ける名前から作る。
/// </para>
/// </remarks>
internal static class CopyNames
{
    /// <summary>複製に付ける名前を決める</summary>
    /// <param name="original">元の名前</param>
    /// <param name="fallback">元の名前から作れないときに使う名前（それ自体は使える名前）</param>
    /// <param name="isTable">テーブル名か</param>
    /// <param name="findRefusal">名前を断る理由を返す関数（受け付けるなら <c>null</c>）</param>
    public static string Find(
        string original,
        string fallback,
        bool isTable,
        Func<string, NameInputRefusal?> findRefusal
    )
    {
        foreach (var stem in (string[])[original, fallback])
        {
            for (var number = 1; ; number++)
            {
                var suffix = number == 1 ? "_Copy" : $"_Copy{number}";

                if (Shorten(stem, suffix, isTable) is not { } candidate)
                {
                    break;
                }

                if (findRefusal(candidate) is not { } refusal)
                {
                    return candidate;
                }

                // ぶつかる相手のない理由は、番号を変えても消えない
                if (refusal.Counterpart == NameInputCounterpart.None)
                {
                    break;
                }
            }
        }

        throw new InvalidOperationException($"No copy name was accepted for '{fallback}'.");
    }

    /// <summary>元の名前の後ろを、語尾を足しても長さの上限に収まるまで切った名前（切る所が無くなれば <c>null</c>）</summary>
    private static string? Shorten(string stem, string suffix, bool isTable)
    {
        var (schema, name) = isTable ? SchemaQualifiedName.Split(stem) : (null, stem);
        var prefix = schema is null ? string.Empty : $"{schema}.";

        while (!string.IsNullOrWhiteSpace(name))
        {
            var candidate = prefix + name + suffix;

            if (
                PortableNameLimits.Find(candidate, isTable)
                is not (PortableNameViolation.TooLong or PortableNameViolation.TableFileNameTooLong)
            )
            {
                return candidate;
            }

            // サロゲートの組の途中では切らない
            name = name[
                ..^(name.Length > 1 && char.IsSurrogatePair(name, name.Length - 2) ? 2 : 1)
            ];
        }

        return null;
    }
}
