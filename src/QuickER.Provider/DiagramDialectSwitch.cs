using QuickER.Model;

namespace QuickER.Provider;

/// <summary>図の方言を切り替えた写しを作った結果</summary>
/// <param name="Diagram">出力に使う図（切り替えたときは写し、同じ方言なら渡された図そのもの）</param>
/// <param name="IsSwitched">方言を切り替えたか（切り替え元と切り替え先の方言の名前が違う）</param>
/// <param name="Plan">型の変換の計画（切り替えないときは空）</param>
/// <param name="RemovedIdentityMarks">外した採番の印の列（「テーブル.列」の形。切り替え先が持てる方言・切り替えないときは空）</param>
public sealed record DiagramDialectSwitchResult(
    ErDiagram Diagram,
    bool IsSwitched,
    DiagramTypeConversionPlan Plan,
    IReadOnlyList<string> RemovedIdentityMarks
);

/// <summary>図の方言を切り替えた写しを、GUI の対象 DBMS の切替と同じ変換で作る関数</summary>
/// <remarks>
/// <para>
/// 図と違う方言で DDL を書く入口（CLI の <c>quicker ddl --provider</c>・MCP の <c>generate_ddl</c> の <c>provider</c>）が通す。
/// 変換は GUI の対象 DBMS の切替（<c>MainViewModel.ChangeTargetDbms</c>）と同じ：<see cref="DiagramTypeConverter.CreatePlan"/> の
/// 変換できた列の型を書き換え、行バージョンを失う列の NOT NULL を外し、切り替え先が DB の採番する列を持てない方言なら
/// 採番の印（<see cref="Column.IsIdentity"/>）を外し、対象 DBMS を切り替え先にする。変換できない列は元の型のまま残す。
/// 同じ図・同じ切り替え先なら、GUI で切り替えて書き出した DDL と同じバイトになる。
/// </para>
/// <para>
/// 渡された図は変えない。写しは表を <see cref="Entity.Clone(bool)"/>（Id を保つ）で複製し、ほかの中身（リレーション・
/// 名前付きクエリなど）は図と共有する（変換が書き換えるのは列だけ）。
/// </para>
/// <para>
/// 方言の名前（大文字小文字を区別しない）が同じなら何もせず、渡された図をそのまま返す（同じ方言の出力を 1 バイトも変えない）。
/// </para>
/// </remarks>
public static class DiagramDialectSwitch
{
    /// <summary>図を <paramref name="from"/> の方言から <paramref name="to"/> の方言へ切り替えた写しを作る</summary>
    /// <param name="diagram">元の図</param>
    /// <param name="from">図の方言のプロバイダ</param>
    /// <param name="to">切り替え先のプロバイダ</param>
    public static DiagramDialectSwitchResult Switch(
        ErDiagram diagram,
        IDatabaseProvider from,
        IDatabaseProvider to
    )
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        // プロバイダの名前は正規の綴りの方言名（DialectNames）なので序数で比べる
        if (from.Name == to.Name)
        {
            return new DiagramDialectSwitchResult(
                diagram,
                IsSwitched: false,
                new DiagramTypeConversionPlan { Converted = [], Unconverted = [] },
                []
            );
        }

        var copy = diagram.WithEntities(
            diagram.Entities.Select(entity => entity.Clone(preserveId: true)).ToList()
        );
        var plan = DiagramTypeConverter.CreatePlan(copy, from.TypeCatalog, to.TypeCatalog);
        DiagramTypeConverter.Apply(copy, plan);

        // 名指しは外す前に集める（外した後は印が無いので集められない）
        var removedIdentityMarks = IdentityColumnMarks.NamesUnsupportedBy(copy, to.Name);

        if (removedIdentityMarks.Count > 0)
        {
            foreach (var column in copy.Entities.SelectMany(entity => entity.Columns))
            {
                column.IsIdentity = false;
            }
        }

        copy.TargetDbms = to.Name;

        return new DiagramDialectSwitchResult(copy, IsSwitched: true, plan, removedIdentityMarks);
    }
}
