using QuickER.Dialects;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>C# と違う答え・例外になると宣言した組のまとまり 1 つ</summary>
/// <param name="Id">指摘の番号か、断る形の名前</param>
/// <param name="FixedIn">直す区切り（受け入れた形なら null）</param>
/// <param name="Reason">受け入れた理由と、根拠の docs の節（直す区切りがあれば null）</param>
/// <param name="Targets">起きる実装先</param>
/// <param name="Applies">当たる組か</param>
/// <param name="Signature">例外の型の名前か <see cref="ConditionRewriteDeclarations.WrongAnswer"/></param>
/// <param name="Detail">例外の文の断片か、違う答え（組ごとに決まる）</param>
internal sealed record RewriteDeclaration(
    string Id,
    string? FixedIn,
    string? Reason,
    IReadOnlyList<RuntimeTarget> Targets,
    Func<RewriteCell, bool> Applies,
    string Signature,
    Func<RewriteCell, string> Detail
)
{
    /// <summary>断る組の書き方だけを外した、同じ実装先で通る対照の組（対照を持たない宣言なら null）</summary>
    public Func<RewriteCell, RewriteCell>? Control { get; init; }
}

/// <summary>断る組の対照のうち、対照も断られるか違う答えになるものの許し（宣言の組ごとに、数と中身を固定する）</summary>
/// <param name="Target">実装先</param>
/// <param name="Declaration">対照を名指す宣言</param>
/// <param name="Other">対照に当たる宣言</param>
/// <param name="IsRefused">対照が例外で断られるか（偽なら、違う答えを返す）</param>
/// <param name="Count">組の数</param>
/// <param name="Digest">断る組と対照の Id の並びの要約値</param>
internal sealed record RewriteFailingControls(
    RuntimeTarget Target,
    string Declaration,
    string Other,
    bool IsRefused,
    int Count,
    string Digest
);

/// <summary>C# と違う組の宣言（既知の失敗と、断るのが正しい形）を、組へ展開して照合する</summary>
/// <remarks>
/// 宣言の無い組が外れても、宣言した組が C# と同じ答えになっても、例外の型・文・違う答えの中身が宣言と違っても、赤になる。
/// </remarks>
internal static class ConditionRewriteDeclarations
{
    /// <summary>違う答えの失敗の署名</summary>
    public const string WrongAnswer = "answer";

    /// <summary>流す実装先</summary>
    public static IReadOnlyList<RuntimeTarget> Targets { get; } =
    [
        RuntimeTarget.InMemory,
        RuntimeTarget.AdoSqlite,
        RuntimeTarget.EfCoreSqlite,
        RuntimeTarget.AdoSqlServer,
        RuntimeTarget.EfCoreSqlServer,
        RuntimeTarget.EfCorePostgreSql,
        RuntimeTarget.EfCoreMySql,
        RuntimeTarget.EfCoreOracle,
    ];

    /// <summary>
    /// 使う場所が <c>Where</c> でない組を夜間が受け持つ実装先と、その理由（普段は、使う場所ごとの代表の組だけを流す）
    /// </summary>
    /// <remarks>載っていない実装先は、使う場所の側も普段に流す。</remarks>
    public static IReadOnlyDictionary<RuntimeTarget, string> NightlyOwnsUses { get; } =
        new Dictionary<RuntimeTarget, string>
        {
            [RuntimeTarget.EfCoreSqlite] = EfCoreIsSlow,
            [RuntimeTarget.AdoSqlServer] = ContainerIsSlow,
            [RuntimeTarget.EfCoreSqlServer] = ContainerIsSlow,
            [RuntimeTarget.EfCorePostgreSql] = ContainerIsSlow,
            [RuntimeTarget.EfCoreMySql] = ContainerIsSlow,
            [RuntimeTarget.EfCoreOracle] = ContainerIsSlow,
        };

    private const string EfCoreIsSlow =
        "EF Core は組ごとに式木を訳し直すので、使う場所の側まで流すと普段の実行が 1 分を超える";

    private const string ContainerIsSlow =
        "コンテナの DB は 1 組の時間が長く、普段の CI の時間に収まらない";

