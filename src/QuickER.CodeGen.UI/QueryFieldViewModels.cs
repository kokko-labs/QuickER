using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI.Resources;
using QuickER.Model;

namespace QuickER.CodeGen.UI;

/// <summary>
/// クエリの子行（パラメータ・射影フィールド）に共通する「列参照で型付けする欄」の基底 ViewModel
/// </summary>
/// <remarks>
/// 参照元列（<see cref="SourceColumnId"/>）を選ぶと型トークン（<see cref="Type"/>）の表示は列の宣言型に追従し、
/// 手入力は不可（<see cref="IsTypeEditable"/> が false）になる。「なし」へ戻すと、列を選ぶ前の手入力値へ戻す。
/// 手入力値が無い（列つきで読み込んだ行）ときは、外していた列の型を中立トークンへ変換した値にし、変換できなければ空にする
/// （列の宣言型は DB の型表記で、型トークンとしては解決できないため、そのまま残すと保存後に生成で失敗する）。
/// 型トークン導出関数は必須（非 null）とし、両方の子行で同一の挙動に揃える
/// （nullable にすると、導出関数を渡さない子行だけ列選択時に型が追従しないドリフトが起きる）。
/// </remarks>
public abstract partial class QueryFieldViewModelBase : ObservableObject
{
    /// <summary>参照元列 ID から型の表示（列の宣言型）を導出する関数</summary>
    private readonly Func<Guid?, string?> _deriveToken;

    /// <summary>参照元列 ID から中立の型トークンを導出する関数（「なし」へ戻したときの既定値。導出できなければ null）</summary>
    private readonly Func<Guid, string?> _deriveCanonicalToken;

    /// <summary>型トークンを図の方言で判定する関数</summary>
    private readonly Func<string, QueryTypeTokenResolution> _resolveType;

    /// <summary>列を選ぶ直前に入っていた型トークン（「なし」へ戻したときに戻す値）</summary>
    private string _manualType = string.Empty;

    /// <summary>型トークン導出関数を注入して構築する</summary>
    /// <param name="deriveToken">参照元列 ID → 型の表示（列の宣言型）の導出関数</param>
    /// <param name="deriveCanonicalToken">
    /// 参照元列 ID → 中立の型トークンの導出関数（列を「なし」へ戻したとき、手入力値が無ければ使う。省略時は導出しない）
    /// </param>
    /// <param name="resolveType">型トークンを図の方言で判定する関数（省略時は判定しない）</param>
    protected QueryFieldViewModelBase(
        Func<Guid?, string?> deriveToken,
        Func<Guid, string?>? deriveCanonicalToken = null,
        Func<string, QueryTypeTokenResolution>? resolveType = null
    )
    {
        ArgumentNullException.ThrowIfNull(deriveToken);
        _deriveToken = deriveToken;
        _deriveCanonicalToken = deriveCanonicalToken ?? (_ => null);
        _resolveType = resolveType ?? (_ => QueryTypeTokenResolution.Unknown);
    }

    /// <summary>名前（パラメータ名・射影 DTO のプロパティ名）</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>型トークン（方言中立。例: <c>int32</c> / <c>string(50)</c>。列参照時は列由来・編集不可）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TypeProblem))]
    private string _type = "int32";

    /// <summary>型付けの参照元列 ID（null＝型トークンで型付け）。列を選ぶと VO 有効の図では VO 型になる</summary>
    [ObservableProperty]
    private Guid? _sourceColumnId;

    /// <summary>型トークンを手入力できるか（列参照でないときのみ）</summary>
    public bool IsTypeEditable => SourceColumnId is null;

    /// <summary>手入力した型トークンを図の方言で使えない理由と直し方（使える・列から借りている・判定できないときは空）</summary>
    /// <remarks>列から借りている間の <see cref="Type"/> は列の DB の型の表記で、型トークンではないので判定しない。</remarks>
    public string TypeProblem =>
        IsTypeEditable && ResolveTypeToken().Message is { } message
            ? message.Format(null)
            : string.Empty;

    /// <summary>型の欄の型トークンを図の方言で判定する（列から借りている間の <see cref="Type"/> には使わない）</summary>
    protected QueryTypeTokenResolution ResolveTypeToken() => _resolveType(Type);

