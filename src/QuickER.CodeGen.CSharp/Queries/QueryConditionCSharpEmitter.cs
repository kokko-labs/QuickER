using System.Globalization;
using System.Text;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp.Queries;

/// <summary>条件式の列が生成コード上でどう見えるか（プロパティ名・型・値オブジェクト情報）</summary>
/// <param name="PropertyName">生成エンティティ上のプロパティ名</param>
/// <param name="UnderlyingTypeName">素の C# 型名（値オブジェクトなら内包値の型。null 許容 <c>?</c> は含まない）</param>
/// <param name="ValueObjectClassName">値オブジェクト列の VO クラス名（VO でなければ null）</param>
/// <param name="IsNullable">NULL 許容列かどうか</param>
/// <param name="IsUnderlyingReferenceType">素の C# 型が参照型か（射影 DTO の非 NULL プロパティ初期化子の要否判定と、NULL 許容値型列の IN リスト持ち上げ要否の判定に使う）</param>
/// <param name="IsGuidKeyValueObject">GuidKey の値オブジェクトか（部分一致のメソッドを持たないため、完全一致以外の文字列一致を型の検査で断る）</param>
public sealed record QueryColumnBinding(
    string PropertyName,
    string UnderlyingTypeName,
    string? ValueObjectClassName,
    bool IsNullable,
    bool IsUnderlyingReferenceType,
    bool IsGuidKeyValueObject
);

/// <summary>
/// 名前付きクエリ条件（ミニ DSL）の構文木から C# のラムダ式（述語）テキストを生成するエミッタ
/// </summary>
/// <remarks>
/// <para>
/// 生成するのは <c>Query().Where(...)</c> に渡す単一の式で、QuickER 版 Repository（ADO）の
/// SqlExpressionTranslator と EF Core の双方が翻訳できる形に限定する：
/// 比較・論理結合・否定・null 判定・文字列 Contains / StartsWith / EndsWith・コレクション Contains（IN）。
/// 方言 SQL への翻訳は実行時にランタイム側が行うため、このエミッタに方言分岐はない。
/// </para>
/// <para>
/// 値オブジェクト（VO）列は「VO 同士の比較」（<c>e.Prop == VoClass.Create(値)</c>）で出力する。
/// ADO 側はパラメータ化時に素値へ開き、EF Core 側はコンバータで列型へ写すため両系統で翻訳できる。
/// IN のリストパラメータのみ、行ごとの生成を避けるためメソッド冒頭で VO リストへ持ち上げる
/// （<see cref="EmitResult.PreludeLines"/>）。
/// </para>
/// </remarks>
public static class QueryConditionCSharpEmitter
{
    /// <summary>エミット結果（ラムダ本体と、ラムダより前に置く前置文と、省略できるパラメータの項）</summary>
    /// <param name="Lambda">
    /// ラムダ式のテキスト（例: <c>e =&gt; e.CustomerId == customerId</c>）。省略できるパラメータの項を分けたときは残りの項だけの
    /// ラムダで、全部の項を分けたときは null
    /// </param>
    /// <param name="PreludeLines">メソッド本体の先頭へ置く文（VO リストの持ち上げ等。不要なら空）</param>
    public sealed record EmitResult(string? Lambda, IReadOnlyList<string> PreludeLines)
    {
        /// <summary>
        /// 省略できるパラメータの項のブロック（最も外側の AND の項に最初に出てきた順。分けなかったときは空）
        /// </summary>
        public IReadOnlyList<OptionalBlock> OptionalBlocks { get; init; } = [];

        /// <summary>組み立て中のクエリを置く局所変数の名前（<see cref="OptionalBlocks"/> が空でないときに使う）</summary>
        public string QueryVariable { get; init; } = "query";
    }

    /// <summary>値があるときだけクエリへ足す条件のブロック（<see cref="OptionalTermBlock"/> か <see cref="OptionalAnyOfBlock"/>）</summary>
    public abstract record OptionalBlock;

    /// <summary>省略できるパラメータ 1 つ分の項（値があるときだけ足す条件）</summary>
    /// <param name="ParameterName">パラメータの名前</param>
    /// <param name="OmitWhen">省略の印（<see cref="QueryParameterOmission.Never"/> は来ない）</param>
    /// <param name="ValueVariable">null でない値を受けるパターンの変数の名前</param>
    /// <param name="PreludeLines">if の中でラムダより前に置く文（リストの持ち上げ。不要なら空）</param>
    /// <param name="Lambda">
    /// その項のラムダ式のテキスト（同じパラメータの項が 2 つ以上なら AND で結んだもの。<see cref="OptionalAnyOfBlock"/> の選択肢なら、
    /// そのパラメータの選択肢を OR で結んだもの）
    /// </param>
    public sealed record OptionalTermBlock(
        string ParameterName,
        QueryParameterOmission OmitWhen,
        string ValueVariable,
        IReadOnlyList<string> PreludeLines,
        string Lambda
    ) : OptionalBlock;

