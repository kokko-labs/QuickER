using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.SqlServer;

namespace QuickER.Tests.Provider;

/// <summary>
/// 型の綴りの総当たり：図に書ける綴りと、その綴りで作った列を取り込むと返る表記（正規化の結果）を、型マッパーと型カタログが同じ型として読むか
/// </summary>
/// <remarks>
/// <para>
/// 綴りは、型カタログの選択肢と型名の別名の表の全部の名前 × 引数 × 後ろの語・配列の全積で、手で選ばない。別名を足すと自動で対象に入る。
/// DB が断る綴り（<c>int(36)</c> など）も混ざるが、3 つの部品が同じ答えを返すことは DB が受けるかに依らない。
/// </para>
/// <para>
/// 正規化が省いた引数を補う（<c>decimal</c> → <c>decimal(10,0)</c>）のは同じ型なので、長さ・精度は両側を書き出して正規化した表記で比べる。
/// 書き出せない側がある組（長さの無い固定長・上限を超える桁）は、正規型の種類だけを比べる。
/// </para>
/// </remarks>
internal static class DialectTypeSpellingSweep
{
    /// <summary>名前の後ろへ付ける引数（無し・真偽値の幅・小数秒・既定の幅・単精度と倍精度の境・スケール・固定長の Guid）</summary>
    private static readonly string[] Arguments =
    [
        "",
        "(1)",
        "(3)",
        "(5)",
        "(10)",
        "(10,0)",
        "(10,2)",
        "(24)",
        "(25)",
        "(36)",
        "(53)",
    ];

