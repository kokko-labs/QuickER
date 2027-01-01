using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 実装先どうしの一致の乱数の操作の列の次元表・網羅しない組の一覧・台帳の行
/// </summary>
/// <remarks>
/// <para>
/// ケースは、種 1 つのシナリオ（<see cref="BackendParityGenerator.Create"/> が返したもの）の操作 1 つ。観測はシナリオを作った後、
/// 流す前に、シナリオの名前と操作の記録を読むだけで、生成器の乱数を引かない（種の指紋は変わらない）。
/// </para>
/// <para>
/// 網羅しない組の照合は、既定の種の数で、すべての種を流し終えたときだけ行う（違いのあった種が 3 つになると流すのを
/// 打ち切る＝そのときはテストがすでに赤）。範囲は <see cref="RandomScope"/>。
/// </para>
/// </remarks>
internal static class BackendParityDimensions
{
    /// <summary>網羅しない組の照合の範囲（乱数の操作の列）</summary>
    public const string RandomScope = "random";

    /// <summary>操作の範囲（どの実装先で流すか）</summary>
    public const string Mode = "Mode";

    /// <summary>操作の種類</summary>
    public const string OpKind = "OpKind";

    /// <summary>保存・更新の並行性の扱い</summary>
    public const string Concurrency = "Concurrency";

    /// <summary>並行性の扱いの引数を持たない操作</summary>
    private const string NotApplicable = "NotApplicable";

    /// <summary>因子：受け入れた手の差を持つ手か</summary>
    public const string Deviation = "Deviation";

    /// <summary>受け入れた手の差を持たない手の水準</summary>
    private const string NoDeviation = "None";

    /// <summary>因子：連絡先の手が扱う関係（連絡先を持つコレクション・付け替える外部キー）</summary>
    public const string ContactRelation = "ContactRelation";

    /// <summary>因子：その保存に当たる Save フックの規則の振る舞い</summary>
    public const string HookRule = "HookRule";

    /// <summary>因子：グラフ保存の形（<see cref="ParityGraphShape"/>。形を 2 つ持つ保存は、形ごとに 1 つ数える）</summary>
    public const string GraphShape = "GraphShape";

    /// <summary>規則が当たらない保存・連絡先の関係を持たない手の水準</summary>
    private const string NoneLevel = "None";

    /// <summary>並行性の扱いの引数を渡す操作（グラフ保存の単数・複数と UpdateAsync）</summary>
    private static readonly string[] ModeTakingKinds =
    [
        "Save",
        "SaveManyOrders",
        "UpdateOrder",
        "SaveCustomer",
        "UpdateCustomer",
        "SaveEmployee",
    ];

    /// <summary>リモート面に無い操作（Include の取得・列の条件の一括削除・除外 blob の Stream アクセサ）</summary>
    private static readonly string[] NonRemoteKinds =
    [
        "LoadOrderWithLines",
        "ExecuteDeleteOrders",
        "WriteBlob",
        "ReadBlob",
        "LoadCustomerWithContacts",
    ];

    /// <summary>連絡先の関係を持つ手</summary>
    private static readonly string[] ContactRelationKinds =
    [
        "AttachContact",
        "RetargetContact",
        "ClearContactKey",
    ];

    /// <summary>顧客のグラフ保存（Save フックの規則が当たり得る手）</summary>
    private static readonly string[] CustomerSaveKinds = ["SaveCustomer", "SaveManyCustomers"];

    /// <summary>顧客のグラフ保存の形</summary>
    private static readonly string[] CustomerShapes =
    [
        nameof(ParityGraphShape.ContactOtherParent),
        nameof(ParityGraphShape.ContactSameParentTwice),
        nameof(ParityGraphShape.ReferrerHeld),
        nameof(ParityGraphShape.TakesReleasedName),
        nameof(ParityGraphShape.TakesReleasedNameEarly),
        nameof(ParityGraphShape.OneToOneChild),
        nameof(ParityGraphShape.TakesDeletedName),
    ];

