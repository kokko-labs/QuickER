# QuickER.Runtime の詳細：保存の後の受け入れ

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### AcceptSaved

- EditModel が保存を受け入れるのは Mapper の `AcceptSaved` で、保存の後の Entity の状態を 1 行ずつ見て決める。`editModel.AcceptChanges()` の意味は変えない（保存を見ずに全部を受け入れる）。
  - 生成 `ApplyToEntity` の最後の `RememberApplied` が、EditModel に組み立ての記録 `BuiltRow`（作った Entity・組み立てた場所・確定値と入力の写し・付いていた子）を覚えさせる（Core の internal。読み込み〔`ApplyToEditModel`〕と受け入れで捨てる）。子は位置でなくこの対応でたどる（保存は削除した子をコレクションから外すので、位置ではたどれない）。
  - 覚えるのは保存用の組み立て（`includeRemoved: true`）だけで、表示用の組み立て（`false`）は記録を変えない（Mapper の `RememberApplied` の先頭の判定）。最後の保存用の組み立てが前の記録を置き換えるので、受け入れられるのは最後に組み立てたグラフだけ。表示用の組み立てが記録を置き換えると、保存したグラフの代わりに保存していない表示用の Entity（Added のまま）を見て、書いた行をフックが飛ばした行と取り違え、保存した変更が受け入れられずに残る。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の表示用の組み立て → 受け入れ）。mutation 実証済み（判定を外すと赤）。
  - Mapper の `AcceptSaved(editModel, entity)` は、EditModel が覚えている最後の保存用の Entity と違う Entity（参照の比較）を受けたら、何も受け入れずに契約を名指しした `InvalidOperationException` を投げる（覚えていなければ渡された Entity で受け入れる）。子は記録でたどるので、2 回目の保存用の組み立ての後に 1 回目の Entity で受け入れると、根は 1 回目の結果・子は 2 回目の Entity（保存していない Added のまま）を見て、書いた行をフックが飛ばした行と取り違える。黙って受け入れるとその食い違いが残る。コレクションの `AcceptSaved` は要素ごとに記録で引くので、この検査を持たない。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の保存用の組み立て → 受け入れ＝表明 6：投げて店は保存の結果のまま・HasGraphChanges と RemovedItems は受け入れる前のまま。続けて 2 回目の Entity〔保存していない〕で受け入れ直すと投げず、どの行も保存が飛ばした行の扱いで残る〔足して消した新しい行だけは去る〕）。mutation 実証済み（検査を外すと 8 群が赤・受け入れてから投げると 6 群が赤）。
  - 受け入れは、渡された保存に入った行だけを決着させる。入ったかは、行が覚えている Entity がその保存のものかで決め、入っていない行は状態も削除の追跡も変えない。捨てる新しい行としてコレクションから去らせるのも、組み立ての記録が無い・この保存に入った・最後の保存用の組み立てが外した（`BuiltRow.IsLeftOut`）のどれかに限る（コレクションの `IsNeverStored`）。広げると、1 行ずつ保存する画面で、ほかの保存を待つ新しい行の削除の予定まで忘れ、その保存が挿入した行が店に残る。
  - 組み立ての後に別の親へ移した行は、組み立てた場所（`BuiltRow.Place`）の受け入れが決着させる（コレクションは `AcceptBuilt` が `TakeBuilt` の記録で引く）。親ごと削除を保存した場所の下で組み立てて、ほかへ移した行は `SettleMovedRows` が決着させる。元の場所で削除が保存されていれば、店に行が無いので移した先で部分木ごと Added にし（`SettleTakenRow`。外してある行は消した行にし、削除の印のある行は移した先の一覧から外す）、書かれていれば読み戻す。移した先の別の保存の受け入れでは決着させない。
  - 保存が Entity に何をしたかは、Entity の状態と internal の印 `EntityBaseCore.IsKeptBySave` の 2 つで決める（状態だけでは、書いた後に After フックや利用者が印を付け直した行と、フックが飛ばした行を見分けられない）。
    - 印は 3 つの値を持つ：残した（`true`＝最後に組み立ててから、保存がこの行まで歩き、消しも飛ばしもしなかった）・消した（`false`）・まだ分からない（`null`）。「残した」は書いた行だけの印ではない（変更なしで歩いた行・Before が印を外して書かせなかった行にも付く）。
    - 付け外しは公開の内部部品 `GraphConsistency.SettleRow(row, isKept, isWritten)` の 1 つだけを通し、コミットの後の確定（直結の 4 か所が呼ぶ `GraphSaveOperations.Settle`・リモートの `RemoteSentGraph.Accept`）が呼ぶ。飛ばした行と歩かなかった行（カスケードしない保存の下・変更の無い根）は触らない。保存の始めには消さない：2 回目の保存が飛ばすか失敗したときに 1 回目を忘れると、次の保存が挿入し直すか偽の競合になる。「まだ分からない」へ戻すのは保存用の組み立て（`RememberApplied`）だけ。
    - 「消した」は、その行を挿入か更新で書いた保存（`isWritten`）だけが「残した」に変える。書かずに歩いた保存は、行が保存先にあるかを知らない。変えると、印を外してもう 1 度保存した消えた行が「変更なし」で画面に残り、知らせなしに失われる。
    - リモートの `isWritten` は送った状態（Added・Updated）で決める（応答は、どの行を書いたかを運ばない）。サーバーの Before が印を外して書かせなかった行も書いた行に数えるので、消した行をそうして送り直した形だけは、直結と答えが違う（クライアントは残した行と読み、画面へ戻した行を次の保存が書かない）。応答では見分けられない：どちらも「変更なし」と列の値で返り、件数（`Affected`）は、フックがほかの行を書かせれば同じになる。避け方は、書かせないフックが印を外す代わりに飛ばすと返すこと（どの実装先でも、次の保存が挿入する）。1 回目を先に受け入れるだけでは避けられない：Before が印を外した挿入は、直結でも「書くものは無い」行として「変更なし」で受け入れる。
    - 読むのは `EditModelBaseCore.OutcomeOf` の 1 か所で、答えは `SaveOutcome` の 4 つ：残した（`Kept`＝印が「残した」、または変更なしでまだ分からない）・消した（`Deleted`＝印が「消した」、または Removed でまだ分からない）・フックが飛ばした削除（`DeletionSkipped`）・届いていないかフックが書くのを飛ばした（`NotReached`）。飛ばした削除かだけは呼び出し側が言い、コレクションは親の Entity に残っているかで言うが、「消した」の印が勝つ（消した行を Entity のコレクションへ戻せるため）。写すと、消していない行を消えた行として受け入れるか、書いた行を挿入し直す。
    - 決着は、コレクションの要素・外した行・移した行・単一の子・根・行 1 つの受け入れのどれも `Accept(BuiltRow, SaveOutcome)` の 1 つを通す（消した行は `SettleDeleted`、残した行は `SettleKept`）。入口ごとに分けると、ほかの一覧が見せている行だけが店へ戻るなど、入口で答えが割れる。
    - 残した行の画面の状態は、Entity の状態と組み立ての後の画面の触り方で決まる。消す印はどちらの側でも勝ち、値の編集は残る。書かれなかった Added の行は Added のままで、次の保存が挿入する。

      | 印 | Entity | 画面は触らない | 値を変えた | 消す印 |
      |---|---|---|---|---|
      | 残した | Unchanged | Unchanged | Updated | Removed |
      | 残した | Updated | Updated | Updated（画面の値） | Removed |
      | 残した | Removed | Removed | Removed（取り消すと Updated） | Removed |
      | 残した | Added | Added | Added | Removed |
      | 消した | どれでも | 消えた行 | 消えた行 | 消えた行 |
      | まだ分からない | Unchanged | Unchanged | Updated | Removed |
      | まだ分からない | Updated・Added | 画面のまま（飛ばした行） | 同じ | 同じ |
      | まだ分からない | Removed | 消えた行 | 消えた行 | 消えた行 |

      フックが削除を飛ばした行は保存先に残っているので、「残した」か「まだ分からない」の列で読む。「残した」の行の削除の印は Entity の側が後から付けたものなので、その削除をフックが飛ばしても、画面へ戻した行は Removed になる（この印が無い版では Unchanged になる。コードの読みで、流してはいない）。

      消えた行は、画面に戻っていれば Added（次の保存が挿入し直す）、画面から外れていれば去る（次の保存は書かない）、根は Removed のまま。

      組み立ての後に画面で外し、受け入れの後に戻した行は Updated になり、Entity の側の Added の印は残らない（外してある印と「まだ無い」は同時に持てず、保存が書いた行は店にある）。店の行をほかの人が消していれば、次の保存は挿入し直さず `SaveConflictException`（NotFound）で断る。
    - ガード：`EditModelSaveRuntimeTestsBase`（印の表 `KeptShapes`・上の表 `TouchedAfterSave`・2 回の保存 `SavedTwice`・フックの印 `HookMarks` と `MarkedAgain`・消した行の印を外す `UndoneDeletions`・消した行をもう 1 度保存する `SavesAfterDeletion`・飛ばした削除 `SkippedDeletions`・外した行を 1 つだけ保存して行の側で受け入れる `RowsSavedAlone`・リモートだけ答えが違う形 `TakenOffRows` とその避け方 `WaysToSendDeletedRowAgain`。リモートは応答を待つ間 `TouchedWhileWaiting` も）、`BackendParityRuntimeTests` の `graph-kept-mark-of-row-shared-with-deletion`・`graph-kept-mark-of-row-shared-with-cascading-deletion`。
  - 残した行（`SaveOutcome.Kept`）は、列を読み戻して（`LoadSavedColumns`＝既定は `LoadColumns`。子のコレクションは作り直さない）上の表の状態にする。読み戻しを外すと、版が古いままで 2 回目の保存が偽の競合になり、Before フックが書いたキーも戻らない。
  - 組み立ての後・受け入れの前の変更（保存の間の編集・`MarkRemoved()`・`Remove()`）は、受け入れが残して次の保存が書く。
    - `RememberApplied` が確定値の写しを取り（列の表 `EditModelColumns`。BeginEdit の写しとは別の配列）、書いた行の受け入れは、読み戻しの前に写しと違う列（比べ方は setter と同じ `ConfirmedValueEquals`＝値オブジェクトは値・配列は参照・`DateTimeOffset` は時差まで）を控え、読み戻しの後に戻す。戻した列があれば Updated、組み立ての後に印を付けた行は `Removed` のまま（足して消した行は、店に行がある削除の印の行にする）、どちらでもなければ Unchanged。読み戻しは先に行の編集を打ち切る（値は戻さない）。
    - 入力文字列も組み立てのときの写しと違う列（序数の比較）を控え、確定値を戻して入力を確定値から作り直した後に、控えた入力をバインディングの setter で戻す（`RestoreEditsMadeSinceApplied`）。戻す前の確定値を覚え、戻した入力が違う値（比べ方は控えるときと同じ）に変換されたら、確定値を元へ戻して入力を確定値から作り直す（確定値が勝つ）。変換できない入力（変換のエラーと一緒に残る）と同じ値の別の綴り（100 に対する `100.0`）は打ったまま残す。違う値に変換される入力は、確定値より古い（保存のフックが列に別の値を書いた・後の編集が入力を変えずに値を変えた）。setter に任せると、利用者が上書きしていない値を古い入力が黙って戻す。
    - 組み立てのとき変換のエラーを持っていた列は、受け入れの時点でもまだ変換のエラーを持っていれば、入力が写しと同じでも控える入力に数える（写しの `AppliedValues.Unconverted`）。変換できなかった入力は変換した値を持たず、読み戻した値に負ける相手が無いので、組み立ての後に打ったものと同じく残す。保存する値は確定値（打つ前の値）のまま。数えないと、読み戻しが利用者の打った文字列と変換のエラーを黙って消す。
    - ガード：`table:EditModelScenarios` の em-row-edit の行 `accept-saved-input-same-value-hook-rewrites`・`accept-saved-input-derived-value`（違う値に変換される入力は確定値に負ける）・`accept-saved-input-same-value-keeps-spelling`・`accept-saved-input-unconvertible-keeps-error`（打ったまま残る対照）・`GeneratedRuntime/EditModelOps`（組み立ての前と、保存が投げた後の組み立て直しの前に打った変換できない入力＝表明 InputKept）。
    - コレクションの受け入れ（`AcceptBuilt`）は、組み立ての記録を全部引いて答え（`SaveOutcome`）を読み切ってから当てる（消した行の決着が下の行の記録を捨てるので、順に当てると後の判定が記録を読めない）。当てる順は、残した行でない行の決着 → 去る行を一覧と追跡から外す → 残した行の決着。残した行を先に読み戻すと、これから片づける親の下で組み立てた行へ、読み戻しの変更通知が余計に届く。印・追跡中の要素も、実体が書かれたなら読み戻して版を新しくし、外した要素の戻す状態（変えた印）を受け入れた状態にする（組み立ての前に印を付けて外した要素は除く）。
    - 保存用の組み立ての後に外した新しい行は、保存が挿入しうるので追跡する（`TrackRemoval`）。挿入されていれば追跡に残って次の保存が消し、されていなければ受け入れで去る（`RemovedItems` と `HasChanges` は受け入れまでこの行を含む）。保存が投げたときは追跡に残り、次の保存用の組み立てはこの行を入れず（Mapper の `CreateEntities` の `IsDiscardedNewRow` の絞り込み）、その保存の受け入れで去る。絞り込みを外すと、組み立て直したグラフが店に無い行の削除を持ち、EF Core のグラフ保存が断る。
    - 組み立ての後に差し替えた単一の子は、`ChildLink` が組み立てたときの子（`RememberBuilt`）を覚えていて、書かれていれば受け入れる。受け入れないと、版の古いその子を付け直した保存が同じ主キーの挿入か偽の競合になる。
  - 消えた親の下の行（`MarkSubtreeAdded`）は、親が戻るまで `Lost`（`BecomeLost`）、親が次の保存で挿入される所へ戻れば挿入の対象にする（`ReviveRowsBelow`）。自分の印を持つ子孫は、親が戻っても消した行のまま残す（`IsUnwanted`）。記録は捨てる（消えた行を書いた行と読ませない）。Added にすると、親を戻した保存が利用者の消した子孫を挿入し、下を前の状態のまま残すと、下の行が店に無いまま Unchanged で残る。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の編集・印・Remove を A＝組み立ての後・B＝受け入れの前に当てる列と、F＝保存が投げた後〔Before フックが投げる保存〕に当てて組み立て直す列と、段 4 の親の戻し。受け入れの後の表明 3〔HasGraphChanges〕は段 2 の手に依らず掛ける。受け入れの前の組み立ての削除は店にある行だけを名指す〔表明 7〕。投げた保存は店と HasGraphChanges・RemovedItems を変えない〔表明 8〕。既知の失敗は空）。判定役は EditModel の状態を読まず、自分の表（店と画面の意図）から期待を作る。mutation 実証済み（列を戻す・状態を決める・印の行を Removed のまま残す・足して消した印を外す・印と追跡中の書いた行の受け入れ・足して消した印の行のうち書いた行を残す判定（コレクションと単一の子）・戻した親の要素の子孫・差し替えた単一の子・組み立ての後に外した新しい行の追跡・戻す状態の更新を 1 つずつ戻すと、どれも 1〜8 群が赤。組み立て直しの絞り込みを外すと、新しい行の 3 群が F の Remove の列の表明 7 で赤）。根のコレクションの群（`customer-collection-saved`）が、Mapper のコレクションの受け入れと、削除を保存した要素を戻した後の子への手（MarkAdded・Remove）と、子孫の削除の印（注文・注文と明細）を流す。エンジンから届かない腕（戻した要素の単一の子）は、`EditModelOpSequenceNotGenerated` に Pending で宣言する。
  - Added・Updated のまま印が「まだ分からない」＝フックが飛ばした行は、状態を残す。
  - 削除した行（`SaveOutcome.Deleted`）の決着は `SettleDeleted` の 1 か所。もう要らない行は `SettleSavedDeletion` で「保存が消した」にし、消し方（印・外す・根・1 対 1 の子）に依らず Removed のままにする：行の編集を打ち切り、下の追跡を解き、親のある一覧か、ほかに誰も持たない一覧へ入れたときか `MarkAdded()` で、下の行ごと新しい行にする（`src/QuickER.Runtime/CLAUDE.row-state.md`「行の状態の控え（RowFacts）」）。外すと、`CancelEdit` が消えた行を保存済みの状態へ戻す。受け入れで Added にすると、別の一覧に残った行がその一覧の保存で店へ戻る。
  - フックが飛ばした削除は待ったまま残す。一覧の子は親の Entity のカスケードの子に残っているかで、単一の子は印が「消した」でないこと（`IsKeptBySave != false`）で見分ける。単一の子を消えたとみなすと、消えた単一の子は次の保存に載らないので、飛ばした行が二度と消えない。アプリが自分で消して `AcceptSaved` だけを呼んだ単一の子は印が無いので、次の保存がもう 1 度削除を送る。
  - 組み立ての後に削除を取り消した行（外した要素をコレクションへ戻す・`MarkRemoved()` を `CancelEdit` で戻す）を保存が消したときは、基底の `AcceptSaved` がその行と下の行を Added にする（`MarkSubtreeAdded`）。次の保存が挿入し直す。飛ばした削除かは呼び出し側が言う：Mapper の根の `AcceptSaved(editModel, entity, deletionSkipped)` は真偽値で、根のコレクションの `AcceptSaved(editModels, entities, deletionSkipped)` は Entity ごとの述語で受け（どちらも省略すると全部の削除を保存したとみなす）、子のコレクションは親の Entity のカスケードの子に残っているかで決める。Added にしないと、取り消した行が Unchanged のまま残り、店から消えたまま次の保存も書かない。
  - ガード：`table:EditModelScenarios` の行（受け入れの範囲＝`one-by-one-marked-stored`・`one-by-one-unsaved-new-row-leaves-with-its-own-save`・`rebuild-left-out-new-row-leaves`・`rebuild-left-out-tracked-new-row-leaves`、移した行＝`move-after-build-of-deletion-inserts`・`move-after-build-of-skipped-deletion-updates`・`move-after-build-other-parent-accept-waits`、削除の決着＝`single-below-deleted-root-mark-added`）と、`GeneratedRuntime/EditModelOps` の 2 回に分ける保存・受け入れの後の `CancelEdit` と `MarkAdded` の列。mutation 実証済み。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の取り消しの手〔コレクションへ戻す・`CancelEdit`〕を A・B に当てる列と、根を保存する群・単一の子でフックが削除を飛ばす形）。
  - 削除が保存に入った行（Entity が削除）の受け入れは、下のどのコレクションの削除の追跡も解く。削除を保存したときは（コレクションの `MarkSubtreeAdded`）、`Remove()` で外して追跡している行のうち組み立てに入っていたものを全部追跡から外し、部分木ごと消した行にする（`SettleTracked`＝コレクションが自分の要素の削除を受け入れるときと同じ。Added にすると、見せている一覧の保存が消した行を店へ戻す）。画面で `MarkAdded()` を付けてある行だけは、挿入の対象のまま残す。保存していない新しい行を捨てるとき（`ReleaseSetAsideRows(all: true)`）は、下で外した行を全部手放す：その保存は何も消していない。フックが削除を飛ばしたときは（`all: false`）、外して追跡している新しい行（`IsDiscardedNewRow`）だけを外す（削除した行の下には何も挿入していない。保存済みの行は店に残るので追跡に残す）。画面にある子（印の無い子）は変えない。コレクションの受け入れは、外して追跡している要素のうち削除を飛ばしたものも `SaveOutcome.DeletionSkipped` で決着させる（追跡には残る）。外すと、店に無い行（削除が消した子・入っていない新しい行）が親の `RemovedItems` に削除の追跡として残り、戻したときに挿入でなく削除の対象になる。
  - 印の要素がコレクションから去る入口は 2 つ（`AcceptBuilt`・`AcceptChanges()`）で、どちらも `TakeOutDeparted` を通す。入口ごとに写すと片方だけが取り残される。去った行は消した行なので、戻せば下の行ごと挿入する。保存していない新しい行は、去っても印を持ったままで、戻しても保存に入らない。
  - ガード：`GeneratedRuntime/EditModelAccepts`（消し方 × 受け入れの入口 × 下の行 × 戻し方の全積。既知の失敗の一覧 `EditModelPlaceKnownFailures` は空）・`GeneratedRuntime/EditModelOps`（孫の群で親を外し、組み立ての後に新しい明細を外し、親の削除を飛ばす保存と飛ばさない保存を受け入れる列と、段 4 の削除の印のある戻した要素の子の取り外し・受け入れで去った行の戻し〔段 3 が AcceptSaved と AcceptChanges の両方〕）。
