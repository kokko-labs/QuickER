using System.Collections;
using System.Reflection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges.CodeRule;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：Mapper の表示用の変換（<c>CreateDisplayEntity</c>・<c>CreateDisplayEntities</c>）の、固定フィクスチャで作れない鍵の形と、
/// 外部キーが EditModel に載らない関係
/// </summary>
/// <remarks>
/// <para>
/// 図は <see cref="MapperDisplay_Diagram"/> の 1 つ（SQLite の型の表記・EditModel と Mapper だけ＝Repository の契約なし）。
/// 鍵の形は 3 つ：幅の違う整数（明細の INT → 商品の INT、商品の NULL 許容の INT → 分類の INTEGER＝long）・バイナリ（BLOB のキー）・
/// 自己参照の木の節を木の外の表から指す親参照。値オブジェクトの有無の 2 通りで流す（値オブジェクトありは鍵を中の値で比べる）。
/// </para>
/// <para>
/// 振る舞いの軸の全部（段・外部キーの一致・共有・削除の印・保存の変換）は、値オブジェクトの int のキーの固定フィクスチャで
/// EditModel の表 <c>EditModelScenarioTests</c> の em-display の行が見る。規則は <c>src/QuickER.Runtime/CLAUDE.md</c>「表示用の変換」。
/// </para>
/// </remarks>
internal static partial class CodegenCases
{
    private const string MapperDisplayClass = "MapperDisplayGenerationTests";

    private static IEnumerable<ScenarioRow<CodegenCase>> MapperDisplayRows() =>
        [
            .. new[] { false, true }.Select(valueObjects => new ScenarioRow<CodegenCase>(
                $"exec-mapper-display-entity-key-shapes{(valueObjects ? "-vo" : "")}",
                null,
                MapperDisplayClass
                    + $".KeyShapes（VO={valueObjects}）：幅の違う整数・NULL の外部キー・バイナリのキー・木の外から木の節を指す親参照・子の一覧を 2 つ持つ単独の根で、親参照の一致と共有と保存の変換",
                new CodegenCase(
                    MapperDisplay_Diagram,
                    new CodeGenerationOptions
                    {
                        RootNamespace = "Test.Ns",
                        GenerateValueObjects = valueObjects,
                    },
                    DialectNames.Sqlite,
                    DiagnosticExpectation.Contains(),
                    Compile: true,
                    Code:
                    [
                        Calls(
                            "OrderLineMapper",
                            "CompleteDisplayParents",
                            "CreateDisplayParentEntity",
                            count: 1
                        ),
                        Calls(
                            "OrderLineMapper",
                            "ApplyToEntity",
                            "CreateDisplayParentEntity",
                            count: 0
                        ),
                        Calls(
                            "CategoryMapper",
                            "CompleteDisplayChildren",
                            "CreateDisplayEntities",
                            count: 1
                        ),
                    ],
                    Exec:
                    [
                        MapperDisplay_IntegerWidths(),
                        MapperDisplay_BinaryKey(),
                        MapperDisplay_TreeNodeFromOtherTable(),
                        MapperDisplay_SingleRootWithTwoChildLists(),
                    ]
                )
            )),
            new ScenarioRow<CodegenCase>(
                "code-mapper-display-entity-foreign-key-not-on-edit-model",
                null,
                MapperDisplayClass
                    + ".ForeignKeyNotOnEditModel：外部キーと親の側の列が EditModel に載らない関係（PostgreSQL の inet）は、表示用の変換で親参照を書かない（null のまま）。親参照の EditModel の読み込みは残る",
                new CodegenCase(
                    MapperDisplay_InetDiagram,
                    new CodeGenerationOptions { RootNamespace = "Test.Ns" },
                    DialectNames.PostgreSql,
                    DiagnosticExpectation.Contains(),
                    Compile: true,
                    Code:
                    [
                        Calls(
                            "HostLogMapper",
                            "CompleteDisplayParents",
                            "CreateDisplayParentEntity",
                            count: 0
                        ),
                        Calls("HostLogMapper", "CompleteLoad", "LoadParentEditModel", count: 1),
                    ]
                )
            ),
        ];

    private static Column MapperDisplay_Column(
        Entity table,
        string name,
        string type,
        bool nullable = false,
        bool key = false
    )
    {
        var column = new Column
        {
            Name = name,
            DataType = type,
            IsNullable = nullable,
            IsPrimaryKey = key,
        };
        table.Columns.Add(column);
        return column;
    }

