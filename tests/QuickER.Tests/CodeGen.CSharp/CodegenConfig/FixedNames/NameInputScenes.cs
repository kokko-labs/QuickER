using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前を入力した後の図と、入力した要素を組み立てるもの</summary>
internal sealed class NameInputScene
{
    /// <summary>名前を入力した後の図</summary>
    public ErDiagram Diagram { get; } = new();

    /// <summary>名前を入力した要素</summary>
    public List<NameInputChange> Changes { get; } = [];

    /// <summary>主キーの列 1 本（<c>zid</c>）と、書いた列を持つ表を足す</summary>
    /// <param name="name">表の名前</param>
    /// <param name="columns">列の名前</param>
    public Entity Table(string name, params string[] columns)
    {
        var table = new Entity { TableName = name };
        FixedNameContext.AddColumn(table, "zid", "int", isKey: true);

        foreach (var column in columns)
        {
            FixedNameContext.AddColumn(table, column, "int", isNullable: true);
        }

        Diagram.Entities.Add(table);
        return table;
    }

    /// <summary>主キーの無い表を足す</summary>
    /// <param name="name">表の名前</param>
    /// <param name="columns">列の名前</param>
    public Entity KeylessTable(string name, params string[] columns)
    {
        var table = Table(name, columns);
        table.Columns[0].IsPrimaryKey = false;
        return table;
    }

    /// <summary>親の主キーを参照するリレーションを引く</summary>
    /// <param name="parent">親の表</param>
    /// <param name="child">子の表</param>
    /// <param name="column">子の外部キーの列</param>
    /// <param name="name">外部キーの名前（既定名に任せるなら null）</param>
    public Relationship Relate(Entity parent, Entity child, string column, string? name = null)
    {
        FixedNameContext.Relate(
            Diagram,
            parent,
            parent.Columns[0],
            child,
            Column(child, column),
            RelationshipType.OneToMany
        );
        Diagram.Relationships[^1].ConstraintName = name;
        return Diagram.Relationships[^1];
    }

    /// <summary>一意制約を足す</summary>
    /// <param name="table">表</param>
    /// <param name="column">列</param>
    /// <param name="name">制約の名前（合成名に任せるなら null）</param>
    public static UniqueConstraint Unique(Entity table, string column, string? name)
    {
        var constraint = new UniqueConstraint
        {
            Name = name,
            ColumnIds = [Column(table, column).Id],
        };
        table.UniqueConstraints.Add(constraint);
        return constraint;
    }

    /// <summary>主キーだけを返す射影のクエリを足す</summary>
    /// <param name="table">表</param>
    /// <param name="resultType">結果型の名前</param>
    public void Projection(Entity table, string resultType) =>
        Diagram.Queries.Add(
            new QueryDefinition
            {
                EntityId = table.Id,
                Name = $"zquery_{Diagram.Queries.Count}",
                Returns = QueryReturnShape.Projection,
                ResultTypeName = resultType,
                Fields =
                {
                    new ProjectionField { Name = "Zfield", SourceColumnId = table.Columns[0].Id },
                },
            }
        );

    /// <summary>表の列</summary>
    /// <param name="table">表</param>
    /// <param name="name">列の名前</param>
    public static Column Column(Entity table, string name) =>
        table.Columns.Single(column => column.Name == name);

    /// <summary>要素の名前を入力したことにする</summary>
    /// <param name="id">要素の Id</param>
    /// <param name="oldName">前の名前（新しい要素なら null）</param>
    public void Enter(Guid id, string? oldName = null) => Changes.Add(new(id, oldName));
}

/// <summary>決まった図の行の入力と期待</summary>
/// <param name="Build">図と、名前を入力した要素を組み立てる関数</param>
/// <param name="IsRefusedByGeneration">その図を、どれかの構成で生成が断るか</param>
/// <param name="Expected">断る理由（<c>名前: 理由 相手の種類 相手の名前 重なる名前</c>。無い項目は -。入力した順）</param>
internal sealed record NameInputRow(
    Action<NameInputScene> Build,
    bool IsRefusedByGeneration,
    IReadOnlyList<string> Expected
);

