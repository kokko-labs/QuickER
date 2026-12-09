using QuickER.Model;

namespace QuickER.Tests.TestSupport;

/// <summary>
/// 条件を外す印（<see cref="QueryParameter.OmitWhen"/>）のパラメータ（種の単位のクエリへの印と値の付け直しと、網羅の単位の <c>KQ{i}</c>）
/// </summary>
/// <remarks>
/// <para>
/// 種の単位：本流・使い回しと並び替え・列の型に入らない値・bigint と decimal の列で作り終えたクエリを読み、最も外側の AND の項
/// （AND の入れ子は平らにする）の原子にだけ出てくるパラメータに、別の乱数の列（<see cref="OmissionSeed"/>）で印を付け、引数を
/// null・空文字列（文字列の列のスカラー）・空のリスト（リスト）・元の値のどれかに付け直す。ほかの列の乱数の引き方は変えない。
/// 型の検査が断ると決まっている原子を持つクエリは触らない。
/// </para>
/// <para>
/// 網羅の単位：乱数を引かずに、列 <c>s</c>（NULL 許容の文字列）と <c>i32</c>（NULL 許容の int）の原子で、印 × 引数の形 × 原子の種類の
/// 意味のある組をどれも、単独の項と印の無い項と並べた形の両方で作る（<see cref="DslFuzzOmission"/> の次元表が数える）。
/// 印のあるパラメータを選択肢に使う OR 群も決まった形で作る（<see cref="DslFuzzOmission.OrGroupTable"/> が数える）。
/// パラメータは列で型を決めるので、値オブジェクトの単位では値オブジェクトの引数、値オブジェクトなしの単位では素の引数になる。
/// </para>
/// <para>
/// 作らない形（NOT の下の印・規則に合わない OR 群・種の単位の OR 群・リストと文字列でない値への「空なら外す」）は
/// <see cref="DslFuzzNotGenerated"/> に宣言する。
/// </para>
/// </remarks>
public sealed partial class DslFuzzGenerator
{
    /// <summary>条件を外す印の乱数の列の種（本流・ほかの追加の列と別にする）</summary>
    public static int OmissionSeed(int seed) => unchecked(seed * 7919 + 67867967);

    /// <summary>網羅の単位の条件を外すクエリのパラメータ名の接頭辞（<c>p</c>・<c>q</c>・<c>r</c>・<c>w</c>・<c>z</c>・<c>e</c> と重ねない）</summary>
    public const string OmissionParameterPrefix = "o";

    /// <summary>種の単位で、置き場所の合うパラメータに印を付ける割合（百分率）</summary>
    internal const int OmissionPercent = 30;

    /// <summary>
    /// 種の単位のクエリに条件を外す印を付けて引数を付け直したもの（印を付けないクエリはそのまま。並びと名前は変えない）
    /// </summary>
    /// <param name="queries">作り終えたクエリ</param>
    public List<DslQuery> WithOmissions(IReadOnlyList<DslQuery> queries) =>
        queries.Select(WithOmissions).ToList();

    private DslQuery WithOmissions(DslQuery query)
    {
        if (query.Atoms.Any(atom => atom.IsRejectedByTypeCheck))
        {
            return query;
        }

        var termAtoms = DslFuzz
            .TopLevelTerms(query.Condition)
            .OfType<DslAtom>()
            .ToHashSet(ReferenceEqualityComparer.Instance);

        // 置き場所の合うパラメータ：参照するどの原子も最も外側の AND の項そのもの（OR・NOT の中に出てくれば印を付けない）
        var eligible = query
            .Parameters.Where(parameter =>
                query
                    .Atoms.Where(atom => DslFuzz.ParameterOf(atom)?.Name == parameter.Name)
                    .All(termAtoms.Contains)
            )
            .ToList();
        var replaced = new Dictionary<string, DslParam>(StringComparer.Ordinal);

        foreach (var parameter in eligible)
        {
            // 乱数は置き場所の合うパラメータごとに必ず同じ数だけ引く（割合を変えても後ろのパラメータの引き方が変わらない）
            var flagged = _random.Next(100) < OmissionPercent;
            var flagDraw = _random.Next(2);
            var valueDraw = _random.Next(4);

            if (!flagged)
            {
                continue;
            }

            var emptyCapable = CanOmitEmpty(parameter);
            var flag =
                emptyCapable && flagDraw == 1
                    ? QueryParameterOmission.WhenNullOrEmpty
                    : QueryParameterOmission.WhenNull;
            replaced[parameter.Name] = (valueDraw, parameter.IsList, emptyCapable) switch
            {
                (0, true, _) => parameter with { Values = [], OmitWhen = flag, NullList = true },
                (0, false, _) => parameter with { Values = [null], OmitWhen = flag },
                (1, true, _) => parameter with { Values = [], OmitWhen = flag },
                (1, false, true) => parameter with { Values = [""], OmitWhen = flag },
                _ => parameter with { OmitWhen = flag },
            };
        }

        return replaced.Count == 0
            ? query
            : query.WithRendering(
                query.Name,
                query.Grouping,
                query.Spelling,
                ReplaceParameters(query.Condition, replaced)
            );
    }

