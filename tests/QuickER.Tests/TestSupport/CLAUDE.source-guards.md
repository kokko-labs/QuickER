# TestSupport の詳細：ソースとカルチャのガード・影響の地図

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## ソースを走査するガード

- ソースの規則は、規則の表（`tests/QuickER.Tests/TestSupport/Guards/`・名前空間 `QuickER.Tests.TestSupport.Guards`）の行にする。
  - 行（`SourceRule`）は、Id・守ること・照合の形・走査する範囲（`SourceScope`＝フォルダ・拡張子・明示のファイル・読む領域〔`Within`＝根からの相対パスの接頭辞。`QuickER.Provider` で本体と 5 方言のプロジェクトを 1 つの範囲にする〕・理由つきの除外）・見つける形（`GuardFinder`＝構文の節・トークン・シンボル・ファイル全体の文字列か XML）・既知の一覧（`GuardKnown`＝ファイル・何か・件数・理由）を持つ。行は領域ごとの partial（`SourceRules.{領域}.cs`）に置く。
  - 照合の形：禁止（`SourceRule.Forbid`＝一覧は理由つきの例外）と必須（`SourceRule.Require`＝一覧はあるべき出現）。どちらも「ファイル・何か」ごとの件数まで 2 方向で照合する（`GuardKnownList.AssertMatches`）。
  - 空振りの検知は 3 つ：範囲に入るファイルの最低数（`MinimumFiles`・既定 1）、同じ見つける形を別の範囲に当てた厳密な期待（`Witness`）、範囲の中の候補（規則が調べる対象）の数の下限（`Floor`＝候補を見つける形・下限・名前。同じ 1 回の走査で数える）。拾えることを別の見つける形で確かめるもの（目印が既知のテストを拾う・正本の所有者が見つかる）は、必須の規則として別の行にする。
  - 走査は `GuardScan` の 1 か所：ファイルで読む規則はすべての規則の範囲に入るファイルを 1 回ずつ読み、そのファイルに当たる規則を全部当てる（構文木はファイルごとに 1 回だけ作り、当て終えたら捨てる）。シンボルの規則は `SourceSymbolScan.SrcProjects` の各プロジェクトを `ScanNodes` で 1 回ずつたどる。
  - 自己検査の行（`SourceRuleProbe`・`SourceRuleProbes.{領域}.cs`）は、合成のソースへ規則の見つける形を当て、拾う「何か」の並びをソースの順まで照合する（拾わない書き方を拾えば並びが崩れて赤）。シンボルの規則は合成のソースを 1 プロジェクトとしてコンパイルし（条件コンパイルの変種のコンパイルも作る）、エラーが無いことも確かめる。
  - 網羅：読み方 × 照合の形 × 拾うべき出現の置き場（普通の場所・条件コンパイルの外れる分岐＝自己検査の行 `*-inactive-branch`）の組を、自己検査の行で数える（`GuardDimensions`・台帳の Guard/SourceRules）。XML は分岐を持たないので理由つきの isValid で外す。網羅しない組は 0。構文の節・トークンの必須の規則は `program-single-instance-uses`（節）と `app-ui-crash-handler-uses`（トークンの並び）で、文字列で読む必須の規則と違いコメントの中だけの表記では満たされない（自己検査の行 `*-comment-only`）。
  - ガード：`SourceRuleTests`（`Rule_Holds`＝1 行 1 規則・`Probe_Holds`・`Table_IsWellFormed`＝Id の重複・理由の空・件数・必須の規則の一覧の空・範囲の除外の理由・`SymbolScan_ResolvesBclCallsInEveryProject`・`Coverage_MatchesGaps`）。
  - 規則の表のファイル自身の文字列が tests を走査する規則に写り込むときは、範囲を狭めずに綴りを割って避ける。
