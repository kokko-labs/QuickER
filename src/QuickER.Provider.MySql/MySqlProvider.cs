using QuickER.Dialects;
using QuickER.Provider;

namespace QuickER.Provider.MySql;

/// <summary>MySQL 向けの <see cref="IDatabaseProvider"/> 実装（MySqlConnector ベース）</summary>
public sealed class MySqlProvider : IDatabaseProvider
{
    /// <summary>CLI の <c>--provider</c> 値</summary>
    public const string ProviderName = DialectNames.MySql;

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public string DisplayName => "MySQL";

    /// <inheritdoc />
    public int? DefaultPort => MySqlConnectionStringFactory.DefaultPort;

    /// <inheritdoc />
    public ISchemaImporter SchemaImporter { get; } = new MySqlSchemaImporter();

    /// <inheritdoc />
    public IColumnTypeMapper TypeMapper { get; } = new MySqlCSharpTypeMapper();

    /// <inheritdoc />
    public ITypeCatalog TypeCatalog { get; } = new MySqlTypeCatalog();

    /// <inheritdoc />
    public ISyncScriptBuilder SyncScriptBuilder { get; } = new MySqlSyncScriptBuilder();

    /// <inheritdoc />
    /// <remarks>
    /// MySQL は <c>ALTER TABLE ... MODIFY ... AFTER</c> による列順のネイティブ変更が可能。
    /// 外部キーの両端の列の型変更を拒否するため、列定義変更の前後で外部キーを外して付け直す。
    /// 旧主キーの索引に支えられた自表の外部キーも、主キー変更の前後で外して付け直す（エラー 1553 対策）。
    /// 型表記の比較は <see cref="MySqlTypeNotation.Normalize"/>（取込が返す表記）へ寄せてから行う。
    /// InnoDB は参照アクションの <c>SET DEFAULT</c> を宣言として受け付けるが効かせない（親を消すと外部キーエラー＝
    /// <c>NO ACTION</c> と同じ）ので、DDL・同期は句を省いて注意コメントを置き、差分の比較でも <c>NO ACTION</c> へ畳む。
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
            AlterColumnRequiresKeyConstraintRebuild = false,
            ForeignKeyRequiresLeadingIndex = true,
            PersistsForeignKeyConstraintNames = true,
            ColumnReorder = ColumnReorderMode.Native,
            NormalizeTypeNotation = MySqlTypeNotation.Normalize,
            SupportsOnUpdateAction = true,
            SupportsSetDefaultAction = false,
            SetDefaultRequiresColumnDefault = false,
            SetNullRequiresNullableChildColumn = true,
            SupportsSchemaQualifiedTableNames = true,
            ChecksDefaultOnColumnTypeChange = true,
            TypeKindChangeRequiresEmptyColumn = false,
            PrecisionDecreaseRequiresEmptyColumn = false,
            FillOfAddedNotNullColumn = MySqlTypeWidening.FillOfAddedNotNullColumn,
            AllowsColumnWithoutType = false,
            WidensType = MySqlTypeWidening.Widens,
            RevalidatesOnRowCopy = MySqlTypeWidening.RevalidatesOnRowCopy,
            LengthLimits = MySqlLengthLimits.Declaration,
            AlterColumnBlockedByComputedColumn = false,
            SupportsComputedColumnTypeChange = true,
            ComputedColumnInPrimaryKey = ComputedColumnInPrimaryKey.RefusedWhenVirtual,
            SupportsUniqueConstraintOnPrimaryKey = true,
            ReferencedKeyRequiresSameColumnOrder = true,
            ForeignKeySupportAfterKeyDrop = ForeignKeySupportAfterKeyDrop.SameColumnsInOrder,
            ForeignKeyAllowsStringLengthDifference = true,
            ForeignKeyAllowsIntegerWidthDifference = false,
            ForeignKeyColumnWidening = ForeignKeyColumnWidening.WithinLengthPrefix,
            IncompatibleForeignKeyTypeVerdict = MySqlForeignKeyTypes.Verdict,
            DifferingForeignKeyTypesOnAddition = MySqlForeignKeyTypes.OnAddition,
            UniqueConstraintComparesPartiallyNullKeys = false,
            ConstraintNameScope = ConstraintNameScope.ForeignKeysInSchemaAnyInTable,
            ConstraintNamesDistinguishCase = ConstraintNameCasing.DistinguishesCase(ProviderName),
            UnqualifiedTableSchema = null,
            AllowsDuplicateForeignKeyDefinitions = true,
            TransactionalDdl = false,
            IdentifierLengthLimit = MySqlIdentifier.Limit,
            TruncatesLongIdentifiers = false,
            SingleColumnPrimaryKeyReplacesNull = static _ => false,
        };

    /// <inheritdoc />
    public ISchemaSyncExecutor SyncExecutor { get; } = new MySqlSchemaSyncExecutor();

    /// <inheritdoc />
    public IDdlGenerator DdlGenerator { get; } = new MySqlDdlGenerator();

    /// <inheritdoc />
    public string BuildConnectionString(DbConnectionSettings settings) =>
        MySqlConnectionStringFactory.Build(settings);

    /// <inheritdoc />
    public string GetDatabaseName(DbConnectionSettings settings) => settings.Database;
}
