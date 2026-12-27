<#
.SYNOPSIS
    変異テスト（Stryker.NET）を 1 つの範囲で流す。mutation.yml と手元の実行の両方がこのスクリプトを呼ぶ。

.DESCRIPTION
    Stryker 5 は、渡したソリューションの中のプロジェクトのパスが ../ で始まると、テストを 0 件と数えて止まる。
    そこで、正本 stryker/QuickER.TestsOnly.slnx から ../ を外した写しをリポジトリのルートに一時の名前で作り、
    ルートを作業フォルダにして Stryker を呼び、終わったら（失敗しても）写しを消す。

    写しをルートに残すと、ルートで引数なしの dotnet build / dotnet test が MSB1011（ソリューションが 2 つ）で止まる。
    だから必ず消し、念のため .gitignore にも入れている。

    範囲・除外・点数で赤にしない設定・初回のテストの失敗で止める設定は stryker/<範囲>.json が持つ
    （Stryker は設定の solution を読まないので、ソリューションはここで -s に渡す）。
    範囲ごとのソリューションと環境変数は、下の表 $targetSettings の 1 か所だけが持つ（ワークフローには書かない）。
    表に無い範囲は、正本 stryker/QuickER.TestsOnly.slnx で、環境をそのまま流す。
    表の変数は Stryker を呼ぶ間だけ立て（外し）、終わったら元へ戻す。

    結果のフォルダには、HTML・JSON の報告と logs/ のログ（-L）が書かれる。要約はそのログから Safe Mode と Dubious を読む。
    このスクリプトは、範囲・ソリューション・立てた変数・外した変数・呼び直した回数を結果のフォルダの run-environment.json に書く（成否に依らず）。
    要約はそれを読んで「実行の環境」を出す。

    ネイティブコマンドの失敗は pwsh を止めないので、Stryker の終了コードを見て、0 でなければ失敗にする。

    Stryker の MTP の実行器は、テストのサーバー（テストのプロジェクトの exe）が接続して来るのを固定の 30 秒だけ待つ
    （待つ時間を変える設定は無い）。間に合わないと、テストのサーバーを起動できなかったとしてテストの発見に失敗し、止まる（終了コードは 0 でない）。
    そこで、Stryker が失敗し、かつ、その 1 回の呼び出しがログ（結果のフォルダの logs/*.txt）に
    下の $testServerStartFailureLogText を含む行を足したときだけ、同じ引数・同じ環境でもう 1 回だけ呼ぶ。
    その行を足していない失敗（初回のテストの失敗・ビルドの失敗など）と 2 回目の失敗は、呼び直さずに失敗にする。
    ログは日付ごとのファイルに追記されるので、行があるかでなく、呼び出しの前後の行の数を比べる。
    呼び直した回数は、警告の行と run-environment.json の testServerStartRetries に残す（要約が読む）。-TestsOnly では呼び直さない。

    表の TestNamespaces は、流すテストを名前空間で絞る。Stryker の test-case-filter は使わない（渡るのは VSTest の書式の --filter で、
    名前空間の完全一致を書けず、xunit は名前空間の絞り込みと VSTest の絞り込みを同時に使えない）。代わりに、
    テストのプラットフォーム（Microsoft.Testing.Platform 2.3 以降）の設定の環境変数で、テストのプロジェクトの exe に xunit の絞り込みを渡す：
    名前空間ごとに commandLineOptions__filter-namespace__<添字>（添字は 0 から）を立てる。MTP は環境変数の __ を : と読み、
    設定の commandLineOptions:filter-namespace をコマンドラインの --filter-namespace と同じに扱う。
    絞り込みは発見の段で効くので、外したテストは初回のテストの実行にもテスト 1 件ずつのカバレッジの取得にも入らない
    （実行時のスキップでは、スキップになるテストも 1 件ずつの取得に入るので、取得の時間が縮まない）。
    表の ExcludedTestClasses は、名前空間で絞ったテストからクラスを除く：クラスごとに commandLineOptions__filter-not-class__<添字>
    （添字は 0 から）を立てる（コマンドラインの --filter-not-class と同じ。xunit は種類の違う絞り込みを AND で組み、not は除く）。
    xunit は名前空間の絞り込み（simple filter）と VSTest の --filter を混ぜると断るので、この変数を立てた範囲で --filter を足さない。

    -TestsOnly を付けると、Stryker を呼ぶ代わりに、同じ手順で表の変数を立てて（外して）、表の TestProject を
    dotnet test --no-build で流す（ソリューションの写しは作らない。流すテストは表の TestNamespaces の絞り込みで決まる）。Stryker の最初のテストの実行と同じ環境でだけ落ちるテスト
    （種を減らすと外れるはずの表明が外れていない、など）を、週 1 回の変異テストより前に普段の CI（ci.yml）で捕まえるため。
    表に TestProject の無い範囲は、何もせずに断る（CI の範囲の取り違えを「何もしないで緑」にしない）。

.PARAMETER Target
    範囲の名前（stryker/<Target>.json の拡張子を除いた名前。例：model）。

.PARAMETER OutputDirectory
    結果を書くフォルダ。相対パスは呼び出し元の作業フォルダから解く。

.PARAMETER Concurrency
    Stryker の並列度（テストを流す実行器の数）。既定値を持たせない（ホストのランナーと手元で適した値が違う）。

.PARAMETER TestsOnly
    Stryker を呼ばず、範囲の表の環境で表のテストだけを流す。

.EXAMPLE
    ./scripts/run-mutation.ps1 -Target model-rest -OutputDirectory ./artifacts/stryker/model-rest -Concurrency 8

.EXAMPLE
    ./scripts/run-mutation.ps1 -Target provider-sync-selection -TestsOnly -OutputDirectory ./artifacts/mutation-env
#>
[CmdletBinding(DefaultParameterSetName = 'Stryker')]
param(
    [Parameter(Mandatory = $true)][string]$Target,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Parameter(Mandatory = $true, ParameterSetName = 'Stryker')][int]$Concurrency,
    [Parameter(Mandatory = $true, ParameterSetName = 'TestsOnly')][switch]$TestsOnly
)

$ErrorActionPreference = 'Stop'

# Stryker がテストのサーバーを起動できなかったときにログへ書く行の決まった部分と、呼び直す回数の上限
$testServerStartFailureLogText = 'Failed to start test server for'
$testServerStartRetryLimit = 1

# 結果のフォルダの logs の直下の *.txt（Stryker の -L のログ。要約が読む範囲と同じ）にある、テストのサーバーを起動できなかった行の数
function Get-TestServerStartFailureLineCount {
    param([Parameter(Mandatory = $true)][string]$LogDirectory)

    $count = 0

    if (Test-Path -LiteralPath $LogDirectory -PathType Container) {
        foreach ($logFile in [System.IO.Directory]::EnumerateFiles($LogDirectory, '*.txt')) {
            foreach ($line in [System.IO.File]::ReadLines($logFile)) {
                if ($line.Contains($testServerStartFailureLogText)) {
                    $count++
                }
            }
        }
    }

    return $count
}

# 範囲ごとのソリューションと環境変数（表に無い範囲は、テストだけのソリューション・環境はそのまま）。
# 変数の名前は Integration のテストの定数と同じ（ParityTests の行 mutation-script-variables-match-test-constants が照合する）。
# TestNamespaces の名前空間は、どれも tests/ のテストのソースが宣言する名前空間に当たる（ParityTests の行 mutation-script-test-namespaces-exist が照合する）。
# - 同期の計画の 4 つの範囲（provider-sync-selection・provider-sync-selection-rules・provider-sync-rebuilds・provider-sync-steps。範囲ごとに週 1 回のジョブの
#   上限 330 分に収まるよう、ファイル単位で変異の検査の時間がおよそ等しくなるように割る）：同期の計画の変異を殺すテストの多くは Integration の Docker の要らないテスト
#   （同期計画の総当たり・期待の行）にあるので、Integration を足したソリューションで流す。コンテナのフィクスチャは起動しない（QUICKER_SKIP_DOCKER。
#   厳格モードの宣言 QUICKER_REQUIRE_DOCKER は両立しないので外す）。同期計画の総当たりの種を減らす（既定の数のままだと、総当たりがほぼ全部の変異を通り、
#   変異 1 回の検査が約 100 秒かかる）。
#   流すテストは、QuickER.Provider を SUT とする QuickER.Tests の単体テスト（Provider のミラーのフォルダ）と Integration の同期計画の総当たりに絞る
#   （2026-11-28 の provider-sync-steps の結果で、Killed 741 件をこの 2 つのどちらかが殺していた。絞る前は 2 つのソリューションの 24,771 件を
#   1 件ずつカバレッジを取り、その段だけで約 3 時間かかって provider-sync-selection が上限で取り消された）。
#   さらに QuickER.Tests.Provider の方言の型の表と識別子の表を除く（2 つのクラスは同期の計画のソースを 1 行も通らないので、落とす変異は無い）。
#   -TestsOnly では、同じ絞り込みで Integration の同期計画のテスト（総当たり・能力の組の網・期待の行）を流す。
#   4 つの範囲は同じ設定を指す（写しを作らない）
# - Model の 3 つの範囲（model-constraint-names・model-entity・model-rest）：テストだけのソリューションで、環境の変数は立てない。
#   範囲ごとに違う設定を指し、流すテストを、その範囲の変異を殺すテストのいる名前空間に絞り、さらに重いクラスと件数の多いクラスを除く
#   （日付の違う 2 回以上の結果で、外すテストの全部をまとめて除いても、どの変異も残るテストが殺すか覆っていた）。QuickER.Tests.Model だけにすると
#   落とす変異が出る＝ツール・形式の往復・方言の DDL の表が Model の振る舞いを通しで殺している。
#   名前空間は末尾に * を付けない完全一致（QuickER.Tests.Provider* にすると方言のフォルダが増えるが、そこだけが殺す変異は無い）。
#   範囲ごとに分けるのは、ツールの往復のテスト（ToolRoundTripTests）と、リレーションの名前の総当たり（ToolNameFormTests・1 本で約 22 秒）が
#   見張るのが RelationshipSelectionNames.cs だから（そのファイルは model-entity に置き、ほかの 2 つの範囲ではその 2 つのクラスを除く。
#   ToolRoundTripTests だけが殺す変異がそのファイルにだけあることは結果で確かめた。ToolNameFormTests だけが殺す変異が
#   ほかの 2 つの範囲に無いことは確かめていない）。
#   除く向きなので、名前空間に足したテストは自動で入り、除いたクラスにだけ殺せる変異ができても Survived として要約に出る。
#   根拠の結果・選び直し方・合図は tests/QuickER.Tests/TestSupport/CLAUDE.mutation-filters.md の「変異テストの流すテストの絞り込み」。
#   -TestsOnly は持たない（立てるのは絞り込みだけで、絞ったテストは普段の CI の全件の一部）
# - Provider の 6 つの範囲（provider-diff-service・provider-diff-rest・provider-rebuild-detector・provider-rest-main・provider-rest-sql・
#   provider-sql-type-text）：テストだけのソリューションで、環境の変数は立てない。Model と同じ仕組みで、流すテストを範囲ごとに、その範囲の変異を
#   殺すテストのいる名前空間に絞る（2026-12-12 の 5 つの範囲と 2026-12-05 の 6 つの範囲の結果で、どちらの週も Killed・Survived・Timeout を 1 件も落とさない
#   名前空間の集まり。1 週だけで選ぶと、もう 1 週の変異を落とす集まりになることがあった）。範囲ごとに分けるのは、static の変異が発見した全部の
#   テストで流れるから（範囲を合わせた集まりにすると、static の変異を持つ範囲が要らないテストまで流す）。さらに方言の表のクラス
#   （型の表 3,798 件・DDL の表 1,118 件・識別子の表 313 件）のうち、その範囲でそのクラスだけが殺すか覆う変異が 0 件のものを除く。
#   絞る前は 17,849 件を範囲ごとに 1 件ずつカバレッジを取っていた（12-12 は差分の残り 2:46〜型の表記 5:27、再構築の判定は取り消し）。
#   選び直す合図は、static でない変異の Survived か NoCoverage が増え、その変異を手で当てて新しいプロセスで範囲の集合を流しても生き残るとき
#   （要約の増減だけでは選び直さない。static の変異を持つ範囲は、テストサーバーに残った static の値で点数が回ごとに動く）・範囲のファイルの改名・
#   名前空間の改名・殺すテストの移動・除いたクラスの改名と分割。
#   選び直し方は tests/QuickER.Tests/TestSupport/CLAUDE.mutation-filters.md の「変異テストの流すテストの絞り込み」。-TestsOnly は持たない（Model と同じ理由）
# - 型のトークンの範囲（provider-type-token）：型の表記の範囲（provider-sql-type-text）と同じ設定を指す（写しを作らない）。
#   どちらも型の表記と型のトークンを読む QuickER.Tests.Provider のテストが殺す範囲で、Stryker 5.2.0 の手元の実行（2026-12-14・並列度 8）で、
#   絞ると 11 分で点数は 99.09%（絞らない CI の 2026-11-28 と同じ・static の 26 件も全部 Killed）、NoCoverage の 1 件は集合の外のテストでも
#   殺せず、絞りで落とした変異は 0 件だった。絞らない形は、static の変異を全テストで検査する間に GUI のテストで止まり、2.5 時間で 109 件中 21 件しか始まらなかった
# - CodeGen のエスケープの範囲（codegen-escapes）：テストだけのソリューションで、環境の変数は立てない。流すテストを、生成の入口を通る
#   名前空間（CodeGen.CSharp と生成フィクスチャの下・サンプル・公開 API・CLI・MCP）と、範囲のファイルの集合の外が覆う行を全部覆う
#   形式の往復の名前空間に絞る（2026-12-14 に集合の外の名前空間ごとに coverlet で確かめた）。さらに計装の下で 1 件の取得が上限を超える
#   重い 4 クラス（書式のカルチャ・簡易 DSL の総当たり・名前の総当たり・パラメータ名）を除く（除かないと取得の時間切れで Dubious になり、
#   全部の変異の検査に足されて 1 件が上限まで延びる）。同じ理由で、CodeGen.CSharp は末尾に * を付けずに 2 つの名前空間を書き、
#   下の総当たり（CodegenConfig.FixedNames・CodegenConfig.ColumnRoles）を入れない。除いたクラスが殺す変異は残余（tests/QuickER.Tests/TestSupport/CLAUDE.mutation-scopes.md
#   「変異テストの範囲と時間」の CodeGen の範囲の項）。-TestsOnly は持たない
# - CodeGen の診断の範囲（codegen-diagnostics・休止中）：エスケープの範囲と同じ形で、流すテストに CodeGen.UI を足す（範囲のファイルの
#   集合の外が覆う行を、形式の往復と CodeGen.UI が全部覆う。2026-12-14 に coverlet で確かめた）。除くクラスはエスケープと同じ 4 つ。
#   診断とクエリは CodeGen.CSharp* のままなので、再開するときは、エスケープが入れない 2 つの総当たりの扱いを先に決める
# - CodeGen のクエリの範囲（codegen-queries・休止中）：エスケープの範囲と同じ形で、流すテストに MCP のツールを足す。除くクラスは
#   簡易 DSL の総当たりを除いた 3 つ（簡易 DSL の総当たりは docs の意味をオラクルで照らしてクエリの範囲の変異を殺す網なので残す）。
#   診断とクエリの範囲は休止中でも表に置く（再開のときにそのまま流せる。休止の理由と再開の合図は上のエスケープの項が指す節）。
#   CodeGen の残りの範囲（codegen-rest・休止中）は表に置かない
$modelConstraintNamesSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Model',
        'QuickER.Tests.Mcp.Tools',
        'QuickER.Tests.Gui.ViewModels',
        'QuickER.Tests.Gui.Services.FormatRoundTrip',
        'QuickER.Tests.Provider'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests',
        'QuickER.Tests.Mcp.Tools.ToolRoundTripTests',
        'QuickER.Tests.Mcp.Tools.ToolNameFormTests',
        'QuickER.Tests.Provider.IdentifierLimitEntryTests',
        'QuickER.Tests.Mcp.Tools.QueryToolGenerationRuleTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeMermaidTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeCSharpReverseTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatShapeDbmlTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$modelEntitySettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Model',
        'QuickER.Tests.Db.UI.ImportSync',
        'QuickER.Tests.Mcp.Tools',
        'QuickER.Tests.Gui.ViewModels',
        'QuickER.Tests.Gui.Services.FormatRoundTrip',
        'QuickER.Tests.Provider'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$modelRestSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Model',
        'QuickER.Tests.Mcp.Tools',
        'QuickER.Tests.Gui.ViewModels',
        'QuickER.Tests.Gui.Services.FormatRoundTrip',
        'QuickER.Tests.Provider'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests',
        'QuickER.Tests.Gui.Services.FormatRoundTrip.FormatSameDatabaseTests',
        'QuickER.Tests.Mcp.Tools.ToolRoundTripTests',
        'QuickER.Tests.Mcp.Tools.ToolNameFormTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$syncPlannerSettings = @{
    Solution = 'stryker/QuickER.TestsWithIntegration.slnx'
    TestProject = 'tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj'
    TestNamespaces = @('QuickER.Tests.Provider*', 'QuickER.Tests.Integration.Dialects.SyncPlanFuzz')
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests'
    )
    Set = [ordered]@{
        QUICKER_SKIP_DOCKER = '1'
        QUICKER_SYNC_FUZZ_SEEDS = '100'
        QUICKER_SYNC_CAPNET_SEEDS = '500'
    }
    Remove = @('QUICKER_REQUIRE_DOCKER')
}
$providerDiffServiceSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Provider',
        'QuickER.Tests.Db.UI.ImportSync'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$providerDiffRestSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Provider',
        'QuickER.Tests.CodeReverse.CSharp',
        'QuickER.Tests.Db.UI.ImportSync',
        'QuickER.Tests.Provider.SqlServer',
        'QuickER.Tests.Gui.Services.FormatRoundTrip'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectDdlTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$providerRebuildDetectorSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Provider',
        'QuickER.Tests.Provider.Sqlite'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$providerRestMainSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Provider',
        'QuickER.Tests.GeneratedBinaryFixture',
        'QuickER.Tests.Provider.MySql',
        'QuickER.Tests.Provider.Oracle',
        'QuickER.Tests.Docs',
        'QuickER.Tests.Db.UI.ImportSync',
        'QuickER.Tests.Cli',
        'QuickER.Tests.Gui.UndoRedo',
        'QuickER.Tests.CodeGen.CSharp'
    )
    ExcludedTestClasses = @('QuickER.Tests.Provider.DialectIdentifierTableTests')
    Set = [ordered]@{}
    Remove = @()
}
$providerRestSqlSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.Provider',
        'QuickER.Tests.GeneratedRemoteServiceFixture',
        'QuickER.Tests.Samples',
        'QuickER.Tests.Cli',
        'QuickER.Tests.CodeGen.CSharp.CodegenConfig',
        'QuickER.Tests.CodeGen.CSharp',
        'QuickER.Tests.Provider.Sqlite'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.Provider.DialectTypeTableTests',
        'QuickER.Tests.Provider.DialectIdentifierTableTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$providerSqlTypeTextSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @('QuickER.Tests.Provider')
    ExcludedTestClasses = @('QuickER.Tests.Provider.DialectIdentifierTableTests')
    Set = [ordered]@{}
    Remove = @()
}
$codegenEscapesSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.CodeGen.CSharp',
        'QuickER.Tests.CodeGen.CSharp.CodegenConfig',
        'QuickER.Tests.Generated*',
        'QuickER.Tests.Samples',
        'QuickER.Tests.PublicApi',
        'QuickER.Tests.Cli',
        'QuickER.Tests.Mcp',
        'QuickER.Tests.Gui.Services.FormatRoundTrip'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.GeneratedFixture.CultureInvariantGenerationTests',
        'QuickER.Tests.CodeGen.CSharp.DslConditionFuzzTests',
        'QuickER.Tests.CodeGen.CSharp.NameIdentityGenerationFuzzTests',
        'QuickER.Tests.CodeGen.CSharp.QueryParameterNameSafetyTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$codegenDiagnosticsSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.CodeGen.CSharp*',
        'QuickER.Tests.Generated*',
        'QuickER.Tests.Samples',
        'QuickER.Tests.PublicApi',
        'QuickER.Tests.Cli',
        'QuickER.Tests.Mcp',
        'QuickER.Tests.Gui.Services.FormatRoundTrip',
        'QuickER.Tests.CodeGen.UI'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.GeneratedFixture.CultureInvariantGenerationTests',
        'QuickER.Tests.CodeGen.CSharp.DslConditionFuzzTests',
        'QuickER.Tests.CodeGen.CSharp.NameIdentityGenerationFuzzTests',
        'QuickER.Tests.CodeGen.CSharp.QueryParameterNameSafetyTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$codegenQueriesSettings = @{
    Solution = 'stryker/QuickER.TestsOnly.slnx'
    TestNamespaces = @(
        'QuickER.Tests.CodeGen.CSharp*',
        'QuickER.Tests.Generated*',
        'QuickER.Tests.Samples',
        'QuickER.Tests.PublicApi',
        'QuickER.Tests.Cli',
        'QuickER.Tests.Mcp',
        'QuickER.Tests.Gui.Services.FormatRoundTrip',
        'QuickER.Tests.Mcp.Tools'
    )
    ExcludedTestClasses = @(
        'QuickER.Tests.GeneratedFixture.CultureInvariantGenerationTests',
        'QuickER.Tests.CodeGen.CSharp.NameIdentityGenerationFuzzTests',
        'QuickER.Tests.CodeGen.CSharp.QueryParameterNameSafetyTests'
    )
    Set = [ordered]@{}
    Remove = @()
}
$targetSettings = @{
    'model-constraint-names' = $modelConstraintNamesSettings
    'model-entity' = $modelEntitySettings
    'model-rest' = $modelRestSettings
    'provider-sync-selection' = $syncPlannerSettings
    'provider-sync-selection-rules' = $syncPlannerSettings
    'provider-sync-rebuilds' = $syncPlannerSettings
    'provider-sync-steps' = $syncPlannerSettings
    'provider-diff-service' = $providerDiffServiceSettings
    'provider-diff-rest' = $providerDiffRestSettings
    'provider-rebuild-detector' = $providerRebuildDetectorSettings
    'provider-rest-main' = $providerRestMainSettings
    'provider-rest-sql' = $providerRestSqlSettings
    'provider-sql-type-text' = $providerSqlTypeTextSettings
    'provider-type-token' = $providerSqlTypeTextSettings
    'codegen-escapes' = $codegenEscapesSettings
    'codegen-diagnostics' = $codegenDiagnosticsSettings
    'codegen-queries' = $codegenQueriesSettings
}

# リポジトリのルート（このスクリプトの親フォルダ）を基準に動かす
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$configRelative = "stryker/$Target.json"
$settings = $targetSettings[$Target]
$solutionRelative = if ($settings) { $settings.Solution } else { 'stryker/QuickER.TestsOnly.slnx' }
# 流すテストの絞り込みの変数の前置き（後ろに添字が続く）と、値を持つ表の鍵（立てる順）
$testFilterPrefixes = [ordered]@{
    'commandLineOptions__filter-namespace__' = 'TestNamespaces'
    'commandLineOptions__filter-not-class__' = 'ExcludedTestClasses'
}
# 立てる変数は、表の Set に絞り込みの変数（TestNamespaces・ExcludedTestClasses）を足したもの（表は複数の範囲が共有するので、写しに足す）
$variablesToSet = [ordered]@{}

if ($settings) {
    foreach ($name in $settings.Set.Keys) {
        $variablesToSet[$name] = $settings.Set[$name]
    }

    foreach ($prefix in $testFilterPrefixes.Keys) {
        $filterIndex = 0

        foreach ($value in $settings[$testFilterPrefixes[$prefix]]) {
            $variablesToSet["$prefix$filterIndex"] = $value
            $filterIndex++
        }
    }
}
# if の値は配列を展開する（1 つなら値・空なら $null）ので、型で配列に保つ（run-environment.json の removed を常に配列で書く）
[string[]]$variablesToRemove = @()

if ($settings) {
    $variablesToRemove = [string[]]$settings.Remove

    # 名前空間で絞る範囲では、呼び出し元に残った絞り込みの変数（名前空間・除くクラス）のうち表が上書きしないもの（表より大きい添字・
    # 表が除くクラスを持たなければ全部）も外す（残すと、余分な名前空間が足されるか、余分なクラスが除かれたまま Stryker に届く）。
    # 外した変数は下で元へ戻す
    if ($settings.TestNamespaces) {
        foreach ($prefix in $testFilterPrefixes.Keys) {
            $variablesToRemove += @(
                [System.Environment]::GetEnvironmentVariables().Keys |
                    Where-Object { $_ -like "$prefix*" -and -not $variablesToSet.Contains($_) } |
                    Sort-Object
            )
        }
    }
}
$solutionSource = Join-Path $repositoryRoot $solutionRelative
$solutionCopyName = 'QuickER.TestsOnly.stryker.slnx'
$solutionCopy = Join-Path $repositoryRoot $solutionCopyName

if (-not (Test-Path -LiteralPath (Join-Path $repositoryRoot $configRelative) -PathType Leaf)) {
    throw "範囲の設定が無い: $configRelative"
}

if ($TestsOnly -and -not ($settings -and $settings.TestProject)) {
    throw "範囲 $Target は、-TestsOnly で流すテスト（表の TestProject）を持たない"
}

# 相対パスは呼び出し元の作業フォルダから解く（下でルートへ移るので、その前に絶対パスにする）
$outputFullPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$logDirectory = Join-Path $outputFullPath 'logs'

# テストのサーバーを起動できずに止まった Stryker を呼び直した回数（run-environment.json に書く）
$testServerStartRetries = 0

# 正本のパスはどれも ../ で始まる（ParityTests の行 stryker-tests-only-solution-projects が固定する）。
# 先頭の ../ を外すと、ルートから見た同じプロジェクトを指す
$solutionText = [System.IO.File]::ReadAllText($solutionSource)
$rewritten = $solutionText.Replace('Path="../', 'Path="')

if ($rewritten.Contains('../')) {
    throw "テストだけのソリューションに、先頭以外の ../ が残っている: $solutionSource"
}

# 表の変数を立てる（外す）前の値を取っておき、終わったら戻す（手元のシェルの環境を変えたまま残さない）
$savedVariables = [ordered]@{}

foreach ($name in @($variablesToSet.Keys) + $variablesToRemove) {
    $savedVariables[$name] = [System.Environment]::GetEnvironmentVariable($name)
}

Push-Location $repositoryRoot

try {
    foreach ($name in $variablesToRemove) {
        [System.Environment]::SetEnvironmentVariable($name, $null)
    }

    foreach ($name in $variablesToSet.Keys) {
        [System.Environment]::SetEnvironmentVariable($name, $variablesToSet[$name])
    }

    if ($TestsOnly) {
        dotnet test $settings.TestProject --no-build --output detailed

        if ($LASTEXITCODE -ne 0) {
            throw "範囲 $Target の環境のテストが失敗した（終了コード $LASTEXITCODE）"
        }
    }
    else {
        [System.IO.File]::WriteAllText($solutionCopy, $rewritten)

        while ($true) {
            $startFailureLinesBefore = Get-TestServerStartFailureLineCount -LogDirectory $logDirectory

            dotnet stryker -f $configRelative -s $solutionCopyName -O $outputFullPath -c $Concurrency --skip-version-check -L

            $strykerExitCode = $LASTEXITCODE

            if ($strykerExitCode -eq 0) {
                break
            }

            # 呼び直すのは、この 1 回の呼び出しがテストのサーバーを起動できなかった行をログへ足したときだけ（上限まで）
            $serverDidNotStart = (Get-TestServerStartFailureLineCount -LogDirectory $logDirectory) -gt $startFailureLinesBefore

            if (-not $serverDidNotStart -or $testServerStartRetries -ge $testServerStartRetryLimit) {
                $afterRetry = if ($testServerStartRetries -gt 0) { '・テストのサーバーを起動できずに呼び直した後' } else { '' }

                throw "Stryker が失敗した（終了コード $strykerExitCode$afterRetry）"
            }

            $testServerStartRetries++
            Write-Warning "Stryker がテストのサーバーを起動できずに止まった（終了コード $strykerExitCode）。同じ引数でもう 1 回だけ呼び直す"
        }
    }
}
finally {
    foreach ($name in $savedVariables.Keys) {
        [System.Environment]::SetEnvironmentVariable($name, $savedVariables[$name])
    }

    if (Test-Path -LiteralPath $solutionCopy) {
        Remove-Item -LiteralPath $solutionCopy -Force
    }

    # 実行の環境を結果のフォルダへ書く（要約の「実行の環境」。失敗した夜にも残す）
    $environmentRecord = [ordered]@{
        target = $Target
        solution = $solutionRelative
        set = $variablesToSet
        removed = $variablesToRemove
        testServerStartRetries = $testServerStartRetries
    }
    [System.IO.Directory]::CreateDirectory($outputFullPath) | Out-Null
    [System.IO.File]::WriteAllText(
        (Join-Path $outputFullPath 'run-environment.json'),
        (ConvertTo-Json -InputObject $environmentRecord -Depth 3),
        [System.Text.UTF8Encoding]::new($false)
    )

    Pop-Location
}
