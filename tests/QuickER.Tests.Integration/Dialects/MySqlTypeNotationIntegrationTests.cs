using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Provider.MySql;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>
/// MySQL の型表記の閉包（図に書いた表記で同期 → 取り込み直す → 差分 0）を実 DB で確かめる統合テスト
/// </summary>
/// <remarks>
/// 型の選択肢と <see cref="MySqlTypeCatalog.TryFormat"/> の全表記について、
/// <see cref="MySqlTypeNotation.Normalize"/> した表記が取込の表記と一致し、取り込み直した後の差分に
/// AlterColumn が残らないことを固定する（判定の本体は <see cref="TypeNotationClosure"/>）。
/// </remarks>
[Trait("Category", "Integration")]
[Collection(MySqlContainerCollection.Name)]
[Trait("RequiresDocker", "true")]
public sealed class MySqlTypeNotationIntegrationTests(MySqlContainerFixture fixture)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>
    /// 選択肢と TryFormat の全表記で表を作って取り込み直すと、正規化した図の表記と取込の表記が一致し、
    /// 差分に AlterColumn が残らないことを検証する
    /// </summary>
    [Fact(DisplayName = "[Integration] MySQL: 選択肢と TryFormat の全表記で同期→再取込→差分 0")]
    public async Task TypeNotation_IsClosedUnderSyncAndImport()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);

        var provider = new MySqlProvider();
        // 選択肢と TryFormat の表記に加え、指摘で実際に食い違った綴り（図に手で書かれ得る別表記）も確かめる
        var types = TypeNotationClosure
            .CandidateTypes(provider.TypeCatalog, TypeNotationClosure.DefaultSamples)
            .Concat(["decimal", "numeric", "decimal(12)", "numeric(12,2)"])
            // 小数秒の精度 0 を明示した日時（取込は精度を書かない）
            .Concat(["datetime(0)", "time(0)", "timestamp(0)"])
            // 型カタログが解析する型（mediumint・year・tinytext・tinyblob）も、取込の表記のまま閉じること
            .Concat(["mediumint", "mediumint unsigned", "year", "tinytext", "tinyblob"])
            // 型名の別名の全部（表に別名を足せば実 DB でも確かめる。可変長の文字列は長さが要る）
            .Concat(
                MySqlTypeNotation.TypeNameAliases.Select(alias =>
                    alias.Value == "varchar" ? $"{alias.Key}(10)" : alias.Key
                )
            )
            // 引数・表示幅・修飾語を省くか付けた別表記
            .Concat([
                "fixed(10)",
                "fixed(10,2)",
                "fixed(10,2) unsigned",
                "fixed(10,2) zerofill",
                "dec(10,2)",
                "integer unsigned",
                "integer(11)",
                "double precision unsigned",
                "double precision(10,2)",
                "real(10,2)",
                "nchar(3)",
                "national char(3)",
                "character(3)",
                "nchar(36)",
                "national character(10)",
                "national character(36)",
                "national character varying(36)",
                "char(4) byte",
                "char(36) byte",
                "varchar(4) byte",
                "tinytext byte",
                "text byte",
                "mediumtext byte",
                "long byte",
                "longtext byte",
                "char byte",
                "int4 unsigned",
                "int1(1)",
                "int1(4)",
                "int1 unsigned",
                "int4(11)",
                "int8 unsigned",
                "float4(24)",
                "float4(25)",
                "float8 unsigned",
                "int(11)",
                "int(11) unsigned",
                "int(10) unsigned",
                "tinyint(4)",
                "tinyint(2)",
                "tinyint(1) unsigned",
                "tinyint(1) signed",
                "smallint(6)",
                "mediumint(9)",
                "bigint(20)",
                "bigint(20) unsigned",
                "int signed",
                "decimal(10,2) signed",
                "decimal(10,2) zerofill",
                "decimal(10,2) zerofill unsigned",
                "int(5) zerofill",
                "int(5) unsigned zerofill",
                "int(10) unsigned zerofill",
                "tinyint(1) unsigned zerofill",
                "float zerofill",
                "double(10,2) zerofill",
                "bit",
                "char",
                "binary",
                "year(4)",
                "float(10)",
                "float(24)",
                "float(25)",
                "float(53)",
                "float(25) unsigned",
                "float(10,2)",
                "float(30,2)",
                "double(10,2)",
                // enum / set の値の中に型の綴りがあっても変えないこと
                "enum('int(11)')",
                "set('fixed','real')",
                // 空白だけが違う別表記（値の中の空白とカンマは変えないこと）
                "varchar (10)",
                "varchar( 10 )",
                "nvarchar (10)",
                "varbinary (16)",
                "decimal (10, 2)",
                "int  unsigned",
                "enum( 'a' , 'b' )",
                "enum('a , b' , 'c')",
                "set ('it''s', 'b')",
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
