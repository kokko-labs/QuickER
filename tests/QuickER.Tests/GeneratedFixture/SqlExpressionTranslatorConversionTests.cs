using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;
using Xunit;
using Evaluator = QuickER.Tests.GeneratedTranslatorParityFixture.QueryValueEvaluator;
using PackageSqliteParam = QuickER.Runtime.Sqlite.SqlQueryParameter;
using PackageSqliteTranslator = QuickER.Runtime.Sqlite.SqlExpressionTranslator;
using PackageSqlServerParam = QuickER.Runtime.SqlServer.SqlQueryParameter;
using PackageSqlServerTranslator = QuickER.Runtime.SqlServer.SqlExpressionTranslator;
using SqliteMetadata = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.EntitySaveMetadata;
using SqliteParam = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.SqlQueryParameter;
using SqliteTranslator = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.Sqlite.SqlExpressionTranslator;
using SqlServerMetadata = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.EntitySaveMetadata;
using SqlServerParam = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.SqlQueryParameter;
using SqlServerTranslator = QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer.SqlExpressionTranslator;
using VoFixture = QuickER.Tests.GeneratedTranslatorParityVoFixture;
using VoSqliteMetadata = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.EntitySaveMetadata;
using VoSqliteParam = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.SqlQueryParameter;
using VoSqliteTranslator = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.Sqlite.SqlExpressionTranslator;
using VoSqlServerMetadata = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.SqlServer.EntitySaveMetadata;
using VoSqlServerParam = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.SqlServer.SqlQueryParameter;
using VoSqlServerTranslator = QuickER.Tests.GeneratedTranslatorParityVoFixture.Repositories.SqlServer.SqlExpressionTranslator;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 翻訳器の変換の表（単体の表の台帳の <c>table:TranslatorConversions</c>）：生成ランタイムの <c>SqlExpressionTranslator</c> が、比べる 2 つの側に
/// 書いた変換を C# と同じに扱うこと（値の側は変換を当てて束縛し、列の側の値を変えうる数の変換は名指しで断る）と、日付部品の IN と、
/// 列名の無い値の束縛（<c>EntitySaveMetadata.AddQueryParameter</c>）を、両方言の形で固定する
/// </summary>
/// <remarks>
/// <para>
/// 行集合としての答えは値の束縛の生成の表（<c>GeneratedRuntime/TranslatorParityBindings</c>）が実装先ごとに C# と突き合わせる。この表は、
/// その表が実 SQL Server でしか見られない SQL Server の翻訳器と束縛を、コンテナなしで形（SQL・束縛した値と型・断る例外・式木のコンパイルの
/// 回数・SqlParameter の型）で名指しし、生成の表の水準に無い変換の種類（小数どうし・符号だけの変換・列挙・char・Nullable を外す変換・
/// 丸めうる暗黙の変換）を持つ。行の説明は、その行が守る製品の腕。
/// </para>
/// <para>
/// 翻訳器と束縛はチェックイン済みの <c>TranslatorParityFixture</c>（sqlserver と sqlite のマルチターゲット）の 2 つの方言の実装を使う。
/// 札の対象の表（<c>RowBaselineTables</c>）に載り、減るだけの写しに無い新しい行は札を持つ。
/// </para>
/// </remarks>
public sealed class SqlExpressionTranslatorConversionTests
{
    /// <summary>列判定用のプローブ。プロパティ名がそのまま列名として使われる（[Column] 属性なし）</summary>
    internal sealed class Shapes
    {
        public int Id { get; set; }
        public int? Opt { get; set; }
        public long Big { get; set; }
        public decimal Price { get; set; }
        public double Ratio { get; set; }
        public float Single { get; set; }
        public DateTime? At { get; set; }
        public Kind Level { get; set; }
        public short Small { get; set; }
        public sbyte Tiny { get; set; }
        public uint Count { get; set; }

        /// <summary>
        /// ulong の列（生成のエンティティは ulong の列を持たず、手書きのプロパティだけがこの形を持てる。SQLite は同じビットの long で保存する）
        /// </summary>
        public ulong Huge { get; set; }

        /// <summary>NULL 許容の ulong の列（並び替えの行。NULL の行も並べる）</summary>
        public ulong? OptHuge { get; set; }

        /// <summary>DateOnly の列（既定の順序の比較器の値の順の型の一覧の行）</summary>
        public DateOnly Day { get; set; }

        /// <summary>TimeOnly の列（既定の順序の比較器の値の順の型の一覧の行）</summary>
        public TimeOnly Clock { get; set; }

        /// <summary>Guid の列（既定の順序の比較器の値の順の型の一覧の行）</summary>
        public Guid Token { get; set; }

        /// <summary>
        /// 封印されていない参照型の列（生成のエンティティの列は値型か封印された型だけで、手書きの <c>[Column]</c> のプロパティだけがこの形を持てる）
        /// </summary>
        public object? Loose { get; set; }

        /// <summary>基底がランタイムパッケージ（<c>QuickER.Runtime</c>）の <c>ValueObjectBaseCore</c> の値オブジェクトの列</summary>
        public PackageCode? Code { get; set; }

        /// <summary>基底がランタイムパッケージの値オブジェクトで、<c>Equals(object)</c> を利用者が上書きした型の列</summary>
        public PackageOverridingCode? OverridingCode { get; set; }
    }

    /// <summary>
    /// パッケージ参照の形の値オブジェクト（基底はランタイムパッケージの <c>QuickER.Runtime.ValueObjectBaseCore</c>）
    /// </summary>
    internal sealed class PackageCode
        : QuickER.Runtime.ValueObjectBaseCore<PackageCode, string>,
            QuickER.Runtime.IValueObject<PackageCode, string>
    {
        private PackageCode(string value)
            : base(value) { }

        static PackageCode QuickER.Runtime.IValueObject<PackageCode, string>.New(string value) =>
            new(value);
    }

    /// <summary>
    /// パッケージ参照の形の値オブジェクトで、<c>Equals(object)</c> を利用者が上書きした型（基底を呼ぶだけでも利用者のコードとして断る）
    /// </summary>
    internal sealed class PackageOverridingCode
        : QuickER.Runtime.ValueObjectBaseCore<PackageOverridingCode, string>,
            QuickER.Runtime.IValueObject<PackageOverridingCode, string>
    {
        private PackageOverridingCode(string value)
            : base(value) { }

        static PackageOverridingCode QuickER.Runtime.IValueObject<
            PackageOverridingCode,
            string
        >.New(string value) => new(value);

        public override bool Equals(object? obj) => base.Equals(obj);

        public override int GetHashCode() => base.GetHashCode();
    }

    /// <summary>
    /// 値オブジェクトの族の列判定用のプローブ（値オブジェクトありの <c>TranslatorParityVoFixture</c> の翻訳器で翻訳する。プロパティ名がそのまま列名）
    /// </summary>
    internal sealed class ValueObjectShapes
    {
        /// <summary>中の型が ulong の値オブジェクトの列（生成の値オブジェクトは ulong を持たず、手書きの値オブジェクトだけがこの形を持てる）</summary>
        public HugeCode HugeCode { get; set; } = null!;

        /// <summary>中の型が int の値オブジェクトの列（対照）</summary>
        public SmallCode SmallCode { get; set; } = null!;
    }

    /// <summary>中の型が ulong の手書きの値オブジェクト（基底は生成の <c>ValueObjectOrderedBase</c>）</summary>
    internal sealed class HugeCode
        : VoFixture.ValueObjectOrderedBase<HugeCode, ulong>,
            VoFixture.IValueObject<HugeCode, ulong>
    {
        private HugeCode(ulong value)
            : base(value) { }

        static HugeCode VoFixture.IValueObject<HugeCode, ulong>.New(ulong value) => new(value);
    }

    /// <summary>中の型が int の手書きの値オブジェクト（対照）</summary>
    internal sealed class SmallCode
        : VoFixture.ValueObjectOrderedBase<SmallCode, int>,
            VoFixture.IValueObject<SmallCode, int>
    {
        private SmallCode(int value)
            : base(value) { }

        static SmallCode VoFixture.IValueObject<SmallCode, int>.New(int value) => new(value);
    }

    /// <summary>列挙から数への変換の行の列挙</summary>
    internal enum Kind
    {
        A = 1,
        B = 2,
    }

