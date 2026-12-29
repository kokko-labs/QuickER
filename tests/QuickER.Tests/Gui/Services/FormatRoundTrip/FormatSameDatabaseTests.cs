using System.IO;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider.Sqlite;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>DB が図と同じなら、DB の取り直しが図を変えないことを検証するテストクラス</summary>
public sealed class FormatSameDatabaseTests
{
    /// <summary>DB に作れる図の全部</summary>
    public static TheoryData<string> DiagramIds() =>
        FormatUiCulture.Run(() =>
            new TheoryData<string>(
                FormatSameDatabaseRows
                    .All()
                    .Select(diagram => diagram.Id)
                    .Where(id => !FormatSameDatabaseRows.NotInDatabase.ContainsKey(id))
            )
        );

    [Theory(
        DisplayName = "取り直し：DB が図と同じなら、どの方言でも取り直しの後の図は前の図と同じ"
    )]
    [MemberData(nameof(DiagramIds))]
    public void SameDatabase_KeepsDiagram(string id)
    {
        var failures = FormatUiCulture.Run(() =>
            ProblemsByDialect(id)
                .Select(found => new EngineFailure(
                    MergeOwnershipKnownFailures.SameDatabaseScope(id, found.Dialect),
                    string.Join('\n', found.Problems),
                    string.Join('\n', found.Problems)
                ))
                .ToList()
        );

        MergeOwnershipKnownFailures
            .SameDatabase.Classify(
                failures,
                scope =>
                    FormatSameDatabase.Dialects.Any(dialect =>
                        scope == MergeOwnershipKnownFailures.SameDatabaseScope(id, dialect.Name)
                    )
            )
            .AssertClean($"DB が図と同じときの取り直し {id}");
    }

    [Fact(
        DisplayName = "取り直し：DB に作れないとした図は、どれも実際に当てられない（理由の古くなった項目を残さない）"
    )]
    public void NotInDatabase_IsStillNeeded() =>
        FormatUiCulture.Run(() =>
        {
            foreach (var id in FormatSameDatabaseRows.NotInDatabase.Keys)
            {
                var run = () => Problems(id);

                try
                {
                    run().Should().NotBeEmpty($"{id} は外さなくてよい");
                }
                catch (KeyNotFoundException)
                {
                    // 図に無い列を指す図は、取込の結果を組めない
                }
            }
        });

    /// <summary>SQLite の実ファイルに作れる図（スキーマの付いた名前は SQLite の表の名前にならない）</summary>
    public static TheoryData<string> SqliteDiagramIds() =>
        new(
            FormatSameDatabaseRows
                .Table.Where(row => row.Input().Entities.All(e => !e.TableName.Contains('.')))
                .Select(row => row.Id)
        );

    [Theory(
        DisplayName = "取り直し：図の DDL で作った SQLite の実ファイルの取込は、手で組んだ取込の結果と同じ"
    )]
    [MemberData(nameof(SqliteDiagramIds))]
    public async Task ImportedFromSqliteFile_MatchesDeclaration(string id)
    {
        using var folder = new TestTempFolder();
        var diagram = FormatSameDatabaseRows.Table[id].Input();
        diagram.TargetDbms = DialectNames.Sqlite;
        var provider = new SqliteProvider();
        var connectionString = $"Data Source={Path.Combine(folder.Path, "same.db")};Pooling=False";

        await using (var connection = new SqliteConnection(connectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = provider.DdlGenerator.Build(diagram);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var result = await provider.SchemaImporter.ImportAsync(
            connectionString,
            tableSchema: null,
            30,
            TestContext.Current.CancellationToken
        );
        var dialect = FormatSameDatabase.Dialects.Single(d => d.Name == DialectNames.Sqlite);
        var actual = new ErDiagram
        {
            TargetDbms = DialectNames.Sqlite,
            Entities = result.Entities.ToList(),
            Relationships = result.Relationships.ToList(),
        };

        var expected = FormatSameDatabase.Imported(diagram, dialect);

        // 外部キーの名前は取込が組むので、付いていることだけを確かめて比べる面から外す。並びは DB の持ち方で決まる
        actual.Relationships.Should().OnlyContain(r => !string.IsNullOrEmpty(r.ConstraintName));
        Comparable(actual).Should().BeEquivalentTo(Comparable(expected));
    }

    /// <summary>外部キーの名前を外し、線を列ペアの順に並べた図の写し</summary>
    private static List<string> Comparable(ErDiagram diagram)
    {
        var names = diagram
            .Entities.SelectMany(e => e.Columns)
            .ToDictionary(c => c.Id, c => c.Name);
        diagram.Relationships = diagram
            .Relationships.OrderBy(
                r => string.Join(',', r.ColumnPairs.Select(p => names[p.TargetColumnId])),
                StringComparer.Ordinal
            )
            .ToList();

        foreach (var relationship in diagram.Relationships)
        {
            relationship.ConstraintName = null;
        }

        return FormatRoundTripRunner.Describe(diagram);
    }

    private static List<string> Problems(string id) =>
        ProblemsByDialect(id).SelectMany(found => found.Problems).ToList();

    /// <summary>方言ごとの、取り直しの前の図と後の図の違い（違いの無い方言は返さない）</summary>
    private static List<(string Dialect, List<string> Problems)> ProblemsByDialect(string id)
    {
        var build = FormatSameDatabaseRows.All().Single(diagram => diagram.Id == id).Build;

        return FormatSameDatabase
            .Dialects.Select(dialect =>
                (dialect.Name, Problems: FormatSameDatabase.Differences(build, dialect))
            )
            .Where(found => found.Problems.Count > 0)
            .ToList();
    }
}
