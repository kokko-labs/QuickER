using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>社員を読む口（ナビゲーションの入り方が違う）</summary>
public enum EmployeeRead
{
    /// <summary>名前付きクエリ <c>ListWithSuperiors</c>（上司・指導役・後継の親参照 3 本の Include）</summary>
    Superiors,

    /// <summary>名前付きクエリ <c>ListWithBothEnds</c>（<c>manager_id</c> と <c>successor_id</c> の両端の Include）</summary>
    BothEnds,

    /// <summary>名前付きクエリ <c>ListFrom</c>（Include なし）</summary>
    Plain,

    /// <summary>リモート面の <c>GetAllAsync</c></summary>
    GetAll,

    /// <summary>リモート面の <c>GetByIdAsync</c>（Id の下限の 1 行だけ）</summary>
    GetById,
}

/// <summary>社員を読み、行ごとに Id と、入っているナビゲーションの全部（名前と、着いた行）を書く</summary>
/// <remarks>
/// <para>
/// 着いた行は <c>Id:名前:m上司:s後継</c>（列を取り違えた読みを見分ける）。着いた行の側にナビゲーションが入っていれば <c>!名前</c> を
/// 添える（Include の木の外は空のまま）。
/// </para>
/// </remarks>
/// <param name="Read">読む口</param>
/// <param name="MinId">Id の下限</param>
public sealed record ReadEmployeesOp(EmployeeRead Read, int MinId = 1) : ParityOp
{
    public override string Name => $"ReadEmployees:{Read}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        IEnumerable<EmployeeEntity?> rows = Read switch
        {
            EmployeeRead.Superiors => await repository.ListWithSuperiorsAsync(MinId, ct),
            EmployeeRead.BothEnds => await repository.ListWithBothEndsAsync(MinId, ct),
            EmployeeRead.Plain => await repository.ListFromAsync(MinId, ct),
            EmployeeRead.GetAll => (await repository.GetAllAsync(ct)).OrderBy(e => e.Id.Value),
            EmployeeRead.GetById => [await repository.GetByIdAsync(IdValue.Create(MinId), ct)],
            _ => throw new ArgumentOutOfRangeException(nameof(Read), Read, null),
        };

        return string.Join(" | ", rows.Select(row => row is null ? "null" : Describe(row)));
    }

    /// <summary>社員の Id と、入っているナビゲーション</summary>
    internal static string Describe(EmployeeEntity employee) =>
        $"{employee.Id.Value}"
        + string.Concat(
            Filled(employee)
                .Select(navigation =>
                    $" {navigation.Name}=[{string.Join(",", navigation.Rows.Select(Reached))}]"
                )
        );

    private static string Reached(EntityBaseCore row)
    {
        var employee = (EmployeeEntity)row;

        return $"{employee.Id.Value}:{employee.EmployeeName.Value}:m{employee.ManagerId?.Value}:s{employee.SuccessorId?.Value}"
            + string.Concat(Filled(employee).Select(navigation => $"!{navigation.Name}"));
    }

    private static IEnumerable<(string Name, IReadOnlyList<EntityBaseCore> Rows)> Filled(
        EmployeeEntity employee
    ) =>
        ParityFormat
            .Navigations(employee)
            .Where(navigation => navigation.Rows.Count > 0)
            .Select(navigation => (navigation.Name, navigation.Rows));
}

/// <summary>2 段の Include（<c>Include(...).ThenInclude(...)</c>）の形</summary>
public enum TwoLevelInclude
{
    /// <summary>社員 → 部下 → 上司（直前の逆向き）</summary>
    ReportsThenManager,

    /// <summary>社員 → 上司 → 部下（直前の逆向き）</summary>
    ManagerThenReports,

    /// <summary>社員 → 後継 → その前任（1 対 1 の逆向き）</summary>
    SuccessorThenPredecessor,

    /// <summary>社員 → 上司 → 上司（同じ向き）</summary>
    ManagerThenManager,

    /// <summary>社員 → 部下 → 部下（同じ向き）</summary>
    ReportsThenReports,

    /// <summary>社員 → 指導役 → 上司（同じ表への別の外部キー）</summary>
    MentorThenManager,