- 正本の一覧と写しの一致は照合の表（`ParityRow`・`ParityRows.{領域}.cs`）の行にする。行は正本の関数・写しの関数・比べ方（Set／Multiset／Sequence／CopyWithinCanon／CanonWithinCopy。元の比べ方より弱くしない）・正本の最低数（`MinimumCanon`）を持ち、読み取りの失敗は関数が例外を投げて行の赤になる。使わない比べ方は列挙に残さない。ガード：`ParityTests`（`Parity_Holds`・比べ方の自己検査 `Comparer_DetectsDisagreement`＝比べ方 × 一致・食い違いの網羅・`Table_IsWellFormed`）。台帳は Guard/Parity。
- 英語であること（CJK が無い）は英語の文言の表（`EnglishTextRow`・`EnglishTextRows.{領域}.cs`）、プロンプトが決めた語を含む・含まない・決めた文で終わること（`PhraseRow.EndsWith`＝序数・前後の空白を除かない）は必須の文言の表（`PhraseRow`・`PhraseRows.{領域}.cs`）の行にする。英語の行は出どころの関数が返す「どこか・本文」の並びを `CjkText.Pattern` で走査し、例外を「どこか」ごとの件数まで 2 方向で照合する。UI 言語を切り替えて出力を作る行は `EnglishTextRows.UnderUiCulture` を通す（写しを置かない）。ガード：`PhraseTests`（`English_Holds`・`Phrases_Hold`・判定の自己検査 `Judge_DetectsViolation`＝種類〔英語・含む・末尾〕× 違反の有無の網羅・`Table_IsWellFormed`）。台帳は Guard/Phrases。
- src・`.github/workflows`・`scripts` のコメントがテストのクラス名を名指ししているもの（`ClaudeMdParityTests`・`DocsIndexParityTests`・`ResxKeyParityTests` など）は、表へ移してもクラスを消さない（全部のメソッドが移って空になるなら移さない）。
- ソースを走査するガードは、条件コンパイル（`#if` / `#elif` / `#else`）のどの分岐も読む。1 通りのプリプロセッサの記号でパースすると、外れる分岐（`#if !DEBUG` の中・`#if QUICKER_*` の `#else`）は無効なテキスト（トリビア）になり、そこに書いた禁止の呼び出しをどのガードも見落とす。
- 規則の表へ移していない構文のガード（UnsupportedCoverage）は、`TestSupport.ConditionalSourceParse.Parse` と `DescendantNodes` / `DescendantTokens` を通す。
  - `Parse`：ファイルの `#if` / `#elif` の条件に現れる記号を構文から集め、定義の有無のすべての組み合わせで 1 本ずつ構文木を作る。先頭は基準の設定の構文木。記号の無いファイルは 1 本だけ。
  - `DescendantNodes` / `DescendantTokens`：組み合わせをまたいで種類・範囲・トークンの並びが同じ節を 1 回だけにする（分岐の外の呼び出しを組み合わせの数だけ数えない）。範囲だけで比べないのは、分岐を含む節は範囲が同じでも子が違うため。
