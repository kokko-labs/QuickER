using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

// 生成フィクスチャ自身の namespace に置く＝RowState などが他フィクスチャの同名型と曖昧にならないようにする
namespace QuickER.Tests.GeneratedBinaryVoFixture;

/// <summary>
/// em-view-only：EditModel の画面専用の項目（<c>CollectViewOnlyColumns</c> で足す、表に列の無い入力）が、必須・入力の戻し・
/// 行の編集・重複のエラーの付け先に参加し、保存先の値・保存の読み戻し・Updated への昇格・Mapper の読み込みに参加しない
/// </summary>
/// <remarks>
/// 探針は <see cref="ViewProbeEditModel"/>（<c>BinaryVoFixture.g.cs</c> の独立の表 <c>view_probes</c>）の手書きの partial（下）で、
/// 必須の文字列 <see cref="ViewProbeEditModel.Confirmation"/> と解析する int の <see cref="ViewProbeEditModel.Quantity"/> を足す。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-view-only：画面専用の項目の参加と不参加</summary>
    internal static ScenarioTable<EditModelViewOnlyCase> ViewOnlys =>
        new(EngineIds.GeneratedRuntime, ViewOnlyRows());

    /// <summary>新機能の行の札（この表の行はどれも画面専用の項目を確かめる）</summary>
    private static readonly RowTag ViewOnlyTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の画面専用の項目（CollectViewOnlyColumns と EditModelColumn.IsViewOnly）を足した区切りの行"
    );

    /// <summary>解析できない入力（int にならない文字）</summary>
    private const string Unparsable = "abc";

    private static IEnumerable<ScenarioRow<EditModelViewOnlyCase>> ViewOnlyRows() =>
        [
            Row(
                "table-marks-view-only-after-columns",
                "列の表は生成の列の後ろに画面専用の項目を足した順で、フックが足した項目だけに IsViewOnly が付く（項目は印を書いていない）",
                () =>
                {
                    var columns = ViewProbeEditModel.ProbeColumns();

                    columns
                        .Select(column => (column.PropertyName, column.IsViewOnly))
                        .Should()
                        .Equal(
                            (nameof(ViewProbeEditModel.ProbeId), false),
                            (nameof(ViewProbeEditModel.Title), false),
                            (nameof(ViewProbeEditModel.Rate), false),
                            (nameof(ViewProbeEditModel.Stamp), false),
                            (nameof(ViewProbeEditModel.Confirmation), true),
                            (nameof(ViewProbeEditModel.Quantity), true)
                        );
                }
            ),
            Row(
                "required-registers-and-withdraws",
                "必須の画面専用の項目は空なら必須のエラーを付け、値が入ると次の Validate で外す（必須でない項目は空でもエラーにしない）",
                () =>
                {
                    var model = Load(1, "alpha");

                    model.Validate().Should().BeFalse();
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingConfirmation))
                        .Should()
                        .Equal(
                            EditModelMessages.Required(
                                nameof(ViewProbeEditModel.Confirmation),
                                ViewProbeEditModel.ConfirmationDisplayName
                            )
                        );
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity)).Should().BeEmpty();

                    model.BindingConfirmation = "yes";

                    model.Validate().Should().BeTrue();
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingConfirmation))
                        .Should()
                        .BeEmpty();
                }
            ),
            Row(
                "edit-does-not-promote",
                "読み込んだ行の画面専用の項目を入力しても確定値が変わるだけで、行は Unchanged のまま",
                () =>
                {
                    var model = Load(1, "alpha");

                    model.BindingConfirmation = "yes";
                    model.BindingQuantity = "5";

                    model.Confirmation.Should().Be("yes");
                    model.Quantity.Should().Be(5);
                    model.RowState.Should().Be(RowState.Unchanged);
                }
            ),
            Row(
                "revert-input-rebuilds",
                "利用者が呼ぶ RevertInput は画面専用の項目の入力も確定値から作り直し、変換のエラーを外す",
                () =>
                {
                    var model = Load(1, "alpha");
                    model.BindingQuantity = "5";
                    model.BindingQuantity = Unparsable;

                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity))
                        .Should()
                        .ContainSingle();

                    model.RevertInput();

                    model.BindingQuantity.Should().Be(FormatInt(5));
                    model.Quantity.Should().Be(5);
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity)).Should().BeEmpty();
                }
            ),
            Row(
                "cancel-edit-restores",
                "CancelEdit は画面専用の項目の確定値も BeginEdit の時点へ戻し、入力を作り直す",
                () =>
                {
                    var model = Load(1, "alpha");
                    model.BindingQuantity = "5";
                    model.BindingConfirmation = "before";

                    model.BeginEdit();
                    model.BindingQuantity = "7";
                    model.BindingConfirmation = "after";
                    model.CancelEdit();

                    model.Quantity.Should().Be(5);
                    model.BindingQuantity.Should().Be(FormatInt(5));
                    model.Confirmation.Should().Be("before");
                    model.BindingConfirmation.Should().Be("before");
                }
            ),
            Row(
                "mapper-load-keeps",
                "同じ EditModel へ別の行を読み込んでも、画面専用の項目の確定値・入力・変換のエラーは前のまま残る（列は読み込んだ値になる）",
                () =>
                {
                    var model = Load(1, "alpha");
                    model.BindingConfirmation = "yes";
                    model.BindingQuantity = Unparsable;
                    var error = ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity));

                    new ViewProbeMapper().ApplyToEditModel(Entity(2, "beta"), model);

                    model.Title!.Value.Should().Be("beta");
                    model.BindingTitle.Should().Be("beta");
                    model.Confirmation.Should().Be("yes");
                    model.BindingConfirmation.Should().Be("yes");
                    model.BindingQuantity.Should().Be(Unparsable);
                    error.Should().ContainSingle();
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity))
                        .Should()
                        .Equal(error);
                }
            ),
            Row(
                "accept-saved-keeps",
                "保存用の組み立ての後に画面専用の項目だけを入力して AcceptSaved すると、入力とエラーが残り、行は Unchanged になる（読み戻しが触らない）",
                () =>
                {
                    var (model, mapper) = (Load(1, "alpha"), new ViewProbeMapper());
                    model.BindingTitle = "gamma";
                    var entity = mapper.CreateEntity(model, includeRemoved: true);

                    model.BindingConfirmation = "late";
                    model.BindingQuantity = Unparsable;
                    var error = ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity));

                    entity.MarkUnchanged();
                    mapper.AcceptSaved(model, entity);

                    model.RowState.Should().Be(RowState.Unchanged);
                    model.Confirmation.Should().Be("late");
                    model.BindingQuantity.Should().Be(Unparsable);
                    error.Should().ContainSingle();
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity))
                        .Should()
                        .Equal(error);
                }
            ),
            Row(
                "accept-saved-with-column-edit-keeps",
                "組み立ての後に列も編集して AcceptSaved する（組み立ての後の編集を戻す経路）と、画面専用の項目の入力とエラーが残り、行は列の編集で Updated になる",
                () =>
                {
                    var (model, mapper) = (Load(1, "alpha"), new ViewProbeMapper());
                    model.BindingTitle = "gamma";
                    var entity = mapper.CreateEntity(model, includeRemoved: true);

                    model.BindingRate = "1.5";
                    model.BindingQuantity = Unparsable;
                    var error = ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity));

                    entity.MarkUnchanged();
                    mapper.AcceptSaved(model, entity);

                    model.RowState.Should().Be(RowState.Updated);
                    model.Rate!.Value.Should().Be(1.5m);
                    model.BindingQuantity.Should().Be(Unparsable);
                    error.Should().ContainSingle();
                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity))
                        .Should()
                        .Equal(error);
                }
            ),
            Row(
                "accept-saved-view-only-edit-does-not-promote",
                "組み立ての後に画面専用の項目の確定値だけを変えて AcceptSaved しても、受け入れは昇格させない",
                () =>
                {
                    var (model, mapper) = (Load(1, "alpha"), new ViewProbeMapper());
                    model.BindingQuantity = "5";
                    model.BindingTitle = "gamma";
                    var entity = mapper.CreateEntity(model, includeRemoved: true);

                    model.BindingQuantity = "6";

                    entity.MarkUnchanged();
                    mapper.AcceptSaved(model, entity);

                    model.RowState.Should().Be(RowState.Unchanged);
                    model.Quantity.Should().Be(6);
                    model.BindingQuantity.Should().Be(FormatInt(6));
                }
            ),
            Row(
                "stored-values-exclude",
                "読み込んだ行の保存先の値に画面専用の項目は入らない（列の値は入る）",
                () =>
                {
                    var model = Load(1, "alpha");
                    model.BindingQuantity = "5";
                    new ViewProbeMapper().ApplyToEditModel(Entity(1, "alpha"), model);

                    model
                        .ProbeStoredValue<int>(nameof(ViewProbeEditModel.Quantity))
                        .Found.Should()
                        .BeFalse();
                    var title = model.ProbeStoredValue<TitleValue>(
                        nameof(ViewProbeEditModel.Title)
                    );
                    title.Found.Should().BeTrue();
                    title.Value.Value.Should().Be("alpha");
                }
            ),
            Row(
                "duplicate-error-maps",
                "RegisterDuplicateError は画面専用の項目の名前を、その項目の Binding のプロパティへエラーとして付ける",
                () =>
                {
                    var model = Load(1, "alpha");

                    model.RegisterDuplicateError([nameof(ViewProbeEditModel.Confirmation)], "dup");

                    ErrorsOf(model, nameof(ViewProbeEditModel.BindingConfirmation))
                        .Should()
                        .Equal("dup");
                }
            ),
            Row(
                "compose-without-items-returns-columns",
                "フックが何も足さないとき、列の表は渡した生成の列そのもの",
                () =>
                {
                    var generated = ViewProbeEditModel.ProbeGeneratedColumns();

                    ViewProbeEditModel
                        .ProbeCompose(generated, _ => { })
                        .Should()
                        .BeSameAs(generated);
                }
            ),
            Row(
                "compose-refuses-duplicate-property-name",
                "既にある PropertyName の項目を足すと InvalidOperationException（項目を名指し）",
                () =>
                {
                    var generated = ViewProbeEditModel.ProbeGeneratedColumns();
                    var duplicate = ViewProbeEditModel.ProbeViewOnlyItem(
                        nameof(ViewProbeEditModel.Title),
                        "BindingOther"
                    );

                    FluentActions
                        .Invoking(() =>
                            ViewProbeEditModel.ProbeCompose(
                                generated,
                                items => items.Add(duplicate)
                            )
                        )
                        .Should()
                        .Throw<InvalidOperationException>()
                        .WithMessage("*Title*property name*");
                }
            ),
            Row(
                "compose-refuses-duplicate-binding-name",
                "既にある BindingPropertyName の項目を足すと InvalidOperationException（項目と Binding の名前を名指し）",
                () =>
                {
                    var generated = ViewProbeEditModel.ProbeGeneratedColumns();
                    var duplicate = ViewProbeEditModel.ProbeViewOnlyItem(
                        "Other",
                        nameof(ViewProbeEditModel.BindingTitle)
                    );

                    FluentActions
                        .Invoking(() =>
                            ViewProbeEditModel.ProbeCompose(
                                generated,
                                items => items.Add(duplicate)
                            )
                        )
                        .Should()
                        .Throw<InvalidOperationException>()
                        .WithMessage("*Other*BindingTitle*");
                }
            ),
            Row(
                "compose-refuses-duplicate-between-items",
                "画面専用の項目どうしで名前が重なっても InvalidOperationException",
                () =>
                {
                    var generated = ViewProbeEditModel.ProbeGeneratedColumns();

                    FluentActions
                        .Invoking(() =>
                            ViewProbeEditModel.ProbeCompose(
                                generated,
                                items =>
                                {
                                    items.Add(
                                        ViewProbeEditModel.ProbeViewOnlyItem("Same", "BindingSame")
                                    );
                                    items.Add(
                                        ViewProbeEditModel.ProbeViewOnlyItem("Same", "BindingSame2")
                                    );
                                }
                            )
                        )
                        .Should()
                        .Throw<InvalidOperationException>()
                        .WithMessage("*Same*property name*");
                }
            ),
            Row(
                "compose-refuses-null-item",
                "null の項目を足すと InvalidOperationException",
                () =>
                {
                    var generated = ViewProbeEditModel.ProbeGeneratedColumns();

                    FluentActions
                        .Invoking(() =>
                            ViewProbeEditModel.ProbeCompose(generated, items => items.Add(null!))
                        )
                        .Should()
                        .Throw<InvalidOperationException>()
                        .WithMessage("*null*");
                }
            ),
            Row(
                "helper-unknown-binding-refused-before-storing",
                "列の表に無いバインディングのプロパティ名で setter の助けを呼ぶと InvalidOperationException で、入力のフィールドも確定値も通知も変えない",
                () =>
                {
                    var model = Load(1, "loaded");
                    model.BindingQuantity = FormatInt(3);
                    var notified = new List<string>();
                    model.PropertyChanged += (_, e) => notified.Add(e.PropertyName ?? string.Empty);

                    FluentActions
                        .Invoking(() => model.WriteQuantityUnderUnknownName(FormatInt(5)))
                        .Should()
                        .Throw<InvalidOperationException>()
                        .WithMessage("*BindingMissing*");

                    model.BindingQuantity.Should().Be(FormatInt(3));
                    model.Quantity.Should().Be(3);
                    notified.Should().BeEmpty();
                }
            ),
            Row(
                "helper-parse-failed-type-names",
                "SetParsedInput の解析できない入力の文言の型名は、生成器が書く型名（組み込みの型はキーワード・System の型は型名・ほかは完全名）",
                () =>
                {
                    (Action<ViewProbeEditModel, string> Write, string Name)[] types =
                    [
                        ((model, value) => model.WriteQuantityAs<bool>(value), "bool"),
                        ((model, value) => model.WriteQuantityAs<byte>(value), "byte"),
                        ((model, value) => model.WriteQuantityAs<sbyte>(value), "sbyte"),
                        ((model, value) => model.WriteQuantityAs<short>(value), "short"),
                        ((model, value) => model.WriteQuantityAs<ushort>(value), "ushort"),
                        ((model, value) => model.WriteQuantityAs<int>(value), "int"),
                        ((model, value) => model.WriteQuantityAs<uint>(value), "uint"),
                        ((model, value) => model.WriteQuantityAs<long>(value), "long"),
                        ((model, value) => model.WriteQuantityAs<ulong>(value), "ulong"),
                        ((model, value) => model.WriteQuantityAs<float>(value), "float"),
                        ((model, value) => model.WriteQuantityAs<double>(value), "double"),
                        ((model, value) => model.WriteQuantityAs<decimal>(value), "decimal"),
                        ((model, value) => model.WriteQuantityAs<char>(value), "char"),
                        ((model, value) => model.WriteQuantityAs<DateTime>(value), "DateTime"),
                        (
                            (model, value) => model.WriteQuantityAs<DateTimeOffset>(value),
                            "DateTimeOffset"
                        ),
                        ((model, value) => model.WriteQuantityAs<TimeSpan>(value), "TimeSpan"),
                        ((model, value) => model.WriteQuantityAs<Guid>(value), "Guid"),
                        ((model, value) => model.WriteQuantityAs<DateOnly>(value), "DateOnly"),
                        ((model, value) => model.WriteQuantityAs<TimeOnly>(value), "TimeOnly"),
                        (
                            (model, value) => model.WriteQuantityAs<System.Net.IPNetwork>(value),
                            "System.Net.IPNetwork"
                        ),
                    ];

                    foreach (var (write, name) in types)
                    {
                        var model = Load(1, "loaded");
                        write(model, Unparsable);

                        ErrorsOf(model, nameof(ViewProbeEditModel.BindingQuantity))
                            .Should()
                            .Equal(
                                [
                                    EditModelMessages.ParseFailed(
                                        nameof(ViewProbeEditModel.Quantity),
                                        ViewProbeEditModel.QuantityDisplayName,
                                        Unparsable,
                                        name
                                    ),
                                ],
                                $"型 {name} の解析できない入力の文言"
                            );
                        model.Quantity.Should().BeNull("解析できない入力は確定値を変えない");
                    }
                }
            ),
        ];

    private static ScenarioRow<EditModelViewOnlyCase> Row(
        string id,
        string description,
        Action run
    ) => new(id, null, description, new(run)) { Tag = ViewOnlyTag };

    /// <summary>Unchanged の ViewProbeEntity（rate は null）</summary>
    private static ViewProbeEntity Entity(int id, string title)
    {
        var entity = new ViewProbeEntity
        {
            ProbeId = ProbeIdValue.Create(id),
            Title = TitleValue.Create(title),
        };
        entity.MarkUnchanged();
        return entity;
    }

    /// <summary>読み込んだ（Unchanged の）ViewProbeEditModel</summary>
    private static ViewProbeEditModel Load(int id, string title) =>
        new ViewProbeMapper().CreateEditModel(Entity(id, title));

    /// <summary>プロパティの GetErrors</summary>
    private static List<string> ErrorsOf(ViewProbeEditModel model, string binding) =>
        ((IEnumerable)model.GetErrors(binding)).Cast<string>().ToList();

    /// <summary>探針の int の項目の表示（探針は今のカルチャで書く）</summary>
    private static string FormatInt(int value) => value.ToString(CultureInfo.CurrentCulture);
}

