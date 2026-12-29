using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Tests.Integration.Dialects;

/// <summary>図のスキーマの名前を渡した取込の行：DB のスキーマと、渡す名前と、期待</summary>
/// <param name="Id">行の Id</param>
/// <param name="CaseSensitive">大文字小文字を区別する DB か（SQL Server の照合順序。PostgreSQL は常に区別する）</param>
/// <param name="Schemas">表 <c>t</c> を 1 つずつ置くスキーマ（既定のスキーマには、いつも表 <c>t</c> がある）</param>
/// <param name="TableSchema">取込へ渡す図のスキーマの名前（<c>null</c> は指定なし）</param>
/// <param name="Expected">取り込んだ表の名前（<c>null</c> なら、スキーマの名前を名指しして止まる）</param>
/// <param name="Dropped">大文字小文字だけ違う名前がぶつかって取り込まず、警告が名指しする表（図が指すスキーマの表 <c>t</c> が残る）</param>
public sealed record TableSchemaImportRow(
    string Id,
    bool CaseSensitive,
    string[] Schemas,
    string? TableSchema,
    string[]? Expected,
    string? Dropped = null
)
{
    /// <inheritdoc/>
    public override string ToString() => Id;
}

/// <summary>図のスキーマの名前を渡した取込の、2 方言で共有する照合</summary>
internal static class TableSchemaImportAssertions
{
    /// <summary>行の期待どおりに取り込むか、スキーマの名前を名指しして止まる</summary>
    /// <param name="row">行</param>
    /// <param name="import">取込（渡す図のスキーマの名前を受ける）</param>
    public static async Task ShouldMatchAsync(
        TableSchemaImportRow row,
        Func<string?, Task<SchemaImportResult>> import
    )
    {
        if (row.Expected is null)
        {
            var refused = await import
                .Invoking(run => run(row.TableSchema))
                .Should()
                .ThrowAsync<InvalidOperationException>();
            refused.Which.Message.Should().Contain(row.TableSchema!);
            return;
        }

        var result = await import(row.TableSchema);
        result.Entities.Select(e => e.TableName).Should().BeEquivalentTo(row.Expected);
        result
            .Warnings.Where(w => w.Kind == SchemaImportWarningKind.TableNameCollision)
            .Select(w => (w.TableName, w.Subject, w.Detail))
            .Should()
            .Equal(row.Dropped is { } dropped ? [(dropped, dropped, "t")] : []);
    }

    /// <summary>
    /// 修飾の無い表だけの、取込の結果の行（表・列・キー・外部キー・説明・既定値・警告・データベースにだけある物）
    /// </summary>
    public static IReadOnlyList<string> Describe(SchemaImportResult result)
    {
        var tables = result.Entities.Where(e => !e.TableName.Contains('.')).ToDictionary(e => e.Id);
        var lines = new List<string>();

        foreach (var entity in tables.Values)
        {
            lines.Add($"table {entity.TableName} // {entity.Description}");
            lines.AddRange(
                entity.Columns.Select(c =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"column {entity.TableName}.{c.Name} {c.DataType} pk={c.IsPrimaryKey} null={c.IsNullable} computed={c.IsComputed} // {c.Description}"
                    )
                )
            );
            lines.Add(
                $"key {entity.TableName} ({string.Join(", ", entity.GetPrimaryKeyColumnsInOrder().Select(c => c.Name))})"
            );
            lines.AddRange(
                entity.UniqueConstraints.Select(u =>
                    $"unique {entity.TableName} {u.Name} ({string.Join(", ", u.ColumnIds.Select(id => entity.Columns.Single(c => c.Id == id).Name))})"
                )
            );
        }

        lines.AddRange(
            result
                .Relationships.Where(r => tables.ContainsKey(r.TargetEntityId))
                .Select(r =>
                    $"fk {tables[r.TargetEntityId].TableName} {r.ConstraintName} -> {result.Entities.Single(e => e.Id == r.SourceEntityId).TableName} pairs={r.ColumnPairs.Count} delete={r.OnDelete}"
                )
        );
        lines.AddRange(
            result
                .PrimaryKeyNames.Where(n => !n.Table.Contains('.'))
                .Select(n => $"key name {n.Table} {n.Name}")
        );
        lines.AddRange(
            result
                .ColumnDefaults.Where(d => !d.TableName.Contains('.'))
                .Select(d => $"default {d.TableName}.{d.ColumnName}")
        );
        lines.AddRange(
            result
                .Warnings.Where(w => !w.TableName.StartsWith("dbo.", StringComparison.Ordinal))
                .Select(w => $"warning {w.Kind} {w.TableName} {w.Subject} {w.Detail}")
        );
        lines.AddRange(
            (result.DatabaseObjects ?? [])
                .Where(o => tables.ContainsKey(o.Table.Id))
                .Select(o =>
                    $"objects {o.Table.TableName} {DatabaseObjectImportTestsBase.Describe(o.Objects)}"
                )
        );

        return [.. lines.Order(StringComparer.Ordinal)];
    }
}
