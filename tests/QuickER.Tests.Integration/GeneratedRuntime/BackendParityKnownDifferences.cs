using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>受け入れた手の差を持つ手の種類（<see cref="DeviatingOp"/> が印を付ける）</summary>
public enum ParityDeviation
{
    /// <summary>
    /// 子を持つ親（子に参照されている行）の削除＝<c>DeleteAsync(id)</c> か、子を子孫として持たないグラフ保存の削除（DB は ON DELETE の
    /// 参照動作どおりに断るか子を消す・SET NULL / SET DEFAULT なら子の外部キーを空ける。外部キーを検査しない実装先は親だけを消し、
    /// 子をそのまま残す）
    /// </summary>
    ParentDeleteWithChildren,

    /// <summary>親の無い行の挿入（DB は外部キーで断る・外部キーを検査しない実装先は挿入する）</summary>
    OrphanInsert,

    /// <summary>
    /// 子に参照されている親のキー（一意制約を参照する外部キーの代替キー）の更新（DB は ON UPDATE NO ACTION で断る・外部キーを
    /// 検査しない実装先は更新し、存在しない値を指す子を残す）
    /// </summary>
    ReferencedKeyUpdate,

    /// <summary>
    /// 子に参照されている親を、編集した依存行を同じ保存に持ったままグラフ保存で消す（DB は NO ACTION なら断り、SET NULL /
    /// SET DEFAULT なら空ける。外部キーを検査しない実装先は親だけを消す）
    /// </summary>
    DependentHeldParentDelete,

    /// <summary>参照されていない親のキー（一意制約を参照する外部キーの代替キー）の更新（EF Core は代替キーを書かない＝H1）</summary>
    AlternateKeyUpdate,

    /// <summary>Before が値を書き換えてから false を返す規則に当たる保存（EF Core＝H3・リモート＝P2-5-R1）</summary>
    HookEditsSkippedRow,

    /// <summary>Before が値を書き換えて続ける規則に当たる削除（リモート＝P2-5-R1）</summary>
    HookEditsDeletedRow,

    /// <summary>
    /// Before が値を書き換えてから飛ばす規則に当たる全件必須の保存（サーバーが断るので、リモートはフックの書き換えがクライアントへ届かない）
    /// </summary>
    HookEditsRefusedSave,

    /// <summary>
    /// NOT NULL の列への null の書き込み（除外した blob の Stream の SET NULL・NOT NULL の列が null の行の挿入。DB は断る・NOT NULL を
    /// 検査しない実装先は書く）
    /// </summary>
    NullIntoNotNull,
}

/// <summary>直す区切りのある手の差の 1 項目（実装先・手の種類・指摘・直す区切り）</summary>
public sealed record PendingDeviation(
    ParityBackendKind Backend,
    ParityDeviation Deviation,
    string Finding,
    string FixedIn
);

/// <summary>受け入れた手の差の 1 項目（実装先・手の種類・指摘・受け入れた理由）</summary>
public sealed record AcceptedDeviation(
    ParityBackendKind Backend,
    ParityDeviation Deviation,
    string Finding,
    string Reason
);

/// <summary>
/// 今わかっている実装先の違い（基準の QuickER 版と食い違うシナリオ・実装先・観点）
/// </summary>
/// <remarks>
/// <para>
/// 一覧は厳格に扱う。載っていない違いが出たら失敗し、載っている項目が違いを出さなくなっても失敗する（直したら一覧から
/// 外す）。項目は範囲＝シナリオの名前・署名＝<see cref="SignatureOf"/>（実装先と観点）で当たり、期待・実際の中身は見ない。
/// 直す区切りのある違いは <see cref="Pending"/>、直さないと決めた違いは <see cref="Accepted"/>（理由つき）で作る。
/// 照合の規則は <see cref="KnownFailureSet"/> が持つ。
/// </para>
/// </remarks>
public static class BackendParityKnownDifferences
{
    /// <summary>乱数の操作の列の違いの範囲</summary>
    public const string RandomScope = "random";

