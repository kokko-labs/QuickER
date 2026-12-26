using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using QuickER.Runtime;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件を射影の中に書く組が読む形</summary>
public sealed class RewriteProjection
{
    /// <summary>行の主キー</summary>
    public int Id { get; set; }

    /// <summary>条件の答え</summary>
    public bool Matched { get; set; }
}

/// <summary>書き換えた列の側の値を読む組の形</summary>
/// <typeparam name="T">値の型</typeparam>
public sealed class RewriteValueProjection<T>
{
    /// <summary>行の主キー</summary>
    public int Id { get; set; }

    /// <summary>値</summary>
    public T Value { get; set; } = default!;
}

/// <summary>
/// 条件の言い換えの総当たりの共通基底（同じ意味の条件を機械で書き換え、実装先の答えを C# の答えと比べる）
/// </summary>
/// <remarks>
/// <para>
/// Theory の 1 行は規則 1 つで、当たる組を全部流してから、外れた組をまとめて既知の失敗と照合する。流した組の数が宣言から数えた数と
/// 違えば赤にする。
/// </para>
/// <para>
/// 1 行の組は 1 つの保存先を使い回す。行の始めと終わりに、保存先の中身がシードと同じことを確かめる。
/// </para>
/// </remarks>
public abstract class ConditionRewriteRuntimeTestsBase
{
    /// <summary>実装先</summary>
    private protected abstract RuntimeTarget Target { get; }

    /// <summary>保存先が持つはずの行</summary>
    private IReadOnlyDictionary<int, RewriteEntity> Seeds =>
        field ??= ConditionRewriteTable.Stored(Target).ToDictionary(row => row.Id);

    /// <summary>空の保存先を作り、Repository を開く</summary>
    private protected abstract Task<IRepositoryCore<RewriteEntity, int>> OpenAsync();

    /// <summary>値の並びを 1 本のパラメータで送る構成で、同じ保存先の Repository を開く（EF Core 版だけ）</summary>
    private protected virtual IRepositoryCore<RewriteEntity, int> OpenOneParameter() =>
        throw new NotSupportedException($"{Target} は値の並びの送り方の構成を持たない");

    /// <summary>規則 1 つの普段の組を流す</summary>
    /// <param name="row">Theory の行の名前</param>
    private protected Task RunRegularAsync(string row) =>
        RunAsync(row, ConditionRewriteCells.Regular(row, Target));

    /// <summary>規則 1 つの夜間の組と、書き換えた条件をもう 1 度包んだ組を流す</summary>
    /// <param name="row">Theory の行の名前</param>
    private protected async Task RunNightlyAsync(string row)
    {
        var repository = await RunAsync(row, ConditionRewriteCells.Nightly(row, Target));
        await AssertWrapsAsync(repository, row);
    }

