# QuickER.Runtime.InMemory

インメモリ Repository の基盤（SQL を使わない擬似実装）の固定コードの規則。
方言に依らない共通の規則は `src/QuickER.Runtime/CLAUDE.md` にある。

## 直接 CRUD は RowState を触らない

- インメモリ Repository の直接 CRUD（Insert / BulkInsert / Update）は、引数の `RowState` を触らない。他 4 実装（SqlServer / SQLite / EF Core / HTTP）と同じ契約で、確定させるのはグラフ保存成功後の `SaveAsync` だけ。
- 触ると、Added のまま Insert したエンティティが続く `SaveAsync` で「変更なし」に化ける。実 DB なら主キー重複で失敗するケースが、インメモリだけ黙って通る。
- `Store.Insert` の版書き戻しは別機構なので無関係。
- ガード：実装先の一致のシナリオ `direct-crud-leaves-row-state`（5 実装先）。mutation 実証済み。

## ストアのキー比較

- ストアは主キーを `InMemoryKeyComparer` で比べる。`binary(n)` の主キー（`byte[]`）は既定の等値では参照で比べられ、ストアは読み出しのたびに配列を複製して渡すので、読み戻したキーで自分の行を二度と見つけられない（`GetByIdAsync` が null・同じキーの 2 回目の挿入が通る・読み戻したエンティティの更新が行なし）。
- 比較器はバイト列を中身で比べ、それ以外は各型の等値のまま。ストアのキーそのものは変えない（`SaveConflictException.Key` などに出るキーの型も変わらない）。
- 使う場所：表の辞書、ステージングの overlay と touched（`(Type, object)` の組）、`ComposeView` の複製、バッチのキー集合、一意制約の自分自身の除外（`KeysEqual`）。キーで引く集合を足すときは必ずこの比較器を渡す（`new Dictionary<object, …>(Table(…))` の複製は比較器を引き継がない）。
- `object` で受けるキーの口（`InMemoryDataStore.Find`・フックの `WriteBinaryColumnAsync`）は、`InMemoryKeyComparer.StoredKey` でキーを列の型へ寄せてから引く。口を足すときも必ず通す。
  - 数は値が変わらないときだけ寄せ、変わる（端数・桁・範囲の外）なら行なしにする。種類の違う型は `ArgumentException`。寄せないと、`int` の列へ `long` のキーを渡した書き込みが、行なしの `false` で黙って終わる。
  - 値が変わらないかは、元の型へ戻して比べる。`Convert` は、`double` から `decimal` へ 15 桁（`float` は 7 桁）に丸め、逆向きは 2 回丸めることがある。整数の値は `BigInteger` を、端数のある値と逆向きは最短で往復する文字列を通す。通さないと、桁の多いキーが行を見つけないか、別の行に当たる。
  - ガード：`ColumnTypeRoleInMemoryRuntimeTests` の手順 `find-by-object`（主キーの型の全部）・`BackendParityRuntimeTests` の `hook-write-key-type-*`・`ConcurrencyInMemoryRuntimeTests.SaveAsync_AfterWritesBinaryColumn_KeyOfOtherType_ComparesByValue`。
- 述語の書き換え（`PredicateComparisonRewriter`）は、`byte[]` の `==` / `!=` に加えて、`byte[]` のコレクションに対する `Contains`（IN）と `byte[]` どうしの `Equals`（`object.Equals` のインスタンスの 1 引数・静的の 2 引数）もバイト列で比べる。
  - `Contains` の形の判定は `TryReadBytesContains` の 1 か所：インスタンスの 1 引数・静的の 2 引数と、`Enumerable`・`MemoryExtensions` の 3 引数のうち比較器が null か `EqualityComparer<byte[]>.Default` のもの。C# 14 は配列を受け手にした `array.Contains(x)` を `MemoryExtensions.Contains(op_Implicit(array), x, null)` へ束縛するので、受け手の span への変換を外して配列を読む（`StripSpanConversion`）。
  - 比較器は行に依らずに値が分かるとき（定数・それからのフィールドとプロパティの読み）だけ読む。既定でない比較器は利用者の比べ方なので書き換えず、C# の答えのまま。
  - 壊すと：span の形・3 引数・`Equals` を見落とすと、配列の参照の比較になり、同じ内容の別のインスタンスの値が 1 行にも当たらない（List の `Contains` と 2 引数の形は当たるので、形で答えが割れる）。既定でない比較器まで書き換えると、利用者の比べ方を無視したバイト列の IN になる。
  - 述語の表のオラクル（`TranslatorParityRuntimeTestsBase` の `ComparingBytes`）も同じ形を読む（docs の約束を期待にする写し）。
