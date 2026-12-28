using System.Globalization;
using QuickER.Model;
using QuickER.ViewModels;

namespace QuickER.Tests.TestSupport;

/// <summary>データベースにだけある物の一覧（<see cref="TableDatabaseObjects"/>）の見本と、一覧どうしの比べ方</summary>
/// <remarks>
/// 図の編集・ツール・文書の読み書きの各エンジンが、図のテーブル全部に見本を付けて流し、どの操作の後もテーブルの Id と一緒に残ることを見る。
/// 見本はテーブルの Id を名前に含むので、別のテーブルへ移った一覧も食い違いになる。
/// </remarks>
internal static class DatabaseObjectSamples
{
    /// <summary>1 つのテーブルの見本（一意のインデックスと、名前を持たない既定値の列）</summary>
    /// <param name="tableId">テーブルの Id</param>
    public static TableDatabaseObjects Of(Guid tableId) =>
        new()
        {
            ReadAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            Dbms = "sqlserver",
            Objects =
            [
                new()
                {
                    Kind = DatabaseObjectKind.Index,
                    Name = $"ix_{tableId:N}",
                    Columns = ["A", "B"],
                    IsUnique = true,
                },
                new() { Kind = DatabaseObjectKind.ColumnDefault, Columns = ["B"] },
            ],
        };

    /// <summary>図の全部のテーブルに見本を付け、付けた一覧を返す（未保存の印と Undo の履歴には触らない）</summary>
    /// <param name="vm">対象の図</param>
    public static Dictionary<Guid, TableDatabaseObjects> Attach(MainViewModel vm)
    {
        foreach (var entity in vm.Entities)
        {
            entity.DatabaseObjects = Of(entity.Id);
        }

        return vm.Entities.ToDictionary(entity => entity.Id, entity => entity.DatabaseObjects!);
    }

    /// <summary>付けた一覧が、図に残るテーブルにだけそのまま残っているか（食い違えば文・合えば null）</summary>
    /// <param name="attached">付けた一覧</param>
    /// <param name="tables">今の図のテーブルの Id（付けた後に足したテーブルは一覧を持たない）</param>
    /// <param name="actual">今の図の一覧</param>
    public static string? Problem(
        IReadOnlyDictionary<Guid, TableDatabaseObjects> attached,
        IEnumerable<Guid> tables,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? actual
    ) =>
        Difference(
            tables.Where(attached.ContainsKey).ToDictionary(id => id, id => attached[id]),
            actual
        );

    /// <summary>2 つの一覧の食い違い（読み取った日時まで比べる。合えば null）</summary>
    /// <param name="expected">期待（null は空と同じ）</param>
    /// <param name="actual">実際（null は空と同じ）</param>
    public static string? Difference(
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? expected,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? actual
    )
    {
        var (left, right) = (Lines(expected), Lines(actual));

        return left.SequenceEqual(right, StringComparer.Ordinal)
            ? null
            : $"データベースにだけある物の一覧が違う（期待 [{string.Join(" / ", left)}]・実際 [{string.Join(" / ", right)}]）";
    }

    /// <summary>一覧を 1 件 1 行で書く（テーブルの Id の順）</summary>
    private static List<string> Lines(IReadOnlyDictionary<Guid, TableDatabaseObjects>? tables) =>
        (tables ?? new Dictionary<Guid, TableDatabaseObjects>())
            .OrderBy(pair => pair.Key)
            .SelectMany(pair =>
                pair.Value.Objects.Select(item =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{pair.Key} {pair.Value.Dbms} {pair.Value.ReadAt:O} {item.Kind} {item.Name} [{string.Join(",", item.Columns)}] {item.IsUnique} {item.IsPartial} {item.HasExpression} {item.IsDisabled} {item.OtherTable}"
                    )
                )
            )
            .ToList();
}