    /// <summary>2 つ以上の省略できるパラメータを選択肢に持つ OR 群の項（値のある選択肢だけを OR で結んで足す条件）</summary>
    /// <param name="Variable">選択肢を OR で結んだ述語を溜める局所変数の名前</param>
    /// <param name="Alternatives">パラメータごとの選択肢（OR 群に最初に出てきた順）</param>
    /// <remarks>
    /// 値の無いパラメータの選択肢を外し、全部の選択肢が外れたら項ごと外す。選択肢はどれも省略できるパラメータちょうど 1 つだけを使う
    /// （<see cref="QueryConditionParser"/> の置き場所の検証）ので、外した後の条件は残った選択肢の OR と同じ意味になる。
    /// </remarks>
    public sealed record OptionalAnyOfBlock(
        string Variable,
        IReadOnlyList<OptionalTermBlock> Alternatives
    ) : OptionalBlock;

    /// <summary>検証済みの構文木からラムダ式テキストを生成する</summary>
    /// <param name="root">検証済み（列・パラメータ解決済み）の構文木</param>
    /// <param name="columns">列 ID → 生成コード上の列情報</param>
    /// <param name="parameterNames">ラムダ変数名の衝突回避に使う、メソッド引数名の一覧</param>
    /// <param name="parameterValueObjects">
    /// VO 型で型付けされたパラメータの「名前 → VO クラス名」対応（列参照型付け）。
    /// 条件列と同じ VO 型のパラメータは <c>Create</c> で包まず直接比較する。null は VO 型パラメータなし
    /// </param>
    /// <param name="parameterTypeNames">
    /// VO 型でないパラメータの「名前 → 生成メソッド上の要素の C# 型名」対応。VO 列の IN でリストを VO へ
    /// 持ち上げるとき、要素型が VO の内包型と違えば暗黙変換が効くラムダで包むのに使う。null は型情報なし
    /// （メソッドグループのまま出す）
    /// </param>
    /// <param name="parameterOmissions">
    /// 省略の印のあるパラメータの「名前 → 印」対応。最も外側の AND の項のうち、これらのパラメータを使う項はラムダから外し、
    /// <see cref="EmitResult.OptionalBlocks"/> へパラメータごとに分ける。null か、印のあるパラメータを使う項が無ければ分けない
    /// （出力は印の無いクエリと同じ）
    /// </param>
    public static EmitResult Emit(
        ConditionNode root,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columns,
        IReadOnlyCollection<string> parameterNames,
        IReadOnlyDictionary<string, string>? parameterValueObjects = null,
        IReadOnlyDictionary<string, string>? parameterTypeNames = null,
        IReadOnlyDictionary<string, QueryParameterOmission>? parameterOmissions = null
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(parameterNames);

        var lambdaVar = PickLambdaVariable(parameterNames);
        var valueObjects =
            parameterValueObjects
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var typeNames =
            parameterTypeNames ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var (fixedTerms, optionalGroups) = SplitTopLevelTerms(root, parameterOmissions);

        // 局所変数が避ける名前。列の値オブジェクトの型も入れる（{パラメータ}Value の変数が、条件に書く {型}.Create の型を隠さない。
        // パラメータの値オブジェクトの型は、条件の式に書かないので要らない）
        var avoided = new HashSet<string>(parameterNames, StringComparer.Ordinal);
        avoided.UnionWith(
            columns.Values.Select(column => column.ValueObjectClassName).OfType<string>()
        );

        if (optionalGroups.Count == 0)
        {
            var prelude = new List<string>();
            var body = Visit(
                root,
                new Context(lambdaVar, columns, prelude, valueObjects, typeNames, avoided)
            );
            return new EmitResult($"{lambdaVar} => {body}", prelude);
        }

        return EmitSplit(
            fixedTerms,
            optionalGroups,
            lambdaVar,
            columns,
            avoided,
            valueObjects,
            typeNames
        );
    }

