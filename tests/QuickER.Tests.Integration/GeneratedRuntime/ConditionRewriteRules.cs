using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using QuickER.Tests.TestSupport.ValuePools;
using E = System.Linq.Expressions.Expression;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>同じ意味の条件を別の書き方へ書き換える規則 1 つ</summary>
/// <param name="Id">規則の名前</param>
/// <param name="Family">規則の族（列の側・値の側・比べ方・一覧・混ぜ方）</param>
/// <param name="Description">何を書き換えるか</param>
/// <param name="Inapplicable">列に当たらない理由（当たるなら null）</param>
/// <param name="Rewrite">書き換えた条件</param>
internal sealed record RewriteRule(
    string Id,
    string Family,
    string Description,
    Func<RewriteColumn, string?> Inapplicable,
    Func<RewriteSite, E> Rewrite
)
{
    /// <summary>規則が当たる演算子（既定は、C# がその列の型に持つ演算子の全部）</summary>
    public Func<RewriteColumn, IReadOnlyList<ExpressionType>> Operations { get; init; } =
        DefaultOperations;

    /// <summary>書き換える前の条件（既定は「列 演算子 変数」。一覧の規則は要素ごとの等値の <c>||</c>）</summary>
    public Func<RewriteSite, E> Original { get; init; } = site => site.Plain;

    /// <summary>並びのキーに単独で書ける、書き換えた列の側（列の側の規則だけ）</summary>
    public Func<RewriteSite, E>? Key { get; init; }

    /// <summary>射影の値に単独で書ける、書き換えた列の側（既定は <see cref="Key"/>）</summary>
    public Func<RewriteSite, E>? Projected
    {
        get => field ?? Key;
        init;
    }

    /// <summary>射影で読む小数を比べる桁の数（割り切れない計算は保存先ごとに桁の数が違うので丸めて比べる。null ならそのまま）</summary>
    public int? ProjectedDigits { get; init; }

    /// <summary>EF Core だけが読み、C# では評価できない書き方か（期待は書き換える前の条件の答え。EF Core 版だけへ流す）</summary>
    public bool OnlyEfCore { get; init; }

    /// <summary>列が NULL の行で C# が例外になる書き方か（その行は比べる対象から外す。対象の列が NULL を持つときだけ効く）</summary>
    public bool ThrowsOnNull { get; init; }

    /// <summary>C# の答えが書き換える前と変わる列の名前（宣言した列は 1 組以上で変わり、ほかの列は 1 組も変わらない）</summary>
    public IReadOnlyList<string> ChangesAnswerOn { get; init; } = [];

    /// <summary>バイナリの列でも、期待を書き換えた式の C# の答えから取るか（比べ方を利用者の型が決める規則）</summary>
    public bool ComparesContentInCSharp { get; init; }

    /// <summary>期待を、書き換える前の序数の比較から取るか（C# の答えはカルチャで変わり、保存先は序数で比べると docs が書く規則）</summary>
    public bool ComparesOrdinally { get; init; }

    /// <summary>答えが書式のカルチャに依りうるか（別のカルチャでも流す）</summary>
    public bool ReadsCulture { get; init; }

    /// <summary>コンパイラだけが作る式の形を持ち、C# のソースの行（<see cref="ConditionRewriteSourceRows"/>）が要るか</summary>
    public required bool NeedsSourceRow { get; init; }

    /// <summary>列の型に C# が持つ演算子</summary>
    /// <param name="column">列</param>
    public static IReadOnlyList<ExpressionType> DefaultOperations(RewriteColumn column) =>
        column.HasOrdering ? RewriteSite.AllOperations : EqualityOperations;

    /// <summary>等値の演算子</summary>
    public static IReadOnlyList<ExpressionType> EqualityOperations { get; } =
    [ExpressionType.Equal, ExpressionType.NotEqual];
}

/// <summary>条件の言い換えの規則の一覧</summary>
/// <remarks>
/// どの規則も、対象の列の全部に「当たる」か「当たらない理由」を答える。規則を足すと、答えの無い組・C# のソースの行の無い規則・
/// 1 組も出ない規則は <c>ConditionRewriteGridTests</c> が赤にする。
/// </remarks>
internal static class ConditionRewriteRules
{
    /// <summary>族：列の側</summary>
    public const string ColumnSide = "column";

    /// <summary>族：値の側</summary>
    public const string ValueSide = "value";

    /// <summary>族：比べ方</summary>
    public const string Comparison = "comparison";

    /// <summary>族：一覧</summary>
    public const string List = "list";

    /// <summary>族：ほかの条件との混ぜ方</summary>
    public const string Mix = "mix";

    /// <summary>数え切れない要素の一覧の、要素の数（SQL Server のパラメータの上限 2,100 を超える）</summary>
    public const int LargeListCount = 2_200;

    private const string NotNullable = "NULL を許さない列は Value を持たない";
    private const string AlreadyNullable = "NULL を許す列は、もう NULL 許容の型を持つ";
    private const string ReferenceType = "参照型の列は NULL 許容の値の型の書き方を持たない";
    private const string NoConversion = "C# がこの型からの暗黙の変換を持たない";
    private const string NoPartner = "表に、比べる相手になる列が無い";
    private const string BinaryReference =
        "C# の比較の演算子・Equals はバイナリを参照で比べ、この書き方は一覧の規則が受ける";

    /// <summary>規則</summary>
    public static IReadOnlyList<RewriteRule> All { get; } =
    [.. ColumnRules(), .. ValueRules(), .. ComparisonRules(), .. ListRules(), .. MixRules()];

    /// <summary>規則を名前で引く</summary>
    /// <param name="id">規則の名前</param>
    public static RewriteRule Get(string id) => All.Single(rule => rule.Id == id);

    // ---- 列の側 ----

