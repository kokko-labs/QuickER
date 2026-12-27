using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>範囲の次元 1 つ（例：書き手＝generated・user-code）</summary>
/// <param name="Id">次元の Id（領域の中で一意・小文字とハイフン）</param>
/// <param name="Name">次元の名前</param>
/// <param name="Values">値（文字通りに全部を列挙する）</param>
/// <remarks>
/// <para>
/// 次元は、値の正本（<see cref="Canonical"/>＝製品の列挙・名前の一覧の名前）と、正本を持たない理由（<see cref="NoCanonicalReason"/>）の
/// ちょうど一方を持つ。正本を持つ次元の値は Integration のテストが正本と同じ集合であることを照らす（正本に値を足して範囲の全体を
/// 書き忘れると、新しい値を確かめていない主張が全体を覆うとして通るため）。
/// </para>
/// </remarks>
public sealed record ScopeDimension(string Id, string Name, IReadOnlyList<string> Values)
{
    /// <summary>値の正本の名前（例：<c>RuntimeTarget</c>・<c>SyncModelTransport</c>・<c>DialectNames.All</c>）</summary>
    public string? Canonical { get; init; }

    /// <summary>正本を持たない理由（テストの区分で製品に列挙が無い、など）</summary>
    public string? NoCanonicalReason { get; init; }
}

/// <summary>次元ごとの値の集合の直積（どの次元も値を列挙して書き、省略で「全部」にしない）</summary>
/// <param name="Values">次元の Id → 値の並び</param>
/// <remarks>
/// <para>
/// 省略を「全部」と読むと、次元に値を足したとき古い主張が黙って新しい値まで覆う。だから箱は領域の範囲の全体のどの次元も名指し、値を
/// 文字通りに並べる（定数の配列で書くと、配列に値を足したとき主張が黙って広がるので、文字通りの値で書く運用にする）。
/// </para>
/// </remarks>
public sealed record ScopeBox(
    IReadOnlyList<(string Dimension, IReadOnlyList<string> Values)> Values
)
{
    /// <summary>箱を作る</summary>
    /// <param name="values">次元の Id と値</param>
    public static ScopeBox Of(params (string Dimension, string[] Values)[] values) =>
        new([.. values.Select(value => (value.Dimension, (IReadOnlyList<string>)value.Values))]);

    /// <inheritdoc/>
    public override string ToString() =>
        string.Join(
            " × ",
            Values.Select(value => $"{value.Dimension}={{{string.Join(",", value.Values)}}}")
        );
}

/// <summary>範囲の全体から除く、理由つきの成り立たない組</summary>
/// <param name="Box">成り立たない組の箱</param>
/// <param name="Reason">成り立たない理由</param>
public sealed record ScopeImpossible(ScopeBox Box, string Reason);

/// <summary>領域の範囲の全体（次元の直積から、成り立たない組を除いたもの）</summary>
/// <param name="Dimensions">次元</param>
/// <param name="Impossible">成り立たない組</param>
public sealed record ScopeUniverse(
    IReadOnlyList<ScopeDimension> Dimensions,
    IReadOnlyList<ScopeImpossible> Impossible
);

/// <summary>根拠の範囲の、覆わない箱（後の区切りで確かめる）</summary>
/// <param name="Box">覆わない箱</param>
/// <param name="Reason">覆わない理由（<see cref="LevelReasonKind.Pending"/> だけ）</param>
public sealed record ScopeGap(ScopeBox Box, LevelReason Reason);

/// <summary>否定の主張の根拠の範囲（確かめた箱と、覆わない箱）</summary>
/// <param name="Checked">確かめた箱</param>
/// <param name="Gaps">覆わない箱</param>
/// <remarks>
/// <para>
/// 確かめた箱と覆わない箱の和は範囲の全体を覆い、確かめた箱と覆わない箱は重ならない。関係ない答え・Accepted の理由・Accepted の作らない形は
/// 覆わない箱を持てない（確かめた箱だけで全体を覆う）。部分だけ関係ない答え（<see cref="AxisAnswer.IrrelevantWithin"/>）は覆わない箱を 1 つ以上持つ。
/// </para>
/// </remarks>
public sealed record EvidenceScope(IReadOnlyList<ScopeBox> Checked, IReadOnlyList<ScopeGap> Gaps)
{
    /// <summary>全体を確かめた範囲</summary>
    /// <param name="boxes">確かめた箱</param>
    public static EvidenceScope All(params ScopeBox[] boxes) => new(boxes, []);
}

