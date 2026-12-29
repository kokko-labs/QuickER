# QuickER.Document

保存単位 `DiagramDocument`（schema＝意味 ＋ layout＝視覚の 1 ファイル）と、図ファイルの読み書き（`JsonStorageService`）。

## 図ファイル形式の前方互換

`DiagramDocument.Version` は、図のスキーマの名前を持つ図だけ 2、ほかは 1 で書く（「書く版の決め方」）。`ExtensionData` による未知プロパティの保持も入れない（最小案）。

- 帰結：古い QuickER（0.1.0）で開いて保存すると、それ以降に足したフィールドは消える。System.Text.Json の既定で未知のプロパティは読み捨てるため。
- この帰結を「無害」に限定する規則：Version 1 のまま足すフィールドは、読み手が欠落・古い値を無害に扱える形に限る。無害でないフィールドを足すときは Version を上げる。
  上げれば 0.1.0 以降の読み手は `IsNewerFormat` で気付く。GUI は開く前に続行確認・上書き保存前にも確認、外部変更の自動再読込と MCP の変更系は拒否、CLI は警告。
- 「無害に扱える」の判定例：
  - `Entity.PrimaryKeyColumnIds` は欠落＝空リストで、読み手は列宣言順へフォールバックする。失われるのは順序の明示だけで、主キーの膜は `Column.IsPrimaryKey` が運ぶので図は壊れない。ガード：`DocumentFormatTests`（行 `load-json-without-primary-key-column-ids-yields-empty-list`・`load-explicit-null-primary-key-column-ids-normalized`）。
  - `Column.IsComputed` は欠落＝false で、失われるのは「書き込みから外す」指定だけ（列そのものは `Column` が運ぶ）。生成コードがその列を書きに行き実 DB がエラーを返す従来の挙動へ戻るだけで、図は壊れない（黙ったデータ喪失ではなくエラーとして表に出る）。`bool` なので明示 null はリストと違い修復せず読込を拒否する。ガード：`DocumentFormatTests`（行 `load-json-without-is-computed-yields-false`・`tryload-explicit-null-is-computed-rejected-as-invalid-json`）。
  - `Column.IsIdentity` は欠落＝false で、失われるのは書き込み除外だけ（計算列と同じ判定）。
  - `QueryDefinition.Includes`（名前付きクエリの一緒に取るナビゲーション）は欠落＝空の一覧＝Include なしで、失われるのは「一緒に取る」指定だけ。クエリ・メソッドの署名と DB の内容は残り、再生成の差分（`.Include` が消える）で見える。Include を当てにした呼び出し側では親・子が空になるが、後方互換を考えない方針（2026-12-01）と、Version を上げると古い版の利用者に全部の図で警告が出る費用を比べて無害とみなした。ガード：`DocumentFormatTests`（行 `load-json-without-query-includes-yields-empty-list`）。
  - `Relationship.IsLogical`・`UniqueConstraint.IsLogical`（DB に作らない論理の制約）は欠落＝false＝本物の制約で、失われるのは「DB に作らない」指定だけ（関係・一意制約そのものは残る）。古い版で DDL を作ると制約が出て、同期では外部キー・一意制約の追加の項目として同期の画面に出る（実行の前に見え、黙って DB が変わらない）。DB の行が制約を満たさなければ DB が断る（計算列と同じく、黙ったデータ喪失でなくエラーとして表に出る）。`true` のときだけ書く（`[JsonIgnore(Condition = WhenWritingDefault)]`＝使っていない図のファイルは保存で変わらない）。`bool` なので明示 null は読込を拒否する。ガード：`DocumentFormatTests`（行 `roundtrip-logical-constraint-flags-preserved-and-false-omitted`・`load-json-without-is-logical-yields-false`・`tryload-explicit-null-is-logical-on-relationship-rejected-as-invalid-json`・`tryload-explicit-null-is-logical-on-unique-constraint-rejected-as-invalid-json`）。
  - `Relationship.ExcludeFromGraphSave`（グラフ保存の対象にしない印）は欠落＝false＝グラフ保存の対象で、失われるのは「グラフ保存・IncludeGraph・カスケード削除で辿らない」指定だけ（リレーションそのものは残る）。古い版で生成し直すと、生成コードがそのナビゲーションをグラフ保存で辿るように戻り、再生成の差分で見える。`true` のときだけ書き、`bool` なので明示 null は読込を拒否する（論理の印と同じ）。ガード：`DocumentFormatTests`（行 `roundtrip-graph-save-exclusion-flag-preserved-and-false-omitted`・`load-json-without-exclude-from-graph-save-yields-false`・`load-json-with-exclude-from-graph-save-true-yields-true`・`tryload-explicit-null-exclude-from-graph-save-rejected-as-invalid-json`）。
  - `Entity.ExcludeFromSync`（同期の対象にしない印）は欠落＝false＝同期の対象で、失われるのは「同期しない」指定だけ（テーブルそのものは残る）。古い版で生成し直すと、そのテーブルが同期の対象へ戻り、再生成の差分（同期の記述子が増える）と生成時の Info で見える。`true` のときだけ書き、`bool` なので明示 null は読込を拒否する（グラフ保存の対象にしない印と同じ）。ガード：`DocumentFormatTests`（行 `roundtrip-sync-exclusion-flag-preserved-and-false-omitted`・`load-json-without-exclude-from-sync-yields-false`・`load-json-with-exclude-from-sync-true-yields-true`・`tryload-explicit-null-exclude-from-sync-rejected-as-invalid-json`）。
  - `QueryParameter.OmitWhen`（名前付きクエリのパラメータの、値が無いときに条件の項を外す印）は欠落＝`Never`＝項を外さないで、失われるのは「外す」指定だけ（クエリ・パラメータ・条件は残る）。古い版で生成すると、そのパラメータは NULL を受けない型に戻り、null を渡していた呼び出し側はコンパイルエラーになる（黙って違う行を返すのでなく、ビルドで見える）。`Never` でないときだけ名前で書く（`[JsonIgnore(Condition = WhenWritingDefault)]`）。知らない名前は列挙の値の読込検査（「図ファイルの読込検査」）が断る。ガード：`DocumentFormatTests`（行 `roundtrip-query-parameter-omission-preserved-and-never-omitted`・`load-json-without-omit-when-yields-never`・`tryload-unknown-omit-when-name-rejected-as-invalid-json`）。
  - `DiagramDocument.DatabaseObjects`（データベースにだけある物の一覧）は欠落＝null＝DB から読んでいないで、失われるのはプロパティパネルの表示だけ（DDL・差分・生成は読まない）。DB を取り込み直せば戻る。読み書きの決まりは「データベースにだけある物の一覧」。ガード：`DocumentFormatTests`（行 `load-json-without-database-objects-yields-null`）。