    private static Relationship MapperDisplay_Relationship(
        Entity parent,
        Column parentColumn,
        Entity child,
        Column childColumn
    ) =>
        new()
        {
            Type = RelationshipType.OneToMany,
            SourceEntityId = parent.Id,
            TargetEntityId = child.Id,
            ColumnPairs = [new RelationshipColumnPair(parentColumn.Id, childColumn.Id)],
        };

    /// <summary>表示用の変換の鍵の形の図</summary>
    /// <remarks>
    /// categories（主キー INTEGER＝long）← products（主キー INT・NULL 許容の category_ref INT）← order_lines（product_id INT）。
    /// blobs（主キー BLOB）← blob_notes。自己参照の nodes（parent_id）と、木の節を指す node_tags。自分を 2 本の外部キー（manager_id・mentor_id）で指す members。
    /// </remarks>
    private static ErDiagram MapperDisplay_Diagram()
    {
        var categories = new Entity { TableName = "categories" };
        var categoryId = MapperDisplay_Column(categories, "category_id", "INTEGER", key: true);
        MapperDisplay_Column(categories, "name", "TEXT");

        var products = new Entity { TableName = "products" };
        var productId = MapperDisplay_Column(products, "product_id", "INT", key: true);
        var productCategory = MapperDisplay_Column(products, "category_ref", "INT", nullable: true);
        MapperDisplay_Column(products, "name", "TEXT");

        var lines = new Entity { TableName = "order_lines" };
        MapperDisplay_Column(lines, "line_id", "INT", key: true);
        var lineProduct = MapperDisplay_Column(lines, "product_id", "INT");

        var blobs = new Entity { TableName = "blobs" };
        var blobKey = MapperDisplay_Column(blobs, "blob_key", "BLOB", key: true);
        MapperDisplay_Column(blobs, "title", "TEXT");

        var notes = new Entity { TableName = "blob_notes" };
        MapperDisplay_Column(notes, "note_id", "INT", key: true);
        var noteBlob = MapperDisplay_Column(notes, "blob_key", "BLOB");

        var nodes = new Entity { TableName = "nodes" };
        var nodeId = MapperDisplay_Column(nodes, "node_id", "INT", key: true);
        var nodeParent = MapperDisplay_Column(nodes, "parent_id", "INT", nullable: true);
        MapperDisplay_Column(nodes, "label", "TEXT");

        var tags = new Entity { TableName = "node_tags" };
        MapperDisplay_Column(tags, "tag_id", "INT", key: true);
        var tagNode = MapperDisplay_Column(tags, "node_id", "INT");

        var members = new Entity { TableName = "members" };
        var memberId = MapperDisplay_Column(members, "member_id", "INT", key: true);
        var memberManager = MapperDisplay_Column(members, "manager_id", "INT", nullable: true);
        var memberMentor = MapperDisplay_Column(members, "mentor_id", "INT", nullable: true);
        MapperDisplay_Column(members, "name", "TEXT");

        return new ErDiagram
        {
            Entities = { categories, products, lines, blobs, notes, nodes, tags, members },
            Relationships =
            {
                MapperDisplay_Relationship(categories, categoryId, products, productCategory),
                MapperDisplay_Relationship(products, productId, lines, lineProduct),
                MapperDisplay_Relationship(blobs, blobKey, notes, noteBlob),
                MapperDisplay_Relationship(nodes, nodeId, nodes, nodeParent),
                MapperDisplay_Relationship(nodes, nodeId, tags, tagNode),
                MapperDisplay_Relationship(members, memberId, members, memberManager),
                MapperDisplay_Relationship(members, memberId, members, memberMentor),
            },
        };
    }

    /// <summary>外部キーと親の側の列が inet（EditModel に載らない列）の図（hosts ← host_logs）</summary>
    private static ErDiagram MapperDisplay_InetDiagram()
    {
        var hosts = new Entity { TableName = "hosts" };
        var address = MapperDisplay_Column(hosts, "address", "inet", key: true);
        MapperDisplay_Column(hosts, "name", "text");

        var logs = new Entity { TableName = "host_logs" };
        MapperDisplay_Column(logs, "log_id", "integer", key: true);
        var logAddress = MapperDisplay_Column(logs, "address", "inet");

        return new ErDiagram
        {
            TargetDbms = DialectNames.PostgreSql,
            Entities = { hosts, logs },
            Relationships = { MapperDisplay_Relationship(hosts, address, logs, logAddress) },
        };
    }

