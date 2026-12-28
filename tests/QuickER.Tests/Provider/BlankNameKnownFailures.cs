using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>名前の形の総当たり（<see cref="BlankNameGrid"/>）の既知の失敗</summary>
internal static class BlankNameKnownFailures
{
    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } = new(EngineIds.Dialect, []);

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>();
}