- 0.1.0 以降に v1 のまま足した公開プロパティは上の 10 個。`Entity.UniqueConstraints`・`Relationship.ColumnPairs` は 0.1.0 以前（`git diff v0.1.0..HEAD -- src/QuickER.Model src/QuickER.Document` で確認済み）。
- 規則そのものは設計判断で機械検査できないため、ガードはない。

### 書く版の決め方

- 書く版は `DiagramDocument.WithWrittenVersion` だけが決め、直列化の 1 か所（`JsonStorageService` の共有ヘルパ）だけが呼ぶ。上書き保存・新規の保存・文字列化のどの入口でも同じ版になる。
  - 図のスキーマの名前（`ErDiagram.TableSchema`）に値があれば 2、無ければ 1。
  - 読んだ文書の版が `CurrentVersion` より新しければ、番号を下げない（知らない中身を持つ印を消さない）。
  - 元の文書は変えずに写しへ入れる（保存しただけで、開いている文書の版が変わらない）。
- 理由：この名前は「読み手が欠落を無害に扱える形」に当たらない。知らない版は値を黙って捨てて `dbo`・`public` の表を変えるので、2 で書いて気付かせる。値の無い図まで 2 にすると、古い版の利用者の全部の図で確認が出る。
- 読める最新の版は `CurrentVersion`（2）。無害でないフィールドを次に足すときは 3 にし、書く版の条件をここへ足す。
- ガード：`DocumentFormatTests`（行 `saveatomic-written-version-*`・`savenew-written-version-with-table-schema`・`versionprobe-table-schema-version-is-not-newer`・`versionprobe-future-number-is-newer`・`load-table-schema-*`）。mutation 実証済み。

## 図ファイルの読込検査

Id 重複・必須の値の欠落・図に無い表や列を指す参照の検査の置き場は `JsonStorageService.TryLoad` の 1 箇所で、拒否だけを行い修復しない。

- GUI（開く・再読込・起動時の作業状態復元）・MCP ツールホスト・CLI が共有する唯一の形式検証経路なので、呼び出し側へ散らさない。
  起動時の復元が検証の外にあると、重複 Id の `last_diagram.json` を復元した時に、DBMS 切替の未処理例外→緊急保存も同じ理由で失敗→`Environment.Exit(1)` という最悪経路へ入る。失敗時は従来の復元失敗と同じく空の図で起動する。
