using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.GeneratedSyncModelFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// モデルの書き手（端末と、サーバーへ直接書く「他者」）。世界の端末は端末 1・2 か、広い世界（<see cref="SyncModelWorldShape"/>）
/// では端末 1〜3（値は品目の code に入るので、端末 3 は末尾に置いて端末 1・2 とサーバーの他者の値を変えない）
/// </summary>
internal enum ModelActor
{
    /// <summary>端末 1（ローカル SQLite・トリガーが変更を記録する表へ Repository 越しに書く）</summary>
    Device1,

    /// <summary>端末 2</summary>
    Device2,

    /// <summary>サーバーへ直接書く他者（版を採番するサーバー役のリポジトリ越し）</summary>
    Server,

    /// <summary>端末 3（広い世界だけ）</summary>
    Device3,
}

/// <summary>端末の書き込みの経路（直接の CRUD か、グラフ保存か）</summary>
internal enum ModelWriteVia
{
    /// <summary>InsertAsync / UpdateAsync / DeleteAsync</summary>
    Direct,

    /// <summary>RowState を付けた実体の SaveAsync</summary>
    Graph,

    /// <summary>
    /// 生の SQL（Repository を通らない。端末のトリガーは記録する）。主キーの付け替え（<see cref="RekeyItemOp"/>）だけが使う
    /// </summary>
    Sql,
}

/// <summary>同期の呼び方</summary>
internal enum ModelSyncKind
{
    /// <summary>SyncAsync（アップロード→ダウンロード）</summary>
    Sync,

    /// <summary>UploadAsync だけ</summary>
    Upload,

    /// <summary>DownloadAsync だけ</summary>
    Download,
}

/// <summary>モデルの表（FK の順）</summary>
internal static class ModelTables
{
    public const string Folders = "model_folders";
    public const string Labels = "model_labels";
    public const string Items = "model_items";
    public const string Events = "model_events";

    /// <summary>論理の制約の親の表（同期のエンジンの決まった形の論理の制約の行だけがエンジンの表に入れ、<see cref="All"/> に入れない）</summary>
    public const string LogicalParents = "model_logical_parents";

    /// <summary>論理の制約の子の表（<see cref="LogicalParents"/> と同じく <see cref="All"/> に入れない）</summary>
    public const string LogicalChildren = "model_logical_children";

    /// <summary>FK の順（親→子）</summary>
    public static IReadOnlyList<string> All { get; } = [Folders, Labels, Items, Events];

    /// <summary>表名から実行の除外に渡すエンティティ型を引く</summary>
    public static Type EntityType(string table) =>
        table switch
        {
            Folders => typeof(ModelFolderEntity),
            Labels => typeof(ModelLabelEntity),
            Items => typeof(ModelItemEntity),
            Events => typeof(ModelEventEntity),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, null),
        };

    /// <summary>エンティティ型から表名を引く</summary>
    public static string TableOf(Type entityType) =>
        entityType == typeof(ModelFolderEntity) ? Folders
        : entityType == typeof(ModelLabelEntity) ? Labels
        : entityType == typeof(ModelItemEntity) ? Items
        : entityType == typeof(ModelEventEntity) ? Events
        : entityType == typeof(ModelLogicalParentEntity) ? LogicalParents
        : entityType == typeof(ModelLogicalChildrenEntity) ? LogicalChildren
        : throw new ArgumentOutOfRangeException(nameof(entityType), entityType, null);

    /// <summary>主キーの値を、モデルの照合に使う格納値の文字列へそろえる（日時は <see cref="EventKeyText"/>）</summary>
    public static string KeyText(object key) =>
        key switch
        {
            int value => ModelDbState.Key(value),
            DateTime value => EventKeyText(value),
            string value => value,
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, null),
        };

    /// <summary>表の短い名前（操作の記録用）</summary>
    public static string Short(string table) =>
        table switch
        {
            Folders => "folders",
            Labels => "labels",
            Items => "items",
            Events => "events",
            _ => table,
        };

    /// <summary>
    /// 日時のキーを、SQLite に格納される文字列（Microsoft.Data.Sqlite の形式・Kind は落ちる）へそろえる。
    /// モデルの照合はこの文字列で行う（格納値どうしの比較＝端末とサーバーで同じ規則）
    /// </summary>
    public static string EventKeyText(DateTime value) =>
        value.ToString(@"yyyy\-MM\-dd HH\:mm\:ss.FFFFFFF", CultureInfo.InvariantCulture);
}

