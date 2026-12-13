using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using QuickER.CodeReverse.CSharp.Resources;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.CodeReverse.CSharp;

/// <summary>
/// QuickER が <c>IncludeDataAnnotations</c> ON で生成した C# コードを Roslyn の構文解析のみ
/// （コンパイル・アセンブリ読込なし）で解析し、<see cref="ErDiagram"/> の意味モデルへ復元する
/// </summary>
/// <remarks>
/// <para>
/// 解析対象は <c>[Table]</c> を持つクラスのみ。インフラクラス（基底・属性定義・Repository・EditModel・
/// Mapper・DbContext）は <c>[Table]</c> を持たないため無視される。復元できる列が 1 つも無いテーブルも
/// 「列ゼロのテーブル」として取り込み、警告で通知する（テーブルごと落とすと、そのテーブルを端点に持つ
/// リレーションまで無告知で消えるため）。
/// </para>
/// <para>
/// 復元マッピング:
/// <list type="bullet">
///   <item>テーブル名＝<c>[Table("...")]</c>・列名＝<c>[Column("...")]</c></item>
///   <item>型＝<c>[DbColumnMeta]</c> の方言中立トークン → <see cref="CanonicalTypeToken.TryParse"/> →
///     対象方言の <see cref="ITypeCatalog.TryFormat"/> でネイティブ型へ（展開不能なトークンは警告してトークン文字列をそのまま採用）。
///     <c>NativeType</c> 名前付き引数（生成側が「トークン経由では綴りが変わる列」にだけ刻む元の型表記）があり、
///     それを対象方言で解析した正規型がトークンの正規型と一致するときは、そちらを採って綴りごと復元する</item>
///   <item>PK＝<c>[Key]</c>・NULL 許容＝プロパティ型が <c>?</c> 付き（<see cref="NullableTypeSyntax"/>）。
///     生成コードは <c>#nullable enable</c> のもと NULL 許容列を型の <c>?</c> として必ず表すため、値型・参照型・VO の全ケースで型構文が正。
///     主キーの列は <c>?</c> が付いていても NOT NULL（<see cref="ColumnNullability.AllowsNull"/>）</item>
///   <item>説明＝<c>[DbColumnMeta].Description</c> / <c>[DbTableMeta].Description</c></item>
///   <item>UNIQUE 制約＝クラスレベルの <c>[UniqueConstraint("PropA", "PropB", Name = "UQ_…")]</c>
///     （プロパティ名 → 同クラスの <c>[Column]</c> → 復元済み列 Id へ逆写像。構成列が解決できない制約は制約ごとスキップ＋警告）。
///     名前付き引数 <c>IsLogical = true</c> は論理の一意制約（<see cref="UniqueConstraint.IsLogical"/>）</item>
///   <item>リレーション＝<c>[NavigationReference]</c>（端点 4 つ組で双方向の重複を一意化）＋
///     名前付き引数 <c>ConstraintName</c> / <c>OnDelete</c> / <c>OnUpdate</c> による外部キーメタデータ。
///     名前付き引数 <c>IsLogical = true</c> はどちらかの側にあれば論理のリレーション（<see cref="Relationship.IsLogical"/>）、
///     子の側のナビゲーション（<c>isParentReference</c> が <c>false</c>）の <c>cascade</c> が <c>false</c> なら
///     グラフ保存の対象にしないリレーション（<see cref="Relationship.ExcludeFromGraphSave"/>）</item>
///   <item>同期の対象にしない印＝クラスレベルの <c>[ExcludedFromSync]</c>（属性があれば <see cref="Entity.ExcludeFromSync"/>。
///     リテラルの属性だけから読み、継承・ほかの partial の宣言からは推し量らない）</item>
/// </list>
/// </para>
/// <para>
/// <b>UNIQUE 制約はコードが正本</b>＝属性が 1 つも無いコードは「制約なし」として復元する（現在図からの温存はしない）。
/// 属性が無いことは「旧バージョンで生成したコード」と「制約を持たないテーブル」を区別できず、温存すると
/// コード上で削除した制約が消せなくなるため（外部キーメタデータは <c>[NavigationReference]</c> に「未指定」を
/// 表現できるので、そちらだけ <see cref="ReverseMergePostProcessor"/> が未指定分を温存する）。
/// </para>
/// <para>
/// 制約名の往復には非対称がある: 図で名前を持たない制約（<see cref="UniqueConstraint.Name"/> が <c>null</c>）でも
/// 生成コードには合成名（<see cref="UniqueConstraint.SynthesizeName"/>）が刻まれるため、復元後は実名を持つ。
/// 合成規則は決定的で DDL 上の制約名も同じになるため、意味の変化はない。
/// </para>
/// </remarks>
public sealed class CSharpReverseParser
{
    /// <summary>メッセージへ載せる構文エラーの最大件数（調査の足がかりに足りる先頭数件のみ）</summary>
    private const int MaxReportedSyntaxErrors = 5;

    /// <summary><c>[NavigationReference]</c> のコンストラクタ引数名（宣言順。<c>name:</c> 形式の照合に使う）</summary>
    private static readonly string[] NavigationParameterNames =
    [
        "principalTable",
        "principalColumn",
        "dependentTable",
        "dependentColumn",
        "isCollection",
        "cascade",
        "isParentReference",
    ];

    /// <summary>C# ソース文字列を構文解析し、意味モデルへ復元する</summary>
    /// <param name="sourceText">解析対象の C# ソース（QuickER 生成の本体 .g.cs）</param>
    /// <param name="typeCatalog">型トークンをネイティブ型へ展開する対象方言の型カタログ</param>
    /// <param name="limit">
    /// 名前の無い外部キーに付ける名前（<see cref="ConstraintNames.NameUnnamedForeignKeys"/>）に使う識別子の長さの上限＝
    /// 復元した図の対象 DBMS の上限（<paramref name="typeCatalog"/> と同じ方言。経路は <see cref="ConstraintNames"/> の XmlDoc）
    /// </param>
    /// <exception cref="CodeReverseException">
    /// ソースに構文エラーがある場合、または解析対象クラスが 1 件も無い場合（いずれも案内メッセージ付き）
    /// </exception>
    public CodeReverseResult Parse(
        string sourceText,
        ITypeCatalog typeCatalog,
        IdentifierLengthLimit limit
    )
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(typeCatalog);

        var tree = CSharpSyntaxTree.ParseText(sourceText);

