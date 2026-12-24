using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 値の往復の生成器（<c>BackendParitySqlServerValueGenerator</c>）が作らない形の宣言
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>純粋なデータ（Engines の型と BCL だけを参照する）。</remarks>
internal static class BackendParitySqlServerValueNotGenerated
{
    private static readonly string[] Feature = ["BackendParity"];

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "BackendParitySqlServerValueGenerator",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ParityValuesSqlServer")],
            [
                NotGenerated
                    .Accepted(
                        "utf8-collation-varchar",
                        "UTF-8 の照合順序の varchar の列",
                        "UTF-8 の照合順序では列の長さがバイトで数えられる。フィクスチャは既定の照合順序（コードページ 1252）だけを使い、期待の長さと置き換えの規則もその照合順序のもの。UTF-8 と日本語の照合順序の列へ QuickER 版が書いた文字がそのまま残ることは、単体の表が見る（EF Core 版は EF Core のプロバイダが varchar で送るので ? になる。台帳の項目 m7-sm3-sqlserver-code-page-text）",
                        "`table:SqlServerCodePageText`"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
                NotGenerated
                    .Accepted(
                        "varchar-excess-mapped-to-space",
                        "Unicode でない列で、長さを超えた分がコードページで半角の空白へ置き換わる文字（全角の空白など）の値",
                        "答えが列のコードページと口（行単位か BulkInsert か）で決まり、サーバーの置き換えの表を写さないと期待を組めない。全角の空白を既定と日本語の照合順序の列へ書く形は、単体の表が見る",
                        "`table:SqlServerCodePageText`"
                    )
                    .InCells(Feature, "AdoSqlServer", "EfCoreSqlServer"),
            ]
        )
        {
            NoAreaReason =
                "保存の手（CRUD・グラフ保存・フック）の実装先どうしの一致で、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