    private static IEnumerable<RewriteRule> ColumnRules()
    {
        yield return new(
            "column-value",
            ColumnSide,
            "NULL を許す列を .Value で読む",
            NullableValue,
            site => site.Compare(Promote(site, ValueOf(site)), Promote(site, Bare(site)))
        )
        {
            Key = ValueOf,
            ThrowsOnNull = true,
            NeedsSourceRow = false,
        };
        yield return new(
            "column-value-guarded",
            ColumnSide,
            "NULL でないことを確かめてから .Value で読む",
            NullableValue,
            site =>
                E.AndAlso(
                    site.NotNull,
                    site.Compare(Promote(site, ValueOf(site)), Promote(site, Bare(site)))
                )
        )
        {
            Original = site => E.AndAlso(site.NotNull, site.Plain),
            NeedsSourceRow = false,
        };
        yield return new(
            "column-as-nullable",
            ColumnSide,
            "NULL を許さない列を NULL 許容の型へ変換する",
            column =>
                !column.Type.IsValueType ? ReferenceType
                : column.IsNullable ? AlreadyNullable
                : null,
            site =>
            {
                var type = typeof(Nullable<>).MakeGenericType(site.Column.Type);

                return site.Compare(
                    E.Convert(site.Member, type),
                    RewriteSite.Captured(site.Value, type)
                );
            }
        )
        {
            Key = site =>
                E.Convert(site.Member, typeof(Nullable<>).MakeGenericType(site.Column.Type)),
            NeedsSourceRow = false,
        };

        foreach (
            var target in new[] { typeof(long), typeof(decimal), typeof(float), typeof(double) }
        )
        {
            yield return new(
                $"column-to-{Label(target)}",
                ColumnSide,
                $"列と値を {Label(target)} へ広げて比べる",
                column => Widens(column, target),
                site => site.Compare(Widened(site, target), WidenedValue(site, target))
            )
            {
                Key = site => Widened(site, target),
                ChangesAnswerOn =
                    target == typeof(float)
                        ? [nameof(RewriteEntity.IntA), nameof(RewriteEntity.LongA)]
                    : target == typeof(double) ? [nameof(RewriteEntity.LongA)]
                    : [],
                NeedsSourceRow = false,
            };
            yield return new(
                $"column-to-{Label(target)}-value",
                ColumnSide,
                $"NULL を許す列を {Label(target)} へ広げてから .Value で読む",
                column => Widens(column, target) ?? NullableValue(column),
                site =>
                    E.AndAlso(
                        site.NotNull,
                        site.Compare(
                            E.Property(Widened(site, target), "Value"),
                            RewriteSite.Captured(RewriteSite.ChangeType(site.Value, target), target)
                        )
                    )
            )
            {
                Original = site =>
                    E.AndAlso(
                        site.NotNull,
                        site.Compare(Widened(site, target), WidenedValue(site, target))
                    ),
                NeedsSourceRow = false,
            };
        }

        yield return new(
            "column-to-double-from-float",
            ColumnSide,
            "列を double へ広げ、float の変数を double へ広げた値と比べる",
            column => Widens(column, typeof(float)) ?? Widens(column, typeof(double)),
            site =>
                site.Compare(
                    Widened(site, typeof(double)),
                    E.Convert(WidenedValue(site, typeof(float)), site.Lift(typeof(double)))
                )
        )
        {
            Original = site =>
                site.Compare(
                    Widened(site, typeof(double)),
                    RewriteSite.Captured(
                        RewriteSite.ChangeType(
                            RewriteSite.ChangeType(site.Value, typeof(float)),
                            typeof(double)
                        ),
                        site.Lift(typeof(double))
                    )
                ),
            NeedsSourceRow = false,
        };
        yield return new(
            "column-to-float-to-double",
            ColumnSide,
            "列を float へ変換してから double へ広げて比べる",
            column => Widens(column, typeof(float)),
            site =>
                site.Compare(
                    E.Convert(Widened(site, typeof(float)), site.Lift(typeof(double))),
                    RewriteSite.Captured(
                        RewriteSite.ChangeType(
                            RewriteSite.ChangeType(site.Value, typeof(float)),
                            typeof(double)
                        ),
                        site.Lift(typeof(double))
                    )
                )
        )
        {
            Original = site =>
                site.Compare(Widened(site, typeof(float)), WidenedValue(site, typeof(float))),
            NeedsSourceRow = false,
        };
        yield return new(
            "column-to-float-to-double-value",
            ColumnSide,
            "列を float へ変換して .Value で読み、double へ広げて比べる",
            column => Widens(column, typeof(float)) ?? NullableValue(column),
            site =>
                E.AndAlso(
                    site.NotNull,
                    site.Compare(
                        E.Convert(
                            E.Property(Widened(site, typeof(float)), "Value"),
                            typeof(double)
                        ),
                        RewriteSite.Captured(
                            RewriteSite.ChangeType(
                                RewriteSite.ChangeType(site.Value, typeof(float)),
                                typeof(double)
                            ),
                            typeof(double)
                        )
                    )
                )
        )
        {
            Original = site =>
                E.AndAlso(
                    site.NotNull,
                    site.Compare(Widened(site, typeof(float)), WidenedValue(site, typeof(float)))
                ),
            NeedsSourceRow = false,
        };
        yield return new(
            "column-coalesce",
            ColumnSide,
            "NULL の行を ?? でほかの値へ置き換えて比べる",
            column =>
                column.IsBinary ? BinaryReference
                : column.IsNullable ? null
                : NotNullable,
            site =>
                site.Compare(
                    RewriteSite.As(
                        E.Coalesce(site.Member, Bare(site, Fallback(site))),
                        site.Column.IsPromoted ? typeof(int) : site.Column.Underlying
                    ),
                    Promote(site, Bare(site))
                )
        )
        {
            Original = site =>
                E.Condition(
                    site.NotNull,
                    site.Plain,
                    site.Compare(
                        Promote(site, Bare(site, Fallback(site))),
                        Promote(site, Bare(site))
                    )
                ),
            Projected = site => E.Coalesce(site.Member, Bare(site, Fallback(site))),
            NeedsSourceRow = false,
        };
        yield return new(
            "column-to-nullable-decimal",
            ColumnSide,
            "NULL を除いた列を decimal へ広げてから decimal? へ変換し、NULL を許す変数と比べる",
            column => Widens(column, typeof(decimal)),
            site =>
                NotNullAnd(
                    site,
                    site.Compare(
                        ToNullableDecimal(site),
                        RewriteSite.Captured(
                            RewriteSite.ChangeType(site.Value, typeof(decimal)),
                            typeof(decimal?)
                        )
                    )
                )
        )
        {
            Original = site => NotNullAnd(site, site.Plain),
            NeedsSourceRow = true,
        };
        yield return Computed(
            "column-scaled",
            "列と値の両方に、小数 7 桁の decimal の変数を掛けて比べる",
            1.2345678m,
            E.Multiply,
            (value, factor) => value * factor
        );
        yield return Computed(
            "column-divided",
            "列と値の両方を decimal の変数で割って比べる",
            4m,
            E.Divide,
            (value, divisor) => value / divisor
        );
        yield return Computed(
            "column-divided-constant",
            "列を decimal の定数で割って比べる（射影は、割り切れない 7 で割る）",
            4m,
            E.Divide,
            (value, divisor) => value / divisor,
            constant: true
        ) with
        {
            Projected = site =>
            {
                var type = site.Lift(typeof(decimal));

                // 列の大きい値（2^53 と 2^53 + 1）はどちらも 7 で割り切れない。割り切れると、ドライバーが末尾の 0 を落として桁に収める
                return E.Divide(RewriteSite.As(site.Member, type), E.Constant(7m, type));
            },
            ProjectedDigits = 4,
        };
    }

