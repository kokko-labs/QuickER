using System.Globalization;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件を使う場所</summary>
internal enum RewriteUse
{
    /// <summary><c>Where</c></summary>
    Where,

    /// <summary>条件を並びのキーにする（昇順）</summary>
    OrderByCondition,

    /// <summary>条件を並びのキーにして、降順の先頭の 1 行だけを読む</summary>
    OrderByConditionTop,

    /// <summary>書き換えた列の側を並びのキーにする</summary>
    OrderByKey,

    /// <summary>条件を射影の中に書く</summary>
    Project,

    /// <summary><c>ExecuteDelete</c> の条件（残った行の全部を比べる）</summary>
    Delete,

    /// <summary>書き換えた列の側の値を射影で読む</summary>
    ProjectKey,

    /// <summary>値の並びを 1 本のパラメータで送る構成の <c>Where</c>（EF Core 版の一覧の規則だけ）</summary>
    WhereOneParameter,
}

/// <summary>流す組 1 つ（規則か C# のソースの行 × 列 × 演算子 × 値 × 使う場所 × カルチャ）</summary>
/// <param name="Rule">規則（C# のソースの行なら null）</param>
/// <param name="Source">C# のソースの行（規則の組なら null）</param>
/// <param name="Site">書き換える前の条件（C# のソースの行なら null）</param>
/// <param name="ValueIndex">列の値の並びの番号</param>
/// <param name="Use">使う場所</param>
/// <param name="Culture">書式のカルチャ（変えないなら null）</param>
internal sealed record RewriteCell(
    RewriteRule? Rule,
    RewriteSourceRow? Source,
    RewriteSite? Site,
    int ValueIndex,
    RewriteUse Use,
    string? Culture
)
{
    /// <summary>組の名前</summary>
    public string Id { get; } =
        Source is not null
            ? $"{Source.Id}/{Use}"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{Rule!.Id}/{Site!.Column.Name}/{Site.Operation}/v{ValueIndex}/{Use}{(Culture is null ? "" : "/" + Culture)}"
            );

    /// <summary>Theory の行の名前（規則の名前。C# のソースの行は 1 行にまとめる）</summary>
    public string Row => Rule?.Id ?? ConditionRewriteCells.SourceRow;

    /// <summary>列の名前（C# のソースの行なら空）</summary>
    public string Column => Site?.Column.Name ?? "";

    /// <summary>流す実装先（実装先に依らない照合では null）</summary>
    public RuntimeTarget? Target { get; init; }

    /// <summary>条件で行を絞る場所か</summary>
    public bool Filters =>
        Use is RewriteUse.Where or RewriteUse.Delete or RewriteUse.WhereOneParameter;

    /// <summary>条件でなく、書き換えた列の側の値だけを読む場所か（列ごとに 1 組）</summary>
    public bool ReadsKey => Use is RewriteUse.OrderByKey or RewriteUse.ProjectKey;

    /// <summary>条件を並びのキーにする場所か</summary>
    public bool Orders => Use is RewriteUse.OrderByCondition or RewriteUse.OrderByConditionTop;

    /// <summary>いまの OS で実装先へ流す組か</summary>
    /// <param name="target">実装先</param>
    public bool RunsOn(RuntimeTarget target) => RunsOn(target, OperatingSystem.IsWindows());

    /// <summary>
    /// 実装先へ流す組か（EF Core だけが読む書き方と構成は、EF Core 版だけへ流す。方言の表に無い列の組と、その OS でテストのプロセスを落とす組は流さない）
    /// </summary>
    /// <param name="target">実装先</param>
    /// <param name="isWindows">Windows で流すか</param>
    public bool RunsOn(RuntimeTarget target, bool isWindows) =>
        (isWindows || !ConditionRewriteDeclarations.CrashesOutsideWindows(target, this))
        && !(
            Site is { } site
            && (
                ConditionRewriteDeclarations.CannotRead(target, site.Column)
                || ConditionRewriteEfCore.IsMissing(
                    ConditionRewriteDeclarations.DialectOf(target),
                    site.Column
                )
            )
        )
        && (
            ConditionRewriteDeclarations.EfCoreTargets.Contains(target)
            || (
                Use != RewriteUse.WhereOneParameter
                && Rule is not { OnlyEfCore: true }
                && Source is not { OnlyEfCore: true }
            )
        );
}

