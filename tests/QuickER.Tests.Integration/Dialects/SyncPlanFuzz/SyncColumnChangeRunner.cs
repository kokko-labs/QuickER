using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MySqlConnector;
using Oracle.ManagedDataAccess.Client;
using QuickER.Dialects;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>
/// 列の変更の総当たりの行を流す：同期計画の総当たりのランナー（汎用の表明）に、既定値・選択肢・ほかの属性・断られ方の表明を足す
/// </summary>
/// <remarks>
/// <para>
/// 既定値は、既定値だけの行を同期の前と後に入れて、同じ読み方で読んだ値を行の期待と比べる。カタログの文字は比べる材料にしない
/// （カタログは表せない文字を <c>?</c> に変えて返すので、化けた値どうしが等しく見える）。
/// </para>
/// <para>
/// 値の書き方：文字の列は文字のまま、バイト列・ビット列は 16 進、日時と数は方言の書式を固定した文字。NULL は
/// <see cref="NullValue"/>、既定値が無くて行を入れられない列は <see cref="RequiredValue"/>、今の時刻は小数秒の桁を付けた
/// <see cref="Now"/>。
/// </para>
/// </remarks>
internal static partial class SyncColumnChangeRunner
{
    /// <summary>既定値だけの行の列が NULL</summary>
    public const string NullValue = "<null>";

    /// <summary>既定値が無く、列を省いた行を DB が断る</summary>
    public const string RequiredValue = "<required>";

    /// <summary>違反の文の頭：既定値の値</summary>
    public const string DefaultPrefix = "column change default:";

    /// <summary>違反の文の頭：enum・set の選択肢</summary>
    public const string MemberPrefix = "column change member:";

    /// <summary>違反の文の頭：変えていない属性</summary>
    public const string AttributePrefix = "column change attribute:";

    /// <summary>違反の文の頭：行の値</summary>
    public const string ValuePrefix = "column change row value:";

    /// <summary>違反の文の頭：同期の結果（入る・外れる・断られる）</summary>
    public const string OutcomePrefix = "column change outcome:";

    /// <summary>今の時刻の既定値の書き方（<paramref name="digits"/>＝小数秒の桁）</summary>
    public static string Now(int digits) =>
        string.Create(CultureInfo.InvariantCulture, $"<now:{digits}>");

    /// <summary>既定値だけの行の主キー</summary>
    private const int ProbeId = 900;

    /// <summary>MySQL のカタログの項目（列ごと）</summary>
    private static readonly string[] MySqlFields =
    [
        "ORDINAL_POSITION",
        "COLUMN_DEFAULT",
        "IS_NULLABLE",
        "DATA_TYPE",
        "CHARACTER_MAXIMUM_LENGTH",
        "NUMERIC_PRECISION",
        "NUMERIC_SCALE",
        "DATETIME_PRECISION",
        "CHARACTER_SET_NAME",
        "COLLATION_NAME",
        "COLUMN_TYPE",
        "COLUMN_KEY",
        "EXTRA",
        "GENERATION_EXPRESSION",
        "SRS_ID",
        "COLUMN_COMMENT",
    ];

    /// <summary>Oracle のカタログの項目（列ごと。COMMENTS は説明の表から読む）</summary>
    private static readonly string[] OracleFields =
    [
        "COLUMN_ID",
        "DATA_DEFAULT",
        "NULLABLE",
        "DATA_TYPE",
        "DATA_LENGTH",
        "DATA_PRECISION",
        "DATA_SCALE",
        "CHAR_LENGTH",
        "CHAR_USED",
        "CHARACTER_SET_NAME",
        "COMMENTS",
    ];

    /// <summary>行を 1 つ流して、結果を返す（表明の違反は結果の <see cref="FuzzSeedOutcome.Violations"/>）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="row">行</param>
    /// <param name="ct">取り消し</param>
    public static Task<FuzzSeedOutcome> RunAsync(
        SyncPlanFuzzDialect dialect,
        SyncColumnChangeRow row,
        CancellationToken ct
    ) =>
        SyncPlanFuzzRunner.RunGuardedAsync(
            dialect.Name,
            0,
            () => RunRowAsync(dialect, row, ct),
            row.Id
        );

