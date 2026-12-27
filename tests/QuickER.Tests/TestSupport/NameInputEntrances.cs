using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Mcp;
using QuickER.Model;
using QuickER.ViewModels;
using CodeGenStrings = QuickER.CodeGen.CSharp.Resources.Strings;
using GuiStrings = QuickER.Resources.Strings;

namespace QuickER.Tests.TestSupport;

/// <summary>名前を入力する相手</summary>
internal enum NameInputTarget
{
    /// <summary>テーブル名</summary>
    Table,

    /// <summary>カラム名</summary>
    Column,

    /// <summary>一意制約名</summary>
    UniqueConstraint,

    /// <summary>外部キーの制約名</summary>
    ForeignKey,
}

/// <summary>相手と理由の組 1 つに入れる名前と、断る文</summary>
/// <param name="Name">入れる名前（断らない組では、その理由に似た形の、受け付ける名前）</param>
/// <param name="TextKey">断る文のリソースのキー（受け付けるなら <c>null</c>）</param>
/// <param name="Arguments">断る文に埋め込む値</param>
internal sealed record NameInputCase(string Name, string? TextKey, params object[] Arguments)
{
    /// <summary>断る文（受け付けるなら <c>null</c>）</summary>
    /// <param name="culture">言語</param>
    public string? Text(CultureInfo culture) =>
        TextKey is null
            ? null
            : string.Format(
                CultureInfo.InvariantCulture,
                CodeGenStrings.ResourceManager.GetString(TextKey, culture)!,
                Arguments
            );
}

/// <summary>名前を入力する入口 1 つ</summary>
/// <param name="Id">入口の名前（<c>panel:型.プロパティ</c>・<c>replace-one:相手</c>・<c>replace-all:相手</c>・<c>tool:ツール.引数</c>）</param>
/// <param name="Target">名前を入力する相手</param>
/// <param name="Hosts">入口を持つホスト</param>
/// <param name="Enter">名前を入れ、断った文を返す（受け付けたら <c>null</c>）</param>
internal sealed record NameInputEntrance(
    string Id,
    NameInputTarget Target,
    IReadOnlyList<ToolHostKind> Hosts,
    Func<ToolHostSession, string, string?> Enter
)
{
    /// <summary>ツールの入口か</summary>
    public bool IsTool => Id.StartsWith("tool:", StringComparison.Ordinal);
}

/// <summary>名前を入力する入口の全部と、相手 × 理由の入力（<c>Name/InputRefusals</c> の部分）</summary>
/// <remarks>
/// 名前を選ぶ引数・DDL・同期・C# 生成・ファイルの読込は入れない（図へ新しい名前を書く入口だけ）。図に既にある名前の形
/// （無し・空・既定の名前と同じなど）は <see cref="NameForms"/> が持ち、選ぶ入口と書き出す入口の総当たりが引く。
/// </remarks>
internal static class NameInputEntrances
{
    private static readonly ToolHostKind[] GuiOnly = [ToolHostKind.Gui];
    private static readonly ToolHostKind[] BothHosts = [ToolHostKind.Gui, ToolHostKind.File];
    private static readonly string TooLong = new('a', 64);
    private static readonly string FileNameTooLong = "a" + new string('-', 51) + "b";

    /// <summary>名前を変える相手の、変える前の名前</summary>
    public static IReadOnlyDictionary<NameInputTarget, string> CurrentNames { get; } =
        new Dictionary<NameInputTarget, string>
        {
            [NameInputTarget.Table] = "targets",
            [NameInputTarget.Column] = "memo",
            [NameInputTarget.UniqueConstraint] = "UQ_note",
            [NameInputTarget.ForeignKey] = "FK_owner",
        };