/// <summary>em-view-only の行の入力（行が自分で準備・操作・表明する）</summary>
/// <param name="Run">行の本体</param>
internal sealed record EditModelViewOnlyCase(Action Run);

/// <summary>
/// <see cref="ViewProbeEditModel"/> の画面専用の項目（em-view-only の探針）。<see cref="CollectViewOnlyColumns"/> が
/// 必須の文字列 <see cref="Confirmation"/> と解析する int の <see cref="Quantity"/> を足す（印 IsViewOnly は書かない＝基底が付ける）
/// </summary>
public sealed partial class ViewProbeEditModel
{
    /// <summary>Confirmation の表示名</summary>
    internal const string ConfirmationDisplayName = "Confirmation";

    /// <summary>Quantity の表示名</summary>
    internal const string QuantityDisplayName = "Quantity";

    /// <summary>Confirmation の確定値</summary>
    private string? _confirmation;

    /// <summary>Confirmation の入力</summary>
    private string _bindingConfirmation = string.Empty;

    /// <summary>Quantity の確定値</summary>
    private int? _quantity;

    /// <summary>Quantity の入力</summary>
    private string _bindingQuantity = string.Empty;

    /// <summary>画面専用の必須の文字列の確定値</summary>
    public string? Confirmation
    {
        get => _confirmation;
        internal set => SetProperty(ref _confirmation, value);
    }

