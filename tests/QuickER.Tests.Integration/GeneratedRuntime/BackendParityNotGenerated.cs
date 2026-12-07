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
                    .Pending(
                        "other-dialects",
                        "SQLite 以外の方言の乱数の列",
                        "きっかけ待ち（実装先の一致の SQL Server の乱数の列）",
                        "乱数の列は SQLite の BackendParityFixture だけで流す。QuickER 版と EF Core の SQL は方言で分岐する（SQL Server の系統は乱数の保存だけを持つ）",
                        "`GeneratedRuntime/ParitySqlServerSaves`"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
                NotGenerated
                    .Pending(
                        "update-takes-unique-value-before-releaser",
                        "同じ保存の更新する行が手放す一意な値（代替キーでないもの）を、手放す行より前に渡した更新する行が取る順",
                        "区切り「一意な値を手放す行と取る行の渡し順」",
                        "EF Core 版は一意の索引の元の値で文を並べる（AdoptReleasedUniqueValuesAsync）ので、渡した順に依らず手放しを先に流して通す。QuickER 版はグラフの順に書くので、取る行が先に DB に届いて一意制約に断られる。乱数の列の手 TakeReleasedName は後ろの行が取る順だけを作る。QuickER 版を先にする方針なので、その区切りで QuickER 版も手放す行を先に並べるか、既知の違いとして docs と決まった形のシナリオで固定するかを決める",
                        NotGenerated.Unguarded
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
