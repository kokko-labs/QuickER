namespace QuickER.Provider;

/// <summary>同期スクリプト生成（DB 方言ごとに実装）</summary>
public interface ISyncScriptBuilder
{
    /// <summary><see cref="SyncPlanner"/> が組み立てた実行計画から対象方言の同期スクリプトを生成する</summary>
    string Build(SyncPlan plan);

    /// <summary>スクリプトを保存したファイル（<see cref="SyncScriptFile"/>）の先頭に書く、手で流す人への注意と接続を整える文</summary>
    /// <remarks>
    /// 既定の実装は置かない（方言が書き忘れたらビルドで止まる）。接続を整える文は、DDL のファイル（<see cref="DdlScriptFile"/>）もここから引く。
    /// </remarks>
    ManualRunNotes ManualRunNotes { get; }
}
