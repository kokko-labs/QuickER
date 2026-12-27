# QuickER.Provider.Sqlite

このファイルの範囲は、SQLite 方言だけの規則（取込の PRAGMA の読み方・型の扱い・再構築の同期スクリプトと実行器・ファイルを開く接続）。
方言横断の規則は `src/QuickER.Provider/CLAUDE.md` を読む（再構築の合成の規則は同じファイルの「テーブル再構築の合成」）。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 取込・型の扱い・DB の定義の原文を流す所・ファイルを開く接続を直す：`src/QuickER.Provider.Sqlite/CLAUDE.import.md`
- 同期スクリプト・同期実行器・再構築・DDL の外部キーと表名・計画の段で外す判定（STRICT の表・DB の外の照合順序・検査できない親のキー）を直す：`src/QuickER.Provider.Sqlite/CLAUDE.sync.md` → 定義の原文を流す所と接続は `src/QuickER.Provider.Sqlite/CLAUDE.import.md`
- ビュー・トリガー・索引を壊す変更の判定を直す：`src/QuickER.Provider.Sqlite/CLAUDE.dependents.md` → `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`
- 取込・型表記・DDL の生成・差分・計画の、方言をまたぐ規則：`src/QuickER.Provider/CLAUDE.md` の「読む順」

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 取込

#### 表の判別と PRAGMA
- **SQLite の取込は、名前が `quicker_sync_` で始まる表（前置きの正本は `SyncAuxiliaryNames`）を告知せずに外す。利用者の表に張ったトリガーは前置きで始まっても外さず、前置きを Provider に写さない**：外さないと、端末の DB をスキーマ同期で開いたとき補助の表が削除の差分に出て、全部を選んだ同期が補助の表ごと未送信の変更の記録を消す。トリガーを外すと再構築が作り直さずに消える。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「表の判別と PRAGMA」・`src/QuickER.Dialects/CLAUDE.md`「双方向同期の補助の物の名前（SyncAuxiliaryNames）」

#### 外部キーと名前の照合
- **外部キーの親と索引の表は序数一致でなく SQLite と同じ照合（ASCII だけ畳む）で引き、計画の段の判定が名前で引く集合・辞書には `SqliteIdentifier.NameComparer` を渡す。取込が捨てた物を参照する外部キーは子の表に `ForeignKeyToExcludedTable` を積み、1 列でも親の列を解けなければ解けた構成列もリレーションにしない**：捨てた物を参照する外部キーを黙って飛ばすと子の表の作り直しが DB の外部キーを黙って消し、序数一致にすると正当な外部キーを落とす。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「外部キーと名前の照合」

#### 型を宣言していない列
- **型を宣言していない列（生成列を含む）は `BLOB` として取り込み、`UndeclaredColumnType` で列ごとに名指しする**：SQLite は型なしの列にどの型の値も入れるが、生成コードは `byte[]` で読むので BLOB 以外の値の行は読めない。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「型を宣言していない列」

#### NULL を許す主キーの補正
- **rowid 表の、rowid の別名でない主キー列（複合主キーの INTEGER の列・列の制約の `INTEGER PRIMARY KEY DESC` を含む）は NOT NULL へ補正して `PrimaryKeyNullabilityAdjusted` で列ごとに告げる。告げないのは `WITHOUT ROWID` 表・rowid の別名の主キー・元々 `NOT NULL` と宣言された列だけ**：補正を外すとモデル・GUI が表せない図になり、形だけで判定すると各列 `NOT NULL` のごく普通の表で毎回鳴って警告の意味が失われる。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「NULL を許す主キーの補正」

### 型表記
- **型表記の正規化は恒等で、別名表 `SqliteTypeAlias`（`smalldatetime`・`smallmoney`・`image`・`dec`・`binary varying` を `datetime`・`money`・`blob`・`decimal`・`varbinary` と同じに扱う）を正規化へ漏らさない（宣言の綴りが違えば SQLite は別の宣言として保存し、図との差分は正しい差分）。REAL アフィニティは `double`、判定は `SqliteTypeAffinity.IsReal` を型カタログと型マッパーが共有する**：`float` で受けると読み書きのたびに下位の桁が落ちる。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「型表記」

### 同期

