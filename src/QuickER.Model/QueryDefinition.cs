using System.Text.Json.Serialization;

namespace QuickER.Model;

/// <summary>
/// エンティティに対する名前付きクエリ 1 件を表すモデル
/// JSON シリアライズの対象となる単純な POCO（保存単位は <see cref="ErDiagram.Queries"/>）
/// </summary>
/// <remarks>
/// エンティティ・列は名前ではなく Guid で参照する（<see cref="Relationship"/> と同じ流儀。
/// 図上のリネームに定義が追従できるようにするため）。
/// 条件（<see cref="Condition"/>）はミニ DSL の文字列で、列名の参照だけは自由テキストになるため、
/// リネーム時の自動書き換えと読み込み・生成時の再検証をセーフティネットとする。
/// JSON キー名は <see cref="JsonPropertyNameAttribute"/> で現行名に固定し、プロパティのリネームが
/// 保存フォーマットへ波及しないようにする。
/// </remarks>
public class QueryDefinition
{
    /// <summary>クエリ定義の一意識別子</summary>
    [JsonPropertyName("Id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>クエリが属するエンティティの ID（<see cref="Entity.Id"/> を参照）</summary>
    [JsonPropertyName("EntityId")]
    public Guid EntityId { get; set; }

    /// <summary>メソッド名の意味部分（例: <c>GetByCustomer</c>。生成時に Async サフィックスを付与する）</summary>
    /// <remarks>代入した名前の前後の空白は除く（<see cref="Entity.TableName"/> と同じ規則。<c>null</c> は通す）。</remarks>
    [JsonPropertyName("Name")]
    public string Name
    {
        get => _name;
        set => _name = value?.Trim()!;
    }

    private string _name = "NewQuery";

    /// <summary>クエリの説明（生成メソッドの XML ドキュメントコメントに反映する）</summary>
    [JsonPropertyName("Description")]
    public string Description { get; set; } = string.Empty;

    /// <summary>戻り形（一覧・単一・スカラー・件数・射影）</summary>
    [JsonPropertyName("Returns")]
    public QueryReturnShape Returns { get; set; } = QueryReturnShape.List;

    /// <summary>戻り形がスカラーのときの型（方言中立トークン。例: <c>decimal(12,2)</c>）</summary>
    [JsonPropertyName("ScalarType")]
    public string? ScalarType { get; set; }

    /// <summary>クエリのパラメータ一覧（生成メソッドの引数になる）</summary>
    [JsonPropertyName("Parameters")]
    public List<QueryParameter> Parameters { get; set; } = new();

    /// <summary>検索条件（ミニ DSL。<see cref="QueryImplementationKind.Dsl"/> のとき使用。null は無条件）</summary>
    [JsonPropertyName("Condition")]
    public string? Condition { get; set; }

    /// <summary>並び順（定義に固定。戻り形が一覧・射影のとき使用）</summary>
    [JsonPropertyName("OrderBy")]
    public List<QueryOrdering> OrderBy { get; set; } = new();

    /// <summary>ページングを有効にするか（有効なら生成メソッドに take / skip 引数が付く）</summary>
    [JsonPropertyName("HasPaging")]
    public bool HasPaging { get; set; }

    /// <summary>実装方式（ミニ DSL・自由 SQL・manual）</summary>
    [JsonPropertyName("Implementation")]
    public QueryImplementationKind Implementation { get; set; } = QueryImplementationKind.Dsl;

    /// <summary>
    /// 自由 SQL の方言別辞書（キーはプロバイダ識別名。例: <c>sqlserver</c> / <c>sqlite</c>）
    /// SQL が与えられていない実装先（EF Core 含む）は manual 扱い＝契約宣言のみ生成される
    /// </summary>
    [JsonPropertyName("Sql")]
    public Dictionary<string, string> Sql { get; set; } = new();

    /// <summary>戻り形が射影のときの DTO 型名（例: <c>OrderSummaryRow</c>）</summary>
    /// <remarks>代入した名前の前後の空白は除く（<see cref="Entity.TableName"/> と同じ規則）。</remarks>
    [JsonPropertyName("ResultTypeName")]
    public string? ResultTypeName
    {
        get => _resultTypeName;
        set => _resultTypeName = value?.Trim();
    }

    private string? _resultTypeName;

    /// <summary>戻り形が射影のときの出力フィールド一覧</summary>
    [JsonPropertyName("Fields")]
    public List<ProjectionField> Fields { get; set; } = new();

    /// <summary>一緒に取るナビゲーション（深さ 1。生成メソッドの <c>Include</c> になる）</summary>
    /// <remarks>
    /// 戻り形が一覧・単一で実装方式がミニ DSL のときだけ使う。使えない形・図に無いリレーションを指す項目は、
    /// 生成が警告してその項目だけを外す（判定は CodeGen.CSharp の <c>QueryIncludeRules</c>）。並びは指定順。
    /// </remarks>
    [JsonPropertyName("Includes")]
    public List<QueryInclude> Includes { get; set; } = new();

    /// <summary>グラフ保存が書く集約（子の一覧を孫まで）を結果の行と一緒に読むか（既定は読まない）</summary>
    /// <remarks>
    /// <para>
    /// 真なら生成メソッドの本体が <c>IncludeGraph()</c> を呼び、その後ろに <see cref="Includes"/> を並べる（同じナビゲーションは 1 つの節に合流する）。
    /// 使えるのは <see cref="Includes"/> と同じ形（戻り形が一覧・単一で実装方式がミニ DSL）だけで、判定は CodeGen.CSharp の <c>QueryIncludeRules</c> の 1 か所が持つ。
    /// </para>
    /// <para>
    /// 既定の値（偽）は図ファイルに書かない（キーの無い図ファイルは偽として読む）。
    /// </para>
    /// </remarks>
    [JsonPropertyName("IncludeGraph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IncludeGraph { get; set; }
}

/// <summary>名前付きクエリが一緒に取るナビゲーション 1 件（リレーションと、辿る端で指す）</summary>
public class QueryInclude
{
    /// <summary>辿るリレーションの ID（<see cref="Relationship.Id"/> を参照）</summary>
    [JsonPropertyName("RelationshipId")]
    public Guid RelationshipId { get; set; }

    /// <summary>辿る端（クエリの表から見て、親を辿るか子を辿るか）</summary>
    [JsonPropertyName("End")]
    public QueryIncludeEnd End { get; set; } = QueryIncludeEnd.Parent;
}

/// <summary>名前付きクエリの Include が辿る端</summary>
public enum QueryIncludeEnd
{
    /// <summary>クエリの表がリレーションの子の端で、親参照を辿る</summary>
    Parent,

    /// <summary>クエリの表がリレーションの親の端で、子の一覧（1 対 1 なら単一の子）を辿る</summary>
    Child,
}

/// <summary>名前付きクエリのパラメータ 1 件（生成メソッドの引数）</summary>
public class QueryParameter
{
    /// <summary>パラメータ名（例: <c>customerId</c>。DSL / SQL では <c>@customerId</c> で参照する）</summary>
    /// <remarks>代入した名前の前後の空白は除く（<see cref="Entity.TableName"/> と同じ規則。<c>null</c> は通す）。</remarks>
    [JsonPropertyName("Name")]
    public string Name
    {
        get => _name;
        set => _name = value?.Trim()!;
    }

    private string _name = "param";

    /// <summary>型（方言中立トークン。例: <c>int32</c> / <c>string(50)</c>）</summary>
    /// <remarks>
    /// 列参照（<see cref="SourceColumnId"/> 非 null）のときは列由来で型付けするため <c>null</c>＝保存しない
    /// （列の宣言型など契約外の値が保存されるのを防ぐ）。トークン型付けのときは必須。
    /// </remarks>
    [JsonPropertyName("Type")]
    public string? Type { get; set; }

    /// <summary>リスト型かどうか（IN 条件用。生成メソッドでは IReadOnlyList になる）</summary>
    [JsonPropertyName("IsList")]
    public bool IsList { get; set; }

    /// <summary>
    /// 型付けの参照元列 ID（<see cref="Column.Id"/>。null＝<see cref="Type"/> トークンで型付け）
    /// </summary>
    /// <remarks>
    /// 指定すると生成メソッドの引数型が「その列の生成型」になる（値オブジェクト有効の図では VO 型・
    /// 無効ならプリミティブ）。列 ID 参照のためリネーム・型変更に追従する。参照先はクエリが属する
    /// エンティティに限らず、図のどの表の列でもよい（借りられる範囲の判定は CodeGen.CSharp の
    /// <c>QueryParameterSources</c>）。
    /// </remarks>
    [JsonPropertyName("SourceColumnId")]
    public Guid? SourceColumnId { get; set; }

    /// <summary>引数の値によって条件の項ごと外すか（既定は外さない）</summary>
    /// <remarks>
    /// <para>
    /// 外す値を受けたとき、このパラメータを使う項を条件から外す（生成メソッドは項を <c>if</c> で足すので SQL にも出ない）。
    /// 置けるのは簡易 DSL の条件の最も外側の AND の項と、その項になっている OR 群の選択肢だけで、判定は条件の検証（<c>QueryConditionParser</c>）の 1 か所が持つ。
    /// </para>
    /// <para>
    /// 既定の値（<see cref="QueryParameterOmission.Never"/>）は図ファイルに書かない（キーの無い図ファイルは既定の値として読む）。
    /// </para>
    /// </remarks>
    [JsonPropertyName("OmitWhen")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public QueryParameterOmission OmitWhen { get; set; }

    /// <summary>生 SQL・手動実装のクエリで引数に null を渡せるか（既定は渡せない）</summary>
    /// <remarks>
    /// <para>
    /// 真なら生成メソッドの引数を null を受ける型にし、リモートの要求でも省いてよい引数にする。null を受けたときの扱いは、
    /// 生 SQL の文（<c>(@p IS NULL OR ...)</c>）か手動実装のコードが決める。簡易 DSL のクエリとリストのパラメータには付けられず、
    /// 判定は保存の前の規則（<c>QueryDefinitionRules</c>）の 1 か所が持つ。
    /// </para>
    /// <para>
    /// 既定の値（偽）は図ファイルに書かない（キーの無い図ファイルは偽として読む）。
    /// </para>
    /// </remarks>
    [JsonPropertyName("AllowNull")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowNull { get; set; }
}

/// <summary>名前付きクエリのパラメータの値によって条件の項を外すか</summary>
public enum QueryParameterOmission
{
    /// <summary>外さない（引数はいつも条件に使う）</summary>
    Never = 0,

    /// <summary>引数が null なら外す</summary>
    WhenNull,

    /// <summary>引数が null か空文字列なら外す（文字列の型だけ。値オブジェクトは中の値で見る）</summary>
    WhenNullOrEmpty,
}

/// <summary>名前付きクエリの並び順 1 件（列 ID 参照でリネームに追従する）</summary>
public class QueryOrdering
{
    /// <summary>並び替えキーの列 ID（<see cref="Column.Id"/> を参照）</summary>
    [JsonPropertyName("ColumnId")]
    public Guid ColumnId { get; set; }

    /// <summary>降順かどうか（既定は昇順）</summary>
    [JsonPropertyName("Descending")]
    public bool Descending { get; set; }
}

/// <summary>射影クエリの出力フィールド 1 件（DTO のプロパティになる）</summary>
public class ProjectionField
{
    /// <summary>フィールド名（DTO のプロパティ名。自由 SQL では SELECT の列別名と一致させる）</summary>
    /// <remarks>代入した名前の前後の空白は除く（<see cref="Entity.TableName"/> と同じ規則。<c>null</c> は通す）。</remarks>
    [JsonPropertyName("Name")]
    public string Name
    {
        get => _name;
        set => _name = value?.Trim()!;
    }

    private string _name = "Field";

    /// <summary>型（方言中立トークン。例: <c>string(50)</c> / <c>decimal(12,2)</c>）</summary>
    /// <remarks>
    /// 列参照（<see cref="SourceColumnId"/> 非 null）のときは列由来で型付けするため <c>null</c>＝保存しない。
    /// 自由フィールド（自由 SQL 由来）のときは必須。
    /// </remarks>
    [JsonPropertyName("Type")]
    public string? Type { get; set; }

    /// <summary>列サブセット射影の参照元列 ID（<see cref="Column.Id"/>。自由 SQL 由来のフィールドは null）</summary>
    [JsonPropertyName("SourceColumnId")]
    public Guid? SourceColumnId { get; set; }

    /// <summary>生成 DTO のプロパティを NULL 許容にするか</summary>
    /// <remarks>
    /// <c>null</c>＝自動（列参照は列の NULL 許容に従い、自由フィールドは寛容マッパーの列欠落・集計 NULL を
    /// 安全に受けるため常に NULL 許容）。明示指定で上書きできる。
    /// </remarks>
    [JsonPropertyName("IsNullable")]
    public bool? IsNullable { get; set; }
}

/// <summary>名前付きクエリの戻り形</summary>
public enum QueryReturnShape
{
    /// <summary>エンティティの一覧（IReadOnlyList）</summary>
    List,

    /// <summary>エンティティ単一（該当なしは null）</summary>
    Single,

    /// <summary>単一のスカラー値（<see cref="QueryDefinition.ScalarType"/> で型指定）</summary>
    Scalar,

    /// <summary>件数（int）</summary>
    Count,

    /// <summary>射影 DTO の一覧（<see cref="QueryDefinition.Fields"/> で形を定義）</summary>
    Projection,
}

/// <summary>名前付きクエリの実装方式</summary>
public enum QueryImplementationKind
{
    /// <summary>ミニ DSL の条件から全実装先（方言 SQL・EF Core LINQ）へ自動生成する</summary>
    Dsl,

    /// <summary>方言別の自由 SQL（<see cref="QueryDefinition.Sql"/>）を埋め込む。辞書に無い実装先は manual 扱い</summary>
    Sql,

    /// <summary>契約宣言のみ生成し、実装はユーザーが partial クラスで書く</summary>
    Manual,
}
