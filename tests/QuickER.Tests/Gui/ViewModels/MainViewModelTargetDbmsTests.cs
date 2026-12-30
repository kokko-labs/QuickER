using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.Oracle;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.Tests.TestSupport;
using QuickER.ViewModels;
using GuiStrings = QuickER.Resources.Strings;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>
/// ターゲット DBMS 切替（型のピボット変換・単一 Undo・適用前の続行確認・同一方言 no-op・
/// 未知方言フォールバック）を検証するテストクラス
/// </summary>
public class MainViewModelTargetDbmsTests
{
    /// <summary>SQL Server と SQLite（実プロバイダ）を登録したレジストリを作る</summary>
    /// <remarks>
    /// rowversion → BLOB の「NOT NULL 解除を伴う変換」は実カタログ 2 つの組み合わせでしか起きないため、
    /// 擬似プロバイダではなく実プロバイダを使う。
    /// </remarks>
    private static (
        MainViewModel Vm,
        SqliteProvider Sqlite,
        StubDialogService Dialogs
    ) CreateSqliteVm()
    {
        var sqlite = new SqliteProvider();
        var registry = new DatabaseProviderRegistry(
            new IDatabaseProvider[] { new SqlServerProvider(), sqlite }
        );
        var dialogs = new StubDialogService();
        var vm = new MainViewModel(
            dialogs,
            new NoopAppDialogService(),
            new NoopFileDialogService(),
            providers: registry
        );
        return (vm, sqlite, dialogs);
    }

    /// <summary>選択中エンティティへ指定の名前・型・NULL 許容のカラムを追加する</summary>
    private static ColumnViewModel AddColumn(
        MainViewModel vm,
        string name,
        string dataType,
        bool isNullable = false
    )
    {
        vm.AddColumnCommand.Execute(null);
        var column = vm.Entities[0].Columns[^1];
        column.Name = name;
        column.DataType = dataType;
        column.IsNullable = isNullable;
        return column;
    }

    /// <summary>SQL Server と、int↔integer を変換する擬似プロバイダを登録したレジストリを作る</summary>
    private static (MainViewModel Vm, FakeProvider Fake, StubDialogService Dialogs) CreateVm()
    {
        var fake = new FakeProvider();
        var registry = new DatabaseProviderRegistry(
            new IDatabaseProvider[] { new SqlServerProvider(), fake }
        );
        var dialogs = new StubDialogService();
        var vm = new MainViewModel(
            dialogs,
            new NoopAppDialogService(),
            new NoopFileDialogService(),
            providers: registry
        );
        return (vm, fake, dialogs);
    }

    /// <summary>DBMS 切替で変換対象カラムの型と TargetDbms が同時に変わり、単一 Undo で両方戻ることを検証する</summary>
    [Fact(DisplayName = "DBMS 切替は単一 Undo で型と TargetDbms を戻す")]
    public void ChangeDbms_SingleUndo_RestoresTypeAndDbms()
    {
        var (vm, fake, _) = CreateVm();
        vm.AddEntityCommand.Execute(null); // 既定型 int の PK 列を持つ NewTable
        var column = vm.Entities[0].Columns[0];
        column.DataType.Should().Be("int");

        vm.SelectedProvider = fake;

        vm.CurrentProvider.Name.Should().Be(FakeProvider.FakeName);
        column.DataType.Should().Be("integer");
        vm.ToDiagramModel().TargetDbms.Should().Be(FakeProvider.FakeName);

        vm.UndoCommand.Execute(null);

        vm.CurrentProvider.Name.Should().Be("sqlserver");
        column.DataType.Should().Be("int");
        vm.ToDiagramModel().TargetDbms.Should().Be("sqlserver");
    }

    /// <summary>同一方言への切替は履歴を積まない（no-op）ことを検証する</summary>
    [Fact(DisplayName = "同一方言への切替は no-op")]
    public void ChangeDbms_SameDialect_IsNoOp()
    {
        var (vm, _, _) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        var undoCountBefore = CountUndoable(vm);

        vm.SelectedProvider = vm.CurrentProvider; // 同一

        CountUndoable(vm).Should().Be(undoCountBefore);
    }

