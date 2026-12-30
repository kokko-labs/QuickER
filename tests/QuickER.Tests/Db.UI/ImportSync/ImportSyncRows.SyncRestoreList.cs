using System.IO;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Sqlite;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncOp;
using static QuickER.Tests.Db.UI.ImportSync.ImportSyncState;
using DbStrings = QuickER.Db.UI.Resources.Strings;

namespace QuickER.Tests.Db.UI.ImportSync;

internal static partial class ImportSyncRows
{
    private const string CompositeForeignKeyName = "fk_lines_orders";

    /// <summary>複合の主キーを参照する外部キーが在る DB の代わり（主キーの列の並びと、2 つの制約の有無を手で動かす）</summary>
    /// <remarks>
    /// 図は <c>orders.note</c> の型だけが違い、同期しても DB は変わらないので、何度でも流せる。
    /// </remarks>
    private sealed class CompositeKeySync
    {
        private readonly ImportSyncHarness _harness;

        public CompositeKeySync(ImportSyncHarness harness)
        {
            _harness = harness;
            Provider = ImportSyncHarness.SyncProvider(new MySqlProvider());
            Provider.Importer.Behavior = () => Task.FromResult(Import(KeyOrder, HasKey));
            Provider.Executor.Behave(script =>
                Steps.TryDequeue(out var step)
                    ? step(script)
                    : new SchemaSyncResult { Committed = true }
            );
            var target = Import(["no", "shop"], hasKey: true, diagram: true);
            Dialog = harness.CreateSync(
                Provider,
                new DbConnectionSettings { Database = "shop" },
                target.Entities,
                target.Relationships
            );
        }

        /// <summary>取込と実行器の偽物</summary>
        public ImportSyncProvider Provider { get; }

        /// <summary>同期のダイアログ</summary>
        public SchemaSyncDialogViewModel Dialog { get; }

        /// <summary>主キーの列の並び</summary>
        public string[] KeyOrder { get; set; } = ["shop", "no"];

        /// <summary>主キーが在るか</summary>
        public bool HasKey { get; set; } = true;

        /// <summary>外部キーが在るか</summary>
        public bool HasForeignKey { get; set; } = true;

        /// <summary>実行器が呼ばれるたびに 1 つずつ使う手</summary>
        public Queue<Func<string, SchemaSyncResult>> Steps { get; } = [];

        /// <summary>DB を変えてから止まる手</summary>
        public static Func<string, SchemaSyncResult> StopsAfter(Action change) =>
            _ =>
            {
                change();
                return new SchemaSyncResult { Committed = false, Error = "statement 3 failed" };
            };

        /// <summary>選べる変更を全部選んで実行し、最初の実行器の呼び出しの後に流れた文を返す</summary>
        public async Task<IReadOnlyList<string>> RunAsync(bool restore)
        {
            await _harness.RefreshAsync(Dialog);
            _harness.SelectAll(Dialog);
            var scripts = Provider.Executor.Scripts.Count;
            _harness.Dialogs.ConfirmResult = true;
            Provider.Executor.OnCalled = () => _harness.Dialogs.ConfirmResult = restore;

            await _harness.ExecuteAsync(Dialog);

            Provider.Executor.OnCalled = null;
            return [.. Provider.Executor.Scripts.Skip(scripts + 1)];
        }

