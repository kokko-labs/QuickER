using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace QuickER.Tests.TestSupport.Engines;

/// <summary>軸の水準の照らす先の種類</summary>
public enum LevelTargetKind
{
    /// <summary>生成の表の水準（台帳の部分の名前・因子・水準）</summary>
    Generated,

    /// <summary>総当たりの生成器の形（生成器の台帳の部分の名前・形の Id）</summary>
    Fuzz,

    /// <summary>決まった形の行（札の対象の表の名前・行 Id）</summary>
    Row,
}

/// <summary>
/// 軸の水準の照らす先（その水準を範囲の方言・実装先で作る・流すことを、出どころで照らす）
/// </summary>
/// <param name="Kind">種類</param>
/// <param name="Source">
/// 出どころ（<see cref="LevelTargetKind.Generated"/> と <see cref="LevelTargetKind.Fuzz"/> は台帳の部分の名前、
/// <see cref="LevelTargetKind.Row"/> は札の対象の表の名前）
/// </param>
/// <param name="Name">因子の名前・形の Id・行 Id</param>
/// <param name="Level">生成の表の水準の名前（<see cref="LevelTargetKind.Generated"/> だけ）</param>
public sealed record LevelTarget(LevelTargetKind Kind, string Source, string Name, string? Level)
{
    /// <summary>生成の表の水準</summary>
    /// <param name="tablePart">台帳の部分の名前（例 <c>SyncPlan/ShapeRows</c>）</param>
    /// <param name="factor">因子</param>
    /// <param name="level">水準</param>
    public static LevelTarget Generated(string tablePart, string factor, string level) =>
        new(LevelTargetKind.Generated, tablePart, factor, level);

    /// <summary>総当たりの生成器の形</summary>
    /// <param name="generatorPart">生成器の台帳の部分の名前（例 <c>SyncPlan/Fuzz</c>）</param>
    /// <param name="shape">形の Id</param>
    public static LevelTarget Fuzz(string generatorPart, string shape) =>
        new(LevelTargetKind.Fuzz, generatorPart, shape, null);

    /// <summary>決まった形の行</summary>
    /// <param name="table">札の対象の表の名前</param>
    /// <param name="rowId">行 Id</param>
    public static LevelTarget Row(string table, string rowId) =>
        new(LevelTargetKind.Row, table, rowId, null);

    /// <inheritdoc/>
    public override string ToString() =>
        Kind switch
        {
            LevelTargetKind.Generated => $"{Source} {Name}={Level}",
            LevelTargetKind.Fuzz => $"{Source} の形 {Name}",
            _ => $"{Source} の行 {Name}",
        };
}

/// <summary>入れない・作らない理由の種類</summary>
public enum LevelReasonKind
{
    /// <summary>製品・DB・docs の事実で関係しない（作らない形の宣言があればその Id で名指しする）</summary>
    Accepted,

    /// <summary>後の区切りで入れる（区切りの名前が必須）</summary>
    Pending,
}

/// <summary>水準を入れない理由（項目の答え）か、軸の水準に照らす先が無い理由（軸の定義）</summary>
/// <param name="Kind">種類</param>
/// <param name="Reason">理由（具体的に）</param>
/// <param name="Slice">後の区切り（<see cref="LevelReasonKind.Pending"/> だけ・必須）</param>
/// <param name="NotGeneratedId">作らない形の宣言の名前（<c>生成器/Id</c>。<see cref="LevelReasonKind.Accepted"/> だけ・任意）</param>
public sealed record LevelReason(
    LevelReasonKind Kind,
    string Reason,
    string? Slice = null,
    string? NotGeneratedId = null
)
{
    /// <summary>事実で関係しない</summary>
    /// <param name="reason">理由</param>
    /// <param name="notGeneratedId">作らない形の宣言の名前（<c>生成器/Id</c>）</param>
    public static LevelReason Accepted(string reason, string? notGeneratedId = null) =>
        new(LevelReasonKind.Accepted, reason, null, notGeneratedId);

    /// <summary>後の区切りで入れる</summary>
    /// <param name="slice">区切りの名前</param>
    /// <param name="reason">理由</param>
    public static LevelReason Pending(string slice, string reason) =>
        new(LevelReasonKind.Pending, reason, slice);

    /// <summary>
    /// 根拠の範囲（Accepted は確かめた箱だけで領域の範囲の全体を覆う・Pending は覆わない箱を持ってよい。範囲の無い Accepted は減るだけの写しに
    /// 載っているときだけ通る＝<see cref="EvidenceScopes.UnscopedClaims"/>）
    /// </summary>
    public EvidenceScope? Scope { get; init; }

    /// <summary>根拠の範囲を持つ理由</summary>
    /// <param name="scope">根拠の範囲</param>
    public LevelReason Within(EvidenceScope scope) => this with { Scope = scope };

    /// <summary>理由の証拠（流した行か、ソースの規則。照合は <see cref="ClaimEvidence"/>）</summary>
    public IReadOnlyList<RowRef> Evidence { get; init; } = [];

    /// <summary>証拠を持つ理由</summary>
    /// <param name="evidence">流した行か、ソースの規則</param>
    public LevelReason ProvedBy(params RowRef[] evidence) => this with { Evidence = evidence };

    /// <summary>理由の形の問題（理由の空と曖昧・Pending の区切りの空・Accepted の区切り・Pending の作らない形の宣言）</summary>
    public IEnumerable<string> Problems()
    {
        if (!Enum.IsDefined(Kind))
        {
            yield return $"知らない理由の種類 {Kind}";
        }

        if (string.IsNullOrWhiteSpace(Reason) || FactorInventoryGuard.IsVagueReason(Reason.Trim()))
        {
            yield return $"理由が具体的でない（{Reason}）";
        }

        if (Kind == LevelReasonKind.Pending && string.IsNullOrWhiteSpace(Slice))
        {
            yield return "Pending に後の区切りの名前が無い";
        }

        if (Kind == LevelReasonKind.Accepted && Slice is not null)
        {
            yield return "Accepted が区切りを持つ（後の区切りで入れるなら Pending にする）";
        }

        if (Kind == LevelReasonKind.Pending && NotGeneratedId is not null)
        {
            yield return "Pending が作らない形の宣言を名指ししている（宣言は Accepted の根拠）";
        }

        if (NotGeneratedId is not null && !NotGeneratedIdPattern.IsMatch(NotGeneratedId))
        {
            yield return $"作らない形の宣言の名前 {NotGeneratedId} が「生成器/Id」の形でない";
        }
    }

    /// <summary>作らない形の宣言の名前の形（生成器の名前・スラッシュ・Id）</summary>
    private static readonly Regex NotGeneratedIdPattern = new(
        "^[A-Za-z][A-Za-z0-9./]*/[a-z0-9]+(?:-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant
    );

    /// <inheritdoc/>
    public override string ToString() =>
        Kind == LevelReasonKind.Pending ? $"Pending（{Slice}）：{Reason}"
        : NotGeneratedId is null ? $"Accepted：{Reason}"
        : $"Accepted（{NotGeneratedId}）：{Reason}";
}

/// <summary>軸の水準（照らす先を 1 つ以上持つか、照らす先が無い理由を持つ）</summary>
/// <param name="Id">水準の Id（軸の中で一意・小文字とハイフン。項目の答えが指す）</param>
/// <param name="Name">水準の名前</param>
/// <param name="Targets">照らす先</param>
/// <param name="NotCreated">照らす先が無い理由（照らす先が無いときだけ・必須）</param>
public sealed record AxisLevel(
    string Id,
    string Name,
    IReadOnlyList<LevelTarget> Targets,
    LevelReason? NotCreated = null
);

