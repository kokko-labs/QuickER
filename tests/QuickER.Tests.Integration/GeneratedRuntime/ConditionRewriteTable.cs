using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Globalization;
using System.Reflection;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Runtime;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>条件の言い換えの総当たりが読む表 <c>rewrites</c> のエンティティ（列の型ごとに列を持つ）</summary>
/// <remarks>
/// <para>
/// 配布ランタイムの型だけで書き、QuickER 版・インメモリ・EF Core 版の全部が同じ型を読む。式の木を実装先ごとに付け替えずに流せる。
/// </para>
/// <para>
/// 生成器が作れる列のプロパティの型と属性は、<see cref="ConditionRewriteTable.Diagram"/> から生成したエンティティと同じにする
/// （<c>ConditionRewriteGridTests.Entity_MatchesGeneratedEntity</c>）。手書きでしか作れない列は
/// <see cref="RewriteColumn.HandWritten"/> が理由を持つ。
/// </para>
/// </remarks>
[Table("rewrites")]
public sealed class RewriteEntity : EntityBaseCore
{
    /// <summary>主キー</summary>
    [Key]
    [Column("id")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int Id { get; set; }

    /// <summary>int の列</summary>
    [Column("int_a")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int? IntA { get; set; }

    /// <summary><see cref="IntA"/> と比べる int の列</summary>
    [Column("int_b")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int? IntB { get; set; }

    /// <summary>NULL を許さない int の列</summary>
    [Column("int_req")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int IntReq { get; set; }

    /// <summary>bigint の列</summary>
    [Column("long_a")]
    [SqlColumnType(SqlDbType.BigInt)]
    [DbColumnMeta("int64")]
    public long? LongA { get; set; }

    /// <summary><see cref="LongA"/> と比べる bigint の列</summary>
    [Column("long_b")]
    [SqlColumnType(SqlDbType.BigInt)]
    [DbColumnMeta("int64")]
    public long? LongB { get; set; }

    /// <summary>smallint の列</summary>
    [Column("short_a")]
    [SqlColumnType(SqlDbType.SmallInt)]
    [DbColumnMeta("smallint")]
    public short? ShortA { get; set; }

    /// <summary>tinyint の列</summary>
    [Column("byte_a")]
    [SqlColumnType(SqlDbType.TinyInt)]
    [DbColumnMeta("tinyint")]
    public byte? ByteA { get; set; }

    /// <summary>小数 2 桁の decimal の列</summary>
    [Column("price")]
    [SqlColumnType(SqlDbType.Decimal, Precision = 10, Scale = 2)]
    [DbColumnMeta("decimal(10,2)")]
    public decimal? Price { get; set; }

    /// <summary>小数 4 桁の decimal の列</summary>
    [Column("fine")]
    [SqlColumnType(SqlDbType.Decimal, Precision = 18, Scale = 4)]
    [DbColumnMeta("decimal(18,4)")]
    public decimal? Fine { get; set; }

    /// <summary>money の列</summary>
    [Column("cash")]
    [SqlColumnType(SqlDbType.Money)]
    [DbColumnMeta("money")]
    public decimal? Cash { get; set; }

    /// <summary>倍精度の列</summary>
    [Column("ratio")]
    [SqlColumnType(SqlDbType.Float)]
    [DbColumnMeta("float64")]
    public double? Ratio { get; set; }

    /// <summary>単精度の列</summary>
    [Column("wide")]
    [SqlColumnType(SqlDbType.Real)]
    [DbColumnMeta("float32")]
    public float? Wide { get; set; }

    /// <summary>bit の列</summary>
    [Column("flag")]
    [SqlColumnType(SqlDbType.Bit)]
    [DbColumnMeta("boolean")]
    public bool? Flag { get; set; }

    /// <summary>NULL を許さない bit の列</summary>
    [Column("flag_req")]
    [SqlColumnType(SqlDbType.Bit)]
    [DbColumnMeta("boolean")]
    public bool FlagReq { get; set; }

    /// <summary>可変長の Unicode の文字列の列</summary>
    [Column("name")]
    [MaxLength(50)]
    [SqlColumnType(SqlDbType.NVarChar, Size = 50)]
    [DbColumnMeta("string(50)")]
    public string? Name { get; set; }

    /// <summary>Unicode でない文字列の列</summary>
    [Column("ansi")]
    [MaxLength(20)]
    [SqlColumnType(SqlDbType.VarChar, Size = 20)]
    [DbColumnMeta("ansistring(20)")]
    public string? Ansi { get; set; }

    /// <summary>固定長の文字列の列</summary>
    [Column("code")]
    [MaxLength(4)]
    [SqlColumnType(SqlDbType.NChar, Size = 4)]
    [DbColumnMeta("fixedstring(4)")]
    public string? Code { get; set; }

    /// <summary>Guid の列</summary>
    [Column("uid")]
    [SqlColumnType(SqlDbType.UniqueIdentifier)]
    [DbColumnMeta("guid")]
    public Guid? Uid { get; set; }

    /// <summary>datetime2 の列</summary>
    [Column("at")]
    [SqlColumnType(SqlDbType.DateTime2, Scale = 7)]
    [DbColumnMeta("datetime")]
    public DateTime? At { get; set; }

    /// <summary>datetime の列（1/300 秒の刻みの値を読み戻す）</summary>
    [Column("legacy_at")]
    [SqlColumnType(SqlDbType.DateTime)]
    [DbColumnMeta("datetime", NativeType = "datetime")]
    public DateTime? LegacyAt { get; set; }

    /// <summary>smalldatetime の列（分ちょうどの値を持つ）</summary>
    [Column("small_at")]
    [SqlColumnType(SqlDbType.SmallDateTime)]
    [DbColumnMeta("datetime", NativeType = "smalldatetime")]
    public DateTime? SmallAt { get; set; }

    /// <summary>date の列</summary>
    [Column("day")]
    [SqlColumnType(SqlDbType.Date)]
    [DbColumnMeta("date")]
    public DateTime? Day { get; set; }

    /// <summary>time の列</summary>
    [Column("clock")]
    [SqlColumnType(SqlDbType.Time, Scale = 7)]
    [DbColumnMeta("time")]
    public TimeSpan? Clock { get; set; }

    /// <summary>datetimeoffset の列</summary>
    [Column("at_offset")]
    [SqlColumnType(SqlDbType.DateTimeOffset, Scale = 7)]
    [DbColumnMeta("datetimeoffset")]
    public DateTimeOffset? AtOffset { get; set; }

    /// <summary>可変長のバイナリの列</summary>
    [Column("bin")]
    [SqlColumnType(SqlDbType.VarBinary, Size = 8)]
    [DbColumnMeta("binary(8)")]
    public byte[]? Bin { get; set; }

    /// <summary>1 文字の列</summary>
    [Column("mark")]
    [SqlColumnType(SqlDbType.NChar, Size = 1)]
    public char? Mark { get; set; }

    /// <summary>uint の値を持つ bigint の列</summary>
    [Column("uint_a")]
    [SqlColumnType(SqlDbType.BigInt)]
    public uint? UintA { get; set; }

    /// <summary>ushort の値を持つ int の列</summary>
    [Column("ushort_a")]
    [SqlColumnType(SqlDbType.Int)]
    public ushort? UshortA { get; set; }

    /// <summary>sbyte の値を持つ smallint の列</summary>
    [Column("sbyte_a")]
    [SqlColumnType(SqlDbType.SmallInt)]
    public sbyte? SbyteA { get; set; }

    /// <summary>ulong の列（SQLite は同じビットの整数、ほかの方言は <see cref="ConditionRewriteEfCore.OwnTypes"/> の型で持つ）</summary>
    [Column("ulong_a")]
    [SqlColumnType(SqlDbType.Decimal, Precision = 20, Scale = 0)]
    public ulong? UlongA { get; set; }

    /// <summary>子の行（ナビゲーション。列を持たない）</summary>
    [NavigationReference(
        "rewrites",
        "id",
        "rewrite_notes",
        "rewrite_id",
        true,
        true,
        false,
        ConstraintName = "FK_rewrite_notes_rewrites"
    )]
    public ICollection<RewriteNoteEntity> RewriteNotes { get; set; } =
        new List<RewriteNoteEntity>();
}

/// <summary><see cref="RewriteEntity"/> の子（別の問い合わせのナビゲーションを読む一覧の行が使う）</summary>
[Table("rewrite_notes")]
public sealed class RewriteNoteEntity : EntityBaseCore
{
    /// <summary>主キー</summary>
    [Key]
    [Column("note_id")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int NoteId { get; set; }

    /// <summary>親の主キー</summary>
    [Column("rewrite_id")]
    [SqlColumnType(SqlDbType.Int)]
    [DbColumnMeta("int32")]
    public int RewriteId { get; set; }
}

/// <summary>言い換えの対象の列 1 つ</summary>
/// <param name="Property"><see cref="RewriteEntity"/> のプロパティ</param>
/// <param name="ColumnName">列の名前</param>
/// <param name="DataType">SQL Server の型の表記（ほかの方言の図は、ここから方言を切り替えて作る）</param>
/// <param name="Seeds">行ごとの値（行の数だけ持つ。NULL は null）</param>
/// <param name="Values">比べる値（先頭が、使う場所の全部へ流す代表）</param>
/// <param name="Partner">列どうしの比較の相手のプロパティ（表に相手になる列が無ければ null）</param>
/// <param name="HandWritten">生成器が作れない列なら、その理由</param>
internal sealed record RewriteColumn(
    PropertyInfo Property,
    string ColumnName,
    string DataType,
    IReadOnlyList<object?> Seeds,
    IReadOnlyList<object> Values,
    string? Partner,
    string? HandWritten
)
{
    /// <summary>列の名前（プロパティの名前。失敗の文と組の Id に出す）</summary>
    public string Name => Property.Name;

    /// <summary>プロパティの型</summary>
    public Type Type => Property.PropertyType;

    /// <summary>NULL 許容を外した型</summary>
    public Type Underlying => Nullable.GetUnderlyingType(Type) ?? Type;

    /// <summary>NULL を持てるか</summary>
    public bool IsNullable => !Type.IsValueType || Underlying != Type;

    /// <summary>バイナリの列か（C# の <c>==</c> は参照の比較で、期待は中身の比較で決める）</summary>
    public bool IsBinary => Type == typeof(byte[]);

    /// <summary>C# が比べる前に int へ広げる型か</summary>
    public bool IsPromoted =>
        Underlying == typeof(short)
        || Underlying == typeof(ushort)
        || Underlying == typeof(byte)
        || Underlying == typeof(sbyte)
        || Underlying == typeof(char);

    /// <summary>整数の列か（char を除く）</summary>
    public bool IsInteger =>
        Underlying == typeof(int)
        || Underlying == typeof(long)
        || Underlying == typeof(uint)
        || Underlying == typeof(ulong)
        || (IsPromoted && Underlying != typeof(char));

    /// <summary>C# が大小の演算子を持つ型か</summary>
    public bool HasOrdering =>
        Type != typeof(string) && Type != typeof(byte[]) && Underlying != typeof(bool);
}

/// <summary>条件の言い換えの総当たりの表：列・シード・図</summary>
internal static class ConditionRewriteTable
{
    /// <summary>表の名前</summary>
    public const string TableName = "rewrites";

    /// <summary>子の表の名前</summary>
    public const string NoteTableName = "rewrite_notes";

    /// <summary>シードの行の数</summary>
    public const int RowCount = 8;

    private const string NoSuchToken =
        "SQL Server の型マッパーがこの C# の型を返す型を持たない（MySQL の図だけが作る）ので、図からは作れない";

    private static readonly DateTime Noon = new(2024, 1, 1, 12, 0, 0);

    /// <summary>対象の列（主キーは元の条件の相手だけに使い、対象に入れない）</summary>
    public static IReadOnlyList<RewriteColumn> Columns { get; } =
    [
        Column(
            nameof(RewriteEntity.IntA),
            "int",
            [1, 10, null, -5, PowerOfTwoEdges.TwoPow24, PowerOfTwoEdges.TwoPow24Plus1, 10, 0],
            [10, PowerOfTwoEdges.TwoPow24Plus1, 7],
            nameof(RewriteEntity.IntB)
        ),
        Column(
            nameof(RewriteEntity.IntB),
            "int",
            [1, 7, null, -5, PowerOfTwoEdges.TwoPow24Plus1, PowerOfTwoEdges.TwoPow24Plus1, null, 2],
            [7, PowerOfTwoEdges.TwoPow24Plus1],
            nameof(RewriteEntity.IntA)
        ),
        Column(
            nameof(RewriteEntity.IntReq),
            "int",
            [1, 10, 3, -5, 10, 7, 0, 2],
            [10, 4],
            nameof(RewriteEntity.IntA)
        ),
        Column(
            nameof(RewriteEntity.LongA),
            "bigint",
            [1L, 10L, null, -5L, PowerOfTwoEdges.TwoPow53, PowerOfTwoEdges.TwoPow53Plus1, 10L, 0L],
            [PowerOfTwoEdges.TwoPow53Plus1, 10L, PowerOfTwoEdges.TwoPow53],
            nameof(RewriteEntity.LongB)
        ),
        Column(
            nameof(RewriteEntity.LongB),
            "bigint",
            [
                1L,
                7L,
                null,
                -5L,
                PowerOfTwoEdges.TwoPow53Plus1,
                PowerOfTwoEdges.TwoPow53Plus1,
                null,
                2L,
            ],
            [PowerOfTwoEdges.TwoPow53Plus1, 7L],
            nameof(RewriteEntity.LongA)
        ),
        Column(
            nameof(RewriteEntity.ShortA),
            "smallint",
            [(short)1, (short)10, null, (short)-5, (short)300, (short)10, (short)7, (short)0],
            [(short)10, (short)8],
            nameof(RewriteEntity.IntA)
        ),
        Column(
            nameof(RewriteEntity.ByteA),
            "tinyint",
            [(byte)1, (byte)10, null, (byte)200, (byte)10, (byte)7, (byte)255, (byte)0],
            [(byte)10, (byte)100],
            nameof(RewriteEntity.IntA)
        ),
        Column(
            nameof(RewriteEntity.Price),
            "decimal(10,2)",
            [1.23m, 10m, null, -5.5m, 12.35m, 10m, 0.1m, 0m],
            [10m, 1.23m, 12.345m],
            nameof(RewriteEntity.Fine)
        ),
        Column(
            nameof(RewriteEntity.Fine),
            "decimal(18,4)",
            [1.23m, 10.0001m, null, -5.5m, 12.345m, 10m, 7m, 0m],
            [10m, 12.345m],
            nameof(RewriteEntity.Price)
        ),
        Column(
            nameof(RewriteEntity.Cash),
            "money",
            [1.23m, 10m, null, -5.5m, 12.3456m, 10m, 0.1m, 0m],
            [10m, 12.3456m],
            nameof(RewriteEntity.Price)
        ),
        Column(
            nameof(RewriteEntity.Ratio),
            "float",
            [0.5d, 10d, null, -5d, 0.1d, 10d, 1.5d, 0d],
            [10d, 0.1d],
            nameof(RewriteEntity.Wide)
        ),
        Column(
            nameof(RewriteEntity.Wide),
            "real",
            [0.5f, 10f, null, -5f, 0.1f, 10f, 1.5f, 0f],
            [10f, 0.5f],
            nameof(RewriteEntity.Ratio)
        ),
        Column(
            nameof(RewriteEntity.Flag),
            "bit",
            [true, false, null, true, false, null, true, false],
            [true, false],
            nameof(RewriteEntity.FlagReq)
        ),
        Column(
            nameof(RewriteEntity.FlagReq),
            "bit",
            [true, true, false, false, true, false, true, false],
            [true, false],
            nameof(RewriteEntity.Flag)
        ),
        Column(
            nameof(RewriteEntity.Name),
            "nvarchar(50)",
            ["a", "id", null, "ID", "", "b", TextEdges.KanjiNihon, "id"],
            ["id", TextEdges.KanjiNihon],
            nameof(RewriteEntity.Ansi)
        ),
        Column(
            nameof(RewriteEntity.Ansi),
            "varchar(20)",
            ["a", "x", null, "ID", "", "id", "??", "id"],
            ["id", "??"],
            nameof(RewriteEntity.Name)
        ),
        Column(
            nameof(RewriteEntity.Code),
            "nchar(4)",
            ["abcd", "wxyz", null, "ABCD", "0000", "wxyz", "zzzz", "abcd"],
            ["abcd"],
            null
        ),
        Column(
            nameof(RewriteEntity.Uid),
            "uniqueidentifier",
            [
                // SQL Server は後ろのバイトから、C# は前のバイトから比べるので、2 つの順が逆になる組を持つ
                new Guid("00000000-0000-0000-0000-000000000002"),
                new Guid("02000000-0000-0000-0000-000000000000"),
                null,
                Guid.Empty,
                new Guid("01000000-0000-0000-0000-000000000001"),
                new Guid("02000000-0000-0000-0000-000000000000"),
                new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"),
                new Guid("00000000-0000-0000-0000-000000000001"),
            ],
            [new Guid("01000000-0000-0000-0000-000000000001")],
            null
        ),
        Column(
            nameof(RewriteEntity.At),
            "datetime2",
            [
                Noon,
                Noon.AddMilliseconds(3),
                null,
                Noon.AddDays(-1),
                Noon.AddMilliseconds(7),
                Noon.Date,
                Noon.AddTicks(1),
                Noon.AddDays(1),
            ],
            [Noon.AddMilliseconds(3), Noon],
            nameof(RewriteEntity.LegacyAt)
        ),
        Column(
            nameof(RewriteEntity.LegacyAt),
            "datetime",
            [
                Noon,
                Noon.AddMilliseconds(3),
                null,
                Noon.AddDays(-1),
                Noon.AddMilliseconds(7),
                Noon.AddMilliseconds(3),
                Noon,
                Noon.AddDays(2),
            ],
            [Noon.AddMilliseconds(3), Noon],
            nameof(RewriteEntity.At)
        ),
        Column(
            nameof(RewriteEntity.SmallAt),
            "smalldatetime",
            [
                Noon,
                Noon.AddMinutes(1),
                null,
                Noon.AddDays(-1),
                Noon.AddMinutes(5),
                Noon,
                Noon.Date,
                Noon.AddDays(2),
            ],
            [Noon, Noon.AddSeconds(30)],
            nameof(RewriteEntity.At)
        ),
        Column(
            nameof(RewriteEntity.Day),
            "date",
            [
                Noon.Date,
                Noon.Date.AddDays(1),
                null,
                Noon.Date.AddDays(-1),
                Noon.Date,
                Noon.Date.AddDays(31),
                Noon.Date.AddDays(1),
                Noon.Date.AddDays(-30),
            ],
            [Noon.Date, Noon],
            nameof(RewriteEntity.At)
        ),
        Column(
            nameof(RewriteEntity.Clock),
            "time",
            [
                TimeSpan.FromHours(9),
                TimeSpan.FromHours(10),
                null,
                TimeSpan.Zero,
                TimeSpan.FromHours(23),
                TimeSpan.FromHours(10),
                TimeSpan.FromHours(10) + TimeSpan.FromTicks(1),
                TimeSpan.FromHours(12),
            ],
            [TimeSpan.FromHours(10)],
            null
        ),
        Column(
            nameof(RewriteEntity.AtOffset),
            "datetimeoffset",
            [
                new DateTimeOffset(Noon, TimeSpan.Zero),
                new DateTimeOffset(Noon.AddHours(1), TimeSpan.Zero),
                null,
                new DateTimeOffset(Noon.AddDays(-1), TimeSpan.Zero),
                new DateTimeOffset(Noon.AddHours(2), TimeSpan.Zero),
                new DateTimeOffset(Noon.AddHours(1), TimeSpan.Zero),
                new DateTimeOffset(Noon.AddTicks(1), TimeSpan.Zero),
                new DateTimeOffset(Noon.AddDays(1), TimeSpan.Zero),
            ],
            [new DateTimeOffset(Noon.AddHours(1), TimeSpan.Zero)],
            null
        ),
        Column(
            nameof(RewriteEntity.Bin),
            "varbinary(8)",
            [
                new byte[] { 1 },
                new byte[] { 2, 3 },
                null,
                Array.Empty<byte>(),
                new byte[] { 2, 4 },
                new byte[] { 2, 3 },
                new byte[] { 1, 0 },
                new byte[] { 9 },
            ],
            [new byte[] { 2, 3 }, new byte[] { 1 }],
            null
        ),
        Column(
            nameof(RewriteEntity.Mark),
            "nchar(1)",
            ['a', 'b', null, 'A', '0', 'b', 'z', TextEdges.KanjiNichi[0]],
            ['b', 'A'],
            null,
            "生成器は 1 文字の列を string で作るので、char のプロパティは手書きのエンティティだけが持つ"
        ),
        Column(
            nameof(RewriteEntity.UintA),
            "bigint",
            [1u, 10u, null, uint.MaxValue, 10u, 7u, 3_000_000_000u, 0u],
            [10u, 3_000_000_000u],
            nameof(RewriteEntity.LongA),
            NoSuchToken
        ),
        Column(
            nameof(RewriteEntity.UshortA),
            "int",
            [
                (ushort)1,
                (ushort)10,
                null,
                ushort.MaxValue,
                (ushort)10,
                (ushort)7,
                (ushort)300,
                (ushort)0,
            ],
            [(ushort)10],
            nameof(RewriteEntity.IntA),
            NoSuchToken
        ),
        Column(
            nameof(RewriteEntity.SbyteA),
            "smallint",
            [(sbyte)1, (sbyte)10, null, (sbyte)-5, (sbyte)10, (sbyte)7, sbyte.MaxValue, (sbyte)0],
            [(sbyte)10],
            nameof(RewriteEntity.IntA),
            NoSuchToken
        ),
        Column(
            nameof(RewriteEntity.UlongA),
            "bigint",
            [1UL, 10UL, null, ulong.MaxValue, 10UL, 7UL, 1UL << 63, 0UL],
            [10UL, 1UL << 63],
            null,
            NoSuchToken
        ),
    ];

    /// <summary>列を名前で引く</summary>
    /// <param name="property">プロパティの名前</param>
    public static RewriteColumn Get(string property) =>
        Columns.Single(column => column.Name == property);

    /// <summary>
    /// 対象の列に無い C# の型の種類と、その理由（型マッパーが返す種類は、列か、この一覧のちょうど一方に載る）
    /// </summary>
    public static IReadOnlyDictionary<string, string> KindsWithoutColumn { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ColumnRoleGrid.Unbounded] =
                "長さの無いバイナリの列は、条件に書ける比べ方が長さのあるバイナリと同じで、保存先の比べる型だけが違う",
            [ColumnRoleGrid.RowVersion] =
                "行バージョンの値は保存先が決めるので、シードと同じ値を期待にできない。比べ方はバイナリの列と同じ",
            [ColumnRoleGrid.IpAddress] =
                "PostgreSQL の図だけが作る型で、QuickER 版とインメモリの SQLite の表に置けない",
            [ColumnRoleGrid.IpNetwork] =
                "PostgreSQL の図だけが作る型で、QuickER 版とインメモリの SQLite の表に置けない",
            [ColumnRoleGrid.Array] =
                "PostgreSQL の図だけが作る型で、QuickER 版とインメモリの SQLite の表に置けない",
        };

    /// <summary>シードの行（呼ぶたびに新しいインスタンスを返す）</summary>
    public static IReadOnlyList<RewriteEntity> Seed() =>
        [
            .. Enumerable
                .Range(0, RowCount)
                .Select(index =>
                {
                    var row = new RewriteEntity { Id = index + 1 };

                    foreach (var column in Columns)
                    {
                        column.Property.SetValue(
                            row,
                            column.Seeds[index] is byte[] bytes
                                ? bytes.ToArray()
                                : column.Seeds[index]
                        );
                    }

                    return row;
                }),
        ];

    /// <summary>実装先へ入れるシード（実装先が読み戻せない列は NULL にする）</summary>
    /// <param name="target">実装先</param>
    public static IReadOnlyList<RewriteEntity> SeedFor(RuntimeTarget target)
    {
        var rows = Seed();

        foreach (
            var column in Columns.Where(column =>
                ConditionRewriteDeclarations.CannotRead(target, column)
            )
        )
        {
            foreach (var row in rows)
            {
                column.Property.SetValue(row, null);
            }
        }

        return rows;
    }

    /// <summary>実装先の保存先が持つ行（保存で値が変わる列を、変わった後の値にしたシード）</summary>
    /// <param name="target">実装先（null ならシードのまま）</param>
    /// <remarks>
    /// Oracle は空の文字列とバイナリを NULL にし、PostgreSQL と MySQL は日時をマイクロ秒までしか持たず、PostgreSQL の money は小数 2 桁。
    /// どれも方言の決まりなので、期待は変わった後の値へ C# で当てて決める。
    /// </remarks>
    public static IReadOnlyList<RewriteEntity> Stored(RuntimeTarget? target) =>
        StoredRows.GetOrAdd(
            target?.ToString() ?? "",
            _ => target is { } to ? [.. SeedFor(to).Select(row => Store(row, to))] : Seed()
        );

    private static readonly ConcurrentDictionary<string, IReadOnlyList<RewriteEntity>> StoredRows =
        new(StringComparer.Ordinal);

    private static RewriteEntity Store(RewriteEntity row, RuntimeTarget target)
    {
        switch (target)
        {
            case RuntimeTarget.EfCoreOracle:
                foreach (var column in Columns)
                {
                    if (
                        column.Property.GetValue(row) is "" or byte[] { Length: 0 }
                        || ConditionRewriteEfCore.IsMissing(DialectNames.Oracle, column)
                    )
                    {
                        column.Property.SetValue(row, null);
                    }
                }

                break;

            case RuntimeTarget.EfCorePostgreSql
            or RuntimeTarget.EfCoreMySql:
                row.At = ToMicroseconds(row.At);
                row.Clock = row.Clock is { } clock
                    ? TimeSpan.FromTicks(clock.Ticks - clock.Ticks % TimeSpan.TicksPerMicrosecond)
                    : null;
                row.AtOffset = row.AtOffset is { } offset
                    ? new DateTimeOffset(ToMicroseconds(offset.UtcDateTime)!.Value, TimeSpan.Zero)
                    : null;

                if (target == RuntimeTarget.EfCorePostgreSql)
                {
                    row.Cash = row.Cash is { } cash ? decimal.Round(cash, 2) : null;
                }

                break;
        }

        return row;
    }

    private static DateTime? ToMicroseconds(DateTime? time) =>
        time?.AddTicks(-(time.Value.Ticks % TimeSpan.TicksPerMicrosecond));

    /// <summary>行の中身を 1 行の文字列にする（表がシードのままかを比べる）</summary>
    /// <param name="row">行</param>
    public static string Describe(RewriteEntity row) =>
        $"{row.Id}|"
        + string.Join("|", Columns.Select(column => DescribeValue(column.Property.GetValue(row))));

    /// <summary>値を文字列にする（小数の末尾の 0 と、同じ時刻のオフセットは同じにする）</summary>
    /// <param name="value">値</param>
    public static string? DescribeValue(object? value) =>
        value switch
        {
            null => "null",
            byte[] bytes => Convert.ToHexString(bytes),
            DateTime time => time.Ticks.ToString(CultureInfo.InvariantCulture),
            DateTimeOffset time => time.UtcTicks.ToString(CultureInfo.InvariantCulture),
            decimal number => (number / 1.0000000000000000000000000000m).ToString(
                CultureInfo.InvariantCulture
            ),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };

    /// <summary>SQL Server の方言の図（呼ぶたびに新しいインスタンスを返す）</summary>
    public static ErDiagram Diagram()
    {
        var key = new Column
        {
            Name = "id",
            DataType = "int",
            IsPrimaryKey = true,
            IsNullable = false,
        };
        var parent = new Entity { TableName = TableName, Columns = { key } };

        foreach (var column in Columns)
        {
            parent.Columns.Add(
                new Column
                {
                    Name = column.ColumnName,
                    DataType = column.DataType,
                    IsNullable = column.IsNullable,
                }
            );
        }

        var link = new Column
        {
            Name = "rewrite_id",
            DataType = "int",
            IsNullable = false,
        };
        var note = new Entity
        {
            TableName = NoteTableName,
            Columns =
            {
                new Column
                {
                    Name = "note_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                link,
            },
        };

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities = { parent, note },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = note.Id,
                    ColumnPairs = [new(key.Id, link.Id)],
                    ConstraintName = "FK_rewrite_notes_rewrites",
                },
            },
        };
    }

    private static RewriteColumn Column(
        string property,
        string dataType,
        IReadOnlyList<object?> seeds,
        IReadOnlyList<object> values,
        string? partner,
        string? handWritten = null
    )
    {
        var info = typeof(RewriteEntity).GetProperty(property)!;

        return new RewriteColumn(
            info,
            info.GetCustomAttribute<ColumnAttribute>()!.Name!,
            dataType,
            seeds,
            values,
            partner,
            handWritten
        );
    }
}
