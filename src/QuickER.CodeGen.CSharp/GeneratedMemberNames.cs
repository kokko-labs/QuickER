namespace QuickER.CodeGen.CSharp;

/// <summary>生成クラスのメンバー名 1 つと、その出どころ</summary>
/// <typeparam name="TOrigin">出どころの型（生成器は診断の文、名前の入力の判定は図の要素）</typeparam>
/// <param name="Name">メンバー名</param>
/// <param name="Origin">出どころ</param>
internal readonly record struct GeneratedMemberName<TOrigin>(string Name, TOrigin Origin);

/// <summary>EditModel が条件つきで宣言する固定メンバーの、条件が成り立つか</summary>
/// <param name="HasCascadeNavigations">カスケード子を持つか（<c>RegisterChildren</c>）</param>
/// <param name="HasTypedParentModel">親モデルの型が一意に定まるか（<c>ParentModel</c>）</param>
/// <param name="HasRepositoryFace">Repository の契約面があるか（<c>ValidateUniquenessAsync</c>・<c>CheckReferencesAsync</c>）</param>
/// <param name="HasUniqueConstraints">一意制約があるか（<c>UniquenessConstraints</c>）</param>
internal sealed record EditModelFixedMemberConditions(
    bool HasCascadeNavigations,
    bool HasTypedParentModel,
    bool HasRepositoryFace,
    bool HasUniqueConstraints
)
{
    /// <summary>条件が全部成り立つとみなす形（生成の設定と図のほかの部分に依らずに判定する、名前の入力の判定が使う）</summary>
    public static EditModelFixedMemberConditions All { get; } = new(true, true, true, true);
}

/// <summary>
/// 図の名前から決まる、生成クラスのメンバー名の列挙と、ぶつかりの判定の正本
/// </summary>
/// <remarks>
/// <para>
/// 生成器の検査（<c>CSharpGenerationModelBuilder.ValidateGeneratedMemberNames</c>）は構築済みのモデルから、名前の入力の判定
/// （<see cref="GeneratedNameConflicts"/>）は図から、同じ関数へメンバーを渡す。違うのは、条件つきの固定メンバーの条件だけ
/// （生成器は実際の構成と表の形・名前の入力の判定は全部「あり」）。列挙を写すと、テンプレートへメンバーを足したときに
/// 片方だけが取り残され、入力で通した名前を生成が断る。
/// </para>
/// </remarks>
internal static class GeneratedMemberNames
{
    /// <summary>Entity クラスのメンバー名（綴りまで同じ名前のぶつかりを見る）</summary>
    /// <param name="columns">列のプロパティ</param>
    /// <param name="navigations">ナビゲーションのプロパティ</param>
    /// <param name="hasDefaultDisplayName">表の説明の <c>DefaultDisplayName</c> を宣言するか</param>
    /// <param name="fixedOrigin">固定メンバーの名前から出どころを作る関数</param>
    public static IEnumerable<GeneratedMemberName<TOrigin>> ForEntity<TOrigin>(
        IEnumerable<GeneratedMemberName<TOrigin>> columns,
        IEnumerable<GeneratedMemberName<TOrigin>> navigations,
        bool hasDefaultDisplayName,
        Func<string, TOrigin> fixedOrigin
    ) =>
        [
            .. columns,
            .. navigations,
            .. Fixed(
                hasDefaultDisplayName ? GeneratedFixedMemberNames.EntityWithTableDescription : [],
                fixedOrigin
            ),
            // 基底の状態管理メンバー（RowState）は Mapper の状態転送が名前で束縛するため予約する
            // （理由の正本は GeneratedFixedMemberNames.StateTransferReserved の XmlDoc）
            .. Fixed(GeneratedFixedMemberNames.StateTransferReserved, fixedOrigin),
        ];

