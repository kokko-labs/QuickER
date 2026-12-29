using QuickER.Dialects;

namespace QuickER.Model;

/// <summary>
/// ER 図全体を表すルートモデル
/// ファイル保存・自動保存における JSON シリアライズの単位
/// </summary>
public class ErDiagram
{
    /// <summary>この図のターゲット DBMS（プロバイダ識別名。例: sqlserver）</summary>
    /// <remarks>
    /// 宣言順が JSON の出力順になるため先頭に置く（ファイルを開いたとき対象 DB がすぐ分かるようにする。
    /// 読み込みはキー順に依存しないため、旧順序で保存されたファイルもそのまま読める）。
    /// </remarks>
    public string TargetDbms { get; set; } = DialectNames.SqlServer;

    /// <summary>スキーマを書いていないテーブルが属するスキーマの名前（指定が無ければ <c>null</c>）</summary>
    /// <remarks>
    /// <para>
    /// <c>null</c> は方言の既定のスキーマ（<see cref="DefaultTableSchemas"/>）を表す。既定のスキーマの名前を持たない方言（MySQL・Oracle・SQLite）は、
    /// 値があっても使わない（対象 DBMS を切り替えても値は残る）。<c>sales.Order</c> のように名前にスキーマを書いたテーブルには効かない。
    /// </para>
    /// <para>
    /// 前後の空白を除き、空と空白だけは <c>null</c> にそろえる。ファイルの読込もほかの入口もここを通るので、使う側はそろえ直さない。
    /// </para>
    /// </remarks>
    public string? TableSchema
    {
        get => _tableSchema;
        set => _tableSchema = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private string? _tableSchema;

    /// <summary>ER 図に含まれる全エンティティ</summary>
    public List<Entity> Entities { get; set; } = new();

    /// <summary>ER 図に含まれる全リレーション</summary>
    public List<Relationship> Relationships { get; set; } = new();

    /// <summary>ER 図に定義された名前付きクエリ（コード生成で Repository メソッドになる）</summary>
    public List<QueryDefinition> Queries { get; set; } = new();

    /// <summary>エンティティの一覧だけを差し替えた浅い複製を返す（ほかのプロパティは同じ値・同じインスタンスを共有する）</summary>
    /// <param name="entities">複製に持たせるエンティティの一覧</param>
    /// <remarks>
    /// 処理の途中だけで使う作業用の図を作るためのもの（例：C# 生成が主キーの列を NOT NULL とみなす図）。
    /// プロパティを手で並べて写さず <see cref="object.MemberwiseClone"/> で写すので、この型にプロパティを足しても複製から落ちない。
    /// </remarks>
    public ErDiagram WithEntities(List<Entity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);

        var copy = (ErDiagram)MemberwiseClone();
        copy.Entities = entities;
        return copy;
    }

    /// <summary>リレーションの一覧だけを差し替えた浅い複製を返す（ほかのプロパティは同じ値・同じインスタンスを共有する）</summary>
    /// <param name="relationships">複製に持たせるリレーションの一覧</param>
    /// <remarks>作業用の図を作るためのもの（<see cref="WithEntities"/> と同じ。例：DDL・差分が論理の制約を除いた図）。</remarks>
    public ErDiagram WithRelationships(List<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(relationships);

        var copy = (ErDiagram)MemberwiseClone();
        copy.Relationships = relationships;
        return copy;
    }
}