    /// <summary>顧客のスロット（それ以外は注文のスロット）</summary>
    private static readonly string[] CustomerSlots =
    [
        "C",
        "D",
        "TC",
        "TD",
        BackendParityGenerator.HookSlot,
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    Mode,
                    Enum.GetValues<ParityGeneratorMode>()
                        .Select(value => new Level(value.ToString()))
                        .ToList(),
                    "種を 3 で割った余りで決まる操作の範囲（Common＝リモート面の操作だけ・Full＝全機能面の操作も・Blob＝除外 blob の Stream アクセサも）"
                ),
                new Factor(
                    OpKind,
                    [
                        new Level("InsertCustomer"),
                        new Level("InsertOrder"),
                        new Level("InsertLine"),
                        new Level("Load"),
                        new Level("LoadOrderWithLines"),
                        new Level("AttachLine"),
                        new Level("AddLine"),
                        new Level("EditMemo"),
                        new Level("EditQuantity"),
                        new Level("MarkRemovedLine"),
                        new Level("MarkRemovedRoot"),
                        new Level("Save"),
                        new Level("SaveManyOrders"),
                        new Level("UpdateOrder"),
                        new Level("Delete"),
                        new Level("OutsideDelete"),
                        new Level("OutsideEditMemo"),
                        new Level("ExecuteDeleteOrders"),
                        new Level("WriteBlob"),
                        new Level("ReadBlob"),
                        new Level("InsertContact"),
                        new Level("LoadCustomer"),
                        new Level("LoadCustomerWithContacts"),
                        new Level("AttachContact"),
                        new Level("AttachReferral"),
                        new Level("EditCustomerNote"),
                        new Level("EditCustomerName"),
                        new Level("EditCustomerCode"),
                        new Level("SetReferrer"),
                        new Level("ClearReferrer"),
                        new Level("EditContactLabel"),
                        new Level("RetargetContact"),
                        new Level("ClearContactKey"),
                        new Level("MarkRemovedContact"),
                        new Level("MarkRemovedCustomer"),
                        new Level("SaveCustomer"),
                        new Level("SaveManyCustomers"),
                        new Level("UpdateCustomer"),
                        new Level("NewCustomerRoot"),
                        new Level("InsertEmployee"),
                        new Level("LoadEmployee"),
                        new Level("AttachEmployee"),
                        new Level("RetargetEmployee"),
                        new Level("SaveEmployee"),
                        new Level("InsertProfile"),
                        new Level("AttachProfile"),
                        new Level("NewProfile"),
                        new Level("EditProfile"),
                        new Level("MarkRemovedProfile"),
                    ],
                    "操作の記録の型（挿入は行の表で、削除の印は行の表で、顧客の編集は列で、連絡先の編集は付け替えか外すかで分ける。グラフ保存は根の表で分ける。1 対 1 の子の列の手〔プロフィールの挿入・保存先と新しいプロフィールを根へ置く・列の書き換え・削除の印〕はプロフィールの水準で分ける）"
                ),
                new Factor(
                    ContactRelation,
                    [
                        new Level(NotApplicable),
                        .. Enum.GetValues<ParityContactRelation>()
                            .Select(value => new Level(value.ToString())),
                    ],
                    "連絡先を持つコレクション（AttachContact）・付け替えるか外す外部キー（RetargetContact・ClearContactKey）。参照アクションごとの外部キー（必須×NO ACTION・任意×NO ACTION・SET NULL・SET DEFAULT・一意制約の参照）"
                ),
                new Factor(
                    HookRule,
                    [
                        new Level(NoneLevel),
                        .. RandomHookBehaviors()
                            .Where(value => value != ParityHookBehavior.Record)
                            .Select(value => new Level(value.ToString())),
                    ],
                    "その顧客のグラフ保存に当たる Save フックの規則の振る舞い（列の末尾にだけ置く）"
                ),
                new Factor(
                    Concurrency,
                    [
                        new Level(
                            nameof(ConcurrencyMode.Optimistic),
                            AxisMember.Of(ConcurrencyMode.Optimistic)
                        ),
                        new Level(
                            nameof(ConcurrencyMode.ForceOverwrite),
                            AxisMember.Of(ConcurrencyMode.ForceOverwrite)
                        ),
                        new Level(NotApplicable),
                    ],
                    "保存・更新に渡す並行性の扱い（引数を持たない操作は NotApplicable）"
                ),
                new Factor(
                    Deviation,
                    [
                        new Level(NoDeviation),
                        .. Enum.GetValues<ParityDeviation>()
                            .Select(value => new Level(value.ToString())),
                    ],
                    "受け入れた手の差を持つ手か（BackendParityKnownDifferences.AcceptedDeviations・列の末尾にだけ置く。宣言した実装先はその手から後を比べない）"
                ),
                new Factor(
                    GraphShape,
                    [
                        new Level(NoneLevel),
                        .. Enum.GetValues<ParityGraphShape>()
                            .Where(value => value != ParityGraphShape.None)
                            .Select(value => new Level(value.ToString())),
                    ],
                    "列の途中のグラフ保存の形（外部キーが同じ保存のほかの行も指すのにナビゲーションは 1 本だけ＝EF Core の登録の fix-up がコレクションを書き換える形・同じ保存の行が手放す一意な名前を取る形。形を持たない手は None）"
                ),
            ],
            isValid: IsValid
        );

    /// <summary>乱数の列が作る Save フックの振る舞い（規則の無い呼び出しの <see cref="ParityHookBehavior.Record"/> を含む）</summary>
    /// <remarks>
    /// 外したものは決まった形のシナリオだけが使う。生成器にこの手を足すと種の列が変わり、既知の失敗の一覧と網羅しない組の一覧が
    /// 書いた再現が別の形になるので、水準に載せずに外す。操作の表とフックの結果の表（<see cref="BackendParityOutcomeDimensions"/>）が同じ
    /// 一覧を読む。
    /// </remarks>
    internal static IEnumerable<ParityHookBehavior> RandomHookBehaviors() =>
        Enum.GetValues<ParityHookBehavior>()
            .Except([
                ParityHookBehavior.AssignKey,
                ParityHookBehavior.EditKeyThenContinue,
                ParityHookBehavior.AfterWriteBlob,
                ParityHookBehavior.AfterWriteNonExcludedColumn,
                ParityHookBehavior.AfterWriteUnknownColumn,
                ParityHookBehavior.AfterExecuteSql,
                ParityHookBehavior.EditBlobsThenContinue,
                ParityHookBehavior.UnsetBlobsThenContinue,
                ParityHookBehavior.EditRowThenContinue,
                ParityHookBehavior.RemoveRowThenContinue,
                ParityHookBehavior.KeepRowThenContinue,
                ParityHookBehavior.AddRemovedLineThenContinue,
                ParityHookBehavior.TakeLinesOutThenContinue,
                ParityHookBehavior.MoveLinesThenContinue,
                ParityHookBehavior.AfterEditRow,
                ParityHookBehavior.AfterChangeRowKey,
                ParityHookBehavior.AfterDeleteRowThenEdit,
                ParityHookBehavior.AfterAddLine,
                ParityHookBehavior.AfterTakeLinesOut,
                ParityHookBehavior.AfterReplaceLines,
                ParityHookBehavior.AfterReorderLines,
            ]);

    /// <summary>網羅しない組の一覧（範囲は <see cref="RandomScope"/> だけ）</summary>
    public static CoverageGapSet Gaps { get; } =
        CoverageGap.Set(
            EngineIds.GeneratedRuntime,
            [
                CoverageGap.AcceptedMatching(
                    RandomScope,
                    "P1-3",
                    "EF Core 版 Repository は除外 blob の Stream アクセサを持たず（NotSupportedException＝docs/code-generation-columns.md の「Stream accessors: Read/Write{Column}Async」の「Cannot be used in EF Core mode」）、リモート面は Include の取得と一括削除を持たない（Query() は全機能面だけ＝同じ docs の「Remote-capable interfaces」の面の表）ので、両方の操作を含む列は QuickER 版とインメモリでしか流せず、実装先どうしの一致として比べる意味が無い。Include で読んだ行の除外 blob が保存で消えないことは、Full の範囲の最後の状態の比較（除外 blob を含めて比べる＝BackendParityBackend の Order の includeBlobs）が見ている",
                    Mode,
                    OpKind,
                    (mode, kind) =>
                        (
                            mode == nameof(ParityGeneratorMode.Full)
                            && kind is "WriteBlob" or "ReadBlob"
                        )
                        || (
                            mode == nameof(ParityGeneratorMode.Blob)
                            && kind
                                is "LoadOrderWithLines"
                                    or "ExecuteDeleteOrders"
                                    or "LoadCustomerWithContacts"
                        )
                ),
                // 普段の 200 種で末尾の手と範囲の組み合わせが足りない 3 組（Blob×CustomerCode・Common×ReferencedKeyUpdate・
                // Full×ThrowBefore）と、生成器が作らない SaveManyOrders×ForceOverwrite は、網羅の行（BackendParityCoverageRows）が埋める
            ]
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            "Parity",
            "実装先どうしの一致（乱数の操作の列）",
            Table,
            BackendParityScenarios.All.Count,
            [
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityBackend.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityCoverageRows.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityDimensions.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Customers.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Employees.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityGenerator.Values.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityKnownDifferences.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityOperations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityOperations.SelfReference.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRunner.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParityScenarios.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/BackendParitySqlServerRuntimeTests.cs",
            ],
            [
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.InMemory",
                "src/QuickER.Runtime.AspNetCore",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime",
            ]
        );

    /// <summary>シナリオの操作を、流す前にケースとして数える（シナリオの名前と操作の記録を読むだけで乱数を引かない）</summary>
    /// <param name="counter">数える先</param>
    /// <param name="scenario">種から作ったシナリオ（名前の末尾が操作の範囲）</param>
    public static void Observe(CoverageCounter counter, ParityScenario scenario)
    {
        foreach (var assignment in Assignments(scenario))
        {
            counter.Observe(assignment);
        }
    }

    /// <summary>シナリオの操作ごとの割り当て（<see cref="Observe"/> が数える値。網羅の行の名指しの検査も読む）</summary>
    /// <param name="scenario">シナリオ（名前の末尾が操作の範囲）</param>
    public static IEnumerable<IReadOnlyDictionary<string, string>> Assignments(
        ParityScenario scenario
    )
    {
        var mode = scenario.Name.Split('-')[^1];
        var rule = scenario.Options?.HookRules?.SingleOrDefault();

        foreach (var op in scenario.Ops)
        {
            foreach (var shape in ShapesOf(op))
            {
                yield return new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [Mode] = mode,
                    [OpKind] = KindOf(op),
                    [Concurrency] = ConcurrencyOf(op),
                    [Deviation] = op is DeviatingOp deviating
                        ? deviating.Deviation.ToString()
                        : NoDeviation,
                    [ContactRelation] = ContactRelationOf(op),
                    [HookRule] =
                        rule is not null && HoldsHookSlot(op)
                            ? rule.Behavior.ToString()
                            : NoneLevel,
                    [GraphShape] = shape,
                };
            }
        }
    }

    /// <summary>保存の手が書いたグラフの形（形ごとに 1 つ。形を持たない手は <c>None</c> の 1 つ）</summary>
    private static IEnumerable<string> ShapesOf(ParityOp op)
    {
        var shape = op switch
        {
            DeviatingOp deviating => deviating.Inner switch
            {
                SaveOp save => save.Shape,
                SaveManyCustomersOp many => many.Shape,
                _ => ParityGraphShape.None,
            },
            SaveOp save => save.Shape,
            SaveManyCustomersOp many => many.Shape,
            _ => ParityGraphShape.None,
        };

        if (shape == ParityGraphShape.None)
        {
            return [NoneLevel];
        }

        return Enum.GetValues<ParityGraphShape>()
            .Where(value => value != ParityGraphShape.None && shape.HasFlag(value))
            .Select(value => value.ToString());
    }

    /// <summary>操作の種類（知らない型は型の名前を返す＝宣言していない水準として観測が断る）</summary>
    private static string KindOf(ParityOp op) =>
        op switch
        {
            DeviatingOp deviating => KindOf(deviating.Inner),
            InsertOp { Row: CustomerRow } => "InsertCustomer",
            InsertOp { Row: OrderRow } => "InsertOrder",
            InsertOp { Row: NullColumnOrderRow } => "InsertOrder",
            InsertOp { Row: LineRow } => "InsertLine",
            InsertOp { Row: ContactRow } => "InsertContact",
            InsertOp { Row: EmployeeRow } => "InsertEmployee",
            InsertOp { Row: CustomerProfileRow } => "InsertProfile",
            AttachProfileOp => "AttachProfile",
            NewProfileOp => "NewProfile",
            EditProfileOp => "EditProfile",
            MarkRemovedOp removed
                when removed.Key.StartsWith("customer_profiles/", StringComparison.Ordinal) =>
                "MarkRemovedProfile",
            LoadOp { Table: "customers" } => "LoadCustomer",
            LoadOp { Table: "employees" } => "LoadEmployee",
            AttachEmployeeOp => "AttachEmployee",
            EditEmployeeOp => "RetargetEmployee",
            SaveOp { Slot: "E" } => "SaveEmployee",
            LoadOp => "Load",
            LoadCustomerWithContactsOp => "LoadCustomerWithContacts",
            AttachContactOp => "AttachContact",
            AttachChildCustomerOp => "AttachReferral",
            EditCustomerOp { NewName: not null } => "EditCustomerName",
            EditCustomerOp { Code: not null } => "EditCustomerCode",
            EditCustomerOp { Referrer: not null } => "SetReferrer",
            EditCustomerOp { ClearReferrer: true } => "ClearReferrer",
            EditCustomerOp => "EditCustomerNote",
            EditContactOp { Target: null } => "EditContactLabel",
            EditContactOp { Target: { Customer: null, Code: null } } => "ClearContactKey",
            EditContactOp => "RetargetContact",
            MarkRemovedOp removed
                when removed.Key.StartsWith("contacts/", StringComparison.Ordinal) =>
                "MarkRemovedContact",
            MarkRemovedOp removed
                when removed.Key.StartsWith("customers/", StringComparison.Ordinal) =>
                "MarkRemovedCustomer",
            SaveOp save when CustomerSlots.Contains(save.Slot) => "SaveCustomer",
            SaveManyCustomersOp => "SaveManyCustomers",
            UpdateCustomerOp => "UpdateCustomer",
            NewRootOp { Row: CustomerRow } => "NewCustomerRoot",
            LoadOrderWithLinesOp => "LoadOrderWithLines",
            AttachLineOp => "AttachLine",
            AddLineOp => "AddLine",
            EditMemoOp => "EditMemo",
            EditQuantityOp => "EditQuantity",
            MarkRemovedOp removed
                when removed.Key.StartsWith("order_lines/", StringComparison.Ordinal) =>
                "MarkRemovedLine",
            MarkRemovedOp removed
                when removed.Key.StartsWith("orders/", StringComparison.Ordinal) =>
                "MarkRemovedRoot",
            SaveOp => "Save",
            SaveManyOrdersOp => "SaveManyOrders",
            UpdateOrderOp => "UpdateOrder",
            DeleteOp => "Delete",
            OutsideDeleteOp => "OutsideDelete",
            OutsideEditMemoOp => "OutsideEditMemo",
            ExecuteDeleteOrdersOp => "ExecuteDeleteOrders",
            WriteBlobOp => "WriteBlob",
            ReadBlobOp => "ReadBlob",
            _ => op.GetType().Name,
        };

    /// <summary>操作が渡す並行性の扱い（省略した引数は既定の Optimistic）</summary>
    private static string ConcurrencyOf(ParityOp op) =>
        op switch
        {
            DeviatingOp deviating => ConcurrencyOf(deviating.Inner),
            SaveOp save => (save.Options ?? new()).Mode.ToString(),
            SaveManyOrdersOp many => (many.Options ?? new()).Mode.ToString(),
            UpdateOrderOp update => update.Mode.ToString(),
            UpdateCustomerOp update => update.Mode.ToString(),
            _ => NotApplicable,
        };

    /// <summary>連絡先の手が扱う関係</summary>
    private static string ContactRelationOf(ParityOp op) =>
        op switch
        {
            DeviatingOp deviating => ContactRelationOf(deviating.Inner),
            AttachContactOp attach => attach.Relation.ToString(),
            EditContactOp { Target: { } target } => target.Relation.ToString(),
            _ => NotApplicable,
        };

    /// <summary>Save フックの規則の末尾の手のスロットを保存する手か</summary>
    private static bool HoldsHookSlot(ParityOp op) =>
        op switch
        {
            DeviatingOp deviating => HoldsHookSlot(deviating.Inner),
            SaveOp save => save.Slot == BackendParityGenerator.HookSlot,
            SaveManyCustomersOp many => many.SlotNames.Contains(BackendParityGenerator.HookSlot),
            _ => false,
        };

    /// <summary>原理的に起こり得ない組み合わせのときだけ偽（判断に要る因子が割り当てに無ければ真）</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        assignment.TryGetValue(Mode, out var mode);
        assignment.TryGetValue(OpKind, out var kind);
        assignment.TryGetValue(Concurrency, out var concurrency);
        assignment.TryGetValue(Deviation, out var deviation);
        assignment.TryGetValue(ContactRelation, out var relation);
        assignment.TryGetValue(HookRule, out var hook);
        assignment.TryGetValue(GraphShape, out var shape);

        // 手の差の印は、その差を持つ手の種類にだけ付く（生成器が末尾に置く手と同じ対応）
        if (deviation is not null && deviation != NoDeviation && kind is not null)
        {
            string[] kinds = deviation switch
            {
                nameof(ParityDeviation.ParentDeleteWithChildren) => ["Delete", "SaveManyCustomers"],
                nameof(ParityDeviation.OrphanInsert) => ["InsertOrder", "InsertLine"],
                nameof(ParityDeviation.ReferencedKeyUpdate)
                or nameof(ParityDeviation.AlternateKeyUpdate) => ["SaveCustomer", "UpdateCustomer"],
                nameof(ParityDeviation.DependentHeldParentDelete) => ["SaveManyCustomers"],
                nameof(ParityDeviation.NullIntoNotNull) => ["InsertOrder", "WriteBlob"],
                _ => CustomerSaveKinds,
            };

            if (!kinds.Contains(kind))
            {
                return false;
            }
        }

        // 手の差の印と並行性の扱い：削除・挿入・Stream の書き込み・複数形の顧客の保存は引数を持たず、代替キーの更新は UpdateAsync か単数の
        // グラフ保存（引数を持つ）
        if (deviation is not null && concurrency is not null)
        {
            if (
                deviation
                    is nameof(ParityDeviation.ParentDeleteWithChildren)
                        or nameof(ParityDeviation.OrphanInsert)
                        or nameof(ParityDeviation.DependentHeldParentDelete)
                        or nameof(ParityDeviation.NullIntoNotNull)
                && concurrency != NotApplicable
            )
            {
                return false;
            }

            if (
                deviation
                    is nameof(ParityDeviation.ReferencedKeyUpdate)
                        or nameof(ParityDeviation.AlternateKeyUpdate)
                && concurrency == NotApplicable
            )
            {
                return false;
            }
        }

        // 連絡先の関係を持つ手は、保存でも手の差の印でもない（並行性の扱い・規則・印を持たない）
        if (relation is not null && relation != NotApplicable)
        {
            if (
                (concurrency is not null && concurrency != NotApplicable)
                || (hook is not null && hook != NoneLevel)
                || (deviation is not null && deviation != NoDeviation)
            )
            {
                return false;
            }
        }

        // 連絡先の関係は連絡先の手だけが持ち、必須の owner は外さない
        if (kind is not null && relation is not null)
        {
            if (ContactRelationKinds.Contains(kind) != (relation != NotApplicable))
            {
                return false;
            }
        }

        if (kind == "ClearContactKey" && relation == nameof(ParityContactRelation.Owner))
        {
            return false;
        }

        // Save フックの規則は顧客のグラフ保存にだけ当たり、規則とその手の差の印は対で決まる（書き換えてから飛ばす＝
        // HookEditsSkippedRow か、全件必須の保存なら HookEditsRefusedSave・書き換えて続ける削除＝HookEditsDeletedRow・ほかの規則は印なし）
        if (
            hook is not null
            && hook != NoneLevel
            && kind is not null
            && !CustomerSaveKinds.Contains(kind)
        )
        {
            return false;
        }

        if (hook is not null && deviation is not null)
        {
            var hookDeviation =
                deviation
                is nameof(ParityDeviation.HookEditsSkippedRow)
                    or nameof(ParityDeviation.HookEditsRefusedSave)
                    or nameof(ParityDeviation.HookEditsDeletedRow);

            if (hook == NoneLevel ? hookDeviation : (deviation != NoDeviation && !hookDeviation))
            {
                return false;
            }

            if (
                (hook == nameof(ParityHookBehavior.EditThenSkip))
                    != (
                        deviation == nameof(ParityDeviation.HookEditsSkippedRow)
                        || deviation == nameof(ParityDeviation.HookEditsRefusedSave)
                    )
                || (
                    deviation == nameof(ParityDeviation.HookEditsDeletedRow)
                    && hook != nameof(ParityHookBehavior.EditThenContinue)
                )
            )
            {
                return false;
            }
        }

        // グラフの形は列の途中のグラフ保存にだけ書く（顧客の形は顧客の保存・社員の形は社員の保存）。末尾の手の保存（手の差の印・
        // Save フックの規則）と保存でない手は形を持たず、社員の保存は単数形（並行性の扱いを渡す）
        if (shape is not null && shape != NoneLevel)
        {
            var employeeShape = !CustomerShapes.Contains(shape);

            if (
                (
                    kind is not null
                    && (employeeShape ? kind != "SaveEmployee" : !CustomerSaveKinds.Contains(kind))
                )
                || (deviation is not null && deviation != NoDeviation)
                || (hook is not null && hook != NoneLevel)
                || (relation is not null && relation != NotApplicable)
                || (employeeShape && concurrency == NotApplicable)
            )
            {
                return false;
            }
        }

        // Common はリモート面にある操作だけの範囲として定義した（4 つの実装先すべてで流す）ので、リモート面に無い操作は含まない
        if (
            mode == nameof(ParityGeneratorMode.Common)
            && kind is not null
            && NonRemoteKinds.Contains(kind)
        )
        {
            return false;
        }

        if (kind is not null && concurrency is not null)
        {
            // グラフ保存と UpdateAsync は並行性の扱いを必ず渡す（省略しても既定の Optimistic）
            if (ModeTakingKinds.Contains(kind) && concurrency == NotApplicable)
            {
                return false;
            }

            // ほかの操作は並行性の扱いの引数を持たない
            if (!ModeTakingKinds.Contains(kind) && concurrency != NotApplicable)
            {
                return false;
            }
        }

        return true;
    }
}
