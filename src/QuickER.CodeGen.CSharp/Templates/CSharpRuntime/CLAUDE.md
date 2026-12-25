# CSharpRuntime テンプレート

生成コードの正本（Scriban の部品 12 本）。`src/QuickER.Runtime*/Runtime*.g.cs` はここから再生成するパッケージ用ソースで、手で編集しない。

**部品を変えるときは、下の表の CLAUDE.md を先に読む**（ランタイムの規則は、表の部品ごとに決まったランタイムパッケージのフォルダに置いてあり、このフォルダを読んでも自動では読み込まれない。部品 12 本とフォルダは 1:1 ではなく、1 つの部品の規則が複数のフォルダにまたがることもある）。

## 部品の分割の規則

- `ScribanCSharpRenderer.LoadTemplate` が `CSharpTemplateParts.OrderedResourceNames` の固定順で部品を単純連結し、1 本のテンプレート本文へ戻して 1 回だけ解析する（Scriban の include は使わない）
- 各部品は分割前の連続した行の範囲そのもの。**並べ替え・境界での行の編集をしない**（連結結果が分割前とバイト完全一致であることが、生成コードのバイト一致の前提）
- 部品はすべて **CRLF 固定**（.gitattributes の `*.scriban text eol=crlf`）。連結順（番号順）と CRLF を崩さない
- テンプレートを変えたら固定フィクスチャ・パッケージ用ソース・公開 API の承認ファイルを再生成する（ルートの `CLAUDE.md` の「生成テンプレートと固定フィクスチャ」）

## 部品と読む CLAUDE.md

