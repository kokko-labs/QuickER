using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Provider;
using QuickER.Tests.TestSupport.Engines;
using S = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.ExpectationSchema;
using X = QuickER.Tests.Integration.Dialects.SyncPlanFuzz.RealCrossDialectScenarios;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 計画の段と実 DB の段の期待の行：図に入らない無効化された制約（Oracle）が断らせる変更を、計画は外さずに流し、DB が断る
/// </summary>
/// <remarks>
/// <para>
/// 無効化された外部キーは、参照するキーの解除を止める。無効化された一意制約・主キーは、同じ列の並びの主キー・一意制約の追加を止める。
/// 計画は前もって言わない。断られる行は、同じ同期が先に外した外部キーが一覧に出て、戻すと DB が前と同じになることを見る。
/// </para>
/// </remarks>
internal static partial class SyncPlanExpectationRows
{
    /// <summary>無効化された制約の行を Oracle だけで流す理由</summary>
    private const string OnlyOracleHidesDisabledConstraints =
        "無効化された制約が図に入らず、キーの文を止めるのは Oracle だけ（SQL Server の無効化された外部キーは図に入り、ほかの方言は無効化の状態を持たない。src/QuickER.Provider.Oracle/OracleSchemaImporter.cs）";

    /// <summary>無効化された制約の行の整数の型</summary>
    private const string DisabledRowType = "NUMBER(10)";

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DisabledConstraintRows() =>
        [
            .. DisabledForeignKeyRows(),
            .. SameColumnsAsDisabledKeyRows(),
            .. MemberColumnOfDisabledConstraintRows(),
        ];

