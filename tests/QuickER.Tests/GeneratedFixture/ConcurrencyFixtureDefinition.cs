using QuickER.CodeGen.CSharp;
using QuickER.Model;

namespace QuickER.Tests.GeneratedConcurrencyFixture;

/// <summary>
/// rowversion 列 × 値オブジェクト（<see cref="CodeGenerationOptions.GenerateValueObjects"/>）の組み合わせを
/// 固定するフィクスチャの単一ソース
/// </summary>
/// <remarks>
/// <para>
/// VO 有効時の rowversion プロパティは素の <c>byte[]</c> ではなく VO 型（<c>RowVerValue</c>）になる。
/// 版番号の書き戻し・読み出しはすべてリフレクション（<c>PropertyInfo.SetValue</c> / <c>GetValue</c>）で行われるため、
/// 生の <c>byte[]</c> をそのまま渡すと <c>ArgumentException</c> になる。この組み合わせのフィクスチャが無かったため
/// 全テストが素通りしていた（DB は更新済みなのに保存が例外・手元の版は古いまま＝次回保存が偽の競合）。
/// 本フィクスチャは QuickER 版 Repository（SQL Server 方言）・EF Core・インメモリ・リモートサービスの
/// 4 経路すべてを 1 アセンブリへ生成し、各経路の実行時テストで回帰を恒久固定する。
/// </para>
/// <para>
/// 図は親子 2 テーブルの最小構成で、<b>親子ともに rowversion 列を持つ</b>（グラフ保存の版チェック・
/// 版対応表の往復がカスケード経路まで効くことを検証できる）:
/// </para>
/// <list type="bullet">
///   <item><c>gadgets</c>: <c>gadget_id</c>（int・PK）／<c>name</c>（nvarchar(50)・NOT NULL）／<c>row_ver</c>（rowversion・NOT NULL）</item>
///   <item><c>gadget_notes</c>: <c>note_id</c>（int・PK）／<c>gadget_id</c>（int・FK）／<c>note</c>（nvarchar(100)・NOT NULL）／<c>row_ver</c>（rowversion・NOT NULL）</item>
/// </list>
/// <para>
/// <c>row_ver</c> は両テーブルで同一定義のため VO は 1 クラス（<c>RowVerValue</c>＝<c>ValueObjectBinaryBase</c> 派生）に
/// 集約される。<c>gadget_id</c> も PK 側と FK 側で共有される（<c>QueryFixture</c> の <c>customer_id</c> と同流儀）。
/// NOT NULL にするのは実 SQL Server の <c>rowversion</c> の実態に合わせるため（DB が必ず採番する）。
/// 文字列列は Unicode（<c>nvarchar</c>）で統一する（可搬フィクスチャの不変条件）。
/// </para>
/// <para>
/// あわせて、行バージョンを持つ表の代替キー（主キーでない一意制約を外部キーが参照する列）の書き込みを SQL Server で確かめる
/// 2 表を置く（<c>BackendParitySqlServerRuntimeTests</c> のケース。上の 2 表とは独立）:
/// </para>
/// <list type="bullet">
///   <item><c>kits</c>: <c>kit_id</c>（int・PK）／<c>code</c>（nvarchar(20)・NOT NULL・一意制約）／<c>name</c>（nvarchar(50)・NOT NULL）／<c>row_ver</c>（rowversion・NOT NULL）</item>
///   <item><c>kit_parts</c>: <c>part_id</c>（int・PK）／<c>kit_code</c>（nvarchar(20)・NULL 許容・<c>kits.code</c> への FK・NO ACTION）</item>
/// </list>
/// <para>
/// あわせて、EF Core の SaveChanges が書く列を持たない表（キーの列と DB が値を作る列だけ）の更新を SQL Server で確かめる
/// 4 表を置く（<c>BackendParitySqlServerRuntimeTests</c> のケース。上の表とは独立）:
/// </para>
/// <list type="bullet">
///   <item><c>tags</c>: <c>tag_id</c>（int・PK）／<c>code</c>（nvarchar(20)・NOT NULL・一意制約＝<c>tag_links.tag_code</c> が参照する代替キー）／<c>row_ver</c>（rowversion・NOT NULL）</item>
///   <item><c>tag_links</c>: <c>link_id</c>（int・PK）／<c>tag_code</c>（nvarchar(20)・NULL 許容・<c>tags.code</c> への FK・NO ACTION）</item>
///   <item><c>stamps</c>: <c>stamp_id</c>（int・PK）／<c>row_ver</c>（rowversion・NOT NULL）</item>
///   <item><c>markers</c>: <c>marker_id</c>（int・PK）だけ</item>
/// </list>
/// <para>
/// あわせて、日時のオフセットを持つ代替キーの 2 表（<c>slots</c>・<c>slot_bookings</c>）を置く（<see cref="AddOffsetAlternateKeyTables"/>）。
/// </para>
/// <para>
/// あわせて、代替キーと除外する無制限バイナリ列だけを書ける列に持つ親子の 2 表（<c>manuals</c>・<c>manual_pages</c>）を置く
/// （<see cref="AddExcludedBlobAlternateKeyTables"/>）。
/// </para>
/// <para>
/// あわせて、文字列と <c>binary(4)</c> の主キーに行バージョンと除外する無制限バイナリ列を持つ 2 表（<c>folios</c>・<c>seals</c>）を置く
/// （<see cref="AddHookRereadKeyTables"/>）。
/// </para>
/// <para>
/// あわせて、キーでない列の名前が <c>id</c>・<c>original_row_version</c> の親子の 2 表（<c>things</c>・<c>thing_parts</c>）を置く
/// （<see cref="AddIdNamedColumnTables"/>）。
/// </para>
/// <para>
/// あわせて、自分の表への外部キーと行バージョンを持つ 2 表（<c>folders</c>・<c>racks</c>）を置く
/// （<see cref="AddSelfReferenceVersionTables"/>）。
/// </para>
/// <para>
/// あわせて「DB 採番列は EditModel の入力必須にしない」も本図で固定する。VO 有無に依らず rowversion 列は
/// <c>IsRequired=false</c>／Mapper は「入力があるときだけ代入」になり、新規行の EditModel 保存が成立する。
/// </para>
/// </remarks>
public static class ConcurrencyFixtureDefinition
{
    /// <summary>生成フィクスチャの名前空間（既存フィクスチャと衝突しない専用 namespace）</summary>
    public const string NamespaceName = "QuickER.Tests.GeneratedConcurrencyFixture";

