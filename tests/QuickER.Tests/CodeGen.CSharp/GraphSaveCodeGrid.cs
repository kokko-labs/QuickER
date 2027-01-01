using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>外部キーが指す一意な値（代替キー）を変えたときの規則（網の水準）</summary>
internal enum CodeUpdateRule
{
    /// <summary>指す行が残っていれば、値の変更を断る</summary>
    NoAction,

    /// <summary>指す行の外部キーも、新しい値へ書き換える</summary>
    Cascade,
}

/// <summary>代替キーの網の 1 行</summary>
/// <param name="State">行の操作</param>
/// <param name="Code">
/// 手元の代替キー（保存先の値は持ち主の行の番号、空いている値は行の数以上の番号）。消す行では、書かれないまま残った編集になる
/// </param>
/// <param name="StoredReference">保存先の行の外部キーが指す行（-1 は NULL か、保存先に行が無い）</param>
/// <param name="Reference">
/// 書く外部キーが指す行（-1 は NULL。値は、指す行が保存の後に持つ代替キー。消す行を指すときは、その行の保存先の値）
/// </param>
internal sealed record CodeRow(RowState State, int Code, int StoredReference, int Reference)
{
    /// <summary>保存先に行があるか</summary>
    public bool IsStored => State != RowState.Added;

    /// <summary>保存が行に流す文（<c>null</c> は流さない）</summary>
    public GridStatement? Statement =>
        State switch
        {
            RowState.Added => GridStatement.Insert,
            RowState.Updated => GridStatement.Update,
            RowState.Removed => GridStatement.Delete,
            RowState.Unchanged => null,
            _ => throw new InvalidOperationException($"行の操作 {State} に流す文が決まっていない"),
        };
}

/// <summary>代替キーの網の 1 組（根だけの並び。外部キーは同じ表の代替キーを指す）</summary>
internal sealed record CodeCase(IReadOnlyList<CodeRow> Rows)
{
    /// <summary>行が書く外部キーの値（-1 は NULL）</summary>
    public int ReferenceOf(int row) =>
        Rows[row] is { Reference: >= 0 and var target } written
            ? written.State == RowState.Unchanged || Rows[target].State == RowState.Removed
                ? target
                : Rows[target].Code
            : -1;

    /// <summary>文を流す行</summary>
    public int[] StatementRows() =>
        [.. Enumerable.Range(0, Rows.Count).Where(row => Rows[row].Statement is not null)];

    /// <summary>報告に書く 1 行の表記（行の番号は 1 から）</summary>
    public string Describe() =>
        string.Join(
            " / ",
            Rows.Select(
                (row, index) =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{index + 1}:{row.State} キー={KeyText(row, index)} 参照={Number(row.Reference)}（元 {Number(row.StoredReference)}）"
                    )
            )
        );

    private string KeyText(CodeRow row, int index) =>
        row.Code == index ? "Kept"
        : row.Code >= Rows.Count ? "Free"
        : $"{Number(row.Code)} のキー";

    private static string Number(int row) =>
        row < 0 ? "-" : (row + 1).ToString(CultureInfo.InvariantCulture);
}

/// <summary>代替キーの網の組を作る</summary>
/// <remarks>
/// 主キーを指す外部キーでは、値を作るのは新しい行だけ、消すのは消す行だけになる。代替キーでは更新する行も値を作り、消すので、
/// 主キーの網（<see cref="GraphSaveOrderGrid"/>）とは別に作る。
/// </remarks>
internal static class GraphSaveCodeGrid
{
    /// <summary>行の数が <paramref name="count"/> の組のうち、2 行以上に文を流すものの全部</summary>
    public static IEnumerable<CodeCase> All(int count)
    {
        foreach (var rows in Extend([], count))
        {
            var written = new CodeCase(rows);

            if (IsBuilt(rows) && written.StatementRows().Length >= 2)
            {
                yield return written;
            }
        }
    }

    private static IEnumerable<CodeRow[]> Extend(CodeRow[] rows, int count)
    {
        if (rows.Length == count)
        {
            yield return rows;
            yield break;
        }

        foreach (var row in RowsAt(rows.Length, count))
        {
            foreach (var full in Extend([.. rows, row], count))
            {
                yield return full;
            }
        }
    }