    /// <summary>方言の綴りの全部（重複なし）</summary>
    /// <param name="dialect">方言</param>
    public static IReadOnlyList<string> SpellingsOf(string dialect)
    {
        var choices = DialectTypeAxis.Get(dialect).Catalog.DataTypes;
        var bareNames = choices
            .Select(choice => choice.Split('(')[0].Trim())
            .Concat(AliasesOf(dialect))
            .Distinct(StringComparer.Ordinal);

        return
        [
            .. choices
                .Concat(bareNames.SelectMany(name => Arguments.Select(argument => name + argument)))
                .SelectMany(spelling => TailsOf(dialect).Select(tail => spelling + tail))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>その方言の DDL へ書けるはずの綴り（図に書ける綴り・正規化した表記・取込の表記の行の表記）</summary>
    /// <param name="dialect">方言</param>
    /// <remarks>
    /// 後ろの語まで含む名前（<c>timestamp with time zone</c>）へ引数か別の語をさらに付けた綴りは、型の書き方でないので除く
    /// （引数は名前と後ろの語の間に書く）。
    /// </remarks>
    public static IReadOnlyList<string> WritableSpellingsOf(string dialect)
    {
        var adapter = DialectTypeAxis.Get(dialect);
        var choices = adapter.Catalog.DataTypes;
        var tails = TailsOf(dialect);

        // 選択肢の引数は名前の途中にもある（TIMESTAMP(6) WITH TIME ZONE）。引数を付け直すのは、引数の無い名前だけ
        var bareNames = choices
            .Where(choice => !choice.Contains('(', StringComparison.Ordinal))
            .Concat(choices.Where(choice => choice.EndsWith(')')).Select(NameBeforeArguments))
            .Concat(AliasesOf(dialect))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var written = bareNames
            .Where(name => !EndsWithTail(name))
            .SelectMany(name => Arguments.Select(argument => name + argument))
            .SelectMany(spelling => tails.Select(tail => spelling + tail))
            .Concat(
                bareNames
                    .Where(EndsWithTail)
                    .SelectMany(name =>
                        tails
                            .Where(tail => tail.Length == 0 || tail.StartsWith('['))
                            .Select(tail => name + tail)
                    )
            )
            .Concat(choices)
            .ToList();
        var imported = DialectTypeRows
            .Table.Where(row =>
                row.Input.Facet == DialectTypeFacets.ImportSpelling
                && row.Input.Expected.ContainsKey(dialect)
            )
            .Select(row => adapter.ImportedSpelling((ImportedType)row.Input.Input!));

        return
        [
            .. written
                .Concat(written.Select(adapter.Normalize))
                .Concat(imported)
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>後ろの引数を除いた名前（途中に引数のある名前は、その引数を残す）</summary>
    private static string NameBeforeArguments(string choice) =>
        choice[..choice.LastIndexOf('(')].Trim();

    /// <summary>名前が後ろの語の並びで終わるか（途中に引数のある名前も）</summary>
    private static bool EndsWithTail(string name) =>
        name.Contains('(', StringComparison.Ordinal)
        || DialectTypeRows.TypeTails.Any(tail =>
            name.EndsWith($" {tail}", StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>綴りごとの食い違い（空なら全部同じ）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="spellings">綴り</param>
    public static IReadOnlyList<string> Mismatches(string dialect, IReadOnlyList<string> spellings)
    {
        var provider = DialectTypeAxis.Get(dialect).Provider;
        var problems = new List<string>();

        foreach (var spelling in spellings)
        {
            var imported = provider.GetSyncCapabilities(null).NormalizeTypeNotation(spelling);
            var written = Describe(provider, spelling);
            var read = Describe(provider, imported);

            if (
                written.CSharp != read.CSharp
                || written.Kind != read.Kind
                || (
                    written.Native is not null
                    && read.Native is not null
                    && written.Native != read.Native
                )
            )
            {
                problems.Add($"{spelling} → {imported}：{written} / {read}");
            }
        }

        return problems;
    }

    /// <summary>型マッパーと型カタログが読んだ型</summary>
    /// <param name="CSharp">型マッパーの答え（C# の型・代替の string か・無制限のバイナリか・EF Core の列の型）</param>
    /// <param name="Kind">正規型の種類（解析できなければ null）</param>
    /// <param name="Native">正規型を書き出して正規化した表記（書き出せなければ null）</param>
    private sealed record Reading(string CSharp, CanonicalTypeKind? Kind, string? Native);

    /// <summary>型マッパーと型カタログで綴りを読む</summary>
    private static Reading Describe(IDatabaseProvider provider, string dataType)
    {
        var entity = new Entity { TableName = "t" };
        var column = new Column { Name = "c", DataType = dataType };
        entity.Columns.Add(column);
        var diagram = new ErDiagram();
        diagram.Entities.Add(entity);
        var mapped = provider.TypeMapper.ResolveColumnTypes(diagram)[column.Id];
        var efType = mapped.EfCoreColumnType is { } text
            ? provider.GetSyncCapabilities(null).NormalizeTypeNotation(text)
            : "-";
        var csharp =
            $"{mapped.TypeName} fallback={mapped.IsFallbackType} unbounded={mapped.IsUnboundedBinary} ef={efType}";

        if (!provider.TypeCatalog.TryParse(dataType, out var canonical))
        {
            return new Reading(csharp, null, null);
        }

        var native = provider.TypeCatalog.TryFormat(canonical, out var formatted)
            ? provider.GetSyncCapabilities(null).NormalizeTypeNotation(formatted)
            : null;

        return new Reading(csharp, canonical.Kind, native);
    }

    /// <summary>方言の型名の別名（SQLite は正規化が別名を書き換えない）</summary>
    private static IEnumerable<string> AliasesOf(string dialect) =>
        dialect switch
        {
            DialectNames.SqlServer => SqlServerTypeNotation.TypeNameAliases.Keys,
            DialectNames.PostgreSql => PostgreSqlTypeNotation.TypeNameAliases.Keys,
            DialectNames.MySql => MySqlTypeNotation.TypeNameAliases.Keys,
            DialectNames.Oracle => OracleTypeNotation.TypeNameAliases.Keys,
            DialectNames.Sqlite => [],
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

    /// <summary>方言の型の後ろに付けられる語と配列</summary>
    private static string[] TailsOf(string dialect) =>
        dialect switch
        {
            DialectNames.MySql =>
            [
                "",
                " unsigned",
                " signed",
                " zerofill",
                " unsigned zerofill",
                " zerofill unsigned",
                " byte",
            ],
            DialectNames.PostgreSql =>
            [
                "",
                "[]",
                "[][]",
                "[3]",
                " array",
                " array[3]",
                " with time zone",
                " without time zone",
            ],
            DialectNames.SqlServer or DialectNames.Oracle or DialectNames.Sqlite => [""],
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };
}
