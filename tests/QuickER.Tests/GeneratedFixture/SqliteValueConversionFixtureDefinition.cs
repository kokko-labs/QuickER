using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.CodeGen.CSharp;
using QuickER.Model;
using QuickER.Provider.MySql;
using QuickER.Provider.SqlServer;

namespace QuickER.Tests.GeneratedSqliteValueConversionFixture;

/// <summary>
/// SQLite 方言 × 値オブジェクト（VO）で、<c>Convert.ChangeType</c> が扱えない CLR 型を持つ列を生成するフィクスチャの単一ソース
/// </summary>
/// <remarks>
/// <para>
/// Microsoft.Data.Sqlite は <c>TimeSpan</c> / <c>Guid</c> / <c>DateTimeOffset</c> をいずれも TEXT で格納し、
/// <c>reader.GetValue</c> は string を返す。これらの型は <see cref="IConvertible"/> を実装しないため、
/// 変換を <c>Convert.ChangeType</c> だけに任せると読み戻しが必ず <see cref="InvalidCastException"/> になる
/// （SQL Server は型付きで返すため露見しなかった）。本フィクスチャは、その 3 型を VO の内包値に持つ図を
/// SQLite 方言のQuickER 版 Repository として生成し、行マッピング・生 SQL スカラー・生 SQL 射影の
/// 3 経路が実 DB で読み戻せることを固定する。
/// </para>
/// <para>
/// 図の構成:
/// </para>
/// <list type="bullet">
///   <item><c>time_probes</c>: <c>probe_id</c>（int・PK）／<c>duration</c>（time＝TimeSpan）／
///   <c>session_id</c>（uniqueidentifier＝Guid）／<c>occurred_at</c>（datetimeoffset＝DateTimeOffset）／
///   <c>label</c>（nvarchar(50)・NULL 許容＝対照の string 列）／<c>recorded_at</c>（datetime2・NULL 許容＝DateTime）</item>
///   <item><c>meters</c>・<c>readings</c>: 主キー・外部キー・列・NULL 許容の列が <c>bigint unsigned</c>（ulong）の親子。
///   ドライバが long を超える値を同じビットの負の long で書く列を、取得の口・Include・名前付きクエリで読む</item>
/// </list>
/// <para>
/// <c>recorded_at</c> は IConvertible を実装する DateTime の列で、外部ツールが書いたオフセットつきの TEXT を、
/// 速い読み取り（ドライバの GetDateTime）と値オブジェクトの再ラップ（RawValueConverter）が同じ値に読むことを
/// 確かめるために置く（<c>label</c> は値オブジェクトの最大長の検証に通らない格納値の名指しにも使う）。
/// </para>
/// <para>
/// EditModel / Mapper / EF Core / インメモリ / リモートは交差の焦点でないため生成しない
/// （VO と SQLite 方言エンジンだけを最小構成で焼き付ける）。
/// </para>
/// </remarks>
public static class SqliteValueConversionFixtureDefinition
{
    /// <summary>生成フィクスチャの契約 namespace（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedSqliteValueConversionFixture";

    /// <summary>コミット済みフィクスチャファイル名</summary>
    public const string OutputFileName = "SqliteValueConversionFixture.g.cs";