- ステージングの touched の比較器は、外しても観測できない（同じ行を別の配列で 2 度触れても、基準の行の照合〔`ReferenceEquals`〕が同じ結果になる）。理屈上の二重化として持つ。
- ガード：`BinaryKeyExecutionTests`（binary(4) の主キー＋UNIQUE の name の図を生成し、静的に型付けした検証コードと一緒にコンパイルして、インメモリと実ファイルの SQLite で取得・重複・更新・Include の両方向・IN・グラフ保存・一括挿入の同じキーの拒否・行数を同じ期待値で表明する）。mutation 実証済み。
- 述語の形のガード：`InMemoryByteArrayEqualityTests` の Theory（形 11〔List・配列の span・`Enumerable` の 2 引数と比較器 null・既定・長さだけの比較器・span の既定と長さだけの比較器・列と値の受け手の `Equals`・配列の span の否定〕× 値の組 4〔値 1 つ・値と null・空の配列・当たらない値〕と、比較器を投げるプロパティ・型の初期化子が投げるフィールドから読む形 2〔値の組は 1 つ。比較器の読み取りが、述語をコンパイルして行に当てたときと同じ型の例外で失敗し、`TargetInvocationException` で包まない〕。期待は手書き。形の名前と式の形〔`MemoryExtensions` の呼び出しを含むか〕の一致も表明する）。mutation 実証済み。

## Include とカスケード削除

- Include のキー照合は `IncludeKeys.Normalize` を通す（`src/QuickER.Runtime/CLAUDE.md`「Include とカスケード削除のキー照合」）。`IncludeAttacher` と `InMemoryCascade` が共有する。
- `IncludeAttacher.AttachAll` は、Include ノードごとに関連テーブルを 1 回だけ読んで索引にする（エンティティごとの全走査をしない）。属性は `EntitySaveMetadata.NavigationAttribute` のキャッシュを使い、`Attach` は 1 件の `AttachAll` への委譲にする。
- ガード：`TranslatorParityInMemoryRuntimeTests` の `IncludeAcrossKeyTypes_AssemblesRelations` / `CascadeDeleteAcrossKeyTypes_RemovesChildren`。

## 保存単位のステージング

楽観排他の共通の骨格は `src/QuickER.Runtime/CLAUDE.md`「rowversion による楽観排他」。

### 版と擬似版

- インメモリは単調増加 8 バイトの擬似版（big-endian）で、`InMemorySaveStaging` の copy-on-write により保存単位を all-or-nothing にする。
- 版カウンタは戻さず `Interlocked.Increment` で進める。
- 版スタンプは版の値でなく行を記録し、公開後のスナップショットから読み直す。After の `WriteBinaryColumnAsync` が版をもう一段進めても、呼び出し元には最終版が渡る（値を配ると、成功直後の再保存が偽競合になる）。
- 単一 Update / Insert / BulkInsert / Seed は staging なしで、ストアへ直接書き、即時スタンプする。

### ステージング

