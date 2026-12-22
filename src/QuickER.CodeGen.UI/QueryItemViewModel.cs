using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickER.CodeGen.CSharp.Queries;
using QuickER.CodeGen.UI.Resources;
using QuickER.Model;

namespace QuickER.CodeGen.UI;

/// <summary>
/// クエリ定義 1 件の編集用 ViewModel（マスター・ディテールのディテール側）
/// </summary>
/// <remarks>
/// 入力の <see cref="QueryDefinition" /> を複製して構築し、編集はすべてこの複製に対して行う
/// （元の定義は OK 確定まで一切変更しない）。エンティティ・列は図のスナップショットを参照する。
/// </remarks>
public partial class QueryItemViewModel : ObservableObject
{
    /// <summary>編集対象の一意識別子（元定義から引き継ぐ）</summary>
    public Guid Id { get; }

    /// <summary>列名解決・条件検証・シグネチャプレビューに使う図のエンティティ一覧</summary>
    private readonly IReadOnlyList<Entity> _entities;

    /// <summary>図のエンティティ一覧を表の名前の順に並べたもの（パラメータの参照元列のほかの表の並び）</summary>
    /// <remarks>並べ方は <see cref="QueryDialogTableOrder"/>。図の表はダイアログを開いている間変わらないので、作るときに 1 回並べる。</remarks>
    private readonly IReadOnlyList<Entity> _entitiesInTableOrder;

    /// <summary>パラメータが型を借りる列の引き当て（図のどの表の列でもよい）</summary>
    private readonly QueryParameterSources _parameterSources;

    /// <summary>Include の候補の解決に使う図のリレーション一覧</summary>
    private readonly IReadOnlyList<Relationship> _relationships;

    /// <summary>親（ダイアログ VM）へ変更を通知するためのコールバック（OK 可否・重複名の再評価用）</summary>
    private readonly Action? _notifyParent;

    /// <summary>型を引く口（型トークンの判定・列の C# の型・列の型から型トークンへの変換）</summary>
    private readonly QueryDialogTypes _types;

    /// <summary>
    /// 読み込んだ定義の、この画面で編集しない方言（sqlserver / sqlite 以外）の自由 SQL。
    /// MCP の set_query は 5 方言の SQL を受け付けるので、画面が編集しない方言の分も保存時にそのまま戻す
    /// </summary>
    private readonly Dictionary<string, string> _otherDialectSql;

    /// <summary>子コレクションの一括入替中に個別変更フックの発火を抑止するフラグ</summary>
    private bool _suppressChildRefresh;

    /// <summary>クエリ定義の複製から編集用 ViewModel を構築する</summary>
    /// <param name="source">複製元の定義（この参照は変更しない）</param>
    /// <param name="entities">図のエンティティ一覧（列・エンティティ名の解決先）</param>
    /// <param name="notifyParent">編集内容が変わったときに親へ知らせるコールバック</param>
    /// <param name="types">型を引く口（省略時は型を判定しない）</param>
    /// <param name="relationships">図のリレーション一覧（Include の候補の解決先。省略時は候補なし）</param>
    public QueryItemViewModel(
        QueryDefinition source,
        IReadOnlyList<Entity> entities,
        Action? notifyParent = null,
        QueryDialogTypes? types = null,
        IReadOnlyList<Relationship>? relationships = null
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entities);

        Id = source.Id;
        _entities = entities;
        _entitiesInTableOrder = QueryDialogTableOrder.Sort(entities);
        _parameterSources = QueryParameterSources.Of(entities);
        _relationships = relationships ?? [];
        _notifyParent = notifyParent;
        _types = types ?? new QueryDialogTypes(new ErDiagram(), null);
        _otherDialectSql = source
            .Sql.Where(pair => !EditedSqlDialects.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        _suppressChildRefresh = true;
        try
        {
            _entityId = source.EntityId;
            _name = source.Name;
            _description = source.Description;
            _returns = source.Returns;
            _scalarType = source.ScalarType ?? string.Empty;
            _condition = source.Condition ?? string.Empty;
            _hasPaging = source.HasPaging;
            _implementation = source.Implementation;
            _sqlServerSql = source.Sql.TryGetValue("sqlserver", out var mssql)
                ? mssql
                : string.Empty;
            _sqliteSql = source.Sql.TryGetValue("sqlite", out var sqlite) ? sqlite : string.Empty;
            _resultTypeName = source.ResultTypeName ?? string.Empty;
            _includeGraph = source.IncludeGraph;

            foreach (var parameter in source.Parameters)
            {
                // 列参照（Type は保存されない）の表示用型トークンは SourceColumnId 設定時に列から導出される
                Parameters.Add(
                    Track(
                        new QueryParameterViewModel(
                            DeriveParameterToken,
                            DeriveCanonicalToken,
                            _types.Resolve,
                            _types.FindColumnTypeName
                        )
                        {
                            Name = parameter.Name,
                            Type = parameter.Type ?? string.Empty,
                            IsList = parameter.IsList,
                            OmitWhen = parameter.OmitWhen,
                            AllowNull = parameter.AllowNull,
                            SourceColumnId = parameter.SourceColumnId,
                        }
                    )
                );
            }

            foreach (var ordering in source.OrderBy)
            {
                OrderBy.Add(
                    Track(
                        new QueryOrderingViewModel
                        {
                            ColumnId = ordering.ColumnId,
                            Descending = ordering.Descending,
                        }
                    )
                );
            }

            foreach (var field in source.Fields)
            {
                // 列参照（Type は保存されない）の表示用型トークンは SourceColumnId 設定時に列から導出される
                Fields.Add(
                    Track(
                        new ProjectionFieldViewModel(
                            DeriveFieldToken,
                            DeriveCanonicalToken,
                            _types.Resolve
                        )
                        {
                            Name = field.Name,
                            Type = field.Type ?? string.Empty,
                            SourceColumnId = field.SourceColumnId,
                            IsNullable = field.IsNullable,
                        }
                    )
                );
            }

            RebuildAvailableColumns();
            RebuildParameterColumnChoices();
            RebuildIncludeOptions(source.Includes);
        }
        finally
        {
            _suppressChildRefresh = false;
        }

        ValidateCondition();
        ValidateSql();

        // 行の位置で決まる上へ・下への可否は、足す・消す・動かす・表の切り替えのどれで変わっても求め直す
        Parameters.CollectionChanged += (_, _) =>
        {
            MoveParameterUpCommand.NotifyCanExecuteChanged();
            MoveParameterDownCommand.NotifyCanExecuteChanged();
        };
        OrderBy.CollectionChanged += (_, _) =>
        {
            MoveOrderingUpCommand.NotifyCanExecuteChanged();
            MoveOrderingDownCommand.NotifyCanExecuteChanged();
        };
        Fields.CollectionChanged += (_, _) =>
        {
            MoveFieldUpCommand.NotifyCanExecuteChanged();
            MoveFieldDownCommand.NotifyCanExecuteChanged();
        };
    }

