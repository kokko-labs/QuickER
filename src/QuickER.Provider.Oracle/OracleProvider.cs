using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Provider.Oracle;

/// <summary>Oracle 向けの <see cref="IDatabaseProvider"/> 実装（Oracle.ManagedDataAccess.Core ベース）</summary>
public sealed class OracleProvider : IDatabaseProvider
{
    /// <summary>CLI の <c>--provider</c> 値</summary>
    public const string ProviderName = DialectNames.Oracle;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public string DisplayName => "Oracle";

    /// <inheritdoc />
    public int? DefaultPort => OracleConnectionStringFactory.DefaultPort;

    /// <inheritdoc />
    public ISchemaImporter SchemaImporter { get; } = new OracleSchemaImporter();

    /// <inheritdoc />
    public IColumnTypeMapper TypeMapper { get; } = new OracleCSharpTypeMapper();

    /// <inheritdoc />
    public ITypeCatalog TypeCatalog { get; } = new OracleTypeCatalog();

    /// <inheritdoc />
    public ISyncScriptBuilder SyncScriptBuilder { get; } = new OracleSyncScriptBuilder();

    /// <inheritdoc />
    /// <remarks>
    /// Oracle の外部キーは <c>ON UPDATE</c> も <c>ON DELETE SET DEFAULT</c> も持たない（DDL・同期は注意コメントを
    /// 出して句を省く）。差分の比較で図のそれらを <c>NO ACTION</c> へ畳まないと、同期しても消えない外部キーの差分が
    /// 出続ける（既定どおり追加だけを選ぶと同じ名前の外部キーで ORA-02275）。型表記の比較は
    /// <see cref="OracleTypeNotation.Normalize"/>（取込が返す表記）へ寄せてから行う。
    /// </remarks>
    public SyncDialectCapabilities GetSyncCapabilities(string? tableSchema) =>
        Capabilities.ForTableSchema(tableSchema);

    /// <summary>同期の方言の宣言（<see cref="GetSyncCapabilities"/> の値。同期スクリプトの組み立ても型の比べ方をここから引く）</summary>
    internal static SyncDialectCapabilities Capabilities { get; } =
        new()
        {
            SupportsAlterColumn = true,
            SupportsForeignKeyAlter = true,
            SupportsDescriptions = true,
            AlterColumnRequiresForeignKeyRebuild = false,
            AlterColumnRequiresKeyConstraintRebuild = false,
            ForeignKeyRequiresLeadingIndex = false,
            PersistsForeignKeyConstraintNames = true,
            ColumnReorder = ColumnReorderMode.None,
            NormalizeTypeNotation = OracleTypeNotation.Normalize,
            SupportsOnUpdateAction = false,
            SupportsSetDefaultAction = false,
            SetDefaultRequiresColumnDefault = false,
            SetNullRequiresNullableChildColumn = false,
            SupportsSchemaQualifiedTableNames = true,
            ChecksDefaultOnColumnTypeChange = true,
            TypeKindChangeRequiresEmptyColumn = true,
            PrecisionDecreaseRequiresEmptyColumn = true,
            FillOfAddedNotNullColumn = static _ => AddedNotNullColumnFill.Refused,
            AllowsColumnWithoutType = false,
            WidensType = OracleTypeWidening.Widens,
            RevalidatesOnRowCopy = static _ => false,
            LengthLimits = null,
            AlterColumnBlockedByComputedColumn = true,
            SupportsComputedColumnTypeChange = false,
            ComputedColumnInPrimaryKey = ComputedColumnInPrimaryKey.Accepted,
            SupportsUniqueConstraintOnPrimaryKey = false,
            ReferencedKeyRequiresSameColumnOrder = false,
            ForeignKeySupportAfterKeyDrop = ForeignKeySupportAfterKeyDrop.BoundKey,
            ForeignKeyAllowsStringLengthDifference = true,
            ForeignKeyAllowsIntegerWidthDifference = true,
            ForeignKeyColumnWidening = ForeignKeyColumnWidening.Accepted,
            IncompatibleForeignKeyTypeVerdict = OracleForeignKeyTypes.Verdict,
            DifferingForeignKeyTypesOnAddition = OracleForeignKeyTypes.OnAddition,
            UniqueConstraintComparesPartiallyNullKeys = true,
            ConstraintNameScope = ConstraintNameScope.Schema,
            ConstraintNamesDistinguishCase = ConstraintNameCasing.DistinguishesCase(ProviderName),
            UnqualifiedTableSchema = null,
            AllowsDuplicateForeignKeyDefinitions = false,
            TransactionalDdl = false,
            IdentifierLengthLimit = OracleIdentifier.Limit,
            TruncatesLongIdentifiers = false,
            SingleColumnPrimaryKeyReplacesNull = static _ => false,
        };

    /// <inheritdoc />
    public ISchemaSyncExecutor SyncExecutor { get; } = new OracleSchemaSyncExecutor();

    /// <inheritdoc />
    public IDdlGenerator DdlGenerator { get; } = new OracleDdlGenerator();

    /// <inheritdoc />
    public string BuildConnectionString(DbConnectionSettings settings) =>
        OracleConnectionStringFactory.Build(settings);

    /// <inheritdoc />
    public string GetDatabaseName(DbConnectionSettings settings) =>
        OracleConnectionStringFactory.ServiceOf(settings);
}
