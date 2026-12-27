using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Documents;
using QuickER.Mcp.Tools;
using QuickER.Model;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>名前の総当たりで、1 つの名前を図のどこに置くか</summary>
public enum NameRole
{
    /// <summary>テーブル名</summary>
    Table,

    /// <summary>列名（外部キーの列）</summary>
    Column,

    /// <summary>一意制約の名前</summary>
    UniqueConstraint,

    /// <summary>外部キーの制約名</summary>
    ForeignKey,
}

/// <summary>
/// 名前の総当たり（<see cref="NameFuzz"/>）の名前で図を作る部品。図のモデルを直に組む＝DB から取り込んだ名前と同じ扱いにする
/// </summary>
/// <remarks>
/// <para>
/// 取り込んだ図は、手で入力すると断られる名前（BMP の外の文字・63 バイトを超える名前・生成が断る名前）も持てて、DDL と C# 生成は
/// それらを受け続ける。図を MCP のツールで作ると、入力の判定が断る名前が図に入らず、その形を黙って流さなくなる。
/// </para>
/// <para>
/// 図は手の列（<see cref="Step"/>）で書き、直に組む側と MCP のツールで組む側が同じ列を受ける。ツールが受け付ける名前では 2 つの
/// 図が Id を除いて同じことを <see cref="CompareWithTools"/> が照らす。組めない手（同じ名前の表・列、無い表・列、空の名前）は
/// 飛ばさずに例外にする。
/// </para>
/// <para>
/// QuickER.Tests（C# 生成の総当たり）と QuickER.Tests.Integration（DDL の往復）が同じ部品を使う（後者は Compile リンク）。
/// </para>
/// </remarks>
public static class NameFuzzDiagrams
{
    /// <summary>
    /// 既定のシードで必ず流す代表の名前（性質ごとに 1 つ）。シードを増やすと <see cref="NamesForRun"/> がランダムな名前を足す
    /// </summary>
    public static IReadOnlyList<string> Representative { get; } =
    [
        NameFuzz.Variants("Orders")[1],
        NameFuzz.Variants("Task")[4],
        NameFuzz.Variants("class")[2],
        "q\"x",
        "q]x",
        "q`x",
        "q'x",
        "a.b",
        NameFuzz.BaseNames[13],
        NameFuzz.BaseNames[14],
        NameFuzz.BaseNames[15],
        NameFuzz.BaseNames[17],
        "select",
        "Group",
        "1st",
        // 識別子の長さの上限（PostgreSQL 63 バイト・MySQL 64 文字・SQL Server 128 文字・Oracle 128 バイト）のちょうどと 1 つ超え
        new string('a', 63),
        new string('a', 64),
        new string('a', 65),
        new string('a', 128),
        new string('a', 129),
        // マルチバイト（UTF-8 で 3 バイト）: 文字数は上限内でもバイト数が超える（PostgreSQL は 21 文字＝63 バイトまで・
        // Oracle は 42 文字＝126 バイトまで）
        new string(NameFuzz.BaseNames[15][0], 21),
        new string(NameFuzz.BaseNames[15][0], 22),
        new string(NameFuzz.BaseNames[15][0], 43),
    ];

    /// <summary>
    /// 網羅の名前（どの性質も持たない名前＝<see cref="Classify"/> が Plain。代表の名前は性質ごとの名前で Plain を持たない）。
    /// 単独の種では流さない。置き場所のどれかで図に入らずに飛ばされたら、DDL の往復のテストが名前と置き場所を名指しして赤にする
    /// </summary>
    public static IReadOnlyList<string> CoverageNames { get; } = ["Orders"];