    partial void OnSourceColumnIdChanged(Guid? oldValue, Guid? newValue)
    {
        if (newValue is not null)
        {
            // 「なし」から列を選んだときは、それまでの型トークンを手入力値として覚える（列から列への切替では覚え直さない）
            if (oldValue is null)
            {
                _manualType = Type;
            }

            // 参照元列を選ぶと型表示は列由来になる
            if (_deriveToken(newValue) is { } token)
            {
                Type = token;
            }
        }
        else if (oldValue is { } previousColumnId)
        {
            // 「なし」へ戻したときは列を選ぶ前の手入力値へ戻す。無ければ外した列の型の中立トークン（変換できなければ空）
            Type = !string.IsNullOrWhiteSpace(_manualType)
                ? _manualType
                : _deriveCanonicalToken(previousColumnId) ?? string.Empty;
        }

        OnPropertyChanged(nameof(IsTypeEditable));
        OnPropertyChanged(nameof(TypeProblem));
    }
}

/// <summary>クエリパラメータ 1 件の編集用 ViewModel</summary>
public partial class QueryParameterViewModel : QueryFieldViewModelBase
{
    /// <summary>参照元列 ID から C# の型の名前を引く関数（引けなければ null）</summary>
    private readonly Func<Guid, string?> _findColumnTypeName;

    /// <summary>型トークン導出関数を注入して構築する（既定の名前は <c>param</c>）</summary>
    /// <param name="deriveToken">参照元列 ID → 型の表示（列の宣言型）の導出関数</param>
    /// <param name="deriveCanonicalToken">参照元列 ID → 中立の型トークンの導出関数（省略時は導出しない）</param>
    /// <param name="resolveType">型トークンを図の方言で判定する関数（省略時は判定しない）</param>
    /// <param name="findColumnTypeName">参照元列 ID → C# の型の名前の関数（省略時は判定しない）</param>
    public QueryParameterViewModel(
        Func<Guid?, string?> deriveToken,
        Func<Guid, string?>? deriveCanonicalToken = null,
        Func<string, QueryTypeTokenResolution>? resolveType = null,
        Func<Guid, string?>? findColumnTypeName = null
    )
        : base(deriveToken, deriveCanonicalToken, resolveType)
    {
        _findColumnTypeName = findColumnTypeName ?? (_ => null);
        Name = "param";
    }

    /// <summary>リスト型か（IN 条件用）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OmissionProblem))]
    private bool _isList;

    /// <summary>引数が null（「空」の印なら空文字列も）のとき、このパラメータを使う条件の項を外すか</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OmissionProblem))]
    private QueryParameterOmission _omitWhen;

    /// <summary>生 SQL・手動実装のクエリで引数に null を渡せるか</summary>
    [ObservableProperty]
    private bool _allowNull;

    /// <summary>「null・空なら外す」をこの型で使えない理由と直し方（使える・型を引けないときは空）</summary>
    /// <remarks>
    /// 印の欄を表示しているか（簡易 DSL か）は見ない。知らせる側が <see cref="QueryItemViewModel.ShowOmitWhen"/> と合わせて見る。
    /// 使えない型トークンは <see cref="QueryFieldViewModelBase.TypeProblem"/> だけが知らせる（C# の型を引けないので、ここは空になる）。
    /// </remarks>
    public string OmissionProblem
    {
        get
        {
            var typeName = SourceColumnId is { } columnId
                ? _findColumnTypeName(columnId)
                : ResolveTypeToken().Type?.TypeName;

            return QueryDefinitionRules.IsEmptyOmissionUnusable(OmitWhen, IsList, typeName)
                ? string.Format(
                    Strings.QueryDialog_ParamEmptyOmissionUnusable,
                    typeName,
                    Strings.QueryDialog_ParamOmitWhenNullOrEmpty,
                    Strings.QueryDialog_ParamOmitWhenNull
                )
                : string.Empty;
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        // 型の入力と参照元列の変更は、どちらも TypeProblem の通知を出す（印を使えるかも同じ型で決まる）
        if (e.PropertyName == nameof(TypeProblem))
        {
            OnPropertyChanged(nameof(OmissionProblem));
        }
    }

    /// <summary>印の選択肢（常に使う・null なら外す・null・空なら外す）</summary>
    public IReadOnlyList<QueryParameterOmissionOption> OmissionOptions => AllOmissionOptions;

    private static readonly IReadOnlyList<QueryParameterOmissionOption> AllOmissionOptions =
    [
        new(QueryParameterOmission.Never, Strings.QueryDialog_ParamOmitNever),
        new(QueryParameterOmission.WhenNull, Strings.QueryDialog_ParamOmitWhenNull),
        new(QueryParameterOmission.WhenNullOrEmpty, Strings.QueryDialog_ParamOmitWhenNullOrEmpty),
    ];
}

/// <summary>省略できるパラメータの印の選択肢 1 件（値と表示名）</summary>
/// <param name="Value">印</param>
/// <param name="Label">表示名</param>
public sealed record QueryParameterOmissionOption(QueryParameterOmission Value, string Label);

/// <summary>並び順 1 件の編集用 ViewModel</summary>
public partial class QueryOrderingViewModel : ObservableObject
{
    /// <summary>並び替えキーの列 ID</summary>
    [ObservableProperty]
    private Guid _columnId;

