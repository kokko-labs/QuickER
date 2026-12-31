using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;

/// <summary>列の型の綴り 1 つ（図の方言ごと）</summary>
/// <param name="Dialect">図の方言</param>
/// <param name="Text">型の表記</param>
/// <param name="Identity">採番の役割で使う表記（null なら <paramref name="Text"/> と同じ）</param>
/// <param name="Narrower">参照する列に置ける、C# の型がより狭い表記（その方言に無ければ null）</param>
/// <param name="Referencing">参照する列の表記（null なら <paramref name="Text"/> と同じ）</param>
internal sealed record ColumnTypeSpelling(
    string Dialect,
    string Text,
    string? Identity = null,
    string? Narrower = null,
    string? Referencing = null
);

/// <summary>列の型の水準（型マッパーが返す C# の型の種類 1 つ）</summary>
/// <param name="Name">水準の名前（型の種類。<see cref="ColumnRoleGrid.KindOf"/> の答えと同じ）</param>
/// <param name="IsNumeric">DB が採番を受ける、数の型か</param>
/// <param name="Spellings">方言ごとの綴り（先頭が普段の実行で使う代表の綴り。方言ごとに 1 つ）</param>
/// <param name="SyncSpelling">
/// 双方向同期の構成で使う綴り（代表の綴りか、参照する列の綴りを、SQL Server と SQLite の型マッパーが違う型と読むときだけ）
/// </param>
internal sealed record ColumnTypeLevel(
    string Name,
    bool IsNumeric,
    IReadOnlyList<ColumnTypeSpelling> Spellings,
    ColumnTypeSpelling? SyncSpelling = null
);

/// <summary>列に DB が値を作る仕組み</summary>
internal enum ColumnValueSource
{
    /// <summary>利用者が値を書く</summary>
    User,

    /// <summary>採番</summary>
    Identity,

    /// <summary>計算</summary>
    Computed,
}

/// <summary>列の役割の水準</summary>
/// <param name="Name">水準の名前</param>
/// <param name="IsKey">主キーか</param>
/// <param name="IsUnique">単独の一意制約を持つか</param>
/// <param name="IsNullable">NULL を許すか</param>
/// <param name="Referenced">子の表が参照する列</param>
/// <param name="ValueSource">値の作り方</param>
/// <param name="HasOtherUnique">同じ表に、参照されない別の一意な列（int）を持つか</param>
/// <param name="HasOtherComputed">同じ表に、別の計算列（int）を持つか</param>
/// <param name="IsUniqueWithNote">同じ表の <c>note</c> の列（int・NULL を許す）と組んだ、複合の一意制約を持つか</param>
internal sealed record ColumnRoleLevel(
    string Name,
    bool IsKey = false,
    bool IsUnique = false,
    bool IsNullable = false,
    ColumnReference Referenced = ColumnReference.None,
    ColumnValueSource ValueSource = ColumnValueSource.User,
    bool HasOtherUnique = false,
    bool HasOtherComputed = false,
    bool IsUniqueWithNote = false
);

/// <summary>子の表がどの列を参照するか</summary>
internal enum ColumnReference
{
    /// <summary>子の表を持たない</summary>
    None,

    /// <summary>この列を、同じ型の列が参照する</summary>
    Same,

    /// <summary>この列を、より狭い型の列が参照する</summary>
    Narrower,

    /// <summary>同じ表の別の一意な列（int）が参照される</summary>
    OtherUnique,
}

/// <summary>組を流す構成</summary>
internal enum ColumnRoleVariant
{
    /// <summary>普段の構成（値オブジェクトなし・無制限バイナリの除外あり・代表の綴り）</summary>
    Regular,

    /// <summary>値オブジェクトあり</summary>
    ValueObjects,

    /// <summary>無制限バイナリの除外なし</summary>
    IncludeUnbounded,

    /// <summary>代表でない方言の綴り</summary>
    OtherSpelling,

    /// <summary>双方向同期（SQL Server と SQLite の 2 方言の出力。主キーの役割だけ）</summary>
    Sync,