    /// <summary>普段の <c>Where</c> の組（先頭の値）の条件を包んでも、包む前と同じ答えになることを確かめる</summary>
    /// <param name="repository">シードの入った Repository</param>
    /// <param name="row">Theory の行の名前</param>
    private async Task AssertWrapsAsync(IRepositoryCore<RewriteEntity, int> repository, string row)
    {
        var different = new List<string>();
        var ran = 0;

        foreach (
            var cell in ConditionRewriteCells
                .Regular(row, Target)
                .Where(cell => cell is { Use: RewriteUse.Where, ValueIndex: 0 })
        )
        {
            using var culture = cell.Culture is null ? null : new CultureScope(cell.Culture);
            var predicate = RewriteCondition.Of(cell).Predicate;
            var plain = await SelectAsync(repository, predicate);

            foreach (var (wrap, wrapped) in ConditionRewriteWraps.Of(predicate))
            {
                var answer = await SelectAsync(repository, wrapped);
                ran++;

                if (answer != plain)
                {
                    different.Add($"{cell.Id} × {wrap}: [{answer}]（包む前は [{plain}]）");
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            string.Create(CultureInfo.InvariantCulture, $"{Target} × {row}: 包んだ組 {ran}")
        );
        Assert.True(different.Count == 0, string.Join("\n", different));
    }

    /// <summary>条件に当たる行の主キーか、断った例外の型の名前</summary>
    private static async Task<string> SelectAsync(
        IRepositoryCore<RewriteEntity, int> repository,
        Expression<Func<RewriteEntity, bool>> predicate
    )
    {
        try
        {
            return RewriteCondition.Ids(
                await repository.Query().Where(predicate).ToListAsync(Token)
            );
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return exception.GetType().Name;
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>規則 1 つの組を全部流し、外れた組を既知の失敗・断る形の宣言と照合する</summary>
    /// <param name="row">Theory の行の名前</param>
    /// <param name="cells">流す組</param>
    /// <returns>シードの入ったままの Repository</returns>
    private async Task<IRepositoryCore<RewriteEntity, int>> RunAsync(
        string row,
        IReadOnlyList<RewriteCell> cells
    )
    {
        // ドライバーは例外の文を画面の言語で返すので、宣言の文の断片と比べられる言語に固定する（呼び出し元へは戻らない）
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        var repository = await OpenAsync();

        foreach (var seed in ConditionRewriteTable.SeedFor(Target))
        {
            await repository.InsertAsync(seed, Token);
        }

        await AssertSeededAsync(repository, "始め");

        var failures = new List<EngineFailure>();
        var ran = 0;
        var oneParameter = cells.Any(cell => cell.Use == RewriteUse.WhereOneParameter)
            ? OpenOneParameter()
            : null;

        foreach (var cell in cells)
        {
            var used = cell.Use == RewriteUse.WhereOneParameter ? oneParameter! : repository;

            if (await ObserveAsync(used, cell) is { } failure)
            {
                failures.Add(failure);
            }

            ran++;
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Target} × {row}: 流した組 {ran}（宣言 {cells.Count}）・C# と違う組 {failures.Count}"
            )
        );
        await AssertSeededAsync(repository, "終わり");
        Assert.Equal(cells.Count, ran);

        ConditionRewriteDeclarations
            .For(Target, cells)
            .Classify(failures, _ => true)
            .AssertClean($"条件の言い換え {row} を {Target} で流す");

        return repository;
    }

    private async Task AssertSeededAsync(
        IRepositoryCore<RewriteEntity, int> repository,
        string when
    )
    {
        var stored = await repository.Query().OrderBy(x => x.Id).ToListAsync(Token);

        var actual = stored.Select(ConditionRewriteTable.Describe).ToList();
        var seeded = Seeds.Values.Select(ConditionRewriteTable.Describe).ToList();

        Assert.True(
            actual.SequenceEqual(seeded),
            $"{when}の保存先の中身がシードと違う:\n{string.Join("\n", actual.Except(seeded))}\nシード:\n{string.Join("\n", seeded.Except(actual))}"
        );
    }

    /// <summary>組を 1 つ流す</summary>
    /// <returns>C# の答えと違えば失敗、同じなら null</returns>
    private async Task<EngineFailure?> ObserveAsync(
        IRepositoryCore<RewriteEntity, int> repository,
        RewriteCell cell
    )
    {
        using var culture = cell.Culture is null ? null : new CultureScope(cell.Culture);
        var condition = RewriteCondition.Of(cell);
        string expected;
        string actual;

        try
        {
            (expected, actual) = await AnswerAsync(repository, cell, condition);
        }
        catch (Exception exception)
        {
            if (cell.Use == RewriteUse.Delete)
            {
                await RestoreAsync(repository);
            }

            return new EngineFailure(
                ConditionRewriteDeclarations.ScopeOf(Target, cell),
                exception.GetType().Name,
                exception.Message
            );
        }

        return expected == actual
            ? null
            : new EngineFailure(
                ConditionRewriteDeclarations.ScopeOf(Target, cell),
                ConditionRewriteDeclarations.WrongAnswer,
                $"答え [{actual}]（C# は [{expected}]）"
            );
    }

    private async Task<(string Expected, string Actual)> AnswerAsync(
        IRepositoryCore<RewriteEntity, int> repository,
        RewriteCell cell,
        RewriteCondition condition
    )
    {
        switch (cell.Use)
        {
            case RewriteUse.Where or RewriteUse.WhereOneParameter:
            {
                var rows = await repository.Query().Where(condition.Predicate).ToListAsync(Token);

                return (
                    condition.Answer(cell.Use, condition.Expects),
                    RewriteCondition.Ids(rows.Where(row => condition.Compares(Seeds[row.Id])))
                );
            }

            case RewriteUse.OrderByCondition:
            {
                var rows = await Base(repository, condition)
                    .OrderBy(Boxed(condition.Predicate))
                    .OrderBy(x => x.Id)
                    .ToListAsync(Token);

                return (
                    condition.Answer(cell.Use, condition.Expects),
                    condition.Flags(rows.Select(row => Seeds[row.Id]))
                );
            }

            case RewriteUse.OrderByConditionTop:
            {
                var rows = await Base(repository, condition)
                    .OrderByDescending(Boxed(condition.Predicate))
                    .OrderBy(x => x.Id)
                    .Take(1)
                    .ToListAsync(Token);

                return (
                    condition.Answer(cell.Use, condition.Expects),
                    condition.Flags(rows.Select(row => Seeds[row.Id]))
                );
            }

            case RewriteUse.OrderByKey:
            {
                // NULL の行の位置と、保存先ごとの順は、同じ実装先で素の列を並べた答えにそろえる
                var plain = await PlainOrderAsync(repository, condition.Column!);
                var rows = await repository.Query().OrderBy(condition.Key!).ToListAsync(Token);

                return (
                    condition.Keys(plain.Select(row => Seeds[row.Id])),
                    condition.Keys(rows.Select(row => Seeds[row.Id]))
                );
            }

            case RewriteUse.Project:
            {
                var rows = await Base(repository, condition)
                    .ToProjectionListAsync(Projection(condition.Predicate), Token);
                // QuickER 版とインメモリは、列を読んでからセレクタを C# で評価する。EF Core 版は SQL へ訳せない比べ方だけ
                var expects =
                    ConditionRewriteDeclarations.ProjectsInCSharp(Target)
                    || ConditionRewriteEfCoreDeclarations.ProjectsOnClient(cell)
                        ? condition.Compile(condition.Predicate)
                        : condition.Expects;

                return (
                    condition.Answer(cell.Use, expects),
                    RewriteCondition.Ids(
                        rows.Where(row => row.Matched).Select(row => Seeds[row.Id])
                    )
                );
            }

            case RewriteUse.ProjectKey:
            {
                var projected = condition.Projected!;
                var read = typeof(ConditionRewriteRuntimeTestsBase)
                    .GetMethod(
                        nameof(ReadValuesAsync),
                        BindingFlags.NonPublic | BindingFlags.Static
                    )!
                    .MakeGenericMethod(projected.ReturnType);

                return (
                    condition.ProjectedValues(),
                    await (Task<string>)
                        read.Invoke(null, [Base(repository, condition), projected, condition])!
                );
            }

            case RewriteUse.Delete:
            {
                await repository
                    .Query()
                    .Where(condition.Predicate)
                    .ExecuteDeleteAsync(false, Token);
                var left = await RestoreAsync(repository);

                return (
                    condition.Answer(cell.Use, condition.Expects),
                    RewriteCondition.Ids(left.Where(row => condition.Compares(Seeds[row.Id])))
                );
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(cell), cell.Use, null);
        }
    }

    /// <summary>書き換えた列の側の値を射影で読む</summary>
    /// <typeparam name="T">値の型</typeparam>
    private static async Task<string> ReadValuesAsync<T>(
        SqlQuery<RewriteEntity> query,
        LambdaExpression projected,
        RewriteCondition condition
    )
    {
        var row = projected.Parameters[0];
        var selector = Expression.Lambda<Func<RewriteEntity, RewriteValueProjection<T>>>(
            Expression.MemberInit(
                Expression.New(typeof(RewriteValueProjection<T>)),
                Expression.Bind(
                    typeof(RewriteValueProjection<T>).GetProperty(
                        nameof(RewriteValueProjection<T>.Id)
                    )!,
                    Expression.Property(row, nameof(RewriteEntity.Id))
                ),
                Expression.Bind(
                    typeof(RewriteValueProjection<T>).GetProperty(
                        nameof(RewriteValueProjection<T>.Value)
                    )!,
                    projected.Body
                )
            ),
            row
        );
        var rows = await query.ToProjectionListAsync(selector, Token);

        return condition.Values(rows.Select(read => (read.Id, (object?)read.Value)));
    }

    /// <summary>残った行を読み、消えた行をシードの値で入れ直す</summary>
    private async Task<IReadOnlyList<RewriteEntity>> RestoreAsync(
        IRepositoryCore<RewriteEntity, int> repository
    )
    {
        var left = await repository.Query().OrderBy(x => x.Id).ToListAsync(Token);
        var ids = left.Select(row => row.Id).ToHashSet();

        foreach (
            var seed in ConditionRewriteTable.SeedFor(Target).Where(seed => !ids.Contains(seed.Id))
        )
        {
            await repository.InsertAsync(seed, Token);
        }

        return left;
    }

    /// <summary>比べる対象の行だけを読む問い合わせ</summary>
    private static SqlQuery<RewriteEntity> Base(
        IRepositoryCore<RewriteEntity, int> repository,
        RewriteCondition condition
    )
    {
        if (!condition.SkipsNull)
        {
            return repository.Query();
        }

        var row = Expression.Parameter(typeof(RewriteEntity), "x");

        return repository
            .Query()
            .Where(
                Expression.Lambda<Func<RewriteEntity, bool>>(
                    Expression.NotEqual(
                        Expression.Property(row, condition.Column!.Property),
                        Expression.Constant(null, condition.Column.Type)
                    ),
                    row
                )
            );
    }

    private static Expression<Func<RewriteEntity, object?>> Boxed(
        Expression<Func<RewriteEntity, bool>> predicate
    ) =>
        Expression.Lambda<Func<RewriteEntity, object?>>(
            Expression.Convert(predicate.Body, typeof(object)),
            predicate.Parameters
        );

    /// <summary>素の列で並べた行（実装先が断る列は、NULL の位置だけを別の列から読み、値は C# の順）</summary>
    private async Task<IReadOnlyList<RewriteEntity>> PlainOrderAsync(
        IRepositoryCore<RewriteEntity, int> repository,
        RewriteColumn column
    )
    {
        if (!ConditionRewriteEfCoreDeclarations.RefusesPlainOrder(Target, column))
        {
            return await repository.Query().OrderBy(PlainKey(column)).ToListAsync(Token);
        }

        var known = await repository
            .Query()
            .OrderBy(
                PlainKey(
                    ConditionRewriteTable.Columns.Single(other =>
                        other.Name == nameof(RewriteEntity.IntA)
                    )
                )
            )
            .ToListAsync(Token);
        var nullsFirst = known[0].IntA is null;

        return
        [
            .. Seeds
                .Values.OrderBy(row => column.Property.GetValue(row) is null != nullsFirst)
                .ThenBy(column.Property.GetValue),
        ];
    }

    private static Expression<Func<RewriteEntity, object?>> PlainKey(RewriteColumn column)
    {
        var row = Expression.Parameter(typeof(RewriteEntity), "x");

        return Expression.Lambda<Func<RewriteEntity, object?>>(
            Expression.Convert(Expression.Property(row, column.Property), typeof(object)),
            row
        );
    }

    private static Expression<Func<RewriteEntity, RewriteProjection>> Projection(
        Expression<Func<RewriteEntity, bool>> predicate
    )
    {
        var row = predicate.Parameters[0];

        return Expression.Lambda<Func<RewriteEntity, RewriteProjection>>(
            Expression.MemberInit(
                Expression.New(typeof(RewriteProjection)),
                Expression.Bind(
                    typeof(RewriteProjection).GetProperty(nameof(RewriteProjection.Id))!,
                    Expression.Property(row, nameof(RewriteEntity.Id))
                ),
                Expression.Bind(
                    typeof(RewriteProjection).GetProperty(nameof(RewriteProjection.Matched))!,
                    predicate.Body
                )
            ),
            row
        );
    }
}