    /// <summary>列名の無い値と列名のある値の束縛の期待（SQL Server と SQLite の束縛の型）</summary>
    /// <param name="ColumnName">比べる列の名前（列名の無い値は null）</param>
    /// <param name="Value">束縛する値</param>
    /// <param name="SqlServerType">SQL Server の SqlParameter の型</param>
    /// <param name="SqliteType">SQLite の SqliteParameter の型</param>
    /// <param name="SqlServerValue">SQL Server の SqlParameter の値（型も比べる。null なら <paramref name="Value"/> のまま）</param>
    /// <param name="SqliteRefusal">SQLite の束縛が断る行の、例外の文が名指す断片（束縛する行は null）</param>
    /// <param name="SqliteValue">SQLite の SqliteParameter の値（型も比べる。null なら <paramref name="Value"/> のまま）</param>
    internal sealed record BindingCase(
        string? ColumnName,
        object Value,
        SqlDbType SqlServerType,
        SqliteType SqliteType,
        object? SqlServerValue = null,
        string? SqliteRefusal = null,
        object? SqliteValue = null
    );

    /// <summary>並び替えのキーの期待（両方言の ORDER BY の要素と、SQLite が実際に並べる順）</summary>
    /// <param name="Key">キーを選ぶラムダ</param>
    /// <param name="Column">キーが読む列の名前（実 SQLite の表の列）</param>
    /// <param name="SqlServer">SQL Server の ORDER BY の要素（向きを除く）</param>
    /// <param name="Sqlite">SQLite の ORDER BY の要素（向きを除く）</param>
    /// <param name="Values">実 SQLite の表へ入れる列の値（C# の既定の順で並べた答えと、SQLite が並べた順を昇順・降順で比べる。null の値は NULL の行）</param>
    internal sealed record OrderingCase(
        LambdaExpression Key,
        string Column,
        string SqlServer,
        string Sqlite,
        object?[] Values
    );

    /// <summary>1 行の入力（翻訳の行は述語と SQL か断る例外・束縛した値・コンパイルの回数、束縛の行は束縛の期待）</summary>
    /// <param name="Predicate">述語（束縛の行は null）</param>
    /// <param name="SqlServer">SQL Server の条件（断る行と束縛の行は null）</param>
    /// <param name="Sqlite">SQLite の条件（断る行と束縛の行は null）</param>
    /// <param name="Refusal">断る例外の型（翻訳する行は null）</param>
    /// <param name="RefusalNames">断る例外の文が名指す断片</param>
    /// <param name="Bound">束縛した値（型も比べる。値を持たない行は空）</param>
    /// <param name="Compiles">翻訳が式木をコンパイルした回数（コンパイルの回数を見ない行は null）</param>
    /// <param name="Binding">束縛の期待（翻訳の行は null）</param>
    /// <param name="SqliteBound">SQLite だけ束縛する値が違う行の、SQLite の束縛した値（null なら <paramref name="Bound"/>）</param>
    /// <param name="Package">ランタイムパッケージの翻訳器（<c>QuickER.Runtime.SqlServer</c> と <c>QuickER.Runtime.Sqlite</c>）で翻訳する行か</param>
    /// <param name="SqliteRefusal">SQLite だけが断る行の、SQLite の断る例外の型（文の断片は <paramref name="RefusalNames"/>。SQL Server は <paramref name="SqlServer"/> と <paramref name="Bound"/> で翻訳する。両方言が翻訳するか両方言が断る行は null）</param>
    /// <param name="ValueObjects">値オブジェクトありの <c>TranslatorParityVoFixture</c> の翻訳器で翻訳する行か（述語とキーの引数は <see cref="ValueObjectShapes"/>）</param>
    /// <param name="Ordering">並び替えのキーの期待（並び替えの行だけ。述語は null）</param>
    internal sealed record ConversionCase(
        LambdaExpression? Predicate,
        string? SqlServer,
        string? Sqlite,
        Type? Refusal,
        string[] RefusalNames,
        object[] Bound,
        int? Compiles,
        BindingCase? Binding,
        object[]? SqliteBound = null,
        bool Package = false,
        Type? SqliteRefusal = null,
        bool ValueObjects = false,
        OrderingCase? Ordering = null
    );

    private static ScenarioRow<ConversionCase> Translated(
        string id,
        string arm,
        Expression<Func<Shapes, bool>> predicate,
        string sqlServer,
        string sqlite,
        object[] bound,
        int? compiles = null,
        object[]? sqliteBound = null
    ) =>
        new(
            id,
            null,
            arm,
            new(predicate, sqlServer, sqlite, null, [], bound, compiles, null, sqliteBound)
        );

    private static ScenarioRow<ConversionCase> Refused(
        string id,
        string arm,
        Expression<Func<Shapes, bool>> predicate,
        Type refusal,
        params string[] names
    ) => new(id, null, arm, new(predicate, null, null, refusal, names, [], null, null));

    /// <summary>SQL Server は翻訳し、SQLite だけが断る行</summary>
    private static ScenarioRow<ConversionCase> RefusedOnSqlite(
        string id,
        string arm,
        Expression<Func<Shapes, bool>> predicate,
        string sqlServer,
        object[] bound,
        Type sqliteRefusal,
        params string[] names
    ) =>
        new(
            id,
            null,
            arm,
            new(
                predicate,
                sqlServer,
                null,
                null,
                names,
                bound,
                null,
                null,
                SqliteRefusal: sqliteRefusal
            )
        );

    private static ScenarioRow<ConversionCase> Bound(
        string id,
        string arm,
        string? columnName,
        object value,
        SqlDbType sqlServerType,
        SqliteType sqliteType,
        object? sqlServerValue = null,
        string? sqliteRefusal = null,
        object? sqliteValue = null,
        bool valueObjects = false
    ) =>
        new(
            id,
            null,
            arm,
            new(
                null,
                null,
                null,
                null,
                [],
                [],
                null,
                new(
                    columnName,
                    value,
                    sqlServerType,
                    sqliteType,
                    sqlServerValue,
                    sqliteRefusal,
                    sqliteValue
                )
            )
            {
                ValueObjects = valueObjects,
            }
        );

    /// <summary>値オブジェクトありの翻訳器で両方言が翻訳する行</summary>
    private static ScenarioRow<ConversionCase> ValueObjectTranslated(
        string id,
        string arm,
        Expression<Func<ValueObjectShapes, bool>> predicate,
        string sqlServer,
        string sqlite,
        object[] bound,
        object[]? sqliteBound = null
    ) =>
        new(
            id,
            null,
            arm,
            new(predicate, sqlServer, sqlite, null, [], bound, null, null, sqliteBound)
            {
                ValueObjects = true,
            }
        );

    /// <summary>値オブジェクトありの翻訳器で、SQL Server は翻訳し SQLite だけが断る行</summary>
    private static ScenarioRow<ConversionCase> ValueObjectRefusedOnSqlite(
        string id,
        string arm,
        Expression<Func<ValueObjectShapes, bool>> predicate,
        string sqlServer,
        object[] bound,
        Type sqliteRefusal,
        params string[] names
    ) =>
        new(
            id,
            null,
            arm,
            new(predicate, sqlServer, null, null, names, bound, null, null)
            {
                SqliteRefusal = sqliteRefusal,
                ValueObjects = true,
            }
        );

    /// <summary>並び替えのキーの行（<paramref name="valueObjects"/> が真なら値オブジェクトありの翻訳器で作る）</summary>
    private static ScenarioRow<ConversionCase> Ordered(
        string id,
        string arm,
        LambdaExpression key,
        string column,
        string sqlServer,
        string sqlite,
        object?[] values,
        bool valueObjects = false
    ) =>
        new(
            id,
            null,
            arm,
            new(null, null, null, null, [], [], null, null)
            {
                ValueObjects = valueObjects,
                Ordering = new(key, column, sqlServer, sqlite, values),
            }
        );

    /// <summary>API レビューの修正 F-a2 で足した行の札（台帳の値の束縛の項目 <paramref name="item"/>）</summary>
    private static ScenarioRow<ConversionCase> A2(string item, ScenarioRow<ConversionCase> row) =>
        row with
        {
            Tag = RowTag.Ledger(item),
        };

