using AwesomeAssertions;
using QuickER.Dialects;
using QuickER.Gui.Abstractions;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.MySql;
using QuickER.Provider.PostgreSql;
using QuickER.Provider.Sqlite;
using QuickER.Provider.SqlServer;
using QuickER.Services;
using QuickER.Tests.TestDoubles;
using QuickER.ViewModels;
using Strings = QuickER.Resources.Strings;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>対象 DBMS の切替の確認に、切替先が受け付けない名前を並べることを検証するテストクラス</summary>
/// <remarks>
/// 取り込んだ名前と保存済みの図の名前は、入力の判定を通らずに図へ入るので、切替の確認が要る。判定は DDL・同期の入口と同じ
/// <see cref="IdentifierLengthLimit.DescribeViolation"/>。
/// </remarks>
public class TargetDbmsSwitchNameLimitTests
{
    /// <summary>BMP の外の文字（絵文字）を含む名前</summary>
    private static readonly string EmojiName = "x" + char.ConvertFromUtf32(0x1F600);

    /// <summary>4 方言（SQL Server・PostgreSQL・MySQL・SQLite）を登録した VM（既定の VM は SQL Server だけ）</summary>
    private static MainViewModel CreateEmptyVm(StubDialogService? dialogs = null) =>
        new(
            dialogs ?? new StubDialogService(),
            new NoopAppDialogService(),
            new NullFileDialogService(),
            providers: new DatabaseProviderRegistry(
                new IDatabaseProvider[]
                {
                    new SqlServerProvider(),
                    new PostgreSqlProvider(),
                    new MySqlProvider(),
                    new SqliteProvider(),
                }
            )
        );

    private sealed class NoopAppDialogService : IAppDialogService
    {
        public PrintOptions? ShowPrintOptionsDialog(string? defaultTitle) => null;

        public void ShowAboutDialog(AboutInfo info) { }

        public bool ShowReplaceNamesDialog(ReplaceNamesDialogViewModel viewModel) => false;
    }

    [Fact(
        DisplayName = "対象 DBMS の切替の確認に、切替先が受け付けない名前を場所と理由つきで並べる"
    )]
    public void SwitchTargetDbms_ListsNamesTheTargetRefuses()
    {
        var dialogs = new StubDialogService();
        var vm = CreateEmptyVm(dialogs);
        vm.ReplaceDiagramFromModule(
            new ErDiagram
            {
                TargetDbms = "sqlserver",
                Entities =
                {
                    new Entity
                    {
                        TableName = new string('t', 64),
                        Columns =
                        {
                            new Column
                            {
                                Name = EmojiName,
                                DataType = "int",
                                IsPrimaryKey = true,
                                IsNullable = false,
                            },
                        },
                    },
                },
            }
        );

        vm.SelectedProvider = vm.AvailableProviders.Single(p => p.Name == "postgresql");
        vm.CurrentProvider.Name.Should().Be("postgresql", "OK なら切り替わる（名前は残る）");
        var postgres = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        postgres.Details.Should().Contain(new string('t', 64)).And.Contain("63");
        postgres.Details.Should().NotContain(EmojiName, "PostgreSQL は BMP の外の文字を保存できる");

        dialogs.WarningConfirmDetailsMessages.Clear();
        vm.SelectedProvider = vm.AvailableProviders.Single(p => p.Name == "mysql");
        var mysql = dialogs.WarningConfirmDetailsMessages.Should().ContainSingle().Subject;
        mysql
            .Details.Should()
            .Contain(EmojiName)
            .And.Contain(Strings.TypeConversion_NameLimitNotRepresentable);
    }

    [Fact(DisplayName = "対象 DBMS の切替の確認をキャンセルすると、切り替わらない")]
    public void SwitchTargetDbms_Cancel_KeepsProvider()
    {
        var dialogs = new StubDialogService { ConfirmResult = false };
        var vm = CreateEmptyVm(dialogs);
        vm.ReplaceDiagramFromModule(
            new ErDiagram
            {
                TargetDbms = "sqlserver",
                Entities = { new Entity { TableName = new string('t', 64) } },
            }
        );

        vm.SelectedProvider = vm.AvailableProviders.Single(p => p.Name == "postgresql");

        vm.CurrentProvider.Name.Should().Be("sqlserver");
    }

    [Fact(DisplayName = "切替先の上限に収まる名前だけなら、名前のための確認は出ない")]
    public void SwitchTargetDbms_NamesWithinLimit_NoConfirmation()
    {
        var dialogs = new StubDialogService();
        var vm = CreateEmptyVm(dialogs);
        vm.ReplaceDiagramFromModule(
            new ErDiagram
            {
                TargetDbms = "sqlserver",
                Entities = { new Entity { TableName = "orders" } },
            }
        );

        vm.SelectedProvider = vm.AvailableProviders.Single(p => p.Name == "postgresql");

        dialogs.WarningConfirmDetailsMessages.Should().BeEmpty();
        vm.CurrentProvider.Name.Should().Be("postgresql");
    }
}