    private static async Task<FuzzSeedOutcome> RunRowAsync(
        SyncPlanFuzzDialect dialect,
        SyncColumnChangeRow row,
        CancellationToken ct
    )
    {
        ColumnState? before = null;
        var testCase = new SyncColumnChangeCase(row, dialect)
        {
            OnImported = async token =>
                before = await ReadStateAsync(dialect, row, row.From, token).ConfigureAwait(false),
        };
        var outcome = await SyncPlanFuzzRunner
            .RunCaseAsync(
                dialect,
                testCase,
                new FuzzSeedOutcome
                {
                    Seed = 0,
                    Dialect = dialect.Name,
                    ScenarioId = row.Id,
                },
                ct
            )
            .ConfigureAwait(false);

        // 計画を作れなかった・DB まで流れなかった行は、理由が違反に入っている
        if (before is null || outcome.Plan is null)
        {
            return outcome;
        }

        // 同期の前の表の作り方の誤りを先に見せる（行の期待が、DB の本当の既定値と合っているか）
        var expectedBefore = row.DefaultValueBefore ?? row.DefaultValue;

        if (row.Change != ColumnChange.Add && before.Default != expectedBefore)
        {
            outcome.Violations.Add(
                $"{DefaultPrefix} before the sync expected {expectedBefore}, got {before.Default}"
            );
        }

        // 型と一緒に既定値の書き方が変わる行は、既定値の値（下の表明）で比べ、汎用の表明の式の比べ方を使わない
        if (row.AlsoChanges.Contains("COLUMN_DEFAULT"))
        {
            outcome.Violations.RemoveAll(violation =>
                violation.StartsWith(
                    $"{SyncPlanFuzzRunner.ColumnDefaultChangedPrefix} {SyncColumnChangeCase.Table}.{SyncColumnChangeCase.Column} ",
                    StringComparison.Ordinal
                )
            );
        }

        outcome.Violations.AddRange(OutcomeProblems(row, outcome));

        var after = await ReadStateAsync(
                dialect,
                row,
                outcome.Committed ? row.TypeAfter : row.From,
                ct
            )
            .ConfigureAwait(false);

        if (outcome.Committed && after.Default != row.DefaultValue)
        {
            outcome.Violations.Add(
                $"{DefaultPrefix} expected {row.DefaultValue}, got {after.Default}"
            );
        }

        if (outcome.Committed)
        {
            foreach (var member in row.Members)
            {
                var stored = after.Members.GetValueOrDefault(member);

                if (stored != member)
                {
                    outcome.Violations.Add(
                        $"{MemberPrefix} {member} is no longer accepted: {stored}"
                    );
                }
            }
        }

        outcome.Violations.AddRange(AttributeProblems(dialect.Name, row, outcome, before, after));

        // 型を変えない行と、入らなかった変更の行では、行の値がそのまま残る
        if (row.TypeAfter == row.From && !before.Rows.SequenceEqual(after.Rows))
        {
            outcome.Violations.Add(
                $"{ValuePrefix} {string.Join(", ", before.Rows)} -> {string.Join(", ", after.Rows)}"
            );
        }

        return outcome;
    }

    /// <summary>同期の結果が、行の期待（入る・外れる・断られる）と違うところ</summary>
    private static IEnumerable<string> OutcomeProblems(
        SyncColumnChangeRow row,
        FuzzSeedOutcome outcome
    )
    {
        var excluded = outcome.Plan!.ExcludedItems.Any(item =>
            string.Equals(
                item.ColumnName,
                SyncColumnChangeCase.Column,
                StringComparison.OrdinalIgnoreCase
            )
            || (
                item.ColumnName is null
                && string.Equals(
                    item.TableName,
                    SyncColumnChangeCase.Table,
                    StringComparison.OrdinalIgnoreCase
                )
            )
        );

        if (excluded != (row.Outcome == ColumnOutcome.Withheld))
        {
            yield return $"{OutcomePrefix} the plan {(excluded ? "withheld" : "kept")} the change, expected {row.Outcome}";
        }

        if (outcome.Committed == (row.Outcome == ColumnOutcome.Refused))
        {
            yield return $"{OutcomePrefix} expected {row.Outcome}, got {(outcome.Committed ? "committed" : outcome.Error)}";
        }
        else if (
            row.Error is { } error
            && outcome.Error?.Contains(error, StringComparison.Ordinal) != true
        )
        {
            yield return $"{OutcomePrefix} expected the error to contain \"{error}\", got {outcome.Error}";
        }
    }

