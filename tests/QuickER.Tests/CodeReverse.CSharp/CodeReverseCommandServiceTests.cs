using System.IO;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.UI;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestDoubles;
using CodeGenStrings = QuickER.CodeGen.UI.Resources.Strings;
using ReverseStrings = QuickER.CodeReverse.CSharp.Resources.Strings;

namespace QuickER.Tests.CodeReverse.CSharp;

/// <summary>
/// <see cref="CodeReverseCommandService"/> の取込フロー（キャンセル中止・クエリ生存・0 件エラー提示）を検証する
/// </summary>
/// <remarks>
/// DB 取込の表（<c>ImportSyncTests</c>）と同じく、ホストは <see cref="StubErDiagramHost"/>、
/// ファイル選択・ダイアログはテスト用スタブへ差し替える。取込元 C# は実生成物を一時ファイルへ書き出す。
/// </remarks>
public class CodeReverseCommandServiceTests
{
    /// <summary>SQL Server 生成の本体 .g.cs を一時ファイルへ書き出し、選択結果を返す</summary>
    private static (FileDialogResult picked, string root) WriteGeneratedSource(ErDiagram diagram)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "QuickERReverseGuiTests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);

        var provider = new SqlServerProvider();
        var result = DiagramCodeGenerator.Generate(
            provider.TypeMapper,
            provider.TypeCatalog,
            diagram,
            new CodeGenerationOptions
            {
                RootNamespace = "Reverse.Gui.Sample",
                GenerateValueObjects = true,
                SplitFilesByCategory = false,
            }
        );

        var sourcePath = Path.Combine(root, "Model.g.cs");
        File.WriteAllText(sourcePath, result.Files.Single().Content);