    /// <summary>
    /// 幅の違う整数：明細 2 行が別々のインスタンスの同じ商品（キー 3）を指し、商品は分類（INTEGER＝long のキー 7）を INT の外部キーで指す。
    /// 1 回の変換で商品は 1 つの Entity、分類は外部キーの幅に依らず書かれる。NULL の外部キーの商品は分類を書かない。保存の変換は親参照を書かない
    /// </summary>
    private static ExecCheck MapperDisplay_IntegerWidths() =>
        new(
            "display-integer-widths",
            assembly =>
            {
                var problems = new List<string>();
                var category = MapperDisplay_Loaded(
                    assembly,
                    "Category",
                    ("CategoryId", "7"),
                    ("Name", "Tools")
                );
                var first = MapperDisplay_Loaded(
                    assembly,
                    "Product",
                    ("ProductId", "3"),
                    ("CategoryRef", "7"),
                    ("Name", "Saw")
                );
                var second = MapperDisplay_Loaded(
                    assembly,
                    "Product",
                    ("ProductId", "3"),
                    ("CategoryRef", "7"),
                    ("Name", "Saw")
                );
                var orphan = MapperDisplay_Loaded(
                    assembly,
                    "Product",
                    ("ProductId", "4"),
                    ("CategoryRef", ""),
                    ("Name", "Nail")
                );
                ProbeKit.Set(first, "Category", category);
                ProbeKit.Set(second, "Category", category);
                ProbeKit.Set(orphan, "Category", category);
                var line1 = MapperDisplay_Loaded(
                    assembly,
                    "OrderLine",
                    ("LineId", "100"),
                    ("ProductId", "3")
                );
                var line2 = MapperDisplay_Loaded(
                    assembly,
                    "OrderLine",
                    ("LineId", "101"),
                    ("ProductId", "3")
                );
                ProbeKit.Set(line1, "Product", first);
                ProbeKit.Set(line2, "Product", second);

                var lineMapper = Text_New(assembly, "OrderLineMapper");
                var entities = MapperDisplay_ConvertAll(
                    assembly,
                    lineMapper,
                    "OrderLine",
                    line1,
                    line2
                );
                var product = ProbeKit.Get(entities[0], "Product");
                Text_Expect(problems, product is not null, "明細の親参照の商品が null");
                Text_Expect(
                    problems,
                    ReferenceEquals(product, ProbeKit.Get(entities[1], "Product")),
                    "同じキーの別のインスタンスの商品が 1 回の変換で別の Entity になった"
                );
                var categoryEntity = product is null ? null : ProbeKit.Get(product, "Category");
                Text_Expect(
                    problems,
                    categoryEntity is not null
                        && MapperDisplay_Raw(ProbeKit.Get(categoryEntity, "Name")) is "Tools",
                    "INT の外部キーが INTEGER のキーの分類と合わない（親参照が null か値が違う）"
                );

                var orphanEntity = ProbeKit.Call(
                    Text_New(assembly, "ProductMapper"),
                    "CreateDisplayEntity",
                    orphan
                )!;
                Text_Expect(
                    problems,
                    ProbeKit.Get(orphanEntity, "Category") is null,
                    "外部キーが NULL の商品の分類の親参照が書かれた"
                );

                var saved = ProbeKit.Call(lineMapper, "CreateEntity", line1, true)!;
                Text_Expect(
                    problems,
                    ProbeKit.Get(saved, "Product") is null,
                    "保存の変換（CreateEntity）が親参照を書いた"
                );

                return problems;
            }
        );

    /// <summary>バイナリのキー：内容の同じ別々の配列のキーの親は、外部キーと合い、1 回の変換で 1 つの Entity になる</summary>
    private static ExecCheck MapperDisplay_BinaryKey() =>
        new(
            "display-binary-key",
            assembly =>
            {
                var problems = new List<string>();
                var key = Convert.ToBase64String([1, 2, 3]);
                var blobA = MapperDisplay_Loaded(
                    assembly,
                    "Blob",
                    ("BlobKey", key),
                    ("Title", "A")
                );
                var blobB = MapperDisplay_Loaded(
                    assembly,
                    "Blob",
                    ("BlobKey", key),
                    ("Title", "A")
                );
                var noteA = MapperDisplay_Loaded(
                    assembly,
                    "BlobNote",
                    ("NoteId", "1"),
                    ("BlobKey", key)
                );
                var noteB = MapperDisplay_Loaded(
                    assembly,
                    "BlobNote",
                    ("NoteId", "2"),
                    ("BlobKey", key)
                );
                ProbeKit.Set(noteA, "Blob", blobA);
                ProbeKit.Set(noteB, "Blob", blobB);

                var entities = MapperDisplay_ConvertAll(
                    assembly,
                    Text_New(assembly, "BlobNoteMapper"),
                    "BlobNote",
                    noteA,
                    noteB
                );
                var blob = ProbeKit.Get(entities[0], "Blob");
                Text_Expect(
                    problems,
                    blob is not null,
                    "内容の同じバイナリの外部キーが親のキーと合わない"
                );
                Text_Expect(
                    problems,
                    ReferenceEquals(blob, ProbeKit.Get(entities[1], "Blob")),
                    "内容の同じバイナリのキーの親が 1 回の変換で別の Entity になった"
                );

                return problems;
            }
        );

