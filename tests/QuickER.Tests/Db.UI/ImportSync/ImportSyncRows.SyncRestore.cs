using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

internal static partial class ImportSyncRows
{
    /// <summary>止まった同期が「元に戻すか」を聞く行の理由</summary>
    private const string RestoreOfferReason =
        "同期が途中で止まったら、外れたままの制約を添えて、元に戻すかを 1 度だけ聞く";

    /// <summary>失敗の知らせの順の行の理由</summary>
    private const string RefreshBeforeNoticeReason =
        "失敗の知らせは、DB を読み直して外れたままの制約を調べた後に出す";

    /// <summary>読めなかった DB を後で読めた行の理由</summary>
    private const string ListAfterRecoveredRefreshReason =
        "止まった後に読めなかった DB を読めたら、外れたままの制約を挙げる";

    /// <summary>閉じる前に聞く行の理由</summary>
    private const string ConfirmCloseReason = "外れたままの制約の一覧を、確かめずに失わせない";

    private const string ForeignKeyName = "fk_orders_customers";
    private const string UniqueName = "uq_orders_code";

    /// <summary>止まった同期の場面（在る制約を手で動かせる DB の代わり・差分は両端の列の型の変更）</summary>
    /// <remarks>
    /// 親 customers(id)・子 orders(id, customer_id, code) に、外部キー（ON DELETE CASCADE）と一意制約が 1 つずつ在る。
    /// 図は両端の列の型だけが違うので、計画は外部キーを外してから付け直す。実行器の手は <see cref="Steps"/> の順に使い、
    /// 尽きたら、流れた文が付ける制約を戻してコミットする。
    /// </remarks>
    private sealed class StoppedSync
    {
        private readonly ImportSyncHarness _harness;
        private readonly string _key;
        private readonly string _changedKey;
        private readonly string _code;
        private readonly ForeignKeyReferentialAction _diagramOnDelete;
        private readonly string _diagramForeignKeyName;
        private readonly string _uniqueName;
        private ForeignKeyReferentialAction _onDelete = ForeignKeyReferentialAction.Cascade;
        private string _foreignKeyName = ForeignKeyName;

        public StoppedSync(
            ImportSyncHarness harness,
            IDatabaseProvider? dialect = null,
            bool foreignKeyInDiagram = true,
            ForeignKeyReferentialAction diagramOnDelete = ForeignKeyReferentialAction.Cascade,
            string diagramForeignKeyName = ForeignKeyName,
            string uniqueName = UniqueName
        )
        {
            _harness = harness;
            _diagramOnDelete = diagramOnDelete;
            _diagramForeignKeyName = diagramForeignKeyName;
            _uniqueName = uniqueName;
            dialect ??= new MySqlProvider();
            (_key, _changedKey, _code) = dialect.Name switch
            {
                DialectNames.Oracle => ("NUMBER(10)", "NUMBER(19)", "VARCHAR2(20)"),
                DialectNames.MySql => ("int", "bigint", "varchar(20)"),
                _ => ("int", "bigint", "nvarchar(20)"),
            };
            Provider = ImportSyncHarness.SyncProvider(dialect, Import());
            ReadableAgain();
            Provider.Executor.Behave(Run);
            Target = Import(diagram: true);
            Dialog = harness.CreateSync(
                Provider,
                new DbConnectionSettings { Database = "shop", ServiceName = "SHOP" },
                Target.Entities,
                foreignKeyInDiagram ? Target.Relationships : []
            );
        }

        /// <summary>同期の目標の図</summary>
        public SchemaImportResult Target { get; }

        /// <summary>取込と実行器の偽物</summary>
        public ImportSyncProvider Provider { get; }

        /// <summary>同期のダイアログ</summary>
        public SchemaSyncDialogViewModel Dialog { get; }

        /// <summary>DB に今は無い制約の名前</summary>
        public HashSet<string> Missing { get; } = new(StringComparer.Ordinal);

        /// <summary>子の表が DB から消えたか</summary>
        public bool ChildDropped { get; set; }

        /// <summary>型の変更が DB に入ったか</summary>
        public bool TypesApplied { get; set; }

