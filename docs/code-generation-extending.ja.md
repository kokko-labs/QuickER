# 値オブジェクトと拡張

*[English](code-generation-extending.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [値オブジェクト（`GenerateValueObjects`）](#値オブジェクトgeneratevalueobjects)
- [partial 拡張点](#partial-拡張点)
- [生成される基底クラスの拡張](#生成される基底クラスの拡張)

## 値オブジェクト（GenerateValueObjects）

列を素の型（`int` / `string` など）ではなく、列ごとの**値オブジェクト型**（`CustomerIdValue` / `NameValue` など）として生成するオプションです（既定 OFF。CLI の `--generate-value-objects` / quicker.json の `GenerateValueObjects` / GUI「値オブジェクト」行の「全カラムを値オブジェクト化」チェックボックス）。
DB アクセスの選択（なし / QuickER 版 Repository / EF Core 版 Repository）に依らず選択でき、マルチターゲット・インメモリ・リモートとも併用できます。

ON にすると、全テーブルの列を列名でグローバルにグルーピングし、列名ごとに 1 つの値オブジェクト型を生成します。
主キーと同名の外部キー列は同一の型を共有するため、ID の取り違えがコンパイルエラーになります。
Entity のプロパティと Repository のキー型も値オブジェクトになります。

```csharp
// ICustomerRepository : IRepository<CustomerEntity, CustomerIdValue>
var customer = await customers.GetByIdAsync(CustomerIdValue.Create(1));

// orders.GetByIdAsync(customer.CustomerId) は OrderIdValue でないためコンパイルエラー
```

同名列と外部キー列の型は、次のように決まります。

| 場合 | 結果 |
|---|---|
| 同名列の定義が長さ・精度で食い違う | Warning 診断を出し、主キーの定義を優先して（主キーが無ければ最も広い定義で）1 つの型に揃える |
| 同名列の C# 型（内包値型）そのものが食い違う（`varbinary` の列と `varchar` の列など） | 生成時エラー |
| 外部キー列の列名が参照先と違う | 参照先（親側）列の値オブジェクト型を共有する（`orders.ship_customer_id` は `ShipCustomerIdValue` でなく `CustomerIdValue` になる）。型を共有した列は、生成時に Info 診断で一覧する |
| 外部キーの外部キー | 参照をたどった先の型へ揃える |
| 相互参照の循環に入った列 | 自分の列名に由来する型のまま |
| 同一の列が「異なる型に解決される親」を複数参照する | 生成時エラー |
| 親子で下地の C# 型が食い違う列ペア | 共有せず、列名に由来する型のまま |

C# 型そのものの食い違いをエラーにするのは、別の型を 1 つの値オブジェクトへ畳めないためです。
ER 図で列の型を揃えるか、別の列として扱えるよう列名を変えてください。
外部キー列が参照先の型を共有するのは、「同じ識別子は同じ値型」を型で表すための規則で、EF Core が要求する「外部キーと参照先キー（principal key）の CLR 型一致」もこれで満たされます。
自己参照テーブルの `parent_node_id → node_id` のような列名の違う外部キーは、列名ごとの別型のままだと EF Core のモデル検証が通りません。
型を共有した列を Info 診断で一覧するのは、列名由来の型名が変わるためです。

### 生成される型と検証

各値オブジェクトは `sealed partial class` で、コンストラクタは非公開・生成は静的ファクトリ経由のみです。
図の列定義から検証コードが自動生成されます（文字列は最大長、`decimal` は精度・スケールを、丸めずに弾きます）。

ただし**負のスケール**（PostgreSQL の `numeric(10,-2)`・Oracle の `NUMBER(10,-2)`）を宣言した列には、桁数の検証は付きません。
この型は「データベースに百単位で丸めさせる」ために書くもので、丸められる値を弾いてしまうとその使い方を塞ぐためです。
該当する列は生成時にお知らせ（Info）として名指しします（`[SqlColumnType]` の Precision / Scale と EF Core の `HasPrecision` も出ません）。
データベース側は値を丸めます（`numeric(10,-2)` は 1234 を 1200 として保存します）。

```csharp
var name = NameValue.Create("山田");   // 検証違反は ValueObjectValidationException

if (NameValue.TryCreate(input, out var vo, out var errors))   // 例外なしで検証
{
    entity.Name = vo!;
}

var errorList = new List<string>();
NameValue.Validate(input, errorList);      // VO を作らずに検証だけ
```

`Validate` は渡したコレクションへ違反を足すため、複数の値のエラーを 1 箇所へ集めたいときに向きます。
戻り値はその呼び出しで違反が無かったかを表すので、コレクションに前の値のエラーが既に入っていても判定として使えます。

基底クラスは値の型に応じて選ばれます。
値ベースの等価（`==` / `Equals`）に加えて、数値・日時系は比較演算子（`<` / `>=` など）、文字列は `Contains` / `StartsWith` / `EndsWith` を備えます。

### 各機能との統合（透過対応）

値オブジェクトは生成コード全体で透過に扱えます。
素の値へ手で開く必要はほとんどありません。

| 機能 | 挙動 |
|---|---|
| QuickER 版 Repository | SQL パラメータは内包値へ自動変換して束縛し、読み出しは `Create` で値オブジェクトへ復元する |
| `Query()`（式木） | 値オブジェクトどうしの比較・文字列の `Contains` などをそのまま SQL へ翻訳する |
| EF Core モード | Fluent 構成に値変換（`HasConversion`）と翻訳プラグイン（文字列メソッド・`.Value` 参照のサーバーサイド翻訳）を自動適用する |
| 名前付きクエリ | メソッドのパラメータは素の型のまま。生成される条件式が値オブジェクト比較へ自動変換する（IN はリストを持ち上げ） |
| EditModel | 確定値プロパティは `NameValue?` などの値オブジェクト。画面バインド用の `BindingXxx`（文字列）は `TryCreate` で検証し、エラーを `INotifyDataErrorInfo` へ載せる |
| JSON（`ToJson` / `Clone` / リモート転送） | **内包値として**直列化する（`{"customerId": 1}`。値オブジェクトのラッパー構造は JSON に現れない） |

> **注意**：DB や JSON からの読み出しも `Create` 経由で検証されます。
> 検証を通らない値が既存データに残っていると、DB からの読み出しは列を名指しした `InvalidOperationException`（内側の例外が `ValueObjectValidationException`）に、JSON からの読み出しは `ValueObjectValidationException` になるため、`OnValidate` で足す追加検証は既存データと整合させてください。

### string 主キーの GUID 化（UseGuidKeyForStringPrimaryKey）

`GenerateValueObjects` と併せて `UseGuidKeyForStringPrimaryKey`（CLI の `--use-guid-key-for-string-primary-key` / GUI「string 主キーを GuidKey 化」）を ON にすると、string 主キーの値オブジェクトが GUID 採番基底（`ValueObjectGuidKeyBase`）になります。
引数なしの `Create()` で、新しいキーを採番できます。

```csharp
// document_id が string 主キーの場合
var id = DocumentIdValue.Create();   // Guid.NewGuid() を文字列で内包した新キー
```

「主キーはアプリ側採番」という Repository 生成の前提を、採番ロジックを書かずに満たせます。

長さ検証は通常の string 値オブジェクトとまったく同じように効きます。
値オブジェクトが列の宣言幅を持ち、`Create` / `TryCreate` はそれを超える値を弾きます（Entity 側のプロパティに `[MaxLength]` が付かないのは、この検証を値オブジェクトが担うためです）。

引数なしの `Create()` が採番する値は、常に 36 文字（`Guid.NewGuid().ToString()`）です。
このオプションは図の string 主キーすべてに効くため、意図的に短いキー（たとえば 5 文字のコード列）も GuidKey になります。
宣言幅が 36 文字未満の列は、生成時に列名を名指しした警告が出たうえで生成は続行します。
その列では自動採番が実行時に必ず長さ検証で失敗しますが、短いキーを明示的に与える運用はそのまま使えます。

キーの比較は序数（大文字小文字を区別）です。
QuickER は DDL に `DEFAULT` を生成しませんが、QuickER の外で列に `DEFAULT NEWID()` を付けると、SQL Server は大文字の GUID を格納し、アプリ側の採番は小文字になります。
両者が混在すると、キー照合が外れます。

### 手書きの値オブジェクト

`Create` / `TryCreate` / `Validate` の本体は、`ValueObjectBaseCore<TSelf, TValue>` に 1 回だけ置かれています（基底クラスから継承した静的メソッドは `static abstract` インターフェイスメンバを満たします）。
そのため、図の列に対応しない概念（メールアドレス・期間・単位など）の値オブジェクトは、private コンストラクタ・`New`・`ValidateCore` の 3 メンバで書けます。

```csharp
public sealed class ContactMailValue
    : ValueObjectStringBase<ContactMailValue>,
        IValueObject<ContactMailValue, string>
{
    private ContactMailValue(string value) : base(value) { }

    static ContactMailValue IValueObject<ContactMailValue, string>.New(string value) => new(value);

    static void IValueObject<ContactMailValue, string>.ValidateCore(
        string value, ref List<string>? errors)
    {
        if (!value.Contains('@'))
        {
            (errors ??= new List<string>()).Add("メールアドレスには @ が必要です。");
        }
    }
}
```

- 形は生成物とまったく同じです。
  `ContactMailValue.Create(...)` / `TryCreate` / `Validate` が使え、JSON 変換・SQL パラメータバインド・行の組み立ても、生成された値オブジェクトと同じ扱いを受けます
- 検証規則を持たない値オブジェクトは `ValidateCore` ごと省略でき、2 メンバで成立します（インターフェイスの既定実装が検証なしにあたります）
- `ValidateCore` はエラーリストを参照渡し・未確保で受け取ります。
  最初の違反を足すときだけ確保する形（`(errors ??= new List<string>()).Add(...)`）にすると、正常な値の生成は何も確保しません
- 参照型の値（`string` / `byte[]`）で入力を信頼できない場合は、`ValidateCore` で `null` を弾いてください。
  値オブジェクトは null を包みません（NULL 許容列はプロパティ自体を null に保ちます）。
  生成された値オブジェクトが呼ぶ `ValueObjectRules.ValidateRequired(value, DisplayName, ref errors)` をそのまま使えます（false なら以降の規則を打ち切ります）
- `New` / `ValidateCore` は明示的実装なので、型の公開面には出ません。
  型引数経由の `TVo.New` は検証を迂回するため、`New` を自分で呼ばないでください（検証は `Create` / `TryCreate` の仕事です）。
  `New` は検証を通った値だけを受け、どの生成の経路も定義済みインスタンスを引いた後で `New` に届きます。
  そのため直接呼ぶと引き当ても通りません。
  `[DeclaredInstance]` のフィールドを持つ型では、定義済みインスタンスでなく新しいインスタンスを返し（中身は `New` がコンストラクタへ渡すものだけ）、定義の集合の外の値も作ります。
  手書きの `New` は呼ばれうるので、コメントに「到達しない」と書かないでください。
  ランタイムをパッケージから参照する構成では、`New` は IntelliSense に出ません（`[EditorBrowsable(EditorBrowsableState.Never)]`）。
  同じプロジェクトにランタイムをインライン出力する構成では出ます
- 基底は値の型で選びます。
  `ValueObjectStringBase`（文字列）・`ValueObjectOrderedBase<TSelf, TValue>`（数値・日時）・`ValueObjectBooleanBase`・`ValueObjectBinaryBase`・`ValueObjectGuidKeyBase`（GUID 文字列キー）で、それ以外は `ValueObjectBase<TSelf, TValue>` を直接使います

### 生の値からの生成（CSV / Excel の取り込み）

`TryCreateFrom` / `CreateFrom` は、CSV のフィールドや表計算のセルのように、下地の型に揃っていない値から値オブジェクトを作ります。

```csharp
// セルの値（string でも double でも DateTime でも）を、指定カルチャで読む
if (QuantityValue.TryCreateFrom(cell, culture, out var quantity, out var errors))
{
    entity.Quantity = quantity;      // 空セルなら quantity は null（エラーではない）
}

var amount = AmountValue.CreateFrom(cell, culture);   // 例外版・空セルは null
```

`IValueObject<TSelf>` は下地の型を型引数に取らないため、取り込みコードは値オブジェクトごとの分岐を持たずに書けます。

```csharp
private static T? ReadCell<T>(IXLTableRow row, int column, IFormatProvider? culture, List<string> errors)
    where T : class, IValueObject<T>
{
    if (T.TryCreateFrom(row.Cell(column).Value, culture, out var value, out var messages))
    {
        return value;
    }

    errors.Add(BuildCellErrorMessage(row, column, messages));

    return null;
}
```

- **空のセルは違反ではありません。**
  `null` / `DBNull` / 空文字は「未入力」として `true` と `null` を返し、エラーを 1 件も積みません（NULL 許容列はプロパティ自体を null に保つ設計に合わせています）。
  必須かどうかは EditModel の必須チェックの担当です。
  型が空欄を自分の値として引き取りたいときは `ConvertAbsentInput` フック（後述）を実装します。
  その場合の結果は null ではなく、フックが返したインスタンスです。
  空白だけの文字列は「空欄」ではなく、通常の変換に進みます
- **カルチャは呼び出し側が決めます。**
  `null` はインバリアントです。
  人が書いた日付書式（`2026/08/28`）を読むなら、その書式のカルチャを渡してください
- **数値は桁区切りを許します。**
  表計算の書式付き数値を文字列で読むと `1,234` で届くため、数値型は `NumberStyles` を明示して解析します。
  整数型は小数点を許さないので、`1,234.5` は `int` として通りません。
  文字列でない数も同じで、整数型（列挙を含みます）は小数部のある `double`・`float`・`decimal` を丸めずに断ります。
  表計算の数値セルが届く形の `2.0` のような整数の値は通ります
- **時差の書かれていない日時は、実行する PC の時間帯とみなします。**
  `DateTimeOffset` の値オブジェクトは、時差の無い文字列からも、表計算の日付のセル（`DateTime`）からも、その PC の時差を付けて作ります。
  `DateTimeKind.Utc` の `DateTime` だけは時差 0 です。
  日付のセルから `TimeSpan` の値オブジェクトは作れません
- **別の値に読めてしまう文字列は断ります。**
  24 時間以上の時刻は、`30:10:00` でなく、日を付けて `1.06:10:00` と書いてください。
  PostgreSQL の `cidr` の値は、ネットワークの外のビットが立った `10.0.0.1/8` と、アドレスを縮めた `1/32` を断ります。
  EditModel の入力欄も同じ形を断ります
- **バイナリの文字列は Base64 で読みます。**
  EditModel のバインディング入力と同じ記法なので、画面と取り込みで表記が割れません。
  `byte[]` の値はそのまま素通しです
- 変換できたあとは、通常の `TryCreate` と同じです。
  その型の検証（最大長・精度・`OnValidate`）がそのまま効きます
- 変換自体に失敗したときのメッセージは、`ValueObjectValidationMessages.InputNotConvertible` で差し替えられます
- カルチャを省略するオーバーロード（`TryCreateFrom(raw, out var value, out var errors)` / `CreateFrom(raw)`）は、インバリアントで解析します。
  機械が書いたデータ（直列化されたペイロード・書式が固定されたエクスポート）向けです。
  人が入力したテキストや表計算が書式付けた値はカルチャに属するので、`CreateFrom(raw, provider)` / `TryCreateFrom(raw, provider, …)` でカルチャを渡してください

### 定義済みインスタンスだけを受け付ける（列挙型の値オブジェクト）

値が閉じた集合になる概念（区分・モード・ステータス）は、`static readonly` で定義したインスタンスだけを返す値オブジェクトにできます。

#### 属性による宣言

宣言的な書き方はフィールドへの属性 1 つです。

```csharp
// 生成された StatusValue（int 列）を列挙型に拡張する——これ以外のコードは不要
public sealed partial class StatusValue
{
    [DeclaredInstance, Display(Name = "準備中")]
    public static readonly StatusValue Preparing = new(1);

    [DeclaredInstance, Display(Name = "測定中")]
    public static readonly StatusValue InProgress = new(2);

    [DeclaredInstance, Display(Name = "完了")]
    public static readonly StatusValue Completed = new(9);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

属性を付けたフィールドがその型の値の全集合になります。

- **すべての生成経路が定義済みインスタンスそのものを返します。**
  `Create` / `TryCreate` も、DB 読み出しも、JSON 復元も同じです
- **集合外の値は検証エラーとして拒否されます。**
  文言は `ValueObjectValidationMessages.ValueNotDeclared` で差し替えられます（他のメッセージと同じく、表示名と拒否された値が引数で届きます）
- `StatusValue.GetDeclaredInstances()` が宣言順の一覧を返すので、選択リストのソースにそのまま使えます
- フィールドの `[Display(Name = ...)]` は protected の `DeclaredDisplayName` で引けます。
  上の `DisplayValue` override が 1 行で済むのは、このためです
- 集合に入れたくない便宜上の定数は、単に属性を付けなければ入りません

フィールドの形には決まりがあります。
宣言する型自身の `public static readonly` であること、そして初期化を `Create` ではなく private コンストラクタで書くことです（`new(...)`。partial クラスなので届きます）。
`Create` を使えないのは、それが検証を通り、検証はまだ組み立て中の集合を照会するためです。
形が違うフィールドと重複した値は、初回使用時に報告されます。

ただし検出できない形が 1 つあります。
**初期化子の無いフィールド（恒久的に null）は、初期化途中のフィールドと原理的に区別できないため、集合は無音で無効のままになり、生成のたびに再走査が走ります。**
コンパイラがこの形に警告（CS8618 / CS0649）を出すので、放置しないでください。

属性は手書きの値オブジェクトにも同じように効きます。
バイナリ（`byte[]`）の値オブジェクトには対応していません。

入力の表記も宣言で引き取れます。
`InputText` はその表記の文字列入力をそのインスタンスとして読み、`ClaimsAbsent` は空欄入力（null / `DBNull` / 空文字）を引き取ります。
「○ か空欄か」のような記法は、読み（入力）と表示（`[Display]`）が宣言 2 行で閉じます。

```csharp
// 「○ か空欄か」で書かれるフラグ列: ○ → Marked・空欄 → Unmarked・表示は [Display] の名前
public sealed partial class MarkValue
{
    [DeclaredInstance(InputText = "○"), Display(Name = "○")]
    public static readonly MarkValue Marked = new(true);

    [DeclaredInstance(ClaimsAbsent = true), Display(Name = "")]
    public static readonly MarkValue Unmarked = new(false);

    public override string DisplayValue => DeclaredDisplayName ?? base.DisplayValue;
}
```

- 照合は Ordinal 完全一致（Trim なし・大小区別・カルチャ不参照）で、文字列入力だけが対象です。
  通常変換より先に効きます。
  非文字列（`true` や `9`）と変換可能な文字列（`"True"` / `"9"`）は通常変換され、結果は同じ宣言済みインスタンスへ解決されます
- 効くのは `TryCreateFrom` / `CreateFrom` だけです（EditModel の空欄入力・DB の NULL は変わりません）
- `[Display]` の名前は表示専用で、入力としては受けません（受ける表記は `InputText` で明示します）
- `ClaimsAbsent` は型につき 1 フィールドまでです。
  `InputText` の重複と、空文字の `InputText`（空欄述語に先取りされ絶対に一致しない設定で、意図は `ClaimsAbsent`）は、初回使用時に報告されます
- 後述のフック（`ConvertCustomInput` / `ConvertAbsentInput`）は、宣言表記より優先されます。
  正規化・別名・複数表記など、完全一致で書けない読み方はフックの領分です

#### フックによる拡張

以下のフックは属性では表せない形のために残っており、属性と併用できます（独自ロジックの引き当て（正規化・別名）や、型ごとのエラー文言）。
引き当ては `GetDefinedInstance` が定義済み集合より先に照会され、`OnValidate` はメンバーシップ検査に加えて走ります。
生成側の `New` は差し替えられず `TryGetDefined` もブリッジとして出力済みなので、拡張はブリッジが照会する partial メソッドに書きます（利用者の partial だけで完結し、生成器のオプションは要りません）。

```csharp
// 生成された ModeValue（int 列）を、フックだけで列挙型に拡張する（表・引き当て・拒否とも自前）
public sealed partial class ModeValue
{
    public static readonly ModeValue List = new(1) { ModeName = "List" };
    public static readonly ModeValue Edit = new(2) { ModeName = "Edit" };

    // 一度だけ構築します。フックは生成のたびに（行の読み出しでは行×列で）走るため、割り当てなしに保ちます
    private static readonly Dictionary<int, ModeValue> Defined =
        new[] { List, Edit }.ToDictionary(x => x.Value);

    public string ModeName { get; private init; } = string.Empty;

    public static IEnumerable<ModeValue> GetList() => Defined.Values;

    static partial void GetDefinedInstance(int value, ref ModeValue? defined) =>
        defined = Defined.GetValueOrDefault(value);

    // GetDefinedInstance だけでは未定義値を拒めません（New へ落ちるだけです）。対で検証を書いてください
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        if (!Defined.ContainsKey(value))
        {
            (errors ??= new List<string>()).Add($"表示モード {value} は定義されていません。");
        }
    }
}
```

> **注意**：フックで組む場合、未定義値の拒否は自動では付きません。
> `GetDefinedInstance` が決めるのは「検証を通った値に対して何を返すか」だけなので、拒む検証（上の `OnValidate`）を書き忘れると、集合の外の値が気づかないうちに `New` に落ち、「定義済み以外は受け付けない」という前提が破れます。
> また、フックの中から `Create` / `TryCreate` / `TryCreateFrom` を呼んではいけません。
> 生成の全経路がフックを通るため呼び出しが再帰し、結果のスタックオーバーフローは catch できません。

フックも属性と同じく `Create` / `TryCreate` の側に割り込むため、DB から読んだ行も JSON から復元した値も定義済みインスタンスになります（`ModeName` のような付随する状態が欠けたインスタンスが出回りません）。

手書きの値オブジェクトには partial フックが無いので、対応する interface のフックを直接実装します。
`GetDefinedInstance` は `TryGetDefined`、`OnValidate` は `ValidateCore`（こちらは検証本体そのものです）、後述の `ConvertCustomInput` は `TryConvertCustomInput`、`ConvertAbsentInput` は `TryConvertAbsentInput` に対応します。
フック名が違うだけで、中身も注意点も同じです。

値の代わりに名前で作れるようにしたいときは、partial フック `ConvertCustomInput` を実装します。
`TryCreateFrom` / `CreateFrom` は、通常の変換より先にこのフックを照会します。
ジェネリックな取り込み経路でも、具象型名を書いた呼び出しでも同じです。
受け付ける値には result を設定し、扱わない形は null のままにすれば通常の変換に落ちるため、`2` はそのまま動きます（固定文字列 1 つからインスタンスへ、という定型なら、前述の `InputText` で宣言的に書けます。フックは照合にロジックが要るとき用です）。

```csharp
static partial void ConvertCustomInput(object raw, IFormatProvider? provider, ref ModeValue? result)
{
    if (raw is string name)
    {
        result = GetList().FirstOrDefault(x => x.ModeName == name);
    }
}
```

これで、[生の値からの生成](#生の値からの生成csv--excel-の取り込み)のジェネリックな取り込みコード（`ReadCell<ModeValue>`）が `"Edit"` も `2` も受け付けます。
手書きの値オブジェクトは前述の対応どおり interface のフック `TryConvertCustomInput` を直接実装します。
どちらの形でも、フックの中から `TryCreateFrom` / `CreateFrom` を呼んではいけません（両者はこのフックを照会するため再帰します）。
また、フックから例外を投げないでください。
`TryCreateFrom` は失敗を戻り値で報告する契約で、例外はそのまま突き抜けます。

実装するのはフックだけにしてください。
`TryCreateFrom` 自体は、生成 VO でも手書き型でも実装してはいけません。
再実装はコンパイルできますが、具象型名を書いた呼び出しは基底の共有実装へ静的束縛されるため、その呼び形でだけ再実装が気づかないうちに飛ばされます。
差し替え点をフックにしているのは、まさにこのためです。

空欄入力（`null` / `DBNull` / 空文字）は `ConvertCustomInput` に届きません。
`TryCreateFrom` は、フックを照会する前に「成功と null」で確定するためです。
「○ か空欄か」のように空欄が値の片割れである記法を持つ型は、代わりに partial フック `ConvertAbsentInput` で空欄側を引き取ります（手書きの値オブジェクトは interface のフック `TryConvertAbsentInput` を直接実装します。上と同じ使い分けです。空欄から固定インスタンスへ、だけなら前述の `ClaimsAbsent` でも宣言的に書け、フックはそれより優先されます）。
カルチャは対称性のために渡されますが、空欄にテキストはないので実装では通常無視します。

```csharp
// 記法が「○ または空欄」のフラグ: ○ は ConvertCustomInput が、空欄はこちらが引き取る
// （空欄セルを null でなく False として取り込む）
static partial void ConvertAbsentInput(IFormatProvider? provider, ref MarkValue? result) =>
    result = False;
```

このフックが効くのは `TryCreateFrom` / `CreateFrom` だけです。
EditModel の空欄入力は確定値 null のままで（必須列なら必須チェックが報告します）、DB の NULL も null のプロパティとして読み戻されます。
このフックが決めるのは「取り込みの空欄セルが何を意味するか」であって、null の意味全般ではありません。
注意点は上と同じで、フックの中から `TryCreateFrom` / `CreateFrom` を呼ばないこと、例外を漏らさないことです。

`TryCreateFrom` / `CreateFrom` が入力を照会する順は、次のとおりです。

```mermaid
flowchart TD
  raw["TryCreateFrom / CreateFrom に渡した値"] --> blank{"空欄（null / DBNull / 空文字）か"}
  blank -- "はい" --> ab{"ConvertAbsentInput（フック）が引き取るか"}
  ab -- "引き取る" --> r1["フックが返したインスタンス"]
  ab -- "引き取らない" --> ca{"ClaimsAbsent の宣言があるか"}
  ca -- "ある" --> r2["そのインスタンス"]
  ca -- "無い" --> nul["成功・null"]
  blank -- "いいえ" --> cu{"ConvertCustomInput（フック）が扱うか"}
  cu -- "扱う" --> r3["フックが設定したインスタンス"]
  cu -- "扱わない" --> it{"文字列で、InputText と完全一致するか"}
  it -- "一致する" --> r4["そのインスタンス"]
  it -- "しない" --> conv["通常の変換のあと、TryCreate と同じ検証"]
```

### 自分で呼べる検証ルール

生成された `ValidateCore` が呼ぶ規則は固定 infra の public static メソッドで、列の宣言では表せない 4 種も同じ場所にあります。
`OnValidate` から呼んでください。
いずれもエラーリストを参照渡し・未確保で受け取るので、検証を通る値は何も確保しません。

```csharp
public sealed partial class ContactMailValue
{
    static partial void OnValidate(string value, ref List<string>? errors) =>
        ValueObjectStringRules.ValidateEmailAddress(value, DisplayName, ref errors);
}

public sealed partial class ProductCodeValue
{
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        // ASCII 英数字＋この型が許す記号 2 種
        ValueObjectStringRules.ValidateAsciiAlphanumeric(value, "-_", DisplayName, ref errors);
    }
}

public sealed partial class QuantityValue
{
    static partial void OnValidate(int value, ref List<string>? errors)
    {
        ValueObjectNumberRules.ValidateRange(value, 1, 999, DisplayName, ref errors);   // 閉区間
        ValueObjectNumberRules.ValidateMaxDigits(value, 3, DisplayName, ref errors);    // 符号は数えず 0 は 1 桁
    }
}
```

| ルール | 弾くもの |
|---|---|
| `ValueObjectRules.ValidateRequired(value, displayName, ref errors)` | `null`。false を返すので呼び出し側は打ち切れる（以降の規則はすべて値を触るため） |
| `ValueObjectStringRules.ValidateMaxLength(value, maxLength, displayName, ref errors)` | 長さ（UTF-16 コード単位＝`string.Length`）が上限を超える値。DB 側の単位（Oracle の BYTE 単位など）とは数え方が異なることがあります |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, allowedSymbols, displayName, ref errors)` | ASCII の英字・数字と `allowedSymbols` の文字以外（記号を一切許さないなら `""`）。全角の英数字は弾く |
| `ValueObjectStringRules.ValidateAsciiAlphanumeric(value, displayName, ref errors)` | ASCII の英字・数字以外。記号は一切許さない |
| `ValueObjectStringRules.ValidateAsciiVisible(value, displayName, ref errors)` | ASCII の印字可能な範囲 U+0021〜U+007E の外の文字。半角スペース・制御文字・全角文字・半角カナ・絵文字を弾く |
| `ValueObjectStringRules.ValidatePattern(value, pattern, displayName, ref errors)` | `Regex` が値の全体に一致しない値。最初の一致が値の先頭から末尾まで届く必要がある。パターンはアンカー付き（`^...$` か `\A...\z`）で書く（下を参照） |
| `ValueObjectStringRules.ValidateEmailAddress(value, displayName, ref errors)` | メールアドレスの形をしていない文字列（`@` がちょうど 1 つ・前後が非空・空白なし）。RFC 5322 の完全検証は意図的にしない。`MailAddress` を使わないのは、それが `Name <a@b>` 形式も解釈してしまうため |
| `ValueObjectNumberRules.ValidateMaxDigits(value, maxDigits, displayName, ref errors)` | 桁数が上限を超える整数（符号は数えない・0 は 1 桁） |
| `ValueObjectNumberRules.ValidateRange(value, minimum, maximum, displayName, ref errors)` | 閉区間の外の値。`IComparable<T>` なら何でも通るので日時にも使える |
| `ValueObjectDecimalRules.Validate(value, precision, scale, displayName, ref errors)` | 小数部が `scale` を、整数部が `precision - scale` を超える decimal。丸めず、末尾ゼロは scale に数える |

`ValidatePattern` はパターンが最初に見つけた一致で判定するので、パターンは値の全体を書きます。
アンカーが無いと、`a|ab` のような選択は最初の一致が `a` なので `ab` を断ります。
`^(?:a|ab)$` なら通ります。
一致が値の末尾まで届かなければ断ります（`$` が末尾の改行の直前で当たる場合も同じです）。
`Regex` は `[GeneratedRegex]` で 1 回だけ作ります。
パターンを文字列で受ける多重定義はありません。
パターンに時間切れを設定した場合、`RegexMatchTimeoutException` は検証の違反にならず、`Create` からそのまま出ます。
既定の文言はパターンを出しません。
`ValueObjectValidationMessages.PatternMismatch` はパターンを受け取るので、差し替える側がパターンごとに言い方を変えられます。

## partial 拡張点

生成されるクラスはメッセージ・表示名の差し替えに 2 つの方法を持ちます。
静的クラス・生成モード（インライン／パッケージ参照）を問わず共通の規則です。

- **一括**：固定 infra の static settable な `Func` を、アプリ起動時に差し替える。
  全インスタンスに効きます
- **個別**：差し替えた関数の中で分岐する。
  値オブジェクトの各メッセージは第 1 引数にその値オブジェクトの表示名を、EditModel の各メッセージは第 1 引数に確定値プロパティ名を、`GeneratedDisplayNames.Resolve` はメンバー名を受け取るので、1 つの差し替えが「全域」と「この型だけ」を兼ねます

```csharp
// 一括（起動時）: メッセージの日本語化、表示名から Description を使わない切替
ValueObjectValidationMessages.ValueRequired = static _ => "値を入力してください。";
EditModelMessages.Required = static (_, displayName) => $"{displayName}は必須です。";
GeneratedDisplayNames.Resolve = static (name, _) => name;   // Description を無視しメンバー名を使う
```

```csharp
// 型ごとの表示名: リゾルバが受け取るメンバー名で分岐する。
// nameof で書くと分岐が生成コードに対してコンパイルされる＝列がリネームされればビルドエラーになる
GeneratedDisplayNames.Resolve = static (memberName, description) =>
    memberName == nameof(CustomerEntity.Name) ? "氏名" : description ?? memberName;

// 型ごとの文言: その型自身の DisplayName（上のリゾルバに追従する）と照合して分岐する
ValueObjectValidationMessages.MaxLengthExceeded = static (displayName, maxLength, actualLength) =>
    displayName == NameValue.DisplayName
        ? $"氏名は {maxLength} 文字以内です（現在 {actualLength} 文字）。"
        : $"{maxLength} 文字以内で入力してください。（現在 {actualLength} 文字）";
```

```csharp
public sealed partial class NameValue
{
    // 追加の検証（自動生成の検証の後に呼ばれる）。リストは未確保のまま渡されるので、
    // 最初の違反を足すときだけ確保する＝検証を通る値は何も確保しない
    static partial void OnValidate(string value, ref List<string>? errors)
    {
        if (value.Contains(' '))
        {
            (errors ??= new List<string>()).Add("空白は使えません。");
        }
    }
}
```

```csharp
// プロパティ単位の文言差し替え。リゾルバは確定値プロパティ名を第 1 引数で受け取るので、
// nameof で分岐でき、そのプロパティが消えればコンパイルエラーになる
EditModelMessages.ParseFailed = static (propertyName, displayName, inputValue, typeName) =>
    propertyName == nameof(CustomerEditModel.Age)
        ? $"'{inputValue}' は年齢として正しくありません。"
        : $"'{inputValue}' cannot be converted to {typeName}.";
```

差し替え先の static クラスは次の 3 つです。
パッケージ参照モードでは、いずれも `QuickER.Runtime` パッケージに収載されます。

| static クラス | メンバー | 第 1 引数 |
|---|---|---|
| `ValueObjectValidationMessages` | `MaxLengthExceeded` / `ScaleExceeded` / `PrecisionExceeded` / `ValueRequired` / `DigitsExceeded` / `OutOfRange` / `InvalidCharacters` / `InvalidEmailAddress` / `InputNotConvertible` / `ValueNotDeclared` | 表示名 |
| `EditModelMessages` | `Required` / `StoredKeyEdited` / `ParseFailed` / `DuplicateValue` / `JoinValueObjectErrors` | 前 4 つは確定値プロパティ名（複合制約は名前の並び） |
| `GeneratedDisplayNames` | `Resolve` | メンバー名（Entity・EditModel プロパティ・値オブジェクトすべての表示名解決に使われます） |

個別の partial フックは、値オブジェクト側が `OnValidate`（ほかに前述の `GetDefinedInstance` / `ConvertCustomInput`）、EditModel 側は意味系のみ（`OnValidate` / `OnBeginEdit` / `OnEndEdit` / `OnCancelEdit` / `On{Property}Changing` / `Changed`・画面専用の項目の `CollectViewOnlyColumns`）です。
文言と表示名は中央リゾルバで解決するため、EditModel には文言系のフックがありません。
値オブジェクトを使わない構成で `property` という文字列の列があると、その列のフックが `OnPropertyChanged(string? value)` になり、自分の partial に書いた `OnPropertyChanged("Total")` はフックの呼び出しになって、変更の通知が出ません。
この EditModel では、`base.OnPropertyChanged("Total")` と書いて通知を出してください。
Entity 側は同じ理由でフックそのものがありません。

Entity の `DisplayName` は `GeneratedDisplayNames.Resolve`（実行時クラス名とテーブル説明を受け取ります）が解決するので、差し替えはそこでクラス名を分岐してください（`static (memberName, description) => memberName == nameof(CustomerEntity) ? "顧客" : description ?? memberName;`）。
既定のリゾルバはテーブルの説明を優先するので、表示名は図の説明へ書くだけでも足ります。

値オブジェクトの、画面に表示するための文字列 `DisplayValue`（virtual）の override も引き続き使えます。
値オブジェクトは `IFormattable` も実装しており、`price.ToString("N2")`（culture 指定のオーバーロードあり）が内包値を書式化します。
文字列補間・`string.Format`・WPF バインディングの StringFormat の書式指定子も、同じ経路で内包値に届きます。
書式指定子が無いときの結果は常に `ToString()` と同じです（`ToString()` の override も、手書きの override とバイナリ値オブジェクトの Base64 形の両方が、書式なしの補間にそのまま効きます）。
内包値が書式化できない型（string・byte[]・bool）も、同様に書式を無視します。
`DisplayValue` は「型が決めた表示」、`ToString(書式)` は「呼び出し側がその場で指定する書式」という使い分けです。

## 生成される基底クラスの拡張

生成コードが継承・実装する基底は、Entity・EditModel・値オブジェクト・リポジトリ契約・バックエンド実装・Mapper のすべてで 2 層になっています。

- **`*Core`**：実装の置き場である固定ランタイム。
  既定ではインラインで出力され、`--use-runtime-packages` では `QuickER.Runtime*` パッケージが持ちます。
- **素の名前の型**：QuickER がどの出力モードでも per-型コードと同じ場所へソースとして出力する `partial`（`EntityBase` / `EditModelBase<TSelf>` / `ValueObjectBase<TSelf, TValue>` / `ValueObjectStringBase<TSelf>` / `IValueObject` / `IRepository<TEntity, TKey>` / `SqlServerRepository<TEntity, TKey>` / `MapperBase<TEntity, TEditModel>` など）。
  拡張するのはこちらです。

次の 3 枚の図は、値オブジェクト、Entity と EditModel と Mapper、リポジトリのそれぞれで、この 2 層を示します。
箱には注記が付きます。
`<<runtime>>` は固定ランタイムの型、`<<extension>>` は拡張してよい素の名前の `partial`、`<<generated>>` はテーブル・列ごとに生成される型です。
注記の無い箱は .NET の型です。
矢印は 4 種類です。
白抜きの三角で終わる実線は、型から、それが継承するクラス・インターフェイスへ向かいます。
白抜きの三角で終わる点線は、クラスから、それが実装するインターフェイスへ向かいます。
型引数の名前を添えた点線の矢印は、その型引数の制約へ向かいます。
名前を添えた実線の矢印は、型から、その名前のプロパティの型へ向かいます。
テーブルごとの型は、`customers` テーブルの例です。

値オブジェクトです。
生成される値オブジェクトは、`IValueObject<TSelf, TValue>` の `New` と `ValidateCore` を明示実装します（`NameValue` は `IValueObject<NameValue, string>` の分を実装します）。

<!-- class-diagram: value-objects -->
```mermaid
classDiagram
class IValueObjectCore {
  <<runtime>>
}
class IValueObjectOfSelf["IValueObject#lt;TSelf#gt;"] {
  <<runtime>>
}
class IValueObjectOfSelfValue["IValueObject#lt;TSelf, TValue#gt;"] {
  <<runtime>>
  New(TValue value)$ TSelf
  ValidateCore(TValue value, errors)$
}
class IStringMatchValueObject~TSelf~ {
  <<runtime>>
}
class ValueObjectBaseCore~TSelf, TValue~ {
  <<runtime>>
}
class IValueObject {
  <<extension>>
}
class ValueObjectBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectOrderedBase~TSelf, TValue~ {
  <<extension>>
}
class ValueObjectDateTimeBase~TSelf~ {
  <<extension>>
}
class ValueObjectStringBase~TSelf~ {
  <<extension>>
}
class ValueObjectBooleanBase~TSelf~ {
  <<extension>>
}
class ValueObjectBinaryBase~TSelf~ {
  <<extension>>
}
class ValueObjectGuidKeyBase~TSelf~ {
  <<extension>>
}
class NameValue {
  <<generated>>
  New(string value)$ NameValue
  ValidateCore(string value, errors)$
}
IValueObjectCore <|-- IValueObjectOfSelf
IValueObjectOfSelf <|-- IValueObjectOfSelfValue
IValueObjectCore <|-- IValueObject
IValueObjectCore <|.. ValueObjectBaseCore
ValueObjectBaseCore <|-- ValueObjectBase
IValueObject <|.. ValueObjectBase
ValueObjectBase <|-- ValueObjectOrderedBase
ValueObjectOrderedBase <|-- ValueObjectDateTimeBase
ValueObjectBase <|-- ValueObjectStringBase
ValueObjectBase <|-- ValueObjectBooleanBase
ValueObjectBase <|-- ValueObjectBinaryBase
ValueObjectBase <|-- ValueObjectGuidKeyBase
IStringMatchValueObject <|.. ValueObjectStringBase
ValueObjectStringBase <|-- NameValue
IValueObjectOfSelfValue <|.. NameValue
```

Entity・EditModel・Mapper です。
`CustomerMapper` は `MapperBase<CustomerEntity, CustomerEditModel>` から派生し、`CustomerEditModel` の `Orders` プロパティは子の行を `EditModelCollection<OrderEditModel>` で持ちます。

<!-- class-diagram: entity-edit-model-mapper -->
```mermaid
classDiagram
class EntityBaseCore {
  <<runtime>>
}
class EntityBase {
  <<extension>>
}
class CustomerEntity {
  <<generated>>
}
class ICustomerColumns {
  <<generated>>
}
class INotifyPropertyChanged
class INotifyDataErrorInfo
class IEditableObject
class EditModelBaseCore {
  <<runtime>>
}
class EditModelBaseCoreOfSelf["EditModelBaseCore#lt;TSelf#gt;"] {
  <<runtime>>
}
class EditModelBase~TSelf~ {
  <<extension>>
}
class IEditModelRepositoryChecks~TRepository~ {
  <<runtime>>
}
class CustomerEditModel {
  <<generated>>
}
class ObservableCollection~T~
class EditModelCollection~T~ {
  <<runtime>>
}
class MapperBaseCore~TEntity, TEditModel~ {
  <<runtime>>
}
class MapperBase~TEntity, TEditModel~ {
  <<extension>>
}
class CustomerMapper {
  <<generated>>
}
EntityBaseCore <|-- EntityBase
EntityBase <|-- CustomerEntity
ICustomerColumns <|.. CustomerEntity
INotifyPropertyChanged <|.. EditModelBaseCore
INotifyDataErrorInfo <|.. EditModelBaseCore
IEditableObject <|.. EditModelBaseCore
EditModelBaseCore <|-- EditModelBaseCoreOfSelf
EditModelBaseCoreOfSelf <|-- EditModelBase
EditModelBase <|-- CustomerEditModel
IEditModelRepositoryChecks <|.. CustomerEditModel
ICustomerColumns <|.. CustomerEditModel
ObservableCollection <|-- EditModelCollection
EditModelBaseCore <.. EditModelCollection : T
EditModelCollection <-- CustomerEditModel : Orders
MapperBaseCore <|-- MapperBase
MapperBase <|-- CustomerMapper
EntityBaseCore <.. MapperBaseCore : TEntity
EditModelBaseCore <.. MapperBaseCore : TEditModel
```

リポジトリです。
エンジンごとの 5 本の実装基底は、共通の親を持ちません。
この例の `CustomerRepository` は SQLite のもので、`HttpCustomerRemoteRepository` はリモート面の HTTP クライアントです。

<!-- class-diagram: repositories -->
```mermaid
classDiagram
direction RL
class IRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class IRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class IRepository~TEntity, TKey~ {
  <<extension>>
}
class ICustomerRemoteRepository {
  <<generated>>
}
class ICustomerRepository {
  <<generated>>
}
class SqlServerRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqliteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class EfCoreRepositoryCore~TEntity, TKey, TContext~ {
  <<runtime>>
}
class InMemoryRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class HttpRemoteRepositoryCore~TEntity, TKey~ {
  <<runtime>>
}
class SqlServerRepository~TEntity, TKey~ {
  <<extension>>
}
class SqliteRepository~TEntity, TKey~ {
  <<extension>>
}
class EfCoreRepository~TEntity, TKey, TContext~ {
  <<extension>>
}
class InMemoryRepository~TEntity, TKey~ {
  <<extension>>
}
class HttpRemoteRepository~TEntity, TKey~ {
  <<extension>>
}
class CustomerRepository {
  <<generated>>
}
class HttpCustomerRemoteRepository {
  <<generated>>
}
IRemoteRepositoryCore <|-- IRepositoryCore
IRemoteRepositoryCore <|-- IRemoteRepository
IRepositoryCore <|-- IRepository
IRemoteRepository <|-- IRepository
IRemoteRepository <|-- ICustomerRemoteRepository
ICustomerRemoteRepository <|-- ICustomerRepository
IRepository <|-- ICustomerRepository
IRepositoryCore <|.. SqlServerRepositoryCore
IRepositoryCore <|.. SqliteRepositoryCore
IRepositoryCore <|.. EfCoreRepositoryCore
IRepositoryCore <|.. InMemoryRepositoryCore
IRemoteRepositoryCore <|.. HttpRemoteRepositoryCore
SqlServerRepositoryCore <|-- SqlServerRepository
SqliteRepositoryCore <|-- SqliteRepository
EfCoreRepositoryCore <|-- EfCoreRepository
InMemoryRepositoryCore <|-- InMemoryRepository
HttpRemoteRepositoryCore <|-- HttpRemoteRepository
SqliteRepository <|-- CustomerRepository
ICustomerRepository <|.. CustomerRepository
HttpRemoteRepository <|-- HttpCustomerRemoteRepository
ICustomerRemoteRepository <|.. HttpCustomerRemoteRepository
```

拡張面は常にソースとして出るため、ランタイムをインラインで同梱していてもパッケージ参照にしていても、同じ `partial` がそのままコンパイルできます。
つまり **`--use-runtime-packages` を切り替えても、拡張コードを書き換える必要はありません**。
移植できないのは `*Core` 型に対して `partial` を書いた場合だけです（パッケージ参照モードではコンパイル済みアセンブリの型になるため）。

各鎖の末端の型ごとのクラス（Entity・EditModel・値オブジェクト・Mapper・リポジトリの実装）は `sealed` です。
1 つの型はその型の `partial` クラスで、すべての型は素の名前の基底で拡張します。
生成されたクラスを継承する使い方はできません。
例外は `QuickErDbContext` で、sealed にしていないので、継承して構成を足したりテストのダブルを作ったりできます。

拡張面ごとの届く範囲と足せるものは、次のとおりです。

| 拡張面 | 届く範囲 | 足せるもの | 種類 |
|---|---|---|---|
| `EntityBase` | 全 Entity | メンバー・インターフェイス（足したプロパティは列ではない） | クラス |
| `EditModelBase<TSelf>` | 全 EditModel | メンバー・インターフェイス（`TSelf` を参照できる） | クラス |
| `ValueObjectBase<TSelf, TValue>` | 全値オブジェクト | メンバー（`Value` と `TSelf` を参照できる） | クラス |
| 値の形ごとのクラス（`ValueObjectStringBase<TSelf>` など） | その形の値オブジェクト | メンバー | クラス |
| `IValueObject` | 全値オブジェクト | 既定実装付きのメンバー・インターフェイス | インターフェイス（マーカー） |
| `IRepository<TEntity, TKey>` | 全リポジトリ（全機能面） | 既定実装付きのメンバーだけ | インターフェイス |
| `IRemoteRepository<TEntity, TKey>` | 全リポジトリ（リモート面） | 既定実装付きのメンバーだけ | インターフェイス |
| バックエンドの実装基底（5 本） | そのエンジンのリポジトリだけ | `protected` の共有ヘルパーなど | クラス |
| `MapperBase<TEntity, TEditModel>` | 全 Mapper | メンバー | クラス |

### 全 Entity・全 EditModel にメンバーを足す

ファイルは生成型と同じ名前空間へ置きます（分割出力なら `{RootNamespace}.Entities`。`--layered-output` では Entity の拡張面はドメイン層・EditModel の拡張面はプレゼンテーション層へ出ます）。

```csharp
public interface IAuditable
{
    string AuditLabel { get; }
}

// 図のすべての Entity へ届く
public partial class EntityBase : IAuditable
{
    public string DescribeRow() => $"{GetType().Name}/{RowState}";

    string IAuditable.AuditLabel => $"{DisplayName} ({RowState})";
}
```

`EditModelBase<TSelf>` も同様で、さらに `TSelf` から具象型を参照できます。
自分の part には型引数リストを書きます（`public abstract partial class EditModelBase<TSelf>`）。
制約は生成側の part が宣言済みのため省略できます。

EditModel の拡張面はこのジェネリック層だけです。
その下の非ジェネリックな配管はランタイムの基底型で型付けされているため、そこから受け取った参照（型の付かない `ParentModel` など）からは、足したメンバーが直接は見えず、具象 EditModel へのキャストが要ります。
具象 EditModel は、グラフ保存でその行を所有する親の型が一意なところでは型付きの `ParentModel` を生成して型の付かない方を隠すので（[グラフ保存が辿らない子](code-generation-saving.ja.md#グラフ保存が辿らない子)を参照）、この非対称が出るのは主に基底型に向けて書いたコードです。

`EntityBase` の partial へ足した読み書き可能なインスタンスプロパティは、QuickER 版 Repository・インメモリストア・値比較にとって**列ではありません**。
列として扱われるのは `[Column]` を持つプロパティだけで、この属性は生成列には必ず付きます。
そのため足したプロパティは SQL 文・`HasSameValues`・インメモリストアの列コピーのいずれからも外れます（`Query()` の述語で参照すると、SQL 方言バックエンドでは実在しない列を出す代わりに `NotSupportedException` で明示的に失敗します。インメモリバックエンドは述語を通常の C# として評価します）。

公開プロパティ自体を見る経路は 2 つあり、それぞれにオプトアウトが要ります。
JSON 経路（`ToJson` / `Clone`・リモート転送）は `[JsonIgnore]` で外せます。
EF Core は規約が継承分も含む公開の読み書きプロパティを写像するため、`GenerateEfCoreRepositories` 構成では足したプロパティに `[NotMapped]` を付けてください。

逆に列として扱いたければ、標準の `[Column("実在する列名")]` を付けます。
これがオプトインです。
名前は「テーブルに実在し、かつ生成プロパティがまだ写像していない」列でなければなりません（生成プロパティが写像済みの列名を指定すると、同じ列が SQL 文に 2 回載って DB で失敗します）。

### 全値オブジェクトにメンバー・インターフェイスを足す

`IValueObject` はすべての値オブジェクトが実装するマーカーで、値の形に依らず全部へ届く唯一の場所です。

```csharp
// 既定実装込みでインターフェイスを注入すれば、値オブジェクト側は 1 行も書かなくてよい
public partial interface IValueObject : IAuditable
{
    string IAuditable.AuditLabel => $"{DisplayValue}";
}

// 同じ理由で、マーカーに対する拡張メソッドも全部へ届く
public static class ValueObjectExtensions
{
    public static bool IsBlank(this IValueObject value) => value.UnderlyingValue is null or "";
}
```

クラス側で同じ役目を持つのが `ValueObjectBase<TSelf, TValue>` です。
値の形に依らず全値オブジェクトがこの型から派生するため、ここへ足したメンバーは全部へ届き、マーカーと違って `Value` と `TSelf` を参照できます。
自分の part には型引数リストを書きます（`public partial class ValueObjectBase<TSelf, TValue>`）。
制約は生成側の part が宣言済みのため省略できます。

「文字列の値オブジェクトだけ」のように 1 つの形だけを狙うなら、その形のクラスへ足します（`public abstract partial class ValueObjectStringBase<TSelf> { … }`）。
値の形ごとのクラスも生成コードで、いずれも拡張してよい `partial` です。

2 つの拡張面には役割の違いがあります。
メンバーを足す主流はクラスルートの `ValueObjectBase<TSelf, TValue>` で、こちらは型付きなので `NameValue` のような具象型の変数からそのまま呼べます。
マーカー `IValueObject` の `partial` が向くのは、次の 2 つの用途です。
値オブジェクトを `IValueObject` 型で受けて種類混在で扱う場面向けに、型ごとに明示実装で上書きできる既定実装を置くこと（上の `IAuditable` がその形です）。
そして、制約や DI 登録に使うインターフェイスを 1 箇所で全値オブジェクトへ実装させることです。
インターフェイスの既定実装はインターフェイス型の変数からしか呼べない（`NameValue` 型の変数からは見えません）ため、具象型から呼びたいメンバーはクラスルートへ置いてください。

**ジェネリック契約の `IValueObject<TSelf>` / `IValueObject<TSelf, TValue>` は拡張面ではありません。**
`IStringMatchValueObject<TSelf>` も同様です。
前 2 つは静的ファクトリの契約、3 つ目は各エンジンのクエリ翻訳が「文字列値オブジェクトの部分一致」を識別するための契約で、いずれもランタイム側に在ります。
そこへ書いた `partial` は、パッケージ参照モードではパッケージの型に対する `partial` になります。
非ジェネリックの `IValueObject` マーカーか、生成されるクラスを拡張してください。

### 全リポジトリにメンバーを足す（契約側）

`IRepository<TEntity, TKey>` は生成される `I{Entity}Repository` すべてが継承する全機能面、`IRemoteRepository<TEntity, TKey>` はネットワーク境界を越えられる操作だけのリモート面です。
どちらも拡張面なので、ここへ既定実装付きのメンバーを足すと、DI で受け取ったリポジトリ参照からそのまま呼べます。
エンティティにもバックエンド（QuickER 版 / EF Core / インメモリ / HTTP クライアント）にも依りません。

```csharp
// 図のすべてのリポジトリへ届く
public partial interface IRepository<TEntity, TKey>
{
    async Task<TEntity> GetRequiredAsync(TKey id, CancellationToken cancellationToken = default) =>
        await GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"{typeof(TEntity).Name} '{id}' was not found.");
}
```

```csharp
ICustomerRepository customers = provider.GetRequiredService<ICustomerRepository>();
var customer = await customers.GetRequiredAsync(1);
```

**足せるのは既定実装を持つメンバーだけです。**
本体のないメンバーを足すと、そのインターフェイスを実装している生成リポジトリがすべてコンパイルエラーになります（QuickER はその実装を生成しません）。

既定実装は仮想ディスパッチなので、リポジトリをデコレータで包んでいても正しく動きます。
上の `GetRequiredAsync` が呼ぶ `GetByIdAsync` は `this` に対するインターフェイス呼び出しで、デコレータが被せた実装へ落ちます。

`IRepository<TEntity, TKey>` は、リモート面 `IRemoteRepository<TEntity, TKey>` も継承します。
リモート面へ足したメンバーは全機能面の参照からも見え、加えて `I{Entity}RemoteRepository` だけに依存したコード（HTTP クライアント実装を含む）からも呼べます。
式木クエリや生 SQL を使うメンバーは全機能面へ、CRUD と保存だけで書けるメンバーはリモート面へ置いてください。

### バックエンドの実装基底へメンバーを足す（実装側）

バックエンドごとの Repository 基底も拡張面です。
`SqlServerRepository<TEntity, TKey>` / `SqliteRepository<TEntity, TKey>` / `EfCoreRepository<TEntity, TKey, TContext>` / `InMemoryRepository<TEntity, TKey>` / `HttpRemoteRepository<TEntity, TKey>` の 5 本で、実装が根本から違うため共通の親を持たない独立した枝です。
したがって、ここへ足したメンバーが届くのはそのエンジンのリポジトリだけで、複数エンジンを併用しているなら使うエンジンの分だけ足すことになります。

置き場として向いているのは、`{Entity}Repository` の手書き `partial`（名前付きクエリの手動実装など）から使う `protected` の共有ヘルパーです。
呼び出し側から見える面を増やさずに、実装の重複だけを 1 箇所へまとめられます。

```csharp
public abstract partial class SqlServerRepository<TEntity, TKey>
{
    /// <summary>手動実装のクエリが共通で使う定型（各 {Entity}Repository の partial から呼ぶ）。</summary>
    protected Task<int?> CountBySqlAsync(string sql, object? parameters = null) =>
        ExecuteScalarSqlAsync<int?>(sql, parameters);
}
```

### 全 Mapper にメンバーを足す

`MapperBase<TEntity, TEditModel>` は生成される `{Entity}Mapper` すべての基底で、これも拡張面です。
自分の part には型引数リストを書きます（`public partial class MapperBase<TEntity, TEditModel>`）。
制約は生成側の part が宣言済みのため省略できます。

### インターフェイスがある面・ない面

拡張面のうちインターフェイスとして用意されているのは、リポジトリ契約（`IRepository` / `IRemoteRepository`）と値オブジェクトのマーカー（`IValueObject`）だけです。
リポジトリは利用側から見たアクセス経路がそもそもインターフェイスであり、値オブジェクトは開ジェネリックの共通ルート（`ValueObjectBase<TSelf, TValue>`）を非ジェネリックの 1 つの型で束ねる必要があるためです。
Entity・EditModel・Mapper は具象クラスを直接持つ単一実装なので、対応するインターフェイスは設けていません。
これらはクラスの `partial` を拡張してください。