        // 構文エラーは警告ではなく致命扱いで中断する。Roslyn は不正な入力でもエラー回復して部分木を
        // 返すため、検査せずに続行すると「途中で切れたソース（コピペ欠け・コンフリクトマーカー残り等）」
        // から列が黙って欠落した図ができてしまう。欠落範囲は原理的に不定で「何が欠けたか」を列挙できない
        // ため、警告に留めても利用者は取りこぼしを判断できない（名前付きクエリの「未宣言パラメータ＝拒否」
        // と同じ線引き）。
        var syntaxErrors = tree.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (syntaxErrors.Count > 0)
        {
            throw new CodeReverseException(FormatSyntaxErrorMessage(syntaxErrors));
        }

        var root = tree.GetRoot();
        var warnings = new List<string>();

        var allClasses = root.DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();
        // 解析対象クラス（[Table] を持つクラス）を抽出する
        var targetClasses = allClasses.Where(IsReverseTarget).ToList();

        if (targetClasses.Count == 0)
        {
            throw new CodeReverseException(Strings.Reverse_NoTargetClasses);
        }

        WarnAboutSplitPartialDeclarations(allClasses, targetClasses, warnings);

        // 先にエンティティ・列を復元し、テーブル名 → (列名 → 列) の索引を作る（リレーション解決に使う）
        var entities = new List<Entity>();
        var columnsByTable = new Dictionary<string, Dictionary<string, Column>>(
            SchemaNames.Comparer
        );
        var entityByTable = new Dictionary<string, Entity>(SchemaNames.Comparer);
        var navigations = new List<NavigationInfo>();
        var tablesWithPrimaryKeyOrder = new HashSet<string>(SchemaNames.Comparer);

        foreach (var classDecl in targetClasses)
        {
            var tableName = GetAttributeStringArgument(classDecl.AttributeLists, "Table", 0);

            // 名前が文字列リテラルでない [Table]（定数の参照・nameof）は読めない。表が黙って消えないようクラスを名指しする
            if (tableName is null)
            {
                warnings.Add(
                    string.Format(Strings.Reverse_TableNameUnreadable, classDecl.Identifier.Text)
                );

                continue;
            }

            var entity = new Entity
            {
                TableName = tableName,
                Description =
                    GetAttributeNamedArgument(
                        classDecl.AttributeLists,
                        "DbTableMeta",
                        "Description"
                    ) ?? string.Empty,
                // 同期の対象にしない印は属性があるかだけで読む（引数を持たない。名前は単純名で照合）
                ExcludeFromSync = HasAttribute(classDecl.AttributeLists, "ExcludedFromSync"),
            };

            var columnIndex = new Dictionary<string, Column>(SchemaNames.Comparer);
            // UNIQUE 制約の構成列は「C# プロパティ名」で書かれているため、逆写像用の索引を作る
            var columnsByPropertyName = new Dictionary<string, Column>(StringComparer.Ordinal);

            foreach (var property in classDecl.Members.OfType<PropertyDeclarationSyntax>())
            {
                // ナビゲーション（[NavigationReference]）はリレーション復元で別途扱う
                if (HasAttribute(property.AttributeLists, "NavigationReference"))
                {
                    var nav = TryReadNavigation(property.AttributeLists);

                    if (nav is null)
                    {
                        // 端点を読めない属性（引数不足・非リテラル・name: 形式で並べ替え）は、
                        // リレーションが黙って消えないよう属性の所在を名指しして通知する
                        warnings.Add(
                            string.Format(
                                Strings.Reverse_NavigationUnreadable,
                                tableName,
                                property.Identifier.Text
                            )
                        );
                    }
                    else
                    {
                        navigations.Add(nav);
                    }

                    continue;
                }

                // 列（[Column]）のみを対象にする
                if (!HasAttribute(property.AttributeLists, "Column"))
                {
                    continue;
                }

                var column = TryReadColumn(property, tableName, typeCatalog, warnings);

                if (column is null)
                {
                    continue;
                }

                // 同名列は受け入れたうえで衝突を通知する（辞書は後勝ち・列リストは両方積む）。
                // 黙って受け入れると、DDL 生成で初めて落ちる図が無告知で出来上がる
                if (columnIndex.ContainsKey(column.Name))
                {
                    warnings.Add(
                        string.Format(Strings.Reverse_DuplicateColumn, tableName, column.Name)
                    );
                }

                entity.Columns.Add(column);
                columnIndex[column.Name] = column;
                columnsByPropertyName[property.Identifier.Text] = column;
            }

            // クラスレベルの [UniqueConstraint]（AllowMultiple）を列 Id へ逆写像して復元する
            entity.UniqueConstraints.AddRange(
                ReadUniqueConstraints(classDecl, tableName, columnsByPropertyName, warnings)
            );

            // 主キーの順序（宣言順と食い違うときだけ [DbTableMeta] に載る）を列 Id へ逆写像する
            if (ReadPrimaryKeyOrder(classDecl, tableName, entity, columnsByPropertyName, warnings))
            {
                tablesWithPrimaryKeyOrder.Add(tableName);
            }

            // 列を 1 つも復元できなかったテーブルも、存在だけは保って取り込む（テーブルごと消すと
            // そのテーブルを端点に持つリレーションまで道連れになり、消えたことが伝わらない）
            if (entity.Columns.Count == 0)
            {
                warnings.Add(string.Format(Strings.Reverse_TableWithoutColumns, tableName));
            }

            // 同名テーブルも受け入れたうえで衝突を通知する（索引は後勝ち・エンティティは両方積む）
            if (entityByTable.ContainsKey(tableName))
            {
                warnings.Add(string.Format(Strings.Reverse_DuplicateTable, tableName));
            }

            entities.Add(entity);
            columnsByTable[tableName] = columnIndex;
            entityByTable[tableName] = entity;
        }

        // 読める [Table] が 1 つも無ければ、空の図を返さずに対象クラス 0 件と同じ案内で止める
        // （読めなかったクラスは警告で名指し済みだが、例外では警告を返せないので案内の文だけにする）
        if (entities.Count == 0)
        {
            throw new CodeReverseException(Strings.Reverse_NoTargetClasses);
        }

        var (relationships, relationshipMetadata) = BuildRelationships(
            navigations,
            entityByTable,
            columnsByTable,
            warnings
        );

        // 同じ親子の組に名前の無い外部キーが 2 本あると既定名が重なり、DDL の 2 本目が失敗する。
        // ふさがっている側にだけ一意な名前を付ける（ここで付けた名前は RelationshipMetadata に載らない＝
        // 「コードが指定した名前」ではないので、GUI のマージ取込では現在図の名前による補完が勝つ）
        ConstraintNames.NameUnnamedForeignKeys(entities, relationships, limit);

