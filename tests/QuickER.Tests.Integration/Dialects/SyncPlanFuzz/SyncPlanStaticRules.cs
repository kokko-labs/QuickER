using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>静的な規則の判定の結果</summary>
/// <param name="PredictedFailure">計画の項目の並びのうち、DB が断ると規則が予言した最初の文（無ければ null）</param>
/// <param name="Violations">規則の違反（空なら合格）</param>
internal sealed record SyncPlanStaticVerdict(
    string? PredictedFailure,
    IReadOnlyList<string> Violations
)
{
    /// <summary>予言も違反も無い</summary>
    public static SyncPlanStaticVerdict None { get; } = new(null, []);
}

/// <summary>
/// 同期計画を DB を使わずに確かめる規則（能力の組の網＝<see cref="SyncPlanCapabilityNetTestsBase"/> と、実 DB の総当たりの
/// 突き合わせ＝<see cref="SyncPlanFuzzRunner"/> が使う）
/// </summary>
/// <remarks>
/// <para>
/// 計画のセクションの項目を並び（<see cref="SyncPlanSections"/> の順）に沿って、DB 側の制約（主キー・一意制約・外部キー）と
/// 列の型の状態を追い、各項目を当てる直前の状態で、DB がその文を断るかを DB の規則で判定する。最初に断られる文までを見る
/// （実行はそこで止まる）。
/// </para>
/// <list type="bullet">
///   <item>R1：主キー・一意制約・表を消す前に、それを参照する外部キーがすべて外れている（SQL Server 3725・PostgreSQL 2BP01・
///   Oracle ORA-02273 / ORA-02449・MySQL 1553）。支えるキーは測った事実の写し（2026-12-03）：MySQL 8.4 の既定は、参照する列と列も
///   並びも同じキーがほかに残れば通る（参照する列を先頭に持つ長いキー・一意でない索引は支えに数えない）。Oracle は外部キーが結び付いたキー 1 つで（DB の事実 <c>foreignKeyBindings</c>、
///   無ければ作った順で列集合の同じ最初のキー）、ほかのキーが残っても断られる。ほかの方言は列集合の同じキーが残れば通るとみなす。</item>
///   <item>R2：SQL Server（<see cref="SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild"/>）の型の変更の
///   ALTER COLUMN の前に、その列を含む一意制約・主キーがすべて外れている（Msg 5074）。外部キー（両端）は
///   <see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/> の方言（SQL Server・MySQL）で同じく外れている。
///   NULL 許容だけの変更は数えない（SQL Server は外部キーを張ったまま子の列を NOT NULL にできる＝製品の宣言どおり）。MySQL が外部キーを
///   張ったまま受ける変更（可変長の型を長さの頭のバイト数を変えずに伸ばす＝測った事実
///   <see cref="SyncPlanFuzzDialect.AcceptsForeignKeyColumnChangeInPlace"/>）も外部キーの枝では数えない（相手の端との型の組は R7 が見る）。</item>
///   <item>R3：MySQL の索引の削除（一意制約の削除・主キーの解除）の前に、子の列がその索引の先頭に並ぶ外部キーが外れているか、
///   同じ先頭の列を持つ別の索引（主キー・一意制約・外部キーが作った索引）が残っている（MySQL 1553）。</item>
///   <item>R4：方言の名前の範囲で、足す制約の名前が残っている制約と重ならない（SQL Server・Oracle＝スキーマの全制約、
///   PostgreSQL＝主キー・一意制約はスキーマ・外部キーは表、MySQL＝外部キーはスキーマ・一意制約は表。範囲はどれもスキーマの中だけ＝
///   <see cref="NameScopeCollides"/>・<see cref="SameSchema"/>）。</item>
///   <item>R5：外部キーを足すとき、参照する列の集合が親の主キーか一意制約と一致する（候補キーの無い付け直しは DB が断る）。</item>
///   <item>R6：表の最後の列を消さない（SQL Server 4923・MySQL 1090・Oracle ORA-12983。PostgreSQL は列の無い表を許すので判定しない。
///   製品は同期後に列の残らない表の列の削除を計画から外す＝<see cref="SyncPlanWarningKind.TableLeftWithoutColumns"/>）。</item>
///   <item>R7：列の型の変更の後、残す外部キーのその列を含む組の両端を DB が必ず断る組にしない（PostgreSQL 42804・Oracle ORA-02267。外し直しの
///   方言は R2 が先に当たる）。断る組は測った事実（<see cref="SyncPlanFuzzDialect.RefusesForeignKeyTypes"/>）で判定する。製品の宣言
///   （<see cref="SyncDialectCapabilities.AreForeignKeyCompatibleTypes"/>）は「真なら DB が必ず受け入れる」保守側（名指し・除外・外し直し）なので、偽の組の一部
///   （PostgreSQL の整数の子と小数の親・文字列どうし、Oracle の NUMBER どうし）を DB は受け入れる。その組は予言しない。</item>
///   <item>R8：外部キーを足すとき、組の両端のその時点の型を DB が必ず断る組にしない（MySQL 3780・SQL Server 1778 / 1753・PostgreSQL 42804・
///   Oracle ORA-02267）。DB 側の図の外部キーが同じ型のまま持っていた組（外して付け直す文）は、DB が受け入れたので数えない。断る組の判定は R7 と同じ。
///   この規則が無いと、live の列どうしの型の違う外部キーの追加が警告なしに断られるのを予言できない。</item>
///   <item>R9：同じ列の並びに一意制約を 2 つ張れない方言（Oracle＝<see cref="SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey"/>
///   が偽の逐次 DDL の方言）で、一意制約を足すとき、その時点で残る一意制約とも主キーとも列の並びが同じでない（ORA-02261。
///   列の並びだけが違う一意制約・主キーと一意制約は Oracle も別々に持てる）。</item>
///   <item>R10：ケースが宣言した既存の行（とモデルの外の依存）で断られる文（<see cref="FuzzLiveSchema.DataFailures"/>）でない
///   （<see cref="DeclaredDataFailure"/>）。計画は値を見ないので予告の警告は求めず、D9 だけを掛ける（断られうる文の名指しの警告が名指しした
///   制約は D9 の外）。</item>
///   <item>R11：MySQL で、残す SET NULL の外部キー（方言が書く参照アクション）の子の列を NOT NULL にしない（1830）。SQL Server も
///   <see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/> を宣言するが、検査は外部キーを作るときだけで、NULL 許容だけの
///   列の変更は外部キーを張ったまま通る（期待の行 realdb-fk-set-null-child-not-null-keeps-that-fk）。製品はこの文を計画の先頭へ移す
///   （<see cref="SyncPlanSection.IsMovedFirst"/>）。規則が無いと、先頭の文が実際には断られるのに、後ろの別の予言の失敗の前で外した
///   制約を D9 が数える。</item>
///   <item>R12：同じ定義の外部キー（子の表・親の表・列の組の集合）を 2 本持てない Oracle（ORA-02275）で、外部キーを足すとき、その時点で残る
///   外部キーと定義が同じでない。名前だけを変えた外部キーの追加を、元の外部キーの削除を選ばずに流す形。</item>
///   <item>R13：SQL Server（測った事実 <see cref="SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault"/>）で、参照アクション
///   SET DEFAULT の外部キーを足すとき、子の列がその時点で NOT NULL で既定値（DB 側の図の取込の既定値）を持たないことはない（Msg 1762）。
///   選んだ追加と、計画が外して付け直す外部キーの両方に掛かる。</item>
///   <item>R14：DB 側の計算列について、SQL Server は ALTER COLUMN を断り（Msg 4928）、NULL 許容の計算列を含む主キーの付与を断り（Msg 8111）、
///   MySQL は計算列（総当たりの計算列は仮想の生成列）を含む主キーの付与を断る（3106）。測った事実は
///   <see cref="SyncPlanFuzzDialect.RefusesAlterOfComputedColumn"/>・<see cref="SyncPlanFuzzDialect.RefusesPrimaryKeyOnNullableComputedColumn"/>・
///   <see cref="SyncPlanFuzzDialect.RefusesPrimaryKeyOnComputedColumn"/>。</item>
/// </list>
/// <para>
/// 違反になるのは、断られる文があるのに次のどちらでもないとき：(a) 失敗を予告する警告がある（<see cref="NonPredictingWarnings"/> 以外）
/// うえで、DDL が暗黙コミットされる方言（<see cref="SyncDialectCapabilities.TransactionalDdl"/> が偽）では、断られる文より前に
/// 「後ろで付け直す制約」を外していない（D9）。(b)「表・列の削除のために先に外した制約」が、断られる文より後ろの表・列の削除を待っていない
/// （D9 の規則 4 の形）。トランザクションの方言は失敗しても巻き戻るので、警告があれば (a) の外し方は問わない。利用者が選んだ制約の
/// 削除（付け直さない削除）は、失敗の前に走っても違反にしない（実 DB の表明 1b の規則 1 と同じ）。
/// 「予告の警告がある」は計画全体のどれかの警告（<see cref="NonPredictingWarnings"/> 以外）で判定し、断られる文と警告を結び付けない
/// （実 DB の表明 1 と同じ粒度）。
/// </para>
/// <para>
/// 警告の正しさの規則 W1（<see cref="SpuriousTypeMismatchWarnings"/>）は、予言の有無に依らず掛ける：
/// <see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/> が DB にある外部キーを名指しするなら、その外部キーに「端の型を計画が
/// 変え、同期後に両端が合わない組」がある。DB に無い外部キー（選んだ追加・作り直しの名指し）なら、その項目に「DB が受け入れた組でなく、
/// 同期後に両端が合わない組」がある。予告の警告があれば合格にする上の判定は、警告そのものが正しいかを見ないので、偽の警告が
/// 「予言された失敗」として通っていた（P5-2 の試運転の L4・2 回目の V1）。
/// </para>
/// <para>
/// 警告の正しさの規則 W2（<see cref="ReplacedUniquesNotDropped"/>）も、予言の有無に依らず掛ける：
/// <see cref="SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey"/> が名指しした一意制約は、計画の文の列で、その表の主キーの付与より
/// 前に外されている。
/// </para>
/// <para>
/// 警告の正しさの規則 W3（<see cref="NameScopeOverExclusions"/>）も、予言の有無に依らず掛ける：計画が名前の重なりで外して名指しした項目は、
/// 方言の名前の範囲（スキーマの中だけ）で本当に DB の制約と重なる。重ならないなら、DB が受ける追加を外しすぎている。
/// </para>
/// <para>
/// 警告の正しさの規則 W4（<see cref="RemainingUniqueOverExclusions"/>）も、予言の有無に依らず掛ける：計画が同期後も残る DB の一意制約を前提に
/// 外した一意制約の追加・作り直しは、名指しした一意制約と同じ列の並び。並びが違えば、DB が別の制約として持てる追加を外しすぎている。
/// </para>
/// <para>
/// 警告の正しさの規則 W5（<see cref="CollidingNameOverExclusions"/>）も、予言の有無に依らず掛ける：計画が作る制約どうしの名前の重なりで
/// 外した項目は、その名前の制約を作り、名指しした表の計画が作る制約（か、自分のほかの制約）と方言の名前の範囲で重なる。
/// </para>
/// <para>
/// 外部キーの改名の規則 W7（<see cref="SplitForeignKeyReplacements"/>）も、予言の有無に依らず掛ける：選んだ項目に、同じ定義の外部キーを
/// 外す側と作る側の両方があるなら、計画はその定義の外部キーを DB から減らしすぎず、増やしすぎない。
/// </para>
/// <para>
/// 一意性の規則 W8（<see cref="LostPromisedKeys"/>）も、予言の有無に依らず掛ける：選んだ項目が外して作り直す列の集合は、計画の後もキーのままで、
/// 外さないと名指しした一意制約・主キーは、計画へ戻すとその集合のキーが無くなる。
/// </para>
/// <para>
/// 前寄せの規則 M2（<see cref="BeforeMoveFirst"/>）は、前寄せした文が断られると予言されたときに掛ける：その文を種類の順の位置へ戻しても
/// どれかの文が断られる。戻せばどの文も通るなら、前寄せが、移した文を通すための文（同じキーに触る外部キーを外す文など）を追い越している。
/// </para>
/// <para>
/// 状態の初期値は渡された DB 側の図（実 DB なら取込の結果、能力の網なら生成器が作った図）。名前の無い制約は DDL と同じ実効名
/// （<see cref="ConstraintNames"/>・<see cref="UniqueConstraintNaming"/>）で置く。再構築の方言（SQLite）は計画が文の並びを持たないので、
/// W7・W8（作り直す表の外部キーとキーの一覧で見る。W8 は、キーを外す項目の取り下げが 1 件も無いことも見る）のほかは判定しない。
/// </para>
/// </remarks>
internal static class SyncPlanStaticRules
{
    /// <summary>
    /// 失敗を予告しない種類の警告（項目を計画から外した・再構築の属性の喪失・列の削除に伴う一意制約の削除・説明の文字の置き換え・
    /// 列の残らない表の列の削除を外した・列の無い表の追加を外した・DB のビューを読めなくする変更を外した・DB のトリガーを発火できなくする変更を外した・作り直す表の索引を作れなくする列の削除を外した・既定の主キー名の重なる主キーを作る項目を外した・DB にある制約と名前の重なる制約を作る項目を外した・外部キーを外す項目と作る項目の片方が外れたので残りを外した・カタログが正しく返さない列の定義を壊す変更を外した・一意性が消えるので一意制約か主キーを外さない・図に無い制約に断られる変更を外した・型の無い列の変更を外した・足す列を DB が使えない日時で埋めうる）
    /// </summary>
    public static readonly IReadOnlySet<SyncPlanWarningKind> NonPredictingWarnings =
        new HashSet<SyncPlanWarningKind>
        {
            SyncPlanWarningKind.SelectedItemRequiresUnselectedItem,
            SyncPlanWarningKind.TableRebuildDropsColumnAttribute,
            SyncPlanWarningKind.UniqueConstraintDroppedWithColumn,
            SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey,
            SyncPlanWarningKind.DescriptionCharactersReplaced,
            SyncPlanWarningKind.TableLeftWithoutColumns,
            SyncPlanWarningKind.TableWithoutColumns,
            SyncPlanWarningKind.TableRebuildLosesImportDiscardedContent,
            SyncPlanWarningKind.UniqueConstraintRebuildKeptForForeignKey,
            SyncPlanWarningKind.TableChangeBreaksDependentView,
            SyncPlanWarningKind.TableChangeBreaksDependentTrigger,
            SyncPlanWarningKind.TableChangeBreaksDependentIndex,
            SyncPlanWarningKind.TableChangeShiftsPositionalDependent,
            SyncPlanWarningKind.TableRebuildBlockedByExternalDefinition,
            SyncPlanWarningKind.PrimaryKeyOnComputedColumn,
            SyncPlanWarningKind.AddColumnTypeRefusedByTable,
            SyncPlanWarningKind.ColumnDefinitionUnreadable,
            SyncPlanWarningKind.ConstraintNameCollision,
            SyncPlanWarningKind.ConstraintNameHeldInDatabase,
            SyncPlanWarningKind.ConstraintNameFreedByThisSync,
            SyncPlanWarningKind.DuplicateForeignKeyDefinition,
            SyncPlanWarningKind.ForeignKeyReplacementWithdrawn,
            SyncPlanWarningKind.KeyRemovalWithdrawn,
            SyncPlanWarningKind.BlockedByUnmodeledConstraint,
            SyncPlanWarningKind.ColumnWithoutType,
            SyncPlanWarningKind.AddedTimestampMayFillZeroDate,
        };

    /// <summary>計画を規則で判定する</summary>
    /// <param name="dialect">方言名（名前の範囲の規則 R4 に使う）</param>
    /// <param name="tableSchema">図のスキーマの名前（無ければ <c>null</c>。名前の範囲の規則 R4・W3・W5・W6 が、修飾の無い表のスキーマに使う）</param>
    /// <param name="liveEntities">DB 側の表</param>
    /// <param name="liveRelationships">DB 側の外部キー</param>
    /// <param name="selected">利用者が選んだ差分項目（計画が足した項目と見分ける）</param>
    /// <param name="plan">計画</param>
    /// <param name="capabilities">方言の能力</param>
    /// <param name="dataFailures">
    /// ケースが宣言した、既存の行（とモデルの外の依存）で断られる文（<see cref="FuzzLiveSchema.DataFailures"/>）。規則 R10 がその文を
    /// 断られる文として予言する（無ければ予言しない）
    /// </param>
    /// <param name="columnDefaults">DB 側の図の列の既定値（取込の既定値。規則 R13 が既定値のある子の列を数えない。無ければ既定値なし）</param>
    /// <param name="columnByteLengths">DB 側の図の MySQL の文字列の列の最大バイト数と文字集合（規則 R2 の MySQL の枝が読む。無ければ型の表記とコンテナの既定 utf8mb4 から求める）</param>
    /// <param name="foreignKeyBindings">DB 側の図の Oracle の外部キーが結び付いた親のキー（規則 R1 の Oracle の枝が読む。無い外部キーは作った順＝主キーが先・一意制約は宣言順で、列集合の同じ最初のキーとみなす）</param>
    /// <param name="unimportedIndexes">
    /// DB 側の、取込が持ち帰らない一意でない索引（表と列の並び。規則 R3 が支えに数え、M1 がその表のキーの削除の前寄せを判定しない。無ければ無し）
    /// </param>
    /// <param name="unmodeledNames">
    /// DB 側の、図に入らない制約の名前（主キーの実名と、取込が図へ入れない制約。規則 R4・W6 が読む。名前の無い主キーは既定名とみなす）
    /// </param>
    public static SyncPlanStaticVerdict Evaluate(
        string dialect,
        string? tableSchema,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        IReadOnlyCollection<FuzzDataFailure>? dataFailures = null,
        IReadOnlyCollection<SchemaColumnDefault>? columnDefaults = null,
        IReadOnlyCollection<SchemaColumnByteLength>? columnByteLengths = null,
        IReadOnlyCollection<SchemaForeignKeyBinding>? foreignKeyBindings = null,
        IReadOnlyCollection<(string Table, IReadOnlyList<string> Columns)>? unimportedIndexes =
            null,
        IReadOnlyCollection<ConstraintNameUse>? unmodeledNames = null
    )
    {
        // W7（同じ定義の外部キーを外す側と作る側の片方だけが計画に残らない）と W8（作り直す一意性が消えない）は、再構築の方言にも掛ける
        var warningViolations = SplitForeignKeyReplacements(
                liveEntities,
                liveRelationships,
                selected,
                plan
            )
            .ToList();
        warningViolations.AddRange(LostPromisedKeys(liveEntities, selected, plan));

        if (!capabilities.SupportsAlterColumn || !capabilities.SupportsForeignKeyAlter)
        {
            // 再構築の方言は、同じ表の外す側と作る側を一緒に外すので、キーを外す項目だけを取り下げる場面が無い
            warningViolations.AddRange(
                plan.Warnings.Where(w => w.Kind == SyncPlanWarningKind.KeyRemovalWithdrawn)
                    .Select(w =>
                        $"{W8Prefix} a table rebuild withdrew the removal of a key: {w.TableName}: {w.Detail}"
                    )
            );

            return warningViolations.Count == 0
                ? SyncPlanStaticVerdict.None
                : new SyncPlanStaticVerdict(null, warningViolations);
        }

        // W1（警告の正しさ）は、DB が断る文の予言の有無に依らず掛ける
        warningViolations.AddRange(
            SpuriousTypeMismatchWarnings(
                liveEntities,
                liveRelationships,
                selected,
                plan,
                capabilities
            )
        );
        var steps = plan
            .Sections.SelectMany(section => section.Items.Select(item => new Step(section, item)))
            .ToList();
        var (doomedAt, reason, declaredFailure) = Predict(steps);

        // M1・M2・D9 の並び（失敗の予言の有無に依らない、暗黙コミットの方言の並びの規則）。前寄せの最後の文が測っていない型の組を作るかは、
        // 前寄せの前の文を当てた DB の状態で見る
        var movedCount = steps.TakeWhile(s => s.Section.IsMovedFirst).Count();
        var movesOntoUnmeasuredTypes = false;

        if (movedCount > 0)
        {
            var movedState = LiveState();

            foreach (var moved in steps.Take(movedCount - 1))
            {
                movedState.Apply(moved);
            }

            movesOntoUnmeasuredTypes = movedState.MakesOnlyUnmeasuredForeignKeyPairs(
                steps[movedCount - 1]
            );
        }

        warningViolations.AddRange(
            MovedFirstNotFailing(
                steps,
                doomedAt,
                liveEntities,
                capabilities,
                unimportedIndexes ?? [],
                movesOntoUnmeasuredTypes
            )
        );

        // M2：前寄せそのものが失敗を作っていない（種類の順の位置へ戻した並びでも、どれかの文が断られる）
        if (
            doomedAt >= 0
            && doomedAt < movedCount
            && BeforeMoveFirst(steps, movedCount).All(original => Predict(original).DoomedAt < 0)
        )
        {
            warningViolations.Add(
                $"{M2Prefix} {steps[doomedAt].Describe()} fails only because it is moved first ({reason})"
            );
        }

        if (!capabilities.TransactionalDdl)
        {
            warningViolations.AddRange(ReAddsAfterNewAdds(steps, plan, capabilities));
        }

        // W2（主キーが置き換えると名指しした一意制約の削除）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(ReplacedUniquesNotDropped(steps, plan));

        // W3（名前の重なりで外した項目が、方言の名前の範囲で本当に重なる）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(
            NameScopeOverExclusions(
                dialect,
                tableSchema,
                liveEntities,
                liveRelationships,
                plan,
                capabilities
            )
        );