    /// <summary>画面専用の必須の文字列の入力（空は null）</summary>
    public string BindingConfirmation
    {
        get => _bindingConfirmation;
        set => SetTextInput(ref _bindingConfirmation, value);
    }

    /// <summary>画面専用の int の確定値</summary>
    public int? Quantity
    {
        get => _quantity;
        internal set => SetProperty(ref _quantity, value);
    }

    /// <summary>画面専用の int の入力（解析できなければ変換のエラー）</summary>
    public string BindingQuantity
    {
        get => _bindingQuantity;
        set => SetParsedInput<int>(ref _bindingQuantity, value);
    }

    static partial void CollectViewOnlyColumns(List<EditModelColumn<ViewProbeEditModel>> columns)
    {
        columns.Add(
            new(
                nameof(Confirmation),
                nameof(BindingConfirmation),
                true,
                false,
                static () => ConfirmationDisplayName,
                static model => model.Confirmation,
                static (model, value) => model.Confirmation = (string?)value,
                static model => model.Confirmation ?? string.Empty,
                static (model, input) => model.BindingConfirmation = input,
                static model => model.BindingConfirmation
            )
        );
        columns.Add(
            new(
                nameof(Quantity),
                nameof(BindingQuantity),
                false,
                false,
                static () => QuantityDisplayName,
                static model => model.Quantity,
                static (model, value) => model.Quantity = (int?)value,
                static model =>
                    model.Quantity?.ToString(CultureInfo.CurrentCulture) ?? string.Empty,
                static (model, input) => model.BindingQuantity = input,
                static model => model.BindingQuantity
            )
        );
    }