    /// <summary>省略できるパラメータの項を分けたエミット結果を組み立てる</summary>
    /// <remarks>
    /// <para>
    /// 局所変数の名前（クエリの変数・OR 群の述語の変数・パラメータごとの値の変数）は、項をエミットする前にブロックの順に決めて、
    /// 持ち上げの変数が避ける名前に入れる。どれも引数名・値オブジェクトの型・ほかの局所変数とぶつかる限り <c>_</c> を後置する（持ち上げの変数と同じ規則。
    /// 予約するパラメータ名は増やさない）。if の条件のパターンの変数はメソッドの本体の範囲に入るので、同じパラメータが 2 つのブロックに
    /// 出るときも別の名前にする。OR 群の述語の変数は <c>anyOf</c>・<c>anyOf2</c>…を基本の名前にする。
    /// </para>
    /// <para>
    /// 文字列のリテラルの持ち上げはメソッドの冒頭（定数なので値の有無に依らない）、リストの持ち上げは if の中に置く。リストの持ち上げを
    /// 冒頭に置くと、null のリストを <c>Select</c> して例外になる。if の中のラムダは、パラメータの代わりにパターンの変数（null でない型）を
    /// 捕まえるので、ラムダが捕まえる値の形は印の無いクエリと同じになる。
    /// </para>
    /// </remarks>
    private static EmitResult EmitSplit(
        IReadOnlyList<ConditionNode> fixedTerms,
        IReadOnlyList<OptionalGroup> optionalGroups,
        string lambdaVar,
        IReadOnlyDictionary<Guid, QueryColumnBinding> columns,
        IReadOnlyCollection<string> avoided,
        IReadOnlyDictionary<string, string> valueObjects,
        IReadOnlyDictionary<string, string> typeNames
    )
    {
        var taken = new HashSet<string>(avoided, StringComparer.Ordinal);
        var queryVariable = ClaimLocalName("query", taken);
        var anyOfCount = 0;
        var groupVariables = optionalGroups
            .Select(group =>
                (
                    AnyOf: group.IsAnyOf
                        ? ClaimLocalName(
                            ++anyOfCount == 1
                                ? "anyOf"
                                : "anyOf" + anyOfCount.ToString(CultureInfo.InvariantCulture),
                            taken
                        )
                        : null,
                    Values: group
                        .Parts.Select(part => ClaimLocalName(part.Parameter + "Value", taken))
                        .ToList()
                )
            )
            .ToList();

        var prelude = new List<string>();
        var context = new Context(lambdaVar, columns, prelude, valueObjects, typeNames, taken);
        var fixedLambda =
            fixedTerms.Count == 0
                ? null
                : $"{lambdaVar} => {Visit(Combine(fixedTerms, LogicalOperator.And), context)}";

        var blocks = new List<OptionalBlock>();

        for (var i = 0; i < optionalGroups.Count; i++)
        {
            var group = optionalGroups[i];
            var (anyOfVariable, valueVariables) = groupVariables[i];

            // 単独の項のブロックは同じパラメータの項を AND で、OR 群の選択肢は同じパラメータの選択肢を OR で結ぶ
            var parts = group
                .Parts.Select(
                    (part, j) =>
                    {
                        var blockPrelude = new List<string>();
                        var body = Visit(
                            Combine(
                                part.Nodes,
                                group.IsAnyOf ? LogicalOperator.Or : LogicalOperator.And
                            ),
                            context with
                            {
                                ListPreludeLines = blockPrelude,
                                RenamedParameter = part.Parameter,
                                RenamedTo = valueVariables[j],
                            }
                        );
                        return new OptionalTermBlock(
                            part.Parameter,
                            part.OmitWhen,
                            valueVariables[j],
                            blockPrelude,
                            $"{lambdaVar} => {body}"
                        );
                    }
                )
                .ToList();

            blocks.Add(
                anyOfVariable is null ? parts[0] : new OptionalAnyOfBlock(anyOfVariable, parts)
            );
        }

        return new EmitResult(fixedLambda, prelude)
        {
            OptionalBlocks = blocks,
            QueryVariable = queryVariable,
        };
    }

    /// <summary>省略できるパラメータの項のブロック 1 つ分の振り分け（単独のパラメータの項か、OR 群）</summary>
    /// <param name="IsAnyOf">2 つ以上の省略できるパラメータを選択肢に持つ OR 群か</param>
    private sealed record OptionalGroup(bool IsAnyOf)
    {
        /// <summary>
        /// パラメータごとの節（単独のパラメータの項なら 1 つで、節はそのパラメータの項。OR 群ならパラメータごとで、節はその選択肢）
        /// </summary>
        public List<OptionalPart> Parts { get; } = [];
    }

    /// <summary>省略できるパラメータ 1 つと、それだけに依る節</summary>
    /// <param name="Parameter">パラメータの名前</param>
    /// <param name="OmitWhen">省略の印</param>
    /// <param name="Nodes">節（最も外側の AND の項か、OR 群の選択肢。出てきた順）</param>
    private sealed record OptionalPart(
        string Parameter,
        QueryParameterOmission OmitWhen,
        List<ConditionNode> Nodes
    );

