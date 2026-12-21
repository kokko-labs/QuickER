using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、既定の主キー名の重なりの水準（乱数の列 <c>PrimaryKeyNameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// 既定の主キー名は <c>PK_{SafeName(表)}</c> なので、空白・ドットと下線だけが違う表名は同じ名前になる。主キーの名前がスキーマで重なれない
/// 方言（SQL Server・PostgreSQL・Oracle）では、計画が項目の並びで先の主キーを残して後ろの項目を外す（<c>src/QuickER.Provider/CLAUDE.md</c>
/// 「同じ名前の表と列」）。目標の図で次の形のどれかを組む（どれも <see cref="FuzzShape.DefaultPrimaryKeyNameCollision"/>）。
/// </para>
/// <list type="bullet">
/// <item>2 つの表の追加：<c>pkn a</c> と <c>pkn_a</c>（この順）。</item>
/// <item>修飾の違う 2 つの表の追加：修飾の無い表名のスキーマ（<see cref="QuickER.Provider.SyncDialectCapabilities.UnqualifiedTableSchema"/>。
/// 無ければ網の既定の側のスキーマ）で修飾した <c>{スキーマ}.pkq</c> と、修飾の無い <c>{スキーマ}_pkq</c>。スキーマの無い方言は 2 つの表の追加の形。</item>
/// <item>主キーの付与と表の追加：DB の主キーの無い行 0 の部品の表 <c>pkk_t</c>（NOT NULL の整数の列 id）に主キーを付け、表 <c>pkk t</c> を足す
/// （主キーの変更は既定で選ばないので、選び方が両方を選んだときだけ重なる）。</item>
/// </list>
/// <para>
/// 実 DB の種では作らない（引く回数は同じ）。種の指紋は実 DB の種で取るので変わらない。実 DB は期待の行
/// <c>plan-default-pk-name-collision-*</c> の実 DB の段が受け持つ。外しすぎは静的な規則 W5 が見る。
/// </para>
/// </remarks>
internal sealed partial class SyncPlanFuzzGenerator
{
    /// <summary>既定の主キー名の重なりの形</summary>
    private enum PrimaryKeyNameForm
    {
        None,

        /// <summary><c>pkn a</c> と <c>pkn_a</c> を足す</summary>
        TwoAddedTables,

        /// <summary><c>{スキーマ}.pkq</c> と <c>{スキーマ}_pkq</c> を足す</summary>
        QualifiedAndUnqualified,

        /// <summary>DB の主キーの無い <c>pkk_t</c> に主キーを付け、<c>pkk t</c> を足す</summary>
        KeyedAndAddedTable,
    }

    /// <summary>この種で組む既定の主キー名の重なりの形</summary>
    private PrimaryKeyNameForm _primaryKeyNameForm;

    /// <summary>主キーの付与の形の DB 側の部品の表（無ければ null）</summary>
    private string? _primaryKeyNamePart;

    /// <summary>
    /// 既定の主キー名の重なりの水準の乱数の列の種（<see cref="UniqueOrderSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 13 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int PrimaryKeyNameSeed(int seed) =>
        (int)(unchecked((uint)UniqueOrderSeed(seed) * 2654435761u) ^ 0x0C0FFEEu) & int.MaxValue;

    /// <summary>
    /// DB 側の図：種の 8 分の 1 で形を決め（網でだけ）、主キーの付与の形なら主キーの無い行 0 の部品の表を置く
    /// </summary>
    private void AddPrimaryKeyNameLive(FuzzLiveSchema live)
    {
        if (primaryKeyNameRng is null)
        {
            return;
        }

        // 引く回数は種・方言・実 DB かに依らず同じ
        var pick = primaryKeyNameRng.Next(8);
        var form = primaryKeyNameRng.Next(3);

        if (pick != 0 || realDatabase)
        {
            return;
        }

        _primaryKeyNameForm = form switch
        {
            0 => PrimaryKeyNameForm.TwoAddedTables,
            1 => PrimaryKeyNameForm.QualifiedAndUnqualified,
            _ => PrimaryKeyNameForm.KeyedAndAddedTable,
        };

        if (_primaryKeyNameForm != PrimaryKeyNameForm.KeyedAndAddedTable)
        {
            return;
        }

        var table = UnusedTableName(live.Diagram.Entities, "pkk_t");
        var entity = new Entity { TableName = table };
        live.RowCounts[table] = 0;
        AddColumn(live, entity, "id", FuzzTypeKind.Int, 0, false, r => Int(r));
        live.Diagram.Entities.Add(entity);
        _primaryKeyNamePart = table;
    }

