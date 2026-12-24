using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using BinaryVoRows = QuickER.Tests.GeneratedBinaryVoFixture.EditModelScenarioRows;
using InMemoryRows = QuickER.Tests.GeneratedInMemoryFixture.EditModelScenarioRows;
using QueryRows = QuickER.Tests.GeneratedQueryFixture.EditModelScenarioRows;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel のシナリオの表の全部の行（札の対象の表 <c>EditModelScenarios</c> と、台帳の照らす先の決まった形の行の表）</summary>
/// <remarks>
/// <para>
/// シナリオの表は 4 つのフィクスチャ（GeneratedFixture・InMemoryFixture・QueryFixture・BinaryVoFixture）の名前空間に分かれた 27 本で、どれも
/// <see cref="EditModelScenarioRows"/> の名前のクラスに置く。札の写しと台帳の行は表を分けずに 1 つにまとめ、Id は全部の表で一意にする
/// （<see cref="ScenarioRowBaseline.Check"/> が重複を断る）。
/// </para>
/// <para>
/// どの行も実装先に依らない EditModel のクライアントの側で流れるので、台帳の範囲の名前は EditModel の領域の範囲の名前 1 つ。
/// </para>
/// </remarks>
internal static class EditModelScenarioTables
{
    /// <summary>写しと台帳の表の名前</summary>
    public const string Name = BranchAxisLedgerEntries.EditModelScenarioRows;

    /// <summary>全部の表の行の Id と札（表の宣言の順）</summary>
    public static IReadOnlyList<BaselineEntry> Entries() =>
        [
            .. Of(EditModelScenarioRows.Formats),
            .. Of(EditModelScenarioRows.Blanks),
            .. Of(EditModelScenarioRows.Ranges),
            .. Of(EditModelScenarioRows.Removeds),
            .. Of(EditModelScenarioRows.MapperNulls),
            .. Of(EditModelScenarioRows.MapperRemoveds),
            .. Of(EditModelScenarioRows.Siblings),
            .. Of(EditModelScenarioRows.SiblingComparers),
            .. Of(EditModelScenarioRows.InputSlots),
            .. Of(EditModelScenarioRows.InputSlotArms),
            .. Of(InMemoryRows.BlankNulls),
            .. Of(InMemoryRows.BlankRequireds),
            .. Of(InMemoryRows.BlankParses),
            .. Of(InMemoryRows.RemovedGraphs),
            .. Of(InMemoryRows.RemovedAccepts),
            .. Of(InMemoryRows.InputSlotArms),
            .. Of(InMemoryRows.RowEdits),
            .. Of(InMemoryRows.HelperParities),
            .. Of(QueryRows.Siblings),
            .. Of(QueryRows.DbErrors),
            .. Of(QueryRows.Parents),
            .. Of(QueryRows.Rings),
            .. Of(QueryRows.Displays),
            .. Of(QueryRows.Notifications),
            .. Of(QueryRows.RepositoryChecks),
            .. Of(BinaryVoRows.ViewOnlys),
            .. Of(BinaryVoRows.HelperParities),
        ];

    /// <summary>
    /// 値のプールの観測：setter の助けと生成の setter の一致の行（em-helper-parity）が書く入力の文字列。列の相は長さを持つ列（title）だけに付ける
    /// </summary>
    internal static IReadOnlyList<ValueObservation> ObserveValues() =>
        [
            .. InMemoryRows
                .HelperParityInputs()
                .Concat(BinaryVoRows.HelperParityInputs())
                .Select(input => new ValueObservation(
                    input.Input.Value,
                    input.Column,
                    $"行 helper-parity-{input.Conversion}-{input.Input.Name}"
                )),
        ];

    private static IEnumerable<BaselineEntry> Of<TInput>(IEnumerable<ScenarioRow<TInput>> rows) =>
        rows.Select(row => new BaselineEntry(row.Id, row.Tag));
}