- `InMemoryWriteScope` の Put / Insert / Remove と、After 経路の `WriteColumnValue` は、overlay（(型, キー)→スナップショット。null＝削除マーク）へステージングするだけで、ストアを書かない。
- 読みは overlay 優先→ストアの合成なので、保存は自分の書き込みだけを見る。同一保存単位内の二重更新競合・同キー二重 INSERT の DuplicateKeyError・Removed 後の Exists=false は、従来どおり成り立つ。
- first-touch でストアの行参照をベースラインへ記録し、全フェーズ成功後の `Store.Publish(staging, mode)` が lock 内で ①検証（ベースラインと現在行を `ReferenceEquals` 比較）→②一括適用→③版スタンプ解決 を行う。
- Phase 2 の例外も Phase 3（After）の例外も、ステージングを捨てるだけ。ストアを 1 度も書いていないので巻き戻す対象が無く、After 待機中に割り込んだ他者の更新を消さない（undo ジャーナル方式は無条件の書き戻しで他者の更新を消す）。

### 検証の判定順

- ①の判定順は (a) 重複キー → (b) 存否 → (c) 版で、存否が版より先。無くなった行に対する版比較は何も語れず、版が先だと rowversion を持つ型が (c) で止まって「行が消えている」事実に到達できない。SQL Server の UPDATE 0 行を `ExistsByIdSql` で「消えた」と「変わった」に分ける二分と同一の意味論。
  - (a)「ベース null＝この保存が挿入した行なのに現在は存在」は、mode に依らず `DuplicateKeyError`。
  - (b) は mode にも rowversion の有無にも依らず適用する。
  - (c) は残っている行にだけ効く。rowversion を持つ型かつ Optimistic のときだけ `SaveConflictException.Modified`（版なし型と ForceOverwrite は検証なしで後勝ち）。
- 後勝ちは復活までは含まない。更新として開始した行を他者が削除していれば `SaveConflictException.NotFound` で失敗する。さもなければ削除済みの行を UPDATE が蘇らせる。黙って捨てるのも不可で、rows は保存フェーズで計上済み・`GraphSaveOperations.Settle` も無条件なので、「戻り値 1 件・RowState=Unchanged・ストアに行なし」になる（実測）。
- staged が削除マークなら競合にしない（既に無い行の削除は実 DB でも no-op。版の有無に依らない）。
- 取り込み時に行が無かった削除（基準 null・staged 削除）は、検証も適用もしない。公開時にそのキーにある行は After 待機中に他者が入れた行で、この保存が見た行ではない。適用すると他者の行を消し、版あり×Optimistic では偽の Modified になる。判定は `InMemorySaveStaging.StartedWithoutRow`。
  - 同じ保存で同じキーを削除して足すと、削除が先に走る（`GraphSaveOrder`：削除する行のキーを取る新しい行は削除の後に書く）。取り込み時に行が無ければ削除は何もせず、新しい行が残る。並びに依らない。
  - 公開の一意制約の検査（`VerifyStagedUniqueness` が引く `ComposeView` の view）と適用は、削除を同じ判定 `InMemorySaveStaging.RemovesStoredRow`（削除マークで、取り込み時に行があった）で決める。view だけが削除を無条件に外すと、適用が残す他者の行が検査から消え、その行と同じ一意な値をこの保存の新しい行が取って、同じ値の行が 2 つストアに残る。