    /// <summary>「null か空文字列なら外す」を付けられるパラメータか（文字列の列で、型を列か文字列の型トークンで決めるスカラー）</summary>
    private static bool CanOmitEmpty(DslParam parameter) =>
        !parameter.IsList
        && parameter.Column.Clr == DslClr.String
        && (parameter.ByColumn || parameter.TypeToken is null);

    /// <summary>条件のパラメータを名前で差し替える（構文木の形は同じ）</summary>
    private static DslNode ReplaceParameters(
        DslNode node,
        IReadOnlyDictionary<string, DslParam> replaced
    ) =>
        node switch
        {
            DslNot not => new DslNot(ReplaceParameters(not.Inner, replaced)),
            DslAnd and => new DslAnd(
                and.Items.Select(item => ReplaceParameters(item, replaced)).ToList()
            ),
            DslOr or => new DslOr(
                or.Items.Select(item => ReplaceParameters(item, replaced)).ToList()
            ),
            DslCompare { Operand: DslParam p } compare
                when replaced.TryGetValue(p.Name, out var r) => compare with
            {
                Operand = r,
            },
            DslLike { Operand: DslParam p } like when replaced.TryGetValue(p.Name, out var r) =>
                like with
                {
                    Operand = r,
                },
            DslMatch { Operand: DslParam p } match when replaced.TryGetValue(p.Name, out var r) =>
                match with
                {
                    Operand = r,
                },
            DslIn @in when replaced.TryGetValue(@in.List.Name, out var r) => @in with { List = r },
            _ => node,
        };

    /// <summary>引数の形（網羅の単位の組の 1 つの水準）</summary>
    private enum OmissionArgument
    {
        Null,
        EmptyString,
        Value,
        EmptyList,
    }