    /// <summary>社員 → 部下 → 指導役（同じ表への別の外部キー）</summary>
    ReportsThenMentor,

    /// <summary>顧客 → 注文 → 顧客（ほかの表へ行って戻る逆向き）</summary>
    OrdersThenCustomer,

    /// <summary>注文 → 顧客 → 注文（ほかの表へ行って戻る逆向き）</summary>
    CustomerThenOrders,
}

/// <summary>
/// 表の全行を 2 段の Include で読み、行ごとにキーと、入っているナビゲーションを 2 段まで書く（リモートの契約には <c>Query()</c> が無い）。
/// EF Core が循環として断ったら <c>cycle</c> を返す
/// </summary>
/// <remarks>
/// <para>
/// 2 段めに着いた行の側にナビゲーションが入っていれば <c>!名前</c> を添える（Include の木の外は空のまま）。
/// </para>
/// </remarks>
/// <param name="Include">読む形</param>
public sealed record ReadTwoLevelsOp(TwoLevelInclude Include) : ParityOp
{
    public override string Name => $"ReadTwoLevels:{Include}";

    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        try
        {
            var rows = await ReadAsync(backend, ct);

            return string.Join(
                " | ",
                rows.OrderBy(ParityFormat.KeyOf, StringComparer.Ordinal)
                    .Select(row => Describe(row, 2))
            );
        }
        catch (InvalidOperationException ex)
            when (ex.Message.Contains("results in a cycle", StringComparison.Ordinal))
        {
            return "cycle";
        }
    }

    private async Task<IEnumerable<EntityBaseCore>> ReadAsync(
        ParityBackend backend,
        CancellationToken ct
    )
    {
        SqlQuery<EmployeeEntity> Employees() => backend.Full<IEmployeeRepository>().Query();

        return Include switch
        {
            TwoLevelInclude.ReportsThenManager => await Employees()
                .Include(e => e.EmployeesByManager)
                    .ThenInclude(e => e.Manager)
                .ToListAsync(ct),
            TwoLevelInclude.ManagerThenReports => await Employees()
                .Include(e => e.Manager)
                    .ThenInclude(e => e!.EmployeesByManager)
                .ToListAsync(ct),
            TwoLevelInclude.SuccessorThenPredecessor => await Employees()
                .Include(e => e.Successor)
                    .ThenInclude(e => e!.EmployeeBySuccessor)
                .ToListAsync(ct),
            TwoLevelInclude.ManagerThenManager => await Employees()
                .Include(e => e.Manager)
                    .ThenInclude(e => e!.Manager)
                .ToListAsync(ct),
            TwoLevelInclude.ReportsThenReports => await Employees()
                .Include(e => e.EmployeesByManager)
                    .ThenInclude(e => e.EmployeesByManager)
                .ToListAsync(ct),
            TwoLevelInclude.MentorThenManager => await Employees()
                .Include(e => e.Mentor)
                    .ThenInclude(e => e!.Manager)
                .ToListAsync(ct),
            TwoLevelInclude.ReportsThenMentor => await Employees()
                .Include(e => e.EmployeesByManager)
                    .ThenInclude(e => e.Mentor)
                .ToListAsync(ct),
            TwoLevelInclude.OrdersThenCustomer => await backend
                .FullCustomers.Query()
                .Include(c => c.Orders)
                    .ThenInclude(o => o.Customer)
                .ToListAsync(ct),
            TwoLevelInclude.CustomerThenOrders => await backend
                .FullOrders.Query()
                .Include(o => o.Customer)
                    .ThenInclude(c => c!.Orders)
                .ToListAsync(ct),
            _ => throw new ArgumentOutOfRangeException(nameof(Include), Include, null),
        };
    }

    private static string Describe(EntityBaseCore row, int depth)
    {
        var filled = ParityFormat
            .Navigations(row)
            .Where(navigation => navigation.Rows.Count > 0)
            .ToList();

        return ParityFormat.KeyOf(row).Split('/')[1]
            + string.Concat(
                filled.Select(navigation =>
                    depth == 0
                        ? $"!{navigation.Name}"
                        : $" {navigation.Name}=[{string.Join(",", navigation.Rows.Select(next => Describe(next, depth - 1)))}]"
                )
            );
    }
}

