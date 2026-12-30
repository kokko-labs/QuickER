using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.DecimalRanges;

/// <summary>精度とスケールの関係の水準 1 つ</summary>
/// <param name="Name">名前（表と列の名前の先頭にもなる）</param>
/// <param name="Precision">精度</param>
/// <param name="Scale">スケール</param>
/// <param name="Largest">列に入る最大の値（最小は符号を変えたもの）</param>
/// <param name="Beyond">最大より大きく、小数部の桁は収まる最も小さい値（decimal で表せなければ null）</param>
/// <param name="Bound">説明書に書く最大の値</param>
/// <param name="KeyRows">主キーにした表の見本の行数（行ごとに違う値を作れる数）</param>
internal sealed record DecimalRangeLevel(
    string Name,
    int Precision,
    int Scale,
    decimal Largest,
    decimal? Beyond,
    string Bound,
    int KeyRows = 3
)
{
    /// <summary>整数部の桁の違反の文が言う桁数（精度がスケールより小さい列も、整数部は 0 桁）</summary>
    public int IntegralDigits => Math.Max(Precision - Scale, 0);
}

/// <summary>精度とスケールの関係の水準（スケール 0・精度より小さい・等しい・大きい・decimal で表せないほど大きい）</summary>
/// <remarks>
/// <para>
/// PostgreSQL・Oracle・SQLite の列は、スケールが精度より大きい宣言を受ける。<c>numeric(2,4)</c> は、小数点の後ろが 4 桁で、値の
/// ある桁が末尾の 2 桁だけの列（±0.0099）になる。SQL Server と MySQL は宣言そのものを断るので、流さない。
/// </para>
/// <para>値は手で書いた値で、検証・説明書・見本の 3 か所を同じ期待と照らす。</para>
/// </remarks>
internal static class DecimalRangeLevels
{
    /// <summary>水準の全部</summary>
    public static IReadOnlyList<DecimalRangeLevel> All { get; } =
    [
        new("whole", 7, 0, 9999999m, 10000000m, "9999999"),
        new("common", 10, 2, 99999999.99m, 100000000m, "99999999.99"),
        new("equal", 4, 4, 0.9999m, 1m, "0.9999"),
        new("above", 2, 4, 0.0099m, 0.01m, "0.0099"),
        new("single", 1, 3, 0.009m, 0.01m, "0.009"),
        new(
            "finest",
            1,
            28,
            0.0000000000000000000000000009m,
            0.000000000000000000000000001m,
            "0.0000000000000000000000000009"
        ),
        // decimal の小数部は 28 桁までなので、列に入る値のうち表せるのは 0 だけ
        new("vanishing", 1, 29, 0m, 0.0000000000000000000000000001m, "0", KeyRows: 1),
        new("distant", 2, 38, 0m, 0.0000000000000000000000000001m, "0", KeyRows: 1),
    ];

    /// <summary>流す方言と、型の綴り</summary>
    public static IReadOnlyDictionary<string, Func<DecimalRangeLevel, string>> Dialects { get; } =
        new Dictionary<string, Func<DecimalRangeLevel, string>>(StringComparer.Ordinal)
        {
            [DialectNames.PostgreSql] = level => Spell("numeric", level),
            [DialectNames.Oracle] = level => Spell("NUMBER", level),
            [DialectNames.Sqlite] = level => Spell("decimal", level),
        };

    /// <summary>水準ごとの 2 つの表（ふつうの列に持つ表と、主キーに持つ表）の図</summary>
    /// <param name="dialect">方言</param>
    public static ErDiagram Diagram(string dialect)
    {
        var diagram = new ErDiagram { TargetDbms = dialect };

        foreach (var level in All)
        {
            var type = Dialects[dialect](level);
            diagram.Entities.Add(
                new Entity
                {
                    TableName = $"{level.Name}_rows",
                    Columns =
                    {
                        new Column
                        {
                            Name = $"{level.Name}_id",
                            DataType = dialect == DialectNames.Oracle ? "NUMBER(10)" : "integer",
                            IsPrimaryKey = true,
                        },
                        new Column
                        {
                            Name = $"{level.Name}_amount",
                            DataType = type,
                            IsNullable = false,
                        },
                    },
                }
            );
            diagram.Entities.Add(
                new Entity
                {
                    TableName = $"{level.Name}_keys",
                    Columns =
                    {
                        new Column
                        {
                            Name = $"{level.Name}_code",
                            DataType = type,
                            IsPrimaryKey = true,
                        },
                    },
                }
            );
        }

        return diagram;
    }

