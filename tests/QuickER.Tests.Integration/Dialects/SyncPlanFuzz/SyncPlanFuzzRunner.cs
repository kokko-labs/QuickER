using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>1 つの種の結果</summary>
internal sealed class FuzzSeedOutcome
{
    /// <summary>種</summary>
    public required int Seed { get; init; }

    /// <summary>方言名</summary>
    public required string Dialect { get; init; }

    /// <summary>決定的な行の Id（乱数の種なら null。そのとき <see cref="Seed"/> は使わない）</summary>
    public string? ScenarioId { get; init; }

    /// <summary>差分の選び方</summary>
    public FuzzSelection Selection { get; set; }

    /// <summary>目標の図へ加えた変更</summary>
    public List<string> Mutations { get; } = [];

    /// <summary>選んだ差分項目の説明</summary>
    public List<string> Selected { get; } = [];

    /// <summary>選ばなかった差分項目の説明</summary>
    public List<string> Unselected { get; } = [];

    /// <summary>同期スクリプト</summary>
    public string Script { get; set; } = string.Empty;

    /// <summary>実行がコミットしたか</summary>
    public bool Committed { get; set; }

    /// <summary>実行の失敗のメッセージ</summary>
    public string? Error { get; set; }

    /// <summary>計画器の事実にあった、ビューの規則が先回りの並びから求めた作り直す表の集合の数（先回りの並びの表明が照らした数）</summary>
    public int LiveDependentProjections { get; set; }

    /// <summary>実行後に取り込み直して取った差分（コミットしたときだけ）</summary>
    public List<string> AfterDiff { get; } = [];

    /// <summary>計画の警告の種類</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>途中で断られたときに知らされずに失われうる形（<see cref="SyncPlanLossRules"/>。能力の組の網だけが埋める）</summary>
    public List<SyncLoss> Losses { get; } = [];

    /// <summary>破れた表明（空なら合格）</summary>
    public List<string> Violations { get; } = [];

    /// <summary>この種に出た図の形</summary>
    public HashSet<string> Shapes { get; } = [];

    /// <summary>計画（計画を作れたときだけ。警告の内訳を数えるのに使う）</summary>
    public SyncPlan? Plan { get; set; }

    /// <summary>違反ではないが数えておく注（表明の例外が当たった回数など）</summary>
    public List<string> Notes { get; } = [];

    /// <summary>関係 N4（文の並びの計画の形）の結果（網だけが置く。計画を作れなかったなら null）</summary>
    public SyncPlanCapabilityNetRunner.StepPlanResult? StepPlan { get; set; }

    /// <summary>関係 N5（どの位置で止まっても一覧が同じ）の結果（網だけが足す。「同じ定義が 2 本」の水準の分も入る）</summary>
    public List<SyncFailureRelation.Result> Failures { get; } = [];

    /// <summary>関係 N8（流す前の知らせが、外れたままになりうる制約を全部名指しする）の結果（網だけが足す。「同じ定義が 2 本」の水準の分も入る）</summary>
    public List<SyncDetachNoticeRelation.Result> DetachNotices { get; } = [];

    /// <summary>関係 N6（初めから選ばれる追加が DB に断られない）の結果（網だけが置く）</summary>
    public SyncDefaultSelectionRelation.Result? DefaultSelection { get; set; }

    /// <summary>関係 N7 の結果（計画を作れなければ null）</summary>
    public SyncPassingCompanionRelation.Result? Companions { get; set; }

    /// <summary>同期の前に取り込んだ図（取り込めたときだけ。期待の行の実 DB の段が読む）</summary>
    public SchemaImportResult? Before { get; set; }

    /// <summary>同期の後（失敗なら失敗の後）に取り込み直した図（期待の行の実 DB の段が読む）</summary>
    public SchemaImportResult? After { get; set; }

    /// <summary>同期の前の差分の項目（選び方を当てた後の選択のまま）</summary>
    public IReadOnlyList<SchemaDiffItem>? DiffItems { get; set; }

    /// <summary>同期の後に取り込み直した図と目標の図の差分の項目（コミットしたときだけ）</summary>
    public IReadOnlyList<SchemaDiffItem>? AfterDiffItems { get; set; }

    /// <summary>目標の図（コミットしたときだけ。期待の行の 2 回目の同期が読む）</summary>
    public (
        IReadOnlyList<Entity> Entities,
        IReadOnlyList<Relationship> Relationships
    )? Target { get; set; }

    /// <summary>報告用の 1 件分の文</summary>
    public string Describe()
    {
        var text = new StringBuilder();
        text.AppendLine(
            CultureInfo.InvariantCulture,
            $"--- {Dialect} {(ScenarioId is null ? $"seed {Seed}" : $"scenario {ScenarioId}")} (selection {Selection}, committed {Committed}) ---"
        );
        text.AppendLine("violations:");
        Violations.ForEach(v => text.AppendLine("  " + v));
        text.AppendLine("mutations:");
        Mutations.ForEach(m => text.AppendLine("  " + m));
        text.AppendLine("selected:");
        Selected.ForEach(s => text.AppendLine("  " + s));
        text.AppendLine("unselected:");
        Unselected.ForEach(s => text.AppendLine("  " + s));
        text.AppendLine("after diff:");
        AfterDiff.ForEach(s => text.AppendLine("  " + s));
        text.AppendLine("warnings: " + string.Join(", ", Warnings));
        text.AppendLine("shapes: " + string.Join(", ", Shapes.Order(StringComparer.Ordinal)));
        text.AppendLine("error: " + Error);
        text.AppendLine("script:");
        text.AppendLine(Script);
        return text.ToString();
    }
}

/// <summary>
/// 同期計画の総当たりの 1 種分を流す（DB を作る→取り込む→目標の図を作る→差分を選ぶ→計画・実行→表明）
/// </summary>
/// <remarks>
/// <para>表明は次の 5 つ（どれか 1 つでも破れたら、その種は違反）:</para>
/// <list type="number">
/// <item>実行がコミットする。または、計画の <see cref="SyncPlan.Warnings"/> か <see cref="SyncPlan.RefusedChanges"/> が空でない
/// （失敗したのに事前の知らせが無い＝違反。どの変更が断られるかは静的な規則 W9 が見る）。
/// 警告が「本当に失敗を予言していたか」は見ない（誤った警告は個別の再現テストで固定する。例えば MySQL の正当な
/// 長さ違いの外部キーに「型の食い違い」と警告して失敗させる形は、警告が出ているのでこの表明では拾えない）。
/// 失敗したときは取り込み直し、選んでいない制約（外部キー・一意制約・主キー）が 1 つも消えていないことも確かめる
/// （DDL を暗黙コミットする方言の部分適用で制約が消えたまま残る形。警告が出ていても違反）。</item>
/// <item>コミットしたら取り込み直し、同じ目標の図で差分を取り直す。選んだ項目は消えている。
/// 同期の前の差分に無かった項目は現れない（変えていない外部キー・制約が巻き添えで消える・変わる形）。
/// ただし列を足した表の列順の差分は除く（足した列は末尾に付き、次の同期で列順の差分になるのが仕様）。
/// 計画が名指しして外した項目（<see cref="SyncPlan.ExcludedItems"/>＝警告と一緒に積む。項目そのもので引く）は、選ばなかった項目
/// として扱う（残ってよい。列の変更は NULL 許容化だけを外して型の変更を残すことがあるので、残ってよいが選んだ項目のまま）。
/// 警告なしに計画から消えた項目は、選んだのに残った違反になる。選択できない案内項目（同期できない差分を知らせるだけ）は
/// 表明 2・2b・3 のどれでも差分として数えない。</item>
/// <item>選ばなかった項目は残っている。ただし、選んだ項目から必然的に消えるものは比べない＝
/// (a) 選んだ AddTable / DropTable の表に関わる項目（子・親として関わる外部キーを含む。外部キーの作り直しは作り直す前の外部キーの表も）
/// (b) 選んだ AddColumn / DropColumn の列に関わる項目（その列を含む一意制約・外部キー。主キーの変更は含めない＝
/// 主キーの列の削除は、その表の主キーの変更を選んだときだけ計画に残るので、選ばなかった主キーの変更は残っている）
/// (c) 選んだ項目がある表の列順の変更（再構築・並べ替えが列の並びを作り直すため）
/// (d) 選んだ主キーの変更の新しい主キー列の列定義の変更（主キー列は NOT NULL になる）
/// (e) 主キーと同じ列集合の一意制約を持てない方言で、選んだ主キーの変更の新しい主キーと同じ列集合の一意制約の削除。</item>
/// <item>DB 側の列の属性（型・NULL 許容・計算列か・主キーの構成と順序）は、選んだ項目が述べた変更以外は変わらない
/// （型＝選んだ AlterColumn が型の変更を述べている・NULL 許容＝選んだ AlterColumn が NULL 許容の変更を述べているか、
/// 選んだ主キーの変更の新しい主キー列・計算列か＝再構築の喪失の警告がその表に出ている・主キー＝選んだ主キーの変更）。</item>
/// <item>残った表の行数は変わらない。取込の警告の種類（種別と表）は増えない。残った列の NULL の行の数は変わらない
/// （表明 5b・<see cref="NullCountChanges"/>）。残った列の既定値の式は変わらない（表明 5c・<see cref="ColumnDefaultChanges"/>）。
/// 同期の前に発火できたトリガーは、同期の後も発火できる（表明 5d・<see cref="NewlyBrokenTriggers"/>）。
/// 同期の前後で読めるビューの出力の列は、元の列が残る限り同じ元の列を読む（表明 5f・<see cref="ShiftedViewColumns"/>）。
/// 前後の両方で主キーを持つ表の、主キーの名前は変わらない（表明 5h・<see cref="PrimaryKeyNameChanges"/>）。</item>
/// </list>
/// </remarks>
internal static class SyncPlanFuzzRunner
{
    /// <summary>予期しない例外を記録した違反の文の頭</summary>
    public const string SeedThrewPrefix = "seed threw:";

    /// <summary>静的な規則が失敗を予言したのにコミットした違反の文の頭</summary>
    public const string StaticRuleCommittedPrefix =
        "static rule predicted a failure but the sync committed:";

    /// <summary>静的な規則が予言し、実際に失敗した注</summary>
    public const string StaticRulePredictedNote = "static-rule-predicted";

    /// <summary>静的な規則が予言せず、実際に失敗した注</summary>
    public const string StaticRuleMissedNote = "static-rule-missed";

    /// <summary>静的な規則が D9（失敗の前に外して後ろで付け直す制約）を予言した注（実 DB で消失が出たかを添える）</summary>
    public const string StaticD9Note = "static-d9";

