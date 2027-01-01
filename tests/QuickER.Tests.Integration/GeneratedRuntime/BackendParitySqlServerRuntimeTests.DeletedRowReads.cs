using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>グラフ保存が、書く前にまとめて読む行（消す行の一意な値と版）の形</summary>
public enum DeletedRowReadShape
{
    /// <summary>新しい kit が、消す最後の kit の保存先の代替キーを取る（手元の値は古い）</summary>
    Taker,

    /// <summary><see cref="Taker"/> の、途中の kit が既に無い形（EF Core 版は行の無い削除を断る）</summary>
    TakerAfterGone,

    /// <summary>消す最後の kit を他者が書き換えている</summary>
    StaleLast,

    /// <summary>消している間に、別の接続が保存に入っていない kit を更新する</summary>
    OtherRowWritable,

    /// <summary>主キーの大文字小文字が保存先と違う行を消す</summary>
    SpelledKeys,

    /// <summary>綴りだけが違う主キーを持つ 2 つの実体が、同じ行を指す</summary>
    SameRowTwice,
}

/// <summary>消す行をまとめて読む保存（SQL Server の系統）</summary>
/// <remarks>
/// QuickER 版は 101 行までの SELECT を 1 往復で送り、結果の集まりの順でどの行の値かを決める。途中の行が無いときに次の行の結果を
/// 取り違えると、最後の kit の代替キーと版を別の行のものとして読み、新しい kit の挿入が一意制約で断られるか、競合が見つからない。
/// 読み戻したキーを C# で突き合わせると、綴りの違う行が「無い」になる。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>消す行をまとめて読むケース</summary>
    /// <param name="Shape">消す行の形</param>
    /// <param name="Rows">消す行の数</param>
    private sealed record DeletedRowReadCase(DeletedRowReadShape Shape, int Rows)
    {
        public string Name =>
            Shape switch
            {
                DeletedRowReadShape.Taker => $"deleted-rows-read-{Rows}-taker",
                DeletedRowReadShape.TakerAfterGone => $"deleted-rows-read-{Rows}-taker-after-gone",
                DeletedRowReadShape.StaleLast => $"deleted-rows-read-{Rows}-stale-last",
                DeletedRowReadShape.OtherRowWritable => "deleted-rows-read-other-row-writable",
                DeletedRowReadShape.SpelledKeys => "deleted-rows-read-spelled-keys",
                _ => "deleted-rows-read-same-row-twice",
            };

        /// <summary>QuickER 版が書く前に読む往復の数（一意な値と版は 1 つの読みで読む）</summary>
        public int RoundTrips => (Rows + RowsPerRead - 1) / RowsPerRead;

        /// <summary>新しい kit が、消す kit の代替キーを取るか</summary>
        public bool TakesValue =>
            Shape is DeletedRowReadShape.Taker or DeletedRowReadShape.TakerAfterGone;

        private const int RowsPerRead = 101;

        public static IReadOnlyList<DeletedRowReadCase> All { get; } =
        [
            .. from shape in new[] { DeletedRowReadShape.Taker, DeletedRowReadShape.StaleLast }
            from rows in new[] { 100, 101, 102 }
            select new DeletedRowReadCase(shape, rows),
            new(DeletedRowReadShape.TakerAfterGone, 101),
            new(DeletedRowReadShape.OtherRowWritable, 100),
            new(DeletedRowReadShape.SpelledKeys, 3),
            new(DeletedRowReadShape.SameRowTwice, 3),
        ];

        public static DeletedRowReadCase? Find(string name) =>
            All.FirstOrDefault(readCase => readCase.Name == name);
    }

    /// <summary>基準の行</summary>
    private static string[] DeletedRowReadExpectedLines(DeletedRowReadCase readCase) =>
        readCase.Shape switch
        {
            // 消した行（無くなっていた 1 行を除く）と、挿入した 1 行
            DeletedRowReadShape.Taker =>
            [
                $"rows={readCase.Rows + 1}",
                "kits/1000 code=X name=taker",
            ],
            DeletedRowReadShape.TakerAfterGone =>
            [
                $"rows={readCase.Rows}",
                "kits/1000 code=X name=taker",
            ],
            DeletedRowReadShape.StaleLast =>
            [
                $"throws SaveConflictException reason=Modified key={readCase.Rows}",
                $"left={readCase.Rows}",
            ],
            DeletedRowReadShape.OtherRowWritable =>
            [
                $"rows={readCase.Rows}",
                "kits/900 code=K900 name=other",
            ],
            // 同じ行を指す 2 つ目の実体も、ほかの行と一緒に消えた行として数える
            DeletedRowReadShape.SpelledKeys or DeletedRowReadShape.SameRowTwice =>
            [
                "rows=3",
                "left=0",
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(readCase)),
        };

    private async Task<IReadOnlyList<string>> DeletedRowReadAsync(
        bool efCore,
        DeletedRowReadCase readCase,
        RemoteServer? remote = null
    )
    {
        if (remote is not null)
        {
            await _fixture.ResetSchemaAsync(Ct);
            await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        }

        var hook = new WriteOtherRowOnAfter(_fixture.ConnectionString);
        IReadOnlyList<object> hooks =
            readCase.Shape == DeletedRowReadShape.OtherRowWritable ? [hook] : [];
        await using var host = remote is { } server
            ? await CompanionHost.RemoteAsync(server, _fixture.ConnectionString, hooks)
            : new CompanionHost(Build(efCore, withHooks: false, hooks: hooks), null);

        return readCase.Shape is DeletedRowReadShape.SpelledKeys or DeletedRowReadShape.SameRowTwice
            ? await DeleteFoliosAsync(host.Client, readCase)
            : await DeleteKitsAsync(host.Client, readCase, countsReads: !efCore && remote is null);
    }

    /// <summary>kit をまとめて消し、保存の結果と残った行を返す</summary>
    private async Task<IReadOnlyList<string>> DeleteKitsAsync(
        IServiceProvider client,
        DeletedRowReadCase readCase,
        bool countsReads
    )
    {
        var kits = client.GetRequiredService<IKitRemoteRepository>();
        await _fixture.ExecuteAsync(
            $"INSERT INTO kits (kit_id, code, name) SELECT value, CONCAT('K', value), 'kit' FROM GENERATE_SERIES(1, {readCase.Rows})",
            Ct
        );
        var rows = (await kits.GetAllAsync(Ct)).OrderBy(kit => kit.KitId.Value).ToList();
        rows.ForEach(kit => kit.MarkRemoved());

        switch (readCase.Shape)
        {
            case DeletedRowReadShape.Taker:
            case DeletedRowReadShape.TakerAfterGone:
                if (readCase.Shape == DeletedRowReadShape.TakerAfterGone)
                {
                    await _fixture.ExecuteAsync("DELETE FROM kits WHERE kit_id = 50", Ct);
                }

                await _fixture.ExecuteAsync(
                    $"UPDATE kits SET code = 'X' WHERE kit_id = {readCase.Rows}",
                    Ct
                );
                rows.Insert(
                    0,
                    new KitEntity
                    {
                        KitId = KitIdValue.Create(1000),
                        Code = CodeValue.Create("X"),
                        Name = NameValue.Create("taker"),
                    }
                );
                rows[0].MarkAdded();
                break;

            case DeletedRowReadShape.StaleLast:
                await _fixture.ExecuteAsync(
                    $"UPDATE kits SET name = 'theirs' WHERE kit_id = {readCase.Rows}",
                    Ct
                );
                break;

            default:
                await _fixture.ExecuteAsync(
                    "INSERT INTO kits (kit_id, code, name) VALUES (900, 'K900', 'kit')",
                    Ct
                );
                break;
        }

        var options = new SaveOptions
        {
            Mode = readCase.TakesValue
                ? ConcurrencyMode.ForceOverwrite
                : ConcurrencyMode.Optimistic,
        };
        string outcome;

        // 番号つきのキーのパラメータは、まとめて読む文だけが持つ
        using (var reads = new SqlCommandObserver("= @id0;"))
        {
            outcome = await KeyedOutcomeAsync(() => kits.SaveAsync(rows, options, Ct));

            if (countsReads)
            {
                reads
                    .Commands.Should()
                    .HaveCount(readCase.RoundTrips, "行の数でなく往復の数で読む");
            }
        }

        var left = (await kits.GetAllAsync(Ct)).ToList();

        return outcome.StartsWith("throws", StringComparison.Ordinal)
            ? [outcome, $"left={left.Count}"]
            :
            [
                outcome,
                .. left.Select(kit =>
                    $"kits/{kit.KitId.Value} code={kit.Code.Value} name={kit.Name.Value}"
                ),
            ];
    }

    /// <summary>保存先と綴りの違う主キーを持つ folio を、全件必須で消す</summary>
    private static async Task<IReadOnlyList<string>> DeleteFoliosAsync(
        IServiceProvider client,
        DeletedRowReadCase readCase
    )
    {
        var folios = client.GetRequiredService<IFolioRemoteRepository>();
        var sameRowTwice = readCase.Shape == DeletedRowReadShape.SameRowTwice;

        foreach (
            var code in sameRowTwice
                ? new[] { "folio-a", "folio-b" }
                : ["folio-a", "folio-b", "folio-c"]
        )
        {
            await folios.InsertAsync(
                new FolioEntity
                {
                    FolioCode = FolioCodeValue.Create(code),
                    FolioTitle = FolioTitleValue.Create("folio"),
                },
                Ct
            );
        }

        List<FolioEntity> rows =
        [
            .. (await folios.GetAllAsync(Ct)).OrderBy(folio => folio.FolioCode.Value),
        ];

        if (sameRowTwice)
        {
            rows.Add((await folios.GetByIdAsync(FolioCodeValue.Create("folio-b"), Ct))!);
        }

        // 最初に書く行は前もって読まないので、綴りの違いは後ろの行に置く
        foreach (var folio in sameRowTwice ? rows.Skip(2) : rows.Skip(1))
        {
            folio.FolioCode = FolioCodeValue.Create(folio.FolioCode.Value.ToUpperInvariant());
        }

        rows.ForEach(folio => folio.MarkRemoved());
        var outcome = await KeyedOutcomeAsync(() =>
            folios.SaveAsync(rows, new SaveOptions { RequireAllOperations = true }, Ct)
        );

        return [outcome, $"left={(await folios.GetAllAsync(Ct)).Count()}"];
    }

    /// <summary>保存の結果（競合は、どの行の競合かも書く）</summary>
    private static async Task<string> KeyedOutcomeAsync(Func<Task<SaveResult>> save)
    {
        string? key = null;
        var outcome = await OutcomeAsync(async () =>
        {
            try
            {
                return await save();
            }
            catch (SaveConflictException ex)
            {
                key = $" key={ex.Key}";
                throw;
            }
        });

        return outcome + key;
    }

    /// <summary>最初の行を書いた後に、保存に入っていない kit を別の接続で更新するフック</summary>
    private sealed class WriteOtherRowOnAfter(string connectionString) : ISaveHook<KitEntity>
    {
        private bool _done;

        public async Task AfterSaveAsync(
            KitEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        )
        {
            if (_done)
            {
                return;
            }

            _done = true;
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SET LOCK_TIMEOUT 3000; UPDATE kits SET name = 'other' WHERE kit_id = 900;";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