- シンボルの読み方（規則の表の `GuardFinder.Symbols`）：`SourceSymbolScan` が、条件コンパイルを持つファイルのあるプロジェクト（いまは QuickER.Gui だけ＝`DEBUG` と `QUICKER_*` の 3 つで 16 通り）に、そのファイルの構文木だけを差し替えた変種のコンパイル（`SourceProject.Variants`）を作る。`SourceProject.ScanNodes` が同じ規則で重ねずに返す。既知の一覧の件数は変わらない。変種のコンパイルも BCL の呼び出しを解決できることを `SourceRuleTests.SymbolScan_ResolvesBclCallsInEveryProject` が表明する。
- 記号は 1 つのファイル（変種はプロジェクト）で 6 個 = 64 通りまで。超えると黙って間引かず、ファイル名を添えて例外にする。
- テストが Roslyn のパース（`ParseText` / `ParseSyntaxTree`）を直接呼ぶのは、`SourceRuleTests` の規則 `direct-roslyn-parses` の理由つきの一覧（生成器・レンダラーの出力を 1 つの構成でコンパイル・読み取りするもの・入口そのもの・自己検査の対照とプローブ）にあるものだけ。tests/ の全 `.cs` をファイル・メソッド名と件数で厳密に照合する。
- `SourceSymbolScan` は QuickER.Gui の暗黙の using を読む（ファイル名は AssemblyName でなく .csproj の名前で付く）。
- src と tests のプロジェクトの集め方は `SourceFiles.ProjectFiles(root, area)` の 1 か所：その領域の csproj を持つフォルダごとに、フォルダの名前の csproj（`{フォルダ}/{フォルダ}.csproj`）を 1 つだけプロジェクトにする（bin / obj の下は読まない）。src は `SourceSymbolScan`（プロジェクトの組み方とプリプロセッサの記号）と照合の行 `stryker-tests-only-solution-projects`、tests は照合の行 `test-projects-run-on-mtp`（集めたうちの xunit v3 を参照するものをテストのプロジェクトにする）が通す。
  - 走査はフォルダの下の .cs を全部そのプロジェクトのソースにするので、同じフォルダのほかの csproj（WPF のビルドが途中で止まると残る一時のプロジェクト `*_wpftmp.csproj`。.gitignore 済み）をプロジェクトにすると、シンボルの規則が同じ行を 2 回数え、照合の行もビルドの残りをプロジェクトに数える（ソリューションに無いプロジェクト・中身の違う csproj なら写しの不一致として赤）。いまの QuickER.Tests は XAML を持たないので一時のプロジェクトを作らないが、規則は src と同じにそろえる。
  - csproj を持つのにフォルダの名前の csproj が無いフォルダは、どちらの領域でもフォルダを名指しして例外にする（名前の違う新しいプロジェクトを黙って読まないことにしない）。
  - ガード：
    - src：`SourceRuleTests` の自己検査の行 `raw-file-writes-build-leftover-project`（`SourceRuleProbe.ThroughProjectDiscovery`＝合成の木を一時フォルダに書き、本物の src と同じ `SourceSymbolScan.LoadSrcProjects` で組む。同じフォルダの一時のプロジェクトと obj の下の csproj を置いても、書き込みの呼び出しを 1 回だけ拾う）。集め方を元の「src の csproj を全部」に戻すと 2 回拾って赤になる。
    - tests：`ParityTests` の行 `test-project-files-skip-build-leftovers`（照合の表に置いた自己検査の行。照合の行 `test-projects-run-on-mtp` が使う関数そのものを、一時フォルダに書いた合成の木〔本物のテストのプロジェクト・隣の一時のプロジェクト・obj の下の同じ中身の csproj と xunit v3 の別のパッケージだけを参照する csproj・xunit を参照しないプロジェクト〕で確かめ、本物の 1 本だけを集める）。集め方を元の「tests の csproj を全部」に戻すと 4 本を集めて赤、bin / obj の除外を外すと obj のフォルダが名前の csproj の無いフォルダとして例外になり、src と tests の両方の行が赤になる。
    - 名前の合わないフォルダの例外は、本物の src にフォルダを置いて確かめた。
- ガード：`ConditionalSourceParseTests`（`#if !DEBUG` と `QUICKER_*` の `#else` の中の呼び出しが、1 通りのパースでは見えず全組み合わせでは見える〔構文とシンボルの両方〕・実ファイルの組み合わせの数＝UpdateFeed.cs 2・FeatureModuleCatalog.cs 8・条件コンパイルの無いファイル 1・分岐の外を重ねない・入れ子の条件・上限・QuickER.Gui の 15 の変種〔エラーなし〕）・`rule:direct-roslyn-parses`。mutation 実証済み。

## カルチャのガード

規則：書き出す文字列（DDL・同期スクリプト・型の表記・生成コード・エクスポート・ツールの応答）は、書式のカルチャに依らず同じ。