    /// <summary>
    /// 木の外の表から木の節を指す親参照：同じ変換で、根から組んだ木の子の節と、タグの親参照（同じインスタンス・同じキーの別のインスタンス）が
    /// 1 つの Entity になる。タグを先に変換した順でも、後から根として来た木がその節に子を組む
    /// </summary>
    private static ExecCheck MapperDisplay_TreeNodeFromOtherTable() =>
        new(
            "display-tree-node-from-other-table",
            assembly =>
            {
                var problems = new List<string>();

                foreach (var tagsFirst in new[] { false, true })
                {
                    var order = tagsFirst ? "タグが先" : "木が先";
                    var root = MapperDisplay_Loaded(
                        assembly,
                        "Node",
                        ("NodeId", "1"),
                        ("ParentId", ""),
                        ("Label", "root")
                    );
                    var child = MapperDisplay_Loaded(
                        assembly,
                        "Node",
                        ("NodeId", "2"),
                        ("ParentId", "1"),
                        ("Label", "child")
                    );
                    var grandchild = MapperDisplay_Loaded(
                        assembly,
                        "Node",
                        ("NodeId", "3"),
                        ("ParentId", "2"),
                        ("Label", "grandchild")
                    );
                    ProbeKit.Call(ProbeKit.Get(child, "Nodes")!, "Add", grandchild);
                    ProbeKit.Call(ProbeKit.Get(root, "Nodes")!, "Add", child);
                    var sameKey = MapperDisplay_Loaded(
                        assembly,
                        "Node",
                        ("NodeId", "2"),
                        ("ParentId", "1"),
                        ("Label", "child")
                    );
                    var tag1 = MapperDisplay_Loaded(
                        assembly,
                        "NodeTag",
                        ("TagId", "9"),
                        ("NodeId", "2")
                    );
                    var tag2 = MapperDisplay_Loaded(
                        assembly,
                        "NodeTag",
                        ("TagId", "10"),
                        ("NodeId", "2")
                    );
                    ProbeKit.Set(tag1, "Node", child);
                    ProbeKit.Set(tag2, "Node", sameKey);

                    var context = ProbeKit.Create(ProbeKit.Type(assembly, "DisplayEntityContext"));
                    var nodeMapper = Text_New(assembly, "NodeMapper");
                    var tagMapper = Text_New(assembly, "NodeTagMapper");
                    object rootEntity;
                    List<object> tagEntities;

                    if (tagsFirst)
                    {
                        tagEntities = MapperDisplay_ConvertAll(
                            assembly,
                            tagMapper,
                            "NodeTag",
                            context,
                            tag1,
                            tag2
                        );
                        rootEntity = ProbeKit.Call(
                            nodeMapper,
                            "CreateDisplayEntity",
                            root,
                            context
                        )!;
                    }
                    else
                    {
                        rootEntity = ProbeKit.Call(
                            nodeMapper,
                            "CreateDisplayEntity",
                            root,
                            context
                        )!;
                        tagEntities = MapperDisplay_ConvertAll(
                            assembly,
                            tagMapper,
                            "NodeTag",
                            context,
                            tag1,
                            tag2
                        );
                    }

                    var childEntity = ((IEnumerable)ProbeKit.Get(rootEntity, "Nodes")!)
                        .Cast<object>()
                        .SingleOrDefault();
                    Text_Expect(
                        problems,
                        childEntity is not null,
                        $"{order}：根の子の節が組まれない"
                    );
                    Text_Expect(
                        problems,
                        ReferenceEquals(childEntity, ProbeKit.Get(tagEntities[0], "Node")),
                        $"{order}：同じインスタンスの節を指すタグの親参照が木の子の節と別の Entity"
                    );
                    Text_Expect(
                        problems,
                        ReferenceEquals(childEntity, ProbeKit.Get(tagEntities[1], "Node")),
                        $"{order}：同じキーの別のインスタンスの節を指すタグの親参照が木の子の節と別の Entity"
                    );
                    Text_Expect(
                        problems,
                        childEntity is not null
                            && ((IEnumerable)ProbeKit.Get(childEntity, "Nodes")!)
                                .Cast<object>()
                                .Count() == 1,
                        $"{order}：木の子の節に孫の節が組まれない"
                    );
                }

                return problems;
            }
        );