    // ---- 値の側 ----

    private static IEnumerable<RewriteRule> ValueRules()
    {
        yield return Value(
            "value-constant",
            "値を定数で書く",
            site => E.Constant(site.Value, site.Column.Type)
        );
        yield return Value(
            "value-property",
            "値を、捕まえた物のプロパティから読む",
            site => E.Property(RewriteSite.Box(site.Value, site.Column.Type), "Property")
        );
        yield return Value(
            "value-method",
            "値を、捕まえた物のメソッドの戻り値で書く",
            site => E.Call(RewriteSite.Box(site.Value, site.Column.Type), "Method", null)
        );
        yield return Value(
            "value-conditional",
            "値を、列を読まない条件演算子で選ぶ",
            site =>
                E.Condition(
                    E.Equal(RewriteSite.Captured(1, typeof(int)), E.Constant(1)),
                    RewriteSite.Captured(site.Value, site.Column.Type),
                    RewriteSite.Captured(site.Other, site.Column.Type)
                )
        );
        yield return Value(
            "value-ef-constant",
            "値を EF.Constant で渡す",
            site => Marked(nameof(EF.Constant), site.Value, site.Column.Type)
        ) with
        {
            OnlyEfCore = true,
        };
        yield return Value(
            "value-ef-parameter",
            "値を EF.Parameter で渡す",
            site => Marked(nameof(EF.Parameter), site.Value, site.Column.Type)
        ) with
        {
            OnlyEfCore = true,
        };
        yield return new(
            "value-nullable-value",
            ValueSide,
            "NULL 許容の変数の .Value を渡す",
            column => column.Type.IsValueType ? null : ReferenceType,
            site =>
                site.Compare(
                    site.Left,
                    RewriteSite.As(
                        E.Property(
                            RewriteSite.Captured(
                                site.Value,
                                typeof(Nullable<>).MakeGenericType(site.Column.Underlying)
                            ),
                            "Value"
                        ),
                        site.ComparedType
                    )
                )
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "value-narrower",
            ValueSide,
            "列より狭い型の変数を渡す",
            column =>
                column.Underlying == typeof(int)
                || column.Underlying == typeof(long)
                || column.Underlying == typeof(decimal)
                || column.Underlying == typeof(double)
                    ? null
                    : NoConversion,
            site =>
                site.Compare(
                    site.Left,
                    E.Convert(RewriteSite.Captured((short)10, typeof(short)), site.ComparedType)
                )
        )
        {
            Original = site =>
                site.Compare(
                    site.Left,
                    RewriteSite.Captured(
                        RewriteSite.ChangeType((short)10, site.Column.Underlying),
                        site.ComparedType
                    )
                ),
            NeedsSourceRow = false,
        };
    }

    // ---- 比べ方 ----

    private static IEnumerable<RewriteRule> ComparisonRules()
    {
        yield return new(
            "compare-swapped",
            Comparison,
            "左右を入れ替える",
            _ => null,
            site =>
                E.MakeBinary(
                    site.Operation switch
                    {
                        ExpressionType.LessThan => ExpressionType.GreaterThan,
                        ExpressionType.GreaterThanOrEqual => ExpressionType.LessThanOrEqual,
                        var same => same,
                    },
                    site.Right,
                    site.Left
                )
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "compare-double-negation",
            Comparison,
            "否定を 2 つ重ねる",
            _ => null,
            site => E.Not(E.Not(site.Plain))
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "compare-negated-opposite",
            Comparison,
            "逆の演算子の否定で書く（NULL の行の答えが大小で変わる）",
            _ => null,
            site =>
                E.Not(
                    E.MakeBinary(
                        site.Operation switch
                        {
                            ExpressionType.Equal => ExpressionType.NotEqual,
                            ExpressionType.NotEqual => ExpressionType.Equal,
                            ExpressionType.LessThan => ExpressionType.GreaterThanOrEqual,
                            _ => ExpressionType.LessThan,
                        },
                        site.Left,
                        site.Right
                    )
                )
        )
        {
            ChangesAnswerOn =
            [
                .. ConditionRewriteTable
                    .Columns.Where(column => column.HasOrdering && column.IsNullable)
                    .Select(column => column.Name),
            ],
            NeedsSourceRow = false,
        };
        yield return new(
            "compare-equals-true",
            Comparison,
            "条件を true と比べる",
            _ => null,
            site => E.Equal(site.Plain, E.Constant(true))
        )
        {
            NeedsSourceRow = false,
        };
        yield return EqualsRule(
            "compare-equals-method",
            "列の Equals へ同じ型の値を渡す",
            throwsOnNull: false,
            site => site.Signed(EqualsOf(site, boxed: false))
        );
        yield return EqualsRule(
            "compare-equals-object",
            "列の Equals へ object にした値を渡す",
            throwsOnNull: false,
            site => site.Signed(EqualsOf(site, boxed: true))
        );
        yield return EqualsRule(
            "compare-static-object-equals",
            "object.Equals へ列と値を渡す",
            throwsOnNull: false,
            site =>
                site.Signed(
                    E.Call(
                        typeof(object).GetMethod(
                            nameof(object.Equals),
                            BindingFlags.Public | BindingFlags.Static
                        )!,
                        E.Convert(site.Member, typeof(object)),
                        E.Convert(
                            RewriteSite.Captured(site.Value, site.Column.Type),
                            typeof(object)
                        )
                    )
                )
        );
        yield return EqualsRule(
            "compare-static-object-equals-variable",
            "object.Equals へ列と object の変数を渡す",
            throwsOnNull: false,
            site =>
                site.Signed(
                    E.Call(
                        typeof(object).GetMethod(
                            nameof(object.Equals),
                            BindingFlags.Public | BindingFlags.Static
                        )!,
                        E.Convert(site.Member, typeof(object)),
                        RewriteSite.Captured(site.Value, typeof(object))
                    )
                )
        );
        yield return EqualsRule(
            "compare-value-equals-column",
            "値の Equals へ列を渡す",
            throwsOnNull: false,
            site =>
                site.Signed(
                    E.Call(
                        RewriteSite.Captured(site.Value, site.Column.Underlying),
                        site.Column.Underlying.GetMethod(nameof(Equals), [typeof(object)])!,
                        E.Convert(site.Member, typeof(object))
                    )
                )
        );
        yield return EqualsRule(
            "compare-default-comparer",
            "既定の比較器の Equals へ列と値を渡す",
            throwsOnNull: false,
            site =>
            {
                var comparer = typeof(EqualityComparer<>).MakeGenericType(site.Column.Type);

                return site.Signed(
                    E.Call(
                        E.Property(null, comparer, "Default"),
                        comparer.GetMethod(nameof(Equals), [site.Column.Type, site.Column.Type])!,
                        site.Member,
                        RewriteSite.Captured(site.Value, site.Column.Type)
                    )
                );
            }
        );
        yield return new(
            "compare-compare-to",
            Comparison,
            "CompareTo の答えを 0 と比べる",
            column =>
                column.IsBinary ? "バイナリは CompareTo を持たない"
                : column.Type == typeof(string)
                    ? "文字列の CompareTo はカルチャで比べる（規則 compare-string-*）"
                : null,
            site =>
                E.AndAlso(
                    site.NotNullOrTrue(),
                    site.Compare(
                        E.Call(
                            ValueOrSelf(site),
                            site.Column.Underlying.GetMethod(
                                nameof(IComparable.CompareTo),
                                [site.Column.Underlying]
                            )!,
                            Bare(site)
                        ),
                        E.Constant(0)
                    )
                )
        )
        {
            Original = site => E.AndAlso(site.NotNullOrTrue(), site.Plain),
            NeedsSourceRow = false,
        };

        foreach (var (id, description, body, original, changes) in StringComparisons())
        {
            yield return new(
                id,
                Comparison,
                description,
                column => column.Type == typeof(string) ? null : "文字列の列だけが持つ書き方",
                site => E.AndAlso(site.NotNull, body(site))
            )
            {
                // 書き換える前は序数の比較（docs/code-generation-backends.md：絞り込みも並び順も序数）
                Original = site => E.AndAlso(site.NotNull, original(site)),
                Operations = _ => RewriteSite.AllOperations,
                ReadsCulture = true,
                ComparesOrdinally = true,
                ChangesAnswerOn = changes,
                NeedsSourceRow = false,
            };
        }
    }

