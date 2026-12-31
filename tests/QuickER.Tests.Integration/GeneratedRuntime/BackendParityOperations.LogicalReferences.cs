using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// フォルダーの行。自己参照の外部キーは <paramref name="Parent"/>（論理・CASCADE）・<paramref name="Shortcut"/>（論理・SET NULL）・
/// <paramref name="Template"/>（論理・SET DEFAULT）・<paramref name="Vault"/>（実際・CASCADE）
/// </summary>
public sealed record FolderRow(
    int Id,
    string Name,
    int? Parent = null,
    int? Shortcut = null,
    int? Template = null,
    int? Vault = null
) : ParityRow
{
    public override EntityBaseCore Build() =>
        new FolderEntity
        {
            FolderId = FolderIdValue.Create(Id),
            FolderName = FolderNameValue.Create(Name),
            ParentFolderId = Key(Parent),
            ShortcutFolderId = Key(Shortcut),
            TemplateFolderId = Key(Template),
            VaultFolderId = Key(Vault),
        };

    private static FolderIdValue? Key(int? id) =>
        id is { } value ? FolderIdValue.Create(value) : null;
}

/// <summary>
/// フォルダーの中身の行（主キーは bigint）。外部キーは <paramref name="Home"/>（論理・CASCADE）と <paramref name="Label"/>
/// （実際・NO ACTION）
/// </summary>
public sealed record FolderItemRow(
    long Id,
    string Caption,
    int? Home = null,
    int? Label = null,
    byte[]? Scan = null,
    byte[]? ScanDigest = null
) : ParityRow
{
    public override EntityBaseCore Build() =>
        new FolderItemEntity
        {
            FolderItemId = FolderItemIdValue.Create(Id),
            ItemCaption = ItemCaptionValue.Create(Caption),
            HomeFolderId = Home is { } home ? FolderIdValue.Create(home) : null,
            LabelFolderId = Label is { } label ? FolderIdValue.Create(label) : null,
            Scan = Scan is null ? null : ScanValue.Create(Scan),
            ScanDigest = ScanDigest is null ? null : ScanDigestValue.Create(ScanDigest),
        };
}

/// <summary>消すフォルダーを下の行が指す外部キー</summary>
public enum ParityFolderLink
{
    /// <summary>自己参照の論理の外部キー・CASCADE</summary>
    LogicalCascade,

    /// <summary>自己参照の論理の外部キー・SET NULL</summary>
    LogicalSetNull,

    /// <summary>自己参照の論理の外部キー・SET DEFAULT</summary>
    LogicalSetDefault,

    /// <summary>自己参照の実際の外部キー・CASCADE（対照）</summary>
    RealCascade,

    /// <summary>論理の CASCADE が消すフォルダーを、実際の CASCADE が残すフォルダーを指す</summary>
    LogicalCascadeWithRealElsewhere,

    /// <summary>論理の CASCADE と実際の CASCADE の両方が、消すフォルダーを指す（対照）</summary>
    LogicalAndRealCascade,

    /// <summary>別の表（<c>folder_items</c>）からの論理の外部キー・CASCADE</summary>
    ItemLogicalCascade,
}

/// <summary>消すフォルダーと、それを指す行を 1 回のグラフ保存へ渡す形</summary>
public enum ParityFolderPath
{
    /// <summary>2 行を一覧で渡す（ナビゲーションでつながない。別の表の行は、フォルダーと別に渡せないので作らない）</summary>
    List,

    /// <summary>消すフォルダーのコレクションに置いて、消すフォルダーだけを渡す</summary>
    Nested,

    /// <summary>残すフォルダーの、別の外部キーのコレクションに置いて、消すフォルダーと残すフォルダーを一覧で渡す</summary>
    OtherParent,
}

