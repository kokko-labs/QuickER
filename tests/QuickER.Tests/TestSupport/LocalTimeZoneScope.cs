using System;
using System.Reflection;

namespace QuickER.Tests.TestSupport;

/// <summary>プロセスのローカルの時間帯を決めた時差へ差し替え、破棄で機械の時間帯へ戻す</summary>
/// <remarks>
/// <para>
/// 時差の書かれていない日時の読み方は、機械の時間帯で答えが変わる。UTC の機械（CI）では、機械の時間帯を付ける誤りと UTC とみなす
/// 正しい答えが同じ値になり、誤りが見えない。時間帯に依るテストは、機械の設定に頼らず、この助けで時間帯を決めて流す。
/// </para>
/// <para>
/// .NET はローカルの時間帯を差し替える公開の口を持たないので、<see cref="TimeZoneInfo"/> の内部の控え（静的なフィールド
/// <c>s_cachedData</c> の、インスタンスのフィールド <c>_localTimeZone</c>）を反射で書き換える。内部を触るのはこの型だけにする。
/// </para>
/// <para>
/// 差し替えた直後に、<see cref="TimeZoneInfo.Local"/> と、時差を渡さない <see cref="DateTimeOffset"/> の時差を確かめ、効いていなければ例外にする
/// （飛ばすと、時間帯に依るテストが黙って機械の時間帯で流れる）。.NET を上げてこの例外が出たら、<see cref="TimeZoneInfo"/> の実装で
/// <see cref="TimeZoneInfo.Local"/> が読む控えのフィールドの名前と型を調べ、<see cref="CacheField"/> と <see cref="LocalField"/> を直す。
/// </para>
/// <para>
/// 時間帯はプロセスに 1 つなので、使うテストのクラスは単独で走るコレクション（<see cref="ProcessWideSettingTestCollection"/>）に入れる。
/// </para>
/// </remarks>
internal sealed class LocalTimeZoneScope : IDisposable
{
    /// <summary>時間帯の控えを持つ静的なフィールドの名前</summary>
    private const string CacheField = "s_cachedData";

    /// <summary>控えの中の、ローカルの時間帯のフィールドの名前</summary>
    private const string LocalField = "_localTimeZone";

    /// <summary>ローカルの時間帯を、夏時間の無い決めた時差へ差し替える</summary>
    /// <param name="offset">UTC との時差</param>
    /// <exception cref="InvalidOperationException">差し替えが効いていない</exception>
    public LocalTimeZoneScope(TimeSpan offset)
    {
        var cacheField = typeof(TimeZoneInfo).GetField(
            CacheField,
            BindingFlags.NonPublic | BindingFlags.Static
        );
        var cache = cacheField?.GetValue(null);
        var localField = cache
            ?.GetType()
            .GetField(LocalField, BindingFlags.NonPublic | BindingFlags.Instance);

        if (localField is null)
        {
            throw new InvalidOperationException(
                $"TimeZoneInfo の内部の控え（{CacheField}.{LocalField}）が無い（.NET {Environment.Version}）。直し方は LocalTimeZoneScope の remarks"
            );
        }

        var name = $"QuickER.Tests {offset}";
        localField.SetValue(cache, TimeZoneInfo.CreateCustomTimeZone(name, offset, name, name));

        var local = TimeZoneInfo.Local.BaseUtcOffset;
        var implied = new DateTimeOffset(new DateTime(2024, 1, 15)).Offset;

        if (local != offset || implied != offset)
        {
            TimeZoneInfo.ClearCachedData();

            throw new InvalidOperationException(
                $"ローカルの時間帯の差し替えが効いていない（決めた時差 {offset}・TimeZoneInfo.Local {local}・DateTimeOffset {implied}・.NET {Environment.Version}）。直し方は LocalTimeZoneScope の remarks"
            );
        }
    }

    /// <summary>機械の時間帯へ戻す（控えを捨て、次に読むときに機械の設定から作り直させる）</summary>
    public void Dispose() => TimeZoneInfo.ClearCachedData();
}