    // ===== スカラー/基本プロパティ =====

    /// <summary>クエリが属するエンティティの ID</summary>
    [ObservableProperty]
    private Guid _entityId;

    /// <summary>メソッド名の意味部分（生成時に Async を付与）</summary>
    [ObservableProperty]
    private string _name;

    /// <summary>クエリの説明（生成メソッドの XML コメントに反映）</summary>
    [ObservableProperty]
    private string _description;

    /// <summary>戻り形（一覧・単一・件数・スカラー・射影）</summary>
    [ObservableProperty]
    private QueryReturnShape _returns;

    /// <summary>戻り形がスカラーのときの型トークン（例: <c>decimal(10,2)</c>）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScalarTypeProblem))]
    private string _scalarType;

    /// <summary>検索条件（ミニ DSL）</summary>
    [ObservableProperty]
    private string _condition;

    /// <summary>ページングを有効にするか</summary>
    [ObservableProperty]
    private bool _hasPaging;

    /// <summary>実装方式（ミニ DSL・自由 SQL・manual）</summary>
    [ObservableProperty]
    private QueryImplementationKind _implementation;

    /// <summary>自由 SQL（SQL Server 方言）</summary>
    [ObservableProperty]
    private string _sqlServerSql;

    /// <summary>自由 SQL（SQLite 方言）</summary>
    [ObservableProperty]
    private string _sqliteSql;

    /// <summary>戻り形が射影のときの DTO 型名</summary>
    [ObservableProperty]
    private string _resultTypeName;

    /// <summary>グラフ保存が書く集約（子の一覧を孫まで）を結果の行と一緒に読むか（IncludeGraph）</summary>
    /// <remarks>Include と同じく <see cref="IsIncludeEditable"/> のときだけ表示し、書き出す（画面の値は保つ）。</remarks>
    [ObservableProperty]
    private bool _includeGraph;

    // ===== 子コレクション =====

    /// <summary>パラメータ一覧（生成メソッドの引数）</summary>
    public ObservableCollection<QueryParameterViewModel> Parameters { get; } = new();

    /// <summary>並び順一覧</summary>
    public ObservableCollection<QueryOrderingViewModel> OrderBy { get; } = new();

    /// <summary>射影フィールド一覧</summary>
    public ObservableCollection<ProjectionFieldViewModel> Fields { get; } = new();

    /// <summary>Include（一緒に取るナビゲーション）の選択肢（候補に、図に合わなくなった保存済みの項目を続ける）</summary>
    public ObservableCollection<QueryIncludeOptionViewModel> IncludeOptions { get; } = new();

    /// <summary>並び順・射影の列ドロップダウン用の選択肢（対象エンティティの列）</summary>
    public ObservableCollection<ColumnChoice> AvailableColumns { get; } = new();

    /// <summary>射影フィールドの参照元列ドロップダウン用の選択肢（先頭に「なし＝自由フィールド」）</summary>
    public ObservableCollection<ColumnChoice> AvailableColumnsWithNone { get; } = new();

    /// <summary>パラメータの型の参照元列ドロップダウン用の選択肢（「なし」→ クエリの表の列 → ほかの表の列）</summary>
    public ObservableCollection<ParameterColumnChoice> ParameterColumnChoices { get; } = new();

    // ===== 条件検証 =====

    /// <summary>条件式の診断メッセージ一覧（空なら有効）</summary>
    public ObservableCollection<string> ConditionDiagnostics { get; } = new();

    /// <summary>条件式が有効か（診断なし。ミニ DSL 以外は常に有効）</summary>
    [ObservableProperty]
    private bool _isConditionValid = true;

    // ===== 生 SQL 静的検証 =====

    /// <summary>生 SQL の静的検証メッセージ一覧（方言名つき。空なら問題なし）</summary>
    public ObservableCollection<string> SqlDiagnostics { get; } = new();

    /// <summary>生 SQL に未宣言パラメータが無いか（未使用・複文の警告は OK をブロックしない）</summary>
    [ObservableProperty]
    private bool _isRawSqlValid = true;

    // ===== 表示制御（派生） =====

    /// <summary>選択中エンティティの表示名（マスター一覧のグループ見出しに使う）</summary>
    public string EntityName =>
        _entities.FirstOrDefault(e => e.Id == EntityId)?.TableName ?? string.Empty;

    /// <summary>クエリの表が図の表か（偽の間、右ペインは表の欄のほかを使えない）</summary>
    /// <remarks>
    /// 作成中のクエリ（表をまだ選んでいない）と、図に無い表を指す既存のクエリ（手で書いた図）が偽になる。
    /// どちらも表を選ぶまで、名前・説明とほかのカードを使えなくする（表の無いクエリの列の選択肢は空で、編集しても確定できない）。
    /// </remarks>
    public bool IsEntityResolved => _entities.Any(e => e.Id == EntityId);

    /// <summary>Include を編集できるか（戻り形が一覧・単一で、実装方式が簡易 DSL。判定の正本は生成器と共有）</summary>
    public bool IsIncludeEditable => QueryIncludeRules.SupportsIncludes(Returns, Implementation);

    /// <summary>Include の選択肢が 1 つも無いか（表から直接たどれるリレーションが図に無い。空の欄の代わりに理由を出す）</summary>
    public bool HasNoIncludeOptions => IncludeOptions.Count == 0;

    /// <summary>型の欄の候補（図の方言で使える型トークン。図の方言を解決できなければ空）</summary>
    public IReadOnlyList<string> TypeCandidates => _types.Candidates;

    /// <summary>編集できる状態で、図に合わない保存済みの Include が選択されたままか（OK をブロックする）</summary>
    public bool HasMissingSelectedInclude =>
        IsIncludeEditable && IncludeOptions.Any(option => option.IsMissing && option.IsSelected);

    /// <summary>生成されるメソッド名のプレビュー（空欄なら空・メソッド名にできない名前は入力のまま）</summary>
    /// <remarks>名前の整え方は生成と同じ関数（<see cref="QueryDefinitionRules.ToMethodName"/>）が決める。</remarks>
    public string GeneratedMethodName =>
        string.IsNullOrWhiteSpace(Name)
            ? string.Empty
            : QueryDefinitionRules.ToMethodName(Name) ?? Name;

    // 欄は使えるときだけ表示し、使えない形では書き出さない（画面の値は保つ）。表示（XAML）と書き出し（ToModel）と
    // プレビュー・生 SQL の検証は、下の判定だけを読む。判定の正本は保存の前の規則（QueryDefinitionRules・QueryIncludeRules）

    /// <summary>戻り形＝スカラーのときの型入力欄を表示するか</summary>
    public bool ShowScalarType => Returns == QueryReturnShape.Scalar;