        return (new FileDialogResult(sourcePath, 1), root);
    }

    /// <summary>SQL Server プロバイダのみを登録したレジストリ（現在図の方言解決に使う）</summary>
    private static DatabaseProviderRegistry SqlServerRegistry() =>
        new(new IDatabaseProvider[] { new SqlServerProvider() });

    /// <summary>ファイル選択のキャンセル（null）では、図の差し替えもダイアログ提示も行わない</summary>
    [Fact(DisplayName = "ファイル選択のキャンセルでは何もしない")]
    public void Run_Cancelled_DoesNothing()
    {
        var host = new StubErDiagramHost
        {
            DiagramToReturn = new ErDiagram(),
            ProvidersToReturn = SqlServerRegistry(),
        };
        var dialogs = new StubDialogService();
        var files = new StubFileDialogService { OpenResult = null };
        var service = new CodeReverseCommandService(host, dialogs, files);

        service.Run();

        host.LastReplacedDiagram.Should().BeNull();
        dialogs.ErrorMessages.Should().BeEmpty();
        dialogs.ConfirmMessages.Should().BeEmpty();
    }

    /// <summary>取込成功時は現在図の方言とスキーマの名前を維持し、参照が保たれるクエリが生存する</summary>
    [Fact(DisplayName = "取込でクエリが生存し TargetDbms とスキーマの名前は現在図の値を維持する")]
    public void Run_Success_QuerySurvives_KeepsTargetDbms()
    {
        var entityId = Guid.NewGuid();
        var columnId = Guid.NewGuid();
        var current = new ErDiagram
        {
            TargetDbms = "sqlserver",
            TableSchema = "sales",
            Entities =
            {
                new Entity
                {
                    Id = entityId,
                    TableName = "customers",
                    Columns =
                    {
                        new Column
                        {
                            Id = columnId,
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
            Queries =
            {
                new QueryDefinition
                {
                    Name = "GetById",
                    EntityId = entityId,
                    Parameters =
                    {
                        new QueryParameter { Name = "id", SourceColumnId = columnId },
                    },
                },
            },
        };

        // 取込元コードは同じ customers（customer_id ＋ name 追加）＝構造差分ありだが参照は保たれる
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                        new Column
                        {
                            Name = "name",
                            DataType = "nvarchar(100)",
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = current,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService { ConfirmResult = true };
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            host.LastReplacedDiagram.Should().NotBeNull();
            host.LastReplacedDiagram!.TargetDbms.Should().Be("sqlserver");
            host.LastReplacedDiagram.TableSchema.Should().Be("sales");
            host.LastReplacedDatabaseObjects.Should()
                .BeNull("DB を読んでいないので、前に読んだ物の一覧を消さずに引き継がせる");
            host.LastReplacedDiagram.Queries.Should()
                .ContainSingle()
                .Which.Name.Should()
                .Be("GetById");
            host.LastReplacedDiagram.Entities.Should().Contain(entity => entity.Id == entityId);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>構造同一でも説明がコード由来の値で上書きされる場合は確認を出し、件数を文言へ載せる</summary>
    /// <remarks>
    /// 構造署名は説明を含まないため、実差分（<c>DescriptionOverwriteCount</c>）を見ないと
    /// 図に手書きした説明が無確認で消える。ここではその確認が出ることと件数の表示を固定する。
    /// </remarks>
    [Fact(DisplayName = "構造同一でも説明が上書きされる場合は確認を出し件数を載せる")]
    public void Run_SameStructureWithDescriptionOverwrite_Confirms()
    {
        // 取込元コードは説明を持たない（＝取り込むと現在図の手書き説明が消える）
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };

        // 現在図は構造こそ同一だが、テーブル・列に手書きの説明を持つ
        var current = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Description = "手書きしたテーブル説明",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                            Description = "手書きした列説明",
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = current,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService { ConfirmResult = false };
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            // テーブル 1 件＋列 1 件＝2 件が上書き対象として文言へ載る
            var shown = dialogs.ConfirmMessages.Should().ContainSingle().Which;
            shown.Should().StartWith(CodeGenStrings.Reverse_ReplaceConfirm);
            shown
                .Should()
                .Contain(string.Format(CodeGenStrings.Reverse_DescriptionOverwriteWarning, 2));
            host.LastReplacedDiagram.Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>構造同一かつ説明も一致する取込は、無確認で続行する</summary>
    [Fact(DisplayName = "構造同一かつ説明も一致する取込は無確認のまま")]
    public void Run_SameStructureAndDescriptions_NoConfirm()
    {
        // 取込元コードと現在図で説明まで一致させる＝上書きで失われるものが無い
        var schema = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Description = "Customers",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                            Description = "Customer identifier",
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(schema);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = schema,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            dialogs.ConfirmMessages.Should().BeEmpty();
            dialogs.WarningConfirmMessages.Should().BeEmpty();
            host.LastReplacedDiagram.Should().NotBeNull();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// 主キーの採番の印を持つ図を、その図から生成したコードで取り込み直しても、確認を出さず印を保つことを検証する
    /// </summary>
    /// <remarks>
    /// 生成コードは主キーの列に <c>[IdentityColumn]</c> を刻まないので、引き継がないと印が消えて署名
    /// （<c>*IDENTITY</c>）の差として置換の確認が出る。
    /// </remarks>
    [Fact(DisplayName = "主キーの採番の印を持つ図を取り込み直しても、確認を出さず印を保つ")]
    public void Run_IdentityPrimaryKey_NoConfirmAndKeepsMark()
    {
        var schema = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Description = "Customers",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                            IsIdentity = true,
                            Description = "Customer identifier",
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(schema);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = schema,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            dialogs.ConfirmMessages.Should().BeEmpty();
            dialogs.WarningConfirmMessages.Should().BeEmpty();
            host.LastReplacedDiagram!.Entities.Single()
                .Columns.Single()
                .IsIdentity.Should()
                .BeTrue();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// 図だけの印（論理の制約の印・グラフ保存の対象にしない印・同期の対象にしない印）は、現在の図の印でなくコードの印を採ることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 生成コードは印を属性に刻むので、製品の取込はDB でない取込として <c>DiagramMergeReconciler.Reconcile</c> を呼ぶ
    /// （<c>database: null</c>）。DB の取込として呼ぶと、印を消したコードを取り込んでも
    /// 現在の図の印が残る（印を外す向きが赤になる）。
    /// </para>
    /// <para>
    /// 形式の往復のエンジンの C# リバースのマージの行（<c>merge-csharp-diagram-only-flags-*</c>）は、このサービスと同じ並びを
    /// テスト側のアダプタで組むので、製品の呼び出しの引数はこのテストだけが見る。
    /// </para>
    /// </remarks>
    [Theory(
        DisplayName = "図だけの印（論理・グラフ保存・同期の対象にしない印）は現在の図の印でなくコードの印を採る"
    )]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Run_DiagramOnlyFlags_TakeFlagsFromCode(bool currentFlags, bool codeFlags)
    {
        var (picked, root) = WriteGeneratedSource(FlaggedDiagram(codeFlags));

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = FlaggedDiagram(currentFlags),
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            var merged = host.LastReplacedDiagram!;
            merged.Relationships.Single().IsLogical.Should().Be(codeFlags);
            merged.Relationships.Single().ExcludeFromGraphSave.Should().Be(codeFlags);
            merged
                .Entities.Single(e => e.TableName == "orders")
                .UniqueConstraints.Single()
                .IsLogical.Should()
                .Be(codeFlags);
            // 生成コードは同期の対象にしない印をエンティティクラスの [ExcludedFromSync] に刻むので、コードの印を採る
            merged
                .Entities.Single(e => e.TableName == "orders")
                .ExcludeFromSync.Should()
                .Be(codeFlags);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// customers 1 対多 orders の図。<paramref name="flagged"/> なら、リレーションを論理・グラフ保存の対象外にし、
    /// orders.customer_id の一意制約を論理にし、orders を同期の対象にしない
    /// </summary>
    /// <param name="flagged">印を付けるか</param>
    private static ErDiagram FlaggedDiagram(bool flagged)
    {
        var customers = new Entity
        {
            TableName = "customers",
            Columns =
            {
                new Column
                {
                    Name = "customer_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
            },
        };
        var orders = new Entity
        {
            TableName = "orders",
            ExcludeFromSync = flagged,
            Columns =
            {
                new Column
                {
                    Name = "order_id",
                    DataType = "int",
                    IsPrimaryKey = true,
                    IsNullable = false,
                },
                new Column
                {
                    Name = "customer_id",
                    DataType = "int",
                    IsNullable = false,
                    IsForeignKey = true,
                },
            },
        };
        orders.UniqueConstraints.Add(
            new UniqueConstraint
            {
                Name = "UQ_orders_customer_id",
                ColumnIds = [orders.Columns[1].Id],
                IsLogical = flagged,
            }
        );

        return new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities = { customers, orders },
            Relationships =
            {
                new Relationship
                {
                    SourceEntityId = customers.Id,
                    TargetEntityId = orders.Id,
                    ConstraintName = "FK_orders_customers",
                    ColumnPairs = [new(customers.Columns[0].Id, orders.Columns[1].Id)],
                    IsLogical = flagged,
                    ExcludeFromGraphSave = flagged,
                },
            },
        };
    }

    /// <summary>置換確認を拒否（キャンセル）すると図を差し替えない</summary>
    [Fact(DisplayName = "置換確認の拒否では図を差し替えない")]
    public void Run_ReplacementDeclined_DoesNotReplace()
    {
        var current = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "existing",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };

        // 取込元コードは別テーブル＝構造差分ありで確認ダイアログを誘発する
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "imported",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = current,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService { ConfirmResult = false };
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            dialogs
                .ConfirmMessages.Should()
                .ContainSingle()
                .Which.Should()
                .Be(CodeGenStrings.Reverse_ReplaceConfirm);
            host.LastReplacedDiagram.Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>確認の最中に図が変わったら（外部変更の自動再読込など）、確認の前の図から作った結果を当てない</summary>
    [Fact(
        DisplayName = "置換確認の最中に図が変わったら、取り込まずに取りやめをダイアログで知らせる"
    )]
    public void Run_DiagramChangedDuringConfirm_IsAbandoned()
    {
        var current = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "existing",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "imported",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = current,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService { ConfirmResult = true };
            dialogs.OnConfirm = () => host.DiagramRevisionToReturn++;
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            dialogs.ConfirmMessages.Should().ContainSingle("確認は出た");
            host.LastReplacedDiagram.Should().BeNull("確認の前の図から作ったマージ結果を当てない");
            dialogs
                .InformationMessages.Should()
                .Equal(CodeGenStrings.Reverse_DiagramChangedDuringConfirm);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>ホストに未保存変更があるときの置換確認は、警告水準（ConfirmWarning）で表示される</summary>
    [Fact(DisplayName = "ダーティ時の置換確認は警告水準（Warning）になる")]
    public void Run_DirtyHost_UsesWarningConfirmation()
    {
        var current = new ErDiagram
        {
            TargetDbms = "sqlserver",
            Entities =
            {
                new Entity
                {
                    TableName = "existing",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };

        // 取込元コードは別テーブル＝構造差分ありで確認ダイアログを誘発する
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "imported",
                    Columns =
                    {
                        new Column
                        {
                            Name = "id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            // ホストは未保存変更あり（IsDirty=true）＝置換で編集内容が失われる状態
            var host = new StubErDiagramHost
            {
                DiagramToReturn = current,
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
                IsDirtyToReturn = true,
            };
            var dialogs = new StubDialogService { ConfirmResult = false };
            var files = new StubFileDialogService { OpenResult = picked };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            // 未保存変更が失われる置換のため、警告水準の確認になる（通常確認は使わない）
            dialogs
                .WarningConfirmMessages.Should()
                .ContainSingle()
                .Which.Should()
                .Be(CodeGenStrings.Reverse_ReplaceConfirm);
            dialogs.ConfirmMessages.Should().BeEmpty();
            host.LastReplacedDiagram.Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>解析対象クラスが無いファイルは、案内メッセージのエラーダイアログで提示され差し替えない</summary>
    [Fact(DisplayName = "対象クラス 0 件は案内メッセージのエラーダイアログ")]
    public void Run_NoTargetClasses_ShowsError()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "QuickERReverseGuiTests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);
        var sourcePath = Path.Combine(root, "Plain.cs");
        File.WriteAllText(
            sourcePath,
            "namespace Sample; public class Plain { public int Id { get; set; } }"
        );

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = new ErDiagram(),
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService
            {
                OpenResult = new FileDialogResult(sourcePath, 1),
            };
            var service = new CodeReverseCommandService(host, dialogs, files);

            service.Run();

            host.LastReplacedDiagram.Should().BeNull();
            dialogs
                .ErrorMessages.Should()
                .ContainSingle()
                .Which.Should()
                .Be(ReverseStrings.Reverse_NoTargetClasses);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>解析警告が無い取込は、単文の完了通知（モーダル）だけを出すことを検証する</summary>
    /// <remarks>外部（C# コード）からの取込はファイル取込と同水準のためモーダルで知らせる。</remarks>
    [Fact(DisplayName = "コード取込の完了はモーダルで知らせる")]
    public void Run_Success_ShowsCompletionDialog()
    {
        var codeDiagram = new ErDiagram
        {
            Entities =
            {
                new Entity
                {
                    TableName = "customers",
                    Columns =
                    {
                        new Column
                        {
                            Name = "customer_id",
                            DataType = "int",
                            IsPrimaryKey = true,
                            IsNullable = false,
                        },
                    },
                },
            },
        };
        var (picked, root) = WriteGeneratedSource(codeDiagram);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = new ErDiagram(),
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var service = new CodeReverseCommandService(
                host,
                dialogs,
                new StubFileDialogService { OpenResult = picked }
            );

            service.Run();

            host.LastReplacedDiagram.Should().NotBeNull();
            dialogs
                .InformationMessages.Should()
                .ContainSingle()
                .Which.Should()
                .Be(CodeGenStrings.Reverse_ImportCompleted);
            dialogs.InformationDetailsMessages.Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>解析警告があるときは、完了通知へ内訳（警告の箇条書き）を添えることを検証する</summary>
    /// <remarks>
    /// 属性の無い列のスキップや展開できない型トークンは見逃せないため、詳細ダイアログで提示する。
    /// CLI（<c>quicker reverse</c>）が stderr へ出しているのと同じ警告を GUI でも見せる。
    /// </remarks>
    [Fact(DisplayName = "コード取込の解析警告は完了通知へ内訳として添える")]
    public void Run_WithParseWarnings_ShowsDetails()
    {
        // 展開できない型トークンは verbatim 採用＋警告になる（CSharpReverseParser の既定挙動）
        const string source = """
            namespace Sample;

            [Table("things")]
            public partial class ThingEntity
            {
                [Column("weird")]
                [DbColumnMeta("bogustype")]
                public object Weird { get; set; }
            }
            """;
        var (picked, root) = WriteSource(source);

        try
        {
            var host = new StubErDiagramHost
            {
                DiagramToReturn = new ErDiagram(),
                ProvidersToReturn = SqlServerRegistry(),
                TargetDbmsToReturn = "sqlserver",
            };
            var dialogs = new StubDialogService();
            var service = new CodeReverseCommandService(
                host,
                dialogs,
                new StubFileDialogService { OpenResult = picked }
            );

            service.Run();

            host.LastReplacedDiagram.Should().NotBeNull();
            dialogs.InformationMessages.Should().BeEmpty();

            var shown = dialogs.InformationDetailsMessages.Should().ContainSingle().Subject;
            shown.Message.Should().StartWith(CodeGenStrings.Reverse_ImportCompleted);
            shown.Message.Should().EndWith(CodeGenStrings.Csharp_WarningIntro);
            shown.Details.Should().Contain("bogustype");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>指定した C# ソースを一時ファイルへ書き出し、選択結果を返す</summary>
    private static (FileDialogResult picked, string root) WriteSource(string source)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "QuickERReverseGuiTests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);

        var sourcePath = Path.Combine(root, "Model.g.cs");
        File.WriteAllText(sourcePath, source);

        return (new FileDialogResult(sourcePath, 1), root);
    }
}
