# QuickER.Runtime.EntityFrameworkCore

EF Core モード（`GenerateEfCoreRepositories`）の固定ランタイムと、対応するテンプレート（`_08_EfCore.scriban`）の規則を置く。
共通規則は `src/QuickER.Runtime/CLAUDE.md`「グラフ保存」「Save フック」「rowversion による楽観排他」「無制限バイナリ列の除外」を参照する。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- グラフ保存の追跡・書く順・やり直し・フックの順・一括挿入・カスケード削除・トリガーのある表への書き込みを直す：`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md` → 変わった代替キーと、`SaveChanges` が書く列を持たない行（キーだけ・キーと版だけ・代替キーと版だけ）は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md`、共通の契約は `src/QuickER.Runtime/CLAUDE.md` の「読む順」
- 代替キー・キーと版だけの行など、`SaveChanges` に任せずに書く所を直す：`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md` → `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`
- クエリのパラメータの型・null を含む IN・既定の decimal の型を直す：`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md` → 式の書き換えの共有の部品は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`、QuickER 版の判定は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」
- EF Core モードの前提・Include・式の翻訳・値オブジェクトの列・主キーの引き当て・生 SQL・SQLite のロック待ちを直す：`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md` → 翻訳の共通の規則は `src/QuickER.Runtime/CLAUDE.expressions.md`、生 SQL の束縛と値の型変換は `src/QuickER.Runtime/CLAUDE.binary-columns.md`

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### EF Core モードの前提
- **EF Core モードの前提（EF Core 無効時は生成物に依存を出さない・EF Core 単独のスコープは行の組み立て器を出さない）**：出すと不要な依存や死んだコードが混ざる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「EF Core モードの前提」

### グラフ保存の追跡
- **EF Core のグラフ保存は `TrackGraph` を使わず、カスケードの閉包を `Entry(...).State` で 1 件ずつ登録する。新しい行は Before のフックの後に登録し（`TrackedOperation.RegisterInsert`）、フックが飛ばした新しい行は登録しない。歩きは登録の前に写した子の並び（`NavigationSnapshot.ChildrenOf`）で辿る**：子 1 件の削除で親と兄弟まで消え、別インスタンスの同じ親で追跡が衝突する。生きたコレクションを辿ると、登録の fix-up で子に 2 回届いてフックが 2 回鳴るか、外部キーの循環で歩きが終わらない。フックより前に新しい行を登録すると、フックがキーを決める同じ型の新しい行が未設定のキーで追跡の中でぶつかり、保存が `InvalidOperationException` になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「グラフ保存の追跡」

### Include の木の外のナビゲーションを戻す
- **EF Core 版の Include のある取得は、Include の木の外のナビゲーションを初期状態へ戻す**：戻さないと EF Core が同じ結果の行どうしを自分でつなぎ、同じクエリの答えが実装先で割れ、リモートでは循環が `[null]` で書かれる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「Include の木の外のナビゲーションを戻す」

### 渡したエンティティのナビゲーションを変えない
- **EF Core のグラフ保存・一括挿入・直接の `InsertAsync`・`UpdateAsync` は渡したエンティティのナビゲーションを変えない（`NavigationSnapshot`）。生成 DbContext の削除は `ClientNoAction`**：fix-up で子が消える・一括挿入と自分自身を指す行の外部キーがナビゲーションで上書きされる・DB が断る削除が UPDATE で通る。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「渡したエンティティのナビゲーションを変えない」「削除の振る舞いとフックの順」

### 削除の振る舞いとフックの順
- **Before のフックが false を返した行は、Entry の元の値を今の値にそろえてから Unchanged にする（新しい行は登録の前なので登録しないだけ）**：素の Unchanged だと、飛ばした削除・挿入を変更検出が UPDATE にし、Detached だと EF Core が飛ばした子を親のコレクションから外す。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「削除の振る舞いとフックの順」

### 書く順への対応
- **EF Core の書く順の補い（外部キーの保存先の値を読む・更新する行が手放す一意な値を読む `AdoptReleasedUniqueValuesAsync`・一意制約ごとの `HasIndex().IsUnique()`）**：付け替えで元の親を先に消す、前に渡した行が手放す値を取る更新がキーの順に並べられて断られる、一意な値の入れ替えで断られる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「書く順への対応」

