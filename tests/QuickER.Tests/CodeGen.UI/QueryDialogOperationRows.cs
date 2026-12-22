using System.Linq;
using AwesomeAssertions;
using QuickER.CodeGen.UI;
using QuickER.Model;

namespace QuickER.Tests.CodeGen.UI;

/// <summary>クエリ定義ダイアログの操作の列の行の表（一覧の並び）</summary>
/// <remarks>
/// <para>
/// VM（<c>QueryDefinitionDialogViewModelTests.Operations_KeepListOrderAndResult</c>）と実ウィンドウ
/// （<c>QueryDefinitionDialogEntityChangeViewTests.Operations_ShowInRealizedList</c>）が同じ行を流す。
/// VM は表示の順を比較器で、実ウィンドウは ListBox のグループと見出しで見る。
/// </para>
/// <para>
/// 表は札で書く。札は表の名前か「名前@番号」（同じ名前の表を分ける）で、「?」で始まる札は図に無い表（手で書いた図）。
/// 期待は値で書き、製品の並べ方（<c>QueryDialogTableOrder</c>）を呼ばない。
/// </para>
/// </remarks>
internal static class QueryDialogOperationRows
{
    /// <summary>操作の列の行</summary>
    /// <param name="Tables">図の表の札（図の並び）</param>
    /// <param name="Queries">図のクエリ（表の札とクエリ名。図の並び）</param>
    /// <param name="Ops">開いた後に順に行う操作</param>
    /// <param name="Entities">エンティティの選択肢の表示名の並び</param>
    /// <param name="Display">最後の操作の後の一覧の表示の並び（「表の札/クエリ名」）</param>
    /// <param name="Result">OK で書き戻すクエリ名の並び（null は OK しない・OK が確定しない）</param>
    public sealed record Row(
        string[] Tables,
        (string Table, string Query)[] Queries,
        Op[] Ops,
        string[] Entities,
        string[] Display,
        string[]? Result
    );

    /// <summary>ダイアログへの 1 つの操作</summary>
    public abstract record Op
    {
        /// <summary>操作を VM へ当てる</summary>
        public abstract void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture);