/// <summary>
/// 社員の上司と後継を <c>UpdateAsync</c> で書く（自分自身・互いを指す形は、挿入の時点では相手の行が無いので後から書く）
/// </summary>
/// <param name="EmployeeId">社員の Id</param>
/// <param name="Manager">上司の Id</param>
/// <param name="Successor">後継の Id</param>
public sealed record LinkEmployeeOp(int EmployeeId, int? Manager, int? Successor) : ParityOp
{
    public override string Name => "LinkEmployee";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var employee =
            await repository.GetByIdAsync(IdValue.Create(EmployeeId), ct)
            ?? throw new InvalidOperationException($"employees/{EmployeeId} is missing.");
        employee.ManagerId = Manager is { } manager ? IdValue.Create(manager) : null;
        employee.SuccessorId = Successor is { } successor ? IdValue.Create(successor) : null;

        return $"updated={await repository.UpdateAsync(employee, cancellationToken: ct)}";
    }
}

/// <summary>
/// 社員 1 行を <paramref name="Read"/> の口で読み、スロットの根に置く（親参照を入れたまま保存する形の入り口）
/// </summary>
/// <param name="Slot">置くスロット</param>
/// <param name="EmployeeId">社員の Id</param>
/// <param name="Read">読む口（<see cref="EmployeeRead.Superiors"/> か <see cref="EmployeeRead.BothEnds"/>）</param>
public sealed record LoadEmployeeOp(string Slot, int EmployeeId, EmployeeRead Read) : ParityOp
{
    public override string Name => "LoadEmployee";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var rows =
            Read == EmployeeRead.Superiors
                ? await repository.ListWithSuperiorsAsync(EmployeeId, ct)
                : await repository.ListWithBothEndsAsync(EmployeeId, ct);
        backend.Slots[Slot] = rows.Single(e => e.Id.Value == EmployeeId);

        return "loaded";
    }
}

/// <summary>行を書く経路</summary>
public enum RowWrite
{
    /// <summary>グラフ保存（読んだ行の更新）</summary>
    Save,

    /// <summary>グラフ保存（新しい行）</summary>
    SaveNew,

    /// <summary><c>UpdateAsync</c></summary>
    Update,

    /// <summary><c>InsertAsync</c></summary>
    Insert,

    /// <summary>全機能面の <c>BulkInsertAsync</c>（リモートには無い）</summary>
    BulkInsert,

    /// <summary>
    /// insertWhenUpdateMissing の複数形のグラフ保存（読んだ後に消えた 2 行の更新。EF Core 版は 1 回の試行で 1 行ずつ報告するので、
    /// どちらかの行は、やり直した試行の中で挿入へ切り替わる）
    /// </summary>
    SaveGone,
}

/// <summary>自分の表への外部キー</summary>
public enum SelfForeignKey
{
    /// <summary>社員の上司（1 対多）</summary>
    Manager,

    /// <summary>社員の後継（1 対 1）</summary>
    Successor,

    /// <summary>
    /// 顧客の紹介元（1 対多）。顧客は代替キー（<c>code</c>）を持つので、EF Core 版の <c>UpdateAsync</c> は代替キーを自分で書く経路を通る
    /// </summary>
    Referrer,
}

/// <summary>自分の表への外部キーを持つ行を、表に依らずに扱う</summary>
internal static class SelfReferencingRow
{
    /// <summary>保存先の行を読む</summary>
    public static async Task<EntityBaseCore> LoadAsync(
        ParityBackend backend,
        SelfForeignKey foreignKey,
        int id,
        CancellationToken ct
    ) =>
        (
            foreignKey == SelfForeignKey.Referrer
                ? (EntityBaseCore?)
                    await backend.Customers.GetByIdAsync(CustomerIdValue.Create(id), ct)
                : await backend
                    .Remote<IEmployeeRemoteRepository>()
                    .GetByIdAsync(IdValue.Create(id), ct)
        ) ?? throw new InvalidOperationException($"{foreignKey}: row {id} is missing.");

    /// <summary>新しい行（どの外部キーも NULL）</summary>
    public static EntityBaseCore New(SelfForeignKey foreignKey, int id, string name = "New") =>
        foreignKey == SelfForeignKey.Referrer
            ? new CustomerRow(id, name).Build()
            : new EmployeeRow(id, name).Build();

