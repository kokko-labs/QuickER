namespace QuickER.CodeGen.CSharp;

/// <summary>
/// DB の列型から解決された C# 型の情報
/// </summary>
/// <remarks>
/// <para>
/// 各方言プロバイダの型マッパー（<c>*CSharpTypeMapper</c>＝5 方言）が生成し、Nullable 注釈の付与や
/// [MaxLength] 属性の判定に使う（CodeGen.CSharp は DB 非依存＝解決済みの結果だけを受け取る）。
/// </para>
/// <para>
/// init-only の不変データキャリアであり、参照同一性に依存する箇所は無いため <c>record</c> とする。
/// 一部の項目だけを差し替えた複製（<see cref="MultiDialectTypeReconciler"/> の <c>[SqlColumnType]</c> 補完・
/// <c>CanonicalTypeTokenAttacher</c> のトークン付加）は <c>with</c> 式で作ること。
/// 全項目を列挙して <c>new</c> し直す書き方は、プロパティが増えたときに写し漏れても
/// コンパイルが通ってしまい、実際に <see cref="CanonicalTypeToken"/> が黙って消える不具合を起こした。
/// </para>
/// </remarks>
public sealed record CSharpTypeInfo
{
    /// <summary>C# の型名（例: int, string, byte[]）。Nullable 注釈 "?" は含まない</summary>
    public required string TypeName { get; init; }

    /// <summary>参照型かどうか。false の場合は値型で、NULL 許容時に "?" を付けて Nullable&lt;T&gt; にする</summary>
    public required bool IsReferenceType { get; init; }

    /// <summary>文字列型の最大長。varchar(max) や長さ指定なしの場合は null で、[MaxLength] 属性の生成可否を決める</summary>
    public int? MaxLength { get; init; }

    /// <summary>decimal/numeric の精度（全体桁数 p）。指定なしや非 decimal 型は null。値オブジェクトの桁数検証に使う</summary>
    public int? Precision { get; init; }

    /// <summary>decimal/numeric のスケール（小数桁数 s）。指定なしや非 decimal 型は null。値オブジェクトの桁数検証に使う</summary>
    public int? Scale { get; init; }

    /// <summary>
    /// SQL パラメータの型明示化に使う <c>System.Data.SqlDbType</c> の列挙名（例: "VarChar", "NVarChar", "Decimal", "Int"）。
    /// 未知の型・型を特定できない場合は null で、生成物側は AddWithValue にフォールバックする
    /// </summary>
    /// <remarks>
    /// Generator は DB 非依存を保つため <c>SqlDbType</c> 型そのものは扱わず、列挙名を文字列で運ぶ。
    /// SqlDbType 化は生成物（テンプレート）内でのみ行う。
    /// </remarks>
    public string? SqlDbTypeName { get; init; }

    /// <summary>
    /// SQL パラメータ <c>SqlParameter.Size</c> に使う「宣言長」。文字列/バイナリの char(n)/varbinary(n) は n、
    /// <c>(max)</c> は -1、長さ指定なし（および Size を持たない型）は 0。<see cref="MaxLength"/> は <c>(max)</c> と
    /// 無指定をどちらも null にするため区別できないので、Size 判定用にこの三値を別途保持する
    /// </summary>
    public int SqlDeclaredLength { get; init; }

    /// <summary>
    /// SQL Server の小数秒の桁（<c>datetime2(n)</c>・<c>time(n)</c>・<c>datetimeoffset(n)</c> の n。桁の指定なしは 7）。
    /// ほかの型とほかの方言は null。<c>[SqlColumnType]</c> の Scale に載せ、SqlBulkCopy へ渡す値をこの桁へ丸めるのに使う
    /// </summary>
    /// <remarks>
    /// decimal の <see cref="Precision"/> / <see cref="Scale"/> とは別に持つ（入れると EF Core の HasPrecision・値オブジェクトの
    /// 桁数検証・サンプル値まで変わる）。属性の Scale は byte なので、<c>datetime2(0)</c> の 0 と「出していない」を区別するため、
    /// 指定なしの 7 も出す。
    /// </remarks>
    public int? SqlFractionalSecondsScale { get; init; }

