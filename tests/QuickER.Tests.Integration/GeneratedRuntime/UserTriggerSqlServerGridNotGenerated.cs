using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// SQL Server の保存の途中で行が書かれる網と、外のトランザクションの組が作らない形の宣言（QuickER.Tests にもリンクで入るので、
/// Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型・直す区切りの名前・BCL だけを参照する）。</remarks>
internal static class UserTriggerSqlServerGridNotGenerated
{
    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "UserTriggerSqlServerGrid",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ParitySqlServerSaves")],
            [
                NotGenerated
                    .Accepted(
                        "own-row-after-delete",
                        "削除の文の途中で、消した行自身を書く組",
                        "AFTER トリガーと After フックが走る時点で、行はもう無い",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell("消した行を書く文は 1 行にも当たらず、どのセルでも何も変えない"),
                NotGenerated
                    .Accepted(
                        "single-write-other-row",
                        "直接の CRUD と一括挿入の途中で、手元のほかの行を書く組",
                        "1 回の呼び出しが版を持つのは渡した行だけで、ほかの行の版が進むのは、ほかの利用者の更新と同じになる",
                        "`BackendParitySqlServerRuntimeTests`（行 `user-trigger-sqlserver-touch-parent-delete-graph`）"
                    )
                    .WithoutCell("ほかの行の版を同じ呼び出しで書かないので、どのセルにも無い"),
                NotGenerated
                    .Accepted(
                        "write-under-removed-parent",
                        "親と一緒に消す子の、挿入と更新の途中で親を書く組",
                        "削除する親の下の子には、挿入も更新も流れない",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell("きっかけの文がどのセルでも流れない"),
                NotGenerated
                    .Accepted(
                        "after-hook-outside-graph-save",
                        "直接の CRUD と一括挿入の途中で、After フックが行を書く組",
                        "Save フックはグラフ保存だけが呼ぶ",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell("フックがどのセルでも動かない"),
                NotGenerated
                    .Accepted(
                        "bulk-update-and-delete",
                        "一括の更新・削除（ExecuteUpdate・ExecuteDelete）の途中で行を書く組",
                        "エンティティを受け取らないので、版も状態も手元に無い。戻り値の件数は決まった形のケースが受け持つ",
                        "`BackendParitySqlServerRuntimeTests`（行 `user-trigger-sqlserver-after-audit-bulk`）"
                    )
                    .WithoutCell("手元の行と比べるものが無い"),
                NotGenerated
                    .Accepted(
                        "unversioned-other-row",
                        "行バージョンの列を持たない、ほかの行を書く組",
                        "書き手は値を変えないので、版の無い行には何も起きない",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell("版の無い行は、書かれたことを見分ける値を持たない"),
                NotGenerated
                    .Accepted(
                        "instead-of-trigger",
                        "INSTEAD OF トリガーが文を置き換える組",
                        "同じ文を流し直すトリガーは決まった形のケースが受け持つ。別の表へ移すトリガーは、元の表に行が残らない点で、網の AFTER トリガーが自分の行を消す形と同じ"
                            + "（ON DELETE CASCADE の外部キーを持つ表には、INSTEAD OF UPDATE・DELETE を張れない）",
                        "`BackendParitySqlServerRuntimeTests`（行 `user-trigger-sqlserver-instead-of-direct` / `user-trigger-sqlserver-instead-of-graph`）"
                    )
                    .WithoutCell("行が無くなる結果は、網の自分の行を消す組が同じセルで見る"),
                NotGenerated
                    .Pending(
                        "outer-transaction-not-enlisting",
                        "外のトランザクションに加わらない実装先（QuickER 版の SQLite・インメモリ・リモート）を TransactionScope で囲む組",
                        GraphSaveRedesignSlices.Record,
                        "外を巻き戻しても保存は残るのが正しい。docs に書き、テストで固定する",
                        NotGenerated.Unguarded
                    )
                    .InCells(["GraphSave"], "AdoSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Pending(
                        "outer-transaction-not-enlisting-efcore",
                        "EF Core 版の SQLite を TransactionScope で囲む組",
                        GraphSaveRedesignSlices.EfCore,
                        "QuickER 版の SQLite と同じく、外を巻き戻しても保存は残るのが正しい。docs に書き、テストで固定する",
                        NotGenerated.Unguarded
                    )
                    .InCells(["GraphSave"], "EfCoreSqlite"),
                NotGenerated
                    .Pending(
                        "outer-transaction-direct-sync",
                        "サーバーへ直結した双方向同期を TransactionScope で囲む組",
                        GraphSaveRedesignSlices.Record,
                        "サーバーの書き込みだけが巻き戻り、端末が送信済みとするので、同期を始める前に断るのが正しい。流すには同期のシナリオの置き場が要る",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell(
                        "機能 × 実装先の行列は、同期を転送ごとに分け、外のトランザクションを軸に持たない"
                    ),
            ]
        )
        {
            NoAreaReason =
                "トリガーと外のトランザクションは DB の側の形で、台帳の領域の軸（実装先・関係の形）で答える形でない",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