/// <summary>条件の言い換えの総当たりの組</summary>
internal static class ConditionRewriteCells
{
    /// <summary>C# のソースの行をまとめる Theory の行の名前</summary>
    public const string SourceRow = "source";

    private static readonly string[] Cultures = ["tr-TR", "en-US"];

    private static readonly Lazy<ILookup<string, RewriteCell>> RegularCells = new(() =>
        BuildRegular().ToLookup(cell => cell.Row, StringComparer.Ordinal)
    );

    /// <summary>使う場所の側を夜間が受け持つ実装先の、普段に残す代表の組の名前</summary>
    private static readonly Lazy<
        IReadOnlyDictionary<RuntimeTarget, IReadOnlySet<string>>
    > Representatives = new(() =>
        ConditionRewriteDeclarations.NightlyOwnsUses.Keys.ToDictionary(
            target => target,
            BuildRepresentatives
        )
    );

    /// <summary>Theory の行の名前</summary>
    public static IReadOnlyList<string> Rows { get; } =
    [.. ConditionRewriteRules.All.Select(rule => rule.Id), SourceRow];

    /// <summary>Theory の行（実装先へ流す組を持つものだけ）</summary>
    /// <param name="target">実装先</param>
    public static TheoryData<string> RowData(RuntimeTarget target) =>
        [.. Rows.Where(row => Regular(row, target).Count > 0)];

    /// <summary>夜間に流す行の決め方（種＝行の番号）。普段は 1 つだけ、夜間は全部を流す</summary>
    public static SeedSettings NightlySeeds { get; } =
        new("QUICKER_CONDITION_REWRITE_NIGHTLY_ROWS", 1, Rows.Count, firstSeed: 0);

    /// <summary>夜間の Theory の行（いまのプロファイルで流すもののうち、実装先へ流す組を持つもの）</summary>
    /// <param name="target">実装先</param>
    public static TheoryData<string> NightlyRowData(RuntimeTarget target) =>
        [
            .. SeedSource
                .Resolve(NightlySeeds)
                .Seeds.Where(seed => seed < Rows.Count)
                .Select(seed => Rows[seed])
                .Where(row => Nightly(row, target).Count > 0),
        ];

    /// <summary>普段の組</summary>
    /// <param name="row">Theory の行の名前</param>
    public static IReadOnlyList<RewriteCell> Regular(string row) => [.. RegularCells.Value[row]];

    /// <summary>
    /// 実装先へ流す普段の組（使う場所の側を夜間が受け持つ実装先は、<c>Where</c> の組と、使う場所ごとの代表の組と、Windows でだけ流す組だけ）
    /// </summary>
    /// <param name="row">Theory の行の名前</param>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<RewriteCell> Regular(string row, RuntimeTarget target) =>
        On(Regular(row).Where(cell => !IsDeferred(cell, target)), target);

    /// <summary>実装先へ流す夜間の組（普段の組のうち夜間へ回したものと、残りの全部）</summary>
    /// <param name="row">Theory の行の名前</param>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<RewriteCell> Nightly(string row, RuntimeTarget target) =>
        On(Regular(row).Where(cell => IsDeferred(cell, target)).Concat(Nightly(row)), target);

