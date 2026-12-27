using QuickER.CodeGen.CSharp.Resources;

namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 生成クラスが発行する全メンバー名をシンボル表へ集め、同一クラス内の重複を検出する部分
/// </summary>
/// <remarks>
/// <para>
/// 検証は生の <c>ErDiagram</c> ではなく構築済みモデルに対して行う。ナビゲーション名は
/// <c>ResolveAllNavigations</c> の解決結果でしか確定せず、EditModel の派生名（<c>Binding…</c>・
/// <c>_…</c>・<c>…Snapshot</c>）の規則もこのビルダーだけが持つためで、生成前検証
/// （<c>CSharpCodeGenerationService.Validate</c>）側へ置くと派生名規則の第 2 実装が生まれてドリフトの元になる。
/// </para>
/// <para>
/// 列由来プロパティ名の一意性検証（<c>CSharpCodeGenerationService.ValidateColumnPropertyNameUniqueness</c>）
/// とは層が違う。あちらは生成前検証で走り、エラーが出た時点でビルダーへ到達しない（サービスが診断のみを返す）ため、
/// 両方の診断が同時に出ることはない。同名列という最頻の誤りへ「どの列同士か」を並べた具体的なメッセージで先に答える
/// 早期検証として残し、こちらは派生名・ナビゲーションまで含む一般の網として働く。
/// </para>
/// </remarks>
internal sealed partial class CSharpGenerationModelBuilder
{
    /// <summary>
    /// Entity / EditModel の各クラスについて、テンプレートが発行するメンバー名の重複を検出し Error 診断を出す
    /// </summary>
    /// <remarks>
    /// 重複は CS0102（同名メンバーの二重宣言）でコンパイル不能になり、表示名衝突のように「機構を省略して完走」させる
    /// 逃げ道がないため Warning ではなく Error とする（呼び出し側はエラー時にファイルを書き出さない）。
    /// Mapper・Repository・値オブジェクトは列ごとのメンバーを発行しない（Mapper のメンバーは固定名、
    /// 射影 DTO 名の衝突は名前付きクエリ検証の担当）ため対象外。
    /// </remarks>
    private static void ValidateGeneratedMemberNames(
        CSharpGenerationModel model,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        foreach (var entity in model.EntityClasses)
        {
            ReportDuplicateMemberNames(
                entity.ClassName,
                entity.TableName,
                CollectEntityMemberNames(entity),
                diagnostics
            );
            ReportCaseOnlyMemberNames(
                entity.ClassName,
                entity.TableName,
                CollectEntityJsonMemberNames(entity),
                diagnostics
            );

            // 列の読み取り専用インターフェイスのメンバーは EditModel の列のプロパティの部分集合なので、どうしの重複は
            // EditModel の検査が先に断る。ここで見るのは、列のプロパティ名がインターフェイス名と同じ形（CS0542）だけ
            if (entity.ColumnsInterfaceName.Length > 0)
            {
                ReportDuplicateMemberNames(
                    entity.ColumnsInterfaceName,
                    entity.TableName,
                    entity.ColumnsInterfaceMembers.Select(member => new GeneratedMemberName<string>(
                        member.PropertyName,
                        FormatColumnOrigin(member.ColumnName)
                    )),
                    diagnostics
                );
            }
        }

        foreach (var editModel in model.EditModelClasses)
        {
            ReportDuplicateMemberNames(
                editModel.ClassName,
                editModel.TableName,
                CollectEditModelMemberNames(editModel),
                diagnostics
            );
        }

        // 同期の記述子の一覧は同期を生成するときだけ出る（SyncTables は同期を生成しないとき空）
        foreach (var sync in model.SyncTables)
        {
            ReportDuplicateMemberNames(
                SyncTablesClassName,
                sync.TableName,
                CollectSyncTablesMemberNames(sync),
                diagnostics
            );
        }
    }

    /// <summary>同期の記述子の一覧のクラス名（<c>Templates/CSharpRuntime/_10_Sync.scriban</c>）</summary>
    internal const string SyncTablesClassName = "GeneratedSyncTables";

