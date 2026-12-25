using System;
using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>トリガーの世界で表へ張る、利用者のトリガーの種類</summary>
public enum UserTriggerKind
{
    /// <summary>AFTER の挿入・更新・削除で、動いた行を監査の表へ 1 行ずつ書く</summary>
    AfterAudit,

    /// <summary>BEFORE の挿入・更新・削除で、動いた行を監査の表へ 1 行ずつ書く</summary>
    BeforeAudit,

    /// <summary>AFTER の挿入と memo の更新で、動いた行の memo の末尾に <c>+</c> を 1 つだけ足す（末尾がもう <c>+</c> なら足さない）</summary>
    AfterRewrite,
}

/// <summary>
/// 生成コードが QuickER の外で張られたトリガーのある表へ書くときの世界（区切り db-triggers）：注文と明細の表へ張るトリガーの DDL と、
/// 監査の表の読み方
/// </summary>
/// <remarks>
/// <para>
/// 監査のトリガーは <see cref="AuditTable"/> へ「表:操作:主キー」を書き、<see cref="AuditReadSql"/> はそれを表・操作・主キーの順に
/// 並べて 1 つの文字列にする。実装先は文の順を自分で決める（EF Core の <c>SaveChanges</c> など）ので、書いた順でなく値の順で比べる。
/// </para>
/// <para>
/// 書き換えのトリガーは、動いた行の memo を書き換える。生成コードはトリガーが書き換えた普通の列をエンティティへ読み戻さない
/// （docs の「トリガーのある表」）ので、書き換えは保存先の行にだけ現れる。シナリオは memo を書く手だけで更新し、実装先が書く列の
/// 違い（EF Core は変わった列だけを書く）が書き換えの回数を変えないようにする。
/// </para>
/// <para>
/// 今は SQLite の DDL だけを持つ。SQL Server・PostgreSQL・MySQL・Oracle の DDL は、Docker で流す段（0.9.0 の後の段 A）で足す。
/// </para>
/// </remarks>
public static class UserTriggerWorld
{
    /// <summary>監査のトリガーが書く表の名前</summary>
    public const string AuditTable = "trigger_audit";

    /// <summary>SQLite で張る種類（どれも表の中身と件数を変えずに書き込みが通る、と測った種類）</summary>
    public static IReadOnlyList<UserTriggerKind> SqliteKinds { get; } =
    [UserTriggerKind.AfterAudit, UserTriggerKind.BeforeAudit, UserTriggerKind.AfterRewrite];

