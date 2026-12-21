using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>エンティティ・リレーションの構造を表す署名文字列を計算する（DB 方言に依存しない）</summary>
/// <remarks>取込前後で構造が同一かどうかの判定に用いる。署名が一致すれば構造的に同一とみなす。</remarks>
public static class SchemaSignature
{
    /// <summary>スキーマ内容の一致比較に使う署名文字列を生成する（取込前後の置換要否判定に用いる）</summary>
    public static string Compute(
        IEnumerable<Entity> entities,
        IEnumerable<Relationship> relationships
    )
    {
        var e = string.Join(
            "|",
            entities
                .OrderBy(x => x.TableName, StringComparer.Ordinal)
                .Select(x =>
                    x.TableName
                    + ":"
                    + string.Join(
                        ",",
                        x.Columns.Select(c =>
                            c.Name
                            + "("
                            + c.DataType
                            + (c.IsPrimaryKey ? "*PK" : "")
                            + (c.IsNullable ? "*NULL" : "*NOTNULL")
                            // 計算列・DB が採番する列は生成コードの INSERT / UPDATE を変え、外部キー印は取込で落ちると黙って消える。
                            // どれも図の構造なので、変われば置き換えの確認を省かない（立っているときだけ足す）
                            + (c.IsComputed ? "*COMPUTED" : "")
                            + (c.IsIdentity ? "*IDENTITY" : "")
                            + (c.IsForeignKey ? "*FK" : "")
                            + ")"
                        )
                    )
                    // 主キーは構成列の順序も DDL の意味を変えるため、実効順の列名を署名へ含める
                    + "#PK:"
                    + string.Join("+", x.GetPrimaryKeyColumnsInOrder().Select(c => c.Name))
                    + "#"
                    + UniqueConstraintPart(x)
                    // 同期の対象にしない印は生成する同期の範囲を変える図の構造なので、変われば置き換えの確認を省かない
                    // （立っているときだけ足す）
                    + (x.ExcludeFromSync ? ":NOSYNC" : "")
                )
        );
        var r = string.Join(
            "|",
            relationships
                .Select(x =>
                    x.SourceEntityId
                    + ">"
                    + x.TargetEntityId
                    + ":"
                    + x.Type
                    + ":"
                    // 構成列ペアは宣言順を含めて署名する（順序が違えば別の外部キー定義）
                    + string.Join(
                        ",",
                        x.ColumnPairs.Select(p => p.SourceColumnId + ">" + p.TargetColumnId)
                    )
                    + ":"
                    + x.ConstraintName
                    + ":"
                    + x.OnDelete
                    + ":"
                    + x.OnUpdate
                    // 論理の印は DB に作るかを変える図の構造なので、変われば置き換えの確認を省かない（立っているときだけ足す）
                    + (x.IsLogical ? ":LOGICAL" : "")
                    // グラフ保存の対象にしない印も生成コードの振る舞いを変える図の構造なので、同じく署名する
                    + (x.ExcludeFromGraphSave ? ":NOGRAPH" : "")
                )
                .OrderBy(s => s, StringComparer.Ordinal)
        );
        return e + "##" + r;
    }

    /// <summary>エンティティの一意制約を署名の部分文字列へ変換する</summary>
    /// <remarks>
    /// 制約ごとに「制約名（未設定は空）＋宣言順の構成列名」を組み立て、制約リストの並び順に
    /// 依存しないようソートして連結する（取込側の列挙順が変わっても署名がぶれないようにする）。
    /// 解決できないカラム ID は ID そのものを使う（差異は差異として署名に残す）。
    /// </remarks>
    private static string UniqueConstraintPart(Entity entity)
    {
        if (entity.UniqueConstraints.Count == 0)
        {
            return string.Empty;
        }

        var columnNamesById = entity.Columns.ToDictionary(c => c.Id, c => c.Name);

        return string.Join(
            ",",
            entity
                .UniqueConstraints.Select(u =>
                    (u.Name ?? "")
                    + "("
                    + string.Join(
                        "+",
                        u.ColumnIds.Select(id =>
                            columnNamesById.TryGetValue(id, out var name) ? name : id.ToString()
                        )
                    )
                    + ")"
                    + (u.IsLogical ? "*LOGICAL" : "")
                )
                .OrderBy(s => s, StringComparer.Ordinal)
        );
    }
}