    /// <summary>
    /// 同期の記述子の一覧 <c>GeneratedSyncTables</c> で、表の記述子のプロパティ名とぶつかりうるメンバー名を列挙する（記述子の
    /// プロパティ・一覧の固定メンバー・object から継ぐメンバー）
    /// </summary>
    /// <remarks>
    /// 記述子のプロパティ名どうしは、同じリポジトリ名を作る表の組を型名の検査（<c>GeneratedTypeNames.Analyze</c>）が先に断るので数えない。
    /// </remarks>
    private static IEnumerable<GeneratedMemberName<string>> CollectSyncTablesMemberNames(
        CSharpSyncTableModel sync
    )
    {
        return GeneratedMemberNames.ForSyncTables(
            new GeneratedMemberName<string>(
                sync.DescriptorPropertyName,
                string.Format(Strings.CodeGen_Origin_Table, sync.TableName)
            ),
            FormatFixedMemberOrigin,
            name => string.Format(Strings.CodeGen_Origin_InheritedMember, name)
        );
    }

    /// <summary>
    /// Entity クラスがテンプレートで発行するメンバー名を列挙する
    /// </summary>
    /// <remarks>
    /// 列挙の根拠（<c>Templates/CSharpRuntime/_02_Entities.scriban</c>。テンプレートへメンバーを追加したら
    /// ここと <see cref="GeneratedFixedMemberNames"/> も追随すること）:
    /// <list type="bullet">
    ///   <item><description>L223 <c>public (型) (property_name) { get; set; }</c> ＝列プロパティ</description></item>
    ///   <item><description>L228 <c>public (型) (navigation.property_name) { get; set; }</c> ＝ナビゲーションプロパティ</description></item>
    ///   <item><description>L229-231 <c>protected override string DefaultDisplayName</c> ＝表示名衝突が無く、かつテーブル説明があるときだけ発行される固定メンバー</description></item>
    /// </list>
    /// <c>DefaultDisplayName</c> は列由来・ナビゲーション由来のどちらと衝突しても CS0102 になるため、
    /// 発行条件（<see cref="CSharpClassModel.HasDisplayNameCollision"/> が false かつ
    /// <see cref="CSharpClassModel.DisplayNameDescription"/> が非 null）が成り立つときだけシンボル表へ入れる。
    /// 説明の無いテーブルでは override 自体が出ないため、同名の列があっても診断しない。
    /// 表示名機構の予約名（<c>DisplayName</c>）は衝突しても機構の省略で救えるため、
    /// ここではなく <c>CodeGen_Warning_EntityDisplayNameCollision</c> の警告が担当する。
    /// </remarks>
    private static IEnumerable<GeneratedMemberName<string>> CollectEntityMemberNames(
        CSharpClassModel entity
    ) =>
        GeneratedMemberNames.ForEntity(
            ColumnMembers(entity),
            NavigationMembers(entity.Navigations),
            // テーブル説明があり表示名衝突が無いときだけ DefaultDisplayName の override が発行される
            hasDefaultDisplayName: !entity.HasDisplayNameCollision
                && entity.DisplayNameDescription is not null,
            FormatFixedMemberOrigin
        );

    /// <summary>
    /// エンティティを読み書きする JSON に出るメンバー名（列・ナビゲーション・基底の公開プロパティ）を列挙する
    /// </summary>
    /// <remarks>
    /// JSON の設定（リモートの転送 <c>RemoteJson.Options</c>・SQL Server の Include の読み込み）はどちらもプロパティ名の
    /// 大文字小文字を区別しない。親参照のナビゲーションは <c>[JsonIgnore]</c> が付き得るが、Include の読み込みは
    /// ナビゲーションを読み込み対象へ戻すので数える。EditModel は JSON で読み書きしないので対象外（大文字小文字を区別して
    /// 比べる <see cref="ReportDuplicateMemberNames"/> だけが見る）。
    /// </remarks>
    private static IEnumerable<GeneratedMemberName<string>> CollectEntityJsonMemberNames(
        CSharpClassModel entity
    ) =>
        GeneratedMemberNames.ForEntityJson(
            ColumnMembers(entity),
            NavigationMembers(entity.Navigations),
            FormatFixedMemberOrigin
        );

    private static IEnumerable<GeneratedMemberName<string>> ColumnMembers(
        CSharpClassModel entity
    ) =>
        entity.Properties.Select(property => new GeneratedMemberName<string>(
            property.PropertyName,
            FormatColumnOrigin(property.ColumnName)
        ));