        return new CodeReverseResult
        {
            Entities = entities,
            Relationships = relationships,
            RelationshipMetadata = relationshipMetadata,
            TablesWithPrimaryKeyOrder = tablesWithPrimaryKeyOrder,
            Warnings = warnings,
        };
    }

    /// <summary>
    /// クラスレベルの <c>[UniqueConstraint]</c> を、構成プロパティ名 → 復元済み列 Id へ逆写像して復元する
    /// </summary>
    /// <remarks>
    /// 構成列が 1 つでも解決できない制約（型メタ欠落でスキップされた列を含む・プロパティ名が文字列リテラルでない）と、
    /// 構成 0 件の制約は、縮めて別の意味の制約に変質させないよう <b>制約ごと</b> スキップし、非致命の警告で通知する。
    /// 制約名は名前付き引数 <c>Name</c> が正本で、未指定・空文字は <c>null</c>（＝生成時に合成）として復元する。
    /// </remarks>
    private static List<UniqueConstraint> ReadUniqueConstraints(
        ClassDeclarationSyntax classDecl,
        string tableName,
        IReadOnlyDictionary<string, Column> columnsByPropertyName,
        List<string> warnings
    )
    {
        var constraints = new List<UniqueConstraint>();

        foreach (var attribute in FindAttributes(classDecl.AttributeLists, "UniqueConstraint"))
        {
            var positional =
                attribute
                    .ArgumentList?.Arguments.Where(argument => argument.NameEquals is null)
                    .ToList()
                ?? [];

            if (positional.Count == 0)
            {
                warnings.Add(string.Format(Strings.Reverse_UniqueConstraintEmpty, tableName));

                continue;
            }

            var columnIds = new List<Guid>(positional.Count);
            var complete = true;

            foreach (var argument in positional)
            {
                // 文字列リテラル以外（nameof・定数参照など）は構文解析だけでは解決できない
                var propertyName = ReadStringLiteral(argument);

                if (
                    propertyName is null
                    || !columnsByPropertyName.TryGetValue(propertyName, out var column)
                )
                {
                    warnings.Add(
                        string.Format(
                            Strings.Reverse_UniqueConstraintMemberUnresolved,
                            tableName,
                            propertyName ?? argument.Expression.ToString()
                        )
                    );
                    complete = false;

                    break;
                }

                columnIds.Add(column.Id);
            }

            if (!complete)
            {
                continue;
            }

            constraints.Add(
                new UniqueConstraint
                {
                    Name = NullIfBlank(ReadNamedArgument(attribute, "Name")),
                    ColumnIds = columnIds,
                    IsLogical = ReadNamedTrue(attribute, "IsLogical"),
                }
            );
        }

        return constraints;
    }

    /// <summary>
    /// <c>[DbTableMeta]</c> の <c>PrimaryKeyOrder</c>（主キーのプロパティ名を主キーの順に並べた配列）を読み、
    /// 主キーの順序（<see cref="Entity.PrimaryKeyColumnIds"/>）を復元する
    /// </summary>
    /// <returns>
    /// 引数が書かれていたか（妥当かどうかは問わない＝GUI マージで「コードが指定していた」ことを伝えるため）
    /// </returns>
    /// <remarks>
    /// <para>
    /// 生成側は主キーの実効順が列の宣言順と食い違うテーブルにだけ、主キー全列を実効順で書く。
    /// したがって引数が無ければ従来どおり宣言順で、引数があるのに次のどれかに当たるものは
    /// 手で壊された印として<b>順序を採らずに警告</b>し、宣言順へ戻す:
    /// 未知のプロパティ名・主キー（<c>[Key]</c>）でない列・同じ名前の重複・主キー列の過不足。
    /// 部分的な指定を併合規則で「それらしく」受けることはしない（生成側が出す形ではないため）。
    /// </para>
    /// <para>
    /// 配列は <c>new[] { … }</c> / <c>new string[] { … }</c> / <c>[ … ]</c>（コレクション式）のどれでも受ける。
    /// 要素が文字列リテラルでなければ（<c>nameof</c>・定数参照など）構文解析だけでは解決できないので不整合として扱う。
    /// </para>
    /// </remarks>
    private static bool ReadPrimaryKeyOrder(
        ClassDeclarationSyntax classDecl,
        string tableName,
        Entity entity,
        IReadOnlyDictionary<string, Column> columnsByPropertyName,
        List<string> warnings
    )
    {
        var argument = FindAttribute(classDecl.AttributeLists, "DbTableMeta")
            ?.ArgumentList?.Arguments.FirstOrDefault(candidate =>
                string.Equals(
                    candidate.NameEquals?.Name.Identifier.Text,
                    "PrimaryKeyOrder",
                    StringComparison.Ordinal
                )
            );

        if (argument is null)
        {
            return false;
        }

        var columnIds = ResolvePrimaryKeyOrder(
            ReadStringArray(argument.Expression),
            entity,
            columnsByPropertyName
        );

        if (columnIds is null)
        {
            warnings.Add(
                string.Format(
                    Strings.Reverse_PrimaryKeyOrderMismatch,
                    tableName,
                    argument.Expression.ToString()
                )
            );
        }
        else
        {
            entity.PrimaryKeyColumnIds = columnIds;
        }

        return true;
    }

    /// <summary>
    /// 主キーのプロパティ名の並びを列 Id の並びへ解決する（主キー列とちょうど一致しなければ <c>null</c>）
    /// </summary>
    private static List<Guid>? ResolvePrimaryKeyOrder(
        IReadOnlyList<string>? propertyNames,
        Entity entity,
        IReadOnlyDictionary<string, Column> columnsByPropertyName
    )
    {
        if (propertyNames is null)
        {
            return null;
        }

        var columnIds = new List<Guid>(propertyNames.Count);

        foreach (var propertyName in propertyNames)
        {
            // 未知のプロパティ名・主キーでない列・重複は、どれも主キーの順序として成り立たない
            if (
                !columnsByPropertyName.TryGetValue(propertyName, out var column)
                || !column.IsPrimaryKey
                || columnIds.Contains(column.Id)
            )
            {
                return null;
            }

            columnIds.Add(column.Id);
        }

        // 過不足: 載っていない主キー列がある（生成側は常に主キー全列を書く）
        return columnIds.Count == entity.Columns.Count(column => column.IsPrimaryKey)
            ? columnIds
            : null;
    }

    /// <summary>
    /// 配列の式（<c>new[] { … }</c> / <c>new string[] { … }</c> / <c>[ … ]</c>）から文字列リテラルの要素を読む
    /// </summary>
    /// <returns>全要素が文字列リテラルなら並び、そうでなければ <c>null</c></returns>
    private static List<string>? ReadStringArray(ExpressionSyntax expression)
    {
        IEnumerable<ExpressionSyntax?>? elements = expression switch
        {
            ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray
                .Initializer
                .Expressions,
            ArrayCreationExpressionSyntax array => array.Initializer?.Expressions,
            CollectionExpressionSyntax collection => collection.Elements.Select(element =>
                (element as ExpressionElementSyntax)?.Expression
            ),
            _ => null,
        };

        if (elements is null)
        {
            return null;
        }

        var values = new List<string>();

        foreach (var element in elements)
        {
            if (
                element is not LiteralExpressionSyntax literal
                || !literal.IsKind(SyntaxKind.StringLiteralExpression)
            )
            {
                return null;
            }

            values.Add(literal.Token.ValueText);
        }

        return values;
    }

    /// <summary>
    /// 構文エラーの先頭数件（<see cref="MaxReportedSyntaxErrors"/>）を「行・列・診断 ID・本文」で整形し、
    /// どこを直せばよいか追える案内メッセージを組み立てる
    /// </summary>
    private static string FormatSyntaxErrorMessage(IReadOnlyList<Diagnostic> syntaxErrors)
    {
        var details = syntaxErrors
            .Take(MaxReportedSyntaxErrors)
            .Select(error =>
            {
                // Roslyn の行・列は 0 起点のため、エディタ表示に合わせて 1 起点へ直す
                var position = error.Location.GetLineSpan().StartLinePosition;

                return string.Format(
                    Strings.Reverse_SyntaxErrorDetail,
                    position.Line + 1,
                    position.Character + 1,
                    error.Id,
                    error.GetMessage()
                );
            });

        return string.Format(
            Strings.Reverse_SyntaxErrors,
            syntaxErrors.Count,
            string.Join(" / ", details)
        );
    }

    /// <summary>クラスが解析対象か（<c>[Table]</c> を持つか）</summary>
    /// <remarks>
    /// <c>[Table]</c> は生成物ではエンティティクラスにしか付かない（EditModel / Mapper / Repository /
    /// DbContext には出ない）ため、これだけで十分に絞れる。かつては「<c>[DbColumnMeta]</c> 付きの列を
    /// 1 つ以上持つこと」も条件にしていたが、型カタログが解析できない verbatim 型（Oracle の
    /// <c>SDO_GEOMETRY</c>・PostgreSQL の配列型など）だけで出来た小さなマスタ表がテーブルごと・
    /// 関連リレーションごと警告 0 件で消えるため、条件から外した（列ゼロは <see cref="Parse"/> が警告する）。
    /// </remarks>
    private static bool IsReverseTarget(ClassDeclarationSyntax classDecl) =>
        HasAttribute(classDecl.AttributeLists, "Table");

    /// <summary>
    /// 同一ファイル内で partial 宣言が分かれたクラスについて、<c>[Table]</c> を持たない部分に取り残される
    /// 列プロパティを警告する
    /// </summary>
    /// <remarks>
    /// 解析は宣言単位（<c>[Table]</c> を持つ宣言のメンバーだけを読む）なので、手書き partial へ
    /// <c>[Column]</c> 付きプロパティを足す運用（公式に認めた形）を同じファイルで行うと、その列が黙って消える。
    /// 統合はしない＝どの部分の <c>[Table]</c> / <c>[DbTableMeta]</c> / <c>[UniqueConstraint]</c> を採るかという、
    /// 生成物には存在しない意味論を発明することになるため、失われる件数を名指しするに留める。
    /// </remarks>
    private static void WarnAboutSplitPartialDeclarations(
        IReadOnlyList<ClassDeclarationSyntax> allClasses,
        IReadOnlyList<ClassDeclarationSyntax> targetClasses,
        List<string> warnings
    )
    {
        // 構文ノードの同一性は参照で判定する（同じ内容の別宣言を同一視しない）
        var targets = new HashSet<ClassDeclarationSyntax>(
            targetClasses,
            ReferenceEqualityComparer.Instance
        );

        foreach (var group in allClasses.GroupBy(GetDeclarationKey, StringComparer.Ordinal))
        {
            // [Table] を持つ部分が無いクラス（インフラクラス）は元から解析対象外
            if (!group.Any(targets.Contains))
            {
                continue;
            }

            // 読まれない部分にある列プロパティの件数。0 件なら何も失われないので黙る（ノイズにしない）
            var skippedColumns = group
                .Where(declaration => !targets.Contains(declaration))
                .SelectMany(declaration => declaration.Members.OfType<PropertyDeclarationSyntax>())
                .Count(property => HasAttribute(property.AttributeLists, "Column"));

            if (skippedColumns == 0)
            {
                continue;
            }

            warnings.Add(
                string.Format(
                    Strings.Reverse_PartialClassSplit,
                    group.First().Identifier.Text,
                    skippedColumns
                )
            );
        }
    }

    /// <summary>クラス宣言の同一性キー（名前空間・外側の型・クラス名を連結した完全名）</summary>
    private static string GetDeclarationKey(ClassDeclarationSyntax classDecl)
    {
        var parts = new List<string> { classDecl.Identifier.Text };

        foreach (var ancestor in classDecl.Ancestors())
        {
            switch (ancestor)
            {
                case BaseNamespaceDeclarationSyntax ns:
                    parts.Add(ns.Name.ToString());

                    break;

                case TypeDeclarationSyntax type:
                    parts.Add(type.Identifier.Text);

                    break;
            }
        }

        parts.Reverse();

        return string.Join('.', parts);
    }

    /// <summary>列プロパティ 1 件を復元する（<c>[DbColumnMeta]</c> が無いプロパティは警告して <c>null</c>）</summary>
    private static Column? TryReadColumn(
        PropertyDeclarationSyntax property,
        string tableName,
        ITypeCatalog typeCatalog,
        List<string> warnings
    )
    {
        var columnName = GetAttributeStringArgument(property.AttributeLists, "Column", 0);

        if (columnName is null)
        {
            // 呼び出し側は [Column] を持つプロパティだけを渡す。名前が文字列リテラルでない（定数の参照・nameof）列は、
            // 黙って消えないよう表とプロパティを名指しする
            warnings.Add(
                string.Format(
                    Strings.Reverse_ColumnNameUnreadable,
                    tableName,
                    property.Identifier.Text
                )
            );

            return null;
        }

        var typeToken = GetAttributeStringArgument(property.AttributeLists, "DbColumnMeta", 0);
        var isPrimaryKey = HasAttribute(property.AttributeLists, "Key");

        if (typeToken is null)
        {
            // [Column] はあるが [DbColumnMeta] が無い＝生成時に型トークンを解決できなかった自由記述型。
            // 型を復元できないため列をスキップし、取りこぼしを警告で通知する。主キー列なら
            // 「このテーブルは主キーを失う」ことまで伝わるよう専用の文言へ振り分ける
            warnings.Add(
                string.Format(
                    isPrimaryKey
                        ? Strings.Reverse_PrimaryKeyColumnMissingTypeMeta
                        : Strings.Reverse_ColumnMissingTypeMeta,
                    tableName,
                    columnName
                )
            );

            return null;
        }

        // NULL 許容はプロパティ型構文で判定する。生成コードは #nullable enable のもと、NULL 許容列を
        // 型の ?（NullableTypeSyntax。例 BalanceValue? / int? / string?）として必ず表すため、値型・参照型・
        // VO の全ケースで型構文が正。[Required]/[Key] は NULL 判定に使わない（[Required] は参照型にしか
        // 出ず、VO 無し・値型 NOT NULL 非 PK 列（例 int Amount）を NULL 許容と誤判定するため）。
        var isNullable = property.Type is NullableTypeSyntax;

        var column = new Column
        {
            Name = columnName,
            DataType = ResolveDataType(
                typeToken,
                GetAttributeNamedArgument(property.AttributeLists, "DbColumnMeta", "NativeType"),
                tableName,
                columnName,
                typeCatalog,
                warnings
            ),
            IsPrimaryKey = isPrimaryKey,
            IsNullable = isNullable,
            Description =
                GetAttributeNamedArgument(property.AttributeLists, "DbColumnMeta", "Description")
                ?? string.Empty,
            // 計算列マーカーは属性の有無がそのまま正（付いていない＝計算列でない）。
            // 生成側はオプションに依らず常に付けるため、フォールバックの推測は置かない
            IsComputed = HasAttribute(property.AttributeLists, "ComputedColumn"),
            // 採番列マーカーも同じく属性の有無が正。生成側は主キーの採番列には属性を付けないため、
            // 主キーの採番列はコードから復元できない（コードはその列を普通の列として書き込む）
            IsIdentity = HasAttribute(property.AttributeLists, "IdentityColumn"),
        };

        // 主キーの列は型に ? があっても NOT NULL で読む（DDL・C# 生成・ほかの取込と同じ判定）。
        // 生成コードは主キーに ? を付けないので、? の付いた主キーは手書きのコードだけが持つ
        column.IsNullable = ColumnNullability.AllowsNull(column);

        return column;
    }

    /// <summary>型トークンを対象方言のネイティブ型へ展開する（展開不能はトークン文字列をそのまま採用し警告）</summary>
    /// <param name="typeToken"><c>[DbColumnMeta]</c> の位置引数＝方言中立の型トークン</param>
    /// <param name="verbatimType">
    /// <c>[DbColumnMeta].NativeType</c>＝生成元の図が持っていた型表記。生成側は「トークン経由で書き戻すと
    /// 綴りが変わる列」にだけ刻む（<c>CanonicalTypeTokenAttacher</c>）。未指定は <c>null</c>
    /// </param>
    /// <remarks>
    /// <paramref name="verbatimType"/> は無条件には信じない。対象方言で解析した正規型がトークンの正規型と
    /// 一致するときだけ採用し、一致しないとき（手編集で食い違った・別方言でリバースした）はトークン側を採って
    /// 警告する。トークンが語る意味と違う型の図を、記録された表記の見た目だけで作らないための条件。
    /// </remarks>
    private static string ResolveDataType(
        string typeToken,
        string? verbatimType,
        string tableName,
        string columnName,
        ITypeCatalog typeCatalog,
        List<string> warnings
    )
    {
        if (verbatimType is not null)
        {
            if (
                CanonicalTypeToken.TryParse(typeToken, out var tokenCanonical)
                && typeCatalog.TryParse(verbatimType, out var verbatimCanonical)
                && verbatimCanonical == tokenCanonical
            )
            {
                return verbatimType;
            }

            warnings.Add(
                string.Format(
                    Strings.Reverse_VerbatimTypeMismatch,
                    verbatimType,
                    tableName,
                    columnName,
                    typeToken
                )
            );
        }

        if (
            CanonicalTypeToken.TryParse(typeToken, out var canonical)
            && typeCatalog.TryFormat(canonical, out var nativeType)
        )
        {
            return nativeType;
        }

        // トークンの解析、または対象方言での整形に失敗＝トークン文字列をそのまま型として採用する
        warnings.Add(
            string.Format(Strings.Reverse_TypeTokenUnresolved, typeToken, tableName, columnName)
        );

        return typeToken;
    }

    /// <summary>
    /// <c>[NavigationReference]</c> の端点 4 つ組で双方向の重複を一意化し、リレーション一覧を組み立てる
    /// </summary>
    /// <remarks>
    /// 意味論は DB 取込の <see cref="ForeignKeyRelationshipBuilder"/> と揃える:
    /// 参照先（principal・PK 側）を起点（Source）、FK 保有側（dependent）を終点（Target）とし、
    /// <c>SourceColumn</c>＝principal 列・<c>TargetColumn</c>＝dependent 列。いずれかの端で
    /// <c>IsCollection=true</c> なら 1 対多、そうでなければ 1 対 1 とする。
    /// <para>
    /// 外部キーメタデータ（制約名・参照アクション）は双方向ナビの両側へ同値が刻まれるため、
    /// グループ内で最初に見つかった指定を採用する。指定の有無は
    /// <see cref="ReverseRelationshipMetadata"/> として別に返す（既定値と未指定の区別）。
    /// </para>
    /// </remarks>
    private static (
        List<Relationship> Relationships,
        Dictionary<Guid, ReverseRelationshipMetadata> Metadata
    ) BuildRelationships(
        List<NavigationInfo> navigations,
        IReadOnlyDictionary<string, Entity> entityByTable,
        IReadOnlyDictionary<string, Dictionary<string, Column>> columnsByTable,
        List<string> warnings
    )
    {
        // 端点 4 つ組（principal テーブル・列 / dependent テーブル・列）を SchemaNames の規則でグループ化する（双方向属性の重複排除）
        var groups = new Dictionary<NavigationEndpoints, NavigationGroup>(
            NavigationEndpointsComparer.Instance
        );

        foreach (var nav in navigations)
        {
            var key = new NavigationEndpoints(
                nav.PrincipalTable,
                nav.PrincipalColumn,
                nav.DependentTable,
                nav.DependentColumn
            );

            if (!groups.TryGetValue(key, out var group))
            {
                group = new NavigationGroup();
                groups[key] = group;
            }

            // いずれかの端点で IsCollection=true なら 1 対多（親側コレクションが真を持つ・親参照側は常に偽）
            group.IsCollection |= nav.IsCollection;
            // 外部キーメタデータは両側同値のため、先に見つかった指定を採る（片側だけ手編集された場合も指定を拾う）
            group.ConstraintName ??= nav.ConstraintName;
            group.OnDeleteToken ??= nav.OnDeleteToken;
            group.OnUpdateToken ??= nav.OnUpdateToken;
            // 論理の印は両側に同じ値が刻まれるが、片側だけ手で書いた印も拾う
            group.IsLogical |= nav.IsLogical;
            // グラフ保存の対象にしない印は子の側のナビゲーションだけが表す（親参照の側の cascade は常に false）
            group.ExcludeFromGraphSave |= nav.ExcludesFromGraphSave;
        }

        var relationships = new List<Relationship>();
        var metadata = new Dictionary<Guid, ReverseRelationshipMetadata>();

        foreach (var (key, group) in groups)
        {
            var isCollection = group.IsCollection;

            // 両端テーブルが解析対象に存在しなければスキップ（解決できない参照）。
            // 線ごと消えるためユーザーには何も残らないので、どちらの端が欠けたかを名指しして通知する
            if (!entityByTable.TryGetValue(key.PrincipalTable, out var principalEntity))
            {
                warnings.Add(FormatMissingTableWarning(key, key.PrincipalTable));

                continue;
            }

            if (!entityByTable.TryGetValue(key.DependentTable, out var dependentEntity))
            {
                warnings.Add(FormatMissingTableWarning(key, key.DependentTable));

                continue;
            }

            // 列が解決できないと列ペアなし（＝FK として DDL・差分の対象外）へ退化する。線は残るため
            // 気づきにくく、黙らせると「図にはあるのに DDL に出ない FK」が無告知で生まれる
            var sourceColumnId = ResolveColumnId(
                columnsByTable,
                key.PrincipalTable,
                key.PrincipalColumn
            );

            if (sourceColumnId is null)
            {
                warnings.Add(
                    FormatUnresolvedColumnWarning(key, key.PrincipalTable, key.PrincipalColumn)
                );
            }

            var targetColumnId = ResolveColumnId(
                columnsByTable,
                key.DependentTable,
                key.DependentColumn,
                markForeignKey: true
            );

            if (targetColumnId is null)
            {
                warnings.Add(
                    FormatUnresolvedColumnWarning(key, key.DependentTable, key.DependentColumn)
                );
            }

            // 参照アクションは列挙体名トークン。未知トークンは既定値のまま「未指定」として扱い警告する
            var onDelete = ParseReferentialAction(group.OnDeleteToken, key, warnings);
            var onUpdate = ParseReferentialAction(group.OnUpdateToken, key, warnings);

            var relationship = new Relationship
            {
                SourceEntityId = principalEntity.Id, // 参照先（PK 側）を起点として表現
                TargetEntityId = dependentEntity.Id, // FK 保有側
                Type = isCollection ? RelationshipType.OneToMany : RelationshipType.OneToOne,
                // C# リバースは単一キー前提のため 1 組の列ペアとして表現する
                ColumnPairs =
                    sourceColumnId is { } sourceId && targetColumnId is { } targetId
                        ? [new RelationshipColumnPair(sourceId, targetId)]
                        : [],
                ConstraintName = group.ConstraintName,
                OnDelete = onDelete ?? ForeignKeyReferentialAction.NoAction,
                OnUpdate = onUpdate ?? ForeignKeyReferentialAction.NoAction,
                IsLogical = group.IsLogical,
                ExcludeFromGraphSave = group.ExcludeFromGraphSave,
            };

            relationships.Add(relationship);

            var specified = new ReverseRelationshipMetadata(
                group.ConstraintName,
                onDelete,
                onUpdate
            );

            if (specified.HasAnySpecified)
            {
                metadata[relationship.Id] = specified;
            }
        }

        return (relationships, metadata);
    }

    /// <summary>端点テーブルが解析結果に無いことを伝える警告文を組み立てる</summary>
    private static string FormatMissingTableWarning(
        NavigationEndpoints endpoints,
        string missingTable
    ) =>
        string.Format(
            Strings.Reverse_NavigationTableMissing,
            endpoints.PrincipalTable,
            endpoints.DependentTable,
            missingTable
        );

    /// <summary>リレーションの端点列を解決できなかったことを伝える警告文を組み立てる</summary>
    private static string FormatUnresolvedColumnWarning(
        NavigationEndpoints endpoints,
        string tableName,
        string columnName
    ) =>
        string.Format(
            Strings.Reverse_RelationshipColumnUnresolved,
            tableName,
            columnName,
            endpoints.PrincipalTable,
            endpoints.DependentTable
        );

    /// <summary>
    /// 参照アクションのトークン（<see cref="ForeignKeyReferentialAction"/> の列挙体名）を復元する
    /// </summary>
    /// <returns>
    /// 未指定（<c>null</c>）はそのまま <c>null</c>。解釈できないトークンは警告のうえ <c>null</c>（＝未指定扱い・
    /// リレーションは既定値 <see cref="ForeignKeyReferentialAction.NoAction"/> になる）
    /// </returns>
    private static ForeignKeyReferentialAction? ParseReferentialAction(
        string? token,
        NavigationEndpoints endpoints,
        List<string> warnings
    )
    {
        if (token is null)
        {
            return null;
        }

        // 数値文字列は Enum.TryParse も Enum.IsDefined も通してしまう（"1" は定義済みの Cascade になる）。
        // コードが刻むのは列挙体「名」なので、解決した値の名前とトークンが一致することまで確認する
        // （さもないと OnUpdate = "1" が無警告で Cascade へ化ける）
        if (
            Enum.TryParse<ForeignKeyReferentialAction>(token, ignoreCase: true, out var action)
            && Enum.GetName(action) is { } name
            && string.Equals(name, token.Trim(), StringComparison.OrdinalIgnoreCase)
        )
        {
            return action;
        }

        warnings.Add(
            string.Format(
                Strings.Reverse_ReferentialActionUnknown,
                token,
                endpoints.PrincipalTable,
                endpoints.DependentTable
            )
        );

        return null;
    }

    /// <summary>テーブル名・列名から列 Id を解決する（<paramref name="markForeignKey"/> 時は FK フラグを立てる）</summary>
    private static Guid? ResolveColumnId(
        IReadOnlyDictionary<string, Dictionary<string, Column>> columnsByTable,
        string tableName,
        string columnName,
        bool markForeignKey = false
    )
    {
        if (
            columnsByTable.TryGetValue(tableName, out var columns)
            && columns.TryGetValue(columnName, out var column)
        )
        {
            if (markForeignKey)
            {
                column.IsForeignKey = true;
            }

            return column.Id;
        }

        return null;
    }

    /// <summary><c>[NavigationReference]</c> 属性から端点情報を読む（引数不足時は <c>null</c>）</summary>
    private static NavigationInfo? TryReadNavigation(SyntaxList<AttributeListSyntax> attributeLists)
    {
        var attribute = FindAttribute(attributeLists, "NavigationReference");

        if (attribute is null)
        {
            return null;
        }

        // 位置引数: principalTable, principalColumn, dependentTable, dependentColumn, isCollection, cascade, isParentReference
        var positional =
            attribute
                .ArgumentList?.Arguments.Where(argument => argument.NameEquals is null)
                .ToList()
            ?? [];

        if (positional.Count < 5)
        {
            return null;
        }

        // name: 形式（NameColon）は並べ替えを許すため、位置と引数名が食い違っていたら読めないものとして扱う。
        // 素通しすると principal / dependent が入れ替わった向きのリレーションが無警告で出来る
        for (var index = 0; index < positional.Count; index++)
        {
            var nameColon = positional[index].NameColon?.Name.Identifier.Text;

            if (nameColon is null)
            {
                continue;
            }

            if (
                index >= NavigationParameterNames.Length
                || !string.Equals(
                    nameColon,
                    NavigationParameterNames[index],
                    StringComparison.Ordinal
                )
            )
            {
                return null;
            }
        }

        var principalTable = ReadStringLiteral(positional[0]);
        var principalColumn = ReadStringLiteral(positional[1]);
        var dependentTable = ReadStringLiteral(positional[2]);
        var dependentColumn = ReadStringLiteral(positional[3]);

        if (
            principalTable is null
            || principalColumn is null
            || dependentTable is null
            || dependentColumn is null
        )
        {
            return null;
        }

        return new NavigationInfo(
            principalTable,
            principalColumn,
            dependentTable,
            dependentColumn,
            IsCollection: ReadBooleanLiteral(positional[4]),
            // 名前付き引数の外部キーメタデータ（省略＝未指定。旧バージョンの生成コードには存在しない）
            // 空・空白のみの制約名は「未指定」として扱う（UNIQUE 制約の Name と同じ規則）
            ConstraintName: NullIfBlank(ReadNamedArgument(attribute, "ConstraintName")),
            OnDeleteToken: ReadNamedArgument(attribute, "OnDelete"),
            OnUpdateToken: ReadNamedArgument(attribute, "OnUpdate"),
            IsLogical: ReadNamedTrue(attribute, "IsLogical"),
            // 子の側（isParentReference が false のリテラル）で cascade が false のリテラルのときだけ印とみなす。
            // 引数が足りない・リテラルでない値は読めないので、印の無いリレーション（保守側＝グラフ保存が辿る）として読む
            ExcludesFromGraphSave: positional.Count >= NavigationParameterNames.Length
                && IsFalseLiteral(positional[5])
                && IsFalseLiteral(positional[6])
        );
    }

    // ---- Roslyn 属性ヘルパー ----

    /// <summary>属性リストに指定名の属性があるか（<c>Attribute</c> 接尾辞は無視して照合）</summary>
    private static bool HasAttribute(SyntaxList<AttributeListSyntax> attributeLists, string name) =>
        FindAttribute(attributeLists, name) is not null;

    /// <summary>指定名の属性を探す（見つからなければ <c>null</c>）</summary>
    private static AttributeSyntax? FindAttribute(
        SyntaxList<AttributeListSyntax> attributeLists,
        string name
    ) => FindAttributes(attributeLists, name).FirstOrDefault();

    /// <summary>指定名の属性をすべて記述順に列挙する（<c>AllowMultiple</c> の属性用）</summary>
    private static IEnumerable<AttributeSyntax> FindAttributes(
        SyntaxList<AttributeListSyntax> attributeLists,
        string name
    ) =>
        attributeLists
            .SelectMany(list => list.Attributes)
            .Where(attribute =>
                string.Equals(GetSimpleAttributeName(attribute), name, StringComparison.Ordinal)
            );

    /// <summary>属性の指定位置の位置引数（<c>NameEquals</c> 無し）を文字列として取得する</summary>
    private static string? GetAttributeStringArgument(
        SyntaxList<AttributeListSyntax> attributeLists,
        string attributeName,
        int index
    )
    {
        var attribute = FindAttribute(attributeLists, attributeName);
        var positional = attribute
            ?.ArgumentList?.Arguments.Where(argument => argument.NameEquals is null)
            .ToList();

        if (positional is null || positional.Count <= index)
        {
            return null;
        }

        return ReadStringLiteral(positional[index]);
    }

    /// <summary>属性の名前付き引数（<c>Name = "..."</c>）を文字列として取得する</summary>
    private static string? GetAttributeNamedArgument(
        SyntaxList<AttributeListSyntax> attributeLists,
        string attributeName,
        string argumentName
    )
    {
        var attribute = FindAttribute(attributeLists, attributeName);

        return attribute is null ? null : ReadNamedArgument(attribute, argumentName);
    }

    /// <summary>指定した属性 1 件の名前付き引数（<c>Name = "..."</c>）を文字列として取得する</summary>
    private static string? ReadNamedArgument(AttributeSyntax attribute, string argumentName)
    {
        var named = FindNamedArgument(attribute, argumentName);

        return named is null ? null : ReadStringLiteral(named);
    }

    /// <summary>指定した属性 1 件の名前付き引数が <c>true</c> リテラルか（無い・それ以外の式は false）</summary>
    private static bool ReadNamedTrue(AttributeSyntax attribute, string argumentName)
    {
        var named = FindNamedArgument(attribute, argumentName);

        return named is not null && ReadBooleanLiteral(named);
    }

    /// <summary>指定した属性 1 件の名前付き引数（<c>Name = ...</c>。無ければ null）</summary>
    /// <remarks>
    /// <para>引数の名前は C# の識別子なので序数で比べる（図の名前でないので SchemaNames の規則を当てない）。</para>
    /// </remarks>
    private static AttributeArgumentSyntax? FindNamedArgument(
        AttributeSyntax attribute,
        string argumentName
    ) =>
        attribute.ArgumentList?.Arguments.FirstOrDefault(argument =>
            string.Equals(
                argument.NameEquals?.Name.Identifier.Text,
                argumentName,
                StringComparison.Ordinal
            )
        );

    /// <summary>属性引数の式が <c>false</c> リテラルか（それ以外・不明は false）</summary>
    private static bool IsFalseLiteral(AttributeArgumentSyntax argument) =>
        argument.Expression.IsKind(SyntaxKind.FalseLiteralExpression);

    /// <summary>属性名を単純名（名前空間・<c>Attribute</c> 接尾辞を除いた識別子）へ正規化する</summary>
    private static string GetSimpleAttributeName(AttributeSyntax attribute)
    {
        var name = attribute.Name;

        while (name is QualifiedNameSyntax qualified)
        {
            name = qualified.Right;
        }

        var identifier = (name as IdentifierNameSyntax)?.Identifier.Text ?? name.ToString();

        return identifier.EndsWith("Attribute", StringComparison.Ordinal)
            ? identifier[..^"Attribute".Length]
            : identifier;
    }

    /// <summary>属性引数の式が文字列リテラルであればその値（エスケープ解決済み）を返す</summary>
    private static string? ReadStringLiteral(AttributeArgumentSyntax argument) =>
        argument.Expression is LiteralExpressionSyntax literal
        && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText
            : null;

    /// <summary>空文字・空白のみの名前を「未指定」（<c>null</c>）へ正規化する</summary>
    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>属性引数の式が <c>true</c> リテラルであるか（それ以外・不明は false）</summary>
    private static bool ReadBooleanLiteral(AttributeArgumentSyntax argument) =>
        argument.Expression.IsKind(SyntaxKind.TrueLiteralExpression);

    /// <summary><c>[NavigationReference]</c> の端点情報（重複一意化・リレーション組み立てに使う）</summary>
    /// <remarks>
    /// <c>ConstraintName</c>・<c>OnDeleteToken</c>・<c>OnUpdateToken</c> は名前付き引数由来の外部キーメタデータ（未指定は <c>null</c>・トークンは未検証の生文字列）。
    /// <c>IsLogical</c> は名前付き引数 <c>IsLogical</c> が <c>true</c> リテラルか、<c>ExcludesFromGraphSave</c> は子の側のナビゲーションの
    /// <c>cascade</c> が <c>false</c> リテラルか。
    /// </remarks>
    private sealed record NavigationInfo(
        string PrincipalTable,
        string PrincipalColumn,
        string DependentTable,
        string DependentColumn,
        bool IsCollection,
        string? ConstraintName,
        string? OnDeleteToken,
        string? OnUpdateToken,
        bool IsLogical,
        bool ExcludesFromGraphSave
    );

    /// <summary>双方向ナビの重複一意化キー（端点 4 つ組。比べ方は <see cref="NavigationEndpointsComparer"/>）</summary>
    private readonly record struct NavigationEndpoints(
        string PrincipalTable,
        string PrincipalColumn,
        string DependentTable,
        string DependentColumn
    );

    /// <summary>端点 4 つ組の名前を <see cref="SchemaNames"/> の規則で比べる比較子</summary>
    /// <remarks>
    /// 表名・列名の索引（<c>entityByTable</c>・<c>columnsByTable</c>）と同じ規則で組む。序数で組むと、両側の属性の綴りが大文字小文字だけ
    /// 違う双方向のナビゲーションが 2 本のリレーションになり、同じ外部キーを 2 回作る図ができる。
    /// </remarks>
    private sealed class NavigationEndpointsComparer : IEqualityComparer<NavigationEndpoints>
    {
        /// <summary>共有のインスタンス（状態を持たない）</summary>
        public static NavigationEndpointsComparer Instance { get; } = new();

        /// <inheritdoc />
        public bool Equals(NavigationEndpoints x, NavigationEndpoints y) =>
            SchemaNames.AreSame(x.PrincipalTable, y.PrincipalTable)
            && SchemaNames.AreSame(x.PrincipalColumn, y.PrincipalColumn)
            && SchemaNames.AreSame(x.DependentTable, y.DependentTable)
            && SchemaNames.AreSame(x.DependentColumn, y.DependentColumn);

        /// <inheritdoc />
        public int GetHashCode(NavigationEndpoints obj) =>
            HashCode.Combine(
                SchemaNames.Comparer.GetHashCode(obj.PrincipalTable),
                SchemaNames.Comparer.GetHashCode(obj.PrincipalColumn),
                SchemaNames.Comparer.GetHashCode(obj.DependentTable),
                SchemaNames.Comparer.GetHashCode(obj.DependentColumn)
            );
    }

    /// <summary>端点 4 つ組でまとめたナビゲーション（両側の情報を畳み込む可変の入れ物）</summary>
    private sealed class NavigationGroup
    {
        /// <summary>いずれかの端点がコレクション（＝1 対多）か</summary>
        public bool IsCollection { get; set; }

        /// <summary>コードで指定されていた外部キー制約名（未指定は <c>null</c>）</summary>
        public string? ConstraintName { get; set; }

        /// <summary>コードで指定されていた <c>ON DELETE</c> トークン（未指定は <c>null</c>）</summary>
        public string? OnDeleteToken { get; set; }

        /// <summary>コードで指定されていた <c>ON UPDATE</c> トークン（未指定は <c>null</c>）</summary>
        public string? OnUpdateToken { get; set; }

        /// <summary>どちらかの側が論理の印を持つか</summary>
        public bool IsLogical { get; set; }

        /// <summary>子の側のナビゲーションがグラフ保存の対象にしない印を持つか</summary>
        public bool ExcludeFromGraphSave { get; set; }
    }
}
