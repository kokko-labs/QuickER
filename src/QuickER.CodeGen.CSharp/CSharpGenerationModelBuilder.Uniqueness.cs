using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// UNIQUE 制約（<see cref="Entity.UniqueConstraints"/>）に基づく重複事前チェックのテンプレート用ブロックを構築する部分
/// </summary>
/// <remarks>
/// <para>
/// 生成物は 3 系統ある。(1) Repository 側の一括チェック <c>CheckUniquenessAsync</c>＝各制約について
/// 「同一主キーの行を除外して同じ値の組を持つ行が DB に存在するか」を式木クエリで照合する。宣言は
/// ランタイム共通面 <c>IRemoteRepositoryCore&lt;TEntity, TKey&gt;</c>・実装は各バックエンドの Repository 基底が 1 回だけ持ち、
/// ここが per-entity に出すのは記述子の束縛（<c>UniquenessConstraints</c> の override）とフックの橋渡しだけ。
/// (2) Entity 側＝クラスへ <c>[UniqueConstraint(...)]</c> 属性を刻む
/// （<c>[DbTableMeta]</c> / <c>[DbColumnMeta]</c> と同じ「DB 定義の自己記述」。事前チェックはこの属性を読まないが、
/// インメモリのストアだけは実 DB の UNIQUE 制約の代役としてこの宣言から制約を強制する）。
/// (3) EditModel 側＝制約テーブル（<c>UniquenessConstraints</c> の override）でコレクション内重複検証の入力を宣言し、
/// DB 照合糖衣 <c>ValidateUniquenessAsync</c> を生成する。
/// </para>
/// <para>
/// 契約が共通面へ上がったため、リモート契約生成（<c>GenerateRemoteContracts</c> / <c>GenerateRemoteServices</c>）の
/// 有無で挿入先を出し分ける必要は無くなった（<c>I{Entity}Repository</c> は <c>I{Entity}RemoteRepository</c> 経由で、
/// 単独構成でも <c>IRepository</c> 経由で同じ宣言を継承する）。HTTP クライアントの転送実装も基底
/// <c>HttpRemoteRepositoryCore</c> が 1 回だけ持ち、サーバー側のエンドポイントも固定エンジンの
/// <c>RemoteServerEngine.MapCrud</c> が CRUD と一緒に張る（リクエストは Insert と同型のため
/// <c>RemoteEntityRequest&lt;TEntity&gt;</c> を共有し、per-entity のリクエストレコードは持たない）。
/// </para>
/// <para>
/// 制約が 1 件も無いエンティティでもメソッドとユーザー定義フック（<c>CollectCustomUniquenessChecks</c>）は生成する
/// （フックだけで独自の重複判定を足せるようにするため）。構成列の値に <c>null</c> を含む組は判定対象外
/// （NULL の衝突意味論が方言で割れるため、DB 照合・コレクション内検証の双方で同じ規則にする）。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>1 エンティティ分の重複事前チェックブロック（テンプレートへ渡す整形済みテキスト群）</summary>
    private sealed record UniquenessBlocks(string ConstraintsClassBlock, string BindingBlock);

    /// <summary>解決済みの UNIQUE 制約 1 件（構成列を生成コード上の姿へ解決したもの）</summary>
    /// <param name="ConstraintName">DDL 上の制約名（未設定なら合成名）</param>
    /// <param name="Members">構成列の生成プロパティ（宣言順）</param>
    /// <param name="IsLogical">論理の一意制約（DB に作らない）か</param>
    private sealed record ResolvedUniqueConstraint(
        string ConstraintName,
        IReadOnlyList<CSharpPropertyModel> Members,
        bool IsLogical
    );

    /// <summary>
    /// エンティティの UNIQUE 制約を「生成コード上の姿」へ解決する（構成列が 1 つでも解決できない制約は対象外として捨てる）
    /// </summary>
    /// <param name="entity">制約を解決するエンティティ</param>
    /// <param name="columnFilter">構成列の絞り込み条件（<c>null</c> なら絞り込まない）</param>
    /// <remarks>
    /// <para>
    /// 制約名は <see cref="UniqueConstraint.Name"/> が正本で、未設定なら <see cref="UniqueConstraint.SynthesizeName"/> の
    /// 合成名を使う（DDL 生成と同じ意味論。方言別の識別子安全化はここでは行わない＝生成コードは名前を文字列として運ぶだけ）。
    /// </para>
    /// <para>
    /// <paramref name="columnFilter"/> を渡すと、構成列の絞り込み条件つきで解決する（条件に合わない列を含む制約は
    /// 縮めずにまるごと捨てる）。
    /// </para>
    /// </remarks>
    private List<ResolvedUniqueConstraint> ResolveUniqueConstraints(
        Entity entity,
        Func<Column, bool>? columnFilter = null
    )
    {
        var columnsById = entity.Columns.ToDictionary(column => column.Id);
        var resolved = new List<ResolvedUniqueConstraint>();

        foreach (var constraint in entity.UniqueConstraints)
        {
            if (constraint.ColumnIds.Count == 0)
            {
                continue;
            }

            var columns = new List<Column>(constraint.ColumnIds.Count);
            var complete = true;

            foreach (var columnId in constraint.ColumnIds)
            {
                // 削除済み列を指す残骸は生成対象外（列構成が欠けた制約は DDL 側でも成立しない）
                if (!columnsById.TryGetValue(columnId, out var column))
                {
                    complete = false;
                    break;
                }

                // 絞り込み条件に合わない列を含む制約は、縮めずにまるごと捨てる
                // （構成列を減らすと別の意味の制約になる）
                if (columnFilter is not null && !columnFilter(column))
                {
                    complete = false;
                    break;
                }

                columns.Add(column);
            }

            if (!complete)
            {
                continue;
            }

            // 構成列はすべて解決できているので、図全体の解決に必ず載っている
            var name = _uniqueConstraintNames[constraint];

            resolved.Add(
                new ResolvedUniqueConstraint(
                    name,
                    columns.Select(column => BuildProperty(column)).ToList(),
                    constraint.IsLogical
                )
            );
        }

        return resolved;
    }

    /// <summary>EditModel の重複検証に載せられる構成列か（配列列・テキスト入力で扱えない型の列は載らない）</summary>
    /// <remarks>
    /// 配列列・inet の列は EditModel に投影しない（<see cref="IsExcludedFromEditModelColumn"/>）ので、その列を参照する検証を出すと
    /// 実在しないプロパティを参照してコンパイルできない。<b>Repository 側の重複事前チェックからは外さない</b>
    /// ＝そちらが読むのは Entity のプロパティで実在し、DB 側にも制約は実在するため、そこでは弾ける。
    /// 外した制約は生成時 Info（<c>CodeGen_Info_ArrayUniqueConstraintsNotValidated</c>）で名指しする。
    /// </remarks>
    private bool IsEditableConstraint(Column column) => !IsExcludedFromEditModelColumn(column);

    /// <summary>エンティティの UNIQUE 制約から重複事前チェックのテンプレート用ブロックを構築する</summary>
    private UniquenessBlocks BuildUniquenessBlocks(
        Entity entity,
        string entityClassName,
        string repositoryName,
        CodeGenerationOptions options
    )
    {
        var constraints = ResolveUniqueConstraints(entity);
        var keyProperty = BuildProperty(entity.Columns.First(column => column.IsPrimaryKey));

        return new UniquenessBlocks(
            constraints.Count > 0
                ? BuildUniquenessConstraintsClass(
                    entity,
                    entityClassName,
                    repositoryName,
                    keyProperty,
                    constraints,
                    options
                )
                : string.Empty,
            BuildUniquenessBindingMember(entityClassName, repositoryName, constraints)
        );
    }

    /// <summary>
    /// 重複事前チェックを基底クラスの実装へ束縛するメンバー（制約記述子の override とユーザー定義フックの橋渡し）と、
    /// フックの partial 宣言を構築する
    /// </summary>
    /// <remarks>
    /// 照合そのもの（NULL 組のスキップ・自己除外・存在確認・違反の収集・フックの実行）は固定ランタイムのエンジンと
    /// 各バックエンドの Repository 基底が持つ。ここが出すのは「この型の制約テーブルはこれ」と
    /// 「フックはここにある」の 2 点だけで、フックの呼び出しは partial が基底から呼べない以上 per-type に残る
    /// （未実装ならフック呼び出しごと消滅する＝ゼロコストも維持される）。制約が 1 件も無いエンティティは
    /// 基底の既定（空の記述子）で足りるため override を出さず、フックの橋渡しだけを出す。
    /// </remarks>
    private static string BuildUniquenessBindingMember(
        string entityClassName,
        string repositoryName,
        IReadOnlyList<ResolvedUniqueConstraint> constraints
    )
    {
        var lines = new List<string>();

        if (constraints.Count > 0)
        {
            lines.AddRange([
                "    /// <inheritdoc />",
                $"    protected override UniquenessConstraintSet<{entityClassName}> UniquenessConstraints =>",
                $"        {repositoryName}UniquenessConstraints.Set;",
                string.Empty,
            ]);
        }

        lines.AddRange([
            "    /// <inheritdoc />",
            "    protected override void CollectUniquenessChecks(",
            $"        ref List<UniquenessCheck<{entityClassName}>>? checks",
            "    ) => CollectCustomUniquenessChecks(ref checks);",
            string.Empty,
            "    /// <summary>Extension point for adding user-defined uniqueness checks (add delegates to the list in a partial implementation; while unimplemented the call is erased at no cost).</summary>",
            "    partial void CollectCustomUniquenessChecks(",
            $"        ref List<UniquenessCheck<{entityClassName}>>? checks",
            "    );",
        ]);

        return string.Join("\n", lines);
    }

    /// <summary>
    /// 制約記述子クラス（<c>{Repository}UniquenessConstraints</c>＝制約テーブル <c>Checks</c> と自己除外
    /// <c>ExcludeSelf</c>）を構築する（制約が 1 件も無いエンティティは呼ばれない）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 記述子は <c>SqlQuery&lt;TEntity&gt;</c> と Entity しか参照しない方言中立のデータなので、契約ファイルへ
    /// 1 回だけ出し、全実装先（2 方言・インメモリ・EF Core）が共有する（従来の実装先ごとのインライン展開を
    /// 置き換える）。等値条件は制約構成列ごとに 1 つずつ <c>Where</c> を重ねる（AND 結合）＝旧インライン版と
    /// 同じ式木の形になり、方言翻訳・EF Core いずれでも結果が変わらない。ラムダは <c>static</c> の
    /// フィールド初期化子＝1 回だけの確保で、照合対象の <c>entity</c> はデリゲート引数として受ける。
    /// </para>
    /// <para>
    /// 自分自身の除外（主キー不一致の <c>Where</c>）は<b>主キーが null を取り得る型（値オブジェクト・string 等）の
    /// とき条件付きで足す</b>。挿入前のエンティティは主キー未設定＝除外すべき行が存在しないため、除外条件そのものを
    /// 付けないのが正しい（付けたままだと「NULL との比較」に依存することになる）。非 NULL の値型（int 等）は
    /// <c>is not null</c> が常に真で警告になるため、除外条件を無条件に連ねる。
    /// </para>
    /// <para>
    /// 可視性は層別出力のとき public（契約＝domain 層のクラスを infrastructure 層の実装が参照するため。
    /// 固定 infra の infra_visibility と同じ規則）・通常は internal。
    /// </para>
    /// </remarks>
    private string BuildUniquenessConstraintsClass(
        Entity entity,
        string entityClassName,
        string repositoryName,
        CSharpPropertyModel keyProperty,
        IReadOnlyList<ResolvedUniqueConstraint> constraints,
        CodeGenerationOptions options
    )
    {
        var visibility = options.LayeredOutput ? "public" : "internal";
        var keyPropertyName = keyProperty.PropertyName;

        // 主キーが null を取り得るか（構成列の NULL 検査と同じ判定規則）
        var keyCanBeNull = keyProperty.IsNullable || keyProperty.IsReferenceType;

        var lines = new List<string>
        {
            $"/// <summary>UNIQUE constraints of the {EscapeForXmlDocSummary(entity.TableName)} table as data, walked by the shared engine (<see cref=\"UniquenessChecker\"/>).</summary>",
            "/// <remarks>",
            "/// The checks are dialect-neutral (they build the same expression trees the per-target inline code used to),",
            "/// which is why the table lives beside the contract and is shared by every implementation target.",
            "/// </remarks>",
            $"{visibility} static class {repositoryName}UniquenessConstraints",
            "{",
            "    /// <summary>The constraint checks, in declaration order.</summary>",
            $"    public static readonly IReadOnlyList<UniquenessConstraintCheck<{entityClassName}>> Checks =",
            $"        new UniquenessConstraintCheck<{entityClassName}>[]",
            "        {",
        };

        foreach (var constraint in constraints)
        {
            // 構成列の値に null を含む組は判定対象外。null を取り得るプロパティ（NULL 許容列・参照型・値オブジェクト）だけを検査する
            var nullChecks = constraint
                .Members.Where(member => member.IsNullable || member.IsReferenceType)
                .Select(member => $"entity.{member.PropertyName} is not null")
                .ToList();

            lines.Add("            new(");
            lines.Add($"                \"{EscapeForCSharpString(constraint.ConstraintName)}\",");
            lines.Add("                new[]");
            lines.Add("                {");
            lines.AddRange(
                constraint.Members.Select(member =>
                    $"                    nameof({entityClassName}.{member.PropertyName}),"
                )
            );
            lines.Add("                },");
            lines.Add(
                nullChecks.Count > 0
                    ? $"                static entity => {string.Join(" && ", nullChecks)},"
                    : "                static entity => true,"
            );
            lines.Add("                static (query, entity) =>");
            lines.Add("                    query");
            lines.AddRange(
                constraint.Members.Select(member =>
                    $"                        .Where(candidate => candidate.{member.PropertyName} == entity.{member.PropertyName})"
                )
            );
            lines.Add("            ),");
        }

        lines.Add("        };");
        lines.Add(string.Empty);

        if (keyCanBeNull)
        {
            lines.AddRange([
                "    /// <summary>Excludes the entity's own row from a candidate query (a row that has no primary key yet - a new row - has no row of its own to exclude).</summary>",
                $"    public static SqlQuery<{entityClassName}> ExcludeSelf(SqlQuery<{entityClassName}> query, {entityClassName} entity) =>",
                $"        entity.{keyPropertyName} is not null",
                $"            ? query.Where(candidate => candidate.{keyPropertyName} != entity.{keyPropertyName})",
                "            : query;",
            ]);
        }
        else
        {
            lines.AddRange([
                "    /// <summary>Excludes the entity's own row from a candidate query.</summary>",
                $"    public static SqlQuery<{entityClassName}> ExcludeSelf(SqlQuery<{entityClassName}> query, {entityClassName} entity) =>",
                $"        query.Where(candidate => candidate.{keyPropertyName} != entity.{keyPropertyName});",
            ]);
        }

        // 記述子は 1 つの値として基底へ渡す（各実装先の override が 1 行で済む）
        lines.AddRange([
            string.Empty,
            "    /// <summary>The constraint table and the self-exclusion as one value (what each repository hands to its base class).</summary>",
            $"    public static readonly UniquenessConstraintSet<{entityClassName}> Set =",
            "        new(Checks, ExcludeSelf);",
        ]);

        lines.Add("}");
        return string.Join("\n", lines);
    }

    // ---- Entity 側（DB 定義の自己記述属性） ----

    /// <summary>
    /// Entity クラスへ刻む <c>[UniqueConstraint(...)]</c> 属性行（制約なしは空文字）を構築する
    /// </summary>
    /// <remarks>
    /// 役割は <c>[DbTableMeta]</c> / <c>[DbColumnMeta]</c> と同じ「DB 定義の自己記述」だが、インメモリ Repository の
    /// 一意制約検査（<c>InMemoryUniqueConstraints.For</c>＝型ごとに 1 回リフレクションで読む）だけは実行時にこの
    /// 属性を参照する（EditModel のコレクション内重複検証は属性でなく生成コードの制約テーブルを使う）。
    /// C# → ErDiagram リバースは列型・説明と同じ経路で UNIQUE 制約をこの属性から復元する。
    /// </remarks>
    private string BuildEntityUniqueConstraintAttributes(Entity entity) =>
        string.Join(
            "\n",
            ResolveUniqueConstraints(entity)
                .Select(constraint =>
                    "[UniqueConstraint("
                    + string.Join(
                        ", ",
                        constraint.Members.Select(member => $"\"{member.PropertyName}\"")
                    )
                    + $", Name = \"{EscapeForCSharpString(constraint.ConstraintName)}\""
                    // 論理の一意制約だけに印を付ける（インメモリはこの印のある制約で書き込みを断らない）
                    + (constraint.IsLogical ? ", IsLogical = true" : string.Empty)
                    + ")]"
                )
        );

    // ---- EditModel 側（コレクション内重複検証の制約テーブル・DB 照合糖衣） ----

    /// <summary>1 EditModel 分の重複検証ブロック（制約テーブル・Repository へ問い合わせるメソッド・条件付き固定メンバーの発火有無）</summary>
    /// <param name="RepositoryFaceName">メソッドが受ける Repository の契約面の型名（契約面が無ければ空文字）</param>
    private sealed record EditModelUniquenessBlocks(
        string ConstraintsBlock,
        string ValidationBlock,
        string RepositoryFaceName,
        bool HasUniqueConstraints
    );

    /// <summary>
    /// EditModel の重複検証ブロック（制約テーブルの override と、Repository へ問い合わせる
    /// <c>ValidateUniquenessAsync</c>・<c>CheckReferencesAsync</c>）を構築する
    /// </summary>
    /// <param name="entity">対象エンティティ</param>
    /// <param name="options">生成オプション</param>
    /// <param name="typeNames">EditModel のクラスの式に書く型の名前</param>
    private EditModelUniquenessBlocks BuildEditModelUniquenessBlocks(
        Entity entity,
        CodeGenerationOptions options,
        ExpressionTypeNames typeNames
    )
    {
        // 配列列を含む制約は EditModel 側の検証から外す（下記 IsEditableConstraint の理由）
        var constraints = ResolveUniqueConstraints(entity, IsEditableConstraint);

        // Repository へ問い合わせるメソッドは Repository 契約面（単一主キーが前提）が生成されるエンティティにだけ出せる
        var hasRepositoryFace =
            options.GeneratesRepositoryContract && RepositoryEntity.HasSinglePrimaryKey(entity);
        var faceName = hasRepositoryFace
            ? ResolveEditModelRepositoryFaceName(entity, options)
            : string.Empty;

        return new EditModelUniquenessBlocks(
            constraints.Count > 0
                ? BuildEditModelConstraintsTable(entity, constraints, options)
                : string.Empty,
            hasRepositoryFace
                ? BuildEditModelValidateUniquenessMethod(entity, faceName, typeNames)
                    + "\n\n"
                    + BuildEditModelCheckReferencesMethod(entity, faceName)
                : string.Empty,
            faceName,
            constraints.Count > 0
        );
    }

    /// <summary>EditModel の Repository へ問い合わせるメソッドが受ける契約面の型名（リモート面を生成するときはリモート面）</summary>
    /// <remarks>
    /// 契約面の切り替えは Stream アクセサのファイル糖衣と同じ規則（リモート面 ON なら契約はリモート面へ移設される）。
    /// 生成クラスが実装する <c>IEditModelRepositoryChecks&lt;TRepository&gt;</c> の型引数も同じ名前を使う。
    /// </remarks>
    private string ResolveEditModelRepositoryFaceName(Entity entity, CodeGenerationOptions options)
    {
        var repositoryName = ToRepositoryName(_nameConverter.ToEntityClassName(entity.TableName));

        return options.GeneratesRemoteContracts
            ? $"I{repositoryName}RemoteRepository"
            : $"I{repositoryName}Repository";
    }

    /// <summary>
    /// コレクション内重複検証の入力となる制約テーブル（<c>_uniquenessConstraints</c> と
    /// <c>UniquenessConstraints</c> の override）を構築する
    /// </summary>
    /// <remarks>
    /// 値アクセサはコンパイル済みのラムダ（1 呼び出しで構成列の値を配列で返す）で、検証時のリフレクションは無い。
    /// 読むのは確定値プロパティ（バインディング文字列ではない）で、DB 照合・DDL と同じ値の組を比較する。
    /// テーブルは <c>static readonly</c> の 1 回構築で、インスタンスごとの再構築は起きない。
    /// 除外した無制限バイナリ列は、<see cref="EditModelConstraintValue"/> の形で読む。
    /// </remarks>
    private string BuildEditModelConstraintsTable(
        Entity entity,
        IReadOnlyList<ResolvedUniqueConstraint> constraints,
        CodeGenerationOptions options
    )
    {
        var editModelClassName = _nameConverter.ToEditModelClassName(entity.TableName);

        var lines = new List<string>
        {
            $"    /// <summary>UNIQUE constraints of the {EscapeForXmlDocSummary(entity.TableName)} table, with compiled accessors for their member values (input of the duplicate check inside a collection).</summary>",
            "    private static readonly IReadOnlyList<EditModelUniquenessConstraint> _uniquenessConstraints =",
            "        new EditModelUniquenessConstraint[]",
            "        {",
        };

        foreach (var constraint in constraints)
        {
            var names = string.Join(
                ", ",
                constraint.Members.Select(member => $"nameof({member.PropertyName})")
            );

            lines.Add("            new(");
            lines.Add($"                \"{EscapeForCSharpString(constraint.ConstraintName)}\",");
            lines.Add($"                new[] {{ {names} }},");

            // 構成列 1 つなら 1 行に収まる。複数列は 1 行 1 値へ展開して行の伸びを抑える
            if (constraint.Members.Count == 1)
            {
                lines.Add(
                    $"                static model => new object?[] {{ {EditModelConstraintValue(constraint.Members[0], editModelClassName, options)} }}"
                );
            }
            else
            {
                lines.Add("                static model =>");
                lines.Add("                    new object?[]");
                lines.Add("                    {");
                lines.AddRange(
                    constraint.Members.Select(member =>
                        $"                        {EditModelConstraintValue(member, editModelClassName, options)},"
                    )
                );
                lines.Add("                    }");
            }

            lines.Add("            ),");
        }

        lines.AddRange([
            "        };",
            string.Empty,
            "    /// <inheritdoc />",
            "    public override IReadOnlyList<EditModelUniquenessConstraint> UniquenessConstraints =>",
            "        _uniquenessConstraints;",
        ]);

        return string.Join("\n", lines);
    }

    /// <summary>コレクション内重複検証が比べる、構成列 1 つの値の式</summary>
    /// <remarks>
    /// <para>
    /// 除外した無制限バイナリ列は、取得すると null か空になる。その値で比べると、保存した行どうしが同じ値に見えるので、
    /// 新規でない行の null か空は null と答える（null を含む組は比べない）。新規の行の値は、入力した値なので
    /// そのまま比べる。
    /// </para>
    /// <para>
    /// 新規でない行に値があるときは、<c>WithUnboundedBinary()</c> で読んだ値と入れ直した値を見分けられないので、
    /// どちらも比べる（入れ直した値は、更新が書かずに断る）。
    /// </para>
    /// </remarks>
    /// <param name="member">構成列の生成プロパティ</param>
    /// <param name="editModelClassName">EditModel のクラス名</param>
    /// <param name="options">生成オプション</param>
    private static string EditModelConstraintValue(
        CSharpPropertyModel member,
        string editModelClassName,
        CodeGenerationOptions options
    )
    {
        var value = $"(({editModelClassName})model).{member.PropertyName}";

        if (!options.ExcludeUnboundedBinaryColumns || !member.IsUnboundedBinary)
        {
            return value;
        }

        // 除外する列の型は byte[] か、それを包む値オブジェクト
        var length = member.TypeName.TrimEnd('?') == "byte[]" ? "Length" : "Value.Length";

        // 取得していない値は、比べる材料にしない
        return $"model.IsAdded || {value} is {{ {length}: > 0 }} ? {value} : null";
    }

    /// <summary>DB 照合糖衣 <c>ValidateUniquenessAsync</c>（EditModel の現在値から Entity を組んで Repository へ問い合わせる）を構築する</summary>
    private string BuildEditModelValidateUniquenessMethod(
        Entity entity,
        string faceName,
        ExpressionTypeNames typeNames
    )
    {
        var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
        // nameof の先頭は、型より先に同じ名前の入力欄に当たる（new の後ろは型だけが来るので単純名でよい）
        var entityTypeName = typeNames.OfEntity(entityClassName);

        // EditModel が持つ列（配列列・inet の列は持たない）。照合用の Entity へは全部写す＝カスタムチェック
        // （CollectCustomUniquenessChecks）は構成列以外の列も読むため、構成列と主キーだけだと既定値で判定させてしまう
        var editModelColumns = entity
            .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
            .Select(column => (Column: column, Property: BuildProperty(column)))
            .ToList();

        // Entity が値を運べない列＝EditModel に載らない列（静的）と、未入力の値型の列（実行時）。その列を含む違反は
        // 照合した値がユーザーの入力でないので捨てる（ほかの制約は照合する）
        var excludedNames = entity
            .Columns.Where(IsExcludedFromEditModelColumn)
            .Select(column =>
                $"nameof({entityTypeName}.{_nameConverter.ToPropertyName(column.Name)})"
            )
            .ToList();
        // 写さずに置くと Entity の初期値で照合される列＝値型（CLR 既定値）と、NOT NULL の文字列・バイナリ
        // （初期化子の空文字列・空配列）。値オブジェクトの初期化子は null なので、写さなければ照合されない
        var valueTypeNames = editModelColumns
            .Where(pair =>
                !pair.Property.IsNullable
                && (
                    !pair.Property.IsReferenceType || pair.Property.TypeName is "string" or "byte[]"
                )
            )
            .Select(pair => pair.Property.PropertyName)
            .ToList();

        var lines = new List<string>
        {
            "    /// <summary>",
            "    /// Checks this edit model's confirmed values against the database through the repository and registers duplicate-value errors (returns <see cref=\"UniquenessCheckResult.Unique\"/> when there are no violations).",
            "    /// </summary>",
            "    /// <remarks>",
            "    /// The duplicate-value errors registered by the previous call are cleared first, so re-checking never leaves stale errors (only the ones this check registered:",
            "    /// what the check among the siblings reported stays). Rows that share the primary key are excluded,",
            "    /// so the same call is correct for both insert and update (a model whose key is not set yet excludes nothing). The result is advisory only: the definitive guarantee is the database's own UNIQUE constraint (TOCTOU).",
            "    /// Every confirmed value is copied onto the entity, so a custom check sees the whole row. A constraint that includes a property with no input that the entity cannot leave empty (a value type, or a text or binary column that is not nullable),",
            "    /// or a property the edit model does not have, is not checked (the entity would carry a value nobody entered); the other constraints are.",
            "    /// When a confirmed value is edited, the model is reloaded, or another check starts while the call is awaiting, what the query found is about values the model no longer holds:",
            "    /// nothing is registered and the call returns <see cref=\"UniquenessCheckResult.NotConfirmed\"/>, meaning that the current values were not confirmed unique. Run the check again after the last edit, before saving.",
            "    /// A model marked for removal returns <see cref=\"UniquenessCheckResult.Unique\"/> without a query: only its key reaches the save.",
            "    /// The errors are registered after the await, which puts them on a thread pool thread rather than the caller's, and ErrorsChanged fires there too.",
            "    /// A WPF binding marshals that back to the UI thread by itself, so the ordinary case needs nothing; a subscriber that updates UI state directly has to marshal it at the call site.",
            "    /// </remarks>",
            "    /// <param name=\"repository\">The repository used for the check.</param>",
            "    /// <param name=\"cancellationToken\">The cancellation token.</param>",
            "    public Task<UniquenessCheckResult> ValidateUniquenessAsync(",
            $"        {faceName} repository,",
            "        CancellationToken cancellationToken = default",
            "    )",
            "    {",
            "        // Properties whose values the entity cannot carry: findings that name any of them are dropped.",
            excludedNames.Count == 0
                ? "        var uncheckedProperties = new List<string>();"
                : $"        var uncheckedProperties = new List<string> {{ {string.Join(", ", excludedNames)} }};",
        };

        // これらの列は「未入力」を Entity へ写せない（プロパティが非 null 型のため、写さずに置くと既定値 0 や
        // 空文字列のまま照合される）。未入力ならその列を含む違反を捨てる
        foreach (var propertyName in valueTypeNames)
        {
            lines.AddRange([
                string.Empty,
                $"        if ({propertyName} is null)",
                "        {",
                $"            uncheckedProperties.Add(nameof({entityTypeName}.{propertyName}));",
                "        }",
            ]);
        }

        lines.AddRange([string.Empty, $"        var entity = new {entityClassName}();"]);

        // 未入力（null）の列は写さない＝Entity の初期値のまま
        foreach (var (_, property) in editModelColumns)
        {
            var propertyName = property.PropertyName;

            lines.AddRange([
                string.Empty,
                $"        if ({propertyName} is {{ }} resolved{propertyName})",
                "        {",
                $"            entity.{propertyName} = resolved{propertyName};",
                "        }",
            ]);
        }

        lines.AddRange([
            string.Empty,
            "        return CheckDatabaseUniquenessAsync(repository, entity, uncheckedProperties, cancellationToken);",
            "    }",
        ]);

        return string.Join("\n", lines);
    }

    /// <summary>参照の事前チェック <c>CheckReferencesAsync</c>（保存先の行の値から Entity を組んで Repository へ問い合わせる）を構築する</summary>
    /// <remarks>
    /// <para>
    /// Entity は確定値でなく、読み込んだときに覚えた保存先の行の値（基底の <c>TryGetStoredValue</c>）から組む。
    /// 参照する行が持つのは保存先の主キー・代替キーの値で、編集した値はまだ保存先に無いため。
    /// EditModel が持つ列は全部写す（参照チェックの記述子は代替キーの列も読み、利用者のフック
    /// <c>CollectCustomReferenceChecks</c> はどの列も読む）。覚えた値が null の列は写さず、Entity の初期値のまま置く。
    /// </para>
    /// <para>
    /// 基底のメンバーは <c>base.</c> で修飾して呼ぶ。生成クラスのプロパティ名は列名から決まり、同じ名前の列があると
    /// 修飾しない呼び出しはプロパティを指してコンパイルできない（基底だけのメンバーは固定メンバーの名簿に載せない）。
    /// </para>
    /// </remarks>
    private string BuildEditModelCheckReferencesMethod(Entity entity, string faceName)
    {
        var entityClassName = _nameConverter.ToEntityClassName(entity.TableName);
        var properties = entity
            .Columns.Where(column => !IsExcludedFromEditModelColumn(column))
            .Select(column => BuildProperty(column))
            .ToList();

        var lines = new List<string>
        {
            "    /// <summary>",
            "    /// Asks the repository which rows reference the stored row this edit model was loaded from (an empty list, without a query, when the model does not stand for a stored row).",
            "    /// </summary>",
            "    /// <remarks>",
            "    /// The entity sent to the repository carries the values of the stored row - the values the mapper loaded, or the ones read back after the last save or AcceptChanges - not the confirmed values:",
            "    /// the rows that reference this one hold the stored key and alternate keys, and an edit of them has not reached the store yet. Every column the edit model has is copied, so a custom reference check sees the whole stored row.",
            "    /// A model created with new and never loaded, a new row, and a row whose deletion was saved ask nothing. A model marked for removal is asked as usual: that is the row whose references matter before the deletion is saved.",
            "    /// The result is returned as the repository returns it and nothing is registered on the model; an exception or a cancellation of the query propagates.",
            "    /// </remarks>",
            "    /// <param name=\"repository\">The repository used for the check.</param>",
            "    /// <param name=\"cancellationToken\">The cancellation token.</param>",
            "    public Task<IReadOnlyList<ForeignKeyReference>> CheckReferencesAsync(",
            $"        {faceName} repository,",
            "        CancellationToken cancellationToken = default",
            "    ) =>",
            "        base.CheckStoredReferencesAsync(",
            "            repository,",
            "            () =>",
            "            {",
            $"                var entity = new {entityClassName}();",
        };

        foreach (var property in properties)
        {
            var propertyName = property.PropertyName;

            lines.AddRange([
                string.Empty,
                $"                if (base.TryGetStoredValue(nameof({propertyName}), out {property.TypeName} stored{propertyName}))",
                "                {",
                $"                    entity.{propertyName} = stored{propertyName};",
                "                }",
            ]);
        }

        lines.AddRange([
            string.Empty,
            "                return entity;",
            "            },",
            "            cancellationToken",
            "        );",
        ]);

        return string.Join("\n", lines);
    }
}