    /// <summary>
    /// 網羅の単位の条件を外すクエリ <c>KQ{i}</c>（印 × 引数の形 × 原子の種類の意味のある組ごとに、単独の項と印の無い項と並べた形の 2 つと、
    /// 全部の項が外れる 3 つの項・同じパラメータの 2 つの項・AND の入れ子の決まった形）
    /// </summary>
    /// <param name="columns">列（<c>s</c>＝NULL 許容の文字列と <c>i32</c>＝NULL 許容の int を持つこと）</param>
    public List<DslQuery> OmissionCoverageQueries(IReadOnlyList<DslColumn> columns)
    {
        var text = columns.Single(column => column.Name == "s" && column.Clr == DslClr.String);
        var integer = columns.Single(column => column.Name == "i32" && column.Clr == DslClr.Int32);
        var conditions = new List<DslNode>();
        var index = 0;

        foreach (
            var flag in new[]
            {
                QueryParameterOmission.WhenNull,
                QueryParameterOmission.WhenNullOrEmpty,
            }
        )
        {
            foreach (var kind in DslFuzzOmission.AtomKinds)
            {
                var isList = kind is DslFuzzOmission.AtomIn or DslFuzzOmission.AtomNotIn;

                // 「空なら外す」はリストに付けられない（生成の規則が断る＝作らない形の宣言）
                if (isList && flag == QueryParameterOmission.WhenNullOrEmpty)
                {
                    continue;
                }

                OmissionArgument[] arguments = isList
                    ? [OmissionArgument.Null, OmissionArgument.EmptyList, OmissionArgument.Value]
                    : [OmissionArgument.Null, OmissionArgument.EmptyString, OmissionArgument.Value];

                foreach (var argument in arguments)
                {
                    // 単独の項（外れれば全行）と、印の無い項と並べた形
                    conditions.Add(OmissionAtom(kind, flag, argument, text, integer, index++));
                    conditions.Add(
                        new DslAnd([
                            OmissionAtom(kind, flag, argument, text, integer, index++),
                            FixedTerm(integer),
                        ])
                    );
                }
            }
        }

        // 全部の項が外れる 3 つの項（印のある項だけ・全行）
        conditions.Add(
            new DslAnd([
                OmissionAtom(
                    DslFuzzOmission.AtomCompare,
                    QueryParameterOmission.WhenNull,
                    OmissionArgument.Null,
                    text,
                    integer,
                    index++
                ),
                OmissionAtom(
                    DslFuzzOmission.AtomLike,
                    QueryParameterOmission.WhenNullOrEmpty,
                    OmissionArgument.EmptyString,
                    text,
                    integer,
                    index++
                ),
                OmissionAtom(
                    DslFuzzOmission.AtomIn,
                    QueryParameterOmission.WhenNull,
                    OmissionArgument.Null,
                    text,
                    integer,
                    index++
                ),
            ])
        );

        // 印のある項だけで、外れる項と残る項が混ざる形（残る項だけで判定する）
        conditions.Add(
            new DslAnd([
                OmissionAtom(
                    DslFuzzOmission.AtomCompare,
                    QueryParameterOmission.WhenNull,
                    OmissionArgument.Null,
                    text,
                    integer,
                    index++
                ),
                OmissionAtom(
                    DslFuzzOmission.AtomMatch,
                    QueryParameterOmission.WhenNullOrEmpty,
                    OmissionArgument.Value,
                    text,
                    integer,
                    index++
                ),
            ])
        );

        // 同じパラメータを 2 つの項で使う形（外れるときは両方の項が外れる・残るときは両方の項が残る）
        foreach (var argument in new[] { OmissionArgument.EmptyString, OmissionArgument.Value })
        {
            var shared = OmissionParameter(
                text,
                QueryParameterOmission.WhenNullOrEmpty,
                argument,
                isList: false
            );
            conditions.Add(
                new DslAnd([
                    new DslMatch(DslMatchKind.StartsWith, false, shared) { Column = text },
                    new DslLike(true, shared) { Column = text },
                ])
            );
        }

        // AND の入れ子（平らにした項のうち、印のある項だけが外れる）
        conditions.Add(
            new DslAnd([
                new DslAnd([
                    OmissionAtom(
                        DslFuzzOmission.AtomMatch,
                        QueryParameterOmission.WhenNull,
                        OmissionArgument.Null,
                        text,
                        integer,
                        index++
                    ),
                    FixedTerm(integer),
                ]),
                OmissionAtom(
                    DslFuzzOmission.AtomNotIn,
                    QueryParameterOmission.WhenNull,
                    OmissionArgument.Value,
                    text,
                    integer,
                    index++
                ),
            ])
        );

        // OR 群（OmissionOrGroups の形。最も外側の AND の項で、選択肢の残り方・形・パラメータの数を DslFuzzOmission.OrGroupTable が数える）
        conditions.AddRange(OmissionOrGroups(text, integer));

        // 一覧と件数を交互にする（件数は外れた形の全行の数をそのまま比べる）
        return conditions
            .Select(
                (condition, i) =>
                    new DslQuery
                    {
                        Name = $"KQ{i}",
                        Condition = condition,
                        Spelling = SpellingAt(i),
                        Returns = i % 2 == 0 ? QueryReturnShape.List : QueryReturnShape.Count,
                        IsAtomQuery = false,
                    }
            )
            .ToList();
    }

