using System.Collections.Generic;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.TableRebuilds;

namespace QuickER.Provider.Sync.Selection;

/// <summary>計画が選んだ項目を外す規則（<see cref="SelectionRule"/>）が読む、除外の周で変わらない文脈</summary>
/// <remarks>
/// <para>
/// 計画の選択の前半（<see cref="PlanSelection.PrepareSelection"/>）が、選んだ項目を外す段の前に 1 回だけ作り、すべての規則へ同じものを渡す。
/// 中身は作った後に変わらない。
/// </para>
/// <para>
/// 選んだ項目から決まり、周で変わる事実（同期後の主キー・残る制約など）は持たない。規則は周の状態（<see cref="SelectionState"/>）から読み、自分で
/// 求め直さない。周の前の選んだ項目から 1 回だけ決め、周で変えないもの（<see cref="ForeignKeyReplacements"/>・<see cref="PromisedKeys"/>）は持つ（先回りの並びも同じものを読む）。
/// </para>
/// </remarks>
internal sealed record SelectionContext
{
    /// <summary>
    /// 初めの選択の判定（<see cref="SelectionHolds"/>）が読む文脈。除外の周だけが読む材料（作り直さない表・置き換えの組・作るはずだった
    /// キー）は空
    /// </summary>
    /// <param name="capabilities">対象方言の同期の宣言</param>
    /// <param name="planContext">計画の入力</param>
    public static SelectionContext ForInitialSelection(
        SyncDialectCapabilities capabilities,
        SyncPlanContext planContext
    ) =>
        new()
        {
            Capabilities = capabilities,
            PlanContext = planContext,
            LiveSchema = LiveSchema.From(planContext),
            IsRebuildDialect = TableRebuildDialects.Requires(capabilities),
            ImportDiscardedTables = new Dictionary<string, IReadOnlyList<string>>(),
            RebuildBlockedTables = new Dictionary<string, IReadOnlyList<string>>(),
            ForeignKeyReplacements = [],
            PromisedKeys = new HashSet<KeyColumnsId>(),
        };

    /// <summary>対象方言の同期の宣言</summary>
    public required SyncDialectCapabilities Capabilities { get; init; }

    /// <summary>計画の入力（DB のビュー・トリガー・索引の判定などを読む。無ければ <c>null</c>）</summary>
    public required SyncPlanContext? PlanContext { get; init; }

    /// <summary>live の図（<see cref="LiveSchema.From"/> が作ったもの。計画の入力が無ければ <c>null</c>）</summary>
    public required LiveSchema? LiveSchema { get; init; }

    /// <summary>
    /// テーブル再構築の方言か（<see cref="SyncDialectCapabilities.SupportsAlterColumn"/> か
    /// <see cref="SyncDialectCapabilities.SupportsForeignKeyAlter"/> が偽）
    /// </summary>
    public required bool IsRebuildDialect { get; init; }

    /// <summary>
    /// 取込が表の中の物を捨てた表 → 取込警告が名指しした物（列名・外部キー名、無ければ取込警告の種別名）。
    /// 再構築の方言でなければ空
    /// </summary>
    /// <remarks>キーは <see cref="QuickER.Model.SchemaNames.Comparer"/> で引く。</remarks>
    public required IReadOnlyDictionary<
        string,
        IReadOnlyList<string>
    > ImportDiscardedTables { get; init; }

    /// <summary>
    /// DB の外で登録した照合順序・関数を使う物があって作り直せない表 → 作り直しを止める物の名指し。
    /// 再構築の方言でなければ空
    /// </summary>
    /// <remarks>キーは <see cref="QuickER.Model.SchemaNames.Comparer"/> で引く。</remarks>
    public required IReadOnlyDictionary<
        string,
        IReadOnlyList<string>
    > RebuildBlockedTables { get; init; }

    /// <summary>
    /// 利用者が選んだ項目のうち、同じ定義の外部キーを外す項目と作る項目の組（<see cref="Selection.ForeignKeyReplacements.Of"/>）
    /// </summary>
    /// <remarks>
    /// 除外の周の前の選んだ項目から決める。周の途中の並びから決めると、片方が既に外れた組が見えない。
    /// </remarks>
    public required IReadOnlyList<ForeignKeyReplacement> ForeignKeyReplacements { get; init; }

    /// <summary>
    /// 利用者が選んだ項目が作るはずだったキー（一意制約か主キー）の列の集合（<see cref="Selection.PromisedKeys.Of"/>）
    /// </summary>
    /// <remarks>
    /// 利用者が選んだ項目の全部から決める。<see cref="ForeignKeyReplacements"/> と違い、計画器が選択の前に取り下げた作り直し
    /// （<see cref="UniqueRebuildWithdrawal"/>）が作るはずだった集合も含む。
    /// </remarks>
    public required IReadOnlySet<KeyColumnsId> PromisedKeys { get; init; }
}