    /// <summary>外部キーと親参照を置く（親参照と外部キーは食い違ってよい）</summary>
    public static void Point(
        EntityBaseCore row,
        SelfForeignKey foreignKey,
        int key,
        EntityBaseCore? parent
    )
    {
        switch (foreignKey)
        {
            case SelfForeignKey.Manager:
                ((EmployeeEntity)row).ManagerId = IdValue.Create(key);
                ((EmployeeEntity)row).Manager = (EmployeeEntity?)parent;
                break;

            case SelfForeignKey.Successor:
                ((EmployeeEntity)row).SuccessorId = IdValue.Create(key);
                ((EmployeeEntity)row).Successor = (EmployeeEntity?)parent;
                break;

            case SelfForeignKey.Referrer:
                ((CustomerEntity)row).ReferrerId = CustomerIdValue.Create(key);
                ((CustomerEntity)row).Referrer = (CustomerEntity?)parent;
                break;
        }
    }

    /// <summary>手元の行の列</summary>
    public static string Columns(EntityBaseCore row) =>
        row is CustomerEntity customer
            ? ParityFormat.Customer(customer)
            : ParityFormat.Employee((EmployeeEntity)row);

    /// <summary><c>UpdateAsync</c>・<c>InsertAsync</c>・<c>BulkInsertAsync</c> で 1 行を書く</summary>
    public static async Task<string> WriteAsync(
        ParityBackend backend,
        EntityBaseCore row,
        RowWrite write,
        CancellationToken ct
    ) =>
        row is CustomerEntity customer
            ? await WriteAsync(
                backend.Customers,
                write == RowWrite.BulkInsert ? backend.FullCustomers.BulkInsertAsync : null,
                customer,
                write,
                ct
            )
            : await WriteAsync(
                backend.Remote<IEmployeeRemoteRepository>(),
                write == RowWrite.BulkInsert
                    ? backend.Full<IEmployeeRepository>().BulkInsertAsync
                    : null,
                (EmployeeEntity)row,
                write,
                ct
            );

    private static async Task<string> WriteAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        Func<IEnumerable<TEntity>, CancellationToken, Task<int>>? bulkInsert,
        TEntity row,
        RowWrite write,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, new()
    {
        switch (write)
        {
            case RowWrite.Update:
                return $"updated={await repository.UpdateAsync(row, cancellationToken: ct)}";

            case RowWrite.Insert:
                await repository.InsertAsync(row, ct);

                return "inserted";

            case RowWrite.BulkInsert:
                return $"inserted={await bulkInsert!([row], ct)}";

            default:
                throw new ArgumentOutOfRangeException(nameof(write), write, null);
        }
    }
}

