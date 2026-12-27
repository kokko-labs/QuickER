using System.Globalization;
using System.Reflection;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Mcp;
using QuickER.Model;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.Guards;
using QuickER.ViewModels;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;

namespace QuickER.Tests.Gui.ViewModels;

/// <summary>名前を入力する入口の全部が、同じ理由で断り、同じ理由で通すことを検証するテストクラス</summary>
public sealed class NameInputEntranceTests
{
    [Theory(
        DisplayName = "名前を入力する入口は、どの表示言語でも、理由の全部で、使えない名前を図を変えずに同じ文で断り、似た形の使える名前は通す"
    )]
    [InlineData("en")]
    [InlineData("ja")]
    public void Entrances_RefuseForEveryReason(string uiCulture) =>
        EnglishTextRows.UnderUiCulture(uiCulture, CheckEveryReason).Should().BeEmpty();

    /// <summary>入口 × ホスト × 理由の全部を流し、期待と違うものを並べる（無ければ空）</summary>
    private static string CheckEveryReason()
    {
        var coverage = new CoverageCounter(NameInputEntranceDimensions.Table);
        var problems = new List<string>();

        foreach (var entrance in NameInputEntrances.All)
        {
            foreach (var host in entrance.Hosts)
            {
                foreach (var reason in Enum.GetValues<NameInputRefusalReason>())
                {
                    NameInputEntranceDimensions.Observe(coverage, entrance, host, reason);

                    if (Check(entrance, host, reason) is { } problem)
                    {
                        problems.Add($"{entrance.Id}@{host} {reason}: {problem}");
                    }
                }
            }
        }

        coverage
            .Report()
            .AssertGaps(NameInputEntranceDimensions.Gaps, NameInputEntranceDimensions.Scope);

        return string.Join(Environment.NewLine, problems);
    }

    [Fact(
        DisplayName = "名前を入力する入口の一覧は、画面の名前の設定口とツールの名前の引数の全部とちょうど一致する"
    )]
    public void Entrances_MatchPanelSettersAndToolArguments()
    {
        // 名前を断ることを知らせるイベントを持つ ViewModel の、文字列の名前の設定口
        var setters = typeof(EntityViewModel)
            .Assembly.GetTypes()
            .Where(type =>
                type.GetEvent(
                    nameof(EntityViewModel.NameChangeRejected),
                    BindingFlags.NonPublic | BindingFlags.Instance
                )
                    is not null
            )
            .SelectMany(type =>
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property =>
                        property.PropertyType == typeof(string)
                        && property.SetMethod is { IsPublic: true }
                        && property.Name.EndsWith("Name", StringComparison.Ordinal)
                    )
                    .Select(property => $"panel:{type.Name}.{property.Name}")
            );

        // data_type は型の表記で名前でない。クエリの名前は、set_query の生成の検証が設定に依らず見る
        var arguments = ErDiagramToolCatalog
            .GetDefinitions()
            .SelectMany(tool =>
                ToolNameArguments
                    .For(tool.Name)
                    .Where(argument => argument is not ("data_type" or "query_name"))
                    .Select(argument => $"tool:{tool.Name}.{argument}")
            );

