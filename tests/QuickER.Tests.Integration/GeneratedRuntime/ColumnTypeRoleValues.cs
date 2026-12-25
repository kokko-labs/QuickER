using System.Globalization;
using System.Net;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>組の対象の列へ書く値（互いに違う）</summary>
/// <param name="First">1 行目の値（空でない。子の表が参照する）</param>
/// <param name="Second">2 行目の値</param>
/// <param name="Third">更新と新しい行で使う値（空でない。違う値が 2 つしか無い型は null）</param>
/// <param name="SecondSortsFirst">並べ替えると 2 行目の値が先に来るか</param>
internal sealed record ColumnTypeRoleValues(
    object First,
    object Second,
    object? Third,
    bool SecondSortsFirst = false
)
{
    /// <summary>型の水準ごとの値（C# の型と並びは、水準の名前から手で決めた期待）</summary>
    /// <remarks>
    /// <para>
    /// 値の端（範囲・精度・桁）は値の束縛の生成の表と実装先どうしの一致が受ける。ここで見るのは型と役割の組なので、どの方言の綴りの
    /// 範囲にも入る普通の値を使う。符号なしの型だけは、符号つきの型に入らない値を 1 つ持つ（型の違いが出るのはそこだけ）。
    /// </para>
    /// <para>
    /// 無制限バイナリの 2 行目は空にする。除外した列は取得した Entity で空に見えるので、保存した空の値と取り違える誤りは、
    /// 空の値を持つ別の行があるときだけ現れる。
    /// </para>
    /// </remarks>
    private static readonly Dictionary<string, ColumnTypeRoleValues> ByType = new(
        StringComparer.Ordinal
    )
    {
        ["bool"] = new(false, true, null),
        ["byte"] = new((byte)1, (byte)2, (byte)3),
        ["sbyte"] = new((sbyte)-1, (sbyte)1, (sbyte)2),
        ["short"] = new((short)1, (short)2, (short)3),
        ["ushort"] = new((ushort)1, (ushort)40000, (ushort)3),
        ["int"] = new(1, 2, 3),
        ["uint"] = new(1u, 3_000_000_000u, 3u),
        ["long"] = new(1L, 2L, 3L),
        ["ulong"] = new(1UL, 10_000_000_000_000_000_000UL, 3UL),
        ["float"] = new(1.5f, 2.25f, 3.5f),
        ["double"] = new(1.5d, 2.25d, 3.5d),
        ["decimal"] = new(1m, 2.25m, 3.5m),
        ["string"] = new("a", "b", "c"),
        ["Guid"] = new(NewGuid(1), NewGuid(2), NewGuid(3)),
        ["DateTime"] = new(
            new DateTime(2024, 1, 1, 10, 0, 0),
            new DateTime(2024, 1, 2),
            new DateTime(2024, 1, 3)
        ),
        ["DateTimeOffset"] = new(
            new DateTimeOffset(2024, 1, 1, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2024, 1, 3, 0, 0, 0, TimeSpan.Zero)
        ),
        ["TimeSpan"] = new(TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(3)),
        ["byte[]"] = new(new byte[] { 1 }, new byte[] { 2 }, new byte[] { 3 }),
        [ColumnRoleGrid.Unbounded] = new(
            new byte[] { 1 },
            System.Array.Empty<byte>(),
            new byte[] { 3 },
            SecondSortsFirst: true
        ),
        [ColumnRoleGrid.RowVersion] = new(NewVersion(1), NewVersion(2), NewVersion(3)),
        [ColumnRoleGrid.IpAddress] = new(
            IPAddress.Parse("10.0.0.1"),
            IPAddress.Parse("10.0.0.2"),
            IPAddress.Parse("10.0.0.3")
        ),
        [ColumnRoleGrid.IpNetwork] = new(
            IPNetwork.Parse("10.0.0.0/16"),
            IPNetwork.Parse("10.1.0.0/16"),
            IPNetwork.Parse("10.2.0.0/16")
        ),
        [ColumnRoleGrid.Array] = new(new[] { 1 }, new[] { 1, 2 }, new[] { 3 }),
    };

    /// <summary>新しい 2 行に使う、空でない違う値の組</summary>
    public (object Left, object Right) NewPair => (First, Third ?? Second);

    /// <summary>計算列の式が返す 2 行の値</summary>
    /// <remarks>符号つきの型に入らない値は、式の中の DB ごとの綴りが列の型と関係なく決まるので使わない。</remarks>
    public object ComputedAt(int rowNumber) => rowNumber == 1 ? First : Third ?? Second;

    /// <summary>組の値</summary>
    /// <param name="cell">組</param>
    public static ColumnTypeRoleValues Of(ColumnRoleCell cell) =>
        // 採番の列は小数部を持たない綴りで描く
        cell.Type.Name == "decimal"
        && cell.Role.ValueSource == ColumnValueSource.Identity
            ? new(1m, 2m, 3m)
            : ByType[cell.Type.Name];

    /// <summary>値の写し（参照の等値で比べる誤りが、同じインスタンスで隠れないようにする）</summary>
    /// <param name="value">値</param>
    public static object Fresh(object value) =>
        value switch
        {
            System.Array array => array.Clone(),
            IPAddress address => new IPAddress(address.GetAddressBytes()),
            string text => new string(text.AsSpan()),
            _ => value,
        };

    /// <summary>値が等しいか（配列は中身で比べる）</summary>
    /// <param name="left">左の値</param>
    /// <param name="right">右の値</param>
    public static bool Same(object? left, object? right) =>
        left is System.Array && right is System.Array
            ? System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(
                left,
                right
            )
            : Equals(left, right);

    /// <summary>報告に書く値の綴り</summary>
    /// <param name="value">値</param>
    public static string Text(object? value) =>
        value switch
        {
            null => "null",
            byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
            System.Array array => $"[{string.Join(",", array.Cast<object>().Select(Text))}]",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
        };

    private static Guid NewGuid(byte last) => new(0, 0, 0, [0, 0, 0, 0, 0, 0, 0, last]);

    private static byte[] NewVersion(byte last) => [0, 0, 0, 0, 0, 0, 0, last];
}