    /// <summary>エンティティを読み書きする JSON に出るメンバー名（大文字小文字だけ違う名前のぶつかりを見る）</summary>
    /// <param name="columns">列のプロパティ</param>
    /// <param name="navigations">ナビゲーションのプロパティ</param>
    /// <param name="fixedOrigin">固定メンバーの名前から出どころを作る関数</param>
    public static IEnumerable<GeneratedMemberName<TOrigin>> ForEntityJson<TOrigin>(
        IEnumerable<GeneratedMemberName<TOrigin>> columns,
        IEnumerable<GeneratedMemberName<TOrigin>> navigations,
        Func<string, TOrigin> fixedOrigin
    ) =>
        [
            .. columns,
            .. navigations,
            .. Fixed(GeneratedFixedMemberNames.EntityJsonVisibleBase, fixedOrigin),
        ];

    /// <summary>EditModel クラスのメンバー名（綴りまで同じ名前のぶつかりを見る）</summary>
    /// <param name="columns">列のプロパティ（派生名はここで足す）</param>
    /// <param name="navigations">ナビゲーションのプロパティ（裏のフィールドはここで足す）</param>
    /// <param name="conditions">条件つきの固定メンバーの条件</param>
    /// <param name="fixedOrigin">固定メンバーの名前から出どころを作る関数</param>
    public static IEnumerable<GeneratedMemberName<TOrigin>> ForEditModel<TOrigin>(
        IEnumerable<GeneratedMemberName<TOrigin>> columns,
        IEnumerable<GeneratedMemberName<TOrigin>> navigations,
        EditModelFixedMemberConditions conditions,
        Func<string, TOrigin> fixedOrigin
    ) =>
        [
            .. columns.SelectMany(column =>
                ForEditModelColumn(column.Name).Select(name => column with { Name = name })
            ),
            // どのナビゲーション（子コレクション・単数の子・親参照）もバッキングフィールドを持つ
            .. navigations.SelectMany(navigation =>
                new[]
                {
                    navigation,
                    navigation with
                    {
                        Name = CSharpGenerationModelBuilder.ToFieldName(navigation.Name),
                    },
                }
            ),
            .. Fixed(GeneratedFixedMemberNames.EditModelAlways, fixedOrigin),
            // EditModelBase<TSelf> が宣言する位置ヘルパーは per-type には出ないが、列由来プロパティが同名を
            // 取ると基底メンバを隠して型付きの面が壊れるため、予約名として衝突を生成エラーにする
            .. Fixed(GeneratedFixedMemberNames.EditModelPositionHelpers, fixedOrigin),
            .. Fixed(GeneratedFixedMemberNames.StateTransferReserved, fixedOrigin),
            .. Fixed(
                conditions.HasCascadeNavigations
                    ? GeneratedFixedMemberNames.EditModelWithCascadeNavigations
                    : [],
                fixedOrigin
            ),
            .. Fixed(
                conditions.HasTypedParentModel
                    ? GeneratedFixedMemberNames.EditModelWithTypedParentModel
                    : [],
                fixedOrigin
            ),
            .. Fixed(
                conditions.HasRepositoryFace
                    ? GeneratedFixedMemberNames.EditModelWithRepositoryFace
                    : [],
                fixedOrigin
            ),
            .. Fixed(
                conditions.HasUniqueConstraints
                    ? GeneratedFixedMemberNames.EditModelWithUniqueConstraints
                    : [],
                fixedOrigin
            ),
        ];

    /// <summary>EditModel が 1 本の列について宣言するメンバー名（確定値・バインディング文字列・それぞれのフィールド・値変更フック）</summary>
    /// <remarks>
    /// <para>
    /// <see cref="ForEditModel"/> と、自己参照の親参照の名前付け（<c>CollectNamesTakenFromSelfReferenceParents</c>）が同じ列挙を通す。
    /// 値変更フックは Changing / Changed の 2 名だけを返す（各 2 本はシグネチャ違いのオーバーロードで、同名を 2 回返すと
    /// 自分自身を重複と誤検知する）。
    /// </para>
    /// </remarks>
    /// <param name="propertyName">列のプロパティ名</param>
    public static IEnumerable<string> ForEditModelColumn(string propertyName)
    {
        var bindingPropertyName = CSharpGenerationModelBuilder.ToBindingPropertyName(propertyName);

        yield return propertyName;
        yield return CSharpGenerationModelBuilder.ToFieldName(propertyName);
        yield return bindingPropertyName;
        yield return CSharpGenerationModelBuilder.ToFieldName(bindingPropertyName);
        yield return $"On{propertyName}Changing";
        yield return $"On{propertyName}Changed";
    }