/// <summary>
/// 自分自身を指す行を 1 つの経路で書き、スロットの根に置く。戻り値は書いた結果と、書いた後の手元の列・ナビゲーション
/// </summary>
/// <param name="Slot">置くスロット</param>
/// <param name="Write">経路（更新は行 3 を読んで書き、挿入は新しい行 9、消えた行の更新は保存先に無い行 9 と 10）</param>
/// <param name="ForeignKey">外部キー</param>
/// <param name="Reference">親参照に自分自身を置くか（偽なら空のまま）</param>
/// <param name="Key">外部キーの値（null なら自分の Id）</param>
public sealed record WriteOwnParentOp(
    string Slot,
    RowWrite Write,
    SelfForeignKey ForeignKey,
    bool Reference,
    int? Key
) : ParityOp
{
    public override string Name => $"WriteOwnParent:{ForeignKey}:{Write}";

    public override bool Supports(ParityBackendKind kind) =>
        Write != RowWrite.BulkInsert || !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var isNew = Write is not (RowWrite.Save or RowWrite.Update);
        var id = isNew ? 9 : 3;
        var row = isNew
            ? SelfReferencingRow.New(ForeignKey, id)
            : await SelfReferencingRow.LoadAsync(backend, ForeignKey, id, ct);
        SelfReferencingRow.Point(row, ForeignKey, Key ?? id, Reference ? row : null);

        if (isNew && Write != RowWrite.SaveGone)
        {
            row.MarkAdded();
        }
        else
        {
            row.MarkUpdated();
        }

        backend.Slots[Slot] = row;
        var result = Write switch
        {
            RowWrite.Save or RowWrite.SaveNew =>
                $"rows={await SaveRootAsync(backend, row, new(), ct)}",
            RowWrite.SaveGone => $"rows={await SaveGoneAsync(backend, row, ct)}",
            _ => await SelfReferencingRow.WriteAsync(backend, row, Write, ct),
        };

        return $"{result} {SelfReferencingRow.Columns(row)}"
            + string.Concat(
                ParityFormat
                    .Navigations(row)
                    .Where(navigation => navigation.Rows.Count > 0)
                    .Select(navigation =>
                        $" {navigation.Name}={string.Join(",", navigation.Rows.Select(ParityFormat.KeyOf))}"
                    )
            );
    }

    /// <summary>行 9 と、同じ形で自分を指す行 10 を、insertWhenUpdateMissing の複数形のグラフ保存 1 回で保存する</summary>
    private async Task<int> SaveGoneAsync(
        ParityBackend backend,
        EntityBaseCore row,
        CancellationToken ct
    )
    {
        // 顧客の名前は一意なので、行 9 と分ける
        var other = SelfReferencingRow.New(ForeignKey, 10, "Other");
        SelfReferencingRow.Point(other, ForeignKey, Key ?? 10, Reference ? other : null);
        other.MarkUpdated();

        var options = new ParitySaveOptions(InsertWhenUpdateMissing: true).ToSaveOptions();
        ParityHookRecorder.BeginSave(backend.Hooks);

        return backend.Record(
            row is CustomerEntity customer
                ? await backend.Customers.SaveAsync(
                    [customer, (CustomerEntity)other],
                    options,
                    cancellationToken: ct
                )
                : await backend
                    .Remote<IEmployeeRemoteRepository>()
                    .SaveAsync(
                        [(EmployeeEntity)row, (EmployeeEntity)other],
                        options,
                        cancellationToken: ct
                    )
        );
    }
}

/// <summary>直接の書き込みの結末</summary>
public enum WriteEnding
{
    /// <summary>書けた</summary>
    Written,

    /// <summary>行が無い（<c>UpdateAsync</c> が false を返す）</summary>
    Gone,

    /// <summary>保存先が断る（一意な値の重なり）</summary>
    Refused,

    /// <summary>取り消しの済んだトークンを渡した</summary>
    Cancelled,
}

/// <summary>
/// 自分自身を含む行を両端のナビゲーションに入れた行を、直接の <c>UpdateAsync</c>・<c>InsertAsync</c> で書く。戻り値は結末と、書いた後に
/// 元の形でなくなったナビゲーションの名前（同じインスタンスで、コレクションは同じ行を同じ順に持つこと）
/// </summary>
/// <param name="Write"><see cref="RowWrite.Update"/> か <see cref="RowWrite.Insert"/></param>
/// <param name="ForeignKey"><see cref="SelfForeignKey.Manager"/>（社員）か <see cref="SelfForeignKey.Referrer"/>（顧客）</param>
/// <param name="Ending">結末</param>
/// <param name="Shape">子のコレクションの形</param>
/// <remarks>
/// リモートの 2 つの実装先では、要求の本文を通信の照合（<c>OpenApiWireCheck</c>）が説明書と照らす。1 行だけを扱う口が子の一覧を
/// 送ると、自分自身の位置が <c>null</c> になってスキーマに合わず、赤になる。
/// </remarks>
public sealed record WriteFilledNavigationsOp(
    RowWrite Write,
    SelfForeignKey ForeignKey,
    WriteEnding Ending,
    ParityCollectionShape Shape
) : ParityOp
{
    public override string Name => $"WriteFilledNavigations:{ForeignKey}:{Write}:{Ending}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var row = FilledNavigations.Build(
            ForeignKey,
            Write == RowWrite.Insert || Ending == WriteEnding.Gone ? 9 : 3,
            Ending == WriteEnding.Refused,
            Shape
        );
        var held = FilledNavigations.Held(row);
        string ending;

        try
        {
            ending = await SelfReferencingRow.WriteAsync(
                backend,
                row,
                Write,
                Ending == WriteEnding.Cancelled ? new CancellationToken(canceled: true) : ct
            );
        }
        catch (OperationCanceledException)
        {
            ending = "cancelled";
        }
        catch (Exception exception)
            when (exception is not (NullReferenceException or NotSupportedException))
        {
            ending = "refused";
        }

        return $"{ending} {SelfReferencingRow.Columns(row)} {FilledNavigations.Changed(row, held)}";
    }
}