/// <summary>名前の入力の判定（<see cref="NameInputRules"/>）の決まった図の行</summary>
/// <remarks>
/// <para>
/// 名前 1 つを空いた図に置く総当たりでは作れない形を受け持つ：C# 生成と無関係の理由と、その境目・図に前からあるぶつかり・複数の名前を
/// 一度に変える形・リレーションを通して決まる名前・リレーションや列を消して起きるぶつかり。
/// </para>
/// <para>
/// どの行も 5 つの対象 DBMS で流し、答えが変わらないことを確かめる。生成が断るかは行に書き、実際の生成と照合する。生成が断るのに
/// 期待が空の行は、入力で断らないと決めた 2 つの形（リレーションの側の操作で起きる重なりと、取り込んだ名前）だけに置く。
/// </para>
/// </remarks>
internal static class NameInputScenes
{
    private static readonly string Ascii63 = new('a', 63);
    private static readonly string Ascii64 = new('a', 64);
    private static readonly string Kanji21 = new('表', 21);
    private static readonly string Kanji22 = new('表', 22);

    /// <summary>行</summary>
    public static ScenarioTable<NameInputRow> Table { get; } =
        new(
            EngineIds.CodegenConfig,
            [
                // ---- 名前 1 つで決まる理由 ----
                Row(
                    "empty-names",
                    "空と空白だけの名前は断る",
                    scene =>
                    {
                        scene.Enter(scene.Table(" ").Id);
                        scene.Enter(scene.Table("orders", "").Columns[1].Id, "code");
                    },
                    generationRefuses: true,
                    ": Empty - - -",
                    ": Empty - - -"
                ),
                Row(
                    "empty-table-part",
                    "スキーマか表の部分が空になる名前は断り、前から空だった部分は理由にしない",
                    scene =>
                    {
                        scene.Enter(scene.Table("dbo.").Id, "orders");
                        scene.Enter(scene.Table(".items").Id);
                        scene.Enter(scene.Table(".customers").Id, ".clients");
                    },
                    generationRefuses: false,
                    "dbo.: EmptyTablePart - - -",
                    ".items: EmptyTablePart - - -"
                ),
                Row(
                    "control-character",
                    "改行と制御文字を含む名前は、表・列・一意制約・外部キーのどれでも断る",
                    scene =>
                    {
                        var parent = scene.Table("or\nders");
                        var child = scene.Table("items", "co\tde", "order_id");
                        scene.Enter(parent.Id);
                        scene.Enter(child.Columns[1].Id);
                        scene.Enter(NameInputScene.Unique(child, "order_id", "UQ\n1").Id);
                        scene.Enter(scene.Relate(parent, child, "order_id", "FK\n1").Id);
                    },
                    generationRefuses: true,
                    "or\nders: ControlCharacter - - -",
                    "co\tde: ControlCharacter - - -",
                    "UQ\n1: ControlCharacter - - -",
                    "FK\n1: ControlCharacter - - -"
                ),
                Row(
                    "length-within",
                    "長さは UTF-8 の 63 バイトまで通し、表の名前はスキーマと表の部分を別々に測る",
                    scene =>
                    {
                        var parent = scene.Table($"{Ascii63}.{Kanji21}");
                        var child = scene.Table(Ascii63[..62] + "b", Kanji21, Ascii63);
                        scene.Enter(parent.Id);
                        scene.Enter(child.Id);
                        scene.Enter(child.Columns[1].Id);
                        scene.Enter(child.Columns[2].Id);
                        scene.Enter(NameInputScene.Unique(child, Kanji21, Ascii63[..62] + "u").Id);
                        scene.Enter(scene.Relate(parent, child, Ascii63, Ascii63[..62] + "f").Id);
                    },
                    generationRefuses: false
                ),
                Row(
                    "length-over",
                    "63 バイトを超える名前は、表のどちらの部分・列・一意制約・外部キーでも断る",
                    scene =>
                    {
                        var parent = scene.Table($"{Ascii64}.orders");
                        var child = scene.Table($"dbo.{Kanji22}", Kanji22, Ascii64);
                        scene.Enter(parent.Id);
                        scene.Enter(child.Id);
                        scene.Enter(child.Columns[1].Id);
                        scene.Enter(child.Columns[2].Id);
                        scene.Enter(NameInputScene.Unique(child, Kanji22, Ascii63 + "u").Id);
                        scene.Enter(scene.Relate(parent, child, Ascii64, Ascii63 + "f").Id);
                    },
                    generationRefuses: false,
                    $"{Ascii64}.orders: TooLong - - -",
                    $"dbo.{Kanji22}: TooLong - - -",
                    $"{Kanji22}: TooLong - - -",
                    $"{Ascii64}: TooLong - - -",
                    $"{Ascii63}u: TooLong - - -",
                    $"{Ascii63}f: TooLong - - -"
                ),
                Row(
                    "table-file-name",
                    "記号の多い表の名前は、63 バイトに収まっても MySQL のファイル名の上限で断り、同じ名前の列は通す",
                    scene =>
                    {
                        var name = "a" + new string('-', 51);
                        scene.Enter(scene.Table("a" + new string('-', 50)).Id);
                        scene.Enter(scene.Table(name + "b").Id);
                        scene.Enter(scene.Table("items", name).Columns[1].Id);
                    },
                    generationRefuses: false,
                    $"a{new string('-', 51)}b: TableFileNameTooLong - - -"
                ),
                Row(
                    "unsupported-character",
                    "基本多言語面の外の文字は、表・列・一意制約・外部キーのどれでも断る",
                    scene =>
                    {
                        var parent = scene.Table("orders😀");
                        var child = scene.Table("items", "code😀", "order_id");
                        scene.Enter(parent.Id);
                        scene.Enter(child.Columns[1].Id);
                        scene.Enter(NameInputScene.Unique(child, "order_id", "UQ😀").Id);
                        scene.Enter(scene.Relate(parent, child, "order_id", "FK😀").Id);
                    },
                    generationRefuses: false,
                    "orders😀: UnsupportedCharacter - - -",
                    "code😀: UnsupportedCharacter - - -",
                    "UQ😀: UnsupportedCharacter - - -",
                    "FK😀: UnsupportedCharacter - - -"
                ),
                Row(
                    "sync-auxiliary-prefix",
                    "双方向同期の補助の表の前置きは、スキーマを付けた表と大文字でも断り、列の名前と途中に含む表は通す",
                    scene =>
                    {
                        scene.Enter(scene.Table("quicker_sync_log").Id);
                        scene.Enter(scene.Table("dbo.QUICKER_SYNC_state").Id);
                        scene.Enter(scene.Table("my_quicker_sync_log").Id);
                        scene.Enter(scene.Table("items", "quicker_sync_code").Columns[1].Id);
                    },
                    generationRefuses: false,
                    "quicker_sync_log: SyncAuxiliaryPrefix - - -",
                    "dbo.QUICKER_SYNC_state: SyncAuxiliaryPrefix - - -"
                ),
                // ---- 図のほかの名前と比べる理由 ----
                Row(
                    "duplicate-names",
                    "同じ名前の表と、同じ表の同じ名前の列は、大文字小文字だけの違いでも断り、別の表の列は通す",
                    scene =>
                    {
                        scene.Table("orders", "code");
                        var items = scene.Table("items", "code", "Code");
                        scene.Enter(scene.Table("ORDERS").Id);
                        scene.Enter(items.Columns[2].Id);
                        scene.Enter(scene.Table("lines", "code").Columns[1].Id);
                    },
                    generationRefuses: true,
                    "ORDERS: Duplicate Table orders -",
                    "Code: Duplicate Column code -"
                ),
                Row(
                    "constraint-name-taken",
                    "図のほかの制約と同じ名前は断り、名前を外す（既定名に任せる）のは通す",
                    scene =>
                    {
                        var parent = scene.Table("orders");
                        var child = scene.Table("items", "code", "order_id", "note");
                        NameInputScene.Unique(child, "code", "UQ_code");
                        scene.Enter(NameInputScene.Unique(child, "order_id", "uq_CODE").Id);
                        scene.Enter(scene.Relate(parent, child, "order_id", "UQ_code").Id);
                        scene.Enter(NameInputScene.Unique(child, "note", null).Id, "UQ_note");
                    },
                    generationRefuses: false,
                    "uq_CODE: ConstraintNameTaken UniqueConstraint items UQ_code",
                    "UQ_code: ConstraintNameTaken UniqueConstraint items UQ_code"
                ),
                Row(
                    "constraint-default-name-taken",
                    "名前の無い一意制約と外部キーに DDL が付ける既定名は断り、自分の既定名は通す",
                    scene =>
                    {
                        var parent = scene.Table("orders");
                        var child = scene.Table("items", "code", "order_id", "other_id");
                        NameInputScene.Unique(child, "code", null);
                        scene.Relate(parent, child, "order_id");
                        scene.Enter(scene.Relate(parent, child, "other_id", "FK_items_orders").Id);
                        scene.Enter(NameInputScene.Unique(child, "other_id", "UQ_items_code").Id);
                        scene.Enter(
                            NameInputScene.Unique(child, "order_id", "UQ_items_order_id").Id
                        );
                    },
                    generationRefuses: false,
                    "FK_items_orders: ConstraintNameTaken ForeignKey items FK_items_orders",
                    "UQ_items_code: ConstraintNameTaken UniqueConstraint items UQ_items_code"
                ),
                Row(
                    "primary-key-name-of-table",
                    "主キーの既定名が、ほかの表の主キーの既定名と同じになる表の名前は断る",
                    scene =>
                    {
                        scene.Table("Order Items");
                        scene.Enter(scene.Table("Order_Items").Id);
                    },
                    generationRefuses: true,
                    "Order_Items: PrimaryKeyNameTaken PrimaryKey Order Items PK_Order_Items"
                ),
                Row(
                    "primary-key-name-of-constraint",
                    "主キーの既定名が、一意制約か外部キーに付けた名前と同じになる表の名前は、主キーの無い表でも断る",
                    scene =>
                    {
                        var (tables, _) = PrimaryKeyNamesOnConstraints(scene);
                        tables.ForEach(table => scene.Enter(table));
                    },
                    generationRefuses: false,
                    "orders: PrimaryKeyNameTaken UniqueConstraint items PK_orders",
                    "lines: PrimaryKeyNameTaken ForeignKey items PK_lines",
                    "notes: PrimaryKeyNameTaken UniqueConstraint items PK_notes",
                    "logs: PrimaryKeyNameTaken ForeignKey items PK_logs"
                ),
                Row(
                    "constraint-name-of-primary-key",
                    "同じ図で制約の名前を後から付けても断る（表の主キーの既定名と同じ名前。主キーの無い表も同じ）",
                    scene =>
                    {
                        var (_, constraints) = PrimaryKeyNamesOnConstraints(scene);
                        constraints.ForEach(constraint => scene.Enter(constraint));
                    },
                    generationRefuses: false,
                    "pk_orders: ConstraintNameTaken PrimaryKey orders PK_orders",
                    "PK_lines: ConstraintNameTaken PrimaryKey lines PK_lines",
                    "PK_notes: ConstraintNameTaken PrimaryKey notes PK_notes",
                    "pk_logs: ConstraintNameTaken PrimaryKey logs PK_logs"
                ),
                // ---- 生成する C# の名前 ----
                Row(
                    "generated-counterparts",
                    "ぶつかる相手を、列・表・リレーション・固定の名前の種類ごとに名指しする",
                    scene =>
                    {
                        var customers = scene.Table("customers");
                        var orders = scene.Table(
                            "orders",
                            "name",
                            "binding_name",
                            "customer",
                            "customer_id",
                            "row_state"
                        );
                        scene.Relate(customers, orders, "customer_id");
                        scene.Enter(scene.Table("order_edit_model").Id);
                        scene.Enter(orders.Columns[2].Id);
                        scene.Enter(orders.Columns[3].Id);
                        scene.Enter(orders.Columns[5].Id);
                    },
                    generationRefuses: true,
                    "order_edit_model: GeneratedNameTaken Table orders OrderEditModel",
                    "binding_name: GeneratedNameTaken Column name BindingName",
                    "customer: GeneratedNameTaken Relationship customers Customer",
                    "row_state: GeneratedNameReserved GeneratedCode - RowState"
                ),
                Row(
                    "columns-interface-name",
                    "列のプロパティ名が、列のインターフェイス自身の名前と同じになる列は断る",
                    scene => scene.Enter(scene.Table("orders", "i_order_columns").Columns[1].Id),
                    generationRefuses: true,
                    "i_order_columns: GeneratedNameTaken Table orders IOrderColumns"
                ),
                Row(
                    "generation-warns-only",
                    "別々の表の、値オブジェクトの型名が大文字小文字だけ違う列は、生成が警告だけで通すので断らない",
                    scene =>
                    {
                        scene.Enter(scene.Table("orders", "user_id").Columns[1].Id);
                        scene.Enter(scene.Table("items", "userid").Columns[1].Id);
                    },
                    generationRefuses: false
                ),
                Row(
                    "query-result-type-differs-by-case",
                    "射影の結果型の名前と、大文字小文字だけ違う型を作る表と列は、生成が通すので断らない",
                    scene =>
                    {
                        var table = scene.Table("orders", "amount");
                        scene.Projection(table, "Ordereditmodel");
                        scene.Projection(table, "Amountvalue");
                        scene.Enter(table.Id);
                        scene.Enter(table.Columns[1].Id);
                    },
                    generationRefuses: false
                ),
                Row(
                    "parent-renamed-onto-column",
                    "親の表の名前を変えて、子の表のナビゲーションが子の列とぶつかる形は、親の名前を断る",
                    scene =>
                    {
                        var parent = scene.Table("clients");
                        var child = scene.Table("orders", "client", "owner_id");
                        scene.Relate(parent, child, "owner_id");
                        scene.Enter(parent.Id, "customers");
                    },
                    generationRefuses: true,
                    "clients: GeneratedNameTaken Column orders.client Client"
                ),
                Row(
                    "child-renamed-onto-parent-column",
                    "子の表の名前を変えて、親の表の子の一覧が親の列とぶつかる形は、子の名前を断る",
                    scene =>
                    {
                        var parent = scene.Table("customers", "orders");
                        var child = scene.Table("orders", "customer_id");
                        scene.Relate(parent, child, "customer_id");
                        scene.Enter(child.Id, "purchases");
                    },
                    generationRefuses: true,
                    "orders: GeneratedNameTaken Column customers.orders Orders"
                ),
                Row(
                    "foreign-key-column-renamed-onto-column",
                    "同じ親へのリレーションが 2 本あり、外部キーの列の名前から決まるナビゲーションが列とぶつかる形は、外部キーの列の名前を断る",
                    scene =>
                    {
                        var parent = scene.Table("customers");
                        var child = scene.Table("orders", "payer", "ship_id", "payer_id");
                        scene.Relate(parent, child, "ship_id");
                        scene.Relate(parent, child, "payer_id");
                        scene.Enter(child.Columns[3].Id, "bill_id");
                    },
                    generationRefuses: true,
                    "payer_id: GeneratedNameTaken Column payer Payer"
                ),
                // ---- 入力した名前が関わらない理由は断らない ----
                Row(
                    "imported-conflicts-elsewhere",
                    "取り込んだ名前どうしのぶつかりと使えない名前がほかにあっても、関わらない名前は断らない",
                    scene =>
                    {
                        scene.Table("orders", "name", "binding_name", "row_state");
                        scene.Table("order_edit_model");
                        scene.Table("quicker_sync_log", Ascii64);
                        scene.Enter(scene.Table("customers", "note").Id);
                        scene.Enter(scene.Diagram.Entities[^1].Columns[1].Id);
                    },
                    generationRefuses: true
                ),
                Row(
                    "imported-conflicts-in-same-table",
                    "取り込んだ列がぶつかっている表の、表の名前とほかの列の名前は断らない",
                    scene =>
                    {
                        var orders = scene.Table("orders", "name", "binding_name", "note");
                        scene.Enter(orders.Id, "purchases");
                        scene.Enter(orders.Columns[3].Id, "memo");
                    },
                    generationRefuses: true
                ),
                Row(
                    "imported-name-still-conflicts",
                    "取り込んだぶつかる名前を、まだぶつかる名前へ変えるのは断る",
                    scene =>
                    {
                        scene.Table("orders");
                        scene.Enter(scene.Table("order_mapper").Id, "order_edit_model");
                    },
                    generationRefuses: true,
                    "order_mapper: GeneratedNameTaken Table orders OrderMapper"
                ),
                // ---- 複数の名前を一度に変える ----
                Row(
                    "bulk-swap",
                    "2 つの名前を入れ替える一括は、途中の形を見ずに通す",
                    scene =>
                    {
                        var orders = scene.Table("orders", "name", "code");
                        scene.Enter(orders.Columns[1].Id, "code");
                        scene.Enter(orders.Columns[2].Id, "name");
                    },
                    generationRefuses: false
                ),
                Row(
                    "bulk-both-sides",
                    "一括で変えた名前どうしのぶつかりは両方を断り、一緒に変えた関わらない名前は断らない",
                    scene =>
                    {
                        scene.Enter(scene.Table("orders").Id, "a");
                        scene.Enter(scene.Table("order_edit_model").Id, "b");
                        scene.Enter(scene.Table("customers").Id, "c");
                    },
                    generationRefuses: true,
                    "orders: GeneratedNameTaken Table order_edit_model OrderEditModel",
                    "order_edit_model: GeneratedNameTaken Table orders OrderEditModel"
                ),
                Row(
                    "bulk-through-relationship",
                    "一括で変えた親の表と子の列がナビゲーションでぶつかる形は両方を断り、ナビゲーションの名前を決めない子の表は断らない",
                    scene =>
                    {
                        var parent = scene.Table("clients");
                        var child = scene.Table("orders", "client", "owner_id");
                        scene.Relate(parent, child, "owner_id");
                        scene.Enter(parent.Id, "a");
                        scene.Enter(child.Id, "b");
                        scene.Enter(child.Columns[1].Id, "c");
                    },
                    generationRefuses: true,
                    "clients: GeneratedNameTaken Column orders.client Client",
                    "client: GeneratedNameTaken Relationship clients Client"
                ),
                // ---- 名前を入力しない操作で起きるぶつかり（入力では断らないと決めた形） ----
                Row(
                    "relationship-added",
                    "リレーションを引いてナビゲーションが列とぶつかっても、入力した名前が無いので理由は無い",
                    scene =>
                    {
                        var parent = scene.Table("customers");
                        var child = scene.Table("orders", "customer", "ship_customer_id");
                        scene.Relate(parent, child, "ship_customer_id");
                    },
                    generationRefuses: true
                ),
                Row(
                    "relationship-pair",
                    "同じ親へのリレーションが 2 本なら、ナビゲーションは外部キーの列の名前から決まり、列とぶつからない",
                    TwoRelationships,
                    generationRefuses: false
                ),
                Row(
                    "relationship-removed",
                    "2 本のリレーションの 1 本を消すと、残る 1 本のナビゲーションが表の名前へ戻って列とぶつかる",
                    scene =>
                    {
                        TwoRelationships(scene);
                        scene.Diagram.Relationships.RemoveAt(1);
                    },
                    generationRefuses: true
                ),
                Row(
                    "foreign-key-column-removed",
                    "外部キーの列を消して列の組が無くなっても、残る 1 本のナビゲーションが列とぶつかる",
                    scene =>
                    {
                        TwoRelationships(scene);
                        scene.Diagram.Entities[1].Columns.RemoveAt(3);
                        scene.Diagram.Relationships[1].ColumnPairs.Clear();
                    },
                    generationRefuses: true
                ),
                Row(
                    "unrelated-name-after-relationship-removed",
                    "リレーションを消してぶつかっている表の、関わらない列の名前は断らない",
                    scene =>
                    {
                        TwoRelationships(scene);
                        scene.Diagram.Relationships.RemoveAt(1);
                        scene.Enter(scene.Diagram.Entities[1].Columns[3].Id, "memo");
                    },
                    generationRefuses: true
                ),
            ]
        );

