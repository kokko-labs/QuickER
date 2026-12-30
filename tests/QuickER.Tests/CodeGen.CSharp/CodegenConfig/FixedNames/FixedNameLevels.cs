using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using QuickER.CodeGen.CSharp;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>名前の集まり（どこから集めた名前か）</summary>
internal enum FixedNameGroup
{
    /// <summary>生成器のメンバー名の名簿（<see cref="GeneratedFixedMemberNames"/>）</summary>
    FixedMember,

    /// <summary>EF Core の <see cref="DbContext"/>（object まで）が宣言し、派生クラスから見えるメンバー（反射で集める）</summary>
    DbContextMember,

    /// <summary>ランタイムのパッケージが宣言する型（<see cref="GeneratedFixedTypeNames.Runtime"/>）</summary>
    RuntimeType,

    /// <summary>図に依らず生成物が宣言する型（<see cref="GeneratedFixedTypeNames.FixedGenerated"/>）</summary>
    GeneratedType,

    /// <summary>生成コードが単純名で参照する外部の型（<see cref="GeneratedFixedTypeNames.External"/>）</summary>
    ExternalType,

    /// <summary>図のほかの表・列から決まる名前（<see cref="FixedNameContext"/> の表と列に、派生名の型紙を当てたもの）</summary>
    FromDiagram,

    /// <summary>名簿に無い、C# と SQLite が特別に読む綴り（文脈キーワード・名前空間の先頭・record の Clone・rowid の別名）</summary>
    Special,
}

/// <summary>置く名前 1 つ</summary>
/// <param name="Identifier">生成物に現れてほしい識別子</param>
/// <param name="Group">名前の集まり（複数に入る名前は、列挙の先の集まりに数える）</param>
/// <param name="RawText">図に書く綴り（null なら識別子から作る。識別子にならない綴りを置くときに使う）</param>
internal sealed record FixedName(string Identifier, FixedNameGroup Group, string? RawText = null);

/// <summary>名前の水準（名簿と反射から集める）と、派生名の型紙</summary>
/// <remarks>
/// <para>
/// 名簿に名前が増えれば、ここも増える。増えた名前が断られれば断る組の宣言に無いので赤、コンパイルできなければ赤になる。
/// </para>
/// <para>
/// 出どころごとに、名前そのもののほかに、型紙に当てはまる名前の語幹も置く（名簿の <c>SqlParameterValue</c> は、値オブジェクトの型紙
/// <c>{0}Value</c> から列 <c>sql_parameter</c> になる）。型紙が実際の生成物と一致することは
/// <c>FixedNameGridTests.Templates_MatchOutput</c> が確かめる。
/// </para>
/// </remarks>
internal static partial class FixedNameLevels
{
    /// <summary>列 1 本から決まる識別子の型紙（{0} は列のプロパティ名。列のプロパティ名そのものは含めない）</summary>
    public static IReadOnlyList<string> ColumnTemplates { get; } =
    ["{0}Value", "Binding{0}", "On{0}Changing", "On{0}Changed"];

    /// <summary>表 1 つから決まる識別子の型紙（{0} は表の単数形）</summary>
    public static IReadOnlyList<string> TableTemplates { get; } =
    [
        "{0}Entity",
        "{0}EditModel",
        "{0}Mapper",
        "I{0}Columns",
        "I{0}Repository",
        "{0}Repository",
        "I{0}RemoteRepository",
        "Http{0}RemoteRepository",
        "InMemory{0}Repository",
        "EfCore{0}Repository",
        "{0}RepositoryBinaryStreamExtensions",
        "{0}UniquenessConstraints",
        "{0}ReferenceChecks",
    ];

    /// <summary>record が合成するメンバーと、record に置けないメンバー（object から継ぐものを除く）</summary>
    public static IReadOnlyList<string> RecordMembers { get; } =
    ["Clone", "Deconstruct", "EqualityContract", "PrintMembers"];

    private static readonly Lazy<IReadOnlyList<FixedName>> AllNames = new(Collect);

    /// <summary>名前の全部（重複なし）</summary>
    public static IReadOnlyList<FixedName> Names => AllNames.Value;

    /// <summary>識別子を、名前の変換器が同じ識別子へ戻す綴り（大文字ごとに語を分けた小文字）にする</summary>
    /// <param name="identifier">先頭が大文字の識別子</param>
    public static string Snake(string identifier)
    {
        var builder = new StringBuilder();

        foreach (var letter in identifier)
        {
            if (char.IsUpper(letter) && builder.Length > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(letter));
        }

        return builder.ToString();
    }