    private static string Spell(string type, DecimalRangeLevel level) =>
        string.Create(CultureInfo.InvariantCulture, $"{type}({level.Precision},{level.Scale})");
}

/// <summary>精度とスケールを持つ decimal の値オブジェクトの、検証・説明書・見本の範囲を確かめるテストクラス</summary>
public sealed class DecimalRangeTests
{
    private const string Pascal = "Row";

    /// <summary>方言ごとに 1 回だけ作る生成物</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Assembly>> Images = new(
        StringComparer.Ordinal
    );

    /// <summary>水準 × 方言</summary>
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();

        foreach (var level in DecimalRangeLevels.All)
        {
            foreach (var dialect in DecimalRangeLevels.Dialects.Keys)
            {
                cases.Add(level.Name, dialect);
            }
        }

        return cases;
    }

    /// <summary>0・範囲の端・端の外を、値・文字列・入力欄の 3 つの口で値オブジェクトにする</summary>
    /// <param name="name">水準</param>
    /// <param name="dialect">方言</param>
    [Theory(
        DisplayName = "[生成の構成/decimal の範囲] 値オブジェクトは 0 と範囲の端を受け、端の外を整数部の桁の文で断る"
    )]
    [MemberData(nameof(Cases))]
    public void ValueObject_AcceptsExactlyTheRange(string name, string dialect)
    {
        var (level, assembly) = Load(name, dialect);
        var valueObject = ProbeKit.Type(assembly, $"{Title(level)}AmountValue");
        var problems = new List<string>();
        decimal[] inside = [0m, level.Largest, -level.Largest];

        foreach (var value in inside)
        {
            if (Errors(valueObject, "TryCreate", value) is { Count: > 0 } errors)
            {
                problems.Add($"TryCreate({value}) を断った: {string.Join(" / ", errors)}");
            }

            if (Errors(valueObject, "TryCreateFrom", Text(value)) is { Count: > 0 } textErrors)
            {
                problems.Add(
                    $"TryCreateFrom(\"{value}\") を断った: {string.Join(" / ", textErrors)}"
                );
            }

            if (Typed(level, assembly, value) is { Count: > 0 } typed)
            {
                problems.Add($"入力欄の「{value}」を断った: {string.Join(" / ", typed)}");
            }
        }

        if (level.Beyond is { } beyond)
        {
            string[] refusal =
            [
                $"Enter at most {level.IntegralDigits} digits in the integer part.",
            ];

            foreach (var value in (decimal[])[beyond, -beyond])
            {
                Expect($"TryCreate({value})", Errors(valueObject, "TryCreate", value));
                Expect(
                    $"TryCreateFrom(\"{value}\")",
                    Errors(valueObject, "TryCreateFrom", Text(value))
                );
                Expect($"入力欄の「{value}」", Typed(level, assembly, value));
            }

            void Expect(string what, IReadOnlyList<string> errors)
            {
                if (!errors.SequenceEqual(refusal))
                {
                    problems.Add(
                        $"{what} の違反：期待 {string.Join(" / ", refusal)}・実際 {string.Join(" / ", errors)}"
                    );
                }
            }
        }

        string.Join(Environment.NewLine, problems)
            .Should()
            .BeEmpty($"精度 {level.Precision}・スケール {level.Scale}（{dialect}）");
    }

    /// <summary>OpenAPI の変換が説明書へ書く最小と最大</summary>
    /// <param name="name">水準</param>
    /// <param name="dialect">方言</param>
    [Theory(DisplayName = "[生成の構成/decimal の範囲] 説明書の最小と最大は、列に入る範囲の端")]
    [MemberData(nameof(Cases))]
    public void Description_StatesTheRange(string name, string dialect)
    {
        var (level, assembly) = Load(name, dialect);
        var rules = (IDictionary)
            ProbeKit.GetStaticField(
                assembly
                    .GetTypes()
                    .Single(type =>
                        type.GetField("ValueObjects", BindingFlags.NonPublic | BindingFlags.Static)
                            is not null
                    ),
                "ValueObjects"
            );
        var rule = rules[ProbeKit.Type(assembly, $"{Title(level)}AmountValue")]!;

        (ProbeKit.Get(rule, "Minimum"), ProbeKit.Get(rule, "Maximum"))
            .Should()
            .Be(
                (level.Bound == "0" ? "0" : $"-{level.Bound}", level.Bound),
                $"精度 {level.Precision}・スケール {level.Scale}（{dialect}）"
            );
    }

    /// <summary>EF Core のモデルが列に宣言する桁数（図の方言のプロバイダで、接続せずに組む）</summary>
    /// <remarks>
    /// EF Core はスケールが精度より大きい宣言を断らず、書いたとおりの桁数でプロバイダへ渡す。SQLite のプロバイダは decimal を文字で保存する。
    /// </remarks>
    /// <param name="name">水準</param>
    /// <param name="dialect">方言</param>
    [Theory(
        DisplayName = "[生成の構成/decimal の範囲] EF Core のモデルは、図と同じ桁数を列に宣言する"
    )]
    [MemberData(nameof(Cases))]
    public void EfCoreModel_DeclaresTheSameDigits(string name, string dialect)
    {
        var (level, assembly) = Load(name, dialect);
        var contextType = ProbeKit.Type(assembly, "QuickErDbContext");
        var builder = (DbContextOptionsBuilder)
            Activator.CreateInstance(
                typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType)
            )!;
        ColumnRoleRunner.UseProvider(builder, dialect);
        using var context = (DbContext)Activator.CreateInstance(contextType, builder.Options)!;
        var digits = string.Create(
            CultureInfo.InvariantCulture,
            $"({level.Precision},{level.Scale})"
        );
        var expected = dialect switch
        {
            DialectNames.PostgreSql => $"numeric{digits}",
            // プロバイダが NUMBER の別名で書く
            DialectNames.Oracle => $"DECIMAL{digits}",
            _ => "TEXT",
        };

        foreach (
            var (entity, property) in new[]
            {
                ($"{Title(level)}{Pascal}Entity", $"{Title(level)}Amount"),
                ($"{Title(level)}KeyEntity", $"{Title(level)}Code"),
            }
        )
        {
            var column = context
                .Model.FindEntityType(ProbeKit.Type(assembly, entity))!
                .FindProperty(property)!;

            (column.GetPrecision(), column.GetScale(), column.GetColumnType())
                .Should()
                .Be((level.Precision, level.Scale, expected), $"{entity}.{property}（{dialect}）");
        }
    }

    /// <summary>インメモリの見本の行（表ごとにシーダーの 1 段を呼ぶ）</summary>
    /// <param name="name">水準</param>
    /// <param name="dialect">方言</param>
    [Theory(
        DisplayName = "[生成の構成/decimal の範囲] インメモリの見本の値は範囲に収まり、主キーは行ごとに違う"
    )]
    [MemberData(nameof(Cases))]
    public void SampleData_StaysInTheRange(string name, string dialect)
    {
        var (level, assembly) = Load(name, dialect);
        var amounts = Seeded(assembly, $"{Title(level)}{Pascal}Entity", $"{Title(level)}Amount");
        var keys = Seeded(assembly, $"{Title(level)}KeyEntity", $"{Title(level)}Code");

        amounts.Should().HaveCount(3);
        keys.Should().HaveCount(level.KeyRows).And.OnlyHaveUniqueItems();
        amounts
            .Concat(keys)
            .Should()
            .OnlyContain(value => Math.Abs(value) <= level.Largest && value.Scale <= level.Scale);
    }

    private static List<decimal> Seeded(Assembly assembly, string entityName, string property)
    {
        var seeder = ProbeKit.Type(assembly, "InMemorySampleData");
        var entity = ProbeKit.Type(assembly, entityName);
        var store = ProbeKit.Create(seeder.GetMethod("Seed")!.GetParameters()[0].ParameterType);

        try
        {
            ProbeKit.CallStatic(seeder, $"Seed{entityName}", store);
        }
        catch (TargetInvocationException exception)
        {
            throw new InvalidOperationException(
                $"{entityName} の見本を作れない: {exception.InnerException!.Message}",
                exception.InnerException
            );
        }

        return
        [
            .. (
                (IEnumerable)
                    store
                        .GetType()
                        .GetMethod("Snapshot")!
                        .MakeGenericMethod(entity)
                        .Invoke(store, null)!
            )
                .Cast<object>()
                .Select(row => (decimal)ProbeKit.Get(ProbeKit.Get(row, property)!, "Value")!),
        ];
    }

    /// <summary>値オブジェクトの作る口を呼び、違反の文を返す</summary>
    private static IReadOnlyList<string> Errors(Type valueObject, string method, object value)
    {
        var candidates = valueObject
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(candidate => candidate.Name == method && candidate.GetParameters().Length == 3)
            .ToList();
        object?[] arguments = [value, null, null];
        var created = (bool)candidates.Should().ContainSingle().Subject.Invoke(null, arguments)!;
        var errors = (IReadOnlyList<string>)arguments[2]!;
        created.Should().Be(errors.Count == 0, $"{valueObject.Name}.{method}({value})");
        return errors;
    }

    /// <summary>EditModel の入力欄へ打ち、入力の誤りの文を返す</summary>
    private static IReadOnlyList<string> Typed(
        DecimalRangeLevel level,
        Assembly assembly,
        decimal value
    )
    {
        var model = ProbeKit.Create(ProbeKit.Type(assembly, $"{Title(level)}{Pascal}EditModel"));
        var property = $"Binding{Title(level)}Amount";
        ProbeKit.Set(model, property, value.ToString(CultureInfo.CurrentCulture));
        return
        [
            .. ((IEnumerable)ProbeKit.Call(model, "GetErrors", property)!)
                .Cast<object>()
                .Select(error => error.ToString()!),
        ];
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Title(DecimalRangeLevel level) =>
        char.ToUpperInvariant(level.Name[0]) + level.Name[1..];

    private static (DecimalRangeLevel Level, Assembly Assembly) Load(string name, string dialect) =>
        (
            DecimalRangeLevels.All.Single(level => level.Name == name),
            Images.GetOrAdd(dialect, key => new Lazy<Assembly>(() => Build(key))).Value
        );

    private static Assembly Build(string dialect)
    {
        var result = CodegenRunner.Generate(
            DecimalRangeLevels.Diagram(dialect),
            dialect,
            new CodeGenerationOptions
            {
                RootNamespace = CodegenRunner.RootNamespace,
                GenerateValueObjects = true,
                GenerateEditModels = true,
                GenerateMappers = true,
                GenerateRepositories = true,
                GenerateEfCoreRepositories = true,
                RepositoryDialects = [DialectNames.Sqlite],
                GenerateInMemoryRepositories = true,
                GenerateRemoteContracts = true,
                GenerateRemoteServices = true,
                GenerateOpenApi = true,
            }
        );
        result
            .Diagnostics.Where(diagnostic =>
                diagnostic.Severity == GenerationDiagnosticSeverity.Error
            )
            .Select(diagnostic => diagnostic.Message)
            .Should()
            .BeEmpty(dialect);
        return Probes.Load(Probes.CreateCompilation(result, []));
    }
}
