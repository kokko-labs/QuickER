using System.Collections.Generic;
using System.Linq;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Scheduling;

/// <summary>計画の文の段（宣言の順が、文を流す種類の固定の順）</summary>
/// <remarks>
/// 順の理由は <see cref="StepOrder"/>。計画の作る制約どうしの名前が重なるときにどちらを外すかも、この順で決める
/// （<c>SelectionRules.ExcludeItemsWithCollidingConstraintNames</c>＝後の段が作る側を外す）。並びをここのほかに書き写さない。
/// </remarks>
internal enum StepStage
{
    /// <summary>外部キーを外す</summary>
    DropForeignKey,

    /// <summary>一意制約を外す</summary>
    DropUniqueConstraint,

    /// <summary>表の削除</summary>
    DropTable,

    /// <summary>表の追加</summary>
    CreateTable,

    /// <summary>列の追加</summary>
    AddColumn,

    /// <summary>主キーを外す</summary>
    DropPrimaryKey,

    /// <summary>列の変更</summary>
    AlterColumn,

    /// <summary>主キーを付ける</summary>
    AddPrimaryKey,

    /// <summary>列の削除</summary>
    DropColumn,

    /// <summary>一意制約を付ける</summary>
    AddUniqueConstraint,

    /// <summary>外部キーを付ける</summary>
    AddForeignKey,

    /// <summary>表の説明</summary>
    SetTableDescription,

    /// <summary>列の説明</summary>
    SetColumnDescription,
}

/// <summary>文を種類の固定の順に並べる（同じ種類の文は、受けた並びの順のまま）</summary>
/// <remarks>
/// <para>
/// 順は、外部キーを外す → 一意制約を外す → 表の削除 → 表の追加 → 列の追加 → 主キーを外す → 列の変更 → 主キーを付ける →
/// 列の削除 → 一意制約を付ける → 外部キーを付ける → 表の説明 → 列の説明。
/// </para>
/// <para>
/// 外部キーは、参照される主キー・一意制約・列が変わる区間の外側で外して付ける。一意制約は外部キーの内側（外すのは外部キーを
/// 外した直後、付けるのは外部キーを付ける直前）。主キーは、列の変更を挟んで外して付ける（旧い主キーの列の NULL 許容化と、新しい
/// 主キーの列の NOT NULL 化を 1 回の同期で通す）。表の削除は表の追加より前（新しい表が古い表の制約の名前を引き継げる）。
/// 同じ種類の中を並べ替えるのは、列を消す文（<see cref="ColumnDropOrder"/>）と外部キーを付ける文（<see cref="ForeignKeyAddOrder"/>）だけ。
/// </para>
/// </remarks>
internal static class StepOrder
{
    /// <summary>文を種類の固定の順に並べる</summary>
    /// <param name="steps">文の並び</param>
    /// <returns>種類の固定の順に並べた文（同じ種類の中は受けた順）</returns>
    public static List<ScheduledStep> Arrange(IEnumerable<ScheduledStep> steps) =>
        [.. steps.OrderBy(s => StageOf(s.Step))];

    /// <summary>文の段</summary>
    private static StepStage StageOf(SyncStep step) =>
        step switch
        {
            DropForeignKeyStep => StepStage.DropForeignKey,
            DropUniqueConstraintStep => StepStage.DropUniqueConstraint,
            DropTableStep => StepStage.DropTable,
            CreateTableStep => StepStage.CreateTable,
            AddColumnStep => StepStage.AddColumn,
            DropPrimaryKeyStep => StepStage.DropPrimaryKey,
            AlterColumnStep => StepStage.AlterColumn,
            AddPrimaryKeyStep => StepStage.AddPrimaryKey,
            DropColumnStep => StepStage.DropColumn,
            AddUniqueConstraintStep => StepStage.AddUniqueConstraint,
            AddForeignKeyStep => StepStage.AddForeignKey,
            SetTableDescriptionStep => StepStage.SetTableDescription,
            SetColumnDescriptionStep => StepStage.SetColumnDescription,
            _ => throw new System.InvalidOperationException(
                $"The step {step.GetType().Name} has no place in the fixed order."
            ),
        };
}
