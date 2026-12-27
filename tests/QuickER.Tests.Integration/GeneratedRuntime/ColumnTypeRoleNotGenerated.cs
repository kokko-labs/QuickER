using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 型 × 役割の組のうち、保存先で動かす段が流さない組と、製品の DDL のまま流さない組の宣言
/// （QuickER.Tests にもリンクで入るので、Integration の型を cref でも参照しない）
/// </summary>
/// <remarks>
/// 純粋なデータ（Engines の型と BCL だけを参照する）。流さない組の Id は、組の割り当て（<c>ColumnTypeRoleCells</c>）が答える理由と
/// 2 方向に照合する。
/// </remarks>
internal static class ColumnTypeRoleNotGenerated
{
    /// <summary>生成が断る組</summary>
    public const string RefusedByGenerator = "refused-by-generator";

    /// <summary>SQLite の、主キーでない採番の列</summary>
    public const string SqliteNonKeyIdentity = "sqlite-non-key-identity";

    /// <summary>PostgreSQL の図に書けない型</summary>
    public const string PostgreSqlMissingType = "postgresql-missing-type";

    /// <summary>PostgreSQL の、整数でない採番の列</summary>
    public const string PostgreSqlNonIntegerIdentity = "postgresql-non-integer-identity";

    /// <summary>製品の DDL のままの、DB が値を作る列</summary>
    public const string DatabaseMadeColumnFromDiagramDdl = "database-made-column-from-diagram-ddl";

    private static readonly string[] Feature = ["ColumnTypeRole"];

    /// <summary>宣言</summary>
    public static NotGeneratedDeclaration Declaration { get; } =
        new(
            "ColumnTypeRoleCells",
            [ProtectionNames.EnginePart(EngineIds.GeneratedRuntime, "ColumnTypeRole")],
            [
                NotGenerated
                    .Accepted(
                        RefusedByGenerator,
                        "生成が断る組（除外した無制限バイナリと行バージョンの主キー）",
                        "生成物が無いので動かせない。断ることと断る理由は、同じ組を流す生成の段が照合する",
                        "`CodegenConfig/ColumnRoles`"
                    )
                    .InCells(Feature, "InMemory", "AdoSqlite", "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        SqliteNonKeyIdentity,
                        "主キーでない採番の列",
                        "SQLite が採番するのは INTEGER PRIMARY KEY だけで、主キーでない列に値を採番する定義を書けない。生成・コンパイル・EF Core のモデルの段は同じ組を流す",
                        "`CodegenConfig/ColumnRoles`"
                    )
                    .InCells(Feature, "AdoSqlite"),
                NotGenerated
                    .Accepted(
                        PostgreSqlMissingType,
                        "PostgreSQL の図に書けない C# の型（byte・sbyte・ushort・uint・ulong・長さのあるバイナリ・行バージョン）の列（参照する側の列を含む）",
                        "PostgreSQL の型マッパーはこの C# の型を返す型を持たないので、図がその列を持てない（型の水準の綴りと型マッパーは生成の段が 2 方向に照合する）",
                        "`CodegenConfig/ColumnRoles`"
                    )
                    .InCells(Feature, "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        PostgreSqlNonIntegerIdentity,
                        "整数でない採番の列（bool・float・double・decimal）",
                        "PostgreSQL の IDENTITY は smallint・integer・bigint の列だけが持てる",
                        "`CodegenConfig/ColumnRoles`"
                    )
                    .InCells(Feature, "EfCorePostgreSql"),
                NotGenerated
                    .Accepted(
                        DatabaseMadeColumnFromDiagramDdl,
                        "図から作った DDL のままの表の、DB が値を作る列（計算列と、型の綴りだけでは採番しない列）",
                        "図は計算の式と採番の定義を持たず、製品の DDL はその列を普通の列として作る。組は対象の列の 1 行を式か採番つきの定義へ書き換えた試験用の DDL で流すので、製品の DDL をそのまま流したことにはならない（PostgreSQL の `serial` の仲間の列は、製品の DDL のまま流す）",
                        "`ComputedColumnAdoSqliteDiagramDdlRuntimeTests`"
                    )
                    .InCells(Feature, "AdoSqlite", "EfCorePostgreSql"),
            ]
        )
        {
            NoAreaReason =
                "列の型と役割の組の、生成物の全部の操作（保存・取得・事前チェック・複製・転送・EditModel）を照らし、今の台帳の領域（値の束縛・同期の計画・同期のエンジン・SQLite の判定）の軸で答える形でない",
            Matrix = NotGeneratedMatrix.Runtime,
        };
}