| 部品 | 読む CLAUDE.md | その部品で特に壊しやすいこと |
|---|---|---|
| `_00_HeaderAttributes.scriban` | `src/QuickER.CodeGen.CSharp/CLAUDE.md`「DB が値を作る列の書き込み除外」「DB 定義メタ属性」・`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「Include の応答は読んだ親だけを運ぶ」 | マーカー属性の emit を条件付きにすると、固定 infra が参照できずコンパイルできない |
| `_01_ValueObjects.scriban` | `src/QuickER.Runtime/CLAUDE.md`「値オブジェクト」「拡張シム層」・`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「除外した無制限バイナリ列を値として運ばない」「クライアントのアップロード」 | `Create`・`TryCreate`・`Validate` の本体は `ValueObjectBaseCore` に 1 回だけ置く。型ごとに写すと検証規則が割れる（各型は `New`＋`ValidateCore`＋フックだけを持つ） |
| `_02_Entities.scriban` | `src/QuickER.Runtime/CLAUDE.md`「グラフ保存」「拡張シム層」・`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない」・下の「基底のメンバーと同じ名前の宣言」 | 列の判定は `[Column]` の許可リスト。除外リストへ戻すと手書きプロパティが実在しない列になる |
| `_03_EditModelsAndMappers.scriban` | `src/QuickER.Runtime/CLAUDE.md`「EditModel のロード意味論と検証経路」・`src/QuickER.CodeGen.CSharp/CLAUDE.md`「EditModel と Mapper の生成」・下の「基底のメンバーと同じ名前の宣言」 | 確定値が正本。キャンセル・ロードで入力文字列から確定値を作り直すと秒未満・Kind が落ちる |
| `_04_RepositoryContractCore.scriban` | `src/QuickER.Runtime/CLAUDE.md`「Save フック」「トランザクション失敗経路」「接続を指定して行を読み書きする契約（ILocalRowStore）」・SQLite の側は `src/QuickER.Runtime.Sqlite/CLAUDE.md` の索引（特に `src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリ（外部キーと busy_timeout）」「接続ファクトリを包む型（ObservedSqlConnectionFactory）」「ローカルの行を読み書きする口（SqliteLocalRowStore）」「複数の文を 1 つのトランザクションで流す口（ISqlBatchExecutor）」「無制限バイナリ列のストリーミング」）・SQL Server の側は `src/QuickER.Runtime.SqlServer/CLAUDE.md` の索引（特に `src/QuickER.Runtime.SqlServer/CLAUDE.md`「BulkInsert のオプション」「SqlBulkCopy へ渡す値をサーバーの形へ合わせる」「行バージョンの読み戻しと版の回収」） | catch から素の Rollback を呼ぶと、完了済みトランザクションの例外が元の失敗を消す。`Create` を名前で引く 2 か所の 1 つ `ResolveFactory` の `FlattenHierarchy` を外すと、生値が黙って素通しされる（もう 1 か所は `_06`） |
| `_05_QueryPipeline.scriban` | `src/QuickER.Runtime/CLAUDE.md`「式の翻訳と NULL 補償」・SQL Server の側は `src/QuickER.Runtime.SqlServer/CLAUDE.md` の索引（特に `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」「式の翻訳（SQL Server）」「バイナリの比較」「time の列と範囲の外の TimeSpan」）・SQLite の側は `src/QuickER.Runtime.Sqlite/CLAUDE.md` の索引（特に `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」「式の翻訳（SQLite）」） | NULL 補償を外すと SQL・EF Core・インメモリで結果が割れる。IncludeLoader の 3 か所のキー正規化はそろえる |
| `_06_RemoteSaveInfraAndDI.scriban` | `src/QuickER.Runtime/CLAUDE.md`「グラフ保存」「rowversion による楽観排他」「更新できる列が無い表の UPDATE」・SQL Server の側は `src/QuickER.Runtime.SqlServer/CLAUDE.md` の索引（特に `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」「SqlBulkCopy へ渡す値をサーバーの形へ合わせる」「行バージョンの読み戻しと版の回収」「Save フックが書いた blob の版の読み直し」）・SQLite の側は `src/QuickER.Runtime.Sqlite/CLAUDE.md` の索引（特に `src/QuickER.Runtime.Sqlite/CLAUDE.md`「INSERT コマンドの使い回し」「列の値の読み戻し（ulong と decimal）」）・リモートのクライアントと JSON は `src/QuickER.Runtime.AspNetCore/CLAUDE.md` の索引（特に `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」） | EntitySaveMetadata の列集合を変えると、行バージョン・計算列・除外列の書き込み除外が黙って崩れる。`ResolveValueObjectReaderCore`（`Create` を名前で引くもう 1 か所）の `FlattenHierarchy` を外すと、高速経路が黙って `SetColumnValue` のフォールバックへ落ちる（もう 1 か所は `_04` の `ResolveFactory`） |
| `_07_InMemory.scriban` | `src/QuickER.Runtime.InMemory/CLAUDE.md` | ステージングの判定順（重複キー → 存否 → 版）とキーの比較器を崩すと、実 DB と結果が割れる |
| `_08_EfCore.scriban` | `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md` | `TrackGraph` へ戻すと Include して読んだ子の削除で親ごと消える |
| `_09_RemoteServer.scriban` | `src/QuickER.Runtime.AspNetCore/CLAUDE.md` | 分類の判定順と切断の扱いを変えると、切断が 400 / 500 に化けてログとフックが鳴る |
| `_10_Sync.scriban` | `src/QuickER.Runtime.Sync/CLAUDE.md`・`src/QuickER.Runtime.Sqlite/CLAUDE.md`「接続ファクトリを包む型（ObservedSqlConnectionFactory）」「ローカルの行を読み書きする口（SqliteLocalRowStore）」・HTTP の同期の口は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」「クライアントのアップロード」 | トリガーの `ON CONFLICT` はエンジンの列（`base_version`・`sw_seq` ほか）を名指ししない。名指しすると基準の版と持ち越した決定の印が消え、サーバーが知っている行を知らない行として送り直す（例外は主キーの変更の新しいキーの `applied_version` で、古いキーの値を写す）。エンジンの書き込みは適用中の印の中で行う |
| `_11_OpenApi.scriban` | `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「OpenAPI の説明書」「Include の応答は読んだ親だけを運ぶ」 | 直す対象は生成の型の表（WireTypes など）で判定する。アセンブリや名前空間で判定すると、同じアセンブリの利用者の型の説明書まで書き換える。生成の型の `additionalProperties: false` を外すと、ずれた名前・漏れた計算プロパティを通信の照合が赤にできない |

## 基底のメンバーと同じ名前の宣言

列・ナビゲーションから作る名前が、基底（`EntityBaseCore`・`EditModelBaseCore` ほか object まで）のメンバーと同じになっても、図を断らず、名前も変えない。
生成するコードは警告 0 でコンパイルでき、基底の状態を読み違えない。

- **宣言の側**（`_00` の関数 `hiding_modifier`・`hiding_warning_off`・`hiding_warning_on` を、`_02`・`_03` の宣言が通す）
  - 外から見える（公開・プロテクト）基底のメンバーを隠す宣言にだけ `new` を付ける。隠さない宣言へ付けると CS0109、付け忘れると CS0108（virtual なら CS0114）が利用者のビルドに出る
  - 基底の internal のメンバーと同じ名前は、`new` でなく宣言だけを `#pragma warning disable CS0108, CS0114` で囲む。見えるかは基底と同じアセンブリへ置くかで変わり、層別の出力は利用者が 1 つのプロジェクトにも別々のプロジェクトにも置けるので、生成の時点では決まらない
  - 変更フック `On{列}Changed` は `partial void` で `new` を付けられないので、基底の名前と同じなら同じ `#pragma` で囲む
  - ジェネリックのメソッドと `Finalize` は、同じ名前のプロパティを置いても隠した扱いにならないので、何も付けない
  - DbContext の DbSet も、名前が DbContext か object のメンバーと同じなら `new` を付ける（表 `saved_changes` の `SavedChanges` など。名前の正本は `GeneratedFixedMemberNames.DbContextBaseMembers`）
