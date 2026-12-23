using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 自分自身を指す行の直接の <c>UpdateAsync</c>・<c>InsertAsync</c> × 行バージョン（SQL Server の系統）。版の照合と
/// ForceOverwrite のやり直しを通っても、外部キーのとおりに書き、手元のナビゲーションを変えず、新しい版を手元へ渡す
/// </summary>
/// <remarks>
/// 軸は 3 つ：表（<see cref="SelfReferenceTable"/>）× 書き方（<see cref="SelfReferenceWrite"/>）× 親参照に自分を置くか外部キーだけが
/// 自分か。版の無い形は SQLite の系統のシナリオ <c>self-reference-own-row-*</c> が持つ。<c>racks</c> の更新は、自分の代替キーを指す
/// <c>twin_code</c> を書いた後に指す行（<see cref="SelfReferenceTwin"/>）でも流す。列の形の全部の組は、版の無いシナリオ
/// <c>own-key-*</c> が持つ。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>自分の表への外部キーと版を持つ表</summary>
    private enum SelfReferenceTable
    {
        /// <summary><c>folders</c>：EF Core 版の更新は SaveChanges だけが書く</summary>
        Folders,

        /// <summary><c>racks</c>：代替キー（<c>code</c>）を持ち、EF Core 版の更新は代替キーを自分で書く経路を通る</summary>
        Racks,
    }

    /// <summary>書き方</summary>
    private enum SelfReferenceWrite
    {
        /// <summary><c>InsertAsync</c></summary>
        Insert,

        /// <summary><c>UpdateAsync</c>（Optimistic・読んだ版のまま）</summary>
        Update,

        /// <summary><c>UpdateAsync</c>（Optimistic・読んだ後に他者が版を進めた）</summary>
        UpdateStale,

        /// <summary><c>UpdateAsync</c>（ForceOverwrite・読んだ後に他者が版を進めた）</summary>
        UpdateStaleForceOverwrite,
    }

    /// <summary>自分の代替キー <c>R2</c> を指していた <c>twin_code</c> が、代替キーを <c>R9</c> へ変えた後に指す行</summary>
    private enum SelfReferenceTwin
    {
        /// <summary>自分（新しい <c>R9</c>）</summary>
        Self,

        /// <summary>行 1（<c>R1</c>）</summary>
        Other,

        /// <summary>どの行も指さない（NULL）</summary>
        Null,

        /// <summary>自分の古い値（<c>R2</c>）のまま。外部キーに合わない</summary>
        OldSelf,
    }

    /// <summary>自分自身を指す行の書き込みの 1 ケース</summary>
    /// <param name="Table">表</param>
    /// <param name="Write">書き方</param>
    /// <param name="Reference">親参照に自分を置き、外部キーは行 1 を指すか（偽なら親参照は空で、外部キーが自分）</param>
    /// <param name="Twin">自分の代替キーを指していた <c>twin_code</c> の、書いた後の行（null なら <c>twin_code</c> は使わない）</param>
    private sealed record SelfReferenceCase(
        SelfReferenceTable Table,
        SelfReferenceWrite Write,
        bool Reference,
        SelfReferenceTwin? Twin = null
    )
    {
        /// <summary>軸の全部の組</summary>
        public static IReadOnlyList<SelfReferenceCase> All { get; } =
        [
            .. from table in Enum.GetValues<SelfReferenceTable>()
            from write in Enum.GetValues<SelfReferenceWrite>()
            from reference in new[] { true, false }
            select new SelfReferenceCase(table, write, reference),
            .. from write in Enum.GetValues<SelfReferenceWrite>()
            where write != SelfReferenceWrite.Insert
            from twin in Enum.GetValues<SelfReferenceTwin>()
            select new SelfReferenceCase(SelfReferenceTable.Racks, write, Reference: false, twin),
        ];

        /// <summary>書いた後の <c>twin_code</c></summary>
        public string? TwinCode =>
            Twin switch
            {
                SelfReferenceTwin.Self => "R9",
                SelfReferenceTwin.Other => "R1",
                SelfReferenceTwin.OldSelf => "R2",
                _ => null,
            };

        /// <summary>ケースの名前</summary>
        public string Name =>
            $"self-reference-version-{Table}-{Write switch
            {
                SelfReferenceWrite.Insert => "insert",
                SelfReferenceWrite.Update => "update",
                SelfReferenceWrite.UpdateStale => "update-stale",
                _ => "update-stale-force-overwrite",
            }}-{(Reference ? "reference" : "key")}{Twin switch
            {
                null => "",
                SelfReferenceTwin.OldSelf => "-twin-to-old-self",
                { } twin => $"-twin-to-{twin}",
            }}".ToLowerInvariant();

        /// <summary>名前のケース（無ければ null）</summary>
        public static SelfReferenceCase? Find(string name) =>
            All.SingleOrDefault(selfReferenceCase => selfReferenceCase.Name == name);
    }

    /// <summary>自分自身を指す行のケースの基準の行</summary>
    private static string[] SelfReferenceExpectedLines(SelfReferenceCase selfReferenceCase)
    {
        var conflicted = selfReferenceCase.Write == SelfReferenceWrite.UpdateStale;
        var rejected = !conflicted && selfReferenceCase.Twin == SelfReferenceTwin.OldSelf;
        var overwrote = selfReferenceCase.Write == SelfReferenceWrite.UpdateStaleForceOverwrite;
        var parent = selfReferenceCase.Reference ? 1 : 2;
        var twinBefore = selfReferenceCase.Twin is null ? null : "R2";

        return
        [
            conflicted ? "throws SaveConflictException reason=Modified"
            : rejected ? "throws store-rejected"
            : "rows=1",
            $"caller parent_id={parent} parent={(selfReferenceCase.Reference ? "self" : "none")} children=1",
            $"version-matches-store={!conflicted && !(rejected && overwrote)}",
            Row(1, "R1", "seed", null, null),
            conflicted || rejected
                ? Row(2, "R2", conflicted || overwrote ? "other" : "seed", null, twinBefore)
                : Row(2, "R9", "written", parent, selfReferenceCase.TwinCode),
        ];

        string Row(int id, string code, string name, int? parentId, string? twinCode) =>
            selfReferenceCase.Table == SelfReferenceTable.Folders
                ? $"folders/{id} name={name} parent_id={parentId}"
                : $"racks/{id} name={name} parent_id={parentId} code={code} twin_code={twinCode}";
    }

    /// <summary>1 つのケースを空のスキーマから流す（<paramref name="remote"/> があれば、サーバーがその Repository のリモート）</summary>
    private async Task<IReadOnlyList<string>> SelfReferenceAsync(
        bool efCore,
        SelfReferenceCase selfReferenceCase,
        RemoteServer? remote = null
    )
    {
        if (remote is not null)
        {
            await _fixture.ResetSchemaAsync(Ct);
            await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        }

        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, [])
            : new CompanionHost(Build(efCore, withHooks: false), null);

        return selfReferenceCase.Table == SelfReferenceTable.Folders
            ? await SelfReferenceRowAsync(
                host.Client.GetRequiredService<IFolderRemoteRepository>(),
                id => new FolderEntity
                {
                    FolderId = FolderIdValue.Create(id),
                    Name = NameValue.Create("seed"),
                },
                id => FolderIdValue.Create(id),
                (folder, parentId, parent) =>
                {
                    folder.Name = NameValue.Create("written");
                    folder.ParentId = FolderIdValue.Create(parentId);
                    folder.Parent = parent;
                    folder.Folders.Add(
                        new FolderEntity
                        {
                            FolderId = FolderIdValue.Create(7),
                            Name = NameValue.Create("child"),
                        }
                    );
                },
                folder =>
                    $"parent_id={folder.ParentId?.Value} parent={ParentText(folder, folder.Parent)} children={CountText(folder.Folders)}",
                folder => folder.RowVer?.Value,
                "UPDATE folders SET name = N'other' WHERE folder_id = 2",
                selfReferenceCase
            )
            : await SelfReferenceRowAsync(
                host.Client.GetRequiredService<IRackRemoteRepository>(),
                id => new RackEntity
                {
                    RackId = RackIdValue.Create(id),
                    Code = CodeValue.Create($"R{id}"),
                    Name = NameValue.Create("seed"),
                    TwinCode =
                        id == 2 && selfReferenceCase.Twin is not null
                            ? CodeValue.Create("R2")
                            : null,
                },
                id => RackIdValue.Create(id),
                (rack, parentId, parent) =>
                {
                    rack.Code = CodeValue.Create("R9");
                    rack.Name = NameValue.Create("written");
                    rack.TwinCode = selfReferenceCase.TwinCode is { } twinCode
                        ? CodeValue.Create(twinCode)
                        : null;
                    rack.ParentId = RackIdValue.Create(parentId);
                    rack.Parent = parent;
                    rack.RacksByParent.Add(
                        new RackEntity
                        {
                            RackId = RackIdValue.Create(7),
                            Code = CodeValue.Create("R7"),
                            Name = NameValue.Create("child"),
                        }
                    );
                },
                rack =>
                    $"parent_id={rack.ParentId?.Value} parent={ParentText(rack, rack.Parent)} children={CountText(rack.RacksByParent)}",
                rack => rack.RowVer?.Value,
                "UPDATE racks SET name = N'other' WHERE rack_id = 2",
                selfReferenceCase
            );

        // 控えを戻し損ねると一覧が null になるので、例外でなく値の違いとして書く
        static string CountText<T>(ICollection<T>? children) =>
            children?.Count.ToString(CultureInfo.InvariantCulture) ?? "null";

        static string ParentText(object row, object? parent) =>
            parent is null ? "none"
            : ReferenceEquals(row, parent) ? "self"
            : "other";
    }

    /// <summary>
    /// 行 1（と、更新なら行 2）を入れ、行 2 を自分自身へ向けて書く。結果・手元の外部キーとナビゲーション・手元の版が保存先と同じか・
    /// 保存先を並べる
    /// </summary>
    /// <param name="point">書く値と、外部キー・親参照・子 1 つを置く手</param>
    /// <param name="caller">手元の外部キーとナビゲーションの書き方</param>
    /// <param name="staleSql">他者が行 2 の版を進める SQL</param>
    private async Task<IReadOnlyList<string>> SelfReferenceRowAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        Func<int, TEntity> seed,
        Func<int, TKey> key,
        Action<TEntity, int, TEntity?> point,
        Func<TEntity, string> caller,
        Func<TEntity, byte[]?> version,
        string staleSql,
        SelfReferenceCase selfReferenceCase
    )
        where TEntity : EntityBaseCore, new()
    {
        await repository.InsertAsync(seed(1), Ct);
        var row = seed(2);

        if (selfReferenceCase.Write != SelfReferenceWrite.Insert)
        {
            await repository.InsertAsync(row, Ct);
            row = (await repository.GetByIdAsync(key(2), Ct))!;
        }

        if (
            selfReferenceCase.Write
            is SelfReferenceWrite.UpdateStale
                or SelfReferenceWrite.UpdateStaleForceOverwrite
        )
        {
            await _fixture.ExecuteAsync(staleSql, Ct);
        }

        point(row, selfReferenceCase.Reference ? 1 : 2, selfReferenceCase.Reference ? row : null);

        var outcome = await OutcomeAsync(async () =>
        {
            if (selfReferenceCase.Write != SelfReferenceWrite.Insert)
            {
                return await UpdateAsInt(
                    repository.UpdateAsync(
                        row,
                        selfReferenceCase.Write == SelfReferenceWrite.UpdateStaleForceOverwrite
                            ? ConcurrencyMode.ForceOverwrite
                            : ConcurrencyMode.Optimistic,
                        Ct
                    )
                );
            }

            await repository.InsertAsync(row, Ct);

            return 1;
        });

        return
        [
            outcome,
            $"caller {caller(row)}",
            .. await SelfReferenceStateAsync(selfReferenceCase.Table, version(row)),
        ];
    }

    /// <summary>手元の版が保存先の行 2 の版と同じかと、保存先の全行（キー順）</summary>
    private async Task<IReadOnlyList<string>> SelfReferenceStateAsync(
        SelfReferenceTable table,
        byte[]? localVersion
    )
    {
        await using var provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .BuildServiceProvider();
        List<(int Id, byte[] Version, string Text)> rows =
            table == SelfReferenceTable.Folders
                ?
                [
                    .. (
                        await provider.GetRequiredService<IFolderRepository>().GetAllAsync(Ct)
                    ).Select(folder =>
                        (
                            folder.FolderId.Value,
                            folder.RowVer.Value,
                            $"folders/{folder.FolderId.Value} name={folder.Name.Value} parent_id={folder.ParentId?.Value}"
                        )
                    ),
                ]
                :
                [
                    .. (
                        await provider.GetRequiredService<IRackRepository>().GetAllAsync(Ct)
                    ).Select(rack =>
                        (
                            rack.RackId.Value,
                            rack.RowVer.Value,
                            $"racks/{rack.RackId.Value} name={rack.Name.Value} parent_id={rack.ParentId?.Value} code={rack.Code.Value} twin_code={rack.TwinCode?.Value}"
                        )
                    ),
                ];

        return
        [
            $"version-matches-store={localVersion is not null && rows.Any(row => row.Id == 2 && row.Version.SequenceEqual(localVersion))}",
            .. rows.OrderBy(row => row.Id).Select(row => row.Text),
        ];
    }
}
