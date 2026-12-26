using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider.Sync.Assessment;

internal static partial class AssessmentRules
{
    /// <summary>
    /// 行のある表では DB が使えない日時で埋めうる NOT NULL の列の追加を、<see cref="SyncPlanWarningKind.AddedTimestampMayFillZeroDate"/> で
    /// 列ごとに 1 件名指しする（<see cref="AddedNotNullColumnFill.UnusableDate"/> の型＝MySQL の <c>timestamp</c>）
    /// </summary>
    /// <remarks>
    /// 計画は表の行の有無を見ないので、行が無くても名指しする。表の追加の列は、行が無いので名指ししない。
    /// </remarks>
    /// <param name="assessment">計画の事実と、組み立ての結果（<see cref="PlanAssessment.Schedule"/> の文の並び）</param>
    /// <returns>名指しの警告</returns>
    public static IEnumerable<SyncPlanWarning> WarnAddedTimestampsFilledWithZeroDates(
        PlanAssessment assessment
    ) =>
        (assessment.Schedule.Steps ?? [])
            .OfType<AddColumnStep>()
            .Where(add =>
                !ColumnNullability.AllowsNull(add.Column)
                && assessment.Capabilities.FillOfAddedNotNullColumn(add.Column.DataType)
                    == AddedNotNullColumnFill.UnusableDate
            )
            .Select(add => new SyncPlanWarning(
                SyncPlanWarningKind.AddedTimestampMayFillZeroDate,
                SchemaNames.ToStoredForm(add.TableName),
                add.Column.Name
            ));
}
