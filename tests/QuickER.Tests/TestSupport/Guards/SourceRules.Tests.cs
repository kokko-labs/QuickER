using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace QuickER.Tests.TestSupport.Guards;

/// <summary>ソースの規則の表：テストの土台（tests のソースの書き方）</summary>
/// <remarks>
/// tests を文字列で読む規則（プロバイダの指定・フォーカス依存の目印・MainWindow の生成）が、このファイル自身の文字列を拾わないよう、
/// 目印の綴りはすべて割って書く（範囲は狭めない）。
/// </remarks>
internal static partial class SourceRules
{
    /// <summary>
    /// フォーカス・キー入力・アクティブ状態への依存を表す目印（このファイル自身が写り込まないよう分割して書く）
    /// </summary>
    private static readonly string[] WindowActivationMarkers =
    [
        "IsKeyboard" + "Focus",
        "Keyboard." + "PrimaryDevice",
        "Keyboard." + "Focus(",
        "Move" + "Focus(",
        "Deac" + "tivated",
    ];

    /// <summary>
    /// 合成のマウス・キーの入力を流すことを表す目印（このファイル自身が写り込まないよう分割して書く）
    /// </summary>
    private static readonly string[] SyntheticInputMarkers =
    [
        "InputManager.Current." + "ProcessInput",
        "new Mouse" + "ButtonEventArgs(",
        "new Mouse" + "EventArgs(",
        "new Mouse" + "WheelEventArgs(",
        "new Key" + "EventArgs(",
    ];

    /// <summary>合成の入力の間、実際のマウスのボタンを混ぜない共有の部品の呼び出し（分割して書く）</summary>
    private const string InputIsolationCall = "PhysicalInputKeys." + "Isolate(";

    /// <summary>
    /// スレッドプールで届く仕事（監視の通知・アクティブ化の合図・エンジンの破棄）を作ることを表す目印（このファイル自身が
    /// 写り込まないよう分割して書く）
    /// </summary>
    private static readonly string[] ThreadPoolDeliveryMarkers =
    [
        "new Document" + "FileWatcher(",
        "ListenFor" + "Activation(",
        "EngineShutdown." + "DisposeAll(",
        ".Force" + "Close()",
        "Shutdown" + "Engines(",
    ];

    /// <summary>ThreadPoolDelivery のコレクションへの所属を表す属性</summary>
    private static readonly Regex ThreadPoolDeliveryCollectionAttribute = new(
        @"\[Collection\((TestSupport\.)?ThreadPoolDeliveryTestCollection\.Name\)\]"
    );

    /// <summary>WindowActivation のコレクションへの所属を表す属性</summary>
    private static readonly Regex WindowActivationCollectionAttribute = new(
        @"\[Collection\((TestSupport\.)?WindowActivationTestCollection\.Name\)\]"
    );

    /// <summary>DbContext のプロバイダを指定する呼び出し</summary>
    private static readonly Regex EfCoreProviderCall = new(
        @"\.Use(Sqlite|SqlServer|Npgsql|Oracle|MySQL|MySql)\("
    );

    /// <summary>プロバイダの指定の直後に続けるべき共通の設定</summary>
    private const string EfCoreSharedOptions = ".IgnoreServiceProviderCacheLimit()";

    /// <summary>生成器・レンダラーの出力（メモリ上の文字列）</summary>
    private const string DirectParseGeneratedOutput =
        "生成器・レンダラーの出力（メモリ上の文字列）を 1 つの構成でコンパイル・読み取りする（生成物は条件コンパイルを出さない）";

    /// <summary>生成物をコンパイルする共有の部品</summary>
    private const string DirectParseGeneratedCompiler =
        "生成物（ディスクのフィクスチャ・ランタイムのパッケージ用ソースを含む）とテストの追加ソースを 1 つの構成でコンパイルする共有の部品"
        + "（生成物は条件コンパイルを出さない。走査ではなくコンパイル。生成物が #if を持つようになったら ConditionalSourceParse へ移す）";

    /// <summary>テストが組み立てたソース</summary>
    private const string DirectParseComposedSource =
        "テストが組み立てたソースの文字列をコンパイルする（ディスクのソースではない）";

    /// <summary>テストの一時フォルダの親の名前（このファイル自身が写り込まないよう分割して書く）</summary>
    private const string TestTempRootName = "QuickER" + "Tests";

    /// <summary>TEMP の直下に一時フォルダを作る BCL の呼び出し</summary>
    private const string CreateTempSubdirectoryName = "CreateTemp" + "Subdirectory";

