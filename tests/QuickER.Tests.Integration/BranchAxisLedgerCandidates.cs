using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>
/// 台帳より前の修正の隣の枝の候補（宣言だけ。照合は <see cref="BranchAxisLedgerChecks.CandidateProblems"/> と QuickER.Tests の台帳のテスト）
/// </summary>
/// <remarks>
/// <para>
/// 分岐の軸の台帳を作る前の修正のうち、直した分岐の隣の枝（同じ判定のほかの方言・実装先・入口・否定や短絡のもう一方）が残っていそうなものを
/// 覚えておく。候補は標準の軸に答えず、照らす先も持たない。修正の区切りが台帳の項目にしたら、ここから消す
/// （tests/QuickER.Tests/TestSupport/CLAUDE.md「分岐の軸の台帳と新しい行の札」）。
/// </para>
/// <para>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。台帳の宣言と同じく QuickER.Tests へ逆向きに Compile のリンクで入り、
/// このファイルは CLAUDE.md の照合の行 Id の本文から名前で外す。
/// </para>
/// </remarks>
internal static class BranchAxisLedgerCandidates
{
    /// <summary>候補の全部（並びは領域ごと・コミットの古い順）</summary>
    public static IReadOnlyList<BranchAxisCandidate> All { get; } =
    [
        // 値の束縛
        new(
            "cand-f0688cdd-handwritten-negation",
            "f0688cdd",
            BranchAxisLedgerEntries.ValueBinding,
            "簡易 DSL の NOT の押し下げは NULL 許容列の順序比較の否定を `col == null || !(col < x)` で書くが、手書きの LINQ の `!(x.Amount > v)` は翻訳器が `NOT (...)` を出し、NULL の行の答えが C# と割れたまま残る",
            "簡易 DSL の NOT をド・モルガンで原子まで押し下げ、NULL の行の答えを C# の否定に合わせた（3-3 #4）"
        ),
        new(
            "cand-f0688cdd-negated-null-vo-parameter",
            "f0688cdd",
            BranchAxisLedgerEntries.ValueBinding,
            "否定を出す枝のうち、値オブジェクト型のパラメータへ null を渡す形は docs の既知の制限に回しただけで、肯定と否定のどちらで C# と答えが割れるかを行で固定していない",
            "簡易 DSL の NOT の押し下げの docs に、値オブジェクト型のパラメータへの null の既知の制限を書き足した（3-3 #4）"
        ),
        new(
            "cand-757f9dc5-short-circuit",
            "757f9dc5",
            BranchAxisLedgerEntries.ValueBinding,
            "文字列一致の null 引数のガードは述語の木の全部の文字列一致を評価するので、`p != null && x.Name.Contains(p)` のように短絡の左で決まり右が評価されない形でも投げる。短絡の左右のどちらも行で流していない",
            "文字列一致の null 引数を全実装で ArgumentNullException にそろえ、強制点を SqlQuery.Where の 1 か所のガードにした"
        ),
        new(
            "cand-757f9dc5-two-arg-overload",
            "757f9dc5",
            BranchAxisLedgerEntries.ValueBinding,
            "文字列一致の判定は引数 1 つの呼び出しに限るので、`Contains(value, StringComparison)` のような引数 2 つの多重定義へ null を渡す形はガードの外にあり、翻訳器の扱いも確かめていない",
            "文字列一致の null 引数のガードを、引数 1 つの Contains・StartsWith・EndsWith の呼び出しで判定した"
        ),
        new(
            "cand-5ce508cd-json-collection",
            "5ce508cd",
            BranchAxisLedgerEntries.ValueBinding,
            "SQL Server のクエリのパラメータのインターセプターは、コレクションを 1 つずつのパラメータへ展開する形だけを扱い、JSON の 1 つのパラメータで送る構成の IN では桁の外の decimal・money・非 Unicode の文字が丸められるか化けうる",
            "SQL Server の EF Core 版が列の型に入らない値を丸める・断る欠陥を、パラメータのインターセプターで直した（区切り EP）"
        ),
        // 同期のエンジン
        new(
            "cand-726d264a-discard-server-chain",
            "726d264a",
            BranchAxisLedgerEntries.SyncEngine,
            "保留した行を参照する行の推移的な保留は取得した行だけを歩くので、ServerWins で捨てる行（主キーで読んだサーバーの行）の親の鎖は試行ごとに 1 段しか保留されず、深い鎖で試行の上限に当たりうる",
            "違反で保留した子を推移的に保留し、残した親が参照する消した親も残すようにした（同期エンジンの D1 の退行）"
        ),
        new(
            "cand-726d264a-held-parent-exists-locally",
            "726d264a",
            BranchAxisLedgerEntries.SyncEngine,
            "保留した親が端末にすでにあるときは、その親を参照する子を保留せずに進む。親が端末に古い内容であり、子が新しい参照の値で届く形を行で確かめていない",
            "保留した親を参照する子の保留を、親が端末に無いときに限った（同期エンジンの D1 の退行の直し）"
        ),
        new(
            "cand-726d264a-key-paging-vo-key",
            "726d264a",
            BranchAxisLedgerEntries.SyncEngine,
            "datetime2・date の主キーのページングはキーのテキストで束縛して CAST するようにしたが、主キーが値オブジェクトの表のキーの書式の経路を行で流しているかを確かめていない",
            "版なしの表の datetime2・date の主キーのページングで行を読み飛ばす不具合を直した（B1）"
        ),
        // EF Core
        new(
            "cand-49675dbb-held-back-npgsql",
            "49675dbb",
            BranchAxisLedgerEntries.EfCore,
            "後回しの行を書く 2 つ目の文脈の接続の戻し方は接続の出どころで 3 つに分かれ、Npgsql は破棄で Disposed を鳴らさないので、データソースとプールの形で戻した後の貸し出しが ObjectDisposedException になる疑いがある（SQL Server のドライバだけで確かめた）",
            "EF Core 版 Repository の代替キーのやり直しの偽の競合・書く列の無い行・2 つ目の文脈の接続を直した（修正 AI の K3・K4・K17）"
        ),
        new(
            "cand-acbbbba5-alternate-key-with-excluded-blob",
            "acbbbba5",
            BranchAxisLedgerEntries.EfCore,
            "リモートの要求で除外した無制限バイナリ列を書かないようにしたが、書く列を代替キーだけが持つ行を自分で書く経路と同時に起きる形は別の枝で、代替キーと除外した blob を両方持つ表はどのフィクスチャの図にも無い",
            "リモートの通信で、除外した無制限バイナリ列を値として運ばないようにした（区切り 43-1）"
        ),
        // EditModel
        new(
            "cand-bb5c77c5-editmodel-below-removed-descendant",
            "bb5c77c5",
            BranchAxisLedgerEntries.EditModel,
            "削除を保存した親を戻すとき、印の付いた子孫は足して消した行と同じ状態にし、その下の部分木をたどらない。孫の下に残る分岐は深さ 2 の世界では作れず、新旧どちらの振る舞いでも見ていない",
            "削除を保存した親を戻すと、削除の印の子まで Added にして挿入し直していた（5NEA6）"
        ),
        new(
            "cand-bb5c77c5-editmodel-parent-key-without-single-pk",
            "bb5c77c5",
            BranchAxisLedgerEntries.EditModel,
            "親の EditModel の共有の鍵は親の主キーが 1 列でなければ（型, 親側の列の値）のままなので、複合主キー・主キーなしの親の表へ複数の関係を張った形で違う親の行が 1 つの EditModel を共有する疑いがある",
            "同じ親の表へ主キーと一意な列で張る 2 本の関係の値が偶然等しいと、別の親の行が 1 つの EditModel を共有していた（5NEB8）"
        ),
        // ナビゲーション
        new(
            "cand-49675dbb-navigation-collection-kinds",
            "49675dbb",
            BranchAxisLedgerEntries.Navigation,
            "ナビゲーションの写しの Clear と Restore は IList と閉じた ICollection<T> だけを直したので、読み取り専用のコレクション・配列・ほかのコレクション型のナビゲーションを写して戻す枝を確かめていない",
            "リストでないコレクションのナビゲーションの Clear と Restore を直した（修正 AI の K8）"
        ),
        new(
            "cand-d3449f4b-fixup-consistent-graph",
            "d3449f4b",
            BranchAxisLedgerEntries.Navigation,
            "グラフの整合の検査は外部キーとナビゲーションが食い違うグラフだけを断るので、片方のコレクションを読んでいないグラフ・自己参照の外部キーが 2 本あるグラフは通り、EF Core の fix-up がナビゲーションを書き足して Save フックの回数と順が QuickER 版と割れうる",
            "持っている親と外部キーが食い違うグラフ・同じ行の別インスタンスを書く前に断る検査を足した（P3 の N2・N3）"
        ),
        new(
            "cand-bb5c77c5-include-reference-to-nonpk-column",
            "bb5c77c5",
            BranchAxisLedgerEntries.Navigation,
            "Include の判定は辿った先の表の主キーが 1 列かだけを見るので、外部キーが辿った先の主キーでない一意な列を参照する形で、QuickER 版・インメモリの Include が辿った先の行を主キーで引く実装と整合するかを確かめていない",
            "名前付きクエリの Include で辿った先の表の主キーが 1 列でないと実行時に必ず例外になる件を、生成時の警告で断るようにした（5NI1）"
        ),
    ];
}
