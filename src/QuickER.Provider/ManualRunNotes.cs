namespace QuickER.Provider;

/// <summary>SQL のファイルを手で流す人のために、方言がファイルの先頭に書くもの</summary>
/// <remarks>
/// <para>
/// 同期の実行器がスクリプトの外で行うこと（トランザクション・接続の設定・検査）は、手で流すときには行われない。
/// 文で補えるものは <see cref="SetupStatement"/> に、流す人が知って手を打つものは <see cref="Comments"/> に書く。
/// </para>
/// <para>
/// 書くのはファイルだけで、QuickER が自分で流すスクリプトには入らない。同期スクリプトのファイル（<see cref="SyncScriptFile"/>）は両方を、
/// DDL のファイル（<see cref="DdlScriptFile"/>）は文だけを書く。
/// </para>
/// <para>
/// 名前の Notes は、手で流すときにだけ要るもの全体を指す。文も、流す人の代わりに接続を整える同じ役目なので、注意と分けた名前を付けない。
/// </para>
/// </remarks>
public sealed record ManualRunNotes
{
    /// <summary>流す前に知らないと危ないことの注意（英語・1 要素 1 文か 2 文。先頭のコメントに書く）</summary>
    /// <remarks>
    /// 先頭のコメントもクライアントが読むので、アンパサンドを書かず（SQL*Plus が置換変数として読む）、詳しい手順は docs に書く。
    /// </remarks>
    public required IReadOnlyList<string> Comments { get; init; }

    /// <summary>スクリプトの前に 1 回だけ流す、接続を整える文（終端の <c>;</c> まで。要らない方言は null）</summary>
    public required string? SetupStatement { get; init; }
}
