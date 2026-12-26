using System.Data.SqlTypes;
using System.Globalization;
using System.Linq.Expressions;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>コンテナの DB（SQL Server・PostgreSQL・MySQL・Oracle）へ流す実装先が C# と違う組の宣言</summary>
/// <remarks>
/// 違う答えは、DB の比べ方を C# へ写した判定を、保存先が持つ行へ当てて決める。どの組も DB の決まりか、番号の付いた欠陥の 1 つに当たる。
/// </remarks>
internal static class ConditionRewriteContainerDeclarations
{
    private const string TranslationSlice = "区切り C（式の翻訳と Include）";

    private const string ModelSlice = "区切り D（EF Core のモデル）";

    private const string Docs =
        "docs/code-generation-queries.md「Letter case, whitespace, and date parts」";

    private static readonly RuntimeTarget[] AdoSqlServer = [RuntimeTarget.AdoSqlServer];

    private static readonly RuntimeTarget[] EfCoreSqlServer = [RuntimeTarget.EfCoreSqlServer];

    private static readonly RuntimeTarget[] PostgreSql = [RuntimeTarget.EfCorePostgreSql];

    private static readonly RuntimeTarget[] MySql = [RuntimeTarget.EfCoreMySql];

    private static readonly RuntimeTarget[] Oracle = [RuntimeTarget.EfCoreOracle];

    private const string UlongOverflow =
        "番号なし（ulong の列を decimal へ広げると、20 桁の値で桁あふれになる）";

    private const string WidenedQuantifierInMySql =
        "番号なし（int へ広がる列と比べる一覧の Any・All が、MySQL で構文エラーになる）";

    /// <summary>値の並びを 1 本のパラメータで送る形を持たないプロバイダ</summary>
    private static readonly RuntimeTarget[] WithoutListParameter =
    [
        RuntimeTarget.EfCoreMySql,
        RuntimeTarget.EfCoreOracle,
    ];

    /// <summary>断られるか違う答えになる対照の許し</summary>
    /// <remarks>自己検査が、増減・入れ替わり・余りのどれも赤にする。宣言の番号が直って対照が正しい行を返すようになったら、その行を消す。</remarks>
    public static IReadOnlyList<RewriteFailingControls> FailingControls { get; } =
    [
        // MySQL は、対照が断られずに違う答えを返す：照合順序は docs の割り切り、文字を数として比べる形は 0 と読む
        new(
            RuntimeTarget.EfCoreMySql,
            "efcore-list-parameter-unsupported",
            "collation-ignores-case",
            IsRefused: false,
            Count: 40,
            "4f5730d22938f31d"
        ),
        new(
            RuntimeTarget.EfCoreMySql,
            "efcore-list-parameter-unsupported",
            "7TA5（EF Core 版）",
            IsRefused: false,
            Count: 18,
            "861226e5224789ce"
        ),
        // MySQL の DELETE と Oracle は、対照の列の変換を断る
        new(
            RuntimeTarget.EfCoreMySql,
            "efcore-list-parameter-unsupported",
            "7TA5（EF Core 版）",
            IsRefused: true,
            Count: 4,
            "f6a26f55f5ec965a"
        ),
        new(
            RuntimeTarget.EfCoreOracle,
            "efcore-list-parameter-unsupported",
            "7TA5（EF Core 版）",
            IsRefused: true,
            Count: 20,
            "3bc8fe5ad778372c"
        ),
        new(
            RuntimeTarget.EfCoreOracle,
            "efcore-list-parameter-unsupported",
            UlongOverflow,
            IsRefused: true,
            Count: 20,
            "f57a38be3cc5c6a9"
        ),
    ];

