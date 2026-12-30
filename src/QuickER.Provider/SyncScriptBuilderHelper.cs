using System.Linq;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sync.State;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>
/// 同期スクリプト生成で方言をまたいで共通する小さなヘルパー群
/// </summary>
/// <remarks>
/// 参照先列の解決・NULL 許容句・参照アクション句は方言差が無いため、各方言へ重複させずここへ集約する。
/// </remarks>
public static class SyncScriptBuilderHelper
{
    /// <summary>外部キーの構成列ペアを差分情報から取り出す（宣言順・空なら FK 句を作れない）</summary>
    /// <remarks>
    /// 列ペアは差分計算時に解決済みで <see cref="SchemaDiffItem.ForeignKeyColumnPairs"/> へ載っている。
    /// 推測フォールバック（親の主キー先頭列・命名規約による子列）は行わない。
    /// </remarks>
    public static IReadOnlyList<ForeignKeyColumnNamePair> ResolveColumnPairs(SchemaDiffItem item) =>
        item.ForeignKeyColumnPairs;

    /// <summary>NULL 許容句を返す（NULL を持てない列＝主キーまたは非 NULL 許容なら NOT NULL。判定は <see cref="ColumnNullability.AllowsNull"/>）</summary>
    public static string GetNullabilityClause(Column column) =>
        ColumnNullability.AllowsNull(column) ? "NULL" : "NOT NULL";

    /// <summary>構成列を解決できない一意制約の追加のスキップコメントを組み立てる（固定文は英語が正本）</summary>
    /// <param name="step">一意制約を付ける文</param>
    /// <remarks>
    /// 差分計算は構成列を解決できた一意制約しか出さないため通常は現れない防御。生成 SQL の決定性を保つため、
    /// 表示用の項目の説明（UI 言語で変わる）は使わない。
    /// テーブル名は自由入力なので <see cref="SqlComment.Sanitize"/> でコメント行の突き破りを防ぐ。
    /// </remarks>
    public static string BuildUniqueConstraintSkipComment(AddUniqueConstraintStep step) =>
        $"-- Skipped '{SchemaDiffKind.AddUniqueConstraint}' on {SqlComment.Sanitize(step.TableName)}: "
        + "the unique constraint has no resolvable columns.";

    /// <summary>構成列を解決できない外部キーの追加のスキップコメントを組み立てる（固定文は英語が正本・5 方言共通）</summary>
    /// <param name="step">外部キーを付ける文</param>
    /// <remarks>
    /// スキップ理由の識別子は生成 SQL の決定性を保つため方言中立・カルチャ非依存にする
    /// （表示用の項目の説明は UI 言語で変わるため使わない）。
    /// テーブル名は自由入力なので <see cref="SqlComment.Sanitize"/> でコメント行の突き破りを防ぐ。
    /// </remarks>
    public static string BuildForeignKeySkipComment(AddForeignKeyStep step) =>
        "-- Skipped: could not resolve the column required to add the foreign key. ("
        + $"{SqlComment.Sanitize(SchemaDiffService.NormalizeTable(step.ChildTable))} -> "
        + $"{SqlComment.Sanitize(SchemaDiffService.NormalizeTable(step.ParentTable))})";

    /// <summary>付ける外部キーの名前を返す（AddForeignKey と再構築の外部キー）</summary>
    /// <param name="item">外部キーを付ける差分項目（子・親のエンティティが解決済み）</param>
    /// <param name="limit">既定名に使う識別子の長さの上限（同期の方言の上限）</param>
    /// <returns>
    /// 差分が求めた名前（<see cref="SchemaDiffItem.ForeignKeyName"/>）。無ければリレーションの名前、それも無ければ既定名
    /// </returns>
    /// <remarks>
    /// 差分は DDL と同じ規則（<see cref="ConstraintNames.ResolveForeignKeyNames"/>）で名前を求めて項目へ載せる。
    /// リレーションの名前から求め直すと、名前の無い同じ組の 2 本目が DDL と違う名前（既定名）になる。
    /// </remarks>
    public static string ForeignKeyNameToAdd(SchemaDiffItem item, IdentifierLengthLimit limit) =>
        ConstraintNames.EffectiveForeignKey(
            item.ForeignKeyName ?? item.Relationship?.ConstraintName,
            SchemaDiffService.NormalizeTable(item.ChildEntity!),
            SchemaDiffService.NormalizeTable(item.ParentEntity!),
            limit
        );

    /// <summary>外部キーを付ける文が付ける名前を返す</summary>
    /// <param name="step">外部キーを付ける文</param>
    /// <param name="limit">既定名に使う識別子の長さの上限（同期の方言の上限）</param>
    /// <returns>
    /// 文の名前（差分が求めた名前か、リレーションの名前）。無ければ子と親の表名からの既定名
    /// </returns>
    /// <remarks>
    /// 項目から求める <see cref="ForeignKeyNameToAdd(SchemaDiffItem, IdentifierLengthLimit)"/> と同じ名前になる（文の名前は、選んだ項目の
    /// 差分が求めた名前を先に、無ければリレーションの名前を持つ）。求め方は計画器の歩きと共有する
    /// （<see cref="ForeignKeyStepNames.Added"/>）。
    /// </remarks>
    public static string ForeignKeyNameToAdd(AddForeignKeyStep step, IdentifierLengthLimit limit) =>
        ForeignKeyStepNames.Added(step, limit);

    /// <summary>付ける主キーの名前を返す（文の名前。無ければ既定名）</summary>
    /// <param name="step">主キーを付ける文</param>
    /// <param name="limit">既定名に使う識別子の長さの上限（同期の方言の上限）</param>
    /// <remarks>文の名前は、計画器が入れた DB の主キーの今の名前。外して付け直しても名前は変わらない。</remarks>
    public static string PrimaryKeyNameToAdd(AddPrimaryKeyStep step, IdentifierLengthLimit limit) =>
        PostSyncPrimaryKeyNames.Effective(step.Name, step.TableName, limit);

    /// <summary>外部キーを付ける文の ON DELETE / ON UPDATE 参照アクション句を生成する</summary>
    /// <param name="step">外部キーを付ける文</param>
    public static string BuildReferentialActionClause(AddForeignKeyStep step) =>
        ForeignKeyReferentialActionHelper.BuildReferentialActionClause(
            step.OnDelete,
            step.OnUpdate
        );
}
