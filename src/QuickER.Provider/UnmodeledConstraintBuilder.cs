using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Provider;

/// <summary>
/// カタログの行（制約の列 1 本ごとに 1 行・制約の中の並びの順）から、図に入らない制約（<see cref="UnmodeledConstraint"/>）を組み立てる
/// </summary>
/// <remarks>
/// 名指しする表は取り込んだ表（<see cref="SchemaTableEntry.TryGetExact"/>）だけ。大文字小文字だけ違うために衝突して捨てた表や、取込から
/// 除外した表の制約を、採用した表の制約として数えない。
/// </remarks>
/// <param name="tables">取り込んだ表</param>
public sealed class UnmodeledConstraintBuilder(IReadOnlyDictionary<string, SchemaTableEntry> tables)
{
    private readonly List<Pending> _constraints = [];
    private readonly Dictionary<(string? Schema, string Table, string Name), Pending> _byName = [];

    /// <summary>カタログの 1 行を足す</summary>
    /// <param name="kind">制約の種類</param>
    /// <param name="schema">制約を持つ表のスキーマ・データベース（取込の範囲の表なら <c>null</c>）</param>
    /// <param name="table">制約を持つ表（DB の綴り）</param>
    /// <param name="name">制約の名前（DB の綴り）</param>
    /// <param name="column">制約の列（DB の綴り）</param>
    /// <param name="referencedTable">参照先の表（取込の範囲の表。範囲の外か、外部キーでなければ <c>null</c>）</param>
    /// <param name="referencedColumn">参照する列（同上）</param>
    public void Add(
        ConstraintNameKind kind,
        string? schema,
        string table,
        string name,
        string column,
        string? referencedTable,
        string? referencedColumn
    )
    {
        if (!_byName.TryGetValue((schema, table, name), out var pending))
        {
            pending = new Pending(kind, schema, table, name, referencedTable);
            _byName[(schema, table, name)] = pending;
            _constraints.Add(pending);
        }

        pending.Columns.Add(column);

        if (referencedColumn is not null)
        {
            pending.ReferencedColumns.Add(referencedColumn);
        }
    }

    /// <summary>取り込んだ表に関わる制約を、足した順に返す</summary>
    public IReadOnlyList<UnmodeledConstraint> Build() =>
        [.. _constraints.Select(Resolve).OfType<UnmodeledConstraint>()];

    private UnmodeledConstraint? Resolve(Pending pending)
    {
        var owner = ImportedName(pending.Schema is null ? pending.Table : null);
        var referenced = ImportedName(pending.ReferencedTable);

        // 取り込んだ表の制約でも、取り込んだ表を参照する外部キーでもない
        if (pending.Schema is null ? owner is null : referenced is null)
        {
            return null;
        }

        return new UnmodeledConstraint(
            pending.Kind,
            pending.Schema,
            owner ?? pending.Table,
            pending.Name,
            pending.Columns,
            referenced,
            referenced is null ? [] : pending.ReferencedColumns
        );
    }

    /// <summary>取り込んだ表の図での名前（取り込んでいなければ <c>null</c>）</summary>
    private string? ImportedName(string? table) =>
        table is not null && SchemaTableEntry.TryGetExact(tables, table, out var entry)
            ? entry.Entity.TableName
            : null;

    private sealed record Pending(
        ConstraintNameKind Kind,
        string? Schema,
        string Table,
        string Name,
        string? ReferencedTable
    )
    {
        public List<string> Columns { get; } = [];

        public List<string> ReferencedColumns { get; } = [];
    }
}