- 検査するのはエンティティ Id・同一エンティティ内の列 Id・エンティティをまたぐ列 Id・リレーション Id の 4 つ（`FindDuplicateId`）。4 つは別々の分岐で、報告する情報が違うので、片方を消してももう片方では代替できない。
- リレーションの Id も辞書のキーに使われる（`ConstraintNames.ResolveForeignKeyNamesById` の `ToDictionary`＝重複すると MCP・内蔵チャットのツールが例外、`CSharpGenerationModelBuilder` のナビゲーション名の辞書＝黙って上書き、`CSharpReverseParser` の関係のメタデータ）。一意制約・クエリの Id は参照も辞書化もされないので検査しない。
- Id を張り替える「修復」は実装しない。重複はアプリ側のどの経路でも作れず JSON の手編集でしか起こらないので、意味を推測するより名指しして断るほうが直せる。
- 拒否メッセージには必ずテーブル名（列なら列名も、リレーションなら制約名か親と子のテーブル名）と重複した Id を含める。英語固定（例外メッセージと同じ扱い）。見出しは表示側の resx：GUI は `Open_DuplicateId`・CLI は `Cli_SchemaDuplicateId`・MCP は英語リテラル。
- `TryLoad` の逆直列化とルートキーの評価は try の内側に置く。ルートのキー重複（`FindDuplicateRootProperty` が `JsonException` で断る）も型不一致の `JsonException` も、外へ漏れると呼び出し側は「読めなかった」以上を言えない。
- `Version < 1` は `NotDiagramDocument` として拒否する。黙って受理すると `Version` キーを持つだけの JSON が図として通る。
- 必須の値の欠落も同じ置き場で拒否する。欠落はキーが無いときと明示の `null`（Id は空の Guid）の 2 つ。テーブル名・列名・列の型・クエリ名・パラメータ名・射影フィールド名の 6 つの文字列と、表・列の Id は、既定値で埋めず `FindMissingRequiredValue` が場所を名指しして断る（`DocumentLoadError.MissingRequiredText`。名前は経緯で Text のまま）。
  - キーの欠落は、読込の設定の型情報の修飾子（`CreateWithRequiredValuesUnset`）が 5 つの型を「必須の値を空にしたインスタンス」から作ることで、明示の `null`・空の Guid と同じ値として検査へ届く。検査は 1 つの分岐で両方を見て、文言も区別しない（`missing or null`・`missing or empty`）。モデルの初期値（`NewTable`・`int`・新しい Guid など）は図の内容ではない（GUI・ツール・取込はどれも名前と型を明示で入れる）ので、キーの無い図に当てると壊れた図がそれらしい名前・型のまま開き、上書き保存で元の内容が戻らない。表・列の Id はレイアウト・リレーション・列ペア・一意制約・主キーの順序・クエリから引かれるので、新しい Guid で読むとそれらが黙って切れる。差し替えるのは作り方だけで、ほかの初期値と直列化の出力は変わらない。
  - Id 重複より先に検査する。名前が `null` のままでは重複の報告が場所を名指しできない（空の Id が 2 つあっても欠落として先に名指しする）。
  - 線引きは「推測で埋めると図の意味が変わるか」。説明・メモは空文字へ修復する（`Normalize`。対象 DBMS も従来どおり既定の方言へ修復する）。`Normalize` は必須の値と参照の Guid に触れない（触れると検査に届かない）。列の型を既定の `int` で埋めるのは名前を勝手に付け直すのと同じ性質の書き換えで、そのまま上書き保存すると手編集した JSON の元の内容が失われる。
  - リレーション・一意制約・クエリの Id のキーの欠落は新しい Guid で読む（図の中で誰も引かないので失うものが無い）。bool・列挙のキーの欠落は従来どおり既定値で吸収する（行 `load-omitted-keys-fall-back-to-defaults`）。
  - 欠落が起きるのは JSON の手編集だけ。0.1.0 以降の版はこれらのキーを必ず書く（初期値が非 null・Id は値型で、`WhenWritingNull` で消えるのはメモリ上が `null` のときだけ。`Guid.NewGuid` は空の Guid を作らない）。モデル側は非 NULL 許容宣言、`GetString()!` の呼び出しは全て `ValueKind == JsonValueKind.String` で守られ、他の経路は NRT ＋ `TreatWarningsAsErrors` がビルドで止める。要素そのものが `null`（`"Columns": [null]`）のときは従来どおり `Compact` が黙って捨てる。
  - 検査しない `Load`（テストのフィクスチャの読み戻し用・src から呼ばない）は、欠落も明示の `null` も空のまま返し、図に無い表・列を指す参照もそのまま返す（同じ設定で読む）。
  - 表示側は Id 重複と同じ 3 経路（GUI＝`Open_MissingRequiredText`・CLI＝`CliApp.LoadSchemaDiagram` の 1 箇所の `Cli_SchemaMissingRequiredText`〔どちらも resx のキー〕・MCP は英語リテラル）。
