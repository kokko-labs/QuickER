using System.Text.Json.Serialization;

namespace QuickER.Model;

/// <summary>
/// リレーション（外部キー）を構成する列ペア 1 組を表すモデル
/// JSON シリアライズの対象
/// </summary>
/// <remarks>
/// 複合外部キーは <see cref="Relationship.ColumnPairs"/> へ宣言順で複数組を並べて表現する。
/// 1 組だけなら単列外部キーになる。
/// </remarks>
public class RelationshipColumnPair
{
    /// <summary>JSON デシリアライズ用の既定コンストラクタ</summary>
    public RelationshipColumnPair() { }

    /// <summary>親列・子列を指定して列ペアを生成する</summary>
    /// <param name="sourceColumnId">起点（親・被参照）エンティティ側の列 ID</param>
    /// <param name="targetColumnId">終点（子・外部キー保有）エンティティ側の列 ID</param>
    public RelationshipColumnPair(Guid sourceColumnId, Guid targetColumnId)
    {
        SourceColumnId = sourceColumnId;
        TargetColumnId = targetColumnId;
    }

    /// <summary>起点エンティティ側（親・被参照）の列 ID</summary>
    public Guid SourceColumnId { get; set; }

    /// <summary>終点エンティティ側（子・外部キー保有）の列 ID</summary>
    public Guid TargetColumnId { get; set; }

    /// <summary>列ペアを複製する</summary>
    /// <param name="columnIdMap">
    /// 旧カラム ID → 新カラム ID の対応表。<c>null</c> または対応が無い ID はそのまま維持する
    /// </param>
    public RelationshipColumnPair Clone(IReadOnlyDictionary<Guid, Guid>? columnIdMap = null) =>
        new(MapId(SourceColumnId, columnIdMap), MapId(TargetColumnId, columnIdMap));

    /// <summary>対応表があれば ID を差し替える（無ければそのまま返す）</summary>
    private static Guid MapId(Guid id, IReadOnlyDictionary<Guid, Guid>? columnIdMap) =>
        columnIdMap is not null && columnIdMap.TryGetValue(id, out var mapped) ? mapped : id;
}

/// <summary>
/// 2 つのエンティティを結ぶリレーション（関連）を表すモデル
/// JSON シリアライズの対象
/// </summary>
public class Relationship
{
    /// <summary>リレーションの一意識別子</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>関連の起点となる <see cref="Entity"/> の ID</summary>
    public Guid SourceEntityId { get; set; }

    /// <summary>関連の終点となる <see cref="Entity"/> の ID</summary>
    public Guid TargetEntityId { get; set; }

    /// <summary>関連の種類（1対1 / 1対多 / 多対多）</summary>
    public RelationshipType Type { get; set; } = RelationshipType.OneToMany;

    /// <summary>外部キーを構成する列ペアの一覧（宣言順。複合外部キーは 2 組以上になる）</summary>
    /// <remarks>
    /// <b>列ペアがこのリレーションの外部キー定義の唯一の正本</b>で、推測によるフォールバックは行わない。
    /// 空リスト（多対多・列未設定）のリレーションは DDL の <c>FOREIGN KEY</c> 句・外部キー差分の
    /// 対象外としてスキップされる。
    /// </remarks>
    public List<RelationshipColumnPair> ColumnPairs { get; set; } = [];

    private string? _constraintName;

    /// <summary>DB から取り込んだ外部キー制約名（手動作成のリレーションでは <c>null</c>）</summary>
    /// <remarks>代入した名前の前後の空白は除く（<see cref="Entity.TableName"/> と同じ規則）。</remarks>
    public string? ConstraintName
    {
        get => _constraintName;
        set => _constraintName = value?.Trim();
    }

    /// <summary>親行削除時の参照アクション</summary>
    public ForeignKeyReferentialAction OnDelete { get; set; } =
        ForeignKeyReferentialAction.NoAction;

    /// <summary>親キー更新時の参照アクション</summary>
    public ForeignKeyReferentialAction OnUpdate { get; set; } =
        ForeignKeyReferentialAction.NoAction;

    /// <summary>DB に外部キーを作らない論理のリレーションか（既定は <c>false</c>＝DB に作る）</summary>
    /// <remarks>
    /// <para>
    /// 論理のリレーションは図の上と生成コードでは本物のリレーションと同じに扱い、DDL・差分・同期には出さない
    /// （DDL・差分の入口が <see cref="LogicalConstraints.ForDatabase(ErDiagram)"/> で取り除く）。
    /// 名前の無い論理のリレーションは既定名を取らない（<see cref="ConstraintNames.ResolveForeignKeyNames"/>）。
    /// </para>
    /// <para>
    /// 図ファイルには <c>true</c> のときだけ書く（キーが無ければ <c>false</c>。使っていない図のファイルは保存で変わらない）。
    /// </para>
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsLogical { get; set; }

