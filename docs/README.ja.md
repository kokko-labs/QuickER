# QuickER ドキュメント

*[English](README.md) | 日本語*

以下は最初に読む順に並べています。
「まずはここから」の 2 本で QuickER が何のための道具かと一巡の手触りをつかみ、残りは必要になったときに引くリファレンスです。

## まずはここから

- [QuickER が ER モデルを正本にする理由](overview.ja.md)：道具としての背景。
  DDL・エンティティクラス・設計書に同じスキーマを書き写すと何が壊れるか、コードファーストとどう違うか、AI はどこに入るか。
  手順書ではなく読み物です。
- [チュートリアル（設計から実行まで）](getting-started.ja.md)：同梱の EC 注文サンプルをまずそのまま動かし、図の編集 → DDL 出力 → コード生成 → もう一度の実行までを一巡します。
  SQLite のファイル DB を使うので、DB サーバは不要です。

## 図を編集する

- [ER 図の編集](er-editor.ja.md)：エディタそのもの。
  エンティティと列、リレーション、名前の規則、表示とナビゲーション、複数選択と一括操作、Undo / Redo、対象 DB の切替、ファイル操作と自動保存、キーボードショートカット。
- [データベース連携](database.ja.md)：実データベースからのスキーマ取込、図との差分同期、方言切替、DDL 生成と、DDL と同期を出力する前の検査を 5 方言について説明します。
  方言ごとの再現度（図が何をモデル化でき、何をモデル化できないか）も含みます。
- [インポートとエクスポート](import-export.ja.md)：それ以外の形式（DBML・Mermaid・Excel / HTML 定義書・画像・生成 C#）について、どちら向きに対応しているか、何が運ばれ何が落ちるか。
  冒頭の表で形式どうしを比べられます。

## コードを生成する

- [生成コードの使い方](code-generation.ja.md)：生成された C# のリファレンスで、次のページに分かれています。
  この入口のページは、生成されるもの、出力の形を変えるオプション、生成ファイルのヘッダー、既存コードベースとの共存を扱います。
  目次がほかのページの節をすべて挙げています。
  このページと、保存、Repository とクエリのページを通読し、残りは使う機能のページだけを引いてください。
  - [保存：EditModel・グラフ保存・フック・事前チェック](code-generation-saving.ja.md)：EditModel の保存ワークフロー、グラフ保存、Save フック、重複と参照の事前チェック。
  - [Repository とクエリ](code-generation-queries.ja.md)：QuickER 版 Repository、式木から変換するクエリ、グラフ取得、生 SQL。
  - [バックエンド](code-generation-backends.ja.md)：EF Core モード、テスト用インメモリ Repository、マルチターゲット Repository、デスクトップアプリで接続先を切り替える方法。
  - [DB が値を作る列とバイナリ列](code-generation-columns.ja.md)：rowversion 列・計算列・採番列、トリガーのある表、無制限バイナリ列の除外。
  - [値オブジェクトと拡張](code-generation-extending.ja.md)：値オブジェクト、partial 拡張点、生成される基底クラスの拡張。
  - [リモート](code-generation-remote.ja.md)：リモート対応インターフェイスとリモートサービス。
  - [双方向同期](code-generation-sync.ja.md)：双方向同期の支援。
- [CLI リファレンス（quicker）](cli.ja.md)：`quicker generate` / `scaffold` / `ddl` / `reverse` / `mcp` の各オプション、終了コード、設定ファイル `quicker.json` のキー、同梱サンプルの再生成。

## AI と連携する

- [AI チャットの設定](ai-chat.ja.md)：開いている図を会話で編集するアプリ内チャットの設定（接続タブ 4 つ・接続方式は計 6 種）と、図からモック画面を起こす AI モック生成。
- [MCP サーバ（quicker mcp）](mcp.ja.md)：QuickER を stdio の MCP サーバとして起動し、外部の AI エージェント（Claude Code・Codex など）が自分のワークフローの中で図の編集やコード生成を行えるようにする方法。
  セットアップ、ツールの一覧、典型的な流れ、GUI との同時編集。

## リポジトリの他の場所

- [README](../README.ja.md)：QuickER の概要（スクリーンショット付き）。
- [EC 注文サンプル](../samples/ec-order/README.ja.md)・[3 階層構成サンプル](../samples/ec-order-remote/README.ja.md)：ビルドして動かせるプロジェクト。
- [変更履歴](../CHANGELOG.ja.md)・[コントリビューション](../CONTRIBUTING.ja.md)・[ライセンス](../LICENSING.ja.md)・[セキュリティポリシー](../SECURITY.ja.md)
