using QuickER.Dialects;

namespace QuickER.Model;

/// <summary>テーブル名・カラム名を、図のほかの名前に依らず受け付けない理由の判定の正本</summary>
/// <remarks>
/// <para>
/// プロパティパネルと列一覧の名前の設定口・検索の置換（1 件ずつと一括）・ツールの <c>add_entity</c> と
/// <c>set_entity_property</c>（MCP のホストと内蔵チャット）が、この判定だけを通す。写すと、画面で断る名前をツールが図へ入れるか、
/// ツールが設定口の断った名前を「変更した」と答える。
/// </para>
/// <para>
/// 同じ名前の重複（<see cref="SchemaNames"/>）と、識別子の長さの上限・対象 DBMS が表せない文字（受け付けて知らせる）は理由にしない。
/// 図のファイルの読込・取込・元に戻す・やり直すは通さない（前からこうした名前を持つ図も開ける）。
/// </para>
/// </remarks>
public static class NameRefusals
{
    /// <summary>新しい名前を受け付けない理由（受け付けるなら null）</summary>
    /// <param name="oldName">今の名前（新しく足すテーブルなら null）</param>
    /// <param name="newName">新しい名前</param>
    /// <param name="isTable">テーブル名か（カラム名なら偽）</param>
    /// <remarks>
    /// 前から空だったスキーマ・テーブルの部分は理由にしない（この書き換えが空にしたのではない。理由にすると、
    /// 前からそうした名前を持つテーブルの、ほかの部分だけを直せない）。名前を変えない確定は、呼び出し側が先に除く。
    /// </remarks>
    public static NameRefusal? Find(string? oldName, string newName, bool isTable)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            return NameRefusal.Empty;
        }

        if (NameControlCharacters.Contains(newName))
        {
            return NameRefusal.ControlCharacter;
        }

        if (!isTable)
        {
            return null;
        }

        var (oldSchema, oldTable) = oldName is null
            ? (null, null)
            : SchemaQualifiedName.Split(oldName);
        var (newSchema, newTable) = SchemaQualifiedName.Split(newName);

        return BecomesEmpty(oldSchema, newSchema) || BecomesEmpty(oldTable, newTable)
            ? NameRefusal.EmptyTablePart
            : null;

        // スキーマの部分が無い（null）のは空ではない。無かった所に空の部分ができるのは、この書き換えが作った空
        static bool BecomesEmpty(string? before, string? after) =>
            after is not null
            && string.IsNullOrWhiteSpace(after)
            && (before is null || !string.IsNullOrWhiteSpace(before));
    }

    /// <summary>ツールの引数のテーブル名を、片側が空のために受け付けないときの英語の 1 文（受け付けるなら null）</summary>
    /// <param name="argumentName">テーブル名を運ぶ引数の名前</param>
    /// <param name="oldName">今の名前（新しく足すテーブルなら null）</param>
    /// <param name="newName">引数の値</param>
    /// <remarks>
    /// MCP のツールホストと内蔵チャットのツールが、どの変更よりも前に呼び、文をそのまま失敗の応答にする（同じ判定と同じ文）。
    /// 空の名前と置けない文字は、どちらのホストもこれより前に自分の文で断る。
    /// </remarks>
    public static string? DescribeTableArgument(
        string argumentName,
        string? oldName,
        string newName
    ) =>
        Find(oldName, newName, isTable: true) is NameRefusal.EmptyTablePart
            ? $"The {argumentName} argument would leave the schema part or the table part of the name empty. The first '.' in a table name separates the schema from the table, and both parts need a name; nothing was changed."
            : null;
}

/// <summary>名前を受け付けない理由</summary>
public enum NameRefusal
{
    /// <summary>名前が空になる</summary>
    Empty,

    /// <summary>テーブル名のスキーマの部分か、テーブルの部分が空になる</summary>
    EmptyTablePart,

    /// <summary>改行などの、名前に置けない文字が入る</summary>
    ControlCharacter,
}