- 同じ保存で削除して同じキーで足した行は、取り込み時に行があっても、公開の前に他者が消していれば、削除が 0 行に当たったとみなして新しい行を書く（QuickER 版の DELETE と INSERT と同じ）。判定は削除の印（`Stage(null)` が覚える `InMemorySaveStaging.WritesAfterDeleting`）で、全件必須（`RequireAllOperations`）なら削除の `NotFound`。印を見ないと、ステージが新しい行でも基準の行の消失で NotFound になる。
- 版なしと ForceOverwrite の後勝ちは列ごと：ステージは行の写しと保存が書いた列の集合（`StageColumns`・`WrittenColumns`）を持ち、公開と `ComposeView` は `PublishedRow` の 1 か所で、書いた列だけを公開の時点の行へ重ねる。INSERT と除外列を引き継がない UPDATE は全列、`PreserveUnset` が引き継いだ除外列は書いていない列、After の `WriteColumnValue` はその列と版だけ。両方が書いた列は保存の値。行全体を置くと、After 待機中に他者が書いた blob・列が古い値へ戻る。版あり × Optimistic は Modified で断るので届かない。
- ガード：`ConcurrencyInMemoryRuntimeTests` の `SaveAsync_DeleteOfAbsentRow_KeepsRowInsertedDuringAfter` / `SaveAsync_VersionedDeleteOfAbsentRow_IsNotAConflict` / `SaveAsync_RemoveAndAddSameKeyInOneSave_KeepsNewRow`・`InMemoryStoreAtomicityTests` の `Publish_DeleteAndUniqueInsert_WithWriteMeanwhile`（取り込み時の行の有無 × 公開の前の他者の書き込み × 版の有無の 8 行。他者が削除するキーへ同じ一意な値を書くと、版なしは一意制約で断り、版ありは Modified で断り、どちらもストアは他者の行のまま）・`Publish_WriteMeanwhile_KeepsColumnsTheSaveDidNotWrite`（保存の形〔消して入れ直す・除外列を引き継ぐ更新・blob だけを書いて同じ一意な値を足す〕× 公開の前の他者の手〔なし・削除・別の列・blob〕× 版の有無 × 全件必須）・`ConcurrencyInMemoryRuntimeTests` の `SaveAsync_WriteDuringAfter_KeepsColumnsTheSaveDidNotWrite`（After の同じ行・別の行への blob の書き込み・blob を引き継ぐ更新 × After 待機中の他者の手 × Optimistic / ForceOverwrite）・`SaveAsync_RemoveAndAddSameKey_RowDeletedDuringAfter`。mutation 実証済み。

### ExecuteDeleteAsync

- `ExecuteDeleteAsync` も staging を使う。カスケード走査が途中で失敗しても部分削除を残さない（実 DB は文が丸ごとロールバックする）。公開は `ForceOverwrite`（一括削除は条件を述べるだけで特定行の版を主張しないので、版検証はしない）。
- 循環カスケードは、行を読む前に `InMemoryCascade.ThrowIfCascadeIsCyclic` が型のメタデータだけで `NotSupportedException` にする。一致件数に依らない（SQL 側の計画と同じ）。走査中の検出は持たない。事前判定を外すと自己参照の行で走査が止まらない。
- ガード：実装先の一致のシナリオ `execute-delete-cyclic-cascade`（一致する行があっても断り、何も消さない）・`execute-delete-cyclic-cascade-matches-nothing`。

## 列コピーと読み取り

- ストアが持つのは行であってグラフではない。Put / Insert のスナップショットは列だけを写し取る（`InMemoryDataStore.CopyColumns`）。新規インスタンスへ `EntitySaveMetadata.AllProperties` を代入し、ナビゲーションはコンストラクタ既定のまま（コレクションは空・単一参照は null）。
  - 配列（`byte[]` のバイナリ列と、PostgreSQL の `integer[]` 等の配列列）と、内包 `byte[]` の VO は複製して共有しない。旧 `EntityBaseCore.Clone` の値意味論を列レベルで維持する（共有するとストアと呼び出し側が同じ配列を持ち、呼び出し側の書き換えでストアの行が黙って変わる）。
  - グラフごとの JSON 複製をやめた理由は 2 つ：(a) 子を複製した直後に捨てていたので、n ノードのグラフ保存が各ノードの部分木を複製する超線形コストだった。(b) 落とさないと、Include なし取得が RowState=Added の子を返し（SQL 版はナビ空）、その戻り値の再保存が子を二重 INSERT する。
  - 読みは Include が子行から組み立てるので影響なし。
- 読み取りも同じ列コピーで返す（`InMemoryDataStore.CopyRow`）。除外したバイナリ列は写さず、コンストラクタの値（未取得状態）のまま返す。JSON で丸ごと複製してから捨てると、捨てる blob も Base64 で往復して blob の数倍を割り当てる。
- ガード：`BinaryColumnInMemoryRuntimeTests.Read_DoesNotCopyExcludedBlob`（割り当て量）。mutation 実証済み。

