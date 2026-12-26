using System.Globalization;
using System.Linq.Expressions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EF Core 版が C# と違う組の宣言（断る形・docs が割り切りと書いた違う答え・直す区切りのある既知の失敗）</summary>
/// <remarks>
/// 違う答えは、プロバイダの SQL の振る舞いを C# へ写した判定を同じシードへ当てて決める。値の束縛の生成の表が同じ形を既に載せているものは、
/// その指摘の名前と区切りを使う。
/// </remarks>
internal static class ConditionRewriteEfCoreDeclarations
{
    private const string ModelSlice = "区切り D（EF Core のモデル）";

    private const string Docs = "docs/code-generation-queries.md";

    private const string DateParts = $"{Docs}「Letter case, whitespace, and date parts」";

    private const string BadFormat = "was not in a correct format";

    private static readonly RuntimeTarget[] Sqlite = [RuntimeTarget.EfCoreSqlite];

    /// <summary>整数の列を decimal へ広げて等値で比べる規則</summary>
    private static readonly IReadOnlySet<string> DecimalEqualities = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "column-to-decimal",
        "column-to-decimal-value",
        "column-to-nullable-decimal",
        "list-wider-elements",
        "list-wider-nullable-elements",
    };

    /// <summary>decimal の要素を引数にしたラムダで比べる規則</summary>
    private static readonly IReadOnlySet<string> DecimalLambdas = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "list-any-wider",
        "list-all-wider",
    };

    /// <summary>EF Core が SQL へ訳さない比べ方の規則と、断ってよい根拠（どのプロバイダも同じ）</summary>
    private static readonly IReadOnlyDictionary<string, string> Untranslatable = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["compare-default-comparer"] =
            "EF Core は比較器の Equals を SQL へ訳さず、could not be translated で断る（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」。== で書けば通る）",
        ["compare-string-lowered"] =
            "EF Core は string.CompareOrdinal を SQL へ訳さず、could not be translated で断る（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」）",
        ["list-user-static-contains"] = UserContains,
        ["list-user-type-contains"] = UserContains,
    };

    private const string UserContains =
        "利用者の型の Contains は EF Core が訳せずに断る（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」）";

    /// <summary>宣言</summary>
    public static IReadOnlyList<RewriteDeclaration> All { get; } =
    [
        // ---- 断る形 ----
        .. Untranslatable.Select(pair =>
            Refuses(
                ConditionRewriteDeclarations.EfCoreTargets,
                pair.Key,
                pair.Value,
                cell =>
                    !IsClientProjection(cell)
                    && (cell.Rule?.Id == pair.Key || cell.Source?.Rule == pair.Key),
                nameof(InvalidOperationException),
                "could not be translated"
            )
        ),
        Refuses(
            ConditionRewriteDeclarations.EfCoreTargets,
            "efcore-list-from-navigation-query",
            "EF Core は条件の中の問い合わせを自分で訳し、行の外の一覧のナビゲーションを読む問い合わせを could not be translated で断る（docs/code-generation-backends.md「EF Core mode (GenerateEfCoreRepositories)」。一覧を先に変数へ入れれば通る）",
            cell => cell.Source?.Id == "source-list-from-navigation-query",
            nameof(InvalidOperationException),
            "could not be translated"
        ),
        Refuses(
            Sqlite,
            "efcore-sqlite-ordering-comparison",
            $"EF Core の SQLite プロバイダは TimeSpan・DateTimeOffset・ulong の列の大小の比較を断る（{DateParts}）",
            cell =>
                !cell.ReadsKey
                && !IsClientProjection(cell)
                && IsOrdering(cell)
                && ComparesAsText(cell)
                && !Untranslatable.ContainsKey(cell.Rule!.Id)
                && cell.Rule.Id != "compare-compare-to"
                && !WidensUlong(cell),
            nameof(InvalidOperationException),
            "could not be translated"
        ),
        Refuses(
            Sqlite,
            "efcore-sqlite-ordering-key",
            $"EF Core の SQLite プロバイダは TimeSpan・DateTimeOffset と ulong の列を並びのキーにすると断る（{DateParts}）",
            cell =>
                cell is { Use: RewriteUse.OrderByKey, Rule.Id: "column-value" }
                && ComparesAsText(cell),
            nameof(NotSupportedException),
            "in ORDER BY clauses"
        ),
        // ---- docs が割り切りと書いた違う答え ----
        ConditionRewriteDeclarations.Wrong(
            "integer-to-float",
            null,
            $"SQLite には単精度の型が無いので、整数の列を float と比べる式は列を丸めない（{DateParts}の SQLite の単精度の割り切り）",
            Sqlite,
            cell =>
                !cell.ReadsKey
                && cell.Rule?.Id.StartsWith("column-to-float", StringComparison.Ordinal) == true
                && cell.Site!.Column.Underlying == typeof(int),
            ConditionRewriteKnownFailures.ComparesUnconverted
        ),
        // ---- 既知の失敗 ----
        NeverEqual(
            "7FB4",
            ModelSlice,
            cell =>
                cell.Filters && ComparesIntegerWithDecimal(cell) && !IsUlong(cell) && !IsChar(cell)
        ),
        NeverEqual(
            "7FB15",
            ModelSlice,
            cell =>
                !cell.Filters && ComparesIntegerWithDecimal(cell) && !IsUlong(cell) && !IsChar(cell)
        ),
        NeverEqual(
            "7FB11",
            ModelSlice,
            cell => cell.Rule is { } rule && DecimalLambdas.Contains(rule.Id)
        ),
        // COALESCE は列の型の対応を失い、数で読んだ列と文字列で送った値の比較になる
        NeverEqual(
            "番号なし（NULL を持てる decimal の列の ?? が、SQLite でどの値とも等しくならない）",
            ModelSlice,
            cell =>
                !cell.ReadsKey
                && cell.Rule?.Id == "column-coalesce"
                && cell.Site!.Column.Underlying == typeof(decimal)
                && cell.Site.IsEquality
        ),
        NeverEqual("7FB14", ModelSlice, cell => IsUlong(cell) && ComparesIntegerWithDecimal(cell)),
        ConditionRewriteDeclarations.Wrong(
            "7FB14",
            ModelSlice,
            null,
            Sqlite,
            cell => !cell.ReadsKey && WidensUlong(cell) && !ComparesIntegerWithDecimal(cell),
            ComparesSignedBits
        ),
        Answers(
            "7FB14",
            cell => cell.Use == RewriteUse.ProjectKey && WidensUlong(cell),
            cell => RewriteCondition.Of(cell).ProjectedValues(ReadsSignedBits)
        ),
        Answers(
            "7FB14",
            cell =>
                cell.Use == RewriteUse.OrderByKey
                && cell.Rule!.Id != "column-value"
                && IsUlong(cell),
            cell => RewriteCondition.Of(cell).KeysBy(ConditionRewriteKnownFailures.SignedBits)
        ),
        ConditionRewriteDeclarations.Wrong(
            TranslatorParityBindingKnownFailures.EfCoreComparerSetFinding,
            TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice,
            null,
            ConditionRewriteDeclarations.EfCoreTargets,
            cell => cell.Rule?.Id == "list-comparer",
            (cell, _, row) =>
                Signed(
                    cell,
                    ListMatches(
                        cell,
                        ConditionRewriteContainerDeclarations.FoldsCase(cell.Target)
                            ? ConditionRewriteContainerDeclarations.Folded(
                                cell,
                                cell.Target == RuntimeTarget.EfCoreSqlServer
                                && cell.Site!.Column.IsBinary
                                    ? ConditionRewriteContainerDeclarations.IgnoresTrailingZeros(
                                        cell,
                                        row
                                    )
                                    : row
                            )
                            : ConditionRewriteContainerDeclarations.AsMoney(cell, row),
                        cell.Site!.Value
                    )
                )
        ),
        ConditionRewriteDeclarations.Wrong(
            TranslatorParityBindingKnownFailures.SqliteUlongJsonCollectionFinding,
            TranslatorParityBindingKnownFailures.EfCoreLedgerReleaseSlice,
            null,
            Sqlite,
            cell => IsUlong(cell) && SendsOneParameter(cell),
            ListContains
        ),
        // JSON の TimeSpan は 9:00:00 の形で、列に保存した 09:00:00.0000000 の形と文字列で比べられる
        ConditionRewriteDeclarations.Wrong(
            "番号なし（TimeSpan の一覧を 1 本のパラメータで送ると、SQLite で当たるはずの行が抜ける）",
            ModelSlice,
            null,
            Sqlite,
            cell => cell.Site?.Column.Underlying == typeof(TimeSpan) && SendsOneParameter(cell),
            ListContains
        ),
        // ---- 7TA5 の EF Core の側：文字列で保存した char を、数の文字列として読む ----
        NeverEqual(
            "7TA5（EF Core 版）",
            ModelSlice,
            cell => IsChar(cell) && ComparesIntegerWithDecimal(cell)
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            Sqlite,
            cell => !cell.ReadsKey && ReadsCharAsFloating(cell),
            (_, condition, row) => condition(ReadsCharAsZero(row))
        ),
        Answers(
            "7TA5（EF Core 版）",
            cell => cell.Use == RewriteUse.OrderByKey && ReadsCharAsFloating(cell),
            cell => RewriteCondition.Of(cell).KeysBy(_ => 0)
        ),
        Answers(
            "7TA5（EF Core 版）",
            cell => cell.Use == RewriteUse.ProjectKey && ReadsCharAsFloating(cell),
            cell =>
                RewriteCondition
                    .Of(cell)
                    .ProjectedValues((row, value) => value(ReadsCharAsZero(row)))
        ),
        // decimal として読むところは、文字を数へ変換できずに例外になる（並びのキーと射影は読み戻しの側で落ちる）
        Fails(
            "7TA5（EF Core 版）",
            cell =>
                IsChar(cell)
                && !IsClientRead(cell)
                && (
                    cell.Rule!.Id
                        is "column-scaled"
                            or "column-divided"
                            or "column-divided-constant"
                            or "list-scaled"
                            or "list-ef-parameter-scaled"
                    || (
                        cell.Rule.Id
                            is "column-to-decimal"
                                or "column-to-decimal-value"
                                or "column-to-nullable-decimal"
                        && IsOrdering(cell)
                    )
                ),
            "SqliteException"
        ),
        Fails("7TA5（EF Core 版）", IsClientRead, nameof(FormatException)),
    ];

    /// <summary>比べ方の全部を、EF Core が読んだ行から C# で計算する射影か（バイナリの列では参照の比較になる）</summary>
    /// <remarks>文字列を小文字にして比べる形は、小文字にするところまで SQL が行うので、C# の答え（カルチャで変わる）にはならない。</remarks>
    /// <param name="cell">組</param>
    public static bool ProjectsOnClient(RewriteCell cell) =>
        IsClientProjection(cell) && cell.Rule?.Id == "compare-default-comparer";

    /// <summary>EF Core が SQL へ訳せない式を、読んだ行から C# で計算する最後の射影か</summary>
    private static bool IsClientProjection(RewriteCell cell) => cell.Use == RewriteUse.Project;

    private static bool IsOrdering(RewriteCell cell) => cell.Site is { IsEquality: false };

    private static bool IsUlong(RewriteCell cell) => cell.Site?.Column.Underlying == typeof(ulong);

    private static bool IsChar(RewriteCell cell) => cell.Site?.Column.Underlying == typeof(char);

    /// <summary>素の列を並びのキーにした問い合わせを、プロバイダが断る列か（並びの基準は C# の順で組む）</summary>
    /// <param name="target">実装先</param>
    /// <param name="column">列</param>
    public static bool RefusesPlainOrder(RuntimeTarget target, RewriteColumn column) =>
        target == RuntimeTarget.EfCoreSqlite && IsUnordered(column);

    /// <summary>SQLite が値の大小を持たず、プロバイダが大小の比較と並びを断る型の列か</summary>
    private static bool IsUnordered(RewriteColumn column) =>
        column.Underlying == typeof(ulong)
        || column.Underlying == typeof(TimeSpan)
        || column.Underlying == typeof(DateTimeOffset);

    private static bool ComparesAsText(RewriteCell cell) =>
        cell.Site is { } site && IsUnordered(site.Column);

    /// <summary>整数か char の列を decimal の値と等値で比べる組か</summary>
    private static bool ComparesIntegerWithDecimal(RewriteCell cell) =>
        cell.Source is { } source
            ? source.Rule is "column-to-nullable-decimal" or "list-wider-nullable-elements"
            : !cell.ReadsKey
                && DecimalEqualities.Contains(cell.Rule!.Id)
                && cell.Site!.IsEquality
                // Query() の条件の素の変換は、製品が整数の比較へ書き換える（uint までの整数の列）
                && !(
                    cell.Filters
                    && cell.Rule.Id is "column-to-decimal" or "list-wider-elements"
                    && !IsUlong(cell)
                    && !IsChar(cell)
                );

    /// <summary>ulong の列を、符号つきの同じビットのまま数へ広げる組か（一覧のラムダは <see cref="DecimalLambdas"/> が持つ）</summary>
    private static bool WidensUlong(RewriteCell cell) =>
        IsUlong(cell)
        && cell.Rule is { } rule
        && (
            rule.Id.StartsWith("column-to-float", StringComparison.Ordinal)
            || rule.Id.StartsWith("column-to-double", StringComparison.Ordinal)
            || rule.Id
                is "column-to-decimal"
                    or "column-to-decimal-value"
                    or "column-to-nullable-decimal"
                    or "column-scaled"
                    or "column-divided"
                    or "column-divided-constant"
                    or "compare-compare-to"
                    or "list-scaled"
                    or "list-ef-parameter-scaled"
        );

    private static bool ReadsCharAsFloating(RewriteCell cell) =>
        IsChar(cell)
        && (
            cell.Rule!.Id.StartsWith("column-to-float", StringComparison.Ordinal)
            || cell.Rule.Id.StartsWith("column-to-double", StringComparison.Ordinal)
        );

    /// <summary>decimal へ変換しただけの char の列を、読み戻す側が decimal として読む組か</summary>
    private static bool IsClientRead(RewriteCell cell) =>
        IsChar(cell) && cell.ReadsKey && cell.Rule!.Id == "column-to-decimal";

    /// <summary>値の並びを 1 本の JSON のパラメータで送る組か</summary>
    private static bool SendsOneParameter(RewriteCell cell) =>
        cell.Rule?.Id == "list-ef-parameter"
        || (
            cell.Use == RewriteUse.WhereOneParameter
            // 値の並びを SQL の定数にする形と、送る並びが空の形は、要素を JSON で比べない
            && cell.Rule!.Id is not ("list-ef-constant" or "list-comparer" or "list-empty")
            && !Untranslatable.ContainsKey(cell.Rule.Id)
            && !DecimalEqualities.Contains(cell.Rule.Id)
            && !DecimalLambdas.Contains(cell.Rule.Id)
            && cell.Rule.Id is not ("list-scaled" or "list-ef-parameter-scaled")
        );

    /// <summary>一覧の要素との照合</summary>
    private static bool ListContains(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    ) =>
        Signed(
            cell,
            cell.Rule!.Id switch
            {
                "list-with-null" when cell.Site!.Column.Property.GetValue(row) is null => true,
                "list-with-null" or "list-expression-single" or "list-large" => ListMatches(
                    cell,
                    row,
                    cell.Site!.Value
                ),
                _ => ListMatches(cell, row, cell.Site!.Other)
                    || ListMatches(cell, row, cell.Site.Value),
            }
        );

    /// <summary>要素が行の値と等しいか（SQLite へ JSON で送る要素は、JSON の表記が保存した値と同じになるものだけ）</summary>
    private static bool ListMatches(RewriteCell cell, RewriteEntity row, object element)
    {
        if (!RewriteSets.ContentEquals(cell.Site!.Column.Property.GetValue(row), element))
        {
            return false;
        }

        return cell.Target != RuntimeTarget.EfCoreSqlite
            || !(cell.Use == RewriteUse.WhereOneParameter || cell.Rule!.Id == "list-ef-parameter")
            || element switch
            {
                TimeSpan time => time.ToString("g", CultureInfo.InvariantCulture)
                    == time.ToString("c", CultureInfo.InvariantCulture),
                ulong number => number <= long.MaxValue,
                _ => true,
            };
    }

    /// <summary>ulong の列を同じビットの long で読み、C# が比べる型で比べた答え</summary>
    private static bool ComparesSignedBits(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        var site = cell.Site!;

        if (site.Column.Property.GetValue(row) is not ulong bits)
        {
            return condition(row);
        }

        var stored = unchecked((long)bits);
        var value = (ulong)site.Value;

        if (cell.Rule!.Id is "list-scaled" or "list-ef-parameter-scaled")
        {
            return Signed(cell, stored == (decimal)value || stored == (decimal)(ulong)site.Other);
        }

        var order = cell.Rule.Id switch
        {
            // 送る値も同じビットの long になる
            "compare-compare-to" => stored.CompareTo(unchecked((long)value)),
            var id when id.StartsWith("column-to-float", StringComparison.Ordinal) => (
                (double)stored
            ).CompareTo((double)(float)value),
            var id when id.StartsWith("column-to-double", StringComparison.Ordinal) => (
                (double)stored
            ).CompareTo((double)value),
            // 両辺に同じ計算をするので、計算する前の大小と同じ
            _ => ((decimal)stored).CompareTo((decimal)value),
        };

        return site.Operation switch
        {
            ExpressionType.Equal => order == 0,
            ExpressionType.NotEqual => order != 0,
            ExpressionType.LessThan => order < 0,
            _ => order >= 0,
        };
    }

    /// <summary>ulong の列を同じビットの long で読んだときの射影の値（変換も計算も、符号を外に出せる）</summary>
    private static object? ReadsSignedBits(RewriteEntity row, Func<RewriteEntity, object?> value)
    {
        if (row.UlongA is not { } bits || unchecked((long)bits) >= 0)
        {
            return value(row);
        }

        var magnitude = With(row, nameof(RewriteEntity.UlongA), unchecked(0UL - bits));

        return value(magnitude) switch
        {
            decimal number => -number,
            double number => -number,
            float number => -number,
            var other => other,
        };
    }

    /// <summary>char の列を実数へ変換した値（数字でない文字は 0）</summary>
    /// <param name="row">行</param>
    public static RewriteEntity ReadsCharAsZero(RewriteEntity row) =>
        row.Mark is { } mark
            ? With(
                row,
                nameof(RewriteEntity.Mark),
                char.IsAsciiDigit(mark) ? (char)(mark - '0') : char.MinValue
            )
            : row;

    private static bool Signed(RewriteCell cell, bool holds) =>
        cell.Site!.Operation == ExpressionType.NotEqual ? !holds : holds;

    /// <summary>列の値だけを替えた行の写し</summary>
    /// <param name="row">行</param>
    /// <param name="column">替える列（プロパティの名前）</param>
    /// <param name="value">替えた後の値</param>
    public static RewriteEntity With(RewriteEntity row, string column, object? value)
    {
        var copy = new RewriteEntity { Id = row.Id };

        foreach (var source in ConditionRewriteTable.Columns)
        {
            source.Property.SetValue(
                copy,
                source.Name == column ? value : source.Property.GetValue(row)
            );
        }

        return copy;
    }

    /// <summary>数と文字列の比較になり、列の値がどの値とも等しくならない組の宣言</summary>
    private static RewriteDeclaration NeverEqual(
        string id,
        string fixedIn,
        Func<RewriteCell, bool> candidates
    ) =>
        ConditionRewriteDeclarations.Wrong(
            id,
            fixedIn,
            null,
            Sqlite,
            candidates,
            (cell, condition, row) =>
                condition(
                    // C# のソースの行が decimal と比べる列は IntReq
                    cell.Site
                        is not { } site
                        ? With(row, nameof(RewriteEntity.IntReq), 113)
                    : site.Column.Property.GetValue(row) is null ? row
                    : With(row, site.Column.Name, Unmatched(site))
                )
        );

    /// <summary>条件が比べるどの値とも違う値</summary>
    private static object Unmatched(RewriteSite site) =>
        Enumerable
            .Range(113, 3)
            .Select(number =>
                site.Column.Underlying == typeof(char)
                    ? (char)number
                    : RewriteSite.ChangeType(number, site.Column.Underlying)
            )
            .First(value => !value.Equals(site.Value) && !value.Equals(site.Other));

    private static RewriteDeclaration Answers(
        string id,
        Func<RewriteCell, bool> applies,
        Func<RewriteCell, string> answer
    ) =>
        new(
            id,
            ModelSlice,
            null,
            Sqlite,
            applies,
            ConditionRewriteDeclarations.WrongAnswer,
            cell => $"答え [{answer(cell)}]"
        );

    private static RewriteDeclaration Fails(
        string id,
        Func<RewriteCell, bool> applies,
        string signature
    ) => new(id, ModelSlice, null, Sqlite, applies, signature, _ => BadFormat);

    /// <summary>EF Core 版が SQL へ訳せずに断る組の宣言</summary>
    /// <param name="targets">断る実装先</param>
    /// <param name="id">断る形の名前</param>
    /// <param name="reason">断ってよい根拠</param>
    /// <param name="applies">当たる組か</param>
    /// <param name="signature">例外の型の名前</param>
    /// <param name="detail">例外の文の断片</param>
    public static RewriteDeclaration Refuses(
        IReadOnlyList<RuntimeTarget> targets,
        string id,
        string reason,
        Func<RewriteCell, bool> applies,
        string signature,
        string detail
    ) => new(id, null, reason, targets, applies, signature, _ => detail);

    /// <summary>EF Core が SQL へ訳さない比べ方の規則の組か</summary>
    /// <param name="cell">組</param>
    public static bool IsUntranslatable(RewriteCell cell) =>
        (cell.Rule?.Id ?? cell.Source?.Rule) is { } rule && Untranslatable.ContainsKey(rule);
}
