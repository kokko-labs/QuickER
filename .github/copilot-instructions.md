# Copilot Instructions

## プロジェクト ガイドライン
- 規約・設計判断・不変条件の正本は、リポジトリ直下の CLAUDE.md（索引）と、領域のフォルダの CLAUDE.md（例：src/QuickER.Provider/CLAUDE.md）と、大きいフォルダで分けた詳細のファイル CLAUDE.話題.md（例：src/QuickER.Provider/CLAUDE.import.md）。ここと食い違うときは CLAUDE.md に従う。
- Copilot はサブフォルダの CLAUDE.md を自動では読まないので、コードを触る前に、触る領域のフォルダ（とその親のフォルダ）の CLAUDE.md を先に読む。どれを読むかはルートの CLAUDE.md の索引の「→」の先に書いてある。フォルダの CLAUDE.md に「読む順」があれば、そこから触る作業の詳細のファイルも読む。
- コードには他の既存コードと同様、分かりやすい日本語コメント（特にビヘイビアや主要メソッド）を付ける。
- コード修正時は、共通化・シンプル化を優先し、特殊なパターンの条件分岐や処理をむやみに増やさない。
- コード修正時は必ずコードレビューとテストを行い、既存コードとの整合性・シンプルさ・可読性を重視する。
- C# コードの `if` / `for` / `foreach` / `while` / `switch` / `try-catch-finally` ブロックの前後には、CSharpier が許容する空行（1行）を入れて人間が読みやすくする。
  - ブロック直前が `{`・空行・コメント行・属性行（`[`）・`} else` / `} catch` / `} finally` の場合は挿入不要。
  - ブロック直後が `}`・空行・`)`・`]`・`else`・`catch`・`finally`・`;` の場合は挿入不要。
- `switch` 文の `case` ブロック間（`return` / `break` / `throw` で終わる case の後、次の `case` の前）にも空行（1行）を入れる。
- コード修正後は必ず `csharpier format` を実行して整形する（空行の最終判断は CSharpier の挙動を優先する）。
- CSharpier はグローバルにインストールされており、ターミナルから `csharpier format .` を実行できる。
- codex（Codex CLI）は利用者にフルパスを設定させず、PATH から探して見つけたフルパスで起動する（PATH の相対要素は読み飛ばす）。
- ビルド警告は可能な限り解消する。
- 実装後に各機能のコードレビューとテストを行う。実 DB のテスト（tests/QuickER.Tests.Integration）は SQL Server / PostgreSQL / MySQL / Oracle を Testcontainers の実コンテナで動かし（Docker が無ければ自動スキップ・`QUICKER_REQUIRE_DOCKER=1` ではスキップせず失敗）、SQLite は実ファイル DB を使う。
- コード修正後は必ずユニットテストを実行し、テストの失敗を見落とさないようにする。
- 文字列リテラルの扱いは一貫性を重視し、一部の表示文言だけを定数化しない。定数化するなら同種の文言をまとめて整理する。
- 生成コードは CommunityToolkit など特定 UI フレームワークに依存させず、WPF だけでなく Web 等でも汎用利用できる設計を優先する。
- UI 用の生成モデル名として `EditModel` を採用する。
- `EditModel` では編集中値と確定値を分離し、入力用は string ベースのバインディング用プロパティ、確定値は型付き通常プロパティとして扱う案を重視する。
- Entity と EditModel の同期は明示的反映方式を採用し、即時同期ではなくする。
- 生成コードは CSharpier/CShaper 形式に準拠した読みやすいフォーマットを優先し、EditModel と Mapper の生成有無は C# 生成画面で選択可能にする。
- Repository 生成設計では DB 自動採番と複合キーをサポート対象外とし、キーは常に単一・アプリ側採番前提にして、複雑な DB 機能対応よりコード構成のシンプルさと人間の理解・保守性を優先する。