    // ---- 無効化された外部キーが参照するキーを外す項目 ----

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> DisabledForeignKeyRows()
    {
        const string item = "m7-sa6";
        var toPrimaryKey = HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["id"]);
        var toUnique = HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["v"], "dk_p", ["v"]);

        return
        [
            DisabledRow(
                "fk-blocks-pk-change",
                "無効化された外部キーが参照する主キーの列を足す",
                item,
                s => ParentAndChild(s),
                s => ParentAndChild(s, "id", "w"),
                [toPrimaryKey],
                refused: "ORA-02273"
            ),
            // 同じ主キーを有効な外部キーも参照すると、主キーの変更が先に外したその外部キーも外れたまま残る
            DisabledRow(
                "fk-blocks-pk-change-of-live-fk",
                "無効化された外部キーと有効な外部キーが参照する主キーの列を足し、元の列に一意制約を付ける",
                item,
                s =>
                {
                    ParentAndChild(s);
                    LiveChild(s);
                },
                s =>
                {
                    ParentAndChild(s, "id", "w");
                    s.Unique("dk_p", "uq_dk_id", "id");
                    LiveChild(s);
                },
                [toPrimaryKey],
                refused: "ORA-02273",
                alsoMissing: ["fk_dk_live FOREIGN KEY *"]
            ),
            DisabledRow(
                "fk-blocks-unique-drop",
                "無効化された外部キーが参照する一意制約を消す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s => ParentAndChild(s),
                [toUnique],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-blocks-unique-rebuild",
                "無効化された外部キーが参照する一意制約を、別の列の並びで作り直す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v", "w");
                },
                [toUnique],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-blocks-unique-replaced-by-pk",
                "無効化された外部キーが参照する一意制約を、同じ列の主キーへ置き換える",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s =>
                {
                    ParentAndChild(s, "v");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                [toUnique],
                refused: "ORA-02273",
                warnings: ["UniqueConstraintReplacedByPrimaryKey(dk_p): uq_dk_p (v)"]
            ),
            DisabledRow(
                "fk-blocks-member-column-drop",
                "無効化された外部キーが参照する一意制約の列を消す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s => ParentWithoutColumn(s, "v"),
                [toUnique],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-blocks-composite-member-column-drop",
                "無効化された 2 列の外部キーが参照する一意制約の、列の片方を消す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v", "w");
                },
                s => ParentWithoutColumn(s, "w"),
                [HiddenConstraint.ForeignKey("dk_c", "fk_dk", ["id", "v"], "dk_p", ["v", "w"])],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-blocks-table-drop",
                "無効化された外部キーが参照する表を消す（子の表は残る）",
                item,
                s => ParentAndChild(s),
                s => DisabledRowTable(s, "dk_c", "id"),
                [toPrimaryKey],
                refused: "ORA-02449"
            ),
            // 子の表が先に消えるので、親の表の削除も通る（消す順は表の名前の順で、無効化された外部キーは知らない）
            DisabledRow(
                "fk-of-table-dropped-together-keeps-drop",
                "無効化された外部キーの両端の表を一緒に消す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    DisabledRowTable(s, "dk_k", "id");
                },
                s => DisabledRowTable(s, "dk_k", "id"),
                [toPrimaryKey]
            ),
            DisabledRow(
                "fk-on-itself-blocks-pk-change",
                "無効化された外部キーが自分の表の主キーを参照する",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s => DisabledRowTable(s, "dk_p", "id", "w"),
                [HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v"], "dk_p", ["id"])],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-on-itself-keeps-table-drop",
                "無効化された外部キーが自分の表を参照するだけなら、表の削除は通る",
                item,
                s => ParentAndChild(s),
                s => DisabledRowTable(s, "dk_c", "id"),
                [HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v"], "dk_p", ["id"])]
            ),
            // 同じ定義の外部キーは 2 本持てない（無効化された外部キーも数える）
            DisabledRow(
                "fk-blocks-same-fk",
                "無効化された外部キーと同じ定義の外部キーを、別の名前で足す",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Fk("dk_p", "dk_p", "fk_new", ("id", "v"));
                },
                [HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v"], "dk_p", ["id"])],
                refused: "ORA-02275",
                applied: [PairTypeChanged],
                reattached: true
            ),
            DisabledRow(
                "fk-on-other-column-keeps-fk",
                "無効化された外部キーと、参照する側の列だけが違う外部キーは足せる",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Fk("dk_p", "dk_p", "fk_new", ("id", "w"));
                },
                [HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v"], "dk_p", ["id"])]
            ),
            // 参照先のキーも無効化されていて図に入らない形
            DisabledRow(
                "fk-on-disabled-pk-blocks-pk-change",
                "無効化された外部キーが、無効化された主キーを参照する表に、別の列の主キーを付ける",
                item,
                s =>
                {
                    DisabledRowTable(s, "dk_p");
                    DisabledRowTable(s, "dk_c", "id");
                },
                s => ParentAndChild(s, "v"),
                [HiddenConstraint.PrimaryKey("dk_p", "pk_dk_off", "id"), toPrimaryKey],
                refused: "ORA-02273"
            ),
            DisabledRow(
                "fk-on-disabled-unique-blocks-column-drop",
                "無効化された外部キーが参照する、無効化された一意制約の列を消す",
                item,
                s => ParentAndChild(s),
                s => ParentWithoutColumn(s, "v"),
                [HiddenConstraint.Unique("dk_p", "uq_dk_off", "v"), toUnique],
                refused: "ORA-12992",
                applied: [PairTypeChanged]
            ),
            // 参照するキーと別のキーの変更は止めない
            DisabledRow(
                "fk-on-other-key-keeps-pk-change",
                "無効化された外部キーが参照するのが一意制約なら、主キーの変更は通る",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                s =>
                {
                    ParentAndChild(s, "id", "w");
                    s.Unique("dk_p", "uq_dk_p", "v");
                },
                [toUnique]
            ),
        ];
    }

    // ---- 無効化された一意制約・主キーと同じ列のキーを足す項目 ----

    private static IEnumerable<ScenarioRow<SyncPlanExpectationInput>> SameColumnsAsDisabledKeyRows()
    {
        const string item = "m7-mo-r1-same-columns-as-disabled-key";
        var unique = HiddenConstraint.Unique("dk_p", "uq_dk_off", "v");

        return
        [
            DisabledRow(
                "unique-blocks-pk",
                "無効化された一意制約と同じ列へ主キーを付ける",
                item,
                s => DisabledRowTable(s, "dk_p"),
                s => DisabledRowTable(s, "dk_p", "v"),
                [unique],
                refused: "ORA-02261",
                applied: [PairTypeChanged]
            ),
            DisabledRow(
                "unique-blocks-unique",
                "無効化された一意制約と同じ列へ、別の名前の一意制約を足す",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_new", "v");
                },
                [unique],
                refused: "ORA-02261",
                applied: [PairTypeChanged]
            ),
            DisabledRow(
                "pk-blocks-unique",
                "無効化された主キーと同じ列へ一意制約を足す（主キーは変えない）",
                item,
                s => DisabledRowTable(s, "dk_p"),
                s =>
                {
                    DisabledRowTable(s, "dk_p");
                    s.Unique("dk_p", "uq_dk_new", "v");
                },
                [HiddenConstraint.PrimaryKey("dk_p", "pk_dk_off", "v")],
                refused: "ORA-02261",
                applied: [PairTypeChanged]
            ),
            // 主キーの変更が無効化された主キーを先に外すので、後ろの一意制約の追加は通る
            DisabledRow(
                "pk-dropped-by-pk-change-keeps-unique",
                "無効化された主キーと同じ列への一意制約の追加は、主キーの変更と一緒なら通る",
                item,
                s => DisabledRowTable(s, "dk_p"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_new", "v");
                },
                [HiddenConstraint.PrimaryKey("dk_p", "pk_dk_off", "v")]
            ),
            DisabledRow(
                "unique-on-fewer-columns-keeps-unique",
                "無効化された一意制約の列に列を足した一意制約は通る",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_new", "v", "w");
                },
                [unique]
            ),
            DisabledRow(
                "unique-in-other-order-keeps-unique",
                "無効化された一意制約と、列の並びだけが違う一意制約は通る",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s =>
                {
                    DisabledRowTable(s, "dk_p", "id");
                    s.Unique("dk_p", "uq_dk_new", "w", "v");
                },
                [HiddenConstraint.Unique("dk_p", "uq_dk_off", "v", "w")]
            ),
        ];
    }

    // ---- 無効化された制約の列を消す項目 ----

    /// <summary>
    /// 列を 2 つ以上持つ無効化された制約の列の片方を消す文は、制約の種類に依らず断られる（ORA-12991）。列が 1 つなら制約ごと消える
    /// </summary>
    private static IEnumerable<
        ScenarioRow<SyncPlanExpectationInput>
    > MemberColumnOfDisabledConstraintRows()
    {
        const string item = "m7-mo-r1-same-columns-as-disabled-key";

        return
        [
            DisabledRow(
                "unique-blocks-member-column-drop",
                "無効化された 2 列の一意制約の、列の片方を消す",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s => TableWithoutW(s, "id"),
                [HiddenConstraint.Unique("dk_p", "uq_dk_off", "v", "w")],
                refused: "ORA-12991",
                applied: [PairTypeChanged]
            ),
            DisabledRow(
                "pk-blocks-member-column-drop",
                "無効化された 2 列の主キーの、列の片方を消す",
                item,
                s => DisabledRowTable(s, "dk_p"),
                s => TableWithoutW(s),
                [HiddenConstraint.PrimaryKey("dk_p", "pk_dk_off", "v", "w")],
                refused: "ORA-12991",
                applied: [PairTypeChanged]
            ),
            DisabledRow(
                "fk-blocks-own-member-column-drop",
                "無効化された 2 列の外部キーの、参照する側の列の片方を消す",
                item,
                s =>
                {
                    ParentAndChild(s);
                    s.Unique("dk_c", "uq_dk_c", "v", "w");
                },
                s =>
                {
                    TableWithoutW(s, "id");
                    DisabledRowTable(s, "dk_c", "id");
                    s.Unique("dk_c", "uq_dk_c", "v", "w");
                },
                [HiddenConstraint.ForeignKey("dk_p", "fk_dk", ["v", "w"], "dk_c", ["v", "w"])],
                refused: "ORA-12991",
                applied: [PairTypeChanged]
            ),
            DisabledRow(
                "single-column-unique-keeps-column-drop",
                "無効化された 1 列の一意制約の列を消す変更は通る",
                item,
                s => DisabledRowTable(s, "dk_p", "id"),
                s => TableWithoutW(s, "id"),
                [HiddenConstraint.Unique("dk_p", "uq_dk_off", "w")]
            ),
        ];
    }

    /// <summary>列 w の無い表 dk_p（主キーは <paramref name="key"/> の列）</summary>
    private static void TableWithoutW(S s, params string[] key)
    {
        DisabledRowTable(s, "dk_p", key);
        s["dk_p"].Columns.Remove(s.Col("dk_p", "w"));
    }

    /// <summary>無効化された制約の行 1 本（計画の段と実 Oracle の段）</summary>
    /// <param name="shape">行の Id に入れる形の名前</param>
    /// <param name="description">形の説明</param>
    /// <param name="ledgerItem">受け入れとする台帳の項目</param>
    /// <param name="live">DB の形（有効な制約だけ）</param>
    /// <param name="target">図の形</param>
    /// <param name="disabled">DB にある無効化された制約</param>
    /// <param name="refused">DB が断るエラーの番号（省けば全部が流れる）</param>
    /// <param name="applied">断られるまでに流れた変更が変える図の行（戻した後の比べから除く）</param>
    /// <param name="reattached">外した外部キーを付け直した後で断られるか</param>
    /// <param name="warnings">計画の知らせ（省けば無し）</param>
    /// <param name="alsoMissing">止まったときに、zz_fk のほかに外れたまま残る制約</param>
    private static ScenarioRow<SyncPlanExpectationInput> DisabledRow(
        string shape,
        string description,
        string ledgerItem,
        Action<S> live,
        Action<S> target,
        HiddenConstraint[] disabled,
        string? refused = null,
        string[]? applied = null,
        bool reattached = false,
        string[]? warnings = null,
        string[]? alsoMissing = null
    ) =>
        Row(
                $"plan-disabled-constraint-{shape}-oracle",
                $"図に入らない無効化された制約: {description}",
                DialectNames.Oracle
            )
            .Live(s =>
            {
                live(s);

                if (refused is not null)
                {
                    DetachedPair(s, DialectNames.Oracle, changed: false);
                }

                s.HiddenConstraints.AddRange(disabled.Select(c => c with { IsDisabled = true }));
                s.ExcludedConstraints.AddRange(disabled.Select(c => c.ToWarning()));
            })
            .Target(s =>
            {
                target(s);

                if (refused is not null)
                {
                    DetachedPair(s, DialectNames.Oracle, changed: true);
                }
            })
            .Select(X.SelectSelectable)
            .Expect(e => e.Excluded.Empty().Refused.Empty().Warnings.Exact(warnings ?? []))
            .OnRealDatabase(r =>
            {
                foreach (var constraint in disabled)
                {
                    r.Setup(constraint.ToSql() + ";");
                }

                if (refused is not null)
                {
                    r.RestoresAfterStop().ExpectsUnwarnedFailure(HiddenConstraintRefuses);
                }

                r.Expect(e =>
                {
                    if (refused is not null)
                    {
                        ExpectStoppedAndRestored(
                            e,
                            refused,
                            applied ?? [],
                            reattached,
                            alsoMissing ?? []
                        );
                    }
                    else
                    {
                        e.Outcome.Exact("committed").AfterDiff.Empty();
                    }
                });
            })
            .Tagged(
                AllDialects
                    .Except([DialectNames.Oracle])
                    .Aggregate(
                        RowTag.Ledger(ledgerItem),
                        (tag, dialect) => tag.Except(dialect, OnlyOracleHidesDisabledConstraints)
                    )
            );

    /// <summary>参照される表 dk_p と、参照する表 dk_c（主キー id）</summary>
    /// <param name="s">図</param>
    /// <param name="parentKey">dk_p の主キーの列（省けば id）</param>
    private static void ParentAndChild(S s, params string[] parentKey)
    {
        DisabledRowTable(s, "dk_p", parentKey.Length == 0 ? ["id"] : parentKey);
        DisabledRowTable(s, "dk_c", "id");
    }

    /// <summary>有効な外部キー fk_dk_live で dk_p の id を参照する表 dk_k</summary>
    private static void LiveChild(S s)
    {
        DisabledRowTable(s, "dk_k", "id");
        s.Fk("dk_p", "dk_k", "fk_dk_live", ("id", "v"));
    }

    /// <summary>dk_p から列を 1 本除いた <see cref="ParentAndChild"/></summary>
    private static void ParentWithoutColumn(S s, string column)
    {
        ParentAndChild(s);
        s["dk_p"].Columns.Remove(s.Col("dk_p", column));
    }

    /// <summary>NOT NULL の列 id・v・w の表（主キーは <paramref name="key"/> の列。空なら主キーなし）</summary>
    private static void DisabledRowTable(S s, string table, params string[] key) =>
        KeyedTable(s, DisabledRowType, table, key);
}

