using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>ツール（MCP のホストと内蔵チャット）の、名前を書く引数の検査</summary>
/// <remarks>
/// <para>
/// 両ホストは、どの変更よりも前にここを通し、返った英語の文をそのまま失敗の応答にする。判定は画面の名前の欄と同じ
/// <see cref="NameInputRules"/>、文は <see cref="NameInputMessages"/>。ホストごとに書くと、同じ名前への答えが割れる。
/// </para>
/// <para>
/// 名前の無い（空の）引数は、どのホストもこれより前に自分の文で断るか、名前を外す指定として扱う。
/// </para>
/// </remarks>
public static class ToolNameInputs
{
    /// <summary>新しい表の名前を断る文（受け付けるなら <c>null</c>）</summary>
    /// <param name="diagram">足す前の図</param>
    /// <param name="tableName">表の名前</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    public static string? DescribeNewTable(
        ErDiagram diagram,
        string tableName,
        string argumentName
    ) =>
        Describe(
            NameInputRules.FindForNewTable(diagram, new Entity { TableName = tableName }),
            argumentName
        );

    /// <summary>新しい列の名前を断る文（受け付けるなら <c>null</c>）</summary>
    /// <param name="diagram">足す前の図</param>
    /// <param name="tableId">列を足す表の Id</param>
    /// <param name="columnName">列の名前</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    public static string? DescribeNewColumn(
        ErDiagram diagram,
        Guid tableId,
        string columnName,
        string argumentName
    ) =>
        Describe(
            NameInputRules.FindForNewColumn(diagram, tableId, new Column { Name = columnName }),
            argumentName
        );

    /// <summary>新しい一意制約の名前を断る文（受け付けるか、名前が無ければ <c>null</c>）</summary>
    /// <param name="diagram">足す前の図</param>
    /// <param name="tableId">一意制約を足す表の Id</param>
    /// <param name="constraint">足す一意制約</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    public static string? DescribeNewUniqueConstraint(
        ErDiagram diagram,
        Guid tableId,
        UniqueConstraint constraint,
        string argumentName
    ) =>
        Describe(
            NameInputRules.FindForNewUniqueConstraint(diagram, tableId, constraint),
            argumentName
        );

    /// <summary>図の要素の新しい名前を断る文（受け付けるか、綴りが変わらなければ <c>null</c>）</summary>
    /// <param name="diagram">変える前の図</param>
    /// <param name="elementId">名前を変える要素の Id</param>
    /// <param name="currentName">今の名前（名前の無い制約なら空か <c>null</c>）</param>
    /// <param name="newName">新しい名前（名前を外すなら空か <c>null</c>）</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    /// <remarks>綴りの変わらない指定は断らない（取り込んだ使えない名前を持つ要素の、ほかの項目を変えられるように）。</remarks>
    public static string? DescribeRename(
        ErDiagram diagram,
        Guid elementId,
        string? currentName,
        string? newName,
        string argumentName
    )
    {
        var stored = SchemaNames.ToStoredForm(newName);

        return
            string.IsNullOrEmpty(stored)
            || string.Equals(stored, currentName, StringComparison.Ordinal)
            ? null
            : Describe(NameInputRules.FindForRename(diagram, elementId, stored), argumentName);
    }

    /// <summary>新しいリレーションの制約名を決める（指定された名前か、無ければ図のどの制約名ともぶつからない既定名）</summary>
    /// <param name="diagram">足す前の図</param>
    /// <param name="relationship">足すリレーション（<see cref="Relationship.ConstraintName"/> は指定された名前か <c>null</c>）</param>
    /// <param name="childTable">参照する側（子）のテーブル名</param>
    /// <param name="parentTable">参照される側（親）のテーブル名</param>
    /// <param name="childColumnNames">外部キーを構成する子の列名（宣言順）</param>
    /// <param name="argumentName">名前を運ぶ引数</param>
    /// <returns>
    /// 決めた名前と、指定された名前を断る文。断る名前を黙って付け替えない（その名前での <c>remove_relationship</c> が外れる）
    /// </returns>
    public static (string? Name, string? Refusal) ResolveNewForeignKey(
        ErDiagram diagram,
        Relationship relationship,
        string childTable,
        string parentTable,
        IReadOnlyList<string> childColumnNames,
        string argumentName
    )
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(relationship);

        if (!string.IsNullOrWhiteSpace(relationship.ConstraintName))
        {
            return (
                relationship.ConstraintName,
                Describe(NameInputRules.FindForNewRelationship(diagram, relationship), argumentName)
            );
        }

        var limit = IdentifierLengthLimits.ForDiagramTarget(diagram.TargetDbms);

        return (
            ConstraintNames.UniqueForeignKey(
                childTable,
                parentTable,
                childColumnNames,
                ConstraintNames.CollectExisting(diagram, limit),
                limit
            ),
            null
        );
    }

    private static string? Describe(NameInputRefusal? refusal, string argumentName) =>
        refusal is null ? null : NameInputMessages.DescribeToolArgument(refusal, argumentName);
}