    private static IEnumerable<GeneratedMemberName<string>> NavigationMembers(
        IEnumerable<CSharpNavigationModel> navigations
    ) =>
        navigations.Select(navigation => new GeneratedMemberName<string>(
            navigation.PropertyName,
            FormatNavigationOrigin(navigation)
        ));

    /// <summary>
    /// EditModel クラスがテンプレートで発行するメンバー名を列挙する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 列挙の根拠（<c>Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban</c>。テンプレートへメンバーを
    /// 追加したらここと <see cref="GeneratedFixedMemberNames"/> も追随すること）:
    /// </para>
    /// <list type="bullet">
    ///   <item><description>L2667/L2669 <c>private (型) (p.field_name)</c> ＝確定値のバッキングフィールド（_prop）</description></item>
    ///   <item><description>L2672 <c>private string (p.binding_field_name)</c> ＝バインディング文字列のフィールド（_bindingProp）</description></item>
    ///   <item><description>L2675 <c>public (型) (p.property_name)</c> ＝確定値プロパティ（Prop）</description></item>
    ///   <item><description>L2696-L2705 <c>partial void On(p.property_name)Changing/Changed(...)</c> ＝値変更フック（4 本はシグネチャ違いのオーバーロード同士なので、名前は 2 つだけ登録する）</description></item>
    ///   <item><description>L2708 <c>public string (p.binding_property_name)</c> ＝バインディングプロパティ（BindingProp）</description></item>
    ///   <item><description>L2796/L2805 <c>private (型) (navigation.field_name)</c> ＝ナビゲーションのバッキングフィールド（子コレクション・単数の子・親参照のどれも発行する）</description></item>
    ///   <item><description>L2799/L2808/L2830 <c>public (型) (navigation.property_name)</c> ＝ナビゲーションプロパティ</description></item>
    ///   <item><description>固定メンバー ＝ <see cref="GeneratedFixedMemberNames.EditModelAlways"/>（無条件。位置ヘルパー 4 名は EditModelBase&lt;TSelf&gt; 側の宣言で per-type には出ない。行編集スナップショットも基底の <c>object?[] _valueSnapshot</c> 1 本で per-type の派生名は無い）</description></item>
    ///   <item><description>L2881 <c>RegisterChildren</c> ＝ <see cref="GeneratedFixedMemberNames.EditModelWithCascadeNavigations"/>（カスケード子を持つときのみ）</description></item>
    ///   <item><description>L2912 <c>ParentModel</c> ＝ <see cref="GeneratedFixedMemberNames.EditModelWithTypedParentModel"/>（型付き親モデルがあるときのみ）</description></item>
    ///   <item><description><c>ValidateUniquenessAsync</c> ＝ <see cref="GeneratedFixedMemberNames.EditModelWithRepositoryFace"/>（Repository 契約面があるときのみ）</description></item>
    ///   <item><description><c>_uniquenessConstraints</c> / <c>UniquenessConstraints</c> ＝ <see cref="GeneratedFixedMemberNames.EditModelWithUniqueConstraints"/>（テーブルに UNIQUE 制約があるときのみ）</description></item>
    ///   <item><description><c>RowState</c> ＝ <see cref="GeneratedFixedMemberNames.StateTransferReserved"/>（基底の状態管理メンバー。Mapper の状態転送が名前で束縛するため予約＝per-type には出ない）</description></item>
    /// </list>
    /// <para>
    /// 列の派生名は <see cref="GeneratedMemberNames.ForEditModelColumn"/> が列挙する。値オブジェクト経路（<c>BuildValueObjectEditModelProperty</c>）も
    /// 同じ派生名規則で組み立てるため、VO の有無に依らず正しく列挙できる。
    /// </para>
    /// <para>
    /// 固定メンバーのうち表示名解決ヘルパ（<see cref="GeneratedFixedMemberNames.EditModelDisplayNameHelpers"/>）だけは
    /// 列挙しない。衝突時は表示名機構ごと省略して生成を完走させる救済（Warning）が先に働くため、Error にすると
    /// 救済済みの図を誤って弾く。基底クラス（<c>EditModelBase</c>）にしかない名前も同様に対象外
    /// （同名の列プロパティは <c>new</c> を付けて宣言し、基底のメンバーは基底の型を通して読むので、Error にすると正当な図を弾く）。
    /// </para>
    /// </remarks>
    private static IEnumerable<GeneratedMemberName<string>> CollectEditModelMemberNames(
        CSharpEditModelClassModel editModel
    ) =>
        GeneratedMemberNames.ForEditModel(
            editModel.Properties.Select(property => new GeneratedMemberName<string>(
                property.PropertyName,
                FormatColumnOrigin(property.ColumnName)
            )),
            NavigationMembers(editModel.Navigations),
            new EditModelFixedMemberConditions(
                HasCascadeNavigations: editModel.HasCascadeNavigations,
                HasTypedParentModel: editModel.TypedParentModelTypeName is not null,
                HasRepositoryFace: editModel.HasRepositoryFace,
                HasUniqueConstraints: editModel.HasUniqueConstraints
            ),
            FormatFixedMemberOrigin
        );