    /// <summary>降順か（既定は昇順）</summary>
    [ObservableProperty]
    private bool _descending;
}

/// <summary>射影フィールド 1 件の編集用 ViewModel</summary>
public partial class ProjectionFieldViewModel : QueryFieldViewModelBase
{
    /// <summary>型トークン導出関数を注入して構築する（既定の名前は <c>Field</c>）</summary>
    /// <param name="deriveToken">参照元列 ID → 型の表示（列の宣言型）の導出関数</param>
    /// <param name="deriveCanonicalToken">参照元列 ID → 中立の型トークンの導出関数（省略時は導出しない）</param>
    /// <param name="resolveType">型トークンを図の方言で判定する関数（省略時は判定しない）</param>
    public ProjectionFieldViewModel(
        Func<Guid?, string?> deriveToken,
        Func<Guid, string?>? deriveCanonicalToken = null,
        Func<string, QueryTypeTokenResolution>? resolveType = null
    )
        : base(deriveToken, deriveCanonicalToken, resolveType)
    {
        Name = "Field";
    }

    /// <summary>生成 DTO のプロパティを NULL 許容にするか（null＝自動。UI では編集せず定義の値を保持する）</summary>
    public bool? IsNullable { get; set; }
}

/// <summary>列ドロップダウンの選択肢（並び順・射影の参照元列）</summary>
/// <param name="Id">列 ID（「なし＝自由フィールド」のときは null）</param>
/// <param name="Name">表示名</param>
public sealed record ColumnChoice(Guid? Id, string Name)
{
    /// <summary>「なし＝自由フィールド」を表す選択肢（表示名は呼び出し側で差し替える）</summary>
    public static ColumnChoice None { get; } =
        new(null, QuickER.CodeGen.UI.Resources.Strings.QueryDialog_FieldSourceNone);
}

/// <summary>パラメータの型の参照元列のドロップダウンの選択肢（図のどの表の列も選べる）</summary>
/// <remarks>
/// <para>
/// 選択肢は列の Id ごとに 1 つのインスタンスを使い続け、クエリの表を切り替えたときは表示名
/// （<see cref="Name"/>。クエリの表の列は列名だけ、ほかの表の列は「表.列」）を書き換えて並べ替えるだけにする。
/// 選択中の項目が ItemsSource から一度でも外れると、ComboBox が null を書き戻して借りた列の参照を消すため。
/// </para>
/// </remarks>
public sealed partial class ParameterColumnChoice : ObservableObject
{
    /// <summary>列 ID を持つ選択肢を作る</summary>
    /// <param name="id">列 ID（「なし」は null）</param>
    /// <param name="name">表示名</param>
    public ParameterColumnChoice(Guid? id, string name)
    {
        Id = id;
        _name = name;
    }

    /// <summary>列 ID（「なし＝型トークンで型付け」のときは null）</summary>
    public Guid? Id { get; }

    /// <summary>表示名（クエリの表の列は列名だけ、ほかの表の列は「表.列」）</summary>
    [ObservableProperty]
    private string _name;
}
