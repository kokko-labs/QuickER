# QuickER.Gui.Common

汎用 WPF 部品（`MessageBoxDialogService` / `WpfFileDialogService` / `PasswordBoxBehavior` / `InformationDetailsDialog`）の規則。

## PasswordBoxBehavior の DP 既定値
- `PasswordBoxBehavior` の DP 既定値は **null 必須**。`string.Empty` にすると空文字バインド時に PasswordChanged が購読されず、入力が VM に届かない。
- バインド先 VM プロパティは空文字で初期化する。
- ガード：`PasswordBoxBehaviorTests`。

## InformationDetailsDialog の高さ
- 要約の文が長くても、一覧とボタンが見える。開いたときにウィンドウを画面の作業領域まで高くし、それでも入りきらなければ要約の側をスクロールにする。
- 一覧つきの確認は、一覧を読んで決めてもらうために出す。要約が一覧やボタンを画面の外へ押し出すと、確かめられないまま答えることになる。
- ガード：`InformationDetailsDialogTests.LongMessage_KeepsDetailsAndButtonsVisible`。mutation 実証済み。

## モーダルはオーナー付き
- `MessageBoxDialogService` の 7 メソッド（`IDialogService` 実装の全部）と `WpfFileDialogService` の 4 メソッドは、すべて共有の `DialogOwner.Resolve()`（アクティブなウィンドウ→`MainWindow`。どちらも表示済みのものだけ）を通す。
  - オーナーを与えない `MessageBox.Show` は、モードレスで開いた機能ウィンドウ（AI モック生成：`MockGenerationLauncher` が `Owner = null; Show()`）の背面へ回り込んで見えなくなる。モーダルは呼び出し元スレッドを止めるので、画面はダイアログを出す直前の状態のまま固まって見える（モック生成の完了ダイアログで実際に発生し、`StatusMessage` だけ完了になって実行中表示とボタン無効化が残った）。
  - Z 順序は WPF 実行時の挙動でテストでは守れないので、オーナー付与を外さない。
  - ガード：`SourceRuleTests` の規則 `dialog-owner-resolve-uses`（ダイアログを出す所の全部の共有）・`file-dialog-ownerless-shows`・`message-box-owner-resolver-copies`（オーナーなしの表示と自前の複製が無いこと）。
- 各機能のダイアログ（C# コード生成・クエリ定義・DB 接続・DB 同期・印刷の設定・バージョン情報・一括の置換の一覧・クラッシュの報告）も同じ `DialogOwner.Resolve()` を通し、`Application.MainWindow` を親にしない。
  - `MainWindow` を親にすると、モードレスの機能ウィンドウがアクティブなときに開いたダイアログが、その背面へ出る。変数に取ってから渡す形も見逃さないよう、ガードは渡し先でなく `Application.MainWindow` の読み取りそのものを断る（親にしない読み取り＝前面へ出す・終了する・`DialogOwner` 自身だけを理由つきで載せる）。
  - クラッシュの報告は、親の解決か代入が例外を投げてもオーナーなしで出す（`App.AttachCrashDialogOwner`）。投げると報告が出ないまま終わる。
  - ガード：`SourceRuleTests` の規則 `dialog-owner-resolve-uses`・`application-main-window-reads`、`CrashHandlingServiceTests.AttachCrashDialogOwner_NeverThrows`。
- 完了・失敗のモーダルは `finally` で実行中フラグを解除した**後**に出す（背面に回り込んでも画面は完了状態として正しく見える）。ガード：`MockDialogTests`（行 `generate-*-dialog-shown-after-progress-reset`＝成功と失敗の 2 行）・`rule:dialog-owner-resolve-uses`・`rule:file-dialog-ownerless-shows`・`rule:message-box-owner-resolver-copies`。