- 数値・日時をそのまま補間すると、スウェーデン語（sv-SE）の負号 U+2212・タイ語（th-TH）の仏暦がそのまま出る（負のスケールの `numeric(10,−2)` はデータベースが断る・日付が 2569 年になる）。書き出す数値・日時は `string.Create(CultureInfo.InvariantCulture, …)` か `ToString(…, CultureInfo.InvariantCulture)` で書く。
- 大文字小文字を無視する正規表現は `RegexOptions.CultureInvariant` を併せて付ける。`new Regex` の静的なフィールドは型を初めて使った時点のカルチャで作られ、トルコ語の Windows では `AUTOINCREMENT` が `autoincrement` に一致しない（SQLite の再構築の警告が `AUTOINCREMENT`・`DEFERRABLE`・`WITHOUT ROWID`・`STRICT` を落とし、モックの検証が `@IMPORT` を見落とす）。`[GeneratedRegex]` は実測では tr-TR でも一致したが、同じ規則に含める。
- アナライザの設定：CA1304・CA1309・CA1310・CA1311 を警告（＝エラー）にする。CA1305・CA1307 は入れない（理由は `.editorconfig` のコメント）。
  - CA1305 を src で有効にすると診断が多く出るうえ、文字列への素の補間（`$"…"`）と連結を診断しない（診断するのは `string.Format`・`ToString()`・`Convert` と `StringBuilder.Append` / `AppendLine` へ渡した補間など）。入れずに `SourceRuleTests` の規則 `numeric-interpolation-culture` で数える。
  - テストで翻訳器が受け付ける・断る呼び出しの形そのもの（式木の `Equals(string)`・`ToUpper()`）を確かめる箇所だけ、理由つきの `#pragma` で抑える。
- 生成コード（ランタイムのパッケージ用ソースとフィクスチャ）は、先頭の `// <auto-generated />` と `.g.cs` の名前でビルドのアナライザから外れる。`GeneratedCodeCultureAnalyzerTests` が同じ 4 規則を `generated_code = false` の設定で掛け、診断を理由つきの既知の一覧（いまは空）と厳密に照合する。アナライザは src と同じ SDK 同梱の DLL で、テストの csproj が `@(Analyzer)` の場所を AssemblyMetadata で渡す。
- これらの規則は式木の中の呼び出しを診断しない（翻訳される比較なので多重定義を変えられない）。簡易 DSL と手書きの LINQ の条件のインメモリでの比べ方は、実行器の `PredicateComparisonRewriter` が `string.StartsWith(string)` / `EndsWith(string)` を序数の多重定義へ書き換えて揃える。`Contains(string)` と値オブジェクトの文字列一致は元から序数（docs の「インメモリは序数」）。
- 正規表現の数字は `[0-9]` で書き、`\d` は `RegexOptions.ECMAScript` を付けたときだけ使う。.NET の `\d` は全角などの Unicode の数字にも一致し、インバリアントの数値の解析は ASCII しか読まない。SQL Server の型の表記の正規化と型カタログが `FormatException` で落ち、`SqlTypeText.IsSafe` は DB が断る `varchar(５０)` を安全とみなす。
- Excel 定義書の `UQ{n}` は、後ろに Unicode の数字が続けば一致させない（`UQ1２` を `UQ1` と読まない）。
- 名前の並びで決める値（`SchemaSignature` のテーブルとリレーション）は序数で並べる。カルチャが等しいとみなす合成済みの文字と分解形・ソフトハイフンの有無だけが違う名前は、既定の比較では入力の順が残って置き換えの確認が余計に出る。
- 数値の補間のガード（`SourceRuleTests` の規則 `numeric-interpolation-culture`・見つける形は `Guards/Finders/CultureDependentText`）：`QuickER.Provider*` と `QuickER.Dialects` を `SourceSymbolScan` で組み、`ScanNodes` で条件コンパイルのどの分岐も読む。補間の穴と文字列の連結の被演算子のうち、型が数値（整数・decimal・double・float）か日時（DateTime・DateTimeOffset・DateOnly・TimeOnly・TimeSpan。Nullable も）のものをシンボルで数え、第 1 引数が `CultureInfo.InvariantCulture` の `string.Create` の中は数えない。ファイルと件数で理由つきの既知の一覧と厳密に照合する。
  - 理由の分類は「利用者向けの文言」「例外のメッセージ」「負にならない値」。いまは「負にならない値」の 1 件だけ（プロセスの外へ出ない `QueryParameterTypeResolver` の仮の列名）。照合のキーの部分の長さは `SignatureText.Part` が `InvariantCulture` で書く。
  - 書き出す型の表記（取込の `FormatDataType` と 5 方言の型カタログ・SQL Server の型の表記の正規化）・同期スクリプトの見出し・接続文字列のポート・SQLite の取込の外部キー名・Oracle の説明の `CHR(n)`・識別子の上限の英語の表記（例外文と MCP の注意文）は、一覧に載せず `string.Create` へ直した。
  - 整数の書式がカルチャで変わるのは負号だけ（.NET は数字を置き換えず、既定の書式は桁区切りを入れない）。直した箇所はどれも負の値でだけ食い違う。カタログは負の長さを返さない。
