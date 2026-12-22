namespace QuickER.Provider;

/// <summary>同期スクリプト生成（DB 方言ごとに実装）</summary>
public interface ISyncScriptBuilder
{
    /// <summary><see cref="SyncPlanner"/> が組み立てた実行計画から対象方言の同期スクリプトを生成する</summary>
    string Build(SyncPlan plan);

    /// <summary>スクリプトを保存して手で流す前に知らないと危ないことの注意（英語・1 要素 1 文か 2 文）</summary>
    /// <remarks>
    /// <para>
    /// 保存したファイルの先頭のコメント（<see cref="SyncScriptFile"/>）に書く。同期の実行器がスクリプトの外で行うこと
    /// （トランザクション・接続の設定・検査）は、手で流すときには行われないので、その違いを書く。
    /// </para>
    /// <para>
    /// 既定の実装は置かない（方言が書き忘れたらビルドで止まる）。先頭のコメントもクライアントが読むので、
    /// 文にアンパサンドを書かず（SQL*Plus が置換変数として読む）、詳しい手順は docs に書く。
    /// </para>
    /// </remarks>
    IReadOnlyList<string> ManualRunNotes { get; }
}