    /// <summary>
    /// 印のある原子 1 つ（比較は番号で int と文字列の列を回す。「空なら外す」と空文字列は文字列の列。否定と演算子・一致の種類は番号で回す）
    /// </summary>
    private DslAtom OmissionAtom(
        string kind,
        QueryParameterOmission flag,
        OmissionArgument argument,
        DslColumn text,
        DslColumn integer,
        int index
    )
    {
        var negated = index % 2 == 1;

        switch (kind)
        {
            case DslFuzzOmission.AtomCompare:
            {
                var onText =
                    flag == QueryParameterOmission.WhenNullOrEmpty
                    || argument == OmissionArgument.EmptyString
                    || index % 4 < 2;
                var column = onText ? text : integer;
                DslOp[] ops = onText
                    ? [DslOp.Eq, DslOp.Ne]
                    : [DslOp.Eq, DslOp.Ne, DslOp.Lt, DslOp.Ge];
                return new DslCompare(
                    ops[index % ops.Length],
                    OmissionParameter(column, flag, argument, isList: false)
                )
                {
                    Column = column,
                };
            }

            case DslFuzzOmission.AtomMatch:
                return new DslMatch(
                    Enum.GetValues<DslMatchKind>()[index % Enum.GetValues<DslMatchKind>().Length],
                    negated,
                    OmissionParameter(text, flag, argument, isList: false)
                )
                {
                    Column = text,
                };

            case DslFuzzOmission.AtomLike:
                return new DslLike(negated, OmissionParameter(text, flag, argument, isList: false))
                {
                    Column = text,
                };

            default:
            {
                var column = index % 4 < 2 ? integer : text;
                return new DslIn(
                    kind == DslFuzzOmission.AtomNotIn,
                    OmissionParameter(column, flag, argument, isList: true)
                )
                {
                    Column = column,
                };
            }
        }
    }

    /// <summary>印のあるパラメータ（列で型を決める。値は値のプールの先頭の null でない値から番号で取る）</summary>
    private DslParam OmissionParameter(
        DslColumn column,
        QueryParameterOmission flag,
        OmissionArgument argument,
        bool isList
    )
    {
        var name = parameterPrefix + _parameterIndex++;
        var pool = DslFuzz.OperandPool(column).Where(value => value is not "").ToList();
        var first = pool[_parameterIndex % pool.Count];
        var second = pool[(_parameterIndex + 1) % pool.Count];

        return argument switch
        {
            OmissionArgument.Null when isList => new DslParam(name, [], true, true, column)
            {
                OmitWhen = flag,
                NullList = true,
            },
            OmissionArgument.Null => new DslParam(name, [null], false, true, column)
            {
                OmitWhen = flag,
            },
            OmissionArgument.EmptyList => new DslParam(name, [], true, true, column)
            {
                OmitWhen = flag,
            },
            OmissionArgument.EmptyString => new DslParam(name, [""], false, true, column)
            {
                OmitWhen = flag,
            },
            _ when isList => new DslParam(name, [first, second], true, true, column)
            {
                OmitWhen = flag,
            },
            _ => new DslParam(name, [first], false, true, column) { OmitWhen = flag },
        };
    }