/// <summary>モデルの操作 1 つ（人が読める 1 行で記録し、決定的なシナリオへそのまま書き写せる形にする）</summary>
internal abstract record ModelOp
{
    /// <summary>人が読める 1 行（失敗した種の操作の列として出力する）</summary>
    public abstract string Describe();

    /// <summary>書き手の短い名前</summary>
    protected static string Who(ModelActor actor) =>
        actor switch
        {
            ModelActor.Device1 => "D1",
            ModelActor.Device2 => "D2",
            ModelActor.Device3 => "D3",
            ModelActor.Server => "SV",
            _ => throw new ArgumentOutOfRangeException(nameof(actor), actor, null),
        };

    /// <summary>NULL を含む値の表記</summary>
    protected static string Show(object? value) =>
        value switch
        {
            null => "null",
            DateTime dt => DescribeDateTime(dt),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null",
        };

    /// <summary>日時は Kind まで書く（Kind の違いがキーの文字列を変える）</summary>
    public static string DescribeDateTime(DateTime value) =>
        $"{value.ToString("o", CultureInfo.InvariantCulture)}({value.Kind})";
}

/// <summary>書き込みの操作（書き手と表とキーを持つ）</summary>
internal abstract record ModelWriteOp(ModelActor Actor, ModelWriteVia Via) : ModelOp
{
    /// <summary>対象の表</summary>
    public abstract string Table { get; }

    /// <summary>対象の行のキー（格納値の文字列）</summary>
    public abstract string KeyText { get; }

    /// <summary>
    /// 失敗する書き込み（業務の書き込みが失敗する形。トリガーの記録は書き込みと一緒に巻き戻る）。失敗しなければ違反。
    /// <see cref="WritePayloadOp"/> では途中で失敗するストリームを渡す
    /// </summary>
    public bool ExpectFailure { get; init; }

    /// <summary>
    /// 挿入の手のキーを、生成器がほかの書き手の DB から選んだか（<see cref="SyncModelGenerator.StolenKeyRate"/>）。
    /// 次元表の観測が読む印で、種の指紋の要約（公開のプロパティ）には載せない
    /// </summary>
    internal bool StolenKey { get; init; }

    /// <summary>
    /// 一意な値を新しく書く手の値の形（生成器が値を選んだ手だけ。それ以外は null）。次元表の観測が読む印で、種の指紋の要約
    /// （公開のプロパティ）には載せない
    /// </summary>
    internal UniqueSpelling? Spelling { get; init; }

    /// <summary>
    /// 挿入の手のキーを、生成器が 6 本目の乱数で、どの書き手の DB にももう無い消えたキーから選んだか
    /// （<see cref="SyncModelGenerator.ReusedKeyRate"/>）。次元表の観測が読む印で、種の指紋の要約（公開のプロパティ）には載せない
    /// </summary>
    internal bool ReusedKey { get; init; }

    /// <summary>経路と失敗と生成器の印の表記（サーバーの他者は経路を持たない）</summary>
    protected string ViaText =>
        (Actor == ModelActor.Server ? "" : $" via={Via}")
        + (ExpectFailure ? " expect-fail" : "")
        + (StolenKey ? " stolen-key" : "")
        + (ReusedKey ? " reused-key" : "")
        + (Spelling is { } spelling and not UniqueSpelling.Fresh ? $" spelling={spelling}" : "");

