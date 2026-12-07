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

    /// <summary>テーブル一覧シートの備考列</summary>
    public const int SummaryMemoColumn = 4;

    /// <summary>リレーション一覧シートの見出し行</summary>
    public const int RelationshipHeaderRow = 3;

    /// <summary>リレーション一覧シートのデータ開始行</summary>
    public const int RelationshipDataStartRow = 4;

    /// <summary>リレーション一覧シートの DB の制約の列（備考の後ろの最後の列）</summary>
    /// <remarks>
    /// 備考の後ろに置くのは、この列を持たない書式のブック（備考が最後の列）を書式バージョンを上げずに読むため。
    /// 列が無いブックは空欄＝DB に作る制約として読む。
    /// </remarks>
    public const int RelationshipDbConstraintColumn = 11;

    /// <summary>リレーション一覧シートの DB の制約の列に書く、DB に作らないリレーションの値（言語に依らない語）</summary>
    public const string LogicalConstraintCellValue = "Logical";

    /// <summary>リレーション一覧シートのグラフ保存の列（DB の制約の後ろの最後の列）</summary>
    /// <remarks>
    /// 最後の列に置くのは、この列を持たない書式のブックを書式バージョンを上げずに読むため。
    /// 列が無いブックは空欄＝グラフ保存の対象にする（印なし）として読む。
    /// </remarks>
    public const int RelationshipGraphSaveColumn = 12;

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
    /// 取込はこの値と突き合わせ、これより新しいブックを断る（<c>TableDefinitionDocumentImporter</c> の
    /// <c>EnsureSupportedFormatVersion</c>）。書式を変えて値を上げるときは、取込側が読み替えるのか
    /// 断るのかを併せて決めること。
    /// </remarks>
    public const string FormatVersionValue = "1";

    /// <summary>対象 DBMS（プロバイダ識別名）を保持するカスタムプロパティ名</summary>
    /// <remarks>表示セルはローカライズされるため、取込はこのプロパティから言語非依存に復元する</remarks>
    public const string TargetDbmsPropertyName = "QuickER_TableDoc_TargetDbms";
}