    private static IEnumerable<CodeRow> RowsAt(int index, int count)
    {
        int[] others = [.. Enumerable.Range(0, count).Where(other => other != index)];
        int[] references = [-1, .. others];

        foreach (var state in Enum.GetValues<RowState>())
        {
            int[] codes = state switch
            {
                RowState.Added => [count + index, .. others],
                RowState.Updated or RowState.Removed => [index, count + index, .. others],
                _ => [index],
            };

            foreach (var code in codes)
            {
                foreach (var stored in state == RowState.Added ? [-1] : references)
                {
                    // 変更なしの行と消す行の外部キーは、保存先の値のまま
                    foreach (
                        var reference in state is RowState.Added or RowState.Updated
                            ? references
                            : [stored]
                    )
                    {
                        yield return new CodeRow(state, code, stored, reference);
                    }
                }
            }
        }
    }

    /// <summary>
    /// 作る形か（保存先に無い行・値を指さず、残る行の代替キーは重ならず、書く外部キーは消す行を指さない）
    /// </summary>
    private static bool IsBuilt(CodeRow[] rows)
    {
        var kept = new HashSet<int>();

        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];

            if (row.StoredReference >= 0 && !rows[row.StoredReference].IsStored)
            {
                return false;
            }

            if (row.State is RowState.Added or RowState.Updated)
            {
                if (row.Code < rows.Length && row.Code != index && !rows[row.Code].IsStored)
                {
                    return false;
                }

                if (row.Reference >= 0 && rows[row.Reference].State == RowState.Removed)
                {
                    return false;
                }
            }

            if (row.State != RowState.Removed && !kept.Add(row.Code))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>文を 1 つずつ受ける小さい店（一意な代替キー・それを指す外部キー・値を変えたときの規則だけを持つ）</summary>
/// <remarks>製品の順の計算を一切呼ばない。規則は実物の SQLite と突き合わせる（<see cref="GraphSaveCodeGridTests"/>）。</remarks>
internal sealed class CodeStore
{
    private readonly CodeCase _case;
    private readonly CodeUpdateRule _rule;
    private readonly bool[] _exists;
    private readonly int[] _code;
    private readonly int[] _reference;

    /// <summary>保存の前の行を入れた店を作る</summary>
    public CodeStore(CodeCase codeCase, CodeUpdateRule rule)
    {
        _case = codeCase;
        _rule = rule;
        _exists = [.. codeCase.Rows.Select(row => row.IsStored)];
        _code = [.. Enumerable.Range(0, codeCase.Rows.Count)];
        _reference = [.. codeCase.Rows.Select(row => row.StoredReference)];
    }

    /// <summary>順に文を流し、最初に断られた文の番号と理由を返す（全部受けたら、保存の後の行まで確かめる）</summary>
    public static (GridOutcome Outcome, int Row) Run(
        CodeCase codeCase,
        CodeUpdateRule rule,
        IReadOnlyList<int> order
    )
    {
        var store = new CodeStore(codeCase, rule);

        foreach (var row in order)
        {
            if (store.Execute(row) is var outcome and not GridOutcome.Accepted)
            {
                return (outcome, row);
            }
        }

        foreach (var row in order)
        {
            if (!store.HoldsWhatWasWritten(row))
            {
                return (GridOutcome.Lost, row);
            }
        }

        return (GridOutcome.Accepted, -1);
    }

