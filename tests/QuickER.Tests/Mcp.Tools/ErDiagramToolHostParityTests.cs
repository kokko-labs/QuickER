using System.IO;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.Documents;
using QuickER.Mcp.Tools;
using QuickER.Model;
using QuickER.Services;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;

namespace QuickER.Tests.Mcp.Tools;

/// <summary>
/// 同一のツール呼び出し列を (a) GUI 側 <see cref="ErDiagramDynamicTools"/>＋<see cref="MainViewModel"/> と
/// (b) <see cref="DocumentErDiagramToolHost"/>＋一時ファイル の両経路へ流し、結果の意味モデル
/// （エンティティ名・列の名前/型/PK/NULL/FK 印/説明・主キーの実効順/保存された順序リスト・一意制約の名前/構成列・
/// リレーションの端点/種別）と各呼び出しの成否が
/// 一致することを検証するパリティテスト。Guid は両経路で新規生成されるため突合には使わず、名前で対応付ける
/// </summary>
public sealed class ErDiagramToolHostParityTests
{
    /// <summary>比較用の列スナップショット（PK/NULL/FK 印/説明を含む）</summary>
    /// <remarks>
    /// FK 印も比べる＝リレーションを外したときに子列の印を落とす規則（GUI の <c>ApplyRelationshipColumnRules</c>）が
    /// 両ホストで食い違うと検知できるようにするため。
    /// </remarks>
    private sealed record ColumnSnap(
        string Name,
        string DataType,
        bool IsPrimaryKey,
        bool IsNullable,
        bool IsForeignKey,
        string Description
    );

    /// <summary>比較用の一意制約スナップショット（名前と構成列名を宣言順で保持する）</summary>
    private sealed record UniqueSnap(string Name, List<string> Columns);

    /// <summary>
    /// 比較用のエンティティスナップショット。主キーは実効順の列名と、保存された順序リストの列名写像の両方で持つ
    /// （実効順だけでは順序がリストで明示されているか列順フォールバックかが見えないため）
    /// </summary>
    private sealed record EntitySnap(
        string TableName,
        string Description,
        bool ExcludeFromSync,
        List<ColumnSnap> Columns,
        List<UniqueSnap> UniqueConstraints,
        List<string> PrimaryKeyOrder,
        List<string> StoredPrimaryKeyColumnIds
    );

    /// <summary>解決できない列 Guid（削除済み列の残り）を表すプレースホルダ</summary>
    private const string UnresolvedColumn = "?";

    /// <summary>比較用のリレーションスナップショット（端点は名前・種別は文字列・列ペアは「親列→子列」の宣言順）</summary>
    private sealed record RelSnap(
        string Source,
        string Target,
        string Type,
        string ConstraintName,
        List<string> ColumnPairs,
        string OnDelete,
        string OnUpdate,
        bool IsLogical,
        bool ExcludeFromGraphSave
    );