/// <summary>領域の標準の軸の 1 つ</summary>
/// <param name="Id">軸の Id（領域の中で一意・小文字とハイフン）</param>
/// <param name="Name">軸の名前</param>
/// <param name="Question">修正のたびに答える問い（どんな隣の場合があるか）</param>
/// <param name="Levels">水準（交差させる答えは、どの水準も入れるか入れないかのちょうど一方にする）</param>
/// <param name="RequiresDeclarationCheck">
/// 交差させると答えるとき、水準の選び方の点検（直した分岐が読む方言の宣言ごとに、真の方言と偽の方言で答えが変わる水準があるか）を
/// <see cref="AxisAnswer.Declarations"/> に書かせる軸か
/// </param>
/// <param name="LevelsFromTargets">
/// 範囲の軸か（水準を書かず、領域の範囲の名前〔<see cref="StandardAxisArea.Targets"/>〕をそのまま水準にする。入れる水準は、結び済みなら結びの
/// 水準が出る方言・実装先に、答えだけなら照らす範囲にあることを照らす）
/// </param>
public sealed record StandardAxis(
    string Id,
    string Name,
    string Question,
    IReadOnlyList<AxisLevel> Levels,
    bool RequiresDeclarationCheck = false,
    bool LevelsFromTargets = false
)
{
    /// <summary>
    /// 既存の項目の答えの無さを未点検として許す軸の、答える区切り（後から足した軸だけが持つ。null なら答えの無い項目は赤）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 未点検は台帳のファイルに書かず、減るだけの写し（<c>scope-baseline.json</c> の種類 <see cref="ScopeClaimKinds.Unchecked"/>）にだけ置く。
    /// 写しは書き直しで行を足せないので、写しに無い（項目, 軸）の答えの無さ（新しい項目）は赤になる。答えると写しの行が当たらなくなり、
    /// 書き直しで落とす。
    /// </para>
    /// </remarks>
    public string? UncheckedIn { get; init; }
}

/// <summary>領域の標準の軸の一覧</summary>
/// <param name="Id">領域の Id（台帳の項目の <see cref="BranchAxisItem.Area"/> が指す）</param>
/// <param name="Name">領域の名前</param>
/// <param name="Axes">軸（台帳の項目は全部に答える）</param>
/// <param name="Targets">
/// 領域の範囲の名前の全体（方言・実装先・転送。指摘のセルの範囲と答えだけの項目の照らす範囲はこの中から書く。製品の名前との一致は
/// 呼び出し側が照らす）
/// </param>
public sealed record StandardAxisArea(
    string Id,
    string Name,
    IReadOnlyList<StandardAxis> Axes,
    IReadOnlyList<string> Targets
)
{
    /// <summary>
    /// 否定の主張の根拠の範囲を照らす範囲の全体（既定値なし。書き忘れは <see cref="EvidenceScopes.ClaimProblems"/> が名指す）
    /// </summary>
    public ScopeUniverse? Universe { get; init; }

    /// <summary>否定の答えに証拠（流した行か、ソースの規則）を求める領域か（<see cref="ClaimEvidence"/>）</summary>
    public bool RequiresEvidence { get; init; }
}

/// <summary>交差させる答えで入れる水準</summary>
/// <param name="Level">軸の水準の Id</param>
/// <param name="ExtraTargets">項目の側で足す照らす先（軸の水準の照らす先に足して照らす）</param>
public sealed record LevelInclusion(string Level, IReadOnlyList<LevelTarget> ExtraTargets);

/// <summary>交差させる答えで入れない水準と理由</summary>
/// <param name="Level">軸の水準の Id</param>
/// <param name="Reason">入れない理由</param>
public sealed record LevelExclusion(string Level, LevelReason Reason);

/// <summary>台帳の札の対象の表の行（判定役の独立の行・照らす先の名指しに使う）</summary>
/// <param name="Table">表の名前</param>
/// <param name="RowId">行 Id</param>
public sealed record RowRef(string Table, string RowId)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Table} {RowId}";
}

/// <summary>方言の宣言の軸の、水準の選び方の点検の 1 つ</summary>
/// <param name="Member">直した分岐が読む方言の宣言（<c>型.メンバー</c>）</param>
/// <param name="Levels">真の方言と偽の方言で答えが変わる水準</param>
/// <param name="JudgeReads">
/// 判定役（静的な規則・網の関係）がこの宣言を読むか（読むなら、判定役が製品と同じ答えを予言して DB なしの網が緑のまま残るので、
/// 実 DB の行か宣言を読まない独立の写しの行を <see cref="Witness"/> に名指しする）
/// </param>
/// <param name="Witness">判定役が宣言を読むときの、実 DB の行か独立の写しの行</param>
public sealed record DeclarationCheck(
    string Member,
    string Levels,
    bool JudgeReads,
    RowRef? Witness = null
)
{
    /// <summary>
    /// 宣言の値が見ていない性質で、後の区切りで確かめる Pending（<see cref="LevelReason.Pending"/> だけ・区切りの名前と理由が必須）。
    /// 範囲の軸の水準（方言・実装先）を範囲から外さずに、宣言の点検の側に残す。台帳の Pending の一覧に、水準の欄を
    /// <see cref="Member"/> にして並ぶ
    /// </summary>
    public IReadOnlyList<LevelReason> Pendings { get; init; } = [];
}

/// <summary>標準の軸への答え</summary>
/// <param name="Axis">軸の Id</param>
/// <param name="Crosses">交差させるか（偽なら関係ない）</param>
/// <param name="Reason">関係ない理由（交差させる答えでは null）</param>
/// <param name="Included">入れる水準（交差させる答えだけ）</param>
/// <param name="Excluded">入れない水準と理由（交差させる答えだけ）</param>
/// <param name="With">
/// 交差の相手として名指しする生成の表の因子と水準（生成の表の照らす先を照らすとき、入れる水準の因子に足して組にする。相手を名指しした答えの入れる水準は、相手を全部掛けられる生成の表の照らす先でだけ通り、総当たりの形と決まった形の行では通らない）
/// </param>
/// <param name="Declarations">
/// 水準の選び方の点検（<see cref="StandardAxis.RequiresDeclarationCheck"/> の軸で交差させるとき 1 つ以上）
/// </param>
public sealed record AxisAnswer(
    string Axis,
    bool Crosses,
    string? Reason,
    IReadOnlyList<LevelInclusion> Included,
    IReadOnlyList<LevelExclusion> Excluded,
    IReadOnlyList<LevelRef> With,
    IReadOnlyList<DeclarationCheck> Declarations
)
{
    /// <summary>交差させる（軸のどの水準も入れるか入れないかのちょうど一方）</summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="included">入れる水準</param>
    /// <param name="excluded">入れない水準と理由</param>
    /// <param name="with">交差の相手の因子と水準</param>
    /// <param name="declarations">水準の選び方の点検（方言の宣言の軸だけ）</param>
    public static AxisAnswer Cross(
        string axis,
        IReadOnlyList<LevelInclusion> included,
        IReadOnlyList<LevelExclusion> excluded,
        IReadOnlyList<LevelRef>? with = null,
        IReadOnlyList<DeclarationCheck>? declarations = null
    ) => new(axis, true, null, included, excluded, with ?? [], declarations ?? []);

    /// <summary>関係ない</summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="reason">関係ない理由</param>
    public static AxisAnswer Irrelevant(string axis, string reason) =>
        new(axis, false, reason, [], [], [], []);

    /// <summary>根拠の範囲の全体で関係ない（確かめた箱だけで領域の範囲の全体を覆う）</summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="reason">関係ない理由</param>
    /// <param name="scope">根拠の範囲（覆わない箱を持たない）</param>
    public static AxisAnswer Irrelevant(string axis, string reason, EvidenceScope scope) =>
        Irrelevant(axis, reason) with
        {
            Scope = scope,
        };

    /// <summary>確かめた範囲では関係ない（残りは覆わない箱の Pending で、後の区切りで確かめる）</summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="reason">確かめた範囲で関係ない理由</param>
    /// <param name="scope">根拠の範囲（覆わない箱を 1 つ以上持つ）</param>
    public static AxisAnswer IrrelevantWithin(string axis, string reason, EvidenceScope scope) =>
        Irrelevant(axis, reason) with
        {
            Scope = scope,
            Within = true,
        };

    /// <summary>
    /// 関係ない答えの根拠の範囲（交差させる答えは持たない。範囲の無い関係ない答えは減るだけの写しに載っているときだけ通る）
    /// </summary>
    public EvidenceScope? Scope { get; init; }

    /// <summary>部分だけ関係ない答えか（<see cref="IrrelevantWithin"/>。関係ない答えと同じく交差させない）</summary>
    public bool Within { get; init; }

    /// <summary>関係ない答えの証拠（流した行か、ソースの規則。照合は <see cref="ClaimEvidence"/>）</summary>
    public IReadOnlyList<RowRef> Evidence { get; init; } = [];

    /// <summary>証拠を持つ関係ない答え</summary>
    /// <param name="evidence">流した行か、ソースの規則</param>
    public AxisAnswer ProvedBy(params RowRef[] evidence) => this with { Evidence = evidence };

    /// <summary>
    /// 範囲の軸に交差させる（入れる・入れない水準は書かない。結び済みは結びの水準が出る方言・実装先と
    /// <see cref="BranchBinding.AbsentTargets"/>、答えだけは <see cref="BranchAxisItem.Range"/> と
    /// <see cref="BranchAxisItem.RangeExclusions"/> から導く）
    /// </summary>
    /// <param name="axis">軸の Id</param>
    /// <param name="declarations">水準の選び方の点検（方言の宣言の軸だけ）</param>
    public static AxisAnswer Range(string axis, params DeclarationCheck[] declarations) =>
        new(axis, true, null, [], [], [], declarations);
}

