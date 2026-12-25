using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 照合順序が同じとみなす綴りで代替キー（<c>kits.code</c>）を参照する部品を、kit の下に置いて保存する（SQL Server の系統）
/// </summary>
/// <remarks>
/// SQL Server の既定の照合順序は大文字小文字と末尾の空白を区別しないので、<c>k1</c> の部品も <c>K1</c> の kit を参照する行として
/// 保存されている。保存は DB が受け入れた綴りを断らず、書き換えもしない。大文字小文字だけの違いは SQLite の系統
/// （<c>graph-foreign-key-spelled-as-stored-*</c>）も Docker なしで見る。
/// </remarks>
public sealed partial class BackendParitySqlServerRuntimeTests
{
    /// <summary>ケースの名前と、部品の外部キーの綴り</summary>
    private static readonly IReadOnlyDictionary<string, string> ForeignKeySpellings =
        new Dictionary<string, string>
        {
            ["foreign-key-spelled-in-other-case"] = "k1",
            ["foreign-key-spelled-with-trailing-space"] = "K1 ",
        };

    /// <summary>綴り違いの外部キーのケースの名前</summary>
    private static IEnumerable<string> ForeignKeySpellingCaseNames => ForeignKeySpellings.Keys;

    /// <summary>名前のケースの綴り（無ければ null）</summary>
    private static string? FindForeignKeySpelling(string name) =>
        ForeignKeySpellings.GetValueOrDefault(name);

    /// <summary>基準の行（kit だけを更新した保存と、部品も更新した保存がどちらも通り、部品の綴りは保存したまま）</summary>
    private static string[] ForeignKeySpellingExpectedLines(string spelling) =>
        ["rows=1", "rows=2", "kits/1 code=K1 name=twice", $"kit_parts/10 kit_code='{spelling}'"];

    /// <summary>
    /// kit 1（K1）と、それを <paramref name="spelling"/> で参照する部品 10 を読み、kit だけを更新した保存と、部品も更新した保存を続ける
    /// </summary>
    private async Task<IReadOnlyList<string>> ForeignKeySpellingAsync(
        bool efCore,
        string spelling,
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
        var parts = host.Client.GetRequiredService<IKitPartRemoteRepository>();
        await kits.InsertAsync(
            new KitEntity
            {
                KitId = KitIdValue.Create(1),
                Code = CodeValue.Create("K1"),
                Name = NameValue.Create("k1"),
            },
            Ct
        );
        await parts.InsertAsync(
            new KitPartEntity
            {
                PartId = PartIdValue.Create(10),
                KitCode = CodeValue.Create(spelling),
            },
            Ct
        );

        var kit = (await kits.GetByIdAsync(KitIdValue.Create(1), Ct))!;
        var part = (await parts.GetByIdAsync(PartIdValue.Create(10), Ct))!;
        kit.KitParts.Add(part);
        kit.Name = NameValue.Create("once");
        kit.MarkUpdated();
        List<string> lines = [await OutcomeAsync(() => kits.SaveAsync(kit, cancellationToken: Ct))];

        kit.Name = NameValue.Create("twice");
        kit.MarkUpdated();
        part.MarkUpdated();
        lines.Add(await OutcomeAsync(() => kits.SaveAsync(kit, cancellationToken: Ct)));

        var stored = (await kits.GetByIdAsync(KitIdValue.Create(1), Ct))!;
        lines.Add($"kits/1 code={stored.Code.Value} name={stored.Name.Value}");
        lines.AddRange(
            (await parts.GetAllAsync(Ct)).Select(row =>
                $"kit_parts/{row.PartId.Value} kit_code='{row.KitCode?.Value}'"
            )
        );

        return lines;
    }
}
