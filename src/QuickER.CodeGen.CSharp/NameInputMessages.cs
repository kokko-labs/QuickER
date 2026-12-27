using System.Globalization;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Dialects;

namespace QuickER.CodeGen.CSharp;

/// <summary>入力した名前を断る理由の文の正本</summary>
/// <remarks>
/// <para>
/// 画面は画面の言語で、内蔵チャットと MCP のツールは英語（<see cref="CultureInfo.InvariantCulture"/>）で、同じ文を使う。入口ごとに
/// 文を書くと、同じ名前を断る理由が入口ごとに違って見える。
/// </para>
/// <para>
/// 文は理由だけを述べる。何を変えなかったか（「テーブル名は変更しませんでした。」など）は、画面の側が後ろへ続ける。
/// </para>
/// </remarks>
public static class NameInputMessages
{
    /// <summary>断る理由の文</summary>
    /// <param name="refusal">断る理由</param>
    /// <param name="culture">文の言語（英語なら <see cref="CultureInfo.InvariantCulture"/>）</param>
    public static string Describe(NameInputRefusal refusal, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        ArgumentNullException.ThrowIfNull(culture);

        return refusal.Reason switch
        {
            NameInputRefusalReason.Empty => Text(nameof(Strings.NameInput_Empty)),
            NameInputRefusalReason.EmptyTablePart => Text(nameof(Strings.NameInput_EmptyTablePart)),
            NameInputRefusalReason.ControlCharacter => Text(
                nameof(Strings.NameInput_ControlCharacter)
            ),
            NameInputRefusalReason.Duplicate => Text(
                refusal.Counterpart == NameInputCounterpart.Table
                    ? nameof(Strings.NameInput_DuplicateTable)
                    : nameof(Strings.NameInput_DuplicateColumn),
                refusal.CounterpartName
            ),
            // 日本語の文字は UTF-8 で 3 バイト
            NameInputRefusalReason.TooLong => Text(
                nameof(Strings.NameInput_TooLong),
                refusal.Name,
                PortableNameLimits.MaxUtf8Bytes,
                PortableNameLimits.MaxUtf8Bytes / 3
            ),
            NameInputRefusalReason.TableFileNameTooLong => Text(
                nameof(Strings.NameInput_TableFileNameTooLong),
                refusal.Name
            ),
            NameInputRefusalReason.UnsupportedCharacter => Text(
                nameof(Strings.NameInput_UnsupportedCharacter),
                refusal.Name
            ),
            NameInputRefusalReason.SyncAuxiliaryPrefix => Text(
                nameof(Strings.NameInput_SyncAuxiliaryPrefix),
                SyncAuxiliaryNames.Prefix
            ),
            NameInputRefusalReason.ConstraintNameTaken => Text(
                refusal.Counterpart switch
                {
                    NameInputCounterpart.PrimaryKey => nameof(
                        Strings.NameInput_ConstraintNameTakenByPrimaryKey
                    ),
                    NameInputCounterpart.UniqueConstraint => nameof(
                        Strings.NameInput_ConstraintNameTakenByUniqueConstraint
                    ),
                    NameInputCounterpart.ForeignKey => nameof(
                        Strings.NameInput_ConstraintNameTakenByForeignKey
                    ),
                    _ => throw Unknown(refusal),
                },
                refusal.Name,
                refusal.CounterpartName
            ),
            NameInputRefusalReason.PrimaryKeyNameTaken => Text(
                refusal.Counterpart switch
                {
                    NameInputCounterpart.PrimaryKey => nameof(
                        Strings.NameInput_PrimaryKeyNameTakenByPrimaryKey
                    ),
                    NameInputCounterpart.UniqueConstraint => nameof(
                        Strings.NameInput_PrimaryKeyNameTakenByUniqueConstraint
                    ),
                    NameInputCounterpart.ForeignKey => nameof(
                        Strings.NameInput_PrimaryKeyNameTakenByForeignKey
                    ),
                    _ => throw Unknown(refusal),
                },
                refusal.Name,
                refusal.CounterpartName,
                refusal.ResultingName
            ),
            NameInputRefusalReason.GeneratedNameTaken => Text(
                refusal.Counterpart switch
                {
                    NameInputCounterpart.Table => nameof(
                        Strings.NameInput_GeneratedNameTakenByTable
                    ),
                    NameInputCounterpart.Column => nameof(
                        Strings.NameInput_GeneratedNameTakenByColumn
                    ),
                    NameInputCounterpart.Query => nameof(
                        Strings.NameInput_GeneratedNameTakenByQuery
                    ),
                    NameInputCounterpart.Relationship => nameof(
                        Strings.NameInput_GeneratedNameTakenByRelationship
                    ),
                    _ => throw Unknown(refusal),
                },
                refusal.Name,
                refusal.CounterpartName,
                refusal.ResultingName
            ),
            NameInputRefusalReason.GeneratedNameReserved => Text(
                nameof(Strings.NameInput_GeneratedNameReserved),
                refusal.Name,
                refusal.ResultingName
            ),
            _ => throw Unknown(refusal),
        };

        string Text(string key, params object?[] arguments) => Format(culture, key, arguments);
    }

    /// <summary>ツールの引数の名前を断る英語の応答（内蔵チャットと MCP で同じ文）</summary>
    /// <param name="refusal">断る理由</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    /// <remarks>制約名の重なりは、引数を省けば QuickER が空いた名前を付けることを続ける（名前を外す引数なら、外せること）。</remarks>
    public static string DescribeToolArgument(NameInputRefusal refusal, string argumentName)
    {
        ArgumentNullException.ThrowIfNull(refusal);

        if (refusal.Reason == NameInputRefusalReason.EmptyTablePart)
        {
            return $"The {argumentName} argument would leave the schema part or the table part of the name empty. The first '.' in a table name separates the schema from the table, and both parts need a name; nothing was changed.";
        }

        var reason = Describe(refusal, CultureInfo.InvariantCulture);

        if (refusal.Reason != NameInputRefusalReason.ConstraintNameTaken)
        {
            return reason;
        }

        return argumentName.StartsWith("new_", StringComparison.Ordinal)
            ? $"{reason} Choose another name, or give an empty {argumentName} to remove the stored name."
            : $"{reason} Choose another name, or omit {argumentName} to get a unique one automatically.";
    }

    /// <summary>文を、指定した言語のリソースから組む</summary>
    /// <param name="culture">言語</param>
    /// <param name="key">リソースのキー</param>
    /// <param name="arguments">埋め込む値</param>
    internal static string Format(CultureInfo culture, string key, params object?[] arguments) =>
        string.Format(
            CultureInfo.InvariantCulture,
            Strings.ResourceManager.GetString(key, culture)
                ?? throw new InvalidOperationException($"No text for {key}."),
            arguments
        );

    private static InvalidOperationException Unknown(NameInputRefusal refusal) =>
        new($"Unknown name refusal: {refusal.Reason} ({refusal.Counterpart}).");
}
