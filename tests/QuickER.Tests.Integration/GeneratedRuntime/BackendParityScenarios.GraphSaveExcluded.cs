using System.Collections.Generic;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// グラフ保存の外のリレーション（印 <c>ExcludeFromGraphSave</c>）と論理の制約（<c>IsLogical</c>）のシナリオ。図の
/// <c>customers</c> → <c>customer_notes</c>（論理の外部キー・印あり）と、メモの論理の一意制約
/// <c>UQ_customer_notes_customer_title</c>（<c>customer_id</c>, <c>note_title</c>）で組む
/// </summary>
/// <remarks>
/// <para>
/// グラフ保存（書く・消す・<c>MarkAdded(includeChildren: true)</c> の印）は印のリレーションを辿らず、名前付きクエリの Include は
/// 辿る。論理の外部キーと一意制約は DB に無いので、どの実装先（インメモリを含む）も破る書き込みを受け、照会
/// （<c>CheckUniquenessAsync</c>・<c>CheckReferencesAsync</c>）は数える。メモの <c>RowState</c> は、グラフの歩きが届かないので、
/// メモを置いたスロットの根として表明する。
/// </para>
/// <para>
/// <c>ExecuteDeleteAsync(cascadeDelete: true)</c> は顧客のカスケードが自己参照で循環するので、どの実装先も断る（シナリオ
/// <c>execute-delete-cyclic-cascade-matches-nothing</c>）。印の子が残ることはグラフ保存の削除で表明し、一括削除はカスケードなしの
/// 形で、DB が論理の外部キーで断らないことを表明する。乱数の生成器は <c>customer_notes</c> を作らない（作らない形の宣言
/// <c>graph-save-excluded-relationship</c>）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>グラフ保存の外の子のシナリオの種（顧客 1・2 と、顧客 1 のメモ 500・501、顧客 2 のメモ 502）</summary>
    private static IReadOnlyList<ParityOp> NoteSeeds =>
        [
            new SeedOp(new CustomerRow(1, "Alice")),
            new SeedOp(new CustomerRow(2, "Bob")),
            new SeedOp(new CustomerNoteRow(500, 1, "a", Attachment: [0xA1])),
            new SeedOp(new CustomerNoteRow(501, 1, "b")),
            new SeedOp(new CustomerNoteRow(502, 2, "c")),
        ];

    /// <summary>メモの論理の外部キーの参照（照会の戻り値の 1 行）</summary>
    private const string CustomerNotesRef =
        "FK_customer_notes_customers:customer_notes:(CustomerId)->(CustomerId):NoAction";

    /// <summary>メモの論理の一意制約の違反（照会の戻り値の 1 行）</summary>
    private const string NoteTitleViolation =
        "violations=[UQ_customer_notes_customer_title:(CustomerId,NoteTitle)]";

    private static IEnumerable<ParityScenario> GraphSaveExcludedScenarios()
    {
        // 親のグラフ保存は、印の子を書かない：Added のメモは挿入されず、Updated のメモは変わらず、Removed のメモは消えない。
        // 保存の後もメモの RowState は変わらない。リモートは要求の JSON がメモを運んでもサーバーが書かない
        yield return new(
            "graph-save-excluded-children-are-not-written",
            NoteSeeds,
            [
                new LoadOp(S, "customers", 1),
                new AddNoteOp(S, "NA", new CustomerNoteRow(510, 1, "new"), RowState.Added),
                new AddNoteOp(S, "NU", new CustomerNoteRow(500, 1, "changed"), RowState.Updated),
                new AddNoteOp(S, "NR", new CustomerNoteRow(501, 1, "b"), RowState.Removed),
                new EditCustomerOp(S, 1, Note: "edited"),
                new SaveOp(S),
                ParityExpect.Outcome("excluded-save-writes-only-parent", "rows=1"),
                ParityExpect.StateKeys(
                    "excluded-save-keeps-notes-as-they-were",
                    "customers/1",
                    "customers/2",
                    "customer_notes/500",
                    "customer_notes/501",
                    "customer_notes/502"
                ),
                ParityExpect.StateRow(
                    "excluded-save-writes-parent",
                    "customers/1",
                    "note='edited'"
                ),
                ParityExpect.StateRow(
                    "excluded-save-leaves-updated-note",
                    "customer_notes/500",
                    "title='a'",
                    "attachment=A1"
                ),
                ParityExpect.RootState("excluded-added-note-stays-added", "NA", RowState.Added),
                ParityExpect.RootState(
                    "excluded-updated-note-stays-updated",
                    "NU",
                    RowState.Updated
                ),
                ParityExpect.RootState(
                    "excluded-removed-note-stays-removed",
                    "NR",
                    RowState.Removed
                ),
            ]
        );

        // MarkAdded(includeChildren: true) は、カスケードの子（注文）に印を付け、印の子（メモ）には付けない。保存は顧客と
        // 注文だけを挿入する
        yield return new(
            "graph-save-excluded-children-are-not-marked-by-mark-added",
            NoteSeeds,
            [
                new NewRootOp(S, new CustomerRow(3, "Cy"), RowState.Unchanged),
                new AddChildOp(S, "customers/3", new OrderRow(30, 3, 1m), RowState.Unchanged),
                new AddNoteOp(S, "N", new CustomerNoteRow(520, 3, "x"), RowState.Unchanged),
                new MarkAddedWithChildrenOp(S),
                ParityExpect.RootState("mark-added-marks-root", S, RowState.Added),
                ParityExpect.SlotRowState(
                    "mark-added-marks-cascade-child",
                    S,
                    "orders/30",
                    RowState.Added
                ),
                ParityExpect.RootState("mark-added-leaves-excluded-child", "N", RowState.Unchanged),
                new SaveOp(S),
                ParityExpect.Outcome("mark-added-save-writes-root-and-cascade-child", "rows=2"),
                ParityExpect.StateKeys(
                    "mark-added-save-skips-excluded-child",
                    "customers/1",
                    "customers/2",
                    "customers/3",
                    "orders/30",
                    "customer_notes/500",
                    "customer_notes/501",
                    "customer_notes/502"
                ),
            ]
        );

        // 根のグラフ保存の削除（cascadeDelete: true）は、印の子を消さない（メモがコレクションにあっても、DB にだけあっても）。
        // 論理の外部キーなので DB も親の削除を断らない
        yield return new(
            "graph-save-excluded-children-are-kept-by-root-delete",
            NoteSeeds,
            [
                new LoadOp(S, "customers", 1),
                new AddNoteOp(S, "N", new CustomerNoteRow(500, 1, "a"), RowState.Unchanged),
                new MarkRemovedOp(S, "customers/1"),
                new SaveOp(S, new ParitySaveOptions(CascadeDelete: true)),
                ParityExpect.Outcome("root-delete-deletes-only-root", "rows=1"),
                ParityExpect.StateKeys(
                    "root-delete-keeps-excluded-children",
                    "customers/2",
                    "customer_notes/500",
                    "customer_notes/501",
                    "customer_notes/502"
                ),
                ParityExpect.RootState(
                    "root-delete-leaves-excluded-child-state",
                    "N",
                    RowState.Unchanged
                ),
            ]
        );

        // 一括削除（カスケードなし）は、論理の外部キーで参照される顧客も消し、メモを残す（DB に外部キーが無い。全機能面なので
        // リモートでは流れない）
        yield return new(
            "graph-save-excluded-children-are-kept-by-execute-delete",
            NoteSeeds,
            [
                new ExecuteDeleteCustomersOp(CascadeDelete: false),
                ParityExpect.Outcome("execute-delete-deletes-referenced-customers", "rows=2"),
                ParityExpect.StateKeys(
                    "execute-delete-keeps-excluded-children",
                    "customer_notes/500",
                    "customer_notes/501",
                    "customer_notes/502"
                ),
            ]
        );

        // 名前付きクエリの Include は印の子を取る（子の無い顧客は空）。逆向きの親参照はどの実装先も埋めない
        yield return new(
            "graph-save-excluded-children-are-read-by-named-query-include",
            [.. NoteSeeds, new SeedOp(new CustomerRow(3, "Cy"))],
            [
                new ListWithNotesOp(1),
                ParityExpect.Outcome(
                    "named-include-reads-excluded-children",
                    "rows=["
                        + "customers/1 name=Alice note=null code='K1' referrer=null notes=["
                        + "(customer_notes/500 customer=1 title='a' up=none),"
                        + "(customer_notes/501 customer=1 title='b' up=none)] | "
                        + "customers/2 name=Bob note=null code='K2' referrer=null notes=["
                        + "(customer_notes/502 customer=2 title='c' up=none)] | "
                        + "customers/3 name=Cy note=null code='K3' referrer=null notes=[]]"
                ),
            ]
        );

        // 印の子の除外 blob：EF Core は読む（docs に書いてある違い）。リモートは、サーバーが EF Core でも未取得（null）で届く
        // （StripExcludedFromGraph がグラフ保存の外のナビゲーションも歩く）。基準と比べず実装先ごとの期待で書く
        yield return new(
            "graph-save-excluded-children-blob-is-stripped-from-named-query-include",
            NoteSeeds,
            [
                new ListWithNotesOp(1, IncludeBlob: true),
                ParityExpect.OutcomeByKind(
                    "named-include-excluded-child-blob-unset",
                    ExcludedNotesWithBlob("null"),
                    efCore: ExcludedNotesWithBlob("A1")
                ),
            ],
            CompareWithBaseline: false
        );

        // 論理の一意制約を破る挿入は、どの実装先も受ける（インメモリも断らない）。照会はどの実装先もその制約を名指す
        yield return new(
            "graph-save-excluded-logical-unique-is-accepted-and-reported",
            NoteSeeds,
            [
                new InsertOp(new CustomerNoteRow(503, 1, "a")),
                ParityExpect.Succeeds("logical-unique-insert-is-accepted"),
                ParityExpect.StateKeys(
                    "logical-unique-insert-writes-duplicate",
                    "customers/1",
                    "customers/2",
                    "customer_notes/500",
                    "customer_notes/501",
                    "customer_notes/502",
                    "customer_notes/503"
                ),
                new CheckUniquenessOp(new CustomerNoteRow(503, 1, "a"), Stored: true),
                ParityExpect.Outcome(
                    "logical-unique-stored-duplicate-is-reported",
                    NoteTitleViolation
                ),
                new CheckUniquenessOp(new CustomerNoteRow(504, 2, "c")),
                ParityExpect.Outcome(
                    "logical-unique-unsaved-duplicate-is-reported",
                    NoteTitleViolation
                ),
                new CheckUniquenessOp(new CustomerNoteRow(505, 2, "a")),
                ParityExpect.Outcome("logical-unique-other-customer-is-free", "violations=[]"),
            ]
        );

        // 参照の照会は、論理の外部キー・印の外部キーで参照するメモを数える（メモの無い顧客は数えない）
        yield return new(
            "graph-save-excluded-logical-foreign-key-is-counted-by-reference-check",
            [.. NoteSeeds, new SeedOp(new CustomerRow(3, "Cy"))],
            [
                new CheckReferencesOp(new CustomerRow(1, "Alice")),
                ParityExpect.Outcome("logical-reference-counted", Refs(CustomerNotesRef)),
                new CheckReferencesOp(new CustomerRow(3, "Cy")),
                ParityExpect.Outcome("logical-reference-absent", Refs()),
            ]
        );
    }

    /// <summary>メモの除外 blob を書いた Include の戻り値（メモ 500 の blob を <paramref name="note500Blob"/> で書く）</summary>
    private static string ExcludedNotesWithBlob(string note500Blob) =>
        "rows=["
        + "customers/1 name=Alice note=null code='K1' referrer=null notes=["
        + $"(customer_notes/500 customer=1 title='a' attachment={note500Blob} up=none),"
        + "(customer_notes/501 customer=1 title='b' attachment=null up=none)] | "
        + "customers/2 name=Bob note=null code='K2' referrer=null notes=["
        + "(customer_notes/502 customer=2 title='c' attachment=null up=none)]]";
}
