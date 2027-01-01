using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedBinaryFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>Save フックの検証のうち、After の SQL を受ける実装先（QuickER 版 Repository の SQLite・EF Core）だけが流す共通基底</summary>
/// <remarks>
/// docs の履歴の例（<see cref="DocumentHistoryHook"/>）を、書いてあるとおりに登録して流す：フックは <c>AddScoped</c> で登録して
/// Repository をコンストラクタで受け取り、保存する側と同じスコープから解く。フックが読む行は、保存中の実体の新しい値でなく保存先の値になる。
/// </remarks>
public abstract class SaveHookSqlRuntimeTestsBase : SaveHookRuntimeTestsBase
{
    /// <summary>実装先のリポジトリ群を登録する</summary>
    protected abstract IServiceCollection AddRepositories(IServiceCollection services);

    /// <summary>履歴を残す保存の形</summary>
    public enum HistorySave
    {
        /// <summary>同じスコープで読んだ 2 行を直して、1 回で保存する</summary>
        Updates,

        /// <summary>同じ行を、続けて 2 回直して保存する</summary>
        UpdatesTwice,

        /// <summary>行を消す</summary>
        Deletes,

        /// <summary>値を直してから消す</summary>
        EditsThenDeletes,

        /// <summary>保存先に無い行を、無ければ挿入する指定で保存する</summary>
        UpsertsMissing,

        /// <summary>断られた後に、同じ実体をそのまま保存し直す</summary>
        RetriesUpdate,

        /// <summary>断られた後に、他者が変えた行を同じ実体で保存し直す</summary>
        RetriesOverOthersUpdate,

        /// <summary>断られた後に、他者が消した行を、同じ実体で新しい行として保存し直す</summary>
        RetriesAsAdded,

        /// <summary>断られた後に、他者が消した行を、同じ実体で無ければ挿入する指定で保存し直す</summary>
        RetriesAsUpsert,

        /// <summary>断られた後に、同じ実体を消す</summary>
        RetriesAsDelete,
    }

    /// <summary>行：保存の形と、履歴に残る値（行のキーと前の値）</summary>
    public static TheoryData<HistorySave, string> HistoryRows { get; } =
        new()
        {
            { HistorySave.Updates, "2=beta 3=gamma" },
            { HistorySave.UpdatesTwice, "3=gamma 3=first" },
            { HistorySave.Deletes, "3=gamma" },
            { HistorySave.EditsThenDeletes, "3=gamma" },
            { HistorySave.UpsertsMissing, "" },
            { HistorySave.RetriesUpdate, "3=gamma" },
            { HistorySave.RetriesOverOthersUpdate, "3=other" },
            { HistorySave.RetriesAsAdded, "" },
            { HistorySave.RetriesAsUpsert, "" },
            { HistorySave.RetriesAsDelete, "3=gamma" },
        };

    [Theory(
        DisplayName = "[SaveHook] 8: docs の履歴の例は、同じスコープの Repository で読んでも保存の前の値を残し、断られた回の値を残さない"
    )]
    [MemberData(nameof(HistoryRows))]
    public async Task HistoryHook_KeepsFormerValues(HistorySave save, string expected)
    {
        await ResetAndSeedAsync();
        var refusal = new RefusingHook();
        var services = AddRepositories(new ServiceCollection());
        // 断るフックを先に登録し、履歴のフックの After が走る前に断る（控えが残ったまま保存が終わる）
        services.AddSaveHook(refusal);
        services.AddScoped<ISaveHook<DocumentEntity>, DocumentHistoryHook>();
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();
        var sql = scope.ServiceProvider.GetRequiredService<ISqlExecutor>();
        await sql.ExecuteSqlAsync(
            "CREATE TABLE document_history (document_id INTEGER NOT NULL, title TEXT NOT NULL)",
            cancellationToken: Ct
        );
        var documents = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
        var gamma = (await documents.GetByIdAsync(3, Ct))!;
        gamma.Title = "first";
        gamma.MarkUpdated();
        var options = new SaveOptions
        {
            InsertWhenUpdateMissing =
                save is HistorySave.UpsertsMissing or HistorySave.RetriesAsUpsert,
        };

        switch (save)
        {
            case HistorySave.Updates:
                var beta = (await documents.GetByIdAsync(2, Ct))!;
                beta.Title = "first";
                beta.MarkUpdated();
                await documents.SaveAsync([beta, gamma], cancellationToken: Ct);
                break;
            case HistorySave.UpdatesTwice:
                await documents.SaveAsync(gamma, cancellationToken: Ct);
                gamma.Title = "second";
                gamma.MarkUpdated();
                break;
            case HistorySave.Deletes:
                gamma = (await documents.GetByIdAsync(3, Ct))!;
                gamma.MarkRemoved();
                break;
            case HistorySave.EditsThenDeletes:
                gamma.MarkRemoved();
                break;
            case HistorySave.UpsertsMissing:
                await sql.ExecuteSqlAsync(
                    "DELETE FROM documents WHERE document_id = 3",
                    cancellationToken: Ct
                );
                break;
            default:
                refusal.IsArmed = true;
                var refused = () => documents.SaveAsync(gamma, options, cancellationToken: Ct);
                await refused.Should().ThrowAsync<InvalidOperationException>().WithMessage("after");
                refusal.IsArmed = false;
                (await HistoryAsync(sql)).Should().BeEmpty();
                gamma.RowState.Should().Be(RowState.Updated);
                break;
        }

        if (save is HistorySave.RetriesAsAdded or HistorySave.RetriesAsUpsert)
        {
            await sql.ExecuteSqlAsync(
                "DELETE FROM documents WHERE document_id = 3",
                cancellationToken: Ct
            );
        }

        if (save == HistorySave.RetriesOverOthersUpdate)
        {
            await sql.ExecuteSqlAsync(
                "UPDATE documents SET title = 'other' WHERE document_id = 3",
                cancellationToken: Ct
            );
        }

        if (save == HistorySave.RetriesAsAdded)
        {
            gamma.MarkAdded();
        }

        if (save == HistorySave.RetriesAsDelete)
        {
            gamma.MarkRemoved();
        }

        if (save != HistorySave.Updates)
        {
            await documents.SaveAsync(gamma, options, cancellationToken: Ct);
        }

        string.Join(' ', await HistoryAsync(sql)).Should().Be(expected);
    }

    /// <summary>履歴の行（書いた順）</summary>
    private static async Task<IReadOnlyList<string>> HistoryAsync(ISqlExecutor sql) =>
        [
            .. (
                await sql.QueryProjectionBySqlAsync<HistoryRow>(
                    "SELECT document_id AS DocumentId, title AS Title FROM document_history ORDER BY rowid",
                    cancellationToken: Ct
                )
            ).Select(row => $"{row.DocumentId}={row.Title}"),
        ];

    /// <summary>履歴の表の 1 行</summary>
    private sealed class HistoryRow
    {
        /// <summary>文書のキー</summary>
        public int DocumentId { get; set; }

        /// <summary>前の題名</summary>
        public string Title { get; set; } = "";
    }

    /// <summary>頼まれた間だけ、After で例外を投げて保存を巻き戻すフック</summary>
    private sealed class RefusingHook : ISaveHook<DocumentEntity>
    {
        /// <summary>例外を投げるか</summary>
        public bool IsArmed { get; set; }

        public Task AfterSaveAsync(
            DocumentEntity entity,
            SaveOperation operation,
            ISaveHookContext context,
            CancellationToken cancellationToken = default
        ) => IsArmed ? throw new InvalidOperationException("after") : Task.CompletedTask;
    }
}
