using Microsoft.CodeAnalysis.CSharp;
using QuickER.CodeGen.CSharp;
using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig.FixedNames;

/// <summary>生成が断るのが正しい組の宣言 1 つ</summary>
/// <param name="Applies">断る組か</param>
/// <param name="DiagnosticKey">診断の種類（resx のキー）</param>
/// <param name="Reason">断るのが正しい理由</param>
/// <param name="Source">根拠の節</param>
internal sealed record FixedNameRefusal(
    Func<FixedNameConfig, FixedNameCase, bool> Applies,
    string DiagnosticKey,
    string Reason,
    string Source
);

/// <summary>名前 × 出どころの組のうち、生成が断るのが正しい組の宣言</summary>
/// <remarks>
/// <para>
/// 宣言に無い組を断ったら赤・宣言した組が通ったら赤・診断が対象の表かクエリを名指ししなければ赤にする（<see cref="FixedNameRunner"/>）。
/// 1 組にも当たらない宣言も赤にする（<c>FixedNameGridTests.Refusals_ApplyToSomeCase</c>）。
/// </para>
/// <para>
/// 列と表の名前は 1 つずつ並べる（名簿に名前が増えて使えない列名・表名が増えたら、赤になって判断を求める）。射影の結果型だけは、
/// 名簿の集合ごとに理由を書く。製品の判定（<c>IsReserved</c> など）は呼ばない。断りすぎ（使えるはずの名前を断る）はここに書かず、
/// 既知の失敗に載せる。
/// </para>
/// </remarks>
internal static class FixedNameRefusals
{
    private const string TypeNameSection =
        "src/QuickER.CodeGen.CSharp/CLAUDE.md「型名のぶつかりを生成時に止める」";

    private const string ResultTypeSection = "src/QuickER.CodeGen.CSharp/CLAUDE.md「型名の名簿」";

    private const string ParameterSection =
        "src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md「パラメータ名の予約と this 修飾」";

    private const string MemberSection =
        "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md「基底のメンバーと同じ名前の宣言」";

    private const string SyncSection =
        "src/QuickER.CodeGen.CSharp/CLAUDE.md「同期の記述子の一覧のメンバー名」";

    /// <summary>射影の結果型を宣言する名前空間の中に、生成器が作る名前空間の語（コンパイラの答えとの照合は <see cref="FixedNameContractNamespaceTests"/>）</summary>
    public static IReadOnlyList<string> ContractNamespaceWords { get; } =
    ["EntityFrameworkCore", "InMemory", "Repositories", "SqlServer", "Sqlite", "Sync"];