### 変わった代替キーを自分で書く
- **変わった代替キーは EF Core 版 Repository が `SaveChanges` の前に自分で書き、削除する行の値を取るときは 3 段目を 2 つめの文脈で削除の後に書く。行が無い・版が古い最初の行で止めて競合として知らせ、書いた後に読み直した版は試行の記録（`OwnWriteAttempt`）に積んでロールバックで元の版へ戻す。代替キーの値が同じかは `DateTimeOffset` のオフセットまで比べる。自分で書く行は更新の登録で選び、`ForceOverwrite` の削除のやり直しはキーの列を除いて保存先の値を採る**：EF Core は代替キーを書かず変更検出が例外にし、削除の前に書くと一意制約に断られる。当たらなかった行を飛ばして続けると、その行がまだ持つ値を取る後ろの行が先に一意制約に断られ、競合が DB の例外に化ける。版を戻さないと、ほかの行の理由でやり直した試行が、DB に無い版で照合して偽の競合になる。オフセットを比べないと、オフセットだけを変えた代替キーを書かずに成功を返す。状態で選ぶとリモートで代替キーの変更を黙って捨て、キーを採ると他者が代替キーを変えた行の削除が例外になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md`「変わった代替キーを自分で書く」
- **自分の代替キーを参照する行のキーを変える UPDATE は、同じ文で自己参照の外部キーも古いキーから外す。その間の値は、外部キーが 1 本の列は新しいキー、別の外部キーも使う列は NULL（NOT NULL か一意なら保存する値）にする**：外さないと、QuickER 版が通す保存を EF Core 版だけが外部キーに断られ、値を選び違えると別の外部キーか一意制約に断られる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md`「変わった代替キーを自分で書く」

### 2 つめの文脈の接続の戻し方
- **代替キーを取る保存の 2 つめの文脈は、`HeldBackConnectionInterceptor`（`AddGeneratedEfCoreRepositories` が足す）が差し替えの間だけ接続の破棄を止めて持ち主かを返し、同じ接続を元の持ち主で戻す。止める印は文脈ごとに差し替えの間だけ持つ**：止めないとプールの文脈が次の保存で破棄済みの接続を使い、印を 1 つの値にするとほかの文脈の破棄まで止めて接続が漏れる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md`「2 つめの文脈の接続の戻し方」

### SaveChanges が書く列を持たない行
- **EF Core が `UPDATE` を送らない行（キー以外の列がすべて DB の作る列＝キーだけ・キーと版だけ・代替キーと版だけの表）は EF Core 版 Repository が自分で書き、当たらなければ `SaveChanges` の 0 行と同じ分類へ回し、版はコミットの後にエンティティへ渡し、書いた行は保存の戻り値に数える**：書かないと、消えた行の `UpdateAsync` が `true` を返し、古い版を見逃し、代替キーを書いた版がエンティティへ届かず次の保存が偽の競合になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.own-writes.md`「SaveChanges が書く列を持たない行」

### 保存のやり直しと実行戦略
- **EF Core の保存のやり直しは行ごとに・分類の後で数え、フックありの経路は試行ごとにトランザクションを張り直し、採番値はコミット後に書く**：10 行以上の解決で必ず失敗する・二重の文・幻の版が残る。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「保存のやり直しと実行戦略」

#### やり直しの数え方
- **EF Core の保存のやり直しの上限は、同じエントリが保存先の値を取り込んでも当たらなかった回数で数え、判定は分類の後に置く**：保存全体の回数で数えると、解決の要る行が 10 行以上ある保存が必ず失敗し、最後の試行で行が消えていても NotFound でなく Unknown になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「やり直しの数え方」

#### トランザクションと採番値
- **Save フックありの経路は、試行ごとに新しいトランザクションで `SaveChanges` を流し、`acceptAllChangesOnSuccess: false` にして採番値はコミットの後にエンティティへ書く**：1 つのトランザクションでやり直すと、自動セーブポイントが効かない構成で流れ済みの文が二重になり、先に書くと DB に無い版が残る。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「トランザクションと採番値」

### カスケードの ExecuteDeleteAsync
- **カスケードの `ExecuteDeleteAsync` は根のキーを先に読んで子孫から消す**：条件の再評価で子孫だけが消え、`Contains` は SQL Server の上限を超える。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「カスケードの ExecuteDeleteAsync」

