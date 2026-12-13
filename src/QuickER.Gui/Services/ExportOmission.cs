namespace QuickER.Services;

/// <summary>出力形式が構造的に表現できないために落ちる情報の種類（言語中立）</summary>
/// <remarks>
/// <para>
/// 検出側（エクスポータ）は言語中立の種類だけを返し、表示側（<c>DiagramExportService.DescribeOmission</c>）が resx で
/// 文言化する。スキーマ同期の警告（<c>SyncPlan.Warnings</c>）と同じ流儀。
/// </para>
/// <para>
/// 件数は持たない。ユーザーが知りたいのは「何が落ちるか」であって、
/// 「列の説明 42 件」のような数字は対処の判断材料にならないため。
/// </para>
/// </remarks>
public enum ExportOmissionKind
{
    /// <summary>テーブルの説明</summary>
    TableDescription,

    /// <summary>テーブルのメモ</summary>
    TableMemo,

    /// <summary>列の説明</summary>
    ColumnDescription,

    /// <summary>列の NULL 許可の指定</summary>
    ColumnNullability,

    /// <summary>複合 UNIQUE 制約（構成列が 2 列以上のもの）</summary>
    CompositeUniqueConstraint,

    /// <summary>UNIQUE 制約の名前</summary>
    UniqueConstraintName,

    /// <summary>外部キーの列対応（親列と子列のペア）</summary>
    ForeignKeyColumnPairs,

    /// <summary>参照アクション（ON DELETE / ON UPDATE）</summary>
    ReferentialAction,

    /// <summary>名前付きクエリ定義</summary>
    NamedQuery,

    /// <summary>列名そのもの（形式の記法に合わせて書き換えられた）</summary>
    ColumnNameNormalized,

    /// <summary>複合主キー自身の列順序（列の並びと食い違うもの）</summary>
    PrimaryKeyOrder,

    /// <summary>リレーションの子側の列にならない列に付いた外部キーの印</summary>
    ForeignKeyMarkerWithoutRelationship,

    /// <summary>列の対応を書けないために出力しないリレーション</summary>
    RelationshipWithoutColumns,

    /// <summary>計算列・生成列の指定（取り込むと通常の列になる）</summary>
    ComputedColumn,

    /// <summary>テーブル名そのもの（形式の記法に合わせて書き換えられた）</summary>
    TableNameNormalized,

    /// <summary>列の型表記（形式の記法に合わせて書き換えられ、取込で元へ戻らない）</summary>
    ColumnTypeNormalized,

    /// <summary>主キー列・外部キー列の単一列 UNIQUE 制約（キー標識が 1 つしか書けない形式で主キー・外部キーの標識に隠れる）</summary>
    UniqueConstraintOnKeyColumn,

    /// <summary>主キー列の外部キーの印（キー標識が 1 つしか書けない形式で主キーの標識に隠れ、取込でも戻らないもの）</summary>
    ForeignKeyMarkerOnPrimaryKeyColumn,

    /// <summary>リレーションの制約名（取込で同じ名前に戻らないもの）</summary>
    RelationshipConstraintName,

    /// <summary>DB が採番する列（ID 列）の指定（取り込むと通常の列になる）</summary>
    IdentityColumn,

    /// <summary>外部キー・一意制約を DB に作らない指定（論理の制約。本物の制約として書き出し、取り込むと DB に作る制約になる）</summary>
    LogicalConstraint,

    /// <summary>リレーションをグラフ保存の対象にしない指定（取り込むとグラフ保存の対象になる）</summary>
    GraphSaveExclusion,

    /// <summary>テーブルを同期の対象にしない指定（取り込むと同期の対象になる）</summary>
    SyncExclusion,
}