    private const ParityBackendKind EfCore = ParityBackendKind.EfCore;
    private const ParityBackendKind InMemory = ParityBackendKind.InMemory;
    private const ParityBackendKind Remote = ParityBackendKind.Remote;
    private const ParityBackendKind RemoteEfCoreOnly = ParityBackendKind.RemoteEfCoreOnly;

    /// <summary>既知の違いの一覧（決まった形のシナリオ）</summary>
    public static IReadOnlyList<KnownEntry> All { get; } =
    [
        // EF Core の SQLite は、外のトランザクションがあるだけで接続を断る（ほかの実装先は、加わらずに書く）
        .. new (string Write, string[] Aspects)[]
        {
            ("save", [.. AllSaveAspects, "hooks-before", "deleted", "expect"]),
            ("insert", ["outcome", "state", "expect"]),
            ("update", ["outcome", "expect"]),
            ("delete", ["outcome", "state", "expect"]),
            ("bulk-insert", ["outcome", "state"]),
        }.SelectMany(row =>
            row.Aspects.Select(aspect =>
                Pending(
                    BackendParityScenarios.OuterTransactionName(row.Write),
                    EfCore,
                    aspect,
                    "outer-transaction-not-enlisting-efcore",
                    SaveRedesignSlice
                )
            )
        ),
        // F4 の決定で残した差（受容・直さない）: 外した子への参照を持ったまま、その子を直接もう一度保存すると、QuickER 版・
        // インメモリ・リモートは 0 行の削除を黙認し、EF Core は行なしとして NotFound にする（「行なし削除」の既知の非対称）
        // 同じ差を、EF Core 単独で生成したサーバーのリモートも持つ（サーバーの EF Core 版 Repository の振る舞い）
        .. new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
            AcceptedAspects(
                "save-removed-child-again",
                backend,
                ["outcome", "hooks-after", "deleted"],
                "F4",
                RowlessDeleteReason
            )
        ),
        // 区切り 39 の決定（受容・直さない）: DB にある行を消し、同じキーの新しい行を足す保存は、どの実装先も同じく
        // 置き換わる（保存先・フックは一致）。EF Core は同じキーの削除と挿入を 1 つの UPDATE に畳むので、戻り値の行数だけが 1 になる
        Accepted(
            "graph-remove-and-add-same-key-roots-added-first",
            EfCore,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        Accepted(
            "graph-remove-and-add-same-key-roots-removed-first",
            EfCore,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        Accepted(
            "graph-remove-and-add-same-key-roots-added-first",
            RemoteEfCoreOnly,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        Accepted(
            "graph-remove-and-add-same-key-roots-removed-first",
            RemoteEfCoreOnly,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        .. BackendParityScenarios.ReplaceSameKeyNames.SelectMany(scenario =>
            new[] { EfCore, RemoteEfCoreOnly }.Select(backend =>
                Accepted(scenario, backend, "outcome", "区切り 39", SameKeyReplaceReason)
            )
        ),
        // 手元で先に変えた値と同じ値の新しい行で置き換える保存（直す区切りはグラフ保存の作り直し）: EF Core 版は変わった列を書かず、
        // 断らずに 0 行を返す（実測：どの列でも、どの根の並びでも、保存先に古い行が残る）
        .. BackendParityScenarios
            .ReplaceSameKeyNamesOf(RemovedRowValue.ChangedFirst)
            .SelectMany(scenario =>
                new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
                    new[]
                    {
                        Pending(
                            scenario,
                            backend,
                            "state",
                            "EFG-17",
                            SaveRedesignSlice,
                            KeptReplacedValue(scenario, "state")
                        ),
                        Pending(
                            scenario,
                            backend,
                            "expect",
                            "EFG-17",
                            SaveRedesignSlice,
                            "outcome rows=0, expected rows=1"
                        ),
                    }
                )
            ),
        // 他者が保存先の列を変えた後の置き換え・消す行が取得していない列を空にする置き換え（同じ区切り）: EF Core 版は、消す行の手元の値と
        // 同じ列を書かないので、他者の値か古い値が新しい行に残る（実測：版の無い表では例外も無い）
        .. new[] { RemovedRowValue.StoreChanged, RemovedRowValue.NotFetched }
            .SelectMany(BackendParityScenarios.ReplaceSameKeyNamesOf)
            .SelectMany(scenario =>
                new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
                    new[] { "state", "expect" }.Select(aspect =>
                        Pending(
                            scenario,
                            backend,
                            aspect,
                            "EFG-17",
                            SaveRedesignSlice,
                            KeptReplacedValue(scenario, aspect)
                        )
                    )
                )
            ),
        // 全部の列が同じ置き換え（同じ区切り）: EF Core 版は文を送らずに 0 行を返す。保存先の行をほかの書き手が消していても、行なしを
        // 知らせずに成功を返し、行は無いまま残る
        .. new[] { "added-first", "removed-first" }.SelectMany(order =>
            new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
                new[]
                {
                    Pending(
                        $"graph-replace-same-key-equal-{order}",
                        backend,
                        "outcome",
                        "EFG-17",
                        SaveRedesignSlice,
                        "rows=0"
                    ),
                    Pending(
                        $"graph-replace-same-key-equal-{order}",
                        backend,
                        "expect",
                        "EFG-17",
                        SaveRedesignSlice,
                        "outcome rows=0, expected rows=1"
                    ),
                    Pending(
                        $"graph-replace-same-key-gone-{order}",
                        backend,
                        "outcome",
                        "EFG-17",
                        SaveRedesignSlice,
                        "rows=0"
                    ),
                    Pending(
                        $"graph-replace-same-key-gone-{order}",
                        backend,
                        "state",
                        "EFG-17",
                        SaveRedesignSlice
                    ),
                    Pending(
                        $"graph-replace-same-key-gone-{order}",
                        backend,
                        "expect",
                        "EFG-17",
                        SaveRedesignSlice,
                        "outcome rows=0, expected throws SaveConflictException reason=NotFound"
                    ),
                }
            )
        ),
        // 子に参照される代替キーの値を変える置き換え（同じ区切り）: EF Core は、古い値を指す子の削除と置き換えの UPDATE に順を付けず、表の
        // 名前の順に流す。親の表名が前だと、まだ子が指している値を変える UPDATE が先に流れ、外部キーに断られる
        .. new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
            new[] { "state", "expect", "outcome", "deleted" }.Select(aspect =>
                Pending(
                    BackendParityScenarios.ReplaceReferencedCodeParentFirst,
                    backend,
                    aspect,
                    "EFG-17c",
                    SaveRedesignSlice,
                    aspect is "outcome" or "expect" ? "throws store-rejected" : null
                )
            )
        ),
        .. ReplacedRowWithLine(),
        Accepted(
            "remote-replace-same-key-none-skipped-inserts-new-child",
            EfCore,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        Accepted(
            "remote-replace-same-key-none-skipped-inserts-new-child",
            RemoteEfCoreOnly,
            "outcome",
            "区切り 39",
            SameKeyReplaceReason
        ),
        // リモートの断られた保存（受容・直さない）: リモートの Save フックはサーバーのエンティティで走り、書き換えた値は保存の
        // 応答が運ぶ。断られた保存は値を運ばないので、Before のフックが書き換えた顧客の code はクライアントのメモリに戻らない
        // （保存先と戻り値はそろう）
        Accepted(
            "h1-hook-rewrites-referenced-alternate-key",
            Remote,
            "slots",
            "リモートの断られた保存",
            RemoteRejectedSaveReason
        ),
        Accepted(
            "h1-hook-rewrites-referenced-alternate-key",
            RemoteEfCoreOnly,
            "slots",
            "リモートの断られた保存",
            RemoteRejectedSaveReason
        ),
        // After が SQL で消した行を直した保存も断られるので、After が書き換えた値は同じ理由でクライアントに届かない
        .. new[] { "default", "force-overwrite", "insert-when-missing" }.SelectMany(name =>
            new[] { Remote, RemoteEfCoreOnly }.Select(backend =>
                Accepted(
                    $"hook-after-deletes-row-then-edits-{name}",
                    backend,
                    "slots",
                    "リモートの断られた保存",
                    RemoteRejectedSaveReason
                )
            )
        ),
        // Before が子を外すか、ほかの親へ移した保存（直す区切りはグラフ保存の作り直しの EF Core の分）: EF Core は、フックが変えた
        // コレクションを自分の控えで読む。外した子を書いて元のコレクションへ戻し、移した子はフックを呼ばずに書いて Added のまま残す
        .. new (string Scenario, ParityBackendKind Backend, string[] Aspects)[]
        {
            (
                BackendParityScenarios.HookTakesLineOutName,
                EfCore,
                ["outcome", "state", "slots", "hooks-before", "hooks-after", "expect"]
            ),
            (
                BackendParityScenarios.HookTakesLineOutName,
                RemoteEfCoreOnly,
                ["outcome", "state", "hooks-before", "hooks-after", "expect"]
            ),
            (
                BackendParityScenarios.HookMovesLineName,
                EfCore,
                ["slots", "hooks-before", "hooks-after", "expect"]
            ),
            (
                BackendParityScenarios.HookMovesLineName,
                RemoteEfCoreOnly,
                ["hooks-before", "hooks-after", "expect"]
            ),
        }.SelectMany(row =>
            row.Aspects.Select(aspect =>
                Pending(row.Scenario, row.Backend, aspect, "GS3-3", SaveRedesignSlice)
            )
        ),
        // サーバーの Before が子を外すか、ほかの親へ移した保存（受容・直さない）: 応答は行の値と状態を運び、コレクションの中身は運ばない
        .. new[]
        {
            BackendParityScenarios.HookTakesLineOutName,
            BackendParityScenarios.HookMovesLineName,
        }.SelectMany(scenario =>
            new[] { Remote, RemoteEfCoreOnly }.Select(backend =>
                Accepted(
                    scenario,
                    backend,
                    "slots",
                    "リモートのコレクション",
                    RemoteCollectionReason
                )
            )
        ),
        // 自分の削除の連鎖で消えた行（直す区切りは EF Core の保存の 2 回目）: 明細の削除のトリガーが兄弟の明細を消すと、
        // EF Core は兄弟の DELETE が 0 件なのを DbUpdateConcurrencyException で知らせ、全件必須でなくても NotFound の競合になる
        // （実測：どちらの行も SaveConflictException reason=NotFound key=101。QuickER 版とインメモリは消して rows=1）
        .. new[]
        {
            "user-trigger-deletes-sibling-require-all",
            "user-trigger-deletes-sibling-without-require-all",
        }.SelectMany(scenario =>
            new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
                new[] { "outcome", "state", "slots", "expect", "deleted" }.Select(aspect =>
                    Pending(scenario, backend, aspect, "7SV2", "EF Core の保存の 2 回目")
                )
            )
        ),
        // Before が削除の印つきで足した行（直す区切りは EF Core の保存の 2 回目）: 保存先にある明細 1905 を注文のコレクションへ足すと、
        // EF Core は印に依らず挿入しようとして、保存先が主キーの重複で断る（実測：DbUpdateException、中は SqliteException の
        // UNIQUE constraint failed: order_lines.line_id。QuickER 版とインメモリは消して rows=3）
        .. new[] { EfCore, RemoteEfCoreOnly }.SelectMany(backend =>
            new[] { "outcome", "state", "slots", "hooks-before", "hooks-after", "expect" }.Select(
                aspect =>
                    Pending(
                        "response-states-hook-adds-deleted-line",
                        backend,
                        aspect,
                        "Before が削除の印つきで足した行",
                        "EF Core の保存の 2 回目"
                    )
            )
        ),
        // 同じ行の 2 つの実体の片方を Before が書き換える（直す区切りは EF Core の保存の 2 回目）: 子へ削除を広げない保存は、削除の印の
        // 親の下の写しを始めに登録しないので、残る親の下の変更なしの写しだけを追跡する。Before が印を外した親の下の写しを書き換えると、
        // 同じキーの 2 つめの登録を EF Core が断る（実測：InvalidOperationException の cannot be tracked。QuickER 版は書いて rows=4）
        .. new[] { "outcome", "state", "slots", "hooks-after", "expect" }.Select(aspect =>
            Pending(
                "response-states-hook-keeps-deleted-holder-no-cascade-delete",
                RemoteEfCoreOnly,
                aspect,
                "Before が書き換えた 2 つめの実体",
                "EF Core の保存の 2 回目"
            )
        ),
        // 下の行が手放す値を新しい行が取る（受容・直さない）: 新しい行は下の行より先に書くので、QuickER 版は断る。EF Core も
        // 外部キーと一意な値の受け渡しの循環として断る（例外の型が違う）。インメモリは保存が残す状態で判定して通す
        Accepted(
            "graph-new-row-takes-unique-value-released-below-it",
            EfCore,
            "outcome",
            "4HB4 の新しい行と下の行",
            NewRowAboveReleaserEfCoreReason
        ),
        .. AcceptedAspects(
            "graph-new-row-takes-unique-value-released-below-it",
            InMemory,
            AllSaveAspects,
            "4HB4 の新しい行と下の行",
            InMemoryUniqueEndStateReason
        ),
        // 直前のナビゲーションの逆向きへ戻る 2 段の Include（受容・直さない）: 自己参照でもほかの表でも、EF Core だけが断る
        .. new[]
        {
            "reports-then-manager",
            "manager-then-reports",
            "successor-then-predecessor",
            "orders-then-customer",
            "customer-then-orders",
        }.Select(shape =>
            Accepted(
                $"two-level-include-{shape}",
                EfCore,
                "outcome",
                "逆向きへ戻る Include",
                InverseIncludeEfCoreReason
            )
        ),
    ];

    /// <summary>
    /// 受け入れた手の差（実装先×手の種類）。宣言した手を流すと、その実装先だけを、その手から後の比較から外す
    /// （<see cref="ParityScenario.RunAsync"/>。外した位置と手の数は <see cref="ParityRunResult.Cuts"/> に残る）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 手を全実装先から作らないと、その手でほかの実装先を見る機会まで消える（H5：インメモリの P1・P2 のために子を持つ親の
    /// <c>DeleteAsync(id)</c> を作らなかったので、EF Core の削除の違いが網の外にあった）。宣言は実装先を名指しし、手は
    /// 生成器・シナリオが <see cref="DeviatingOp"/> で印を付ける（実装先の結果からは推測しない）。
    /// </para>
    /// <para>
    /// 外した後を比べないのは、外部キーを検査しない実装先の保存先がその手の後ずっと食い違い、後の手を比べても同じ差を
    /// 繰り返すだけになるため。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<AcceptedDeviation> AcceptedDeviations { get; } =
    [
        // P1・P2（受容・直さない）: インメモリは外部キーを検査せず、参照動作（ON DELETE CASCADE など）も再現しない。
        // DeleteAsync(id) で親を消しても子は残り（P1）、親の無い明細・無い顧客を指す注文も挿入する（P2）。
        // インメモリの振る舞いは変えず、docs の「実 DB との既知の違い」に書く（決定 2026-10-13・docs は区切り 25）
        new(InMemory, ParityDeviation.ParentDeleteWithChildren, "P1", InMemoryForeignKeyReason),
        new(InMemory, ParityDeviation.OrphanInsert, "P2", InMemoryForeignKeyReason),
        new(InMemory, ParityDeviation.ReferencedKeyUpdate, "P2", InMemoryForeignKeyReason),
        new(InMemory, ParityDeviation.DependentHeldParentDelete, "P1", InMemoryForeignKeyReason),
        // H1（受容・直さない）: インメモリは NOT NULL を検査しない。NOT NULL の列が null の行を挿入し、除外した blob の Stream の
        // SET NULL も書く（実 DB は断る）。インメモリの振る舞いは変えず、docs の「実 DB との既知の違い」に書く（決定 2026-11-12）
        new(InMemory, ParityDeviation.NullIntoNotNull, "H1", InMemoryNotNullReason),
        // 受容・直さない: サーバーが断った保存は応答でなくエラーを返すので、断る前にサーバー側の Before が書き換えた値は
        // クライアントのエンティティへ届かない（直結ではエンティティに残る）。全件必須で飛ばしを断った保存がこの形になる
        new(Remote, ParityDeviation.HookEditsRefusedSave, "D3", RemoteRejectedSaveReason),
        new(RemoteEfCoreOnly, ParityDeviation.HookEditsRefusedSave, "D3", RemoteRejectedSaveReason),
    ];

    /// <summary>その実装先で、その手の差を受け入れたか</summary>
    public static bool Accepts(ParityBackendKind backend, ParityDeviation deviation) =>
        AcceptedDeviations.Any(d => d.Backend == backend && d.Deviation == deviation);

    /// <summary>
    /// 直す区切りのある手の差（実装先×手の種類）。乱数の操作の列（<see cref="ParityScenario.CutPendingDeviations"/>）でだけ、
    /// 宣言した手から後のその実装先の比較を外す（決まった形のシナリオは打ち切らず、<see cref="All"/> の Pending の項目として実際に
    /// 赤を照合する）。直したら行を消すと比較が戻る
    /// </summary>
    /// <remarks>
    /// <para>
    /// 引き金の手は生成器が列の末尾にだけ置く（列の途中で EF Core が割れる手を作ると、その種の EF Core の比較がほぼ消える）。
    /// </para>
    /// <para>
    /// 空のときは、乱数の列も手の差で打ち切らない。仕組みは <c>PendingDeviation_CutsOnlyTheDeclaredBackendInRandomScenarios</c>
    /// が自前の宣言で確かめる。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<PendingDeviation> PendingDeviations { get; } = [];

    /// <summary>その実装先で、その手の差を直す区切りつきで見逃しているか</summary>
    /// <param name="declarations">照らす宣言（省略すると <see cref="PendingDeviations"/>）</param>
    public static bool Defers(
        ParityBackendKind backend,
        ParityDeviation deviation,
        IReadOnlyList<PendingDeviation>? declarations = null
    ) =>
        (declarations ?? PendingDeviations).Any(d =>
            d.Backend == backend && d.Deviation == deviation
        );

    /// <summary>乱数の操作の列で一時的に見逃す違い（<see cref="Tolerance"/> で作る）</summary>
    public static IReadOnlyList<KnownEntry> RandomTolerances { get; } = [];

    /// <summary>一覧（決まった形の違いと、乱数の列の見逃し）</summary>
    public static KnownFailureSet Set { get; } =
        new("BackendParity", [.. All, .. RandomTolerances]);

    private const string SaveRedesignSlice = "グラフ保存の作り直しの区切り 3";
    private const string RowlessDeleteReason = "行なし削除の非対称（F4 の決定で直さない）";
    private const string SameKeyReplaceReason =
        "同じキーの削除と挿入の行数（区切り 39 の決定で直さない）";
    private const string RemoteRejectedSaveReason =
        "リモートの Save フックの書き換えは保存の応答が運び、断られた保存は値を運ばない（docs のリモートサービスの「サーバーが入れた値も戻ります」）";
    private const string InMemoryForeignKeyReason =
        "インメモリは外部キーと参照動作を再現しない（決定 2026-10-13・docs の実 DB との既知の違い）";
    private const string InMemoryNotNullReason =
        "インメモリは NOT NULL を検査しない（決定 2026-11-12・docs の実 DB との既知の違い）";
    private const string InMemoryUniqueEndStateReason =
        "インメモリはグラフ保存を保存が残す状態で一意制約を判定する（docs のインメモリの実 DB との既知の違いの UNIQUE の項）";
    private const string NewRowAboveReleaserEfCoreReason =
        "EF Core は新しい親と下の行の手放す一意な値の受け渡しを循環として InvalidOperationException で断る（docs のグラフ保存の書く順）";

    private const string RemoteCollectionReason =
        "サーバーの Save フックがコレクションへ足した・外した行は、応答が運ばないので手元のグラフに出ない（docs/code-generation-remote.md の保存の応答）";

    private const string InverseIncludeEfCoreReason =
        "EF Core の追跡しないクエリは、直前のナビゲーションの逆向きを辿る ThenInclude を循環として断る（docs の Include の節）";

    /// <summary>
    /// 保存を通した実装先と断った基準で違う観点（戻り値・保存先・メモリ・After の記録。行を消す保存では、消した行も。Before は書く前に全部呼ぶので、断られた保存でも同じ）
    /// </summary>
    private static string[] AllSaveAspects => ["outcome", "state", "slots", "hooks-after"];

    /// <summary>1 つのシナリオ・実装先の、同じ理由の観点をまとめて受け入れる項目を作る</summary>
    private static IEnumerable<KnownEntry> AcceptedAspects(
        string scenario,
        ParityBackendKind backend,
        IReadOnlyList<string> aspects,
        string finding,
        string reason
    ) => aspects.Select(aspect => Accepted(scenario, backend, aspect, finding, reason));

    /// <summary>違いの署名（実装先と観点）</summary>
    public static string SignatureOf(ParityBackendKind backend, string aspect) =>
        $"{backend}:{aspect}";

    /// <summary>署名を実装先と観点へ戻す</summary>
    public static (ParityBackendKind Backend, string Aspect) Split(string signature)
    {
        var index = signature.IndexOf(':', StringComparison.Ordinal);
        return (Enum.Parse<ParityBackendKind>(signature[..index]), signature[(index + 1)..]);
    }

    /// <summary>直さないと決めた違いの項目を作る</summary>
    public static KnownEntry Accepted(
        string scenario,
        ParityBackendKind backend,
        string aspect,
        string finding,
        string reason
    ) =>
        new(
            finding,
            KnownKind.Accepted,
            null,
            reason,
            scenario,
            KnownMatch.ExactSignature,
            SignatureOf(backend, aspect)
        );

    /// <summary>直す区切りのある違いの項目を作る</summary>
    /// <param name="reasonContains">違いの詳細（期待と実際）に含まれるべき断片（無ければ見ない）</param>
    public static KnownEntry Pending(
        string scenario,
        ParityBackendKind backend,
        string aspect,
        string finding,
        string fixedIn,
        string? reasonContains = null
    ) =>
        new(
            finding,
            KnownKind.Pending,
            fixedIn,
            null,
            scenario,
            KnownMatch.ExactSignature,
            SignatureOf(backend, aspect),
            ReasonContains: reasonContains
        );

    /// <summary>DB が連鎖して消す子（明細）を持つ注文の置き換えの違い</summary>
    /// <remarks>
    /// QuickER 版は DELETE を流すので、消す行の子は DB の連鎖で消える。EF Core 版は 1 つの UPDATE で書くので子が残るが、新しい行に
    /// 付けた子は、消す行からの連鎖で消えることがある（親への参照を持たない子と、リモートの子。EFG-17d）。インメモリは参照動作を再現しない。
    /// </remarks>
    private static IEnumerable<KnownEntry> ReplacedRowWithLine()
    {
        const string old = "order_lines/140 order=14 item=nib qty=1 ";
        const string changed = "order_lines/140 order=14 item=nib qty=9 ";

        foreach (var child in Enum.GetValues<ReplacedRowChild>())
        {
            foreach (
                var parentReference in child == ReplacedRowChild.NotLoaded
                    ? new[] { false }
                    : [false, true]
            )
            {
                var scenario = BackendParityScenarios.ReplaceSameKeyLineName(
                    child,
                    parentReference
                );

                foreach (var backend in new[] { EfCore, RemoteEfCoreOnly })
                {
                    // 変えずに付けた子が連鎖で消えると、その削除を 1 行と数え、行数も残る行も QuickER 版と偶然そろう
                    var keptIsDeleted =
                        child == ReplacedRowChild.Kept
                        && (!parentReference || backend == RemoteEfCoreOnly);

                    if (child == ReplacedRowChild.Changed)
                    {
                        // 直接の保存で親への参照を持つ子だけが、変えた値で残る
                        yield return Line(
                            "state",
                            parentReference && backend == EfCore ? changed : "memo='new'"
                        );
                        yield return Line("outcome", "rows=2");
                        yield return Line("hooks-after", "After:Update:order_lines/140");
                        yield return Line("deleted");
                    }
                    else if (!keptIsDeleted)
                    {
                        yield return Accepted(
                            scenario,
                            backend,
                            "outcome",
                            "区切り 39",
                            SameKeyReplaceReason
                        );

                        if (
                            child
                            is ReplacedRowChild.NotLoaded
                                or ReplacedRowChild.Kept
                                or ReplacedRowChild.Added
                        )
                        {
                            yield return Line("state", old);
                        }
                    }

                    KnownEntry Line(string aspect, string? reasonContains = null) =>
                        Pending(
                            scenario,
                            backend,
                            aspect,
                            "EFG-17d",
                            SaveRedesignSlice,
                            reasonContains
                        );
                }

                string[] inMemory = child switch
                {
                    ReplacedRowChild.Changed => ["outcome", "state", "hooks-after", "deleted"],
                    ReplacedRowChild.Removed or ReplacedRowChild.LeftUnderRemoved => [],
                    _ => ["state"],
                };

                foreach (
                    var entry in AcceptedAspects(
                        scenario,
                        InMemory,
                        inMemory,
                        "P1",
                        InMemoryForeignKeyReason
                    )
                )
                {
                    yield return entry;
                }
            }
        }
    }

    /// <summary>同じキーの置き換えで、EF Core 版の新しい行に残る値（失敗の詳細に含まれる形）</summary>
    private static string KeptReplacedValue(string scenario, string aspect) =>
        scenario["graph-replace-same-key-".Length..] switch
        {
            var name when name.StartsWith("note-store-changed", StringComparison.Ordinal) =>
                "customers/4 name=Dora note='new' code='K4' referrer=1",
            var name when name.StartsWith("name-store-changed", StringComparison.Ordinal) =>
                "customers/4 name=Dana note='mine' code='K4' referrer=1",
            var name when name.StartsWith("referrer-store-changed", StringComparison.Ordinal) =>
                "customers/4 name=Dan note='mine' code='K4' referrer=2",
            var name when name.StartsWith("code-store-changed", StringComparison.Ordinal) =>
                "customers/4 name=Dan note='mine' code='N4' referrer=1",
            // 取得していない列を空にする注文の置き換えは、手元の値どうしが全部同じなので、文を送らない
            var name when name.StartsWith("blob-", StringComparison.Ordinal) => aspect == "state"
                ? "payload=010203 thumb=0405"
                : "outcome rows=0, expected rows=1",
            var name when name.StartsWith("memo-not-fetched", StringComparison.Ordinal) => aspect
            == "state"
                ? "orders/14 customer=1 amount=5 memo='old'"
                : "outcome rows=0, expected rows=1",
            var name when name.StartsWith("memo-store-changed", StringComparison.Ordinal) =>
                "orders/14 customer=1 amount=6 memo='new'",
            var name when name.StartsWith("buyer-store-changed", StringComparison.Ordinal) =>
                "orders/14 customer=2 amount=6 memo='old'",
            var name
                when name.StartsWith("memo-", StringComparison.Ordinal)
                    || name.StartsWith("buyer-", StringComparison.Ordinal) =>
                "orders/14 customer=1 amount=5 memo='old'",
            _ => "customers/4 name=Dan note='old' code='K4' referrer=1",
        };

    /// <summary>
    /// 乱数の操作の列で、決まった形の一覧に残っている指摘の違いを一時的に見逃す項目を作る
    /// （同じ指摘・同じ区切りの項目が <see cref="All"/> に残っている間だけ有効＝整合テストが強制する）
    /// </summary>
    /// <param name="finding">指摘</param>
    /// <param name="fixedIn">直す区切り</param>
    /// <param name="covers">その違いがこの指摘のものか</param>
    public static KnownEntry Tolerance(
        string finding,
        string fixedIn,
        Func<ParityViolation, bool> covers
    ) =>
        new(
            finding,
            KnownKind.Pending,
            fixedIn,
            null,
            RandomScope,
            KnownMatch.Predicate,
            Predicate: failure => failure.Source is ParityViolation violation && covers(violation),
            RandomSeeds: true,
            Reproduction: KnownReproduction.NotGuaranteed
        );

    /// <summary>違いを照合に渡す失敗にする（元の違いを持つ）</summary>
    /// <param name="scope">範囲（シナリオの名前か <see cref="RandomScope"/>）</param>
    /// <param name="violation">違い</param>
    /// <param name="seed">乱数の種（決まった形のシナリオなら null）</param>
    public static EngineFailure ToFailure(
        string scope,
        ParityViolation violation,
        int? seed = null
    ) =>
        new(
            scope,
            SignatureOf(violation.Backend, violation.Aspect),
            violation.Describe(),
            seed,
            violation
        );
}
