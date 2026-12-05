using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// <see cref="EditModelScenarioTests"/> の表と行
/// </summary>
/// <remarks>
/// 表は式形式のプロパティで、引くたびに作る。em-format の期待（<c>ToString()</c> など）はカルチャで変わるので、
/// 行を作る時点でなく照合の時点（行のカルチャの中）でラムダから作る。
/// </remarks>
internal static class EditModelScenarioRows
{
    /// <summary>em-format：書式ヘルパーの表示文字列（型の場合×カルチャ）</summary>
    internal static ScenarioTable<EditModelFormatCase> Formats =>
        new(EngineIds.GeneratedRuntime, FormatRows());

    /// <summary>em-blank：名前欄の空白のみ・null の入力</summary>
    internal static ScenarioTable<EditModelBlankNameCase> Blanks =>
        new(EngineIds.GeneratedRuntime, BlankRows());

    /// <summary>em-range：RemoveRange の範囲外指定</summary>
    internal static ScenarioTable<EditModelRemoveRangeCase> Ranges =>
        new(EngineIds.GeneratedRuntime, RangeRows());

    /// <summary>em-removed：Remove→（Clear）→Add した要素の保存グラフ</summary>
    internal static ScenarioTable<EditModelRemoveAddCase> Removeds =>
        new(EngineIds.GeneratedRuntime, RemovedRows());

    /// <summary>em-mapper-null：NULL の列のロードと往復</summary>
    internal static ScenarioTable<EditModelMapperNullCase> MapperNulls =>
        new(EngineIds.GeneratedRuntime, MapperNullRows());

    /// <summary>em-mapper-removed：削除済み要素の includeRemoved の両分岐</summary>
    internal static ScenarioTable<EditModelMapperRemovedCase> MapperRemoveds =>
        new(EngineIds.GeneratedRuntime, MapperRemovedRows());

    /// <summary>em-sibling：削除マークした行の除外</summary>
    internal static ScenarioTable<EditModelRemovedSkipCase> Siblings =>
        new(EngineIds.GeneratedRuntime, SiblingRows());

    /// <summary>em-sibling-comparer：値オブジェクトの列の比較子の差し替え（EditModel の上書き）</summary>
    internal static ScenarioTable<EditModelProfileComparerCase> SiblingComparers =>
        new(EngineIds.GeneratedRuntime, SiblingComparerRows());

    /// <summary>em-input-slot：入力のエラーの枠（変換・必須・フック）の付け外しと報告</summary>
    internal static ScenarioTable<EditModelInputSlotCase> InputSlots =>
        new(EngineIds.GeneratedRuntime, InputSlotRows());

    /// <summary>em-input-slot-arm：セッターの値オブジェクトの腕ごとの変換の枠</summary>
    internal static ScenarioTable<EditModelInputSlotArmCase> InputSlotArms =>
        new(EngineIds.GeneratedRuntime, InputSlotArmRows());

    /// <summary>em-format で回すカルチャ（既定書式の癖が割れるもの・空文字＝インバリアント）と Id に付ける名前</summary>
    private static readonly (string Name, string IdSuffix)[] Cultures =
    [
        (string.Empty, "invariant"),
        ("ja-JP", "ja-jp"),
        ("en-US", "en-us"),
        ("de-DE", "de-de"),
        ("fr-FR", "fr-fr"),
    ];

    // ===== em-format =====