    /// <summary>型紙に当てはまる名前の語幹（当てはまらなければ null）</summary>
    /// <param name="identifier">識別子</param>
    /// <param name="template">型紙</param>
    public static string? StemOf(string identifier, string template)
    {
        var at = template.IndexOf("{0}", StringComparison.Ordinal);
        var (head, tail) = (template[..at], template[(at + 3)..]);

        if (
            identifier.Length <= head.Length + tail.Length
            || !identifier.StartsWith(head, StringComparison.Ordinal)
            || !identifier.EndsWith(tail, StringComparison.Ordinal)
        )
        {
            return null;
        }

        var stem = identifier[head.Length..^tail.Length];
        return IsPascal(stem) ? stem : null;
    }

    /// <summary>名前の変換器が作れる識別子か（先頭が大文字の英数字だけ）</summary>
    /// <param name="identifier">識別子</param>
    public static bool IsPascal(string identifier) => PascalPattern().IsMatch(identifier);

    private static List<FixedName> Collect()
    {
        const BindingFlags Members =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.FlattenHierarchy;
        var dbContext = typeof(DbContext)
            .GetMembers(Members)
            .Where(member =>
                member switch
                {
                    MethodBase method => method is MethodInfo
                        && !method.IsSpecialName
                        && (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly),
                    PropertyInfo property => property
                        .GetAccessors(nonPublic: true)
                        .Any(accessor => accessor.IsPublic || accessor.IsFamily),
                    EventInfo => true,
                    _ => false,
                }
            )
            .Select(member => member.Name);
        var fixedMembers = GeneratedFixedMemberNames
            .EntityAndEditModelMembers.Concat(GeneratedFixedMemberNames.SyncTablesFixed)
            .Concat(GeneratedFixedMemberNames.SyncTablesInherited)
            // 先頭が _ の名前は、列とナビゲーションの内部のフィールド（_ と小文字で始まる）から作る
            .Select(name => name[0] == '_' ? char.ToUpperInvariant(name[1]) + name[2..] : name);

        return
        [
            .. new[]
            {
                (FixedNameGroup.FixedMember, fixedMembers),
                (FixedNameGroup.DbContextMember, dbContext),
                (FixedNameGroup.RuntimeType, GeneratedFixedTypeNames.Runtime),
                (FixedNameGroup.GeneratedType, GeneratedFixedTypeNames.FixedGenerated),
                (FixedNameGroup.ExternalType, GeneratedFixedTypeNames.External),
                (FixedNameGroup.FromDiagram, FixedNameContext.DerivedIdentifiers),
            }
                .SelectMany(group =>
                    group
                        .Item2.Where(IsPascal)
                        .Order(StringComparer.Ordinal)
                        .Select(name => new FixedName(name, group.Item1))
                )
                .Concat(FixedNameContext.NearTables)
                .Concat(FixedNameContext.NearColumns)
                .Concat(Specials())
                .DistinctBy(name => (name.Identifier, name.RawText)),
        ];
    }

    /// <summary>名簿に無い特別な綴り（識別子で置けるものは識別子で、そうでないものは綴りで持つ）</summary>
    private static IEnumerable<FixedName> Specials()
    {
        // 名前空間の先頭の語（using と完全修飾の名前が読む）と、record のメンバー（リモートの要求はパラメータを並べた record）
        foreach (
            var name in new[] { "System", "Microsoft", "QuickER", "Sample", "Domain" }
                .Concat(RecordMembers)
                // 生成コードが修飾して書く型（単純名で書くと、列 json・media_type_header の値オブジェクトと結果型が隠す）
                .Concat(["Json", "JsonValue", "MediaTypeHeader", "MediaTypeHeaderValue"])
                // 生成器が決まった語で作る名前空間のうち、射影の結果型を宣言する名前空間の中に並ぶ語（FixedNameContractNamespaceTests）
                .Concat(FixedNameRefusals.ContractNamespaceWords)
                // 表にすると、末尾の Entity を外した Repository の基本名が空になる
                .Append("Entity")
        )
        {
            yield return new FixedName(name, FixedNameGroup.Special);
        }

        // 表にすると、ランタイムの総称型と同じ名前の Repository になる綴りに _entity を付けたもの（_entity の無い綴りは名簿の語幹から作る）
        foreach (
            var stem in new[]
            {
                "EfCore",
                "HttpRemote",
                "I",
                "IRemote",
                "InMemory",
                "Remote",
                "SqlServer",
                "Sqlite",
            }
        )
        {
            yield return new FixedName(stem + "Entity", FixedNameGroup.Special);
        }

        // SQLite の rowid の別名
        foreach (var text in new[] { "rowid", "oid", "_rowid_" })
        {
            yield return new FixedName(text, FixedNameGroup.Special, text);
        }

        // C# の文脈キーワードと、構文の上はキーワードでないのに特別に読まれる綴り
        foreach (
            var text in SyntaxFacts
                .GetContextualKeywordKinds()
                .Select(SyntaxFacts.GetText)
                .Concat(["_", "notnull", "unmanaged", "dynamic", "nint", "nuint", "var"])
                .Where(text => text.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
        )
        {
            yield return new FixedName(text, FixedNameGroup.Special, text);
        }
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex PascalPattern();
}
