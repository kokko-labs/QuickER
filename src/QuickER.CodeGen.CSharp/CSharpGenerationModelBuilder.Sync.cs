using QuickER.Dialects;
using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 双方向同期の支援コード（同期記述子・直結差分ソース）の生成素材を組み立てる部分クラス
/// </summary>
/// <remarks>
/// <para>
/// 同期支援は「サーバー＝SQL Server／ローカル＝SQLite」の 2 方言を同時に扱う唯一のスコープで、テンプレートの
/// 方言変数（<c>quote_open</c> 等）は 1 スコープ 1 方言しか持てない。そのため SQL 文はここで両方言分を
/// 文字列リテラルとして組み立て、テンプレートは受け取ったリテラルをそのまま埋め込むだけにする。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>SQL Server の識別子クォート（開始・終了）</summary>
    private const string SqlServerQuoteOpen = "[";

    /// <summary>SQL Server の識別子クォート（終了）</summary>
    private const string SqlServerQuoteClose = "]";

    /// <summary>
    /// 表の名前がスキーマ修飾か（最初の <c>.</c> でスキーマと表に分かれるか。判定は <c>SchemaQualifiedName.TrySplit</c>）
    /// </summary>
    /// <remarks>
    /// スキーマ修飾の表は SQLite では別の DB（ATTACH した DB）の表になり、同期のローカルの変更の記録（トリガー）は
    /// main の DB の表にしか付けられない。そのため同期はこの表を対象にも参照元にも数えない。
    /// 同期の対象の絞り込み・同期できる表の検査・ローカルの参照元の一覧は、すべてこの判定を通す。
    /// </remarks>
    internal static bool IsSchemaQualifiedTable(Entity entity) =>
        SchemaQualifiedName.TrySplit(entity.TableName, out _, out _);

    /// <summary>
    /// 表が同期の対象になれるか（主キーが 1 列・名前がスキーマ修飾でない・同期の対象にしない印が無い）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 同期の記述子を作る表の絞り込み（<see cref="BuildSyncTables"/>）と、同期できる表が 1 つも無い図を断る検査
    /// （<c>CSharpCodeGenerationService.ValidateSyncSupport</c>）の両方がこの 1 つを通す。条件を片方へだけ足すと、
    /// 記述子を作らない表を数えて検査が通り、同期の無い生成物ができる（またはその逆）。
    /// </para>
    /// <para>
    /// 印の表（<see cref="Entity.ExcludeFromSync"/>）は main の DB にあるので、スキーマ修飾の表と違って参照元の計数
    /// （<c>LocalReferences</c>・<c>UnlistedReferencingTableNames</c>）には数え続ける。その計数はこの判定を通さない。
    /// </para>
    /// </remarks>
    internal static bool IsSyncEligibleTable(Entity entity) =>
        entity.Columns.Count(column => column.IsPrimaryKey) == 1
        && !IsSchemaQualifiedTable(entity)
        && !entity.ExcludeFromSync;

    /// <summary>
    /// Repository 契約を持つ（単一主キーの）表を FK トポロジカル順で列挙する（同期の対象とスキーマ修飾で外れる表の元）
    /// </summary>
    private IEnumerable<Entity> ListSyncCandidates(
        ErDiagram diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CSharpRepositoryModel> repositoryClasses
    )
    {
        if (!options.GenerateSyncSupport || !options.GeneratesRepositoryContract)
        {
            return [];
        }

        var repositoriesByEntityClass = repositoryClasses
            .Select(repository => repository.EntityClassName)
            .ToHashSet(StringComparer.Ordinal);

        return OrderEntitiesByForeignKey(diagram)
            .Where(entity =>
                repositoriesByEntityClass.Contains(
                    _nameConverter.ToEntityClassName(entity.TableName)
                )
            );
    }

    /// <summary>
    /// スキーマ修飾でなければ同期の対象になったはずの表（Repository 契約を持つスキーマ修飾の表）の名前を FK 順で返す
    /// </summary>
    /// <remarks>
    /// 同期の対象にしない印の表は数えない（利用者がもう外すと決めた表なので、スキーマ修飾の Warning で名指ししない。
    /// 印の表は <see cref="ListSyncFlaggedTables"/> が Info で名指しする）。
    /// </remarks>
    private IReadOnlyList<string> ListSyncSchemaQualifiedTableNames(
        ErDiagram diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CSharpRepositoryModel> repositoryClasses
    ) =>
        ListSyncCandidates(diagram, options, repositoryClasses)
            .Where(entity => IsSchemaQualifiedTable(entity) && !entity.ExcludeFromSync)
            .Select(entity => entity.TableName)
            .ToList();

    /// <summary>
    /// 同期の対象にしない印で同期から外した表（Repository 契約を持つ印の表）を FK 順で返す
    /// </summary>
    /// <remarks>
    /// 印の表は記述子を持たない（<see cref="IsSyncEligibleTable"/>）。生成コードはこの一覧から、登録が断る型の名指しと、
    /// 開くたびの確認が落とすトリガーの表の名前を作る。名前がスキーマ修飾の印の表はトリガーを張れない（main の表で
    /// ない）ので、落とす表に数えない（<see cref="CSharpSyncFlaggedTableModel.DropsLocalTracking"/>）。
    /// </remarks>
    private IReadOnlyList<CSharpSyncFlaggedTableModel> ListSyncFlaggedTables(
        ErDiagram diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CSharpRepositoryModel> repositoryClasses
    ) =>
        ListSyncCandidates(diagram, options, repositoryClasses)
            .Where(entity => entity.ExcludeFromSync)
            .Select(entity => new CSharpSyncFlaggedTableModel
            {
                TableName = entity.TableName,
                EntityClassName = _nameConverter.ToEntityClassName(entity.TableName),
                LocalTableName = EscapeNameForCSharpString(entity.TableName),
                DropsLocalTracking = !IsSchemaQualifiedTable(entity),
            })
            .ToList();

    /// <summary>
    /// 同期の対象の表が、同期の対象にしない印の表を本物の外部キー（論理でない）で参照する組を「子 → 親」の行で返す
    /// </summary>
    /// <remarks>
    /// <para>
    /// 記述子は同期の対象の親だけを親参照に持つので、印の親の行は端末とサーバーで別々に入る。行が食い違うと、
    /// 送信がサーバーの外部キーで断られるか、取得した子が端末で親の無い行になる。両方の DB に同じ行を入れる
    /// 参照の表（マスター）は正当な使い方なので、Error でなく Warning で名指しする。
    /// </para>
    /// <para>
    /// 論理の外部キー（<see cref="Relationship.IsLogical"/>）は DB の制約を作らないので名指ししない。
    /// 子・親の判定は列ペアの持ち主（<c>SourceColumnId</c> が親の列・<c>TargetColumnId</c> が子の列）。
    /// </para>
    /// </remarks>
    private IReadOnlyList<string> ListSyncReferencesToFlaggedParents(
        ErDiagram diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CSharpRepositoryModel> repositoryClasses
    )
    {
        var syncIds = ListSyncCandidates(diagram, options, repositoryClasses)
            .Where(IsSyncEligibleTable)
            .Select(entity => entity.Id)
            .ToHashSet();

        if (syncIds.Count == 0)
        {
            return [];
        }

        var columnOwners = diagram
            .Entities.SelectMany(owner => owner.Columns.Select(column => (column.Id, owner)))
            .ToDictionary(pair => pair.Id, pair => pair.owner);
        var lines = new List<string>();

        foreach (var relationship in diagram.Relationships.Where(r => !r.IsLogical))
        {
            foreach (var pair in relationship.ColumnPairs)
            {
                if (
                    columnOwners.TryGetValue(pair.SourceColumnId, out var parent)
                    && parent.ExcludeFromSync
                    && columnOwners.TryGetValue(pair.TargetColumnId, out var child)
                    && syncIds.Contains(child.Id)
                )
                {
                    var line = $"{child.TableName} -> {parent.TableName}";

                    if (!lines.Contains(line, StringComparer.Ordinal))
                    {
                        lines.Add(line);
                    }

                    break;
                }
            }
        }

        return lines;
    }

    /// <summary>
    /// 同期対象テーブル（Repository 契約を持つ単一主キーのスキーマ修飾でないテーブル）の生成モデルを FK トポロジカル順で組み立てる
    /// </summary>
    /// <remarks>
    /// rowversion 列の有無は対象かどうかを決めず、モード素材（版あり＝増分＋競合検出／版なし＝後勝ち・全量）に
    /// なる。対象が 0 件になる構成（オプション OFF・Repository 対象テーブルなし）では空リストを返す。オプション
    /// ON で 0 件になる場合の診断は生成サービス側が担う（ここは素材の組み立てに徹する）。
    /// </remarks>
    private IReadOnlyList<CSharpSyncTableModel> BuildSyncTables(
        ErDiagram diagram,
        CodeGenerationOptions options,
        IReadOnlyList<CSharpRepositoryModel> repositoryClasses
    )
    {
        var repositoriesByEntityClass = repositoryClasses.ToDictionary(
            repository => repository.EntityClassName,
            StringComparer.Ordinal
        );

        var targets = ListSyncCandidates(diagram, options, repositoryClasses)
            .Where(IsSyncEligibleTable)
            .ToList();

        var targetIds = targets.Select(entity => entity.Id).ToHashSet();

        // 記述子の一覧 GeneratedSyncTables は、表ごとの記述子と固定のメンバーを持つ
        var typeNames = new ExpressionTypeNames(
            options,
            new HashSet<string>(
                [
                    .. targets.Select(entity =>
                        ToRepositoryName(_nameConverter.ToEntityClassName(entity.TableName))
                    ),
                    .. GeneratedFixedMemberNames.SyncTablesFixed,
                    .. GeneratedFixedMemberNames.SyncTablesInherited,
                ],
                StringComparer.Ordinal
            )
        );

        return targets
            .Select(entity =>
                BuildSyncTable(
                    entity,
                    repositoriesByEntityClass[_nameConverter.ToEntityClassName(entity.TableName)],
                    options,
                    diagram,
                    targetIds,
                    typeNames
                )
            )
            .ToList();
    }

    /// <summary>そのエンティティの行バージョン列（型解決が <c>IsRowVersion</c> の列）を返す（無ければ null）</summary>
    /// <remarks>
    /// 判定は <c>[StoreGeneratedColumn]</c> の付与条件と同一の型マッパーの解決結果。1 エンティティに 2 本以上あると
    /// 生成サービス側の検証がエラーにするため、ここは先頭 1 本を採ってよい。
    /// </remarks>
    private Column? FindRowVersionColumn(Entity entity) =>
        entity.Columns.FirstOrDefault(column =>
            _columnTypes.TryGetValue(column.Id, out var typeInfo) && typeInfo.IsRowVersion
        );

    /// <summary>
    /// エンティティを FK トポロジカル順（親が先）へ並べる
    /// </summary>
    /// <remarks>
    /// ダウンロードの適用は親→子、削除は子→親でなければ FK 制約に触れる。自己参照は辺として数えない。循環参照がある図では
    /// 完全な順序が存在しないため、行き詰まったら循環に属するテーブルを宣言順で 1 つだけ先に出して続ける
    /// （循環の外のテーブルは親の後ろに保たれ、循環の中の順序だけが宣言順で決まる。生成は完走させる）。
    /// </remarks>
    private static IReadOnlyList<Entity> OrderEntitiesByForeignKey(ErDiagram diagram)
    {
        var columnOwners = new Dictionary<Guid, Guid>();

        foreach (var entity in diagram.Entities)
        {
            foreach (var column in entity.Columns)
            {
                columnOwners[column.Id] = entity.Id;
            }
        }

        // 子 → 親（依存先）の集合。自己参照は順序を決められないので辺として数えない
        var parents = diagram.Entities.ToDictionary(entity => entity.Id, _ => new HashSet<Guid>());

        foreach (var relationship in diagram.Relationships)
        {
            foreach (var pair in relationship.ColumnPairs)
            {
                if (!columnOwners.TryGetValue(pair.SourceColumnId, out var principal))
                {
                    continue;
                }

                if (
                    !columnOwners.TryGetValue(pair.TargetColumnId, out var dependent)
                    || principal == dependent
                )
                {
                    continue;
                }

                if (!parents.TryGetValue(dependent, out var set))
                {
                    continue;
                }

                set.Add(principal);
            }
        }

        var ordered = new List<Entity>();
        var emitted = new HashSet<Guid>();
        var remaining = diagram.Entities.ToList();

        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(entity => parents[entity.Id].All(parent => emitted.Contains(parent)))
                .ToList();

            if (ready.Count == 0)
            {
                // 循環（相互参照）は解けない。循環に属するテーブルを宣言順で 1 つだけ先に出して続ける
                // （残りを全部出すと、循環の外で循環の誰かを参照する子まで親より前へ出てしまう）
                ready = [remaining.First(entity => IsOnCycle(entity.Id, remaining, parents))];
            }

            foreach (var entity in ready)
            {
                ordered.Add(entity);
                emitted.Add(entity.Id);
                remaining.Remove(entity);
            }
        }

        return ordered;
    }

    /// <summary>
    /// エンティティが、まだ出していないエンティティの間の循環に属するか（親を辿って自分へ戻れるか）
    /// </summary>
    /// <remarks>
    /// 出していないエンティティが 1 つも出せない（全員にまだ出していない親がいる）とき、親を辿ると必ずどこかで循環に入るので、
    /// 循環に属するエンティティは必ず 1 つ以上ある。
    /// </remarks>
    private static bool IsOnCycle(
        Guid start,
        IReadOnlyCollection<Entity> remaining,
        IReadOnlyDictionary<Guid, HashSet<Guid>> parents
    )
    {
        var remainingIds = remaining.Select(entity => entity.Id).ToHashSet();
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>(parents[start].Where(remainingIds.Contains));

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (current == start)
            {
                return true;
            }

            if (!visited.Add(current))
            {
                continue;
            }

            foreach (var parent in parents[current].Where(remainingIds.Contains))
            {
                pending.Push(parent);
            }
        }

        return false;
    }

    /// <summary>1 テーブル分の同期生成モデルを組み立てる</summary>
    private CSharpSyncTableModel BuildSyncTable(
        Entity entity,
        CSharpRepositoryModel repository,
        CodeGenerationOptions options,
        ErDiagram diagram,
        IReadOnlySet<Guid> syncTargetIds,
        ExpressionTypeNames typeNames
    )
    {
        var keyColumn = entity.Columns.First(column => column.IsPrimaryKey);

        // rowversion 列の有無がモードを決める（版あり＝増分＋版ガード／版なし＝後勝ち・キー順全量）
        var rowVersionColumn = FindRowVersionColumn(entity);
        var isVersionless = rowVersionColumn is null;
        var repositoryName = ToRepositoryName(repository.EntityClassName);

        var keyPropertyName = _nameConverter.ToPropertyName(keyColumn.Name);
        var keyValueObject = ResolveValueObject(keyColumn);
        var rowVersionValueObject = rowVersionColumn is null
            ? null
            : ResolveValueObject(rowVersionColumn);

        // 除外列（無制限バイナリ列）は行の転送に載らないため、blob を運ぶには列単位のコピーが要る。
        // オプション OFF・該当列なしなら空＝関連ブロックを 1 つも出さない（生成物はこの機能の追加前と同一）。
        List<Column> excludedColumns = options.ExcludeUnboundedBinaryColumns
            ? entity.Columns.Where(column => _columnTypes[column.Id].IsUnboundedBinary).ToList()
            : [];

        // 記述子に載せるのは、サーバーへ書ける列だけ（計算列の値はサーバーが作り、書き込みを断る。ふつうの計算列と同じく送らない）。
        // 記述子はアクセサの鍵（プロパティ名）と DB の列名（変更を記録するトリガーが名指す）の両方を同じ並びで持つ
        var binaryColumnDefinitions = excludedColumns.Where(column => !column.IsComputed).ToList();
        var binaryColumns = binaryColumnDefinitions
            .Select(column => _nameConverter.ToPropertyName(column.Name))
            .ToList();

        // 差分走査の SELECT 列。除外列（計算列を含む）があるときだけ明示列挙へ切り替え、除外列を落とす。
        // 生 SQL のエンティティ取得は SELECT に含まれた列を opportunistic にマップするため、"*" のままだと
        // 除外列まで降りてきてしまう（そして UPDATE 経路の「除外列に値が入っている」ガードに引っかかる）。
        // 「除外列は行の転送に載らない」という意味論は、ここで列を落とすことで初めて成立する。
        var serverSelectList =
            excludedColumns.Count == 0
                ? "*"
                : string.Join(
                    ", ",
                    entity
                        .Columns.Where(column => !_columnTypes[column.Id].IsUnboundedBinary)
                        .Select(column =>
                            QuoteIdentifier(column.Name, SqlServerQuoteOpen, SqlServerQuoteClose)
                        )
                );

        var serverTable = QuoteIdentifier(
            entity.TableName,
            SqlServerQuoteOpen,
            SqlServerQuoteClose
        );
        var serverKey = QuoteIdentifier(keyColumn.Name, SqlServerQuoteOpen, SqlServerQuoteClose);
        var rowVersionPropertyName = rowVersionColumn is null
            ? string.Empty
            : _nameConverter.ToPropertyName(rowVersionColumn.Name);
        var serverRowVersion = rowVersionColumn is null
            ? string.Empty
            : QuoteIdentifier(rowVersionColumn.Name, SqlServerQuoteOpen, SqlServerQuoteClose);

        return new CSharpSyncTableModel
        {
            EntityClassName = repository.EntityClassName,
            InterfaceName = repository.InterfaceName,
            KeyTypeName = repository.KeyTypeName,
            // SyncTableDescriptor.TableName へ C# リテラルとして埋め込むためエスケープする（[Table] と同じ規則）
            TableName = EscapeNameForCSharpString(entity.TableName),
            // 記述子プロパティの XmlDoc へ載せるため、XML としてエスケープした形も持つ
            TableNameXmlDoc = EscapeForXmlDocSummary(entity.TableName),
            // スキーマ修飾の表は同期の対象にならないので、ローカルの表の名前は図の名前そのもの
            LocalTableName = EscapeNameForCSharpString(entity.TableName),
            LocalKeyColumnName = EscapeNameForCSharpString(keyColumn.Name),
            LocalUnboundedBinaryColumnNames = string.Join(
                ", ",
                binaryColumnDefinitions.Select(column => CSharpLiteral(column.Name))
            ),
            IsVersionless = isVersionless,
            RemoteRouteName = repositoryName,
            DescriptorPropertyName = repositoryName,
            KeyPropertyName = keyPropertyName,
            // 昇順・上限つきの差分走査（版ありのみ）。2 点が効いている:
            //  (1) @anchor / @ceiling は NULL を取り得るため、素の比較では 3 値論理で全行が UNKNOWN になる
            //      （初回の全量取得が 0 件になる）。NULL を「制約なし」として明示的に外す。
            //  (2) 生 SQL のパラメータは列の文脈を持たず型なしでバインドされるため、NULL は nvarchar と推論される。
            //      rowversion と nvarchar は暗黙変換できず実行時エラーになるので、比較の相手を binary(8) へ明示的に
            //      キャストする（非 NULL のときは byte[] がそのまま binary(8) として読まれる）。
            ServerChangesSql = isVersionless
                ? string.Empty
                : CSharpLiteral(
                    $"SELECT TOP (@batchSize) {serverSelectList} FROM {serverTable} "
                        + $"WHERE (@anchor IS NULL OR {serverRowVersion} > CAST(@anchor AS binary(8))) "
                        + $"AND (@ceiling IS NULL OR {serverRowVersion} < CAST(@ceiling AS binary(8))) "
                        + $"ORDER BY {serverRowVersion}"
                ),
            // 版なしテーブルの全量走査はキー昇順のページング。@afterKey は型なしでバインドされる（文字列は nvarchar）ので、
            // 文字列の主キーは列と同じ型へ明示的にキャストし、datetime2・date の主キーはテキストで束縛して datetime2 へキャストし、
            // datetime の主キー（DateTime は datetime2 で束縛される）は datetime へキャストする
            // （BuildServerAfterKey・ServerAfterKeyValueExpression）
            ServerPageFirstSql = isVersionless
                ? CSharpLiteral(
                    $"SELECT TOP (@batchSize) {serverSelectList} FROM {serverTable} ORDER BY {serverKey}"
                )
                : string.Empty,
            ServerPageAfterSql = isVersionless
                ? CSharpLiteral(
                    $"SELECT TOP (@batchSize) {serverSelectList} FROM {serverTable} "
                        + $"WHERE {serverKey} > {BuildServerAfterKey(keyColumn, serverKey)} ORDER BY {serverKey}"
                )
                : string.Empty,
            ServerAfterKeyValueExpression =
                isVersionless && BindsServerAfterKeyAsText(keyColumn)
                    ? BuildFormatKey("key", keyColumn, keyValueObject, typeNames)
                    : string.Empty,
            ServerKeysSql = CSharpLiteral($"SELECT {serverKey} FROM {serverTable}"),
            // 版なしテーブルのミラー版は存在しない＝記述子は版アクセサを載せず、既定（常に null）が働く
            RowVersionReadExpression = rowVersionColumn is null
                ? "null"
                : BuildRowVersionRead("entity", rowVersionPropertyName, rowVersionValueObject),
            RowVersionWriteExpression = rowVersionColumn is null
                ? string.Empty
                : BuildRowVersionWrite(
                    rowVersionPropertyName,
                    rowVersionColumn,
                    rowVersionValueObject,
                    typeNames
                ),
            FormatKeyExpression = BuildFormatKey("key", keyColumn, keyValueObject, typeNames),
            ParseKeyExpression = BuildParseKey(keyColumn, keyValueObject, typeNames),
            BinaryColumnPropertyNames = binaryColumns,
            BinaryAccessorsBlock = BuildSyncBinaryAccessorsBlock(
                binaryColumns,
                repository.InterfaceName,
                repository.KeyTypeName,
                typeNames
            ),
            FillUnsetUnboundedBinariesBlock = BuildSyncFillUnsetUnboundedBinariesBlock(
                entity,
                options,
                typeNames
            ),
            ParentReferencesBlock = BuildSyncParentReferencesBlock(
                entity,
                repository.EntityClassName,
                diagram,
                syncTargetIds,
                typeNames
            ),
            UnlistedReferencingTableNamesBlock = BuildSyncUnlistedReferencingTableNamesBlock(
                entity,
                diagram
            ),
            LocalReferencesBlock = BuildSyncLocalReferencesBlock(entity, diagram),
            LogicalUniqueConstraintNamesBlock = BuildSyncLogicalUniqueConstraintNamesBlock(
                entity,
                typeNames
            ),
        };
    }

    /// <summary>
    /// 記述子の論理の一意制約の名前の集合（<c>LogicalUniqueConstraintNames</c>）を組み立てる（論理の一意制約が無ければ空文字＝記述子の既定の空）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 名前は重複の事前チェック（<c>CheckUniquenessAsync</c>）が違反に載せる名前と同じ解決名（<see cref="ResolveUniqueConstraints"/>）。
    /// エンジンは断られた書き込みの理由を確かめるとき、この名前の違反を数えない（サーバーの DB は論理の一意制約で断らない）。
    /// </para>
    /// </remarks>
    private string BuildSyncLogicalUniqueConstraintNamesBlock(
        Entity entity,
        ExpressionTypeNames typeNames
    )
    {
        var names = ResolveUniqueConstraints(entity)
            .Where(constraint => constraint.IsLogical)
            .Select(constraint => $"\"{EscapeForCSharpString(constraint.ConstraintName)}\"")
            .ToList();

        return names.Count == 0
            ? string.Empty
            : $"            LogicalUniqueConstraintNames = new HashSet<string>({typeNames.Of("StringComparer")}.Ordinal) {{ "
                + string.Join(", ", names)
                + " },";
    }

    /// <summary>
    /// 記述子の <c>FillUnsetUnboundedBinaries</c>（NOT NULL の除外列が null なら空の値を入れる処理）を組み立てる
    /// </summary>
    /// <remarks>
    /// 除外列が無い・NOT NULL の除外列が無いときは空文字（記述子の既定＝何もしない）。値オブジェクトは空配列から
    /// 作った値（<c>Create([])</c>＝無制限なので長さの検証に掛からない）、非 VO は空配列。
    /// </remarks>
    private string BuildSyncFillUnsetUnboundedBinariesBlock(
        Entity entity,
        CodeGenerationOptions options,
        ExpressionTypeNames typeNames
    )
    {
        if (!options.ExcludeUnboundedBinaryColumns)
        {
            return string.Empty;
        }

        var statements = entity
            .Columns.Where(column =>
                !column.IsNullable && _columnTypes[column.Id].IsUnboundedBinary
            )
            .Select(column =>
            {
                var propertyName = _nameConverter.ToPropertyName(column.Name);
                var empty = ResolveValueObject(column) is { } valueObject
                    ? $"{typeNames.Of(valueObject)}.Create([])"
                    : "[]";

                return $"                entity.{propertyName} ??= {empty};";
            })
            .ToList();

        return statements.Count == 0
            ? string.Empty
            : "            FillUnsetUnboundedBinaries = static entity =>\n            {\n"
                + string.Join("\n", statements)
                + "\n            },";
    }

    /// <summary>
    /// 記述子の親参照（子の行から親のキーのテキストを読む関数の表）を組み立てる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 対象は列ペア 1 組で、親の主キー（同期対象は単一主キー）を参照し、親も同期対象のリレーションだけ（自己参照を
    /// 含む）。一意制約の列を参照する外部キーと複数列の外部キーは、親のキーを子の行から組み立てられないため出さない
    /// （docs の既知の制限）。
    /// </para>
    /// <para>
    /// キーのテキストは子の外部キー列へ主キーと同じ整形（<see cref="BuildFormatKey"/>）を当てて作る。キーの
    /// テキストは「同じ値が同じ文字列になる」ことだけを要求するので、int と long、親と同じ値オブジェクト（FK 列の VO 型
    /// 統一）のどちらでも親の記述子が作る文字列と一致する。NULL の外部キーは「参照なし」＝null を返す。
    /// </para>
    /// </remarks>
    private string BuildSyncParentReferencesBlock(
        Entity entity,
        string entityClassName,
        ErDiagram diagram,
        IReadOnlySet<Guid> syncTargetIds,
        ExpressionTypeNames typeNames
    )
    {
        var entitiesById = diagram.Entities.ToDictionary(candidate => candidate.Id);
        var columnOwners = diagram
            .Entities.SelectMany(owner => owner.Columns.Select(column => (column.Id, owner)))
            .ToDictionary(pair => pair.Id, pair => pair.owner);
        var references = new List<string>();

        foreach (var relationship in diagram.Relationships)
        {
            if (relationship.ColumnPairs.Count != 1)
            {
                continue;
            }

            var pair = relationship.ColumnPairs[0];

            if (
                !columnOwners.TryGetValue(pair.SourceColumnId, out var parent)
                || !columnOwners.TryGetValue(pair.TargetColumnId, out var child)
                || child.Id != entity.Id
                || !syncTargetIds.Contains(parent.Id)
                || !entitiesById.ContainsKey(parent.Id)
            )
            {
                continue;
            }

            var parentKeys = parent.Columns.Where(column => column.IsPrimaryKey).ToList();

            if (parentKeys.Count != 1 || parentKeys[0].Id != pair.SourceColumnId)
            {
                continue;
            }

            var foreignKey = entity.Columns.First(column => column.Id == pair.TargetColumnId);

            // 型の違う列を結ぶ論理の外部キーでは、子の列だけがキーのテキスト形を持たないことがある（親のキーと比べられない）
            if (!HasSyncKeyText(_columnTypes[foreignKey.Id]))
            {
                continue;
            }

            var propertyName = _nameConverter.ToPropertyName(foreignKey.Name);
            var format = BuildFormatKey(
                "value",
                foreignKey,
                ResolveValueObject(foreignKey),
                typeNames
            );

            // 論理の外部キーは DB に無いので、エンジンが断られた理由を確かめるときに数えない印を付ける
            references.Add(
                $"                new SyncParentReference<{entityClassName}>(\n"
                    + $"                    \"{EscapeNameForCSharpString(parent.TableName)}\",\n"
                    + $"                    entity => entity.{propertyName} is {{ }} value ? {format} : null\n"
                    + (
                        relationship.IsLogical
                            ? "                ) { IsLogical = true },"
                            : "                ),"
                    )
            );
        }

        return references.Count == 0
            ? string.Empty
            : "            ParentReferences =\n            [\n"
                + string.Join("\n", references)
                + "\n            ],";
    }

    /// <summary>
    /// 記述子の、この表を参照する外部キーの並び（<c>LocalReferences</c>）を組み立てる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 図の全リレーションのうち、このテーブルの主キーを列ペア 1 組で参照するものごとに
    /// <c>SELECT DISTINCT "子の列" FROM "子の表" WHERE "子の列" IN (@keys)</c> を 1 本作る（ローカル＝SQLite の引用）。
    /// 子の表が同期対象かどうかは問わない＝実行の範囲外の表・構築時に除外した表・自分自身の行も、ローカルで参照して
    /// いれば削除伝搬はその行を消さない。子の表の名前も載せ、実行時にローカル DB に無い表を照会から外す（同期対象の表
    /// だけでローカル DB を組む構成で、無い表への照会が同期全体を止めないため）。
    /// </para>
    /// <para>
    /// 一意制約を参照する外部キーと複数列の外部キーは載せない（親のキーを子の行の 1 列から読めない＝
    /// <c>ParentReferences</c> と同じ線引き）。子の表がスキーマ修飾（<see cref="IsSchemaQualifiedTable"/>）なら
    /// 載せない（同期はその表を参照元に数えない）。
    /// </para>
    /// </remarks>
    private static string BuildSyncLocalReferencesBlock(Entity entity, ErDiagram diagram)
    {
        var sqls = new List<string>();

        foreach (var (child, childColumn, _) in ListedReferences(entity, diagram))
        {
            var childTable = QuoteIdentifier(child.TableName, "\"", "\"");
            var quotedColumn = QuoteIdentifier(childColumn.Name, "\"", "\"");
            var sql =
                $"new SyncLocalReference({CSharpLiteral(child.TableName)}, "
                + CSharpLiteral(
                    $"SELECT DISTINCT {quotedColumn} FROM {childTable} WHERE {quotedColumn} IN (@keys)"
                )
                + ")";

            if (!sqls.Contains(sql, StringComparer.Ordinal))
            {
                sqls.Add(sql);
            }
        }

        return sqls.Count == 0
            ? string.Empty
            : "            LocalReferences =\n            [\n"
                + string.Join("\n", sqls.Select(sql => $"                {sql},"))
                + "\n            ],";
    }

    /// <summary>
    /// 記述子の、<c>LocalReferences</c> に載らない外部キーでこの表を参照するテーブル名の並び
    /// （<c>UnlistedReferencingTableNames</c>）を組み立てる
    /// </summary>
    /// <remarks>
    /// このテーブルの列を親とする列ペアを持つリレーションのうち、<see cref="ListedReferences"/> が載せないもの
    /// （一意制約を参照する外部キー・複数列の外部キー）の子の表。洗い替えは、範囲の外にこうした表がローカルに在れば、
    /// 行を見ずに断る（参照している行を 1 列から照会できないため）。
    /// </remarks>
    private static string BuildSyncUnlistedReferencingTableNamesBlock(
        Entity entity,
        ErDiagram diagram
    )
    {
        var columnOwners = diagram
            .Entities.SelectMany(owner => owner.Columns.Select(column => (column.Id, owner)))
            .ToDictionary(pair => pair.Id, pair => pair.owner);
        var listed = ListedReferences(entity, diagram)
            .Select(item => item.Relationship)
            .ToHashSet();
        var names = new List<string>();

        foreach (var relationship in diagram.Relationships)
        {
            if (listed.Contains(relationship))
            {
                continue;
            }

            foreach (var pair in relationship.ColumnPairs)
            {
                if (
                    columnOwners.TryGetValue(pair.SourceColumnId, out var parent)
                    && parent.Id == entity.Id
                    && columnOwners.TryGetValue(pair.TargetColumnId, out var child)
                    && !IsSchemaQualifiedTable(child)
                    && !names.Contains(child.TableName, SchemaNames.Comparer)
                )
                {
                    names.Add(child.TableName);
                }
            }
        }

        return names.Count == 0
            ? string.Empty
            : "            UnlistedReferencingTableNames = ["
                + string.Join(", ", names.Select(name => $"\"{EscapeNameForCSharpString(name)}\""))
                + "],";
    }

    /// <summary>
    /// このテーブルの主キーを列ペア 1 組で参照するリレーションを、子の表と子の列とともに列挙する
    /// （<c>LocalReferences</c> に載る参照の正本＝載らない参照は <see cref="BuildSyncUnlistedReferencingTableNamesBlock"/> が拾う）
    /// </summary>
    private static IEnumerable<(
        Entity Child,
        Column ChildColumn,
        Relationship Relationship
    )> ListedReferences(Entity entity, ErDiagram diagram)
    {
        var columnOwners = diagram
            .Entities.SelectMany(owner =>
                owner.Columns.Select(column => (column.Id, Owner: owner, Column: column))
            )
            .ToDictionary(item => item.Id);
        var keys = entity.Columns.Where(column => column.IsPrimaryKey).ToList();

        if (keys.Count != 1)
        {
            yield break;
        }

        foreach (var relationship in diagram.Relationships)
        {
            if (relationship.ColumnPairs.Count != 1)
            {
                continue;
            }

            var pair = relationship.ColumnPairs[0];

            if (
                pair.SourceColumnId == keys[0].Id
                && columnOwners.TryGetValue(pair.TargetColumnId, out var child)
                && !IsSchemaQualifiedTable(child.Owner)
            )
            {
                yield return (child.Owner, child.Column, relationship);
            }
        }
    }

    /// <summary>
    /// 記述子へ載せる除外列（無制限バイナリ列）のアクセサ表（列名 → 読み書きのラムダ）を組み立てる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 同期エンジンは特定のエンティティ型を知らないため、列ごとに名前の違う生成アクセサ
    /// （<c>Read{列}Async</c>）を直接は呼べない。列名で引ける薄い面（<c>ISyncBinaryColumns</c>）を
    /// 固定側の <c>SyncRepositoryBinaryColumns</c> が実装し、エンジンはその面だけを見てコピーする
    /// （＝転送経路が直結でも HTTP でも同じ 1 つの意味論になる）。
    /// </para>
    /// <para>
    /// ラムダの第 1 引数が <c>object</c> なのは、アクセサが具象契約（<c>I{Entity}Repository</c>）の
    /// メンバーで固定側から名指しできないため。具象型を知っているのはこの生成ラムダだけで、
    /// キャストもここに閉じる。
    /// </para>
    /// </remarks>
    private static string BuildSyncBinaryAccessorsBlock(
        IReadOnlyList<string> columns,
        string interfaceName,
        string keyTypeName,
        ExpressionTypeNames typeNames
    )
    {
        if (columns.Count == 0)
        {
            return string.Empty;
        }

        var names = string.Join(", ", columns.Select(column => $"\"{column}\""));
        var entries = string.Join(
            "\n",
            columns.Select(column =>
                $"                [\"{column}\"] = new SyncBinaryColumnAccessor<{keyTypeName}>(\n"
                + "                    (repository, id, destination, cancellationToken) =>\n"
                + $"                        (({interfaceName})repository).Read{column}Async(id, destination, cancellationToken),\n"
                + "                    (repository, id, source, length, cancellationToken) =>\n"
                + $"                        (({interfaceName})repository).Write{column}Async(id, source, length, cancellationToken)\n"
                + "                ),"
            )
        );

        return $"            UnboundedBinaryColumnNames = [{names}],\n"
            + "            UnboundedBinaryAccessors = new Dictionary<\n"
            + "                string,\n"
            + $"                SyncBinaryColumnAccessor<{keyTypeName}>\n"
            + $"            >({typeNames.Of("StringComparer")}.Ordinal)\n"
            + "            {\n"
            + entries
            + "\n            },";
    }

    /// <summary>SQL 識別子を方言のクォートで包む（終端クォート文字を二重化してクォートの脱出を防ぐ）</summary>
    /// <remarks>
    /// 図の名前は自由入力で <c>]</c>（SQL Server）や <c>"</c>（SQLite）を含み得る。二重化しないとクォートが
    /// そこで閉じ、以降が SQL のコードとして解釈される。DDL 側の <c>SqlIdentifier.Escape</c> /
    /// <c>SqliteIdentifier.Escape</c> と同じ規則（方言の終端文字を 2 つ重ねる）。
    /// </remarks>
    private static string QuoteIdentifier(string name, string open, string close) =>
        open + name.Replace(close, close + close) + close;

    /// <summary>文字列を C# の通常文字列リテラル（前後の <c>"</c> 込み）へ変換する</summary>
    /// <remarks>改行も空白 1 つへ畳む（畳まないと 1 行前提の通常リテラルが行をまたいで壊れる）。</remarks>
    private static string CSharpLiteral(string value) =>
        "\"" + EscapeNameForCSharpString(value) + "\"";

    /// <summary>エンティティ変数からミラー版（byte[]）を読む式を組み立てる</summary>
    /// <remarks>
    /// VO 経路は列の NULL 許容宣言に依らず <c>?.Value</c>（＝実行時 null を素通しする）。「NOT NULL 宣言なら
    /// 実体も非 null」は同期の文脈では成り立たない: マルチターゲットの方言変換はローカル側の rowversion 列を
    /// 意図的に NULL 許容へ落とす（未同期行の版は空）し、削除の記録はキーだけのスタブから読むため列宣言と
    /// 無関係に版プロパティが未設定になる。<c>.Value</c> を出すとその両方が NullReferenceException になる。
    /// 実体が非 null のときの結果は変わらない。
    /// </remarks>
    private static string BuildRowVersionRead(
        string variable,
        string propertyName,
        CSharpValueObjectModel? valueObject
    ) => valueObject is null ? $"{variable}.{propertyName}" : $"{variable}.{propertyName}?.Value";

    /// <summary>エンティティへミラー版（byte[]）を書く式を組み立てる</summary>
    /// <remarks>
    /// 非 NULL 許容の列へ null を書くことはできないため空配列へ倒す（「まだ一度も同期していない」の表現は
    /// エンジン側が「null または長さ 0」で受けており、どちらの列定義でも同じ意味になる）。
    /// </remarks>
    private static string BuildRowVersionWrite(
        string propertyName,
        Column column,
        CSharpValueObjectModel? valueObject,
        ExpressionTypeNames typeNames
    )
    {
        if (valueObject is null)
        {
            return column.IsNullable
                ? $"entity.{propertyName} = rowVersion"
                : $"entity.{propertyName} = rowVersion ?? []";
        }

        return column.IsNullable
            ? $"entity.{propertyName} = rowVersion is null ? null : {typeNames.Of(valueObject)}.Create(rowVersion)"
            : $"entity.{propertyName} = {typeNames.Of(valueObject)}.Create(rowVersion ?? [])";
    }

    /// <summary>キー順ページングの SQL（サーバー＝SQL Server）で、前のページの最後のキーと比べる式を組み立てる</summary>
    /// <remarks>
    /// 生 SQL のパラメータは型なしでバインドされ、文字列は nvarchar になる。varchar / char の主キーを nvarchar と
    /// 比べると列の側が nvarchar へ変換され、SQL_* 照合順序では比較の規則が ORDER BY の規則（列の型のまま）と
    /// 食い違う（例: <c>"a-c"</c> と <c>"ab"</c> の順が逆になる）。ページの境目で行を読み飛ばすので、文字列の主キーは
    /// 列と同じ型へ明示的にキャストする。型の名前と宣言長は SQL Server の型マッパーが渡すもの（<c>SqlDbTypeName</c>・
    /// <c>SqlDeclaredLength</c>）を使う。datetime2・date の主キーは、往復書式の文字列で束縛して（<see cref="BindsServerAfterKeyAsText"/>）
    /// datetime2(7) へキャストする（tick と 1753 年より前の値をそのまま運ぶ。date の列は datetime2 へ広げて比べる）。datetime の
    /// 主キーは、生 SQL の束縛（<c>RawSqlMapper.BindParameters</c>）が <c>DateTime</c> を datetime2 で送るので、datetime へ
    /// キャストする。キャストしないと列の側が datetime2 へ広がり、datetime の読み戻した値（.003）が列の値（1/300 秒＝.0033333）より
    /// 小さくなって、同じ行を返し続ける。smalldatetime の値は分ちょうどで、datetime2 へ広げても読み戻した値と等しいので、ほかの型と
    /// 同じくそのまま比べる。
    /// </remarks>
    /// <param name="keyColumn">主キーの列</param>
    /// <param name="serverKey">クォートした主キーの列名</param>
    private string BuildServerAfterKey(Column keyColumn, string serverKey)
    {
        if (BindsServerAfterKeyAsText(keyColumn))
        {
            return "CAST(@afterKey AS datetime2(7))";
        }

        var typeInfo = _columnTypes[keyColumn.Id];
        var length = typeInfo.SqlDeclaredLength switch
        {
            -1 => "max",
            > 0 => typeInfo.SqlDeclaredLength.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            _ => null,
        };
        var sqlType = (typeInfo.SqlDbTypeName, length) switch
        {
            ("VarChar", { } n) => $"varchar({n})",
            ("NVarChar", { } n) => $"nvarchar({n})",
            ("Char", { } n) => $"char({n})",
            ("NChar", { } n) => $"nchar({n})",
            ("DateTime", _) => "datetime",
            _ => null,
        };

        if (sqlType is null)
        {
            return "@afterKey";
        }

        // varchar / char へのキャストは、値をデータベースの既定の照合順序のコードページへ移す。列の照合順序のコードページと違うと、
        // 文字が ? か別の文字へ化ける。1 度も選ばれない枝に列を置くと、式の照合順序が列のものになり、列のコードページで移る
        var value = typeInfo.SqlDbTypeName is "VarChar" or "Char"
            ? $"CASE WHEN 1 = 0 THEN {serverKey} ELSE @afterKey END"
            : "@afterKey";

        return $"CAST({value} AS {sqlType})";
    }

    /// <summary>
    /// キー順ページングの <c>@afterKey</c> を主キーのテキスト形（<c>FormatKey</c>＝日時は Kind を落とした往復書式）で束縛するか：
    /// SQL Server の型が datetime2・date の主キー
    /// </summary>
    /// <remarks>
    /// datetime・smalldatetime の主キーはテキストで束縛しない（7 桁の小数秒の文字列は datetime へキャストできない）。
    /// <c>DateTime</c> のまま束縛する（datetime の主キーは <see cref="BuildServerAfterKey"/> が datetime へキャストする）。
    /// </remarks>
    private bool BindsServerAfterKeyAsText(Column keyColumn) =>
        _columnTypes[keyColumn.Id].SqlDbTypeName is "DateTime2" or "Date";

    /// <summary>主キーの C# の型が、キーのテキスト形を持つか（<see cref="BuildFormatKey"/> と <see cref="BuildParseKey"/> が往復させる型）</summary>
    /// <remarks>
    /// 持たない型（PostgreSQL の配列・<c>IPAddress</c>・<c>IPNetwork</c>）は、同期の 2 つの DB（SQL Server と SQLite）のどちらにも無い。
    /// 型マッパーが新しい型を返すようになったら、往復を確かめてから足す（知らない型を既定の腕へ流すと、コンパイルできない式を書く）。
    /// </remarks>
    /// <param name="typeInfo">主キーの列の解決済み C# 型情報</param>
    internal static bool HasSyncKeyText(CSharpTypeInfo typeInfo) =>
        typeInfo.TypeName.TrimEnd('?')
            is "string"
                or "bool"
                or "byte"
                or "sbyte"
                or "short"
                or "ushort"
                or "int"
                or "uint"
                or "long"
                or "ulong"
                or "float"
                or "double"
                or "decimal"
                or "byte[]"
                or "Guid"
                or "DateTime"
                or "DateTimeOffset"
                or "DateOnly"
                or "TimeOnly"
                or "TimeSpan";

    /// <summary>主キーをキーのテキスト形へ変換する式を組み立てる</summary>
    /// <remarks>
    /// テキスト形は「往復できること」と「同じ値が同じ文字列になること」だけを要求する（照合は序数比較）。
    /// 文化圏に依存する既定の書式は使わず、数値・日時は不変文化・往復書式で書く。
    /// </remarks>
    private string BuildFormatKey(
        string variable,
        Column column,
        CSharpValueObjectModel? valueObject,
        ExpressionTypeNames typeNames
    )
    {
        var access = valueObject is null ? variable : $"{variable}.Value";
        var underlying = _columnTypes[column.Id].TypeName.TrimEnd('?');
        var invariant = $"{typeNames.Of("CultureInfo")}.InvariantCulture";

        return underlying switch
        {
            "string" => access,
            "byte[]" => $"{typeNames.Of("Convert")}.ToHexString({access})",
            "Guid" => $"{access}.ToString()",
            // DateTime は Kind を落とす（どちらの DB も Kind を持たず、読み戻した行は Unspecified になる＝Kind つきの
            // テキストは同じ行のテキストと一致しない）。DateTimeOffset はオフセットが値の一部なのでそのまま
            "DateTime" =>
                $"{typeNames.Of("DateTime")}.SpecifyKind({access}, {typeNames.Of("DateTimeKind")}.Unspecified).ToString(\"o\", {invariant})",
            "DateTimeOffset" => $"{access}.ToString(\"o\", {invariant})",
            // decimal はスケールを正規化し、指数表記を使わない（書式は SyncKeyText.FormatDecimal の 1 つ）
            "decimal" => $"{typeNames.Of("SyncKeyText")}.FormatDecimal({access})",
            // TimeSpan は書式を取る ToString(IFormatProvider) を持たない（既定の形ではコンパイルできない）。TimeOnly の既定の形は
            // 秒を落として往復しない（"HH:mm"）。どちらも不変の往復書式で書く。DateOnly は既定の形（"MM/dd/yyyy"）で往復する
            "TimeSpan" => $"{access}.ToString(\"c\", {invariant})",
            "TimeOnly" => $"{access}.ToString(\"O\", {invariant})",
            _ => $"{access}.ToString({invariant})",
        };
    }

    /// <summary>キーのテキスト形から主キーを復元する式を組み立てる</summary>
    private string BuildParseKey(
        Column column,
        CSharpValueObjectModel? valueObject,
        ExpressionTypeNames typeNames
    )
    {
        var underlying = _columnTypes[column.Id].TypeName.TrimEnd('?');
        var invariant = $"{typeNames.Of("CultureInfo")}.InvariantCulture";
        var parsed = underlying switch
        {
            "string" => "keyText",
            "byte[]" => $"{typeNames.Of("Convert")}.FromHexString(keyText)",
            "Guid" => $"{typeNames.Of("Guid")}.Parse(keyText)",
            "DateTime" =>
                $"{typeNames.Of("DateTime")}.Parse({typeNames.Of("SyncKeyText")}.WithoutDateTimeKind(keyText), {invariant}, {typeNames.Of("DateTimeStyles")}.RoundtripKind)",
            "DateTimeOffset" =>
                $"{typeNames.Of("DateTimeOffset")}.Parse(keyText, {invariant}, {typeNames.Of("DateTimeStyles")}.RoundtripKind)",
            "TimeSpan" => $"{typeNames.Of("TimeSpan")}.ParseExact(keyText, \"c\", {invariant})",
            "TimeOnly" => $"{typeNames.Of("TimeOnly")}.ParseExact(keyText, \"O\", {invariant})",
            "decimal" => $"{typeNames.Of("SyncKeyText")}.ParseDecimal(keyText)",
            // bool は書式を取る Parse を明示的な実装でしか持たない
            "bool" => "bool.Parse(keyText)",
            _ => $"{underlying}.Parse(keyText, {invariant})",
        };

        return valueObject is null ? parsed : $"{typeNames.Of(valueObject)}.Create({parsed})";
    }
}