    [Fact(
        DisplayName = "切替の確認の最中に図が置き換わると、切替を取りやめ、今の図を変えずにステータスバーで知らせる"
    )]
    public void ChangeDbms_DiagramReplacedDuringConfirm_IsAbandoned()
    {
        var (vm, fake, dialogs) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        // 擬似プロバイダが変換できない型にして、確認を出させる
        vm.Entities[0].Columns[0].DataType = "uniqueidentifier";
        var original = vm.CurrentProvider;

        // 確認の入れ子のメッセージループの中で、外部変更の自動再読込などが図を置き換えたことを模す
        var replacement = new ErDiagram { TargetDbms = original.Name };
        var entity = new Entity { TableName = "Replaced" };
        entity.Columns.Add(
            new Column
            {
                Name = "Id",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        replacement.Entities.Add(entity);
        dialogs.OnConfirmWarningDetails = () => vm.ReplaceDiagramFromModule(replacement);

        vm.SelectedProvider = fake;

        dialogs.WarningConfirmDetailsMessages.Should().ContainSingle("確認は出た");
        vm.CurrentProvider.Should().BeSameAs(original, "確認の間に図が変わったので切り替えない");
        vm.SelectedProvider.Should().BeSameAs(original, "選択の表示も今の方言へ戻る");
        vm.Entities.Should().ContainSingle().Which.TableName.Should().Be("Replaced");
        vm.Entities[0].Columns[0].DataType.Should().Be("int", "今の図の列は変換しない");
        vm.ToDiagramModel().TargetDbms.Should().Be(original.Name);
        vm.UndoRedo.CanUndo.Should().BeFalse("切替は履歴に積まれない");
        vm.StatusMessage.Should().Be(GuiStrings.TypeConversion_DiagramChangedDuringConfirm);
    }

    [Fact(
        DisplayName = "切替の確認の最中に図が編集されると（ツールの編集など）、切替を取りやめ、その編集を残す"
    )]
    public void ChangeDbms_DiagramEditedDuringConfirm_IsAbandoned()
    {
        var (vm, fake, dialogs) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        vm.Entities[0].Columns[0].DataType = "uniqueidentifier";
        var memo = AddColumn(vm, "Memo", "int", isNullable: true);
        var original = vm.CurrentProvider;

        dialogs.OnConfirmWarningDetails = () => memo.DataType = "bigint";

        vm.SelectedProvider = fake;

        vm.CurrentProvider.Should().BeSameAs(original);
        vm.SelectedProvider.Should()
            .BeSameAs(original, "方言の選択も元の方言へ戻す（切替先を表示したままにしない）");
        memo.DataType.Should().Be("bigint", "確認の間の編集は残り、変換されない");
        vm.Entities[0].Columns[0].DataType.Should().Be("uniqueidentifier");
        vm.StatusMessage.Should().Be(GuiStrings.TypeConversion_DiagramChangedDuringConfirm);

        // 最後の履歴は確認の間の編集（切替は積まれていない）＝Undo 1 回でその編集だけが戻る
        vm.UndoCommand.Execute(null);

        memo.DataType.Should().Be("int");
        vm.CurrentProvider.Should().BeSameAs(original);
    }

    /// <summary>変換できない型がある場合に、適用前の続行確認へ未変換一覧が列挙されることを検証する</summary>
    [Fact(DisplayName = "未変換の列は適用前の続行確認に列挙される")]
    public void ChangeDbms_Unconverted_ConfirmsBeforeApply()
    {
        var (vm, fake, dialogs) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        // 擬似プロバイダが変換できない型（uniqueidentifier）へ変更する
        vm.Entities[0].Columns[0].DataType = "uniqueidentifier";

        vm.SelectedProvider = fake;

        // 事後の詳細ダイアログではなく、適用前の ConfirmWarningDetails（要約＋詳細の確認）に移行している
        dialogs.InformationDetailsMessages.Should().BeEmpty();
        dialogs.InformationMessages.Should().BeEmpty();
        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        // 要約（message）＝導入文・不可逆の注記・続行の問い／詳細（details）＝未変換の節
        entry
            .Message.Should()
            .Contain(GuiStrings.TypeConversion_ConfirmNote)
            .And.Contain(GuiStrings.TypeConversion_ConfirmQuestion);
        entry
            .Details.Should()
            .Contain(UnconvertedHeader(vm))
            .And.Contain("NewTable")
            .And.Contain("uniqueidentifier");
        // NOT NULL 解除の列が無いので、その節の見出しは出ない
        entry.Details.Should().NotContain(GuiStrings.TypeConversion_NullableWarningHeader);
        entry.Title.Should().Be(GuiStrings.TypeConversion_ConfirmTitle);
        // 既定応答（OK）では切替が適用される
        vm.CurrentProvider.Name.Should().Be(FakeProvider.FakeName);
    }

    /// <summary>NOT NULL 解除だけが起きる場合も、適用前の続行確認へその一覧が列挙されることを検証する</summary>
    [Fact(DisplayName = "NOT NULL 解除のみでも適用前の続行確認に列挙される")]
    public void ChangeDbms_MakeNullableOnly_ConfirmsBeforeApply()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null); // int の PK 列を持つ NewTable
        AddColumn(vm, "RowVer", "rowversion");

        vm.SelectedProvider = sqlite;

        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        entry
            .Details.Should()
            .Contain(GuiStrings.TypeConversion_NullableWarningHeader)
            .And.Contain("NewTable")
            .And.Contain("RowVer")
            .And.Contain("BLOB");
        // 未変換の見出しは出ない
        entry.Details.Should().NotContain(UnconvertedHeader(vm));
    }