    /// <summary>SQLite が ulong の列を符号なしの順に並べる ORDER BY の要素（最上位ビットを桁あふれなしに反転する）</summary>
    private static string UnsignedOrder(string column) =>
        $"(CASE WHEN {column} < 0 THEN {column} + 9223372036854775807 + 1 ELSE {column} - 9223372036854775807 - 1 END)";

    /// <summary>区切り a の XT4 の符号だけの変換で足した行の札</summary>
    private static ScenarioRow<ConversionCase> Xt4(ScenarioRow<ConversionCase> row) =>
        row with
        {
            Tag = RowTag.Ledger("xt4"),
        };

    /// <summary>3 回目の効果測定の XT2（Equals(object) の型の違う値を常に偽へ畳む）で足した行の札（台帳の答えだけの項目 xt2）</summary>
    private static ScenarioRow<ConversionCase> Xt2(ScenarioRow<ConversionCase> row) =>
        row with
        {
            Tag = RowTag.Ledger("xt2"),
        };

    /// <summary>既定の順序の比較器（<c>Comparer&lt;T&gt;.Default</c>）の受け手の行の札（4 回目の効果測定の 4XT3 の台帳の項目 4xt3）</summary>
    private static ScenarioRow<ConversionCase> Xt3(ScenarioRow<ConversionCase> row) =>
        row with
        {
            Tag = RowTag.Ledger("4xt3"),
        };

    /// <summary>
    /// パッケージ参照の形の行（ランタイムパッケージの翻訳器で翻訳する）の札（メンバーを書いた者の手がかりの台帳の項目 4xt2）
    /// </summary>
    private static ScenarioRow<ConversionCase> Package(ScenarioRow<ConversionCase> row) =>
        row with
        {
            Tag = RowTag.Ledger("4xt2"),
            Input = row.Input with { Package = true },
        };

    /// <summary>符号だけの変換の折り返しの SQL（SQL Server と SQLite で同じ形）</summary>
    private static string Wrap(string column, long modulus) =>
        $"(CASE WHEN {column} < 0 THEN CAST({column} AS bigint) + {modulus} ELSE {column} END)";

    /// <summary>行の表</summary>
    internal static ScenarioTable<ConversionCase> Table { get; } =
        new(EngineIds.GeneratedRuntime, Rows());

    /// <summary>札の対象の表の Id と札（減るだけの写しと照合する＝<c>RowBaselineTables</c>）</summary>
    internal static IReadOnlyList<BaselineEntry> BaselineEntries =>
        [.. Table.Select(row => new BaselineEntry(row.Id, row.Tag))];

    /// <summary>行の Id</summary>
    public static TheoryData<string> Ids() => Table.Ids();

    /// <summary>
    /// 値のプールの観測：翻訳の行の述語の比べる値（行に依らない側を評価する）と、束縛の行の値。列は CLR の型だけのプローブなので、列の相は
    /// 値を変える明示の変換の変換先だけを持つ（値は変えない）
    /// </summary>
    internal static IReadOnlyList<TestSupport.ValuePools.ValueObservation> ObserveValues() =>
        [
            .. Table.SelectMany(row =>
                row.Input.Predicate is { } predicate
                    ? TestSupport.ValuePools.ValueExpressionObserver.Observe(
                        predicate,
                        _ => null,
                        $"行 {row.Id}"
                    )
                : row.Input.Binding is { } binding
                    ?
                    [
                        new TestSupport.ValuePools.ValueObservation(
                            binding.Value,
                            null,
                            $"行 {row.Id}"
                        ),
                    ]
                : row.Input.Ordering is { } ordering
                    ?
                    [
                        .. ordering
                            .Values.OfType<object>()
                            .Select(value => new TestSupport.ValuePools.ValueObservation(
                                value,
                                null,
                                $"行 {row.Id}"
                            )),
                    ]
                : []
            ),
        ];