    /// <summary>blob の表記（長い値は先頭と長さだけ）</summary>
    protected static string ShowPayload(string hex) =>
        hex.Length <= 64
            ? hex
            : $"{hex[..24]}...({(hex.Length / 2).ToString(CultureInfo.InvariantCulture)} bytes)";
}

internal sealed record AddFolderOp(
    ModelActor Actor,
    ModelWriteVia Via,
    int Id,
    int? ParentId,
    string Name
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Folders;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} AddFolder id={Id} parent={Show(ParentId)} name={Name}{ViaText}";
}

internal sealed record UpdateFolderOp(
    ModelActor Actor,
    ModelWriteVia Via,
    int Id,
    int? ParentId,
    string Name
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Folders;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} UpdateFolder id={Id} parent={Show(ParentId)} name={Name}{ViaText}";
}

/// <summary>
/// フォルダーのピン留め（表どうしの循環の列 <c>pinned_item_id</c>）だけを変える。乱数の生成器は、本流が選んだフォルダーの
/// 更新の一部をこの手へ置き換える（<see cref="SyncModelGenerator.PinRate"/>）。名前・親を変える <see cref="UpdateFolderOp"/> は
/// この列に触れない
/// </summary>
internal sealed record PinFolderOp(ModelActor Actor, ModelWriteVia Via, int Id, int? ItemId)
    : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Folders;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} PinFolder id={Id} item={Show(ItemId)}{ViaText}";
}

/// <summary>
/// 端末の既存の行（フォルダーか品目）を、記録させずに、サーバーの今の行の内容と版の列（row_ver）で書き換える（ミラー版つきの行の
/// 持ち込み。blob は書かない）。生成器は、端末とサーバーの両方にある行で、写す内容の参照先が端末にあり、写す一意な値を端末の
/// ほかの行が持たないときだけ作る（端末の DB で成功する）。書き込みの手（<see cref="ModelWriteOp"/>）でないので、台帳は記録しない
/// 書き込みとして扱う（持ち分があるキーの内容だけを置き換える）
/// </summary>
/// <param name="Device">書き換える端末</param>
/// <param name="Table">表（<see cref="ModelTables.Folders"/> か <see cref="ModelTables.Items"/>）</param>
/// <param name="Id">キー</param>
internal sealed record MirrorServerRowOp(ModelActor Device, string Table, int Id) : ModelOp
{
    public override string Describe() =>
        $"{Who(Device)} MirrorServerRow table={Table} id={Id.ToString(CultureInfo.InvariantCulture)}";
}

internal sealed record DeleteFolderOp(ModelActor Actor, ModelWriteVia Via, int Id)
    : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Folders;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() => $"{Who(Actor)} DeleteFolder id={Id}{ViaText}";
}

internal sealed record AddLabelOp(
    ModelActor Actor,
    ModelWriteVia Via,
    string Code,
    int FolderId,
    string Caption
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Labels;

    public override string KeyText => Code;

    public override string Describe() =>
        $"{Who(Actor)} AddLabel code={Code} folder={FolderId} caption={Caption}{ViaText}";
}

internal sealed record UpdateLabelOp(
    ModelActor Actor,
    ModelWriteVia Via,
    string Code,
    int FolderId,
    string Caption
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Labels;

    public override string KeyText => Code;

    public override string Describe() =>
        $"{Who(Actor)} UpdateLabel code={Code} folder={FolderId} caption={Caption}{ViaText}";
}

internal sealed record DeleteLabelOp(ModelActor Actor, ModelWriteVia Via, string Code)
    : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Labels;

    public override string KeyText => Code;

    public override string Describe() => $"{Who(Actor)} DeleteLabel code={Code}{ViaText}";
}

internal sealed record AddItemOp(
    ModelActor Actor,
    ModelWriteVia Via,
    int Id,
    int FolderId,
    string? LabelCode,
    string Code,
    string Title,
    string PayloadHex
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Items;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} AddItem id={Id} folder={FolderId} label={Show(LabelCode)} code={Code} "
        + $"title={Title} payload={ShowPayload(PayloadHex)}{ViaText}";
}