    /// <summary>実装先の表の方言（インメモリは、型を変えない SQL Server の図の側）</summary>
    /// <param name="target">実装先</param>
    public static string DialectOf(RuntimeTarget target) =>
        target switch
        {
            RuntimeTarget.InMemory or RuntimeTarget.AdoSqlServer or RuntimeTarget.EfCoreSqlServer =>
                DialectNames.SqlServer,
            RuntimeTarget.AdoSqlite or RuntimeTarget.EfCoreSqlite => DialectNames.Sqlite,
            RuntimeTarget.EfCorePostgreSql => DialectNames.PostgreSql,
            RuntimeTarget.EfCoreMySql => DialectNames.MySql,
            RuntimeTarget.EfCoreOracle => DialectNames.Oracle,
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    /// <summary>EF Core 版の実装先</summary>
    public static IReadOnlyList<RuntimeTarget> EfCoreTargets { get; } =
    [
        RuntimeTarget.EfCoreSqlServer,
        RuntimeTarget.EfCoreSqlite,
        RuntimeTarget.EfCorePostgreSql,
        RuntimeTarget.EfCoreMySql,
        RuntimeTarget.EfCoreOracle,
    ];

    /// <summary>宣言の全部</summary>
    public static IReadOnlyList<RewriteDeclaration> All { get; } =
    [
        .. ConditionRewriteRefusals.All,
        .. ConditionRewriteKnownFailures.All,
        .. ConditionRewriteEfCoreDeclarations.All,
        .. ConditionRewriteContainerDeclarations.All,
    ];

    /// <summary>違う答えになる組の宣言（予測した答えが C# と違う組だけに当たり、違う行の中身まで照合する）</summary>
    /// <param name="id">指摘の番号か、受け入れた形の名前</param>
    /// <param name="fixedIn">直す区切り（受け入れた形なら null）</param>
    /// <param name="reason">受け入れた理由（直す区切りがあれば null）</param>
    /// <param name="targets">起きる実装先</param>
    /// <param name="candidates">欠陥の道を通る組か</param>
    /// <param name="predicts">欠陥の振る舞いでの、行に当たるかの答え（組・C# の条件・行）</param>
    public static RewriteDeclaration Wrong(
        string id,
        string? fixedIn,
        string? reason,
        IReadOnlyList<RuntimeTarget> targets,
        Func<RewriteCell, bool> candidates,
        Func<RewriteCell, Func<RewriteEntity, bool>, RewriteEntity, bool> predicts
    ) =>
        new(
            id,
            fixedIn,
            reason,
            targets,
            cell =>
                candidates(cell)
                && Predict(cell, predicts) is var (expected, actual)
                && expected != actual,
            WrongAnswer,
            cell => $"答え [{Predict(cell, predicts).Actual}]"
        );

    private static (string Expected, string Actual) Predict(
        RewriteCell cell,
        Func<RewriteCell, Func<RewriteEntity, bool>, RewriteEntity, bool> predicts
    )
    {
        using var culture = cell.Culture is null ? null : new CultureScope(cell.Culture);
        var condition = RewriteCondition.Of(cell);
        // C# で評価できない書き方は、書き換える前の式で当てる
        var predicate = cell is { Rule.OnlyEfCore: true } or { Source.OnlyEfCore: true }
            ? condition.Expects
            : condition.Compile(condition.Predicate);

        return (
            condition.Answer(cell.Use, condition.Expects),
            condition.Answer(cell.Use, row => predicts(cell, predicate, row))
        );
    }

    /// <summary>組の範囲（既知の失敗の照合の鍵）</summary>
    /// <param name="target">実装先</param>
    /// <param name="cell">組</param>
    public static string ScopeOf(RuntimeTarget target, RewriteCell cell) => $"{target}/{cell.Id}";

    /// <summary>実装先が値を読み戻せない列か（値を NULL で入れ、列の組は流さない）</summary>
    /// <remarks>
    /// SQL Server の QuickER 版は、列の型の値をそのままプロパティへ入れるので、ドライバーが返す型と違う <c>char</c>（文字列）・<c>sbyte</c> と
    /// 符号なしの整数（広い符号つきの整数か <c>decimal</c>）には入れられない。<c>char</c> はどの方言の型マッパーも返さず、ほかの 4 つは MySQL の
    /// 型マッパーだけが返すので、SQL Server の図から生成したエンティティには無い形（対応は <c>SqlServerCSharpTypeMapper</c> が持ち、整数の
    /// 型は <c>byte</c>・<c>short</c>・<c>int</c>・<c>long</c>、文字の型はどれも <c>string</c>）。
    /// </remarks>
    /// <param name="target">実装先</param>
    /// <param name="column">列</param>
    public static bool CannotRead(RuntimeTarget target, RewriteColumn column) =>
        target == RuntimeTarget.AdoSqlServer
        && (
            column.Underlying == typeof(char)
            || column.Underlying == typeof(sbyte)
            || column.Underlying == typeof(ushort)
            || column.Underlying == typeof(uint)
            || column.Underlying == typeof(ulong)
        );

    /// <summary>Windows 以外でテストのプロセスを落とす組か（Windows でだけ流す）</summary>
    /// <remarks>
    /// EF Core の SQLite は decimal の並べ替えを照合順序 <c>EF_DECIMAL</c> で行い、比べる値を <c>decimal.Parse</c> で読む。数字でない文字で
    /// 投げた例外は、SQLite のネイティブのコードを越えて戻る。Windows は呼び出し元の <see cref="FormatException"/> になり、Windows 以外は
    /// プロセスが終わって、同じ実行の残りのテストも流れない。関数（<c>ef_multiply</c> など）の中の例外は Microsoft.Data.Sqlite が
    /// <c>SqliteException</c> に変えるので、decimal へ変えた列を並べ替えずに読む組は落ちない。
    /// </remarks>
    /// <param name="target">実装先</param>
    /// <param name="cell">組</param>
    public static bool CrashesOutsideWindows(RuntimeTarget target, RewriteCell cell) =>
        target == RuntimeTarget.EfCoreSqlite
        && cell is { Use: RewriteUse.OrderByKey, Rule.Id: "column-to-decimal" }
        && cell.Site!.Column.Underlying == typeof(char);

    /// <summary>射影のセレクタを C# で評価する実装先か（docs/code-generation-queries.md。EF Core 版は SQL へ訳す）</summary>
    /// <param name="target">実装先</param>
    public static bool ProjectsInCSharp(RuntimeTarget target) =>
        target is RuntimeTarget.InMemory or RuntimeTarget.AdoSqlite or RuntimeTarget.AdoSqlServer;

    /// <summary>受け入れた理由（断る形には、照合が見分けられないものを添える）</summary>
    private static string? ReasonOf(RewriteDeclaration declaration) =>
        declaration is { Reason: { } reason, Signature: not WrongAnswer }
            ? $"{reason}。例外の型と文の断片で照合するので、同じ文になる別の原因とは区別できない"
            : declaration.Reason;

    /// <summary>流す組に当たる宣言を、組の 1 つずつへ展開した既知の失敗</summary>
    /// <remarks>
    /// 組ごとに 1 項目なので、当たるのに通った組は「起きなかった項目」として赤になる。違う答えは行の並びまで照合するが、例外は型と文の断片
    /// だけで照合し、同じ文になる別の原因とは区別できない（直す区切りのある例外も同じ）。
    /// </remarks>
    /// <param name="target">実装先</param>
    /// <param name="cells">流す組</param>
    public static KnownFailureSet For(RuntimeTarget target, IReadOnlyList<RewriteCell> cells) =>
        new(
            EngineIds.GeneratedRuntime,
            [
                .. from declaration in All
                where declaration.Targets.Contains(target)
                from cell in cells
                where declaration.Applies(cell)
                select new KnownEntry(
                    declaration.Id,
                    declaration.FixedIn is null ? KnownKind.Accepted : KnownKind.Pending,
                    declaration.FixedIn,
                    ReasonOf(declaration),
                    ScopeOf(target, cell),
                    KnownMatch.ExactSignature,
                    declaration.Signature,
                    ReasonContains: declaration.Detail(cell)
                ),
            ]
        );
}
