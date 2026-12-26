using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;
using Vo = QuickER.Tests.GeneratedTranslatorParityVoFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>長さを宣言したバイナリの列の長さと、固定長（<c>binary(n)</c>）か可変長（<c>varbinary(n)</c>）か</summary>
/// <param name="Length">宣言した長さ</param>
/// <param name="FixedLength">固定長か（短い値を 0x00 で詰めるか）</param>
public readonly record struct BinaryColumnLength(int Length, bool FixedLength);

/// <summary>
/// 生成ランタイムの式の翻訳を、3 つの実装先（SQL Server の ADO・SQLite の ADO・インメモリ）で
/// C# の意味論（同じシードへ LINQ to Objects を当てた結果）と突き合わせる共通基底
/// </summary>
/// <remarks>
/// <para>
/// 入力は <see cref="TranslatorParityFixtureDefinition"/> の図をマルチターゲット＋インメモリで生成したフィクスチャで、
/// 3 つの実装先が同じエンティティ型を共有する。派生はスキーマの用意と DI の登録だけを差し込む。
/// </para>
/// <para>
/// 期待値は「同じ実装先から全行を読み戻し、コンパイルしたラムダを当てた結果」。実 DB が値を変えて格納する列
/// （SQL Server の <c>nchar(10)</c> は空白で詰めて返す）でも、翻訳した条件と C# の条件が同じ格納値を見て比べられる。
/// 詰めた値は C# の結論も変える（<c>"abc       ".EndsWith("c")</c> は偽）ので、シードの値で比べると格納の差を翻訳の差と取り違える。
/// EF Core はマルチターゲットと生成時エラーで排他になるので、この基底には入らない（翻訳器を通らない実装でもある）。
/// </para>
/// </remarks>
public abstract class TranslatorParityRuntimeTestsBase
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private ServiceProvider? _provider;

    /// <summary>スキーマを作り直し（DB を持つ実装先だけ）、リポジトリを登録した DI コンテナを返す</summary>
    protected abstract Task<ServiceProvider> CreateProviderAsync();

    /// <summary>
    /// 長さを宣言したバイナリの列（プロパティ名 → 長さと固定長か）。期待を作るとき、これらの列と比べる値をその列へ保存したときの値へ直す
    /// （<see cref="ComparingBytes"/>。SQL Server の派生だけが持つ）
    /// </summary>
    protected virtual IReadOnlyDictionary<string, BinaryColumnLength>? BinaryColumnLengths => null;

    /// <summary>
    /// SQL Server の図の長さを宣言したバイナリの列（<c>bin_fixed</c> は <c>binary(4)</c>・<c>bin</c> は <c>varbinary(4)</c>＝
    /// <see cref="TranslatorParityFixtureDefinition"/>）
    /// </summary>
    internal static readonly IReadOnlyDictionary<
        string,
        BinaryColumnLength
    > SqlServerBinaryColumnLengths = new Dictionary<string, BinaryColumnLength>(
        StringComparer.Ordinal
    )
    {
        ["BinFixed"] = new(4, FixedLength: true),
        ["Bin"] = new(4, FixedLength: false),
    };

    /// <summary>実装先を初期化し、probes のシードを投入する。各テストの先頭で呼ぶ</summary>
    protected async Task SetUpAsync()
    {
        _provider = await CreateProviderAsync();

        var probes = Repository<IProbeRepository>();
        foreach (var probe in SeedProbes())
        {
            await probes.InsertAsync(probe, Ct);
        }
    }

    /// <summary>登録済みのリポジトリを解決する</summary>
    protected T Repository<T>()
        where T : notnull =>
        (
            _provider ?? throw new InvalidOperationException("SetUpAsync を先に呼ぶこと")
        ).GetRequiredService<T>();

    /// <summary>
    /// probes のシード。呼ぶたびに新しいインスタンスを返す（挿入がインスタンスの状態を変えるため使い回さない）
    /// </summary>
    /// <remarks>
    /// オフセットつき日時は UTC へ換算すると年・日・時が変わる値を混ぜる（id 1・2・5）。名前は空白だけ・タブ・
    /// 全角空白・空文字・改行を含む値を持つ（IsNullOrEmpty / IsNullOrWhiteSpace の境界）。固定長の code は空白だけ（id 5）と空文字（id 9）を持つ。
    /// name と group は NULL の 4 つの組を持つ（id 1＝両方非 NULL の異値・id 10＝name だけ NULL・id 11＝両方非 NULL の同値・
    /// ほか＝group が NULL）。NULL 許容の decimal の amount は 100・200・300 と、境界の 250・重複の 100・NULL を散らす。
    /// 列の型より細かい値と比べる列は id 1・2 が値を持つ（day は日付だけ・at2 と clock は 1/100 秒まで）。Unicode でない ansi は、
    /// 列が表せない文字が化けた形の '??'（id 2）と '?'（id 4）と、列の長さ（20）ちょうどの値（id 3。列の長さより 1 文字長い値を長さで切ると
    /// 当たる値＝<see cref="TextPool.ExactLengthOf"/>）を持つ。datetime の legacy_at は列の型でちょうど表せる値だけを持つ
    /// （id 1・2・3 が 1/300 秒の 0・1・2 単位〔読み戻すと .000・.003・.007〕・id 5 が翌日の 0 時）。範囲の最後の値
    /// 9999-12-31 23:59:59.997 は持たない（方言切替で写す MySQL の datetime は秒の端数を持たず、丸めると範囲を出て書けない）。
    /// NULL 許容の bool の flag は true（id 1・4）・false（id 2・8）・NULL（ほか）を持つ。
    /// 浮動小数点の ratio は 10.5（id 1）・9.25（id 2）・-1.5（id 3）・100（id 5）・0.125（id 7）・NULL（ほか）を持つ（どれも double でちょうど表せる値。
    /// 数の順と、SQL Server の FOR JSON が書く <c>CONVERT(varchar(30), …, 3)</c> の文字列〔<c>1.0500000000000000e+001</c> の形〕の順が違う）。
    /// money の price は 12.34（id 1）・-0.01（id 2）・1000.5（id 4）・NULL（ほか）を持つ（PostgreSQL の money は小数 2 桁なので 2 桁までの値）。
    /// </remarks>
    internal static IReadOnlyList<ProbeEntity> SeedProbes() =>
        [
            Probe(
                1,
                "Alice",
                "abc",
                new DateTime(2024, 1, 15, 10, 30, 0),
                new DateTimeOffset(2024, 1, 1, 5, 0, 0, TimeSpan.FromHours(9)),
                true,
                group: "g1",
                xy: "a]b",
                amount: 100m,
                day: new DateTime(2024, 1, 1),
                at2: new DateTime(2024, 1, 1, 10, 0, 0).AddMilliseconds(120),
                clock: new TimeSpan(0, 10, 0, 0, 120),
                ansi: "abc",
                bin: [0x01],
                binFixed: [0x01],
                legacyAt: LegacyAtBase,
                smallAt: SmallAtBase,
                flag: true,
                ratio: 10.5,
                price: 12.34m
            ),
            Probe(
                2,
                null,
                "abcd",
                new DateTime(2024, 1, 16, 0, 0, 0),
                new DateTimeOffset(2023, 12, 31, 22, 0, 0, TimeSpan.FromHours(-3)),
                false,
                amount: 200m,
                day: new DateTime(2024, 1, 2),
                at2: new DateTime(2024, 1, 1, 10, 0, 0).AddMilliseconds(130),
                clock: new TimeSpan(0, 10, 0, 0, 130),
                ansi: "??",
                bin: [0x01, 0x00],
                binFixed: [0x01, 0x00],
                legacyAt: LegacyAtBase.AddMilliseconds(3),
                smallAt: SmallAtBase.AddMinutes(1),
                flag: false,
                ratio: 9.25,
                price: -0.01m
            ),
            Probe(
                3,
                "  ",
                "xabx",
                new DateTime(2024, 1, 14, 23, 59, 59),
                new DateTimeOffset(2024, 6, 30, 23, 30, 0, TimeSpan.Zero),
                true,
                amount: 300m,
                ansi: TextPool.ExactLengthOf(AnsiLength).Value,
                bin: [0x01, 0x00, 0x00, 0x00],
                binFixed: [0x01],
                legacyAt: LegacyAtBase.AddMilliseconds(7),
                smallAt: SmallAtLast,
                ratio: -1.5
            ),
            Probe(
                4,
                "\t",
                null,
                null,
                null,
                false,
                ansi: "?",
                bin: [0xFF],
                flag: true,
                price: 1000.5m
            ),
            Probe(
                5,
                "　",
                "  ",
                new DateTime(2023, 5, 1, 0, 0, 0),
                new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.FromHours(9)),
                true,
                amount: 100m,
                binFixed: [0x01, 0x00, 0x00, 0x00],
                legacyAt: new DateTime(2024, 1, 2),
                smallAt: SmallAtFirst,
                ratio: 100.0
            ),
            Probe(6, "", "Zc", new DateTime(2024, 1, 15, 0, 0, 0), null, false),
            Probe(
                7,
                "Bob\n",
                null,
                new DateTime(2025, 1, 15, 8, 0, 0),
                null,
                true,
                amount: 250m,
                ratio: 0.125
            ),
            Probe(8, "label", "ab", null, null, false, flag: false),
            Probe(9, "x", "", null, null, false),
            Probe(10, null, null, null, null, true, group: "g10"),
            Probe(11, "Alicia", null, null, null, false, group: "Alicia"),
        ];

    private static ProbeEntity Probe(
        int id,
        string? name,
        string? code,
        DateTime? at,
        DateTimeOffset? atOffset,
        bool isActive,
        string? group = null,
        string? xy = null,
        decimal? amount = null,
        DateTime? day = null,
        DateTime? at2 = null,
        TimeSpan? clock = null,
        string? ansi = null,
        byte[]? bin = null,
        byte[]? binFixed = null,
        DateTime? legacyAt = null,
        DateTime? smallAt = null,
        bool? flag = null,
        double? ratio = null,
        decimal? price = null
    ) =>
        new()
        {
            Ratio = ratio,
            Price = price,
            ProbeId = id,
            Name = name,
            Code = code,
            At = at,
            AtOffset = atOffset,
            IsActive = isActive,
            Group = group,
            XY = xy,
            Amount = amount,
            Day = day,
            At2 = at2,
            Clock = clock,
            Ansi = ansi,
            Bin = bin,
            BinFixed = binFixed,
            LegacyAt = legacyAt,
            SmallAt = smallAt,
            Flag = flag,
        };

    /// <summary>Unicode でない列 ansi の長さ（図の <c>varchar(20)</c>）</summary>
    internal const int AnsiLength = 20;

    /// <summary>datetime の列 legacy_at のシードの基準の値（id 1。id 2・3 はこれに .003・.007 を足した値）</summary>
    internal static readonly DateTime LegacyAtBase = new(2024, 1, 1, 10, 0, 0);

    /// <summary>
    /// smalldatetime の列 small_at のシードの基準の値（id 1。id 2 はこれに 1 分を足した値。id 3・5 は範囲の最後と最初の値）
    /// </summary>
    internal static readonly DateTime SmallAtBase = new(2024, 1, 1, 10, 0, 0);

    /// <summary>smalldatetime の範囲の最後の値（2079-06-06 23:59）</summary>
    internal static readonly DateTime SmallAtLast = new(2079, 6, 6, 23, 59, 0);

    /// <summary>smalldatetime の範囲の最初の値（1900-01-01 00:00）</summary>
    internal static readonly DateTime SmallAtFirst = new(1900, 1, 1);

    /// <summary>
    /// 実装先の Query() が返す行の集合が、同じ実装先から読み戻した全行へ C# のラムダを当てた結果と一致することを表明する
    /// </summary>
    /// <param name="predicate">述語</param>
    /// <param name="known">C# と割れると宣言した行の理由（null なら一致を表明し、あれば割れることを表明する）</param>
    protected Task ShouldMatchCSharpAsync(
        Expression<Func<ProbeEntity, bool>> predicate,
        string? known = null
    ) =>
        ShouldMatchCSharpAsync(
            Repository<IProbeRepository>(),
            predicate,
            p => p.ProbeId,
            SeedProbes().Count,
            BinaryColumnLengths,
            known
        );

    /// <summary>
    /// <paramref name="repository"/> の Query() が返す行の集合が、同じ実装先から読み戻した全行へ C# のラムダを当てた結果と
    /// 一致することを表明する（表を問わない形。<paramref name="seeded"/> は読み戻す行の数）
    /// </summary>
    /// <remarks>述語を答えの変わらない形で包んでも（<see cref="ConditionRewriteWraps"/>）、包む前と同じ行を返すことも見る。</remarks>
    protected static async Task ShouldMatchCSharpAsync<TEntity, TKey>(
        IRepository<TEntity, TKey> repository,
        Expression<Func<TEntity, bool>> predicate,
        Func<TEntity, long> key,
        int seeded,
        IReadOnlyDictionary<string, BinaryColumnLength>? binaryColumnLengths = null,
        string? known = null
    )
        where TEntity : EntityBaseCore, new()
    {
        var stored = await repository.Query().ToListAsync(Ct);
        stored.Should().HaveCount(seeded);

        var expected = stored
            .Where(
                (
                    (Expression<Func<TEntity, bool>>)ComparingBytes(predicate, binaryColumnLengths)
                ).Compile()
            )
            .Select(key)
            .ToList();

        var actual = await repository.Query().Where(predicate).ToListAsync(Ct);

        foreach (var (wrap, wrapped) in ConditionRewriteWraps.Of(predicate))
        {
            (await repository.Query().Where(wrapped).ToListAsync(Ct))
                .Select(key)
                .Should()
                .BeEquivalentTo(
                    actual.Select(key),
                    "条件 {0} を {1} で包んでも同じ行を返すべき",
                    predicate,
                    wrap
                );
        }

        if (known is not null)
        {
            actual
                .Select(key)
                .Should()
                .NotBeEquivalentTo(
                    expected,
                    "条件 {0} は C# と割れると宣言している（{1}）。一致するようになったら宣言を消す",
                    predicate,
                    known
                );

            return;
        }

        actual
            .Select(key)
            .Should()
            .BeEquivalentTo(expected, "条件 {0} は C# の意味論と同じ行を返すべき", predicate);
    }

    /// <summary>
    /// 期待を作る述語の、バイナリ（<c>byte[]</c>）の <c>==</c>・<c>!=</c> と、<c>byte[]</c> の並びの <c>Contains</c> を、バイトの列の比較へ
    /// 書き換える（ほかの部分はそのまま）
    /// </summary>
    /// <remarks>
    /// コンパイルした C# の <c>byte[]</c> の <c>==</c> は参照の比較で、読み戻した配列はどれも別のインスタンスなので、どの行にも一致しない。
    /// docs の約束（「大文字小文字・空白・日付部品」の節のバイナリの段落＝どの実装先もバイトの列で比べる。インメモリ実装も中身で比べる）を
    /// 期待にする。
    /// </remarks>
    /// <param name="predicate">述語</param>
    /// <param name="binaryColumnLengths">
    /// 長さを宣言したバイナリの列（プロパティ名 → 長さと固定長か）。その列と比べる値は、その列へ保存したときの値
    /// （<see cref="AsStoredInBinaryColumn"/>）へ直してから比べる（docs のバイナリの段落の SQL Server の長さを宣言した列の規則）。列どうしの比較は直さない
    /// </param>
    internal static LambdaExpression ComparingBytes(
        LambdaExpression predicate,
        IReadOnlyDictionary<string, BinaryColumnLength>? binaryColumnLengths = null
    ) => (LambdaExpression)new ByteComparisonRewriter(binaryColumnLengths).Visit(predicate);

    /// <summary>2 つのバイナリがバイトの列で等しいか（NULL どうしは等しく、片方だけの NULL は等しくない）</summary>
    private static bool SameBytes(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    /// <summary>並びに、バイトの列で等しいバイナリがあるか</summary>
    private static bool ContainsBytes(IEnumerable<byte[]?> values, byte[]? value) =>
        values.Any(item => SameBytes(item, value));

    /// <summary>並びの要素をそれぞれ長さを宣言したバイナリの列へ保存したときの値に直したとき、バイトの列で等しいバイナリがあるか</summary>
    private static bool ContainsBytesAsStored(
        IEnumerable<byte[]?> values,
        byte[]? value,
        int length,
        bool fixedLength
    ) => values.Any(item => SameBytes(AsStoredInBinaryColumn(item, length, fixedLength), value));

    /// <summary>
    /// 長さ n を宣言したバイナリの列へ保存したときの値：超えた分が 0x00 だけの長い値は n バイトに切り、固定長の列（<c>binary(n)</c>）は短い値を
    /// 0x00 で n バイトに詰める（<c>varbinary(n)</c> は短い値をそのまま持つ）。ほかの長い値は保存できないのでそのまま（長さが違うのでどの行とも
    /// 等しくない）。docs のバイナリの段落の写し
    /// </summary>
    private static byte[]? AsStoredInBinaryColumn(byte[]? value, int length, bool fixedLength)
    {
        if (value is null)
        {
            return null;
        }

        if (fixedLength && value.Length < length)
        {
            var padded = new byte[length];
            value.CopyTo(padded, 0);
            return padded;
        }

        return value.Length > length && value.AsSpan(length).IndexOfAnyExcept((byte)0) < 0
            ? value[..length]
            : value;
    }

    /// <summary><see cref="ComparingBytes"/> の書き換え</summary>
    private sealed class ByteComparisonRewriter(
        IReadOnlyDictionary<string, BinaryColumnLength>? binaryColumnLengths
    ) : ExpressionVisitor
    {
        /// <summary>式が長さを宣言したバイナリの列（述語の引数のプロパティ）なら、その長さと固定長か</summary>
        private BinaryColumnLength? DeclaredLengthOf(Expression expression) =>
            expression is MemberExpression { Expression: ParameterExpression } member
            && binaryColumnLengths?.TryGetValue(member.Member.Name, out var length) == true
                ? length
                : null;

        /// <summary>値の側を、相手が長さを宣言した列なら、その列へ保存したときの値へ直す式（列どうしは直さない）</summary>
        private Expression AsStored(Expression value, Expression other) =>
            DeclaredLengthOf(other) is { } declared
            && value is not MemberExpression { Expression: ParameterExpression }
                ? Expression.Call(
                    typeof(TranslatorParityRuntimeTestsBase).GetMethod(
                        nameof(AsStoredInBinaryColumn),
                        System.Reflection.BindingFlags.NonPublic
                            | System.Reflection.BindingFlags.Static
                    )!,
                    Visit(value),
                    Expression.Constant(declared.Length),
                    Expression.Constant(declared.FixedLength)
                )
                : Visit(value);

        /// <summary>2 つのバイナリをバイトの列で比べる式（相手が長さを宣言した列なら値の側を保存したときの値へ直す）</summary>
        private Expression SameBytesCall(Expression left, Expression right) =>
            Expression.Call(
                typeof(TranslatorParityRuntimeTestsBase).GetMethod(
                    nameof(SameBytes),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
                )!,
                AsStored(left, right),
                AsStored(right, left)
            );

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (
                node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                && node.Left.Type == typeof(byte[])
                && node.Right.Type == typeof(byte[])
            )
            {
                var same = SameBytesCall(node.Left, node.Right);
                return node.NodeType == ExpressionType.Equal ? same : Expression.Not(same);
            }

            return base.VisitBinary(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // byte[] の Equals（object.Equals のインスタンスの 1 引数・静的の 2 引数。両方が byte[]）は == と同じにバイトの列で比べる
            if (TryReadBytesEquals(node, out var left, out var right))
            {
                return SameBytesCall(left, right);
            }

            if (TryReadBytesContains(node, out var source, out var value))
            {
                if (DeclaredLengthOf(value) is { } declared)
                {
                    return Expression.Call(
                        typeof(TranslatorParityRuntimeTestsBase).GetMethod(
                            nameof(ContainsBytesAsStored),
                            System.Reflection.BindingFlags.NonPublic
                                | System.Reflection.BindingFlags.Static
                        )!,
                        Visit(source),
                        Visit(value),
                        Expression.Constant(declared.Length),
                        Expression.Constant(declared.FixedLength)
                    );
                }

                return Expression.Call(
                    typeof(TranslatorParityRuntimeTestsBase).GetMethod(
                        nameof(ContainsBytes),
                        System.Reflection.BindingFlags.NonPublic
                            | System.Reflection.BindingFlags.Static
                    )!,
                    Visit(source),
                    Visit(value)
                );
            }

            return base.VisitMethodCall(node);
        }

        /// <summary>
        /// 式が既定の等値で比べる byte[] の並びの Contains か（リスト・集合のインスタンスの 1 引数・静的の 2 引数と、
        /// <see cref="Enumerable"/>・<see cref="MemoryExtensions"/> の比較器が null か既定の 3 引数）
        /// </summary>
        /// <remarks>
        /// <para>
        /// C# 14 は配列を受け手にした <c>Contains</c> を <see cref="MemoryExtensions"/> の 3 引数（比較器は null）へ束縛し、受け手は
        /// 配列から span への <c>op_Implicit</c> になる。変換を外して配列そのものを読む（要素は同じ）。
        /// </para>
        /// <para>
        /// 既定でない比較器は利用者が決めた比べ方なので、書き換えずに C# の答えのままにする。比較器の値が行に依るときも
        /// 書き換えない。docs の約束（どの実装先もバイトの列で比べる）が掛かるのは比較器が null か既定のときだけ。
        /// </para>
        /// </remarks>
        private static bool TryReadBytesContains(
            MethodCallExpression node,
            out Expression source,
            out Expression value
        )
        {
            (source, value) = node switch
            {
                { Method.Name: "Contains", Object: { } list, Arguments.Count: 1 } => (
                    list,
                    node.Arguments[0]
                ),
                { Method.Name: "Contains", Object: null, Arguments.Count: 2 } => (
                    node.Arguments[0],
                    node.Arguments[1]
                ),
                {
                    Method.Name: "Contains",
                    Object: null,
                    Arguments.Count: 3,
                    Method.DeclaringType: var declaring
                }
                    when (declaring == typeof(Enumerable) || declaring == typeof(MemoryExtensions))
                        && ComparesByDefaultEquality(node.Arguments[2]) => (
                    node.Arguments[0],
                    node.Arguments[1]
                ),
                _ => (null!, null!),
            };

            if (source is null)
            {
                return false;
            }

            source = StripSpanConversion(source);

            return value.Type == typeof(byte[])
                && typeof(IEnumerable<byte[]?>).IsAssignableFrom(source.Type);
        }

        /// <summary>式が両方とも byte[] の <c>object.Equals</c>（インスタンスの 1 引数か静的の 2 引数）か（上方への参照の変換は外して読む）</summary>
        private static bool TryReadBytesEquals(
            MethodCallExpression node,
            out Expression left,
            out Expression right
        )
        {
            (left, right) = node switch
            {
                { Method.Name: "Equals", Object: { } receiver, Arguments.Count: 1 }
                    when node.Method.DeclaringType == typeof(object) => (
                    receiver,
                    node.Arguments[0]
                ),
                { Method.Name: "Equals", Object: null, Arguments.Count: 2 }
                    when node.Method.DeclaringType == typeof(object) => (
                    node.Arguments[0],
                    node.Arguments[1]
                ),
                _ => (null!, null!),
            };

            if (left is null)
            {
                return false;
            }

            left = StripUpcasts(left);
            right = StripUpcasts(right);

            return left.Type == typeof(byte[]) && right.Type == typeof(byte[]);
        }

        /// <summary>比較器の引数が null か byte[] の既定の比較器か（行に依る式は偽）</summary>
        private static bool ComparesByDefaultEquality(Expression comparer)
        {
            if (ParameterFinder.Uses(comparer))
            {
                return false;
            }

            var instance = Expression
                .Lambda<Func<object?>>(Expression.Convert(comparer, typeof(object)))
                .Compile()();

            return instance is null
                || ReferenceEquals(instance, EqualityComparer<byte[]>.Default)
                || ReferenceEquals(instance, EqualityComparer<byte[]?>.Default);
        }

        /// <summary>配列から span への <c>op_Implicit</c> を外した式（それ以外はそのまま）</summary>
        private static Expression StripSpanConversion(Expression expression) =>
            expression
                is MethodCallExpression
                {
                    Method:
                    { Name: "op_Implicit", DeclaringType: { IsGenericType: true } spanType },
                    Object: null,
                    Arguments.Count: 1,
                } conversion
            && (
                spanType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>)
                || spanType.GetGenericTypeDefinition() == typeof(Span<>)
            )
                ? conversion.Arguments[0]
                : expression;

        /// <summary>上方への参照の変換（<c>object</c> へ渡すときに C# が足す変換）を外した式</summary>
        private static Expression StripUpcasts(Expression expression)
        {
            while (
                expression
                    is UnaryExpression
                    {
                        NodeType: ExpressionType.Convert or ExpressionType.TypeAs,
                        Method: null,
                    } conversion
                && conversion.Type.IsAssignableFrom(conversion.Operand.Type)
            )
            {
                expression = conversion.Operand;
            }

            return expression;
        }

        /// <summary>式が引数（<see cref="ParameterExpression"/>）を使うかを調べる訪問者</summary>
        private sealed class ParameterFinder : ExpressionVisitor
        {
            private bool _found;

            public static bool Uses(Expression expression)
            {
                var finder = new ParameterFinder();
                finder.Visit(expression);
                return finder._found;
            }

            protected override Expression VisitParameter(ParameterExpression node)
            {
                _found = true;
                return node;
            }
        }
    }

    // ===== 述語の表 =====

    /// <summary>
    /// 実装先の答えが C# と割れると分かっている、並び替えでない行（probes・small_child・big_parent・整数部の大きい probes・シードの組を足した probes・値オブジェクトの列）と、その理由（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」ほかの既知の割り切りを出典にする。宣言した行が一致したら赤）
    /// </summary>
    protected virtual IReadOnlyDictionary<string, string> Known { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>割れると宣言した行が述語の表の並び替えでない行に実在することを表明する（行の改名で宣言が黙って効かなくなるのを防ぐ）</summary>
    [Fact(DisplayName = "[翻訳パリティ] 割れると宣言した行は述語の表の並び替えでない行に実在する")]
    public void Known_NamesExistingProbeRows()
    {
        var probeIds = TranslatorParityPredicateRows
            .Table.Where(row => row.Input is not OrderedProbePredicate)
            .Select(row => row.Id)
            .ToHashSet();

        Known.Keys.Where(id => !probeIds.Contains(id)).Should().BeEmpty();

        var ids = TranslatorParityPredicateRows.Table.Select(row => row.Id).ToHashSet();
        KnownRefusals.Keys.Where(id => !ids.Contains(id)).Should().BeEmpty();
        KnownRefusals.Keys.Intersect(Known.Keys).Should().BeEmpty();
    }

    /// <summary>
    /// 実装先の翻訳器が NotSupportedException で断ると分かっている行と、その理由（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」ほかの既知の割り切りを出典にする。
    /// 断らずに流れたら赤）。既定は無し
    /// </summary>
    protected virtual IReadOnlyDictionary<string, KnownRefusal> KnownRefusals { get; } =
        new Dictionary<string, KnownRefusal>(StringComparer.Ordinal);

    /// <summary>翻訳器が断ると分かっている行の宣言（理由と、例外の文に含まれるべき断片）</summary>
    /// <param name="Reason">断る理由（出典つき）</param>
    /// <param name="MessageFragment">NotSupportedException の文に含まれるべき断片</param>
    protected sealed record KnownRefusal(string Reason, string MessageFragment);

    /// <summary>
    /// QuickER 版の翻訳器（SQL Server・SQLite）が断る述語の表の行：既定でない比較器でつながる Contains（比較器を渡した静的な Contains・
    /// 比較器を持つ集合〔HashSet・SortedSet・ImmutableHashSet・Dictionary の Keys〕とその否定・既定と同じ比べ方の比較器）と、値オブジェクトの列に
    /// 手書きした operator !。インメモリは C# のまま評価するので断らない
    /// </summary>
    protected static IReadOnlyDictionary<string, KnownRefusal> QuickErTranslatorRefusals =>
        TranslatorParityPredicateRows
            .ComparerRefusedRowIds.Select(id =>
                KeyValuePair.Create(
                    id,
                    new KnownRefusal(
                        "QuickER 版の翻訳器は既定でない比較器を SQL で走らせられず、値の IN は比較器が等しいとみなす行を落とすので、比較器の型を名指しして断る（4XT3・区切り fix-binding-m4）",
                        "cannot be translated to SQL: the comparer decides"
                    )
                )
            )
            .Append(
                KeyValuePair.Create(
                    TranslatorParityPredicateRows.ValueObjectUserNotOperator,
                    new KnownRefusal(
                        "利用者が手書きした operator ! は SQL で走らせられず、列の否定（[col] = 0）と読むと operator の意味と割れるので、QuickER 版の翻訳器が operator を宣言した型を名指しして断る（4XT7・区切り fix-binding-m4）",
                        "A user-defined operator ! of IsActiveValue cannot be translated to SQL"
                    )
                )
            )
            .Append(
                KeyValuePair.Create(
                    TranslatorParityPredicateRows.ValueObjectUserLessOperator,
                    new KnownRefusal(
                        "値オブジェクトの部分クラスに利用者が手書きした順序の演算子は、生成の順（null が最小）でも SQL の演算子でもない利用者のコードなので、QuickER 版の翻訳器が名指しして断る（区切り fix-binding-m4 のフェーズ 3）",
                        "A user-defined operator op_LessThan of NameValue cannot be translated to SQL"
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.ContainsReceiverRefusedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "受け手を列挙しても比べる値が出ない Contains（ILookup・KeyedCollection・非ジェネリックの辞書）は、IN にできないので QuickER 版の翻訳器が翻訳できない式として断る（区切り fix-binding-m4 のフェーズ 3）",
                            "This expression cannot be translated to SQL"
                        )
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.UnknownContainsRefusedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "答える Contains が許可リストの外の型（利用者の型・中が利用者の型の包み・キーで答える KeyedCollection）は、既定の等値で比べると分からないので、QuickER 版の翻訳器が答える型を名指しして断る（区切り「QuickER 版の翻訳の取り残し」のフェーズ 3・台帳 tl2）",
                            "cannot be translated to SQL: it is not known to compare by the default equality"
                        )
                    )
                )
            )
            .Concat(ComputedKeyRefusals)
            .Concat(
                TranslatorParityPredicateRows.TranslatorFixUntranslatedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "静的な string.Equals の 2 引数・3 引数・値が受け手の Equals（v.Equals(x.Col)）・利用者の IComparable の型の Contains は、QuickER 版の翻訳器が今は翻訳できない式として断る（修正の区切り「翻訳器」で見る。指摘 5S2T10・6XTA2・5XTB3・#2・D14'）",
                            "This expression cannot be translated to SQL"
                        )
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.ComparerLinqRefusedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "比較器つきの集合の上の Cast・Concat・OfType の結果の Contains は、QuickER 版の翻訳器が受け手の比較器を名指しして断る（修正の区切り「翻訳器」で見る。指摘 5S2T5）",
                            "cannot be translated to SQL: the comparer decides"
                        )
                    )
                )
            )
            .Append(
                KeyValuePair.Create(
                    TranslatorParityPredicateRows.StringMatchComparisonOverloadValue,
                    new KnownRefusal(
                        "StringComparison を渡す文字列一致（Contains(string, StringComparison)）は翻訳の対象の外で、QuickER 版の翻訳器が翻訳できない式として断る（今の振る舞い。null なら絞らない書き方の左で決まる形は右を翻訳しないので断らない。修正の区切り「翻訳器」の指摘 6S2T5 の隣の行）",
                        "This expression cannot be translated to SQL"
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.CultureStringMatchRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "StringComparison を渡す Contains・StartsWith・EndsWith と IndexOf・string.Compare は翻訳の対象の外で、カルチャの比べ方を渡した形も、QuickER 版の翻訳器が翻訳できない式として断る（今の振る舞い。EF Core 版は生成の実行器が比べ方を名指しして断る。API レビューの指摘 J3 の行）",
                            "This expression cannot be translated to SQL"
                        )
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.StringMatchConditionalRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "条件演算子（test ? a : b）は翻訳の対象の外で、QuickER 版の翻訳器が翻訳できない式として断る（docs/code-generation-queries.md「Queries (expression tree → SQL)」の Supported の一覧に無い形。文字列一致のガードは C# が評価しない枝の null のパターンを断らないので、断るのは翻訳器。修正の区切り「翻訳器」の指摘 6S2T5 の隣の行）",
                            "This expression cannot be translated to SQL"
                        )
                    )
                )
            )
            .Append(
                KeyValuePair.Create(
                    TranslatorParityPredicateRows.ExplicitContainsStatic,
                    new KnownRefusal(
                        "ICollection の Contains を明示で再実装した List の派生を受け手にした静的な Enumerable.Contains は、QuickER 版の翻訳器が答える型を名指しして断る（修正の区切り「翻訳器」で見る。指摘 5XTB2）",
                        "cannot be translated to SQL: it is not known to compare by the default equality"
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.LinqResultRefusedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "受け手が System.Linq の演算子の結果の Contains は、.NET が比べ方（元の集合の比較器か既定の等値）を演算子ごとに決め、版で変わりうるので、QuickER 版の翻訳器が中身に依らず名指しして断る（修正の区切り「翻訳器」・指摘 5S2T5。docs/code-generation-queries.md の Contains の段落）",
                            "the result of a LINQ operator"
                        )
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.ValueOrderedComparerRefusedRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "値の順で比べる型でない既定の順序の比較器（Comparer<object>.Default・利用者と生成の値オブジェクトの CompareTo）は、比べ方が値の型の実装で決まり SQL で走らせられないので、QuickER 版の翻訳器が比較器を名指しして断る（修正の区切り「翻訳器」・指摘 5XTB3。docs/code-generation-queries.md の比較器の段落）",
                            "cannot be translated to SQL: the comparer decides"
                        )
                    )
                )
            )
            .Concat(
                TranslatorParityPredicateRows.CultureStringComparisonRowIds.Select(id =>
                    KeyValuePair.Create(
                        id,
                        new KnownRefusal(
                            "カルチャの StringComparison（CurrentCulture・InvariantCulture とその IgnoreCase）の Equals は、カルチャの規則（ソフトハイフンを無視・合成と分解を等しいとみなす）に DB の照合順序が従わないので、QuickER 版の翻訳器が比べ方を名指しして断る（修正の区切り「翻訳器」・指摘 5S2T10。docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
                            "the culture's rules decide"
                        )
                    )
                )
            )
            .Concat(TranslatorFixRefusals)
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>値オブジェクトに手書きした演算子の行を断る理由（5XTA1・5XTA2・6S2T2）</summary>
    private const string UserValueObjectOperator =
        "値オブジェクトに手書きした演算子（== ・ != ・内包型との順序の演算子）は SQL で走らせられない利用者のコードなので、QuickER 版の翻訳器が演算子を名指しして断る（修正の区切り「翻訳器」・指摘 5XTA1・5XTA2・6S2T2。docs/code-generation-queries.md「Null compensation」の利用者の演算子）";

    /// <summary>Equals を上書きした値オブジェクトと、手書きの Equals(string) を持つ値オブジェクトの行を断る理由（6S2T8・Q7・4XT4）</summary>
    private const string UserValueObjectEquals =
        "Equals を上書きした値オブジェクトの ==・Equals・IN と、値オブジェクトに手書きした Equals(string) は、基底を呼ぶだけの上書きでも翻訳器が上書きの中身を読めないので、QuickER 版の翻訳器が上書きした型を名指しして断る（修正の区切り「翻訳器」・指摘 6S2T8 と Q7）";

    /// <summary>Enumerable・MemoryExtensions でない静的な Contains の行を断る理由（5XTA4）</summary>
    private const string NonFrameworkStaticContains =
        "利用者の拡張メソッドの Contains（3 つめの引数が比較器でないものを含む）と Queryable.Contains は、IN と読める Enumerable.Contains・MemoryExtensions.Contains でないので、QuickER 版の翻訳器が宣言した型を名指しして断る（修正の区切り「翻訳器」・指摘 5XTA4）";

    /// <summary>Contains を override した集合の派生の行を断る理由（5XTB2）</summary>
    private const string OverridingContains =
        "Contains を override した ArrayList・SortedSet の派生は、実行時の型で引き直した答えるメソッドがフレームワークの外にあるので、QuickER 版の翻訳器が答える型を名指しして断る（修正の区切り「翻訳器」・指摘 5XTB2）";

    /// <summary>要素の型が object の並びの、利用者の Equals(object) を持つ要素の行を断る理由（4XT5）</summary>
    private const string UserEqualsObjectElement =
        "要素の型が object の並びの Contains は要素の Equals(object) が答えるので、列の型と違う型の要素がその型を上書きした利用者の Equals(object) を持つと、QuickER 版の翻訳器が上書きした型を名指しして断る（修正の区切り「翻訳器」・指摘 4XT5。docs/code-generation-queries.md「Null compensation」の要素の型が object の並び）";

    /// <summary>静的な型が object の辺を持つ == / != の行を断る理由（4XT5 の隣）</summary>
    private const string ObjectReferenceEquality =
        "静的な型が object の辺を持つ == と != は、C# では参照の比較になる（箱に入れた値はどの行でも等しくなく、読み戻した文字列は比べる値と別のインスタンス）ので、null の定数との比較を除き、QuickER 版の翻訳器が型の種類を見ずに断る（修正の区切り「翻訳器」・指摘 4XT5 の隣。docs/code-generation-queries.md「Null compensation」）";

    /// <summary>静的な型が object の辺を持つ == / != を断る例外の文の断片</summary>
    private const string ObjectReferenceEqualityFragment =
        "An == or != with an operand of static type object is a reference comparison";

    /// <summary>列の側の数でない変換の行を断る理由（5S2T11・6XTB7・6S2T3）</summary>
    private const string ColumnNonNumericConversion =
        "列の側の数でない変換（DateTime から DateTimeOffset・利用者の変換演算子）は SQL が列の値で繰り返せないので、QuickER 版の翻訳器が変換を名指しして断る（修正の区切り「翻訳器」・指摘 5S2T11・6XTB7・6S2T3。docs/code-generation-queries.md「Letter case, whitespace, and date parts」の列の側の変換）";

    /// <summary>
    /// 修正の区切り「翻訳器」で直した行のうち、利用者のコードが答える比較・Equals・IN・Contains と列の側の数でない変換を、QuickER 版の
    /// 翻訳器（SQL Server・SQLite）が名指しして断る行と、例外の文の断片
    /// </summary>
    private static IReadOnlyDictionary<string, KnownRefusal> TranslatorFixRefusals { get; } =
        new Dictionary<string, KnownRefusal>(StringComparer.Ordinal)
        {
            ["vo-xy-user-equality-value"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Equality of XYValue"
            ),
            ["vo-xy-user-equality-negated-value"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Equality of XYValue"
            ),
            ["vo-xy-user-equality-null-variable"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Equality of XYValue"
            ),
            ["vo-xy-user-equality-negated-null-variable"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Equality of XYValue"
            ),
            ["vo-xy-user-equality-not-equals-value"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Inequality of XYValue"
            ),
            ["vo-xy-user-equality-not-equals-null-variable"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_Inequality of XYValue"
            ),
            ["vo-xy-user-equals-string"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of XYValue*: x.XY.Equals("
            ),
            ["vo-xy-user-equals-string-negated"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of XYValue*: x.XY.Equals("
            ),
            ["vo-ratio-user-ordered-raw-less"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_LessThan of ValueObjectOrderedBase"
            ),
            ["vo-ratio-user-ordered-raw-less-negated"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_LessThan of ValueObjectOrderedBase"
            ),
            ["vo-ratio-user-ordered-raw-greater"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_GreaterThan of ValueObjectOrderedBase"
            ),
            ["vo-ratio-user-ordered-raw-greater-negated"] = new(
                UserValueObjectOperator,
                "A user-defined operator op_GreaterThan of ValueObjectOrderedBase"
            ),
            ["vo-group-user-equals-operator"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of GroupValue"
            ),
            ["vo-group-user-equals-method"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of GroupValue*: x.Group.Equals("
            ),
            ["vo-group-user-equals-object"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of GroupValue*: x.Group.Equals("
            ),
            ["vo-group-user-equals-list-contains"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of GroupValue"
            ),
            ["vo-group-user-equals-hash-set-contains"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of GroupValue"
            ),
            ["vo-ansi-base-only-equals-operator"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of AnsiValue"
            ),
            ["vo-ansi-base-only-equals-method"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of AnsiValue*: x.Ansi.Equals("
            ),
            ["vo-ansi-base-only-equals-list-contains"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of AnsiValue"
            ),
            ["vo-ansi-base-only-equals-hash-set-contains"] = new(
                UserValueObjectEquals,
                "A user-defined Equals of AnsiValue"
            ),
            ["vo-name-user-range-contains"] = new(
                OverridingContains,
                "A Contains answered by TranslatorParityBindingRange"
            ),
            ["user-extension-contains-static"] = new(
                NonFrameworkStaticContains,
                "A user-defined Contains of IgnoreCaseStringArrayExtensions"
            ),
            ["user-extension-contains-static-negated"] = new(
                NonFrameworkStaticContains,
                "A user-defined Contains of IgnoreCaseStringArrayExtensions"
            ),
            [TranslatorParityPredicateRows.StaticContainsNonComparerThirdArgument] = new(
                NonFrameworkStaticContains,
                "A user-defined Contains of TranslatorParityContainsExtensions"
            ),
            ["queryable-contains-over-list"] = new(
                NonFrameworkStaticContains,
                "A Contains declared by Queryable"
            ),
            ["boxed-list-contains-user-equals-element"] = new(
                UserEqualsObjectElement,
                "A user-defined Equals of TranslatorParityPredicateRows.IntEqualKey"
            ),
            ["boxed-decimal-bigint-equals-boxed-value"] = new(
                ObjectReferenceEquality,
                ObjectReferenceEqualityFragment
            ),
            ["boxed-decimal-bigint-not-equals-boxed-value"] = new(
                ObjectReferenceEquality,
                ObjectReferenceEqualityFragment
            ),
            ["boxed-name-equals-boxed-name-value"] = new(
                ObjectReferenceEquality,
                ObjectReferenceEqualityFragment
            ),
            ["boxed-name-equals-boxed-same-column"] = new(
                ObjectReferenceEquality,
                ObjectReferenceEqualityFragment
            ),
            ["boxed-name-one-side-object-value"] = new(
                ObjectReferenceEquality,
                ObjectReferenceEqualityFragment
            ),
            ["contains-receiver-array-list-overriding-contains"] = new(
                OverridingContains,
                "A Contains answered by TranslatorParityPredicateRows.IgnoreCaseArrayList"
            ),
            ["contains-receiver-sorted-set-overriding-contains"] = new(
                OverridingContains,
                "A Contains answered by TranslatorParityPredicateRows.NeighborSortedSet"
            ),
            ["column-datetime-to-offset-greater-or-equal"] = new(
                ColumnNonNumericConversion,
                "The conversion from DateTime to DateTimeOffset"
            ),
            ["user-conversion-date-part-fiscal-year"] = new(
                ColumnNonNumericConversion,
                "The conversion from DateTime to FiscalDate"
            ),
            ["vo-name-user-bool"] = new(
                ColumnNonNumericConversion,
                "The conversion from NameValue to Boolean"
            ),
            ["vo-name-user-bool-not"] = new(
                ColumnNonNumericConversion,
                "The conversion from NameValue to Boolean"
            ),
            ["vo-name-user-bool-double-not"] = new(
                ColumnNonNumericConversion,
                "The conversion from NameValue to Boolean"
            ),
            ["vo-xy-user-conversion-to-string"] = new(
                ColumnNonNumericConversion,
                "The conversion from XYValue to String"
            ),
            ["vo-xy-user-conversion-to-string-like"] = new(
                ColumnNonNumericConversion,
                "The conversion from XYValue to String"
            ),
        };

    /// <summary>
    /// QuickER 版の SQL Server・SQLite の両方で C# と違う行を返す、組み立てた条件の全体の否定の行と、その理由。
    /// 派生の <c>Known</c> が足す。インメモリは C# のまま評価するので載せない
    /// </summary>
    protected static IReadOnlyDictionary<string, string> QuickErNegatedCompositeKnown { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["nullable-decimal-negated-greater-inside-and"] = NegatedCompositeCondition,
        };

    private const string NegatedCompositeCondition =
        "docs/code-generation-queries.md「Null compensation」の Known limitation（否定を比較の中へ押し下げるのは、否定が比較の直上にあるときだけ）。"
        + "!(a > b && c) は個々の比較を補った上で NOT (...) で包むので、中の比較が NULL で UNKNOWN になった行を NOT (UNKNOWN) が落とす（C# の持ち上げた比較は偽で、その否定は真）";

    /// <summary>
    /// QuickER 版の翻訳器が断る、値を変える変換・算術・条件式を持つ並びのキーと述語の行（5HA1・5HA2・6HA2 の EF Core 版の行の隣。
    /// QuickER 版は形を名指しして断るので、黙って違う行を返さない）
    /// </summary>
    private static IEnumerable<KeyValuePair<string, KnownRefusal>> ComputedKeyRefusals =>
        [
            KeyValuePair.Create(
                "ordering-sign-cast-negative-key",
                new KnownRefusal(
                    OrderingExpressionKey,
                    "Only entity properties can be specified as an ordering"
                )
            ),
            KeyValuePair.Create(
                "ordering-truncating-cast-then-id",
                new KnownRefusal(
                    OrderingExpressionKey,
                    "Only entity properties can be specified as an ordering"
                )
            ),
            KeyValuePair.Create(
                "ordering-cast-only-key",
                new KnownRefusal(
                    "並びのキーの列の側の値を変える変換（double の列の long への変換）は、C# が小数を落とし SQL が落とさないので、QuickER 版の翻訳器が変換を名指しして断る（docs/code-generation-queries.md「Letter case, whitespace, and date parts」の Known limitation・台帳 tl1）",
                    "can change the column's value"
                )
            ),
            KeyValuePair.Create(
                "user-decimal-tolerance-contains-int-column",
                new KnownRefusal(
                    "答える Contains が許可リストの外の利用者の型（ICollection<T> でない・自前の Contains）は、既定の等値で比べると分からないので、QuickER 版の翻訳器が答える型を名指しして断る（台帳 tl2）",
                    "cannot be translated to SQL: it is not known to compare by the default equality"
                )
            ),
            KeyValuePair.Create(
                "int-conditional-with-decimal-equality-equals-decimal",
                new KnownRefusal(
                    ConditionalValue,
                    "entity columns cannot appear in a value position"
                )
            ),
            KeyValuePair.Create(
                "int-conditional-with-decimal-equality-equals-int",
                new KnownRefusal(
                    ConditionalValue,
                    "entity columns cannot appear in a value position"
                )
            ),
            KeyValuePair.Create(
                "decimal-list-contains-int-conditional-with-decimal-equality",
                new KnownRefusal(ConditionalValue, "This expression cannot be translated to SQL")
            ),
        ];

    /// <summary>列どうしの算術・算術の後の変換を持つ並びのキーの断りの理由</summary>
    internal const string OrderingExpressionKey =
        "並びのキーは列（値を保つ変換・符号だけの変換を含む）だけを読み、列の算術とその後の変換を持つキーは SQL の列として書けないので、QuickER 版の翻訳器がキーを名指しして断る（台帳 tl1）";

    /// <summary>列を読む条件式を比べる値・Contains の項目に持つ述語の断りの理由</summary>
    private const string ConditionalValue =
        "列を読む条件式（probe_id == 3m ? 1 : 0）は QuickER 版の翻訳器が翻訳できない式で、比べる値・Contains の項目の位置に列を置けないので断る（docs/code-generation-queries.md「Queries (expression tree → SQL)」・台帳 ha4）";

    /// <summary>
    /// 述語の表（<see cref="TranslatorParityPredicateRows"/>）の 1 行が、C# と同じ行を返すことを検証する
    /// </summary>
    /// <remarks>
    /// 行は式の翻訳の NULL の補償・否定の反転と畳み込み・IN の null の要素・空の IN・bool 列の短縮形などの形を持つ。
    /// small_child の行は、親子のシード（<see cref="SeedCrossTypeFamilyAsync"/>）を入れてから比べる。big_parent の行は
    /// <see cref="WideBigParents"/>、整数部の大きい probes の行は probes のシードに <see cref="WideProbes"/> を足してから比べる。
    /// </remarks>
    [Theory(DisplayName = "[翻訳パリティ] 述語の表の行が C# と同じ行を返す")]
    [MemberData(
        nameof(TranslatorParityPredicateRows.Ids),
        MemberType = typeof(TranslatorParityPredicateRows)
    )]
    public async Task Predicate_MatchesCSharp(string id)
    {
        await SetUpAsync();

        if (KnownRefusals.TryGetValue(id, out var refusal))
        {
            var run = () => RunPredicateRowAsync(id);
            var thrown = await run.Should()
                .ThrowAsync<NotSupportedException>(
                    "行 {0} は翻訳器が断ると宣言している（{1}）。断らなくなったら宣言を消す",
                    id,
                    refusal.Reason
                );
            thrown.WithMessage($"*{refusal.MessageFragment}*");

            return;
        }

        await RunPredicateRowAsync(id);
    }

    /// <summary>
    /// probes の並び替えの行：述語で絞り、キーで並べ（同じキーは probe_id の昇順）、C# の OrderBy と ThenBy の並びと一致することを表明する
    /// </summary>
    private async Task ShouldOrderLikeCSharpAsync(OrderedProbePredicate ordered)
    {
        var repository = Repository<IProbeRepository>();

        if (ordered.BulkInsertNotes)
        {
            // [ で始まる列名 [memo を持つ子を SqlBulkCopy（SQL Server）・INSERT の束（SQLite）・ストア（インメモリ）で入れる
            var inserted = await Repository<IProbeNoteRepository>()
                .BulkInsertAsync(SeedProbeNotes(), Ct);
            inserted.Should().Be(SeedProbeNotes().Count);
        }
        else if (ordered.Include)
        {
            var notes = Repository<IProbeNoteRepository>();

            foreach (var note in SeedProbeNotes())
            {
                await notes.InsertAsync(note, Ct);
            }
        }

        var stored = await repository.Query().ToListAsync(Ct);
        var filtered = stored.Where(ordered.Predicate.Compile());
        var key = ordered.Key.Compile();
        var expectedOrder = ordered.Descending
            ? filtered.OrderByDescending(key)
            : filtered.OrderBy(key);

        if (ordered.ThenKey is { } thenKey)
        {
            expectedOrder = expectedOrder.ThenBy(thenKey.Compile());
        }

        IEnumerable<ProbeEntity> expectedPage = expectedOrder.ThenBy(p => p.ProbeId);
        expectedPage = ordered.Skip is { } skipped ? expectedPage.Skip(skipped) : expectedPage;
        expectedPage = ordered.Take is { } count ? expectedPage.Take(count) : expectedPage;
        expectedPage = ordered.First ? expectedPage.Take(1) : expectedPage;
        var expected = expectedPage.Select(p => p.ProbeId).ToList();

        var query = repository.Query().Where(ordered.Predicate);
        query = ordered.Descending
            ? query.OrderByDescending(ordered.Key)
            : query.OrderBy(ordered.Key);

        // 2 本目のキー（SqlQuery の OrderBy は前のキーの後ろへ足す＝ThenBy）
        if (ordered.ThenKey is { } secondKey)
        {
            query = query.OrderBy(secondKey);
        }

        // 同じキーの行は probe_id の昇順（Include の形は Include した問い合わせの続きで並べる）
        query = ordered.Include
            ? query.Include(p => p.ProbeNotes).OrderBy(p => p.ProbeId)
            : query.OrderBy(p => p.ProbeId);

        if (ordered.Skip is { } skip)
        {
            query = query.Skip(skip);
        }

        if (ordered.Take is { } take)
        {
            query = query.Take(take);
        }

        IReadOnlyList<ProbeEntity> rows = ordered.First
            ? (await query.FirstOrDefaultAsync(Ct)) is { } first
                ? [first]
                : []
            : await query.ToListAsync(Ct);
        var actual = rows.Select(p => p.ProbeId).ToList();

        actual.Should().Equal(expected, "キー {0} の並びは C# の並びと同じであるべき", ordered.Key);

        if (ordered.Include)
        {
            foreach (var row in rows)
            {
                row.ProbeNotes.Select(note => (note.ProbeNoteId, note.Memo))
                    .Should()
                    .BeEquivalentTo(
                        SeedProbeNotes()
                            .Where(note => note.ProbeId == row.ProbeId)
                            .Select(note => (note.ProbeNoteId, note.Memo)),
                        "probe {0} の Include した子は BulkInsert したとおりに読み戻すべき",
                        row.ProbeId
                    );
            }
        }
    }

    /// <summary>
    /// probe_notes のシード（並び替えの Include の行だけが入れる。<c>[</c> で始まる列名 <c>[memo</c> へ、<c>[</c> で始まる値と NULL も書く）
    /// </summary>
    internal static IReadOnlyList<ProbeNoteEntity> SeedProbeNotes() =>
        [
            new()
            {
                ProbeNoteId = 1,
                ProbeId = 1,
                Memo = "[first",
            },
            new()
            {
                ProbeNoteId = 2,
                ProbeId = 1,
                Memo = "second",
            },
            new()
            {
                ProbeNoteId = 3,
                ProbeId = 3,
                Memo = "x]y",
            },
            new()
            {
                ProbeNoteId = 4,
                ProbeId = 5,
                Memo = null,
            },
        ];

    /// <summary>述語の表の 1 行を、行の入力の表へシードを入れてから C# と突き合わせる</summary>
    private async Task RunPredicateRowAsync(string id)
    {
        switch (TranslatorParityPredicateRows.Table[id].Input)
        {
            case ProbePredicate probe:
                await ShouldMatchCSharpAsync(probe.Predicate, Known.GetValueOrDefault(id));
                break;

            case OrderedProbePredicate ordered:
                await ShouldOrderLikeCSharpAsync(ordered);
                break;

            case SmallChildPredicate child:
                await SeedCrossTypeFamilyAsync();
                await ShouldMatchCSharpAsync(
                    Repository<ISmallChildRepository>(),
                    child.Predicate,
                    c => c.Id,
                    CrossTypeChildCount,
                    known: Known.GetValueOrDefault(id)
                );
                break;

            case BigParentPredicate parent:
                var parents = Repository<IBigParentRepository>();
                foreach (var seed in WideBigParents())
                {
                    await parents.InsertAsync(seed, Ct);
                }

                await ShouldMatchCSharpAsync(
                    parents,
                    parent.Predicate,
                    p => p.Id,
                    WideBigParents().Count,
                    known: Known.GetValueOrDefault(id)
                );
                break;

            case WideProbePredicate wide:
                var probes = Repository<IProbeRepository>();

                if (wide.BulkInsert)
                {
                    (await probes.BulkInsertAsync(WideProbes(), Ct))
                        .Should()
                        .Be(WideProbes().Count);
                }
                else
                {
                    foreach (var seed in WideProbes())
                    {
                        await probes.InsertAsync(seed, Ct);
                    }
                }

                await ShouldMatchCSharpAsync(
                    probes,
                    wide.Predicate,
                    p => p.ProbeId,
                    SeedProbes().Count + WideProbes().Count,
                    known: Known.GetValueOrDefault(id)
                );
                break;

            case SeededProbePredicate seeded:
                var seededProbes = Repository<IProbeRepository>();
                var seedSet = TranslatorParityPredicateRows.SeedSet(seeded.Seed);

                foreach (var seed in seedSet)
                {
                    await seededProbes.InsertAsync(seed, Ct);
                }

                await ShouldMatchCSharpAsync(
                    seededProbes,
                    seeded.Predicate,
                    p => p.ProbeId,
                    SeedProbes().Count + seedSet.Count,
                    BinaryColumnLengths,
                    Known.GetValueOrDefault(id)
                );
                break;

            case ValueObjectProbePredicate valueObject:
                // 同じ DB の probes を値オブジェクトのフィクスチャのリポジトリで読む（インメモリはストアが別なので同じシードを写して入れる）
                using (var provider = CreateValueObjectProvider())
                {
                    var valueObjectProbes = provider.GetRequiredService<Vo.IProbeRepository>();

                    if (ValueObjectStoreIsSeparate)
                    {
                        foreach (var seed in SeedValueObjectProbes())
                        {
                            await valueObjectProbes.InsertAsync(seed, Ct);
                        }
                    }

                    var stored = await valueObjectProbes.Query().ToListAsync(Ct);
                    stored.Should().HaveCount(SeedProbes().Count);
                    var expected = stored
                        .Where(valueObject.Predicate.Compile())
                        .Select(p => p.ProbeId.Value)
                        .ToList();
                    var actual = (
                        await valueObjectProbes.Query().Where(valueObject.Predicate).ToListAsync(Ct)
                    )
                        .Select(p => p.ProbeId.Value)
                        .ToList();

                    foreach (var (wrap, wrapped) in ConditionRewriteWraps.Of(valueObject.Predicate))
                    {
                        (await valueObjectProbes.Query().Where(wrapped).ToListAsync(Ct))
                            .Select(p => p.ProbeId.Value)
                            .Should()
                            .BeEquivalentTo(
                                actual,
                                "条件 {0} を {1} で包んでも同じ行を返すべき",
                                valueObject.Predicate,
                                wrap
                            );
                    }

                    if (Known.TryGetValue(id, out var valueObjectKnown))
                    {
                        actual
                            .Should()
                            .NotBeEquivalentTo(
                                expected,
                                "条件 {0} は C# と割れると宣言している（{1}）。一致するようになったら宣言を消す",
                                valueObject.Predicate,
                                valueObjectKnown
                            );

                        break;
                    }

                    actual
                        .Should()
                        .BeEquivalentTo(
                            expected,
                            "条件 {0} は C# の意味論と同じ行を返すべき",
                            valueObject.Predicate
                        );
                }

                break;

            default:
                throw new InvalidOperationException($"行 {id} の入力の型を扱えない");
        }
    }

    // ===== 値の束縛の生成の表 =====

    /// <summary>派生が担う実装先（属性 <see cref="RuntimeCellAttribute"/> の述語の一致の実装先）</summary>
    private RuntimeTarget BindingTarget =>
        GetType()
            .GetCustomAttributes<RuntimeCellAttribute>(inherit: false)
            .Single(cell => cell.Feature == RuntimeFeatures.TranslatorParity)
            .Target;

    /// <summary>
    /// 値の束縛の生成の表（<see cref="TranslatorParityBindingRows"/>）の 1 行が、C# の評価と同じ答えを返すことを検証する
    /// （例外は不一致。既知の失敗は <see cref="TranslatorParityBindingKnownFailures"/> と厳密に照合する）
    /// </summary>
    /// <remarks>
    /// Query は当たる行のキーを、ExecuteDelete は消した数と残った行のキー（C# の補集合）を比べる。ExecuteUpdate の経路は EF Core 版だけが持つ
    /// （QuickER 版の Repository に ExecuteUpdate は無い＝作らない形の宣言）。
    /// </remarks>
    [Theory(DisplayName = "[翻訳パリティ] 値の束縛の生成の表の行が C# と同じ答えを返す")]
    [MemberData(
        nameof(TranslatorParityBindingRows.QuickErIds),
        MemberType = typeof(TranslatorParityBindingRows)
    )]
    public async Task Binding_MatchesCSharp(string id) =>
        TranslatorParityBindingKnownFailures.AssertRow(
            BindingTarget,
            id,
            await RunBindingRowAsync(id)
        );

    /// <summary>
    /// 分岐の軸の台帳の指摘のセル（この実装先を範囲に持つ、値の束縛の生成の表に結んだ項目の必ず含む行）を流し、未修正の項目はセルが C# と割れて
    /// 項目の Pending に当たり、修正済みの項目はセルで証拠が出ることを照合する（<see cref="TranslatorParityBindingEvidence.CellProblems"/>）
    /// </summary>
    [Fact(
        DisplayName = "[翻訳パリティ] 値の束縛の台帳の指摘のセルは、未修正なら項目の Pending に当たり、修正済みなら証拠が出る"
    )]
    public async Task LedgerCells_FollowStatus()
    {
        var outcomes = new Dictionary<string, BindingRunOutcome>(StringComparer.Ordinal);

        foreach (var id in TranslatorParityBindingEvidence.CellRowIdsFor(BindingTarget))
        {
            outcomes[id] = await RunBindingRowAsync(id);
        }

        TranslatorParityBindingEvidence.CellProblems(BindingTarget, outcomes).Should().BeEmpty();
    }

    /// <summary>値の束縛の生成の表の 1 行を、実装先を作り直してシードを入れてから流し、C# の評価と比べた結果を返す</summary>
    private async Task<BindingRunOutcome> RunBindingRowAsync(string id)
    {
        await SetUpAsync();

        var row = TranslatorParityBindingRows.Rows[id].Input;
        BindingRunOutcome outcome;

        switch (row.Entity)
        {
            case BindingEntity.Probe:
                outcome = await RunBindingAsync(
                    Repository<IProbeRepository>(),
                    (Expression<Func<ProbeEntity, bool>>)row.Predicate,
                    p => p.ProbeId,
                    row.QueryPath
                );
                break;

            case BindingEntity.SmallChild:
                await SeedCrossTypeFamilyAsync();
                outcome = await RunBindingAsync(
                    Repository<ISmallChildRepository>(),
                    (Expression<Func<SmallChildEntity, bool>>)row.Predicate,
                    c => c.Id,
                    row.QueryPath
                );
                break;

            case BindingEntity.ValueObjectProbe:
                // 同じ DB の probes を値オブジェクトのフィクスチャのリポジトリで読む（インメモリはストアが別なので同じシードを写して入れる）
                using (var provider = CreateValueObjectProvider())
                {
                    var probes = provider.GetRequiredService<Vo.IProbeRepository>();

                    if (ValueObjectStoreIsSeparate)
                    {
                        foreach (var seed in SeedValueObjectProbes())
                        {
                            await probes.InsertAsync(seed, Ct);
                        }
                    }

                    var predicate = (Expression<Func<Vo.ProbeEntity, bool>>)row.Predicate;
                    outcome = await RunBindingAsync(
                        () => probes.Query().ToListAsync(Ct),
                        () => probes.Query().Where(predicate).ToListAsync(Ct),
                        () =>
                            probes
                                .Query()
                                .Where(predicate)
                                .ExecuteDeleteAsync(cascadeDelete: false, Ct),
                        predicate,
                        p => p.ProbeId.Value,
                        row.QueryPath
                    );
                }

                break;

            default:
                var parents = Repository<IBigParentRepository>();

                foreach (var seed in WideBigParents())
                {
                    await parents.InsertAsync(seed, Ct);
                }

                outcome = await RunBindingAsync(
                    parents,
                    (Expression<Func<BigParentEntity, bool>>)row.Predicate,
                    p => p.Id,
                    row.QueryPath
                );
                break;
        }

        return outcome;
    }

    /// <summary>
    /// 値オブジェクトのフィクスチャ（<c>TranslatorParityVoFixture</c>）のリポジトリを登録した DI コンテナを返す（DB を持つ実装先は
    /// <see cref="CreateProviderAsync"/> が作ったスキーマと同じ接続。値の束縛の生成の表の列の側の形 value-object の行が使う）
    /// </summary>
    protected abstract ServiceProvider CreateValueObjectProvider();

    /// <summary>値オブジェクトのリポジトリのストアがシードの入ったストアと別か（インメモリ。別なら同じシードを写して入れる）</summary>
    protected virtual bool ValueObjectStoreIsSeparate => false;

    /// <summary>
    /// probes のシード（<see cref="SeedProbes"/>）を値オブジェクトのフィクスチャのエンティティへ写したもの（値は各値オブジェクトの Create を通す。
    /// 呼ぶたびに新しいインスタンスを返す）
    /// </summary>
    internal static IReadOnlyList<Vo.ProbeEntity> SeedValueObjectProbes() =>
        [
            .. SeedProbes()
                .Select(seed =>
                {
                    var copy = new Vo.ProbeEntity();

                    foreach (
                        var target in typeof(Vo.ProbeEntity)
                            .GetProperties()
                            .Where(property =>
                                property.GetCustomAttribute<System.ComponentModel.DataAnnotations.Schema.ColumnAttribute>()
                                    is not null
                            )
                    )
                    {
                        var value = typeof(ProbeEntity).GetProperty(target.Name)!.GetValue(seed);
                        target.SetValue(
                            copy,
                            value is null
                                ? null
                                : target
                                    .PropertyType.GetMethod(
                                        "Create",
                                        BindingFlags.Public
                                            | BindingFlags.Static
                                            | BindingFlags.FlattenHierarchy,
                                        [value.GetType()]
                                    )!
                                    .Invoke(null, [value])
                        );
                    }

                    return copy;
                }),
        ];

    /// <summary>値の束縛の生成の表の既知の失敗の項目は、この実装先が流す行を名指す</summary>
    [Fact(
        DisplayName = "[翻訳パリティ] 値の束縛の既知の失敗は、この実装先が流す生成の表の行を名指す"
    )]
    public void BindingKnown_NamesRowsTheTargetRuns() =>
        TranslatorParityBindingKnownFailures.Problems(BindingTarget).Should().BeEmpty();

    /// <summary>
    /// パラメータの捕まえ方の自己検査：並列に流れる流れは、それぞれ自分の範囲の中のコマンドのパラメータだけを集め、範囲の外のコマンドは
    /// どこにも書かない（SqlClient の診断の通知と、EF Core のインターセプターが書く口の両方）
    /// </summary>
    [Fact(
        DisplayName = "[翻訳パリティ] 値の束縛のパラメータの捕まえ方は、並列の流れのコマンドを混ぜない"
    )]
    public async Task BindingCapture_KeepsParallelRunsApart()
    {
        using var listener = new System.Diagnostics.DiagnosticListener(
            BindingParameterCapture.SqlClientListenerName
        );
        var started = new Rendezvous(3);
        var written = new Rendezvous(3);

        async Task<IReadOnlyList<CapturedParameter>> FlowAsync(string name, bool viaListener)
        {
            using var scope = BindingParameterCapture.Begin();
            await started.ArriveAsync();

            using var command = new Microsoft.Data.SqlClient.SqlCommand($"SELECT @{name}");
            command.Parameters.Add(new Microsoft.Data.SqlClient.SqlParameter($"@{name}", name));

            if (viaListener)
            {
                listener.Write(
                    "Microsoft.Data.SqlClient." + BindingParameterCapture.WriteCommandBefore,
                    new { Command = command }
                );
            }
            else
            {
                BindingParameterCapture.Record(command);
            }

            await written.ArriveAsync();

            return scope.Parameters;
        }

        var flows = await Task.WhenAll(
            Task.Run(() => FlowAsync("a", viaListener: true)),
            Task.Run(() => FlowAsync("b", viaListener: false)),
            Task.Run(() => FlowAsync("c", viaListener: true))
        );

        flows[0].Select(parameter => parameter.Name).Should().Equal("@a");
        flows[1].Select(parameter => parameter.Name).Should().Equal("@b");
        flows[2].Select(parameter => parameter.Name).Should().Equal("@c");

        // 範囲の外のコマンドはどこにも書かない（例外にもしない）
        using var outside = new Microsoft.Data.SqlClient.SqlCommand("SELECT @outside");
        outside.Parameters.Add(new Microsoft.Data.SqlClient.SqlParameter("@outside", 1));
        BindingParameterCapture.Record(outside);
    }

    /// <summary>決まった数の流れがそろうまで待つ</summary>
    private sealed class Rendezvous(int count)
    {
        private readonly TaskCompletionSource _all = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _arrived;

        public Task ArriveAsync()
        {
            if (Interlocked.Increment(ref _arrived) == count)
            {
                _all.SetResult();
            }

            return _all.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        }
    }

    /// <summary>行の経路を流し、C# の評価（同じ実装先から読み戻した全行へ述語を当てた結果）と比べた結果を返す</summary>
    private static Task<BindingRunOutcome> RunBindingAsync<TEntity, TKey>(
        IRepository<TEntity, TKey> repository,
        Expression<Func<TEntity, bool>> predicate,
        Func<TEntity, long> key,
        string path
    )
        where TEntity : EntityBaseCore, new() =>
        RunBindingAsync(
            () => repository.Query().ToListAsync(Ct),
            () => repository.Query().Where(predicate).ToListAsync(Ct),
            () => repository.Query().Where(predicate).ExecuteDeleteAsync(cascadeDelete: false, Ct),
            predicate,
            key,
            path
        );

    /// <summary>
    /// 行の経路を流し、C# の評価と比べた結果を返す本体（リポジトリの型はフィクスチャの名前空間ごとに別なので、全行の取得・条件の取得・
    /// 条件の削除を関数で受ける）
    /// </summary>
    private static async Task<BindingRunOutcome> RunBindingAsync<TEntity>(
        Func<Task<IReadOnlyList<TEntity>>> all,
        Func<Task<IReadOnlyList<TEntity>>> where,
        Func<Task<int>> delete,
        Expression<Func<TEntity, bool>> predicate,
        Func<TEntity, long> key,
        string path
    )
    {
        var stored = await all();
        var compiled = predicate.Compile();
        var hits = stored.Where(compiled).Select(key).ToList();
        var expected =
            path == TranslatorParityBindingRows.ExecuteDelete
                ? $"deleted={hits.Count} remaining={BindingRunOutcome.Keys(stored.Select(key).Except(hits))}"
                : BindingRunOutcome.Keys(hits);
        IReadOnlyList<CapturedParameter> parameters;
        IReadOnlyList<string> commandTexts;
        string actual;

        using (var capture = BindingParameterCapture.Begin())
        {
            try
            {
                if (path == TranslatorParityBindingRows.ExecuteDelete)
                {
                    actual = $"deleted={await delete()}";
                }
                else
                {
                    actual = BindingRunOutcome.Keys((await where()).Select(key));
                }
            }
            catch (Exception exception)
            {
                return BindingRunOutcome.Threw(path, expected, exception, capture.Parameters) with
                {
                    CommandTexts = capture.CommandTexts,
                };
            }

            parameters = capture.Parameters;
            commandTexts = capture.CommandTexts;
        }

        if (path == TranslatorParityBindingRows.ExecuteDelete)
        {
            var remaining = (await all()).Select(key);
            actual += $" remaining={BindingRunOutcome.Keys(remaining)}";
        }

        return BindingRunOutcome.Compared(path, expected, actual, parameters) with
        {
            CommandTexts = commandTexts,
        };
    }

    // ===== 列を含まない部分式（クロージャの値・定数）は先に評価する =====

    /// <summary>
    /// 「null なら絞らない」書き方が、絞らない側・絞る側の両方で C# と同じ行を返すことを検証する
    /// </summary>
    /// <remarks>
    /// 列を含まない比較（<c>filter == null</c>）を値どうしのパラメータ比較にすると、NULL を束縛した <c>@p0 = @p1</c> が
    /// UNKNOWN になり、絞らないはずの条件が NULL の行だけを返す。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] null なら絞らない書き方が C# と同じ行を返す")]
    public async Task NullFilterIdiom_MatchesCSharp()
    {
        await SetUpAsync();

        string? none = null;
        string? alice = "Alice";

        await ShouldMatchCSharpAsync(x => none == null || x.Name == none);
        await ShouldMatchCSharpAsync(x => alice == null || x.Name == alice);
        await ShouldMatchCSharpAsync(x => none != null && x.Name == none);
        await ShouldMatchCSharpAsync(x => alice != null && x.Name == alice);
    }

    /// <summary>列を含まない bool の部分式が、論理演算のどちら側にあっても C# と同じ行を返すことを検証する</summary>
    [Fact(DisplayName = "[翻訳パリティ] 列を含まない bool の部分式を先に評価する")]
    public async Task ColumnFreeBoolean_IsEvaluatedFirst()
    {
        await SetUpAsync();

        var on = true;
        var off = false;

        await ShouldMatchCSharpAsync(x => on || x.IsActive);
        await ShouldMatchCSharpAsync(x => off || x.IsActive);
        await ShouldMatchCSharpAsync(x => on && x.IsActive);
        await ShouldMatchCSharpAsync(x => off && x.IsActive);
        await ShouldMatchCSharpAsync(x => x.IsActive && !on);
        await ShouldMatchCSharpAsync(x => x.IsActive || !off);
        await ShouldMatchCSharpAsync(x => on);
        await ShouldMatchCSharpAsync(x => !on);
    }

    /// <summary>
    /// 左辺で結論が決まるとき、右辺の列を含まない部分を評価しないことを検証する（C# の短絡評価）
    /// </summary>
    /// <remarks><c>text</c> は null なので、右辺の <c>text.Length</c> を評価すると NullReferenceException になる。</remarks>
    [Fact(DisplayName = "[翻訳パリティ] 論理演算は C# と同じく左から短絡する")]
    public async Task LogicalOperators_ShortCircuitLikeCSharp()
    {
        await SetUpAsync();

        string? text = null;

        await ShouldMatchCSharpAsync(x => text == null || (text.Length > 3 && x.IsActive));
        await ShouldMatchCSharpAsync(x => text != null && (text.Length > 3 || x.IsActive));
    }

    // ===== 固定長の列の LIKE =====

    /// <summary>
    /// 固定長の列（<c>nchar(10)</c>）への StartsWith / EndsWith / Contains が C# と同じ行を返すことを検証する
    /// </summary>
    /// <remarks>
    /// パターンを列の固定長の型で束縛すると、パターン自体が空白で詰められ（<c>'ab%       '</c>）一致しなくなる。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] 固定長の列の文字列一致が C# と同じ行を返す")]
    public async Task StringMatchOnFixedLengthColumn_MatchesCSharp()
    {
        await SetUpAsync();

        await ShouldMatchCSharpAsync(x => x.Code != null && x.Code.StartsWith("ab"));
        await ShouldMatchCSharpAsync(x => x.Code != null && x.Code.EndsWith("c"));
        await ShouldMatchCSharpAsync(x => x.Code != null && x.Code.Contains("ab"));
    }

    /// <summary>char を受ける多重定義の文字列一致が、C# と同じ行を返すことを検証する</summary>
    [Fact(DisplayName = "[翻訳パリティ] char を受ける文字列一致が C# と同じ行を返す")]
    public async Task StringMatchWithCharArgument_MatchesCSharp()
    {
        await SetUpAsync();

        await ShouldMatchCSharpAsync(x => x.Name != null && x.Name.Contains('l'));
        await ShouldMatchCSharpAsync(x => x.Name != null && x.Name.StartsWith('A'));
        await ShouldMatchCSharpAsync(x => x.Name != null && x.Name.EndsWith('e'));
    }

    // ===== IsNullOrEmpty / IsNullOrWhiteSpace =====

    /// <summary>
    /// <c>string.IsNullOrEmpty</c> / <c>IsNullOrWhiteSpace</c> が、空白だけ・タブ・全角空白・改行を含む値で
    /// C# と同じ行を返すことを検証する（可変長の name 列と固定長の code 列の両方）
    /// </summary>
    /// <remarks>
    /// SQL Server の <c>col = ''</c> は末尾の空白を無視して比べるため、空白だけの値も空とみなす。
    /// code 列（<c>nchar(10)</c>）は SQL Server では詰めて格納・返却されるので、C# の結論も詰めた値に対して出す（基底の期待値の取り方）。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] IsNullOrEmpty / IsNullOrWhiteSpace が C# と同じ行を返す")]
    public async Task NullOrEmptyChecks_MatchCSharp()
    {
        await SetUpAsync();

        await ShouldMatchCSharpAsync(x => string.IsNullOrEmpty(x.Name));
        await ShouldMatchCSharpAsync(x => !string.IsNullOrEmpty(x.Name));
        await ShouldMatchCSharpAsync(x => string.IsNullOrWhiteSpace(x.Name));
        await ShouldMatchCSharpAsync(x => !string.IsNullOrWhiteSpace(x.Name));
        await ShouldMatchCSharpAsync(x => string.IsNullOrEmpty(x.Code));
        await ShouldMatchCSharpAsync(x => string.IsNullOrWhiteSpace(x.Code));
    }

    // ===== 識別子の引用 =====

    /// <summary>
    /// 予約語の列名（<c>group</c>）・閉じ角括弧を含む列名（<c>x]y</c>）の値を Query() で読み戻せることを検証する
    /// </summary>
    /// <remarks>
    /// SQL Server の取得は列名を角括弧で囲む（Include の無い取得はプレーン SELECT の列リスト、Include のある取得は
    /// FOR JSON の列ごとの別名）。囲まないと予約語で構文エラーになり、<c>]</c> を二重にしないと文が壊れる。
    /// FOR JSON の別名の側は <see cref="CrudParityAdoSqlServerPlainQueryRuntimeTests"/> の値の比較が同じ列名で確かめる。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] 予約語・閉じ角括弧の列名の値を Query で読み戻せる")]
    public async Task ReservedAndBracketColumnNames_RoundTripThroughQuery()
    {
        await SetUpAsync();

        var probe = await Repository<IProbeRepository>()
            .Query()
            .Where(x => x.ProbeId == 1)
            .FirstOrDefaultAsync(Ct);

        probe.Should().NotBeNull();
        probe!.Group.Should().Be("g1");
        probe.XY.Should().Be("a]b");

        await ShouldMatchCSharpAsync(x => x.Group == "g1");
        await ShouldMatchCSharpAsync(x => x.XY == "a]b");
    }

    /// <summary>
    /// 予約語の表名（<c>order</c>）を親に持つ Include が、子方向・親参照の両方で関連を組み立てることを検証する
    /// </summary>
    /// <remarks>
    /// 親参照のナビゲーション名 <c>Order</c> は SQL Server の FOR JSON で別名になる。角括弧で囲まないと構文エラーになる。
    /// </remarks>
    [Fact(
        DisplayName = "[翻訳パリティ] 予約語の表名・ナビゲーション名を経由する Include が関連を組み立てる"
    )]
    public async Task IncludeThroughReservedWordNames_AssemblesRelations()
    {
        await SetUpAsync();

        await Repository<IOrderRepository>()
            .InsertAsync(new OrderEntity { OrderId = 1, Group = "first" }, Ct);
        await Repository<IOrderRepository>()
            .InsertAsync(new OrderEntity { OrderId = 2, Group = "second" }, Ct);
        await Repository<IOrderLineRepository>()
            .InsertAsync(new OrderLineEntity { LineId = 10, OrderId = 1 }, Ct);
        await Repository<IOrderLineRepository>()
            .InsertAsync(new OrderLineEntity { LineId = 11, OrderId = 1 }, Ct);
        await Repository<IOrderLineRepository>()
            .InsertAsync(new OrderLineEntity { LineId = 20, OrderId = 2 }, Ct);

        var lines = await Repository<IOrderLineRepository>()
            .Query()
            .Include(x => x.Order)
            .ToListAsync(Ct);

        lines
            .Select(l => (l.LineId, l.Order.Group))
            .Should()
            .BeEquivalentTo([(10, "first"), (11, "first"), (20, "second")]);

        var orders = await Repository<IOrderRepository>()
            .Query()
            .Include(x => x.OrderLines)
            .ToListAsync(Ct);

        orders
            .Select(o => (o.OrderId, Lines: o.OrderLines.Select(l => l.LineId).Order().ToList()))
            .Should()
            .BeEquivalentTo([(1, new List<int> { 10, 11 }), (2, new List<int> { 20 })]);
    }

    /// <summary>
    /// ナビゲーションプロパティを使う条件・並び替えを、どの実装先も NotSupportedException で断ることを検証する
    /// </summary>
    /// <remarks>
    /// ナビゲーションは列ではない。SQL の実装先は翻訳できずに断る。インメモリは行だけを持ち、保存行のナビゲーションは
    /// 常に空なので、評価すると <c>x.OrderLines.Any()</c> は 0 件・<c>x.Order == null</c> は全件を黙って返す。
    /// 3 つの実装先で同じく断ることを固定する（外部キーの列で絞る、が共通の書き換え）。
    /// </remarks>
    [Fact(
        DisplayName = "[翻訳パリティ] ナビゲーションを使う条件・並び替えは NotSupportedException で断る"
    )]
    public async Task NavigationInConditionOrOrdering_IsRejected()
    {
        await SetUpAsync();

        await Repository<IOrderRepository>()
            .InsertAsync(new OrderEntity { OrderId = 1, Group = "first" }, Ct);
        await Repository<IOrderLineRepository>()
            .InsertAsync(new OrderLineEntity { LineId = 10, OrderId = 1 }, Ct);

        var anyChild = () =>
            Repository<IOrderRepository>().Query().Where(o => o.OrderLines.Any()).ToListAsync(Ct);
        var nullParent = () =>
            Repository<IOrderLineRepository>().Query().Where(l => l.Order == null).ToListAsync(Ct);
        var countByParent = () =>
            Repository<IOrderLineRepository>().Query().Where(l => l.Order == null).CountAsync(Ct);
        var orderByParent = () =>
            Repository<IOrderLineRepository>().Query().OrderBy(l => l.Order.Group).ToListAsync(Ct);

        await anyChild.Should().ThrowAsync<NotSupportedException>();
        await nullParent.Should().ThrowAsync<NotSupportedException>();
        await countByParent.Should().ThrowAsync<NotSupportedException>();
        await orderByParent.Should().ThrowAsync<NotSupportedException>();
    }

    // ===== CLR の型が違うキーの Include =====

    /// <summary><see cref="SeedCrossTypeFamilyAsync"/> が入れる small_child の行の数</summary>
    private const int CrossTypeChildCount = 5;

    /// <summary>
    /// 主キーが long（bigint）・外部キーが int の親子を投入する（SQL Server はこの外部キー制約を作らないが、値の組は同じ）
    /// </summary>
    private async Task SeedCrossTypeFamilyAsync()
    {
        var parents = Repository<IBigParentRepository>();
        foreach (var parent in CrossTypeParents())
        {
            await parents.InsertAsync(parent, Ct);
        }

        var children = Repository<ISmallChildRepository>();
        foreach (var child in CrossTypeChildren())
        {
            await children.InsertAsync(child, Ct);
        }
    }

    /// <summary>
    /// big_parent のシード（呼ぶたびに新しいインスタンスを返す。-1 の行は small_child の負の外部キーの親＝<see cref="WideBigParents"/> の
    /// -1 の行と同じ値）
    /// </summary>
    internal static IReadOnlyList<BigParentEntity> CrossTypeParents() =>
        [
            new() { Id = 1, Label = "a" },
            new() { Id = 2, Label = "b" },
            new() { Id = 3, Label = "c" },
            new() { Id = -1, Label = "minus-one" },
        ];

    /// <summary>
    /// 述語の表の big_parent の行（<see cref="BigParentPredicate"/>）のシード：<c>long</c> の上限と下限、整数部が 17 桁と 16 桁の値、
    /// 0・1・-1（呼ぶたびに新しいインスタンスを返す。親子のシード <see cref="CrossTypeParents"/> とは別）
    /// </summary>
    internal static IReadOnlyList<BigParentEntity> WideBigParents() =>
        [
            new() { Id = 1, Label = "one" },
            new() { Id = 0, Label = "zero" },
            new() { Id = -1, Label = "minus-one" },
            new() { Id = long.MaxValue, Label = "max" },
            new() { Id = long.MinValue, Label = "min" },
            new() { Id = 10_000_000_000_000_000, Label = "17-digits" },
            new() { Id = 9_999_999_999_999_999, Label = "16-digits" },
        ];

    /// <summary>
    /// 述語の表の整数部の大きい probes の行（<see cref="WideProbePredicate"/>）で、probes のシードに足す行：<c>probe_id</c> が int の
    /// 上限と下限（<c>decimal(10,2)</c> の amount の整数部 8 桁に入らない）と、<c>probe_id</c> と amount が同じ値の行
    /// （呼ぶたびに新しいインスタンスを返す）
    /// </summary>
    internal static IReadOnlyList<ProbeEntity> WideProbes() =>
        [
            Probe(int.MaxValue, null, null, null, null, true, amount: 1.5m),
            Probe(int.MinValue, null, null, null, null, false, amount: -1.5m),
            Probe(12, null, null, null, null, true, amount: 12m),
        ];

    /// <summary>
    /// small_child のシード（外部キー 1・1・2・NULL・-1。呼ぶたびに新しいインスタンスを返す。-1 の行は、列の側の符号だけの変換が負の値を
    /// 折り返す行＝値の束縛の生成の表の符号だけの変換の水準）
    /// </summary>
    internal static IReadOnlyList<SmallChildEntity> CrossTypeChildren() =>
        [
            new() { Id = 10, BigParentId = 1 },
            new() { Id = 11, BigParentId = 1 },
            new() { Id = 20, BigParentId = 2 },
            new() { Id = 30, BigParentId = null },
            new() { Id = 40, BigParentId = -1 },
        ];

    /// <summary>
    /// 主キーと外部キーの CLR の型が違う（long と int）親子でも、Include が子方向・親参照の両方で関連を組み立てることを検証する
    /// </summary>
    /// <remarks>
    /// 箱詰めした値どうしの比較では <c>(object)1L</c> と <c>(object)1</c> が等しくならないため、
    /// 突き合わせを CLR の値で行う実装先（SQLite・インメモリ）ではナビゲーションが黙って空になっていた。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] 主キーと外部キーの型が違っても Include が関連を組み立てる")]
    public async Task IncludeAcrossKeyTypes_AssemblesRelations()
    {
        await SetUpAsync();
        await SeedCrossTypeFamilyAsync();

        var parents = await Repository<IBigParentRepository>()
            .Query()
            .Include(x => x.SmallChilds)
            .ToListAsync(Ct);

        parents
            .Select(p => (p.Id, Children: p.SmallChilds.Select(c => c.Id).Order().ToList()))
            .Should()
            .BeEquivalentTo([
                (1L, new List<int> { 10, 11 }),
                (2L, new List<int> { 20 }),
                (3L, new List<int>()),
                (-1L, new List<int> { 40 }),
            ]);

        var children = await Repository<ISmallChildRepository>()
            .Query()
            .Include(x => x.BigParent)
            .ToListAsync(Ct);

        children
            .Select(c => (c.Id, c.BigParent?.Label))
            .Should()
            .BeEquivalentTo([
                (10, "a"),
                (11, "a"),
                (20, "b"),
                (30, (string?)null),
                (40, "minus-one"),
            ]);
    }

    /// <summary>
    /// 主キーと外部キーの型が違う親子で、カスケードつきの一括削除が子まで消すことを検証する
    /// </summary>
    /// <remarks>SQL の実装先は SQL の副問い合わせで子を消す。インメモリは CLR の値で子を探すため、型が違うと子が残っていた。</remarks>
    [Fact(
        DisplayName = "[翻訳パリティ] 主キーと外部キーの型が違ってもカスケードの一括削除が子を消す"
    )]
    public async Task CascadeDeleteAcrossKeyTypes_RemovesChildren()
    {
        await SetUpAsync();
        await SeedCrossTypeFamilyAsync();

        var deleted = await Repository<IBigParentRepository>()
            .Query()
            .Where(x => x.Id == 1)
            .ExecuteDeleteAsync(cascadeDelete: true, Ct);

        deleted.Should().Be(3);

        var remaining = await Repository<ISmallChildRepository>().Query().ToListAsync(Ct);
        remaining.Select(c => c.Id).Should().BeEquivalentTo([20, 30, 40]);
    }

    // ===== 更新できる列が無い表の UPDATE =====

    /// <summary>
    /// キー列だけの表で、直接の UpdateAsync とグラフ保存の更新が構文エラーにならず、行の有無を正しく返すことを検証する
    /// </summary>
    /// <remarks>
    /// 代入する列が 1 本も無いと UPDATE の SET が空になり、どちらの方言でも構文エラーになっていた。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] キー列だけの表の更新が行の有無を返す")]
    public async Task UpdateOfKeyOnlyTable_ReportsWhetherTheRowExists()
    {
        await SetUpAsync();

        var tags = Repository<ITagRepository>();
        await tags.InsertAsync(new TagEntity { Name = "a" }, Ct);

        (await tags.UpdateAsync(new TagEntity { Name = "a" }, cancellationToken: Ct))
            .Should()
            .BeTrue();
        (await tags.UpdateAsync(new TagEntity { Name = "missing" }, cancellationToken: Ct))
            .Should()
            .BeFalse();

        var updated = new TagEntity { Name = "a" };
        updated.MarkUpdated();
        (await tags.SaveAsync(updated, cancellationToken: Ct)).Count.Should().Be(1);

        var gone = new TagEntity { Name = "missing" };
        gone.MarkUpdated();
        (
            await tags.SaveAsync(
                gone,
                new SaveOptions { InsertWhenUpdateMissing = true },
                cancellationToken: Ct
            )
        )
            .Count.Should()
            .Be(1);

        (await tags.Query().ToListAsync(Ct))
            .Select(t => t.Name)
            .Should()
            .BeEquivalentTo(["a", "missing"]);
    }

    /// <summary>
    /// キー列と rowversion だけの表（SQL Server では更新できる列が無い）で、読み直した実体の更新が通ることを検証する
    /// </summary>
    [Fact(DisplayName = "[翻訳パリティ] キー列と rowversion だけの表の更新が通る")]
    public async Task UpdateOfVersionOnlyTable_Succeeds()
    {
        await SetUpAsync();

        var tags = Repository<IVersionedTagRepository>();
        await tags.InsertAsync(new VersionedTagEntity { Name = "v" }, Ct);

        var current = await tags.GetByIdAsync("v", Ct);
        current.Should().NotBeNull();

        (await tags.UpdateAsync(current!, cancellationToken: Ct)).Should().BeTrue();
        (await tags.UpdateAsync(new VersionedTagEntity { Name = "missing" }, cancellationToken: Ct))
            .Should()
            .BeFalse();

        var reread = await tags.GetByIdAsync("v", Ct);
        reread!.MarkUpdated();
        (await tags.SaveAsync(reread, cancellationToken: Ct)).Count.Should().Be(1);
    }

    // ===== 日時の部品 =====

    /// <summary>
    /// <c>Nullable&lt;T&gt;.Value</c> を経由した列の参照（日付の部品・比較）が翻訳され、C# と同じ行を返すことを検証する
    /// </summary>
    [Fact(DisplayName = "[翻訳パリティ] Nullable の Value を経由した列の参照が C# と同じ行を返す")]
    public async Task NullableValueAccess_MatchesCSharp()
    {
        await SetUpAsync();

        var at = new DateTime(2024, 1, 16, 0, 0, 0);

        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value.Year == 2024);
        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value.Day == 15);
        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value == at);
        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value > at);
    }

    /// <summary>
    /// 日時の列の <c>.Date</c> が、等号・範囲の比較で C# と同じ行を返すことを検証する
    /// </summary>
    /// <remarks>
    /// SQLite の <c>date(col)</c> は 'YYYY-MM-DD' を返すが、DateTime のパラメータは 'YYYY-MM-DD HH:MM:SS' で束縛されるため、
    /// 文字列としての比較が食い違う（等号は一致せず、<c>&gt;=</c> は境界の日を落とす）。
    /// </remarks>
    [Fact(DisplayName = "[翻訳パリティ] 日時の列の Date が C# と同じ行を返す")]
    public async Task DatePartDate_MatchesCSharp()
    {
        await SetUpAsync();

        var day = new DateTime(2024, 1, 15);

        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value.Date == day);
        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value.Date >= day);
        await ShouldMatchCSharpAsync(x => x.At != null && x.At.Value.Date < day);
    }

    /// <summary>
    /// オフセットつき日時の列の日付部品が、UTC へ換算されずに格納した時差のまま評価されることを検証する（C# と同じ）
    /// </summary>
    [Fact(DisplayName = "[翻訳パリティ] オフセットつき日時の日付部品が C# と同じ行を返す")]
    public async Task DateTimeOffsetParts_MatchCSharp()
    {
        await SetUpAsync();

        var newYear = new DateTime(2024, 1, 1);

        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Year == 2024);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Month == 12);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Day == 1);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Hour == 5);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Minute == 30);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.DayOfYear == 1);
        await ShouldMatchCSharpAsync(x => x.AtOffset != null && x.AtOffset.Value.Date == newYear);
    }
}
