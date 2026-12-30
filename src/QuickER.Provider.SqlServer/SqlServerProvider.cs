using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Provider.SqlServer;

/// <summary>SQL Server 向けの <see cref="IDatabaseProvider"/> 実装（SqlClient ベース）</summary>
public sealed class SqlServerProvider : IDatabaseProvider
{
    /// <summary>CLI の <c>--provider</c> 値</summary>
    public const string ProviderName = DialectNames.SqlServer;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public string DisplayName => "SQL Server";

    /// <inheritdoc />
    public int? DefaultPort => null;

    /// <inheritdoc />
    public ISchemaImporter SchemaImporter { get; } = new SqlServerSchemaImporter();

    /// <inheritdoc />
    public IColumnTypeMapper TypeMapper { get; } = new SqlServerCSharpTypeMapper();

    /// <inheritdoc />
    public ITypeCatalog TypeCatalog { get; } = new SqlServerTypeCatalog();

    /// <inheritdoc />
    public ISyncScriptBuilder SyncScriptBuilder { get; } = new SqlServerSyncScriptBuilder();

    /// <inheritdoc />
    /// <remarks>
    /// FK・主キー・一意制約に参加している列の型変更は依存エラー（Msg 5074）になるため、
    /// <see cref="SyncDialectCapabilities.AlterColumnRequiresForeignKeyRebuild"/> と
    /// <see cref="SyncDialectCapabilities.AlterColumnRequiresKeyConstraintRebuild"/> を立てて
    /// プランナーにそれらの自動 DROP / ADD を組ませる。型表記の比較は <see cref="SqlServerTypeNotation.Normalize"/>
    /// （取込が返す表記）へ寄せてから行う。
    /// </remarks>
    public SyncDialectCapabilities GetSyncCapabilities(string? tableSchema) =>
        Capabilities.ForTableSchema(tableSchema);

    /// <summary>同期の方言の宣言（図のスキーマの名前を当てる前）</summary>
    private static SyncDialectCapabilities Capabilities { get; } =
        new()
        {
            SupportsAlterColumn = true,
            SupportsForeignKeyAlter = true,
            SupportsDescriptions = true,
            AlterColumnRequiresForeignKeyRebuild = true,
            AlterColumnRequiresKeyConstraintRebuild = true,
            ForeignKeyRequiresLeadingIndex = false,
            PersistsForeignKeyConstraintNames = true,
            ColumnReorder = ColumnReorderMode.None,
            NormalizeTypeNotation = SqlServerTypeNotation.Normalize,
            SupportsOnUpdateAction = true,
            SupportsSetDefaultAction = true,
            SetDefaultRequiresColumnDefault = true,
            SetNullRequiresNullableChildColumn = true,
            SupportsSchemaQualifiedTableNames = true,
            ChecksDefaultOnColumnTypeChange = true,
            TypeKindChangeRequiresEmptyColumn = false,
            PrecisionDecreaseRequiresEmptyColumn = false,
            FillOfAddedNotNullColumn = static _ => AddedNotNullColumnFill.Refused,
            AllowsColumnWithoutType = false,
            RevalidatesOnRowCopy = static _ => false,
            LengthLimits = null,
            WidensType = static (oldType, newType) =>
                TypeWidening.WidensCommonTypes(
                    SqlServerTypeNotation.Normalize(oldType),
                    SqlServerTypeNotation.Normalize(newType)
                ),
            AlterColumnBlockedByComputedColumn = true,
            SupportsComputedColumnTypeChange = false,
            ComputedColumnInPrimaryKey = ComputedColumnInPrimaryKey.RefusedWhenNullable,
            SupportsUniqueConstraintOnPrimaryKey = true,
            ReferencedKeyRequiresSameColumnOrder = true,
            ForeignKeySupportAfterKeyDrop = ForeignKeySupportAfterKeyDrop.BoundKey,
            ForeignKeyAllowsStringLengthDifference = false,
            ForeignKeyAllowsIntegerWidthDifference = false,
            ForeignKeyColumnWidening = ForeignKeyColumnWidening.Refused,
            IncompatibleForeignKeyTypeVerdict = static (_, _) => ForeignKeyTypeVerdict.Refuses,
            DifferingForeignKeyTypesOnAddition = static (_, _) => ForeignKeyAdditionVerdict.Refuses,
            UniqueConstraintComparesPartiallyNullKeys = false,
            ConstraintNameScope = ConstraintNameScope.Schema,
            ConstraintNamesDistinguishCase = ConstraintNameCasing.DistinguishesCase(ProviderName),
            UnqualifiedTableSchema = DefaultTableSchemas.Find(ProviderName),
            AllowsDuplicateForeignKeyDefinitions = true,
            TransactionalDdl = true,
            IdentifierLengthLimit = SqlIdentifier.Limit,
            TruncatesLongIdentifiers = false,
            SingleColumnPrimaryKeyReplacesNull = static _ => false,
        };

    /// <inheritdoc />
    public ISchemaSyncExecutor SyncExecutor { get; } = new SqlServerSchemaSyncExecutor();

    /// <inheritdoc />
    public IDdlGenerator DdlGenerator { get; } = new SqlServerDdlGenerator();

    /// <inheritdoc />
    public string BuildConnectionString(DbConnectionSettings settings) =>
        SqlServerConnectionStringFactory.Build(settings);

    /// <inheritdoc />
    public string GetDatabaseName(DbConnectionSettings settings) => settings.Database;
}