    /// <summary>コミット済みフィクスチャファイル名（本体）</summary>
    public const string OutputFileName = "ConcurrencyFixture.g.cs";

    /// <summary>コミット済みフィクスチャファイル名（サーバー実装）</summary>
    public const string ServerOutputFileName = "ConcurrencyFixture.RemoteServer.g.cs";

    /// <summary>
    /// フィクスチャ生成に用いる決定的なオプション。
    /// SQL Server 方言のQuickER 版 Repository・EF Core・インメモリ・リモートサービスを VO 有効で併存させる
    /// </summary>
    public static CodeGenerationOptions Options { get; } =
        new()
        {
            RootNamespace = NamespaceName,
            OutputFileName = OutputFileName,
            GenerateEditModels = true,
            GenerateMappers = true,
            GenerateRepositories = true,
            GenerateValueObjects = true,
            UseGuidKeyForStringPrimaryKey = true,
            GenerateEfCoreRepositories = true,
            GenerateInMemoryRepositories = true,
            GenerateRemoteServices = true,
            RepositoryDialects = ["sqlserver"],
            SplitFilesByCategory = false,
            ExcludeUnboundedBinaryColumns = true,
        };

    // 図の要素 ID は決定的でなければ再生成時に差分が出るため、固定 GUID を用いる。
    private static readonly Guid GadgetId = new("a1000000-0000-0000-0000-000000000001");
    private static readonly Guid GadgetPkColId = new("a1000000-0000-0000-0000-000000000002");
    private static readonly Guid GadgetNameColId = new("a1000000-0000-0000-0000-000000000003");
    private static readonly Guid GadgetRowVerColId = new("a1000000-0000-0000-0000-000000000004");
    private static readonly Guid GadgetAttachmentColId = new(
        "a1000000-0000-0000-0000-000000000005"
    );

    private static readonly Guid NoteId = new("a2000000-0000-0000-0000-000000000001");
    private static readonly Guid NotePkColId = new("a2000000-0000-0000-0000-000000000002");
    private static readonly Guid NoteGadgetFkColId = new("a2000000-0000-0000-0000-000000000003");
    private static readonly Guid NoteTextColId = new("a2000000-0000-0000-0000-000000000004");
    private static readonly Guid NoteRowVerColId = new("a2000000-0000-0000-0000-000000000005");

    private static readonly Guid RelGadgetNotes = new("a3000000-0000-0000-0000-000000000001");

    private static readonly Guid KitId = new("a4000000-0000-0000-0000-000000000001");
    private static readonly Guid KitPkColId = new("a4000000-0000-0000-0000-000000000002");
    private static readonly Guid KitCodeColId = new("a4000000-0000-0000-0000-000000000003");
    private static readonly Guid KitNameColId = new("a4000000-0000-0000-0000-000000000004");
    private static readonly Guid KitRowVerColId = new("a4000000-0000-0000-0000-000000000005");
    private static readonly Guid KitCodeUniqueId = new("a4000000-0000-0000-0000-000000000006");

    private static readonly Guid PartId = new("a5000000-0000-0000-0000-000000000001");
    private static readonly Guid PartPkColId = new("a5000000-0000-0000-0000-000000000002");
    private static readonly Guid PartKitCodeColId = new("a5000000-0000-0000-0000-000000000003");

    private static readonly Guid RelKitParts = new("a6000000-0000-0000-0000-000000000001");

    private static readonly Guid TagId = new("a7000000-0000-0000-0000-000000000001");
    private static readonly Guid TagPkColId = new("a7000000-0000-0000-0000-000000000002");
    private static readonly Guid TagCodeColId = new("a7000000-0000-0000-0000-000000000003");
    private static readonly Guid TagRowVerColId = new("a7000000-0000-0000-0000-000000000004");
    private static readonly Guid TagCodeUniqueId = new("a7000000-0000-0000-0000-000000000005");

    private static readonly Guid TagLinkId = new("a8000000-0000-0000-0000-000000000001");
    private static readonly Guid TagLinkPkColId = new("a8000000-0000-0000-0000-000000000002");
    private static readonly Guid TagLinkCodeColId = new("a8000000-0000-0000-0000-000000000003");

    private static readonly Guid RelTagLinks = new("a8000000-0000-0000-0000-000000000004");

    private static readonly Guid StampId = new("a9000000-0000-0000-0000-000000000001");
    private static readonly Guid StampPkColId = new("a9000000-0000-0000-0000-000000000002");
    private static readonly Guid StampRowVerColId = new("a9000000-0000-0000-0000-000000000003");

    private static readonly Guid MarkerId = new("aa000000-0000-0000-0000-000000000001");
    private static readonly Guid MarkerPkColId = new("aa000000-0000-0000-0000-000000000002");

