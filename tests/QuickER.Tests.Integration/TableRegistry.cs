using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration;

/// <summary>Integration にある単体の表（エンジンの台帳に載らない、決まった形の行の表）の台帳</summary>
/// <remarks>
/// 宣言はこのファイルにまとめ、表のファイルには置かない。台帳を変えたら写し（<c>protection-registry.json</c>）を書き直す
/// （<see cref="ProtectionSnapshotDriftTests"/>）。
/// </remarks>
internal static class TableRegistry
{
    /// <summary>生成コードのランタイムのテストの置き場</summary>
    private const string Runtime = "tests/QuickER.Tests.Integration/GeneratedRuntime/";

    /// <summary>台帳の行（名前は一意）</summary>
    public static IReadOnlyList<TableDescriptor> All { get; } =
    [
        new(
            "TranslatorParityPredicates",
            "式の翻訳の述語の表（SQL Server・SQLite・インメモリと SQL Server・SQLite の EF Core 版の結果を C# の意味論と突き合わせる）",
            [
                Runtime + "TranslatorParityPredicateRows.cs",
                Runtime + "TranslatorParityRuntimeTestsBase.cs",
                Runtime + "TranslatorParityInMemoryRuntimeTests.cs",
                Runtime + "TranslatorParityAdoSqlServerRuntimeTests.cs",
                Runtime + "TranslatorParityAdoSqliteRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreRuntimeTestsBase.cs",
                Runtime + "TranslatorParityEfCoreSqlServerRuntimeTests.cs",
                Runtime + "TranslatorParityEfCoreSqliteRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_05_QueryPipeline.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.InMemory",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.Sqlite",
            ]
        ),
        new(
            "NamedQueryRawSql",
            "名前付きクエリの自由 SQL の戻り形の表（QuickER 版と EF Core 版の SQLite・QuickER 版の SQL Server が同じ行を流す。SQL Server だけの行は生 SQL のバインダの IN の展開の置換の境界）",
            [
                Runtime + "NamedQueryRawSqlRows.cs",
                Runtime + "NamedQueryRawSqlRuntimeTestsBase.cs",
                Runtime + "NamedQueryRawSqlAdoSqliteRuntimeTests.cs",
                Runtime + "NamedQueryRawSqlEfCoreSqliteRuntimeTests.cs",
                Runtime + "NamedQueryRawSqlAdoSqlServerRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "SyncTriggerRecording",
            "同期のトリガーの記録の表（ローカルの SQLite のトリガーが、書き込みの道ごとに行の状態の表へ何を残すか）",
            [
                Runtime + "SyncTriggerRecordingRows.cs",
                Runtime + "SyncTriggerHarness.cs",
                Runtime + "SyncSupportAdoSqliteTriggerRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban",
                "src/QuickER.Runtime.Sync",
            ]
        ),
        new(
            "SyncTriggerGuard",
            "同期のトリガーの確認の表（包んだ接続ファクトリで開いて使う DB に外から何かが起きた後、次に開いた接続で確認のガードが何をするかと、生成された DI の登録 AddGeneratedSyncEngine が接続ファクトリを確認つきで包んで新しいエンジンを組むこと）",
            [
                Runtime + "SyncTriggerGuardRows.cs",
                Runtime + "SyncTriggerGuardDiRows.cs",
                Runtime + "SyncTriggerHarness.cs",
                Runtime + "SyncEngineFixtureDevices.cs",
                Runtime + "SyncSupportAdoSqliteTriggerRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.Sync",
            ]
        ),
        new(
            "SyncEngineFixed",
            "新しいエンジンの決まった形の行（同じ DB の実行の直列化・保存フックの中の同期・空にした表・引数の検査と、主キーを変えた行と一意な値の回転の blob の運び方と、送信の決着の前の失敗の後の同期と、洗い替えの取得の失敗と、洗い替えと同期の後の再開点）",
            [
                Runtime + "SyncEngineFixedRows.cs",
                Runtime + "SyncEngineFixedHarness.cs",
                Runtime + "SyncEngineFixtureDevices.cs",
                Runtime + "SyncSupportAdoSqliteEngineRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban",
                "src/QuickER.Runtime.Sync",
                "src/QuickER.Runtime.Sqlite",
            ]
        ),
        new(
            "SyncKeyPaging",
            "版なしの同期の表のキー順ページングの表（主キーの型 × ページの境目の値ごとに、生成の直結の差分ソースが実 SQL Server の全行を順に 1 回ずつ読むか）",
            [
                Runtime + "SyncKeyPagingRows.cs",
                Runtime + "SyncSupportAdoSqlServerKeyPagingRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Sync.cs",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sync",
            ]
        ),
        new(
            "SyncPlanExpectations",
            "同期の差分と計画の期待の行（SyncPlan のエンジン〔SyncPlan/Fuzz・SyncPlan/CapabilityNet〕が流す。方言ごとの期待と実 DB の段の汎用の表明）",
            ["tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanExpectationRows.cs"],
            [
                "src/QuickER.Provider/SchemaDiffService.cs",
                "src/QuickER.Provider/SyncPlan.cs",
                "src/QuickER.Provider/SyncPlanner.cs",
                "src/QuickER.Provider/SyncPlanContext.cs",
                "src/QuickER.Provider/Sync",
            ]
        ),
        new(
            "HeldBackOwnership",
            "EF Core 版 Repository の 2 つめの文脈を戻した後の接続の持ち主の表（ドライバ × 文脈の作り方 × 貸し出しの形。DB に接続しない）",
            [Runtime + "HeldBackOwnershipRows.cs", Runtime + "HeldBackOwnershipRuntimeTests.cs"],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "EditModelRepositoryCheck",
            "EditModel の参照チェック（1 行とコレクション）とコレクションの一括の一意性検証の表（保存先の行の値で組んだ Entity を、QuickER 版 SQLite・インメモリ・リモートの Repository が数える答え）",
            [
                Runtime + "EditModelRepositoryCheckRows.cs",
                Runtime + "EditModelValidateUniqueRuntimeTestsBase.cs",
                Runtime + "EditModelValidateUniqueQueryFixtureRuntimeTestsBase.cs",
                Runtime + "EditModelValidateUniqueAdoSqliteRuntimeTests.cs",
                Runtime + "EditModelValidateUniqueInMemoryRuntimeTests.cs",
                Runtime + "EditModelValidateUniqueRemoteAdoSqliteRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        ),
    ];
}