    /// <summary>保存が行に流す文を 1 つ流す（断られた文は、行を変えない）</summary>
    public GridOutcome Execute(int row)
    {
        var written = _case.Rows[row];

        if (written.Statement == GridStatement.Delete)
        {
            if (IsReferencedByOthers(row))
            {
                return GridOutcome.StillReferenced;
            }

            _exists[row] = false;
            return GridOutcome.Accepted;
        }

        if (Others(row).Any(other => _code[other] == written.Code))
        {
            return GridOutcome.DuplicateName;
        }

        var changesCode = _exists[row] && _code[row] != written.Code;

        if (changesCode && _rule == CodeUpdateRule.NoAction && IsReferencedByOthers(row))
        {
            return GridOutcome.StillReferenced;
        }

        var reference = _case.ReferenceOf(row);
        // 自分の変える前の値を指す更新は、値の変更の連鎖が自分の外部キーにも及び、変えた後の値を指して残る
        var followsItself =
            changesCode && _rule == CodeUpdateRule.Cascade && reference == _code[row];
        var isStored =
            reference < 0
            || reference == written.Code
            || followsItself
            || Others(row).Any(other => _code[other] == reference);

        if (!isStored)
        {
            return GridOutcome.MissingReference;
        }

        if (changesCode)
        {
            foreach (var other in Others(row).Where(other => _reference[other] == _code[row]))
            {
                _reference[other] = written.Code;
            }
        }

        _exists[row] = true;
        _code[row] = written.Code;
        _reference[row] = followsItself ? written.Code : reference;
        return GridOutcome.Accepted;
    }

    /// <summary>店の行（番号・代替キー・外部キー）を番号の順に書く</summary>
    public string Dump() =>
        Dump(
            Enumerable
                .Range(0, _exists.Length)
                .Where(row => _exists[row])
                .Select(row => (row, _code[row], _reference[row]))
        );

    /// <summary>DB の連鎖を持たない実装先に残るはずの行（保存が書かない行の外部キーは、保存の前のまま）</summary>
    public string DumpWithoutCascade() =>
        Dump(
            Enumerable
                .Range(0, _exists.Length)
                .Where(row => _exists[row])
                .Select(row =>
                    (
                        row,
                        _code[row],
                        _case.Rows[row].Statement is null
                            ? _case.Rows[row].StoredReference
                            : _reference[row]
                    )
                )
        );

    /// <summary>行（番号・代替キー・外部キー。-1 は NULL）を <see cref="Dump()"/> の形で書く</summary>
    public static string Dump(IEnumerable<(int Row, int Code, int Reference)> rows) =>
        string.Join(
            " ",
            rows.OrderBy(row => row.Row)
                .Select(row =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{row.Row}:{row.Code}:{row.Reference}"
                    )
                )
        );

    private bool HoldsWhatWasWritten(int row) =>
        _case.Rows[row].Statement == GridStatement.Delete
            ? !_exists[row]
            : _code[row] == _case.Rows[row].Code && _reference[row] == _case.ReferenceOf(row);

    private bool IsReferencedByOthers(int row) =>
        Others(row).Any(other => _reference[other] == _code[row]);

    private IEnumerable<int> Others(int row) =>
        Enumerable.Range(0, _exists.Length).Where(other => other != row && _exists[other]);
}

/// <summary>代替キーの網の表の行（代替キーと外部キーが値オブジェクト）</summary>
[Table("code_rows")]
[UniqueConstraint("Code", Name = "UQ_code_rows_code")]
internal sealed class CodeValueEntity : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("code")]
    public CodeValue? Code { get; set; }

    [Column("ref_code")]
    public CodeValue? RefCode { get; set; }

    [NavigationReference("code_rows", "code", "code_rows", "ref_code", false, false, true)]
    public CodeValueEntity? Reference { get; set; }
}

/// <summary>製品の <see cref="GraphSavePlan"/> に代替キーの網の組を計画させ、保存が文を流す順を読む</summary>
internal static class CodePlan
{
    /// <summary>組の行を、並びの順のエンティティにする（キーは 1 から）</summary>
    public static CodeEntity[] RootsOf(CodeCase codeCase) =>
        [
            .. codeCase.Rows.Select(
                (row, index) =>
                    new CodeEntity
                    {
                        RowId = index + 1,
                        Code = CodeText(row.Code),
                        RefCode = CodeTextOrNull(codeCase.ReferenceOf(index)),
                        RowState = row.State,
                    }
            ),
        ];

    /// <summary>同じ行を、代替キーが値オブジェクトのエンティティにする</summary>
    public static CodeValueEntity[] ValueRootsOf(CodeCase codeCase) =>
        [
            .. RootsOf(codeCase)
                .Select(row => new CodeValueEntity
                {
                    RowId = row.RowId,
                    Code = CodeValue.Create(row.Code),
                    RefCode = row.RefCode is { } reference ? CodeValue.Create(reference) : null,
                    RowState = row.RowState,
                }),
        ];

