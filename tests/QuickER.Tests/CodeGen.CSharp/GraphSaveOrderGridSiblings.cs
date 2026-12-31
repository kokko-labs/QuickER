using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>2 つの子の表を持つ親（子の並びは、型がコレクションを宣言した順）</summary>
internal interface ISiblingOrder<TLine>
    where TLine : SiblingLineRow
{
    int RowId { get; set; }

    string? Name { get; set; }

    List<TLine> Lines { get; set; }

    List<SiblingShipment<TLine>> Shipments { get; set; }
}

/// <summary>明細のコレクションを先に持つ親</summary>
[Table("orders")]
internal sealed class SiblingOrderLinesFirst<TLine> : EntityBaseCore, ISiblingOrder<TLine>
    where TLine : SiblingLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [NavigationReference("orders", "row_id", "lines", "above_id", true, true, false)]
    public List<TLine> Lines { get; set; } = [];

    [NavigationReference("orders", "row_id", "shipments", "above_id", true, true, false)]
    public List<SiblingShipment<TLine>> Shipments { get; set; } = [];
}

/// <summary>出荷のコレクションを先に持つ親</summary>
[Table("orders")]
internal sealed class SiblingOrderShipmentsFirst<TLine> : EntityBaseCore, ISiblingOrder<TLine>
    where TLine : SiblingLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [NavigationReference("orders", "row_id", "shipments", "above_id", true, true, false)]
    public List<SiblingShipment<TLine>> Shipments { get; set; } = [];

    [NavigationReference("orders", "row_id", "lines", "above_id", true, true, false)]
    public List<TLine> Lines { get; set; } = [];
}

/// <summary>参照される側の子（明細）の列</summary>
internal abstract class SiblingLineRow : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }
}

/// <summary>出荷へのリレーションを、グラフ保存の対象から外した明細</summary>
[Table("lines")]
[UniqueConstraint("Name", Name = "UQ_lines_name")]
internal sealed class SiblingLineWithExcludedLink : SiblingLineRow
{
    [NavigationReference("lines", "row_id", "shipments", "link_id", true, false, false)]
    public List<SiblingShipment<SiblingLineWithExcludedLink>> Shipments { get; set; } = [];
}

/// <summary>参照される側の子（明細）</summary>
[Table("lines")]
[UniqueConstraint("Name", Name = "UQ_lines_name")]
internal sealed class SiblingLine : SiblingLineRow
{
    [NavigationReference("lines", "row_id", "shipments", "link_id", true, true, false)]
    public List<SiblingShipment<SiblingLine>> Shipments { get; set; } = [];
}

/// <summary>出荷が明細を参照する形（一括の連鎖の削除の水準）</summary>
internal enum SiblingLink
{
    /// <summary>参照しない</summary>
    None,

    /// <summary>グラフ保存が辿るリレーションで参照する</summary>
    Saved,

    /// <summary>グラフ保存の対象から外したリレーションで参照する</summary>
    Excluded,
}

/// <summary>もう一方の子（明細）を参照する子（出荷）</summary>
[Table("shipments")]
internal sealed class SiblingShipment<TLine> : EntityBaseCore
    where TLine : SiblingLineRow
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }

    [Column("link_id")]
    public int? LinkId { get; set; }

    [NavigationReference("lines", "row_id", "shipments", "link_id", false, false, true)]
    public TLine? Line { get; set; }
}