    /// <summary>
    /// フィクスチャ生成に用いる決定的なオプション。
    /// SQLite 方言のQuickER 版 Repository ＋ 値オブジェクトのみを生成する
    /// </summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = false,
            GenerateMappers = false,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            GenerateEfCoreRepositories = false,
            RepositoryDialects = ["sqlite"],
            SplitFilesByCategory = false,
        };

    // 図の要素 ID は決定的でなければ再生成時に差分が出るため、固定 GUID を用いる。
    private static readonly Guid ProbeEntityId = new("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid ProbePkColId = new("c1000000-0000-0000-0000-000000000002");
    private static readonly Guid ProbeDurationColId = new("c1000000-0000-0000-0000-000000000003");
    private static readonly Guid ProbeSessionColId = new("c1000000-0000-0000-0000-000000000004");
    private static readonly Guid ProbeOccurredColId = new("c1000000-0000-0000-0000-000000000005");
    private static readonly Guid ProbeLabelColId = new("c1000000-0000-0000-0000-000000000006");
    private static readonly Guid ProbeRecordedColId = new("c1000000-0000-0000-0000-000000000007");
    private static readonly Guid MeterEntityId = new("c2000000-0000-0000-0000-000000000001");
    private static readonly Guid MeterPkColId = new("c2000000-0000-0000-0000-000000000002");
    private static readonly Guid MeterTotalColId = new("c2000000-0000-0000-0000-000000000003");
    private static readonly Guid MeterPeakColId = new("c2000000-0000-0000-0000-000000000004");
    private static readonly Guid ReadingEntityId = new("c3000000-0000-0000-0000-000000000001");
    private static readonly Guid ReadingPkColId = new("c3000000-0000-0000-0000-000000000002");
    private static readonly Guid ReadingMeterColId = new("c3000000-0000-0000-0000-000000000003");
    private static readonly Guid RelMeterReadings = new("c4000000-0000-0000-0000-000000000001");
    private static readonly Guid QueryMetersByTotal = new("c5000000-0000-0000-0000-000000000001");
    private static readonly Guid QueryReadingsWithMeter = new(
        "c5000000-0000-0000-0000-000000000002"
    );

    /// <summary>long を超える値を持てる符号なしの型の表記（MySQL の図から SQLite の Repository を生成した形）</summary>
    private const string UnsignedLongType = "bigint unsigned";

    /// <summary>値の変換の検証用 ER 図を決定的に構築する</summary>
    public static ErDiagram Build()
    {
        var probe = new Entity
        {
            Id = ProbeEntityId,
            TableName = "time_probes",
            Columns =
            {
                new Column
                {
                    Id = ProbePkColId,
                    Name = "probe_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                // TimeSpan・Guid・DateTimeOffset はいずれも IConvertible 非実装＝ChangeType では復元できない
                new Column
                {
                    Id = ProbeDurationColId,
                    Name = "duration",
                    DataType = "time",
                    IsNullable = false,
                },
                new Column
                {
                    Id = ProbeSessionColId,
                    Name = "session_id",
                    DataType = "uniqueidentifier",
                    IsNullable = false,
                },
                new Column
                {
                    Id = ProbeOccurredColId,
                    Name = "occurred_at",
                    DataType = "datetimeoffset",
                    IsNullable = false,
                },
                // 対照の NULL 許容 string 列（従来から素通しで読める経路が壊れていないことの確認用）
                new Column
                {
                    Id = ProbeLabelColId,
                    Name = "label",
                    DataType = "nvarchar(50)",
                    IsNullable = true,
                },
                // IConvertible を実装する日時の列（格納値の TEXT の読み方を速い読み取りと再ラップでそろえる確認用）
                new Column
                {
                    Id = ProbeRecordedColId,
                    Name = "recorded_at",
                    DataType = "datetime2",
                    IsNullable = true,
                },
            },
        };

        var meter = new Entity
        {
            Id = MeterEntityId,
            TableName = "meters",
            Columns =
            {
                new Column
                {
                    Id = MeterPkColId,
                    Name = "meter_id",
                    DataType = UnsignedLongType,
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = MeterTotalColId,
                    Name = "total",
                    DataType = UnsignedLongType,
                    IsNullable = false,
                },
                new Column
                {
                    Id = MeterPeakColId,
                    Name = "peak",
                    DataType = UnsignedLongType,
                    IsNullable = true,
                },
            },
        };
        var reading = new Entity
        {
            Id = ReadingEntityId,
            TableName = "readings",
            Columns =
            {
                new Column
                {
                    Id = ReadingPkColId,
                    Name = "reading_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = ReadingMeterColId,
                    Name = "meter_id",
                    DataType = UnsignedLongType,
                    IsForeignKey = true,
                    IsNullable = false,
                },
            },
        };

        return new ErDiagram
        {
            TargetDbms = "sqlite",
            Entities = { probe, meter, reading },
            Relationships =
            {
                new Relationship
                {
                    Id = RelMeterReadings,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = MeterEntityId,
                    TargetEntityId = ReadingEntityId,
                    ColumnPairs = [new(MeterPkColId, ReadingMeterColId)],
                    ConstraintName = "FK_readings_meters",
                    OnDelete = ForeignKeyReferentialAction.Cascade,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
            },
            Queries =
            {
                new QueryDefinition
                {
                    Id = QueryMetersByTotal,
                    EntityId = MeterEntityId,
                    Name = "GetByTotal",
                    Returns = QueryReturnShape.List,
                    Parameters =
                    {
                        new QueryParameter { Name = "total", SourceColumnId = MeterTotalColId },
                    },
                    Condition = "total = @total",
                    Includes =
                    {
                        new QueryInclude
                        {
                            RelationshipId = RelMeterReadings,
                            End = QueryIncludeEnd.Child,
                        },
                    },
                },
                new QueryDefinition
                {
                    Id = QueryReadingsWithMeter,
                    EntityId = ReadingEntityId,
                    Name = "GetWithMeter",
                    Returns = QueryReturnShape.List,
                    OrderBy = { new QueryOrdering { ColumnId = ReadingPkColId } },
                    Includes =
                    {
                        new QueryInclude
                        {
                            RelationshipId = RelMeterReadings,
                            End = QueryIncludeEnd.Parent,
                        },
                    },
                },
            },
        };
    }

    /// <summary>列の C# の型を解決する（符号なしの列だけを MySQL の型マッパーで、ほかの列を既定のフィクスチャと同じ SQL Server の型マッパーで引く）</summary>
    /// <param name="diagram"><see cref="Build"/> の図</param>
    public static IReadOnlyDictionary<Guid, CSharpTypeInfo> ResolveColumnTypes(ErDiagram diagram)
    {
        var types = SqlServerCSharpTypeMapper
            .ResolveColumnTypes(diagram)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var unsignedTypes = MySqlCSharpTypeMapper.ResolveColumnTypes(diagram);

        foreach (var column in diagram.Entities.SelectMany(entity => entity.Columns))
        {
            if (column.DataType == UnsignedLongType)
            {
                types[column.Id] = unsignedTypes[column.Id];
            }
        }

        return types;
    }
}