/// <summary>答えだけの項目の照らす範囲に入れない方言・実装先（領域の範囲の名前 − 照らす範囲の名前ごと）</summary>
/// <param name="Target">方言・実装先の名前</param>
/// <param name="Reason">入れない理由（Accepted / Pending。Pending は区切り必須）</param>
/// <param name="Basis">根拠（空でよい。書くならリポジトリの根からの相対パスと「見出し」か、宣言のメンバー名 <c>型.メンバー</c>）</param>
public sealed record RangeExclusion(string Target, LevelReason Reason, string? Basis = null);

/// <summary>台帳の項目の状態</summary>
public enum BranchAxisStatus
{
    /// <summary>予定（因子の名前を文で持つ・表に未結び）</summary>
    Planned,

    /// <summary>結び済み・未修正（生成の表に水準を足したが、製品はまだ直していない）</summary>
    BoundUnfixed,

    /// <summary>結び済み・修正済み（指摘のセルが必ず含む行にあり、観測され、分岐に入った証拠が出る）</summary>
    BoundFixed,

    /// <summary>
    /// 答えだけ（低の指摘・過去の修正。判定役・結び・証拠を持たず、交差させる軸を水準で答え、照らす範囲〔<see cref="BranchAxisItem.Range"/>〕で
    /// 入れる水準を照らす）
    /// </summary>
    AnswerOnly,
}

/// <summary>予定の項目の結び（文で持つ）</summary>
/// <param name="Table">生成の表（作る区切りを添える）</param>
/// <param name="Levels">入力の因子と水準</param>
/// <param name="Cell">指摘のセル（範囲つき）</param>
/// <param name="Evidence">分岐に入った証拠</param>
public sealed record PlannedBinding(string Table, string Levels, string Cell, string Evidence);

/// <summary>入力の因子の水準</summary>
/// <param name="Factor">因子の名前</param>
/// <param name="Level">水準の名前</param>
public sealed record LevelRef(string Factor, string Level);

/// <summary>項目の水準が出ない方言・実装先</summary>
/// <param name="Target">方言・実装先の名前</param>
/// <param name="Reason">出ない理由</param>
/// <param name="Basis">根拠（リポジトリの根からの相対パスと「見出し」、か宣言のメンバー名 <c>型.メンバー</c>）</param>
public sealed record AbsentTarget(string Target, string Reason, string Basis);

/// <summary>結び済みの項目の結び（構造で持つ）</summary>
/// <param name="TablePart">生成の表＝台帳の部分の名前（<see cref="ProtectionNames.EnginePart"/> の形。例 <c>SyncPlan/ShapeRows</c>）</param>
/// <param name="Levels">入力の因子と水準（表の次元表にあるもの）</param>
/// <param name="CellRow">指摘のセル＝生成の表の必ず含む行（<see cref="RequiredRow.Id"/>）</param>
/// <param name="CellTargets">指摘のセルの範囲（方言・実装先）</param>
/// <param name="Evidence">分岐に入った証拠の名前（判定の関数は生成の表の側に置き、名前で引く）</param>
/// <param name="AbsentTargets">項目の水準が出ない方言・実装先と理由・根拠</param>
public sealed record BranchBinding(
    string TablePart,
    IReadOnlyList<LevelRef> Levels,
    string CellRow,
    IReadOnlyList<string> CellTargets,
    string Evidence,
    IReadOnlyList<AbsentTarget> AbsentTargets
);

/// <summary>分岐の軸の台帳の 1 項目（直し残しの指摘 1 つ）</summary>
/// <param name="Id">項目の Id（小文字・数字・ハイフン。新しい行の札 <see cref="RowTag.Ledger"/> が指す）</param>
/// <param name="Finding">指摘（何が直し残しか）</param>
/// <param name="Area">領域の標準の軸の一覧の Id</param>
/// <param name="Status">状態</param>
/// <param name="Plan">予定の結び（予定の項目だけ）</param>
/// <param name="Binding">結び済みの結び（結び済みの項目だけ）</param>
/// <param name="Judge">
/// 判定役（結び済みの項目は CLAUDE.md の「ガード：」と同じ書き方＝地図の名前・テストの名前。予定の項目は文。修正済みは必須。
/// 答えだけの項目は求めない）
/// </param>
/// <param name="Answers">標準の軸への答え（領域の全部の軸にちょうど 1 つ）</param>
/// <param name="FixedIn">直す区切り（予定と結び済み・未修正）</param>
public sealed record BranchAxisItem(
    string Id,
    string Finding,
    string Area,
    BranchAxisStatus Status,
    PlannedBinding? Plan,
    BranchBinding? Binding,
    string Judge,
    IReadOnlyList<AxisAnswer> Answers,
    string? FixedIn
)
{
    /// <summary>
    /// 答えだけの項目の照らす範囲（方言・実装先。領域の範囲の名前から書き、指摘のセルの範囲の代わりに入れる水準を照らす）
    /// </summary>
    public IReadOnlyList<string> Range { get; init; } = [];

    /// <summary>
    /// 答えだけの項目の照らす範囲に入れない方言・実装先と理由（領域の範囲の名前 − <see cref="Range"/> の名前ごとにちょうど 1 つ。
    /// 範囲の軸の入れない水準になる）
    /// </summary>
    public IReadOnlyList<RangeExclusion> RangeExclusions { get; init; } = [];

    /// <summary>入れる水準を照らす範囲（結び済みは指摘のセルの範囲・答えだけは照らす範囲・予定は無い）</summary>
    public IReadOnlyList<string> CheckedTargets =>
        Status switch
        {
            BranchAxisStatus.BoundFixed or BranchAxisStatus.BoundUnfixed => Binding?.CellTargets
                ?? [],
            BranchAxisStatus.AnswerOnly => Range ?? [],
            _ => [],
        };
}

/// <summary>軸の水準の Pending（項目の答えの入れない水準・宣言の点検の Pending か、軸の水準の照らす先が無い理由）</summary>
/// <param name="Item">項目の Id（軸の定義の Pending は null）</param>
/// <param name="Area">領域の Id</param>
/// <param name="Axis">軸の Id</param>
/// <param name="Level">水準の Id（宣言の点検の Pending は宣言の <c>型.メンバー</c>）</param>
/// <param name="Slice">後の区切り</param>
/// <param name="Reason">理由</param>
public sealed record AxisLevelPending(
    string? Item,
    string Area,
    string Axis,
    string Level,
    string Slice,
    string Reason
)
{
    /// <inheritdoc/>
    public override string ToString() =>
        $"{Item ?? "(軸の定義)"} {Area}/{Axis}/{Level} → {Slice}：{Reason}";
}

/// <summary>台帳より前の修正の隣の枝の候補（項目にするのは修正の区切り）</summary>
/// <remarks>
/// <para>
/// 台帳を作る前の修正は、直した分岐の隣の枝（同じ判定のほかの方言・実装先・入口・否定や短絡のもう一方）を軸の答えで確かめていない。
/// 候補は項目の手前の覚えで、標準の軸に答えず、照らす先も持たない。修正の区切りが項目にしたら候補を消す（同じ指摘が項目と候補の
/// 両方にあると <see cref="BranchAxisLedgerChecks.CandidateProblems"/> が名指す）。
/// </para>
/// </remarks>
/// <param name="Id">候補の Id（小文字・数字・ハイフン）</param>
/// <param name="Commit">隣の枝を残した修正のコミット（16 進 7〜40 桁）</param>
/// <param name="Area">領域の標準の軸の一覧の Id</param>
/// <param name="Branch">隣の枝の文（どの分岐のどの場合が残っているか）</param>
/// <param name="Finding">きっかけの指摘（指摘の番号か、修正の要約。項目の指摘の文にこの文字列が現れたら、その項目と重なるとみなす）</param>
public sealed record BranchAxisCandidate(
    string Id,
    string Commit,
    string Area,
    string Branch,
    string Finding
);

/// <summary>
/// 分岐の軸の台帳の照合（構造・状態・標準の軸への答え・根拠の形）。宣言は純粋なデータで、生成の表に依る照合（証拠・セルの観測・
/// 水準が出る方言）と判定役の実在は呼び出し側が行う
/// </summary>
public static partial class BranchAxisLedgerChecks
{
    /// <summary>台帳の宣言のファイルの名前（CLAUDE.md の照合が、行 Id の照合の本文から外す）</summary>
    public const string DeclarationFileName = "BranchAxisLedgerEntries.cs";

