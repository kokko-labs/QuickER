using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;
using QuickER.Provider;
using QuickER.Provider.SqlServer;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>クエリ定義ダイアログの型の欄（候補から選ぶか手で入れる ComboBox）の操作を、実ウィンドウで検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 欄ごとの行（パラメータ・射影のフィールド・スカラー）に、同じ操作の列を流す。値を書き換えるのは WPF の ComboBox の既定の
/// 動き（補完・ホイール・選び直し）なので、VM のテストでは見えない。フォーカスと文字の入力を使うので、単独で走らせる。
/// </para>
/// </remarks>
[Collection(WindowActivationTestCollection.Name)]
public class QueryDefinitionDialogTypeInputViewTests
{
    /// <summary>型の欄の行の表（Id → 欄の AutomationId・戻り形・VM の値）</summary>
    private static readonly Dictionary<
        string,
        (string AutomationId, QueryReturnShape Returns, Func<QueryItemViewModel, string> Value)
    > Rows = new()
    {
        ["parameter"] = (
            "QueryField_ParamTypeInput",
            QueryReturnShape.List,
            query => query.Parameters[0].Type
        ),
        ["projection"] = (
            "QueryField_FieldTypeInput",
            QueryReturnShape.Projection,
            query => query.Fields[0].Type
        ),
        ["scalar"] = (
            "QueryField_ScalarTypeInput",
            QueryReturnShape.Scalar,
            query => query.ScalarType
        ),
    };

    /// <summary>行の Id</summary>
    public static TheoryData<string> RowIds => [.. Rows.Keys];

    /// <summary>
    /// 型の欄が図の方言の候補を並べ、選んだ候補と打った綴りをそのまま図の値にし、打った綴りを補完・一覧の開閉・ホイールで
    /// 書き換えないことを検証する
    /// </summary>
    [Theory(DisplayName = "型の欄は候補から選べ、手で入れた綴りを書き換えない")]
    [MemberData(nameof(RowIds))]
    public void TypeInput_OffersCandidatesAndKeepsTypedText(string id)
    {
        var (automationId, returns, value) = Rows[id];

        WpfApplicationTestSupport.RunSta(() =>
        {
            using var input = PhysicalInputKeys.Isolate();
            var provider = new SqlServerProvider();
            var viewModel = Open(returns, provider);
            var query = viewModel.Queries.Single();
            var dialog = WpfApplicationTestSupport.LoadXamlComponent(() =>
                new QueryDefinitionDialog(viewModel)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -4000,
                    Top = -4000,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                }
            );
            dialog.Show();

            try
            {
                WpfApplicationTestSupport.DoEvents();
                TestWindowActivation.ActivateWithinThread(dialog);
                var combo = Descendants<ComboBox>(dialog)
                    .Single(element =>
                        element.IsVisible
                        && AutomationProperties.GetAutomationId(element) == automationId
                    );
                var box = Descendants<TextBox>(combo).Single();
                box.Focus();
                WpfApplicationTestSupport.DoEvents();
                box.IsKeyboardFocused.Should().BeTrue("ホイールと打鍵が欄へ届く前提");

                combo
                    .Items.Cast<string>()
                    .Should()
                    .Equal(QueryTypeTokenResolver.GetCandidates(provider), "図の方言の候補")
                    .And.Contain(["int32", "int64"]);
                value(query).Should().Be("string(50)", "候補に無い綴りも開いただけでは変わらない");

                // 候補を選ぶと、その綴りが値になる
                Pick(combo, "int32");
                value(query).Should().Be("int32", "選んだ候補");

                // 打った綴りは、候補の頭と同じでも補完しない。一覧を開閉しても変わらない
                Type(box, "int");
                value(query).Should().Be("int", "打った綴りのまま（補完しない）");
                combo.IsDropDownOpen = true;
                WpfApplicationTestSupport.DoEvents();
                combo.IsDropDownOpen = false;
                WpfApplicationTestSupport.DoEvents();
                value(query).Should().Be("int", "一覧の開閉で変わらない");

                // 直前に選んだものと同じ候補も、打ち替えた後に選び直せる
                Pick(combo, "int32");
                value(query).Should().Be("int32", "同じ候補の選び直し");

                // 一覧を閉じている間のホイールは、値を変えずに、未処理のまま欄の外側（スクロールの側）へ届く
                Type(box, "string(80)");
                var scrolled = 0;
                ((UIElement)VisualTreeHelper.GetParent(combo)).MouseWheel += (_, _) => scrolled++;
                Wheel(box);
                value(query).Should().Be("string(80)", "閉じている間のホイールで変わらない");
                scrolled.Should().Be(1, "ホイールは外側のスクロールへ届く");

                // 一覧を開いている間のホイールは一覧のもので、外側を動かさない
                combo.IsDropDownOpen = true;
                WpfApplicationTestSupport.DoEvents();
                Wheel(box);
                combo.IsDropDownOpen = false;
                WpfApplicationTestSupport.DoEvents();
                scrolled.Should().Be(1, "開いている間は外側を動かさない");
                value(query).Should().Be("string(80)", "開いている間のホイールで変わらない");
            }
            finally
            {
                dialog.Close();
            }
        });
    }

    /// <summary>候補に無い使える綴り <c>string(50)</c> を型の欄に持つクエリ 1 本のダイアログの VM</summary>
    private static QueryDefinitionDialogViewModel Open(
        QueryReturnShape returns,
        IDatabaseProvider provider
    )
    {
        var entity = new Entity
        {
            TableName = "orders",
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
        };
        var query = new QueryDefinition
        {
            EntityId = entity.Id,
            Name = "Find",
            Returns = returns,
            Implementation = QueryImplementationKind.Manual,
            ScalarType = returns == QueryReturnShape.Scalar ? "string(50)" : null,
        };

        if (returns == QueryReturnShape.List)
        {
            query.Parameters.Add(new QueryParameter { Name = "p", Type = "string(50)" });
        }

        if (returns == QueryReturnShape.Projection)
        {
            query.ResultTypeName = "Row1";
            query.Fields.Add(new ProjectionField { Name = "F", Type = "string(50)" });
        }

        return new QueryDefinitionDialogViewModel(
            new ErDiagram { Entities = { entity }, Queries = { query } },
            provider
        );
    }

    /// <summary>一覧を開いて候補をマウスで選ぶ</summary>
    private static void Pick(ComboBox combo, string candidate)
    {
        combo.IsDropDownOpen = true;
        WpfApplicationTestSupport.DoEvents();
        var item = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromItem(candidate);
        item.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonUpEvent,
            }
        );
        WpfApplicationTestSupport.DoEvents();
        combo.IsDropDownOpen.Should().BeFalse("選ぶと一覧が閉じる");
    }

    /// <summary>欄の中身を全部選び、1 文字ずつ打って置き換える</summary>
    private static void Type(TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();

        foreach (var character in text)
        {
            TextCompositionManager.StartComposition(
                new TextComposition(InputManager.Current, box, character.ToString())
            );
        }

        WpfApplicationTestSupport.DoEvents();
    }

    /// <summary>欄の上でホイールを 1 目盛り下へ回す（実際の入力と同じく、先に Preview を流し、処理されなければ本体を流す）</summary>
    private static void Wheel(TextBox box)
    {
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
        {
            RoutedEvent = UIElement.PreviewMouseWheelEvent,
        };
        box.RaiseEvent(preview);

        if (!preview.Handled)
        {
            box.RaiseEvent(
                new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                }
            );
        }

        WpfApplicationTestSupport.DoEvents();
    }

    /// <summary>視覚ツリーの子孫</summary>
    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