internal sealed record UpdateItemOp(
    ModelActor Actor,
    ModelWriteVia Via,
    int Id,
    int FolderId,
    string? LabelCode,
    string Code,
    string Title
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Items;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} UpdateItem id={Id} folder={FolderId} label={Show(LabelCode)} code={Code} "
        + $"title={Title}{ViaText}";
}

internal sealed record DeleteItemOp(ModelActor Actor, ModelWriteVia Via, int Id)
    : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Items;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() => $"{Who(Actor)} DeleteItem id={Id}{ViaText}";
}

/// <summary>主キーの付け替えの手（<see cref="RekeyItemOp"/>）が、動かす行の blob を書く文の組み立て方</summary>
internal enum RekeyBlobWrite
{
    /// <summary>blob を書かない（キーだけを変える）</summary>
    None,

    /// <summary>blob を書いてから、別の文でキーを変える</summary>
    BeforeMove,

    /// <summary>キーと blob を 1 つの文で変える</summary>
    WithMove,
}

/// <summary>主キーの付け替えの形（<see cref="RekeyItemOp"/>）</summary>
internal enum RekeyShape
{
    /// <summary>端末にもサーバーにも無い新しいキーへ移す</summary>
    Fresh,

    /// <summary>付け替え先の行を同じ手の中で先に消し、そのキー（端末がサーバーと共有していたキー）へ移す</summary>
    OntoDeleted,

    /// <summary>2 つの行のキーを、仮のキーを経て入れ替える</summary>
    Swap,
}

/// <summary>
/// 端末の品目の主キーを生の SQL で付け替える（Repository を通らない。端末のトリガーは主キーを変える更新として、古いキーを削除・
/// 新しいキーを送る行として記録する）。形は <see cref="RekeyShape"/>。乱数の生成器は 5 本目の乱数で、本流が選んだ端末の品目の
/// 更新・削除をこの手へ置き換える（<see cref="SyncModelGenerator.RekeyRate"/>）。動かす行と消す・入れ替える行は、子（参照するイベント・
/// ピン留めするフォルダー）の無い品目だけ（NO ACTION の外部キーが子のある行のキーの変更を断る）
/// </summary>
/// <param name="Actor">端末</param>
/// <param name="From">動かす行のキー</param>
/// <param name="To">移す先のキー（入れ替えでは相手の行のキー）</param>
/// <param name="Shape">形</param>
/// <param name="Temp">入れ替えの仮のキー（入れ替えだけ）</param>
internal sealed record RekeyItemOp(
    ModelActor Actor,
    int From,
    int To,
    RekeyShape Shape,
    int? Temp = null
) : ModelWriteOp(Actor, ModelWriteVia.Sql)
{
    public override string Table => ModelTables.Items;

    public override string KeyText => To.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 動かす行の blob を同じ手の中で書く文の組み立て方（既定は書かない）。生成器の乱数と決まった形の行の水準が選ぶ印で、種の指紋の
    /// 要約（公開のプロパティ）には載せない
    /// </summary>
    internal RekeyBlobWrite BlobWrite { get; init; }

    /// <summary>書く blob（<see cref="BlobWrite"/> が書くときだけ使う）</summary>
    internal string PayloadHex { get; init; } = "0707";

    /// <summary>端末で流す文（どれもちょうど 1 行を変える）</summary>
    public IReadOnlyList<string> Statements() =>
        BlobWrite == RekeyBlobWrite.BeforeMove
            ? [WritePayload(From), .. MoveStatements()]
            : MoveStatements();

    /// <summary>キーを動かす文（同じ文で blob を書く組み立て方なら、動かす行の最初の文が blob も書く）</summary>
    private IReadOnlyList<string> MoveStatements() =>
        Shape switch
        {
            RekeyShape.Fresh => [MoveFirst(From, To)],
            RekeyShape.OntoDeleted =>
            [
                $"DELETE FROM model_items WHERE item_id = {To.ToString(CultureInfo.InvariantCulture)}",
                MoveFirst(From, To),
            ],
            RekeyShape.Swap when Temp is { } temp =>
            [
                MoveFirst(From, temp),
                Move(To, From),
                Move(temp, To),
            ],
            _ => throw new InvalidOperationException($"{Describe()}: a swap needs a temporary key"),
        };

    /// <summary>動かす行の最初の文（同じ文で blob を書く組み立て方なら blob も書く）</summary>
    private string MoveFirst(int from, int to) =>
        BlobWrite == RekeyBlobWrite.WithMove
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"UPDATE model_items SET item_id = {to}, payload = X'{PayloadHex}' WHERE item_id = {from}"
            )
            : Move(from, to);

    /// <summary>動かす前の行の blob を書く文</summary>
    private string WritePayload(int key) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"UPDATE model_items SET payload = X'{PayloadHex}' WHERE item_id = {key}"
        );

    private static string Move(int from, int to) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"UPDATE model_items SET item_id = {to} WHERE item_id = {from}"
        );

    public override string Describe() =>
        $"{Who(Actor)} RekeyItem {Shape} from={From} to={To}"
        + (Temp is { } temp ? $" temp={temp.ToString(CultureInfo.InvariantCulture)}" : "")
        + (BlobWrite == RekeyBlobWrite.None ? "" : $" blob={BlobWrite}:{PayloadHex}")
        + ViaText;
}