    /// <summary>
    /// 1 つの種を流す。生成器・ランナーの予期しない例外はその種の違反（<see cref="SeedThrewPrefix"/>）として記録し、
    /// ほかの種の結果を止めない（例外でテストごと止まると、それより前の種の違反が報告されずに隠れる）。取り消しは止める
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="seed">種</param>
    /// <param name="run">1 つの種を流す本体（普段は <see cref="RunAsync"/>）</param>
    /// <param name="scenarioId">決定的な行の Id（乱数の種なら null）</param>
    public static async Task<FuzzSeedOutcome> RunGuardedAsync(
        string dialect,
        int seed,
        Func<Task<FuzzSeedOutcome>> run,
        string? scenarioId = null
    )
    {
        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var outcome = new FuzzSeedOutcome
            {
                Seed = seed,
                Dialect = dialect,
                ScenarioId = scenarioId,
                Error = ex.ToString(),
            };
            outcome.Violations.Add(
                $"{SeedThrewPrefix} {ex.GetType().Name}: {FirstLine(ex.Message)}"
            );
            return outcome;
        }
    }

    /// <summary>
    /// コミットした同期の後に、残った差分の選べる項目を全部選んでもう一度同期し、結果の行（<c>committed</c> か <c>failed: {1 行目}</c>）・
    /// 計画の警告の種類・同期の後に残る差分の行を返す
    /// </summary>
    /// <param name="dialect">方言</param>
    /// <param name="outcome">1 回目の結果（コミットしたもの）</param>
    /// <param name="tableSchema">図のスキーマの名前（指定が無ければ null）</param>
    /// <param name="ct">取り消し</param>
    /// <remarks>「反映した後に、もう一度比べてください」と名指しした項目が、次の同期で本当に反映できるかを確かめる。</remarks>
    internal static async Task<IReadOnlyList<string>> SyncAgainAsync(
        SyncPlanFuzzDialect dialect,
        FuzzSeedOutcome outcome,
        string? tableSchema,
        CancellationToken ct
    )
    {
        var capabilities = dialect.Provider.GetSyncCapabilities(tableSchema);
        var items = outcome.AfterDiffItems!;

        foreach (var item in items)
        {
            item.IsSelected = item.IsSelectable;
        }

        var plan = new SyncPlanner().BuildPlan(
            items,
            capabilities,
            SyncPlanContext.FromImport(outcome.After!)
        );
        var result = await dialect
            .Provider.SyncExecutor.ExecuteAsync(
                dialect.Settings,
                dialect.Provider.SyncScriptBuilder.Build(plan),
                ct
            )
            .ConfigureAwait(false);
        var after = await ImportAsync(dialect, tableSchema, ct).ConfigureAwait(false);
        var (entities, relationships) = outcome.Target!.Value;
        var remaining = new SchemaDiffService().Compute(
            after.Entities,
            after.Relationships,
            entities,
            relationships,
            capabilities,
            after.AutoIncrementColumns
        );
        return
        [
            result.Committed ? "committed" : $"failed: {FirstLine(result.Error)}",
            .. plan.Warnings.Select(w => $"warning {w.Kind}({w.TableName})"),
            .. remaining.Items.Select(i => $"remains {i.Kind} {i.TableName}"),
        ];
    }

    /// <summary>1 つの種を流して結果を返す（表明の違反は <see cref="FuzzSeedOutcome.Violations"/> に入る）</summary>
    public static Task<FuzzSeedOutcome> RunAsync(
        SyncPlanFuzzDialect dialect,
        int seed,
        CancellationToken ct
    ) =>
        RunCaseAsync(
            dialect,
            SyncPlanFuzzGenerator.ForSeed(seed, dialect),
            new FuzzSeedOutcome { Seed = seed, Dialect = dialect.Name },
            ct
        );

    /// <summary>ケースの DB 側の図・データ・生の文から、実 DB を作り直す</summary>
    /// <param name="dialect">方言</param>
    /// <param name="generator">ケースの作り方</param>
    /// <param name="ct">取り消し</param>
    /// <returns>作った DB 側の図</returns>
    internal static async Task<FuzzLiveSchema> PrepareLiveAsync(
        SyncPlanFuzzDialect dialect,
        ISyncPlanFuzzCase generator,
        CancellationToken ct
    )
    {
        var provider = dialect.Provider;
        var tableSchema = generator.TableSchema;

        await dialect.ResetAsync(ct).ConfigureAwait(false);
        var liveSchema = generator.BuildLive();
        liveSchema.Diagram.TargetDbms = provider.Name;
        liveSchema.Diagram.TableSchema = tableSchema;

        foreach (var admin in liveSchema.AdminStatements)
        {
            await dialect.ExecuteAdminAsync(admin, ct).ConfigureAwait(false);
        }

        if (liveSchema.PrepareStatements.Count > 0)
        {
            await dialect
                .ExecuteSetupAsync(
                    string.Join(Environment.NewLine, liveSchema.PrepareStatements),
                    ct
                )
                .ConfigureAwait(false);
        }

        // 表の無い図（期待の行の実 DB の段で、DB を生の SQL だけで作る行）は DDL を流さない
        if (liveSchema.Diagram.Entities.Count > 0)
        {
            await dialect
                .ExecuteSetupAsync(provider.DdlGenerator.Build(liveSchema.Diagram), ct)
                .ConfigureAwait(false);
        }

        var setup = liveSchema
            .InsertStatements.Concat(liveSchema.ComputedColumnStatements)
            .Concat(liveSchema.ColumnDefaultStatements)
            .ToList();

        if (setup.Count > 0)
        {
            await dialect
                .ExecuteSetupAsync(string.Join(Environment.NewLine, setup), ct)
                .ConfigureAwait(false);
        }

        foreach (var raw in liveSchema.RawStatements)
        {
            await dialect.ExecuteRawAsync(raw, ct).ConfigureAwait(false);
        }

        return liveSchema;
    }

    /// <summary>
    /// 1 つのケース（乱数の種か決定的な行）を流して結果を返す（表明の違反は <see cref="FuzzSeedOutcome.Violations"/> に入る）
    /// </summary>
    /// <param name="dialect">方言</param>
    /// <param name="generator">ケースの作り方</param>
    /// <param name="outcome">結果を書き込む先（種・方言・行の Id を入れて渡す）</param>
    /// <param name="ct">取り消し</param>
    public static async Task<FuzzSeedOutcome> RunCaseAsync(
        SyncPlanFuzzDialect dialect,
        ISyncPlanFuzzCase generator,
        FuzzSeedOutcome outcome,
        CancellationToken ct
    )
    {
        var provider = dialect.Provider;
        var tableSchema = generator.TableSchema;
        var capabilities = provider.GetSyncCapabilities(tableSchema);

        var liveSchema = await PrepareLiveAsync(dialect, generator, ct).ConfigureAwait(false);

        // 表明 5d の同期の前の状態（もとから発火できないトリガーは数えない）
        var brokenTriggersBefore = dialect.BrokenTriggers();

        // 表明 5f の同期の前の状態（ビューの出力の列ごとの元の列）
        var viewOriginsBefore = dialect.ViewColumnOrigins();
        var importFrom = generator.ImportConnectionString(dialect);
        var before = await ImportAsync(dialect, tableSchema, ct, importFrom).ConfigureAwait(false);
        outcome.Before = before;
        outcome.Violations.AddRange(ForeignKeysWithoutBinding(dialect.Name, before));
        await generator.OnImportedAsync(dialect, before, ct).ConfigureAwait(false);
        var beforeRows = await ProfileRowsAsync(dialect, before, tableSchema, ct)
            .ConfigureAwait(false);

        // 目標の図＝DB の図を新しい Guid 空間へ写したものに変更を加える（GUI と同じく live と別の ID）
        var (targetEntities, targetRelationships) = CloneWithFreshIds(before);
        generator.Mutate(targetEntities, targetRelationships, liveSchema);
        outcome.Mutations.AddRange(generator.Mutations);
        outcome.Shapes.UnionWith(liveSchema.Shapes);

        var diff = new SchemaDiffService().Compute(
            before.Entities,
            before.Relationships,
            targetEntities,
            targetRelationships,
            capabilities,
            before.AutoIncrementColumns
        );
        // 同期の画面と同じく、差分を作った直後に初めの選択を当てる
        InitialSelection.Apply(diff.Items, capabilities, SyncPlanContext.FromImport(before));
        outcome.Selection = generator.Select(diff.Items);
        outcome.DiffItems = diff.Items;
        var selected = diff.Items.Where(i => i.IsSelected).ToList();
        var unselected = diff.Items.Where(i => !i.IsSelected).ToList();
        outcome.Selected.AddRange(selected.Select(i => $"{i.Kind}: {i.Description}"));
        outcome.Unselected.AddRange(unselected.Select(i => $"{i.Kind}: {i.Description}"));
        outcome.Shapes.UnionWith(SelectionShapes(before, selected));
        outcome.Shapes.UnionWith(ExclusionChainShapes(liveSchema, selected));

        SyncPlan plan;

        try
        {
            // 同期の画面と同じ写し方で取込の結果から計画の入力を作る（写す項目を画面と割らない）
            plan = new SyncPlanner().BuildPlan(
                diff.Items,
                capabilities,
                SyncPlanContext.FromImport(before)
            );
            outcome.Script = provider.SyncScriptBuilder.Build(plan);
        }
        catch (Exception ex)
        {
            outcome.Violations.Add($"planning threw: {ex.GetType().Name}: {ex.Message}");
            return outcome;
        }

        outcome.Plan = plan;
        outcome.Warnings.AddRange(plan.Warnings.Select(w => $"{w.Kind}({w.TableName})"));

        // 先回りの並びの表明（作り直す表を計画する方言だけ。判定器を持つ実 SQLite の取込で集合が求められる）
        if (dialect.PlansTableRebuilds)
        {
            var (projectionProblems, projections) = ProjectedRebuildProblems(
                diff.Items,
                capabilities,
                SyncPlanContext.FromImport(before)
            );
            outcome.Violations.AddRange(projectionProblems);
            outcome.LiveDependentProjections = projections;
        }

        // 計画が名指しして外した項目（SyncPlan.ExcludedItems＝外す箇所は警告と一緒に積む）は、選ばなかった項目として扱う
        // （警告が出ているので残ってよい）。警告なしに計画から消えた項目は従来どおり「選んだのに残った」違反になる。列の変更は
        // NULL 許容化だけを外して型の変更を残すことがあるので、残ってよい側にだけ入れる（型の変更は選んだ変更として表明 4 で見る）
        var plannedKeys = plan
            .Sections.SelectMany(s => s.Items)
            .Concat(plan.Rebuilds.SelectMany(r => r.SourceItems))
            .Concat(plan.Reorders.SelectMany(r => r.SourceItems))
            .SelectMany(i => Keys(i, capabilities))
            .ToHashSet();
        var allowedToRemain = selected
            .Where(i => plan.ExcludedItems.Contains(i, ReferenceEqualityComparer.Instance))
            .ToHashSet();
        var excluded = allowedToRemain
            .Where(i => !Keys(i, capabilities).Any(plannedKeys.Contains))
            .ToList();
        selected = [.. selected.Except(excluded)];
        unselected = [.. unselected, .. excluded];

        // 静的な規則（SyncPlanStaticRules）を取り込んだ DB の図と実際の計画に当てる（規則の正しさの突き合わせ）
        var staticVerdict = SyncPlanStaticRules.Evaluate(
            dialect.Name,
            tableSchema,
            before.Entities,
            before.Relationships,
            selected,
            plan,
            capabilities,
            liveSchema.DataFailures,
            before.ColumnDefaults,
            before.ColumnByteLengths,
            before.ForeignKeyBindings,
            liveSchema.UnimportedIndexes,
            SyncPlanContext.FromImport(before).UnmodeledConstraintNames,
            before.VirtualGeneratedColumns,
            notices: SyncDetachNoticeText.Of(plan, before, capabilities)
        );

        // 静的な規則のうち DB に依らない規則（警告の正しさ W1・W2・残る一意制約の外しすぎ W4・外部キーの改名の片方だけの残り W7・作り直す一意性の消失 W8・前寄せ M1・M2・新しい外部キーの追加と付け直しの並び）の違反は、実 DB の
        // 結果にも加える（DB の断る文の並びの違反は実 DB の表明 1・1b が見るので加えない）
        outcome.Violations.AddRange(
            staticVerdict.Violations.Where(v =>
                v.StartsWith(SyncPlanStaticRules.W1Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.W2Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.W4Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.W7Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.W8Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.M1Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.M2Prefix, StringComparison.Ordinal)
                || v.StartsWith(SyncPlanStaticRules.D9OrderPrefix, StringComparison.Ordinal)
            )
        );

        // 既定のスキーマの表を修飾なしで指す文（規則 Q1）は、総当たりの DB の既定のスキーマでは結果に出ないので、スクリプトで見る
        outcome.Violations.AddRange(
            SyncPlanTableQualification.Problems(
                dialect.Name,
                outcome.Script,
                before.Entities,
                plan,
                tableSchema
            )
        );

        var result = await provider
            .SyncExecutor.ExecuteAsync(
                generator.ConnectionSettings(dialect),
                generator.ScriptToRun(outcome.Script),
                ct
            )
            .ConfigureAwait(false);
        outcome.Committed = result.Committed;
        outcome.Error = result.Error;

        // 突き合わせ：規則が DB の断る文を予言したのにコミットしたら、規則か計画の読み方が誤っている（違反にする）。
        // 予言せずに失敗した種は注として数えるだけ（規則が見ない失敗は多い）
        if (staticVerdict.PredictedFailure is { } predicted)
        {
            if (result.Committed)
            {
                outcome.Violations.Add($"{StaticRuleCommittedPrefix} {predicted}");
            }
            else
            {
                outcome.Notes.Add(StaticRulePredictedNote);
            }
        }
        else if (
            !result.Committed
            && capabilities.SupportsAlterColumn
            && capabilities.SupportsForeignKeyAlter
        )
        {
            // 再構築の方言（SQLite）は規則が文の並びを判定しないので数えない
            outcome.Notes.Add(StaticRuleMissedNote);
        }

        // 表明 1: 失敗するなら、事前に知らせている。文ごとに確定する方言は、断られたその文に独立の理由がある（SyncRefusalReasons）。まとめて
        // 巻き戻る方言は、名指しか警告がある（ケースが宣言した、既存の行で断られる文そのものの失敗は除く）
        if (!result.Committed)
        {
            var notices = SyncDetachNoticeText.Of(plan, before, capabilities);
            RefusalSource? refusal = capabilities.TransactionalDdl
                ? plan.Warnings.Count > 0 || plan.RefusedChanges.Count > 0
                    ? RefusalSource.Named
                    : IsDeclaredDataFailure(result, liveSchema.DataFailures, statementwise: false)
                        ? RefusalSource.Declared
                        : null
                : SyncRefusalReasons.SourceOf(
                    dialect.Name,
                    plan,
                    result,
                    notices.Count,
                    liveSchema.DataFailures,
                    before
                );

            if (refusal is null)
            {
                outcome.Violations.Add(
                    $"failed without a warning: {FirstLine(result.Error)}"
                        + (
                            capabilities.TransactionalDdl
                                ? string.Empty
                                : $" [{SyncRefusalReasons.KindOf(SyncRefusalReasons.FailedStatement(result))}]"
                        )
                );
            }
            else
            {
                outcome.Notes.Add($"{RefusalNote}:{refusal}");
            }

            // 表明 1b: 失敗しても、制約は消えてよい理由のあるものだけが消えている（DDL を暗黙コミットする方言の部分適用で
            // 外部キー・一意制約・主キーが消えたまま残る形）。規則は FailedSyncConstraintLosses
            var failedState = await ImportAsync(dialect, tableSchema, ct, importFrom)
                .ConfigureAwait(false);
            outcome.After = failedState;
            var (losses, notes) = FailedSyncConstraintLosses(
                before,
                failedState,
                selected,
                plan,
                capabilities,
                result,
                SyncDetachNoticeText.KeysOf(notices),
                // 計画が前もって分かる断り（静的な規則が、測った事実だけから予言する）なら、断られる文を先頭へ移すか、制約を外さずに済ませる
                // べきなので、知らせていても消えてはいけない。取り込まない索引が支えうるキーの削除（R3）は計画が言い切れず、行のデータの
                // 予言（R10）は計画が前もって言わない
                refusalIsForeseeable: refusal == RefusalSource.Named
                    && staticVerdict.PredictedFailure is { } foreseen
                    && !foreseen.Contains(": R3: ", StringComparison.Ordinal)
                    && !foreseen.Contains(": R10: ", StringComparison.Ordinal)
            );
            outcome.Violations.AddRange(losses);
            outcome.Notes.AddRange(notes);

            // 表明 1c: 暗黙コミットの方言で、前寄せした列の変更の列の型は同期の前のまま（前寄せは必ず断られる文を先頭へ移して何も
            // 変えずに失敗させる。前寄せした文が通って後ろの文が断られたら、前寄せした列だけが変わる）。失敗を予告する警告が型の
            // 食い違い（ForeignKeyColumnTypeMismatch）だけなら、選んだ列の変更の列の型もすべて同期の前のまま（警告の文言は「DB は
            // 変わりません」と約束する）。後者は、ケースが宣言したデータの失敗では掛けない。規則は TypeMismatchPromiseBroken
            if (!capabilities.TransactionalDdl)
            {
                outcome.Violations.AddRange(
                    TypeMismatchPromiseBroken(
                        before,
                        failedState,
                        selected,
                        plan,
                        capabilities,
                        dialect.Name,
                        IsDeclaredDataFailure(result, liveSchema.DataFailures, statementwise: true)
                    )
                );
            }

            // 表明 1d: DDL を全部取り消せる方言では、失敗した同期は DB を何も変えない
            if (capabilities.TransactionalDdl)
            {
                outcome.Violations.AddRange(
                    ChangesAfterRollback(before, failedState, capabilities)
                );
            }

            // 突き合わせ（D9）：静的な規則が「失敗の文より前に外し、後ろで付け直す制約」を予言したら、実 DB でも表明 1b の消失が
            // 出ているかを数える（測るだけ）
            if (
                staticVerdict.Violations.Any(v =>
                    v.StartsWith("static D9", StringComparison.Ordinal)
                )
            )
            {
                outcome.Notes.Add(
                    losses.Count > 0 ? $"{StaticD9Note}:observed" : $"{StaticD9Note}:not-observed"
                );
            }

            return outcome;
        }

        var after = await ImportAsync(dialect, tableSchema, ct, importFrom).ConfigureAwait(false);
        outcome.After = after;
        var afterRows = await ProfileRowsAsync(dialect, after, tableSchema, ct)
            .ConfigureAwait(false);
        var afterDiff = new SchemaDiffService().Compute(
            after.Entities,
            after.Relationships,
            targetEntities,
            targetRelationships,
            capabilities,
            after.AutoIncrementColumns
        );
        outcome.AfterDiffItems = afterDiff.Items;
        outcome.Target = (targetEntities, targetRelationships);
        // 選択できない案内項目（同期できない差分を知らせるだけ）は差分として数えない。
        // キーは件数で数える＝名前も参照アクションも同じ外部キーが 2 本ある表（SQLite）では同じキーの項目が 2 つ出て、
        // その片方だけを選ぶと 1 本だけ消えるのが正しい（集合で比べると「選んだ項目が残った」と区別できない）
        var afterCounts = CountKeys(afterDiff.Items.Where(i => i.IsSelectable), capabilities);
        outcome.AfterDiff.AddRange(
            afterDiff.Items.Select(i =>
                $"{i.Kind}: {i.Description} [{string.Join(" ", Keys(i, capabilities))}]"
            )
        );
        var beforeCounts = CountKeys(diff.Items.Where(i => i.IsSelectable), capabilities);

        // 表明 2: 選んだ項目は消えている（同じキーの項目は選んだ数だけ減っている）。取込が読まない表の項目は判定できない
        foreach (
            var (key, count) in CountKeys(
                selected.Where(i => !allowedToRemain.Contains(i) && !generator.IsOutsideImport(i)),
                capabilities
            )
        )
        {
            if (CountOf(afterCounts, key) > CountOf(beforeCounts, key) - count)
            {
                outcome.Violations.Add($"selected item remains: {key}");
            }
        }

        // 表明 2b: 同期の前には無かった差分が増えていない（変えていない外部キー・制約が巻き添えで消える形）
        // 例外: 列を足した表の列順の差分（足した列は末尾に付き、次の同期で列順の差分が出るのが仕様＝CLAUDE.md の列順同期）
        var addedColumnTables = selected
            .Where(s => s.Kind == SchemaDiffKind.AddColumn)
            .Select(s => $"{SchemaDiffKind.ReorderColumns}|{s.TableName.Trim().ToLowerInvariant()}")
            .ToHashSet();

        // 例外: 再構築が式を落として普通の列にした計算列（計画が TableRebuildDropsColumnAttribute で警告した表＝表明 4 の「計算列の
        // 印」と同じ扱い）の列の変更。差分は計算列かを DB の列で決めるので、図の計算列は普通の列として比べられる
        var rebuildWarnedTables = plan
            .Warnings.Where(w => w.Kind == SyncPlanWarningKind.TableRebuildDropsColumnAttribute)
            .Select(w => w.TableName.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        var computedLost = before
            .Entities.SelectMany(e =>
                e.Columns.Where(c => c.IsComputed)
                    .Select(c =>
                        (
                            Table: e.TableName.Trim().ToLowerInvariant(),
                            Column: c.Name.ToLowerInvariant()
                        )
                    )
            )
            .Where(c =>
                rebuildWarnedTables.Contains(c.Table)
                && after.Entities.Any(e =>
                    e.TableName.Trim().ToLowerInvariant() == c.Table
                    && e.Columns.Any(a => a.Name.ToLowerInvariant() == c.Column && !a.IsComputed)
                )
            )
            .Select(c => $"{SchemaDiffKind.AlterColumn}|{c.Table}|{c.Column}")
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (key, count) in afterCounts)
        {
            if (
                count > CountOf(beforeCounts, key)
                && !addedColumnTables.Contains(key)
                && !computedLost.Contains(key)
            )
            {
                outcome.Violations.Add($"new difference after sync: {key}");
            }
        }

        // 表明 3: 選ばなかった項目は残っている（選んだ項目から必然的に消えるものは除く）
        foreach (
            var (key, count) in CountKeys(
                unselected.Where(i =>
                    i.IsSelectable && !IsImpliedBySelection(i, selected, capabilities)
                ),
                capabilities
            )
        )
        {
            if (CountOf(afterCounts, key) < count)
            {
                outcome.Violations.Add($"unselected item was applied: {key}");
            }
        }

        // 表明 4: 列の属性は、選んだ項目が述べた変更以外は変わらない
        CheckColumnAttributes(before, after, selected, plan, capabilities, outcome);

        // 表明 5: 行数と取込の警告
        foreach (var (table, rows) in beforeRows)
        {
            if (afterRows.TryGetValue(table, out var rowsAfter) && rowsAfter.Rows != rows.Rows)
            {
                outcome.Violations.Add(
                    $"row count changed: {table} {rows.Rows} -> {rowsAfter.Rows}"
                );
            }
        }

        // 表明 5b: 残った列の NULL の数は変わらない
        outcome.Violations.AddRange(
            NullCountChanges(before, after, beforeRows, afterRows, selected)
        );

        // 表明 5c: 残った列の既定値の式は変わらない
        outcome.Violations.AddRange(ColumnDefaultChanges(before, after, selected, plan.Warnings));

        // 表明 5h: 前後の両方で主キーを持つ表の、主キーの名前は変わらない
        outcome.Violations.AddRange(PrimaryKeyNameChanges(before, after, selected));

        // 表明 5d: 同期の前に発火できたトリガーは、コミットした同期の後も発火できる
        outcome.Violations.AddRange(
            NewlyBrokenTriggers(brokenTriggersBefore, dialect.BrokenTriggers())
        );

        // 表明 5f: コミットした同期の後も、ビューの出力の列は同じ元の列を読む（元の列が残るとき）
        outcome.Violations.AddRange(
            ShiftedViewColumns(
                viewOriginsBefore,
                dialect.ViewColumnOrigins(),
                after
                    .Entities.SelectMany(t => t.Columns.Select(c => $"{t.TableName}.{c.Name}"))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase),
                plan.Warnings
            )
        );

        outcome.Violations.AddRange(
            NewImportWarnings(
                before.Warnings,
                after.Warnings.Where(w => !generator.IsOutsideImport(w)),
                selected,
                provider.TypeCatalog
            )
        );
        outcome.Violations.AddRange(LostImportWarnings(before, after, selected, plan.Warnings));
        outcome.Violations.AddRange(ForeignKeysWithoutBinding(dialect.Name, after));
        return outcome;
    }

    /// <summary>違反の文の頭（表明 5d の発火できなくなったトリガー）</summary>
    public const string BrokenTriggerPrefix =
        "trigger can no longer fire after the committed sync:";

    /// <summary>
    /// 表明 5d（発火できなくなったトリガー）：同期の前には発火できたのに、コミットした同期の後に発火できないトリガーを違反の文にする
    /// </summary>
    /// <remarks>
    /// テーブル再構築（SQLite）はトリガーの本文を検証しないので、消した列・表を参照するトリガーがあっても同期はコミットし、後で表へ
    /// 書いたときに初めて断られる。判定は方言（<see cref="SyncPlanFuzzDialect.BrokenTriggers"/>＝製品の実行器と同じ部品）に任せ、
    /// 判定を持たない方言（<see langword="null"/>）は比べない。消えたトリガー（表の削除で一緒に消えた）は数えない。
    /// </remarks>
    internal static IEnumerable<string> NewlyBrokenTriggers(
        IReadOnlySet<string>? before,
        IReadOnlySet<string>? after
    )
    {
        if (before is null || after is null)
        {
            return [];
        }

        return after
            .Where(name => !before.Contains(name))
            .Order(StringComparer.Ordinal)
            .Select(name => $"{BrokenTriggerPrefix} {name}");
    }

    /// <summary>違反の文の頭（表明 5f の別の列を読むようになったビューの出力の列）</summary>
    public const string ShiftedViewColumnPrefix =
        "view column reads another column after the committed sync:";

    /// <summary>
    /// 表明 5f（位置で読むビュー）：同期の前後の両方で読めるビューの、同期の前後の両方にある出力の列が、同期の前に読んだ元の列が同期の後も
    /// 残るのに、別の元の列を読むようになったら違反の文にする
    /// </summary>
    /// <param name="before">同期の前のビューの出力の列の名前と元の列（<see cref="SyncPlanFuzzDialect.ViewColumnOrigins"/>）</param>
    /// <param name="after">同期の後の同じもの</param>
    /// <param name="remainingColumns">同期の後に残る列（「表.列」・大文字小文字を区別しない）</param>
    /// <param name="warnings">計画の警告（位置で読む物として名指ししたビューは数えない）</param>
    /// <remarks>
    /// <para>
    /// 列の並びを書いた <c>SELECT *</c> のビューは列を位置で読むので、同期が列の数を変えずに残る列の位置を動かすと、読めるまま同じ名前の出力の列が
    /// 別の列を読む（エラーにならず、表明 1 も実行器の比較も拾わない）。名前で読むビューは元の列を保つ。
    /// </para>
    /// <para>
    /// 出力の列は位置でなく名前（大文字小文字を区別しない）と、同じ名前の中の何番目かで組む。列の並びの無い <c>SELECT *</c> のビューは読むたびに
    /// 表の今の列へ展開し直すので、出力の列の位置は表の列の並びに従って動くが、同じ名前の出力の列は同じ元の列を読む（位置で比べると、正しく動く
    /// ビューを違反に数える）。元の列が同期で消えた出力の列（名前の変更・削除）と、式の列（元の列が無い）と、片方にしか無い出力の列は比べない。
    /// 元の列を読めない方言（<see langword="null"/>）は比べない。
    /// </para>
    /// <para>
    /// トリガーの位置の書き込み（列の並びの無い <c>INSERT</c>・<c>INSERT … SELECT *</c>）は、発火させないと値の対応が分からないので
    /// この表明では判定しない（期待の行の表 J が位置の規則の名指しを照らす）。
    /// </para>
    /// </remarks>
    internal static IEnumerable<string> ShiftedViewColumns(
        IReadOnlyDictionary<string, IReadOnlyList<(string Name, string? Origin)>>? before,
        IReadOnlyDictionary<string, IReadOnlyList<(string Name, string? Origin)>>? after,
        IReadOnlySet<string> remainingColumns,
        IReadOnlyList<SyncPlanWarning> warnings
    )
    {
        if (before is null || after is null)
        {
            return [];
        }

        var named = warnings
            .Where(w => w.Kind == SyncPlanWarningKind.TableChangeShiftsPositionalDependent)
            .SelectMany(w => w.Detail.Split(", "))
            .ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();

        foreach (var (view, columnsBefore) in before.OrderBy(v => v.Key, StringComparer.Ordinal))
        {
            if (named.Contains(view) || !after.TryGetValue(view, out var columnsAfter))
            {
                continue;
            }

            var originsAfter = ByNameOccurrence(columnsAfter)
                .ToDictionary(column => column.Key, column => column.Origin);

            foreach (var (key, name, origin) in ByNameOccurrence(columnsBefore))
            {
                if (
                    origin is not null
                    && remainingColumns.Contains(origin)
                    && originsAfter.TryGetValue(key, out var originAfter)
                    && !string.Equals(origin, originAfter, StringComparison.OrdinalIgnoreCase)
                )
                {
                    violations.Add(
                        $"{ShiftedViewColumnPrefix} {view} column '{name}': {origin} -> {originAfter ?? "(expression)"}"
                    );
                }
            }
        }

        return violations;
    }

    /// <summary>ビューの出力の列に、名前（大文字小文字を区別しない）と同じ名前の中の何番目かの鍵を付ける（並びは出力の列の順）</summary>
    /// <param name="columns">出力の列の名前と元の列</param>
    private static List<(
        (string Name, int Occurrence) Key,
        string Name,
        string? Origin
    )> ByNameOccurrence(IReadOnlyList<(string Name, string? Origin)> columns)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var keyed = new List<((string Name, int Occurrence) Key, string Name, string? Origin)>();

        foreach (var (name, origin) in columns)
        {
            var occurrence = seen.GetValueOrDefault(name);
            seen[name] = occurrence + 1;
            keyed.Add(((name.ToUpperInvariant(), occurrence), name, origin));
        }

        return keyed;
    }

    /// <summary>違反の文の頭（先回りの並びの作り直す表の集合が、周が止まったときの作り直す表を含まない）</summary>
    public const string ProjectedRebuildPrefix = "projected rebuilt tables miss";

    /// <summary>
    /// 先回りの並びの表明：計画器が同じ入力で作った事実の、ビューの規則が先回りの並びから求めた作り直す表の集合
    /// （<c>AssessmentFacts.LiveDependentRebuildProjections</c>）のどれもが、除外の周が止まったときの状態の作り直す表を含むことを確かめ、
    /// 含まない集合を違反の文にする
    /// </summary>
    /// <param name="items">全差分項目</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="context">計画の入力（製品の計画と同じもの）</param>
    /// <returns>違反の文と、事実にあった集合の数（計画器が投げたら違反なし・0。投げる計画は関係 N4 が見る）</returns>
    /// <remarks>
    /// <para>
    /// ビューの規則は作り直す表を、今の並びにほかの規則を何も外れなくなるまで当てた先回りの並びから決める
    /// （<c>src/QuickER.Provider/CLAUDE.md</c>「除外の周」）。その作り直す表は最終の計画の作り直す表を含む、という主張を確かめる（先回りの並びの全体が
    /// 最終の計画の並びを含むとは限らないので、並びは比べない）。先回りの規則が写しの中で外しすぎると、先回りの集合が小さくなり、ビューの規則が本物の破損を
    /// 見逃して実行器の前後の比較で初めて巻き戻る。文章の根拠だけにしないため、比べる相手は製品と同じ関数で求めた止まった状態の
    /// 作り直す表（作り直す表の求め方そのものの正しさは別の守り）。
    /// </para>
    /// <para>
    /// 判定器を持つ実 SQLite の取込でだけ集合が求められる（網は判定器を持たない）。実 SQLite の期待の行の Fact が、集合を 1 つ以上
    /// 求めたこと（空振りしないこと）を確かめる。
    /// </para>
    /// </remarks>
    internal static (IReadOnlyList<string> Problems, int Projections) ProjectedRebuildProblems(
        IReadOnlyList<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities,
        SyncPlanContext context
    )
    {
        QuickER.Provider.Sync.StepPlannerResult planned;

        try
        {
            planned = QuickER.Provider.Sync.StepPlanner.Plan(
                [.. items.Where(i => i.IsSelected)],
                capabilities,
                context
            );
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ([], 0);
        }

        var facts = planned.Facts;

        if (facts.Live is null || facts.LiveDependentRebuildProjections.Count == 0)
        {
            return ([], 0);
        }

        var settled = QuickER.Provider.Sync.TableRebuilds.TableRebuildSynthesis.RebuiltTables(
            facts.Settled.ExpandedPostSync,
            facts.Live,
            capabilities
        );
        var problems = facts
            .LiveDependentRebuildProjections.Select(
                (projected, index) =>
                    (
                        Index: index,
                        Missing: settled
                            .Where(table => !projected.Contains(table))
                            .Order(StringComparer.Ordinal)
                            .ToList()
                    )
            )
            .Where(p => p.Missing.Count > 0)
            .Select(p =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ProjectedRebuildPrefix} (projection #{p.Index}): {string.Join(", ", p.Missing)}"
                )
            )
            .ToList();

        return (problems, facts.LiveDependentRebuildProjections.Count);
    }

    /// <summary>違反の文の頭（表明 5 の消えた取込警告）</summary>
    public const string LostImportWarningPrefix = "import warning lost:";

    /// <summary>結びの事実の無い外部キーの違反の文の頭</summary>
    public const string UnboundForeignKeyPrefix = "foreign key without binding:";

    /// <summary>
    /// Oracle の取込が図に入れた外部キーのうち、結び付いた親のキーの事実（<see cref="SchemaImportResult.ForeignKeyBindings"/>）が無いか、
    /// 事実の名指すキーが図の親の表に無いもの（ほかの方言では空）
    /// </summary>
    /// <remarks>
    /// 同期の計画は、事実の無い外部キーが外すキーに結んでいるとみなし、断られるとみなす文に数える。取込が事実を落とすと、断られるキーの
    /// 削除を先頭へ移さずに名指しで済ませ、通るキーの削除の前後を余分に名指しする。
    /// </remarks>
    internal static IEnumerable<string> ForeignKeysWithoutBinding(
        string dialect,
        SchemaImportResult imported
    )
    {
        if (dialect != DialectNames.Oracle)
        {
            yield break;
        }

        foreach (var relationship in imported.Relationships)
        {
            var child = imported.Entities.Single(e => e.Id == relationship.TargetEntityId);
            var parent = imported.Entities.Single(e => e.Id == relationship.SourceEntityId);
            var bindings = imported
                .ForeignKeyBindings.Where(b =>
                    b.ChildTableName == child.TableName
                    && b.ForeignKeyName == relationship.ConstraintName
                )
                .ToList();
            var resolved =
                bindings.Count == 1
                && (
                    bindings[0].BoundToPrimaryKey
                        ? parent.Columns.Any(c => c.IsPrimaryKey)
                        : parent.UniqueConstraints.Any(u =>
                            u.Name == bindings[0].UniqueConstraintName
                        )
                );

            if (!resolved)
            {
                yield return $"{UnboundForeignKeyPrefix} {child.TableName}.{relationship.ConstraintName} ({bindings.Count})";
            }
        }
    }

    /// <summary>
    /// 表明 5（新しい取込警告）：同期の後の取込警告のうち、同じ種別と表の警告が同期の前に無く、選んだ項目で説明できないものを違反の文にする
    /// </summary>
    /// <remarks>
    /// 説明できるのは 1 つだけ：図が採番の略記（<see cref="ITypeCatalog.IsAutoNumber"/>。PostgreSQL の <c>serial</c> など）で書いた列を、表の追加か
    /// 列の追加で作ったときの、その列の <see cref="SchemaImportWarningKind.AutoIncrementLost"/>。採番は図の綴りが求めた物で、図に採番の定義が
    /// 無いことを取込が知らせる。
    /// </remarks>
    /// <param name="before">同期の前の取込警告</param>
    /// <param name="after">同期の後の取込警告（取込の範囲の外の物を除く）</param>
    /// <param name="selected">選んだ差分の項目</param>
    /// <param name="catalog">方言の型カタログ</param>
    internal static IEnumerable<string> NewImportWarnings(
        IEnumerable<SchemaImportWarning> before,
        IEnumerable<SchemaImportWarning> after,
        IReadOnlyCollection<SchemaDiffItem> selected,
        ITypeCatalog catalog
    )
    {
        static string Key(SchemaImportWarning w) => $"{w.Kind}|{w.TableName.ToLowerInvariant()}";

        var known = before.Select(Key).ToHashSet(StringComparer.Ordinal);

        return after
            .Where(w => !known.Contains(Key(w)) && !IsRequestedAutoNumber(w))
            .Select(Key)
            .Distinct()
            .Select(key => $"new import warning: {key}");

        bool IsRequestedAutoNumber(SchemaImportWarning warning) =>
            warning.Kind == SchemaImportWarningKind.AutoIncrementLost
            && selected
                .Where(i => SchemaNames.AreSame(i.TableName, warning.TableName))
                .SelectMany(i =>
                    i.Kind switch
                    {
                        SchemaDiffKind.AddTable => i.Entity?.Columns ?? [],
                        SchemaDiffKind.AddColumn when i.Column is { } added => [added],
                        _ => Enumerable.Empty<Column>(),
                    }
                )
                .Any(c =>
                    SchemaNames.AreSame(c.Name, warning.Subject) && catalog.IsAutoNumber(c.DataType)
                );
    }

    /// <summary>
    /// 表明 5（消えた取込警告）：同期の前の取込警告のうち、選んだ項目で説明できないものが同期の後に消えていたら違反の文にする
    /// </summary>
    /// <remarks>
    /// <para>
    /// 取込が捨てた表の中の物（<see cref="SchemaImportWarningKinds.RebuildLosesTableContent"/> が真の種別＝図に無い列・外部キー）は、
    /// 同期の後の取込でも警告が残るはず。消えたなら、捨てた物そのものが DB から消えている（テーブル再構築が live の図から表を作り直して
    /// データごと消した形）。説明できるのは、その表の削除か、警告が名指しした列（Subject）の削除を選んだときと、無効化された主キー
    /// （<see cref="SchemaImportWarningKind.DisabledConstraintExcluded"/>）のある表の主キーの変更を選んだとき（変更が先に外す）と、
    /// 無効化された 1 列だけの制約の、その列の削除を選んだときだけ（DB が列と一緒に消す）。
    /// </para>
    /// <para>
    /// ほかの種別（列の属性・取込で補正した物など）は、その表に触れる選んだ項目があるか、作り直しで列の属性を落とすと計画が警告した
    /// （<see cref="SyncPlanWarningKind.TableRebuildDropsColumnAttribute"/>。暗黙の外し直しで作り直す表を含む）なら説明できるとみなす。
    /// </para>
    /// <para>
    /// 限界：外部キーの警告（範囲外・除外した表への外部キー）の Subject は外部キーの名前で列ではないので、その外部キーの子の列の削除を
    /// 選んで外部キーが正当に消えた形は説明できず、違反の文になる。生成器・期待の行はこの形（取込が捨てた外部キーの子の列の削除）を
    /// 作らないので今は起きない。作るときは、警告の外部キーの子の列を取込の結果から引いて説明に足す。
    /// </para>
    /// </remarks>
    internal static IEnumerable<string> LostImportWarnings(
        SchemaImportResult before,
        SchemaImportResult after,
        IReadOnlyCollection<SchemaDiffItem> selected,
        IReadOnlyCollection<SyncPlanWarning> planWarnings
    )
    {
        // 再構築で列の属性を落とすと計画が警告した表
        var attributeDroppedTables = planWarnings
            .Where(w => w.Kind == SyncPlanWarningKind.TableRebuildDropsColumnAttribute)
            .Select(w => w.TableName.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);

        var remaining = after
            .Warnings.Select(w =>
                $"{w.Kind}|{w.TableName.Trim().ToLowerInvariant()}|{w.Subject.Trim().ToLowerInvariant()}"
            )
            .ToHashSet(StringComparer.Ordinal);

        foreach (var warning in before.Warnings)
        {
            var table = warning.TableName.Trim().ToLowerInvariant();
            var subject = warning.Subject.Trim().ToLowerInvariant();

            if (remaining.Contains($"{warning.Kind}|{table}|{subject}"))
            {
                continue;
            }

            var tableItems = selected
                .Where(i => i.TableName.Trim().ToLowerInvariant() == table)
                .ToList();
            var explained = SchemaImportWarningKinds.RebuildLosesTableContent(warning.Kind)
                ? tableItems.Any(i =>
                    i.Kind == SchemaDiffKind.DropTable
                    || i.Kind == SchemaDiffKind.DropColumn
                        && i.ColumnName?.Trim().ToLowerInvariant() == subject
                    || i.Kind == SchemaDiffKind.AlterPrimaryKey
                        && warning.Kind == SchemaImportWarningKind.DisabledConstraintExcluded
                        && warning.Detail == "PRIMARY KEY"
                    || i.Kind == SchemaDiffKind.DropColumn
                        && warning.Kind == SchemaImportWarningKind.DisabledConstraintExcluded
                        && before.UnmodeledConstraints.Any(c =>
                            c.IsOn(warning.TableName)
                            && SchemaNames.AreSame(c.Name, warning.Subject)
                            && c.Columns is [var only]
                            && SchemaNames.AreSame(only, i.ColumnName)
                        )
                )
                : tableItems.Count > 0 || attributeDroppedTables.Contains(table);

            if (!explained)
            {
                yield return $"{LostImportWarningPrefix} {warning.Kind}({warning.TableName}: {warning.Subject}) disappeared without a selected item that removes it";
            }
        }
    }

    /// <summary>
    /// 失敗した実行の断られた文が、ケースが宣言した「既存の行で断られる文」（<see cref="FuzzLiveSchema.DataFailures"/>）のどれかか
    /// </summary>
    /// <param name="result">実行の結果</param>
    /// <param name="declared">ケースが宣言した文</param>
    /// <param name="statementwise">
    /// 文ごとに流す方言か（DDL を暗黙コミットする MySQL・Oracle）。真なら失敗したバッチの文で、偽ならエラー文で見る（SQL Server・
    /// PostgreSQL は失敗したバッチの文を持たず、SQLite は失敗したバッチがスクリプト全体なので、文では見分けられない）
    /// </param>
    /// <remarks>
    /// <para>
    /// 文で見るとき：文の形（外部キー・一意制約・主キーの追加、列の変更、列の追加）と、宣言の名前（外部キー・一意制約の名前、表と列の
    /// 名前）を含むこと（大文字小文字を無視・識別子として区切られた語）。MySQL の列の変更は動的 SQL（<c>SET @sql = …</c> →
    /// <c>PREPARE</c> → <c>EXECUTE</c>）で、断られるのは名前を持たない <c>EXECUTE</c> なので、その前の最後の <c>SET @sql</c> の文で見る。
    /// </para>
    /// <para>
    /// エラー文で見るとき：断られた理由の語（重複・NULL・長さ・式の依存）と、宣言の名前（一意制約・主キー・外部キーの名前、表と列の
    /// 名前）か、SQLite の再構築の表の列（<c>quicker_sync_rebuild_{表}.{列}</c>）を含むこと。PostgreSQL の式の依存のエラー文は名前を
    /// 持たないので、理由の語だけで見る。SQLite の外部キー違反は、違反した子の表がすべて宣言した追加の子の表であること。
    /// </para>
    /// <para>
    /// ほかの文の失敗まで表明 1 の外へ出さないため、文の形・理由の語と名前の両方で決める（規則表 <see cref="SyncPlanFuzzOracleTests"/>
    /// の自己検査の行が、名前だけが偶然一致する別の文の失敗を一致させないことも固定する）。
    /// </para>
    /// </remarks>
    internal static bool IsDeclaredDataFailure(
        SchemaSyncResult result,
        IReadOnlyCollection<FuzzDataFailure> declared,
        bool statementwise
    )
    {
        if (result.Committed || declared.Count == 0)
        {
            return false;
        }

        var failedIndex = result.Batches.FindIndex(b => !b.Success);
        var failed = failedIndex < 0 ? null : result.Batches[failedIndex];
        var statement = statementwise && failed is not null ? failed.Sql : string.Empty;
        var error = result.Error ?? failed?.Error ?? string.Empty;

        // MySQL の動的 SQL：名前を持つのは EXECUTE の前の最後の SET @sql の文
        if (
            statement.TrimStart().StartsWith("EXECUTE", StringComparison.OrdinalIgnoreCase)
            || statement.TrimStart().StartsWith("PREPARE", StringComparison.OrdinalIgnoreCase)
        )
        {
            statement =
                result
                    .Batches.Take(failedIndex)
                    .LastOrDefault(b =>
                        b.Sql.TrimStart().StartsWith("SET @sql", StringComparison.OrdinalIgnoreCase)
                    )
                    ?.Sql
                ?? statement;
        }

        // SQLite の実行器は再構築の後の外部キー違反を、違反した子の表の一覧で知らせる（文言は実行の UI カルチャの resx。表の一覧の
        // 前までを書式から取る＝英語の固定文だと ja-JP の実行で一致しない）
        var violationTables = QuickER
            .Provider.Resources.Strings.Sync_Error_SqliteForeignKeyViolation.Split("{0}")[0]
            .TrimEnd();

        if (error.Contains(violationTables, StringComparison.Ordinal))
        {
            var violated = error[
                (
                    error.IndexOf(violationTables, StringComparison.Ordinal)
                    + violationTables.Length
                )..
            ]
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            return violated.Length > 0
                && violated.All(t =>
                    declared.Any(d =>
                        d.Kind == FuzzDataFailureKind.AddForeignKey
                        && string.Equals(t, d.Table, StringComparison.OrdinalIgnoreCase)
                    )
                );
        }

        return declared.Any(d =>
            statement.Length > 0 ? MatchesStatement(d, statement) : MatchesError(d, error)
        );

        // 文の形と宣言の名前
        static bool MatchesStatement(FuzzDataFailure d, string statement) =>
            d.Kind switch
            {
                FuzzDataFailureKind.AddForeignKey => Mentions(statement, d.Name)
                    && Has(statement, "FOREIGN KEY"),
                FuzzDataFailureKind.AlterColumn or FuzzDataFailureKind.AlterComputedSource => !Has(
                    statement,
                    "FOREIGN KEY"
                )
                    && (Has(statement, "MODIFY") || Has(statement, "ALTER COLUMN"))
                    && Mentions(statement, d.Table)
                    && Mentions(statement, d.Name),
                FuzzDataFailureKind.AddUniqueConstraint => Has(statement, "UNIQUE")
                    && !Has(statement, "DROP")
                    && Mentions(statement, d.Name),
                FuzzDataFailureKind.AddPrimaryKey => System.Text.RegularExpressions.Regex.IsMatch(
                    statement,
                    @"\bADD\s+(CONSTRAINT\s+\S+\s+)?PRIMARY\s+KEY\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase
                        | System.Text.RegularExpressions.RegexOptions.CultureInvariant
                )
                    && !Has(statement, "DROP")
                    && Mentions(statement, d.Table),
                FuzzDataFailureKind.AddColumn => Has(statement, "ADD")
                    && !Has(statement, "CONSTRAINT")
                    && !Has(statement, "MODIFY")
                    && Mentions(statement, d.Table)
                    && Mentions(statement, d.Name),
                FuzzDataFailureKind.DropComputedSource => Has(statement, "DROP COLUMN")
                    && !Has(statement, "CONSTRAINT")
                    && Mentions(statement, d.Table)
                    && Mentions(statement, d.Name),
                _ => false,
            };

        // 断られた理由の語と宣言の名前（SQLite は再構築の表の列）
        static bool MatchesError(FuzzDataFailure d, string error) =>
            d.Kind switch
            {
                FuzzDataFailureKind.AddForeignKey => Mentions(error, d.Name),
                FuzzDataFailureKind.AddUniqueConstraint or FuzzDataFailureKind.AddPrimaryKey =>
                    IsDuplicate(error)
                        && (
                            Mentions(error, d.Name)
                            || d.Column is not null && Rebuilt(error, d.Table, d.Column)
                        ),
                FuzzDataFailureKind.AlterColumn or FuzzDataFailureKind.AddColumn => IsNullOrLength(
                    error
                )
                    && (
                        // ガードの失敗は NOT NULL の文言とガードの列の名前だけで見る（表と列の名前の語の照合は「.」を含む名前で別の列に
                        // 当たり、理由の語「null」はガードの一時表の名前にも含まれる）
                        IsGuard(error)
                            ? Has(error, "NOT NULL constraint failed")
                                && Guarded(error, d.Table, d.Name)
                            : Mentions(error, d.Table) && Mentions(error, d.Name)
                                || Rebuilt(error, d.Table, d.Name)
                    )
                    // 名前を持たないエラー文（PostgreSQL の長さ・SQLite の ADD COLUMN）は、その文の種類だけが出す文言で見る
                    || d.Kind == FuzzDataFailureKind.AlterColumn
                        && Has(error, "value too long for type")
                    || d.Kind == FuzzDataFailureKind.AddColumn
                        && Has(error, "Cannot add a NOT NULL column"),
                FuzzDataFailureKind.AlterComputedSource => Has(error, "used by a generated column")
                    || Has(error, "is dependent on column") && Mentions(error, d.Name),
                // SQL Server（5074）は「ALTER TABLE DROP COLUMN 列 failed」、PostgreSQL（2BP01）は「cannot drop column 列 of table 表」
                FuzzDataFailureKind.DropComputedSource => Has(error, "DROP COLUMN")
                    && Has(error, "is dependent on column")
                    && Mentions(error, d.Name)
                    || Has(error, "cannot drop column")
                        && Mentions(error, d.Name)
                        && Mentions(error, d.Table),
                _ => false,
            };

        static bool Has(string text, string word) =>
            text.Contains(word, StringComparison.OrdinalIgnoreCase);

        // 重複で断られた（SQL Server・PostgreSQL・SQLite の文言）
        static bool IsDuplicate(string error) =>
            Has(error, "duplicate")
            || Has(error, "could not create unique index")
            || Has(error, "UNIQUE constraint failed");

        // NULL を含む・値が長すぎる・行のある表で断られた（SQL Server・PostgreSQL・SQLite の文言）
        static bool IsNullOrLength(string error) =>
            Has(error, "null")
            || Has(error, "truncated")
            || Has(error, "too long")
            || Has(error, "non-empty");

        // SQLite の再構築の表の列（エラー文は「quicker_sync_rebuild_{表}.{列}」で名指しする）
        static bool Rebuilt(string error, string table, string column) =>
            Has(error, $"{SyncAuxiliaryNames.RebuildTable(table)}.{column}");

        // SQLite の rowid の別名へ写す列の NULL のガード（エラー文は「quicker_rowid_null_guard.{表}.{列}」で名指しする）
        static bool IsGuard(string error) =>
            Has(
                error,
                QuickER.Provider.Sqlite.SqliteSyncScriptBuilder.RowidAliasNullGuardTable + "."
            );

        // 名前に「.」を含んでも前から全体で照合し、後ろに名前の続き（英数字・下線・ドット）が来る形は別の列として断る
        static bool Guarded(string error, string table, string column) =>
            System.Text.RegularExpressions.Regex.IsMatch(
                error,
                System.Text.RegularExpressions.Regex.Escape(
                    $"{QuickER.Provider.Sqlite.SqliteSyncScriptBuilder.RowidAliasNullGuardTable}.{table}.{column}"
                ) + @"(?![\p{L}\p{Nd}_.])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            );

        // 識別子として名前を含む（引用符・括弧・空白・ドットで区切られた語として現れる）
        static bool Mentions(string text, string name) =>
            System.Text.RegularExpressions.Regex.IsMatch(
                text,
                $@"(?<![\p{{L}}\p{{Nd}}_]){System.Text.RegularExpressions.Regex.Escape(name)}(?![\p{{L}}\p{{Nd}}_])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            );
    }

    /// <summary>項目の照合キーを件数で数える</summary>
    private static Dictionary<string, int> CountKeys(
        IEnumerable<SchemaDiffItem> items,
        SyncDialectCapabilities capabilities
    )
    {
        var counts = new Dictionary<string, int>();

        foreach (var key in items.SelectMany(i => Keys(i, capabilities)))
        {
            counts[key] = CountOf(counts, key) + 1;
        }

        return counts;
    }

    /// <summary>キーの件数（無ければ 0）</summary>
    private static int CountOf(Dictionary<string, int> counts, string key) =>
        counts.TryGetValue(key, out var count) ? count : 0;

    /// <summary>一意制約の追加・削除の照合キー（列集合＝大文字小文字・順序を無視）</summary>
    private static string UniqueConstraintKey(
        SchemaDiffKind kind,
        string table,
        IEnumerable<string> columns
    ) =>
        $"{kind}|{table}|"
        + string.Join(",", columns.Select(c => c.ToLowerInvariant()).Order(StringComparer.Ordinal));

    /// <summary>差分項目の照合キー（大文字小文字を無視・外部キーは追加側 + と削除側 - に分ける）</summary>
    internal static IEnumerable<string> Keys(
        SchemaDiffItem item,
        SyncDialectCapabilities capabilities
    )
    {
        var table = item.TableName.Trim().ToLowerInvariant();
        var column = item.ColumnName?.Trim().ToLowerInvariant();

        switch (item.Kind)
        {
            case SchemaDiffKind.AddColumn
            or SchemaDiffKind.DropColumn
            or SchemaDiffKind.AlterColumn
            or SchemaDiffKind.SetColumnDescription:
                yield return $"{item.Kind}|{table}|{column}";
                break;
            case SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.DropUniqueConstraint:
                yield return UniqueConstraintKey(item.Kind, table, item.UniqueConstraintColumns);
                break;
            case SchemaDiffKind.AlterUniqueConstraint:
                yield return UniqueConstraintKey(
                    SchemaDiffKind.AddUniqueConstraint,
                    table,
                    item.UniqueConstraintColumns
                );

                if (item.ReplacedUniqueConstraint is { } replacedUnique)
                {
                    yield return UniqueConstraintKey(
                        SchemaDiffKind.DropUniqueConstraint,
                        table,
                        replacedUnique.UniqueConstraintColumns
                    );
                }

                break;
            case SchemaDiffKind.AddForeignKey:
                yield return ForeignKeyKey("+", item, capabilities);
                break;
            case SchemaDiffKind.DropForeignKey:
                yield return ForeignKeyKey("-", item, capabilities);
                break;
            case SchemaDiffKind.AlterForeignKey:
                yield return ForeignKeyKey("+", item, capabilities);

                if (item.ReplacedForeignKey is { } replaced)
                {
                    yield return ForeignKeyKey("-", replaced, capabilities);
                }

                break;
            default:
                yield return $"{item.Kind}|{table}";
                break;
        }
    }

    /// <summary>
    /// 外部キーの列ペアの対応の集合の文（「親の列&gt;子の列」の組を並べ替えて連ねる）。製品の差分は複合外部キーの列ペアを並びを見ずに
    /// 比べ、参照先のキーの並びを要する方言は付け直しをキーの並びにする（CLAUDE.md）ので、キーは並びでなく対応の集合で比べる。
    /// 親の列の集合と子の列の集合を別々に比べると対応の取り違えを見逃すので、組のまま並べ替える
    /// </summary>
    internal static string PairSetText(IEnumerable<(string Parent, string Child)> pairs) =>
        string.Join(
            ",",
            pairs
                .Select(p => $"{p.Parent.ToLowerInvariant()}>{p.Child.ToLowerInvariant()}")
                .Order(StringComparer.Ordinal)
        );

    private static string ForeignKeyKey(
        string side,
        SchemaDiffItem item,
        SyncDialectCapabilities capabilities
    )
    {
        var child = item.ChildEntity!.TableName.Trim();
        var parent = item.ParentEntity!.TableName.Trim();
        var pairs = PairSetText(
            item.ForeignKeyColumnPairs.Select(p => (p.ParentColumn, p.ChildColumn))
        );
        var name = capabilities.PersistsForeignKeyConstraintNames
            ? ConstraintNames
                .EffectiveForeignKey(
                    item.ForeignKeyName,
                    child,
                    parent,
                    capabilities.IdentifierLengthLimit
                )
                .ToLowerInvariant()
            : string.Empty;

        // 同じ列ペアに外部キーが 2 本ある図（名前を持たない SQLite）でも区別できるよう、参照アクションも含める
        var actions = item.Relationship is { } relationship
            ? $"{capabilities.EffectiveOnDelete(relationship.OnDelete)}/{capabilities.EffectiveOnUpdate(relationship.OnUpdate)}"
            : string.Empty;

        return $"FK{side}|{child.ToLowerInvariant()}|{parent.ToLowerInvariant()}|{pairs}|{name}|{actions}";
    }

    /// <summary>
    /// DB の制約（外部キー・一意制約・主キー）の照合キーの一覧（同じキーが 2 本ある外部キーも数えるため多重集合）
    /// </summary>
    private static List<string> ConstraintKeys(
        SchemaImportResult schema,
        SyncDialectCapabilities capabilities
    )
    {
        var keys = new List<string>();
        var names = ConstraintNames.ResolveForeignKeyNames(
            schema.Entities,
            schema.Relationships,
            capabilities.IdentifierLengthLimit
        );

        foreach (var relationship in schema.Relationships)
        {
            var parent = schema.Entities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
            var child = schema.Entities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

            if (
                parent is null
                || child is null
                || ForeignKeyColumnPairResolver.Resolve(relationship, parent, child)
                    is not { } pairs
            )
            {
                continue;
            }

            var name = capabilities.PersistsForeignKeyConstraintNames
                ? names[relationship].ToLowerInvariant()
                : string.Empty;
            keys.Add(
                $"FK|{child.TableName.Trim().ToLowerInvariant()}|{parent.TableName.Trim().ToLowerInvariant()}|"
                    + PairSetText(pairs.Select(p => (p.ParentColumn, p.ChildColumn)))
                    + $"|{name}|{capabilities.EffectiveOnDelete(relationship.OnDelete)}/{capabilities.EffectiveOnUpdate(relationship.OnUpdate)}"
            );
        }

        foreach (var entity in schema.Entities)
        {
            var table = entity.TableName.Trim().ToLowerInvariant();
            var key = entity.GetPrimaryKeyColumnsInOrder();

            if (key.Count > 0)
            {
                keys.Add(
                    $"PK|{table}|{string.Join(",", key.Select(c => c.Name.ToLowerInvariant()))}"
                );
            }

            foreach (var unique in entity.UniqueConstraints)
            {
                var columns = unique
                    .ColumnIds.Select(id => entity.Columns.FirstOrDefault(c => c.Id == id)?.Name)
                    .OfType<string>()
                    .Select(n => n.ToLowerInvariant())
                    .Order(StringComparer.Ordinal);
                keys.Add($"UQ|{table}|{string.Join(",", columns)}");
            }
        }

        return keys;
    }

    /// <summary>違反の文の頭（表明 1b）</summary>
    public const string ConstraintLostPrefix = "constraint lost after a failed sync:";

    /// <summary>作り直しを選んだ外部キーに、候補キーの警告の例外が重なった注</summary>
    public const string WarnedAlterForeignKeyNote = "warned-alter-foreign-key-exempt";

    /// <summary>流す前の知らせが名指しした制約の消失を受け入れた注</summary>
    public const string NoticedConstraintNote = "noticed-constraint-exempt";

    /// <summary>表明 1 の理由の出どころの注の頭</summary>
    public const string RefusalNote = "refusal";

    /// <summary>表明 1c の違反の頭（予告の警告が型の食い違いだけの失敗で、選んだ列の変更の列の型が変わった）</summary>
    public const string TypeMismatchPromisePrefix =
        "altered column changed although only a type mismatch warning predicted the failure:";

    /// <summary>表明 1c の違反の頭（失敗した実行で、前寄せした列の変更の列の型が変わった）</summary>
    public const string MovedFirstColumnChangedPrefix =
        "moved-first column changed although the sync failed:";

    /// <summary>
    /// 表明 1c：暗黙コミットの方言の失敗した実行で、前寄せした列の変更（<see cref="SyncPlan.MovedFirstCount"/> 個の先頭の文のうちの
    /// <see cref="QuickER.Provider.Sync.Steps.AlterColumnStep"/>）の列の型が同期の前のままか。失敗を予告する警告
    /// （<see cref="SyncPlanStaticRules.NonPredictingWarnings"/> 以外）がどれも <see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/> で、
    /// 失敗がケースの宣言したデータの失敗でなければ、選んだ列の変更の列の型もすべて同期の前のままか（変わった列を違反の文にする）
    /// </summary>
    /// <param name="before">同期の前に取り込んだ DB</param>
    /// <param name="failedState">失敗の後に取り込み直した DB</param>
    /// <param name="selected">選んだ項目（計画が外した項目は除いたもの）</param>
    /// <param name="plan">計画</param>
    /// <param name="capabilities">方言の能力（型は <see cref="SyncDialectCapabilities.AreSameType"/> で比べる）</param>
    /// <param name="dialect">方言名</param>
    /// <param name="declaredDataFailure">失敗がケースの宣言したデータの失敗か（真なら、予告の警告の約束の側は掛けない）</param>
    /// <remarks>
    /// <para>
    /// 前寄せは、残す外部キーに阻まれて必ず断られる文を先頭へ移し、何も変えずに失敗させる（src/QuickER.Provider/CLAUDE.md「外部キーの暗黙の
    /// 外し直し」）。前寄せした文が通って後ろの文が断られたら、前寄せは通る文を移したので、前寄せした列だけが変わったまま残る。この側は
    /// 警告の種類にもデータの失敗にも依らずに掛ける。予告の警告が型の食い違いだけの失敗に絞っていたため、空の列の警告と一緒に出る
    /// Oracle の前寄せ（4 回目の効果測定の 4PE2：Oracle が受ける子の小数の精度の変更を移した）を見ていなかった。
    /// </para>
    /// <para>
    /// 型の食い違いの警告は「外部キーが張られたままでは DB が型を変えられない列の変更は失敗します（DB は変わりません）」と約束する。前寄せが
    /// 通る文を移すと、断られる文の前に別の列の変更が確定する（3 回目の効果測定の PE1：MySQL の子の端の可変長の文字列を伸ばす変更）。
    /// 外した制約は名指しの警告があると表明 1b が受け入れるので、列の型で見る。ケースが宣言したデータの失敗は型の食い違いと関係なく
    /// 断られるので、この側は掛けない。
    /// </para>
    /// <para>
    /// 測っていない型の組（<see cref="SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes"/>）になる列の変更を前寄せした計画では、前寄せした側を
    /// 掛けない。DB が断るかは計画にも分からず、移した文が通って後ろの文が断られることがある（計画は、外す制約を流す前に知らせる）。
    /// </para>
    /// </remarks>
    internal static IEnumerable<string> TypeMismatchPromiseBroken(
        SchemaImportResult before,
        SchemaImportResult failedState,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        string dialect,
        bool declaredDataFailure = false
    )
    {
        var judged = new HashSet<string>(StringComparer.Ordinal);

        // 前寄せした列の変更（警告の種類とデータの失敗に依らない）
        foreach (
            var moved in plan
                .Steps.Take(plan.MovedFirstCount)
                .OfType<QuickER.Provider.Sync.Steps.AlterColumnStep>()
                .Where(step => !IsUnmeasured(step))
        )
        {
            if (
                judged.Add(
                    SchemaNames.Key(moved.TableName) + "|" + SchemaNames.Key(moved.Column.Name)
                ) && Changed(moved.TableName, moved.Column.Name) is { } change
            )
            {
                yield return $"{MovedFirstColumnChangedPrefix} {moved.TableName}.{moved.Column.Name} {change}";
            }
        }

        var predicting = plan
            .Warnings.Where(w => !SyncPlanStaticRules.NonPredictingWarnings.Contains(w.Kind))
            .ToList();

        if (
            declaredDataFailure
            || predicting.Count == 0
            || predicting.Any(w => w.Kind != SyncPlanWarningKind.ForeignKeyColumnTypeMismatch)
        )
        {
            yield break;
        }

        foreach (
            var item in selected.Where(i =>
                i.Kind == SchemaDiffKind.AlterColumn && i.ColumnName is not null
            )
        )
        {
            if (
                judged.Add(
                    SchemaNames.Key(item.TableName) + "|" + SchemaNames.Key(item.ColumnName!)
                ) && Changed(item.TableName, item.ColumnName!) is { } change
            )
            {
                yield return $"{TypeMismatchPromisePrefix} {item.TableName}.{item.ColumnName} {change}";
            }
        }

        // 外部キーの相手の端との型の組が、断るかを測っていない組になる変更か
        bool IsUnmeasured(QuickER.Provider.Sync.Steps.AlterColumnStep step)
        {
            var table = before.Entities.FirstOrDefault(e =>
                SchemaNames.AreSame(e.TableName, step.TableName)
            );
            var column = table?.Columns.FirstOrDefault(c =>
                SchemaNames.AreSame(c.Name, step.Column.Name)
            );
            var types = before
                .Entities.SelectMany(e => e.Columns)
                .ToDictionary(c => c.Id, c => c == column ? step.Column.DataType : c.DataType);

            return column is not null
                && before
                    .Relationships.SelectMany(r => r.ColumnPairs)
                    .Any(pair =>
                        (pair.SourceColumnId == column.Id || pair.TargetColumnId == column.Id)
                        && SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes(
                            dialect,
                            capabilities,
                            types[pair.TargetColumnId],
                            types[pair.SourceColumnId]
                        )
                    );
        }

        // 同期の前と後で型が変わっていれば「前 -> 後」（どちらかに列が無ければ null）
        string? Changed(string table, string column)
        {
            var beforeType = TypeOf(before, table, column);
            var afterType = TypeOf(failedState, table, column);

            return
                beforeType is not null
                && afterType is not null
                && !capabilities.AreSameType(beforeType, afterType)
                ? $"{beforeType} -> {afterType}"
                : null;
        }

        static string? TypeOf(SchemaImportResult state, string table, string column) =>
            state
                .Entities.FirstOrDefault(e => SchemaNames.AreSame(e.TableName, table))
                ?.Columns.FirstOrDefault(c => SchemaNames.AreSame(c.Name, column))
                ?.DataType;
    }

    /// <summary>
    /// 表明 1b：失敗した実行の後で取り込み直した DB について、同期の前にあった制約（外部キー・一意制約・主キー）のうち、
    /// 消えてよい理由の無いまま消えたものを違反の文にする
    /// </summary>
    /// <remarks>
    /// <para>制約ごとの規則（番号は違反の文に書く）：</para>
    /// <list type="number">
    ///   <item>その制約の削除（DropForeignKey・DropUniqueConstraint）を選んだ制約は、消えていてよい。</item>
    ///   <item>作り直し（AlterForeignKey・AlterUniqueConstraint）を選んだ制約は、旧か新の形のどちらかで残っている。残っている制約 1 本は、旧の形か新の形のどちらか 1 つにだけ数える（同じ列集合の一意制約の双子の片方が残るとき、その 1 本で双子の旧の形と作り直しの新の形の両方を満たさない）。主キーが置き換える一意制約（計画の警告
    ///   <see cref="SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey"/> が名指しした表・列集合）も作り直しとみなし、新しい形＝同じ列集合の
    ///   主キーが残っていればよい（警告の無い一意制約・列集合の違う主キーは数えない）。</item>
    ///   <item>主キーの変更を選んだ表の主キーは、旧か新の形のどちらかで残っている（目標が主キーなしなら、無いのも新の形）。</item>
    ///   <item>表・列の削除（DropTable・DropColumn）でしか消えてよい理由の無い制約は、その表・列が失敗の後の DB から
    ///   実際に消えているときだけ、消えていてよい。</item>
    ///   <item>それ以外の制約は残っている。</item>
    /// </list>
    /// <para>
    /// 例外は、付け直しが候補キーを証明できないと事前に警告した外部キーだけ（列の集合が合わない付け直しは、取り込んでいない
    /// 索引で通る構成があるので仕様として警告して実行する。並びだけの違いは計画が参照先のキーの並びへ並べ替えるので、警告の
    /// 対象にならない）。この例外が作り直しを選んだ外部キー（規則 2）に重なったものは、違反にせず
    /// <see cref="WarnedAlterForeignKeyNote"/> の注として数える（消えた理由＝失敗の文がその外部キー自身を名指ししたか
    /// 〔own-failure〕、別の失敗の巻き添えか〔collateral〕を添える）。P2-2 の夜間の MySQL 1,500 種で重なりは 7 種
    /// （172・358・708・719・764・1091・1301）で、すべて own-failure＝受け入れた部分適用の範囲なので、規則 2 は掛けない
    /// （扱いの見直しは修正 A のときに判断する）。
    /// </para>
    /// <para>
    /// 違反の文には、計画の警告がその制約の表を名指ししていたか（<c>warned</c>）と、失敗した文より前に成功した文が
    /// その制約の名前（外部キー）か表（それ以外）を DROP していたか（<c>dropped-before-failure</c>）を添える
    /// （部分適用で消えた形を、失敗すると前もって分かっている文が先に DROP を走らせた形＝4m-P6 と見分けるため）。
    /// </para>
    /// <para>
    /// もう 1 つの例外は、流す前の知らせ（<see cref="SyncDetachNoticeText"/>）が名指しした制約。知らせのとおりに外れたまま残ったので、違反にせず
    /// <see cref="NoticedConstraintNote"/> の注として数える。計画が前もって分かる断りで止まったときは受け入れない。その文は先頭へ移すか、
    /// 制約を外さずに済ませるべきで、知らせても文の並びの誤りは直らない。
    /// </para>
    /// </remarks>
    /// <param name="before">同期の前の DB</param>
    /// <param name="failedState">失敗の後に取り込み直した DB</param>
    /// <param name="selected">選んだ項目</param>
    /// <param name="plan">計画</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="result">失敗した実行の結果</param>
    /// <param name="noticed">流す前の知らせが名指しした制約（<see cref="SyncDetachNoticeText.KeysOf"/>）</param>
    /// <param name="refusalIsForeseeable">計画が前もって分かる断りで止まったか</param>
    internal static (List<string> Violations, List<string> Notes) FailedSyncConstraintLosses(
        SchemaImportResult before,
        SchemaImportResult failedState,
        IReadOnlyList<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        SchemaSyncResult result,
        IReadOnlySet<string> noticed,
        bool refusalIsForeseeable
    )
    {
        var violations = new List<string>();
        var notes = new List<string>();
        var remaining = ConstraintKeys(failedState, capabilities);

        // 失敗の後に在る制約の全部（消費の前）。主キーの置き換えの規則 2 と規則 3 は「その形が失敗の後に在るか」を問い、主キーは
        // 表に 1 つで双子を持たないので消費の後の残りと答えが変わらない。消費が要るのは一意制約の双子を数える規則 2 の新しい形だけ
        var remainingSet = remaining.ToHashSet(StringComparer.Ordinal);
        var warnedForeignKeys = plan
            .Warnings.Where(w =>
                w.Kind
                    is SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey
                        or SyncPlanWarningKind.ForeignKeyNotOnCandidateKey
            )
            .Select(w =>
                $"{w.TableName.Trim().ToLowerInvariant()}|{w.Detail.Trim().ToLowerInvariant()}"
            )
            .ToHashSet();
        var warnedTables = plan
            .Warnings.Select(w => w.TableName.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        var tablesAfter = failedState
            .Entities.Select(e => e.TableName.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        var columnsAfter = failedState
            .Entities.SelectMany(e =>
                e.Columns.Select(c =>
                    $"{e.TableName.Trim().ToLowerInvariant()}|{c.Name.ToLowerInvariant()}"
                )
            )
            .ToHashSet(StringComparer.Ordinal);
        var succeededSql = result.Batches.TakeWhile(b => b.Success).Select(b => b.Sql).ToList();

        // 主キーが置き換えると計画が名指しした一意制約（警告 UniqueConstraintReplacedByPrimaryKey の表と「名前 (列, …)」の列集合）
        var replacedUniques = plan
            .Warnings.Where(w => w.Kind == SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey)
            .Select(w =>
            {
                var open = w.Detail.LastIndexOf('(');
                var columns = w.Detail[(open + 1)..]
                    .TrimEnd(')')
                    .Split(
                        ',',
                        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                    )
                    .Select(c => c.ToLowerInvariant())
                    .Order(StringComparer.Ordinal);
                return $"UQ|{w.TableName.Trim().ToLowerInvariant()}|{string.Join(",", columns)}";
            })
            .ToHashSet(StringComparer.Ordinal);

        // 1 周目：残っている制約を消費する（同じキーの 2 本は 1 本ずつ）。残っていれば、どの規則でも違反にならない
        var lost = new List<string>();

        foreach (var key in ConstraintKeys(before, capabilities))
        {
            if (!remaining.Remove(key))
            {
                lost.Add(key);
            }
        }

        // 2 周目：消えた制約に規則を当てる。作り直しの新しい形（規則 2）は、1 周目で残りに数えなかった制約からだけ 1 本ずつ消費する
        // （同じ列集合の一意制約の双子の片方を名前の変わる作り直しで外すと、残った片方 1 本を旧の形と新の形の両方に数えない）
        var applied = new HashSet<SchemaDiffItem>();

        foreach (var key in lost)
        {
            var rule = RuleFor(key, selected, capabilities, remaining, applied, out var newForm);

            // 主キーが置き換える一意制約（計画の警告が名指しした表・列集合）は、作り直しと同じく新しい形＝同じ列集合の主キーで
            // 残っていればよい（規則 2）
            var replacedByPrimaryKey = rule == 5 && replacedUniques.Contains(key);

            if (replacedByPrimaryKey)
            {
                rule = 2;
            }

            var allowed = rule switch
            {
                1 => true,
                2 when replacedByPrimaryKey => remainingSet.Any(k =>
                    IsPrimaryKeyOnSameColumns(k, key)
                ),
                2 => newForm is not null && remaining.Remove(newForm),
                3 => newForm is not null
                    ? remainingSet.Contains(newForm)
                    : !remainingSet.Any(k =>
                        k.StartsWith(PrimaryKeyPrefix(key), StringComparison.Ordinal)
                    ),
                4 => RemovalApplied(key, selected, tablesAfter, columnsAfter),
                _ => false,
            };

            if (allowed)
            {
                continue;
            }

            if (!refusalIsForeseeable && IsNoticed(key))
            {
                notes.Add(NoticedConstraintNote);
                continue;
            }

            if (IsWarnedForeignKey(key))
            {
                if (rule == 2)
                {
                    // 消えた理由：失敗の文がその外部キー自身（警告を出した付け直し）を名指ししているか、別の失敗の巻き添えか
                    var name = key.Split('|')[4];
                    var cause =
                        name.Length == 0 ? "unnamed"
                        : result.Error?.Contains(name, StringComparison.OrdinalIgnoreCase) == true
                            ? "own-failure"
                        : "collateral";
                    notes.Add($"{WarnedAlterForeignKeyNote}:{cause}");
                }

                continue;
            }

            var parts = key.Split('|');
            // 名前の部分一致で見る（`t0_items` は `t0_items_ref` にも当たる）。違反の注記と既知の失敗の述語の補助なので、厳密には照合しない
            var dropTarget = parts[0] == "FK" && parts[4].Length > 0 ? parts[4] : parts[1];
            var dropped = succeededSql.Any(sql =>
                sql.Contains("DROP", StringComparison.OrdinalIgnoreCase)
                && sql.Contains(dropTarget, StringComparison.OrdinalIgnoreCase)
            );
            violations.Add(
                $"{ConstraintLostPrefix} {key} (rule {rule}; "
                    + $"warned={(warnedTables.Contains(parts[1]) ? "yes" : "no")}; "
                    + $"dropped-before-failure={(dropped ? "yes" : "no")})"
            );
        }

        return (violations, notes);

        // 流す前の知らせが名指しした制約か（外部キーは FK|子|親|列ペア|名前|参照アクション、主キーは PK|表|列、一意制約は UQ|表|列）
        bool IsNoticed(string key)
        {
            var parts = key.Split('|');
            return noticed.Contains(
                parts[0] switch
                {
                    "FK" => $"FK|{parts[1]}|{parts[4]}",
                    "PK" => $"PK|{parts[1]}",
                    _ => key,
                }
            );
        }

        // 外部キーのキー（FK|子|親|列ペア|名前|参照アクション）が、事前に警告した外部キーか
        bool IsWarnedForeignKey(string key)
        {
            var parts = key.Split('|');
            return parts[0] == "FK" && warnedForeignKeys.Contains($"{parts[1]}|{parts[4]}");
        }
    }

    /// <summary>主キーのキー（PK|表|列の並び）が、一意制約のキー（UQ|表|並べ替えた列）と同じ表・同じ列集合か</summary>
    private static bool IsPrimaryKeyOnSameColumns(string primaryKey, string uniqueKey)
    {
        var pk = primaryKey.Split('|');
        var uq = uniqueKey.Split('|');
        return pk[0] == "PK"
            && pk[1] == uq[1]
            && string.Join(",", pk[2].Split(',').Order(StringComparer.Ordinal)) == uq[2];
    }

    /// <summary>主キーのキー（PK|表|列）の、表までの頭</summary>
    private static string PrimaryKeyPrefix(string key) =>
        string.Join('|', key.Split('|').Take(2)) + "|";

    /// <summary>
    /// 制約の照合キーに当てる表明 1b の規則の番号（<see cref="FailedSyncConstraintLosses"/>）。作り直し・主キーの変更なら
    /// 新しい形のキー（主キーを外す変更なら null）を返す
    /// </summary>
    /// <param name="key">消えた制約の照合キー</param>
    /// <param name="selected">選んだ項目</param>
    /// <param name="capabilities">方言の宣言</param>
    /// <param name="remaining">失敗の後に残り、まだほかの制約に当てていない照合キー</param>
    /// <param name="applied">
    /// ほかの消えた制約に当てた、制約の削除と作り直しの項目（当てた項目を足す）。同じ列集合の一意制約の双子は照合キーが同じなので、1 つの
    /// 項目を 1 本にだけ当てる
    /// </param>
    /// <param name="newForm">作り直した後の照合キー</param>
    /// <remarks>当たる項目が 2 つ以上あれば、削除・新しい形が残っている作り直し・ほかの作り直しの順に当てる。</remarks>
    private static int RuleFor(
        string key,
        IReadOnlyList<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities,
        IReadOnlyCollection<string> remaining,
        HashSet<SchemaDiffItem> applied,
        out string? newForm
    )
    {
        newForm = null;
        SchemaDiffItem? rebuiltBy = null;
        var parts = key.Split('|');
        var candidates = selected
            .Where(i => !applied.Contains(i))
            .OrderBy(i =>
                i.Kind is SchemaDiffKind.DropUniqueConstraint or SchemaDiffKind.DropForeignKey
                    ? 0
                    : 1
            );

        foreach (var item in candidates)
        {
            string? form = null;
            var table = item.TableName.Trim().ToLowerInvariant();
            var keys = Keys(item, capabilities).ToList();

            switch (item.Kind)
            {
                case SchemaDiffKind.DropUniqueConstraint
                    when parts[0] == "UQ"
                        && keys.Contains($"DropUniqueConstraint|{parts[1]}|{parts[2]}"):
                case SchemaDiffKind.DropForeignKey
                    when parts[0] == "FK" && keys.Contains("FK-" + key[2..]):
                    applied.Add(item);
                    return 1;
                case SchemaDiffKind.AlterUniqueConstraint
                    when parts[0] == "UQ"
                        && keys.Contains($"DropUniqueConstraint|{parts[1]}|{parts[2]}"):
                    form =
                        "UQ|"
                        + keys.First(k =>
                            k.StartsWith("AddUniqueConstraint|", StringComparison.Ordinal)
                        )["AddUniqueConstraint|".Length..];
                    break;
                case SchemaDiffKind.AlterForeignKey
                    when parts[0] == "FK" && keys.Contains("FK-" + key[2..]):
                    form =
                        "FK" + keys.First(k => k.StartsWith("FK+", StringComparison.Ordinal))[3..];
                    break;
                case SchemaDiffKind.AlterPrimaryKey when parts[0] == "PK" && parts[1] == table:
                    var columns = item.Entity?.GetPrimaryKeyColumnsInOrder() ?? [];
                    newForm =
                        columns.Count == 0
                            ? null
                            : $"PK|{table}|{string.Join(",", columns.Select(c => c.Name.ToLowerInvariant()))}";
                    return 3;
            }

            if (
                form is not null
                && (rebuiltBy is null || !remaining.Contains(newForm!) && remaining.Contains(form))
            )
            {
                rebuiltBy = item;
                newForm = form;
            }
        }

        if (rebuiltBy is not null)
        {
            applied.Add(rebuiltBy);
            return 2;
        }

        return RemovalTargets(key, selected).Any() ? 4 : 5;
    }

    /// <summary>選んだ表・列の削除のうち、その制約の表・列に当たるもの（表＝「表」・列＝「表|列」）</summary>
    private static IEnumerable<string> RemovalTargets(
        string key,
        IReadOnlyList<SchemaDiffItem> selected
    )
    {
        var parts = key.Split('|');
        var tables = new HashSet<string> { parts[1] };
        var columns = new HashSet<string>();

        if (parts[0] == "FK")
        {
            tables.Add(parts[2]);

            foreach (var pair in parts[3].Split(','))
            {
                var ends = pair.Split('>');
                columns.Add($"{parts[2]}|{ends[0]}");
                columns.Add($"{parts[1]}|{ends[1]}");
            }
        }
        else
        {
            foreach (var column in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                columns.Add($"{parts[1]}|{column}");
            }
        }

        foreach (var item in selected)
        {
            var table = item.TableName.Trim().ToLowerInvariant();

            if (item.Kind == SchemaDiffKind.DropTable && tables.Contains(table))
            {
                yield return table;
            }
            else if (
                item.Kind == SchemaDiffKind.DropColumn
                && columns.Contains($"{table}|{item.ColumnName!.Trim().ToLowerInvariant()}")
            )
            {
                yield return $"{table}|{item.ColumnName!.Trim().ToLowerInvariant()}";
            }
        }
    }

    /// <summary>その制約に当たる選んだ表・列の削除が、失敗の後の DB で 1 つでも実際に消えているか</summary>
    private static bool RemovalApplied(
        string key,
        IReadOnlyList<SchemaDiffItem> selected,
        HashSet<string> tablesAfter,
        HashSet<string> columnsAfter
    ) =>
        RemovalTargets(key, selected)
            .Any(target =>
                target.Contains('|', StringComparison.Ordinal)
                    ? !columnsAfter.Contains(target)
                    : !tablesAfter.Contains(target)
            );

    /// <summary>
    /// 選び方の形（主キー・一意制約の構成列の削除を、それを前提にする変更を選ばずに選んだか・同じ列の並びの一意制約 2 つの
    /// 片方の削除と、その列の型の変更を一緒に選んだか）を返す（網も使う）
    /// </summary>
    internal static IEnumerable<string> SelectionShapes(
        SchemaImportResult before,
        List<SchemaDiffItem> selected
    )
    {
        foreach (var drop in selected.Where(i => i.Kind == SchemaDiffKind.DropColumn))
        {
            var table = before.Entities.FirstOrDefault(e =>
                e.TableName.Trim().Equals(drop.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            var column = table?.Columns.FirstOrDefault(c =>
                c.Name.Equals(drop.ColumnName, StringComparison.OrdinalIgnoreCase)
            );

            if (table is null || column is null)
            {
                continue;
            }

            if (
                column.IsPrimaryKey
                && !selected.Any(s =>
                    s.Kind == SchemaDiffKind.AlterPrimaryKey
                    && s.TableName.Trim()
                        .Equals(table.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                yield return FuzzShape.DropPrimaryKeyColumnAlone;
            }

            if (
                table.UniqueConstraints.Any(u => u.ColumnIds.Contains(column.Id))
                && !selected.Any(s =>
                    s.Kind == SchemaDiffKind.DropUniqueConstraint
                    && s.TableName.Trim()
                        .Equals(table.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
                    && s.UniqueConstraintColumns.Any(c =>
                        c.Equals(column.Name, StringComparison.OrdinalIgnoreCase)
                    )
                )
            )
            {
                yield return FuzzShape.DropUniqueMemberAlone;
            }
        }

        foreach (var drop in selected.Where(i => i.Kind == SchemaDiffKind.DropUniqueConstraint))
        {
            var table = before.Entities.FirstOrDefault(e =>
                e.TableName.Trim().Equals(drop.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            var members = drop.UniqueConstraintColumns.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var sameSet = table
                ?.UniqueConstraints.Select(u =>
                    u.ColumnIds.Select(id => table.Columns.FirstOrDefault(c => c.Id == id)?.Name)
                        .OfType<string>()
                        .ToHashSet(StringComparer.OrdinalIgnoreCase)
                )
                .Count(set => set.SetEquals(members));

            if (
                table is not null
                && sameSet >= 2
                && selected.Any(s =>
                    s.Kind == SchemaDiffKind.AlterColumn
                    && s.TableName.Trim()
                        .Equals(table.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
                    && members.Contains(s.ColumnName ?? string.Empty)
                )
            )
            {
                yield return FuzzShape.DropDuplicatedUniqueWithTypeChange;
            }
        }
    }

    /// <summary>
    /// 除外の連鎖が起きた形（ケースが宣言した <see cref="FuzzLiveSchema.ExclusionChains"/> のうち、宣言の項目を全部選び、選ばない項目を
    /// どれも選ばなかったもの）を返す（網も使う。計画の結果は見ない＝選び方と項目だけで決める）
    /// </summary>
    /// <param name="live">ケースの DB 側の図（目標の図の変更を加えた後）</param>
    /// <param name="selected">選んだ項目</param>
    internal static IEnumerable<string> ExclusionChainShapes(
        FuzzLiveSchema live,
        List<SchemaDiffItem> selected
    ) =>
        live
            .ExclusionChains.Where(chain =>
                chain.Selected.All(spec => selected.Any(item => Matches(item, spec)))
                && !chain.Unselected.Any(spec => selected.Any(item => Matches(item, spec)))
            )
            .Select(chain => chain.Shape);

    /// <summary>項目が除外の連鎖の項目に当たるか（種類・表・名前＝列・外部キー・一意制約のどれかの名前）</summary>
    private static bool Matches(SchemaDiffItem item, FuzzChainItem spec) =>
        item.Kind == spec.Kind
        && SchemaNames.AreSame(item.TableName, spec.Table)
        && (
            spec.Name is null
            || new[] { item.ColumnName, item.ForeignKeyName, item.UniqueConstraintName }.Any(name =>
                name is not null && SchemaNames.AreSame(name, spec.Name)
            )
        );

    /// <summary>選ばなかった項目が、選んだ項目から必然的に消えるものか（規則は <see cref="SyncPlanFuzzRunner"/> の remarks）</summary>
    private static bool IsImpliedBySelection(
        SchemaDiffItem item,
        List<SchemaDiffItem> selected,
        SyncDialectCapabilities capabilities
    )
    {
        var tables = TablesOf(item);
        var touchedTables = selected
            .Where(s => s.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.DropTable)
            .Select(s => s.TableName.Trim().ToLowerInvariant())
            .ToHashSet();

        if (tables.Any(touchedTables.Contains))
        {
            return true;
        }

        var touchedColumns = selected
            .Where(s => s.Kind is SchemaDiffKind.AddColumn or SchemaDiffKind.DropColumn)
            .Select(s =>
                $"{s.TableName.Trim().ToLowerInvariant()}|{s.ColumnName!.Trim().ToLowerInvariant()}"
            )
            .ToHashSet();

        if (ColumnsOf(item).Any(touchedColumns.Contains))
        {
            return true;
        }

        var table = item.TableName.Trim().ToLowerInvariant();

        // 主キーと同じ列集合の一意制約を持てない方言では、選んだ主キーの変更で主キーと同じ列集合になる一意制約は消える
        if (
            item.Kind == SchemaDiffKind.DropUniqueConstraint
            && !capabilities.SupportsUniqueConstraintOnPrimaryKey
            && selected.Any(s =>
                s.Kind == SchemaDiffKind.AlterPrimaryKey
                && s.TableName.Trim()
                    .Equals(item.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
                && s.Entity!.GetPrimaryKeyColumnsInOrder()
                    .Select(c => c.Name.Trim().ToLowerInvariant())
                    .ToHashSet()
                    .SetEquals(
                        item.UniqueConstraintColumns.Select(c => c.Trim().ToLowerInvariant())
                    )
            )
        )
        {
            return true;
        }

        if (
            item.Kind == SchemaDiffKind.ReorderColumns
            && selected.Any(s => TablesOf(s).Contains(table))
        )
        {
            return true;
        }

        if (item.Kind == SchemaDiffKind.AlterColumn)
        {
            foreach (var pk in selected.Where(s => s.Kind == SchemaDiffKind.AlterPrimaryKey))
            {
                if (
                    pk.TableName.Trim()
                        .Equals(item.TableName.Trim(), StringComparison.OrdinalIgnoreCase)
                    && pk.Entity!.Columns.Any(c =>
                        c.IsPrimaryKey
                        && c.Name.Equals(item.ColumnName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static HashSet<string> TablesOf(SchemaDiffItem item)
    {
        var tables = new HashSet<string> { item.TableName.Trim().ToLowerInvariant() };

        if (item.ChildEntity is { } child)
        {
            tables.Add(child.TableName.Trim().ToLowerInvariant());
        }

        if (item.ParentEntity is { } parent)
        {
            tables.Add(parent.TableName.Trim().ToLowerInvariant());
        }

        // 外部キーの作り直しは、作り直す前の外部キー（DB の定義）の表にも関わる
        if (item.ReplacedForeignKey is { } replaced)
        {
            tables.UnionWith(TablesOf(replaced));
        }

        return tables;
    }

    private static IEnumerable<string> ColumnsOf(SchemaDiffItem item)
    {
        var table = item.TableName.Trim().ToLowerInvariant();

        if (item.ColumnName is { } column)
        {
            yield return $"{table}|{column.Trim().ToLowerInvariant()}";
        }

        foreach (var c in item.UniqueConstraintColumns)
        {
            yield return $"{table}|{c.Trim().ToLowerInvariant()}";
        }

        foreach (var c in item.ReplacedUniqueConstraint?.UniqueConstraintColumns ?? [])
        {
            yield return $"{table}|{c.Trim().ToLowerInvariant()}";
        }

        if (item.ChildEntity is { } child && item.ParentEntity is { } parent)
        {
            foreach (var pair in item.ForeignKeyColumnPairs)
            {
                yield return $"{child.TableName.Trim().ToLowerInvariant()}|{pair.ChildColumn.Trim().ToLowerInvariant()}";
                yield return $"{parent.TableName.Trim().ToLowerInvariant()}|{pair.ParentColumn.Trim().ToLowerInvariant()}";
            }
        }

        // 外部キーの作り直しは、作り直す前の外部キー（DB の定義）の列にも関わる
        if (item.ReplacedForeignKey is { } replaced)
        {
            foreach (var replacedColumn in ColumnsOf(replaced))
            {
                yield return replacedColumn;
            }
        }
    }

    /// <summary>表明 4（列の属性は、選んだ項目が述べた変更以外は変わらない）</summary>
    private static void CheckColumnAttributes(
        SchemaImportResult before,
        SchemaImportResult after,
        List<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        FuzzSeedOutcome outcome
    )
    {
        var afterTables = after.Entities.ToDictionary(
            e => e.TableName.Trim(),
            StringComparer.OrdinalIgnoreCase
        );
        var rebuildWarned = plan
            .Warnings.Where(w => w.Kind == SyncPlanWarningKind.TableRebuildDropsColumnAttribute)
            .Select(w => w.TableName.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var oldTable in before.Entities)
        {
            if (!afterTables.TryGetValue(oldTable.TableName.Trim(), out var newTable))
            {
                continue;
            }

            var tableName = oldTable.TableName.Trim();
            var pkChange = selected.FirstOrDefault(s =>
                s.Kind == SchemaDiffKind.AlterPrimaryKey
                && s.TableName.Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase)
            );

            var oldKey = string.Join(
                ",",
                oldTable.GetPrimaryKeyColumnsInOrder().Select(c => c.Name.ToLowerInvariant())
            );
            var newKey = string.Join(
                ",",
                newTable.GetPrimaryKeyColumnsInOrder().Select(c => c.Name.ToLowerInvariant())
            );

            if (pkChange is null && oldKey != newKey)
            {
                outcome.Violations.Add(
                    $"primary key changed without selection: {tableName} ({oldKey}) -> ({newKey})"
                );
            }

            foreach (var oldColumn in oldTable.Columns)
            {
                var newColumn = newTable.Columns.FirstOrDefault(c =>
                    c.Name.Equals(oldColumn.Name, StringComparison.OrdinalIgnoreCase)
                );

                if (newColumn is null)
                {
                    continue;
                }

                var alter = selected.FirstOrDefault(s =>
                    s.Kind == SchemaDiffKind.AlterColumn
                    && s.TableName.Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        s.ColumnName,
                        oldColumn.Name,
                        StringComparison.OrdinalIgnoreCase
                    )
                );
                var where = $"{tableName}.{oldColumn.Name}";

                if (!capabilities.AreSameType(oldColumn.DataType, newColumn.DataType))
                {
                    var declared =
                        alter is not null
                        && !capabilities.AreSameType(
                            alter.OldColumn!.DataType,
                            alter.Column!.DataType
                        );

                    if (!declared)
                    {
                        outcome.Violations.Add(
                            $"type changed without selection: {where} {oldColumn.DataType} -> {newColumn.DataType}"
                        );
                    }
                }

                if (oldColumn.IsNullable != newColumn.IsNullable)
                {
                    var declaredByAlter =
                        alter is not null
                        // DB の列が計算列なら NULL 許容は運ばない（図だけが計算列なら普通の列の変更＝製品の差分と同じく DB の列で決める）
                        && !alter.OldColumn!.IsComputed
                        // 実効の値で比べる（図は主キーの列に NULL 許容の印を持てる＝印のまま比べると、主キーへ足した列の NOT NULL 化を
                        // 述べていないとみなす。静的な規則 U1 と同じ読み方）
                        && ColumnNullability.AllowsNull(alter.OldColumn)
                            != ColumnNullability.AllowsNull(alter.Column!);
                    var declaredByKey =
                        pkChange?.Entity!.Columns.Any(c =>
                            c.IsPrimaryKey
                            && c.Name.Equals(oldColumn.Name, StringComparison.OrdinalIgnoreCase)
                        ) == true
                        && !newColumn.IsNullable;

                    if (!declaredByAlter && !declaredByKey)
                    {
                        outcome.Violations.Add(
                            $"nullability changed without selection: {where} {oldColumn.IsNullable} -> {newColumn.IsNullable}"
                        );
                    }
                }

                if (
                    oldColumn.IsComputed != newColumn.IsComputed
                    && !rebuildWarned.Contains(tableName)
                )
                {
                    outcome.Violations.Add(
                        $"computed flag changed without a warning: {where} {oldColumn.IsComputed} -> {newColumn.IsComputed}"
                    );
                }
            }
        }
    }

    internal static async Task<SchemaImportResult> ImportAsync(
        SyncPlanFuzzDialect dialect,
        string? tableSchema,
        CancellationToken ct,
        string? connectionString = null
    ) =>
        await dialect
            .Provider.SchemaImporter.ImportAsync(
                connectionString ?? dialect.ImportConnectionString,
                tableSchema,
                DbCommands.DefaultTimeoutSeconds,
                ct
            )
            .ConfigureAwait(false);

    /// <summary>違反の文の頭（表明 5b の列の NULL の数）</summary>
    public const string NullCountChangedPrefix = "null count changed:";

    /// <summary>
    /// 表明 5b（残った列の NULL の数は変わらない）：コミットした同期の前後で、両方にある表の両方にある列（計算列を除く）の NULL の
    /// 行の数が違えば違反の文にする
    /// </summary>
    /// <remarks>
    /// 同期はどの方言でも値を書き換えない。型の変更も NULL を NULL のまま写し、NOT NULL 化は NULL があれば DB が断る。NULL の数が
    /// 変わるのは、値が黙って書き換わったとき（SQLite の再構築で rowid の別名になった列へ写した NULL が採番の値に変わる形）だけ。
    /// 型を変えた列も比べる（型の変更と同時に別名にする形を拾うため）。比べないのは、選んだ表の追加・削除の表（同じ名前で作り直すと
    /// 中身が別物になる）、選んだ列の追加・削除の列（同じ名前で足し直すと NULL で埋まる）、前後どちらかで計算列の列（値は式が決める）。
    /// </remarks>
    internal static IEnumerable<string> NullCountChanges(
        SchemaImportResult before,
        SchemaImportResult after,
        IReadOnlyDictionary<string, RowProfile> beforeRows,
        IReadOnlyDictionary<string, RowProfile> afterRows,
        IReadOnlyList<SchemaDiffItem> selected
    )
    {
        var rebuiltTables = selected
            .Where(i => i.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.DropTable)
            .Select(i => i.TableName.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var replacedColumns = selected
            .Where(i =>
                i.Kind is SchemaDiffKind.AddColumn or SchemaDiffKind.DropColumn
                && i.ColumnName is not null
            )
            .Select(i => (i.TableName.Trim(), i.ColumnName!.Trim()))
            .ToHashSet(TableColumnComparer.Instance);

        foreach (var entity in before.Entities)
        {
            var table = entity.TableName.Trim();
            var afterEntity = after.Entities.FirstOrDefault(e =>
                string.Equals(e.TableName.Trim(), table, StringComparison.OrdinalIgnoreCase)
            );

            if (
                afterEntity is null
                || rebuiltTables.Contains(table)
                || !beforeRows.TryGetValue(table, out var rowsBefore)
                || !afterRows.TryGetValue(table, out var rowsAfter)
            )
            {
                continue;
            }

            foreach (var column in entity.Columns.Where(c => !c.IsComputed))
            {
                var name = column.Name.Trim();
                var afterColumn = afterEntity.Columns.FirstOrDefault(c =>
                    string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)
                );

                if (
                    afterColumn is null
                    || afterColumn.IsComputed
                    || replacedColumns.Contains((table, name))
                    || !rowsBefore.Nulls.TryGetValue(name, out var nullsBefore)
                    || !rowsAfter.Nulls.TryGetValue(name, out var nullsAfter)
                    || nullsBefore == nullsAfter
                )
                {
                    continue;
                }

                yield return $"{NullCountChangedPrefix} {table}.{name} {nullsBefore} -> {nullsAfter}";
            }
        }
    }

    /// <summary>違反の文の頭（表明 1d の、取り消したはずの変更）</summary>
    public const string ChangedAfterRollbackPrefix = "failed sync changed the database:";

    /// <summary>
    /// 表明 1d（DDL を全部取り消せる方言では、失敗した同期は DB を何も変えない）：同期の前と失敗の後の取込の結果の差分と、列の既定値の違い
    /// </summary>
    internal static IEnumerable<string> ChangesAfterRollback(
        SchemaImportResult before,
        SchemaImportResult after,
        SyncDialectCapabilities capabilities
    ) =>
        new SchemaDiffService()
            .Compute(
                before.Entities,
                before.Relationships,
                after.Entities,
                after.Relationships,
                capabilities,
                before.AutoIncrementColumns
            )
            .Items.Select(i => $"{ChangedAfterRollbackPrefix} {i.Kind}: {i.Description}")
            .Concat(ColumnDefaultChanges(before, after, [], []));

    /// <summary>違反の文の頭（表明 5h の主キーの名前）</summary>
    public const string PrimaryKeyNameChangedPrefix = "primary key name changed:";

    /// <summary>
    /// 表明 5h（主キーの名前は変わらない）：コミットした同期の前後の両方で主キーを持つ表の、主キーの実際の名前
    /// （<see cref="SchemaImportResult.PrimaryKeyNames"/>）が綴りまで同じでなければ違反の文にする
    /// </summary>
    /// <remarks>
    /// 主キーの列を替えた表も比べる。比べないのは、選んだ表の追加・削除の表だけ。主キーが名前を持たない方言（MySQL・SQLite）は、取込が
    /// 名前を返さないので何も比べない。
    /// </remarks>
    internal static IEnumerable<string> PrimaryKeyNameChanges(
        SchemaImportResult before,
        SchemaImportResult after,
        IReadOnlyList<SchemaDiffItem> selected
    )
    {
        var replacedTables = selected
            .Where(i => i.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.DropTable)
            .Select(i => i.TableName.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return from old in before.PrimaryKeyNames
            where !replacedTables.Contains(old.Table.Trim())
            from now in after.PrimaryKeyNames
            where
                string.Equals(
                    now.Table.Trim(),
                    old.Table.Trim(),
                    StringComparison.OrdinalIgnoreCase
                ) && !string.Equals(now.Name, old.Name, StringComparison.Ordinal)
            select $"{PrimaryKeyNameChangedPrefix} {old.Table} {old.Name} -> {now.Name}";
    }

    /// <summary>違反の文の頭（表明 5c の列の既定値）</summary>
    public const string ColumnDefaultChangedPrefix = "column default changed:";

    /// <summary>
    /// 表明 5c（残った列の既定値の式は変わらない）：コミットした同期の前後で、両方にある表の両方にある列の、取込の既定値の式
    /// （<see cref="SchemaImportResult.ColumnDefaults"/>）が違えば違反の文にする（消えたか現れたかも含む）
    /// </summary>
    /// <remarks>
    /// 同期の列の変更は、図に無い既定値を実行時のカタログから読み直して保つ（<c>src/QuickER.Provider/CLAUDE.md</c>「列の変更が保つ属性」）。
    /// 型を変えた列も比べる。比べないのは、選んだ表の追加・削除の表と、選んだ列の追加・削除の列（表明 5b と同じ）と、計画が
    /// <see cref="SyncPlanWarningKind.TableRebuildDropsColumnAttribute"/> で名指しした表（SQLite の再構築は既定値を落とすと告げて進める）。
    /// </remarks>
    internal static IEnumerable<string> ColumnDefaultChanges(
        SchemaImportResult before,
        SchemaImportResult after,
        IReadOnlyList<SchemaDiffItem> selected,
        IReadOnlyList<SyncPlanWarning> warnings
    )
    {
        var skippedTables = selected
            .Where(i => i.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.DropTable)
            .Select(i => i.TableName.Trim())
            .Concat(
                warnings
                    .Where(w => w.Kind == SyncPlanWarningKind.TableRebuildDropsColumnAttribute)
                    .Select(w => w.TableName.Trim())
            )
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var replacedColumns = selected
            .Where(i =>
                i.Kind is SchemaDiffKind.AddColumn or SchemaDiffKind.DropColumn
                && i.ColumnName is not null
            )
            .Select(i => (i.TableName.Trim(), i.ColumnName!.Trim()))
            .ToHashSet(TableColumnComparer.Instance);
        var beforeDefaults = Defaults(before);
        var afterDefaults = Defaults(after);

        foreach (var entity in before.Entities)
        {
            var table = entity.TableName.Trim();
            var afterEntity = after.Entities.FirstOrDefault(e =>
                string.Equals(e.TableName.Trim(), table, StringComparison.OrdinalIgnoreCase)
            );

            if (afterEntity is null || skippedTables.Contains(table))
            {
                continue;
            }

            foreach (var column in entity.Columns)
            {
                var name = column.Name.Trim();

                if (
                    replacedColumns.Contains((table, name))
                    || !afterEntity.Columns.Any(c =>
                        string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                var expressionBefore = beforeDefaults.GetValueOrDefault((table, name));
                var expressionAfter = afterDefaults.GetValueOrDefault((table, name));

                if (!string.Equals(expressionBefore, expressionAfter, StringComparison.Ordinal))
                {
                    yield return $"{ColumnDefaultChangedPrefix} {table}.{name} {expressionBefore ?? "(none)"} -> {expressionAfter ?? "(none)"}";
                }
            }
        }

        static Dictionary<(string, string), string> Defaults(SchemaImportResult schema)
        {
            var defaults = new Dictionary<(string, string), string>(TableColumnComparer.Instance);

            foreach (var d in schema.ColumnDefaults)
            {
                defaults[(d.TableName.Trim(), d.ColumnName.Trim())] = d.Expression;
            }

            return defaults;
        }
    }

    /// <summary>表 1 つの行の数と、列ごとの NULL の行の数（表明 5・5b）</summary>
    internal sealed record RowProfile(long Rows, IReadOnlyDictionary<string, long> Nulls);

    /// <summary>（表, 列）の組を名前の大文字小文字に依らず比べる</summary>
    private sealed class TableColumnComparer : IEqualityComparer<(string Table, string Column)>
    {
        public static readonly TableColumnComparer Instance = new();

        public bool Equals((string Table, string Column) x, (string Table, string Column) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Table, y.Table)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Column, y.Column);

        public int GetHashCode((string Table, string Column) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Table),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Column)
            );
    }

    /// <summary>表ごとに行の数と列ごとの NULL の行の数を 1 つの問い合わせで数える（計算列も数えるが、表明 5b は比べない）</summary>
    private static async Task<Dictionary<string, RowProfile>> ProfileRowsAsync(
        SyncPlanFuzzDialect dialect,
        SchemaImportResult schema,
        string? tableSchema,
        CancellationToken ct
    )
    {
        var profiles = new Dictionary<string, RowProfile>(StringComparer.OrdinalIgnoreCase);
        await using var connection = dialect.CreateConnection();
        await connection.OpenAsync(ct).ConfigureAwait(false);

        foreach (var entity in schema.Entities)
        {
            var (table, columns) = await DatabaseSpellingsAsync(
                    connection,
                    dialect,
                    entity,
                    tableSchema,
                    ct
                )
                .ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            // NULL は IS NULL で数える（SQL Server の COUNT(列) は text・ntext・image を受けない）。行が 0 なら SUM は NULL
            command.CommandText =
                "SELECT COUNT(*)"
                + string.Concat(
                    columns.Select(c =>
                        $", SUM(CASE WHEN {dialect.Quote(c)} IS NULL THEN 1 ELSE 0 END)"
                    )
                )
                + $" FROM {TableReference(dialect, tableSchema, table)}";
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            await reader.ReadAsync(ct).ConfigureAwait(false);
            var rows = Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture);
            var nulls = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < columns.Count; i++)
            {
                nulls[columns[i].Trim()] = reader.IsDBNull(i + 1)
                    ? 0
                    : Convert.ToInt64(reader.GetValue(i + 1), CultureInfo.InvariantCulture);
            }

            profiles[entity.TableName.Trim()] = new RowProfile(rows, nulls);
        }

        return profiles;
    }

    /// <summary>
    /// 取り込んだ表と列の名前を DB の綴りへ戻す（モデルは前後の空白を除いた名前を持つので、前後に空白のある名前をそのまま引くと
    /// DB に無い表・列になる）。DB の列を <c>SELECT * … WHERE 1 = 0</c> の列名で読み、綴りまで同じ列、無ければ前後の空白を除くと
    /// 同じ列を選ぶ（どちらも無ければ図の名前のまま）
    /// </summary>
    /// <remarks>
    /// 表の綴りを探すのは、図の名前で引いて DB に断られたときだけ（<see cref="PaddedTableNameAsync"/>）。見つからなければ、断られた例外を
    /// そのまま投げる。戻した綴りは行数を数える文にだけ使い、同期スクリプトには使わない（製品が書いた名前の誤りを隠さない）。
    /// </remarks>
    private static async Task<(string Table, List<string> Columns)> DatabaseSpellingsAsync(
        DbConnection connection,
        SyncPlanFuzzDialect dialect,
        Entity entity,
        string? tableSchema,
        CancellationToken ct
    )
    {
        var table = entity.TableName;
        List<string> names;

        try
        {
            names = await ColumnNamesAsync(connection, dialect, tableSchema, table, ct)
                .ConfigureAwait(false);
        }
        catch (DbException)
        {
            if (
                await PaddedTableNameAsync(connection, dialect, table, ct).ConfigureAwait(false)
                is not { } padded
            )
            {
                throw;
            }

            table = padded;
            names = await ColumnNamesAsync(connection, dialect, tableSchema, table, ct)
                .ConfigureAwait(false);
        }

        List<string> columns =
        [
            .. entity.Columns.Select(c =>
                names.FirstOrDefault(n => string.Equals(n, c.Name, StringComparison.Ordinal))
                ?? names.FirstOrDefault(n =>
                    string.Equals(n.Trim(), c.Name, StringComparison.Ordinal)
                )
                ?? c.Name
            ),
        ];

        return (table, columns);
    }

    /// <summary>取り込んだ表を指す SQL の綴り（図のスキーマの指定があれば、修飾の無い表はそのスキーマの表）</summary>
    private static string TableReference(
        SyncPlanFuzzDialect dialect,
        string? tableSchema,
        string table
    ) =>
        tableSchema is null || table.Contains('.')
            ? dialect.QuoteTable(table)
            : $"{dialect.Quote(tableSchema)}.{dialect.Quote(table)}";

    /// <summary>DB の表の列名（行は読まない）</summary>
    private static async Task<List<string>> ColumnNamesAsync(
        DbConnection connection,
        SyncPlanFuzzDialect dialect,
        string? tableSchema,
        string table,
        CancellationToken ct
    )
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT * FROM {TableReference(dialect, tableSchema, table)} WHERE 1 = 0";
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

        return [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
    }

    /// <summary>前後の空白を除くと図の名前と同じになる、DB の表の名前（ちょうど 1 つ在るときだけ。ほかは <c>null</c>）</summary>
    /// <remarks>
    /// 接続の <c>Tables</c> のスキーマの一覧から読む。SQLite のプロバイダはこの一覧を持たないので、いつも <c>null</c> を返す。
    /// </remarks>
    private static async Task<string?> PaddedTableNameAsync(
        DbConnection connection,
        SyncPlanFuzzDialect dialect,
        string table,
        CancellationToken ct
    )
    {
        if (dialect.Name == DialectNames.Sqlite)
        {
            return null;
        }

        using var tables = await connection.GetSchemaAsync("Tables", ct).ConfigureAwait(false);
        var padded = tables
            .Rows.Cast<DataRow>()
            .Select(row => (string)row["TABLE_NAME"])
            .Where(name =>
                name != table && string.Equals(name.Trim(), table, StringComparison.Ordinal)
            )
            .ToList();

        return padded is [var only] ? only : null;
    }

    /// <summary>取り込んだ図を新しい Guid 空間へ写す（リレーションの列ペアも張り替える）</summary>
    internal static (List<Entity>, List<Relationship>) CloneWithFreshIds(SchemaImportResult live)
    {
        var entityIdMap = new Dictionary<Guid, Guid>();
        var columnIdMap = new Dictionary<Guid, Guid>();
        var entities = new List<Entity>();

        foreach (var entity in live.Entities)
        {
            var clone = entity.Clone(preserveId: false);
            entityIdMap[entity.Id] = clone.Id;

            for (var i = 0; i < entity.Columns.Count; i++)
            {
                columnIdMap[entity.Columns[i].Id] = clone.Columns[i].Id;
            }

            entities.Add(clone);
        }

        var relationships = live
            .Relationships.Select(r => new Relationship
            {
                SourceEntityId = entityIdMap[r.SourceEntityId],
                TargetEntityId = entityIdMap[r.TargetEntityId],
                Type = r.Type,
                ColumnPairs = [.. r.ColumnPairs.Select(p => p.Clone(columnIdMap))],
                ConstraintName = r.ConstraintName,
                OnDelete = r.OnDelete,
                OnUpdate = r.OnUpdate,
            })
            .ToList();

        return (entities, relationships);
    }

    private static string FirstLine(string? text) => text?.Split('\n', 2)[0].Trim() ?? string.Empty;
}
