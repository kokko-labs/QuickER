using QuickER.CodeGen.CSharp;

namespace QuickER.ViewModels;

/// <summary>プロパティパネルと列一覧の名前の書き換えを、受け付けなかったことを知らせるイベント引数</summary>
/// <param name="refusal">受け付けない理由（<see cref="NameInputRules"/>）</param>
/// <param name="currentName">変えずに残した今の名前（名前の無い制約なら空）</param>
/// <param name="tableName">列の名前の書き換えなら、その列を持つテーブル名。ほかの名前なら <c>null</c></param>
/// <param name="isConstraintName">制約名（一意制約の名前・外部キーの制約名）の書き換えか</param>
public sealed class NameChangeRejectedEventArgs(
    NameInputRefusal refusal,
    string currentName,
    string? tableName = null,
    bool isConstraintName = false
) : EventArgs
{
    /// <summary>受け付けない理由</summary>
    public NameInputRefusal Refusal { get; } = refusal;

    /// <summary>変えずに残した今の名前（名前の無い制約なら空）</summary>
    public string CurrentName { get; } = currentName;

    /// <summary>列の名前の書き換えなら、その列を持つテーブル名。テーブル名・制約名の書き換えなら <c>null</c></summary>
    public string? TableName { get; } = tableName;

    /// <summary>制約名の書き換えの拒否か</summary>
    public bool IsConstraintName { get; } = isConstraintName;

    /// <summary>列の名前の書き換えの拒否に、その列を持つテーブル名を添えた引数を作る</summary>
    /// <param name="tableName">列を持つテーブル名</param>
    public NameChangeRejectedEventArgs InTable(string tableName) =>
        new(Refusal, CurrentName, tableName, IsConstraintName);
}
