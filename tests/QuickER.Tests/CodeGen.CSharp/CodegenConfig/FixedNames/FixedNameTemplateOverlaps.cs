using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>図から決まるメンバーと、図から決まる型が、同じ名前になる組み合わせ 1 つ</summary>
/// <param name="Member">列から決まるメンバーの型紙</param>
/// <param name="Type">式の中に単純名で書く型の型紙</param>
/// <param name="MemberStem">メンバーを作る列の名前（識別子）</param>
/// <param name="TypeStem">型を作る表か列の名前（識別子）</param>
internal sealed record FixedNameTemplateOverlap(
    string Member,
    string Type,
    string MemberStem,
    string TypeStem
)
{
    /// <summary>組み合わせの Id</summary>
    public string Id => $"{Member}={Type}";
}

/// <summary>
/// 図から決まる型を、図から決まるメンバーが隠す形（表 <c>bindings</c> の列 <c>entity</c> は、入力欄 <c>BindingEntity</c> が表の
/// エンティティの型を隠す）
/// </summary>
/// <remarks>
/// <para>
/// 名簿の名前の総当たり（<see cref="FixedNameGrid"/>）は、図のどの名前にも依らない型だけを試す。ここは、メンバーの型紙と型の型紙が
/// 同じ識別子を作る組み合わせを計算で全部出し、その名前の表と列を置いた図を流す。型紙が増えれば組み合わせも増える。
/// </para>
/// <para>
/// 表は <see cref="FixedNameContext.AddHolder"/> で作るので、列の型の全部（PostgreSQL の図では、EditModel に入力欄が無い配列と
/// <c>inet</c> の列も）・自己参照・一意制約を持つ。
/// </para>
/// </remarks>
internal static class FixedNameTemplateOverlaps
{
    private const string Stem = "Zringed";

    /// <summary>式の中に単純名で書く、図から決まる型の型紙</summary>
    public static IReadOnlyList<string> Types { get; } =
    [FixedNameHiding.EntityType, FixedNameHiding.ValueObjectType];

    /// <summary>組み合わせの全部</summary>
    public static IReadOnlyList<FixedNameTemplateOverlap> All { get; } =
    [
        .. from member in FixedNameLevels.ColumnTemplates.Except(Types).Prepend("{0}")
        from type in Types
        let overlap = Solve(member, type)
        where overlap is not null
        select overlap,
    ];

    /// <summary>2 つの型紙が同じ識別子を作る語幹の組（作れなければ null）</summary>
    private static FixedNameTemplateOverlap? Solve(string member, string type)
    {
        var (memberHead, memberTail) = Split(member);
        var (typeHead, typeTail) = Split(type);

        // 長いほうの前置きと後置きを持つ識別子だけが、両方の型紙に当てはまる
        var name =
            (memberHead.Length >= typeHead.Length ? memberHead : typeHead)
            + Stem
            + (memberTail.Length >= typeTail.Length ? memberTail : typeTail);

        return
            FixedNameLevels.StemOf(name, member) is { } memberStem
            && FixedNameLevels.StemOf(name, type) is { } typeStem
            ? new(member, type, memberStem, typeStem)
            : null;
    }

    private static (string Head, string Tail) Split(string template)
    {
        var at = template.IndexOf("{0}", StringComparison.Ordinal);
        return (template[..at], template[(at + 3)..]);
    }

    /// <summary>組み合わせを置いた図</summary>
    /// <param name="overlap">組み合わせ</param>
    /// <param name="isNeighbor">メンバーを作る列を、型を作る表でなく、その表と親子の両方の関係を持つ別の表に置くか</param>
    /// <param name="dialect">方言</param>
    public static ErDiagram Diagram(
        FixedNameTemplateOverlap overlap,
        bool isNeighbor,
        string dialect
    )
    {
        var diagram = FixedNameContext.Create(dialect);
        var hasTypeTable = overlap.Type == FixedNameHiding.EntityType;
        var typed = FixedNameContext.AddHolder(
            diagram,
            hasTypeTable ? FixedNameLevels.Snake(overlap.TypeStem) : "zringer"
        );
        var text = FixedNameContext.TypeText(dialect, "string");

        if (!hasTypeTable)
        {
            FixedNameContext.AddColumn(typed, FixedNameLevels.Snake(overlap.TypeStem), text);
        }

        var holder = typed;

        if (isNeighbor)
        {
            holder = FixedNameContext.AddHolder(diagram, "zneighbor");
            Relate(typed, holder, "zupper");
            Relate(holder, typed, "zlower");
        }

        FixedNameContext.AddColumn(holder, FixedNameLevels.Snake(overlap.MemberStem), text);
        return diagram;

        void Relate(Entity parent, Entity child, string link) =>
            FixedNameContext.Relate(
                diagram,
                parent,
                parent.Columns[0],
                child,
                FixedNameContext.AddColumn(child, link, "int", isNullable: true),
                RelationshipType.OneToMany
            );
    }
}