    /// <summary>シナリオの名前に入れる種類の綴り</summary>
    public static string Slug(UserTriggerKind kind) =>
        kind switch
        {
            UserTriggerKind.AfterAudit => "after-audit",
            UserTriggerKind.BeforeAudit => "before-audit",
            UserTriggerKind.AfterRewrite => "after-rewrite",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    /// <summary>種類が監査の表へ書くか（監査の 2 種類）</summary>
    public static bool Audits(UserTriggerKind kind) => kind != UserTriggerKind.AfterRewrite;

    /// <summary>監査の表を、表・操作・主キーの順に「表:操作:主キー」をカンマでつないだ 1 つの値として読む SQL（行が無ければ空文字列）</summary>
    public const string AuditReadSql =
        "SELECT COALESCE(group_concat(entry, ','), '') FROM (SELECT tbl || ':' || op || ':' || row_id AS entry FROM "
        + AuditTable
        + " ORDER BY tbl, op, row_id)";

    /// <summary>
    /// SQLite の注文（orders）と明細（order_lines）へ、指定した種類のトリガーを張る DDL の文（監査の種類は監査の表も作る）
    /// </summary>
    public static IReadOnlyList<string> SqliteDdl(UserTriggerKind kind) =>
        kind switch
        {
            UserTriggerKind.AfterAudit => SqliteAuditDdl("AFTER"),
            UserTriggerKind.BeforeAudit => SqliteAuditDdl("BEFORE"),
            // 挿入のトリガーの中の UPDATE は更新のトリガーを動かす（recursive_triggers が切でも止まるのは同じトリガーだけ）ので、
            // どちらも末尾が + の memo には足さない
            UserTriggerKind.AfterRewrite =>
            [
                "CREATE TRIGGER user_orders_rewrite_insert AFTER INSERT ON orders "
                    + RewriteCondition
                    + " BEGIN "
                    + RewriteStatement,
                "CREATE TRIGGER user_orders_rewrite_update AFTER UPDATE OF memo ON orders "
                    + RewriteCondition
                    + " BEGIN "
                    + RewriteStatement,
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    /// <summary>書き換えのトリガーが動く条件（memo の末尾がまだ + でない）</summary>
    private const string RewriteCondition = "WHEN NEW.memo IS NULL OR substr(NEW.memo, -1) <> '+'";

    /// <summary>書き換えのトリガーの本体（動いた行の memo の末尾に + を足す）</summary>
    private const string RewriteStatement =
        "UPDATE orders SET memo = COALESCE(NEW.memo, '') || '+' WHERE order_id = NEW.order_id; END;";

    /// <summary>明細の削除で、その注文の金額（一括削除の条件の列）を 0 にする SQLite の AFTER トリガー</summary>
    public const string SqliteConditionColumnDdl =
        "CREATE TRIGGER user_order_lines_zero_amount AFTER DELETE ON order_lines BEGIN "
        + "UPDATE orders SET amount = 0 WHERE order_id = OLD.order_id; END;";

    /// <summary>注文の削除を断る（制約違反のエラーで文を止める）SQLite の BEFORE トリガー</summary>
    public const string SqliteRefuseOrderDeleteDdl =
        "CREATE TRIGGER user_orders_refuse_delete BEFORE DELETE ON orders BEGIN "
        + "SELECT RAISE(ABORT, 'orders are kept'); END;";

    /// <summary><see cref="SqliteRefuseOrderDeleteDdl"/> のトリガーを外す文</summary>
    public const string SqliteAllowOrderDeleteDdl = "DROP TRIGGER user_orders_refuse_delete;";

    /// <summary>明細 100 の削除で、同じ注文のほかの明細も消す SQLite の AFTER トリガー</summary>
    public const string SqliteDeleteSiblingLineDdl =
        "CREATE TRIGGER user_order_lines_delete_sibling AFTER DELETE ON order_lines WHEN OLD.line_id = 100 BEGIN "
        + "DELETE FROM order_lines WHERE order_id = OLD.order_id; END;";

    /// <summary>明細 101 の削除を、エラーにせずに行わない SQLite の BEFORE トリガー（文は 0 件で終わり、行は残る）</summary>
    public const string SqliteIgnoreLineDeleteDdl =
        "CREATE TRIGGER user_order_lines_ignore_delete BEFORE DELETE ON order_lines WHEN OLD.line_id = 101 BEGIN "
        + "SELECT RAISE(IGNORE); END;";

    /// <summary>監査の表と、注文・明細の挿入・更新・削除の監査のトリガー 6 つを作る SQLite の DDL の文</summary>
    private static IReadOnlyList<string> SqliteAuditDdl(string timing)
    {
        List<string> ddl =
        [
            "CREATE TABLE "
                + AuditTable
                + " (seq INTEGER PRIMARY KEY AUTOINCREMENT, tbl TEXT NOT NULL, op TEXT NOT NULL, row_id INTEGER NOT NULL);",
        ];

        foreach (var (table, key) in new[] { ("orders", "order_id"), ("order_lines", "line_id") })
        {
            ddl.Add(SqliteAuditTrigger(timing, table, key, "INSERT", "I", "NEW"));
            ddl.Add(SqliteAuditTrigger(timing, table, key, "UPDATE", "U", "NEW"));
            ddl.Add(SqliteAuditTrigger(timing, table, key, "DELETE", "D", "OLD"));
        }

        return ddl;
    }

    /// <summary>1 つの表の 1 つの操作の監査のトリガー</summary>
    private static string SqliteAuditTrigger(
        string timing,
        string table,
        string key,
        string statement,
        string op,
        string row
    ) =>
        $"CREATE TRIGGER user_{table}_audit_{op} {timing} {statement} ON {table} BEGIN "
        + $"INSERT INTO {AuditTable} (tbl, op, row_id) VALUES ('{table}', '{op}', {row}.{key}); END;";
}