- その他のガード：
  - `CultureInvariantDialectOutputTests`：5 方言の型の解析と変換と正規化を、`CultureScope.Cultures`（tr-TR・de-DE・ja-JP・sv-SE・th-TH）でインバリアントと照合する。DDL・同期スクリプトは `DialectDdlTableTests` の全行に掛かる自動の照合が、同じカルチャでインバリアントと同じことを確かめる（固定フィクスチャの定義と方言の型の選択肢を載せた図は `DialectDdlRows.Culture.cs` の行）。`CultureInvariantDialectOutputTests.ImportedTypeSpelling_IsCultureInvariant` は、取込が DB のカタログから型の表記を組み立てる関数（SQL Server・Oracle の `FormatDataType`・PostgreSQL の `NormalizeFormatType`・MySQL の `MySqlTypeNotation.Normalize`）へ、負の値を含む長さ・精度・スケールの組み合わせを総当たりで流す（SQLite は宣言の型をそのまま入れるので対象に無い）。
  - `CultureInvariantGenerationTests`：生成物の全ドリフトテストを各カルチャで流し直す。
  - `CultureInvariantExportTests`：SVG の出力。Mermaid・DBML・HTML・Excel の出力と、Mermaid・DBML・Excel・C# リバースの取込は、形式の往復のエンジンのカルチャの代表の形（`FormatRoundTripTests.CultureProbe_IsInvariant`・形の行 `fixture-generated`・`culture-turkish-i`）。
  - `CultureInvariantToolOutputTests`：MCP の要約・変更系ツールが保存する図。名前付きクエリの一覧は `QueryToolFormatterTests` の行 `formatter-listing-is-culture-invariant-english`。
  - `SourceRuleTests` の規則 `regex-ignore-case-culture`・`regex-digit-classes`（候補の数の下限 `Floor` つき）：src の `RegexOptions.IgnoreCase` を含むビット和に `CultureInvariant` があることとインラインの `(?i` が無いことの構文木の全数走査と、文字列リテラルの `\d`（奇数個の `\` に続く `d`）が `ECMAScript` の付いた呼び出し・属性の引数の外に無いこと。
  - 全角の数字：`DialectTypeTableTests` の `fullwidth-*` の行が、全角の数字を含む型の表記を 5 方言の型カタログ・型マッパー・正規化と `SqlTypeText.IsSafe` へ流し、例外にならず数字として読まないことを確かめる。`FullWidthDigitTypeNotationTests` が型トークン・長さだけの違いの判定・Mermaid の型の復元・Excel の `UQ` 番号で同じことを確かめる。
  - `GeneratedCodeCultureAnalyzerTests`：ランタイム 7 本と全フィクスチャ。自己検査は、auto-generated の印のあるソースで 4 規則が出て式木の中では出ないこと。
  - `InMemoryStringMatchOrdinalTests`：値オブジェクトの有無 × カルチャで、手書きの LINQ の前方・後方一致を SQLite の QuickER 版 Repository とインメモリで照合する。簡易 DSL の LIKE は `DslConditionFuzzTests`（網羅の単位 `DslFuzzUnits.Coverage`・`DslFuzzUnits.PlainCoverage` の序数の値と、序数のクエリ KO0〜KO3 だけをインメモリの範囲で ja-JP・tr-TR にも周回する）。
  - `SchemaSignatureTests` の並び順の 2 件。`MockOutputsTests`（行 `resume-revision-timestamp-culture-invariant`）と `ClipboardImageAttachmentReaderTests` の各カルチャの日時。
  - `FreshContextStaticTests`（表 `table:FreshContextStatics`）：`QuickER.Provider.dll` を行ごとに新しい読み込みコンテキストへ読み込み直し、tr-TR の下で型を初期化した実挙動を見る（再構築で失われる属性の検出・型表記の語・表のキーの比較・正規型のトークン）。読み込み直したアセンブリは回収までほかのテストから同じ名前の写しとして見えるので、非並列のコレクション `IsolatedAssemblyLoadTestCollection` で走らせ、回収を確かめてから戻る。WPF を含むアセンブリは読み込み直さない（pack URI が写しへ解決され、全件実行でだけウィンドウの `InitializeComponent` が失敗する）。
  - `CultureInvariantRuntimeTextTests`：同期のキーのテキストの decimal（`SyncKeyText.FormatDecimal` / `ParseDecimal` / `WithoutDecimalExponent`）と SQLite の `PRAGMA busy_timeout`（`SqlConnectionFactory`・`SqliteBusyTimeoutInterceptor`）を各カルチャで。組み立てる側で InvariantCulture を渡しているのを固定するだけ。
- src に `ToUpper()`・`EndsWith(string)`・`InvariantCulture` の比較を書くと、4 規則ともビルドが止まる。mutation 実証済み。
- ガード：`rule:regex-ignore-case-culture`・`rule:regex-digit-classes`・`rule:numeric-interpolation-culture`。

## 影響の地図

src のどこを、どのテストのエンジン・表・規則が守っているかを引く地図。生成物 `tests/QuickER.Tests/TestSupport/impact-map.md`（手で直さない・eol=lf）として置き、宣言から作り直した内容と照合する。

- 単位：src のプロジェクト（csproj を持つ src の直下のフォルダ）と、その直下のフォルダのうち手で書いたソース（`.cs`〔`*.Designer.cs`・`*.g.cs` を除く〕か `.scriban`）を持つもの（`ImpactUnits.Enumerate`）。
  - `Resources/`（生成の Designer.cs と resx だけ）・`Themes/`（XAML だけ）は単位にしない。
  - src にファイルを足しただけでは単位も地図も変わらない。変わるのは、プロジェクト・直下のフォルダ・宣言を足したとき。
- 守りの名前（P4-4・P4-5 が参照する）：エンジンの部分は `{エンジンの ID}/{部分}`（例 `Dialect/DdlText`）、単体の表は `table:{名前}`、ソースの規則は `rule:{Id}`、照合の表は `parity:{Id}`、英語の文言の表は `english:{Id}`、必須の文言の表は `phrase:{Id}`。形の正本は `ProtectionNames`（`Engines/ImpactMap.cs`）の 1 か所で、地図・台帳の検査・CLAUDE.md の照合が同じものを使う。規則・照合・文言の表の行は、範囲を src の中に絞った規則が「守りの一覧」に、ほかは「横断の守り」に、どれも同じ名前の形で全部載る。
- 出どころ（手で書いた対応表を正本にしない。集めるのは `ImpactMapSources`）：
  - エンジンの台帳の `EngineDescriptor.Covers`。
  - 単体の表の台帳 `TableRegistry`（エンジンの台帳に載らない、決まった形の行の表。`TableDescriptor`）。宣言は台帳の 1 ファイルにまとめ、表のファイルには置かない（表のファイルは行を足す区切りが並行して直すので、同じファイルに置くとぶつかる）。
  - ソースの規則の範囲（`SourceRule.Scope`）。
  - Integration の台帳の写し `tests/QuickER.Tests.Integration/protection-registry.json`（QuickER.Tests は Integration を参照できないため。`ProtectionSnapshot`）。
- 単位の守りに数える範囲は、src のプロジェクトの中（`src/` の下）を指すものだけ。
  - Guard の部分の Covers（`src`・`tests`・`docs` など）と、`src` 全体か src の外を走査する規則・照合と文言の表の行は、地図の「横断の守り」の節に出し、単位の守りに数えない。数えると全単位が守りありになり、照合が空になる（最初の生成で実際に全単位が「全体」になった）。
  - 範囲を src の中に絞った規則（範囲の根が `src/` の下か、明示のファイルがすべて `src/` の下か、`src` を根にして読む領域〔`SourceScope.Within`〕を限ったもの＝領域の接頭辞で始まるプロジェクトを守る）は単位の守りに数える。`src/QuickER.Gui.Common` はエンジン・表を持たず、この規則 3 本だけで「一部」になっている。
  - 根を src のプロジェクトの中に置いて読む領域を限った範囲（`SourceScope.Under("src/QuickER.Provider").Within("SyncPlanner.cs").Within("Sync/")` の形）は、根の全体ではなく、その領域のファイル・フォルダだけを守りの範囲にする（`ImpactMapSources.RuleProtection`）。領域は実在するファイルかフォルダのパスで書く（接頭辞の一部だけを書くと、存在しない範囲として照合が赤にする）。地図は生成物なので、読み方を変えると `ImpactMapDriftTests` が赤になる。
  - 範囲が単位そのものか祖先なら「全体」、単位の中のファイル・フォルダだけなら「一部」。
- 地図に数を入れない（シナリオの数・ファイルの数・テストの数）。行やファイルを足すたびに地図が変わるのを避ける。守りの無い領域の手書きのテストの数は、照合のテストの出力に書く。
- 行 Id の接頭辞は地図に載せない。
  - テストのソースの文字列リテラルから読むと、値のデータ（`alice`・`ffffffff` など）まで拾い、行やデータを足すたびに地図が変わる。
  - 台帳のソースは partial の本体だけを書き、部分ファイル（`DialectDdlRows.Names.cs` など）を書かないことがあり、判定の部品をフォルダで書くこともある（`CodeGen.CSharp/CodegenConfig/Judges`）。そのため登録の照合・行 Id の持ち主は、同じフォルダの `{名前}.*.cs` とフォルダの下の C# のソースまで広げたソースで読む（`ImpactMapSources.ExpandPartials`）。
  - 表の行の名前は「守りの名前＋行 Id」（例 `Dialect/DdlText` の行 `ddl-*-trimmed-table`）。行 Id がその守りのものかは `ImpactMapSources.OwnsRowId`（守りの広げたソースの本文だけに CLAUDE.md の照合と同じ判定 `ClaudeMdReferenceTests.RowIdExists` を当てる）の 1 か所が決める。CLAUDE.md 群が地図の名前に続けて書いた行 Id は、`ClaudeMdReferenceTests.MapNames_ExistInImpactMap` がこれを呼んで照合する。テストのクラスの名前に続けて書いた行 Id も、そのクラスを宣言するファイルを含む守りごとにこれを呼ぶ（どれかの守りが持てば合格・守りに属さないクラスは宣言するファイルだけ。`tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」）。