    [Fact(
        DisplayName = "GUI 実行ホストとファイル実行ホストは同一シナリオで同じ意味モデル・成否になる"
    )]
    public void GuiAndDocumentHosts_ProduceEquivalentModel()
    {
        // ER 図操作 13 ツールを通る代表シナリオ（末尾に失敗系も含め成否パリティも確認する）
        var scenario = new (string Tool, object Args)[]
        {
            ("add_entity", new { table_name = "Customer" }),
            (
                "add_column",
                new
                {
                    table_name = "Customer",
                    column_name = "CustomerId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Customer",
                    column_name = "Name",
                    data_type = "nvarchar(50)",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = "Order" }),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "OrderId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "CustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = "OrderLine" }),
            (
                "add_column",
                new
                {
                    table_name = "OrderLine",
                    column_name = "OrderLineId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "OrderLine",
                    column_name = "OrderId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            // リレーション 2 種（列は省略し名前規則で解決させる。異なる種別で作成）
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    relationship_type = "OneToMany",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Order",
                    target_table = "OrderLine",
                    relationship_type = "OneToOne",
                }
            ),
            // 複合主キーの自動ペア化（列は省略。主キーの 1 列目が親テーブル名由来の名前 ProjectId を
            // 先に引くと取り違える構成＝各列が同名の子列へ付くことを両ホストで揃える）
            ("add_entity", new { table_name = "Project" }),
            (
                "add_column",
                new
                {
                    table_name = "Project",
                    column_name = "TenantId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Project",
                    column_name = "ProjectId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = "ProjectTask" }),
            (
                "add_column",
                new
                {
                    table_name = "ProjectTask",
                    column_name = "TaskId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "ProjectTask",
                    column_name = "TenantId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "ProjectTask",
                    column_name = "ProjectId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Project",
                    target_table = "ProjectTask",
                    relationship_type = "OneToMany",
                }
            ),
            // プロパティ変更
            (
                "set_column_property",
                new
                {
                    table_name = "Order",
                    column_name = "CustomerId",
                    description = "Owning customer",
                }
            ),
            (
                "set_entity_property",
                new
                {
                    table_name = "OrderLine",
                    description = "Line items of an order",
                    memo = "note",
                    exclude_from_sync = true,
                }
            ),
            // 一意制約（追加・列集合一致での upsert・列集合での削除・失敗系）
            ("set_unique_constraint", new { table_name = "Customer", columns = new[] { "Name" } }),
            (
                "set_unique_constraint",
                new
                {
                    table_name = "Order",
                    columns = new[] { "OrderId", "CustomerId" },
                    name = "UQ_Order_Pair",
                }
            ),
            // 同じ列集合を順序違い・大小違いで再定義（upsert＝件数は増えず列順と名前が更新される）。
            // 名前は付け直して残す＝後ろの add_relationship が一意制約名との衝突で拒否される形を保つ
            (
                "set_unique_constraint",
                new
                {
                    table_name = "Order",
                    columns = new[] { "customerid", "orderid" },
                    name = "UQ_Order_Pair",
                }
            ),
            (
                "set_unique_constraint",
                new { table_name = "OrderLine", columns = new[] { "OrderId" } }
            ),
            // 失敗系（存在しない列・列集合が一致しない削除）
            (
                "set_unique_constraint",
                new { table_name = "Customer", columns = new[] { "NoSuchColumn" } }
            ),
            (
                "remove_unique_constraint",
                new { table_name = "Customer", columns = new[] { "CustomerId" } }
            ),
            // 列削除（Order→OrderLine の FK 列 OrderId を消し、参照クリアも通す）
            // OrderLine.OrderId の一意制約は制約ごと消える（両ホスト共通のカスケード）
            ("remove_column", new { table_name = "OrderLine", column_name = "OrderId" }),
            // エンティティ削除（接続リレーションも巻き添え削除）
            ("remove_entity", new { table_name = "OrderLine" }),
            // 失敗系（存在しないテーブル・存在しない列）— 成否パリティを確認する
            ("remove_entity", new { table_name = "Ghost" }),
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "NoSuchColumn" },
                    relationship_type = "OneToMany",
                }
            ),
            // 役割の違う外部キー（同じテーブルの組に 2 本目・3 本目）— 衝突しない既定名・明示の名前・
            // 衝突する名前の拒否（外部キー・一意制約）・名前での削除を通す
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "ShipToCustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "BillToCustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "ReturnToCustomerId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "ShipToCustomerId" },
                    relationship_type = "OneToMany",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "BillToCustomerId" },
                    relationship_type = "OneToMany",
                    constraint_name = "FK_BillTo",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "ReturnToCustomerId" },
                    relationship_type = "OneToMany",
                    constraint_name = "fk_billto",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "ReturnToCustomerId" },
                    relationship_type = "OneToMany",
                    constraint_name = "UQ_Order_Pair",
                }
            ),
            // 同じ親子・同じ列ペアの外部キーの重複（名前は別に付くが拒否される）
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "CustomerId" },
                    target_table = "Order",
                    target_columns = new[] { "ShipToCustomerId" },
                    relationship_type = "OneToMany",
                }
            ),
            // 未知の relationship_type（黙って一対多にしない）。まだ張っていない列ペアで、種別だけが拒否の理由になる形にする
            (
                "add_relationship",
                new
                {
                    source_table = "Customer",
                    source_columns = new[] { "Name" },
                    target_table = "Order",
                    target_columns = new[] { "ReturnToCustomerId" },
                    relationship_type = "one_to_many",
                }
            ),
            // 大文字小文字だけ違うテーブル名・列名、空のデータ型、他のテーブルと同じ名前への改名
            ("add_entity", new { table_name = "customer" }),
            ("add_entity", new { table_name = "  " }),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "returntocustomerid",
                    data_type = "int",
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Order",
                    column_name = "Note",
                    data_type = " ",
                }
            ),
            (
                "set_column_property",
                new
                {
                    table_name = "Order",
                    column_name = "ReturnToCustomerId",
                    description = "must not be applied",
                    data_type = "",
                }
            ),
            (
                "set_entity_property",
                new
                {
                    table_name = "Order",
                    new_table_name = "CUSTOMER",
                    memo = "must not be applied",
                }
            ),
            ("remove_relationship", new { source_table = "Customer", target_table = "Order" }),
            (
                "remove_relationship",
                new
                {
                    source_table = "Customer",
                    target_table = "Order",
                    constraint_name = "FK_BillTo",
                }
            ),
            // 複合外部キー（親 PK 2 列）— 明示指定・自動ペア化・失敗系を通す
            ("add_entity", new { table_name = "TenantRegion" }),
            (
                "add_column",
                new
                {
                    table_name = "TenantRegion",
                    column_name = "TenantId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "TenantRegion",
                    column_name = "RegionCode",
                    data_type = "nvarchar(10)",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = "TenantUser" }),
            (
                "add_column",
                new
                {
                    table_name = "TenantUser",
                    column_name = "TenantUserId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "TenantUser",
                    column_name = "TenantId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "TenantUser",
                    column_name = "RegionCode",
                    data_type = "nvarchar(10)",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            // 列省略＝親 PK 全列の自動ペア化（両ホストで同じ 2 組になる）
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    target_table = "TenantUser",
                    relationship_type = "OneToMany",
                }
            ),
            ("add_entity", new { table_name = "TenantAudit" }),
            (
                "add_column",
                new
                {
                    table_name = "TenantAudit",
                    column_name = "TenantAuditId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "TenantAudit",
                    column_name = "TenantRef",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "TenantAudit",
                    column_name = "RegionRef",
                    data_type = "nvarchar(10)",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            // 明示指定の複合外部キー（宣言順どおりの 2 組）
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    source_columns = new[] { "TenantId", "RegionCode" },
                    target_table = "TenantAudit",
                    target_columns = new[] { "TenantRef", "RegionRef" },
                    relationship_type = "OneToMany",
                }
            ),
            // 多対多は列を明示しても列ペアを持たない（両ホストで同じ扱い）
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    source_columns = new[] { "TenantId" },
                    target_table = "TenantUser",
                    target_columns = new[] { "TenantId" },
                    relationship_type = "ManyToMany",
                }
            ),
            // 失敗系（配列の長さ不一致・片側のみ指定・複数一致の削除）
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    source_columns = new[] { "TenantId", "RegionCode" },
                    target_table = "TenantAudit",
                    target_columns = new[] { "TenantRef" },
                    relationship_type = "OneToMany",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    source_columns = new[] { "TenantId" },
                    target_table = "TenantAudit",
                    relationship_type = "OneToMany",
                }
            ),
            (
                "remove_relationship",
                new { source_table = "TenantRegion", target_table = "TenantUser" }
            ),
            // 既存のリレーションの変更（種別・参照アクション・印・制約名をまとめて・多対多へ・失敗系）
            (
                "set_relationship_property",
                new
                {
                    source_table = "TenantRegion",
                    target_table = "TenantAudit",
                    relationship_type = "OneToOne",
                    on_delete = "SET NULL",
                    on_update = "CASCADE",
                    is_logical = true,
                    exclude_from_graph_save = true,
                    new_constraint_name = "FK_TenantAudit_Region",
                }
            ),
            (
                "set_relationship_property",
                new
                {
                    source_table = "TenantRegion",
                    target_table = "TenantUser",
                    on_delete = "CASCADE",
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "TenantRegion",
                    source_columns = new[] { "TenantId", "RegionCode" },
                    target_table = "TenantUser",
                    target_columns = new[] { "TenantId", "RegionCode" },
                    relationship_type = "OneToMany",
                    on_delete = "SET DEFAULT",
                }
            ),
            (
                "set_relationship_property",
                new
                {
                    source_table = "TenantRegion",
                    target_table = "TenantUser",
                    relationship_type = "ManyToMany",
                }
            ),
            // 主キーの宣言的置換（順序逆転・昇格・降格・失敗系）
            ("add_entity", new { table_name = "KeyOrder" }),
            (
                "add_column",
                new
                {
                    table_name = "KeyOrder",
                    column_name = "KeyA",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "KeyOrder",
                    column_name = "KeyB",
                    data_type = "nvarchar(10)",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "KeyOrder",
                    column_name = "Extra",
                    data_type = "nvarchar(20)",
                    is_primary_key = false,
                    is_nullable = true,
                }
            ),
            // 列宣言順と逆の複合主キー（膜は変わらず順序だけが動く）
            (
                "set_primary_key",
                new { table_name = "KeyOrder", columns = new[] { "KeyB", "KeyA" } }
            ),
            // 非主キーの NULL 許容列を昇格（両ホストとも NOT NULL へ正規化する）
            (
                "set_primary_key",
                new { table_name = "KeyOrder", columns = new[] { "Extra", "KeyB", "KeyA" } }
            ),
            // 降格（外れた Extra の NULL 許容は据え置き＝昇格時に落ちた false のまま）。
            // 最後に成功する主キー設定は列宣言順（KeyA, KeyB）と食い違う並びにする＝
            // 指定順を無視して宣言順で書く実装を最終状態の比較で検知できるようにする
            (
                "set_primary_key",
                new { table_name = "KeyOrder", columns = new[] { "KeyB", "KeyA" } }
            ),
            // 主キー付きの列追加で is_nullable を省略（両ホストとも NULL 不可へ正規化する）
            (
                "add_column",
                new
                {
                    table_name = "KeyOrder",
                    column_name = "KeyC",
                    data_type = "int",
                    is_primary_key = true,
                }
            ),
            // 失敗系（空配列・存在しない列・同じ列の重複指定）
            ("set_primary_key", new { table_name = "KeyOrder", columns = Array.Empty<string>() }),
            (
                "set_primary_key",
                new { table_name = "KeyOrder", columns = new[] { "NoSuchColumn" } }
            ),
            (
                "set_primary_key",
                new { table_name = "KeyOrder", columns = new[] { "KeyA", "keya" } }
            ),
            // 主キー列への NULL 許容指定（両ホストとも NULL 不可へ正規化する＝モデルを食い違わせない）
            (
                "set_column_property",
                new
                {
                    table_name = "KeyOrder",
                    column_name = "KeyA",
                    is_nullable = true,
                }
            ),
            // 外部キー印の後始末（リレーションから外れた子列の印を落とす）。親列の削除＝複合外部キー 2 本の
            // 列ペアがすべてクリアされ、TenantUser / TenantAudit の子列 4 本の印が落ちる
            ("remove_column", new { table_name = "TenantRegion", column_name = "RegionCode" }),
            // 親テーブルの削除＝接続するリレーションが消え、残った子テーブルの列の印が落ちる
            ("add_entity", new { table_name = "Supplier" }),
            (
                "add_column",
                new
                {
                    table_name = "Supplier",
                    column_name = "SupplierId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            ("add_entity", new { table_name = "Shipment" }),
            (
                "add_column",
                new
                {
                    table_name = "Shipment",
                    column_name = "ShipmentId",
                    data_type = "int",
                    is_primary_key = true,
                    is_nullable = false,
                }
            ),
            (
                "add_column",
                new
                {
                    table_name = "Shipment",
                    column_name = "SupplierId",
                    data_type = "int",
                    is_primary_key = false,
                    is_nullable = false,
                }
            ),
            (
                "add_relationship",
                new
                {
                    source_table = "Supplier",
                    target_table = "Shipment",
                    relationship_type = "OneToMany",
                }
            ),
            ("remove_entity", new { table_name = "Supplier" }),
        };

        // 2 つのホストを同時に持ち、1 手ずつ両方へ流して成否を比べる
        var gui = TwoHostToolHarness.OpenGui();
        using var host = TwoHostToolHarness.OpenFile("sqlserver");
        var vm = gui.ViewModel;
        var file = host.FilePath;

        for (var step = 0; step < scenario.Length; step++)
        {
            var (tool, args) = scenario[step];
            var element = JsonSerializer.SerializeToElement(args);

            var guiResult = gui.Execute(tool, element);
            var hostResult = host.Execute(tool, element);

            hostResult
                .Success.Should()
                .Be(
                    guiResult.Success,
                    $"step {step} ({tool}) success flag must match (GUI: '{guiResult.Result}', host: '{hostResult.Result}')"
                );
        }

        // 最終的な意味モデルが両経路で一致すること
        var guiEntities = SnapshotEntities(vm);
        var guiRelationships = SnapshotRelationships(vm);

        var schema = JsonStorageService.Load(file).Schema;
        var hostEntities = SnapshotEntities(schema);
        var hostRelationships = SnapshotRelationships(schema);

        hostEntities.Should().BeEquivalentTo(guiEntities, opts => opts.WithStrictOrdering());
        hostRelationships
            .Should()
            .BeEquivalentTo(guiRelationships, opts => opts.WithStrictOrdering());
    }

    /// <summary>ViewModel からエンティティスナップショットを作る</summary>
    private static List<EntitySnap> SnapshotEntities(MainViewModel vm) =>
        vm
            .Entities.Select(e => new EntitySnap(
                e.TableName,
                e.Description,
                e.ExcludeFromSync,
                e.Columns.Select(c => new ColumnSnap(
                        c.Name,
                        c.DataType,
                        c.IsPrimaryKey,
                        c.IsNullable,
                        c.IsForeignKey,
                        c.Description
                    ))
                    .ToList(),
                e.UniqueConstraints.Select(u => new UniqueSnap(
                        u.Name,
                        u.ColumnIds.Select(id => e.Columns.First(c => c.Id == id).Name).ToList()
                    ))
                    .ToList(),
                e.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList(),
                e.PrimaryKeyColumnIds.Select(id =>
                        e.Columns.FirstOrDefault(c => c.Id == id)?.Name ?? UnresolvedColumn
                    )
                    .ToList()
            ))
            .ToList();

    /// <summary>意味モデルからエンティティスナップショットを作る</summary>
    private static List<EntitySnap> SnapshotEntities(ErDiagram schema) =>
        schema
            .Entities.Select(e => new EntitySnap(
                e.TableName,
                e.Description,
                e.ExcludeFromSync,
                e.Columns.Select(c => new ColumnSnap(
                        c.Name,
                        c.DataType,
                        c.IsPrimaryKey,
                        c.IsNullable,
                        c.IsForeignKey,
                        c.Description
                    ))
                    .ToList(),
                e.UniqueConstraints.Select(u => new UniqueSnap(
                        // VM 側は未設定名を空文字で持つため、比較のため空文字へ揃える
                        u.Name
                            ?? string.Empty,
                        u.ColumnIds.Select(id => e.Columns.First(c => c.Id == id).Name).ToList()
                    ))
                    .ToList(),
                e.GetPrimaryKeyColumnsInOrder().Select(c => c.Name).ToList(),
                e.PrimaryKeyColumnIds.Select(id =>
                        e.Columns.FirstOrDefault(c => c.Id == id)?.Name ?? UnresolvedColumn
                    )
                    .ToList()
            ))
            .ToList();

    /// <summary>ViewModel からリレーションスナップショットを作る</summary>
    private static List<RelSnap> SnapshotRelationships(MainViewModel vm) =>
        vm
            .Relationships.Select(r => new RelSnap(
                r.Source.TableName,
                r.Target.TableName,
                r.Type.ToString(),
                r.ConstraintName ?? string.Empty,
                r.ColumnPairs.Select(pair =>
                        $"{r.Source.Columns.First(c => c.Id == pair.SourceColumnId).Name}→{r.Target.Columns.First(c => c.Id == pair.TargetColumnId).Name}"
                    )
                    .ToList(),
                r.OnDelete.ToString(),
                r.OnUpdate.ToString(),
                r.IsLogical,
                r.ExcludeFromGraphSave
            ))
            .ToList();

    /// <summary>意味モデルからリレーションスナップショットを作る（端点は ID→テーブル名で解決）</summary>
    private static List<RelSnap> SnapshotRelationships(ErDiagram schema) =>
        schema
            .Relationships.Select(r =>
            {
                var source = schema.Entities.First(e => e.Id == r.SourceEntityId);
                var target = schema.Entities.First(e => e.Id == r.TargetEntityId);

                return new RelSnap(
                    source.TableName,
                    target.TableName,
                    r.Type.ToString(),
                    r.ConstraintName ?? string.Empty,
                    r.ColumnPairs.Select(pair =>
                            $"{source.Columns.First(c => c.Id == pair.SourceColumnId).Name}→{target.Columns.First(c => c.Id == pair.TargetColumnId).Name}"
                        )
                        .ToList(),
                    r.OnDelete.ToString(),
                    r.OnUpdate.ToString(),
                    r.IsLogical,
                    r.ExcludeFromGraphSave
                );
            })
            .ToList();
}
