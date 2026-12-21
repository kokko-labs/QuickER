namespace QuickER.Services;

/// <summary>テーブル定義書 Excel の行位置・列位置・役割タグ定義名・書式バージョンを一元管理する共有定数</summary>
/// <remarks>
/// エクスポータ（<see cref="TableDefinitionDocumentExporter"/>）とインポータ
/// （<see cref="TableDefinitionDocumentImporter"/>）が同じ定数を参照することで、
/// 出力と取込の行位置・列位置・タグ名の不整合をコンパイル時に排除する。
/// </remarks>
internal static class TableDefinitionDocumentLayout
{
    /// <summary>テーブル一覧シートの見出し行</summary>
    public const int SummaryHeaderRow = 3;

    /// <summary>テーブル一覧シートのデータ開始行</summary>
    public const int SummaryDataStartRow = 4;

    /// <summary>テーブル一覧シートのテーブル名列（詳細シートへのリンクを兼ねる）</summary>
    public const int SummaryTableNameColumn = 2;

    /// <summary>テーブル一覧シートの説明列</summary>
    public const int SummaryDescriptionColumn = 3;

    /// <summary>テーブル一覧シートの同期の列</summary>
    public const int SummarySyncColumn = 4;

    /// <summary>テーブル一覧シートの備考列（最後の列）</summary>
    public const int SummaryMemoColumn = 5;

    /// <summary>テーブル一覧シートの表の列数</summary>
    public const int SummaryColumnCount = 5;

    /// <summary>テーブル一覧シートの同期の列に書く、同期の対象にするテーブルの値（言語に依らない語）</summary>
    public const string SyncIncludedCellValue = "Included";

    /// <summary>テーブル一覧シートの同期の列に書く、同期の対象にしないテーブルの値（言語に依らない語）</summary>
    public const string SyncExcludedCellValue = "Excluded";

    /// <summary>リレーション一覧シートの見出し行</summary>
    public const int RelationshipHeaderRow = 3;

    /// <summary>リレーション一覧シートのデータ開始行</summary>
    public const int RelationshipDataStartRow = 4;

    /// <summary>リレーション一覧シートの No. の列</summary>
    public const int RelationshipNumberColumn = 1;

    /// <summary>リレーション一覧シートの制約名の列</summary>
    public const int RelationshipConstraintNameColumn = 2;

    /// <summary>リレーション一覧シートの参照元（子）テーブルの列</summary>
    public const int RelationshipChildTableColumn = 3;

    /// <summary>リレーション一覧シートの参照元（子）カラムの列（複合はカンマ区切り）</summary>
    public const int RelationshipChildColumnsColumn = 4;

    /// <summary>リレーション一覧シートの参照先（親）テーブルの列</summary>
    public const int RelationshipParentTableColumn = 5;

    /// <summary>リレーション一覧シートの参照先（親）カラムの列（複合はカンマ区切り）</summary>
    public const int RelationshipParentColumnsColumn = 6;

    /// <summary>リレーション一覧シートの関係（1:1 / N:1 / N:N）の列</summary>
    public const int RelationshipTypeColumn = 7;

    /// <summary>リレーション一覧シートの ON DELETE の列</summary>
    public const int RelationshipOnDeleteColumn = 8;

    /// <summary>リレーション一覧シートの ON UPDATE の列</summary>
    public const int RelationshipOnUpdateColumn = 9;

    /// <summary>リレーション一覧シートの DB の制約の列</summary>
    public const int RelationshipDbConstraintColumn = 10;

    /// <summary>リレーション一覧シートのグラフ保存の列</summary>
    public const int RelationshipGraphSaveColumn = 11;

    /// <summary>リレーション一覧シートの備考の列（最後の列）</summary>
    public const int RelationshipMemoColumn = 12;

    /// <summary>リレーション一覧シートの表の列数</summary>
    public const int RelationshipColumnCount = 12;

    /// <summary>リレーション一覧シートの DB の制約の列に書く、DB に作るリレーションの値（言語に依らない語）</summary>
    public const string PhysicalConstraintCellValue = "Physical";

    /// <summary>リレーション一覧シートの DB の制約の列に書く、DB に作らないリレーションの値（言語に依らない語）</summary>
    public const string LogicalConstraintCellValue = "Logical";

    /// <summary>リレーション一覧シートのグラフ保存の列に書く、グラフ保存の対象にするリレーションの値（言語に依らない語）</summary>
    public const string GraphSaveIncludedCellValue = "Included";

    /// <summary>リレーション一覧シートのグラフ保存の列に書く、グラフ保存の対象にしないリレーションの値（言語に依らない語）</summary>
    public const string GraphSaveExcludedCellValue = "Excluded";

    /// <summary>詳細シートのテーブル名タイトル行（A1）</summary>
    public const int DetailTitleRow = 1;

    /// <summary>詳細シートのテーブル説明行（罫線なしのプレーン表示）</summary>
    public const int DetailDescriptionRow = 2;

    /// <summary>詳細シートでカラム見出しを配置する行</summary>
    public const int DetailColumnHeaderRow = 3;

    /// <summary>詳細シートでカラム定義が始まる行</summary>
    public const int DetailColumnDataStartRow = 4;

    /// <summary>詳細シートのカラムの表の列数（No.・カラム名・説明・データ型・必須・キー・参照先・備考）</summary>
    public const int DetailColumnCount = 8;

    /// <summary>詳細シートの必須の列（空でなければ必須と読む）</summary>
    public const int DetailRequiredColumn = 5;

    /// <summary>テーブル一覧シートを指す非表示の定義名</summary>
    public const string SummaryDefinedName = "QuickER_TableDoc_Summary";

    /// <summary>リレーション一覧シートを指す非表示の定義名</summary>
    public const string RelationshipsDefinedName = "QuickER_TableDoc_Relationships";

    /// <summary>テーブル一覧シートで対象 DBMS を表示する行（タイトルと見出しの間・表示専用）</summary>
    public const int SummaryDbmsRow = 2;

    /// <summary>書式バージョンを保持するカスタムプロパティ名</summary>
    public const string FormatVersionPropertyName = "QuickER_TableDoc_FormatVersion";

    /// <summary>現在の書式バージョン値</summary>
    /// <remarks>
    /// 取込はこの値のブックだけを読み、これより新しいブック・古いブック・書式バージョンを持たないブックを断る
    /// （<c>TableDefinitionDocumentImporter</c> の <c>EnsureSupportedFormatVersion</c>）。
    /// 列の位置を変えたら値を上げる（古い位置のブックを新しい位置で読むと、列の値を取り違える）。
    /// </remarks>
    public const string FormatVersionValue = "3";

    /// <summary>対象 DBMS（プロバイダ識別名）を保持するカスタムプロパティ名</summary>
    /// <remarks>表示セルはローカライズされるため、取込はこのプロパティから言語非依存に復元する。</remarks>
    public const string TargetDbmsPropertyName = "QuickER_TableDoc_TargetDbms";
}
