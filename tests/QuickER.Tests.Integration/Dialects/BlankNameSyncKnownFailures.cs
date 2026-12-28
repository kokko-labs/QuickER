using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>名前の無い表と列の同期（実 DB）の既知の失敗の一覧</summary>
internal static class BlankNameSyncKnownFailures
{
    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } = new(EngineIds.Dialect, []);

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>();
}