/// <summary>DB にあって図に入らない制約（Oracle の無効化された制約と、ほかのスキーマ・ほかの DB の表の外部キー）</summary>
/// <param name="Table">制約を持つ表</param>
/// <param name="Name">制約の名前</param>
/// <param name="Kind">種類（SQL の綴り）</param>
/// <param name="Columns">列の並び</param>
/// <param name="ReferencedTable">外部キーの参照先の表（ほかの種類は null）</param>
/// <param name="ReferencedColumns">外部キーが参照する列の並び（ほかの種類は空）</param>
internal sealed record HiddenConstraint(
    string Table,
    string Name,
    string Kind,
    IReadOnlyList<string> Columns,
    string? ReferencedTable,
    IReadOnlyList<string> ReferencedColumns
)
{
    /// <summary>制約を持つ表のほかのスキーマ（Oracle）・ほかの DB（MySQL）の名前（接続先の表なら null）</summary>
    public string? OutsideSchema { get; init; }

    /// <summary>無効化されているか</summary>
    public bool IsDisabled { get; init; }

    /// <summary>外部キー</summary>
    public static HiddenConstraint ForeignKey(
        string table,
        string name,
        string[] columns,
        string referencedTable,
        string[] referencedColumns
    ) => new(table, name, "FOREIGN KEY", columns, referencedTable, referencedColumns);

    /// <summary>一意制約</summary>
    public static HiddenConstraint Unique(string table, string name, params string[] columns) =>
        new(table, name, "UNIQUE", columns, null, []);

    /// <summary>主キー</summary>
    public static HiddenConstraint PrimaryKey(string table, string name, params string[] columns) =>
        new(table, name, "PRIMARY KEY", columns, null, []);

    /// <summary>接続先の表に、無効化された制約として作る文（末尾の <c>;</c> なし）</summary>
    public string ToSql() =>
        $"ALTER TABLE \"{Table}\" ADD CONSTRAINT \"{Name}\" {Kind} ({Quoted(Columns)})"
        + (
            ReferencedTable is null
                ? ""
                : $" REFERENCES \"{ReferencedTable}\" ({Quoted(ReferencedColumns)})"
        )
        + " DISABLE";

    /// <summary>取込がこの制約を図へ入れなかったことを告げる警告</summary>
    public SchemaImportWarning ToWarning() =>
        new(SchemaImportWarningKind.DisabledConstraintExcluded, Table, Name, Kind);

    private static string Quoted(IEnumerable<string> columns) =>
        string.Join(", ", columns.Select(column => $"\"{column}\""));
}
