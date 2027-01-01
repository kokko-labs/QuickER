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
            "UserTriggerSqlServerGrid",
            "SQL Server の保存の途中でトリガーか After フックの SQL が行を書く組と、保存を外のトランザクションで囲む組の全部（QuickER 版・EF Core 版と、それぞれのリモート）",
            [
                Runtime + "UserTriggerSqlServerGrid.cs",
                Runtime + "UserTriggerSqlServerGridCauses.cs",
                Runtime + "UserTriggerSqlServerGridNotGenerated.cs",
                Runtime + "UserTriggerSqlServerGridRestored.cs",
                Runtime + "UserTriggerSqlServerGridRuntimeTests.cs",
                Runtime + "UserTriggerSqlServerGridWorld.cs",
                Runtime + "OuterScope.cs",
            ],
            [
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.AspNetCore",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime",
            ]
        ),
        new(
            "GraphSaveSqlServerOrder",
            "子が 2 つの表に分かれるグラフの書く順の形（SQL Server の QuickER 版・EF Core 版と、それぞれのリモート）",
            [
                Runtime + "GraphSaveSqlServerOrderRuntimeTests.cs",
                Runtime + "GraphSaveSqlServerOrderWorld.cs",
            ],
            [
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.EntityFrameworkCore",
                "src/QuickER.Runtime.AspNetCore",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime",
            ]
        ),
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
            "RawSqlBinding",
            "生 SQL の引数の束縛と結果の読み取りの表（QuickER 版の SQL Server・SQLite と EF Core 版の 5 方言が、目印・引用・型だけを差し替えて同じ行を流す）",
            [
                Runtime + "RawSqlBindingRows.cs",
                Runtime + "RawSqlBindingSqliteBackend.cs",
                Runtime + "RawSqlBindingSqlServerBackend.cs",
                Runtime + "RawSqlBindingPortableBackend.cs",
                Runtime + "RawSqlBindingAdoSqlServerRuntimeTests.cs",
                Runtime + "RawSqlBindingAdoSqliteRuntimeTests.cs",
                Runtime + "RawSqlBindingEfCoreSqlServerRuntimeTests.cs",
                Runtime + "RawSqlBindingEfCoreSqliteRuntimeTests.cs",
                Runtime + "RawSqlBindingEfCorePostgreSqlRuntimeTests.cs",
                Runtime + "RawSqlBindingEfCoreMySqlRuntimeTests.cs",
                Runtime + "RawSqlBindingEfCoreOracleRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "RawSqlCommand",
            "生 SQL の引数がドライバのコマンドになる形の表（文の書き換えの境界と、ドライバごとの名前・型。接続を開かない）",
            [Runtime + "RawSqlCommandRows.cs", Runtime + "RawSqlBindingCommandRuntimeTests.cs"],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "SqliteColumnEdge",
            "SQLite の列の端の値の表（15 桁を超える decimal と long を超える ulong を、GetById・GetAll・Query・主キーの一覧・生 SQL のどの口でも同じ値に読む。QuickER 版の値オブジェクトあり・なしと EF Core 版が同じ行を流す）",
            [
                Runtime + "SqliteColumnEdgeRows.cs",
                Runtime + "ValueConversionAdoSqliteColumnEdgePlainRuntimeTests.cs",
                Runtime + "ValueConversionAdoSqliteColumnEdgeRuntimeTests.cs",
                Runtime + "ValueConversionEfCoreSqliteColumnEdgeRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "SqliteStoredText",
            "SQLite の列に文字列で保存された日時と経過時間の表（時差の無い日時は UTC と読み、日の区切りの無い 24 時以上の時刻は断る。エンティティ・射影・単一値のどの口でも、流した機械の時差に依らず同じ値に読む。QuickER 版と EF Core 版の、値オブジェクトあり・なしが同じ行を流す）",
            [
                Runtime + "SqliteStoredTextRows.cs",
                Runtime + "SqliteStoredTextRuntimeTests.cs",
                "tests/QuickER.Tests/TestSupport/ValuePools/StoredTextForms.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_01_ValueObjects.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.Sqlite",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "SqliteBinaryStream",
            "SQLite の無制限バイナリ列の Stream の表（行の番号の別名と同じ名前の列 × 表の形 × 列に入っている値の種類ごとに、リポジトリ・Save フック・ローカルの行の口の読み書きが、名指した行だけに届くか）",
            [
                Runtime + "SqliteBinaryStreamRows.cs",
                Runtime + "SqliteBinaryStreamScenario.cs",
                Runtime + "BinaryColumnAdoSqliteTableFormRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.Runtime.Sqlite",
            ]
        ),
        new(
            "SqlServerTextParameter",
            "SQL Server の文字列の列の値を送るパラメータの型の表（ASCII の外の文字を含む値だけ nvarchar で送る。接続を開かない）",
            [
                Runtime + "SqlServerCodePageTextRows.cs",
                Runtime + "CrudParityAdoSqlServerTextParameterRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime.SqlServer",
            ]
        ),
        new(
            "SqlServerCodePageText",
            "SQL Server の照合順序ごとの文字列の書き込みの表（日本語と UTF-8 の照合順序の列へ、書く口ごとに書いた文字がそのまま残り、その文字のキーで引ける）",
            [
                Runtime + "SqlServerCodePageTextRows.cs",
                Runtime + "CrudParityAdoSqlServerCodePageTextRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime.SqlServer",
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
                Runtime + "EditModelValidateUniquenessRuntimeTestsBase.cs",
                Runtime + "EditModelValidateUniquenessQueryFixtureRuntimeTestsBase.cs",
                Runtime + "EditModelValidateUniquenessAdoSqliteRuntimeTests.cs",
                Runtime + "EditModelValidateUniquenessInMemoryRuntimeTests.cs",
                Runtime + "EditModelValidateUniquenessRemoteAdoSqliteRuntimeTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "ConnectivityFailure",
            "サーバーに届かない判定（RemoteConnectivity.IsUnreachable）とリモートの変更系の操作の結果不明の包み（WriteOutcomeUnknownException）の表（転送の失敗の起こし方 × 操作と、組み立てた例外の判定。DB に接続しない）",
            [
                Runtime + "ConnectivityFailureRows.cs",
                Runtime + "RemoteTransportRemoteConnectivityRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/MisbehavingHttpServer.cs",
                "tests/QuickER.Tests.Integration/ReservedClosedPort.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "DatabaseConnectivity",
            "DB に届かない失敗（接続を開く段）に対する判定 RemoteConnectivity.IsUnreachable の表（ドライバ × 起こし方 × 操作と、ドライバが番号だけで知らせる失敗の番号の表 DatabaseConnectionErrors の見張り。DB のコンテナを使わない）",
            [
                Runtime + "DatabaseConnectivityRows.cs",
                Runtime + "ConnectivityRuntimeTestsBase.cs",
                Runtime + "ConnectivityTargets.cs",
                Runtime + "ConnectivityAdoSqlServerRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreSqlServerRuntimeTests.cs",
                Runtime + "ConnectivityEfCorePostgreSqlRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreMySqlRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreOracleRuntimeTests.cs",
                Runtime + "ConnectivityRemoteRuntimeTestsBase.cs",
                Runtime + "ConnectivityRemoteAdoSqlServerRuntimeTests.cs",
                Runtime + "ConnectivityRemoteEfCoreSqlServerRuntimeTests.cs",
                Runtime + "ServerErrorHookLog.cs",
                Runtime + "ConcurrencyFixtureServerErrorHook.cs",
                Runtime + "BackendParityEfCoreOnlyFixtureServerErrorHook.cs",
                "tests/QuickER.Tests.Integration/MisbehavingHttpServer.cs",
                "tests/QuickER.Tests.Integration/ReservedClosedPort.cs",
                "tests/QuickER.Tests.Integration/ReservedClosedPortTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_06_RemoteSaveInfraAndDI.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_09_RemoteServer.scriban",
                "src/QuickER.Runtime",
            ]
        ),
        new(
            "DatabaseStatement",
            "DB に届いた後の失敗（文の段）に対する直結の書き込みの結果不明の包み WriteOutcomeUnknownException と判定 RemoteConnectivity.IsUnreachable と残る行の数の表（ドライバ × 起こし方 × 操作。DB のコンテナと TCP の中継を使う）",
            [
                Runtime + "DatabaseStatementRows.cs",
                Runtime + "DatabaseStatementDatabases.cs",
                Runtime + "DatabaseStatementTargets.cs",
                Runtime + "DatabaseStatementRuntimeTestsBase.cs",
                Runtime + "ConnectivityAdoSqlServerStatementRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreSqlServerStatementRuntimeTests.cs",
                Runtime + "ConnectivityEfCorePostgreSqlStatementRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreMySqlStatementRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreMySqlRelayRuntimeTests.cs",
                Runtime + "ConnectivityEfCoreOracleStatementRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/TcpRelay.cs",
                "tests/QuickER.Tests.Integration/TcpRelayTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_04_RepositoryContractCore.scriban",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_08_EfCore.scriban",
                "src/QuickER.Runtime",
                "src/QuickER.Runtime.SqlServer",
                "src/QuickER.Runtime.EntityFrameworkCore",
            ]
        ),
        new(
            "DatabaseObjectImport",
            "取込が読む「データベースにだけある物」の表（物の形 × 5 方言。どの組も、出る物か出ない理由のちょうど一方を持ち、式と本文は一覧にも保存した図のファイルにも現れない）",
            [
                "tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportCell.cs",
                "tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportRows.cs",
                "tests/QuickER.Tests.Integration/Dialects/DatabaseObjectImportTests.cs",
            ],
            [
                "src/QuickER.Provider/DatabaseObjectCollector.cs",
                "src/QuickER.Provider.SqlServer/SqlServerDatabaseObjectReader.cs",
                "src/QuickER.Provider.PostgreSql/PostgreSqlDatabaseObjectReader.cs",
                "src/QuickER.Provider.MySql/MySqlDatabaseObjectReader.cs",
                "src/QuickER.Provider.Oracle/OracleDatabaseObjectReader.cs",
                "src/QuickER.Provider.Sqlite/SqliteSchemaImporter.cs",
            ]
        ),
    ];
}