- コレクションは 1 つのインスタンスを 1 回だけ持つ：`InsertItem`・`SetItem`（`Add`・`Insert`・`AddRange`・`InsertRange`・インデクサの代入）は先頭の `RefuseHeldElsewhere` の 1 か所で、同じインスタンスが別の位置にあれば位置を名指しした `InvalidOperationException` を投げ、何も変えない（追跡・Owner・状態のどれも）。`SetItem` は自分の位置（`allowedIndex`）だけを数えないので、要素をその位置へ置き直すのは断らない。範囲の操作（`AddRange`・`InsertRange`＝`InsertCheckedRange`）と初期の並びを受けるコンストラクタは、隣の `RefuseHeldOrRepeated` が並びを先に読み切って参照の辞書で 1 回だけ確かめ（すでに持つ要素と並びの中の重複）、当たれば何も入れずに断る。範囲の挿入は確かめた要素についてだけ `InsertItem` の検査を省き、CollectionChanged のハンドラが途中で要素を入れたら（`_insertions`）残りを 1 つずつの検査に戻す。通すと、同じ行を 2 回持つコレクションの保存・受け入れ・`RemovedItems` の意味が決まらない。範囲で 1 つずつ確かめると、n 個の `AddRange` が O(n²) になる。
  - ガード：`GeneratedRuntime/EditModelOps`（段 4 のコレクションにある要素の戻し＝断りと、断りの前後で店・HasGraphChanges・RemovedItems が同じ）。
