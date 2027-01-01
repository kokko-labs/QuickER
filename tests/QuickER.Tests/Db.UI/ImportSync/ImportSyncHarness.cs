using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using AwesomeAssertions;
using QuickER.Db.UI;
using QuickER.Db.UI.Resources;
using QuickER.Dialects;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Tests.TestDoubles;

namespace QuickER.Tests.Db.UI.ImportSync;

/// <summary>
/// 取込と同期の表の 1 行の組（記録するダイアログ・ホストの偽物・接続ダイアログと同期のダイアログの提示の偽物・
/// 取込と実行器を偽物にしたプロバイダ・同期のダイアログの VM）と、どの手の後にも掛ける不変条件の見張り
/// </summary>
/// <remarks>
/// <para>
/// 組は記録するダイアログと偽の実行器を必ず渡す（省くと失敗の経路で実の MessageBox が出て止まり、確認を承認した行で実の同期の実行器が
/// 相対パスの shop.db へ走る）。取込（<see cref="RunImportAsync"/>）・同期のコマンド（<see cref="RunSyncCommand"/>）・同期のダイアログの
/// 再計算・実行・選択・閉じる・保存は組の手を通し、組が手の前後を比べる。
/// </para>
/// <para>取込（src/QuickER.Db.UI/DbImportCommandService.cs）の不変条件：</para>
/// <list type="number">
/// <item>取込の接続ダイアログは取込モード・新規作成なし・取込の題名で、初期選択の方言は対象の DBMS をホストで解決したもの（:46-54）。</item>
/// <item>図の置き換えは高々 1 回で、置き換えるのは取込が成功し、確認が要らないか承認され、図を読んだ時点と置き換える時点の世代が同じときだけ。置き換えた図の方言は取込先の方言（:77・:87-103・:108-123）。</item>
/// <item>図を読んだ後に世代が変わり、確認を断らなかったら、置き換えずに取りやめをモーダル（ShowInformation）で 1 件知らせる。変わらなければ取りやめを知らせない（:95-103。src/QuickER.Gui/ViewModels/CLAUDE.md「確認の間に変わった図」）。</item>
/// <item>終端の通知はちょうど 1 件：取り消し・確認を断ったときは 0 件、ほかは成功（ShowInformation か ShowInformationDetails）・取りやめ・失敗（ShowError）のどれか 1 件。成功の通知は置き換えたときだけ、失敗の通知は Db_ImportFailed の文言（:126-142）。警告の整形が例外で抜けるとき（置き換えの後）だけは通知が無い（:135-142）。</item>
/// <item>確認は未保存なら警告つき（ConfirmWarning）・そうでなければ通常（Confirm）で、出すなら 1 回だけ。詳細つきの確認は使わない（:151-194・src/QuickER.Gui.Abstractions/DialogServiceExtensions.cs:19-27）。</item>
/// </list>
/// <para>同期のコマンド（src/QuickER.Db.UI/DbSyncCommandService.cs）の不変条件：</para>
/// <list type="number" start="6">
/// <item>同期の接続ダイアログは同期モード・新規作成あり・同期の題名で、固定する方言は対象の DBMS をホストで解決したもの（:49-59）。ダイアログは何も出さない。</item>
/// <item>接続を取り消したら同期のダイアログを開かず、確定したら 1 回だけ、確定した方言・接続設定と、接続の確定の後に読んだ図（:68）で開く。</item>
/// </list>
/// <para>同期のダイアログ（src/QuickER.Db.UI/SchemaSyncDialogViewModel.cs）の不変条件：</para>
/// <list type="number" start="8">
/// <item>実行中（IsExecuting）は閉じられず、再計算・実行の最中（IsBusy）は再計算・実行・全選択・全解除・保存・制約を元に戻す・一覧から外すができない（CanOperate・CanSaveScript・CanClose・ConstraintRestoreViewModel）。行の終わりにはどちらも解けている。</item>
/// <item>実行の結果のモーダル（ShowError / ShowErrorDetails / ShowInformation）は実行器を待ち終えた後（IsExecuting が解けた後）に出す（ExecuteAsync）。</item>
/// <item>スクリプトが空か実行の最中なら、確認も実行器も呼ばない（ExecuteAsync）。確認は警告つき（詳細つきを含む）だけで 1 回、断ったら実行器を呼ばない（ConfirmExecution）。</item>
/// <item>実行器を呼んだら、コミットは ShowInformation 1 件で知らせ（止まったときは不変条件 23）、どの結果でも差分を取り直す。自動で閉じるのはコミットし、取り直しが成功し、差分も外れたままの制約も 0 件のときだけ。コミットの後の取り直しが失敗したら閉じずに ShowError をもう 1 件出す（成功のモーダルの後に黙って閉じない）。失敗・例外の後の取り直しの失敗はステータス行だけ（失敗のモーダルは出した後で、閉じないので理由が残る）（ExecuteAsync）。</item>
/// <item>取り直しが失敗したら、差分・スクリプトを残さない（差分 0 件・HasDiff 偽・スクリプト空。RefreshCoreAsync・ClearDiffState）。</item>
/// <item>閉じるのは実行中でなく、聞いたなら承知したときだけで、閉じるときは CloseAction(true)（Close・ConfirmClose）。</item>
/// <item>再計算・実行の最中（IsBusy）に始めた再計算は、取込を呼ばない（再計算中の実行・実行中の再計算を作らない。RefreshAsync）。</item>
/// <item>保存は、どの結果でも実行器と取込を呼ばず、差分の項目を変えず、ダイアログを閉じない。スクリプトが空か最中なら、確認も保存先の選択も書き込みもしない（SaveScript）。</item>
/// <item>保存の確認は、作り直す表・破壊的変更・計画の警告・外す制約のどれかがあるときだけ警告つき（詳細があれば詳細つき）で 1 回出し、断ったら保存先を選ばせない。確認の詳細に出した項目と段落は、ファイルの先頭のコメントにもそろっている（ConfirmSave・BuildEnglishDetails）。</item>
/// <item>保存したファイルは BOM 付き UTF-8 で、最初の空行より前はどの行も <c>--</c> で始まり、後ろは、接続を整える文（MySQL だけの <c>SET NAMES</c>。画面のスクリプトには入らない）を除いて、保存を始めた時点のスクリプトと 1 字も違わない（src/QuickER.Provider/SyncScriptFile.cs）。</item>
/// <item>保存の終端の通知は、書けたら ShowInformation 1 件・書けなければ ShowError 1 件・断るか取り消したら 0 件。書けなかったとき・断ったとき・取り消したときは、選んだ場所のファイルが元のまま（SaveScript）。</item>
/// <item>取り直した直後の選択は、既定の選択から、利用者がこのダイアログで外した変更（全解除を含む）を引いたものと同じ。入れ直した変更は外したと数えず、既定で外れている変更を利用者が入れても引き継がない（RefreshCoreAsync）。</item>
/// <item>スクリプトに破壊的な変更が残る実行・保存の確認は、作り直す表の有無に依らず要約でそう知らせ、消える表・列を詳細で名指しする。残らなければ知らせない（ConfirmExecution・ConfirmSave）。</item>
/// </list>
/// <para>取込と同期の両方の不変条件：</para>
/// <list type="number" start="21">
/// <item>データベースにだけある物の一覧を図へ渡すのは、取込では図の置き換えと一緒に（読めなかったら null）、同期では実行がコミットし、取り直しが成功して一覧を読めたときだけちょうど 1 回で、閉じるより前。渡す Id は、置き換える図・同期の目標のテーブルの Id だけ（DbImportCommandService・PassDatabaseObjects）。</item>
/// <item>図のスキーマの名前は、取込では図を読んだときの値のまま取込の引数と置き換える図へ、同期では目標の図と一緒に同期のダイアログへ渡し、同期のダイアログの取込も同じ値を受ける（DbImportCommandService・DbSyncCommandService・RefreshCoreAsync）。</item>
/// </list>
/// <para>止まった同期の後（src/QuickER.Db.UI/ConstraintRestoreViewModel.cs）の不変条件：</para>
/// <list type="number" start="23">
/// <item>止まった同期の知らせは、DB を読み直した後の 1 件だけ（外れたままの制約があれば「元に戻すか」の問い・無いか読めなければ ShowError）。問いに承知したときだけ、戻した結果がもう 1 件続く（HandleStoppedAsync・RestoreAllAsync）。</item>
/// <item>外れたままの制約が残っているか、止まった後に DB をまだ読めていない間は、閉じる前に警告つきの確認をちょうど 1 回出す。どちらでもなければ聞かない。残っている間は、次の実行の確認の詳細にも、止まる変更の次（無ければ先頭）に一覧を出す（ConfirmClose・DescribeForNextSync）。</item>
/// <item>利用者が一覧から外した制約を付ける文は、また一覧に出るまで「元に戻す」で流さない（Dismiss）。</item>
/// <item>実行器を呼ぶのは、実行の確認か「元に戻す」に承知した後だけ。元に戻す・一覧から外す・戻す SQL の保存は、ダイアログを閉じない。</item>
/// </list>
/// <para>選択の連動（同期のダイアログ）の不変条件：</para>
/// <list type="number" start="27">
/// <item>利用者が項目 1 つの選択を変えた手（<see cref="Choose"/>）で画面がほかの項目を自動で選ぶのは、その項目が待つ相手の変更（<see cref="AwaitedBy"/>）が全部選ばれているときだけで、利用者が外した項目は選ばず、ほかの項目を自動で外さない。</item>
/// <item>DB が必ず断ると行が宣言した変更（<see cref="RefusedByDatabase"/>）を選んだままの実行・保存の確認は、要約の先頭で件数を、詳細の先頭（スキーマの行の次）で変更の全部を知らせる。無ければどちらにも出さない。知らせても、承知した実行・保存は止めない（WithStopsSummary・BuildConfirmDetails）。</item>
/// <item>DDL を文ごとに確定する方言（MySQL・Oracle）で「戻す SQL を保存」が押せるときは、実行・保存の確認の詳細のいちばん後ろで、外す制約を知らせる。押せないときと、DDL をトランザクションで流す方言では知らせない。保存したファイルの先頭のコメントも、同じ制約を同じ順で知らせる（BuildConfirmDetails・ConstraintText.DetachedList）。</item>
/// <item>データベースにだけある物の一覧（取込の結果の DatabaseObjects）は画面に出すためだけのもので、読めなかった・無い・在るのどれでも、差分・初めの選択・スクリプト・保存の確認の文（警告・止まる変更・外す制約を含む）・ステータス行が同じ（ComputeDiff・TryUpdatePreview・ConfirmSave）。</item>
/// <item>変えるテーブルの、図に入らない設定の一覧（読めなければその知らせ）は、実行の確認の詳細のいちばん後ろだけに付き、要約と、その前の知らせを 1 字も変えない。計画が DB に在るテーブルを変えなければ付けない。止まった同期の知らせに付くのは、実行器が断り、DB を読み直せたときだけ（ConfirmExecution・HandleStoppedAsync・TableObjectsText）。</item>
/// </list>
/// 8・9 は VM の変更通知とモーダルの直前でも見張り、ほかは手の後と行の終わりに見る。
/// </remarks>
internal sealed partial class ImportSyncHarness
{
    private readonly object _lock = new();
    private readonly List<string> _violations = [];
    private readonly List<SchemaSyncDialogViewModel> _syncVms = [];
    private readonly Dictionary<SchemaSyncDialogViewModel, ImportSyncProvider> _providers = [];
    private readonly Dictionary<SchemaSyncDialogViewModel, List<bool>> _closes = [];
    private readonly Dictionary<
        SchemaSyncDialogViewModel,
        List<IReadOnlyDictionary<Guid, TableDatabaseObjects>>
    > _databaseObjects = [];
    private readonly List<Task> _running = [];

