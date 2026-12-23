using System;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary><c>anchors</c> の、自分の代替キー（<c>anchor_code</c>。<c>tail_code</c> だけは <c>pair_code</c>）を参照する外部キーの列</summary>
public enum OwnKeyColumn
{
    /// <summary><c>near_code</c>（NULL 許容・外部キーは 1 本だけ）</summary>
    Near,

    /// <summary><c>home_code</c>（NOT NULL・外部キーは 1 本だけ）</summary>
    Home,

    /// <summary><c>link_code</c>（NULL 許容・<c>anchor_codes</c> も参照する）</summary>
    Link,

    /// <summary><c>base_code</c>（NOT NULL・<c>anchor_codes</c> も参照する）</summary>
    Base,

    /// <summary><c>solo_code</c>（NULL 許容・一意・<c>anchor_codes</c> も参照する）</summary>
    Solo,

    /// <summary><c>tail_code</c>（NULL 許容・外部キーは 1 本だけ・<c>pair_code</c> を参照する）</summary>
    Tail,

    /// <summary><c>pair_code</c>（NOT NULL・一意・<c>tail_code</c> に参照されるので代替キーでもある）</summary>
    Pair,
}

/// <summary>
/// <c>anchors</c> の行（<paramref name="Column"/> の外部キーだけを <paramref name="Value"/> にし、ほかは行 1 を指すか NULL。
/// 一意で NOT NULL の <c>pair_code</c> は自分を指す）
/// </summary>
public sealed record AnchorRow(
    int Id,
    OwnKeyColumn Column = OwnKeyColumn.Near,
    string? Value = null
) : ParityRow
{
    /// <summary>行の代替キーの値</summary>
    public static string CodeOf(int id) => $"C{id}";

    public override EntityBaseCore Build()
    {
        var anchor = new AnchorEntity
        {
            AnchorId = AnchorIdValue.Create(Id),
            AnchorCode = AnchorCodeValue.Create(CodeOf(Id)),
            AnchorLabel = AnchorLabelValue.Create("seed"),
            HomeCode = AnchorCodeValue.Create(CodeOf(1)),
            BaseCode = AnchorCodeValue.Create(CodeOf(1)),
            PairCode = AnchorCodeValue.Create(CodeOf(Id)),
        };

        if (Value is not null)
        {
            Point(anchor, Column, Value);
        }

        return anchor;
    }

    /// <summary>外部キーの列を書き換える（NULL は NULL 許容の列だけ）</summary>
    public static void Point(AnchorEntity anchor, OwnKeyColumn column, string? value)
    {
        var code = value is null ? null : AnchorCodeValue.Create(value);

        switch (column)
        {
            case OwnKeyColumn.Near:
                anchor.NearCode = code;
                break;
            case OwnKeyColumn.Home:
                anchor.HomeCode = code!;
                break;
            case OwnKeyColumn.Link:
                anchor.LinkCode = code;
                break;
            case OwnKeyColumn.Base:
                anchor.BaseCode = code!;
                break;
            case OwnKeyColumn.Solo:
                anchor.SoloCode = code;
                break;
            case OwnKeyColumn.Tail:
                anchor.TailCode = code;
                break;
            case OwnKeyColumn.Pair:
                anchor.PairCode = code!;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(column), column, null);
        }
    }
}

/// <summary><c>anchor_codes</c> の行（一意な列 <c>code_tag</c> は主キーと同じ値）</summary>
public sealed record AnchorCodeRow(string Code) : ParityRow
{
    public override EntityBaseCore Build() =>
        new AnchorCodeEntity
        {
            AnchorCode = AnchorCodeValue.Create(Code),
            CodeTag = CodeTagValue.Create(Code),
        };
}

/// <summary>代替キーを変える更新の経路</summary>
public enum OwnKeyWrite
{
    /// <summary><c>UpdateAsync</c></summary>
    Update,

    /// <summary>単数のグラフ保存</summary>
    Save,

    /// <summary>新しい行 8 を先に渡す複数形のグラフ保存</summary>
    SaveAfterNewRow,
}

/// <summary>
/// 行 2 を読み、代替キー <c>anchor_code</c>・<c>pair_code</c> を <c>C9</c> に変え、外部キーの列を <paramref name="Value"/> にして書く
/// </summary>
/// <param name="Write">経路</param>
/// <param name="Column">書き換える外部キーの列</param>
/// <param name="Value">書いた後の外部キーの値</param>
public sealed record MoveOwnKeyOp(OwnKeyWrite Write, OwnKeyColumn Column, string? Value) : ParityOp
{
    public override string Name => $"MoveOwnKey:{Write}:{Column}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IAnchorRemoteRepository>();
        var anchor =
            await repository.GetByIdAsync(AnchorIdValue.Create(2), ct)
            ?? throw new InvalidOperationException("anchors/2 is missing.");
        anchor.AnchorCode = AnchorCodeValue.Create(AnchorRow.CodeOf(9));
        anchor.PairCode = AnchorCodeValue.Create(AnchorRow.CodeOf(9));
        anchor.AnchorLabel = AnchorLabelValue.Create("moved");
        AnchorRow.Point(anchor, Column, Value);

        if (Write == OwnKeyWrite.Update)
        {
            return $"updated={await repository.UpdateAsync(anchor, cancellationToken: ct)}";
        }

        anchor.MarkUpdated();
        ParityHookRecorder.BeginSave(backend.Hooks);

        if (Write == OwnKeyWrite.Save)
        {
            return $"rows={backend.Record(await repository.SaveAsync(anchor, SaveOptions.Default, ct))}";
        }

        var added = (AnchorEntity)new AnchorRow(8).Build();
        added.MarkAdded();

        return $"rows={backend.Record(await repository.SaveAsync([added, anchor], SaveOptions.Default, cancellationToken: ct))}";
    }
}
