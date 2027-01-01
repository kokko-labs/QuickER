using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>断られた文の種類（文の綴りで見分ける）</summary>
internal enum RefusedStatementKind
{
    /// <summary>外部キーの追加</summary>
    AddForeignKey,

    /// <summary>一意制約の追加</summary>
    AddUniqueConstraint,

    /// <summary>主キーの追加</summary>
    AddPrimaryKey,

    /// <summary>表の作成</summary>
    CreateTable,

    /// <summary>主キーを外す文（MySQL は表の行を全部写し直す）</summary>
    DropPrimaryKey,

    /// <summary>外部キー・一意制約・索引を外す文（名前だけで外す文は、主キーでもここに入る）</summary>
    DropConstraint,

    /// <summary>列の削除</summary>
    DropColumn,

    /// <summary>列の変更</summary>
    AlterColumn,

    /// <summary>列の追加</summary>
    AddColumn,

    /// <summary>どれでもない文</summary>
    Other,
}

/// <summary>DB が文を断った理由の出どころ</summary>
internal enum RefusalSource
{
    /// <summary>ケースが宣言した、既存の行で断られる文（<see cref="FuzzLiveSchema.DataFailures"/>）</summary>
    Declared,

    /// <summary>行の値か長さの上限（<see cref="SyncRefusalReasons.RowAndLimitRefusals"/>。前もって言わない断り）</summary>
    RowOrLimit,

    /// <summary>計画が名指しした変更か、計画の警告（<see cref="SyncRefusalReasons.NamedRefusals"/>）</summary>
    Named,

    /// <summary>選んだ変更そのものの、外部キーとキーの食い違い（<see cref="SyncKeyFacts"/>。DB の事実から答え、計画の知らせを読まない）</summary>
    KeyFact,
}