- 図に無い表・列を指す参照も同じ置き場で拒否する（`FindBrokenReference`・`DocumentLoadError.BrokenReference`）。対象はリレーションの両端（`SourceEntityId`・`TargetEntityId`）・列ペアの列（親の列は親の表、子の列は子の表の列でなければならない＝別の表の列も断る）・一意制約の構成列の 3 つ。参照の Guid のキーが無いときは空の Guid（初期化子が無い）で、図に無い Id と同じに扱い、文言だけ「missing」と言い分ける。
  - 普通の操作ではこれらの参照は切れない（表の削除は接するリレーションを、列の削除はその列を使う列ペアを全部空にし、その列を含む一意制約を消す。GUI・MCP・内蔵チャットとも v0.1.0 から。MCP の `set_unique_constraint`・内蔵チャットのツールは列名を表の列へ引き当ててから書き、C# リバース・DBML・Excel 定義書の取込は自分が作った列の Id を使い、列を引けないと制約を捨てるか取込ごと断る）。そのまま開くと GUI がリレーション（`MainViewModel.ReplaceDiagram`）と列ペア（`RelationshipViewModel` の整合処理）を黙って読み飛ばし、上書き保存で消える。一意制約は保持されるが、DDL・生成が警告なしでその制約を出さない。
  - Id の重複より後に検査する（表・列を Id で一意に引ける前提で参照を解く）。
  - 拒否メッセージは英語固定で、参照の持ち主（制約名か図の中の番号・列ペアの番号・一意制約の名前か番号と表の名前）と指していた Id を含める。見出しは GUI＝`Open_BrokenReference`・CLI＝`Cli_SchemaBrokenReference`・MCP は英語リテラル。
  - **断らない参照**（見ないことが仕様）：主キーの順序 `PrimaryKeyColumnIds` の解けない Id（列の削除・主キーの切り替えが掃除しない設計で、普通に保存した図に残る。読み手が無視する）。クエリの `EntityId`（表の削除がクエリを消すのは 2026-10-03 からで、v0.2.0 までの版で保存した図に残りうる）。クエリの列参照（パラメータ・並び順・射影。列の削除がクエリを掃除しないので普通の操作で切れる）。クエリの Include のリレーション（`QueryInclude.RelationshipId`。リレーションの削除がクエリを掃除しないので普通の操作で切れ、マージ取込で同じリレーションと組めなかったときも切れる）。この 3 つは見えて直せる（定義ダイアログが OK を止め、生成が警告してそのクエリを飛ばし、MCP の `list_queries` が孤児として出して `remove_query` で消せる）。レイアウトの、表を指さないキー（図の意味を持たず、GUI の保存で消えるだけ）。断ると、どれも普通に保存した図・公開版の図を開けなくする。
- 列挙の値は宣言された名前だけで読む（`JsonStorageService.Options` の変換器 `DeclaredEnumNameConverterFactory`）。整数・数字の文字列・知らない名前・カンマ区切り・前後に空白のある名前・空文字列・真偽値・null・オブジェクト・配列は、逆直列化の `JsonException`（`InvalidJson`）としてパスと値と書ける名前を名指しして断る。書き出しは宣言された名前だけで、定義に無い値は直列化で断る（書き込みより前なので、前のファイルは変わらない）。
  - 標準の `JsonStringEnumConverter` を使わない：整数を受けて定義に無い値まで図に入れ、`allowIntegerValues: false` でもカンマ区切りを `[Flags]` でない列挙へ OR で読み、定義に無い値か別の値（`"Cascade, SetNull"` が `SetDefault`）を黙って作る。
  - 大文字小文字の違いだけは受ける（`OrdinalIgnoreCase`）。名前が 1 つに決まって意味が変わらないので、手編集の綴りの揺れを断る費用のほうが大きい。前後の空白は断る（切り詰めると手編集の誤りを黙って直す）。
  - 変換器は `RemoteJson` の `DeclaredNameEnumConverterFactory`（`_06_RemoteSaveInfraAndDI.scriban`）の写しで、違いは大文字小文字を無視することと文言にパスを入れることの 2 つだけ。どちらかを変えるときはもう片方も見て、違いをこの 2 つに保つ。
  - 図に列挙のプロパティを足すとき、`[Flags]` の列挙・大文字小文字だけ違う名前の組・型紙の無い持ち主の型は、受け入れの表の生成が名指しで止める（変換器は前の 2 つを扱わない。持ち主の型紙は表の `EnumOwners` に足す）。
