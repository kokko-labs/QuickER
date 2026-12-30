using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Provider.Sqlite;

/// <summary>SQLite 向けの <see cref="IDatabaseProvider"/> 実装（Microsoft.Data.Sqlite ベース）</summary>
/// <remarks>
/// SQLite はファイル型 DB のため既定ポートを持たない（<see cref="DefaultPort"/> は <c>null</c>）。
/// DB 同期（<see cref="SyncScriptBuilder"/> / <see cref="SyncExecutor"/>）はテーブル再構築方式で対応する
/// （<see cref="GetSyncCapabilities"/> が rebuild を宣言し、<see cref="SyncPlanner"/> が合成計画を組み立てる）。
/// </remarks>
public sealed class SqliteProvider : IDatabaseProvider
{
    /// <summary>CLI の <c>--provider</c> 値</summary>
    public const string ProviderName = DialectNames.Sqlite;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public string DisplayName => "SQLite";

    /// <inheritdoc />
    public int? DefaultPort => null;

    /// <inheritdoc />
    public ISchemaImporter SchemaImporter { get; } = new SqliteSchemaImporter();

    /// <inheritdoc />
    public IColumnTypeMapper TypeMapper { get; } = new SqliteCSharpTypeMapper();

    /// <inheritdoc />
    public ITypeCatalog TypeCatalog { get; } = new SqliteTypeCatalog();

    /// <inheritdoc />
    public ISyncScriptBuilder SyncScriptBuilder { get; } = new SqliteSyncScriptBuilder();

    /// <inheritdoc />
    /// <remarks>
    /// SQLite は逐次 DDL での列型変更・列削除・FK 変更が制限され、多くの変更はテーブル再構築が必要。
    /// 制約名も永続化されない（合成名）ため、対応能力は最小に宣言する。
    /// </remarks>
    public SyncDialectCapabilities GetSyncCapabilities(string? tableSchema) =>
        Capabilities.ForTableSchema(tableSchema);

    /// <summary>同期の方言の宣言（図のスキーマの名前を当てる前）</summary>
    private static SyncDialectCapabilities Capabilities { get; } =
        new()
        {
            SupportsAlterColumn = false,
            SupportsForeignKeyAlter = false,
            SupportsDescriptions = false,
            AlterColumnRequiresForeignKeyRebuild = false,
            AlterColumnRequiresKeyConstraintRebuild = false,
            ForeignKeyRequiresLeadingIndex = false,
            PersistsForeignKeyConstraintNames = false,
            ColumnReorder = ColumnReorderMode.Rebuild,
            // SQLite は宣言した型の綴りをそのまま返すので、型表記の正規化は恒等
            NormalizeTypeNotation = static type => type,
            SupportsOnUpdateAction = true,
            SupportsSetDefaultAction = true,
            SetDefaultRequiresColumnDefault = false,
            SetNullRequiresNullableChildColumn = false,
            SupportsSchemaQualifiedTableNames = false,
            ChecksDefaultOnColumnTypeChange = false,
            TypeKindChangeRequiresEmptyColumn = false,
            PrecisionDecreaseRequiresEmptyColumn = false,
            FillOfAddedNotNullColumn = static _ => AddedNotNullColumnFill.Refused,
            AllowsColumnWithoutType = true,
            WidensType = TypeWidening.WidensCommonTypes,
            RevalidatesOnRowCopy = static _ => false,
            LengthLimits = null,
            AlterColumnBlockedByComputedColumn = false,
            SupportsComputedColumnTypeChange = false,
            ComputedColumnInPrimaryKey = ComputedColumnInPrimaryKey.Accepted,
            SupportsUniqueConstraintOnPrimaryKey = false,
            ReferencedKeyRequiresSameColumnOrder = false,
            ForeignKeySupportAfterKeyDrop = null,
            ForeignKeyAllowsStringLengthDifference = true,
            ForeignKeyAllowsIntegerWidthDifference = true,
            ForeignKeyColumnWidening = ForeignKeyColumnWidening.Accepted,
            IncompatibleForeignKeyTypeVerdict = static (_, _) => ForeignKeyTypeVerdict.Accepts,
            DifferingForeignKeyTypesOnAddition = static (_, _) => ForeignKeyAdditionVerdict.Accepts,
            UniqueConstraintComparesPartiallyNullKeys = false,
            ConstraintNameScope = ConstraintNameScope.None,
            ConstraintNamesDistinguishCase = ConstraintNameCasing.DistinguishesCase(ProviderName),
            UnqualifiedTableSchema = null,
            AllowsDuplicateForeignKeyDefinitions = true,
            TransactionalDdl = true,
            IdentifierLengthLimit = SqliteIdentifier.Limit,
            TruncatesLongIdentifiers = false,
            // 宣言の型 INTEGER の単一列の主キーは rowid の別名で、入れた NULL を採番の値へ置き換える
            SingleColumnPrimaryKeyReplacesNull = SqliteRowidAlias.IsAliasType,
        };

    /// <inheritdoc />
    public ISchemaSyncExecutor SyncExecutor { get; } = new SqliteSchemaSyncExecutor();

    /// <inheritdoc />
    public IDdlGenerator DdlGenerator { get; } = new SqliteDdlGenerator();

    /// <inheritdoc />
    public string BuildConnectionString(DbConnectionSettings settings) =>
        SqliteConnectionStringFactory.Build(settings);

    /// <inheritdoc />
    public string GetDatabaseName(DbConnectionSettings settings) => settings.FilePath;
}
