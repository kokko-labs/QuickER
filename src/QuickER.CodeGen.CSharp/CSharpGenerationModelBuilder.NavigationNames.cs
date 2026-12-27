using QuickER.Model;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// リレーションごとのナビゲーション名（親側・子側）を決める部分
/// </summary>
/// <remarks>
/// ナビゲーション名を作るのはここだけで、Entity / EditModel / Mapper のナビゲーション（<c>ResolveAllNavigations</c>）と
/// EF Core の Fluent 構成（<c>BuildEfCoreRelationships</c>）が同じ結果を読む。IncludeGraph・API リファレンス・
/// 診断の文言は解決済みのナビゲーションを読むので、自動的に同じ名前になる。名前の入力の判定（<see cref="GeneratedNameConflicts"/>）も
/// 同じ関数を呼ぶ。
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>名前の変換器（状態を持たない。ナビゲーション名は図だけから決まり、ビルダーの実体が無くても決められる）</summary>
    private static readonly CSharpNameConverter NameConverter = new();

    /// <summary>リレーションの親側・子側のナビゲーション名</summary>
    /// <param name="Principal">親（参照される側）が持つ、子へのナビゲーションの名前</param>
    /// <param name="Dependent">子（外部キーを持つ側）が持つ、親への参照の名前</param>
    internal readonly record struct RelationshipNavigationNames(string Principal, string Dependent);

    /// <summary>リレーション ID → ナビゲーション名。<see cref="Build"/> の冒頭で 1 回だけ組み立てる</summary>
    private IReadOnlyDictionary<Guid, RelationshipNavigationNames> _navigationNames =
        new Dictionary<Guid, RelationshipNavigationNames>();

    /// <summary>
    /// ナビゲーションを作る全リレーションについて、親側・子側のナビゲーション名を決める
    /// </summary>
    /// <remarks>
    /// <para>
    /// 通常は相手のテーブル名から作る（親側＝子の複数形〔1 対 1 は単数形〕・子側＝親の単数形）。
    /// </para>
    /// <para>
    /// 同じ（親表, 子表）の組にナビゲーションを作るリレーションが 2 本以上あるときだけ、その組の全リレーションを
    /// 外部キー列由来の役割名（<see cref="CSharpNameConverter.ToRoleName"/>）で区別する＝子側は役割名
    /// （<c>ShipCustomer</c>）、親側は <c>{子の複数形}By{役割名}</c>（1 対 1 は <c>{子の単数形}By{役割名}</c>）。
    /// テーブル名だけで作ると同じ名前のメンバーが 2 つできてコンパイルできない（列名を変えても解消しない）。
    /// 1 本だけの組は従来の名前のまま（既存の生成物を変えない）で、組の全リレーションを同じ規則で名付けるので
    /// リレーションの並び順に依らない。自己参照（親表＝子表）の親側（子へのナビゲーション）も
    /// 同じ規則で、子側（親参照）だけは <see cref="NameSelfReferenceParents"/> が最後に役割名で決める。
    /// </para>
    /// <para>
    /// 2 つのテーブルの間に両方向のリレーションがあると、向きごとの組の規則だけでは名前がぶつかることがある
    /// （customers を親とする 1 対 1 と profiles を親とする 1 対 1 は、customers に子側の <c>Profile</c> と親側の
    /// <c>Profile</c> を作る）。そこで 2 つのテーブルの間の全リレーション（向きを問わない）について、上の規則で
    /// 決めた名前が同じクラスで重なるか（大文字小文字を区別して）を見て、重なるときだけ、その全リレーションを役割名で
    /// 名付け直す。重ならない組（両方向とも 1 対多など）は従来の名前のまま＝名前が変わるのは、従来はメンバー名の
    /// 重複で生成エラーになっていた図だけ。同じ親・子・列ペアの外部キーが 2 本ある図は役割名でも区別できないので、
    /// 生成前の検証（<c>CSharpCodeGenerationService.ValidateDuplicateForeignKeys</c>）が先に止める。
    /// </para>
    /// <para>
    /// 対象は <c>ResolveAllNavigations</c> がナビゲーションを作るリレーションと同じ（多対多・端点不明・
    /// 複合外部キー・列ペアを解決できないものは除く）。
    /// </para>
    /// </remarks>
    internal static Dictionary<Guid, RelationshipNavigationNames> ResolveNavigationNames(
        ErDiagram diagram
    )
    {
        var entitiesById = diagram.Entities.ToDictionary(entity => entity.Id);
        var navigable =
            new List<(Relationship Relationship, Entity Source, Entity Target, Column Dependent)>();

        foreach (var relationship in diagram.Relationships)
        {
            // ナビゲーションを作るかの判定は ResolveAllNavigations・名前付きクエリの Include と共有する
            if (
                NavigableRelationship.Classify(relationship, entitiesById, out var ends)
                    != NavigableRelationshipKind.Navigable
                || ends is null
            )
            {
                continue;
            }

            navigable.Add((relationship, ends.Source, ends.Target, ends.DependentColumn));
        }

        var names = new Dictionary<Guid, RelationshipNavigationNames>();

        // 2 つのテーブルの間の全リレーション（向きを問わない）ごとに名付ける
        foreach (
            var pair in navigable.GroupBy(item => UnorderedPair(item.Source.Id, item.Target.Id))
        )
        {
            var pairNames = new Dictionary<Guid, RelationshipNavigationNames>();

            // 向きごとの組の規則: 同じ（親表, 子表）の組に 2 本以上あれば役割名
            foreach (var group in pair.GroupBy(item => (item.Source.Id, item.Target.Id)))
            {
                var useRoleNames = group.Count() > 1;

                foreach (var item in group)
                {
                    pairNames[item.Relationship.Id] = NameNavigation(item, useRoleNames);
                }
            }

            // 両方向のリレーションで名前が同じクラスに重なるときだけ、2 つのテーブルの間の全リレーションを役割名にする
            if (HasCollidingNavigations(pair, pairNames))
            {
                foreach (var item in pair)
                {
                    pairNames[item.Relationship.Id] = NameNavigation(item, useRoleNames: true);
                }
            }

            foreach (var (id, navigationNames) in pairNames)
            {
                names[id] = navigationNames;
            }
        }

        NameSelfReferenceParents(diagram, navigable, names);
        return names;
    }

    /// <summary>自己参照（親表＝子表）のリレーションの親参照の名前を、ほかの名前が全部決まった後に決める</summary>
    /// <remarks>
    /// <para>
    /// 名前は 1 本だけでも外部キーの列の役割名（<c>parent_id</c> なら <c>Parent</c>）。親の単数形にすると、クラスと同じ語が
    /// 「自分」と「親」のどちらを指すか読めない。
    /// </para>
    /// <para>
    /// 役割名が同じ表のほかのメンバー（基底から見えるメンバーを含む）とぶつかるときだけ <c>{役割名}{表の単数形}</c>（<c>ParentCategory</c>）にする。動かすのは
    /// 自己参照の親参照だけで、子へのナビゲーションとほかの表への親参照の名前は変えない。それでもぶつかる名前は
    /// メンバー名の検査（<c>ValidateGeneratedMemberNames</c>）が Error で名指しする。
    /// </para>
    /// <para>
    /// ぶつかりは大文字小文字を区別せずに、生成の構成に依らず全部のメンバーと比べる（オプションを切り替えても名前が
    /// 変わらないため）。自己参照どうしのぶつかりは両方を動かすので、リレーションの並び順に依らない。
    /// </para>
    /// </remarks>
    /// <param name="diagram">図</param>
    /// <param name="navigable">ナビゲーションを作る全リレーション</param>
    /// <param name="names">決まった名前（自己参照の親参照だけを書き換える）</param>
    private static void NameSelfReferenceParents(
        ErDiagram diagram,
        IReadOnlyList<(
            Relationship Relationship,
            Entity Source,
            Entity Target,
            Column Dependent
        )> navigable,
        Dictionary<Guid, RelationshipNavigationNames> names
    )
    {
        foreach (var entity in diagram.Entities)
        {
            var parents = navigable
                .Where(item => item.Source.Id == entity.Id && item.Target.Id == entity.Id)
                .ToList();

            if (parents.Count == 0)
            {
                continue;
            }

            var taken = CollectNamesTakenFromSelfReferenceParents(entity, navigable, names);
            var singular = NameConverter.ToNavigationName(entity.TableName, collection: false);
            var current = parents.ToDictionary(
                item => item.Relationship.Id,
                item => NameConverter.ToRoleName(item.Dependent.Name, entity.TableName)
            );
            var extended = new HashSet<Guid>();

            // 動かした名前が別の自己参照の役割名とぶつかることがあるので、動かすものが無くなるまで繰り返す（動かすのは 1 本につき 1 回）
            while (true)
            {
                var colliding = current
                    .Where(pair =>
                        !extended.Contains(pair.Key)
                        && (
                            taken.Contains(pair.Value)
                            || current.Any(other =>
                                other.Key != pair.Key
                                && string.Equals(
                                    other.Value,
                                    pair.Value,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            )
                        )
                    )
                    .Select(pair => pair.Key)
                    .ToList();

                if (colliding.Count == 0)
                {
                    break;
                }

                foreach (var id in colliding)
                {
                    current[id] += singular;
                    extended.Add(id);
                }
            }

            foreach (var (id, name) in current)
            {
                names[id] = names[id] with { Dependent = name };
            }
        }
    }

    /// <summary>自己参照の親参照が避ける名前（同じ表の列のメンバー・自己参照の親参照を除くナビゲーション・クラス名・固定メンバー）を集める</summary>
    /// <remarks>EditModel がナビゲーションに添える裏のフィールド（<c>_parent</c>）は比べない。フィールドを宣言するメンバーはどれも本体の名前を並べて宣言するので、本体の名前だけで足りる。</remarks>
    /// <param name="entity">自己参照を持つ表</param>
    /// <param name="navigable">ナビゲーションを作る全リレーション</param>
    /// <param name="names">決まった名前</param>
    private static HashSet<string> CollectNamesTakenFromSelfReferenceParents(
        Entity entity,
        IReadOnlyList<(
            Relationship Relationship,
            Entity Source,
            Entity Target,
            Column Dependent
        )> navigable,
        IReadOnlyDictionary<Guid, RelationshipNavigationNames> names
    )
    {
        // 生成する識別子どうしを、エンティティを読み書きする JSON の規則（大文字小文字を区別しない）で比べる。図の名前の同一性ではない
        var taken = new HashSet<string>(
            GeneratedFixedMemberNames.EntityAndEditModelMembers,
            StringComparer.OrdinalIgnoreCase
        )
        {
            NameConverter.ToEntityClassName(entity.TableName),
            NameConverter.ToEditModelClassName(entity.TableName),
        };

        foreach (var column in entity.Columns)
        {
            taken.UnionWith(
                GeneratedMemberNames.ForEditModelColumn(NameConverter.ToPropertyName(column.Name))
            );
        }

        foreach (var (relationship, source, target, _) in navigable)
        {
            if (source.Id == entity.Id)
            {
                taken.Add(names[relationship.Id].Principal);
            }

            if (target.Id == entity.Id && source.Id != entity.Id)
            {
                taken.Add(names[relationship.Id].Dependent);
            }
        }

        return taken;
    }

    /// <summary>1 本のリレーションの親側・子側のナビゲーション名（役割名を使うかを指定する）</summary>
    private static RelationshipNavigationNames NameNavigation(
        (Relationship Relationship, Entity Source, Entity Target, Column Dependent) item,
        bool useRoleNames
    )
    {
        var collection = item.Relationship.Type == RelationshipType.OneToMany;
        var childNavigation = NameConverter.ToNavigationName(item.Target.TableName, collection);

        if (!useRoleNames)
        {
            return new RelationshipNavigationNames(
                childNavigation,
                NameConverter.ToNavigationName(item.Source.TableName, collection: false)
            );
        }

        var role = NameConverter.ToRoleName(item.Dependent.Name, item.Source.TableName);
        return new RelationshipNavigationNames($"{childNavigation}By{role}", role);
    }

    /// <summary>
    /// 2 つのテーブルの間のリレーションに付けた名前が、同じクラスで重なるか（大文字小文字を区別して）。
    /// 親側の名前は親表のクラスに、子側の名前は子表のクラスに付く（自己参照の子側は、
    /// ほかの名前が決まった後にぶつからない名前を決めるので数えない）
    /// </summary>
    private static bool HasCollidingNavigations(
        IEnumerable<(
            Relationship Relationship,
            Entity Source,
            Entity Target,
            Column Dependent
        )> pair,
        IReadOnlyDictionary<Guid, RelationshipNavigationNames> pairNames
    )
    {
        // 生成する C# の識別子どうしの比較（言語が区別する綴りで重なりを判定する）
        var seen = new HashSet<(Guid EntityId, string Name)>();

        foreach (var (relationship, source, target, _) in pair)
        {
            var navigationNames = pairNames[relationship.Id];

            if (!seen.Add((source.Id, navigationNames.Principal)))
            {
                return true;
            }

            if (source.Id != target.Id && !seen.Add((target.Id, navigationNames.Dependent)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>2 つのテーブルの ID を、並び順に依らない組にする</summary>
    private static (Guid First, Guid Second) UnorderedPair(Guid a, Guid b) =>
        a.CompareTo(b) <= 0 ? (a, b) : (b, a);
}
