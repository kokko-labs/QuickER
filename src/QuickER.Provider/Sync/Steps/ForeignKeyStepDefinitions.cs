using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Steps;

/// <summary>
/// 外部キーを外す文と付ける文が、同じ定義（親の表と列の組の集合）の外部キーかを、文の値から決める
/// </summary>
/// <remarks>
/// <para>
/// 親の表は保存する形（<see cref="SchemaNames.ToStoredForm"/>）にして <see cref="SchemaNames"/> の規則で比べ、列の組は並びを見ずに対応の集合
/// （<see cref="PlanIdentity.ForeignKeyPairSet"/>）で比べる。参照アクションは比べない（行のデータで断られるかを変えない）。
/// </para>
/// <para>
/// 外部キーの追加の並び（<see cref="Scheduling.ForeignKeyAddOrder"/>）と、既存の行で断られうる文の判定
/// （<see cref="Assessment.Refusals.FindRefusable"/>）が共有する。定義の違う作り直しは、新しい親・新しい列の組に無い値の行で断られうる。
/// </para>
/// </remarks>
internal static class ForeignKeyStepDefinitions
{
    /// <summary>外す文と付ける文の、親の表と列の組の集合が同じか</summary>
    /// <param name="drop">外部キーを外す文</param>
    /// <param name="add">外部キーを付ける文</param>
    public static bool HaveSameParentAndPairs(DropForeignKeyStep drop, AddForeignKeyStep add) =>
        SchemaNames.AreSame(
            SchemaNames.ToStoredForm(drop.ParentTable),
            SchemaNames.ToStoredForm(add.ParentTable)
        )
        && PlanIdentity.ForeignKeyPairSet(drop.ColumnPairs)
            == PlanIdentity.ForeignKeyPairSet(add.ColumnPairs);
}