    /// <summary>止まった同期の後に、DB をまだ読み直せていないダイアログ</summary>
    private readonly HashSet<SchemaSyncDialogViewModel> _unchecked = [];

    /// <summary>実行の確認か「元に戻す」に承知した後に、実行器を呼んだ回数</summary>
    private readonly Dictionary<SchemaSyncDialogViewModel, int> _allowedExecutorCalls = [];

    /// <summary>利用者が一覧から外した制約の名前</summary>
    private readonly Dictionary<SchemaSyncDialogViewModel, HashSet<string>> _dismissed = [];

    /// <summary>組を作る（モーダルの直前に不変条件 9 を見張る）</summary>
    public ImportSyncHarness()
    {
        Dialogs.OnBeforeShow = () =>
        {
            foreach (var vm in Snapshot())
            {
                if (vm.IsExecuting)
                {
                    Violate("不変条件 9：実行器を待っている間に結果のモーダルを出した");
                }
            }
        };
    }

    /// <summary>記録するダイアログ</summary>
    public StubDialogService Dialogs { get; } = new();

    /// <summary>保存先を選ぶダイアログの偽物（既定は取り消し。答えは <see cref="Save"/> が置く）</summary>
    public RecordingFileDialogService Files { get; } = new();

    // ---------------- 取込と同期のコマンド ----------------