    /// <summary>同期の記述子の一覧（<c>GeneratedSyncTables</c>）で、表の記述子とぶつかりうるメンバー名</summary>
    /// <param name="descriptor">表の記述子のプロパティ</param>
    /// <param name="fixedOrigin">固定メンバーの名前から出どころを作る関数</param>
    /// <param name="inheritedOrigin">object から継ぐメンバーの名前から出どころを作る関数</param>
    public static IEnumerable<GeneratedMemberName<TOrigin>> ForSyncTables<TOrigin>(
        GeneratedMemberName<TOrigin> descriptor,
        Func<string, TOrigin> fixedOrigin,
        Func<string, TOrigin> inheritedOrigin
    ) =>
        [
            descriptor,
            .. Fixed(GeneratedFixedMemberNames.SyncTablesFixed, fixedOrigin),
            .. Fixed(GeneratedFixedMemberNames.SyncTablesInherited, inheritedOrigin),
        ];

    /// <summary>1 つのクラスで 2 回以上現れる名前（綴りまで同じもの。出現順）</summary>
    /// <remarks>
    /// 囲むクラス自身の名前も先頭に入れる。メンバー名がクラス名と同じだと CS0542 でコンパイルできないため
    /// （例: テーブル <c>orders</c> の列 <c>order_entity</c> は <c>OrderEntity</c> クラスに同名のプロパティを作る）。
    /// </remarks>
    /// <param name="className">囲むクラスの名前</param>
    /// <param name="classOrigin">囲むクラスの出どころ</param>
    /// <param name="members">クラスのメンバー名</param>
    public static IReadOnlyList<(
        string Name,
        IReadOnlyList<TOrigin> Origins
    )> FindDuplicates<TOrigin>(
        string className,
        TOrigin classOrigin,
        IEnumerable<GeneratedMemberName<TOrigin>> members
    ) =>
        [
            .. members
                .Prepend(new GeneratedMemberName<TOrigin>(className, classOrigin))
                .GroupBy(member => member.Name, StringComparer.Ordinal)
                .Where(group => group.Skip(1).Any())
                .Select(group =>
                    (group.Key, (IReadOnlyList<TOrigin>)[.. group.Select(member => member.Origin)])
                ),
        ];

    /// <summary>大文字小文字だけ違う綴りを含む名前の組（綴りまで同じ名前だけの組は含めない。出現順）</summary>
    /// <remarks>生成する識別子どうしを JSON の規則（大文字小文字を区別しない）で比べる。図の名前の同一性ではない。</remarks>
    /// <param name="members">クラスのメンバー名</param>
    public static IReadOnlyList<(
        IReadOnlyList<string> Spellings,
        IReadOnlyList<TOrigin> Origins
    )> FindCaseVariants<TOrigin>(IEnumerable<GeneratedMemberName<TOrigin>> members) =>
        [
            .. members
                .GroupBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                    (
                        Spellings: (IReadOnlyList<string>)
                            [
                                .. group
                                    .Select(member => member.Name)
                                    .Distinct(StringComparer.Ordinal),
                            ],
                        Origins: (IReadOnlyList<TOrigin>)[.. group.Select(member => member.Origin)]
                    )
                )
                .Where(group => group.Spellings.Count > 1),
        ];

    private static IEnumerable<GeneratedMemberName<TOrigin>> Fixed<TOrigin>(
        IEnumerable<string> names,
        Func<string, TOrigin> origin
    ) => names.Select(name => new GeneratedMemberName<TOrigin>(name, origin(name)));
}
