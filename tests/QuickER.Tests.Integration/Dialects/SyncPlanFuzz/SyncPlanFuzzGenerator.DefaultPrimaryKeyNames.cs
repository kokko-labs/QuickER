using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 同期計画の総当たりの生成器の、既定の主キー名の重なりの水準（乱数の列 <c>PrimaryKeyNameSeed</c>・網でだけ）
/// </summary>
/// <remarks>
/// <para>
/// 既定の主キー名は <c>PK_{SafeName(表)}</c> なので、空白・ドットと下線だけが違う表名は同じ名前になる。主キーの名前がスキーマで重なれない
/// 方言（SQL Server・PostgreSQL・Oracle）では、計画が片方の項目を外す（<c>src/QuickER.Provider/CLAUDE.ddl-names.md</c>
/// 「図の中の制約名の重なり」）。目標の図で次の形のどれかを組む（どれも <see cref="FuzzShape.ConstraintNameCollision"/>）。
/// </para>
/// <list type="bullet">
/// <item>2 つの表の追加：<c>pkn a</c> と <c>pkn_a</c>（この順）。</item>
/// <item>修飾の違う 2 つの表の追加：修飾の無い表名のスキーマ（<see cref="QuickER.Provider.SyncDialectCapabilities.UnqualifiedTableSchema"/>。
/// 無ければ網の既定の側のスキーマ）で修飾した <c>{スキーマ}.pkq</c> と、修飾の無い <c>{スキーマ}_pkq</c>。スキーマの無い方言は 2 つの表の追加の形。</item>
/// <item>主キーの付与と表の追加：DB の主キーの無い行 0 の部品の表 <c>pkk_t</c>（NOT NULL の整数の列 id）に主キーを付け、表 <c>pkk t</c> を足す
/// （主キーの変更は既定で選ばないので、選び方が両方を選んだときだけ重なる）。</item>
/// <item>主キーの付与 2 つと SET NULL の外部キー（別の 8 分の 1。制約名の範囲のある方言だけ）：DB の主キーの無い <c>pkf r</c> と <c>pkf_r</c> の
/// NULL 許容の列 c に主キーを付け、<c>pkf_r.c</c> の外部キーを SET NULL にし（種の 3 分の 1 は名前も変える）、その外部キーと同じ名前の一意制約を
/// 持つ表 <c>pkf_s</c> を足す。種の 3 分の 2 は、c の NOT NULL 化を選び方に依らず選ばない。<c>pkf_r</c> の主キーの変更が重なりで外れると
/// 外部キーが計画に戻るので、外した後の並びで先回りをやり直さないと、外部キーと <c>pkf_s</c> の重なりを数え損ねる。</item>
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

        /// <summary>DB の主キーの無い <c>pkf r</c>・<c>pkf_r</c> に主キーを付け、<c>pkf_r</c> の主キーの列の外部キーを SET NULL にする</summary>
        KeyedSetNullChild,
    }

    /// <summary>この種で組む既定の主キー名の重なりの形</summary>
    private PrimaryKeyNameForm _primaryKeyNameForm;

    /// <summary>主キーの付与の形の DB 側の部品の表（無ければ null）</summary>
    private string? _primaryKeyNamePart;

    /// <summary>SET NULL の子の形で、外部キーの名前も <c>fk_pkf_n</c> へ変えるか（差分は作り直しでなく、削除と追加の 2 項目になる）</summary>
    private bool _setNullChildRenamed;

    /// <summary>SET NULL の子の形で、2 つの表の列 c の NOT NULL 化を選び方に依らず選ばないか</summary>
    private bool _leavesSetNullChildNullable;

    /// <summary>
    /// 既定の主キー名の重なりの水準の乱数の列の種（<see cref="UniqueOrderSeed"/> から決定的に作る）
    /// </summary>
    /// <remarks>既存の 13 本の列と分けて、それらの引き方を変えない。</remarks>
    private static int PrimaryKeyNameSeed(int seed) =>
        (int)(unchecked((uint)UniqueOrderSeed(seed) * 2654435761u) ^ 0x0C0FFEEu) & int.MaxValue;

    /// <summary>
    /// DB 側の図：種の 8 分の 1 で表の追加・主キーの付与の形を、別の 8 分の 1 で SET NULL の子の形を決め（網でだけ）、主キーの付与の形と
    /// SET NULL の子の形なら行 0 の部品の表を置く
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

        if (pick > 1 || realDatabase)
        {
            return;
        }

        if (pick == 1)
        {
            // 制約名の範囲の無い方言は、名前の重なりの規則も先回りの並びも読まないので作らない
            if (
                dialect.Provider.GetSyncCapabilities(null).ConstraintNameScope
                == ConstraintNameScope.None
            )
            {
                return;
            }

            _primaryKeyNameForm = PrimaryKeyNameForm.KeyedSetNullChild;
            _setNullChildRenamed = form == 2;
            _leavesSetNullChildNullable = form != 0;
            AddSetNullChildLive(live);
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
                    dialect.Provider.GetSyncCapabilities(TableSchema).UnqualifiedTableSchema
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
                live.Shapes.Add(FuzzShape.ConstraintNameCollision);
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
                live.Shapes.Add(FuzzShape.ConstraintNameCollision);
                return;
            case PrimaryKeyNameForm.KeyedSetNullChild:
                ApplySetNullChild(entities, relationships, live);
                return;
        }
    }

    /// <summary>
    /// DB 側の図：行 0 の表 <c>pkf_p</c>（主キー id）・主キーの無い <c>pkf r</c> と <c>pkf_r</c>（NULL 許容の列 c）と、
    /// <c>pkf_r.c</c> から <c>pkf_p</c> への参照アクションの無い外部キー <c>fk_pkf_r</c>
    /// </summary>
    private void AddSetNullChildLive(FuzzLiveSchema live)
    {
        var parent = NewHeldNamePart(live, "pkf_p", primaryKey: true);

        foreach (var name in SetNullChildTables)
        {
            var table = NewHeldNamePart(live, name, primaryKey: false);
            AddColumn(live, table, "c", FuzzTypeKind.Int, 0, true, r => Int(r));

            if (name == "pkf_r")
            {
                table.Columns[2].IsForeignKey = true;
                live.Diagram.Relationships.Add(
                    NewRelationship(
                        parent,
                        table,
                        [(parent.Columns[0], table.Columns[2])],
                        name: "fk_pkf_r"
                    )
                );
            }
        }
    }

    /// <summary>SET NULL の子の形の、主キーを付ける 2 つの表（既定の主キー名が同じ）</summary>
    private static readonly string[] SetNullChildTables = ["pkf r", "pkf_r"];

    /// <summary>
    /// 目標の図：2 つの表の主キーを列 c にし、外部キー <c>fk_pkf_r</c> を SET NULL にして（種の 3 分の 1 は名前も変える）、その外部キーと同じ名前の
    /// 一意制約を持つ表 <c>pkf_s</c> を足す（本流の変更が部品の表か外部キーを変えていたら加えない）
    /// </summary>
    private void ApplySetNullChild(
        List<Entity> entities,
        List<Relationship> relationships,
        FuzzLiveSchema live
    )
    {
        var unchanged = ((string[])["pkf_p", .. SetNullChildTables]).All(name =>
            FindTable(entities, name) is { } target
            && FindTable(live.Diagram.Entities, name) is { } before
            && IsUnchangedHeldNamePart(target, before, relationships, name == "pkf r" ? 0 : 1)
        );

        if (
            !unchanged
            || FindTable(entities, "pkf_s") is not null
            || relationships.FirstOrDefault(r => r.ConstraintName == "fk_pkf_r")
                is not {
                    OnDelete: ForeignKeyReferentialAction.NoAction,
                    OnUpdate: ForeignKeyReferentialAction.NoAction
                } foreignKey
            || foreignKey.ColumnPairs is not [var pair]
            || pair.TargetColumnId != FindTable(entities, "pkf_r")!.Columns[2].Id
        )
        {
            return;
        }

        foreach (var name in SetNullChildTables)
        {
            var table = FindTable(entities, name)!;
            SetPrimaryKey(table, [table.Columns[2]]);
            Mutations.Add($"extend pk {name} + c{ReferencingTag(table, relationships)}");
        }

        foreignKey.OnDelete = ForeignKeyReferentialAction.SetNull;
        foreignKey.ConstraintName = _setNullChildRenamed ? "fk_pkf_n" : "fk_pkf_r";
        Mutations.Add($"fk action pkf_r -> pkf_p ON DELETE {ForeignKeyReferentialAction.SetNull}");
        AddKeyedTable(entities, live, "pkf_s");
        AddDiagramNameUnique(FindTable(entities, "pkf_s")!, foreignKey.ConstraintName, "v");
        live.Shapes.Add(FuzzShape.ConstraintNameCollision);
    }

    /// <summary>SET NULL の子の形で、2 つの表の列 c の NOT NULL 化の選択を外す</summary>
    private void LeaveSetNullChildNullable(IReadOnlyList<SchemaDiffItem> items)
    {
        if (!_leavesSetNullChildNullable)
        {
            return;
        }

        foreach (
            var item in items.Where(i =>
                i.Kind == SchemaDiffKind.AlterColumn && SetNullChildTables.Contains(i.TableName)
            )
        )
        {
            item.IsSelected = false;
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
        live.Shapes.Add(FuzzShape.ConstraintNameCollision);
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