- 除外した無制限バイナリ列がある図は、EF Core のリポジトリを生成しない構成でだけ、生成 Mapper の `LoadSavedColumns` が読み戻しの前に Entity の除外列を未取得の値へ戻す（NOT NULL の非 VO＝空配列・NULL 許容＝null・NOT NULL の VO＝`null!`）。外すと、保存した Entity を使い回した次の保存が更新ガードで止まる。
  - EF Core を生成する構成（QuickER 版と併せる構成も）では出さない。EF Core は全列を読み書きするので、戻すと次の保存が空の値で blob を黙って消す（併せる構成で blob を持つ EditModel を QuickER 版で保存すると更新ガードが断る＝docs に明記）。
- Added のまま削除の印を付けた行（`IsDiscardedNewRow`＝店にまだ行が無く、消す印か外してある印のある行。保存が消した行と、上の行と一緒に消えた行も同じに扱う）は、Entity のグラフに入れない（コレクションは `CreateEntities` の絞り込み・単一の子は `IsLeftOutOfSave`）。入れると、キーが未入力の行は `Required` で例外になり、キーのある行は存在しない行の削除になる。受け入れはその行をコレクションから外す（挿入し直さない。単一の子はナビゲーションに残る）。
- ガード：`EditModelSaveRuntimeTestsBase`（ConcurrencyFixture・7 シナリオ × インメモリ・リモート・SQL Server・EF Core の派生）、`BinaryColumnEditModelRuntimeTestsBase.AcceptSaved_NewRowWithBlobs_NextSaveKeepsStoredBlobs`（QuickER 版 SQLite とインメモリの派生）、`BinaryColumnEfCoreSqliteRuntimeTests.AcceptSaved_ThenSaveAgain_KeepsStoredBlobs`、`CodegenCaseTests` の行 `exec-accept-saved-excluded-binary-override-*`（QuickER 版だけ・インメモリだけでは出て、EF Core だけ・QuickER 版と併せる構成では出ない）、`CrudParityInMemoryRuntimeTests.EditModel_SingleChildAddedThenMarkedRemoved_IsLeftOutOfTheSave`。mutation 実証済み。