    /// <summary>
    /// 最も外側の AND の項を、印のあるパラメータを使わない項と、印のあるパラメータの項のブロック（最初に出てきた順）に分ける
    /// </summary>
    /// <remarks>
    /// <para>
    /// 印のあるパラメータを 1 つだけ使う項（原子と、どの選択肢も同じパラメータを使う OR 群）は、そのパラメータの単独のブロックへ入れる。
    /// 2 つ以上を使う項は OR 群で、選択肢をそれぞれが使うパラメータの節へ振り分けた OR 群のブロックにする。
    /// </para>
    /// <para>
    /// 印のあるパラメータを置ける場所（最も外側の AND の項と、項になっている OR 群の選択肢で、選択肢はパラメータちょうど 1 つ）は、
    /// 検証（<see cref="QueryConditionParser"/> の置き場所の規則）が保証する。保証の外の形は <see cref="InvalidOperationException"/> で断る。
    /// </para>
    /// </remarks>
    private static (List<ConditionNode> Fixed, List<OptionalGroup> Optional) SplitTopLevelTerms(
        ConditionNode root,
        IReadOnlyDictionary<string, QueryParameterOmission>? omissions
    )
    {
        var fixedTerms = new List<ConditionNode>();
        var optional = new List<OptionalGroup>();

        if (omissions is null || omissions.Count == 0)
        {
            return (fixedTerms, optional);
        }

        foreach (var term in QueryConditionTerms.FlattenAnd(root))
        {
            var used = OmittableParameters(term, omissions);

            if (used.Count == 0)
            {
                fixedTerms.Add(term);
                continue;
            }

            if (used.Count == 1)
            {
                var single = optional.Find(group =>
                    !group.IsAnyOf && group.Parts[0].Parameter == used[0]
                );

                if (single is null)
                {
                    single = new OptionalGroup(IsAnyOf: false);
                    single.Parts.Add(new OptionalPart(used[0], omissions[used[0]], []));
                    optional.Add(single);
                }

                single.Parts[0].Nodes.Add(term);
                continue;
            }

            var anyOf = new OptionalGroup(IsAnyOf: true);

            foreach (var alternative in QueryConditionTerms.FlattenOr(term))
            {
                var parameter = OmittableParameters(alternative, omissions) is [var only]
                    ? only
                    : throw new InvalidOperationException(
                        "An alternative of an OR group with omittable parameters must use exactly one omittable parameter."
                    );
                var part = anyOf.Parts.Find(p => p.Parameter == parameter);

                if (part is null)
                {
                    part = new OptionalPart(parameter, omissions[parameter], []);
                    anyOf.Parts.Add(part);
                }

                part.Nodes.Add(alternative);
            }

            optional.Add(anyOf);
        }

        return (fixedTerms, optional);
    }

    /// <summary>節が使う印のあるパラメータ（解決済みの名前・最初に出てきた順・重複なし）</summary>
    private static List<string> OmittableParameters(
        ConditionNode node,
        IReadOnlyDictionary<string, QueryParameterOmission> omissions
    ) =>
        QueryConditionTerms
            .ParameterOperands(node)
            .Select(operand => operand.ResolvedName)
            .OfType<string>()
            // 印の無いパラメータは辞書に無いか Never（既定値）
            .Where(name => omissions.GetValueOrDefault(name) != QueryParameterOmission.Never)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>節を左結合の AND か OR で結ぶ（節が 1 つならその節）</summary>
    private static ConditionNode Combine(IReadOnlyList<ConditionNode> nodes, LogicalOperator op) =>
        nodes
            .Skip(1)
            .Aggregate(
                nodes[0],
                (left, right) =>
                    new LogicalNode
                    {
                        Operator = op,
                        Left = left,
                        Right = right,
                    }
            );

    /// <summary>引数名・ほかの局所変数とぶつからない局所変数の名前を決めて、使用済みに足す</summary>
    private static string ClaimLocalName(string baseName, HashSet<string> taken)
    {
        var candidate = baseName;

        while (!taken.Add(candidate))
        {
            candidate += "_";
        }

        return candidate;
    }