    /// <summary>宣言</summary>
    public static IReadOnlyList<FixedNameRefusal> All { get; } =
    [
        new(
            (_, entry) =>
                IsMemberOfHolder(entry)
                && Snake(entry)
                    is "begin_edit_core"
                        or "check_references_async"
                        or "collect_view_only_columns"
                        or "default_display_name"
                        or "edit_model_columns"
                        or "end_edit_core"
                        or "on_begin_edit"
                        or "on_cancel_edit"
                        or "on_cancel_edit_core"
                        or "on_end_edit"
                        or "on_validate"
                        or "register_children"
                        or "uniqueness_constraints"
                        or "validate_self"
                        or "validate_uniqueness_async",
            nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
            "EditModel のクラス自身が同じ名前のメンバーを宣言するので、2 つ目の宣言になる",
            MemberSection
        ),
        new(
            (_, entry) =>
                IsMemberOfHolder(entry)
                && Snake(entry)
                    is "get_next"
                        or "get_previous"
                        or "move_core"
                        or "parent_collection",
            nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
            "EditModel の基底 EditModelBase<TSelf> が宣言する、一覧の中の位置のヘルパーを隠す（隠してもコンパイルは通るが、利用者のコードが列を読む）",
            MemberSection
        ),
        new(
            (_, entry) => IsMemberOfHolder(entry) && Snake(entry) == "row_state",
            nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
            "行の状態の名前で、JSON の通信と保存がエンティティの RowState として読む",
            MemberSection
        ),
        new(
            (_, entry) =>
                IsMemberOfHolder(entry)
                && Snake(entry)
                    is "binding_zcode"
                        or "on_zcode_changed"
                        or "on_zcode_changing"
                        or "zwidget"
                        or "zcode",
            nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
            "同じ表の別の列かナビゲーションが、同じ名前のメンバーを作る",
            MemberSection
        ),
        new(
            (_, entry) => entry is { Source: FixedNameSource.Column, Text: "sql_parameter" },
            nameof(Strings.CodeGen_Error_GeneratedTypeNameReserved),
            "値オブジェクトの型が、ランタイムの型 SqlParameterValue と同じ名前になる。オプションで判定を変えない",
            TypeNameSection
        ),
        new(
            (_, entry) => IsTable(entry, "entity"),
            nameof(Strings.CodeGen_Error_GeneratedTypeNameReserved),
            "末尾の Entity を外した Repository の基本名が空になり、名前から作るメンバーが識別子にならない",
            TypeNameSection
        ),
        new(
            (_, entry) => IsTable(entry, "raw_sql", "raw_sql_mapper"),
            nameof(Strings.CodeGen_Error_GeneratedTypeNameReserved),
            "表の Mapper が、ランタイムの型 RawSqlMapper（型引数を持たない）と同じ名前になる",
            TypeNameSection
        ),
        new(
            (_, entry) =>
                IsTable(
                    entry,
                    "ef_core_zwidget",
                    "http_zwidget_remote",
                    "i_zwidget",
                    "i_zwidget_remote",
                    "in_memory_zwidget",
                    "zwidget",
                    "zwidget_edit_model",
                    "zwidget_entity",
                    "zwidget_mapper",
                    "zwidget_remote"
                ),
            nameof(Strings.CodeGen_Error_GeneratedTypeNameCollision),
            "ほかの表（zwidgets）から作る型と同じ名前の型を作る",
            TypeNameSection
        ),
        new(
            (config, entry) =>
                config.HasSync
                && IsTable(
                    entry,
                    "all",
                    "finalize",
                    "get_hash_code",
                    "get_type",
                    "memberwise_clone",
                    "to_string"
                ),
            nameof(Strings.CodeGen_Error_GeneratedMemberNameCollision),
            "同期の記述子の一覧（GeneratedSyncTables）の固定のメンバーか、object から継ぐメンバーと同じ名前になる",
            SyncSection
        ),
        new(
            (_, entry) =>
                entry.Source == FixedNameSource.Parameter
                && entry.Text.Equals("cancellationToken", StringComparison.OrdinalIgnoreCase),
            nameof(Strings.CodeGen_Query_DuplicateParameterName),
            "生成するメソッドが必ず持つ引数。パラメータ名は大文字小文字を区別しないので、綴り違いも重複になる",
            ParameterSection
        ),
        new(
            (_, entry) =>
                entry.Source == FixedNameSource.Parameter
                && SyntaxFacts.GetKeywordKind(entry.Text) != SyntaxKind.None,
            nameof(Strings.CodeGen_Query_InvalidParameterName),
            "C# の予約語は識別子にならない",
            ParameterSection
        ),
        new(
            (_, entry) =>
                entry.Source == FixedNameSource.Parameter
                && (
                    entry.Text == "await"
                    || char.ToUpperInvariant(entry.Text[0]) + entry.Text[1..]
                        is "Deconstruct"
                            or "Equals"
                            or "EqualityContract"
                            or "GetHashCode"
                            or "GetType"
                            or "MemberwiseClone"
                            or "PrintMembers"
                            or "ReferenceEquals"
                            or "ToString"
                ),
            nameof(Strings.CodeGen_Query_ReservedParameterName),
            "async のメソッドの中で await は識別子にならず、ほかはリモートの要求の record が持てないメンバー名になる",
            ParameterSection
        ),
        new(
            (_, entry) =>
                entry
                    is {
                        Source: FixedNameSource.ResultType,
                        Text: "closed"
                            or "extension"
                            or "file"
                            or "record"
                            or "required"
                            or "scoped"
                    },
            nameof(Strings.CodeGen_Query_InvalidResultTypeName),
            "C# が型の名前として受け付けない文脈キーワード",
            ResultTypeSection
        ),
        new(
            (_, entry) => entry is { Source: FixedNameSource.ResultType, Text: "_" or "notnull" },
            nameof(Strings.CodeGen_Query_InvalidResultTypeName),
            "同じ名前空間の生成コードが書く、値を捨てる _ と型引数の制約の notnull を、C# がその型と読む",
            ResultTypeSection
        ),
        new(
            (_, entry) => IsResultTypeIn(entry, GeneratedFixedTypeNames.Runtime),
            nameof(Strings.CodeGen_Query_ReservedResultTypeName),
            "ランタイムが宣言する型と重なる（ランタイムを生成物に含める構成では 2 つ目の宣言になる）",
            ResultTypeSection
        ),
        new(
            (_, entry) => IsResultTypeIn(entry, GeneratedFixedTypeNames.FixedGenerated),
            nameof(Strings.CodeGen_Query_ReservedResultTypeName),
            "図に依らず生成物が宣言する型と重なる",
            ResultTypeSection
        ),
        new(
            (_, entry) => IsResultTypeIn(entry, GeneratedFixedTypeNames.External),
            nameof(Strings.CodeGen_Query_ReservedResultTypeName),
            "生成コードが単純名で使う型を隠し、関係の無いメソッドまでコンパイルできなくなる",
            ResultTypeSection
        ),
        new(
            (_, entry) =>
                entry.Source == FixedNameSource.ResultType
                && ContractNamespaceWords.Contains(entry.Text),
            nameof(Strings.CodeGen_Query_ReservedResultTypeName),
            "分割か 1 ファイルの同期・2 方言の出力で、結果型と同じ名前の名前空間ができる（CS0101。書き方では避けられない）。オプションで判定を変えない",
            ResultTypeSection
        ),
        new(
            (config, entry) =>
                entry.Source == FixedNameSource.ResultType
                && (
                    FixedNameContext.ValueObjectTypesOf(config.Dialect).Contains(entry.Text)
                    || FixedNameLevels.TableTemplates.Any(template =>
                        entry.Text == template.Replace("{0}", "Zwidget")
                    )
                ),
            nameof(Strings.CodeGen_Query_ReservedResultTypeName),
            "図の表か列から作る型と同じ名前になる",
            ResultTypeSection
        ),
    ];