/// <summary>範囲の要る主張のうち、まだ範囲を書いていないもの（減るだけの写しの 1 行）</summary>
/// <param name="Kind">主張の種類（<see cref="ScopeClaimKinds"/>）</param>
/// <param name="Id">主張の Id</param>
/// <param name="Reason">主張の理由の文（指紋の元）</param>
public sealed record ScopeClaim(string Kind, string Id, string Reason)
{
    /// <summary>写しの行（<c>Id#指紋</c>。指紋は理由の文の SHA-256 の先頭 8 桁。未点検は指紋の無い Id）</summary>
    public string Key =>
        Kind == ScopeClaimKinds.Unchecked ? Id : $"{Id}#{EvidenceScopes.Fingerprint(Reason)}";
}

/// <summary>範囲の要る主張の種類（写しの JSON の鍵）</summary>
public static class ScopeClaimKinds
{
    /// <summary>関係ない答え（<c>ledger/{項目}/{軸}</c>）</summary>
    public const string Irrelevant = "irrelevant";

    /// <summary>交差させる答えの入れない水準の Accepted（<c>ledger/{項目}/{軸}/{水準}</c>）</summary>
    public const string Excluded = "excluded";

    /// <summary>照らす範囲に入れない名前の Accepted（<c>ledger/{項目}/range/{名前}</c>）</summary>
    public const string Range = "range";

    /// <summary>軸の水準の作らない理由の Accepted（<c>ledger-def/{領域}/{軸}/{水準}</c>）</summary>
    public const string LevelDefinition = "level-def";

    /// <summary>領域を持つ作らない形の宣言の Accepted の形（<c>ng/{生成器}/{Id}</c>）</summary>
    public const string NotGenerated = "not-generated";

    /// <summary>未点検を許す軸に答えていない項目（<c>unchecked/{項目}/{軸}</c>。指紋なし）</summary>
    public const string Unchecked = "unchecked";

    /// <summary>
    /// 証拠を求める領域の、証拠の無い否定の答え（<c>ledger/{項目}/{軸}</c>・<c>ledger/{項目}/{軸}/{水準}</c>・<c>ledger/{項目}/range/{名前}</c>。
    /// 集め方は <see cref="ClaimEvidence.UnevidencedClaims"/>）
    /// </summary>
    public const string Unevidenced = "unevidenced";

    /// <summary>種類の全部（写しの鍵の順）</summary>
    public static IReadOnlyList<string> All { get; } =
    [Irrelevant, Excluded, Range, LevelDefinition, NotGenerated, Unchecked, Unevidenced];
}

/// <summary>写しとの照合の結果</summary>
/// <param name="Problems">問題（範囲の無い主張が写しに無い・写しの行に当たる主張が無い・知らない種類）</param>
/// <param name="Kept">写しのうち今も当たる行（種類ごと・序数の順。書き直しはこれだけを書く）</param>
/// <param name="Missing">写しに無い範囲の無い主張（新しい・書き直した主張）</param>
public sealed record ScopeBaselineResult(
    IReadOnlyList<string> Problems,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Kept,
    IReadOnlyList<ScopeClaim> Missing
);