/// <summary>
/// 消すフォルダー（<see cref="BossId"/>）と、それを指す行（<see cref="ChildId"/>）と、残すフォルダー（<see cref="KeeperId"/>）を読み、
/// 消すフォルダーに削除の印を付けて 1 回でグラフ保存する。戻り値は保存した件数
/// </summary>
/// <remarks>読んだ行はスロットに置かない（比べるのは戻り値と保存先の状態）。</remarks>
/// <param name="Block">行の組の番号（キーは 10 × 番号＋1・2・3。1 つのシナリオに組を並べても行が重ならない）</param>
/// <param name="Link">指す外部キー</param>
/// <param name="Path">渡す形</param>
/// <param name="Edited">指す行の名前を変えて Updated にするか（偽なら変更の無い行のまま渡す）</param>
/// <param name="CascadeDelete">保存の引数 <c>CascadeDelete</c></param>
public sealed record DeleteReferencedFolderOp(
    int Block,
    ParityFolderLink Link,
    ParityFolderPath Path,
    bool Edited,
    bool CascadeDelete
) : ParityOp
{
    public override string Name => $"DeleteReferencedFolder:{Link}:{Path}";

    /// <summary>消すフォルダーのキー</summary>
    public int BossId => (10 * Block) + 1;

    /// <summary>消すフォルダーを指す行のキー</summary>
    public int ChildId => (10 * Block) + 2;

    /// <summary>残すフォルダーのキー</summary>
    public int KeeperId => (10 * Block) + 3;

    /// <summary>指す行の、残すフォルダーへの外部キー（<see cref="ParityFolderPath.OtherParent"/> の道）は <c>template</c> か</summary>
    /// <remarks>見たい外部キーが <c>shortcut</c> のときだけ <c>template</c> を使う（ほかは <c>shortcut</c>）。</remarks>
    private bool KeeperByTemplate => Link == ParityFolderLink.LogicalSetNull;

    /// <summary>この手が使う 3 行の種まき</summary>
    public IEnumerable<ParityOp> Seeds()
    {
        yield return new SeedOp(new FolderRow(BossId, "boss"));
        yield return new SeedOp(new FolderRow(KeeperId, "keeper"));

        int? keeper = Path == ParityFolderPath.OtherParent ? KeeperId : null;

        if (Link == ParityFolderLink.ItemLogicalCascade)
        {
            yield return new SeedOp(new FolderItemRow(ChildId, "child", BossId, keeper));
            yield break;
        }

        yield return new SeedOp(
            new FolderRow(
                ChildId,
                "child",
                Parent: Link
                    is ParityFolderLink.LogicalCascade
                        or ParityFolderLink.LogicalCascadeWithRealElsewhere
                        or ParityFolderLink.LogicalAndRealCascade
                    ? BossId
                    : null,
                Shortcut: Link == ParityFolderLink.LogicalSetNull ? BossId
                    : KeeperByTemplate ? null
                    : keeper,
                Template: Link == ParityFolderLink.LogicalSetDefault ? BossId
                    : KeeperByTemplate ? keeper
                    : null,
                Vault: Link switch
                {
                    ParityFolderLink.RealCascade or ParityFolderLink.LogicalAndRealCascade =>
                        BossId,
                    ParityFolderLink.LogicalCascadeWithRealElsewhere => KeeperId,
                    _ => null,
                }
            )
        );
    }

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var folders = backend.Remote<IFolderRemoteRepository>();
        var boss = await FolderAsync(folders, BossId, ct);
        var keeper = await FolderAsync(folders, KeeperId, ct);
        var roots = new List<FolderEntity> { boss };
        boss.MarkRemoved();

        if (Link == ParityFolderLink.ItemLogicalCascade)
        {
            var item =
                await backend
                    .Remote<IFolderItemRemoteRepository>()
                    .GetByIdAsync(FolderItemIdValue.Create(ChildId), ct)
                ?? throw new InvalidOperationException($"folder_items/{ChildId} is missing.");

            if (Edited)
            {
                item.ItemCaption = ItemCaptionValue.Create("edited");
                item.MarkUpdated();
            }

            switch (Path)
            {
                case ParityFolderPath.Nested:
                    boss.FolderItemsByHomeFolder.Add(item);
                    break;
                case ParityFolderPath.OtherParent:
                    keeper.FolderItemsByLabelFolder.Add(item);
                    roots.Add(keeper);
                    break;
                default:
                    throw new InvalidOperationException(
                        "A row of another table cannot be passed in the list of folders."
                    );
            }
        }
        else
        {
            var child = await FolderAsync(folders, ChildId, ct);

            if (Edited)
            {
                child.FolderName = FolderNameValue.Create("edited");
                child.MarkUpdated();
            }

            switch (Path)
            {
                case ParityFolderPath.List:
                    roots.Add(child);
                    break;
                case ParityFolderPath.Nested:
                    (
                        Link switch
                        {
                            ParityFolderLink.LogicalSetNull => boss.FoldersByShortcutFolder,
                            ParityFolderLink.LogicalSetDefault => boss.FoldersByTemplateFolder,
                            ParityFolderLink.RealCascade => boss.FoldersByVaultFolder,
                            _ => boss.FoldersByParentFolder,
                        }
                    ).Add(child);
                    break;
                default:
                    (
                        KeeperByTemplate
                            ? keeper.FoldersByTemplateFolder
                            : keeper.FoldersByShortcutFolder
                    ).Add(child);
                    roots.Add(keeper);
                    break;
            }
        }

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = await folders.SaveAsync(
            roots,
            new SaveOptions { CascadeDelete = CascadeDelete },
            ct
        );

        return $"saved={backend.Record(saved)}";
    }

    private static async Task<FolderEntity> FolderAsync(
        IFolderRemoteRepository repository,
        int id,
        CancellationToken ct
    ) =>
        await repository.GetByIdAsync(FolderIdValue.Create(id), ct)
        ?? throw new InvalidOperationException($"folders/{id} is missing.");
}
