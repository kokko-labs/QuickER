namespace QuickER.Mcp;

/// <summary>ER 図のツールの引数のうち、図へ書く名前か型の表記を運ぶものの一覧（ツールの名前ごと）</summary>
/// <remarks>
/// <para>
/// 入口の検査（改行・制御文字を断る。判定と文は Model の <c>NameControlCharacters.DescribeArguments</c>）が読む一覧で、
/// MCP のツールホスト・内蔵チャットのツール・内蔵チャットの <c>set_query</c> が同じ一覧を通す。
/// </para>
/// <para>
/// 対象は、図に新しく書く名前（表名・列名・一意制約名・外部キーの制約名・クエリ名）と型の表記だけ。既存の表・列を引く引数
/// （<c>table_name</c> で表を指す呼び出しなど）は、改行を含めば見つからないとして断られるので入れない。説明・メモ・条件・SQL は
/// 改行が正当なので入れない。
/// </para>
/// </remarks>
public static class ToolNameArguments
{
    /// <summary>名前・型の表記を運ぶ引数の無いツールの一覧（空）</summary>
    private static readonly string[] None = [];

    /// <summary>ツールの名前から、名前・型の表記を運ぶ引数の名前を返す（無いツールは空）</summary>
    /// <param name="toolName">ツールの名前</param>
    public static IReadOnlyList<string> For(string toolName) =>
        toolName switch
        {
            ErDiagramToolNames.AddEntity => ["table_name"],
            ErDiagramToolNames.SetEntityProperty => ["new_table_name"],
            ErDiagramToolNames.AddColumn => ["column_name", "data_type"],
            ErDiagramToolNames.SetColumnProperty => ["data_type"],
            ErDiagramToolNames.AddRelationship => ["constraint_name"],
            ErDiagramToolNames.SetRelationshipProperty => ["new_constraint_name"],
            ErDiagramToolNames.SetUniqueConstraint => ["name"],
            ErDiagramToolNames.SetQuery => ["query_name"],
            _ => None,
        };
}