        /// <summary>一覧の中でクエリを動かす操作か（実ウィンドウの行は、動かす間に選択が一度も外れないことを見る）</summary>
        public virtual bool MovesWithinList => false;
    }

    /// <summary>選択中のクエリを上へ動かす（押せることを表明し、選択が同じインスタンスのまま残ることを見る）</summary>
    public sealed record MoveUp : Op
    {
        /// <inheritdoc />
        public override bool MovesWithinList => true;

        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            Move(vm, vm.MoveQueryUpCommand, "上へ");
    }

    /// <summary>選択中のクエリを下へ動かす（押せることを表明し、選択が同じインスタンスのまま残ることを見る）</summary>
    public sealed record MoveDown : Op
    {
        /// <inheritdoc />
        public override bool MovesWithinList => true;

        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            Move(vm, vm.MoveQueryDownCommand, "下へ");
    }

    /// <summary>上へ・下へが押せないことを表明し、押しても一覧が変わらないことを見る（グループの端）</summary>
    /// <param name="Up">上へか（偽は下へ）</param>
    public sealed record CannotMove(bool Up) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            var command = Up ? vm.MoveQueryUpCommand : vm.MoveQueryDownCommand;
            command.CanExecute(null).Should().BeFalse($"{(Up ? "上へ" : "下へ")}は押せない");
            var before = vm.Queries.ToList();
            command.Execute(null);
            vm.Queries.Should().Equal(before, "押せない向きは一覧を変えない");
        }
    }

    /// <summary>上へ・下へのコマンドを押せることを表明して実行する</summary>
    private static void Move(
        QueryDefinitionDialogViewModel vm,
        CommunityToolkit.Mvvm.Input.IRelayCommand command,
        string label
    )
    {
        var selected = vm.SelectedQuery;
        command.CanExecute(null).Should().BeTrue($"{label}を押せる");
        command.Execute(null);
        vm.SelectedQuery.Should().BeSameAs(selected, $"{label}の後も同じクエリを選んでいる");
    }

    /// <summary>一覧のクエリを選ぶ</summary>
    public sealed record Select(string Query) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            vm.SelectedQuery = vm.Queries.Single(query => query.Name == Query);
    }

    /// <summary>右ペインで編集中のクエリ（作成中か選んでいるクエリ）の表を変える（実ウィンドウの行は表の ComboBox で選ぶ）</summary>
    public sealed record SetEntity(string Table) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            vm.EditingQuery!.EntityId = fixture.EntityIdOf(Table);
    }

    /// <summary>右ペインで編集中のクエリの名前を変える</summary>
    public sealed record SetName(string Name) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            vm.EditingQuery!.Name = Name;
    }

    /// <summary>「追加」を押す（押せることを表明する）</summary>
    public sealed record Add : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            vm.AddQueryCommand.CanExecute(null).Should().BeTrue("追加を押せる");
            vm.AddQueryCommand.Execute(null);
        }
    }

    /// <summary>「追加」を押せないことを表明する（表の無い図）</summary>
    public sealed record CannotAdd : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            vm.AddQueryCommand.CanExecute(null).Should().BeFalse("表の無い図では追加を押せない");
    }

    /// <summary>「削除」を押す（押せることを表明する）</summary>
    public sealed record Remove : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            vm.RemoveQueryCommand.CanExecute(null).Should().BeTrue("削除を押せる");
            vm.RemoveQueryCommand.Execute(null);
        }
    }

    /// <summary>選択・作成中のクエリ・右ペインの表が図の表かを表明する</summary>
    /// <param name="Selected">一覧で選んでいるクエリの名前（null は未選択）</param>
    /// <param name="Draft">作成中のクエリの名前（null は無い）</param>
    /// <param name="Resolved">右ペインで編集中のクエリの表が図の表か（null は右ペインが空）</param>
    public sealed record Expect(string? Selected, string? Draft, bool? Resolved) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            vm.SelectedQuery?.Name.Should().Be(Selected, "選んでいるクエリ");
            (vm.SelectedQuery is null).Should().Be(Selected is null, "選んでいるか");
            vm.DraftQuery?.Name.Should().Be(Draft, "作成中のクエリ");
            (vm.DraftQuery is null).Should().Be(Draft is null, "作成中のクエリがあるか");
            ((bool?)vm.EditingQuery?.IsEntityResolved)
                .Should()
                .Be(Resolved, "右ペインの表が図の表か（null は右ペインが空）");
        }
    }

    /// <summary>OK を押す（実ウィンドウの行では当てない＝モードレスで開くので閉じられない）</summary>
    public sealed record Ok : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture) =>
            vm.OkCommand.Execute(null);
    }

    /// <summary>右ペインの、行を動かせる一覧</summary>
    public enum RowList
    {
        /// <summary>パラメータ</summary>
        Param,

        /// <summary>射影のフィールド</summary>
        Field,

        /// <summary>並び順</summary>
        Order,
    }

    /// <summary>選択中のクエリを射影にして、3 つの一覧を札の行にする</summary>
    /// <remarks>
    /// <para>
    /// 札は行の名前で、「a」「b」「c」は同じ名前の列（A・B・C）から型を借りる行（パラメータは省略の印も持つ）、「m」は手で入れた
    /// 使える型の行、「x」「y」は使えない型の行。並び順は列だけを持つので「a」「b」「c」だけを使う。
    /// </para>
    /// </remarks>
    /// <param name="Params">パラメータの札</param>
    /// <param name="Fields">射影のフィールドの札</param>
    /// <param name="Orders">並び順の札</param>
    /// <param name="Manual">手動実装にするか（射影の手で入れた型の行は、簡易 DSL では確定できない）</param>
    public sealed record SetRows(string Params, string Fields, string Orders, bool Manual = false)
        : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            var query = vm.EditingQuery!;
            query.ImplementationManual = Manual;
            query.ReturnsProjection = true;
            query.ResultTypeName = "Row1";

            foreach (var label in Params)
            {
                query.AddParameterCommand.Execute(null);
                var row = query.Parameters[^1];
                row.Name = label.ToString();
                row.Type = TypeOf(label);

                if (ColumnOf(query, label) is { } columnId)
                {
                    row.SourceColumnId = columnId;
                    row.OmitWhen = QueryParameterOmission.WhenNull;
                }
            }

            foreach (var label in Fields)
            {
                query.AddFieldCommand.Execute(null);
                var row = query.Fields[^1];
                row.Name = label.ToString();
                row.Type = TypeOf(label);
                row.SourceColumnId = ColumnOf(query, label);
            }

            foreach (var label in Orders)
            {
                query.AddOrderingCommand.Execute(null);
                query.OrderBy[^1].ColumnId = ColumnOf(query, label)!.Value;
            }

            AssertRows(query, RowList.Param, Params, ToString());
            AssertRows(query, RowList.Field, Fields, ToString());
            AssertRows(query, RowList.Order, Orders, ToString());
        }

        /// <summary>札の行に手で入れる型</summary>
        private static string TypeOf(char label) =>
            label is 'x' or 'y' ? "nosuchtype" : "string(50)";
    }

    /// <summary>行を 1 つ動かして、その一覧の並びと、並びから決まる表示（プレビュー・フッタの文）が追従することを見る</summary>
    /// <param name="List">動かす一覧</param>
    /// <param name="Label">動かす行の札</param>
    /// <param name="Up">上へ（偽なら下へ）</param>
    /// <param name="Expected">動かした後の札の並び</param>
    public sealed record MoveRow(RowList List, char Label, bool Up, string Expected) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            var query = vm.EditingQuery!;
            var row = FindRow(query, List, Label);
            var command = CommandOf(query, List, Up);
            command.CanExecute(row).Should().BeTrue($"{this}：動かせる");
            Apply(vm, () => command.Execute(row));
        }

        /// <summary>渡された手段で動かし、結果を見る（実ウィンドウはボタンを押す）</summary>
        public void Apply(QueryDefinitionDialogViewModel vm, Action move)
        {
            var query = vm.EditingQuery!;
            var row = FindRow(query, List, Label);
            var previewNotified = false;
            query.PropertyChanged += OnChanged;
            move();
            query.PropertyChanged -= OnChanged;

            AssertRows(query, List, Expected, ToString());
            FindRow(query, List, Label).Should().BeSameAs(row, $"{this}：行は同じインスタンス");

            if (List == RowList.Param)
            {
                previewNotified.Should().BeTrue($"{this}：プレビューの変更を知らせる");
                Expected
                    .Select(label =>
                        query.SignaturePreview.IndexOf($" {label},", StringComparison.Ordinal)
                    )
                    .Should()
                    .BeInAscendingOrder($"{this}：プレビューの引数の並び")
                    .And.NotContain(-1);
            }

            // 使えない型が 2 つあるとき、フッタは一覧の先に出てくる方を名指しする
            if (Expected.FirstOrDefault(label => label is 'x' or 'y') is var first and not '\0')
            {
                vm.StatusMessage.Should().Contain($"'{first}'", $"{this}：フッタの名指し");
            }

            void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
                previewNotified |= e.PropertyName == nameof(QueryItemViewModel.SignaturePreview);
        }
    }

    /// <summary>行を 1 つ削除する（端の行が変わる）</summary>
    /// <param name="List">一覧</param>
    /// <param name="Label">削除する行の札</param>
    /// <param name="Expected">削除した後の札の並び</param>
    public sealed record RemoveRow(RowList List, char Label, string Expected) : Op
    {
        /// <inheritdoc />
        public override void Apply(QueryDefinitionDialogViewModel vm, Fixture fixture)
        {
            var query = vm.EditingQuery!;
            var row = FindRow(query, List, Label);

            System.Windows.Input.ICommand command = List switch
            {
                RowList.Param => query.RemoveParameterCommand,
                RowList.Field => query.RemoveFieldCommand,
                _ => query.RemoveOrderingCommand,
            };
            command.Execute(row);
            AssertRows(query, List, Expected, ToString());
        }
    }

    /// <summary>一覧の行（表示の並び）</summary>
    public static List<object> RowsOf(QueryItemViewModel query, RowList list) =>
        list switch
        {
            RowList.Param => [.. query.Parameters],
            RowList.Field => [.. query.Fields],
            _ => [.. query.OrderBy],
        };

    /// <summary>一覧の上へ・下へのコマンド</summary>
    public static System.Windows.Input.ICommand CommandOf(
        QueryItemViewModel query,
        RowList list,
        bool up
    ) =>
        (list, up) switch
        {
            (RowList.Param, true) => query.MoveParameterUpCommand,
            (RowList.Param, false) => query.MoveParameterDownCommand,
            (RowList.Field, true) => query.MoveFieldUpCommand,
            (RowList.Field, false) => query.MoveFieldDownCommand,
            (_, true) => query.MoveOrderingUpCommand,
            _ => query.MoveOrderingDownCommand,
        };

    /// <summary>3 つの一覧の全部の行で、上へ・下への可否が位置だけで決まり、動かせないときは実行しても動かないことを見る</summary>
    public static void AssertRowMoves(QueryItemViewModel? query, string step)
    {
        foreach (var list in query is null ? [] : Enum.GetValues<RowList>())
        {
            var rows = RowsOf(query!, list);

            foreach (var up in new[] { true, false })
            {
                var command = CommandOf(query!, list, up);
                command.CanExecute(null).Should().BeFalse($"{step}：行の無い {list}");

                for (var index = 0; index < rows.Count; index++)
                {
                    var movable = up ? index > 0 : index < rows.Count - 1;
                    command
                        .CanExecute(rows[index])
                        .Should()
                        .Be(movable, $"{step}：{list} の {index} 行目の{(up ? "上へ" : "下へ")}");

                    if (!movable)
                    {
                        command.Execute(rows[index]);
                        RowsOf(query!, list).Should().Equal(rows, $"{step}：端の行は動かない");
                    }
                }
            }
        }
    }

    /// <summary>札の行</summary>
    public static object FindRow(QueryItemViewModel query, RowList list, char label) =>
        list switch
        {
            RowList.Param => query.Parameters.Single(row => row.Name == label.ToString()),
            RowList.Field => query.Fields.Single(row => row.Name == label.ToString()),
            _ => query.OrderBy.Single(row => row.ColumnId == ColumnOf(query, label)),
        };

    /// <summary>一覧の並びと、行の中身（借りた列・省略の印・手で入れた型）が札のとおりに残っていることを見る</summary>
    private static void AssertRows(
        QueryItemViewModel query,
        RowList list,
        string expected,
        string step
    )
    {
        var model = query.ToModel();

        switch (list)
        {
            case RowList.Param:
                model
                    .Parameters.Select(row => (row.Name, row.SourceColumnId, row.OmitWhen))
                    .Should()
                    .Equal(
                        expected.Select(label =>
                            (
                                label.ToString(),
                                ColumnOf(query, label),
                                ColumnOf(query, label) is null
                                    ? QueryParameterOmission.Never
                                    : QueryParameterOmission.WhenNull
                            )
                        ),
                        step
                    );
                break;
            case RowList.Field:
                model
                    .Fields.Select(row => (row.Name, row.SourceColumnId))
                    .Should()
                    .Equal(
                        expected.Select(label => (label.ToString(), ColumnOf(query, label))),
                        step
                    );
                break;
            default:
                model
                    .OrderBy.Select(row => (Guid?)row.ColumnId)
                    .Should()
                    .Equal(expected.Select(label => ColumnOf(query, label)), step);
                break;
        }
    }

    /// <summary>札の行が型を借りる列の Id（借りない札は null）</summary>
    private static Guid? ColumnOf(QueryItemViewModel query, char label) =>
        query
            .AvailableColumns.SingleOrDefault(column =>
                column.Name == char.ToUpperInvariant(label).ToString()
            )
            ?.Id;

    /// <summary>行の図と、表の札と Id の対応</summary>
    public sealed class Fixture
    {
        private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);

        /// <summary>行の表とクエリで図を組む（表はどれも主キーの列 Id と、行が型を借りる列 A・B・C を持つ）</summary>
        public Fixture(Row row)
        {
            foreach (var label in row.Tables)
            {
                var entity = new Entity { TableName = label.Split('@')[0] };
                entity.Columns.Add(
                    new Column
                    {
                        Name = "Id",
                        DataType = "int",
                        IsPrimaryKey = true,
                        IsNullable = false,
                    }
                );

                foreach (var name in new[] { "A", "B", "C" })
                {
                    entity.Columns.Add(new Column { Name = name, DataType = "nvarchar(50)" });
                }

                Diagram.Entities.Add(entity);
                _ids.Add(label, entity.Id);
            }

            foreach (var (table, query) in row.Queries)
            {
                Diagram.Queries.Add(
                    new QueryDefinition { EntityId = EntityIdOf(table), Name = query }
                );
            }
        }

        /// <summary>行の図</summary>
        public ErDiagram Diagram { get; } = new() { TargetDbms = "sqlserver" };

        /// <summary>札の表の Id（「?」で始まる札は、初めて引いたときに図に無い Id を割り当てる）</summary>
        public Guid EntityIdOf(string label)
        {
            if (!_ids.TryGetValue(label, out var id))
            {
                label.Should().StartWith("?", "札は図の表か、「?」で始まる図に無い表");
                id = Guid.NewGuid();
                _ids.Add(label, id);
            }

            return id;
        }

        /// <summary>表の Id の札</summary>
        public string LabelOf(Guid entityId) => _ids.Single(pair => pair.Value == entityId).Key;
    }

    /// <summary>行の表（Id → 行）</summary>
    public static readonly Dictionary<string, Row> Rows = new()
    {
        // 表の名前の順は、大文字小文字を区別しない序数（alpha が Beta の前・zeta が後ろ）→ 序数（Alpha が alpha の前）→
        // 図の並び（同じ名前の 2 つの Beta）。同じ名前の 2 つの表は別のグループ。グループの中は図のクエリの並び。
        // OK で書き戻す並びは図のクエリの並びのまま
        ["open-groups-in-table-name-order"] = new(
            ["zeta", "Beta@1", "alpha", "Alpha", "Beta@2"],
            [
                ("alpha", "Qa1"),
                ("zeta", "Qz"),
                ("Beta@2", "Qb2"),
                ("Alpha", "QA"),
                ("Beta@1", "Qb1"),
                ("alpha", "Qa2"),
            ],
            [new Ok()],
            ["Alpha", "alpha", "Beta", "Beta", "zeta"],
            ["Alpha/QA", "alpha/Qa1", "alpha/Qa2", "Beta@1/Qb1", "Beta@2/Qb2", "zeta/Qz"],
            ["Qa1", "Qz", "Qb2", "QA", "Qb1", "Qa2"]
        ),

        // 表を変えたクエリは、変えた先の表のグループの、一覧の位置の所へ移る（末尾とは限らない）。書き戻す並びは変わらない
        ["entity-change-joins-group-at-list-position"] = new(
            ["Order", "Customer", "Product"],
            [("Product", "P1"), ("Order", "O1"), ("Customer", "C1"), ("Order", "O2")],
            [new Select("O1"), new SetEntity("Product"), new Ok()],
            ["Customer", "Order", "Product"],
            ["Customer/C1", "Order/O2", "Product/P1", "Product/O1"],
            ["P1", "O1", "C1", "O2"]
        ),

        // 図に無い表を指すクエリ（手で書いた図）は先頭のグループに出る（OK はエンティティが無いので確定しない）
        ["missing-table-query-shows-first"] = new(
            ["Order"],
            [("Order", "O1"), ("?gone", "G1")],
            [new Ok()],
            ["Order"],
            ["?gone/G1", "Order/O1"],
            null
        ),

        // 上へは、間にほかの表のクエリを挟んでも同じ表の 1 つ前のクエリと入れ替わり、ほかの表のクエリの位置は変えない
        // （C1・C2・C3 は書き戻す並びの 2・3・5 番目のまま）。グループの端では押せない
        ["move-up-swaps-across-other-tables"] = new(
            ["Order", "Customer"],
            [
                ("Order", "O1"),
                ("Customer", "C1"),
                ("Customer", "C2"),
                ("Order", "O2"),
                ("Customer", "C3"),
                ("Order", "O3"),
            ],
            [
                new Select("O3"),
                new CannotMove(Up: false),
                new MoveUp(),
                new MoveUp(),
                new CannotMove(Up: true),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/C1", "Customer/C2", "Customer/C3", "Order/O3", "Order/O1", "Order/O2"],
            ["O3", "C1", "C2", "O1", "C3", "O2"]
        ),

        // 下へも同じ表の 1 つ後と入れ替わり、上へで戻せる
        ["move-down-then-up"] = new(
            ["Order", "Customer"],
            [
                ("Order", "O1"),
                ("Customer", "C1"),
                ("Customer", "C2"),
                ("Order", "O2"),
                ("Customer", "C3"),
                ("Order", "O3"),
            ],
            [
                new Select("O1"),
                new CannotMove(Up: true),
                new MoveDown(),
                new MoveDown(),
                new CannotMove(Up: false),
                new MoveUp(),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/C1", "Customer/C2", "Customer/C3", "Order/O2", "Order/O1", "Order/O3"],
            ["O2", "C1", "C2", "O1", "C3", "O3"]
        ),

        // クエリが 1 つだけの表では上へも下へも押せない
        ["single-query-group-cannot-move"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1"), ("Order", "O2")],
            [new Select("C1"), new CannotMove(Up: true), new CannotMove(Up: false), new Ok()],
            ["Customer", "Order"],
            ["Customer/C1", "Order/O1", "Order/O2"],
            ["O1", "C1", "O2"]
        ),

        // 表を変えたクエリは、変えた先の表のクエリと入れ替わる（下へが押せるようになる）。元の表に 1 つだけ残ったクエリは動かせない
        ["move-after-entity-change-uses-new-group"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1"), ("Order", "O2"), ("Customer", "C2")],
            [
                new Select("O2"),
                new CannotMove(Up: false),
                new SetEntity("Customer"),
                new MoveUp(),
                new CannotMove(Up: true),
                new Select("O1"),
                new CannotMove(Up: true),
                new CannotMove(Up: false),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/O2", "Customer/C1", "Customer/C2", "Order/O1"],
            ["O1", "O2", "C1", "C2"]
        ),

        // 開いた直後は一覧の先頭を選ぶ。「追加」は一覧に出さない作成中のクエリを作って選択を外し（上へ・下へは押せない）、
        // 表を選ぶとその表のグループの末尾へ入って選ばれる（入力した名前はそのまま）
        ["add-draft-joins-group-end-when-table-chosen"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1"), ("Order", "O2")],
            [
                new Expect("O1", null, true),
                new Add(),
                new Expect(null, "NewQuery", false),
                new CannotMove(Up: true),
                new CannotMove(Up: false),
                new SetName("Added"),
                new SetEntity("Order"),
                new Expect("Added", null, true),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/C1", "Order/O1", "Order/O2", "Order/Added"],
            ["O1", "C1", "O2", "Added"]
        ),

        // 表を選ぶ前に一覧のほかのクエリを選ぶと、作成中のクエリは黙って捨てる
        ["select-other-discards-draft"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1")],
            [
                new Add(),
                new SetName("Dropped"),
                new Select("C1"),
                new Expect("C1", null, true),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/C1", "Order/O1"],
            ["O1", "C1"]
        ),

        // もう一度「追加」を押すと、前の作成中のクエリを捨てて新しく作る
        ["add-again-discards-previous-draft"] = new(
            ["Order", "Customer"],
            [("Order", "O1")],
            [
                new Add(),
                new SetName("Dropped"),
                new Add(),
                new Expect(null, "NewQuery", false),
                new SetEntity("Customer"),
                new Expect("NewQuery", null, true),
                new Ok(),
            ],
            ["Customer", "Order"],
            ["Customer/NewQuery", "Order/O1"],
            ["O1", "NewQuery"]
        ),

        // 作成中のクエリがあるときの「削除」はそれを捨て、何も選ばない（右ペインは空）
        ["remove-discards-draft-selects-nothing"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1")],
            [new Select("C1"), new Add(), new Remove(), new Expect(null, null, null), new Ok()],
            ["Customer", "Order"],
            ["Customer/C1", "Order/O1"],
            ["O1", "C1"]
        ),

        // 右ペインの 3 つの一覧の行は 1 つずつ上へ・下へ動き、借りた列・省略の印・手で入れた型を持ったまま動く（ほかの一覧は動かない）
        ["form-rows-move-one-step"] = new(
            ["Order"],
            [("Order", "O1")],
            [
                new SetRows("abm", "cba", "abc"),
                new MoveRow(RowList.Param, 'm', Up: true, "amb"),
                new MoveRow(RowList.Param, 'a', Up: false, "mab"),
                new MoveRow(RowList.Param, 'a', Up: false, "mba"),
                new MoveRow(RowList.Field, 'a', Up: true, "cab"),
                new MoveRow(RowList.Field, 'a', Up: true, "acb"),
                new MoveRow(RowList.Field, 'c', Up: false, "abc"),
                new MoveRow(RowList.Order, 'a', Up: false, "bac"),
                new MoveRow(RowList.Order, 'c', Up: true, "bca"),
                new MoveRow(RowList.Order, 'c', Up: true, "cba"),
                new Ok(),
            ],
            ["Order"],
            ["Order/O1"],
            ["O1"]
        ),

        // 1 行だけの一覧はどちらへも動かず、行を消して端になった行は端の側へ動かなくなる
        ["form-rows-single-and-after-remove"] = new(
            ["Order"],
            [("Order", "O1")],
            [
                new SetRows("abc", "ab", "a"),
                new RemoveRow(RowList.Param, 'c', "ab"),
                new RemoveRow(RowList.Param, 'a', "b"),
                new RemoveRow(RowList.Field, 'a', "b"),
                new RemoveRow(RowList.Order, 'a', ""),
            ],
            ["Order"],
            ["Order/O1"],
            null
        ),

        // 使えない型が 2 つあるとき、パラメータを動かすとフッタが名指しする行も変わる
        ["form-rows-move-renames-first-problem-param"] = new(
            ["Order"],
            [("Order", "O1")],
            [
                new SetRows("xy", "a", ""),
                new MoveRow(RowList.Param, 'y', Up: true, "yx"),
                new MoveRow(RowList.Param, 'y', Up: false, "xy"),
            ],
            ["Order"],
            ["Order/O1"],
            null
        ),

        // 射影のフィールドも同じ
        ["form-rows-move-renames-first-problem-field"] = new(
            ["Order"],
            [("Order", "O1")],
            [
                new SetRows("", "xy", "", Manual: true),
                new MoveRow(RowList.Field, 'x', Up: false, "yx"),
                new MoveRow(RowList.Field, 'x', Up: true, "xy"),
            ],
            ["Order"],
            ["Order/O1"],
            null
        ),

        // 選んでいるクエリの「削除」は一覧から消し、同じ位置（末尾なら 1 つ前）のクエリを選ぶ
        ["remove-selected-query"] = new(
            ["Order", "Customer"],
            [("Order", "O1"), ("Customer", "C1"), ("Order", "O2")],
            [new Select("O2"), new Remove(), new Expect("C1", null, true), new Ok()],
            ["Customer", "Order"],
            ["Customer/C1", "Order/O1"],
            ["O1", "C1"]
        ),

        // 表を選ぶ前に OK を押すと、作成中のクエリは書き戻さない
        ["ok-discards-draft"] = new(
            ["Order"],
            [("Order", "O1")],
            [new Add(), new SetName("Dropped"), new Ok()],
            ["Order"],
            ["Order/O1"],
            ["O1"]
        ),

        // 表の無い図では「追加」を押せない（作成中のクエリの表を選べない）
        ["no-tables-cannot-add"] = new(
            [],
            [],
            [new Expect(null, null, null), new CannotAdd(), new Ok()],
            [],
            [],
            []
        ),

        // 図に無い表を指す既存のクエリも、表を選ぶまで表の欄のほかは使えない。表を選ぶと使える
        ["missing-table-query-resolves-when-table-chosen"] = new(
            ["Order"],
            [("Order", "O1"), ("?gone", "G1")],
            [
                new Select("G1"),
                new Expect("G1", null, false),
                new SetEntity("Order"),
                new Expect("G1", null, true),
                new Ok(),
            ],
            ["Order"],
            ["Order/O1", "Order/G1"],
            ["O1", "G1"]
        ),
    };

    /// <summary>行の Id</summary>
    public static TheoryData<string> RowIds => [.. Rows.Keys];
}