    /// <summary>
    /// 自分を 2 本の外部キーで参照する表の、単独の根の変換：根の先の子の一覧（部下）の行が、後の子の一覧（弟子）の行を、同じキーの別の
    /// インスタンスで親参照（師）に持つ。親参照は写しでなく弟子の行（編集した値）の Entity になる
    /// </summary>
    private static ExecCheck MapperDisplay_SingleRootWithTwoChildLists() =>
        new(
            "display-single-root-two-child-lists",
            assembly =>
            {
                var problems = new List<string>();
                var root = Member("1", "", "", "root");
                var subordinate = Member("2", "1", "3", "subordinate");
                var apprentice = Member("3", "", "1", "edited");
                ProbeKit.Set(subordinate, "Mentor", Member("3", "", "1", "as read"));
                ProbeKit.Call(ProbeKit.Get(root, "MembersByManager")!, "Add", subordinate);
                ProbeKit.Call(ProbeKit.Get(root, "MembersByMentor")!, "Add", apprentice);

                var entity = ProbeKit.Call(
                    Text_New(assembly, "MemberMapper"),
                    "CreateDisplayEntity",
                    root
                )!;
                var mentor = ProbeKit.Get(Only(entity, "MembersByManager"), "Mentor");
                Text_Expect(
                    problems,
                    mentor is not null
                        && ReferenceEquals(mentor, Only(entity, "MembersByMentor"))
                        && MapperDisplay_Raw(ProbeKit.Get(mentor, "Name")) is "edited",
                    "部下の師が、根の弟子の一覧の行の Entity でない"
                );

                return problems;

                object Member(string id, string manager, string mentor, string name) =>
                    MapperDisplay_Loaded(
                        assembly,
                        "Member",
                        ("MemberId", id),
                        ("ManagerId", manager),
                        ("MentorId", mentor),
                        ("Name", name)
                    );

                static object Only(object entity, string list) =>
                    ((IEnumerable)ProbeKit.Get(entity, list)!).Cast<object>().Single();
            }
        );

    /// <summary>EditModel（<c>{stem}EditModel</c>）を作り、入力を入れて読み込んだ行（Unchanged）にする</summary>
    private static object MapperDisplay_Loaded(
        Assembly assembly,
        string stem,
        params (string Property, string Text)[] inputs
    )
    {
        var model = Text_New(assembly, stem + "EditModel");

        foreach (var (property, text) in inputs)
        {
            ColumnText_Input(model, property, text);
        }

        ProbeKit.Call(model, "MarkUnchanged");
        return model;
    }

    /// <summary>EditModel の一覧を <c>CreateDisplayEntities</c> で変換する（context を渡せばその変換に加える）</summary>
    private static List<object> MapperDisplay_ConvertAll(
        Assembly assembly,
        object mapper,
        string stem,
        params object[] contextAndModels
    )
    {
        var hasContext = contextAndModels[0].GetType().Name == "DisplayEntityContext";
        var models = hasContext ? contextAndModels[1..] : contextAndModels;
        var typed = Array.CreateInstance(
            ProbeKit.Type(assembly, stem + "EditModel"),
            models.Length
        );

        for (var index = 0; index < models.Length; index++)
        {
            typed.SetValue(models[index], index);
        }

        var result = hasContext
            ? ProbeKit.Call(mapper, "CreateDisplayEntities", typed, contextAndModels[0])
            : ProbeKit.Call(mapper, "CreateDisplayEntities", typed);
        return ((IEnumerable)result!).Cast<object>().ToList();
    }

    /// <summary>値オブジェクトなら中の値、そうでなければそのままの値</summary>
    private static object? MapperDisplay_Raw(object? value) =>
        value?.GetType().GetProperty("Value") is { } property && value is not string
            ? property.GetValue(value)
            : value;
}