/// <summary>
/// 根 1 行と子の組を、子が 2 つの表に分かれる型へ写して保存する（参照を持つ子を出荷、ほかを明細とする）
/// </summary>
/// <remarks>
/// 出荷は注文の直下にだけ置く。先に並ぶ子が出荷の組は、出荷のコレクションを先に宣言した親で保存する。
/// 1 つの表の網では利用者が並びを選べるが、ここでは並びを型が決める。
/// </remarks>
internal sealed class GridSiblingBackends(GridForeignKeyRule rule)
    : GridWorld(
        rule,
        action =>
            "CREATE TABLE orders (row_id INTEGER PRIMARY KEY, name TEXT NOT NULL); "
            + $"CREATE TABLE lines (row_id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, above_id INTEGER REFERENCES orders (row_id) {action}); "
            + $"CREATE TABLE shipments (row_id INTEGER PRIMARY KEY, name TEXT NOT NULL, above_id INTEGER REFERENCES orders (row_id) {action}, "
            + $"link_id INTEGER REFERENCES lines (row_id) {action})"
    )
{
    /// <summary>写せる組（根の下に子が 2 行あり、片方の子だけがもう一方を参照するか、参照していた）</summary>
    /// <remarks>名前は、保存先の行は元のまま、新しい行は空いている名前だけにする（名前の受け渡しは <see cref="HandoverCases"/> が作る）。</remarks>
    public static IEnumerable<GridCase> Cases() =>
        GraphSaveOrderGrid.All(3).Where(gridCase => IsBuilt(gridCase.Rows));

    /// <summary>
    /// 注文 1・明細 2・出荷 1 の組のうち、明細がもう一方の明細の名前を取り、出荷がどちらかの明細を指すか指していたものの全部
    /// </summary>
    /// <remarks>
    /// 一意な値は表ごとなので、受け渡しは表をまたがない。1 つの表の中の受け渡しと、ほかの表からの参照が重なる形だけを作る。
    /// </remarks>
    public static IEnumerable<GridCase> HandoverCases()
    {
        foreach (var shipment in new[] { 1, 3 })
        {
            var (first, second) = shipment == 1 ? (2, 3) : (1, 2);

            // 名前の持ち主は保存先にある明細なので、注文も保存先にある
            foreach (var root in new[] { RowState.Updated, RowState.Unchanged })
            {
                foreach (var one in Lines(second))
                {
                    foreach (var other in Lines(first))
                    {
                        // 取る名前は保存先の行が持つものに限り、2 行が同じ名前を書かない
                        if (
                            (one.TakenFrom < 0 && other.TakenFrom < 0)
                            || (one.TakenFrom >= 0 && !other.IsStored)
                            || (other.TakenFrom >= 0 && !one.IsStored)
                        )
                        {
                            continue;
                        }

                        foreach (
                            var sent in Shipments([
                                .. new[] { (first, one), (second, other) }
                                    .Where(pair => pair.Item2.IsStored)
                                    .Select(pair => pair.Item1),
                            ])
                        )
                        {
                            var rows = new GridRow[4];
                            rows[0] = new(root, -1, -1, GridName.Kept, -1);
                            rows[first] = one;
                            rows[second] = other;
                            rows[shipment] = sent;
                            yield return new GridCase(rows);
                        }
                    }
                }
            }

            IEnumerable<GridRow> Lines(int sibling) =>
                [
                    new(RowState.Added, 0, -1, GridName.Free, -1),
                    new(RowState.Added, 0, -1, GridName.Taken, sibling),
                    new(RowState.Updated, 0, 0, GridName.Kept, -1),
                    new(RowState.Updated, 0, 0, GridName.Free, -1),
                    new(RowState.Updated, 0, 0, GridName.Taken, sibling),
                    new(RowState.Unchanged, 0, 0, GridName.Kept, -1),
                    new(RowState.Removed, 0, 0, GridName.Kept, -1),
                ];

            IEnumerable<GridRow> Shipments(int[] stored)
            {
                foreach (var link in new[] { first, second })
                {
                    yield return new(RowState.Added, 0, -1, GridName.Free, -1, link);
                }

                foreach (var link in new[] { -1, first, second })
                {
                    foreach (var storedLink in stored.Prepend(-1))
                    {
                        if (link >= 0 || storedLink >= 0)
                        {
                            yield return new(
                                RowState.Updated,
                                0,
                                0,
                                GridName.Kept,
                                -1,
                                link,
                                storedLink
                            );
                        }
                    }
                }

                foreach (var storedLink in stored)
                {
                    yield return new(
                        RowState.Unchanged,
                        0,
                        0,
                        GridName.Kept,
                        -1,
                        storedLink,
                        storedLink
                    );
                    yield return new(
                        RowState.Removed,
                        0,
                        0,
                        GridName.Kept,
                        -1,
                        storedLink,
                        storedLink
                    );
                }
            }
        }
    }

    public override Task<GridSave> SaveAsync(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    ) =>
        ShipmentOf(gridCase.Rows) == 1
            ? SaveAsync<SiblingOrderShipmentsFirst<SiblingLine>, SiblingLine>(
                backend,
                gridCase,
                cancellationToken
            )
            : SaveAsync<SiblingOrderLinesFirst<SiblingLine>, SiblingLine>(
                backend,
                gridCase,
                cancellationToken
            );

    private static bool IsBuilt(IReadOnlyList<GridRow> rows) =>
        rows[0] is { Above: -1, StoredAbove: -1, Link: -1, StoredLink: -1 }
        && rows.Skip(1).All(row => row.Above == 0 && row.StoredAbove == (row.IsStored ? 0 : -1))
        && rows.All(row => row.Name == (row.IsStored ? GridName.Kept : GridName.Free))
        && rows.All(row => row.Link != 0 && row.StoredLink != 0)
        && rows.Count(row => row.Link > 0 || row.StoredLink > 0) == 1;

    private static int ShipmentOf(IReadOnlyList<GridRow> rows) =>
        rows[1].Link > 0 || rows[1].StoredLink > 0 ? 1 : rows.Count - 1;

    private async Task<GridSave> SaveAsync<TOrder, TLine>(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new()
    {
        var log = new GridHookLog();
        var hooks = new SaveHookRegistry()
            .Add(new GridRecorder<TOrder>(log, row => row.RowId))
            .Add(new GridRecorder<TLine>(log, row => row.RowId))
            .Add(new GridRecorder<SiblingShipment<TLine>>(log, row => row.RowId));
        var store = new InMemoryDataStore();

        if (backend == GridBackend.InMemory)
        {
            await SeedAsync<TOrder, TLine>(store, gridCase, cancellationToken);
        }
        else
        {
            Seed(gridCase.Rows);
        }

        var repository = Repository<TOrder, TLine>(backend, store, hooks);
        var order = Order<TOrder, TLine>(gridCase.Rows[0].State, gridCase.NameOf(0));
        var shipmentRow = ShipmentOf(gridCase.Rows);

        for (var index = 1; index < gridCase.Rows.Count; index++)
        {
            var row = gridCase.Rows[index];

            if (index == shipmentRow)
            {
                order.Shipments.Add(
                    Shipment<TLine>(index, gridCase.NameOf(index), row.Above, row.Link, row.State)
                );
            }
            else
            {
                order.Lines.Add(Line<TLine>(index, gridCase.NameOf(index), row.Above, row.State));
            }
        }

        return await ObserveAsync(
            IsWritten(gridCase),
            log,
            () => repository.SaveAsync(order, cancellationToken: cancellationToken),
            backend == GridBackend.InMemory
                ? () => DumpAsync<TOrder, TLine>(store, cancellationToken)
                : () => Task.FromResult(DumpDatabase())
        );
    }

    /// <summary>
    /// 注文・明細・出荷を 1 行ずつ入れ、注文を条件なしの一括の連鎖の削除（<c>ExecuteDeleteAsync</c>）で消して、答えを読む
    /// </summary>
    /// <param name="linesFirst">注文の型が、明細のコレクションを先に宣言しているか</param>
    /// <param name="link">出荷が明細を参照する形</param>
    /// <returns>消した行の数か、断りの種類（<see cref="GridSave.Answer"/> と同じ書き方）と、残った行</returns>
    public Task<(string Answer, string Stored)> DeleteInBulkAsync(
        GridBackend backend,
        bool linesFirst,
        SiblingLink link,
        CancellationToken cancellationToken
    ) =>
        link == SiblingLink.Excluded
            ? DeleteInBulkAsync<SiblingLineWithExcludedLink>(
                backend,
                linesFirst,
                link,
                cancellationToken
            )
            : DeleteInBulkAsync<SiblingLine>(backend, linesFirst, link, cancellationToken);

    private Task<(string Answer, string Stored)> DeleteInBulkAsync<TLine>(
        GridBackend backend,
        bool linesFirst,
        SiblingLink link,
        CancellationToken cancellationToken
    )
        where TLine : SiblingLineRow, new()
    {
        // 網の組と同じく、先に並ぶ子が出荷か明細かを番号で決める
        var shipment = new GridRow(RowState.Unchanged, 0, 0, GridName.Kept, -1);
        var line = shipment;
        var lineAt = linesFirst ? 1 : 2;
        shipment =
            link == SiblingLink.None
                ? shipment
                : shipment with
                {
                    Link = lineAt,
                    StoredLink = lineAt,
                };
        var root = new GridRow(RowState.Unchanged, -1, -1, GridName.Kept, -1);
        return linesFirst
            ? DeleteInBulkAsync<SiblingOrderLinesFirst<TLine>, TLine>(
                backend,
                new GridCase([root, line, shipment]),
                cancellationToken
            )
            : DeleteInBulkAsync<SiblingOrderShipmentsFirst<TLine>, TLine>(
                backend,
                new GridCase([root, shipment, line]),
                cancellationToken
            );
    }

    private async Task<(string Answer, string Stored)> DeleteInBulkAsync<TOrder, TLine>(
        GridBackend backend,
        GridCase gridCase,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new()
    {
        var store = new InMemoryDataStore();

        if (backend == GridBackend.InMemory)
        {
            await SeedAsync<TOrder, TLine>(store, gridCase, cancellationToken);
        }
        else
        {
            Seed(gridCase.Rows);
        }

        var deleted = 0;
        var save = await ObserveAsync(
            IsWritten(gridCase),
            new GridHookLog(),
            async () =>
                deleted = await Repository<TOrder, TLine>(backend, store, new SaveHookRegistry())
                    .Query()
                    .ExecuteDeleteAsync(cascadeDelete: true, cancellationToken),
            backend == GridBackend.InMemory
                ? () => DumpAsync<TOrder, TLine>(store, cancellationToken)
                : () => Task.FromResult(DumpDatabase())
        );
        return (save.IsAccepted ? $"{deleted} 行" : save.Answer, save.Stored);
    }

    private IRepositoryCore<TOrder, int> Repository<TOrder, TLine>(
        GridBackend backend,
        InMemoryDataStore store,
        ISaveHookRegistry hooks
    )
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new()
    {
        return backend switch
        {
            GridBackend.AdoSqlite => new HandwrittenRepositories.Ado<TOrder>(
                new SqlConnectionFactory(ConnectionString),
                hooks
            ),
            GridBackend.InMemory => new HandwrittenRepositories.Memory<TOrder>(store, hooks),
            GridBackend.EfCoreSqlite when Rule == GridForeignKeyRule.Cascade =>
                new HandwrittenRepositories.Ef<
                    TOrder,
                    SiblingContext<TOrder, TLine, GridCascadeRule>
                >(ConnectionString, hooks),
            GridBackend.EfCoreSqlite => new HandwrittenRepositories.Ef<
                TOrder,
                SiblingContext<TOrder, TLine, GridClientRule>
            >(ConnectionString, hooks),
            _ => throw new InvalidOperationException($"知らない実装先 {backend}"),
        };
    }

    private static async Task SeedAsync<TOrder, TLine>(
        InMemoryDataStore store,
        GridCase gridCase,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new()
    {
        var orders = new HandwrittenRepositories.Memory<TOrder>(store);
        var lines = new HandwrittenRepositories.Memory<TLine>(store);
        var shipments = new HandwrittenRepositories.Memory<SiblingShipment<TLine>>(store);

        foreach (var (row, index) in gridCase.Rows.Select((row, index) => (row, index)))
        {
            if (!row.IsStored)
            {
                continue;
            }

            await (
                index == 0
                    ? orders.InsertAsync(Order<TOrder, TLine>(RowState.Added, 0), cancellationToken)
                : index == ShipmentOf(gridCase.Rows)
                    ? shipments.InsertAsync(
                        Shipment<TLine>(
                            index,
                            index,
                            row.StoredAbove,
                            row.StoredLink,
                            RowState.Added
                        ),
                        cancellationToken
                    )
                : lines.InsertAsync(
                    Line<TLine>(index, index, row.StoredAbove, RowState.Added),
                    cancellationToken
                )
            );
        }
    }

    private static async Task<string> DumpAsync<TOrder, TLine>(
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new()
    {
        var orders = new HandwrittenRepositories.Memory<TOrder>(store);
        var lines = new HandwrittenRepositories.Memory<TLine>(store);
        var shipments = new HandwrittenRepositories.Memory<SiblingShipment<TLine>>(store);
        return Dump(
            (await orders.GetAllAsync(cancellationToken))
                .Select(row => (row.RowId, row.Name, (int?)null, (int?)null))
                .Concat(
                    (await lines.GetAllAsync(cancellationToken)).Select(row =>
                        (row.RowId, row.Name, row.AboveId, (int?)null)
                    )
                )
                .Concat(
                    (await shipments.GetAllAsync(cancellationToken)).Select(row =>
                        (row.RowId, row.Name, row.AboveId, row.LinkId)
                    )
                )
        );
    }

    private static TOrder Order<TOrder, TLine>(RowState state, int name)
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>, new()
        where TLine : SiblingLineRow, new() =>
        new()
        {
            RowId = 1,
            Name = GridPlan.NameText(name),
            RowState = state,
        };

    private static TLine Line<TLine>(int row, int name, int above, RowState state)
        where TLine : SiblingLineRow, new() =>
        new()
        {
            RowId = row + 1,
            Name = GridPlan.NameText(name),
            AboveId = KeyOrNull(above),
            RowState = state,
        };

    private static SiblingShipment<TLine> Shipment<TLine>(
        int row,
        int name,
        int above,
        int link,
        RowState state
    )
        where TLine : SiblingLineRow =>
        new()
        {
            RowId = row + 1,
            Name = GridPlan.NameText(name),
            AboveId = KeyOrNull(above),
            LinkId = KeyOrNull(link),
            RowState = state,
        };

    /// <summary>前の組の行を消し、保存の前の行を入れる（明細は、参照する出荷より先に入れる）</summary>
    private void Seed(IReadOnlyList<GridRow> rows)
    {
        var shipment = ShipmentOf(rows);
        var sql = new List<string>
        {
            "DELETE FROM shipments",
            "DELETE FROM lines",
            "DELETE FROM orders",
        };

        int[] order =
        [
            0,
            .. Enumerable.Range(1, rows.Count - 1).Where(row => row != shipment),
            shipment,
        ];

        foreach (var row in order.Where(row => rows[row].IsStored))
        {
            var (table, references) =
                row == 0 ? ("orders", "")
                : row == shipment
                    ? (
                        "shipments",
                        $", {KeyText(rows[row].StoredAbove)}, {KeyText(rows[row].StoredLink)}"
                    )
                : ("lines", $", {KeyText(rows[row].StoredAbove)}");
            sql.Add(
                $"INSERT INTO {table} VALUES ({KeyText(row)}, '{GridPlan.NameText(row)}'{references})"
            );
        }

        Execute(string.Join("; ", sql));
    }

    /// <summary>行の番号を、SQL に書くキーへ直す（-1 は NULL）</summary>
    private static string KeyText(int row) =>
        KeyOrNull(row)?.ToString(CultureInfo.InvariantCulture) ?? "NULL";

    private string DumpDatabase() =>
        Dump(
            Query(
                "SELECT row_id, name, NULL, NULL FROM orders UNION ALL SELECT row_id, name, above_id, NULL FROM lines "
                    + "UNION ALL SELECT row_id, name, above_id, link_id FROM shipments",
                reader =>
                    (
                        reader.GetInt32(0),
                        (string?)reader.GetString(1),
                        reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2),
                        reader.IsDBNull(3) ? (int?)null : reader.GetInt32(3)
                    )
            )
        );

    /// <summary>2 つの子の表の文脈（モデルは文脈の型ごとに控えられるので、親と設定ごとに型を分ける）</summary>
    private sealed class SiblingContext<TOrder, TLine, TRule>(
        DbContextOptions<SiblingContext<TOrder, TLine, TRule>> options
    ) : DbContext(options)
        where TOrder : EntityBaseCore, ISiblingOrder<TLine>
        where TLine : SiblingLineRow
        where TRule : IGridDeleteRule
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var order = HandwrittenRepositories.Plain(modelBuilder.Entity<TOrder>());
            order.Property(nameof(ISiblingOrder<TLine>.RowId)).ValueGeneratedNever();
            order
                .HasMany<TLine>(nameof(ISiblingOrder<TLine>.Lines))
                .WithOne()
                .HasForeignKey(row => row.AboveId)
                .OnDelete(TRule.Behavior);
            order
                .HasMany<SiblingShipment<TLine>>(nameof(ISiblingOrder<TLine>.Shipments))
                .WithOne()
                .HasForeignKey(row => row.AboveId)
                .OnDelete(TRule.Behavior);
            var line = HandwrittenRepositories.Plain(modelBuilder.Entity<TLine>());
            line.Property(row => row.RowId).ValueGeneratedNever();
            line.HasIndex(row => row.Name).IsUnique();
            var shipment = HandwrittenRepositories.Plain(
                modelBuilder.Entity<SiblingShipment<TLine>>()
            );
            shipment.Property(row => row.RowId).ValueGeneratedNever();
            line.HasMany<SiblingShipment<TLine>>(nameof(SiblingLine.Shipments))
                .WithOne(row => row.Line)
                .HasForeignKey(row => row.LinkId)
                .OnDelete(TRule.Behavior);
        }
    }
}
