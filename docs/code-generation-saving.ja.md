# 保存：EditModel・グラフ保存・フック・事前チェック

*[English](code-generation-saving.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [EditModel の保存ワークフロー](#editmodel-の保存ワークフロー)
- [グラフ保存（親子まとめて 1 回で保存）](#グラフ保存親子まとめて-1-回で保存)
- [Save フック（`ISaveHook`）](#save-フックisavehook)
- [重複の事前チェック（`CheckUniquenessAsync`）](#重複の事前チェックcheckuniquenessasync)
- [参照の事前チェック（`CheckReferencesAsync`）](#参照の事前チェックcheckreferencesasync)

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
- 渡した保存に入っていない行は、状態も削除の追跡も変わりません。
  1 行ずつ保存するときも、ほかの行は自分の保存を待ち続けます。
- フックが飛ばした子の削除は、削除待ちのまま残ります。
  `Remove()` した行は削除の追跡に、`MarkRemoved()` した行はコレクションに残ります。
  単一のカスケード子も `Removed` のまま残り、次の保存がもう一度削除を試みます。
- 削除した行の後始末は[行の削除](#行の削除-remove-と-markremoved)のとおりです。
  削除したルートは `Removed` のまま残ります。
  削除した単一のカスケード子も同じです。
- フックがルートの削除を飛ばしたときも、ルートは削除待ちのまま残り、次の保存がもう一度削除を試みます。
  削除が済んだかは、保存が Entity に残した記録で決まるので、渡す引数はありません。
- 削除が済んだとみなすのは、グラフ保存が消した行だけです。
  削除の印の行を自前の SQL・`DeleteAsync`・自分で書いた Repository で消したときは、`AcceptSaved` を呼んでも削除待ちのまま残るので、`editModel.AcceptChanges()` を呼んでください。
  Repository を生成せず、Entity と EditModel だけを生成した構成では、どの保存も自分で書いたものなので、いつもこの形です。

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
`DateTimeOffset` は、同じ瞬間でも時差が違えば編集です。
組み立ての後に差し替えた単一のカスケード子も、保存が書いたので受け入れます。
組み立ての後に取り消した削除だけは例外で、保存は行を消しています。
コレクションへ戻した行と、`MarkRemoved()` を `CancelEdit` で取り消した行は、その下の行と一緒に `Added` になり、次の保存がもう一度挿入します。
ルート・ルートのコレクション・子のコレクション・単一のカスケード子のどれも同じで、フックが削除を飛ばしたときだけは除きます。

**保存の後で Entity に加えた変更も、保留のまま残ります。**
After フックや自分のコードが、保存の残した Entity に入れた値と付けた印は、受け入れのときに EditModel へ移ります。
`MarkUpdated()` で印を付けた行は Updated に、`MarkRemoved()` で印を付けた行は `Removed` になり、次の保存が扱います。
画面でも同じ行を変えていれば画面の値が残り、削除の印はどちらが付けたものでも残ります。
同じ Entity を続けて 2 回保存してから受け入れたときも、2 回目が飛ばした行と失敗した行を、1 回目が書いた行として受け入れます。
保存が消した行は、その後に Entity の `RowState` を変えても、消えた行として受け入れます。
その行を画面へ戻していれば `Added` になり、次の保存が挿入します。
受け入れの前の別の保存が書き直した行だけは、残った行として受け入れます。

EditModel 自身の `AcceptChanges()` は保存を見ずに EditModel を受け入れます。
削除した行は `Removed` のまま、ほかの行はフックが飛ばした行も含めてすべて Unchanged にし、何も読み戻しません。
保存の後は `AcceptSaved` を使ってください。

**保存用に組み立てていない削除が残っていると、`AcceptChanges()` は例外を投げます。**
受け入れると削除の予定を忘れ、行が DB に残るためです。
`InvalidOperationException` が行を名指しし、何も受け入れません。
親のあるコレクションの `AcceptRemoved()` も同じです。

- 自前の SQL で保存するときも、`CreateEntity(editModel, includeRemoved: true)` で組み立てた Entity を書いてから受け入れてください。
- 確かめるのは、削除を組み立てたかどうかだけです。
  失敗した保存の後に呼ぶと、書けなかった変更と削除も受け入れてしまいます。
- 画面の選択を空にするだけなら、`Clear()` を使ってください。

**EditModel をロード・受け入れ・取り外しすると、行の編集は終わります。**
EditModel は `IEditableObject` を実装しています。
`DataGrid` の行の編集は `BeginEdit` で値を写し、`CancelEdit` で写した値へ戻します。
行の編集中かどうかは `IsEditing` で分かり、変わると `PropertyChanged` を上げます。
ロード（`ApplyToEditModel`）、保存が書いた行の `AcceptSaved`、`AcceptChanges()` は、写した値がもう行を表さないので、何も戻さずに行の編集を終わらせます。
削除を保存した行の `AcceptSaved` も、保存がその行と下の行を消しているので、それらの行の編集を同じく終わらせます。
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

**行の状態（`RowState`）は、次のように移り変わります。**

```mermaid
flowchart TD
  load(["読み込む"]) --> U
  make(["新しく作る"]) --> A

  subgraph s1["保存先に行がある"]
    U["Unchanged"]
    M["Updated"]
    D["Removed<br/>MarkRemoved() で印を付けた"]
    O["Removed<br/>コレクションから外した"]
  end

  subgraph s2["保存先に行が無い"]
    A["Added"]
    X["Removed<br/>保存せずに捨てる"]
  end

  subgraph s3["削除を保存した"]
    G["Removed"]
  end

  U -- "値を変える・別の親へ移す" --> M
  U & M -- "MarkRemoved()" --> D
  U & M -- "Remove()" --> O
  O -- "コレクションへ戻す" --> U & M
  A -- "MarkRemoved()" --> X
  X -- "MarkAdded()" --> A
  M & A -- "保存を受け入れる" --> U
  D & O -- "保存を受け入れる" --> G
  G -- "親のコレクションへ足す・MarkAdded()" --> A
```

- 保存先に行があるかどうかは、保存の結果だけが変えます。
  画面の操作が変えるのは、消すか・変えるか・どの親の下に置くかだけです。
- コレクションから外した行に `MarkAdded()`・`MarkUnchanged()`・`MarkRemoved()` を呼んでも、何も起きません。
  削除を取り消すには、コレクションへ戻してください。
  複製として挿入したいときは、戻した後に `MarkAdded()` を呼びます。
- 新しい行に付けた削除の印は、`MarkAdded()` でも `MarkUnchanged()` でも外れ、新しい行に戻ります。
  印を付けたままコレクションから外した行では、コレクションへ入れた後に呼んでください。
  外している間に呼ぶと何も起きず、ほかのコレクションへ入れても `Removed` のままで、保存は挿入しません。
- 削除を保存した行は、値を変えても、`MarkUnchanged()` を呼んでも、`RowState = RowState.Updated` を代入しても、`Removed` のままで保存されません。
  もう一度書くには、親のコレクションへ足し直すか、`MarkAdded()` を呼んでください。

**自己参照の表の行は、自分の下へは入れられません。**
行を、その行自身か、その行の下にある行の子にしようとすると、`InvalidOperationException` になって何も変わりません。
子の一覧への追加・差し替え・一覧ごとの代入と、1 対 1 の子への代入のどれでも同じです。
`Remove()` で外してまだ保存していない行も、次の保存が削除する行として元の親の下にあるとみなすので、子を外してから親をその子の下へ入れる入れ替えも断ります。
断られても、先に `Remove()` した行は削除待ちのままです。
同じインスタンスを元の一覧へ `Add` で戻せば削除は取り消され、戻さずに保存すると、その行は下の行ごと削除されます。
行をその下の行と入れ替えるには、全行を 1 つの一覧で読み（`mapper.CreateEditModels(await repository.GetAllAsync())`）、外部キーの列を書き換えて保存してください。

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

- `Remove()` で外した行は削除の追跡から外れ、`MarkRemoved()` でコレクションに残していた行はコレクションから外れます。
  どちらも `Removed` のままで、次の保存には入りません。
- 下の行も DB から一緒に消えたので、どのコレクションに見えていても `Removed` になります。
  その下で `Remove()` していた行の追跡も解かれます（フックが削除を飛ばしたときは除きます）。
- 親のコレクションへ足し直すと、下の行と一緒に `Added` になり、次の保存が挿入します。
  外す先の無いルートと単一のカスケード子では、`MarkAdded()` を呼びます。
  `MarkRemoved()` した子孫は挿入しません。
  後からその子孫に `MarkAdded()` を付けると、その下の行と一緒に挿入します。
- 削除したルートを画面に残したままもう一度保存しても、その行は書かず、消しもしません。
  ほかの人が同じキーの行を入れ直していても、触りません。

単一のカスケード子だけは外す先がありません。
削除を保存した後も `Removed` のままナビゲーションプロパティに残り、次の保存には入りません。
単一のカスケード子を消すには、いまの親のプロパティに置いたまま `MarkRemoved()` を付けて保存し、保存が確定してから null を代入してください。
先に null を代入すると削除にならず、行は DB に残ります。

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
捨てた新しい行の下にある新しい行も、上の行を戻すまで `Removed` になり、明細だけを並べたコレクションを保存しても挿入しません。

### 別の親への移動

保存済みの行は、元のコレクションから外して別の親のコレクションへ足すと、削除でなく移動として保存します。
外部キーの列も、新しい親のキーに書き換えてください。

```csharp
var line = from.OrderLines[0];

from.OrderLines.Remove(line);
to.OrderLines.Add(line);                  // 削除の予定は取り消される
line.BindingOrderId = to.BindingOrderId;  // 外部キーは自動では変わらない
```

足してから外しても、単一のカスケード子として別の親へ代入しても同じです。
外している間の編集と、行の下の子はそのまま残ります。

- 外部キーを直し忘れると、グラフ保存が行と両方の値を名指しした `SaveRefusedException` で断り、何も書きません。
  保存は外部キーの列を書くので、合わせずに通すと画面と DB で親が食い違います。
  移す順は問いません。
  単一のカスケード子の元の側を先に null にしても、同じ親を 2 本の外部キーで参照する行をその親の 2 つのコレクションの間で移しても断ります。
- 親と一緒でなく単独で読み込んだ行や、編集して単独で保存した行では、外部キーの直し忘れを知らせられないことがあります。
  行が元はどの親の下にあったかを、EditModel が知らないためです。
  ほかに保存する変更が無いと、例外も出ないまま何も保存されないので、外部キーを必ず直してください。
- 外部キーを書き換えずに移した行を元の親へ戻すと、ほかに変更が無ければ `Unchanged` に戻ります。
  外部キーを書き換えていれば、元の値へ書き戻しても `Updated` のままです。
- 移した先の親を捨てるか削除すると、移した行も消します。
  移した先が一度も保存していない新しい親なら、行は元の親の `RemovedItems` に入り、元の親の保存で消えます（[移した先の親を捨てたとき](#移した先の親を捨てたとき)を参照）。
- 両方のコレクションに入れたまま保存しても、書く前に断ります。
  元のコレクションから外せば、移動として保存できます。
- 親を持たないコレクション（外した行を並べるごみ箱の一覧など）へ足しても、削除の予定は残ります（[同じ行を見せる別のコレクション](#同じ行を見せる別のコレクション)を参照）。
- 元の親も削除するときは、両方を 1 回で保存するか、移した行を先に保存してください。
  元の親を先に削除すると、DB のカスケード削除が移す前の行も消すことがあります。

### 移した先の親を捨てたとき

保存済みの行を新しい親の下へ移してから、その親を保存せずに捨てると、移した行も一緒に消したことになります。

```csharp
var draft = new OrderEditModel();
customer.Orders.Add(draft);

from.OrderLines.Remove(line);
draft.OrderLines.Add(line);
customer.Orders.Remove(draft);  // line は from.OrderLines.RemovedItems に入る
```

消すのは、元の親（例では `from`）を含む保存です。
捨てた親をコレクションへ戻すと、この削除は取り消されます。
元のコレクションに同じ行を読み込み直してあれば、読み込み直した行のほうを残し、移した行は手放します。

**コレクションを空にする操作は、削除ではありません。**
`Clear()` とコレクションの差し替えは、画面を作り直すだけの操作です。
消したい行は、親を捨てる前に 1 行ずつ `Remove()` するか、`MarkRemoved()` を付けて保存してください。
次の形では、行は DB に残ります。

- 移した後に、元の親のコレクションか、捨てた新しい親のコレクションを `Clear()` した、または差し替えた。
- 元の親を保存しなかった、または元の親の削除を先に保存していた（DB のカスケード削除が消した行は除きます）。
- 新しい親を、どのコレクションにも入れないまま使わなくなった。
- 元の親が分からない行（単独で読み込んだ行など）を、一度も保存していない親か、削除の保存が済んで画面から外れた親の下へ入れて捨てた。
  保存先にある親の下へ入れたときは、その親を削除すると一緒に消えます。
- 単一のカスケード子を別の親へ移し、入れた先の親を捨てるか、削除した。
  `MarkRemoved()` を付けていても残ります。
- 親子を入れ替えて、元の親がその行の下に居る（自己参照の表）。

元のコレクションの外に同じ行を読み込み直してあるときは、次のようになります。

- 別の親のコレクションにあり、外部キーも書き換えてあれば、保存が両方を名指しして断ります。
- 行を見せるだけのコレクションにあれば、行は DB から消え、そのコレクションの表示だけが残ります。

### 同じ行を見せる別のコレクション

選んだ行や絞り込んだ行を画面に並べるために、同じ行を別のコレクションにも入れられます。

```csharp
var selected = new EditModelCollection<OrderEditModel>(customer.Orders.Where(IsUrgent));

selected.Remove(order);  // 選択から外れるだけで、customer.Orders には残る
```

どの行を保存・削除するかは、保存するコレクションごとに決まります。
保存したコレクションに見えている行は保存し、そのコレクションから外した行は削除します。

- `selected` から外した行は、`customer` を保存しても削除されません。
  `selected` そのものを保存すると、`selected` から外した行を削除します。
- `customer.Orders` から外した新しい行も、`selected` に残っていれば、`selected` を保存したときに挿入します。
  選択のコレクションを保存に使うなら、そちらからも外してください。
- 片方の保存で削除した行は、もう片方のコレクションに `Removed` のまま残ります。
  もう片方を保存しても DB には戻らず、保存を受け入れると、そのコレクションからも外れます。
  保存は `mapper.AcceptSaved`・`AcceptChanges()`・`AcceptRemoved()` のどれで受け入れても同じです。
- 削除した行の下の行も、DB から一緒に消えるので、ほかのコレクションでは `Removed` になります（明細だけを並べた一覧など）。
  上の行を親のコレクションへ足し直すか、`MarkAdded()` を付けると、下の行も `Added` に戻ります。
- その行をもう一度保存するには、親のコレクションへ足し直してください。
  下の行と一緒に挿入します。
  行を見せるだけのコレクションに残っている行では、`MarkAdded()` を呼びます。
- `AcceptChanges()` は、保存した後にだけ呼んでください（[EditModel の保存ワークフロー](#editmodel-の保存ワークフロー)を参照）。
  選択を空にするだけなら、`Clear()` を使ってください。

行の状態（`RowState`）を変えるのは、親のある行では親のコレクションだけです。
親を持たないコレクションは、その行を入れても外しても状態を変えません。
同じ行を同じ位置へ入れ直しても（`list[i] = list[i]`・同じ子の代入し直し）、行の状態と、ほかのコレクションの削除の予定は変わりません。
外した行をコレクションへ戻すと、外したことだけが取り消されます。
外す前の状態と、外している間に編集した値はそのまま残ります。

- どのコレクションにも居ない行に付けた印は、何もしません。
  削除の印は、戻した後に付けてください。
- ほかのコレクションにまだ見えている行に付けた印は、外したコレクションへ戻しても残ります。
  `MarkRemoved()` を付けて戻した行は、次の保存で消えます。
  残すには、戻した後に `MarkUnchanged()` を呼びます。
  編集した値も書くなら `RowState = RowState.Updated` を代入し、一度も保存していない行では `MarkAdded()` を呼びます。
- 保存先に在る行を `Added` にしたり、無い行を `Updated` にしたりすると、保存が断ります。
  保存先に在る行は `MarkUnchanged()` で、無い行は `MarkAdded()` で正しい状態へ直してから、変更か削除の印を付け直してください。

行の側の操作（`RemoveFromParent()`・`MoveToNext()` など）は、親のあるコレクションに働きます。
親が無ければ、行がまだ居るコレクションのうち、最後に入ったものに働きます。

- そのコレクションから外すと、前のコレクションに働くようになります。
  前のコレクションをアプリがもう参照していなければ、`RemoveFromParent()` は偽を返すことがあります。
- 用の済んだ選択のコレクションは `Clear()` してください。
  外した行を抱えたコレクションは、`Clear()` か保存の受け入れまで、その行が使われている間はメモリに残ります。

### 保存済みの行の主キー

保存済みの行の主キーは、画面で打ち直しても保存できません。
`Validate()` は偽を返して、その列の入力欄にエラーを付けます。
`includeRemoved: true` の組み立ては、型・列・元の値・今の値を名指しした `InvalidOperationException` を投げます。

保存は主キーで行を探し、`UPDATE` は主キーの列を書きません。
打ち直したキーで保存すると、主キーが変わる代わりに、そのキーを持つ別の行を書き換えるか削除してしまいます。

保存するには、次のどちらかにしてください。

- 元のキーへ戻す。
  読み込んだときに画面に出ていた文字列を打てば戻ります。
  DB が空白で詰めた固定長の文字列のように、入力の変換が端の空白を落とす値でも、空白を含む元のキーに戻ります。
- 行を削除し、新しいキーの行を足す。

断るのは、保存先に行がある EditModel です。
削除の印を付けた行・`Remove()` で外した行・`Unchanged` に戻した行も含みます。
複合主キーではどの列も対象で、大文字小文字だけの違いと、`DateTimeOffset` の時差だけの違いも打ち直しに数えます。
端の空白だけの違いは、入力の変換が落とすので数えません（EditModel の `CustomizeInputNormalization` を上書きして空白を残した列では数えます）。

新しい行と `MarkAdded()` を付けた行のキーは自由に変えられます。
表示用の組み立て（`includeRemoved: false`）は断りません。
`AcceptChanges()` は、保存を見ずにそのときのキーを保存済みのキーとみなすので、キーを打ち直した後に呼ばないでください。
EditModel を通さずに Entity のキーを書き換えて保存する場合は、元のキーが分からないので確かめません。

入力欄のメッセージは `EditModelMessages.StoredKeyEdited` で差し替えられます（[partial 拡張点](code-generation-extending.ja.md#partial-拡張点)を参照）。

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

## グラフ保存（親子まとめて 1 回で保存）

```csharp
var order = new OrderEntity { OrderId = 1000, CustomerId = 1 };
order.OrderLines.Add(new OrderLineEntity { OrderLineId = 5000, OrderId = 1000, ProductId = 100, Quantity = 2 });

order.MarkAdded(includeChildren: true);         // 保存がたどるのと同じカスケードで集約全体をマーク

var result = await orders.SaveAsync(order);     // RowState に従い INSERT / UPDATE / DELETE を 1 トランザクションで実行
```

`SaveAsync` は `SaveResult` を返します。
`Count` は保存が書いた行の数で、`Skipped` は Save フックが飛ばした操作の一覧です（[Before とスキップの意味論](#before-とスキップの意味論)を参照）。
`Deleted` は、保存が削除したエンティティの一覧です。
行が無かった削除は `Count` に数えませんが、そのエンティティは `Deleted` に入ります。
同じ保存のほかの削除に連れられて、外部キーの `ON DELETE CASCADE` で先に消えた行は、削除した行として `Count` に数えます。
ただし QuickER 版 Repository の SQLite と、行バージョン列の無い SQL Server の表では、次の行を数えないので、`Count` がその分だけ少なくなります。
トリガーが先に消した行、保存に入っていない行を挟んだ連鎖で消えた行、主キーが外部キーを兼ねる表の一部の行です。
どの場合も、行は正しく消えています。
外部キーの `ON DELETE` やトリガーで DB が自分で消した行は、`Deleted` に入りません。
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
After フックが、保存の消した子の印を外しても、子はコレクションから外れます。
子の状態は、フックが付けたままになります。
フックが新しい行の印（`MarkAdded()`）を付けた子だけはコレクションに残り、次の保存がもう一度挿入します。
コレクションに残したままだと、同じグラフを次に保存したときに、もう一度削除されます。
保存で残る親が、項目を外せないコレクション（配列や `ReadOnlyCollection<T>` など）に削除する子を持っていると、何も書く前に `SaveRefusedException` で断ります（こうした子は `List<T>` に持ってください）。
リモートで、サーバーの Save フックがそうした子に削除の印を付けたときだけは、保存が成功し、手元のコレクションに子が `Removed` のまま残ります（サーバーは子をいつもリストで受け取ります）。
同じグラフの次の保存は送る前に断られるので、その前に読み直してください。
Save フックが飛ばした子は削除されていないので、コレクションに残ります。
単一のカスケードの子は外れるコレクションが無いので、`Removed` のままナビゲーションに残ります。
保存が確定したら null を代入してください。
削除したルートの子孫はサブツリーごと消えたので、そのままにします。
どの実装先も同じで、Mapper の `AcceptSaved` が保存を受け入れたときの EditModel も同じ規則です（[行の削除](#行の削除-remove-と-markremoved)を参照）。

**ナビゲーションと外部キーは一致していなければなりません。**
グラフ保存は何かを書く前、Save フックを走らせる前に、保存する行を確かめます。
保存する行はルートとそのカスケードの子と、`CascadeDelete` のときは削除する行の下のすべての行です。
親のコレクションや単一のカスケードの子に持った子と、親への参照が保存の行を指す子は、外部キーにその親のキーを持っていなければなりません。
食い違えば、行の状態に依らず（変更の無い行も）、行・ナビゲーション・両方の値を名指しした `SaveRefusedException` で断り、何も書きません。
保存済みの行の文字列の外部キーは、大文字小文字と末尾の空白だけが親のキーと違っていても断りません。
DB の照合順序がその 2 つを同じ値とみなして受け付けた行だからで、外部キーは書かれた綴りのまま残します。
大文字小文字を区別する DB でも断らないので、`abc` の親の子を、外部キーを直さずに `ABC` の親のコレクションへ移して保存すると、子は元の親のまま残ります。
新しい行の外部キーは、親のキーと同じ綴りでなければなりません。
たとえば、2 人の上司を含む保存で、部下を 2 人目の上司のコレクションへ移し、部下の `Manager` を 1 人目のままにすると断られます。
`Manager` を新しい上司に変えるか、null にしてください。
自己参照の表でも、親が別の表でも同じです。
削除する子は確かめません。
外部キーが未設定（null・0・空文字列か、それらを持つ値オブジェクト）の新しい子（`Added`）は、代わりに親のキーを受け取ります。
キーを埋めるのは、親の Before の後、子の Before の直前なので、親の Save フックが決めたキーが子に届きます。
保存が失敗すると、保存が埋めた外部キーは未設定に戻ります（その後にフックやコードが別の値に変えていれば、その値を残します）。
外部キーが未設定のまま 2 つの親に持たれた子は、どちらの子か決められないので断ります。

**同じ行を 2 つのインスタンスで変更すると断ります。**
2 つの Include がそれぞれ同じ行を読んだときのように、グラフは同じ行を 2 度持つことがあります。
そのうち 2 つのインスタンスが、行を 2 度書くことになる変更を持てば、`SaveRefusedException` で断ります。
片方のインスタンスを削除し、同じキーのもう片方を足すのは置き換えなので、そのまま保存します。
削除する行の下の新しい行は書かないので、変更に数えません。
変更を持つインスタンスが 1 つだけなら、それを書きます（EF Core は変更の無いインスタンスを追跡しません）。

**変更を持つ同じインスタンスに 2 つの道で届くと断ります。**
同じインスタンスが保存の 2 つのコレクションに入っていることや、複数のルートの保存の一覧に 2 回渡されることがあります。
そのインスタンス自身が変更（新しい行・更新・削除）を持てば、道ごとに行を書くことになるので、行を名指しした `SaveRefusedException` で断ります。
1 回の `GetAllAsync` で読んだ行を外部キーでつないだグラフや、自分の `DbContext` の追跡ありのクエリで読んだグラフは、この形になることがあります（生成したリポジトリの `Include` は、置き場所ごとに別のインスタンスを返します）。
保存の前に、片方のコレクションからその行を外してください。
変更の無いインスタンスに 2 度届くのは、そのまま保存します。
ただし、その下に変更を持つ行があれば、同じく断ります（道ごとにインスタンスの下を歩き直し、その行を道の数だけ書くことになるため）。
2 つの道がどちらもそのインスタンスを削除する（削除する 2 つの親のコレクションに入っている、など）ときも、削除を 2 回書くことになるので断ります。

**自己参照の表の行は、自分の下に自分を持てます。**
1 回の `GetAllAsync` で読んだ行を外部キーでつなぐと、自分か、自分の下の行を親に持つ行は、自分の下に自分を持ちます。
グラフ保存と `MarkAdded(includeChildren: true)` は、自分の上にある行へ戻らないので、その行も下の行も変更が無ければ、ほかのグラフと同じように保存します。
どれかが変更を持てば、その行に 2 つの道で届くので、上と同じく断ります。
保存の前に下のコレクションから自分を外すか、`CascadeSave = false` でその行だけを保存してください。

どの実装先もこれらを確かめ、リモートのクライアントはグラフを送る前に確かめます。

### 保存の流れと書く順

保存は、グラフを確かめ、Before フックを全部呼び、もう一度確かめてから、1 つのトランザクションで行を書きます。

<!-- flow-diagram: graph-save-flow -->

```mermaid
flowchart TD
  check["グラフを確かめる"]
  before_write["Before フック：新しい行と更新する行（親が先）"]
  before_delete["Before フック：削除する行（子が先）"]
  check_again["フックが変えたグラフを確かめる"]
  subgraph tx["1 つのトランザクション"]
    order["書く順を決める"]
    write["行を書く"]
    after["After フック：書いた順にまとめて"]
    rewrite["After が変えた列を、もう一度書く"]
    commit["コミットする"]
  end
  local["手元の行を更新する（状態・行バージョン・削除した子の取り外し）"]
  undone["途中で失敗したら、全部を取り消す（行の状態は保存の前のまま）"]
  check --> before_write --> before_delete --> check_again --> tx --> local
  order --> write --> after --> rewrite --> commit
  tx -.-> undone
```

どの実装先も、行を全部書き終えてから After フックを呼びます。

**書く順は保存が決めます。**
行をどの順で渡すかを気にする必要はありません。
保存は次の 3 つを守ります。

1. 新しい行と、代替キー（外部キーが参照する一意な列）を変える行は、新しい値を指す行より先に書く。
2. 主キーか一意な値を手放す行は、その値を取る行より先に書く。
3. 行の削除と代替キーの変更は、古い値を指すのをやめる行より後に行う。

3 つを全部は守れない保存は、DB が受け付けなければ断られ、何も書かれません。
2 行の一意な値の入れ替えがその例なので、2 回の保存に分けてください。
インメモリ Repository は、この入れ替えを受け付けます。

順を決めるために、どの実装先も、手放す値か指す値がほかの行にかかわる行だけ、保存先の行を読みます。
1 行だけの保存と、追加だけの保存は何も読みません。
削除する行の値は、保存先の行の値で比べます。
値を変えてから削除の印を付けた行でも、保存先の行が元の値を持っているためです。
文字列は、大文字小文字と末尾の空白を区別せずに比べます。

次の点は、書く順では補えません。

- null を含む一意な値は、受け渡しとみなしません。
  SQL Server の一意制約は NULL を 1 つしか許さないので、同じ保存で削除する行の NULL を取る新しい行は、断られることがあります。
- 変更の無い行を DB が連鎖の削除（`ON DELETE CASCADE`）で消すことは、保存からは見えません。
  その行の一意な値を取る行は、削除より先に書かれて断られることがあります。
  その行を指すのをやめる行は、削除より後に書かれて断られることがあります。
  消える行にも削除の印を付けてください。
- EF Core 版 Repository は、変わった代替キーをほかのどの文よりも先に書きます。
  代替キーを変え、同じ保存で古い値を指す行を別の行へ向け直すと、外部キーに断られます。
  1 回目の保存で行を向け直し、次の保存で値を変えてください。
  代替キーを手元で変えてから削除の印を付けた行も、その行を指すのをやめる行や、元の値を取る行と一緒に保存すると、断られることがあります。
  削除する行の代替キーは変えないでください。
- 断られる理由が 2 つ以上ある保存では、実装先で報告する失敗が違うことがあります。
  どちらでも、保存は何も書きません。

**1 回では保存できない形が 1 つあります。**
行を削除し、その行の一意な値を取る新しい行を足し、削除する行を指していた行を新しい行へ向け直す形です（親を、同じ値の新しい親に置き換えて子を移すなど）。
外部キーが `NO ACTION` だと、新しい行を先に書けば一意制約に、元の行を先に削除すればまだそれを指している行の外部キーに断られます。
一時的な値を挟んで、3 回の保存に分けてください。
1 回目で新しい行を一時的な値で足して行を向け直し、2 回目で元の行を削除し、3 回目で新しい行に値を入れます。
インメモリ Repository は外部キーを検査しないので、1 回の保存でも受け付けます（[テスト用インメモリ Repository](code-generation-backends.ja.md#テスト用インメモリ-repositorygenerateinmemoryrepositories)を参照）。

### TransactionScope で囲んだ保存

囲みが巻き戻った後に行を画面へ出すなら、読み直してください。
読み直さずに同じ行を使い続けたときの動きは、実装先で違います。

| Repository | 囲みが巻き戻ると |
|---|---|
| QuickER 版（SQL Server） | 保存は取り消され、手元の行は保存の前の姿へ戻る |
| QuickER 版（SQLite）・インメモリ・リモート | 囲みに加わらないので、保存は残り、手元の行も保存した後のまま |
| EF Core 版（SQL Server） | 保存は取り消されるが、手元の行は保存した後のまま。行を読み直す |

EF Core 版には、囲みの中で断られる保存があります。
SQLite では、どの読み書きも `InvalidOperationException` になります。
SQL Server では、フックのある保存と、更新と削除の混ざる保存が `InvalidOperationException` になります。

[双方向同期](code-generation-sync.ja.md)は、囲みの中では始めに `InvalidOperationException` で断ります。

**QuickER 版（SQL Server）の行は、次のように戻ります。**

- 追加した行は `Added` に、更新した行は `Updated` に、削除した行は `Removed` に戻ります。
  次の保存が、同じ変更をもう一度書きます。
- 行バージョンと、保存が埋めた外部キーは、保存の前の値に戻ります。
- 削除してコレクションから外れた子は、元の位置に戻ります。
- 保存の後に自分で変えた値と、付けた削除の印は残ります。
- 保存で削除した行に `MarkAdded()` を付けていたら、DB に行が残っているので `Updated` になります。
  主キーを変えて付けていたら、別の新しい行なので `Added` のままです。

行が戻るのは、囲みが終わった後で、`RowState`（`IsAdded` なども同じ）を読むか、行をもう一度保存する時です。
`ToJson()`・`Clone()`・EditModel の組み立てでも戻ります。
削除した子がコレクションに戻るのは、`RowState` を読んだ時ではなく、保存・`ToJson()`・`Clone()`・EditModel の組み立ての時です。

そのため、次の値は巻き戻る前のまま見えます。

- `RowState` より先に読んだ行バージョン。
  そのまま保存すれば、正しい版に直して書きます。
  読んだ値をほかの行や別の処理へ渡して書くと、古い版なので競合になります（直接の `UpdateAsync` は、行がもう無ければ `false` を返します）。
  ほかの人の変更を黙って上書きすることはありません。
- 保存や `ToJson()` より先に読んだ子のコレクション。
  削除した子が抜けています。
- 囲みが巻き戻る前に、変数へ取り出した子の一覧。
- `RowState` より先に読んだ、保存が埋めた外部キー。
- 囲みが巻き戻る前に写した値（DTO・`Clone()` の結果・`SaveResult`・`AcceptSaved` を済ませた EditModel など）。

囲みが時間切れになると、中のコードがまだ動いている間に行が戻ることがあります。

QuickER 版（SQL Server）の保存は、囲みの分離レベルに依らず `READ COMMITTED` で動き、同じ囲みの後の読み書きも `READ COMMITTED` になります。

**`AcceptSaved` は、囲みを確定させてから呼んでください。**
先に呼ぶと、巻き戻った後も EditModel は保存済みのまま残り、次の保存はその編集を送りません。

```csharp
var order = mapper.CreateEntity(editModel, includeRemoved: true)!;

using (var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
{
    await orders.SaveAsync(order);
    await stocks.SaveAsync(stock);
    scope.Complete();
}

// 確定した後なので、画面の行を保存済みにしてよい
mapper.AcceptSaved(editModel, order);
```

### 通る保存と断られる保存

保存が断るのは、次の 3 つの時です。
どの時に断っても、保存は何も残しません。

- フックを呼ぶ前：グラフの形だけで、保存できないと分かる
- Before フックを全部呼んだ後：フックが変えたグラフを保存できない
- 書き始めた後：DB が断る、行が無いか版が違う、After フックが主キーを変えるか例外を投げる

緑の枠と ✓ は通る形、赤の枠と ✕ は断る形、黄の枠と → は次の保存まで残る形です。

フックを呼ぶ前に断る形です。

<!-- flow-diagram: graph-save-before-hooks -->

```mermaid
flowchart LR
  start["保存を呼ぶ"]
  twice["✕ 変更のある同じインスタンスが、グラフの 2 か所にある"]
  two_changed["✕ 同じ行の 2 つのインスタンスに変更がある"]
  two_parents["✕ 外部キーが未設定の新しい子を、2 つの親が持つ"]
  mismatch["✕ 子の外部キーが、子を持つ親のキーと違う"]
  fixed_list["✕ 残る親の、行を外せないコレクション（配列など）に、削除する子がいる"]
  asked["✓ Before フックを呼ぶ"]
  nothing["何も書かず、フックも呼ばない"]
  start -- "どれにも当てはまらない" --> asked
  start --> twice --> nothing
  start --> two_changed --> nothing
  start --> two_parents --> nothing
  start --> mismatch --> nothing
  start --> fixed_list --> nothing
  classDef saved stroke:#2da44e,stroke-width:3px
  classDef refused stroke:#cf222e,stroke-width:3px
  class asked saved
  class twice,two_changed,two_parents,mismatch,fixed_list refused
```

Before フックを呼んだ後に断る形です。

<!-- flow-diagram: graph-save-after-hooks -->

```mermaid
flowchart LR
  before["Before フックを全部呼ぶ"]
  unmarked["✕ まだ聞いていない新しい行か更新する行の印を、フックが外した"]
  rekeyed["✕ 保存済みの行の主キーを、フックが変えた"]
  both["✕ フックの印で、同じ行を更新もし、消しもすることになった"]
  fixed_list_after["✕ フックが、行を外せないコレクションの子に削除の印を付けた"]
  names_deleted["✕ 新しい行か、外部キーを変えた行が、同じ保存で消す行を指す"]
  nothing_written["何も書かない"]
  write["行を全部書いてから、After フックを呼ぶ"]
  changed_in_after["✕ After が、主キーか、除外した無制限バイナリ列の値を変えた"]
  failed["✕ DB が断る、行が無いか版が違う、After が例外を投げる"]
  undone["書いた分も全部取り消す"]
  saved["✓ 保存できる"]
  later["→ 次の保存まで残る"]
  before -- "どれにも当てはまらない" --> write
  before --> unmarked --> nothing_written
  before --> rekeyed --> nothing_written
  before --> both --> nothing_written
  before --> fixed_list_after --> nothing_written
  before --> names_deleted --> nothing_written
  write --> saved
  write --> changed_in_after --> undone
  write --> failed --> undone
  saved -- "保存が通り過ぎた後に付いた印" --> later
  classDef saved stroke:#2da44e,stroke-width:3px
  classDef refused stroke:#cf222e,stroke-width:3px
  classDef later stroke:#bf8700,stroke-width:3px
  class saved saved
  class unmarked,rekeyed,both,fixed_list_after,names_deleted,changed_in_after,failed refused
  class later later
```

DB が断ったときの例外は、DB のプロバイダの例外です（EF Core では `DbUpdateException` か、書く順の循環を示す `InvalidOperationException`）。
行が無いか版が違うときは `SaveConflictException` です。
それ以外の断る形はどれも `SaveRefusedException`（`InvalidOperationException` の派生型）で、何も保存されていません。
文が行と直し方を名指しし、`Rows` が、文に出る行の一覧を持ちます。

**同じ保存で消す行を、新しく指すと断ります。**
新しい行と、この保存で外部キーを変えた行が、対象です。
書いた行が連鎖で消えるか、入れた外部キーが NULL に戻るか、DB に断られるかのどれかになるためです。
消す行と同じキーの行を同じ保存で足すときは、その新しい行を指すので通します。
前から指している行は、外部キーの `ON DELETE` に任せます。
論理の外部キーは DB が検査しないので、対象にしません。
大文字小文字か末尾の空白だけが違う綴りで消す行を指すと、保存は気付かず、DB の照合順序に従います。
外部キーは、親のキーと同じ綴りで入れてください。

**同じ行を、1 回の保存で更新もし、消しもすることになる形は断ります。**
例外は、保存がその行を通り過ぎた後に付いた印で、次の保存まで残ります。

例です。注文と明細は親と子で、注文は一意な伝票番号と、元の注文を指す外部キーを持ちます。

<!-- save-table: examples -->

| すること | 結果 | 直し方 |
|---|---|---|
| 注文 A を消し、同じ主キーの新しい注文を足す | ✓ | |
| 注文 A を消し、A の明細を注文 B へ移す | ✓ | |
| 注文 A を消し、A を元の注文として指す新しい注文を足す | ✕ 書く前 | 残る注文を指すか、A を消さない |
| 注文 A を消し、同じ主キーの新しい注文と、その新しい明細を足す | ✓ | |
| 注文 A を消し、同じ主キーの新しい注文に、A の保存済みの明細を付ける | △ 外部キーと実装先で違う | 注文を置き換えずに、読んだ注文の値を変えて保存する |
| 注文 2 件の伝票番号を入れ替える | ✕ DB が断る（インメモリは通す） | 2 回の保存に分ける |
| 消す注文 A の伝票番号を新しい注文が取り、A の Before が削除を飛ばす | ✕ DB が断る | A を残すなら、新しい注文に別の番号を付ける |
| 明細の Before が、まだ聞いていない注文の印を `MarkUnchanged()` で外す | ✕ Before の後 | 書かない行は、その行の Before で `Skip` を返す |
| 新しい注文の Before が、自分の印を `MarkUnchanged()` で外す | ✓ 注文は書く | 書かないなら `Skip` を返す |
| 新しい注文の Before が、注文の主キーを決める | ✓ 明細の外部キーにも入る | |
| 保存済みの注文の Before が、注文の主キーを変える | ✕ Before の後 | 古い注文を消し、新しい注文を足す |
| 同じ注文を 2 回読み、片方を更新し、もう片方を消す | ✕ フックの前 | 変更を 1 つのインスタンスにまとめる |
| 片方を更新し、Before がもう片方に削除の印を付ける | ✕ Before の後 | 変更を 1 つのインスタンスにまとめる |
| 片方を更新し、After がもう片方に削除の印を付ける | → 削除の印は次の保存まで残る | もう一度保存する |

### 追加・更新・削除が重なるときの早見表

✓ は通る、✕ は断る、→ は次の保存まで残る、△ は条件で変わることを表します。
✕ の後ろは、断る時です。

**同じ行の 2 つのインスタンス**

どちらを先に渡しても同じです。

<!-- save-table: same-row -->

| 片方＼もう片方 | 追加 | 更新 | 削除 | 変更なし |
|---|---|---|---|---|
| **追加** | ✕ フックの前 | ✕ フックの前 | ✓ 行を置き換える | ✕ DB が断る |
| **更新** | ✕ フックの前 | ✕ フックの前 | ✕ フックの前 | ✓ 更新する |
| **削除** | ✓ 行を置き換える | ✕ フックの前 | ✕ フックの前 | ✓ 削除する |
| **変更なし** | ✕ DB が断る | ✓ 更新する | ✓ 削除する | ✓ 何も書かない |

行を置き換える保存の `Count` は、EF Core 版だけが 1 で、ほかは削除と追加の 2 です。
同じキーの行が保存先に無いときは、削除は何もせず、新しい行が残ります。
EF Core 版はこの削除を競合として報告します（[行の削除](#行の削除-remove-と-markremoved)に書いた、行なし削除の非対称）。

片方のインスタンスは変更が無く、Before がそれに削除の印を付けたときは、次のとおりです。

<!-- save-table: same-row-marked-by-hook -->

| 印が付いた時＼もう片方 | 更新 | 変更なし |
|---|---|---|
| **保存がその行を通り過ぎる前** | ✕ Before の後 | ✓ 削除する |
| **通り過ぎた後** | → 削除の印は次の保存まで残る（更新は書く） | → 削除の印は次の保存まで残る |

**親と、親のコレクションにいる子**

`CascadeSave` と `CascadeDelete` は既定の `true` です。

<!-- save-table: parent-and-child -->

| 親＼子 | 追加 | 更新 | 削除 | 変更なし |
|---|---|---|---|---|
| **追加** | ✓ 両方を足す | ✓ 親を足し、子を移す | ✓ 親を足し、子を消す | ✕ フックの前 |
| **更新** | ✓ 親を更新し、子を足す | ✓ 両方を更新する | ✓ 親を更新し、子を消す | ✓ 親だけを更新する |
| **削除** | ✓ 親を消す。**新しい子は書かない** | ✓ 両方を消す | ✓ 両方を消す | ✓ 両方を消す |
| **変更なし** | ✓ 子を足す | ✓ 子を更新する | ✓ 子を消す | ✓ 何も書かない |

消す親の下の新しい子は、例外も出さずに書かれません。
その子の Before フックは削除として走り、子は `Added` のまま残ります。
残したい子は、残る親へ移してから保存してください。

足す親の下に置いた変更の無い子は、保存先ではまだ元の親を指しているので断ります。
子を移すときは、外部キーを新しい親のキーに変え、`MarkUpdated()` で印を付けてください。
外部キーだけを変えて印を付けないと、親だけを足して通り、子は元の親のまま残ります。

**同じ保存で消す行を、その行の外から指す行**

<!-- save-table: deleted-row-named -->

| 指す行 | 新しい行 | この保存で外部キーを変えた行 | 前から指している行 |
|---|---|---|---|
| **答え** | ✕ 書く前 | ✕ 書く前 | △ 外部キーの `ON DELETE` のとおり |

インメモリ Repository は外部キーを持たないので、前から指している行の値をそのまま残します。

**主キーか一意な値の受け渡し**

どちらを先に渡しても同じです。

<!-- save-table: handover -->

| 値を持つ行＼取る行 | 追加 | 更新 |
|---|---|---|
| **削除** | ✓ 値を取る | ✓ 値を取る |
| **更新** | ✓ 値を取る | ✓ 値を取る |
| **手放さない** | ✕ DB が断る | ✕ DB が断る |

保存済みの行の主キーは変えられないので、主キーを受け渡せるのは、削除する行から追加する行へだけです。

EF Core 版 Repository の置き換え（行を消し、同じ主キーの行を足す保存）では、置き換えた行に保存先の古い値が残ったり、新しい行に付けて値を変えた子が、断られずに消えたりすることがあります。
EF Core では置き換えずに、読み込んだ行の値を変えて保存してください。
EF Core の文の順は [EF Core モード](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)に書きました。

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

    // 全部の行を書いた後・コミット前。context は同一トランザクションに参加する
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
基底の型で登録したフック（`ISaveHook<EntityBase>`）は、どのテーブルの行でも呼ばれます。
テーブルのフックを先に、基底の型のフックを後に呼び、テーブルのフックが操作をスキップすると、基底の型のフックは呼びません。
Before / After が投げた例外はそのまま伝播し、Save 全体がロールバックします。
実トランザクションを持つ実装先はトランザクションで巻き戻し、インメモリはそもそも書き込みを公開していません（後述）。

**対象は `SaveAsync`（単一・複数の両形態）だけです。**
低レベル API である `InsertAsync` / `UpdateAsync` / `DeleteAsync` の直接呼び出しと `BulkInsertAsync` は、フックを素通りします（発火しません）。

### Before とスキップの意味論

Before は、保存が最初の行を書く前に、保存するすべての行について走ります。
`SaveHookDecision.Skip` は、そのエンティティの操作 1 件のみをスキップします（他の行は続行）。
保存は、スキップした操作を `SaveResult.Skipped` に、フックを呼んだ順に `SkippedOperation` で知らせます。
`SkippedOperation` は、エンティティ、そのキー、操作、`Skip` に渡した理由（そのまま。渡さなければ `null`）、断ったフックの型の名前を持ちます。
リモートの Repository はフックの型の名前を運ばないので、そこでは `HookTypeName` が `null` です。
サーバーのフックが足した行を別のフックがスキップしたときは、クライアントがその行を持たないので、`Skipped` には載せず、件数だけを `SaveResult.UnsentSkippedCount` で知らせます（直結では、足した行も `Skipped` に載り、この件数は 0 です）。
保存は成功しているので、送り直す必要はありません。
`bool` からの変換は無いので、前の版向けに書いたフックは、全行を飛ばすのでなくコンパイルで止まります。
スキップされた行は After が呼ばれず、`RowState` も据え置かれます。
Before がエンティティへ書いた値は、行をスキップしても削除しても残ります（どの実装先でも、リモートでも同じです）。
そのため Mapper の `AcceptSaved` はスキップされた挿入・更新の EditModel をそのまま残し、次の保存でもう一度試します（[EditModel の保存ワークフロー](#editmodel-の保存ワークフロー)を参照）。
コレクションの子の削除をスキップした場合も、子は親のコレクションに残るので、削除待ちのまま残ります。
単一のカスケード子の削除をスキップした場合も、EditModel は `Removed` のまま残り、次の保存がもう一度削除を試みます。
ルートの削除をスキップした場合も、同じく削除待ちのまま残ります。

スキップは単独であるため、整合性はフック実装者の責任です。
とくに削除は子から順に実行されるため、**サブツリー削除で「root（親）だけスキップ」にすると、子は削除され root だけが残ります**。
どの実装先も削除するエンティティの子孫の削除フックを子から順に走らせます。
削除する行の無い `Added` の子孫にも走らせます。
フックの順で約束するのは、次の 3 つです。
新しい行と更新する行の Before は、親が先に走ります。
削除する行の Before は、子が先に走ります。
削除する行の Before は、新しい行と更新する行の Before の後に走ります。
After は、保存が全部の行を書いた後に、行を書いた順に走ります。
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
断ったフックより前に呼んだ Before のフックは走っていますが、行はまだ 1 つも書いておらず、After のフックは走っていません。
Before のフックが DB の外で行ったことは巻き戻らず、エンティティへ入れた値はエンティティに残ります。

同じオプションは、行が無かった削除も失敗にします。
既定では、ほかの書き手がもう消した行の削除を、QuickER 版 Repository とインメモリは済んだものとして扱い、EF Core は報告します（[rowversion による楽観排他](code-generation-columns.ja.md#rowversion-による楽観排他)の既知の制限を参照）。
`RequireAllOperations` を有効にすると、どの実装先も `Reason` が `NotFound` の `SaveConflictException` として報告します（削除するルートでもカスケードの子でも同じです）。
削除する行の `Added` の子孫は、削除する行が無く書かれないので数えません。
QuickER 版 Repository は、行があったかを最初の行を書く前に確かめるので、同じ保存の先の削除で DB のトリガーが消した行は失敗にしません。
EF Core はそうした行を、`RequireAllOperations` の有無に依らず `SaveConflictException` として報告します。

リモートの Repository では、サーバーが HTTP 422 で答え、クライアントは自分のエンティティを名指す同じ例外を送出します（[エラーの分類](code-generation-remote.ja.md#エラーの分類)を参照）。
サーバー側のフックが足した行を別のフックが断ったときは、クライアントの手元にその行が無いので、`Rejected` は `null` です。
断られた行の型・操作・理由は、例外の `EntityTypeName`・`Operation`・`Reason` で読めます。

**保存が巻き戻ったと確かに言えるのは、一部の例外だけです。**

| 例外 | 保存が残したもの |
|---|---|
| `SaveOperationRejectedException` | 何も残さない（保存は巻き戻った） |
| `SaveRefusedException` | 何も残さない（保存は書く前に断られたか、巻き戻った） |
| `SaveConflictException` | 何も残さない（保存は巻き戻った） |
| `StatusCode` が 400 の `RemoteRepositoryException` | 何も残さない（サーバーが保存の前に要求を断った） |
| `WriteOutcomeUnknownException` | 分からない（保存は送られ、その答えが失われた） |
| それ以外の例外（500・タイムアウト・取り消し・接続の切断など） | 分からない（失敗が呼び出し元に届く前に、保存がコミットしていることがある） |

最後の 2 種類の例外の後は、もう一度保存するかを決める前に行を読み直してください（[届かないサーバーと結果の分からない書き込み](code-generation-remote.ja.md#届かないサーバーと結果の分からない書き込み)）。

### After とコンテキスト

After は、保存が全部の行を書いた後・コミット前に、進行中のトランザクションに参加する `ISaveHookContext` を受け取ります。
どの実装先でも、最初の After が走る時には、保存する行が全部書けています。
フック内から Repository の通常 API を呼ぶと別接続でロック競合するため、context 経由の操作を使います。
After が例外を投げると Save ごとロールバックするため、「行はあるがファイル未登録」という中途半端な状態は構造的に生じません（インメモリも、書き込みをステージングして全フェーズ成功後にだけ公開することで同じ保証を持ちます）。

context が提供する操作は次の 2 つで、生ハンドルは公開しません。

- `WriteBinaryColumnAsync(propertyName, key, stream, length?)` と、ファイル糖衣 `WriteBinaryColumnFromFileAsync(propertyName, key, path)`。
  除外列（`ExcludeUnboundedBinaryColumns` 有効時）へのストリーミング書き込みです（`nameof` で列を指定）。
  除外列でないプロパティ・計算列・列でない名前は `ArgumentException` で断り、何も書きません。
- `ExecuteSqlAsync(sql, parameters)`。
  任意の DML です（監査行・関連テーブルへの書き込みなど）。

失敗した書き込みは、フックが例外を握りつぶして保存がそのままコミットしても、列を元のまま残します。
SQLite では書き込みをセーブポイントの中で行ってそこまで戻し、SQL Server では書き込みが 1 つの文です。

保存する行の値を変えたいときは、After で SQL を書かず、エンティティのプロパティに値を入れます（[フックで行の値を変える](#フックで行の値を変える)を参照）。
After の SQL は監査ログなど別の表への書き込みに向いています。
保存した行を書いた場合は、次の保存の前にその行を読み直します（[rowversion による楽観排他](code-generation-columns.ja.md#rowversion-による楽観排他)を参照）。

**After で、同じ保存の行のために場所を空けたり、要る行を足したりはできません。**
After が走るのは行を書いた後なので、DB は After より先に保存を断ります。
次の形は、保存に渡すか、Before で済ませてください。

| After でしていること | 代わりにすること |
|---|---|
| 新しい行と同じ主キーか一意な値を持つ行を、SQL で消す | その行を `MarkRemoved()` で印を付けて、同じ保存に渡す |
| 消す行を指す行を、SQL で消す | その行を `MarkRemoved()` で印を付けて、同じ保存に渡す |
| 書く行が指す親を、SQL で足す | 親を `MarkAdded()` で印を付けて、同じ保存に渡す |
| 更新する行を、SQL で先に足す | その行を `MarkAdded()` で印を付けて渡すか、`InsertWhenUpdateMissing` を有効にする |
| 消す行を指す行（監査の記録など）を、SQL で足す | 消す行を外部キーで指さず、キーの値だけを記録する |
| ほかの行の値を、書く前に直すつもりで変える | Before で変える |

足す行は、Before が受け取った行のカスケードのコレクションに入れても、同じ保存が書きます。
ただし EF Core 版は、新しい親へ Before で足した子を保存しないので、保存に渡す前に足してください。

**After の SQL は、同じ保存が書き終えた後の行を見ます。**
次の形は断られず、結果が変わるだけなので、とくに注意してください。

| After の SQL がすること | 結果 | 代わりにすること |
|---|---|---|
| 保存する行を消す | 保存は成功し、その行は残らない | その行を保存に渡さないか、Before で `Skip` を返す |
| 保存する行の列を変える | SQL の値が残る。版のある表では、手元の行の版が古くなり、次の保存が競合になる | Before でエンティティの値を変える |
| 行を数える・集計する | 保存が書いた行と消した行を、全部反映した数になる | 保存の前の数が要るなら、保存の前に数える |
| 更新する行を履歴の表へ写す | 新しい値が写る | 次の例のように、前の値を Before で読む |
| 消す行をアーカイブの表へ写す | 0 行の写しになり、何も残らない | 次の例のように、前の値を Before で読む |

履歴とアーカイブは、その行自身のフックで取ります。
After を呼ぶ時には行がもう書き換わっているか消えているので、前の値は Before で読んで控えます。
消した行のエンティティも値を持っていますが、消す前に直していると、保存先にあった値とは違います。

```csharp
// Repository を受け取り、控えを持つので、Scoped で登録する
public sealed class DocumentHistoryHook(IDocumentRepository documents) : ISaveHook<DocumentEntity>
{
    private readonly Dictionary<DocumentEntity, string> _titles = new(ReferenceEqualityComparer.Instance);

    public async Task<SaveHookDecision> BeforeSaveAsync(
        DocumentEntity entity, SaveOperation operation, CancellationToken ct = default)
    {
        // 前の保存が断られて残った控えを捨てる
        _titles.Remove(entity);

        // 更新・削除の前の値は、書く前に保存先から読んで控える
        if (operation != SaveOperation.Insert
            && await documents.GetByIdAsync(entity.DocumentId, ct) is { } stored)
            _titles[entity] = stored.Title;

        return SaveHookDecision.Proceed;
    }

    public async Task AfterSaveAsync(
        DocumentEntity entity, SaveOperation operation, ISaveHookContext context,
        CancellationToken ct = default)
    {
        if (_titles.Remove(entity, out var title))
            await context.ExecuteSqlAsync(
                "INSERT INTO document_history (document_id, title) VALUES (@id, @title)",
                new { id = entity.DocumentId, title }, ct);
    }
}
```

Before で読んだ値は、保存先にある値です。
同じスコープの Repository で読んでも、保存するエンティティへ入れた新しい値は混ざりません。
保存が断られると After を呼ばないことがあるので、控えは Before の始めに捨てます。
捨てないと、同じエンティティを新しい行として保存し直したときに、断られた回の値を履歴へ書きます。

控えを書くのは After にしてください。
After の `context` で書いた物は、保存が失敗すると一緒に巻き戻ります。
Before は保存のトランザクションの外で走るので、Before が DB へ書いた物は、保存が断られても残ります。

`operation` には、実際に行われた操作が渡ります。
`InsertWhenUpdateMissing` を有効にして更新対象が見つからず INSERT に切り替わった場合、Before は `Update` で 1 回呼ばれ、After は実操作の `Insert` で呼ばれます。

### フックで行の値を変える

フックは、受け取った行だけでなく、グラフのどの行の値も変えられます。

**Before が変えた値は、同じ保存が書きます。**
変更の無かった行を変えるときは、フックの外のコードと同じく `MarkUpdated()` で印を付けます。
保存は、印の付いた行の Before も呼んでから、その行を書きます。
印の無い行に入れた値は保存しません。
変更の無いルートの下の行でも同じで、付けた印のとおりに書きます。
保存先の行に合わない印（ある行に付けた `Added` など）なら、DB に断られます。

聞いた行の印を書き換えても、Before が受け取った操作は変わらず、保存はその行を書きます。
操作を止めるには `SaveHookDecision.Skip` を返します。
Before の済んだ行に付けた削除の印は、次の保存が扱います。
まだ聞いていない新しい行か更新する行の印を外すと、変更が失われるので、保存は `SaveRefusedException` で断ります。
まだ聞いていない行の削除の印は外せます。
その行は残るので、その行の主キーか一意な値を取る行が同じ保存にあれば、DB に断られます。

**新しい行の主キーは Before で決められます。**
保存が埋める子の外部キーは、後のフックが決めた主キーにも付いてきます。
自分のコードで入れた外部キーは書き換えません。
保存済みの行の主キーは、更新する行でも、削除する行でも、飛ばした行でも変えられません。
変えると、保存は `SaveRefusedException` で断ります。
断った保存と失敗した保存は、フックが変えた主キーを元の値へ戻します。

EF Core の再試行する実行戦略では、Before は試行のたびに走ります。
保存は、やり直す前に、グラフの主キー・印・コレクションを渡されたときの姿へ戻します。
フック自身が持つ状態は戻らないので、回数を数えるフックなどは試行の回数だけ数えます。

**After が、その保存の書いた行の値を変えると、コミットの前に、変わった列だけをもう一度書きます。**
この書き込みではフックを呼び直さず、`SaveResult.Count` にも数えません。
`UPDATE` をもう 1 つ流すので、DB のトリガーもその行でもう一度動きます。
After が値を変えない保存では、文は増えません。
できるなら Before で値を入れるほうが、書き込みが 1 回で済みます。

After で変えるときは、次の点に注意してください。

- 主キーは、保存が書いた行でも、消した行でも変えられません。
  変えると、保存は `SaveRefusedException` で失敗して巻き戻ります。
- 書いた行を同じフックの SQL が消していると、保存は `Reason` が `NotFound` の `SaveConflictException` で失敗して巻き戻ります。
  `ForceOverwrite` と `InsertWhenUpdateMissing` を指定しても、行を挿入し直しません。
- 保存が書かない行に入れた値は、その保存では書きません。
  `MarkUpdated()` で印を付ければ、次の保存が書きます。
- 除外した無制限バイナリ列は、もう一度書く列に入りません。
  保存が書いた行のその列に、After が手元で別の値を入れると、値が失われるので、保存は `SaveRefusedException` で失敗して巻き戻ります。
  After では `WriteBinaryColumnAsync` で書くか、新しい行なら Before で値を入れてください。
  `WriteBinaryColumnAsync` で書いた後に、手元にも値を入れるのは構いません。
  値を手放す（`null` か空の配列を入れる）のも構わず、保存した値は残ります。
  EF Core 版はまだ断らず、入れた値を保存しません。

### 実装先ごとの差分

| 実装先 | フックの走り方 | `WriteBinaryColumnAsync` | `ExecuteSqlAsync` |
|---|---|---|---|
| QuickER 版 Repository（SQL Server / SQLite） | 完全対応。Before をすべて走らせてから書き込み、その後に After を書いた順にまとめて走らせる | 対応 | 対応 |
| EF Core 版 Repository（`GenerateEfCoreRepositories`） | 対応。Before をすべて走らせてから `SaveChanges` を流し、After は `SaveChanges` の後に、書いた順にまとめて走らせる。再試行する実行戦略では、Before と After が試行の回数だけ走る。1 行も当たらなかった文のあとの `SaveChanges` の流し直しでは走り直さない | `NotSupportedException` | 対応 |
| インメモリ（`GenerateInMemoryRepositories`） | 対応（擬似トランザクション）。Before をすべて走らせてから書き込み、その後に After を書いた順にまとめて走らせる | ストアへ書く | `NotSupportedException` |
| リモート（`--generate-remote-services`） | サーバー側の DI に登録したフックが発火する | サーバー側の実体実装に準じる | サーバー側の実体実装に準じる |

インメモリには実トランザクションはありませんが、copy-on-write で保存単位を all-or-nothing にします。
全書き込みをステージングし、最後のフェーズが成功したときだけ一括公開するため、失敗した保存の書き込み（After が書いた blob を含む）は一度も見えず、失敗の巻き添えで並行書き込みが消えることもありません。

リモートでは、Before でサーバーがスキップした行は保存応答に載って戻るため、クライアント側の `RowState` も据え置かれます（その行は未保存のまま残り、次回の保存で再試行されます）。
直結と同じ挙動です。
サーバーが保存した行に、サーバー側のフックが入れた値も戻ります。
サーバーがグラフを断ったときも、クライアントは直結と同じ `SaveRefusedException` を送出し、`Rows` は手元の行を指します。
理由の文には、サーバー側のフックが入れた値が出ることがあります。
サーバー側のフックが足した行が文に出るときと、断りがどの行も名指さないときは、クライアントには決まった文だけが届き、`Rows` は空です。
そのときの理由は、サーバーのログに警告として残ります。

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

取得していない除外列（[無制限バイナリ列の除外](code-generation-columns.ja.md)）が制約に入っているときは、保存した値を 1 回照会して比べます。
EF Core はすべての列を読み書きするので、エンティティの値をそのまま比べます。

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
保存済みの行の除外列が空のときは、取得していない値とみなして比べません。
EF Core 版で読み込んだ行の値を空に変えた重複は、ここでは見つからず、`CheckUniquenessAsync` と DB が見つけます。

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

取得していない除外列が参照されるときは、保存した値を 1 回照会して確かめます。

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