    /// <summary>保存が文を流す行の番号を、流す順に並べる</summary>
    public static IReadOnlyList<int> OrderOf(CodeCase codeCase) =>
        OrderOf(codeCase, RootsOf(codeCase), row => row.RowId, text => text);

    /// <summary>代替キーを値オブジェクトで持つ行の、文を流す順</summary>
    public static IReadOnlyList<int> ValueOrderOf(CodeCase codeCase) =>
        OrderOf(
            codeCase,
            ValueRootsOf(codeCase),
            row => row.RowId,
            text => text is null ? null : CodeValue.Create(text)
        );

    /// <summary>代替キーの番号を、行に書く文字へ直す</summary>
    public static string CodeText(int code) =>
        string.Create(CultureInfo.InvariantCulture, $"c{code}");

    /// <summary>代替キーの番号を、行に書く文字へ直す（-1 は NULL）</summary>
    public static string? CodeTextOrNull(int code) => code < 0 ? null : CodeText(code);

    private static List<int> OrderOf<TEntity>(
        CodeCase codeCase,
        TEntity[] roots,
        Func<TEntity, int> keyOf,
        Func<string?, object?> valueOf
    )
        where TEntity : EntityBaseCore
    {
        return
        [
            .. PlannedSave.OrderOf(roots, StoredValuesOf).Select(row => keyOf((TEntity)row) - 1),
        ];

        object?[] StoredValuesOf(GraphSavePlan.StoredRow request)
        {
            var row = keyOf((TEntity)request.Row) - 1;

            return
            [
                .. request.Properties.Select(property =>
                    property.Name switch
                    {
                        nameof(CodeEntity.Code) => valueOf(CodeText(row)),
                        nameof(CodeEntity.RefCode) => valueOf(
                            CodeTextOrNull(codeCase.Rows[row].StoredReference)
                        ),
                        var name => throw new InvalidOperationException(
                            $"保存先の値を知らない列 {name}"
                        ),
                    }
                ),
            ];
        }
    }
}

/// <summary>代替キーの網の値オブジェクト</summary>
internal sealed class CodeValue
    : ValueObjectBaseCore<CodeValue, string>,
        IValueObject<CodeValue, string>
{
    private CodeValue(string value)
        : base(value) { }

    static CodeValue IValueObject<CodeValue, string>.New(string value) => new(value);
}