#### 再構築の同期スクリプト
- **再構築の新しい表は `quicker_sync_rebuild_{表}` で作り、作る前にその 1 つの名前だけを `DROP TABLE IF EXISTS` で消し、写す列が無くても行の数を保ち、補助オブジェクトは作られた順（`rowid` の順）で作り直す**：DROP が無いと一時の名前の表が残った DB で同期全体が巻き戻り、行を保たないと元の列をすべて消して列を足す同期が警告なしに全行を消し、名前の順だとトリガーの発火の順が入れ替わる。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「再構築の同期スクリプト」

#### rowid の別名へ写す列の NULL
- **SQLite の再構築で rowid の別名（宣言の型 `INTEGER` の単一列の主キー）になり、live では別名でなかった写す列は、移送の前に NULL を断る（印は `TableRebuildPlan.RowidAliasNullGuardColumn`、判定は既定値の無い宣言 `SyncDialectCapabilities.SingleColumnPrimaryKeyReplacesNull`）**：外すと、主キーの付与・移動・型の `INTEGER` への変更・複合の主キーの縮小と、DESC の主キーの表の作り直しで写した NULL が採番の値に変わってコミットし、その列の外部キーが無関係な親を指す（ほかの方言は NOT NULL で断る）。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「rowid の別名へ写す列の NULL」

#### STRICT の表への列の追加
- **SQLite の同期は、作り直さない STRICT の表へ宣言の型が INT・INTEGER・REAL・TEXT・BLOB・ANY でない列を足す変更を計画の段で外して `AddColumnTypeRefusedByTable` で名指しする（判定は取込の事実 `ITableColumnTypeRestriction` と `SqliteStrictTypes.Accepts` の 1 か所）**：外さないと、STRICT の表がその `ADD COLUMN` を断り、無関係な変更ごと同期全体が巻き戻る。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「STRICT の表への列の追加」

#### 同期実行器
- **SQLite の同期実行器は外部キー違反（子の表ごとの検査・同期の前から「foreign key mismatch」で断られる子の表は比べない）とビューの破損と発火できないトリガーを前後で比べる（トリガーの判定は `SqliteTriggers` の 1 か所）。切り替えた PRAGMA は接続をプールしないので接続と一緒に消える**：DB 全体で判定すると既存の孤児行や親の列が一意でない外部キー 1 つで無関係な同期が失敗する。トリガーを比べないと、作り直しはトリガーの本文を検証しないので、消した列・表を参照するトリガーを残して同期がコミットし、発火したときに初めて断られる。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「同期実行器」
- **SQLite の同期は、親の列の組に検査に使えるキーが 1 つも無い（どの一意のキーも DB の外の照合順序か、列の既定と違う照合順序を使う）外部キーの追加・作り直しを計画の段で外して `ForeignKeyToUncheckableParentKey` で名指しし、子の表をその同期で足すなら表の追加ごと外す（事実は取込の `UncheckableParentKeys`。子の表が同期の前から検査できなければ外さない）**：外さないと、実行器の後の外部キーの検査が断られ、無関係な変更ごと同期全体が巻き戻る。外部キーだけを外すと、図の外部キーの無い表が黙って作られる。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「同期実行器」
- **QuickER 自身が SQLite で結果を読まない文（DDL・PRAGMA）を実行するのは `SqliteScripts` だけで、`ExecuteNonQuery` を使わない**：行の無い表への `ADD COLUMN … NOT NULL` の後ろの文が断られると、`ExecuteNonQuery` は例外を出さずに後ろを飛ばし、同期の実行器が部分適用をコミットする。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「同期実行器」

