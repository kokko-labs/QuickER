using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 自己参照の親参照（<c>Manager</c>・<c>Mentor</c>・<c>Successor</c>）のシナリオ。親の端・両端の Include、読んでいない口、
/// 親参照を入れたままの保存と一括挿入
/// </summary>
/// <remarks>
/// <para>
/// 両端のナビゲーションが同じクラスに並ぶので、EF Core の fix-up が読んだ行どうしをつなぐと、Include の木の外が埋まり、リモートの
/// 応答は輪になる。読む行は、自分が親の行（1）と、互いを指す 2 行（4・5）を含む。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>
    /// 社員の種まき（1 は自分が上司で後継・2 と 3 は 1 の部下・3 の指導役は 2・4 と 5 は互いの上司で後継・6 の後継は 2）
    /// </summary>
    private static ParityOp[] LinkedEmployees =>
        [
            new SeedOp(new EmployeeRow(1, "Boss")),
            new SeedOp(new EmployeeRow(2, "Ann", Manager: 1)),
            new SeedOp(new EmployeeRow(3, "Bob", Manager: 1, Mentor: 2)),
            new SeedOp(new EmployeeRow(4, "Cid")),
            new SeedOp(new EmployeeRow(5, "Dee")),
            new SeedOp(new EmployeeRow(6, "Eve", Successor: 2)),
        ];

    /// <summary>自分自身・互いを指す外部キーを書く手（<see cref="LinkedEmployees"/> の直後に流す）</summary>
    private static ParityOp[] LinkCycles =>
        [
            new LinkEmployeeOp(1, Manager: 1, Successor: 1),
            new LinkEmployeeOp(4, Manager: 5, Successor: 5),
            new LinkEmployeeOp(5, Manager: 4, Successor: 4),
        ];

    private const string Boss = "1:Boss:m1:s1";
    private const string Ann = "2:Ann:m1:s";
    private const string Bob = "3:Bob:m1:s";
    private const string Cid = "4:Cid:m5:s5";
    private const string Dee = "5:Dee:m4:s4";
    private const string Eve = "6:Eve:m:s2";

    /// <summary>2 段の Include の形・直前の逆向きへ戻るか・読めたときの行</summary>
    private static (TwoLevelInclude Include, bool ReturnsBack, string Rows)[] TwoLevelIncludes =>
        [
            (
                TwoLevelInclude.ReportsThenManager,
                true,
                "1 EmployeesByManager=[1 Manager=[1],2 Manager=[1],3 Manager=[1]] | 2 | 3 | "
                    + "4 EmployeesByManager=[5 Manager=[4]] | 5 EmployeesByManager=[4 Manager=[5]] | 6"
            ),
            (
                TwoLevelInclude.ManagerThenReports,
                true,
                "1 Manager=[1 EmployeesByManager=[1,2,3]] | 2 Manager=[1 EmployeesByManager=[1,2,3]] | "
                    + "3 Manager=[1 EmployeesByManager=[1,2,3]] | 4 Manager=[5 EmployeesByManager=[4]] | "
                    + "5 Manager=[4 EmployeesByManager=[5]] | 6"
            ),
            (
                TwoLevelInclude.SuccessorThenPredecessor,
                true,
                "1 Successor=[1 EmployeeBySuccessor=[1]] | 2 | 3 | 4 Successor=[5 EmployeeBySuccessor=[4]] | "
                    + "5 Successor=[4 EmployeeBySuccessor=[5]] | 6 Successor=[2 EmployeeBySuccessor=[6]]"
            ),
            (
                TwoLevelInclude.ManagerThenManager,
                false,
                "1 Manager=[1 Manager=[1]] | 2 Manager=[1 Manager=[1]] | 3 Manager=[1 Manager=[1]] | "
                    + "4 Manager=[5 Manager=[4]] | 5 Manager=[4 Manager=[5]] | 6"
            ),
            (
                TwoLevelInclude.ReportsThenReports,
                false,
                "1 EmployeesByManager=[1 EmployeesByManager=[1,2,3],2,3] | 2 | 3 | "
                    + "4 EmployeesByManager=[5 EmployeesByManager=[4]] | "
                    + "5 EmployeesByManager=[4 EmployeesByManager=[5]] | 6"
            ),
            (
                TwoLevelInclude.MentorThenManager,
                false,
                "1 | 2 | 3 Mentor=[2 Manager=[1]] | 4 | 5 | 6"
            ),
            (
                TwoLevelInclude.ReportsThenMentor,
                false,
                "1 EmployeesByManager=[1,2,3 Mentor=[2]] | 2 | 3 | 4 EmployeesByManager=[5] | "
                    + "5 EmployeesByManager=[4] | 6"
            ),
            (
                TwoLevelInclude.OrdersThenCustomer,
                true,
                "1 Orders=[10 Customer=[1],11 Customer=[1]] | 2 Orders=[12 Customer=[2]]"
            ),
            (
                TwoLevelInclude.CustomerThenOrders,
                true,
                "10 Customer=[1 Orders=[10,11]] | 11 Customer=[1 Orders=[10,11]] | 12 Customer=[2 Orders=[12]]"
            ),
        ];

    private static IEnumerable<ParityScenario> SelfReferenceParentScenarios()
    {
        yield return new(
            "self-reference-include-parents",
            LinkedEmployees,
            [
                .. LinkCycles,
                new ReadEmployeesOp(EmployeeRead.Superiors),
                ParityExpect.Outcome(
                    "self-reference-parents",
                    $"1 Manager=[{Boss}] Successor=[{Boss}] | "
                        + $"2 Manager=[{Boss}] | "
                        + $"3 Manager=[{Boss}] Mentor=[{Ann}] | "
                        + $"4 Manager=[{Dee}] Successor=[{Dee}] | "
                        + $"5 Manager=[{Cid}] Successor=[{Cid}] | "
                        + $"6 Successor=[{Ann}]"
                ),
            ]
        );

        yield return new(
            "self-reference-include-both-ends",
            LinkedEmployees,
            [
                .. LinkCycles,
                new ReadEmployeesOp(EmployeeRead.BothEnds),
                ParityExpect.Outcome(
                    "self-reference-both-ends",
                    $"1 EmployeeBySuccessor=[{Boss}] EmployeesByManager=[{Boss},{Ann},{Bob}] Manager=[{Boss}] Successor=[{Boss}] | "
                        + $"2 EmployeeBySuccessor=[{Eve}] Manager=[{Boss}] | "
                        + $"3 Manager=[{Boss}] | "
                        + $"4 EmployeeBySuccessor=[{Dee}] EmployeesByManager=[{Dee}] Manager=[{Dee}] Successor=[{Dee}] | "
                        + $"5 EmployeeBySuccessor=[{Cid}] EmployeesByManager=[{Cid}] Manager=[{Cid}] Successor=[{Cid}] | "
                        + $"6 Successor=[{Ann}]"
                ),
            ]
        );

        // 2 段の Include。直前の逆向きへ戻る形は、自己参照でもほかの表でも EF Core 版だけが循環として断る。同じ向きと、同じ表への
        // 別の外部キーは、どの実装先も同じ行を返す
        foreach (var (include, returnsBack, rows) in TwoLevelIncludes)
        {
            var name =
                $"two-level-include-{include switch
            {
                TwoLevelInclude.ReportsThenManager => "reports-then-manager",
                TwoLevelInclude.ManagerThenReports => "manager-then-reports",
                TwoLevelInclude.SuccessorThenPredecessor => "successor-then-predecessor",
                TwoLevelInclude.ManagerThenManager => "manager-then-manager",
                TwoLevelInclude.ReportsThenReports => "reports-then-reports",
                TwoLevelInclude.MentorThenManager => "mentor-then-manager",
                TwoLevelInclude.ReportsThenMentor => "reports-then-mentor",
                TwoLevelInclude.OrdersThenCustomer => "orders-then-customer",
                _ => "customer-then-orders",
            }}";

            yield return new(
                name,
                include is TwoLevelInclude.OrdersThenCustomer or TwoLevelInclude.CustomerThenOrders
                    ? [.. Basic]
                    : LinkedEmployees,
                [
                    .. include
                        is TwoLevelInclude.OrdersThenCustomer
                            or TwoLevelInclude.CustomerThenOrders
                        ? []
                        : LinkCycles,
                    new ReadTwoLevelsOp(include),
                    ParityExpect.OutcomeByKind(name, rows, efCore: returnsBack ? "cycle" : null),
                ]
            );
        }

        // 親を読まない口（Include の無い名前付きクエリ・GetAll・GetById）は、親も子も空のまま
        yield return new(
            "self-reference-parents-stay-null-without-include",
            LinkedEmployees,
            [
                .. LinkCycles,
                new ReadEmployeesOp(EmployeeRead.Plain),
                ParityExpect.Outcome("self-reference-plain-query", "1 | 2 | 3 | 4 | 5 | 6"),
                new ReadEmployeesOp(EmployeeRead.GetAll),
                ParityExpect.Outcome("self-reference-get-all", "1 | 2 | 3 | 4 | 5 | 6"),
                new ReadEmployeesOp(EmployeeRead.GetById),
                ParityExpect.Outcome("self-reference-get-by-id-own-parent", "1"),
                new ReadEmployeesOp(EmployeeRead.GetById, 4),
                ParityExpect.Outcome("self-reference-get-by-id-cycle", "4"),
            ]
        );

        foreach (var scenario in SelfReferenceParentSaveScenarios())
        {
            yield return scenario;
        }
    }

    private static IEnumerable<ParityScenario> SelfReferenceParentSaveScenarios()
    {
        // 読んだ上司の名前を変えたまま部下を書く（グラフ保存・更新 × 外部キーと親参照の一致・食い違い）
        foreach (var save in new[] { true, false })
        {
            foreach (var foreignKey in new int?[] { null, 6 })
            {
                var name =
                    $"self-reference-parent-{(save ? "save" : "update-async")}{(foreignKey is null ? "" : "-foreign-key-differs")}";
                var manager = foreignKey ?? 1;

                yield return new(
                    name,
                    LinkedEmployees,
                    [
                        new LoadEmployeeOp(S, 3, EmployeeRead.Superiors),
                        new EditManagerReferenceOp(S, foreignKey),
                        save ? new SaveOp(S) : new WriteEmployeeRootOp(S, Insert: false),
                        ParityExpect.Outcome($"{name}-saved", save ? "rows=1" : "updated=True"),
                        ParityExpect.StateRow(
                            $"{name}-parent-not-written",
                            "employees/1",
                            "name=Boss"
                        ),
                        ParityExpect.StateRow(
                            $"{name}-foreign-key-kept",
                            "employees/3",
                            "name=edited",
                            $"manager={manager}"
                        ),
                        new EmployeeRootOp(S),
                        ParityExpect.Outcome(
                            $"{name}-caller-parent-kept",
                            $"{(save ? "Unchanged" : "Updated")} m{manager} "
                                + "3 Manager=[1:changed:m:s] Mentor=[2:Ann:m1:s] manager=Updated"
                        ),
                    ]
                );
            }
        }

        // 新しい部下に、読んだ上司を入れて書く（グラフ保存・挿入 × 一致・食い違い）
        foreach (var save in new[] { true, false })
        {
            foreach (var manager in new[] { 1, 6 })
            {
                var name =
                    $"self-reference-parent-{(save ? "save" : "insert-async")}-new-row{(manager == 1 ? "" : "-foreign-key-differs")}";

                yield return new(
                    name,
                    LinkedEmployees,
                    [
                        new LoadEmployeeOp("P", 1, EmployeeRead.BothEnds),
                        new NewEmployeeWithManagerOp(S, new EmployeeRow(9, "New", manager), "P"),
                        save ? new SaveOp(S) : new WriteEmployeeRootOp(S, Insert: true),
                        ParityExpect.Outcome($"{name}-saved", save ? "rows=1" : "inserted"),
                        ParityExpect.StateRow(
                            $"{name}-written",
                            "employees/9",
                            $"manager={manager}"
                        ),
                        new EmployeeRootOp(S),
                        ParityExpect.Outcome(
                            $"{name}-caller-parent-kept",
                            $"{(save ? "Unchanged" : "Added")} m{manager} 9 Manager=[1:Boss:m:s!EmployeesByManager] manager=Unchanged"
                        ),
                        // 上司の部下の一覧に、書いた行が足されない
                        new EmployeeRootOp("P"),
                        ParityExpect.Outcome(
                            $"{name}-parent-collection-kept",
                            $"Unchanged m 1 EmployeesByManager=[{Ann},{Bob}]"
                        ),
                    ]
                );
            }
        }

        // 両端を読んだ行を、部下の編集ごとグラフ保存する。部下の親参照は空のまま
        yield return new(
            "self-reference-parent-both-ends-graph-save",
            LinkedEmployees,
            [
                new LinkEmployeeOp(1, Manager: 6, Successor: null),
                new LoadEmployeeOp(S, 1, EmployeeRead.BothEnds),
                new EditEmployeeOp(S, 3, ParityEmployeeRelation.Mentor, null),
                new EditManagerReferenceOp(S),
                new SaveOp(S),
                ParityExpect.Outcome("both-ends-save-writes-root-and-report", "rows=2"),
                ParityExpect.StateRow(
                    "both-ends-save-root",
                    "employees/1",
                    "name=edited",
                    "manager=6"
                ),
                ParityExpect.StateRow(
                    "both-ends-save-report",
                    "employees/3",
                    "manager=1",
                    "mentor=null"
                ),
                ParityExpect.StateRow(
                    "both-ends-save-parent-not-written",
                    "employees/6",
                    "name=Eve"
                ),
                new EmployeeRootOp(S),
                ParityExpect.Outcome(
                    "both-ends-save-caller-graph-kept",
                    $"Unchanged m6 1 EmployeesByManager=[{Ann},{Bob}] Manager=[6:changed:m:s2] manager=Updated"
                ),
            ]
        );

        // 上司を読んだ行を消す。上司は消えない
        yield return new(
            "self-reference-parent-graph-delete",
            LinkedEmployees,
            [
                new LoadEmployeeOp(S, 3, EmployeeRead.Superiors),
                new MarkRemovedOp(S, "employees/3"),
                new SaveOp(S),
                ParityExpect.Outcome("parent-graph-delete-counts-own-row", "rows=1"),
                ParityExpect.StateKeys(
                    "parent-graph-delete-keeps-parents",
                    "employees/1",
                    "employees/2",
                    "employees/4",
                    "employees/5",
                    "employees/6"
                ),
            ]
        );

        foreach (
            var scenario in Enumerable.Concat(
                OwnParentScenarios().Concat(FilledNavigationScenarios()),
                ReportManagerScenarios()
            )
        )
        {
            yield return scenario;
        }

        // 一括挿入：同じバッチの上司を親参照に入れた部下を、外部キーのとおりに書き、手元のナビゲーションを変えない
        foreach (var manager in new int?[] { 8, null, 1 })
        {
            var name =
                $"self-reference-parent-bulk-insert-{manager switch { 8 => "same", null => "without", _ => "other" }}-foreign-key";
            var key = manager?.ToString(System.Globalization.CultureInfo.InvariantCulture);

            yield return new(
                name,
                LinkedEmployees,
                [
                    new BulkInsertWithManagerOp(
                        new EmployeeRow(8, "Head"),
                        new EmployeeRow(9, "Rep", manager)
                    ),
                    ParityExpect.Outcome($"{name}-inserted", "inserted=2"),
                    ParityExpect.StateRow(
                        $"{name}-written",
                        "employees/9",
                        $"manager={key ?? "null"}"
                    ),
                    new EmployeeRootOp("b1"),
                    ParityExpect.Outcome(
                        $"{name}-report-kept",
                        $"Added m{key} 9 Manager=[8:Head:m:s] manager=Added"
                    ),
                    new EmployeeRootOp("b0"),
                    ParityExpect.Outcome($"{name}-manager-kept", "Added m 8"),
                ]
            );
        }
    }

    /// <summary>
    /// 自分自身を指す行を書く（経路 × 1 対多・1 対 1・代替キーを持つ表 × 親参照と外部キー＝両方が自分・外部キーだけが自分・親参照だけが自分）。
    /// 親参照だけが自分のグラフ保存は断られ、ほかは外部キーのとおりに書いて、手元の外部キーとナビゲーションを変えない
    /// </summary>
    private static IEnumerable<ParityScenario> OwnParentScenarios()
    {
        foreach (var write in System.Enum.GetValues<RowWrite>())
        {
            foreach (var foreignKey in System.Enum.GetValues<SelfForeignKey>())
            {
                foreach (var shape in new[] { "both", "key-only", "reference-only" })
                {
                    var isNew = write is not (RowWrite.Save or RowWrite.Update);
                    var id = isNew ? 9 : 3;
                    int? other = shape == "reference-only" ? 4 : null;
                    var column = Column(foreignKey);
                    var name =
                        $"self-reference-own-row-{column}-{shape}-{write switch
                        {
                            RowWrite.Save => "save",
                            RowWrite.SaveNew => "save-new",
                            RowWrite.Update => "update-async",
                            RowWrite.Insert => "insert-async",
                            RowWrite.SaveGone => "save-gone-insert-when-missing",
                            _ => "bulk-insert",
                        }}";
                    var result = write switch
                    {
                        RowWrite.Save or RowWrite.SaveNew => "rows=1",
                        RowWrite.Update => "updated=True",
                        RowWrite.Insert => "inserted",
                        RowWrite.SaveGone => "rows=2",
                        _ => "inserted=1",
                    };
                    var writeOp = new WriteOwnParentOp(
                        S,
                        write,
                        foreignKey,
                        shape != "key-only",
                        other
                    );

                    // グラフ保存は、親参照と外部キーが別の行を指す形を断り、何も書かない（GraphConsistency）
                    yield return shape == "reference-only"
                    && write is (RowWrite.Save or RowWrite.SaveNew or RowWrite.SaveGone)
                        ? new(name, Seeds(foreignKey), [writeOp, .. Refused(name, foreignKey)])
                        : new(
                            name,
                            Seeds(foreignKey),
                            [
                                writeOp,
                                ParityExpect.Outcome(
                                    $"{name}-caller-row-kept",
                                    $"{result} {Row(foreignKey, id, other ?? id)}{(shape == "key-only" ? "" : $" {foreignKey}={Table(foreignKey)}/{id}")}"
                                ),
                                ParityExpect.StateRow(
                                    $"{name}-foreign-key-written",
                                    $"{Table(foreignKey)}/{id}",
                                    $"{column}={other ?? id}"
                                ),
                                // 消えた行の保存は、もう 1 行も同じ保存で入れる
                                .. write == RowWrite.SaveGone
                                    ? new ParityOp[]
                                    {
                                        ParityExpect.StateRow(
                                            $"{name}-other-row-written",
                                            $"{Table(foreignKey)}/10",
                                            $"{column}={other ?? 10}"
                                        ),
                                    }
                                    : [],
                            ]
                        );
                }
            }
        }

        static string Row(SelfForeignKey foreignKey, int id, int key) =>
            foreignKey switch
            {
                SelfForeignKey.Manager =>
                    $"employees/{id} name={Name(id)} manager={key} mentor={(id == 3 ? "2" : "null")} successor=null",
                SelfForeignKey.Successor =>
                    $"employees/{id} name={Name(id)} manager={(id == 3 ? "1" : "null")} mentor={(id == 3 ? "2" : "null")} successor={key}",
                _ => $"customers/{id} name={Name(id)} note=null code='K{id}' referrer={key}",
            };

        static string Name(int id) => id == 3 ? "Bob" : "New";
    }

    private static string Table(SelfForeignKey foreignKey) =>
        foreignKey == SelfForeignKey.Referrer ? "customers" : "employees";

    private static string Column(SelfForeignKey foreignKey) =>
        foreignKey.ToString().ToLowerInvariant();

    /// <summary>種まきの 6 行（顧客は、社員と同じ Id と名前の行）</summary>
    private static ParityOp[] Seeds(SelfForeignKey foreignKey) =>
        foreignKey == SelfForeignKey.Referrer
            ?
            [
                new SeedOp(new CustomerRow(1, "Boss")),
                new SeedOp(new CustomerRow(2, "Ann", Referrer: 1)),
                new SeedOp(new CustomerRow(3, "Bob", Referrer: 1)),
                new SeedOp(new CustomerRow(4, "Cid")),
                new SeedOp(new CustomerRow(5, "Dee")),
                new SeedOp(new CustomerRow(6, "Eve", Referrer: 2)),
            ]
            : LinkedEmployees;

    /// <summary>
    /// 両端のナビゲーションに自分自身を入れた行の直接の書き込み（経路 × 表 × 結末 × コレクションの形）。どの結末でも手元の
    /// ナビゲーションは同じインスタンスのまま、コレクションは同じ行を同じ順に持つ
    /// </summary>
    private static IEnumerable<ParityScenario> FilledNavigationScenarios()
    {
        foreach (var foreignKey in new[] { SelfForeignKey.Manager, SelfForeignKey.Referrer })
        {
            // 照会の口も同じ行を渡す（顧客 3 は顧客 1 のコードを、社員 3 は社員 6 の後継を取る。どちらも子を持たない行）
            foreach (var check in System.Enum.GetValues<RowCheck>())
            {
                foreach (var shape in System.Enum.GetValues<ParityCollectionShape>())
                {
                    var name =
                        $"self-reference-filled-{Table(foreignKey)}-check-{check}-{shape}".ToLowerInvariant();
                    var result =
                        check == RowCheck.References ? "refs=[]"
                        : foreignKey == SelfForeignKey.Referrer
                            ? "violations=[UQ_customers_code:(Code)]"
                        : "violations=[UQ_employees_successor:(SuccessorId)]";

                    yield return new(
                        name,
                        Seeds(foreignKey),
                        [
                            new CheckFilledNavigationsOp(check, foreignKey, shape),
                            ParityExpect.Outcome(
                                $"{name}-navigations-kept",
                                $"{result} changed=[]"
                            ),
                            ParityExpect.StateRows($"{name}-rows", 6),
                        ]
                    );
                }
            }

            foreach (var write in new[] { RowWrite.Update, RowWrite.Insert })
            {
                foreach (var ending in System.Enum.GetValues<WriteEnding>())
                {
                    if (write == RowWrite.Insert && ending == WriteEnding.Gone)
                    {
                        continue;
                    }

                    foreach (var shape in System.Enum.GetValues<ParityCollectionShape>())
                    {
                        var id = write == RowWrite.Insert || ending == WriteEnding.Gone ? 9 : 3;
                        var name =
                            $"self-reference-filled-{Table(foreignKey)}-{write}-{ending}-{shape}".ToLowerInvariant();
                        var result = ending switch
                        {
                            WriteEnding.Written => write == RowWrite.Insert
                                ? "inserted"
                                : "updated=True",
                            WriteEnding.Gone => "updated=False",
                            WriteEnding.Refused => "refused",
                            _ => "cancelled",
                        };
                        var refused = ending == WriteEnding.Refused;
                        var row =
                            foreignKey == SelfForeignKey.Referrer
                                ? $"customers/{id} name=New note=null code='K{(refused ? 1 : id)}' referrer=4"
                                : $"employees/{id} name=New manager=4 mentor=null successor={(refused ? 2 : 5)}";

                        yield return new(
                            name,
                            Seeds(foreignKey),
                            [
                                new WriteFilledNavigationsOp(write, foreignKey, ending, shape),
                                ParityExpect.Outcome(
                                    $"{name}-navigations-kept",
                                    $"{result} {row} changed=[]"
                                ),
                                ParityExpect.StateRows(
                                    $"{name}-rows",
                                    write == RowWrite.Insert && ending == WriteEnding.Written
                                        ? 7
                                        : 6
                                ),
                            ]
                        );
                    }
                }
            }
        }
    }

    /// <summary>
    /// 部下の置き場所（根・もう 1 人の部下）× 親参照の指す行（空・根・もう 1 人の部下・自分）× 更新・新しい行のグラフ保存。
    /// 親参照が空か置き場所の行なら外部キーのとおりに書き、別の行なら断る（部下を移して親参照を置き直し忘れた形を含む）
    /// </summary>
    private static IEnumerable<ParityScenario> ReportManagerScenarios()
    {
        foreach (var isNew in new[] { false, true })
        {
            foreach (var underSibling in new[] { false, true })
            {
                foreach (var reference in System.Enum.GetValues<ReportManager>())
                {
                    var id = isNew ? 9 : 3;
                    var holder = underSibling ? 2 : 1;
                    var name =
                        $"self-reference-report-{(isNew ? "new" : "updated")}-under-{(underSibling ? "sibling" : "root")}-manager-{reference switch
                        {
                            ReportManager.None => "none",
                            ReportManager.Root => "root",
                            ReportManager.Sibling => "sibling",
                            _ => "self",
                        }}";
                    var manager = reference switch
                    {
                        ReportManager.None => "none",
                        ReportManager.Root => "employees/1",
                        ReportManager.Sibling => "employees/2",
                        _ => $"employees/{id}",
                    };

                    var save = new SaveReportOp(S, underSibling, reference, isNew);
                    var agrees =
                        reference is ReportManager.None || manager == $"employees/{holder}";

                    yield return agrees
                        ? new(
                            name,
                            LinkedEmployees,
                            [
                                save,
                                ParityExpect.Outcome(
                                    $"{name}-caller-row-kept",
                                    $"rows=1 m{holder} manager={manager}"
                                ),
                                ParityExpect.StateRow(
                                    $"{name}-foreign-key-written",
                                    $"employees/{id}",
                                    $"manager={holder}"
                                ),
                            ]
                        )
                        : new(
                            name,
                            LinkedEmployees,
                            [save, .. Refused(name, SelfForeignKey.Manager)]
                        );
                }
            }
        }
    }

    /// <summary>親参照と外部キーが別の行を指すグラフ保存は断られ、種まきの行がそのまま残る</summary>
    private static ParityOp[] Refused(string name, SelfForeignKey foreignKey) =>
        [
            ParityExpect.Throws($"{name}-refused", "InvalidOperationException"),
            ParityExpect.StateRows($"{name}-no-row-added", 6),
            ParityExpect.StateRow(
                $"{name}-row-not-written",
                $"{Table(foreignKey)}/3",
                "name=Bob",
                foreignKey == SelfForeignKey.Referrer
                    ? "referrer=1"
                    : "manager=1 mentor=2 successor=null"
            ),
        ];
}