    private static IEnumerable<(
        string Id,
        string Description,
        Func<RewriteSite, E> Body,
        Func<RewriteSite, E> Original,
        IReadOnlyList<string> Changes
    )> StringComparisons()
    {
        string[] every =
        [
            nameof(RewriteEntity.Name),
            nameof(RewriteEntity.Ansi),
            nameof(RewriteEntity.Code),
        ];

        yield return (
            "compare-string-compare-to",
            "文字列の CompareTo の答えを 0 と比べる",
            site =>
                site.Compare(
                    E.Call(
                        site.Member,
                        typeof(string).GetMethod(nameof(string.CompareTo), [typeof(string)])!,
                        site.Right
                    ),
                    E.Constant(0)
                ),
            site => Ordinal(site, site.Member, site.Right),
            every
        );
        yield return (
            "compare-string-compare",
            "string.Compare の答えを 0 と比べる",
            site =>
                site.Compare(
                    E.Call(
                        typeof(string).GetMethod(
                            nameof(string.Compare),
                            [typeof(string), typeof(string)]
                        )!,
                        site.Member,
                        site.Right
                    ),
                    E.Constant(0)
                ),
            site => Ordinal(site, site.Member, site.Right),
            every
        );
        yield return (
            "compare-string-lowered",
            "小文字にした列と、小文字にした値の序数の順を比べる",
            site => Lowered(site, nameof(string.ToLower)),
            site => Lowered(site, nameof(string.ToLowerInvariant)),
            [nameof(RewriteEntity.Name), nameof(RewriteEntity.Ansi)]
        );
    }

    /// <summary>2 つの文字列の序数の順を、この条件の演算子で比べる</summary>
    private static E Ordinal(RewriteSite site, E left, E right) =>
        site.Compare(
            E.Call(
                typeof(string).GetMethod(
                    nameof(string.CompareOrdinal),
                    [typeof(string), typeof(string)]
                )!,
                left,
                right
            ),
            E.Constant(0)
        );

    private static E Lowered(RewriteSite site, string method) =>
        Ordinal(
            site,
            E.Call(site.Member, method, null),
            E.Constant(((string)site.Value).ToLowerInvariant())
        );

    // ---- 一覧 ----