        private SchemaImportResult Import(string[] keyOrder, bool hasKey, bool diagram = false)
        {
            var parent = TableOf(
                "orders",
                Col("shop", "int", pk: hasKey),
                Col("no", "int", pk: hasKey),
                Col("note", diagram ? "varchar(40)" : "varchar(20)")
            );
            var child = TableOf(
                "order_lines",
                Col("id", "int", pk: true),
                Col("order_shop", "int"),
                Col("order_no", "int")
            );

            foreach (var column in parent.Columns)
            {
                column.IsNullable = false;
            }

            if (hasKey)
            {
                parent.PrimaryKeyColumnIds =
                [
                    .. keyOrder.Select(name => parent.Columns.Single(c => c.Name == name).Id),
                ];
            }

            return new SchemaImportResult
            {
                PrimaryKeyNames = [],
                AutoIncrementColumns = [],
                DatabaseObjects = [],
                Entities = [parent, child],
                Relationships =
                    diagram || HasForeignKey
                        ?
                        [
                            new Relationship
                            {
                                SourceEntityId = parent.Id,
                                TargetEntityId = child.Id,
                                Type = RelationshipType.OneToMany,
                                ColumnPairs =
                                [
                                    new(parent.Columns[0].Id, child.Columns[1].Id),
                                    new(parent.Columns[1].Id, child.Columns[2].Id),
                                ],
                                ConstraintName = CompositeForeignKeyName,
                            },
                        ]
                        : [],
            };
        }
    }

    /// <summary>止まった後の取り直しの最中など、閉じられるかを見る時点</summary>
    private enum RereadAfter
    {
        /// <summary>同期が止まった</summary>
        Stopped,

        /// <summary>「元に戻す」を押した</summary>
        Restoring,

        /// <summary>同期が成功した</summary>
        Committed,
    }

    /// <summary>自動採番の指定が消えたことを知らせる時点</summary>
    private enum AutoIncrementNotice
    {
        /// <summary>外れたままの制約がある</summary>
        Offer,

        /// <summary>外れたままの制約が無い</summary>
        NothingMissing,

        /// <summary>全部戻した</summary>
        Restored,

        /// <summary>同期が成功した（利用者の選んだとおりなので知らせない）</summary>
        Committed,
    }

