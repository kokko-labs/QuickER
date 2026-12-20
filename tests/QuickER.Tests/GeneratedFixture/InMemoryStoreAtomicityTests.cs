using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// インメモリストアの「保存単位の原子性」を、リポジトリ経由では作れない境界条件で直接検証する
/// </summary>
/// <remarks>
/// <para>
/// 検証対象は 2 つ。(1) <c>ExecuteDeleteAsync</c> が途中で例外になったときにストアが 1 行も変わらないこと
/// （循環カスケードの <see cref="NotSupportedException"/> は走査の<b>途中</b>で投げられるため、staging を使わない
/// 実装では先に削除した子が残る＝実 DB のロールバックと乖離する）。(2) <c>Publish</c> が「更新として開始した行が
/// その間に削除されていた」場合に staged スナップショットを適用せず、<c>SaveConflictException</c>
/// （<see cref="SaveConflictReason.NotFound"/>）で失敗を述べること（実 DB の UPDATE は対象行が無ければ 0 行更新
/// ＝黙って捨てると「保存できた」と報告しながら行が無い状態になる）。staged 側が削除なら、行が既に無いのは
/// 実 DB と同じく no-op なので競合にしない。
/// </para>
/// <para>
/// 循環カスケードを持つ図は固定フィクスチャに無いため、生成された <c>EntityBase</c> ／
/// <c>NavigationReferenceAttribute</c> の上にテスト専用のエンティティ型を組み立てて再現する
/// （メタデータはリフレクション駆動なので、生成エンティティと同じ経路で扱われる）。
/// </para>
/// </remarks>
public sealed class InMemoryStoreAtomicityTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 循環カスケードで <c>ExecuteDeleteAsync</c> が中断しても、先行して削除された子ごとストアは不変（全か無か）
    /// </summary>
    [Fact(
        DisplayName = "[InMemory/Atomicity] ExecuteDelete: 循環カスケードの中断でストアは 1 行も変わらない"
    )]
    public async Task ExecuteDelete_CyclicCascade_LeavesStoreUntouched()
    {
        var store = new InMemoryDataStore();
        store.Put(new CascadeRootEntity { Id = 1 });
        store.Put(new CascadeLeafEntity { Id = 10, RootId = 1 });

        // 前提: 葉への カスケード が先・自己参照（循環）が後。この順序でこそ「先に削除が成功してから中断する」経路になる
        EntitySaveMetadata
            .For(typeof(CascadeRootEntity))
            .CascadeNavigations.Select(navigation => navigation.ChildType)
            .Should()
            .Equal([typeof(CascadeLeafEntity), typeof(CascadeRootEntity)]);

        var query = new SqlQuery<CascadeRootEntity>(
            new InMemoryQueryExecutor<CascadeRootEntity>(store)
        );

        var act = async () => await query.ExecuteDeleteAsync(cascadeDelete: true, Ct);
        await act.Should().ThrowAsync<NotSupportedException>();

        store
            .Snapshot<CascadeLeafEntity>()
            .Should()
            .ContainSingle("中断した削除は葉の削除ごと巻き戻る（部分適用を残さない）");
        store.Snapshot<CascadeRootEntity>().Should().ContainSingle();
    }

    /// <summary>
    /// 更新として開始した行がその間に削除されていた場合、<c>Publish</c> は staged スナップショットを適用せず
    /// <c>SaveConflictException</c>（<see cref="SaveConflictReason.NotFound"/>）で失敗する（復活させないのは
    /// 実 DB の UPDATE と同じだが、黙って捨てると「保存できた」と報告しながら行が無い状態になる）
    /// </summary>
    [Fact(
        DisplayName = "[InMemory/Atomicity] Publish: 削除された行への staged 更新は NotFound の競合になる"
    )]
    public void Publish_RowDeletedMeanwhile_ThrowsNotFound()
    {
        var store = new InMemoryDataStore();
        store.Put(new CustomerEntity { CustomerId = 1, Name = "Alice" });

        // 保存が「更新として」この行に触れる＝ベースラインを捕捉して staged 更新を積む
        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Put(new CustomerEntity { CustomerId = 1, Name = "Bob" });
                return 0;
            },
            staging
        );

        // 保存フックの After が走っている間に、別の書き手が同じ行を削除した
        store.Remove(typeof(CustomerEntity), 1).Should().BeTrue();

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic);

        act.Should()
            .Throw<SaveConflictException>("消えた行への更新は実 DB の UPDATE 0 行と同じ扱いになる")
            .Which.Reason.Should()
            .Be(SaveConflictReason.NotFound);

        store.Snapshot<CustomerEntity>().Should().BeEmpty("削除された行は staged 更新で復活しない");
    }

    /// <summary>
    /// 対照: staged 側が「削除」なら、行がその間に消えていても競合にしない（既に無い行の削除は実 DB でも no-op）。
    /// 全件必須の保存では、行を消さなかった削除を <see cref="SaveConflictReason.NotFound"/> にする
    /// </summary>
    [Theory(
        DisplayName = "[InMemory/Atomicity] Publish: 削除された行への staged 削除は全件必須のときだけ NotFound"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public void Publish_StagedDeleteOfRowDeletedMeanwhile_IsNoOpUnlessAllRequired(
        bool requireAllOperations
    )
    {
        var store = new InMemoryDataStore();
        store.Put(new CustomerEntity { CustomerId = 1, Name = "Alice" });

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Remove(typeof(CustomerEntity), 1);
                return 0;
            },
            staging
        );

        store.Remove(typeof(CustomerEntity), 1).Should().BeTrue();

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic, requireAllOperations);

        if (requireAllOperations)
        {
            act.Should()
                .Throw<SaveConflictException>()
                .Which.Reason.Should()
                .Be(SaveConflictReason.NotFound, "全件必須の保存は行を消さなかった削除を断る");
        }
        else
        {
            act.Should().NotThrow("削除したい行が既に無いのは矛盾ではない");
        }

        store.Snapshot<CustomerEntity>().Should().BeEmpty();
    }

    /// <summary>
    /// 版を持つ型でも「更新として開始した行が消えていた」は <see cref="SaveConflictReason.NotFound"/>
    /// </summary>
    /// <remarks>
    /// 存否の判定は版の比較より先に行う（無くなった行に対して版を比べても何も言えない）。旧実装は版比較が先だったため、
    /// 版を持つ型では「行が消えている」事実に到達せず <see cref="SaveConflictReason.Modified"/> を返していた
    /// ＝呼び出し側が再取得しても行が無く、再試行の指示が空振りする。
    /// </remarks>
    [Fact(
        DisplayName = "[InMemory/Atomicity] Publish: 版あり型でも削除された行への staged 更新は NotFound"
    )]
    public void Publish_VersionedRowDeletedMeanwhile_ThrowsNotFound()
    {
        var store = new InMemoryDataStore();
        store.Put(new VersionedRowEntity { Id = 1, Name = "Alice" });

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Put(new VersionedRowEntity { Id = 1, Name = "Bob" });
                return 0;
            },
            staging
        );

        store.Remove(typeof(VersionedRowEntity), 1).Should().BeTrue();

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic);

        act.Should()
            .Throw<SaveConflictException>()
            .Which.Reason.Should()
            .Be(
                SaveConflictReason.NotFound,
                "版の有無に関わらず、消えた行への更新は「変更された」ではなく「無くなった」"
            );

        store.Snapshot<VersionedRowEntity>().Should().BeEmpty();
    }

    /// <summary>
    /// 版を持つ型でも、staged 側が「削除」なら行が既に消えていることは競合にしない（実 DB でも no-op）
    /// </summary>
    /// <remarks>
    /// 旧実装では版比較が先に成立してしまい、版を持つ型に限ってこの黙認が効かず
    /// <see cref="SaveConflictReason.Modified"/> になっていた。
    /// </remarks>
    [Theory(
        DisplayName = "[InMemory/Atomicity] Publish: 版あり型でも削除された行への staged 削除は全件必須のときだけ NotFound"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public void Publish_VersionedStagedDeleteOfRowDeletedMeanwhile_IsNoOpUnlessAllRequired(
        bool requireAllOperations
    )
    {
        var store = new InMemoryDataStore();
        store.Put(new VersionedRowEntity { Id = 1, Name = "Alice" });

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Remove(typeof(VersionedRowEntity), 1);
                return 0;
            },
            staging
        );

        store.Remove(typeof(VersionedRowEntity), 1).Should().BeTrue();

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic, requireAllOperations);

        if (requireAllOperations)
        {
            act.Should()
                .Throw<SaveConflictException>()
                .Which.Reason.Should()
                .Be(
                    SaveConflictReason.NotFound,
                    "全件必須の保存は版の有無に依らず行を消さなかった削除を断る"
                );
        }
        else
        {
            act.Should().NotThrow("削除したい行が既に無いのは版があっても矛盾ではない");
        }

        store.Snapshot<VersionedRowEntity>().Should().BeEmpty();
    }

    /// <summary>
    /// 対照: 行が「残っていて」他者に更新されていた場合は、版を持つ型では
    /// <see cref="SaveConflictReason.Modified"/>（存否判定を先にしても版検証は失われない）
    /// </summary>
    [Fact(
        DisplayName = "[InMemory/Atomicity] Publish: 版あり型で残っている行の他者更新は Modified"
    )]
    public void Publish_VersionedRowUpdatedMeanwhile_ThrowsModified()
    {
        var store = new InMemoryDataStore();
        store.Put(new VersionedRowEntity { Id = 1, Name = "Alice" });

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Put(new VersionedRowEntity { Id = 1, Name = "Bob" });
                return 0;
            },
            staging
        );

        store.Put(new VersionedRowEntity { Id = 1, Name = "Carol" });

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic);

        act.Should()
            .Throw<SaveConflictException>()
            .Which.Reason.Should()
            .Be(SaveConflictReason.Modified);
    }

    /// <summary>
    /// 対照: 行が削除ではなく「更新」されていた場合は後勝ちで staged スナップショットが適用される
    /// （版を持たない型の契約は last-write-wins のまま）
    /// </summary>
    [Fact(DisplayName = "[InMemory/Atomicity] Publish: 他者の更新は後勝ちで上書きされる")]
    public void Publish_RowUpdatedMeanwhile_StillWins()
    {
        var store = new InMemoryDataStore();
        store.Put(new CustomerEntity { CustomerId = 1, Name = "Alice" });

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Put(new CustomerEntity { CustomerId = 1, Name = "Bob" });
                return 0;
            },
            staging
        );

        store.Put(new CustomerEntity { CustomerId = 1, Name = "Carol" });

        store.Publish(staging, ConcurrencyMode.Optimistic);

        store.Snapshot<CustomerEntity>().Should().ContainSingle().Which.Name.Should().Be("Bob");
    }

    /// <summary>
    /// 削除と同じ一意な値の挿入を 1 つの保存で行い、<c>Publish</c> の前に別の書き手がキー 1 に行を書いたときの結果
    /// </summary>
    /// <remarks>
    /// <para>
    /// 保存はキー 1 の削除とキー 2 の挿入（一意な値 <c>A</c>）を積む。<paramref name="startsWithRow"/> は削除を積んだ時点に
    /// キー 1 の行があったか、<paramref name="meanwhile"/> は Write と Publish の間に別の書き手がキー 1 へ書いた行の一意な値
    /// （<c>none</c>＝書かない・<c>same</c>＝保存の挿入と同じ <c>A</c>・<c>other</c>＝別の <c>B</c>。行があれば更新・無ければ挿入）、
    /// <paramref name="versioned"/> は型が版の列を持つか。
    /// </para>
    /// <para>
    /// 一意制約の検査が見る「公開した後の行」と、公開が実際に消す行は同じ判定で決まる。削除を積んだ時点に行が無ければ、
    /// 公開は別の書き手の行を消さない（実 DB の DELETE はその時点で 0 行に当たる）ので、一意制約の検査もその行を残して
    /// 数え、同じ値のキー 2 の挿入を断る。検査だけがその行を消して数えると、検査を通ったまま同じ一意な値の行が 2 つ残る。
    /// 別の値の行なら、検査を通り、公開はその行を残してキー 2 を足す（公開だけがその行を消すと、別の書き手の行が黙って消える）。
    /// 削除を積んだ時点に行があれば、版の無い型は後勝ちで消し（挿入は通る）、版のある型は Optimistic で
    /// <see cref="SaveConflictReason.Modified"/> になる。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "[InMemory/Atomicity] Publish: 削除と一意な値の挿入の間の割り込み")]
    [InlineData(false, "none", false)]
    [InlineData(false, "none", true)]
    [InlineData(false, "same", false)]
    [InlineData(false, "same", true)]
    [InlineData(false, "other", false)]
    [InlineData(false, "other", true)]
    [InlineData(true, "none", false)]
    [InlineData(true, "none", true)]
    [InlineData(true, "same", false)]
    [InlineData(true, "same", true)]
    [InlineData(true, "other", false)]
    [InlineData(true, "other", true)]
    public void Publish_DeleteAndUniqueInsert_WithWriteMeanwhile(
        bool startsWithRow,
        string meanwhile,
        bool versioned
    )
    {
        var store = new InMemoryDataStore();
        var entityType = versioned ? typeof(VersionedUniqueCodeEntity) : typeof(UniqueCodeEntity);

        if (startsWithRow)
        {
            store.Put(NewUniqueCodeRow(versioned, 1, "A"));
        }

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                scope.Remove(entityType, 1);
                scope.Put(NewUniqueCodeRow(versioned, 2, "A"));
                return 0;
            },
            staging
        );

        if (meanwhile != "none")
        {
            store.Put(NewUniqueCodeRow(versioned, 1, meanwhile == "same" ? "A" : "B"));
        }

        var act = () => store.Publish(staging, ConcurrencyMode.Optimistic);

        if (meanwhile == "same" && !startsWithRow)
        {
            act.Should()
                .Throw<InvalidOperationException>(
                    "削除が消さない別の書き手の行が一意な値 A を持ったまま残る"
                )
                .WithMessage("*UNIQUE constraint*");
            UniqueCodeKeys(store, versioned).Should().Equal([1], "断った保存はストアを変えない");
        }
        else if (meanwhile == "other" && !startsWithRow)
        {
            act.Should().NotThrow("取り込み時に行が無かった削除は別の書き手の行を消さない");
            UniqueCodeKeys(store, versioned).Should().Equal([1, 2]);
        }
        else if (meanwhile != "none" && versioned)
        {
            act.Should()
                .Throw<SaveConflictException>()
                .Which.Reason.Should()
                .Be(SaveConflictReason.Modified);
            UniqueCodeKeys(store, versioned).Should().Equal([1]);
        }
        else
        {
            act.Should().NotThrow();
            UniqueCodeKeys(store, versioned).Should().Equal([2]);
        }
    }

    /// <summary>Write と Publish の間に別の書き手が同じ行へ書いたときに、保存が書く列と残す列</summary>
    /// <remarks>
    /// <para>
    /// 保存の形 <paramref name="shape"/> は 3 つ。<c>delete-reinsert</c>＝キー 1 を消して同じキーの新しい行を入れる
    /// （実 DB では DELETE の後の INSERT）。<c>update-carrying-blob</c>＝blob を読まずに取った行を更新する
    /// （除外した無制限バイナリ列を書かない UPDATE。ストアは列を前の行から写して持つ）。
    /// <c>blob-write-and-unique-insert</c>＝行 1 の blob だけを書き（After のフックの <c>WriteColumnValue</c> と同じ列だけの
    /// ステージ）、行 1 の名前と同じ一意な値の新しい行 2 を入れる（行 1 の名前が公開の時点で変わっていれば一意制約は通る）。
    /// 別の書き手の手 <paramref name="meanwhile"/> は、<c>none</c>・<c>delete</c>（行を消す）・<c>name</c>（保存も書く列）・
    /// <c>blob</c>（更新の形が書かない除外列）。版のある型は ForceOverwrite、版の無い型は Optimistic で公開する
    /// （どちらも後勝ちで、列ごとの扱いを見る。版のある型の Optimistic は前からの Modified の判定のまま）。
    /// </para>
    /// <para>
    /// 消して入れ直す保存は、別の書き手が先に行を消していても、削除が 0 行に当たって挿入が新しい行を書く（全件必須なら
    /// 削除の NotFound）。更新の形は、行が消えていれば NotFound（全件必須に依らない）。行があれば、保存が書いた列は保存の値、
    /// 書かなかった除外列は公開の時点のストアの値になる（保存の取り込みの時点の値へ戻すと、別の書き手の blob を消す）。
    /// blob だけを書いた行も、行が消えていれば NotFound、ほかの列は公開の時点の値で、一意制約の検査もその値で判定する。
    /// </para>
    /// </remarks>
    [Theory(DisplayName = "[InMemory/Atomicity] Publish: 割り込みの書き込みと保存が書く列")]
    [MemberData(nameof(WriteMeanwhileCases))]
    public void Publish_WriteMeanwhile_KeepsColumnsTheSaveDidNotWrite(
        string shape,
        string meanwhile,
        bool versioned,
        bool requireAll
    )
    {
        var store = new InMemoryDataStore();
        var entityType = versioned ? typeof(VersionedBlobRowEntity) : typeof(BlobRowEntity);
        store.Put(NewBlobRow(versioned, "stored", [1]));

        var staging = new InMemorySaveStaging();
        store.Write(
            scope =>
            {
                if (shape == "delete-reinsert")
                {
                    scope.Remove(entityType, 1);
                    scope.Insert(NewBlobRow(versioned, "new", [9]));
                }
                else if (shape == "blob-write-and-unique-insert")
                {
                    // 行 1 の名前と同じ一意な値を持つ新しい行（行 1 の名前が公開の時点で変わっていれば通る）
                    scope.Insert(NewBlobRow(versioned, "stored", null, id: 2));
                }
                else
                {
                    // blob を読まずに取った行（除外列は未取得の null）
                    scope.Put(NewBlobRow(versioned, "mine", null));
                }

                return 0;
            },
            staging
        );

        if (shape == "blob-write-and-unique-insert")
        {
            // After のフックの blob の書き込み（WriteColumnValue）と同じステージ：行の写しと、書いた列だけの集合
            var stored = store.RawSnapshotUnlocked(entityType).Single(row => BlobRowId(row) == 1);
            staging.CaptureBase(entityType, 1, stored);
            var written = InMemoryDataStore.CopyRow<EntityBaseCore>(
                stored,
                includeUnboundedBinary: true
            );
            var blobColumn = entityType.GetProperty(nameof(BlobRowEntity.Blob))!;
            blobColumn.SetValue(written, new byte[] { 9 });
            staging.StageColumns(entityType, 1, written, [blobColumn]);
        }

        switch (meanwhile)
        {
            case "delete":
                store.Remove(entityType, 1);
                break;
            case "name":
                store.Put(NewBlobRow(versioned, "theirs", null));
                break;
            case "blob":
                store.Put(NewBlobRow(versioned, "stored", [7]));
                break;
        }

        var mode = versioned ? ConcurrencyMode.ForceOverwrite : ConcurrencyMode.Optimistic;
        var act = () => store.Publish(staging, mode, requireAll);

        if (meanwhile == "delete" && (shape != "delete-reinsert" || requireAll))
        {
            act.Should()
                .Throw<SaveConflictException>()
                .Which.Reason.Should()
                .Be(SaveConflictReason.NotFound);
            BlobRow(store, versioned).Should().BeNull("断った保存は行を復活させない");
            BlobRow(store, versioned, id: 2).Should().BeNull("断った保存は新しい行も書かない");
            return;
        }

        if (shape == "blob-write-and-unique-insert" && meanwhile != "name")
        {
            act.Should()
                .Throw<InvalidOperationException>("行 1 は公開の時点でも同じ名前を持つ")
                .WithMessage("*UNIQUE constraint*");
            BlobRow(store, versioned, id: 2).Should().BeNull("断った保存はストアを変えない");
            BlobRow(store, versioned)!.Value.Blob.Should().Equal(meanwhile == "blob" ? [7] : [1]);
            return;
        }

        act.Should().NotThrow();
        var (name, blob) = BlobRow(store, versioned)!.Value;

        if (shape == "delete-reinsert")
        {
            name.Should().Be("new", "入れ直した行はどの割り込みの後も新しい行として残る");
            blob.Should().Equal([9]);
            return;
        }

        if (shape == "blob-write-and-unique-insert")
        {
            name.Should()
                .Be("theirs", "blob だけを書いた行のほかの列は、公開の時点のストアの値のまま");
            blob.Should().Equal([9], "保存が書いた blob は保存の値");
            BlobRow(store, versioned, id: 2)!
                .Value.Name.Should()
                .Be("stored", "一意制約の検査も、公開が残す行の名前で判定する");
            return;
        }

        name.Should().Be("mine", "保存が書いた列は、割り込みの書き手が書いていても保存の値");
        blob.Should()
            .Equal(
                meanwhile == "blob" ? [7] : [1],
                "保存が書かない除外列は、公開の時点のストアの値のまま"
            );
    }

    /// <summary><see cref="Publish_WriteMeanwhile_KeepsColumnsTheSaveDidNotWrite"/> の行（保存の形 × 割り込みの手 × 版 × 全件必須の全積）</summary>
    public static TheoryData<string, string, bool, bool> WriteMeanwhileCases()
    {
        var data = new TheoryData<string, string, bool, bool>();

        foreach (
            var shape in new[]
            {
                "delete-reinsert",
                "update-carrying-blob",
                "blob-write-and-unique-insert",
            }
        )
        {
            foreach (var meanwhile in new[] { "none", "delete", "name", "blob" })
            {
                foreach (var versioned in new[] { false, true })
                {
                    foreach (var requireAll in new[] { false, true })
                    {
                        data.Add(shape, meanwhile, versioned, requireAll);
                    }
                }
            }
        }

        return data;
    }

    private static EntityBase NewBlobRow(bool versioned, string name, byte[]? blob, int id = 1) =>
        versioned
            ? new VersionedBlobRowEntity
            {
                Id = id,
                Name = name,
                Blob = blob,
            }
            : new BlobRowEntity
            {
                Id = id,
                Name = name,
                Blob = blob,
            };

    private static int BlobRowId(EntityBaseCore row) =>
        row switch
        {
            BlobRowEntity blobRow => blobRow.Id,
            VersionedBlobRowEntity blobRow => blobRow.Id,
            _ => throw new ArgumentException(row.GetType().Name),
        };

    private static (string Name, byte[]? Blob)? BlobRow(
        InMemoryDataStore store,
        bool versioned,
        int id = 1
    )
    {
        var raw = store
            .RawSnapshotUnlocked(versioned ? typeof(VersionedBlobRowEntity) : typeof(BlobRowEntity))
            .SingleOrDefault(row => BlobRowId(row) == id);

        return raw switch
        {
            BlobRowEntity row => (row.Name, row.Blob),
            VersionedBlobRowEntity row => (row.Name, row.Blob),
            _ => null,
        };
    }

    private static EntityBase NewUniqueCodeRow(bool versioned, int id, string code) =>
        versioned
            ? new VersionedUniqueCodeEntity { Id = id, Code = code }
            : new UniqueCodeEntity { Id = id, Code = code };

    private static int[] UniqueCodeKeys(InMemoryDataStore store, bool versioned) =>
        versioned
            ? [.. store.Snapshot<VersionedUniqueCodeEntity>().Select(row => row.Id).Order()]
            : [.. store.Snapshot<UniqueCodeEntity>().Select(row => row.Id).Order()];
}