### 値オブジェクトの列と式の翻訳
- **値オブジェクトの列の Fluent 桁指定・Unicode でない列の `IsUnicode(false)`・値オブジェクトの文字列一致の LIKE の対応付け・SQLite の `.Value` は CAST せずに読み直す**：CAST が既定の型になる、SQL Server が列を変換して比べる、Oracle の null パターンが全行に一致する、SQLite が decimal・日時の `.Value` を TEXT・NUMERIC で比べる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「値オブジェクトの列と式の翻訳」

#### Unicode でない文字列の列
- **Unicode でない文字列の列（正規型が `AnsiString` / `AnsiFixedString`）には、値オブジェクトの列も含めて Fluent に `IsUnicode(false)` を出す**：出さないと EF Core は nvarchar の列と見なしてパラメータと定数を Unicode で送り、SQL Server は列を変換してから比べる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「Unicode でない文字列の列」

#### SQL Server のクエリのパラメータの型
- **SQL Server の EF Core 版のクエリ（LinqQuery・ExecuteDelete・ExecuteUpdate）のパラメータは、値が列の型に入らないときだけ `SqlServerQueryParameterInterceptor` が値の型で束縛し直す（判定は QuickER 版の `QueryValueFits` の写し）。UPDATE の値は変えず、簡易 DSL の文字列のリテラルは局所変数へ持ち上げてパラメータにする**：EF Core は比べる列の型で束縛し、桁の外の decimal と範囲・小数 4 桁の外の money・smallmoney は丸めて誤った行を返すか例外になり、Unicode でない列と比べる ASCII の外の文字は `?` に化けて化けた行に一致し、型を教えた datetime・smalldatetime の列と比べる値は 1/300 秒・分へ丸まる（`ExecuteDeleteAsync` は違う行を消す）。UPDATE の値を変えると、置き直した値やサーバーの変換で保存される。定数のままだと非 Unicode のリテラルになり直せない。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「SQL Server のクエリのパラメータの型」

#### PostgreSQL のクエリのパラメータの型
- **PostgreSQL の EF Core 版のクエリ（LinqQuery・ExecuteDelete・ExecuteUpdate）の `date` のパラメータは、値が時刻つきの `DateTime` のときだけ `PostgreSqlQueryParameterInterceptor` が timestamp で束縛し直し（`date[]` の IN のリストは timestamp の配列にし）、timestamp で送る値は Kind を外し、`time` のパラメータと IN のリストは LinqQuery のコマンドでだけ、値が 0〜24:00:00 の外のとき値の型（interval）にする**：外すと Npgsql が時刻を落とし、`day < 正午` がその日の行を落とし `day == 正午` が当たる（`ExecuteDeleteAsync` は違う行を消す）。Kind の枝を外すと Kind=Utc の値との比較を Npgsql が断り、time の枝を ExecuteDelete・ExecuteUpdate のコマンドへ掛けると SET の値の日の部分が黙って落ちる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「PostgreSQL のクエリのパラメータの型」

#### SQL Server と Oracle の既定の decimal の型
- **生成 DbContext は SQL Server と Oracle のときだけ `ConfigureConventions` で既定の decimal の型を `decimal(38,19)` にし、続けて拡張点 `ConfigureConventionsPartial` を呼ぶ。精度を指定した列・指定しない列のプロパティの型と、列と比べるパラメータの型は変えない**：外すと、decimal と比べる bigint の列を EF Core が `decimal(18,2)` へ CAST し、整数部が 16 桁を超える行が 1 行でもあると、名前付きクエリ・手書きの LINQ・IN・`ExecuteDeleteAsync` のどれもが桁あふれの例外になる（パラメータでないのでインターセプターでは直らない）。整数の列と decimal の列の比較は相手の列の型へ CAST するので直らない（docs の既知の割り切り）。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「SQL Server と Oracle の既定の decimal の型」

