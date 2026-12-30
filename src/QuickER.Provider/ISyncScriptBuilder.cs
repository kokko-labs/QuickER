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

    /// <summary>
    /// 外れたままの制約を付け直す SQL のファイル（<see cref="ConstraintRestoreScriptFile"/>）の先頭に書く注意と接続を整える文
    /// （制約だけを付ける文が無く、付け直す SQL を書けない方言は <c>null</c>）
    /// </summary>
    /// <remarks>
    /// 同期スクリプトの注意とは流し方が逆になる（途中で断られても最後まで流す）ので、別の項目にする。既定の実装は置かない。
    /// </remarks>
    ManualRunNotes? RestoreRunNotes { get; }
}