    /// <summary>親から子へのナビゲーションをグラフ保存の対象にしないか（既定は <c>false</c>＝グラフ保存で子も書く）</summary>
    /// <remarks>
    /// <para>
    /// 印のあるリレーションの親から子へのナビゲーションは、生成コードのグラフ保存・<c>IncludeGraph()</c>・
    /// <c>MarkAdded(includeChildren: true)</c>・<c>cascadeDelete</c> の閉包から外れる。名前付きクエリの Include では子を読める。
    /// </para>
    /// <para>
    /// 生成器がナビゲーションを作るリレーション（多対多でなく、列ペアがちょうど 1 組）でだけ効く。
    /// ほかのリレーションでも値は保つ（列ペア・種類を変えればまた効く）。図が印を持つかの判定は <see cref="GraphSaveExclusions.HasAny"/>。
    /// </para>
    /// <para>
    /// 図ファイルには <c>true</c> のときだけ書く（キーが無ければ <c>false</c>。使っていない図のファイルは保存で変わらない）。
    /// </para>
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExcludeFromGraphSave { get; set; }

    /// <summary>候補と同じ外部キーを定義する既存のリレーションを返す（無ければ null）</summary>
    /// <param name="existing">図の既存のリレーション</param>
    /// <param name="candidate">足す・列ペアを変えようとしているリレーション</param>
    /// <remarks>
    /// <para>
    /// 同じ外部キーとみなすのは、親と子が向きまで同じで、列ペアの (親列, 子列) の組の集合が並びを問わず同じとき。
    /// 種別・制約名・論理の印・参照アクションは見ない（同じ列の組なら DDL に同じ外部キーが 2 本出る）。
    /// 多対多か列ペアを持たない関係は、DDL に外部キーとして出ないので、候補の側でも既存の側でも重複にしない
    /// （手で編集した図は列ペアを持つ多対多を持ちうる）。
    /// 候補と同じ <see cref="Id"/> のリレーション（列ペアを編集している自分自身）は比べない。
    /// </para>
    /// <para>
    /// GUI の列ペアの編集と、内蔵チャット・MCP の <c>add_relationship</c> がこの判定を通す。
    /// 列ペアの集合の比較はこの型の中だけに置き、入口に写しを作らせない。
    /// GUI の作成（リレーション作成モード）は通さない：既定の列ペアを組む <see cref="ForeignKeyColumnResolver.ResolveColumnPairs"/> が、
    /// 同じ子を参照する既存のリレーションの子列を候補から外すので、既存の列ペアと同じ集合にならない。
    /// </para>
    /// </remarks>
    public static Relationship? FindSameForeignKey(
        IEnumerable<Relationship> existing,
        Relationship candidate
    )
    {
        if (!HasForeignKeyShape(candidate))
        {
            return null;
        }

        return existing.FirstOrDefault(relationship =>
            relationship.Id != candidate.Id
            && HasForeignKeyShape(relationship)
            && relationship.SourceEntityId == candidate.SourceEntityId
            && relationship.TargetEntityId == candidate.TargetEntityId
            && HaveSamePairs(relationship.ColumnPairs, candidate.ColumnPairs)
        );
    }

    /// <summary>種別と列ペアの形が外部キーを作りうるか（多対多でなく、列ペアを持つ）</summary>
    /// <param name="relationship">リレーション</param>
    private static bool HasForeignKeyShape(Relationship relationship) =>
        relationship.Type != RelationshipType.ManyToMany && relationship.ColumnPairs.Count > 0;

    /// <summary>2 つの列ペア一覧が、並びを問わず同じ (親列, 子列) の組を持つか</summary>
    /// <param name="left">一方の列ペア</param>
    /// <param name="right">もう一方の列ペア</param>
    private static bool HaveSamePairs(
        IEnumerable<RelationshipColumnPair> left,
        IEnumerable<RelationshipColumnPair> right
    ) =>
        left.Select(pair => (pair.SourceColumnId, pair.TargetColumnId))
            .ToHashSet()
            .SetEquals(right.Select(pair => (pair.SourceColumnId, pair.TargetColumnId)));
}
