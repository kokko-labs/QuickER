namespace QuickER.Tests.Mcp.Tools;

/// <summary>断るのが正しい呼び出しの理由の種類</summary>
internal enum ToolRefusalKind
{
    /// <summary>簡易 DSL はスカラーの戻り形を書けない</summary>
    DslCannotReturnScalar,

    /// <summary>その戻り形では使わない項目</summary>
    UnusedForReturns,

    /// <summary>その実装方式では使わない項目（戻り形との組で決まる Include を含む）</summary>
    UnusedForImplementation,

    /// <summary>多対多のリレーションが持てない項目</summary>
    ManyToManyCannotHave,
}

/// <summary>断るのが正しい呼び出し 1 件</summary>
/// <param name="Kind">理由の種類</param>
/// <param name="Answer">答えに出る断りの文の一部（中立の表示言語。両ホストで同じ）</param>
internal sealed record ToolRefusal(ToolRefusalKind Kind, string Answer);

/// <summary>「渡した値は図に入るか答えが名指しする」の行のうち、断るのが正しいものの宣言</summary>
/// <remarks>
/// 断った呼び出しは図を変えないので、値の照合だけでは、正しい呼び出しまで断るようになっても緑のまま残る。
/// 宣言に無い断り・宣言したのに断らない・宣言と違う理由の断りの 3 つとも赤にする。
/// </remarks>
internal static class ToolRoundTripRefusals
{
    private static readonly string[] AnyImplementation = ["dsl", "sql", "manual"];

    private static readonly string[] NotDsl = ["sql", "manual"];

    /// <summary>行の Id → 断る理由</summary>
    public static IReadOnlyDictionary<string, ToolRefusal> Declared { get; } =
        QueryRefusals()
            .Concat(RelationshipRefusals())
            .ToDictionary(pair => pair.Id, pair => pair.Refusal, StringComparer.Ordinal);

    /// <summary>断った行の食い違い（宣言に無い・理由が違う）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="answer">答え</param>
    public static IEnumerable<string> CheckRefused(string id, string answer)
    {
        if (!Declared.TryGetValue(id, out var refusal))
        {
            yield return $"断るのが正しいと宣言していない呼び出しを断った（答え: {answer}）";
        }
        else if (!answer.Contains(refusal.Answer, StringComparison.Ordinal))
        {
            yield return $"宣言した理由（{refusal.Kind}＝「{refusal.Answer}」）と違う理由で断った（答え: {answer}）";
        }
    }

    /// <summary>成功と答えた行の食い違い（断ると宣言している）</summary>
    /// <param name="id">行の Id</param>
    /// <param name="answer">答え</param>
    public static IEnumerable<string> CheckAccepted(string id, string answer)
    {
        if (Declared.TryGetValue(id, out var refusal))
        {
            yield return $"断ると宣言した呼び出し（{refusal.Kind}）を受け付けた（答え: {answer}）";
        }
    }

