using QuickER.Dialects;

namespace QuickER.Model;

/// <summary>テーブル名・カラム名を、図のほかの名前に依らず受け付けない理由の判定の正本</summary>
/// <remarks>
/// <para>
/// 名前の入力の判定（QuickER.CodeGen.CSharp の <c>NameInputRules</c>）が、画面とツールの全部の入口のために呼ぶ。
/// </para>
/// <para>
/// 同じ名前の重複（<see cref="SchemaNames"/>）と、長さ・文字の上限（<see cref="PortableNameLimits"/>）は、ここでは見ない。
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