/// <summary>代替キーの網の表を、手書きの型を使う本物の Repository で保存する</summary>
internal sealed class CodeBackends(CodeUpdateRule rule)
    : GridDatabase(
        "CREATE TABLE code_rows (row_id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE, ref_code TEXT REFERENCES code_rows (code) ON UPDATE "
            + (
                rule switch
                {
                    CodeUpdateRule.NoAction => "NO ACTION",
                    CodeUpdateRule.Cascade => "CASCADE",
                    _ => throw new InvalidOperationException($"知らない規則 {rule}"),
                }
            )
            + ")"
    )
{
    /// <summary>保存の前の行を入れ直し、組を 1 回保存する</summary>
    public async Task<GridSave> SaveAsync(
        GridBackend backend,
        CodeCase codeCase,
        CancellationToken cancellationToken
    )
    {
        var log = new GridHookLog();
        var hooks = new SaveHookRegistry().Add(
            new GridRecorder<CodeEntity>(log, entity => entity.RowId)
        );
        var store = new InMemoryDataStore();

        if (backend == GridBackend.InMemory)
        {
            await SeedAsync(store, codeCase, cancellationToken);
        }
        else
        {
            Seed(codeCase);
        }

        IRepositoryCore<CodeEntity, int> repository = backend switch
        {
            GridBackend.AdoSqlite => new HandwrittenRepositories.Ado<CodeEntity>(
                new SqlConnectionFactory(ConnectionString),
                hooks
            ),
            GridBackend.InMemory => new HandwrittenRepositories.Memory<CodeEntity>(store, hooks),
            GridBackend.EfCoreSqlite => new HandwrittenRepositories.Ef<CodeEntity, CodeContext>(
                ConnectionString,
                hooks
            ),
            _ => throw new InvalidOperationException($"知らない実装先 {backend}"),
        };

        return await ObserveAsync(
            row => codeCase.Rows[row].Statement is not null,
            log,
            async () =>
                (
                    await repository.SaveAsync(
                        CodePlan.RootsOf(codeCase),
                        cancellationToken: cancellationToken
                    )
                ).Count,
            async () =>
                CodeStore.Dump(
                    (await repository.GetAllAsync(cancellationToken)).Select(row =>
                        (row.RowId - 1, NumberOf(row.Code), NumberOf(row.RefCode))
                    )
                )
        );
    }

    /// <summary>保存の前の行を入れ、順に文を流し、文ごとの答えと残った行を読む</summary>
    /// <returns>答え（断られた文で止める）と、そのとき残っている行</returns>
    public (IReadOnlyList<string> Answers, string Stored) Execute(
        CodeCase codeCase,
        IReadOnlyList<int> order
    )
    {
        Seed(codeCase);
        var answers = new List<string>();

        foreach (var row in order)
        {
            var written = codeCase.Rows[row];
            var code = CodePlan.CodeText(written.Code);
            var reference = Literal(codeCase.ReferenceOf(row));
            var key = Key(row);

            try
            {
                Execute(
                    written.Statement switch
                    {
                        GridStatement.Insert =>
                            $"INSERT INTO code_rows VALUES ({key}, '{code}', {reference})",
                        GridStatement.Update =>
                            $"UPDATE code_rows SET code = '{code}', ref_code = {reference} WHERE row_id = {key}",
                        _ => $"DELETE FROM code_rows WHERE row_id = {key}",
                    }
                );
                answers.Add(GridSave.Accepted);
            }
            catch (SqliteException ex)
            {
                answers.Add(AnswerOf(ex));
                break;
            }
        }

        return (
            answers,
            CodeStore.Dump(
                Query(
                    "SELECT row_id, code, ref_code FROM code_rows",
                    reader =>
                        (
                            reader.GetInt32(0) - 1,
                            NumberOf(reader.GetString(1)),
                            NumberOf(reader.IsDBNull(2) ? null : reader.GetString(2))
                        )
                )
            )
        );
    }

    private static async Task SeedAsync(
        InMemoryDataStore store,
        CodeCase codeCase,
        CancellationToken cancellationToken
    )
    {
        var repository = new HandwrittenRepositories.Memory<CodeEntity>(store);

        foreach (var (row, index) in codeCase.Rows.Select((row, index) => (row, index)))
        {
            if (row.IsStored)
            {
                await repository.InsertAsync(
                    new CodeEntity
                    {
                        RowId = index + 1,
                        Code = CodePlan.CodeText(index),
                        RefCode = CodePlan.CodeTextOrNull(row.StoredReference),
                        RowState = RowState.Added,
                    },
                    cancellationToken
                );
            }
        }
    }

    /// <summary>前の組の行を消し、保存の前の行を入れる（参照は、全部の行を入れてから付ける）</summary>
    private void Seed(CodeCase codeCase)
    {
        var rows = codeCase
            .Rows.Select((row, index) => (row, index))
            .Where(pair => pair.row.IsStored)
            .ToList();

        Execute(
            string.Join(
                "; ",
                [
                    "UPDATE code_rows SET ref_code = NULL",
                    "DELETE FROM code_rows",
                    .. rows.Select(pair =>
                        $"INSERT INTO code_rows VALUES ({Key(pair.index)}, '{CodePlan.CodeText(pair.index)}', NULL)"
                    ),
                    .. rows.Select(pair =>
                        $"UPDATE code_rows SET ref_code = {Literal(pair.row.StoredReference)} WHERE row_id = {Key(pair.index)}"
                    ),
                ]
            )
        );
    }

    private static string Key(int row) => (row + 1).ToString(CultureInfo.InvariantCulture);

    private static string Literal(int code) =>
        CodePlan.CodeTextOrNull(code) is { } text ? $"'{text}'" : "NULL";

    private static int NumberOf(string? code) =>
        code is null ? -1 : int.Parse(code.AsSpan(1), CultureInfo.InvariantCulture);
}
