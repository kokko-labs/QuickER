using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>EditModel の保存と <c>AcceptSaved</c> の共通シナリオを、QuickER 版 Repository（SQL Server・実コンテナ）で流す派生（Docker）</summary>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.EditModelSave, RuntimeTarget.AdoSqlServer)]
public sealed class EditModelSaveAdoSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : EditModelSaveRuntimeTestsBase,
        IAsyncLifetime
{
    private readonly SqlServerContainerFixture _fixture = fixture;

    private ServiceProvider _provider = null!;

    public ValueTask InitializeAsync()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.UnavailableReason);

        _provider = new ServiceCollection()
            .AddGeneratedSqlServerRepositories(_fixture.ConnectionString)
            .AddSaveHook(Hooks)
            .BuildServiceProvider();

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _provider?.Dispose();

        return ValueTask.CompletedTask;
    }

    protected override IGadgetRemoteRepository Gadgets =>
        _provider.GetRequiredService<IGadgetRemoteRepository>();

    protected override IGadgetNoteRemoteRepository Notes =>
        _provider.GetRequiredService<IGadgetNoteRemoteRepository>();

    protected override IFolderRemoteRepository Folders =>
        _provider.GetRequiredService<IFolderRemoteRepository>();

    protected override async Task ResetAsync()
    {
        await _fixture.ResetSchemaAsync(Ct);
        await _fixture.ApplyDdlAsync(ConcurrencyFixtureDefinition.Build(), Ct);
        await SeedAsync();
    }

    protected override Task<GadgetEntity?> GetWithNotesAsync(int id)
    {
        var key = GadgetIdValue.Create(id);

        return _provider
            .GetRequiredService<IGadgetRepository>()
            .Query()
            .Where(g => g.GadgetId == key)
            .Include(g => g.GadgetNotes)
            .FirstOrDefaultAsync(Ct);
    }

    /// <summary>
    /// 図に無い表が NO ACTION で参照しているメモを消す保存は、メモを手で外しても、新しい gadget へ移してからその gadget を捨てても、同じ理由で断られる。
    /// 店の行も画面の変更も残り、参照を外した次の保存が消す
    /// </summary>
    /// <param name="discarded">新しい gadget へ移して捨てるか（偽なら手で外すだけ）</param>
    [Theory(
        DisplayName = "EditModel の保存: ほかの表が参照しているメモの削除は、移して捨てても手で外しても断られ、参照を外せば消える"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferencedRow_TakenOutOrDiscarded_IsRefusedAlike(bool discarded)
    {
        await ResetAsync();
        await _fixture.ExecuteAsync(
            """
            CREATE TABLE note_references (
                reference_id int NOT NULL PRIMARY KEY,
                note_id int NOT NULL REFERENCES gadget_notes (note_id)
            );
            INSERT INTO note_references VALUES (1, 10);
            """,
            Ct
        );
        var home = new GadgetMapper().CreateEditModels([(await GetWithNotesAsync(1))!]);
        var note = home[0].GadgetNotes.Single(item => item.NoteId!.Value == 10);
        home[0].GadgetNotes.Remove(note);

        if (discarded)
        {
            var screen = new EditModelCollection<GadgetEditModel>();
            var created = NewInput(9, "discarded");
            screen.Add(created);
            note.BindingGadgetId = "9";
            created.GadgetNotes.Add(note);
            screen.Remove(created);
        }

        var save = () => SaveAndAcceptAsync(home);
        (await save.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
        (await NoteExistsAsync(10)).Should().BeTrue();
        home.HasChanges.Should().BeTrue();

        await _fixture.ExecuteAsync("DELETE FROM note_references", Ct);
        await SaveAndAcceptAsync(home);
        (await NoteExistsAsync(10)).Should().BeFalse();
        (await NoteExistsAsync(11)).Should().BeTrue();
        home.HasChanges.Should().BeFalse();
    }
}