    private static IEnumerable<SourceRule> Tests() =>
        [
            // テストで DbContext のプロバイダを指定する呼び出しの直後には、必ず共通の設定（EfCoreTestOptions）を続ける。
            // EF Core は構成が違うたびに内部のサービスプロバイダを作り、20 を超えると関係の無い DbContext が警告（既定でエラー）で
            // 失敗する。tests の全体（QuickER.Tests と Integration）の呼び出しを正規表現で見つけ、括弧の対応を読んで（文字列・文字の
            // リテラルの中の括弧は数えない）閉じ括弧の直後を見る。文字列で読むので、コメント・条件コンパイルの外れる分岐の中も数える。
            // 空振りの検知：範囲の中のプロバイダの指定が 41 以上（元のガードの「40 件超」）
            SourceRule.Forbid(
                "ef-core-provider-cache-limit",
                "プロバイダの指定の直後に .IgnoreServiceProviderCacheLimit() を続ける（内部のサービスプロバイダが 20 を超えると関係の無いテストが落ちる）",
                ExceptSuffix(
                    SourceScope.Under("tests"),
                    ".g.cs",
                    "生成物（固定フィクスチャの *.g.cs）は製品のテンプレートの出力で、テストの構成ではない"
                ),
                GuardFinder.File(GuardReader.Text, FindProviderCallsWithoutSharedOptions)
            ) with
            {
                Floor = new(
                    GuardFinder.File(
                        GuardReader.Text,
                        file =>
                            EfCoreProviderCall
                                .Matches(file.Text)
                                .Select(match => new GuardFinding(
                                    "プロバイダの指定",
                                    file.LineAt(match.Index)
                                ))
                    ),
                    41,
                    "プロバイダを指定する呼び出し"
                ),
            },
            // キーボードフォーカス・流したキー入力・ウィンドウのアクティブ状態に結果が左右されるテストのクラスは、WindowActivation の
            // コレクションに入れる（並列で流すと、ほかのテストのウィンドウにアクティブを奪われて全件実行でだけ時々落ちる）。
            // 目印の API を含むのに Collection 属性の無いファイルを 1 件と数える（文字列で読むので、コメントでの言及も数える。
            // 並列から外して失うのは実行時間だけなので、取りこぼさない側へ倒す）
            SourceRule.Forbid(
                "window-activation-collection",
                "フォーカス・キー入力・アクティブ状態に頼るテストのクラスには [Collection(TestSupport.WindowActivationTestCollection.Name)] を付ける",
                SourceScope
                    .Under("tests/QuickER.Tests")
                    .Except(
                        "TestSupport/WindowActivationTestCollection.cs",
                        "コレクションの定義そのもの（目印を説明に書くが、テストを持たない）"
                    )
                    .Except(
                        "TestSupport/GuiFailureDiagnostics.cs",
                        "失敗した瞬間の状態の記録（アクティブ・フォーカスのイベントを受け身で購読して記録するだけで、テストを持たず結果も変えない）"
                    )
                    .Except(
                        "Gui/Behaviors/CanvasInputHarness.cs",
                        "入力の列のエンジンのハーネス（テストを持たない。ハーネスを使うテストのクラス CanvasInputTests は WindowActivation のコレクションに入れてある）"
                    ),
                GuardFinder.File(GuardReader.Text, FindWindowActivationOffenders)
            ),
            // 目印の綴りが崩れて何も拾わなくなると、上の規則は黙って緑になる。既知のフォーカス依存のテスト 3 つを目印が拾えること
            // （文字列で読むので、コメント・条件コンパイルの外れる分岐の中の目印でも満たされる）
            SourceRule.Require(
                "window-activation-markers",
                "目印の API は既知のフォーカス依存のテストを拾える（拾えないと上の規則が空振りする）",
                SourceScope.Files(
                    "tests/QuickER.Tests",
                    "tests/QuickER.Tests/AI.Chat/AiChatDialogApiKeyBoxTests.cs",
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs",
                    "tests/QuickER.Tests/Gui/Views/PropertyPanelMemoEditTests.cs"
                ),
                GuardFinder.File(GuardReader.Text, FindWindowActivationMarker),
                new(
                    "tests/QuickER.Tests/AI.Chat/AiChatDialogApiKeyBoxTests.cs",
                    "フォーカス依存の目印",
                    1,
                    "並列の全件実行でだけ落ちた実例（API キーの欄のフォーカス）"
                ),
                new(
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs",
                    "フォーカス依存の目印",
                    1,
                    "並列の全件実行でだけ落ちた実例（Space のパンとフォーカス）"
                ),
                new(
                    "tests/QuickER.Tests/Gui/Views/PropertyPanelMemoEditTests.cs",
                    "フォーカス依存の目印",
                    1,
                    "並列の全件実行でだけ落ちた実例（メモの編集のフォーカス）"
                )
            ) with
            {
                MinimumFiles = 3,
            },
            // スレッドプールで届く仕事（監視の通知・アクティブ化の合図・エンジンの破棄）の効果を上限つきで待つテストのクラスは、
            // 単独で走るコレクション（ThreadPoolDelivery か WindowActivation）に入れる（並列の全件・変異テストの初回の負荷で
            // スレッドプールの仕事が数十秒待たされ、上限を割って時々落ちる）。目印を含むのに属性の無いファイルを 1 件と数える
            // （文字列で読むので、コメントでの言及も数える。並列から外して失うのは実行時間だけなので、取りこぼさない側へ倒す）。
            // 効果を上限つきで待たないファイルは、理由つきで範囲から外す
            SourceRule.Forbid(
                "thread-pool-delivery-collection",
                "スレッドプールで届く仕事を上限つきで待つテストのクラスは単独で走るコレクション（[Collection(TestSupport.ThreadPoolDeliveryTestCollection.Name)] か WindowActivation）に入れる",
                SourceScope
                    .Under("tests/QuickER.Tests")
                    .Except(
                        "AI.Chat/AiChatDialogWindowTests.cs",
                        "ForceClose は後片づけにだけ呼び、エンジンの破棄の効果を待たない"
                    )
                    .Except(
                        "AI.Chat/ChatDialogHarness.cs",
                        "表のハーネス（テストを持たない）。終了の段は破棄の上限に 60 秒・10 秒を渡して製品の中で完了を待ち、表明は破棄の後の違反の一覧だけ"
                    )
                    .Except(
                        "AI.Chat/ChatDialogRows.Shutdown.cs",
                        "チャットのダイアログの表（ChatDialogTests）の行。破棄の上限 60 秒で完了まで待つ行と、ハングの行がほかのエンジンの破棄の合図を 10 秒待つ同じ形を持つが、まだ赤になっていない。表のクラスを単独へ移すと重いので並列のままにし、赤になったら単独へ移す"
                    )
                    .Except(
                        "AI.Mock/Dialog/MockDialogHarness.cs",
                        "表のハーネス（テストを持たない）。破棄の上限に Patience（60 秒）を渡して製品の中で完了を待つ"
                    )
                    .Except(
                        "AI.Mock/Dialog/MockDialogRows.Shutdown.cs",
                        "モック生成のダイアログの表の行。破棄の上限に Patience（60 秒）を渡して完了まで待つか、上限 5 秒の行は破棄の効果を待たずに例外の無いことだけを見る。赤になったら表のクラスを単独へ移す"
                    )
                    .Except(
                        "AI.Mock/Dialog/MockDialogRows.StateGaps.cs",
                        "モック生成のダイアログの表の行。破棄の上限に Patience（60 秒）を渡して完了まで待つか、上限 5 秒の行は破棄の効果を待たずに例外の無いことだけを見る。赤になったら表のクラスを単独へ移す"
                    )
                    .Except(
                        "Gui/Services/Lifecycle/LifecycleRows.Crash.cs",
                        "ハングする破棄で上限どおりに戻ることだけを見て、破棄の効果を待たない"
                    )
                    .Except(
                        "Gui/Services/Lifecycle/LifecycleRows.Faults.cs",
                        "ハングする破棄で上限どおりに戻ることだけを見て、破棄の効果を待たない"
                    ),
                GuardFinder.File(GuardReader.Text, FindThreadPoolDeliveryOffenders)
            ),
            // 目印の綴りが崩れて何も拾わなくなると、上の規則は黙って緑になる。目印ごとに 1 つ、既知のテストを拾えること
            SourceRule.Require(
                "thread-pool-delivery-markers",
                "目印は既知のスレッドプール待ちのテストを拾える（拾えないと上の規則が空振りする）",
                SourceScope.Files(
                    "tests/QuickER.Tests",
                    "tests/QuickER.Tests/Gui/Services/DocumentFileWatcherTests.cs",
                    "tests/QuickER.Tests/Gui/Services/SingleInstanceGuardTests.cs",
                    "tests/QuickER.Tests/AI.UI/EngineShutdownTests.cs",
                    "tests/QuickER.Tests/AI.Chat/AiChatDialogForceCloseTests.cs",
                    "tests/QuickER.Tests/AI.Chat/ChatDialogRows.Shutdown.cs"
                ),
                GuardFinder.File(GuardReader.Text, FindThreadPoolDeliveryMarker),
                new GuardKnown(
                    "tests/QuickER.Tests/Gui/Services/DocumentFileWatcherTests.cs",
                    "スレッドプール待ちの目印",
                    1,
                    "監視を作る目印。並列の全件実行と変異テストの初回でだけ落ちた実例（通知が 30 秒届かない）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/Gui/Services/SingleInstanceGuardTests.cs",
                    "スレッドプール待ちの目印",
                    1,
                    "アクティブ化の合図を待つ目印。公開の前のテストでだけ落ちた実例（合図が 5 秒届かない）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/AI.UI/EngineShutdownTests.cs",
                    "スレッドプール待ちの目印",
                    1,
                    "エンジンの破棄の目印。公開の前のテストでだけ落ちた実例（破棄が 5 秒の間に始まらない）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/AI.Chat/AiChatDialogForceCloseTests.cs",
                    "スレッドプール待ちの目印",
                    1,
                    "ダイアログの強制クローズの目印。公開の前のテストでだけ落ちた実例（破棄が 33 秒の間に始まらない）"
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/AI.Chat/ChatDialogRows.Shutdown.cs",
                    "スレッドプール待ちの目印",
                    1,
                    "VM のエンジンの破棄の目印（規則の範囲の除外にあるファイルで、目印の綴りだけを確かめる）"
                )
            ) with
            {
                MinimumFiles = 5,
            },
            // 合成のマウス・キーの入力を流すテストは、利用者の実際のマウスのボタンと修飾キーを混ぜないスコープ
            // （PhysicalInputKeys.Isolate）を使う。WPF のコントロールはボタンを、KeyBinding の照合は修飾キーを、スレッドのキーの
            // 状態の表から読むので、全件の実行中のほかのアプリのクリック・Ctrl などが結果を変える。結果がボタンの状態にも修飾キーにも
            // 左右されないテストは、理由つきで範囲から外す。目印を含むのに部品の呼び出しの無いファイルを 1 件と数える（文字列で読むので、
            // コメントでの言及も数える。取りこぼさない側へ倒す）
            SourceRule.Forbid(
                "synthetic-input-isolation",
                "合成のマウス・キーの入力を流すテストは PhysicalInputKeys.Isolate のスコープで、実際のマウスのボタンと修飾キーを待ってから固定する",
                SourceScope
                    .Under("tests/QuickER.Tests")
                    .Except(
                        "Gui/Behaviors/CanvasViewportBehaviorDetachTests.cs",
                        "見るのは Space の押下で立つパン待機だけ（パンの開始がボタンを読むのはマウスの押下の時）で、ボタンの状態を読むコントロールを置かない。"
                            + "Space の処理は修飾キーを読まず、窓へ直に発火するので KeyBinding の照合を通らない"
                    )
                    .Except(
                        "Gui/Behaviors/RubberBandBehaviorPressTests.cs",
                        "窓に載せない要素へ押下を流す（PresentationSource が無いので WPF はボタンを表から読まない）。押下の判定は押下元だけを見る。"
                            + "押下の時に読む Ctrl は Handled だけを変え、表明する保留の有無を変えない"
                    )
                    .Except(
                        "AI.Mock/MockGenerationDialogTests.cs",
                        "表明は押下の時点の確定とフォーカス（ButtonBase はボタンの状態を見る前にフォーカスする）と、反射で呼んだ OnClick の結果だけ。"
                            + "Enter はフォルダ欄の PreviewKeyDown へ直に発火し、その処理はキーだけを見る（修飾キーつきの束縛は別の欄にあり、KeyDown へ進まない）"
                    )
                    .Except(
                        "TestSupport/GuiFailureDiagnosticsTests.cs",
                        "失敗の記録の自己検査（流した入力が記録に載ることを見るだけで、コントロールの結果を表明しない）"
                    ),
                GuardFinder.File(GuardReader.Text, FindInputIsolationOffenders)
            ),
            // 目印の綴りが崩れて何も拾わなくなると、上の規則は黙って緑になる。部品を使う既知の 4 つ（エンジンのハーネス・Space のパン・
            // カードのドラッグ・列一覧の Delete）を目印が拾えること
            SourceRule.Require(
                "synthetic-input-markers",
                "合成の入力の目印は、部品を使う既知のテストを拾える（拾えないと上の規則が空振りする）",
                SourceScope.Files(
                    "tests/QuickER.Tests",
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasInputHarness.cs",
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs",
                    "tests/QuickER.Tests/Gui/Behaviors/DragBehaviorTests.cs",
                    "tests/QuickER.Tests/Gui/Views/ColumnGridDeleteKeyTests.cs"
                ),
                GuardFinder.File(GuardReader.Text, FindSyntheticInputMarker),
                new(
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasInputHarness.cs",
                    "合成の入力の目印",
                    1,
                    "入力の列のエンジン（全件でだけ利用者のクリックが混ざって落ちた実例）"
                ),
                new(
                    "tests/QuickER.Tests/Gui/Behaviors/CanvasViewportBehaviorSpaceKeyTests.cs",
                    "合成の入力の目印",
                    1,
                    "Space で押せることを見る（ButtonBase が Space の解放で表のボタンを読む）"
                ),
                new(
                    "tests/QuickER.Tests/Gui/Behaviors/DragBehaviorTests.cs",
                    "合成の入力の目印",
                    1,
                    "キャプチャを取った瞬間の擬似の移動が実際の左ボタンを読む"
                ),
                new(
                    "tests/QuickER.Tests/Gui/Views/ColumnGridDeleteKeyTests.cs",
                    "合成の入力の目印",
                    1,
                    "修飾キーなしの KeyBinding の Delete（照合が表の修飾キーを読み、全件でだけ利用者の Ctrl などが混ざって落ちた実例）"
                )
            ) with
            {
                MinimumFiles = 4,
            },
            // テストは窓の本当の前面を取りに行かない（Window.Activate も SetForegroundWindow も呼ばず、同じスレッドの中だけで
            // アクティブにする TestWindowActivation を通す）。前面を取ると、全件の実行の途中で戻った利用者がほかのアプリを
            // クリックした瞬間にテストの窓が非アクティブになり、フォーカスが消えて入力のテストが落ちる（利用者のキー入力も
            // テストの窓へ届く）。構文木で読むので、文字列・コメントの中の綴りと名前の違う呼び出しは数えない
            SourceRule.Forbid(
                "gui-test-foreground-activation",
                "テストは窓の前面を取りに行かない（Window.Activate・SetForegroundWindow を呼ばず TestWindowActivation を通す）",
                SourceScope.Under("tests/QuickER.Tests"),
                GuardFinder.Nodes(DescribeForegroundActivation)
            ),
            // テストの MainWindow の生成は共有の窓口（WpfApplicationTestSupport.CreateMainWindow / RunInIsolatedWindow）を通す。
            // MainWindow の生成は BAML のロードを伴い、複数の STA テストのクラスが同時に読むと XamlParseException で散発的に落ちる
            // （直列化は窓口が担う）。文字列で読むので、コメントの中の表記も数える
            SourceRule.Forbid(
                "wpf-main-window-creations",
                "MainWindow の生成は WpfApplicationTestSupport.CreateMainWindow / RunInIsolatedWindow を通す（BAML のロードの直列化を外すと --filter の実行で散発的に落ちる）",
                SourceScope.Under("tests/QuickER.Tests"),
                GuardFinder.File(
                    GuardReader.Text,
                    file => FindOccurrences(file, "new MainWindow" + "(")
                ),
                new GuardKnown(
                    "tests/QuickER.Tests/TestSupport/WpfApplicationTestSupport.cs",
                    "new MainWindow" + "(",
                    2,
                    "直列化の窓口そのもの（生成 1 か所と、窓口を通せという説明 1 か所）"
                )
            ),
            // テストが src・tests のソースをパースするときは ConditionalSourceParse を通す（1 通りの記号でパースすると、外れる分岐の
            // 禁止の呼び出しを見落とす）。Roslyn のパースの直接の呼び出し（メソッド名が ParseText / ParseSyntaxTree。受け手の書き方・
            // 完全修飾・using static を問わない）を数え、生成器・レンダラーの出力やテストが組み立てた文字列を 1 つの構成でコンパイル・
            // 読み取りするもの・入口そのもの・自己検査の対照とプローブだけを理由つきで許す
            SourceRule.Forbid(
                "direct-roslyn-parses",
                "ソースファイルの走査は ConditionalSourceParse を通し（#if のどの分岐も読む）、例外は理由つきで一覧に載せる",
                SourceScope.Under("tests"),
                GuardFinder.Nodes(DescribeDirectParse),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/FixedNames/FixedNameNamespaceTypes.cs",
                    "ParseText",
                    1,
                    DirectParseGeneratedOutput
                ),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/FixedNames/FixedNameTests.cs",
                    "ParseText",
                    1,
                    DirectParseGeneratedOutput
                ),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/GeneratedCodeCompiler.cs",
                    "ParseText",
                    1,
                    DirectParseGeneratedCompiler
                ),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/GeneratedFixedMemberDriftTests.cs",
                    "ParseText",
                    1,
                    DirectParseGeneratedOutput
                ),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/QueryCodegenDiagnosticsTests.cs",
                    "ParseText",
                    1,
                    DirectParseComposedSource
                ),
                new(
                    "tests/QuickER.Tests/CodeGen.CSharp/QueryLiteralEscapeScanTests.cs",
                    "ParseText",
                    1,
                    DirectParseGeneratedOutput
                ),
                new(
                    "tests/QuickER.Tests/TestSupport/ConditionalSourceParse.cs",
                    "ParseText",
                    2,
                    "src・tests のソースをパースする唯一の入口（基準の構文木と、記号の組み合わせごとの構文木）"
                ),
                new(
                    "tests/QuickER.Tests/TestSupport/ConditionalSourceParseTests.cs",
                    "ParseText",
                    2,
                    "自己検査の対照（1 通りのパースが分岐の中を見落とすことを示す）"
                ),
                new(
                    "tests/QuickER.Tests/TestSupport/SourceSymbolScan.cs",
                    "ParseText",
                    1,
                    "自己検査のプローブの文字列をコンパイルする（CompileProbe）"
                )
            ),
            // テストホストはサーバー GC で動かす。並列の全件実行では生成コードのコンパイルと総当たりが大量に割り当て、既定の
            // ワークステーション GC だと CPU を余したまま GC の待ちで全件の時間が倍になる（消しても赤になるテストは無く、遅くなるだけ）。
            // csproj を XML として読む（コメントの中の表記・条件つきの設定・true でない値は数えない）
            SourceRule.Require(
                "test-host-server-gc",
                "テストのプロジェクトはサーバー GC を有効にする（外すと全件実行が GC の待ちで倍に伸びる）",
                SourceScope.Files("tests/QuickER.Tests", TestProjectFile),
                GuardFinder.File(GuardReader.Xml, FindServerGcSettings),
                new GuardKnown(
                    TestProjectFile,
                    ServerGcSetting,
                    1,
                    "テストホストの GC の設定（runtimeconfig へ載る）"
                )
            ),
            // テストの一時フォルダは共有の部品 TestTempFolder で作る（%TEMP%\QuickERTests\<guid>・破棄で消す）。親の名前を自分で組むと、
            // 消し忘れ・失敗の経路での消し損ねを写すことになり、%TEMP% に残りが溜まる。Directory.CreateTempSubdirectory も TEMP の直下に
            // 前置きの名前を並べ（8.3 の短い名前がぶつかって作成が遅くなる）、消すのは呼び手任せになる。tests の全体（QuickER.Tests と
            // Integration）の文字列リテラル（補間の文字の部分を含む）と呼び出しを構文木で数える（条件コンパイルのどの分岐も読む）。
            // 作らない偽のパスは TestTempFolder.Root から組む。空振りの検知：既知の一覧の部品そのものの 1 件（拾えなくなると件数が合わない）
            SourceRule.Forbid(
                "test-temp-folder-root-copies",
                "テストの一時フォルダは TestTempFolder で作り、親の名前のリテラルと Directory.CreateTempSubdirectory を書かない（消し忘れを写さない）",
                SourceScope.Under("tests"),
                GuardFinder.Nodes(DescribeTestTempFolderCopy),
                new GuardKnown(
                    "tests/QuickER.Tests/TestSupport/TestTempFolder.cs",
                    $"\"{TestTempRootName}\"",
                    1,
                    "テストの一時フォルダの部品そのもの（親の名前の唯一の正本）"
                )
            ),
            // SQL Server のテスト用のデータベースは 1 つの入口で作る（失敗したときだけサーバーの中の記録を集める）。直に流すと、作成が 1802
            // だけで失敗したときに、コンテナと一緒に原因が消える。文字列の式ごとに数える（連結・補間は 1 つの文にして読む）。MySQL の文は、
            // 名前のバッククォートの引用か、MySQL のフィクスチャにしか無い root の口の引数で見分ける。
            // 空振りの検知：既知の一覧の入口そのものの 1 件（拾えなくなると件数が合わない）
            SourceRule.Forbid(
                "sqlserver-create-database-entry",
                "SQL Server のテスト用のデータベースは SqlServerContainerFixture.CreateDatabaseAsync で作り、CREATE DATABASE を直に流さない（作成の失敗の原因が残らない）",
                SourceScope.Under("tests/QuickER.Tests.Integration"),
                GuardFinder.Nodes(DescribeSqlServerDatabaseCreation),
                new GuardKnown(
                    "tests/QuickER.Tests.Integration/SqlServerDatabaseCreation.cs",
                    CreateDatabaseStatement,
                    1,
                    "データベースを作る入口そのもの（失敗したら記録を集める）"
                )
            ),
        ];

    /// <summary>データベースを作る文の表記</summary>
    private const string CreateDatabaseStatement = "CREATE DATABASE";

    /// <summary>データベースを作る文（名前をバッククォートで引用した MySQL の文は除く）</summary>
    private static readonly Regex SqlServerCreateDatabase = new(
        @"\bCREATE\s+DATABASE\b(?!\s+(?:IF\s+NOT\s+EXISTS\s+)?`)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>QuickER.Tests のプロジェクトファイル</summary>
    private const string TestProjectFile = "tests/QuickER.Tests/QuickER.Tests.csproj";

    /// <summary>サーバー GC を有効にする設定の表記</summary>
    private const string ServerGcSetting = "ServerGarbageCollection=true";

    /// <summary>
    /// 条件の無い PropertyGroup の中で、条件の無い <c>ServerGarbageCollection</c> の値が true のもの
    /// （MSBuild の真偽値は大文字小文字を区別しないので、前後の空白を除いて大小を無視して比べる）
    /// </summary>
    private static IEnumerable<GuardFinding> FindServerGcSettings(GuardFile file) =>
        XDocument
            .Parse(file.Text, LoadOptions.SetLineInfo)
            .Descendants()
            .Where(element =>
                element.Name.LocalName == "ServerGarbageCollection"
                && element.Parent?.Name.LocalName == "PropertyGroup"
                && element.Attribute("Condition") is null
                && element.Parent.Attribute("Condition") is null
                && string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)
            )
            .Select(element => new GuardFinding(
                ServerGcSetting,
                ((IXmlLineInfo)element).LineNumber
            ));

    /// <summary>範囲から、根の下の名前の末尾が同じファイルを 1 つずつ除く（いまあるファイルを列挙して除外にする）</summary>
    private static SourceScope ExceptSuffix(SourceScope scope, string suffix, string reason) =>
        SourceFiles
            .Enumerate(scope.Root, "*" + scope.Extension)
            .Select(file => file.AreaRelativePath)
            .Where(path => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Aggregate(scope, (current, path) => current.Except(path, reason));

    /// <summary>直後に共通の設定が続かないプロバイダの指定（何かは呼び出しの表記・行は呼び出しの行）</summary>
    private static IEnumerable<GuardFinding> FindProviderCallsWithoutSharedOptions(GuardFile file)
    {
        foreach (Match match in EfCoreProviderCall.Matches(file.Text))
        {
            var close = MatchingParenthesis(file.Text, match.Index + match.Length - 1);
            var rest = file.Text[(close + 1)..].TrimStart();

            if (!rest.StartsWith(EfCoreSharedOptions, StringComparison.Ordinal))
            {
                yield return new GuardFinding(match.Value, file.LineAt(match.Index));
            }
        }
    }

    /// <summary>開き括弧の位置から、対応する閉じ括弧の位置を返す（文字列・文字のリテラルの中の括弧は数えない）</summary>
    private static int MatchingParenthesis(string text, int open)
    {
        var depth = 0;

        for (var i = open; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '"':
                    i = SkipLiteral(text, i, '"');
                    break;
                case '\'':
                    i = SkipLiteral(text, i, '\'');
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;

                    if (depth == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        throw new InvalidOperationException($"閉じ括弧が見つからない（位置 {open}）");
    }

    /// <summary>リテラルの終わりの位置を返す（逐語的文字列の "" と、通常のリテラルの \ のエスケープを扱う）</summary>
    private static int SkipLiteral(string text, int start, char quote)
    {
        var verbatim = quote == '"' && start > 0 && text[start - 1] == '@';

        for (var i = start + 1; i < text.Length; i++)
        {
            if (!verbatim && text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == quote)
            {
                if (verbatim && i + 1 < text.Length && text[i + 1] == quote)
                {
                    i++;
                }
                else
                {
                    return i;
                }
            }
        }

        return text.Length - 1;
    }

    /// <summary>本文でいちばん前にある目印の位置（目印が無ければ null）</summary>
    private static int? FirstWindowActivationMarker(string text) =>
        WindowActivationMarkers
            .Select(marker => text.IndexOf(marker, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .Select(index => (int?)index)
            .Min();

    /// <summary>目印を含むのに Collection 属性の無いファイル（1 ファイル 1 件・行は最初の目印の行）</summary>
    private static IEnumerable<GuardFinding> FindWindowActivationOffenders(GuardFile file) =>
        FirstWindowActivationMarker(file.Text) is { } index
        && !WindowActivationCollectionAttribute.IsMatch(file.Text)
            ? [new GuardFinding("Collection 属性の無いフォーカス依存のソース", file.LineAt(index))]
            : [];

    /// <summary>目印を含むファイル（1 ファイル 1 件・行は最初の目印の行）</summary>
    private static IEnumerable<GuardFinding> FindWindowActivationMarker(GuardFile file) =>
        FirstWindowActivationMarker(file.Text) is { } index
            ? [new GuardFinding("フォーカス依存の目印", file.LineAt(index))]
            : [];

    /// <summary>
    /// スレッドプールの仕事を待つ目印を含むのに、単独で走るコレクション（ThreadPoolDelivery・WindowActivation）の属性の無いファイル
    /// （1 ファイル 1 件・行は最初の目印の行）
    /// </summary>
    /// <remarks>
    /// WindowActivation も受けるのは、どちらも <c>DisableParallelization</c> で並列のテストが全部終わってから単独で走り、
    /// スレッドプールを分け合わない効き目が同じだから（クラスは 1 つのコレクションにしか入れない）。
    /// </remarks>
    private static IEnumerable<GuardFinding> FindThreadPoolDeliveryOffenders(GuardFile file) =>
        FirstThreadPoolDeliveryMarker(file.Text) is { } index
        && !ThreadPoolDeliveryCollectionAttribute.IsMatch(file.Text)
        && !WindowActivationCollectionAttribute.IsMatch(file.Text)
            ?
            [
                new GuardFinding(
                    "単独で走るコレクションに無いスレッドプール待ちのテスト",
                    file.LineAt(index)
                ),
            ]
            : [];

    /// <summary>スレッドプールの仕事を待つ目印を含むファイル（1 ファイル 1 件・行は最初の目印の行）</summary>
    private static IEnumerable<GuardFinding> FindThreadPoolDeliveryMarker(GuardFile file) =>
        FirstThreadPoolDeliveryMarker(file.Text) is { } index
            ? [new GuardFinding("スレッドプール待ちの目印", file.LineAt(index))]
            : [];

    /// <summary>スレッドプールの仕事を待つ目印の最初の位置（無ければ null）</summary>
    private static int? FirstThreadPoolDeliveryMarker(string text) =>
        ThreadPoolDeliveryMarkers
            .Select(marker => text.IndexOf(marker, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .Select(index => (int?)index)
            .Min();

    /// <summary>合成の入力の目印の最初の位置（無ければ null）</summary>
    private static int? FirstSyntheticInputMarker(string text) =>
        SyntheticInputMarkers
            .Select(marker => text.IndexOf(marker, StringComparison.Ordinal))
            .Where(index => index >= 0)
            .Select(index => (int?)index)
            .Min();

    /// <summary>目印を含むのに部品の呼び出しの無いファイル（1 ファイル 1 件・行は最初の目印の行）</summary>
    private static IEnumerable<GuardFinding> FindInputIsolationOffenders(GuardFile file) =>
        FirstSyntheticInputMarker(file.Text) is { } index
        && !file.Text.Contains(InputIsolationCall, StringComparison.Ordinal)
            ?
            [
                new GuardFinding(
                    "実際のマウスのボタン・修飾キーを混ぜるおそれのある合成の入力",
                    file.LineAt(index)
                ),
            ]
            : [];

    /// <summary>合成の入力の目印を含むファイル（1 ファイル 1 件）</summary>
    private static IEnumerable<GuardFinding> FindSyntheticInputMarker(GuardFile file) =>
        FirstSyntheticInputMarker(file.Text) is { } index
            ? [new GuardFinding("合成の入力の目印", file.LineAt(index))]
            : [];

    /// <summary>節が Roslyn のパースの直接の呼び出しなら、そのメソッド名（メソッド名で判定する）</summary>
    private static string? DescribeDirectParse(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax invocation)
        {
            return null;
        }

        var name = invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => null,
        };

        return name is "ParseText" or "ParseSyntaxTree" ? name : null;
    }

    /// <summary>
    /// 節がテストの一時フォルダの写し（親の名前を含む文字列リテラル・補間の文字の部分、CreateTempSubdirectory の呼び出し）なら、その表記
    /// </summary>
    /// <remarks>
    /// 親の名前は「含む」で見る（<c>"QuickERTests_" + guid</c> や <c>$"QuickERTests-blocked-{guid}"</c> のように、前置きにして
    /// TEMP の直下へ作る写しも拾う）。コメント・XML ドキュメントは構文木の節ではないので数えない。
    /// </remarks>
    private static string? DescribeTestTempFolderCopy(SyntaxNode node) =>
        node switch
        {
            LiteralExpressionSyntax literal
                when literal.Token.Value is string value
                    && value.Contains(TestTempRootName, StringComparison.Ordinal) =>
                $"\"{TestTempRootName}\"",
            InterpolatedStringTextSyntax text
                when text.TextToken.ValueText.Contains(
                    TestTempRootName,
                    StringComparison.Ordinal
                ) => $"\"{TestTempRootName}\"",
            InvocationExpressionSyntax invocation
                when invocation.Expression switch
                {
                    MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                    IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                    _ => null,
                } == CreateTempSubdirectoryName => CreateTempSubdirectoryName,
            _ => null,
        };

    /// <summary>節が SQL Server のデータベースを作る文を含む文字列の式（連結・括弧を含むいちばん外側）なら、その表記</summary>
    /// <remarks>
    /// 補間の穴と文字列でない項は 1 つの目印にして読むので、語が穴や変数の中にある形は拾わない。
    /// </remarks>
    private static string? DescribeSqlServerDatabaseCreation(SyntaxNode node) =>
        node is ExpressionSyntax expression
        && !IsPartOfConcatenation(expression)
        && FlattenString(expression) is { } text
        && SqlServerCreateDatabase.IsMatch(text)
        && !expression
            .Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation => InvokedName(invocation) == "ExecuteAsRootAsync")
            ? CreateDatabaseStatement
            : null;

    /// <summary>式が文字列の連結の項か、括弧の中身か</summary>
    private static bool IsPartOfConcatenation(ExpressionSyntax expression) =>
        expression.Parent
            is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression }
                or ParenthesizedExpressionSyntax;

    /// <summary>文字列の式を 1 つの文にする（読めない項は、語と文をつながない目印。文字列の式でなければ null）</summary>
    private static string? FlattenString(ExpressionSyntax expression) =>
        expression switch
        {
            LiteralExpressionSyntax { Token.Value: string value } => value,
            InterpolatedStringExpressionSyntax interpolated => string.Concat(
                interpolated.Contents.Select(content =>
                    content is InterpolatedStringTextSyntax text
                        ? text.TextToken.ValueText
                        : UnreadableStringPart
                )
            ),
            ParenthesizedExpressionSyntax parenthesized => FlattenString(parenthesized.Expression),
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } add => (
                FlattenString(add.Left),
                FlattenString(add.Right)
            ) switch
            {
                (null, null) => null,
                var (left, right) => (left ?? UnreadableStringPart)
                    + (right ?? UnreadableStringPart),
            },
            _ => null,
        };

    /// <summary>文字列の式の中の、構文だけでは値が分からない部分の目印</summary>
    private const string UnreadableStringPart = " ? ";

    /// <summary>
    /// 節が窓の前面を取りに行く書き方（引数の無い <c>Activate()</c> の呼び出し・<c>SetForegroundWindow</c> の宣言と呼び出し）なら、
    /// その表記
    /// </summary>
    /// <remarks>
    /// tests のソースはシンボルで組まない（<see cref="SourceSymbolScan"/> は src だけ）ので、名前で読む。引数の無い
    /// <c>Activate()</c> を呼ぶ型は、テストでは <see cref="System.Windows.Window"/> だけ。受け手を書かない呼び出し（窓の派生の
    /// 中）も拾う。名前の違う <c>ActivateWithinThread</c>・<c>AllowSetForegroundWindow</c> は拾わない。
    /// </remarks>
    private static string? DescribeForegroundActivation(SyntaxNode node) =>
        node switch
        {
            InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } invocation
                when InvokedName(invocation) == "Activate" => "Window.Activate",
            InvocationExpressionSyntax invocation
                when InvokedName(invocation) == "SetForegroundWindow" => "SetForegroundWindow",
            MethodDeclarationSyntax { Identifier.ValueText: "SetForegroundWindow" } =>
                "SetForegroundWindow",
            _ => null,
        };

    /// <summary>呼び出しのメソッド名（受け手つき・受け手なし。それ以外の形は null）</summary>
    private static string? InvokedName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => null,
        };
}