    /// <summary>外れたままの制約の一覧と「元に戻す」の、2 度目からの手・最中・知らせの続き</summary>
    private static IEnumerable<ScenarioRow<ImportSyncCase>> SyncRestoreListRows() =>
        [
            Row(
                "sync-dialog-restore-again-after-partial-failure",
                "一部を戻せなかった後、帯の「元に戻す」で残りだけを流し、全部戻れば帯が消えて、聞かずに閉じられる",
                [(SyncMissing, ImportSyncOp.Restore), (SyncMissing, Close)],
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
                    sync.Dialog.Restore.Rows.Should().ContainSingle();
                    var scripts = sync.Provider.Executor.Scripts.Count;

                    await h.RestoreAsync(sync.Dialog);

                    sync.Provider.Executor.Scripts.Skip(scripts)
                        .Should()
                        .ContainSingle()
                        .Which.Should()
                        .Contain(UniqueName);
                    sync.Dialog.Restore.HasMissing.Should().BeFalse();
                    h.Dialogs.InformationMessages.Should()
                        .Equal(DbStrings.SchemaSync_RestoreSucceeded);
                    h.Close(sync.Dialog);
                }
            ),
            Row(
                "sync-dialog-next-sync-attaches-missing-and-closes",
                "戻さずに流した次の同期が外れた制約も付けて差分が無くなれば、一覧が空になり、自動で閉じる",
                [(SyncMissing, Apply)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(_ =>
                    {
                        sync.Missing.Clear();
                        sync.TypesApplied = true;
                        return new SchemaSyncResult { Committed = true };
                    });
                    await sync.RunAsync(restore: false);
                    sync.Dialog.Restore.HasMissing.Should().BeTrue();

                    await sync.RunAsync(restore: false);

                    sync.Dialog.Restore.HasMissing.Should().BeFalse();
                    h.Closes(sync.Dialog).Should().Equal(true);
                }
            ),
            Row(
                "sync-dialog-dismissed-constraint-stays-out",
                "一覧から外した制約は、無い間は、知らせにも次の確認にも閉じる前の問いにも出ず、元に戻す文も流れない",
                [(SyncMissing, Dismiss), (SyncMissing, ImportSyncOp.Restore)],
                async h =>
                {
                    var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    sync.Steps.Enqueue(sync.StopsAfterDropping(UniqueName));
                    await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);

                    h.Dismiss(sync.Dialog, ForeignKeyName);

                    sync.Dialog.StatusMessage.Should().Be(DbStrings.SchemaSync_MissingDismissed);

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(UniqueName).And.NotContain(ForeignKeyName);
                    sync.RestoreScripts.Should().ContainSingle();
                    sync.Missing.Should().Equal(ForeignKeyName);
                    h.Close(sync.Dialog);
                }
            ),
            .. new[] { false, true }.Select(bySync =>
                Row(
                    $"sync-dialog-dismissed-constraint-lost-again-is-listed-after-{(bySync ? "sync" : "refresh")}",
                    "一覧から外した制約も、また付いたのを見た後に外れれば、改めて挙げて元に戻せる",
                    [(SyncMissing, Dismiss), (SyncDiff, Fail)],
                    async h =>
                    {
                        var sync = new StoppedSync(h);
                        sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                        await sync.RunAsync(restore: false);
                        h.Dismiss(sync.Dialog, ForeignKeyName);
                        sync.Missing.Clear();

                        if (bySync)
                        {
                            sync.Steps.Enqueue(_ => new SchemaSyncResult { Committed = true });
                            await sync.RunAsync(restore: false);
                        }
                        else
                        {
                            await h.RefreshAsync(sync.Dialog);
                        }

                        sync.Dialog.Restore.HasMissing.Should().BeFalse();
                        sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));

                        await sync.RunAsync(restore: true);

                        sync.OfferedList().Should().Contain(ForeignKeyName);
                        sync.Missing.Should().BeEmpty();
                    }
                )
            ),
            .. Enum.GetValues<RereadAfter>()
                .Select(after =>
                    Row(
                        $"sync-dialog-reread-after-{after.ToString().ToLowerInvariant()}-{(after == RereadAfter.Committed ? "can" : "cannot")}-close",
                        "止まった同期の後と「元に戻す」の読み直しの間は閉じられず、成功した後の取り直しの間は閉じられる",
                        [
                            (SyncBusy, Close),
                            (SyncBusy, ImportSyncOp.Restore),
                            (SyncBusy, Dismiss),
                            (SyncBusy, SaveRestore),
                        ],
                        async h =>
                        {
                            var sync = new StoppedSync(h, foreignKeyInDiagram: false);
                            var vm = sync.Dialog;
                            // 最中に押しても効かないことを見る行を 1 つ残しておく
                            sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                            await sync.RunAsync(restore: false, SchemaDiffKind.DropForeignKey);
                            var row = vm.Restore.Rows.Should().ContainSingle().Subject;
                            var gate = default(TaskCompletionSource<SchemaImportResult>);
                            Task run;

                            if (after == RereadAfter.Restoring)
                            {
                                gate = sync.Provider.Importer.Hold();
                                run = h.RestoreAsync(vm);
                            }
                            else
                            {
                                sync.Steps.Enqueue(script =>
                                {
                                    gate = sync.Provider.Importer.Hold();
                                    return after == RereadAfter.Committed
                                        ? new SchemaSyncResult { Committed = true }
                                        : sync.StopsAfterDropping()(script);
                                });
                                h.SelectAll(vm);
                                h.Dialogs.ConfirmResult = true;
                                sync.Provider.Executor.OnCalled = () =>
                                    h.Dialogs.ConfirmResult = false;
                                run = h.ExecuteAsync(vm);
                                sync.Provider.Executor.OnCalled = null;
                            }

                            run.IsCompleted.Should().BeFalse("場面の前提：取り直しで止まっている");
                            vm.IsExecuting.Should().Be(after != RereadAfter.Committed);
                            vm.CloseCommand.CanExecute(null)
                                .Should()
                                .Be(after == RereadAfter.Committed);

                            if (after != RereadAfter.Committed)
                            {
                                h.Close(vm);
                            }

                            var scripts = sync.Provider.Executor.Calls;
                            await h.RestoreAsync(vm);
                            vm.Restore.DismissCommand.Execute(row);
                            h.SaveRestore(vm, null, isBeforeSync: false).Should().BeNull();
                            h.SaveRestore(vm, null, isBeforeSync: true).Should().BeNull();
                            sync.Provider.Executor.Calls.Should().Be(scripts);
                            vm.Restore.Rows.Should().Equal(row);

                            if (after == RereadAfter.Stopped)
                            {
                                vm.StatusMessage.Should()
                                    .Be(
                                        string.Format(
                                            DbStrings.SchemaSync_CheckingMissing,
                                            "statement 3 failed"
                                        )
                                    );
                            }

                            sync.ReadableAgain();
                            gate!.SetResult(sync.Read());
                            await run.WaitAsync(
                                TimeSpan.FromSeconds(60),
                                TestContext.Current.CancellationToken
                            );
                            vm.CloseCommand.CanExecute(null).Should().BeTrue();
                        }
                    )
                ),
            Row(
                "sync-dialog-stopped-while-changing-shows-new-definition",
                "別の定義へ変える途中で止まった外部キーは、前の定義と、変える先の定義の両方を見せる",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(
                        h,
                        diagramOnDelete: ForeignKeyReferentialAction.NoAction
                    );
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    var note = string.Format(
                        DbStrings.SchemaSync_MissingChangedTo,
                        "FOREIGN KEY (customer_id) → customers (id)"
                    );

                    await sync.RunAsync(restore: false);

                    sync.OfferedList()
                        .Should()
                        .Contain(
                            string.Join(
                                Environment.NewLine,
                                "  • orders.fk_orders_customers",
                                "    FOREIGN KEY (customer_id) → customers (id) ON DELETE CASCADE",
                                "    " + note
                            ),
                            "詳細の欄は折り返さないので、名指しと定義を別の行に書く"
                        );
                    sync.Dialog.Restore.Rows.Should().ContainSingle().Which.Note.Should().Be(note);
                }
            ),
            .. Enum.GetValues<AutoIncrementNotice>()
                .Select(notice =>
                    Row(
                        $"sync-dialog-lost-auto-increment-{notice switch
                        {
                            AutoIncrementNotice.Offer => "in-offer",
                            AutoIncrementNotice.NothingMissing => "without-missing",
                            AutoIncrementNotice.Restored => "after-restore",
                            _ => "not-told-after-commit",
                        }}",
                        "止まった同期が自動採番の指定を取ったままなら、どの知らせでも、戻らない列を名指しする",
                        [(SyncDiff, notice == AutoIncrementNotice.Committed ? Apply : Fail)],
                        async h =>
                        {
                            var sync = new StoppedSync(h) { HasAutoIncrement = true };
                            sync.Steps.Enqueue(script =>
                            {
                                sync.HasAutoIncrement = false;

                                return notice switch
                                {
                                    AutoIncrementNotice.Committed => new SchemaSyncResult
                                    {
                                        Committed = true,
                                    },
                                    AutoIncrementNotice.NothingMissing => sync.StopsAfterDropping()(
                                        script
                                    ),
                                    _ => sync.StopsAfterDropping(ForeignKeyName)(script),
                                };
                            });

                            await sync.RunAsync(restore: notice == AutoIncrementNotice.Restored);

                            var note = string.Format(
                                DbStrings.SchemaSync_AutoIncrementNotRestored,
                                "orders.id"
                            );
                            var told = notice switch
                            {
                                AutoIncrementNotice.Offer => sync.OfferedList(),
                                AutoIncrementNotice.NothingMissing =>
                                    h.Dialogs.ErrorMessages.Single(),
                                _ => h.Dialogs.InformationMessages.Single(),
                            };

                            if (notice == AutoIncrementNotice.Committed)
                            {
                                told.Should().NotContain("orders.id");
                            }
                            else
                            {
                                told.Should().Contain(note);
                            }
                        }
                    )
                ),
            Row(
                "sync-dialog-restore-skips-constraint-that-cannot-be-written",
                "SQL に書けない名前の制約は理由つきで残し、ほかの制約は戻す",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h, uniqueName: "uq_orders\ncode");
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));

                    await sync.RunAsync(restore: true);

                    sync.RestoreScripts.Should()
                        .ContainSingle()
                        .Which.Should()
                        .Contain(ForeignKeyName);
                    var details = h
                        .Dialogs.ErrorDetailsMessages.Should()
                        .ContainSingle()
                        .Subject.Details;
                    details.Should().Contain("UNIQUE (code)").And.NotContain(ForeignKeyName);
                    details.Split('\n').Should().HaveCountGreaterThan(1, "理由の行が続く");
                }
            ),
            Row(
                "sync-dialog-restore-refused-key-and-its-foreign-key-each-have-a-reason",
                "主キーを戻せなければ、それを参照する外部キーも流して断られた理由をそれぞれに添える",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new CompositeKeySync(h);
                    sync.Steps.Enqueue(
                        CompositeKeySync.StopsAfter(() => sync.HasKey = sync.HasForeignKey = false)
                    );
                    sync.Steps.Enqueue(_ => new SchemaSyncResult
                    {
                        Committed = false,
                        Error = "duplicate entry",
                    });
                    sync.Steps.Enqueue(_ => new SchemaSyncResult
                    {
                        Committed = false,
                        Error = "missing index for constraint",
                    });

                    var scripts = await sync.RunAsync(restore: true);

                    scripts.Should().HaveCount(2);
                    scripts[0].Should().Contain("ADD PRIMARY KEY");
                    scripts[1].Should().Contain(CompositeForeignKeyName);
                    h.Dialogs.ErrorDetailsMessages.Should()
                        .ContainSingle()
                        .Which.Details.Should()
                        .ContainAll(
                            "PRIMARY KEY (shop, no)",
                            "duplicate entry",
                            CompositeForeignKeyName,
                            "missing index for constraint"
                        );
                    sync.Dialog.Restore.Rows.Should().HaveCount(2);
                }
            ),
            Row(
                "sync-dialog-restore-arranges-foreign-key-to-key-restored-together",
                "主キーの並びを変えた後の同期も止まったら、一緒に戻す主キーの並びに合わせて外部キーを書く",
                [(SyncDiff, Fail), (SyncMissing, Fail)],
                async h =>
                {
                    var sync = new CompositeKeySync(h);
                    sync.Steps.Enqueue(
                        CompositeKeySync.StopsAfter(() => sync.HasForeignKey = false)
                    );
                    // 図のとおりの並びへ変わった所で、また止まる
                    sync.Steps.Enqueue(
                        CompositeKeySync.StopsAfter(() => sync.KeyOrder = ["no", "shop"])
                    );
                    sync.Steps.Enqueue(CompositeKeySync.StopsAfter(() => sync.HasKey = false));
                    await sync.RunAsync(restore: false);
                    await sync.RunAsync(restore: false);

                    var scripts = await sync.RunAsync(restore: true);

                    scripts.Should().HaveCount(2);
                    scripts[0].Should().Contain("PRIMARY KEY (`no`, `shop`)");
                    scripts[1]
                        .Should()
                        .Contain("FOREIGN KEY (`order_no`, `order_shop`)")
                        .And.Contain("(`no`, `shop`)");
                }
            ),
            Row(
                "sync-dialog-restore-unreadable-keeps-list",
                "戻す途中で切れて DB も読めなければ、一覧を残して知らせ、接続が戻れば「元に戻す」で続けられる",
                [(SyncMissing, ImportSyncOp.Restore)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    sync.Steps.Enqueue(_ =>
                    {
                        sync.Provider.Importer.Fail("network down");
                        throw new InvalidOperationException("connection lost");
                    });
                    await sync.RunAsync(restore: true);
                    h.Dialogs.ErrorMessages.Should()
                        .Equal(
                            string.Format(DbStrings.SchemaSync_StoppedUnreadable, "connection lost")
                        );
                    sync.Dialog.Restore.Rows.Should().HaveCount(2);
                    sync.ReadableAgain();

                    await h.RestoreAsync(sync.Dialog);

                    sync.Missing.Should().BeEmpty();
                    sync.Dialog.Restore.HasMissing.Should().BeFalse();
                }
            ),
            Row(
                "sync-dialog-restore-not-run-after-lost-connection-says-so",
                "戻す途中で実行が例外で抜けたら、流していない制約に、流していないと添える",
                [(SyncMissing, ImportSyncOp.Restore)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    sync.Steps.Enqueue(_ => throw new InvalidOperationException("connection lost"));

                    await sync.RunAsync(restore: true);

                    h.Dialogs.ErrorDetailsMessages.Should()
                        .ContainSingle()
                        .Which.Details.Should()
                        .ContainAll("connection lost", DbStrings.SchemaSync_RestoreNotRun);
                }
            ),
            Row(
                "sync-dialog-unchecked-with-earlier-list-restores-both",
                "前の一覧があるまま次の同期の後に DB を読めなくても、「元に戻す」は読み直してから、両方の同期の制約を戻す",
                [
                    (SyncMissing, Fail),
                    (SyncUnchecked, SaveRestore),
                    (SyncUnchecked, ImportSyncOp.Restore),
                ],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var sync = await UncheckedWithEarlierListAsync(h);
                    h.SaveRestore(
                            sync.Dialog,
                            Path.Combine(folder.Path, "restore.sql"),
                            isBeforeSync: false
                        )!
                        .Value.Body.Should()
                        .Contain(UniqueName)
                        .And.NotContain(ForeignKeyName, "まだ読めていない");
                    sync.ReadableAgain();

                    await h.RestoreAsync(sync.Dialog);

                    sync.Missing.Should().BeEmpty();
                    h.Close(sync.Dialog);
                }
            ),
            Row(
                "sync-dialog-unchecked-with-earlier-list-dismisses-one",
                "DB を読めないまま一覧から外した制約は、読めた後も挙げず、次の同期で外れた制約だけを挙げる",
                [(SyncUnchecked, Dismiss), (SyncUnchecked, Refresh)],
                async h =>
                {
                    var sync = await UncheckedWithEarlierListAsync(h);
                    h.Dismiss(sync.Dialog, UniqueName);
                    sync.ReadableAgain();

                    await h.RefreshAsync(sync.Dialog);

                    sync.Dialog.Restore.Rows.Should()
                        .ContainSingle()
                        .Which.Name.Should()
                        .Be($"orders.{ForeignKeyName}");
                }
            ),
            Row(
                "sync-dialog-missing-list-survives-other-operations",
                "一覧がある間の再計算・選択・同期の SQL の保存は、一覧を変えない",
                [(SyncMissing, Refresh), (SyncMissing, Select), (SyncMissing, Save)],
                async h =>
                {
                    using var folder = new TestTempFolder();
                    var sync = new StoppedSync(h);
                    var vm = sync.Dialog;
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName));
                    await sync.RunAsync(restore: false);
                    var row = vm.Restore.Rows.Should().ContainSingle().Subject;

                    await h.RefreshAsync(vm);
                    h.DeselectAll(vm);
                    h.SelectAll(vm);
                    h.Dialogs.ConfirmResult = true;
                    h.Save(vm, Path.Combine(folder.Path, "sync.sql")).Should().BeTrue();

                    vm.Restore.Rows.Should()
                        .ContainSingle()
                        .Which.Missing.Should()
                        .BeSameAs(row.Missing);
                }
            ),
            Row(
                "sync-dialog-refresh-removes-constraint-attached-elsewhere",
                "画面の外で付いた制約は、再計算すると一覧から消え、まだ無い制約は残る",
                [(SyncMissing, Refresh)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(sync.StopsAfterDropping(ForeignKeyName, UniqueName));
                    await sync.RunAsync(restore: false);
                    sync.Dialog.Restore.Rows.Should().HaveCount(2);

                    sync.Missing.Remove(ForeignKeyName);
                    await h.RefreshAsync(sync.Dialog);

                    sync.Dialog.Restore.Rows.Should()
                        .ContainSingle()
                        .Which.Missing.Constraint.Name.Should()
                        .Be(UniqueName);
                }
            ),
            Row(
                "sync-dialog-committed-then-unreadable-closes-without-asking",
                "同期が成功していれば、その後の取り直しで DB を読めなくても、閉じる前に聞かない",
                [(SyncDiff, Fail), (SyncDiff, Close)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(_ =>
                    {
                        sync.Provider.Importer.Fail("network down");
                        return new SchemaSyncResult { Committed = true };
                    });
                    await sync.RunAsync(restore: false);
                    h.Dialogs.ErrorMessages.Should().ContainSingle();

                    // 聞いたかどうかは、閉じる手の不変条件が見る
                    h.Close(sync.Dialog);
                }
            ),
            Row(
                "sync-dialog-stopped-lists-missing-when-diff-cannot-be-computed",
                "止まった後に DB を読めれば、差分を作れなくても、外れたままの制約を挙げて元に戻せる",
                [(SyncDiff, Fail)],
                async h =>
                {
                    var sync = new StoppedSync(h);
                    sync.Steps.Enqueue(script =>
                    {
                        // 同じ名前の列がある図の差分は断られる
                        sync.Target.Entities[0].Columns.Add(Col("id", "int"));
                        return sync.StopsAfterDropping(ForeignKeyName)(script);
                    });

                    await sync.RunAsync(restore: true);

                    sync.OfferedList().Should().Contain(ForeignKeyName);
                    sync.Dialog.HasDiff.Should().BeFalse("場面の前提：差分を作れない");
                    sync.Missing.Should().BeEmpty();
                    h.Dialogs.InformationMessages.Should()
                        .Equal(DbStrings.SchemaSync_RestoreSucceeded);
                }
            ),
            Row(
                "sync-dialog-sqlite-stopped-unreadable-does-not-claim-missing",
                "巻き戻る SQLite では、止まった後に読めなくても、外れたままの制約があるとは言わず、聞かずに閉じられる",
                [(SyncDiff, Fail), (SyncDiff, Close)],
                async h =>
                {
                    var sync = new StoppedSync(h, new SqliteProvider());
                    sync.Steps.Enqueue(script =>
                    {
                        sync.Provider.Importer.Fail("network down");
                        return sync.StopsAfterDropping()(script);
                    });

                    await sync.RunAsync(restore: true);

                    h.Dialogs.ErrorMessages.Should()
                        .Equal(DbStrings.SchemaSync_ExecuteFailedMessage + "\nstatement 3 failed");
                    h.Close(sync.Dialog);
                }
            ),
        ];

    /// <summary>一意制約が外れたまま次の同期も外部キーを外して止まり、DB をまだ読めない場面を作る</summary>
    private static async Task<StoppedSync> UncheckedWithEarlierListAsync(ImportSyncHarness h)
    {
        var sync = new StoppedSync(h);
        sync.Steps.Enqueue(sync.StopsAfterDropping(UniqueName));
        sync.Steps.Enqueue(script =>
        {
            sync.Provider.Importer.Fail("network down");
            return sync.StopsAfterDropping(ForeignKeyName)(script);
        });
        await sync.RunAsync(restore: false);
        await sync.RunAsync(restore: false);
        sync.Dialog.Restore.Rows.Should()
            .ContainSingle("場面の前提：前の一覧だけが残る")
            .Which.Name.Should()
            .Be($"orders.{UniqueName}");
        return sync;
    }
}
