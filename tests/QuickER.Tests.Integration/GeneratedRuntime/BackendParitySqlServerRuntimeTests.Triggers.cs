using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server の表に利用者が張るトリガーの種類</summary>
public enum SqlServerTriggerKind
{
    /// <summary>トリガーなし（対照）</summary>
    None,

    /// <summary>行ごとに監査の表へ書く AFTER トリガー（NOCOUNT なし＝文の件数に監査の行が混ざる）</summary>
    AfterAudit,

    /// <summary>書いた行の名前を書き換える AFTER トリガー（版がトリガーの中でもう一度進む）</summary>
    AfterRewrite,

    /// <summary>文ごとに監査の表へ 1 行書く AFTER トリガー（行に当たらない文でも 1 行書く・NOCOUNT なし）</summary>
    StatementLog,

    /// <summary>同じ文を流し直し、行ごとに監査の表へ書く INSTEAD OF トリガー（gadgets だけ・NOCOUNT なし＝文の件数に監査の行が混ざる）</summary>
    InsteadOf,

    /// <summary>
    /// メモの削除で、その gadget を書く（値は変えない）AFTER トリガー（gadget の版が、同じ保存の先の削除で動く。子ごと消すグラフ保存だけで流す）
    /// </summary>
    TouchParent,
}

/// <summary>トリガーの下で流す手の形</summary>
public enum SqlServerTriggerShape
{
    /// <summary>直接の CRUD（挿入した実体の更新・更新・古い版の更新・消えた行の更新・削除・無い行の削除）</summary>
    Direct,

    /// <summary>親子のグラフ保存（挿入 → 更新・削除・挿入の混ざった保存 → 保存し直し → 古い版の保存）</summary>
    Graph,

    /// <summary>
    /// 子ごと消すグラフ保存（普通の削除・他者が変えた根の削除・その強制上書き・他者が消したメモを含む全件必須の削除）
    /// </summary>
    DeleteGraph,

    /// <summary>一括挿入とカスケードの ExecuteDelete と、行に当たらない ExecuteDelete（リモートには無い）</summary>
    Bulk,

    /// <summary>代替キーの更新（EF Core 版は代替キーを自分で書く）と保存し直し（リモートでは流さない）</summary>
    AlternateKey,
}

/// <summary>実装先どうしの一致の SQL Server の系統の、トリガーの種類 × 手の形のケース</summary>
/// <param name="Kind">表に張るトリガー</param>
/// <param name="Shape">トリガーの下で流す手</param>
public sealed record SqlServerTriggerCase(SqlServerTriggerKind Kind, SqlServerTriggerShape Shape)
{
    /// <summary>ケースの名前</summary>
    public string Name =>
        "user-trigger-sqlserver-"
        + Kind switch
        {
            SqlServerTriggerKind.None => "none",
            SqlServerTriggerKind.AfterAudit => "after-audit",
            SqlServerTriggerKind.AfterRewrite => "after-rewrite",
            SqlServerTriggerKind.StatementLog => "statement-log",
            SqlServerTriggerKind.InsteadOf => "instead-of",
            SqlServerTriggerKind.TouchParent => "touch-parent",
            _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
        }
        + Shape switch
        {
            SqlServerTriggerShape.Direct => "-direct",
            SqlServerTriggerShape.Graph => "-graph",
            SqlServerTriggerShape.DeleteGraph => "-delete-graph",
            SqlServerTriggerShape.Bulk => "-bulk",
            SqlServerTriggerShape.AlternateKey => "-alternate-key",
            _ => throw new ArgumentOutOfRangeException(nameof(Shape)),
        };

    /// <summary>リモート（サーバーが EF Core 版と QuickER 版の Repository）でも流すか（リモートの面にある手だけの形）</summary>
    public bool RunsOnRemote =>
        Shape
            is SqlServerTriggerShape.Direct
                or SqlServerTriggerShape.Graph
                or SqlServerTriggerShape.DeleteGraph;