        // W4（残る一意制約を前提に外した一意制約の追加が、その一意制約と同じ列の並び）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(RemainingUniqueOverExclusions(liveEntities, plan, capabilities));

        // W5（計画が作る制約どうしの名前の重なりで外した項目が、計画の作る制約と本当に重なる）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(
            CollidingNameOverExclusions(
                dialect,
                tableSchema,
                liveEntities,
                unmodeledNames ?? [],
                plan,
                capabilities
            )
        );

        // W6（DB にある制約との名前の重なりで外した項目が、本当に重なり、名指しの種類が最後の計画と合う）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(
            HeldNameOverExclusions(
                dialect,
                tableSchema,
                liveEntities,
                liveRelationships,
                unmodeledNames ?? [],
                plan,
                capabilities
            )
        );

        // U1（列の変更の文は、選んだ項目が述べた型・NULL 許容と主キーの NOT NULL 化のほかに列を変えない）も、失敗の予言の有無に依らず掛ける
        warningViolations.AddRange(
            UnselectedColumnChanges(liveEntities, selected, plan, capabilities)
        );

        if (reason is null)
        {
            return warningViolations.Count == 0
                ? SyncPlanStaticVerdict.None
                : new SyncPlanStaticVerdict(null, warningViolations);
        }

        var predicted = $"{steps[doomedAt].Describe()}: {reason}";
        var violations = new List<string>(warningViolations);
        var warned = plan.Warnings.Any(w => !NonPredictingWarnings.Contains(w.Kind));

        if (!warned && !declaredFailure)
        {
            violations.Add($"static rule: {predicted} (no warning predicts the failure)");
        }

        if (!capabilities.TransactionalDdl)
        {
            violations.AddRange(
                DroppedBeforeFailure(
                    steps,
                    doomedAt,
                    selected,
                    plan,
                    capabilities,
                    predicted,
                    declaredFailure,
                    unknownBindings: dialect == DialectNames.Oracle
                        && foreignKeyBindings is not { Count: > 0 }
                )
            );
        }

        return new SyncPlanStaticVerdict(predicted, violations);

        // DB 側の図を読み込んだ、文を当てる前の状態
        State LiveState()
        {
            var state = new State(dialect, tableSchema, capabilities);
            state.Load(
                liveEntities,
                liveRelationships,
                columnDefaults ?? [],
                columnByteLengths ?? [],
                foreignKeyBindings ?? [],
                unimportedIndexes ?? [],
                unmodeledNames ?? []
            );
            return state;
        }

        // 文を順に当て、最初に断られる文の位置と理由（無ければ -1 と null）と、理由がケースの宣言した行によるかを返す
        (int DoomedAt, string? Reason, bool Declared) Predict(IReadOnlyList<Step> sequence)
        {
            var state = LiveState();

            for (var k = 0; k < sequence.Count; k++)
            {
                if (state.Check(sequence[k]) is { } refused)
                {
                    return (k, refused, false);
                }

                // R10：ケースが宣言した既存の行で断られる文（計画は値を見ないので、予告の警告を求めない＝表明 1 と同じ）
                if (
                    DeclaredDataFailure(sequence[k], dataFailures, capabilities, dialect) is
                    { } declared
                )
                {
                    return (k, declared, true);
                }

                state.Apply(sequence[k]);
            }

            return (-1, null, false);
        }
    }

    /// <summary>W7 の違反の文の頭</summary>
    public const string W7Prefix = "static W7:";

    /// <summary>
    /// W7：選んだ項目に、同じ定義（子の表・親の表・列の対応の集合）の外部キーを外す側と作る側の両方があるとき、計画の文がその定義の
    /// 外部キーの本数を、全部流れたときと何も流れないときの間に保つ
    /// </summary>
    /// <remarks>
    /// <para>
    /// 外部キーの名前の変更は、古い名前の削除と新しい名前の追加（名前を使い回すと作り直し）の別々の項目になる。片方だけが計画に残ると、
    /// DB から外部キーが消えるか、同じ外部キーが 2 本になる。外す側が R・作る側が M なら、付ける文から外す文を引いた数は 0 と M − R の
    /// 間にある。計画が前後で外して付け直す外部キーは差し引き 0 になる。
    /// </para>
    /// <para>
    /// 残ったかは計画の文だけから決める（製品の組も、外した項目の一覧も読まない。外した項目は、呼び出し側が選んだ項目から除いて渡すので、
    /// 選んだ項目へ戻すためにだけ使う）。再構築の方言は文の代わりに、作り直す表の外部キーの一覧と DB 側の図の本数の差で数える。
    /// </para>
    /// </remarks>
    /// <param name="liveEntities">DB 側の図のエンティティ</param>
    /// <param name="liveRelationships">DB 側の図のリレーション</param>
    /// <param name="selected">選んだ差分の項目（計画が外した項目を除いていてもよい）</param>
    /// <param name="plan">計画</param>
    private static IEnumerable<string> SplitForeignKeyReplacements(
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan
    )
    {
        var removers = new Dictionary<string, int>(StringComparer.Ordinal);
        var makers = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var item in selected.Union(plan.ExcludedItems, ReferenceEqualityComparer.Instance))
        {
            CountSides((SchemaDiffItem)item!);
        }

        var net = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var section in plan.Sections)
        {
            foreach (var item in section.Items)
            {
                if (section.Kind == SchemaDiffKind.DropForeignKey)
                {
                    Count(net, DefinitionOf(item), -1);
                }
                else if (section.Kind == SchemaDiffKind.AddForeignKey)
                {
                    Count(net, DefinitionOf(item), 1);
                }
            }
        }

        foreach (var rebuild in plan.Rebuilds)
        {
            foreach (var foreignKey in rebuild.ForeignKeys)
            {
                Count(
                    net,
                    Definition(
                        rebuild.TableName,
                        foreignKey.ParentTable,
                        foreignKey.ChildColumns.Zip(foreignKey.ParentColumns)
                    ),
                    1
                );
            }

            foreach (var relationship in rebuild.CreateOnly ? [] : liveRelationships)
            {
                var parent = liveEntities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
                var child = liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

                if (
                    parent is not null
                    && child is not null
                    && Lower(child.TableName) == Lower(rebuild.TableName)
                    && ForeignKeyColumnPairResolver.Resolve(relationship, parent, child)
                        is { } pairs
                )
                {
                    Count(
                        net,
                        Definition(
                            child.TableName,
                            parent.TableName,
                            pairs.Select(p => (p.ChildColumn, p.ParentColumn))
                        ),
                        -1
                    );
                }
            }
        }

        foreach (var (definition, removed) in removers)
        {
            var made = makers.GetValueOrDefault(definition);

            if (made == 0)
            {
                continue;
            }

            var change = net.GetValueOrDefault(definition);

            if (change < Math.Min(0, made - removed))
            {
                yield return $"{W7Prefix} the plan loses the foreign key {definition}: {removed} selected items remove it and {made} create it, but the plan changes the count by {change}";
            }
            else if (change > Math.Max(0, made - removed))
            {
                yield return $"{W7Prefix} the plan doubles the foreign key {definition}: {removed} selected items remove it and {made} create it, but the plan changes the count by {change}";
            }
        }

        // 選んだ項目を、外す側と作る側へ数える（作り直しは、定義が変わるときだけ古い定義と新しい定義の両方に数える）
        void CountSides(SchemaDiffItem item)
        {
            switch (item.Kind)
            {
                case SchemaDiffKind.DropForeignKey:
                    Count(removers, DefinitionOf(item), 1);
                    break;
                case SchemaDiffKind.AddForeignKey:
                    Count(makers, DefinitionOf(item), 1);
                    break;
                case SchemaDiffKind.AlterForeignKey
                    when item.ReplacedForeignKey is { } replaced
                        && DefinitionOf(replaced) != DefinitionOf(item):
                    Count(removers, DefinitionOf(replaced), 1);
                    Count(makers, DefinitionOf(item), 1);
                    break;
            }
        }

        static void Count(Dictionary<string, int> counts, string? definition, int delta)
        {
            if (definition is not null)
            {
                counts[definition] = counts.GetValueOrDefault(definition) + delta;
            }
        }

        // 手で組んだ項目は端のエンティティを持たないことがある（定義が決まらないので数えない）
        static string? DefinitionOf(SchemaDiffItem item) =>
            item.ChildEntity is null || item.ParentEntity is null
                ? null
                : Definition(
                    item.ChildEntity.TableName,
                    item.ParentEntity.TableName,
                    item.ForeignKeyColumnPairs.Select(p => (p.ChildColumn, p.ParentColumn))
                );

        static string Definition(
            string child,
            string parent,
            IEnumerable<(string Child, string Parent)> pairs
        ) =>
            $"{Lower(child)} -> {Lower(parent)} ("
            + string.Join(
                ", ",
                pairs
                    .Select(p => $"{Lower(p.Child)} -> {Lower(p.Parent)}")
                    .Order(StringComparer.Ordinal)
            )
            + ")";
    }

    /// <summary>W8 の違反の文の頭</summary>
    public const string W8Prefix = "static W8:";

    /// <summary>
    /// W8：選んだ項目に、ある列の集合のキー（一意制約か主キー）を外す側と作る側の両方があり、その集合が DB で今キーなら、計画の後もキーのまま。外す側の
    /// 取り下げの名指しは、取り下げた項目を計画へ戻すとその集合のキーが無くなるときだけ正しい
    /// </summary>
    /// <remarks>
    /// <para>
    /// 一意性は列の集合で比べ（並びは見ない）、どれか 1 つのキー（一意制約か主キー）が残れば足りる。片方だけを選んだ同期は、選んだとおり
    /// 一意性が消えてよいので見ない。主キーの変更は、DB の今の主キーを外す側と、図の主キーを作る側の両方に数える。
    /// </para>
    /// <para>
    /// 違反の文の終わりの <c>[primary key]</c> は、主キーの変更がその列の集合を外すか作る形を表す。残るキーは計画の文だけから数える（製品の同期後の事実は読まない）。再構築の方言は、作り直す表の新しい定義から数える。
    /// </para>
    /// </remarks>
    /// <param name="liveEntities">DB 側の図のエンティティ</param>
    /// <param name="selected">選んだ差分の項目（計画が外した項目を除いていてもよい）</param>
    /// <param name="plan">計画</param>
    private static IEnumerable<string> LostPromisedKeys(
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan
    )
    {
        var before = new KeyCounts(liveEntities);
        var after = new KeyCounts(liveEntities);
        after.Run(plan);
        var chosen = selected
            .Union(plan.ExcludedItems, ReferenceEqualityComparer.Instance)
            .Cast<SchemaDiffItem>()
            .ToList();
        var removers = chosen
            .Select(i => (Item: i, Old: RemovedKey(i)))
            .Where(r => r.Old.Columns.Count > 0)
            .Select(r =>
                (
                    r.Item,
                    r.Old,
                    Key: (Table: Lower(r.Item.TableName), Columns: KeyCounts.SetOf(r.Old.Columns))
                )
            )
            .ToList();
        var promised = chosen
            .Select(i => (Item: i, Columns: CreatedKey(i)))
            .Where(c => c.Columns.Count > 0)
            .Select(c => (Table: Lower(c.Item.TableName), Columns: KeyCounts.SetOf(c.Columns)))
            .ToHashSet();

        foreach (var key in removers.Select(r => r.Key).Distinct())
        {
            if (promised.Contains(key) && before.Count(key) > 0 && after.Count(key) == 0)
            {
                yield return $"{W8Prefix} the plan loses the uniqueness of {key.Table}({key.Columns}): a selected item recreates the key, but no key is left{Origin(key)}";
            }
        }

        foreach (
            var warning in plan.Warnings.Where(w =>
                w.Kind == SyncPlanWarningKind.KeyRemovalWithdrawn
            )
        )
        {
            // 名指しは「外さない一意制約の名前 (列, …)」か「PRIMARY KEY (列, …)」
            var named = removers
                .Where(r =>
                    plan.ExcludedItems.Contains(r.Item, ReferenceEqualityComparer.Instance)
                    && r.Key.Table == Lower(warning.TableName)
                    && warning.Detail.EndsWith(
                        $" ({string.Join(", ", r.Old.Columns)})",
                        StringComparison.Ordinal
                    )
                    && (
                        r.Old.Name is not { Length: > 0 } name
                        || warning.Detail.StartsWith($"{name} (", StringComparison.Ordinal)
                    )
                )
                .ToList();

            if (named.Count == 0)
            {
                yield return $"{W8Prefix} the warning names no withdrawn removal: {warning.TableName}: {warning.Detail}";
            }

            foreach (var (item, _, key) in named)
            {
                // 戻すと、このキーが 1 つ減る。同じ集合を自分で作り直す項目なら減らない
                var recreates = KeyCounts.SetOf(CreatedKey(item)) == key.Columns;

                if (!promised.Contains(key) || recreates || after.Count(key) > 1)
                {
                    yield return $"{W8Prefix} the withdrawn removal could stay in the plan: {warning.TableName}: {warning.Detail} ({after.Count(key)} keys are left){Origin(key)}";
                }
            }
        }

        // 項目が外す DB のキー（外さない項目は列が空）
        (string? Name, IReadOnlyList<string> Columns) RemovedKey(SchemaDiffItem item) =>
            item.Kind switch
            {
                SchemaDiffKind.DropUniqueConstraint => (
                    item.UniqueConstraintName,
                    item.UniqueConstraintColumns
                ),
                SchemaDiffKind.AlterUniqueConstraint => (
                    item.ReplacedUniqueConstraint!.UniqueConstraintName,
                    item.ReplacedUniqueConstraint.UniqueConstraintColumns
                ),
                SchemaDiffKind.AlterPrimaryKey => (
                    "PRIMARY KEY",
                    PrimaryKeyColumns(
                        liveEntities.FirstOrDefault(e =>
                            Lower(e.TableName) == Lower(item.TableName)
                        )
                    )
                ),
                _ => (null, []),
            };

        // 項目が作るキーの列（作らない項目は空）
        static IReadOnlyList<string> CreatedKey(SchemaDiffItem item) =>
            item.Kind switch
            {
                SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint =>
                    item.UniqueConstraintColumns,
                SchemaDiffKind.AlterPrimaryKey => PrimaryKeyColumns(item.Entity),
                _ => [],
            };

        static IReadOnlyList<string> PrimaryKeyColumns(Entity? entity) =>
            entity is null ? [] : [.. entity.GetPrimaryKeyColumnsInOrder().Select(c => c.Name)];

        // 主キーの変更が外すか作る列の集合かの印
        string Origin((string Table, string Columns) key) =>
            chosen.Any(i =>
                i.Kind == SchemaDiffKind.AlterPrimaryKey
                && Lower(i.TableName) == key.Table
                && (
                    KeyCounts.SetOf(RemovedKey(i).Columns) == key.Columns
                    || KeyCounts.SetOf(CreatedKey(i)) == key.Columns
                )
            )
                ? " [primary key]"
                : string.Empty;
    }

    /// <summary>表の列の集合ごとの、キー（一意制約と主キー）の数</summary>
    private sealed class KeyCounts
    {
        private readonly Dictionary<(string Table, string Columns), int> _uniques = [];
        private readonly Dictionary<string, string> _primaryKeys = new(StringComparer.Ordinal);

        /// <summary>DB 側の図のキーを数える</summary>
        public KeyCounts(IEnumerable<Entity> entities)
        {
            foreach (var entity in entities)
            {
                Load(entity.TableName, entity);
            }
        }

        /// <summary>列の集合の比べる用の文字列（並びと大文字小文字を見ない）</summary>
        public static string SetOf(IEnumerable<string> columns) =>
            string.Join(", ", columns.Select(Lower).Order(StringComparer.Ordinal));

        /// <summary>列の集合のキーの数</summary>
        public int Count((string Table, string Columns) key) =>
            _uniques.GetValueOrDefault(key)
            + (_primaryKeys.GetValueOrDefault(key.Table) == key.Columns ? 1 : 0);

        /// <summary>計画の文を順に当てる</summary>
        public void Run(SyncPlan plan)
        {
            foreach (var section in plan.Sections)
            {
                foreach (var item in section.Items)
                {
                    var table = Lower(item.TableName);

                    switch (section.Kind)
                    {
                        case SchemaDiffKind.DropUniqueConstraint:
                            Bump((table, SetOf(item.UniqueConstraintColumns)), -1);
                            break;
                        case SchemaDiffKind.AddUniqueConstraint:
                            Bump((table, SetOf(item.UniqueConstraintColumns)), 1);
                            break;
                        case SchemaDiffKind.DropTable:
                            Clear(table);
                            break;
                        case SchemaDiffKind.AlterPrimaryKey
                            when section.PrimaryKeyPhase == PrimaryKeyPhase.Drop:
                            _primaryKeys.Remove(table);
                            break;
                        case SchemaDiffKind.AlterPrimaryKey
                            when section.PrimaryKeyPhase == PrimaryKeyPhase.Add
                                && item.Entity is not null:
                            LoadPrimaryKey(table, item.Entity);
                            break;
                    }
                }
            }

            foreach (var rebuild in plan.Rebuilds)
            {
                Clear(Lower(rebuild.TableName));
                Load(rebuild.TableName, rebuild.NewDefinition);
            }
        }

        private void Load(string tableName, Entity entity)
        {
            var table = Lower(tableName);
            LoadPrimaryKey(table, entity);

            foreach (var constraint in entity.UniqueConstraints)
            {
                if (constraint.TryResolveColumnNames(entity, out var columns))
                {
                    Bump((table, SetOf(columns)), 1);
                }
            }
        }

        private void LoadPrimaryKey(string table, Entity entity)
        {
            var columns = entity.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList();

            if (columns.Count > 0)
            {
                _primaryKeys[table] = SetOf(columns);
            }
        }

        private void Clear(string table)
        {
            _primaryKeys.Remove(table);

            foreach (var key in _uniques.Keys.Where(k => k.Table == table).ToList())
            {
                _uniques.Remove(key);
            }
        }

        private void Bump((string Table, string Columns) key, int delta) =>
            _uniques[key] = _uniques.GetValueOrDefault(key) + delta;
    }

    /// <summary>W1 の違反の文の頭（実 DB の総当たりも、DB に依らないこの規則の違反だけを結果へ加える）</summary>
    public const string W1Prefix = "static W1:";

    /// <summary>M1 の違反の文の頭</summary>
    public const string M1Prefix = "static M1:";

    /// <summary>M2 の違反の文の頭</summary>
    public const string M2Prefix = "static M2:";

    /// <summary>D9 の並び（付け直しの後ろへ回す新しい外部キーの追加）の違反の文の頭</summary>
    public const string D9OrderPrefix = "static D9 (order):";

    /// <summary>W2 の違反の文の頭</summary>
    public const string W2Prefix = "static W2:";

    /// <summary>
    /// W2：<see cref="SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey"/> が名指しした一意制約は、計画の文の列で、その表の
    /// 主キーの付与より前に外されている
    /// </summary>
    /// <remarks>
    /// <para>
    /// 警告は「新しい主キーが置き換えるので、この一意制約を外す」と告げる。外す文が計画に無いか、主キーの付与より後ろにあると、同じ列の
    /// 並びに一意制約を 2 つ張れない方言（Oracle の ORA-02261）で主キーの付与が断られる。警告は失敗を予告しない種類
    /// （<see cref="NonPredictingWarnings"/>）で、文を順に当てる規則は主キーの付与と残る一意制約の列集合の重なりを見ないので、警告と
    /// 計画の文の食い違いをここで直接見る。
    /// </para>
    /// <para>
    /// 照合は、警告の表と同じ表の一意制約の削除の文のうち、警告の Detail（「名前 (列, …)」）の末尾がその文の構成列の並びと同じもの
    /// （製品は警告と削除の項目を同じ構成列から作る。Detail を列へ分けて読まないので、括弧やカンマを含む列名でも取り違えない）。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> ReplacedUniquesNotDropped(List<Step> steps, SyncPlan plan)
    {
        foreach (
            var warning in plan.Warnings.Where(w =>
                w.Kind == SyncPlanWarningKind.UniqueConstraintReplacedByPrimaryKey
            )
        )
        {
            var table = Lower(warning.TableName);
            var keyAdd = steps.FindIndex(s =>
                s.Kind == SchemaDiffKind.AlterPrimaryKey
                && s.Section.PrimaryKeyPhase == PrimaryKeyPhase.Add
                && s.Table == table
            );
            var dropped = steps
                .Take(keyAdd < 0 ? steps.Count : keyAdd)
                .Any(s =>
                    s.Kind == SchemaDiffKind.DropUniqueConstraint
                    && s.Table == table
                    && warning.Detail.EndsWith(
                        $"({string.Join(", ", s.Item.UniqueConstraintColumns)})",
                        StringComparison.Ordinal
                    )
                );

            if (!dropped)
            {
                yield return $"{W2Prefix} {warning.Kind}({warning.TableName}: {warning.Detail}) names a unique constraint that the plan does not drop before it adds the primary key";
            }
        }
    }

    /// <summary>
    /// M1：前寄せしたセクション（<see cref="SyncPlanSection.IsMovedFirst"/>）のどれかの文が、計画の順のその位置で断られると予言される（前寄せの後ろへ進まない）
    /// </summary>
    /// <remarks>
    /// 前寄せは「残す外部キーに阻まれて必ず断られる文」を、何も外さないうちに失敗させるために先頭へ移す。移した文が先頭の位置では通る
    /// （両端を別々の型へ変える外部キーの、互換の範囲で広げる子の列の変更など）と、断られる文は元の位置に残り、その前で外した制約が
    /// 暗黙コミットで消えたまま残る。規則が判定できる文（キーの削除＝R1・R3、型を変える列の変更＝R2・R7、
    /// <see cref="SyncDialectCapabilities.SetNullRequiresNullableChildColumn"/> の方言の NOT NULL 化＝R11。前寄せは暗黙コミットの方言だけなので
    /// この宣言の方言では MySQL だけ）を最後に持つ前寄せだけを見る。
    /// 断られるかは測った事実（R7 の <see cref="SyncPlanFuzzDialect.RefusesForeignKeyTypes"/> など）で予言し、製品の宣言
    /// （<see cref="SyncDialectCapabilities.AreForeignKeyCompatibleTypes"/>）が偽でも DB が受ける型の変更の前寄せは免除しない。宣言は
    /// 「真なら DB が必ず受け入れる」保守側（名指し・除外・外し直し）で、宣言が偽の組を「必ず断られる」とみなして前寄せすると、DB が受ける変更が先頭で通り、断られる
    /// 文が後ろに残る（4 回目の効果測定の 4PE2：Oracle が受ける子の小数の精度の変更を前寄せし、断られる親の変更が後ろに残った）。
    /// 判定役が断るか受けるかを測っていない型の組（<see cref="SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes"/>）だけを作る列の変更の前寄せは
    /// 判定しない（取込が持ち帰らない索引の表のキーの削除と同じく、製品は断られるとみなして移し、断られるかを誰も予言できない。
    /// 移した文が通って後ろの文が断られたときに失う物は、表明 1b と D9 が見る）。
    /// </remarks>
    private static IEnumerable<string> MovedFirstNotFailing(
        List<Step> steps,
        int doomedAt,
        IReadOnlyList<Entity> liveEntities,
        SyncDialectCapabilities capabilities,
        IReadOnlyCollection<(string Table, IReadOnlyList<string> Columns)> unimportedIndexes,
        bool movesOntoUnmeasuredTypes
    )
    {
        var movedCount = steps.TakeWhile(s => s.Section.IsMovedFirst).Count();

        if (movedCount == 0)
        {
            yield break;
        }

        var last = steps[movedCount - 1];

        // 取込が持ち帰らない索引のある表のキーの削除は判定しない（計画はその索引を知らないので、索引が外部キーを支えうるキーの削除を
        // 断られるとみなして移す。通っても前に外れる制約は無く、失う物は表明 1b と D9 が見る）
        var keyDropOnUnimportedIndexTable =
            unimportedIndexes.Any(i => Lower(i.Table) == last.Table)
            && (
                last.Kind == SchemaDiffKind.DropUniqueConstraint
                || last.Kind == SchemaDiffKind.AlterPrimaryKey
            );
        var judged =
            !keyDropOnUnimportedIndexTable && last.Kind == SchemaDiffKind.DropUniqueConstraint
            || !keyDropOnUnimportedIndexTable
                && last.Kind == SchemaDiffKind.AlterPrimaryKey
                && last.Section.PrimaryKeyPhase == PrimaryKeyPhase.Drop
            || !movesOntoUnmeasuredTypes
                && last.Kind == SchemaDiffKind.AlterColumn
                && last.Item.Column is { } column
                && liveEntities
                    .FirstOrDefault(e => Lower(e.TableName) == last.Table)
                    ?.Columns.FirstOrDefault(c => Lower(c.Name) == Lower(column.Name))
                    is { } liveColumn
                && (
                    !capabilities.AreSameType(liveColumn.DataType, column.DataType)
                    || capabilities.SetNullRequiresNullableChildColumn
                        && ColumnNullability.AllowsNull(liveColumn)
                        && !ColumnNullability.AllowsNull(column)
                );

        if (judged && (doomedAt < 0 || doomedAt >= movedCount))
        {
            yield return doomedAt < 0
                ? $"{M1Prefix} {last.Describe()} is moved first but is not predicted to fail"
                : $"{M1Prefix} {last.Describe()} is moved first but {steps[doomedAt].Describe()} is the statement predicted to fail";
        }
    }

    /// <summary>
    /// M2 の比べる相手：前寄せした文を、種類の順の位置へ戻した並び（同じ種類の文の前に戻したものと、後ろに戻したもの）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 計画の文は、種類の順（<see cref="StageOf"/>）に並べてから、断られる文だけを先頭へ移す。移す文の前にあった文が、その文を通すための
    /// 前提（同じキーに触る外部キーを外す文など）なら、移した文は前提を追い越したために断られる。元の並びではどの文も断られないのに、
    /// 前寄せした文が断られるのは、前寄せが作った失敗である。
    /// </para>
    /// <para>
    /// 同じ種類の中の元の位置は計画から読めないので、両端の 2 通りを作り、どちらでも失敗が予言されないときだけ違反にする。前寄せの等級
    /// （必ず断られるか、断られるとみなすか）は読まない。
    /// </para>
    /// </remarks>
    private static IEnumerable<IReadOnlyList<Step>> BeforeMoveFirst(
        IReadOnlyList<Step> steps,
        int movedCount
    )
    {
        yield return Restore((rest, moved) => StageOf(rest) >= StageOf(moved));
        yield return Restore((rest, moved) => StageOf(rest) > StageOf(moved));

        IReadOnlyList<Step> Restore(Func<Step, Step, bool> comesAfter)
        {
            var restored = steps.Skip(movedCount).ToList();

            // 後ろの文から戻し、移した文どうしの順を保つ
            foreach (var moved in steps.Take(movedCount).Reverse())
            {
                var index = restored.FindIndex(rest =>
                    comesAfter(rest, moved)
                    || StageOf(rest) == StageOf(moved) && rest.Section.IsMovedFirst
                );
                restored.Insert(index < 0 ? restored.Count : index, moved);
            }

            return restored;
        }
    }

    /// <summary>計画が文を並べる種類の順（製品の並べ方の写しでなく、期待として手で書く）</summary>
    private static int StageOf(Step step) =>
        step.Kind switch
        {
            SchemaDiffKind.DropForeignKey => 0,
            SchemaDiffKind.DropUniqueConstraint => 1,
            SchemaDiffKind.DropTable => 2,
            SchemaDiffKind.AddTable => 3,
            SchemaDiffKind.AddColumn => 4,
            SchemaDiffKind.AlterPrimaryKey
                when step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Drop => 5,
            SchemaDiffKind.AlterColumn => 6,
            SchemaDiffKind.AlterPrimaryKey => 7,
            SchemaDiffKind.DropColumn => 8,
            SchemaDiffKind.AddUniqueConstraint => 9,
            SchemaDiffKind.AddForeignKey => 10,
            _ => 11,
        };

    /// <summary>
    /// D9 の並び：DDL を暗黙コミットする方言で、同じ計画の前の方で外した外部キーの付け直しが、新しい外部キー（DB に無い外部キー）の
    /// 追加より後ろにあるか、付け直しの段（0＝そのまま・1＝参照アクションだけを変える・2＝親の表か列の組を変える）が小さい付け直しが、
    /// 段の大きい付け直しより後ろにある
    /// </summary>
    /// <remarks>
    /// <para>
    /// 計画は列の値を見ないので、新しい外部キーの追加は既存の行（親の無い値）で断られうる。その後ろに置いた付け直しは走らず、外した
    /// 外部キーが消えたまま残る。付け直しはもともと DB にあった制約なので、データでは断られない。候補キーの警告を出した外部キー
    /// （付け直しが断られうるので最後へ回す）は除く。
    /// </para>
    /// <para>
    /// 作り直し（外した外部キーと子の表・名前が同じ付ける文）のうち、外す文の項目（DB の外部キー）と親の表か列の組の集合が違うもの
    /// （定義を変えた作り直し＝段 2）も、新しい親・新しい列の組に無い値の行で断られうる。親の表と列の組の集合が同じで参照アクションだけが
    /// 違う作り直し（段 1）は行のデータでは断られないが、定義で断られる形がある（SQL Server の NOT NULL の子の列への SET NULL など）ので、
    /// そのままの付け直し（段 0）とも分ける。参照アクションは方言が書く実効値で比べる。段の小さい付け直しが段の大きい付け直しの後ろにあれば
    /// 違反にする。身元が子の表と名前だけだったため、同じ名前・同じ列名のまま親の表だけを変える作り直しを「付け直し」に数え、主キーの変更の
    /// 付け直しより前に並べる計画を通していた（4 回目の効果測定の 4PD1）。作り直しが新しい外部キーより後ろにある形は、前と同じく違反にする。
    /// 製品の並べ方（<c>ForeignKeyAddOrder</c>）は読まず、外す文と付ける文の項目から独立に段を求める。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> ReAddsAfterNewAdds(
        List<Step> steps,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var limit = capabilities.IdentifierLengthLimit;
        var warnedForeignKeys = plan
            .Warnings.Where(w =>
                w.Kind
                    is SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey
                        or SyncPlanWarningKind.ForeignKeyNotOnCandidateKey
            )
            .Select(w => $"{Lower(w.TableName)}|{Lower(w.Detail)}")
            .ToHashSet(StringComparer.Ordinal);

        // 外した外部キーの身元・綴りのままの名前と、外す文の項目の定義（DB の外部キーの親の表と列の組の集合）と参照アクション
        var dropped = new List<(string Identity, string Name, string Definition, string Actions)>();
        string? newAdd = null;

        // 付け直しの段（0＝そのまま・1＝参照アクションだけを変える・2＝親の表か列の組を変える）ごとの、最初に現れた付け直しの身元
        var firstOfTier = new string?[3];

        foreach (var step in steps)
        {
            if (
                step.Kind == SchemaDiffKind.DropForeignKey
                && step.DropIdentity(capabilities) is { } d
            )
            {
                dropped.Add(
                    (
                        d,
                        step.ForeignKeyName(limit),
                        step.ForeignKeyDefinition(),
                        step.ForeignKeyActions(capabilities)
                    )
                );
                continue;
            }

            if (
                step.Kind != SchemaDiffKind.AddForeignKey
                || step.AddIdentity(capabilities) is not { } identity
            )
            {
                continue;
            }

            // 大文字小文字だけが違う名前の外部キーが同じ表に 2 本あるときは、綴りの同じほうと組む
            var droppedForeignKey = dropped
                .Where(d => d.Identity == identity)
                .OrderByDescending(d => d.Name == step.ForeignKeyName(limit))
                .FirstOrDefault();

            if (droppedForeignKey.Identity is null)
            {
                newAdd ??= identity;
                continue;
            }

            var warned = warnedForeignKeys.Contains(
                $"{Lower(step.Item.ChildEntity!.TableName)}|{Lower(step.ForeignKeyName(limit))}"
            );
            var tier =
                step.ForeignKeyDefinition() != droppedForeignKey.Definition ? 2
                : step.ForeignKeyActions(capabilities) != droppedForeignKey.Actions ? 1
                : 0;
            var laterTier = Array.FindLastIndex(firstOfTier, t => t is not null);

            if (newAdd is not null && !warned)
            {
                yield return $"{D9OrderPrefix} {identity} is re-added after the new foreign key {newAdd}, whose add can fail on existing rows";
            }
            else if (tier < laterTier && !warned)
            {
                yield return laterTier == 2
                    ? $"{D9OrderPrefix} {identity} is re-added {TierText(tier)} after {firstOfTier[2]}, which is re-added with another parent table or column pairs and can fail on existing rows"
                    : $"{D9OrderPrefix} {identity} is re-added unchanged after {firstOfTier[1]}, which is re-added with other referential actions and can be refused by its definition";
            }

            firstOfTier[tier] ??= identity;
        }

        static string TierText(int tier) =>
            tier == 0 ? "unchanged" : "with other referential actions only";
    }

    /// <summary>
    /// W1：<see cref="SyncPlanWarningKind.ForeignKeyColumnTypeMismatch"/> が DB にある外部キーを名指しするなら、その外部キーに
    /// 「端の型を計画が変え（<see cref="SyncDialectCapabilities.AreSameType"/> で比べる）、同期後にその組の両端が
    /// <see cref="SyncDialectCapabilities.AreForeignKeyCompatibleTypes"/> で合わない」組がある
    /// </summary>
    /// <remarks>
    /// DB は今その外部キーを両端の型のまま受け入れているので、計画が型を変えない組は、外して付け直しても同じ型で通る。型の決まらない
    /// 組の違い（DB が受け入れている型の違い）を数えて「同期後に両端の型が食い違う（付け直せない）」と名指しするのは偽の警告で、
    /// 計画は外部キーを外し直さずに残し、その外部キーに阻まれる文（主キーの解除など）で失敗する。組単位で見るのは、複合外部キーの
    /// ほかの組の型を変えたときに、DB が受け入れている組まで数えた偽の警告が予言された失敗として通っていたため（P5-2 の試運転の
    /// 2 回目の V1）。型を変えた組の互換は製品と同じ方言の宣言で判定する（宣言の値は実 DB の形の行が確かめる）。
    /// 警告が選んだ外部キーの追加・作り直し（スクリプトが付ける名前）を名指しするなら、その項目の組で判定する：「DB が受け入れた組」
    /// （両端とも計画が型を変えず、DB 側の図の外部キーが同じ組を持つ）でなく、同期後に両端が合わない組がある。DB にまだ無い組は
    /// 型を変えない列どうしでも DB が受け入れたことが無いので数える。作り直しは DB にある外部キーと同じ名前を持つので、項目を先に見る
    /// （列ペアを変える作り直しの新しい組は、DB にある外部キーの組では判定できない）。計画が外した作り直しは、DB に同じ名前の古い定義の
    /// 外部キーを残すので、項目の組が合っていても、残る外部キーの組が食い違えば正しい警告とみなす（名前を入れ替える作り直しの片方だけが
    /// 外れた形）。計画に残る作り直しの古い定義は DB に残らないので見ない。
    /// </remarks>
    private static IEnumerable<string> SpuriousTypeMismatchWarnings(
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var warnings = plan
            .Warnings.Where(w => w.Kind == SyncPlanWarningKind.ForeignKeyColumnTypeMismatch)
            .ToList();

        if (warnings.Count == 0)
        {
            yield break;
        }

        var names = ConstraintNames.ResolveForeignKeyNames(
            liveEntities,
            liveRelationships,
            capabilities.IdentifierLengthLimit
        );

        // 計画が書く列の型（列の変更の項目の新しい型）
        var alteredTypes = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (
            var item in plan
                .Sections.Where(s => s.Kind == SchemaDiffKind.AlterColumn)
                .SelectMany(s => s.Items)
                .Where(i => i.ColumnName is not null && i.Column is not null)
        )
        {
            alteredTypes[ColumnKey(Lower(item.TableName), item.ColumnName!)] =
                item.Column!.DataType;
        }

        // DB 側の図の外部キーが持つ組（子の列・親の列）
        var livePairs = new HashSet<(string Child, string Parent)>();

        foreach (var relationship in liveRelationships)
        {
            var parent = liveEntities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
            var child = liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

            if (
                parent is not null
                && child is not null
                && ForeignKeyColumnPairResolver.Resolve(relationship, parent, child) is { } pairs
            )
            {
                foreach (var pair in pairs)
                {
                    livePairs.Add(
                        (
                            ColumnKey(Lower(child.TableName), pair.ChildColumn),
                            ColumnKey(Lower(parent.TableName), pair.ParentColumn)
                        )
                    );
                }
            }
        }

        foreach (var warning in warnings)
        {
            // 選んだ外部キーの追加・作り直しの名指し（スクリプトが付ける名前。計画が型の食い違いで外した項目＝ExcludedItems も見る：
            // 外した項目は呼び出し側の選んだ項目から除かれているが、警告はその項目の新しい組を名指しする＝親の表を変える作り直しは、DB に
            // ある同じ名前の外部キーの組では判定できない）
            var named = selected
                .Concat(plan.ExcludedItems)
                .Where(i =>
                    i.Kind is SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey
                    && i.ChildEntity is not null
                    && i.ParentEntity is not null
                    && Lower(i.ChildEntity.TableName) == Lower(warning.TableName)
                    && Lower(
                        SyncScriptBuilderHelper.ForeignKeyNameToAdd(
                            i,
                            capabilities.IdentifierLengthLimit
                        )
                    ) == Lower(warning.Detail)
                )
                .ToList();

            if (named.Count > 0)
            {
                if (named.Any(HasUnacceptedMismatch))
                {
                    continue;
                }

                // 計画が外した作り直しと同じ名前の外部キーは DB に古い定義のまま残り、警告はその残る外部キーも名指しする。
                // 残る外部キーが本当に食い違うかは、下の DB の外部キーの判定が決める
                if (
                    !named.Any(i =>
                        i.Kind == SchemaDiffKind.AlterForeignKey && plan.ExcludedItems.Contains(i)
                    )
                )
                {
                    yield return $"{W1Prefix} {warning.Kind}({warning.TableName}: {warning.Detail}) names a selected foreign key without a column pair that the database has not accepted and whose ends then do not match";
                    continue;
                }
            }

            // 大文字小文字だけが違う名前の外部キーが同じ表に 2 本あるときは、綴りの同じほうだけを見る
            var hasSameSpelling = liveRelationships.Any(r =>
                names[r] == warning.Detail
                && liveEntities.FirstOrDefault(e => e.Id == r.TargetEntityId) is { } owner
                && Lower(owner.TableName) == Lower(warning.TableName)
            );

            foreach (var relationship in liveRelationships)
            {
                var parent = liveEntities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
                var child = liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

                if (
                    parent is null
                    || child is null
                    || Lower(child.TableName) != Lower(warning.TableName)
                    || Lower(names[relationship]) != Lower(warning.Detail)
                    || hasSameSpelling && names[relationship] != warning.Detail
                    || ForeignKeyColumnPairResolver.Resolve(relationship, parent, child)
                        is not { } pairs
                )
                {
                    continue;
                }

                if (
                    !pairs.Any(p =>
                        (TypeChanges(child, p.ChildColumn) || TypeChanges(parent, p.ParentColumn))
                        && !capabilities.AreForeignKeyCompatibleTypes(
                            PostSyncType(child, p.ChildColumn),
                            PostSyncType(parent, p.ParentColumn)
                        )
                    )
                )
                {
                    yield return $"{W1Prefix} {warning.Kind}({warning.TableName}: {warning.Detail}) names a foreign key without a column pair whose type the plan changes and whose ends then do not match";
                }
            }
        }

        bool TypeChanges(Entity entity, string column) =>
            alteredTypes.TryGetValue(ColumnKey(Lower(entity.TableName), column), out var altered)
            && entity.Columns.FirstOrDefault(c => Lower(c.Name) == Lower(column)) is { } live
            && !capabilities.AreSameType(live.DataType, altered);

        // 組の端の同期後の型（計画が書く型か、live の型）
        string PostSyncType(Entity entity, string column) =>
            alteredTypes.TryGetValue(ColumnKey(Lower(entity.TableName), column), out var altered)
                ? altered
                : entity.Columns.FirstOrDefault(c => Lower(c.Name) == Lower(column))?.DataType
                    ?? string.Empty;

        // 選んだ外部キーの項目に、DB が受け入れた組でなく同期後に両端が合わない組がある
        bool HasUnacceptedMismatch(SchemaDiffItem item) =>
            item.ForeignKeyColumnPairs.Any(pair =>
            {
                var (childType, childDecided) = EndType(item.ChildEntity!, pair.ChildColumn);
                var (parentType, parentDecided) = EndType(item.ParentEntity!, pair.ParentColumn);
                var accepted =
                    !childDecided
                    && !parentDecided
                    && livePairs.Contains(
                        (
                            ColumnKey(Lower(item.ChildEntity!.TableName), pair.ChildColumn),
                            ColumnKey(Lower(item.ParentEntity!.TableName), pair.ParentColumn)
                        )
                    );

                return !accepted
                    && !capabilities.AreForeignKeyCompatibleTypes(childType, parentType);
            });

        // 項目の端の同期後の型と、計画がその型を決めるか（計画が書く型・live の型・live に無い列は図の型＝決める）
        (string Type, bool Decided) EndType(Entity diagramEntity, string column)
        {
            var live = liveEntities
                .FirstOrDefault(e => Lower(e.TableName) == Lower(diagramEntity.TableName))
                ?.Columns.FirstOrDefault(c => Lower(c.Name) == Lower(column));
            var key = ColumnKey(Lower(diagramEntity.TableName), column);

            if (alteredTypes.TryGetValue(key, out var altered))
            {
                return (altered, live is null || !capabilities.AreSameType(live.DataType, altered));
            }

            return live is not null
                ? (live.DataType, false)
                : (
                    diagramEntity
                        .Columns.FirstOrDefault(c => Lower(c.Name) == Lower(column))
                        ?.DataType
                        ?? string.Empty,
                    true
                );
        }
    }

    /// <summary>
    /// D9：断られる文より前に外し、その後ろで付け直す制約（作り直し・主キーの変更・暗黙の外し直し）と、断られる文そのものが付け直す
    /// 外部キー（前の方で外したもの）と、断られる文より後ろの表・列の削除のために先に外した制約
    /// </summary>
    private static IEnumerable<string> DroppedBeforeFailure(
        List<Step> steps,
        int doomedAt,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities,
        string predicted,
        bool dataFailure,
        bool unknownBindings
    )
    {
        var limit = capabilities.IdentifierLengthLimit;
        var selectedSet = new HashSet<SchemaDiffItem>(selected, ReferenceEqualityComparer.Instance);
        var readdedAfter = steps
            .Skip(doomedAt + 1)
            .Select(s => s.AddIdentity(capabilities))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var removalsAfter = steps.Skip(doomedAt + 1).Where(s => s.IsRemoval).ToList();

        // 選んだ一意制約の作り直しが外す制約の身元 → 付ける制約の身元（名前の変わる作り直し〔差分の列の並びの段が畳む〕も、外した一意制約を
        // 付ける文で付け直す。身元は名前を持つので、外す身元と付ける身元が違う。製品の対・付け直しの判定は読まず、選んだ項目から求める）
        var rebuiltUniques = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var item in selected)
        {
            if (
                item.Kind == SchemaDiffKind.AlterUniqueConstraint
                && item.ReplacedUniqueConstraint is { } replaced
            )
            {
                rebuiltUniques.TryAdd(
                    UniqueIdentityOf(replaced, capabilities),
                    UniqueIdentityOf(item, capabilities)
                );
            }
        }

        // 外した制約を、断られる文より後ろの文が付け直すか（同じ身元か、選んだ一意制約の作り直しの付ける身元）
        bool IsReaddedAfter(string identity) =>
            readdedAfter.Contains(identity)
            || rebuiltUniques.TryGetValue(identity, out var rebuilt)
                && readdedAfter.Contains(rebuilt);

        // 付け直しが候補キーを証明できないと事前に警告した外部キー自身は、消えても違反にしない（製品の契約＝警告して実行する。
        // 実 DB の表明 1b の例外と同じ。巻き添えで消える別の制約は数える）
        var warnedForeignKeys = plan
            .Warnings.Where(w =>
                w.Kind
                    is SyncPlanWarningKind.ForeignKeyRebuildMayLoseCandidateKey
                        or SyncPlanWarningKind.ForeignKeyNotOnCandidateKey
            )
            .Select(w => $"{Lower(w.TableName)}|{Lower(w.Detail)}")
            .ToHashSet(StringComparer.Ordinal);

        // 既存の行で断られうる文・列が空でないと通らない変更の前後で外して付け直すと計画が名指しした制約（製品の契約＝名指しして
        // 部分適用を受け入れる。実 DB の表明 1b の例外と同じ）。警告は表と名前だけを持つので、外部キーと一意制約の両方の身元を作る。
        // 受け入れるのは、予言した失敗がデータで断られる文（R10）のときだけ。構造の規則（R1〜R9・R11〜R13）が予言した失敗はデータに依らず
        // 必ず断られるので、計画はその文を先頭へ移すか外し直さないで済ませるべきで、名指しでは足りない
        // 断られるとみなす文の前後の名指し（ConstraintRebuildAroundPresumedRefusal）は、予言した失敗が R3（取込が持ち帰らない索引で
        // 支えられうる子の端のキーの削除）のときだけ受け入れる。製品は取り込まない索引を知らないので、どの子の端の削除が断られるかを
        // 決められず、1 つを前寄せして残りの前後を名指しする。外部キーの結びの事実を 1 つも渡さない Oracle の行（取込では起きない）の、キーの
        // 削除の R1 も同じ。ほかの構造の規則の予言は製品が言い切れるので、名指しでは足りない
        var presumedFailure =
            predicted.Contains(": R3: ", StringComparison.Ordinal)
            || unknownBindings
                && predicted.Contains(": R1: ", StringComparison.Ordinal)
                && steps[doomedAt].DropIdentity(capabilities) is not null;
        var namedAroundRefusable = plan
            .Warnings.Where(w =>
                dataFailure
                    && w.Kind
                        is SyncPlanWarningKind.ConstraintRebuildAroundEmptyColumnChange
                            or SyncPlanWarningKind.ConstraintRebuildAroundLengthLimit
                            or SyncPlanWarningKind.ConstraintRebuildAroundRowDependentChange
                || presumedFailure
                    && w.Kind == SyncPlanWarningKind.ConstraintRebuildAroundPresumedRefusal
            )
            .SelectMany(w =>
            {
                var open = w.Detail.IndexOf(" (", StringComparison.Ordinal);
                var name = Lower(open < 0 ? w.Detail : w.Detail[..open]);
                var table = Lower(w.TableName);
                return name == "primary key"
                    ? new[] { $"PK {table}" }
                    : [$"FK {table}.{name}", $"UQ {table}.{name}"];
            })
            .ToHashSet(StringComparer.Ordinal);

        // 断られる文が、同じ計画の前の方で外した制約の付け直しそのもの（外部キー・作り直す一意制約・主キーの変更の付与）なら、
        // その制約は消えたまま残る（付け直しが候補キーを証明できないと警告した外部キーと、断られうる文として名指しした制約を除く）。
        // この形を数えないと、参照先の唯一の一意制約を同じ計画で外しながら列の変更で外部キーを付け直す同期（最後の付け直しが断られて
        // 外部キーが消える）が、予告の警告があるので予言された失敗として通る
        var failing = steps[doomedAt];

        if (
            failing.AddIdentity(capabilities) is { } failingIdentity
            && steps
                .Take(doomedAt)
                .Any(s =>
                    s.DropIdentity(capabilities) is { } d
                    && (
                        d == failingIdentity
                        || rebuiltUniques.TryGetValue(d, out var rebuilt)
                            && rebuilt == failingIdentity
                    )
                )
            && !namedAroundRefusable.Contains(failingIdentity)
            && !(
                failing.Kind == SchemaDiffKind.AddForeignKey
                && warnedForeignKeys.Contains(
                    $"{Lower(failing.Item.ChildEntity!.TableName)}|{Lower(failing.ForeignKeyName(limit))}"
                )
            )
        )
        {
            yield return $"static D9: {failingIdentity} is dropped before the failing statement, which is its own re-add ({predicted})";
        }

        foreach (var step in steps.Take(doomedAt))
        {
            if (step.DropIdentity(capabilities) is not { } identity)
            {
                continue;
            }

            if (namedAroundRefusable.Contains(identity))
            {
                continue;
            }

            if (
                step.Kind == SchemaDiffKind.DropForeignKey
                && warnedForeignKeys.Contains(
                    $"{Lower(step.Item.ChildEntity!.TableName)}|{Lower(step.ForeignKeyName(limit))}"
                )
            )
            {
                continue;
            }

            if (IsReaddedAfter(identity))
            {
                yield return $"static D9: {identity} is dropped before the failing statement and re-added after it ({predicted})";
                continue;
            }

            // 利用者が選んだ削除は、付け直さないので失敗の前に走ってもよい
            if (selectedSet.Contains(step.Item))
            {
                continue;
            }

            if (removalsAfter.FirstOrDefault(r => step.IsJustifiedBy(r)) is { } removal)
            {
                yield return $"static D9 (rule 4): {identity} is dropped for {removal.Describe()}, which runs after the failing statement ({predicted})";
            }
        }
    }

    /// <summary>
    /// R10：計画の文が、ケースが宣言した既存の行（とモデルの外の依存）で断られる文（<see cref="FuzzLiveSchema.DataFailures"/>）なら、その理由
    /// </summary>
    /// <remarks>
    /// 照合は宣言の種類ごとに、外部キーの追加は子の表と実効名、列の変更は表と列（計算列の参照する列の変更は
    /// <see cref="SyncDialectCapabilities.AlterColumnBlockedByComputedColumn"/> の方言だけ）、一意制約の追加は表と実効名、主キーの付与は表、
    /// 列の追加は表と列（測った事実 <see cref="SyncPlanFuzzDialect.RefusesAddedNotNullColumn"/> の方言と型だけ）、計算列の式が読む列の削除は
    /// 表と列（測った事実 <see cref="SyncPlanFuzzDialect.RefusesDropOfComputedSource"/> の方言だけ）で取る（大文字小文字を無視）。
    /// 宣言した方言の事実で断られない文（暗黙の既定値で埋める MySQL の NOT NULL の列の追加など）は予言しない。
    /// </remarks>
    private static string? DeclaredDataFailure(
        Step step,
        IReadOnlyCollection<FuzzDataFailure>? declared,
        SyncDialectCapabilities capabilities,
        string dialect
    )
    {
        if (declared is null || declared.Count == 0)
        {
            return null;
        }

        var limit = capabilities.IdentifierLengthLimit;
        var table =
            step.Kind == SchemaDiffKind.AddForeignKey && step.Item.ChildEntity is { } child
                ? Lower(child.TableName)
                : step.Table;
        var match = declared.FirstOrDefault(d =>
            Lower(d.Table) == table
            && d.Kind switch
            {
                FuzzDataFailureKind.AddForeignKey => step.Kind == SchemaDiffKind.AddForeignKey
                    && Lower(step.ForeignKeyName(limit)) == Lower(d.Name),
                FuzzDataFailureKind.AlterColumn => step.Kind == SchemaDiffKind.AlterColumn
                    && Lower(step.Item.ColumnName ?? "") == Lower(d.Name),
                FuzzDataFailureKind.AlterComputedSource =>
                    capabilities.AlterColumnBlockedByComputedColumn
                        && step.Kind == SchemaDiffKind.AlterColumn
                        && Lower(step.Item.ColumnName ?? "") == Lower(d.Name),
                FuzzDataFailureKind.AddUniqueConstraint => step.Kind
                    == SchemaDiffKind.AddUniqueConstraint
                    && Lower(
                        UniqueConstraintNaming.Resolve(
                            step.Item.UniqueConstraintName,
                            step.Item.TableName,
                            step.Item.UniqueConstraintColumns,
                            limit
                        )
                    ) == Lower(d.Name),
                FuzzDataFailureKind.AddPrimaryKey => step.Kind == SchemaDiffKind.AlterPrimaryKey
                    && step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Add,
                FuzzDataFailureKind.AddColumn => step.Kind == SchemaDiffKind.AddColumn
                    && SyncPlanFuzzDialect.RefusesAddedNotNullColumn(
                        dialect,
                        step.Item.Column?.DataType ?? ""
                    )
                    && Lower(step.Item.ColumnName ?? "") == Lower(d.Name),
                FuzzDataFailureKind.DropComputedSource =>
                    SyncPlanFuzzDialect.RefusesDropOfComputedSource(dialect)
                        && step.Kind == SchemaDiffKind.DropColumn
                        && Lower(step.Item.ColumnName ?? "") == Lower(d.Name),
                _ => false,
            }
        );

        return match is null ? null : $"R10: declared {match.Kind} refused by existing rows";
    }

    /// <summary>一意制約の項目の身元（表と実効名＝作り直しで構成列が変わっても同じ一意制約）</summary>
    /// <param name="item">一意制約の項目（追加・削除・作り直しの付ける側か、作り直しが置き換える側）</param>
    /// <param name="capabilities">方言の能力</param>
    private static string UniqueIdentityOf(
        SchemaDiffItem item,
        SyncDialectCapabilities capabilities
    ) =>
        $"UQ {Lower(item.TableName)}.{Lower(UniqueConstraintNaming.Resolve(item.UniqueConstraintName, item.TableName, item.UniqueConstraintColumns, capabilities.IdentifierLengthLimit))}";

    /// <summary>計画の 1 項目（セクションと項目）</summary>
    private sealed record Step(SyncPlanSection Section, SchemaDiffItem Item)
    {
        public SchemaDiffKind Kind => Section.Kind;

        public string Table => Lower(Item.TableName);

        public string Describe() =>
            $"{Kind}{(Section.PrimaryKeyPhase == PrimaryKeyPhase.None ? "" : $":{Section.PrimaryKeyPhase}")} {Item.TableName}"
            + (Item.ColumnName is { } column ? $".{column}" : "")
            + (Item.ForeignKeyName is { } name ? $" ({name})" : "")
            + (Item.UniqueConstraintName is { } unique ? $" ({unique})" : "");

        /// <summary>表・列の削除か</summary>
        public bool IsRemoval => Kind is SchemaDiffKind.DropTable or SchemaDiffKind.DropColumn;

        /// <summary>外す制約の身元（外さない項目は null）</summary>
        public string? DropIdentity(SyncDialectCapabilities capabilities) =>
            Kind switch
            {
                SchemaDiffKind.DropForeignKey => ForeignKeyIdentity(capabilities),
                SchemaDiffKind.DropUniqueConstraint => UniqueIdentity(capabilities),
                SchemaDiffKind.AlterPrimaryKey
                    when Section.PrimaryKeyPhase == PrimaryKeyPhase.Drop => $"PK {Table}",
                _ => null,
            };

        /// <summary>足す制約の身元（足さない項目は null）</summary>
        public string? AddIdentity(SyncDialectCapabilities capabilities) =>
            Kind switch
            {
                SchemaDiffKind.AddForeignKey => ForeignKeyIdentity(capabilities),
                SchemaDiffKind.AddUniqueConstraint => UniqueIdentity(capabilities),
                SchemaDiffKind.AlterPrimaryKey
                    when Section.PrimaryKeyPhase == PrimaryKeyPhase.Add => $"PK {Table}",
                _ => null,
            };

        /// <summary>外した制約が、表・列の削除 <paramref name="removal"/> のためのものか</summary>
        public bool IsJustifiedBy(Step removal)
        {
            var columns = Kind switch
            {
                SchemaDiffKind.DropForeignKey => Item
                    .ForeignKeyColumnPairs.Select(p =>
                        $"{Lower(Item.ChildEntity!.TableName)}|{Lower(p.ChildColumn)}"
                    )
                    .Concat(
                        Item.ForeignKeyColumnPairs.Select(p =>
                            $"{Lower(Item.ParentEntity!.TableName)}|{Lower(p.ParentColumn)}"
                        )
                    ),
                SchemaDiffKind.DropUniqueConstraint => Item.UniqueConstraintColumns.Select(c =>
                    $"{Table}|{Lower(c)}"
                ),
                _ => [],
            };
            var tables =
                Kind == SchemaDiffKind.DropForeignKey
                    ? new[]
                    {
                        Lower(Item.ChildEntity!.TableName),
                        Lower(Item.ParentEntity!.TableName),
                    }
                    : [Table];

            return removal.Kind == SchemaDiffKind.DropTable
                ? tables.Contains(removal.Table)
                : columns.Contains($"{removal.Table}|{Lower(removal.Item.ColumnName!)}");
        }

        /// <summary>
        /// 外す・足す外部キーの定義（親の表と、列の組〔子の列と親の列〕の並びを見ない集合。参照アクションは含めない＝データで断られる
        /// かを変えない）。外す文の項目は DB の外部キーの定義を持つ
        /// </summary>
        public string ForeignKeyDefinition() =>
            $"{Lower(Item.ParentEntity!.TableName)}("
            + string.Join(
                ",",
                Item.ForeignKeyColumnPairs.Select(p =>
                        $"{Lower(p.ChildColumn)}>{Lower(p.ParentColumn)}"
                    )
                    .Order(StringComparer.Ordinal)
            )
            + ")";

        /// <summary>
        /// 外す・足す外部キーの参照アクション（方言が書く実効値＝<see cref="SyncDialectCapabilities.EffectiveOnDelete"/>・
        /// <see cref="SyncDialectCapabilities.EffectiveOnUpdate"/>。リレーションを持たない項目は空文字列）
        /// </summary>
        public string ForeignKeyActions(SyncDialectCapabilities capabilities) =>
            Item.Relationship is { } relationship
                ? $"{capabilities.EffectiveOnDelete(relationship.OnDelete)}/{capabilities.EffectiveOnUpdate(relationship.OnUpdate)}"
                : string.Empty;

        /// <summary>外す・足す外部キーの実効名（DDL・同期スクリプトが使う名前）</summary>
        public string ForeignKeyName(IdentifierLengthLimit limit) =>
            SyncScriptBuilderHelper.ForeignKeyNameToAdd(Item, limit);

        /// <summary>
        /// 外部キーの身元（名前を保存する方言は子の表と実効名＝作り直しで列や親が変わっても同じ外部キー。保存しない方言は子の列と親）
        /// </summary>
        private string ForeignKeyIdentity(SyncDialectCapabilities capabilities) =>
            capabilities.PersistsForeignKeyConstraintNames
                ? $"FK {Lower(Item.ChildEntity!.TableName)}.{Lower(ForeignKeyName(capabilities.IdentifierLengthLimit))}"
                : $"FK {Lower(Item.ChildEntity!.TableName)}({string.Join(",", Item.ForeignKeyColumnPairs.Select(p => Lower(p.ChildColumn)))})"
                    + $" -> {Lower(Item.ParentEntity!.TableName)}";

        /// <summary>一意制約の身元（表と実効名＝作り直しで構成列が変わっても同じ一意制約）</summary>
        private string UniqueIdentity(SyncDialectCapabilities capabilities) =>
            UniqueIdentityOf(Item, capabilities);
    }

    /// <summary>外部キーの状態（<paramref name="SetNull"/>＝方言が書く参照アクションの ON DELETE か ON UPDATE が SET NULL）</summary>
    private sealed record ForeignKey(
        string Child,
        IReadOnlyList<string> ChildColumns,
        string Parent,
        IReadOnlyList<string> ParentColumns,
        string Name,
        bool SetNull
    );

    /// <summary>主キー・一意制約の状態（索引になる）</summary>
    private sealed record Key(
        string Table,
        IReadOnlyList<string> Columns,
        string Name,
        bool Primary
    );

    /// <summary>DB 側の制約と列の型の状態</summary>
    private sealed class State(
        string dialect,
        string? tableSchema,
        SyncDialectCapabilities capabilities
    )
    {
        private readonly List<ForeignKey> _foreignKeys = [];
        private readonly List<Key> _keys = [];

        /// <summary>図に入らない DB の制約（無効化された制約・範囲の外を参照する外部キー。表を消すまで名前が残る）</summary>
        private readonly List<ConstraintNameUse> _excludedConstraints = [];

        /// <summary>DB の主キーの今の名前（キーは表。外しても残り、付け直す主キーと主キーの変更が同じ名前を使う）</summary>
        private readonly Dictionary<string, string> _primaryKeyNames = new(StringComparer.Ordinal);

        /// <summary>
        /// Oracle の外部キーが結び付いた親のキー（R1。外部キーは作ったときに列集合の同じキー 1 つへ結び付き、そのキーを外す文はほかのキーが
        /// 残っても断られる＝ORA-02273。2026-12-03 の実測）
        /// </summary>
        private readonly Dictionary<ForeignKey, Key> _bound = new(
            ReferenceEqualityComparer.Instance
        );

        /// <summary>外部キーが作った索引と、取込が持ち帰らない索引（MySQL・表と列）</summary>
        private readonly List<(string Table, IReadOnlyList<string> Columns)> _foreignKeyIndexes =
        [];
        private readonly Dictionary<string, string> _types = new(StringComparer.Ordinal);

        /// <summary>今 NULL を許す列（R11・R13）</summary>
        private readonly HashSet<string> _nullable = new(StringComparer.Ordinal);

        /// <summary>DB 側の図で既定値を持つ列（取込の既定値・R13）</summary>
        private readonly HashSet<string> _defaults = new(StringComparer.Ordinal);

        /// <summary>
        /// DB 側の図の計算列（R14。計画が作る表の計算列の印は数えない＝QuickER の DDL は式を持たず、普通の列として作る）
        /// </summary>
        private readonly HashSet<string> _computed = new(StringComparer.Ordinal);

        /// <summary>
        /// DB 側の図で主キーに入っている計算列（R14。DB が主キーに持てている計算列なので、MySQL では永続の生成列＝主キーの付与を断らない）
        /// </summary>
        private readonly HashSet<string> _keyedComputed = new(StringComparer.Ordinal);

        /// <summary>DB 側の図の MySQL の文字列の列の最大バイト数と文字集合（取込の事実の代わり・R2）</summary>
        private readonly Dictionary<string, SchemaColumnByteLength> _byteLengths = new(
            StringComparer.Ordinal
        );

        /// <summary>
        /// DB 側の図の外部キーが持っていた組と、その時の両端の型（子の列・親の列・子の型・親の型。R8 で DB が受け入れた組を見分ける）
        /// </summary>
        private readonly HashSet<(
            string Child,
            string Parent,
            string ChildType,
            string ParentType
        )> _acceptedPairs = [];

        private IdentifierLengthLimit Limit => capabilities.IdentifierLengthLimit;

        private bool IsMySql => dialect == DialectNames.MySql;

        private bool IsOracle => dialect == DialectNames.Oracle;

        public void Load(
            IReadOnlyList<Entity> entities,
            IReadOnlyList<Relationship> relationships,
            IReadOnlyCollection<SchemaColumnDefault> columnDefaults,
            IReadOnlyCollection<SchemaColumnByteLength> columnByteLengths,
            IReadOnlyCollection<SchemaForeignKeyBinding> foreignKeyBindings,
            IReadOnlyCollection<(string Table, IReadOnlyList<string> Columns)> unimportedIndexes,
            IReadOnlyCollection<ConstraintNameUse> unmodeledNames
        )
        {
            // 取込が持ち帰らない索引も、子の列を先頭に持つ索引として外部キーを支える（R3）
            foreach (var (table, columns) in unimportedIndexes)
            {
                _foreignKeyIndexes.Add((Lower(table), [.. columns.Select(Lower)]));
            }

            foreach (var byteLength in columnByteLengths)
            {
                _byteLengths[ColumnKey(Lower(byteLength.TableName), byteLength.ColumnName)] =
                    byteLength;
            }

            foreach (var columnDefault in columnDefaults)
            {
                _defaults.Add(ColumnKey(Lower(columnDefault.TableName), columnDefault.ColumnName));
            }

            var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
                entities,
                relationships,
                Limit
            );

            foreach (var entity in entities)
            {
                var hasPrimaryKey = entity.GetPrimaryKeyColumnsInOrder().Count > 0;
                var liveNames = unmodeledNames
                    .Where(n => Lower(n.Table) == Lower(entity.TableName))
                    .ToList();

                foreach (var name in liveNames.Where(n => n.Kind == ConstraintNameKind.PrimaryKey))
                {
                    _primaryKeyNames[Lower(entity.TableName)] = name.Name;
                }

                AddTable(
                    entity,
                    uniqueNames,
                    hasPrimaryKey
                        ? liveNames
                            .Where(n => n.Kind == ConstraintNameKind.PrimaryKey)
                            .Select(n => n.Name)
                            .FirstOrDefault()
                        : null
                );
                _excludedConstraints.AddRange(
                    liveNames.Where(n =>
                        !(hasPrimaryKey && n.Kind == ConstraintNameKind.PrimaryKey)
                    )
                );

                foreach (var column in entity.Columns.Where(c => c.IsComputed))
                {
                    _computed.Add(ColumnKey(Lower(entity.TableName), column.Name));
                }

                foreach (
                    var column in entity.GetPrimaryKeyColumnsInOrder().Where(c => c.IsComputed)
                )
                {
                    _keyedComputed.Add(ColumnKey(Lower(entity.TableName), column.Name));
                }
            }

            var names = ConstraintNames.ResolveForeignKeyNames(entities, relationships, Limit);

            foreach (var relationship in relationships)
            {
                var parent = entities.FirstOrDefault(e => e.Id == relationship.SourceEntityId);
                var child = entities.FirstOrDefault(e => e.Id == relationship.TargetEntityId);

                if (
                    parent is null
                    || child is null
                    || ForeignKeyColumnPairResolver.Resolve(relationship, parent, child)
                        is not { } pairs
                )
                {
                    continue;
                }

                var loaded = new ForeignKey(
                    Lower(child.TableName),
                    [.. pairs.Select(p => Lower(p.ChildColumn))],
                    Lower(parent.TableName),
                    [.. pairs.Select(p => Lower(p.ParentColumn))],
                    names[relationship],
                    UsesSetNull(relationship)
                );
                AddForeignKey(loaded);

                // DB の事実があれば、その結び付き先で置き換える（実 DB の取込が読む Oracle の R_CONSTRAINT_NAME）
                if (
                    IsOracle
                    // 綴りの同じ名前を先に引く（大文字小文字だけが違う名前を 2 つ持つ DB で取り違えない）
                    && foreignKeyBindings
                        .OrderByDescending(b => b.ForeignKeyName == loaded.Name)
                        .FirstOrDefault(b =>
                            Lower(b.ChildTableName) == loaded.Child
                            && string.Equals(
                                b.ForeignKeyName,
                                loaded.Name,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        is { } binding
                    && _keys
                        .OrderByDescending(k => k.Name == binding.UniqueConstraintName)
                        .FirstOrDefault(k =>
                            k.Table == loaded.Parent
                            && (
                                binding.BoundToPrimaryKey
                                    ? k.Primary
                                    : !k.Primary
                                        && string.Equals(
                                            k.Name,
                                            binding.UniqueConstraintName,
                                            StringComparison.OrdinalIgnoreCase
                                        )
                            )
                        )
                        is { } boundKey
                )
                {
                    _bound[loaded] = boundKey;
                }

                foreach (var pair in pairs)
                {
                    var childKey = ColumnKey(Lower(child.TableName), pair.ChildColumn);
                    var parentKey = ColumnKey(Lower(parent.TableName), pair.ParentColumn);
                    _acceptedPairs.Add((childKey, parentKey, TypeOf(childKey), TypeOf(parentKey)));
                }
            }
        }

        /// <summary>列の今の型（無ければ空）</summary>
        private string TypeOf(string key) =>
            _types.TryGetValue(key, out var type) ? type : string.Empty;

        /// <summary>列の今の NULL 許容を記録する（<see cref="ColumnNullability.AllowsNull"/>）</summary>
        private void SetNullable(string key, Column column)
        {
            if (ColumnNullability.AllowsNull(column))
            {
                _nullable.Add(key);
            }
            else
            {
                _nullable.Remove(key);
            }
        }

        /// <summary>方言が書く参照アクション（ON DELETE か ON UPDATE）が SET NULL か（製品の SyncPlanner と同じ読み方）</summary>
        private bool UsesSetNull(Relationship relationship) =>
            capabilities.EffectiveOnDelete(relationship.OnDelete)
                == ForeignKeyReferentialAction.SetNull
            || capabilities.EffectiveOnUpdate(relationship.OnUpdate)
                == ForeignKeyReferentialAction.SetNull;

        /// <summary>項目を当てる直前の状態で、DB がその文を断るか（断るなら理由・断らないなら null）</summary>
        public string? Check(Step step) =>
            step.Kind switch
            {
                SchemaDiffKind.DropUniqueConstraint => CheckKeyDrop(
                    FindUnique(
                        step.Table,
                        step.Item.UniqueConstraintName,
                        step.Item.UniqueConstraintColumns
                    )
                ),
                SchemaDiffKind.DropTable => CheckTableDrop(step.Table),
                SchemaDiffKind.AlterPrimaryKey
                    when step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Drop => CheckKeyDrop(
                    _keys.FirstOrDefault(k => k.Primary && k.Table == step.Table)
                ),
                SchemaDiffKind.AlterColumn => CheckAlterColumn(step),
                SchemaDiffKind.AddUniqueConstraint => CheckName(
                    step.Table,
                    UniqueName(step),
                    isForeignKey: false
                ) ?? CheckSameColumnSetKey(step),
                SchemaDiffKind.AlterPrimaryKey
                    when step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Add =>
                    CheckComputedPrimaryKey(step)
                        ?? (
                            IsMySql
                                ? null
                                : CheckName(
                                    step.Table,
                                    KeptPrimaryKeyName(step.Item.TableName),
                                    false
                                )
                        ),
                SchemaDiffKind.AddForeignKey => CheckForeignKeyAdd(step),
                SchemaDiffKind.AddTable => CheckTableAdd(step),
                SchemaDiffKind.DropColumn => CheckColumnDrop(step),
                _ => null,
            };

        public void Apply(Step step)
        {
            var item = step.Item;

            switch (step.Kind)
            {
                case SchemaDiffKind.DropForeignKey:
                    RemoveForeignKey(step);
                    break;
                case SchemaDiffKind.DropUniqueConstraint:
                    if (
                        FindUnique(
                            step.Table,
                            item.UniqueConstraintName,
                            item.UniqueConstraintColumns
                        ) is
                        { } unique
                    )
                    {
                        _keys.Remove(unique);
                    }

                    break;
                case SchemaDiffKind.DropTable:
                    _excludedConstraints.RemoveAll(n => Lower(n.Table) == step.Table);
                    _primaryKeyNames.Remove(step.Table);
                    _keys.RemoveAll(k => k.Table == step.Table);
                    _foreignKeys.RemoveAll(f => f.Child == step.Table);
                    _foreignKeyIndexes.RemoveAll(i => i.Table == step.Table);
                    _computed.RemoveWhere(c =>
                        c.StartsWith(step.Table + "|", StringComparison.Ordinal)
                    );
                    break;
                case SchemaDiffKind.AddTable when item.Entity is { } entity:
                    AddTable(entity, item.UniqueConstraintNames);
                    break;
                case SchemaDiffKind.AddColumn when item.Column is { } column:
                    _types[ColumnKey(step.Table, column.Name)] = column.DataType;
                    SetNullable(ColumnKey(step.Table, column.Name), column);
                    break;
                case SchemaDiffKind.AlterPrimaryKey
                    when step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Drop:
                    // 無効化された主キー（図に入らない）も、同期スクリプトが DB から引いて外す
                    _keys.RemoveAll(k => k.Primary && k.Table == step.Table);
                    _excludedConstraints.RemoveAll(n =>
                        n.Kind == ConstraintNameKind.PrimaryKey && Lower(n.Table) == step.Table
                    );
                    break;
                case SchemaDiffKind.AlterPrimaryKey
                    when step.Section.PrimaryKeyPhase == PrimaryKeyPhase.Add
                        && item.Entity is { } entity:
                    var key = entity.GetPrimaryKeyColumnsInOrder();

                    if (key.Count > 0)
                    {
                        _keys.Add(
                            new Key(
                                step.Table,
                                [.. key.Select(c => Lower(c.Name))],
                                KeptPrimaryKeyName(item.TableName),
                                true
                            )
                        );
                    }

                    break;
                case SchemaDiffKind.AlterColumn when item.Column is { } altered:
                    _types[ColumnKey(step.Table, item.ColumnName!)] = altered.DataType;
                    SetNullable(ColumnKey(step.Table, item.ColumnName!), altered);
                    break;
                case SchemaDiffKind.DropColumn:
                    var dropped = Lower(item.ColumnName!);
                    _keys.RemoveAll(k => k.Table == step.Table && k.Columns.Contains(dropped));
                    _foreignKeys.RemoveAll(f =>
                        (f.Child == step.Table && f.ChildColumns.Contains(dropped))
                        || (f.Parent == step.Table && f.ParentColumns.Contains(dropped))
                    );
                    _types.Remove(ColumnKey(step.Table, dropped));
                    _computed.Remove(ColumnKey(step.Table, dropped));
                    break;
                case SchemaDiffKind.AddUniqueConstraint:
                    _keys.Add(
                        new Key(
                            step.Table,
                            [.. item.UniqueConstraintColumns.Select(Lower)],
                            UniqueName(step),
                            false
                        )
                    );
                    break;
                case SchemaDiffKind.AddForeignKey:
                    AddForeignKey(
                        new ForeignKey(
                            Lower(item.ChildEntity!.TableName),
                            [.. item.ForeignKeyColumnPairs.Select(p => Lower(p.ChildColumn))],
                            Lower(item.ParentEntity!.TableName),
                            [.. item.ForeignKeyColumnPairs.Select(p => Lower(p.ParentColumn))],
                            SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit),
                            item.Relationship is { } added && UsesSetNull(added)
                        )
                    );
                    break;
            }
        }

        // ---- 判定 ----

        /// <summary>
        /// R9：Oracle（同じ列の並びに一意制約を 2 つ張れない＝<see cref="SyncDialectCapabilities.SupportsUniqueConstraintOnPrimaryKey"/> が偽の
        /// 逐次 DDL の方言）で、足す一意制約の列の並びが、その時点で残る一意制約か主キーの列の並び（主キーは主キーの中の順）と同じ（ORA-02261）
        /// </summary>
        /// <remarks>
        /// 一意制約どうしも主キーとも列の並びで比べる（2026-11-29・30 の実測で、Oracle は <c>UNIQUE (a, b)</c> と <c>UNIQUE (b, a)</c> を両方持ち、
        /// 主キー (a, b) と一意制約 (b, a) も両方持て〔どちらの順で作っても受ける〕、同じ並びの 2 つ目を ORA-02261 で断る）。製品も主キーと同じ列の並びの
        /// 一意制約だけを DDL・差分で省き、並び違いの一意制約は作る（並び違いの追加に R9 は当たらない）。
        /// </remarks>
        private string? CheckSameColumnSetKey(Step step)
        {
            if (capabilities.SupportsUniqueConstraintOnPrimaryKey)
            {
                return null;
            }

            var columns = step.Item.UniqueConstraintColumns.Select(Lower).ToList();
            var same = _keys.FirstOrDefault(k =>
                k.Table == step.Table && k.Columns.SequenceEqual(columns)
            );

            return same is null
                ? null
                : $"R9: unique constraint on ({string.Join(", ", columns)}) duplicates {(same.Primary ? "the primary key" : same.Name)}";
        }

        /// <summary>
        /// R14：主キーの付与が DB 側の計算列を含むとき、SQL Server はその列がその時点で NULL 許容なら断り（Msg 8111）、MySQL は計算列なら
        /// 断る（3106＝仮想の生成列。測った事実＝<see cref="SyncPlanFuzzDialect.RefusesPrimaryKeyOnNullableComputedColumn"/>・
        /// <see cref="SyncPlanFuzzDialect.RefusesPrimaryKeyOnComputedColumn"/>）
        /// </summary>
        private string? CheckComputedPrimaryKey(Step step)
        {
            if (step.Item.Entity is not { } entity)
            {
                return null;
            }

            foreach (var column in entity.GetPrimaryKeyColumnsInOrder())
            {
                var key = ColumnKey(step.Table, column.Name);

                if (!_computed.Contains(key))
                {
                    continue;
                }

                // DB 側の図の主キーに入っている計算列は、DB が主キーに持てている（MySQL が主キーに持てるのは永続の生成列だけ）
                if (
                    SyncPlanFuzzDialect.RefusesPrimaryKeyOnComputedColumn(dialect)
                    && !_keyedComputed.Contains(key)
                )
                {
                    return $"R14: the primary key of {step.Table} contains the computed column {Lower(column.Name)}";
                }

                if (
                    SyncPlanFuzzDialect.RefusesPrimaryKeyOnNullableComputedColumn(dialect)
                    && _nullable.Contains(key)
                )
                {
                    return $"R14: the primary key of {step.Table} contains the nullable computed column {Lower(column.Name)}";
                }
            }

            return null;
        }

        /// <summary>R1・R3：主キー・一意制約を消す前に、それに支えられた外部キーが外れている</summary>
        private string? CheckKeyDrop(Key? key)
        {
            if (key is null)
            {
                return null;
            }

            var others = _keys
                .Where(k => !ReferenceEquals(k, key) && k.Table == key.Table)
                .ToList();

            foreach (var fk in _foreignKeys)
            {
                // R1：外部キーを支えるキーを外す（2026-12-03 の実測）。MySQL 8.4 の既定（restrict_fk_on_non_standard_key=ON）は、
                // 参照する列と列も並びも同じキーが残れば通り、参照する列を先頭に持つ長いキーは支えに数えない（外すキーは先頭に持つ
                // ものを数える）。Oracle は結び付いたキーを外すと、列集合の同じほかのキーが残っても断られる。ほかの方言は列集合の同じ
                // キーが残れば通るとみなす（結び付き先の事実を持たない）
                if (fk.Parent == key.Table)
                {
                    var refused =
                        IsMySql
                            ? IsPrefix(fk.ParentColumns, key.Columns)
                                && !others.Any(o => o.Columns.SequenceEqual(fk.ParentColumns))
                        : IsOracle && _bound.TryGetValue(fk, out var bound)
                            ? ReferenceEquals(bound, key)
                        : SameSet(fk.ParentColumns, key.Columns)
                            && !others.Any(o => SameSet(o.Columns, key.Columns));

                    if (refused)
                    {
                        return $"R1: {Describe(key)} is still referenced by {fk.Name}";
                    }
                }

                // R3：MySQL は子の列がこの索引の先頭に並ぶ外部キーの索引も、ほかの索引が支えなければ要る
                if (
                    IsMySql
                    && fk.Child == key.Table
                    && IsPrefix(fk.ChildColumns, key.Columns)
                    && !others.Any(o => IsPrefix(fk.ChildColumns, o.Columns))
                    && !_foreignKeyIndexes.Any(i =>
                        i.Table == key.Table && IsPrefix(fk.ChildColumns, i.Columns)
                    )
                )
                {
                    return $"R3: the index of {Describe(key)} is needed by {fk.Name}";
                }
            }

            return null;
        }

        /// <summary>R1：表を消す前に、ほかの表からの外部キーが外れている</summary>
        private string? CheckTableDrop(string table) =>
            _foreignKeys.FirstOrDefault(f => f.Parent == table && f.Child != table) is { } fk
                ? $"R1: table {table} is still referenced by {fk.Name}"
                : null;

        /// <summary>R6：表の最後の列を消さない（SQL Server 4923・MySQL 1090・Oracle ORA-12983。PostgreSQL は列の無い表を許す）</summary>
        private string? CheckColumnDrop(Step step)
        {
            if (
                dialect is not (DialectNames.SqlServer or DialectNames.MySql or DialectNames.Oracle)
            )
            {
                return null;
            }

            var dropped = ColumnKey(step.Table, step.Item.ColumnName!);
            var prefix = step.Table + "|";

            return _types.Keys.Any(k =>
                k.StartsWith(prefix, StringComparison.Ordinal)
                && !string.Equals(k, dropped, StringComparison.Ordinal)
            )
                ? null
                : $"R6: dropping {dropped.Replace('|', '.')} leaves table {step.Table} without columns";
        }

        /// <summary>
        /// 列の変更が、残す外部キーのその列を含む組の両端を、判定役が断るか受けるかを測っていない組にするか（組が 1 つ以上あり、
        /// どれも <see cref="SyncPlanFuzzDialect.UnmeasuredForeignKeyTypes"/> が真。M1 が前寄せを判定しない形）
        /// </summary>
        /// <param name="step">文（列の変更でなければ偽）</param>
        public bool MakesOnlyUnmeasuredForeignKeyPairs(Step step)
        {
            if (
                step.Kind != SchemaDiffKind.AlterColumn
                || step.Item.Column?.DataType is not { } newType
            )
            {
                return false;
            }

            var altered = ColumnKey(step.Table, Lower(step.Item.ColumnName!));
            var pairs = new List<(string Child, string Parent)>();

            foreach (var kept in _foreignKeys)
            {
                for (var i = 0; i < kept.ChildColumns.Count; i++)
                {
                    var childKey = ColumnKey(kept.Child, kept.ChildColumns[i]);
                    var parentKey = ColumnKey(kept.Parent, kept.ParentColumns[i]);

                    if (childKey != altered && parentKey != altered)
                    {
                        continue;
                    }

                    var childType = childKey == altered ? newType : TypeOf(childKey);
                    var parentType = parentKey == altered ? newType : TypeOf(parentKey);
                    pairs.Add((childType, parentType));
                }
            }

            return SyncPlanFuzzDialect.OnlyUnmeasuredForeignKeyTypes(dialect, capabilities, pairs);
        }

        /// <summary>R2：型の変更の前に、列を含む一意制約・主キー・外部キーが外れている。R7：残す外部キーの組の両端が変更の後も並べられる</summary>
        private string? CheckAlterColumn(Step step)
        {
            var column = Lower(step.Item.ColumnName!);
            var newType = step.Item.Column?.DataType;

            // R14：SQL Server は DB 側の計算列の ALTER COLUMN を断る（Msg 4928。測った事実＝
            // SyncPlanFuzzDialect.RefusesAlterOfComputedColumn。主キーへ入れる計算列の NOT NULL 化が当たる）
            if (
                SyncPlanFuzzDialect.RefusesAlterOfComputedColumn(dialect)
                && _computed.Contains(ColumnKey(step.Table, column))
            )
            {
                return $"R14: {step.Table}.{column} is a computed column, which ALTER COLUMN cannot change";
            }

            // R11：MySQL で、残す SET NULL の外部キーの子の列を NOT NULL にする（1830。SQL Server は外部キーを作るときだけ検査する）
            if (
                IsMySql
                && capabilities.SetNullRequiresNullableChildColumn
                && step.Item.Column is { } target
                && !ColumnNullability.AllowsNull(target)
                && _nullable.Contains(ColumnKey(step.Table, column))
                && _foreignKeys.FirstOrDefault(f =>
                    f.SetNull && f.Child == step.Table && f.ChildColumns.Contains(column)
                )
                    is { } setNull
            )
            {
                return $"R11: {step.Table}.{column} is made NOT NULL while {setNull.Name} sets it to NULL";
            }

            if (
                newType is null
                || !_types.TryGetValue(ColumnKey(step.Table, column), out var oldType)
                || capabilities.AreSameType(oldType, newType)
            )
            {
                return null;
            }

            if (
                capabilities.AlterColumnRequiresKeyConstraintRebuild
                && _keys.FirstOrDefault(k => k.Table == step.Table && k.Columns.Contains(column))
                    is { } key
            )
            {
                return $"R2: {step.Table}.{column} is altered while {Describe(key)} contains it";
            }

            // MySQL は外部キーを張ったまま、可変長の型を長さの頭のバイト数を変えずに伸ばす変更を受ける（測った事実。相手の端との
            // 型の組は R7 が見る）
            if (
                capabilities.AlterColumnRequiresForeignKeyRebuild
                && !SyncPlanFuzzDialect.AcceptsForeignKeyColumnChangeInPlace(
                    dialect,
                    oldType,
                    newType,
                    _byteLengths.GetValueOrDefault(ColumnKey(step.Table, column))
                )
                && _foreignKeys.FirstOrDefault(f =>
                    (f.Child == step.Table && f.ChildColumns.Contains(column))
                    || (f.Parent == step.Table && f.ParentColumns.Contains(column))
                )
                    is { } fk
            )
            {
                return $"R2: {step.Table}.{column} is altered while {fk.Name} uses it";
            }

            // R7：残す外部キーのこの列を含む組の両端が、列の変更の後に DB が必ず断る組になる（測った事実＝
            // SyncPlanFuzzDialect.RefusesForeignKeyTypes。製品の宣言が偽でも DB が受け入れる組は予言しない）
            foreach (var kept in _foreignKeys)
            {
                for (var i = 0; i < kept.ChildColumns.Count; i++)
                {
                    var childKey = ColumnKey(kept.Child, kept.ChildColumns[i]);
                    var parentKey = ColumnKey(kept.Parent, kept.ParentColumns[i]);
                    var altered = ColumnKey(step.Table, column);

                    if (childKey != altered && parentKey != altered)
                    {
                        continue;
                    }

                    var childType = childKey == altered ? newType : TypeOf(childKey);
                    var parentType = parentKey == altered ? newType : TypeOf(parentKey);

                    if (
                        childType.Length > 0
                        && parentType.Length > 0
                        && SyncPlanFuzzDialect.RefusesForeignKeyTypes(
                            dialect,
                            capabilities,
                            childType,
                            parentType
                        )
                    )
                    {
                        return $"R7: {step.Table}.{column} is altered to {newType} while {kept.Name} pairs it with {(childKey == altered ? parentType : childType)}";
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// R4・R5・R8：足す外部キーの名前と、参照する列の集合が親の候補キーか、組の両端の今の型が並べられるか
        /// </summary>
        private string? CheckForeignKeyAdd(Step step)
        {
            var item = step.Item;
            var parent = Lower(item.ParentEntity!.TableName);
            var child = Lower(item.ChildEntity!.TableName);
            var parentColumns = item
                .ForeignKeyColumnPairs.Select(p => Lower(p.ParentColumn))
                .ToList();

            if (!_keys.Any(k => k.Table == parent && SameSet(k.Columns, parentColumns)))
            {
                return $"R5: {SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit)} references {parent}({string.Join(",", parentColumns)}), which is not a key";
            }

            // R8：組の両端の今の型を DB が必ず断る（測った事実＝SyncPlanFuzzDialect.RefusesForeignKeyTypes。MySQL 3780・SQL Server 1778 / 1753・
            // PostgreSQL 42804・Oracle ORA-02267）。
            // DB 側の図の外部キーが同じ型のまま持っていた組（外して付け直す文）は、DB が受け入れたので数えない
            foreach (var pair in item.ForeignKeyColumnPairs)
            {
                var childKey = ColumnKey(child, pair.ChildColumn);
                var parentKey = ColumnKey(parent, pair.ParentColumn);
                var childType = TypeOf(childKey);
                var parentType = TypeOf(parentKey);

                if (
                    childType.Length > 0
                    && parentType.Length > 0
                    && !_acceptedPairs.Contains((childKey, parentKey, childType, parentType))
                    && SyncPlanFuzzDialect.RefusesForeignKeyTypes(
                        dialect,
                        capabilities,
                        childType,
                        parentType
                    )
                )
                {
                    return $"R8: {SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit)} pairs {childKey.Replace('|', '.')} ({childType}) with {parentKey.Replace('|', '.')} ({parentType})";
                }
            }

            // R12：同じ定義の外部キー（子の表・親の表・列の組の集合）を 2 本持てない方言（Oracle の ORA-02275）で、残っている外部キーと同じ
            // 定義を足す
            if (dialect == DialectNames.Oracle)
            {
                var pairs = PairSet(
                    item.ForeignKeyColumnPairs.Select(p =>
                        (Lower(p.ChildColumn), Lower(p.ParentColumn))
                    )
                );

                if (
                    _foreignKeys.FirstOrDefault(f =>
                        f.Child == child
                        && f.Parent == parent
                        && PairSet(f.ChildColumns.Zip(f.ParentColumns)) == pairs
                    ) is
                    { } duplicate
                )
                {
                    return $"R12: {SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit)} has the same definition as {duplicate.Name}";
                }
            }

            // R13：参照アクション SET DEFAULT の外部キーを、子の列がその時点で NOT NULL で既定値を持たないのに足す（SQL Server の
            // Msg 1762。測った事実＝SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault）。選んだ追加と付け直しの両方
            if (
                SyncPlanFuzzDialect.RefusesSetDefaultOnNotNullColumnWithoutDefault(dialect)
                && item.Relationship is { } relationship
                && (
                    capabilities.EffectiveOnDelete(relationship.OnDelete)
                        == ForeignKeyReferentialAction.SetDefault
                    || capabilities.EffectiveOnUpdate(relationship.OnUpdate)
                        == ForeignKeyReferentialAction.SetDefault
                )
                && item
                    .ForeignKeyColumnPairs.Select(p => ColumnKey(child, p.ChildColumn))
                    .FirstOrDefault(key =>
                        _types.ContainsKey(key)
                        && !_nullable.Contains(key)
                        && !_defaults.Contains(key)
                    )
                    is { } notNullWithoutDefault
            )
            {
                return $"R13: {SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit)} sets {notNullWithoutDefault.Replace('|', '.')} to its default, which is NOT NULL without a default";
            }

            return CheckName(
                Lower(item.ChildEntity!.TableName),
                SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, Limit),
                isForeignKey: true
            );

            // 列の組の集合（並びを見ない）
            static string PairSet(IEnumerable<(string Child, string Parent)> pairs) =>
                string.Join(
                    ",",
                    pairs.Select(p => $"{p.Parent}>{p.Child}").Order(StringComparer.Ordinal)
                );
        }

        /// <summary>R4：作る表の主キー・一意制約の名前</summary>
        private string? CheckTableAdd(Step step)
        {
            if (step.Item.Entity is not { } entity)
            {
                return null;
            }

            if (
                !IsMySql
                && entity.GetPrimaryKeyColumnsInOrder().Count > 0
                && CheckName(step.Table, PrimaryKeyName(entity.TableName), false) is { } pk
            )
            {
                return pk;
            }

            // 同期スクリプトと同じく、差分が図全体で決めた名前で作る
            return UniqueConstraintNaming
                .ResolveAll(entity, step.Item.UniqueConstraintNames, Limit)
                .Select(u => CheckName(step.Table, u.Name, false))
                .FirstOrDefault(r => r is not null);
        }

        /// <summary>R4：名前の範囲で重ならないか（範囲の判定は <see cref="NameScopeCollides"/>）</summary>
        /// <remarks>
        /// MySQL の一意制約は、同じ表の外部キーが自分の名前で作った索引ともぶつかる（Duplicate key name）が、R4 はこの組を数えない。
        /// 数えるには、別の索引ができたときに MySQL が黙って外す外部キーの索引と、同期スクリプトが外部キーの削除の後に外す索引の両方を
        /// 写す必要があり、写し違えると DB が通す計画の失敗を予言してしまう（この組は実 DB の行 mysql-synthesized-unique-name-foreign-key が捕まえる）。
        /// MySQL の主キーの索引の名前はいつも PRIMARY なので、主キーの名前は数えない。
        /// </remarks>
        private string? CheckName(string table, string name, bool isForeignKey)
        {
            return NamedConstraints()
                .Any(n =>
                    !(IsMySql && n.Primary)
                    && SameConstraintName(dialect, n.Name, name)
                    && NameScopeCollides(
                        dialect,
                        tableSchema,
                        isForeignKey,
                        table,
                        n.IsForeignKey,
                        n.Table,
                        foreignKeyIndexCollides: false
                    )
                )
                ? $"R4: the name {name} is already used"
                : null;
        }

        /// <summary>今ある主キー・一意制約・外部キーの名前（外部キーは子の表。図に入らない制約も数える）</summary>
        private IEnumerable<(
            string Table,
            string Name,
            bool IsForeignKey,
            bool Primary
        )> NamedConstraints() =>
            _keys
                .Select(k => (k.Table, k.Name, false, k.Primary))
                .Concat(_foreignKeys.Select(f => (f.Child, f.Name, true, false)))
                .Concat(
                    _excludedConstraints.Select(n =>
                        (
                            Lower(n.Table),
                            n.Name,
                            n.Kind == ConstraintNameKind.ForeignKey,
                            n.Kind == ConstraintNameKind.PrimaryKey
                        )
                    )
                );

        // ---- 状態の更新 ----

        private void AddTable(
            Entity entity,
            IReadOnlyDictionary<UniqueConstraint, string>? uniqueNames,
            string? primaryKeyName = null
        )
        {
            var table = Lower(entity.TableName);

            foreach (var column in entity.Columns)
            {
                _types[ColumnKey(table, column.Name)] = column.DataType;
                SetNullable(ColumnKey(table, column.Name), column);
            }

            var key = entity.GetPrimaryKeyColumnsInOrder();

            if (key.Count > 0)
            {
                _keys.Add(
                    new Key(
                        table,
                        [.. key.Select(c => Lower(c.Name))],
                        primaryKeyName ?? PrimaryKeyName(entity.TableName),
                        true
                    )
                );
            }

            foreach (var unique in UniqueConstraintNaming.ResolveAll(entity, uniqueNames, Limit))
            {
                _keys.Add(
                    new Key(table, [.. unique.ColumnNames.Select(Lower)], unique.Name, false)
                );
            }
        }

        private void AddForeignKey(ForeignKey fk)
        {
            _foreignKeys.Add(fk);

            // Oracle は作った順で最初の、列集合の同じキーへ結び付く（状態のキーの並びは作った順）
            if (
                IsOracle
                && _keys.FirstOrDefault(k =>
                    k.Table == fk.Parent && SameSet(k.Columns, fk.ParentColumns)
                )
                    is { } oldest
            )
            {
                _bound[fk] = oldest;
            }

            // MySQL は、子の列を先頭に持つ索引が無ければ外部キーの名前で索引を作る
            if (
                IsMySql
                && !_keys.Any(k => k.Table == fk.Child && IsPrefix(fk.ChildColumns, k.Columns))
                && !_foreignKeyIndexes.Any(i =>
                    i.Table == fk.Child && IsPrefix(fk.ChildColumns, i.Columns)
                )
            )
            {
                _foreignKeyIndexes.Add((fk.Child, fk.ChildColumns));
            }
        }

        private void RemoveForeignKey(Step step)
        {
            var item = step.Item;
            var child = Lower(item.ChildEntity!.TableName);
            var parent = Lower(item.ParentEntity!.TableName);
            var childColumns = item
                .ForeignKeyColumnPairs.Select(p => Lower(p.ChildColumn))
                .ToList();
            var candidates = _foreignKeys
                .Where(f =>
                    f.Child == child
                    && f.Parent == parent
                    && f.ChildColumns.SequenceEqual(childColumns)
                )
                .ToList();
            var named = item.ForeignKeyName is { } name
                ? candidates.FirstOrDefault(f => f.Name == name)
                    ?? candidates.FirstOrDefault(f =>
                        string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)
                    )
                : null;

            if ((named ?? candidates.FirstOrDefault()) is { } removed)
            {
                _foreignKeys.Remove(removed);
            }
        }

        /// <summary>外す一意制約を引く（名前で〔綴りの同じものを先に〕、無ければ同じ列の並び、それも無ければ同じ列集合）</summary>
        /// <remarks>
        /// 名前の無い削除は列の並びを先に見る。列の並びだけが違う一意制約は DB では別の索引で、片方の削除はもう片方を外さない。
        /// </remarks>
        private Key? FindUnique(string table, string? name, IReadOnlyList<string> columns)
        {
            var candidates = _keys.Where(k => !k.Primary && k.Table == table).ToList();
            var lowered = columns.Select(Lower).ToList();

            return (
                    name is null
                        ? null
                        : candidates.FirstOrDefault(k => k.Name == name)
                            ?? candidates.FirstOrDefault(k =>
                                string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase)
                            )
                )
                ?? candidates.FirstOrDefault(k => k.Columns.SequenceEqual(lowered))
                ?? candidates.FirstOrDefault(k => SameSet(k.Columns, lowered));
        }

        private string UniqueName(Step step) =>
            UniqueConstraintNaming.Resolve(
                step.Item.UniqueConstraintName,
                step.Item.TableName,
                step.Item.UniqueConstraintColumns,
                Limit
            );

        /// <summary>作る表の主キーの名前（既定名）</summary>
        private string PrimaryKeyName(string table) => ConstraintNames.PrimaryKey(table, Limit);

        /// <summary>DB にある表に付ける主キーの名前（外した主キーの名前。無ければ既定名）</summary>
        private string KeptPrimaryKeyName(string table) =>
            _primaryKeyNames.GetValueOrDefault(Lower(table)) ?? PrimaryKeyName(table);

        private static string Describe(Key key) =>
            $"{(key.Primary ? "primary key" : "unique constraint")} {key.Name} of {key.Table}({string.Join(",", key.Columns)})";
    }

    /// <summary>
    /// 2 つの制約名が DB で同じ名前か（R4・W3・W5。SQL Server・MySQL は大文字小文字を区別せず、PostgreSQL・Oracle は区別する。製品の宣言
    /// <see cref="SyncDialectCapabilities.ConstraintNamesDistinguishCase"/> は読まない）
    /// </summary>
    /// <remarks>証人は実 DB の段の期待の行 plan-constraint-name-casing-*（PostgreSQL・Oracle が両方の名前を持つ）。</remarks>
    internal static bool SameConstraintName(string dialect, string a, string b) =>
        string.Equals(
            a,
            b,
            dialect is DialectNames.SqlServer or DialectNames.MySql
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal
        );

    /// <summary>
    /// 足す制約と DB の制約の名前が同じとき、方言の名前の範囲で重なるか（R4・W3。方言名で分けた DB の事実で決め、製品の宣言
    /// <see cref="SyncDialectCapabilities.ConstraintNameScope"/> は読まない）
    /// </summary>
    /// <param name="dialect">方言名</param>
    /// <param name="tableSchema">図のスキーマの名前（無ければ <c>null</c>）</param>
    /// <param name="addedIsForeignKey">足す制約が外部キーか（偽なら主キーか一意制約）</param>
    /// <param name="addedTable">足す制約の表（外部キーは子の表）</param>
    /// <param name="liveIsForeignKey">DB の制約が外部キーか</param>
    /// <param name="liveTable">DB の制約の表（外部キーは子の表）</param>
    /// <param name="foreignKeyIndexCollides">
    /// MySQL の同じ表の外部キーと一意制約を重なるとみなすか（外部キーの列に索引が無いと、DB が外部キーと同じ名前の索引を作る。R4 は数えず、
    /// W3 は製品の保守側（除外）の判定として数える）
    /// </param>
    /// <remarks>
    /// <list type="bullet">
    ///   <item>名前の範囲はどれもスキーマの中だけ（<see cref="SameSchema"/>）。証人は実 DB の段の期待の行で、SQL Server は
    ///   realdb-name-collision-same-unique-name-in-two-schemas-is-accepted-sqlserver（一意制約と外部キー）、PostgreSQL・MySQL・Oracle は
    ///   realdb-name-collision-same-names-in-other-schema-are-accepted（PostgreSQL は一意制約・MySQL は外部キー・Oracle は両方）。</item>
    ///   <item>SQL Server・Oracle：スキーマの全制約。</item>
    ///   <item>PostgreSQL：主キー・一意制約はスキーマ（索引の名前）、外部キーは表。</item>
    ///   <item>MySQL：外部キーはスキーマ（データベース）、主キー・一意制約は表。</item>
    ///   <item>SQLite：制約の名前を保存しないので重ならない。</item>
    /// </list>
    /// </remarks>
    internal static bool NameScopeCollides(
        string dialect,
        string? tableSchema,
        bool addedIsForeignKey,
        string addedTable,
        bool liveIsForeignKey,
        string liveTable,
        bool foreignKeyIndexCollides
    )
    {
        if (!SameSchema(dialect, tableSchema, addedTable, liveTable))
        {
            return false;
        }

        var sameTable = Lower(addedTable) == Lower(liveTable);

        return dialect switch
        {
            DialectNames.SqlServer or DialectNames.Oracle => true,
            DialectNames.PostgreSql => sameTable || !addedIsForeignKey && !liveIsForeignKey,
            DialectNames.MySql => addedIsForeignKey && liveIsForeignKey
                || sameTable && (addedIsForeignKey == liveIsForeignKey || foreignKeyIndexCollides),
            _ => false,
        };
    }

    /// <summary>
    /// 2 つの表が同じスキーマにあるか（最初の <c>.</c> で分ける＝<see cref="SchemaQualifiedName"/>）。SQL Server と PostgreSQL の
    /// 修飾の無い名前は、図のスキーマ（無ければ <c>dbo</c>・<c>public</c>）とみなす。Oracle・MySQL は既定のスキーマ（接続のユーザー・データベース）の名前を図が持たないので、
    /// 修飾の無い名前と修飾した名前を同じスキーマとみなす（修飾した名前どうしはスキーマの名前で比べる）
    /// </summary>
    internal static bool SameSchema(string dialect, string? tableSchema, string a, string b)
    {
        var schemaA = SchemaQualifiedName.Split(Lower(a)).Schema;
        var schemaB = SchemaQualifiedName.Split(Lower(b)).Schema;
        var defaultSchema = dialect switch
        {
            DialectNames.SqlServer => Lower(tableSchema ?? "dbo"),
            DialectNames.PostgreSql => Lower(tableSchema ?? "public"),
            _ => null,
        };

        if (defaultSchema is not null)
        {
            return (schemaA ?? defaultSchema) == (schemaB ?? defaultSchema);
        }

        return schemaA is null || schemaB is null || schemaA == schemaB;
    }

    /// <summary>U1 の違反の文の頭</summary>
    public const string U1Prefix = "static U1:";

    /// <summary>
    /// U1：計画の列の変更の文は、DB の列の型・実効の NULL 許容（<see cref="ColumnNullability.AllowsNull"/>）を、選んだ項目が述べた変更と
    /// 主キーの変更の NOT NULL 化のほかに変えない
    /// </summary>
    /// <remarks>
    /// <para>
    /// 実 DB の総当たりの表明 4（取り込み直した DB の列の属性の差＝「type / nullability changed without selection」）を、計画の文と DB 側の図だけで
    /// DB なしに写したもの。NULL 許容の変更は、次のどちらかのときだけ述べたとみなす：(a) 選んだ列の変更（計画が外した項目を除く）が、DB の列が
    /// 計算列でなく（DB の計算列の NULL 許容は差分に出さない）、DB の列と項目の列の実効の NULL 許容が違い、文がその値を書く。(b) 選んだ主キーの
    /// 変更（計画が外した項目を除く）の新しい主キーにその列が入り、文が NOT NULL にする。型の変更は、選んだ列の変更（一部だけ外した項目も含む＝
    /// NULL 許容化だけを外して型の変更を残す代わりの項目は外した項目の一覧に元の項目を載せる）が DB の列と違う型を述べ、文がその型を書くとき。
    /// </para>
    /// <para>
    /// 判定は製品の項目の列の複製（計算列の型の変更の項目の列）を読まず、選んだ項目が DB の列について述べる差（<see cref="SchemaDiffItem.OldColumn"/>
    /// が計算列か・図の列の実効の値）と DB 側の図から独立に決める。この規則が無い間は、選んでいない列の属性を変える文は実 DB の表明 4 だけが
    /// 見ていた：計算列の型の変更の項目の列が図の主キーの印を持ち、MySQL・PostgreSQL の同期スクリプトが選んでいない NOT NULL を書く形
    /// （夜間 46325350292 の MySQL の実 DB の種 1338）を、網は DB なしに捕まえられなかった。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> UnselectedColumnChanges(
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyCollection<SchemaDiffItem> selected,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var excluded = plan.ExcludedItems.ToHashSet(ReferenceEqualityComparer.Instance);

        foreach (
            var item in plan
                .Sections.Where(s => s.Kind == SchemaDiffKind.AlterColumn)
                .SelectMany(s => s.Items)
                .Where(i => i.ColumnName is not null && i.Column is not null)
        )
        {
            var table = Lower(item.TableName);
            var live = liveEntities
                .FirstOrDefault(e => Lower(e.TableName) == table)
                ?.Columns.FirstOrDefault(c => Lower(c.Name) == Lower(item.ColumnName!));

            if (live is null)
            {
                continue;
            }

            var where = $"{item.TableName}.{item.ColumnName}";
            var stated = selected
                .Where(s =>
                    s.Kind == SchemaDiffKind.AlterColumn
                    && s.Column is not null
                    && s.OldColumn is not null
                    && Lower(s.TableName) == table
                    && s.ColumnName is not null
                    && Lower(s.ColumnName) == Lower(item.ColumnName!)
                )
                .ToList();

            if (!capabilities.AreSameType(live.DataType, item.Column!.DataType))
            {
                var declared = stated.Any(s =>
                    !capabilities.AreSameType(s.OldColumn!.DataType, s.Column!.DataType)
                    && capabilities.AreSameType(s.Column.DataType, item.Column.DataType)
                );

                if (!declared)
                {
                    yield return $"{U1Prefix} AlterColumn {where} changes the type without a selected item that states it: {live.DataType} -> {item.Column.DataType}";
                }
            }

            var liveNull = ColumnNullability.AllowsNull(live);
            var stepNull = ColumnNullability.AllowsNull(item.Column);

            if (liveNull == stepNull)
            {
                continue;
            }

            var declaredByAlter = stated.Any(s =>
                !excluded.Contains(s)
                && !s.OldColumn!.IsComputed
                && ColumnNullability.AllowsNull(s.Column!) == stepNull
            );
            var declaredByKey =
                !stepNull
                && selected.Any(s =>
                    s.Kind == SchemaDiffKind.AlterPrimaryKey
                    && !excluded.Contains(s)
                    && Lower(s.TableName) == table
                    && s.Entity is not null
                    && s.Entity.GetPrimaryKeyColumnsInOrder()
                        .Any(c => Lower(c.Name) == Lower(item.ColumnName!))
                );

            if (!declaredByAlter && !declaredByKey)
            {
                yield return $"{U1Prefix} AlterColumn {where} changes the nullability without a selected item that states it: {(liveNull ? "NULL" : "NOT NULL")} -> {(stepNull ? "NULL" : "NOT NULL")}";
            }
        }
    }

    /// <summary>W3 の違反の文の頭</summary>
    public const string W3Prefix = "static W3:";

    /// <summary>
    /// W3：計画が名前の重なり（同期後も残る DB の制約と同じ名前）で外して名指しした項目は、方言の名前の範囲（<see cref="NameScopeCollides"/>・
    /// MySQL の同じ表の外部キーと一意制約も重なるとみなす）で本当に重なる。重ならないなら、DB が受ける追加を外しすぎている
    /// </summary>
    /// <remarks>
    /// <para>
    /// 名前の重なりの除外の警告は <see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/>（予告しない種類）で、Detail は
    /// 「名前 (表.名前, …)」（表の追加は一意制約ごとの「名前 (表.名前, …)」をカンマで並べる）。名前の重なりの欄は「.名前」で終わり、前の
    /// 部分が DB 側の図にあるその名前の外部キーか一意制約の表であるもの。外す理由がほかにもある（欄に列・表・主キーの欄がある）項目は
    /// 判定しない。名前を Detail から読むので、名前に「 (」「, 」「)」を含む制約は判定しない（生成器と期待の行は作らない）。
    /// </para>
    /// <para>
    /// 静的な規則は外した項目を見ないので、外しすぎは予言にも D9 にも現れない（4 回目の効果測定の 4PB2：製品の名前の範囲がスキーマを見ず、
    /// 別のスキーマの同じ名前の一意制約・外部キーとの重なりで追加を外していた）。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> NameScopeOverExclusions(
        string dialect,
        string? tableSchema,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var limit = capabilities.IdentifierLengthLimit;
        var warnings = plan
            .Warnings.Where(w => w.Kind == SyncPlanWarningKind.SelectedItemRequiresUnselectedItem)
            .ToList();

        if (warnings.Count == 0 || plan.ExcludedItems.Count == 0)
        {
            yield break;
        }

        // DB 側の図の外部キー・一意制約の実効名（表は小文字）
        var live = new List<(string Table, string Name, bool IsForeignKey)>();
        var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
            liveEntities,
            liveRelationships,
            limit
        );

        foreach (var entity in liveEntities)
        {
            live.AddRange(
                UniqueConstraintNaming
                    .ResolveAll(entity, uniqueNames, limit)
                    .Select(u => (Lower(entity.TableName), u.Name, false))
            );
        }

        foreach (
            var (relationship, name) in ConstraintNames.ResolveForeignKeyNames(
                liveEntities,
                liveRelationships,
                limit
            )
        )
        {
            if (liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId) is { } child)
            {
                live.Add((Lower(child.TableName), name, true));
            }
        }

        foreach (var warning in warnings)
        {
            var table = Lower(warning.TableName);

            // 欄の制約名は綴りのまま読む（大文字小文字だけ違う名前が重なるかは方言で違う）
            var groups = System
                .Text.RegularExpressions.Regex.Matches(
                    warning.Detail,
                    @"(?:^|, )(?<name>[^\s(),]+) \((?<list>[^()]*)\)",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant
                )
                .Select(m => (Name: m.Groups["name"].Value, List: m.Groups["list"].Value))
                .ToList();

            if (groups.Count == 0)
            {
                continue;
            }

            // 外した項目（表の追加は一意制約ごとの欄・外部キーと一意制約は名前が欄の名前）
            var tableAdd = plan.ExcludedItems.Any(i =>
                i.Kind == SchemaDiffKind.AddTable && Lower(i.TableName) == table
            );
            bool? addedIsForeignKey = null;
            var excludedKind = SchemaDiffKind.AddTable;

            if (!tableAdd)
            {
                var item = plan.ExcludedItems.FirstOrDefault(i =>
                    Lower(i.TableName) == table && ExcludedName(i) == Lower(groups[0].Name)
                );

                if (item is null || groups.Count != 1)
                {
                    continue;
                }

                addedIsForeignKey =
                    item.Kind is SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey;
                excludedKind = item.Kind;
            }

            var judged = new List<bool>();

            foreach (var (name, list) in groups)
            {
                var entries = list.Split(", ");
                var named = entries
                    .Select(e =>
                        e.EndsWith("." + name, StringComparison.OrdinalIgnoreCase)
                            ? Lower(e[..^(name.Length + 1)])
                            : null
                    )
                    .ToList();

                // 外す理由がほかにもある（列・表・主キーの欄）か、欄が DB 側の図の制約を指さない欄は判定しない
                if (
                    named.Any(t =>
                        t is null
                        || !live.Any(l =>
                            l.Table == t
                            && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                )
                {
                    judged.Clear();
                    break;
                }

                judged.Add(
                    named.Any(t =>
                        live.Any(l =>
                            l.Table == t
                            && SameConstraintName(dialect, l.Name, name)
                            && NameScopeCollides(
                                dialect,
                                tableSchema,
                                addedIsForeignKey ?? false,
                                table,
                                l.IsForeignKey,
                                l.Table,
                                foreignKeyIndexCollides: true
                            )
                        )
                    )
                );
            }

            if (judged.Count > 0 && !judged.Any(collides => collides))
            {
                yield return $"{W3Prefix} {excludedKind} {table} is excluded for the name collision ({warning.Detail}), which the dialect's name scope does not have";
            }
        }

        // 外した外部キー・一意制約の実効名（小文字）
        string? ExcludedName(SchemaDiffItem item) =>
            item.Kind switch
            {
                SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey => Lower(
                    SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, limit)
                ),
                SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint => Lower(
                    UniqueConstraintNaming.Resolve(
                        item.UniqueConstraintName,
                        item.TableName,
                        item.UniqueConstraintColumns,
                        limit
                    )
                ),
                _ => null,
            };
    }

    /// <summary>W5 の違反の文の頭</summary>
    public const string W5Prefix = "static W5:";

    /// <summary>
    /// W5：計画が、作る制約どうしの名前の重なりで外して名指しした項目は、その名前の制約を本当に作り、名指しした表の、計画が作る制約（か、外した
    /// 項目自身のほかの制約）と、方言の名前の範囲で重なる。どれかが成り立たなければ、DB が受ける項目を外しすぎている
    /// </summary>
    /// <remarks>
    /// <para>
    /// 警告は <see cref="SyncPlanWarningKind.ConstraintNameCollision"/>（予告しない種類）で、Detail は「名前 (その名前の制約を作る表, …)」を「, 」で
    /// 並べたもの。項目が作る制約の名前は W6 と同じ <see cref="CreatedNames"/>、名前の比べ方と範囲は R4 と同じ
    /// <see cref="SameConstraintName"/>・<see cref="NameScopeCollides"/>。MySQL の同じ表の外部キーと一意制約は、製品の保守側（除外）を許す。
    /// </para>
    /// <para>
    /// 残した項目が同じ周の後ろの規則か後の周で外れると、外した項目は重なる相手を失い、計画は DB が受ける項目を外したまま残る。静的な規則は
    /// 外した項目を見ないので、外しすぎは予言にも D9 にも現れない。重なる制約を計画が作らない名指しを違反にして、この形を名指しする。
    /// </para>
    /// <para>
    /// 例外は 1 つだけ（<see cref="KeepsKeyRecreatedUnderSameName"/>）：目標の図が同じ表に同じ名前の一意制約を 2 本持ち、片方の作り直しが、
    /// もう片方の追加と同じ列の集合を DB から外す形。どちらも外して DB の一意制約を残すのが正しく、作り直しを戻すと一意性が消える。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> CollidingNameOverExclusions(
        string dialect,
        string? tableSchema,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyCollection<ConstraintNameUse> unmodeledNames,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var limit = capabilities.IdentifierLengthLimit;
        var planned = plan.Sections.SelectMany(section => section.Items).ToList();

        foreach (
            var warning in plan.Warnings.Where(w =>
                w.Kind == SyncPlanWarningKind.ConstraintNameCollision
            )
        )
        {
            var table = Lower(warning.TableName);
            var groups = NamedConstraints(warning.Detail);

            if (groups.Count == 0)
            {
                yield return $"{W5Prefix} {table} is named with an unreadable detail ({warning.Detail})";
                continue;
            }

            foreach (var (name, tables) in groups)
            {
                // 外した項目ごとの、その名前の制約
                var added = plan
                    .ExcludedItems.Where(i => Lower(i.TableName) == table)
                    .Select(i =>
                        (
                            Item: i,
                            Names: CreatedNames(dialect, liveEntities, unmodeledNames, limit, i)
                                .Where(c => SameConstraintName(dialect, c.Name, name))
                                .ToList()
                        )
                    )
                    .Where(a => a.Names.Count > 0)
                    .ToList();

                if (added.Count == 0)
                {
                    yield return $"{W5Prefix} {table} is named with {name}, which no excluded item of the table creates";
                    continue;
                }

                foreach (var other in tables)
                {
                    var itself = Lower(other) == table && added.Any(a => a.Names.Count > 1);
                    var partner = planned
                        .Where(i => Lower(i.TableName) == Lower(other))
                        .SelectMany(i =>
                            CreatedNames(dialect, liveEntities, unmodeledNames, limit, i)
                        )
                        .Any(p =>
                            SameConstraintName(dialect, p.Name, name)
                            && added
                                .SelectMany(a => a.Names)
                                .Any(c =>
                                    NameScopeCollides(
                                        dialect,
                                        tableSchema,
                                        c.IsForeignKey,
                                        table,
                                        p.IsForeignKey,
                                        other,
                                        foreignKeyIndexCollides: true
                                    )
                                )
                        );

                    if (
                        !itself
                        && !partner
                        && !(
                            Lower(other) == table
                            && KeepsKeyRecreatedUnderSameName([.. added.Select(a => a.Item)])
                        )
                    )
                    {
                        yield return $"{W5Prefix} {table} is excluded for the name {name} of {other}, but the plan creates no constraint of {other} that shares the name in the dialect's name scope";
                    }
                }
            }
        }
    }

    /// <summary>
    /// 同じ表の同じ名前で外した項目の全部が、「DB の一意制約を外す作り直し」と「その列の集合を作るはずだった追加」の組に入るか（W5 の例外）
    /// </summary>
    /// <param name="excluded">同じ表の、同じ名前の制約を作る、外した項目の全部</param>
    /// <remarks>組に入らない項目が 1 つでもあれば偽（その項目の外しすぎを、組が隠さない）。</remarks>
    private static bool KeepsKeyRecreatedUnderSameName(IReadOnlyList<SchemaDiffItem> excluded)
    {
        var pairs = (
            from rebuild in excluded
            where rebuild.Kind == SchemaDiffKind.AlterUniqueConstraint
            from added in excluded
            where
                added.Kind == SchemaDiffKind.AddUniqueConstraint
                && rebuild.ReplacedUniqueConstraint is { } replaced
                && SameSet(
                    [.. replaced.UniqueConstraintColumns.Select(Lower)],
                    [.. added.UniqueConstraintColumns.Select(Lower)]
                )
            select (Rebuild: rebuild, Added: added)
        ).ToList();

        return excluded.Count > 0
            && excluded.All(i =>
                pairs.Any(p => ReferenceEquals(p.Rebuild, i) || ReferenceEquals(p.Added, i))
            );
    }

    /// <summary>名前の重なりの警告の Detail（「名前 (表, …)」を「, 」で並べたもの）を、名前と表の組へ分ける（W5・W6）</summary>
    /// <remarks>名前に空白・「(」・「)」・「,」を含む制約は生成器も期待の行も作らない。読めなければ空。</remarks>
    private static List<(string Name, string[] Tables)> NamedConstraints(string detail) =>
        [
            .. System
                .Text.RegularExpressions.Regex.Matches(
                    detail,
                    @"(?:^|, )(?<name>[^\s(),]+) \((?<list>[^()]*)\)",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant
                )
                .Select(m => (m.Groups["name"].Value, m.Groups["list"].Value.Split(", "))),
        ];

    /// <summary>W6 の違反の文の頭</summary>
    public const string W6Prefix = "static W6:";

    /// <summary>
    /// W6：計画が DB にある制約との名前の重なりで外して名指しした項目は、名指しした表の制約と、方言の名前の範囲で本当に重なる。名指しの種類は
    /// 最後の計画と合う（「この同期が外す」は、相手がどれも計画が外す主キーで、外した後にその名前を付け直さないときだけ。そのとき「DB に残る」と
    /// 言わない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 警告は <see cref="SyncPlanWarningKind.ConstraintNameHeldInDatabase"/> と
    /// <see cref="SyncPlanWarningKind.ConstraintNameFreedByThisSync"/>（どちらも予告しない種類）で、Detail は「名前 (表, …)」を「, 」で並べたもの。
    /// 名前に「 (」「, 」「)」を含む制約は作らない。
    /// </para>
    /// <para>
    /// 静的な規則は外した項目を見ないので、外しすぎは予言にも D9 にも現れない。外し足りない形は R4 が断られる文として予言する。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> HeldNameOverExclusions(
        string dialect,
        string? tableSchema,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyList<Relationship> liveRelationships,
        IReadOnlyCollection<ConstraintNameUse> unmodeledNames,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var warnings = plan
            .Warnings.Where(w =>
                w.Kind
                    is SyncPlanWarningKind.ConstraintNameHeldInDatabase
                        or SyncPlanWarningKind.ConstraintNameFreedByThisSync
            )
            .ToList();

        if (warnings.Count == 0)
        {
            yield break;
        }

        var limit = capabilities.IdentifierLengthLimit;
        var uniqueNames = ConstraintNames.ResolveUniqueConstraintNames(
            liveEntities,
            liveRelationships,
            limit
        );
        var live = new List<ConstraintNameUse>(unmodeledNames);
        live.AddRange(
            liveEntities.SelectMany(e =>
                UniqueConstraintNaming
                    .ResolveAll(e, uniqueNames, limit)
                    .Select(u => new ConstraintNameUse(
                        u.Name,
                        e.TableName,
                        ConstraintNameKind.UniqueConstraint
                    ))
            )
        );

        foreach (
            var (relationship, name) in ConstraintNames.ResolveForeignKeyNames(
                liveEntities,
                liveRelationships,
                limit
            )
        )
        {
            if (liveEntities.FirstOrDefault(e => e.Id == relationship.TargetEntityId) is { } child)
            {
                live.Add(
                    new ConstraintNameUse(name, child.TableName, ConstraintNameKind.ForeignKey)
                );
            }
        }

        var planned = plan.Sections.SelectMany(section => section.Items).ToList();

        foreach (var warning in warnings)
        {
            var table = Lower(warning.TableName);
            var groups = NamedConstraints(warning.Detail);

            if (groups.Count == 0)
            {
                yield return $"{W6Prefix} {table} is named with an unreadable detail ({warning.Detail})";
                continue;
            }

            // 外した項目が作るその名前の制約が外部キーか（表の追加・主キーの変更・一意制約は偽。外した項目が無ければ null）
            var freed = true;

            foreach (var (name, tables) in groups)
            {
                var added = plan
                    .ExcludedItems.Where(i => Lower(i.TableName) == table)
                    .SelectMany(i => CreatedNames(dialect, liveEntities, unmodeledNames, limit, i))
                    .Where(c => string.Equals(c.Name, name, StringComparison.Ordinal))
                    .ToList();

                if (added.Count == 0)
                {
                    yield return $"{W6Prefix} {table} is named with {name}, which no excluded item of the table creates";
                    freed = false;
                    continue;
                }

                foreach (var other in tables)
                {
                    var partners = live.Where(l =>
                            Lower(l.Table) == Lower(other)
                            && SameConstraintName(dialect, l.Name, name)
                            && added.Any(c =>
                                NameScopeCollides(
                                    dialect,
                                    tableSchema,
                                    c.IsForeignKey,
                                    table,
                                    l.Kind == ConstraintNameKind.ForeignKey,
                                    l.Table,
                                    foreignKeyIndexCollides: true
                                )
                            )
                        )
                        .ToList();

                    if (partners.Count == 0)
                    {
                        yield return $"{W6Prefix} {table} is excluded for the name {name}, which {other} does not hold in the dialect's name scope";
                        freed = false;
                        continue;
                    }

                    // 相手が計画の外す主キーだけで、同じ名前の主キーを計画が作り直さないか
                    freed &=
                        partners.All(l => l.Kind == ConstraintNameKind.PrimaryKey)
                        && planned.Any(i =>
                            i.Kind == SchemaDiffKind.AlterPrimaryKey
                            && Lower(i.TableName) == Lower(other)
                        )
                        && !planned.Any(i =>
                            i.Kind is SchemaDiffKind.AddTable or SchemaDiffKind.AlterPrimaryKey
                            && CreatedNames(dialect, liveEntities, unmodeledNames, limit, i)
                                .Any(c =>
                                    SameConstraintName(dialect, c.Name, name)
                                    && NameScopeCollides(
                                        dialect,
                                        tableSchema,
                                        c.IsForeignKey,
                                        i.TableName,
                                        added.All(a => a.IsForeignKey),
                                        table,
                                        foreignKeyIndexCollides: false
                                    )
                                )
                        );
                }
            }

            var saysFreed = warning.Kind == SyncPlanWarningKind.ConstraintNameFreedByThisSync;

            if (saysFreed != freed)
            {
                yield return $"{W6Prefix} {table} is named as {warning.Kind} ({warning.Detail}), but the plan {(freed ? "frees" : "does not free")} the name";
            }
        }
    }

    /// <summary>項目が作る制約の名前と、それが外部キーか（W5・W6。製品の宣言を読まない独立の写し）</summary>
    /// <remarks>
    /// 足す表と、DB に主キーの名前の無い表の主キーは PK_ ＋ 安全化した表名、DB に主キーのある表はその今の名前（MySQL の主キーの名前はいつも
    /// PRIMARY なので数えない）。SQL Server の主キーの列の変更は主キーを付け直す。
    /// </remarks>
    private static IEnumerable<(string Name, bool IsForeignKey)> CreatedNames(
        string dialect,
        IReadOnlyList<Entity> liveEntities,
        IReadOnlyCollection<ConstraintNameUse> unmodeledNames,
        IdentifierLengthLimit limit,
        SchemaDiffItem item
    )
    {
        var defaultName = ConstraintNames.PrimaryKey(item.TableName, limit);
        var keptName =
            unmodeledNames
                .Where(n =>
                    n.Kind == ConstraintNameKind.PrimaryKey
                    && Lower(n.Table) == Lower(item.TableName)
                )
                .Select(n => n.Name)
                .FirstOrDefault()
            ?? defaultName;

        switch (item.Kind)
        {
            case SchemaDiffKind.AlterColumn
                when dialect == DialectNames.SqlServer
                    && liveEntities.Any(e =>
                        Lower(e.TableName) == Lower(item.TableName)
                        && e.Columns.Any(c =>
                            c.IsPrimaryKey && Lower(c.Name) == Lower(item.ColumnName ?? "")
                        )
                    ):
                yield return (keptName, false);
                break;
            case SchemaDiffKind.AddTable or SchemaDiffKind.AlterPrimaryKey:
                if (
                    dialect != DialectNames.MySql
                    && item.Entity?.Columns.Any(c => c.IsPrimaryKey) == true
                )
                {
                    yield return (
                        item.Kind == SchemaDiffKind.AddTable ? defaultName : keptName,
                        false
                    );
                }

                if (item.Kind == SchemaDiffKind.AddTable && item.Entity is { } entity)
                {
                    foreach (
                        var unique in UniqueConstraintNaming.ResolveAll(
                            entity,
                            item.UniqueConstraintNames,
                            limit
                        )
                    )
                    {
                        yield return (unique.Name, false);
                    }
                }

                break;
            case SchemaDiffKind.AddForeignKey or SchemaDiffKind.AlterForeignKey:
                yield return (SyncScriptBuilderHelper.ForeignKeyNameToAdd(item, limit), true);
                break;
            case SchemaDiffKind.AddUniqueConstraint or SchemaDiffKind.AlterUniqueConstraint:
                yield return (
                    UniqueConstraintNaming.Resolve(
                        item.UniqueConstraintName,
                        item.TableName,
                        item.UniqueConstraintColumns,
                        limit
                    ),
                    false
                );
                break;
        }
    }

    /// <summary>W4 の違反の文の頭</summary>
    public const string W4Prefix = "static W4:";

    /// <summary>
    /// W4：計画が同期後も残る DB の一意制約を前提に外して名指しした一意制約の追加・作り直しは、名指しした DB の一意制約と同じ列の並びを持つ。
    /// 並びが違えば、DB が別の制約として持てる一意制約の追加を外しすぎている
    /// </summary>
    /// <remarks>
    /// <para>
    /// 残る一意制約の重なりの除外の警告は <see cref="SyncPlanWarningKind.SelectedItemRequiresUnselectedItem"/>（予告しない種類）で、Detail は
    /// 「追加する制約の名前 (残る DB の一意制約の名前, …)」。欄に「.」を含むもの（名前の重なり＝W3・足りない列）と「PRIMARY KEY」（主キーの
    /// 前提）がある項目は、外す理由がほかにもあるので判定しない。名指しした名前の一意制約が DB 側の図に見つからない欄も判定しない。
    /// </para>
    /// <para>
    /// 5 方言とも、列の並びだけが違う一意制約を別の制約として持つ（Oracle も同じ並びの 2 つ目だけを ORA-02261 で断る）。製品は残る一意制約の
    /// 重なりを列の並びで比べる（<c>src/QuickER.Provider/CLAUDE.md</c>「一意制約の差分」）。列集合で比べると、残る (a, b) を前提に (b, a) の追加を
    /// 外して名指しする外しすぎになり、静的な規則は外した項目を見ないので予言にも D9 にも現れない。比べ方は列名の並びを
    /// <see cref="SchemaNames.AreSame"/> で 1 つずつ（製品の比べ方を呼ばない）。同じ名前の外した項目が 2 つ以上あれば、どれか 1 つの並びが
    /// 同じならよい（警告は名前だけで項目を指す）。
    /// </para>
    /// </remarks>
    private static IEnumerable<string> RemainingUniqueOverExclusions(
        IReadOnlyList<Entity> liveEntities,
        SyncPlan plan,
        SyncDialectCapabilities capabilities
    )
    {
        var limit = capabilities.IdentifierLengthLimit;

        foreach (
            var warning in plan.Warnings.Where(w =>
                w.Kind == SyncPlanWarningKind.SelectedItemRequiresUnselectedItem
            )
        )
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                warning.Detail,
                @"^(?<name>[^\s(),]+) \((?<list>[^()]*)\)$",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant
            );

            if (!match.Success)
            {
                continue;
            }

            var name = match.Groups["name"].Value;
            var entries = match.Groups["list"].Value.Split(", ");

            if (entries.Any(e => e.Contains('.', StringComparison.Ordinal) || e == "PRIMARY KEY"))
            {
                continue;
            }

            var table = Lower(warning.TableName);
            // 目標の図が同じ名前の一意制約を 2 本持つと、同じ名前の外した項目が 2 つ以上ある
            var items = plan
                .ExcludedItems.Where(i =>
                    i.Kind
                        is SchemaDiffKind.AddUniqueConstraint
                            or SchemaDiffKind.AlterUniqueConstraint
                    && Lower(i.TableName) == table
                    && string.Equals(
                        UniqueConstraintNaming.Resolve(
                            i.UniqueConstraintName,
                            i.TableName,
                            i.UniqueConstraintColumns,
                            limit
                        ),
                        name,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .ToList();
            var live = liveEntities.FirstOrDefault(e => Lower(e.TableName) == table);

            if (items.Count == 0 || live is null)
            {
                continue;
            }

            foreach (var entry in entries)
            {
                var liveColumns = live
                    .UniqueConstraints.Select(u =>
                        u.TryResolveColumnNames(live, out var columns) ? columns : null
                    )
                    .Zip(live.UniqueConstraints)
                    .Where(p =>
                        p.First is not null
                        && string.Equals(
                            UniqueConstraintNaming.Resolve(
                                p.Second.Name,
                                live.TableName,
                                p.First,
                                limit
                            ),
                            entry,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    .Select(p => p.First!)
                    .FirstOrDefault();

                if (liveColumns is null)
                {
                    continue;
                }

                var sameList = items.Any(item =>
                    liveColumns.Count == item.UniqueConstraintColumns.Count
                    && liveColumns
                        .Zip(item.UniqueConstraintColumns)
                        .All(p => SchemaNames.AreSame(p.First, p.Second))
                );

                if (!sameList)
                {
                    var named = string.Join(
                        " / ",
                        items.Select(i =>
                            $"{i.Kind} {table} ({string.Join(", ", i.UniqueConstraintColumns)})"
                        )
                    );
                    yield return $"{W4Prefix} {named} is excluded as requiring {entry} ({string.Join(", ", liveColumns)}), which the database keeps as a separate constraint";
                }
            }
        }
    }

    private static bool SameSet(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b) =>
        a.Count == b.Count && a.ToHashSet(StringComparer.Ordinal).SetEquals(b);

    /// <summary><paramref name="columns"/> が <paramref name="index"/> の先頭に同じ並びで並ぶか</summary>
    private static bool IsPrefix(IReadOnlyList<string> columns, IReadOnlyList<string> index) =>
        columns.Count > 0
        && columns.Count <= index.Count
        && columns.Select((c, i) => index[i] == c).All(x => x);

    private static string ColumnKey(string table, string column) => $"{table}|{Lower(column)}";

    private static string Lower(string name) => name.Trim().ToLowerInvariant();
}