    /// <summary>目標の図：形の表を足す（主キーの付与の形は、本流の変更が部品の表を変えていたら加えない）</summary>
    private void ApplyPrimaryKeyNameLevel(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        switch (_primaryKeyNameForm)
        {
            case PrimaryKeyNameForm.TwoAddedTables:
                AddPrimaryKeyNamePair(entities, live, "pkn_a");
                return;
            case PrimaryKeyNameForm.QualifiedAndUnqualified:
                var schema =
                    dialect.Provider.SyncCapabilities.UnqualifiedTableSchema
                    ?? dialect.NetDefaultSideSchema;

                if (schema is null)
                {
                    AddPrimaryKeyNamePair(entities, live, "pkn_a");
                    return;
                }

                var unqualified = UnusedTableName(entities, $"{schema}_pkq");
                var qualified = schema + "." + unqualified[(schema.Length + 1)..];

                if (entities.Any(e => SchemaNames.AreSame(e.TableName, qualified)))
                {
                    return;
                }

                AddKeyedTable(entities, live, qualified);
                AddKeyedTable(entities, live, unqualified);
                live.Shapes.Add(FuzzShape.DefaultPrimaryKeyNameCollision);
                return;
            case PrimaryKeyNameForm.KeyedAndAddedTable:
                if (
                    _primaryKeyNamePart is not { } part
                    || FindTable(entities, part) is not { } keyless
                    || keyless.Columns.Count != 1
                    || keyless.Columns[0] is not { IsPrimaryKey: false, IsNullable: false } id
                    || !SchemaNames.AreSame(id.Name, "id")
                )
                {
                    return;
                }

                var spaced = part.Replace('_', ' ');

                if (entities.Any(e => SchemaNames.AreSame(e.TableName, spaced)))
                {
                    return;
                }

                id.IsPrimaryKey = true;
                keyless.PrimaryKeyColumnIds.Add(id.Id);
                Mutations.Add(
                    $"extend pk {part} + {id.Name}{ReferencingTag(keyless, relationships)}"
                );
                AddKeyedTable(entities, live, spaced);
                live.Shapes.Add(FuzzShape.DefaultPrimaryKeyNameCollision);
                return;
        }
    }

    /// <summary>下線の名前と、下線を空白にした名前の表をこの順に足す（どちらも図に無いときだけ）</summary>
    private void AddPrimaryKeyNamePair(List<Entity> entities, FuzzLiveSchema live, string name)
    {
        var underscored = UnusedTableName(entities, name);
        var spaced = underscored.Replace('_', ' ');

        if (entities.Any(e => SchemaNames.AreSame(e.TableName, spaced)))
        {
            return;
        }

        AddKeyedTable(entities, live, spaced);
        AddKeyedTable(entities, live, underscored);
        live.Shapes.Add(FuzzShape.DefaultPrimaryKeyNameCollision);
    }

    /// <summary>整数の主キー id と整数の列 v の表を目標の図へ足す</summary>
    private void AddKeyedTable(List<Entity> entities, FuzzLiveSchema live, string table)
    {
        var entity = new Entity { TableName = table };
        entity.Columns.Add(
            new Column
            {
                Name = "id",
                DataType = dialect.TypeName(FuzzTypeKind.Int, 0),
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        entity.PrimaryKeyColumnIds.Add(entity.Columns[0].Id);
        entity.Columns.Add(
            new Column { Name = "v", DataType = dialect.TypeName(FuzzTypeKind.Int, 0) }
        );
        entities.Add(entity);
        live.RowCounts[table] = 0;
        Mutations.Add($"add table {table} (default primary key name)");
    }
}