    /// <summary>未変換と NOT NULL 解除が同時に起きる場合に、1 回の続行確認へ 2 節でまとめることを検証する</summary>
    [Fact(DisplayName = "未変換と NOT NULL 解除は 1 回の続行確認へ 2 節でまとめる")]
    public void ChangeDbms_UnconvertedAndMakeNullable_ConfirmsBothSections()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null);
        AddColumn(vm, "RowVer", "rowversion");
        AddColumn(vm, "Tree", "hierarchyid"); // SQL Server カタログが解析できない＝未変換

        vm.SelectedProvider = sqlite;

        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        entry
            .Details.Should()
            .Contain(UnconvertedHeader(vm))
            .And.Contain("Tree")
            .And.Contain("hierarchyid")
            .And.Contain(GuiStrings.TypeConversion_NullableWarningHeader)
            .And.Contain("RowVer")
            .And.Contain("BLOB");
    }

    /// <summary>確認の一覧は件数上限で畳まず全件を列挙することを検証する（判断材料の完全性）</summary>
    [Fact(DisplayName = "確認の一覧は 30 件を超えても畳まず全件列挙する")]
    public void ChangeDbms_ManyColumns_ListsAllWithoutFolding()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null);

        // 旧上限（DialogItemList.Format の 30 件）を超える数の NOT NULL 解除列を作る
        for (var i = 1; i <= 35; i++)
        {
            AddColumn(vm, $"RowVer{i:D2}", "rowversion");
        }

        vm.SelectedProvider = sqlite;

        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        // 31 件目以降も落ちず、「…他 N 件」の畳み行も現れない
        entry.Details.Should().Contain("RowVer31").And.Contain("RowVer35");
        entry.Details.Should().NotContain(string.Format(GuiStrings.Common_MoreItems, 5));
    }

    /// <summary>続行確認をキャンセルした場合に、切替も型変換も一切適用されないことを検証する</summary>
    [Fact(DisplayName = "続行確認のキャンセルは切替も型変換も適用しない")]
    public void ChangeDbms_ConfirmCancelled_AppliesNothing()
    {
        var (vm, fake, dialogs) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        vm.Entities[0].Columns[0].DataType = "uniqueidentifier";
        // 履歴の不変は世代カウンタで観測する（CountUndoable は生の UndoRedo.Undo() を呼ぶため、
        // 追跡対象のプロパティ変更が履歴にあるここでは使えない＝巻き戻し自体が再追跡されて無限ループになる）
        var generationBefore = vm.UndoRedo.ChangeGeneration;
        // ComboBox の表示を現在方言へ戻すための再通知を観測する
        var selectedProviderNotified = false;
        vm.PropertyChanged += (_, e) =>
            selectedProviderNotified |= e.PropertyName == nameof(vm.SelectedProvider);
        dialogs.ConfirmResult = false;

        vm.SelectedProvider = fake;

        // 方言・型・履歴のいずれも変わらない（確認は出ている）
        dialogs.WarningConfirmDetailsMessages.Should().ContainSingle();
        vm.CurrentProvider.Name.Should().Be("sqlserver");
        vm.Entities[0].Columns[0].DataType.Should().Be("uniqueidentifier");
        vm.ToDiagramModel().TargetDbms.Should().Be("sqlserver");
        vm.UndoRedo.ChangeGeneration.Should().Be(generationBefore);
        // ComboBox が切替先を表示したままにならないよう、SelectedProvider の再通知が出る
        selectedProviderNotified.Should().BeTrue();
    }

    /// <summary>クリーンに変換できる切替では確認を出さず即適用することを検証する（確認の形骸化防止）</summary>
    [Fact(DisplayName = "未変換も NOT NULL 解除も無ければ確認なしで適用する")]
    public void ChangeDbms_NothingToReport_ShowsNoDialog()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null); // int の PK 列のみ＝素直に変換できる

        vm.SelectedProvider = sqlite;

        dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
        dialogs.WarningConfirmMessages.Should().BeEmpty();
        dialogs.ConfirmMessages.Should().BeEmpty();
        dialogs.InformationDetailsMessages.Should().BeEmpty();
        dialogs.InformationMessages.Should().BeEmpty();
        vm.CurrentProvider.Name.Should().Be("sqlite");
    }

    /// <summary>主キーの行バージョン列は NOT NULL 解除の対象外（確認を出さない）ことを検証する</summary>
    [Fact(DisplayName = "主キーの行バージョン列は NOT NULL 解除として確認に載せない")]
    public void ChangeDbms_PrimaryKeyRowVersion_IsNotListed()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null);
        var key = vm.Entities[0].Columns[0];
        key.IsPrimaryKey.Should().BeTrue();
        key.DataType = "rowversion";

        vm.SelectedProvider = sqlite;

        // 主キー列は 3 層が NOT NULL へクランプするため、解除の告知そのものが出ない＝確認なしで適用される
        dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
        dialogs.InformationDetailsMessages.Should().BeEmpty();
        key.IsNullable.Should().BeFalse();
    }

    /// <summary>
    /// DB の採番する列を持てない方言（SQLite）への切替は、印の列を確認の一覧で名指しして印を外し、
    /// 切替ごと 1 回の Undo で印も戻ることを検証する
    /// </summary>
    [Fact(
        DisplayName = "採番の列を持てない方言への切替は印の列を確認に名指しして外し、1 回の Undo で戻す"
    )]
    public void ChangeDbms_ToDialectWithoutIdentity_ListsAndRemovesMarkInOneUndo()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null);
        var seq = AddColumn(vm, "seq", "int");
        seq.IsIdentity = true;
        var table = vm.Entities[0].TableName;

        vm.SelectedProvider = sqlite;

        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        entry
            .Details.Should()
            .Contain(
                string.Format(GuiStrings.TypeConversion_IdentityMarkHeader, sqlite.DisplayName)
            )
            .And.Contain(string.Format(GuiStrings.TypeConversion_IdentityMarkLine, table, "seq"));
        vm.CurrentProvider.Name.Should().Be(DialectNames.Sqlite);
        seq.IsIdentity.Should().BeFalse();
        vm.ToDiagramModel()
            .Entities[0]
            .Columns.Single(c => c.Name == "seq")
            .IsIdentity.Should()
            .BeFalse();

        vm.UndoCommand.Execute(null);

        vm.CurrentProvider.Name.Should().Be(DialectNames.SqlServer);
        seq.IsIdentity.Should().BeTrue();

        vm.RedoCommand.Execute(null);

        vm.CurrentProvider.Name.Should().Be(DialectNames.Sqlite);
        seq.IsIdentity.Should().BeFalse();
    }

    /// <summary>印を外す確認をキャンセルすると、切替も印の変更も適用されないことを検証する</summary>
    [Fact(DisplayName = "採番の印を外す確認をキャンセルすると、切替も印も変わらない")]
    public void ChangeDbms_ToDialectWithoutIdentity_CancelKeepsMark()
    {
        var (vm, sqlite, dialogs) = CreateSqliteVm();
        vm.AddEntityCommand.Execute(null);
        var seq = AddColumn(vm, "seq", "int");
        seq.IsIdentity = true;
        dialogs.ConfirmResult = false;

        vm.SelectedProvider = sqlite;

        dialogs.WarningConfirmDetailsMessages.Should().ContainSingle();
        vm.CurrentProvider.Name.Should().Be(DialectNames.SqlServer);
        seq.IsIdentity.Should().BeTrue();
    }

    /// <summary>
    /// 採番の列を持てる方言（PostgreSQL の名前を名乗る擬似プロバイダ）への切替は、印を残し、
    /// 印だけを理由に確認を出さないことを検証する
    /// </summary>
    [Fact(DisplayName = "採番の列を持てる方言への切替は印を残し、印だけでは確認を出さない")]
    public void ChangeDbms_ToDialectWithIdentity_KeepsMarkWithoutConfirm()
    {
        var (vm, fake, dialogs) = CreateVm();
        vm.AddEntityCommand.Execute(null);
        var seq = AddColumn(vm, "seq", "int");
        seq.IsIdentity = true;

        vm.SelectedProvider = fake;

        dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
        vm.CurrentProvider.Name.Should().Be(FakeProvider.FakeName);
        seq.IsIdentity.Should().BeTrue();
    }

    /// <summary>変換できなかった列の節の見出し（切替の後の方言の名前が入る）</summary>
    private static string UnconvertedHeader(MainViewModel vm) =>
        string.Format(GuiStrings.TypeConversion_WarningHeader, vm.CurrentProvider.DisplayName);

    /// <summary>注意つきで変換した列の節の見出し</summary>
    private static string CappedHeader =>
        string.Format(
            GuiStrings.TypeConversion_PrecisionCappedHeader,
            DiagramTypeConverter.CappedPrecision
        );

    /// <summary>SQL Server・Oracle・MySQL（実プロバイダ）を登録し、図を Oracle へ切り替えた状態の VM を作る</summary>
    private static (
        MainViewModel Vm,
        IDatabaseProvider SqlServer,
        IDatabaseProvider MySql,
        StubDialogService Dialogs
    ) CreateOracleVm()
    {
        var sqlServer = new SqlServerProvider();
        var oracle = new OracleProvider();
        var mySql = new MySqlProvider();
        var registry = new DatabaseProviderRegistry(
            new IDatabaseProvider[] { sqlServer, oracle, mySql }
        );
        var dialogs = new StubDialogService();
        var vm = new MainViewModel(
            dialogs,
            new NoopAppDialogService(),
            new NoopFileDialogService(),
            providers: registry
        );
        vm.AddEntityCommand.Execute(null); // int の PK 列を持つ NewTable
        vm.SelectedProvider = oracle;
        vm.CurrentProvider.Name.Should().Be(DialectNames.Oracle);
        dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
        return (vm, sqlServer, mySql, dialogs);
    }

    /// <summary>
    /// Oracle の精度なしの整数は 38 桁の decimal へ注意つきで変換され、その列だけで確認が出て、
    /// 切替ごと 1 回の Undo で元の型へ戻ることを検証する
    /// </summary>
    [Fact(
        DisplayName = "Oracle の精度なしの整数は 38 桁へ注意つきで変換され、その列だけで確認が出て、1 回の Undo で戻る"
    )]
    public void ChangeDbms_OracleUnlimitedInteger_ConfirmsCappedColumnAndUndoes()
    {
        var (vm, sqlServer, _, dialogs) = CreateOracleVm();
        var amount = AddColumn(vm, "Amount", "INTEGER");

        vm.SelectedProvider = sqlServer;

        var entry = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        entry
            .Details.Should()
            .Contain(CappedHeader)
            .And.Contain(
                string.Format(
                    GuiStrings.TypeConversion_PrecisionCappedLine,
                    "NewTable",
                    "Amount",
                    "INTEGER",
                    "decimal(38,0)"
                )
            );
        entry.Details.Should().NotContain(UnconvertedHeader(vm));
        vm.CurrentProvider.Name.Should().Be(DialectNames.SqlServer);
        amount.DataType.Should().Be("decimal(38,0)");

        vm.UndoCommand.Execute(null);

        vm.CurrentProvider.Name.Should().Be(DialectNames.Oracle);
        amount.DataType.Should().Be("INTEGER");
    }

    /// <summary>
    /// 確認の節は、変換できない列 → 注意つきで変換した列 → 名前 → 採番の印の順に並ぶことを検証する
    /// </summary>
    [Fact(
        DisplayName = "確認の節は、変換できない列・注意つきで変換した列・名前・採番の印の順に並ぶ"
    )]
    public void ChangeDbms_PrecisionCappedSection_FollowsUnconvertedSection()
    {
        var (vm, _, mySql, dialogs) = CreateOracleVm();
        AddColumn(vm, "Rate", "NUMBER(*,2)"); // MySQL は精度なし・スケールありを書けない＝変換できない
        AddColumn(vm, "Amount", "INTEGER"); // 注意つきで変換する
        AddColumn(vm, "Long", "INTEGER").ApplyName(new string('n', 65)); // 取り込んだ名前が MySQL の列名の上限（64）を超える
        AddColumn(vm, "Seq", "NUMBER(10)").IsIdentity = true; // MySQL は採番の列を持てない

        vm.SelectedProvider = mySql;

        var details = dialogs
            .WarningConfirmDetailsMessages.Should()
            .ContainSingle()
            .Subject.Details;
        var headers = new[]
        {
            UnconvertedHeader(vm),
            CappedHeader,
            string.Format(GuiStrings.TypeConversion_NameLimitHeader, mySql.DisplayName),
            string.Format(GuiStrings.TypeConversion_IdentityMarkHeader, mySql.DisplayName),
        };
        var positions = headers.Select(h => details.IndexOf(h, StringComparison.Ordinal)).ToArray();

        positions.Should().OnlyContain(p => p >= 0, details);
        positions.Should().BeInAscendingOrder(details);
        details
            .Should()
            .Contain(
                string.Format(
                    GuiStrings.TypeConversion_PrecisionCappedLine,
                    "NewTable",
                    "Amount",
                    "INTEGER",
                    "decimal(38,0)"
                )
            );
    }

    /// <summary>注意つきで変換する列の確認をキャンセルすると、切替も型の変換も適用されないことを検証する</summary>
    [Fact(DisplayName = "注意つきで変換する列の確認をキャンセルすると、切替も型も変わらない")]
    public void ChangeDbms_OracleUnlimitedInteger_CancelKeepsType()
    {
        var (vm, sqlServer, _, dialogs) = CreateOracleVm();
        var amount = AddColumn(vm, "Amount", "INTEGER");
        dialogs.ConfirmResult = false;

        vm.SelectedProvider = sqlServer;

        dialogs.WarningConfirmDetailsMessages.Should().ContainSingle();
        vm.CurrentProvider.Name.Should().Be(DialectNames.Oracle);
        amount.DataType.Should().Be("INTEGER");
    }

    /// <summary>未知の TargetDbms を持つ図の読込相当で、SQL Server として動作することを検証する</summary>
    [Fact(DisplayName = "未知 TargetDbms はレジストリで SQL Server にフォールバックする")]
    public void UnknownTargetDbms_FallsBackToSqlServer()
    {
        // sqlserver のみ登録
        var registry = new DatabaseProviderRegistry(
            new IDatabaseProvider[] { new SqlServerProvider() }
        );
        var dialogs = new StubDialogService();
        var vm = new MainViewModel(
            dialogs,
            new NoopAppDialogService(),
            new NoopFileDialogService(),
            providers: registry
        );

        // 未知方言の図を読込む（Open 相当の内部経路を模すため公開 API 経由で確認）
        // ここでは AvailableDataTypes が SQL Server の型を返すことでフォールバックを確認する
        vm.AvailableDataTypes.Should().Contain("int");
        vm.CurrentProvider.Name.Should().Be("sqlserver");
    }

    /// <summary>Undo 可能件数を数える（履歴に積まれたか判定用）</summary>
    private static int CountUndoable(MainViewModel vm)
    {
        var count = 0;
        while (vm.UndoRedo.CanUndo)
        {
            vm.UndoRedo.Undo();
            count++;
        }
        // 元に戻す
        while (vm.UndoRedo.CanRedo)
        {
            vm.UndoRedo.Redo();
        }
        return count;
    }

    // ---------------- 擬似プロバイダ・スタブ ----------------

    /// <summary>int↔integer のみ変換し、uniqueidentifier は変換不能とする擬似プロバイダ</summary>
    /// <remarks>
    /// プロバイダの名前は方言名（識別子の長さの上限などを方言名で引くため、知らない名前は断られる）。
    /// レジストリに無い方言の名前を借り、型の変換だけを差し替える。
    /// </remarks>
    private sealed class FakeProvider : IDatabaseProvider
    {
        public const string FakeName = DialectNames.PostgreSql;

        public string Name => FakeName;

        public string DisplayName => "Fake DB";

        public int? DefaultPort => 1234;

        public ISchemaImporter SchemaImporter { get; } = new NullSchemaImporter();

        public IColumnTypeMapper TypeMapper { get; } = new NullTypeMapper();

        public ITypeCatalog TypeCatalog { get; } = new FakeTypeCatalog();

        public ISyncScriptBuilder SyncScriptBuilder { get; } = new NullSyncScriptBuilder();

        public SyncDialectCapabilities GetSyncCapabilities(string? tableSchema) =>
            TestDialectCapabilities.Neutral;

        public ISchemaSyncExecutor SyncExecutor { get; } = new NullSyncExecutor();

        public IDdlGenerator DdlGenerator { get; } = new NullDdlGenerator();

        public string BuildConnectionString(DbConnectionSettings settings) => "fake";

        public string GetDatabaseName(DbConnectionSettings settings) => settings.Database;
    }

    /// <summary>int↔integer のみ相互変換する擬似カタログ</summary>
    private sealed class FakeTypeCatalog : ITypeCatalog
    {
        public IReadOnlyList<string> DataTypes { get; } = new[] { "integer", "text" };

        public string DefaultDataType => "integer";

        public bool IsAutoNumber(string nativeType) => false;

        public bool TryParse(string nativeType, out CanonicalType canonical)
        {
            if (string.Equals(nativeType, "integer", StringComparison.OrdinalIgnoreCase))
            {
                canonical = new CanonicalType(CanonicalTypeKind.Int32);
                return true;
            }

            canonical = null!;
            return false;
        }

        public bool TryFormat(CanonicalType canonical, out string nativeType)
        {
            if (canonical.Kind == CanonicalTypeKind.Int32)
            {
                nativeType = "integer";
                return true;
            }

            nativeType = string.Empty;
            return false;
        }
    }

    private sealed class NullSchemaImporter : ISchemaImporter
    {
        public Task<SchemaImportResult> ImportAsync(
            string connectionString,
            string? tableSchema,
            int commandTimeoutSeconds,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                new SchemaImportResult
                {
                    PrimaryKeyNames = [],
                    AutoIncrementColumns = [],
                    DatabaseObjects = [],
                }
            );
    }

    private sealed class NullTypeMapper : IColumnTypeMapper
    {
        public IReadOnlyDictionary<Guid, CSharpTypeInfo> ResolveColumnTypes(ErDiagram diagram) =>
            new Dictionary<Guid, CSharpTypeInfo>();
    }

    private sealed class NullSyncScriptBuilder : ISyncScriptBuilder
    {
        public ManualRunNotes ManualRunNotes => new() { Comments = [], SetupStatement = null };

        public ManualRunNotes? RestoreRunNotes => null;

        public string Build(SyncPlan plan) => string.Empty;
    }

    private sealed class NullSyncExecutor : ISchemaSyncExecutor
    {
        public Task<SchemaSyncResult> ExecuteAsync(
            DbConnectionSettings settings,
            string script,
            CancellationToken ct = default
        ) => Task.FromResult(new SchemaSyncResult());
    }

    private sealed class NullDdlGenerator : IDdlGenerator
    {
        public string Build(ErDiagram diagram) => string.Empty;
    }

    private sealed class NoopAppDialogService : IAppDialogService
    {
        public PrintOptions? ShowPrintOptionsDialog(string? defaultTitle) => null;

        public void ShowAboutDialog(AboutInfo info) { }

        public bool ShowReplaceNamesDialog(ReplaceNamesDialogViewModel viewModel) => false;
    }

    private sealed class NoopFileDialogService : IFileDialogService
    {
        public FileDialogResult? PickOpenFile(string filter) => null;

        public FileDialogResult? PickSaveFile(
            string filter,
            string defaultExt,
            string? initialFileName = null,
            string? initialDirectory = null
        ) => null;

        public string? PickFolder(string title, string? initialDirectory = null) => null;
    }
}