    /// <summary>カタログの項目のうち、変えたと書いていないのに変わったもの</summary>
    private static IEnumerable<string> AttributeProblems(
        string dialect,
        SyncColumnChangeRow row,
        FuzzSeedOutcome outcome,
        ColumnState before,
        ColumnState after
    )
    {
        var applied = outcome.Committed && row.Outcome == ColumnOutcome.Applied;
        var changed = applied ? ChangedFields(dialect, row).ToHashSet(StringComparer.Ordinal) : [];

        foreach (var (key, value) in before.Catalog)
        {
            var (column, field) = key;

            // 列順の行は、動かした列の後ろの列の番号も変わる
            var allowed =
                changed.Contains(field)
                && (column == SyncColumnChangeCase.Column || row.Change == ColumnChange.Reorder);
            var now = after.Catalog.GetValueOrDefault(key);

            if (!allowed && now != value)
            {
                yield return $"{AttributePrefix} {column}.{field} {value ?? "NULL"} -> {now ?? "NULL"}";
            }
        }
    }

    /// <summary>変え方が変えるカタログの項目（<see cref="SyncColumnChangeRow.AlsoChanges"/> を足す）</summary>
    private static IEnumerable<string> ChangedFields(string dialect, SyncColumnChangeRow row)
    {
        var oracle = dialect == DialectNames.Oracle;
        string[] fields = row.Change switch
        {
            ColumnChange.Describe => [oracle ? "COMMENTS" : "COLUMN_COMMENT"],
            ColumnChange.Reorder => ["ORDINAL_POSITION"],
            ColumnChange.Nullability => [oracle ? "NULLABLE" : "IS_NULLABLE"],
            ColumnChange.Add => [],
            _ when oracle =>
            [
                "DATA_TYPE",
                "DATA_LENGTH",
                "DATA_PRECISION",
                "DATA_SCALE",
                "CHAR_LENGTH",
                "CHAR_USED",
            ],
            _ =>
            [
                "DATA_TYPE",
                "CHARACTER_MAXIMUM_LENGTH",
                "NUMERIC_PRECISION",
                "NUMERIC_SCALE",
                "DATETIME_PRECISION",
                "COLUMN_TYPE",
            ],
        };

        return fields.Concat(row.AlsoChanges);
    }

    /// <summary>調べる表の状態（同期の前と後に同じ読み方で読む）</summary>
    /// <param name="Default">既定値だけの行の列の値</param>
    /// <param name="Members">選択肢ごとに、入れて読んだ値（入らなければエラーの文）</param>
    /// <param name="Rows">行の値（主キーの順）</param>
    /// <param name="Catalog">列とカタログの項目ごとの値</param>
    private sealed record ColumnState(
        string Default,
        IReadOnlyDictionary<string, string> Members,
        IReadOnlyList<string> Rows,
        IReadOnlyDictionary<(string Column, string Field), string?> Catalog
    );