/// <summary>一意制約（<c>Code</c>）を持つテスト専用型。<c>Publish</c> の一意制約の検査と削除の適用の一致を見るために使う</summary>
[Table("unique_codes")]
[UniqueConstraint("Code", Name = "UQ_unique_codes_code")]
public sealed class UniqueCodeEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>一意な値の列</summary>
    [Column("Code")]
    public string Code { get; set; } = string.Empty;
}

/// <summary>一意制約（<c>Code</c>）と版列を持つテスト専用型</summary>
[Table("versioned_unique_codes")]
[UniqueConstraint("Code", Name = "UQ_versioned_unique_codes_code")]
public sealed class VersionedUniqueCodeEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>一意な値の列</summary>
    [Column("Code")]
    public string Code { get; set; } = string.Empty;

    /// <summary>版列（ストアが単調増加の擬似版を書き込む）</summary>
    [Column("RowVer")]
    [StoreGeneratedColumn]
    public byte[]? RowVer { get; set; }
}

/// <summary>
/// 循環カスケード再現用のルート型。葉への カスケード（削除できる）と自己参照のカスケード（固定走査では表現できず
/// <see cref="NotSupportedException"/> になる）をこの順で宣言する
/// </summary>
[Table("cascade_roots")]
public sealed class CascadeRootEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>葉の子コレクション（カスケード削除の対象・先に走査される）</summary>
    [NavigationReference("cascade_roots", "Id", "cascade_leaves", "RootId", true, true, false)]
    public ICollection<CascadeLeafEntity> Leaves { get; set; } = new List<CascadeLeafEntity>();

    /// <summary>自分自身への子コレクション＝循環カスケード（走査が到達した時点で中断する）</summary>
    [NavigationReference("cascade_roots", "Id", "cascade_roots", "ParentId", true, true, false)]
    public ICollection<CascadeRootEntity> Children { get; set; } = new List<CascadeRootEntity>();

    /// <summary>自己参照 FK 列</summary>
    [Column("ParentId")]
    public int? ParentId { get; set; }
}