    private static IEnumerable<(string Id, ToolRefusal Refusal)> QueryRefusals()
    {
        // 簡易 DSL のスカラーは、どの項目を付けても断る
        foreach (
            var refused in Query(
                ["dsl"],
                ["scalar"],
                [
                    "condition",
                    "sql",
                    "parameters",
                    "parameters-list",
                    "parameters-mixed-marks",
                    "order_by",
                    "paging",
                    "scalar_type",
                    "result_type_name",
                    "fields",
                    "fields-from-column",
                    "includes",
                    "include_graph",
                ],
                ToolRefusalKind.DslCannotReturnScalar,
                "the scalar return shape cannot be expressed with the simple DSL"
            )
        )
        {
            yield return refused;
        }

        foreach (
            var refused in Query(
                    AnyImplementation,
                    ["list", "single", "count", "scalar"],
                    ["fields", "fields-from-column", "result_type_name"],
                    ToolRefusalKind.UnusedForReturns,
                    "allowed only when returns is 'projection'"
                )
                .Concat(
                    Query(
                        AnyImplementation,
                        ["list", "single", "count", "projection"],
                        ["scalar_type"],
                        ToolRefusalKind.UnusedForReturns,
                        "'scalar_type' is allowed only when returns is 'scalar'"
                    )
                )
                .Concat(
                    Query(
                        AnyImplementation,
                        ["single", "count", "scalar"],
                        ["paging"],
                        ToolRefusalKind.UnusedForReturns,
                        "paging can only be used when the return shape is a list or a projection"
                    )
                )
                .Concat(
                    Query(
                        ["dsl"],
                        ["count"],
                        ["order_by"],
                        ToolRefusalKind.UnusedForReturns,
                        "order_by is only valid when returns is"
                    )
                )
                .Concat(
                    Query(
                        NotDsl,
                        ["list", "single", "count", "scalar", "projection"],
                        ["order_by"],
                        ToolRefusalKind.UnusedForImplementation,
                        "'order_by' is allowed only when implementation is 'dsl'"
                    )
                )
                .Concat(
                    Query(
                        NotDsl,
                        ["list", "single", "count", "scalar", "projection"],
                        ["includes", "include_graph"],
                        ToolRefusalKind.UnusedForImplementation,
                        "is allowed only when returns is 'list' or 'single' and implementation is 'dsl'"
                    )
                )
                .Concat(
                    Query(
                        ["dsl"],
                        ["count", "projection"],
                        ["includes", "include_graph"],
                        ToolRefusalKind.UnusedForReturns,
                        "is allowed only when returns is 'list' or 'single' and implementation is 'dsl'"
                    )
                )
                .Concat(
                    Query(
                        ["dsl"],
                        ["projection"],
                        ["fields"],
                        ToolRefusalKind.UnusedForImplementation,
                        "must reference a source column when using the simple DSL"
                    )
                )
                .Concat(
                    Query(
                        ["dsl"],
                        ["list", "single", "count", "projection"],
                        ["parameters-mixed-marks"],
                        ToolRefusalKind.UnusedForImplementation,
                        "can accept null only in a raw SQL or manual query"
                    )
                )
                .Concat(
                    Query(
                        NotDsl,
                        ["list", "single", "count", "scalar", "projection"],
                        ["parameters-mixed-marks"],
                        ToolRefusalKind.UnusedForImplementation,
                        "can drop its condition only in a simple DSL query"
                    )
                )
        )
        {
            // 簡易 DSL のスカラーは上で宣言した
            if (!refused.Id.StartsWith("query-applied-dsl-scalar-", StringComparison.Ordinal))
            {
                yield return refused;
            }
        }
    }

    private static IEnumerable<(string Id, ToolRefusal Refusal)> Query(
        string[] implementations,
        string[] returns,
        string[] items,
        ToolRefusalKind kind,
        string answer
    ) =>
        from implementation in implementations
        from shape in returns
        from item in items
        select ($"query-applied-{implementation}-{shape}-{item}", new ToolRefusal(kind, answer));

    private static IEnumerable<(string Id, ToolRefusal Refusal)> RelationshipRefusals()
    {
        // 変えた後の種別が多対多になる呼び出し
        string[] targets =
        [
            "add-ManyToMany",
            "set-ManyToMany-to-same",
            "set-ManyToMany-to-ManyToMany",
            "set-OneToOne-to-ManyToMany",
            "set-OneToMany-to-ManyToMany",
        ];

        foreach (var target in targets)
        {
            yield return (
                $"relationship-applied-{target}-graph-save",
                new(
                    ToolRefusalKind.ManyToManyCannotHave,
                    "exclude_from_graph_save cannot be true for a ManyToMany relationship"
                )
            );

            foreach (var columns in new[] { "columns", "non-key-columns" })
            {
                yield return (
                    $"relationship-applied-{target}-{columns}",
                    new(
                        ToolRefusalKind.ManyToManyCannotHave,
                        "source_columns and target_columns cannot be given for a ManyToMany relationship"
                    )
                );
            }

            foreach (var action in new[] { "on-delete", "on-update" })
            {
                yield return (
                    $"relationship-applied-{target}-{action}",
                    new(
                        ToolRefusalKind.ManyToManyCannotHave,
                        "on_delete and on_update must be NO ACTION for a ManyToMany relationship"
                    )
                );
            }
        }
    }
}