/// <summary>保存せずに 1 行を照会する口</summary>
public enum RowCheck
{
    /// <summary><c>CheckUniquenessAsync</c></summary>
    Uniqueness,

    /// <summary><c>CheckReferencesAsync</c></summary>
    References,
}

/// <summary>
/// 自分自身を含む行を両端のナビゲーションに入れた行 3 を <c>CheckUniquenessAsync</c>・<c>CheckReferencesAsync</c> で照会する。戻り値は
/// 照会の結果と、照会した後に元の形でなくなったナビゲーションの名前
/// </summary>
/// <param name="Check">照会</param>
/// <param name="ForeignKey"><see cref="SelfForeignKey.Manager"/>（社員）か <see cref="SelfForeignKey.Referrer"/>（顧客）</param>
/// <param name="Shape">子のコレクションの形</param>
/// <remarks>要求の本文を通信の照合が説明書と照らすのは <see cref="WriteFilledNavigationsOp"/> と同じ。</remarks>
public sealed record CheckFilledNavigationsOp(
    RowCheck Check,
    SelfForeignKey ForeignKey,
    ParityCollectionShape Shape
) : ParityOp
{
    public override string Name => $"CheckFilledNavigations:{ForeignKey}:{Check}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var row = FilledNavigations.Build(ForeignKey, 3, takesUsedValue: true, Shape);
        var held = FilledNavigations.Held(row);
        var result = row is CustomerEntity customer
            ? await CheckAsync(backend.Customers, customer, ct)
            : await CheckAsync(
                backend.Remote<IEmployeeRemoteRepository>(),
                (EmployeeEntity)row,
                ct
            );

        return $"{result} {FilledNavigations.Changed(row, held)}";
    }

    private async Task<string> CheckAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        TEntity row,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, new() =>
        Check == RowCheck.Uniqueness
            ? CheckUniquenessOp.Format(await repository.CheckUniquenessAsync(row, ct))
            : CheckReferencesOp.Format(await repository.CheckReferencesAsync(row, ct));
}

/// <summary>自分自身を含む行を両端のナビゲーションに入れた行の組み立てと、ナビゲーションの控え</summary>
public static class FilledNavigations
{
    /// <summary>行を組む（子の一覧は行 4・自分・行 5）</summary>
    /// <param name="foreignKey"><see cref="SelfForeignKey.Manager"/>（社員）か <see cref="SelfForeignKey.Referrer"/>（顧客）</param>
    /// <param name="id">行の Id</param>
    /// <param name="takesUsedValue">一意な列（顧客のコード・社員の後継）に、ほかの行の値を入れるか</param>
    /// <param name="shape">子のコレクションの形</param>
    public static EntityBaseCore Build(
        SelfForeignKey foreignKey,
        int id,
        bool takesUsedValue,
        ParityCollectionShape shape
    )
    {
        var row = SelfReferencingRow.New(foreignKey, id);
        var before = SelfReferencingRow.New(foreignKey, 4);
        var after = SelfReferencingRow.New(foreignKey, 5);
        SelfReferencingRow.Point(row, foreignKey, 4, row);
        EntityBaseCore[] children = [before, row, after];

        if (row is CustomerEntity customer)
        {
            customer.Customers = Shaped<CustomerEntity>(children, shape);

            if (takesUsedValue)
            {
                customer.Code = CodeValue.Create(CustomerRow.DefaultCode(1));
            }
        }
        else
        {
            var employee = (EmployeeEntity)row;
            employee.EmployeesByManager = Shaped<EmployeeEntity>(children, shape);
            employee.EmployeeBySuccessor = employee;
            employee.Mentor = (EmployeeEntity)after;

            // 後継は一意で、行 2 は行 6 の後継
            employee.SuccessorId = IdValue.Create(takesUsedValue ? 2 : 5);
            employee.Successor = employee;
        }

        return row;
    }

