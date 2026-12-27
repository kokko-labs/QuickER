using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 同期のモデルの乱数の操作の列の生成器（<c>SyncModelGenerator</c>）が作らない形の宣言。乱数の列のテストと実行の結果の表が同じ生成器の入力を使う
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class SyncModelNotGenerated
{
    private static readonly string[] Sync = ["SyncSupport"];
    private static readonly string[] SyncAndRefresh = ["SyncSupport", "SyncRefresh"];

    private const string Random = "`SyncModel/Random`";

    /// <summary>サーバーの業務の表の書き換えと INSTEAD OF のトリガーを作らない形の根拠の範囲（転送と行の出どころの全部を確かめた箱）</summary>
    private static readonly EvidenceScope ServerTriggerScope = EvidenceScope.All(
        ScopeBox.Of(
            ("transport", ["Direct", "Http", "SqlServer", "SqlServerHttp"]),
            ("row-origin", ["downloaded", "discarded-read-by-key", "unsent", "engine-written"])
        )
    );

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "SyncModelGenerator",
            [
                ProtectionNames.EnginePart(EngineIds.SyncModel, "Random"),
                ProtectionNames.EnginePart(EngineIds.SyncModel, "Outcomes"),
            ],
            [
                NotGenerated
                    .Accepted(
                        "failing-writes",
                        "書き手の DB で失敗する書き込み（親の無い行・子の残る親の削除・一意制約の重複）",
                        "書き込みは書き手の DB で成功する操作だけを選び、失敗する書き込みは失敗の注入の段（因子 FaultKind）で別に作る",
                        Random
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "server-rewrite-triggers",
                        "サーバーの業務の表の、書いた行を書き換える利用者のトリガー",
                        "書き換えると、サーバーの行が書き手の書いた値と変わり、同期のモデルの収束と消失なしの期待（最終値は誰かが書いた値）が成り立たない。トリガーの世界の同期（SyncSupportAdoSqlServerTriggerRuntimeTests）は行ごとと文ごとの監査のトリガーだけを張る。書き換えた行の版の読み戻し（保存し直しが競合にならない）と件数は、生成の SQL Server の Repository の実装先どうしの一致が持つ。転送：SqlServer と SqlServerHttp のサーバー役の書き込みは同じ生成の SQL Server の Repository の文で、Direct と Http の SQLite の代役の書き込みは生成の SQLite の Repository の文（書き換えのトリガーの下の SQLite の書き込みは BackendParityScenarios のシナリオ user-trigger-after-rewrite-* が持つ）。行の出どころ：サーバーへの書き込みの文は端末の行の出どころを読まない",
                        "`BackendParitySqlServerRuntimeTests`（ケース `user-trigger-sqlserver-after-rewrite-direct`・`user-trigger-sqlserver-after-rewrite-graph`・`user-trigger-sqlserver-after-rewrite-bulk`・`user-trigger-sqlserver-after-rewrite-alternate-key`）"
                    )
                    .InCells(Sync, "AdoSqlServer")
                    .Within(ServerTriggerScope),
                NotGenerated
                    .Accepted(
                        "server-instead-of-triggers",
                        "サーバーの業務の表の INSTEAD OF のトリガー",
                        "INSTEAD OF のトリガーは表ごとに列を名指しして文を流し直す DDL が要り（rowversion の列は書けない）、行ごとと文ごとの監査のトリガーのように 6 つの表へ同じ DDL で張れない。同期のサーバーの書き込みは生成の SQL Server の Repository（同期のモデルのサーバー役はその包み）を通るので、INSTEAD OF の下の版の読み戻しと件数は、同じ生成の SQL を流す実装先どうしの一致が持つ。転送：SqlServer と SqlServerHttp のサーバー役の書き込みは同じ生成の SQL Server の Repository の文で、Direct と Http の SQLite の代役では、SQLite が INSTEAD OF のトリガーをビューにしか張れないので業務の表に起こり得ない。行の出どころ：サーバーへの書き込みの文は端末の行の出どころを読まない",
                        "`BackendParitySqlServerRuntimeTests`（ケース `user-trigger-sqlserver-instead-of-direct`・`user-trigger-sqlserver-instead-of-graph`・`user-trigger-sqlserver-instead-of-bulk`）"
                    )
                    .InCells(Sync, "AdoSqlServer")
                    .Within(ServerTriggerScope),
                NotGenerated
                    .Accepted(
                        "null-unique-values",
                        "一意な値の null",
                        "同期のモデルの図の一意な列（model_folders.name・model_items.code）は NOT NULL で、null を作るには図を変える必要がある。docs の「競合」の節の「サーバーが SQL Server なら NULL も値として数える」の約束は SyncFixture の実 SQL Server のテストが持つ",
                        "`SyncSupportAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOrSettled`・`SyncSupportAdoSqlServerFixtureRuntimeTests.ServerCheckUniqueness_ComparesNullsAsValues`・`SyncSupportRemoteAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOverHttp`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "empty-blobs",
                        "書き手が書く空の blob",
                        "同期は除外した NOT NULL の blob を、コピーしていない行で空のバイト列で埋める（FillUnsetUnboundedBinaries）。書き手が書いた空の blob と区別できず、空の blob の期待（N12）が成り立たない",
                        Random
                            + " の行 `n12-*`・`SyncModelRuntimeTests.EmptyBlobWithoutConflict_IsStillAViolation`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "mode-policy-switch-within-seed",
                        "1 つの種の中でモード・ポリシーを切り替える",
                        "モードとポリシーは種の番号から決めて種の中で固定する（24 種ごとに全積）。前の実行の設定が残る壊し方は今の種の列で赤になる（後勝ちの実行が送った行の基準の版を行の状態に書かない・ポリシーやモードを最初の実行のまま使い回す）。種の中の切り替えは、静止化が毎周 Collect → ServerWins → 後勝ちへ切り替えることが受け持つ",
                        Random + "・`SyncModel/Outcomes`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "transport-wide-seed-mode-policy",
                        "HTTP・実 SQL Server の転送の普段の広い世界の種で、後勝ち × ServerWins と 後勝ち × LocalWins",
                        "普段の広い世界の種は 4 種で、モード×ポリシーの 6 組のうち 4 組しか作れない（選び方は組が重ならない形で、4 組を作る）。広い世界の種が見るのは端末 3 台と端末ごとの最初の形で、モード×ポリシーの 6 組は同じ転送の普通の種（普段 10 種）が全部作り、夜間の広い世界の種（40 種）も 6 組を作る",
                        "`EngineFingerprintDriftTests.SyncModel_TransportSeedsAreRecorded`"
                    )
                    .InCells(Sync, "AdoSqlServer", "Remote"),
                NotGenerated
                    .Accepted(
                        "refresh-interrupt-apply-skip",
                        "洗い替え・割り込み",
                        "生成器は毎歩実際の DB を読んで操作を選ぶので、これらを混ぜると既存の種の操作の列が変わる。決まった形のシナリオ（割り込みの網）が受け持つ",
                        "`SyncModelRuntimeTests.InterruptScenarios_CoverEveryPointAndShape`"
                    )
                    .InCells(SyncAndRefresh, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "blobs-not-carried",
                        "実行ごとに blob を運ぶかを変える",
                        "docs の「無制限バイナリ列」の節（列を運ぶかどうかは端末ごとに決め、変えない）で、運ばない実行を挟むと収束の表明が成り立たない。乱数の列は常に運び、運ばない実行は対照のシナリオが持つ",
                        "`SyncModelRuntimeTests.EmptyBlobWithoutConflict_IsStillAViolation`"
                    )
                    .WithoutCell(
                        "docs の「無制限バイナリ列」の節が列を運ぶかを端末ごとに決めて変えない使い方を約束するので、実行ごとに変える形は担当のセルの仕様に無い"
                    ),
                NotGenerated
                    .Accepted(
                        "server-extras",
                        "サーバーの他者の Extras の操作（作り直し・失敗する書き込み・キーだけのスタブ・持っていた実体での削除）",
                        "乱数の列ではサーバーの他者に Extras の操作を割り当てない。網羅の行が 4 つの操作を流す",
                        Random + " の行 `coverage-server-delete-stub`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "untracked-rows-with-server-keys",
                        "Repository を通らずに端末へ入れた行で、サーバーにあるキーを持つもの（古いサーバーの写しの持ち込み）",
                        "docs の「既知の割り切り」の最初の項目は、記録を通らずに入った行（端末にもサーバーにも同じ行がある行）へ書く前に、同期か洗い替えを 1 回流すよう求める。最初の形 Untracked の端末は最初の同期の前に書くので、サーバーにあるキーの行を作ると docs の使い方の外の書き込みになる。その書き込みの結果（更新は Collect の同期のたびに DuplicateOnServer、削除は送られずにサーバーの行が戻る）は同期のエンジンの決まった形の行 stateless-* が固定する。生成器は追跡しない行のキーを端末のキーの範囲の別の帯に置く",
                        Random
                    )
                    .WithoutCell(
                        "docs の「既知の割り切り」の最初の項目（記録を通らずに入った行へ書く前に同期か洗い替えを流す）の外の使い方で、担当のセルの仕様に無い"
                    ),
                NotGenerated
                    .Accepted(
                        "imported-stale-mirror-versions",
                        "サーバーの今の版より古い版（バックアップの写しなど）を、記録させずに端末の行へ持ち込む形",
                        "docs の「既知の割り切り」の最初の項目（記録を通らずに入った行へ書く前に、同期か洗い替えを 1 回流す）の外の使い方。再開点は表ごとに保存し（docs の「どこに何を作るか」）、古い版を持ち込んだ行はサーバーで変わらない限り後の同期で降り直さない（書き直すのは洗い替えだけ）ので、書く前に同期を流しても古い版のまま送られる。生成器は、端末とサーバーの両方にある行を、サーバーの今の内容と版で書き換える形（mirror-import＝MirrorServerRowOp）だけを作る。版の列が元の版を選ぶ入力になる古い読みの保存は、決まった形の行が持つ",
                        "`table:SyncEngineFixed` の行 `stale-entity-saved-then-raw-sql-update-collect-reports-modified-on-server`"
                    )
                    .WithoutCell(
                        "docs の「既知の割り切り」の最初の項目（記録を通らずに入った行へ書く前に同期か洗い替えを流す）の外の使い方で、担当のセルの仕様に無い"
                    ),
                NotGenerated
                    .Accepted(
                        "mirror-import-events",
                        "イベントの行のミラー版の持ち込み",
                        "送信の段が行の版と最後に入れた他者の内容の版を比べる部品（SyncState.IsOlderVersion・WriteAppliedRowAsync）は表に依らず同じで、イベントの表の版の列はフォルダー・品目と同じ rowversion。日時のキーの表を写す手は、キーの文字列の作り方（Kind）を写しの文に持ち込むだけで、エンジンが新しく読むものが無い。生成器はフォルダーと品目の行だけを写す",
                        Random
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "rekey-rows-with-children",
                        "子のある品目（参照するイベント・ピン留めするフォルダー）の主キーの付け替えと、フォルダー・ラベル・イベントの主キーの付け替え",
                        "同期のモデルの図の外部キーはすべて NO ACTION（SyncModelFixture の図）で、SQLite も SQL Server も子のある行の主キーの変更を断る（書き手の DB で失敗する手になる）。主キーを変える更新を記録するトリガーは表に依らず同じ形（SyncLocalTracking.TriggersFor の更新のトリガー）で、除外した無制限バイナリ列を持つのは品目だけなので、生成器は子の無い品目の付け替えだけを作る。ほかの表の主キーの変更の記録はトリガーの記録の表が持つ",
                        Random
                            + " の行 `rekey-onto-locally-deleted-key-uploads-rows-and-blobs-collect`・`table:SyncTriggerRecording` の行 `primary-key-change-int` / `primary-key-change-text` / `primary-key-change-datetime`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "rekey-rows-with-owed-blobs",
                        "写し待ちの blob を持つ品目（降ろした行の blob の写しがまだの行）の主キーの付け替えを、決まって出す形",
                        "生成器と判定役は端末の状態の表を読まない（台帳の規則）ので、付け替える行が写し待ちかを生成器が選べない。写し待ちは列を運ぶ実行の写しの失敗（注入した BlobDownload）か版のガードを外した上書きの後にだけ残り、乱数の列でその行を付け替える形は失敗の注入の組の種でまれにしか出ない（夜間の種 555 で初めて出た）。付け替えの形 3 つ × blob の状態（端末が持っている・写し待ちの新しい行・写し待ちの書き直された行）×（ポリシー 3・付け替えの後の写しと送信の失敗）は決まった形の行が水準で交差させ、全転送で流す",
                        Random
                            + " の行 `rekey-onto-locally-deleted-key-owed-new-row-uploads-rows-and-blobs-collect` / `rekey-fresh-key-owed-rewritten-row-uploads-rows-and-blobs-collect` / `rekey-swap-through-temporary-key-owed-new-row-copy-fails-then-next-sync-uploads`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "rekey-owed-rows-moved-with-runs-not-carrying-blobs",
                        "写し待ちの blob を持つ品目の付け替えに、blob を運ばない実行を挟む形",
                        "docs の「無制限バイナリ列」の節（列を運ぶかどうかは端末ごとに決め、変えない）と既知の制限：運ばない実行は送る前に写さないので、その実行が付け替えを送ると、付け替えた行は blob 無しで送られ、元のキーの削除でサーバーの元の blob が消え、付け替え先の blob は端末の代わりの値かサーバーに前からあった blob のまま残る。乱数の列は常に運ぶ（作らない形 blobs-not-carried）。送らずに捨てる運ばない実行（Versioned の ServerWins）の後は、戻したキーがそのキーのサーバーの blob を写し、決まった形の行が持つ",
                        Random
                            + " の行 `rekey-onto-locally-deleted-key-owed-rewritten-row-serverwins-without-blobs-then-sync-copies-own-blobs`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Pending(
                        "multiple-unbounded-binary-columns-per-table",
                        "除外した無制限バイナリ列を 2 本以上持つ表の同期（上書きの送信が blob の列の一部だけを送り、残りの列を写し待ちにする形・2 列目の送信の失敗）",
                        "きっかけ待ち（除外した無制限バイナリ列を 2 本以上持つ表の同期）",
                        "4 回目の効果測定の 4C8（blob を送る前の仮の記録の 2 段目＝上書きが残す写し待ちの列の記録）と、同じ根の低（m3 B7・4B3・4C1＝2 列目の失敗の仮の版）。同期のフィクスチャ（SyncModelFixture・SyncFixture・SyncVoFixture）の除外 blob の列はどれも 1 本なので、生成器も決まった形の行も届かない。CodegenCaseTests の exec 行は生成した端末の口（SqliteLocalRowStore）だけを動かし、送信まで流すには実行時に組んだ生成コードの上にサーバー役の差分ソースを作る必要があって、受け入れの手間に見合わない。4C8 は仮の記録を 1 つのトランザクションにする直しだけを入れた",
                        NotGenerated.Unguarded
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Pending(
                        "rekey-onto-key-during-pre-upload-copy",
                        "送信の前の写し（付け替えた行の写し待ちを元のキーから写す）の最中に、端末が同じキーへ写し待ちを持つ別の行を付け替える形",
                        "（未起動）",
                        "写しはサーバーの元のキーの blob を一時ファイルへ読んでから、書き込みのロックの中でそのキーの行へ書く。読む間に端末がそのキーへ別の付け替えを流すと、前の写す元の blob が後から来た行へ書かれ、その行の写し待ちは消える（docs の既知の制限）。割り込みの点は blob の読み出しに無く、生成器も決まった形の行もこの形を作らない",
                        NotGenerated.Unguarded
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "copied-device-databases",
                        "別の端末やバックアップの DB の写し（行の状態の表・再開点の表ごと）で始める端末",
                        "docs に約束が無い。行の状態の表（未送信の印・基準の版）と表ごとの再開点は端末の DB の中の記録で、サーバーは端末ごとの状態を持たず、生成されるランタイムは端末の識別子を持たないので、複製した 2 台は同じ未送信の変更を二重に上げ、時間を戻した端末の基準の版と再開点は古い",
                        NotGenerated.Unguarded
                    )
                    .WithoutCell(
                        "docs に約束が無い使い方（端末の DB の写しで始める端末）で、担当のセルの仕様に無い"
                    ),
                NotGenerated
                    .Accepted(
                        "four-or-more-devices",
                        "端末 4 台以上の世界",
                        "同期のエンジンが分岐に読むのは、その端末の手元の記録（行の状態の表＝未送信の印・基準の版・blob の写し待ち、表ごとの再開点、端末の行の版の列）とサーバーの行と版だけで、サーバーは端末ごとの状態を持たない。3 台でどの端末にもほかの端末が 2 台そろい、その 2 台の書き込みが重なる形が生まれ、4 台目でエンジンが新しく読むものは無い",
                        Random
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "small-download-row-limit",
                        "既定より小さい取得の行数の上限（SyncOptions.DownloadRowLimit）",
                        "乱数の同期の手は上限を製品の既定（300,000 行）のまま渡し、乱数の世界の行数は上限に届かない。小さい上限の水準を足すと、上限を超えて断られた実行を判定役が扱う必要がある。上限を超えて断る形・超えても降ろす形は決まった形の行と決定的なシナリオが持つ",
                        Random
                            + " の行 `dl-row-limit-exceeded-with-unsent-change-refuses-and-applies-nothing` / `dl-row-limit-exceeded-after-upload-applies-everything` / `dl-row-limit-equal-to-fetched-rows-is-not-refused` / `refresh-force-over-row-limit-discards-unsent-and-is-not-refused`・`table:SyncEngineFixed` の行 `refresh-over-row-limit-with-change-written-during-fetch-is-refused` / `refresh-force-over-row-limit-with-discarded-key-rewritten-during-fetch-is-refused`"
                    )
                    .InCells(SyncAndRefresh, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "stale-entity-saves",
                        "同期が降ろす前に読んだ実体を、降ろした後に保存する書き込み（古い読みの保存）",
                        "生成器は手のたびに端末の DB を読んでから書くので、手元に持ち越した古い実体で保存する手を作らない。古い読みの保存を送信の段が見分ける形・見分けない形は決まった形の行が持つ。決まった形の行は直結 × SQLite のサーバー役の世界だけで流す（ハーネスがそのサーバー役に縛られる）が、見分けは転送に依らない：送信の段は端末の DB だけで決め（行の状態の表の applied_version と、行の版を SyncState.IsOlderVersion＝先頭の 0 を落として長さとバイトで比べる）、どの転送の版も 8 バイトのビッグエンディアン（SQLite のサーバー役の採番・SQL Server の rowversion・HTTP は Base64 で往復）。選んだ元の版でサーバーが ModifiedOnServer を返すのは版で守る更新で、その道は全転送で流す決定的なシナリオの版の競合の行が持つ",
                        "`table:SyncEngineFixed` の行 `stale-entity-saved-after-download-collect-reports-modified-on-server` / `stale-entity-saved-after-own-upload-is-not-a-conflict`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "pending-discard",
                        "未送信の一覧と捨てる口（GetPendingChangesAsync・DiscardPendingChangesAsync・DiscardAllPendingChangesAsync）を呼ぶ手",
                        "乱数の操作の列は捨てる口を呼ばない（呼んだ行は次の実行でサーバーの行に戻るので、捨てた変更の期待を判定役に足す必要がある）。決まった形の行は直結 × SQLite のサーバー役の世界だけで流すが、口は転送に依らない：一覧と捨てる印（持ち越した ServerWins の決定と同じ sw_seq）は端末の状態の表だけを読み書きし、サーバーの差分ソースに触れない。捨てた行が次の実行でサーバーの行に戻る道は、持ち越した ServerWins の決定を果たす道と同じで、その道は全転送で流す決定的なシナリオが持つ（"
                            + Random
                            + " の行 `cycle-serverwins-restores-folder-pinned-to-new-item` / `fk-lww-serverwins-label-delete-refused-while-item-reparent-is-held` / `blob-thrown-serverwins-then-collect-overwrites-newer-server-blob`）。捨てた行の決着（サーバーに無い行は、端末の行も無ければ状態を消す）は ServerWins の決着と同じ関数で、乱数の列は Versioned × ServerWins の同期と 6 本目の乱数（消えたキーの使い回し・イベントの表の全行の削除）でその道を通す",
                        "`table:SyncEngineFixed` の行 `pending-discard-settles-collect-conflict-with-server-row` / `pending-discard-with-stale-row-is-not-discarded` / `pending-discard-is-replaced-by-refresh-without-force`"
                            + "・"
                            + Random
                            + " の行 `sw-discarded-delete-gone-on-server-then-reinsert-same-key-uploads` / `sw-discarded-delete-gone-on-server-last-row-next-sync-runs`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "delete-all-rows-of-items-folders-labels",
                        "品目・フォルダー・ラベルの表の全行を 1 つの文で消す手",
                        "同期のモデルの図の外部キーはすべて NO ACTION（SyncModelFixture の図）で、品目はイベントとピン留めに、フォルダーは品目・子のフォルダー・ラベルに、ラベルは品目に参照されるので、全行の削除は子の残る書き手の DB で断られる（書き手の DB で成功する手だけを選ぶ約束に反する）。表を空にする形の決着（端末の行も無い捨てた行の状態を消す）は表に依らない同じ関数で、子を持たないイベントの表の全行の削除（6 本目の乱数）と、品目の表を空にする決まった形の行が通す",
                        Random
                            + " の行 `sw-discarded-delete-gone-on-server-last-row-next-sync-runs`・`table:SyncEngineFixed` の行 `discard-gone-empty-table-before-settle-then-empty-again-syncs`"
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Pending(
                        "existing-violation-in-unnumbered-child",
                        "WITHOUT ROWID の表（同期しない子の表か、その実行で除外した同期する表）に、前から親の無い子がある端末で、サーバーの変更が同じ外部キーの別の子の親を失わせる形",
                        "区切り H（特別な列）",
                        "行の番号の無い表では、外部キーの検査が違反の行を名指さないので、前からの違反と新しい違反が同じ名前になり、新しい違反を見逃して親の無い子を残したまま確定しうる。乱数の世界の端末の表は、行の番号のある表だけで作る",
                        NotGenerated.Unguarded
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
                NotGenerated
                    .Accepted(
                        "reused-event-keys",
                        "イベントの挿入のキーを、どの書き手の DB にももう無い消えたキーにする手",
                        "消えたキーの使い回し（6 本目の乱数）は品目・フォルダーの挿入だけ。行の状態の決着と記録のトリガーは表に依らず同じで（日時のキーの格納の形はトリガーの記録の表のキーの型の行が持つ）、イベントのキーは本流が実行ごとに進む日時で作り、盗んだキーの手（2 本目の乱数）がほかの書き手の DB のキーを選ぶ",
                        Random
                    )
                    .InCells(Sync, "AdoSqlServer", "AdoSqlite", "Remote"),
            ]
        )
        {
            Area = "sync-engine",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
