using System;

namespace QuickER.Provider;

/// <summary>索引のキー 1 つと表の 1 行の長さの上限と、列がそれぞれの中で占めるバイト数の数え方</summary>
/// <param name="KeyBytes">キーの列の合計のバイト数の上限</param>
/// <param name="RowBytes">1 行の列の合計のバイト数の上限</param>
/// <param name="KeyColumnBytes">
/// 列がキーの中で占めるバイト数（引数は、数える型・DB の今の型〔足す列なら null〕・DB の今の列の最大バイト数〔取込の事実。無ければ null〕）。
/// 決められなければ null
/// </param>
/// <param name="RowColumnBytes">列が行の中で占めるバイト数（引数は <paramref name="KeyColumnBytes"/> と同じ。数えない型は 0）</param>
/// <remarks>
/// <para>
/// 主キー・一意制約・外部キーの端の列は索引に入るので、キーか行の合計が上限を超える文は、行の値に依らず断られる。計画は、キーの合計が上限を
/// 超えるか決められない文と、行の合計が上限を超える文を <see cref="SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit"/> で名指しする。
/// </para>
/// <para>一意でない索引は取込が持ち帰らないので、外部キーの端でない列の索引は数えない。</para>
/// </remarks>
public sealed record LengthLimits(
    int KeyBytes,
    int RowBytes,
    Func<string, string?, long?, long?> KeyColumnBytes,
    Func<string, string?, long?, long> RowColumnBytes
);