/// <summary>
/// 版列（rowversion 相当）を持つテスト専用型。<c>InMemoryFixture</c> の図には版列が無いため、
/// <c>Publish</c> の「版あり／版なし」の 4 象限を同じストア型のまま並べるために用意する
/// </summary>
/// <remarks>
/// 版列の判定は <c>EntitySaveMetadata</c> がリフレクションで <c>[StoreGeneratedColumn]</c> を読むだけなので、
/// 生成エンティティとまったく同じ経路で「版を持つ型」として扱われる。
/// </remarks>
[Table("versioned_rows")]
public sealed class VersionedRowEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>任意の値列（更新の有無を観測するために使う）</summary>
    [Column("Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>版列（DB 採番相当＝ストアが単調増加の擬似版を書き込む）</summary>
    [Column("RowVer")]
    [StoreGeneratedColumn]
    public byte[]? RowVer { get; set; }
}

/// <summary>除外した無制限バイナリ列（<c>Blob</c>）を持つテスト専用型。保存が書かない列を公開が残すかを見るために使う</summary>
[Table("blob_rows")]
[UniqueConstraint("Name", Name = "UQ_blob_rows_name")]
public sealed class BlobRowEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>保存が書く値列</summary>
    [Column("Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>除外した無制限バイナリ列（null と空配列は未取得）</summary>
    [Column("Blob")]
    [UnboundedBinaryColumn]
    public byte[]? Blob { get; set; }
}

/// <summary>除外した無制限バイナリ列と版列を持つテスト専用型</summary>
[Table("versioned_blob_rows")]
[UniqueConstraint("Name", Name = "UQ_versioned_blob_rows_name")]
public sealed class VersionedBlobRowEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>保存が書く値列</summary>
    [Column("Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>除外した無制限バイナリ列（null と空配列は未取得）</summary>
    [Column("Blob")]
    [UnboundedBinaryColumn]
    public byte[]? Blob { get; set; }

    /// <summary>版列（ストアが単調増加の擬似版を書き込む）</summary>
    [Column("RowVer")]
    [StoreGeneratedColumn]
    public byte[]? RowVer { get; set; }
}

/// <summary>循環カスケード再現用の葉型（削除自体は成功する側）</summary>
[Table("cascade_leaves")]
public sealed class CascadeLeafEntity : EntityBase
{
    /// <summary>主キー</summary>
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    /// <summary>親への FK 列</summary>
    [Column("RootId")]
    public int RootId { get; set; }
}
