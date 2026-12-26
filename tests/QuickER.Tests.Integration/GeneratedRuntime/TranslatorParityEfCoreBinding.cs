using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.SqlServer;
using QuickER.Tests.CodeGen.CSharp;
using QuickER.Tests.GeneratedTranslatorParityEfCoreFixture;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 述語の表（<see cref="TranslatorParityPredicateRows"/>）を流す EF Core 版の生成物：エンティティとリポジトリの型を名前で引き、
/// リポジトリを反射で呼ぶ（生成物は名前空間ごとに別の型になり、基底から名指しできないため）
/// </summary>
/// <remarks>
/// チェックイン済みのフィクスチャ（<see cref="CheckedIn"/>＝SQL Server 方言で生成）と、方言切替で写した図から実行時に生成した物
/// （<see cref="TranslatorParityEfCoreGenerated"/>）の両方を同じ形で扱う。値オブジェクトの列の行は、値オブジェクトありで生成した物
/// （チェックイン済みの <see cref="CheckedInValueObjects"/> と <see cref="TranslatorParityEfCoreGenerated.Generated.ValueObjects"/>）を同じ形で扱う。
/// </remarks>
public sealed class TranslatorParityEfCoreBinding(Assembly assembly, string ns)
{
    /// <summary>チェックイン済みの固定フィクスチャ（<see cref="TranslatorParityEfCoreFixtureDefinition"/>）</summary>
    public static TranslatorParityEfCoreBinding CheckedIn { get; } =
        new(typeof(ProbeEntity).Assembly, TranslatorParityEfCoreFixtureDefinition.NamespaceName);

    /// <summary>
    /// チェックイン済みの値オブジェクトの固定フィクスチャ（<see cref="GeneratedTranslatorParityEfCoreVoFixture.TranslatorParityEfCoreVoFixtureDefinition"/>。値オブジェクトの列の行が使う）
    /// </summary>
    public static TranslatorParityEfCoreBinding CheckedInValueObjects { get; } =
        new(
            typeof(GeneratedTranslatorParityEfCoreVoFixture.ProbeEntity).Assembly,
            GeneratedTranslatorParityEfCoreVoFixture
                .TranslatorParityEfCoreVoFixtureDefinition
                .NamespaceName
        );

    /// <summary>生成物の名前空間の型を名前で引く</summary>
    public Type Type(string name) =>
        assembly.GetType($"{ns}.{name}")
        ?? throw new InvalidOperationException($"生成物に型 {ns}.{name} が無い");

    /// <summary>生成の DI の登録（<c>AddGeneratedEfCoreRepositories</c>）でリポジトリを登録したコンテナを作る</summary>
    public ServiceProvider CreateProvider(Action<DbContextOptionsBuilder> configure)
    {
        var register = Type("GeneratedEfCoreRepositoryServiceCollectionExtensions")
            .GetMethod("AddGeneratedEfCoreRepositories")!;
        var services = new ServiceCollection();
        register.Invoke(null, [services, configure]);

        return services.BuildServiceProvider();
    }

    /// <summary>エンティティを 1 件入れる（<c>InsertAsync</c>）</summary>
    public static async Task InsertAsync(object repository, object entity, CancellationToken ct)
    {
        var insert = RepositoryMethods(repository)
            .First(m =>
                m.Name == "InsertAsync"
                && m.GetParameters() is [var first, var second]
                && first.ParameterType == entity.GetType()
                && second.ParameterType == typeof(CancellationToken)
            );
        await (Task)insert.Invoke(repository, [entity, ct])!;
    }