        /// <summary>子の表の <c>id</c> が自動採番か（MySQL の取込だけが埋める事実）</summary>
        public bool HasAutoIncrement { get; set; }

        /// <summary>テーブルの名前から、図に入らない設定を引く（既定は無し）</summary>
        public Func<string, DatabaseObject[]> Objects { get; init; } = _ => [];

        /// <summary>実行器が呼ばれるたびに 1 つずつ使う手（渡されるのは流す文）</summary>
        public Queue<Func<string, SchemaSyncResult>> Steps { get; } = [];

        /// <summary>直近の実行で、実行器を呼んだ後に出た「元に戻すか」の問い</summary>
        public IReadOnlyList<(string Message, string Details, string Title)> Offers
        {
            get;
            private set;
        } = [];

        /// <summary>直近の実行で、最初の実行器の呼び出しの後に流れた文</summary>
        public IReadOnlyList<string> RestoreScripts { get; private set; } = [];

        /// <summary>DB を読める（<see cref="ImportSyncImporter.Fail"/> の後に、接続が戻る）</summary>
        public void ReadableAgain() => Provider.Importer.Behavior = () => Task.FromResult(Import());

        /// <summary>今の DB の取込の結果</summary>
        public SchemaImportResult Read() => Import();

        /// <summary>図の定義の外部キーが DB に付く</summary>
        public void AttachDiagramForeignKey()
        {
            Missing.Remove(ForeignKeyName);
            _onDelete = _diagramOnDelete;
            _foreignKeyName = _diagramForeignKeyName;
        }

        /// <summary>同期の文が制約を外した所で止まる手</summary>
        public Func<string, SchemaSyncResult> StopsAfterDropping(params string[] names) =>
            _ =>
            {
                Missing.UnionWith(names);
                return new SchemaSyncResult { Committed = false, Error = "statement 3 failed" };
            };

        /// <summary>差分を取り直し、選べる変更を全部選んで（<paramref name="except"/> の種類は外して）実行する</summary>
        /// <param name="restore">失敗の後の「元に戻すか」への答え</param>
        /// <param name="except">選ばない差分の種類</param>
        public async Task RunAsync(bool restore, params SchemaDiffKind[] except)
        {
            await _harness.RefreshAsync(Dialog);
            _harness.SelectAll(Dialog);

            foreach (var item in Dialog.DiffItems.Where(item => except.Contains(item.Kind)))
            {
                item.IsSelected = false;
            }

            Dialog.ScriptPreview.Should().NotBeEmpty("場面の前提：流す文がある");
            var scripts = Provider.Executor.Scripts.Count;
            var confirms = -1;
            _harness.Dialogs.ConfirmResult = true;
            Provider.Executor.OnCalled = () =>
            {
                // 実行の確認には承知し、その後に出る問いへの答えだけを変える
                if (confirms < 0)
                {
                    confirms = _harness.Dialogs.WarningConfirmDetailsMessages.Count;
                    _harness.Dialogs.ConfirmResult = restore;
                }
            };

            await _harness.ExecuteAsync(Dialog);

            Provider.Executor.OnCalled = null;
            confirms.Should().BeGreaterThanOrEqualTo(0, "場面の前提：実行器まで進む");
            Offers = [.. _harness.Dialogs.WarningConfirmDetailsMessages.Skip(confirms)];
            RestoreScripts = [.. Provider.Executor.Scripts.Skip(scripts + 1)];
        }

        /// <summary>「元に戻すか」の問いがちょうど 1 度出たことを確かめ、詳細の欄（制約の一覧）を返す</summary>
        public string OfferedList() =>
            Offers.Should().ContainSingle(RestoreOfferReason).Which.Details;

        private SchemaSyncResult Run(string script)
        {
            if (Steps.TryDequeue(out var step))
            {
                return step(script);
            }

            Missing.RemoveWhere(name => script.Contains(name, StringComparison.OrdinalIgnoreCase));
            return new SchemaSyncResult { Committed = true };
        }

