namespace QuickER.Provider;

/// <summary>
/// 既定値の無い NOT NULL の列を行のある表へ足したときに、DB が既存の行をどう扱うか
/// （<see cref="SyncDialectCapabilities.FillOfAddedNotNullColumn"/> の答え）
/// </summary>
public enum AddedNotNullColumnFill
{
    /// <summary>行があれば追加を断る</summary>
    Refused,

    /// <summary>
    /// 断らずに、使えない日時で埋めうる（MySQL の <c>timestamp</c>＝既定の設定で <c>0000-00-00 00:00:00</c>、設定によっては現在の日時）
    /// </summary>
    UnusableDate,

    /// <summary>断らずに、型の暗黙の既定値（0・空文字列など）で埋める（MySQL のほかの型）</summary>
    TypeDefault,
}
