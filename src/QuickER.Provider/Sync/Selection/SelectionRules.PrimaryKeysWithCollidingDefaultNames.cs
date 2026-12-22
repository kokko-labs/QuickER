using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Selection;

internal static partial class SelectionRules
{
    /// <summary>
    /// 主キーを作る項目（主キーのある表の追加・新しい主キーの列を持つ主キーの変更）のうち、既定の主キー名（<see cref="ConstraintNames.PrimaryKey"/>）が
    /// 別の表の主キーを作る項目と方言の名前の範囲で重なるものを、重ならない組になるまで計画から外し、
    /// <see cref="SyncPlanWarningKind.DefaultPrimaryKeyNameCollision"/> で名指しする
    /// </summary>
    /// <remarks>
    /// <para>
    /// 既定の主キー名は表名の空白とドットを下線へ変えて作るので、<c>a b</c> と <c>a_b</c>、SQL Server の <c>dbo.Orders</c> と
    /// <c>dbo_Orders</c> が同じ名前になる。主キーの名前がスキーマで重なれない方言（SQL Server・PostgreSQL・Oracle）では 2 つ目の付与が名前の
    /// 重なりで断られ、暗黙コミットの方言では前の文が適用されたまま残る。重なるかは <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/>
    /// （主キーは外部キーでない制約として渡す）で決め、方言の門を写さない（MySQL・SQLite は主キーどうしで重ならない）。DDL の入口の判定
    /// （<see cref="ConstraintNames.CollidingDefaultPrimaryKeyNames"/>）は修飾の無い名前のスキーマを知らないので修飾した名前と修飾の無い名前を
    /// 組まないが、同期は宣言 <see cref="SyncDialectCapabilities.UnqualifiedTableSchema"/> でスキーマを比べるので組む。
    /// 名前の比べ方は名前の重なりのほかの判定と同じ <see cref="SchemaNames"/> の規則（大文字小文字だけ違う名前も重なるとみなす保守側）。
    /// 差分は 1 つの表の主キーを作る項目を 2 つ作らないので、重なる相手はいつも別の表。
    /// </para>
    /// <para>
    /// 候補の選び方：候補を数えるのは、外した候補を除いた並びの先回り（<see cref="SelectionState.SurvivorsOfMonotoneRules"/>）に
    /// 残る候補だけ。先回りに残らない候補は、ほかの規則が本当の理由で外して名指しする見込みなので、この周では外さない（どの候補も残らない組は、
    /// この規則が 1 つも外さない）。残る候補に重なる組があれば、項目の順で最初に重なる候補の組から、
    /// 項目の順で、ほかの候補（その候補と重なる残る候補）を外したときに生き残る最初の候補を残し、それと重なる残る候補を外す。どれも生き残らなければ
    /// 組の最初の候補を残す。外すたびに先回りを求め直し、残る候補に
    /// 重なる組が無くなるまで繰り返す。外し終えたら、外した候補を項目の順に 1 つずつ戻してみて、戻しても残る候補に重なる組ができなければ戻す
    /// （後で外した候補のせいで、前に残した候補が先回りに残らなくなったときの外しすぎを戻す）。
    /// </para>
    /// <para>
    /// 先回りの見込みが外れても、重なりは計画に残らない。先回りに残らなかった候補が、この規則が別の候補を外したために最終の計画に残ることはある
    /// （先回りの並びが含まない例は <see cref="PlanSelection.SettleMonotoneRules"/>）。周は何も外れなくなるまで続き、止まった並びではどの規則も
    /// 何も外さない。その並びの先回りは並び自身と同じなので、最後の周のこの規則は、残る候補を全部数えて重なる組が無いことを確かめている。
    /// </para>
    /// <para>
    /// 外した項目を前提にする項目（新しい主キーを参照する外部キーなど）は、同じ周の依存の除外（<see cref="ExcludeItemsRequiringUnselected"/>）が外す。
    /// Detail は「既定の主キー名 (重なる表, …)」で、重なる表は外し終えた並びの先回りに残る候補の表（無ければ外していない候補の表、それも無ければ
    /// 重なる候補の表）。
    /// </para>
    /// <para>
    /// 残余：この規則は単調でない（重なる相手が外れると外さなくなる）ので、先回りの規則の表（<see cref="MonotoneRounds"/>）から除く。候補の選び方は
    /// 組ごとの欲張りで、組どうしが互いの結果に依る形では外す必要の無い候補を外したまま残しうる（保守側（除外）＝DB が受ける項目を外して
    /// 名指しするだけ）。重なる表を計画が作らない名指しは、同期計画の総当たりの静的な規則 W5 が名指しする。DB にある主キーの名前は取り込まない
    /// ので数えない（DB が断る残余）。
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Withdrawal> ExcludePrimaryKeysWithCollidingDefaultNames(
        SelectionState state,
        SelectionContext context
    )
    {
        var capabilities = context.Capabilities;

        if (capabilities.ConstraintNameScope == ConstraintNameScope.None)
        {
            return [];
        }

        var limit = capabilities.IdentifierLengthLimit;
        var candidates = state
            .Items.Where(CreatesPrimaryKey)
            .Select(item =>
            {
                var table = SchemaNames.ToStoredForm(item.TableName);

                return new DefaultPrimaryKeyCandidate(
                    item,
                    table,
                    ConstraintNames.PrimaryKey(table, limit)
                );
            })
            .ToList();

        bool Collide(DefaultPrimaryKeyCandidate a, DefaultPrimaryKeyCandidate b) =>
            !ReferenceEquals(a, b)
            && SchemaNames.AreSame(a.Name, b.Name)
            && capabilities.ConstraintNamesCollide(false, a.Table, false, b.Table);

        if (!candidates.Any(a => candidates.Any(b => Collide(a, b))))
        {
            return [];
        }

        // 外した候補を除いた並びの先回りに残る候補（項目の順）
        List<DefaultPrimaryKeyCandidate> Alive(
            IReadOnlyCollection<DefaultPrimaryKeyCandidate> withdrawn
        )
        {
            var survivors = state.SurvivorsOfMonotoneRules([.. withdrawn.Select(c => c.Item)]);

            return [.. candidates.Where(c => !withdrawn.Contains(c) && survivors.Contains(c.Item))];
        }

        bool HasCollision(List<DefaultPrimaryKeyCandidate> alive) =>
            alive.Any(a => alive.Any(b => Collide(a, b)));

        var withdrawn = new List<DefaultPrimaryKeyCandidate>();

        while (true)
        {
            var alive = Alive(withdrawn);
            var first = alive.FirstOrDefault(c => alive.Any(o => Collide(c, o)));

            if (first is null)
            {
                break;
            }

            var keep =
                alive
                    .Where(c => ReferenceEquals(c, first) || Collide(first, c))
                    .FirstOrDefault(c =>
                        Alive([.. withdrawn, .. alive.Where(o => Collide(c, o))]).Contains(c)
                    )
                ?? first;
            withdrawn.AddRange(alive.Where(o => Collide(keep, o)));
        }

        // 外さなくても重なる組ができない候補を、項目の順に戻す
        foreach (var candidate in candidates.Where(withdrawn.Contains).ToList())
        {
            var trial = withdrawn.Where(c => !ReferenceEquals(c, candidate)).ToList();

            if (!HasCollision(Alive(trial)))
            {
                withdrawn = trial;
            }
        }

        var settled = Alive(withdrawn);

        return
        [
            .. candidates
                .Where(withdrawn.Contains)
                .Select(candidate =>
                {
                    var partners = settled.Where(o => Collide(candidate, o)).ToList();

                    if (partners.Count == 0)
                    {
                        partners =
                        [
                            .. candidates.Where(o =>
                                !withdrawn.Contains(o) && Collide(candidate, o)
                            ),
                        ];
                    }

                    if (partners.Count == 0)
                    {
                        partners = [.. candidates.Where(o => Collide(candidate, o))];
                    }

                    var warning = new SyncPlanWarning(
                        SyncPlanWarningKind.DefaultPrimaryKeyNameCollision,
                        candidate.Table,
                        $"{candidate.Name} ({string.Join(", ", partners.Select(p => p.Table))})"
                    );

                    return new Withdrawal(candidate.Item, [warning]);
                }),
        ];
    }

    /// <summary>
    /// 項目が主キーを作るか（主キーの列を持つ表の追加か、新しい主キーの列を持つ主キーの変更）
    /// </summary>
    private static bool CreatesPrimaryKey(SchemaDiffItem item) =>
        item.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.AlterPrimaryKey
        && PlanFacts.HasNewPrimaryKeyColumns(item);

    /// <summary>既定の主キー名の規則の候補（主キーを作る項目と、その表の保存する形の名前と既定の主キー名）</summary>
    private sealed record DefaultPrimaryKeyCandidate(
        SchemaDiffItem Item,
        string Table,
        string Name
    );
}