    /// <summary>宣言</summary>
    public static IReadOnlyList<RewriteDeclaration> All { get; } =
    [
        // ---- 断る形 ----
        ConditionRewriteEfCoreDeclarations.Refuses(
            WithoutListParameter,
            "efcore-list-parameter-unsupported",
            "MySQL と Oracle の EF Core のプロバイダは、値の並びを 1 本のパラメータで送る形を持たず、EF.Parameter で包んだ一覧の Contains を断る（docs/code-generation-backends.md。包まずに渡せば通る）",
            RefusesMarkedList,
            nameof(InvalidOperationException),
            "could not be translated"
        ) with
        {
            Control = cell =>
                Control(
                    cell,
                    cell.Rule!.Id == "list-ef-parameter" ? "list-list" : "list-scaled",
                    cell.Use == RewriteUse.WhereOneParameter ? RewriteUse.Where : cell.Use
                ),
        },
        ConditionRewriteEfCoreDeclarations.Refuses(
            WithoutListParameter,
            "efcore-list-parameter-projection",
            "MySQL と Oracle の EF Core のプロバイダは、EF.Parameter で包んだ一覧の Contains を射影に書くと、読んだ行から C# で計算しようとして断る（docs/code-generation-backends.md。包まずに渡せば通る）",
            RefusesMarkedProjection,
            nameof(InvalidCastException),
            "Unable to cast object of type 'System.Collections.Generic.List"
        ) with
        {
            Control = cell =>
                Control(
                    cell,
                    cell.Rule!.Id == "list-ef-parameter" ? "list-list" : "list-scaled",
                    cell.Use
                ),
        },
        ConditionRewriteEfCoreDeclarations.Refuses(
            Oracle,
            "efcore-one-parameter-mode-widened",
            "値の並びを 1 本のパラメータで送る構成では、Oracle の EF Core のプロバイダが、int へ広がる列と比べる一覧の Any・All を断る（docs/code-generation-backends.md。構成しなければ通る）",
            RefusesWidenedQuantifier,
            nameof(InvalidOperationException),
            "could not be translated"
        ) with
        {
            Control = cell => Control(cell, cell.Rule!.Id, RewriteUse.Where),
        },
        new(
            "番号なし（EF.Constant で渡した DateTime の一覧を、PostgreSQL の timestamp の列と比べられない）",
            ModelSlice,
            null,
            [RuntimeTarget.EfCorePostgreSql],
            cell =>
                cell.Rule?.Id == "list-ef-constant"
                && cell.Site!.Column.Name
                    is nameof(RewriteEntity.At)
                        or nameof(RewriteEntity.LegacyAt)
                        or nameof(RewriteEntity.SmallAt),
            nameof(NotSupportedException),
            _ => "Cannot apply binary operation on types 'timestamp with time zone'"
        ),
        // ---- docs が割り切りと書いた違う答え ----
        ConditionRewriteDeclarations.Wrong(
            "collation-ignores-case",
            null,
            $"文字列の等値は列の照合順序に従い、SQL Server と MySQL の既定は大文字と小文字を同じとみなす（{Docs}）",
            [RuntimeTarget.AdoSqlServer, RuntimeTarget.EfCoreSqlServer, RuntimeTarget.EfCoreMySql],
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id != "list-comparer"
                && cell.Site?.Column.IsBinary != true
                && !SendsTooManyParameters(cell)
                && !ReadsCharAsNumber(cell),
            (cell, condition, row) => condition(Folded(cell, row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "sqlserver-binary-trailing-zeros",
            null,
            "SQL Server の EF Core 版は、末尾の 0x00 だけが違うバイナリを同じとみなす（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell.Site?.Column.IsBinary == true
                // 比較器を持つ一覧は、比較器を読まない宣言が末尾の 0x00 も合わせて答える
                && cell.Rule?.Id != "list-comparer"
                && cell is not { Use: RewriteUse.WhereOneParameter, Rule.Id: "list-with-null" },
            (cell, _, row) => RewriteCondition.Of(cell).Expects(IgnoresTrailingZeros(cell, row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "sqlserver-decimal-scale",
            null,
            "decimal は SQL Server から列の桁の数で返るので（docs/code-generation-backends.md「Known divergences from a real database」）、書式にした長さを比べる利用者の比較器の答えが変わる",
            AdoSqlServer,
            cell =>
                cell is { Use: RewriteUse.Project, Rule.Id: "list-comparer" }
                && cell.Site!.Column.Underlying == typeof(decimal),
            (cell, condition, row) =>
                condition(
                    cell.Site!.Column.Property.GetValue(row) is decimal number
                        ? ConditionRewriteEfCoreDeclarations.With(
                            row,
                            cell.Site.Column.Name,
                            // 0 を足すと、小数の桁の数が多いほうへそろう
                            number + new decimal(0, 0, 0, false, ScaleOf(cell.Site.Column))
                        )
                        : row
                )
        ),
        ConditionRewriteDeclarations.Wrong(
            "sqlserver-date-literal",
            null,
            "SQL Server の EF Core 版は、date と smalldatetime の列と比べる定数を列の型のリテラルで書き、列の精度へ丸める（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id is "value-constant" or "value-method"
                && IsDayOrSmallAt(cell),
            (cell, _, row) =>
                ComparesTo(cell, row, AsColumnValue(cell.Site!.Column, cell.Site.Value))
        ),
        ConditionRewriteDeclarations.Wrong(
            "postgresql-date-literal",
            null,
            "PostgreSQL の EF Core 版は、date の列と比べる DateTime の定数を date のリテラルで書き、時刻を落とす（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            PostgreSql,
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id is "value-constant" or "value-method"
                && cell.Site!.Column.Name == nameof(RewriteEntity.Day),
            (cell, _, row) =>
                ComparesTo(cell, row, AsColumnValue(cell.Site!.Column, cell.Site.Value))
        ),
        ConditionRewriteDeclarations.Wrong(
            "postgresql-money-value",
            null,
            "PostgreSQL の EF Core 版は、money の列と比べる値を money で送り、小数 2 桁へ丸める（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            PostgreSql,
            cell =>
                ComparesInDatabase(cell)
                && IsMoney(cell)
                && !ComputesMoney(cell)
                // 比較器を持つ一覧は、比較器を読まない宣言が丸めた値も合わせて答える
                && cell.Rule?.Id != "list-comparer",
            ComparesAsMoney
        ),
        Answers(
            "sent-value-precision",
            null,
            "PostgreSQL と MySQL は日時をマイクロ秒まで、PostgreSQL の money は小数を 2 桁までしか持たず、列が NULL の行で ?? が返す値の残りも落とす（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            [RuntimeTarget.EfCorePostgreSql, RuntimeTarget.EfCoreMySql],
            cell =>
                cell is { Use: RewriteUse.ProjectKey, Rule.Id: "column-coalesce" }
                && !MisreadsCoalesce(cell),
            (cell, row, value) =>
                cell.Site!.Column.Property.GetValue(row) is null
                    ? AsSentValue(cell, value(row))
                    : value(row)
        ),
        ConditionRewriteEfCoreDeclarations.Refuses(
            AdoSqlServer,
            "sqlserver-parameter-limit",
            "SQL Server の QuickER 版は一覧を要素ごとのパラメータで送るので、2,100 個を超える一覧は実行時の例外になる（docs/code-generation-queries.md「Letter case, whitespace, and date parts」）",
            SendsTooManyParameters,
            "SqlException",
            "The incoming request has too many parameters"
        ),
        ConditionRewriteDeclarations.Wrong(
            "mysql-integer-to-floating",
            null,
            $"MySQL の EF Core 版は、整数の列を実数と比べるときに列を丸めない（{Docs}）",
            MySql,
            cell => ComparesIntegerWithFloating(cell) && !ShortensSingle(cell),
            ConditionRewriteKnownFailures.ComparesUnconverted
        ),
        // ---- 既知の失敗 ----
        ConditionRewriteDeclarations.Wrong(
            "番号なし（EF.Constant で渡した DateTime の値と一覧を、date と smalldatetime の列の精度へ丸めて比べる）",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id is "value-ef-constant" or "list-ef-constant"
                && IsDayOrSmallAt(cell),
            (cell, _, row) =>
                cell.Rule!.Id == "list-ef-constant"
                    ? InList(cell, row, [cell.Site!.Other, cell.Site.Value])
                    : ComparesTo(cell, row, AsColumnValue(cell.Site!.Column, cell.Site.Value))
        ),
        ConditionRewriteDeclarations.Wrong(
            "番号なし（EF.Constant で渡した DateTime の値を、PostgreSQL の date の列の精度へ丸めて比べる）",
            ModelSlice,
            null,
            PostgreSql,
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id == "value-ef-constant"
                && cell.Site!.Column.Name == nameof(RewriteEntity.Day),
            (cell, _, row) =>
                ComparesTo(cell, row, AsColumnValue(cell.Site!.Column, cell.Site.Value))
        ),
        new(
            "番号なし（PostgreSQL の money の列の計算と、decimal の列との比較を断る）",
            ModelSlice,
            null,
            PostgreSql,
            cell =>
                (cell.ReadsKey || ComparesInDatabase(cell))
                && ComputesMoney(cell)
                && !(cell.ReadsKey && DividesColumn(cell)),
            "PostgresException",
            _ => "operator does not exist: "
        ),
        // money を割った値は double precision になり、並びのキーにはなるが decimal として読めない
        new(
            "番号なし（PostgreSQL の money の列の計算と、decimal の列との比較を断る）",
            ModelSlice,
            null,
            PostgreSql,
            cell => cell.Use == RewriteUse.ProjectKey && IsMoney(cell) && DividesColumn(cell),
            nameof(InvalidCastException),
            _ => "Reading as 'System.Decimal' is not supported"
        ),
        Answers(
            "番号なし（PostgreSQL の numeric の割り算が、大きい値の小数を落とす）",
            ModelSlice,
            null,
            PostgreSql,
            cell =>
                cell.Use == RewriteUse.ProjectKey
                && DividesColumn(cell)
                && cell.Site!.Column.IsInteger,
            (cell, row, value) => AsPostgreSqlQuotient(cell, row, value(row))
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            PostgreSql,
            cell => (cell.ReadsKey || ComparesInDatabase(cell)) && ReadsCharAsNumber(cell),
            "PostgresException",
            cell => $"invalid input syntax for type {PostgreSqlNumberOf(cell)}"
        ),
        // 1 本のパラメータで送る構成では訳せずに断り、構成しなければ UNION ALL VALUES (…) を書いて構文エラーになる
        new(
            WidenedQuantifierInMySql,
            ModelSlice,
            null,
            MySql,
            RefusesWidenedQuantifier,
            nameof(InvalidOperationException),
            _ => "could not be translated"
        ),
        new(
            WidenedQuantifierInMySql,
            ModelSlice,
            null,
            MySql,
            cell => WritesBrokenUnion(cell) && !RefusesWidenedQuantifier(cell),
            "MySqlException",
            _ => "You have an error in your SQL syntax"
        ),
        ConditionRewriteDeclarations.Wrong(
            "番号なし（MySQL のドライバーが float の値を最短の桁の文字列で送り、大きい整数の列と等しくならない）",
            ModelSlice,
            null,
            MySql,
            cell => ComparesIntegerWithFloating(cell) && ShortensSingle(cell),
            (cell, condition, row) =>
                cell.Site!.Column.Property.GetValue(row) is { } stored
                    ? Holds(
                        cell.Site.Operation,
                        Convert
                            .ToDecimal(stored, CultureInfo.InvariantCulture)
                            .CompareTo(ShortestOf(cell))
                    )
                    : condition(row)
        ),
        ConditionRewriteDeclarations.Wrong(
            "番号なし（TimeSpan の列の ?? が、MySQL で文字列の比較になる）",
            ModelSlice,
            null,
            MySql,
            cell => ComparesInDatabase(cell) && cell.Rule?.Id == "column-coalesce" && IsClock(cell),
            ComparesClockAsText
        ),
        new(
            "番号なし（byte・sbyte・TimeSpan の列の ?? を射影に書くと、MySQL のドライバーが結果を読めない）",
            ModelSlice,
            null,
            MySql,
            MisreadsCoalesce,
            nameof(InvalidCastException),
            _ => "Unable to cast object of type 'MySql.Data.Types."
        ),
        ConditionRewriteDeclarations.Wrong(
            "番号なし（EF.Constant で渡した TimeSpan の一覧が、MySQL でどの行にも当たらない）",
            ModelSlice,
            null,
            MySql,
            cell =>
                ComparesInDatabase(cell) && cell.Rule?.Id == "list-ef-constant" && IsClock(cell),
            (cell, _, _) => cell.Site!.Operation == ExpressionType.NotEqual
        ),
        // MySQL は、数字で始まらない文字を 0 として読む（DELETE では断る）
        ConditionRewriteDeclarations.Wrong(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            MySql,
            cell =>
                ComparesInDatabase(cell)
                && ReadsCharAsNumber(cell)
                && cell.Use != RewriteUse.Delete,
            (_, condition, row) =>
                condition(ConditionRewriteEfCoreDeclarations.ReadsCharAsZero(row))
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            MySql,
            cell =>
                cell.Use == RewriteUse.Delete
                && ComparesInDatabase(cell)
                && ReadsCharAsNumber(cell),
            "MySqlException",
            _ => "Truncated incorrect DOUBLE value"
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            MySql,
            cell =>
                cell.Use == RewriteUse.ProjectKey
                && ReadsCharAsNumber(cell)
                && !ComputesColumn(cell),
            nameof(FormatException),
            _ => "was not in a correct format"
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            MySql,
            cell =>
                cell.Use == RewriteUse.ProjectKey
                && ReadsCharAsNumber(cell)
                && ComputesColumn(cell),
            ConditionRewriteDeclarations.WrongAnswer,
            cell =>
                $"答え [{RewriteCondition.Of(cell).ProjectedValues((row, value) => value(ConditionRewriteEfCoreDeclarations.ReadsCharAsZero(row)))}]"
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            MySql,
            cell =>
                cell.Use == RewriteUse.OrderByKey
                && ReadsCharAsNumber(cell)
                && ComputesColumn(cell),
            ConditionRewriteDeclarations.WrongAnswer,
            cell => $"答え [{RewriteCondition.Of(cell).KeysBy(_ => 0)}]"
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            Oracle,
            cell => (cell.ReadsKey || ComparesInDatabase(cell)) && ReadsCharAsNumber(cell),
            "OracleException",
            _ => "ORA-01722"
        ),
        new(
            UlongOverflow,
            ModelSlice,
            null,
            Oracle,
            cell => (cell.ReadsKey || ComparesInDatabase(cell)) && OverflowsDecimal(cell),
            "OracleException",
            _ => "ORA-01438"
        ),
        // DDL の number(1) の列と bool のパラメータを COALESCE に並べるため。EF Core が自分で作る表（BOOLEAN の列）では起きない
        new(
            "番号なし（bool の列の ?? を Oracle が断る）",
            ModelSlice,
            null,
            Oracle,
            cell =>
                (cell.ReadsKey || ComparesInDatabase(cell))
                && cell
                    is { Rule.Id: "column-coalesce", Site.Column.Name: nameof(RewriteEntity.Flag) },
            "OracleException",
            _ => "ORA-00932"
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TA3",
            TranslationSlice,
            null,
            AdoSqlServer,
            cell => ComparesInDatabase(cell) && ReadsLegacyWithPrecise(cell),
            (_, condition, row) => condition(ReadsLegacyExactly(row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TA3（EF Core 版）",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell => ComparesInDatabase(cell) && ReadsLegacyWithPrecise(cell),
            (_, condition, row) => condition(ReadsLegacyExactly(row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TA4",
            TranslationSlice,
            null,
            AdoSqlServer,
            cell => ComparesInDatabase(cell) && OrdersGuid(cell),
            ComparesGuidAsSqlServer
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TA4（EF Core 版）",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell => ComparesInDatabase(cell) && OrdersGuid(cell),
            ComparesGuidAsSqlServer
        ),
        ConditionRewriteDeclarations.Wrong(
            "7FA4（掛けた整数の列。EF.Parameter を書かない一覧でも起きる）",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell.Rule?.Id is "column-scaled" or "list-scaled" or "list-ef-parameter-scaled"
                && cell.Site!.Column.IsInteger
                && !OverflowsDecimal(cell),
            ComparesScaledToSixDigits
        ),
        Answers(
            "7FA4（掛けた整数の列の射影）",
            cell =>
                cell is { Use: RewriteUse.ProjectKey, Rule.Id: "column-scaled" }
                && cell.Site!.Column.IsInteger
                && !OverflowsDecimal(cell),
            (_, row, value) =>
                value(row) is decimal computed
                    ? decimal.Round(computed, 6, MidpointRounding.AwayFromZero)
                    : null
        ),
        new(
            "7FA5",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                cell is { Use: RewriteUse.ProjectKey, Rule.Id: "column-divided-constant" }
                && cell.Site!.Column.Underlying == typeof(long),
            nameof(OverflowException),
            _ => "Conversion overflows"
        ),
        Answers(
            "7FA6（射影）",
            cell =>
                cell
                    is {
                        Use: RewriteUse.ProjectKey,
                        Rule.Id: "column-coalesce",
                        Site.Column.Name: nameof(RewriteEntity.LegacyAt)
                    },
            // 列は 1/300 秒の刻みのまま、置き換える値は列が読み戻せる直前の値の 1 ミリ秒後へ動かした値で返る
            (cell, row, value) =>
                row.LegacyAt is null
                    ? ((DateTime)cell.Site!.Other).AddMilliseconds(124)
                    : value(ReadsLegacyExactly(row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "7FB5",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell => cell is { Use: RewriteUse.WhereOneParameter, Rule.Id: "list-with-null" },
            // 列の型を付けずに読むので、列が持てない要素が丸まり、バイナリの要素は base64 の文字列のまま比べる
            (cell, _, row) =>
            {
                var column = cell.Site!.Column;
                var found =
                    column.Property.GetValue(row) is not { } stored
                    || !column.IsBinary && AsColumnValue(column, cell.Site.Value).Equals(stored);

                return found == (cell.Site.Operation == ExpressionType.Equal);
            }
        ),
        ConditionRewriteDeclarations.Wrong(
            "7FA6",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell
                    is {
                        Rule.Id: "column-coalesce",
                        Site.Column.Name: nameof(RewriteEntity.LegacyAt)
                    },
            (_, condition, row) => condition(ReadsLegacyBelow(row))
        ),
        ConditionRewriteDeclarations.Wrong(
            "7FA7",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && (
                    cell.Rule?.Id == "list-ef-parameter-scaled"
                    || cell is { Use: RewriteUse.WhereOneParameter, Rule.Id: "list-scaled" }
                )
                && cell.Site!.Column.Underlying == typeof(decimal),
            // 計算した列と比べる一覧から、列の小数の桁に収まらない要素が落ち、残る要素が無い
            (cell, _, _) => cell.Site!.Operation == ExpressionType.NotEqual
        ),
        ConditionRewriteDeclarations.Wrong(
            "v3-N1",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell =>
                ComparesInDatabase(cell)
                && cell is { Rule.Id: "list-large" }
                // 1 本のパラメータで送る構成では、要素を列の型でなく書いたままの桁で読む
                && cell.Use != RewriteUse.WhereOneParameter
                && cell.Site!.Column.Name
                    is nameof(RewriteEntity.Price)
                        or nameof(RewriteEntity.Fine)
                        or nameof(RewriteEntity.SmallAt),
            (cell, _, row) => InList(cell, row, ConditionRewriteRules.LargeListItems(cell.Site!))
        ),
        new(
            UlongOverflow,
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell => (cell.ReadsKey || ComparesInDatabase(cell)) && OverflowsDecimal(cell),
            "SqlException",
            _ => "Arithmetic overflow error converting numeric to data type numeric"
        ),
        new(
            "7TA5（EF Core 版）",
            ModelSlice,
            null,
            EfCoreSqlServer,
            cell => (cell.ReadsKey || ComparesInDatabase(cell)) && ReadsCharAsNumber(cell),
            "SqlException",
            cell => $"Error converting data type nvarchar to {SqlNumberOf(cell)}"
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TB2",
            TranslationSlice,
            null,
            AdoSqlServer,
            cell => ComparesInDatabase(cell) && cell.Rule?.Id == "column-to-double-from-float",
            ComparesAsReal
        ),
        ConditionRewriteDeclarations.Wrong(
            "7TB3",
            TranslationSlice,
            null,
            AdoSqlServer,
            cell => ComparesInDatabase(cell) && cell.Rule?.Id == "mix-column-pair-double",
            ComparesPairAsIntegers
        ),
        ConditionRewriteDeclarations.Wrong(
            "mysql-integer-pair-to-double",
            null,
            $"MySQL の EF Core 版は、整数の列を実数と比べるときに列を丸めない（{Docs}）",
            MySql,
            cell => !cell.ReadsKey && cell.Rule?.Id == "mix-column-pair-double",
            ComparesPairAsIntegers
        ),
    ];

    /// <summary>文字列の等値が、大文字と小文字を同じとみなす実装先か</summary>
    /// <param name="target">実装先</param>
    public static bool FoldsCase(RuntimeTarget? target) =>
        target
            is RuntimeTarget.AdoSqlServer
                or RuntimeTarget.EfCoreSqlServer
                or RuntimeTarget.EfCoreMySql;

    /// <summary>大文字と小文字を同じとみなす照合順序での行（比べる値と同じ綴りへそろえる）</summary>
    /// <param name="cell">組</param>
    /// <param name="row">行</param>
    /// <remarks>比べる値は文字列なら小文字だけなので、列の側を小文字にすればよい。char の列だけは大文字の値も持つので、値の綴りへそろえる。</remarks>
    public static RewriteEntity Folded(RewriteCell cell, RewriteEntity row)
    {
        var folded = row;

        foreach (
            var column in (string[])
                [nameof(RewriteEntity.Name), nameof(RewriteEntity.Ansi), nameof(RewriteEntity.Code)]
        )
        {
            folded = ConditionRewriteEfCoreDeclarations.With(
                folded,
                column,
                (
                    (string?)ConditionRewriteTable.Get(column).Property.GetValue(row)
                )?.ToLowerInvariant()
            );
        }

        if (
            cell.Site is { Column.Name: nameof(RewriteEntity.Mark) } site
            && ReadOrFallback(cell, row.Mark) is char mark
        )
        {
            var same = new[] { site.Value, site.Other }
                .Cast<char>()
                .Where(value => char.ToLowerInvariant(value) == char.ToLowerInvariant(mark))
                .ToList();

            if (same.Count > 0)
            {
                folded = ConditionRewriteEfCoreDeclarations.With(
                    folded,
                    nameof(RewriteEntity.Mark),
                    same[0]
                );
            }
        }

        return folded;
    }

    /// <summary>条件の比較を DB が行う組か（訳す前に断る組・読んだ行から C# で計算する組を除く）</summary>
    private static bool ComparesInDatabase(RewriteCell cell) =>
        !cell.ReadsKey
        && (
            cell.Target == RuntimeTarget.AdoSqlServer
                ? cell.Filters
                    && !ConditionRewriteRefusals.RefusesRule(cell)
                    && !ConditionRewriteKnownFailures.RefusesExpressionList(cell)
                    && cell.Source?.Id != "source-user-static-contains"
                : !ConditionRewriteEfCoreDeclarations.IsUntranslatable(cell)
                    && !WritesBrokenUnion(cell)
                    && !(
                        cell.Target is { } target
                        && WithoutListParameter.Contains(target)
                        && RefusesListParameter(cell)
                    )
        );

    /// <summary>1 本のパラメータで送れずに断る組か</summary>
    private static bool RefusesListParameter(RewriteCell cell) =>
        RefusesMarkedList(cell) || RefusesMarkedProjection(cell) || RefusesWidenedQuantifier(cell);

    /// <summary>EF.Parameter で包んだ一覧の Contains の射影を、読んだ行から C# で計算しようとして断る組か</summary>
    private static bool RefusesMarkedProjection(RewriteCell cell) =>
        cell
            is {
                Use: RewriteUse.Project,
                Rule.Id: "list-ef-parameter" or "list-ef-parameter-scaled"
            }
        && !RefusesMarkedList(cell)
        // Oracle は、C# で計算するために列を読む SQL の変換で先に断る
        && !(
            cell.Target == RuntimeTarget.EfCoreOracle
            && (ReadsCharAsNumber(cell) || OverflowsDecimal(cell))
        );

    /// <summary>EF.Parameter で包んだ一覧の Contains を断る組か</summary>
    /// <remarks>射影は、MySQL では数の一覧だけを、Oracle ではどの一覧も、訳せたものとして進める（<see cref="RefusesMarkedProjection"/>）。</remarks>
    private static bool RefusesMarkedList(RewriteCell cell) =>
        cell.Rule?.Id switch
        {
            "list-ef-parameter" => cell.Use != RewriteUse.Project
                || cell.Target == RuntimeTarget.EfCoreMySql && !IsPlainNumber(cell.Site!.Column),
            "list-ef-parameter-scaled" => cell.Use != RewriteUse.Project
                || cell.Target == RuntimeTarget.EfCoreMySql,
            _ => false,
        };

    /// <summary>1 本で送る構成で、一覧の Any・All を断る組か（値の側を int へ広げる型だけは、要素ごとのパラメータへ戻せない）</summary>
    private static bool RefusesWidenedQuantifier(RewriteCell cell) =>
        cell is { Use: RewriteUse.WhereOneParameter, Rule.Id: "list-any" or "list-all" }
        && cell.Site!.Column.IsPromoted;

    /// <summary>MySQL のプロバイダが、一覧の Any・All の要素を並べる SQL の構文を誤る組か</summary>
    private static bool WritesBrokenUnion(RewriteCell cell) =>
        cell
            is {
                Target: RuntimeTarget.EfCoreMySql,
                ReadsKey: false,
                Rule.Id: "list-any" or "list-all"
            }
        && cell.Site!.Column.IsPromoted;

    /// <summary>同じ列・演算子・値・実装先の、別の規則か使う場所の組</summary>
    private static RewriteCell Control(RewriteCell cell, string rule, RewriteUse use) =>
        new(ConditionRewriteRules.Get(rule), null, cell.Site, cell.ValueIndex, use, cell.Culture)
        {
            Target = cell.Target,
        };

    private static bool IsPlainNumber(RewriteColumn column) =>
        column.IsInteger
        || column.Underlying == typeof(double)
        || column.Underlying == typeof(float);

    private static bool ReadsLegacyWithPrecise(RewriteCell cell) =>
        cell.Rule?.Id == "mix-column-pair"
        && cell.Site!.Column.Name is nameof(RewriteEntity.LegacyAt) or nameof(RewriteEntity.At);

    /// <summary>datetime の列を、読み戻したミリ秒でなく、保存した 1/300 秒の刻みで読んだ行</summary>
    private static RewriteEntity ReadsLegacyExactly(RewriteEntity row)
    {
        if (row.LegacyAt is not { } legacy)
        {
            return row;
        }

        var inDay = legacy.TimeOfDay.Ticks;
        var steps = decimal.Round(inDay * 300m / TimeSpan.TicksPerSecond);

        return ConditionRewriteEfCoreDeclarations.With(
            row,
            nameof(RewriteEntity.LegacyAt),
            legacy.Date.AddTicks((long)decimal.Round(steps * TimeSpan.TicksPerSecond / 300m))
        );
    }

    /// <summary>datetime の列を、同じミリ秒の値よりわずかに小さく読んだ行（小数秒が 1/300 秒の刻みに乗らない値だけ）</summary>
    private static RewriteEntity ReadsLegacyBelow(RewriteEntity row) =>
        row.LegacyAt is { } legacy && legacy.Millisecond % 10 != 0
            ? ConditionRewriteEfCoreDeclarations.With(
                row,
                nameof(RewriteEntity.LegacyAt),
                legacy.AddTicks(-1)
            )
            : row;

    /// <summary>QuickER 版が、一覧を上限を超える数のパラメータで送る組か</summary>
    private static bool SendsTooManyParameters(RewriteCell cell) =>
        cell is { Target: RuntimeTarget.AdoSqlServer, Rule.Id: "list-large" } && cell.Filters;

    /// <summary>decimal へ広げる規則か</summary>
    private static bool WidensToDecimal(RewriteCell cell) =>
        cell.Rule?.Id
            is "column-to-decimal"
                or "column-to-decimal-value"
                or "column-to-nullable-decimal"
                or "column-scaled"
                or "column-divided"
                or "column-divided-constant"
                or "list-any-wider"
                or "list-all-wider"
                or "list-wider-elements"
                or "list-wider-nullable-elements"
                or "list-scaled"
                or "list-ef-parameter-scaled";

    /// <summary>ulong の 20 桁の値を、整数部が 19 桁の decimal(38,19) へ変換する組か</summary>
    private static bool OverflowsDecimal(RewriteCell cell) =>
        cell.Target is RuntimeTarget.EfCoreSqlServer or RuntimeTarget.EfCoreOracle
        && WidensToDecimal(cell)
        && cell.Site!.Column.Underlying == typeof(ulong);

    /// <summary>文字列で保存した char の列を、数へ変換する組か</summary>
    private static bool ReadsCharAsNumber(RewriteCell cell) =>
        ConditionRewriteDeclarations.EfCoreTargets.Any(target => target == cell.Target)
        && cell.Target != RuntimeTarget.EfCoreSqlite
        && cell.Site?.Column.Underlying == typeof(char)
        && (
            WidensToDecimal(cell)
            || cell.Rule!.Id.StartsWith("column-to-float", StringComparison.Ordinal)
            || cell.Rule.Id.StartsWith("column-to-double", StringComparison.Ordinal)
            || cell.Rule.Id.StartsWith("column-to-long", StringComparison.Ordinal)
        );

    /// <summary>列の値を計算した結果を、並びのキーか射影で読む規則か</summary>
    private static bool ComputesColumn(RewriteCell cell) =>
        cell.Rule?.Id == "column-scaled" || DividesColumn(cell);

    private static bool DividesColumn(RewriteCell cell) =>
        cell.Rule?.Id is "column-divided" or "column-divided-constant";

    /// <summary>PostgreSQL の numeric の商（有効数字が 16 桁になるまでの小数だけを持つ）</summary>
    /// <remarks>numeric は 4 桁ずつの組で持つので、商の整数部の組の数で小数の桁が決まる。定数の割る数は <c>7.0</c> と書くので、小数を 1 桁は持つ。</remarks>
    private static object? AsPostgreSqlQuotient(RewriteCell cell, RewriteEntity row, object? value)
    {
        if (value is not decimal quotient || quotient == 0)
        {
            return value;
        }

        var stored = Math.Abs(
            Convert.ToDecimal(
                cell.Site!.Column.Property.GetValue(row),
                CultureInfo.InvariantCulture
            )
        );
        var weight = 0;

        while (stored >= 10_000)
        {
            stored = decimal.Floor(stored / 10_000);
            weight++;
        }

        var isConstant = cell.Rule!.Id == "column-divided-constant";
        weight -= stored <= (isConstant ? 7 : 4) ? 1 : 0;
        var scale = Math.Max(16 - 4 * weight, isConstant ? 1 : 0);

        return decimal.Round(quotient, Math.Min(scale, 28), MidpointRounding.AwayFromZero);
    }

    /// <summary>パラメータで送った値を、保存先の型の桁へ落とした値</summary>
    private static object? AsSentValue(RewriteCell cell, object? value) =>
        value switch
        {
            decimal number when IsMoney(cell) && cell.Target == RuntimeTarget.EfCorePostgreSql =>
                ToMoney(number),
            DateTime time => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond)),
            DateTimeOffset time => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond)),
            TimeSpan time => TimeSpan.FromTicks(
                time.Ticks - time.Ticks % TimeSpan.TicksPerMicrosecond
            ),
            _ => value,
        };

    /// <summary>MySQL が ?? の結果を列と違う型（整数は bigint、時刻は文字列）で返し、ドライバーが列の型として読めない射影の組か</summary>
    private static bool MisreadsCoalesce(RewriteCell cell) =>
        cell
            is {
                Target: RuntimeTarget.EfCoreMySql,
                Use: RewriteUse.ProjectKey,
                Rule.Id: "column-coalesce",
                Site.Column.Name: nameof(RewriteEntity.ByteA)
                    or nameof(RewriteEntity.SbyteA)
                    or nameof(RewriteEntity.Clock)
            };

    private static bool IsClock(RewriteCell cell) =>
        cell.Site?.Column.Name == nameof(RewriteEntity.Clock);

    /// <summary>整数の列を実数へ変換して比べる組か</summary>
    private static bool ComparesIntegerWithFloating(RewriteCell cell) =>
        !cell.ReadsKey
        && cell.Site?.Column.IsInteger == true
        && (
            cell.Rule!.Id.StartsWith("column-to-float", StringComparison.Ordinal)
            || cell.Rule.Id.StartsWith("column-to-double", StringComparison.Ordinal)
        );

    /// <summary>float のまま送る値が、最短の桁の文字列にすると別の値になる組か</summary>
    private static bool ShortensSingle(RewriteCell cell) =>
        cell.Rule!.Id is "column-to-float" or "column-to-float-value"
        && ShortestOf(cell)
            != (decimal)new System.Numerics.BigInteger(Convert.ToSingle(cell.Site!.Value));

    /// <summary>float の値を、最短の桁の文字列にして読み直した値</summary>
    private static decimal ShortestOf(RewriteCell cell) =>
        decimal.Parse(
            Convert.ToSingle(cell.Site!.Value).ToString("R", CultureInfo.InvariantCulture),
            NumberStyles.Float,
            CultureInfo.InvariantCulture
        );

    /// <summary>TimeSpan の列と値を、MySQL の文字列の表記どうしで比べた答え</summary>
    /// <remarks>列の値は <c>10:00:00.000000</c>、パラメータの値は日の付いた <c>0 10:00:00.000000</c> になる。</remarks>
    private static bool ComparesClockAsText(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        static string Text(object time) =>
            ((TimeSpan)time).ToString(@"hh\:mm\:ss\.ffffff", CultureInfo.InvariantCulture);

        var site = cell.Site!;
        var stored = row.Clock is { } clock ? Text(clock) : "0 " + Text(site.Other);

        return Holds(site.Operation, string.CompareOrdinal(stored, "0 " + Text(site.Value)));
    }

    private static bool IsMoney(RewriteCell cell) =>
        cell.Site?.Column.Name == nameof(RewriteEntity.Cash);

    /// <summary>money の列を計算するか、decimal の列と比べる組か</summary>
    private static bool ComputesMoney(RewriteCell cell) =>
        IsMoney(cell)
        && cell.Rule!.Id
            is "column-scaled"
                or "column-divided"
                or "column-divided-constant"
                or "list-scaled"
                or "list-ef-parameter-scaled"
                or "mix-column-pair";

    /// <summary>比べる値を小数 2 桁へ丸めて比べた答え</summary>
    private static bool ComparesAsMoney(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    ) =>
        cell.Rule!.Id == "list-large"
            ? InList(
                cell,
                row,
                ConditionRewriteRules
                    .LargeListItems(cell.Site!)
                    .Cast<decimal>()
                    .Select(item => (object)ToMoney(item))
            )
            : condition(AsMoney(cell, row));

    /// <summary>money の列の値を、丸めると同じになる比べる値へ置き直した行（PostgreSQL の money の列の組でなければ、行のまま）</summary>
    /// <param name="cell">組</param>
    /// <param name="row">行</param>
    public static RewriteEntity AsMoney(RewriteCell cell, RewriteEntity row)
    {
        if (cell.Target != RuntimeTarget.EfCorePostgreSql || !IsMoney(cell))
        {
            return row;
        }

        var same = new[] { cell.Site!.Value, cell.Site.Other }.FirstOrDefault(value =>
            row.Cash == ToMoney((decimal)value)
        );

        return same is null
            ? row
            : ConditionRewriteEfCoreDeclarations.With(row, nameof(RewriteEntity.Cash), same);
    }

    /// <summary>PostgreSQL の money が持つ値（小数 2 桁）</summary>
    private static decimal ToMoney(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>char の列を変換する PostgreSQL の型の名前</summary>
    private static string PostgreSqlNumberOf(RewriteCell cell) =>
        SqlNumberOf(cell) is "float" ? "double precision" : SqlNumberOf(cell);

    private static string SqlNumberOf(RewriteCell cell) =>
        cell.Rule!.Id switch
        {
            var id when id.StartsWith("column-to-float", StringComparison.Ordinal) => "real",
            var id when id.StartsWith("column-to-double", StringComparison.Ordinal) => "float",
            var id when id.StartsWith("column-to-long", StringComparison.Ordinal) => "bigint",
            _ => "numeric",
        };

    /// <summary>decimal(38,19) どうしの積の小数が 6 桁へ丸まる計算で比べた答え</summary>
    private static bool ComparesScaledToSixDigits(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        const decimal Factor = 1.2345678m;
        var site = cell.Site!;

        if (site.Column.Property.GetValue(row) is not { } stored)
        {
            return condition(row);
        }

        var scaled = decimal.Round(
            Convert.ToDecimal(stored, CultureInfo.InvariantCulture) * Factor,
            6,
            MidpointRounding.AwayFromZero
        );
        var value = Convert.ToDecimal(site.Value, CultureInfo.InvariantCulture) * Factor;
        var other = Convert.ToDecimal(site.Other, CultureInfo.InvariantCulture) * Factor;

        return cell.Rule!.Id == "column-scaled"
            ? Holds(site.Operation, scaled.CompareTo(value))
            : (scaled == value || scaled == other) == (site.Operation == ExpressionType.Equal);
    }

    /// <summary>末尾の 0x00 だけが違う値を、比べる値と同じ値へそろえた行</summary>
    /// <param name="cell">組</param>
    /// <param name="row">行</param>
    public static RewriteEntity IgnoresTrailingZeros(RewriteCell cell, RewriteEntity row)
    {
        var same = new[] { cell.Site!.Value, cell.Site.Other }
            .Cast<byte[]>()
            .FirstOrDefault(value =>
                row.Bin is { } bin
                && bin.AsSpan().TrimEnd((byte)0).SequenceEqual(value.AsSpan().TrimEnd((byte)0))
            );

        return same is null
            ? row
            : ConditionRewriteEfCoreDeclarations.With(row, nameof(RewriteEntity.Bin), same);
    }

    /// <summary>列の値を、送った値とそのまま比べた答え（NULL の行は、等しくない条件にだけ当たる）</summary>
    private static bool ComparesTo(RewriteCell cell, RewriteEntity row, object value) =>
        cell.Site!.Column.Property.GetValue(row) is { } stored
            ? Holds(cell.Site.Operation, Comparer<object>.Default.Compare(stored, value))
            : cell.Site.Operation == ExpressionType.NotEqual;

    /// <summary>列の値が、列の型へ丸めた一覧の要素のどれかと等しいかで比べた答え</summary>
    private static bool InList(RewriteCell cell, RewriteEntity row, IEnumerable<object?> items)
    {
        var column = cell.Site!.Column;
        var stored = column.Property.GetValue(row);
        var found =
            stored is not null
            && items.OfType<object>().Any(item => AsColumnValue(column, item).Equals(stored));

        return found == (cell.Site.Operation == ExpressionType.Equal);
    }

    /// <summary>日時の値を丸めて持つ列（date と smalldatetime）の組か</summary>
    private static bool IsDayOrSmallAt(RewriteCell cell) =>
        cell.Site!.Column.Name is nameof(RewriteEntity.Day) or nameof(RewriteEntity.SmallAt);

    /// <summary>SQL Server が列の型へ変換した値</summary>
    private static object AsColumnValue(RewriteColumn column, object value) =>
        (column.Name, value) switch
        {
            (nameof(RewriteEntity.Day), DateTime time) => time.Date,
            (nameof(RewriteEntity.SmallAt), DateTime time) => new DateTime(
                (time.Ticks + TimeSpan.TicksPerMinute / 2)
                    / TimeSpan.TicksPerMinute
                    * TimeSpan.TicksPerMinute
            ),
            (nameof(RewriteEntity.Price), decimal number) => decimal.Round(
                number,
                2,
                MidpointRounding.AwayFromZero
            ),
            (nameof(RewriteEntity.Fine), decimal number) => decimal.Round(
                number,
                4,
                MidpointRounding.AwayFromZero
            ),
            _ => value,
        };

    /// <summary>decimal の列の小数の桁の数（money は 4）</summary>
    private static byte ScaleOf(RewriteColumn column) =>
        column.Name == nameof(RewriteEntity.Price) ? (byte)2 : (byte)4;

    /// <summary>射影で読む値が違う組の宣言（SQL Server の EF Core 版の既知の失敗）</summary>
    /// <param name="id">指摘の番号</param>
    /// <param name="cells">当たる組</param>
    /// <param name="read">組・行・C# の計算から値を決める関数</param>
    private static RewriteDeclaration Answers(
        string id,
        Func<RewriteCell, bool> cells,
        Func<RewriteCell, RewriteEntity, Func<RewriteEntity, object?>, object?> read
    ) => Answers(id, ModelSlice, null, EfCoreSqlServer, cells, read);

    /// <summary>射影で読む値が違う組の宣言（候補のうち、予測が C# の答えと違う組だけに当たる）</summary>
    /// <param name="id">宣言の名前</param>
    /// <param name="fixedIn">直す区切り</param>
    /// <param name="reason">割り切りの理由</param>
    /// <param name="targets">実装先</param>
    /// <param name="candidates">候補の組</param>
    /// <param name="read">組・行・C# の計算から値を決める関数</param>
    private static RewriteDeclaration Answers(
        string id,
        string? fixedIn,
        string? reason,
        IReadOnlyList<RuntimeTarget> targets,
        Func<RewriteCell, bool> candidates,
        Func<RewriteCell, RewriteEntity, Func<RewriteEntity, object?>, object?> read
    )
    {
        return new(
            id,
            fixedIn,
            reason,
            targets,
            cell => candidates(cell) && Read(cell) != RewriteCondition.Of(cell).ProjectedValues(),
            ConditionRewriteDeclarations.WrongAnswer,
            cell => $"答え [{Read(cell)}]"
        );

        string Read(RewriteCell cell) =>
            RewriteCondition.Of(cell).ProjectedValues((row, value) => read(cell, row, value));
    }

    private static bool Holds(ExpressionType operation, int order) =>
        operation switch
        {
            ExpressionType.Equal => order == 0,
            ExpressionType.NotEqual => order != 0,
            ExpressionType.LessThan => order < 0,
            _ => order >= 0,
        };

    private static bool OrdersGuid(RewriteCell cell) =>
        cell.Site is { IsEquality: false } site && site.Column.Underlying == typeof(Guid);

    /// <summary>列の値（NULL の行は、?? の規則なら置き換える値）</summary>
    private static object? ReadOrFallback(RewriteCell cell, object? stored) =>
        stored ?? (cell.Rule?.Id == "column-coalesce" ? cell.Site!.Other : null);

    /// <summary>uniqueidentifier の大小（後ろのバイトから比べる）で比べた答え</summary>
    /// <remarks>列の値を、比べる値より小さい・同じ・大きい値のどれかへ置き直し、条件は C# で当てる。</remarks>
    private static bool ComparesGuidAsSqlServer(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        var value = (Guid)cell.Site!.Value;

        if (ReadOrFallback(cell, row.Uid) is not Guid uid)
        {
            return condition(row);
        }

        var order = new SqlGuid(uid).CompareTo(new SqlGuid(value));

        return condition(
            ConditionRewriteEfCoreDeclarations.With(
                row,
                nameof(RewriteEntity.Uid),
                order < 0 ? Guid.Empty
                    : order > 0 ? Guid.AllBitsSet
                    : value
            )
        );
    }

    /// <summary>float で送った値に合わせて、DB が列の側を単精度へ丸めて比べた答え</summary>
    private static bool ComparesAsReal(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        var site = cell.Site!;

        if (site.Column.Property.GetValue(row) is not { } stored || !site.Column.IsInteger)
        {
            return condition(row);
        }

        var order = Convert.ToSingle(stored).CompareTo(Convert.ToSingle(site.Value));

        return Holds(site.Operation, order);
    }

    /// <summary>両方の列の変換を落とし、整数のまま比べた答え</summary>
    private static bool ComparesPairAsIntegers(
        RewriteCell cell,
        Func<RewriteEntity, bool> condition,
        RewriteEntity row
    )
    {
        var site = cell.Site!;
        var left = site.Column.Property.GetValue(row);
        var right = ConditionRewriteTable.Get(site.Column.Partner!).Property.GetValue(row);

        if (left is null || right is null || !site.Column.IsInteger)
        {
            return condition(row);
        }

        var order = Convert.ToDecimal(left).CompareTo(Convert.ToDecimal(right));

        return site.Operation switch
        {
            ExpressionType.Equal => order == 0,
            ExpressionType.NotEqual => order != 0,
            ExpressionType.LessThan => order < 0,
            _ => order >= 0,
        };
    }
}