    private static IEnumerable<RewriteRule> ListRules()
    {
        yield return InList(
            "list-array",
            "配列",
            type => type.MakeArrayType(),
            (_, items) => items,
            needsSource: true
        );
        yield return InList("list-list", "List", ListOf, NewCollection(typeof(List<>)));
        yield return InList(
            "list-hash-set",
            "HashSet",
            type => typeof(HashSet<>).MakeGenericType(type),
            NewCollection(typeof(HashSet<>))
        );
        yield return InList(
            "list-immutable-array",
            "ImmutableArray",
            type => typeof(ImmutableArray<>).MakeGenericType(type),
            (type, items) =>
                typeof(ImmutableArray)
                    .GetMethods()
                    .Single(method =>
                        method.Name == nameof(ImmutableArray.Create)
                        && method.GetParameters() is [{ ParameterType.IsArray: true }]
                    )
                    .MakeGenericMethod(type)
                    .Invoke(null, [items])!
        );
        yield return InList(
            "list-read-only-interface",
            "IReadOnlyList で持つ List",
            type => typeof(IReadOnlyList<>).MakeGenericType(type),
            NewCollection(typeof(List<>))
        );
        yield return InList(
            "list-expression-pair",
            "コレクション式で作った IReadOnlyList",
            type => typeof(IReadOnlyList<>).MakeGenericType(type),
            (type, items) => Compiled(nameof(RewriteSets.Pair), type, items),
            needsSource: true
        );
        yield return InList(
            "list-expression-sequence",
            "コレクション式で作った IEnumerable",
            type => typeof(IEnumerable<>).MakeGenericType(type),
            (type, items) => Compiled(nameof(RewriteSets.Sequence), type, items),
            needsSource: true
        );
        yield return new(
            "list-expression-single",
            List,
            "コレクション式で作った、要素 1 つの IReadOnlyList の Contains",
            _ => null,
            site =>
                site.Signed(
                    ContainsIn(
                        site,
                        typeof(IReadOnlyList<>).MakeGenericType(site.Column.Type),
                        RewriteSite
                            .Generic(
                                typeof(RewriteSets),
                                nameof(RewriteSets.Single),
                                1,
                                site.Column.Type
                            )
                            .Invoke(null, [site.Value])!
                    )
                )
        )
        {
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = true,
        };
        yield return new(
            "list-with-null",
            List,
            "NULL を含む List の Contains",
            column => column.IsNullable ? null : NotNullable,
            site =>
                site.Signed(
                    ContainsIn(
                        site,
                        ListOf(site.Column.Type),
                        NewCollection(typeof(List<>))(
                            site.Column.Type,
                            RewriteSite.ArrayOf(site.Column.Type, null, site.Value)
                        )
                    )
                )
        )
        {
            Original = site =>
                site.Signed(
                    E.OrElse(
                        E.Equal(site.Member, E.Constant(null, site.Column.Type)),
                        E.Equal(site.Left, site.Right)
                    )
                ),
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };
        yield return new(
            "list-empty",
            List,
            "空の List の Contains",
            _ => null,
            site =>
                E.OrElse(
                    site.Signed(
                        ContainsIn(
                            site,
                            ListOf(site.Column.Type),
                            Activator.CreateInstance(ListOf(site.Column.Type))!
                        )
                    ),
                    E.Equal(site.Left, site.Right)
                )
        )
        {
            Original = site =>
                E.OrElse(
                    E.Constant(site.Operation == ExpressionType.NotEqual),
                    E.Equal(site.Left, site.Right)
                ),
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };
        yield return new(
            "list-objects",
            List,
            "List<object> の Contains へ object にした列を渡す",
            _ => null,
            site =>
                site.Signed(
                    E.Call(
                        RewriteSite.Captured(
                            new List<object?> { site.Other, site.Value },
                            typeof(List<object?>)
                        ),
                        nameof(List<object>.Contains),
                        null,
                        E.Convert(site.Member, typeof(object))
                    )
                )
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };
        yield return new(
            "list-wider-elements",
            List,
            "列より広い型（decimal）の要素の List の Contains",
            column => Widens(column, typeof(decimal)),
            site =>
            {
                var type = site.Lift(typeof(decimal));

                return site.Signed(
                    E.Call(
                        RewriteSite.Captured(
                            NewCollection(typeof(List<>))(
                                type,
                                RewriteSite.ArrayOf(
                                    type,
                                    RewriteSite.ChangeType(site.Other, typeof(decimal)),
                                    RewriteSite.ChangeType(site.Value, typeof(decimal))
                                )
                            ),
                            ListOf(type)
                        ),
                        nameof(List<object>.Contains),
                        null,
                        Widened(site, typeof(decimal))
                    )
                );
            }
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };
        yield return new(
            "list-wider-nullable-elements",
            List,
            "NULL を許す decimal の List の Contains へ、NULL を除いて decimal? まで広げた列を渡す",
            column => Widens(column, typeof(decimal)),
            site =>
                NotNullAnd(
                    site,
                    site.Signed(
                        E.Call(
                            RewriteSite.Captured(
                                new List<decimal?> { AsDecimal(site.Other), AsDecimal(site.Value) },
                                typeof(List<decimal?>)
                            ),
                            nameof(List<decimal?>.Contains),
                            null,
                            ToNullableDecimal(site)
                        )
                    )
                )
        )
        {
            Original = site => NotNullAnd(site, EitherOf(site)),
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = true,
        };
        yield return new(
            "list-large",
            List,
            $"{LargeListCount} 件の List の Contains",
            column =>
                Filler(column, 0) is null
                    ? "詰める値を 2,200 個作れない型（値の数が足りない）"
                    : null,
            site =>
                site.Signed(
                    ContainsIn(
                        site,
                        ListOf(site.Column.Type),
                        NewCollection(typeof(List<>))(
                            site.Column.Type,
                            RewriteSite.ArrayOf(site.Column.Type, [.. LargeListItems(site)])
                        )
                    )
                )
        )
        {
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };
        yield return new(
            "list-comparer",
            List,
            "利用者の比較器（書式にした長さだけを比べる）を持つ HashSet の Contains",
            _ => null,
            site =>
            {
                var type = typeof(HashSet<>).MakeGenericType(site.Column.Type);
                var comparer = Activator.CreateInstance(
                    typeof(RewriteLengthComparer<>).MakeGenericType(site.Column.Type)
                )!;

                return site.Signed(
                    ContainsIn(
                        site,
                        type,
                        Activator.CreateInstance(
                            type,
                            RewriteSite.ArrayOf(site.Column.Type, site.Value),
                            comparer
                        )!
                    )
                );
            }
        )
        {
            Operations = _ => RewriteRule.EqualityOperations,
            ComparesContentInCSharp = true,
            ChangesAnswerOn =
            [
                .. ConditionRewriteTable
                    .Columns.Where(column => ComparerWidens(column))
                    .Select(column => column.Name),
            ],
            NeedsSourceRow = false,
        };
        yield return LastOnly(
            "list-user-static-contains",
            "利用者の静的な Contains（最後の要素とだけ比べる）",
            (site, items) =>
                E.Call(
                    RewriteSite.Generic(
                        typeof(RewriteSets),
                        nameof(RewriteSets.Contains),
                        2,
                        site.Column.Type
                    ),
                    RewriteSite.Captured(
                        items,
                        typeof(IEnumerable<>).MakeGenericType(site.Column.Type)
                    ),
                    site.Member
                ),
            needsSource: true
        );
        yield return LastOnly(
            "list-user-type-contains",
            "利用者の一覧の型の Contains（最後の要素とだけ比べる）",
            (site, items) =>
            {
                var type = typeof(RewriteLastOnlyList<>).MakeGenericType(site.Column.Type);

                return E.Call(
                    RewriteSite.Captured(Activator.CreateInstance(type, [items])!, type),
                    nameof(List<object>.Contains),
                    null,
                    site.Member
                );
            }
        );
        yield return Quantified("list-any", "Any(p => p == 列)", nameof(Enumerable.Any), null);
        yield return Quantified("list-all", "All(p => p != 列)", nameof(Enumerable.All), null);
        yield return Quantified(
            "list-any-wider",
            "列より広い型（decimal）の要素の Any(p => p == 列)",
            nameof(Enumerable.Any),
            typeof(decimal)
        );
        yield return Quantified(
            "list-all-wider",
            "列より広い型（decimal）の要素の All(p => p != 列)",
            nameof(Enumerable.All),
            typeof(decimal)
        );
        yield return MarkedList("list-ef-constant", nameof(EF.Constant));
        yield return MarkedList("list-ef-parameter", nameof(EF.Parameter));
        yield return ScaledList(
            "list-scaled",
            "decimal の List の Contains へ、decimal の変数を掛けた列を渡す",
            RewriteSite.Captured
        );
        yield return ScaledList(
            "list-ef-parameter-scaled",
            "EF.Parameter で渡す decimal の List の Contains へ、decimal の変数を掛けた列を渡す",
            (items, type) => Marked(nameof(EF.Parameter), items, type)
        ) with
        {
            OnlyEfCore = true,
        };
    }