        /// <summary>今の DB の取込の結果（<paramref name="diagram"/> が真なら図の側）</summary>
        private SchemaImportResult Import(bool diagram = false)
        {
            var key = diagram || TypesApplied ? _changedKey : _key;
            var parent = TableOf("customers", Col("id", key, pk: true));
            var child = TableOf(
                "orders",
                Col("id", _key, pk: true),
                Col("customer_id", key),
                Col("code", _code)
            );

            if (diagram || !Missing.Contains(UniqueName))
            {
                child.UniqueConstraints.Add(
                    new UniqueConstraint { Name = _uniqueName, ColumnIds = [child.Columns[2].Id] }
                );
            }

            var foreignKey = new Relationship
            {
                SourceEntityId = parent.Id,
                TargetEntityId = child.Id,
                Type = RelationshipType.OneToMany,
                ColumnPairs = [new(parent.Columns[0].Id, child.Columns[1].Id)],
                ConstraintName = diagram ? _diagramForeignKeyName : _foreignKeyName,
                OnDelete = diagram ? _diagramOnDelete : _onDelete,
            };
            var hasChild = diagram || !ChildDropped;
            Entity[] tables = hasChild ? [parent, child] : [parent];

            return new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = HasAutoIncrement ? [new("orders", "id", ["PRIMARY"])] : [],
                DatabaseObjects =
                [
                    .. tables
                        .Select(table => new SchemaTableObjects(table, Objects(table.TableName)))
                        .Where(table => table.Objects.Count > 0),
                ],
                Entities = [.. tables],
                Relationships =
                    hasChild && (diagram || !Missing.Contains(ForeignKeyName)) ? [foreignKey] : [],
            };
        }
    }

    /// <summary>途中で止まった同期の後の、外れたままの制約の知らせと「元に戻す」</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncRestoreRows() =>
        [
            .. new (string Id, Func<IDatabaseProvider> Create)[]
            {
                ("mysql", () => new MySqlProvider()),
                ("oracle", () => new OracleProvider()),
            }.SelectMany(dialect =>
                new[] { false, true }.Select(throws =>
                    Row(
                        $"sync-dialog-stopped-lists-missing-constraint-{dialect.Id}-{(throws ? "threw" : "failed")}",
                        $"{dialect.Id} の同期が{(throws ? "例外で抜けた" : "断られた")}ら、外れたままの外部キーを定義つきで 1 度だけ知らせ、断れば何も流さない",
                        [(SyncDiff, Fail)],
                        async h =>
                        {
                            var sync = new StoppedSync(h, dialect.Create());
                            var stop = sync.StopsAfterDropping(ForeignKeyName);
                            sync.Steps.Enqueue(script =>
                                throws
                                    ? throw new InvalidOperationException(stop(script).Error)
                                    : stop(script)
                            );

                            await sync.RunAsync(restore: false);

                            sync.OfferedList()
                                .Should()
                                .Contain(ForeignKeyName)
                                .And.Contain("ON DELETE CASCADE")
                                .And.NotContain(UniqueName, "外れていない制約は挙げない");
                            sync.Offers[0].Message.Should().Contain("statement 3 failed");
                            h.Dialogs.ErrorMessages.Should()
                                .BeEmpty("失敗の知らせは、問いと合わせて 1 件にする");
                            sync.RestoreScripts.Should().BeEmpty();
                        }
                    )
                )
            ),
            .. new (string Id, Func<IDatabaseProvider> Create, bool RefreshFails)[]
            {
                ("rolled-back", () => new SqlServerProvider(), false),
                ("nothing-missing", () => new MySqlProvider(), false),
                ("unreadable", () => new MySqlProvider(), true),
            }.Select(state =>
                Row(
                    $"sync-dialog-stopped-notice-after-refresh-{state.Id}",
                    "同期が止まった知らせは、DB を読み直した後に 1 件だけ出し、挙げる制約が無ければ戻すかを聞かない",
                    [(SyncDiff, Fail)],
                    async h =>
                    {
                        var sync = new StoppedSync(h, state.Create());
                        sync.Steps.Enqueue(script =>
                        {
                            if (state.RefreshFails)
                            {
                                sync.Provider.Importer.Fail("network down");
                            }

                            return sync.StopsAfterDropping()(script);
                        });
                        var importsAtNotice = new List<int>();
                        h.Dialogs.OnBeforeShow = () =>
                            importsAtNotice.Add(sync.Provider.Importer.Calls);

                        await sync.RunAsync(restore: true);

                        importsAtNotice.Should().Equal([2], RefreshBeforeNoticeReason);
                        h.Dialogs.ErrorMessages.Should()
                            .ContainSingle()
                            .Which.Should()
                            .Contain("statement 3 failed");
                        sync.Offers.Should().BeEmpty();
                        sync.RestoreScripts.Should().BeEmpty();
                    }
                )
            ),
            Row(
                "sync-dialog-stopped-restore-adds-previous-definition",
                "承知すると、前の定義の外部キーを付ける文だけを流し、全部戻ったことを知らせ、閉じない",
                [(SyncDiff, Fail)],
                async h =>
                {
                    // 図の定義は NO ACTION。戻すのは DB に在った CASCADE の側
                    var sync = new StoppedSync(
                        h,
                        diagramOnDelete: ForeignKeyReferentialAction.NoAction
                    );
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(ForeignKeyName);
                    sync.RestoreScripts.Should()
                        .ContainSingle()
                        .Which.Should()
                        .Contain(ForeignKeyName)
                        .And.Contain("ON DELETE CASCADE")
                        .And.NotContain("MODIFY", "選んだ変更の続きは流さない");
                    sync.Missing.Should().BeEmpty();
                    h.Dialogs.ErrorMessages.Should().BeEmpty();
                    h.Dialogs.InformationMessages.Should().ContainSingle();
                    h.Closes(sync.Dialog).Should().BeEmpty("選んだ変更はまだ入っていない");
                }
            ),
            Row(
                "sync-dialog-stopped-restore-continues-after-refusal",
                "1 つが断られても次の制約を流し、戻せなかった制約だけを DB の理由つきで知らせる",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    sync.Steps.Enqueue(_ => new SchemaSyncResult
                    {
                        Committed = false,
                        Error = "duplicate entry",
                    });

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(ForeignKeyName).And.Contain(UniqueName);
                    sync.RestoreScripts.Should().HaveCount(2);
                    sync.RestoreScripts[0]
                        .Should()
                        .Contain(UniqueName, "一意制約は外部キーより先に付ける");
                    sync.RestoreScripts[1].Should().Contain(ForeignKeyName);
                    sync.Missing.Should().Equal(UniqueName);
                    h.Dialogs.ErrorDetailsMessages.Should()
                        .ContainSingle()
                        .Which.Details.Should()
                        .Contain(UniqueName)
                        .And.Contain("duplicate entry")
                        .And.NotContain(ForeignKeyName);
                }
            ),
            Row(
                "sync-dialog-stopped-restore-stops-when-connection-is-lost",
                "戻す途中で接続が切れたら、残りの制約は流さない",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    sync.Steps.Enqueue(_ => throw new InvalidOperationException("connection lost"));

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(ForeignKeyName).And.Contain(UniqueName);
                    sync.RestoreScripts.Should().ContainSingle();
                    sync.Missing.Should().HaveCount(2);
                }
            ),
            Row(
                "sync-dialog-stopped-restore-rereads-before-running",
                "承知した後に読み直して、制約がもう付いていれば何も流さない",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    // 問いを出している間に、DB の側で付いた（つながったままの前の文の完了・ほかの利用者）
                    h.Dialogs.OnConfirmWarningDetails = sync.Missing.Clear;

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(ForeignKeyName);
                    sync.RestoreScripts.Should().BeEmpty();
                    h.Dialogs.ErrorMessages.Should().BeEmpty();
                    h.Dialogs.InformationMessages.Should().ContainSingle();
                }
            ),
            Row(
                "sync-dialog-stopped-lists-constraint-not-in-diagram",
                "図に無く、削除も選んでいない外部キーが外れたままなら、それも挙げる",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));

                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    sync.OfferedList().Should().Contain(ForeignKeyName);
                }
            ),
            Row(
                "sync-dialog-stopped-does-not-list-chosen-drop",
                "利用者が削除を選んだ外部キーは挙げず、ほかに外れた制約だけを挙げる",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));

                    await sync.RunAsync(restore: false);

                    sync.OfferedList().Should().Contain(UniqueName).And.NotContain(ForeignKeyName);
                }
            ),
            Row(
                "sync-dialog-stopped-twice-accumulates",
                "戻さずに流した次の同期も止まったら、前の同期で外れた制約と合わせて挙げる",
                [(SyncDiff, Fail), (SyncMissing, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(sync.StopsAfterDropping(UniqueName));
                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    await sync.RunAsync(restore: false);

                    sync.OfferedList().Should().Contain(ForeignKeyName).And.Contain(UniqueName);
                }
            ),
            Row(
                "sync-dialog-stopped-unreadable-then-refresh-lists-missing",
                "止まった後に DB を読めなくても、差分の取り直しで読めたら、外れたままの制約を次の実行の確認に挙げる",
                [(SyncDiff, Fail), (SyncUnchecked, Refresh), (SyncMissing, Confirm)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(script =>
                    {
                        sync.Provider.Importer.Fail("network down");
                        return sync.StopsAfterDropping(ForeignKeyName)(script);
                    });
                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);
                    sync.Offers.Should().BeEmpty("場面の前提：読めないので一覧を作れない");
                    var shown = h.Dialogs.WarningConfirmDetailsMessages.Count;
                    sync.ReadableAgain();

                    await sync.RunAsync(restore: false);

                    h.Dialogs.WarningConfirmDetailsMessages.Skip(shown)
                        .Select(m => m.Details)
                        .Should()
                        .Contain(
                            details =>
                                details.Contains(ForeignKeyName)
                                && details.Contains("ON DELETE CASCADE"),
                            ListAfterRecoveredRefreshReason
                        );
                }
            ),
            .. new[] { ForeignKeyName, "fk_orders_buyers" }.Select(diagramName =>
                Row(
                    $"sync-dialog-stopped-replaced-by-diagram-definition-leaves-list-{(diagramName == ForeignKeyName ? "same-name" : "other-name")}",
                    "外れた外部キーの代わりに図の定義の外部キーが付いたら、次に止まっても前の定義は挙げない",
                    [(SyncDiff, Fail), (SyncMissing, Fail)],
                    async h =>
                    {
                        var sync = new StoppedSync(
                            h,
                            diagramOnDelete: ForeignKeyReferentialAction.NoAction,
                            diagramForeignKeyName: diagramName
                        );
                        sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                        sync.Steps.Enqueue(script =>
                        {
                            sync.AttachDiagramForeignKey();
                            return sync.StopsAfterDropping(UniqueName)(script);
                        });
                        await sync.RunAsync(
                            restore: false,
                            SchemaDiffKind.AlterForeignKey,
                            SchemaDiffKind.DropForeignKey,
                            SchemaDiffKind.AddForeignKey
                        );
                        sync.OfferedList().Should().Contain("ON DELETE CASCADE");

                        await sync.RunAsync(restore: false);

                        sync.OfferedList()
                            .Should()
                            .Contain(UniqueName)
                            .And.NotContain("FOREIGN KEY");
                    }
                )
            ),
            Row(
                "sync-dialog-stopped-other-added-constraint-does-not-replace",
                "次の同期が付けた別の役目の制約は、外れたままの外部キーの代わりに数えない",
                [(SyncDiff, Fail), (SyncMissing, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    sync.Steps.Enqueue(script =>
                    {
                        script.Should().Contain(UniqueName, "場面の前提：一意制約の追加を選ぶ");
                        sync.Missing.Remove(UniqueName);
                        return sync.StopsAfterDropping()(script);
                    });
                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    await sync.RunAsync(restore: false);

                    sync.OfferedList().Should().Contain(ForeignKeyName).And.NotContain(UniqueName);
                }
            ),
            Row(
                "sync-dialog-stopped-table-gone-leaves-list",
                "止まった後に表ごと無くなったら、その表の制約は挙げない",
                [(SyncDiff, Fail), (SyncMissing, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(script =>
                    {
                        sync.ChildDropped = true;
                        return sync.StopsAfterDropping()(script);
                    });
                    // 作り直す子の表の外部キーは、図の型どうしになる親の列の型の変更（既定で外れている）を待つ
                    h.AwaitedBy = item =>
                        sync.ChildDropped && item.Kind == SchemaDiffKind.AddForeignKey
                            ? sync.Dialog.DiffItems.Where(other =>
                                other.Kind == SchemaDiffKind.AlterColumn
                                && other.TableName == "customers"
                            )
                            : [];
                    await sync.RunAsync(restore: false);
                    sync.OfferedList().Should().Contain(ForeignKeyName);

                    await sync.RunAsync(restore: false);

                    sync.Offers.Should().BeEmpty();
                    h.Dialogs.ErrorMessages.Should().ContainSingle();
                }
            ),
            Row(
                "sync-dialog-stopped-next-confirm-repeats-list",
                "外れたままの制約があるまま次の同期を流すとき、実行の確認の先頭にもう 1 度挙げる",
                [(SyncDiff, Fail), (SyncMissing, Confirm)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    await sync.RunAsync(restore: false);
                    sync.OfferedList().Should().Contain(ForeignKeyName);
                    var shown = h.Dialogs.WarningConfirmDetailsMessages.Count;

                    await sync.RunAsync(restore: false);

                    h.Dialogs.WarningConfirmDetailsMessages[shown]
                        .Details.Should()
                        .Contain(ForeignKeyName);
                }
            ),
            Row(
                "sync-dialog-stopped-list-blocks-auto-close",
                "図に無い制約が外れたままなら、次の同期で差分が 0 件になっても自動で閉じない",
                [(SyncDiff, Fail), (SyncMissing, Apply)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(_ =>
                    {
                        sync.TypesApplied = true;
                        return new SchemaSyncResult { Committed = true };
                    });
                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    await sync.RunAsync(restore: false);

                    sync.Dialog.DiffItems.Should().BeEmpty("場面の前提：差分は 0 件になる");
                    h.Closes(sync.Dialog).Should().BeEmpty(ConfirmCloseReason);
                }
            ),
            Row(
                "sync-dialog-stopped-without-differences-lists-and-blocks-close",
                "型の変更が全部入った所で止まり、差分が 0 件に見えても、図に無い外れたままの外部キーを挙げ、確かめずには閉じない",
                [(SyncDiff, Fail), (SyncMissing, Close)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    var stop = sync.StopsAfterDropping(ForeignKeyName);
                    sync.Steps.Enqueue(script =>
                    {
                        sync.TypesApplied = true;
                        return stop(script);
                    });

                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    sync.Dialog.DiffItems.Should().BeEmpty("場面の前提：差分は 0 件になる");
                    sync.OfferedList().Should().Contain(ForeignKeyName).And.NotContain(UniqueName);
                    h.Dialogs.ConfirmResult = false;
                    h.Closes(sync.Dialog).Should().BeEmpty(ConfirmCloseReason);
                }
            ),
            .. new[] { false, true }.Select(unreadable =>
                Row(
                    $"sync-dialog-stopped-close-asks-{(unreadable ? "unchecked" : "listed")}",
                    unreadable
                        ? "止まった後に DB を読めず、外れたままの制約を確かめていないなら、閉じる前に聞き、断れば閉じない"
                        : "外れたままの制約が残っているなら、閉じる前に聞き、断れば閉じない",
                    [(SyncDiff, Fail), (unreadable ? SyncUnchecked : SyncMissing, Close)],
                    async h =>
                    {
                        var sync = new StoppedSync(h);
                        sync.Steps.Enqueue(script =>
                        {
                            if (unreadable)
                            {
                                sync.Provider.Importer.Fail("network down");
                            }

                            return sync.StopsAfterDropping(ForeignKeyName)(script);
                        });
                        await sync.RunAsync(restore: false);
                        h.Dialogs.ConfirmResult = false;

                        h.Close(sync.Dialog);

                        h.Closes(sync.Dialog).Should().BeEmpty(ConfirmCloseReason);
                        h.Dialogs.ConfirmResult = true;

                        h.Close(sync.Dialog);

                        h.Closes(sync.Dialog).Should().ContainSingle();
                    }
                )
            ),
        ];
}