## 一意制約の索引

- 多くの行をまとめて書く一意制約の検査は索引を引く（`InMemoryUniqueness.BuildIndex`）。一括挿入はストアの行を型ごとに 1 回索引にして、受け入れた行を足す。グラフ保存の公開は、合成した view を型ごとに 1 回索引にする。書く行ごとに全行と比べる形は行数の 2 乗で遅くなる。
- 単独の Insert / Update は 1 回の走査のまま。
- ガード：`InMemoryUniquenessScalingTests`（一意制約の列の getter の読み出し回数で固定）。mutation 実証済み。

## 論理の一意制約は断らない

- ストアは `[UniqueConstraint(IsLogical = true)]` を断らない（`InMemoryUniqueness` の構築で飛ばす）。実 DB（QuickER 版・EF Core・リモート）は DB に無い一意制約で書き込みを断らないので、インメモリだけが断ると実装先どうしで答えが割れる。
- 重複の事前チェック（`CheckUniquenessAsync`）は今までどおり論理の一意制約も数える。
- ガード：`CodegenCaseTests` の行 `code-logical-constraints-attribute-is-logical`（exec `in-memory-unique-constraints`）。mutation 実証済み。

## Save フックのインメモリの差分

共通の規則は `src/QuickER.Runtime/CLAUDE.md`「Save フック」。

- インメモリは擬似実装：バイナリはストアに書き、`ExecuteSql` は NotSupported。
- After 例外時もストアの変更は残らない。実トランザクションはないが、`InMemorySaveStaging` の copy-on-write で保存単位を all-or-nothing にする（全書き込みをステージングし、全フェーズ成功後に `Store.Publish` が一括公開するので、失敗した保存は一度もストアへ届かない）。
- After の `WriteBinaryColumnAsync` はステージング済みの行の上に積む。保存フェーズの更新と blob が同じ単位で公開される。
- After が直した行は、公開の前に `InMemorySaveStaging.Rewrite` がステージの行へ、変わった列だけを入れる（版は公開のときに 1 つだけ進む。After が blob を書いた行の blob は残す）。
- Save フックが書いた blob の版は、元から公開後のスナップショットから読み直す（`src/QuickER.Runtime/CLAUDE.md`「Save フックが無制限バイナリ列を書いたとき」）。

## 無制限バイナリ列（インメモリ）

共通の規則は `src/QuickER.Runtime/CLAUDE.md`「無制限バイナリ列の除外」。

- InMemory は完全パリティにする：読み取り複製の除外列 strip・更新ガード・射影は完全クローンから。
- 更新は除外列の blob を温存する。行ごと差し替える構造上、更新（＝置換前の行がある書き込み）では、「未取得状態のままの除外列」を前スナップショットから引き継ぐ（`UnboundedBinaryColumns.PreserveUnset`）。挿入は引き継ぎ元がなく全列書き込み（実 INSERT と同じ）。引き継がないと、ガードが通る正常系（GetById→編集→Update）で blob が黙って消える。
- `WithUnboundedBinary()` のときは strip なしの完全クローンを返す。射影のフォールバック経路（列抽出不能なセレクタ）も方言側と揃えてある。
- Stream の `length` の契約は、インメモリでは MemoryStream へのコピー元を `WithExactLength` 越しに読む。

## ナビゲーションを断る

- `InMemoryQueryExecutor` の `NavigationGuard` が、述語と並び替えのキーをコンパイルする前に、ラムダ引数から辿るナビゲーションを `NotSupportedException` で断る。
- ストアは行だけを持ち、保存行のナビゲーションは常に空。評価すると `x.Orders.Any()` が 0 件、`x.Customer == null` が全件を、黙って返してしまう。
- SQL 実行器側の同じ規則は `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」。
- ガード：`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の「ナビゲーションを使う条件・並び替えは NotSupportedException で断る」。mutation 実証済み（ガードを外す・並び替え側だけ外す）。
