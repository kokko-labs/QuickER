using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 版を持つ行を消し、同じキーの新しい行を足す 1 回のグラフ保存（SQL Server の系統）。新しい行の値が残り、版の古い削除は
/// Optimistic だけが断る
/// </summary>
/// <remarks>
/// 軸は 3 つ：保存の指定（<see cref="ConcurrencyMode"/>）× 消す行を読んだ後に他者が版を進めたか × 消す行の手元の値を、消す前に
/// 新しい行と同じ値へ変えたか。版の無い表の置き換えは、SQLite の系統のシナリオ <c>graph-replace-same-key-*</c> が持つ。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>同じキーの置き換えの 1 ケース</summary>
    /// <param name="Mode">保存の指定</param>
    /// <param name="Stale">消す行を読んだ後に、他者が版を進めたか</param>
    /// <param name="ChangedFirst">消す行の手元の値を、消す前に新しい行と同じ値へ変えたか</param>
    private sealed record ReplaceSameKeyCase(ConcurrencyMode Mode, bool Stale, bool ChangedFirst)
    {
        /// <summary>軸の全部の組</summary>
        public static IReadOnlyList<ReplaceSameKeyCase> All { get; } =
        [
            .. from mode in Enum.GetValues<ConcurrencyMode>()
            from stale in new[] { false, true }
            from changedFirst in new[] { false, true }
            select new ReplaceSameKeyCase(mode, stale, changedFirst),
        ];

        /// <summary>ケースの名前</summary>
        public string Name =>
            $"replace-same-key-{(Mode == ConcurrencyMode.Optimistic ? "optimistic" : "force-overwrite")}-{(Stale ? "stale" : "fresh")}-{(ChangedFirst ? "changed-first" : "as-stored")}";

        /// <summary>名前のケース（無ければ null）</summary>
        public static ReplaceSameKeyCase? Find(string name) =>
            All.SingleOrDefault(replaceCase => replaceCase.Name == name);
    }

    /// <summary>同じキーの置き換えのケースの基準の行</summary>
    private static string[] ReplaceSameKeyExpectedLines(ReplaceSameKeyCase replaceCase) =>
        replaceCase is { Mode: ConcurrencyMode.Optimistic, Stale: true }
            ? ["throws SaveConflictException reason=Modified", "kits/1 code=K1 name=other"]
            :
            [
                "saved",
                "version-matches-store=True",
                "kits/1 code=K1 name=new",
                "again rows=1",
                "kits/1 code=K1 name=again",
            ];

    /// <summary>1 つのケースを空のスキーマから流す（<paramref name="remote"/> があれば、サーバーがその Repository のリモート）</summary>
    /// <remarks>
    /// 通った保存の行数は書かない。QuickER 版は 2・EF Core 版は削除と挿入を 1 つの UPDATE に畳んで 1 と数え、その違いは
    /// <c>graph-replace-same-key-*</c> の期待が固定する。
    /// </remarks>
    private async Task<IReadOnlyList<string>> ReplaceSameKeyAsync(
        bool efCore,
        ReplaceSameKeyCase replaceCase,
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
        var kits = host.Client.GetRequiredService<IKitRemoteRepository>();
        await kits.InsertAsync(NewKit("old"), Ct);
        var deleted = (await kits.GetByIdAsync(KitIdValue.Create(1), Ct))!;

        if (replaceCase.Stale)
        {
            await _fixture.ExecuteAsync("UPDATE kits SET name = N'other' WHERE kit_id = 1", Ct);
        }

        if (replaceCase.ChangedFirst)
        {
            deleted.Name = NameValue.Create("new");
        }

        deleted.MarkRemoved();
        var added = NewKit("new");
        added.MarkAdded();

        var outcome = await OutcomeAsync(() =>
            kits.SaveAsync(
                [deleted, added],
                new SaveOptions { Mode = replaceCase.Mode },
                cancellationToken: Ct
            )
        );

        if (!outcome.StartsWith("rows=", StringComparison.Ordinal))
        {
            return [outcome, .. await KitsStateAsync()];
        }

        List<string> lines =
        [
            "saved",
            $"version-matches-store={await VersionMatchesStoreAsync(added)}",
            .. await KitsStateAsync(),
        ];
        added.Name = NameValue.Create("again");
        added.MarkUpdated();
        lines.Add(
            $"again {await OutcomeAsync(() => kits.SaveAsync(added, cancellationToken: Ct))}"
        );
        lines.AddRange(await KitsStateAsync());

        return lines;

        static KitEntity NewKit(string name) =>
            new()
            {
                KitId = KitIdValue.Create(1),
                Code = CodeValue.Create("K1"),
                Name = NameValue.Create(name),
            };
    }
}