    /// <summary>
    /// rowversion × VO の検証用 ER 図を決定的に構築する（要素 ID は固定 GUID・型は SQL Server 表記）
    /// </summary>
    public static ErDiagram Build()
    {
        var gadget = new Entity
        {
            Id = GadgetId,
            TableName = "gadgets",
            Columns =
            {
                new Column
                {
                    Id = GadgetPkColId,
                    Name = "gadget_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = GadgetNameColId,
                    Name = "name",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                // rowversion＝store-generated 列。VO 有効なので生成プロパティは RowVerValue（byte[] ではない）
                new Column
                {
                    Id = GadgetRowVerColId,
                    Name = "row_ver",
                    DataType = "rowversion",
                    IsNullable = false,
                },
                // 除外する無制限バイナリ列＝EF Core のサーバーのリモートで、版の古い ForceOverwrite のやり直しの後も
                // blob を書かないことを確かめる（BinaryColumnRemoteEfCoreSqlServerRuntimeTests）
                new Column
                {
                    Id = GadgetAttachmentColId,
                    Name = "attachment",
                    DataType = "varbinary(max)",
                    IsNullable = true,
                },
            },
        };

        var note = new Entity
        {
            Id = NoteId,
            TableName = "gadget_notes",
            Columns =
            {
                new Column
                {
                    Id = NotePkColId,
                    Name = "note_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = NoteGadgetFkColId,
                    Name = "gadget_id",
                    DataType = "int",
                    IsForeignKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = NoteTextColId,
                    Name = "note",
                    DataType = "nvarchar(100)",
                    IsNullable = false,
                },
                // 子側にも rowversion を置き、グラフ保存のカスケード経路まで版チェック・版の書き戻しを検証できるようにする
                new Column
                {
                    Id = NoteRowVerColId,
                    Name = "row_ver",
                    DataType = "rowversion",
                    IsNullable = false,
                },
            },
        };

        var kit = new Entity
        {
            Id = KitId,
            TableName = "kits",
            Columns =
            {
                new Column
                {
                    Id = KitPkColId,
                    Name = "kit_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                // 一意なコード（kit_parts.kit_code が参照する＝EF Core は HasPrincipalKey で代替キーにする。代替キーは必須なので NOT NULL）
                new Column
                {
                    Id = KitCodeColId,
                    Name = "code",
                    DataType = "nvarchar(20)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = KitNameColId,
                    Name = "name",
                    DataType = "nvarchar(50)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = KitRowVerColId,
                    Name = "row_ver",
                    DataType = "rowversion",
                    IsNullable = false,
                },
            },
            UniqueConstraints =
            {
                new UniqueConstraint
                {
                    Id = KitCodeUniqueId,
                    Name = "UQ_kits_code",
                    ColumnIds = [KitCodeColId],
                },
            },
        };

        var part = new Entity
        {
            Id = PartId,
            TableName = "kit_parts",
            Columns =
            {
                new Column
                {
                    Id = PartPkColId,
                    Name = "part_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = PartKitCodeColId,
                    Name = "kit_code",
                    DataType = "nvarchar(20)",
                    IsForeignKey = true,
                    IsNullable = true,
                },
            },
        };

        // 書ける列が代替キーと版だけ（EF Core は代替キーを書かず、版は DB が作るので、SaveChanges が UPDATE を送らない）
        var tag = new Entity
        {
            Id = TagId,
            TableName = "tags",
            Columns =
            {
                new Column
                {
                    Id = TagPkColId,
                    Name = "tag_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = TagCodeColId,
                    Name = "code",
                    DataType = "nvarchar(20)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = TagRowVerColId,
                    Name = "row_ver",
                    DataType = "rowversion",
                    IsNullable = false,
                },
            },
            UniqueConstraints =
            {
                new UniqueConstraint
                {
                    Id = TagCodeUniqueId,
                    Name = "UQ_tags_code",
                    ColumnIds = [TagCodeColId],
                },
            },
        };

        var tagLink = new Entity
        {
            Id = TagLinkId,
            TableName = "tag_links",
            Columns =
            {
                new Column
                {
                    Id = TagLinkPkColId,
                    Name = "link_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = TagLinkCodeColId,
                    Name = "tag_code",
                    DataType = "nvarchar(20)",
                    IsForeignKey = true,
                    IsNullable = true,
                },
            },
        };

        // キーと版だけ（SaveChanges が UPDATE を送らない）
        var stamp = new Entity
        {
            Id = StampId,
            TableName = "stamps",
            Columns =
            {
                new Column
                {
                    Id = StampPkColId,
                    Name = "stamp_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = StampRowVerColId,
                    Name = "row_ver",
                    DataType = "rowversion",
                    IsNullable = false,
                },
            },
        };

        // キーだけ（SaveChanges が UPDATE を送らない・版も無い）
        var marker = new Entity
        {
            Id = MarkerId,
            TableName = "markers",
            Columns =
            {
                new Column
                {
                    Id = MarkerPkColId,
                    Name = "marker_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };

        var diagram = new ErDiagram
        {
            Entities = { gadget, note, kit, part, tag, tagLink, stamp, marker },
            Relationships =
            {
                // 1対多: gadgets -> gadget_notes（ON DELETE CASCADE）
                new Relationship
                {
                    Id = RelGadgetNotes,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = GadgetId,
                    TargetEntityId = NoteId,
                    ColumnPairs = [new(GadgetPkColId, NoteGadgetFkColId)],
                    ConstraintName = "FK_gadget_notes_gadgets",
                    OnDelete = ForeignKeyReferentialAction.Cascade,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
                // 1対多: kits.code -> kit_parts.kit_code（主キーでない一意制約を参照する・NO ACTION＝参照されているコードの
                // 変更は DB が断る）
                new Relationship
                {
                    Id = RelKitParts,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = KitId,
                    TargetEntityId = PartId,
                    ColumnPairs = [new(KitCodeColId, PartKitCodeColId)],
                    ConstraintName = "FK_kit_parts_kits_code",
                    OnDelete = ForeignKeyReferentialAction.NoAction,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
                // 1対多: tags.code -> tag_links.tag_code（tags.code を EF Core の代替キーにする）
                new Relationship
                {
                    Id = RelTagLinks,
                    Type = RelationshipType.OneToMany,
                    SourceEntityId = TagId,
                    TargetEntityId = TagLinkId,
                    ColumnPairs = [new(TagCodeColId, TagLinkCodeColId)],
                    ConstraintName = "FK_tag_links_tags_code",
                    OnDelete = ForeignKeyReferentialAction.NoAction,
                    OnUpdate = ForeignKeyReferentialAction.NoAction,
                },
            },
        };

        AddKeyShapeTables(diagram);
        AddOffsetAlternateKeyTables(diagram);
        AddExcludedBlobAlternateKeyTables(diagram);
        AddHookRereadKeyTables(diagram);
        AddIdNamedColumnTables(diagram);
        AddSelfReferenceVersionTables(diagram);

        return diagram;
    }

    private static readonly Guid ManualId = new("ad000000-0000-0000-0000-000000000001");
    private static readonly Guid ManualPkColId = new("ad000000-0000-0000-0000-000000000002");
    private static readonly Guid ManualCodeColId = new("ad000000-0000-0000-0000-000000000003");
    private static readonly Guid ManualBodyColId = new("ad000000-0000-0000-0000-000000000004");
    private static readonly Guid ManualCodeUniqueId = new("ad000000-0000-0000-0000-000000000005");
    private static readonly Guid ManualPageId = new("ad000000-0000-0000-0000-000000000011");
    private static readonly Guid ManualPagePkColId = new("ad000000-0000-0000-0000-000000000012");
    private static readonly Guid ManualPageCodeColId = new("ad000000-0000-0000-0000-000000000013");
    private static readonly Guid RelManualPages = new("ad000000-0000-0000-0000-000000000101");

    /// <summary>
    /// 代替キーと除外する無制限バイナリ列だけを書ける列に持つ親と、その代替キーを参照する子の 2 表を足す
    /// （<c>BackendParitySqlServerRuntimeTests</c> のケース <c>own-write-alternate-key-and-excluded-blob-*</c>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>manuals</c>: <c>manual_id</c>（int・PK）／<c>code</c>（nvarchar(20)・NOT NULL・一意制約＝<c>manual_pages.manual_code</c> が参照する
    /// 代替キー）／<c>body</c>（varbinary(max)・NULL 許容・除外する無制限バイナリ列）。版の列は持たない。<c>manual_pages</c>: <c>page_id</c>
    /// （int・PK）／<c>manual_code</c>（nvarchar(20)・NULL 許容・<c>manuals.code</c> への FK・NO ACTION）。
    /// </para>
    /// <para>
    /// リモートの EF Core のサーバーは除外列を書かない（<c>KeepStoredUnboundedBinaries</c>）ので、更新する <c>manuals</c> の行は保存の前に
    /// Unchanged へ落ちる。それでも保存のやり直しの試行が代替キーを書くことを確かめる。ローカルの EF Core は除外列も書くので、この
    /// 表は SaveChanges が書く列を持つ表になる。
    /// </para>
    /// </remarks>
    private static void AddExcludedBlobAlternateKeyTables(ErDiagram diagram)
    {
        var manual = new Entity
        {
            Id = ManualId,
            TableName = "manuals",
            Columns =
            {
                new Column
                {
                    Id = ManualPkColId,
                    Name = "manual_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = ManualCodeColId,
                    Name = "code",
                    DataType = "nvarchar(20)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = ManualBodyColId,
                    Name = "body",
                    DataType = "varbinary(max)",
                    IsNullable = true,
                },
            },
            UniqueConstraints =
            {
                new UniqueConstraint
                {
                    Id = ManualCodeUniqueId,
                    Name = "UQ_manuals_code",
                    ColumnIds = [ManualCodeColId],
                },
            },
        };

        var page = new Entity
        {
            Id = ManualPageId,
            TableName = "manual_pages",
            Columns =
            {
                new Column
                {
                    Id = ManualPagePkColId,
                    Name = "page_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = ManualPageCodeColId,
                    Name = "manual_code",
                    DataType = "nvarchar(20)",
                    IsForeignKey = true,
                    IsNullable = true,
                },
            },
        };

        diagram.Entities.Add(manual);
        diagram.Entities.Add(page);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelManualPages,
                Type = RelationshipType.OneToMany,
                SourceEntityId = ManualId,
                TargetEntityId = ManualPageId,
                ColumnPairs = [new(ManualCodeColId, ManualPageCodeColId)],
                ConstraintName = "FK_manual_pages_manuals_code",
                OnDelete = ForeignKeyReferentialAction.NoAction,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }

    private static readonly Guid FolioId = new("af000000-0000-0000-0000-000000000001");
    private static readonly Guid FolioPkColId = new("af000000-0000-0000-0000-000000000002");
    private static readonly Guid FolioTitleColId = new("af000000-0000-0000-0000-000000000003");
    private static readonly Guid FolioRowVerColId = new("af000000-0000-0000-0000-000000000004");
    private static readonly Guid FolioScanColId = new("af000000-0000-0000-0000-000000000005");
    private static readonly Guid SealId = new("af000000-0000-0000-0000-000000000011");
    private static readonly Guid SealPkColId = new("af000000-0000-0000-0000-000000000012");
    private static readonly Guid SealTitleColId = new("af000000-0000-0000-0000-000000000013");
    private static readonly Guid SealRowVerColId = new("af000000-0000-0000-0000-000000000014");
    private static readonly Guid SealImageColId = new("af000000-0000-0000-0000-000000000015");

    /// <summary>
    /// 文字列と <c>binary(4)</c> の主キーに、行バージョンと除外する無制限バイナリ列を持つ 2 表を足す
    /// （<c>SaveHookAdoSqlServerBinaryWriteRuntimeTests</c> のキーの型の水準）
    /// </summary>
    /// <remarks>
    /// <c>folios</c>: <c>folio_code</c>（nvarchar(36)・PK＝GuidKey の値オブジェクト）／<c>folio_title</c>（nvarchar(30)・NOT NULL）／
    /// <c>row_ver</c>（rowversion・NOT NULL）／<c>folio_scan</c>（varbinary(max)・NULL 許容・除外する無制限バイナリ列）。<c>seals</c>:
    /// <c>seal_hash</c>（binary(4)・PK）／<c>seal_title</c>（nvarchar(30)・NOT NULL）／<c>row_ver</c>（rowversion・NOT NULL）／
    /// <c>seal_image</c>（varbinary(max)・NULL 許容・除外する無制限バイナリ列）。外部キーは持たない。
    /// </remarks>
    private static void AddHookRereadKeyTables(ErDiagram diagram)
    {
        diagram.Entities.Add(
            KeyShapeTable(
                FolioId,
                "folios",
                KeyShapeKey(FolioPkColId, "folio_code", "nvarchar(36)"),
                KeyShapeText(FolioTitleColId, "folio_title"),
                RowVersionColumn(FolioRowVerColId),
                ExcludedBlobColumn(FolioScanColId, "folio_scan")
            )
        );
        diagram.Entities.Add(
            KeyShapeTable(
                SealId,
                "seals",
                KeyShapeKey(SealPkColId, "seal_hash", "binary(4)"),
                KeyShapeText(SealTitleColId, "seal_title"),
                RowVersionColumn(SealRowVerColId),
                ExcludedBlobColumn(SealImageColId, "seal_image")
            )
        );
    }

    private static readonly Guid ThingId = new("ae000000-0000-0000-0000-000000000001");
    private static readonly Guid ThingPkColId = new("ae000000-0000-0000-0000-000000000002");
    private static readonly Guid ThingTextColId = new("ae000000-0000-0000-0000-000000000003");
    private static readonly Guid ThingIdColId = new("ae000000-0000-0000-0000-000000000004");
    private static readonly Guid ThingOriginalRowVersionColId = new(
        "ae000000-0000-0000-0000-000000000005"
    );
    private static readonly Guid ThingRowVerColId = new("ae000000-0000-0000-0000-000000000006");
    private static readonly Guid ThingPartId = new("ae000000-0000-0000-0000-000000000011");
    private static readonly Guid ThingPartPkColId = new("ae000000-0000-0000-0000-000000000012");
    private static readonly Guid ThingPartFkColId = new("ae000000-0000-0000-0000-000000000013");
    private static readonly Guid ThingPartTextColId = new("ae000000-0000-0000-0000-000000000014");
    private static readonly Guid ThingPartIdColId = new("ae000000-0000-0000-0000-000000000015");
    private static readonly Guid RelThingParts = new("ae000000-0000-0000-0000-000000000101");

    /// <summary>
    /// キーでない列の名前が UPDATE のキーと版のパラメータの名前に重なりうる親子の 2 表を足す
    /// （<c>BackendParitySqlServerRuntimeTests</c> のキーと表名の形 <c>IdNamedColumns</c>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>things</c>: <c>thing_id</c>（int・PK）／<c>thing_text</c>（nvarchar(30)・NOT NULL）／<c>id</c>（int・NOT NULL＝プロパティ <c>Id</c>）／
    /// <c>original_row_version</c>（int・NOT NULL＝プロパティ <c>OriginalRowVersion</c>）／<c>row_ver</c>（rowversion・NOT NULL＝版つきの更新・強制の更新）。
    /// <c>thing_parts</c>: <c>thing_part_id</c>（int・PK）／<c>thing_id</c>（int・<c>things</c> への FK・ON DELETE CASCADE）／
    /// <c>thing_part_text</c>（nvarchar(30)・NOT NULL）／<c>id</c>（int・NOT NULL＝版の無い表の更新）。
    /// </para>
    /// <para>
    /// 列 <c>id</c> は 2 表で同じ定義なので、値オブジェクトは 1 つ（<c>IdValue</c>）にまとまる（<c>row_ver</c> と同じ）。
    /// </para>
    /// </remarks>
    private static void AddIdNamedColumnTables(ErDiagram diagram)
    {
        AddKeyShapePair(
            diagram,
            KeyShapeTable(
                ThingId,
                "things",
                KeyShapeKey(ThingPkColId, "thing_id", "int"),
                KeyShapeText(ThingTextColId, "thing_text"),
                IntColumn(ThingIdColId, "id"),
                IntColumn(ThingOriginalRowVersionColId, "original_row_version"),
                RowVersionColumn(ThingRowVerColId)
            ),
            KeyShapeTable(
                ThingPartId,
                "thing_parts",
                KeyShapeKey(ThingPartPkColId, "thing_part_id", "int"),
                KeyShapeReference(ThingPartFkColId, "thing_id", "int"),
                KeyShapeText(ThingPartTextColId, "thing_part_text"),
                IntColumn(ThingPartIdColId, "id")
            ),
            RelThingParts,
            ThingPkColId,
            ThingPartFkColId,
            "FK_thing_parts_things"
        );
    }

    private static Column RowVersionColumn(Guid id) =>
        new()
        {
            Id = id,
            Name = "row_ver",
            DataType = "rowversion",
            IsNullable = false,
        };

    private static Column ExcludedBlobColumn(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "varbinary(max)",
            IsNullable = true,
        };

    private static Column IntColumn(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "int",
            IsNullable = false,
        };

    private static readonly Guid SlotId = new("ac000000-0000-0000-0000-000000000001");
    private static readonly Guid SlotPkColId = new("ac000000-0000-0000-0000-000000000002");
    private static readonly Guid SlotStartsAtColId = new("ac000000-0000-0000-0000-000000000003");
    private static readonly Guid SlotLabelColId = new("ac000000-0000-0000-0000-000000000004");
    private static readonly Guid SlotStartsAtUniqueId = new("ac000000-0000-0000-0000-000000000005");
    private static readonly Guid SlotBookingId = new("ac000000-0000-0000-0000-000000000011");
    private static readonly Guid SlotBookingPkColId = new("ac000000-0000-0000-0000-000000000012");
    private static readonly Guid SlotBookingFkColId = new("ac000000-0000-0000-0000-000000000013");
    private static readonly Guid RelSlotBookings = new("ac000000-0000-0000-0000-000000000101");

    /// <summary>
    /// 日時のオフセットを持つ代替キーの 2 表を足す（<c>BackendParitySqlServerRuntimeTests</c> のケース <c>alternate-key-offset-only-*</c>。
    /// 3 回目の効果測定の HB6＝オフセットだけを変えた代替キーを EF Core 版が書かずに成功を返していた）
    /// </summary>
    /// <remarks>
    /// <c>slots</c>: <c>slot_id</c>（int・PK）／<c>starts_at</c>（datetimeoffset(7)・NOT NULL・一意制約＝<c>slot_bookings.slot_starts_at</c> が参照する
    /// 代替キー）／<c>slot_label</c>（nvarchar(50)・NULL 許容）。<c>slot_bookings</c>: <c>booking_id</c>（int・PK）／<c>slot_starts_at</c>
    /// （datetimeoffset(7)・NULL 許容・<c>slots.starts_at</c> への FK・NO ACTION）。<c>DateTimeOffset</c> の等値は瞬間だけを比べるので、
    /// オフセットだけが違う値は等しいとみなされる。
    /// </remarks>
    private static void AddOffsetAlternateKeyTables(ErDiagram diagram)
    {
        var slot = new Entity
        {
            Id = SlotId,
            TableName = "slots",
            Columns =
            {
                new Column
                {
                    Id = SlotPkColId,
                    Name = "slot_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = SlotStartsAtColId,
                    Name = "starts_at",
                    DataType = "datetimeoffset(7)",
                    IsNullable = false,
                },
                new Column
                {
                    Id = SlotLabelColId,
                    Name = "slot_label",
                    DataType = "nvarchar(50)",
                    IsNullable = true,
                },
            },
            UniqueConstraints =
            {
                new UniqueConstraint
                {
                    Id = SlotStartsAtUniqueId,
                    Name = "UQ_slots_starts_at",
                    ColumnIds = [SlotStartsAtColId],
                },
            },
        };

        var booking = new Entity
        {
            Id = SlotBookingId,
            TableName = "slot_bookings",
            Columns =
            {
                new Column
                {
                    Id = SlotBookingPkColId,
                    Name = "booking_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Id = SlotBookingFkColId,
                    Name = "slot_starts_at",
                    DataType = "datetimeoffset(7)",
                    IsForeignKey = true,
                    IsNullable = true,
                },
            },
        };

        diagram.Entities.Add(slot);
        diagram.Entities.Add(booking);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = RelSlotBookings,
                Type = RelationshipType.OneToMany,
                SourceEntityId = SlotId,
                TargetEntityId = SlotBookingId,
                ColumnPairs = [new(SlotStartsAtColId, SlotBookingFkColId)],
                ConstraintName = "FK_slot_bookings_slots_starts_at",
                OnDelete = ForeignKeyReferentialAction.NoAction,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }

    /// <summary>キーと表名の形の表の名前（SQL Server の系統の 2 者比較のケース <c>key-shape-*</c> が使う）</summary>
    public static IReadOnlyList<string> KeyShapeTableNames { get; } =
    [
        "vouchers",
        "voucher_uses",
        "badges",
        "badge_marks",
        "dbo.zones",
        "dbo.zone_notes",
        "things",
        "thing_parts",
    ];

    private static readonly Guid VoucherId = new("ab100000-0000-0000-0000-000000000001");
    private static readonly Guid VoucherPkColId = new("ab100000-0000-0000-0000-000000000002");
    private static readonly Guid VoucherLabelColId = new("ab100000-0000-0000-0000-000000000003");
    private static readonly Guid VoucherUseId = new("ab100000-0000-0000-0000-000000000011");
    private static readonly Guid VoucherUsePkColId = new("ab100000-0000-0000-0000-000000000012");
    private static readonly Guid VoucherUseFkColId = new("ab100000-0000-0000-0000-000000000013");
    private static readonly Guid VoucherUseTextColId = new("ab100000-0000-0000-0000-000000000014");
    private static readonly Guid RelVoucherUses = new("ab100000-0000-0000-0000-000000000101");

    private static readonly Guid BadgeId = new("ab200000-0000-0000-0000-000000000001");
    private static readonly Guid BadgePkColId = new("ab200000-0000-0000-0000-000000000002");
    private static readonly Guid BadgeTitleColId = new("ab200000-0000-0000-0000-000000000003");
    private static readonly Guid BadgeMarkId = new("ab200000-0000-0000-0000-000000000011");
    private static readonly Guid BadgeMarkPkColId = new("ab200000-0000-0000-0000-000000000012");
    private static readonly Guid BadgeMarkFkColId = new("ab200000-0000-0000-0000-000000000013");
    private static readonly Guid BadgeMarkTextColId = new("ab200000-0000-0000-0000-000000000014");
    private static readonly Guid RelBadgeMarks = new("ab200000-0000-0000-0000-000000000101");

    private static readonly Guid ZoneId = new("ab300000-0000-0000-0000-000000000001");
    private static readonly Guid ZonePkColId = new("ab300000-0000-0000-0000-000000000002");
    private static readonly Guid ZoneNameColId = new("ab300000-0000-0000-0000-000000000003");
    private static readonly Guid ZoneNoteId = new("ab300000-0000-0000-0000-000000000011");
    private static readonly Guid ZoneNotePkColId = new("ab300000-0000-0000-0000-000000000012");
    private static readonly Guid ZoneNoteFkColId = new("ab300000-0000-0000-0000-000000000013");
    private static readonly Guid ZoneNoteBodyColId = new("ab300000-0000-0000-0000-000000000014");
    private static readonly Guid RelZoneNotes = new("ab300000-0000-0000-0000-000000000101");

    /// <summary>
    /// キーと表名の形の親子 3 組を図へ足す：GuidKey の主キー（<c>vouchers</c>）・<c>binary(4)</c> の主キー（<c>badges</c>）・
    /// ドットを含む表名（<c>dbo.zones</c>＝SQL Server にいつもある既定のスキーマ <c>dbo</c>。スキーマを作らずに
    /// <c>[dbo].[zones]</c> の引用を通す）。外部キーは ON DELETE CASCADE。列名はほかの表と重ねない
    /// </summary>
    private static void AddKeyShapeTables(ErDiagram diagram)
    {
        AddKeyShapePair(
            diagram,
            KeyShapeTable(
                VoucherId,
                "vouchers",
                KeyShapeKey(VoucherPkColId, "voucher_id", "nvarchar(36)"),
                KeyShapeText(VoucherLabelColId, "voucher_label")
            ),
            KeyShapeTable(
                VoucherUseId,
                "voucher_uses",
                KeyShapeKey(VoucherUsePkColId, "voucher_use_id", "int"),
                KeyShapeReference(VoucherUseFkColId, "voucher_id", "nvarchar(36)"),
                KeyShapeText(VoucherUseTextColId, "voucher_use_text")
            ),
            RelVoucherUses,
            VoucherPkColId,
            VoucherUseFkColId,
            "FK_voucher_uses_vouchers"
        );

        AddKeyShapePair(
            diagram,
            KeyShapeTable(
                BadgeId,
                "badges",
                KeyShapeKey(BadgePkColId, "badge_hash", "binary(4)"),
                KeyShapeText(BadgeTitleColId, "badge_title")
            ),
            KeyShapeTable(
                BadgeMarkId,
                "badge_marks",
                KeyShapeKey(BadgeMarkPkColId, "badge_mark_id", "int"),
                KeyShapeReference(BadgeMarkFkColId, "badge_hash", "binary(4)"),
                KeyShapeText(BadgeMarkTextColId, "badge_mark_text")
            ),
            RelBadgeMarks,
            BadgePkColId,
            BadgeMarkFkColId,
            "FK_badge_marks_badges"
        );

        AddKeyShapePair(
            diagram,
            KeyShapeTable(
                ZoneId,
                "dbo.zones",
                KeyShapeKey(ZonePkColId, "zone_id", "int"),
                KeyShapeText(ZoneNameColId, "zone_name")
            ),
            KeyShapeTable(
                ZoneNoteId,
                "dbo.zone_notes",
                KeyShapeKey(ZoneNotePkColId, "zone_note_id", "int"),
                KeyShapeReference(ZoneNoteFkColId, "zone_id", "int"),
                KeyShapeText(ZoneNoteBodyColId, "zone_note_body")
            ),
            RelZoneNotes,
            ZonePkColId,
            ZoneNoteFkColId,
            "FK_zone_notes_zones"
        );
    }

    /// <summary>親と子と、子から親への 1 対多（ON DELETE CASCADE）を足す</summary>
    private static void AddKeyShapePair(
        ErDiagram diagram,
        Entity parent,
        Entity child,
        Guid relationshipId,
        Guid parentColumn,
        Guid childColumn,
        string constraintName
    )
    {
        diagram.Entities.Add(parent);
        diagram.Entities.Add(child);
        diagram.Relationships.Add(
            new Relationship
            {
                Id = relationshipId,
                Type = RelationshipType.OneToMany,
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                ColumnPairs = [new(parentColumn, childColumn)],
                ConstraintName = constraintName,
                OnDelete = ForeignKeyReferentialAction.Cascade,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            }
        );
    }

    private static Entity KeyShapeTable(Guid id, string name, params Column[] columns)
    {
        var entity = new Entity { Id = id, TableName = name };

        foreach (var column in columns)
        {
            entity.Columns.Add(column);
        }

        return entity;
    }

    private static Column KeyShapeKey(Guid id, string name, string type) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = type,
            IsPrimaryKey = true,
            IsNullable = false,
        };

    private static Column KeyShapeReference(Guid id, string name, string type) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = type,
            IsForeignKey = true,
            IsNullable = false,
        };

    private static Column KeyShapeText(Guid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            DataType = "nvarchar(30)",
            IsNullable = false,
        };

    private static readonly Guid FolderId = new("d1000000-0000-0000-0000-000000000001");
    private static readonly Guid FolderPkColId = new("d1000000-0000-0000-0000-000000000002");
    private static readonly Guid FolderNameColId = new("d1000000-0000-0000-0000-000000000003");
    private static readonly Guid FolderParentColId = new("d1000000-0000-0000-0000-000000000004");
    private static readonly Guid FolderRowVerColId = new("d1000000-0000-0000-0000-000000000005");
    private static readonly Guid RelFolderParent = new("d1000000-0000-0000-0000-000000000101");
    private static readonly Guid RackId = new("d2000000-0000-0000-0000-000000000001");
    private static readonly Guid RackPkColId = new("d2000000-0000-0000-0000-000000000002");
    private static readonly Guid RackNameColId = new("d2000000-0000-0000-0000-000000000003");
    private static readonly Guid RackParentColId = new("d2000000-0000-0000-0000-000000000004");
    private static readonly Guid RackRowVerColId = new("d2000000-0000-0000-0000-000000000005");
    private static readonly Guid RackCodeColId = new("d2000000-0000-0000-0000-000000000006");
    private static readonly Guid RackTwinColId = new("d2000000-0000-0000-0000-000000000007");
    private static readonly Guid RackCodeUniqueId = new("d2000000-0000-0000-0000-000000000008");
    private static readonly Guid RelRackParent = new("d2000000-0000-0000-0000-000000000101");
    private static readonly Guid RelRackTwin = new("d2000000-0000-0000-0000-000000000102");

    /// <summary>
    /// 自分の表への外部キーと行バージョンを持つ 2 表を足す（<c>BackendParitySqlServerRuntimeTests</c> のケース
    /// <c>self-reference-version-*</c>）
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>folders</c>: <c>folder_id</c>（int・PK）／<c>name</c>（nvarchar(50)・NOT NULL）／<c>parent_id</c>（int・NULL 許容・
    /// <c>folders.folder_id</c> への FK）／<c>row_ver</c>（rowversion・NOT NULL）。更新は SaveChanges だけが書く。
    /// </para>
    /// <para>
    /// <c>racks</c>: 同じ 4 列（<c>rack_id</c>・<c>name</c>・<c>parent_id</c>・<c>row_ver</c>）と、<c>code</c>（nvarchar(20)・NOT NULL・
    /// 一意制約）／<c>twin_code</c>（nvarchar(20)・NULL 許容・<c>racks.code</c> への FK）。<c>code</c> が代替キーになるので、EF Core 版の
    /// 更新は代替キーを自分で書く経路を通る。
    /// </para>
    /// </remarks>
    private static void AddSelfReferenceVersionTables(ErDiagram diagram)
    {
        diagram.Entities.Add(
            KeyShapeTable(
                FolderId,
                "folders",
                KeyShapeKey(FolderPkColId, "folder_id", "int"),
                NameColumn(FolderNameColId),
                SelfForeignKey(FolderParentColId, "parent_id", "int"),
                RowVersion(FolderRowVerColId)
            )
        );

        var rack = KeyShapeTable(
            RackId,
            "racks",
            KeyShapeKey(RackPkColId, "rack_id", "int"),
            new Column
            {
                Id = RackCodeColId,
                Name = "code",
                DataType = "nvarchar(20)",
                IsNullable = false,
            },
            NameColumn(RackNameColId),
            SelfForeignKey(RackParentColId, "parent_id", "int"),
            SelfForeignKey(RackTwinColId, "twin_code", "nvarchar(20)"),
            RowVersion(RackRowVerColId)
        );
        rack.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Id = RackCodeUniqueId,
                Name = "UQ_racks_code",
                ColumnIds = [RackCodeColId],
            }
        );
        diagram.Entities.Add(rack);

        diagram.Relationships.Add(
            SelfRelationship(
                RelFolderParent,
                FolderId,
                new(FolderPkColId, FolderParentColId),
                "FK_folders_parent"
            )
        );
        diagram.Relationships.Add(
            SelfRelationship(
                RelRackParent,
                RackId,
                new(RackPkColId, RackParentColId),
                "FK_racks_parent"
            )
        );
        diagram.Relationships.Add(
            SelfRelationship(
                RelRackTwin,
                RackId,
                new(RackCodeColId, RackTwinColId),
                "FK_racks_twin"
            )
        );

        static Column NameColumn(Guid id) =>
            new()
            {
                Id = id,
                Name = "name",
                DataType = "nvarchar(50)",
                IsNullable = false,
            };

        static Column SelfForeignKey(Guid id, string name, string type) =>
            new()
            {
                Id = id,
                Name = name,
                DataType = type,
                IsForeignKey = true,
                IsNullable = true,
            };

        static Column RowVersion(Guid id) =>
            new()
            {
                Id = id,
                Name = "row_ver",
                DataType = "rowversion",
                IsNullable = false,
            };

        static Relationship SelfRelationship(
            Guid id,
            Guid table,
            RelationshipColumnPair pair,
            string name
        ) =>
            new()
            {
                Id = id,
                Type = RelationshipType.OneToMany,
                SourceEntityId = table,
                TargetEntityId = table,
                ColumnPairs = [pair],
                ConstraintName = name,
                OnDelete = ForeignKeyReferentialAction.NoAction,
                OnUpdate = ForeignKeyReferentialAction.NoAction,
            };
    }
}