    /// <summary>控えた後に元の形でなくなったナビゲーションの名前（<c>changed=[…]</c>）</summary>
    public static string Changed(
        EntityBaseCore row,
        IReadOnlyList<(string Name, object? Value, object[] Rows)> held
    )
    {
        var changed = Held(row)
            .Zip(held)
            .Where(pair =>
                !ReferenceEquals(pair.First.Value, pair.Second.Value)
                || !pair.First.Rows.SequenceEqual(
                    pair.Second.Rows,
                    ReferenceEqualityComparer.Instance
                )
            )
            .Select(pair => pair.First.Name);

        return $"changed=[{string.Join(",", changed)}]";
    }

    /// <summary>行のナビゲーションが持つインスタンスと、コレクションの中の行（持っている順）</summary>
    public static IReadOnlyList<(string Name, object? Value, object[] Rows)> Held(
        EntityBaseCore row
    ) =>
        [
            .. row.GetType()
                .GetProperties()
                .Where(property =>
                    Attribute.IsDefined(property, typeof(NavigationReferenceAttribute))
                )
                .Select(property =>
                {
                    var value = property.GetValue(row);

                    return (
                        property.Name,
                        value,
                        value is IEnumerable<EntityBaseCore> rows ? rows.ToArray<object>() : []
                    );
                }),
        ];

    private static ICollection<TEntity> Shaped<TEntity>(
        EntityBaseCore[] rows,
        ParityCollectionShape shape
    )
        where TEntity : EntityBaseCore
    {
        var items = rows.Cast<TEntity>().ToArray();

        return shape switch
        {
            ParityCollectionShape.List => items.ToList(),
            ParityCollectionShape.Array => items,
            ParityCollectionShape.ReadOnly => items.ToList().AsReadOnly(),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
        };
    }
}

/// <summary>スロットの根（社員）の上司の名前を書き換えて Updated にし、根の名前を変えて Updated にする</summary>
/// <param name="Slot">スロット</param>
/// <param name="ForeignKey">根の <c>manager_id</c> を書き換える値（null なら変えない。親参照と食い違う形を作る）</param>
public sealed record EditManagerReferenceOp(string Slot, int? ForeignKey = null) : ParityOp
{
    public override string Name => "EditManagerReference";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var root = (EmployeeEntity)Root(backend, Slot);

        root.Manager!.EmployeeName = EmployeeNameValue.Create("changed");
        root.Manager.MarkUpdated();

        if (ForeignKey is { } foreignKey)
        {
            root.ManagerId = IdValue.Create(foreignKey);
        }

        root.EmployeeName = EmployeeNameValue.Create("edited");
        root.MarkUpdated();

        return Task.FromResult("edited");
    }
}

/// <summary>スロットの根（社員）を直接の <c>UpdateAsync</c>・<c>InsertAsync</c> で書く経路</summary>
/// <param name="Slot">スロット</param>
/// <param name="Insert">挿入か（偽なら更新）</param>
public sealed record WriteEmployeeRootOp(string Slot, bool Insert) : ParityOp
{
    public override string Name => Insert ? "InsertEmployeeRoot" : "UpdateEmployeeRoot";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var root = (EmployeeEntity)Root(backend, Slot);

        if (Insert)
        {
            await repository.InsertAsync(root, ct);

            return "inserted";
        }

        return $"updated={await repository.UpdateAsync(root, cancellationToken: ct)}";
    }
}

/// <summary>
/// 新しい社員（Added）を組み立て、別のスロットの根を親参照 <c>Manager</c> に入れて、スロットの根に置く（外部キーは行の値のまま）
/// </summary>
/// <param name="Slot">置くスロット</param>
/// <param name="Row">新しい社員</param>
/// <param name="ManagerSlot">上司の行を根に持つスロット</param>
public sealed record NewEmployeeWithManagerOp(string Slot, EmployeeRow Row, string ManagerSlot)
    : ParityOp
{
    public override string Name => "NewEmployeeWithManager";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var employee = (EmployeeEntity)Row.Build();
        employee.MarkAdded();
        employee.Manager = (EmployeeEntity)Root(backend, ManagerSlot);
        backend.Slots[Slot] = employee;

        return Task.FromResult("built");
    }
}

