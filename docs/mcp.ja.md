# MCP サーバ（quicker mcp）

*[English](mcp.md) | 日本語*

`quicker mcp` は、stdio トランスポート（標準入出力・JSON-RPC）の [Model Context Protocol](https://modelcontextprotocol.io) サーバを起動します。
ER 図を編集し、コードを生成するツールを公開するため、外部の AI エージェント（Claude Code・Codex など）が自身のワークフローの一部として QuickER の図を構築・発展させられます。
エージェントは `quicker mcp` を子プロセスとして起動し、標準入出力で通信します。

このサーバは**ステートレス**です。
オプションを取らず、図をメモリに保持しません。
ほぼすべてのツールが対象の図ファイルを `file` 引数で受け取りますが、そのファイルをどう扱うかはツールの種類によります。

| 種類 | ツール | `file` 引数 | ファイルの扱い |
|---|---|---|---|
| 変更系 | 下の 3 種類以外のツール | 取る | 1 回の呼び出しで「読込 → 変更 → 保存」を完結させる（`create_diagram` だけは既存の図を読まずに新規ファイルを書き出す） |
| 読み取り系 | `get_diagram_summary` / `list_queries` | 取る | 読み込むだけで保存しない |
| 生成系 | `generate_csharp` / `generate_ddl` | 取る | 図を変更せず、別の出力先へ書き出す |
| 情報系 | `get_generation_config_schema` | 取らない | — |

複数のエージェント（あるいは複数の図を扱う 1 エージェント）は、それぞれ異なる `file` パスを渡すだけです。
同じファイルを 2 つのプロセスが書くと後勝ちになり、先の変更は報告なしに失われます（[同時編集](#同時編集)を参照）。

## セットアップ

### Claude Code

プロジェクトの `.mcp.json` にサーバを追加します。

```json
{
  "mcpServers": {
    "quicker": {
      "command": "quicker",
      "args": ["mcp"]
    }
  }
}
```

コマンドラインから登録することもできます。

```powershell
claude mcp add quicker -- quicker mcp
```

### その他の stdio クライアント

stdio トランスポートに対応した MCP クライアントであれば利用できます。
コマンド `quicker` を引数 `mcp` 1 つで起動するよう設定してください（例えば Codex も、独自の MCP サーバ設定で同じコマンド／引数の組を受け取ります）。
これには `quicker` コマンドが `PATH` に通っている必要があります（[CLI のインストール](cli.ja.md)を参照）。
ソースから動かす場合は、一度ビルドし（`dotnet build QuickER.slnx`）、ビルド済みアセンブリを指すよう設定してください（`command: "dotnet"`、`args: ["<リポジトリ>/src/QuickER.Cli/bin/Debug/net10.0/QuickER.Cli.dll", "mcp"]`）。
`dotnet run` は使わないでください（ビルド出力が stdout＝JSON-RPC プロトコルのチャネルへ混入します）。

## ツール

サーバは 20 個のツールを公開します（ER 図編集の 14 個・名前付きクエリの 3 個・コード生成の 3 個）。
**`file` 引数はすべてのツールに必要**です（図 JSON のパス。GUI の保存形式＝`DiagramDocument`）。
ただし唯一の情報系ツール `get_generation_config_schema` は例外で、引数を一切取りません。
下表にはそれ以外の引数を挙げます（必須の引数には ✅ を付けています）。

引数はツールを実行する前に各ツールのスキーマと照らし合わせます。
必須の引数の欠落・`null` と、JSON の種類の違う引数（文字列の位置の数、真偽値の位置の `"true"`、オブジェクトの配列の位置のオブジェクトでない要素など）は、何も変えずに断り、どの引数かを名指しします。
引数の全体が JSON のオブジェクトでない（配列・文字列・数・真偽値・`null`）呼び出しも同じく断り、`(arguments)` を名指しします。
省略できる引数の `null` は省略と同じに扱います。
`relationship_type` のような列挙の値はこの段階では見ません。各ツールが大文字小文字を区別せずに照合し、合わなければ受け付ける値を挙げて断ります。

### ER 図編集

| ツール | 引数 | 説明 |
|---|---|---|
| `create_diagram` | `target_dbms` ✅（`sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`） | 指定した対象 DBMS の新規の空図ファイルを作成する。ファイルが既に存在する場合は失敗する（このツールは新規作成専用）。親ディレクトリが存在しない場合も失敗する（ディレクトリは作成しない） |
| `get_diagram_summary` | — | 図のテーブル・カラム・一意制約・リレーションをテキストで一覧する。[詳細](#get_diagram_summary) |
| `add_entity` | `table_name` ✅, `description` | 新しいテーブルを追加する（カラムは作成しない）。使えない名前はエラー（[名前を付ける引数](#名前を付ける引数)を参照） |
| `remove_entity` | `table_name` ✅ | テーブルを、接続するリレーションとそのテーブルの名前付きクエリごと削除する。結果には削除したクエリの名前が出る。削除したクエリを戻すツールは無く、同じ名前のテーブルを足し直しても戻らない（GUI では元に戻す操作でテーブルとクエリが一緒に戻る）。削除したテーブルの列からパラメータの型を借りるほかのテーブルの名前付きクエリは書き換えず、応答が名指しする（`set_query` で直すか `remove_query` で消す） |
| `add_column` | `table_name` ✅, `column_name` ✅, `data_type` ✅, `is_primary_key`, `is_nullable`, `description` | テーブルへカラムを追加する。[詳細](#add_column) |
| `remove_column` | `table_name` ✅, `column_name` ✅ | テーブルからカラムを削除する。削除カラムを構成列に含む一意制約は制約ごと削除される（残りの列だけの制約へ黙って変質させない）。削除カラムを子・親のどちらかの端に含むリレーションは列ペアがすべて外れ、`set_relationship_property` で列ペアを付け直すまで外部キーを作らない（応答がそのリレーションを、付け直すときに `constraint_name` へ渡す名前で名指しする）。削除カラムを参照する名前付きクエリは書き換えず、応答がクエリごとに何がその列を参照しているかを名指しする。そのカラムからパラメータの型を借りるほかのテーブルのクエリも「テーブル.クエリ」で名指しする（`set_query` で直すか `remove_query` で消す） |
| `set_entity_property` | `table_name` ✅, `new_table_name`, `memo`, `description`, `exclude_from_sync` | テーブルの名前・メモ・説明・同期の対象にしない印を変更する（いずれか 1 つ以上を指定）。使えない `new_table_name` はエラー（[名前を付ける引数](#名前を付ける引数)を参照）。自分の名前の大文字小文字だけを変えるのはよい。失敗した呼び出しは、指定したどのプロパティも変えない |
| `set_column_property` | `table_name` ✅, `column_name` ✅, `description`, `data_type`, `is_nullable` | カラムの説明・データ型・NULL 許容を変更する（いずれか 1 つ以上を指定）。[詳細](#set_column_property) |
| `add_relationship` | `source_table` ✅, `target_table` ✅, `relationship_type` ✅（`OneToOne` / `OneToMany` / `ManyToMany`）, `source_columns`, `target_columns`, `constraint_name`, `is_logical`, `exclude_from_graph_save`, `on_delete`, `on_update` | 2 テーブル間に外部キーを追加する。[詳細](#add_relationship) |
| `remove_relationship` | `source_table` ✅, `target_table` ✅, `constraint_name` | 2 テーブル間のリレーションを削除する。[詳細](#remove_relationship) |
| `set_relationship_property` | `source_table` ✅, `target_table` ✅, `constraint_name`, `relationship_type`, `source_columns`, `target_columns`, `on_delete`, `on_update`, `is_logical`, `exclude_from_graph_save`, `new_constraint_name` | 既存のリレーションを変更する。[詳細](#set_relationship_property) |
| `set_primary_key` | `table_name` ✅, `columns` ✅（列名の配列・主キーの列順） | テーブルの主キーを設定する。[詳細](#set_primary_key) |
| `set_unique_constraint` | `table_name` ✅, `columns` ✅（列名の配列・宣言順）, `name`, `is_logical` | テーブルへ UNIQUE 制約を定義する（upsert）。[詳細](#set_unique_constraint) |
| `remove_unique_constraint` | `table_name` ✅, `columns` ✅ | UNIQUE 制約を削除する。対象は列集合で特定する（順序・大文字小文字は不問）。構成列が完全に一致する制約が無ければ失敗する |

#### 名前を付ける引数

名前を付ける引数は、プロパティパネルと同じ規則で検査します。
使えない名前なら、図を変えずに断って理由を返します（[図が受け付けない名前](er-editor.ja.md#図が受け付けない名前)を参照）。
対象は次の引数です。

- `add_entity` の `table_name` と、`set_entity_property` の `new_table_name`
- `add_column` の `column_name`
- `add_relationship` の `constraint_name` と、`set_relationship_property` の `new_constraint_name`
- `set_unique_constraint` の `name`

今の名前と同じ名前を渡した呼び出しは断らないので、使えない名前を取り込んだテーブルや制約も、ほかの項目を変えられます。
リレーションの追加・削除・変更と、外部キーのカラムの削除で、生成する C# の名前がぶつかったときは、断らずに `Note:` でぶつかった名前を知らせます。

#### `get_diagram_summary`

先頭行は対象 DBMS です（`Target DBMS: sqlserver`）。
リレーションの各行には列ペアと制約名が付く（`Customer → Order (OneToMany, FK: (CustomerId → CustomerId)) [FK_Order_Customer]`）ため、複合外部キーは構成ペアが宣言順にすべて並びます。
`NO ACTION` でない参照アクションは、列ペアの後ろに `, on delete …`・`, on update …` が付きます（`Customer → Order (OneToMany, FK: (CustomerId → CustomerId), on delete CASCADE) [FK_Order_Customer]`）。
論理のリレーションは括弧の中に `, logical` が、グラフ保存の対象にしないリレーションは `, no-graph-save` が付きます。
角括弧の中の名前は、そのまま `constraint_name` に渡してそのリレーションを選べます。
名前を保存していない外部キーは、生成する DDL が付ける名前に `(default name)` を添えて出ます。
名前を保存しておらず外部キーも作らないリレーション（論理・多対多・列ペアの無いもの）は、`(unnamed; select it with "unnamed-7ac1b8d7")` のように、選ぶための名前が出ます。
選ぶための名前は図の中のリレーションごとに決まっていて、ほかのリレーションを消しても変わらず、図にも DDL にも書かれません。
名前を保存していない一意制約も、合成する名前に `(default name)` を添えて出ます。
同期の対象にしないテーブルは、そのテーブルの見出しの行（`[テーブル名]`）の後ろに ` (no-sync)` が付きます。
複合主キー自身の列順序がテーブルの列順と食い違うときは、そのテーブルのブロックに `Primary key order: …` 行が付きます（一致していれば出ません）。

#### `add_column`

主キー列は各テーブルにちょうど 1 つにします。
ツールは 2 本目を拒否しませんが、コード生成器が複合主キーに対応していません。
`is_primary_key=true` で追加した列は常に NOT NULL になり、`is_nullable=true` を渡すと、無視したことが結果に出ます。
複合主キーの宣言や、既存テーブルの主キーの変更には `set_primary_key` を使います。
空の `data_type` と、同じテーブルの別の列と大文字小文字を区別せずに同じ列名はエラーです。

#### `set_column_property`

主キー列は `is_nullable` の指定に依らず NOT NULL のままになります（`add_column`・`set_primary_key` と同じ正規化。どうしても NULL 許容にしたいときは先に主キーから外します）。
こうして `is_nullable` = `true` を無視したときも呼び出しは成功し、結果にその旨が出ます。
空の `data_type` はエラーで、失敗した呼び出しは指定したどのプロパティも変えません。

#### `add_relationship`

`source_columns` と `target_columns` は列名の並行配列で、`source_columns` の *i* 番目（親の参照先列）を `target_columns` の *i* 番目（子の外部キー列）が参照します。
2 つは同じ長さで、並びがそのまま外部キーの列順になります。
各 1 要素なら通常の単一列外部キー、2 要素以上なら複合外部キーになります。
片方だけの指定・長さ不一致・存在しない列名・同じ列の重複はエラーです。

指定した親側の列が、親の主キー（全列・並びは問わない）とも一意制約のどれかの列とも一致しないときは、リレーションは追加したうえで結果に注意が付きます（生成した DDL を適用すると、多くの DB がその `FOREIGN KEY` を拒否します。MySQL は索引のある列なら受け付けます）。
親の論理の一意制約はここでは数えません（データベースに作られないため）。

**両方を省略した場合**は、親の主キー列すべてに対して列名から子列を推論してペア化します（GUI のリレーション作成フローと同じ既定解決。識別関係のように親の名前を持つ子の主キー列も対象）。
推論できなかった親列はペアに含まれないので、必要なら `set_relationship_property` で列ペアを渡します。
このときも呼び出しは成功し、結果には親の主キー列のうち何本をペアにできたか（または親に主キーが無いこと）の注意が付きます。
列ペアの無いリレーションの `FOREIGN KEY` は生成する DDL に出ず、主キー列の一部だけのペアなら不完全な `FOREIGN KEY` になるためです。

多対多は列ペアを持ちません（中間テーブルを介する設計を表すため）。
`ManyToMany` に `source_columns` か `target_columns` を渡すとエラーです。
同じ親と子の間に、同じ列ペア（並びは問わない）のリレーションをもう 1 本足すのはエラーです（同じ外部キーの重複になるため）。
`relationship_type` は大文字小文字を区別せずに照合し、ほかの値はエラーです。

リレーションには、図の中のほかの制約と重ならない制約名が付きます。
既定は `FK_{子}_{親}` で、その名前が使われていれば子の外部キー列の名前を足します（さらに使われていれば番号を足します）。
そのため、請求先と配送先のように同じ 2 テーブル間の 2 本目の外部キーも別の名前になります。
名前を自分で決めるときは `constraint_name` を渡します。
外部キー・主キー・一意制約のどれかが既に使っている名前（大文字小文字は区別しない）はエラーです。
結果には付いた名前が出るので、`remove_relationship` に渡せます。
要約が示す選ぶための名前（`unnamed-…`）を新しい制約名として渡すと、エラーです。

`is_logical` = `true` を渡すと論理のリレーションを追加します（図と生成する C# コードは外部キーとして扱い、生成する DDL とスキーマ同期はデータベースに作りません。[論理の制約](database.ja.md#論理の制約)を参照）。
`constraint_name` を渡さない論理のリレーションは名前を持たないままで（結果には選ぶための名前が出ます）、結果に親のキーについての注意も付きません。
論理の制約の名前も使用中に数えるので、ほかの制約は同じ名前を使えません。

`exclude_from_graph_save` = `true` を渡すと、子のテーブルをグラフ保存の対象から外します（生成する C# コードは子を `Include` で読めますが、グラフ保存・`IncludeGraph()`・カスケード削除は子を書き込みも削除もしません。[グラフ保存が辿らない子](code-generation-saving.ja.md#グラフ保存が辿らない子)を参照）。
`ManyToMany` のリレーションはナビゲーションを生成しないので、`exclude_from_graph_save` = `true` はエラーです。

`on_delete` と `on_update` は参照アクションです（`NO ACTION`・`CASCADE`・`SET NULL`・`SET DEFAULT`。大文字小文字・空白・`_`・`-` のゆれは区別しません）。
省いたほうは `NO ACTION` です。
`ManyToMany` のリレーションには参照アクションの掛かる外部キーが無いので、`NO ACTION` 以外はエラーです。
生成する DDL は、GUI で作ったリレーションと同じく、方言が対応する参照アクションだけを書きます（[参照アクション](database.ja.md#参照アクション)を参照）。

あとでリレーションを変えるときは、削除して追加し直さずに `set_relationship_property` を使います。
削除すると、そのリレーションを Include する名前付きクエリが使えなくなります。

#### `remove_relationship`

1 回の呼び出しで削除されるのは 1 件のみです。
同じ向きのテーブル対に複数のリレーションがある場合は `constraint_name` で対象を指定します。
無指定のときは先頭を黙って削除せず、候補の制約名を挙げてエラーになります（制約名は `get_diagram_summary` でも確認できます）。

名前を保存していないリレーション（取込・古いファイル・手編集で生じる）は、生成する DDL がその外部キーに付ける名前で選べます（`get_diagram_summary` と候補の一覧には、その名前に `(default name)` を添えて出ます）。
名前を保存しておらず外部キーも作らないリレーションは、同じ所に出る選ぶための名前（`unnamed-…`）で選びます。

結果は、削除したリレーションの名前と列ペアと、同じ向きに残るリレーションの今の名前を示します。
既定の名前は並び順で決まるので、1 本を削除すると、残ったリレーションがその名前を引き継ぐことがあります。
引き継いだときは、どのツールの結果にも、その名前がどのリレーションを選ぶようになったかの注意が付きます。
続けて削除するときは、前に読んだ名前でなく、結果に出た名前を使います。
同じ呼び出しをもう 1 度送ると、別のリレーションを削除することがあります。

どのリレーションにも属さなくなった子列は、GUI と同じく外部キー印が外れます。
`remove_entity` や `remove_column` でリレーションが外れたときも同じです。
どのリレーションにも属さない列の印（DB 取込で付いたものなど）は残ります。

#### `set_relationship_property`

渡したプロパティだけを変え、ほかは保ちます。
どれも渡さない呼び出しはエラーです。
リレーションの選び方は `remove_relationship` と同じです（`source_table` と `target_table` で選び、同じ向きに複数あれば `constraint_name`＝`get_diagram_summary` が示す名前で選ぶ）。
結果は、変えた後の名前と列ペアを示します。

- `relationship_type`：`ManyToMany` へ変えると、GUI と同じく列ペアを外し、参照アクションを両方 `NO ACTION` にします（外したものは結果に出ます）。
  列ペアの無いまま `OneToOne`・`OneToMany` にすると、外部キーが生成する DDL に出ないという注意が結果に付きます。
- `source_columns` と `target_columns`：新しい列ペアで、`add_relationship` と同じ形で渡します（2 つの配列の両方が要ります）。
  新しい子列には外部キーの印が付き、どのリレーションの子列でもなくなった列の印は外れます。
- `on_delete` と `on_update`：`add_relationship` と同じです。
- `is_logical` と `exclude_from_graph_save`：`add_relationship` と同じです。
- `new_constraint_name`：新しい名前です。
  空・空白だけの値は保存した名前を外し、生成する DDL が既定の名前を付けます。

検査は `add_relationship` と同じです。
`ManyToMany` のリレーションでの `exclude_from_graph_save` = `true`・`NO ACTION` 以外の参照アクション・列ペアの指定、同じテーブルのほかのリレーションと同じ外部キーになる変更、ほかの制約が使っている新しい名前はエラーです。
失敗した呼び出しは何も変えません。
GUI では 1 回の呼び出しが 1 つの操作で、1 回の元に戻すで全部が戻ります。

#### `set_primary_key`

照合キーは `table_name` だけです。
主キーはテーブルに高々 1 つのため、呼び出しは常に現在の主キーを置き換えます（挙げた列が指定順で主キーになり、それ以外の列は主キーから外れます）。
`set_unique_constraint` と違って列の順序に意味があり、生成される `PRIMARY KEY` 制約の列順そのものになります（テーブルの列順と食い違うときは `get_diagram_summary` が注記します）。
挙げた列は NOT NULL になります。
主キーから外れた列の NULL 許容は据え置かれます。
リレーションとの整合は検査しません。
そのため、リレーションが参照する列を主キーから外すと、その外部キーはどのキーにも一意制約にも覆われない列を参照する形になり、生成した DDL の適用時に失敗します（そうした列は主キーに残すか、`set_unique_constraint` で覆います）。
列は最低 1 つ必要なため、このツールでテーブルの主キーを無くすことはできません。

#### `set_unique_constraint`

`name` が図の外部キー・主キー・一意制約の名前と（大文字小文字を除いて）重複するとエラーです（再定義する制約は自分の名前を持ち続けられます）。
照合キーは (`table_name`, 列集合) で、同じ列集合の制約があれば再定義し（id は温存・名前と列順は今回の指定に従います）、無ければ追加します。
再定義で `name` を省くと保存した名前は外れ、結果が外れた名前を示します。
列の順序・大文字小文字は照合にも制約の意味にも影響しません。
`name` を省略すると DDL 生成時に `UQ_{テーブル}_{列…}` が合成されます（図のほかの制約がその名前を使っていれば、`_2` か次の空いた番号を足します）。
主キーは自身の列の一意性を既に保証するため、主キー列と同じ構成の制約は通常不要です。

`is_logical` = `true` を渡すと論理の一意制約になります（図と生成する C# コードは一意として扱い、生成する DDL とスキーマ同期はデータベースに作りません）。
新しい制約は、`is_logical` が `true` のときだけ論理になります。
再定義では、`is_logical` を省くと今の設定を保ち、今と同じ設定を渡しても何も変わりません。

### 名前付きクエリ

名前付きクエリは図に保存され、C# コード生成で Repository メソッドになります（[生成コードの使い方](code-generation.ja.md)を参照）。
エンティティ・列は名前で指定し、ツール実行時に解決します。

| ツール | 引数 | 説明 |
|---|---|---|
| `set_query` | `table_name` ✅, `query_name` ✅, `returns` ✅（`list` / `single` / `count` / `scalar` / `projection`）, `description`, `scalar_type`, `implementation`（`dsl` / `sql` / `manual`・新しいクエリの既定は `dsl`）, `condition`, `sql`, `parameters`, `order_by`, `paging`, `result_type_name`, `fields`, `includes`, `include_graph` | テーブルにクエリを定義／置換（upsert）する。(`table_name`, `query_name`) で照合し、既にクエリがあれば置換（Id は温存）、なければ追加する。置換で省いた項目は、`implementation` と `sql` だけが残り、ほかは消える（結果が、残した SQL と消えた項目を名指しする）。保存前に検証し、エラー時はファイルを変更しない |
| `list_queries` | `table_name`, `query_name` | 図のクエリをテーブル別に一覧する（戻り形・実装方式・条件・パラメータ・一緒に読むナビゲーションなど）。`table_name` を渡すとそのテーブルのクエリだけを、`query_name` も渡すとその 1 つを SQL の本文付きで返す。`query_name` だけを渡すと失敗する |
| `remove_query` | `table_name` ✅, `query_name` ✅ | クエリを 1 件削除する。不在の場合は失敗する。属していたテーブルが図に無いクエリ（`list_queries` では `(unknown table)` の下に出る）は、`table_name` がどのテーブルも指さないとき `query_name` で照合して削除する（その名前のものはすべて削除する） |

クエリの一部だけを変えるときは、`list_queries` で読んでから、変えない項目も一緒に `set_query` へ渡してください。
一覧の印と端は `set_query` の引数と同じ綴りなので、読んだとおりに書き戻せます。
生 SQL のクエリは、一覧では方言と文字数だけが出ます。
本文は、`table_name` と `query_name` を渡すと JSON の文字列で返ります（`sql sqlite: "SELECT ..."`）。
説明と条件も、改行を含むか `"` で始まるときは JSON の文字列で出ます。

`set_query` のネスト引数は次のとおりです。

- `scalar_type`：`returns` = `scalar` のとき必須。方言中立の型の名前（例: `decimal(12,2)`。[型の名前](code-generation-queries.ja.md#型の名前)）。
  文字列・バイナリの型は長さを書いてください（例: `string(50)`）。
  固定長（`fixedstring` / `ansifixedstring` / `fixedbinary`）で長さを省いた型は、SQL Server・MySQL・Oracle では使えません。
  可変長（`string` / `ansistring` / `binary`）の省略は、長さの制約が無いもの（無制限）として扱います。
- `condition`：簡易 DSL の検索条件（比較・`AND`/`OR`/`NOT`・括弧・`IS [NOT] NULL`・`[NOT] LIKE`・`[NOT] IN`・`CONTAINS`/`STARTSWITH`/`ENDSWITH`）。
  `implementation` = `dsl` のとき使用（省略は無条件）。
  列名はテーブルの列を、`@名前` は宣言済みパラメータを指す。
- `sql`：方言名（`sqlserver` / `postgresql` / `mysql` / `oracle` / `sqlite`）→ 生 SQL 文字列の辞書。
  `implementation` = `sql` のとき使用。
  既存のクエリでは、渡した方言だけが変わる。
  渡さない方言の SQL は残り、空文字列を渡した方言の SQL は消える。
  残した SQL も新しい定義で検証し、宣言していないパラメータを使っていれば保存を断る。
  コード生成が生 SQL の実装を作るのは `sqlserver` と `sqlite` だけです。`postgresql`・`mysql`・`oracle` の SQL は保存し、その方言ではメソッドが手で実装する契約として生成されることを警告します。
  `returns` = `single` では、生成するメソッドが SQL の返す行をすべて読んで先頭の 1 行を採るので、SQL の側で絞ってください（`TOP 1` / `LIMIT 1`）。
- `parameters`：`{ name` ✅ `, type, source_column, source_table, is_list, omit_when, allow_null }` の配列。
  `type`（`scalar_type` と同じ方言中立の型の名前）と `source_column`（その生成型を使う列）のどちらか一方を指定する。
  `source_column` はこのテーブルの列を指す。
  ほかのテーブルの列から型を借りるとき（このテーブルが参照するテーブルの主キーなど）は、`source_table` でそのテーブルを指定する。
  `source_table` は `source_column` と組で使い、`list_queries` はそのパラメータを `column Customer.Id` のように示す（[簡易 DSL と名前付きクエリの制約](code-generation-queries.ja.md#簡易-dsl-と名前付きクエリの制約)）。
  `omit_when` は、引数が `null`（`null`）か、`null` か空文字列（`null_or_empty`・リストでない文字列だけ）のとき、このパラメータを使う条件の項を外す（[省略できるパラメータ](code-generation-queries.ja.md#省略できるパラメータ)）。
  省くと常にパラメータを使う。
  `implementation` = `dsl` のときだけ使え、最も外側の `AND` の項と、その項になっている `OR` の群の選択肢でだけ使える。
  `list_queries` は、印のあるパラメータに `(omit_when: null)` のように同じ値を添える。
  `allow_null` は真偽値で、真のとき生成するメソッドの引数が `null` を受ける型になる（[null を受けるパラメータ（生 SQL・手動実装）](code-generation-queries.ja.md#null-を受けるパラメータ生-sql手動実装)）。
  `null` のときの扱いは生 SQL か手動実装が決める。
  `implementation` = `sql` か `manual` で、リストでないパラメータでだけ使える。
  `list_queries` は、印のあるパラメータに `(allow_null)` を添える。
- `order_by`：`{ column` ✅ `, descending }` の配列（`returns` が `list` / `single` / `projection` のときのみ有効。`single` では並び替えて先頭 1 件を取得する）。
  `implementation` = `dsl` のときだけ使える（GUI のクエリ定義ダイアログは、`sql` と `manual` では並び順の欄を表示しない）。
- `paging`：真偽値。真のとき `take` / `skip` 引数が追加される（`list` と `projection` に適用）。
- `result_type_name` / `fields`：`returns` = `projection` のとき必須。
  `returns` = `projection` のときだけ使え、`scalar_type` は `returns` = `scalar` のときだけ使える。
  `fields` は `{ name` ✅ `, type, source_column, is_nullable }` の配列（`type` / `source_column` はどちらか一方）。
  フィールドはこのテーブルの列を写すので、`source_table` を受け付けない。
- `includes`：結果の行と一緒に読むナビゲーションを指定する `{ table` ✅ `, constraint_name, end }` の配列。
  深さは 1（[名前付きクエリで一緒に読むナビゲーション](code-generation-queries.ja.md#名前付きクエリで一緒に読むナビゲーション)）。
  `returns` = `list` か `single` で、`implementation` = `dsl` のときだけ使える。
  `table` はこの表と直接つながる表を名指しし、親の表なら親参照を、子の表なら子の一覧（1 対 1 のリレーションなら 1 つの子）を読む。
  自己参照のリレーションはこの表自身を名指しする。`end` を省略すると子を読み、`end` = `parent` なら代わりに親参照を読む（両方を読むには 2 つ指定する）。
  `end` は名指しした表がいる側で、`parent` か `child`。ほかのリレーションでは省略できる。
  同じ 2 つの表を 2 本以上のリレーションがつなぐときは `constraint_name` を指定する。
  図を変えるツールの呼び出しで使えていた Include が使えなくなると（辿るリレーションやテーブルの削除・列ペアの列の削除・辿った先のテーブルの主キーを 1 列でなくす変更など）、Include は書き換えず、応答の最後にクエリ・Include・理由を名指しする（`set_query` で直す）。
- `include_graph`：真偽値。真のとき、生成するメソッドはグラフ保存が書く集約も孫まで読み、`includes` はそれに足される（[名前付きクエリで一緒に読むナビゲーション](code-generation-queries.ja.md#名前付きクエリで一緒に読むナビゲーション)）。
  `returns` = `list` か `single` で、`implementation` = `dsl` のときだけ使える。
  `list_queries` は、そのクエリに `include graph: yes` を出す。

検証は「実行時に必ず失敗するもの」には厳格・「衛生上の警告」には寛容です。

| 入力 | 結果 |
|---|---|
| 簡易 DSL の構文エラー・未知の列や未宣言の `@パラメータ`・生 SQL の未宣言パラメータ・構造の不整合（`scalar_type` / `fields` の欠落、パラメータの `type` / `source_column` の両方指定または両方欠落、`order_by` の誤用） | 保存を拒否する |
| `implementation` = `sql` か `manual` での `order_by`・`returns` が `scalar` でないときの `scalar_type`・`returns` が `projection` でないときの `fields` か `result_type_name` | 保存を拒否する |
| `null`・`null_or_empty` でない `omit_when`・`NOT` の下か、選択肢の規則に合わない `OR` の群で使った `omit_when` のパラメータ・`dsl` でないクエリの `omit_when`・リストのパラメータの `null_or_empty` | 保存を拒否する |
| `dsl` のクエリの `allow_null`・リストのパラメータの `allow_null` | 保存を拒否する |
| 表の無い `includes` の指定・存在しないかこの表とつながらない表の指定・`parent` と `child` 以外の `end` か、その表では選べない側の `end`・`constraint_name` なしで 2 本以上のリレーションに当たる指定・同じ指定の繰り返しと、ほかの `returns`・`implementation` での `includes`・`include_graph` | 保存を拒否する |
| `sql` そのものの不備（未知の方言、文字列でない値、大文字小文字だけ違うキーで同じ方言を 2 回指定） | `implementation` = `sql` では拒否する。ほかの実装方式では SQL を使わないので、警告にとどめる |
| 未使用パラメータ・複文の SQL | 警告として報告し、保存は続行する。`implementation` = `dsl` で `condition` が無いときは、宣言したパラメータをすべて未使用として報告する |
| パラメータ・射影フィールド・`scalar_type` の、図の対象 DBMS で使えない型 | 場所と理由と、分かるときは代わりに使う型を警告で知らせ、保存は続行する。型を直すまでコード生成はエラーで止まる |
| 文字列でない型のパラメータの `null_or_empty` | 名前と C# の型を警告で知らせ、保存は続行する。直すまで、コード生成はそのクエリだけを飛ばす |
| 選んだ `implementation` が使わない入力（`dsl` か `manual` で渡した `sql`、`sql` か `manual` で渡した `condition`） | 警告で知らせ、保存しない（`sql` は GUI のクエリ定義ダイアログと同じ） |
| `implementation` = `sql` でどの方言にも SQL が無い | 生成するメソッドが全方言で手動実装になる旨を警告する |
| 空または空白だけの `sql` の値 | その方言の SQL が無いものとして扱い、保存しない |

コード生成が必ず拒否する定義も、生成器と同じ検査で拒否し、生成器と同じ文言を返します。
対象は次のとおりです。

- メソッド名にならないクエリ名
- メソッド名（クエリ名をパスカルケースにして `Async` を付けたもの）が `GetByIdAsync` のような標準の Repository メンバーや同じテーブルの別のクエリと重なるクエリ名
- C# の識別子にならないパラメータ名・フィールド名・結果型名
- C# が型名として受け付けない結果型名（`closed`・`extension`・`file`・`record`・`required`・`scoped`）
- `await` という名前のパラメータ
- 先頭を大文字にするとリモートのリクエストの record が持てないメンバー名（`ToString`・`Equals`・`GetHashCode`・`GetType`・`MemberwiseClone`・`ReferenceEquals`・`EqualityContract`・`PrintMembers`・`Deconstruct`）になるパラメータ名（リモートサービスを生成しない構成でも）
- `dsl` の射影の選択式を置くフィールドと同じ名前のパラメータ（`_`＋小文字始まりのメソッド名＋`Selector`。例 `_findRowsAsyncSelector`）
- `cancellationToken`（ページングありなら `take`/`skip` も）と重なるパラメータ名
- 同じパラメータ名・フィールド名の重複
- 別のクエリが使っている結果型名
- 生成コードの名前空間に使う語と同じ結果型名（`EntityFrameworkCore`・`InMemory`・`Repositories`・`SqlServer`・`Sqlite`・`Sync`）
- 生成コードの型名（`OrderEntity` や `IOrderRepository` のような生成されるクラス・インターフェイス、ランタイムの型、`Task` のように生成コードが単純名で使うライブラリの型）と衝突する結果型名
- `dsl` での `scalar`
- `list` と `projection` 以外での `paging`
- `dsl` の射影で `source_column` を持たないフィールド

GUI のクエリ定義ダイアログも確定する前に同じ検査を行います。
ダイアログは使えない欄（`dsl` 以外の並び順、`list` と `projection` 以外のページングなど）を表示せず、保存もしないので、そうした組み合わせはダイアログでは起きません（[クエリ定義ダイアログに出る欄](code-generation-queries.ja.md#クエリ定義ダイアログに出る欄)）。

簡易 DSL の条件式と列の型整合（`name > 'M'` や数値列への `CONTAINS` など）は、ここでは検証しません。
列が値オブジェクトになるかなど生成の設定にも左右され、`set_query` には図しか見えないためです。
こうした条件はここでは保存され、生成時に検出されます（該当クエリはクエリ名を名指しした警告つきでスキップされ、他のクエリと生成全体には影響しません）。

### コード生成

| ツール | 引数 | 説明 |
|---|---|---|
| `generate_csharp` | `out_dir` ✅, `config`, `provider`, `force` | `quicker generate` と同一の経路で C# コード（Entity / EditModel / Mapper / Repository など）を出力先ディレクトリへ生成する。`config` は生成設定 JSON の中身ではなく、既存ファイルの**パス**（`quicker generate --config` と同じ意味。存在しないパスは失敗する。[CLI リファレンス](cli.ja.md#設定ファイルquickerjson)を参照）。`config` の全キーは `get_generation_config_schema` で取得できる。置き換え対象の `.g.cs` が生成後に手で編集されていると、何も書かずに編集されたファイルの一覧を返して失敗する。上書きするには `force: true` を渡す（[生成ファイルのヘッダー](code-generation.ja.md#生成ファイルのヘッダー)を参照） |
| `generate_ddl` | `out_file` ✅, `provider` | DDL（CREATE TABLE / 外部キー）の SQL スクリプトを生成し、`.sql` ファイルへ書き出す |
| `get_generation_config_schema` | *(なし)* | 設定 JSON（`quicker.json`。`generate_csharp` の `config` はこのファイルへのパスを渡す）で有効な全キーを機械可読 JSON で返す。各キーの名前・型・既定値・分類・取り得る値・説明に加え、キー間のルールと例を含む。docs を参照せずに config を書けるようにするためのツール。`file` 引数を取らない唯一のツール |

ファイルを対象にする 2 つの生成ツール（`generate_csharp` / `generate_ddl`）では `provider` は省略可能です。
省略時は図の対象 DBMS（図に無ければ `sqlserver`）を使用し、指定できる値は `create_diagram` の `target_dbms` と同じ 5 方言です。
`generate_ddl` は、図の対象 DBMS と違う `provider` を受けると、GUI の対象 DBMS の切替と同じく図の写しの列の型を変換し、写しの DDL を書きます。
図のファイルは変えません。
このときの結果の先頭の警告は、変換できなかった列・38 桁の decimal へ変換した列・NULL 許容のただの列として書いた行バージョンの列・採番の印を外した列・`serial` と書いた、自動採番が無くなる列を名指しします（[方言切替](database.ja.md#方言切替)）。
DDL は、GUI と CLI の `quicker ddl` がその方言で書くものと同じバイトです。
図の対象 DBMS が QuickER の対応しない値のときは、型を変換できないので断ります。
`generate_csharp` は、図の対象 DBMS と違う `provider` も受け付けますが、結果の先頭に警告が付きます。
列の型は変換されず、書かれたままその方言の規則で解釈されるためです（方言を変えるには、型を変換してくれる GUI の対象 DBMS の切替を使います）。
指定した方言が DB の採番する列を持てない（`mysql` / `sqlite`）ときは、同じ警告がその印の付いた列も名指しします（[DB が採番する列](code-generation-columns.ja.md#db-が採番する列)）。
2 つのツールの結果はこのサーバのほかのツールと同じく、OS の言語に依らず英語です。

出力先の扱いは 2 つのツールで意図的に違います。

| 項目 | `generate_ddl` | `generate_csharp` |
|---|---|---|
| 出力先 | `out_file`（拡張子 `.sql` が必須） | `out_dir` |
| ディレクトリが無いとき | 失敗する（ツールはディレクトリを作らない。`out_file` の親ディレクトリは実在している必要がある） | 作成する |
| 書き込み | 原子的 | 原子的ではない |

## 典型フロー

図はファイル単位の呼び出しを 1 つずつ重ねて構築します。
例えば SQLite 向けに顧客／注文スキーマを設計し、その DDL と C# コードを生成する場合は次のようになります。

1. `create_diagram`：`file` = `shop.json`、`target_dbms` = `sqlite`
2. `add_entity`：`table_name` = `Customer`。続いて `add_column` で `CustomerId`（`data_type` = `integer`、`is_primary_key` = true）と残りのカラムを追加
3. `add_entity`：`table_name` = `Order`。続いて `add_column` で `OrderId`（主キー）、`CustomerId` などを追加
4. `add_relationship`：`source_table` = `Customer`、`target_table` = `Order`、`relationship_type` = `OneToMany`、`source_columns` = `["CustomerId"]`、`target_columns` = `["CustomerId"]`
5. `generate_ddl`：`out_file` = `shop.sql`（あるいは `generate_csharp` で `out_dir` = `./Generated`）

途中で現在のテーブル・リレーションを読み返したいときは、`get_diagram_summary` を呼びます。
`generate_csharp` の `config` を書く前には、`get_generation_config_schema` を呼んで利用可能なキーと既定値を確認できます。

## 同時編集

各呼び出しはファイルを読み、指示された箇所を変更し、文書全体を書き戻します。

```mermaid
sequenceDiagram
    participant A as エージェント
    participant S as quicker mcp
    participant F as 図のファイル
    participant G as GUI
    A->>S: ツールの呼び出し（file）
    S->>F: 読込
    S->>S: 変更
    S->>F: 文書全体を書き戻す
    F-->>G: 変更を検知
    G->>F: 再読込（未保存の変更が無ければ確認なし）
```

1 つのサーバの中では、同時に届いた呼び出しを 1 本ずつ処理するので、エージェントが並列に送ったツール呼び出しが互いの変更を消すことはありません。
ステートレスであることの代償はプロセスの間に出ます＝**同じファイルを 2 つのプロセスが書くと後勝ちです。**
プロセスをまたぐロックも版チェックも無いため、別のプロセスの保存より前にファイルを読み込んだ呼び出しは、その保存を丸ごと上書きします（相手の変更は失われ、そのことは報告されません）。
上書きを拒むのは `create_diagram` だけで、それも「ファイルが存在してはいけない」という理由からです。既存のファイルを置き換えない書き方で作るので、別のプロセスが同じファイルを同時に作った場合も失敗します。
何も変えない変更系の呼び出し（図が既に持っている値の設定など）は、ファイルを書きません。
別のプロセスが同じファイルを保存している最中に読もうとしたときは、少し待って読み直してから失敗を返します。
同じファイルを扱う 2 つのサーバの間でも、サーバと GUI の間でも同じです。
GUI は下で変更されたファイルを再読込します（自分側に未保存の変更が無ければ無確認で）。
そのため、GUI で開いている図を同時に MCP から編集すると、先に保存した側の変更が失われ得ます。
1 つの図に対して書き込むプロセスは、常に 1 つにしてください。

## 注意

- **GUI は外部変更に追従します。**
  GUI で開いている図をサーバが書き換えると、GUI がそれを検知して追従します。
  GUI 側に未保存の変更がなく、書かれた内容が読み込めるものであれば、自動でファイルを再読込し（ズーム・スクロール位置は維持されます）、控えめなステータス通知を出します。
  取り込めない内容（不正な JSON・`DiagramDocument` でないもの・新しいフォーマット版）は読み込まず、現状を維持したうえで通知します。
  確認ダイアログが出るのは「GUI 側に未保存の変更がある状態で外部がファイルを書いた」場合のみで、そのときは再読込するか（未保存の変更は破棄されます）このまま編集を続けるかを選べます。
  確認ダイアログを開いている間にさらに書き込まれても確認は重ならず、閉じた後にファイルの現状と一度だけ照らし合わせます。
  図ファイルのあるフォルダに一時的に届かなくなったとき（ネットワーク共有・USB ドライブの切断など）は、間隔をあけて監視の張り直しを試み続け、届いたら止まっていた間の変更も拾います（止まったことと再開したことはステータスバーに一度ずつ出ます）。
  進行中のマウス操作（テーブルの移動・リサイズ・範囲選択）は、いずれの経路でも操作開始時点の状態へ戻して打ち切ります。
  ただし**すでに開いているダイアログ（DB 同期など）は閉じません**。
  それらは開いた時点の図を見ているため、再読込のあとに確定すると古い内容を前提とした操作になり得ます。
  対象 DBMS の切替と取込（ファイル・データベース・C# コード）の確認と、クエリ定義ダイアログは例外で、開いている間に図が変わっていれば、確定しても何もせずにその旨を知らせます（切替はステータスバー、ほかはダイアログ）。
  クエリ定義ダイアログは、どのクエリも変えずに確定すると、何もせず何も知らせません。
  もう一度実行してください。
  変更をレビュー可能に保つため、図ファイルは git で管理することを引き続き推奨します。
- **DiagramDocument の検証。**
  編集系ツールは、存在しないファイル・`DiagramDocument` でない JSON（`Version` と `Schema` を持つオブジェクトが期待される）・このツールが対応するより新しいフォーマット版で保存された文書を拒否します（未知のデータを失わないため）。
  新しい版を名乗り、この版では読めないデータ（新しい種類の値など）を含むファイルは、壊れた JSON ではなく新しい版の QuickER で保存されたものとして報告します。`Version` が 1 より小さいときは、その値を名指しします。
  あわせて、手で編集した図に限って起こり得る 2 つの壊れ方も拒否します。
  複数のテーブル・列・リレーションが同じ識別子（`Id`）を使っている場合と、テーブル名・列名・列の型・クエリ名のような必須の文字列が明示的に `null` の場合です。
  どちらも場所を名指しして断ります（推測で埋めると図の意味が変わるため、修復はしません）。
  説明・メモのような任意の文字列の `null` は空文字として読みます。
  `get_diagram_summary` は、新しいフォーマットの文書でも警告付きで読み込みます。
- **名前に改行・制御文字は使えません。**
  テーブル名・列名・一意制約名・リレーションの制約名・クエリ名・データ型が改行か制御文字（U+0000〜U+001F・U+007F・U+0085・U+2028・U+2029）を含むと、何も変えずに断り、エラーは引数と文字を名指しします。
  DDL・同期スクリプトの生成と C# のコード生成も同じ文字を断るので、ツールが受け付けた名前が生成で初めて断られることはありません。
  説明・メモ・クエリの条件・SQL は改行を含めます。
- **作業フォルダの設定は読みません。**
  `quicker mcp` は、起動したフォルダ（たいていはエージェントのプロジェクト）の `appsettings.json` を読まず、監視もしません。そこに壊れた設定ファイルや無関係な設定ファイルがあっても、サーバは起動します。
- **サーバ指針（instructions）による設計既定。**
  サーバは初期化時に、既定の設計指針を MCP の instructions として返します。
  ユーザーの指示がない限りテーブル名はパスカルケース単数形（既存の図があればその様式に合わせる）・主キー列は各テーブルにちょうど 1 つ（図と生成 DDL は複合主キーに対応しており、対応していないのは C# コード生成器だけ。ユーザーが複合主キーを求める場合は `set_primary_key` でその構成列と列順を宣言する）・外部キーの定義手順・一意制約は主キー以外の列（の組み合わせ）に対して定義するもの、の 4 点です。
  instructions 対応クライアント（Claude Code など）はこれを自動でエージェントへ提示します。
  あくまで誘導であり強制ではないため、別の規則に従う図もツール上はそのまま扱えます。
- **レイアウトはサーバが書きません。**
  新規作成したファイルはスキーマのみ（座標なし）で、GUI で開くと全テーブルが自動整列されます。
  既存ファイルへ追加したテーブルは、次に GUI で開いたときに空き領域へ配置されます。
  既存テーブルへ追加したカラムはそのテーブルのカード内に表示されるだけで、テーブル自体の位置は変わりません。

## 関連

- [CLI リファレンス（generate / scaffold / reverse・quicker.json）](cli.ja.md)：コード生成ツールが再利用する `quicker generate` の経路
- [AI チャットの設定](ai-chat.ja.md)：アプリ内蔵の AI チャット。現在開いている図を GUI 内で編集する（stdio でエージェントが駆動するこの外部 MCP サーバとは対照的）

## ライセンス注記

外部 MCP サーバは CLI（`QuickER.Cli`）の一部として提供され、ファイルベースのツール実行ホスト（`QuickER.Mcp.Tools`）にも同じく [PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) **＋追加許諾**が適用されます。
この追加許諾により、**現行リリースは商用利用を含め全員無料**です。
ツール定義カタログ・stdio ホスト基盤（`QuickER.Mcp`）は MIT です。
NC 対象は全 8 プロジェクトで、対応の全体と提供方針は[ライセンスガイド](../LICENSING.ja.md)を参照してください。

**これらのツールが生成したコードはあなたの成果物**であり、目的を問わず恒久的・取消不能に許諾され、クレジット表記も不要です。