/// <summary>断られた同期に、独立の理由があるか（実 DB の表明 1）</summary>
/// <remarks>
/// <para>
/// 理由は、断られた文の種類と DB のエラーから、製品の判定を読まずに決める。行の値と長さの上限の断りは、計画が前もって言わない。その代わり、流す
/// 前の知らせが、止まると外れたまま残りうる制約を名指ししていることを求める。
/// </para>
/// <para>
/// 外部キーの参照先がキーでない・外部キーが頼るキーを外す、という断りは、選んだ変更そのものの食い違いだとテストの側の事実
/// （<see cref="SyncKeyFacts"/>）で確かめる。計画がそれを知らせているかは問わない。
/// </para>
/// <para>
/// まとめて巻き戻る方言（SQL Server・PostgreSQL・SQLite）は、断られた文を結果に持たないので、エラーだけで見る。名指しと警告は、
/// エラーがその制約か表を名指しするものだけを数える（SQLite を除く）。何も変わらないので、
/// 行の値による断りの知らせも求めない代わりに、ケースの宣言を求める。
/// </para>
/// <para>
/// 名前の重なりなどの、ほかの計画が前もって分かる断りは、計画の名指し（<see cref="SyncPlan.RefusedChanges"/>）か、対応する種類の
/// 警告を求める。流す前の知らせだけでは足りない。足りることにすると、文の並びを誤った計画が、知らせを出しただけで緑になる。
/// </para>
/// <para>
/// エラーの文は英語の文で見て、Oracle は番号で見る（Oracle の文は接続の言語で変わる）。どの表にも無いエラーは理由が無いとみなす。
/// 表に足すときは、行の値か長さの上限による断りかを確かめる。
/// </para>
/// </remarks>
internal static class SyncRefusalReasons
{
    /// <summary>行の値か長さの上限による断り（方言・エラーの文・断られうる文の種類）</summary>
    internal static readonly (
        string Dialect,
        string Error,
        RefusedStatementKind[] Statements
    )[] RowAndLimitRefusals =
    [
        (
            DialectNames.MySql,
            "Specified key was too long",
            [
                RefusedStatementKind.AlterColumn,
                RefusedStatementKind.AddForeignKey,
                RefusedStatementKind.AddUniqueConstraint,
                RefusedStatementKind.AddPrimaryKey,
                RefusedStatementKind.CreateTable,
            ]
        ),
        (
            DialectNames.MySql,
            "Row size too large",
            [
                RefusedStatementKind.AlterColumn,
                RefusedStatementKind.CreateTable,
                RefusedStatementKind.AddColumn,
            ]
        ),
        (
            DialectNames.MySql,
            "used in key specification without a key length",
            [
                RefusedStatementKind.AlterColumn,
                RefusedStatementKind.AddPrimaryKey,
                RefusedStatementKind.CreateTable,
            ]
        ),
        (
            DialectNames.MySql,
            "Incorrect date value",
            [
                RefusedStatementKind.AlterColumn,
                RefusedStatementKind.AddForeignKey,
                RefusedStatementKind.DropPrimaryKey,
            ]
        ),
        (
            DialectNames.MySql,
            "Incorrect datetime value",
            [RefusedStatementKind.AlterColumn, RefusedStatementKind.AddForeignKey]
        ),
        (
            DialectNames.MySql,
            "Duplicate entry",
            [RefusedStatementKind.AddUniqueConstraint, RefusedStatementKind.AddPrimaryKey]
        ),
        (
            DialectNames.MySql,
            "Invalid use of NULL value",
            [RefusedStatementKind.AlterColumn, RefusedStatementKind.AddPrimaryKey]
        ),
        (
            DialectNames.MySql,
            "Cannot add or update a child row",
            [RefusedStatementKind.AddForeignKey]
        ),
        (
            DialectNames.MySql,
            "has a generated column dependency",
            [RefusedStatementKind.DropColumn, RefusedStatementKind.AlterColumn]
        ),
        (DialectNames.Oracle, "ORA-01440", [RefusedStatementKind.AlterColumn]),
        (DialectNames.Oracle, "ORA-01439", [RefusedStatementKind.AlterColumn]),
        (DialectNames.Oracle, "ORA-02296", [RefusedStatementKind.AlterColumn]),
        (
            DialectNames.Oracle,
            "ORA-54031",
            [RefusedStatementKind.AlterColumn, RefusedStatementKind.DropColumn]
        ),
        (DialectNames.Oracle, "ORA-01758", [RefusedStatementKind.AddColumn]),
        (DialectNames.Oracle, "ORA-02299", [RefusedStatementKind.AddUniqueConstraint]),
        (DialectNames.Oracle, "ORA-02437", [RefusedStatementKind.AddPrimaryKey]),
        (DialectNames.Oracle, "ORA-01449", [RefusedStatementKind.AddPrimaryKey]),
        (DialectNames.Oracle, "ORA-02298", [RefusedStatementKind.AddForeignKey]),
    ];