    /// <summary>スカラーの型を図の方言で使えない理由と直し方（使える・欄を表示していない・空欄・判定できないときは空）</summary>
    /// <remarks>空欄は確定を止める構造規則（<see cref="QueryDefinitionRules.Validate"/>）が知らせるので、ここでは重ねない。</remarks>
    public string ScalarTypeProblem =>
        ShowScalarType
        && !string.IsNullOrWhiteSpace(ScalarType)
        && _types.Resolve(ScalarType).Message is { } message
            ? message.Format(null)
            : string.Empty;

    /// <summary>戻り形＝射影のときの射影設定を表示するか</summary>
    public bool ShowProjection => Returns == QueryReturnShape.Projection;

    /// <summary>ページングの欄を表示するか（戻り形が一覧・射影）</summary>
    public bool ShowPaging => QueryDefinitionRules.SupportsPaging(Returns);

    /// <summary>並び順の欄を表示するか（簡易 DSL で、戻り形が一覧・単一・射影）</summary>
    public bool ShowOrderBy => IsDslImplementation && QueryDefinitionRules.SupportsOrderBy(Returns);

    /// <summary>パラメータの null を許す印を表示するか（生 SQL・手動実装）</summary>
    public bool ShowAllowNull => !IsDslImplementation;

    /// <summary>パラメータの条件を外す印を表示するか（簡易 DSL）</summary>
    public bool ShowOmitWhen => IsDslImplementation;

    /// <summary>ページングを使うか（チェックがあり、戻り形がページングを持てる。書き出し・プレビュー・生 SQL の検証が読む）</summary>
    private bool UsesPaging => HasPaging && ShowPaging;

    /// <summary>実装方式＝ミニ DSL のとき（条件欄を有効化・即時検証する）</summary>
    public bool IsDslImplementation => Implementation == QueryImplementationKind.Dsl;

    /// <summary>実装方式＝生 SQL のとき（方言別 SQL 欄を表示する）</summary>
    public bool ShowSqlEditors => Implementation == QueryImplementationKind.Sql;

    /// <summary>戻り形＝スカラーを選べるか（DSL 以外＝生 SQL / 手動実装のときのみ）</summary>
    /// <remarks>
    /// スカラーは生 SQL か手動実装でしか成立しない（DSL は列比較の条件式に閉じる）ため、
    /// DSL のときはラジオを無効化して選ばせない。既に選ばれている場合はフォーム検証が弾く。
    /// </remarks>
    public bool CanSelectScalar => !IsScalarDslConflict(QueryReturnShape.Scalar, Implementation);

    /// <summary>スカラー戻り形×簡易 DSL の組み合わせが不正か（スカラーは生 SQL / 手動実装専用）</summary>
    /// <remarks>
    /// ラジオ無効化（<see cref="CanSelectScalar"/>）・実装方式切替時のリセット・ダイアログのフォーム検証の
    /// 3 箇所の多重防御が、この単一述語を共有する（判定のドリフトを防ぐ）。判定の正本は生成器と共有の
    /// <see cref="QueryDefinitionRules.IsScalarDslConflict"/>。
    /// </remarks>
    public static bool IsScalarDslConflict(
        QueryReturnShape returns,
        QueryImplementationKind implementation
    ) => QueryDefinitionRules.IsScalarDslConflict(returns, implementation);

    // ===== 戻り形ラジオ（bool プロキシ。既存ダイアログの流儀に合わせる） =====

    /// <summary>戻り形＝一覧</summary>
    public bool ReturnsList
    {
        get => Returns == QueryReturnShape.List;
        set
        {
            if (value)
            {
                Returns = QueryReturnShape.List;
            }
        }
    }

    /// <summary>戻り形＝単一</summary>
    public bool ReturnsSingle
    {
        get => Returns == QueryReturnShape.Single;
        set
        {
            if (value)
            {
                Returns = QueryReturnShape.Single;
            }
        }
    }

    /// <summary>戻り形＝件数</summary>
    public bool ReturnsCount
    {
        get => Returns == QueryReturnShape.Count;
        set
        {
            if (value)
            {
                Returns = QueryReturnShape.Count;
            }
        }
    }

    /// <summary>戻り形＝スカラー</summary>
    public bool ReturnsScalar
    {
        get => Returns == QueryReturnShape.Scalar;
        set
        {
            if (value)
            {
                Returns = QueryReturnShape.Scalar;
            }
        }
    }

    /// <summary>戻り形＝射影</summary>
    public bool ReturnsProjection
    {
        get => Returns == QueryReturnShape.Projection;
        set
        {
            if (value)
            {
                Returns = QueryReturnShape.Projection;
            }
        }
    }

    // ===== 実装方式ラジオ（bool プロキシ） =====

    /// <summary>実装方式＝ミニ DSL</summary>
    public bool ImplementationDsl
    {
        get => Implementation == QueryImplementationKind.Dsl;
        set
        {
            if (value)
            {
                Implementation = QueryImplementationKind.Dsl;
            }
        }
    }

    /// <summary>実装方式＝自由 SQL</summary>
    public bool ImplementationSql
    {
        get => Implementation == QueryImplementationKind.Sql;
        set
        {
            if (value)
            {
                Implementation = QueryImplementationKind.Sql;
            }
        }
    }

    /// <summary>実装方式＝manual</summary>
    public bool ImplementationManual
    {
        get => Implementation == QueryImplementationKind.Manual;
        set
        {
            if (value)
            {
                Implementation = QueryImplementationKind.Manual;
            }
        }
    }

    // ===== 変更フック =====

    partial void OnEntityIdChanged(Guid value)
    {
        RebuildAvailableColumns();
        RebuildParameterColumnChoices();
        ClearStaleColumnReferences();

        // 別の表のナビゲーションは引き継げないので、新しい表の候補を選択なしで作り直す
        RebuildIncludeOptions([]);
        OnPropertyChanged(nameof(EntityName));
        OnPropertyChanged(nameof(IsEntityResolved));
        RaiseSignatureChanged();
        ValidateCondition();
        _notifyParent?.Invoke();
    }