    /// <summary>状態を読む（入れた行は読んだ後に消す）</summary>
    /// <param name="dialect">方言</param>
    /// <param name="row">行</param>
    /// <param name="type">今の列の型（列が無ければ空）</param>
    /// <param name="ct">取り消し</param>
    private static async Task<ColumnState> ReadStateAsync(
        SyncPlanFuzzDialect dialect,
        SyncColumnChangeRow row,
        string type,
        CancellationToken ct
    )
    {
        await using var connection = dialect.CreateQueryConnection();
        await connection.OpenAsync(ct).ConfigureAwait(false);
        var catalog = await ReadCatalogAsync(dialect.Name, connection, ct).ConfigureAwait(false);

        // 列を足す前と、足せなかった後は列が無い
        if (type.Length == 0)
        {
            return new ColumnState(
                NullValue,
                new Dictionary<string, string>(StringComparer.Ordinal),
                [],
                catalog
            );
        }

        var q = dialect.Quote;
        var table = q(SyncColumnChangeCase.Table);
        var column = q(SyncColumnChangeCase.Column);
        var read = ReadExpression(dialect.Name, type, column);
        var rows = new List<string>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT {read} FROM {table} ORDER BY {q("id")}";
            await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                rows.Add(reader.IsDBNull(0) ? NullValue : Text(reader.GetValue(0)));
            }
        }

        var isNow = row.Default is ColumnDefault.CurrentTime or ColumnDefault.CurrentTimeOnUpdate;
        var probe = await ProbeAsync(
                $"INSERT INTO {table} ({q("id")}) VALUES ({ProbeId.ToString(CultureInfo.InvariantCulture)})",
                isNow
            )
            .ConfigureAwait(false);

        // 更新のたびに今の時刻を入れる指定も、同期の前と後で同じに働く
        if (row.Default == ColumnDefault.CurrentTimeOnUpdate)
        {
            await RunAsync(
                    $"INSERT INTO {table} ({q("id")}, {column}) VALUES ({ProbeId.ToString(CultureInfo.InvariantCulture)}, '2001-02-03 04:05:06')"
                )
                .ConfigureAwait(false);
            var updated = await ProbeAsync(
                    $"UPDATE {table} SET {q("y")} = 1 WHERE {q("id")} = {ProbeId.ToString(CultureInfo.InvariantCulture)}",
                    isNow
                )
                .ConfigureAwait(false);

            if (updated != probe)
            {
                probe = $"{probe} on update {updated}";
            }
        }

        var members = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var member in row.Members)
        {
            members[member] = await ProbeAsync(
                    $"INSERT INTO {table} ({q("id")}, {column}) VALUES ({ProbeId.ToString(CultureInfo.InvariantCulture)}, {dialect.StringLiteral(member)})",
                    isNow: false
                )
                .ConfigureAwait(false);
        }

        return new ColumnState(probe, members, rows, catalog);

        // 文を流して行の列を読み、行を消す
        async Task<string> ProbeAsync(string sql, bool isNow)
        {
            var from = isNow ? await ClockAsync().ConfigureAwait(false) : default;

            try
            {
                await RunAsync(sql).ConfigureAwait(false);
            }
            catch (MySqlException ex) when (ex.Number == 1364)
            {
                return RequiredValue;
            }
            catch (OracleException ex) when (ex.Number == 1400)
            {
                return RequiredValue;
            }
            catch (DbException ex)
            {
                return ex.Message;
            }

            string value;

            await using (var command = connection.CreateCommand())
            {
                command.CommandText =
                    $"SELECT {read} FROM {table} WHERE {q("id")} = {ProbeId.ToString(CultureInfo.InvariantCulture)}";
                var stored = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
                value = stored is null or DBNull ? NullValue : Text(stored);
            }

            await RunAsync(
                    $"DELETE FROM {table} WHERE {q("id")} = {ProbeId.ToString(CultureInfo.InvariantCulture)}"
                )
                .ConfigureAwait(false);

            if (!isNow || !TryParseTime(value, out var time, out var digits))
            {
                return value;
            }

            // 小数秒を落とす列は、入れた時刻より前の値になる
            var to = await ClockAsync().ConfigureAwait(false);
            return time >= from.AddSeconds(-1) && time <= to.AddSeconds(1) ? Now(digits) : value;
        }

        async Task RunAsync(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        async Task<DateTime> ClockAsync()
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                dialect.Name == DialectNames.Oracle
                    ? "SELECT TO_CHAR(SYSTIMESTAMP, 'YYYY-MM-DD HH24:MI:SS.FF6') FROM DUAL"
                    : "SELECT CAST(NOW(6) AS CHAR)";
            var text = Text((await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!);

            return TryParseTime(text, out var time, out _)
                ? time
                : throw new InvalidOperationException($"DB の時計を読めない：{text}");
        }
    }

    /// <summary>日時の文字を時刻と小数秒の桁へ読む</summary>
    private static bool TryParseTime(string text, out DateTime time, out int digits)
    {
        var match = TimePattern().Match(text);
        digits = match.Groups["fraction"].Length;
        time = default;

        return match.Success
            && DateTime.TryParse(
                match.Value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out time
            );
    }

    [GeneratedRegex(
        @"^[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}(\.(?<fraction>[0-9]{1,7}))?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex TimePattern();

    private static string Text(object value) =>
        value switch
        {
            byte[] bytes => Convert.ToHexString(bytes),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
        };

    /// <summary>列の値を、型ごとに決めた書式の文字で読む式</summary>
    private static string ReadExpression(string dialect, string type, string column)
    {
        var name = SyncColumnChangeRows.TypeName(type);

        if (dialect != DialectNames.Oracle)
        {
            return name switch
            {
                "bit"
                or "binary"
                or "varbinary"
                or "tinyblob"
                or "blob"
                or "mediumblob"
                or "longblob" => $"HEX({column})",
                "geometry" or "point" => $"ST_AsText({column})",
                _ => $"CAST({column} AS CHAR CHARACTER SET utf8mb4)",
            };
        }

        return name switch
        {
            "number" or "integer" or "float" or "binary_float" or "binary_double" =>
                $"TO_CHAR({column}, 'TM9', 'NLS_NUMERIC_CHARACTERS=''.,''')",
            "date" => $"TO_CHAR({column}, 'YYYY-MM-DD HH24:MI:SS')",
            "timestamp" => $"TO_CHAR({column}, 'YYYY-MM-DD HH24:MI:SS.FF')",
            "timestamp with time zone" => $"TO_CHAR({column}, 'YYYY-MM-DD HH24:MI:SS.FF TZH:TZM')",
            "timestamp with local time zone" =>
                $"TO_CHAR(SYS_EXTRACT_UTC({column}), 'YYYY-MM-DD HH24:MI:SS.FF')",
            "interval day to second" or "interval year to month" => $"TO_CHAR({column})",
            "raw" => $"RAWTOHEX({column})",
            "blob" => $"RAWTOHEX(DBMS_LOB.SUBSTR({column}, 100, 1))",
            "clob" or "nclob" => $"DBMS_LOB.SUBSTR({column}, 100, 1)",
            _ => column,
        };
    }

    /// <summary>表の列とカタログの項目を全部読む</summary>
    private static async Task<IReadOnlyDictionary<(string, string), string?>> ReadCatalogAsync(
        string dialect,
        DbConnection connection,
        CancellationToken ct
    )
    {
        var oracle = dialect == DialectNames.Oracle;
        var fields = oracle ? OracleFields : MySqlFields;
        await using var command = connection.CreateCommand();

        if (command is OracleCommand oracleCommand)
        {
            // 既定値の列は LONG 型で、長さを決めないと空で返る
            oracleCommand.InitialLONGFetchSize = -1;
        }

        command.CommandText = oracle
            ? "SELECT t.COLUMN_NAME, "
                + string.Join(", ", fields.Select(f => f == "COMMENTS" ? "m.COMMENTS" : $"t.{f}"))
                + " FROM USER_TAB_COLUMNS t JOIN USER_COL_COMMENTS m"
                + " ON m.TABLE_NAME = t.TABLE_NAME AND m.COLUMN_NAME = t.COLUMN_NAME"
                + $" WHERE t.TABLE_NAME = '{SyncColumnChangeCase.Table}'"
            : $"SELECT COLUMN_NAME, {string.Join(", ", fields)} FROM information_schema.COLUMNS"
                + $" WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{SyncColumnChangeCase.Table}'";

        var catalog = new Dictionary<(string, string), string?>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);

        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var column = reader.GetString(0);

            for (var i = 0; i < fields.Length; i++)
            {
                catalog[(column, fields[i])] = reader.IsDBNull(i + 1)
                    ? null
                    : Text(reader.GetValue(i + 1));
            }
        }

        return catalog;
    }
}
