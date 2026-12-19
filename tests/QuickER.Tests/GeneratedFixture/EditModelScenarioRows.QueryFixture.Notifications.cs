using System.Collections.Generic;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-notify：EditModel の基底の通知の補助（<c>OnPropertyChanged</c>・<c>SetProperty</c>）は、名前を省くと呼んだメンバーの名前で通知する
/// </summary>
/// <remarks>
/// 利用者が partial の EditModel へ足すプロパティは、名前を書かずに補助を呼べる。探針は <see cref="OrderEditModel"/> の
/// テスト用のプロパティ（下の partial）で、生成のプロパティは名前を渡して呼ぶので、この表のほかに名前を省く呼び出しは無い。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-notify：名前を省いた通知の補助の呼び出し</summary>
    internal static ScenarioTable<EditModelParentCase> Notifications =>
        new(EngineIds.GeneratedRuntime, NotificationRows());

    /// <summary>新機能の行の札（この表の行はどれも通知の補助の名前の省略を確かめる）</summary>
    private static readonly RowTag NotificationTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の基底の OnPropertyChanged・SetProperty の名前の引数に CallerMemberName を付けた区切りの行"
    );

    private static IEnumerable<ScenarioRow<EditModelParentCase>> NotificationRows() =>
        [
            NotificationRow(
                "caller-member-name-set-property",
                "名前を省いた SetProperty は値が変わると true を返し、呼んだプロパティの名前で通知を 1 回出す",
                () =>
                {
                    var model = new OrderEditModel();
                    var notified = new List<string?>();
                    model.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

                    model.ProbeNote = "first";

                    model.ProbeNote.Should().Be("first");
                    model.ProbeNoteChanged.Should().BeTrue();
                    notified.Should().Equal(nameof(OrderEditModel.ProbeNote));
                }
            ),
            NotificationRow(
                "caller-member-name-set-property-same-value",
                "名前を省いた SetProperty は値が同じなら false を返し、通知を出さない",
                () =>
                {
                    var model = new OrderEditModel { ProbeNote = "same" };
                    var notified = new List<string?>();
                    model.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

                    model.ProbeNote = "same";

                    model.ProbeNoteChanged.Should().BeFalse();
                    notified.Should().BeEmpty();
                }
            ),
            NotificationRow(
                "caller-member-name-on-property-changed",
                "名前を省いた OnPropertyChanged は呼んだプロパティの名前で通知を 1 回出す",
                () =>
                {
                    var model = new OrderEditModel();
                    var notified = new List<string?>();
                    model.PropertyChanged += (_, args) => notified.Add(args.PropertyName);

                    model.ProbeCounter = 1;

                    notified.Should().Equal(nameof(OrderEditModel.ProbeCounter));
                }
            ),
        ];

    private static ScenarioRow<EditModelParentCase> NotificationRow(
        string id,
        string description,
        System.Action run
    ) => new(id, null, description, new(run)) { Tag = NotificationTag };
}

/// <summary>
/// <see cref="OrderEditModel"/> のテスト用の探針のプロパティ（em-notify の行だけが書く。読み書きしなければ通知も値も変えないので、
/// ほかのテストの通知の数・列の集合には入らない＝列の表 <c>EditModelColumns</c> は生成の列だけを持つ）
/// </summary>
public sealed partial class OrderEditModel
{
    /// <summary>探針 <see cref="ProbeNote"/> の値</summary>
    private string? _probeNote;

    /// <summary>探針 <see cref="ProbeCounter"/> の値</summary>
    private int _probeCounter;

    /// <summary>テストの探針：名前を省いた <c>SetProperty</c> で書くプロパティ</summary>
    internal string? ProbeNote
    {
        get => _probeNote;
        set => ProbeNoteChanged = SetProperty(ref _probeNote, value);
    }

    /// <summary>テストの探針：最後の <see cref="ProbeNote"/> の代入で <c>SetProperty</c> が返した値</summary>
    internal bool ProbeNoteChanged { get; private set; }

    /// <summary>テストの探針：名前を省いた <c>OnPropertyChanged</c> で通知するプロパティ</summary>
    internal int ProbeCounter
    {
        get => _probeCounter;
        set
        {
            _probeCounter = value;
            OnPropertyChanged();
        }
    }
}