- **基底に `…Entity`・`…EditModel`・`…Mapper` で終わる名前のメンバーを置かない**（internal も）：その名前のクラスになる表（`applied_entity` など）で、生成コードの `nameof(AppliedEntity.Id)` がクラスでなく基底のメンバーに束縛され、コンパイルできない（CS1061）
- **読む側**：表ごとの生成コードが基底のメンバーを読むときは、基底の型を通す（`((EntityBaseCore)entity).IsAdded`・`((EditModelBaseCore)editModel).IsRemoved`・`EditModelBaseCore.BindingConversion.…`・`base.OnPropertyChanged(…)`）。派生の型で読むと、列 `is_added` の値で行の状態を判定する。型が合えばコンパイルは通り、読み込みと保存だけが黙って違う結果になる
- **反射で引く側**：列・ナビゲーションを `Type.GetProperty(名前)` で引かない。型の違う同名のプロパティが基底にあると `AmbiguousMatchException` になる。インメモリの一意制約は `[Column]` の付いたプロパティから、EF Core の主キーはモデルの `PropertyInfo` から、`IncludeGraph()` の木は `DeclaredOnly` で引く
- **EF Core のモデル**：基底のプロパティを外す `Ignore` は表ごとに決め、その表の列・ナビゲーションと同じ名前は外さない（`ListIgnoredBaseMembers`）。外すと、その列が保存も読み取りもされない
- **`RowState` だけは断る**：Mapper の状態の転送が名前で束縛するので、同じ名前の列は生成時エラーにする（`GeneratedFixedMemberNames.StateTransferReserved`）
- 基底の名前の正本は `GeneratedFixedMemberNames` の 5 つの名簿（Entity と EditModel それぞれの外から見えるもの・internal のもの、プロパティが隠さないもの）。基底にメンバーを足したら、名簿も足す。DbSet の名簿は EF Core の版を上げたときにも見直す
- ガード：`CodegenCaseTests` の行 `compile-base-member-names-*`（警告 0 のコンパイル・別プロジェクトの層別・パッケージ参照・EF Core のモデル）・`exec-base-member-names-state-read-from-base*`（行の状態の読み方）・`exec-base-member-names-stores*`（SQLite・インメモリ・EF Core の保存と読み取り）、`GeneratedFixedMemberDriftTests`（名簿と実際の基底の照合）
