# GeneratedRuntime の詳細：条件の言い換えの総当たり

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。

## 条件の言い換えの総当たり

利用者は、同じ意味の条件をいろいろな形で書く（`x.A == v`・`v == x.A`・`!(x.A != v)`・`new[] { v }.Contains(x.A)`・`(long)x.A == v` など）。
この総当たり（登録簿の部分 `GeneratedRuntime/ConditionRewrites`）は、条件を機械で別の書き方へ書き換え、8 つの実装先（インメモリ・QuickER 版の SQLite と SQL Server・EF Core 版の 5 方言）へ流して、C# の答えと比べる。
手書きの述語の表（`TranslatorParityPredicateRows`）は、書いた人が思いついた形しか持たない。書き方の側を規則で作るのは、思いつかなかった組で違う行を返す欠陥を見つけるため。

- **正しい答え**は、書き換える前の条件を、シードの行へ C# で当てた答え。書き換えた後の条件の答えでも、DB の答えでもない。
- **組**は、規則 × 列 × 演算子 × 値 × 使う場所。使う場所は、`Where`・条件での並べ替え（全件と先頭だけ）・列の側の式での並べ替え・条件の射影・列の側の式の射影・`DELETE`・一覧を 1 本のパラメータで送る構成の `Where`。
- **C# のソースの行**（`ConditionRewriteSourceRows`）は、コンパイラだけが作る式の形（span への変換・NULL 許容への持ち上げなど）を受け持つ。どの規則がソースの行を要るかは、規則の側と 2 方向に照合する。
- **包み**（`ConditionRewriteWraps`）は、条件の本体を意味の変わらない式で包み、包む前と同じ答えになることを比べる。
- シードは、流す前と流した後に、読み戻した値と照合する。違えば、答えを比べずに赤にする。

### 足す場所

| 足したいもの | 場所 | 一緒に直すもの |
|---|---|---|
| 書き方 | `ConditionRewriteRules` の規則 | コンパイラだけが作る形を持つなら `ConditionRewriteSourceRows` の行 |
| 列の型 | `ConditionRewriteTable` の図と手書きのエンティティ | 流せない実装先があれば `ConditionRewriteNotGenerated` に理由つきで載せる |
| 値 | 値のプール（`tests/QuickER.Tests/TestSupport/ValuePools/`）から引く | 一部の行だけが当たる値にする |
| 使う場所 | `RewriteUse` と基底 `ConditionRewriteRuntimeTestsBase` | 普段に残す代表 |

新しい書き方の不具合が見つかったら、単発の述語を足さず、規則か列か値の水準を足す。ほかの列・演算子・実装先にも同じ書き方が流れる。

### C# と違う組の宣言

違う組は、宣言（`RewriteDeclaration`）が当たる組の 1 つずつへ展開して照合する。宣言の無い失敗も、起きなかった宣言も、答えの違う宣言も赤になる。

- 直す区切りを持つ宣言は既知の失敗、理由を持つ宣言は割り切り。割り切りの理由は、docs の節を名指す。**docs に書いていない違いは割り切りにしない**（足したくなったら、docs に書くかを先に決める）。
- 違う答えの宣言は、DB の比べ方を C# へ写した予測で決める。行を手で並べない。予測が C# の答えと同じになる組には当てない。
- 例外の宣言は、例外の型と文の断片で照合する。同じ文になる別の原因は区別できない。文が画面の言語で変わらないよう、流す間は UI カルチャを固定する。
- 1 つの組に 2 つの宣言は当たらない。
- 断る形を割り切りにする宣言は、書き方だけを外した**対照**を持てる。対照は、断られずに流れる組でなければならない。
- 正しい行を返さない対照は `FailingControls` に、数と要約値で載せる。増減・入れ替わり・余りのどれも赤になる。

### 普段と夜間

- インメモリと QuickER 版の SQLite は、使う場所もほとんどを普段に流す。
- EF Core 版とコンテナの DB は、`Where` を普段に流し、使う場所の側を夜間に流す（`ConditionRewriteDeclarations.NightlyOwnsUses`）。普段には、使う場所 × 規則の族の代表を残す。使う場所を丸ごと外すと、その場所だけの退行を普段に見なくなる。
- 夜間は、SQL Server の 2 つの実装先が約 13 分、PostgreSQL・MySQL・Oracle が 8〜10 分ずつ（1 本ずつ流した時間）。
- Windows でだけ流す組が 1 つある：EF Core 版の SQLite の、`char` の列を `decimal` へ変えて並べる組（`ConditionRewriteDeclarations.CrashesOutsideWindows`）。EF Core の照合順序 `EF_DECIMAL` が、数でない文字を読めずに SQLite のネイティブの並べ替えの中で例外を投げ、Windows の外では例外がネイティブの呼び出し元を越えられずにテストのプロセスごと落ちる（後ろの行が流れず、結果も残らない）。
  - 夜間のジョブは ubuntu だけなので、この組は夜間へ回さず普段に入れ、CI の Windows のジョブが流す。
  - 外す組がこの 1 組だけであることは `ConditionRewriteGridTests` が照合する。OS は引数で渡すので、どの OS で流しても同じ答えになる。

### EF Core 版の表

EF Core 版は手書きの DbContext（`ConditionRewriteEfCore`）で流す。モデルとインターセプターが、同じ図から生成したものと同じことを自己検査が照合する。
MySQL と Oracle では、小数秒の桁と `sbyte` の列の型だけを `ConditionRewriteEfCore.OwnTypes` で書き直す。方言切替の型のままだと、シードの値が保存で変わり、書き方の違いと区別できない。

ガード：`ConditionRewriteGridTests`（網羅・普段と夜間の分け方・規則が C# の答えを変えず、元の条件と違う形の式を作ること・分ける組・ソースの行・列の型・手書きのエンティティと DbContext・宣言と対照）と、実装先ごとの `ConditionRewriteInMemoryRuntimeTests`・`ConditionRewriteAdoSqliteRuntimeTests`・`ConditionRewriteAdoSqlServerRuntimeTests`・`ConditionRewriteEfCoreSqliteRuntimeTests`・`ConditionRewriteEfCoreSqlServerRuntimeTests`・`ConditionRewriteEfCorePostgreSqlRuntimeTests`・`ConditionRewriteEfCoreMySqlRuntimeTests`・`ConditionRewriteEfCoreOracleRuntimeTests`。