- エンジンの部分のテストのソースには、その部分の行を流すテストのクラスのファイルだけを書く（同じエンジンの部分どうしで共有するのは次元表・実行と判定の部品）。例：生成の構成のエンジンは、網羅の配列（Errors・Success）に `CodegenMatrixTests.cs`、決まった行（Cases）に `CodegenCases.cs`（行の表）と `CodegenCaseTests.cs` を書く。テストのクラスがどの守りのものかを地図で引けるようにするため（CLAUDE.md の「ガード：」が地図の名前で書けるのは、そのクラスが 1 つの守りにだけ属するとき）。
- 変異テストの結果を領域ごとにまとめるときは、`ImpactMap.UnitOf`（パスの属するいちばん深い単位）と `ImpactMap.ProtectionsOf`（パスを範囲に含む守り）で引くか、地図の「範囲の表」をパスの最長一致で読む。夜間の変異テストの要約（`MutationSummaries`）は `ImpactMapSources.Build` の地図の `UnitOf` を使う（「変異テスト（Stryker.NET）」）。
- 守りの無い領域：`ImpactMapDeclarations.Unprotected`（単位・分類・理由）。
  - 分類は Pending（エンジン・表で埋める候補）と Accepted（エンジン・表で守る対象でないと判断したもの）。理由は因子の棚卸しと同じ判定（`FactorInventoryGuard.IsVagueReason`＝仮置きの文か 10 文字未満を断る）。
  - プロジェクトを載せたら、その下のフォルダは書かない。
  - 地図は、ミラーのフォルダ（`src/QuickER.X/Y` → `tests/QuickER.Tests/X/Y`）に、どの守りのソースでもないテストがあれば「単体の手書きのテストだけ」、無ければ「無い」と書く（本当に守りが無いのか、手書きのテストしか無いのかを分ける）。