    /// <summary>
    /// 行バージョン（SQL Server の <c>rowversion</c> / <c>timestamp</c> 等）かどうか。
    /// EF Core の Fluent 構成で <c>IsRowVersion()</c>（並行性トークン）を出すかの判定に使う。
    /// 生成器は DB 非依存のため、この判定はプロバイダ（型マッパー）が行って渡す
    /// </summary>
    public bool IsRowVersion { get; init; }

    /// <summary>
    /// 無制限バイナリ型（<c>varbinary(max)</c> / <c>image</c> / 長さ宣言なし BLOB / <c>bytea</c> 等）かどうか
    /// </summary>
    /// <remarks>
    /// カラム定義（宣言）ベースの静的判定。<c>ExcludeUnboundedBinaryColumns</c> オプション有効時に
    /// 生成 Repository の SELECT / UPDATE 対象から除外する列の識別に使う（判定はプロバイダの型マッパーの責務）。
    /// <c>rowversion</c> / <c>timestamp</c> / <c>binary(n)</c> / <c>varbinary(n)</c> など有界のバイナリは対象外。
    /// </remarks>
    public bool IsUnboundedBinary { get; init; }

    /// <summary>
    /// DB 定義メタ属性（<c>[DbColumnMeta]</c>）へ刻む方言中立の型トークン（例 <c>"string(50)"</c> / <c>"decimal(10,2)"</c> / <c>"int32"</c>）。
    /// 型カタログで解析できない自由記述型は <c>null</c> で、属性を付与しない（黙って誤った型を刻まない）
    /// </summary>
    /// <remarks>
    /// 値は図の方言の <c>ITypeCatalog.TryParse</c> → <c>CanonicalTypeToken.Format</c> で解決した中立トークンで、
    /// Generator は DB 非依存を保つためプロバイダ層（<c>DiagramCodeGenerator</c> の後処理）が付加する。
    /// canonical 由来のため、可搬図では各方言の型表記から同一トークンが得られる（EF Core 単独出力の方言可搬性を保つ）。
    /// </remarks>
    public string? CanonicalTypeToken { get; init; }

    /// <summary>
    /// DB 定義メタ属性（<c>[DbColumnMeta]</c>）へ追加で刻む、図が持っていた DB 型表記そのもの（例 <c>"datetime"</c>）。
    /// 「トークン経由で書き戻すと綴りが変わる列」にだけ値が入り、それ以外は <c>null</c>（属性引数ごと省略）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 中立トークンは型の「意味」だけを運ぶため、同義の複数表記（<c>numeric</c> と <c>decimal</c>・
    /// <c>ntext</c> と <c>nvarchar(max)</c>・<c>datetime</c> と <c>datetime2</c>）は 1 つの代表表記へ畳まれる。
    /// 畳まれた列を C# リバースで復元すると図の型表記が黙って変わり、次の DB 同期がその列へ
    /// <c>ALTER COLUMN</c> を出す。これを避けるため元の表記を併記する。
    /// </para>
    /// <para>
    /// 「綴りが変わる」の判定は <c>DbTypeText.AreEquivalent</c>（前後空白・大小を無視）＝同期が
    /// <c>ALTER COLUMN</c> を出すかどうかの判定と同じ規則で、付加はプロバイダ層（<c>CanonicalTypeTokenAttacher</c>）が行う。
    /// </para>
    /// </remarks>
    public string? VerbatimDbType { get; init; }

