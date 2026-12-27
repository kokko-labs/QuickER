using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Provider.PostgreSql;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// PostgreSQL の型表記の閉包（図に書いた表記で同期 → 取り込み直す → 差分 0）を実 DB で確かめる統合テスト
/// </summary>
/// <remarks>
/// 型の選択肢と <see cref="PostgreSqlTypeCatalog.TryFormat"/> の全表記について、
/// <see cref="PostgreSqlTypeNotation.Normalize"/> した表記が取込の表記と一致し、取り込み直した後の差分に
/// AlterColumn が残らないことを固定する（判定の本体は <see cref="TypeNotationClosure"/>）。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(PostgreSqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class PostgreSqlTypeNotationIntegrationTests(PostgreSqlContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 選択肢と TryFormat の全表記で表を作って取り込み直すと、正規化した図の表記と取込の表記が一致し、
    /// 差分に AlterColumn が残らないことを検証する
    /// </summary>
    [Fact(
        DisplayName = "[Integration] PostgreSQL: 選択肢と TryFormat の全表記で同期→再取込→差分 0"
    )]
    public async Task TypeNotation_IsClosedUnderSyncAndImport()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var provider = new PostgreSqlProvider();
        // 選択肢と TryFormat の表記に加え、指摘で実際に食い違った綴り（図に手で書かれ得る別表記）も確かめる
        var types = TypeNotationClosure
            .CandidateTypes(provider.TypeCatalog, TypeNotationClosure.DefaultSamples)
            .Concat(["timestamp", "timestamptz", "time", "numeric(18,0)", "timestamp(3)"])
            // 型名の別名の全部（表に別名を足せば実 DB でも確かめる）と、その配列
            .Concat(PostgreSqlTypeNotation.TypeNameAliases.Keys)
            // （採番の略記は型の名前でなく、DB が配列の要素に使うことを断る）
            .Concat(
                PostgreSqlTypeNotation
                    .TypeNameAliases.Keys.Where(alias =>
                        !alias.Contains("serial", StringComparison.Ordinal)
                    )
                    .Select(alias => $"{alias}[]")
            )
            // 引数を付けるか省いた別表記・空白だけが違う別表記・配列の次元
            .Concat([
                "decimal(10)",
                "decimal(10,0)",
                "decimal(10,2)",
                "decimal(10,-2)",
                "char",
                "bit",
                "bit(8)",
                "varbit(8)",
                "bit varying (16)",
                "character(10)",
                "bpchar(10)",
                "nchar(10)",
                "national character(10)",
                "national character varying(10)",
                "char varying(10)",
                "national char(10)",
                "national char varying(10)",
                "nchar varying(10)",
                "dec(10,2)[]",
                "dec(10,2)",
                "float(1)",
                "float(24)",
                "float(25)",
                "float(53)",
                "float(24)[]",
                "timetz(3)",
                "time(3) with time zone",
                "time ( 3 )  with  time zone",
                "time(3) without time zone",
                "timestamp (3) with time zone",
                "varchar (10)",
                "varchar( 10 )",
                "character  varying(10)",
                "numeric(10, 2)",
                "numeric( 10 , -2 )",
                "double  precision",
                "interval day to second(3)",
                "varchar (10)[]",
                "decimal(10,2)[]",
                "integer[][]",
                "integer [] []",
                "integer array",
                "integer[3]",
                "integer[3][3]",
                "integer ARRAY[3]",
                "varchar(10) array",
                "varchar(10)[3]",
                // 小数秒の桁が 6 を超える宣言（DB が 6 へ丸める）
                "timestamp(7)",
                "timestamp(10)",
                "timestamp(7) without time zone",
                "timestamptz(7)",
                "timestamp(9) with time zone",
                "time(7)",
                "timetz(7)",
                "time(9) with time zone",
                "interval(7)",
                "interval second(7)",
                "interval day to second(10)",
                "timestamp(7)[]",
                "timestamptz(10)[]",
                "time(7)[]",
                "timetz(9)[]",
                "interval(7)[]",
                "interval day to second(7)[]",
            ])
            // 方言切替が Oracle の INTEGER から書く型も閉じること
            .Append(TypeNotationClosure.ConvertedOracleInteger(provider))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await TypeNotationClosure.AssertClosedAsync(
            provider,
            fixture.ToDbConnectionSettings(),
            types,
            "tn_",
            Ct
        );
    }
}