    /// <summary>
    /// 網羅の単位の OR 群の条件（選択肢ごとに違うパラメータの群と、全部の選択肢が同じパラメータの群。選択肢の形は原子・AND・NOT）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 違うパラメータの群は、<c>i32</c> の比較・<c>s</c> の NULL でない判定と文字列一致の AND・<c>i32</c> の IN の NOT の 3 つの選択肢を、
    /// 全部残る・原子と NOT が外れる・AND が外れて空のリストの NOT IN が残る・全部外れるの 4 つの引数で作る（全部外れる形は単独と、
    /// 印の無い項と並べた形）。同じパラメータの群は、<c>i32</c> と <c>s</c>（「空なら外す」）で全部残る・全部外れるを作る。
    /// どの選択肢もちょうど 1 つの印のあるパラメータを使う（置ける場所の規則に合う形だけ）。
    /// </para>
    /// </remarks>
    private IEnumerable<DslNode> OmissionOrGroups(DslColumn text, DslColumn integer)
    {
        DslNode Different(
            OmissionArgument compare,
            OmissionArgument match,
            QueryParameterOmission matchFlag,
            OmissionArgument list
        ) =>
            new DslOr([
                new DslCompare(
                    DslOp.Ge,
                    OmissionParameter(
                        integer,
                        QueryParameterOmission.WhenNull,
                        compare,
                        isList: false
                    )
                )
                {
                    Column = integer,
                },
                new DslAnd([
                    new DslNullCheck(true) { Column = text },
                    new DslMatch(
                        DslMatchKind.Contains,
                        false,
                        OmissionParameter(text, matchFlag, match, isList: false)
                    )
                    {
                        Column = text,
                    },
                ]),
                new DslNot(
                    new DslIn(
                        false,
                        OmissionParameter(
                            integer,
                            QueryParameterOmission.WhenNull,
                            list,
                            isList: true
                        )
                    )
                    {
                        Column = integer,
                    }
                ),
            ]);

        // 全部残る
        yield return Different(
            OmissionArgument.Value,
            OmissionArgument.Value,
            QueryParameterOmission.WhenNull,
            OmissionArgument.Value
        );

        // 原子と NOT が外れ、AND だけが残る
        yield return new DslAnd([
            Different(
                OmissionArgument.Null,
                OmissionArgument.Value,
                QueryParameterOmission.WhenNullOrEmpty,
                OmissionArgument.Null
            ),
            FixedTerm(integer),
        ]);

        // AND が外れ（空文字列）、原子と空のリストの NOT IN（全行）が残る
        yield return Different(
            OmissionArgument.Value,
            OmissionArgument.EmptyString,
            QueryParameterOmission.WhenNullOrEmpty,
            OmissionArgument.EmptyList
        );

        // 全部外れる（単独なら全行・印の無い項と並べれば印の無い項だけ）
        yield return Different(
            OmissionArgument.Null,
            OmissionArgument.Null,
            QueryParameterOmission.WhenNull,
            OmissionArgument.Null
        );
        yield return new DslAnd([
            FixedTerm(integer),
            Different(
                OmissionArgument.Null,
                OmissionArgument.EmptyString,
                QueryParameterOmission.WhenNullOrEmpty,
                OmissionArgument.Null
            ),
        ]);

        // 全部の選択肢が同じパラメータ（そのパラメータの if の 1 つの Where）
        foreach (var argument in new[] { OmissionArgument.Value, OmissionArgument.Null })
        {
            var shared = OmissionParameter(
                integer,
                QueryParameterOmission.WhenNull,
                argument,
                isList: false
            );
            yield return new DslOr([
                new DslCompare(DslOp.Eq, shared) { Column = integer },
                new DslAnd([
                    new DslNullCheck(true) { Column = integer },
                    new DslCompare(DslOp.Gt, shared) { Column = integer },
                ]),
                new DslNot(new DslCompare(DslOp.Ge, shared) { Column = integer }),
            ]);
        }

        foreach (var argument in new[] { OmissionArgument.Value, OmissionArgument.EmptyString })
        {
            var shared = OmissionParameter(
                text,
                QueryParameterOmission.WhenNullOrEmpty,
                argument,
                isList: false
            );
            yield return new DslAnd([
                FixedTerm(integer),
                new DslOr([
                    new DslMatch(DslMatchKind.StartsWith, false, shared) { Column = text },
                    new DslAnd([
                        new DslMatch(DslMatchKind.EndsWith, false, shared) { Column = text },
                        new DslCompare(DslOp.Ne, shared) { Column = text },
                    ]),
                    new DslNot(new DslLike(false, shared) { Column = text }),
                ]),
            ]);
        }
    }

    /// <summary>印の無いパラメータの項（印のある項と並べる）</summary>
    private DslCompare FixedTerm(DslColumn integer)
    {
        var pool = DslFuzz.OperandPool(integer);
        var name = parameterPrefix + _parameterIndex++;

        return new DslCompare(
            DslOp.Ne,
            new DslParam(name, [pool[_parameterIndex % pool.Count]], false, true, integer)
        )
        {
            Column = integer,
        };
    }
}
