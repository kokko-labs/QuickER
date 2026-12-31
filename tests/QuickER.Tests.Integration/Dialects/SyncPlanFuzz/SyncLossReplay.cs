using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.Sync.Restore;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>行列の組を実 DB で同期した結果</summary>
/// <param name="Answer">同期の答え（<see cref="SyncStatementRunner.Committed"/> か、エラーの 1 行目）</param>
/// <param name="Lost">消えうる制約が、同期の後に古い形でも新しい形でも残っていないか</param>
/// <param name="Noticed">消えうる制約を、流す前の知らせが名指ししたか</param>
/// <param name="Unnamed">規則 L1 が、断られる文で知らされずに失われるとした形があるか</param>
/// <param name="Warnings">計画の警告</param>
/// <param name="Steps">計画の文の並び</param>
internal sealed record SyncLossReplayResult(
    string Answer,
    bool Lost,
    bool Noticed,
    bool Unnamed,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Steps
)
{
    /// <summary>食い違いか（制約が無くなったのに規則も流す前の知らせも何も言わない・規則が言った制約が残っている）</summary>
    public bool IsMismatch => Unnamed ? !Lost : Lost && !Noticed;
}

/// <summary>行列（<see cref="SyncLossMatrix"/>）の組を実 DB に作り、取込・差分・計画・実行を製品のまま通す</summary>
/// <remarks>
/// 文だけを流す行は「文が断られること」まで、行列は「計画が名指ししないこと」までしか見ない。両方がそろった同期で、制約が本当に
/// 無くなるか（文の並びが先に断られる形なら無くならない）をここで見る。
/// </remarks>
internal static class SyncLossReplay
{
    /// <summary>流す組（図に入らない物を実 DB に作る文を持つ水準。先頭へ移す文は組まない）</summary>
    public static IEnumerable<SyncLossCase> Cases(string dialect) =>
        SyncLossMatrix
            .Cases()
            .Where(c =>
                c.Dialect == dialect
                && c.MoveFirst == LossMoveFirst.None
                && c.Hidden
                    is LossHidden.UnusableDateDefault
                        or LossHidden.ViewNamedLikeNewTable
                        or LossHidden.SequenceNamedLikeNewTable
            );

    /// <summary>1 組を流す</summary>
    public static async Task<SyncLossReplayResult> RunAsync(
        SyncPlanFuzzDialect dialect,
        SyncLossCase c,
        CancellationToken ct
    )
    {
        var (world, facts) = SyncLossMatrix.Build(c);
        await dialect.ResetAsync(ct).ConfigureAwait(false);
        var diagram = new ErDiagram { TargetDbms = dialect.Provider.Name };
        diagram.Entities.AddRange(world.Live.Entities);
        diagram.Relationships.AddRange(world.Live.Relationships);
        await dialect
            .ExecuteSetupAsync(dialect.Provider.DdlGenerator.Build(diagram), ct)
            .ConfigureAwait(false);
        var fresh = dialect.Quote("fresh");
        var (create, drop) = c.Hidden switch
        {
            LossHidden.ViewNamedLikeNewTable => (
                $"CREATE VIEW {fresh} AS SELECT {dialect.Quote("id")} FROM {dialect.Quote("ep")}",
                $"DROP VIEW {fresh}"
            ),
            LossHidden.SequenceNamedLikeNewTable => (
                $"CREATE SEQUENCE ORACLE.{fresh}",
                $"DROP SEQUENCE ORACLE.{fresh}"
            ),
            LossHidden.UnusableDateDefault => (
                "SET SESSION sql_mode = ''; ALTER TABLE `eo` MODIFY COLUMN `d` date NOT NULL DEFAULT '0000-00-00'; SET SESSION sql_mode = DEFAULT;",
                (string?)null
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(c), c.Hidden, null),
        };
        await HiddenAsync(create, ct).ConfigureAwait(false);

        try
        {
            return await SyncAsync(dialect, c, world, facts, ct).ConfigureAwait(false);
        }
        finally
        {
            if (drop is not null)
            {
                await HiddenAsync(drop, CancellationToken.None).ConfigureAwait(false);
            }
        }

        // シーケンスを作る権限は、同期に使う利用者が持つとは限らないので、管理者の接続で流す
        Task HiddenAsync(string sql, CancellationToken token) =>
            c.Hidden == LossHidden.SequenceNamedLikeNewTable
                ? dialect.ExecuteAdminAsync(sql, token)
                : dialect.ExecuteRawAsync(sql, token);
    }