    /// <summary>引数名と衝突しないラムダ変数名（e, e1, e2, ...）を選ぶ（並び順・射影の選択式でも同じ変数名を使うため公開）</summary>
    public static string PickLambdaVariable(IReadOnlyCollection<string> parameterNames)
    {
        if (!parameterNames.Contains("e"))
        {
            return "e";
        }

        for (var i = 1; ; i++)
        {
            var candidate = "e" + i.ToString(CultureInfo.InvariantCulture);

            if (!parameterNames.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>エミット中の共有状態（ラムダ変数名・列情報・前置文の収集先・パラメータの型・使用済み名）</summary>
    private sealed record Context(
        string LambdaVar,
        IReadOnlyDictionary<Guid, QueryColumnBinding> Columns,
        List<string> PreludeLines,
        IReadOnlyDictionary<string, string> ParameterValueObjects,
        IReadOnlyDictionary<string, string> ParameterTypeNames,
        IReadOnlyCollection<string> TakenNames
    )
    {
        /// <summary>リストの持ち上げを置く先（省略できるパラメータの if の中。null はメソッドの冒頭）</summary>
        public List<string>? ListPreludeLines { get; init; }

        /// <summary>別の名前で書くパラメータ（省略できるパラメータの if の中で、パターンの変数へ差し替える）</summary>
        public string? RenamedParameter { get; init; }

        /// <summary><see cref="RenamedParameter"/> の代わりに書く名前</summary>
        public string? RenamedTo { get; init; }

        /// <summary>パラメータを式に書くときの名前（差し替えの対象なら差し替えた名前）</summary>
        /// <param name="parameterName">解決済みのパラメータ名</param>
        public string Render(string parameterName) =>
            parameterName == RenamedParameter ? RenamedTo! : parameterName;

        /// <summary>持ち上げ済みのリスト（初期化式 → ローカル変数名）</summary>
        private readonly Dictionary<string, string> _liftedLists = new(StringComparer.Ordinal);

        /// <summary>パラメータが指定 VO クラスで型付けされているか（列参照型付けの直接比較判定）</summary>
        public bool IsParameterOfValueObject(string parameterName, string valueObjectClassName) =>
            ParameterValueObjects.TryGetValue(parameterName, out var vo)
            && vo == valueObjectClassName;

        /// <summary>
        /// IN のリストをメソッド冒頭のローカル変数へ持ち上げ、その変数名を返す。名前は
        /// <c>{パラメータ名}Values</c> を基本に、メソッド引数名・別の持ち上げ変数と衝突する限り <c>_</c> を後置する
        /// （引数と衝突すると CS0136、別の持ち上げと衝突すると CS0128）。同じ初期化式は 1 文にまとめて同じ変数を返し、
        /// 同じパラメータでも初期化式が違えば（VO クラスの違う 2 列に使ったとき）別の変数にする
        /// </summary>
        /// <param name="parameterName">持ち上げるリストパラメータの名前</param>
        /// <param name="initializer">ローカル変数の初期化式</param>
        public string LiftList(string parameterName, string initializer)
        {
            if (_liftedLists.TryGetValue(initializer, out var existing))
            {
                return existing;
            }

            var candidate = parameterName + "Values";

            while (TakenNames.Contains(candidate) || _liftedLists.ContainsValue(candidate))
            {
                candidate += "_";
            }

            _liftedLists.Add(initializer, candidate);
            (ListPreludeLines ?? PreludeLines).Add($"var {candidate} = {initializer};");
            return candidate;
        }

        /// <summary>持ち上げ済みの文字列のリテラル（値 → ローカル変数名）</summary>
        private readonly Dictionary<string, string> _liftedLiterals = new(StringComparer.Ordinal);

        /// <summary>
        /// 文字列のリテラルをメソッド冒頭のローカル変数へ持ち上げ、その変数名を返す。名前は <c>literal{番号}</c>（出てきた順）を
        /// 基本に、メソッド引数名・ほかの持ち上げ変数と衝突する限り <c>_</c> を後置する。同じ値は同じ変数を返す
        /// </summary>
        /// <remarks>
        /// ラムダの中に定数のまま書くと、EF Core は SQL の文字列リテラルへ書き、<c>IsUnicode(false)</c> の列と比べるときは
        /// <c>N</c> を付けない。SQL Server は ASCII の外の文字を <c>?</c> へ置き換えてから比べるので、化けた値の行に一致する。
        /// ローカル変数にすると EF Core はパラメータにし、値が列の型に入らないパラメータは
        /// <c>SqlServerQueryParameterInterceptor</c> が値の型で束縛する。QuickER 版とインメモリの答えは変わらない。
        /// </remarks>
        /// <param name="value">リテラルの値</param>
        public string LiftStringLiteral(string value) => LiftLiteral(RenderStringLiteral(value));

        /// <summary>
        /// float の列と比べる数値のリテラル（サフィックス <c>f</c> つきの C# のリテラル）を、文字列のリテラルと同じくメソッド冒頭の
        /// ローカル変数へ持ち上げ、その変数名を返す
        /// </summary>
        /// <remarks>
        /// ラムダの中に定数のまま書くと、EF Core の PostgreSQL のプロバイダは定数を倍精度の数として SQL へ書き、列を倍精度へ広げて
        /// 比べるので、<c>0.1f</c> のように 2 進で丸まる値が単精度の値と一致しない。ローカル変数にすると EF Core はパラメータ（単精度）で
        /// 送り、C# と同じ答えになる。QuickER 版とインメモリの答えは変わらない。double の列のリテラルは定数のままで C# と同じ答えなので
        /// 持ち上げない。
        /// </remarks>
        /// <param name="literal">サフィックスつきの C# の数値リテラル</param>
        public string LiftFloatLiteral(string literal) => LiftLiteral(literal);

        /// <summary>
        /// C# のリテラルをメソッド冒頭のローカル変数へ持ち上げ、その変数名を返す。名前は <c>literal{番号}</c>（出てきた順）を基本に、
        /// メソッド引数名・ほかの持ち上げ変数と衝突する限り <c>_</c> を後置する。同じリテラルは同じ変数を返す
        /// </summary>
        /// <param name="initializer">ローカル変数の初期化式（C# のリテラル）</param>
        private string LiftLiteral(string initializer)
        {
            if (_liftedLiterals.TryGetValue(initializer, out var existing))
            {
                return existing;
            }

            var candidate =
                "literal" + (_liftedLiterals.Count + 1).ToString(CultureInfo.InvariantCulture);

            while (
                TakenNames.Contains(candidate)
                || _liftedLists.ContainsValue(candidate)
                || _liftedLiterals.ContainsValue(candidate)
            )
            {
                candidate += "_";
            }

            _liftedLiterals.Add(initializer, candidate);
            PreludeLines.Add($"var {candidate} = {initializer};");
            return candidate;
        }
    }

    /// <summary>ノードを C# 式テキストへ変換する</summary>
    /// <param name="node">変換するノード</param>
    /// <param name="context">エミット中の共有状態</param>
    /// <param name="negate">このノードの否定を出すか（NOT を原子まで押し下げる）</param>
    /// <remarks>
    /// NOT は <c>!(...)</c> で包まず、ド・モルガンの法則で原子（比較・NULL 判定・文字列一致・IN）まで押し下げ、
    /// 原子ごとに否定の形を出す。<c>!(...)</c> で包むと、SQL では中の NULL 由来の UNKNOWN が否定しても UNKNOWN の
    /// まま行を落とす一方、C# は false の否定を true と評価するので、インメモリ実行器と SQL・EF Core とで結果が割れる。
    /// 原子の否定の意味は「C# の否定と同じ（NULL の行も一致する）」で、例外は文字列一致（NULL の行はどちら向きでも
    /// 一致しない＝LIKE の意味）。
    /// </remarks>
    private static string Visit(ConditionNode node, Context context, bool negate = false) =>
        node switch
        {
            LogicalNode logical => VisitLogical(logical, context, negate),
            NotNode not => Visit(not.Operand, context, !negate),
            ComparisonNode comparison => VisitComparison(comparison, context, negate),
            NullCheckNode nullCheck => VisitNullCheck(nullCheck, context, negate),
            StringMatchNode match => VisitStringMatch(match, context, match.Negated ^ negate),
            InNode inNode => VisitIn(inNode, context, inNode.Negated ^ negate),
            _ => throw new InvalidOperationException(
                $"未知の条件ノードです: {node.GetType().Name}"
            ),
        };

    /// <summary>AND / OR（優先順位を明示するため常に括弧で囲む。否定はド・モルガンで子へ渡す）</summary>
    private static string VisitLogical(LogicalNode node, Context context, bool negate)
    {
        // NOT (A AND B) = NOT A OR NOT B / NOT (A OR B) = NOT A AND NOT B
        var isAnd = (node.Operator == LogicalOperator.And) ^ negate;
        var op = isAnd ? "&&" : "||";
        return $"({Visit(node.Left, context, negate)} {op} {Visit(node.Right, context, negate)})";
    }

    /// <summary>比較（VO 列は VO 同士の比較に揃える）</summary>
    /// <remarks>
    /// 等値の否定は演算子の反転（<c>==</c> ⇔ <c>!=</c>）。実行時の翻訳器が <c>!=</c> を「NULL の行も一致する」
    /// 形へ補償するので、C# の否定と同じになる。順序比較の否定は <c>!(...)</c>（演算子の反転にしない＝NaN の扱いを
    /// C# の否定に合わせる）で、NULL 許容列では「列が NULL」を OR する（SQL の <c>NOT (col &lt; @p)</c> は NULL の行で
    /// UNKNOWN になり落ちるが、C# の否定はその行を一致させる）。
    /// </remarks>
    private static string VisitComparison(ComparisonNode node, Context context, bool negate)
    {
        var column = Bind(node.Column, context);
        var isOrdered =
            node.Operator
            is ComparisonOperator.Less
                or ComparisonOperator.LessOrEqual
                or ComparisonOperator.Greater
                or ComparisonOperator.GreaterOrEqual;
        var op = (node.Operator, negate && !isOrdered) switch
        {
            (ComparisonOperator.Equal, false) or (ComparisonOperator.NotEqual, true) => "==",
            (ComparisonOperator.NotEqual, false) or (ComparisonOperator.Equal, true) => "!=",
            (ComparisonOperator.Less, _) => "<",
            (ComparisonOperator.LessOrEqual, _) => "<=",
            (ComparisonOperator.Greater, _) => ">",
            (ComparisonOperator.GreaterOrEqual, _) => ">=",
            _ => throw new InvalidOperationException($"未知の比較演算子です: {node.Operator}"),
        };
        var operand = RenderOperand(node.Operand, column, context);
        var access = $"{context.LambdaVar}.{column.PropertyName}";
        var comparison = $"{access} {op} {operand}";

        if (!isOrdered)
        {
            return comparison;
        }

        if (negate)
        {
            return column.IsNullable
                ? $"({access} == null || !({comparison}))"
                : $"!({comparison})";
        }

        // NULL 許容の VO 列への順序比較は「列が NULL でないこと」を AND した形へエミットする（文字列一致の
        // NULL 前提と同じ流儀）。VO の比較演算子は null を最小として順序付けるため、素のままだとインメモリ
        // 実行器（式木をコンパイルして評価）だけが < / <= で NULL 行を返し、SQL・EF Core（UNKNOWN で脱落）と
        // 観測結果が割れる。SQL 側は IS NOT NULL の連言が加わるだけで意味は変わらない。
        // 素の NULL 許容値型列は C# の持ち上げ演算子（null は常に false）が SQL と一致するため対象外
        if (column.ValueObjectClassName is not null && column.IsNullable)
        {
            return $"({access} != null && {comparison})";
        }

        return comparison;
    }

    /// <summary>null 判定（NULL 許容列であることはパーサ側の検証で保証済み。否定は向きの反転）</summary>
    private static string VisitNullCheck(NullCheckNode node, Context context, bool negate)
    {
        var column = Bind(node.Column, context);
        var op = node.IsNotNull ^ negate ? "!=" : "==";
        return $"{context.LambdaVar}.{column.PropertyName} {op} null";
    }

    /// <summary>文字列一致（string / VO どちらの列でもインスタンスメソッド呼び出しに揃える）</summary>
    /// <param name="node">文字列一致のノード</param>
    /// <param name="context">エミット中の共有状態</param>
    /// <param name="negated">否定形として出すか（ノード自身の否定と外側の NOT を合わせた向き）</param>
    private static string VisitStringMatch(StringMatchNode node, Context context, bool negated)
    {
        var column = Bind(node.Column, context);

        // 完全一致（ワイルドカードなしの [NOT] LIKE）は等値比較を NULL 前提の内側で否定する。
        // 等値の <> へ畳むと列側の IS NULL 補償で NULL 行が一致に含まれ、LIKE の意味論
        // （NULL 行はどちらの向きでも一致しない）から外れる
        if (node.Kind == StringMatchKind.Exact)
        {
            return VisitExactMatch(node, column, context, negated);
        }

        var method = node.Kind switch
        {
            StringMatchKind.Contains => "Contains",
            StringMatchKind.StartsWith => "StartsWith",
            StringMatchKind.EndsWith => "EndsWith",
            _ => throw new InvalidOperationException($"未知の一致種別です: {node.Kind}"),
        };

        // 文字列一致は VO でも string 引数のオーバーロードを使う（VO 包装は不要）
        var operand = node.Operand switch
        {
            ParameterOperand parameter => context.Render(ParameterName(parameter)),
            StringOperand literal => context.LiftStringLiteral(literal.Value),
            _ => throw new InvalidOperationException(
                "文字列一致の右辺はパラメータか文字列リテラルのみです。"
            ),
        };

        // NULL 許容列は「列が NULL でないこと」を明示的な前提として AND する。SQL の LIKE は NULL 行を
        // UNKNOWN で落とすので、この前提は SQL 側では追加の選言にならず（IS NOT NULL AND LIKE ＝ LIKE 単独）
        // 意味が変わらない。一方インメモリ実行器は式木をコンパイルして実際に評価するため、
        // 前提を書かないと NULL 行で NullReferenceException になり、3 実装先の観測結果が割れる。
        // 否定（NOT CONTAINS）も同じ前提の内側へ入れる＝NULL 行はどちらの向きでも一致しない（SQL と同じ）。
        var access = $"{context.LambdaVar}.{column.PropertyName}";

        // VO 列の != は利用者定義演算子のためコンパイラの NULL 状態解析が伝播しない。抑止（!）は残す
        var suppression = column.IsNullable ? "!" : string.Empty;
        var call = $"{access}{suppression}.{method}({operand})";
        var matched = negated ? $"!({call})" : call;

        return column.IsNullable ? $"({access} != null && {matched})" : matched;
    }

    /// <summary>完全一致（ワイルドカードなしの [NOT] LIKE リテラル）を組み立てる（否定形は NULL 前提の内側）</summary>
    private static string VisitExactMatch(
        StringMatchNode node,
        QueryColumnBinding column,
        Context context,
        bool negated
    )
    {
        // Exact のオペランドは常に文字列リテラル（パーサが LIKE のリテラル分解からのみ作る）。
        // VO 列は等値比較のため VO へ包む（文字列一致メソッドの string オーバーロードとは違う）
        var literal = context.LiftStringLiteral(((StringOperand)node.Operand).Value);
        var operand = column.ValueObjectClassName is { } voClass
            ? $"{voClass}.Create({literal})"
            : literal;

        var access = $"{context.LambdaVar}.{column.PropertyName}";
        var comparison = $"{access} == {operand}";

        // 肯定形の等値は NULL 行を元から一致させない（SQL も C# も）ので前提は要らず、素の等値と同じ出力になる
        if (!negated)
        {
            return comparison;
        }

        // 否定形は NULL 許容列に「列が NULL でないこと」を前提に AND する（他の一致種別と同じ＝NULL 行は
        // どちらの向きでも一致しない）
        return column.IsNullable ? $"({access} != null && !({comparison}))" : $"!({comparison})";
    }

    /// <summary>IN（コレクション Contains。VO 列はリストを VO へ持ち上げてから比較する）</summary>
    /// <param name="node">IN ノード</param>
    /// <param name="context">エミット中の共有状態</param>
    /// <param name="negated">NOT IN として出すか（ノード自身の NOT と外側の NOT を合わせた向き）</param>
    private static string VisitIn(InNode node, Context context, bool negated)
    {
        var column = Bind(node.Column, context);
        var parameter = ParameterName(node.Parameter);
        var rendered = context.Render(parameter);
        string call;

        if (
            column.ValueObjectClassName is { } voClass
            && !context.IsParameterOfValueObject(parameter, voClass)
        )
        {
            // 行ごとの VO 生成を避けるため、メソッド冒頭で一度だけ VO リストへ変換する。要素型が VO の内包型と
            // 違う（int32 のリストを bigint の列へ使う等）ときはラムダで包む＝メソッドグループの変換は引数型の
            // 完全一致を求め、暗黙の数値変換が効かない（CS0123）
            var converter =
                context.ParameterTypeNames.TryGetValue(parameter, out var elementType)
                && elementType != column.UnderlyingTypeName
                    ? $"{context.LambdaVar} => {voClass}.Create({context.LambdaVar})"
                    : $"{voClass}.Create";
            var listVar = context.LiftList(parameter, $"{rendered}.Select({converter}).ToList()");

            // NULL 許容の VO 列は、List<Vo>.Contains(Vo item) が NULL を受けない注釈のため CS8604 になる。
            // 抑止（!）は式木に節点を作らず、翻訳・実行の意味は変わらない（NULL の行は Contains が false）
            var suppression = column.IsNullable ? "!" : string.Empty;
            call = $"{listVar}.Contains({context.LambdaVar}.{column.PropertyName}{suppression})";
        }
        else if (
            column.ValueObjectClassName is null
            && column.IsNullable
            && !column.IsUnderlyingReferenceType
        )
        {
            // NULL 許容の値型列は、リスト（IReadOnlyList<T>）と列（T?）で Contains の型推論が
            // 一致せずコンパイルできない（CS1929）。メソッド冒頭で一度だけ T? のリストへ
            // 持ち上げる（VO リストの持ち上げと同じ経路）。列が NULL の行は Contains(null) が
            // false になり、SQL / EF Core の「NULL は非 null 値のリストに含まれない」と揃う
            var listVar = context.LiftList(
                parameter,
                $"{rendered}.Cast<{column.UnderlyingTypeName}?>().ToList()"
            );

            call = $"{listVar}.Contains({context.LambdaVar}.{column.PropertyName})";
        }
        else
        {
            // 素の列、または VO 型で型付けされたパラメータ（列参照）は変換なしでそのまま比較できる
            call = $"{rendered}.Contains({context.LambdaVar}.{column.PropertyName})";
        }

        return negated ? $"!({call})" : call;
    }

    /// <summary>比較の右辺（パラメータ・数値・文字列。VO 列は Create で包む。VO 型パラメータは直接比較）</summary>
    private static string RenderOperand(
        ConditionOperand operand,
        QueryColumnBinding column,
        Context context
    )
    {
        // VO 型で型付けされたパラメータ（列参照）は、同じ VO 型の列と Create なしで直接比較できる
        if (
            operand is ParameterOperand typedParameter
            && column.ValueObjectClassName is { } columnVo
            && context.IsParameterOfValueObject(ParameterName(typedParameter), columnVo)
        )
        {
            return context.Render(ParameterName(typedParameter));
        }

        var raw = operand switch
        {
            ParameterOperand parameter => context.Render(ParameterName(parameter)),
            NumberOperand number when column.UnderlyingTypeName == "float" =>
                context.LiftFloatLiteral(
                    RenderNumberLiteral(number.Literal, column.UnderlyingTypeName)
                ),
            NumberOperand number => RenderNumberLiteral(number.Literal, column.UnderlyingTypeName),
            StringOperand literal => context.LiftStringLiteral(literal.Value),
            _ => throw new InvalidOperationException(
                $"未知のオペランドです: {operand.GetType().Name}"
            ),
        };

        return column.ValueObjectClassName is { } voClass ? $"{voClass}.Create({raw})" : raw;
    }

    /// <summary>数値リテラルへ列の C# 型に応じたサフィックスを付ける</summary>
    /// <remarks>
    /// 整数の列へ書いた小数のリテラル（型整合検査が素の整数の列にだけ通す）はサフィックスを付けない＝double のリテラルとして
    /// 列を double へ暗黙拡大して比べる（long の列に <c>L</c> を付けると <c>1.5L</c> の字句エラーになる）。
    /// </remarks>
    private static string RenderNumberLiteral(string literal, string underlyingTypeName) =>
        underlyingTypeName switch
        {
            "decimal" => literal + "m",
            "double" => literal + "d",
            "float" => literal + "f",
            "long" when !literal.Contains('.') => literal + "L",
            _ => literal,
        };

    /// <summary>C# の文字列リテラルとしてエスケープする</summary>
    /// <remarks>
    /// 改行になる文字・制御文字・対になっていないサロゲートはエスケープシーケンスで書く（生のまま出すと、
    /// リテラルが行をまたいで壊れるか、UTF-8 のファイルで U+FFFD に化けて比較の相手が変わる）。
    /// 文字ごとの扱いの正本は <see cref="GeneratedLiteralText"/>。
    /// </remarks>
    private static string RenderStringLiteral(string value)
    {
        var builder = new StringBuilder("\"");
        GeneratedLiteralText.AppendRegularLiteralBody(builder, value);

        return builder.Append('"').ToString();
    }

    /// <summary>解決済みの列参照から列情報を引く</summary>
    private static QueryColumnBinding Bind(ColumnReference column, Context context)
    {
        if (column.ResolvedColumnId is { } id && context.Columns.TryGetValue(id, out var binding))
        {
            return binding;
        }

        throw new InvalidOperationException(
            $"列 '{column.Text}' が未解決です。ParseAndValidate を通した構文木を渡してください。"
        );
    }

    /// <summary>解決済みのパラメータ名（正準名）を返す</summary>
    private static string ParameterName(ParameterOperand parameter) =>
        parameter.ResolvedName
        ?? throw new InvalidOperationException(
            $"パラメータ '@{parameter.Text}' が未解決です。ParseAndValidate を通した構文木を渡してください。"
        );
}