    private static readonly Regex IdPattern = new(
        "^[a-z0-9]+(?:-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex EnginePartPattern = new(
        "^[A-Za-z]+/[A-Z][A-Za-z0-9]*$",
        RegexOptions.CultureInvariant
    );

    /// <summary>根拠の形：相対パスと「見出し」</summary>
    private static readonly Regex HeadingBasisPattern = new(
        "^(?<path>[^「」\\s]+)「(?<heading>[^「」]+)」$",
        RegexOptions.CultureInvariant
    );

    /// <summary>根拠の形：宣言のメンバー名（型.メンバー）</summary>
    private static readonly Regex MemberBasisPattern = new(
        "^(?<type>[A-Za-z_][A-Za-z0-9_]*)\\.(?<member>[A-Za-z_][A-Za-z0-9_]*)$",
        RegexOptions.CultureInvariant
    );

    /// <summary>ファイルの名前が台帳の宣言のファイルか（台帳の宣言と、台帳より前の修正の隣の枝の候補の宣言）</summary>
    /// <param name="fileName">ファイルの名前（パスを含まない）</param>
    public static bool IsDeclarationFileName(string fileName) =>
        string.Equals(fileName, DeclarationFileName, StringComparison.Ordinal)
        || string.Equals(fileName, CandidateFileName, StringComparison.Ordinal);

    /// <summary>台帳より前の修正の隣の枝の候補の宣言のファイルの名前（台帳の宣言と同じく、行 Id の照合の本文から外す）</summary>
    public const string CandidateFileName = "BranchAxisLedgerCandidates.cs";

    private static readonly Regex CommitPattern = new(
        "^[0-9a-f]{7,40}$",
        RegexOptions.CultureInvariant
    );

