using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EF Core の SaveChanges が書く列を持たない表（キーの列と DB が値を作る列だけ）の更新（SQL Server の系統）。EF Core は
/// そうした行に UPDATE を送らないので、EF Core 版 Repository が自分で書く。行の有無・版の照合・保存の後の版が QuickER 版と
/// そろうことを、QuickER 版・EF Core・リモート（EF Core のサーバー）で比べる
/// </summary>
/// <remarks>
/// 軸は 3 つ：表の形（<see cref="OwnWriteShape"/>）× 読んだ後に他者がしたこと（<see cref="OwnWriteCondition"/>）× 保存の経路
/// （<see cref="OwnWritePath"/>）。版を持たない表（キーだけの表と manuals）は、版を進める他者の変更が起こり得ない（その組だけ
/// 外す）。子の行を消す他者の変更（<see cref="OwnWriteCondition.ChildGone"/>）は、子を持つ表（tags・manuals）とだけ組む。
/// 試行の間に行を消す他者の変更（<see cref="OwnWriteCondition.GoneBetweenAttempts"/>・
/// <see cref="OwnWriteCondition.DeletedGoneBetweenAttempts"/>）は、さらに試行をやり直す経路
/// （<see cref="OwnWritePath.GraphSaveInsertWhenMissing"/>）とだけ組む。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>表の形</summary>
    private enum OwnWriteShape
    {
        /// <summary><c>tags</c>：キー・代替キー（code を変える）・版</summary>
        AlternateKeyAndVersion,

        /// <summary><c>stamps</c>：キーと版だけ（何も変えずに更新する）</summary>
        KeyAndVersion,

        /// <summary><c>markers</c>：キーだけ（何も変えずに更新する）</summary>
        KeyOnly,

        /// <summary>
        /// <c>manuals</c>：キー・代替キー（code を変える）・除外する無制限バイナリ列（版なし。リモートの EF Core のサーバーでは
        /// 保存の前に行が Unchanged へ落ちる）
        /// </summary>
        AlternateKeyAndExcludedBlob,
    }

    /// <summary>読んだ後に他者がしたこと</summary>
    private enum OwnWriteCondition
    {
        /// <summary>何もしていない</summary>
        Fresh,

        /// <summary>版を進めた（値は変えない）</summary>
        Stale,

        /// <summary>消した</summary>
        Gone,

        /// <summary>
        /// 子の行（<c>tag_links</c>・<c>manual_pages</c>）を消した。保存は子の参照も新しい code へ付け替える
        /// （insertWhenUpdateMissing のグラフ保存は子を挿入へ切り替えて試行をやり直す）
        /// </summary>
        ChildGone,

        /// <summary>
        /// 子の行を消し、保存がそれで試行をやり直したら、2 回目の試行の最初の文の前に親の行も消した
        /// （<see cref="DeleteBeforeSecondAttempt"/>）。リモートの EF Core のサーバーの manuals は、1 回目の試行で親の行が
        /// Unchanged へ落ちた後に消える
        /// </summary>
        GoneBetweenAttempts,

        /// <summary>
        /// 子の行を消し、保存がそれで試行をやり直したら、2 回目の試行の最初の文の前に、同じ保存が削除する別の親の行も消した。
        /// 保存は全件必須（<see cref="SaveOptions.RequireAllOperations"/>）で、どの実装先も削除の行の NotFound で断る
        /// （insertWhenUpdateMissing が挿入へ切り替えるのは更新の行だけで、削除するつもりの行を入れ直さない）
        /// </summary>
        DeletedGoneBetweenAttempts,
    }

    /// <summary>保存の経路</summary>
    private enum OwnWritePath
    {
        /// <summary><c>UpdateAsync</c>（Optimistic）</summary>
        Update,

        /// <summary>グラフ保存（Optimistic）</summary>
        GraphSave,

        /// <summary>グラフ保存（Optimistic ＋ insertWhenUpdateMissing）</summary>
        GraphSaveInsertWhenMissing,
    }

    /// <summary>
    /// 消えた行を insertWhenUpdateMissing で挿入へ切り替えるグラフ保存の行の数（やり直しの上限 10 回を超える）。EF Core 版は
    /// 当たらなかった行を 1 回の試行で 1 行ずつ報告するので、上限を保存全体で数えると必ず失敗する
    /// </summary>
    private const int ManyGoneRows = 11;

    /// <summary>
    /// 消えた <see cref="ManyGoneRows"/> 行を insertWhenUpdateMissing で保存した行（全行が挿入され、もう一度の保存も全行に当たる）
    /// </summary>
    /// <param name="versionMatches">手元の版が保存先と同じかの行の値（版の無い表は <c>n/a</c>）</param>
    /// <param name="row">保存先の行の書き方（キー → 行）</param>
    private static string[] ManyGoneRowsSaved(string versionMatches, Func<int, string> row)
    {
        var rows = Enumerable.Range(1, ManyGoneRows).Select(row).ToList();

        return
        [
            $"rows={ManyGoneRows}",
            $"version-matches-store={versionMatches}",
            .. rows,
            $"again rows={ManyGoneRows}",
            $"version-matches-store={versionMatches}",
            .. rows,
        ];
    }

    /// <summary>書く列を持たない表の更新の 1 ケース</summary>
    /// <param name="Rows">保存する行の数（1 か <see cref="ManyGoneRows"/>）</param>
    private sealed record OwnWriteCase(
        OwnWriteShape Shape,
        OwnWriteCondition Condition,
        OwnWritePath Path,
        int Rows = 1
    )
    {
        /// <summary>
        /// 軸の組（版を持たない表の版を進める変更・子を持たない表の子の行を消す変更・試行をやり直さない経路の試行の間の変更は
        /// 起こり得ないので外す）と、表の形ごとに消えた行を <see cref="ManyGoneRows"/> 行まとめて insertWhenUpdateMissing で
        /// 保存する組
        /// </summary>
        public static IReadOnlyList<OwnWriteCase> All { get; } =
        [
            .. from shape in Enum.GetValues<OwnWriteShape>()
            from condition in Enum.GetValues<OwnWriteCondition>()
            from path in Enum.GetValues<OwnWritePath>()
            where !(condition == OwnWriteCondition.Stale && !HasVersion(shape))
            // 子を持つのは tags（子 tag_links）と manuals（子 manual_pages）だけ。stamps・markers には消す子の行が無い
            where
                !(
                    condition
                        is OwnWriteCondition.ChildGone
                            or OwnWriteCondition.GoneBetweenAttempts
                            or OwnWriteCondition.DeletedGoneBetweenAttempts
                    && !HasChildren(shape)
                )
            // 試行をやり直すのは、消えた子を挿入へ切り替える経路だけ
            where
                !(IsBetweenAttempts(condition) && path != OwnWritePath.GraphSaveInsertWhenMissing)
            select new OwnWriteCase(shape, condition, path),
            .. from shape in Enum.GetValues<OwnWriteShape>()
            select new OwnWriteCase(
                shape,
                OwnWriteCondition.Gone,
                OwnWritePath.GraphSaveInsertWhenMissing,
                ManyGoneRows
            ),
        ];

        /// <summary>ケースの名前</summary>
        public string Name =>
            $"own-write-{Kebab(Shape.ToString())}-{Kebab(Condition.ToString())}-{Kebab(Path.ToString())}"
            + (Rows == 1 ? "" : $"-{Rows}-rows");

        /// <summary>名前のケース（無ければ null）</summary>
        public static OwnWriteCase? Find(string name) =>
            All.SingleOrDefault(ownWriteCase => ownWriteCase.Name == name);

        /// <summary>他者の変更が、保存の試行の間に行を消すものか</summary>
        public static bool IsBetweenAttempts(OwnWriteCondition condition) =>
            condition
                is OwnWriteCondition.GoneBetweenAttempts
                    or OwnWriteCondition.DeletedGoneBetweenAttempts;

        /// <summary>表が版の列を持つか（tags・stamps）</summary>
        private static bool HasVersion(OwnWriteShape shape) =>
            shape is OwnWriteShape.AlternateKeyAndVersion or OwnWriteShape.KeyAndVersion;

        /// <summary>表が code を参照する子の表を持つか（tags・manuals）</summary>
        private static bool HasChildren(OwnWriteShape shape) =>
            shape
                is OwnWriteShape.AlternateKeyAndVersion
                    or OwnWriteShape.AlternateKeyAndExcludedBlob;

        private static string Kebab(string pascal) =>
            string.Concat(
                pascal.Select(
                    (c, index) =>
                        char.IsUpper(c) && index > 0
                            ? "-" + char.ToLowerInvariant(c)
                            : char.ToLowerInvariant(c).ToString()
                )
            );
    }

    /// <summary>1 つのケースを空のスキーマから流す（<paramref name="remote"/> があれば、サーバーがその Repository のリモート）</summary>
    private async Task<IReadOnlyList<string>> OwnWriteAsync(
        bool efCore,
        OwnWriteCase ownWriteCase,
        RemoteServer? remote = null
    )
    {
        if (remote is not null)
        {
            await _fixture.ResetSchemaAsync(Ct);
            await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        }

        // 試行の間の削除は、EF Core 版（リモートのサーバーを含む）の文の実行へ割り込んで作る
        var betweenAttempts = OwnWriteCase.IsBetweenAttempts(ownWriteCase.Condition);
        var deletesOther = ownWriteCase.Condition == OwnWriteCondition.DeletedGoneBetweenAttempts;
        var interceptor =
            betweenAttempts && (remote is { } kind ? kind == RemoteServer.EfCore : efCore)
                ? DeleteBeforeSecondAttempt.Instance
                : null;
        // 挿入へ切り替わる形は、フックに出る操作も比べる。断られる形は、After が QuickER 版では行ごと・EF Core 版では全部の行の後に
        // 走り、途中で止まった保存の呼び出しの列が割れるので、フックを登録しない
        List<string> hookLog = [];
        IReadOnlyList<object> hooks =
            betweenAttempts && !deletesOther ? [new RecordOwnWriteHooks(hookLog)] : [];

        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, hooks, interceptor)
            : new CompanionHost(
                Build(efCore, withHooks: false, interceptor: interceptor, hooks: hooks),
                null
            );

        // 挿入へ切り替わる manuals の行は、除外する列を空にする（QuickER 版の挿入と同じく、NULL でなく空が入ることを見る。
        // 空でない値を持つ更新は、書く前に断られる）
        var writesBody =
            ownWriteCase is
            {
                Condition: OwnWriteCondition.Gone or OwnWriteCondition.GoneBetweenAttempts,
                Path: OwnWritePath.GraphSaveInsertWhenMissing
            };

        void EditBody(ManualEntity manual)
        {
            if (writesBody)
            {
                manual.Body = BodyValue.Create([]);
            }
        }

        if (
            ownWriteCase.Condition
            is OwnWriteCondition.ChildGone
                or OwnWriteCondition.GoneBetweenAttempts
                or OwnWriteCondition.DeletedGoneBetweenAttempts
        )
        {
            return ownWriteCase.Shape == OwnWriteShape.AlternateKeyAndVersion
                ? await OwnWriteChildGoneAsync(
                    host.Client.GetRequiredService<ITagRemoteRepository>(),
                    host.Client.GetRequiredService<ITagLinkRemoteRepository>(),
                    new TagEntity { TagId = TagIdValue.Create(1), Code = CodeValue.Create("T1") },
                    new TagLinkEntity
                    {
                        LinkId = LinkIdValue.Create(1),
                        TagCode = CodeValue.Create("T1"),
                    },
                    TagIdValue.Create(1),
                    LinkIdValue.Create(1),
                    (tag, link) =>
                    {
                        tag.TagLinks.Add(link);
                        link.Tag = tag;
                    },
                    "DELETE FROM tag_links",
                    (tag, link) =>
                    {
                        tag.Code = CodeValue.Create("T9");
                        link.TagCode = CodeValue.Create("T9");
                    },
                    tag => tag.RowVer?.Value,
                    ownWriteCase.Path,
                    betweenAttempts
                        ? "DELETE FROM tags" + (deletesOther ? " WHERE tag_id = 2" : "")
                        : null,
                    interceptor,
                    hookLog,
                    deletesOther
                        ? (
                            new TagEntity
                            {
                                TagId = TagIdValue.Create(2),
                                Code = CodeValue.Create("T2"),
                            },
                            TagIdValue.Create(2)
                        )
                        : null
                )
                : await OwnWriteChildGoneAsync(
                    host.Client.GetRequiredService<IManualRemoteRepository>(),
                    host.Client.GetRequiredService<IManualPageRemoteRepository>(),
                    new ManualEntity
                    {
                        ManualId = ManualIdValue.Create(1),
                        Code = CodeValue.Create("M1"),
                    },
                    new ManualPageEntity
                    {
                        PageId = PageIdValue.Create(1),
                        ManualCode = CodeValue.Create("M1"),
                    },
                    ManualIdValue.Create(1),
                    PageIdValue.Create(1),
                    (manual, page) =>
                    {
                        manual.ManualPages.Add(page);
                        page.Manual = manual;
                    },
                    "DELETE FROM manual_pages",
                    (manual, page) =>
                    {
                        manual.Code = CodeValue.Create("M9");
                        page.ManualCode = CodeValue.Create("M9");
                        EditBody(manual);
                    },
                    _ => null,
                    ownWriteCase.Path,
                    betweenAttempts
                        ? "DELETE FROM manuals" + (deletesOther ? " WHERE manual_id = 2" : "")
                        : null,
                    interceptor,
                    hookLog,
                    deletesOther
                        ? (
                            new ManualEntity
                            {
                                ManualId = ManualIdValue.Create(2),
                                Code = CodeValue.Create("M2"),
                            },
                            ManualIdValue.Create(2)
                        )
                        : null
                );
        }

        return ownWriteCase.Shape switch
        {
            OwnWriteShape.AlternateKeyAndVersion => await OwnWriteRowAsync(
                host.Client.GetRequiredService<ITagRemoteRepository>(),
                id => new TagEntity
                {
                    TagId = TagIdValue.Create(id),
                    Code = CodeValue.Create($"T{id}"),
                },
                id => TagIdValue.Create(id),
                tag =>
                    tag.Code = CodeValue.Create(
                        tag.TagId.Value == 1 ? "T9" : $"T9-{tag.TagId.Value}"
                    ),
                tag => tag.RowVer?.Value,
                "UPDATE tags SET code = code WHERE tag_id = 1",
                "DELETE FROM tags",
                ownWriteCase
            ),
            OwnWriteShape.KeyAndVersion => await OwnWriteRowAsync(
                host.Client.GetRequiredService<IStampRemoteRepository>(),
                id => new StampEntity { StampId = StampIdValue.Create(id) },
                id => StampIdValue.Create(id),
                _ => { },
                stamp => stamp.RowVer?.Value,
                "UPDATE stamps SET stamp_id = stamp_id WHERE stamp_id = 1",
                "DELETE FROM stamps",
                ownWriteCase
            ),
            OwnWriteShape.AlternateKeyAndExcludedBlob => await OwnWriteRowAsync(
                host.Client.GetRequiredService<IManualRemoteRepository>(),
                id => new ManualEntity
                {
                    ManualId = ManualIdValue.Create(id),
                    Code = CodeValue.Create($"M{id}"),
                },
                id => ManualIdValue.Create(id),
                manual =>
                {
                    manual.Code = CodeValue.Create(
                        manual.ManualId.Value == 1 ? "M9" : $"M9-{manual.ManualId.Value}"
                    );
                    EditBody(manual);
                },
                _ => null,
                null,
                "DELETE FROM manuals",
                ownWriteCase
            ),
            _ => await OwnWriteRowAsync(
                host.Client.GetRequiredService<IMarkerRemoteRepository>(),
                id => new MarkerEntity { MarkerId = MarkerIdValue.Create(id) },
                id => MarkerIdValue.Create(id),
                _ => { },
                _ => null,
                null,
                "DELETE FROM markers",
                ownWriteCase
            ),
        };
    }

    /// <summary>
    /// 行 1（<see cref="OwnWriteCase.Rows"/> 行のときは行 1 から順に）を入れて読み、他者の変更の後で <paramref name="edit"/> を
    /// 当てて保存する。結果・行 1 の手元の版が保存先と同じか・保存先を並べ、保存できたらもう一度同じ経路
    /// （insertWhenUpdateMissing なし）で保存した結果と保存先も並べる
    /// </summary>
    /// <remarks>他者の変更の SQL は、版を進める SQL が行 1 だけ、消す SQL が表の全行に当たる。</remarks>
    private async Task<IReadOnlyList<string>> OwnWriteRowAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        Func<int, TEntity> seed,
        Func<int, TKey> key,
        Action<TEntity> edit,
        Func<TEntity, byte[]?> version,
        string? staleSql,
        string goneSql,
        OwnWriteCase ownWriteCase
    )
        where TEntity : EntityBaseCore, new()
    {
        var ids = Enumerable.Range(1, ownWriteCase.Rows).ToList();

        foreach (var id in ids)
        {
            await repository.InsertAsync(seed(id), Ct);
        }

        List<TEntity> entities = [];

        foreach (var id in ids)
        {
            entities.Add((await repository.GetByIdAsync(key(id), Ct))!);
        }

        var entity = entities[0];

        switch (ownWriteCase.Condition)
        {
            case OwnWriteCondition.Stale:
                await _fixture.ExecuteAsync(staleSql!, Ct);
                break;

            case OwnWriteCondition.Gone:
                await _fixture.ExecuteAsync(goneSql, Ct);
                break;
        }

        foreach (var row in entities)
        {
            edit(row);
            row.MarkUpdated();
        }

        // 1 行は単数のグラフ保存、複数行は複数形のグラフ保存
        Task<int> Save(bool insertWhenUpdateMissing) =>
            ownWriteCase.Path == OwnWritePath.Update
                ? UpdateAsInt(repository.UpdateAsync(entity, ConcurrencyMode.Optimistic, Ct))
            : entities.Count == 1
                ? CountOf(
                    repository.SaveAsync(
                        entity,
                        new SaveOptions { InsertWhenUpdateMissing = insertWhenUpdateMissing },
                        cancellationToken: Ct
                    )
                )
            : CountOf(
                repository.SaveAsync(
                    entities,
                    new SaveOptions { InsertWhenUpdateMissing = insertWhenUpdateMissing },
                    cancellationToken: Ct
                )
            );

        var outcome = await OutcomeAsync(() =>
            Save(ownWriteCase.Path == OwnWritePath.GraphSaveInsertWhenMissing)
        );
        List<string> lines = [outcome, .. await OwnWriteStateAsync(version(entity))];

        if (outcome == $"rows={entities.Count}")
        {
            foreach (var row in entities)
            {
                row.MarkUpdated();
            }

            lines.Add($"again {await OutcomeAsync(() => Save(insertWhenUpdateMissing: false))}");
            lines.AddRange(await OwnWriteStateAsync(version(entity)));
        }

        return lines;
    }

    /// <summary>
    /// 親の行 1 つとそれを code で参照する子の行 1 つを入れて読み、他者が子の行を消した後で親と子の code を変えて経路どおりに
    /// 保存する。結果・親の手元の版が保存先と同じか・保存先を並べ、保存できたらもう一度同じ経路（insertWhenUpdateMissing なし）
    /// で保存した結果と保存先も並べる
    /// </summary>
    /// <remarks>
    /// <para>
    /// UpdateAsync は親だけを保存し、子は保存に入らない。グラフ保存は子の更新が当たらずに競合になり、insertWhenUpdateMissing の
    /// グラフ保存は子を挿入へ切り替えて試行をやり直す（親の code の書き込みもやり直しで書き直す）。
    /// </para>
    /// <para>
    /// manuals は代替キーのほかに除外する無制限バイナリ列だけを書ける列に持つので、リモートの EF Core のサーバーでは親の行が
    /// 保存の前に Unchanged へ落ちる。代替キーを書く行を状態で選ぶと、やり直しの試行が親の code を書かず、新しい code を参照する
    /// 子の挿入が外部キーに断られる（失敗の署名 <c>remote-efcore-differs</c>）。tags は除外する列を持たない対照。
    /// </para>
    /// <para>
    /// 親の行も消す水準（<paramref name="parentGoneSql"/>）では、EF Core 版は 2 回目の試行の最初の文の前に
    /// <paramref name="interceptor"/> が消す。挿入へ切り替えるかを行の状態で決めると、Unchanged へ落ちた manuals の親だけが競合に
    /// なる。QuickER 版は試行をやり直さず 1 行ずつ挿入へ切り替えるので、保存の前に親も消した形を基準にする。割り込みが 1 回だけ
    /// 起きて親の行 1 つを消したことは、結果を比べる前に確かめる。
    /// </para>
    /// <para>
    /// 同じ保存が削除する別の親の行（<paramref name="deleted"/>）を消す水準では、<paramref name="parentGoneSql"/> がその行だけを
    /// 消す。QuickER 版は全件必須でない保存の行の無い削除を黙認し、EF Core 版は断る（docs の既知の非対称）ので、どの実装先も
    /// NotFound にする全件必須で保存する。削除の行も挿入へ切り替えると、EF Core 版だけが保存を通して行を入れ直す。
    /// </para>
    /// </remarks>
    /// <param name="link">親と子を結ぶ手（親のコレクションと子の親参照の両方）</param>
    /// <param name="childGoneSql">他者が子の行を消す SQL</param>
    /// <param name="edit">親と子の code を新しい値へ変える手</param>
    /// <param name="parentGoneSql">他者が親の行を消す SQL（消さない水準は null）</param>
    /// <param name="interceptor">試行の間に親の行を消す割り込み（保存の前に消す実装先は null）</param>
    /// <param name="hookLog">Save フックの呼び出しの記録（フックを登録しない水準は空のまま）</param>
    /// <param name="deleted">同じ保存で削除する別の親の行とそのキー（削除しない水準は null）</param>
    private async Task<IReadOnlyList<string>> OwnWriteChildGoneAsync<
        TParent,
        TParentKey,
        TChild,
        TChildKey
    >(
        IRemoteRepository<TParent, TParentKey> parents,
        IRemoteRepository<TChild, TChildKey> children,
        TParent parentSeed,
        TChild childSeed,
        TParentKey parentKey,
        TChildKey childKey,
        Action<TParent, TChild> link,
        string childGoneSql,
        Action<TParent, TChild> edit,
        Func<TParent, byte[]?> version,
        OwnWritePath path,
        string? parentGoneSql,
        DeleteBeforeSecondAttempt? interceptor,
        List<string> hookLog,
        (TParent Seed, TParentKey Key)? deleted
    )
        where TParent : EntityBaseCore, new()
        where TChild : EntityBaseCore, new()
    {
        await parents.InsertAsync(parentSeed, Ct);
        await children.InsertAsync(childSeed, Ct);

        var parent = (await parents.GetByIdAsync(parentKey, Ct))!;
        var child = (await children.GetByIdAsync(childKey, Ct))!;

        // 外部キーとナビゲーションを食い違わせない（親のコレクションと子の親参照の両方で結ぶ）
        link(parent, child);

        TParent? removed = null;

        if (deleted is { } other)
        {
            await parents.InsertAsync(other.Seed, Ct);
            removed = (await parents.GetByIdAsync(other.Key, Ct))!;
            removed.MarkRemoved();
        }

        await _fixture.ExecuteAsync(childGoneSql, Ct);

        if (parentGoneSql is not null && interceptor is null)
        {
            await _fixture.ExecuteAsync(parentGoneSql, Ct);
        }

        edit(parent, child);

        void MarkUpdated()
        {
            parent.MarkUpdated();
            child.MarkUpdated();
        }

        Task<int> Save(bool insertWhenUpdateMissing) =>
            path == OwnWritePath.Update
                ? UpdateAsInt(parents.UpdateAsync(parent, ConcurrencyMode.Optimistic, Ct))
            : removed is not null
                ? CountOf(
                    parents.SaveAsync(
                        [parent, removed],
                        new SaveOptions
                        {
                            InsertWhenUpdateMissing = insertWhenUpdateMissing,
                            RequireAllOperations = true,
                        },
                        cancellationToken: Ct
                    )
                )
            : CountOf(
                parents.SaveAsync(
                    parent,
                    new SaveOptions { InsertWhenUpdateMissing = insertWhenUpdateMissing },
                    cancellationToken: Ct
                )
            );

        MarkUpdated();
        hookLog.Clear();
        interceptor?.Arm(_fixture.ConnectionString, parentGoneSql!);
        var outcome = await OutcomeAsync(() =>
            Save(path == OwnWritePath.GraphSaveInsertWhenMissing)
        );
        interceptor?.DisarmAndVerify();

        // フックの呼び出しは表ごとにまとめて比べる（QuickER 版は 1 行ずつ Before と After を呼び、EF Core 版は全部の行の Before の
        // 後に After を呼ぶ）
        List<string> lines =
        [
            outcome,
            .. hookLog.OrderBy(line => line.Split(' ')[1], StringComparer.Ordinal),
            .. await OwnWriteStateAsync(version(parent)),
        ];

        if (outcome.StartsWith("rows=", StringComparison.Ordinal) && outcome != "rows=0")
        {
            MarkUpdated();
            lines.Add($"again {await OutcomeAsync(() => Save(insertWhenUpdateMissing: false))}");
            lines.AddRange(await OwnWriteStateAsync(version(parent)));
        }

        return lines;
    }

    /// <summary>
    /// 保存先の tags・tag_links・stamps・markers・manuals・manual_pages の行と、手元の版（無ければ null）がどれかの保存先の行の
    /// 版と同じか（どの表も行があるときだけ並べる）
    /// </summary>
    private async Task<IReadOnlyList<string>> OwnWriteStateAsync(byte[]? localVersion)
    {
        await using var provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .BuildServiceProvider();
        var tags = await provider.GetRequiredService<ITagRepository>().GetAllAsync(Ct);
        var tagLinks = await provider.GetRequiredService<ITagLinkRepository>().GetAllAsync(Ct);
        var stamps = await provider.GetRequiredService<IStampRepository>().GetAllAsync(Ct);
        var markers = await provider.GetRequiredService<IMarkerRepository>().GetAllAsync(Ct);
        var manuals = await provider.GetRequiredService<IManualRepository>().GetAllAsync(Ct);
        var bodies = await ManualBodiesAsync();
        var manualPages = await provider
            .GetRequiredService<IManualPageRepository>()
            .GetAllAsync(Ct);
        var storedVersions = tags.Select(tag => tag.RowVer.Value)
            .Concat(stamps.Select(stamp => stamp.RowVer.Value))
            .ToList();

        return
        [
            localVersion is null
                ? "version-matches-store=n/a"
                : $"version-matches-store={storedVersions.Any(stored => stored.SequenceEqual(localVersion))}",
            .. tags.OrderBy(tag => tag.TagId.Value)
                .Select(tag => $"tags/{tag.TagId.Value} code={tag.Code.Value}"),
            .. tagLinks
                .OrderBy(link => link.LinkId.Value)
                .Select(link => $"tag_links/{link.LinkId.Value} tag_code={link.TagCode?.Value}"),
            .. stamps
                .OrderBy(stamp => stamp.StampId.Value)
                .Select(stamp => $"stamps/{stamp.StampId.Value}"),
            .. markers
                .OrderBy(marker => marker.MarkerId.Value)
                .Select(marker => $"markers/{marker.MarkerId.Value}"),
            .. manuals
                .OrderBy(manual => manual.ManualId.Value)
                .Select(manual =>
                    $"manuals/{manual.ManualId.Value} code={manual.Code.Value} body={bodies[manual.ManualId.Value]}"
                ),
            .. manualPages
                .OrderBy(page => page.PageId.Value)
                .Select(page =>
                    $"manual_pages/{page.PageId.Value} manual_code={page.ManualCode?.Value}"
                ),
        ];
    }

    /// <summary>保存先の manuals の除外する列 <c>body</c>（16 進。NULL は <c>null</c>）をキーごとに読む（Repository は値を返さない）</summary>
    private async Task<IReadOnlyDictionary<int, string>> ManualBodiesAsync()
    {
        await using var connection = new SqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("SELECT manual_id, body FROM manuals", connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var bodies = new Dictionary<int, string>();

        while (await reader.ReadAsync(Ct))
        {
            bodies.Add(
                reader.GetInt32(0),
                reader.IsDBNull(1) ? "null" : Convert.ToHexString((byte[])reader[1])
            );
        }

        return bodies;
    }

    /// <summary>tags・tag_links・manuals・manual_pages の Save フックの呼び出し（Before・After と操作）を記録する</summary>
    private sealed class RecordOwnWriteHooks(List<string> log)
        : ISaveHook<TagEntity>,
            ISaveHook<TagLinkEntity>,
            ISaveHook<ManualEntity>,
            ISaveHook<ManualPageEntity>
    {
        public Task<SaveHookDecision> BeforeSaveAsync(
            TagEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Before("tags", operation);

        public Task<SaveHookDecision> BeforeSaveAsync(
            TagLinkEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Before("tag_links", operation);

        public Task<SaveHookDecision> BeforeSaveAsync(
            ManualEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Before("manuals", operation);

        public Task<SaveHookDecision> BeforeSaveAsync(
            ManualPageEntity entity,
            SaveOperation operation,
            CancellationToken cancellationToken = default
        ) => Before("manual_pages", operation);

        public Task AfterSaveAsync(
            TagEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => After("tags", operation);

        public Task AfterSaveAsync(
            TagLinkEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => After("tag_links", operation);

        public Task AfterSaveAsync(
            ManualEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => After("manuals", operation);

        public Task AfterSaveAsync(
            ManualPageEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => After("manual_pages", operation);

        private Task<SaveHookDecision> Before(string table, SaveOperation operation)
        {
            log.Add($"before {table} {operation}");
            return Task.FromResult(SaveHookDecision.Proceed);
        }

        private Task After(string table, SaveOperation operation)
        {
            log.Add($"after {table} {operation}");
            return Task.CompletedTask;
        }
    }

    /// <summary>保存の 2 回目の試行（2 つめのトランザクション）の最初の文の前に、ほかの接続で行を消す</summary>
    /// <remarks>
    /// インスタンスは 1 つを使い回し、使う前に <see cref="Arm"/> で状態を入れ直す（<see cref="MissThenDelete"/> と同じ理由）。
    /// トランザクションの外の文（競合の分類が巻き戻しの後に保存先を読む文など）は試行に数えない。
    /// </remarks>
    private sealed class DeleteBeforeSecondAttempt : DbCommandInterceptor
    {
        public static readonly DeleteBeforeSecondAttempt Instance = new();

        private string? _connectionString;
        private string? _sql;
        private DbTransaction? _firstAttempt;
        private int _interruptions;
        private int _deletedRows;

        /// <summary>行を消す接続と SQL を入れ、数え直す</summary>
        public void Arm(string connectionString, string sql)
        {
            _connectionString = connectionString;
            _sql = sql;
            _firstAttempt = null;
            _interruptions = 0;
            _deletedRows = 0;
        }

        /// <summary>割り込みを止め、2 回目の試行の前に 1 回だけ割り込んで行を 1 つ消したことを確かめる</summary>
        public void DisarmAndVerify()
        {
            _sql = null;
            _firstAttempt = null;
            (_interruptions, _deletedRows)
                .Should()
                .Be((1, 1), "2 回目の試行の最初の文の前に 1 回だけ割り込み、行 1 つを消す");
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            await InterruptAsync(command, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            await InterruptAsync(command, cancellationToken);
            return result;
        }

        private async Task InterruptAsync(DbCommand command, CancellationToken cancellationToken)
        {
            if (_sql is null || command.Transaction is not { } transaction)
            {
                return;
            }

            _firstAttempt ??= transaction;

            if (ReferenceEquals(_firstAttempt, transaction) || _interruptions > 0)
            {
                return;
            }

            _interruptions++;
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var delete = new SqlCommand(_sql, connection);
            _deletedRows = await delete.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