    /// <summary>双方向同期で、値オブジェクトあり</summary>
    SyncValueObjects,
}

/// <summary>型 × 役割の組 1 つ（1 組 1 図）</summary>
/// <param name="Type">型の水準</param>
/// <param name="Role">役割の水準</param>
/// <param name="Variant">構成</param>
/// <param name="Spelling">綴り</param>
internal sealed record ColumnRoleCell(
    ColumnTypeLevel Type,
    ColumnRoleLevel Role,
    ColumnRoleVariant Variant,
    ColumnTypeSpelling Spelling
)
{
    /// <summary>組の Id（<c>構成/型/役割</c>。代表でない綴りは型の後ろに方言を添える）</summary>
    public string Id =>
        Variant == ColumnRoleVariant.OtherSpelling
            ? $"{Variant}/{Type.Name}@{Spelling.Dialect}/{Role.Name}"
            : $"{Variant}/{Type.Name}/{Role.Name}";

    /// <summary>双方向同期を生成する組か</summary>
    public bool HasSync => ColumnRoleGrid.IsSync(Variant);
}

/// <summary>
/// 列の型 × 列の役割の組の表（組ごとの図と生成オプションを作る。QuickER.Tests が生成・コンパイル・EF Core のモデルを流す）
/// </summary>
/// <remarks>
/// <para>
/// 1 組 1 図にする。1 つの図へ役割をまとめると、1 つの組のコンパイルエラーやモデルの例外が、残りの組の結果を隠す。
/// </para>
/// <para>
/// 型の水準は手で書いた値で、5 方言の型マッパーが返す種類の全部と 2 方向に照合する
/// （<c>ColumnRoleGridTests.Types_MatchMappers</c>）。マッパーが新しい型を返すと、水準を足すまで赤になる。
/// </para>
/// <para>
/// 外す組（<see cref="ExclusionOf"/>）は、どの方言の図でも起こらない組だけ。生成が断る組・今は動かない組は外さず、断る組の宣言
/// （<see cref="ColumnRoleRefusals"/>）と既知の失敗（<see cref="ColumnRoleKnownFailures"/>）に載せる。
/// </para>
/// </remarks>
internal static class ColumnRoleGrid
{
    /// <summary>対象の列の名前</summary>
    public const string ValueColumn = "val";

    /// <summary>対象の列を持つ表の名前</summary>
    public const string ParentTable = "holders";

    /// <summary>参照する側の表の名前</summary>
    public const string ChildTable = "kids";

    /// <summary>対象の列が主キーでない表の主キー</summary>
    public const string RowNumberColumn = "row_no";

    /// <summary>対象の列とは別の一意な列</summary>
    public const string OtherUniqueColumn = "code";

    /// <summary>対象の列とは別の計算列</summary>
    public const string OtherComputedColumn = "calc";

    /// <summary>参照する列（NOT NULL）</summary>
    public const string RequiredLinkColumn = "required_link";

    /// <summary>参照する列（NULL を許す）</summary>
    public const string OptionalLinkColumn = "optional_link";

    /// <summary>無制限バイナリの型の水準</summary>
    public const string Unbounded = "byte[](unbounded)";

    /// <summary>行バージョンの型の水準</summary>
    public const string RowVersion = "byte[](rowversion)";

    /// <summary>配列の型の水準</summary>
    public const string Array = "array";

    /// <summary>inet の型の水準</summary>
    public const string IpAddress = "System.Net.IPAddress";

    /// <summary>cidr の型の水準</summary>
    public const string IpNetwork = "System.Net.IPNetwork";