    /// <summary>実装先の普段の組のうち、夜間へ回す組か</summary>
    /// <remarks>
    /// Windows でだけ流す組は回さない。夜間のジョブは Linux だけなので、回すと自動ではどこでも流れなくなる。普段は CI の Windows のジョブが流す。
    /// </remarks>
    /// <param name="cell">組</param>
    /// <param name="target">実装先</param>
    public static bool IsDeferred(RewriteCell cell, RuntimeTarget target) =>
        cell.Use != RewriteUse.Where
        && !ConditionRewriteDeclarations.CrashesOutsideWindows(target, cell)
        && Representatives.Value.TryGetValue(target, out var representatives)
        && !representatives.Contains(cell.Id);

    /// <summary>使う場所 × 規則の族ごとに 1 組ずつ選んだ代表</summary>
    /// <remarks>
    /// C# と同じ答えになるはずの組から選ぶ（違う答えの組を代表にすると、その使う場所が正しく答えることを普段に見なくなる）。
    /// 実装先が使う場所ごと断るなら、断る組を代表にする。
    /// </remarks>
    private static IReadOnlySet<string> BuildRepresentatives(RuntimeTarget target)
    {
        var declarations = ConditionRewriteDeclarations
            .All.Where(declaration => declaration.Targets.Contains(target))
            .ToList();

        return On(AllRegular().Where(cell => cell.Use != RewriteUse.Where), target)
            .GroupBy(cell => (cell.Use, cell.Rule?.Family ?? SourceRow))
            .Select(
                (group, index) =>
                {
                    var answers = group
                        .Where(cell => !declarations.Any(declaration => declaration.Applies(cell)))
                        .ToList();
                    var candidates = answers.Count > 0 ? answers : [.. group];

                    // 組ごとに選ぶ位置をずらし、同じ列だけが代表になるのを避ける
                    return candidates[index * 7 % candidates.Count].Id;
                }
            )
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IReadOnlyList<RewriteCell> On(
        IEnumerable<RewriteCell> cells,
        RuntimeTarget target
    ) =>
        [.. cells.Where(cell => cell.RunsOn(target)).Select(cell => cell with { Target = target })];

    /// <summary>普段の組の全部</summary>
    public static IEnumerable<RewriteCell> AllRegular() => Rows.SelectMany(Regular);

    /// <summary>夜間の組（使う場所 × 列 × 演算子 × 値の全部のうち、普段に流さない組）</summary>
    /// <param name="row">Theory の行の名前</param>
    public static IReadOnlyList<RewriteCell> Nightly(string row)
    {
        var regular = Regular(row).Select(cell => cell.Id).ToHashSet(StringComparer.Ordinal);

        return [.. Everything(row).Where(cell => !regular.Contains(cell.Id))];
    }

    /// <summary>行が持ちうる組の全部</summary>
    /// <param name="row">Theory の行の名前</param>
    private static IEnumerable<RewriteCell> Everything(string row)
    {
        if (row == SourceRow)
        {
            return from source in ConditionRewriteSourceRows.All
                from use in Enum.GetValues<RewriteUse>()
                where
                    use
                        is not (
                            RewriteUse.OrderByKey
                            or RewriteUse.ProjectKey
                            or RewriteUse.WhereOneParameter
                        )
                select new RewriteCell(null, source, null, 0, use, null);
        }

        var rule = ConditionRewriteRules.Get(row);

        return from column in ConditionRewriteTable.Columns
            where rule.Inapplicable(column) is null
            from use in Enum.GetValues<RewriteUse>()
            where Uses(rule, column, use)
            from operation in rule.Operations(column)
            from valueIndex in Enumerable.Range(0, column.Values.Count)
            from culture in rule.ReadsCulture ? [null, .. Cultures] : new string?[] { null }
            // 並びのキーと射影の値の組は条件を持たないので、列ごとに 1 つだけ
            where
                use is not (RewriteUse.OrderByKey or RewriteUse.ProjectKey)
                || (operation == rule.Operations(column)[0] && valueIndex == 0 && culture is null)
            select new RewriteCell(
                rule,
                null,
                new RewriteSite(column, operation, column.Values[valueIndex]),
                valueIndex,
                use,
                culture
            );
    }

    /// <summary>普段の <c>Where</c> の組のどれも、0 行か全行に当たる規則 × 列（C# のソースの行は行 × 組）</summary>
    /// <remarks>NULL を許さない bool の列は、2 つの値の一覧がどの行にも当たる（一部の行だけに当たる組は <c>Flag</c> の列が持つ）。ASCII の外の文字を Unicode でない列と比べる行は、置き換わった文字の行に当たらないことを見るので 0 行が正しい。</remarks>
    public static IReadOnlyList<(string Row, string Column)> Unseparated { get; } =
    [
        ("list-array", nameof(RewriteEntity.FlagReq)),
        ("list-list", nameof(RewriteEntity.FlagReq)),
        ("list-hash-set", nameof(RewriteEntity.FlagReq)),
        ("list-immutable-array", nameof(RewriteEntity.FlagReq)),
        ("list-read-only-interface", nameof(RewriteEntity.FlagReq)),
        ("list-expression-pair", nameof(RewriteEntity.FlagReq)),
        ("list-expression-sequence", nameof(RewriteEntity.FlagReq)),
        ("list-objects", nameof(RewriteEntity.FlagReq)),
        ("list-ef-constant", nameof(RewriteEntity.FlagReq)),
        ("list-ef-parameter", nameof(RewriteEntity.FlagReq)),
        ("list-any", nameof(RewriteEntity.FlagReq)),
        ("list-all", nameof(RewriteEntity.FlagReq)),
        (SourceRow, "source-non-ascii-value/Where"),
    ];

    private static bool Uses(RewriteRule rule, RewriteColumn column, RewriteUse use) =>
        use switch
        {
            RewriteUse.OrderByKey => rule.Key is not null && !column.IsBinary,
            RewriteUse.ProjectKey => rule.Projected is not null && !column.IsBinary,
            RewriteUse.WhereOneParameter => rule.Family == ConditionRewriteRules.List,
            _ => true,
        };

    /// <summary>規則と列のどの組でも、普段に流す組か</summary>
    private static bool IsAlwaysRegular(RewriteCell cell) =>
        cell.Use == RewriteUse.Where
        || cell.ReadsKey
        || cell is { Use: RewriteUse.WhereOneParameter, ValueIndex: 0 }
        || cell is { Use: RewriteUse.WhereOneParameter, Rule.Id: "list-with-null" };

    /// <summary>
    /// 普段の組：<c>Where</c>・並びのキー・射影の値は全部、並びを 1 本のパラメータで送る構成は先頭の値（NULL 入りの並びは全部の値）の全部、ほかの使う場所は「規則 × 使う場所」と「列 × 使う場所」のどちらかを初めて出す組だけ（先頭の値と演算子）
    /// </summary>
    private static IEnumerable<RewriteCell> BuildRegular()
    {
        var seen = new HashSet<(string, RewriteUse)>();
        var ruleIndex = 0;

        foreach (var row in Rows)
        {
            var cells = Everything(row).ToList();

            foreach (var cell in cells.Where(IsAlwaysRegular))
            {
                yield return cell;
            }

            // 規則ごとに始まりの列をずらし、どの規則も同じ列だけで流れるのを避ける
            var others = cells
                .Where(cell => cell.ValueIndex == 0 && !IsAlwaysRegular(cell))
                .ToList();
            var start = others.Count == 0 ? 0 : ruleIndex * 7 % others.Count;
            ruleIndex++;

            foreach (var cell in others.Skip(start).Concat(others.Take(start)))
            {
                if (cell.Rule is null)
                {
                    yield return cell;
                    continue;
                }

                var isNew = seen.Add(($"rule:{cell.Row}", cell.Use));
                isNew |= seen.Add(($"column:{cell.Column}", cell.Use));

                if (isNew)
                {
                    yield return cell;
                }
            }
        }
    }
}
