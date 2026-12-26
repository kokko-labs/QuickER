using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.Steps;

namespace QuickER.Provider;

/// <summary>
/// 図の列に型があるか（型の無い列を作れない方言の、DDL・同期スクリプトの列の定義へ出せるか）を判定する
/// </summary>
/// <remarks>
/// <para>
/// 図には型の無い列が入り得る（型の無い DBML や Excel 定義書・編集の途中の列。SQLite の DB の型の無い列は取込が BLOB にする）。SQLite は型の無い列を作れるが、
/// ほかの 4 方言は構文エラーで断り、暗黙コミットの方言では前の文が適用されたまま残る。
/// </para>
/// <para>
/// DDL は入口（<see cref="Validate(ErDiagram)"/>）で図全体を止め、同期は計画（<see cref="SyncPlanner"/>）がその列を書く項目だけを外して
/// <see cref="SyncPlanWarningKind.ColumnWithoutType"/> で名指しする。同期スクリプトの入口（<see cref="Validate(SyncPlan)"/>）は、計画を経ずに
/// 組んだ計画への二重の守り。SQLite の生成器はどちらの入口も呼ばない。型の表記が安全か（<see cref="SqlTypeText.IsSafe"/>）とは別の判定
/// （空の型は注入にならないので、あちらは通す）。
/// </para>
/// </remarks>
public static class SqlColumnTypePresence
{
    /// <summary>列に型が無いか（空か空白だけ）</summary>
    /// <param name="column">列</param>
    public static bool HasNoType(Column column) => string.IsNullOrWhiteSpace(column.DataType);

    /// <summary>図に型の無い列があれば名指しで例外を投げる（DDL 生成の入口）</summary>
    /// <param name="diagram">図</param>
    /// <exception cref="InvalidOperationException">型の無い列がある場合</exception>
    public static void Validate(ErDiagram diagram) =>
        Validate(
            diagram.Entities.SelectMany(entity =>
                entity.Columns.Select(column => (entity.TableName, column))
            )
        );

    /// <summary>実行計画に型の無い列を書く文があれば名指しで例外を投げる（同期スクリプトの入口）</summary>
    /// <remarks>列の定義を書く文は、表を作る文・列を足す文・列を変える文の 3 つ（逐次 DDL の方言）。</remarks>
    /// <param name="plan">実行計画</param>
    /// <exception cref="InvalidOperationException">型の無い列を書く文がある場合</exception>
    public static void Validate(SyncPlan plan) =>
        Validate(
            plan.Steps.SelectMany<SyncStep, (string, Column)>(step =>
                step switch
                {
                    CreateTableStep create => create.Definition.Columns.Select(column =>
                        (create.TableName, column)
                    ),
                    AddColumnStep add => [(add.TableName, add.Column)],
                    AlterColumnStep alter => [(alter.TableName, alter.Column)],
                    _ => [],
                }
            )
        );

    /// <summary>型の無い列を「表.列」で並べて例外を投げる（例外文は英語が正本）</summary>
    /// <remarks>名前の改行・制御文字は先に <see cref="SqlNameText"/> が断るので、名前をそのまま載せる。</remarks>
    private static void Validate(IEnumerable<(string TableName, Column Column)> columns)
    {
        var names = columns
            .Where(pair => HasNoType(pair.Column))
            .Select(pair => $"'{pair.TableName}.{pair.Column.Name}'")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (names.Count > 0)
        {
            throw new InvalidOperationException(
                "The following columns have no data type: "
                    + string.Join(", ", names)
                    + ". Set a data type for each of them in the diagram."
            );
        }
    }
}