- 照合：src のすべての単位が、どれかの守りの範囲にあるか、理由つきの守りの無い領域にあるかのちょうど一方（`ImpactMapGuard`・因子の棚卸しと同じ形）。
  - 赤にする問題：宣言の無い単位（新しいプロジェクト・直下のフォルダを足すと赤）・守りと守りの無い領域の両方にある単位・存在しないパスや単位でないパスの宣言・宣言の重複・プロジェクトごと載せた単位の下のフォルダの重ね書き・空か具体的でない理由・知らない分類・守りの名前の重複・存在しない範囲・src のプロジェクトの中を指さない範囲。
  - 決まった形の行の表（`ScenarioTable<T>`）を使うテストのソースは、エンジンの部分のソースか単体の表の台帳に入れる。使うかどうかは総称の型の名前の節で数え（`ImpactMapSources.UsesScenarioTable`・条件コンパイルのどの分岐も読む）、コメント・XmlDoc・文字列の中の綴りは数えない。登録しなくてよいソースは理由つきの一覧（`ImpactMapSources.ScenarioTableExemptions`）で、2 方向で照合する。
- 書き直し：生成フィクスチャと同じ環境変数 `QUICKER_REGEN_FIXTURES`。変数の名前・読み方・案内のコマンドの正本は `RegenerationRequest`（`TestSupport/Engines/GeneratedTextFile.cs`）。生成物の照合と書き直しは `GeneratedTextFile.Verify`。
  - Integration の台帳（エンジン・単体の表）を変えたら、先に Integration の写しを、続けて地図を書き直す（`tests/QuickER.Tests/GeneratedFixture/CLAUDE.md`「同じコマンドで書き直すもの」）。写しを書き直し忘れると Integration の `ProtectionSnapshotDriftTests` が赤になる（Integration だけを流す ubuntu のジョブでも捕まる）。
  - ほかの区切りのマージで台帳・規則が変わると地図も変わる。マージの後に書き直してそろえる。書き直しは承認であって検証ではない（地図の差分で守りの範囲の変化を確かめる）。
- ガード：`ImpactMapGuardTests.EveryUnit_IsProtectedOrDeclaredUnprotected`・`ImpactMapGuardTests.ScenarioTableSources_AreRegistered`・`ImpactMapDriftTests`・Integration の `ProtectionSnapshotDriftTests`・両アセンブリの `EngineRegistryTests.TableRegistry_IsWellFormed`。自己検査は `ImpactMapTests`（照合の問題の形ごとの行・単位の列挙・表の型の使い方の判定）と `EngineRegistryChecksTests.TableProblems_AreNamed`。
