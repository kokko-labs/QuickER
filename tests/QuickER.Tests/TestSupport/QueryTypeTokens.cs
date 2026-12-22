using QuickER.CodeGen.CSharp.Queries;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;

namespace QuickER.Tests.TestSupport;

/// <summary>ER 図のツールへ渡す、5 方言を登録した型トークンの判定</summary>
internal static class QueryTypeTokens
{
    /// <summary>5 方言を登録した判定（呼ぶたびに作る＝製品のコードを型の静的な初期化で走らせない）</summary>
    public static IQueryTypeTokenResolver All =>
        new RegistryQueryTypeTokenResolver(
            new DatabaseProviderRegistry([
                new SqlServerProvider(),
                new PostgreSqlProvider(),
                new MySqlProvider(),
                new OracleProvider(),
                new SqliteProvider(),
            ])
        );
}