/// <summary>
/// 新しい上司と部下を、部下の親参照 <c>Manager</c> だけに上司を入れて（上司の部下の一覧は空）、全機能面の BulkInsert で入れる
/// （リモートには無い）。スロット <c>b0</c>＝上司・<c>b1</c>＝部下
/// </summary>
/// <param name="Manager">上司</param>
/// <param name="Report">部下（外部キーは行の値のまま。親参照と食い違ってよい）</param>
public sealed record BulkInsertWithManagerOp(EmployeeRow Manager, EmployeeRow Report) : ParityOp
{
    public override string Name => "BulkInsertWithManager";

    public override bool Supports(ParityBackendKind kind) => !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var manager = (EmployeeEntity)Manager.Build();
        var report = (EmployeeEntity)Report.Build();
        manager.MarkAdded();
        report.MarkAdded();
        report.Manager = manager;
        backend.Slots["b0"] = manager;
        backend.Slots["b1"] = report;

        return $"inserted={await backend.Full<IEmployeeRepository>().BulkInsertAsync([manager, report], ct)}";
    }
}

/// <summary>スロットの根（社員）の RowState・上司の外部キーと、入っているナビゲーション・上司の行の RowState</summary>
/// <param name="Slot">スロット</param>
public sealed record EmployeeRootOp(string Slot) : ParityOp
{
    public override string Name => "EmployeeRoot";

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var root = (EmployeeEntity)Root(backend, Slot);

        return Task.FromResult(
            $"{root.RowState} m{root.ManagerId?.Value} {ReadEmployeesOp.Describe(root)}"
                + (root.Manager is { } manager ? $" manager={manager.RowState}" : string.Empty)
        );
    }
}

/// <summary>グラフの中の部下の親参照 <c>Manager</c> が指す行</summary>
public enum ReportManager
{
    /// <summary>空</summary>
    None,

    /// <summary>根</summary>
    Root,

    /// <summary>根のもう 1 人の部下</summary>
    Sibling,

    /// <summary>自分自身</summary>
    Self,
}

/// <summary>
/// 根（社員 1）と部下 2・部下 3（か新しい社員 9）のグラフを組み、対象の部下を根か部下 2 の部下の一覧へ置いて、グラフ保存する。
/// 外部キーは置き場所のとおりで、親参照は <paramref name="Manager"/> の行を指す（置き場所と食い違ってよい）
/// </summary>
/// <param name="Slot">根を置くスロット</param>
/// <param name="UnderSibling">部下 2 の一覧に置くか（偽なら根の一覧）</param>
/// <param name="Manager">対象の部下の親参照が指す行</param>
/// <param name="IsNew">新しい社員か（偽なら社員 3 の更新）</param>
public sealed record SaveReportOp(string Slot, bool UnderSibling, ReportManager Manager, bool IsNew)
    : ParityOp
{
    public override string Name => "SaveReport";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var root = await LoadAsync(1);
        var sibling = await LoadAsync(2);
        var report = IsNew ? (EmployeeEntity)new EmployeeRow(9, "New").Build() : await LoadAsync(3);
        var holder = UnderSibling ? sibling : root;
        root.EmployeesByManager.Add(sibling);
        holder.EmployeesByManager.Add(report);
        report.ManagerId = holder.Id;
        report.Manager = Manager switch
        {
            ReportManager.None => null,
            ReportManager.Root => root,
            ReportManager.Sibling => sibling,
            ReportManager.Self => report,
            _ => throw new InvalidOperationException(Manager.ToString()),
        };

        if (IsNew)
        {
            report.MarkAdded();
        }
        else
        {
            report.MarkUpdated();
        }

        backend.Slots[Slot] = root;

        return $"rows={await SaveRootAsync(backend, root, new(), ct)} m{report.ManagerId?.Value} "
            + $"manager={(report.Manager is { } manager ? ParityFormat.KeyOf(manager) : "none")}";

        async Task<EmployeeEntity> LoadAsync(int id) =>
            await backend.Remote<IEmployeeRemoteRepository>().GetByIdAsync(IdValue.Create(id), ct)
            ?? throw new InvalidOperationException($"employees/{id} is missing.");
    }
}