/// <summary>除外列（payload）を Write{列}Async で書く（端末はトリガーがその列の名前を記録する）</summary>
internal sealed record WritePayloadOp(ModelActor Actor, int Id, string PayloadHex)
    : ModelWriteOp(Actor, ModelWriteVia.Direct)
{
    public override string Table => ModelTables.Items;

    public override string KeyText => Id.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        $"{Who(Actor)} WritePayload id={Id} payload={ShowPayload(PayloadHex)}{(ExpectFailure ? " expect-fail" : "")}";
}

internal sealed record AddEventOp(
    ModelActor Actor,
    ModelWriteVia Via,
    DateTime At,
    int ItemId,
    string Memo
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Events;

    public override string KeyText => ModelTables.EventKeyText(At);

    public override string Describe() =>
        $"{Who(Actor)} AddEvent at={DescribeDateTime(At)} item={ItemId} memo={Memo}{ViaText}";
}

internal sealed record UpdateEventOp(
    ModelActor Actor,
    ModelWriteVia Via,
    DateTime At,
    int ItemId,
    string Memo
) : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Events;

    public override string KeyText => ModelTables.EventKeyText(At);

    public override string Describe() =>
        $"{Who(Actor)} UpdateEvent at={DescribeDateTime(At)} item={ItemId} memo={Memo}{ViaText}";
}

internal sealed record DeleteEventOp(ModelActor Actor, ModelWriteVia Via, DateTime At)
    : ModelWriteOp(Actor, Via)
{
    public override string Table => ModelTables.Events;

    public override string KeyText => ModelTables.EventKeyText(At);

    public override string Describe() =>
        $"{Who(Actor)} DeleteEvent at={DescribeDateTime(At)}{ViaText}";
}

/// <summary>
/// 端末のイベントの表の全行を、生の SQL の 1 つの文（<c>DELETE FROM model_events</c>）で消す（Repository を通らない。端末の
/// トリガーは行ごとに削除を記録する）。乱数の生成器は 6 本目の乱数で、本流が選んだ端末のイベントの削除をこの手へ置き換える
/// （<see cref="SyncModelGenerator.DeleteAllEventsRate"/>）。イベントは子を持たないので、どの書き手の DB でも成功する
/// </summary>
/// <param name="Actor">端末</param>
internal sealed record DeleteAllEventsOp(ModelActor Actor) : ModelWriteOp(Actor, ModelWriteVia.Sql)
{
    public override string Table => ModelTables.Events;

    /// <summary>名指す行が無い（表の全行を消す）。台帳は名指しの持ち分を立てず、内容の差分の持ち分だけを立てる</summary>
    public override string KeyText => "*";