    /// <summary><c>Query()</c> に述語を（null なら当てずに）掛けて全行を読む</summary>
    public static async Task<List<object>> QueryAsync(
        object repository,
        LambdaExpression? predicate,
        CancellationToken ct
    )
    {
        var query = RepositoryMethods(repository)
            .First(m => m.Name == "Query" && m.GetParameters().Length == 0)
            .Invoke(repository, [])!;

        if (predicate is not null)
        {
            query = query
                .GetType()
                .GetMethod("Where", [predicate.GetType()])!
                .Invoke(query, [predicate])!;
        }

        var task = (Task)
            query
                .GetType()
                .GetMethod("ToListAsync", [typeof(CancellationToken)])!
                .Invoke(query, [ct])!;
        await task;

        return ((IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!)
            .Cast<object>()
            .ToList();
    }

    /// <summary>
    /// <c>Query()</c> に述語を掛け、キーで並べ（<paramref name="descending"/> なら降順）、同じキーの行を主キーの昇順に並べて返す
    /// （主キーのプロパティは probes の <c>ProbeId</c>）
    /// </summary>
    public static async Task<List<object>> QueryOrderedAsync(
        object repository,
        LambdaExpression predicate,
        LambdaExpression key,
        bool descending,
        CancellationToken ct,
        bool include = false,
        int? take = null,
        int? skip = null,
        LambdaExpression? thenKey = null,
        bool first = false
    )
    {
        var query = RepositoryMethods(repository)
            .First(m => m.Name == "Query" && m.GetParameters().Length == 0)
            .Invoke(repository, [])!;
        query = query
            .GetType()
            .GetMethod("Where", [predicate.GetType()])!
            .Invoke(query, [predicate])!;
        query = query
            .GetType()
            .GetMethod(descending ? "OrderByDescending" : "OrderBy", [key.GetType()])!
            .Invoke(query, [key])!;

        if (thenKey is not null)
        {
            query = query
                .GetType()
                .GetMethod("OrderBy", [thenKey.GetType()])!
                .Invoke(query, [thenKey])!;
        }

        var parameter = Expression.Parameter(key.Parameters[0].Type, "p");

        // 子の probe_notes を Include する（コレクションの Include<TElement>(Expression<Func<TEntity, ICollection<TElement>>>)。続く OrderBy が
        // 元の問い合わせへ戻す）
        if (include)
        {
            var navigation = Expression.Property(parameter, "ProbeNotes");
            var element = navigation.Type.GetGenericArguments()[0];
            var selector = Expression.Lambda(
                typeof(Func<,>).MakeGenericType(
                    parameter.Type,
                    typeof(ICollection<>).MakeGenericType(element)
                ),
                navigation,
                parameter
            );
            query = query
                .GetType()
                .GetMethods()
                .Single(m =>
                    m.Name == "Include"
                    && m.IsGenericMethodDefinition
                    && m.GetParameters()[0]
                        .ParameterType.GetGenericArguments()[0]
                        .GetGenericArguments()[1]
                        is { IsGenericType: true } navigationType
                    && navigationType.GetGenericTypeDefinition() == typeof(ICollection<>)
                )
                .MakeGenericMethod(element)
                .Invoke(query, [selector])!;
        }

        var byKey = Expression.Lambda(
            Expression.Convert(Expression.Property(parameter, "ProbeId"), typeof(object)),
            parameter
        );
        query = query.GetType().GetMethod("OrderBy", [byKey.GetType()])!.Invoke(query, [byKey])!;

        if (take is { } count)
        {
            query = query.GetType().GetMethod("Take", [typeof(int)])!.Invoke(query, [count])!;
        }

        if (skip is { } skipped)
        {
            query = query.GetType().GetMethod("Skip", [typeof(int)])!.Invoke(query, [skipped])!;
        }

        // FirstOrDefaultAsync は先頭の 1 行（無ければ空）
        if (first)
        {
            var firstTask = (Task)
                query
                    .GetType()
                    .GetMethod("FirstOrDefaultAsync", [typeof(CancellationToken)])!
                    .Invoke(query, [ct])!;
            await firstTask;

            return firstTask.GetType().GetProperty("Result")!.GetValue(firstTask) is { } row
                ? [row]
                : [];
        }

        var task = (Task)
            query
                .GetType()
                .GetMethod("ToListAsync", [typeof(CancellationToken)])!
                .Invoke(query, [ct])!;
        await task;

        return ((IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!)
            .Cast<object>()
            .ToList();
    }

    /// <summary><c>Query()</c> に述語を掛けて一括削除する（<c>ExecuteDeleteAsync</c>・cascadeDelete なし）</summary>
    public static async Task<int> ExecuteDeleteAsync(
        object repository,
        LambdaExpression predicate,
        CancellationToken ct
    )
    {
        var query = RepositoryMethods(repository)
            .First(m => m.Name == "Query" && m.GetParameters().Length == 0)
            .Invoke(repository, [])!;
        query = query
            .GetType()
            .GetMethod("Where", [predicate.GetType()])!
            .Invoke(query, [predicate])!;

        return await (Task<int>)
            query
                .GetType()
                .GetMethod("ExecuteDeleteAsync", [typeof(bool), typeof(CancellationToken)])!
                .Invoke(query, [false, ct])!;
    }

    /// <summary>
    /// 生成の DbContext（<c>QuickErDbContext</c>）に書く ExecuteUpdate を流す（SET は <paramref name="column"/> を自分自身へ代入して値を変えず、
    /// WHERE が当てた行の数を返す）
    /// </summary>
    public Task<int> ExecuteUpdateAsync(
        IServiceProvider provider,
        Type entityType,
        LambdaExpression predicate,
        string column,
        CancellationToken ct
    ) =>
        (Task<int>)
            typeof(TranslatorParityEfCoreBinding)
                .GetMethod(
                    nameof(ExecuteUpdateCoreAsync),
                    BindingFlags.NonPublic | BindingFlags.Static
                )!
                .MakeGenericMethod(entityType, entityType.GetProperty(column)!.PropertyType)
                .Invoke(null, [provider, Type("QuickErDbContext"), predicate, column, ct])!;

    private static async Task<int> ExecuteUpdateCoreAsync<TRow, TColumn>(
        IServiceProvider provider,
        Type contextType,
        LambdaExpression predicate,
        string column,
        CancellationToken ct
    )
        where TRow : class
    {
        var factoryType = typeof(IDbContextFactory<>).MakeGenericType(contextType);
        var factory = provider.GetRequiredService(factoryType);
        await using var context = (DbContext)
            factoryType
                .GetMethod(nameof(IDbContextFactory<DbContext>.CreateDbContext))!
                .Invoke(factory, [])!;
        var row = Expression.Parameter(typeof(TRow), "row");
        var property = Expression.Lambda<Func<TRow, TColumn>>(
            Expression.Property(row, column),
            row
        );

        return await context
            .Set<TRow>()
            .Where((Expression<Func<TRow, bool>>)predicate)
            .ExecuteUpdateAsync(setters => setters.SetProperty(property, property), ct);
    }

    private static IEnumerable<MethodInfo> RepositoryMethods(object repository) =>
        repository
            .GetType()
            .GetInterfaces()
            .SelectMany(i => i.GetMethods())
            .Concat(repository.GetType().GetMethods());
}

/// <summary>
/// 述語の表の図（<see cref="TranslatorParityEfCoreFixtureDefinition.Build"/>）を方言切替（<see cref="DiagramTypeConverter"/>）で
/// 方言へ写し、その方言の型マッパーで EF Core 版 Repository 単独へ生成・コンパイルした物（方言ごとにプロセスで 1 回）
/// </summary>
/// <remarks>
/// <para>
/// 利用者が方言を切り替えて生成したときに受け取るコードそのものを流すため、チェックイン済みのフィクスチャ（SQL Server 方言）を
/// 使い回さない。PostgreSQL は日時の列に <c>HasColumnType</c> が付き、MySQL は <c>at_offset</c> が DateTime になるなど、
/// 生成の Fluent と CLR の型が方言で変わる。
/// </para>
/// <para>
/// 図から外すもの：rowversion の表 <c>versioned_tags</c>（どの方言にも写せず、述語の表のどの行も使わない）と、
/// 方言切替が写せない列（Oracle の <c>clock</c>＝Oracle の型マッパーに TimeSpan に写す型が無い）。外した列を参照する行は、
/// 派生が <see cref="TranslatorParityEfCoreRuntimeTestsBase.NotApplicable"/> に宣言する。
/// </para>
/// <para>
/// 生成とコンパイルはテストの実行時に今のテンプレートと型マッパーで行うので、どちらを変えても同じコミットで表が流れる
/// （チェックイン済みのフィクスチャの再生成を待たない）。
/// </para>
/// <para>
/// 値オブジェクトの列の行のために、同じ写した図の probes と probe_notes だけを値オブジェクトありで生成した物も作る
/// （<see cref="Generated.ValueObjects"/>。オプションは値オブジェクトの固定フィクスチャと同じ。手書きの部分クラスは固定フィクスチャのものを
/// 名前空間だけ替えて一緒にコンパイルする）。
/// </para>
/// </remarks>
public static class TranslatorParityEfCoreGenerated
{
    /// <summary>方言ごとの生成物</summary>
    /// <param name="Binding">型とリポジトリの引き方</param>
    /// <param name="Ddl">写した図の、その方言の DDL</param>
    /// <param name="DroppedColumns">方言切替が写せず外した列（表.列）</param>
    /// <param name="ValueObjects">同じ写した図の probes と probe_notes を値オブジェクトありで生成した物の型とリポジトリの引き方</param>
    public sealed record Generated(
        TranslatorParityEfCoreBinding Binding,
        string Ddl,
        IReadOnlyList<string> DroppedColumns,
        TranslatorParityEfCoreBinding ValueObjects
    );

    private static readonly ConcurrentDictionary<string, Lazy<Generated>> Cache = new(
        StringComparer.Ordinal
    );

    /// <summary>方言の生成物（初回だけ生成・コンパイルする）</summary>
    /// <param name="dbms">PostgreSQL・MySQL・Oracle のどれか（<see cref="DialectNames"/>）</param>
    public static Generated For(string dbms) =>
        Cache.GetOrAdd(dbms, key => new Lazy<Generated>(() => Build(key))).Value;

    private static Generated Build(string dbms)
    {
        var (provider, ddl) = dbms switch
        {
            DialectNames.PostgreSql => (
                (IDatabaseProvider)new PostgreSqlProvider(),
                (Func<ErDiagram, string>)(d => new PostgreSqlDdlGenerator().Build(d))
            ),
            DialectNames.MySql => (new MySqlProvider(), d => new MySqlDdlGenerator().Build(d)),
            DialectNames.Oracle => (new OracleProvider(), d => new OracleDdlGenerator().Build(d)),
            _ => throw new ArgumentOutOfRangeException(nameof(dbms), dbms, "写す先の方言ではない"),
        };

        var diagram = TranslatorParityEfCoreFixtureDefinition.Build();
        diagram.Entities.Remove(diagram.Entities.Single(e => e.TableName == "versioned_tags"));
        var plan = DiagramTypeConverter.CreatePlan(
            diagram,
            new SqlServerProvider().TypeCatalog,
            provider.TypeCatalog
        );
        DiagramTypeConverter.Apply(diagram, plan);
        var dropped = new List<string>();

        foreach (var column in plan.Unconverted)
        {
            var entity = diagram.Entities.Single(e => e.TableName == column.TableName);
            entity.Columns.Remove(entity.Columns.Single(c => c.Id == column.ColumnId));
            dropped.Add($"{column.TableName}.{column.ColumnName}");
        }

        diagram.TargetDbms = dbms;
        var ns = $"{TranslatorParityEfCoreFixtureDefinition.NamespaceName}.Runtime.{dbms}";
        var binding = Compile(
            provider,
            diagram,
            TranslatorParityEfCoreFixtureDefinition.Options with
            {
                RootNamespace = ns,
            },
            ns
        );
        var schema = ddl(diagram);

        // 値オブジェクトの生成物は、同じ写した図から probes と probe_notes（とその間のリレーション）だけを残して生成する（値オブジェクトの
        // 固定フィクスチャと同じ表。表の定義は写した図のままなので、上の DDL のスキーマをそのまま読む）。手書きの部分クラスは、チェックイン済みの
        // 値オブジェクトのフィクスチャのものを名前空間だけ替えて一緒にコンパイルする
        var kept = new[] { "probes", "probe_notes" };
        var removed = diagram.Entities.Where(e => !kept.Contains(e.TableName)).ToList();

        foreach (var entity in removed)
        {
            diagram.Entities.Remove(entity);
        }

        var removedIds = removed.Select(e => e.Id).ToHashSet();

        foreach (
            var relationship in diagram
                .Relationships.Where(r =>
                    removedIds.Contains(r.SourceEntityId) || removedIds.Contains(r.TargetEntityId)
                )
                .ToList()
        )
        {
            diagram.Relationships.Remove(relationship);
        }

        var voNs =
            $"{GeneratedTranslatorParityEfCoreVoFixture.TranslatorParityEfCoreVoFixtureDefinition.NamespaceName}.Runtime.{dbms}";
        var valueObjects = Compile(
            provider,
            diagram,
            GeneratedTranslatorParityEfCoreVoFixture
                .TranslatorParityEfCoreVoFixtureDefinition
                .Options with
            {
                RootNamespace = voNs,
            },
            voNs,
            ManualImplementationsFor(voNs)
        );

        return new Generated(binding, schema, dropped, valueObjects);
    }

    private static TranslatorParityEfCoreBinding Compile(
        IDatabaseProvider provider,
        ErDiagram diagram,
        CodeGenerationOptions options,
        string ns,
        params string[] extraSources
    )
    {
        var generated = DiagramCodeGenerator.Generate(
            provider.TypeMapper,
            provider.TypeCatalog,
            diagram,
            options
        );

        if (generated.HasErrors)
        {
            throw new InvalidOperationException(
                $"{diagram.TargetDbms} の生成（{ns}）が断られた: "
                    + string.Join(" / ", generated.Diagnostics.Select(d => d.Message))
            );
        }

        var assembly = GeneratedCodeCompiler.CompileAndLoad(
            generated,
            $"{ns}.{Guid.NewGuid():N}",
            extraSources
        );

        return new TranslatorParityEfCoreBinding(assembly, ns);
    }

    /// <summary>
    /// 値オブジェクトの固定フィクスチャの手書きの部分クラス（<c>TranslatorParityEfCoreVoFixtureManualImplementations.cs</c>）を、名前空間を
    /// <paramref name="ns"/> へ替えたソース
    /// </summary>
    private static string ManualImplementationsFor(string ns)
    {
        var source = System.IO.File.ReadAllText(
            System.IO.Path.Combine(
                EngineFingerprintDriftTests.RepositoryRoot(),
                "tests",
                "QuickER.Tests",
                "GeneratedFixture",
                "TranslatorParityEfCoreVoFixtureManualImplementations.cs"
            )
        );
        var declaration =
            $"namespace {GeneratedTranslatorParityEfCoreVoFixture.TranslatorParityEfCoreVoFixtureDefinition.NamespaceName};";

        return source.Contains(declaration, StringComparison.Ordinal)
            ? source.Replace(declaration, $"namespace {ns};", StringComparison.Ordinal)
            : throw new InvalidOperationException(
                $"手書きの部分クラスのソースに名前空間の宣言 {declaration} が無い"
            );
    }
}

/// <summary>
/// 値オブジェクトのフィクスチャ（<c>GeneratedTranslatorParityVoFixture</c>）の型で組んだ述語を、EF Core 版の値オブジェクトの生成物の同じ名前の型へ
/// 付け替える
/// </summary>
/// <remarks>
/// <para>
/// 値オブジェクトの列の行（述語の表の <see cref="ValueObjectProbePredicate"/>・値の束縛の生成の表の列の形 <c>value-object</c>）は、値オブジェクトの
/// 演算子・Equals・コレクションの Contains を元の型のメソッドで書くので、引数の型だけでなく、式の中の型・メソッド・捕捉した値（値オブジェクトと、
/// それを要素に持つ List・配列・HashSet・ImmutableArray・利用者の範囲の型・要素の型が object の並び）も写す。
/// </para>
/// <para>
/// 捕捉した値（定数のフィールドの参照の連なり）は評価して写し、写した値は <see cref="TranslatorParityBindingBox{T}"/> のフィールドの参照に置く
/// （C# のコンパイラが書くクロージャのフィールドと同じ形なので、EF Core はパラメータとして送る）。比較器つきの HashSet は、比較器が既定の等値か
/// <see cref="TranslatorParityBindingComparer{T}"/> のときだけ写す。
/// </para>
/// <para>
/// 写せない（生成物に同じ名前の型・列・メソッドが無いか、値オブジェクトの中の型が違う）ときは述語が null で、理由を返す。
/// </para>
/// </remarks>
public static class TranslatorParityValueObjectRetarget
{
    private static readonly string SourceNamespace = typeof(Vo.ProbeEntity).Namespace!;

    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>述語を <paramref name="binding"/> の生成物の型へ付け替える（写せないときは述語が null で理由を返す）</summary>
    /// <param name="predicate">値オブジェクトのフィクスチャのエンティティの述語</param>
    /// <param name="binding">EF Core 版の値オブジェクトの生成物</param>
    public static (LambdaExpression? Lambda, string? Problem) Retarget(
        LambdaExpression predicate,
        TranslatorParityEfCoreBinding binding
    )
    {
        var visitor = new Visitor(binding);

        try
        {
            var lambda = (LambdaExpression)visitor.Visit(predicate);

            return visitor.Problem is { } problem ? (null, problem) : (lambda, null);
        }
        catch (Exception exception)
            when (exception
                    is InvalidOperationException
                        or ArgumentException
                        or TargetInvocationException
            )
        {
            return (null, visitor.Problem ?? exception.GetBaseException().Message);
        }
    }

    /// <summary>値オブジェクト（どの生成物の型でも）の中の値を取り出せるか（<c>IValueObjectCore.UnderlyingValue</c>）</summary>
    /// <param name="value">値</param>
    /// <param name="underlying">中の値</param>
    public static bool TryUnderlying(object? value, out object? underlying)
    {
        var core = value?.GetType().GetInterface(nameof(Vo.IValueObjectCore));
        underlying = core
            ?.GetProperty(nameof(Vo.IValueObjectCore.UnderlyingValue))!
            .GetValue(value);

        return core is not null;
    }

    /// <summary>値を値オブジェクトの型の値にする（null は null。値オブジェクトの <c>Create</c> を通す）</summary>
    /// <param name="valueObjectType">値オブジェクトの型</param>
    /// <param name="value">中の値</param>
    public static object? Create(Type valueObjectType, object? value) =>
        value is null
            ? null
            : (
                valueObjectType.GetMethod(
                    nameof(Vo.RatioValue.Create),
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy,
                    [value.GetType()]
                )
                ?? throw new InvalidOperationException(
                    $"値オブジェクト {valueObjectType.Name} に {value.GetType().Name} を受ける Create が無い"
                )
            ).Invoke(null, [value]);

    /// <summary>値オブジェクトの型か（<c>IValueObjectCore</c> を実装する）</summary>
    /// <param name="type">型</param>
    public static bool IsValueObject(Type type) =>
        type.GetInterface(nameof(Vo.IValueObjectCore)) is not null;

    private sealed class Visitor(TranslatorParityEfCoreBinding binding) : ExpressionVisitor
    {
        private readonly Dictionary<ParameterExpression, ParameterExpression> _parameters = [];

        public string? Problem { get; private set; }

        /// <summary>型を写す（値オブジェクトのフィクスチャの型は生成物の同じ名前の型へ、型引数・配列の要素へ辿る）</summary>
        public Type MapType(Type type)
        {
            if (type.IsArray)
            {
                var element = MapType(type.GetElementType()!);

                return element == type.GetElementType() ? type : element.MakeArrayType();
            }

            if (type.IsGenericType && !type.IsGenericTypeDefinition)
            {
                var definition = MapType(type.GetGenericTypeDefinition());
                var arguments = type.GetGenericArguments().Select(MapType).ToArray();

                return
                    definition == type.GetGenericTypeDefinition()
                    && arguments.SequenceEqual(type.GetGenericArguments())
                    ? type
                    : definition.MakeGenericType(arguments);
            }

            if (type.Namespace != SourceNamespace)
            {
                return type;
            }

            var mapped = binding.Type(type.Name);

            if (
                !type.IsGenericTypeDefinition
                && IsValueObject(type)
                && type.GetProperty(nameof(Vo.RatioValue.Value))?.PropertyType
                    != mapped.GetProperty(nameof(Vo.RatioValue.Value))?.PropertyType
            )
            {
                Problem ??=
                    $"値オブジェクト {type.Name} の中の型が違う（{type.GetProperty(nameof(Vo.RatioValue.Value))?.PropertyType.Name} → {mapped.GetProperty(nameof(Vo.RatioValue.Value))?.PropertyType.Name}）";
            }

            return mapped;
        }

        private MethodInfo? MapMethod(MethodInfo? method)
        {
            if (method is null)
            {
                return null;
            }

            if (method.IsGenericMethod)
            {
                var definition = method.GetGenericMethodDefinition();
                var arguments = method.GetGenericArguments().Select(MapType).ToArray();

                return MapType(method.DeclaringType!) == method.DeclaringType
                    ? definition.MakeGenericMethod(arguments)
                    : throw new InvalidOperationException(
                        $"写す型が宣言するジェネリックメソッド {method.Name} は写さない"
                    );
            }

            var declaring = MapType(method.DeclaringType!);

            if (declaring == method.DeclaringType)
            {
                return method;
            }

            var parameters = method.GetParameters().Select(p => MapType(p.ParameterType)).ToArray();

            return declaring.GetMethod(method.Name, AllMembers, parameters)
                ?? throw new InvalidOperationException(
                    $"生成物の {declaring.Name} にメソッド {method.Name} が無い"
                );
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (!_parameters.TryGetValue(node, out var mapped))
            {
                mapped = Expression.Parameter(MapType(node.Type), node.Name);
                _parameters[node] = mapped;
            }

            return mapped;
        }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            var parameters = node.Parameters.Select(p => (ParameterExpression)Visit(p)).ToList();

            return Expression.Lambda(Visit(node.Body), parameters);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            // 捕捉した値（定数から辿れるフィールド・プロパティの参照）は評価して写す
            if (IsCaptured(node))
            {
                var value = Evaluate(node);
                var converted = ConvertValue(value);
                var type = MapType(node.Type);

                return ReferenceEquals(value, converted) && type == node.Type
                    ? node
                    : Expression.Field(
                        Expression.Constant(
                            Activator.CreateInstance(
                                typeof(TranslatorParityBindingBox<>).MakeGenericType(type),
                                converted
                            )
                        ),
                        nameof(TranslatorParityBindingBox<int>.Value)
                    );
            }

            var inner = Visit(node.Expression);

            if (inner is null || inner == node.Expression)
            {
                return node;
            }

            var expected = MapType(node.Type);
            var member =
                (MemberInfo?)inner.Type.GetProperty(node.Member.Name)
                ?? inner.Type.GetField(node.Member.Name);

            if (member is null)
            {
                Problem ??= $"生成物の {inner.Type.Name} に列 {node.Member.Name} が無い";

                return Expression.Default(expected);
            }

            var access = Expression.MakeMemberAccess(inner, member);

            if (access.Type != expected)
            {
                Problem ??=
                    $"列 {node.Member.Name} の型が違う（{node.Type.Name} → {access.Type.Name}）";

                return Expression.Default(expected);
            }

            return access;
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            var converted = ConvertValue(node.Value);
            var type = MapType(node.Type);

            return ReferenceEquals(converted, node.Value) && type == node.Type
                ? node
                : Expression.Constant(converted, type);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            Expression.Call(
                Visit(node.Object),
                MapMethod(node.Method)!,
                node.Arguments.Select(argument => Visit(argument))
            );

        protected override Expression VisitBinary(BinaryExpression node) =>
            Expression.MakeBinary(
                node.NodeType,
                Visit(node.Left),
                Visit(node.Right),
                node.IsLiftedToNull,
                MapMethod(node.Method),
                (LambdaExpression?)Visit(node.Conversion)
            );

        protected override Expression VisitUnary(UnaryExpression node) =>
            Expression.MakeUnary(
                node.NodeType,
                Visit(node.Operand),
                MapType(node.Type),
                MapMethod(node.Method)
            );

        protected override Expression VisitNewArray(NewArrayExpression node) =>
            node.NodeType == ExpressionType.NewArrayInit
                ? Expression.NewArrayInit(
                    MapType(node.Type.GetElementType()!),
                    node.Expressions.Select(argument => Visit(argument))
                )
                : Expression.NewArrayBounds(
                    MapType(node.Type.GetElementType()!),
                    node.Expressions.Select(argument => Visit(argument))
                );

        protected override Expression VisitNew(NewExpression node)
        {
            var type = MapType(node.Type);
            var arguments = node.Arguments.Select(Visit).ToList();

            if (node.Constructor is null)
            {
                return Expression.New(type);
            }

            var constructor =
                type == node.Type
                    ? node.Constructor
                    : type.GetConstructor(
                        node.Constructor.GetParameters()
                            .Select(p => MapType(p.ParameterType))
                            .ToArray()
                    )
                        ?? throw new InvalidOperationException(
                            $"生成物の {type.Name} に同じ形のコンストラクタが無い"
                        );

            return Expression.New(constructor, arguments!);
        }

        protected override Expression VisitListInit(ListInitExpression node) =>
            Expression.ListInit(
                (NewExpression)VisitNew(node.NewExpression),
                node.Initializers.Select(initializer =>
                    Expression.ElementInit(
                        MapMethod(initializer.AddMethod)!,
                        initializer.Arguments.Select(argument => Visit(argument))
                    )
                )
            );

        protected override Expression VisitConditional(ConditionalExpression node) =>
            Expression.Condition(
                Visit(node.Test),
                Visit(node.IfTrue),
                Visit(node.IfFalse),
                MapType(node.Type)
            );

        protected override Expression VisitDefault(DefaultExpression node) =>
            Expression.Default(MapType(node.Type));

        protected override Expression VisitTypeBinary(TypeBinaryExpression node) =>
            node.NodeType == ExpressionType.TypeIs
                ? Expression.TypeIs(Visit(node.Expression), MapType(node.TypeOperand))
                : Expression.TypeEqual(Visit(node.Expression), MapType(node.TypeOperand));

        /// <summary>定数から辿れる（引数を含まない）フィールド・プロパティの参照か</summary>
        private static bool IsCaptured(MemberExpression node) =>
            node.Expression switch
            {
                null => true,
                ConstantExpression => true,
                MemberExpression inner => IsCaptured(inner),
                _ => false,
            };

        private static object? Evaluate(MemberExpression node)
        {
            var owner = node.Expression switch
            {
                null => null,
                ConstantExpression constant => constant.Value,
                MemberExpression inner => Evaluate(inner),
                _ => throw new InvalidOperationException("捕捉した値ではない"),
            };

            return node.Member switch
            {
                FieldInfo field => field.GetValue(owner),
                PropertyInfo property => property.GetValue(owner),
                _ => throw new InvalidOperationException(
                    $"メンバー {node.Member.Name} を評価できない"
                ),
            };
        }

        /// <summary>
        /// 値を写す（値オブジェクトは生成物の型の値へ、並びは要素を写した新しい並びへ。写すものが無ければ同じインスタンスを返す）
        /// </summary>
        private object? ConvertValue(object? value)
        {
            if (value is null)
            {
                return null;
            }

            var type = value.GetType();

            if (type.IsArray)
            {
                var source = (Array)value;
                var items = source.Cast<object?>().Select(ConvertValue).ToList();
                var element = MapType(type.GetElementType()!);

                if (element == type.GetElementType() && Unchanged(source.Cast<object?>(), items))
                {
                    return value;
                }

                var array = Array.CreateInstance(element, items.Count);

                for (var index = 0; index < items.Count; index++)
                {
                    array.SetValue(items[index], index);
                }

                return array;
            }

            if (type.Namespace == SourceNamespace)
            {
                return value is Vo.IValueObjectCore core
                    ? Create(MapType(type), core.UnderlyingValue)
                    : throw new InvalidOperationException($"捕捉した {type.Name} の値は写さない");
            }

            if (!type.IsGenericType)
            {
                return value;
            }

            var definition = type.GetGenericTypeDefinition();
            var mappedType = MapType(type);

            if (definition == typeof(List<>))
            {
                var source = ((IEnumerable)value).Cast<object?>().ToList();
                var items = source.Select(ConvertValue).ToList();

                if (mappedType == type && Unchanged(source, items))
                {
                    return value;
                }

                var list = (IList)Activator.CreateInstance(mappedType)!;

                foreach (var item in items)
                {
                    list.Add(item);
                }

                return list;
            }

            if (definition == typeof(TranslatorParityBindingRange<>))
            {
                return Activator.CreateInstance(
                    mappedType,
                    [.. ((IEnumerable)value).Cast<object?>().Select(ConvertValue)]
                );
            }

            if (definition == typeof(HashSet<>))
            {
                var source = ((IEnumerable)value).Cast<object?>().ToList();
                var items = source.Select(ConvertValue).ToList();

                if (mappedType == type && Unchanged(source, items))
                {
                    return value;
                }

                var comparer = type.GetProperty(nameof(HashSet<int>.Comparer))!.GetValue(value)!;
                var element = mappedType.GetGenericArguments()[0];
                var comparerType = comparer.GetType();
                object set;

                if (
                    comparerType.IsGenericType
                    && comparerType.GetGenericTypeDefinition()
                        == typeof(TranslatorParityBindingComparer<>)
                )
                {
                    set = mappedType
                        .GetConstructor([typeof(IEqualityComparer<>).MakeGenericType(element)])!
                        .Invoke([
                            Activator.CreateInstance(
                                typeof(TranslatorParityBindingComparer<>).MakeGenericType(element)
                            ),
                        ]);
                }
                else if (
                    comparer
                    == typeof(EqualityComparer<>)
                        .MakeGenericType(type.GetGenericArguments()[0])
                        .GetProperty(nameof(EqualityComparer<int>.Default))!
                        .GetValue(null)
                )
                {
                    set = Activator.CreateInstance(mappedType)!;
                }
                else
                {
                    throw new InvalidOperationException(
                        $"比較器 {comparerType.Name} の HashSet は写さない"
                    );
                }

                var add = mappedType.GetMethod(nameof(HashSet<int>.Add))!;

                foreach (var item in items)
                {
                    add.Invoke(set, [item]);
                }

                return set;
            }

            if (definition == typeof(SortedSet<>))
            {
                var source = ((IEnumerable)value).Cast<object?>().ToList();
                var items = source.Select(ConvertValue).ToList();

                if (mappedType == type && Unchanged(source, items))
                {
                    return value;
                }

                // 写した要素の順は生成物の型の CompareTo で決まるので、既定の比較器の集合だけを写す（比較器の意味は写せない）
                var comparer = type.GetProperty(nameof(SortedSet<int>.Comparer))!.GetValue(value)!;

                if (
                    comparer
                    != typeof(Comparer<>)
                        .MakeGenericType(type.GetGenericArguments()[0])
                        .GetProperty(nameof(Comparer<int>.Default))!
                        .GetValue(null)
                )
                {
                    throw new InvalidOperationException(
                        $"比較器 {comparer.GetType().Name} の SortedSet は写さない"
                    );
                }

                var set = Activator.CreateInstance(mappedType)!;
                var add = mappedType.GetMethod(nameof(SortedSet<int>.Add))!;

                foreach (var item in items)
                {
                    add.Invoke(set, [item]);
                }

                return set;
            }

            if (definition == typeof(System.Collections.Immutable.ImmutableArray<>))
            {
                var source = ((IEnumerable)value).Cast<object?>().ToList();
                var items = source.Select(ConvertValue).ToList();

                if (mappedType == type && Unchanged(source, items))
                {
                    return value;
                }

                var element = mappedType.GetGenericArguments()[0];
                var list = (IList)
                    Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!;

                foreach (var item in items)
                {
                    list.Add(item);
                }

                return typeof(System.Collections.Immutable.ImmutableArray)
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Single(method =>
                        method.Name
                            == nameof(System.Collections.Immutable.ImmutableArray.CreateRange)
                        && method.GetParameters()
                            is [{ ParameterType.IsGenericType: true } parameter]
                        && parameter.ParameterType.GetGenericTypeDefinition()
                            == typeof(IEnumerable<>)
                    )
                    .MakeGenericMethod(element)
                    .Invoke(null, [list]);
            }

            return mappedType == type
                ? value
                : throw new InvalidOperationException($"捕捉した {type.Name} の値は写さない");
        }

        private static bool Unchanged(IEnumerable<object?> source, IReadOnlyList<object?> items) =>
            source.Select((item, index) => ReferenceEquals(item, items[index])).All(same => same);
    }
}