#### 計画の段のビュー・トリガー・索引の判定
- **SQLite の同期は、DB のビュー・トリガー・索引（図に無い）を読めなく・発火できなく・作り直せなくする変更を計画の段で外して名指しする（`TableChangeBreaksDependentView`・`TableChangeBreaksDependentTrigger`・`TableChangeBreaksDependentIndex`）。判定は取込が持ち帰る `ILiveDependentCheck`（`SqliteLiveDependentCheck`＝スキーマだけを写したメモリの DB で試す）で、計画全体で試して壊れるときだけ表ごとに切り分ける。写しで変える文が断られた表（STRICT など）の上の物は壊れると数える。写せない表の上のビュー・トリガーと、同じ同期のキーの変更で壊れるトリガーは計画の段で判定せず、実行器の前後の比較が最後に拾う。同期の前に写しで作れない索引（DB の外の照合順序・関数）は数えない**：外さないと、実行器が壊れたビュー・トリガーを見つけて無関係な変更ごと同期を巻き戻し、索引の作り直しの失敗で同期全体が巻き戻る。判定の形を誤ると、壊れない変更に偽の警告を出してその変更を外す。→ `src/QuickER.Provider.Sqlite/CLAUDE.dependents.md`「計画の段のビュー・トリガー・索引の判定」
- **SQLite の同期は、列を位置で読み書きするビュー・トリガー（列の並びを書いた `SELECT *`・列の並びの無い `INSERT`）が同期の後に別の列を指す変更（並べ替え・真ん中の列の名前の変更・表をまたいで列の数が打ち消し合う変更）を計画の段で外して `TableChangeShiftsPositionalDependent` で名指しする（判定は `ILiveDependentCheck` の `PositionalDependentsOf`・`ViewsReadingOtherColumnsAfter`）**：読める・発火できるまま別の列を指すので、破損の判定も実行器の前後の比較も拾わず、同期がビュー・トリガーの意味を黙って変えてコミットする。→ `src/QuickER.Provider.Sqlite/CLAUDE.dependents.md`「計画の段のビュー・トリガー・索引の判定」

#### DB の外の照合順序・関数
- **SQLite の同期は、DB の外で登録した照合順序・関数を使う物（索引・制約に直に書いた照合順序・`WITHOUT ROWID` の主キー・関数の仮想の生成列）で作り直せない表の作り直しを、取込が捨てた物と同じ範囲で外して名指しする（`TableRebuildBlockedByExternalDefinition`。判定は取込の `SqliteRebuildBlockers`）**：外さないと、照合順序の索引か、制約に直に書いた照合順序が 1 つある DB でどの表の作り直しも RENAME で断られ、無関係な変更ごと同期が巻き戻る。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「DB の外の照合順序・関数」

### DB の定義の原文を流す前の判定
- **QuickER が SQLite の DB の定義の原文（`sqlite_master` の `sql`）を流す経路は、流す前に `SqliteSchemaText` の 1 か所の判定（1 つの `CREATE` 文か）を通し、落ちた原文は流さずに取込警告 `SchemaStatementNotSingle` で名指しする。QuickER が開く SQLite の接続は開くたびに `ATTACH` を断る**：通さないと、`PRAGMA writable_schema` で書き換えた DB の原文の後ろの `ATTACH`・`COMMIT`・`VACUUM INTO` が QuickER の接続で実行され、取込・同期だけで利用者の DB の外のファイルを作り・ほかの DB を書き換える。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「DB の定義の原文を流す前の判定」

### ファイルを掴まない接続
- **QuickER が SQLite のファイルを開く接続は `SqliteFileConnections.Create` だけが作り、プールしない**：プールした接続は閉じた後もファイルを掴み、操作の直後に利用者がファイルを移動・削除すると Windows で共有違反になる。→ `src/QuickER.Provider.Sqlite/CLAUDE.import.md`「ファイルを掴まない接続」

### スキーマをまたぐ外部キー
- **SQLite の外部キーの句の親の表名は `SqliteIdentifier.QuoteReferencedTable` の 1 か所で決め、違う DB の外部キーは作らずに注記する**：`REFERENCES` にスキーマを書くと DB を添付しても構文エラーで、ドットの表を親に持つ図の DDL・同期が流せない。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「スキーマをまたぐ外部キー」

### 既知の割り切り
- **SQLite でもドット付きの表名は 5 方言対称に `"a"."b"`（添付 DB `a` の表 `b`）へ分割クォートして直さず、代わりに計画の警告と DDL の注記で知らせる。再構築の一時表も同じスキーマに作る**：dbo 以外のスキーマを含む図を sqlite へ切り替えると `unknown database` になり得る。一時表を main に作ると、添付した DB へ手で流したとき添付 DB の表を消して main へ移す。→ `src/QuickER.Provider.Sqlite/CLAUDE.sync.md`「既知の割り切り」