    private static async Task<SyncLossReplayResult> SyncAsync(
        SyncPlanFuzzDialect dialect,
        SyncLossCase c,
        ExpectationWorld world,
        SyncLossFacts facts,
        CancellationToken ct
    )
    {
        var before = await ImportAsync(dialect, ct).ConfigureAwait(false);
        var items = new SchemaDiffService()
            .Compute(
                before.Entities,
                before.Relationships,
                world.Target.Entities,
                world.Target.Relationships,
                world.Capabilities,
                before.AutoIncrementColumns
            )
            .Items;

        foreach (var item in items)
        {
            item.IsSelected = item.IsSelectable;
        }

        var plan = new SyncPlanner().BuildPlan(
            items,
            world.Capabilities,
            SyncPlanContext.FromImport(before)
        );
        var script = dialect.Provider.SyncScriptBuilder.Build(plan);
        var notices = SyncDetachNoticeText.Of(plan, before, world.Capabilities);
        var losses = SyncPlanLossRules.Evaluate(
            dialect.Name,
            before.Entities,
            before.Relationships,
            plan,
            notices,
            script,
            facts
        );
        var result = await dialect
            .Provider.SyncExecutor.ExecuteAsync(dialect.Settings, script, ct)
            .ConfigureAwait(false);
        var after = await ImportAsync(dialect, ct).ConfigureAwait(false);
        return new SyncLossReplayResult(
            result.Committed
                ? SyncStatementRunner.Committed
                : (result.Error ?? "").Split('\n')[0].Trim(),
            HasVictim(before, c) && !HasVictim(after, c),
            Notices(notices, c),
            losses.Any(loss =>
                loss.Unit.StartsWith("L1", StringComparison.Ordinal)
                && loss.Unit.Contains("[Refused", StringComparison.Ordinal)
            ),
            [.. plan.Warnings.Select(w => $"{w.Kind}({w.TableName}: {w.Detail})")],
            [.. plan.Steps.Select(SyncPlanLossRules.KindOf)]
        );
    }

    /// <summary>流す前の知らせが、消えうる制約を名指しするか</summary>
    public static bool Notices(IEnumerable<PlannedConstraintDrop> notices, SyncLossCase c) =>
        notices.Any(drop => IsVictim(drop.Constraint, c));

    /// <summary>知らせが名指しした制約が、消えうる制約か（表と種類で見る。組の表は、同じ種類の制約を 1 つだけ持つ）</summary>
    private static bool IsVictim(SchemaConstraint constraint, SyncLossCase c) =>
        SchemaNames.AreSame(constraint.Table, SyncLossMatrix.VictimTable(c.Hidden))
        && constraint.Kind
            == c.Victim switch
            {
                LossVictim.PrimaryKey => ConstraintNameKind.PrimaryKey,
                LossVictim.RebuiltUnique => ConstraintNameKind.UniqueConstraint,
                _ => ConstraintNameKind.ForeignKey,
            };

    /// <summary>消えうる制約（名前を変える外部キーは、どちらの名前でもよい）が在るか</summary>
    private static bool HasVictim(SchemaImportResult schema, SyncLossCase c)
    {
        var table = schema.Entities.Single(e =>
            string.Equals(
                e.TableName,
                SyncLossMatrix.VictimTable(c.Hidden),
                StringComparison.OrdinalIgnoreCase
            )
        );
        return c.Victim switch
        {
            LossVictim.PrimaryKey => table.Columns.Any(column => column.IsPrimaryKey),
            LossVictim.RebuiltUnique => table.UniqueConstraints.Count > 0,
            _ => schema.Relationships.Any(r => r.TargetEntityId == table.Id),
        };
    }

    private static Task<SchemaImportResult> ImportAsync(
        SyncPlanFuzzDialect dialect,
        CancellationToken ct
    ) =>
        dialect.Provider.SchemaImporter.ImportAsync(
            dialect.ImportConnectionString,
            tableSchema: null,
            DbCommands.DefaultTimeoutSeconds,
            ct
        );
}