    /// <summary>
    /// 流す組（INSTEAD OF は gadgets だけに張るので、kits だけを書く代替キーの形はトリガーなしと同じになり外す。親を書くトリガーは、
    /// メモを先に消す形でだけ働く）
    /// </summary>
    public static IReadOnlyList<SqlServerTriggerCase> All { get; } =
    [
        .. Enum.GetValues<SqlServerTriggerKind>()
            .SelectMany(kind =>
                Enum.GetValues<SqlServerTriggerShape>()
                    .Select(shape => new SqlServerTriggerCase(kind, shape))
            )
            .Where(triggerCase =>
                !(
                    triggerCase.Kind == SqlServerTriggerKind.InsteadOf
                    && triggerCase.Shape == SqlServerTriggerShape.AlternateKey
                )
                && (
                    triggerCase.Kind != SqlServerTriggerKind.TouchParent
                    || triggerCase.Shape == SqlServerTriggerShape.DeleteGraph
                )
            ),
    ];

    /// <summary>名前のケース（無ければ null）</summary>
    public static SqlServerTriggerCase? Find(string name) =>
        All.FirstOrDefault(triggerCase => triggerCase.Name == name);
}

/// <summary>
/// トリガーの世界の SQL Server の系統：ConcurrencyFixture の rowversion の表（gadgets・gadget_notes・kits）に利用者のトリガーを張り、
/// 同じ手を QuickER 版・EF Core 版と、サーバーがそれぞれのリモートへ流して、戻り値・版・保存先・監査の表を比べる
/// </summary>
/// <remarks>
/// <para>
/// トリガーのある表への書き込みは、版を <c>OUTPUT</c> 句で返すと Msg 334 で断られ、件数を文の影響行数で読むとトリガーの書いた行まで
/// 数える（<c>src/QuickER.Runtime.SqlServer/CLAUDE.md</c>「行バージョンの読み戻しと版の回収」・
/// <c>src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md</c>「トリガーのある SQL Server の表への書き込み」）。ここはその両方を、
/// トリガーの種類ごとに値で固定する。
/// </para>
/// <para>
/// 監査の表は、行の識別（表・操作・キー）の重なりを除いて値の順に読む。文の分け方（EF Core 版が代替キーを別の文で書く・
/// カスケードの順）は実装先で違ってよく、どの行がどの操作を受けたかだけを比べるため。文ごとの記録は表と操作だけを読む。
/// </para>
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>トリガーを張る表とそのキーの列</summary>
    private static readonly (string Table, string Key)[] TriggerTables =
    [
        ("gadgets", "gadget_id"),
        ("gadget_notes", "note_id"),
        ("kits", "kit_id"),
    ];

    /// <summary>名前を書き換える表（名前の列 <c>name</c> を持つ表）</summary>
    private static readonly string[] RewrittenTables = ["gadgets", "kits"];

    /// <summary>種類のトリガーを張る文（1 文ずつ流す。CREATE TRIGGER はバッチの先頭に置く）</summary>
    private static IEnumerable<string> TriggerDdl(SqlServerTriggerKind kind)
    {
        if (WritesAudit(kind))
        {
            yield return "CREATE TABLE trigger_audit (seq int IDENTITY PRIMARY KEY, tbl nvarchar(30) NOT NULL, op nchar(1) NOT NULL, row_id int NULL)";
        }

        switch (kind)
        {
            case SqlServerTriggerKind.None:
                yield break;

            case SqlServerTriggerKind.AfterAudit:
                foreach (var (table, key) in TriggerTables)
                {
                    yield return $"CREATE TRIGGER user_{table}_audit ON {table} AFTER INSERT, UPDATE, DELETE AS BEGIN "
                        + $"INSERT INTO trigger_audit (tbl, op, row_id) SELECT N'{table}', CASE WHEN EXISTS (SELECT 1 FROM deleted) THEN N'U' ELSE N'I' END, {key} FROM inserted "
                        + $"UNION ALL SELECT N'{table}', N'D', {key} FROM deleted WHERE NOT EXISTS (SELECT 1 FROM inserted); END";
                }

                break;

            case SqlServerTriggerKind.StatementLog:
                foreach (var (table, _) in TriggerTables)
                {
                    yield return $"CREATE TRIGGER user_{table}_log ON {table} AFTER INSERT, UPDATE, DELETE AS BEGIN "
                        + $"INSERT INTO trigger_audit (tbl, op, row_id) VALUES (N'{table}', N'S', NULL); END";
                }

                break;

            case SqlServerTriggerKind.AfterRewrite:
                foreach (
                    var (table, key) in TriggerTables.Where(t => RewrittenTables.Contains(t.Table))
                )
                {
                    // 名前が + で終わる行は書き換えない（書き換えた行をもう一度書き換えない）
                    yield return $"CREATE TRIGGER user_{table}_rewrite ON {table} AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; "
                        + $"UPDATE d SET name = d.name + N'+' FROM {table} d JOIN inserted i ON d.{key} = i.{key} WHERE RIGHT(d.name, 1) <> N'+'; END";
                }

                break;

            case SqlServerTriggerKind.InsteadOf:
                // gadget_notes は ON DELETE CASCADE の外部キーを持つので INSTEAD OF UPDATE / DELETE を張れず、gadgets だけに張る
                yield return "CREATE TRIGGER user_gadgets_instead_insert ON gadgets INSTEAD OF INSERT AS BEGIN "
                    + "INSERT INTO gadgets (gadget_id, name, attachment) SELECT gadget_id, name, attachment FROM inserted; "
                    + "INSERT INTO trigger_audit (tbl, op, row_id) SELECT N'gadgets', N'I', gadget_id FROM inserted; END";
                yield return "CREATE TRIGGER user_gadgets_instead_update ON gadgets INSTEAD OF UPDATE AS BEGIN "
                    + "UPDATE d SET name = i.name, attachment = i.attachment FROM gadgets d JOIN inserted i ON d.gadget_id = i.gadget_id; "
                    + "INSERT INTO trigger_audit (tbl, op, row_id) SELECT N'gadgets', N'U', gadget_id FROM inserted; END";
                yield return "CREATE TRIGGER user_gadgets_instead_delete ON gadgets INSTEAD OF DELETE AS BEGIN "
                    + "DELETE d FROM gadgets d JOIN deleted x ON d.gadget_id = x.gadget_id; "
                    + "INSERT INTO trigger_audit (tbl, op, row_id) SELECT N'gadgets', N'D', gadget_id FROM deleted; END";
                break;

            case SqlServerTriggerKind.TouchParent:
                yield return "CREATE TRIGGER user_gadget_notes_touch_parent ON gadget_notes AFTER DELETE AS BEGIN SET NOCOUNT ON; "
                    + "UPDATE g SET name = g.name FROM gadgets g WHERE g.gadget_id IN (SELECT gadget_id FROM deleted); END";
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    /// <summary>種類のトリガーが監査の表へ書くか（行ごと・文ごとの AFTER と INSTEAD OF）</summary>
    private static bool WritesAudit(SqlServerTriggerKind kind) =>
        kind
            is SqlServerTriggerKind.AfterAudit
                or SqlServerTriggerKind.StatementLog
                or SqlServerTriggerKind.InsteadOf;

    /// <summary>空のスキーマから表を作り、種類のトリガーを張る</summary>
    private async Task ResetWithTriggersAsync(SqlServerTriggerKind kind)
    {
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);

        foreach (var statement in TriggerDdl(kind))
        {
            await _fixture.ExecuteAsync(statement, Ct);
        }
    }

    /// <summary>ケースを、QuickER 版か EF Core（<paramref name="remote"/> なら、サーバーがその Repository のリモート）で流す</summary>
    private async Task<IReadOnlyList<string>> TriggerAsync(
        SqlServerTriggerCase triggerCase,
        bool efCore,
        RemoteServer? remote = null
    )
    {
        await ResetWithTriggersAsync(triggerCase.Kind);

        if (triggerCase.Shape == SqlServerTriggerShape.AlternateKey)
        {
            return
            [
                .. await AlternateKeyAsync(
                    efCore,
                    graphSave: false,
                    referenced: false,
                    stale: false,
                    ConcurrencyMode.Optimistic
                ),
                .. await TriggerAuditAsync(triggerCase.Kind, "audit"),
            ];
        }

        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, [])
            : new CompanionHost(Build(efCore, withHooks: false), null);
        List<string> lines = triggerCase.Shape switch
        {
            SqlServerTriggerShape.Direct => await TriggerDirectAsync(host),
            SqlServerTriggerShape.Graph => await TriggerGraphAsync(host),
            SqlServerTriggerShape.DeleteGraph => await TriggerDeleteGraphAsync(host),
            SqlServerTriggerShape.Bulk => await TriggerBulkAsync(triggerCase.Kind, host),
            _ => throw new ArgumentOutOfRangeException(nameof(triggerCase)),
        };

        return
        [
            .. lines,
            .. await StateAsync(),
            .. await NotesStateAsync(),
            .. await TriggerAuditAsync(triggerCase.Kind, "audit"),
        ];
    }

    /// <summary>
    /// 直接の CRUD：gadget 1〜4 を挿入し、挿入した 3 をそのまま更新・1 を読んで更新・他者が名前を変えた 2 を更新・
    /// 他者が消した 4 を更新・1 を消す・無い 99 を消す
    /// </summary>
    private async Task<List<string>> TriggerDirectAsync(CompanionHost host)
    {
        var gadgets = host.Client.GetRequiredService<IGadgetRemoteRepository>();
        List<string> lines = [];

        foreach (var id in new[] { 1, 2, 4 })
        {
            await gadgets.InsertAsync(NewGadget(id, $"g{id}"), Ct);
        }

        // 挿入した実体の版がトリガーの後の版なら、そのまま更新できる
        var inserted = NewGadget(3, "g3");
        await gadgets.InsertAsync(inserted, Ct);
        inserted.Name = NameValue.Create("direct");
        lines.Add(
            await TriggerStepAsync(
                "update-inserted",
                () => gadgets.UpdateAsync(inserted, cancellationToken: Ct)
            )
        );

        var loaded = (await gadgets.GetByIdAsync(GadgetIdValue.Create(1), Ct))!;
        loaded.Name = NameValue.Create("edited");
        lines.Add(
            await TriggerStepAsync(
                "update",
                () => gadgets.UpdateAsync(loaded, cancellationToken: Ct)
            )
        );

        var stale = (await gadgets.GetByIdAsync(GadgetIdValue.Create(2), Ct))!;
        await _fixture.ExecuteAsync("UPDATE gadgets SET name = N'other' WHERE gadget_id = 2", Ct);
        stale.Name = NameValue.Create("mine");
        lines.Add(
            await TriggerStepAsync(
                "update-stale",
                () => gadgets.UpdateAsync(stale, cancellationToken: Ct)
            )
        );

        var gone = (await gadgets.GetByIdAsync(GadgetIdValue.Create(4), Ct))!;
        await _fixture.ExecuteAsync("DELETE FROM gadgets WHERE gadget_id = 4", Ct);
        gone.Name = NameValue.Create("gone");
        lines.Add(
            await TriggerStepAsync(
                "update-gone",
                () => gadgets.UpdateAsync(gone, cancellationToken: Ct)
            )
        );

        lines.Add(
            await TriggerStepAsync("delete", () => gadgets.DeleteAsync(GadgetIdValue.Create(1), Ct))
        );
        lines.Add(
            await TriggerStepAsync(
                "delete-missing",
                () => gadgets.DeleteAsync(GadgetIdValue.Create(99), Ct)
            )
        );

        return lines;
    }

    /// <summary>
    /// グラフ保存：gadget 1 とメモ 10・11 を挿入し、同じ実体で名前とメモ 10 を変えメモ 11 を消しメモ 12 を足して保存し、
    /// もう一度名前を変えて保存し、他者が名前を変えた後に保存する
    /// </summary>
    private async Task<List<string>> TriggerGraphAsync(CompanionHost host)
    {
        var gadgets = host.Client.GetRequiredService<IGadgetRemoteRepository>();
        var root = NewGadget(1, "g1");
        var first = NewNote(10, 1, "n10");
        var second = NewNote(11, 1, "n11");
        root.MarkAdded();
        first.MarkAdded();
        second.MarkAdded();
        root.GadgetNotes.Add(first);
        root.GadgetNotes.Add(second);
        List<string> lines =
        [
            await OutcomeAsync(() => gadgets.SaveAsync(root, cancellationToken: Ct)),
        ];

        // 挿入で書き戻した版のまま、更新・削除・挿入を混ぜて保存する
        root.Name = NameValue.Create("edited");
        root.MarkUpdated();
        first.Note = NoteValue.Create("e10");
        first.MarkUpdated();
        second.MarkRemoved();
        var added = NewNote(12, 1, "n12");
        added.MarkAdded();
        root.GadgetNotes.Add(added);
        lines.Add(await OutcomeAsync(() => gadgets.SaveAsync(root, cancellationToken: Ct)));

        root.Name = NameValue.Create("again");
        root.MarkUpdated();
        lines.Add(
            "again " + await OutcomeAsync(() => gadgets.SaveAsync(root, cancellationToken: Ct))
        );

        await _fixture.ExecuteAsync("UPDATE gadgets SET name = N'other' WHERE gadget_id = 1", Ct);
        root.Name = NameValue.Create("lost");
        root.MarkUpdated();
        lines.Add(
            "stale " + await OutcomeAsync(() => gadgets.SaveAsync(root, cancellationToken: Ct))
        );

        return lines;
    }

    /// <summary>
    /// 子ごと消すグラフ保存：gadget 1〜4 とメモを 2 件ずつ入れ、読み直した gadget とメモを全部消す保存を、そのまま（1）・他者が名前を
    /// 変えた後（2）・同じく変えた後の強制上書き（3）・他者がメモ 41 を消した後の全件必須（4）で流す
    /// </summary>
    private async Task<List<string>> TriggerDeleteGraphAsync(CompanionHost host)
    {
        var gadgets = host.Client.GetRequiredService<IGadgetRemoteRepository>();
        var notes = host.Client.GetRequiredService<IGadgetNoteRemoteRepository>();
        List<string> lines = [];

        foreach (var id in new[] { 1, 2, 3, 4 })
        {
            await gadgets.InsertAsync(NewGadget(id, $"g{id}"), Ct);
            await notes.InsertAsync(NewNote(id * 10, id, $"n{id}0"), Ct);
            await notes.InsertAsync(NewNote(id * 10 + 1, id, $"n{id}1"), Ct);
        }

        foreach (
            var (id, label, others, options) in new (int, string, string?, SaveOptions)[]
            {
                (1, "delete", null, new SaveOptions()),
                (
                    2,
                    "delete-stale",
                    "UPDATE gadgets SET name = N'other' WHERE gadget_id = 2",
                    new SaveOptions()
                ),
                (
                    3,
                    "delete-stale-forced",
                    "UPDATE gadgets SET name = N'other' WHERE gadget_id = 3",
                    new SaveOptions { Mode = ConcurrencyMode.ForceOverwrite }
                ),
                (
                    4,
                    "delete-gone-note",
                    "DELETE FROM gadget_notes WHERE note_id = 41",
                    new SaveOptions { RequireAllOperations = true }
                ),
            }
        )
        {
            var root = (await gadgets.GetByIdAsync(GadgetIdValue.Create(id), Ct))!;
            root.MarkRemoved();

            foreach (var noteId in new[] { id * 10, id * 10 + 1 })
            {
                var note = (await notes.GetByIdAsync(NoteIdValue.Create(noteId), Ct))!;
                note.MarkRemoved();
                root.GadgetNotes.Add(note);
            }

            if (others is not null)
            {
                await _fixture.ExecuteAsync(others, Ct);
            }

            lines.Add($"{label} " + await OutcomeAsync(() => gadgets.SaveAsync(root, options, Ct)));
        }

        return lines;
    }

    /// <summary>
    /// 一括：gadget 1〜3 とメモ 10・11 を一括挿入して監査の表を読み、2 以上をカスケードで消し、行に当たらない削除をカスケードなしで流す
    /// </summary>
    private async Task<List<string>> TriggerBulkAsync(SqlServerTriggerKind kind, CompanionHost host)
    {
        var gadgets = host.Client.GetRequiredService<IGadgetRepository>();
        var notes = host.Client.GetRequiredService<IGadgetNoteRepository>();
        List<string> lines =
        [
            $"inserted={await gadgets.BulkInsertAsync([NewGadget(1, "g1"), NewGadget(2, "g2"), NewGadget(3, "g3")], Ct)}",
            $"notes-inserted={await notes.BulkInsertAsync([NewNote(10, 1, "n10"), NewNote(11, 2, "n11")], Ct)}",
            .. await TriggerAuditAsync(kind, "audit-after-bulk"),
            $"deleted={await gadgets.Query().Where(g => g.GadgetId.Value >= 2).ExecuteDeleteAsync(cascadeDelete: true, Ct)}",
            $"deleted-none={await gadgets.Query().Where(g => g.GadgetId.Value >= 100).ExecuteDeleteAsync(cascadeDelete: false, Ct)}",
        ];

        return lines;
    }

    /// <summary>真偽を返す手の結果（または例外の型と競合の理由）</summary>
    private static async Task<string> TriggerStepAsync(string label, Func<Task<bool>> call) =>
        $"{label} {(await OutcomeAsync(async () => await call() ? 1 : 0)).Replace("rows=", "result=", StringComparison.Ordinal)}";

    /// <summary>監査の表の行の識別（表・操作・キー）の重なりを除いた並び（監査の表を持たない種類では何も返さない）</summary>
    private async Task<IReadOnlyList<string>> TriggerAuditAsync(
        SqlServerTriggerKind kind,
        string label
    )
    {
        if (!WritesAudit(kind))
        {
            return [];
        }

        await using var connection = new SqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand(
            "SELECT STRING_AGG(x, N',') WITHIN GROUP (ORDER BY x) FROM "
                + "(SELECT DISTINCT CONCAT(tbl, N':', op, N':', row_id) COLLATE Latin1_General_BIN2 AS x FROM trigger_audit) d",
            connection
        );

        return [$"{label}={await command.ExecuteScalarAsync(Ct) as string}"];
    }

    /// <summary>監査の行の並び（<c>{ラベル}={表}:{操作}:{キー},…</c>）から gadgets の行だけを残したもの</summary>
    private static string GadgetRowsOnly(string rows)
    {
        var separator = rows.IndexOf('=', StringComparison.Ordinal);

        return rows[..(separator + 1)]
            + string.Join(
                ",",
                rows[(separator + 1)..]
                    .Split(',')
                    .Where(row => row.StartsWith("gadgets:", StringComparison.Ordinal))
            );
    }

    /// <summary>トリガーのケースの基準の行（種類と形から組み立てる。書き換えは gadgets と kits の名前の末尾に + を足す）</summary>
    private static IReadOnlyList<string> TriggerExpectedLines(SqlServerTriggerCase triggerCase)
    {
        var kind = triggerCase.Kind;
        var rewrite = kind == SqlServerTriggerKind.AfterRewrite;
        string Name(string name) => rewrite ? name + "+" : name;
        string? Audit(string rows, string statements) =>
            kind switch
            {
                SqlServerTriggerKind.AfterAudit => rows,
                SqlServerTriggerKind.StatementLog => statements,
                // INSTEAD OF は gadgets だけに張るので、行ごとの監査の gadgets の行だけが残る
                SqlServerTriggerKind.InsteadOf => GadgetRowsOnly(rows),
                _ => null,
            };
        List<string> lines = triggerCase.Shape switch
        {
            SqlServerTriggerShape.Direct =>
            [
                "update-inserted result=1",
                "update result=1",
                "update-stale throws SaveConflictException reason=Modified",
                // 行の無い UpdateAsync は競合でなく false（行の有無で版の古さと分ける）
                "update-gone result=0",
                "delete result=1",
                "delete-missing result=0",
                $"gadgets/2 name={Name("other")}",
                $"gadgets/3 name={Name("direct")}",
            ],
            SqlServerTriggerShape.Graph =>
            [
                "rows=3",
                "rows=4",
                "again rows=1",
                "stale throws SaveConflictException reason=Modified",
                $"gadgets/1 name={Name("other")}",
                "gadget_notes/10 gadget=1 note=e10",
                "gadget_notes/12 gadget=1 note=n12",
            ],
            SqlServerTriggerShape.DeleteGraph =>
            [
                "delete rows=3",
                "delete-stale throws SaveConflictException reason=Modified",
                "delete-stale-forced rows=3",
                "delete-gone-note throws SaveConflictException reason=NotFound",
                $"gadgets/2 name={Name("other")}",
                $"gadgets/4 name={Name("g4")}",
                "gadget_notes/20 gadget=2 note=n20",
                "gadget_notes/21 gadget=2 note=n21",
                "gadget_notes/40 gadget=4 note=n40",
            ],
            SqlServerTriggerShape.Bulk =>
            [
                "inserted=3",
                "notes-inserted=2",
                .. Audit(
                    "audit-after-bulk=gadget_notes:I:10,gadget_notes:I:11,gadgets:I:1,gadgets:I:2,gadgets:I:3",
                    "audit-after-bulk=gadget_notes:S:,gadgets:S:"
                )
                    is { } afterBulk
                    ? [afterBulk]
                    : Array.Empty<string>(),
                "deleted=3",
                "deleted-none=0",
                $"gadgets/1 name={Name("g1")}",
                "gadget_notes/10 gadget=1 note=n10",
            ],
            SqlServerTriggerShape.AlternateKey =>
            [
                "rows=1",
                "version-matches-store=True",
                $"kits/1 code=K2 name={Name("k1")}",
                "again rows=1",
                $"kits/1 code=K2 name={Name("again")}",
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(triggerCase)),
        };
        var audit = triggerCase.Shape switch
        {
            SqlServerTriggerShape.Direct => Audit(
                "audit=gadgets:D:1,gadgets:D:4,gadgets:I:1,gadgets:I:2,gadgets:I:3,gadgets:I:4,gadgets:U:1,gadgets:U:2,gadgets:U:3",
                "audit=gadgets:S:"
            ),
            SqlServerTriggerShape.Graph => Audit(
                "audit=gadget_notes:D:11,gadget_notes:I:10,gadget_notes:I:11,gadget_notes:I:12,gadget_notes:U:10,gadgets:I:1,gadgets:U:1",
                "audit=gadget_notes:S:,gadgets:S:"
            ),
            SqlServerTriggerShape.DeleteGraph => Audit(
                "audit=gadget_notes:D:10,gadget_notes:D:11,gadget_notes:D:30,gadget_notes:D:31,gadget_notes:D:41,"
                    + "gadget_notes:I:10,gadget_notes:I:11,gadget_notes:I:20,gadget_notes:I:21,gadget_notes:I:30,"
                    + "gadget_notes:I:31,gadget_notes:I:40,gadget_notes:I:41,gadgets:D:1,gadgets:D:3,"
                    + "gadgets:I:1,gadgets:I:2,gadgets:I:3,gadgets:I:4,gadgets:U:2,gadgets:U:3",
                "audit=gadget_notes:S:,gadgets:S:"
            ),
            SqlServerTriggerShape.Bulk => Audit(
                "audit=gadget_notes:D:11,gadget_notes:I:10,gadget_notes:I:11,gadgets:D:2,gadgets:D:3,gadgets:I:1,gadgets:I:2,gadgets:I:3",
                "audit=gadget_notes:S:,gadgets:S:"
            ),
            SqlServerTriggerShape.AlternateKey => Audit("audit=kits:I:1,kits:U:1", "audit=kits:S:"),
            _ => null,
        };

        if (audit is not null)
        {
            lines.Add(audit);
        }

        return lines;
    }
}
