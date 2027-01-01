using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>QuickER.Tests にある単体の表（エンジンの台帳に載らない、決まった形の行の表）の台帳</summary>
/// <remarks>
/// <para>
/// 宣言はこのファイルにまとめ、表のファイルには置かない（表のファイルは行を足す区切りが並行して直すので、同じファイルに置くと
/// ぶつかる）。影響の地図はこの台帳の対象の範囲を <c>table:{名前}</c> の守りとして読む。
/// </para>
/// <para>
/// <c>ScenarioTable</c> を作るテストのソースは、エンジンの部分か、この台帳のどれかのソースに入れる（入れ忘れは影響の地図の
/// ガードが名指しする）。Integration にも同じ名前の台帳（<c>QuickER.Tests.Integration.TableRegistry</c>）がある。このファイルは
/// Integration の Compile リンクの glob に当たらない名前にしておく。
/// </para>
/// </remarks>
internal static class TableRegistry
{
    /// <summary>生成コードのランタイムのフィクスチャの置き場</summary>
    private const string Fixture = "tests/QuickER.Tests/GeneratedFixture/";

    /// <summary>生成テンプレートの置き場</summary>
    private const string Templates = "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/";

    /// <summary>台帳の行（名前は一意）</summary>
    public static IReadOnlyList<TableDescriptor> All { get; } =
    [
        new(
            "EditModelScenarios",
            "生成した EditModel・Mapper の決まった形のシナリオ（書式・空欄・範囲の削除・Removed・Mapper の null・兄弟・DB のエラー・入力のエラーの枠・親参照の読み込み・自己参照の輪・保存に入った行だけの受け入れ・親の間の移動・一覧の作り直しと、同じ行を持つ 2 つ以上の一覧・保存済みの行の主キーの打ち直し・画面専用の項目・setter の助けと生成の setter の一致）",
            [
                Fixture + "EditModelScenarios.BinaryVoFixture.cs",
                Fixture + "EditModelScenarioRows.BinaryVoFixture.cs",
                Fixture + "EditModelScenarioRows.BinaryVoFixture.Helpers.cs",
                Fixture + "EditModelScenarioRows.GeneratedFixture.cs",
                Fixture + "EditModelScenarioRows.InMemoryFixture.cs",
                Fixture + "EditModelScenarioRows.InMemoryFixture.Helpers.cs",
                Fixture + "EditModelScenarioRows.InMemoryFixture.SavedRows.cs",
                Fixture + "EditModelHelperParity.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.Parents.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.ParentFill.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.Rings.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.SavedRows.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.RebuiltLists.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.ListPlaces.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.SavedElsewhere.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.StoredKeys.cs",
                Fixture + "EditModelScenarioRows.QueryFixture.Display.cs",
                Fixture + "EditModelScenarios.GeneratedFixture.cs",
                Fixture + "EditModelScenarios.InMemoryFixture.cs",
                Fixture + "EditModelScenarios.QueryFixture.cs",
            ],
            [Templates + "_03_EditModelsAndMappers.scriban", "src/QuickER.Runtime"]
        ),
        new(
            "ValueObjectScenarios",
            "値オブジェクトの決まった形のシナリオ（呼び出し・参照の同一性・等値・初回使用）",
            [
                Fixture + "ValueObjectScenarioRows.cs",
                Fixture + "ValueObjectScenarioRows.Conversion.cs",
                Fixture + "ValueObjectScenarioRows.Creation.cs",
                Fixture + "ValueObjectScenarioRows.Declared.cs",
                Fixture + "ValueObjectScenarioRows.Defined.cs",
                Fixture + "ValueObjectScenarioRows.Equality.cs",
                Fixture + "ValueObjectScenarioRows.Formatting.cs",
                Fixture + "ValueObjectScenarioRows.Members.cs",
                Fixture + "ValueObjectScenarios.cs",
            ],
            [Templates + "_01_ValueObjects.scriban", "src/QuickER.Runtime"]
        ),
        new(
            "ValueConversionGrid",
            "値の変換の表（型 × 文字の形 × 3 つの入口〔値オブジェクトの TryCreateFrom・EditModel の入力欄・DB から読む口〕を、決めた時間帯とカルチャで流す）",
            [
                Fixture + "ValueConversionGrid.cs",
                Fixture + "ValueConversionGridTests.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/StoredTextForms.cs",
                "tests/QuickER.Tests/TestSupport/LocalTimeZoneScope.cs",
            ],
            [
                Templates + "_01_ValueObjects.scriban",
                Templates + "_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "DecimalRanges",
            "精度とスケールの関係の表（値オブジェクトの検証・OpenAPI の説明書の範囲・インメモリの見本の値が、列に入る同じ範囲に収まる）",
            ["tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/DecimalRanges/DecimalRangeTests.cs"],
            [
                Templates + "_01_ValueObjects.scriban",
                Templates + "_11_OpenApi.scriban",
                "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.OpenApi.cs",
                "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.SampleData.cs",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "JsonRoundTrips",
            "列の型の全部 × 値の形の JSON の往復の表（エンティティの写しとリモートの通信が同じ値を返す）",
            [
                "tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/JsonRoundTrips/JsonRoundTripTests.cs",
            ],
            [
                Templates + "_01_ValueObjects.scriban",
                Templates + "_02_Entities.scriban",
                Templates + "_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "ForeignKeyReferentialActions",
            "参照アクションと文字列表現の相互変換の表（SQL 表記の往復・表記ゆれの読み取り）",
            ["tests/QuickER.Tests/Model/ForeignKeyReferentialActionTests.cs"],
            ["src/QuickER.Model/ForeignKeyReferentialAction.cs"]
        ),
        new(
            "RelationshipSameForeignKey",
            "同じ外部キーとみなす判定の契約の表（親と子の向き・列ペアの集合・多対多・列ペアの無い関係・候補そのもの）",
            ["tests/QuickER.Tests/Model/RelationshipSameForeignKeyTests.cs"],
            ["src/QuickER.Model/Relationship.cs"]
        ),
        new(
            "RelationshipLaneGeometry",
            "同じ 2 表の間の線と自己参照のループの幾何の表（並び・表の大きさ・本数と向き・ループの本数）",
            ["tests/QuickER.Tests/Gui/ViewModels/RelationshipLaneGeometryTests.cs"],
            [
                "src/QuickER.Gui/ViewModels/RelationshipViewModel.cs",
                "src/QuickER.Gui/ViewModels/MainViewModel.cs",
            ]
        ),
        new(
            "RelationshipLaneHitTest",
            "同じ 2 表の間の線と自己参照のループを実ウィンドウで 1 本ずつ選ぶ表（図の形 × 線）",
            ["tests/QuickER.Tests/Gui/Views/RelationshipLaneHitTestTests.cs"],
            [
                "src/QuickER.Gui/ViewModels/RelationshipViewModel.cs",
                "src/QuickER.Gui/MainWindow.xaml",
            ]
        ),
        new(
            "DiagramList",
            "左のパネルのテーブルとリレーションの一覧の表（並び・絞り込み・出す制約名）",
            ["tests/QuickER.Tests/Gui/ViewModels/DiagramListRowTests.cs"],
            [
                "src/QuickER.Gui/ViewModels/MainViewModel.DiagramList.cs",
                "src/QuickER.Gui/ViewModels/RelationshipListItem.cs",
            ]
        ),
        new(
            "DiagramListWindow",
            "左のパネルのテーブルとリレーションの一覧を実ウィンドウで見る表（選択・キー・視点・入力途中の値・仮想化）",
            ["tests/QuickER.Tests/Gui/Views/DiagramListWindowTests.cs"],
            ["src/QuickER.Gui/MainWindow.DiagramList.cs", "src/QuickER.Gui/MainWindow.xaml"]
        ),
        new(
            "DatabaseObjectCard",
            "プロパティパネルの「データベースにだけある設定」のカードの表（種類ごとの並びと行の文・題の件数・日時と DBMS の名前・実ウィンドウでの出す条件と開閉）",
            ["tests/QuickER.Tests/Gui/Views/DatabaseObjectCardTests.cs"],
            [
                "src/QuickER.Gui/ViewModels/DatabaseObjectCard.cs",
                "src/QuickER.Provider/DatabaseObjectText.cs",
                "src/QuickER.Gui/Converters/DatabaseObjectCardConverter.cs",
                "src/QuickER.Gui/MainWindow.xaml",
            ]
        ),
        new(
            "NameReplacement",
            "名前の置換の判定の表（一括の一覧で選べる行と理由・古い名前が残った箇所）",
            ["tests/QuickER.Tests/Gui/ViewModels/NameReplacementTests.cs"],
            [
                "src/QuickER.Gui/Services/NameReplacement.cs",
                "src/QuickER.Gui/Services/RenameLeftovers.cs",
                "src/QuickER.Gui/ViewModels/ReplaceNamesDialogViewModel.cs",
            ]
        ),
        new(
            "Converters",
            "XAML の表示の値のコンバーターの表（反転のパラメーター・件数のしきい値・null の扱い）",
            [
                "tests/QuickER.Tests/Gui/Converters/ConverterRows.cs",
                "tests/QuickER.Tests/Gui/Converters/ConverterTests.cs",
            ],
            [
                "src/QuickER.Gui/Converters/CountToVisibilityConverter.cs",
                "src/QuickER.Gui/Converters/NullToBooleanConverter.cs",
                "src/QuickER.Gui/Converters/NullToVisibilityConverter.cs",
                "src/QuickER.AI.UI/BoolToVisibilityConverter.cs",
            ]
        ),
        new(
            "QueryToolFormatter",
            "名前付きクエリのツールの結果の整形の表（MCP 面の英語の整形と、内蔵チャット面の UI の言語〔en・ja〕に追従する整形・改行は LF だけ）",
            [
                "tests/QuickER.Tests/Mcp.Tools/QueryToolFormatterRows.cs",
                "tests/QuickER.Tests/Mcp.Tools/QueryToolFormatterTests.cs",
            ],
            [
                "src/QuickER.Mcp.Tools/QueryToolEnglishFormatter.cs",
                "src/QuickER.AI.Chat/QueryToolLocalizedFormatter.cs",
            ]
        ),
        new(
            "FreshContextStatics",
            "Provider の静的な集合の表（再構築で失われる属性の検出の正規表現・型表記の列定義の句の語・表のキーの比較の正規表現・正規型のトークンの種別名を、新しい読み込みの文脈とトルコ語のカルチャで型を初めて使って確かめる。語と種別名の一覧は表が正本で、製品の集合と食い違えば赤）",
            [
                "tests/QuickER.Tests/Provider/FreshContextStaticRows.cs",
                "tests/QuickER.Tests/Provider/FreshContextStaticTests.cs",
            ],
            [
                "src/QuickER.Provider/TableRebuildAttributeDetector.cs",
                "src/QuickER.Provider/SqlTypeText.cs",
                "src/QuickER.Provider/SchemaTableEntry.cs",
                "src/QuickER.Provider/CanonicalTypeToken.cs",
            ]
        ),
        new(
            "DdlEntrances",
            "DDL をファイルへ書く入口の表（直接・GUI の書き出し・CLI の quicker ddl・MCP の generate_ddl が 5 方言で同じバイトを書き、生成器が断る図では出力先を変えない・図と違う方言を明示した CLI と MCP は GUI で対象 DBMS を切り替えて書き出した DDL と同じバイトを書き、変換を同じ列で名指しする・CLI と MCP の出力先の方針を隣の行で並べる＝拡張子・親フォルダ・1 行目の目印による上書きの判定と --force・図と方言の誤り・終わり方）",
            [
                "tests/QuickER.Tests/Cli/DdlEntranceRows.cs",
                "tests/QuickER.Tests/Cli/DdlEntranceTests.cs",
            ],
            [
                "src/QuickER.Provider/DdlScriptFile.cs",
                "src/QuickER.Provider/DiagramDialectSwitch.cs",
                "src/QuickER.Cli/CliApp.cs",
                "src/QuickER.Cli/DdlDialectSwitchOutput.cs",
                "src/QuickER.Cli/CodeGenToolSet.cs",
                "src/QuickER.Gui/Services/DiagramExportService.cs",
            ]
        ),
        new(
            "PostgreSqlQueryParameters",
            "PostgreSQL のクエリのパラメータの束縛し直しの表（date の列と時刻つきの値・time の列と範囲の外の値と IN のリストは値の型へ、入る値と書き込みのコマンド〔SaveChanges・ExecuteUpdate の SET〕と ExecuteDelete の条件は列の型のまま）",
            ["tests/QuickER.Tests/CodeGen.CSharp/PostgreSqlQueryParameterInterceptorTests.cs"],
            [Templates + "_08_EfCore.scriban", "src/QuickER.Runtime.EntityFrameworkCore"]
        ),
        new(
            "SqlServerQueryParameters",
            "SQL Server のクエリのパラメータの束縛し直しの表（decimal の列の桁の外・Unicode でない列と ASCII の外の文字・datetime と smalldatetime の読み戻せない値と範囲の外は値の型へ、入る値と SaveChanges と ExecuteUpdate の値は列の型のまま）",
            ["tests/QuickER.Tests/CodeGen.CSharp/SqlServerQueryParameterInterceptorTests.cs"],
            [Templates + "_08_EfCore.scriban", "src/QuickER.Runtime.EntityFrameworkCore"]
        ),
        new(
            "SqlServerTriggerCommands",
            "トリガーのある表への EF Core の書き込みのコマンドの形の表（SQL Server の SaveChanges は OUTPUT を使わず書き込みの後の SELECT で版を読み戻し、ExecuteDelete・ExecuteUpdate は行数のインターセプターで文そのものの行数を返し、ほかのプロバイダ・生 SQL のコマンドは変えない）",
            [Fixture + "SqlServerTriggerCommandTests.cs"],
            [Templates + "_08_EfCore.scriban", "src/QuickER.Runtime.EntityFrameworkCore"]
        ),
        new(
            "TranslatorConversions",
            "翻訳器の変換の表（QuickER 版の式の翻訳器が比べる 2 つの側に書いた変換を両方言でどう扱うか＝列の側の値を変えうる数の変換は名指しで断り、値の側は変換を当てて束縛する・日付部品の IN・列名の無い値の束縛の型）",
            [Fixture + "SqlExpressionTranslatorConversionTests.cs"],
            [
                Templates + "_05_QueryPipeline.scriban",
                Templates + "_06_RemoteSaveInfraAndDI.scriban",
            ]
        ),
        new(
            "StringMatchGuard",
            "文字列一致のガードの表（共有ガードが C# の評価する位置の null のパターンだけを断るか＝短絡の右の項・条件演算子の枝・短絡の無い形・左が列を読む形・ガードの外の 2 引数の多重定義・DSL の生成メソッドを、投げるかどうかで C# と突き合わせる）",
            [Fixture + "QueryStringMatchGuardTests.cs"],
            [Templates + "_05_QueryPipeline.scriban"]
        ),
    ];
}