    /// <summary>入口の全部</summary>
    public static IReadOnlyList<NameInputEntrance> All { get; } =
    [
        Panel(
            "EntityViewModel.TableName",
            NameInputTarget.Table,
            (vm, name) => Target(vm).TableName = name
        ),
        Panel(
            "ColumnViewModel.Name",
            NameInputTarget.Column,
            (vm, name) => Target(vm).Columns.Single(column => column.Name == "memo").Name = name
        ),
        Panel(
            "UniqueConstraintViewModel.Name",
            NameInputTarget.UniqueConstraint,
            (vm, name) =>
                Target(vm).UniqueConstraints.Single(unique => unique.Name == "UQ_note").Name = name
        ),
        Panel(
            "RelationshipViewModel.ConstraintName",
            NameInputTarget.ForeignKey,
            (vm, name) => vm.Relationships.Single().ConstraintName = name
        ),
        ReplaceOne(NameInputTarget.Table),
        ReplaceOne(NameInputTarget.Column),
        ReplaceAll(NameInputTarget.Table),
        ReplaceAll(NameInputTarget.Column),
        Tool(
            ErDiagramToolNames.AddEntity,
            "table_name",
            NameInputTarget.Table,
            name => new() { ["table_name"] = name }
        ),
        Tool(
            ErDiagramToolNames.SetEntityProperty,
            "new_table_name",
            NameInputTarget.Table,
            name => new() { ["table_name"] = "targets", ["new_table_name"] = name }
        ),
        Tool(
            ErDiagramToolNames.AddColumn,
            "column_name",
            NameInputTarget.Column,
            name =>
                new()
                {
                    ["table_name"] = "targets",
                    ["column_name"] = name,
                    ["data_type"] = "int",
                }
        ),
        Tool(
            ErDiagramToolNames.AddRelationship,
            "constraint_name",
            NameInputTarget.ForeignKey,
            name =>
                new()
                {
                    ["source_table"] = "customers",
                    ["target_table"] = "targets",
                    ["relationship_type"] = "OneToMany",
                    ["source_columns"] = new[] { "zid" },
                    ["target_columns"] = new[] { "payer_id" },
                    ["constraint_name"] = name,
                }
        ),
        Tool(
            ErDiagramToolNames.SetRelationshipProperty,
            "new_constraint_name",
            NameInputTarget.ForeignKey,
            name =>
                new()
                {
                    ["source_table"] = "customers",
                    ["target_table"] = "targets",
                    ["new_constraint_name"] = name,
                }
        ),
        Tool(
            ErDiagramToolNames.SetUniqueConstraint,
            "name",
            NameInputTarget.UniqueConstraint,
            name =>
                new()
                {
                    ["table_name"] = "targets",
                    ["columns"] = new[] { "note" },
                    ["name"] = name,
                }
        ),
    ];

    /// <summary>相手と理由の組ごとの入力（全部の組を持つ。断らない組は、似た形の名前を受け付けることを確かめる）</summary>
    public static IReadOnlyDictionary<
        (NameInputTarget Target, NameInputRefusalReason Reason),
        NameInputCase
    > Cases { get; } = BuildCases();

    /// <summary>空の名前を、ツールの必須の引数の検査が先に断る文</summary>
    /// <param name="entranceId">入口の名前</param>
    /// <param name="host">ツールのホスト（MCP は英語だけ、内蔵チャットは表示言語のリソースの文）</param>
    public static string EmptyArgumentText(string entranceId, ToolHostKind host) =>
        (entranceId, host) switch
        {
            ("tool:add_entity.table_name", ToolHostKind.Gui) => GuiStrings.Tool_TableNameRequired,
            ("tool:add_entity.table_name", _) => "table_name is required.",
            ("tool:add_column.column_name", ToolHostKind.Gui) =>
                GuiStrings.Tool_TableAndColumnNameRequired,
            ("tool:add_column.column_name", _) => "table_name and column_name are required.",
            ("tool:set_entity_property.new_table_name", ToolHostKind.Gui) =>
                GuiStrings.Tool_NewTableNameEmpty,
            ("tool:set_entity_property.new_table_name", _) => "new_table_name must not be empty.",
            _ => throw new ArgumentOutOfRangeException(nameof(entranceId), entranceId, null),
        };

    /// <summary>
    /// 名前を入れる前の図を入れる。表 targets の列 memo・一意制約 UQ_note・customers への外部キー FK_owner が、名前を変える相手
    /// </summary>
    /// <param name="session">入れる先</param>
    /// <param name="edit">さらに当てる書き換え（取り込んだ使えない名前を置くとき）</param>
    public static void Seed(ToolHostSession session, Action<ErDiagram>? edit = null) =>
        session.EditSchema(diagram =>
        {
            var customers = Table("customers", "name");
            var targets = Table("targets", "name", "memo", "note", "code", "owner_id", "payer_id");
            diagram.Entities.Add(customers);
            diagram.Entities.Add(targets);
            diagram.Entities.Add(Table("Other Items", "label"));
            Unique(targets, "note", "UQ_note");
            Unique(targets, "code", "UQ_taken");
            diagram.Relationships.Add(
                new Relationship
                {
                    SourceEntityId = customers.Id,
                    TargetEntityId = targets.Id,
                    Type = RelationshipType.OneToMany,
                    ConstraintName = "FK_owner",
                    ColumnPairs = [new(customers.Columns[0].Id, Column(targets, "owner_id").Id)],
                }
            );
            edit?.Invoke(diagram);
        });