    // ---- 混ぜ方 ----

    private static IEnumerable<RewriteRule> MixRules()
    {
        yield return new(
            "mix-and-local",
            Mix,
            "列を読まない真の条件と && でつなぐ",
            _ => null,
            site => E.AndAlso(LocalTrue(), site.Plain)
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "mix-or-local",
            Mix,
            "列を読まない偽の条件と || でつなぐ",
            _ => null,
            site => E.OrElse(site.Plain, E.Not(LocalTrue()))
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "mix-and-local-contains",
            Mix,
            "列を読まない配列の Contains と && でつなぐ",
            _ => null,
            site =>
                E.AndAlso(
                    E.Call(
                        RewriteSite.Generic(
                            typeof(Enumerable),
                            nameof(Enumerable.Contains),
                            2,
                            typeof(int)
                        ),
                        RewriteSite.Captured(new[] { 1, 2 }, typeof(IEnumerable<int>)),
                        RewriteSite.Captured(2, typeof(int))
                    ),
                    site.Plain
                )
        )
        {
            NeedsSourceRow = true,
        };
        yield return new(
            "mix-or-column",
            Mix,
            "主キーの列の条件と || でつなぐ",
            _ => null,
            site => E.OrElse(KeyIs(site, 8), site.Plain)
        )
        {
            Original = site => E.Condition(KeyIs(site, 8), E.Constant(true), site.Plain),
            NeedsSourceRow = false,
        };
        yield return new(
            "mix-conditional",
            Mix,
            "条件演算子の枝で true と false を返す",
            _ => null,
            site => E.Condition(site.Plain, E.Constant(true), E.Constant(false))
        )
        {
            NeedsSourceRow = false,
        };
        yield return new(
            "mix-column-pair",
            Mix,
            "値の代わりに別の列と比べる",
            PartnerProblem,
            site => PairOf(site, null)
        )
        {
            Original = site => PairByRow(site, null),
            NeedsSourceRow = false,
        };
        yield return new(
            "mix-column-pair-double",
            Mix,
            "値の代わりに別の列と、両方を double へ広げて比べる",
            column => PartnerProblem(column) ?? Widens(column, typeof(double)),
            site => PairOf(site, typeof(double))
        )
        {
            Original = site => PairByRow(site, typeof(double)),
            NeedsSourceRow = false,
        };
    }

    // ---- 部品 ----

    private static RewriteRule Value(string id, string description, Func<RewriteSite, E> value) =>
        new(
            id,
            ValueSide,
            description,
            _ => null,
            site => site.Compare(site.Left, RewriteSite.As(value(site), site.ComparedType))
        )
        {
            NeedsSourceRow = false,
        };

    private static RewriteRule EqualsRule(
        string id,
        string description,
        bool throwsOnNull,
        Func<RewriteSite, E> rewrite
    ) =>
        new(
            id,
            Comparison,
            description,
            _ => null,
            site =>
                site.Column.Type.IsValueType
                    ? rewrite(site)
                    : E.AndAlso(site.NotNull, rewrite(site))
        )
        {
            Original = site =>
                site.Column.Type.IsValueType ? site.Plain : E.AndAlso(site.NotNull, site.Plain),
            Operations = _ => RewriteRule.EqualityOperations,
            ThrowsOnNull = throwsOnNull,
            NeedsSourceRow = false,
        };

    private static E EqualsOf(RewriteSite site, bool boxed)
    {
        // Nullable<T> の Equals は object だけを受ける
        var receiver = site.Column.Type;
        var takesObject = boxed || receiver != site.Column.Underlying || receiver.IsArray;
        // object object の変数に入れた値と、呼び出しの引数で object へ変換した値は、式の形が違う
        var value = RewriteSite.Captured(
            site.Value,
            boxed ? typeof(object) : site.Column.Underlying
        );

        return takesObject
            ? E.Call(
                site.Member,
                receiver.GetMethod(nameof(Equals), [typeof(object)])!,
                RewriteSite.As(value, typeof(object))
            )
            : E.Call(site.Member, receiver.GetMethod(nameof(Equals), [receiver])!, value);
    }

    private static RewriteRule InList(
        string id,
        string name,
        Func<Type, Type> declared,
        Func<Type, Array, object> create,
        bool needsSource = false
    ) =>
        new(
            id,
            List,
            $"{name} の Contains",
            _ => null,
            site =>
                site.Signed(
                    ContainsIn(
                        site,
                        declared(site.Column.Type),
                        create(
                            site.Column.Type,
                            RewriteSite.ArrayOf(site.Column.Type, site.Other, site.Value)
                        )
                    )
                )
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = needsSource,
        };

    private static RewriteRule LastOnly(
        string id,
        string description,
        Func<RewriteSite, Array, E> contains,
        bool needsSource = false
    ) =>
        new(
            id,
            List,
            description,
            _ => null,
            site =>
                site.Signed(
                    contains(site, RewriteSite.ArrayOf(site.Column.Type, site.Other, site.Value))
                )
        )
        {
            Operations = _ => RewriteRule.EqualityOperations,
            ComparesContentInCSharp = true,
            NeedsSourceRow = needsSource,
        };

