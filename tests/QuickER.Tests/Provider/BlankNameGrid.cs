using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Provider;

/// <summary>名前の形が、DDL と同期で正しく扱われるかの総当たり</summary>
/// <remarks>
/// <para>
/// 期待：名前の無い表と列は、入口が断るか、計画が外して名指しする。名前の無い制約は既定の名前で作る。どの形でも、空の識別子を
/// SQL に書かない。SQLite だけは空の名前の表と列を作れるので、断らずに書き、作った DB を取り込み直した差分が空になることを求める。
/// </para>
/// <para>
/// 空の識別子は SQL の文字から探す（方言の引用符の間が空か空白だけ）。製品の引用の関数と名前の検査は使わない。
/// 名指しは、同じ組のふつうの名前には出ない警告があるかで見る（警告の種類は決めない）。
/// </para>
/// <para>DB がその文を断るかは見ない（断られた後に残る物は実 DB で確かめる）。</para>
/// </remarks>
internal static partial class BlankNameGrid
{
    /// <summary>次元表と台帳の範囲</summary>
    public const string Scope = "blank-names";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.Dialect,
            [
                new Factor(
                    "Dialect",
                    [.. DialectNames.All.Select(name => new Level(name))],
                    "方言"
                ),
                Levels<BlankNameSubject>("Subject", "名前の形を変える物"),
                Levels<NameForm>("Form", "名前の形"),
                Levels<BlankNameEntry>("Entry", "名前を SQL へ書く入口"),
                Levels<BlankNameRebuild>("Rebuild", "同じ同期で外して付け直す、ほかの物"),
            ],
            null,
            IsValid
        );

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.Dialect,
            "BlankNames",
            "空の名前の総当たり（5 方言 × 名前を持つ物 × 名前の形 × DDL と同期の入口 × ほかの制約の付け直し）",
            Table,
            0,
            [
                "tests/QuickER.Tests/Provider/BlankNameGrid.cs",
                "tests/QuickER.Tests/Provider/BlankNameGrid.Cases.cs",
                "tests/QuickER.Tests/Provider/BlankNameKnownFailures.cs",
                "tests/QuickER.Tests/Provider/BlankNameTests.cs",
                "tests/QuickER.Tests/TestSupport/NameForms.cs",
            ],
            [
                "src/QuickER.Provider",
                "src/QuickER.Provider.SqlServer",
                "src/QuickER.Provider.PostgreSql",
                "src/QuickER.Provider.MySql",
                "src/QuickER.Provider.Oracle",
                "src/QuickER.Provider.Sqlite",
            ]
        );

    /// <summary>組の因子</summary>
    public static Dictionary<string, string> Assign(BlankNameCase blankCase) =>
        new(StringComparer.Ordinal)
        {
            ["Dialect"] = blankCase.Dialect,
            ["Subject"] = blankCase.Subject.ToString(),
            ["Form"] = blankCase.Form.ToString(),
            ["Entry"] = blankCase.Entry.ToString(),
            ["Rebuild"] = blankCase.Rebuild.ToString(),
        };

    /// <summary>1 組を流し、食い違い（無ければ null）を返す</summary>
    public static async Task<string?> RunAsync(
        BlankNameCase blankCase,
        CancellationToken cancellationToken
    )
    {
        var adapter = DialectDdlAxis.Get(blankCase.Dialect);
        var (live, target) = Diagrams(blankCase);
        string sql;
        IReadOnlyList<string> warnings;

        try
        {
            (sql, warnings) = Produce(adapter.Provider, blankCase.Entry, live, target);
        }
        catch (InvalidOperationException)
        {
            return !NameForms.IsBlank(blankCase.Form) || IsConstraint(blankCase.Subject)
                    ? "作れる名前を断った"
                : AcceptsBlankName(blankCase) ? "作れる空の名前を断った"
                : null;
        }

        if (MissesRebuild(blankCase, sql))
        {
            return "付け直しの組なのに、付け直す物を外していない";
        }

        var hasEmpty = HasEmptyIdentifier(sql, adapter);

        // 修飾の無い形だけを実ファイルで流す。ふつうの名前も流す（それが通ることが、空の名前の食い違いを読む前提になる）
        if (AcceptsBlankName(blankCase))
        {
            var difference = await SqliteDifferenceAsync(
                adapter.Provider,
                live,
                target,
                sql,
                cancellationToken
            );

            if (difference is not null)
            {
                return hasEmpty ? $"空の識別子を SQL に書き、{difference}" : difference;
            }

            if (hasEmpty)
            {
                return null;
            }
        }

        if (hasEmpty)
        {
            return "空の識別子を SQL に書いた";
        }

        if (IsConstraint(blankCase.Subject))
        {
            var name = Name(blankCase);
            return sql.Contains(name, StringComparison.Ordinal)
                ? null
                : "制約を作る文も名指しも無い";
        }

        if (!NameForms.IsBlank(blankCase.Form))
        {
            return null;
        }

        var (ordinaryLive, ordinaryTarget) = Diagrams(blankCase with { Form = NameForm.Ordinary });
        var usual = Produce(adapter.Provider, blankCase.Entry, ordinaryLive, ordinaryTarget);

        return warnings.Except(usual.Warnings).Any() ? null : "名前の無い物が名指しなしに消えた";
    }

    /// <summary>DB が、空の名前の表と列を作れる組か（SQLite の、修飾の無い名前）</summary>
    /// <remarks>SQLite はスキーマを持てないので、修飾した名前の表は、どの形でも作れない。</remarks>
    private static bool AcceptsBlankName(BlankNameCase blankCase) =>
        blankCase.Dialect == DialectNames.Sqlite
        && blankCase.Subject
            is not (BlankNameSubject.TableAfterSchema or BlankNameSubject.SchemaBeforeTable);

    /// <summary>SQL の注記を除いた文字に、引用符の間が空か空白だけの識別子があるか</summary>
    /// <remarks>
    /// 引用符を二重にした綴り（識別子の中の引用符）は、この図の名前が引用符を含まないので現れない。ただし、名前を SQL の中で
    /// 引用する文（MySQL の <c>REPLACE(@fk, '`', '``')</c>）は、二重にした引用符だけの文字列リテラルを持つので、先に除く。
    /// </remarks>
    private static bool HasEmptyIdentifier(string sql, DialectDdlAdapter adapter) =>
        Regex.IsMatch(
            Comment()
                .Replace(sql, string.Empty)
                .Replace(
                    $"'{adapter.OpenQuote}{adapter.CloseQuote}'",
                    string.Empty,
                    StringComparison.Ordinal
                ),
            $@"{Regex.Escape(adapter.OpenQuote)}[ ]*{Regex.Escape(adapter.CloseQuote)}",
            RegexOptions.CultureInvariant
        );

    [GeneratedRegex("--[^\r\n]*", RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    /// <summary>SQLite の実ファイルで流し、取り込み直した図との違い（無ければ null）を返す</summary>
    private static async Task<string?> SqliteDifferenceAsync(
        IDatabaseProvider provider,
        ErDiagram live,
        ErDiagram target,
        string sql,
        CancellationToken cancellationToken
    )
    {
        using var folder = new TestTempFolder();
        var connectionString = $"Data Source={Path.Combine(folder.Path, "blank.db")};Pooling=False";

        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            foreach (
                var script in live.Entities.Count == 0
                    ? [sql]
                    : new[] { provider.DdlGenerator.Build(live), sql }
            )
            {
                await using var command = connection.CreateCommand();
                command.CommandText = script;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }
        catch (SqliteException)
        {
            return "DB が断った";
        }

        var imported = await provider.SchemaImporter.ImportAsync(
            connectionString,
            tableSchema: null,
            30,
            cancellationToken
        );

        try
        {
            var left = new SchemaDiffService()
                .Compute(
                    imported.Entities,
                    imported.Relationships,
                    target.Entities,
                    target.Relationships,
                    provider.GetSyncCapabilities(null),
                    imported.AutoIncrementColumns
                )
                .Items.Select(item => item.Kind)
                .Distinct()
                .Order()
                .ToList();

            return left.Count == 0
                ? null
                : $"取り込み直しても差分が残った（{string.Join("・", left)}）";
        }
        catch (InvalidOperationException)
        {
            return "取り込み直すと差分を組めない";
        }
    }

    /// <summary>割り当て（一部の因子でもよい）を含む組が 1 つでも成り立つか</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment) =>
        All()
            .Any(blankCase =>
            {
                var levels = Assign(blankCase);

                return assignment.All(pair => levels[pair.Key] == pair.Value);
            });

    private static Factor Levels<T>(string name, string description)
        where T : struct, Enum =>
        new(
            name,
            [
                .. Enum.GetValues<T>()
                    .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
            ],
            description
        );
}
