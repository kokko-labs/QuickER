# 生成コードの使い方

*[English](code-generation.md) | 日本語*

QuickER が生成する C# コードの構成と、その使い方をまとめます。
読者は .NET の開発者を想定し、C# と、ADO.NET または EF Core の基礎知識を前提とします。
生成の手順は [CLI リファレンス](cli.ja.md)、動く実例は [samples/ec-order](../samples/ec-order) を参照してください。

## 目次

最初の「基本」は通読を想定しています。
生成したコードを使うために知っておくことは、この範囲に収まります。
残りの節は必要なものだけを読んでください。
値オブジェクトと、機能を足すオプション・出力の形を変えるオプションは、どれも既定では出力しないため、使わないオプションの節は読み飛ばせます。

**基本（通読）**

1. [生成されるもの](#生成されるもの)
2. [EditModel の保存ワークフロー](#editmodel-の保存ワークフロー)
3. [QuickER 版 Repository](#quicker-版-repository)
4. [クエリ（式木 → SQL 変換）](#クエリ式木--sql-変換)
5. [グラフ取得（`IncludeGraph`）](#グラフ取得includegraph)
6. [グラフ保存（親子まとめて 1 回で保存）](#グラフ保存親子まとめて-1-回で保存)
7. [Save フック（`ISaveHook`）](#save-フックisavehook)
8. [生 SQL の逃げ道](#生-sql-の逃げ道)
9. [重複の事前チェック（`CheckUniquenessAsync`）](#重複の事前チェックcheckuniquenessasync)
10. [参照の事前チェック（`CheckReferencesAsync`）](#参照の事前チェックcheckreferencesasync)
11. [EF Core モード（`GenerateEfCoreRepositories`）](#ef-core-モードgenerateefcorerepositories)
12. [テスト用インメモリ Repository（`GenerateInMemoryRepositories`）](#テスト用インメモリ-repositorygenerateinmemoryrepositories)

**列の種類ごとの扱い**

- [DB が値を作る列の比較](#db-が値を作る列の比較)
- [rowversion 列と楽観排他](#rowversion-列と楽観排他)
- [計算列・生成列](#計算列生成列)
- [DB が採番する列](#db-が採番する列)

**型と拡張**

- [値オブジェクト（`GenerateValueObjects`）](#値オブジェクトgeneratevalueobjects)
- [partial 拡張点](#partial-拡張点)
- [生成される基底クラスの拡張](#生成される基底クラスの拡張)

**機能を足すオプション**

- [無制限バイナリ列の除外（`ExcludeUnboundedBinaryColumns`）](#無制限バイナリ列の除外excludeunboundedbinarycolumns)
- [マルチターゲット Repository（sqlserver + sqlite）](#マルチターゲット-repositorysqlserver--sqlite)
- [双方向同期の支援（`--generate-sync-support`）](#双方向同期の支援--generate-sync-support)
- [リモート対応インターフェイス（`--generate-remote-contracts`）](#リモート対応インターフェイス--generate-remote-contracts)
- [リモートサービス（`--generate-remote-services`）](#リモートサービス--generate-remote-services)
- [デスクトップアプリで接続先を切り替える](#デスクトップアプリで接続先を切り替える)

**出力の形を変えるオプション**

- [ランタイムパッケージ参照モード（`--use-runtime-packages`）](#ランタイムパッケージ参照モード--use-runtime-packages)
- [層別フォルダ出力（`--layered-output`）](#層別フォルダ出力--layered-output)
- [生成コードのサブフォルダ（`--code-subdir`）](#生成コードのサブフォルダ--code-subdir)
- [API リファレンス（`.g.md`）](#api-リファレンスgmd)

**再生成と共存**

- [生成ファイルのヘッダー](#生成ファイルのヘッダー)
- [既存コードベースとの共存](#既存コードベースとの共存)
- [ライセンス注記](#ライセンス注記)

## 生成されるもの

| カテゴリ | 内容 |
|---|---|
| Entity | テーブルに対応する POCO。UI フレームワーク非依存（CommunityToolkit 等に依存しない）。`RowState`（Unchanged / Added / Updated / Removed）と `MarkAdded()` などの状態遷移メソッド、ナビゲーションプロパティ（親参照・子コレクション）を持つ |
| EditModel | 画面編集用のモデルと Entity との相互変換。各列は確定値と画面入力文字列（`BindingXxx`）の 2 表現を持つ |
| Mapper | Entity ⇄ EditModel の変換器。ロードは無損失（下記） |
| 値オブジェクト（オプション） | 列名ごとの値オブジェクト型（`CustomerIdValue` など）。`GenerateValueObjects` 有効時のみ（[値オブジェクト](#値オブジェクトgeneratevalueobjects) 参照） |
| Repository 共通契約 | `IRepository<TEntity, TKey>` と各エンティティのインターフェイス（`ICustomerRepository` など）。QuickER 版 Repository と EF Core 版 Repository が同じ契約を実装する |
| QuickER 版 Repository 実装 | 方言別（SQL Server / SQLite）の軽量実装＋ DI 登録拡張 |
| EF Core 版 Repository | `QuickErDbContext`（Fluent 構成込み）＋ EF Core 版 Repository ＋ DI 登録拡張 |
| ランタイム | 上記が使う固定コード（既定でインライン出力。パッケージ参照モードあり） |

```mermaid
flowchart LR
  ui["画面"] <-->|BindingXxx| em["EditModel"]
  em <--> mp["Mapper"] <--> en["Entity"]
  en -->|取得・保存| ct["Repository 共通契約"]
  q["QuickER 版 Repository 実装"] -->|実装する| ct
  ef["EF Core 版 Repository"] -->|実装する| ct
  vo["値オブジェクト（オプション）"] -.->|列の型| en
  rt["ランタイム"] -.->|固定コード| q
  rt -.->|固定コード| ef
```

> **前提**：Repository の生成は単一主キー・アプリ側採番が対象です（複合キー・DB 自動採番のテーブルは Entity / EditModel のみ利用できます）。

> **対象フレームワーク**：生成コードは .NET 10 で開発・検証しています。
> 現状は .NET 8 でもビルドできますが、保証はしません。
> ランタイム NuGet パッケージは `net10.0` 単独のため、パッケージ参照モードは .NET 10 が必要です。

### Mapper のロードは無損失

Mapper は確定値を Entity から直接コピーし、`BindingXxx` はその確定値から導出します。
入力文字列を解析して確定値を組み立て直すことはしません。
入力文字列の精度になるのはユーザーが実際に編集した欄だけなので、読み込んだだけで表示書式が表せないもの（`DateTime` の秒未満や `DateTimeKind` など）が落ちることはありません。

バイナリ列は防御的にコピーするため、ロードした EditModel の編集がロード元の Entity へ波及しません。
`date` 列（`datetime` ではない）はカルチャの短い日付書式で表示し、末尾に "0:00:00" が付きません。

### 生成される型の名前

テーブルの型の名前はテーブル名を単数形にして接尾辞を付けたものです。
`order_items` から `OrderItemEntity`・`OrderItemEditModel`・`OrderItemMapper`・`IOrderItemColumns` と、`IOrderItemRepository` などの Repository の型ができます。
接尾辞は、名前がまだその語で終わっていないときだけ付けます。
値オブジェクトの型の名前は列名から作り（`customer_id` から `CustomerIdValue`）、同じ綴りの列は、テーブルが違っても 1 つの型を共有します。

型名がぶつかるときは、生成が次のように知らせます。

| ぶつかり方 | 例 | 生成 |
|---|---|---|
| 2 つのテーブル・列が同じ型名を作る | `customer` と `customers`（どちらも `CustomerEntity`）、`order_edit_model`（`order` の EditModel と同じ `OrderEditModel`）、`i_order`（`order` の Repository 契約と同じ `IOrderRepository`） | それらを名指しするエラーで止まる |
| 生成コードがすでに使っている型の名前になる | テーブル `raw_sql`（`RawSqlMapper`）、テーブル `sync_binaries`（`ISyncBinaryColumns`）、列 `sql_parameter`（`SqlParameterValue`） | 止まる |
| リモートのエンドポイントの名前（エンティティのクラス名から `Entity` を外したもの）が大文字小文字だけ違う | `order_item` と `orderitem`（`OrderItem` と `Orderitem`） | リモートサービスを生成するかどうかに依らず止まる |
| それ以外の生成型名が大文字小文字だけ違う | 2 つのテーブルの列 `user_id` と `userid`（`UserIdValue` と `UseridValue`） | 警告で知らせる。生成物はこのままで動き、綴りをそろえると警告は出なくなる |

判定はオプションと出力の形に依らず、生成し得るすべての名前で行うので、オプションを有効にしても、それまで生成できていた図は壊れません。
その代わり、使っている構成ではぶつからない組でも断ります。

型名は C# と同じく大文字小文字を区別して比べます。
エンドポイントの名前だけが例外なのは、ルーティングが大文字小文字を区別しないためです。

### エンティティのメンバー名

エンティティのプロパティの名前は列名をパスカルケースにしたものです。
`user_id` から `UserId` ができます。
1 つのテーブルの 2 つの列が同じプロパティ名を作るとき（`user-id`・`user_id`・`USER_ID` はどれも `UserId`）は、生成がテーブルと列を名指しするエラーで止まります。

1 つのエンティティの 2 つのメンバー名が大文字小文字だけ違うときも止まります。
比べるメンバーは列のプロパティ・ナビゲーションプロパティと、どのエンティティも受け継ぐ `RowState` です。
ほかに受け継ぐメンバー（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は計算で出すだけで JSON に書かないので、列 `isadded` のような列とはぶつかりません。
たとえば、1 つのテーブルの列 `user_id` と `userid` は `UserId` と `Userid` を作り、列 `rowstate` は `RowState` と並ぶ `Rowstate` を、列 `orderlines` は子テーブル `order_lines` へのナビゲーション `OrderLines` と並ぶ `Orderlines` を作ります。
このコードはコンパイルできますが、エンティティを読み書きする JSON（リモートサービスと SQL Server の `Include` の読み込み）がプロパティ名の大文字小文字を区別しないので、実行時に失敗します。
判定はオプションに依らないので、リモートサービスを有効にしても、それまで生成できていた図は壊れません。
EditModel は JSON で読み書きしないので、メンバー名は大文字小文字を区別して比べます。

### ナビゲーションプロパティの名前

ナビゲーションプロパティは相手側のテーブル名から名付けます。
論理のリレーションも、実際のリレーションと同じようにナビゲーションを持ちます（[論理の制約](#論理の制約)を参照）。
親側は子テーブルの複数形（`Orders`。1 対 1 なら単数形）、子側は親テーブルの単数形（`Customer`）です。

同じ親テーブルと子テーブルの間に 2 本以上のリレーションがあるときは、その間の全リレーションを外部キー列から名付けます。
テーブル名だけで名付けると、同じ名前のメンバーが 2 つできるためです。
役割名は外部キー列の PascalCase から末尾の `Id` を除いたものです（`ship_customer_id` なら `ShipCustomer`）。
末尾が `Id` でない列と、`id` そのものの列は、親テーブルの単数形を後ろに付けます（`shipper` なら `ShipperCustomer`）。
子側は役割名です（`order.ShipCustomer`）。
親側は `{子の複数形}By{役割名}`（`customer.OrdersByShipCustomer`）で、1 対 1 なら `{子の単数形}By{役割名}` です。
自分自身を 2 本で参照するテーブルも同じ規則で、親側のナビゲーションだけを持ちます（`NodesByParent` と `NodesByOrigin` など）。
このため、2 つのテーブルの間へ 2 本目のリレーションを足すと、1 本目のナビゲーションの名前も変わります。

2 つのテーブルの間の両方向のリレーションは、テーブル名から作る名前が 1 つのクラスでぶつからない限り、その名前のままです。
たとえば、`customers` から `profiles` への 1 対 1 と、`profiles` から `customers` への 1 対 1 は、どちらも `customers` にメンバー `Profile` を作ります。
このときだけ、2 つのテーブルの間の全リレーションを、向きを問わず外部キー列から名付けます（`customer.Profile` と `customer.ProfileByCustomer`）。
逆向きの 1 対多どうしはぶつからないので、名前は変わりません（`customer.Profiles` と `customer.Profile`）。

同じ子の列を同じ親の列へ結ぶ外部キーが 2 本あるときは、同じ外部キーを 2 回定義したもので、役割名でも区別できません。
生成は両方の制約名を名指しするエラーで止まります。
片方を削除してください。

ナビゲーションプロパティの XML ドキュメントコメントは、相手側のテーブルの説明（説明が無ければ `The {テーブル名} table`）と、括弧の中のナビゲーションの種類を載せます。
同じテーブルへのナビゲーションを 2 つ以上持つテーブルでは、括弧の中に外部キーの列も添えます（`The users table (reference to the parent side, linked by the entry_user_id column)` など）。

### 論理の制約

図で論理にしたリレーションと一意制約（[論理の制約](database.ja.md#論理の制約)を参照）は、実際の制約と同じように生成します。ナビゲーション・`Include`・グラフ保存も同じです。
違いは、DB がその制約を持たないことです。

- 属性が印を持ちます。論理のリレーションの両側のナビゲーションには `[NavigationReference(..., IsLogical = true)]`、論理の一意制約には `[UniqueConstraint(..., IsLogical = true)]` が付きます。
  C# リバースはこの印を読み戻します（[取込とエクスポート](import-export.ja.md#c-コードcs)を参照）。
- 論理の一意制約を確かめるのはアプリだけです。
  `CheckUniquenessAsync`・EditModel のコレクション内の重複チェック・`ValidateUniquenessAsync` は数えますが、DB は重複を受け付けます。
  インメモリのストアも、DB と同じく重複を受け付けます。
- `CheckReferencesAsync` は論理の外部キーも数えます。子の行は、DB に制約が無くても行の値を使っているためです（[参照の事前チェック](#参照の事前チェックcheckreferencesasync)を参照）。
- 同期の実行は、断られた書き込みを論理の制約では説明しません（[競合](#競合)を参照）。

> **既知の割り切り**：生成する `QuickErDbContext` は、論理のリレーション（`HasForeignKey` つきの `HasOne` / `HasMany`）と論理の一意制約（`HasIndex(...).IsUnique()`）を実際の制約と同じように構成します。ナビゲーション・`Include`・保存の順にそれが要るためです。
> EF Core は外部キーの無いリレーションを持てないので、QuickER が使わない `EnsureCreated` とマイグレーションは、両方の制約を DB に作ります。
> 論理の一意制約だけが一意にする列を外部キーが参照すると、EF Core はその列を代替キーとして扱います。同じ値の行を 2 つ追跡すると失敗しますが、QuickER 版とインメモリの Repository は受け付けます。
> 生成は、そのような外部キーを警告で名指しします。

### DB 型と C# 型の対応

一部の DB 型は型の名前からは分からない C# 型へ写ります。

<!-- dialect-table: csharp-types -->

| DBMS | DB の型 | C# の型 | EditModel・値オブジェクト |
|---|---|---|---|
| SQL Server | `real`・`float(1)`〜`float(24)` | `float` | 通常どおり |
| SQL Server | `float`・`float(25)`・`float(53)` | `double` | 通常どおり |
| PostgreSQL | `integer[]` などの配列 | `int[]`（要素型の配列） | 外す |
| PostgreSQL | `interval` | `TimeSpan` | 通常どおり |
| PostgreSQL | `cidr` | `System.Net.IPNetwork` | 通常どおり |
| PostgreSQL | `inet` | `System.Net.IPAddress` | 外す |
| PostgreSQL | `time with time zone`・`timetz` | `DateTimeOffset` | 通常どおり |
| MySQL | `tinyint` | `sbyte` | 通常どおり |
| MySQL | `tinyint unsigned` / `smallint unsigned` / `mediumint unsigned` / `int unsigned` / `bigint unsigned` | `byte` / `ushort` / `uint` / `uint` / `ulong` | 通常どおり |
| MySQL | `tinyint(1)`・`bit(1)`・`boolean` | `bool` | 通常どおり |
| MySQL | `bit(8)` など、1 より大きい幅 | `ulong` | 通常どおり |
| MySQL | `year` | `int` | 通常どおり |
| MySQL | `timestamp` | `DateTime` | 通常どおり |
| MySQL | `char(36)` | `Guid` | 通常どおり |
| Oracle | `NUMBER(1)` / `NUMBER(3)` / `NUMBER(5)` / `NUMBER(10)` / `NUMBER(19)` | `bool` / `byte` / `short` / `int` / `long` | 通常どおり |
| Oracle | `INTEGER`・`SMALLINT`・`NUMBER(*,0)` | `decimal` | 通常どおり |
| Oracle | `TIMESTAMP WITH LOCAL TIME ZONE` | `DateTime` | 通常どおり |
| SQLite | `REAL`・`FLOAT`・`DOUBLE` | `double` | 通常どおり |
| 共通 | `geometry`・`hierarchyid`・`sql_variant` | `string` | 通常どおり |

最後の行は代替で、型カタログが解析できない DB 型は、生成を止めないために `string` へ倒します。
生成コードからはそれと分からないので、代替で決まった列は生成時の Info 診断が「テーブル.列（元の型表記）」で名指しします。
意図した型でなければ、図の側で型を書き換えてください。

MySQL の符号なし整数を符号なしの C# 型へ写すのは、ドライバと EF Core プロバイダーが返す CLR 型に合わせるためで、符号付きの範囲を超える値も読み出せます。
真偽値の慣習（`tinyint(1)`＝`bool`）は符号付きの列だけに効きます。

MySQL の `timestamp` は、MySQL のドライバがどちらも返す型の `DateTime` へ写します。
MySQL は値に時差を持たず、値はセッションの時間帯の時刻です。
`char(36)` は `Guid` へ写します（QuickER が MySQL へ `Guid` の列を書き出す表記で、ドライバはどちらも既定でこの列を `Guid` として返すため）。
**UUID でない値を持つ `char(36)` の列は読めません**。
MySqlConnector はその値を断り、MySql.Data は文字列で返すので、`Guid` のプロパティでは受けられません。
そうした列は図の型を `varchar(36)` などへ変えてください。
`Guid` は小文字の 36 文字で書くので、列の大文字の UUID は行を保存すると小文字になります。

PostgreSQL の配列列は **EditModel と値オブジェクトには載りません**。
EditModel は 1 列＝1 テキスト入力の投影で配列を表す記法が無く、値オブジェクトにすると等値が参照比較になって同じ内容の配列が等しくならないためです。
**配列の要素の長さも生成コードには載りません**（`varchar(20)[]` の 20 は要素の長さですが、`[MaxLength]` は配列では要素数の意味になるため、誤った検証を宣言しません）。
該当する列は生成時の Info 診断で名指しします。
**配列列を含む UNIQUE 制約は EditModel の重複検証の対象から外れます**（検証は構成列を EditModel のプロパティとして読むため、載っていない列は読めません）。
Repository の保存前チェックはこの制約にも効き、制約そのものもデータベースに存在します。
外した制約も生成時の Info 診断で名指しします。
エンティティのプロパティ・EF Core・インメモリ Repository・リモート転送では通常どおり扱えます。

SQLite の REAL アフィニティ（`REAL`・`FLOAT`・`DOUBLE` など、SQLite がそう扱う型の名前）は 8 バイトの倍精度で値を持つため、単精度の `float` では読み書きのたびに値の下位の桁が落ちます。

SQLite の `decimal` の列は精度とスケールを保つ `decimal` へ写りますが、SQLite は値を NUMERIC アフィニティで持ちます。
有効桁がおよそ 15 桁を超える値は丸めて保存され、`decimal` の範囲の端に近い値は保存すると読み戻せません（[SQLite の decimal の列](database.ja.md#sqlite-の-decimal-の列)を参照）。

PostgreSQL の `interval`・`cidr`・`inet` の C# 型はドライバ（Npgsql）が返す型です。
いずれも文字列としては読めません。
**`inet` の値を `IPAddress` で読むと、ネットマスク（`192.168.0.1/24` の `/24`）は落ちます**（Npgsql の既定の扱い）。
**`inet` の列は EditModel と値オブジェクトには載りません**（EditModel は 1 列＝1 テキスト入力の投影で、`IPAddress` を入力から組み立てる経路を持たないため）。
配列列と同じく、該当する列は生成時の Info 診断で名指しし、その列を含む UNIQUE 制約は EditModel の重複検証から外れます。

PostgreSQL の `date`・`timestamp`・`time with time zone`・`json`・`jsonb`・`xml` の列とその配列の列は、EF Core モードで列の型を宣言するので、EF Core で書けます（[EF Core モード](#ef-core-モードgenerateefcorerepositories)を参照）。

**主キーの列は図の NULL 許容の印に依らず NOT NULL として生成します**（生成する DDL も NOT NULL で作ります）。
プロパティはほかの主キーと同じく NULL を許さない型になり、そう読んだ列は生成時の Info 診断で名指しします。
図と生成コードを合わせるには、図の NULL 許容の印を外してください。

### DB 定義メタ属性

Entity には既定で DataAnnotations と DB 定義メタ属性（`[DbTableMeta]` / `[DbColumnMeta]`）が付き、方言中立の型トークン（`string(50)` / `decimal(10,2)` など）と説明が刻まれます。
生成コードは DB 定義の自己記述ドキュメントとしても機能します。

型トークンでは DB 型の綴りを復元できない列があります（`numeric` は `decimal` へ、`datetime` は `datetime2` へ畳まれます）。
その列については `[DbColumnMeta]` へ元の表記も `NativeType` として記録し、生成時に情報診断で名指しします。
C# リバースが図どおりの型表記を復元できるのは、この記録によるものです。

付与するかどうかは `IncludeDataAnnotations`（既定 ON）で切り替えます。
ただし QuickER 版 Repository・EF Core 版 Repository・インメモリ Repository のいずれかの契約を生成する構成では OFF にできません（診断エラー）。
ランタイムが `[Table]` / `[Key]` をリフレクションで参照するためです。
`[Column]` はこのオプションの対象外で、常に付与されます。
永続化の構造マッピングそのものであり、生成ランタイムはこの属性を持たないプロパティを列として扱わないためです。

## EditModel の保存ワークフロー

画面がバインドするのは EditModel、保存されるのは Entity で、その間を Mapper がつなぎます。
往復はいつも同じ 4 ステップです。

```mermaid
sequenceDiagram
  participant App as アプリ
  participant UI as 画面
  participant EM as EditModel
  participant Map as Mapper
  participant Repo as Repository
  App->>Repo: 1. GetByIdAsync
  Repo-->>App: Entity
  App->>Map: CreateEditModel(entity)
  Map-->>App: EditModel
  UI->>EM: 2. BindingXxx を書く（確定値へ変換）
  App->>EM: 3. Validate()
  App->>Map: 4. ApplyToEntity(editModel, entity, includeRemoved: true)
  App->>Repo: SaveAsync(entity)
  App->>Map: AcceptSaved(editModel, entity)
```

```csharp
var mapper = new CustomerMapper();

// 1. 取得して Entity を EditModel 化する（ロードは無損失）
var entity = await customers.GetByIdAsync(1);
var editModel = mapper.CreateEditModel(entity!);

// 2. 画面が BindingXxx 文字列を書き、そのたびに確定値へ変換される
editModel.BindingName = "Alice";
editModel.Orders[0].BindingAmount = "1200";

// 3. グラフ全体を検証する（必須入力・変換失敗・兄弟間の重複）
if (!editModel.Validate())
{
    foreach (var error in editModel.CollectErrors())
    {
        Console.WriteLine($"{error.Path}.{error.Property}: {error.Message}");
    }

    return;
}

// 4. 確定値を Entity へ書き戻して保存する（保存用途では includeRemoved: true を渡す）
mapper.ApplyToEntity(editModel, entity!, includeRemoved: true);
await customers.SaveAsync(entity!);

// 保存できたので、保存の結果を EditModel へ戻す
mapper.AcceptSaved(editModel, entity!);
```

新規行は既存 Entity へ適用するのではなく組み立てます。
`mapper.CreateEntity(editModel, includeRemoved: true)` を使い、コレクションごとなら `CreateEntities(collection, includeRemoved: true)` を使います。
保存の後は同じ EditModel と Entity（またはコレクションと Entity の並び）を `AcceptSaved` へ渡します。

```csharp
var newEntity = mapper.CreateEntity(newModel, includeRemoved: true);
await customers.SaveAsync(newEntity);
mapper.AcceptSaved(newModel, newEntity);

var entities = mapper.CreateEntities(editModels, includeRemoved: true);
await customers.SaveAsync(entities);
mapper.AcceptSaved(editModels, entities);
```

**`AcceptSaved` は、保存の結果を EditModel へ戻します。**
Mapper が組み立てた Entity ごとに、保存の後の状態を見ます。

- 保存で書いた行は Entity の列の値を読み戻してから Unchanged にします。
  新しい版、DB が作った値のうち実装先が Entity へ書き戻したもの、Before フックが入れた値（キーなど）が戻ります。
  そのため次の保存は正しい行を正しい版で更新します。
  子コレクションは作り直さないので、画面の選択は残ります。
- 除外した無制限バイナリ列の扱いは、生成するリポジトリで変わります。
  EF Core のリポジトリを生成しないときは、未取得として読み戻し、Entity の列も未取得の状態へ戻します。
  どちらを次に保存しても、保存済みの blob には触れません。
  EF Core のリポジトリは全列を読み書きするので、生成するときは EditModel が持っている blob をそのまま残し、次の EF Core の保存がそれを書きます。
  QuickER 版のリポジトリも一緒に生成するときは、blob を持つ EditModel を QuickER 版で保存すると、更新のガードに断られます。
  その保存の前に行を取得し直すか、生 SQL で列を書いてください。
- Save フックが飛ばした行は、状態も値もそのまま残ります。
  次の保存で、もう一度試します。
- フックが飛ばした子の削除は、削除待ちのまま残ります。
  `Remove()` した行は削除の追跡に、`MarkRemoved()` した行はコレクションに残ります。
- 削除した行の後始末は[行の削除](#行の削除-remove-と-markremoved)のとおりです。
  削除したルートは `Removed` のまま残ります。
  削除した単一のカスケード子も同じです。
- ルートの Entity からは、フックが削除を飛ばしたかが分かりません。
  飛ばしたときは `AcceptSaved(editModel, entity, deletionSkipped)` に `deletionSkipped: true` を渡し、ルートのコレクションは `AcceptSaved(editModels, entities, deletionSkipped)` に削除を飛ばした要素を返す述語を渡してください。
  引数を渡さなければ、どの削除も済んだとみなします。

**保存の間の変更は、保留のまま残ります。**
グラフを組み立てた後、`AcceptSaved` の前に行った編集・`MarkRemoved()`・`Remove()` は、その保存に入りません。
保存を受け入れてもそれらは残り、次の保存が書きます。
編集した値は読み戻しで消えず、その行は Updated になります（保存の外の編集と同じく、`ShouldMarkUpdated` が編集したどの列も外すときは Updated にしません）。
後から打った入力のうち、今の値に変換されるものと変換できないものは消えず、変換できないものは変換のエラーと一緒に残ります。
組み立てたときに変換できなかった入力も、変換のエラーと一緒に残ります。
保存はそのときの値を書いており、変換した値の無い入力には負ける相手が無いためです。
違う値に変換される入力は値に負けます。値はそのまま残り、入力はその値の表示に戻ります。
保存のフックがその列に別の値を書いたときと、後の編集が入力を変えずに値を変えたときに起きます。
後から印を付けた行は `Removed` のまま、後から外した行は削除の追跡に残ります。
値を編集したかは、組み立てたときの値と違うかで、プロパティの setter と同じ比べ方で判定します。
組み立ての後に差し替えた単一のカスケード子も、保存が書いたので受け入れます。
組み立ての後に取り消した削除だけは例外で、保存は行を消しています。
コレクションへ戻した行と、`MarkRemoved()` を `CancelEdit` で取り消した行は、その下の行と一緒に `Added` になり、次の保存がもう一度挿入します。
ルート・ルートのコレクション・子のコレクション・単一のカスケード子のどれも同じで、フックが削除を飛ばしたときだけは除きます。

> **既知の割り切り**：フックが削除を飛ばした単一のカスケード子は、親の Entity から飛ばしたことが分からないので、削除したものとして受け入れます。
> その削除を組み立ての後に取り消していると、子は `Added` になり、次の保存はまだ残っている行を挿入しようとして主キーで失敗します。
> その子の下の削除の追跡も解かれるので、その下で `Remove()` で退避していた行は `Added` になり、同じく失敗します。

EditModel 自身の `AcceptChanges()` は保存を見ずに EditModel を受け入れます。
フックが飛ばした行も含めてすべての行を Unchanged にし、何も読み戻しません。
削除を保存したルートも、行は消えていますが、出ていくコレクションが無いので Unchanged になります。
保存の後は `AcceptSaved` を使ってください。

**EditModel をロード・受け入れ・取り外しすると、行の編集は終わります。**
EditModel は `IEditableObject` を実装しています。
`DataGrid` の行の編集は `BeginEdit` で値を写し、`CancelEdit` で写した値へ戻します。
行の編集中かどうかは `IsEditing` で分かり、変わると `PropertyChanged` を上げます。
ロード（`ApplyToEditModel`）、保存が書いた行の `AcceptSaved`、`AcceptChanges()` は、写した値がもう行を表さないので、何も戻さずに行の編集を終わらせます。
保存した削除を取り消した行の `AcceptSaved` も、保存がその行と下の行を消しているので、それらの行の編集を同じく終わらせます。
行をコレクションから取り外す操作（`Remove`・インデクサでの置き換え・`Clear`）も、その行の編集を終わらせます。
`DataGrid` や `CollectionView` は行を取り外した後でその行の編集を取り消すので、終わらせないと取り消しが取り外しを元に戻してしまいます。
その後に届く `CancelEdit` は何もしません。

**EditModel へのロードは子コレクションを作り直します。**
`mapper.ApplyToEditModel(entity, editModel)` は、それまでの子コレクションのインスタンスを新しいものへ差し替えます（`CreateEditModel` が行うロードであり、画面が手元の EditModel を再読込するときの経路でもあります）。
したがって、古いインスタンスに紐づいたビューの状態（選択中の行など）は失われます。
旧コレクションへのイベント購読（CollectionChanged など）も、新しいインスタンスへ張り直しが必要になります。
そのコレクションが次の保存のために追跡していた削除も、一緒に失われます。
再読込は「子の編集内容を破棄してよい」ときにだけ行ってください。

**保存に使う結果を作るときは、必ず `includeRemoved: true` を渡してください。**
`includeRemoved` に既定値はなく、必須引数です。
保存用のグラフを作るのか（`true`）表示用なのか（`false`）を、呼び出しごとに明示します。
`false` は表示用途（帳票・プレビュー）のものです。
削除追跡中の行が結果に入らないため、そのまま保存すると削除が乗らず、ユーザーが消したはずの行が気づかないうちに残ります。
`AcceptSaved` が受け入れるのは、最後に `includeRemoved: true` で組み立てたグラフを保存した結果です。
表示用の組み立てはこれを変えませんが、保存用に 2 回組み立てると 2 回目が 1 回目を置き換えます。
最後に保存用に組み立てた Entity と違う Entity を渡すと、`AcceptSaved` は何も受け入れずに `InvalidOperationException` を投げます。
保存するグラフは 1 回だけ組み立て、保存してから受け入れてください。

### 行の削除: `Remove()` と `MarkRemoved()`

子行の削除には 2 つの方法があり、違いは「削除後に行がどこに居るか」だけです。

| 呼び出し | 行の行き先 | 主な用途 |
|---|---|---|
| `collection.Remove(item)` | コレクションから外れ、削除追跡（`RemovedItems`）へ入る。行は `Removed` になる | 画面から行が消える |
| `item.MarkRemoved()` | コレクションに残ったまま `Removed` になる | 取り消し線・グレー表示で保存まで画面に残す |
| `collection.Clear()` | 全要素がコレクションから外れ、削除追跡は行われない。先の `Remove()` で退避されていた行は削除前の状態へ復元されて解放される | 再読込などで画面の一覧を作り直す |

どちらも（`includeRemoved: true` を渡していれば）保存時に削除され、どちらも削除に使われるのはキーだけです。
同一インスタンスを戻すと削除追跡が解除され、削除前の状態へ復元されます。
コレクションは 1 つのインスタンスを 1 回だけ持ちます。
すでに持っているインスタンスを足すか別の位置へ代入すると `InvalidOperationException` になって何も変わらず、要素をその要素の位置へ代入し直すことはできます。
`AddRange`・`InsertRange`・コンストラクタは並び全体を先に確かめ、すでに持っているインスタンスか 2 回並んだインスタンスがあれば、何も入れずに断ります。
外している間の編集は、ここでも `Clear()` でも画面での編集と同じに数え、`Unchanged` へ戻る行は `Updated` で戻るので、次の保存がその編集を書きます。

`Clear()` だけは例外で、これは「削除」ではなく「表示の全消し」です。
**保留中の削除も一緒に消えます**（先の `Remove()` で退避された行は保存へ届かなくなります）。
追跡リストだけを捨てる実装のほうが危険で、退避された行が `Removed` のまま取り消す手段を失い、そのインスタンスを後から戻すと気づかないうちに削除対象がコレクションへ入ります。
全行を削除したいときは、`Clear()` ではなく 1 行ずつ削除・マークしてください。

削除される行が持ち込むのはキーだけです。
そのため、**削除マークされた行は `Validate()` / `CollectErrors()` と重複検証（兄弟間・DB 照合の両方）の対象外**になります（子孫も含めて部分木ごと）。
ユーザーが消した行の入力途中・変換不能な値・重複した値が、保存全体を止めることはありません。
Mapper の変換も同じ規則で、削除行の未入力の非キー列は必須扱いにせずスキップします。
エラー自体は行に登録されたまま残るため、行単位の表示（`HasErrors` / `GetErrors` ＝ `INotifyDataErrorInfo`）には出続け、行を戻せばそのまま検証へ戻ってきます。

保存が確定して `mapper.AcceptSaved` か `AcceptChanges()` を呼んだあとの後始末は自動です。

- `Remove()` で退避されていた行は追跡リストから解放されて部分木ごと Added に戻ります。
  行の実体はカスケード子孫ごと消えたので、同じインスタンスを戻せばグラフ全体が新しい行の挿入になります。
  `MarkRemoved()` した子孫はそのグラフに入らず、保存する前に削除した新しい行と同じく捨てます。
  その子孫の下の行も同じく Added になるので、後からその子孫に `MarkAdded()` を付けると、下の行と一緒に挿入します。
- `MarkRemoved()` でコレクションに残していた行はコレクションから外れます。
  削除済みの行を通常行として画面に復活させないためです。
  外れた行は `Removed` のままで、戻しても削除の対象にならず、保存する前に削除した新しい行と同じく保存に入りません。
  `MarkAdded()` を付けると、`MarkRemoved()` した子孫を除いて、その下の行と一緒に挿入します（その行の削除が子孫の実体も消したためです）。
- 削除を保存した行の下の削除の追跡も、その削除が下の行も一緒に消したので、同じく解かれます。
  削除したルート・要素・単一の子の下で `Remove()` で退避されていた行は、追跡リストから解放されて部分木ごと Added に戻ります（フックがその削除を飛ばしたときは除きます）。

単一のカスケード子だけは外す先がありません。
`MarkRemoved()` した単一子は受理後も `Removed` のままナビゲーションプロパティに残ります。
保存が確定したら、アプリ側で null を代入してください。
放置すると、次の保存が同じ行の削除を再び試みます。

**一度も保存していない新しい行を削除すると、そのまま捨てます。**
保存先に削除する行が無いので、Mapper はその行を Entity のグラフに入れません。
キーが未入力でもかまいません。
保存を受け入れると、その行はコレクションから外れます。
保存用に組み立てた後、その保存を受け入れる前に削除した新しい行は、保存が挿入しうるので、受け入れまで削除の追跡に入ります。
保存が挿入していれば追跡に残って次の保存が削除し、挿入していなければ受け入れで捨てます。
その保存で削除した行の下では何も挿入していないので、フックがその削除を飛ばしたときも受け入れで捨てます。
その保存が例外で失敗したときは、行は `RemovedItems` に残り、`HasChanges` も真のままです。
次の保存用の組み立てはその行を入れず、その保存を受け入れると捨てます。
この形の単一のカスケード子は上と同じく `Removed` のままナビゲーションに残ります。
行なし削除は QuickER 版 Repository では黙認、EF Core のグラフ保存では例外という既知の非対称があるため、null にしておくのが安全です。

### 画面専用の項目

画面には、表に列の無い入力が要ることがあります（確認の欄など）。
partial フック `CollectViewOnlyColumns` で EditModel の列の表へ足すと、列と同じようにチェックされます。

```csharp
public sealed partial class CustomerEditModel
{
    private string? _confirmation;
    private string _bindingConfirmation = string.Empty;

    public string? Confirmation
    {
        get => _confirmation;
        internal set => SetProperty(ref _confirmation, value);
    }

    public string BindingConfirmation
    {
        get => _bindingConfirmation;
        set => SetTextInput(ref _bindingConfirmation, value);
    }

    static partial void CollectViewOnlyColumns(List<EditModelColumn<CustomerEditModel>> columns)
    {
        columns.Add(
            new(
                nameof(Confirmation),
                nameof(BindingConfirmation),
                IsRequired: true,
                IsRequiredWhenAdded: false,
                DisplayName: static () => "確認",
                GetValue: static model => model.Confirmation,
                SetValue: static (model, value) => model.Confirmation = (string?)value,
                ToInput: static model => model.Confirmation ?? string.Empty,
                SetInput: static (model, input) => model.BindingConfirmation = input,
                GetInput: static model => model.BindingConfirmation
            )
        );
    }
}
```

フックは空のリストを受け取るので、列の後ろへ項目を足せるだけで、列を外したり並べ替えたりはできません。
基底がフックの足した項目に `EditModelColumn.IsViewOnly` の印を付けるので、項目に印を書く必要はありません。
表にすでにあるプロパティ名・入力のプロパティ名は `InvalidOperationException` で断ります。
この検査は EditModel の型の初期化で走るので、例外は型を最初に使ったときに `TypeInitializationException` に包まれて出ます。

画面専用の項目は、画面にかかわる次のものに加わります。

- `Validate()` の必須のチェック
- `RevertInput()`（確定値を入力へ書き戻し、入力のエラーを外す）
- 行の編集（`BeginEdit` / `CancelEdit`）
- 重複の値のエラー（列と同じく入力のプロパティに付く）

保存先の行にかかわるものには加わりません。
入力しても行は `Updated` にならず、参照チェックはこの項目から Entity を組まず、保存の後の読み戻しも触りません。
Mapper もこの項目を書きません。読み込みと保存の読み戻しは、値・入力の文字列・エラーを残します。
そのため、同じ EditModel へ別の行を読み込んでも、画面専用の項目はそのまま残ります。
入力を確定値へ戻すには `RevertInput()` を呼び、値そのものを消すには自分のコードでプロパティを書きます。

### 1 行で書ける入力の setter

入力の文字列の setter は、画面専用の項目でも手書きの EditModel でも 1 行で書けます。
どの助けも、入力を受け取って変換し、確定値を書き、変換のエラーを外すか付けます。
値・エラーの枠・メッセージは、同じ変換の生成の setter と同じです。

| 助け | 入力の変換先 |
|---|---|
| `SetTextInput(ref field, value)` | 文字列（空は null） |
| `SetParsedInput<TValue>(ref field, value)` | 型自身の `TryParse` と現在のカルチャで解析した値 |
| `SetBinaryInput(ref field, value)` | Base64 から戻したバイト列 |
| `SetValueObjectInput<TVo>(ref field, value)` | 文字列の値オブジェクト |
| `SetParsedValueObjectInput<TVo, TValue>(ref field, value)` | 解析できる型の値オブジェクト |
| `SetBinaryValueObjectInput<TVo>(ref field, value)` | バイナリの値オブジェクト |

値オブジェクトの助けは、値オブジェクトを生成するときと、パッケージ参照モードのときに出ます。
入力のプロパティの名前は呼び出したメンバーの名前が既定なので、setter の中から呼んでください。
列の表の入力のプロパティの名前に無い名前は、書く確定値が無いので、入力を保存する前に `InvalidOperationException` を投げます。
先に表へ項目を足してください（画面専用の項目なら `CollectViewOnlyColumns` で）。

解析できない入力は確定値を変えず、`EditModelMessages.ParseFailed` のメッセージを付けます。
その型名は、組み込みの型なら C# のキーワード（`int`）、System 名前空間の型なら型名（`DateTime`）、Base64 なら `byte[]`、それ以外は完全な名前です。
値オブジェクトが断った値は、その検証エラーをつないだものを付けます。

### Entity と EditModel が共有する規則：`I{Name}Columns`

EditModel を生成するとき、表ごとに Entity の名前から取った読み取り専用のインターフェイスが出ます（`CustomerEntity` から `ICustomerColumns`）。
Entity と EditModel の両方が実装するので、列に対して 1 回書いた規則を、画面と保存先の行の両方へ渡せます。

```csharp
// 生成の Entity と同じ名前空間に置く
public partial interface ICustomerColumns
{
    string Label => $"{CustomerId}:{Name}";
}

static string Describe(ICustomerColumns row) => $"{row.Label} ({row.IsActive})";

// 保存先の行にも画面にも同じ規則
Describe(entity);
Describe(mapper.CreateEditModel(entity));
```

メンバーの型は EditModel の確定値の型で、新しい行にはまだ値が無いので、NOT NULL の列でも NULL 許容です。
Entity は、自分のプロパティの型が違うメンバー（NOT NULL の値型の列）を明示的に実装します。
そのメンバーは公開でなく `[Column]` も持たないので、EF Core・リモートサービスの JSON・C# リバースからは見えません。

インターフェイスが並べるのは EditModel にある列です。
ナビゲーションと画面専用の項目は持たず、EditModel が外す配列の列と `inet` の列も外します。
`public partial` で宣言するので、自分の partial で既定の実装つきのメンバーを足せます（インターフェイス越しに呼びます）。
置き場は Entity と同じで、`--layered-output` では domain の層です。

列のプロパティ名がインターフェイスの名前と同じになる列は、メンバーが囲む型の名前を持てないので、生成が止まります。
インターフェイスの名前が生成コードのほかの型の名前になる表も止まります（`sync_binary` と `sync_binaries` は、同期の支援が宣言する `ISyncBinaryColumns` になる）。

## QuickER 版 Repository

依存最小（ADO のみ）の軽量 Repository です。
対象方言は SQL Server（プレーン SELECT・`Include` のある取得は `FOR JSON`）と SQLite（プレーン SELECT ＋ マルチクエリ）で、DI 登録拡張はエンジン別の名前（`AddGeneratedSqlServerRepositories` / `AddGeneratedSqliteRepositories`）で生成されます。

```csharp
// DI 登録（生成される拡張メソッド。方言に応じて SqlServer / Sqlite を選ぶ）
var provider = new ServiceCollection()
    .AddGeneratedSqliteRepositories(connectionString)
    .BuildServiceProvider();

var customers = provider.GetRequiredService<ICustomerRepository>();
```

この登録はエンティティ非依存の生 SQL 実行器 `ISqlExecutor` も登録し、登録する各リポジトリへ渡します。
そのため、生成拡張のあとに独自実装を登録すれば（生 SQL にログ・計測・再試行を挟むラッパーなど）、リポジトリの生 SQL メソッドもその実装を経由します。
手で `new` するリポジトリは実行器を省略可能な第 3 引数で受け取り、省略時は既定実装を組みます。

### 接続とスキーマの立ち上げ

接続を開くのは生成された `SqlConnectionFactory` で、**SQLite では外部キー強制を既定で有効**にします。
SQLite が外部キーを検査するのは接続側が要求したときだけなので、これがないと生成 DDL の外部キーが気づかないうちに無効になります（親のない子行が入り、親を消しても子が残る）。
スキーマが制約を宣言している以上、強制されるのが既定として正しいという判断です。
接続文字列の `Foreign Keys` 指定はそのまま尊重するので、`Foreign Keys=False` を明示すればプロバイダ本来の挙動に戻せます。

QuickER が生成した DDL からスキーマを作る用途には、`SqliteSchemaBootstrap.ApplyDdlAsync` / `SqlServerSchemaBootstrap.ApplyDdlAsync` があります。
接続を開いてスクリプト全文を 1 回で実行します。

```csharp
var ddl = await File.ReadAllTextAsync("Shop.sql");
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl);

// 大きなスクリプトを遅いマシンへ流すときはコマンドタイムアウトを伸ばせる（既定 null はプロバイダ既定）
await SqliteSchemaBootstrap.ApplyDdlAsync(connectionString, ddl, TimeSpan.FromMinutes(5));
```

これは開発・テスト・サンプル向けのブートストラップであり、スキーマ管理ではありません。
バージョンも既存の状態もロールバックも知らないため、使い捨てでない DB にはマイグレーションツールを使ってください（EF Core モードが既存スキーマへの接続専用で、Migrations を範囲外としているのと同じ線引きです）。

SQLite のファクトリは接続を開くたびに（プールから戻った接続も含めて）SQLite の busy timeout を接続文字列の `Default Timeout`（指定しなければ 30 秒）に合わせます。
別の接続がデータベースをロックしているとき、文はすぐに失敗せず、ロックが解けるのを待ちます。
プロバイダ自身がロックで待ってやり直すのは各文の最初の step だけです。
2 回目以降の step で確定する書き込み（トランザクションの外で `QueryBySqlAsync` / `QueryProjectionBySqlAsync` / `ExecuteScalarSqlAsync` / `ExecuteSqlAsync` へ渡した `RETURNING` つきの `INSERT`・`UPDATE`・`DELETE` など）は、これが無いと、別の接続が読んでいるだけで「database is locked」で失敗します。
`Default Timeout=0` は、プロバイダ自身のコマンドと同じく上限なしの意味です。

この仕組みから、次の 3 つのことが言えます。

- SQLite が待っている間は、キャンセルトークンを見ません。
  取り消した呼び出しが戻るのは、ロックが解けたときか上限に達したときです。
- 待つのは、生成された `SqlConnectionFactory` が開いた接続だけです。
  自前の `ISqlConnectionFactory` を渡したリポジトリでは、そのファクトリが busy timeout を当てない限り待ちません。
  EF Core 版 Repository はインターセプターで同じように待ちます（[EF Core モード](#ef-core-モードgenerateefcorerepositories)を参照）。
- 接続文字列には busy timeout のキーワードがありません。
  別の値にしたいときは、開いた接続で `PRAGMA busy_timeout` を実行してください。
  後から設定した値がその接続を次に開くまでファクトリの値に代わります。

### 基本操作

```csharp
await customers.InsertAsync(new CustomerEntity { CustomerId = 1, Name = "山田" });
var one  = await customers.GetByIdAsync(1);
var all  = await customers.GetAllAsync();
one!.Name = "山田（改名）";
await customers.UpdateAsync(one);
await customers.DeleteAsync(1);
await customers.BulkInsertAsync(manyCustomers);   // 一括挿入
```

`BulkInsertAsync` の契約はすべての実装先で共通です。
`null` 要素はスキップされ（グラフ保存のリスト内 null と同じ流儀）、戻り値は実際に挿入した行数だけを数えます。
空コレクションは接続を開かずに 0 を返し、呼び出し時点でキャンセル済みのトークンは何も書き込む前に例外になります。
各行は、その行が持つ外部キーのとおりに書き込まれ、エンティティのナビゲーションは読みも書き換えもしません。
同じバッチの別の行をナビゲーションで指す行も自分の外部キーのまま保存され、呼び出し側のエンティティのナビゲーションと外部キーは呼び出す前のまま残ります。
QuickER 版 Repository は渡した順に挿入するため、自己参照の親はそれを参照する行より先に渡してください。
EF Core は依存の順に文を並べ替え、インメモリ Repository は外部キーを検査しないため、親を先に渡す順がすべての実装先で通る順です。

SQL Server では `SqlBulkCopy` 経由になりますが、`CheckConstraints` を常時付けています。
外部キー・CHECK 制約が検査されるため、行単位の `InsertAsync` が弾く行は一括追加でも弾かれます。
`SqlBulkCopy` は指定しない限りこれらを検査せず、放置すると「一括追加だけが不正な行を通す」非対称になるためです。
`FireTriggers` も常時付けており、テーブルの挿入のトリガーは `InsertAsync` と同じく動きます（[トリガーのある表](#トリガーのある表)）。
`KeepNulls` も常時付けており、DEFAULT のある列にも `null` は NULL として入ります（`InsertAsync` と同じ）。
タイムアウトは接続文字列の `Command Timeout` に従います（指定が無ければ 30 秒）。

行単位の `InsertAsync` の値はサーバーが列に合わせますが、`SqlBulkCopy` はクライアントの側で合わせるため、QuickER 版 Repository はコピーの前にサーバーと同じ形へ値を合わせます。
`datetime2(n)`・`time(n)`・`datetimeoffset(n)` の列の桁を超える小数秒は四捨五入します（ちょうど半分は上げ、日付も繰り上がります）。
丸めると型の範囲を超える値は、その桁の最後の値で止めます（`datetime2(2)` の列の `DateTime.MaxValue` は 9999-12-31 23:59:59.99 で保存されます）。
列の長さを超えた分が半角の空白（U+0020）だけの文字列と、超えた分が `0x00` だけのバイナリは、`InsertAsync` でサーバーがするのと同じく列の長さで切ります。
Unicode でない列はサーバーが末尾の空白を見る前に文字をコードページへ変換するため、超えた分がコードページで空白に置き換わる文字（全角の空白など）の値は、`InsertAsync` では保存され、`BulkInsertAsync` だけが断ります。
列の範囲の外の値（超えた分に空白以外を含む文字列や、精度に入らない `decimal` など）は、どの経路でも断られます。
例外の型と文は経路で違う（`SqlBulkCopy` はクライアントの側で長さを照らして `InvalidOperationException` を投げるなど）ので、例外の型で分岐しないでください。

## クエリ（式木 → SQL 変換）

```csharp
var result = await customers.Query()
    .Where(c => c.Name.Contains("山田") && c.Balance >= 1000m)   // LIKE はワイルドカードを自動エスケープ
    .OrderBy(c => c.CustomerId)
    .Skip(20).Take(10)                                           // ページング
    .Include(c => c.Orders)                                      // 親→子コレクション
        .ThenInclude(o => o.OrderLines)                          // 再帰的にロード
    .ToListAsync();
```

`Query()` は Repository 共通契約にあり、QuickER 版・EF Core・インメモリのどの Repository でも使えます（リモートの面にはありません）。
この節の翻訳の規則は QuickER 版 Repository の翻訳器のものです。
EF Core 版は EF Core 自身が翻訳し、インメモリ版は式木を C# として評価します。
`OrderBy`・`OrderByDescending` は、どの Repository でも LINQ の `ThenBy` と同じく前の並びの後ろへ足します。
LINQ の `OrderBy` のように前の並びを置き換えません。
すでに並びにあるキーは並びをもう変えないので、QuickER 版 Repository はそのキーを SQL に出しません。
列を絞れる射影（`ToProjectionListAsync` と、射影を返す名前付きクエリ）も同じように分かれます。
EF Core はセレクタ全体を SQL へ翻訳するので、セレクタの中の計算は DB の規則に従います。
SQL Server では `x.Code.Length` が末尾の空白を数えない `LEN` になり、`x.Name.ToUpper()` は照合順序に従い、`ToString()` は DB の文字列の書式になります。
QuickER 版とインメモリ版は、セレクタが参照する列を取得してから、セレクタを C# で評価します。
どの実装先でも同じ結果が要るときは、こうした計算をセレクタに書かず、取得した値の側で行ってください。

同じナビゲーションを重ねて指定した `Include` / `ThenInclude` は 1 本のノードへマージされます。
そのため EF Core と同じ分岐イディオムで、`Orders` の下に複数の枝を書けます（`Include(c => c.Orders).ThenInclude(o => o.OrderLines)` に続けて `Include(c => c.Orders).ThenInclude(o => o.Customer)` と書く形）。
どの Repository も、読み込んだ行どうしを自動ではつなぎません。
そのため、各注文の `Customer` のような親への参照は `Include` したときだけ埋まります。
上の 2 本目の枝がその参照を埋めます。
EF Core 版は追跡しないクエリで問い合わせ、EF Core が `Include` の木の外で自分でつないだものを元に戻すので、同じグラフを返します。
ただし EF Core 版はこの枝を書けず、クエリの実行時に EF Core が循環として `InvalidOperationException`（"results in a cycle"）で断ります。
直前のナビゲーションの逆向きを辿る枝（ここでは `Orders` → `Customer`）は、QuickER 版 Repository とインメモリ版でだけ使えます。
自己参照を同じ向きにもう一度辿る形（`Include(c => c.Children).ThenInclude(c => c.Children)` など）は対象外で、EF Core 版 Repository でも使えます。

翻訳できるのは、等値・比較・`&&` と `||`・`Contains` / `StartsWith` / `EndsWith`（LIKE）・リストの `Contains`（IN）・日付部品（`Year` など）・`string.IsNullOrEmpty` と `string.IsNullOrWhiteSpace`・値オブジェクト比較です。
IN の検索の要素には日付部品も書けます（`days.Contains(x.ShippedAt.Value.Date)`）。
NULL 許容の列は `.Value` 経由でも読めます（`x.ShippedAt != null && x.ShippedAt.Value.Year == 2024`）。
NULL 許容の `bool` の列を素の条件に書く形（`x.IsShipped != null && x.IsShipped.Value`）と並び替えのキー（`OrderBy(x => x.IsShipped!.Value)`）も含みます。
並び替えでは、`NULL` の行は SQL が `NULL` を並べる位置に並びます（C# はその行で例外になります）。
クロージャの変数・定数・それらどうしの比較のように列を読まない部分は、翻訳の前に評価して定数の条件にします。
`&&` と `||` は C# と同じく左辺で結果が決まればそこで止まるため、`filter == null || x.Name == filter` は `filter` が null のとき何も絞りません。
文字列一致のパターンも同じで、`filter` が null のとき、`filter == null || x.Name.Contains(filter)` は何も絞らず、`filter != null && x.Name.Contains(filter)` はどの行にも一致しません。
列を読まない条件の `test ? a : b` も、C# が選ぶ枝だけを見るため、`filter == null ? true : x.Name.Contains(filter)` は EF Core とインメモリで何も絞りません（QuickER 版の Repository は条件演算子を翻訳しません）。
C# が評価する位置の `null` のパターンは、どの実装先でも `ArgumentNullException` になります。
射影（Select）・GroupBy・Join・算術式は未対応で、実行時例外になります（生 SQL か EF Core で回避してください）。

**ナビゲーションプロパティは述語にも並び替えキーにも書けません。**
`Where(o => o.Customer == null)` は `NotSupportedException` になります。
ナビゲーションは自分の列を持たないため、外部キー列で絞ってください（`Where(o => o.CustomerId == null)`）。
インメモリも同じく断ります（保存している行はナビゲーションを持たず、評価できないため）。
EF Core はこの述語を独自の結合へ翻訳するので、この制限はありません。

**`Skip` と `Take` は `CountAsync` と `AnyAsync` にも取得と同じ意味で効きます。**
`CountAsync` は同じクエリで `ToListAsync` が読む行の数を、`AnyAsync` は 1 行でも読むかを返します。
`Skip` か `Take` のあるクエリでは `ExecuteDeleteAsync` を使えません。
一括削除は条件に合う行をすべて消すので、文を 1 つも流す前に `NotSupportedException` で断ります。
条件で行を絞るか、そのページを読んでから、その行を消してください。
リモートの面には `Query()` が無く、名前付きクエリの件数はページングを持たないので、どちらにも関係しません。

**`ExecuteDeleteAsync` は、条件に合う行を消します。**
`cascadeDelete: true` では、カスケードに沿って子孫を先に消し、戻り値は消した行の数（条件に合う行と、その子孫を合わせた数）です。
循環するカスケードは文を 1 つも流す前に `NotSupportedException` で断ります。
カスケードで辿る表はどれも 1 列の主キーを持つ必要があります。
複合主キーの子の表や主キーの無い子の表があると、カスケードの削除はどの実装先でも `InvalidOperationException` で失敗します。
QuickER 版とインメモリは 1 列の主キーの行しか扱わないので、こうした子を書くか消すグラフ保存も同じく失敗します。
条件にナビゲーションを書ける EF Core では、条件に合う行のキーを先に読み、そのキーで消すので、`o => o.OrderLines.Any()` のような条件でも、条件に合う行が子孫と一緒に消えます（子孫が消えた後で条件を評価し直しません）。

### NULL の補償

等値比較と IN 検索の null は、全バックエンドが C# / EF Core と同じ結論になるよう補償されます。

| 書いた式 | 生成される SQL |
|---|---|
| `col == null`（変数・式の評価結果が null のときも） | `col IS NULL` |
| `col != null`（同上） | `col IS NOT NULL` |
| `col != 値`（非 null） | `(col <> @p OR col IS NULL)` |
| `a == b`（列どうし） | `(a = b OR (a IS NULL AND b IS NULL))` |
| `a != b`（列どうし） | `(a <> b OR (a IS NULL AND b IS NOT NULL) OR (a IS NOT NULL AND b IS NULL))` |
| `list.Contains(col)`（null 要素あり） | `(col IN (@p0) OR col IS NULL)` |
| `!list.Contains(col)`（null 要素あり） | `(col NOT IN (@p0) AND col IS NOT NULL)` |
| `!list.Contains(col)`（null 要素なし） | `(col NOT IN (@p0, @p1) OR col IS NULL)` |

補償する理由は素の比較（`col <> @p` や `a = b`）が NULL の行を UNKNOWN で落とすのに対し、C# も EF Core も「NULL は非 null 値と等しくない」「両側 NULL は等しい」と読むためです。
null をそのままパラメータとして束縛すると `col = @p` になり、SQL の 3 値論理では全行が偽になります。
列の NULL 許容性は式木から確実には判定できないため、列の側は無条件に補償します（非 NULL 列では、追加した選言が成立しないだけで意味は変わりません）。

**補償しない組み合わせもあります。**
列と値の `==` は、「NULL の列は非 null 値と一致しない」という判断が SQL と C# で一致するため、素のままです。
関係演算子（`<` `<=` `>` `>=`）は null 対応の SQL 対応物が無いため、null をパラメータとして束縛します。
QuickER 版では、値オブジェクトの順序の演算子だけは例外で、`null` を最小の値とみなす演算子の意味で翻訳します。
`col < null` はどの行にも、`col <= null` は列が `NULL` の行に、`col > null` はそれ以外の行に、`col >= null` は全行に一致します。
null でない値との `col < v`・`col <= v` は列が `NULL` の行にも一致し、値オブジェクトの列どうしも同じ順で比べます。
これは生成の値オブジェクトが宣言する演算子の話で、手書きの値オブジェクトや部分クラスが宣言した順序の演算子は、利用者の `operator !`（下）と同じく断ります。

IN 検索には、表に収まらない場合がいくつかあります。

- コレクションに混ざった null は要素としてパラメータ化せず、列への `IS NULL` テストへ畳みます。
  SQL の `IN` はどの値も `NULL` とは一致しないため、そのまま束縛しても列が `NULL` の行には決して当たらないのに対し、C# も EF Core も「リストに null が入っていれば列が null の行は一致」と読むためです。
- null 要素を含まないリストの `IN` は、素の `col IN (...)` のままです。
  その否定だけを補償するのは、`!=` の列側とまったく同じ理由によります。
  C# も EF Core も「null は非 null 値のリストに含まれない、したがって否定は真」と扱うのに対し、素の `NOT IN` はその行を UNKNOWN で落とします。
- 全要素が null のリストは、null を畳んだ結果として比較する値が残らないため、`IS NULL` / `IS NOT NULL` 単独になります。
- 空リストは、`IN` が全行不一致・`NOT IN` が全行一致です（`IN ()` は不正な SQL のため定数条件へ倒します）。
  いずれも C# の `Contains` と同じ結論です。

既定でない比較器で比べるコレクションの `Contains` は、比較器を名指しした `NotSupportedException` で断ります。
比較器を渡して作った `HashSet`・そうした辞書のキー・比較器を渡した `Contains` が当たります。
既定と同じ比べ方の比較器（`StringComparer.Ordinal`）も、既定のインスタンスでなければ断ります。
DB は照合順序で比べ、渡した比較器とそろう保証が無いためです。
C# では比較器がどの値を等しいとみなすかを決めますが、`IN` は DB の規則で値そのものを比べるためです。
`null` の比較器と `EqualityComparer<T>.Default` は素の `IN` になります。
`Comparer<T>.Default` が素の `IN` になるのは、値そのものの順で比べる型（数の型・`char`・`bool`・列挙・`DateTime`・`DateTimeOffset`・`TimeSpan`・`DateOnly`・`TimeOnly`・`Guid`）のときだけです。
それ以外の型の `Comparer<T>.Default` は、型自身の `CompareTo` を走らせるので、nullable の形も含めて断ります。
比較器を渡さずに作った `SortedSet<string>` の比較器 `Comparer<string>.Default`（今のカルチャで比べる）・要素ごとの `CompareTo` を走らせる `Comparer<object>.Default`・値オブジェクトや自分で定義した型の既定の比較器が当たります。
`Equals` を上書きした型の値オブジェクトの `Contains` も、既定の等値がその上書きを走らせるので、同じ理由で断ります。
キーで答えるのに、列挙してもそのキーが出ない受け手（`ILookup`・`KeyedCollection`・`Hashtable` などの非ジェネリックの辞書）の `Contains` は、値のリストとして読めないので断ります。

`Contains` を `IN` にするのは、コレクション自身の `Contains` が既定の等値か、読める比較器で比べると分かるときだけです。
配列・`List<T>`・`LinkedList<T>`・`Queue<T>`・`Stack<T>`・`ArraySegment<T>`・`ImmutableArray<T>`・`ImmutableList<T>`・辞書の値・`ArrayList` は既定の等値で比べます。
LINQ の演算子（`Select`・`Where`・`Distinct`・`Concat` など）の結果の `Contains` は、結果の型を名指しした `NotSupportedException` で断ります。
こうした `Contains` の比べ方は .NET が決め、元のコレクションの比較器へ渡すことも、既定の等値で列挙することもあり、.NET の版で答えが変わりうるためです。
集合と辞書のキー（`HashSet<T>`・`SortedSet<T>`・`FrozenSet<T>`・不変の集合・`Dictionary`・`SortedDictionary`・`SortedList` のキー）は、上のとおり比較器で判定します。
包み（`Collection<T>`・`ObservableCollection<T>`・`ReadOnlyCollection<T>`・`ReadOnlySet<T>`・`ReadOnlyDictionary` のキーと値）は、包んだコレクションで判定します。
それ以外の `Contains`（自分で定義したコレクション型のものなど）は何で比べるか分からないので、型を名指しした `NotSupportedException` で断ります。
型は実際に走る `Contains` で判定するので、上の型を継いで `Contains` を上書き・実装し直した型も断ります。
静的な `Contains` を `IN` にするのは、`Enumerable.Contains` か `MemoryExtensions.Contains` のときだけです。
自分で定義した `Contains` という名前の拡張メソッドと `Queryable.Contains` は、メソッドかそれを宣言した型を名指しした `NotSupportedException` で断ります。
値をリスト（`.ToList()` か `.ToArray()`）にして渡してください。

否定は `NOT (...)` で包まずに演算子を反転します。
`!(a == b)` / `!(a != b)` には、反対の演算子を直接書いたときとまったく同じ補償が掛かります。
リストの `Contains` の否定も同様に、IN 句の組み立て側へ畳み込んで上記の `NOT IN` 形を出します。
値オブジェクトの順序の否定は、その順での補数の演算子へ反転します（`!(col > v)` は `col <= v`）。
ほかの値の順序の否定は、どちらかの側が `NULL` の行を残します（C# はその行の比較を偽と読み、否定を真と読みます）。
`!(col > v)` は `(NOT (col > @p) OR col IS NULL)` になり、列どうしは両方の列にこの項を足し、`null` の値との否定は全行に一致します。
否定の否定は打ち消し合い、`!(!(a != b))` は補償を保ったまま `a != b` として翻訳されます（三重以上も同じように畳み込まれます）。
等値・順序・IN 以外の否定は `NOT (...)` になります。
利用者が手書きした `operator !`（値オブジェクトに自前で宣言したもの）は SQL で走らせられないので、型を名指しした `NotSupportedException` で断ります。
否定は値で書いてください（`!x.IsActive.Value`）。
利用者が手書きした `==`・`!=`・`Equals` の多重定義・上書き（手書きの値オブジェクトや生成の値オブジェクトの部分クラスが宣言したもの）も、同じ理由でメンバーを名指しした `NotSupportedException` で断ります。
値で比べてください（`x.Code.Value == code`）。
列どうしの部分一致の否定（`!x.Name.Contains(x.Other)`）もその 1 つで、`NOT (... LIKE ...)` になり、どちらかの列が `NULL` の行は一致にも否定にも当たりません（C# はその行で例外になるので、`!= null` で外します）。

`object` を受ける `col.Equals(value)` は、値の実行時の型が列の型と違うと C# では偽です（`int` の列の `x.Id.Equals(10L)`）。
そのため、どの行にも一致しない条件へ翻訳し、その否定は全行に一致する条件へ翻訳します。
列と同じ型の null でない値との `col.Equals(value)` は `col == value` として翻訳し、否定を含めて `==` と同じ補償が掛かります。
`null`（`null` の定数か `null` を持つ変数）との `col.Equals(value)` はパラメータとして束縛しません：受け手が NULL 許容の値型（`x.Amount.Equals(null)`）なら列が `NULL` の行に一致し、ほかの受け手（文字列・値オブジェクト・NULL にならない値型）ではどの行にも一致せず、否定は `StringComparison` の有無に依らず `col IS NOT NULL` になります。
QuickER 版 Repository は、列に対して呼んだ `Equals`（`x.Col.Equals(value)`）だけを翻訳します：静的な `string.Equals(x.Col, value)` と値に対して呼んだ `Equals`（`value.Equals(x.Col)`）は `NotSupportedException` で断ります。
`Equals` を上書きした型の値オブジェクト（生成の値オブジェクトの部分クラスが `Equals(object)` か型つきの `Equals` を上書きしたもの。基底を呼ぶだけの上書きも含む）では、比べるとその上書きが走るので、`==`・`!=`・`Equals`・`IN` を上書きを名指しした `NotSupportedException` で断ります。
日付の部分を受け手か引数にした形（`x.At.Value.Date.Equals(day)`・`x.Day.Equals(x.At.Value.Date)`）も翻訳します。
同じ型のほかの列や日付の部分との `col.Equals(other)` は `col == other` として翻訳するので、両方が `NULL` の行に一致し、否定には `!=` と同じ補償が掛かります。
`StringComparison.OrdinalIgnoreCase` の `Equals` の否定にも `!=` と同じ補償が掛かります：値との否定は列が `NULL` の行を残し、列どうしは片方だけが `NULL` の行を残します。
`object` のリストの `Contains` は、実行時の型が列の型と違う要素を飛ばします（.NET と生成コードの `Equals(object)` は、そうした要素をどの行の値とも等しくしません）。
利用者のコードで `Equals(object)` を上書きした型の要素は、C# がその上書きを呼んでリストが行の値を含むかを決めるので、上書きを名指しした `NotSupportedException` で断ります。
静的な型が `object` の辺を持つ `==`・`!=`（`(object)x.Id == (object)value`・`x.Name == (object)value`）は C# では参照の比較なので、相手が `null` の定数のときを除いて `NotSupportedException` で断ります（EF Core 版 Repository は値どうしを比べます）。

> **既知の割り切り**：反転が効くのは `!` が比較に直接乗っている場合だけです。
> `!(a == b && c)` は De Morgan 展開されず、個別に補償された各項を `NOT (...)` で包んだ形になります。
> `NOT (UNKNOWN)` は UNKNOWN のままなので、括弧の内側で `NULL` により UNKNOWN になった行は結果から落ち、C#（インメモリ）や EF Core とは割れます。
> `NULL` があり得る場合は否定を比較側へ書いてください（`a != b || !c`）。
> こちらは反転を通るため両者と一致します。

簡易 DSL の `NOT` はこの割り切りに当たりません。
コード生成が C# を書く前に、ド・モルガンの法則で `NOT` を個々の比較まで押し下げるためです。
`NOT (qty < 10 OR name = 'x')` は `!(e.Qty < 10) && e.Name != "x"` と生成され、`!(... || ...)` の形で翻訳器へ渡ることはありません。
規則は 1 文で言えます。
`NOT` と `<>` は C# の否定と同じで `NULL` の行も一致し、文字列一致だけは `NULL` の行がどちら向きでも一致しません。
NULL 許容列への順序比較（`<` `<=` `>` `>=`）の否定には「列が `NULL`」を OR し、`NOT qty < 10` は `(e.Qty == null || !(e.Qty < 10))` と生成されます。
SQL の `NOT (qty < @p)` だけでは、`NULL` の行が UNKNOWN で落ちるためです。

> **既知の割り切り**：値オブジェクトの列で型付けしたパラメータには `null` を渡せます。
> QuickER 版は値オブジェクトの順で比べます（上の「補償しない組み合わせ」の段落）が、EF Core 版は比較を EF Core に任せ、その `null` との順序比較の否定がその順と一致するかを確かめていません。

簡易 DSL の文字列一致（`LIKE` / `CONTAINS` / `STARTSWITH` / `ENDSWITH`）も、NULL 許容列に対しては「列が `NULL` でないこと」を AND した形へエミットされます。
`NOT LIKE` も同じ前提の内側に入るため、`NULL` の行はどちらの向きでも一致しません。
SQL の `LIKE` は `NULL` の行を UNKNOWN で落とすので SQL 側では意味が変わりませんが、インメモリ実装は式木をコンパイルして実際に評価するため、この前提が無いと `NULL` の行で `NullReferenceException` になります。

### 簡易 DSL と名前付きクエリの制約

名前付きクエリはテーブルの Repository のメソッドになるので、Repository を生成するテーブルにだけ出ます。
主キーが 1 列でないテーブル（複合主キー・主キーなし）には Repository が無く、そのテーブルのクエリは生成されません。
QuickER はクエリごとに警告を出し、クエリとテーブルを名指しします。
Repository をまったく生成しない構成（QuickER 版 Repository・EF Core・インメモリのどれも生成しない）では、名前付きクエリも出ません。
この構成ではテーブルもクエリも警告しません（Repository を作らないことを構成として選んでいるため）。

簡易 DSL の条件が正しくないクエリは、そのクエリを名指しする警告とともに飛ばし、ほかは生成します。
構文エラー・存在しない列やパラメータ（クエリを書いた後に削除した列など）・NULL を許容しない列への `IS NULL` が当たります。
クエリ定義ダイアログと `set_query` は保存の前に条件を検証するので、これが起きるのは後から図が変わったときか、ファイルを手で書き換えたときです。

簡易 DSL の条件は SQL と同じく、`NOT` が `AND` より、`AND` が `OR` より強く結び付きます。
`a = 1 OR b = 2 AND NOT c = 3` は `a = 1 OR (b = 2 AND (NOT c = 3))` と読みます。
別のまとまりにしたいときは括弧で囲んでください。
キーワード（`AND`・`OR`・`NOT`・`IS`・`NULL`・`LIKE`・`IN`・`CONTAINS`・`STARTSWITH`・`ENDSWITH`）は大文字小文字を区別せず、`!=` は `<>` と同じ意味です。
文字列リテラルの中の `'` は `''` と 2 つ重ねて書きます（`name = 'O''Brien'` は `O'Brien` と比べます）。

簡易 DSL の `LIKE` リテラルでパターンとして解釈されるのは、先頭・末尾の `%` だけです（途中の `%` と `_` は検証エラー）。
SQL Server などの文字クラス `[...]` は特別扱いせず、角括弧そのものを含む文字列として一致します。
パターン記法が必要な検索は生 SQL で書いてください。

1 行を返す名前付きクエリ（`single`）を生 SQL で実装すると、SQL が返す行をすべて読み、先頭の 1 行を採ります。
多くの行を返し得る SQL では、SQL の側で絞ってください（SQL Server は `TOP 1`、SQLite は `LIMIT 1`。どの行が先頭に来るかが大事なら `ORDER BY` も書く）。

簡易 DSL の条件に書く整数リテラルは、比べる列の型（値オブジェクトの列なら包んでいる型）に収まる値でなければなりません。
`tinyint` の列に `= 256`、`smallint` の列に `= 32768`、符号なしの列に `= -1`、`ulong` を超える整数は受け付けません。
QuickER は警告して、そのクエリを生成せずに飛ばします。
そのまま生成すると、比較は常に偽（または常に真）で C# コンパイラが CS0652 を報告します。

整数の列と比べる小数点つきのリテラルは、C# が整数と `double` を比べるときと同じく、数として比べます。
`qty < 1.5` は 1 以下の行に一致し、`qty = 1.5` はどの行にも一致しません。
整数を包む値オブジェクトの列は、値オブジェクトの `Create` が整数しか受け取らないため、このリテラルを受け付けません（QuickER は警告して、そのクエリを飛ばします）。

> **既知の割り切り**：手書きの LINQ は検査しません。
> `Query().Where(x => x.Tiny == 256)` は CS0652 の警告つきでコンパイルでき、C# と同じくどの行にも一致しません。

> **既知の割り切り**：値オブジェクトの列と比べるリテラルは、その値オブジェクトの `Create` に渡され、値オブジェクト自身の規則（最大長・桁数とスケール）が掛かります。
> 生成時に調べるのは整数リテラルの範囲だけで、これらの規則は調べないため、規則に反するリテラルは、生成されたメソッドを呼ぶたびに `ValueObjectValidationException` になります。
> リテラルは列の定義に収めてください。

簡易 DSL の文字列一致は GuidKey の列には使えません。
対象は `CONTAINS`・`STARTSWITH`・`ENDSWITH` と、先頭か末尾に `%` を持つ `LIKE` です。
GUID の形に限った値オブジェクトは部分一致のメソッドを持たず、部分一致の意味も薄いためです。
QuickER は警告して、そのクエリを飛ばします。
完全一致の `LIKE`（`%` なし）と `=` は使えます。

`bool` とバイナリ（`byte[]`）の列の簡易 DSL の条件は、パラメータとの `=`・`<>`・`IN`・`IS [NOT] NULL` だけを書けます。
これらの型のリテラルは簡易 DSL に無く、順序比較（`<` など）を書いたクエリは、QuickER が警告して飛ばします。
`TimeSpan` の列の簡易 DSL の条件は、パラメータとの比較（順序比較を含む）・`IN`・`IS [NOT] NULL` を書けます。
`TimeSpan` のリテラルも簡易 DSL にありません。
`DateTimeOffset` の列の簡易 DSL の条件も同じ形を書け、`DateTimeOffset` のリテラルは簡易 DSL にありません。
浮動小数点（`float`・`double`）の列の簡易 DSL の条件は、数値リテラル・パラメータとの比較（順序比較を含む）・`IN`・`IS [NOT] NULL` を書けます。
`float` の列と比べるリテラルは、C# の `float` のリテラルとして読みます（`f = 0.1` は `0.1f` と比べます）。
指数表記（`1e10`）は簡易 DSL にありません。

`DateTimeOffset` の列を `DateTime` のパラメータ・リストと比べるクエリと、`DateTime` の列を `DateTimeOffset` のパラメータ・リストと比べるクエリは、QuickER が警告して飛ばします。
C# は `DateTime` を、実行する機械の時間帯で `DateTimeOffset` に変換するので、答えが機械で変わるためです。
パラメータは列の型（`datetimeoffset` の型トークン、`DateTime` の列なら `datetime` の型トークン）で宣言するか、列で型付けしてください。

列で型付けしたパラメータは、その列の生成型になります（値オブジェクトが有効なら値オブジェクト、無効なら C# の型）。
型を借りる列はクエリの表に限らず、図のどの表の列でも構いません（`orders` のクエリの `customerId` を `customers.customer_id` で型付けできます）。
クエリ定義ダイアログのパラメータの列の一覧は、クエリの表の列を先に、ほかの表の列を「表.列」で表の名前の順に後ろに並べ、クエリの表を変えてもパラメータが型を借りる列は残します。
射影のフィールドと並び順は、クエリの表の列だけを指します。
列と、値オブジェクトの違うパラメータを比べる条件（`regions.region_code` で型付けした `regionCode` を使う `memo = @regionCode`）は型の食い違いなので、QuickER が警告してそのクエリを飛ばします。
型を借りた列が図から無くなったパラメータは、クエリとパラメータを名指しした警告でそのクエリを飛ばします。
その列やその表を削除してもクエリは書き換えず、GUI のステータスバーと `remove_column`・`remove_entity` のツールが、その列からパラメータの型を借りるクエリを「テーブル.クエリ」で名指しします。

射影の結果型名は生成 namespace のクラスになるため、そこにある別の型と衝突してはいけません。
QuickER は、生成されるクラス・インターフェイス（`OrderEntity`、`IOrderRepository`、`AmountValue` のような値オブジェクト）、ランタイムの型、生成コードが単純名で使うライブラリの型（`Task`・`Expression` など）と同じ名前を断ります。
エラーはクエリと型の名前を示します。
GUI のクエリ定義ダイアログと `set_query` も保存前に同じ検査をします。

> **既知の割り切り**：値オブジェクトのクラス名（`CustomerIdValue` など）と同じ名前のパラメータは、生成される条件式の中でそのクラスを隠し、生成コードがコンパイルできなくなります。
> クラス名は図と生成オプションから決まるため、パラメータ名の検査は対象にしていません。
> パラメータ名は camelCase にしてください。

### 省略できるパラメータ

簡易 DSL の名前付きクエリのパラメータは、引数が無いときに、そのパラメータを使う条件の項を外せます。
検索の画面のように、入力された欄だけで絞り込むクエリを 1 本で書くためのものです。
パラメータごとに次のどれかを選びます（クエリ定義ダイアログのパラメータの行の選択肢、MCP の `set_query` の `parameters` の `omit_when`）。

| 選択肢 | `omit_when` | 項を外すとき |
| --- | --- | --- |
| 常に使う（既定） | 書かない | 外さない |
| null なら外す | `null` | 引数が `null` |
| null・空なら外す | `null_or_empty` | 引数が `null` か空文字列 |

外すのは、最も外側の `AND` でつないだ項のうち、そのパラメータを使う項すべてです。
括弧で囲んだ `AND` の中の項も、最も外側の `AND` の項として数えます。
項が `OR` でつないだ群なら、外れたパラメータを使う選択肢だけを外し、すべての選択肢が外れると群ごと外します。
`order_id >= @minId AND (customer_id IN @customerIds OR memo = @memo)` で `memo` に `null` を渡すと `order_id >= @minId AND customer_id IN @customerIds` が残り、両方に `null` を渡すと `order_id >= @minId` だけが残ります。
すべての項が外れると、クエリはすべての行に当たり、並び順とページングだけが掛かります。

条件 `order_id >= @minId AND customer_id IN @customerIds AND memo = @memo` で、`customerIds` を「null なら外す」、`memo` を「null・空なら外す」にすると、次のメソッドが生成されます。

```csharp
Task<IReadOnlyList<OrderEntity>> SearchAsync(int minId, IReadOnlyList<int>? customerIds, string? memo, int take, int skip = 0, CancellationToken cancellationToken = default);

// order_id >= minId だけで絞る
var orders = await repository.SearchAsync(1, null, "", 20);
```

印を付けたパラメータは、生成するメソッドで `null` を受ける型になります（値型は `int?`、リストは `IReadOnlyList<int>?`）。
生成するメソッドは、印の無い項を `Where` で絞り、印を付けたパラメータの項を、引数があるときだけ `Where` で足します。
選択肢ごとに違うパラメータを使う `OR` の群は、引数のある選択肢から組んだ 1 つの `Where` で足します。
どの実装先でも、手で `if` を書いて `Where` を足したのと同じ行を返します。

印には次の規則があります。

- 印を付けたパラメータは、最も外側の `AND` の項と、その項になっている `OR` の群の選択肢でだけ使えます。
  その群は、どの選択肢もちょうど 1 つのパラメータを使い、それが印を付けたパラメータでなければなりません。
  選択肢を外して意味が保てるのは、外せる選択肢どうしの `OR` だけです（外せない `a` と並べた `a OR b` から `b` を外すと `a` だけになり、`NOT` の下の項を外すと向きが変わります）。
- 印は簡易 DSL のクエリでだけ使えます。
  生 SQL と手動実装のクエリは、条件を項に分けられません。
- 「null・空なら外す」は、リストでない文字列のパラメータでだけ選べます。
  空の値を持つのは文字列だけです。
  空白だけの文字列は空でないので、項を外しません。
- 空のリストは項を外しません。
  `IN` に空のリストを渡すと、どの行にも当たりません。
  リストの条件を外したいときは `null` を渡してください。

クエリ定義ダイアログと `set_query` は、`NOT` の下や上の規則に合わない `OR` の群で使った印のあるパラメータ・リストの「null・空なら外す」を保存の前に断ります。
生 SQL と手動実装のクエリの印は、`set_query` が保存の前に断ります。
クエリ定義ダイアログは、生 SQL と手動実装のクエリでは印の欄を表示せず、保存もしません。
文字列でないパラメータの「null・空なら外す」は保存できます。
パラメータの C# の型は生成の方言の型の対応で決まり、保存の時点では分からないためです。
生成は、そのクエリを名指しする警告とともにそのクエリだけを飛ばします。
後から図が変わったときと、ファイルを手で書き換えたときは、生 SQL・手動実装のクエリの印とリストの「null・空なら外す」は生成時エラーになり、`NOT` の下やそうした `OR` の群で使った印のあるパラメータは警告とともにそのクエリだけを飛ばします。

リモートサービスでは、印を付けたパラメータのプロパティを本文から省けます。
サーバーは省いたプロパティを `null` として読み、説明書（[OpenAPI の説明書](#openapi-の説明書--generate-openapi)）もそのプロパティを必須にしません。

### null を受けるパラメータ（生 SQL・手動実装）

生 SQL と手動実装のクエリのパラメータには、項を外す印の代わりに「null を許す」を付けられます（クエリ定義ダイアログのパラメータの行のチェック、MCP の `set_query` の `parameters` の `allow_null`）。
生成するメソッドの引数は `null` を受ける型になります（値型は `int?`、参照型は `string?`）。
`null` のときの扱いは、生 SQL か手動実装のコードが決めます。
QuickER は生 SQL を項に分けないので、引数が `null` でも SQL をそのまま流し、パラメータに `NULL` を束縛します。

```sql
SELECT * FROM orders WHERE (@memo IS NULL OR memo = @memo)
```

この SQL のクエリで `memo` に「null を許す」を付けると、`SearchAsync(string? memo, ...)` が生成され、`null` を渡すとすべての行を返します。

「null を許す」には次の規則があります。

- 生 SQL と手動実装のクエリでだけ使えます。
  簡易 DSL のクエリは、[省略できるパラメータ](#省略できるパラメータ)の印で項を外します。
- リストのパラメータには使えません。
  `null` のリストは `IN` の展開ができず、`(@p IS NULL OR ...)` の形を書けないためです。

`set_query` は、簡易 DSL のクエリとリストのパラメータの「null を許す」を保存の前に断ります。
クエリ定義ダイアログは、簡易 DSL のクエリでは「null を許す」の欄を表示せず、保存もしません。
リストのパラメータの「null を許す」は、ダイアログでも確定の前に断ります。
後から図が変わったときと、ファイルを手で書き換えたときは、生成時エラーになります。

リモートサービスでは、「null を許す」のパラメータのプロパティも本文から省けます。
サーバーは省いたプロパティを `null` として読み、説明書もそのプロパティを必須にしません。

### クエリ定義ダイアログのクエリの一覧

クエリ定義ダイアログは、クエリを表ごとにまとめ、表の名前の順に並べます。
表の名前は大文字小文字を区別せずに比べ、それで同じなら区別して比べます。
表の選択肢とパラメータの列の一覧のほかの表も、同じ順に並べます。
図に無い表を指すクエリ（手で書き換えた図）は先頭にまとめます。

同じ表の中は図のクエリの順で、生成するメソッドもこの順に並びます。
一覧の下の「↑」「↓」は、選んだクエリを同じ表の 1 つ前・1 つ後のクエリと入れ替えます。
表の端のクエリはその向きへ動かせません。
OK を押すと、入れ替えた順が図に保存されます。
ほかの表のクエリの順は変わりません。

「追加」は、表を選んでいない新しいクエリを右に開きます。
表を選ぶまで、そのクエリは一覧に出ず、表のほかの欄は使えません。
表を選ぶと、その表のクエリの最後に入ります。
表を選ぶ前に一覧のほかのクエリを選ぶか、もう一度「追加」・「削除」・OK を押すと、そのクエリは保存せずに捨てます。
図に表が無いときは「追加」を押せません。
図に無い表を指すクエリも、表を選び直すまで表のほかの欄は使えません。

### クエリ定義ダイアログに出る欄

クエリ定義ダイアログは、実装方式と戻り値の型で使える欄だけを表示します。

| 欄 | 表示するとき |
| --- | --- |
| 条件 | 簡易 DSL |
| 生 SQL | 生 SQL |
| パラメータの項を外す印 | 簡易 DSL |
| パラメータの「null を許す」 | 生 SQL・手動実装 |
| 並び順 | 簡易 DSL で、戻り値が一覧・単一・射影 |
| Include（一緒に取得）と「集約をまとめて読む（IncludeGraph）」 | 簡易 DSL で、戻り値が一覧・単一 |
| ページング | 戻り値が一覧・射影 |
| 射影のフィールドと結果型名 | 戻り値が射影 |
| スカラーの型 | 戻り値がスカラー |

表示していない欄の値は図に保存しません。
入力した値は画面に残るので、実装方式や戻り値の型を戻すと元の値が見えます。
たとえば、並び順を付けた簡易 DSL の一覧を手動実装の件数へ切り替えても、並び順は保存されず、確定できます。

### 名前付きクエリで一緒に読むナビゲーション

名前付きクエリには、結果の行と一緒に読むナビゲーションを指定できます（クエリ定義ダイアログの「Include（一緒に取得）」、MCP の `set_query` の `includes`）。
1 つの指定は、クエリの表のリレーション 1 本と、その端のどちらか 1 つです。
親の端は各行の親参照（`order.Customer`）を読みます。
子の端は子の一覧（`order.OrderLines`）か、1 対 1 のリレーションの 1 つの子を読みます。
自己参照のリレーションは子の端だけを持ちます。
深さは 1 で、読んだ行のナビゲーションはその先へ辿りません。
もっと深く読むときは `Query()` に自分で書いてください（`Include(...).ThenInclude(...)`）。

名前付きクエリは、グラフ保存が書く集約もまとめて読めます（クエリ定義ダイアログの「集約をまとめて読む（IncludeGraph）」、MCP の `set_query` の `include_graph`）。
生成するメソッドは `Query()` の直後に `.IncludeGraph()` を呼び、その後ろにナビゲーションを並べます。
そのため、グラフ保存が書く子の一覧を孫まで読み、指定したナビゲーションはそれに足されます（[グラフ取得](#グラフ取得includegraph)）。
集約がすでに読むナビゲーションを指定すると、集約の側へまとまります。
親参照や、グラフ保存が書かない子も読みたいときは、ナビゲーションとして指定してください。
この印もナビゲーションと同じ規則に従い、ほかの形のクエリは警告が 1 件出て、印なしで生成します。

ナビゲーションを読めるのは、エンティティの行を返し（`list` か `single`）、簡易 DSL で実装したクエリだけです。
生 SQL で読めないのは、SQL Server の Repository が `Include` を QuickER の組み立てる 1 本の SQL で読むためです。
生成するメソッドは `Query()` の直後に `.Include(x => x.Navigation)` を呼ぶので、どの実装先でも手で書いた鎖と同じ行を返します。
SQL Server の Repository は、この場合も 1 本の文で読みます。

生成器が使えないナビゲーションは、クエリとリレーションを名指しする警告で外し、クエリのほかの部分は生成します。
対象は、図から消えたリレーション・ナビゲーションの無い端（多対多・複合キー・列を解決できない・自己参照の親の端）・クエリの表が相手の端にいないので辿れない端・同じナビゲーションの 2 回目の指定です。
その端の表（子の端なら子の表、親の端なら親の表）の主キーが 1 列でないものも対象です。生成 Repository とインメモリは、ナビゲーションが辿った先の行を 1 列のキーで読むためです。
ほかの形のクエリ（件数・射影・生 SQL など）は警告が 1 件出て、ナビゲーションをどれも読みません。
ダイアログと `set_query` は保存の前にこれらを断るので、警告が出るのは後から図が変わったときか、ファイルを手で書き換えたときです。
マージ取込（DB・C# コード・Excel 定義書）は、同じリレーション（親と子の表が同じで列ペアも同じ）を見つけたとき、その Id を保ちます。
そのため、クエリに選んだナビゲーションは取り込み直しても残ります。

読んだナビゲーションの向こう側は、どの実装先でも埋めません。
読んだ親の子の一覧は空のまま、読んだ子の親参照は null のままです。
EF Core 版 Repository は、EF Core が `Include` の木の外で自分でつないだものを元に戻すので、ほかの Repository と同じグラフを返します。
親を共有する 2 つの行が 1 つの親のインスタンスを持つか、それぞれに持つかは実装先で違うので、頼らないでください。

Mapper は読んだ親を親の EditModel へ読み込みます（`orderEditModel.Customer`）。
親参照のプロパティは違う親の EditModel が入ると変更を通知するので、同じ EditModel へ読み直すと、結んだ表示も新しい親に変わります。
1 回の読み込み（`CreateEditModels`・`CreateEditModel`・`ApplyToEditModel` の 1 回の呼び出し）の中では、親が同じ行どうしが 1 つの親の EditModel を共有します。
主キーが 1 列の親の表は、関係がどの列を参照していてもその主キーで引くので、同じ親の行を指す 2 本の関係は 1 つの親の EditModel になります。
主キーが 1 列でない親の表は、関係が参照する列で引くので、同じ行を指す 2 本の関係でも親の EditModel は 1 つずつになります。
複数の呼び出しで親を共有するときは、同じ `EditModelLoadContext` を渡してください。
親の EditModel は、行と並べて表示するためのものです。
行の保存はそれを書きません。
`ApplyToEntity` は実体の親参照に触らず、親の編集は親の Repository でだけ保存されます。

Entity を読むコード（帳票や、Entity の型に結んだ一覧）で EditModel を表示するときは、Mapper の `CreateDisplayEntity` か `CreateDisplayEntities` で変換してください。
呼び出しのたびに、確定値から新しい Entity を組みます。
親参照は、EditModel が親の EditModel を持ち、行の外部キーが親のキーと合うときだけ書き、それ以外は null です。
親の親も同じく変換します（注文明細の注文と、その注文の顧客）。
グラフ保存が辿る子はそれぞれの行として変換しますが、親の子は変換しません。
自己参照のリレーションは親参照を生成しないので、木は子の方向にだけ組まれます。
1 回の変換の中では、同じ親の行は 1 つの Entity になります。同じ行とは、同じインスタンスか、新しい行でなければ同じ 1 列の主キーです。
複数の呼び出しで親を共有するときは、同じ `DisplayEntityContext` を渡してください。
一覧の変換は、削除の印の行と `Remove` で外した行を外します。単独で渡した削除の印の行は変換します。
Mapper のフック `OnDisplayEntityApplied` は変換が組んだ Entity ごとに 1 回呼ばれ、`OnEntityApplied` は呼ばれません。
先に親として組んだ Entity は、フックが呼ばれた後に、同じ変換の中で子が付くことがあります。
表示用の Entity は表示のためだけのものです。
Repository にも `AcceptSaved` にも渡さず、保存は親参照を書かない `ApplyToEntity` か `CreateEntity` で行ってください。

リモートサービスでは、ナビゲーションを読むクエリの応答だけが親参照を運びます。
応答は `RemoteJson.WithParentReferences` で書かれ、生成クライアントは同じ設定で読みます。
運ぶのはクエリが読んだ親だけで、null の親参照は書かず、受け手では null として読まれます。
汎用のエンドポイント（`GetAll`・`GetById` など）と保存の要求は、親参照を運びません。
手書きのエンドポイントで親を返すときも同じ形にします。
サーバーでは `RemoteServerEngine.ExecuteAsync(context, handler, resultOptions)`、手書きのクライアントでは `InvokeAsync` / `InvokeNullableAsync`（`responseOptions`）に `RemoteJson.WithParentReferences` を渡してください。

図に無いナビゲーションは、エンティティの partial クラスに `[NavigationReference]` 属性つきで手で書けます。
ランタイムが読むのは `PrincipalColumn`・`DependentColumn`・`IsCollection`・`Cascade`・`IsParentReference` です。
表の名前・`ConstraintName`・`OnDelete`・`OnUpdate` は読みません。
親参照は、生成されるものと同じく `IsParentReference` と `[JsonIgnore]` を付け、グラフ保存がそのナビゲーションを辿るべきでない限り `Cascade` は付けないでください。
EF Core 版 Repository では、モデルにもリレーションを構成する必要があります（`OnModelCreatingPartial`）。
このナビゲーションは図に無いので、名前付きクエリでは読めません。
`Query().Include(...)` で読み、手書きのエンドポイントから上の設定で返してください。
後から図にそのリレーションを足すと、生成し直したエンティティが同じナビゲーションを宣言し、メンバーの重複でビルドが失敗します。
そのときは手書きのほうを消してください。

### 大文字小文字・空白・日付部品

文字列一致で大文字小文字をどう扱うかは、格納先に委ねられています。
`LIKE` は修飾なし（`LOWER` も `COLLATE` も付けない）で出力されるためです。
そして格納先どうしで食い違います。

| バックエンド | `Contains` / `StartsWith` / `EndsWith` の判定 |
|---|---|
| SQL Server | 列の照合順序に従う（既定の `..._CI_AS` なら大文字小文字と、全角と半角を区別せず、全角の空白も半角の空白と同じに扱う）。Unicode でない列（`char`・`varchar`）では列の値の末尾の空白を数えず、パターンの空白は数える |
| SQLite | 組み込みの `LIKE` が ASCII の英字だけを畳む（`A` は `a` に一致し、`Á` は `á` に一致しない） |
| EF Core | プロバイダ任せで、やはり格納先次第 |
| EF Core（PostgreSQL） | データベースの既定の照合順序（`en_US.utf8` などの決定的な照合順序）で、大文字小文字を区別する |
| EF Core（MySQL） | 既定の照合順序 `utf8mb4_0900_ai_ci` は、大文字小文字とアクセントと、全角と半角を区別せず（全角の空白も半角の空白と同じに扱う）、合成済みの文字と分解形を同じとみなし、`ß` と `ss` も同じとみなす。値オブジェクトの列では 3 つの呼び出しともこれに従う。素の string の列の `StartsWith` と `EndsWith` だけは例外で、大文字小文字を区別し、パターンの末尾の空白を数えない |
| EF Core（Oracle） | 既定のバイナリ比較（`NLS_COMP=BINARY`）で、大文字小文字を区別する |
| インメモリ | 式木を C# として評価するため序数比較になり、素の string 列でも値オブジェクトでも区別する |

QuickER 版では、`Equals(..., StringComparison.OrdinalIgnoreCase)` は `LOWER(col) = LOWER(@p)` へ変換されますが、畳み方はやはりエンジン任せです（SQLite では ASCII のみ）。
`Equals(..., StringComparison.Ordinal)` は `==` と同じに変換するので、列の照合順序で比べます。
カルチャの値（`CurrentCulture`・`CurrentCultureIgnoreCase`・`InvariantCulture`・`InvariantCultureIgnoreCase`）は、値を名指しした `NotSupportedException` で断ります。
どの文字列を等しいとみなすかをカルチャの規則（ソフトハイフンのような無視する文字・合成済みの文字と分解形）が決め、DB の照合順序はその規則に従わないためです。
EF Core 版も、`Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）で同じ値を、どのプロバイダでも値を名指しした `InvalidOperationException` で断ります。
対象は `Equals`・`string.Equals`・`Contains`・`StartsWith`・`EndsWith`・`IndexOf`・`string.Compare` です。
`QuickErDbContext` へ直接書いたクエリ・`ExecuteUpdate` の `WHERE`・並び替えのキーは確かめず、プロバイダ任せです。
MySQL はエラーなしに自分の規則で比べ、ほかのプロバイダは断ります。

影響が出るのはハイブリッド構成です。
マルチターゲットや「サーバーへリモート・ローカルコピーへ直結」の構成は同じ述語を 2 つのエンジンで走らせるため、サーバー側では大文字小文字を区別しない検索が、ローカル側では区別する検索になり得ます。

MySQL では、等値の比較も照合順序が決めます。
`x.Name == "a"`・`x.Name != "a"`・`IN` のリストは、文字列一致と同じく `a`・`A`・`á`・`ａ`（全角）を同じ値とみなし、C# とインメモリ実装は序数で比べます。
MySQL の既定の照合順序は末尾の空白も比べるので、`a` と `a ` は別の値で、`a ` と末尾が全角の空白の `a　` は同じ値です。
SQL Server も等値を列の照合順序で比べ、既定の照合順序では大文字小文字と、全角と半角を区別せず、末尾の空白を無視します。
全角の空白は半角の空白と同じに扱われるので、末尾の全角の空白も無視され、`a`・`a `・`a　` は同じ値です。
PostgreSQL と Oracle は既定では等値を序数で比べます。

`Query()` の述語の `string.IsNullOrEmpty` と `string.IsNullOrWhiteSpace` は `NULL` でも真になり、両 SQL エンジンで C# と同じ結果を返します。
SQL Server の空の判定は `DATALENGTH` で行います（`= ''` は末尾の空白を無視するため、空白だけの値も空とみなしてしまいます）。
`IsNullOrWhiteSpace` は `char.IsWhiteSpace` が空白とする文字（タブ・改行・ノーブレークスペース・全角空白など）をすべて数えます。
SQL Server の判定はバイナリの照合順序で比べるので、列の照合順序に依りません。
照合順序が重みを持たない文字（絵文字など）だけの値は、C# と同じく空白とみなしません。

SQL Server の固定長の列（`nchar(n)`・`char(n)`）は値を空白で詰めて格納し、詰めたまま返します。
そのため `nchar(n)` の列の `EndsWith` は詰めた値に対して比べ、これはリポジトリが読み戻した値へ C# で当てた結果と同じです。
Unicode でない列（`char(n)`・`varchar(n)`）の文字列一致は、列の値の末尾の空白を数えません。
`char(4)` の列の `a   ` も `varchar` の列の `a ` も `EndsWith("a")` に一致し、読み戻した値へ C# で当てた結果（一致しない）と食い違います。
インメモリ実装は値を詰めずに持ち、そのまま比べるため、結果が食い違うことがあります。

PostgreSQL の `char(n)` の列も値を詰めて返し、`=`・`IN`・ワイルドカードの無い `LIKE` は末尾の空白を無視します。
そのため `x.Code == "a"` は C# で読み戻すと `a` の後ろに空白が続く行に一致します。
MySQL の `char(n)` の列は末尾の空白を落として返すので、`a ` と書いた値は `a` で戻ります。

Oracle は空文字列を `NULL` として持ちます。
列に書いた空文字列は `null` で戻り、`NOT NULL` の列は空文字列を断ります。
変数に入れた空文字列（`var empty = "";`）との比較は `NULL` との比較になります：`x.Name != empty` はどの行にも一致せず、`""` を含む `IN`・`NOT IN` のリストは `NULL` を含むリストと同じに振る舞います。
手書きの LINQ にリテラルで書いた同じ比較は、別の形に変換されます：`x.Name == ""` は `IS NULL` になって `NULL` の行に一致し、変数の `x.Name == empty` はどの行にも一致しません。
`string.IsNullOrEmpty` は、読み戻した値へ C# で当てた答えと同じです。
簡易 DSL の条件の文字列のリテラルは変数として生成するので、名前付きクエリは変数と同じに比べます。

バイナリ（`byte[]`）の列の等値と `IN` はバイトの列で比べます。
インメモリ実装も同じで、配列の参照ではなく中身で比べます。
配列を受け手にした `Contains`・`Equals`・比較器に `null` か既定の比較器を渡した `Contains` も同じです。
ほかの比較器を渡した `Contains` は、その比較器で比べます。
SQL Server は末尾の `0x00` だけが違う値を等しいとみなします（短い側を `0x00` で詰めてから比べるため）。
固定長の列（`binary(n)`）は値を `0x00` で `n` バイトに詰めて保存し、詰めたまま返します。
SQL Server の QuickER 版 Repository は長さも比べるので、可変長の列では `0x01` と `0x0100` は別の値になり、読み戻した値へ C# で当てた答えと同じです。
固定長の列とは、比べる値をその列へ保存したときの値に直してから、長さまで比べます。
短い値は `0x00` で `n` バイトに詰め、超えた分が `0x00` だけの長い値は `n` バイトに切ります（`binary(4)` の列と比べる `0x01` と `0x0100000000` は、どちらも `0x01000000` を持つ行に一致します）。
超えた分に `0x00` でないバイトを含む値はその列に保存できないので、どの行とも等しくありません。
長さを宣言した可変長の列（`varbinary(n)`）も、超えた分が `0x00` だけの長い値は `n` バイトに切って保存するので、比べる値も同じく切ります（`varbinary(4)` の列と比べる `0x0100000000` は `0x01000000` を持つ行に一致します）。
短い値はそのまま比べます。

> **既知の割り切り**：SQL Server の EF Core 版 Repository は SQL Server の比べ方のままで、可変長の列では末尾の `0x00` だけが違う値を等しいとみなします（`value` が `0x01` のとき、`x.Data == value` は `0x0100` を持つ行にも一致します）。
> 比較の SQL は EF Core が書き、QuickER はその形を変えられないためです。
> 固定長の列との比較は、QuickER 版 Repository と同じ答えになります。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、`binary(n)` の列の値を `0x00` で詰めて保存しますが、比べる値は詰めずにバイトの列のまま比べます。
> そのため、`binary(n)` の列へ書いた短い値は、書いた値では見つからず、詰めた値で見つかります（`binary(4)` の列へ書いた `0x01` は、`0x01000000` との比較でだけ一致します）。

Oracle は空文字列と同じく空のバイナリを `NULL` として持ちます。
空の `byte[]` との比較は `NULL` との比較になります：`x.Data != empty` はどの行にも一致せず、空の配列を含む `IN`・`NOT IN` のリストは `NULL` を含むリストと同じに振る舞います。

`TimeSpan` の列の比較は C# と同じく値の長さで比べます。
列の型が持てる値には範囲があります：SQL Server の `time` は 0〜24 時間未満、PostgreSQL の `time` は 0〜24 時間、MySQL の `time` は ±838:59:59 です（PostgreSQL の `interval` は負の値も 1 日以上の値も持ちます）。
SQL Server の QuickER 版 Repository は、`time` の列と範囲の外の値（負の値と 1 日以上の値）の比較を、C# と同じ答えの条件に置き換えます。
等値はどの行にも一致せず、`<>` は `NULL` の行を含む全行に一致し、`x.Clock < oneDay` は `NULL` でない全行に一致します。
`IN` のリストの範囲の外の要素はどの行にも一致しません。
PostgreSQL の EF Core 版 Repository は、クエリ（名前付きクエリ・`Query()` に書いた手書きの LINQ・`IN` のリストの要素）では、`time` の列を範囲の外の値とも C# と同じ答えで比べます。
範囲の外の値は書き込みません：`InsertAsync`・`UpdateAsync`・`BulkInsertAsync`・グラフ保存は、日の部分を落として保存せずに、PostgreSQL の `22008: time out of range` で失敗します。

> **既知の割り切り**：PostgreSQL の EF Core 版 Repository は、`cascadeDelete` なしの `ExecuteDeleteAsync` の条件と、`QuickErDbContext` へ書いた `ExecuteUpdate` の条件では、`time` の列の範囲の外の値を断ります（`22008: time out of range`）。
> EF Core が 2 つのコマンドを同じに報告するので、そこでは値が列の型のまま送られるためです。
> `cascadeDelete: true` の `ExecuteDeleteAsync` は、一致する行のキーを先にクエリで読むので、C# と同じ答えになります。

> **既知の割り切り**：SQL Server の EF Core 版 Repository は、`time` の列と比べる範囲の外の `TimeSpan` を送れず、SqlClient が `OverflowException` で断ります。
> EF Core は値を列の型（`time`）で送り、SQL Server には `time` の列とそのまま比べられるほかの型が無いためです。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、`time` の列と比べる ±838:59:59 の外の値を、端の値（838:59:59）に丸めて比べます。
> 例外にならずに C# と違う答えになるので、比べる値はその範囲に収めてください。

> **既知の割り切り**：SQLite は `TimeSpan` を文字列（`hh:mm:ss.fffffff`、1 日以上は `d.hh:mm:ss`）で持ちます。
> 等値と `IN` はどの値でも C# と同じ答えですが、順序比較（`<` など）と並び替えは文字列の順になり、0〜24 時間未満の値どうしでだけ C# と同じ答えになります。
> EF Core 版 Repository は、`TimeSpan` の列の順序比較と並び替えを断ります（EF Core の SQLite プロバイダの制限）。

`DateTimeOffset` の列の比較は C# と同じく瞬間で比べます。
時差が違っても同じ瞬間を表す 2 つの値は等しく（`2024-01-01 12:00 +09:00` と `2024-01-01 03:00 +00:00` は等しい）、`<` は局所の時刻でなく瞬間の順で比べます。

> **既知の割り切り**：SQLite は `DateTimeOffset` を文字列（`yyyy-MM-dd HH:mm:ss.FFFFFFF+hh:mm`）で持ち、文字列として比べます。
> 等値・`IN`・順序比較・並び替えは、時差の同じ値どうしでだけ C# と同じ答えになります。
> 時差の違う値は文字列で比べるので、時差の違う同じ瞬間は等しくなりません。
> EF Core 版 Repository は、`DateTimeOffset` の列の順序比較と並び替えを断ります（EF Core の SQLite プロバイダの制限）。

> **既知の割り切り**：EF Core 版 Repository では、PostgreSQL の `timestamp with time zone`（`timestamptz`）の列は UTC（時差 0）の値だけを扱えます。
> Npgsql は時差 0 でない `DateTimeOffset` の書き込みと、比べる値としての送信を `ArgumentException` で断るので、値は先に `ToUniversalTime()` で変換してください。
> 読み戻した値の時差は 0 です。

> **既知の割り切り**：PostgreSQL の `time with time zone`（`timetz`）の列は、日付を持たずに時刻と時差を持ちます。
> PostgreSQL は 2 つの値を UTC の時刻で比べてから時差で比べるので、C# と違い、時差の違う同じ瞬間の 2 つの値は等しくなりません。
> Npgsql は日付を書かず、読み戻した値の日付は 0001-01-02 になります。

> **既知の割り切り**：手書きの LINQ で `DateTimeOffset` の列を `DateTime` と比べる式（`Query().Where(x => x.At == dateTime)`）は、C# が `DateTime` を実行する機械の時間帯で変換するのでコンパイルできます。
> 簡易 DSL はこの比較を断りますが、QuickER は手書きの LINQ を検査しないので、`DateTimeOffset` を渡してください。

`DateTime` の列を `DateTimeOffset` の値と比べると、C# は列の値を実行する機械の時間帯で変換し、SQL はその変換を繰り返せないので、QuickER 版は変換を名指しした `NotSupportedException` で断ります。
列の側の数でないほかの変換（利用者の変換演算子 `(string)x.Code` など）も同じです。
列は変換せずに比べ、値の側を変換してください。

浮動小数点の列の比較は C# と同じく 2 進の浮動小数点の値で比べます。
`float` の列を `double` の値と比べると、C# と同じく列の値を `double` へ広げて比べるので、`0.1f` を持つ行は `0.1` と等しくありません。
整数の列を浮動小数点の値と比べると、C# と同じく列の値をその型へ変換して比べます：`float` は 2^24 を超える整数を丸め、`double` は 2^53 を超える整数を丸めます（16777217 を持つ行に `x.Qty == 16777216f` が一致します）。
SQLite の QuickER 版 Repository は、この比較を EF Core 版 Repository と同じく `REAL` で行います（`CAST(col AS REAL)`）。
SQL Server の QuickER 版 Repository は、整数の列の `float` への変換を `CAST(col AS real)` で書くので、列の値を C# と同じく単精度へ丸めます。
`-0.0` と `0.0` は等しく、SQLite・MySQL・Oracle は `-0.0` を `0.0` で読み戻します。

> **既知の割り切り**：QuickER は NaN と無限大を扱いません。
> SQL Server・MySQL と SQLite の EF Core 版 Repository は書き込みも比較もできず、PostgreSQL と Oracle は NaN を自分自身と等しく、どの値より大きいとみなします。

> **既知の割り切り**：MySQL の `float` の列は、値を有効数字 6 桁に丸めて読み戻し（`16777216` は `16777200` で戻ります）、`float` の最大と最小の値を書けません。
> 等値と `IN` は、`0.1` のように単精度で丸まる値と一致しません（リテラルでもパラメータでも同じです）。
> こうした列は範囲（`<`・`>`）で比べるか、`double` の列を使ってください。

> **既知の割り切り**：MySQL の EF Core 版 Repository は、整数の列と浮動小数点の値を、列を丸めずに比べます（C# は `float` なら 2^24、`double` なら 2^53 を超える整数を丸めます）。

> **既知の割り切り**：Oracle の `FLOAT`（`NUMBER` 系）の列の値は、EF Core 版 Repository が `decimal` を通して書くので、有効数字 15 桁に丸まり、非正規化数は 0 になり、`decimal` の範囲の外の値は書けません。
> 2 進の値のまま持つには `BINARY_DOUBLE` を使ってください。

> **既知の割り切り**：SQLite には単精度の型が無いので、手書きの LINQ で整数の列を `float` と比べる式は、C# と違って列を丸めません。
> SQLite では型トークン `float32` も `double` なので、名前付きクエリはこの比較を作りません。
> SQLite の QuickER 版 Repository は、その `float` への変換をさらに `double` へ変換する式（`(double)(float)x.Qty`）を `NotSupportedException` で断ります。
> SQLite は広げる前に列の値を `float` へ丸められないためです。
> 列は `float` へ変換せずに比べるか、値の側を変換してください。

日付部品（`Year`・`Month` など）へ変換されるのは、読み出し元が `DateTime` / `DateOnly` / `DateTimeOffset`（いずれも nullable を含む）の列である場合だけです。
同名のプロパティを別の型に持たせても、日付部品とは見なしません（値オブジェクトへ partial で足した場合など）。
気づかないうちに `YEAR([col])` になる代わりに、`NotSupportedException` で失敗します。
`DateTimeOffset` の列の日付部品は、C# と同じく値が持つ時差のまま取り出します（`2024-01-01 05:00 +09:00` は 2024 年・5 時）。

SQL Server の QuickER 版 Repository と EF Core 版 Repository は、比べる値が列の型にそのまま入るときだけ、値を列の型で束縛します。
入らない値は値の型で束縛するので、比較は C# と同じ答えになります。
対象は、整数の列と小数や範囲の外の整数（`x.Qty < 1.5`・`x.Tiny < 300`）、整数の列とすべての `float`・`double` の値、`real` の列がそのまま持てない `double`（`float` のプロパティと比べる `x.Ratio == 0.1`）、列の精度とスケールより桁の多い decimal、`money`・`smallmoney` の列と範囲の外か小数 4 桁を超える数（`x.Price == 1.23456m`）、`date` の列と時刻つきの日時、`smalldatetime` の列と分ちょうどでない値・範囲の外の値、`datetime` の列が読み戻せない値（次の段落）、Unicode でない列（`varchar`・`char`）と ASCII の外の文字です。
このときサーバーはその比較のために列の側を変換するので、列のインデックスが使われないことがあります。
`datetime` の列は 1/300 秒の刻みで値を持ち、1 の位が 0・3・7 の整数のミリ秒（`.000`・`.003`・`.007`）で読み戻し、C# は読み戻した値で比べます。
`datetime` の列が読み戻せない値（`.004`・1 ミリ秒より細かい値・1753-01-01 から 9999-12-31 23:59:59.997 の外の値）は、その値以下で最後の読み戻す値の 1 ミリ秒後へ置き直して `datetime2` で送ります。
互換レベル 130 以上の SQL Server は、`datetime` の列と `datetime2` の値を正確な刻み（`.0033333`）で比べるので、置き直さないと、読み戻す値と刻みの間の値（`.0031` など）が C# と違う答えになります。
置き直した値はどの互換レベルでも C# と同じ答えになります。
EF Core 版 Repository では、クエリのすべてのパラメータ（名前付きクエリ・手書きの LINQ の `Query()`・IN のリストの要素・`Contains` のパターン）と、`ExecuteDeleteAsync` の条件が対象です（[EF Core モード](#ef-core-モードgenerateefcorerepositories)を参照）。
PostgreSQL の EF Core 版 Repository も、`date` の列と比べる時刻つきの `DateTime` を同じように扱って `timestamp` で送り、クエリでは `time` の列と比べる範囲の外の `TimeSpan` を `interval` で送ります。
日付部品（`x.At.Value.Date == day`）には使える列の型が無いので、SQL Server の QuickER 版 Repository は、日付部品と比べる `DateTime` を IN のリストの要素も含めて `datetime2` で送ります。

> **既知の割り切り**：EF Core 版 Repository では、手書きの LINQ に書いた定数はパラメータになりません。
> EF Core は定数を SQL へ書き込み、Unicode でない列と比べる文字列の定数は Unicode でない文字列で書くので、ASCII の外の文字は `?` に変わり、`?` を持つ行に一致します（`Query().Where(x => x.Code == "日本")`）。
> こうした値は変数で渡してください（EF Core はパラメータで送ります）。
> 簡易 DSL の条件の文字列のリテラルは変数として生成するので、名前付きクエリは C# と同じ答えになります。
> 同じく、SQL Server の `datetime`・`smalldatetime` の列と比べる `DateTime` の定数は列の型のリテラルで書かれるので、列が持てない値は比べる前に列の精度へ丸められます（`smalldatetime` の列と比べる `x.At == new DateTime(2024, 1, 1, 10, 0, 40)` は 10:01 に一致します）。
> 列が持てる値は C# と同じ答えになります。
> SQL Server と PostgreSQL では、`date` の列と比べる `DateTime` の定数は `date` のリテラルで書かれるので、時刻を落としてから比べます（`x.Day < new DateTime(2024, 1, 1, 12, 0, 0)` は 1 月 1 日の行に一致しません）。
> EF Core は列を読まないメソッド呼び出しの値（`x.Day < Today()`）も定数として書くので、ここに書いたことはその呼び出しにも当てはまります。
> PostgreSQL では、`DateTime` の定数のリスト・配列を `timestamp` の列と比べると（`new[] { new DateTime(2024, 1, 1) }.Contains(x.At)`）、`NotSupportedException` で失敗します。
> リストを変数に入れて渡してください（EF Core はパラメータで送ります）。
> 簡易 DSL は日付のリテラルを持たず、IN のリストをパラメータで渡すので、名前付きクエリには当たりません。

> **既知の割り切り**：SQL Server・PostgreSQL・Oracle の EF Core 版 Repository では、整数の列と decimal の列の比較（`Query().Where(x => x.Qty > x.Price)`）が、桁あふれで失敗することがあります。
> EF Core は整数の列を decimal の列の型（`decimal(10,2)` など）へ CAST するので、その型に入らない桁の整数を持つ行が 1 行でもあると、クエリ全体が失敗します。
> QuickER 版 Repository と MySQL の EF Core 版 Repository は、失敗せずに 2 つの列を比べます。
> EF Core 版 Repository では、列の側に書いた縮める変換（`Query().Where(x => (short)x.Id == -1)`）が C# のように折り返さないので（SQL Server・PostgreSQL・Oracle は変換先の型に入らない値の行で失敗することがあり、SQLite と MySQL は変換が無いものとして列を比べます）、列は変換せずに比べ、値の側を広げてください。
> 符号だけを変える変換（`(uint)x.Id`・`(ulong)x.Id`）も C# のように負の値を折り返さないので、負の値を持つ列では、プロバイダーによって答えが変わるかクエリが失敗します。
> 列は変換せずに比べ、値の側を変換してください。
> 並び替えのキーに書いたこうした変換（`OrderBy(x => (uint)x.Id)`・`OrderBy(x => (int)x.Ratio)`）も C# のようには並ばず、行は DB 自身の変換の値で並び（MySQL は変換の前の値で並びます）、EF Core の SQLite のプロバイダーは `ulong` へ変換したキーの並び替えを断ります。
> 並び替えは、列を変換せずにキーにしてください。
> 簡易 DSL の条件は列と値だけを比べるので、名前付きクエリはこの形になりません。

> **既知の割り切り**：EF Core 版 Repository は、`int` の列と比べる `char` の値（`letter` が `char` のときの `Query().Where(x => x.Id > letter)`）を、C# が比べる数でなく文字列として送ります。
> `bigint` の列と比べる値は数として送ります。
> プロバイダーと条件の形によって、クエリが失敗するか（PostgreSQL・SQL Server・Oracle と、MySQL の `ExecuteDeleteAsync`）、エラーなしに答えが変わります（`ExecuteDeleteAsync` と `QuickErDbContext` へ書いた `ExecuteUpdate` の SQLite、クエリの MySQL）。
> 値は数にして渡してください（`(int)letter` か `int` の変数）。
> QuickER 版 Repository は数を束縛します。

> **既知の割り切り**：QuickER 版 Repository は、列の側に書いた、SQL で同じにできない形で列の値を変えうる変換を、変換を名指しした `NotSupportedException` で断ります。
> 断るのは、縮める変換（`Query().Where(x => (short)x.Id == -1)`）・decimal の列の `(int)x.Amount`・`ulong` への変換（`(ulong)x.Id`）・符号なしの型から同じ大きさの符号付きの型への変換（`uint` のプロパティの `(int)x.Count`）です。
> C# は比べる前に行ごとの値を折り返すか小数部を落とし、SQL の `CAST` はどれも同じにならないので、列は変換せずに比べ、値の側を変換してください。
> `ulong` への変換を断るのは、折り返した値が `bigint` に入らないためです。
> 値の側の変換（`x.Id == (int)ratio`）は、束縛の前に C# と同じに当たるので、自由に書けます。

32 ビット以下の符号付きの整数の列を、その値が入る符号なしの型へ符号だけを変える変換（`(uint)x.Id`・`(ushort)x.Small`・`(byte)x.Tiny`）は翻訳し、C# と同じ答えになります。
負の値には変換先の型の 2^n を足して折り返し（`CASE WHEN [Id] < 0 THEN CAST([Id] AS bigint) + 4294967296 ELSE [Id] END`）、NULL の列は NULL のままです。
SQL Server ではこの列と比べる符号なしの値を `bigint` で送ります。
SQLite は `[Column]` を付けた手書きの `ulong` のプロパティ（と `ulong` を持つ値オブジェクト）を同じビットの `long` で保存するので、QuickER 版 Repository はこの列の等値を保存した値のまま比べます。
大小の比較（`x.Huge > value`）と、C# が `float`・`double` で行う比較・`Contains`（`x.Huge > 0.5`）は `NotSupportedException` で断ります。
この列での並び替え（`OrderBy(x => x.Huge)`）は、C# と同じく符号なしの値の順に並べます。
`decimal` の列と比べる `long` の範囲を超える `ulong` の値は、その `decimal` として送り、SQLite は `REAL` として比べるので、2^64 の近くで下の桁だけが違う値は等しいとみなされます。

> **既知の割り切り**：PostgreSQL と MySQL は日時をマイクロ秒までしか持たず、ドライバは比べる値のそれより細かい部分を落として送ります。
> そのため 1 マイクロ秒より細かい端数を持つ `DateTime`・`DateTimeOffset`・`TimeSpan`（1 tick は 100 ナノ秒）は、マイクロ秒へ切り詰めた値として比べられ、C# では一致しない `x.At == value` が一致することがあります。
> SQL Server と Oracle は、それぞれの上限まで値の端数をそのまま持ち、C# と同じ答えになります。

> **既知の割り切り**：PostgreSQL の EF Core 版 Repository は、`money` の列と比べる値を `money` で送り、`money` は小数を 2 桁だけ持ちます。
> 小数が 3 桁以上の値は先に丸められるので、C# では一致しない `x.Price == 1.234m` が `1.23` を持つ行に一致します。
> PostgreSQL には `money` と `numeric` の比較が無いので、値の型では送れません。
> 小数が 2 桁以下の値は C# と同じ答えになります。
> `money` の列と比べる値が `money` の範囲（±92,233,720,368,547,758.07）の外なら、Npgsql が束縛の時点で `OverflowException` を投げます（違う行は返しません）。
> `money` の列とリテラルで書いた負の数を比べる条件（手書きの LINQ の `x.Price < -1m`、簡易 DSL の条件の `price < -1`）は、PostgreSQL が `operator does not exist: - money` で断ります。
> Npgsql はこうした定数を `-1::money` と書き、PostgreSQL は `money` の負号を持たないためです。
> 負の値はパラメータで渡してください（手書きの LINQ では変数、名前付きクエリではパラメータ）。

リストの `Contains` は要素 1 個につきバインド変数 1 個へ展開され、チャンク分割はしません。
そのため巨大なリストは方言のバインド変数・IN リスト上限を超えて実行時エラーになります（SQL Server の 2100 パラメータ、SQLite の歴史的な 999 など）。
大量のキーを渡す場合は、一時テーブルへ入れて結合するか、生 SQL を使ってください。

## グラフ取得（IncludeGraph）

```csharp
var fetched = await orders.Query()
    .Where(o => o.CustomerId == 1)
    .IncludeGraph()                 // グラフ保存がたどるのと同じカスケードを Include する
    .ToListAsync();

var one = await orders.Query().IncludeGraph().GetByIdAsync(1000);   // キー指定でグラフごと 1 件
```

グラフ保存（`SaveAsync`）の取得側の対です。
`IncludeGraph()` は、保存がたどるのと同じ子方向のカスケードナビゲーションを末端まで `Include` ツリーへ展開する糖衣で、手で `Include(...).ThenInclude(...)` を並べたのと同じ結果になります。
エンティティごとの拡張メソッドとして常に生成され、`Where` / `OrderBy` / ページング / `FirstOrDefaultAsync` と自由に組み合わせられます。

図に子テーブルを足して再生成すれば、`IncludeGraph()` は自動で追従します。
手書きの `Include` 鎖は追従せず、取得した「集約」が気づかないうちに不完全になります。
これを防ぐのがこのメソッドの主目的です。

クエリ側の `GetByIdAsync` は主キー述語を焼き込んだ終端糖衣です（`Where(x => x.OrderId == id).FirstOrDefaultAsync()` と等価で、該当なしは null）。
キーの型は契約の同名メソッドと同一で、`Include` / `IncludeGraph` を付けなければ `repo.GetByIdAsync(id)` と同じ結果を返します。
手動の `Include(...)` 連鎖の途中からもそのまま呼べます。

取得したグラフは `RowState = Unchanged` で返るため、編集してからルートを `SaveAsync` へ渡す「取得 → 編集 → 保存」の往復がそのまま成立します。

- **パス上に既出のテーブルへ戻るナビゲーションはたどりません。**
  自己参照（`Category.Children` など）や相互参照は有限の `Include` ツリーに写せないため、その辺はスキップされ、生成時に Info 診断で名指しされます。
  スキップされたナビゲーションは空のまま返るので、再帰構造は必要な深さだけ手動の `Include` で取得してください。
  `IncludeGraph()` の後に追加の `Include` を重ねることもできます（`Query().IncludeGraph().Include(x => x.Customer).GetByIdAsync(id)`）。
  親参照やスキップされたナビを足すのが典型で、閉包が既に含む子方向ナビゲーションを重ねて指定しても同じノードへマージされるため安全です（`ThenInclude` でその下へ枝を足す用途にも使えます）。
  直前のナビゲーションの逆向きを辿る `ThenInclude` の枝（子コレクションの下の親参照など）は、QuickER 版 Repository とインメモリ版でだけ使えます。
  EF Core 版 Repository は同じ `InvalidOperationException`（"results in a cycle"）で断ります。
  保存側はインスタンスグラフ（有限）をたどるため任意の深さを保存できます。
  この取得と保存の非対称は仕様です。
- カスケード子を 1 つも持たないエンティティにも生成され、その場合はクエリをそのまま返す no-op です。
- 深い階層・広い図では取得量が相応に大きくなります。
  SQL Server はグラフ全体を 1 本のネスト JSON クエリで取得するため（SQLite は階層ごとの分割クエリ）、一部の子だけでよい場面では手動の `Include` で絞ってください。
- `WithUnboundedBinary()` とは併用できません（`Include` と同じ排他）。
  リモート面（`I{Entity}RemoteRepository`）には `Query()` がありません。リモートでグラフを読むときは、名前付きクエリに IncludeGraph の印を付けてください（[名前付きクエリで一緒に読むナビゲーション](#名前付きクエリで一緒に読むナビゲーション)）。

> **注意**：カスケード閉包は、DB の参照アクション（ON DELETE）とは独立したアプリ側の概念です。
> 子方向のナビゲーションは、外部キーが `ON DELETE CASCADE` でも `NO ACTION` でも（何も指定していなくても）すべて閉包に入ります。
> ここで取得する集約と `SaveAsync` がカスケードする集約は同じもので、どちらも DB の参照アクションを参照しません。
>
> したがって `IncludeGraph()` で取得したルートを `MarkRemoved()` して `SaveAsync` すると、外部キーが `NO ACTION`（本来なら削除を拒否する構成）であっても、子孫は明示的な DELETE 文で消えます。
> マスタが伝票テーブルの親になっている図では、マスタ 1 件をこの手順で削除すると配下のデータ全体に及びます。
> 一緒に保存すべきものだけを取得する（手動の `Include` で絞る）か、単一行の削除である `DeleteAsync(id)` を使って DB 側の参照アクションに最終判断を委ねてください。
>
> グラフ保存の対象にしないリレーションは閉包に入りません（[グラフ保存が辿らない子](#グラフ保存が辿らない子)を参照）。この取得と保存はそこで止まります。

## グラフ保存（親子まとめて 1 回で保存）

```csharp
var order = new OrderEntity { OrderId = 1000, CustomerId = 1 };
order.OrderLines.Add(new OrderLineEntity { OrderLineId = 5000, OrderId = 1000, ProductId = 100, Quantity = 2 });

order.MarkAdded(includeChildren: true);         // 保存がたどるのと同じカスケードで集約全体をマーク

var result = await orders.SaveAsync(order);     // RowState に従い INSERT / UPDATE / DELETE を 1 トランザクションで実行
```

`SaveAsync` は `SaveResult` を返します。
`Count` は保存が書いた行の数で、`Skipped` は Save フックが飛ばした操作の一覧です（[Before とスキップの意味論](#before-とスキップの意味論)を参照）。
行が無かった削除は数えません。
省略できる 2 つ目の引数は `SaveOptions` で、そのプロパティが保存のカスケードと、行が無いとき・並行の変更・飛ばした操作の扱いを決めます。
プロパティは `CascadeSave` と `CascadeDelete`（どちらも既定は `true`）、`InsertWhenUpdateMissing`、`Mode`、`RequireAllOperations` です。
`null` を渡すと `SaveOptions.Default` を使います。
インスタンスは作った後に変わらないので、1 つをどの保存にも使えます。

```csharp
var keepChildren = new SaveOptions { CascadeDelete = false };
await orders.SaveAsync(order, keepChildren);
```

`MarkAdded(includeChildren: true)` は、グラフ保存がたどるカスケードナビゲーションを末端までたどってマークします。
組み立てたばかりの集約を、ノードごとに 1 回ずつ呼ばずに 1 回でマークできます（先にグラフを組み立ててからマークしてください）。

カスケード形を持つのは `MarkAdded` だけです。
グラフ全体を更新対象にすると、誰も触っていない行まで書き戻すことになります。
グラフ全体を削除対象にするのは、グラフ保存の `SaveOptions.CascadeDelete` がルートだけで行っていることです。

**保存で削除した子は親のコレクションから外れます。**
保存が成功すると、`Removed` の子は、保存で残った親のコレクションから外れ、子自身は `Removed` のままです。
持っていた参照からは、削除されたことが分かります。
コレクションに残したままだと、同じグラフを次に保存したときに、もう一度削除されます。
保存で残る親が、項目を外せないコレクション（配列や `ReadOnlyCollection<T>` など）に削除する子を持っていると、何も書く前に `InvalidOperationException` で断ります（こうした子は `List<T>` に持ってください）。
Save フックが飛ばした子は削除されていないので、コレクションに残ります。
単一のカスケードの子は外れるコレクションが無いので、`Removed` のままナビゲーションに残ります。
保存が確定したら null を代入してください。
削除したルートの子孫はサブツリーごと消えたので、そのままにします。
どの実装先も同じで、Mapper の `AcceptSaved` が保存を受け入れたときの EditModel も同じ規則です（[行の削除](#行の削除-remove-と-markremoved)を参照）。

**ナビゲーションと外部キーは一致していなければなりません。**
グラフ保存は何かを書く前、Save フックを走らせる前に、保存する行を確かめます。
保存する行はルートとそのカスケードの子と、`CascadeDelete` のときは削除する行の下のすべての行です。
親のコレクションや単一のカスケードの子に持った子と、親への参照が保存の行を指す子は、外部キーにその親のキーを持っていなければなりません。
食い違えば、行の状態に依らず（変更の無い行も）、行・ナビゲーション・両方の値を名指しした `InvalidOperationException` で断り、何も書きません。
削除する子は確かめません。
外部キーが未設定（null・0・空文字列か、それらを持つ値オブジェクト）の新しい子（`Added`）は、代わりに親のキーを受け取ります。
キーを埋めるのは、親の Before の後、子の Before の直前なので、親の Save フックが決めたキーが子に届きます。
外部キーが未設定のまま 2 つの親に持たれた子は、どちらの子か決められないので断ります。

**同じ行を 2 つのインスタンスで変更すると断ります。**
2 つの Include がそれぞれ同じ行を読んだときのように、グラフは同じ行を 2 度持つことがあります。
そのうち 2 つのインスタンスが、行を 2 度書くことになる変更を持てば、`InvalidOperationException` で断ります。
片方のインスタンスを削除し、同じキーのもう片方を足すのは置き換えなので、そのまま保存します。
変更を持つインスタンスが 1 つだけなら、それを書きます（EF Core は変更の無いインスタンスを追跡しません）。

**変更を持つ同じインスタンスに 2 つの道で届くと断ります。**
同じインスタンスが保存の 2 つのコレクションに入っていることや、複数のルートの保存の一覧に 2 回渡されることがあります。
そのインスタンス自身が変更（新しい行・更新・削除）を持てば、道ごとに行を書くことになるので、行を名指しした `InvalidOperationException` で断ります。
EF Core モードでは、同じ行を持つ 2 つのナビゲーションをどちらも Include して読むと、この形になります（EF Core は同じ行を両方のコレクションで 1 つのインスタンスにします）。
保存の前に、片方のコレクションからその行を外してください。
変更の無いインスタンスに 2 度届くのは、そのまま保存します。
ただし、その下に変更を持つ行があれば、同じく断ります（道ごとにインスタンスの下を歩き直し、その行を道の数だけ書くことになるため）。
2 つの道がどちらもそのインスタンスを削除する（削除する 2 つの親のコレクションに入っている、など）ときも、削除を 2 回書くことになるので断ります。

どの実装先もこれらを確かめ、リモートのクライアントはグラフを送る前に確かめます。

**行を削除する保存は 3 段に分けて書きます。**
行を削除しないグラフ保存はそれぞれのルートをグラフの順にたどり、新しい行と更新する行を子より先に書きます。
行を削除する保存は次の 3 段で書きます。

1. 新しい行と更新する行を、それぞれのルートをグラフの順にたどって書く
2. 削除を、たどった順に行う（削除する行はサブツリーを子から順に削除する）
3. 後回しにした行を、その下の行と一緒に、たどった順に書く

```mermaid
flowchart TD
  q{"行を削除する保存か"}
  q -- "いいえ" --> g["それぞれのルートをグラフの順にたどり、新しい行と更新する行を子より先に書く"]
  q -- "はい" --> s1["1. 新しい行と更新する行を、それぞれのルートをグラフの順にたどって書く"]
  s1 --> s2["2. 削除を、たどった順に行う（サブツリーは子から順に削除する）"]
  s2 --> s3["3. 後回しにした行を、その下の行と一緒に、たどった順に書く"]
```

削除する行の下の新しい行（`Added`）は保存されたことが無いので、削除はその行に何も送りません（キーで削除すると、同じキーを持つ別の行を消しかねないため）。
その行の Save フックは、ほかの削除する行と同じく走ります。

後回しにするのは、同じ保存で削除する行がまだ持っている値を取る行です。
削除する行の主キーか一意な値を取る新しい行と、削除する行の一意な値（主キーを除く）を取る更新する行です。
そのため、同じ保存で削除する親から行を移すことも、削除する行の値を取ることも、行がコレクションやルートの並びのどこにあってもできます。
文字列は大文字小文字を区別せずに比べ、null を含む値は何も取りません。
SQLite の既定の照合順序は大文字小文字を区別するので、大文字小文字だけ違う値は DB ではぶつかりませんが、保存はその 2 行を片方が他方の値を取るものとして並べ、Save フックもその順に走らせます。
新しい行の未設定の外部キーは、保存が行を書く前に埋めるので、ここでは親のキーとして数えます。
親のキーを親自身の Before フックが決めるときは、保存が順を決める時点ではまだ分からないので、その部分は未設定のまま数えます。
ただし SQL Server の一意制約は NULL を 1 つしか許さないので、同じ保存で削除する行の NULL を取る新しい行は、後回しにならず SQL Server に断られることがあります。
キーでは、1 回の保存で行を削除し、同じキーの新しい行を足すと、どちらが先に並んでいても行が置き換わります。
そのキーの行が無いときは、削除は何もせず、新しい行が残ります。
EF Core のグラフ保存はこの削除を競合として報告します（[行の削除](#行の削除-remove-と-markremoved)に書いた、行なし削除の非対称）。
EF Core のグラフ保存はこの置き換えを 1 行と数えます。
ほかの実装先は削除と挿入の 2 行と数えます。
段の中では行はグラフの順のままなので、新しい行を参照する行はその後に書きます。
Save フックはどの実装先でもこの順に走り、QuickER 版とインメモリはこの順で行を書きます。
EF Core は 1 回の `SaveChanges` の中で文の順を自分で決めます。
同じ規則に従う仕組みは [EF Core モード](#ef-core-モードgenerateefcorerepositories) に書きました。
2 行の一意な値を 1 回の保存で入れ替えると、DB が最初の更新で断ります。
インメモリ Repository は受け付けます。
保存の行が、同じ保存の更新する行が手放す一意な値（代替キー＝外部キーが参照する一意な列を含む）を取るとき、どの実装先も、どちらを先に渡しても手放す行を先に書きます。
値を取る行は、新しい行・他者が削除した行の代わりに `InsertWhenUpdateMissing` が挿入する行・更新する行のどれでも同じです。
手放しと取りが鎖になる形と、値を取る行がグラフで手放す行の上にある形でも同じです。
新しい行は自分の下の行より先に書くので、自分の下の行が手放す値は取れません。
QuickER 版 Repository はその保存を断り、EF Core 版 Repository も循環として断ります（`InvalidOperationException`）。
手放す値を知るために、どの実装先も、同じ保存で 2 行以上を書く型の更新する行の保存先の行を読みます。
Save フックもどの実装先でも同じ順に走るので、値を手放す行のフックが、値を取る行のフックより先に走ります。
削除より前に書く行は削除の後ろへ移さないので、削除の後まで後回しにする行の値は取れません。
QuickER 版 Repository はその保存を断ります。
その値を参照する行では向きが逆になります。
代替キーを変え、同じ保存で古い値を参照する行を別の行へ向け直すと、実装先で結果が割れます。
QuickER 版 Repository はグラフの順に書くので、外部キーを変える行を代替キーを変える行より前に渡せば通り、後に渡せば外部キーに断られます。
EF Core 版 Repository は変わった代替キーをほかのどの文よりも先に書くので、渡す順に依らず外部キーに断られます。
どの実装先でもこうした値を変えるには、1 回目の保存で参照する行を別の行へ向け直し、次の保存で値を変えてください。
どの実装先でも断られる保存（2 つの行が値を入れ替える場合など）に、他者が削除した行も含まれていると、実装先で報告する失敗が違うことがあります。
QuickER 版 Repository はグラフの順で最初の失敗を報告するので、削除された行の `SaveConflictException` になることがあります。
EF Core 版 Repository は変わった代替キーを先に書くので、DB の断りを報告します。
どちらでも保存は何も書かず、断られる原因を直すまで通りません。

1 回では保存できない形が 1 つあります。
行を削除し、その行の一意な値を取る新しい行を足し、削除する行を指していた行を新しい行へ向け直す形です（親を、同じ値の新しい親に置き換えて子を移すなど）。
外部キーが `NO ACTION` だと、新しい行を先に書けば一意制約に、元の行を先に削除すればまだそれを指している行の外部キーに断られます。
一時的な値を挟んで、3 回の保存に分けてください。
1 回目で新しい行を一時的な値で足して行を向け直し、2 回目で元の行を削除し、3 回目で新しい行に値を入れます。
インメモリ Repository は外部キーを検査しないので、1 回の保存でも受け付けます（[テスト用インメモリ Repository](#テスト用インメモリ-repositorygenerateinmemoryrepositories)を参照）。

### グラフ保存が辿らない子

リレーションのプロパティパネルの「グラフ保存の対象にしない（Include で読むだけ）」で、リレーションをグラフ保存の対象から外せます（[ER 図の編集](er-editor.ja.md#リレーション)を参照）。
子のナビゲーションは生成され、`Include` でも読めますが、その属性は `cascade: false` を持つので、カスケードを辿る処理はどれもそこを辿りません。

- `SaveAsync` はその下の行を書きません。そこにある `Added`・`Updated`・`Removed` の子は、挿入も更新も削除もされず、結果の件数にも入りません。
  保存が書かなかったので、子は `RowState` を保ちます。`AcceptChanges`・Mapper の `AcceptSaved`・削除した子の取り外しも、その子を変えません。
  そのような子は、子の Repository で保存してください。
- `IncludeGraph()` はその子を読まず、`MarkAdded(includeChildren: true)` も印を付けません。
- グラフ保存の `SaveOptions.CascadeDelete` も `ExecuteDeleteAsync` の `cascadeDelete` も、その子を削除しません。
  親の行を削除するか親のキーを変えたときに子がどうなるかは、DB の参照アクションが決めます。`NO ACTION` なら削除が断られて保存がロールバックし、`CASCADE` なら子が削除され、`SET NULL`・`SET DEFAULT` なら子の外部キーが書き換わります。
  したがって `ON DELETE CASCADE` の外部キーは、DB の中で子を削除します。
  論理の外部キーは DB に参照アクションを持たないので、子の行は古い値を持ったまま残ります。
- そのような親を削除する前に、`CheckReferencesAsync` を呼んでください。この外部キーも論理の外部キーも数えます（[参照の事前チェック](#参照の事前チェックcheckreferencesasync)を参照）。

この指定が効くのは、ナビゲーションを生成するリレーションだけです。
多対多のリレーションはナビゲーションを生成しないので、指定しても何も変わらず、生成も何も報告しません。

EditModel には、外したナビゲーションを生成しません。理由は 2 つです。
EditModel は画面の 1 つの保存単位を写すものなので、保存が書かない子をそこで編集できるように見せてはいけません。
読み取り専用の写しを足すと、編集できる EditModel に見える生成コードが増え、Mapper の変更の追跡と `AcceptSaved` が 3 種類目のナビゲーションを扱うことになります。
そのような子は、`Include` の後にエンティティのナビゲーションで読んでください。

同じ理由で、外したリレーションの親は、子の EditModel の `ParentModel` になりません。
具象 EditModel の型付きの `ParentModel` は、グラフ保存でその行を所有する親だけを数えます。
1 つの請求書に属し、外したリレーションで税区分も参照する明細は、請求書の EditModel の型の `ParentModel` を持ちます。
親へのリレーションが外したものだけの EditModel は、型付きの `ParentModel` を持ちません。

## Save フック（ISaveHook）

グラフ保存（`SaveAsync`）の各操作の、前後に処理を差し込む仕組みです。
主な用途は、前処理で状態を見て 1 件だけスキップすることと、後処理で同一トランザクション内へファイルデータを登録すること（Save と blob 書き込みのアトミック性）です。
フックは常時生成され、1 つも登録しなければ完全に no-op です。

`ISaveHook<TEntity>` を実装して DI に登録します。
両メソッドとも既定実装を持つため、必要な方だけ書けます。

```csharp
public sealed class DocumentSaveHook : ISaveHook<DocumentEntity>
{
    // 操作の直前。SaveHookDecision.Skip を返すとその 1 件だけをスキップする（既定は続ける）
    public Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity, SaveOperation operation, CancellationToken ct = default)
    {
        // 例: 承認済みの文書だけ削除を許す（それ以外の削除はスキップ）
        if (operation == SaveOperation.Delete && !entity.IsApproved)
            return Task.FromResult(SaveHookDecision.Skip("The document is not approved."));

        return Task.FromResult(SaveHookDecision.Proceed);
    }

    // 操作の直後・コミット前。context は同一トランザクションに参加する
    public async Task AfterSaveAsync(
        DocumentEntity entity, SaveOperation operation, ISaveHookContext context,
        CancellationToken ct = default)
    {
        if (operation == SaveOperation.Insert)
        {
            // 除外列（blob）へストリーミング書き込み（Save と同一トランザクション＝アトミック）
            await context.WriteBinaryColumnFromFileAsync(
                nameof(DocumentEntity.Payload), entity.DocumentId, "/tmp/upload.bin", ct);
            // 生 SQL で監査行を残す（これも同一トランザクション）
            await context.ExecuteSqlAsync(
                "INSERT INTO audit (note) VALUES (@note)", new { note = $"created {entity.DocumentId}" }, ct);
        }
    }
}
```

```csharp
// DI 登録（Singleton / Scoped どちらでも可。フックが Scoped サービスを使うなら Scoped）
services.AddSingleton<ISaveHook<DocumentEntity>, DocumentSaveHook>();

// 対象のエンティティ型をインスタンス自身から導く登録もできる。実装している ISaveHook<TEntity> すべてに
// 登録するため、複数テーブルを 1 つのフックで賄う場合も型ごとの行を書かずに済む
services.AddSaveHook(new AuditSaveHook());
```

DI コンテナを使わない場合は、`SaveHookRegistry` を組み立ててリポジトリのコンストラクタへ渡します。
フックは追加順に発火し、DI 版のレジストリと同じ挙動です。

```csharp
var hooks = new SaveHookRegistry()
    .Add<DocumentEntity>(new DocumentSaveHook())
    .Add<OrderEntity>(new OrderSaveHook());

var documents = new DocumentRepository(connectionFactory, hooks);
```

レジストリの組み立てはスレッドセーフではありません（リポジトリへ渡す前に全フックを追加してください）。
渡した後の解決は読み取り専用です。

同じエンティティ型に複数のフックを登録できます。
Before は登録順に呼ばれ、最初に `SaveHookDecision.Skip` を返した時点で短絡します（残りの Before は呼ばれず、その行はスキップ）。
After も登録順に呼ばれます。
Before / After が投げた例外はそのまま伝播し、Save 全体がロールバックします。
実トランザクションを持つ実装先はトランザクションで巻き戻し、インメモリはそもそも書き込みを公開していません（後述）。

**対象は `SaveAsync`（単一・複数の両形態）だけです。**
低レベル API である `InsertAsync` / `UpdateAsync` / `DeleteAsync` の直接呼び出しと `BulkInsertAsync` は、フックを素通りします（発火しません）。

### Before とスキップの意味論

`SaveHookDecision.Skip` は、そのエンティティの操作 1 件のみをスキップします（他の行は続行）。
保存は、スキップした操作を `SaveResult.Skipped` に、フックを呼んだ順に `SkippedOperation` で知らせます。
`SkippedOperation` は、エンティティ、そのキー、操作、`Skip` に渡した理由（そのまま。渡さなければ `null`）、断ったフックの型の名前を持ちます。
リモートの Repository はフックの型の名前を運ばないので、そこでは `HookTypeName` が `null` です。
`bool` からの変換は無いので、前の版向けに書いたフックは、全行を飛ばすのでなくコンパイルで止まります。
スキップされた行は After が呼ばれず、`RowState` も据え置かれます。
Before がエンティティへ書いた値は、行をスキップしても削除しても残ります（どの実装先でも、リモートでも同じです）。
そのため Mapper の `AcceptSaved` はスキップされた挿入・更新の EditModel をそのまま残し、次の保存でもう一度試します（[EditModel の保存ワークフロー](#editmodel-の保存ワークフロー)を参照）。
コレクションの子の削除をスキップした場合も、子は親のコレクションに残るので、削除待ちのまま残ります。
ルートと単一のカスケード子の削除をスキップした場合は、実際に削除した場合と見分けられません。
どちらも Entity が `Removed` のまま残ります。
`AcceptSaved` は、これを削除したものとして扱い、EditModel を `Removed` のままにします。
ルートとルートのコレクションは、`deletionSkipped` を渡したときだけ飛ばした削除として扱います。

スキップは単独であるため、整合性はフック実装者の責任です。
とくに削除は子から順に実行されるため、**サブツリー削除で「root（親）だけスキップ」にすると、子は削除され root だけが残ります**。
どの実装先も削除するエンティティの子孫の削除フックを子から順に走らせます。
削除する行の無い `Added` の子孫にも走らせます。
行を削除する保存では、フックは 3 段の順に走ります。
新しい行と更新する行のフック、削除のフック、後回しにした行とその下の行のフックの順です（[グラフ保存](#グラフ保存親子まとめて-1-回で保存)を参照）。
親を止めたいなら、子のフックもスキップする必要があります。
整合しないスキップ（例: 新規の親をスキップしつつ新規の子を保存）は、DB に FK 制約が張られていれば FK 制約違反から例外、そして全体ロールバックとなり、安全側に倒れます。

### すべての操作を必須にする（RequireAllOperations）

保存を「全部するか、何もしないか」にしたいときは、`SaveOptions.RequireAllOperations` を有効にします。
Before のフックが最初に操作をスキップした時点で、その操作を外して続ける代わりに、保存全体を `SaveOperationRejectedException` で止めます。
例外の `Rejected` は、その操作を `SkippedOperation` で名指します。

```csharp
try
{
    await documents.SaveAsync(documentsToSave, new SaveOptions { RequireAllOperations = true });
}
catch (SaveOperationRejectedException ex)
{
    // 何も保存されていない。ex.Rejected.Entity・.Operation・.Reason が、フックが断った行と理由を示す
}
```

保存が書いたものは何も残りません。
Repository はトランザクションを巻き戻し、インメモリは書き込みを公開しません。
エンティティは `RowState` を保つので、原因に対処した後に同じグラフをもう一度保存できます。
`SaveConflictException` と違い、行を読み直しても結果は変わりません。
断ったフックより前に呼んだ Before のフックは走っています。
QuickER 版 Repository は、その行より前に書いた行の After のフックも走らせています。
それらのフックがコンテキスト越しに書いたものは保存と一緒に巻き戻り、DB の外で行ったことは巻き戻らず、エンティティへ入れた値はエンティティに残ります。

同じオプションは、行が無かった削除も失敗にします。
既定では、ほかの書き手がもう消した行の削除を、QuickER 版 Repository とインメモリは済んだものとして扱い、EF Core は報告します（[rowversion による楽観排他](#rowversion-による楽観排他)の既知の制限を参照）。
`RequireAllOperations` を有効にすると、どの実装先も `Reason` が `NotFound` の `SaveConflictException` として報告します（削除するルートでもカスケードの子でも同じです）。
削除する行の `Added` の子孫は、削除する行が無く書かれないので数えません。

リモートの Repository では、サーバーが HTTP 422 で答え、クライアントは自分のエンティティを名指す同じ例外を送出します（[エラーの分類](#エラーの分類)を参照）。

**保存が巻き戻ったと確かに言えるのは、一部の例外だけです。**

| 例外 | 保存が残したもの |
|---|---|
| `SaveOperationRejectedException` | 何も残さない（保存は巻き戻った） |
| `SaveConflictException` | 何も残さない（保存は巻き戻った） |
| `StatusCode` が 400 の `RemoteRepositoryException` | 何も残さない（サーバーが保存の前に要求を断った） |
| `WriteOutcomeUnknownException` | 分からない（保存は送られ、その答えが失われた） |
| それ以外の例外（500・タイムアウト・取り消し・接続の切断など） | 分からない（失敗が呼び出し元に届く前に、保存がコミットしていることがある） |

最後の 2 種類の例外の後は、もう一度保存するかを決める前に行を読み直してください（[届かないサーバーと結果の分からない書き込み](#届かないサーバーと結果の分からない書き込み)）。

### After とコンテキスト

After は操作の直後・コミット前に、進行中のトランザクションに参加する `ISaveHookContext` を受け取ります。
フック内から Repository の通常 API を呼ぶと別接続でロック競合するため、context 経由の操作を使います。
After が例外を投げると Save ごとロールバックするため、「行はあるがファイル未登録」という中途半端な状態は構造的に生じません（インメモリも、書き込みをステージングして全フェーズ成功後にだけ公開することで同じ保証を持ちます）。

context が提供する操作は次の 2 つで、生ハンドルは公開しません。

- `WriteBinaryColumnAsync(propertyName, key, stream, length?)` と、ファイル糖衣 `WriteBinaryColumnFromFileAsync(propertyName, key, path)`。
  除外列（`ExcludeUnboundedBinaryColumns` 有効時）へのストリーミング書き込みです（`nameof` で列を指定）。
  除外列でないプロパティや列でない名前は `ArgumentException` で断り、何も書きません。
- `ExecuteSqlAsync(sql, parameters)`。
  任意の DML です（監査行・関連テーブルへの書き込みなど）。

失敗した書き込みは、フックが例外を握りつぶして保存がそのままコミットしても、列を元のまま残します。
SQLite では書き込みをセーブポイントの中で行ってそこまで戻し、SQL Server では書き込みが 1 つの文です。

保存する行の値を変えたいときは、After で SQL を書かず、Before でエンティティのプロパティに値を入れます。
After の SQL は監査ログなど別の表への書き込みに向いています。
保存した行を書いた場合は、次の保存の前にその行を読み直します（[rowversion による楽観排他](#rowversion-による楽観排他)を参照）。

`operation` には、実際に行われた操作が渡ります。
`InsertWhenUpdateMissing` を有効にして更新対象が見つからず INSERT に切り替わった場合、Before は `Update` で 1 回呼ばれ、After は実操作の `Insert` で呼ばれます。

### 実装先ごとの差分

| 実装先 | フックの走り方 | `WriteBinaryColumnAsync` | `ExecuteSqlAsync` |
|---|---|---|---|
| QuickER 版 Repository（SQL Server / SQLite） | 完全対応。After は各操作の直後に走る | 対応 | 対応 |
| EF Core 版 Repository（`GenerateEfCoreRepositories`） | 対応。Before をすべて走らせてから `SaveChanges` を流し、After は `SaveChanges` 後に一括で走る。再試行する実行戦略では、Before と After が試行の回数だけ走る。1 行も当たらなかった文のあとの `SaveChanges` の流し直しでは走り直さない | `NotSupportedException` | 対応 |
| インメモリ（`GenerateInMemoryRepositories`） | 対応（擬似トランザクション）。Before をすべて走らせてから書き込み、その後に After を操作の順にまとめて走らせる。QuickER 版 Repository のように行ごとに並ばない | ストアへ書く | `NotSupportedException` |
| リモート（`--generate-remote-services`） | サーバー側の DI に登録したフックが発火する | サーバー側の実体実装に準じる | サーバー側の実体実装に準じる |

インメモリには実トランザクションはありませんが、copy-on-write で保存単位を all-or-nothing にします。
全書き込みをステージングし、最後のフェーズが成功したときだけ一括公開するため、失敗した保存の書き込み（After が書いた blob を含む）は一度も見えず、失敗の巻き添えで並行書き込みが消えることもありません。

リモートでは、Before でサーバーがスキップした行は保存応答に載って戻るため、クライアント側の `RowState` も据え置かれます（その行は未保存のまま残り、次回の保存で再試行されます）。
直結と同じ挙動です。
サーバーが保存した行に Before フックが入れた値も戻ります。

## 生 SQL の逃げ道

式木で表現できないクエリは、いつでも生 SQL に落とせます（パラメータは匿名オブジェクト）。

```csharp
// 厳密全列マップ（Entity へ復元）
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE balance >= @min", new { min = 1000m });

// 射影・単一値（エンティティ非依存の ISqlExecutor でも可）
var names = await executor.QueryProjectionBySqlAsync<string>("SELECT name FROM customers", null);
var total = await orders.ExecuteScalarSqlAsync<decimal>(
    "SELECT SUM(quantity * unit_price) FROM order_lines WHERE order_id = @id", new { id = 1000 });

// 更新系（影響行数を返す）
var affected = await customers.ExecuteSqlAsync("UPDATE customers SET balance = 0", null);
```

値がコレクション（`string` / `byte[]` を除く列挙可能なもの）のパラメータは、`IN` 用に展開されます。
SQL には `IN (@ids)` と括弧の中に書きます。
各要素が `@ids0, @ids1, ...` として束縛され、SQL 中の `@ids` もそれに合わせて書き換えられます。
その名前がほかのパラメータ・SQL に書いた変数（`DECLARE @ids0` など）・ほかのコレクションの展開ですでに使われているときは、要素の名前を `@ids_0, @ids_1, ...` にします（重ならなくなるまで `_` を足します）。
名前は大文字小文字を区別せずに比べます。

```csharp
var rows = await customers.QueryBySqlAsync(
    "SELECT * FROM customers WHERE customer_id IN (@ids)", new { ids = new[] { 1, 2, 3 } });
```

展開について、2 点だけ注意があります。

- **空コレクションは `(NULL)` へ展開されます。**
  `IN` なら「何にも一致しない」で正しいのですが、`NOT IN (@ids)` は罠です。
  `x NOT IN (NULL)` は全行 UNKNOWN になるため、どの行も一致しません。
  「除外リストが空」の意味とは正反対です。
  空になり得るなら、SQL 自体を分岐してください。
- **書き換えはテキスト置換です。**
  コマンドテキスト中の `@name` を、文字列リテラルやコメントの中も含めて置換します。
  それらの中にパラメータ名そのものを書かないでください。
  置換はパラメータ名の全体だけを 1 回で行うので、書き込んだ名前をもう一度置換することはありません。
  先頭が同じだけの名前（`@idsSuffix` / `@ids0` / どの文字体系の文字が続く名前も）や、末尾が同じだけのシステム変数（`@@ids`）は置換されません。

**値はその値の型で束縛します。**
生 SQL には列の情報が無いので、値（コレクションの各要素も）を値の型で束縛します。
SQL Server では、`DateTime` を `datetime2` で、`sbyte` と符号なし整数を `bigint`（`bigint` の範囲の外は `decimal`）で束縛します。
SqlClient に任せると、`DateTime` を 1/300 秒へ丸め、符号なしの型は受け付けないためです。
`datetime` の列と `datetime2` のパラメータは `datetime2` の精度で比べるので、`datetime` の列から読み戻した値（`23:59:59.997` など）が保存した値と等しくならないことがあります。
列の精度で比べるには、`at = CAST(@at AS datetime)` のように SQL の中でパラメータを変換してください。

**SQLite の実行器は複数の文を 1 つのトランザクションで流せます。**
`ISqlBatchExecutor` も実装していて、`ExecuteSqlBatchAsync(statements)` が固定の文を、1 つの接続の 1 つのトランザクションで順に流します。
全部の文が効くか、どれも効かないかのどちらかで、トランザクションを開いたまま接続がプールへ戻ることはありません。
`BEGIN` と `COMMIT` を `ExecuteSqlAsync` に渡す形の代わりに使ってください。
その形で文が失敗すると、トランザクションとロックがプールの接続に残り、ほかの接続の書き込みが「database is locked」で失敗します。
文はパラメータを取らないので、値を連結して文を組み立てないでください。

## 重複の事前チェック（CheckUniquenessAsync）

テーブルの UNIQUE 制約は、生成される Entity クラスへ `[UniqueConstraint("PropA", "PropB", Name = "UQ_...")]` として刻まれます（`[DbTableMeta]` / `[DbColumnMeta]` と並びます）。
これらと同じく「DB 定義の自己記述」のための定義メタであり、以下のチェックはこの属性を読みません。
いずれも生成コードそのものだからです。
唯一の実行時の読み手は後ろに DB を持たないインメモリのストアで、この宣言から UNIQUE 制約を強制します。
属性型が出力されるのは、刻む制約が 1 つでもあるときと、インメモリ Repository を生成するときです。
C# リバースはこの属性を読み戻すため、UNIQUE 制約は往復します（[インポートとエクスポート](import-export.ja.md)を参照）。

Repository 契約には図の UNIQUE 制約に基づく一括チェックが常に含まれます。
宣言は共通面 `IRemoteRepository<TEntity, TKey>` に 1 つだけあり、`I{Entity}Repository`（および `I{Entity}RemoteRepository`）は継承で受け取ります（テーブルに制約が 1 件も無くても同じです）。

```csharp
Task<IReadOnlyList<UniquenessViolation>> CheckUniquenessAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

テーブルの各 UNIQUE 制約について、「このエンティティと同じ主キーの行を除外して、同じ値の組を持つ行が既に存在するか」を照合します。
同一主キーの行を除くため、挿入前でも更新前でも同じ呼び方で正しく動きます。
主キーが null を取り得る型（値オブジェクト・`string`）で未設定のとき（新規行の通常状態）は、除外条件そのものを付けないため、本当に全行が照合対象になります。
構成列の値に `null` を含む組は、保存先の DB の UNIQUE 制約の規則で照合します。

| 実装先 | 構成列に `null` を含む組 |
|---|---|
| SQL Server の QuickER 版 Repository | SQL Server の UNIQUE 制約と同じく NULL を値として比べる。同じ構成列に NULL を持ち、ほかの構成列が等しい行は重複と報告し、このエンティティと同じく構成列がすべて NULL の行も重複と報告する |
| SQLite の QuickER 版 Repository・EF Core・インメモリ | 照合から外す（SQLite をはじめ多くの DB は NULL の行を何行でも受け付ける）。EF Core は SQL Server でも外すので、EF Core では SQL Server が断る 2 行目の NULL を事前チェックが報告しない |

図には一意制約を書き、DB 側ではそれを絞り込み付きの一意の索引（`WHERE col IS NOT NULL`）で作っている構成では、DB は NULL を何行でも受け付けるのに、SQL Server の QuickER 版 Repository は 2 行目の NULL を重複と報告します。
DB 取込は真の UNIQUE 制約だけを読むので、取込がこの図を作ることはありません。

> **注意**：結果は助言です。
> 最終的な保証は DB 自身の UNIQUE 制約で、チェックと保存の間に他プロセスが挿入すれば保存はやはり失敗します（TOCTOU）。
> チェックは親切なメッセージを出すために使い、保存時の例外処理は残してください。

実装は各バックエンドの Repository 基底が持ち、同じ式木クエリを走らせます（各方言の QuickER 版 Repository・EF Core・インメモリ）。
そのため、どのバックエンドでも同じ挙動になります。
生成される Repository が足すのは、制約テーブルと後述のフックへの橋渡しだけです。

```csharp
var violations = await orders.CheckUniquenessAsync(order);

foreach (var violation in violations)
{
    // ConstraintName = DDL 上の名前（図で未設定なら合成名 UQ_{テーブル}_{列連結}。ほかの制約が使っていれば番号つき）
    // PropertyNames  = 制約を構成するエンティティプロパティ名（宣言順）
    Console.WriteLine($"{violation.ConstraintName}: {string.Join(", ", violation.PropertyNames)}");
}
```

### ユーザー定義チェック

図では表せないルール（条件付きの一意性・テーブル横断の規則）は、各 Repository 実装に生成される省略可能な partial メソッドで足せます。
未実装の間は呼び出しごと消えるため、コストはゼロです。

```csharp
public sealed partial class OrderRepository
{
    partial void CollectCustomUniquenessChecks(ref List<UniquenessCheck<OrderEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await SomeLookupAsync(entity, cancellationToken)
                ? new UniquenessViolation("UQ_custom_rule", [nameof(OrderEntity.Code)], "このコードは予約済みです。")
                : null);
}
```

生成分のチェックが先に走り、続いて収集されたデリゲートが登録順に走ります。
null 以外の結果はすべて戻り値のリストへ合流します。
リモートサービス構成では、チェック全体（フック込み）がサーバー側の Repository で走ります（HTTP クライアントは呼び出しを転送するだけです）。

### EditModel: コレクション内の重複

UNIQUE 制約を持つテーブルの EditModel は、その制約を生成コードでも宣言します（`EditModelUniquenessConstraint`＝制約名・構成プロパティ名・値のコンパイル済みアクセサの `static readonly` テーブルを `UniquenessConstraints` プロパティで公開）。
`EditModelCollection<T>.Validate()` はこのテーブルを読み、要素どうしで重複した値を検出して、重複したグループの全要素の構成列バインディングプロパティへエラーを登録します（必須検証と同じくリフレクションは使いません）。
値の組に `null` を含む場合はスキップし、削除対象（`RowState.Removed`）は比較から外します（DB 照合と同じ規則）。

`EditModelCollection<T>` ではないルートの一覧には、同じヘルパを直接呼べます。

```csharp
var valid = EditModelUniquenessValidator.Validate(models);
```

既定では値を序数で比べます（CLR の値の構造の等価）。
そのため、DB の照合順序が大文字小文字を区別せず保存で 2 行目を断る場合でも、ここでは `ABC` と `abc` を重複としません。
すべての制約の比べ方を変えるには、起動時に `EditModelUniquenessValidator.ValueComparer` を 1 回設定します。
制約ごと・列ごとに比較子を選ぶには、EditModel の partial クラスで `GetUniquenessValueComparer` を上書きします。
`EditModelUniquenessValueComparer.ForStrings` は、文字列（値オブジェクトの中身の文字列を含む）を渡した文字列の比較子で比べ、それ以外の値は今までどおり比べる比較子を作ります。

```csharp
// すべての EditModel：文字列を大文字小文字の区別なしに比べる
EditModelUniquenessValidator.ValueComparer =
    EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase);

// 1 つの EditModel：コードの列は大文字小文字を区別し、名前の列は区別しない
public sealed partial class ProductEditModel
{
    protected override IEqualityComparer<object?>? GetUniquenessValueComparer(
        EditModelUniquenessConstraint constraint,
        int memberIndex
    ) =>
        constraint.PropertyNames[memberIndex] == nameof(Name)
            ? EditModelUniquenessValueComparer.ForStrings(StringComparer.OrdinalIgnoreCase)
            : null;   // null：既定の構造の等価
}
```

比較子は各列の確定値をそのまま受け取ります（値オブジェクトの列なら値オブジェクトそのもの。`null` は渡りません）。
比較子の `GetHashCode` は `Equals` とそろえてください。
照合順序をそのまま再現できる比較子はありません。
たとえば SQL Server は比べるときに末尾の空白を無視し、カルチャを考慮する比較子もほかの細部で食い違います。
最終的な判定は DB 照合と UNIQUE 制約が持ちます。
比較子が効くのはこのチェックだけです。
インメモリのリポジトリの `CheckUniquenessAsync` と保存時の一意制約は、序数のまま比べます。

親の検証でも、コレクション内の重複まで走ります。
`parent.Validate(includeChildren: true)` は登録済みの子コレクションの検証を `EditModelCollection<T>.Validate()` へ委譲するため、要素個別の検証だけでなく兄弟どうしの重複検出も 1 回の呼び出しに含まれます。
`parent.CollectErrors()` は、重複エラーも `Orders[i]` のパス付きで返します。
Mapper のロードで丸ごと差し替わった子コレクションも対象です（カスケード登録は登録時のインスタンスを捕捉せず、毎回アクセサ経由で現在のコレクションを解決します）。

重複エラーは入力エラー（必須・変換・値オブジェクト・`OnValidate`）とは別のストアで保持します。
一方の登録・クリアがもう一方に触れないため、同じプロパティに変換エラーと重複エラーが同時に立ち、`GetErrors` は両方を返します。
とくに、重複を解消して再検証しても、同じ欄に残っている「変換できません」のエラーは消えません。
変換エラーはバインディングのセッターからしか再生成されないため、ここで消すと不正な入力が画面に残ったまま `Validate` が成功を返してしまうからです。
`HasErrors` は両ストアを合わせて判定します。

エラーは登録したチェックの持ち物で、各チェックは自分が付けたものだけを付け外しします。
1 つのプロパティは入力エラーの枠をチェックごとに持つ（変換・必須・`OnValidate`）ので、1 つを取り下げても他の枠は消えません。

- **バインディングのセッター**が変換エラー・値オブジェクトエラーを持ちます（`SetConversionError`）。
  再生成できるのはセッターだけなので、他のチェックは消しません。
  変換できた入力はセッターのエラーを取り下げ、確定値が null でなければ必須チェックのエラーも取り下げます（その所見は列の値だけで決まるからです）。
  `OnValidate` のフックが付けたエラーは、フックが次に走るまで残ります（フックの条件は複数の列にまたがることがあるためです）。
  空欄は変換エラーにしません。
  確定値を null にして自分のエラーを取り下げ、null を許すかは必須チェックが決めます。
  この規則は値オブジェクトの有無にも列の型（数値・日時・bool・バイナリ・文字列）にも依らず、NULL 許容列は空欄入力で NULL へ戻せます。
  新しい行の空の値も同じに読みます。
  Mapper が `Added` の Entity を読み込むとき、値オブジェクトでない列の空文字列と空のバイト配列は null になります。
  そのため、何も入力していない新しい行は、Entity の初期値の空の値で保存されずに必須チェックで止まり、空欄のままの新しい行どうしは重複と報告されません。
  `OnEntityCreated` のフックが入れた空文字列も、NULL 許容の列を含めて同じに読み、NULL で保存します。
  保存済みの行の空の値はそのまま読みます。
  除外した無制限バイナリ列は空配列のまま残します。
  新しい行を空のまま挿入し、後から Stream で書けるようにするためです。
- **必須チェック**（生成される `ValidateSelf`）は、自分の枠に未入力エラーを付けます。
  そのプロパティに変換エラーもある間は、未入力エラーを報告しません（変換できない文字列が入っている欄を「必須です」で塗り潰しません）。
  値が入れば自分のエラーを消します（バインディング経由ではなく確定値へ直接代入した場合も同じ）。
- **2 つの重複チェック**は、1 つのプロパティ上にそれぞれ専用のスロットを持ちます（`DuplicateErrorSource`＝コレクション要素どうしの検証は `Siblings`、DB の既存行との照合は `Database`）。
  互いのスロットを上書きもクリアもしないため、兄弟間でも DB でも重複している値は 2 つの所見をそのまま報告し、各所見はそれを見つけたチェックが報告しなくなった時点で消えます。
  保存前にグラフ全体を `Validate` しても、直前の DB 照合の結果が消えることはありません（逆も同様）。
- **確定値を編集すると、その EditModel の `Database` 側の所見は取り下げられます。**
  照合したのは編集前の値だからです。
  複合制約は構成列すべての組で判定しているため、1 列でも変われば同じモデルの DB 由来の所見はすべて対象です。
  `Siblings` 側は次の検証が判断するので、そのまま残ります。
- **`OnValidate`** が登録したエラーはフックの持ち物で、専用の枠に入ります。
  `SetValidationError(name, message)` で付け、条件が解消したら `ClearValidationError(name)`（または null の文言）で消してください。
  どちらも同じプロパティの変換エラーと未入力エラーには触らず、生成のチェックはどれもフックのエラーを消しません。

1 つのプロパティに複数のエラーがあるとき、`GetErrors` と `CollectErrors` は、変換エラー、未入力エラー、フックのエラー、重複エラーの順に返します。
`ErrorsChanged` は文言が実際に変わったときだけ上げるので、同じ文言を付け直しても欄は描き直されません。

`RevertInput()` は、入力文字列を作り直して入力エラーの枠（変換・必須・`OnValidate`）をすべて消すだけです。
Mapper のロードはさらに両方の重複エラーも消します（判定の対象だった値そのものが入れ替わるためです）。

### EditModel: DB との照合

EditModel と Repository 契約の両方を生成する構成では、各 EditModel に糖衣メソッドも生成されます。

```csharp
// 引数の型はリモート契約を生成する構成なら I{Entity}RemoteRepository、そうでなければ I{Entity}Repository
if (await editModel.ValidateUniquenessAsync(repository) != UniquenessCheckResult.Unique)
{
    // Duplicate：エラーはバインディングプロパティへ登録済み（INotifyDataErrorInfo により UI へ表示される）
    // NotConfirmed：照会の途中で値が変わった。最後の編集のあとで照合をやり直す
}
```

結果は 3 つの値のどれかです。
`Unique` は、値を照合して、どの制約にも違反しないことを確かめたという意味です。
`Duplicate` は、違反を見つけてエラーとして登録したという意味です。
`NotConfirmed` は、値を確かめられなかったので何も登録しなかったという意味です（後述）。
保存は `Unique` のときだけにしてください。

EditModel の確定値から Entity を組み立てて `CheckUniquenessAsync` を呼び、各違反の `PropertyNames` をバインディングプロパティ名へ写します。
Entity へは確定値をすべて写すので、ユーザー定義チェックは制約の列だけでなく行全体を読めます。
Entity が空にできない未入力のプロパティは、Entity へ値を運べません。
値型は CLR の既定値に、NULL を許さない文字列・バイナリの列は初期値の空の値になるためです。
EditModel に載らない列（配列列・`inet` の列）も同じです。
そのプロパティを名指しする違反は捨てるため、その列を含む制約は照合されず、ほかの制約は照合されます。
構成列を持たない違反（および EditModel に無いプロパティ名の違反）は、空のプロパティ名で登録されるモデルレベルエラーになり、`GetErrors(null)` で取得できます。
呼び出しの先頭で前回の重複エラーを消すため、再検証で古いエラーが残ることはありません（消すのは自分が付けた分だけなので、要素どうしの検証が報告したエラーは残ります）。
削除マークされた EditModel は、他の検証と同じく照会せずに `Unique` を返します。
照会の途中で確定値を編集したり、EditModel を読み込み直したり、別の照合を始めたりしたときは、何も登録せずに `NotConfirmed` を返します。
照会で見つかったのは EditModel がもう持っていない値についての結果で、今の値が一意だとは確かめられていないためです。
最後の編集のあとで照合をやり直してください。

エラーの登録は `await` の後、つまり呼び出し元のスレッドではなくスレッドプール上で行われ、`ErrorsChanged` も同じスレッドで発火します。
WPF のバインディングエンジンは通知を UI スレッドへ自動でマーシャルするため通常は何もする必要がありませんが、UI の状態を直接更新する購読者は呼び出し側でマーシャルしてください。

メッセージは `EditModelMessages.DuplicateValue`（構成列のプロパティ名と表示名を宣言順で受け取る `static Func`）が既定です。
特定の制約だけ差し替えるときは、プロパティ名の側で分岐してください。
ユーザー定義チェックが `UniquenessViolation.Message` を返した場合は、そちらが優先されます。

### EditModel: コレクション全体を DB と照合する

こうした EditModel の `EditModelCollection<T>` は、全部の行を 1 回の呼び出しで照合できます。

```csharp
var result = await order.Lines.ValidateUniquenessAsync(lineRepository);
```

照合するのは、呼び出しの始めにコレクションにあり、削除マークの無い行です。
行ごとにその行の `ValidateUniquenessAsync` を 1 つずつ順に呼ぶので、見つかった違反は前述のとおりその行に登録されます。
結果は、最後の行の後のコレクションを読んで決めます。
コレクションに残っていて削除マークの無い行が、登録した重複を持ったままなら `Duplicate` です。
そうでなく、そうした行のどれかが確かめられていなければ `NotConfirmed` です。
確かめられていない行とは、照合が `NotConfirmed` を返した行、照合の後に編集した行、照合の途中で足したか削除マークを外したために照合していない行です。
どちらでもなければ `Unique` です。
Repository の取り消しと例外はそのまま投げ、それより前に照合した行は登録した結果を持ったままです。

照合の相手は保存先の行だけで、照会は行ごとに 1 回です。
行どうしの重複は[コレクション内の重複](#editmodel-コレクション内の重複)の検証が受け持つので、保存の前に両方を流してください。

> **注意**：呼び出しは `await` してください。
> 行の間で呼び出し元の文脈へ戻るので、UI のスレッドで結果を同期で待つ（`.Result`・`.Wait()`）と、そのスレッドが止まったまま戻りません。

EditModel の `ValidateUniquenessAsync` と参照のチェック（[EditModel からのチェック](#editmodel-からのチェック)を参照）は `IEditModelRepositoryChecks<TRepository>` に宣言されており、Repository を持つ生成の EditModel はどれもこれを実装します。
そのため、いくつかのテーブルの EditModel を持つ呼び出し側は、具体的な型を知らずに両方を呼べます。

### 既存 API で書ける近隣の事前チェック

生成による支援があるのは重複と参照の事前チェックです（参照は[参照の事前チェック](#参照の事前チェックcheckreferencesasync)を参照）。
隣接する検証は既存 API の 1 行で書けます。

```csharp
// 主キーが既に使われているか（挿入前）
var taken = await orders.GetByIdAsync(order.OrderId) is not null;

// 外部キーの参照先が存在するか（子の保存前）
var parentExists = await customers.GetByIdAsync(order.CustomerId) is not null;
```

重複チェックと同じく、これらも助言です。
最終的な権威は DB 自身の制約にあります。

## 参照の事前チェック（CheckReferencesAsync）

Repository 契約には、子の行がまだエンティティの値を使っているか（その行を削除するときに突き当たること）を確かめるチェックも含まれます。
宣言は共通面の `CheckUniquenessAsync` の隣にあり、`I{Entity}Repository`（および `I{Entity}RemoteRepository`）は継承で受け取ります（テーブルを参照する外部キーが 1 本も無くても同じです）。

```csharp
Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(
    TEntity entity, CancellationToken cancellationToken = default);
```

引数はキーでなくエンティティです。
外部キーは主キーでない一意な列を参照でき、複合の外部キーは複数の列を参照するからです。
キーしか持たない呼び出し側は、先に `GetByIdAsync` で行を読みます。
値は渡したエンティティから取るので、保存していないエンティティもその値で確かめます。

このテーブルを親とする外部キーごとに、エンティティの値を持つ子の行があるかを照会します。
そのような行がある外部キーごとに `ForeignKeyReference` を 1 つ、図の並びで返し、どこからも参照されていなければ空のリストを返します。

| 場合 | 規則 |
|---|---|
| ON DELETE の動作 | 動作に依らずすべての外部キーを確かめる。`OnDelete` は図が宣言した動作（`NoAction`・`Cascade`・`SetNull`・`SetDefault`）を、方言が表せる値へ畳まずにそのまま返す |
| 複合の外部キー | すべての列ペアでエンティティの値を持つ子の行だけを数える |
| NULL を持つ子の列 | その子の行は何も参照していないので数えない |
| null を含む参照される値 | null を含む値の組を参照できる子の行は無いので、その外部キーを照会しない |
| 自己参照の外部キー | エンティティ自身の行は数えない（行を削除すれば自分への参照も一緒に消える）。主キーが未設定の新しい行は何も除外しない |

値の比べ方は保存先が決め、`CheckUniquenessAsync` と同じです。
QuickER 版 Repository と EF Core は DB の `=`（照合順序・SQL Server の末尾の空白の無視）で比べ、インメモリは序数で比べます。

```csharp
var references = await customers.CheckReferencesAsync(customer);

foreach (var reference in references)
{
    // ConstraintName     = 外部キーの DDL 上の名前（DB に名前の無い外部キーは null）
    // ChildTableName     = 参照している行を持つ子のテーブル
    // ChildPropertyNames = 子の外部キーのプロパティ、PropertyNames = このエンティティの参照される側のプロパティ（列ペアの順）
    // OnDelete           = 図が宣言した ON DELETE の動作
    Console.WriteLine($"{reference.ChildTableName} ({reference.ConstraintName}): {reference.OnDelete}");
}
```

`ConstraintName` は DDL が外部キーに付ける名前で、図で未設定なら既定名です。
DB に名前の無い外部キーでは null になるので、その参照は `ChildTableName` と `ChildPropertyNames` で見分けます。

> **注意**：結果は助言です。
> 最終的な保証は DB 自身の外部キーで、チェックと削除の間に子の行が挿入されれば削除はやはり失敗します（TOCTOU）。
> 保存時の例外処理は残してください。

参照があっても、削除が失敗するとは限りません。
DB が削除を断るのは `NoAction` のときだけです。
`Cascade` なら子の行も一緒に削除し、`SetNull`・`SetDefault` なら子の外部キーの列を書き換えます。
論理の外部キーは DB に参照アクションを持ちません。`OnDelete` は図で宣言した参照アクションを返しますが、削除はそのまま通り、子の行は値を持ったまま残ります。
`OnDelete` を見て、削除を断るか、利用者に確かめるか、そのまま通すかを決めます。

保存はこのチェックを流しません。
`DeleteAsync` も、削除の印を付けた行のグラフ保存も呼びません。
DB の外部キーが受け付けられない削除をすでに断り、チェックを流すと削除する行ごとに外部キーの数だけ照会が増えるためです。
`DeleteAsync` の前か、`MarkRemoved()` で印を付けて `SaveAsync` を呼ぶ前に、自分で呼びます。

実装は各バックエンドの Repository 基底が持ち、子のテーブルごとに同じ式木クエリを走らせます（各方言の QuickER 版 Repository・EF Core・インメモリ）。
生成される Repository が足すのは、外部キーのテーブルと後述のフックへの橋渡しだけです。
リモートサービスでは、チェック全体をサーバー側の Repository が実行し、HTTP クライアントは呼び出しを転送するだけです。

### EditModel からのチェック

EditModel も生成する構成では、各 EditModel と、そのコレクションにも同じチェックが生成されます。

```csharp
// 1 行を削除する前
var references = await customerModel.CheckReferencesAsync(customerRepository);

// 削除を含むコレクションを保存する前：参照のあった行ごとに 1 件
foreach (var entry in await customerModels.CheckReferencesAsync(customerRepository))
{
    Console.WriteLine($"{entry.Model.BindingName}: {entry.References.Count} reference(s)");
}
```

EditModel は、確定値でなく保存先の行の値で Entity を組みます。
この行を参照する行が持つのは保存先の値で、キーや、外部キーが参照する代替キーの編集は、まだ保存先に届いていないためです。
EditModel が持つ列はすべて写すので、ユーザー定義の参照チェックは保存先の行全体を読めます。

保存先の行の値を覚えるのは 3 つの時点で、どれも EditModel が保存先と同じ値を持つときです：Mapper の読み込み・Mapper の `AcceptSaved` の読み戻し・`AcceptChanges()`。
行の削除を保存したときと、EditModel がもう一度挿入する行になったときに忘れます。
EditModel は読み込んだ行の値を確定値とは別に 1 行 1 配列で持つので、読み込んだコレクションは行ごとに配列を 1 つ余分に持ちます。

| EditModel | 結果 |
|---|---|
| 読み込んだ行（保存して受け入れた行を含む） | 保存先の行への参照（Repository が返したとおり） |
| 読み込んで削除マークを付けた行 | 通常どおり照会する。削除を保存する前に参照が問題になるのはこの行のため |
| 新しい行・`new` で作って読み込んでいない行・削除を保存した行 | 照会せずに空のリスト。保存先に無い行を参照する行は無いため |

エラーとしては何も登録しないので、参照をどう扱うかは呼び出し側で決めます。
照会の例外と取り消しはそのまま伝わります。

コレクションの `CheckReferencesAsync` は、保存が削除する行を照会します。
対象は、コレクションに残っている削除マークの行（コレクションの並び）と、`Remove` で外して抱えている行（`RemovedItems`・外した順）で、この順に照会します。
参照のあった行ごとに `EditModelReferences<T>`（EditModel とその参照）を返し、Repository が例外を投げたときは途中までの結果を返しません。
削除マークの無い行は照会しません。その行のチェックを 1 行ずつ呼んでください。
コレクションの一意性の照合と同じく行の間で呼び出し元の文脈へ戻るので、UI のスレッドで結果を同期で待たずに `await` してください。

結果は助言で、最終的な保証は DB 自身の外部キーです。

### ユーザー定義の参照チェック

図が宣言しない参照（別の DB のテーブル・複数のテーブルにまたがる規則）は、各 Repository 実装に生成される省略可能な partial メソッドで足せます。
未実装の間は呼び出しごと消えるため、コストはゼロです。

```csharp
public sealed partial class CustomerRepository
{
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<CustomerEntity>>? checks) =>
        (checks ??= []).Add(static async (entity, cancellationToken) =>
            await HasInvoicesAsync(entity, cancellationToken)
                ? new ForeignKeyReference(
                    null, "invoices", [], [nameof(CustomerEntity.CustomerId)],
                    Message: "この顧客には請求書があります。")
                : null);
}
```

図の外部キーを先に確かめ、続いて収集されたデリゲートを登録順に走らせます。
null 以外の結果は、図の参照の後ろに戻り値のリストへ合流します。
ユーザー定義チェックが返す参照は、チェックが設定しない限り `OnDelete` が null なので、null の `OnDelete` で図の外部キーと見分けられます。

### 数えない外部キー

確かめる外部キーを持たないリレーションは、このチェックも確かめません（多対多・列ペアが無い・列が図に無い）。
論理のリレーションは確かめます。DB が外部キーを持たなくても、子の行は行の値を使っているためです。グラフ保存の対象にしないリレーションも確かめます。
さらに生成は、実装先どうしで同じ答えを出せない 2 種類の外部キーを外し、それぞれを名指しする警告を出します。

- 子のテーブルの主キーが 1 列でない（複合・主キーなし）。QuickER 版 Repository とインメモリのストアは、主キーが 1 列の行しか扱えません。
- 子の列と参照される列の C# の型が違う列ペアがある。比べるのに型の変換が要り、変換が列の側に乗ると翻訳器が断り、値を縮める変換は別の行に当たりうるためです。

必要なら、その参照は `CollectCustomReferenceChecks` で足します。

## EF Core モード（GenerateEfCoreRepositories）

既存 Entity をそのまま EF Core に載せる `QuickErDbContext` と、同一 Repository インターフェイスの EF Core 版実装を生成します。
方言は構成の `Use*` で選び、コンテキストが列の型を宣言するのは、プロバイダの既定の対応では書けない列だけです（下の「列と型の構成」を参照）。
マイグレーションは範囲外で、スキーマ作成は DDL 生成の責務です（EF Core は既存スキーマへの接続専用）。

```csharp
// DI 登録 1 行の差し替えで QuickER 版 Repository と交換できる
services.AddGeneratedEfCoreRepositories(options => options.UseSqlServer(connectionString));
// SQLite / PostgreSQL / MySQL / Oracle は対応する EF Core プロバイダの Use* を指定する
```

**保存**

- 保存は `RowState` を EF Core の状態へ変換する切断グラフ保存です。
  QuickER 版 Repository と同じく、根からカスケードで辿れるエンティティだけを登録します。
  親への逆参照（`line.Order` など）は辿らないので、`Include` で一緒に読んだ親は書き込みも削除もされません。
  QuickER 版 Repository と同じく、保存はエンティティのナビゲーションを変えません。
  変えるのは、削除した子を、残した親のカスケードのコレクションから外すことだけです。
  EF Core は追跡したエンティティの参照とコレクションを書き換える（fix-up）ので、保存は成功しても失敗しても、それを元に戻します（保存の途中で Save フックが変えたナビゲーションも戻ります）。
  一括挿入もナビゲーションに触れず、各行が持つ外部キーのとおりに書きます（[QuickER 版 Repository](#quicker-版-repository) の `BulkInsertAsync` の契約）。
  同じ行を持つ 2 つのナビゲーションを Include すると、両方のコレクションに同じインスタンスが入ります。
  その行を変更して保存すると断られるので、先に片方のコレクションから外してください（[グラフ保存](#グラフ保存親子まとめて-1-回で保存)）
- 生成する `DbContext` は `ON DELETE CASCADE` 以外のリレーションの削除の振る舞いを `ClientNoAction` にします。
  EF Core は消す親の追跡中の子に触れず、親の `DELETE` だけを送るので、結果は QuickER 版 Repository と同じく DB の参照アクションが決めます。
  `NO ACTION` は削除を断り、`SET NULL` と `SET DEFAULT` は DB の中で子を変えます
- 楽観排他もパリティです。
  `ConcurrencyMode` でポリシーを選び、EF Core の `DbUpdateConcurrencyException` を `SaveConflictException` へ変換し、更新後の並行性トークンをエンティティへ残します（[rowversion による楽観排他](#rowversion-による楽観排他)）。
  1 回の保存に、単独でも競合になる行が複数あるとき（他者が削除した行と、版が進んだ行など）、`SaveConflictException` がどの行を名指しするかは文を流す順で決まります。
  QuickER 版 Repository はグラフ保存の順に流し、EF Core は 1 回の `SaveChanges` の文の順を自分で決めるので、名指しする行が違うことがあります。
  どちらでも保存は全体が巻き戻ります
- キー以外の列がすべて DB の作る列（行バージョン・計算列・採番列）の表の行には、EF Core は `UPDATE` を送りません（キーだけの表や、キーと行バージョンだけの表）。
  リポジトリはこうした行を、QuickER 版 Repository と同じく自分で書きます（主キーを自分自身へ代入するか、変わった代替キーを書きます）。
  書くのは `SaveChanges` の前で、保存と同じトランザクションの中です。
  そのため、消えた行と古い行バージョンはほかの行と同じく報告され、DB が作った版はコミットの後にエンティティへ届き、その行はグラフ保存が返す行の数に入ります
- rowversion 列の無い表で、更新が 1 行も当たらないとき（トリガーや行レベルセキュリティが文を捨てたとき）は、QuickER 版 Repository と同じく行が無いものとして報告します。
  `UpdateAsync` は `false` を返し、グラフ保存は `SaveConflictException`（`NotFound`）で失敗します。
  保存先の値を取り込んで（`ForceOverwrite`）もまだ当たらない行は、最大 10 回まで試み、それでも当たらなければ `SaveConflictException` で失敗します。
  上限は行ごとで、行がまだあると分かった後にだけ数えます。
  解決の要る行が多い保存も最後まで進み、行が消えていれば何回目でも行が無いものとして報告します
- 図の一意制約は生成する `DbContext` で一意インデックス（`HasIndex(...).IsUnique()`）として宣言します。
  EF Core は 1 回の `SaveChanges` の中で文の順を自分で決め、このインデックスを見て、一意な値を手放す削除を、その値を取る更新・挿入より先に流します。
  DB には何も作りません。
  スキーマは DDL 生成が作り、Migrations と `EnsureCreated` は使いません
- 行を削除するグラフ保存は `SaveChanges` の前ごとに、同じトランザクションの中で、更新する行の保存先の外部キーを読みます。
  これで EF Core は保存で削除する親から移した行を知り、その行を削除より先に更新します。
  読まないと、コンテキストの外で組み立てたエンティティは、はじめから新しい親を指していたように見えます

**列と型の構成**

- 値オブジェクトの列にもほかの列と同じく長さと桁（`HasMaxLength` / `HasPrecision`）を構成します。
  そのため列に入る値は EF Core の既定（`nvarchar(max)`・`decimal(18,2)`）でなく列自身の型で送られ、`.Value` の条件も列自身の型へ CAST します
- Unicode でない文字列の列（SQL Server の `varchar`・`char`・`text`、Oracle の `VARCHAR2`・`CHAR`・`CLOB`）は、`IsUnicode(false)` で構成します。
  パラメータは Unicode でない文字列で送られ、DB は列を変換せずに比べられます。
  この構成は図の方言の型で決まるので、複数の DB で使う図は、文字列の列を Unicode（`nvarchar` など）にそろえてください
- SQL Server と Oracle では、生成する `QuickErDbContext` が、型を取る列の無い変換で EF Core が式を `decimal(38,19)`（Oracle では `NUMBER(38,19)`）へ変換するようにします。
  C# は整数を decimal と比べるとき decimal へ広げ（`x.Id > 1.5m`）、EF Core はそれを `CAST([id] AS decimal(…))` と書きます。
  EF Core の既定の `decimal(18,2)` では、整数部が 16 桁を超える `bigint` の値が CAST で桁あふれし、比べる値に依らずクエリ全体が桁あふれのエラー（SQL Server では算術オーバーフロー、Oracle では ORA-01438）で失敗します。
  `decimal(38,19)` は整数部の 19 桁にすべての `long` が入り、小数を 19 桁持てます。
  SQL Server では、それより桁の多い比べる値は値の型で送ります（後の `SqlServerQueryParameterInterceptor` の項目を参照）。
  プロパティの型は精度の指定の有無に依らず変わりません。
  列と比べるパラメータも、今までどおり列の型を取ります。
  射影や計算の中の同じ変換（`Select(x => x.Qty / 3m)`）も `decimal(38,19)` になるので、結果の小数の桁は EF Core の既定より多くなります。
  ほかのプロバイダは EF Core の既定のままです。
  このために生成するコンテキストは `ConfigureConventions` をオーバーライドします。
  自分の規約を足すときは、`QuickErDbContext` の別の部分に partial メソッド `ConfigureConventionsPartial(ModelConfigurationBuilder)` を実装してください
- SQLite では、整数と `decimal` の等値と IN（`x.Qty == 10m` や、`decimal` の値の `Contains`）を、EF Core が条件を翻訳する前に整数の比較へ書き換えます。
  EF Core の SQLite のプロバイダは `decimal` を文字列で持ち、こうした等値を文字列の比較（`CAST("qty" AS TEXT) = '10.0'`）で書くので、整数の値が一致しなくなるためです。
  書き換えは C# の条件の意味を保ちます。
  小数と `long` の範囲の外の値はどの行にも一致せず、`null` は `NULL` の行に一致します。
  対象は `Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）です。
  `Contains` は、EF Core が自分で IN にするもの（`Enumerable.Contains`・`MemoryExtensions.Contains` と、配列か `decimal` のコレクションの `Contains`）だけを書き換えます。
  自前の `Contains` を持つ利用者の型は、その `Contains` が答えるので書き換えず、EF Core が翻訳できずに断ります。
  順序比較と、`decimal` の列の比較は書き換えず、今までどおり EF Core が翻訳します
- SQL Server では、EF Core がパラメータに付けた型に入らない比べる値を、QuickER 版 Repository と同じく値の型で送ります（[クエリ](#クエリ式木--sql-変換)を参照）。
  EF Core はパラメータに比べる相手の列の型を付け、SqlClient は値をその型へ変換してから送ります。
  `decimal(10,2)` の列と比べる `1.234` は `1.23` になり、精度を超える値は `ArgumentException` になり、`money`・`smallmoney` の列は値を小数 4 桁へ丸めて範囲の外の値で `OverflowException` を出し、Unicode でない列と比べる ASCII の外の文字は `?` になります。
  `SqlServerQueryParameterInterceptor` は、こうした decimal のパラメータの精度とスケールを外し、こうした `money`・`smallmoney` の値を decimal で送り、こうした文字列を Unicode の文字列で送ります。
  列に入る値は列の型のままなので、SQL と列のインデックスの使われ方は変わりません。
  変えるのは LINQ のクエリと `ExecuteDelete` / `ExecuteUpdate` のコマンドだけです。
  `SaveChanges` は今までどおりに値を送るので、入らない値は列が変換したとおりに保存されます。
  `datetime`・`smalldatetime` の列と比べる、列が持てない値は、LINQ のクエリと `ExecuteDelete` の条件でだけ `datetime2` で送ります（`datetime` の列は [クエリ](#クエリ式木--sql-変換) のとおりに置き直します）。
  EF Core は `ExecuteDelete` のコマンドを `ExecuteUpdate` と同じように報告するので、インターセプターはコマンドの本文（`TagWith` のコメントの行の後の `DELETE`）で見分けます。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後にこのインターセプターを DbContext のオプションへ足します。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `SqlServerQueryParameterInterceptor.Instance` を足してください。
  ほかのプロバイダの接続には触れません
- SQL Server では、1 本のパラメータで送る値の並び（`EF.Parameter(list).Contains(x.Price)` と、`UseParameterizedCollectionMode` を構成したときのすべての並び）を、C# と同じに比べます。
  EF Core は値を 1 本の JSON のパラメータで送り、`OPENJSON` の `WITH` に列の型を書いて読むので、SQL Server は要素ごとに列の型へ変換します：列が持てない要素は丸められて別の行に当たるか変換で失敗し、`DateTimeKind.Local`・`DateTimeKind.Utc` の `DateTime` は、`datetime`・`smalldatetime` の列が読めない時差つきで書かれます。
  `SqlServerQueryParameterInterceptor` は、並びを含まれるかだけで読むとき（`Contains` とその否定）は列が持てない要素を JSON から外し（C# ではどの行にも当たりません）、`DateTime` の要素を時差を外して書き、Unicode でない列と比べる並びが ASCII の外の文字を持つときは同じ長さの Unicode の型（4,000 文字を超える型は `nvarchar(max)`）で読みます。
  並びの値を比べるか集計する形（`Any`・`All`・`Count`・`Max`、`Where` の後の `Contains`）は、そうした要素を外すと答えが変わるので、クエリと `ExecuteDeleteAsync` は並びと要素を名指しした `InvalidOperationException` を投げ、`ExecuteUpdate` の `WHERE` は EF Core のとおりに要素を送ります。
  そうした並びが `null` を含むと、EF Core は `OPENJSON` に列の型を書かず、SQL Server は要素を文字列から変換するので、`Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）を EF Core が翻訳する前に書き換えます：`null` を除いた値を送り、値に `null` があれば `x.Price == null` を足します（C# の条件の意味と同じ）。
  `QuickErDbContext` へ直接書いたクエリは書き換えず、`ExecuteUpdate` の `WHERE` は下の既知の割り切りのとおりです
- PostgreSQL では、`date` の列と比べる時刻つきの `DateTime` の時刻を落としません。
  EF Core はパラメータに列の型 `date` を付け、Npgsql は時刻を落としてから送るので、`x.Day < noon` はその日の行を落とし、`x.Day == noon` はその日の行に一致します。
  `PostgreSqlQueryParameterInterceptor` はこうした値を `timestamp` で送るので、PostgreSQL は C# と同じく日付を値の全体と比べます。
  0 時ちょうどの値は `date` の型のままです。
  `date` の列の `IN` のリスト（`dates.Contains(x.Day)`）がこうした値を含むときも、同じく timestamp の配列で送ります。
  SQL Server のインターセプターと同じく、変えるのは LINQ のクエリと `ExecuteDelete` / `ExecuteUpdate` のコマンドだけです（`ExecuteUpdate` が `date` の列へ書く値は日付で保存されます）。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後にこのインターセプターを DbContext のオプションへ足します。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `PostgreSqlQueryParameterInterceptor.Instance` を足してください。
  ほかのプロバイダの接続には触れません
- PostgreSQL では、`date`・`timestamp` の列と比べる `DateTimeKind.Utc`・`DateTimeKind.Local` の `DateTime` が C# と同じ答えになります（C# は 2 つの `DateTime` を tick で比べ、Kind を見ません）。
  Npgsql は `DateTimeKind.Utc` の `DateTime` を `timestamp` として送らないので、そのままでは比較が `ArgumentException` になります。
  `PostgreSqlQueryParameterInterceptor` は、こうした値とこうした `IN` のリストの要素を、同じ tick の `DateTimeKind.Unspecified` で送ります。
  `timestamp` の列について変えるのは、LINQ のクエリと `ExecuteDelete` のコマンドだけです（SQL Server と同じくコマンドの文で見分けます）。
  `UPDATE` の値は `SET` の値と `WHERE` の値を見分けられないので変えず、`QuickErDbContext` へ自分で書く `ExecuteUpdate` の `WHERE` の Utc の値は、書く値と同じく断られます。
  `timestamp with time zone` のパラメータには触れません
- PostgreSQL では、LINQ のクエリで `time` の列と比べる範囲の外の `TimeSpan`（負の値と 24 時間を超える値）を `interval` で送ります。
  EF Core はパラメータに列の型 `time` を付け、PostgreSQL はその型のこうした値を断ります。
  `PostgreSqlQueryParameterInterceptor` はその型を外し（こうした値を含む `IN` のリストも）、PostgreSQL は C# と同じく列を interval と比べます。
  範囲の中の値は `time` の型のままです。
  変えるのは LINQ のクエリのコマンドだけです：`ExecuteDelete` / `ExecuteUpdate` の条件は `time` の型のままで（[大文字小文字・空白・日付部品](#大文字小文字空白日付部品)の `time` の既知の割り切りを参照）、`SaveChanges` は値を `time` で書くので PostgreSQL が断ります
- PostgreSQL では、値に `null` を含む値オブジェクトの列の IN（`list` に `null` がある `list.Contains(x.Code)`）を、EF Core が条件を翻訳する前に書き換えます。
  Npgsql は値を 1 つの配列のパラメータで送り、要素ごとに値オブジェクトの変換を当てるので、`null` の要素で `NullReferenceException` になるためです。
  書き換えは `null` を除いた値を送り、値に `null` があれば `x.Code == null` を足します（C# の条件の意味と同じ）。
  対象は `Query()` の条件（名前付きクエリ・手書きの LINQ・`ExecuteDeleteAsync`）で、`QuickErDbContext` へ直接書いたクエリは書き換えません
- SQL Server の `money`・`smallmoney` の列と PostgreSQL の `money` の列は、`HasColumnType` で構成します。
  構成しないと、EF Core は `decimal` のプロパティに既定の型を付け、SQL Server は `money` の列へ `1.2345` を `1.23`（`decimal(18,2)`）で保存し、PostgreSQL はその列の条件を断ります（`operator does not exist: money = numeric`）。
  構成すると、SQL Server は列が持つ小数の 4 桁を保存し、PostgreSQL は列を `money` の値と比べます（[大文字小文字・空白・日付部品](#大文字小文字空白日付部品)の `money` の既知の割り切りを参照）
- SQL Server の `datetime`・`smalldatetime` の列は `HasColumnType` で構成します。
  構成しないと、EF Core は `DateTime` を `datetime2` で送り、サーバーが自分の規則で変換します。
  `smalldatetime` の列は 29.999 秒を切り下げて保存し、`datetime` の列は 9999-12-31 23:59:59.997 を超えて丸まる値をその最後の値で保存します。
  構成すると、SqlClient が QuickER 版 Repository のときと同じく値を変換します。
  `smalldatetime` の値は 29.999 秒から切り上げ、`datetime` の値は 1/300 秒へ丸め、丸めると型の範囲の外になる値は断ります
- EF Core の Npgsql のプロバイダが、プロパティの型の既定の対応では正しく書けない PostgreSQL の列は、`HasColumnType` で構成します（`date`・`timestamp`・`time`・`time with time zone`・`json`・`jsonb`・`xml` と、その配列の `date[]` など）。
  構成しないと、プロバイダは `DateTime` を `timestamp with time zone` として送って `DateTimeKind.Unspecified` の値を断り、`DateTimeOffset` も同じく送って UTC 以外のオフセットを断り、文字列を `text` として送って JSON・XML の列で PostgreSQL に断られます。
  `TimeSpan` は `interval` として送り、PostgreSQL は `time` の列の範囲の外の値を、日の部分を落としてエラーなしに保存します（`1.01:00:00` は `01:00:00`、`-01:00:00` は `23:00:00`）。
  構成すると、PostgreSQL はこうした値を断ります。
  `DateTimeKind.Utc` の `DateTime` は `timestamp` の列へ書けず（`SaveChanges` と `ExecuteUpdate` の `SET`）、`timestamptz` の列は UTC のオフセットだけを受け付けます（どちらも Npgsql の規則）。
  比べる値は変数で渡せば Kind に依らず C# と同じ答えになります（上の `DateTimeKind.Utc` の項目を参照）。
  ただし、定数で書いた Utc の `DateTime` を `timestamp` の列と比べると断られます：EF Core は定数と、行に依らないメソッド呼び出しの値を SQL のリテラルとして書き、Npgsql は Utc の値からそのリテラルを作れないので、値は変数で渡してください。
  `money` と SQL Server の `datetime`・`smalldatetime`（前の項目）を除き、ほかの列には列の型を構成しないので、どの方言でも同じ C# 型へ写る型だけの図は、方言に依らず同じコードを生成します。
- MySQL の写し方（`timestamp` を `DateTime`、`char(36)` を `Guid`。[DB 型と C# 型の対応](#db-型と-c-型の対応)を参照）は、ドライバが MySql.Data の MySql.EntityFrameworkCore で確かめました。
  Pomelo では確かめていません。
- 単一列の整数の主キー（ほかに EF Core が値を作れない単一列の主キー）は `ValueGeneratedNever()` で構成します。
  EF Core も、アプリが決めたキーを、`0` を含めて、QuickER 版 Repository と同じくそのまま送ります。
  構成しないと、EF Core は整数のキーを DB が値を作る列とみなし、`0` のキーを送りません。
  採番の列（IDENTITY）である主キーは EF Core の規約のままにし、DB が値を決めます。
  `Guid` の主キーも EF Core の規約のままです。
  EF Core はキーが `Guid.Empty` のとき値を作り、QuickER 版 Repository は `Guid.Empty` をそのまま書きます
- 参照先（親側）列が主キーでないリレーション（UNIQUE 列参照・複合主キーの一部参照）は `HasPrincipalKey` を明示して構成され、外部キーは QuickER 版 Repository と同じくその親列へ結合します（EF Core の既定のままだと主キーへ気づかないうちに結合されます）。
  EF Core は一意でない列を参照する外部キーを表せません（それ自体の一意制約を持たない複合主キーの 1 列など。MySQL だけが受け付けます）。
  `HasPrincipalKey` によって EF Core はその列を一意とみなし、同じ値の行を 2 つ追跡すると失敗します。
  生成はこうした外部キーを Warning で名指しします。
  参照先の列に一意制約を付けるか、主キーを参照してください
- EF Core はこうした参照先の列を代替キーとして扱い、自分の `UPDATE` では書かないので、変わった値はリポジトリが自分で書きます（QuickER 版 Repository と同じ）。
  代替キーを持つ表の更新する行ごとに、`UpdateAsync` とグラフ保存は、まず保存先のキーと行バージョンを読み（行ごとに問い合わせが 1 つ増えます）、変わった値を `SaveChanges` の前に、保存と同じトランザクションの中の文 1 つで書きます。
  書き方は行のほかの列と同じ規則に従います。
  `Optimistic` で行バージョンが古ければ書かずに保存が `SaveConflictException` で失敗し、`ForceOverwrite` ならそのまま書きます。
  ほかの行がまだ参照している値は DB が断り（`NO ACTION`）、保存は何も書きません。
  参照する行を同じ保存で別の行へ向け直す値も含みます（変わった値をその行より先に書くので、QuickER 版 Repository が通す保存を EF Core 版 Repository は断ります。[グラフ保存](#グラフ保存親子まとめて-1-回で保存)を参照）。
  Save フックの Before が入れた値も同じように書きます。
  こうした表の `UpdateAsync` はグラフ保存と同じく実行戦略の中のトランザクションで走ります。
  同じ保存で削除する行の代替キーの値を取る行は、QuickER 版 Repository と同じく削除の後に書きます。
  後回しの行（とその下の行）は、接続とトランザクションを共有する 2 つめの文脈が、キーを書いた後の 2 回目の `SaveChanges` で保存します。
  変わった代替キーを先に書くので、保存が挿入する行は、後ろに渡した更新する行が手放す代替キーを取れます（QuickER 版 Repository は手放す行を先に書いて通します。[グラフ保存](#グラフ保存親子まとめて-1-回で保存)を参照）。
  同じ理由で、どの実装先でも DB に断られる保存は、前に渡した行を他者が削除していても DB の断りを報告します（QuickER 版 Repository はその行の `SaveConflictException` を報告します）。
  ほかの一意な値は `SaveChanges` が並べます：前に渡した更新する行が手放す一意な値を取る更新する行は、そうした行が鎖になっていても手放す行の後に書き、2 行の値の入れ替えは QuickER 版 Repository と同じく DB が最初の更新で断ります（[グラフ保存](#グラフ保存親子まとめて-1-回で保存)を参照）。
  同じ理由で、QuickER 版 Repository が削除の前に書く行は、削除の後まで後回しにする行が手放す一意な値を取れます：EF Core 版 Repository はその保存を通し、QuickER 版 Repository は断ります（[グラフ保存](#グラフ保存親子まとめて-1-回で保存)を参照）。
  2 つめの文脈は保存の後に自分の接続を戻すので、プールの文脈は元のまま次の保存へ貸し出されます。
  `AddGeneratedEfCoreRepositories` は、利用者の構成の後で DbContext のオプションに `HeldBackConnectionInterceptor` を足します。
  2 つめの文脈が共有の接続へ切り替える間、EF Core が文脈自身の接続を破棄しないようにし、文脈には同じ接続を元の持ち主のまま戻します（パスワードを含む接続文字列・データソースの設定・`contextOwnsConnection: true` で渡した接続も、そのまま残ります）。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `HeldBackConnectionInterceptor.Instance` を足してください。
  ほかの文脈の破棄と、同じ文脈のほかの時点の破棄には触りません。

> **既知の割り切り**：`HeldBackConnectionInterceptor` が無いと、2 つめの文脈は、接続を切り替えた時点で EF Core が破棄したものを作り直して戻します。
> 接続文字列で構成した文脈には、その文脈が持っていた接続文字列を戻し（ファクトリが `SetConnectionString` で変えた値も含みます）、次に使うときに接続を作り直します。接続文字列が運ばない設定は失われます。
> オプションで渡した接続（`UseSqlServer(connection)`）はオプションのとおりの持ち主で戻し、ファクトリが実行時に `SetDbConnection` で付けた接続は持ち主でないものとして戻すので、文脈がその接続を破棄することはありません。
> `contextOwnsConnection: true` で渡した接続は、2 つめの文脈が接続を切り替えた時点で EF Core が破棄するので、そうした文脈はプールや使い回しをしないでください。
> Npgsql と ODP.NET は、文脈が実行時に作った接続（データソースから作った接続・`SetConnectionString` で付けた接続文字列から作った接続）と持ち主として付けた接続の破棄を知らせないので、プールの文脈には破棄済みの接続が戻ります。

> **既知の割り切り**：SQL Server で、`QuickErDbContext` へ自分で書く `ExecuteUpdate` の `WHERE` は、列が持てない `datetime`・`smalldatetime` の値を列の型で送るので、比べる前に丸められます。
> そうした列の日付部品と比べる値（`x.At.Value.Date == value`）も同じです（EF Core は値を列と同じ型にするので、列が持てない値は丸められるか断られます）。
> その `WHERE` と `QuickErDbContext` へ直接書いたクエリの、`null` を含む並びは列の型を付けずに読まれ、SQL Server は要素を文字列から変換してから比べます。
> `SqlServerQueryParameterInterceptor` は `UPDATE` のコマンドの `datetime`・`smalldatetime` のパラメータを変えません。
> `SET` の値と `WHERE` の値を見分けられず、`SET` の値の型を変えると保存される値が変わるためです。
> 生成した Repository は `ExecuteUpdate` を出さないので、生成コードには当たりません。

**生 SQL**

- 生 SQL 系 API も完全パリティです。
  1 つだけ規則が厳しくなります。
  [無制限バイナリ列を除外する](#無制限バイナリ列の除外excludeunboundedbinarycolumns)とき、生 SQL のエンティティ取得（`QueryBySqlAsync`）は、除外した列も選ぶ必要があります。
  EF Core はエンティティを保存するとき全列を書くので、除外した列を読まずに取得したエンティティは、次の保存で保存先の値を上書きしてしまいます。
  除外した列が欠けた結果は、列を名指しした `InvalidOperationException` で断ります
  ドライバが自分の格納型で返す値（SQLite は `int` 列を `long` で、Oracle は `NUMBER` を `decimal` で返す）もプロパティの型へ変換します

**接続と再試行**

- 再試行する実行戦略（SQL Server の `EnableRetryOnFailure` など）に対応します。
  グラフ保存とカスケードの `ExecuteDeleteAsync` は実行戦略の中で動き、試行のたびに最初からやり直します。
  Save フックがあると、Before と After は試行の回数だけ走ります（DB への書き込みは失敗した試行と一緒に巻き戻りますが、DB の外への副作用は繰り返されます）。
  1 行も当たらなかった文のやり直しは、これとは別で、1 回の試行の中で済みます。
  保存はその行を解決し（保存先の値の取り込み、または INSERT への切り替え）、新しいトランザクションで `SaveChanges` を流し直します。
  Before は走った後なので走り直さず、After は成功した `SaveChanges` の後に 1 回だけ走ります
- SQLite では、書き込みは別の接続が持つロックを、QuickER 版 Repository と同じくコマンドタイムアウトまで待ちます。
  EF Core は更新と削除を `UPDATE … RETURNING 1` / `DELETE … RETURNING 1` で流し、プロバイダがロックで待ってやり直すのは各文の最初の step だけなので、busy timeout が無いと、別の接続が読み取りを持っているだけで「database is locked」で失敗します。
  `AddGeneratedEfCoreRepositories` は、渡した構成の後に `SqliteBusyTimeoutInterceptor` を DbContext のオプションへ足します。
  このインターセプターは、EF Core が開いた接続の SQLite の busy timeout を、コンテキストのコマンドタイムアウトに合わせます（設定しなければ接続文字列の `Default Timeout`。指定しなければ 30 秒で、`0` は上限なし）。
  値を合わせるのは接続を開いたときなので、接続を開いている間に `Database.SetCommandTimeout` で変えた値は、次に開く接続から効きます。
  `DbContextOptions` を自分で組むときは、`AddInterceptors` で `SqliteBusyTimeoutInterceptor.Instance` を足してください。
  SQLite が待っている間は、キャンセルトークンを見ません。
  ほかのプロバイダの接続には触れません

**DbContext に入らないテーブル**

- 主キーの無いテーブルは **DbContext から除外**されます（DbSet・Fluent 構成を出さず、そのテーブルへのナビゲーションも `modelBuilder.Ignore<T>()` の明示で無視・Warning 診断がテーブルを名指し）。
  EF Core はマップされる全エンティティ型にキーを要求し、キーの無い型が 1 つでもモデルに入ると DbContext 全体が初回使用時に例外になるためで、QuickER 版 Repository の生成スキップと同じ線引きです

QuickER 版 Repository との併用生成（両方 ON）はパリティ検証用で、CLI と設定ファイルでのみ指定できます（GUI は排他選択です）。
また EF Core 版 Repository と、マルチターゲットの QuickER 版 Repository（下記）は併用できません（診断エラー）。

## テスト用インメモリ Repository（GenerateInMemoryRepositories）

DB なしでユニットテストするためのインメモリ実装を追加生成できます。
同一契約を実装し、サポート外の操作は実 DB の Repository へ切り替える案内付きの `NotSupportedException` を送出します。
取り消しのトークンも実 DB の Repository と同じく扱います。
取り消し済みのトークンで呼んだ操作は `OperationCanceledException` を投げ、何も変えません。

### 実 DB との既知の乖離

インメモリストアはクエリを SQL でなく LINQ-to-Objects で評価するため、いくつかの意味論は DB のものではなくインメモリ固有です。
「インメモリでは通るのに実 DB では落ちる」を避けるために把握しておいてください。

- **文字列の比較と並び順は序数（Ordinal）です。**
  絞り込み（`Where`）も `OrderBy` も序数比較なので、`"B"` は `"a"` より前に並びます。
  SQL Server の既定照合は大文字小文字を区別せず、並び順も照合順序に従うため、大文字小文字やアクセントの扱いに依存するテストは実 DB の裏付けにはなりません。
- **並び替えでは `null` を最も小さい値として扱います。**
  `null` は昇順で先頭、降順で末尾に並びます。
  SQLite・SQL Server・MySQL も同じ位置に並べます。
  PostgreSQL と Oracle は `null` を最も大きい値として扱い、昇順で末尾、降順で先頭に並べます（EF Core は接続先の DB に従います）。
  `null` の位置に依存するテストは PostgreSQL・Oracle の裏付けにはなりません。
- **UNIQUE 制約は強制されますが、例外の型は実 DB のものではありません。**
  直接の Insert / Update / BulkInsert とグラフ保存は、図が宣言した制約について「同じ値の組を持つ行が 2 つ残る」書き込みを拒否します。
  照合規則は `CheckUniquenessAsync` と同じで、値に `null` を含む組は判定対象外、書き込む行自身は主キーで除外します。
  null 組のスキップは多くの方言が採る ANSI 流の意味論です（SQLite・PostgreSQL などは NULL 行を何行でも許容）。
  SQL Server の UNIQUE 制約は NULL どうしを等しいとみなして 1 行しか許しませんが、この SQL Server 固有の挙動はインメモリでは再現されません（SQL Server の QuickER 版 Repository はこの規則で照合します。[重複の事前チェック](#重複の事前チェックcheckuniquenessasync)を参照）。
  BulkInsert はバッチ全体を事前検証してから適用し、グラフ保存は「保存が残していく状態」で判定するため、同じ保存単位で削除する行の値を別の行が引き継げます（違反時は保存単位ごと拒否されます）。
  違反は主キー重複と同じ `InvalidOperationException` ですが、実 DB はプロバイダ固有の例外（SQL Server ならエラー 2627 の `SqlException`）を投げるため、例外型で分岐するテストは実 DB の裏付けにはなりません。
  論理の一意制約（[論理の制約](#論理の制約)を参照）も、DB が持たないので強制しません。
  `CollectCustomUniquenessChecks` で足すユーザー定義チェックは強制の対象外で（アプリ側の規則であって DB が持つ制約ではないため）、`InMemoryDataStore.Put` / `InMemorySampleData.Seed` によるシードも対象外です。
- **外部キーは検査せず、参照動作も再現しません。**
  ストアは行しか持たないので、挿入・更新は存在しない親を指す子を残せます。
  `DeleteAsync(id)` は、外部キーの `ON DELETE` が何であっても親だけを消し、子を残します。
  実 DB は前者を拒否し、後者は拒否するか（`ON DELETE CASCADE` なら）親と一緒に子も消します。
  `cascadeDelete` のグラフ保存とカスケードの `ExecuteDeleteAsync` は、DB の参照動作に頼らず子孫を自分で消すので、ほかの実装先と同じに動きます。
- **NOT NULL を検査しません。**
  挿入とグラフ保存は、NOT NULL の列が `null` の行もそのまま保存します。
  除外した無制限バイナリ列の Stream アクセサで `null` を書く（`Write{列}Async(id, null)`）と、NOT NULL の列でも `null` を保存し、その後の読み取りは値なしを返します。
  実 DB はどれも断ります。
  NOT NULL の列へ `null` を書けることに依存するテストは、実 DB の裏付けにはなりません。
- **Before フックで RowState を書き換えると、インメモリでだけ操作が変わります。**
  このバックエンドは操作を実行する時点で RowState を読み直すため、`BeforeSaveAsync` が `Modified` を `Added` へ変えると実際の操作も変わります。
  QuickER 版 Repository と EF Core はその時点で発行する文を決め終えているため、書き換えは無視されます。
  フック契約はどちらの挙動も保証していないので、フックから RowState を書き換えないでください（その行だけ飛ばしたい場合は `SaveHookDecision.Skip` を返します）。
- **After フックの実行後に `SaveConflictException` が出ることがあります。**
  書き込みはステージングされて一括公開され、公開時に保存の起点となった行を再検証します。
  フックはストアのロック外で走るため、この再検証は `AfterSaveAsync` より後です。
  実 DB はその時点よりずっと前にロックを取っているため、「After フックが走った、したがって保存は確定」と仮定するテストは、実 DB では成立してもここでは成立しません。
- **rowversion 列を持たない型の並行保存は後勝ち（last-write-wins）です。**
  公開時の再検証は並行性トークンを持つ型だけが対象のため、版のない同一行を 2 つの保存が奪い合うと、後から公開した側の値が残ります。
  ただし後勝ちは「行の復活」までは含みません。
  他者が先にその行を削除していた場合、更新しようとしていた保存は古いスナップショットを書き戻さず、`SaveConflictException`（`SaveConflictReason.NotFound`）で失敗します。
  実 DB の UPDATE は対象行が無ければ 0 行更新であり、知らせずに捨てると「保存できた」と報告しながら行が無い状態になるためです。
  staged 側が削除の場合は競合になりません（既に無い行の削除は実 DB でも no-op のため）。
  ただし `SaveOptions.RequireAllOperations` を有効にした保存は、行の無い削除を `SaveConflictReason.NotFound` として報告します。
  この 2 つの規則は版を持つ型にも同じように適用されます（存否は版の比較より先に決まります）。
  例外は、行を削除して同じキーの新しい行を足す保存です：その間に他者が古い行を消していても、削除は 0 行に当たり、新しい行は書かれます（実 DB の DELETE と INSERT と同じです）。
  後勝ちは列ごとで、`ForceOverwrite` の保存も同じです。
  保存が書かなかった列は、公開する時点のストアの値のまま残ります（更新が引き継いだ除外した無制限バイナリ列や、After のフックが blob だけを書いた行のほかの列）。
  そのため、その間に他者が書いた blob や列は古い値へ戻らず、両方が書いた列は保存の値になります。
- **`InsertWhenUpdateMissing` は公開時の窓までは面倒を見ません。**
  UPDATE と INSERT へのフォールバックの選択は、ストアのロックを保持している保存フェーズで決まります。
  その後に他者がその行を削除すると、保存は staged な更新を抱えたままになり、公開時の検証は INSERT へ切り替えるのではなく `SaveConflictException`（`SaveConflictReason.NotFound`）を報告します。
  実 DB には対応する窓が存在しない（文が書き込むその瞬間に行の不在を見る）ため、「並行削除があっても `InsertWhenUpdateMissing` で通る」ことを前提としたテストは、このバックエンド固有の挙動を見ていることになります。
- **`DateTime` の Kind と `decimal` のスケールを、書いたとおりに返します（DB は DB の形で返します）。**
  インメモリストアは書いた値をそのまま返し、`DateTime` は `DateTimeKind` を、`decimal` はスケール（小数点以下の桁で、末尾の 0 も含む）を保ちます。
  DB の実装先（QuickER 版 Repository・EF Core・その前に立つリモートサービス）は、SQL Server でも SQLite でも、`DateTime` を `DateTimeKind.Unspecified` で読み戻します。
  tick は `datetime2` の列と、小数 7 桁を保つ SQLite では書いたとおりに残ります。
  `decimal` は、SQL Server では列の宣言のスケールで（`decimal(10,2)` の列の `1.1` は `1.10` で読み戻ります）、SQLite では末尾の 0 を落として（`1.10` は `1.1` で読み戻ります）返ります。
  `DateTime` の等値は Kind を、`decimal` の等値はスケールを見ないので、値は実装先をまたいで等しく、`==` で比べるテストはどの実装先でも成り立ちます。
  `Kind` を読む・値を書式化する・文字列で比べるテストは、このバックエンド固有の挙動を見ていることになります。
- **SQL Server は一部の値を変えて保存します（インメモリストアは書いたとおりに保ちます）。**
  列より小数の桁が多い `decimal` は、列のスケールへ四捨五入されます（ちょうど半分は 0 から遠い側。`decimal(10,2)` の列の `1.245` は `1.25` で保存されます）。
  `datetime2(n)`・`time(n)`・`datetimeoffset(n)` の列の桁を超える小数秒も四捨五入され（ちょうど半分は上げます）、`date` の列は `DateTime` の日付だけを保ちます。
  `nchar(n)` の値は空白で `n` 文字に詰めて読み戻ります。
  `binary(n)` の列へ書いた短い値は `0x00` で `n` バイトに詰めて読み戻ります（`binary(4)` のキーの `0x09` は `0x09000000` として読み戻ります）。
  キーと条件の値はその列へ保存したときの値に直して比べるので、短い値でも詰めた値でも同じ行が見つかります（「大文字小文字・空白・日付部品」の節のバイナリの段落）。
  `varchar`・`char` の列はコードページ（既定の照合順序では 1252）が表せる文字を保ち、ほかの文字を `?` か近い文字に置き換えます（`Ā` は `A` になります）。
  QuickER 版 Repository と EF Core は、どの経路（`BulkInsertAsync` を含む）でも同じ値を保存します。
  これらの値が書いたとおりに残ることに頼るテストは、SQL Server についての証拠になりません。

## DB が値を作る列の比較

DB が値を作る列は 3 種類あり、生成コードでの扱いは次のとおりです。
それぞれの詳しい扱いは続く 3 つの節に書いています。

| 項目 | [rowversion 列](#rowversion-列と楽観排他) | [計算列・生成列](#計算列生成列) | [DB が採番する列](#db-が採番する列) |
|---|---|---|---|
| 対象の列 | SQL Server の `rowversion` / `timestamp` | DB 取込が持ち帰った計算列・生成列・仮想列 | DB 取込が印を付けた、値を指定させない自動採番の列 |
| マーカー属性 | `[StoreGeneratedColumn]` | `[ComputedColumn]` | `[IdentityColumn]`（主キーでない列だけ） |
| QuickER 版 Repository の INSERT / BulkInsert / UPDATE | SQL Server のエンジンだけが外す | どの方言でも外す | どの方言でも外す。主キーの列は外さない |
| SELECT | 取得する | 取得する。保存直後のエンティティは保存前の値のまま | 取得する。保存直後のエンティティは保存前の値のまま |
| EF Core モード | `IsRowVersion()` | `ValueGeneratedOnAddOrUpdate()`。保存後に読み戻す | `ValueGeneratedOnAddOrUpdate()`。保存後に読み戻す |
| インメモリ Repository | 単調増加する 8 バイトの擬似版で模す | 計算しない（普通の列） | 採番しない（普通の列） |
| EditModel | 入力必須にしない | 入力必須にしない | 入力必須にしない |
| 主キー | 主キーにした図は生成時エラー | 主キーにした図は生成時エラー | 書き込みから外さず、Repository を生成するときは Warning で名指しする |
| C# リバース | 復元しない（`[DbColumnMeta]` のトークンが付かない） | `[ComputedColumn]` で往復する | `[IdentityColumn]` で往復する |
| マルチターゲットの SQLite ミラー | SQLite のエンジンは通常のバイナリ列として書き込む | 値を運ばない | 値を運ばない |
| 楽観排他 | 並行性トークンを兼ねる | — | — |

## rowversion 列と楽観排他

`rowversion` 列（SQL Server の `rowversion` / `timestamp`）を持つテーブルは、書き込みの扱いが変わります。
DB が値を採番するため Repository はその列へ書き込まず、採番された値を並行性トークンとして保存時に照合します。
どちらもオプトインは不要です。
`rowversion` 列を持たないテーブルでは、どちらも起きません。

### store-generated 列（rowversion / timestamp）

DB が値を生成する列は、生成 Entity のプロパティにマーカー属性 `[StoreGeneratedColumn]` が付与され、QuickER 版 Repository の INSERT / BulkInsert / UPDATE の対象から自動的に除外されます。
付与は生成オプションに依らず、型マッパーが行バージョン列と認識する列（SQL Server の `rowversion` / `timestamp`）に対して行われます。

- **書き込みでは触れません。**
  これらの列には DB が値を採番するため、Repository は明示的な値を書き込みません。
  明示挿入を試みると SQL Server は `Cannot insert an explicit value into a timestamp column.` を返しますが、除外によりこの実行時エラーを回避します。
- **SELECT では取得します。**
  `GetByIdAsync` / `GetAllAsync` / `Query()` の結果に含まれ、値を読めます（並行性トークンとして参照できます）。
- **EF Core モードでは適用されません。**
  Fluent 構成の `IsRowVersion()` が同じく store-generated として扱うためです。
- **テーブルの並行性トークンを兼ねます。**
  保存時に、エンティティが読んだ版と現在の行が比較されます（次節）。
- **EditModel は入力必須にしません。**
  DB が採番するため、新しい行は未入力が正常です。
  未入力の保存はエンティティの現在値を保ちます
- **主キーが rowversion 列の図は生成時エラーです。**
  INSERT / UPDATE の対象から常に外れるため、生成 INSERT がキーを送れず、行の同一性が更新のたびに変わる値に乗ってしまうためです
- **書き込み除外は SQL Server だけの話です。**
  値を採番するのは SQL Server だけなので、除外するのもそのエンジンだけです。
  マルチターゲット生成（`--repository-dialects sqlserver,sqlite`）では、SQLite エンジンは同じ列を通常のバイナリ列として INSERT / BulkInsert / UPDATE で書き込みます（ローカル側がサーバーの版を写して持つ場所になります）。
  [マルチターゲット Repository](#マルチターゲット-repositorysqlserver--sqlite) を参照してください。

### rowversion による楽観排他

rowversion 列を持つテーブルは、楽観排他で保存されます。
オプトインは不要で、エンティティが読んだ版と現在の行を比較し、競り負けた保存は他人の変更を黙って上書きせずに拒否されます。

`UpdateAsync` / `SaveAsync` は、省略可能な `ConcurrencyMode` を受け取ります。

| モード | 挙動 |
| --- | --- |
| `Optimistic`（既定） | 書き込みを版で守ります。他者が先に変更した行は `SaveConflictException` で拒否されます。 |
| `ForceOverwrite` | 版の条件を外します（明示的な last-write-wins）。 |

```csharp
// エンティティが読んだ版で守られる。競り負けると SaveConflictException
await repository.UpdateAsync(order, cancellationToken: ct);

// 明示的な last-write-wins
await repository.UpdateAsync(order, ConcurrencyMode.ForceOverwrite, ct);

// グラフ保存もグラフ内の更新・削除を同じ規則で守る
await repository.SaveAsync(order, cancellationToken: ct);
```

`SaveConflictException` は再試行に必要な材料を構造化して持つため、メッセージを解析する必要はありません。
`Reason`（`NotFound` は行が消えた、`Modified` は行はあるが版が進んだ）・`EntityTypeName`・`Key` の 3 つです。
この情報はリモート転送（HTTP 409）でも復元されるため、直結でもリモートでも呼び出し側は同じプロパティを読めます。

競合への通常の対処は再取得して適用し直すことです。

```csharp
try
{
    await repository.UpdateAsync(order, cancellationToken: ct);
}
catch (SaveConflictException ex) when (ex.Reason == SaveConflictReason.Modified)
{
    var current = await repository.GetByIdAsync(order.OrderId, ct);   // 勝った側の版を読み直す
    current!.Memo = order.Memo;                                       // その上へ自分の編集を当て直す
    await repository.UpdateAsync(current, cancellationToken: ct);     // 今度は新しい版で守られる
}
```

再取得して当て直すのは、2 つの編集をマージできる場合の素直な答えです。
マージできず、この書き込みを無条件に通したい場合が `ForceOverwrite` です（最初から版の条件を外すので、読み直しもマージも行いません）。

- **「行なし」と「版が古い」は別の結果です。**
  単一の `UpdateAsync` は、行が存在しなければ `false` を返し、行はあるが版が進んでいれば `SaveConflictException` を送出します。
  グラフ保存の `InsertWhenUpdateMissing` も同じ線引きで、行なしは INSERT へ切り替わり、版が古い場合は競合として報告されます（INSERT へ倒すと競合が主キー重複に化けるためです）。
- **グラフ保存は削除も守り**、競合が 1 件でもあれば保存単位の全体がロールバックされます。
  インメモリ Repository は書き込みをステージングして一括公開する方式で同じ結果になります（失敗した保存はそもそもストアへ届きません）。
- **インメモリは公開時にもう一度検証します。**
  Save フックはストアのロック外で走るため、保存が起点にした行を他者が先に書き換えている場合があり、公開時にそれを検出して `SaveConflictException` にします（他者の書き込みは無傷のまま残ります）。
  rowversion 列を持たない型はこの検証の対象外で、並行性トークンが無い以上ストアの契約は後勝ちのままです。
  `ForceOverwrite` も同じ理由で検証を外します。
  保存が挿入する行だけは必ず検証します（先に取られた主キーは並行性の判断ではなく主キー重複だからです）。
  なお「行がまだそこにあるか」は版の比較より先に、しかもモードにも rowversion 列の有無にも依らず判定します。
  その間に削除されていた行は `SaveConflictReason.NotFound` になり（無くなった行に対して版を比べても何も言えないためです）、その行への staged 削除は競合になりません（`RequireAllOperations` を有効にした保存を除きます）。
- **新しい版が反映されます。**
  挿入・更新・グラフ保存が成功すると、エンティティは DB が採番した版を保持するため、再取得せずに同じインスタンスをそのまま保存できます。
  Save フックの `AfterSaveAsync` はコミット前に走るため、この時点ではまだ古い版が見えます。
  After フックが context で無制限バイナリ列を書くと、書いた行の版が進むので、SQL Server の QuickER 版 Repository は、保存が書いた行の版をコミットの前に読み直し、コミットの後に書き戻します。
  読み直すのは保存が書いた行だけです。
  グラフの中の変更のない行をフックが書いた場合、その行は読んだときの版のままなので、読み直してから保存します。
  そのうち、キーが整数か `Guid` の表では、フックが blob を書いた行だけを読み直します。
  キーが文字列かバイナリの表では、SQL Server が照合順序で比べたり詰めたりするので、保存が書いたその型の行を全部読み直します。
  こうして読み直した行は、同じフックの生 SQL がその行に加えた変更を隠すので、そのインスタンスの次の保存はその変更を上書きします。
  After の SQL（`ExecuteSqlAsync`）はどの列でも変えられるので、読み直しません。
  保存した行を SQL で書くと、同じインスタンスの次の保存は競合になるので、読み直してから保存します。
  版を持たない SQLite では、次の保存がフックの書いた列を上書きします。
- **どのバックエンドでも契約は同じです。**
  QuickER 版 Repository は `WHERE ... AND <rowversion> = @original` で文を守り、書き込みと同じトランザクションで新しい版を読み戻します。
  EF Core は自前の並行性トークン（`IsRowVersion()`）を使い、`DbUpdateConcurrencyException` を同じ例外へ変換します。
  インメモリ Repository は単調増加する 8 バイトの擬似版で DB を模します。
  HTTP リモートクライアントはモードをリクエストへ載せ、応答が返す版を書き戻します。

#### 既知の制限

- `rowversion` 型を持つのは SQL Server だけのため、QuickER 版 Repository では `sqlserver` 方言のみが対象です。
  SQLite（や他方言）単独向けの図には、そもそも該当列がないため影響しません。
  `sqlserver` を含むマルチターゲット生成では列そのものは他方言と共有されますが、版で守るのは SQL Server エンジンだけです（[マルチターゲット Repository](#マルチターゲット-repositorysqlserver--sqlite)）。
- `BulkInsertAsync` は `SqlBulkCopy` を使い、生成値を返せないためエンティティの版は元のままです。
  後続の更新で版が要る場合は、再取得してください。
- 既に消えている行の削除はバックエンド間で非対称です。
  QuickER 版 Repository は何も知らせずに許容し、EF Core のグラフ保存は `SaveConflictException` として報告します。
  同じ保存が同じキーの挿入を続ける削除も同じです：他者が先に行を消していると、QuickER 版 Repository とインメモリの Repository は新しい行を書き、EF Core は `NotFound` を報告します。
  `SaveOptions.RequireAllOperations` を有効にした保存は、どの実装先でも `Reason` が `NotFound` の `SaveConflictException` として報告します（[すべての操作を必須にする](#すべての操作を必須にするrequirealloperations)を参照）。
- rowversion 列には `[DbColumnMeta]` のトークンが付かないため、C# リバースでは復元されません（図の側で宣言してください）。
- **キー指定の削除は版で守られません。**
  `DeleteAsync(id)` はエンティティではなくキーを受け取るため比較すべき版がなく、現在の版が何であれ行は削除されます。
  読んだ版で削除を守りたい場合は、エンティティを `MarkRemoved()` してグラフ保存してください（グラフ保存は削除もエンティティが読んだ版で守ります）。
- 生 SQL（`ExecuteSqlAsync` 等）と無制限バイナリ列の Stream アクセサは直接操作のため、版では守られません。

## 計算列・生成列

DB 取込は、計算列（SQL Server）・生成列（MySQL / PostgreSQL / SQLite の `GENERATED ALWAYS AS`）・仮想列（Oracle）を「式を持たない読み取り専用の列」として図へ持ち帰ります（[取込の警告](database.ja.md#取込の警告)を参照）。
生成 Entity のそのプロパティにはマーカー属性 `[ComputedColumn]` が付与され、次のように扱われます。

- **書き込みでは触れません。**
  DB が式から値を作るため、QuickER 版 Repository はどの方言でも INSERT / BulkInsert / UPDATE から除外します（明示書き込みは実 DB が拒否するためです）。
  rowversion の除外と違い、方言には依りません
- **SELECT では取得します。**
  計算された値をエンティティで読めます。
  ただし QuickER 版 Repository は INSERT / UPDATE の後に計算列を読み戻さないため、保存直後のエンティティのその列は保存前の値（新規なら既定値）のままです。
  正しい値は次の取得で読めます（EF Core モードは `ValueGeneratedOnAddOrUpdate` が保存後に読み戻すため、この差が出ます）
- **EF Core モードでは Fluent 構成に `ValueGeneratedOnAddOrUpdate()` が付きます。**
  図は式を持たないため `HasComputedColumnSql` は出せません
- **インメモリ Repository は計算しません。**
  式が無いため、代入した値がそのまま残る普通の列です
- **EditModel は入力必須にしません。**
  未入力の保存はエンティティの現在値を保ちます（その列はどのみち書き込みに含まれません）
- **主キーが計算列の図は生成時エラーです。**
  生成 INSERT がキー列を送れず、行の同一性が式の結果に乗ってしまうためです
- **C# リバースは `[ComputedColumn]` で往復します。**
  DBML / Mermaid / Excel はこの情報を運びません
- **マルチターゲットの SQLite ミラーへは値が運ばれません。**
  ミラー側の列は（QuickER の DDL が作る）普通の列ですが、書き込み除外はどの方言でも効くため、双方向同期のダウンロードでも値は写りません。
  必要なら生 SQL で書き込んでください

生成時には除外した列を名指しする Info 診断が 1 件出ます。
どの列が書き込み対象から外れているかは、図の上では普通の列と見分けが付かないためです。

### NOT NULL の計算列とミラー側のデータベース

図は式をモデル化しないため、図から作った DDL はどの方言でも普通の列を作ります。
式を評価しないデータベースでは、生成コードがその列を一度も書かないので、**列が NOT NULL だとそのテーブルへの行の追加が必ず失敗します**（列名の出るエラーになります）。
式を手で足せば解消します。
DDL には、そのための注意コメントが列の直前に出ます。

これが問題になるのはマルチターゲット構成（サーバー＝SQL Server・ローカル＝SQLite）と双方向同期です。
ミラー側のデータベースは QuickER の DDL が作る普通の列を持ち、SQL Server のテンポラルテーブルのように**式を手で足せない**こともあるためです。
該当する列があると生成時に Warning で名指しします。
直し方は 2 つです。

- **図でその列を NULL 許容にする**。
  ミラー側はその列を NULL のまま保ち、行の追加は成功します。
  計算列の NULL 許容は差分同期の比較対象から外れるので、取込元のデータベースへ `ALTER COLUMN` が出ることはありません。
  ただしこの設定は図の値なので、**DB 取込で図を置き換えると元の NOT NULL に戻ります**（取り込み直したら設定し直してください）
- **そのテーブルを同期対象から外す**。
  ミラーは持たず、サーバー側だけで扱います

## DB が採番する列

DB 取込は、値を指定させない自動採番の列を、採番の定義（開始値・増分）を持たない「DB が採番する列」として印を付けて図へ持ち帰ります（[取込の警告](database.ja.md#取込の警告)を参照）。

<!-- dialect-table: database-numbering -->

| DBMS | 値を指定させない自動採番 | 指定した値も受け付ける自動採番 | 生成 DDL の注記 |
|---|---|---|---|
| SQL Server | ✅（`IDENTITY`・印を付ける） | —（持てない） | ✅ |
| PostgreSQL | ✅（`GENERATED ALWAYS AS IDENTITY`・印を付ける） | ✅（`GENERATED BY DEFAULT AS IDENTITY` と `serial`・普通の列として取り込んで告げる） | ✅ |
| MySQL | —（持てない・切替で印を外す） | ✅（`AUTO_INCREMENT`・普通の列として取り込んで告げる） | — |
| Oracle | ✅（`GENERATED ALWAYS AS IDENTITY`・印を付ける） | ✅（`GENERATED BY DEFAULT AS IDENTITY`・普通の列として取り込んで告げる） | ✅ |
| SQLite | —（持てない・切替で印を外す） | ✅（`AUTOINCREMENT`・普通の列として取り込んで告げる） | — |

主キーでない印の付いた列は、生成 Entity のプロパティにマーカー属性 `[IdentityColumn]` が付与され、計算列と同じように扱われます。

- **書き込みでは触れません。**
  QuickER 版 Repository はどの方言でも INSERT / BulkInsert / UPDATE から除外します（明示の値は実 DB が拒否するためです）
- **SELECT では取得します。**
  保存直後のエンティティのその列は保存前の値のままで、採番された値は次の取得で読めます（EF Core モードは保存後に読み戻します）
- **EF Core モードでは Fluent 構成に `ValueGeneratedOnAddOrUpdate()` が付きます**
- **インメモリ Repository は採番しません。**
  代入した値がそのまま残る普通の列です
- **EditModel は入力必須にしません**
- **C# リバースは `[IdentityColumn]` で往復します。**
  DBML / Mermaid / Excel はこの情報を運びません（Mermaid・DBML のエクスポートは欠落として告げ、Excel のマージ取込は一致した列の印を現在の図から引き継ぎます）
- **マルチターゲットの SQLite ミラーへは値が運ばれません。**
  書き込み除外はどの方言でも効くためです

**主キーの列は書き込みから外しません。**
生成される Repository はキーをアプリ側で決めて書き込む前提のためです。
そうした列は普通の列として書き込み、Repository（QuickER 版・EF Core・インメモリのどれか）を生成するときは Warning で名指しします。
GUI のコード取込は生成コードに残らないこの印を現在の図から引き継ぎます（取り込み直しても置換の確認は出ません）。
DB が明示の値を受け付けない限り（SQL Server の `IDENTITY_INSERT` など）、行の追加は失敗します。

生成時には除外した列を名指しする Info 診断が 1 件出ます。

図は採番の定義を持たないため、生成 DDL とスキーマ同期（テーブル・列の追加）はこの列を普通の列として作ります。
表で注記のある方言では、採番の指定を手で足すよう促すコメントが列の直前に付きます。
主キーでない NOT NULL の列は、採番の指定を足すまで生成コードの INSERT が NOT NULL で失敗することも、同じコメントが告げます。

印の付いた図の対象 DBMS を、この種類の列を持てない DBMS へ切り替えると、印の付いた列を切替の確認の一覧に挙げて、印を外します（切替と一緒に 1 回の元に戻すで戻ります）。
印を外した列は普通の列として、生成コードが再び書き込みます。
図の対象 DBMS を変えずに、CLI の `--provider` や MCP の `provider` でそうした方言を指定して生成するときは、印の付いた列を警告で名指しします（DDL は普通の列を作り、生成コードはその列を書かないので、値がどこからも書かれません）。
QuickER 版 Repository を SQLite 向けに生成するとき（単一の方言でも、サーバー＝SQL Server・ローカル＝SQLite のマルチターゲットでも）も同じで、主キーでない NOT NULL の印の列があると、SQLite への行の追加が NOT NULL で失敗します。
生成時に Warning で名指しするので、図で NULL 許容にするか、SQLite の列に既定値を付けてください。

## トリガーのある表

QuickER の DDL 生成はトリガーを出力しませんが、生成した Repository は QuickER の外でトリガーを足したテーブルにも書けます。
どの書き込みの経路も、テーブルのトリガーを動かし、自分の文が当たった行の数を報告し、DB が作る値をトリガーが無いときと同じく読み戻します。
トリガーが、動いた行の普通の列へ書いた値は保存されますが、エンティティへは戻りません。
要るときは行を読み直してください。
インメモリ Repository にトリガーはありません。

**SQL Server**

- QuickER 版 Repository は、新しい版を `OUTPUT` 句でなく書き込みの後の `SELECT` で読み戻します（SQL Server は、有効なトリガーのあるテーブルへの `OUTPUT` 句を拒否します）。
  自分でコミットする呼び出し（`InsertAsync`・`UpdateAsync`）は、書き込みと読み戻しを自分の 1 つのトランザクションで流すので、その間にほかの書き手は入りません。
  グラフ保存と `TransactionScope` の中の呼び出しは、そのトランザクションの中で読み戻します。
- QuickER 版 Repository は、書き込みが当たった行の数を、その文の直後の `@@ROWCOUNT` から取ります。
  SQL Server がコマンドについて報告する数は、トリガーが `SET NOCOUNT ON` を流さない限り、トリガーが書いた行も含みます。
  そのため、その数を使うと、もう無い行の更新・削除が成功したように見えます。
- `BulkInsertAsync` は、`InsertAsync` と同じく挿入のトリガーを動かします（`SqlBulkCopyOptions.FireTriggers`）。
  トリガーは、コピーが送るバッチごとに 1 回、行ごとでなく文の単位で動き、`inserted` にはそのバッチの全部の行が入ります。
  QuickER はバッチの大きさを指定しないので、コピー全体で 1 回です。
  トリガーは行の集合を扱う形で書いてください（SQL Server がどのトリガーにも求める形です）。
- EF Core では、生成 `DbContext` が、プロバイダが SQL Server のときに全部のエンティティ型の `OUTPUT` 句を止めます（`UseSqlOutputClause(false)` と同じ）。
  そのため `SaveChanges` は、DB が作る値を書き込みの後の `SELECT` で読みます。
  トリガーの無いテーブルでは、`OnModelCreatingPartial` で戻せます。
- EF Core では、`SqlServerRowCountInterceptor` が、`ExecuteDelete`・`ExecuteUpdate` に自分の文が当たった行の数を報告させます。
  `DeleteAsync`・`ExecuteDeleteAsync` と、変わった代替キーを Repository が自分で書く経路は、この数で判定します。
  これが無いと、数にトリガーが書いた行が入り、もう無い行の削除や古い版での書き込みが成功したように見えます。
  ほかのコマンドは変えず、ほかのプロバイダの接続には触りません。
- `AddGeneratedEfCoreRepositories` は、利用者の構成の後に `SqlServerQueryParameterInterceptor` と `SqlServerRowCountInterceptor` を DbContext のオプションへ足します。
  `AddGeneratedEfCoreRepositories` を通さずに `DbContextOptions` を自分で組むと、どちらも付きません。
  `AddInterceptors` で `SqlServerQueryParameterInterceptor.Instance` と `SqlServerRowCountInterceptor.Instance` を足してください。
- 生 SQL（`ISqlExecutor` と Save フックの文脈の `ExecuteSqlAsync`）は、SQL Server が報告する数を返します。
  この数は、トリガーが `SET NOCOUNT ON` を流さない限り、トリガーが書いた行も含みます。
  SQL は利用者のものなので、報告された数のままにしています。
  複数の文のバッチには自分の文だけの数が 1 つに決まらず、何を数えるかは利用者が選べます。
  自分の文が当たった行の数が要るときは、トリガーで `SET NOCOUNT ON` を流すか、SQL の中で文の直後の `@@ROWCOUNT` を読んでください。

**SQLite・PostgreSQL・MySQL・Oracle**

文が返す数にトリガーが書いた行は入らず、DB が作る値もトリガーが無いときと同じく読み戻すので、これらの DB では何も変わりません。
同期する SQLite の DB で、同期するテーブルに利用者がトリガーを張るときは、[ローカル編集の捕まえ方](#ローカル編集の捕まえ方)を読んでください。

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
| `EditModelMessages` | `Required` / `ParseFailed` / `DuplicateValue` / `JoinValueObjectErrors` | 前 3 つは確定値プロパティ名（複合制約は名前の並び） |
| `GeneratedDisplayNames` | `Resolve` | メンバー名（Entity・EditModel プロパティ・値オブジェクトすべての表示名解決に使われます） |

個別の partial フックは、値オブジェクト側が `OnValidate`（ほかに前述の `GetDefinedInstance` / `ConvertCustomInput`）、EditModel 側は意味系のみ（`OnValidate` / `OnBeginEdit` / `OnEndEdit` / `OnCancelEdit` / `On{Property}Changing` / `Changed`・画面専用の項目の `CollectViewOnlyColumns`）です。
文言と表示名は中央リゾルバで解決するため、EditModel には文言系のフックがありません。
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
具象 EditModel は、グラフ保存でその行を所有する親の型が一意なところでは型付きの `ParentModel` を生成して型の付かない方を隠すので（[グラフ保存が辿らない子](#グラフ保存が辿らない子)を参照）、この非対称が出るのは主に基底型に向けて書いたコードです。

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

## 無制限バイナリ列の除外（ExcludeUnboundedBinaryColumns）

巨大な BLOB を一覧取得・更新のたびに往復させない（メモリを保護する）ためのオプションです（既定 OFF。CLI `--exclude-unbounded-binary-columns` / GUI「無制限バイナリ列を取得しない (varbinary(max) / BLOB)」チェックボックス（DB アクセスで「QuickER 版 Repository」を選んだときのみ表示）/ quicker.json の `ExcludeUnboundedBinaryColumns`）。
ON にすると、サイズ上限のないバイナリ列の Entity プロパティへマーカー属性 `[UnboundedBinaryColumn]` が付与され、QuickER 版 Repository の SELECT / UPDATE から当該列が除外されます。
生成時には、除外した列の一覧が Info 診断（CLI 出力・GUI の生成結果ダイアログ）で通知されます。

判定は列の宣言型で行います（`rowversion` や `binary(n)` / `varbinary(n)` など長さ宣言のある型は対象外）。

<!-- dialect-table: unbounded-binary -->

| 方言 | 除外対象 | 対象外（有界） |
|---|---|---|
| SQL Server | `varbinary(max)` / `image` | `binary(n)` / `varbinary(n)` / `rowversion` |
| PostgreSQL | `bytea` | — |
| MySQL | `BLOB` / `MEDIUMBLOB` / `LONGBLOB` | `TINYBLOB` / `BINARY(n)` / `VARBINARY(n)` |
| Oracle | `BLOB` / `LONG RAW` | `RAW(n)` |
| SQLite | 長さ宣言なし（または `(MAX)`）の `BLOB` / `BINARY` / `VARBINARY` | `BLOB(n)` / `BINARY(n)` / `VARBINARY(n)` |

挙動の要点です。

- **SELECT から除外します。**
  `GetByIdAsync` / `GetAllAsync` / `Query()` の結果で、除外列は `null` になります（DB から読み出しません）。
  後述の `WithUnboundedBinary()` でオプトインした場合を除きます
- **UPDATE から除外します。**
  更新 SQL の SET 句に除外列は含まれません。
  除外列に値を設定したまま `UpdateAsync` / `SaveAsync` を実行すると実行時例外になります（気づかないうちにデータを取りこぼさないためです）
- **INSERT / BulkInsert は全列のままです。**
  初回書き込みは通常どおり値を渡せます
- **EditModel / Mapper は「未入力なら現行値維持」です。**
  除外列は必須入力チェックの対象外で、Mapper は EditModel が値を持つときだけ Entity へ書きます。
  通常フェッチでは除外列は未取得のままなので、「取得 → 他の列を編集 → `ApplyToEntity` → 保存」という定番の往復が検証を通り、UPDATE にも乗らず、DB の blob はそのまま残ります。
  `WithUnboundedBinary()` で取得した Entity を Mapper 経由で保存する場合は、例外になります（Entity が実値を持っている、つまり UPDATE ガードが捕まえるべき状態そのもののためです）
- **NOT NULL の除外列は新規行のあいだだけ必須入力です。**
  まだ存在しない行には「維持すべき現行値」が無く、INSERT は全列を書くため、未入力のままだと `NULL` が NOT NULL 列へ送られて DB に拒否されます。
  そこで EditModel が `RowState.Added` のあいだは、その列も通常の必須項目と同じく未入力チェックの対象にし、エラーは列名つきで出ます。
  行が DB にできれば（UPDATE の対象外へ戻るため）このチェックは自ら取り下がります。
  新規行は、EditModel に実データを入れる（INSERT は全列）か、後述の 2 段構え（INSERT してから Stream アクセサで流し込む）を使う場合は空の値を入れてください（値オブジェクト有効なら `editModel.Thumb = ThumbValue.Create([])`・無効なら `editModel.Thumb = []`）。
  空の値は未入力ではないのでチェックを通り、値オブジェクト無効の列では Entity の初期値がそもそも空配列です。
  確定値のセッターは `internal` なので、この 1 行は生成コードと同じアセンブリに置いてください。
  別アセンブリからは `mapper.CreateEntity()` で Entity を組み立て、そちらへ空の値を入れて INSERT します
- **名前付きクエリの射影**が除外列を参照する場合は取得されます（射影は明示的な列選択のため）
- **生 SQL** で明示的に SELECT すれば取得できます（下記の運用例）
- **EF Core モード（`DbSet` 経由のクエリ / `SaveChanges`）には適用されません**（EF Core の列選択は EF Core の責務です）。
  EF Core は保存で全列を書くので、EF Core の生 SQL のエンティティ取得は、除外した列を読まないままにせず、選ぶことを求めます（[EF Core モード](#ef-core-モードgenerateefcorerepositories)を参照）
- **リモートサービスは、サーバーのリポジトリが何を読むかに依らず、除外列を値として運びません。**
  サーバーは除外列を未取得にしたエンティティを返し、クライアントは更新でそのまま送ります。
  blob は[バイナリ転送エンドポイント](#バイナリ転送エンドポイント無制限バイナリ列の-stream-アクセサ)だけで運びます。
  サーバーのリポジトリが EF Core のとき、EF Core は更新で全列を書きますが、リモートの要求を処理する間は、更新する行の除外列を保存済みのまま残します。
  除外列を送らない更新でも、保存済みの blob は消えません。
  挿入は送られた値を書きます。
  除外列を参照する名前付きクエリの射影は、エンティティではないので値を運びます
- インメモリ Repository（`GenerateInMemoryRepositories`）は、実 DB とパリティです（同じ除外挙動）
- **双方向同期でも、行の転送からは外れます。**
  列単位でコピーさせる方法は同期支援の[無制限バイナリ列](#無制限バイナリ列)を参照してください

除外列の読み書きは生 SQL でも行えます（他の手段は後述）。

```csharp
// 除外列（画像など）を明示的に読む
var payload = await documents.QueryProjectionBySqlAsync<byte[]>(
    "SELECT payload FROM documents WHERE document_id = @id", new { id = 1 });

// 除外列を更新する（UPDATE の SET 句には自動で含まれないため生 SQL で書く）
await documents.ExecuteSqlAsync(
    "UPDATE documents SET payload = @payload WHERE document_id = @id",
    new { payload = bytes, id = 1 });
```

> **注意**：DB 間のデータ移送では注意が必要です。
> `GetAllAsync` して `BulkInsertAsync` する形では、除外列は取得時のまま（`null`、非 nullable 列なら空配列）書き込まれます。
> INSERT は全列を対象にするため例外にもならず、移送先で BLOB だけが気づかないうちに失われます（UPDATE のガードは効きません。あれは「除外列に値が残っている」ときに発動するもので、移送が運ぶのはその逆の状態です）。
> 移送では `Query().WithUnboundedBinary()` で読むか、行をコピーしてから `Read/Write{Column}Async` の Stream アクセサで BLOB を個別に移送してください（後者は BLOB 全体をメモリに載せない唯一の手段でもあります）。

### 読み取りオプトイン `WithUnboundedBinary()`

除外を有効にした図でも、この呼び出しに限り除外列を含めてエンティティを取得したい場合は、`Query()` チェーンに `WithUnboundedBinary()` を挟みます（除外列が無ければ何もしない no-op のため、API は常に存在します）。
生 SQL の射影を書かずに、通常のエンティティ（`RowState = Unchanged`・除外列も実データでマップ済み）を取得できます。

```csharp
// GetById 相当を、除外列（payload / thumb）込みで取得する
var doc = await documents
    .Query()
    .Where(d => d.DocumentId == 1)
    .WithUnboundedBinary()
    .FirstOrDefaultAsync();
```

制約と挙動です。

- **`Include` とは併用できません**（終端メソッド実行時に `InvalidOperationException`）。
  無制限バイナリ列が必要な場合は、`Include` なしの別クエリで取得してください。
  これは、SQL Server の `Include` 経路が FOR JSON と Base64 を経由して巨大 BLOB のメモリ膨張（ピーク 5〜6 倍）を招くためです。
  「巨大 BLOB を扱う」目的では、メモリ特性が予測可能に保たれるようにします（SQL Server でも、`Include` の無い取得と同じくプレーン SELECT で取得します）。
- 効果があるのは、エンティティ形の取得（`ToListAsync` / `FirstOrDefaultAsync`）と、`ToProjectionListAsync` がエンティティを全列取得してから射影するフォールバック経路です（セレクタから列を抽出できない場合や `Include` 併用時）。
  件数・存在確認と、サーバー側で列を刈り込める射影には影響しません（後者は参照した列を、除外列も含めて取得済みのためです）。
- 取得したエンティティは正当なエンティティですが、除外列が UPDATE 対象外である点は変わりません。
  そのまま `UpdateAsync` すると既存ガードで例外になります（除外列の更新は、上記の生 SQL `ExecuteSqlAsync` で行ってください）。
- EF Core モードでは、EF Core が元々全列を読むため no-op です（`Include` 併用エラーだけは、パリティで同様に送出します）。

### Stream アクセサ `Read/Write{Column}Async`

除外オプションを有効（かつ QuickER 版 Repository を生成）にすると、除外列ごとにストリーミングの読み書きメソッドが追加生成されます（配置先はリモート契約の有無で変わります。後述）。
`byte[]` の一括読み込みを避け、O(チャンク)（blob 全量をメモリに載せずに）DB とストリーム（またはファイル）を転送できます。
生成される API の中で、GB 級のバイナリでもメモリ使用量が一定に保たれるのはこの手段です。

```csharp
// documents.payload（除外列）に対して生成される例
Task<bool> ReadPayloadAsync(int id, Stream destination, CancellationToken ct = default);
Task<bool> WritePayloadAsync(int id, Stream? source, long? length = null, CancellationToken ct = default);
// ファイル糖衣（拡張メソッド・Stream 版へ委譲）
Task<bool> ReadPayloadToFileAsync(int id, string path, CancellationToken ct = default);
Task<bool> WritePayloadFromFileAsync(int id, string path, CancellationToken ct = default);
```

意味論です。

- **戻り値**：`Read` は宛先へ書いたら `true`（空 blob も `true`）、行なし・列 NULL は `false`（宛先へ何も書きません）。
  `Read...ToFileAsync` は同じフォルダの一時ファイルへ読み、`Read` が `true` を返したときだけ宛先と置き換えます。
  `false`・例外・キャンセルのときは既存のファイルに触れません。
  `Write` は更新できたら `true`、行なしは `false` です。
  既存の `UpdateAsync` の bool 規約に揃えています。
- **`Write(id, null)`** は、列を `NULL` に設定します（除外列を「未設定」へ戻す手段）。
- **長さ**：`source` が `CanSeek` なら自動（`Length - Position`）、そうでなければ `length` 引数が必須です（欠落は `ArgumentException`）。
  SQLite の `zeroblob` が書き込み前に長さを要求するためで、契約は方言中立に統一しています。
  Stream はちょうどその長さのバイトを返す必要があります。
  シークできる Stream の残りと違う `length`、`length` より先に終わる Stream、`length` を超えて続く Stream は `ArgumentException` になり、保存済みの値は変わりません。
- **楽観排他（rowversion 等）はスコープ外です**（生 SQL と同格の直接列操作のため）。
  それでも書き込みは同じ行を UPDATE するので、版のある表では行の版が進み、手元のエンティティの版は古いまま残ります。
  そのエンティティを次に保存すると競合になるので、書いた後は行を読み直してから保存します。
  保存の After フックの context から書いた場合は別で、保存が書いた行の版を読み直します（[rowversion による楽観排他](#rowversion-による楽観排他)を参照）。
- **blob は別の表に置く形がいちばん安全です。**
  版で守る本体の行と同じ行に blob を置くと、blob を書くたびに本体の版が進みます。
  本体の行を参照する別の表に blob を置けば、blob の書き込みは本体の版に触れません。
- **INSERT 専用メソッドはありません。**
  新規行は「blob を空にしたまま INSERT、続いて `Write{Column}Async` で本体を流し込む」の 2 段で書きます。
  NULL 許容列なら「空」は `null` で構いませんが、NOT NULL 列では実体のある空の値（値オブジェクト有効なら `ThumbValue.Create([])`・無効なら `[]`）が必要です（`null` の INSERT は DB に拒否されるため）。
  新規行のあいだ EditModel の必須チェックが求めるのも、同じ値です。
- **EF Core モードでは使用できません**（`NotSupportedException`）。
  EF Core は方言非依存設計のため、方言固有のストリーミングを持てません。
  QuickER 版 Repository を使うか、`partial` クラスで実装してください（`GenerateEfCoreRepositories` と QuickER 版 Repository を併用する構成では、EF Core 版実装のみ例外になります）。
- **配置先**：リモート契約（`--generate-remote-contracts` / `--generate-remote-services`）が無効なら、全機能面 `I{Entity}Repository` に直接載ります。
  有効な場合はリモート面 `I{Entity}RemoteRepository` へ移設されます（全機能面はリモート面を継承するので、どちらの構成でも利用コードは同じで、純粋に追加的です）。
  ファイル糖衣もその対象インターフェイスに合わせます。
  リモートサービス（`--generate-remote-services`）を有効にすると HTTP で転送できます（後述の「バイナリ転送エンドポイント」）。

`WithUnboundedBinary()` との使い分けです。

| | `WithUnboundedBinary()` | Stream アクセサ |
|---|---|---|
| 単位 | エンティティ形（複数列・複数行・Include なし） | 列 1 本の読み書き |
| メモリ | 中規模（`byte[]` で一括） | **一定**（blob サイズに依らず O(チャンク)） |
| 用途 | 除外列込みのエンティティが一時的に欲しい | 巨大 blob を DB とファイル / ストリームで転送 |
| 書き込み | 不可（取得のみ・更新は生 SQL） | `Write{Column}Async` で列単位に書ける |

## マルチターゲット Repository（sqlserver + sqlite）

`--repository-dialects sqlserver,sqlite` を指定すると、中立契約を 1 回・方言別実装を `.SqlServer` / `.Sqlite` サブ名前空間へ出力し、keyed DI で同一プロセスから複数 DB へ書き分けられます。

```csharp
services.AddGeneratedSqlServerRepositories(serviceKey: "server", sqlServerConn);
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);

// 解決側は同一の契約型を keyed で選ぶ
var server  = provider.GetRequiredKeyedService<ICustomerRepository>("server");
var local   = provider.GetRequiredKeyedService<ICustomerRepository>("local");
```

共有 Entity は 1 つの型しか持てないので、列の型は SQL Server と SQLite の両方で同じ C# 型へ写る必要があり、食い違うと生成は列を名指しするエラーで止まります。
SQL Server の `smalldatetime`・`smallmoney`・`image` は、SQLite では `datetime`・`money`・`blob` と同じに扱います（SQLite は `smalldatetime` の値を分へ丸めずに持ちます）。
単精度の `real`・`float(1)`〜`float(24)` の列はマルチターゲットで生成を断ります。
SQL Server では `float` ですが、SQLite の `REAL` は倍精度の `double` だからです。
マルチターゲットでは `float(53)`（SQLite の図では `FLOAT`）を使ってください。
`BLOB`・`BOOLEAN`・`INTEGER`・`DOUBLE` などの SQLite だけの型の名前も、SQL Server の型ではないので断ります。

### マルチターゲットでの rowversion 列

`rowversion` 列は方言ごとに別の C# 型へ解決されます（SQL Server は `byte[]`、SQLite は日時または未知の型）が、共有 Entity は 1 つの型しか持てません。
QuickER はこれを行バージョンの解決（`byte[]` と `[StoreGeneratedColumn]`）へ統一し、型不一致エラーで止める代わりに、統一した列を Info 診断で通知します。
統一後の両者は別のものを意味しますが、その違いこそが狙いです。

| 側 | 列の意味 | 書き込み | 版ガード |
|---|---|---|---|
| SQL Server（サーバー） | DB が採番する並行性トークン | INSERT / BulkInsert / UPDATE の対象外。採番された版はエンティティへ書き戻される | あり（古い版は `SaveConflictException`） |
| SQLite（ローカル） | 通常のバイナリ列 | 他の列と同じく INSERT / BulkInsert / UPDATE が書き込む | **なし**（エンティティが持つ値のまま書かれる） |

このため、この列はローカル側がサーバーの版を写して持つ場所として使えます。
サーバーから行を（版込みで）読んでそのままローカルへ格納し、後でその版をサーバー側更新のガード値として送り返す、という流れです。
ローカルで作った行はまだ版を持たないため、方言切替では同時に NOT NULL も解除されます（[方言切替](database.ja.md#方言切替)）。

```mermaid
sequenceDiagram
  participant App as アプリ
  participant S as SQL Server（サーバー）
  participant L as SQLite（ローカル）
  App->>S: 行を版込みで読む
  S-->>App: 行（版を含む）
  App->>L: そのまま格納する（版も書き込む）
  App->>L: 後で行を読む
  L-->>App: 行（写した版）
  App->>S: その版をガード値にして更新する
  alt 版が古い
    S-->>App: 競合として拒否する（SaveConflictException）
  end
```

#### 既知の制限

- **ローカル側は守られません。**
  SQLite では版ガードが働かないため、ローカルの書き手どうしは上書きし合います。
  そこでの版はロックではなくデータです。
- **ミラーの鮮度は誰も保証しません。**
  列には最後に書かれた値が入っているだけです。
  同期を飛ばしたまま古い値で押し戻せばサーバーが競合として拒否しますが、これは意図した結果です（再取得して適用し直してください）。
- **ローカル側の `ForceOverwrite` は no-op です**（外すべきガードがありません）。
- EF Core 版 Repository はマルチターゲットと併用できない（診断エラー）ため、ここで説明したミラーは QuickER 版 Repository の話です。

ミラーを実際に同期させる処理は、この 2 つの Repository を使って自分で書くこともできますし、[双方向同期の支援](#双方向同期の支援--generate-sync-support)に生成させることもできます。

## 双方向同期の支援（--generate-sync-support）

上のマルチターゲット構成はローカルにサーバーの版をミラーする場所を与えます。
`--generate-sync-support`（quicker.json の `GenerateSyncSupport`・GUI では対象 DB を両方選んだときに現れる「双方向同期の支援コードを生成する」チェック）は、その 2 つを実際に同期させる仕掛けを、サーバーを正として生成します。

前提は次の 3 つで、どれかが欠けると生成時エラーになります。

- 実効方言が `sqlserver`（サーバー）と `sqlite`（ローカル）のちょうど 2 つであること
- QuickER 版 Repository の実装を生成すること
- 同期可能なテーブル（Repository 契約が生成される、つまり単一の主キー列を持つテーブル）が 1 つ以上あること

**同期対象はその全テーブルで、`rowversion` 列の有無は対象かどうかではなくモードを決めます。**
列を持つテーブルは増分ダウンロードと版ガード付きの送信（この節の既定の話）です。
持たないテーブルは[後勝ちモード](#版なしテーブルと後勝ちモードsyncmodelastwritewins)専用です。
拾われたテーブルは生成時の Info 診断に外部キーの順で一覧され、版なしのものはそこで名指しされます。
rowversion 列が両者で何を意味するかは[マルチターゲットでの rowversion 列](#マルチターゲットでの-rowversion-列)にあり、この節はその上に載る仕掛けの話です。

**名前がスキーマ修飾のテーブル（名前に `.` を含むもの）は対象から外し、Warning で名指しします。**
SQLite ではそのテーブルが別の DB のテーブルになり、変更を記録するトリガーを付けられないためです。
図で「同期の対象にしない」の印を付けたテーブルも対象から外し、Info 診断で名指しします（[同期から外すテーブル](#同期から外すテーブル)）。
同期できるテーブルが 1 つも残らなければ、上の生成時エラーになります。
主キーが固定長の文字列型（`nchar` / `char`）なら、Warning で名指しして可変長の型を勧めます（[既知の割り切り](#既知の割り切り)）。

### 全体像

ローカルとサーバーに置くものと、その間の流れは次のとおりです（詳しくは[どこに何を作るか](#どこに何を作るか)）。

```mermaid
flowchart LR
  app["アプリ（Repository・生 SQL）"]
  subgraph loc["ローカル（SQLite）"]
    rows["同期するテーブルの行"]
    trg["同期するテーブルに張るトリガー"]
    st["状態の表：quicker_sync_state・quicker_sync_row（行の状態）・quicker_sync_table（再開点）"]
  end
  eng["同期エンジン"]
  subgraph srv["サーバー（SQL Server）：追加スキーマなし"]
    sv["同期するテーブル"]
  end
  app -->|書き込み| rows
  rows -->|どの書き込みでも発火| trg
  trg -->|変更を記録する| st
  st -->|未送信の変更| eng
  eng -->|送信| sv
  sv -->|取得| eng
  eng -->|"サーバーの行を適用する（記録しない）"| rows
  eng -->|行の状態と再開点| st
```

`SyncAsync` 1 回の流れは次のとおりです（詳しくは[組み立て方](#組み立て方)と[競合](#競合)、塊ごとに確定する取得は[大きな取得](#大きな取得)）。

```mermaid
flowchart TD
  up["1. 送信（挿入・更新は親のテーブルから、削除は子のテーブルから、巡に分けて）"]
  fetch["2. 取得（取得の上限を 1 つ取り、テーブルどうしで共有する）"]
  subgraph apply["3. ローカルの 1 つのトランザクションで適用"]
    direction TB
    prop["全部のテーブルの削除伝搬（PropagateDeletes のとき）"] --> write["サーバーの行を書く"] --> fk["外部キーを確かめる"] --> anchor["テーブルごとの再開点を保存する"]
  end
  blob["4. 無制限バイナリ列の写し（列を運ぶ実行だけ）"]
  up --> fetch --> apply --> blob
```

### どこに何を作るか

サーバー側には追加スキーマを一切作りません。
ローカルには状態の表 3 つと、同期するテーブルに張るトリガーを作ります。
作るのは、登録が包んだ接続ファクトリで接続が初めて開いたときです（[ローカル編集の捕まえ方](#ローカル編集の捕まえ方)）。

| 作る物 | 持つもの |
|---|---|
| `quicker_sync_state` | 1 行：書式の版・この DB の印・エンジンが適用している間に立てる印・変更に番号を振る連番 |
| `quicker_sync_row` | 状態を持つ行ごとに 1 行：未送信の変更があるか・その変更が削除か・書いた無制限バイナリ列・変更の番号・最後にそろったサーバーの版・サーバーがその行を知っているか・まだサーバーから写す無制限バイナリ列と、行が別のキーへ移ったときはその列を写す元のサーバーのキー |
| `quicker_sync_table` | 同期するテーブルごとに 1 行：再開点 |
| トリガー | 同期するテーブルごとに、挿入・更新・削除に 1 つずつと、除外した無制限バイナリ列ごとに 1 つ。変更を `quicker_sync_row` に記録する |

QuickER のスキーマ取込と差分同期（SQLite）は、名前が `quicker_sync_` で始まるテーブルを対象にしません（図に取り込まず、削除の差分にも出しません。[取込が見ている範囲](database.ja.md#取込が見ている範囲)）。
`quicker_sync_` は予約の前置きなので、自分のテーブルの名前に使わないでください。

**再開点はテーブルごとに保存し、ローカルの行からは導きません。**
同期も洗い替えも適用する行と同じトランザクションで書きます。
適用が保留にした行を越えては進めないので、その行は次の取得でもう一度降りてきます。

取得の上限は `MIN_ACTIVE_ROWVERSION()` で、1 回の取得ごとに 1 回だけ取り、その実行の全部のテーブルで共有します。
後からコミットされた行が、先にコミットされた行より小さい版を持ち得るためです。
「現在の最大値まで」で読むと未コミットの行を跨いで読み飛ばし、二度と戻ってこられなくなります。

### 組み立て方

```csharp
services.AddGeneratedSqlServerRepositories(serviceKey: "server", sqlServerConn);
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);
services.AddGeneratedSyncSupport(serverServiceKey: "server", localServiceKey: "local");

// ローカルのリポジトリはそのまま使う。同期するテーブルへの書き込みはトリガーが記録する
var local = provider.GetRequiredKeyedService<ICustomerRepository>("local");

using var scope = provider.CreateScope();
var result = await scope.ServiceProvider.GetRequiredService<SyncEngine>().SyncAsync(cancellationToken: ct);

if (result.HasConflicts)
{
    foreach (var conflict in result.Conflicts)
    {
        // conflict はテーブル・キー・操作・理由・両者の行を持つ
    }
}
```

DI 登録は 2 つの半分に分かれており、サーバー側の半分をどちらにするかだけで転送経路が決まります。

| 呼び出し | 登録されるもの |
|---|---|
| `AddGeneratedSyncEngine(localServiceKey, excludeFromSync)` | ローカル側の半分。ローカルの接続ファクトリを包み、接続が開くたびにトリガーと状態の表を確かめて足りなければ作るようにし、テーブルごとの記述子の上にエンジンを登録する |
| `AddGeneratedDirectSyncSources(serverServiceKey)` | サーバー側の半分（このプロセスが持つ DB 接続で読む） |
| `AddGeneratedHttpSyncSources(baseAddress)` / `(httpClientFactory)` | サーバー側の半分（HTTP 越しに読む。下記） |
| `AddGeneratedSyncSupport(serverServiceKey, localServiceKey, excludeFromSync)` | 上の 2 つを合わせた全直結構成（両方の DB が同一プロセスから届く、いちばん多い形） |

**ローカルのリポジトリは `AddGeneratedSyncEngine` より前に登録します。**
`AddGeneratedSyncEngine` は、そのキーのローカルの接続ファクトリの最後の登録を包んだものへ置き換えます。
元の登録の作り方と寿命はそのまま保ちます。
ローカルの接続ファクトリが登録されていなければ、登録の時点でキーを名指しした例外になります。
後から接続ファクトリを登録し直すと、エンジンの解決の時点で `InvalidOperationException` で断ります。
その接続ファクトリの接続は確認を通らずに開き、ローカルの変更が記録されないためです。
`excludeFromSync` には、図で外したテーブルに加えて、この登録が外すエンティティ型を渡します（[同期から外すテーブル](#同期から外すテーブル)）。

キー引数はいずれも `null` を受け取れます。
これは「値が null のキー」ではなく、非 keyed の通常登録を指します（keyed 登録は null キーを取れないため、両者が衝突することはありません）。
サーバー側の半分を呼び忘れても気づかないうちに壊れることはなく、エンジンの解決がソース不在で失敗します。

1 回の実行は送信が先、取得が後です。
テーブルは外部キー順（書き込みは親から・削除は子から）で巡ります。
つまみは `SyncOptions` です。

| オプション | 既定 | 意味 |
|---|---|---|
| `Mode` | `Versioned` | ランの意味論。既定は、版ありテーブルだけを増分と版ガードで同期し、版なしテーブルには触れない。`LastWriteWins` は[後勝ちモード](#版なしテーブルと後勝ちモードsyncmodelastwritewins) |
| `ExcludedEntityTypes` | 空 | 今回のランから外すエンティティ型。記録は続き、次の対象ランで送られる（ずっと外すのは図の「同期の対象にしない」の印、ある構成だけで外すのは `excludeFromSync` で、どちらも記録も止める）。エンジンが同期しない型の指定は `ArgumentException` |
| `DownloadBatchSize` | 500 | サーバーへの 1 回の要求で取得する行数 |
| `DownloadRowLimit` | 300,000 | 実行のテーブルに未送信の変更があるとき、1 回の取得で降ろせる行数。超えると何も適用せずに `SyncDownloadTooLargeException` を投げる（[大きな取得](#大きな取得)） |
| `PropagateDeletes` | `true` | サーバーから消えたキーのローカル行を削除するか。判定はキー全比較で、取得と適用の 1 回ごとにサーバーの各テーブルをキーだけ走査するコストがかかるため、テーブルが大きいときは off にして低頻度で回す。未送信の変更を持つ行と、ローカルの行が参照している行は対象外（下記）。同期するテーブルへの書き込みはどの入口からでもトリガーが記録するので、ローカルだけに置く行は図で同期の対象にしないテーブルに置く |
| `ConflictPolicy` | `Collect` | サーバーと衝突したローカル変更の扱い（[競合](#競合)） |
| `IncludeUnboundedBinary` | `false` | 行の転送から外れる無制限バイナリ列も運ぶか（[無制限バイナリ列](#無制限バイナリ列)）。除外列を持たない生成物では意味を持たない |

実行結果は `SyncResult` が報告します。

| メンバー | 意味 |
|---|---|
| `Uploaded` | サーバーへ届いたローカル変更 |
| `Downloaded` | ローカルへ適用したサーバー行 |
| `DeletedLocally` | サーバーにキーが無くなったため削除したローカル行 |
| `Discarded` | 送らずに捨てた変更。送るものの無い変更・`ServerWins` が捨てた変更・捨てる印を付けた変更 |
| `Conflicts` / `HasConflicts` | 送れなかったローカル変更（未送信のまま残る） |
| `Truncations` / `HasTruncations` | 取得が書かずに保留したサーバーの行：親が無い行・一意な値を置けない行・この端末で作ってサーバーがまだ知らない行をキーに持つ行（[競合](#競合)を参照） |
| `LocalRowChanges` | 実行が変更を捨てたローカルの行と、その理由（下記） |

**`LocalRowChanges` は、実行が変更を捨てたローカルの行を名指しします。**
`Discarded` の件数は捨てた変更の数を示しても、どの行かは示しません。
また、それらの行はサーバーの変更が降りてこないのにローカルで変わります。
行は理由ごとに 1 件ずつ、`SyncLocalRowChange`（テーブル・テキスト形のキー・理由）として並び、`Discarded` の件数にも含まれます。

| `SyncLocalRowChangeReason` | 実行がしたこと |
|---|---|
| `DiscardedByServerWins` | その行の未送信の変更を捨て、サーバーの内容で戻した（サーバーに行が無ければ、削除伝搬に任せた）。`ServerWins` の実行・[捨てる口](#未送信の一覧と破棄)が印を付けた行・前の実行から持ち越した `ServerWins` の決定（[競合](#競合)）のどれでもこの理由になる |

入れるのは `SyncAsync` だけです。
`UploadAsync`・`DownloadAsync` は件数だけを返し、一覧を持ちません。
`SyncAsync` が例外で終わっても、それまでにしたことは済んでいます。
それまでに変えた行は例外の `Data` の `SyncEngine.LocalRowChangesDataKey` に `IReadOnlyList<SyncLocalRowChange>` として入ります。
例外の型は変わりません。

**送った行は、サーバーが受け取ったその場で 1 行ずつ決着させます**（ラン末尾にまとめてではありません）。
サーバーが書き戻した版がその行の基準の版になり、ローカルの行の版の列もその場でサーバーの版になります。
未送信の印を外すのは、行の変更の番号が送る前に読んだものと同じときだけです。
そのため、送っている間にアプリが書いた変更は未送信のまま残ります。
途中で落ちた送信でも、決着させた行は決着したままです。
サーバーが受け取ったのにまだ決着させていない行は未送信のまま残り、次のランが前の基準の版でもう一度送ります（[既知の割り切り](#既知の割り切り)）。

**削除伝搬は未送信の変更を持つ行に手を出しません。**
未送信の変更を持つ行は残します。
同じ実行が競合として報告したばかりの行も含みます。
これが、`Collect` が「サーバーにその行が無い」種類の競合を、行を消すことでサーバー側の勝ちとして知らせずに決着させてしまわない理由です。
変更が決着すれば（送信成功・破棄のどちらでも）、削除伝搬はその行をほかの行と同じに扱います。
同期するテーブルへの書き込みは、どの入口からでもトリガーが記録するので、生 SQL で書いた行も同じに守られます。

**削除伝搬はローカルのどの行からも参照されていない行だけを消します。**
サーバーに無い行でも、ローカルの行が参照している間は残します。
参照する行は同じテーブルの行でも別のテーブルの行でもよく、別のテーブルが同期対象かどうかも問いません。
こうして残した行はその親も順に残し、参照が無くなった後の実行で消えます。
サーバーで一緒に消えた同じテーブルの親子は、1 回の実行で消えます。
削除伝搬は適用のトランザクションの中で、全部のテーブルについて、サーバーの行を書く前に走ります。
サーバーが消した行は、サーバーの行が入る前に消えるので、サーバーが別のキーで同じ一意な値の行を作り直していても、ここで古い行とぶつかりません。

**送信は、外部キーと一意制約が求める順に並べ替えます。**
テーブル単位では、挿入・更新は親から、削除は子から送ります。
テーブルの中は変更の順で送るので、自分自身を参照するテーブルでは親が先になりません。
そこで、送信は巡に分けて送ります。
外部キーか一意制約で断られた書き込みは、前の巡でどれかの書き込みが通っていれば（テーブルも段も問わない）、次の巡でもう一度送ります。
通った書き込みが道を空けたかもしれないからです。
たとえば、前の行が取る一意な値を手放す別の行の更新や、削除を断られた行の最後の子の付け替えです。
何も断られないランは 1 巡で終わります。
どの書き込みも通らなくなってもまだ断られるものだけを報告します（後勝ちの `ServerWins` のランなら決着させます）。

1 件の変更を送った結果は 2 通りではなく 3 通りで、`Uploaded` / `Discarded` / `Conflicts` がちょうどその 3 つです（送った、送るものが無かった、断られた）。
真ん中をどちらかへ畳むと、何も送っていないのに「変更を届けた」と報告することになります。
`Uploaded` と `Discarded` が数えるのは行です（オフラインで何度も編集した行は、最新の内容を持つ未送信の 1 行です）。

### 同期から外すテーブル

**テーブルを同期から外す道は、図の「同期の対象にしない」の印です**（[プロパティの編集](er-editor.ja.md#プロパティの編集)）。
印のテーブルは、その図から生成するどの構成でも同期の支援から外れ、生成時の Info 診断で名指しされます。
通常のテーブルとしては生成され、DDL 生成とスキーマ同期は印の無いテーブルと同じに作ります。
記述子を持たないので、どのランのアップロード・ダウンロード・削除伝搬・洗い替えの置き換えにも入りません。
トリガーも張らないので、その行はどのリポジトリから書いても記録されません。
そのテーブルを通るグラフ保存でも、保存がカスケードで書く同期対象の行（印の親の下に足した子など）は記録されます（子のテーブルにトリガーがあるためです）。
その行が同期するテーブルを参照していれば、参照先の行を消すことになる洗い替えは断ります（[ローカル DB の作り直し](#ローカル-db-の作り直しrefreshasync)）。
DB が持つ外部キーで印のテーブルを参照する同期対象のテーブルは、Warning で名指しします。親の行は運ばれないので、各端末とサーバーがほかの手段で同じ親の行を持つ必要があります。

**以前は同期していたテーブルに印を付けると、残り物を片付けます。**
包んだ接続ファクトリで最初に開く接続が、印のテーブルから名前が `quicker_sync_trg_` で始まるトリガーと、そのテーブルについて記録した行の状態と再開点を落とします。未送信の変更も一緒に消えます。
利用者が張ったトリガーは残ります。
片付けが済めば、後の接続はこれまでどおり速い道を通ります。

**`excludeFromSync` は、図を変えずにある構成だけでテーブルを外します。**
生成コードを共有する複数のアプリのうち 1 つだけが、ほかのアプリが同期するテーブルを手元に置くときに使います。

```csharp
services.AddGeneratedSyncSupport("server", "local", excludeFromSync: [typeof(LocalCacheEntity)]);
```

この形で外したテーブルも、印のテーブルと同じくランから外れ、トリガーを張られません。
違うのは、前の登録が張ったトリガーが残ることです（ほかの構成がまだそのテーブルを同期しているかもしれないためです）。
トリガーはそのテーブルへの書き込みを記録し続けますが、その変更は送られません。
ほかのどこにも数えられません。
降ろす行の上限と洗い替えは範囲のテーブルの未送信だけを数え、未送信の一覧と捨てるメソッドはエンジンのテーブルだけを扱います。
記録を止めるにはそのトリガーを消します（[ローカル編集の捕まえ方](#ローカル編集の捕まえ方)を参照）。
同期対象でない型・図ですでに外した型の指定と全テーブルの除外は、最初のランではなく登録時に `ArgumentException` で拒否されます。
`SyncOptions.ExcludedEntityTypes` はこれと高度が違い、今回のランから外すだけです（トリガーは記録を続け、次の対象ランが溜まった分を送ります）。

### HTTP 越しにサーバーへ届く

`--generate-sync-support` と [`--generate-remote-services`](#リモートサービス--generate-remote-services) を併用すると、DB 接続の代わりに HTTP でサーバーへ届くクライアントが加わります。
どちらに差し替えても変わるのは登録 1 行だけです（エンジンはどちらでも同じ `ISyncServerSource<TEntity, TKey>` を解決するためです）。

```csharp
// クライアント側: ローカルは DB 接続のときと同じ・サーバー側の半分だけが HTTP になる
services.AddGeneratedSqliteRepositories(serviceKey: "local", sqliteConn);
services.AddGeneratedHttpSyncSources("https://example.com/quicker");   // HttpClient ファクトリ版もある
services.AddGeneratedSyncEngine(localServiceKey: "local");

// サーバー側: 通常の Repository ＋ エンドポイントが答えるためのソース ＋ エンドポイントのマップ
services.AddGeneratedSqlServerRepositories(sqlServerConn);
services.AddGeneratedDirectSyncSources(serverServiceKey: null);
app.MapGeneratedRemoteEndpoints(RemoteAccess.RequireAuthorization);
```

直結の構成の `"server"` の Repository と違い、ここではクライアントのサーバーの側にキーがありません（クライアントが登録するのは差分ソースだけで、1 つのコンテナが持つエンジンは 1 つなので、差分ソースには keyed 版がありません）。
リモートの Repository でもサーバーに対して読み書きするクライアントは、それを `"server"` で登録します（[デスクトップアプリで接続先を切り替える](#デスクトップアプリで接続先を切り替える)）。

既存のエンドポイントグループへ `POST {prefix}/{エンティティ}/…` の 4 本が加わります：`SyncCeiling` / `SyncChanges` / `SyncKeys` と、版なしテーブルにだけマップしてキー順の走査に答える `SyncPage` です。
これは差分ソースの薄い remoting で、各ハンドラは DI から `ISyncServerSource<,>` を解決して呼ぶだけです。
意味論の実装は 1 つを両経路が共有します。
この登録は `MapGeneratedRemoteEndpoints` がマップ時に同期対象テーブルごとに検査します。
そのため `AddGeneratedDirectSyncSources` を呼び忘れたサーバーは、正常に起動して CRUD を全部答えたうえで最初の同期でだけ落ちるのではなく、起動時に足りないソースを名指しして失敗します。
グループのメンバーなので、マップ時に選んだ `RemoteAccess.RequireAuthorization`（やグループへ後付けしたポリシー）はそのまま効きます。
送信は新しい経路を作らず、既存の CRUD と保存エンドポイントを通ります（`ConcurrencyMode` は既に転送され、版の競合は 409 として返ります）。

サーバーはクライアント別の状態を持ちません。
再開点はリクエストの anchor、上限は ceiling として毎回送られます。
その裏返しとして上限は呼び出し側の値であり、再開点の保証は「その回の取得で `SyncCeiling` が返した値をそのまま送り返す」限りで成り立ちます。
自前で大きな ceiling を送ると、その下で実行中のトランザクションの行を恒久的に読み飛ばします。
バッチサイズが 0 以下なら 400 で拒否し、上限は設けていません。
取り放題を止めるのは、グループの認可の仕事だからです。

同期の要求と blob の写しは、生成クライアントのほかの要求と同じ HttpClient の設定に従うので、[HTTP/2 で使う](#http2-で使う)のとおりに HTTP/2 を設定すれば、これらも HTTP/2 になります。

失敗した実行は、転送が投げたままの失敗を報告し、`WriteOutcomeUnknownException` は投げません：書き込みの答えが失われたとき、エンジンは変更を未送信のまま残して内側の失敗を報告するので、サーバーに届かなかったかは `RemoteConnectivity.IsUnreachable` で分かります。
どの失敗の後に同期を流し直しても、変更を 2 回書きません：変更は未送信のまま残り、ほかの変更と同じ規則でもう一度送られるので、サーバーがすでに受け取っていた変更は[競合](#競合)のとおりに報告されるか決着します。

### ローカル編集の捕まえ方

**同期するテーブルに張るトリガーが、ローカルの書き込みをすべて記録します。**
変更の記録（`AddGeneratedSyncEngine` が同期するテーブルに張るトリガー。[どこに何を作るか](#どこに何を作るか)を参照）は、どの入口の書き込みも記録します：Repository の直接の書き込み、グラフ保存、`BulkInsertAsync`、ストリーミングアクセサ、生 SQL（`ExecuteSqlAsync` と `Query().ExecuteDeleteAsync` も含みます）。
どの経路で変えた行も次の実行でサーバーへ届きます。

**記録は書き込みと一緒にコミットされ、一緒に戻ります。**
トリガーは書き込みの文の中で動くので、記録は同じトランザクションに入ります。
失敗した書き込みは記録を残しません。

グラフ保存が削除として記録するのは、DB から実際に消した行だけです。
保存が書かなかった新しい子の DELETE はどの行にも当たらないので、トリガーが動きません。

主キーを変える更新は 2 つのキーを記録します：新しいキーの行と、古いキーの削除です。
新しいキーは除外した無制限バイナリ列をすべて名指すので、行の blob も一緒に送られます。
例外は、古いキーがまだサーバーから写していなかった列のうち、その後この端末が書いていない列です。
その列は写し待ちのまま新しいキーへ移り、写す元のキーも一緒に移ります（[無制限バイナリ列](#無制限バイナリ列)）。

記録しない書き込みが 1 つあります：`REPLACE`（`INSERT OR REPLACE`・`UPDATE OR REPLACE`）が一意制約のために消す、別の行の削除です。
`recursive_triggers` が切（既定）の間、SQLite はその行の削除のトリガーを動かしません。

**トリガーは包んだ接続ファクトリの接続が開いたときに張られます。**
`AddGeneratedSyncEngine` はローカルの接続ファクトリを包み、そこから渡す接続は開くたびにトリガーを確かめて、足りなければ張ります（張ってあれば、確かめは短い読み取り 1 回です）。
ほかの道で開いた接続（自前の `ISqlExecutor`・生成コードの外の接続）は確かめませんが、トリガーが張ってあれば、その書き込みも記録されます。
手で組んだエンジンは最初の実行の前に `SyncLocalTracking.Ensure` を呼びます。

包んだ接続でテーブルを作り、同じ接続のまま書いた行は記録されません。
そのテーブルのトリガーは次に開く接続で張られ、その接続から書き込みが記録されます。
同じく、同期するテーブルを作り直した後、包んだ接続がもう一度開くまでの外からの書き込みは記録されません。

**適用はローカルの Save フックを通りません。**
エンジンはサーバーの行を Repository を通さずに書くので、同期が降ろした行にはローカルの Save フックが走りません。
その行に要る処理は同期の後に行ってください。

**同期するテーブルに利用者が張ったトリガーは、エンジンの書き込みでも動きます。**
同期するテーブルへ書くトリガーや、動いた行を書き換えるトリガーは、エンジンが書く行（同期・洗い替えが降ろす行と、`SyncLocalTracking.WriteUntrackedAsync` が書く行）でも書きます。
その間の書き込みは記録されないので、そうしたトリガーが書いた内容はこの端末にだけ残り、サーバーへ届きません。
エンジンは、それらを書く間だけ状態の表 `quicker_sync_state` の列 `applying` を 1 にし、ほかの書き込みには 0 が見えます。
この列は利用者のトリガーが読む固定の契約です。
アプリの書き込みにだけ動かしたいトリガーは、`WHEN` でこの列を確かめます。

```sql
CREATE TRIGGER items_audit AFTER UPDATE ON items
WHEN (SELECT applying FROM quicker_sync_state) = 0
BEGIN
    INSERT INTO item_audit (item_id, changed_at) VALUES (NEW.id, CURRENT_TIMESTAMP);
END;
```

接続が開くときの確認が張り直すのは名前が `quicker_sync_trg_` で始まるトリガーだけなので、利用者のトリガーは残ります。

**図で同期の対象にしないテーブルにはトリガーを張らず、前の生成が張ったトリガーも落とします。**
開く接続が、そのテーブルの `quicker_sync_trg_…` の名前のトリガーと、そのテーブルについて記録した行の状態を確かめて落とします（[同期から外すテーブル](#同期から外すテーブル)）。

**構築時に除外したテーブルにはトリガーを張りません。**
`AddGeneratedSyncEngine` の `excludeFromSync` 引数で名指ししたテーブルは記録しません。
前の登録が張ったトリガーは残って記録を続けますが、その記録はどの実行も読まず、[未送信の一覧](#未送信の一覧と破棄)にも捨てる口にも出ません。
止めるときは `DROP TRIGGER` で落としてください（名前は `quicker_sync_trg_` で始まります）。

**同期するテーブルの名前を変えたら、洗い替えが要ります。**
トリガーは新しい名前のテーブルへ付け替わりますが、それまでの記録は古い名前のまま残ります。
大文字小文字だけを変える名前の変更も同じです。
古い名前で記録した未送信の変更は、一覧にも出ず、送られもしません。
洗い替えまでの同期は、競合を報告せずに、その行をサーバーの行で上書きし、送っていない挿入を削除伝搬で消します。
同期するテーブルの名前を変えたら、[洗い替え](#ローカル-db-の作り直しrefreshasync)を 1 回流してください。

### 記録させずに書く

**`SyncLocalTracking.WriteUntrackedAsync` は、変更の記録に残さずに、同期するテーブルへ書きます。**
トランザクションの外の開いた接続を受け取り、その接続の 1 つのトランザクションの中で、トリガーが見る印を立て、`write` を流し、印を戻してコミットします。
`write` が書いたものは未送信の変更にならず、前からある記録（未送信の行とその変更の連番）もそのまま残ります。

```csharp
// localConnectionFactory: the local database's ISqlConnectionFactory, resolved from DI
await using var connection = new SqliteLocalRowStore(localConnectionFactory).CreateDedicatedConnection();
await connection.OpenAsync(ct);

await SyncLocalTracking.WriteUntrackedAsync(
    connection,
    async (c, token) =>
    {
        await using var command = c.CreateCommand();
        command.CommandText = "UPDATE notes SET body = 'imported' WHERE id = 1";
        await command.ExecuteNonQueryAsync(token);
    },
    ct);
```

ほかの接続から、印が立って見えることはありません。
コミットまでの間、ほかの接続の読み取りは待たずに前の内容を読み、書き込みはコミットまで待って（busy timeout の範囲で）からいつもどおり記録されます。

`write` が例外を投げたとき・取り消されたとき・コミットが失敗したときは、例外を外へ出す前にトランザクションを巻き戻すので、書いたものは何も残りません。
プールする接続を渡してもかまいませんが、`ILocalRowStore.CreateDedicatedConnection` の接続（プールしない）のほうが安全です：巻き戻し自体が失敗しても、その接続を閉じれば書き込みのロックが外れます。

`write` の中では次を守ってください。

- 渡された接続だけで、SQL か `ILocalRowStore` で書きます。
  生成の Repository と `ISqlExecutor` は自分の接続を開くので、その書き込みはこのトランザクションのロックを busy timeout まで待ってから失敗します。
- トランザクションを始めない・終わらせない（SQL で始めて終えるセーブポイントはかまいません）。
- 接続を閉じない。
- `WriteUntrackedAsync` をもう一度呼ばない・同期を流さない。

外部キーは渡した接続の設定どおりに検査されます。

`WriteUntrackedAsync` は、接続が開いていないかすでにトランザクションの中にあるとき（何も変えません）・DB に変更の記録の仕組みが無いとき・`write` が接続を閉じたとき（何もコミットしません）に `InvalidOperationException` を投げます。

こうして書いた行のうち、サーバーに無いキーの行は削除伝搬を流す次の実行で消えます。
サーバーにもある行は、最初の同期か洗い替えが状態を付けるまで、行の状態を持ちません（[既知の割り切り](#既知の割り切り)を参照）。

### 同期の実行中の書き込み

同期の実行中も、アプリはローカル DB へ書き込み続けられます。
たとえば、裏で同期を流しながら画面の編集を受け付ける構成です。
エンジンはプロセスの中で独自の書き込みのロックを持ちません。
書き込みは SQLite のファイルのロックと、各接続の busy timeout（生成の接続ファクトリが接続を開くたびに設定します）で待ちます。

**エンジンが書き込みのロックを持つのは、トランザクションの間だけです。**
ロックを取るのは、適用（降りた行を 1 回で全部適用するときは 1 つのトランザクション）・送った行ごとの決着・行ごとの blob の写し・捨てる印を立てるときです。
その間のトランザクションの外ではロックを持たないので、実行がサーバーを待っている間、ほかの書き込みは待ちません。

これらのトランザクションの最中に来た書き込みは、終わるまで待ちます。
降りた行を 1 回で全部適用するときのロックの時間は、降ろす行の数に比例します。
未送信の変更が無い、より大きな取得は塊ごとに適用し、書き込みが待つのは塊 1 つ分のトランザクションほどです（[大きな取得](#大きな取得)を参照）。

**実行の最中にアプリが書いた行は、未送信のまま残ります。**
エンジンはそうした書き込みを行の変更の連番で見分けます。
行を送っている間の編集は失われず、取得から適用までの間に作った・編集した行は、ローカルの内容を残し、削除伝搬でも消えません。

**同じ DB への実行はプロセスの中で 1 本ずつ流れます。**
`SyncAsync`・`RefreshAsync`・`UploadAsync`・`DownloadAsync` と捨てる口は、DB のファイルごとのロックを取り、後から来たほうが待ちます。
未送信の一覧は実行を待ちません（[未送信の一覧と破棄](#未送信の一覧と破棄)を参照）。
ほかのプロセスの実行とは、1 本ずつにそろえません（[既知の割り切り](#既知の割り切り)を参照）。

**Save フックの中から同期を始めないでください。**
保存はフックが動いている間も書き込みのロックを持っているので、同期の最初の書き込みはそのロックを接続の busy timeout まで待ってから失敗し、何も残しません。
生成の接続ファクトリは busy timeout を接続文字列の `Default Timeout`（指定しなければ 30 秒）から取ります。
同期は保存が戻ってから始めてください。

包んだ接続ファクトリの読み取り専用の接続は、変更の記録がそろっていれば開けます。
例外は、コミットされた書き込みがトリガーの見る印を立てたまま残した DB で、印を戻すには書き込みが要るので断られます。

取得の前に読んだ実体を取得の後に保存したときの扱いは、[取得の前に読んだ実体の保存](#取得の前に読んだ実体の保存)を参照してください。

### 無制限バイナリ列

`--generate-sync-support` と [`--exclude-unbounded-binary-columns`](#無制限バイナリ列の除外excludeunboundedbinarycolumns) は併用できます。
同期対象テーブルにある除外列は生成時に Info 診断で名指しされます。
名指しする理由は、同期が読み書きする「行」にそれらの列が入っていないためです（差分取得の SELECT は残りの列を明示列挙し、UPDATE は除外列に触れません）。

既定（`IncludeUnboundedBinary = false`）ではその帰結が 3 つあり、意外なのは 3 つ目です。

- サーバーから降りてきた行には、blob が入っていません。
- サーバーへ上げる行にも、blob は載りません。
- 受け取り側に既にある blob は残ります（更新は除外列に触れないためです）。
  **ただし、その側にとって新しい行には残す中身が無く、列は空のまま届きます。**
  「blob は温存される」は既にある行についてだけ真で、降りてきたばかりの行では偽です。
  空のローカル DB への初回同期では、したがって blob はすべて空になります。

`SyncOptions.IncludeUnboundedBinary` を立てると、行の転送のあとに列を 1 本ずつ、両方向でコピーします。

```csharp
var result = await engine.SyncAsync(new SyncOptions { IncludeUnboundedBinary = true }, ct);
```

コピーは一時ファイルを経由するため、どちらの側も blob をメモリへ載せません。
読みは渡されたストリームへ押し出し、書きは渡されたストリームから引き出す形なので、両者を繋ぐには間に何かが要ります。
ファイルなら、書き込みが前もって必要とする長さもそのまま得られます。
このファイルは OS の一時フォルダ（`Path.GetTempPath()`）に作られ、列を書き終えた時点で削除されます。
機密の blob を扱う場合は知っておく必要があります。
[ストリーミングアクセサ](#無制限バイナリ列の除外excludeunboundedbinarycolumns)のファイル糖衣は置き場所を呼び出し側が選ぶのに対し、ここは自動で、blob が暗号化されないままディスクへ落ちる唯一の箇所です。
HTTP 経路では[ストリーミングアクセサ](#無制限バイナリ列の除外excludeunboundedbinarycolumns)が使う既存のエンドポイント `GET`/`PUT`/`DELETE {prefix}/{エンティティ}/{列名}?id=` をそのまま使うため、新しいルートは増えません。

列を別々にコピーすることから、2 点が従います。

- **コピー元が NULL なら、コピー先も NULL にします。**
  この機能の目的は両側を揃えることなので、サーバー側に blob が無い行は、ローカルの blob を残さず消します。
- **blob を送った後に、サーバーの版を読み直します。**
  blob の書き込みも行への書き込みなので、サーバーの版は挿入・更新が返した値よりさらに進みます。
  読み直した版を行の基準の版にするので、後で降りてくる行は、サーバー側の変更として適用されず（blob を降ろし直すこともなく）、この端末自身の書き込みと分かります。

**blob だけの書き込みも記録されます。**
`Write{列}Async`・ファイル糖衣・その列の生 SQL の `UPDATE` で書いた blob も、ほかの書き込みと同じくトリガーが記録します。
したがって「blob しか変えていないオフライン編集」もサーバーへ届きます。
記録は `IncludeUnboundedBinary` に依存しません（何を送るかは送信時の判断で、生成時には決まらないためです）。
既定のまま同期すると、行だけが送られ、行の決着で書いた列の記録も消えるので、後で列を運ぶ実行もその列を送りません。

**送るのは、この端末が書いた列だけです。**
行の状態は、前に送ってから書いた無制限バイナリ列を記録します。
挿入は全部、1 本の列の書き込みはその列、通常列の更新はどれも記録しません。
列を運ぶ実行は、その行が名指しする列だけを送ります。
列を運ばない実行で降りてきた行はこの端末に blob を持たず、その通常列を編集しても、空の列でサーバーの blob を上書きしません。
例外は、サーバーが挿入として受ける行です。
通常の挿入と同じく、すべての列を送ります。
オフラインで挿入した行や、サーバーで消された行をローカルの編集で戻すとき（`LocalWins`・後勝ち）がこれに当たります。
そうしないと、サーバーは blob の空な行を作ります。
行が入った後で blob の送信が失敗しても、blob は送るべきものとして残ります。
先に行がすべての列を名指すようにしておくので、サーバーに行を見つけて更新する次の実行も、すべての列を送ります。

**別のキーへ移した行は新しいキーで blob を送ります。**
主キーを変える更新は新しいキーにすべての列を名指させます。
サーバーにそのキーの行があれば、そこにあるのは別の行の blob だからです。
移した行がまだサーバーから写していなかった列（写しがまだ降りていない列）は、この端末に行の内容を持っていません。
そこでその列は写し待ちのまま新しいキーへ移り、写す元のサーバーのキーも一緒に移ります。
列を運ぶ実行は何かを送る前に、まだ残っている古いキーのサーバーの行からその列を写し、新しいキーで送ります。
写しが失敗すると、何も送らずにその実行は終わり、後の実行がもう一度写します。
古いキーのサーバーの行がもう無ければ、ローカルの値を送ります。
列を運ばない実行は写しません（[既知の割り切り](#既知の割り切り)）。

**版のガードを外した上書きは送らなかった blob のコピーを負います。**
`LocalWins` と後勝ちのランは版のガードなしでサーバーの行を上書きします。
更新はサーバーの blob に触れないので、そこにはほかの書き手が書いた、この端末より新しい blob が残っていることがあります。
そのあと降りてくる行はこの端末自身のエコーで、ダウンロードはそこから版しか取りません。
そこで上書きが送らなかった列を、負っているコピーとして記録します（下記）。
列を運ぶ次のランが、その列へ後から書いたローカルの値が無い限り、サーバーの blob を降ろします。

**失敗したコピーは失われずに後で行われます。**
列を運ぶ実行では、適用が書いた行ごとに、サーバーから blob を写す必要があることを行の状態の表へ記録し、適用の後に行ごとの短いトランザクションで写して、写し終えたら記録を消します。
適用はその時点で再開点をそれらの行より先へ進めているので、失敗したコピーを失わないのはこの記録のおかげです：記録は残り、列を運ぶ次の実行が取得の前に写します。
このコピーは行と列ごとに決めます。
この端末で行が消えていればコピー先が無く、サーバーで行が消えていればコピー元が無く（行は削除伝搬に任せます）、未送信のローカル変更が書いた列はこの端末で後から書いた blob なので、サーバーのものでは上書きしません。
3 つとも記録だけを捨てます。
それ以外は、未送信の変更が通常列だけを書いた行も含めて、サーバーの blob を降ろします。
ローカルの blob を捨てる洗い替え（`DiscardLocalUnboundedBinaries`）は、範囲のテーブルの写し待ちを消します。

列を運ぶランが残ったコピーをどう決めるかは次のとおりです。

```mermaid
flowchart TD
  rec["行の状態の表に記録したコピー（行と列ごと。列を運ぶ実行が、取得の前と適用の後に決める）"] --> here{"この端末に行があるか"}
  here -- "無い" --> d1["記録だけ捨てる（コピー先が無い）"]
  here -- "ある" --> srv{"サーバーに行があるか"}
  srv -- "無い" --> d2["記録だけ捨てる（行は削除伝搬に任せる）"]
  srv -- "ある" --> pend{"未送信のローカル変更がその列を書いたか"}
  pend -- "書いた" --> d3["記録だけ捨てる（この端末で後から書いた blob を上書きしない）"]
  pend -- "書いていない（通常列だけの変更も含む）" --> cp["サーバーの blob を降ろし、記録を消す"]
```

アップロードでは blob を送る前に、行の書き込みが返した版を記録します。
そのため blob の送信が失敗しても、行は未送信のまま、その版で守られます。
次の実行はサーバーが受け取った版に対して送り、この端末自身の書き込みとの競合にはなりません。

**エンジンが行を挿入するとき、NOT NULL の値オブジェクトの列には空の値を入れます。**
ランのための行の読み出しは無制限バイナリ列を含まないので、値オブジェクトのエンティティではその列が空（null）で、NOT NULL の列は受け付けません。
ダウンロードの挿入とサーバーへのアップロードの挿入の両方で空の値を入れます。
列を運ばないランで相手側に新しい行が届いたときと同じ状態です。

一意な値を回すために適用が消して入れ直した行は、この端末の blob を保ちます。

代償は「変更行 1 件・列 1 本につき 1 往復」です。
既定を OFF にしているのはこのためで、大きな blob を持つ表の行が頻繁に変わる構成では、毎回その分を払うことになります。

**列を運ぶかどうかは端末ごとに決め、変えないでください。**
列を運ばないランは、上書きが負うコピー（上記）を除いて、動かした行について何も負いません。
blob なしで降りてきた行も、blob なしで送った行も、負っているコピーとして記録されません。
あとで列を運ぶランはそれ以降に変わった行だけをコピーするので、その間に動いた行の blob は両側で食い違ったままになります。
列を運び始める端末や、しばらく運ばずに動かしていた端末は、`IncludeUnboundedBinary` を立てて `RefreshAsync` を実行し、完全な写しから始めてください。

### 競合

知らせずに解決することはありません。
既定のポリシー（`Collect`）では、サーバーと衝突したローカルの変更は未送信のまま残り、テーブル・キー・操作・理由・両者の行を添えて `SyncResult.Conflicts` に返ります。
理由が `MissingOnServer` の場合も含め、ローカルの行はその場に残ります。
ダウンロードは未送信の変更のある行を上書きせず、削除伝搬もその行を消さないためです。

**未送信の変更のある行はローカルの内容を残し、その後ろの行は降りてきます。**
テーブルの再開点が止まるのは、ダウンロードがまだ置けない行の手前だけで、そうした行は 1 行ずつ `SyncResult.Truncations` で報告されます。
テーブルのほかの行は書かれ、止まるのはそのテーブルの再開点だけです（後ろのテーブルは続けて降ろします）。
行をまだ置けない理由は次の 3 つです。

- サーバーの行を書いた後も、参照する親がローカルの DB に無い。
  `MissingParentTableName` が親のテーブルを名指しします。
- 一意な値がローカルの行とぶつかり、残りの行を回転しても置けない。
- そのキーに、この端末が作ってサーバーがまだ知らない行がある。
  ローカルの行はそのまま残り、サーバーの行はローカルの行が決着した後に降りてきます。

```csharp
foreach (var stop in result.Truncations)
{
    // stop.TableName: 再開点が止まったテーブル
    // stop.PendingKeyText: 止まった手前の行のキー
    // 行が、そろえられない親のために保留されたときは、さらに:
    //   stop.MissingParentTableName: その親のテーブル
}
```

**取得が行を保留したときは、もう 1 回だけ取得します。**
取得の上限を取り直し、再開点からもう 1 回取得・適用するので、2 つのテーブルの取得の間にサーバーで書かれた親も同じ同期で降りてきます。
それでも保留した行は報告され、後の同期で降りてきます。

**一意な値を入れ替えた行・回転した行は、1 回の適用で降りてきます。**
同じ適用の中で削除伝搬を先に流すので、サーバーで消えた行の一意な値は、降りてくる行のために空きます。
取得した行の中で、一意な値がぶつかる行はほかの行が進む限り後回しにし、互いの値を持ち合う行は回転させます（消して入れ直します）。
値を空けるために、取得の外の行を読みに行くことはしません。

| `SyncConflictPolicy` | 挙動 |
|---|---|
| `Collect`（既定） | 変更を未送信のまま残して報告する（判断してから再実行） |
| `ServerWins` | `Versioned` のランは何も送らず、範囲のテーブルの未送信の変更を全部捨てて、その各行をサーバーの行で戻す（サーバーにもう無い行は削除伝搬に委ねる）。`LastWriteWins` のランはいつもどおり送り、サーバーが断った変更だけを捨てる |
| `LocalWins` | `ConcurrencyMode.ForceOverwrite` で再送し、サーバー行を上書きする。サーバーに行が無ければ挿入し直す（サーバーで削除された行が、ローカル編集で復活する）。ローカル新規行のキーがサーバーに既にある場合も、同じく上書きで解決する |

サーバーが書き込みを断ったことに由来する理由がもう 3 つあり（外部キーに 2 つ、一意制約に 1 つ）、どのポリシーも、この端末が変えていない行を書いて解決することはしません。
`ServerWins` は、後勝ちのランでも、ローカルの変更をあきらめることでこれを決着させます。
サーバーへの書き込みが失敗したときだけ、その失敗の原因になる状態を確かめて報告するので、何も起きないランでは呼び出しは増えません。
これで説明できない失敗（通信の切断など）は、そのまま例外として投げます。
確かめるのは DB が持つ制約だけです。論理の親・行を参照する論理の外部キー・論理の一意制約では断りを説明しないので、そのような失敗もそのまま例外として投げます。
ユーザー定義の重複チェック（`CollectCustomUniquenessChecks`）が論理の一意制約の名前で報告する違反も数えません。
状態を確かめる読み取りも失敗したときは、書き込みの失敗と確かめる読み取りの失敗をこの順に持つ `AggregateException` を投げます。
変更は未送信のまま残り、次の同期で送り直します。

| `SyncConflictReason` | いつ | 解決の道 |
|---|---|---|
| `ParentMissingOnServer` | 行の書き込みが失敗し、参照する親がサーバーから消えている（この端末で編集している間にサーバーで削除された）。`LocalWins` でも親を復活させずにこれを報告し、後勝ちモードも `ServerWins` 以外ではこれを報告する | `ServerWins` で回す（どちらのモードでも）・行を別の親へ付け替える・ローカルで親を編集して親自身の変更を作る |
| `DeleteRefusedOnServer` | 行の削除が失敗し、サーバーにまだその行があり、サーバーのどれかの行がその行を参照している（多くは別端末が参照する行を足した）。確かめるのは、エンジンが知っている外部キーでその行を参照する、同期するテーブルのサーバーの行。その外の参照するテーブルは確かめず、そうした行が見つからなければ、失敗をそのまま例外として投げる。変更は未送信のまま残り、次の同期で送り直す | `ServerWins` で回す（どちらのモードでも。行と、それを参照するようになった行が戻る） |
| `UniqueValueTakenOnServer` | 行の書き込みが失敗し、ローカルの行でサーバーの一意性を確かめると、一意な値の 1 つを別の行が持っている（その間に別端末が値を取った、またはこの端末が値を空けるために削除した行が、削除が通らずに残っている）。サーバーが SQL Server なら NULL も値として数えるので、同じ一意な構成列に NULL を持つ 2 行目もこれで報告する（[重複の事前チェック](#重複の事前チェックcheckuniquenessasync)を参照）。`LocalWins` でも、別の行から値を奪わずにこれを報告する。別の行の更新が値を空けることがあるので、ランのどの書き込みも通らなくなってから報告する | 値を変える・`ServerWins` で回す（どちらのモードでも） |

ポリシーと競合の種類を組み合わせたときの決着は、上の 2 つの表をまとめると次のとおりです。
`Collect` から `LocalWins` までの 3 列は既定の `Versioned` のラン、最後の列は後勝ちモードのランです。

| 競合の種類 | `Collect` | `ServerWins` | `LocalWins` | `LastWriteWins` |
|---|---|---|---|---|
| その間にサーバーで行が変わっていた（`ModifiedOnServer`） | 変更を未送信のまま残して報告する | 変更を捨て、サーバーの行でローカルの行を戻す | `ForceOverwrite` で再送し、サーバー行を上書きする | 起きない（版を読まずに上書きする） |
| 更新しようとした行がサーバーに無い（`MissingOnServer`） | 変更を未送信のまま残して報告する | 変更を捨てる（戻すものが無く、削除伝搬に委ねる） | 挿入し直す（行が復活する） | 起きない（行が無ければ挿入し、行が復活する） |
| ローカルで作った行のキーがサーバーに既にある（`DuplicateOnServer`） | 変更を未送信のまま残して報告する | 変更を捨て、サーバーの行でローカルの行を戻す | 上書きで解決する | 起きない（`ForceOverwrite` で更新する） |
| サーバーが書き込みを断った（`ParentMissingOnServer` / `DeleteRefusedOnServer` / `UniqueValueTakenOnServer`） | 変更を未送信のまま残して報告する | 変更を捨て、サーバーの内容で行を戻す | 報告する（この端末が変えていない行を書いて解決しない） | `ServerWins` なら決着させ、ほかのポリシーでは報告する |

**`ServerWins` は行をダウンロード任せにせず、自分で戻します。**
ダウンロードが降ろすのは、この端末が最後に見てから版が進んだ行だけなので、ほかの誰も触っていない行へのローカル編集は、それを捨てるよう頼まれたランを生き延びてしまいます。
そこで、捨てる各行をサーバーの行で戻します（ダウンロードが取得した行にあればそれを使い、無ければサーバーからキーで読みます）。
ローカルで削除した行もこれで戻ります。
サーバーがもう持っていないキーは戻すものが無いので、変更を捨てて行は削除伝搬に委ねます（`PropagateDeletes` を切っていると、その行はそのまま残ります）。
単独の `UploadAsync` も削除伝搬を流さないので、そうした行はダウンロードする実行まで残ります。
行はダウンロードと同じ適用の中で戻し、戻した各行の版の列はサーバーの版になります。
ランの実行中に書かれた変更は、捨てるよう頼まれたものではないので、その行はローカルの内容のまま残り、変更も未送信のまま残ります。
`UploadAsync` を単独で呼んだときは、後に続くダウンロードが無いので、そこで各行をサーバーからキーで読んで戻します。

**`ServerWins` が戻せなかった行は変更を残し、決定を後の実行へ持ち越します。**
親や一意な値のために保留した行は、このランではサーバーの行を置けません。
その行の変更は未送信のまま残り、印が付くので、そのテーブルを範囲に含む後の実行が、行を送らずにサーバーの行で戻します。
その後に行をもう一度書くと決定は外れ、次の同期は書いた内容を送ります。
`GetPendingChangesAsync` は、そうした行を `IsDiscarded` が真の行として返します（[未送信の一覧と破棄](#未送信の一覧と破棄)を参照）。

**サーバーが書き込みを受けた後、端末が決着させる前に失敗したランは、変更を未送信のまま残します。**
その後の `Collect` のランは、この端末自身が書いた内容を相手に、その行の `ModifiedOnServer` を毎回報告します。
`LocalWins` の同期で決着します。

### 取得の前に読んだ実体の保存

**同期がほかの書き手の内容を降ろす前に読んだ実体を、その同期の後に保存すると、エンジンはそれを見分けます。**
SQLite の Repository は版を照合しないので、その実体を保存すると、ローカルの行の版の列に古い版が書き戻されます。
版で守る送信は、その版がエンジンが最後にその行へ入れた内容の版より古いと見て、それを元の版として送るので、サーバーが `ModifiedOnServer` を報告します。
ほかの書き手の内容が競合なしに上書きされることはありません。

ランの決着はポリシーに従います。

- `Collect` は競合を報告し、変更を未送信のまま残します。
- `ServerWins` は変更を捨て、サーバーの内容と版に戻します。
- `LocalWins` はサーバーの行を上書きし、その後に同じ古い実体を保存し直しても競合にしません。
- 後勝ちのランは見分けずに上書きします。

数えるのは、ほかの書き手が作った内容だけです。
この端末自身の送信の後や、この端末が送った内容で洗い替えが行を書き直した後の保存は、競合になりません。

**見分けない保存もあります。**
削除、後勝ちのランでの保存、版なしテーブルへの保存、版を持たない実体（端末で作って持ち続けた実体や、キーだけで組んだ実体）からの保存は見分けません。
こうした保存は競合なしに上がり、ほかの書き手の内容を上書きします。
サーバーへの書き込みの後・決着の前に失敗したラン（[競合](#競合)を参照）の後では、`ServerWins` が行を戻す前に読んだ実体を保存すると、サーバーの内容がこの端末自身のものでも `ModifiedOnServer` として報告されます。

**同期の後は持っている実体を読み直してから編集してください。**
新しく作った実体も最初の同期の後に読み直してください（サーバーが付けた版を持たせるためです）。

### 未送信の一覧と破棄

**`GetPendingChangesAsync` は、エンジンのテーブルの未送信の変更を、変更の順に返します。**
各行は `SyncPendingRow` で返ります。

| メンバー | 意味 |
|---|---|
| `TableName` | 行が属する同期するテーブル |
| `KeyText` | 行のキーのテキスト（`SyncConflict.KeyText` と同じ形） |
| `IsDelete` | 行の最後の変更が削除か |
| `KnownToServer` | サーバーがその行を持っていると分かっているか |
| `IsDiscarded` | 行の変更を捨てることになっていて、まだどの実行もそれを行っていないか（`ServerWins` の決定を持ち越した行でも真になる） |
| `ChangeNumber` | 一覧を読んだときの、行の最後の変更の番号 |

一覧は同じローカル DB の実行の終わりを待ちません。
実行の最中に読んだ一覧はその時点までにコミットされた状態を映します。
返すのはエンジンを組んだときのテーブルの行だけなので、構築時に除外したテーブルは出てきません。

**未送信の変更を捨てるメソッドは 3 つあります。**
`DiscardPendingChangesAsync(rows)` は一覧の行を受け取り、各行がまだ未送信で、変更の番号が一覧のときのままのときだけ捨てます。
`DiscardPendingChangesAsync(entityType)` は 1 つのテーブルの未送信の変更を全部、`DiscardAllPendingChangesAsync()` はエンジンのテーブルの未送信の変更を全部、呼んだ時点の変更の番号で捨てます。
どれも、呼び出しの後に捨てる印が付いている行の数を返します（すでに印の付いていた行も数えます）。
捨てるといっても行に印を付けるだけで、行の内容はそのまま、行は未送信のままです。
呼び出しはこのプロセスの同じローカル DB の実行の終わりを待ちます（実行どうしが待ち合うのと同じです）。
エンジンが同期しないテーブルの行や型を渡すと、何も変えずに `ArgumentException` で断ります。

```csharp
var pending = await engine.GetPendingChangesAsync(ct);
var drafts = pending.Where(row => row.TableName == "orders" && !row.KnownToServer).ToList();
var marked = await engine.DiscardPendingChangesAsync(drafts, ct);
var result = await engine.SyncAsync(cancellationToken: ct);
```

**捨てる印はそのテーブルを範囲に含む次の実行が行います。**
`SyncAsync`・`UploadAsync`・`DownloadAsync` は、ポリシーに依らずその行を送らず、サーバーの行で戻します（ダウンロードが持ってこなければ、サーバーからキーで読みます）。
サーバーが持っていない行は変更を失い、行は削除伝搬が消します。
削除伝搬を流さない単独の `UploadAsync` の後は、ダウンロードする実行まで行が残ります。
`SyncAsync` は、その行を `LocalRowChanges` に `DiscardedByServerWins` で載せます。
そのテーブルを範囲から外した実行は、行を捨てる印のついたまま残します。

**洗い替えは `Force` なしでも捨てる行を置き換えます。**
洗い替えは捨てる印のある行を未送信に数えず、`Force` の有無に依らずサーバーの行に置き換えます（サーバーが持っていない行は端末から消えます。[ローカル DB の作り直し（RefreshAsync）](#ローカル-db-の作り直しrefreshasync)を参照）。

**もう一度書いた行は変更を残します。**
一覧の後に書かれた行は捨てません。
捨てた後に行をもう一度書くと変更の番号が進むので、印は効かなくなり、書いた内容が送られます。
そうした行は洗い替えでも未送信に数えます。

### 版なしテーブルと後勝ちモード（SyncMode.LastWriteWins）

`rowversion` 列を持たないテーブルには差分の手掛かりも版ガードの原本もありません。
それでも同期したいとき（ほとんど変わらないマスタ系のテーブルを、サーバー列 1 本足さずに配りたいとき）の答えが後勝ちモードです。

```csharp
var result = await engine.SyncAsync(new SyncOptions { Mode = SyncMode.LastWriteWins }, ct);
```

**既定（`Versioned`）のランは版なしテーブルに一切触れません。**
ダウンロードもアップロードも削除伝搬もしません（トリガーは変更を記録し続け、溜まった分は後勝ちのランが送ります）。
つまり版なしテーブルを図に足しても、既定のランが同期するのは版ありテーブルだけです。

`LastWriteWins` を指定したランは全テーブルを対象にし、意味論をラン全体で 1 つに揃えます。

- **アップロードは全テーブル一律**で、「`ForceOverwrite` で更新し、行が無ければ挿入。削除は無条件」です。
  版の読み取りも事前の実在確認もなく、[競合](#競合)の、サーバーが書き込みを断ったことに由来する 3 つの理由を除いて、競合として報告されるものはありません。
  `ConflictPolicy` は無視されますが、例外が 1 つあり、`ServerWins` はその 3 つの理由を報告せずに決着させます。
  Versioned の `ServerWins` と同じく、変更を捨ててサーバーの内容で行を戻し、`Discarded` に数えます。
  版なしテーブルのそうした行には Versioned のランが届かないので、後勝ちのランが決着させます（`ServerWins` で回すか、変更を捨ててから回します。[未送信の一覧と破棄](#未送信の一覧と破棄)を参照）。
  版ありテーブルもこのランでは版ガードなしで上書きします。
  サーバーが付けた版は送信の決着でローカルの行に入るので、同じランのダウンロードはその行を自分のエコーと認識して飛ばします。
- **勝つのは「後から編集した側」ではなく「後からアップロードした側」です。**
  すれ違いで失われた更新は検出も報告もされません。
  それがこのモードの名づけた取引です。
- **削除とのすれ違いは行を復活させます。**
  サーバー側で消えた行をオフラインで編集していた場合、アップロード（更新、行なし、挿入）がその行を蘇らせます。
  逆にローカルの削除はサーバーの更新を消します。
  後勝ちとして一貫した挙動です。
- **勝ち負けは行の単位で決まります。**
  アップロードは行全体を送るので、blob だけを変えた端末も手元の通常列を送り、その後にほかの端末がそれらの列へ加えた変更は古い値へ戻ります。
  版ありのランの `LocalWins` も同じです。
  1 つの行の列どうしをマージすることはありません。
- **版なしテーブルのダウンロードは毎回キー昇順の全量スキャンです**（`SELECT TOP … WHERE キー > @afterKey ORDER BY キー` のページングと、既存の削除伝搬）。
  コストは実行ごとに O(テーブル) で、このモードが小さくて変化の少ないテーブル向けである理由です。
  大きい・忙しいテーブルはサーバーへ rowversion 列を 1 本足して増分側に乗せるのが正しい住み分けです。
  版ありテーブルは後勝ちランでも増分で降ります（結果は同じで、転送が小さいだけです）。
  未送信の変更のある行はローカルの内容を残し、そろえられない親や一意な値のためにスキャンが置けない行は `Truncations` で報告しますが、どちらもスキャンを止めません。

ずっと同期しないテーブル（ローカル専用）は、ランごとに外すのでなく、図で「同期の対象にしない」の印を付けます（[同期から外すテーブル](#同期から外すテーブル)）。

最後に位相の注意を 1 つ。
版なしテーブルが版ありテーブルを FK で参照する構成は、1 回の後勝ちランの中では FK 順で自然に整合します。
**ただし、構築時に除外したテーブルと同期テーブルの間の FK は誰も守りません**（除外した親の行をアプリが自前で維持する構成は成立し得るため、ブロックせずこの注意に留めています）。
例外は洗い替えで、除外したテーブルのローカルの行が参照している同期テーブルは作り直さずに断ります（[ローカル DB の作り直し（RefreshAsync）](#ローカル-db-の作り直しrefreshasync)を参照）。

### ローカル DB の作り直し（RefreshAsync）

`SyncEngine.RefreshAsync` は、同期対象テーブルをサーバーの姿へ作り直します。
用途はローカル DB の初回構築、失われた（壊れた）DB の復旧、長期間未同期で 1 行ずつ追いつく価値が無くなったときの作り直しです。
同期対象テーブルの名前を変えた後（[ローカル編集の捕まえ方](#ローカル編集の捕まえ方)）と、前の版から更新した後（[前の版からの更新](#前の版からの更新)）に流す手順でもあります。
増分同期のためのものではありません（そちらは `SyncAsync` です）。

```csharp
var refreshed = await engine.RefreshAsync(new SyncRefreshOptions { BatchSize = 2000 }, ct);

// refreshed.Tables はテーブル別の Deleted / Inserted（行を書いた順）、
// refreshed.Deleted / .Inserted はその合計、.Elapsed は実行時間
```

**洗い替えはテーブルを空にせず、行を置き換えます。**
1 つの取得の上限より下のサーバーの行を、同じキーのローカルの行の上に書き、サーバーに無いローカルの行を消します。
`Deleted` は消したローカルの行の数、`Inserted` は書いたサーバーの行の数（挿入も上書きも含みます）です。
テーブルごとの再開点も書くので、次の同期は洗い替えの後に変わった分だけを取得します。

**拒否が先に来て、どの拒否も何も変えません。**
確かめる順は、引数（0 以下の取得の大きさ・降ろす行の上限、エンジンが同期しない型の除外）、失われるローカルの blob（`SyncUnboundedBinaryLossException`）、洗い替えの中の行を参照する範囲外のローカルの行（`SyncRefreshScopeException`）、未送信の変更（`SyncPendingChangesException`）です。
`Force` で抜けられない拒否を、抜けられる拒否より先に出します。
同期の外で空にされたテーブルは断りません（洗い替えがそれを作り直すためです）。

ローカルの blob は失わずに拒否します。
洗い替えのテーブルが[無制限バイナリ列](#無制限バイナリ列)を持つ場合（行の転送に載らないため、作り直しでは戻ってきません）、`SyncUnboundedBinaryLossException` を送出し、テーブルごとに列を名指しします。
この判定はテーブルの定義だけを見て、DB を読みません。
答えは下の表の 2 つのフラグのどちらかで、いずれかの指定が要ります。

洗い替えが作り直すテーブルを参照する、範囲外の行も失わずに拒否します。
洗い替えが外すテーブルのローカルの行が、作り直すテーブルの行を参照していれば、`SyncRefreshScopeException` を送出し、参照する表と参照される表の組（`References`）を名指しします。
対象は、`Mode` や `ExcludedEntityTypes` で外した表、図で同期の対象にしない表、`excludeFromSync` で除外した表、エンジンが同期しない表です。
断らないと、サーバーに無い行を消すときに、`ON DELETE CASCADE` でその行を未送信の編集ごと消すか、ローカルの外部キーで失敗します。
判定は行で行うので、そうした行を持たない範囲外の表は妨げにならず、ローカル DB に無い表は照会しません。
一意制約を参照する外部キーと複数列の外部キーは、参照している行を照会できないので、そうした表がローカル DB に在れば断ります。
`Force` でもこの拒否は抜けません（参照する表を洗い替えの範囲へ入れるか、参照する行を先に取り除いてください）。

未送信のローカル変更は失わずに拒否します。
洗い替えのテーブルに未送信の変更があれば、`SyncPendingChangesException` を送出し、テーブル別の内訳（`PendingChanges`・`PendingCount`）を添えるので、呼び出し側は先に `SyncAsync` で送ってから洗い替えられます。
`SyncRefreshOptions.Force` は「捨ててよい」という明示の指定です。
`DiscardPendingChangesAsync` で印を付けた行は未送信に数えず、`Force` なしでもサーバーの行に置き換えます（[未送信の一覧と破棄](#未送信の一覧と破棄)）。

| `SyncRefreshOptions` | 既定 | 意味 |
|---|---|---|
| `Mode` | `LastWriteWins` | 洗い替えが覆うテーブル。**既定は全テーブル**（洗い替えは「ローカルをサーバーの姿にする」操作で、版なしテーブルを外すと、その行が洗い替えの消す親を参照したまま残るためです）。`Versioned` は版ありだけへ絞る明示指定で、ローカルの版なしの行が版ありのテーブルを参照している間は `SyncRefreshScopeException` で断ります。未送信の拒否・`Force` の破棄も、この範囲に従います |
| `ExcludedEntityTypes` | 空 | この洗い替えから外すエンティティ型（`SyncOptions` と同じラン単位の除外）。外した表のローカルの行が作り直すテーブルを参照していれば `SyncRefreshScopeException` で断ります |
| `BatchSize` | `2000` | サーバーへの 1 回の要求が返す行の数。通常の実行の `DownloadBatchSize` の数倍です。HTTP 経由なら 1 応答に載る行の数です |
| `DownloadRowLimit` | `300000` | 洗い替えの途中に書かれた未送信の変更があるときに、1 回の取得が降ろしてよい行の数（[大きな取得](#大きな取得)） |
| `Force` | `false` | 拒否する代わりに、洗い替えのテーブルの未送信の変更を捨てる |
| `IncludeUnboundedBinary` | `false` | 行を書いたあとに除外列も降ろし直す（作り直したローカルが完全な複製になる。代償は行 1 件・列 1 本につき 1 往復） |
| `DiscardLocalUnboundedBinaries` | `false` | 損失を受け入れる（blob が作り直せるローカルキャッシュのときの答え）。損失を許可するだけで、何かを降ろし直すわけではない |

版なしテーブルの流し込みは版の昇順ではなくキーの昇順で進みます（差分ダウンロードと同じページングです）。

**`SyncRefreshResult.DiscardedChanges` は、洗い替えが実際に未送信の変更を捨てた行の数です。**
サーバーの行で置き換えた行と、サーバーに無くて変更だけを失った行を数えます。
洗い替えの途中に端末でもう一度書かれた行は、変更を残し、数えません。

**洗い替えの途中に端末で書いた行は残ります。**
`Force` が捨てるのは、洗い替えが捨てると決めたときのままの行だけです。
洗い替えの途中に端末で書いた行はローカルの内容を残して未送信のままになり、サーバーに無い未送信の新しい行は消しません。

blob を捨てる洗い替え（`IncludeUnboundedBinary` を付けずに `DiscardLocalUnboundedBinaries` を付けたもの）は、洗い替えのテーブルのうち未送信のまま残さない全行の除外列を空にします（NOT NULL の列は空の値、ほかの列は `NULL`）。
捨てる行でも、洗い替えが置き換えないローカルの行がその一意な値を持っていてサーバーの行を置けないものは、そのまま残します（ローカルの内容のまま、blob も含めて未送信で残ります）。

端末にもサーバーにも無くなった行は状態を消すので、後で同じキーで作った行は挿入として上がります。

**塊の閾値以下なら、洗い替えは 1 つのトランザクションです。**
取得が約 2 万行以下に収まれば、洗い替えは全部の行を 1 つのローカルのトランザクションで適用し、取得に失敗した洗い替えは端末を前のまま残します。
保留した行は再開点からもう 1 回だけ取り直し、それでも保留が残れば `InvalidOperationException` を送出します。
それより大きい洗い替えは塊ごとに確定し、全部か無しかではありません（失敗した洗い替えは確定した分を残し、流し直せば作り直しが最後までそろいます。[大きな取得](#大きな取得)）。

**通常同期の安い代替ではありません。**
転送するのは同期対象テーブルの全行なので、低速回線かつ大きなテーブルでは転送が支配的になり、2 回目以降は「変わった分だけ運ぶ」通常同期のほうが安くなります。
ローカル専用のテーブル（図で同期の対象にしないものと、構築時に `excludeFromSync` で除外したもの）は対象外で、まったく手を触れません。

上限は通常の実行と同じく、取得を始めるときに取ります。
洗い替えの途中にサーバーへ書かれた版ありのテーブルの行は、上限より後の版を持つのでその洗い替えでは降りないことがあり、直後のローカル DB には無いことがあります。
その行は次の同期で降ります（取りこぼしはありません）。

### 大きな取得

**`DownloadRowLimit` は、未送信の変更があるときに 1 回の取得が降ろす行の数を抑えます。**
`SyncOptions` と `SyncRefreshOptions` の両方にあり、既定は 30 万行です。
取得した行は適用するまでメモリに持ち、エンジンは実行の全テーブルを通して数えます。
数が上限を超え、実行のテーブルに未送信のローカル変更があれば、何も適用せずに `SyncDownloadTooLargeException` を送出し、取得した行の数（`FetchedRowCount`）・上限（`RowLimit`）・テーブル別の未送信の変更（`PendingChanges`・`PendingCount`）を添えます。
ローカルの行・行の状態・再開点は変わらないので、未送信の変更は送れるまま残り、次の実行は同じ行をもう一度取得します。
ちょうど上限の取得は断らず、実行の範囲外のテーブルの未送信は数えません。

抜け方は 3 つです：先に `UploadAsync` で送る（報告された競合も解く）、`DownloadRowLimit` を上げる、ローカルの変更を捨ててよければ `SyncRefreshOptions.Force` で洗い替える。

`SyncAsync` は取得の前に送信するので、数えるのは取得が上限を超えた時点でまだ未送信の変更です（送信が競合として報告した変更など）。
同期はその `ServerWins` のポリシーが捨てる変更も未送信に数えます。
洗い替えは `Force` で捨てる行と `DiscardPendingChangesAsync` で印を付けた行を数えません（捨てると決めた後に端末でもう一度書かれた行は数えます）。

**未送信の変更が無い大きな取得は、塊ごとに確定します。**
取得が約 2 万行を超え、実行のテーブルに未送信の変更が無いとき（洗い替えは捨てる行のほかに無いとき）、`SyncAsync`・`DownloadAsync`・`RefreshAsync` は取得を 1 つのトランザクションで適用しません。
先に全テーブルの削除伝搬を 1 つのトランザクションで流し、続いてテーブルごとの行を約 1 万行ずつのトランザクションで確定します。
塊の中ではまだ置けない行（要る親や一意な値が後の塊で届く行）はメモリに持ち越し、最後に 1 つのトランザクションでまとめて書きます。
エンジンは塊の間に短い間を空けるので、ほかの接続の書き込みはトランザクション 1 つ分ほど待つだけです。
代わりに、大きい洗い替えや同期は長くなります。
これらの値は設定できません。

ほかの接続から見えるものが、1 つのトランザクションとは違います。
塊の間の状態はほかの接続から見えますが、どの時点でも外部キーの違反は作りません。
途中で失敗した実行は確定した塊を残し、次の実行が再開点から続けます（洗い替えは流し直せば作り直しが最後までそろいます）。
いくつかの行が次の実行まで端末に残ることがあります（[既知の割り切り](#既知の割り切り)）。

**未送信の変更のある同期は塊の経路を通りません。**
上限までの取得の全部を 1 つのトランザクションで適用し、降ろす行の数に比例する時間だけローカルの書き込みのロックを持ち、既定の上限の近くでは数秒に及ぶことがあります。
その間、ほかの接続の書き込みは待ちます。
先に変更を送れば、大きな取得は塊の経路を通れます。

差分ソースが続きがあると答えたのに再開点が進まないときは、テーブルを名指しした `InvalidOperationException` で実行を止めます。

### 前の版からの更新

エンジンは QuickER 0.4.0 以前で端末の DB にできた補助の表（`quicker_sync_journal`・`quicker_sync_ack`・`quicker_sync_blob_pending`・`quicker_sync_row_pending`）を読みません。
そこに記録された未送信の変更は引き継がれません。
端末ごとに、次の 2 段で更新してください。

1. 更新する前に、前の版で同期して未送信の変更を送り切る。
2. 更新したら、端末の表へ書く前に、洗い替え（`RefreshAsync`）を 1 回流すか、端末の DB を作り直す。

2 段目で、既存のどの行にも行の状態が付きます。
最初の同期か洗い替えの前に既存の行へ書くと、その行には状態が無いので、更新は `DuplicateOnServer` の競合として報告され、削除は次の同期で取り消されます（[既知の割り切り](#既知の割り切り)の最初の項目と同じ形です）。

古い補助の表はそのまま残り、消してかまいません。

洗い替えは全部の行を取り直すので、大きな DB では `DownloadRowLimit` を超えることがあります。
2 段の手順どおりなら未送信の変更は無いので、洗い替えは断られずに塊ごとに確定します（[大きな取得](#大きな取得)）。

### 既知の割り切り

- **変更の記録を通らずにローカル DB へ入った行は、最初の同期か洗い替えまで行の状態を持ちません。**
  そうした行（端末にもサーバーにも同じ行がある行）は、[`SyncLocalTracking.WriteUntrackedAsync`](#記録させずに書く) で書いた行や、前の版から持ち越した行です（[前の版からの更新](#前の版からの更新)）。
  その最初の実行の前に書くと、送信が正しく決まりません。
  更新はサーバーが知らない行の変更として記録されるので `Collect` の同期が毎回 `DuplicateOnServer` を報告し、削除は送られずに次の同期でサーバーの行が端末へ戻ります（競合の報告はありません）。
  そうした行へ書く前に、同期か洗い替えを 1 回流してください（その後の編集は競合なしに上がります）。
- **後勝ちモードは失われた更新を検出しません。**
  すれ違いは後からアップロードした側が知らせずに勝ち、削除とのすれ違いは行が復活します。
  競合を検出したいテーブルには rowversion 列を持たせて、増分側に乗せてください（[版なしテーブルと後勝ちモード](#版なしテーブルと後勝ちモードsyncmodelastwritewins)）。
- **無制限バイナリ列は指定しない限り運ばれません**（`SyncOptions.IncludeUnboundedBinary`）。
  運ぶ場合の代償は「変更行 1 件・列 1 本につき 1 往復」です（[無制限バイナリ列](#無制限バイナリ列)）。
- **無制限バイナリ列を運ばない実行が主キーの変更を送ると、移した blob は失われます。**
  その実行は移した行を blob 無しで送り、あわせて古いキーの削除を送るので、サーバーの blob も一緒に消えます。
  新しいキーに残るのは、ローカルの値か、サーバーがそのキーに前から持っていた blob です。
  そうした列を持つ行の主キーを変える端末では、どの実行でも列を運んでください。
- **実行が移した行の blob を写している間に主キーを変えると、そのキーに違う blob が入ることがあります。**
  写しはサーバーから blob を読んでからローカルの行へ書きます。
  その間に端末が、まだ blob を写していない別の行を同じキーへ移すと、最初の行のために読んだ blob が後の行へ書かれ、後の行は自分の blob の写し待ちを失います。
  同期の実行中に主キーを変えないでください。
- **行の状態の表にこの版の列が足りない端末の DB は、その場では更新されません。**
  エンジンは状態の表が無ければ作りますが、ある表に列は足しません。
  列 `owed_key` を足す前に作った行の状態の表では、最初の読み取りが SQLite の `no such column` で失敗し、実行は巻き戻ります。
  端末の DB を作り直してください。
- **一意制約を参照する外部キーと複数列の外部キーは、参照している行を照会できません。**
  洗い替えが作り直すテーブルをそうした外部キーで参照するローカルの表があると、その表がローカルに在るだけで、行を見ずにその洗い替えを断ります。
  サーバーがそうした外部キー（またはエンジンが同期しない表）のために削除を断ったときは、`DeleteRefusedOnServer` として報告しません。
  エンジンが見るのは同期対象テーブルのサーバーの行を、知っている外部キー越しに見る範囲だけで、参照する行が見つからなければ元の失敗をそのまま投げ直します。
  一意制約を参照する外部キーでローカルの行（エンジンが同期しない表の行・その実行で除外した表の行・未送信の行）が参照している値をサーバーが変えると、ダウンロードは止まらずにその親の行を保留にします。
  親は古い内容のまま残り、ほかの行は降り、親は `SyncResult.Truncations` で名指しされます。
  ローカルの行が古い値を参照しなくなった後の最初の実行で親が降りるので、それまで親はサーバーの内容に追いつきません。
- **SQLite が外部キーを検査できないローカルの表は、同期するテーブルに関わるときだけダウンロードを止めます。**
  適用はローカル DB の全部の表の外部キーを表ごとに確かめ、SQLite は、参照先の列が主キーでも一意でもない外部キーを持つ表の検査を断ります（「foreign key mismatch」）。
  断られた表が同期するテーブルか、同期するテーブルを参照する外部キーを持つ表なら、実行は何も適用せずに、その表を名指しした `InvalidOperationException` を投げます。
  それ以外の断られた表は飛ばし、その外部キーは確かめません。
  参照先の列に主キーか一意の索引を付けると、次の実行で変更が降ります。
- **EF Core 版 Repository とは併用できません。**
  同期支援はマルチターゲット前提で、その組合せが元から排他だからです。
- **HTTP 経路には `--generate-remote-services` が要ります。**
  無くても直結ソースは生成されエンジンは動きますが、サーバーへ届くためのクライアントもエンドポイントもありません。
- **ローカル側に版ガードはありません**（[マルチターゲットでの rowversion 列](#マルチターゲットでの-rowversion-列)）。
  ローカルの書き手どうしは上書きし合い、エンジンが検出する競合はサーバー側の版についての話です。
- **1 つのローカル DB への実行を 1 本ずつに並べるのは、1 つのプロセスの中だけです。**
  2 つのプロセスが同じローカル DB ファイルを同時に同期する構成は分けられないので、同期は 1 つのプロセスから流してください（[同期の実行中の書き込み](#同期の実行中の書き込み)）。
- **キーはテキストとして、序数で突き合わせます。**
  エンジンはサーバーの行とローカルの行・その行の状態を、キーのテキストの形で突き合わせ（`byte[]` キーは大文字の 16 進、`Guid` は `ToString()`、`DateTime` キーは Kind を落とした往復書式（どちらの DB も Kind を保持しないためです）、`decimal` キーは末尾のゼロと指数表記の無い固定小数点の形（SQL Server は列の宣言のスケールで値を返すためです））、エンジンが行う比較（削除伝搬のサーバーのキーの集合も含みます）はすべて序数で、大文字小文字を区別します。
  一方サーバー側はキー列に対する通常の SQL 等値比較、つまりその列の照合順序で行を引きます。
  したがって大文字小文字を区別しない列では、`ABC` と `abc` はサーバーから見れば 1 行、エンジンから見れば別々の 2 つのキーになります。
  テキストのキーは大文字小文字を揺らさないでください（[GUID 化した主キー](#string-主キーの-guid-化useguidkeyforstringprimarykey)と同じ注意です）。
- **一意な値が同じかどうかは、サーバーの照合順序で決まります。**
  ローカルの SQLite は文字列の一意な値をそのまま比べますが、SQL Server の既定の照合順序は大文字小文字と、全角と半角と、末尾の空白（全角の空白を含む）を区別しません。
  そのため端末は別の行の `abc` と並べて `ABC` や末尾に空白のある `abc ` を持てますが、サーバーはその行を同じ値のときと同じく `UniqueValueTakenOnServer` で断ります。
  決着も同じで、`Collect` と `LocalWins` はランのたびに報告し、`ServerWins` のランが変更を捨てます。
- **固定長の文字列の主キー（`nchar(n)` / `char(n)`）は、ローカルの綴りを保ちません。**
  SQL Server はこの値を宣言の長さまで空白で詰めるので、ローカルで `cd` として作った行は、同期の後に `cd` に 8 個の空白が続くキーで戻り、ローカルの行は空白詰めの行へ置き換わります。
  詰めていないキーを参照するローカルの子の行があると古い行が残るので、端末は 2 つの行を持ったまま収束しません。
  コード生成はそうした主キーを警告で名指しします。
  同期の対象の表の主キーには可変長の型（`nvarchar` / `varchar`）を使ってください。
- **塊ごとに確定する取得はいくつかの行を次の実行まで端末に残すことがあります**（[大きな取得](#大きな取得)）。
  実行がそのテーブルのキーを取得した後、行を取得する前にサーバーで消えた行は、次の実行の削除伝搬が消すまで端末に残ります。
  削除の段が、ローカルの子がまだ参照しているので残した親（子の新しい親は後の塊で届きます）は、次の実行が消すまで残ります。
  塊の中でまだ置けない行は最後のトランザクションまでメモリに持ち、その数に上限はありません。
- **未送信の変更のある同期は取得の全部の間ローカルの書き込みのロックを持ちます**（降ろす行の数に比例する時間です。[大きな取得](#大きな取得)）。
- **サーバーがアップロードを受け入れてから端末が決着させるまでの間の失敗は、`LocalWins` まで報告されます。**
  変更は未送信のまま残り、次の `Collect` の実行は、この端末自身が書いた行を相手に `ModifiedOnServer` を報告します。
  `LocalWins` で解決すれば、同じローカル内容がもう一度送られ、端末は収束します。
- **blob のアップロードの後に読み直す版が、別の端末の書き込みの版であることがあります。**
  blob を送った後、エンジンはサーバーから行の版を読み直し、それをその行の基準の版にします。
  その間に別の端末がその行へ書くと、それをこの端末自身の書き込みとして扱います。
  するとダウンロードはその行をエコーとみなして別の端末の内容を適用せず、後のローカル編集がそれを上書きします。
  狭い隙間です。
- **取得の前に読んだ実体の保存のうち、見分けないものがあります。**
  削除と、版を持たない実体（端末で作って持ち続けた実体・キーだけで組んだ実体）からの保存は、競合なしに上がり、他者の内容を上書きします。
  同期の後は持っている実体を読み直してから編集してください（[取得の前に読んだ実体の保存](#取得の前に読んだ実体の保存)）。
- **`excludeFromSync` で除外したテーブルには、前の登録が張ったトリガーが残ります**（図で同期の対象にしないテーブルには残りません。登録が落とします）。
  トリガーは書き込みを記録し続けますが、その記録は送られず、ほかに影響しません（洗い替え・降ろす行の上限・未送信の一覧はそれを数えません）。
  記録を止めるには、`DROP TRIGGER` でトリガーを落としてください（名前は `quicker_sync_trg_` にテーブル名が続く形です）。
- 対応するランタイムパッケージは `QuickER.Runtime.Sync` です。

## リモート対応インターフェイス（--generate-remote-contracts）

`I{Entity}Repository` は、CRUD・保存・名前付きクエリに加え、`Query()`（式木クエリ）・生 SQL・一括追加まで全メソッドを持つ全機能面です。
`--generate-remote-contracts`（quicker.json の `GenerateRemoteContracts`、GUI「リモート対応」行の「リモート操作用の Repository インターフェイスを生成する」チェックボックス）を指定すると、リモート操作用のインターフェイスを追加生成します。

| 面 | インターフェイス | 含まれる操作 |
|---|---|---|
| リモート面（追加生成） | `I{Entity}RemoteRepository` | CRUD（GetById / GetAll / Insert / Update / Delete）・グラフ保存（Save）・名前付きクエリ |
| 全機能面 | `I{Entity}Repository`（リモート面を継承） | 上記＋ `Query()`（式木）・生 SQL 3 種・一括追加 |

リモート面の全メソッドは、引数・戻り値が純粋なデータ（エンティティ・主キー・件数）だけで構成され、原理的にネットワーク境界を越えられます。
アプリ本体をリモート面だけに依存させておけば、将来 Repository の実体を Web サービス経由のリモート実装へ差し替えるときも、境界を越えられない操作を使っていればコンパイルエラーで気づけます。
式木や生 SQL が必要な処理は `I{Entity}Repository` を使えばよく、「ここは DB 直結が必要」なことが型で読み取れます。

```csharp
// アプリ本体はリモート面だけに依存する（将来リモート実装へ差し替え可能な部分）
public sealed class OrderService(IOrderRemoteRepository orders)
{
    public Task<IReadOnlyList<OrderEntity>> GetByCustomerAsync(int customerId, CancellationToken ct) =>
        orders.GetByCustomerAsync(customerId, ct);   // 名前付きクエリはリモート面に載る
}

// 生 SQL・式木クエリが要る処理は全機能面を要求する（DB 直結前提であることが型で明示される）
public sealed class OrderMaintenance(IOrderRepository orders)
{
    public Task<int> ArchiveAsync(CancellationToken ct) =>
        orders.ExecuteSqlAsync("UPDATE orders SET archived = 1 WHERE ...", cancellationToken: ct);
}
```

このオプションは純粋に追加的です。
ON にしても `I{Entity}Repository`・実装クラス・DI の実装登録は変わらず、リモート面が同一インスタンスへの転送として DI に追加登録されるだけなので、既存コードを壊さずいつでも有効化できます（`AddGenerated*Repositories` でどちらの面も解決できます）。

## リモートサービス（--generate-remote-services）

`--generate-remote-services` を指定すると、リモート面を HTTP + JSON でネットワーク越しに提供するクライアントとサーバー実装を生成します（quicker.json の `GenerateRemoteServices`、GUI「リモート対応」行の「HTTP クライアント / サーバー実装を生成する」チェックボックス）。
リモート面 `--generate-remote-contracts` は自動的に有効になります。

| 生成物 | 置き場所 | 内容 |
|---|---|---|
| HTTP クライアント実装 | 本体生成物へ同梱（依存は BCL の `HttpClient` のみ） | `Http{Entity}RemoteRepository`（`I{Entity}RemoteRepository` 実装）＋ `AddGeneratedHttpRemoteRepositories` |
| サーバー実装 | `{ベース名}.RemoteServer.g.cs`（別ファイル） | `MapGeneratedRemoteEndpoints`（Minimal API。`POST {prefix}/{エンティティ}/{操作}`・prefix 既定 `/quicker`） |

推奨のプロジェクト構成は共有クラスライブラリ（本体生成物、つまりエンティティ・契約・クライアント実装）を、サーバー（ASP.NET Core）とクライアントアプリ（WPF 等）の両方が参照する形です。
サーバーファイルだけを、サーバープロジェクトへ置きます。

```csharp
// ---- サーバー（ASP.NET Core・Microsoft.NET.Sdk.Web）----
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGeneratedSqliteRepositories(connectionString);   // 実体は QuickER 版 Repository でも EF Core 版 Repository でもよい

var app = builder.Build();
// 認可の要否は既定値を持たない必須引数 RemoteAccess で明示する（詳細は「注意」節）。
// 500 応答はサーバー側の詳細を既定で隠す。IsDevelopment() を渡せば開発時だけ実メッセージ・本番は汎用文言になる
app.MapGeneratedRemoteEndpoints(
    RemoteAccess.RequireAuthorization,
    exposeErrorDetails: app.Environment.IsDevelopment()
);
app.Run();

// ---- クライアントアプリ（DI 登録 1 行で直結⇔リモートを切り替え）----
// 直結:    services.AddGeneratedSqliteRepositories(connectionString);
// リモート: services.AddGeneratedHttpRemoteRepositories("https://server:5001/quicker");
// アプリ本体はどちらでも IOrderRemoteRepository を注入して使う（コード変更なし）
```

動く実例はリポジトリの [samples/ec-order-remote](../samples/ec-order-remote/README.ja.md) にあります（この推奨構成そのままの 3 プロジェクトを、実 2 プロセスで動かすサンプルです。名前付きクエリのリモート転送と `SaveConflictException` の型復元も実演します）。

### 認可とネットワーク境界

**生成されるエンドポイントは信頼できるネットワークの内側で使うことを前提にしています。**
認可が掛かる粒度はグループ全体だけで、行単位・テナント単位の絞り込みは生成コードのどこにもありません。
`RemoteAccess` を通過した呼び出し側は、Repository が生成された全テーブル（図の単一主キーの全テーブル）の全行を読み書き削除できます。
「このテナントの行だけ」「このユーザーが所有する行だけ」へ狭めるのは利用者側の責務で、戻り値の `RouteGroupBuilder` へ重ねるポリシーとして、あるいは生成エンドポイントの手前に置く自前のエンドポイントとして書いてください。

その際に併せて見積もるべき増幅が `Save` です。
`RowState.Removed` を持つルートのグラフは、`CascadeDelete`（既定で有効）のとき、一緒に読み込まれた子孫をその子孫自身の状態に依らず削除します。
1 リクエストが運べるノード数に、生成コードは上限を設けていません。
つまり 1 回のリクエストで、マスタ配下を丸ごと空にできます。
公開 API ではなく認証の内側に置く社内向けサービスとして扱ってください。

認証・TLS はスコープ外です。
認可を要求するかどうかは、既定値を持たない必須引数 `RemoteAccess` として呼び出し側が明示します。
ワイヤ形式は主キーを含む全列を受け付け、呼び出し側が名指しできる任意の行を読み書き削除できるため、この面を認可で守るかどうかを、誰も書いていない既定値が（開放側にも安全側にも）気づかないうちに決めることはしません。

- `RemoteAccess.RequireAuthorization` は、ASP.NET Core の既定認可ポリシーをグループ全体（health を含む）へ適用します。
  生成コードにできるのは認可の**要求**までで**用意**はできないため、ホスト側で認証・認可を構成していなければ全リクエストが失敗します。
- `RemoteAccess.AllowAnonymous` は「このマップ自体は何も要求しない」という宣言で、メタデータを一切付けません（`[AllowAnonymous]` を付けて、ホストの FallbackPolicy＝全エンドポイント既定認証必須の網から、生成面だけを抜くことはしません）。
  ローカル開発や、認可を別レイヤで掛ける構成で使ってください。
- 未定義値はマップ時に `ArgumentOutOfRangeException` で fail-fast します。

クライアント側は `AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)` で認証ハンドラ付きの HttpClient を構成してください。

**認可がエンドポイントを選ばずグループ全体へ掛かるのは意図的です。**
`Save` は `Delete` と同じ強さを持つからです。
`RowState.Removed` を含むグラフを送れば該当行は削除されるため、`Delete` だけを守って `Save` を開けておく方針は何も守っていません。
追加のポリシーは戻り値の `RouteGroupBuilder` へ重ねられます。

### 転送されるもの

直列化はエンティティの JSON 往復（`ToJson` / `Clone`）と同じ意味論です（VO は内包値・RowState 込み・親参照ナビは循環しない）。
クライアントとサーバーが共有の `RemoteJson.Options` を使います。

**列挙は宣言どおりの名前だけで運びます。**
通信を渡る列挙は `RowState` と `ConcurrencyMode` で、`"Added"` や `"Optimistic"` のように書きます。
読むのは宣言どおりの名前だけで、数・大文字小文字の違う名前・前後に空白のある名前・カンマ区切りの組み合わせは HTTP 400 になります。
`ToJson` と `Clone` は数で書きます。
エンティティの計算で出すだけのメンバー（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は通信に出ません。
生成されるモデルでは親参照ナビが `[JsonIgnore]` を持つため循環は起こりませんが、それでも循環が生じたとき（`IncludeJsonIgnoreOnParentNavigation` を無効にした場合や、ループを閉じるナビゲーションを自分で足した場合）は、`RemoteJson.Options` の `ReferenceHandler.IgnoreCycles` が、例外を投げる代わりに循環が閉じる位置へ `null` を書きます。
転送は成功し、受け取った側ではそのナビゲーションが気づかないうちに欠けた状態になります。

**`DateTime` は Kind を落として運びます。**
`RemoteJson.Options` は `DateTime` を時差も `Z` も付けない往復書式で書き、tick を保って `DateTimeKind.Unspecified` で読みます（`DateTime?` と値オブジェクトの中の `DateTime` も同じです）。
DB の実装先が `DateTime` を読み戻すときと同じ形なので、クライアントとサーバーの時差が違っても同じ時刻を送って保存し、暦の両端の `Local` の値も運べます。
`DateTimeOffset` は時差ごと運びます。

名前付きクエリは実装方式（簡易 DSL／生 SQL／手動実装）に依らず全部リモート面経由で呼び出せます（実装の実体はサーバー側のリポジトリです）。
名前付きクエリの引数は、パラメータ名の先頭を大文字にした名前をプロパティに持つオブジェクトで運びます（例：`{"CustomerId":1,"Take":20,"Skip":0}`）。
サーバーは名前を大文字小文字を区別せずに読みます。
ナビゲーションを読む名前付きクエリの応答は、読んだ親参照も `RemoteJson.WithParentReferences` で書いて運びます。
null の親参照は書きません（[名前付きクエリで一緒に読むナビゲーション](#名前付きクエリで一緒に読むナビゲーション)）。

グラフ保存（Save）成功後はローカルの `RowState` も確定します（直結時と同じ挙動です）。

楽観排他も転送されます。
`ConcurrencyMode` 引数は Update / Save のリクエストに含まれ、Insert / Update / Save の応答は、保存で採番された版を次の列の値の中に含めて運び、クライアントが手元のグラフへ書き戻します。
これによりリモートでも直結と同じ版を保持でき、再取得なしで同じエンティティを続けて保存できます。

**サーバーが入れた値も戻ります。**
Insert / Update / Save の応答は、保存の後にサーバーのエンティティが持つ列の値も運び、クライアントが手元のエンティティへ書き戻します。
サーバー側の Save フックが入れた値（監査列・フックが決めたキーなど）と、サーバーのリポジトリが保存の後に書き戻した値（EF Core のリポジトリが読み戻す、DB が作った値など）が戻ります。
Save の応答は値をキーでなく送ったグラフの中の位置（削除されていない行をカスケードの順にたどった順）で行と突き合わせるので、フックが決めたキーも正しい行へ戻ります。
サーバーは保存の前に行を数えておくので、保存がコレクションを変えても（削除した子を外す・EF Core が子を親のコレクションへ入れる）位置はずれません。
フックが飛ばした行と削除した行にも、`RowState` を変えずに値を戻すので、サーバー側の Before がその行に書いた値も、直結と同じくクライアントへ届きます。
応答は、サーバーのフックが飛ばした操作も、位置とフックが渡した理由つきで運ぶので、クライアントの `SaveResult.Skipped` はクライアント自身のエンティティを名指します。
サーバーが断った保存は応答でなくエラーを返すので、断られる前にサーバー側のフックが書いた値はクライアントへ届きません（直結ではエンティティに残ります）。
除外した無制限バイナリ列は運ばないので、クライアントの更新のガードはそのまま効きます。
クライアントは値を持たない応答と、値の数が送った行の数と合わない応答を `InvalidOperationException` で断ります（別の版の QuickER で生成したサーバーの応答）。
そのときサーバーでは保存がコミット済みなので、サーバーとクライアントは同じ版の QuickER で生成します。
Save の応答は保存した全行の全列を運ぶので、行の多い SaveMany では応答がおおむね要求と同じ大きさになります。

### エラーの分類

応答ごとの扱いをまとめると、次のとおりです（詳しくは続く段落）。

| 応答 | いつ | クライアントでの結果 |
|---|---|---|
| 400 | リクエストを解釈できない（不正な JSON・必須フィールドの欠落・未定義の `ConcurrencyMode`・ページング引数・バイナリエンドポイントの `?id=` など） | `StatusCode` が 400 の `RemoteRepositoryException`。メッセージはリクエスト読み取りの失敗内容そのもの。サーバー側のログ出力も `OnServerError` も実行されない |
| 404 | バイナリエンドポイントで行が無い・NULL（`Type` が `"NotFound"` の `RemoteError` 本文つき） | `false` |
| 本文なしの 404 | ベースアドレスやプレフィックスの誤り、消えたルート、プロキシ自身の応答 | `RemoteRepositoryException` |
| 409 | サーバーの `SaveConflictException` | `SaveConflictException`（`Reason` / `EntityType` / `Key` つき） |
| 422 | `RequireAllOperations` を有効にした保存の操作を Save フックが断った | `SaveOperationRejectedException`（`Rejected` は、送ったグラフの中の行の位置からクライアント自身のエンティティを名指す。`HookTypeName` は `null`）。サーバーはログに書かず、`OnServerError` も呼ばない |
| 411 | バイナリ PUT に `Content-Length` が無い（chunked） | 生成クライアントは常に `Content-Length` を付けて送るので起きない |
| 413 | バイナリ PUT の宣言長が実効上限を超える、またはサーバー基盤がボディのサイズ上限超過で拒否した（`BadHttpRequestException`） | 413 の `RemoteRepositoryException`（バイナリ PUT は本文を送る前に） |
| 500 | その他のサーバー例外 | `RemoteRepositoryException`。既定のメッセージは固定文言と `CorrelationId`（`exposeErrorDetails: true` ならメッセージを透過）。サーバー側はログに記録し `OnServerError` を実行する |
| 503 | サーバーが DB を使えなかった（DB へ届かない・DB の答えが無い・書き込みが行われたか分からない） | 読み取りは状態コード 503 の `RemoteRepositoryException`、書き込みは `WriteOutcomeUnknownException`。本文は 500 と同じ形で、固定文言は `The database is unavailable.`。サーバー側はログに記録し `OnServerError` を実行する |
| タイムアウトの状態コード（既定は 504） | ホストの要求のタイムアウト（`RequestTimeouts`）で打ち切られた | その状態コードの `RemoteRepositoryException` |
| 応答なし | クライアントがいなくなった要求 | （クライアントはもういない）サーバー側は Debug で 1 行だけ記録し、Error のログにも `OnServerError` にも出さない |
| 成功ステータスで本文が期待した JSON でない | プロキシやポータルの 200 ページなど。結果が null になり得ない操作の `null` 本文も含む | `RemoteRepositoryException` |

**例外は型が復元されます。**
サーバーの `SaveConflictException` は HTTP 409 を介して、クライアントでも `SaveConflictException` として送出されます（直結時と同じ catch が機能します）。
その他のサーバー例外は `RemoteRepositoryException` になります（ステータスコードは保持。メッセージの扱いは後述）。

同じ分類になるものがほかに 2 つあります。

- **成功ステータスなのに本文が期待した JSON でない応答。**
  応答しているのは生成エンドポイントではない別物（プロキシやポータルの 200 ページ）であることがほとんどで、実体は転送の失敗だからです。
  素の `JsonException` が出ると、他のリモート失敗と同じ catch で拾えません。
- **本文が JSON リテラル `null` の成功応答**のうち、結果が null になり得ない操作（`GetAll`・保存系・一覧/件数クエリ）のもの。
  `null` は正当な JSON なので、検査しないと素通りして、呼び出しから離れた場所の不明瞭な `NullReferenceException` になります。
  null が正当な結果である操作（`GetById`・単一戻り形・null 許容スカラーのクエリ）の 200 と `null` は、「該当行なし」です。

**リクエストを解釈できない場合は、500 ではなく 400 になります。**
リクエスト自体の読み取り中に失敗するものは、クライアントが送った内容の問題なので、HTTP 400 と `RemoteError`（`Type` は `"BadRequest"`）を返します（クライアントは `StatusCode` が 400 の `RemoteRepositoryException` を送出します）。
対象は次のものです。

- 不正な JSON・空ボディ・Content-Type の見出しの無い本文・型不一致
- 値オブジェクトの検証違反
- 必須フィールドの欠落（`Insert` / `Update` / `Save` / `SaveMany` への `{}`、参照型キーを省いた `GetById` / `Delete`）
- 宣言どおりの名前で書いていない列挙（`ConcurrencyMode`・エンティティの `RowState`）
- 名前付きクエリのページング引数がクエリパイプラインの受け付けない値（`take` が 0 以下・`skip` が負）
- バイナリエンドポイントの `?id=` 欠落や復元不能

JSON でない Content-Type で送った本文は、リクエストの読み取りまで届きません。
どのエンドポイントも `application/json` を受け付けると宣言している（同じ宣言が OpenAPI の説明書の `requestBody` になります）ので、ルーティングが 415 Unsupported Media Type と空の本文で断ります。

400 ではサーバー側のログ出力も `OnServerError` フックも実行されません（どちらも 500 と 503 専用です）。
**メッセージは 500 のように伏せられません。
`exposeErrorDetails` が効くのは 500 と 503 だけです。**
載るのはリクエスト読み取りが失敗した内容そのもので、本文が不正なら直列化器の文言（読み取りを諦めた JSON パス・バイト位置。型不一致の失敗では、さらに変換先の .NET 型の名前）、値オブジェクトの検証違反ならその検証メッセージがそのまま入ります。
いずれもサーバーの状態ではなくクライアント自身のペイロードについての説明ですが、内部の名前は載ります。
この面を信頼できるネットワークの内側に置く理由が、ここにもあります。
サーバー基盤が拒否したリクエスト（`BadHttpRequestException`。例: リクエストボディのサイズ上限超過）は、その例外が持つステータスコード（413 など）をそのまま返します。

ただし、**ページングの 400 を生成クライアントが出すことはありません**。
同じ値を送信前に弾き、直結実装と同じ `ArgumentOutOfRangeException`（`SqlQuery.Skip` / `Take`・パラメータ名は `count`）を投げるためです。
実装を直結とリモートで差し替えても、呼び出し側が catch する例外型は変わりません。
サーバー側の 400 は手書きクライアント向けの防御として残っています。
なおこの拒否は実装方式に依らず、ページング付きの名前付きクエリすべてに効きます。
生 SQL や手動実装なら `take: 0` を「0 件」として正当に扱う設計もあり得ますが、リモート面は一律 400（直結は一律 `ArgumentOutOfRangeException`）です。

**400 が守備範囲とするのは「リクエストの形」であって「エンティティの中身」ではありません。**
正常にデシリアライズできたエンティティ本文の内容は、入口で検証しません。
`{"Entity":{}}` のようなペイロードはエンベロープ検証（`Entity` フィールドの存在）を通過し、非 NULL プロパティが未設定のままリポジトリへ届いて、DB の制約違反、つまり 500 になります。
これは「サーバーが DB に聞くまで分からない内容不備」（存在しない親を参照する外部キー・UNIQUE 制約の衝突・桁あふれ）と同じクラスで、この線引きは意図的です。
必須プロパティの欠落だけを 400 に分類するとこのクラスの分類が割れ、入口で内容を検証すると、DB の規則をサーバー側へ複製することになります（未設定が正当な列、つまり除外バイナリ列や rowversion の免除も含めて）。
生成クライアントは常に全プロパティを直列化するため、このようなペイロードを作れるのは、そもそも手書きの呼び出し側だけです。

**500 応答はサーバー側の詳細を既定で公開しません。**
本文には固定文言（`An unexpected error occurred on the server.`）と `CorrelationId` が載り、クライアントでは `RemoteRepositoryException.CorrelationId` として取り出せます。
スタックトレースを含む例外全体は、常にサーバー側へ記録されます（`ILoggerFactory` 経由・カテゴリ `QuickER.RemoteServer`。ロギング未構成のホストでは何もしません）。
そのログ行にも同じ相関 ID が載るので、利用者から報告された ID を突き合わせれば、内部メッセージ（テーブル名・列名・接続文字列・ファイルパス）を信頼境界の外へ出さないまま、完全な記録に辿り着けます。

メッセージを透過させたい場合は、`MapGeneratedRemoteEndpoints(exposeErrorDetails: true)` を渡してください（このとき `CorrelationId` は null です）。
定型は `exposeErrorDetails: app.Environment.IsDevelopment()` です。
これを生成時オプションでなく実行時引数にしているのは、同じ生成物のまま開発と本番を使い分けられるようにするためです。
スイッチが変えるのは、クライアントから見える 500 と 503 の内容だけです。
サーバー側のログ出力と `OnServerError` フックはどちらのモードでも例外そのものを受け取ります。
また 400（上記のとおりリクエスト読み取りの失敗内容がそのまま載ります）と 409 の競合内訳（`Reason` / `EntityType` / `Key`。再取得リトライを組むための材料です）は自前の文言なので、スイッチの影響を受けません。
バイナリ転送エンドポイントの 500 も同じスイッチに従います。

### 届かないサーバーと結果の分からない書き込み

**`RemoteConnectivity.IsUnreachable(exception)` は、失敗した呼び出しが答えを得られなかったかを答えます。**
何も送られなかったとき（接続を断られた・名前を解決できなかった・接続の試みが時間切れになった）と、答えが届かなかったとき（接続がリセットされた・切れた、応答が HTTP でなかった、`HttpClient` のタイムアウトが切れた、ゲートウェイが 502・503・504 を返した、2xx の本文がエンドポイントの答えでなかった）に `true` を返します。
呼び出し元自身の取り消し、サーバーが返したどの状態コード（400・404・409・422・500）、制約違反のような DB が返したエラー、`WriteOutcomeUnknownException` には `false` を返します。
直結のリポジトリの失敗も同じ規則で読みます：開けなかった・切れた DB の接続と、コマンドのタイムアウトは届かないとみなします。
`AggregateException` は、中の例外がどれも届かないときだけ届かないとみなします。
DB の規則は SqlClient・Npgsql・MySql.Data・MySqlConnector・ODP.NET で確かめています。
ほかのドライバも同じ規則を通りますが、約束はしません。

デスクトップアプリは、サーバーに届かないときにローカルの DB へ切り替えるのに使えます。

```csharp
try
{
    orders = await remoteOrders.GetAllAsync();
}
catch (Exception ex) when (RemoteConnectivity.IsUnreachable(ex))
{
    orders = await localOrders.GetAllAsync();
}
```

**答えの失われた変更は `WriteOutcomeUnknownException` で投げられます。**
リモートのリポジトリは、`InsertAsync`・`UpdateAsync`・`DeleteAsync`・2 つの `SaveAsync`・無制限バイナリ列の書き込みについて、要求がサーバーに届いたかもしれず答えが届かなかった失敗を包みます。
サーバーは変更をコミットしているかもしれず、書き込みは冪等キーを持たないので、確かめずに書き直すと 2 回適用されることがあります。
`Operation` が呼び出しを名指し、元の失敗は `InnerException` にあります。
包みには `IsUnreachable` が `false` を返すので、上のような切り替えは書き込みを繰り返しません。
もう一度試す前に、行を読み直して変更が行われたかを確かめてください。
何も送る前の失敗は包まず、読み取りはどれも包みません。

直結のリポジトリも、答えが失われた書き込みを DB がコミットしているかもしれない所で同じように包みます：SQL Server の QuickER 版リポジトリと、どのプロバイダの EF Core 版リポジトリです。
自動コミットの文か、その呼び出し自身のトランザクションの COMMIT で起きた、`IsUnreachable` が `true` を返す失敗を包みます。
対象は `InsertAsync`・`UpdateAsync`・`DeleteAsync`・`BulkInsertAsync`・2 つの `SaveAsync`・`ExecuteDeleteAsync`・無制限バイナリ列の書き込み・`ExecuteSqlAsync` です。
接続を開く間の失敗、COMMIT より前の呼び出しのトランザクションの中の失敗（トランザクションは巻き戻ります）、外のトランザクションに加わる呼び出し（Save フックの文脈か、接続が参加した `TransactionScope`。結果は外のコミットが決めます）は包みません。
SQLite とインメモリはプロセスの中で動くので、投げません。

**生成サーバーは、DB を使えなかったときに 503 を返します。**
`IsUnreachable` が `true` を返す DB の例外を含む失敗と、サーバー自身のリポジトリが投げた `WriteOutcomeUnknownException` には、500 の代わりに 503 を返します。
サーバーは 500 と同じくログに記録して `OnServerError` を呼び、メッセージの扱いも `exposeErrorDetails` が同じく決めます。
ほかの失敗は 500 のままです。
DB の例外を含まないネットワークの失敗（フックや手書きの partial が呼んだ HTTP など）も 500 のままにし、サーバーの不具合を一時的な停止に見せません。
クライアントは 503 を答えが来なかったものとして扱います：読み取りは `IsUnreachable` が `true` を返す `RemoteRepositoryException` で失敗し、書き込みは `WriteOutcomeUnknownException` で投げられます。
OpenAPI の説明書はどの操作にも 503 を載せ、要求のタイムアウトは 504 のままです。

**既知の割り切り**

- タイムアウトを守らないドライバは、呼び出しが戻らないことがあり、戻るまで何も判定しません。
  MySql.Data は接続のタイムアウトを過ぎてもサーバーのハンドシェイクを待ち、MySql.Data も ODP.NET もロックを待つ文を `CommandTimeout` で止めません。
  MySQL では、その自動コミットの文がクライアントが諦めた後にコミットしました。
  そうした呼び出しは `CancellationToken` で区切ってください。
- OS の接続のタイムアウトより短い `HttpClient.Timeout` は、接続の試みをタイムアウトで終わらせます。
  これは要求を送った後のタイムアウトと見分けられないので、送っていない書き込みが `WriteOutcomeUnknownException` で投げられます。
- そうした書き込みが行われたかは、DB と時機に依ります。
  SQL Server では、ロックを待つ自動コミットの文の間の接続のリセットがロックの解放と競うので、行が書かれることも書かれないこともあります。
  PostgreSQL と Oracle は書きました。
  COMMIT の答えが届く途中の切断も同じ規則で包みますが、意図して起こせないので、代わりの失敗を入れて確かめています。
- 失敗した書き込みがトランザクションを終える間に接続が切れたとき、生成コードは巻き戻しと破棄の失敗を無視して元の失敗を報告します。
  トランザクションは、セッションが終わるときに DB が巻き戻します。
- DB の規則は Windows と Linux（CI の Ubuntu のランナーで、コンテナの実 DB を相手に）で確かめています。
  ODP.NET は、閉じたポートを 2 つの OS で違うエラー番号で報告します。
  Windows は約 2 秒の後に接続を断り、ODP.NET はリスナーが答えなかったこと（12541）を報告します。
  接続のタイムアウト（50000）か、接続記述子の TRANSPORT_CONNECT_TIMEOUT（12170）がそれより短ければ、先に切れたタイムアウトを報告します。
  Linux はすぐ接続を断り、ODP.NET は断られた TCP の接続（50232）を報告します。
  規則は、どれも答えの来なかった失敗として読みます。
  ほかの OS では確かめていません。
- DB の規則は、MySQL と Oracle のドライバのエラー番号をリフレクションで読みます。
  トリミングして発行したアプリではそのプロパティが削られることがあり、そのときその失敗は答えがあったと判定されます。
  ランタイムのパッケージはトリミングの注釈を持ちません。
- EF Core の再試行の実行戦略（`EnableRetryOnFailure`）は、答えの失われた COMMIT を再試行することがあるので、書き込みが 2 回行われることがあります。
  QuickER が見るのは最後の試行の失敗だけです。
- 呼び出し元が自分で開いた接続を EF Core のコンテキストへ渡したとき、リポジトリは書き込みの後もその接続を開いたままにし、閉じません。
  そうした接続で確かめているのは、成功する書き込みだけです。

### クライアントの登録と HttpClient

**どちらの登録オーバーロードにも keyed 版があり、複数のバックエンドを同時に抱えられます。**
`AddGeneratedHttpRemoteRepositories(serviceKey, baseAddress)` と `AddGeneratedHttpRemoteRepositories(serviceKey, httpClientFactory)` は `I{Entity}RemoteRepository` をサービスキー付きで登録し、方言別拡張が元から持つ keyed 版（`AddGeneratedSqliteRepositories(serviceKey, connectionString)`）と対になります。
ハイブリッド構成はこの形で組みます。
サーバーを HTTP で 1 つのキーへ、ローカル DB をもう 1 つのキーへ登録し、利用側が欲しい方を名指しで受け取ります。

```csharp
services.AddGeneratedHttpRemoteRepositories("server", "https://server:5001/quicker");
services.AddGeneratedSqliteRepositories("local", localConnectionString);

// コンストラクタ引数:
//   [FromKeyedServices("server")] IOrderRemoteRepository remote
//   [FromKeyedServices("local")]  IOrderRepository       local
```

ベースアドレス版が作る共有 HttpClient も同じキーで登録されるため、非 keyed 登録とも別キーとも衝突せず、所有者が DI コンテナである点も非 keyed 版と同じです。
keyed 登録と非 keyed 登録は別の名簿で（keyed 登録は `GetRequiredKeyedService` にしか応えません）、同じキーへ 2 回登録すると後の登録が有効になります。
このキーの上にアプリ全体を組み、サーバーへの届き方を設定で選ぶ例は、[デスクトップアプリで接続先を切り替える](#デスクトップアプリで接続先を切り替える)にあります。

**ファクトリ版が返す HttpClient の所有権は、呼び出し側にあります。**
`AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)` はリポジトリ解決のたび（スコープ×エンティティ数だけ）ファクトリを呼び出し、返された HttpClient は生成コードも DI コンテナも破棄しません。
共有インスタンスか `IHttpClientFactory` 管理のインスタンスを返してください（毎回 new するとソケットが枯渇します）。
ベースアドレス版は共有インスタンスを 1 つだけ作り、それを DI コンテナが所有します（`ServiceProvider` の破棄と同時に HttpClient も破棄されるため、破棄済み provider から取得したリポジトリを使うと `ObjectDisposedException` になります）。

**ベースアドレス版が作る HttpClient は、タイムアウトを持たず 5 分でコネクションを作り直します。**
`PooledConnectionLifetime`（`SocketsHttpHandler`）を設定しているのは、長命のシングルトンが最初に解決したアドレスを固定し続けず、DNS 変更に追従するためです。
`Timeout` は `Timeout.InfiniteTimeSpan` にしています。
`HttpClient.Timeout` は本文を含むリクエスト全体に掛かるため、既定の 100 秒では大きな blob 転送が途中で切られてしまうからです。
したがって**個々の呼び出しの制限時間は、もともと渡している `CancellationToken` で与えてください**（それがタイムアウトです）。
クライアント全体に有限の期限を持たせたい場合はファクトリ版を使い、自分で構成した HttpClient を渡してください（ファクトリ版の HttpClient は利用者の所有物で、生成コードは設定に手を入れません）。

### HTTP/2 で使う

**生成クライアントは HttpClient に設定した HTTP の版で話し、既定では HTTP/1.1 のままです。**
送る要求はどれも、HttpClient の `DefaultRequestVersion` と `DefaultVersionPolicy` に従います：JSON の要求、blob の読み取り・書き込み・削除、[双方向同期](#http-越しにサーバーへ届く)の要求と blob のコピーです。

ふつうの構成では、サーバーはそのままにして、クライアントの側で選びます。

- **サーバー**：エンドポイントを HTTPS で公開し、Kestrel の既定のプロトコルのままにします。
  HTTP/1.1 と HTTP/2 の両方を受け、接続ごとに ALPN で版が決まります。
- **クライアント**：ファクトリ版で登録し、`DefaultRequestVersion = HttpVersion.Version20`・`DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower` にした HttpClient を渡します。
  HTTP/2 を話せないサーバーとは、失敗せずに HTTP/1.1 で話します。

```csharp
services.AddGeneratedHttpRemoteRepositories(_ => sharedHttp2Client);

// sharedHttp2Client は 1 回だけ作る:
//   new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
//   {
//       BaseAddress = new Uri("https://server:5001/quicker/"),
//       DefaultRequestVersion = HttpVersion.Version20,
//       DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
//   }
```

平文の HTTP では版を交渉しないので、HTTP/2 にするには最初から両側をそう設定します：Kestrel のエンドポイントを `HttpProtocols.Http2` だけにし、クライアントは `HttpVersionPolicy.RequestVersionExact` にします。
HTTP/1.1 のままのクライアントはそのサーバーに届きません。

**HTTP/2 が効くのは、1 つのクライアントが多くの要求を同時に出すときや、認証のトークンのように大きなヘッダーの小さな要求を多く送るときです。**
1 つの接続に要求を多重化し、ヘッダーを圧縮します。
ブラウザは 1 つのホストへ HTTP/1.1 の接続を少ししか開かないので、ブラウザのフロントや通知の流れにも効きます。

**よくある構成のいくつかでは、HTTP/1.1 のほうが既定として向いています。**

- サーバーを平文の HTTP で動かしている（HTTP/2 にするには両側を一緒に切り替える必要があります）。
- リバースプロキシが後ろのサーバーと HTTP/1.1 で話す（HTTP/2 が届くのはプロキシまでです）。
- TLS の中身を検査するネットワーク機器があり、HTTP/2 を正しく扱えないことがある。
- 遅延の大きい回線で大きな blob をよく転送する（HTTP/2 のストリームごとの流量の制御で、1 つの転送が遅くなることがあります）。
- 使い方が双方向同期中心で、要求を表ごとに順に送るので、多重化の出番がほとんど無い。

生成クライアントは 1 つの HttpClient ですべての要求を送るので、版の設定は全部の要求に掛かります。
blob だけを HTTP/1.1 で、JSON の要求を HTTP/2 で送りたいときは、要求ごとに版を設定する `DelegatingHandler` をその HttpClient に挟みます（測って必要が見えるまでは、たいてい要りません）。

そのまま当てはまる振る舞いが 2 つあります：サーバーの上限を超えるアップロードは HTTP/1.1 と同じく 413 で断られ、本文の途中でクライアントがストリームをリセットすると障害として記録されることがあります（[運用上の注意](#運用上の注意)）。

### health エンドポイント

`MapGeneratedRemoteEndpoints` は `GET {prefix}/health` も同時にマップし、サーバーが待ち受け始めた時点で本文なしの 200 を返します。
DB には意図的に触らないので、「プロセスが上がっていてエンドポイントがマップされている」ことだけを表します。

クライアント側は `Http{Entity}RemoteRepository.PingAsync` がこれを呼びます。
到達できない事象（接続拒否・DNS/TLS 失敗・HttpClient 自身のタイムアウト・成功以外のステータス）は、すべて例外でなく `false` として返します。
そのため、起動待ちループの条件にそのまま使えます（渡したトークンのキャンセルは例外になるので、呼び出し側のタイムアウトとサーバー停止は区別できます）。

ただし「HttpClient 自身のタイムアウト」は、既定の登録では通らない経路です。
ベースアドレス版が作る HttpClient は `Timeout.InfiniteTimeSpan`（前述）のため、接続だけ受け付けて応答を返さないホストに対しては、`false` を返さず待ち続けます。
待ち続けさせたくない場合は、期限付きの `CancellationToken` を渡す（この場合は `false` ではなく `OperationCanceledException` になります）か、`Timeout` を自分で設定した HttpClient をファクトリ版で登録してください（こちらは `false` で戻ります）。

エンドポイントはグループの一員なので、グループに付けた認可はここにも効きます。
プレフィックスと health ルートは公開定数 `RemotePaths.DefaultPrefix`（`"/quicker"`）と `RemotePaths.HealthRoute` として両側が参照し、値の正本を 1 箇所に保ちます。

### サーバー側の構成と拡張

サーバーファイルは ASP.NET Core の FrameworkReference（`Microsoft.AspNetCore.App`）が必要です（SDK が `Microsoft.NET.Sdk.Web` のプロジェクトなら追加設定は不要です）。
その固定エンジンは共有コードのため、`--use-runtime-packages` では `QuickER.Runtime.AspNetCore` が提供し、参照するのはサーバーファイルを載せるプロジェクトだけです（[ランタイムパッケージ参照モード](#ランタイムパッケージ参照モード--use-runtime-packages)を参照）。

**生成サーバークラスは拡張できます。**
`GeneratedRemoteEndpoints` は `partial` クラスなので、生成物と並べて独自のエンドポイントヘルパを同じクラスへ置けます。
また `static partial void OnServerError(HttpContext, Exception)` フックを別パートで実装すると、エンドポイントが HTTP 500 を返すたびに独自処理（通知・メトリクス・追加ログ）を差し込めます。
組み込みログの後に実行され、実装しなければコンパイル時に呼び出しが消えます。
フック内で例外が起きても隔離され、元のエラー応答を妨げません（フックの例外はサーバーログへ記録して握り潰します）。
同じプレフィックス配下への追加エンドポイントは、`MapGeneratedRemoteEndpoints()` が返す `RouteGroupBuilder` へ直接 Map しても構いません。

### 運用上の注意

**0.x の間はワイヤ形式の互換を約束しないため、クライアントとサーバーは同時に再生成し、同時に配置してください。**
サーバーだけを先に更新しても、不一致はバージョンエラーとして報告されません。
新しいエンドポイントが受け付けなくなったリクエストは、ただの転送失敗（404 や 400）として返ります。
バイナリエンドポイントが自分の出す 404 へマーカーを載せている（後述）のも、クライアントが 404 を一律「データなし」と読まないためです。

**更新系の操作（`Insert` / `Update` / `Save` / `SaveMany` / `Delete`）に、HTTP レベルの自動リトライ（Polly 等）を掛けないでください。**
冪等キーを持たないため、実際には成功したのに応答が返る途中で失われたリクエストを再送すると、二重に適用されます（挿入の重複、あるいは版が二度進んで次回保存が偽の競合になる、など）。
リトライしてよいのは読み取り専用の操作（`GetById` / `GetAll` / 名前付きクエリ）と health エンドポイントなので、ポリシーはクライアント全体でなく、それらへ限定してください。

**クライアントがいなくなった要求には応答を返さず、サーバーの障害としても記録しません。**
クライアントがリセットした接続と、中断された接続は、例外の型で見分けます。
要求の `RequestAborted` が立った後は、取り消し・I/O の失敗・DB の例外もこれに数えます（ドライバはコマンドの取り消しを自分の型で報告します。SqlClient の `SqlException` がその例です）。
このような要求は `QuickER.RemoteServer` のカテゴリに Debug で 1 行だけ記録し、Error のログにも `OnServerError` のフックにも出しません。
それ以外の失敗は、クライアントがいなくなっていても、サーバーの障害（500・ログ・フック）のままです。
クライアントが遅い要求をあきらめるのはふつうに起きることで、その遅い経路で起きた不具合は見えなければならないためです。

**HTTP/2 では、本文の途中でクライアントがストリームをリセットすると、障害として記録されることがあります。**
HTTP/2 はリセットを型を持たない `IOException` で報告するので、見分けられるのは、要求のトークンが既に立っているときだけです。
負荷の下では、失敗を分類した後にトークンが立つことがあり、そのとき要求は 400 か 500 として答えられ、Error のログが残ります。
HTTP/1.1 のリセットは自分の例外の型を持つので、この隙間はありません。

**ホストの要求のタイムアウトで打ち切られた要求には、504 で答えます。**
`RequestTimeouts` のミドルウェア（`AddRequestTimeouts`・`UseRequestTimeouts`・戻り値のグループへの `WithRequestTimeout`）を使うと、タイムアウトが起こした失敗は、取り消しとしてミドルウェアへ返り、ミドルウェアがタイムアウトの状態コード（既定は 504）で答えます。
クライアントはその状態コードの `RemoteRepositoryException` を投げるので、時間切れになった書き込みを「済んだ」と報告することはありません。
応答が始まった後なら、ホストは接続を切り、クライアントには完全な応答でなく途切れた応答が届きます。
本文の受信中にアップロードが時間切れになると、Kestrel が `Microsoft.AspNetCore.Server.Kestrel` のカテゴリに Error を 1 件記録します（「automatic draining of the request body failed」）。
これは、タイムアウトが取り消した本文の読み取りを Kestrel が片づける処理で、生成したエンドポイントの外のものです。
504 はクライアントへ届きます。
`RequestTimeouts` でなく、自分の連結トークンで `RequestAborted` を差し替えるミドルウェアは、クライアントがいなくなったことと見分けられず、その要求は応答なしで終わります。

### バイナリ転送エンドポイント（無制限バイナリ列の Stream アクセサ）

無制限バイナリ除外（`--exclude-unbounded-binary-columns`）と併用すると、除外列の Stream アクセサ（`Read/Write{Column}Async`）が HTTP でストリーミング転送されます。
JSON エンベロープ（`POST` + Base64）では巨大 blob のメモリ膨張を避けられないため、これらは意図的に REST 風の第 2 形式（動詞分離・生ボディ・`application/octet-stream`）を使います。
除外列ごとに、次の 3 エンドポイントが生成されます（`{列名}` は C# プロパティ名）。

| 動詞・URL | 意味 | 応答 |
|---|---|---|
| `GET {prefix}/{エンティティ}/{列名}?id=` | ダウンロード（本文を宛先へストリーム） | 200＋`application/octet-stream`（空 blob も 200）／行なし・NULL は **404**（クライアントで `false`）／`id` 欠落・不正は **400** |
| `PUT {prefix}/{エンティティ}/{列名}?id=` | アップロード（生ボディ・`Content-Length` 必須） | 成功 **204**／行なし **404**（`false`）／`Content-Length` 欠落（chunked）は **411**／宣言長が上限超過なら **413**／`id` 欠落・不正は **400** |
| `DELETE {prefix}/{エンティティ}/{列名}?id=` | 列を `NULL` へ（`Write(id, null)` 相当） | 成功 204／行なし 404／`id` 欠落・不正は **400** |

- **これらのエンドポイント自身が返す 404 には、`Type` が `"NotFound"` の `RemoteError` 本文が載ります。**
  クライアントで `false` になるのは、この marker 付きの 404 だけです。
  本文なしの素の 404（ベースアドレスやプレフィックスの誤り、消えたルート、プロキシ自身の応答）は「データなし」と区別できないため、クライアントは `RemoteRepositoryException` として送出します。
  設定ミスが空の結果に化けません。
  411 にも同様に `RemoteError` 本文が載ります（`Type` は他の分類済み拒否と同じ `"BadRequest"`）。
- **キーは URL クエリ `?id=`** で運びます（本文は blob 本体に使うため）。
  VO キーは JSON エンベロープと同一規則（内包値）で直列化されます。
- **0 バイトの PUT（空ボディ）と `NULL` 化（DELETE）は、構造的に区別されます**（前者は `Read` が `true` と空、後者は `false`）。
- **宣言長は本文を読む前に検査されます。**
  書き込みは本文を読む前に、宣言された `Content-Length` ぶんの領域を確保します（SQLite は先に `zeroblob(宣言長)` を割り当てます）。
  一方、ホストのサイズ上限は「本文を実際に読んだとき」にしか発火しません。
  そこで宣言長をエンドポイントの実効上限と先に突き合わせ、超過していれば書き込みを 1 度も呼ばずに 413 で拒否します。
  実効上限は次の順で決まります。
  エンドポイント自身のサイズ上限メタデータがあれば、その値です（後述のオプトインは、これで解除します）。
  無ければ、ホストが公開している上限です。
  ホストが上限を公開しない配置（IIS アウトオブプロセス等）では、Kestrel 既定の 30,000,000 バイトです。
  上限を報告できない配置でも、報告できる配置と同じ宣言長を拒否します（任意サイズを黙って受けません）。
  ホストが上限を全体で解除していても、オプトインしていなければこの既定が効くので、これらのエンドポイントでも解除したい場合は、オプトイン（またはグループへのサイズ上限メタデータ付与）を使ってください。
  `?id=` のキーは長さを見る前に復元するので、キーが不正で、長さの宣言が無い（411）か上限を超える（413）要求には、キーの 400 で答えます。
- **バイナリ PUT のリクエストサイズ制限解除はオプトインです**（`MapGeneratedRemoteEndpoints(access, prefix, exposeErrorDetails, allowUnboundedUploads)`）。
  既定は `false` で、上記の上限がこのエンドポイントに効き、超過は 413 で拒否されます。
  GB 級を扱うときだけ `allowUnboundedUploads: true` を渡してください。
  **任意サイズの本文を受けるエンドポイントは DoS 面になるため、`RemoteAccess.RequireAuthorization` との併用を強く推奨します。**
  解除すると宣言長の検査も外れるため、本文を 1 バイトも送らずに、宣言長ぶんの blob 先行確保を毎回させられるようになります（確保はリクエスト失敗時にロールバックされますが、その I/O は消費されます）。
  影響を受けるのはバイナリ PUT のみです（JSON エンドポイントは常にホストの上限のままです）。
  オプトインは戻り値の `RouteGroupBuilder` から上限を付け直せません。
  アップロードのエンドポイント自身に付くので、グループより優先されるためです。
  別の値にする場合は、オプトインせずに、戻り値のグループへサイズ上限のメタデータ（`RequestSizeLimitAttribute` など）を付けてください。
- **要求の本文をバッファリングするホスト（`EnableBuffering`）でも受け付けます。**
  アップロードはバッファリングしたストリームが報告する長さに依らず、本文を今の位置から、宣言された `Content-Length` ちょうどだけ読みます。
  エンドポイントより前で本文の一部を読むミドルウェアは、`Request.Body.Position` を 0 に戻してください。
  戻さないと、アップロードが受け取るバイト数が宣言より少なくなり、失敗します。
- クライアント（`Http{Entity}RemoteRepository`）は、`GET` を `ResponseHeadersRead` で受けて宛先へ O(チャンク) でコピーし、`PUT` は `Content-Length` 付きで送ります。
  非シーク Stream で `length` を渡さない場合は、送信前に `ArgumentException` になります（既存の長さ契約と同一です）。
  本文は直結と同じ長さの検査を通して読みます。
  `length` より先に終わる Stream と `length` を超えて続く Stream は、宣言した本文を送り終える前に `ArgumentException`（`ParamName` は `length`）になり、サーバーは何も保存しません。
  転送に従うために HTTP レイヤが本文を送り直すときは、シークできる Stream を最初の送信の開始位置から読み直します。
  シークできない Stream は 2 回送れないので、転送に従うと `HttpRequestException` で失敗します。
  **渡した Stream の所有権は呼び出し側のまま**で、クライアントは閉じも破棄もしません（直結実装と同じで、実装を差し替えても Stream の扱いが変わりません）。
- **クライアントは、エンドポイントが返す形の成功応答だけを成功にします。**
  `GET` は 200 かつ `application/octet-stream`、`PUT` と `DELETE` は 204 のときだけ成功です。
  それ以外の成功応答はステータスコードつきの `RemoteRepositoryException` になり、そのとき `GET` は宛先へ何も書きません。
  そうした応答はセッション切れをサインインページへ転送する認証プロキシのように、エンドポイントの手前にある別物が返したものです。
  成功と読むと、そのページを blob として保存したり、サーバーに届いていない書き込みを保存済みと報告したりします。
  JSON の操作も同じ理由で期待した JSON でない成功応答を失敗にしています。
  HTTP 越しの双方向同期の blob のコピーも同じクライアントを通るので、同じ規則に従います。
- **`PUT` には `Expect: 100-continue` を付けます。**
  クライアントはサーバーがヘッダーを見るまで本文を送らないので、宣言長が上限を超えるアップロードは、本文を送る前に 413 の `RemoteRepositoryException` になります。
  付けないと、サーバーは本文を読まずに接続を閉じ、その後のリセットで 413 が失われて接続エラーになることがあります。
  サーバーの `100 Continue` を待つ時間はハンドラーの `Expect100ContinueTimeout`（既定は 1 秒）で、過ぎると本文を送ります。
  そのため、`100 Continue` を返さない中継を挟むと、アップロードごとに最大でその時間だけ待ちます。
  待ち時間を変えるには、`HttpClient` ファクトリ版の登録でクライアントを渡し、その `SocketsHttpHandler` に設定してください。
  `Expect` ヘッダーを 417 で拒否する中継の下では、アップロードは状態コード 417 の `RemoteRepositoryException` になります。
- **`WithUnboundedBinary()` / `Query()` / 生 SQL のリモート化はスコープ外です**。

### OpenAPI の説明書（--generate-openapi）

生成のエンドポイントは、ASP.NET Core の OpenAPI のパッケージ（`Microsoft.AspNetCore.OpenApi`）が読むメタデータを持ちます。
操作ごとに、タグ（エンティティのルート名）・要求と応答の型・状態コードを持ちます。
状態コードは、どの操作も 400 と 500、`Update`・`Save`・`SaveMany` は 409、`Save`・`SaveMany` は 422、バイナリ転送のエンドポイントは答える 404・411・413 です。
グラフ保存の操作は説明文も持ちます。
ホストが `AddOpenApi` と `MapOpenApi` を呼ぶまで説明書は出ず、生成コードはこのパッケージを参照しません。
生存確認のエンドポイントと同期のエンドポイントは説明書に載せません（生成のクライアントのための路で、契約ではありません）。

**変換なしでは、スキーマは通信と合いません。**
パッケージはホストの JSON の設定でスキーマを書くので、名前は camelCase・値オブジェクトは `{value, displayValue}`・列挙は数になりますが、通信はどれも違います（[転送されるもの](#転送されるもの)）。
変換なしでは、操作の `operationId` もありません。

`--generate-openapi`（生成ダイアログ：OpenAPI の説明書を生成する）が変換を足します。
HTTP サーバーの生成が要り、無ければ生成時エラーで止まります。
サーバーのファイルの隣に `{ベース名}.OpenApi.g.cs`（分割・層別の出力ではサーバー層の `OpenApi.g.cs`）を出し、拡張メソッド `AddGeneratedRemoteOpenApi` を持ちます。
サーバーを載せるプロジェクトは `Microsoft.AspNetCore.OpenApi` を自分で参照します。
版はターゲットフレームワークと同じ主版（`net10.0` なら 10.0.x、`net11.0` なら 11.0.x）にし、`Microsoft.OpenApi` は直接参照しません：10.0.x は Microsoft.OpenApi 2.x を、11.0.x は 3.x を連れてきます。
同じ生成ファイルがどちらの版でもコンパイルでき、同じ形を説明します。
QuickER のテストが説明書を作って確かめるのは 2.x だけで、3.x ではファイルがコンパイルできることを確かめ、ホストが書く説明書は確かめません。

```csharp
builder.Services.AddOpenApi(options => options.AddGeneratedRemoteOpenApi());

var app = builder.Build();
app.MapGeneratedRemoteEndpoints(RemoteAccess.RequireAuthorization);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // GET /openapi/v1.json
}
```

変換は説明書を通信の形にそろえます。

- プロパティ名は C# の名前（PascalCase）で、必須の名前も同じです。
- 値オブジェクトは中身の値として、生成器が知る制約と一緒に書きます（文字列の最大長と、decimal の精度とスケールが許す範囲）。
  `OnValidate` に書いた規則は載りません。
- `RowState` と `ConcurrencyMode` は、宣言どおりの名前だけを許す文字列です。
- 生成の型は、ほかのプロパティを許しません（`additionalProperties: false`）。
- 操作の `operationId` は `{タグ}_{操作}` です（例：`Customer_GetById`）。
- `Insert`・`Update`・`Save` の応答の列の値はエンティティごと（`{エンティティ}Values`）に書き、グラフ保存の `Saved`・`Unsaved` の一覧は、保存が届くすべてのエンティティの行を並べます。
- 親参照を読む名前付きクエリの行は、その操作のコンポーネント（`{tag}_{query}Row`）で説明します。
  エンティティのスキーマに、読んだ親参照ごとに親のスキーマか `null` を足したものです。
  null の親参照は書かないので、親参照は必須にしていません。
- `GetById` と、1 行か null になりうる値を返す名前付きクエリの本文は `null` になりえます。
- 除外した無制限バイナリ列は値として運ばないので、`null` になりえます。
- `DateTime` は時差なしで運ぶので、`date-time` の format を付けません。
  `DateTimeOffset` は format を付けます。
- `SaveMany` の要求の行は `null` になりえます（サーバーはその行を飛ばし、同じ位置に `null` を返します）。

**説明書は開発中だけ配ってください。**
生成のエンドポイントは信頼できるネットワークの内側が前提で（[認可とネットワーク境界](#認可とネットワーク境界)）、説明書はエンドポイントが届くすべての表と列を並べます。

**説明書から作ったクライアントも、スキーマでは表せない 3 つのことを知っておく必要があります。**

- 大きな数：2^53 を超える `long` と `decimal` は JSON の数で運ぶので、`number` として読む JavaScript のクライアントでは桁が落ちます。
- `DateTime`：時差も `Z` も付けずに運び、サーバーは書かれたとおりに保存します。
- グラフ保存：`RowState` の意味と、`Saved`・`Unsaved` の行を送った行に位置で突き合わせることは[転送されるもの](#転送されるもの)に、競合が答える 409（クライアントは読み直してやり直す）は[エラーの分類](#エラーの分類)に書いてあります。
  グラフ保存の操作の説明文も、同じことを短く書いています。

**同じアプリにエンドポイントを 2 回張ると、2 つの操作が同じ `operationId` を持ちます。**
生成のエンドポイントはエンドポイント名を持たないので、ルーティングは困りません。
説明書の中で一意にするには、プレフィックスごとに別の説明書にします。

```csharp
builder.Services.AddOpenApi("internal", options =>
{
    options.AddGeneratedRemoteOpenApi();
    options.ShouldInclude = description =>
        description.RelativePath?.StartsWith("internal/", StringComparison.Ordinal) == true;
});
```

操作を試す画面（Scalar・Swagger UI など）は別のパッケージです。`MapOpenApi` が配る URL を渡してください。

#### 既知の制限

- 自分のエンドポイントが生成の型を返すと、同じスキーマを共有するので、通信の形で書かれます。
- コンポーネントの並びは、サーバーのカルチャに従います（パッケージがそう並べるためです）。

## デスクトップアプリで接続先を切り替える

デスクトップアプリは、生成コードが今持つ登録だけで、データの置き場所を設定で選べます。
この節では、HTTP 越しのサーバー・SQL Server への直結・端末の SQLite だけ、の 3 つのモードを持つアプリを組みます。
どのモードでも、端末の SQLite は[双方向同期](#双方向同期の支援--generate-sync-support)でサーバーとそろえます。
ビルドはマルチターゲット（`--repository-dialects sqlserver,sqlite`）で、`--generate-sync-support` と `--generate-remote-services` を付けます。
例は QuickER 版の Repository で書きます（EF Core 版とインメモリの登録には keyed 版がありません）。

### どの型に依存するか

**どのモードでも動かしたいコードは、`I{Entity}RemoteRepository` に依存させます。**
HTTP のクライアントは、この契約だけを登録します。
SQL Server と SQLite の登録は `I{Entity}Repository` を登録し、同じスコープの同じインスタンスを `I{Entity}RemoteRepository` としても返します。
`I{Entity}Repository` だけにあるもの（`Query()`・生 SQL・一括追加）はネットワークを越えないので（[リモート対応インターフェイス](#リモート対応インターフェイス--generate-remote-contracts)）、それが要るコードは端末の DB に対して、そのキーで書きます。

### モードごとの登録

```csharp
using Sqlite = MyApp.Repositories.Sqlite;   // 自分のビルドの SQLite の Repository の名前空間

public enum BackendMode { Http, SqlServer, LocalOnly }

public sealed record BackendSettings(
    BackendMode Mode,
    string LocalConnectionString,
    string ServerAddress,
    string SqlServerConnectionString);

public static class BackendRegistration
{
    public static IServiceCollection AddBackend(this IServiceCollection services, BackendSettings settings)
    {
        // 1. 先に端末の DB：同期のエンジンは "local" で登録した接続ファクトリを包む
        services.AddGeneratedSqliteRepositories(serviceKey: "local", settings.LocalConnectionString);

        // 2. サーバーの側を "server" で。そこへ届く差分ソースも一緒に
        switch (settings.Mode)
        {
            case BackendMode.Http:
                services.AddGeneratedHttpRemoteRepositories("server", settings.ServerAddress);
                services.AddGeneratedHttpSyncSources(settings.ServerAddress);
                break;

            case BackendMode.SqlServer:
                services.AddGeneratedSqlServerRepositories(serviceKey: "server", settings.SqlServerConnectionString);
                services.AddGeneratedDirectSyncSources(serverServiceKey: "server");
                break;

            case BackendMode.LocalOnly:
                // "server" は端末の DB を読み書きし、接続はローカルの接続ファクトリで開く
                services.AddGeneratedSqliteRepositories(serviceKey: "server", settings.LocalConnectionString);
                services.AddKeyedSingleton<Sqlite.ISqlConnectionFactory>(
                    "server",
                    (provider, _) => provider.GetRequiredKeyedService<Sqlite.ISqlConnectionFactory>("local"));
                break;
        }

        // 3. 同期のエンジンは最後
        return services.AddGeneratedSyncEngine(localServiceKey: "local");
    }
}
```

| キー | `Http` | `SqlServer` | `LocalOnly` |
|---|---|---|---|
| `"local"` | 同期がそろえる SQLite の Repository | 同じ | 同じ |
| `"server"` | HTTP 越しの `I{Entity}RemoteRepository` | SQL Server の Repository | 端末の DB を読み書きする SQLite の Repository |
| キーなし | HTTP の差分ソースと `SyncEngine` | 直結の差分ソースと `SyncEngine` | `SyncEngine`（このモードでは解決しない） |

**登録は、端末の DB・サーバーの側・`AddGeneratedSyncEngine` の順にします。**
`AddGeneratedSyncEngine` はローカルのキーで登録した接続ファクトリを包むので、その登録が先に要ります（[組み立て方](#組み立て方)）。
キーはこのページのほかの例と同じで、アプリが読み書きする側を `"server"`、同期がそろえる SQLite を `"local"` にします。
差分ソースと `SyncEngine` にはキーを付けません（1 つのコンテナが持つエンジンは 1 つです）。

**利用する側はモードを知りません。**
サーバーに対して読み書きする画面は `[FromKeyedServices("server")] I{Entity}RemoteRepository` を受け取り、端末だけのモードでも同じ型で端末の DB を受け取ります。
同期した端末のデータを読む画面は `[FromKeyedServices("local")] I{Entity}Repository` を受け取ります。

**端末だけのモードでは、`"server"` の接続をローカルの接続ファクトリで開きます。**
これは `AddGeneratedSyncEngine` が包む接続ファクトリで、そこから渡す接続は開くたびに、同期のトリガーを張り、残っていればトリガーが見る印を戻します（[ローカル編集の捕まえ方](#ローカル編集の捕まえ方)）。
そのため、端末だけのモードの書き込みも未送信の変更として記録され、ほかのモードへ切り替えた後の最初の同期で送られます。
`"server"` が自分の接続ファクトリを持ったままだと、その接続はこの確かめを通らずに開きます。
この差し替えは `AddGeneratedSyncEngine` の後に置いてもかまいません。
差し替えはコンテナが組むときにローカルの接続ファクトリを引くので、どちらの順でも包んだ方を受け取り、エンジンが断るのは自分のローカルのキーで登録し直した接続ファクトリだけです。

**端末だけのモードは差分ソースを登録しないので、このモードでは `SyncEngine` を解決しません。**
解決すると、差分ソースが無くて失敗します。

**二度と同期しないアプリは、端末だけのモードで `AddGeneratedSyncEngine` を外してもかまいません。**
そのときは、接続が開いてもトリガーを張らず確かめもしないので、その間の書き込みが記録されるのは、前の同期が張ったトリガーがその表に残っているときだけです。
そのため、その DB を同期へ戻しても、エンジンを外していた間の変更が全部送られるとは限りません。

### 操作ごとにスコープを開く

**操作ごとにスコープを開き、その中で Repository とエンジンを解決します。**
Repository・`SyncEngine`・差分ソースは Scoped で、接続ファクトリ・SQL の実行器・共有の HttpClient はシングルトンで登録されます。
デスクトップアプリにはスコープを区切る要求が無いので、コマンドごとにスコープを開き、コマンドが終わったら破棄します。

```csharp
public sealed class CustomerListViewModel(IServiceScopeFactory scopeFactory)
{
    public async Task<bool> UpdateAsync(CustomerEntity customer, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredKeyedService<ICustomerRemoteRepository>("server");

        return await customers.UpdateAsync(customer, cancellationToken: ct);
    }

    public async Task<SyncResult> SyncAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<SyncEngine>().SyncAsync(cancellationToken: ct);
    }
}
```

ルートのプロバイダから解決した Scoped のサービスは、それが解決したもの（Save フックなど）と一緒にプロバイダの破棄まで生き続け、スコープを検証するコンテナではその解決が断られます。
そのため、ウィンドウと同じだけ生きるビューモデルは、Repository ではなく `IServiceScopeFactory` を受け取ります。
スコープを開いても接続は開きません（QuickER 版の Repository は呼び出しごとに接続を開き、呼び出しが終わると閉じます）。

### keyed services を持たない DI コンテナ

生成の登録は `IServiceCollection` に入り、そのファクトリは `GetRequiredKeyedService` を呼びます。
それを組むコンテナには次のものが要ります。

- keyed の登録（`ServiceDescriptor.IsKeyedService`）と `IKeyedServiceProvider`（生成のファクトリと `[FromKeyedServices]` のため）
- Scoped の寿命と `IServiceScopeFactory`
- 自分が作ったシングルトンの破棄（共有の HttpClient はこれで閉じます）

これらを持たないコンテナでは、同じ `IServiceCollection` から Microsoft.Extensions.DependencyInjection の `ServiceProvider` を組み、生成の登録はそちらに任せます。
アプリのコンテナにはその `IServiceScopeFactory` だけを渡し、それが開くスコープの中で Repository とエンジンを解決し、アプリを閉じるときにそのプロバイダを破棄します。

## ランタイムパッケージ参照モード（--use-runtime-packages）

既定では、生成コードはランタイム（スキーマ非依存の固定コード）込みのインライン出力で自己完結します。
`--use-runtime-packages` を指定すると固定コードを出力せず、次の NuGet パッケージへの参照で賄います（生成ヘッダと CLI 出力に、必要な PackageReference が案内されます。csproj には手動で追加してください）。

| パッケージ | 内容 | サードパーティ依存 |
|---|---|---|
| `QuickER.Runtime` | 共通基盤・方言中立の契約 | なし |
| `QuickER.Runtime.SqlServer` | QuickER の SQL Server 方言エンジン | Microsoft.Data.SqlClient |
| `QuickER.Runtime.Sqlite` | QuickER の SQLite 方言エンジン | Microsoft.Data.Sqlite・SQLitePCLRaw.bundle_e_sqlite3 |
| `QuickER.Runtime.EntityFrameworkCore` | EF Core 共通部品 | Microsoft.EntityFrameworkCore.Relational |
| `QuickER.Runtime.InMemory` | インメモリエンジン（テスト用） | なし |
| `QuickER.Runtime.AspNetCore` | 生成されるリモートエンドポイントのサーバー側固定エンジン | ASP.NET Core（NuGet 依存ではなく `FrameworkReference`） |
| `QuickER.Runtime.Sync` | 双方向同期エンジン（変更の記録・テーブル記述子・競合の型） | なし |

`QuickER.Runtime` 以外の 6 本は上表に加えて `QuickER.Runtime` への依存を宣言します（nuget.org の Dependencies 欄には、それも並びます）。

パッケージ版とツール版はロックステップ（同一バージョン）で公開されるため、両者には同じバージョンを使ってください。
0.x の間は minor 間の互換性を約束していません（[CONTRIBUTING](../CONTRIBUTING.ja.md) のバージョニング方針を参照）。
DI 登録拡張・`QuickErDbContext`・エンティティ別実装などのスキーマ依存物は、本モードでも常に生成側に出力されます。

### 生成ファイルとパッケージの対応（分割生成時）

ファイル分割生成では固定ランタイムとスキーマ依存コードが別ファイルに分かれ、固定ランタイム側のファイルはパッケージと 1:1 対応します。
命名は「ファイル名・名前空間サフィックス＝パッケージ名のサフィックス」という単一規則です（`Runtime.SqlServer.g.cs` → 名前空間 `{Runtime}.SqlServer` → パッケージ `QuickER.Runtime.SqlServer`）。
以下の `{Runtime}` はランタイム名前空間（既定 `{RootNamespace}.Runtime`）を指します。

| 生成ファイル（名前空間） | 対応パッケージ | 内容 |
|---|---|---|
| `Runtime.g.cs`（`{Runtime}`） | `QuickER.Runtime` | 共有基盤（基底クラス・属性・VO 基底・JSON コンバータ）＋方言中立の契約（`IRepository`・クエリ基盤・リモートクライアント固定部） |
| `Runtime.SqlServer.g.cs` / `Runtime.Sqlite.g.cs`（`{Runtime}.{方言}`） | `QuickER.Runtime.SqlServer` / `QuickER.Runtime.Sqlite` | 方言エンジン（方言 Repository 基底・式木翻訳・実行器・接続ファクトリ） |
| `Runtime.EntityFrameworkCore.g.cs`（`{Runtime}.EntityFrameworkCore`） | `QuickER.Runtime.EntityFrameworkCore` | EF Core 共通部品（`TContext : DbContext` ジェネリックの Repository 基底・VO 翻訳プラグイン） |
| `Runtime.InMemory.g.cs`（`{Runtime}.InMemory`） | `QuickER.Runtime.InMemory` | インメモリ基盤（ストア・Repository 基底・保存ステージング） |
| `Runtime.AspNetCore.g.cs`（`{Runtime}.AspNetCore`） | `QuickER.Runtime.AspNetCore` | サーバー側固定エンジン（`RemoteServerEngine`＝リクエスト読み取り・エラー分類・詳細公開ポリシー・バイナリ転送の補助・ CRUD／グラフ保存／重複事前チェック／バイナリ列の汎用エンドポイントマッピング） |
| `Runtime.Sync.g.cs`（`{Runtime}.Sync`） | `QuickER.Runtime.Sync` | 同期エンジン（`SyncEngine`・`SyncTable<,>`・`SyncTableDescriptor<,>`・変更の記録の `SyncLocalTracking` と `SyncLocalTrackingGuard`・オプション／結果／競合の型。リモートサービス併用時は同期エンベロープと HTTP ソース） |
| `Repositories.g.cs`・`Repositories.SqlServer.g.cs` / `Repositories.Sqlite.g.cs` / `Repositories.EntityFrameworkCore.g.cs` / `Repositories.InMemory.g.cs` / `Repositories.Sync.g.cs` / `Repositories.Http.g.cs`・`RemoteServer.g.cs` | —（対応パッケージなし＝常に生成） | スキーマ依存物のみ（per-entity の契約と実装・DI 登録・`QuickErDbContext` と Fluent 構成・射影 DTO・per-entity のエンドポイント（`GeneratedRemoteEndpoints`）・per-table の同期記述子・差分ソース・同期の DI 登録）。リモートサービス併用時、HTTP クライアント（`Http{Entity}RemoteRepository` と DI 登録）は専用の `Repositories.Http.g.cs` へ分かれ、契約ファイルはインターフェイスだけに保たれます（名前空間は契約と同一のため型名は変わりません） |

`Runtime.g.cs` は常に出力され、それ以降のファイルは有効にした機能の分だけ出力されます。
方言ファイルは QuickER 版 Repository を生成するとき、EF Core ファイルは `GenerateEfCoreRepositories`、インメモリファイルは `GenerateInMemoryRepositories`、ASP.NET Core ファイルは `GenerateRemoteServices`、同期ファイルは `GenerateSyncSupport` のときだけです。
参照すべきパッケージの集合と、そのまま一致します。

この構成のため、`--use-runtime-packages` の意味は 1 つに収まります。
**`Runtime*.g.cs` を 1 本も出力せず、生成コードの `using` が `{Runtime}…` ではなく固定のパッケージ名前空間（`QuickER.Runtime`・`QuickER.Runtime.SqlServer` …）を指すようになる**、それだけです。
`Repositories*` 側はモードの ON / OFF で内容が変わりません。

なお、ファイル名・名前空間の `EntityFrameworkCore` はパッケージ名へ揃えるためのもので、C# の型名はこれに揃えません（`EfCore{Entity}Repository`・`QuickErDbContext`・`AddGeneratedEfCoreRepositories`）。

`Entities.g.cs`・`ValueObjects.g.cs`・`EditModels.g.cs`・`Mappers.g.cs` は全体がスキーマ依存で、本モードでも内容は変わりません。
`RemoteServer.g.cs` もスキーマ依存ですが、分割時はその裏側の固定エンジンが `Runtime.AspNetCore.g.cs`（パッケージ参照モードでは `QuickER.Runtime.AspNetCore`）へ分かれ、ファイル本体には per-entity のエンドポイントと `OnServerError` フックだけが残ります。
非分割（インライン）生成では、エンジンが `RemoteServer.g.cs` 自身に同居します。
いずれの場合も ASP.NET Core の `FrameworkReference` を要するため別ファイルのままで、上記のそれ以外は非分割時に 1 ファイルへ連結されます。

## 層別フォルダ出力（--layered-output）

`--layered-output`（設定キー `LayeredOutput`・既定 OFF）は、分割生成された各ファイルを出力ディレクトリ配下の層別サブフォルダへ振り分け、各層を独立プロジェクトにできるようにします。
DDD 風のドメイン／プレゼンテーション／インフラストラクチャ分割と、リモートサービス生成時のサーバープロジェクトです。
`SplitFilesByCategory` を自動的に含意します（単一ファイルはフォルダへ割れないためです）。

バケットと層の対応は固定です。

| 層（既定フォルダ） | ファイル |
|---|---|
| ドメイン（`Domain/`） | `Entities.g.cs`・`ValueObjects.g.cs`・`Repositories.g.cs`（契約）・`Runtime.g.cs`（インラインランタイム） |
| プレゼンテーション（`Presentation/`） | `EditModels.g.cs`・`Mappers.g.cs` |
| インフラストラクチャ（`Infrastructure/`） | `Repositories.SqlServer.g.cs` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http` と対応する固定 infra の `Runtime.{...}.g.cs` |
| サーバー（`Server/`） | `RemoteServer.g.cs`・`Runtime.AspNetCore.g.cs`（ASP.NET Core の `FrameworkReference` を要するため、通常のクラスライブラリには置けません） |
| 出力ディレクトリ直下 | API リファレンス（`*.g.md`）。どの csproj にも属さないためです。`--api-docs-subdir` で `docs` などのサブフォルダへ移せます（層とは独立） |

各層のフォルダは `--domain-layer-dir` / `--presentation-layer-dir` / `--infrastructure-layer-dir` / `--server-layer-dir`（設定キー `DomainLayerDirectory`・`PresentationLayerDirectory`・`InfrastructureLayerDirectory`・`ServerLayerDirectory`）で上書きできます。
値は出力ディレクトリからの相対パスで、複数階層（`MyApp.Domain/Generated`）も指定できます。
そのため、出力ディレクトリをソリューションのソースフォルダへ向ければ、各プロジェクトの中へ直接生成できます。
絶対パス・ドライブ指定・`.` と `..`・空の区間・ファイル名に使えない文字・区間の先頭の空白・区間の末尾の `.` と空白・`~`・予約されたデバイス名（`CON` など）・255 文字を超える区間は生成時エラーとして拒否され（エラーに当たった規則が出ます）、空の値は既定フォルダ名へフォールバックします。

**名前空間の既定は層フォルダに追従し**、フォルダと名前空間が揃います。
各層の名前空間ルートはフォルダパスの区切りを `.` に変換したもので（フォルダ `MyApp.Domain/Generated` ならルートは `MyApp.Domain.Generated`）、「プロジェクトフォルダ名＝RootNamespace」という csproj の慣行と一致します。
各種別はそのルートの下へ `{ルート}.{接尾辞}` でぶら下がります。

| 層（フォルダ `MyApp.Domain` 等） | 名前空間 |
|---|---|
| ドメイン | `MyApp.Domain.Entities` / `.ValueObjects` / `.Repositories`（契約） / `.Runtime` |
| プレゼンテーション | `MyApp.Presentation.EditModels` / `.Mappers` |
| インフラストラクチャ | `MyApp.Infrastructure.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http`。各系統の固定 infra ファイル（`Runtime.SqlServer.g.cs` 等）と per-entity ファイル（`Repositories.SqlServer.g.cs` 等）は、同一の名前空間を共有します |
| サーバー | `MyApp.Server.RemoteServer` / `.AspNetCore` |

明示の名前空間オプション（`EntityNamespace`・`RepositoryNamespace` 等）は、導出より優先されます。
名前空間として成立しないフォルダ名（ハイフン等）は生成時エラーになります（その層の名前空間をすべて明示指定している場合を除きます）。
通常の分割出力では、方言実装は別プロジェクトに置いても契約名前空間の下（`{契約}.SqlServer`）にぶら下がり、ドメインの名前空間になります。
層別出力ではインフラ層ルートの下になります。
層別出力では既定の名前空間に `RootNamespace` が入りません（層フォルダが代わりを務めます）。

層別出力について、押さえておくべき点です。

- **変わるのは名前空間・ファイル配置・固定ランタイムの可視性だけです。**
  `namespace` 宣言と `using` 行を除けば、スキーマ依存の生成コードは通常の分割出力と一致し、API リファレンス（`.g.md`）には実際の（導出後の）名前空間が載ります。
  固定ランタイム（`Runtime*.g.cs`）は public で出力されます。
  各層は別アセンブリであり、同じ理由で同じ型を public として配布している NuGet パッケージと同一の規則です。
  そのため生成プロジェクトは素のプロジェクト参照だけでビルドでき、`InternalsVisibleTo` の手書きは不要です。
- リポジトリ契約は DDD のポートとしてドメイン層に置かれます。
  プレゼンテーションプロジェクト（EditModel の DB 照合は `I{Entity}Repository` 経由）はドメインプロジェクトへの参照だけで成立し、インフラストラクチャは「ドメインの契約を実装する側」になります。
  プロジェクト参照は `プレゼンテーション → ドメイン ← インフラストラクチャ ← サーバー` です（サーバープロジェクトは DI 組み立てのため、インフラストラクチャも参照します）。
- インラインランタイム（`Runtime.g.cs`）はドメイン層に入ります。
  これはパッケージ参照モードと対称です。
  `--use-runtime-packages` ならドメインプロジェクトが代わりに `QuickER.Runtime` を参照し、いずれの場合も他の層にはドメイン参照経由で推移的に届きます。
- モードの切替（や層フォルダ名・サブフォルダ名の変更）をしても、以前の場所に書かれたファイルは削除されません。
  手動で削除してください。

各層のプロジェクト参照の向きは次のとおりです。

```mermaid
flowchart LR
  pres["プレゼンテーション（EditModel・Mapper）"] --> dom["ドメイン（エンティティ・値オブジェクト・リポジトリ契約・インラインランタイム）"]
  infra["インフラストラクチャ（リポジトリ実装と固定 infra）"] --> dom
  srv["サーバー（RemoteServer.g.cs・Runtime.AspNetCore.g.cs）"] --> infra
  srv --> dom
```

## 生成コードのサブフォルダ（--code-subdir）

`--code-subdir`（設定キー `CodeSubdirectory`・既定は指定なし）は、生成コード（`.g.cs`）をもう 1 段下のサブフォルダへ出します。
層別出力では層フォルダの下、そうでなければ出力ディレクトリの下です。
全出力モード（非分割・分割・層別）で有効で、生成コードと手書きコードを同じプロジェクトの中で分けるために使います。

**名前空間には一切影響しません。**
層フォルダと違い、この値は名前空間の導出に入りません。
だから、手書きの partial クラスを「生成物と同じ名前空間・親フォルダ」に置けます。

```
MyApp.Domain/                        ← --domain-layer-dir
  Generated/                         ← --code-subdir
    Entities.g.cs                    namespace MyApp.Domain.Entities
    Repositories.g.cs                namespace MyApp.Domain.Repositories
  OrderEntity.Rules.cs               namespace MyApp.Domain.Entities（手書きの partial）
  Services/                          ← 手書き
MyApp.Infrastructure/
  Generated/
    Repositories.SqlServer.g.cs      namespace MyApp.Infrastructure.SqlServer
    Runtime.SqlServer.g.cs
EcOrder.g.md                         ← サブフォルダに追随しない（下記）
```

SDK 形式のプロジェクトは `**/*.cs` を暗黙に取り込むため、サブフォルダを掘っても csproj に手を入れる必要はありません。
フォルダ単位で「まとめて消して再生成する」「アナライザの対象から外す」といった扱いができるようになります。

値は複数階層（`Generated/QuickER`）も指定できます。
層フォルダと同じ形（絶対パス・ドライブ指定・`.` と `..`・空の区間・ファイル名に使えない文字・区間の先頭の空白・区間の末尾の `.` と空白・`~`・予約されたデバイス名（`CON` など）・255 文字を超える区間）は生成時エラーですが、**名前空間に現れないため C# 識別子である必要はありません**（`generated-code` のような名前も使えます）。
API リファレンス（`.g.md`）はこのサブフォルダに追随しません。
ドキュメントの置き場を決めるのは `--api-docs-subdir` だけです。

GUI では生成ダイアログの「出力先」欄で、出力先パスのすぐ下に「サブフォルダ」として並びます（出力モード・層別出力のチェックとは独立に、常に指定できます）。

## API リファレンス（.g.md）

生成コードと同名ベースの API リファレンス Markdown を追加出力できます。
GUI の生成ダイアログの「API リファレンス (.g.md) を出力する」チェック、または CLI の `--generate-api-docs` フラグで有効化します（既定 OFF）。
DB アクセスの選択（なし / QuickER 版 Repository / EF Core 版 Repository）とは独立して、常に選択できます。

有効化すると、`.g.cs` と同じベース名の Markdown が出力されます。
英語版は `.g.md`、日本語版は `.ja.g.md` です（例: `EcOrder.g.cs` → `EcOrder.g.md` / `EcOrder.ja.g.md`）。
カテゴリ別分割モードでは、`Entities.g.cs` 等の固定名と同じ流儀の固定名 `ApiDocs.g.md` / `ApiDocs.ja.g.md` になります。
内容は次のとおりです。

- エンティティ一覧と、各エンティティのプロパティ表（DB 型トークン込み。`string(50)` / `decimal(10,2)` など）
- Repository 契約（`IRepository<TEntity, TKey>` と各エンティティのインターフェイス）。
  Repository 契約を生成する構成でのみ含まれます
- DI 登録・CRUD・クエリの使い方例。
  同じく Repository 契約を生成する構成でのみ含まれます（DB アクセス「なし」では、これらの節は省略されます）
- 生成ファイル構成表

出力する言語は GUI の「言語」（英語 / 日本語 / 両方）、または CLI の `--api-docs-lang` フラグで選びます（設定キー `ApiDocsLanguage`、値は `English` / `Japanese` / `Both`、既定 `English`、`--generate-api-docs` が前提）。

| `ApiDocsLanguage` | 出力されるファイル |
|---|---|
| `English` | `EcOrder.g.md` |
| `Japanese` | `EcOrder.ja.g.md` |
| `Both` | `EcOrder.g.md` と `EcOrder.ja.g.md` |

日本語版だけを出力するときもファイル名は `.ja.g.md` のままなので、言語を切り替えてもファイル名は変わりません。
英語版と日本語版は構成・内容が同じで、見出しと説明文だけが違います。
設定ファイルでは値を名前で書き、大文字小文字は区別しません（`"ApiDocsLanguage": "Japanese"`）。

Markdown は既定で出力ディレクトリ直下に出ます。
`--api-docs-subdir`（設定キー `ApiDocsSubdirectory`）で、出力ディレクトリからの相対パスのサブフォルダへ移せます（例: `docs`・複数階層可・絶対パスと `..` は拒否）。
全出力モードで有効で、層別出力ではドキュメントを層プロジェクトの外へ寄せる用途に使えます。

ファイル名は `--api-docs-file`（設定キー `ApiDocsFileName`）で変えられます（例: `--api-docs-file Api.md` → `Api.g.md`／日本語版は `Api.ja.g.md`）。
拡張子は `.g.md` へ正規化されるため、`Api` / `Api.md` / `Api.g.md` のどれを渡しても結果は同じです（生成物の上書きは `.g.md` / `.g.cs` だけに限っているため、拡張子は指定に委ねません）。
指定は出力モードに依らず優先され、未指定なら導出名（非分割は出力ファイル名のベース名、分割は `ApiDocs.g.md`）になります。
指定できるのはファイル名だけで、パス区切りを含む指定は生成時エラーです（置き場を決めるのは `--api-docs-subdir` の役割です）。
GUI では「出力先サブフォルダ」の下の「出力ファイル名」欄で指定し、空欄のときは実際に使われる名前がグレーで表示されます（出力ファイル名・出力モード・言語の変更に追従します）。

`.g.md` / `.ja.g.md` は自動生成ファイルです。
再生成で上書きされるため、直接編集しないでください。

## 生成ファイルのヘッダー

生成される `.g.cs` ファイルはどれも次の 3 行で始まります。

```csharp
// <auto-generated />
// Generated by QuickER 0.2.0
// Content hash: sha256:3f7a…
```

1 行目はコンパイラ・アナライザー・整形ツール（CSharpier など）にこのファイルを対象外とするよう伝えます。
2 行目はファイルを生成した QuickER の版です（API リファレンスにも同じ行を HTML コメントとして載せます）。
3 行目は生成後に手で編集されたかを QuickER が判定するための内容ハッシュです。

### 編集されたファイルの上へ再生成するとき

QuickER は書き込む前に置き換え対象の `.g.cs` をすべて照合します。
手で編集されたファイルが 1 つでもあれば、判断を仰ぐまで何も書きません。

| 入口 | 編集されたファイルがあるとき | 上書きするには |
|---|---|---|
| GUI | 編集されたファイルの一覧つきで確認する。キャンセルなら何も書かない | OK を選ぶ |
| CLI（`generate` / `scaffold`） | 一覧を標準エラーへ出し、何も書かずに終了コード `2` で終わる | `--force` を付ける |
| MCP（`generate_csharp`） | 失敗として一覧を返す | `force: true` を渡す |

変更を残したい場合は、`.g.cs` 自体ではなく別のファイルに書いてください（生成されたクラスと対になる `partial` クラス）。

### 何を編集とみなすか

ハッシュは本文から次の 3 つを除いて計算します。

1. 版の行とハッシュの行
2. 空白・改行コード・BOM
3. `}` / `)` / `]` の直前のカンマ

そのため、整形（CSharpier、IDE の「ドキュメントのフォーマット」、git の改行コード変換）や QuickER の版上げは編集とみなしません。
裏返しに、空白だけを変える編集（文字列リテラル内の空白を含む）も検出しません。

ハッシュの行がないファイルは照合せずに上書きします（以前の QuickER で生成したもの、ヘッダーを消したもの）。
API リファレンス（`.g.md`）も照合しません。
ハッシュは誰でも計算し直せるので、うっかりした編集を見つけるためのものであり、改ざんの防止にはなりません。

## 既存コードベースとの共存

稼働中のシステムには手書きやスキャフォールドで作ったエンティティ・データアクセス資産がすでにあるはずです。
DB 取込で図を手に入れたあと、それらと生成コードをどう付き合わせるかには段階があり、**どの段階で止めても成立します**。

- **生成を使わない共存**：図をレビュー・定義書出力・差分同期のためだけに使い、コードには一切触れない使い方です。
  既存のデータ層はそのまま残ります。
  スキーマの単一情報源としての価値（再エクスポートで定義書を図へ追従させられること・DB との差分検出）は、この段階だけでも得られます
- **基本生成だけの共存**：DB アクセス「なし」で Entity / EditModel / Mapper だけを生成し、画面まわりに使う段階です。
  データアクセスは既存資産のままで、生成コードは読み書きに関与しません
- **新規機能からの段階導入**：新しく作る機能だけ QuickER 版 Repository（または EF Core 版 Repository）を使い、既存コードは触るときに移行する段階です。
  生成コードは同じスキーマへの素の ADO / EF Core アクセスなので、既存のデータ層と同じデータベースを共有できます（両者にまたがるトランザクション境界と接続管理の設計は、利用側の責任です）。
  既存システムが EF Core code-first の場合も、既存 DbContext と同居できます。
  生成される `QuickErDbContext` は既存スキーマへの接続専用（マイグレーション非関与）だからです（1 つの DB に複数コンテキストを持つ、一般的なパターンです）

共存時の実務的な注意は 2 点です。

- **名前空間で分離する**：`RootNamespace`（と必要なら出力先プロジェクト）を既存コードと分けておけば、同名クラスがあっても共存できます（両方を使う箇所では、名前空間修飾か using エイリアスで区別します）
- **既存資産を図へ起こす入口は DB 取込**：GUI の「コード取込」（C# リバース）が対象にするのは、QuickER が `IncludeDataAnnotations` ON で生成した `.g.cs` のみで、手書き POCO は対象外です。
  既存資産の構造はコードではなく稼働 DB から取り込んでください（[データベース連携](database.ja.md)を参照）

## ライセンス注記

コード生成エンジン（`QuickER.CodeGen.CSharp` / `CodeGen.UI` / `Cli`）には、[PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) と追加許諾が適用されます。
この追加許諾により、**現行リリースは商用利用を含め全員無料**です。
提供方針（将来の有償化の可能性を含む）は、[ライセンスガイド](../LICENSING.ja.md)を参照してください。

**生成されたコードとランタイムパッケージ（MIT）は、あなたの成果物側です。**
[LICENSE-NC.md](../LICENSE-NC.md) は生成物の利用・改変・配布・販売について、目的を問わず恒久的で取消不能な許諾を全員に与えており、クレジット表記も不要です。