    /// <summary>行の期待に現れる理由の全部</summary>
    public static IReadOnlySet<NameInputRefusalReason> ExpectedReasons() =>
        Table
            .SelectMany(row => row.Input.Expected)
            .Select(line =>
                Enum.Parse<NameInputRefusalReason>(
                    line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..].Split(' ')[0]
                )
            )
            .ToHashSet();

    /// <summary>行を流す（対象 DBMS の全部での入力の判定と、生成が断るか）</summary>
    /// <param name="id">行の Id</param>
    public static void Run(string id)
    {
        var row = Table.Single(candidate => candidate.Id == id).Input;
        var scene = new NameInputScene();
        row.Build(scene);

        // スキーマ修飾の表だけの図は、同期する表が無いという別の理由で断られる
        scene.Table("zplain");

        foreach (var dialect in DialectNames.All)
        {
            scene.Diagram.TargetDbms = dialect;
            NameInputRules
                .FindAll(scene.Diagram, scene.Changes)
                .Select(Describe)
                .Should()
                .Equal(row.Expected, "対象 DBMS {0}", dialect);
        }

        scene.Diagram.TargetDbms = DialectNames.SqlServer;
        var errors = Errors(scene.Diagram).ToList();
        (errors.Count > 0)
            .Should()
            .Be(row.IsRefusedByGeneration, "生成の答え（{0}）", string.Join(" / ", errors));
    }

    /// <summary>SQL Server の図を、同期か EF Core のどちらかの構成で生成が断るか（ほかの構成の軸は、断る名前を変えない）</summary>
    /// <param name="diagram">図</param>
    public static bool IsRefusedByGeneration(ErDiagram diagram) => Errors(diagram).Any();

    private static IEnumerable<string> Errors(ErDiagram diagram) =>
        FixedNameConfig
            .All.Where(config =>
                config is { HasValueObjects: true, HasInlineRuntime: false }
                && config.Dialect == DialectNames.SqlServer
            )
            .SelectMany(config =>
                CodegenRunner
                    .Generate(diagram, config.Dialect, FixedNameGrid.Options(config))
                    .Diagnostics.Where(diagnostic =>
                        diagnostic.Severity == GenerationDiagnosticSeverity.Error
                    )
            )
            .Select(diagnostic => diagnostic.Message);

    /// <summary>
    /// 表の主キーの既定名を、一意制約と外部キーの名前に使った図（主キーのある表 2 つ・無い表 2 つ。どちらも一意制約・外部キーの順）
    /// </summary>
    /// <returns>表の Id と、その表の主キーの既定名を使う制約の Id</returns>
    private static (List<Guid> Tables, List<Guid> Constraints) PrimaryKeyNamesOnConstraints(
        NameInputScene scene
    )
    {
        var parent = scene.Table("customers");
        var child = scene.Table("items", "code", "customer_id", "note", "payer_id");
        var tables = new[]
        {
            scene.Table("orders"),
            scene.Table("lines"),
            scene.KeylessTable("notes"),
            scene.KeylessTable("logs"),
        };

        return (
            [.. tables.Select(table => table.Id)],
            [
                NameInputScene.Unique(child, "code", "pk_orders").Id,
                scene.Relate(parent, child, "customer_id", "PK_lines").Id,
                NameInputScene.Unique(child, "note", "PK_notes").Id,
                scene.Relate(parent, child, "payer_id", "pk_logs").Id,
            ]
        );
    }

    private static void TwoRelationships(NameInputScene scene)
    {
        var parent = scene.Table("customers");
        var child = scene.Table("orders", "customer", "ship_customer_id", "bill_customer_id");
        scene.Relate(parent, child, "ship_customer_id");
        scene.Relate(parent, child, "bill_customer_id");
    }

    private static string Describe(NameInputRefusal refusal) =>
        $"{refusal.Name}: {refusal.Reason} {(refusal.Counterpart == NameInputCounterpart.None ? "-" : refusal.Counterpart)} {refusal.CounterpartName ?? "-"} {refusal.ResultingName ?? "-"}";

    private static ScenarioRow<NameInputRow> Row(
        string id,
        string description,
        Action<NameInputScene> build,
        bool generationRefuses,
        params string[] expected
    ) => new(id, null, description, new NameInputRow(build, generationRefuses, expected));
}