    /// <summary>
    /// 型の場合ごとに、5 つのカルチャの行を作る
    /// </summary>
    /// <remarks>
    /// 守る性質は 2 つ。(1) 秒未満がゼロの値の表示文字列は従来と 1 文字も変わらない（＝その型自身の
    /// <c>ToString()</c> と一致する）。(2) 秒未満を持つ値の表示文字列は、バインド setter と同じパース
    /// （現在カルチャ・<c>TryParse(text, null, out _)</c>）で tick まで完全に往復する。
    /// 小数部の区切りは不変カルチャの '.' 固定なので、de-DE のように小数点がカンマのカルチャでもパーサーが受けることを確かめる。
    /// </remarks>
    private static IEnumerable<ScenarioRow<EditModelFormatCase>> FormatRows()
    {
        var cases = new (string Id, string Description, Func<string, EditModelFormatCase> Make)[]
        {
            // ===== (1) 秒未満ゼロ: 表示は従来（その型の ToString()）と完全一致 =====
            (
                "format-whole-second-datetime",
                "秒未満がゼロなら表示文字列は ToString() と 1 文字も変わらない（DateTime）",
                culture =>
                    Text(
                        culture,
                        () => EditModelInputFormat.Format(EditModelInputFormatTests.WholeSecond()),
                        () => EditModelInputFormatTests.WholeSecond().ToString()
                    )
            ),
            (
                "format-whole-second-datetimeoffset",
                "秒未満がゼロなら表示文字列は ToString() と 1 文字も変わらない（DateTimeOffset）",
                culture =>
                    Text(
                        culture,
                        () => EditModelInputFormat.Format(WholeSecondOffset()),
                        () => WholeSecondOffset().ToString()
                    )
            ),
            (
                "format-whole-second-timespan",
                "秒未満がゼロなら表示文字列は ToString() と 1 文字も変わらない（TimeSpan）",
                culture =>
                    Text(
                        culture,
                        () => EditModelInputFormat.Format(new TimeSpan(0, 14, 30, 15)),
                        () => new TimeSpan(0, 14, 30, 15).ToString()
                    )
            ),
            (
                "format-whole-second-timeonly",
                // TimeOnly の ToString() は秒を出さない短い形式なので、秒の無い値でだけ同じ表示になる
                "秒未満がゼロなら表示文字列は ToString() と 1 文字も変わらない（TimeOnly）",
                culture =>
                    Text(
                        culture,
                        () => EditModelInputFormat.Format(new TimeOnly(14, 30)),
                        () => new TimeOnly(14, 30).ToString()
                    )
            ),
            // ===== null は空文字 =====
            (
                "format-null-empty-datetime",
                "null は空文字（DateTime）",
                culture =>
                    Text(culture, () => EditModelInputFormat.Format((DateTime?)null), () => "")
            ),
            (
                "format-null-empty-datetimeoffset",
                "null は空文字（DateTimeOffset）",
                culture =>
                    Text(
                        culture,
                        () => EditModelInputFormat.Format((DateTimeOffset?)null),
                        () => ""
                    )
            ),
            (
                "format-null-empty-timespan",
                "null は空文字（TimeSpan）",
                culture =>
                    Text(culture, () => EditModelInputFormat.Format((TimeSpan?)null), () => "")
            ),
            (
                "format-null-empty-timeonly",
                "null は空文字（TimeOnly）",
                culture =>
                    Text(culture, () => EditModelInputFormat.Format((TimeOnly?)null), () => "")
            ),
            // ===== (2) 秒未満あり: バインド setter と同じパースで tick まで往復 =====
            (
                "format-roundtrip-datetime",
                "秒未満を持つ DateTime は表示→パースで tick 一致（往復）",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(EditModelInputFormatTests.WithFraction()),
                        null,
                        ".1234567",
                        null,
                        ParseDateTimeTicks,
                        () => Ticks(EditModelInputFormatTests.WithFraction().Ticks)
                    )
            ),
            (
                "format-roundtrip-datetimeoffset",
                "秒未満を持つ DateTimeOffset は表示→パースで tick とオフセットごと往復",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(FractionOffset()),
                        null,
                        ".1234567",
                        null,
                        text =>
                            DateTimeOffset.TryParse(text, null, out var parsed)
                                ? PointAndOffset(parsed)
                                : null,
                        () => PointAndOffset(FractionOffset())
                    )
            ),
            (
                "format-roundtrip-timespan",
                "秒未満を持つ TimeSpan は表示→パースで tick 一致（既定書式が端数を含む）",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(FractionSpan()),
                        null,
                        ".1234567",
                        null,
                        text =>
                            TimeSpan.TryParse(text, null, out var parsed)
                                ? Ticks(parsed.Ticks)
                                : null,
                        () => Ticks(FractionSpan().Ticks)
                    )
            ),
            (
                "format-roundtrip-timeonly",
                "秒未満を持つ TimeOnly は表示→パースで tick 一致（秒まで出る書式へ切り替わる）",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(FractionTime()),
                        null,
                        ".1234567",
                        null,
                        ParseTimeOnlyTicks,
                        () => Ticks(FractionTime().Ticks)
                    )
            ),
            (
                "format-roundtrip-timeonly-seconds",
                "秒を持つ TimeOnly は秒まで出し、表示→パースで往復する（分へ切り詰めない）",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(new TimeOnly(14, 30, 15)),
                        () => new TimeOnly(14, 30, 15).ToLongTimeString(),
                        null,
                        null,
                        ParseTimeOnlyTicks,
                        () => Ticks(new TimeOnly(14, 30, 15).Ticks)
                    )
            ),
            // ===== 端数の綴り方（末尾ゼロなし・'.' 固定） =====
            (
                "format-fraction-spelling-datetime",
                // 100 ミリ秒ちょうど（末尾ゼロを落とせば ".1"）
                "端数は末尾ゼロを落とし、カルチャの小数点に依らず '.' で綴る",
                culture =>
                    new(
                        culture,
                        () => EditModelInputFormat.Format(HundredMilliseconds()),
                        null,
                        ".1",
                        ".1000000",
                        ParseDateTimeTicks,
                        () => Ticks(HundredMilliseconds().Ticks)
                    )
            ),
        };

        foreach (var (id, description, make) in cases)
        {
            foreach (var (culture, suffix) in Cultures)
            {
                var label = culture.Length == 0 ? "インバリアント" : culture;

                yield return new(
                    $"{id}-{suffix}",
                    null,
                    $"{description}（{label}）",
                    make(culture)
                );
            }
        }
    }

    /// <summary>表示文字列の完全一致だけを見る行</summary>
    private static EditModelFormatCase Text(
        string culture,
        Func<string> format,
        Func<string> expected
    ) => new(culture, format, expected, null, null, null, null);

    private static DateTimeOffset WholeSecondOffset() =>
        new(EditModelInputFormatTests.WholeSecond(), TimeSpan.FromHours(9));

    private static DateTimeOffset FractionOffset() =>
        new(EditModelInputFormatTests.WithFraction(), TimeSpan.FromHours(9));

    private static TimeSpan FractionSpan() =>
        new TimeSpan(0, 14, 30, 15).Add(TimeSpan.FromTicks(1_234_567));

    private static TimeOnly FractionTime() =>
        new TimeOnly(14, 30, 15).Add(TimeSpan.FromTicks(1_234_567));

    private static DateTime HundredMilliseconds() =>
        EditModelInputFormatTests.WholeSecond().AddTicks(TimeSpan.TicksPerMillisecond * 100);

    /// <summary>tick を比べる形（インバリアントの整数）にする</summary>
    private static string Ticks(long ticks) => ticks.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// DateTimeOffset の「同じ時点」と「同じオフセット」を比べる形にする
    /// （元の表明は時点の等値とオフセットの等値の 2 つ）
    /// </summary>
    private static string PointAndOffset(DateTimeOffset value) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"utc-ticks={value.UtcTicks} offset-ticks={value.Offset.Ticks}"
        );

    private static string? ParseDateTimeTicks(string text) =>
        DateTime.TryParse(text, null, out var parsed) ? Ticks(parsed.Ticks) : null;

    private static string? ParseTimeOnlyTicks(string text) =>
        TimeOnly.TryParse(text, null, out var parsed) ? Ticks(parsed.Ticks) : null;

    // ===== em-blank =====

    private static IEnumerable<ScenarioRow<EditModelBlankNameCase>> BlankRows() =>
        [
            new(
                "blank-whitespace-only-clears-name",
                null,
                "空白のみ入力: nullable 文字列列（VO）は確定値 null になる",
                new("\u0020\u0020\u0020\t\u0020\u3000\u0020\u0020", "", true)
            ),
            new(
                "blank-null-input-clears-name",
                null,
                "null 入力は落ちず未入力扱いになる（ComboBox 等が null を書き込むケースとの互換）",
                new(null, null, false)
            ),
        ];

    // ===== em-range =====

    private static IEnumerable<ScenarioRow<EditModelRemoveRangeCase>> RangeRows() =>
        [
            // 元のテストは指定範囲の削除（b,c）の後のコレクション（a,d）で範囲外を指定した
            new(
                "range-negative-index-rejected",
                null,
                "RemoveRange: 指定範囲を削除し、範囲外指定は ArgumentOutOfRangeException（index が負）",
                new(AfterValidRemoveRange, -1, 1, null, null, false)
            ),
            new(
                "range-count-beyond-end-rejected",
                null,
                "RemoveRange: 指定範囲を削除し、範囲外指定は ArgumentOutOfRangeException（count が末尾を越える）",
                new(AfterValidRemoveRange, 0, 99, null, null, false)
            ),
            // index + count が負へ桁あふれする指定は、素の足し算の比較では範囲内に見えて途中まで消してしまう
            new(
                "range-index-plus-count-overflow-rejected",
                null,
                "RemoveRange: index + count が int を超える指定も、1 件も消さずに範囲外として断る",
                new(
                    () =>
                        new EditModelCollection<OrderEditModel>
                        {
                            new OrderEditModel(),
                            new OrderEditModel(),
                            new OrderEditModel(),
                        },
                    1,
                    int.MaxValue,
                    "count",
                    3,
                    true
                )
            ),
        ];

    /// <summary>4 件のうち 2 件目から 2 件を削除した後のコレクション（元のテストの範囲外指定の前の状態）</summary>
    private static EditModelCollection<OrderEditModel> AfterValidRemoveRange()
    {
        var col = new EditModelCollection<OrderEditModel>
        {
            new OrderEditModel(),
            new OrderEditModel(),
            new OrderEditModel(),
            new OrderEditModel(),
        };

        col.RemoveRange(1, 2);

        return col;
    }

    // ===== em-removed =====

    private static IEnumerable<ScenarioRow<EditModelRemoveAddCase>> RemovedRows() =>
        [
            new(
                "removed-remove-clear-add-not-in-removed",
                null,
                "Remove→Clear→Add: 戻した要素は保存対象（includeRemoved）の削除分に現れない",
                new(true, 1)
            ),
            new(
                "removed-remove-add-not-in-removed",
                null,
                "Remove→Add: 戻した要素は保存対象（includeRemoved）の削除分に現れない",
                new(false, 2)
            ),
        ];

    // ===== em-mapper-null =====

    private static IEnumerable<ScenarioRow<EditModelMapperNullCase>> MapperNullRows() =>
        [
            new(
                "mapper-null-date-column-round-trips",
                null,
                "ロード: NULL の date 列は null のまま往復し、表示文字列は空になる",
                new(em => em.DeliveryDate, em => em.BindingDeliveryDate, e => e.DeliveryDate)
            ),
            new(
                "mapper-null-datetime-column-round-trips",
                null,
                "ロード: NULL の DateTime 列は null のまま往復し、表示文字列は空になる",
                new(em => em.OrderedAt, em => em.BindingOrderedAt, e => e.OrderedAt)
            ),
        ];

    // ===== em-mapper-removed =====

    private static IEnumerable<ScenarioRow<EditModelMapperRemovedCase>> MapperRemovedRows() =>
        [
            new(
                "mapper-removed-child-collection-both-branches",
                null,
                "CreateEntity(em, includeRemoved): 子コレクションの削除済み要素を分岐で除外／包含する",
                new(() =>
                {
                    var mapper = new CustomerMapper();
                    var em = mapper.CreateEditModel(MapperRoundTripTests.BuildFullCustomer()); // Orders×2
                    em.Orders.RemoveAt(1); // 既存要素を削除追跡

                    return includeRemoved =>
                        mapper
                            .CreateEntity(em, includeRemoved)
                            .Orders.Select(o => o.RowState)
                            .ToList();
                })
            ),
            new(
                "mapper-removed-create-entities-both-branches",
                null,
                "CreateEntities: 削除済みを includeRemoved で除外／包含する",
                new(() =>
                {
                    var orders = new EditModelCollection<OrderEditModel>
                    {
                        new OrderMapper().CreateEditModel(MapperRoundTripTests.BuildOrder(1)),
                        new OrderMapper().CreateEditModel(MapperRoundTripTests.BuildOrder(2)),
                    };
                    orders.RemoveAt(1); // 既存要素を削除追跡

                    var om = new OrderMapper();

                    return includeRemoved =>
                        om.CreateEntities(orders, includeRemoved).Select(o => o.RowState).ToList();
                })
            ),
        ];

    // ===== em-sibling =====

    private static IEnumerable<ScenarioRow<EditModelRemovedSkipCase>> SiblingRows() =>
        [
            // 重複側: 同じ customer_id を持つ 2 行のうち片方を削除マークすると重複ではなくなる
            new(
                "sibling-removed-duplicate-excluded",
                null,
                "削除行は重複検証でも変換エラーでも同じく除外される（非対称の解消・重複）",
                new([(1, 7, "bio-a"), (2, 7, "bio-b")], null)
            ),
            // 入力エラー側: 同じコレクション形で、削除マークした行の変換エラーも検証を止めない
            new(
                "sibling-removed-parse-error-excluded",
                null,
                "削除行は重複検証でも変換エラーでも同じく除外される（非対称の解消・変換エラー）",
                new([(1, 7, "bio-a"), (2, 8, "bio-b")], "not-a-number")
            ),
        ];

    // ===== em-sibling-comparer =====

    /// <summary>大文字小文字を無視して文字列を比べる比較子（既製の ForStrings。値オブジェクトは中身の文字列で比べる）</summary>
    private static readonly IEqualityComparer<object?> IgnoreCase =
        EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase);

    // customer_profiles の制約は UQ_customer_profiles_customer_id（CustomerIdValue）と
    // UQ_customer_profiles_customer_id_bio（CustomerIdValue＋BioValue）。Bio の欄に重複が付くのは複合制約だけなので、
    // Bio のエラーの件数で複合制約の判定を見る（同じ customer_id は単一列の制約で毎回重複になる）
    private static IEnumerable<ScenarioRow<EditModelProfileComparerCase>> SiblingComparerRows() =>
        [
            new(
                "sibling-comparer-value-object-default-case-only-difference",
                null,
                "比較子を差し替えなければ、文字列の値オブジェクトの大文字小文字だけが違う値は複合制約の重複にならない",
                new([(1, 7, "Bio"), (2, 7, "bio")], null, [0, 0])
            ),
            // ForStrings は値オブジェクトを中身の文字列へ開いて比べ、文字列でない値オブジェクト（CustomerIdValue）は
            // 構造の等価のまま比べる
            new(
                "sibling-comparer-value-object-for-strings-unwraps",
                null,
                "ForStrings（大文字小文字を無視）は文字列の値オブジェクトを中身で比べ、複合制約の重複が両行の Bio に付く",
                new([(1, 7, "Bio"), (2, 7, "bio")], static (_, _) => IgnoreCase, [1, 1])
            ),
            new(
                "sibling-comparer-value-object-per-member",
                null,
                "上書きが複合制約の Bio の列にだけ返した比較子で、大文字小文字だけが違う Bio が重複になる",
                new(
                    [(1, 7, "Bio"), (2, 7, "bio")],
                    static (constraint, memberIndex) =>
                        constraint.ConstraintName == "UQ_customer_profiles_customer_id_bio"
                        && memberIndex == 1
                            ? IgnoreCase
                            : null,
                    [1, 1]
                )
            ),
            new(
                "sibling-comparer-value-object-composite-other-member-differs",
                null,
                "比較子の下で Bio が一致しても、customer_id が違えば複合制約の重複にならない",
                new([(1, 7, "Bio"), (2, 8, "bio")], static (_, _) => IgnoreCase, [0, 0])
            ),
        ];

    // ===== em-input-slot =====

    /// <summary>フックの枠に付ける文言</summary>
    private const string Hook = EditModelInputSlotArms.HookMessage;

    /// <summary>フックの枠に付ける別の文言</summary>
    private const string OtherHook = "hook-error-2";

    private const string CustomerIdField = nameof(CustomerEditModel.BindingCustomerId);
    private const string NameField = nameof(CustomerEditModel.BindingName);
    private const string BalanceField = nameof(CustomerEditModel.BindingBalance);
    private const string IsActiveField = nameof(CustomerEditModel.BindingIsActive);

    /// <summary>読み込んだ顧客（全列に値あり・注文なし）</summary>
    private static CustomerEditModel LoadedCustomer() =>
        EditModelLifecycleTests.LoadedCustomer(orderCount: 0);

    /// <summary>新しい行の顧客（どの列も未入力）</summary>
    private static CustomerEditModel NewCustomer() => new CustomerMapper().CreateEditModel();

    /// <summary>テスト用の OnValidate が当てる規則を差し替える手</summary>
    private static Action<CustomerEditModel> Hooks(params ValidationHookRule[] rules) =>
        model => model.ValidationHookRules = rules;

    /// <summary>Validate を呼んで戻り値を控える手</summary>
    private static void Validate(CustomerEditModel model) => model.LastValidate = model.Validate();

    /// <summary>規則を差し替えてから Validate を呼ぶ 1 つの手（ErrorsChanged を 1 つの手の中で数えるため）</summary>
    private static Action<CustomerEditModel> HooksThenValidate(params ValidationHookRule[] rules) =>
        model =>
        {
            model.ValidationHookRules = rules;
            Validate(model);
        };

    /// <summary>プロパティの GetErrors</summary>
    private static List<string> ErrorsOf(CustomerEditModel model, string binding) =>
        ((IEnumerable)model.GetErrors(binding)).Cast<string>().ToList();

    /// <summary>そのままの文言</summary>
    private static ExpectedInputError Text(string message) => new(() => message);

    /// <summary>読み込んだ顧客へその入力だけを入れたときの変換エラーの文言</summary>
    private static ExpectedInputError Conversion(Action<CustomerEditModel> type, string binding) =>
        new(() =>
        {
            var model = LoadedCustomer();
            type(model);
            return ErrorsOf(model, binding).Single();
        });

    /// <summary>新しい行の顧客を Validate したときの必須エラーの文言</summary>
    private static ExpectedInputError Required(string binding) =>
        new(() =>
        {
            var model = NewCustomer();
            model.Validate();
            return ErrorsOf(model, binding).Single();
        });

    /// <summary>6 回目の効果測定の 6NEB4（RevertInput が列でない名前のフックの枠を残した）で足した行の札（台帳の項目 m6-neb4）</summary>
    private static readonly RowTag Neb4 = RowTag.Ledger("m6-neb4");

    /// <summary>OnValidate が列でない名前（複数の列にまたがる名前）に置くエラーの名前</summary>
    private const string CrossColumnField = NameField + "," + BalanceField;

    /// <summary>OnValidate が列でない 2 つの名前（空の名前と複数の列にまたがる名前）にフックの枠を付ける規則</summary>
    private static Action<CustomerEditModel> NonColumnHooks() =>
        Hooks(
            ValidationHookRule.Set(string.Empty, Hook),
            ValidationHookRule.Set(CrossColumnField, Hook)
        );

    /// <summary>列でない名前のエラーの期待（空の名前の GetErrors は全部の名前のエラーを返すので、全部が空であることも見る）</summary>
    private static readonly IReadOnlyList<(
        string Binding,
        IReadOnlyList<ExpectedInputError> Messages
    )> NoNonColumnErrors = [(string.Empty, []), (CrossColumnField, [])];

    /// <summary>今の確定値から作った Entity を同じ EditModel へ読み込む手（読み込みは入力文字列を確定値から作り直す）</summary>
    private static void LoadAgain(CustomerEditModel model)
    {
        var mapper = new CustomerMapper();
        mapper.ApplyToEditModel(mapper.CreateEntity(model, includeRemoved: false), model);
    }

    private static void BadBalance(CustomerEditModel model) => model.BindingBalance = "abc";

    private static void BadCustomerId(CustomerEditModel model) => model.BindingCustomerId = "x";

    private static IEnumerable<ScenarioRow<EditModelInputSlotCase>> InputSlotRows() =>
        [
            new(
                "hook-set-null-keeps-conversion-error",
                null,
                "変換できない入力の列で OnValidate が null の文言で外しても変換エラーが残り、Validate は false",
                new(
                    LoadedCustomer,
                    [BadBalance, Hooks(ValidationHookRule.Set(BalanceField, null)), Validate],
                    false,
                    [(BalanceField, [Conversion(BadBalance, BalanceField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "hook-remove-keeps-required-error",
                null,
                "NOT NULL の列を空にし、同じ Validate で OnValidate が外す口を呼んでも必須エラーが残る",
                new(
                    LoadedCustomer,
                    [
                        model => model.BindingName = string.Empty,
                        Hooks(ValidationHookRule.Remove(NameField)),
                        Validate,
                    ],
                    false,
                    [(NameField, [Required(NameField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "hook-set-null-keeps-required-error",
                null,
                "NOT NULL の列を空にし、同じ Validate で OnValidate が null の文言で外しても必須エラーが残る",
                new(
                    LoadedCustomer,
                    [
                        model => model.BindingName = string.Empty,
                        Hooks(ValidationHookRule.Set(NameField, null)),
                        Validate,
                    ],
                    false,
                    [(NameField, [Required(NameField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "hook-error-withdrawn-by-remove",
                null,
                "OnValidate が付けたエラーは、条件が解けて外す口を呼べば消える",
                new(
                    LoadedCustomer,
                    [
                        Hooks(ValidationHookRule.Set(BalanceField, Hook)),
                        Validate,
                        Hooks(ValidationHookRule.Remove(BalanceField)),
                        Validate,
                    ],
                    true,
                    [(BalanceField, [])],
                    false,
                    null,
                    null
                )
            ),
            new(
                "hook-error-withdrawn-by-set-null",
                null,
                "OnValidate が付けたエラーは、条件が解けて null の文言を渡せば消える",
                new(
                    LoadedCustomer,
                    [
                        Hooks(ValidationHookRule.Set(BalanceField, Hook)),
                        Validate,
                        Hooks(ValidationHookRule.Set(BalanceField, null)),
                        Validate,
                    ],
                    true,
                    [(BalanceField, [])],
                    false,
                    null,
                    null
                )
            ),
            new(
                "hook-error-on-required-column-survives-required-check",
                null,
                "値の入った NOT NULL の列に OnValidate が付けたエラーは、フックが触らなくなった後の必須のチェックに消されない",
                new(
                    LoadedCustomer,
                    [Hooks(ValidationHookRule.Set(NameField, Hook)), Validate, Hooks(), Validate],
                    false,
                    [(NameField, [Text(Hook)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "hook-and-required-both-reported",
                null,
                "空の NOT NULL の列に OnValidate も付けると、必須 → フックの順に両方を返す",
                new(
                    LoadedCustomer,
                    [
                        model => model.BindingName = string.Empty,
                        Hooks(ValidationHookRule.Set(NameField, Hook)),
                        Validate,
                    ],
                    false,
                    [(NameField, [Required(NameField), Text(Hook)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "required-check-keeps-hook-error",
                null,
                "フックが付けたエラーのある空の NOT NULL の列は、フックが触らなくなった後の Validate でも、必須 → フックの順に両方を返す",
                new(
                    LoadedCustomer,
                    [
                        model => model.BindingName = string.Empty,
                        Hooks(ValidationHookRule.Set(NameField, Hook)),
                        Validate,
                        Hooks(),
                        Validate,
                    ],
                    false,
                    [(NameField, [Required(NameField), Text(Hook)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "hook-set-keeps-conversion-message",
                null,
                "変換できない入力の列に OnValidate が付けても変換エラーの文言は残り、変換 → フックの順に両方を返す",
                new(
                    LoadedCustomer,
                    [BadBalance, Hooks(ValidationHookRule.Set(BalanceField, Hook)), Validate],
                    false,
                    [(BalanceField, [Conversion(BadBalance, BalanceField), Text(Hook)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "conversion-masks-required",
                null,
                "新しい行の NOT NULL の列に変換できない入力があると、確定値は null でも必須エラーを出さず変換エラーだけを返す",
                new(
                    NewCustomer,
                    [BadCustomerId, Validate],
                    false,
                    [(CustomerIdField, [Conversion(BadCustomerId, CustomerIdField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "required-shown-after-conversion-withdrawn",
                null,
                "変換できない入力を空欄へ直すと、次の Validate で必須エラーを返す",
                new(
                    NewCustomer,
                    [
                        BadCustomerId,
                        Validate,
                        model => model.BindingCustomerId = string.Empty,
                        Validate,
                    ],
                    false,
                    [(CustomerIdField, [Required(CustomerIdField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "converted-value-clears-required-before-validate",
                null,
                "必須のエラーが付いた列に確定できる値を入れると、次の Validate を待たずに必須のエラーが消える",
                new(
                    NewCustomer,
                    [Validate, model => model.BindingCustomerId = "7"],
                    false,
                    [(CustomerIdField, [])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "converted-value-clears-required-keeps-hook",
                null,
                "必須とフックのエラーが付いた列に確定できる値を入れると、必須だけが消えてフックのエラーは次の Validate まで残る",
                new(
                    LoadedCustomer,
                    [
                        model => model.BindingName = string.Empty,
                        Hooks(ValidationHookRule.Set(NameField, Hook)),
                        Validate,
                        model => model.BindingName = "Bob",
                    ],
                    false,
                    [(NameField, [Text(Hook)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "blank-input-does-not-register-required",
                null,
                "NOT NULL の列へ空欄を入れても、Validate までは必須のエラーを付けない",
                new(
                    LoadedCustomer,
                    [model => model.BindingName = string.Empty],
                    null,
                    [(NameField, [])],
                    false,
                    null,
                    null
                )
            ),
            new(
                "required-slot-kept-through-conversion-error",
                null,
                "必須のエラーは変換エラーの間は報告されず、入力を空欄へ戻すと Validate を待たずにまた報告される",
                new(
                    NewCustomer,
                    [Validate, BadCustomerId, model => model.BindingCustomerId = string.Empty],
                    false,
                    [(CustomerIdField, [Required(CustomerIdField)])],
                    true,
                    null,
                    null
                )
            ),
            new(
                "revert-clears-every-input-slot",
                null,
                "RevertInput は変換・必須・フックの枠をすべて空にする",
                new(
                    LoadedCustomer,
                    [
                        BadBalance,
                        model => model.BindingName = string.Empty,
                        Hooks(
                            ValidationHookRule.Set(BalanceField, Hook),
                            ValidationHookRule.Set(NameField, Hook)
                        ),
                        Validate,
                        model => model.RevertInput(),
                    ],
                    false,
                    [(BalanceField, []), (NameField, [])],
                    false,
                    null,
                    null
                )
            ),
            new(
                "revert-clears-non-column-hook-slots",
                "6NEB4",
                "RevertInput は OnValidate が列でない名前（空の名前・複数の列にまたがる名前）に置いたフックの枠も空にし、HasErrors は偽",
                new(
                    LoadedCustomer,
                    [NonColumnHooks(), Validate, model => model.RevertInput()],
                    false,
                    NoNonColumnErrors,
                    false,
                    null,
                    null
                )
            )
            {
                Tag = Neb4,
            },
            new(
                "load-clears-non-column-hook-slots",
                "6NEB4",
                "読み込み（ApplyToEditModel）は OnValidate が列でない名前に置いたフックの枠も空にし、HasErrors は偽",
                new(
                    LoadedCustomer,
                    [NonColumnHooks(), Validate, LoadAgain],
                    false,
                    NoNonColumnErrors,
                    false,
                    null,
                    null
                )
            )
            {
                Tag = Neb4,
            },
            new(
                "cancel-edit-clears-non-column-hook-slots",
                "6NEB4",
                "行の編集の CancelEdit は、編集の間に OnValidate が列でない名前に置いたフックの枠も空にし、HasErrors は偽",
                new(
                    LoadedCustomer,
                    [
                        model => model.BeginEdit(),
                        NonColumnHooks(),
                        Validate,
                        model => model.CancelEdit(),
                    ],
                    false,
                    NoNonColumnErrors,
                    false,
                    null,
                    null
                )
            )
            {
                Tag = Neb4,
            },
            new(
                "same-hook-message-raises-no-errors-changed",
                null,
                "同じ文言をフックが付け直す Validate では ErrorsChanged を上げない",
                new(
                    LoadedCustomer,
                    [
                        Hooks(ValidationHookRule.Set(BalanceField, Hook)),
                        Validate,
                        HooksThenValidate(ValidationHookRule.Set(BalanceField, Hook)),
                    ],
                    false,
                    [(BalanceField, [Text(Hook)])],
                    true,
                    (BalanceField, 0),
                    null
                )
            ),
            new(
                "changed-hook-message-raises-errors-changed-once",
                null,
                "フックが文言を変える Validate では ErrorsChanged を 1 回上げる",
                new(
                    LoadedCustomer,
                    [
                        Hooks(ValidationHookRule.Set(BalanceField, Hook)),
                        Validate,
                        HooksThenValidate(ValidationHookRule.Set(BalanceField, OtherHook)),
                    ],
                    false,
                    [(BalanceField, [Text(OtherHook)])],
                    true,
                    (BalanceField, 1),
                    null
                )
            ),
            new(
                "collect-errors-reports-slots-in-order",
                null,
                "CollectErrors と GetErrors は 変換 → フック → 重複 の順にすべてを返す",
                new(
                    LoadedCustomer,
                    [
                        BadBalance,
                        Hooks(ValidationHookRule.Set(BalanceField, Hook)),
                        Validate,
                        model => model.SetDuplicateError(BalanceField, "duplicate"),
                    ],
                    false,
                    [
                        (
                            BalanceField,
                            [Conversion(BadBalance, BalanceField), Text(Hook), Text("duplicate")]
                        ),
                    ],
                    true,
                    null,
                    (
                        BalanceField,
                        [Conversion(BadBalance, BalanceField), Text(Hook), Text("duplicate")]
                    )
                )
            ),
        ];

    // ===== em-input-slot-arm =====

    /// <summary>読み込んだ顧客の 1 つのバインディングを操作する探針</summary>
    private static InputSlotArmProbe CustomerProbe(
        string binding,
        Action<CustomerEditModel, string> set
    )
    {
        var model = LoadedCustomer();

        return new(
            binding,
            text => set(model, text),
            rules => model.ValidationHookRules = rules,
            () => model.Validate(),
            () => ErrorsOf(model, binding),
            () => model.HasErrors,
            text =>
            {
                var fresh = LoadedCustomer();
                set(fresh, text);
                return ErrorsOf(fresh, binding);
            }
        );
    }

    private static IEnumerable<ScenarioRow<EditModelInputSlotArmCase>> InputSlotArmRows() =>
        [
            new(
                "arm-value-object-parsed-int-parse-failed",
                null,
                "値オブジェクト＋解析の腕（NOT NULL の int・解析の失敗）は変換の枠だけを付け外しする",
                new(
                    () =>
                        CustomerProbe(
                            CustomerIdField,
                            (model, text) => model.BindingCustomerId = text
                        ),
                    "x",
                    "7"
                )
            ),
            new(
                "arm-value-object-parsed-decimal-parse-failed",
                null,
                "値オブジェクト＋解析の腕（NULL 許容の decimal・解析の失敗）は変換の枠だけを付け外しする",
                new(
                    () => CustomerProbe(BalanceField, (model, text) => model.BindingBalance = text),
                    "abc",
                    "2.5"
                )
            ),
            new(
                "arm-value-object-parsed-decimal-rejected",
                null,
                "値オブジェクト＋解析の腕（decimal・値オブジェクトの検証の拒否）は変換の枠だけを付け外しする",
                new(
                    () => CustomerProbe(BalanceField, (model, text) => model.BindingBalance = text),
                    "1.234",
                    "2.5"
                )
            ),
            new(
                "arm-value-object-parsed-bool-parse-failed",
                null,
                "値オブジェクト＋解析の腕（NOT NULL の bool・解析の失敗）は変換の枠だけを付け外しする",
                new(
                    () =>
                        CustomerProbe(IsActiveField, (model, text) => model.BindingIsActive = text),
                    "maybe",
                    "false"
                )
            ),
            new(
                "arm-value-object-binary-parse-failed",
                null,
                "値オブジェクト＋バイナリの腕（NOT NULL・不正な Base64）は変換の枠だけを付け外しする（BinaryVoFixture の EditModel）",
                new(
                    QuickER.Tests.GeneratedBinaryVoFixture.VaultItemInputSlotProbes.Seal,
                    "@@not-base64@@",
                    "AwQ="
                )
            ),
            new(
                "arm-value-object-string-rejected",
                null,
                "値オブジェクトの腕（文字列・最大長の拒否）は変換の枠だけを付け外しする",
                new(
                    () => CustomerProbe(NameField, (model, text) => model.BindingName = text),
                    new string('a', 51),
                    "Bob"
                )
            ),
        ];
}