#### SQLite の整数と decimal の等値
- **SQLite の EF Core 版は、実行器の `ApplyPredicates` で、整数を decimal へ広げた等値・IN を行に依らない値との整数の比較へ書き換える（`SqliteIntegralDecimalEquality`・SQLite の接続のときだけ。順序比較と decimal の列の比較は書き換えない。行に依るかは `PredicateExpressionParts.IsRowFree` が決める。`Contains` は EF Core が自分で IN にする受け手だけで、整数の側の中も書き換える）**：外すと、EF Core の SQLite プロバイダが TEXT の比較（`'10'` と `'10.0'`）にし、`qty == 10m` が 0 行・`!=` が全行・IN が整数の値を落とす。中のラムダの引数を数えると、`prices.Select(p => p).ToList()` のような値が書き換えから漏れる。利用者の型の `Contains` を書き換えると完全一致の IN になり、整数の側を訪ねないと条件式の中の等値を文字列で比べる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「SQLite の整数と decimal の等値」

#### PostgreSQL の値オブジェクトの IN の null
- **PostgreSQL の EF Core 版は、実行器の `ApplyPredicates` で、値が行に依らない値オブジェクトの `Contains` を null を除いた値の `Contains` と `HasNull(values) && x == null` の OR へ書き換える（`NpgsqlValueObjectListNulls`・PostgreSQL の接続のときだけ）**：外すと Npgsql が配列のパラメータの要素ごとに値オブジェクトの変換を当て、null を含む IN が `NullReferenceException` になる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「PostgreSQL の値オブジェクトの IN の null」

#### SQL Server の 1 本のパラメータで送る並びの null
- **SQL Server の EF Core 版は、実行器の `ApplyPredicates` で、受け手が `EF.Parameter` の並びの `Contains` を、null を除いた並びの `Contains` と `x == null` の OR へ書き換える（`SqlServerParameterListNulls`・核は PostgreSQL と共有）**：外すと、null を含む並びを EF Core が WITH の無い OPENJSON で送り、列が持てない要素が暗黙の変換で丸められて別の行に当たるか変換で失敗する。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.parameters.md`「SQL Server の 1 本のパラメータで送る並びの null」

#### カルチャの比べ方の文字列のメソッドを断る
- **EF Core 版は、実行器の `ApplyPredicates` で、比べ方の引数が行に依らずカルチャの値の string のメソッド（`Equals`・`Contains`・`StartsWith`・`EndsWith`・`IndexOf`・`string.Compare`）を、プロバイダに依らず名指しの `InvalidOperationException` で断る（`CultureStringComparisonRefusal`。序数は断らない）**：外すと、MySQL のプロバイダがカルチャの比べ方を列の照合順序の比較として黙って訳し、C#・インメモリと違う行を返す。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「カルチャの比べ方の文字列のメソッドを断る」

#### 値オブジェクトの文字列一致の LIKE
- **値オブジェクトの文字列一致の LIKE は、Oracle でパラメータのパターンに `IS NOT NULL` を添える**：Oracle は NULL の連結が残りの文字列になり、null のパターンが `'%%'` で全行に一致する（Oracle に NULL で届く空文字列は全行に一致したまま）。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「値オブジェクトの文字列一致の LIKE」

### トリガーのある SQL Server の表への書き込み
- **生成 DbContext は SQL Server のときだけ全部のエンティティの型で `OUTPUT` 句を使わず、ExecuteDelete・ExecuteUpdate の件数は `SqlServerRowCountInterceptor` が自分の文の `@@ROWCOUNT` で読む（SaveChanges・利用者の生 SQL・SQL Server でない接続は触らない）**：外すとトリガーのある表への SaveChanges が Msg 334 で断られ、一括削除・一括更新の件数がトリガーの書いた行まで数える。利用者の生 SQL を書き換えると文の意味が変わる。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.graph-save.md`「トリガーのある SQL Server の表への書き込み」

### 主キーの引き当て・生 SQL・タイムアウト
- **主キーで引くキーはメンバー参照で式木へ渡す・生 SQL と Save フックの SQL は DbContext のコマンドタイムアウトを写す・生 SQL のエンティティ取得は除外 blob 列を必須にする**：クエリのコンパイルが増える、接続の既定のまま走る、次の保存で blob を上書きする。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「主キーの引き当て・生 SQL・タイムアウト」

### SQLite のロック待ち
- **EF Core 版 Repository の SQLite のロック待ち（`SqliteBusyTimeoutInterceptor`）**：`UPDATE … RETURNING` が別の接続の読み取りだけで即座に失敗する。→ `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.queries.md`「SQLite のロック待ち」
