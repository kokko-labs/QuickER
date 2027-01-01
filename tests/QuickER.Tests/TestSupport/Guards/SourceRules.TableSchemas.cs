namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の表：図のスキーマの名前（<c>ErDiagram.TableSchema</c>）の渡し忘れと、既定のスキーマの名前の綴り</summary>
/// <remarks>
/// 図のスキーマの名前を 1 か所でも渡し忘れると、欄に値のある図で、取込と差分・同期・DDL が別のスキーマの表を指す。コンパイルは通るので、
/// 読む所・渡す所・図を作る所を全部宣言させる。
/// </remarks>
internal static partial class SourceRules
{
    private static IEnumerable<SourceRule> TableSchemas() =>
        [
            SourceRule.Require(
                "table-schema-diagram-readers",
                "図のスキーマの名前を読む所は、何のために読むかを宣言したものだけにする（読み忘れは、消えた出現か足りない出現として出る）",
                Src,
                GuardFinder.Symbols(TableSchemaUses.DescribeDiagramRead),
                new(
                    "src/QuickER.CodeGen.UI/CodeReverseCommandService.cs",
                    "TableSchema",
                    1,
                    "C# の取込のマージの結果へ、今の図の値を運ぶ"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs",
                    "TableSchema",
                    1,
                    "値のある図の C# 生成を断る（生成コードはまだスキーマを書けない）"
                ),
                new(
                    "src/QuickER.Db.UI/DbImportCommandService.cs",
                    "TableSchema",
                    2,
                    "取込・マージの宣言・取り込んだ図へ渡す（1 回だけ読んで同じ値を使う）と、DB を読んだ後に値が変わっていないかの確かめ"
                ),
                new(
                    "src/QuickER.Provider/DdlGeneratorBase.cs",
                    "TableSchema",
                    1,
                    "DDL の表の名前にスキーマを付ける（方言が使う値へ直してから渡す）"
                ),
                new(
                    "src/QuickER.Db.UI/DbSyncCommandService.cs",
                    "TableSchema",
                    1,
                    "同期のダイアログへ、目標の図と一緒に渡す"
                ),
                new(
                    "src/QuickER.Document/DiagramDocument.cs",
                    "TableSchema",
                    1,
                    "図のファイルへ書くバージョンを決める（値のある図だけが 2）"
                ),
                new(
                    "src/QuickER.Gui/Services/DiagramImportService.cs",
                    "TableSchema",
                    1,
                    "Excel 定義書の取込のマージの結果へ、今の図の値を運ぶ"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/MainViewModel.ImportExport.cs",
                    "TableSchema",
                    1,
                    "図のファイルの値を画面の図へ入れる"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/MainViewModel.cs",
                    "TableSchema",
                    1,
                    "機能モジュールが置き換える図の値を画面の図へ入れる"
                )
            ),
            SourceRule.Require(
                "table-schema-capability-readers",
                "修飾の無い表のスキーマは、同期の方言の宣言から決まった所だけが読む（ほかで読むと、図のスキーマの名前を当てていない宣言を読む経路ができる）",
                Src,
                GuardFinder.Symbols(TableSchemaUses.DescribeCapabilityRead),
                new(
                    "src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs",
                    "UnqualifiedTableSchema",
                    2,
                    "読み直した物の一覧を、目標の図の表と組む・計画が変える表の物を引く"
                ),
                new(
                    "src/QuickER.Provider/DiagramMergeReconciler.cs",
                    "UnqualifiedTableSchema",
                    3,
                    "取り込んだ表を、今の図の表と組む"
                ),
                new(
                    "src/QuickER.Provider/SchemaDiffService.cs",
                    "UnqualifiedTableSchema",
                    4,
                    "図の表と DB の表を組む"
                ),
                new(
                    "src/QuickER.Provider/Sync/StepPlanner.cs",
                    "UnqualifiedTableSchema",
                    1,
                    "計画の文の表にスキーマを付ける"
                ),
                new(
                    "src/QuickER.Provider/Sync/Restore/ConstraintRestorePlans.cs",
                    "UnqualifiedTableSchema",
                    1,
                    "止まった同期が外したままの制約を付け直す文の表にスキーマを付ける"
                ),
                new(
                    "src/QuickER.Provider/SyncDialectCapabilities.cs",
                    "UnqualifiedTableSchema",
                    3,
                    "制約名の範囲の比較（2）と、図のスキーマの名前の当て方（1）"
                )
            ),
            // 渡す値を持っているのに null を書くと、欄に値のある図でも既定のスキーマを読む。図を持たない所だけが例外
            SourceRule.Forbid(
                "table-schema-null-arguments",
                "図のスキーマの名前を受ける引数へ null を直に渡さず、図の値を渡す",
                Src,
                GuardFinder.Symbols(TableSchemaUses.DescribeNullArgument),
                new GuardKnown(
                    "src/QuickER.Db.UI/DbConnectionDialogViewModel.cs",
                    "ImportAsync",
                    1,
                    "接続テストは接続できるかだけを見て、読んだ表を図へ入れない"
                ),
                new GuardKnown(
                    "src/QuickER.Cli/CliApp.cs",
                    "ImportAsync",
                    1,
                    "CLI の scaffold は図を新しく作り、スキーマの名前の指定をまだ受けない"
                )
            ),
            SourceRule.Forbid(
                "table-schema-default-name-literals",
                "既定のスキーマの名前（dbo・public）の綴りは DefaultTableSchemas だけが持つ",
                Src.Except("QuickER.Dialects/DefaultTableSchemas.cs", "既定のスキーマの名前の正本"),
                GuardFinder.Tokens(TableSchemaUses.DescribeDefaultName),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/CSharpCodeGenerationService.cs",
                    "public",
                    1,
                    "C# の可視性"
                ),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.References.cs",
                    "public",
                    1,
                    "C# の可視性"
                ),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.Uniqueness.cs",
                    "public",
                    1,
                    "C# の可視性"
                ),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/CSharpNamespaceValidator.cs",
                    "public",
                    1,
                    "C# の予約語"
                ),
                new GuardKnown(
                    "src/QuickER.CodeGen.CSharp/RuntimePackageSourceRenderer.cs",
                    "public",
                    1,
                    "C# の可視性"
                )
            ) with
            {
                Witness = new(
                    SourceScope.Files("src", "src/QuickER.Dialects/DefaultTableSchemas.cs"),
                    [
                        new(
                            "src/QuickER.Dialects/DefaultTableSchemas.cs",
                            "dbo",
                            1,
                            "正本（走査が空振りしていないことの確認）"
                        ),
                        new(
                            "src/QuickER.Dialects/DefaultTableSchemas.cs",
                            "public",
                            1,
                            "正本（走査が空振りしていないことの確認）"
                        ),
                    ]
                ),
            },
            // 図を新しく組む所は、今の図の値を運ぶか、値の無い新しい図かを宣言する。何かに { TableSchema } が付くのは運ぶ所だけなので、
            // 運ぶ所から初期化子の行が消えると、付かない出現が 1 件増えて赤になる
            SourceRule.Require(
                "table-schema-diagram-creations",
                "図を作る所は、図のスキーマの名前を運ぶ・新しい図・作業用のどれかを宣言する",
                Src,
                GuardFinder.Symbols(TableSchemaUses.DescribeDiagramCreation),
                new(
                    "src/QuickER.CodeGen.UI/CodeReverseCommandService.cs",
                    "new ErDiagram { TableSchema }",
                    1,
                    "運ぶ：C# の取込のマージの結果"
                ),
                new(
                    "src/QuickER.Db.UI/DbImportCommandService.cs",
                    "new ErDiagram { TableSchema }",
                    1,
                    "運ぶ：DB の取込のマージの結果"
                ),
                new(
                    "src/QuickER.Gui/Services/DiagramImportService.cs",
                    "new ErDiagram { TableSchema }",
                    1,
                    "運ぶ：Excel 定義書の取込のマージの結果"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/MainViewModel.ImportExport.cs",
                    "new ErDiagram { TableSchema }",
                    1,
                    "運ぶ：画面の図から組む保存・取込・同期・生成の図"
                ),
                new(
                    "src/QuickER.Model/ErDiagram.cs",
                    "MemberwiseClone",
                    2,
                    "運ぶ：一覧だけを差し替えた作業用の写し（全部の値を写す）"
                ),
                new(
                    "src/QuickER.Cli/CliApp.cs",
                    "new ErDiagram",
                    2,
                    "新しい図：scaffold と reverse の出力（まだ指定を受けない）"
                ),
                new(
                    "src/QuickER.Document/DiagramDocument.cs",
                    "new ErDiagram",
                    1,
                    "新しい図：空の文書の既定値"
                ),
                new(
                    "src/QuickER.Document/JsonStorageService.cs",
                    "new ErDiagram",
                    2,
                    "新しい図：図の欠けたファイルの既定値と、対象 DBMS の既定値の読み取り"
                ),
                new(
                    "src/QuickER.Gui/Services/DbmlImporter.cs",
                    "new ErDiagram",
                    1,
                    "新しい図：DBML は値を持たない（取り込む側が今の図の値を保つ）"
                ),
                new(
                    "src/QuickER.Gui/Services/MermaidImporter.cs",
                    "new ErDiagram",
                    1,
                    "新しい図：Mermaid は値を持たない（取り込む側が今の図の値を保つ）"
                ),
                new(
                    "src/QuickER.Gui/Services/TableDefinitionDocumentImporter.cs",
                    "new ErDiagram",
                    1,
                    "新しい図：Excel 定義書は値を持たない（マージが今の図の値を運ぶ）"
                ),
                new(
                    "src/QuickER.Mcp.Tools/DocumentErDiagramToolHost.cs",
                    "new ErDiagram",
                    1,
                    "新しい図：create_diagram"
                ),
                new(
                    "src/QuickER.CodeGen.CSharp/CSharpGenerationModelBuilder.cs",
                    "new ErDiagram",
                    1,
                    "作業用：Build が受け取る前の初期値"
                ),
                new(
                    "src/QuickER.CodeGen.UI/QueryItemViewModel.cs",
                    "new ErDiagram",
                    1,
                    "作業用：図を渡されないときのクエリの型の判定"
                ),
                new(
                    "src/QuickER.Gui/ViewModels/EntityViewModel.cs",
                    "new ErDiagram",
                    1,
                    "作業用：1 つの表の制約名を求める図（スキーマの名前は制約名に入らない）"
                ),
                new(
                    "src/QuickER.Provider/QueryParameterTypeResolver.cs",
                    "new ErDiagram",
                    1,
                    "作業用：クエリのパラメータの型を解く合成の図"
                )
            ),
        ];
}