    private static IReadOnlyList<ScenarioRow<ConversionCase>> Rows()
    {
        var ratio = 10.75;
        var captured = 9;
        var bigInt = PowerOfTwoEdges.TwoPow24Plus1;
        var bigLong = PowerOfTwoEdges.TwoPow53Plus1;
        var letter = 'a';
        var kind = Kind.B;
        int? none = null;
        var shorts = new List<short> { 1, 2 };
        var days = new List<DateTime> { new(2024, 1, 15), new(2024, 1, 16) };
        var dayArray = days.ToArray();
        var legacyReadBack = new DateTime(2024, 1, 15, 23, 59, 59, 997);
        var uints = new List<uint> { 10u, 4294967295u };
        var dayComparerSet = new SortedSet<DateOnly>(Comparer<DateOnly>.Default)
        {
            new(2024, 1, 15),
        };
        var clockComparerSet = new SortedSet<TimeOnly>(Comparer<TimeOnly>.Default) { new(10, 30) };
        var tokenComparerSet = new SortedSet<Guid>(Comparer<Guid>.Default)
        {
            new("00000000-0000-0000-0000-000000000001"),
        };
        var kindComparerSet = new SortedSet<Kind>(Comparer<Kind>.Default) { Kind.B };
        var objectComparerSet = new SortedSet<object>(Comparer<object>.Default) { 10 };

        // long を超える ulong の値（SQLite の束縛の守りの行）
        var ulongMax = IntegerPool.UnsignedMaxOf(typeof(ulong)).Value;

        // ulong の最上位ビットの値（long の上限の 1 つ上。ulong の列の順序比較の行）
        var ulongSignBoundary = IntegerPool.SignBoundaryOf(typeof(ulong)).Value;

        // double の並び（ulong の列を C# が double へ変換する IN の行）
        var doubles = new List<double> { ratio, 1.0 };

        // 中の型が ulong の値オブジェクトの並び（値オブジェクトの列の IN の行）
        var hugeCodes = new List<HugeCode> { HugeCode.Create(ulongMax), HugeCode.Create(1ul) };

        return
        [
            // ---- 列の側：列の値を変えうる数の変換は、変換を名指しして断る ----
            Refused(
                "column-narrowing-integral",
                "列の側の確かめ ChangesColumnValue の整数どうしの腕：大きさを縮める整数の変換を断る",
                x => (short)x.Big == 1,
                typeof(NotSupportedException),
                "Int64",
                "Int16"
            ),
            Refused(
                "column-decimal-to-integral",
                "列の側の確かめ ChangesColumnValue の整数への腕：decimal から整数への変換を断る",
                x => (int)x.Price == 10,
                typeof(NotSupportedException),
                "Decimal",
                "Int32"
            ),
            Refused(
                "column-double-to-same-size-integral",
                "列の側の確かめ ChangesColumnValue の整数への腕の小数の項：大きさが同じでも double から long への変換を断る",
                x => (long)x.Ratio == 1L,
                typeof(NotSupportedException),
                "Double",
                "Int64"
            ),
            Refused(
                "column-double-to-float",
                "列の側の確かめ ChangesColumnValue の小数への腕：小数どうしの縮める変換を断る",
                x => (float)x.Ratio == 1.5f,
                typeof(NotSupportedException),
                "Double",
                "Single"
            ),
            Refused(
                "column-double-to-decimal",
                "列の側の確かめ ChangesColumnValue の小数への腕：double から decimal への変換を断る",
                x => (decimal)x.Ratio == 1.5m,
                typeof(NotSupportedException),
                "Double",
                "Decimal"
            ),
            Refused(
                "column-narrowing-in-item",
                "IN の要素の解決 TryGetIn（OperandSql）：要素の側の縮める変換も断る",
                x => shorts.Contains((short)x.Big),
                typeof(NotSupportedException),
                "Int64",
                "Int16"
            ),
            Refused(
                "column-narrowing-around-date-part",
                "日付部品の解決 TryGetDatePart の確かめの呼び出し：日付部品を包む縮める変換を断る",
                x => x.At != null && (short)x.At.Value.Year == 2024,
                typeof(NotSupportedException),
                "Int32",
                "Int16"
            ),
            Refused(
                "column-narrowing-nullable",
                "列の側の確かめ NumericCode の Nullable の見通し：Nullable の列の縮める変換を断る",
                x => (short?)x.Opt == 1,
                typeof(NotSupportedException),
                "Int32",
                "Int16"
            ),
            Refused(
                "column-narrowing-enum",
                "列の側の確かめ NumericCode の列挙の扱い：列挙の基の型から縮める変換を断る",
                x => (byte)x.Level == 2,
                typeof(NotSupportedException),
                "Kind",
                "Byte"
            ),
            // ---- 列の側：列の値を保つ変換は外して列のまま比べる ----
            Translated(
                "column-implicit-widening",
                "列の側の確かめ：C# の暗黙の数値の変換（int から long）は外して列のまま比べる。SQLite は int の範囲の外の値をどの行とも等しくない C# の答え（偽）へ畳む（IntegralDecimalComparison）",
                x => (long)x.Id == 3_000_000_000L,
                "[Id] = @p0",
                "1 = 0",
                [3_000_000_000L],
                sqliteBound: []
            ),
            Translated(
                "column-sign-only-cast",
                "列の側の折り返し SignWrapModulus の uint の腕：int から uint は C# の折り返し（負の値に 2^32 を足す）の CASE で書く",
                x => (uint)x.Id == 5u,
                $"{Wrap("[Id]", 4294967296)} = @p0",
                $"{Wrap("\"Id\"", 4294967296)} = @p0",
                [5u]
            ),
            Xt4(
                Translated(
                    "column-sign-cast-short-to-ushort",
                    "列の側の折り返し SignWrapModulus の ushort の腕：short から ushort は 2^16 を足す",
                    x => (ushort)x.Small == (ushort)65535,
                    $"{Wrap("[Small]", 65536)} = @p0",
                    $"{Wrap("\"Small\"", 65536)} = @p0",
                    [65535]
                )
            ),
            Xt4(
                Translated(
                    "column-sign-cast-sbyte-to-byte",
                    "列の側の折り返し SignWrapModulus の byte の腕：sbyte から byte は 2^8 を足す",
                    x => (byte)x.Tiny == (byte)255,
                    $"{Wrap("[Tiny]", 256)} = @p0",
                    $"{Wrap("\"Tiny\"", 256)} = @p0",
                    [255]
                )
            ),
            Xt4(
                Translated(
                    "column-sign-cast-to-larger-unsigned",
                    "列の側の折り返し：大きい符号なしの型への変換（short から uint）は、変換先の幅の 2^32 を足す",
                    x => (uint)x.Small == 4294967295u,
                    $"{Wrap("[Small]", 4294967296)} = @p0",
                    $"{Wrap("\"Small\"", 4294967296)} = @p0",
                    [4294967295u]
                )
            ),
            Xt4(
                Translated(
                    "column-sign-cast-nullable",
                    "列の側の折り返しは Nullable の列の変換（int? から uint?）にも掛かり、NULL の列は ELSE の枝で NULL のまま",
                    x => (uint?)x.Opt == 5u,
                    $"{Wrap("[Opt]", 4294967296)} = @p0",
                    $"{Wrap("\"Opt\"", 4294967296)} = @p0",
                    [5u]
                )
            ),
            Xt4(
                Translated(
                    "column-sign-cast-then-widening",
                    "列の側の変換は列に近い方から当てる：(long)(uint)x.Id は折り返した後の暗黙の変換を外す",
                    x => (long)(uint)x.Id == 4294967295L,
                    $"{Wrap("[Id]", 4294967296)} = @p0",
                    $"{Wrap("\"Id\"", 4294967296)} = @p0",
                    [4294967295L]
                )
            ),
            Xt4(
                Translated(
                    "column-sign-cast-in-item",
                    "IN の要素の解決 TryGetIn（OperandSql）：要素の側の符号だけの変換も折り返しで書き、要素の値は列名の無いパラメータ",
                    x => uints.Contains((uint)x.Id),
                    $"{Wrap("[Id]", 4294967296)} IN (@p0, @p1)",
                    $"{Wrap("\"Id\"", 4294967296)} IN (@p0, @p1)",
                    [10u, 4294967295u]
                )
            ),
            Xt4(
                Refused(
                    "column-int-to-ulong-refused",
                    "列の側の確かめ ChangesColumnValue の ulong の腕：int から ulong の折り返しの値は bigint に入らないので断る",
                    x => (ulong)x.Id == 5ul,
                    typeof(NotSupportedException),
                    "Int32",
                    "UInt64"
                )
            ),
            Xt4(
                Refused(
                    "column-long-to-ulong-refused",
                    "列の側の確かめ ChangesColumnValue の ulong の腕：long から ulong も断る",
                    x => (ulong)x.Big == 5ul,
                    typeof(NotSupportedException),
                    "Int64",
                    "UInt64"
                )
            ),
            Xt4(
                Refused(
                    "column-unsigned-to-same-size-signed-refused",
                    "列の側の確かめ ChangesColumnValue の符号なしの腕：uint から同じ大きさの int は上半分を負の値へ折り返すので断る",
                    x => (int)x.Count == -1,
                    typeof(NotSupportedException),
                    "UInt32",
                    "Int32"
                )
            ),
            Translated(
                "column-float-to-double",
                "列の側の確かめ ChangesColumnValue の小数への腕の例外：float から double は外す",
                x => (double)x.Single == 1.5,
                "[Single] = @p0",
                "\"Single\" = @p0",
                [1.5]
            ),
            Translated(
                "column-integral-to-decimal",
                "列の側の確かめ ChangesColumnValue の小数への腕：整数から decimal は外す（SQLite は列の型の範囲の中の整数の decimal を long で束縛する＝IntegralDecimalComparison）",
                x => (decimal)x.Big == 2m,
                "[Big] = @p0",
                "\"Big\" = @p0",
                [2m],
                sqliteBound: [2L]
            ),
            // ---- 値の側：値を変える変換は C# と同じに当てて束縛する ----
            Translated(
                "value-narrowing-cast",
                "値の側の評価 EvaluateValue（VisitComparison の右）：明示の変換を当てた値を束縛する",
                x => x.Id == (int)ratio,
                "[Id] = @p0",
                "\"Id\" = @p0",
                [10],
                compiles: 1
            ),
            Translated(
                "value-narrowing-cast-on-left",
                "値の側の評価 EvaluateValue（VisitComparison の左）：左にある値の明示の変換も当てる",
                x => (int)ratio == x.Id,
                "@p0 = [Id]",
                "@p0 = \"Id\"",
                [10],
                compiles: 1
            ),
            Translated(
                "value-lossy-int-to-float",
                "値の側の外す変換 KeepsBoundValue の失わずに広げる表：丸めうる int から float は外さずに当てる",
                x => x.Single == bigInt,
                "[Single] = @p0",
                "\"Single\" = @p0",
                [(float)PowerOfTwoEdges.TwoPow24],
                compiles: 1
            ),
            Translated(
                "value-lossy-long-to-double",
                "値の側の外す変換 KeepsBoundValue の失わずに広げる表：丸めうる long から double は外さずに当てる",
                x => x.Ratio == bigLong,
                "[Ratio] = @p0",
                "\"Ratio\" = @p0",
                [(double)bigLong],
                compiles: 1
            ),
            Translated(
                "value-char-to-int",
                "値の側の外す変換 KeepsBoundValue：char から数への変換は外さずに当てる",
                x => x.Id == letter,
                "[Id] = @p0",
                "\"Id\" = @p0",
                [97],
                compiles: 1
            ),
            Translated(
                "value-enum-to-long",
                "値の側の外す変換 KeepsBoundValue の列挙の腕：列挙から数への変換は外さずに当てる",
                x => x.Big == (long)kind,
                "[Big] = @p0",
                "\"Big\" = @p0",
                [2L],
                compiles: 1
            ),
            Refused(
                "value-nullable-unlift-of-null",
                "値の側の外す変換 KeepsBoundValue の Nullable を外す腕：外さずに評価し、null は C# と同じに例外",
                x => x.Id == (int)none!,
                typeof(InvalidOperationException)
            ),
            // ---- 値の側：束縛する値を変えない変換は外し、式木をコンパイルしない ----
            Translated(
                "value-nullable-lift",
                "値の側の外す変換 KeepsBoundValue の同じ型の腕：Nullable の持ち上げはコンパイルせずに読む",
                x => x.Opt == captured,
                "[Opt] = @p0",
                "\"Opt\" = @p0",
                [9],
                compiles: 0
            ),
            Translated(
                "value-lossless-widening",
                "値の側の外す変換 KeepsBoundValue の失わずに広げる表：int から long はコンパイルせずに読む",
                x => x.Big == captured,
                "[Big] = @p0",
                "\"Big\" = @p0",
                [9],
                compiles: 0
            ),
            Translated(
                "value-lossless-widening-to-decimal",
                "値の側の外す変換 KeepsBoundValue：decimal の演算子メソッドを持つ int から decimal もコンパイルせずに読む",
                x => x.Price == captured,
                "[Price] = @p0",
                "\"Price\" = @p0",
                [9],
                compiles: 0
            ),
            // ---- 日付部品の IN（要素の値は列名の無いパラメータ） ----
            Translated(
                "in-over-date-part",
                "IN の要素の解決 TryGetIn の instance の形（List.Contains）：日付部品の IN",
                x => days.Contains(x.At!.Value.Date),
                "CAST([At] AS date) IN (@p0, @p1)",
                "datetime(date(\"At\")) IN (@p0, @p1)",
                [new DateTime(2024, 1, 15), new DateTime(2024, 1, 16)]
            ),
            Translated(
                "not-in-over-date-part",
                "IN の要素の解決 TryGetIn の instance の形と BuildInClause の否定：日付部品の NOT IN の NULL の補償",
                x => !days.Contains(x.At!.Value.Date),
                "(CAST([At] AS date) NOT IN (@p0, @p1) OR CAST([At] AS date) IS NULL)",
                "(datetime(date(\"At\")) NOT IN (@p0, @p1) OR datetime(date(\"At\")) IS NULL)",
                [new DateTime(2024, 1, 15), new DateTime(2024, 1, 16)]
            ),
            Translated(
                "in-over-date-part-array",
                "IN の要素の解決 TryGetIn の static の形（配列の Contains）：日付部品の IN",
                x => dayArray.Contains(x.At!.Value.Date),
                "CAST([At] AS date) IN (@p0, @p1)",
                "datetime(date(\"At\")) IN (@p0, @p1)",
                [new DateTime(2024, 1, 15), new DateTime(2024, 1, 16)]
            ),
            // ---- 列名の無い値の束縛（AddQueryParameter） ----
            Bound(
                "bind-columnless-datetime-as-datetime2",
                "AddQueryParameter の列名の無い腕の DateTime の枝（SQL Server だけ）：datetime2 で束縛する。SQLite は AddWithValue のまま",
                null,
                legacyReadBack,
                SqlDbType.DateTime2,
                SqliteType.Text
            ),
            Bound(
                "bind-columnless-other-type-by-value",
                "AddQueryParameter の列名の無い腕のほかの型：DateTime でない値は AddWithValue のまま",
                null,
                2024,
                SqlDbType.Int,
                SqliteType.Integer
            ),
            Bound(
                "bind-column-datetime-keeps-column-type",
                "AddQueryParameter の列名のある腕：datetime の列が読み戻せる値は列の型（datetime）を借りる",
                "legacy_at",
                legacyReadBack,
                SqlDbType.DateTime,
                SqliteType.Text
            ),
            Xt4(
                Bound(
                    "bind-columnless-unsigned-as-bigint",
                    "AddQueryParameter の列名の無い腕の符号なしの枝（SQL Server だけ）：SqlClient が送れない uint を bigint で束縛する。SQLite は AddWithValue のまま",
                    null,
                    3_000_000_000u,
                    SqlDbType.BigInt,
                    SqliteType.Integer,
                    sqlServerValue: 3_000_000_000L
                )
            ),
            Xt4(
                Bound(
                    "bind-ulong-beyond-long-refused-sqlite",
                    "AddQueryParameter の SQLite の守り（列名の無い腕）：long を超える ulong は Microsoft.Data.Sqlite が負の long へ折り返して束縛するので、黙って折り返さず名指しで断る（翻訳器は整数の列と比べる整数を long で渡し、decimal の列と比べる値は decimal で束縛するので、手書きで呼んだときの守り）。SQL Server は decimal で束縛する",
                    null,
                    ulongMax,
                    SqlDbType.Decimal,
                    SqliteType.Integer,
                    sqlServerValue: (decimal)ulongMax,
                    sqliteRefusal: "beyond long's range"
                )
            ),
            A2(
                "m6api-a2-decimal-column-ulong-value",
                Bound(
                    "bind-ulong-beyond-long-decimal-column-sqlite",
                    "AddQueryParameter の SQLite の decimal の列の腕：C# が decimal へ広げて比べる long を超える ulong（x.Price == ulong.MaxValue）は、折り返さず同じ値の decimal で束縛する。SQL Server は列の型に入らないので値の型で束縛する",
                    "price",
                    ulongMax,
                    SqlDbType.Decimal,
                    SqliteType.Text,
                    sqlServerValue: (decimal)ulongMax,
                    sqliteValue: (decimal)ulongMax
                )
            ),
            A2(
                "m6api-a2-decimal-column-ulong-value",
                Bound(
                    "bind-ulong-beyond-long-decimal-value-object-column-sqlite",
                    "AddQueryParameter の SQLite の decimal の列の腕（値オブジェクト）：中の型が decimal の値オブジェクトの列（x.Price.Value == ulong.MaxValue）も同じ値の decimal で束縛する",
                    "price",
                    ulongMax,
                    SqlDbType.Decimal,
                    SqliteType.Text,
                    sqlServerValue: (decimal)ulongMax,
                    sqliteValue: (decimal)ulongMax,
                    valueObjects: true
                )
            ),
            A2(
                "m6api-a2-decimal-column-ulong-value",
                Bound(
                    "bind-ulong-beyond-long-int-column-refused-sqlite",
                    "AddQueryParameter の SQLite の decimal でない列の腕（対照）：decimal でない列（int の probe_id）と比べる long を超える ulong は、今までどおり名指しで断る",
                    "probe_id",
                    ulongMax,
                    SqlDbType.Decimal,
                    SqliteType.Integer,
                    sqlServerValue: (decimal)ulongMax,
                    sqliteRefusal: "beyond long's range"
                )
            ),
            // ---- ulong の列：SQLite は同じビットの long で保存するので、順序比較を断り、等値は同じビットで比べる ----
            Xt4(
                RefusedOnSqlite(
                    "ulong-column-ordering-refused-sqlite",
                    "IntegralDecimalComparison の ulong の列の順序比較の腕（列が左）：SQLite は long の上限を超える値を負の数として並べるので名指しで断る。SQL Server は列のまま比べる",
                    x => x.Huge > ulongSignBoundary,
                    "[Huge] > @p0",
                    [ulongSignBoundary],
                    typeof(NotSupportedException),
                    "ordering comparison of a ulong column"
                )
            ),
            Xt4(
                RefusedOnSqlite(
                    "ulong-column-ordering-value-left-refused-sqlite",
                    "IntegralDecimalComparison の ulong の列の順序比較の腕（列が右）：値を左に置いても SQLite は断る",
                    x => ulongSignBoundary <= x.Huge,
                    "@p0 <= [Huge]",
                    [ulongSignBoundary],
                    typeof(NotSupportedException),
                    "ordering comparison of a ulong column"
                )
            ),
            Xt4(
                Translated(
                    "ulong-column-equals-same-bits-sqlite",
                    "BoundIntegerOfRange の ulong の値の腕：ulong の列と long の上限を超える ulong の値の等値は、SQLite が列に保存する同じビットの long（ulong の最大は -1）で束縛する。SQL Server は ulong のまま渡す",
                    x => x.Huge == ulongMax,
                    "[Huge] = @p0",
                    "\"Huge\" = @p0",
                    [ulongMax],
                    sqliteBound: [-1L]
                )
            ),
            // ---- ulong の列を C# が浮動小数点へ変換する比較：SQLite の REAL の CAST は同じビットの long を負の数として読むので断る ----
            A2(
                "m6api-a2-ulong-floating",
                RefusedOnSqlite(
                    "ulong-column-as-double-ordering-refused-sqlite",
                    "AsFloatingColumn の ulong の腕（順序比較）：C# が double へ変換する ulong の列は、SQLite が同じビットの long で保存するので REAL へ CAST すると long を超える値が負の数になる。名指しで断る。SQL Server は列のまま比べる",
                    x => x.Huge > ratio,
                    "[Huge] > @p0",
                    [ratio],
                    typeof(NotSupportedException),
                    "ulong column converted to float or double"
                )
            ),
            A2(
                "m6api-a2-ulong-floating",
                RefusedOnSqlite(
                    "ulong-column-as-double-equals-refused-sqlite",
                    "AsFloatingColumn の ulong の腕（等値）：等値でも同じく断る",
                    x => x.Huge == ratio,
                    "[Huge] = @p0",
                    [ratio],
                    typeof(NotSupportedException),
                    "ulong column converted to float or double"
                )
            ),
            A2(
                "m6api-a2-ulong-floating",
                RefusedOnSqlite(
                    "ulong-column-as-float-ordering-refused-sqlite",
                    "AsFloatingColumn の ulong の腕（float）：float へ変換する比較も断る",
                    x => x.Huge < (float)ratio,
                    "CAST([Huge] AS real) < @p0",
                    [(float)ratio],
                    typeof(NotSupportedException),
                    "ulong column converted to float or double"
                )
            ),
            A2(
                "m6api-a2-ulong-floating",
                RefusedOnSqlite(
                    "ulong-column-as-double-in-refused-sqlite",
                    "AsFloatingColumn の ulong の腕（IN の要素の列）：double の並びの Contains へ渡した ulong の列も断る",
                    x => doubles.Contains(x.Huge),
                    "[Huge] IN (@p0, @p1)",
                    [ratio, 1.0],
                    typeof(NotSupportedException),
                    "ulong column converted to float or double"
                )
            ),
            A2(
                "m6api-a2-ulong-floating",
                Translated(
                    "long-column-as-double-cast-real",
                    "AsFloatingColumn の ulong でない整数の腕（対照）：C# が double へ変換する long の列は REAL へ CAST して比べる",
                    x => x.Big > ratio,
                    "[Big] > @p0",
                    "CAST(\"Big\" AS REAL) > @p0",
                    [ratio]
                )
            ),
            // ---- ulong の列の並び替え：SQLite は最上位ビットを反転した式で並べる（同じビットの long のまま並べると long を超える値が先に来る） ----
            A2(
                "m6api-a2-ulong-order",
                Ordered(
                    "ulong-column-order-unsigned-sqlite",
                    "ToColumn の ulong の列の腕：SQLite は符号なしの順に並べる式で並べる（実 SQLite で昇順・降順を C# と比べる）。SQL Server は列のまま",
                    (Expression<Func<Shapes, ulong>>)(x => x.Huge),
                    "Huge",
                    "[Huge]",
                    UnsignedOrder("\"Huge\""),
                    [ulongMax, 0ul, ulongSignBoundary, 1ul, ulongSignBoundary - 1]
                )
            ),
            A2(
                "m6api-a2-ulong-order",
                Ordered(
                    "ulong-nullable-column-order-unsigned-sqlite",
                    "ToColumn の ulong の列の腕（NULL 許容）：NULL の行は C# と同じく最小に並ぶ",
                    (Expression<Func<Shapes, ulong?>>)(x => x.OptHuge),
                    "OptHuge",
                    "[OptHuge]",
                    UnsignedOrder("\"OptHuge\""),
                    [ulongMax, null, 0ul, ulongSignBoundary, 1ul, ulongSignBoundary - 1]
                )
            ),
            A2(
                "m6api-a2-ulong-order",
                Ordered(
                    "ulong-column-converted-to-decimal-order-unsigned-sqlite",
                    "ToColumn の ulong の列の腕（値を保つ変換）：decimal へ変換したキーも ulong の列として符号なしの順に並べる",
                    (Expression<Func<Shapes, decimal>>)(x => (decimal)x.Huge),
                    "Huge",
                    "[Huge]",
                    UnsignedOrder("\"Huge\""),
                    [ulongMax, 0ul, ulongSignBoundary, 1ul, ulongSignBoundary - 1]
                )
            ),
            A2(
                "m6api-a2-ulong-order",
                Ordered(
                    "long-column-order-plain",
                    "ToColumn の ulong でない列の腕（対照）：long の列は列のまま並べる",
                    (Expression<Func<Shapes, long>>)(x => x.Big),
                    "Big",
                    "[Big]",
                    "\"Big\"",
                    [
                        (long)(ulongSignBoundary - 1),
                        -1L,
                        IntegerPool.TypeMinOf(long.MinValue).Value,
                        0L,
                    ]
                )
            ),
            // ---- 中の型が ulong の値オブジェクトの列：ulong の列と同じに扱う（順序比較は断り、等値・IN は同じビットの long、並び替えは符号なしの順） ----
            A2(
                "m6api-a2-ulong-value-object",
                ValueObjectRefusedOnSqlite(
                    "ulong-vo-column-ordering-refused-sqlite",
                    "ComparedIntegerRange の値オブジェクトの中の型の腕（順序比較）：中の型が ulong の値オブジェクトの列の順序比較を、SQLite は ulong の列と同じく名指しで断る",
                    x => x.HugeCode > HugeCode.Create(ulongSignBoundary),
                    "[HugeCode] > @p0",
                    [HugeCode.Create(ulongSignBoundary)],
                    typeof(NotSupportedException),
                    "ordering comparison of a ulong column"
                )
            ),
            A2(
                "m6api-a2-ulong-value-object",
                ValueObjectTranslated(
                    "ulong-vo-column-equals-same-bits-sqlite",
                    "ComparedIntegerRange の値オブジェクトの中の型の腕（等値）：long を超える値は、SQLite が列に保存する同じビットの long で束縛する。SQL Server は値オブジェクトのまま渡す",
                    x => x.HugeCode == HugeCode.Create(ulongMax),
                    "[HugeCode] = @p0",
                    "\"HugeCode\" = @p0",
                    [HugeCode.Create(ulongMax)],
                    sqliteBound: [-1L]
                )
            ),
            A2(
                "m6api-a2-ulong-value-object",
                ValueObjectTranslated(
                    "ulong-vo-column-in-same-bits-sqlite",
                    "ComparedIntegerRange の値オブジェクトの中の型の腕（IN）：IN の要素も同じビットの long で束縛する",
                    x => hugeCodes.Contains(x.HugeCode),
                    "[HugeCode] IN (@p0, @p1)",
                    "\"HugeCode\" IN (@p0, @p1)",
                    [HugeCode.Create(ulongMax), HugeCode.Create(1ul)],
                    sqliteBound: [-1L, 1L]
                )
            ),
            A2(
                "m6api-a2-ulong-value-object",
                ValueObjectTranslated(
                    "int-vo-column-equals-keeps-value-object",
                    "ComparedIntegerRange の値オブジェクトの中の型の腕（対照）：中の型が long の範囲に収まる値オブジェクトの列は、値オブジェクトのまま束縛する",
                    x => x.SmallCode == SmallCode.Create(captured),
                    "[SmallCode] = @p0",
                    "\"SmallCode\" = @p0",
                    [SmallCode.Create(captured)]
                )
            ),
            A2(
                "m6api-a2-ulong-value-object",
                Ordered(
                    "ulong-vo-column-order-unsigned-sqlite",
                    "ToColumn の値オブジェクトの中の型の腕：中の型が ulong の値オブジェクトの列も、SQLite は符号なしの順に並べる",
                    (Expression<Func<ValueObjectShapes, HugeCode>>)(x => x.HugeCode),
                    "HugeCode",
                    "[HugeCode]",
                    UnsignedOrder("\"HugeCode\""),
                    [ulongMax, 0ul, ulongSignBoundary, 1ul, ulongSignBoundary - 1],
                    valueObjects: true
                )
            ),
            // ---- Equals(object)：型の違う値は C# でどの行とも等しくないので常に偽へ畳む ----
            // 値型の受け手の腕。両方言の翻訳器の形を固定する
            Xt2(
                Translated(
                    "equals-object-other-type-folds",
                    "Equals の腕の IsOtherTypeForEqualsObject：値型の列と実行時の型の違う値（long）は常に偽へ畳み、値を束縛しない",
                    x => x.Id.Equals(10L),
                    "1 = 0",
                    "1 = 0",
                    []
                )
            ),
            // 受け手の箱詰めを外す腕。外さないと受け手が object のまま畳めず等値へ翻訳する
            Xt2(
                Translated(
                    "equals-object-boxed-receiver-folds",
                    "IsOtherTypeForEqualsObject の受け手の変換の剥がし：object への箱詰めを外して列の型（int）を読み、long の値を畳む",
                    x => ((object)x.Id).Equals(10L),
                    "1 = 0",
                    "1 = 0",
                    []
                )
            ),
            // 受け手のインターフェイスへの変換を外す腕（object と別の条件の項）
            Xt2(
                Translated(
                    "equals-object-interface-receiver-folds",
                    "IsOtherTypeForEqualsObject の受け手の変換の剥がし：インターフェイス（IComparable）への変換を外して列の型を読む",
                    x => ((IComparable)x.Id).Equals(10L),
                    "1 = 0",
                    "1 = 0",
                    []
                )
            ),
            // 封印の条件の腕。生成の列は値型か封印された型だけなので、手書きの [Column] のプロパティの形をこの表で持つ
            Xt2(
                Translated(
                    "equals-object-unsealed-receiver-compares",
                    "IsOtherTypeForEqualsObject の封印の条件：封印されていない参照型の列（object）は別の実行時の型の値と等しくありうるので畳まずに等値で比べる",
                    x => x.Loose!.Equals(10L),
                    "[Loose] = @p0",
                    "\"Loose\" = @p0",
                    [10L]
                )
            ),
            // ---- 既定の順序の比較器：値そのものの順で比べる型（IsValueOrdered の一覧）だけを既定の等値とみなして IN にする ----
            // 述語の表の図に列の無い型（DateOnly・TimeOnly・Guid）と列挙の腕をこの表で持つ
            Xt3(
                Translated(
                    "comparer-default-dateonly-sorted-set-contains",
                    "IsValueOrdered の DateOnly の腕：Comparer<DateOnly>.Default の SortedSet の Contains は IN へ翻訳する",
                    x => dayComparerSet.Contains(x.Day),
                    "[Day] IN (@p0)",
                    "\"Day\" IN (@p0)",
                    [new DateOnly(2024, 1, 15)]
                )
            ),
            Xt3(
                Translated(
                    "comparer-default-timeonly-sorted-set-contains",
                    "IsValueOrdered の TimeOnly の腕：Comparer<TimeOnly>.Default の SortedSet の Contains は IN へ翻訳する",
                    x => clockComparerSet.Contains(x.Clock),
                    "[Clock] IN (@p0)",
                    "\"Clock\" IN (@p0)",
                    [new TimeOnly(10, 30)]
                )
            ),
            Xt3(
                Translated(
                    "comparer-default-guid-sorted-set-contains",
                    "IsValueOrdered の Guid の腕：Comparer<Guid>.Default の SortedSet の Contains は IN へ翻訳する",
                    x => tokenComparerSet.Contains(x.Token),
                    "[Token] IN (@p0)",
                    "\"Token\" IN (@p0)",
                    [new Guid("00000000-0000-0000-0000-000000000001")]
                )
            ),
            Xt3(
                Translated(
                    "comparer-default-enum-sorted-set-contains",
                    "IsValueOrdered の型コードの腕（列挙は元の整数の型の型コードを返す）：Comparer<Kind>.Default の SortedSet の Contains は IN へ翻訳する",
                    x => kindComparerSet.Contains(x.Level),
                    "[Level] IN (@p0)",
                    "\"Level\" IN (@p0)",
                    [Kind.B]
                )
            ),
            Xt3(
                Refused(
                    "comparer-default-object-sorted-set-refused",
                    "IsValueOrdered の一覧の外：Comparer<object>.Default（値の型で比べ方が変わる）の SortedSet の Contains は比較器を名指しして断る",
                    x => objectComparerSet.Contains(x.Loose!),
                    typeof(NotSupportedException),
                    "A Contains that compares with ObjectComparer"
                )
            ),
            // ---- パッケージ参照の形：値オブジェクトの基底がランタイムパッケージ（QuickER.Runtime）の ValueObjectBaseCore ----
            // メンバーを書いた者の手がかり②（ValueObjectBaseCore が宣言したメンバーは生成）を、パッケージの翻訳器で通す
            Package(
                Translated(
                    "package-vo-equality-translates",
                    "QueryMemberOrigin の手がかり②（パッケージ参照の形）：基底がパッケージの ValueObjectBaseCore の == と既定の等値は生成のメンバーなので等値へ翻訳する",
                    x => x.Code == PackageCode.Create("a"),
                    "[Code] = @p0",
                    "\"Code\" = @p0",
                    [PackageCode.Create("a")]
                )
            ),
            Package(
                Translated(
                    "package-vo-list-contains-translates",
                    "QueryMemberOrigin の手がかり②（パッケージ参照の形）：基底がパッケージの ValueObjectBaseCore の Equals(object)・IEquatable の Equals が答える Contains は IN へ翻訳する",
                    x =>
                        new[] { PackageCode.Create("a"), PackageCode.Create("b") }.Contains(
                            x.Code!
                        ),
                    "[Code] IN (@p0, @p1)",
                    "\"Code\" IN (@p0, @p1)",
                    [PackageCode.Create("a"), PackageCode.Create("b")]
                )
            ),
            Package(
                Refused(
                    "package-vo-overriding-equals-refused",
                    "QueryMemberOrigin の Resolve（パッケージ参照の形）：基底がパッケージでも、利用者が上書きした Equals(object) は利用者のコードとして名指しで断る",
                    x => x.OverridingCode == PackageOverridingCode.Create("a"),
                    typeof(NotSupportedException),
                    "A user-defined Equals of SqlExpressionTranslatorConversionTests.PackageOverridingCode"
                )
            ),
        ];
    }

    [Theory(
        DisplayName = "翻訳器の変換の表：比べる側の変換・日付部品の IN・列名の無い値の束縛を両方言で C# と同じに扱う"
    )]
    [MemberData(nameof(Ids))]
    public void Conversion_FollowsCSharp(string id)
    {
        var row = Table[id].Input;

        if (row.Binding is { } binding)
        {
            CheckBinding(id, binding, row.ValueObjects);
            return;
        }

        if (row.Ordering is { } ordering)
        {
            CheckOrdering(id, row.ValueObjects, ordering);
            return;
        }

        var predicate = row.Predicate!;
        var sqlServerParameters = new List<object?>();
        var sqliteParameters = new List<object?>();
        string? sqlServerSql = null;
        string? sqliteSql = null;
        var before = Evaluator.FallbackCompileCount;
        var sqlServer = Record.Exception(() =>
            sqlServerSql = TranslateSqlServer(row, predicate.Body, sqlServerParameters)
        );
        var sqlServerCompiles = Evaluator.FallbackCompileCount - before;
        before = Evaluator.FallbackCompileCount;
        var sqlite = Record.Exception(() =>
            sqliteSql = TranslateSqlite(row, predicate.Body, sqliteParameters)
        );
        var sqliteCompiles = Evaluator.FallbackCompileCount - before;

        if (row.Refusal is { } refusal)
        {
            foreach (var thrown in new[] { sqlServer, sqlite })
            {
                thrown.Should().NotBeNull($"{id} は断る");
                thrown!.GetType().Should().Be(refusal, id);

                foreach (var name in row.RefusalNames)
                {
                    thrown.Message.Should().Contain(name, $"{id} の文は変換を名指す");
                }
            }

            return;
        }

        if (row.SqliteRefusal is { } sqliteRefusal)
        {
            sqlite.Should().NotBeNull($"{id} は SQLite が断る");
            sqlite!.GetType().Should().Be(sqliteRefusal, $"{id}（SQLite）");

            foreach (var name in row.RefusalNames)
            {
                sqlite.Message.Should().Contain(name, $"{id} の文は断る理由を名指す");
            }

            sqlServer.Should().BeNull($"{id}（SQL Server は翻訳する）");
            sqlServerSql.Should().Be(row.SqlServer, $"{id}（SQL Server）");
            sqlServerParameters
                .Should()
                .Equal(row.Bound, (actual, expected) => Equals(actual, expected), id);
            return;
        }

        sqlServer.Should().BeNull(id);
        sqlite.Should().BeNull(id);
        sqlServerSql.Should().Be(row.SqlServer, id);
        sqliteSql.Should().Be(row.Sqlite, id);
        sqlServerParameters
            .Should()
            .Equal(row.Bound, (actual, expected) => Equals(actual, expected), id);
        sqliteParameters
            .Should()
            .Equal(
                row.SqliteBound ?? row.Bound,
                (actual, expected) => Equals(actual, expected),
                id
            );

        if (row.Compiles is { } compiles)
        {
            sqlServerCompiles.Should().Be(compiles, $"{id}（SQL Server）");
            sqliteCompiles.Should().Be(compiles, $"{id}（SQLite）");
        }
    }

    /// <summary>SQL Server の翻訳器（フィクスチャのもの・値オブジェクトありのフィクスチャのもの・ランタイムパッケージのもの）で条件を作り、束縛した値を <paramref name="values"/> へ足す</summary>
    private static string TranslateSqlServer(
        ConversionCase row,
        Expression body,
        List<object?> values
    )
    {
        if (row.Package)
        {
            var packageParameters = new List<PackageSqlServerParam>();
            var packageSql = PackageSqlServerTranslator.ToCondition(body, packageParameters);
            values.AddRange(packageParameters.Select(parameter => parameter.Value));
            return packageSql;
        }

        if (row.ValueObjects)
        {
            var valueObjectParameters = new List<VoSqlServerParam>();
            var valueObjectSql = VoSqlServerTranslator.ToCondition(body, valueObjectParameters);
            values.AddRange(valueObjectParameters.Select(parameter => parameter.Value));
            return valueObjectSql;
        }

        var parameters = new List<SqlServerParam>();
        var sql = SqlServerTranslator.ToCondition(body, parameters);
        values.AddRange(parameters.Select(parameter => parameter.Value));
        return sql;
    }

    /// <summary>SQLite の翻訳器（フィクスチャのもの・値オブジェクトありのフィクスチャのもの・ランタイムパッケージのもの）で条件を作り、束縛した値を <paramref name="values"/> へ足す</summary>
    private static string TranslateSqlite(ConversionCase row, Expression body, List<object?> values)
    {
        if (row.Package)
        {
            var packageParameters = new List<PackageSqliteParam>();
            var packageSql = PackageSqliteTranslator.ToCondition(body, packageParameters);
            values.AddRange(packageParameters.Select(parameter => parameter.Value));
            return packageSql;
        }

        if (row.ValueObjects)
        {
            var valueObjectParameters = new List<VoSqliteParam>();
            var valueObjectSql = VoSqliteTranslator.ToCondition(body, valueObjectParameters);
            values.AddRange(valueObjectParameters.Select(parameter => parameter.Value));
            return valueObjectSql;
        }

        var parameters = new List<SqliteParam>();
        var sql = SqliteTranslator.ToCondition(body, parameters);
        values.AddRange(parameters.Select(parameter => parameter.Value));
        return sql;
    }

    /// <summary>
    /// 並び替えの行：両方言の翻訳器でキーの ORDER BY の要素を作り、SQLite の要素で実 SQLite（メモリの DB）の表を昇順・降順に並べた順が、
    /// C# の既定の順（null は最小）で並べた順と同じかを比べる（同じ値は入れた順）
    /// </summary>
    private static void CheckOrdering(string id, bool valueObjects, OrderingCase ordering)
    {
        var sqlServer = valueObjects
            ? VoSqlServerTranslator.ToColumn(ordering.Key)
            : SqlServerTranslator.ToColumn(ordering.Key);
        var sqlite = valueObjects
            ? VoSqliteTranslator.ToColumn(ordering.Key)
            : SqliteTranslator.ToColumn(ordering.Key);

        sqlServer.Should().Be(ordering.SqlServer, $"{id}（SQL Server）");
        sqlite.Should().Be(ordering.Sqlite, $"{id}（SQLite）");

        // 列は SQLite の側の生成の Repository が書くのと同じく AddWithValue で入れる（ulong は同じビットの long になる）
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        using (var create = connection.CreateCommand())
        {
            create.CommandText =
                $"CREATE TABLE t (i INTEGER NOT NULL, \"{ordering.Column}\" INTEGER)";
            create.ExecuteNonQuery();
        }

        for (var index = 0; index < ordering.Values.Length; index++)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = $"INSERT INTO t (i, \"{ordering.Column}\") VALUES (@i, @v)";
            insert.Parameters.AddWithValue("@i", index);
            insert.Parameters.AddWithValue("@v", ordering.Values[index] ?? DBNull.Value);
            insert.ExecuteNonQuery();
        }

        foreach (var descending in new[] { false, true })
        {
            var indexed = ordering.Values.Select((value, index) => (Value: value, Index: index));
            var expected = (
                descending
                    ? indexed.OrderByDescending(pair => pair.Value, Comparer<object?>.Default)
                    : indexed.OrderBy(pair => pair.Value, Comparer<object?>.Default)
            )
                .ThenBy(pair => pair.Index)
                .Select(pair => (long)pair.Index)
                .ToList();
            var actual = new List<long>();

            using (var select = connection.CreateCommand())
            {
                select.CommandText =
                    $"SELECT i FROM t ORDER BY {sqlite} {(descending ? "DESC" : "ASC")}, i";
                using var reader = select.ExecuteReader();

                while (reader.Read())
                {
                    actual.Add(reader.GetInt64(0));
                }
            }

            actual
                .Should()
                .Equal(
                    expected,
                    $"{id}（SQLite が {(descending ? "DESC" : "ASC")} で並べた行の順）"
                );
        }
    }

    /// <summary>束縛の行：probes の EntitySaveMetadata の AddQueryParameter へ渡し、両方言のパラメータの型と値を比べる</summary>
    private static void CheckBinding(string id, BindingCase binding, bool valueObjects)
    {
        var sqlServer = new SqlCommand();
        Action<SqliteCommand> bindSqlite;

        if (valueObjects)
        {
            VoSqlServerMetadata
                .For(typeof(VoFixture.ProbeEntity))
                .AddQueryParameter(sqlServer, "@p0", binding.ColumnName, binding.Value);
            bindSqlite = command =>
                VoSqliteMetadata
                    .For(typeof(VoFixture.ProbeEntity))
                    .AddQueryParameter(command, "@p0", binding.ColumnName, binding.Value);
        }
        else
        {
            SqlServerMetadata
                .For(typeof(ProbeEntity))
                .AddQueryParameter(sqlServer, "@p0", binding.ColumnName, binding.Value);
            bindSqlite = command =>
                SqliteMetadata
                    .For(typeof(ProbeEntity))
                    .AddQueryParameter(command, "@p0", binding.ColumnName, binding.Value);
        }

        sqlServer.Parameters[0].SqlDbType.Should().Be(binding.SqlServerType, $"{id}（SQL Server）");
        var sqlServerValue = sqlServer.Parameters[0].Value;
        var expectedSqlServerValue = binding.SqlServerValue ?? binding.Value;

        sqlServerValue.Should().Be(expectedSqlServerValue, $"{id}（SQL Server）");
        sqlServerValue
            .GetType()
            .Should()
            .Be(expectedSqlServerValue.GetType(), $"{id}（SQL Server の値の型）");

        var sqlite = new SqliteCommand();

        if (binding.SqliteRefusal is { } refusal)
        {
            var thrown = Record.Exception(() => bindSqlite(sqlite));

            thrown.Should().BeOfType<NotSupportedException>($"{id}（SQLite は断る）");
            thrown!.Message.Should().Contain(refusal, $"{id}（SQLite の文）");
            sqlite.Parameters.Count.Should().Be(0, $"{id}（SQLite は束縛しない）");
            return;
        }

        bindSqlite(sqlite);

        sqlite.Parameters[0].SqliteType.Should().Be(binding.SqliteType, $"{id}（SQLite）");
        var sqliteValue = sqlite.Parameters[0].Value;
        var expectedSqliteValue = binding.SqliteValue ?? binding.Value;

        sqliteValue.Should().Be(expectedSqliteValue, $"{id}（SQLite）");
        sqliteValue!
            .GetType()
            .Should()
            .Be(expectedSqliteValue.GetType(), $"{id}（SQLite の値の型）");
    }
}