- ガード：`DocumentFormatTests`（行 `tryload-duplicate-*`＝拒否 4 種＋文言にテーブル名と Id＋非対象 Id の受理、TryLoad の分類の行 `tryload-*-invalid-json` / `tryload-*-not-diagram-document`、必須の値の行 `tryload-null-*`・`tryload-missing-*`〔6 つの文字列ごとに明示の null とキーの欠落、表・列の Id ごとに空の Guid（行 `tryload-empty-*`）とキーの欠落を対にした行〕・`tryload-missing-required-text-reported-before-duplicate-id`、参照の行 `tryload-dangling-*`・`tryload-missing-relationship-*`・`tryload-missing-column-pair-*`・`tryload-column-pair-column-of-other-table-rejected`、断らない参照の行 `tryload-*-is-kept`・`tryload-missing-unreferenced-ids-get-new-ids`、列挙の値の行 `tryload-enum-*`〔図の列挙のプロパティごとに、断る 10 水準・宣言された名前ごとの読み書き・大文字小文字だけの違い〕・`saveatomic-enum-*`〔定義に無い値の保存が断られて前のファイルが変わらない〕）・`DocumentFileTests`（行 `doc-restore-duplicate-ids-empty`＝起動時の復元、行 `openfail-*`＝開くの文言〔切れた参照は決まった形の行 `openfail-broken-reference-dedicated-message`。乱数の手の列はこの中身の種類を作らないので、種の指紋と網羅の水準は変わらない〕。乱数の手の列は断った読込の後に図・パス・未保存・ディスクが変わらないことを毎手で表明する）・`DocumentFile/Format`。mutation 実証済み。

## データベースにだけある物の一覧

`DiagramDocument.DatabaseObjects`（エンティティ Id → 読み取った日時・DBMS・物の一覧）は、DB を読んだ時点の控えで、プロパティパネルのカードだけが読む。読み書きの決まりは `DatabaseObjectsJson` の 1 か所に置き、Model の型に JSON の属性を付けない。

- `Schema` の外に置く。中に置くと、`Schema` を読む DDL・差分・C# 生成・エクスポートへ、取り込んだかどうかで結果の変わる情報が入る。
- トリガーの本文・`CHECK` とインデックスの式・既定値の値は、`DatabaseObject` に置く場所を作らない。図のファイルは git などで共有するので、本文に書かれた秘密や業務の値が漏れる。式の列は `HasExpression` の印だけを持つ。
- 書くのは図に在るテーブルの、物のある一覧だけ（`WriteOnlyTablesInDiagram`）。絞り込みは直列化の設定の側に置き、GUI・MCP・新規の保存のどの入口でも、テーブルを消した経路に依らず残りが出ない。渡された文書は変えない。1 つも無ければキーを書かない（一覧の無い図のバイトが変わらない）。付いていない印と空の列もキーを書かない。
- 読込は、図の意味を変えない分だけを `Normalize` で落として図を開く。欠けたキー・`null` のテーブルと列・知らない種類の名前・列の無い既定値は、その物かそのテーブルの分を落とす。種類は後の版で増えるので、ほかの列挙と違って知らない名前を断らない。
  - 日時の欠けた一覧はテーブルごと落とす（いつの内容か言えない一覧を、西暦 1 年と出さない）。
  - 型の合わない値（日時・種類の `null`、日時として読めない文字列、数の種類など）は、ほかのフィールドと同じく図全体を `InvalidJson` で断る。
- 図に無いテーブルの分は読込で断らない（レイアウトの余分なキーと同じ扱い。次の保存で落ちる）。
- ガード：`DocumentFormatTests`（行 `roundtrip-database-objects-every-kind-and-flag-restored`・`saveatomic-database-objects-written-form`・`roundtrip-database-objects-of-removed-table-not-written`・読む形と断る形の `DocumentFormatRows.DatabaseObjects.cs` の行）・`table:DatabaseObjectImport`（取り込んだ一覧を保存したファイルに、式と本文の目印が無い）。
