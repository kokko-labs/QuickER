using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickER.Runtime;
using QuickER.Runtime.InMemory;
using QuickER.Runtime.Sqlite;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>孫の表が別の子の表を指す 3 段の表で、注文を一括の連鎖の削除で消す</summary>
/// <remarks>行は注文・明細・出荷・内訳の 1 行ずつ（キーは表の並びの順に 1〜4）。</remarks>
internal sealed class GridDeepBulkBackends(GridForeignKeyRule rule)
    : GridDatabase(DdlOf(GridForeignKeyRules.ActionOf(rule)))
{
    private static readonly string[] _tables =
    [
        "deep_orders",
        "deep_lines",
        "deep_shipments",
        "deep_details",
    ];

    /// <summary>4 行を入れ、注文を条件なしの一括の連鎖の削除で消して、答えを読む</summary>
    /// <param name="linesFirst">注文の型が、明細のコレクションを先に宣言しているか</param>
    /// <param name="link">内訳が出荷を参照する形</param>
    /// <returns>消した行の数か、断りの種類と、残った行のキー</returns>
    public Task<(string Answer, string Stored)> DeleteAsync(
        GridBackend backend,
        bool linesFirst,
        SiblingLink link,
        CancellationToken cancellationToken
    ) =>
        (linesFirst, link == SiblingLink.Excluded) switch
        {
            (true, false) => DeleteAsync<DeepOrderLinesFirst<DeepShipment>, DeepShipment>(
                backend,
                link,
                cancellationToken
            ),
            (true, true) => DeleteAsync<
                DeepOrderLinesFirst<DeepShipmentWithExcludedLink>,
                DeepShipmentWithExcludedLink
            >(backend, link, cancellationToken),
            (false, false) => DeleteAsync<DeepOrderShipmentsFirst<DeepShipment>, DeepShipment>(
                backend,
                link,
                cancellationToken
            ),
            _ => DeleteAsync<
                DeepOrderShipmentsFirst<DeepShipmentWithExcludedLink>,
                DeepShipmentWithExcludedLink
            >(backend, link, cancellationToken),
        };

    private static string DdlOf(string action) =>
        "CREATE TABLE deep_orders (row_id INTEGER PRIMARY KEY); "
        + $"CREATE TABLE deep_lines (row_id INTEGER PRIMARY KEY, above_id INTEGER REFERENCES deep_orders (row_id) {action}); "
        + $"CREATE TABLE deep_shipments (row_id INTEGER PRIMARY KEY, above_id INTEGER REFERENCES deep_orders (row_id) {action}); "
        + $"CREATE TABLE deep_details (row_id INTEGER PRIMARY KEY, above_id INTEGER REFERENCES deep_lines (row_id) {action}, "
        + $"link_id INTEGER REFERENCES deep_shipments (row_id) {action})";

    private async Task<(string Answer, string Stored)> DeleteAsync<TOrder, TShipment>(
        GridBackend backend,
        SiblingLink link,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, new()
        where TShipment : DeepShipmentRow, new()
    {
        var store = new InMemoryDataStore();
        int? linked = link == SiblingLink.None ? null : 3;

        if (backend == GridBackend.InMemory)
        {
            var order = new TOrder { RowState = RowState.Added };
            typeof(TOrder).GetProperty("RowId")!.SetValue(order, 1);
            await new HandwrittenRepositories.Memory<TOrder>(store).InsertAsync(
                order,
                cancellationToken
            );
            await new HandwrittenRepositories.Memory<DeepLine<TShipment>>(store).InsertAsync(
                new DeepLine<TShipment>
                {
                    RowId = 2,
                    AboveId = 1,
                    RowState = RowState.Added,
                },
                cancellationToken
            );
            await new HandwrittenRepositories.Memory<TShipment>(store).InsertAsync(
                new TShipment
                {
                    RowId = 3,
                    AboveId = 1,
                    RowState = RowState.Added,
                },
                cancellationToken
            );
            await new HandwrittenRepositories.Memory<DeepDetail<TShipment>>(store).InsertAsync(
                new DeepDetail<TShipment>
                {
                    RowId = 4,
                    AboveId = 2,
                    LinkId = linked,
                    RowState = RowState.Added,
                },
                cancellationToken
            );
        }
        else
        {
            Execute(
                "INSERT INTO deep_orders VALUES (1); INSERT INTO deep_lines VALUES (2, 1); "
                    + $"INSERT INTO deep_shipments VALUES (3, 1); INSERT INTO deep_details VALUES (4, 2, {(linked is null ? "NULL" : "3")})"
            );
        }

        IRepositoryCore<TOrder, int> repository = backend switch
        {
            GridBackend.AdoSqlite => new HandwrittenRepositories.Ado<TOrder>(
                new SqlConnectionFactory(ConnectionString)
            ),
            GridBackend.InMemory => new HandwrittenRepositories.Memory<TOrder>(store),
            GridBackend.EfCoreSqlite when rule == GridForeignKeyRule.Cascade =>
                new HandwrittenRepositories.Ef<
                    TOrder,
                    DeepContext<TOrder, TShipment, GridCascadeRule>
                >(ConnectionString),
            GridBackend.EfCoreSqlite => new HandwrittenRepositories.Ef<
                TOrder,
                DeepContext<TOrder, TShipment, GridClientRule>
            >(ConnectionString),
            _ => throw new InvalidOperationException($"知らない実装先 {backend}"),
        };
        var deleted = 0;
        var save = await ObserveAsync(
            _ => true,
            new GridHookLog(),
            async () =>
                deleted = await repository
                    .Query()
                    .ExecuteDeleteAsync(cascadeDelete: true, cancellationToken),
            backend == GridBackend.InMemory
                ? () => DumpAsync<TOrder, TShipment>(store, cancellationToken)
                : () =>
                    Task.FromResult(
                        Text(
                            _tables.SelectMany(table =>
                                Query($"SELECT row_id FROM {table}", reader => reader.GetInt32(0))
                            )
                        )
                    )
        );
        return (save.IsAccepted ? $"{deleted} 行" : save.Answer, save.Stored);
    }

    private static async Task<string> DumpAsync<TOrder, TShipment>(
        InMemoryDataStore store,
        CancellationToken cancellationToken
    )
        where TOrder : EntityBaseCore, new()
        where TShipment : DeepShipmentRow, new()
    {
        var keys = new List<int>();

        keys.AddRange(
            (
                await new HandwrittenRepositories.Memory<TOrder>(store).GetAllAsync(
                    cancellationToken
                )
            ).Select(_ => 1)
        );
        keys.AddRange(
            (
                await new HandwrittenRepositories.Memory<DeepLine<TShipment>>(store).GetAllAsync(
                    cancellationToken
                )
            ).Select(row => row.RowId)
        );
        keys.AddRange(
            (
                await new HandwrittenRepositories.Memory<TShipment>(store).GetAllAsync(
                    cancellationToken
                )
            ).Select(row => row.RowId)
        );
        keys.AddRange(
            (
                await new HandwrittenRepositories.Memory<DeepDetail<TShipment>>(store).GetAllAsync(
                    cancellationToken
                )
            ).Select(row => row.RowId)
        );
        return Text(keys);
    }

    private static string Text(IEnumerable<int> keys) => string.Join(' ', keys.Order());
}