    /// <summary>
    /// <see cref="CanonicalTypeToken"/> を図の方言へ書き戻したときの型表記（例 <c>"datetime2"</c>）。
    /// <see cref="VerbatimDbType"/> と対で、綴りが変わる列にだけ値が入る
    /// </summary>
    /// <remarks>
    /// 用途は生成時の Info 診断（「この列は <c>datetime</c> のままでなく <c>datetime2</c> として復元される型だ」を
    /// 名指しする）のみで、生成コードには出ない。プロバイダ層が <see cref="VerbatimDbType"/> と同時に載せる。
    /// </remarks>
    public string? CanonicalRoundTripDbType { get; init; }

    /// <summary>
    /// 型カタログが DB 型表記を解析できず、安全側のフォールバックで <c>string</c> に決まったかどうか
    /// </summary>
    /// <remarks>
    /// 各方言の型マッパー（<c>*CSharpTypeMapper</c>）の switch 末尾（未知の型 → string）でのみ true になる。
    /// 生成コードのプロパティ型が実際には解決できていないことを利用者が生成物から気づく手段が無いため、
    /// 生成時の Info 診断（「テーブル.列（元の DB 型表記）」の一覧）で名指しするために運ぶだけの値で、
    /// 生成コードそのものには出ない（属性にもコメントにもならない）。
    /// </remarks>
    public bool IsFallbackType { get; init; }

    /// <summary>
    /// 配列型（PostgreSQL の <c>integer[]</c> 等）を要素型の配列（<c>int[]</c> 等）として解決したかどうか
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>byte[]</c>（バイナリ列）は配列ではなく単一のバイナリ値として扱うため <b>false</b>。
    /// この印が立つのは「DB の配列型を C# の配列へ写した列」だけ。
    /// </para>
    /// <para>
    /// 配列列は EditModel と値オブジェクトの対象外にするための判定に使う。EditModel は
    /// 1 列＝1 テキスト入力の投影で配列を表す記法が無く、値オブジェクトの等値は
    /// <c>EqualityComparer&lt;T&gt;.Default</c>＝配列では参照比較になり静かに壊れるため。
    /// </para>
    /// </remarks>
    public bool IsArray { get; init; }

    /// <summary>
    /// 列が Unicode でない文字列（正規型の <c>AnsiString</c> / <c>AnsiFixedString</c>＝SQL Server の <c>varchar</c>・
    /// <c>char</c>・<c>text</c>、Oracle の <c>VARCHAR2</c>・<c>CHAR</c>・<c>CLOB</c> など）かどうか
    /// </summary>
    /// <remarks>
    /// EF Core の Fluent へ <c>IsUnicode(false)</c> を出す判定に使う。出さないと EF Core はその列を Unicode の型
    /// （<c>nvarchar</c>）と見なし、検索・更新のパラメータと定数を Unicode で送るので、SQL Server は列の側を変換してから
    /// 比べ、索引が効きにくくなる。型マッパーは方言の型表記を見るが、この印は方言に依らず正規型の種類から決める
    /// （<c>CanonicalTypeTokenAttacher</c> が型カタログで解析して付ける）。解析できない型表記の列は false のまま。
    /// </remarks>
    public bool IsNonUnicodeString { get; init; }

    /// <summary>
    /// 列が固定長の文字列（正規型の <c>FixedString</c> / <c>AnsiFixedString</c>＝SQL Server の <c>nchar(n)</c>・<c>char(n)</c>
    /// など）かどうか
    /// </summary>
    /// <remarks>
    /// 同期の対象の表の主キーがこの型なら、生成時の Warning で名指しする（SQL Server は値を宣言の長さまで空白で詰めて
    /// 返すので、ローカルで作った行のキーが同期の後に空白詰めのキーへ置き換わる）。方言の型表記の文字列は見ず、
    /// <c>CanonicalTypeTokenAttacher</c> が型カタログで解析した正規型の種類から決める。解析できない型表記の列は false のまま。
    /// </remarks>
    public bool IsFixedLengthString { get; init; }

