namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>同期計画の総当たりの生成器の、図のスキーマの名前の水準（乱数の列 <c>TableSchemaSeed</c>）</summary>
/// <remarks>
/// <para>
/// 種の 8 分の 1 で、図にスキーマの名前（<see cref="SyncPlanFuzzDialect.NetTableSchema"/>）を付ける（形
/// <see cref="FuzzShape.DiagramTableSchema"/>）。表の名前も変更も選び方も変えない：修飾の無い表の持ち主が、方言の既定のスキーマから
/// この名前へ替わるだけなので、同期スクリプトがどの文でもこのスキーマの表を指すことを静的な規則 Q1 が見る。
/// </para>
/// <para>
/// 名前を付けた図では、図に無いほかのスキーマの表と外部キーの削除が差分に出ない。別のスキーマの表を持つ種（SQL Server の
/// <see cref="SyncPlanFuzzDialect.OtherSchema"/>・別のスキーマの名前つきの制約の水準）と重なった種が、その形を計画まで流す。
/// </para>
/// <para>
/// 網でだけ付ける（実 DB の種では付けない。引く回数は同じ）ので、種の指紋は変わらない。実 DB は期待の行
/// <c>realdb-table-schema-*</c> が受け持つ。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>この種の図のスキーマの名前（付けない種は <c>null</c>）</summary>
    public string? TableSchema { get; } =
        tableSchemaRng?.Next(8) == 0 && !realDatabase ? dialect.NetTableSchema : null;

    /// <summary>図のスキーマの名前の水準の乱数の列の種（<see cref="UniqueRenameSeed"/> から決定的に作る）</summary>
    /// <remarks>既存の 18 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int TableSchemaSeed(int seed) =>
        (int)(unchecked((uint)UniqueRenameSeed(seed) * 2654435761u) ^ 0x7AB5C3Au) & int.MaxValue;

    /// <summary>図がスキーマの名前を持つ種に、形の印を付ける</summary>
    private void MarkTableSchema(FuzzLiveSchema live)
    {
        if (TableSchema is not null)
        {
            live.Shapes.Add(FuzzShape.DiagramTableSchema);
        }
    }
}