    /// <summary>集めたメンバー名を突き合わせ、2 回以上現れた名前を Error 診断として報告する</summary>
    /// <remarks>
    /// 判定は <see cref="GeneratedMemberNames.FindDuplicates"/>（囲むクラス自身の名前も数える）。報告順は出現順。
    /// </remarks>
    private static void ReportDuplicateMemberNames(
        string className,
        string tableName,
        IEnumerable<GeneratedMemberName<string>> members,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        var classOrigin = string.Format(Strings.CodeGen_Origin_ClassName, className);

        foreach (
            var (name, origins) in GeneratedMemberNames.FindDuplicates(
                className,
                classOrigin,
                members
            )
        )
        {
            diagnostics.Add(
                GenerationDiagnostic.Error(
                    string.Format(
                        Strings.CodeGen_Error_GeneratedMemberNameCollision,
                        className,
                        tableName,
                        name,
                        string.Join(", ", origins)
                    )
                )
            );
        }
    }

    /// <summary>
    /// 集めたメンバー名のうち、大文字小文字だけ違う綴りの組を Error 診断として報告する（綴りまで同じ名前は
    /// <see cref="ReportDuplicateMemberNames"/> の担当で、ここでは見ない）
    /// </summary>
    /// <remarks>
    /// エンティティを読み書きする JSON の設定が大文字小文字を区別しないので、コンパイルは通っても実行時に失敗する。
    /// リモートを生成しない構成でも止める（後からリモートを有効にしても図が壊れない・GUI と MCP は構成を知らない）。
    /// 報告順は出現順に固定する（診断の決定性）。
    /// </remarks>
    private static void ReportCaseOnlyMemberNames(
        string className,
        string tableName,
        IEnumerable<GeneratedMemberName<string>> members,
        ICollection<GenerationDiagnostic> diagnostics
    )
    {
        foreach (var (spellings, origins) in GeneratedMemberNames.FindCaseVariants(members))
        {
            diagnostics.Add(
                GenerationDiagnostic.Error(
                    string.Format(
                        Strings.CodeGen_Error_GeneratedMemberNamesDifferOnlyInCase,
                        className,
                        tableName,
                        string.Join(", ", spellings.Select(name => $"'{name}'")),
                        string.Join(", ", origins.Distinct())
                    )
                )
            );
        }
    }

    /// <summary>診断メッセージ用に「列 'xxx'」相当の由来表記を組み立てる</summary>
    private static string FormatColumnOrigin(string columnName) =>
        string.Format(Strings.CodeGen_Origin_Column, columnName);

    /// <summary>診断メッセージ用に「ナビゲーション 'Xxx'」相当の由来表記を組み立てる（自己参照の親参照は、名前の元の外部キーの列を添える）</summary>
    private static string FormatNavigationOrigin(CSharpNavigationModel navigation) =>
        navigation.SelfReferenceForeignKeyColumnName is { } columnName
            ? string.Format(
                Strings.CodeGen_Origin_SelfReferenceParentNavigation,
                navigation.PropertyName,
                columnName
            )
            : string.Format(Strings.CodeGen_Origin_Navigation, navigation.PropertyName);

    /// <summary>診断メッセージ用に「生成インフラの固定メンバー 'Xxx'」相当の由来表記を組み立てる</summary>
    private static string FormatFixedMemberOrigin(string memberName) =>
        string.Format(Strings.CodeGen_Origin_FixedMember, memberName);
}