    /// <summary>端末で流す文</summary>
    public const string Statement = "DELETE FROM model_events";

    public override string Describe() => $"{Who(Actor)} DeleteAllEvents{ViaText}";
}

/// <summary>端末の同期 1 回</summary>
internal sealed record ModelSyncOp(
    ModelActor Device,
    ModelSyncKind Kind,
    SyncMode Mode,
    SyncConflictPolicy Policy,
    IReadOnlyList<string> Excluded,
    bool IncludeBlobs,
    int BatchSize,
    bool PropagateDeletes = true
) : ModelOp
{
    /// <summary>
    /// エンジンへ渡す降ろす行の上限（<c>SyncOptions.DownloadRowLimit</c>。null は製品の既定）。決まった形の行だけが使う。
    /// 種の指紋の要約（公開のプロパティ）に載せないため internal にする
    /// </summary>
    internal int? DownloadRowLimit { get; init; }

    /// <summary>エンジンへ渡すオプション</summary>
    public SyncOptions ToOptions() =>
        new()
        {
            Mode = Mode,
            ConflictPolicy = Policy,
            ExcludedEntityTypes = Excluded.Select(ModelTables.EntityType).ToArray(),
            IncludeUnboundedBinary = IncludeBlobs,
            DownloadBatchSize = BatchSize,
            PropagateDeletes = PropagateDeletes,
            DownloadRowLimit = DownloadRowLimit ?? new SyncOptions().DownloadRowLimit,
        };

    public override string Describe() =>
        $"{Who(Device)} {Kind} mode={Mode} policy={Policy} "
        + $"excluded=[{string.Join(",", Excluded.Select(ModelTables.Short))}] "
        + $"blobs={IncludeBlobs} batch={BatchSize}"
        + (PropagateDeletes ? "" : " propagate=False")
        + (
            DownloadRowLimit is { } limit
                ? $" row-limit={limit.ToString(CultureInfo.InvariantCulture)}"
                : ""
        );
}

/// <summary>端末の洗い替え 1 回（未送信の行があれば拒否される＝Force は使わない）</summary>
/// <param name="ExpectScopeRefusal">
/// 範囲外の表の行が範囲内の行を参照しているので <see cref="SyncRefreshScopeException"/> で断られ、端末の DB が変わらない
/// ことを期待するか
/// </param>
internal sealed record ModelRefreshOp(
    ModelActor Device,
    SyncMode Mode,
    bool IncludeBlobs,
    int BatchSize = 2000,
    bool ExpectScopeRefusal = false
) : ModelOp
{
    /// <summary>エンジンへ渡すオプション（blob を運ばないときは、ローカルの blob を捨てることを明示する）</summary>
    public SyncRefreshOptions ToOptions() =>
        new()
        {
            Mode = Mode,
            IncludeUnboundedBinary = IncludeBlobs,
            DiscardLocalUnboundedBinaries = !IncludeBlobs,
            BatchSize = BatchSize,
        };

    public override string Describe() =>
        $"{Who(Device)} Refresh mode={Mode} blobs={IncludeBlobs} batch={BatchSize}"
        + (ExpectScopeRefusal ? " expect=scope-refusal" : "");
}

/// <summary>キーだけのスタブ（新しい実体にキーだけを入れて RowState=Removed）をグラフ保存して削除する</summary>
internal sealed record DeleteStubOp(ModelActor Actor, string StubTable, string StubKeyText)
    : ModelWriteOp(Actor, ModelWriteVia.Graph)
{
    public override string Table => StubTable;

    public override string KeyText => StubKeyText;

    public override string Describe() =>
        $"{Who(Actor)} DeleteStub {ModelTables.Short(StubTable)} key={StubKeyText}";
}