/// <summary>
/// 否定の主張の根拠の範囲の照合：範囲の全体の形・範囲の形と被覆（総当たり）・範囲の要る主張の集め方・減るだけの写し
/// </summary>
/// <remarks>
/// <para>
/// 範囲の全体の直積は小さい（領域ごとに数十の点）ので、箱の被覆は点を総当たりで数える。
/// </para>
/// <para>
/// 減るだけの写し（<c>scope-baseline.json</c>）は、まだ範囲を書いていない主張の <c>Id#指紋</c> を種類ごとに持つ。範囲の無い主張が写しに無ければ
/// 赤（新しい主張か、理由を書き直した主張）、写しの行に当たる主張が無ければ赤（範囲を書いた・消した。書き直しで落とす）。書き直しは今も当たる行
/// だけを書き、行を足さない。写しのファイルが無いときに全部を書く道は無い。
/// </para>
/// </remarks>
public static class EvidenceScopes
{
    /// <summary>理由の文の指紋（UTF-8 の SHA-256 の先頭 8 桁・小文字の 16 進）</summary>
    /// <param name="reason">理由の文</param>
    public static string Fingerprint(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        return Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reason)))[..8]
            .ToLowerInvariant();
    }

    /// <summary>範囲の全体の形の問題（次元・値・成り立たない組）</summary>
    /// <param name="area">領域の Id（問題の文の頭）</param>
    /// <param name="universe">範囲の全体（null なら書き忘れ）</param>
    public static IReadOnlyList<string> UniverseProblems(string area, ScopeUniverse? universe)
    {
        if (universe is null)
        {
            return [$"{area}: 範囲の全体（Universe）が無い"];
        }

        var problems = new List<string>();
        var dimensions = universe.Dimensions ?? [];

        if (dimensions.Count == 0)
        {
            problems.Add($"{area}: 範囲の全体に次元が無い");
        }

        foreach (
            var duplicate in dimensions
                .GroupBy(dimension => dimension?.Id ?? "", StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
        )
        {
            problems.Add($"{area}: 範囲の次元 {duplicate.Key} が重複している");
        }

        foreach (var dimension in dimensions)
        {
            if (dimension is null || string.IsNullOrWhiteSpace(dimension.Id))
            {
                problems.Add($"{area}: 範囲の次元の Id が空");
                continue;
            }

            var values = dimension.Values ?? [];

            if (values.Count == 0)
            {
                problems.Add($"{area}: 範囲の次元 {dimension.Id} に値が無い");
            }

            foreach (
                var duplicate in values
                    .GroupBy(value => value ?? "", StringComparer.Ordinal)
                    .Where(group => group.Count() > 1 || string.IsNullOrWhiteSpace(group.Key))
            )
            {
                problems.Add(
                    $"{area}: 範囲の次元 {dimension.Id} の値「{duplicate.Key}」が空か重複している"
                );
            }

            var hasCanonical = !string.IsNullOrWhiteSpace(dimension.Canonical);
            var hasReason = !string.IsNullOrWhiteSpace(dimension.NoCanonicalReason);

            if (hasCanonical == hasReason)
            {
                problems.Add(
                    $"{area}: 範囲の次元 {dimension.Id} は、値の正本（Canonical）と正本を持たない理由（NoCanonicalReason）のちょうど一方を書く"
                );
            }
            else if (
                hasReason && FactorInventoryGuard.IsVagueReason(dimension.NoCanonicalReason!.Trim())
            )
            {
                problems.Add(
                    $"{area}: 範囲の次元 {dimension.Id} の正本を持たない理由が具体的でない（{dimension.NoCanonicalReason}）"
                );
            }
        }

        foreach (var impossible in universe.Impossible ?? [])
        {
            if (
                impossible is null
                || string.IsNullOrWhiteSpace(impossible.Reason)
                || FactorInventoryGuard.IsVagueReason(impossible.Reason.Trim())
            )
            {
                problems.Add($"{area}: 成り立たない組の理由が具体的でない（{impossible?.Reason}）");
            }

            if (impossible?.Box is not null)
            {
                problems.AddRange(
                    BoxProblems(universe, impossible.Box, checkImpossible: false)
                        .Select(problem => $"{area}: 成り立たない組 {impossible.Box}: {problem}")
                );
            }
        }

        return problems;
    }

    /// <summary>
    /// 根拠の範囲の問題（箱の形・成り立たない組に入る値・被覆・重なり・覆わない箱の理由・覆わない箱を持てない主張・部分だけ関係ない答えの覆わない箱）
    /// </summary>
    /// <param name="universe">範囲の全体</param>
    /// <param name="scope">根拠の範囲</param>
    /// <param name="mayHaveGaps">覆わない箱を持てるか（関係ない答え・Accepted は偽）</param>
    /// <param name="mustHaveGaps">覆わない箱を 1 つ以上持つか（部分だけ関係ない答えは真）</param>
    public static IReadOnlyList<string> ScopeProblems(
        ScopeUniverse universe,
        EvidenceScope scope,
        bool mayHaveGaps,
        bool mustHaveGaps
    )
    {
        ArgumentNullException.ThrowIfNull(universe);
        ArgumentNullException.ThrowIfNull(scope);

        var problems = new List<string>();
        var checkedBoxes = scope.Checked ?? [];
        var gaps = scope.Gaps ?? [];
        var shapeOk = true;

        foreach (var box in checkedBoxes)
        {
            var found = BoxProblems(universe, box, checkImpossible: true);
            shapeOk &= found.Count == 0;
            problems.AddRange(found.Select(problem => $"確かめた箱 {box}: {problem}"));
        }

        foreach (var gap in gaps)
        {
            var found = gap?.Box is null
                ? ["箱が無い"]
                : BoxProblems(universe, gap.Box, checkImpossible: true);
            shapeOk &= found.Count == 0;
            problems.AddRange(found.Select(problem => $"覆わない箱 {gap?.Box}: {problem}"));

            if (gap?.Reason is null || gap.Reason.Kind != LevelReasonKind.Pending)
            {
                problems.Add(
                    $"覆わない箱 {gap?.Box} の理由が Pending でない（覆わない箱は後の区切りで確かめる）"
                );
            }
            else
            {
                problems.AddRange(
                    gap.Reason.Problems().Select(problem => $"覆わない箱 {gap.Box}: {problem}")
                );
            }
        }

        if (!mayHaveGaps && gaps.Count > 0)
        {
            problems.Add(
                "関係ない答え・Accepted は覆わない箱を持てない（確かめた箱だけで全体を覆う。覆えなければ Pending か IrrelevantWithin にする）"
            );
        }

        if (mustHaveGaps && gaps.Count == 0)
        {
            problems.Add(
                "部分だけ関係ない答え（IrrelevantWithin）に覆わない箱が無い（全体を確かめたなら Irrelevant にする）"
            );
        }

        if (!shapeOk)
        {
            return problems;
        }

        var checkedPoints = checkedBoxes
            .SelectMany(box => Points(universe, box))
            .ToHashSet(StringComparer.Ordinal);
        var gapPoints = gaps.SelectMany(gap => Points(universe, gap.Box))
            .ToHashSet(StringComparer.Ordinal);

        problems.AddRange(
            checkedPoints
                .Intersect(gapPoints)
                .Order(StringComparer.Ordinal)
                .Select(point => $"確かめた箱と覆わない箱が {point} で重なる")
        );
        problems.AddRange(
            PossiblePoints(universe)
                .Where(point => !checkedPoints.Contains(point) && !gapPoints.Contains(point))
                .Select(point => $"範囲が {point} を覆わない（確かめた箱にも覆わない箱にも無い）")
        );

        return problems;
    }

    /// <summary>範囲の全体の、成り立つ点（次元の順に <c>次元=値</c> を <c>・</c> でつないだもの）</summary>
    /// <param name="universe">範囲の全体</param>
    public static IReadOnlyList<string> PossiblePoints(ScopeUniverse universe)
    {
        ArgumentNullException.ThrowIfNull(universe);

        var impossible = (universe.Impossible ?? [])
            .Where(entry => entry?.Box is not null)
            .SelectMany(entry => Points(universe, entry.Box))
            .ToHashSet(StringComparer.Ordinal);
        IEnumerable<IReadOnlyList<string>> all =
        [
            [],
        ];

        foreach (var dimension in universe.Dimensions)
        {
            all =
            [
                .. all.SelectMany(prefix =>
                    dimension.Values.Select(value =>
                        (IReadOnlyList<string>)[.. prefix, $"{dimension.Id}={value}"]
                    )
                ),
            ];
        }

        return
        [
            .. all.Select(point => string.Join("・", point))
                .Where(point => !impossible.Contains(point)),
        ];
    }

    /// <summary>箱の形の問題（範囲の全体の次元をちょうど 1 回ずつ名指す・値は次元にあり空でも重複でもない・成り立たない組に入る点が無い）</summary>
    private static List<string> BoxProblems(
        ScopeUniverse universe,
        ScopeBox box,
        bool checkImpossible
    )
    {
        var problems = new List<string>();
        var named = (box.Values ?? []).ToList();

        foreach (var dimension in universe.Dimensions ?? [])
        {
            var entries = named
                .Where(entry =>
                    string.Equals(entry.Dimension, dimension.Id, StringComparison.Ordinal)
                )
                .ToList();

            if (entries.Count == 0)
            {
                problems.Add($"次元 {dimension.Id} の値を列挙していない（省略で「全部」にしない）");
                continue;
            }

            if (entries.Count > 1)
            {
                problems.Add($"次元 {dimension.Id} を 2 回以上書いている");
            }

            var values = entries.SelectMany(entry => entry.Values ?? []).ToList();

            if (values.Count == 0)
            {
                problems.Add($"次元 {dimension.Id} の値が空");
            }

            foreach (
                var value in values.Where(value =>
                    !dimension.Values.Contains(value, StringComparer.Ordinal)
                )
            )
            {
                problems.Add($"次元 {dimension.Id} に値 {value} が無い");
            }

            foreach (
                var duplicate in values
                    .GroupBy(value => value, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
            )
            {
                problems.Add($"次元 {dimension.Id} の値 {duplicate.Key} が重複している");
            }
        }

        foreach (
            var entry in named.Where(entry =>
                !(universe.Dimensions ?? []).Any(dimension =>
                    string.Equals(dimension.Id, entry.Dimension, StringComparison.Ordinal)
                )
            )
        )
        {
            problems.Add($"範囲の全体に次元 {entry.Dimension} が無い");
        }

        if (problems.Count == 0 && checkImpossible)
        {
            var impossible = (universe.Impossible ?? [])
                .Where(item => item?.Box is not null)
                .SelectMany(item => Points(universe, item.Box))
                .ToHashSet(StringComparer.Ordinal);

            problems.AddRange(
                Points(universe, box)
                    .Where(impossible.Contains)
                    .Select(point =>
                        $"成り立たない組の点 {point} を含む（成り立たない組の中の値は書かない）"
                    )
            );
        }

        return problems;
    }

    /// <summary>箱の点（形の問題の無い箱だけ。範囲の全体の次元の順）</summary>
    private static IReadOnlyList<string> Points(ScopeUniverse universe, ScopeBox box)
    {
        IEnumerable<IReadOnlyList<string>> all =
        [
            [],
        ];

        foreach (var dimension in universe.Dimensions)
        {
            var values = box
                .Values.Where(entry =>
                    string.Equals(entry.Dimension, dimension.Id, StringComparison.Ordinal)
                )
                .SelectMany(entry => entry.Values)
                .ToList();
            all =
            [
                .. all.SelectMany(prefix =>
                    values.Select(value =>
                        (IReadOnlyList<string>)[.. prefix, $"{dimension.Id}={value}"]
                    )
                ),
            ];
        }

        return [.. all.Select(point => string.Join("・", point))];
    }

    /// <summary>
    /// 台帳と作らない形の宣言の、範囲の要る主張の全部の問題：領域の範囲の全体の形・範囲を書いた主張の範囲・作らない形の宣言の領域の実在
    /// </summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    /// <param name="declarations">作らない形の宣言</param>
    /// <remarks>
    /// <para>
    /// 範囲を書いた主張は、領域の範囲の全体で照らす：関係ない答えと Accepted は確かめた箱だけで全体を覆い、部分だけ関係ない答えは覆わない箱を
    /// 1 つ以上持ち、Pending は覆わない箱を持ってよい。部分だけ関係ない答えは範囲を必須にする。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<string> ClaimProblems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas,
        IReadOnlyList<NotGeneratedDeclaration> declarations
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(declarations);

        var problems = new List<string>();
        var areaById = areas
            .Where(area => area?.Id is not null)
            .GroupBy(area => area.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var area in areaById.Values)
        {
            problems.AddRange(UniverseProblems(area.Id, area.Universe));
        }

        void Check(
            string where,
            string areaId,
            EvidenceScope? scope,
            bool mayHaveGaps,
            bool mustHaveGaps
        )
        {
            if (scope is null)
            {
                if (mustHaveGaps)
                {
                    problems.Add($"{where}: 部分だけ関係ない答え（IrrelevantWithin）に範囲が無い");
                }

                return;
            }

            if (
                !areaById.TryGetValue(areaId, out var area)
                || area.Universe is null
                || UniverseProblems(areaId, area.Universe).Count > 0
            )
            {
                problems.Add($"{where}: 範囲を照らす領域 {areaId} の範囲の全体が無いか壊れている");
                return;
            }

            problems.AddRange(
                ScopeProblems(area.Universe, scope, mayHaveGaps, mustHaveGaps)
                    .Select(problem => $"{where}: {problem}")
            );
        }

        void CheckReason(string where, string areaId, LevelReason? reason)
        {
            if (reason is not null)
            {
                var pending = reason.Kind == LevelReasonKind.Pending;
                Check(where, areaId, reason.Scope, mayHaveGaps: pending, mustHaveGaps: false);
            }
        }

        foreach (var area in areaById.Values)
        {
            foreach (var axis in (area.Axes ?? []).Where(axis => axis is not null))
            {
                foreach (var level in (axis.Levels ?? []).Where(level => level is not null))
                {
                    CheckReason($"{area.Id}/{axis.Id}/{level.Id}", area.Id, level.NotCreated);
                }
            }
        }

        foreach (var item in items.Where(item => item is not null))
        {
            foreach (var answer in (item.Answers ?? []).Where(answer => answer is not null))
            {
                var where = $"{item.Id}/{answer.Axis}";

                if (!answer.Crosses)
                {
                    Check(
                        where,
                        item.Area,
                        answer.Scope,
                        mayHaveGaps: answer.Within,
                        mustHaveGaps: answer.Within
                    );
                }
                else if (answer.Scope is not null)
                {
                    problems.Add(
                        $"{where}: 交差させる答えは範囲を持たない（範囲は入れない水準の理由に書く）"
                    );
                }

                foreach (
                    var excluded in (answer.Excluded ?? []).Where(excluded => excluded is not null)
                )
                {
                    CheckReason($"{where}/{excluded.Level}", item.Area, excluded.Reason);
                }
            }

            foreach (
                var excluded in (item.RangeExclusions ?? []).Where(excluded => excluded is not null)
            )
            {
                CheckReason($"{item.Id}/range/{excluded.Target}", item.Area, excluded.Reason);
            }
        }

        foreach (var declaration in declarations.Where(declaration => declaration is not null))
        {
            if (declaration.Area is { } areaId && !areaById.ContainsKey(areaId))
            {
                problems.Add(
                    $"作らない形の宣言 {declaration.Generator} の領域 {areaId} が台帳に無い"
                );
                continue;
            }

            foreach (var shape in (declaration.Shapes ?? []).Where(shape => shape is not null))
            {
                if (declaration.Area is { } shapeArea)
                {
                    Check(
                        $"{declaration.Generator}/{shape.Id}",
                        shapeArea,
                        shape.Scope,
                        mayHaveGaps: shape.Kind == KnownKind.Pending,
                        mustHaveGaps: false
                    );
                }
            }
        }

        return problems;
    }

    /// <summary>範囲の要る主張のうち、まだ範囲を書いていないもの（写しの行の元）</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    /// <param name="declarations">作らない形の宣言</param>
    /// <remarks>
    /// <para>
    /// 数えるのは、関係ない答え（部分だけ関係ない答えは範囲が必須なので数えない）・Accepted の入れない水準・Accepted の照らす範囲に入れない名前・
    /// Accepted の軸の水準の作らない理由・領域を持つ作らない形の宣言の Accepted の形。Pending は後の区切りの約束なので数えない。
    /// </para>
    /// <para>
    /// 未点検（後から足した軸〔<see cref="StandardAxis.UncheckedIn"/>〕に答えていない項目）も同じ写しで数える。理由の文を持たないので、写しの行は
    /// 指紋の無い Id だけにする。証拠の無い否定の答え（<see cref="ClaimEvidence.UnevidencedClaims"/>）も同じ写しで数える。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<ScopeClaim> UnscopedClaims(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas,
        IReadOnlyList<NotGeneratedDeclaration> declarations
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(declarations);

        var claims = new List<ScopeClaim>();

        static bool Unscoped(LevelReason? reason) =>
            reason is { Kind: LevelReasonKind.Accepted, Scope: null };

        foreach (var area in areas.Where(area => area is not null))
        {
            foreach (var axis in (area.Axes ?? []).Where(axis => axis is not null))
            {
                foreach (
                    var level in (axis.Levels ?? []).Where(level => Unscoped(level?.NotCreated))
                )
                {
                    claims.Add(
                        new(
                            ScopeClaimKinds.LevelDefinition,
                            $"ledger-def/{area.Id}/{axis.Id}/{level.Id}",
                            level.NotCreated!.Reason
                        )
                    );
                }
            }
        }

        foreach (var item in items.Where(item => item is not null))
        {
            foreach (var answer in (item.Answers ?? []).Where(answer => answer is not null))
            {
                if (!answer.Crosses && !answer.Within && answer.Scope is null)
                {
                    claims.Add(
                        new(
                            ScopeClaimKinds.Irrelevant,
                            $"ledger/{item.Id}/{answer.Axis}",
                            answer.Reason ?? ""
                        )
                    );
                }

                foreach (
                    var excluded in (answer.Excluded ?? []).Where(excluded =>
                        Unscoped(excluded?.Reason)
                    )
                )
                {
                    claims.Add(
                        new(
                            ScopeClaimKinds.Excluded,
                            $"ledger/{item.Id}/{answer.Axis}/{excluded.Level}",
                            excluded.Reason.Reason
                        )
                    );
                }
            }

            foreach (
                var excluded in (item.RangeExclusions ?? []).Where(excluded =>
                    Unscoped(excluded?.Reason)
                )
            )
            {
                claims.Add(
                    new(
                        ScopeClaimKinds.Range,
                        $"ledger/{item.Id}/range/{excluded.Target}",
                        excluded.Reason.Reason
                    )
                );
            }
        }

        foreach (
            var declaration in declarations.Where(declaration => declaration?.Area is not null)
        )
        {
            foreach (
                var shape in (declaration.Shapes ?? []).Where(shape =>
                    shape is { Kind: KnownKind.Accepted, Scope: null }
                )
            )
            {
                claims.Add(
                    new(
                        ScopeClaimKinds.NotGenerated,
                        $"ng/{declaration.Generator}/{shape.Id}",
                        shape.Reason
                    )
                );
            }
        }

        claims.AddRange(
            BranchAxisLedgerChecks
                .UncheckedAnswers(items, areas)
                .Select(pair => new ScopeClaim(
                    ScopeClaimKinds.Unchecked,
                    $"unchecked/{pair.Item.Id}/{pair.Axis.Id}",
                    ""
                ))
        );
        claims.AddRange(ClaimEvidence.UnevidencedClaims(items, areas));

        return claims;
    }

    /// <summary>写しを読む（<c>{"claims": {"種類": ["Id#指紋", …]}}</c>）</summary>
    /// <param name="json">写しのテキスト</param>
    /// <exception cref="InvalidDataException">形が違う</exception>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseBaseline(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);

        if (
            !document.RootElement.TryGetProperty("claims", out var claims)
            || claims.ValueKind != JsonValueKind.Object
        )
        {
            throw new InvalidDataException("写しにオブジェクト claims が無い");
        }

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var kind in claims.EnumerateObject())
        {
            if (kind.Value.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"写しの種類 {kind.Name} が配列でない");
            }

            result[kind.Name] =
            [
                .. kind
                    .Value.EnumerateArray()
                    .Select(item =>
                        item.ValueKind == JsonValueKind.String
                            ? item.GetString()!
                            : throw new InvalidDataException(
                                $"写しの種類 {kind.Name} に文字列でない項目がある"
                            )
                    ),
            ];
        }

        return result;
    }

    /// <summary>写しのテキストを作る（種類は <see cref="ScopeClaimKinds.All"/> の順で全部・行は序数の順・改行は LF）</summary>
    /// <param name="claims">種類 → 行</param>
    public static string RenderBaseline(IReadOnlyDictionary<string, IReadOnlyList<string>> claims)
    {
        ArgumentNullException.ThrowIfNull(claims);

        using var stream = new MemoryStream();

        using (
            var writer = new Utf8JsonWriter(
                stream,
                new JsonWriterOptions
                {
                    Indented = true,
                    NewLine = "\n",
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }
            )
        )
        {
            writer.WriteStartObject();
            writer.WriteStartObject("claims");

            foreach (var kind in ScopeClaimKinds.All)
            {
                writer.WriteStartArray(kind);

                foreach (
                    var line in (claims.TryGetValue(kind, out var lines) ? lines : []).Order(
                        StringComparer.Ordinal
                    )
                )
                {
                    writer.WriteStringValue(line);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>範囲の無い主張と写しを照合する（両方向に厳しく）</summary>
    /// <param name="claims">範囲の無い主張（<see cref="UnscopedClaims"/>）</param>
    /// <param name="baseline">写し（<see cref="ParseBaseline"/>）</param>
    public static ScopeBaselineResult CheckBaseline(
        IReadOnlyList<ScopeClaim> claims,
        IReadOnlyDictionary<string, IReadOnlyList<string>> baseline
    )
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(baseline);

        var problems = new List<string>();
        var kept = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var missing = new List<ScopeClaim>();

        foreach (
            var unknown in baseline.Keys.Where(kind =>
                !ScopeClaimKinds.All.Contains(kind, StringComparer.Ordinal)
            )
        )
        {
            problems.Add($"写しに知らない種類 {unknown} がある");
        }

        foreach (var kind in ScopeClaimKinds.All)
        {
            var current = claims.Where(claim => claim.Kind == kind).ToList();
            var currentKeys = current.Select(claim => claim.Key).ToHashSet(StringComparer.Ordinal);
            var recorded = baseline.TryGetValue(kind, out var lines) ? lines : [];
            var recordedSet = recorded.ToHashSet(StringComparer.Ordinal);

            foreach (
                var duplicate in current
                    .GroupBy(claim => claim.Id, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
            )
            {
                problems.Add($"{kind}: 主張の Id {duplicate.Key} が重複している");
            }

            foreach (var claim in current.Where(claim => !recordedSet.Contains(claim.Key)))
            {
                missing.Add(claim);
                problems.Add(
                    kind == ScopeClaimKinds.Unevidenced
                        ? $"{kind}: 証拠の無い答え {claim.Key} が写しに無い（新しい答えか理由を書き直した答え。流した行かソースの規則を ProvedBy で名指すか、流していなければ Pending にする）"
                    : kind == ScopeClaimKinds.Unchecked
                        ? $"{kind}: 未点検 {claim.Key} が写しに無い（新しい項目は後から足した軸にも答える。写しは書き直しで行を足せない）"
                    : $"{kind}: 範囲の無い主張 {claim.Key} が写しに無い（新しい主張か理由を書き直した主張。根拠の範囲〔Scope〕を書く）"
                );
            }

            foreach (
                var line in recorded
                    .Where(line => !currentKeys.Contains(line))
                    .Order(StringComparer.Ordinal)
            )
            {
                problems.Add(
                    kind == ScopeClaimKinds.Unevidenced
                        ? $"{kind}: 写しの行 {line} に当たる証拠の無い答えが無い（証拠を書いたか答えを変えた。書き直しで落とす）"
                    : kind == ScopeClaimKinds.Unchecked
                        ? $"{kind}: 写しの行 {line} に当たる未点検が無い（軸に答えたか項目を消した。書き直しで落とす）"
                    : $"{kind}: 写しの行 {line} に当たる範囲の無い主張が無い（範囲を書いたか主張を消した。書き直しで落とす）"
                );
            }

            kept[kind] =
            [
                .. recorded
                    .Where(currentKeys.Contains)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];
        }

        return new(problems, kept, missing);
    }
}