    /// <summary>名前を変える相手の名前を、判定を通さずに置き換える（取り込んだ図の形）</summary>
    /// <param name="diagram">図</param>
    /// <param name="target">相手</param>
    /// <param name="name">置く名前</param>
    public static void Import(ErDiagram diagram, NameInputTarget target, string name)
    {
        var table = diagram.Entities[1];

        switch (target)
        {
            case NameInputTarget.Table:
                table.TableName = name;
                break;
            case NameInputTarget.Column:
                Column(table, "memo").Name = name;
                break;
            case NameInputTarget.UniqueConstraint:
                table.UniqueConstraints[0].Name = name;
                break;
            case NameInputTarget.ForeignKey:
                diagram.Relationships[0].ConstraintName = name;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target), target, null);
        }
    }

    /// <summary>図の中の、相手の種類の名前の全部</summary>
    /// <param name="diagram">図</param>
    /// <param name="target">相手</param>
    public static IReadOnlyList<string?> NamesOf(ErDiagram diagram, NameInputTarget target) =>
        target switch
        {
            NameInputTarget.Table => [.. diagram.Entities.Select(entity => entity.TableName)],
            NameInputTarget.Column =>
            [
                .. diagram.Entities.SelectMany(entity => entity.Columns).Select(c => c.Name),
            ],
            NameInputTarget.UniqueConstraint =>
            [
                .. diagram
                    .Entities.SelectMany(entity => entity.UniqueConstraints)
                    .Select(unique => unique.Name),
            ],
            NameInputTarget.ForeignKey =>
            [
                .. diagram.Relationships.Select(relationship => relationship.ConstraintName),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    private static Dictionary<
        (NameInputTarget Target, NameInputRefusalReason Reason),
        NameInputCase
    > BuildCases()
    {
        var cases = new Dictionary<(NameInputTarget, NameInputRefusalReason), NameInputCase>();

        void Add(
            NameInputRefusalReason reason,
            NameInputCase table,
            NameInputCase column,
            Func<string, NameInputCase> constraint
        )
        {
            cases[(NameInputTarget.Table, reason)] = table;
            cases[(NameInputTarget.Column, reason)] = column;
            cases[(NameInputTarget.UniqueConstraint, reason)] = constraint("UQ");
            cases[(NameInputTarget.ForeignKey, reason)] = constraint("FK");
        }

        static NameInputCase Accept(string name) => new(name, null);

        var empty = new NameInputCase("", nameof(CodeGenStrings.NameInput_Empty));
        var control = new NameInputCase("a\nb", nameof(CodeGenStrings.NameInput_ControlCharacter));
        var tooLong = new NameInputCase(
            TooLong,
            nameof(CodeGenStrings.NameInput_TooLong),
            TooLong,
            63,
            21
        );
        var emoji = new NameInputCase(
            "a😀",
            nameof(CodeGenStrings.NameInput_UnsupportedCharacter),
            "a😀"
        );
        Add(NameInputRefusalReason.Empty, empty, empty, _ => Accept(""));
        Add(
            NameInputRefusalReason.EmptyTablePart,
            new("dbo.", nameof(CodeGenStrings.NameInput_EmptyTablePart)),
            Accept("dbo."),
            prefix => Accept(prefix + ".")
        );
        Add(NameInputRefusalReason.ControlCharacter, control, control, _ => control);
        Add(
            NameInputRefusalReason.Duplicate,
            new("CUSTOMERS", nameof(CodeGenStrings.NameInput_DuplicateTable), "customers"),
            new("NAME", nameof(CodeGenStrings.NameInput_DuplicateColumn), "name"),
            _ => Accept("customers")
        );
        Add(NameInputRefusalReason.TooLong, tooLong, tooLong, _ => tooLong);
        Add(
            NameInputRefusalReason.TableFileNameTooLong,
            new(
                FileNameTooLong,
                nameof(CodeGenStrings.NameInput_TableFileNameTooLong),
                FileNameTooLong
            ),
            Accept(FileNameTooLong),
            _ => Accept(FileNameTooLong)
        );
        Add(NameInputRefusalReason.UnsupportedCharacter, emoji, emoji, _ => emoji);
        Add(
            NameInputRefusalReason.SyncAuxiliaryPrefix,
            new(
                "quicker_sync_log",
                nameof(CodeGenStrings.NameInput_SyncAuxiliaryPrefix),
                "quicker_sync_"
            ),
            Accept("quicker_sync_log"),
            _ => Accept("quicker_sync_log")
        );
        Add(
            NameInputRefusalReason.ConstraintNameTaken,
            Accept("UQ_taken"),
            Accept("UQ_taken"),
            _ =>
                new(
                    "uq_TAKEN",
                    nameof(CodeGenStrings.NameInput_ConstraintNameTakenByUniqueConstraint),
                    "uq_TAKEN",
                    "targets"
                )
        );
        Add(
            NameInputRefusalReason.PrimaryKeyNameTaken,
            new(
                "Other_Items",
                nameof(CodeGenStrings.NameInput_PrimaryKeyNameTakenByPrimaryKey),
                "Other_Items",
                "Other Items",
                "PK_Other_Items"
            ),
            Accept("PK_customers"),
            _ => Accept("PK_unused")
        );
        Add(
            NameInputRefusalReason.GeneratedNameTaken,
            new(
                "customer_edit_model",
                nameof(CodeGenStrings.NameInput_GeneratedNameTakenByTable),
                "customer_edit_model",
                "customers",
                "CustomerEditModel"
            ),
            new(
                "binding_name",
                nameof(CodeGenStrings.NameInput_GeneratedNameTakenByColumn),
                "binding_name",
                "name",
                "BindingName"
            ),
            _ => Accept("customer_edit_model")
        );
        Add(
            NameInputRefusalReason.GeneratedNameReserved,
            new(
                "entity",
                nameof(CodeGenStrings.NameInput_GeneratedNameReserved),
                "entity",
                "IRepository"
            ),
            new(
                "row_state",
                nameof(CodeGenStrings.NameInput_GeneratedNameReserved),
                "row_state",
                "RowState"
            ),
            _ => Accept("row_state")
        );

        return cases;
    }

    private static NameInputEntrance Panel(
        string property,
        NameInputTarget target,
        Action<MainViewModel, string> set
    ) =>
        new(
            "panel:" + property,
            target,
            GuiOnly,
            (session, name) =>
            {
                var vm = ((GuiToolHostSession)session).ViewModel;
                var before = vm.StatusMessage;
                set(vm, name);

                return vm.StatusMessage == before ? null : vm.StatusMessage;
            }
        );

    private static NameInputEntrance ReplaceOne(NameInputTarget target) =>
        new(
            $"replace-one:{target}",
            target,
            GuiOnly,
            (session, name) =>
            {
                var vm = ((GuiToolHostSession)session).ViewModel;
                vm.OpenReplaceCommand.Execute(null);
                vm.SearchQuery = CurrentNames[target];
                vm.ReplacementText = name;
                var problem = vm.ReplaceProblem;
                vm.ReplaceCurrentMatchCommand.Execute(null);

                return problem.Length == 0 ? null : problem;
            }
        );

    private static NameInputEntrance ReplaceAll(NameInputTarget target) =>
        new(
            $"replace-all:{target}",
            target,
            GuiOnly,
            (session, name) =>
            {
                var vm = ((GuiToolHostSession)session).ViewModel;
                var row = new ReplaceNamesDialogViewModel(
                    vm.Entities,
                    vm.ToDiagramModel(),
                    CurrentNames[target],
                    name,
                    caseSensitive: false
                ).Rows.Single();
                row.IsSelectable.Should().Be(row.IsSelected, "選べる行は最初から選んである");

                if (row.IsSelectable)
                {
                    // 一覧は図を変えないので、選んだ改名をここで当てる（当て方は Undo の行が確かめる）
                    vm.OpenReplaceCommand.Execute(null);
                    vm.SearchQuery = CurrentNames[target];
                    vm.ReplacementText = name;
                    vm.ReplaceCurrentMatchCommand.Execute(null);
                }

                return row.IsSelectable ? null : row.Note;
            }
        );

    private static NameInputEntrance Tool(
        string tool,
        string argument,
        NameInputTarget target,
        Func<string, Dictionary<string, object>> arguments
    ) =>
        new(
            $"tool:{tool}.{argument}",
            target,
            BothHosts,
            (session, name) =>
            {
                var (result, success) = session.Execute(
                    tool,
                    JsonSerializer.SerializeToElement(arguments(name))
                );

                return success ? null : result;
            }
        );

    private static EntityViewModel Target(MainViewModel vm) => vm.Entities[1];

    private static Entity Table(string name, params string[] columns)
    {
        var table = new Entity { TableName = name };
        table.Columns.Add(
            new Column
            {
                Name = "zid",
                DataType = "int",
                IsPrimaryKey = true,
                IsNullable = false,
            }
        );
        table.Columns.AddRange(
            columns.Select(column => new Column { Name = column, DataType = "int" })
        );

        return table;
    }

    private static void Unique(Entity table, string column, string name) =>
        table.UniqueConstraints.Add(
            new UniqueConstraint { Name = name, ColumnIds = [Column(table, column).Id] }
        );

    private static Column Column(Entity table, string name) =>
        table.Columns.Single(column => column.Name == name);
}