        NameInputEntrances
            .All.Select(entrance => entrance.Id)
            .Where(id => !id.StartsWith("replace-", StringComparison.Ordinal))
            .Should()
            .BeEquivalentTo(setters.Concat(arguments));
    }

    [Fact(
        DisplayName = "断る理由の全部に、断るはずの相手が 1 つはある（断らない組だけの理由を作らない）"
    )]
    public void Cases_RefuseForEveryReasonSomewhere() =>
        NameInputEntrances
            .Cases.Where(entry => entry.Value.TextKey is not null)
            .Select(entry => entry.Key.Reason)
            .Distinct()
            .Should()
            .BeEquivalentTo(Enum.GetValues<NameInputRefusalReason>());

    /// <summary>取り込んだ使えない名前の組</summary>
    public static TheoryData<string, string> ImportedNames()
    {
        var data = new TheoryData<string, string>();

        foreach (var ((target, reason), input) in NameInputEntrances.Cases)
        {
            if (input.TextKey is not null)
            {
                data.Add(target.ToString(), reason.ToString());
            }
        }

        return data;
    }

    [Theory(
        DisplayName = "取り込んだ使えない名前を持つ図でも、ほかの名前の変更・同じ名前の確定・使える名前への変更・元に戻すは通り、別の使えない名前への変更だけを断る"
    )]
    [MemberData(nameof(ImportedNames))]
    public void ImportedName_DoesNotBlockEdits(string targetName, string reasonName)
    {
        var target = Enum.Parse<NameInputTarget>(targetName);
        var reason = Enum.Parse<NameInputRefusalReason>(reasonName);
        var imported = NameInputEntrances.Cases[(target, reason)].Name;

        // 画面：同じ名前の確定
        using (var session = Open(ToolHostKind.Gui))
        {
            var vm = ((GuiToolHostSession)session).ViewModel;
            var status = vm.StatusMessage;
            SetName(vm, target, imported);
            vm.UndoRedo.CanUndo.Should().BeFalse("同じ名前の確定は何も変えない");
            vm.StatusMessage.Should().Be(status);
        }

        // 画面：取り込んだ名前からでも、使えない名前へは変えられない（新しい名前を手入力と同じ規則で見る）
        using (var session = Open(ToolHostKind.Gui))
        {
            var vm = ((GuiToolHostSession)session).ViewModel;
            var before = Names(session, target);
            SetName(vm, target, "z😀");
            Names(session, target).Should().Equal(before, "使えない名前への変更");
            vm.UndoRedo.CanUndo.Should().BeFalse("断った名前は履歴に残らない");
        }

        // 画面：ほかの要素の名前と、使える名前への変更・元に戻す・やり直す
        foreach (var other in Enum.GetValues<NameInputTarget>())
        {
            using var session = Open(ToolHostKind.Gui);
            var vm = ((GuiToolHostSession)session).ViewModel;
            SetName(vm, other, "usable_name");
            Names(session, other).Should().Contain("usable_name", "{0} の名前の変更", other);
            vm.UndoCommand.Execute(null);
            Names(session, target).Should().Contain(imported, "元に戻す");
            vm.RedoCommand.Execute(null);
            Names(session, other).Should().Contain("usable_name", "やり直す");
        }

        // ツール：名前を変えない更新と、ほかの名前の変更（両ホスト）
        foreach (var host in Enum.GetValues<ToolHostKind>())
        {
            using var session = Open(host);
            var table = target == NameInputTarget.Table ? imported : "targets";
            Succeeds(
                session,
                "set_entity_property",
                new { table_name = "Other Items", new_table_name = "usable_table" }
            );

            // 空の名前の表は、ツールの表の名前の引数で指せない
            if (table.Length > 0)
            {
                Succeeds(session, "set_entity_property", new { table_name = table, memo = "m" });

                // 改行を含む名前は引数の形の検査が先に断り、同じ名前の表が 2 つあると、名前は先の表を指す（どちらも名前の判定の外）
                if (
                    reason
                    is not (
                        NameInputRefusalReason.ControlCharacter
                        or NameInputRefusalReason.Duplicate
                    )
                )
                {
                    Succeeds(
                        session,
                        "set_entity_property",
                        new
                        {
                            table_name = table,
                            new_table_name = table,
                            memo = "n",
                        }
                    );
                }

                Succeeds(
                    session,
                    "add_column",
                    new
                    {
                        table_name = table,
                        column_name = "usable_column",
                        data_type = "int",
                    }
                );
            }
        }

        ToolHostSession Open(ToolHostKind host)
        {
            var session = TwoHostToolHarness.OpenAligned(host, DialectNames.SqlServer);
            NameInputEntrances.Seed(
                session,
                diagram => NameInputEntrances.Import(diagram, target, imported)
            );

            return session;
        }

        static IReadOnlyList<string?> Names(ToolHostSession session, NameInputTarget kind) =>
            NameInputEntrances.NamesOf(session.Schema, kind);

        static void Succeeds(ToolHostSession session, string tool, object arguments)
        {
            var (result, success) = session.Exec(tool, arguments);
            success.Should().BeTrue("{0} {1}: {2}", tool, session.GetType().Name, result);
        }

        // 相手は、取り込んだ名前に依らず位置で指す
        static void SetName(MainViewModel vm, NameInputTarget kind, string name)
        {
            var table = vm.Entities[1];

            switch (kind)
            {
                case NameInputTarget.Table:
                    table.TableName = name;
                    break;
                case NameInputTarget.Column:
                    table.Columns[2].Name = name;
                    break;
                case NameInputTarget.UniqueConstraint:
                    table.UniqueConstraints[0].Name = name;
                    break;
                default:
                    vm.Relationships[0].ConstraintName = name;
                    break;
            }
        }
    }

    /// <summary>入口 1 つへ名前を入れ、期待と違えばその中身を返す</summary>
    private static string? Check(
        NameInputEntrance entrance,
        ToolHostKind host,
        NameInputRefusalReason reason
    )
    {
        using var session = TwoHostToolHarness.OpenAligned(host, DialectNames.SqlServer);
        NameInputEntrances.Seed(session);
        var input = NameInputEntrances.Cases[(entrance.Target, reason)];
        var before = JsonSerializer.Serialize(session.Schema);
        var generation = (session as GuiToolHostSession)?.ViewModel.UndoRedo.ChangeGeneration;
        var answer = entrance.Enter(session, input.Name);
        var after = session.Schema;
        var expected = Expected(entrance, host, input, reason);

        if (expected is null)
        {
            if (answer is not null)
            {
                return $"通るはずの「{input.Name}」を断った：{answer}";
            }

            return
                input.Name.Length == 0
                || NameInputEntrances.NamesOf(after, entrance.Target).Contains(input.Name)
                ? null
                : $"「{input.Name}」が図に無い";
        }

        if (answer is null)
        {
            return $"「{input.Name}」を断らない";
        }

        // 画面の欄は、理由の文の後ろに変えなかったことを続ける。ツールは文の全部が決まっている
        if (
            entrance.Id.StartsWith("panel:", StringComparison.Ordinal)
                ? !answer.Contains(expected, StringComparison.Ordinal)
                : answer != expected
        )
        {
            return $"文が違う：{answer}\n    期待：{expected}";
        }

        if (JsonSerializer.Serialize(after) != before)
        {
            return "断ったのに図が変わった";
        }

        // 未保存の印は、履歴の世代が保存した時点から進んだかで決まる
        if (session is GuiToolHostSession { ViewModel: { } vm })
        {
            return vm.UndoRedo.CanUndo || vm.UndoRedo.ChangeGeneration != generation
                ? "断ったのに履歴か未保存の印が付いた"
                : null;
        }

        return session.WroteDiagram ? "断ったのにファイルを書いた" : null;
    }

    private static string? Expected(
        NameInputEntrance entrance,
        ToolHostKind host,
        NameInputCase input,
        NameInputRefusalReason reason
    )
    {
        if (!entrance.IsTool)
        {
            return input.Text(CultureInfo.CurrentUICulture);
        }

        var argument = entrance.Id[(entrance.Id.IndexOf('.', StringComparison.Ordinal) + 1)..];

        return (reason, input.Text(CultureInfo.InvariantCulture)) switch
        {
            (_, null) => null,
            (NameInputRefusalReason.Empty, _) => NameInputEntrances.EmptyArgumentText(
                entrance.Id,
                host
            ),
            // 置けない文字は、引数の全部に共通の検査が、置けない文字を書いて先に断る
            (NameInputRefusalReason.ControlCharacter, _) =>
                $"The {argument} argument contains a line break or control character (U+000A). Table, column, constraint and query names and data types cannot contain them; nothing was changed.",
            (NameInputRefusalReason.ConstraintNameTaken, { } text) => argument.StartsWith(
                "new_",
                StringComparison.Ordinal
            )
                ? $"{text} Choose another name, or give an empty {argument} to remove the stored name."
                : $"{text} Choose another name, or omit {argument} to get a unique one automatically.",
            (NameInputRefusalReason.EmptyTablePart, _) =>
                $"The {argument} argument would leave the schema part or the table part of the name empty. The first '.' in a table name separates the schema from the table, and both parts need a name; nothing was changed.",
            (_, { } text) => text,
        };
    }
}