/// <summary>
/// この端末が挿入したときの実体（同期の後もメモリに持っていたもの）に RowState=Removed を付けてグラフ保存する
/// </summary>
internal sealed record DeleteHeldOp(ModelActor Actor, string HeldTable, string HeldKeyText)
    : ModelWriteOp(Actor, ModelWriteVia.Graph)
{
    public override string Table => HeldTable;

    public override string KeyText => HeldKeyText;

    public override string Describe() =>
        $"{Who(Actor)} DeleteHeld {ModelTables.Short(HeldTable)} key={HeldKeyText}";
}

/// <summary>失敗を仕掛ける（対象の端末の、該当する動作で 1 回だけ起きる）</summary>
internal sealed record ArmFaultOp(ModelActor Device, ModelFaultKind Kind) : ModelOp
{
    public override string Describe() => $"{Who(Device)} Arm {Kind}";
}

/// <summary>
/// 割り込みを仕掛ける：端末の次の同期か洗い替えがその点に来たときに 1 回だけ、実行と別の流れ（同期の抑止も書き込みロックの
/// リースも引き継がない）から書き込みを流す（<see cref="SyncModelFaults.InterruptAsync"/>）。書き手はその端末（ローカルの
/// 書き込み）かサーバーの他者（サーバーへの書き込み）のどちらか 1 つで、書き込みは並べた順に流す。端末の書き込みはローカルの
/// 書き込みロックを待つので、ロックを持ったまま流す洗い替えには差し込まない（サーバーの他者は差し込む）。
/// 割り込みの書き込みは書き手の操作として数える（収束・消失なしの期待に入る）。点に来ないまま静止化に入ったら違反
/// （<c>interrupt/not-fired:{点}</c>）。<paramref name="ThenArm"/> を渡すと、書き込みの後でその端末にその失敗を仕掛ける（割り込まれた
/// 実行のその後の動作で起きる）
/// </summary>
internal sealed record ArmInterruptOp(
    ModelActor Device,
    ModelInterruptPoint Point,
    IReadOnlyList<ModelWriteOp> Writes,
    ModelFaultKind? ThenArm = null
) : ModelOp
{
    /// <summary>書き込み 1 つの割り込み</summary>
    public ArmInterruptOp(ModelActor device, ModelInterruptPoint point, ModelWriteOp write)
        : this(device, point, [write]) { }

    /// <summary>割り込みの書き手（その端末かサーバーの他者）</summary>
    public ModelActor Writer => Writes[0].Actor;

    public override string Describe() =>
        $"{Who(Device)} ArmInterrupt {Point}: {string.Join(" then ", Writes.Select(write => write.Describe()))}"
        + (ThenArm is { } kind ? $" then arm {kind}" : "");
}

/// <summary>シナリオの途中で、書き手（端末かサーバー役）の品目の blob を確かめる（違反は 5/expect-payload）</summary>
internal sealed record ExpectPayloadOp(ModelActor Actor, int ItemId, string? PayloadHex) : ModelOp
{
    public override string Describe() =>
        $"{Who(Actor)} ExpectPayload id={ItemId} payload={PayloadHex ?? "(none)"}";
}

/// <summary>
/// シナリオの途中で、端末の直前の同期（SyncAsync）が、その行をその理由で自分から変えたと報告したかを確かめる
/// （違反は 5/expect-row-change。例外で終わった同期は、例外の Data の一覧を見る）
/// </summary>
internal sealed record ExpectLocalRowChangeOp(
    ModelActor Device,
    string Table,
    string KeyText,
    SyncLocalRowChangeReason Reason
) : ModelOp
{
    public override string Describe() =>
        $"{Who(Device)} ExpectLocalRowChange {ModelTables.Short(Table)} key={KeyText} reason={Reason}";
}

/// <summary>シナリオの途中で、端末のローカルの行を確かめる（違反は 5/expect-local）</summary>
internal sealed record ExpectLocalOp(ModelActor Device, string Table, string KeyText, string? Row)
    : ModelOp
{
    public override string Describe() =>
        $"{Who(Device)} ExpectLocal {ModelTables.Short(Table)} key={KeyText} row={Row ?? "(none)"}";
}