    /// <summary>エンティティ変更後、新しいエンティティに存在しない列参照を掃除する</summary>
    /// <remarks>
    /// パラメータの参照元列は図のどの表の列でもよいので、図にある列の参照は残し、図に無い列の参照だけを解除する。
    /// 並び順行は列参照そのものが本体のため行ごと取り除き、射影フィールドは参照元列を
    /// 「なし（自由フィールド）」へ解除する（名前は保持し、型トークンは列を選ぶ前の値か外した列の型の中立トークンになる）。旧参照を残すと
    /// ドロップダウンが空欄のまま確定でき、生成時まで気づけない壊れた定義になるため。
    /// 条件テキストはユーザーの入力文言なので保持し、旧エンティティの列参照は
    /// 条件検証の診断（赤字表示・OK 無効化）として表面化させる。
    /// </remarks>
    private void ClearStaleColumnReferences()
    {
        var validIds = AvailableColumns.Select(c => c.Id).ToHashSet();

        foreach (var ordering in OrderBy.Where(o => !validIds.Contains(o.ColumnId)).ToList())
        {
            OrderBy.Remove(Untrack(ordering));
        }

        foreach (var field in Fields)
        {
            if (field.SourceColumnId is { } id && !validIds.Contains(id))
            {
                field.SourceColumnId = null;
            }
        }

        // パラメータは図のどの表の列からも型を借りられるので、図にある列の参照は表を切り替えても残す。
        // 図に無い列の参照だけを射影フィールドと同じ規則で「トークン型付け」へ解除する
        foreach (var parameter in Parameters)
        {
            if (
                parameter.SourceColumnId is { } parameterColumnId
                && !ResolvesParameterSource(parameterColumnId)
            )
            {
                parameter.SourceColumnId = null;
            }
        }
    }

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(GeneratedMethodName));
        RaiseSignatureChanged();
        _notifyParent?.Invoke();
    }

    partial void OnReturnsChanged(QueryReturnShape value)
    {
        OnPropertyChanged(nameof(ReturnsList));
        OnPropertyChanged(nameof(ReturnsSingle));
        OnPropertyChanged(nameof(ReturnsCount));
        OnPropertyChanged(nameof(ReturnsScalar));
        OnPropertyChanged(nameof(ReturnsProjection));
        OnPropertyChanged(nameof(ShowScalarType));
        OnPropertyChanged(nameof(ScalarTypeProblem));
        OnPropertyChanged(nameof(ShowProjection));
        OnPropertyChanged(nameof(ShowPaging));
        OnPropertyChanged(nameof(ShowOrderBy));
        RaiseIncludeEditableChanged();
        RaiseSignatureChanged();

        // 戻り形でページングを使えるかが変わると、生 SQL から参照できる take / skip が変わる
        ValidateSql();
        _notifyParent?.Invoke();
    }

    partial void OnScalarTypeChanged(string value)
    {
        RaiseSignatureChanged();

        // スカラーの型の有無は生成の構造規則（QueryDefinitionRules）の対象なのでフォーム検証をやり直す
        _notifyParent?.Invoke();
    }

    partial void OnResultTypeNameChanged(string value)
    {
        RaiseSignatureChanged();
        _notifyParent?.Invoke();
    }

    partial void OnIncludeGraphChanged(bool value) => _notifyParent?.Invoke();

    partial void OnConditionChanged(string value) => ValidateCondition();

    partial void OnSqlServerSqlChanged(string value) => ValidateSql();

    partial void OnSqliteSqlChanged(string value) => ValidateSql();

    partial void OnHasPagingChanged(bool value)
    {
        RaiseSignatureChanged();

        // ページングの有無で SQL から参照できる take / skip が変わるため生 SQL 検証をやり直す
        ValidateSql();

        // ページングと戻り形の整合・take / skip とパラメータ名の重複は生成の構造規則の対象
        _notifyParent?.Invoke();
    }

    partial void OnImplementationChanged(QueryImplementationKind value)
    {
        // 簡易 DSL はスカラー戻り値を持てないため、スカラー選択中に DSL へ切り替えたら既定（一覧）へ戻す。
        // 図の読み込み時はフィールド直接代入でここを通らないため、不正な既存定義はフォーム検証が防ぐ
        if (IsScalarDslConflict(Returns, value))
        {
            Returns = QueryReturnShape.List;
        }

        OnPropertyChanged(nameof(ImplementationDsl));
        OnPropertyChanged(nameof(ImplementationSql));
        OnPropertyChanged(nameof(ImplementationManual));
        OnPropertyChanged(nameof(IsDslImplementation));
        OnPropertyChanged(nameof(ShowSqlEditors));
        OnPropertyChanged(nameof(CanSelectScalar));
        OnPropertyChanged(nameof(ShowOrderBy));
        OnPropertyChanged(nameof(ShowAllowNull));
        OnPropertyChanged(nameof(ShowOmitWhen));
        RaiseIncludeEditableChanged();
        RaiseSignatureChanged();
        ValidateCondition();
        ValidateSql();
        _notifyParent?.Invoke();
    }

    partial void OnIsConditionValidChanged(bool value) => _notifyParent?.Invoke();

    partial void OnIsRawSqlValidChanged(bool value) => _notifyParent?.Invoke();

    // ===== 子行の追加・削除コマンド =====

    /// <summary>パラメータ行を追加する</summary>
    [RelayCommand]
    private void AddParameter()
    {
        Parameters.Add(
            Track(
                new QueryParameterViewModel(
                    DeriveParameterToken,
                    DeriveCanonicalToken,
                    _types.Resolve,
                    _types.FindColumnTypeName
                )
                {
                    Name = "param",
                    Type = "int32",
                }
            )
        );
        OnParametersChanged();
    }

    /// <summary>指定パラメータ行を削除する</summary>
    [RelayCommand]
    private void RemoveParameter(QueryParameterViewModel? parameter)
    {
        if (parameter is not null && Parameters.Remove(Untrack(parameter)))
        {
            OnParametersChanged();
        }
    }

    /// <summary>パラメータの一覧か中身が変わったとき、プレビュー・条件と生 SQL の検証・OK 可否を更新する</summary>
    private void OnParametersChanged()
    {
        RaiseSignatureChanged();
        ValidateCondition();
        ValidateSql();
        _notifyParent?.Invoke();
    }

    /// <summary>並び順行を追加する（既定は先頭列・昇順）</summary>
    [RelayCommand]
    private void AddOrdering()
    {
        OrderBy.Add(
            Track(
                new QueryOrderingViewModel
                {
                    ColumnId = AvailableColumns.FirstOrDefault()?.Id ?? Guid.Empty,
                }
            )
        );

        // 並び順の有無と戻り形の整合は生成の構造規則の対象なのでフォーム検証をやり直す
        _notifyParent?.Invoke();
    }

    /// <summary>指定並び順行を削除する</summary>
    [RelayCommand]
    private void RemoveOrdering(QueryOrderingViewModel? ordering)
    {
        if (ordering is not null)
        {
            OrderBy.Remove(Untrack(ordering));
            _notifyParent?.Invoke();
        }
    }

    /// <summary>射影フィールド行を追加する（既定は自由フィールド）</summary>
    [RelayCommand]
    private void AddField()
    {
        Fields.Add(
            Track(
                new ProjectionFieldViewModel(DeriveFieldToken, DeriveCanonicalToken, _types.Resolve)
                {
                    Name = "Field",
                    Type = "int32",
                }
            )
        );
        _notifyParent?.Invoke();
    }

    /// <summary>指定射影フィールド行を削除する</summary>
    [RelayCommand]
    private void RemoveField(ProjectionFieldViewModel? field)
    {
        if (field is not null && Fields.Remove(Untrack(field)))
        {
            _notifyParent?.Invoke();
        }
    }

    // ===== 子行の上へ・下へ =====

    /// <summary>指定パラメータ行を 1 つ上へ動かす（メソッドの引数の並びが変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveParameterUp))]
    private void MoveParameterUp(QueryParameterViewModel? parameter) =>
        MoveRow(Parameters, parameter, -1, OnParametersChanged);

    /// <summary>指定パラメータ行を 1 つ下へ動かす（メソッドの引数の並びが変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveParameterDown))]
    private void MoveParameterDown(QueryParameterViewModel? parameter) =>
        MoveRow(Parameters, parameter, +1, OnParametersChanged);

    /// <summary>指定並び順行を 1 つ上へ動かす（並べ替えの優先順位が変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveOrderingUp))]
    private void MoveOrderingUp(QueryOrderingViewModel? ordering) => MoveRow(OrderBy, ordering, -1);

    /// <summary>指定並び順行を 1 つ下へ動かす（並べ替えの優先順位が変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveOrderingDown))]
    private void MoveOrderingDown(QueryOrderingViewModel? ordering) =>
        MoveRow(OrderBy, ordering, +1);

    /// <summary>指定射影フィールド行を 1 つ上へ動かす（射影の型のプロパティの並びが変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveFieldUp))]
    private void MoveFieldUp(ProjectionFieldViewModel? field) =>
        MoveRow(Fields, field, -1, _notifyParent);

    /// <summary>指定射影フィールド行を 1 つ下へ動かす（射影の型のプロパティの並びが変わる）</summary>
    [RelayCommand(CanExecute = nameof(CanMoveFieldDown))]
    private void MoveFieldDown(ProjectionFieldViewModel? field) =>
        MoveRow(Fields, field, +1, _notifyParent);

    /// <summary>パラメータ行を上へ動かせるか</summary>
    private bool CanMoveParameterUp(QueryParameterViewModel? parameter) =>
        CanMoveRow(Parameters, parameter, -1);

    /// <summary>パラメータ行を下へ動かせるか</summary>
    private bool CanMoveParameterDown(QueryParameterViewModel? parameter) =>
        CanMoveRow(Parameters, parameter, +1);

    /// <summary>並び順行を上へ動かせるか</summary>
    private bool CanMoveOrderingUp(QueryOrderingViewModel? ordering) =>
        CanMoveRow(OrderBy, ordering, -1);

    /// <summary>並び順行を下へ動かせるか</summary>
    private bool CanMoveOrderingDown(QueryOrderingViewModel? ordering) =>
        CanMoveRow(OrderBy, ordering, +1);

    /// <summary>射影フィールド行を上へ動かせるか</summary>
    private bool CanMoveFieldUp(ProjectionFieldViewModel? field) => CanMoveRow(Fields, field, -1);

    /// <summary>射影フィールド行を下へ動かせるか</summary>
    private bool CanMoveFieldDown(ProjectionFieldViewModel? field) => CanMoveRow(Fields, field, +1);

    /// <summary>行を隣の位置へ動かせるか（一覧にあり、動かす先が端を越えない）</summary>
    /// <param name="rows">行の一覧</param>
    /// <param name="row">動かす行</param>
    /// <param name="offset">動かす向き（-1 は上・+1 は下）</param>
    private static bool CanMoveRow<T>(ObservableCollection<T> rows, T? row, int offset)
        where T : class
    {
        var index = row is null ? -1 : rows.IndexOf(row);
        return index >= 0 && index + offset >= 0 && index + offset < rows.Count;
    }

    /// <summary>行を隣の位置へ動かして、動いたことを知らせる（動かせなければ何もしない）</summary>
    /// <remarks>
    /// 1 回の <see cref="ObservableCollection{T}.Move"/> で動かし、同じインスタンスを残す。消して足すと、行の欄が作り直されて
    /// 選択肢の書き戻しと購読の外し忘れを招く。
    /// </remarks>
    /// <param name="rows">行の一覧</param>
    /// <param name="row">動かす行</param>
    /// <param name="offset">動かす向き（-1 は上・+1 は下）</param>
    /// <param name="moved">
    /// 動かした後に呼ぶ処理（並び順は渡さない。プレビューにも、確定の可否とその文にも並びが出ない）
    /// </param>
    private static void MoveRow<T>(
        ObservableCollection<T> rows,
        T? row,
        int offset,
        Action? moved = null
    )
        where T : class
    {
        if (row is null || !CanMoveRow(rows, row, offset))
        {
            return;
        }

        var index = rows.IndexOf(row);
        rows.Move(index, index + offset);
        moved?.Invoke();
    }

    // ===== モデル化 =====

    /// <summary>編集内容から <see cref="QueryDefinition" /> を組み立てる（Id は保持）</summary>
    public QueryDefinition ToModel()
    {
        var sql = new Dictionary<string, string>();

        if (Implementation == QueryImplementationKind.Sql)
        {
            // この画面で編集しない方言の SQL は読み込んだまま戻す（黙って捨てない）
            foreach (var (dialect, text) in _otherDialectSql)
            {
                sql[dialect] = text;
            }

            if (!string.IsNullOrWhiteSpace(SqlServerSql))
            {
                sql["sqlserver"] = SqlServerSql;
            }

            if (!string.IsNullOrWhiteSpace(SqliteSql))
            {
                sql["sqlite"] = SqliteSql;
            }
        }

        return new QueryDefinition
        {
            Id = Id,
            EntityId = EntityId,
            // 名前の前後の空白はモデルの setter が除く
            Name = Name,
            Description = Description,
            Returns = Returns,
            ScalarType =
                !ShowScalarType || string.IsNullOrWhiteSpace(ScalarType) ? null : ScalarType.Trim(),
            Parameters = Parameters
                .Select(p => new QueryParameter
                {
                    Name = p.Name,
                    // 列参照型付けは列由来で型が決まるため、表示用の型トークンは保存しない
                    Type = p.SourceColumnId is null ? p.Type.Trim() : null,
                    IsList = p.IsList,
                    OmitWhen = ShowOmitWhen ? p.OmitWhen : QueryParameterOmission.Never,
                    AllowNull = ShowAllowNull && p.AllowNull,
                    SourceColumnId = p.SourceColumnId,
                })
                .ToList(),
            Condition =
                Implementation == QueryImplementationKind.Dsl
                && !string.IsNullOrWhiteSpace(Condition)
                    ? Condition
                    : null,
            OrderBy = ShowOrderBy
                ? OrderBy
                    .Select(o => new QueryOrdering
                    {
                        ColumnId = o.ColumnId,
                        Descending = o.Descending,
                    })
                    .ToList()
                : [],
            HasPaging = UsesPaging,
            Implementation = Implementation,
            Sql = sql,
            ResultTypeName =
                !ShowProjection || string.IsNullOrWhiteSpace(ResultTypeName)
                    ? null
                    : ResultTypeName,
            Fields = ShowProjection
                ? Fields
                    .Select(f => new ProjectionField
                    {
                        Name = f.Name,
                        // 列参照は列由来で型が決まるため、表示用の型トークンは保存しない
                        Type = f.SourceColumnId is null ? f.Type.Trim() : null,
                        SourceColumnId = f.SourceColumnId,
                        IsNullable = f.IsNullable,
                    })
                    .ToList()
                : [],
            Includes = BuildIncludes(),
            IncludeGraph = IsIncludeEditable && IncludeGraph,
        };
    }

    /// <summary>選択済みの Include を書き出す（保存されていたものを保存順に、新しく選んだものを候補順に続ける）</summary>
    /// <remarks>編集できない形（件数・スカラー・射影・生 SQL・手動実装）では空にする。画面の選択は保つ。</remarks>
    private List<QueryInclude> BuildIncludes()
    {
        if (!IsIncludeEditable)
        {
            return [];
        }

        // OrderBy は安定なので、保存されていなかったものは候補順のまま後ろに並ぶ
        return IncludeOptions
            .Where(option => option.IsSelected)
            .OrderBy(option => option.StoredIndex ?? int.MaxValue)
            .Select(option => new QueryInclude
            {
                RelationshipId = option.RelationshipId,
                End = option.End,
            })
            .ToList();
    }

    // ===== 内部処理 =====

    /// <summary>Include の編集可否の変更を通知する（OK 可否は欠けた項目の判定が変わるので親も再評価する）</summary>
    private void RaiseIncludeEditableChanged()
    {
        OnPropertyChanged(nameof(IsIncludeEditable));
        OnPropertyChanged(nameof(HasMissingSelectedInclude));
    }

    /// <summary>Include の選択が変わったとき、欠けた項目の判定と OK 可否を更新する</summary>
    private void OnIncludeSelectionChanged()
    {
        OnPropertyChanged(nameof(HasMissingSelectedInclude));
        _notifyParent?.Invoke();
    }

    /// <summary>対象の表の候補から Include の選択肢を作り直す</summary>
    /// <param name="selected">選択済みにする保存済みの Include（保存順）</param>
    /// <remarks>
    /// 候補に当たらない保存済みの項目（リレーションの削除・端の不一致・ナビゲーションを作らない・辿った先の表の主キーが 1 列でない・重複）は、
    /// 選択済みの欠けた選択肢として候補の後ろに残す。利用者がチェックを外すまで OK をブロックする。
    /// 欠けた選択肢の表示名は <see cref="QueryIncludeRules.Resolve"/> の違反の種類で書き分ける（<see cref="DescribeMissing"/>）。
    /// </remarks>
    private void RebuildIncludeOptions(IReadOnlyList<QueryInclude> selected)
    {
        IncludeOptions.Clear();

        var entity = _entities.FirstOrDefault(e => e.Id == EntityId);
        var candidates = entity is null
            ? []
            : QueryIncludeRules.Candidates(_entities, _relationships, entity);
        var violations = ResolveIncludeViolations(entity, selected);
        var storedIndexes = new Dictionary<(Guid, QueryIncludeEnd), int>();
        var missing = new List<QueryIncludeOptionViewModel>();

        for (var index = 0; index < selected.Count; index++)
        {
            var include = selected[index];
            var key = (include.RelationshipId, include.End);
            var isCandidate = candidates.Any(c =>
                c.Relationship.Id == key.RelationshipId && c.End == key.End
            );

            // 2 件目以降の同じ組は重複として、欠けた項目に回す
            if (isCandidate && storedIndexes.TryAdd(key, index))
            {
                continue;
            }

            missing.Add(
                new QueryIncludeOptionViewModel(
                    include.RelationshipId,
                    include.End,
                    DescribeMissing(include.RelationshipId, violations.GetValueOrDefault(index)),
                    isMissing: true,
                    isSelected: true,
                    storedIndex: index,
                    OnIncludeSelectionChanged
                )
            );
        }

        foreach (var candidate in candidates)
        {
            var hasStoredIndex = storedIndexes.TryGetValue(
                (candidate.Relationship.Id, candidate.End),
                out var storedIndex
            );
            IncludeOptions.Add(
                new QueryIncludeOptionViewModel(
                    candidate.Relationship.Id,
                    candidate.End,
                    DescribeCandidate(candidate),
                    isMissing: false,
                    isSelected: hasStoredIndex,
                    storedIndex: hasStoredIndex ? storedIndex : null,
                    OnIncludeSelectionChanged
                )
            );
        }

        foreach (var option in missing)
        {
            IncludeOptions.Add(option);
        }

        OnPropertyChanged(nameof(HasMissingSelectedInclude));
        OnPropertyChanged(nameof(HasNoIncludeOptions));
    }

    /// <summary>候補の表示名（関連する表と種類、制約名があれば後ろに足す）</summary>
    private static string DescribeCandidate(QueryIncludeTarget candidate)
    {
        var kind =
            candidate.End == QueryIncludeEnd.Parent ? Strings.QueryDialog_IncludeParent
            : candidate.IsCollection ? Strings.QueryDialog_IncludeChildren
            : Strings.QueryDialog_IncludeChild;
        var name = string.Format(kind, candidate.Related.TableName);

        return string.IsNullOrEmpty(candidate.Relationship.ConstraintName)
            ? name
            : string.Format(
                Strings.QueryDialog_IncludeWithConstraint,
                name,
                candidate.Relationship.ConstraintName
            );
    }

    /// <summary>保存済みの Include の違反の種類を、Include の一覧の中の位置ごとに引く表</summary>
    /// <param name="entity">クエリの表（未選択なら null）</param>
    /// <param name="selected">保存済みの Include（保存順）</param>
    /// <remarks>
    /// 戻り形・実装方式で Include を使えない形でも、欠けた選択肢の理由はリレーションと端で決まるので、
    /// 一覧・ミニ DSL の形として判定する（形の違反は OK の検証が別に名指しする）。
    /// </remarks>
    private Dictionary<int, QueryIncludeViolationKind> ResolveIncludeViolations(
        Entity? entity,
        IReadOnlyList<QueryInclude> selected
    )
    {
        if (entity is null || selected.Count == 0)
        {
            return [];
        }

        var probe = new QueryDefinition
        {
            EntityId = entity.Id,
            Returns = QueryReturnShape.List,
            Implementation = QueryImplementationKind.Dsl,
            Includes = [.. selected],
        };

        return QueryIncludeRules
            .Resolve(_entities, _relationships, entity, probe)
            .Violations.ToDictionary(violation => violation.Index, violation => violation.Kind);
    }

    /// <summary>図に合わない保存済みの項目の表示名（リレーションが残っていれば親→子の表名と、候補に当たらない理由を添える）</summary>
    /// <param name="relationshipId">指したリレーションの Id</param>
    /// <param name="kind">その項目の違反の種類（クエリの表が未選択で判定していないときは null）</param>
    private string DescribeMissing(Guid relationshipId, QueryIncludeViolationKind? kind)
    {
        var relationship = _relationships.FirstOrDefault(r => r.Id == relationshipId);

        if (relationship is null)
        {
            return Strings.QueryDialog_IncludeMissingUnknown;
        }

        string TableNameOf(Guid id) => _entities.FirstOrDefault(e => e.Id == id)?.TableName ?? "?";

        var format = kind switch
        {
            QueryIncludeViolationKind.NotNavigable => Strings.QueryDialog_IncludeNotNavigable,
            QueryIncludeViolationKind.EndMismatch => Strings.QueryDialog_IncludeEndMismatch,
            QueryIncludeViolationKind.RelatedKeyNotSingle =>
                Strings.QueryDialog_IncludeRelatedKeyNotSingle,
            QueryIncludeViolationKind.Duplicate => Strings.QueryDialog_IncludeDuplicate,
            _ => Strings.QueryDialog_IncludeNotAvailable,
        };

        return string.Format(
            format,
            $"{TableNameOf(relationship.SourceEntityId)} → {TableNameOf(relationship.TargetEntityId)}"
        );
    }

    /// <summary>条件式（ミニ DSL）を検証し、診断一覧・有効フラグを更新する</summary>
    private void ValidateCondition()
    {
        ConditionDiagnostics.Clear();

        // ミニ DSL 以外・空条件・エンティティ未選択のときは検証をスキップ（有効扱い）。
        // エンティティ未選択はフォーム全体の検証（エンティティ必須）が別途弾く。
        var entity = _entities.FirstOrDefault(e => e.Id == EntityId);

        if (
            Implementation != QueryImplementationKind.Dsl
            || string.IsNullOrWhiteSpace(Condition)
            || entity is null
        )
        {
            IsConditionValid = true;
            return;
        }

        var parameters = Parameters
            .Select(p => new QueryParameter
            {
                Name = p.Name,
                Type = p.Type,
                IsList = p.IsList,
                // 印のあるパラメータの置き場所（最も外側の AND の項だけ）もパーサが見る
                OmitWhen = p.OmitWhen,
            })
            .ToList();
        var result = QueryConditionParser.ParseAndValidate(Condition, entity, parameters);

        foreach (var diagnostic in result.Diagnostics)
        {
            ConditionDiagnostics.Add(diagnostic.Message);
        }

        IsConditionValid = result.Success;
    }

    /// <summary>生 SQL（方言別）を静的検証し、診断一覧・未宣言パラメータ有無を更新する</summary>
    /// <remarks>
    /// 生 SQL 以外のときは検証をスキップ（有効扱い）。未宣言パラメータがあれば OK をブロックし、
    /// 未使用・複文はインライン表示のみ（OK は通す）。診断文言は解析器のローカライズ済みメッセージを再利用する。
    /// </remarks>
    private void ValidateSql()
    {
        SqlDiagnostics.Clear();

        if (Implementation != QueryImplementationKind.Sql)
        {
            IsRawSqlValid = true;
            return;
        }

        // 生 SQL が参照できるパラメータ＝パラメータ名（＋ページング時の take / skip）
        var declared = Parameters
            .Select(p => SchemaNames.ToStoredForm(p.Name))
            .Where(name => name.Length > 0)
            .ToList();

        if (UsesPaging)
        {
            declared.Add("take");
            declared.Add("skip");
        }

        var valid = true;

        void Inspect(string sql, string dialectLabel)
        {
            foreach (var finding in RawSqlAnalyzer.Analyze(sql, declared))
            {
                SqlDiagnostics.Add($"{dialectLabel}: {RawSqlAnalyzer.Describe(finding)}");

                if (finding.Kind == RawSqlAnalyzer.RawSqlIssueKind.UndeclaredParameter)
                {
                    valid = false;
                }
            }
        }

        Inspect(SqlServerSql, Strings.QueryDialog_SqlServerSql);
        Inspect(SqliteSql, Strings.QueryDialog_SqliteSql);

        IsRawSqlValid = valid;
    }

    /// <summary>対象エンティティの列から、並び順・射影用の選択肢コレクションを作り直す</summary>
    private void RebuildAvailableColumns()
    {
        AvailableColumns.Clear();
        AvailableColumnsWithNone.Clear();
        AvailableColumnsWithNone.Add(ColumnChoice.None);

        var entity = _entities.FirstOrDefault(e => e.Id == EntityId);

        if (entity is null)
        {
            return;
        }

        foreach (var column in entity.Columns)
        {
            var choice = new ColumnChoice(column.Id, column.Name);
            AvailableColumns.Add(choice);
            AvailableColumnsWithNone.Add(choice);
        }
    }

    /// <summary>パラメータの型の参照元列の選択肢を、今のクエリの表に合わせて並べ直す</summary>
    /// <remarks>
    /// <para>
    /// 並びは「なし」→ クエリの表の列（列名だけ）→ ほかの表の列（「表.列」。表は表の名前の順〔<see cref="QueryDialogTableOrder"/>〕・列は表の列の並び）。
    /// よく使うクエリの表の列を先頭に置き、借りる列はその後ろから選ばせる。
    /// </para>
    /// <para>
    /// 選択肢は列の Id ごとに 1 つのインスタンスを使い続け、表示名の書き換えと Move だけで並べ直す。
    /// 作り直す（Clear して足す）と、選択中の借りた列が一度 ItemsSource から外れ、ComboBox が null を書き戻して
    /// 表を切り替えただけで参照が消える。図の表と列はダイアログを開いている間変わらないので、集合は変わらない。
    /// </para>
    /// </remarks>
    private void RebuildParameterColumnChoices()
    {
        var existing = ParameterColumnChoices
            .Where(choice => choice.Id is not null)
            .ToDictionary(choice => choice.Id!.Value);
        var ordered = new List<ParameterColumnChoice>
        {
            ParameterColumnChoices.FirstOrDefault(choice => choice.Id is null)
                ?? new ParameterColumnChoice(null, Strings.QueryDialog_FieldSourceNone),
        };
        var own = _entities.FirstOrDefault(entity => entity.Id == EntityId);

        void Append(Column column, string name)
        {
            if (existing.TryGetValue(column.Id, out var choice))
            {
                choice.Name = name;
            }
            else
            {
                choice = new ParameterColumnChoice(column.Id, name);
                existing.Add(column.Id, choice);
            }

            if (!ordered.Contains(choice))
            {
                ordered.Add(choice);
            }
        }

        foreach (var column in own?.Columns ?? [])
        {
            Append(column, column.Name);
        }

        foreach (var entity in _entitiesInTableOrder.Where(entity => !ReferenceEquals(entity, own)))
        {
            foreach (var column in entity.Columns)
            {
                Append(column, $"{entity.TableName}.{column.Name}");
            }
        }

        for (var index = 0; index < ordered.Count; index++)
        {
            var current = ParameterColumnChoices.IndexOf(ordered[index]);

            if (current < 0)
            {
                ParameterColumnChoices.Insert(index, ordered[index]);
            }
            else if (current != index)
            {
                ParameterColumnChoices.Move(current, index);
            }
        }

        while (ParameterColumnChoices.Count > ordered.Count)
        {
            ParameterColumnChoices.RemoveAt(ParameterColumnChoices.Count - 1);
        }
    }

    /// <summary>パラメータの参照元列が図にあるか（判定は <see cref="QueryParameterSources"/>。図のどの表の列でもよい）</summary>
    /// <param name="columnId">列の Id</param>
    internal bool ResolvesParameterSource(Guid columnId) =>
        _parameterSources.TryFind(columnId, out _, out _);

    /// <summary>パラメータの参照元列 ID から型の表示（借りた列の宣言型）を導出する（図に無い列は null）</summary>
    /// <param name="columnId">列の Id（null は導出しない）</param>
    private string? DeriveParameterToken(Guid? columnId) =>
        columnId is { } id && _parameterSources.TryFind(id, out _, out var column)
            ? column.DataType
            : null;

    /// <summary>参照元列 ID から射影フィールドの型トークン（列の宣言型）を導出する</summary>
    /// <remarks>
    /// 列サブセット射影の型は生成時に列型から解決されるため、ここでは表示用に列の宣言型を写す。
    /// </remarks>
    private string? DeriveFieldToken(Guid? columnId)
    {
        if (columnId is not { } id)
        {
            return null;
        }

        var entity = _entities.FirstOrDefault(e => e.Id == EntityId);

        return entity?.Columns.FirstOrDefault(c => c.Id == id)?.DataType;
    }

    /// <summary>この画面が編集する自由 SQL の方言（キーは生成器と同じく大文字小文字まで一致で照合する）</summary>
    private static readonly HashSet<string> EditedSqlDialects = new(StringComparer.Ordinal)
    {
        "sqlserver",
        "sqlite",
    };

    /// <summary>参照元列 ID から中立の型トークンを導出する（列で型付けした行を「なし」へ戻したときの既定値）</summary>
    /// <remarks>
    /// 列は図の全エンティティから探す（エンティティを切り替えたとき、外す列は切り替え前のエンティティの列のため）。
    /// 図の方言が無い・列が見つからない・型を解析できないときは null。
    /// </remarks>
    private string? DeriveCanonicalToken(Guid columnId)
    {
        var column = _entities
            .SelectMany(entity => entity.Columns)
            .FirstOrDefault(c => c.Id == columnId);

        return column is null ? null : _types.ToTypeToken(column.DataType);
    }

    /// <summary>シグネチャプレビューの再計算を通知する</summary>
    private void RaiseSignatureChanged() => OnPropertyChanged(nameof(SignaturePreview));

    /// <summary>戻り形とパラメータから組み立てたシグネチャのプレビュー</summary>
    /// <remarks>
    /// 型は生成した宣言と同じ（<see cref="QueryDialogTypes"/>）。値オブジェクトを生成する構成の型・表の名前から作るエンティティの
    /// クラス名（単数形にしない）は目安。
    /// </remarks>
    public string SignaturePreview
    {
        get
        {
            var methodName = string.IsNullOrWhiteSpace(GeneratedMethodName)
                ? "Query"
                : GeneratedMethodName;
            var entity = _entities.FirstOrDefault(e => e.Id == EntityId);
            var entityClassName = entity is null
                ? "Entity"
                : QueryTypeTokenFormatter.ToEntityClassName(entity.TableName);

            var returnType = Returns switch
            {
                QueryReturnShape.List => $"Task<IReadOnlyList<{entityClassName}>>",
                QueryReturnShape.Single => $"Task<{entityClassName}?>",
                QueryReturnShape.Count => "Task<int>",
                QueryReturnShape.Scalar => $"Task<{DescribeTokenType(ScalarType)}?>",
                QueryReturnShape.Projection =>
                    $"Task<IReadOnlyList<{(string.IsNullOrWhiteSpace(ResultTypeName) ? "Row" : ResultTypeName.Trim())}>>",
                _ => "Task",
            };

            return $"{returnType} {methodName}({string.Join(", ", BuildArgumentList())})";
        }
    }

    /// <summary>使えない型の、プレビューでの表示</summary>
    private const string UnusableTypePlaceholder = "???";

    /// <summary>型トークンの、プレビューに出す C# の型の名前（使えなければ <c>???</c>・判定できなければ入力のまま）</summary>
    /// <param name="token">型トークン</param>
    private string DescribeTokenType(string token)
    {
        var resolution = _types.Resolve(token);

        return resolution.Type is { } type ? type.TypeName
            : resolution.Problem is not null || string.IsNullOrWhiteSpace(token)
                ? UnusableTypePlaceholder
            : token.Trim();
    }

    /// <summary>借りた列の、プレビューに出す C# の型の名前（図の方言が無ければ列の宣言型・図に無い列は <c>???</c>）</summary>
    /// <param name="columnId">列の Id</param>
    private string DescribeColumnType(Guid columnId) =>
        _types.FindColumnTypeName(columnId)
        ?? DeriveParameterToken(columnId)
        ?? UnusableTypePlaceholder;

    /// <summary>シグネチャプレビューの引数一覧（パラメータ・ページング・CancellationToken）を組み立てる</summary>
    private List<string> BuildArgumentList()
    {
        var arguments = new List<string>();

        foreach (var parameter in Parameters)
        {
            var type = parameter.SourceColumnId is { } sourceColumnId
                ? DescribeColumnType(sourceColumnId)
                : DescribeTokenType(parameter.Type);
            var name = string.IsNullOrWhiteSpace(parameter.Name)
                ? "arg"
                : SchemaNames.ToStoredForm(parameter.Name);
            // 省略できるパラメータと null を許すパラメータは null 許容の型（値型は T?・参照型とリストは ?）
            var nullable =
                (ShowOmitWhen && parameter.OmitWhen != QueryParameterOmission.Never)
                || (ShowAllowNull && parameter.AllowNull)
                    ? "?"
                    : string.Empty;
            arguments.Add(
                parameter.IsList
                    ? $"IReadOnlyList<{type}>{nullable} {name}"
                    : $"{type}{nullable} {name}"
            );
        }

        if (UsesPaging)
        {
            arguments.Add("int take");
            arguments.Add("int skip = 0");
        }

        arguments.Add("CancellationToken cancellationToken = default");
        return arguments;
    }

    /// <summary>子行の PropertyChanged を購読し、シグネチャ・条件検証・OK 可否へ波及させる</summary>
    private T Track<T>(T child)
        where T : INotifyPropertyChanged
    {
        child.PropertyChanged += OnChildPropertyChanged;
        return child;
    }

    /// <summary>子行の購読を解除して返す（削除時に使う）</summary>
    private T Untrack<T>(T child)
        where T : INotifyPropertyChanged
    {
        child.PropertyChanged -= OnChildPropertyChanged;
        return child;
    }

    /// <summary>子行（パラメータ・並び順・射影）の変更を上位の派生値へ反映する</summary>
    private void OnChildPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressChildRefresh)
        {
            return;
        }

        if (sender is QueryParameterViewModel)
        {
            OnParametersChanged();
        }
        else if (sender is ProjectionFieldViewModel or QueryOrderingViewModel)
        {
            // 射影フィールドと並び順の列は、ダイアログのフォーム検証（列参照の切れ等）の対象
            _notifyParent?.Invoke();
        }
    }
}