    /// <summary>
    /// 流す名前（網羅の名前〔単独の種のときは流さない〕＋代表の名前＋普段の既定の数を超えたシードごとにランダムな名前 6 つ）
    /// </summary>
    /// <param name="plan">流すシード（普段の既定の数までのシードは代表の名前で足りるので、名前を足さない）</param>
    public static IReadOnlyList<string> NamesForRun(SeedPlan plan)
    {
        var names = new List<string>(plan.IsSingle ? [] : CoverageNames);
        names.AddRange(Representative);
        var firstExtra = plan.Settings.FirstSeed + plan.Settings.RegularCount;

        foreach (var seed in plan.Seeds.Where(seed => seed >= firstExtra))
        {
            var random = new Random(seed);

            for (var i = 0; i < 6; i++)
            {
                names.Add(NameFuzz.Name(random));
            }
        }

        return names.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 名前の性質（既知の失敗の一覧のキーに使う）。複数あれば優先順（長さ〔UTF-8 で 60 バイト超〕・空白・ドット・引用符・サロゲート・非 ASCII・数字始まり・予約語）の
    /// 最初の 1 つ＝シードを増やしてランダムな名前の組み合わせが変わっても、同じ原因の失敗が同じキーになる
    /// </summary>
    public static string Classify(string name)
    {
        var traits = new List<string>();

        // 識別子の長さの上限で一番小さいのは PostgreSQL の 63 バイトで、既定の制約名は名前に PK_ などの 3 文字を足す
        if (System.Text.Encoding.UTF8.GetByteCount(name) > 60)
        {
            traits.Add("Long");
        }

        if (name.Trim() != name)
        {
            traits.Add("Whitespace");
        }

        if (name.Contains('.'))
        {
            traits.Add("Dot");
        }

        if (name.IndexOfAny(['"', '\'', ']', '`']) >= 0)
        {
            traits.Add("Quote");
        }

        if (name.Any(char.IsSurrogate))
        {
            traits.Add("Surrogate");
        }
        else if (name.Any(c => c > '~'))
        {
            traits.Add("NonAscii");
        }

        if (name.Length > 0 && char.IsDigit(name.Trim()[0]))
        {
            traits.Add("LeadingDigit");
        }

        if (Reserved.Contains(name.Trim()))
        {
            traits.Add("Reserved");
        }

        return traits.Count == 0 ? "Plain" : traits[0];
    }

    private static readonly HashSet<string> Reserved = new(
        ["order", "group", "select", "class", "query", "task"],
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>方言ごとの整数型と文字列型の表記</summary>
    public static (string Int, string Text) TypesFor(string dialect) =>
        dialect switch
        {
            "sqlserver" => ("int", "nvarchar(50)"),
            "postgresql" => ("integer", "varchar(50)"),
            "mysql" => ("int", "varchar(50)"),
            "oracle" => ("NUMBER(10)", "NVARCHAR2(50)"),
            "sqlite" => ("INTEGER", "TEXT"),
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };

    /// <summary>図を組む手 1 つ</summary>
    private abstract record Step;

    /// <summary>テーブルを足す</summary>
    private sealed record AddTable(string Table) : Step;

    /// <summary>列を足す（主キーの列は NOT NULL・ほかは NULL 許容）</summary>
    private sealed record AddColumn(
        string Table,
        string Column,
        string DataType,
        bool PrimaryKey = false
    ) : Step;

    /// <summary>1 列の一意制約を足す（名前が null なら名前の無い制約）</summary>
    private sealed record AddUnique(string Table, string Column, string? Name = null) : Step;

    /// <summary>親の Id を子の列で参照する 1 対多のリレーションを足す（名前が null なら既定名を付ける）</summary>
    private sealed record AddReference(
        string Parent,
        string Child,
        string ChildColumn,
        string? Name = null
    ) : Step;

    /// <summary>
    /// 親 P(Id) と子（Id・P を参照する列・一意制約を持つ列 U）の図を作り、<paramref name="name"/> を <paramref name="role"/> に置く
    /// </summary>
    public static ErDiagram BuildForRole(string dialect, string name, NameRole role) =>
        BuildModel(dialect, RoleSteps(dialect, name, role));

    private static IReadOnlyList<Step> RoleSteps(string dialect, string name, NameRole role)
    {
        var (intType, textType) = TypesFor(dialect);
        var child = role == NameRole.Table ? name : "C";
        var column = role == NameRole.Column ? name : "Ref";

        return
        [
            new AddTable("P"),
            new AddColumn("P", "Id", intType, PrimaryKey: true),
            new AddTable(child),
            new AddColumn(child, "Id", intType, PrimaryKey: true),
            new AddColumn(child, column, intType),
            new AddColumn(child, "U", textType),
            new AddUnique(child, "U", role == NameRole.UniqueConstraint ? name : "UQ_C_U"),
            new AddReference("P", child, column, role == NameRole.ForeignKey ? name : "FK_C_P"),
        ];
    }

    /// <summary>
    /// 長さの上限を確かめる組: 上限の後ろでだけ違う 2 つの名前と、何が上限を超えるか。DB が上限で切り詰めると 2 つが同じ名前になる
    /// </summary>
    public static IReadOnlyList<(string First, string Second, string Shape)> LongPairs { get; } =
    [
        // テーブル名は 63 文字（PostgreSQL の上限内）で、主キーの既定名 PK_{テーブル} が 66 文字＝切り詰めで同じ名前になる
        (new string('b', 62) + "1", new string('b', 62) + "2", "DerivedConstraintName"),
        // テーブル名そのものが 64 文字（PostgreSQL の上限を 1 つ超え）＝切り詰めで同じ名前になる
        (new string('b', 63) + "1", new string('b', 63) + "2", "TableName"),
        // マルチバイトで 22 文字＝66 バイト（文字数は上限内）＝切り詰めで同じ名前になる
        (
            new string(NameFuzz.BaseNames[15][0], 21) + "1",
            new string(NameFuzz.BaseNames[15][0], 21) + "2",
            "MultibyteTableName"
        ),
    ];

    /// <summary>
    /// 既定名・合成名を識別子の上限で縮めさせる形（方言ごとに決まった長い名前・乱数なし）。名前の無い主キー・一意制約・外部キーの
    /// 既定名と、同じ親子の 2 本目の外部キーの既定名と、合成名がほかの制約の名前とぶつかって縮めた後に番号が付く名前を、上限で
    /// 縮めさせる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 表の名前は上限の内に収め、既定名だけが上限を超える長さにする。上限の単位ごとに、縮めた名前の切れ目に端数が出る長さを選ぶ
    /// （PostgreSQL・Oracle は UTF-8 で 3 バイトの文字が予算に収まり切らない・SQL Server は UTF-16 で 2 単位のサロゲートペアが
    /// 予算に収まり切らない＝文字の途中で切ると上限を超えるか対にならないサロゲートになる）。MySQL は文字数で数え、表の名前は
    /// 表のファイル名の上限の内に収め、一意制約の合成名は長い列名で上限を超えさせる（主キーの名前は MySQL では常に PRIMARY）。
    /// SQLite は上限が無く、何も縮めない（DDL を適用できることだけを見る）。
    /// </para>
    /// <para>
    /// <c>Shortened</c> は縮めるはずの「縮める前の名前」で、DDL の往復のテストが上限を超えていることを確かめる（空振りを止める）。
    /// </para>
    /// </remarks>
    /// <param name="dialect">方言の名前</param>
    /// <returns>形の名前・図・縮めるはずの縮める前の名前</returns>
    public static IReadOnlyList<(
        string Shape,
        ErDiagram Diagram,
        IReadOnlyList<string> Shortened
    )> DerivedNameCases(string dialect) =>
        [
            .. DerivedNameSteps(dialect)
                .Select(row => (row.Shape, BuildModel(dialect, row.Steps), row.Shortened)),
        ];

    private static IReadOnlyList<(
        string Shape,
        IReadOnlyList<Step> Steps,
        IReadOnlyList<string> Shortened
    )> DerivedNameSteps(string dialect)
    {
        var (intType, textType) = TypesFor(dialect);
        var (child, parent, column, numbered) = DerivedNames(dialect);
        var uniqueName = $"UQ_{child}_{column}";
        var numberedName = $"UQ_{numbered}_{column}";
        var foreignKeyName = $"FK_{child}_{parent}";

        return
        [
            (
                "DerivedPrimaryAndUnique",
                [
                    new AddTable(child),
                    new AddColumn(child, "Id", intType, PrimaryKey: true),
                    new AddColumn(child, column, textType),
                    new AddUnique(child, column),
                ],
                dialect == "mysql" ? [uniqueName] : [$"PK_{child}", uniqueName]
            ),
            (
                "DerivedForeignKeysOnSamePair",
                [
                    new AddTable(parent),
                    new AddColumn(parent, "Id", intType, PrimaryKey: true),
                    new AddTable(child),
                    new AddColumn(child, "Id", intType, PrimaryKey: true),
                    new AddColumn(child, "A", intType),
                    new AddColumn(child, "B", intType),
                    new AddReference(parent, child, "A"),
                    new AddReference(parent, child, "B"),
                ],
                [foreignKeyName, $"{foreignKeyName}_B"]
            ),
            (
                "DerivedUniqueNumberedAfterShortening",
                [
                    new AddTable(numbered),
                    new AddColumn(numbered, "Id", intType, PrimaryKey: true),
                    new AddColumn(numbered, column, textType),
                    new AddColumn(numbered, "V", textType),
                    // 先に V の一意制約へ、U の一意制約の合成名（縮めた名前）を付けておく＝合成名がぶつかって番号が付く
                    new AddUnique(
                        numbered,
                        "V",
                        IdentifierLengthLimits.ForDbms(dialect).Fit(numberedName)
                    ),
                    new AddUnique(numbered, column),
                ],
                [numberedName, $"{numberedName}_2"]
            ),
        ];
    }

    /// <summary>既定名を縮めさせる形の表・列の名前（子の表・親の表・一意制約の列・番号の形の表）</summary>
    /// <remarks>
    /// 番号の形の表は、一意制約の合成名を縮めた名前がちょうど上限まで埋まる長さにする（端数が残ると、縮めた名前の後ろに番号を
    /// 足す誤りでも上限に収まって見逃す）。
    /// </remarks>
    private static (string Child, string Parent, string Column, string Numbered) DerivedNames(
        string dialect
    )
    {
        var multibyte = NameFuzz.BaseNames[15][0];
        var surrogate = char.ConvertFromUtf32(0x1F600);

        return dialect switch
        {
            // 63 バイト：表は "a"＋3 バイト × 20＝61 バイト。PK_ で 64 バイト＝予算 54 に "PK_a"＋16 文字＝52 バイト（端数 2）。
            // 番号の形の表は "abc"＋20 文字＝63 バイトで、UQ_ の合成名は予算 54 に "UQ_abc"＋16 文字＝54 バイト（端数なし）
            "postgresql" or "sqlite" => (
                "a" + new string(multibyte, 20),
                "b" + new string(multibyte, 20),
                "U",
                "abc" + new string(multibyte, 20)
            ),
            // 128 バイト：表は 3 バイト × 42＝126 バイト。PK_ で 129 バイト＝予算 119 に "PK_"＋38 文字＝117 バイト（端数 2）。
            // 番号の形の表は "ab"＋42 文字＝128 バイトで、UQ_ の合成名は予算 119 に "UQ_ab"＋38 文字＝119 バイト（端数なし）
            "oracle" => (
                new string(multibyte, 42),
                "b" + new string(multibyte, 41),
                "U",
                "ab" + new string(multibyte, 42)
            ),
            // 128 単位：表は "a"＋サロゲートペア × 63＝127 単位。PK_ で 130 単位＝予算 119 に "PK_a"＋57 対＝118 単位（端数 1）。
            // 番号の形の表は子の表と同じ（縮めた合成名は 127 単位で、後ろに番号を足すと上限を超える）
            "sqlserver" => (
                "a" + string.Concat(Enumerable.Repeat(surrogate, 63)),
                "b" + string.Concat(Enumerable.Repeat(surrogate, 63)),
                "U",
                "a" + string.Concat(Enumerable.Repeat(surrogate, 63))
            ),
            // 64 文字（表のファイル名は 251 まで）：表は 31 文字・30 文字、一意制約の列は 40 文字。文字数では端数が出ない
            "mysql" => (
                new string(multibyte, 31),
                "b" + new string(multibyte, 30),
                new string(multibyte, 40),
                new string(multibyte, 31)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, null),
        };
    }

    /// <summary>名前ごとに主キー Id だけを持つテーブルの図を作る</summary>
    public static ErDiagram BuildTables(string dialect, params string[] names) =>
        BuildModel(dialect, TableSteps(dialect, names));

    private static IReadOnlyList<Step> TableSteps(string dialect, IEnumerable<string> names)
    {
        var (intType, _) = TypesFor(dialect);

        return
        [
            .. names.SelectMany(name =>
                (Step[])[new AddTable(name), new AddColumn(name, "Id", intType, PrimaryKey: true)]
            ),
        ];
    }

    /// <summary>
    /// 名前ごとに、その名前のテーブル（Id・その名前の列・U）と、その名前の一意制約を持つ図を作る
    /// </summary>
    /// <returns>
    /// 図・図に入った名前・先に入った名前と同じ名前なので入れなかった名前（1 つの図に同じ名前の表は 2 つ置けない。重複の判定は
    /// 入口の総当たりが見る）。入れなかった名前は、これ以外の理由では出ない
    /// </returns>
    public static (
        ErDiagram Diagram,
        IReadOnlyList<string> Names,
        IReadOnlyList<string> SameAsEarlier
    ) BuildAll(string dialect, IEnumerable<string> names)
    {
        var placed = new List<string>();
        var sameAsEarlier = new List<string>();

        foreach (var name in names)
        {
            (
                placed.Any(earlier => SchemaNames.AreSame(earlier, name)) ? sameAsEarlier : placed
            ).Add(name);
        }

        return (
            BuildModel(dialect, [.. placed.SelectMany(name => NameSteps(dialect, name))]),
            placed,
            sameAsEarlier
        );
    }

    private static IReadOnlyList<Step> NameSteps(string dialect, string name)
    {
        var (intType, textType) = TypesFor(dialect);

        return
        [
            new AddTable(name),
            new AddColumn(name, "Id", intType, PrimaryKey: true),
            new AddColumn(name, name, intType),
            new AddColumn(name, "U", textType),
            new AddUnique(name, "U", name),
        ];
    }

    /// <summary>手の列から図のモデルを直に組む（組めない手は、手を名指しして例外にする）</summary>
    private static ErDiagram BuildModel(string dialect, IReadOnlyList<Step> steps)
    {
        var diagram = new ErDiagram { TargetDbms = dialect };

        foreach (var step in steps)
        {
            switch (step)
            {
                case AddTable add:
                    RequireNew(step, add.Table, diagram.Entities.Select(e => e.TableName));
                    diagram.Entities.Add(new Entity { TableName = add.Table });
                    break;
                case AddColumn add:
                    var owner = Table(diagram, step, add.Table);
                    RequireNew(step, add.Column, owner.Columns.Select(c => c.Name));
                    owner.Columns.Add(
                        new Column
                        {
                            Name = add.Column,
                            DataType = add.DataType,
                            IsPrimaryKey = add.PrimaryKey,
                            IsNullable = !add.PrimaryKey,
                        }
                    );
                    break;
                case AddUnique add:
                    var constrained = Table(diagram, step, add.Table);
                    constrained.UniqueConstraints.Add(
                        new UniqueConstraint
                        {
                            Name = add.Name,
                            ColumnIds = [ColumnOf(constrained, step, add.Column).Id],
                        }
                    );
                    break;
                case AddReference add:
                    var parent = Table(diagram, step, add.Parent);
                    var child = Table(diagram, step, add.Child);
                    var childColumn = ColumnOf(child, step, add.ChildColumn);
                    var relationship = new Relationship
                    {
                        SourceEntityId = parent.Id,
                        TargetEntityId = child.Id,
                        Type = RelationshipType.OneToMany,
                        ColumnPairs = [new(ColumnOf(parent, step, "Id").Id, childColumn.Id)],
                        ConstraintName = add.Name,
                    };
                    diagram.Relationships.Add(relationship);
                    childColumn.IsForeignKey = true;
                    // 名前を省くと、ツールは図の対象 DBMS の上限に収めた既定名を保存する
                    relationship.ConstraintName ??= ConstraintNames.ResolveForeignKeyNamesById(
                        diagram,
                        IdentifierLengthLimits.ForDiagramTarget(dialect)
                    )[relationship.Id];
                    break;
                default:
                    throw new InvalidOperationException($"知らない手: {step}");
            }
        }

        return diagram;
    }

    /// <summary>足す名前が空でなく、同じ置き場にまだ無いことを確かめる</summary>
    private static void RequireNew(Step step, string name, IEnumerable<string> existing)
    {
        if (
            string.IsNullOrWhiteSpace(name)
            || existing.Any(other => SchemaNames.AreSame(other, name))
        )
        {
            throw new InvalidOperationException(
                $"図に組めない手（空の名前か、同じ名前が既にある）: {step}"
            );
        }
    }

    private static Entity Table(ErDiagram diagram, Step step, string name) =>
        diagram.Entities.SingleOrDefault(e => SchemaNames.AreSame(e.TableName, name))
        ?? throw new InvalidOperationException($"図に組めない手（表 {name} が無い）: {step}");

    private static Column ColumnOf(Entity entity, Step step, string name) =>
        entity.Columns.SingleOrDefault(c => SchemaNames.AreSame(c.Name, name))
        ?? throw new InvalidOperationException($"図に組めない手（列 {name} が無い）: {step}");

    /// <summary>直に組んだ図と、MCP のツールで組んだ図を比べた結果</summary>
    /// <param name="Scenes">場面ごとの、名前と、ツールが全部の手を受け付けたか（受け付けた場面だけを比べる）</param>
    /// <param name="CombinedNames">1 つの図に全部入れる名前のうち、ツールが受け付けた名前</param>
    /// <param name="Differences">Id を除いて同じでなかった図（場面と 2 つの図の JSON）</param>
    public sealed record ToolComparison(
        IReadOnlyList<(string Scene, IReadOnlyList<string> Names, bool Accepted)> Scenes,
        IReadOnlyList<string> CombinedNames,
        IReadOnlyList<string> Differences
    );

    /// <summary>
    /// 代表の名前 × 置き場所・長さの組・縮めさせる形・全部の名前を 1 つに入れた図を、直に組んだ図と MCP のツールで組んだ図とで比べる
    /// </summary>
    /// <param name="dialect">方言の名前</param>
    /// <param name="allNames">1 つの図に全部入れる名前（ツールが受け付けた名前だけで比べる）</param>
    public static ToolComparison CompareWithTools(string dialect, IEnumerable<string> allNames)
    {
        var scenes = new List<(string Scene, IReadOnlyList<string> Names, bool Accepted)>();
        var differences = new List<string>();

        foreach (var name in CoverageNames.Concat(Representative))
        {
            foreach (var role in Enum.GetValues<NameRole>())
            {
                Compare($"{role} {NameFuzz.Describe(name)}", RoleSteps(dialect, name, role));
            }
        }

        foreach (var (first, second, shape) in LongPairs)
        {
            Compare(shape, TableSteps(dialect, [first, second]));
        }

        foreach (var (shape, steps, _) in DerivedNameSteps(dialect))
        {
            Compare(shape, steps);
        }

        // 名前ごとに流し、途中で断られた名前は表ごと外して続ける
        var accepted = new List<string>();
        var combined = WithTools(
            dialect,
            exec =>
            {
                foreach (var name in allNames)
                {
                    if (NameSteps(dialect, name).All(exec))
                    {
                        accepted.Add(name);
                    }
                    else if (!accepted.Any(earlier => SchemaNames.AreSame(earlier, name)))
                    {
                        // 表の追加から断られていれば外す表は無い（結果は見ない）
                        exec(new RemoveTable(name));
                    }
                }

                return true;
            }
        )!;
        Record(
            "AllNames",
            BuildModel(dialect, [.. accepted.SelectMany(name => NameSteps(dialect, name))]),
            combined
        );

        return new(scenes, accepted, differences);

        void Compare(string scene, IReadOnlyList<Step> steps)
        {
            var fromTools = WithTools(dialect, steps.All);
            scenes.Add((scene, [.. steps.Select(NewName).OfType<string>()], fromTools is not null));

            if (fromTools is not null)
            {
                Record(scene, BuildModel(dialect, steps), fromTools);
            }
        }

        void Record(string scene, ErDiagram direct, ErDiagram fromTools)
        {
            var (left, right) = (WithoutIds(direct), WithoutIds(fromTools));

            if (left != right)
            {
                differences.Add($"{dialect} {scene}\n--- 直に\n{left}\n--- ツール\n{right}");
            }
        }
    }

    /// <summary>手が図へ入れる名前（名前を入れない手は null）</summary>
    private static string? NewName(Step step) =>
        step switch
        {
            AddTable add => add.Table,
            AddColumn add => add.Column,
            AddUnique add => add.Name,
            AddReference add => add.Name,
            _ => null,
        };

    /// <summary>図の JSON（Id は出てくる順の番号に置き換える＝参照の向きは残る）</summary>
    private static string WithoutIds(ErDiagram diagram)
    {
        var numbers = new Dictionary<string, string>(StringComparer.Ordinal);

        return GuidPattern.Replace(
            JsonSerializer.Serialize(diagram),
            match =>
            {
                if (!numbers.TryGetValue(match.Value, out var number))
                {
                    number = $"#{numbers.Count + 1}";
                    numbers.Add(match.Value, number);
                }

                return number;
            }
        );
    }

    private static readonly Regex GuidPattern = new(
        "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
        RegexOptions.CultureInvariant
    );

    /// <summary>テーブルを外す（途中で断られた名前の後始末。ツールで組む側だけが使う）</summary>
    private sealed record RemoveTable(string Table) : Step;

    /// <summary>手を MCP のツールの名前と引数にする</summary>
    /// <remarks>
    /// 足したテーブル・列を後続のツールで引くときは保存形（前後の空白を除いた名前）で引く（空白つきの名前で引けるかは
    /// 重複の判定の総当たり＝性質 A が見る）。
    /// </remarks>
    private static (string Tool, object Args) ToolCall(Step step) =>
        step switch
        {
            AddTable add => ("add_entity", new { table_name = add.Table }),
            AddColumn add => (
                "add_column",
                new
                {
                    table_name = NameIdentityRule.StoredForm(add.Table),
                    column_name = add.Column,
                    data_type = add.DataType,
                    is_primary_key = add.PrimaryKey,
                    is_nullable = !add.PrimaryKey,
                }
            ),
            AddUnique { Name: null } add => (
                "set_unique_constraint",
                new
                {
                    table_name = NameIdentityRule.StoredForm(add.Table),
                    columns = new[] { add.Column },
                }
            ),
            AddUnique add => (
                "set_unique_constraint",
                new
                {
                    table_name = NameIdentityRule.StoredForm(add.Table),
                    columns = new[] { add.Column },
                    name = add.Name,
                }
            ),
            AddReference { Name: null } add => (
                "add_relationship",
                new
                {
                    source_table = NameIdentityRule.StoredForm(add.Parent),
                    target_table = NameIdentityRule.StoredForm(add.Child),
                    source_columns = new[] { "Id" },
                    target_columns = new[] { add.ChildColumn },
                    relationship_type = "OneToMany",
                }
            ),
            AddReference add => (
                "add_relationship",
                new
                {
                    source_table = NameIdentityRule.StoredForm(add.Parent),
                    target_table = NameIdentityRule.StoredForm(add.Child),
                    source_columns = new[] { "Id" },
                    target_columns = new[] { add.ChildColumn },
                    relationship_type = "OneToMany",
                    constraint_name = add.Name,
                }
            ),
            RemoveTable remove => (
                "remove_entity",
                new { table_name = NameIdentityRule.StoredForm(remove.Table) }
            ),
            _ => throw new InvalidOperationException($"知らない手: {step}"),
        };

    /// <summary>一時ファイルの図に対してツールで手を流し、全部成功したら図を返す（断られた手があれば null）</summary>
    private static ErDiagram? WithTools(string dialect, Func<Func<Step, bool>, bool> body)
    {
        var dir = Path.Combine(
            Path.GetTempPath(),
            "quicker-name-fuzz-diagram-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "diagram.json");

        try
        {
            bool Exec(string tool, object args) =>
                DocumentErDiagramToolHost
                    .Execute(
                        tool,
                        file,
                        JsonSerializer.SerializeToElement(args),
                        QueryTypeTokens.All
                    )
                    .Success;

            Exec(DocumentErDiagramToolHost.CreateDiagramToolName, new { target_dbms = dialect });

            return body(step =>
            {
                var (tool, args) = ToolCall(step);

                return Exec(tool, args);
            })
                ? JsonStorageService.Load(file).Schema
                : null;
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // 後始末の失敗はテストの結果に影響させない
            }
        }
    }
}
