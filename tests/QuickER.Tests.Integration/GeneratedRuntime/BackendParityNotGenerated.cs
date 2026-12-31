using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 実装先どうしの一致の乱数の操作の列の生成器（<c>BackendParityGenerator</c>）が作らない形の宣言。乱数の列のテストと結果の表が同じ生成器の
/// 入力を使う（QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class BackendParityNotGenerated
{
    private static readonly string[] Feature = ["BackendParity"];

    private const string Parity = "`GeneratedRuntime/Parity`";

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "BackendParityGenerator",
            [
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "Parity"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ParityOutcomes"),
                ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ParityValues"),
            ],
            [
                NotGenerated
                    .Accepted(
                        "rebuilt-row-update",
                        "既存の行を組み立て直した UPDATE（読み込んでいない行の更新）",
                        "EF Core は全列を書くので除外した blob を上書きする（docs の EF Core の節）。UPDATE は読み込んだ行だけにする",
                        Parity
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "fixed-shape-surfaces",
                        "insertWhenUpdateMissing・生 SQL・ナビゲーションの条件・Include の深さ・名前付きクエリの Include・BulkInsert・一括削除",
                        "実装先ごとの契約の値（行の数・フックの順・戻り値）を期待の手で書く必要があり、決まった形のシナリオが受け持つ",
                        Parity
                            + "（行 `bulk-insert-contract` / `include-grandparent` / `named-query-include-parent-list` / `after-sql-row`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "mid-sequence-deviations",
                        "列の途中の、子を持つ親の DeleteAsync・親の無い行の挿入・参照されている顧客の削除・代替キーの更新・Save フックの規則",
                        "インメモリは外部キーを検査せず参照動作も再現しない（docs に書いた受け入れた差）。手の差を宣言する手は列の末尾にだけ置き、その実装先をその手から後の比較から外す",
                        "`BackendParityRuntimeTests.AcceptedDeviation_CutsOnlyTheDeclaredBackend`"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "delete-missing-or-added-row",
                        "他者が消した行・まだ挿入していない（Added の）行への削除",
                        "行の無い削除の戻り値は実装先で割れることを受け入れている（docs）。スロットの行が消されたら読み直すまで使わない",
                        Parity + "（行 `crud-update-missing-and-delete-twice`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "require-all-outside-hook-tail",
                        "全件必須（RequireAllOperations）を、列の末尾の Save フックの手の保存のほかの保存に渡す形と、全件必須で行の無い削除を流す形",
                        "全件必須が結果を変えるのは、Before が飛ばした操作（列の末尾の Save フックの手が半分で全件必須にする）と、行を消さなかった削除だけ。ほかの保存に渡しても結果は同じで、行の無い削除は乱数の列が作らない（delete-missing-or-added-row）。全件必須の行の無い削除は決まった形のシナリオと SQL Server の系統のケースが受け持つ",
                        Parity
                            + "（行 `hook-require-all-removed-child-again-not-found` / `hook-require-all-root-delete-row-gone-not-found` / `hook-require-all-cascade-child-gone-not-found`）・`BackendParitySqlServerRuntimeTests`（ケース `require-all-delete-row-gone-optimistic` / `require-all-cascade-child-gone-optimistic`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "foreign-key-navigation-mismatch",
                        "外部キーとナビゲーションが食い違うグラフの保存（製品が断る形：ナビゲーションで置いた親と外部キーの値が違う行・同じ行を 2 回書くグラフ）",
                        "製品が書く前に断る形で、どの実装先も同じ例外になるので、作ると保存の手が断られるだけで後の列が何も比べなくなる。製品が受ける形（外部キーだけで同じ保存の別の行や同じ親を指す行）は乱数の列が作る（印 ContactOtherParent・ContactSameParentTwice・ReferrerHeld・EmployeeOtherParent・EmployeeSameParentTwice）。断る形は決まった形のシナリオが受け持つ",
                        Parity + "（行 `n2-navigation-overrides-foreign-key`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "cascade-options",
                        "cascadeSave・cascadeDelete を外した保存と、ExecuteDelete のカスケードの切り替え",
                        "保存は既定の引数、ExecuteDelete はカスケードありに固定する。外した形は決まった形のシナリオが受け持つ",
                        Parity
                            + "（行 `delete-root-without-cascade-save-rows` / `cascade-delete-rows-left`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "row-version-guard",
                        "行バージョンの版ガード",
                        "BackendParityFixture は行バージョンを持たない（インメモリが擬似の版を採番するので、版の値が実装先で割れる）。版の照合は SQL Server の系統が受け持つ",
                        "`BackendParitySqlServerRuntimeTests`（行 `own-write-*`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "graph-save-excluded-relationship",
                        "グラフ保存の外のリレーション（印 ExcludeFromGraphSave）の子と論理の制約（IsLogical）の表 customer_notes の書き込み・読み取り",
                        "グラフ保存が印の子を書かない・消さない・印を付けないことと、論理の制約をどの実装先も強制せず照会が数えることは、実装先ごとの値（行の数・RowState・戻り値）を期待の手で書く必要があり、決まった形のシナリオが受け持つ。シナリオは SQLite の BackendParityFixture の 5 実装先（リモートのサーバーは QuickER 版 SQLite と EF Core SQLite）で流れ、SQL Server の QuickER 版・EF Core 版は流さない（BackendParitySqlServerRuntimeTests はシナリオの走らせ役を持たない）。SQL Server の QuickER 版の Include の読み手（FOR JSON の射影）が IsParentReference と IsCollection だけを読み Cascade を読まないことは、コードを読んで確かめただけ",
                        Parity
                            + "（行 `graph-save-excluded-children-are-not-written` / `graph-save-excluded-children-are-not-marked-by-mark-added` / `graph-save-excluded-children-are-kept-by-root-delete` / `graph-save-excluded-children-are-kept-by-execute-delete` / `graph-save-excluded-children-are-read-by-named-query-include` / `graph-save-excluded-children-blob-is-stripped-from-named-query-include` / `graph-save-excluded-logical-unique-is-accepted-and-reported` / `graph-save-excluded-logical-foreign-key-is-counted-by-reference-check`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "user-triggers",
                        "利用者のトリガー（監査・書き換え）のある表への書き込み",
                        "トリガーを張るのは生 SQL の手で、インメモリの保存先は生 SQL もトリガーも持たない。トリガーが行ごとに 1 回動くことと書き換えた列は、トリガーの種類ごとの監査の表・保存先の行を期待の手で書く必要があり、決まった形のシナリオが受け持つ。シナリオは SQLite の BackendParityFixture の 4 実装先（リモートのサーバーは QuickER 版 SQLite と EF Core SQLite）で流れ、SQL Server の系統は BackendParitySqlServerRuntimeTests のケース user-trigger-sqlserver-*（ConcurrencyFixture の rowversion の表）が持つ。EF Core の可搬の生成物（SQLite・PostgreSQL・MySQL・Oracle）は基底の Fact GeneratedEfCoreDialectRuntimeTestsBase.UserAuditTriggers_DoNotChangeCounts が持つ",
                        Parity
                            + "（行 `user-trigger-after-audit-direct-crud` / `user-trigger-after-audit-graph-save` / `user-trigger-after-audit-bulk-insert-and-execute-delete` / `user-trigger-after-rewrite-direct-crud`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "added-under-removed-parent",
                        "削除の印を付けた親の下に置いた新しい（Added の）行",
                        "削除する親の下の新しい行は DB に無いので消さないこと（同じキーの行が同じ保存の別の親の下・グラフの外にあっても残ること）と、フックの回数と順が変わらないことは、実装先ごとの値（残る行・フックの列）を期待の手で書く必要があり、決まった形のシナリオが受け持つ。乱数の列の削除は読み込んだ行だけにする",
                        Parity + "（行 `graph-delete-added-under-removed-*`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "foreign-key-spelled-apart",
                        "外部キーと親のキーの綴りだけが違う（大文字小文字・末尾の空白）保存済みの行を、親の下に置いた保存",
                        "その行を DB が受けるのは参照される列が大文字小文字を区別しない照合順序のときだけで、乱数の列の保存先は既定の照合順序で作る。照合順序を変えると、乱数の列のほかの値の比較まで変わる。綴りを書き換えないことは決まった形のシナリオが受け持ち、末尾の空白は SQL Server のケースが受け持つ",
                        Parity + "（行 `graph-foreign-key-spelled-as-stored-*`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "own-alternate-key-reference",
                        "自分の代替キーを参照する外部キーの表 anchors と、その 2 本目の外部キーの参照先 anchor_codes の書き込み・読み取り",
                        "書いた後に指す行と列の形で、どの実装先も断るか・EF Core 版だけが断るか・通るかが決まり、値そのものを期待の手で書く必要がある。列の形 × 前後の行 × 経路の組は、決まった形のシナリオが軸から全部組む",
                        Parity
                            + "（行 `own-key-near-from-self-to-self-update-async` / `own-key-base-from-self-to-new-row-save-many`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "graph-row-below-itself",
                        "自己参照の表で、行の子の一覧の下に自分と同じ実体があるグラフの保存と MarkAdded",
                        "変更のある行へ 2 つの道で届く形は、どの実装先も保存の前に断るので、乱数の列に混ぜると保存の手が断られるだけで後の列が何も比べなくなる。輪の形 × 変えた行 × 保存の引数 × 保存の口の組は、決まった形のシナリオが受け持つ",
                        Parity
                            + "（行 `ring-deep-changed-root` / `ring-none-deep-shared-row-changed`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Pending(
                        "unique-child-unfilled-foreign-key",
                        "外部キーを含む一意制約を持つカスケードの子の表で、親の値で埋める未設定の外部キーの新しい行が、同じ保存の削除する行の一意な値を取る形",
                        "後の区切り（BackendParity の世界の拡張）",
                        "BackendParityFixture の図に UNIQUE(親の外部キー, code) のカスケードの子の表が無い（世界は広げない）。書く順の判定（新しい行を削除の後へ回すか）は手書きのエンティティの判定の行が受け持つ",
                        "`GraphSaveOrderTests`（行 `hold-back-unfilled-fk-*`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Pending(
                        "composite-key-cascade-child",
                        "主キーが複数列のカスケードの子の表（最初の列だけ同じ 2 行の書く順と整合の検査）",
                        "後の区切り（BackendParity の世界の拡張）",
                        "BackendParityFixture の図の主キーは全部 1 列。QuickER 版とインメモリは主キーが 1 列でない表の Repository を作らないので、届くのは EF Core 版だけ。行のキーを全 [Key] の組で数えることは手書きのエンティティの判定の行が受け持つ",
                        "`GraphSaveOrderTests`（行 `composite-key-*`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Pending(
                        "other-dialects",
                        "SQLite 以外の方言の乱数の列",
                        "きっかけ待ち（実装先の一致の SQL Server の乱数の列）",
                        "乱数の列は SQLite の BackendParityFixture だけで流す。QuickER 版と EF Core の SQL は方言で分岐する（SQL Server の系統は乱数の保存だけを持つ）",
                        "`GeneratedRuntime/ParitySqlServerSaves`"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
                NotGenerated
                    .Accepted(
                        "one-to-one-child-outside-profile-tail",
                        "1 対 1 の子（customer_profiles）の手を本流の手の間に混ぜる形・プロフィールを持つ顧客の削除・プロフィールのほかの顧客への付け替え・外部キーを書かない新しいプロフィール",
                        "1 対 1 の子の手は、本流を引き終えた後に別の乱数の列で引く列（AppendProfileTail）だけが作る（本流の操作の列を変えない）。顧客の削除は、子を読まない削除で DB がカスケードしインメモリが子を残す（docs のインメモリの節の受け入れた差）。付け替えは子の外部キーを書き換えて別の顧客の根へ置く手が要り（置くだけでは外部キーとナビゲーションが食い違う）、子を持つ顧客への付け替えは一意制約に断られる。外部キーを書かない新しい子は、リモートの説明書の照合が NOT NULL の外部キーの欠けで断る。どれも実装先ごとの値を期待の手で書く必要があり、決まった形のシナリオが受け持つ",
                        Parity
                            + "（行 `one-to-one-cascade-delete-of-customer` / `one-to-one-graph-save-replace-and-move` / `one-to-one-graph-save-attach-new-unset-key`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "inmemory-other-writer-deletes-replaced-row",
                        "同じ保存で削除して同じキーで足した行を、インメモリのストアの公開（Publish）の前に他者が消す形（API レビューの D15）",
                        "乱数の列は 1 つの書き手の操作の列で、保存の途中（After のフックの待ち）にストアへ書く他者を作らない。公開はステージの「この保存がこのキーを消した」の印で、削除が 0 行に当たったとみなして挿入を書く（全件必須なら削除の NotFound）。決まった形の行が受け持つ",
                        "`InMemoryStoreAtomicityTests.Publish_WriteMeanwhile_KeepsColumnsTheSaveDidNotWrite`（形 delete-reinsert）・`ConcurrencyInMemoryRuntimeTests.SaveAsync_RemoveAndAddSameKey_RowDeletedDuringAfter`"
                    )
                    .InCells(Feature, "InMemory"),
                NotGenerated
                    .Accepted(
                        "inmemory-other-writer-during-blob-write",
                        "After のフックの blob の書き込みか、除外した無制限バイナリ列を引き継ぐ更新（PreserveUnset）の後、インメモリのストアの公開の前に他者が同じ行の別の列・blob を書く形（API レビューの D16。版なしの型と ForceOverwrite）",
                        "乱数の列は保存の途中にストアへ書く他者を作らない。公開は保存が書いた列だけを公開の時点の行へ書き（ステージの列の集合）、保存が書かない列は他者の値のまま残す（DB の blob の書き込み・除外列を書かない UPDATE と同じ）。決まった形の行が受け持つ",
                        "`InMemoryStoreAtomicityTests.Publish_WriteMeanwhile_KeepsColumnsTheSaveDidNotWrite`（形 update-carrying-blob）・`ConcurrencyInMemoryRuntimeTests.SaveAsync_WriteDuringAfter_KeepsColumnsTheSaveDidNotWrite`"
                    )
                    .InCells(Feature, "InMemory"),
                NotGenerated
                    .Accepted(
                        "logical-reference-delete",
                        "論理の外部キーに参照アクションを付けた表（folders・folder_items）の手（消す行と、それを指す行を同じ保存に渡す形）",
                        "参照アクションの組は外部キーごとに 1 つの決まった答え（論理なら残る・実際の CASCADE なら DB が消す）を持ち、消える側はインメモリの受け入れた差（外部キーを検査しない）になる。乱数の列に混ぜると、その手から後の比較が外れる。軸の全部の組を決まった形のシナリオが流す",
                        Parity
                            + "（行 `logical-reference-delete-logical-cascade` / `logical-reference-delete-logical-set-null` / `logical-reference-delete-real-cascade`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
                NotGenerated
                    .Accepted(
                        "hook-write-key-of-other-type",
                        "After のフックの context の WriteBinaryColumnAsync へ、主キーの列の型と違う型のキーを渡す形",
                        "乱数の列のフックは、保存した行のキー（列の型と同じ型）だけを渡す。型の違うキーの答えは列の型と渡す型の組で決まり、保存の列の並びに依らない。軸の全部の組を決まった形のシナリオが流す",
                        Parity
                            + "（行 `hook-write-key-type-bigint-int` / `hook-write-key-type-int-long` / `hook-write-key-type-bigint-text`）"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCoreSqlite", "InMemory", "Remote"),
            ]
        )
        {
            NoAreaReason =
                "保存の手（CRUD・グラフ保存・フック）の実装先どうしの一致で、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
