using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>Unicode でない文字列の列（<c>varchar</c>・<c>char</c>・<c>text</c>）へ、ASCII の外の文字を書く口</summary>
public enum CodePageTextEntry
{
    /// <summary><c>InsertAsync</c></summary>
    Insert,

    /// <summary><c>SaveAsync</c> の挿入</summary>
    SaveAdded,

    /// <summary><c>BulkInsertAsync</c>（SqlBulkCopy は文字を nvarchar で送る対照）</summary>
    BulkInsert,

    /// <summary><c>UpdateAsync</c></summary>
    Update,

    /// <summary><c>SaveAsync</c> の更新</summary>
    SaveModified,

    /// <summary><c>DeleteAsync</c>（キーで引く）</summary>
    Delete,

    /// <summary><c>SaveAsync</c> の削除（キーで引く）</summary>
    SaveRemoved,
}

/// <summary>
/// Unicode でない文字列の列へ QuickER 版の SQL Server が書く文字は、列の照合順序が表せるものがそのまま残り、表せないものの
/// 扱いも列の照合順序で決まることを検証するテストクラス（既定・日本語・UTF-8 の照合順序の表を手書きの DDL で作る）
/// </summary>
/// <remarks>
/// 既定の照合順序（コードページ 1252）の値の形は <see cref="BackendParitySqlServerValueRuntimeTests"/> が総当たりで見る。
/// ここが見るのは、クライアントが使うコードページと列のコードページが違うときの文字と、列のコードページに無い文字。
/// </remarks>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.CrudParity, RuntimeTarget.AdoSqlServer)]
public sealed class CrudParityAdoSqlServerCodePageTextRuntimeTests(
    SqlServerContainerFixture fixture
)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>照合順序の名前と、その照合順序の <c>text</c> の列を作れるか・表せる値</summary>
    private static readonly Dictionary<
        string,
        (string Collation, bool HasText, string Before, string After)
    > Collations = new()
    {
        ["japanese"] = (
            "Japanese_CI_AS",
            true,
            SqlServerTextParameterRows.Kanji,
            "\u5927\u962A\u30A2"
        ),
        ["utf8"] = (
            "Latin1_General_100_CI_AS_SC_UTF8",
            false,
            SqlServerTextParameterRows.Kanji + "\u00E9",
            "\uD83D\uDE00\u5927"
        ),
    };

    /// <summary>コンテナのデータベースの既定の照合順序（コードページ 1252）</summary>
    private const string DefaultCollation = "SQL_Latin1_General_CP1_CI_AS";

    /// <summary>照合順序 × 書く口の行と、列が持てない文字の行（入力は行の流し方）</summary>
    public static ScenarioTable<
        Func<CrudParityAdoSqlServerCodePageTextRuntimeTests, Task>
    > Table { get; } =
        new(
            "SqlServerCodePageText",
            [
                .. Collations.Keys.SelectMany(collation =>
                    Enum.GetValues<CodePageTextEntry>()
                        .Select(entry => new ScenarioRow<
                            Func<CrudParityAdoSqlServerCodePageTextRuntimeTests, Task>
                        >(
                            $"{collation}-{entry.ToString().ToLowerInvariant()}",
                            null,
                            $"{Collations[collation].Collation} の列へ {entry} で書いた文字がそのまま残り、その文字のキーで引ける",
                            tests => tests.CheckWrittenTextAsync(collation, entry)
                        ))
                ),
                .. Collations.Keys.Select(collation => new ScenarioRow<
                    Func<CrudParityAdoSqlServerCodePageTextRuntimeTests, Task>
                >(
                    $"{collation}-saveremoved-many",
                    null,
                    $"{Collations[collation].Collation} の列へ書いた文字をキーに持つ行を、一意な値を取る新しい行と同じ保存でまとめて消せる（消す行の保存先の値を、そのキーでまとめて読む）",
                    tests => tests.CheckRemovedTogetherAsync(collation)
                )
                {
                    Tag = RowTag.Ledger("m7-own-trigger-taken-for-conflict"),
                }),
                ExcessRow("excess-ideographic-space-default-insert", DefaultCollation, false, null),
                ExcessRow(
                    "excess-ideographic-space-default-bulkinsert",
                    DefaultCollation,
                    true,
                    4815
                ),
                ExcessRow(
                    "excess-ideographic-space-japanese-insert",
                    "Japanese_CI_AS",
                    false,
                    2628
                ),
                ExcessRow(
                    "excess-ideographic-space-japanese-bulkinsert",
                    "Japanese_CI_AS",
                    true,
                    4815
                ),
                new(
                    "key-outside-code-page-default-insert",
                    null,
                    "列のコードページに無い文字のキーは ?? で保存され、元の文字でも、同じく ?? になる別の文字でも引けない",
                    tests => tests.CheckKeyOutsideCodePageAsync()
                ),
            ]
        );

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => [.. Table.Select(row => row.Id)];

    /// <summary>行の流し方が確かめる、書いた文字の残り方が成り立つ</summary>
    /// <param name="id">行の Id</param>
    [Theory(
        DisplayName = "[SqlServerText] Unicode でない列へ書いた文字は、列の照合順序が表せるかで残り方が決まる"
    )]
    [MemberData(nameof(Ids))]
    public async Task CodePageTextRow_Holds(string id)
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);

        await Table[id].Input(this);
    }

    /// <summary>超えた分が全角の空白 1 字の値を、<c>varchar</c>・<c>char</c>・キーの列へ書く行</summary>
    /// <param name="id">行の Id</param>
    /// <param name="collation">列の照合順序</param>
    /// <param name="bulk"><c>BulkInsertAsync</c> で書くか（偽なら <c>InsertAsync</c>）</param>
    /// <param name="refusal">断るときの SQL Server のエラーの番号（保存するなら null）</param>
    private static ScenarioRow<
        Func<CrudParityAdoSqlServerCodePageTextRuntimeTests, Task>
    > ExcessRow(string id, string collation, bool bulk, int? refusal) =>
        new(
            id,
            null,
            $"{collation} の列の長さを超えた分が全角の空白の値を、{(bulk ? "BulkInsertAsync" : "InsertAsync")} が{(refusal is null ? "超えた分を落として保存する" : "断る")}",
            tests => tests.CheckExcessAsync(collation, bulk, refusal)
        );

    /// <summary>全角の空白は、列のコードページで半角の空白に置き換わる列でだけ、超えた分として落ちる</summary>
    private async Task CheckExcessAsync(string collation, bool bulk, int? refusal)
    {
        await CreateTableAsync(collation, hasText: true);
        var repository = CreateRepository();
        var fitting = new string('a', 20);
        var value = fitting + "\u3000";
        CodePageTextEntity[] rows =
        [
            new() { Code = "name", Name = value },
            new() { Code = "fixed", FixedName = value },
            new() { Code = value },
        ];

        foreach (var row in rows)
        {
            var write = () =>
                bulk
                    ? repository.BulkInsertAsync([row], cancellationToken: Ct)
                    : repository.InsertAsync(row, Ct);

            if (refusal is { } number)
            {
                (await write.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(number);
            }
            else
            {
                await write.Should().NotThrowAsync();
            }
        }

        var stored = (await repository.GetAllAsync(Ct)).ToDictionary(row => row.Code);

        if (refusal is not null)
        {
            stored.Keys.Should().Equal("other");

            return;
        }

        stored.Keys.Should().BeEquivalentTo("other", "name", "fixed", fitting);
        stored["name"].Name.Should().Be(fitting);
        stored["fixed"].FixedName.Should().Be(fitting);
    }

    /// <summary>キーは <c>nvarchar</c> で比べるので、?? で保存された行は、同じく ?? になる別の文字にも当たらない</summary>
    private async Task CheckKeyOutsideCodePageAsync()
    {
        await CreateTableAsync(DefaultCollation, hasText: true);
        var repository = CreateRepository();

        await repository.InsertAsync(
            new CodePageTextEntity { Code = SqlServerTextParameterRows.Kanji },
            Ct
        );

        (await repository.GetAllAsync(Ct))
            .Select(row => row.Code)
            .Should()
            .BeEquivalentTo("other", "??");
        (await repository.GetByIdAsync(SqlServerTextParameterRows.Kanji, Ct)).Should().BeNull();
        (await repository.GetByIdAsync("\u4E2D\u56FD", Ct)).Should().BeNull();
        (await repository.GetByIdAsync("??", Ct)).Should().NotBeNull("保存された値では引けるべき");
    }

    /// <summary>
    /// 消す 3 行の最後が保存先に持つ一意な値を、先に並ぶ新しい行が取る。手元の値は古いので、保存先の値をキーで読めなければ、
    /// 新しい行の挿入が先に出て一意制約で断られる
    /// </summary>
    private async Task CheckRemovedTogetherAsync(string key)
    {
        var (collation, hasText, before, _) = Collations[key];
        await CreateTableAsync(collation, hasText);
        await fixture.ExecuteAsync(
            $"""
            CREATE UNIQUE INDEX [UQ_code_page_texts_label] ON [code_page_texts] ([label]) WHERE [label] IS NOT NULL;
            INSERT INTO [code_page_texts] ([code], [label]) VALUES
                (N'{before}1', N'one'), (N'{before}2', N'two'), (N'{before}3', N'three');
            """,
            Ct
        );
        var repository = CreateRepository();
        var added = new CodePageTextEntity { Code = "added", Label = "three" };
        added.MarkAdded();
        var removed = Enumerable
            .Range(1, 3)
            .Select(number => new CodePageTextEntity
            {
                Code = $"{before}{number}",
                Label = $"stale{number}",
            })
            .ToList();
        removed.ForEach(row => row.MarkRemoved());

        (await repository.SaveAsync([added, .. removed], cancellationToken: Ct))
            .Count.Should()
            .Be(4);

        (await repository.GetAllAsync(Ct))
            .Select(row => row.Code)
            .Should()
            .BeEquivalentTo("other", "added");
    }

    private CodePageTextRepository CreateRepository() =>
        new(new SqlConnectionFactory(fixture.ConnectionString));

    /// <summary>列の照合順序をそろえた表を作り、書く相手でない行を 1 つ入れる</summary>
    private async Task CreateTableAsync(string collation, bool hasText)
    {
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                CREATE TABLE [code_page_texts] (
                    [code] varchar(20) COLLATE {collation} NOT NULL CONSTRAINT [PK_code_page_texts] PRIMARY KEY,
                    [name] varchar(20) COLLATE {collation} NULL,
                    [fixed_name] char(20) COLLATE {collation} NULL,
                    [long_name] varchar(8000) COLLATE {collation} NULL,
                    [body] varchar(max) COLLATE {collation} NULL,
                    [legacy_body] {(hasText ? $"text COLLATE {collation}" : "nvarchar(max)")} NULL,
                    [label] nvarchar(20) NULL
                );
                INSERT INTO [code_page_texts] ([code], [name]) VALUES (N'other', N'other');
                """
            ),
            Ct
        );
    }

    /// <summary>書いた文字が、キーと Unicode でない型の列の全部にそのまま残り、そのキーで引ける</summary>
    private async Task CheckWrittenTextAsync(string key, CodePageTextEntry entry)
    {
        var (collation, hasText, before, after) = Collations[key];
        await CreateTableAsync(collation, hasText);

        // 更新と削除の相手の行は、クライアントのコードページを通らないリテラルで入れる
        if (
            entry
            is not (
                CodePageTextEntry.Insert
                or CodePageTextEntry.SaveAdded
                or CodePageTextEntry.BulkInsert
            )
        )
        {
            await fixture.ExecuteAsync(
                $"INSERT INTO [code_page_texts] ([code], [name]) VALUES (N'{before}', N'{before}')",
                Ct
            );
        }

        var repository = CreateRepository();

        switch (entry)
        {
            case CodePageTextEntry.Insert:
                await repository.InsertAsync(Row(before, before), Ct);
                break;
            case CodePageTextEntry.SaveAdded:
                var added = Row(before, before);
                added.MarkAdded();
                await repository.SaveAsync(added, cancellationToken: Ct);
                break;
            case CodePageTextEntry.BulkInsert:
                await repository.BulkInsertAsync([Row(before, before)], cancellationToken: Ct);
                break;
            case CodePageTextEntry.Update:
                (await repository.UpdateAsync(Row(before, after), cancellationToken: Ct))
                    .Should()
                    .BeTrue();
                break;
            case CodePageTextEntry.SaveModified:
                var modified = await repository.GetByIdAsync(before, Ct);
                modified.Should().NotBeNull();
                Fill(modified!, after);
                modified!.MarkUpdated();
                await repository.SaveAsync(modified, cancellationToken: Ct);
                break;
            case CodePageTextEntry.Delete:
                (await repository.DeleteAsync(before, Ct)).Should().BeTrue();
                break;
            case CodePageTextEntry.SaveRemoved:
                var removed = await repository.GetByIdAsync(before, Ct);
                removed.Should().NotBeNull();
                removed!.MarkRemoved();
                await repository.SaveAsync(removed, cancellationToken: Ct);
                break;
            default:
                throw new InvalidOperationException($"口 {entry} の流し方が無い");
        }

        // 相手でない行はどの口でも変わらない
        var stored = (await repository.GetAllAsync(Ct)).ToDictionary(row => row.Code);
        stored["other"].Name.Should().Be("other");

        if (entry is CodePageTextEntry.Delete or CodePageTextEntry.SaveRemoved)
        {
            stored.Keys.Should().Equal("other");

            return;
        }

        var expected = entry is CodePageTextEntry.Update or CodePageTextEntry.SaveModified
            ? after
            : before;
        stored.Keys.Should().BeEquivalentTo("other", before);
        Texts(stored[before]).Should().AllBe(expected);

        var byKey = await repository.GetByIdAsync(before, Ct);
        byKey.Should().NotBeNull("保存したキーで引けるべき");
        Texts(byKey!).Should().AllBe(expected);
    }

    /// <summary>キーのほかの文字列の列の値（<c>char</c> の列は後ろに詰まった空白を落とす）</summary>
    private static string?[] Texts(CodePageTextEntity row) =>
        [row.Name, row.FixedName?.TrimEnd(' '), row.LongName, row.Body, row.LegacyBody, row.Label];

    private static CodePageTextEntity Row(string code, string text)
    {
        var entity = new CodePageTextEntity { Code = code };
        Fill(entity, text);

        return entity;
    }

    private static void Fill(CodePageTextEntity entity, string text)
    {
        entity.Name = text;
        entity.FixedName = text;
        entity.LongName = text;
        entity.Body = text;
        entity.LegacyBody = text;
        entity.Label = text;
    }
}