    /// <summary>計画が前もって分かる断り（方言・エラーの文・計画の名指しの理由・警告の種類）</summary>
    /// <remarks>
    /// <para>理由か警告のどれか 1 つがあればよい。</para>
    /// <para>
    /// 名前か定義の重なりのエラーには、型と NULL の理由も入る。新しい側が必ず断られる作り直しは、計画が古い側を外さずに残すので、DB は型より先に
    /// 残した古い側との重なりを答える。名指しした型と NULL の理由が正しいことは、エラーからは分からないので、静的な規則 W9 が確かめる。
    /// </para>
    /// </remarks>
    internal static readonly (
        string Dialect,
        string Error,
        RefusedChangeReason[] Reasons,
        SyncPlanWarningKind[] Warnings
    )[] NamedRefusals =
    [
        (
            DialectNames.MySql,
            "Duplicate foreign key constraint name",
            [
                RefusedChangeReason.NameHeld,
                RefusedChangeReason.TypesRefused,
                RefusedChangeReason.ChildColumnNotNullable,
                RefusedChangeReason.ReplacedConstraintKept,
            ],
            []
        ),
        (
            DialectNames.MySql,
            "Duplicate key name",
            [RefusedChangeReason.NameHeld, RefusedChangeReason.TypesRefused],
            [SyncPlanWarningKind.ForeignKeySharesUniqueConstraintName]
        ),
        (
            DialectNames.MySql,
            "are incompatible",
            [RefusedChangeReason.TypesRefused, RefusedChangeReason.ColumnHeldByForeignKey],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (
            DialectNames.MySql,
            "cannot be NOT NULL: needed in a foreign key constraint",
            [RefusedChangeReason.ChildColumnNotNullable],
            [SyncPlanWarningKind.SetNullOnNotNullColumn]
        ),
        (
            DialectNames.MySql,
            "Multiple primary key defined",
            [RefusedChangeReason.ComputedColumnInPrimaryKey],
            []
        ),
        (
            DialectNames.MySql,
            "Cannot change column",
            [RefusedChangeReason.ColumnHeldByForeignKey],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (
            DialectNames.MySql,
            "Cannot drop index",
            [
                RefusedChangeReason.ReplacedConstraintKept,
                RefusedChangeReason.PrimaryKeyHeldByForeignKey,
            ],
            [
                SyncPlanWarningKind.ForeignKeyColumnTypeMismatch,
                // 子の列が NOT NULL になる SET NULL の外部キーは付け直せないので、計画は外さずに残す。その外部キーが使う親のキーの解除が断られる
                SyncPlanWarningKind.SetNullOnNotNullColumn,
            ]
        ),
        (
            DialectNames.MySql,
            "Invalid default value",
            [],
            [SyncPlanWarningKind.DefaultOnColumnTypeKindChange]
        ),
        (
            DialectNames.Oracle,
            "ORA-02264",
            [
                RefusedChangeReason.NameHeld,
                RefusedChangeReason.TypesRefused,
                RefusedChangeReason.SameForeignKeyExists,
            ],
            []
        ),
        (
            DialectNames.Oracle,
            "ORA-02275",
            [
                RefusedChangeReason.SameForeignKeyExists,
                RefusedChangeReason.TypesRefused,
                RefusedChangeReason.NameHeld,
            ],
            []
        ),
        (
            DialectNames.Oracle,
            "ORA-02261",
            [RefusedChangeReason.NameHeld, RefusedChangeReason.ReplacedConstraintKept],
            []
        ),
        (
            DialectNames.Oracle,
            "ORA-02267",
            [RefusedChangeReason.TypesRefused, RefusedChangeReason.ColumnHeldByForeignKey],
            [
                SyncPlanWarningKind.ForeignKeyColumnTypeMismatch,
                SyncPlanWarningKind.SelectedForeignKeyTypesUncertain,
            ]
        ),
        (
            DialectNames.Oracle,
            "ORA-02273",
            [RefusedChangeReason.ReplacedConstraintKept],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (DialectNames.Oracle, "ORA-01722", [], [SyncPlanWarningKind.DefaultOnColumnTypeKindChange]),
        (
            DialectNames.SqlServer,
            "There is already an object named",
            [RefusedChangeReason.NameHeld],
            []
        ),
        (
            DialectNames.SqlServer,
            "Cannot create, drop, enable, or disable more than one constraint",
            [RefusedChangeReason.NameHeld],
            []
        ),
        (
            DialectNames.SqlServer,
            "is not the same data type as referencing column",
            [RefusedChangeReason.TypesRefused],
            []
        ),
        (
            DialectNames.SqlServer,
            "is not the same length or scale as referencing column",
            [RefusedChangeReason.TypesRefused],
            []
        ),
        (
            DialectNames.SqlServer,
            "with the SET NULL referential action",
            [RefusedChangeReason.ChildColumnNotNullable],
            []
        ),
        (
            DialectNames.SqlServer,
            "Cannot define PRIMARY KEY constraint on nullable column",
            [RefusedChangeReason.ComputedColumnInPrimaryKey],
            []
        ),
        // 型が食い違うことになる外部キーは付け直せないので、計画は外さずに残す。その外部キーが、列の変更と親のキーの解除を断らせる
        (
            DialectNames.SqlServer,
            "is dependent on column",
            [],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (
            DialectNames.SqlServer,
            "is being referenced by table",
            [],
            [
                SyncPlanWarningKind.ForeignKeyColumnTypeMismatch,
                // NOT NULL の子の列を持つ SET NULL の外部キーも付け直せないので、計画は外さずに残す
                SyncPlanWarningKind.SetNullOnNotNullColumn,
            ]
        ),
        (DialectNames.PostgreSql, "42710", [RefusedChangeReason.NameHeld], []),
        (DialectNames.PostgreSql, "42P07", [RefusedChangeReason.NameHeld], []),
        (
            DialectNames.PostgreSql,
            "cannot be implemented",
            [RefusedChangeReason.TypesRefused],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (
            DialectNames.PostgreSql,
            "cannot drop constraint",
            [],
            [SyncPlanWarningKind.ForeignKeyColumnTypeMismatch]
        ),
        (
            DialectNames.PostgreSql,
            "cannot be cast automatically",
            [],
            [SyncPlanWarningKind.DefaultOnColumnTypeKindChange]
        ),
        (
            DialectNames.Sqlite,
            "unknown database",
            [],
            [SyncPlanWarningKind.SchemaQualifiedTableName]
        ),
        // 作り直しが列の照合順序を落とし、トリガーの ON CONFLICT の対象がキーと合わなくなる
        (
            DialectNames.Sqlite,
            nameof(QuickER.Provider.Resources.Strings.Sync_Error_SqliteBrokenTrigger),
            [],
            [SyncPlanWarningKind.TableRebuildDropsColumnAttribute]
        ),
    ];

    /// <summary>断られた文の理由の出どころ（理由が無ければ <c>null</c>）</summary>
    /// <param name="dialect">方言名</param>
    /// <param name="plan">計画</param>
    /// <param name="result">断られた実行の結果</param>
    /// <param name="notices">流す前の知らせ</param>
    /// <param name="declared">ケースが宣言した、既存の行で断られる文</param>
    /// <param name="before">同期の前の取込の結果</param>
    /// <param name="keyFact">キーの食い違いの判定（<see cref="SyncKeyFacts.Explain"/>）</param>
    public static RefusalSource? SourceOf(
        string dialect,
        SyncPlan plan,
        SchemaSyncResult result,
        int notices,
        IReadOnlyCollection<FuzzDataFailure> declared,
        SchemaImportResult before,
        SyncKeyVerdict? keyFact
    )
    {
        var statementwise = dialect is DialectNames.MySql or DialectNames.Oracle;

        if (SyncPlanFuzzRunner.IsDeclaredDataFailure(result, declared, statementwise))
        {
            return RefusalSource.Declared;
        }

        if (keyFact is { Explained: true })
        {
            return RefusalSource.KeyFact;
        }

        var statement = FailedStatement(result);
        var kind = KindOf(statement);
        var error = ErrorOf(result);

        if (
            notices > 0
            && RowAndLimitRefusals.Any(r =>
                r.Dialect == dialect && Has(error, r.Error) && r.Statements.Contains(kind)
            )
        )
        {
            return RefusalSource.RowOrLimit;
        }

        return NamedRefusals.Any(r =>
            r.Dialect == dialect
            && Has(error, TextOf(r.Error))
            && (
                plan.RefusedChanges.Any(change =>
                    r.Reasons.Contains(change.Reason)
                    && (
                        statementwise
                            ? IsAbout(change, statement, kind)
                            : IsNamedBy(dialect, error, change)
                    )
                )
                || plan.Warnings.Any(w =>
                    r.Warnings.Contains(w.Kind)
                    && (
                        statementwise
                            ? IsAbout(w, statement, kind, before)
                            : IsNamedBy(dialect, error, w, before)
                    )
                )
            )
        )
            ? RefusalSource.Named
            : null;
    }

    /// <summary>断られた文（MySQL の動的 SQL は、組んだ文）</summary>
    /// <param name="result">断られた実行の結果</param>
    public static string FailedStatement(SchemaSyncResult result)
    {
        var index = result.Batches.FindIndex(b => !b.Success);

        if (index < 0)
        {
            return string.Empty;
        }

        // 見出しのコメント（-- ===== AddUniqueConstraint …）は文の種類の語を含む
        var statement = WithoutComments(result.Batches[index].Sql);

        // MySQL の動的 SQL：名前を持つのは EXECUTE の前の最後の SET @sql の文
        return
            statement.StartsWith("EXECUTE", StringComparison.OrdinalIgnoreCase)
            || statement.StartsWith("PREPARE", StringComparison.OrdinalIgnoreCase)
            ? result
                .Batches.Take(index)
                .Select(b => WithoutComments(b.Sql))
                .LastOrDefault(sql =>
                    sql.StartsWith("SET @sql", StringComparison.OrdinalIgnoreCase)
                )
                ?? statement
            : statement;
    }

    /// <summary>文の種類</summary>
    /// <param name="statement">コメントを除いた文</param>
    public static RefusedStatementKind KindOf(string statement)
    {
        const string constraint = @"\bADD\s+(CONSTRAINT\s+\S+\s+)?";

        return Matches(constraint + @"FOREIGN\s+KEY\b") ? RefusedStatementKind.AddForeignKey
            : Matches(constraint + @"UNIQUE\b") ? RefusedStatementKind.AddUniqueConstraint
            : Matches(constraint + @"PRIMARY\s+KEY\b") ? RefusedStatementKind.AddPrimaryKey
            : Matches(@"\bCREATE\s+TABLE\b") ? RefusedStatementKind.CreateTable
            : Matches(@"\bDROP\s+PRIMARY\s+KEY\b") ? RefusedStatementKind.DropPrimaryKey
            : Matches(@"\bDROP\s+(FOREIGN\s+KEY|INDEX|CONSTRAINT)\b")
                ? RefusedStatementKind.DropConstraint
            : Matches(@"\bDROP\s+COLUMN\b") ? RefusedStatementKind.DropColumn
            : Matches(@"\bMODIFY\b") ? RefusedStatementKind.AlterColumn
            : Matches(@"\bALTER\s+TABLE\b.*\bADD\b") ? RefusedStatementKind.AddColumn
            : RefusedStatementKind.Other;

        bool Matches(string pattern) =>
            Regex.IsMatch(
                statement,
                pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
            );
    }

    /// <summary>計画の名指しが、断られた文のことか</summary>
    /// <remarks>
    /// 付ける文は、名指しした変更の表か、名前の相手の表を書き（前寄せは、名前の相手を同じ計画が作るとき、相手を作る文も連れて先頭へ移す）、
    /// 名指しした制約と同じ名前の制約を作る（MySQL の主キーを付ける文は名前を書かないので、
    /// 名指しが同じ表の主キーの変更であることを求める）。ほかの文は名指しした変更と別の表のことがある（残した外部キーが断らせる、親のキーの削除）ので、
    /// 理由の種類だけで決める。
    /// </remarks>
    private static bool IsAbout(
        RefusedChange change,
        string statement,
        RefusedStatementKind kind
    ) =>
        kind
            is not (
                RefusedStatementKind.AddForeignKey
                or RefusedStatementKind.AddUniqueConstraint
                or RefusedStatementKind.AddPrimaryKey
                or RefusedStatementKind.CreateTable
            )
        || (
            Mentions(statement, change.Item.TableName)
            || change.HolderTable.Length > 0 && Mentions(statement, change.HolderTable)
        )
            && (
                kind == RefusedStatementKind.AddPrimaryKey && !Has(statement, "CONSTRAINT")
                    ? change.Item.Kind == SchemaDiffKind.AlterPrimaryKey
                        && Mentions(statement, change.Item.TableName)
                    : Creates(statement, change.ConstraintName)
            );

    /// <summary>計画の警告が、断られた文のことか</summary>
    /// <remarks>
    /// 付け直せない SET NULL の外部キーの警告は、キーを外す文では、残した外部キーの親の表の文、
    /// 列を変える文では、その外部キーの子の表の文のことだけ。
    /// </remarks>
    private static bool IsAbout(
        SyncPlanWarning warning,
        string statement,
        RefusedStatementKind kind,
        SchemaImportResult before
    ) =>
        kind switch
        {
            RefusedStatementKind.AddForeignKey => true,
            _ when warning.Kind != SyncPlanWarningKind.SetNullOnNotNullColumn => true,
            RefusedStatementKind.DropPrimaryKey or RefusedStatementKind.DropConstraint => ParentsOf(
                    warning,
                    before
                )
                .Any(parent => Mentions(statement, parent)),
            _ => Mentions(statement, warning.TableName),
        };

    /// <summary>まとめて巻き戻る方言のエラーが、名指しした変更の制約か表を名指しするか</summary>
    /// <remarks>
    /// NULL を持てる列を主キーへ入れる断りだけは、エラーが主キーの名前でなく表を名指しする。SQLite のエラーは制約も表も名指ししないものが
    /// あるので、種類だけで決める。
    /// </remarks>
    private static bool IsNamedBy(string dialect, string error, RefusedChange change) =>
        dialect == DialectNames.Sqlite
        || change.ConstraintName.Length > 0 && Mentions(error, change.ConstraintName)
        || change.Reason == RefusedChangeReason.ComputedColumnInPrimaryKey
            && Mentions(error, change.Item.TableName);

    /// <summary>まとめて巻き戻る方言のエラーが、警告の外部キー・その親の表・列のどれかを名指しするか</summary>
    private static bool IsNamedBy(
        string dialect,
        string error,
        SyncPlanWarning warning,
        SchemaImportResult before
    ) =>
        dialect == DialectNames.Sqlite
        || Mentions(error, warning.Detail.Split(" (")[0])
        || ParentsOf(warning, before).Any(parent => Mentions(error, parent));

    /// <summary>警告（Detail は「外部キーの制約名」か「外部キーの制約名 (子の列, …)」）が名指しする、同期の前の DB の外部キーの親の表</summary>
    private static IEnumerable<string> ParentsOf(
        SyncPlanWarning warning,
        SchemaImportResult before
    ) =>
        from relationship in before.Relationships
        join child in before.Entities on relationship.TargetEntityId equals child.Id
        join parent in before.Entities on relationship.SourceEntityId equals parent.Id
        where
            SchemaNames.AreSame(child.TableName, warning.TableName)
            && relationship.ConstraintName is { Length: > 0 } name
            && string.Equals(
                warning.Detail.Split(" (")[0],
                name,
                StringComparison.OrdinalIgnoreCase
            )
        select parent.TableName;

    /// <summary>文が、その名前の制約を作るか（<c>CONSTRAINT 名前</c>。名前は全部が同じこと）</summary>
    internal static bool Creates(string statement, string name) =>
        name.Length > 0
        && Regex.IsMatch(
            statement,
            $@"\bCONSTRAINT\s+[`""]?{Regex.Escape(name)}(?=[`""\s])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );

    internal static string ErrorOf(SchemaSyncResult result) =>
        result.Error ?? result.Batches.FirstOrDefault(b => !b.Success)?.Error ?? string.Empty;

    /// <summary>エラーの文（同期の実行器の文言は、実行の UI カルチャで変わるので、resx の名前から引いて引数の前までを見る）</summary>
    internal static string TextOf(string error) =>
        error.StartsWith("Sync_Error_", StringComparison.Ordinal)
            ? QuickER
                .Provider.Resources.Strings.ResourceManager.GetString(
                    error,
                    System.Globalization.CultureInfo.CurrentUICulture
                )!
                .Split("{0}")[0]
                .TrimEnd()
            : error;

    private static string WithoutComments(string sql) =>
        string.Join(
                '\n',
                sql.Split('\n')
                    .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal))
            )
            .Trim();

    private static bool Has(string text, string part) =>
        text.Contains(part, StringComparison.OrdinalIgnoreCase);

    /// <summary>文が、識別子として区切られた名前を含むか（修飾された表は最後の部分で見る）</summary>
    internal static bool Mentions(string statement, string name)
    {
        var last = name.Trim();
        last = last[(last.LastIndexOf('.') + 1)..];
        return last.Length > 0
            && Regex.IsMatch(
                statement,
                $@"(?<![\w$#]){Regex.Escape(last)}(?![\w$#])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            );
    }
}