    /// <summary>
    /// 1 列＝1 テキスト入力として扱えない型（PostgreSQL の <c>inet</c>＝<c>System.Net.IPAddress</c>）かどうか
    /// </summary>
    /// <remarks>
    /// EditModel は入力文字列を値型なら <c>TryParse</c> で解析し、参照型は文字列として代入する。参照型で文字列でも
    /// バイナリでもない型を載せると、入力文字列をその型へそのまま代入する形になりコンパイルできない。配列列と同じく
    /// EditModel と値オブジェクトから外す（<see cref="IsExcludedFromEditModel"/>）。
    /// </remarks>
    public bool IsTextInputUnsupported { get; init; }

    /// <summary>
    /// 生成 EF Core の DbContext が Fluent の <c>HasColumnType</c> で EF Core のプロバイダへ教える列の型（例 <c>"jsonb"</c>）。
    /// プロバイダがプロパティの CLR 型から選ぶ既定の対応では書き込めない列にだけ値が入り、それ以外は <c>null</c>（出さない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 例：PostgreSQL の <c>date</c>・<c>timestamp</c> の <c>DateTime</c> の列は、列の型を教えないと Npgsql の EF Core の
    /// プロバイダが <c>timestamp with time zone</c> のパラメータで送り、Kind=Unspecified の値を断る。<c>json</c>・<c>jsonb</c>・
    /// <c>xml</c> の <c>string</c> の列は text で送り、PostgreSQL が断る。SQL Server の <c>money</c>・<c>smallmoney</c> の <c>decimal</c> の列は、既定の
    /// <c>decimal(18,2)</c> で送って小数 4 桁を 2 桁へ落とし、PostgreSQL の <c>money</c> の列は numeric で送って、比べる演算子が無いと断られる。
    /// </para>
    /// <para>
    /// 値は方言の型マッパー（プロバイダ層）が決めた固定の綴りで、図の型表記をそのまま渡さない（生成コードへ利用者の文字列を
    /// 流さない）。生成器は値をそのまま出すだけで、方言を知らない（DB 非依存の契約）。方言の既定の対応で読み書きできる型の
    /// 列には値を入れないので、どの方言でも同じ C# 型へ写る型だけの図（可搬図）の出力は方言に依らず同じまま。
    /// </para>
    /// </remarks>
    public string? EfCoreColumnType { get; init; }

    /// <summary>
    /// 期間の型（PostgreSQL の <c>interval</c>）を <c>TimeSpan</c> へ写した列の、月と年の成分の持ち方。期間の型でない列は
    /// <see cref="IntervalMonthPart.NotInterval"/>
    /// </summary>
    /// <remarks>
    /// <c>TimeSpan</c> は月と年を持てず、その成分のある値の行を読むと例外になる。生成時の診断で列を名指しするために運ぶだけの値で、
    /// 生成コードには出ない。配列（<c>interval[]</c>）は要素の値を引き継ぐ。
    /// </remarks>
    public IntervalMonthPart IntervalMonthPart { get; init; }

    /// <summary>配列型（<see cref="IsArray"/>）の列のうち、図の型表記が 2 次元以上で宣言しているか（例 <c>integer[][]</c>・<c>integer[3][3]</c>）</summary>
    /// <remarks>
    /// C# の型は次元に依らず 1 次元の配列（<c>int[]</c>）で、2 次元以上の値の行を読むと例外になる。生成時の診断の重さを
    /// 分けるために運ぶだけの値で、生成コードには出ない。
    /// </remarks>
    public bool IsMultiDimensionalArray { get; init; }

    /// <summary>EditModel・Mapper・値オブジェクトへ載せない列か（配列列と、テキスト入力で扱えない型の列）</summary>
    /// <remarks>
    /// 除外の判定はこの 1 つの述語に寄せる（EditModel の列・Mapper・値オブジェクト・EditModel の重複検証・
    /// 生成時 Info が同じ答えを使う）。写しを作ると、ある経路だけ列を載せてコンパイルできなくなる。
    /// </remarks>
    public bool IsExcludedFromEditModel => IsArray || IsTextInputUnsupported;
}