    /// <summary>要素を引数にしたラムダを受ける一覧のメソッドの規則</summary>
    /// <param name="id">規則の名前</param>
    /// <param name="description">書き方</param>
    /// <param name="method">メソッドの名前</param>
    /// <param name="wider">列を広げて比べる要素の型（列と同じ型なら null）</param>
    private static RewriteRule Quantified(
        string id,
        string description,
        string method,
        Type? wider
    ) =>
        new(
            id,
            List,
            $"要素を引数にした {description}",
            column => wider is null ? null : Widens(column, wider),
            site =>
            {
                var type = wider is null ? site.Column.Type : site.Lift(wider);
                var compared = wider is null ? site.ComparedType : type;
                var element = E.Parameter(type, "p");
                var all = method == nameof(Enumerable.All);
                var left = RewriteSite.As(element, compared);
                var right = wider is null ? site.Left : Widened(site, wider);
                var body = all ? E.NotEqual(left, right) : E.Equal(left, right);
                E call = E.Call(
                    RewriteSite.Generic(typeof(Enumerable), method, 2, type),
                    RewriteSite.Captured(
                        RewriteSite.ArrayOf(
                            type,
                            wider is null ? site.Other : RewriteSite.ChangeType(site.Other, wider),
                            wider is null ? site.Value : RewriteSite.ChangeType(site.Value, wider)
                        ),
                        typeof(IEnumerable<>).MakeGenericType(type)
                    ),
                    E.Lambda(body, element)
                );

                return site.Signed(all ? E.Not(call) : call);
            }
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };

    /// <summary>EF Core の印（<c>EF.Constant</c>・<c>EF.Parameter</c>）を付けた List の <c>Contains</c> の規則</summary>
    /// <summary>値の一覧と列へ同じ decimal の変数を掛けた Contains</summary>
    /// <param name="id">規則の名前</param>
    /// <param name="description">説明</param>
    /// <param name="send">一覧の渡し方（一覧と、その型から式を作る）</param>
    private static RewriteRule ScaledList(
        string id,
        string description,
        Func<object, Type, E> send
    ) =>
        new(
            id,
            List,
            description,
            ComputesInDecimal,
            site =>
            {
                var type = site.Lift(typeof(decimal));
                var items = NewCollection(typeof(List<>))(
                    type,
                    RewriteSite.ArrayOf(
                        type,
                        AsDecimal(site.Other) * 1.2345678m,
                        AsDecimal(site.Value) * 1.2345678m
                    )
                );

                return site.Signed(
                    E.Call(
                        send(items, ListOf(type)),
                        nameof(List<object>.Contains),
                        null,
                        E.Multiply(
                            RewriteSite.As(site.Member, type),
                            RewriteSite.Captured(1.2345678m, type)
                        )
                    )
                );
            }
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            NeedsSourceRow = false,
        };

    private static RewriteRule MarkedList(string id, string marker) =>
        new(
            id,
            List,
            $"EF.{marker} で渡す List の Contains",
            _ => null,
            site =>
                site.Signed(
                    E.Call(
                        Marked(
                            marker,
                            NewCollection(typeof(List<>))(
                                site.Column.Type,
                                RewriteSite.ArrayOf(site.Column.Type, site.Other, site.Value)
                            ),
                            ListOf(site.Column.Type)
                        ),
                        nameof(List<object>.Contains),
                        null,
                        site.Member
                    )
                )
        )
        {
            Original = EitherOf,
            Operations = _ => RewriteRule.EqualityOperations,
            OnlyEfCore = true,
            NeedsSourceRow = false,
        };

    /// <summary>EF Core に値の渡し方を指示する印を付けた変数</summary>
    private static E Marked(string marker, object value, Type type) =>
        E.Call(
            typeof(EF).GetMethod(marker)!.MakeGenericMethod(type),
            RewriteSite.Captured(value, type)
        );

    /// <summary>decimal へ広げた列と値の両方へ、同じ計算をしてから比べる規則</summary>
    private static RewriteRule Computed(
        string id,
        string description,
        decimal operand,
        Func<E, E, E> compute,
        Func<decimal, decimal, decimal> computeValue,
        bool constant = false
    )
    {
        return new(
            id,
            ColumnSide,
            description,
            ComputesInDecimal,
            site =>
                site.Compare(
                    Side(site),
                    RewriteSite.Captured(
                        computeValue(AsDecimal(site.Value), operand),
                        site.Lift(typeof(decimal))
                    )
                )
        )
        {
            Key = Side,
            NeedsSourceRow = false,
        };

        E Side(RewriteSite site)
        {
            var type = site.Lift(typeof(decimal));

            return compute(
                RewriteSite.As(site.Member, type),
                constant ? E.Constant(operand, type) : RewriteSite.Captured(operand, type)
            );
        }
    }

    /// <summary>decimal で計算できない理由（decimal の列か、decimal へ広がる数の列なら null）</summary>
    private static string? ComputesInDecimal(RewriteColumn column) =>
        column.Underlying == typeof(decimal) ? null : Widens(column, typeof(decimal));

    private static decimal AsDecimal(object value) =>
        (decimal)RewriteSite.ChangeType(value, typeof(decimal));

    /// <summary>?? の右に書く値（列の型より細かい端数を持てる型なら、端数を足す）</summary>
    private static object Fallback(RewriteSite site) =>
        site.Other switch
        {
            DateTime time => time.AddTicks(1_234_567),
            TimeSpan time => time + TimeSpan.FromTicks(1),
            decimal number => number + 0.00005m,
            var other => other,
        };

    /// <summary>一覧の <c>Contains</c>（型が自分の <c>Contains</c> を持てばそれを、無ければ <c>Enumerable.Contains</c> を呼ぶ）</summary>
    private static E ContainsIn(RewriteSite site, Type declared, object items)
    {
        var receiver = RewriteSite.Captured(items, declared);
        var own = declared.IsArray
            ? null
            : declared.GetMethod(nameof(List<object>.Contains), [site.Column.Type]);

        return own is not null
            ? E.Call(receiver, own, site.Member)
            : E.Call(
                RewriteSite.Generic(
                    typeof(Enumerable),
                    nameof(Enumerable.Contains),
                    2,
                    site.Column.Type
                ),
                RewriteSite.As(receiver, typeof(IEnumerable<>).MakeGenericType(site.Column.Type)),
                site.Member
            );
    }

    /// <summary>一覧の 2 つの要素ごとの等値を <c>||</c> でつないだ条件</summary>
    private static E EitherOf(RewriteSite site) =>
        site.Signed(
            E.OrElse(
                E.Equal(
                    site.Left,
                    RewriteSite.As(
                        RewriteSite.Captured(site.Other, site.Column.Type),
                        site.ComparedType
                    )
                ),
                E.Equal(site.Left, site.Right)
            )
        );

    private static object Compiled(string method, Type type, Array items) =>
        RewriteSite
            .Generic(typeof(RewriteSets), method, 2, type)
            .Invoke(null, [items.GetValue(0), items.GetValue(1)])!;

    private static Type ListOf(Type type) => typeof(List<>).MakeGenericType(type);