    /// <summary>ホストの偽物を作る（図・未保存・対象の DBMS）</summary>
    public static ImportSyncHost Host(
        ErDiagram? diagram = null,
        bool dirty = false,
        string target = "sqlserver"
    ) =>
        new()
        {
            Diagram = diagram ?? new ErDiagram(),
            Dirty = dirty,
            Target = target,
        };

    /// <summary>接続ダイアログの提示の偽物を作る（答えは null＝取り消し）</summary>
    public static ImportSyncConnectionPresenter Presenter(ImportSyncHost host) => new(host);

    /// <summary>取込のプロバイダ（取込先の方言の名前は <see cref="ImportSyncProvider.ImportOnlyName"/>）を作る</summary>
    public static ImportSyncProvider ImportProvider(
        IReadOnlyList<Entity> entities,
        IReadOnlyList<SchemaImportWarning>? warnings = null
    ) =>
        new(
            new ImportOnlyDialect(),
            new ImportSyncImporter(
                new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                    Entities = entities,
                    Warnings = warnings ?? [],
                }
            ),
            new ImportSyncExecutor()
        );

    /// <summary>取込のコマンドを流し、不変条件 1〜5 を見る（警告の整形などで抜けた例外を返す）</summary>
    public async Task<Exception?> RunImportAsync(
        ImportSyncHost host,
        ImportSyncConnectionPresenter presenter
    )
    {
        var before = Counts();
        var confirmAnswer = Dialogs.ConfirmResult;
        var reads = host.Reads.Count;
        var replaced = host.Replaced.Count;
        var calls = presenter.Calls.Count;
        Exception? thrown = null;

        try
        {
            await new DbImportCommandService(host, Dialogs, presenter).RunAsync();
        }
        catch (Exception ex)
        {
            thrown = ex;
        }

        var after = Counts();

        // 不変条件 1
        if (presenter.Calls.Count != calls + 1)
        {
            Violate("不変条件 1：取込が接続ダイアログをちょうど 1 回開かなかった");
        }
        else
        {
            var call = presenter.Calls[^1];
            var expectedFixed = host.Registry.TryGet(host.Target, out var resolved)
                ? resolved
                : null;

            if (
                call.Mode != DbConnectionDialogMode.Import
                || call.AllowSqliteFileCreation
                || call.Title != Strings.Db_ImportTitle
                || !ReferenceEquals(call.FixedProvider, expectedFixed)
            )
            {
                Violate("不変条件 1：取込の接続ダイアログの開き方が違う");
            }
        }

        var picked = presenter.Result;
        var confirms = (after.Confirm - before.Confirm) + (after.Warning - before.Warning);
        var declined = confirms > 0 && !confirmAnswer;
        var replacedNow = host.Replaced.Skip(replaced).ToList();
        // 接続を確定すると、図のスキーマの名前を知るために取込の前に 1 回読み、取込の後にマージの相手として読み直す
        var beforeImport = host.Reads.Skip(reads).Take(1).ToList();
        var read = host.Reads.Skip(reads + 1).ToList();
        var abandon = Dialogs
            .InformationMessages.Skip(before.Information)
            .Count(message => message == Strings.Db_ImportDiagramChangedDuringConfirm);
        var notifications =
            (after.Information - before.Information)
            + (after.InformationDetails - before.InformationDetails)
            + (after.Error - before.Error);

        // 不変条件 22
        if (picked?.Provider is ImportSyncProvider { Importer.Calls: > 0 } asked)
        {
            var tableSchema = beforeImport[0].Diagram.TableSchema;

            if (
                asked.Importer.LastTableSchema != tableSchema
                || replacedNow.Any(item => item.Diagram.TableSchema != tableSchema)
            )
            {
                Violate("不変条件 22：取込か置き換えた図のスキーマの名前が、図の値と違う");
            }

            // 読んでいる間に図の値が変わったら、前のスキーマから読んだ結果を当てずに知らせる
            var changedWhileReading = read.Count > 0 && read[0].Diagram.TableSchema != tableSchema;
            var toldChanged = Dialogs
                .InformationMessages.Skip(before.Information)
                .Contains(Strings.Db_ImportTableSchemaChanged);

            if (
                changedWhileReading != toldChanged
                || (changedWhileReading && (replacedNow.Count != 0 || confirms != 0))
            )
            {
                Violate(
                    "不変条件 22：読んでいる間にスキーマの名前が変わったのに、取りやめなかったか知らせなかった"
                );
            }
        }

        // 不変条件 5
        if (after.WarningDetails != before.WarningDetails || confirms > 1)
        {
            Violate("不変条件 5：取込の確認が詳細つきか、2 回以上出た");
        }

        if (confirms == 1 && (after.Warning > before.Warning) != host.Dirty)
        {
            Violate("不変条件 5：取込の確認の水準が未保存の有無と食い違う");
        }

        // 不変条件 2
        if (replacedNow.Count > 1)
        {
            Violate("不変条件 2：図を 2 回以上置き換えた");
        }

        if (replacedNow.Count == 1)
        {
            var (diagram, revision) = replacedNow[0];

            if (picked is null || declined || after.Error != before.Error)
            {
                Violate("不変条件 2：取り消し・断った確認・失敗のあとで図を置き換えた");
            }

            if (read.Count != 1 || read[0].Revision != revision)
            {
                Violate("不変条件 2：図を読んだ時点と置き換えた時点の世代が違うのに置き換えた");
            }

            if (picked is not null && diagram.TargetDbms != picked.Provider.Name)
            {
                Violate("不変条件 2：置き換えた図の方言が取込先の方言でない");
            }

            // 不変条件 21
            var objects = host.ReplacedObjects[^1];
            var imported = (picked?.Provider as ImportSyncProvider)?.Importer.LastResult;

            if ((objects is null) != (imported?.DatabaseObjects is null))
            {
                Violate(
                    "不変条件 21：置き換えと一緒に渡した物の一覧の有無が、読めたかどうかと食い違う"
                );
            }

            CheckObjectIds(objects, diagram.Entities, "取込");
        }

        // 不変条件 3
        var revisionMoved = read.Count == 1 && read[0].Revision != host.Revision;

        if (revisionMoved && !declined && after.Error == before.Error)
        {
            if (abandon != 1 || replacedNow.Count != 0)
            {
                Violate(
                    "不変条件 3：確認の間に図が変わったのに、取りやめずに置き換えたか知らせなかった"
                );
            }
        }
        else if (abandon != 0)
        {
            Violate("不変条件 3：図が変わっていないのに取りやめを知らせた");
        }

        // 不変条件 4
        if (thrown is not null)
        {
            if (replacedNow.Count != 1 || notifications != 0)
            {
                Violate("不変条件 4：置き換えの前に例外で抜けたか、例外のときに通知を出した");
            }
        }
        else if (picked is null || declined)
        {
            if (notifications != 0)
            {
                Violate("不変条件 4：取り消し・断った確認のあとで通知を出した");
            }
        }
        else if (notifications != 1)
        {
            Violate($"不変条件 4：終端の通知が {notifications} 件（ちょうど 1 件のはず）");
        }
        else
        {
            var succeeded =
                after.InformationDetails > before.InformationDetails
                || Dialogs
                    .InformationMessages.Skip(before.Information)
                    .Any(message =>
                        message.StartsWith(Strings.Db_ImportCompleted, StringComparison.Ordinal)
                    );

            if (succeeded != (replacedNow.Count == 1))
            {
                Violate("不変条件 4：成功の通知と図の置き換えが食い違う");
            }

            var prefix = Strings.Db_ImportFailed.Split("{0}")[0];

            if (
                Dialogs
                    .ErrorMessages.Skip(before.Error)
                    .Any(message => !message.StartsWith(prefix, StringComparison.Ordinal))
            )
            {
                Violate("不変条件 4：取込の失敗の通知が Db_ImportFailed の文言でない");
            }
        }

        return thrown;
    }

    /// <summary>同期のダイアログの提示の偽物を作る</summary>
    public static ImportSyncSchemaSyncPresenter SyncPresenter() => new();

    /// <summary>同期のコマンドを作る</summary>
    public static DbSyncCommandService SyncCommand(
        ImportSyncHost host,
        ImportSyncConnectionPresenter presenter,
        ImportSyncSchemaSyncPresenter sync
    ) => new(host, presenter, sync);

    /// <summary>同期のコマンドを流し、不変条件 6・7 を見る</summary>
    public void RunSyncCommand(
        ImportSyncHost host,
        ImportSyncConnectionPresenter presenter,
        ImportSyncSchemaSyncPresenter sync
    )
    {
        var before = Counts();
        var calls = presenter.Calls.Count;
        var shown = sync.Calls.Count;
        var reads = host.Reads.Count;

        SyncCommand(host, presenter, sync).Run();

        // 不変条件 6
        if (presenter.Calls.Count != calls + 1)
        {
            Violate("不変条件 6：同期が接続ダイアログをちょうど 1 回開かなかった");
            return;
        }

        var call = presenter.Calls[^1];
        var expectedFixed = host.Registry.TryGet(host.Target, out var resolved) ? resolved : null;

        if (
            call.Mode != DbConnectionDialogMode.Sync
            || !call.AllowSqliteFileCreation
            || call.Title != Strings.Db_SyncTitle
            || !ReferenceEquals(call.FixedProvider, expectedFixed)
        )
        {
            Violate("不変条件 6：同期の接続ダイアログの開き方が違う");
        }

        if (!Counts().Equals(before))
        {
            Violate("不変条件 6：同期のコマンドがダイアログを出した");
        }

        // 不変条件 7
        var picked = presenter.Result;

        if (picked is null)
        {
            if (sync.Calls.Count != shown)
            {
                Violate("不変条件 7：接続を取り消したのに同期のダイアログを開いた");
            }

            return;
        }

        var read = host.Reads.Skip(reads).ToList();

        if (sync.Calls.Count != shown + 1 || read.Count != 1)
        {
            Violate("不変条件 7：確定したのに同期のダイアログを 1 回だけ開かなかった");
            return;
        }

        var (provider, settings, tableSchema, entities, relationships) = sync.Calls[^1];

        if (
            !ReferenceEquals(provider, picked.Provider)
            || !ReferenceEquals(settings, picked.Settings)
            || !ReferenceEquals(entities, read[0].Diagram.Entities)
            || !ReferenceEquals(relationships, read[0].Diagram.Relationships)
            || read[0].Sequence < call.ReturnedAt
        )
        {
            Violate(
                "不変条件 7：同期のダイアログへ渡したものが、確定した接続と確定の後に読んだ図でない"
            );
        }

        // 不変条件 22
        if (tableSchema != read[0].Diagram.TableSchema)
        {
            Violate("不変条件 22：同期のダイアログへ渡したスキーマの名前が、図の値と違う");
        }
    }

    // ---------------- 同期のダイアログ ----------------

    /// <summary>同期のプロバイダ（本物の方言の組み立て・宣言に、偽の取込と偽の実行器）を作る</summary>
    public static ImportSyncProvider SyncProvider(
        IDatabaseProvider dialect,
        SchemaImportResult? live = null
    ) =>
        new(
            dialect,
            new ImportSyncImporter(
                live
                    ?? new SchemaImportResult
                    {
                        PrimaryKeyNames = [],
                        AutoIncrementColumns = [],
                        DatabaseObjects = [],
                    }
            ),
            new ImportSyncExecutor()
        );

    /// <summary>同期のダイアログの VM を作る（閉じた記録と不変条件 8 の見張りを付ける）</summary>
    public SchemaSyncDialogViewModel CreateSync(
        ImportSyncProvider provider,
        DbConnectionSettings? settings = null,
        IReadOnlyList<Entity>? target = null,
        IReadOnlyList<Relationship>? relationships = null,
        string? tableSchema = null
    )
    {
        var closes = new List<bool>();
        var received = new List<IReadOnlyDictionary<Guid, TableDatabaseObjects>>();
        var vm = new SchemaSyncDialogViewModel(
            provider,
            settings ?? new DbConnectionSettings(),
            tableSchema,
            target ?? [],
            relationships ?? [],
            objects =>
            {
                if (closes.Count != 0)
                {
                    Violate("不変条件 21：同期のダイアログを閉じた後に物の一覧を渡した");
                }

                CheckObjectIds(objects, target ?? [], "同期");
                received.Add(objects);
            },
            Dialogs,
            Files
        );
        vm.CloseAction = closes.Add;

        lock (_lock)
        {
            _syncVms.Add(vm);
            _providers[vm] = provider;
            _closes[vm] = closes;
            _databaseObjects[vm] = received;
            _inputs[vm] = (
                settings ?? new DbConnectionSettings(),
                target ?? [],
                relationships ?? [],
                tableSchema
            );
        }

        WatchSelection(vm);
        vm.PropertyChanged += (_, e) => OnSyncPropertyChanged(vm, e);
        return vm;
    }

    /// <summary>同期のダイアログが閉じた記録</summary>
    public IReadOnlyList<bool> Closes(SchemaSyncDialogViewModel vm) => _closes[vm];

    /// <summary>同期のダイアログが図へ渡した、データベースにだけある物の一覧</summary>
    public IReadOnlyList<IReadOnlyDictionary<Guid, TableDatabaseObjects>> DatabaseObjects(
        SchemaSyncDialogViewModel vm
    ) => _databaseObjects[vm];

    /// <summary>差分を再計算する（止めた取込なら実行中のまま返る。不変条件 12 を終わった後に見る）</summary>
    public Task RefreshAsync(SchemaSyncDialogViewModel vm) => Track(RefreshCoreAsync(vm));

    /// <summary>選択中の差分を実行する（止めた実行器なら実行中のまま返る。不変条件 10〜12 を終わった後に見る）</summary>
    public Task ExecuteAsync(SchemaSyncDialogViewModel vm) => Track(ExecuteCoreAsync(vm));

    /// <summary>全選択</summary>
    public void SelectAll(SchemaSyncDialogViewModel vm)
    {
        vm.SelectAllCommand.Execute(null);
        CheckOperable(vm, "全選択");
        CheckObjectsIgnored(vm, "全選択");
    }

    /// <summary>全解除</summary>
    public void DeselectAll(SchemaSyncDialogViewModel vm)
    {
        vm.DeselectAllCommand.Execute(null);
        MarkWaitingDeselected(vm);
        CheckOperable(vm, "全解除");
        CheckObjectsIgnored(vm, "全解除");
    }

    /// <summary>閉じるのコマンドを実行する（不変条件 13・24）</summary>
    public void Close(SchemaSyncDialogViewModel vm)
    {
        var executing = vm.IsExecuting;
        var closes = _closes[vm].Count;
        var before = Counts();
        var asks = !executing && (vm.Restore.HasMissing || _unchecked.Contains(vm));
        var answer = Dialogs.ConfirmResult;
        vm.CloseCommand.Execute(null);
        var closed = _closes[vm].Skip(closes).ToList();

        if (Counts() != before with { Warning = before.Warning + (asks ? 1 : 0) })
        {
            Violate(
                "不変条件 24：閉じる前に聞いたかどうかが、外れたままの制約の一覧か控えの有無と食い違う"
            );
        }

        if (executing || (asks && !answer) ? closed.Count != 0 : !closed.SequenceEqual([true]))
        {
            Violate("不変条件 13：閉じるの結果が、実行中かどうかか確認の答えと食い違う");
        }
    }

    /// <summary>保存先に <paramref name="path"/> を選んでスクリプトを保存し、不変条件 15〜18 を見る</summary>
    /// <param name="vm">同期のダイアログの VM</param>
    /// <param name="path">選ぶ保存先（null＝保存先の選択を取り消す）</param>
    /// <returns>保存できたか（完了を知らせたか）</returns>
    public bool Save(SchemaSyncDialogViewModel vm, string? path)
    {
        var provider = _providers[vm];
        var before = Counts();
        var calls = (provider.Executor.Calls, provider.Importer.Calls, _closes[vm].Count);
        var items = vm.DiffItems.ToList();
        var script = vm.ScriptPreview;
        var blocked = vm.IsBusy || string.IsNullOrWhiteSpace(script);
        var picks = Files.SaveDialogCallCount;
        var bytes = ReadOrNull(path);
        var destructive = DestructiveInScript(vm);
        var refused = RefusedInScript(vm);
        var detaches = Detaches(vm);
        var confirmAnswer = Dialogs.ConfirmResult;
        Files.SaveResult = path is null ? null : new FileDialogResult(path, 1);

        vm.SaveScriptCommand.Execute(null);

        var after = Counts();
        var warnings = after.Warning - before.Warning;
        var warningDetails = after.WarningDetails - before.WarningDetails;
        var picked = Files.SaveDialogCallCount - picks;
        var saved = after.Information - before.Information;
        var errors = after.Error - before.Error;

        // 不変条件 15
        if (
            calls != (provider.Executor.Calls, provider.Importer.Calls, _closes[vm].Count)
            || !items.SequenceEqual(vm.DiffItems)
        )
        {
            Violate("不変条件 15：保存が実行器か取込を呼んだか、差分を変えたか、閉じた");
        }

        if (blocked && (!after.Equals(before) || picked != 0 || !Same(bytes, ReadOrNull(path))))
        {
            Violate("不変条件 15：スクリプトが空か最中なのに、保存の手が進んだ");
        }

        // 不変条件 16
        if (after.Confirm != before.Confirm || warnings + warningDetails > 1)
        {
            Violate("不変条件 16：保存の確認が警告つきでないか、2 回以上出た");
        }

        var declined = warnings + warningDetails == 1 && !confirmAnswer;

        if (picked != (blocked || declined ? 0 : 1))
        {
            Violate("不変条件 16：保存先を選ばせた回数が、確認の答えと食い違う");
        }

        // 不変条件 20
        if (warnings + warningDetails == 1)
        {
            CheckDestructiveNotice(
                destructive,
                warningDetails == 1
                    ? Dialogs.WarningConfirmDetailsMessages[^1].Message
                    : Dialogs.WarningConfirmMessages[^1],
                warningDetails == 1
                    ? Dialogs.WarningConfirmDetailsMessages[^1].Details
                    : string.Empty,
                "保存"
            );
            CheckStopsNotice(
                refused,
                warningDetails == 1
                    ? Dialogs.WarningConfirmDetailsMessages[^1].Message
                    : Dialogs.WarningConfirmMessages[^1],
                warningDetails == 1
                    ? Dialogs.WarningConfirmDetailsMessages[^1].Details
                    : string.Empty,
                "保存"
            );
            CheckDetachedNotice(
                detaches,
                warningDetails == 1
                    ? Dialogs.WarningConfirmDetailsMessages[^1].Details
                    : string.Empty,
                Strings.SchemaSync_DetachedBySavedSql,
                "保存"
            );
        }
        else if (!blocked && detaches)
        {
            Violate("不変条件 29：制約をいったん外す保存で、確認を出さなかった");
        }
        else if (!blocked && destructive.Count > 0)
        {
            Violate("不変条件 20：破壊的な変更が残る保存で、確認を出さなかった");
        }
        else if (!blocked && refused.Count > 0)
        {
            Violate("不変条件 28：止まる変更が残る保存で、確認を出さなかった");
        }

        // 不変条件 18
        var attempted = picked == 1 && path is not null;

        if (
            saved + errors != (attempted ? 1 : 0)
            || after.InformationDetails != before.InformationDetails
        )
        {
            Violate("不変条件 18：保存の終端の通知が、書いたかどうかと食い違う");
        }

        if (saved == 0)
        {
            if (!Same(bytes, ReadOrNull(path)))
            {
                Violate("不変条件 18：保存しなかったのに、選んだ場所のファイルが変わった");
            }

            return false;
        }

        var details =
            warningDetails == 1 ? Dialogs.WarningConfirmDetailsMessages[^1].Details : string.Empty;
        CheckSavedFile(
            ReadOrNull(path)!,
            script,
            SavedSetup(provider.Name),
            warnings + warningDetails == 1,
            details
        );
        return true;
    }

    /// <summary>保存したファイルだけに、スクリプトの前に 1 回入る文（後ろの空行まで。MySQL のほかは無い）</summary>
    private static string SavedSetup(string dialect) =>
        dialect == DialectNames.MySql ? "SET NAMES utf8mb4;\r\n\r\n" : string.Empty;

    /// <summary>不変条件 16・17（保存したファイルの先頭のコメントと本文）</summary>
    private void CheckSavedFile(
        byte[] file,
        string script,
        string setup,
        bool confirmed,
        string details
    )
    {
        if (script.Contains("SET NAMES", StringComparison.OrdinalIgnoreCase))
        {
            Violate("不変条件 17：画面のスクリプトに、保存したファイルだけの文が入っている");
        }

        var preamble = Encoding.UTF8.GetPreamble();

        if (!file.AsSpan().StartsWith(preamble))
        {
            Violate("不変条件 17：保存したファイルに BOM が無い");
            return;
        }

        var text = Encoding.UTF8.GetString(file, preamble.Length, file.Length - preamble.Length);
        var boundary = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        if (boundary < 0 || text[(boundary + 4)..] != setup + script)
        {
            Violate(
                "不変条件 17：先頭のコメントを除いた本文が、保存を始めた時点のスクリプトと違う"
            );
            return;
        }

        var header = text[..boundary].Split("\r\n");

        if (header.Any(line => !line.StartsWith("--", StringComparison.Ordinal)))
        {
            Violate("不変条件 17：先頭のコメントに -- で始まらない行がある");
        }

        // 先頭のコメントは空のコメント行で段落に分かれる。3 つめからが破壊的変更の知らせと警告
        var notices = Paragraphs(header.Select(line => line.Length > 3 ? line[3..] : string.Empty))
            .Skip(2)
            .ToList();
        var destructive = notices.RemoveAll(paragraph =>
            paragraph[0].StartsWith("This script contains destructive", StringComparison.Ordinal)
        );
        var shown = Paragraphs(details.ReplaceLineEndings("\n").Split('\n'));
        const string SchemaPrefix = "-- Compared with schema: ";

        // 図のスキーマの名前は警告ではないので、確認の詳細の先頭の 1 行を外してから警告どうしを比べる
        if (
            header.FirstOrDefault(line =>
                line.StartsWith(SchemaPrefix, StringComparison.Ordinal)
            ) is
            { } schemaLine
        )
        {
            var expected = string.Format(
                Strings.Db_TableSchemaLine,
                schemaLine[SchemaPrefix.Length..]
            );

            if (confirmed && (shown.Count == 0 || !shown[0].SequenceEqual([expected])))
            {
                Violate("不変条件 16：ファイルに書いたスキーマの名前が、確認の詳細の先頭に無い");
            }
            else if (confirmed)
            {
                shown.RemoveAt(0);
            }
        }

        if (confirmed != (destructive + notices.Count > 0))
        {
            Violate("不変条件 16：確認を出したかどうかが、ファイルに書いた警告の有無と食い違う");
        }

        // 止まる変更は差分一覧と同じ文（画面の言語）で名指しするので、ファイルの英語の段落とは行の数だけを比べる
        var shownStops = TakeStops(shown, Strings.SchemaSync_StopsHeader);
        var savedStops = TakeStops(
            notices,
            Strings.ResourceManager.GetString(
                nameof(Strings.SchemaSync_StopsHeader),
                CultureInfo.InvariantCulture
            )!
        );

        var shownDetached = TakeDetached(shown, Strings.SchemaSync_DetachedBySavedSql);
        var savedDetached = TakeDetached(
            notices,
            Strings.ResourceManager.GetString(
                nameof(Strings.SchemaSync_DetachedBySavedSql),
                CultureInfo.InvariantCulture
            )!
        );

        // 付け直さない制約の添え書きは表示言語に従うので、名指しと定義だけを比べる
        if (!DetachedNames(shownDetached).SequenceEqual(DetachedNames(savedDetached)))
        {
            Violate("不変条件 29：確認の詳細に出した外す制約と、ファイルに書いたものが食い違う");
        }

        if (shownStops?.Count != savedStops?.Count)
        {
            Violate("不変条件 16：確認の詳細に出した止まる変更と、ファイルに書いたものが食い違う");
        }

        if (
            notices.Count != shown.Count
            || !Bullets(notices).SequenceEqual(Bullets(shown), StringComparer.Ordinal)
        )
        {
            Violate("不変条件 16：確認の詳細に出した警告と、ファイルに書いた警告が食い違う");
        }
    }

    /// <summary>止まる変更の段落を並びから取り出す（無ければ <c>null</c>）</summary>
    private static List<string>? TakeStops(List<List<string>> paragraphs, string header)
    {
        var stops = paragraphs.Find(paragraph => paragraph[0] == header);

        if (stops is not null)
        {
            paragraphs.Remove(stops);
        }

        return stops;
    }

    /// <summary>空行で分けた段落</summary>
    private static List<List<string>> Paragraphs(IEnumerable<string> lines)
    {
        var paragraphs = new List<List<string>>();
        var open = false;

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                open = false;
                continue;
            }

            if (!open)
            {
                paragraphs.Add([]);
                open = true;
            }

            paragraphs[^1].Add(line);
        }

        return paragraphs;
    }

    /// <summary>箇条書きの行（表や制約の名前だけなので、表示言語に依らず同じ）</summary>
    private static IEnumerable<string> Bullets(IEnumerable<List<string>> paragraphs) =>
        paragraphs
            .SelectMany(paragraph => paragraph)
            .Where(line => line.TrimStart().StartsWith('•'));

    private static byte[]? ReadOrNull(string? path) =>
        path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;

    private static bool Same(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    /// <summary>行の本体の後に、止めた取込・実行器を開け、実行中が解けることと見張った不変条件を表明する</summary>
    public async Task FinishAsync()
    {
        List<SchemaSyncDialogViewModel> vms = Snapshot();

        foreach (var provider in vms.Select(vm => _providers[vm]))
        {
            foreach (var gate in provider.Importer.Gates)
            {
                gate.TrySetResult(provider.Importer.Result);
            }

            foreach (var (_, release) in provider.Executor.Gates)
            {
                release.TrySetResult();
            }
        }

        List<Task> running;

        lock (_lock)
        {
            running = [.. _running];
        }

        foreach (var task in running)
        {
            await task.WaitAsync(TimeSpan.FromSeconds(60));
        }

        foreach (var vm in vms)
        {
            if (vm.IsBusy || vm.IsExecuting)
            {
                Violate("不変条件 8：行の終わりに再計算・実行の最中のまま");
            }

            CheckOperable(vm, "行の終わり");
            CheckObjectsIgnored(vm, "行の終わり");
            CheckExecutorCalls(vm);
        }

        List<string> violations;

        lock (_lock)
        {
            violations = [.. _violations];
        }

        violations.Should().BeEmpty();
    }

    private async Task RefreshCoreAsync(SchemaSyncDialogViewModel vm)
    {
        var importer = _providers[vm].Importer;
        var wasBusy = vm.IsBusy;
        var importCalls = importer.Calls;
        var passed = _databaseObjects[vm].Count;

        await vm.RefreshCommand.ExecuteAsync(null);

        // 不変条件 21（最中に始めた再計算は、走っている実行が渡しうるので見ない）
        if (!wasBusy && _databaseObjects[vm].Count != passed)
        {
            Violate("不変条件 21：差分を見るだけの再計算で物の一覧を渡した");
        }

        // 不変条件 14（最中に始めた再計算は取込を呼ばない）
        if (wasBusy && importer.Calls != importCalls)
        {
            Violate("不変条件 14：再計算・実行の最中に始めた再計算が DB を読み直した");
        }

        CheckClearedAfterFailedRefresh(vm, "再計算");

        if (importer.Calls != importCalls)
        {
            TrackUnchecked(vm, stopped: false);
            CheckSelectionKept(vm, "再計算");
            CheckObjectsIgnored(vm, "再計算");
        }
    }

    private async Task ExecuteCoreAsync(SchemaSyncDialogViewModel vm)
    {
        var provider = _providers[vm];
        var before = Counts();
        var executorCalls = provider.Executor.Calls;
        var importCalls = provider.Importer.Calls;
        var closes = _closes[vm].Count;
        var passed = _databaseObjects[vm].Count;
        var blocked = string.IsNullOrWhiteSpace(vm.ScriptPreview) || vm.IsBusy;
        var destructive = DestructiveInScript(vm);
        var refused = RefusedInScript(vm);
        var detaches = Detaches(vm);
        var confirmAnswer = Dialogs.ConfirmResult;
        var listed = vm.Restore.HasMissing;

        await vm.ExecuteCommand.ExecuteAsync(null);

        var after = Counts();
        // 失敗の知らせと「元に戻すか」の問いは題名がエラーで、実行の確認と同じ口に出る
        var offers = Dialogs
            .WarningConfirmDetailsMessages.Skip(before.WarningDetails)
            .Count(message => message.Title == Strings.Common_Error);
        var confirms =
            (after.Warning - before.Warning)
            + (after.WarningDetails - before.WarningDetails)
            - offers;
        // 最初の 1 回が同期、残りは「元に戻す」を承知した後の、制約を付ける文
        var executed = Math.Min(1, provider.Executor.Calls - executorCalls);
        var restored = provider.Executor.Calls - executorCalls - executed;
        _allowedExecutorCalls[vm] =
            _allowedExecutorCalls.GetValueOrDefault(vm) + executed + restored;

        // 不変条件 10
        if (after.Confirm != before.Confirm || confirms > 1)
        {
            Violate("不変条件 10：実行の確認が警告つきでないか、2 回以上出た");
        }

        if (blocked && (confirms != 0 || executed != 0))
        {
            Violate("不変条件 10：スクリプトが空か実行の最中なのに、確認か実行器を呼んだ");
        }

        if (confirms == 1 && !confirmAnswer && executed != 0)
        {
            Violate("不変条件 10：確認を断ったのに実行器を呼んだ");
        }

        if (
            confirms == 1
            && listed
                != Dialogs
                    .WarningConfirmDetailsMessages.Skip(before.WarningDetails)
                    .Any(message => StartsWithMissing(message.Details))
        )
        {
            Violate(
                "不変条件 24：実行の確認が止まる変更の次に出した一覧が、外れたままの制約の有無と食い違う"
            );
        }

        // 不変条件 20
        if (confirms == 1)
        {
            var detailed = after.WarningDetails - before.WarningDetails > offers;
            var summary = detailed
                ? Dialogs.WarningConfirmDetailsMessages[before.WarningDetails].Message
                : Dialogs.WarningConfirmMessages[before.Warning];
            // 変えるテーブルの設定の一覧はいちばん後ろに続く（不変条件 31）ので、除いてからほかの知らせを見る
            var details = WithoutTableObjects(
                detailed
                    ? Dialogs.WarningConfirmDetailsMessages[before.WarningDetails].Details
                    : string.Empty
            );
            CheckDestructiveNotice(destructive, summary, details, "実行");
            CheckStopsNotice(refused, summary, details, "実行");
            CheckDetachedNotice(detaches, details, Strings.SchemaSync_DetachedByExecute, "実行");
        }

        // 不変条件 11
        if (restored > 0 && (offers != 1 || !Dialogs.ConfirmResult))
        {
            Violate("不変条件 26：「元に戻すか」を聞かないか断られたのに、制約を付ける文を流した");
        }

        if (restored > 0)
        {
            CheckDismissedNotRestored(
                vm,
                executorCalls + 1,
                Dialogs.WarningConfirmDetailsMessages[^1].Details
            );
        }

        if (executed == 1)
        {
            var outcome = provider.Executor.Outcomes[executorCalls];
            var refreshFailed = provider.Importer.LastFailed;
            var errors = after.Error - before.Error;
            var errorDetails = after.ErrorDetails - before.ErrorDetails;
            var information = after.Information - before.Information;

            if (outcome == ExecutorOutcome.Committed)
            {
                if (
                    (errors, information) != (refreshFailed ? 1 : 0, 1)
                    || offers + errorDetails != 0
                )
                {
                    Violate(
                        $"不変条件 11：コミットの後のモーダルが エラー {errors} 件・情報 {information} 件"
                    );
                }
            }
            else
            {
                // 失敗の知らせは 1 件。問いの形で出して承知したときだけ、戻した結果がもう 1 件続く
                var restoring = offers == 1 && Dialogs.ConfirmResult;

                if (
                    offers > 1
                    || errors + errorDetails + information != (offers == 0 || restoring ? 1 : 0)
                    || (offers == 0 && errors + errorDetails != 1)
                )
                {
                    Violate(
                        $"不変条件 23：止まった同期（{outcome}）の知らせが 問い {offers} 件・エラー {errors + errorDetails} 件・情報 {information} 件"
                    );
                }

                CheckStoppedTableObjects(
                    outcome == ExecutorOutcome.Failed && (restoring || !refreshFailed),
                    [
                        .. Dialogs
                            .WarningConfirmDetailsMessages.Skip(before.WarningDetails)
                            .Where(message => message.Title == Strings.Common_Error)
                            .Select(message => message.Details),
                        .. Dialogs
                            .ErrorDetailsMessages.Skip(before.ErrorDetails)
                            .Select(message => message.Details),
                    ]
                );
                TrackUnchecked(vm, stopped: true);
            }

            if (provider.Importer.Calls <= importCalls)
            {
                Violate("不変条件 11：実行器の結果の後に差分を取り直さなかった");
            }

            var autoClosed = _closes[vm].Skip(closes).Contains(true);
            var shouldClose =
                outcome == ExecutorOutcome.Committed
                && !refreshFailed
                && vm.DiffItems.Count == 0
                && !vm.Restore.HasMissing;

            if (autoClosed != shouldClose)
            {
                Violate(
                    "不変条件 11：自動で閉じたかどうかが、コミットして取り直しが成功し、差分も外れたままの制約も 0 件と食い違う"
                );
            }
        }
        else if (_closes[vm].Count != closes)
        {
            Violate("不変条件 11：実行器を呼ばない実行でダイアログを閉じた");
        }

        // 不変条件 21
        var expectedPasses =
            executed == 1
            && provider.Executor.Outcomes[executorCalls] == ExecutorOutcome.Committed
            && !provider.Importer.LastFailed
            && provider.Importer.LastResult?.DatabaseObjects is not null
                ? 1
                : 0;

        if (_databaseObjects[vm].Count - passed != expectedPasses)
        {
            Violate(
                $"不変条件 21：実行の後に物の一覧を {_databaseObjects[vm].Count - passed} 回渡した（{expectedPasses} 回のはず）"
            );
        }

        CheckClearedAfterFailedRefresh(vm, "実行");

        if (provider.Importer.Calls != importCalls)
        {
            CheckSelectionKept(vm, "実行");
            CheckObjectsIgnored(vm, "実行");
        }
    }

    /// <summary>不変条件 21（渡す Id は図のテーブルの Id だけ）</summary>
    private void CheckObjectIds(
        IReadOnlyDictionary<Guid, TableDatabaseObjects>? objects,
        IReadOnlyList<Entity> tables,
        string op
    )
    {
        if (objects?.Keys.Except(tables.Select(table => table.Id)).Any() == true)
        {
            Violate($"不変条件 21：{op}が図に無いテーブルの Id で物の一覧を渡した");
        }
    }

    /// <summary>不変条件 12（取り直しが失敗したら差分・スクリプトを残さない）</summary>
    private void CheckClearedAfterFailedRefresh(SchemaSyncDialogViewModel vm, string op)
    {
        if (!_providers[vm].Importer.LastFailed)
        {
            return;
        }

        if (vm.DiffItems.Count != 0 || vm.HasDiff || vm.ScriptPreview.Length != 0)
        {
            Violate($"不変条件 12：取り直しが失敗した後（{op}）に差分かスクリプトが残った");
        }
    }

    private void OnSyncPropertyChanged(SchemaSyncDialogViewModel vm, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(SchemaSyncDialogViewModel.IsBusy)
                or nameof(SchemaSyncDialogViewModel.IsExecuting)
        )
        {
            CheckOperable(vm, $"{e.PropertyName} の変更通知");
        }
    }

    /// <summary>不変条件 8（実行中は閉じられず、最中は操作できない）</summary>
    private void CheckOperable(SchemaSyncDialogViewModel vm, string when)
    {
        if (vm.IsExecuting && vm.CloseCommand.CanExecute(null))
        {
            Violate($"不変条件 8：実行中に閉じられる（{when}）");
        }

        if (
            vm.IsBusy
            && (
                vm.RefreshCommand.CanExecute(null)
                || vm.ExecuteCommand.CanExecute(null)
                || vm.SelectAllCommand.CanExecute(null)
                || vm.DeselectAllCommand.CanExecute(null)
                || vm.SaveScriptCommand.CanExecute(null)
                || vm.Restore.RestoreCommand.CanExecute(null)
                || vm.Restore.SaveMissingCommand.CanExecute(null)
                || vm.Restore.SavePlannedCommand.CanExecute(null)
                || vm.Restore.Rows.Any(vm.Restore.DismissCommand.CanExecute)
            )
        )
        {
            Violate($"不変条件 8：再計算・実行の最中に操作できる（{when}）");
        }
    }

    private Task Track(Task task)
    {
        lock (_lock)
        {
            _running.Add(task);
        }

        return task;
    }

    private List<SchemaSyncDialogViewModel> Snapshot()
    {
        lock (_lock)
        {
            return [.. _syncVms];
        }
    }

    private void Violate(string message)
    {
        lock (_lock)
        {
            _violations.Add(message);
        }
    }

    /// <summary>ダイアログの記録の件数</summary>
    private DialogCounts Counts() =>
        new(
            Dialogs.ConfirmMessages.Count,
            Dialogs.WarningConfirmMessages.Count,
            Dialogs.WarningConfirmDetailsMessages.Count,
            Dialogs.InformationMessages.Count,
            Dialogs.InformationDetailsMessages.Count,
            Dialogs.ErrorMessages.Count,
            Dialogs.ErrorDetailsMessages.Count
        );

    /// <summary>ダイアログの記録の件数（確認・警告つきの確認・詳細つきの確認・情報・内訳つきの情報・エラー・内訳つきのエラー）</summary>
    private readonly record struct DialogCounts(
        int Confirm,
        int Warning,
        int WarningDetails,
        int Information,
        int InformationDetails,
        int Error,
        int ErrorDetails
    );
}
