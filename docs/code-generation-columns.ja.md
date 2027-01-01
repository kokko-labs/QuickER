# DB が値を作る列とバイナリ列

*[English](code-generation-columns.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [DB が値を作る列の比較](#db-が値を作る列の比較)
- [rowversion 列と楽観排他](#rowversion-列と楽観排他)
- [計算列・生成列](#計算列生成列)
- [DB が採番する列](#db-が採番する列)
- [トリガーのある表](#トリガーのある表)
- [無制限バイナリ列の除外（`ExcludeUnboundedBinaryColumns`）](#無制限バイナリ列の除外excludeunboundedbinarycolumns)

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
  [マルチターゲット Repository](code-generation-backends.ja.md#マルチターゲット-repositorysqlserver--sqlite) を参照してください。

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
  After フックが保存した行の値を変えて、保存がその行をもう一度書いたときは、もう一度書いた後の版が入ります（[フックで行の値を変える](code-generation-saving.ja.md#フックで行の値を変える)を参照）。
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
  `sqlserver` を含むマルチターゲット生成では列そのものは他方言と共有されますが、版で守るのは SQL Server エンジンだけです（[マルチターゲット Repository](code-generation-backends.ja.md#マルチターゲット-repositorysqlserver--sqlite)）。
- `BulkInsertAsync` は `SqlBulkCopy` を使い、生成値を返せないためエンティティの版は元のままです。
  後続の更新で版が要る場合は、再取得してください。
- 既に消えている行の削除はバックエンド間で非対称です。
  QuickER 版 Repository は何も知らせずに許容し、EF Core のグラフ保存は `SaveConflictException` として報告します。
  同じ保存が同じキーの挿入を続ける削除も同じです：他者が先に行を消していると、QuickER 版 Repository とインメモリの Repository は新しい行を書き、EF Core は `NotFound` を報告します。
  `SaveOptions.RequireAllOperations` を有効にした保存は、どの実装先でも `Reason` が `NotFound` の `SaveConflictException` として報告します（[すべての操作を必須にする](code-generation-saving.ja.md#すべての操作を必須にするrequirealloperations)を参照）。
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
- **[除外した無制限バイナリ列](#無制限バイナリ列の除外excludeunboundedbinarycolumns)が計算列のときは、読む口だけを生成します。**
  `Read{列}Async` と `GET` のエンドポイントだけで、`Write{列}Async`・`PUT`・`DELETE` はありません。
  `WithUnboundedBinary()` で読んだ行は値を持ったまま更新でき、ほかの列だけが書かれます
- **EF Core モードでは Fluent 構成に `ValueGeneratedOnAddOrUpdate()` が付きます。**
  図は式を持たないため `HasComputedColumnSql` は出せません
- **インメモリ Repository は計算しません。**
  式が無いため、代入した値がそのまま残る普通の列です。
  除外した無制限バイナリ列でも同じで、値を持つ行を更新すると、その値が残ります
- **EditModel は入力必須にしません。**
  未入力の保存はエンティティの現在値を保ちます（その列はどのみち書き込みに含まれません）
- **主キーが計算列の図は生成時エラーです。**
  生成 INSERT がキー列を送れず、行の同一性が式の結果に乗ってしまうためです
- **C# リバースは `[ComputedColumn]` で往復します。**
  DBML / Mermaid / Excel はこの情報を運びません
- **マルチターゲットの SQLite ミラーへは値が運ばれません。**
  ミラー側の列は（QuickER の DDL が作る）普通の列ですが、書き込み除外はどの方言でも効くため、双方向同期のダウンロードでも値は写りません。
  `IncludeUnboundedBinary` を指定した同期も、[計算列の無制限バイナリは運びません](code-generation-sync.ja.md#無制限バイナリ列)。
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
PostgreSQL の `serial`・`bigserial`・`smallserial` と書いた列には、このコメントが付きません（綴りが採番の既定値を作るので、採番の指定を足すと PostgreSQL が断ります）。

`serial` と書いた列に印が無ければ、生成コードは普通の列と同じく値を書き込みます。
DB の採番は、値を渡さない INSERT でだけ働くので、生成コードで足す行の値はアプリが決めてください。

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
- QuickER 版 Repository のグラフ保存は、自分の文が動かしたトリガーが、まだ書いていない行の版を進めても競合とみなしません。
  EF Core 版 Repository は `SaveConflictException` で断り、何も書きません。
  どちらも、書き終えた行の版をトリガーが進めると手元の版が古くなるので、次の保存は競合になります。
  その行は、次の保存の前に読み直してください。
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
同期する SQLite の DB で、同期するテーブルに利用者がトリガーを張るときは、[ローカル編集の捕まえ方](code-generation-sync.ja.md#ローカル編集の捕まえ方)を読んでください。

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
  除外列に値を設定したまま `UpdateAsync` / `SaveAsync` を実行すると実行時例外になります（気づかないうちにデータを取りこぼさないためです）。
  ただし[計算列](#計算列生成列)は値を持っていても例外にならず、DB の値のまま残ります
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
  EF Core は保存で全列を書くので、EF Core の生 SQL のエンティティ取得は、除外した列を読まないままにせず、選ぶことを求めます（[EF Core モード](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)を参照）
- **リモートサービスは、サーバーのリポジトリが何を読むかに依らず、除外列を値として運びません。**
  サーバーは除外列を未取得にしたエンティティを返し、クライアントは更新でそのまま送ります。
  blob は[バイナリ転送エンドポイント](code-generation-remote.ja.md#バイナリ転送エンドポイント無制限バイナリ列の-stream-アクセサ)だけで運びます。
  サーバーのリポジトリが EF Core のとき、EF Core は更新で全列を書きますが、リモートの要求を処理する間は、`null` か空の除外列を保存済みのまま残します。
  除外列を送らない更新でも、保存済みの blob は消えません。
  除外列（計算列を除く）に値を載せた更新には [400](code-generation-remote.ja.md#エラーの分類) で答えます。
  値は、その列のバイナリ転送エンドポイントで書いてください。
  挿入は送られた値を書きます
- **サーバーの Save フックが、更新する行の除外列へ入れた値**は、サーバーのリポジトリが EF Core なら書かれます。
  QuickER 版は、直接の呼び出しと同じ `InvalidOperationException` で断り、サーバーは 500 で答えます（代わりに、After で `WriteBinaryColumnAsync` を使って書いてください）。
  `null` か空の配列を入れても、どちらのリポジトリでも保存済みの blob は消えません（送られなかった列と見分けられないためです）。
  フックから消すときは、After で行ってください。
  QuickER 版では `WriteBinaryColumnAsync` のストリームに `null` を渡し、`WriteBinaryColumnAsync` の使えない EF Core では、フックの文脈の `ExecuteSqlAsync` で UPDATE を流します
- **リモートサービスでの名前付きクエリの射影**は、除外列を参照すれば値を運びます（射影はエンティティではないためです）
- インメモリ Repository（`GenerateInMemoryRepositories`）は、実 DB とパリティです（同じ除外挙動）
- **双方向同期でも、行の転送からは外れます。**
  列単位でコピーさせる方法は同期支援の[無制限バイナリ列](code-generation-sync.ja.md#無制限バイナリ列)を参照してください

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
- **SQLite では、値の全体をメモリに載せる形があります。**
  SQLite の blob を少しずつ読み書きする口が使えない形で、結果は同じです。
  一意制約・索引・外部キーのある列では、書き込みが値の全体を載せます。
  生成列のあるテーブル、`WITHOUT ROWID` のテーブル、`rowid`・`oid`・`_rowid_` という名前の列を 3 つとも持つテーブルでは、読み取りも載せます。
  大きな blob は、こうした列やテーブルに置かず、別の表に置いてください。
- **SQLite の `CHECK` 制約とトリガーは、書き込む中身を見ません。**
  少しずつ書く形では、先に同じ長さの 0 を `UPDATE` で書き、その後で中身を写すためです。
  条件が blob の中身を読む部分索引も、写した後の値に合わせて更新されません。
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
  リモートサービス（`--generate-remote-services`）を有効にすると HTTP で転送できます（[リモート](code-generation-remote.ja.md#バイナリ転送エンドポイント無制限バイナリ列の-stream-アクセサ)の「バイナリ転送エンドポイント」）。

`WithUnboundedBinary()` との使い分けです。

| | `WithUnboundedBinary()` | Stream アクセサ |
|---|---|---|
| 単位 | エンティティ形（複数列・複数行・Include なし） | 列 1 本の読み書き |
| メモリ | 中規模（`byte[]` で一括） | **一定**（blob サイズに依らず O(チャンク)） |
| 用途 | 除外列込みのエンティティが一時的に欲しい | 巨大 blob を DB とファイル / ストリームで転送 |
| 書き込み | 不可（取得のみ・更新は生 SQL） | `Write{Column}Async` で列単位に書ける |