    private static Func<Type, Array, object> NewCollection(Type definition) =>
        (type, items) => Activator.CreateInstance(definition.MakeGenericType(type), [items])!;

    private static E LocalTrue() => E.Equal(RewriteSite.Captured(1, typeof(int)), E.Constant(1));

    private static E KeyIs(RewriteSite site, int id) =>
        E.Equal(E.Property(site.Row, nameof(RewriteEntity.Id)), E.Constant(id));

    private static E ValueOf(RewriteSite site) => E.Property(site.Member, "Value");

    /// <summary>NULL を持てる列なら、NULL でない条件を前に付ける</summary>
    private static E NotNullAnd(RewriteSite site, E condition) =>
        site.Column.IsNullable ? E.AndAlso(site.NotNull, condition) : condition;

    private static E ToNullableDecimal(RewriteSite site) =>
        E.Convert(E.Convert(ValueOrSelf(site), typeof(decimal)), typeof(decimal?));

    private static E ValueOrSelf(RewriteSite site) =>
        site.Column.Type == site.Column.Underlying ? site.Member : ValueOf(site);

    /// <summary>NULL 許容を外した型の変数</summary>
    private static E Bare(RewriteSite site) => Bare(site, site.Value);

    private static E Bare(RewriteSite site, object value) =>
        RewriteSite.Captured(value, site.Column.Underlying);

    private static E Promote(RewriteSite site, E expression) =>
        site.Column.IsPromoted ? RewriteSite.As(expression, typeof(int)) : expression;

    private static E Widened(RewriteSite site, Type target) =>
        E.Convert(site.Member, site.Lift(target));

    private static E WidenedValue(RewriteSite site, Type target) =>
        RewriteSite.Captured(RewriteSite.ChangeType(site.Value, target), site.Lift(target));

    private static string? NullableValue(RewriteColumn column) =>
        !column.Type.IsValueType ? ReferenceType
        : column.IsNullable ? null
        : NotNullable;

    private static string? Widens(RewriteColumn column, Type target)
    {
        var from = column.Underlying;

        if (from == target)
        {
            return "もうその型";
        }

        var widens =
            target == typeof(long)
                ? column.IsInteger && from != typeof(ulong) || from == typeof(char)
            : target == typeof(double)
                ? column.IsInteger || from == typeof(char) || from == typeof(float)
            : column.IsInteger || from == typeof(char);

        return widens ? null : NoConversion;
    }

    private static string? PartnerProblem(RewriteColumn column) =>
        column.Partner is null ? NoPartner : null;

    /// <summary>2 つの列を、C# が比べる共通の型へ広げて比べる条件</summary>
    private static E PairOf(RewriteSite site, Type? target) =>
        PairWith(site, target, partner => E.Property(site.Row, partner.Property), site.Member);

    /// <summary><see cref="PairOf"/> と同じ答えの条件（列をメソッドで読むので、期待の計算だけに使う）</summary>
    private static E PairByRow(RewriteSite site, Type? target) =>
        PairWith(
            site,
            target,
            partner => Read(site.Row, partner.Property),
            Read(site.Row, site.Column.Property)
        );

    private static E Read(E row, PropertyInfo property) =>
        E.Convert(
            E.Call(
                E.Constant(property),
                typeof(PropertyInfo).GetMethod(nameof(PropertyInfo.GetValue), [typeof(object)])!,
                row
            ),
            property.PropertyType
        );

    private static E PairWith(RewriteSite site, Type? target, Func<RewriteColumn, E> read, E member)
    {
        var partner = ConditionRewriteTable.Get(site.Column.Partner!);
        var type = target ?? CommonType(site.Column, partner);

        if (!type.IsValueType)
        {
            return site.Compare(member, read(partner));
        }

        var lifted =
            site.Column.IsNullable || partner.IsNullable
                ? typeof(Nullable<>).MakeGenericType(type)
                : type;

        return site.Compare(RewriteSite.As(member, lifted), RewriteSite.As(read(partner), lifted));
    }

    private static Type CommonType(RewriteColumn left, RewriteColumn right)
    {
        if (left.Underlying == right.Underlying)
        {
            return left.IsPromoted ? typeof(int) : left.Underlying;
        }

        if (left.Underlying == typeof(double) || right.Underlying == typeof(double))
        {
            return typeof(double);
        }

        return left.Underlying == typeof(long) || right.Underlying == typeof(long)
            ? typeof(long)
            : typeof(int);
    }

    /// <summary>2,200 件の一覧の値（詰める値の後ろに、比べる値）</summary>
    /// <param name="site">書き換える前の条件</param>
    public static IEnumerable<object?> LargeListItems(RewriteSite site) =>
        [
            .. Enumerable.Range(0, LargeListCount - 1).Select(index => Filler(site.Column, index)),
            site.Value,
        ];

    /// <summary>大きい一覧に詰める、どの行も持たない値（作れない型なら null）</summary>
    private static object? Filler(RewriteColumn column, int index)
    {
        var type = column.Underlying;

        return type == typeof(int) ? 100_000 + index
            : type == typeof(long) ? 100_000L + index
            : type == typeof(uint) ? 100_000u + (uint)index
            : type == typeof(ulong) ? 100_000UL + (ulong)index
            // 列の小数の桁より細かい値（列の型で送ると丸まり、行に当たりうる）
            : type == typeof(decimal) ? index + 0.00005m
            : type == typeof(double) ? 100_000.5d + index
            : type == typeof(float) ? 100_000f + index
            : type == typeof(string) ? $"{TextEdges.KanjiNihon}{index}"
            : type == typeof(DateTime)
                ? new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(index)
            : null;
    }

    /// <summary>書式にした長さだけを比べると、値と違う行まで当たる列か</summary>
    private static bool ComparerWidens(RewriteColumn column)
    {
        var comparer = new RewriteLengthComparer<object>();

        return column.Values.Any(value =>
            column.Seeds.Any(seed =>
                seed is not null
                && !RewriteSets.ContentEquals(seed, value)
                && comparer.Equals(seed, value)
            )
        );
    }

    private static string Label(Type type) =>
        type == typeof(long) ? "long"
        : type == typeof(decimal) ? "decimal"
        : type == typeof(float) ? "float"
        : "double";

    extension(RewriteSite site)
    {
        /// <summary>列が NULL を持てるなら NULL でない条件、持てなければ真</summary>
        private E NotNullOrTrue() => site.Column.IsNullable ? site.NotNull : E.Constant(true);
    }
}