    /// <summary>台帳より前の修正の隣の枝の候補の問題をすべて並べる</summary>
    /// <remarks>
    /// <para>
    /// 見るのは、Id の形と重複・コミットの形・領域の実在・隣の枝の文の具体さ（<see cref="FactorInventoryGuard.IsVagueReason"/>）・
    /// きっかけの指摘の空・同じ指摘が項目と候補の両方にあること（項目の指摘の文に候補の指摘の文字列が序数で現れる）。
    /// </para>
    /// </remarks>
    /// <param name="candidates">候補</param>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    public static IReadOnlyList<string> CandidateProblems(
        IReadOnlyList<BranchAxisCandidate> candidates,
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);

        var problems = new List<string>();
        var areaIds = areas.Select(area => area.Id).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var candidate in candidates)
        {
            if (!IdPattern.IsMatch(candidate.Id ?? ""))
            {
                problems.Add($"候補の Id の形でない {candidate.Id}");
            }
            else if (!seen.Add(candidate.Id!))
            {
                problems.Add($"候補 {candidate.Id} が重複している");
            }

            if (!CommitPattern.IsMatch(candidate.Commit ?? ""))
            {
                problems.Add($"候補 {candidate.Id} のコミットの形でない {candidate.Commit}");
            }

            if (!areaIds.Contains(candidate.Area ?? ""))
            {
                problems.Add($"候補 {candidate.Id} の領域 {candidate.Area} が無い");
            }

            if (
                string.IsNullOrWhiteSpace(candidate.Branch)
                || FactorInventoryGuard.IsVagueReason(candidate.Branch.Trim())
            )
            {
                problems.Add($"候補 {candidate.Id} の隣の枝の文が空か具体的でない");
            }

            if (string.IsNullOrWhiteSpace(candidate.Finding))
            {
                problems.Add($"候補 {candidate.Id} のきっかけの指摘が空");
                continue;
            }

            var finding = candidate.Finding.Trim();

            problems.AddRange(
                items
                    .Where(item =>
                        item.Finding?.Contains(finding, StringComparison.Ordinal) == true
                    )
                    .Select(item =>
                        $"候補 {candidate.Id} の指摘 {finding} が項目 {item.Id} にもある（項目にしたら候補を消す）"
                    )
            );
        }

        return problems;
    }

    /// <summary>台帳と標準の軸の一覧の構造の問題をすべて並べる</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    public static IReadOnlyList<string> Problems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);

        var problems = new List<string>();
        var areaById = new Dictionary<string, StandardAxisArea>(StringComparer.Ordinal);

        foreach (var area in areas)
        {
            if (area is null || !IdPattern.IsMatch(area.Id ?? ""))
            {
                problems.Add($"領域の Id の形でない {area?.Id}");
                continue;
            }

            if (!areaById.TryAdd(area.Id!, area))
            {
                problems.Add($"領域 {area.Id} が重複している");
            }

            if (area.Axes is null || area.Axes.Count == 0)
            {
                problems.Add($"領域 {area.Id} に軸が無い");
                continue;
            }

            foreach (
                var duplicate in area
                    .Axes.GroupBy(axis => axis.Id, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
            )
            {
                problems.Add($"領域 {area.Id} の軸 {duplicate.Key} が重複している");
            }

            problems.AddRange(
                area.Axes.Where(axis =>
                        !IdPattern.IsMatch(axis.Id ?? "")
                        || string.IsNullOrWhiteSpace(axis.Name)
                        || string.IsNullOrWhiteSpace(axis.Question)
                    )
                    .Select(axis =>
                        $"領域 {area.Id} の軸 {axis.Id} の Id・名前・問いが整っていない"
                    )
            );
            problems.AddRange(
                area.Axes.Where(axis =>
                        axis?.UncheckedIn is not null && string.IsNullOrWhiteSpace(axis.UncheckedIn)
                    )
                    .Select(axis =>
                        $"領域 {area.Id} の軸 {axis.Id} の未点検を答える区切り（UncheckedIn）が空"
                    )
            );

            foreach (var axis in area.Axes.Where(axis => axis is not null))
            {
                problems.AddRange(
                    LevelDefinitionProblems(axis)
                        .Select(problem => $"領域 {area.Id} の軸 {axis.Id}: {problem}")
                );
            }

            if (
                area.Targets is null
                || area.Targets.Count == 0
                || area.Targets.Any(string.IsNullOrWhiteSpace)
            )
            {
                problems.Add($"領域 {area.Id} に範囲の名前（方言・実装先・転送）が無い");
            }
            else
            {
                problems.AddRange(
                    area.Targets.GroupBy(target => target, StringComparer.Ordinal)
                        .Where(group => group.Count() > 1)
                        .Select(group => $"領域 {area.Id} の範囲の名前 {group.Key} が重複している")
                );
            }
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in items)
        {
            if (item is null)
            {
                problems.Add("null の項目がある");
                continue;
            }

            var name = $"項目 {item.Id}";

            if (!IdPattern.IsMatch(item.Id ?? ""))
            {
                problems.Add($"{name}: Id の形でない（小文字・数字・ハイフン）");
            }
            else if (!ids.Add(item.Id!))
            {
                problems.Add($"{name}: Id が重複している");
            }

            if (string.IsNullOrWhiteSpace(item.Finding))
            {
                problems.Add($"{name}: 指摘が空");
            }

            problems.AddRange(StatusProblems(item).Select(problem => $"{name}: {problem}"));

            if (!areaById.TryGetValue(item.Area ?? "", out var itemArea))
            {
                problems.Add($"{name}: 知らない領域 {item.Area}");
                continue;
            }

            problems.AddRange(
                AnswerProblems(item, itemArea).Select(problem => $"{name}: {problem}")
            );
            problems.AddRange(
                RangeProblems(item, itemArea).Select(problem => $"{name}: {problem}")
            );
        }

        return problems;
    }

    /// <summary>
    /// 軸の水準の Pending（軸の定義の照らす先が無い Pending と、項目の答えの入れない Pending・宣言の点検の Pending）を並べる（台帳のテストが毎回出力に書く）
    /// </summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    public static IReadOnlyList<AxisLevelPending> Pendings(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);

        var definitions = areas.SelectMany(area =>
            area.Axes.SelectMany(axis =>
                axis.Levels.Where(level => level.NotCreated?.Kind == LevelReasonKind.Pending)
                    .Select(level => new AxisLevelPending(
                        null,
                        area.Id,
                        axis.Id,
                        level.Id,
                        level.NotCreated!.Slice ?? "",
                        level.NotCreated.Reason
                    ))
            )
        );
        var answers = items
            .Where(item => item?.Answers is not null)
            .SelectMany(item =>
                item.Answers.Where(answer => answer is not null && answer.Crosses)
                    .SelectMany(answer =>
                        (answer.Excluded ?? [])
                            .Where(excluded => excluded?.Reason?.Kind == LevelReasonKind.Pending)
                            .Select(excluded => new AxisLevelPending(
                                item.Id,
                                item.Area,
                                answer.Axis,
                                excluded.Level,
                                excluded.Reason.Slice ?? "",
                                excluded.Reason.Reason
                            ))
                            .Concat(
                                (answer.Declarations ?? []).SelectMany(declaration =>
                                    (declaration?.Pendings ?? [])
                                        .Where(pending => pending?.Kind == LevelReasonKind.Pending)
                                        .Select(pending => new AxisLevelPending(
                                            item.Id,
                                            item.Area,
                                            answer.Axis,
                                            declaration!.Member,
                                            pending.Slice ?? "",
                                            pending.Reason
                                        ))
                                )
                            )
                    )
            );
        var areaById = areas
            .Where(area => area?.Id is not null)
            .GroupBy(area => area.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var ranges = items
            .Where(item =>
                item?.Status == BranchAxisStatus.AnswerOnly && areaById.ContainsKey(item.Area ?? "")
            )
            .SelectMany(item =>
                (item.RangeExclusions ?? [])
                    .Where(excluded => excluded?.Reason?.Kind == LevelReasonKind.Pending)
                    .Select(excluded => new AxisLevelPending(
                        item.Id,
                        item.Area,
                        RangeAxesName(areaById[item.Area]),
                        excluded.Target,
                        excluded.Reason.Slice ?? "",
                        excluded.Reason.Reason
                    ))
            );

        var unchecks = UncheckedAnswers(items, areas)
            .Select(pair => new AxisLevelPending(
                pair.Item.Id,
                pair.Item.Area,
                pair.Axis.Id,
                UncheckedLevel,
                pair.Axis.UncheckedIn!,
                $"既存の項目の新しい軸 {pair.Axis.Name} への答え（未点検）"
            ));

        return
        [
            .. definitions,
            .. answers,
            .. ranges,
            .. ScopeGapPendings(items, areas),
            .. unchecks,
        ];
    }

    /// <summary>未点検の Pending の水準の欄</summary>
    public const string UncheckedLevel = "未点検";

    /// <summary>
    /// 未点検を許す軸（<see cref="StandardAxis.UncheckedIn"/>）に答えていない（項目, 軸）を並べる（Pending の一覧と、減るだけの写しの未点検の行が
    /// 同じこの関数で決める）
    /// </summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    public static IEnumerable<(BranchAxisItem Item, StandardAxis Axis)> UncheckedAnswers(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);

        var areaById = areas
            .Where(area => area?.Id is not null)
            .GroupBy(area => area.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var item in items.Where(item => item?.Area is not null))
        {
            if (!areaById.TryGetValue(item.Area, out var area))
            {
                continue;
            }

            foreach (
                var axis in (area.Axes ?? []).Where(axis =>
                    !string.IsNullOrWhiteSpace(axis?.UncheckedIn)
                )
            )
            {
                var answered = (item.Answers ?? []).Any(answer =>
                    string.Equals(answer?.Axis, axis.Id, StringComparison.Ordinal)
                );

                if (!answered)
                {
                    yield return (item, axis);
                }
            }
        }
    }

    /// <summary>
    /// 根拠の範囲の覆わない箱の Pending（水準の欄は <c>範囲 {箱}</c>。関係ない答え・入れない水準・照らす範囲に入れない名前・軸の水準の作らない理由の範囲）
    /// </summary>
    private static IEnumerable<AxisLevelPending> ScopeGapPendings(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        static IEnumerable<AxisLevelPending> Gaps(
            string? item,
            string area,
            string axis,
            string where,
            EvidenceScope? scope
        ) =>
            (scope?.Gaps ?? [])
                .Where(gap => gap?.Box is not null)
                .Select(gap => new AxisLevelPending(
                    item,
                    area,
                    axis,
                    $"{where}範囲 {gap.Box}",
                    gap.Reason?.Slice ?? "",
                    gap.Reason?.Reason ?? ""
                ));

        foreach (var area in areas.Where(area => area is not null))
        {
            foreach (var axis in (area.Axes ?? []).Where(axis => axis is not null))
            {
                foreach (var level in (axis.Levels ?? []).Where(level => level is not null))
                {
                    foreach (
                        var gap in Gaps(
                            null,
                            area.Id,
                            axis.Id,
                            $"{level.Id} の",
                            level.NotCreated?.Scope
                        )
                    )
                    {
                        yield return gap;
                    }
                }
            }
        }

        foreach (var item in items.Where(item => item is not null))
        {
            foreach (var answer in (item.Answers ?? []).Where(answer => answer is not null))
            {
                foreach (var gap in Gaps(item.Id, item.Area, answer.Axis, "", answer.Scope))
                {
                    yield return gap;
                }

                foreach (
                    var excluded in (answer.Excluded ?? []).Where(excluded => excluded is not null)
                )
                {
                    foreach (
                        var gap in Gaps(
                            item.Id,
                            item.Area,
                            answer.Axis,
                            $"{excluded.Level} の",
                            excluded.Reason?.Scope
                        )
                    )
                    {
                        yield return gap;
                    }
                }
            }

            foreach (
                var excluded in (item.RangeExclusions ?? []).Where(excluded => excluded is not null)
            )
            {
                foreach (
                    var gap in Gaps(
                        item.Id,
                        item.Area,
                        "range",
                        $"{excluded.Target} の",
                        excluded.Reason?.Scope
                    )
                )
                {
                    yield return gap;
                }
            }
        }
    }

    /// <summary>
    /// 台帳が名指す作らない形の宣言の名前（<see cref="LevelReason.NotGeneratedId"/>）のうち、宣言に無いものを並べる（軸の水準の作らない理由・
    /// 項目の入れない水準・宣言の点検の Pending・照らす範囲に入れない名前の全部の理由を見る）
    /// </summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    /// <param name="knownIds">作らない形の宣言の名前（<c>生成器/Id</c>）の全部</param>
    public static IReadOnlyList<string> NotGeneratedIdProblems(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas,
        IReadOnlySet<string> knownIds
    )
    {
        ArgumentNullException.ThrowIfNull(knownIds);

        return
        [
            .. NamedReasons(items, areas)
                .Where(entry => entry.Reason.NotGeneratedId is { } id && !knownIds.Contains(id))
                .Select(entry =>
                    $"{entry.Where}: 作らない形の宣言 {entry.Reason.NotGeneratedId} が無い"
                ),
        ];
    }

    /// <summary>
    /// 台帳の全部の理由を、置き場所の名前と並べる（軸の水準の作らない理由・項目の入れない水準・宣言の点検の Pending・照らす範囲に入れない名前）
    /// </summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="areas">領域の標準の軸の一覧</param>
    /// <remarks>
    /// <para>
    /// 置き場所の名前は、軸の水準が <c>{領域}/{軸}/{水準}</c>、入れない水準が <c>{項目}/{軸}/{水準}</c>、宣言の点検が
    /// <c>{項目}/{軸}/{メンバー}</c>、照らす範囲が <c>{項目}/range/{名前}</c>。理由の無い置き場所は並べない。
    /// </para>
    /// <para>
    /// 作らない形の名指しの実在の照合（<see cref="NotGeneratedIdProblems"/>）と、行列の生成物の方針の一覧が同じ並べ方を通す。
    /// </para>
    /// </remarks>
    public static IReadOnlyList<(string Where, LevelReason Reason)> NamedReasons(
        IReadOnlyList<BranchAxisItem> items,
        IReadOnlyList<StandardAxisArea> areas
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(areas);
        var named = new List<(string Where, LevelReason? Reason)>();

        foreach (var area in areas.Where(area => area is not null))
        {
            foreach (var axis in (area.Axes ?? []).Where(axis => axis is not null))
            {
                named.AddRange(
                    (axis.Levels ?? [])
                        .Where(level => level is not null)
                        .Select(level =>
                            ($"{area.Id}/{axis.Id}/{level.Id}", (LevelReason?)level.NotCreated)
                        )
                );
            }
        }

        foreach (var item in items.Where(item => item is not null))
        {
            foreach (var answer in (item.Answers ?? []).Where(answer => answer is not null))
            {
                named.AddRange(
                    (answer.Excluded ?? [])
                        .Where(excluded => excluded is not null)
                        .Select(excluded =>
                            (
                                $"{item.Id}/{answer.Axis}/{excluded.Level}",
                                (LevelReason?)excluded.Reason
                            )
                        )
                );
                named.AddRange(
                    (answer.Declarations ?? [])
                        .Where(declaration => declaration is not null)
                        .SelectMany(declaration =>
                            (declaration.Pendings ?? []).Select(pending =>
                                (
                                    $"{item.Id}/{answer.Axis}/{declaration.Member}",
                                    (LevelReason?)pending
                                )
                            )
                        )
                );
            }

            named.AddRange(
                (item.RangeExclusions ?? [])
                    .Where(excluded => excluded is not null)
                    .Select(excluded =>
                        ($"{item.Id}/range/{excluded.Target}", (LevelReason?)excluded.Reason)
                    )
            );
        }

        return
        [
            .. named
                .Where(entry => entry.Reason is not null)
                .Select(entry => (entry.Where, entry.Reason!)),
        ];
    }

    /// <summary>領域の範囲の軸の Id を並べた名前（答えだけの項目の照らす範囲の Pending の軸の欄）</summary>
    private static string RangeAxesName(StandardAxisArea area) =>
        string.Join(
            "・",
            (area.Axes ?? []).Where(axis => axis?.LevelsFromTargets == true).Select(axis => axis.Id)
        )
            is { Length: > 0 } name
            ? name
            : "(範囲)";

    /// <summary>
    /// 項目の入れる水準と、その照らす先（軸の水準の照らす先と項目の側で足した照らす先）を並べる。照らす先の照合（範囲で作る・流すか）は
    /// 生成の表・行を知る呼び出し側が行う
    /// </summary>
    /// <param name="item">台帳の項目</param>
    /// <param name="area">項目の領域</param>
    public static IEnumerable<(
        AxisAnswer Answer,
        AxisLevel Level,
        IReadOnlyList<LevelTarget> Targets
    )> IncludedLevels(BranchAxisItem item, StandardAxisArea area)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(area);

        foreach (var answer in (item.Answers ?? []).Where(answer => answer?.Crosses == true))
        {
            var axis = area.Axes.FirstOrDefault(axis =>
                string.Equals(axis.Id, answer.Axis, StringComparison.Ordinal)
            );

            if (axis is null)
            {
                continue;
            }

            foreach (var included in answer.Included ?? [])
            {
                var level = LevelsOf(axis, area)
                    .FirstOrDefault(level =>
                        string.Equals(level.Id, included?.Level, StringComparison.Ordinal)
                    );

                if (level is null)
                {
                    continue;
                }

                yield return (
                    answer,
                    level,
                    [.. level.Targets ?? [], .. included!.ExtraTargets ?? []]
                );
            }
        }
    }

    /// <summary>軸の水準（範囲の軸は領域の範囲の名前を、照らす先を持たない水準として作る）</summary>
    /// <param name="axis">軸</param>
    /// <param name="area">軸の領域</param>
    public static IReadOnlyList<AxisLevel> LevelsOf(StandardAxis axis, StandardAxisArea area)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(area);

        return axis.LevelsFromTargets
            ? [.. (area.Targets ?? []).Select(target => new AxisLevel(target, target, []))]
            : axis.Levels ?? [];
    }

    private static IEnumerable<string> LevelDefinitionProblems(StandardAxis axis)
    {
        if (axis.LevelsFromTargets)
        {
            if (axis.Levels is { Count: > 0 })
            {
                yield return "範囲の軸が水準を書いている（水準は領域の範囲の名前から作る）";
            }

            yield break;
        }

        if (axis.Levels is null || axis.Levels.Count == 0)
        {
            yield return "水準が無い（交差させる答えは水準で書く）";
            yield break;
        }

        foreach (
            var duplicate in axis
                .Levels.Where(level => level is not null)
                .GroupBy(level => level.Id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
        )
        {
            yield return $"水準 {duplicate.Key} が重複している";
        }

        foreach (var level in axis.Levels)
        {
            if (level is null || !IdPattern.IsMatch(level.Id ?? ""))
            {
                yield return $"水準の Id の形でない {level?.Id}";
                continue;
            }

            if (string.IsNullOrWhiteSpace(level.Name))
            {
                yield return $"水準 {level.Id} の名前が空";
            }

            var targets = level.Targets ?? [];

            if (targets.Count == 0 && level.NotCreated is null)
            {
                yield return $"水準 {level.Id} に照らす先も作らない理由も無い";
            }

            if (targets.Count > 0 && level.NotCreated is not null)
            {
                yield return $"水準 {level.Id} が照らす先と作らない理由の両方を持つ（ちょうど一方にする）";
            }

            foreach (var problem in targets.SelectMany(TargetProblems))
            {
                yield return $"水準 {level.Id}: {problem}";
            }

            foreach (var problem in level.NotCreated?.Problems() ?? [])
            {
                yield return $"水準 {level.Id} の作らない理由: {problem}";
            }
        }
    }

    private static IEnumerable<string> TargetProblems(LevelTarget? target)
    {
        if (target is null || !Enum.IsDefined(target.Kind))
        {
            yield return "照らす先の種類が無い";
            yield break;
        }

        if (string.IsNullOrWhiteSpace(target.Source) || string.IsNullOrWhiteSpace(target.Name))
        {
            yield return $"照らす先 {target} の出どころか名前が空";
        }

        if (
            target.Kind is LevelTargetKind.Generated or LevelTargetKind.Fuzz
            && !EnginePartPattern.IsMatch(target.Source ?? "")
        )
        {
            yield return $"照らす先 {target} の出どころが台帳の部分の名前の形でない";
        }

        if ((target.Kind == LevelTargetKind.Generated) == string.IsNullOrWhiteSpace(target.Level))
        {
            yield return $"照らす先 {target} の水準は生成の表の照らす先だけが持つ";
        }
    }

    private static IEnumerable<string> RangeProblems(BranchAxisItem item, StandardAxisArea area)
    {
        if (area.Targets is null)
        {
            yield break;
        }

        var known = area.Targets.ToHashSet(StringComparer.Ordinal);

        if (item.Status == BranchAxisStatus.AnswerOnly)
        {
            if (
                item.Range is null
                || item.Range.Count == 0
                || item.Range.Any(string.IsNullOrWhiteSpace)
            )
            {
                yield return "答えだけの項目に照らす範囲（方言・実装先）が無い";
                yield break;
            }

            foreach (var target in item.Range.Where(target => !known.Contains(target)))
            {
                yield return $"照らす範囲の {target} は領域 {area.Id} の範囲の名前でない";
            }

            // 範囲の軸の入れない水準＝領域の範囲の名前 − 照らす範囲（名前ごとにちょうど 1 つの理由）
            var exclusions = item.RangeExclusions ?? [];
            var excludedNames = exclusions
                .Where(excluded => excluded is not null)
                .Select(excluded => excluded.Target ?? "")
                .ToList();

            foreach (
                var missing in area.Targets.Where(target =>
                    !item.Range.Contains(target, StringComparer.Ordinal)
                    && !excludedNames.Contains(target, StringComparer.Ordinal)
                )
            )
            {
                yield return $"照らす範囲に入れない {missing} の理由が無い（RangeExclusions に Accepted か Pending の理由を書く）";
            }

            foreach (
                var duplicate in excludedNames
                    .GroupBy(name => name, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
            )
            {
                yield return $"照らす範囲に入れない {duplicate.Key} に 2 回答えている";
            }

            foreach (var excluded in exclusions)
            {
                if (excluded is null || !known.Contains(excluded.Target ?? ""))
                {
                    yield return $"照らす範囲に入れない {excluded?.Target} は領域 {area.Id} の範囲の名前でない";
                    continue;
                }

                if (item.Range.Contains(excluded.Target, StringComparer.Ordinal))
                {
                    yield return $"照らす範囲の {excluded.Target} を入れないとも答えている";
                }

                if (excluded.Reason is null)
                {
                    yield return $"照らす範囲に入れない {excluded.Target} の理由が無い";
                }
                else
                {
                    foreach (var problem in excluded.Reason.Problems())
                    {
                        yield return $"照らす範囲に入れない {excluded.Target} の理由: {problem}";
                    }
                }

                if (!string.IsNullOrWhiteSpace(excluded.Basis) && !IsBasisForm(excluded.Basis))
                {
                    yield return $"照らす範囲に入れない {excluded.Target} の根拠 {excluded.Basis} が「相対パス「見出し」」か「型.メンバー」の形でない";
                }
            }
        }
        else
        {
            if (item.Range is { Count: > 0 })
            {
                yield return "照らす範囲を持てるのは答えだけの項目だけ（結び済みは指摘のセルの範囲で照らす）";
            }

            if (item.RangeExclusions is { Count: > 0 })
            {
                yield return "照らす範囲に入れない理由を持てるのは答えだけの項目だけ（結び済みは AbsentTargets に書く）";
            }
        }

        foreach (
            var target in (item.Binding?.CellTargets ?? []).Where(target =>
                !string.IsNullOrWhiteSpace(target) && !known.Contains(target)
            )
        )
        {
            yield return $"指摘のセルの範囲の {target} は領域 {area.Id} の範囲の名前でない";
        }
    }

    /// <summary>結び済みの項目の、水準が出ない方言・実装先の根拠が実在しない問題を並べる</summary>
    /// <param name="items">台帳の項目</param>
    /// <param name="basisExists">根拠（<see cref="AbsentTarget.Basis"/>）が実在するか</param>
    public static IReadOnlyList<string> BasisProblems(
        IReadOnlyList<BranchAxisItem> items,
        Func<string, bool> basisExists
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(basisExists);

        var bases = items
            .Where(item => item is not null)
            .SelectMany(item =>
                (item.Binding?.AbsentTargets ?? [])
                    .Where(absent => absent is not null)
                    .Select(absent => (item.Id, absent.Target, Basis: (string?)absent.Basis))
                    .Concat(
                        (item.RangeExclusions ?? [])
                            .Where(excluded => excluded is not null)
                            .Select(excluded => (item.Id, excluded.Target, excluded.Basis))
                    )
            );

        return
        [
            .. bases
                .Where(entry => IsBasisForm(entry.Basis) && !basisExists(entry.Basis!))
                .Select(entry =>
                    $"項目 {entry.Id}: {entry.Target} の根拠 {entry.Basis} が実在しない"
                ),
        ];
    }

    /// <summary>根拠が「相対パス「見出し」」か「型.メンバー」の形か</summary>
    /// <param name="basis">根拠</param>
    public static bool IsBasisForm(string? basis) =>
        basis is not null
        && (HeadingBasisPattern.IsMatch(basis) || MemberBasisPattern.IsMatch(basis));

    /// <summary>根拠を読む（相対パスと見出しか、型とメンバー。どちらでもなければ null の組）</summary>
    /// <param name="basis">根拠</param>
    public static (string? Path, string? Heading, string? Type, string? Member) ParseBasis(
        string basis
    )
    {
        ArgumentNullException.ThrowIfNull(basis);
        var heading = HeadingBasisPattern.Match(basis);

        if (heading.Success)
        {
            return (heading.Groups["path"].Value, heading.Groups["heading"].Value, null, null);
        }

        var member = MemberBasisPattern.Match(basis);

        return member.Success
            ? (null, null, member.Groups["type"].Value, member.Groups["member"].Value)
            : (null, null, null, null);
    }

    /// <summary>リポジトリの相対パスのファイルに、Markdown の見出しの行（# の後ろがちょうど見出し）があるか</summary>
    /// <param name="repositoryRoot">リポジトリの根</param>
    /// <param name="path">相対パス</param>
    /// <param name="heading">見出し</param>
    public static bool HeadingExists(string repositoryRoot, string path, string heading)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var full = Path.Combine(repositoryRoot, path);

        return File.Exists(full)
            && File.ReadLines(full)
                .Any(line =>
                    line.StartsWith('#')
                    && string.Equals(line.TrimStart('#').Trim(), heading, StringComparison.Ordinal)
                );
    }

    private static IEnumerable<string> StatusProblems(BranchAxisItem item)
    {
        if (!Enum.IsDefined(item.Status))
        {
            yield return $"知らない状態 {item.Status}";
            yield break;
        }

        if (item.Status == BranchAxisStatus.AnswerOnly)
        {
            if (item.Plan is not null || item.Binding is not null)
            {
                yield return "答えだけの項目が結び（予定の結びか結び済みの結び）を持つ（結ぶなら状態を予定か結び済みにする）";
            }

            if (!string.IsNullOrWhiteSpace(item.Judge))
            {
                yield return "答えだけの項目が判定役を持つ（判定役を持つなら結び済みにする）";
            }

            if (item.FixedIn is not null)
            {
                yield return "答えだけの項目が直す区切りを持つ（後で入れる水準は答えの Pending に区切りを書く）";
            }

            yield break;
        }

        if (item.Status == BranchAxisStatus.Planned)
        {
            if (item.Plan is null)
            {
                yield return "予定の項目に予定の結び（表・因子と水準・指摘のセル・証拠の文）が無い";
            }
            else if (
                new[] { item.Plan.Table, item.Plan.Levels, item.Plan.Cell, item.Plan.Evidence }.Any(
                    string.IsNullOrWhiteSpace
                )
            )
            {
                yield return "予定の結びに空の欄がある";
            }

            if (item.Binding is not null)
            {
                yield return "予定の項目が結び済みの結びを持つ（結んだら状態を結び済みにする）";
            }
        }
        else
        {
            if (item.Binding is null)
            {
                yield return $"{item.Status} の項目に結び済みの結び（表・水準・指摘のセル・証拠）が無い（予定の項目は結ぶまで結び済みにできない）";
            }
            else
            {
                foreach (var problem in BindingProblems(item.Binding))
                {
                    yield return problem;
                }
            }

            if (item.Plan is not null)
            {
                yield return "結び済みの項目が予定の結びを持つ（結んだら予定の結びを消す）";
            }
        }

        if (item.Status == BranchAxisStatus.BoundFixed)
        {
            if (string.IsNullOrWhiteSpace(item.Judge))
            {
                yield return "修正済みの項目に判定役が無い（判定役のある結び済みの項目だけを修正済みにできる）";
            }

            if (item.FixedIn is not null)
            {
                yield return "修正済みの項目が直す区切りを持つ";
            }
        }
        else if (string.IsNullOrWhiteSpace(item.FixedIn))
        {
            yield return "直す区切りが無い";
        }

        if (item.Status == BranchAxisStatus.Planned && string.IsNullOrWhiteSpace(item.Judge))
        {
            yield return "予定の項目に判定役の文が無い";
        }
    }

    private static IEnumerable<string> BindingProblems(BranchBinding binding)
    {
        if (!EnginePartPattern.IsMatch(binding.TablePart ?? ""))
        {
            yield return $"生成の表 {binding.TablePart} が台帳の部分の名前の形でない";
        }

        if (binding.Levels is null || binding.Levels.Count == 0)
        {
            yield return "入力の水準が無い";
        }
        else
        {
            foreach (
                var level in binding.Levels.Where(level =>
                    string.IsNullOrWhiteSpace(level?.Factor)
                    || string.IsNullOrWhiteSpace(level.Level)
                )
            )
            {
                yield return "入力の水準に空の因子か水準がある";
            }

            foreach (
                var duplicate in binding
                    .Levels.Where(level => level is not null)
                    .GroupBy(level => level.Factor, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1)
            )
            {
                yield return $"入力の因子 {duplicate.Key} が 2 回ある";
            }
        }

        if (string.IsNullOrWhiteSpace(binding.CellRow))
        {
            yield return "指摘のセルの行が空";
        }

        if (
            binding.CellTargets is null
            || binding.CellTargets.Count == 0
            || binding.CellTargets.Any(string.IsNullOrWhiteSpace)
        )
        {
            yield return "指摘のセルの範囲（方言・実装先）が無い";
        }

        if (string.IsNullOrWhiteSpace(binding.Evidence))
        {
            yield return "分岐に入った証拠の名前が空";
        }

        foreach (var absent in binding.AbsentTargets ?? [])
        {
            if (absent is null || string.IsNullOrWhiteSpace(absent.Target))
            {
                yield return "水準が出ない方言・実装先の名前が空";
                continue;
            }

            if (
                string.IsNullOrWhiteSpace(absent.Reason)
                || FactorInventoryGuard.IsVagueReason(absent.Reason.Trim())
            )
            {
                yield return $"水準が出ない {absent.Target} の理由が具体的でない（{absent.Reason}）";
            }

            if (!IsBasisForm(absent.Basis))
            {
                yield return $"水準が出ない {absent.Target} の根拠 {absent.Basis} が「相対パス「見出し」」か「型.メンバー」の形でない";
            }

            if (binding.CellTargets?.Contains(absent.Target, StringComparer.Ordinal) == true)
            {
                yield return $"指摘のセルの範囲の {absent.Target} を水準が出ないと書いている";
            }
        }
    }

    private static IEnumerable<string> AnswerProblems(BranchAxisItem item, StandardAxisArea area)
    {
        var answers = item.Answers ?? [];
        var axes = area.Axes.ToDictionary(axis => axis.Id, StringComparer.Ordinal);

        foreach (var answer in answers.Where(answer => answer is not null))
        {
            if (!axes.ContainsKey(answer.Axis ?? ""))
            {
                yield return $"領域 {area.Id} に無い軸 {answer.Axis} に答えている";
            }
        }

        foreach (
            var duplicate in answers
                .Where(answer => answer is not null)
                .GroupBy(answer => answer.Axis, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
        )
        {
            yield return $"軸 {duplicate.Key} に 2 回答えている";
        }

        foreach (var axis in area.Axes)
        {
            var answer = answers.FirstOrDefault(answer =>
                string.Equals(answer?.Axis, axis.Id, StringComparison.Ordinal)
            );

            if (answer is null)
            {
                // 未点検を許す軸の答えの無さは、減るだけの写しの未点検の行が許す（写しに無ければ写しの照合が赤にする）
                if (string.IsNullOrWhiteSpace(axis.UncheckedIn))
                {
                    yield return $"標準の軸 {axis.Id}（{axis.Name}）に答えていない（交差させるか、関係ない理由を書く）";
                }

                continue;
            }

            if (!answer.Crosses)
            {
                if (string.IsNullOrWhiteSpace(answer.Reason))
                {
                    yield return $"軸 {axis.Id} の関係ない理由が空";
                }
                else if (FactorInventoryGuard.IsVagueReason(answer.Reason.Trim()))
                {
                    yield return $"軸 {axis.Id} の関係ない理由が具体的でない（{answer.Reason}）";
                }

                if (
                    answer.Included is { Count: > 0 }
                    || answer.Excluded is { Count: > 0 }
                    || answer.With is { Count: > 0 }
                    || answer.Declarations is { Count: > 0 }
                )
                {
                    yield return $"軸 {axis.Id} に関係ないと答えたのに水準・交差の相手・点検を持つ";
                }

                continue;
            }

            foreach (var problem in CrossingProblems(axis, LevelsOf(axis, area), answer))
            {
                yield return $"軸 {axis.Id}: {problem}";
            }
        }
    }

    /// <summary>水準で答える軸の、入れる・入れない水準の問題（ちょうど一方・入れない理由の形・交差の相手の形）</summary>
    private static IEnumerable<string> LevelAnswerProblems(
        IReadOnlyList<AxisLevel> axisLevels,
        IReadOnlySet<string> levels,
        IReadOnlyList<string> included,
        IReadOnlyList<string> excluded,
        AxisAnswer answer
    )
    {
        // 入れる水準が 0 の交差は、入れない水準のどれかが Pending のとき（後の区切りで水準を作る）だけ許す
        if (
            included.Count == 0
            && !(answer.Excluded ?? []).Any(exclusion =>
                exclusion?.Reason?.Kind == LevelReasonKind.Pending
            )
        )
        {
            yield return "交差させると答えたのに入れる水準が無い（どれも入れないなら関係ない理由を書く。後の区切りで水準を作るなら、入れない水準を Pending にする）";
        }

        foreach (var unknown in included.Concat(excluded).Where(level => !levels.Contains(level)))
        {
            yield return $"軸に無い水準 {unknown} に答えている";
        }

        foreach (
            var duplicate in included
                .Concat(excluded)
                .GroupBy(level => level, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
        )
        {
            yield return included.Contains(duplicate.Key) && excluded.Contains(duplicate.Key)
                ? $"水準 {duplicate.Key} を入れるとも入れないとも答えている"
                : $"水準 {duplicate.Key} に 2 回答えている";
        }

        foreach (
            var missing in axisLevels.Where(level =>
                level?.Id is not null
                && !included.Contains(level.Id)
                && !excluded.Contains(level.Id)
            )
        )
        {
            yield return $"水準 {missing.Id}（{missing.Name}）を入れるとも入れないとも答えていない（入れるか、入れない理由を書く）";
        }

        foreach (var inclusion in answer.Included ?? [])
        {
            foreach (var problem in (inclusion?.ExtraTargets ?? []).SelectMany(TargetProblems))
            {
                yield return $"水準 {inclusion!.Level} の項目の側の照らす先: {problem}";
            }
        }

        foreach (var exclusion in answer.Excluded ?? [])
        {
            if (exclusion?.Reason is null)
            {
                yield return $"水準 {exclusion?.Level} の入れない理由が無い";
                continue;
            }

            foreach (var problem in exclusion.Reason.Problems())
            {
                yield return $"水準 {exclusion.Level} の入れない理由: {problem}";
            }
        }

        foreach (
            var pair in (answer.With ?? []).Where(pair =>
                string.IsNullOrWhiteSpace(pair?.Factor) || string.IsNullOrWhiteSpace(pair.Level)
            )
        )
        {
            yield return "交差の相手に空の因子か水準がある";
        }
    }

    /// <summary>
    /// 交差させる答えの問題：軸のどの水準も入れるか入れないかのちょうど一方・入れない理由の形・交差の相手の形・水準の選び方の点検
    /// </summary>
    private static IEnumerable<string> CrossingProblems(
        StandardAxis axis,
        IReadOnlyList<AxisLevel> axisLevels,
        AxisAnswer answer
    )
    {
        var levels = axisLevels
            .Where(level => level?.Id is not null)
            .Select(level => level.Id)
            .ToHashSet(StringComparer.Ordinal);
        var included = (answer.Included ?? []).Select(inclusion => inclusion?.Level ?? "").ToList();
        var excluded = (answer.Excluded ?? []).Select(exclusion => exclusion?.Level ?? "").ToList();

        if (!string.IsNullOrWhiteSpace(answer.Reason))
        {
            yield return "交差させる答えが自由文の理由を持つ（水準を入れるか入れないかで答える）";
        }

        if (axis.LevelsFromTargets)
        {
            if (included.Count > 0 || excluded.Count > 0 || answer.With is { Count: > 0 })
            {
                yield return "範囲の軸の水準を項目に書いている（結び済みは結びの水準が出る方言・実装先と AbsentTargets から、答えだけは Range と RangeExclusions から導く）";
            }
        }
        else
        {
            foreach (
                var problem in LevelAnswerProblems(axisLevels, levels, included, excluded, answer)
            )
            {
                yield return problem;
            }
        }

        var declarations = answer.Declarations ?? [];

        if (axis.RequiresDeclarationCheck && declarations.Count == 0)
        {
            yield return "交差させると答えたのに、水準の選び方の点検（読む方言の宣言ごとに真と偽の方言で答えが変わる水準）が無い";
        }

        if (!axis.RequiresDeclarationCheck && declarations.Count > 0)
        {
            yield return "水準の選び方の点検は方言の宣言の軸だけが持つ";
        }

        foreach (var declaration in declarations)
        {
            if (declaration is null || !MemberBasisPattern.IsMatch(declaration.Member ?? ""))
            {
                yield return $"水準の選び方の点検の宣言 {declaration?.Member} が「型.メンバー」の形でない";
                continue;
            }

            if (string.IsNullOrWhiteSpace(declaration.Levels))
            {
                yield return $"{declaration.Member} の点検に、真と偽の方言で答えが変わる水準が無い";
            }

            if (declaration.JudgeReads && declaration.Witness is null)
            {
                yield return $"{declaration.Member} を判定役が読むのに、実 DB の行か独立の写しの行を名指ししていない";
            }

            if (
                declaration.Witness is { } witness
                && (
                    string.IsNullOrWhiteSpace(witness.Table)
                    || string.IsNullOrWhiteSpace(witness.RowId)
                )
            )
            {
                yield return $"{declaration.Member} の点検の行の表か行 Id が空";
            }

            if (!declaration.JudgeReads && declaration.Witness is not null)
            {
                yield return $"{declaration.Member} を判定役が読まないのに行を名指ししている（読むなら JudgeReads を真にする）";
            }

            foreach (var pending in declaration.Pendings ?? [])
            {
                if (pending is null)
                {
                    yield return $"{declaration.Member} の点検の Pending が null";
                    continue;
                }

                if (pending.Kind != LevelReasonKind.Pending)
                {
                    yield return $"{declaration.Member} の点検の Pending が Pending でない（宣言が関係しない事実は点検の水準の文に書く）";
                }

                foreach (var problem in pending.Problems())
                {
                    yield return $"{declaration.Member} の点検の Pending: {problem}";
                }
            }
        }
    }
}