    /// <summary>探針：列の表（生成の列と画面専用の項目）</summary>
    internal static IReadOnlyList<EditModelColumn<ViewProbeEditModel>> ProbeColumns() =>
        _editModelColumns;

    /// <summary>探針：列の表のうち生成の列だけ</summary>
    internal static EditModelColumn<ViewProbeEditModel>[] ProbeGeneratedColumns() =>
        _editModelColumns.Where(column => !column.IsViewOnly).ToArray();

    /// <summary>探針：基底の <c>ComposeEditModelColumns</c> を呼ぶ</summary>
    internal static IReadOnlyList<EditModelColumn<ViewProbeEditModel>> ProbeCompose(
        EditModelColumn<ViewProbeEditModel>[] generated,
        Action<List<EditModelColumn<ViewProbeEditModel>>> collect
    ) => ComposeEditModelColumns(generated, collect);

    /// <summary>探針：名前だけを決めた画面専用の項目（中身は Confirmation と同じアクセサ）</summary>
    internal static EditModelColumn<ViewProbeEditModel> ProbeViewOnlyItem(
        string propertyName,
        string bindingPropertyName
    ) =>
        new(
            propertyName,
            bindingPropertyName,
            false,
            false,
            static () => ConfirmationDisplayName,
            static model => model.Confirmation,
            static (model, value) => model.Confirmation = (string?)value,
            static model => model.Confirmation ?? string.Empty,
            static (model, input) => model.BindingConfirmation = input,
            static model => model.BindingConfirmation
        );

    /// <summary>探針：基底の <c>TryGetStoredValue</c></summary>
    internal (bool Found, TValue Value) ProbeStoredValue<TValue>(string propertyName) =>
        TryGetStoredValue<TValue>(propertyName, out var value) ? (true, value) : (false, value);
}
