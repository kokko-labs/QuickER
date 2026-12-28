using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Extensibility;

/// <summary>
/// ホストアプリ（QuickER.Gui）が着脱可能な機能モジュールへ提供する、ER 図に対する操作能力の契約
/// </summary>
/// <remarks>
/// <para>
/// この契約は依存方向を「プラグイン → 契約 ← ホスト」に逆転させるための切断面である。
/// <b>実装はホスト側</b>（QuickER.Gui の MainViewModel を包むアダプタ）に置き、
/// <b>消費はフィーチャーモジュール側</b>（QuickER.AI.Chat / QuickER.AI.Mock）が行う。
/// これにより機能モジュールは巨大なアプリ本体の具象（MainViewModel）を知らずに ER 図を操作できる。
/// </para>
/// <para>
/// <see cref="ExecuteTool"/> は <see cref="Model.Entity"/> 等の可変状態を書き換えるため、
/// 必ず UI スレッド上で呼び出すこと。
/// </para>
/// </remarks>
public interface IErDiagramHost
{
    /// <summary>ダイアグラムにエンティティが 1 つも無いかどうか（ターン開始時の空判定に使用）</summary>
    bool IsEmpty { get; }

    /// <summary>図に未保存の変更があるかどうか（図の内容を失う操作の確認で警告水準の選択に使用）</summary>
    bool IsDirty { get; }

    /// <summary>図の内容の世代（図を変える操作のたびに値が変わる。値そのものに意味は無い）</summary>
    /// <remarks>
    /// 確認ダイアログの前後で比べ、確認の間に図が変わったか（ダイアログの入れ子のメッセージループの中で走った
    /// 外部変更の自動再読込・AI のツールの編集など）を知るために使う。確認の前に読んだ図から作った結果を、
    /// 変わった後の図へ当てると、その間の変更を黙って捨てる。
    /// </remarks>
    long DiagramRevision { get; }

    /// <summary>現在の ER 図を意味モデル（<see cref="ErDiagram"/>・視覚情報なし）として取得する</summary>
    ErDiagram GetDiagram();

    /// <summary>型解決などに使う DB プロバイダレジストリ</summary>
    DatabaseProviderRegistry Providers { get; }

    /// <summary>新規生成されたダイアグラムを自動整列する</summary>
    void AutoArrangeNewDiagram();

    /// <summary>
    /// ER 図操作ツールを名前と引数 JSON で実行し、結果テキストと成否を返す
    /// </summary>
    /// <remarks>ER 図の可変状態を変更するため、必ず UI スレッドで呼び出すこと。</remarks>
    /// <param name="toolName">実行するツールの名前</param>
    /// <param name="argumentsJson">ツールへ渡す引数の JSON 文字列</param>
    /// <returns>結果テキストと、成功したかどうかのタプル</returns>
    (string Result, bool Success) ExecuteTool(string toolName, string argumentsJson);

    /// <summary>カラム名がユーザー編集・一括の置換・その Undo / Redo で変わったときに、1 回の操作につき 1 回発火する（名前付きクエリの条件式追従などに使用）</summary>
    event EventHandler<ColumnRenamedEventArgs>? ColumnRenamed;

    /// <summary>図の名前付きクエリ定義を丸ごと差し替える。差し替え後の自動保存はホスト実装の責務</summary>
    /// <remarks>
    /// <para>
    /// ホストは内容を比べず、呼ばれるたびに図を未保存にする。呼び出し元は、クエリの一覧が実際に変わったときだけ呼ぶ
    /// （変わったかは <see cref="QueriesSavedForm"/> の前後で比べる）。
    /// </para>
    /// </remarks>
    /// <param name="queries">差し替える名前付きクエリ定義の一覧</param>
    void ReplaceQueries(IReadOnlyList<QueryDefinition> queries);

    /// <summary>名前付きクエリの一覧を図ファイルに保存する形で写した値（<see cref="ReplaceQueries"/> の前後を比べるのに使う）</summary>
    /// <remarks>
    /// <para>
    /// 2 つの一覧の値が序数で同じなら、図ファイルに保存される中身も同じ（MCP の変更系ツールが何も変えない呼び出しを
    /// 見分ける比べ方と同じ規則。実装は図ファイルの直列化と同じ設定で写す）。
    /// </para>
    /// <para>
    /// 値は写した時点の文字列なので、比べる前の一覧は変えたい操作の前に写しておく。<see cref="GetDiagram"/> のクエリの
    /// 定義はホストの図と同じインスタンスで、ほかの処理（列の名前の変更の追従）がその場で書き換えることがある。
    /// </para>
    /// </remarks>
    /// <param name="queries">写すクエリの一覧</param>
    string QueriesSavedForm(IReadOnlyList<QueryDefinition> queries);

    /// <summary>図を丸ごと差し替える（DB 取込などの用途）</summary>
    /// <remarks>
    /// <see cref="ErDiagram.TargetDbms"/> の方言採用・Undo 履歴のクリア・自動整列・画面フィット要求まで含めてホスト実装の責務。
    /// </remarks>
    /// <param name="diagram">差し替える図の意味モデル</param>
    /// <param name="databaseObjects">
    /// 新しい図のテーブルの Id → データベースにだけある物の一覧。<c>null</c> は「DB から読んでいない」（C# コードの取込）か「読めなかった」で、
    /// 今の図の一覧を、Id の残るテーブルの分だけ引き継ぐ。空は「読んで、1 つも無かった」で、今の一覧を消す
    /// </param>
    void ReplaceDiagram(
        ErDiagram diagram,
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? databaseObjects
    );

    /// <summary>図を変えずに、データベースにだけある物の一覧だけを DB から読み直した内容へ差し替える（DB 同期の用途）</summary>
    /// <remarks>
    /// <para>
    /// 渡した一覧に無いテーブルの分は消す（読んで、物が無かった）。中身が変わったときだけ図を未保存にし、読み取った日時だけの違いでは
    /// 未保存にしない。Undo の履歴には入れない（DB の側の事実の控えで、利用者の編集ではない）。
    /// </para>
    /// <para>
    /// <see cref="DiagramRevision"/> は進めない。世代は「前に読んだ図から作った結果を当ててよいか」を比べるための値で、この控えからは
    /// 何も作らない。進めると、同期のダイアログを開いたままの 2 回目の実行と、重なって開いた取込の確認が、図は変わっていないのに取りやめになる。
    /// </para>
    /// </remarks>
    /// <param name="databaseObjects">今の図のテーブルの Id → 一覧（図に無い Id は無視する）</param>
    void UpdateDatabaseObjects(IReadOnlyDictionary<Guid, TableDatabaseObjects> databaseObjects);

    /// <summary>現在の対象 DBMS 識別子（<see cref="GetDiagram"/> の全材料化を避けた軽量読み取り）</summary>
    string TargetDbms { get; }

    /// <summary>対象 DBMS が切り替わったときに発火する（ツールバーボタンの活性・ツールチップ再評価などに使用）</summary>
    event EventHandler? TargetDbmsChanged;
}