/// <summary>図から決まるメンバーが、図から決まる型を隠す形を流すテストクラス</summary>
public sealed class FixedNameTemplateOverlapTests
{
    /// <summary>構成 × 組み合わせ × 列の置き場所</summary>
    public static TheoryData<string, string, bool> Cases()
    {
        var cases = new TheoryData<string, string, bool>();

        foreach (var config in FixedNameConfig.All.Concat(FixedNameLayouts.Configs))
        {
            foreach (var overlap in FixedNameTemplateOverlaps.All)
            {
                cases.Add(config.Name, overlap.Id, false);

                if (overlap.Type == FixedNameHiding.EntityType)
                {
                    cases.Add(config.Name, overlap.Id, true);
                }
            }
        }

        return cases;
    }

    /// <summary>組み合わせを計算が全部出すこと（計算が空になると、下の行が 0 件で緑になる）</summary>
    [Fact(DisplayName = "[生成の構成/名前] メンバーと型の型紙の重なりは、入力欄と列の名前の 4 組")]
    public void Overlaps_AreComputed() =>
        FixedNameTemplateOverlaps
            .All.Select(overlap => overlap.Id)
            .Should()
            .BeEquivalentTo([
                "{0}={0}Entity",
                "{0}={0}Value",
                "Binding{0}={0}Entity",
                "Binding{0}={0}Value",
            ]);

    /// <summary>式の中に単純名で書く、図から決まる型の型紙の全部を流していること</summary>
    [Fact(
        DisplayName = "[生成の構成/名前] 隠しうる型の一覧の、図から決まる型は、どれも重なりを流す"
    )]
    public void Types_MatchTheHideableList() =>
        FixedNameTemplateOverlaps
            .Types.Should()
            .BeEquivalentTo(FixedNameHidingTests.HideableTemplates);

    /// <summary>図を生成してコンパイルする</summary>
    /// <remarks>
    /// 表 <c>zringed</c> の列 <c>zringed_entity</c> だけは断る。エンティティのクラスに、クラスと同じ名前のメンバーは置けない。
    /// </remarks>
    /// <param name="configName">構成</param>
    /// <param name="overlapId">組み合わせ</param>
    /// <param name="isNeighbor">列を隣の表に置くか</param>
    [Theory(
        DisplayName = "[生成の構成/名前] 図から決まる型と同じ名前のメンバーがあっても、警告 0 でコンパイルが通る（クラスと同じ名前の列だけを断る）"
    )]
    [MemberData(nameof(Cases))]
    public void Overlap_Compiles(string configName, string overlapId, bool isNeighbor)
    {
        var config = FixedNameConfig
            .All.Concat(FixedNameLayouts.Configs)
            .Single(candidate => candidate.Name == configName);
        var overlap = FixedNameTemplateOverlaps.All.Single(candidate => candidate.Id == overlapId);
        var result = CodegenRunner.Generate(
            FixedNameTemplateOverlaps.Diagram(overlap, isNeighbor, config.Dialect),
            config.Dialect,
            FixedNameGrid.Options(config)
        );
        var isRefused =
            overlap is { Member: "{0}", Type: FixedNameHiding.EntityType } && !isNeighbor;

        if (isRefused)
        {
            result
                .Diagnostics.Select(DiagnosticMatcher.Identify)
                .Where(diagnostic => diagnostic.Severity == GenerationDiagnosticSeverity.Error)
                .Select(diagnostic => diagnostic.Key)
                .Distinct()
                .Should()
                .Equal(nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision));
            return;
        }

        FixedNameRunner.CompileProblem(result).Should().BeNull();
    }
}
