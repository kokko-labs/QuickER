using QuickER.CodeGen.CSharp.Resources;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 外部キー（<see cref="Relationship.ColumnPairs"/>）に基づく参照の事前チェック（<c>CheckReferencesAsync</c>）の
/// テンプレート用ブロックを構築する部分
/// </summary>
/// <remarks>
/// <para>
/// 形は重複の事前チェック（<c>CheckUniquenessAsync</c>）と同じで、宣言はランタイム共通面
/// <c>IRemoteRepositoryCore&lt;TEntity, TKey&gt;</c>・実装は各バックエンドの Repository 基底が 1 回だけ持つ。
/// ここが per-entity に出すのは、この表を参照する外部キーの記述子（<c>{Repository}ReferenceChecks</c>）と、
/// それを基底へ渡す束縛（<c>ReferenceConstraints</c> の override）とフックの橋渡しだけ。
/// </para>
/// <para>
/// 記述子の照合は子の表への式木のクエリ（列ペアごとの等値の AND）で、各実装先は子のクエリの作り方
/// （<c>IReferenceQuerySource</c>）だけを差し出す。数える外部キーの集合は <see cref="ReferenceCheckForeignKeys"/> が決め、
/// 外したものは生成時 Warning で名指しする。外部キーが 1 本も無い表でもフック
/// （<c>CollectCustomReferenceChecks</c>）は生成する（図に無い表からの参照をフックだけで足せるようにするため）。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>1 エンティティ分の参照の事前チェックのブロック（テンプレートへ渡す整形済みテキスト群）</summary>
    private sealed record ReferenceBlocks(string ChecksClassBlock, string BindingBlock);

    /// <summary>エンティティを参照する外部キーから参照の事前チェックのテンプレート用ブロックを構築する</summary>
    /// <param name="entity">親（参照される側）の表</param>
    /// <param name="entityClassName">親の Entity のクラス名</param>
    /// <param name="repositoryName">Repository の名前の幹</param>
    /// <param name="options">生成オプション</param>
    /// <param name="diagnostics">数えない外部キーの警告の追加先</param>
    private ReferenceBlocks BuildReferenceBlocks(
        Entity entity,
        string entityClassName,
        string repositoryName,
        CodeGenerationOptions options,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var resolution = ReferenceCheckForeignKeys.Resolve(_diagram, entity, ReferenceKeyTypeName);

        foreach (var skipped in resolution.Skipped)
        {
            diagnostics.Add(
                GenerationDiagnostic.Warning(DescribeSkippedReference(entity, skipped))
            );
        }

        return new ReferenceBlocks(
            resolution.Counted.Count > 0
                ? BuildReferenceChecksClass(
                    entity,
                    entityClassName,
                    repositoryName,
                    resolution.Counted,
                    options
                )
                : string.Empty,
            BuildReferenceBindingMember(
                entityClassName,
                repositoryName,
                resolution.Counted.Count > 0
            )
        );
    }

    /// <summary>数えない外部キーの警告文</summary>
    /// <param name="parent">親の表</param>
    /// <param name="skipped">数えない外部キー</param>
    private string DescribeSkippedReference(
        Entity parent,
        ReferenceCheckForeignKeys.Skipped skipped
    )
    {
        var relationship = DescribeForeignKey(skipped.Relationship);

        if (skipped.Reason == ReferenceCheckForeignKeys.SkipReason.ChildWithoutSingleKey)
        {
            return string.Format(
                Strings.CodeGen_Warning_ReferenceCheckChildWithoutSingleKey,
                relationship,
                parent.TableName,
                skipped.Child.TableName
            );
        }

        var (parentColumn, childColumn) = skipped.MismatchedPair!.Value;
        return string.Format(
            Strings.CodeGen_Warning_ReferenceCheckColumnTypeMismatch,
            relationship,
            parent.TableName,
            $"{skipped.Child.TableName}.{childColumn.Name}",
            ReferenceKeyTypeName(childColumn),
            $"{parent.TableName}.{parentColumn.Name}",
            ReferenceKeyTypeName(parentColumn)
        );
    }

    /// <summary>参照の照合で比べる列の C# の型名（Entity のプロパティの型から NULL 許容の印を外したもの）</summary>
    /// <param name="column">列</param>
    private string ReferenceKeyTypeName(Column column) =>
        BuildProperty(column).TypeName.TrimEnd('?');

    /// <summary>図の参照アクション（ON DELETE）に当たる生成の列挙 <c>ReferenceDeleteAction</c> の値の名前（図の宣言のまま。方言で畳まない）</summary>
    /// <param name="action">図の参照アクション</param>
    /// <exception cref="ArgumentOutOfRangeException">知らない参照アクション</exception>
    private static string DeleteActionName(ForeignKeyReferentialAction action) =>
        action switch
        {
            ForeignKeyReferentialAction.NoAction => "NoAction",
            ForeignKeyReferentialAction.Cascade => "Cascade",
            ForeignKeyReferentialAction.SetNull => "SetNull",
            ForeignKeyReferentialAction.SetDefault => "SetDefault",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };

    /// <summary>診断メッセージ用の外部キーの表示名（「親 → 子」に、DDL の実効名があれば括弧で添える）</summary>
    /// <param name="relationship">リレーション</param>
    private string DescribeForeignKey(Relationship relationship) =>
        _foreignKeyNames.TryGetValue(relationship, out var name)
            ? $"{DescribeRelationship(_diagram, relationship)} ({name})"
            : DescribeRelationship(_diagram, relationship);

    /// <summary>
    /// 参照の事前チェックを基底クラスの実装へ束縛するメンバー（記述子の override とユーザー定義フックの橋渡し）と、
    /// フックの partial 宣言を構築する
    /// </summary>
    /// <param name="entityClassName">親の Entity のクラス名</param>
    /// <param name="repositoryName">Repository の名前の幹</param>
    /// <param name="hasChecks">数える外部キーが 1 本以上あるか（無ければ基底の既定＝空の記述子で足りるので override を出さない）</param>
    private static string BuildReferenceBindingMember(
        string entityClassName,
        string repositoryName,
        bool hasChecks
    )
    {
        var lines = new List<string>();

        if (hasChecks)
        {
            lines.AddRange([
                "    /// <inheritdoc />",
                $"    protected override IReadOnlyList<ReferenceConstraintCheck<{entityClassName}>> ReferenceConstraints =>",
                $"        {repositoryName}ReferenceChecks.Checks;",
                string.Empty,
            ]);
        }

        lines.AddRange([
            "    /// <inheritdoc />",
            "    protected override void CollectReferenceChecks(",
            $"        ref List<ReferenceCheck<{entityClassName}>>? checks",
            "    ) => CollectCustomReferenceChecks(ref checks);",
            string.Empty,
            "    /// <summary>Extension point for adding user-defined reference checks, such as a table the diagram does not hold (add delegates to the list in a partial implementation; while unimplemented the call is erased at no cost).</summary>",
            "    partial void CollectCustomReferenceChecks(",
            $"        ref List<ReferenceCheck<{entityClassName}>>? checks",
            "    );",
        ]);

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 記述子クラス（<c>{Repository}ReferenceChecks</c>＝この表を参照する外部キーの表 <c>Checks</c>）を構築する
    /// （数える外部キーが 1 本も無いエンティティは呼ばれない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 記述子は Entity と <c>IReferenceQuerySource</c> しか参照しない方言中立のデータなので、契約ファイルへ 1 回だけ出し、
    /// 全実装先（2 方言・インメモリ・EF Core）が共有する。照合は子の表のクエリに列ペアごとの等値の <c>Where</c> を
    /// 重ね（AND）、<c>AnyAsync</c> で存在だけを問う。
    /// </para>
    /// <para>
    /// 親の側の列の値が null なら照合しない（null の値の等値は <c>IS NULL</c> へ補償され、子の NULL の行を参照と数えて
    /// しまう）。null を取り得るプロパティ（NULL 許容列・参照型・値オブジェクト）だけを <c>is not null</c> で検査する。
    /// 自己参照の外部キーは、その行自身を数えない（行を消すと自分への参照も一緒に消えるため）。主キーが null を取り得る
    /// 型で値が無い新しい行は除外しない（重複の事前チェックの <c>ExcludeSelf</c> と同じ判定）。
    /// </para>
    /// </remarks>
    private string BuildReferenceChecksClass(
        Entity entity,
        string entityClassName,
        string repositoryName,
        IReadOnlyList<ReferenceCheckForeignKeys.Counted> counted,
        CodeGenerationOptions options
    )
    {
        var visibility = options.LayeredOutput ? "public" : "internal";
        var keyProperty = BuildProperty(entity.Columns.First(column => column.IsPrimaryKey));
        var keyPropertyName = keyProperty.PropertyName;
        var keyCanBeNull = keyProperty.IsNullable || keyProperty.IsReferenceType;

        var lines = new List<string>
        {
            $"/// <summary>Foreign keys that reference the {EscapeForXmlDocSummary(entity.TableName)} table, as data walked by the shared engine (<see cref=\"ReferenceChecker\"/>).</summary>",
            "/// <remarks>",
            "/// The checks are dialect-neutral (each one builds an expression tree over its child table and asks for existence),",
            "/// which is why the table lives beside the contract and is shared by every implementation target.",
            "/// </remarks>",
            $"{visibility} static class {repositoryName}ReferenceChecks",
            "{",
            "    /// <summary>The foreign key checks, in diagram order.</summary>",
            $"    public static readonly IReadOnlyList<ReferenceConstraintCheck<{entityClassName}>> Checks =",
            $"        new ReferenceConstraintCheck<{entityClassName}>[]",
            "        {",
        };

        foreach (var foreignKey in counted)
        {
            var childClassName = _nameConverter.ToEntityClassName(foreignKey.Child.TableName);
            var pairs = foreignKey
                .Pairs.Select(pair =>
                    (Parent: BuildProperty(pair.Parent), Child: BuildProperty(pair.Child))
                )
                .ToList();
            var nullChecks = pairs
                .Where(pair => pair.Parent.IsNullable || pair.Parent.IsReferenceType)
                .Select(pair => $"entity.{pair.Parent.PropertyName} is not null")
                .ToList();
            var constraintName = _foreignKeyNames.TryGetValue(
                foreignKey.Relationship,
                out var resolvedName
            )
                ? $"\"{EscapeNameForCSharpString(resolvedName)}\""
                : "null";
            var selfReference = foreignKey.Child.Id == entity.Id;

            lines.Add("            new(");
            lines.Add($"                {constraintName},");
            lines.Add(
                $"                \"{EscapeNameForCSharpString(foreignKey.Child.TableName)}\","
            );
            lines.Add("                new[]");
            lines.Add("                {");
            lines.AddRange(
                pairs.Select(pair =>
                    $"                    nameof({childClassName}.{pair.Child.PropertyName}),"
                )
            );
            lines.Add("                },");
            lines.Add("                new[]");
            lines.Add("                {");
            lines.AddRange(
                pairs.Select(pair =>
                    $"                    nameof({entityClassName}.{pair.Parent.PropertyName}),"
                )
            );
            lines.Add("                },");
            lines.Add(
                $"                ReferenceDeleteAction.{DeleteActionName(foreignKey.Relationship.OnDelete)},"
            );
            lines.Add(
                nullChecks.Count > 0
                    ? $"                static entity => {string.Join(" && ", nullChecks)},"
                    : "                static entity => true,"
            );

            var filters = pairs
                .Select(pair =>
                    $".Where(candidate => candidate.{pair.Child.PropertyName} == entity.{pair.Parent.PropertyName})"
                )
                .ToList();

            if (selfReference && keyCanBeNull)
            {
                lines.Add("                static (source, entity, cancellationToken) =>");
                lines.Add("                {");
                lines.Add(
                    $"                    var candidates = source.Query<{childClassName}>(){string.Concat(filters)};"
                );
                lines.Add($"                    return (entity.{keyPropertyName} is not null");
                lines.Add(
                    $"                        ? candidates.Where(candidate => candidate.{keyPropertyName} != entity.{keyPropertyName})"
                );
                lines.Add("                        : candidates).AnyAsync(cancellationToken);");
                lines.Add("                }");
            }
            else
            {
                lines.Add("                static (source, entity, cancellationToken) =>");
                lines.Add("                    source");
                lines.Add($"                        .Query<{childClassName}>()");
                lines.AddRange(filters.Select(filter => $"                        {filter}"));

                if (selfReference)
                {
                    lines.Add(
                        $"                        .Where(candidate => candidate.{keyPropertyName} != entity.{keyPropertyName})"
                    );
                }

                lines.Add("                        .AnyAsync(cancellationToken)");
            }

            lines.Add("            ),");
        }

        lines.Add("        };");
        lines.Add("}");
        return string.Join("\n", lines);
    }
}