    /// <summary>型の水準</summary>
    public static IReadOnlyList<ColumnTypeLevel> Types { get; } =
    [
        new(
            "bool",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "bit"),
                new(DialectNames.PostgreSql, "boolean"),
                new(DialectNames.MySql, "tinyint(1)"),
                new(DialectNames.Oracle, "NUMBER(1)"),
                new(DialectNames.Sqlite, "BIT"),
            ]
        ),
        new(
            "byte",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "tinyint"),
                new(DialectNames.MySql, "tinyint unsigned"),
                new(DialectNames.Oracle, "NUMBER(3)"),
                new(DialectNames.Sqlite, "TINYINT"),
            ]
        ),
        new("sbyte", IsNumeric: true, [new(DialectNames.MySql, "tinyint")]),
        new(
            "short",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "smallint", Narrower: "tinyint"),
                new(DialectNames.PostgreSql, "smallint", Identity: "smallserial"),
                new(DialectNames.MySql, "smallint", Narrower: "tinyint"),
                new(DialectNames.Oracle, "NUMBER(5)", Narrower: "NUMBER(3)"),
                new(DialectNames.Sqlite, "SMALLINT", Narrower: "TINYINT"),
            ]
        ),
        new(
            "ushort",
            IsNumeric: true,
            [new(DialectNames.MySql, "smallint unsigned", Narrower: "tinyint unsigned")]
        ),
        new(
            "int",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "int", Narrower: "smallint"),
                new(DialectNames.PostgreSql, "integer", Identity: "serial", Narrower: "smallint"),
                new(DialectNames.MySql, "int", Narrower: "smallint"),
                new(DialectNames.Oracle, "NUMBER(10)", Narrower: "NUMBER(5)"),
                new(DialectNames.Sqlite, "INT", Narrower: "SMALLINT"),
            ]
        ),
        new(
            "uint",
            IsNumeric: true,
            // zerofill だけを書いた列も符号なし（参照する列に置き、参照先の unsigned の列と C# の型が同じになることを見る）
            [
                new(
                    DialectNames.MySql,
                    "int unsigned",
                    Narrower: "smallint unsigned",
                    Referencing: "int zerofill"
                ),
            ]
        ),
        new(
            "long",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "bigint", Narrower: "int"),
                new(DialectNames.PostgreSql, "bigint", Identity: "bigserial", Narrower: "integer"),
                new(DialectNames.MySql, "bigint", Narrower: "int"),
                new(DialectNames.Oracle, "NUMBER(19)", Narrower: "NUMBER(10)"),
                new(DialectNames.Sqlite, "BIGINT", Narrower: "INT"),
            ]
        ),
        new(
            "ulong",
            IsNumeric: true,
            [new(DialectNames.MySql, "bigint unsigned", Narrower: "int unsigned")]
        ),
        new(
            "float",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "real"),
                new(DialectNames.PostgreSql, "real"),
                new(DialectNames.MySql, "float"),
                new(DialectNames.Oracle, "BINARY_FLOAT"),
            ],
            SyncSpelling: new(DialectNames.MySql, "float")
        ),
        new(
            "double",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "float", Narrower: "real"),
                new(DialectNames.PostgreSql, "double precision", Narrower: "real"),
                new(DialectNames.MySql, "double", Narrower: "float"),
                new(DialectNames.Oracle, "BINARY_DOUBLE", Narrower: "BINARY_FLOAT"),
                new(DialectNames.Sqlite, "FLOAT"),
            ],
            SyncSpelling: new(DialectNames.MySql, "double precision", Narrower: "float")
        ),
        new(
            "decimal",
            IsNumeric: true,
            [
                new(DialectNames.SqlServer, "decimal(18,4)", "decimal(18,0)", "bigint"),
                new(DialectNames.PostgreSql, "numeric(18,4)", "numeric(18,0)", "bigint"),
                new(DialectNames.MySql, "decimal(18,4)", "decimal(18,0)", "bigint"),
                new(DialectNames.Oracle, "NUMBER(18,4)", "NUMBER(18,0)", "NUMBER(10)"),
                new(DialectNames.Sqlite, "DECIMAL(18,4)", "DECIMAL(18,0)", "BIGINT"),
            ]
        ),
        new(
            "string",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "nvarchar(50)"),
                new(DialectNames.PostgreSql, "varchar(50)"),
                new(DialectNames.MySql, "varchar(50)"),
                new(DialectNames.Oracle, "NVARCHAR2(50)"),
                new(DialectNames.Sqlite, "NVARCHAR(50)"),
            ]
        ),
        new(
            "Guid",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "uniqueidentifier"),
                new(DialectNames.PostgreSql, "uuid"),
                new(DialectNames.MySql, "char(36)"),
                new(DialectNames.Sqlite, "UNIQUEIDENTIFIER"),
            ]
        ),
        new(
            "DateTime",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "datetime2"),
                new(DialectNames.PostgreSql, "timestamp"),
                new(DialectNames.MySql, "datetime(6)"),
                new(DialectNames.Oracle, "TIMESTAMP(6)"),
                new(DialectNames.Sqlite, "DATETIME2"),
            ]
        ),
        new(
            "DateTimeOffset",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "datetimeoffset"),
                new(DialectNames.PostgreSql, "timestamptz"),
                new(DialectNames.Oracle, "TIMESTAMP(6) WITH TIME ZONE"),
                new(DialectNames.Sqlite, "DATETIMEOFFSET"),
            ]
        ),
        new(
            "TimeSpan",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "time"),
                new(DialectNames.PostgreSql, "interval"),
                new(DialectNames.MySql, "time(6)"),
                new(DialectNames.Sqlite, "TIME"),
            ]
        ),
        new(
            "byte[]",
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "varbinary(16)"),
                new(DialectNames.MySql, "varbinary(16)"),
                new(DialectNames.Oracle, "RAW(16)"),
                new(DialectNames.Sqlite, "VARBINARY(16)"),
            ]
        ),
        new(
            Unbounded,
            IsNumeric: false,
            [
                new(DialectNames.SqlServer, "varbinary(max)"),
                new(DialectNames.PostgreSql, "bytea"),
                new(DialectNames.MySql, "longblob"),
                new(DialectNames.Oracle, "BLOB"),
                new(DialectNames.Sqlite, "BLOB"),
            ]
        ),
        // 1 つの表に行バージョンの列は 1 つだけなので、参照する 2 列は同じ長さのバイナリにする
        new(
            RowVersion,
            IsNumeric: false,
            [new(DialectNames.SqlServer, "rowversion", Referencing: "binary(8)")]
        ),
        new(IpAddress, IsNumeric: false, [new(DialectNames.PostgreSql, "inet")]),
        new(IpNetwork, IsNumeric: false, [new(DialectNames.PostgreSql, "cidr")]),
        new(Array, IsNumeric: false, [new(DialectNames.PostgreSql, "integer[]")]),
    ];

    /// <summary>役割の水準</summary>
    public static IReadOnlyList<ColumnRoleLevel> Roles { get; } =
    [
        new("plain"),
        new("plain-nullable", IsNullable: true),
        // DB の中には、計算列が 1 つでもある表の扱いを、ほかの列でも変えるものがある
        new("plain-beside-computed", HasOtherComputed: true),
        new("key", IsKey: true),
        new("unique", IsUnique: true),
        new("unique-nullable", IsUnique: true, IsNullable: true),
        new("unique-with-note", IsUniqueWithNote: true),
        new("key-referenced", IsKey: true, Referenced: ColumnReference.Same),
        new("unique-referenced", IsUnique: true, Referenced: ColumnReference.Same),
        new(
            "unique-nullable-referenced",
            IsUnique: true,
            IsNullable: true,
            Referenced: ColumnReference.Same
        ),
        new("key-beside-referenced-unique", IsKey: true, Referenced: ColumnReference.OtherUnique),
        new("key-beside-unique", IsKey: true, HasOtherUnique: true),
        new("key-referenced-by-narrower", IsKey: true, Referenced: ColumnReference.Narrower),
        new("identity", ValueSource: ColumnValueSource.Identity),
        new("identity-key", IsKey: true, ValueSource: ColumnValueSource.Identity),
        new("identity-unique", IsUnique: true, ValueSource: ColumnValueSource.Identity),
        new(
            "identity-unique-referenced",
            IsUnique: true,
            Referenced: ColumnReference.Same,
            ValueSource: ColumnValueSource.Identity
        ),
        new("computed", ValueSource: ColumnValueSource.Computed),
        new("computed-unique", IsUnique: true, ValueSource: ColumnValueSource.Computed),
        new(
            "computed-unique-referenced",
            IsUnique: true,
            Referenced: ColumnReference.Same,
            ValueSource: ColumnValueSource.Computed
        ),
    ];

    /// <summary>普段の構成の組（外す組を除く、型 × 役割の全部。保存先で動かす段も同じ組を使う）</summary>
    public static IReadOnlyList<ColumnRoleCell> Regular { get; } =
        Cells(ColumnRoleVariant.Regular, Types, type => type.Spellings.Take(1));

    /// <summary>普段の実行で流す組（普段の構成と、双方向同期の構成）</summary>
    /// <remarks>
    /// 同期の構成は、QuickER 版の Repository を 2 つの DB で動かす形なので、1 つの保存先で動かす段（Integration の <c>ColumnTypeRole</c>）は
    /// 使わない。
    /// </remarks>
    public static IReadOnlyList<ColumnRoleCell> RegularWithSync { get; } =
    [.. Regular, .. SyncCells(ColumnRoleVariant.Sync)];

    /// <summary>夜間に流す組（値オブジェクトあり・除外なし・代表でない方言の綴り）</summary>
    public static IReadOnlyList<ColumnRoleCell> Nightly { get; } =
    [
        .. Cells(ColumnRoleVariant.ValueObjects, Types, type => type.Spellings.Take(1)),
        // 除外のオプションが見るのは無制限バイナリの列だけなので、ほかの型は普段の構成と同じ生成物になる
        .. Cells(
            ColumnRoleVariant.IncludeUnbounded,
            [.. Types.Where(type => type.Name == Unbounded)],
            type => type.Spellings.Take(1)
        ),
        .. Cells(ColumnRoleVariant.OtherSpelling, Types, type => type.Spellings.Skip(1)),
    ];

    /// <summary>夜間に流す組と、双方向同期の構成の夜間の組（値オブジェクトあり）</summary>
    public static IReadOnlyList<ColumnRoleCell> NightlyWithSync { get; } =
    [.. Nightly, .. SyncCells(ColumnRoleVariant.SyncValueObjects)];

    /// <summary>組を外す理由（どの方言の図でも起こらない組だけ。外さなければ null）</summary>
    /// <param name="type">型の水準</param>
    /// <param name="role">役割の水準</param>
    public static string? ExclusionOf(ColumnTypeLevel type, ColumnRoleLevel role)
    {
        if (role.ValueSource == ColumnValueSource.Identity && !type.IsNumeric)
        {
            return "採番は数の列だけが持つ（5 方言とも、数でない型の採番の列を作れない）";
        }

        if (
            role.Referenced == ColumnReference.Narrower
            && type.Spellings.All(spelling => spelling.Narrower is null)
        )
        {
            return "参照する列に置ける、C# の型がより狭い型が、どの方言にも無い";
        }

        return null;
    }

    /// <summary>双方向同期を生成する構成か</summary>
    /// <param name="variant">構成</param>
    public static bool IsSync(ColumnRoleVariant variant) =>
        variant is ColumnRoleVariant.Sync or ColumnRoleVariant.SyncValueObjects;

    /// <summary>同期の構成で流す組か（主キーの型はキーのテキスト形を書く式を、無制限バイナリの列は blob の一覧を変える）</summary>
    /// <remarks>
    /// <para>
    /// 主キーでない役割と、同じ表の別の列が役割を持つ形は、対象の列の型がキーのテキスト形の式に現れない。
    /// </para>
    /// <para>
    /// 除外した無制限バイナリの列は、主キーでなくても同期の記述子の一覧に載る。載るかは値の出どころ（利用者か DB か）で決まるので、
    /// DB が値を作る役割の全部と、対照の <c>plain</c> を流す。残りの役割の、一覧とその読み書きは <c>SyncFixture</c> と
    /// <c>SyncModelFixture</c> を使う同期のテストが見る。
    /// </para>
    /// </remarks>
    /// <param name="type">型の水準</param>
    /// <param name="role">役割の水準</param>
    public static bool AffectsSync(ColumnTypeLevel type, ColumnRoleLevel role) =>
        (
            role is { IsKey: true, HasOtherUnique: false }
            && role.Referenced != ColumnReference.OtherUnique
        )
        || (
            type.Name == Unbounded
            && (role.ValueSource != ColumnValueSource.User || role.Name == "plain")
        );

    /// <summary>組の図を作る</summary>
    /// <param name="cell">組</param>
    public static ErDiagram Diagram(ColumnRoleCell cell)
    {
        var (_, role, _, spelling) = cell;
        var numberType = NumberTypeOf(cell);
        var diagram = new ErDiagram { TargetDbms = spelling.Dialect };
        var parent = new Entity { TableName = ParentTable };
        diagram.Entities.Add(parent);

        if (!role.IsKey)
        {
            AddColumn(parent, RowNumberColumn, numberType, isKey: true);
        }

        var value = AddColumn(
            parent,
            ValueColumn,
            role.ValueSource == ColumnValueSource.Identity
                ? spelling.Identity ?? spelling.Text
                : spelling.Text,
            role.IsKey,
            role.IsNullable
        );
        value.IsIdentity = role.ValueSource == ColumnValueSource.Identity;
        value.IsComputed = role.ValueSource == ColumnValueSource.Computed;
        var note = AddColumn(parent, "note", numberType, isNullable: true);

        if (role.IsUnique)
        {
            parent.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [value.Id] });
        }

        if (role.IsUniqueWithNote)
        {
            parent.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [value.Id, note.Id] });
        }

        var otherUnique =
            role.HasOtherUnique || role.Referenced == ColumnReference.OtherUnique
                ? AddColumn(parent, OtherUniqueColumn, numberType)
                : null;

        if (otherUnique is not null)
        {
            parent.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = [otherUnique.Id] });
        }

        if (role.HasOtherComputed)
        {
            AddColumn(parent, OtherComputedColumn, numberType).IsComputed = true;
        }

        if (role.Referenced == ColumnReference.None)
        {
            return diagram;
        }

        var referenced = role.Referenced == ColumnReference.OtherUnique ? otherUnique! : value;

        var linkType = role.Referenced switch
        {
            ColumnReference.Narrower => spelling.Narrower!,
            ColumnReference.OtherUnique => numberType,
            _ => spelling.Referencing ?? value.DataType,
        };
        var child = new Entity { TableName = ChildTable };
        diagram.Entities.Add(child);
        AddColumn(child, "kid_no", numberType, isKey: true);

        foreach (var (name, isNullable) in ChildLinks)
        {
            var link = AddColumn(child, name, linkType, isNullable: isNullable);
            link.IsForeignKey = true;
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = parent.Id,
                    TargetEntityId = child.Id,
                    ColumnPairs = [new RelationshipColumnPair(referenced.Id, link.Id)],
                    // 型の違う外部キーを断る DB がある（SQL Server・MySQL）ので、どの方言でも描ける論理の制約にする
                    IsLogical = role.Referenced == ColumnReference.Narrower,
                }
            );
        }

        return diagram;
    }

    /// <summary>組の生成オプション（QuickER 版・EF Core・インメモリ・リモート・EditModel・Mapper を同じ出力に入れる）</summary>
    /// <param name="cell">組</param>
    /// <remarks>
    /// QuickER 版の方言は、SQL Server の綴りの組では SQL Server、ほかの組では SQLite にする。型ごとのパラメータの束縛と読み戻しには
    /// SQL Server の側にだけ出るコードがあり、SQLite の出力ではコンパイルされない。2 方言を 1 つの出力に入れる形は EF Core と併用できないので、
    /// 同期の構成は EF Core を出さない。
    /// </remarks>
    public static CodeGenerationOptions Options(ColumnRoleCell cell) =>
        new()
        {
            RootNamespace = "Sample.Domain",
            GenerateEditModels = true,
            GenerateMappers = true,
            GenerateRepositories = true,
            RepositoryDialects = cell switch
            {
                { HasSync: true } => [DialectNames.SqlServer, DialectNames.Sqlite],
                { Spelling.Dialect: DialectNames.SqlServer } => [DialectNames.SqlServer],
                _ => [DialectNames.Sqlite],
            },
            GenerateInMemoryRepositories = true,
            GenerateEfCoreRepositories = !cell.HasSync,
            GenerateSyncSupport = cell.HasSync,
            GenerateRemoteContracts = true,
            GenerateRemoteServices = true,
            UseRuntimePackages = true,
            GenerateValueObjects =
                cell.Variant
                    is ColumnRoleVariant.ValueObjects
                        or ColumnRoleVariant.SyncValueObjects,
            ExcludeUnboundedBinaryColumns = cell.Variant != ColumnRoleVariant.IncludeUnbounded,
        };

    /// <summary>型マッパーの答えの種類（型の水準の名前と同じ文字列。配列は要素の型に依らず 1 つ）</summary>
    /// <param name="info">型マッパーの答え</param>
    public static string KindOf(CSharpTypeInfo info) =>
        info switch
        {
            { IsArray: true } => Array,
            { IsRowVersion: true } => RowVersion,
            { IsUnboundedBinary: true } => Unbounded,
            _ => info.TypeName,
        };

    /// <summary>子の表の参照する列（NOT NULL と NULL を許す列）</summary>
    private static (string Name, bool IsNullable)[] ChildLinks =>
        [(RequiredLinkColumn, false), (OptionalLinkColumn, true)];

    private static List<ColumnRoleCell> Cells(
        ColumnRoleVariant variant,
        IReadOnlyList<ColumnTypeLevel> types,
        Func<ColumnTypeLevel, IEnumerable<ColumnTypeSpelling>> spellings
    ) =>
        [
            .. from type in types
            from spelling in spellings(type)
            from role in Roles
            where
                ExclusionOf(type, role) is null
                && (role.Referenced != ColumnReference.Narrower || spelling.Narrower is not null)
            select new ColumnRoleCell(type, role, variant, spelling),
        ];

    /// <summary>同期の構成の組（型ごとに 1 つの綴り）</summary>
    /// <remarks>
    /// キーのテキスト形の式は C# の型だけで決まるので、方言の綴りの全部は流さない。同期の 2 方言の型マッパーが違う型と読む綴り（<c>real</c>
    /// は SQL Server が単精度・SQLite が倍精度）は、同期の前に型の食い違いで断られる。その組は <c>DialectTypeTableTests</c> が見る。
    /// </remarks>
    private static IEnumerable<ColumnRoleCell> SyncCells(ColumnRoleVariant variant) =>
        from type in Types
        from role in Roles
        where
            ExclusionOf(type, role) is null
            && AffectsSync(type, role)
            && (
                role.Referenced != ColumnReference.Narrower
                || (type.SyncSpelling ?? type.Spellings[0]).Narrower is not null
            )
        select new ColumnRoleCell(type, role, variant, type.SyncSpelling ?? type.Spellings[0]);

    /// <summary>対象の列でない列に使う、int になる綴り</summary>
    /// <param name="cell">組（同期の構成は、2 方言の型マッパーがどちらも int と読む綴りにする）</param>
    private static string NumberTypeOf(ColumnRoleCell cell) =>
        cell.HasSync ? "int" : NumberTypeOf(cell.Spelling.Dialect);

    private static string NumberTypeOf(string dialect) =>
        Types.Single(type => type.Name == "int").Spellings.Single(s => s.Dialect == dialect).Text;

    private static Column AddColumn(
        Entity table,
        string name,
        string dataType,
        bool isKey = false,
        bool isNullable = false
    )
    {
        var column = new Column
        {
            Name = name,
            DataType = dataType,
            IsPrimaryKey = isKey,
            IsNullable = isNullable,
        };
        table.Columns.Add(column);
        return column;
    }
}
