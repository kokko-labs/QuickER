using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using QuickER.Runtime;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>SQL Server で、同じ主キーの行を消して足し直す保存の、足した行に付けた子の答えを検証するテストクラス</summary>
/// <remarks>期待は SQLite と同じ表（<see cref="ReplacedKeyAnswer"/>）から読む。</remarks>
[Collection(SqlServerContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.GraphSave, RuntimeTarget.EfCoreSqlServer)]
public sealed class GraphSaveReplacedKeySqlServerRuntimeTests(SqlServerContainerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(
        DisplayName = "[SQL Server の保存] 同じ主キーの置き換えで、足した行に付けた子の答えは、SQLite と同じ"
    )]
    public async Task Save_AnswersChildrenOfReplacedParentsLikeSqlite()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        var problems = new List<string>();
        using var log = SaveAnswerLog.Open("replaced-sql-server");

        foreach (var replaced in ReplacedKeyCase.All)
        {
            var expected = ReplacedKeyAnswer.All.GetValueOrDefault(replaced);

            foreach (
                var (name, repository, answer) in new[]
                {
                    ("Ado", Ado(), expected?.Ado),
                    ("EfCore", Ef(replaced.Rule), expected?.EfCore),
                }
            )
            {
                var actual = await SaveAsync(repository, replaced);
                log.Write(() => ($"{name}｜{replaced}", actual, "", ""));

                if (actual != answer)
                {
                    problems.Add($"{name} {replaced}：期待 {answer}・実際 {actual}");
                }
            }
        }

        problems.Should().BeEmpty();
    }

    private async Task<string> SaveAsync(
        IRepositoryCore<CartEntity, int> repository,
        ReplacedKeyCase replaced
    )
    {
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            "CREATE TABLE carts (cart_id int NOT NULL PRIMARY KEY, label nvarchar(20) NOT NULL); "
                + "CREATE TABLE items (item_id int NOT NULL PRIMARY KEY, "
                + $"cart_id int NULL REFERENCES carts (cart_id) {GridForeignKeyRules.ActionOf(replaced.Rule)}, label nvarchar(20) NOT NULL); "
                + replaced.SeedSql,
            Ct
        );
        var child = replaced.NewChild();
        string answer;

        try
        {
            var result = await repository.SaveAsync(replaced.Roots(child), cancellationToken: Ct);
            answer = $"{result.Count} 件・子は {child.RowState}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = HandwrittenSqlServerRepositories.AnswerOf(ex);
        }

        await using var connection = await fixture.OpenConnectionAsync(Ct);
        await using var command = new SqlCommand(
            "SELECT CONCAT(cart_id, N'=', label) FROM carts "
                + "UNION ALL SELECT CONCAT(item_id, N'=', label, N'@', COALESCE(CONVERT(nvarchar(10), cart_id), N'-')) FROM items",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<string>();

        while (await reader.ReadAsync(Ct))
        {
            rows.Add(reader.GetString(0));
        }

        return $"{answer} [{string.Join(' ', rows)}]";
    }

    private IRepositoryCore<CartEntity, int> Ado() =>
        new HandwrittenSqlServerRepositories.Ado<CartEntity>(fixture.ConnectionString);

    private IRepositoryCore<CartEntity, int> Ef(GridForeignKeyRule rule) =>
        rule == GridForeignKeyRule.Cascade
            ? new HandwrittenSqlServerRepositories.Ef<
                CartEntity,
                ReplacedKeyContext<GridCascadeRule>
            >(fixture.ConnectionString)
            : new HandwrittenSqlServerRepositories.Ef<
                CartEntity,
                ReplacedKeyContext<GridClientRule>
            >(fixture.ConnectionString);
}