    /// <summary>試す表（エンティティと EditModel）のメンバーになる名前か（列とナビゲーション）</summary>
    /// <param name="entry">組</param>
    public static bool IsMemberOfHolder(FixedNameCase entry) => IsMember(entry.Source);

    /// <summary>試す表のメンバーになる出どころか（列とナビゲーション）</summary>
    /// <param name="source">出どころ</param>
    public static bool IsMember(FixedNameSource source) =>
        source
            is FixedNameSource.Column
                or FixedNameSource.ParentNavigation
                or FixedNameSource.ChildCollection
                or FixedNameSource.SingleChild;

    /// <summary>名前の付いた表を置き、その単数形がこの一覧のどれかか（表と、ナビゲーションの相手の表）</summary>
    /// <param name="entry">組</param>
    /// <param name="singulars">単数形の表の名前</param>
    public static bool IsTable(FixedNameCase entry, params string[] singulars) =>
        FixedNameGrid.HasTable(entry)
        && singulars.Any(name => entry.Text == name || entry.Text == name + "s");

    /// <summary>メンバーの名前の綴り（ナビゲーションは表の綴りでなく、現れる識別子から作る）</summary>
    /// <param name="entry">組</param>
    public static string Snake(FixedNameCase entry) =>
        entry.Source == FixedNameSource.Column
            ? entry.Text
            : FixedNameLevels.Snake(entry.Name.Identifier);

    private static bool IsResultTypeIn(FixedNameCase entry, IReadOnlySet<string> names) =>
        entry.Source == FixedNameSource.ResultType && names.Contains(entry.Text);
}
