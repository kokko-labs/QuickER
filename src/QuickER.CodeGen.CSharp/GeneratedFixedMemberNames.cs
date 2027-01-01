namespace QuickER.CodeGen.CSharp;

/// <summary>
/// 生成テンプレートが列・ナビゲーションに依らず発行する「固定メンバー名」と、表示名機構が予約する名前の名簿
/// </summary>
/// <remarks>
/// <para>
/// ここは名簿の唯一の正本で、次の 2 者が参照する:
/// (1) シンボル表検証（<c>CSharpGenerationModelBuilder.ValidateGeneratedMemberNames</c>）＝列・ナビゲーション由来の名前が
/// 固定メンバーと衝突する出力（CS0102 でコンパイル不能）を Error として止める、
/// (2) ドリフトガードテスト（<c>GeneratedFixedMemberDriftTests</c>）＝実生成した EditModel / Entity クラスの宣言メンバーから
/// 列由来の派生名を差し引いた残余が本名簿と完全一致することを表明し、テンプレートへ固定メンバーが増えた瞬間に落ちる。
/// </para>
/// <para>
/// 収録するのは「派生クラス（生成クラス）自身が宣言する」名前だけに限る。基底クラス（<c>EditModelBase</c> /
/// <c>EntityBase</c>）にしかないメンバー名（<c>Validate</c> / <c>AcceptChanges</c> / <c>SetProperty</c> 等）は入れない。
/// 同じ名前の列・ナビゲーションは、宣言に <c>new</c> を付け、生成コードが基底のメンバーを基底の型を通して読むので、警告 0 で
/// コンパイルできて振る舞いも変わらない。断ると正当な図（<c>owner</c>・<c>is_removed</c> の列など）を弾く。基底の名前は別の名簿
/// （<see cref="BaseMembers"/> と、その元の 4 つ）が持つ。
/// </para>
/// <para>
/// 公開しているのはドリフトガードテストが参照するため（このアセンブリに <c>InternalsVisibleTo</c> は無く、
/// テストは公開 API 越しに検証する方針）。生成物側の名前ではなく、生成器が予約する名前の一覧である。
/// </para>
/// </remarks>
public static class GeneratedFixedMemberNames
{
    /// <summary>
    /// EditModel クラスが無条件に宣言する固定メンバー名（<c>Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban</c>）
    /// </summary>
    /// <remarks>
    /// 発行順: 列テーブル <c>_editModelColumns</c> / <c>EditModelColumns</c>・<c>CollectViewOnlyColumns</c>・<c>ValidateSelf</c>・<c>OnValidate</c>・
    /// <c>BeginEditCore</c>・<c>OnBeginEdit</c>・<c>EndEditCore</c>・<c>OnEndEdit</c>・<c>OnCancelEditCore</c>・<c>OnCancelEdit</c>。
    /// 位置ヘルパー（GetNext / GetPrevious / ParentCollection / MoveCore）と、列テーブル駆動の共通実装
    /// （<c>RevertCore</c>・<c>RegisterDuplicateError</c>・確定値スナップショット・<c>CancelEditCore</c>）は
    /// <c>EditModelBase&lt;TSelf&gt;</c>（CRTP 層）側の宣言のため per-type には出ない。文言は中央リゾルバ
    /// <c>EditModelMessages</c> が解決する（per-type の文言フックは無い）。
    /// </remarks>
    public static IReadOnlySet<string> EditModelAlways { get; } =
        Create(
            "_editModelColumns",
            "EditModelColumns",
            "CollectViewOnlyColumns",
            "ValidateSelf",
            "OnValidate",
            "BeginEditCore",
            "OnBeginEdit",
            "EndEditCore",
            "OnEndEdit",
            "OnCancelEditCore",
            "OnCancelEdit"
        );

    /// <summary>
    /// <c>EditModelBase&lt;TSelf&gt;</c>（CRTP 層）が宣言する位置ヘルパーの予約名
    /// </summary>
    /// <remarks>
    /// 基底（<c>EditModelBase&lt;TSelf&gt;</c>）が宣言するため生成 EditModel には出ないが、列由来プロパティが
    /// この名前を取ると基底メンバを隠して型付きの面が壊れるため、衝突は生成エラーにする
    /// （＝シンボル表への登録は続け、名簿照合〔per-type の実宣言〕からは外す）。
    /// </remarks>
    public static IReadOnlySet<string> EditModelPositionHelpers { get; } =
        Create("GetNext", "GetPrevious", "ParentCollection", "MoveCore");

    /// <summary>
    /// カスケード対象（子方向）のナビゲーションを持つ EditModel だけが宣言する固定メンバー名（L1267 <c>RegisterChildren</c>）
    /// </summary>
    public static IReadOnlySet<string> EditModelWithCascadeNavigations { get; } =
        Create("RegisterChildren");

    /// <summary>
    /// 親モデルの型が一意に定まる EditModel だけが宣言する固定メンバー名（L1322 <c>ParentModel</c>）
    /// </summary>
    public static IReadOnlySet<string> EditModelWithTypedParentModel { get; } =
        Create("ParentModel");

    /// <summary>
    /// Repository 契約面（<c>I{Entity}Repository</c>）が生成される EditModel だけが宣言する固定メンバー名
    /// （保存先と照らす <c>ValidateUniquenessAsync</c> と、参照の事前チェック <c>CheckReferencesAsync</c>）
    /// </summary>
    /// <remarks>
    /// 発行条件は「Repository 契約の生成が有効」かつ「単一主キー」（＝そのエンティティの <c>I{Entity}Repository</c> が生成される）。
    /// 契約面が無い構成では呼び出し先が存在しないため、メソッドごと出さない。
    /// </remarks>
    public static IReadOnlySet<string> EditModelWithRepositoryFace { get; } =
        Create("ValidateUniquenessAsync", "CheckReferencesAsync");

    /// <summary>
    /// テーブルに UNIQUE 制約がある EditModel だけが宣言する固定メンバー名
    /// （制約テーブル <c>_uniquenessConstraints</c> と <c>UniquenessConstraints</c> の override）
    /// </summary>
    /// <remarks>
    /// コレクション内重複検証（<c>EditModelUniquenessValidator</c>）の入力を「属性のリフレクション」ではなく
    /// 生成コードで宣言するため、制約を持つテーブルの EditModel にだけ発行される。制約が無ければ基底の
    /// 既定実装（空リスト）のままなので、同名の列があっても衝突しない。
    /// </remarks>
    public static IReadOnlySet<string> EditModelWithUniqueConstraints { get; } =
        Create("_uniquenessConstraints", "UniquenessConstraints");

    /// <summary>
    /// EditModel の表示名解決ヘルパ名。テンプレートは発行するが、シンボル表検証の対象には**しない**
    /// </summary>
    /// <remarks>
    /// 列由来プロパティ名がこれらと一致した場合は、表示名機構そのものを省略して生成を完走させる救済
    /// （<c>CodeGen_Warning_EditModelDisplayNameCollision</c> の Warning）が先に働くため、Error にすると救済済みの図を誤って弾く。
    /// 表示名の差し替えは中央リゾルバ <c>GeneratedDisplayNames.Resolve</c> が担う
    /// （per-type の差し替えフックは無い）＝予約するのは解決ヘルパ 1 つだけ。
    /// </remarks>
    public static IReadOnlySet<string> EditModelDisplayNameHelpers { get; } =
        Create("GetDisplayName");

    /// <summary>
    /// テーブル説明があり、かつ表示名衝突が無い Entity だけが宣言する固定メンバー名
    /// （<c>Templates/CSharpRuntime/_02_Entities.scriban</c> L229-L231 <c>DefaultDisplayName</c> の override）
    /// </summary>
    /// <remarks>
    /// 発行条件が「テーブル説明あり」なので、説明の無いテーブルでは同名の列があっても衝突しない（診断も出さない）。
    /// </remarks>
    public static IReadOnlySet<string> EntityWithTableDescription { get; } =
        Create("DefaultDisplayName");

    /// <summary>
    /// Entity の表示名機構が予約する名前。列由来プロパティ名がこれと一致すると <c>DefaultDisplayName</c> の
    /// override を省略し（基底のクラス名フォールバックへ委ねる）、Warning で通知する
    /// </summary>
    /// <remarks>
    /// 表示名の差し替えは中央リゾルバ <c>GeneratedDisplayNames.Resolve</c> が担う
    /// （Entity 側に差し替えフックは無い）＝予約するのは <c>DisplayName</c> プロパティ 1 つだけ。
    /// </remarks>
    public static IReadOnlySet<string> EntityDisplayNameReserved { get; } = Create("DisplayName");

    /// <summary>
    /// Entity / EditModel の両方で予約する、基底の状態管理メンバー名（<c>RowState</c>）
    /// </summary>
    /// <remarks>
    /// 「基底クラスにしかない名前は名簿へ入れない」方針（クラス remarks）の意図的な例外。<c>RowState</c> は
    /// Mapper の状態転送 <c>entity.RowState = editModel.RowState;</c> が**名前で**束縛するため、列由来プロパティが
    /// この名前を取ると転送先が基底の状態から列プロパティへ静かに差し替わり、基底の <c>RowState</c> が更新されない
    /// （NULL 許容列・string 列は代入互換でコンパイルが通り、既存行の編集が「変更なし」として保存から抜け落ちる。
    /// 非 NULL 値型だけが CS0266 で止まる）。<c>new</c> を付けて宣言するだけでは防げないので、衝突は生成エラーにする。
    /// 位置ヘルパーと同じく per-type の実宣言には出ない＝シンボル表検証にのみ登録し、名簿照合からは外す。
    /// </remarks>
    public static IReadOnlySet<string> StateTransferReserved { get; } = Create("RowState");

    /// <summary>
    /// Entity の基底（<c>EntityBaseCore</c>）の公開インスタンスプロパティのうち、エンティティを読み書きする JSON に出るものの名前
    /// </summary>
    /// <remarks>
    /// 大文字小文字だけ違う名前の検査（<c>CSharpGenerationModelBuilder.ValidateGeneratedMemberNames</c>）でだけ使う。
    /// エンティティを読み書きする JSON の設定（リモートの転送・SQL Server の Include の読み込み）はプロパティ名の
    /// 大文字小文字を区別しないので、列 <c>rowstate</c> の <c>Rowstate</c> は基底の <c>RowState</c> とぶつかり、実行時に型の情報を
    /// 組み立てる時点で例外になる。計算で出すだけのプロパティ（<c>IsAdded</c>・<c>IsUpdated</c>・<c>IsRemoved</c>・<c>HasChanges</c>・
    /// <c>DisplayName</c>）は <c>[JsonIgnore]</c> で JSON に出ないので、大小だけ違う列とぶつからず、この集合に入れない。
    /// 綴りまで同じ名前は <see cref="StateTransferReserved"/>・<see cref="EntityDisplayNameReserved"/>・<see cref="EntityBaseMembers"/> が扱い、
    /// この集合では見ない。基底の JSON に出る公開プロパティと一致し続けることは <c>GeneratedFixedMemberDriftTests</c> が固定する。
    /// </remarks>
    public static IReadOnlySet<string> EntityJsonVisibleBase { get; } = Create("RowState");

    /// <summary>Entity の基底（object まで）が宣言し、別のアセンブリの派生クラスからも見えるメンバーの名前（公開・プロテクト）</summary>
    /// <remarks>
    /// <para>
    /// 列・ナビゲーションのプロパティがこの名前になるとき、生成する宣言に <c>new</c> を付ける。
    /// 付けないと基底を隠す CS0108 の警告が、基底に無い名前へ付けると CS0109 の警告が、利用者のビルドに出る。
    /// 実際の基底と一致し続けることは <c>GeneratedFixedMemberDriftTests</c> が固定する（下の 3 つの名簿も同じ）。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> EntityBaseMembers { get; } =
        Create([
            "Clone",
            "DefaultDisplayName",
            "DisplayName",
            "EnumerateCascadeChildren",
            "Equals",
            "GetHashCode",
            "GetType",
            "GetValueHashCode",
            "HasChanges",
            "HasSameValues",
            "IsAdded",
            "IsRemoved",
            "IsUpdated",
            "MarkAdded",
            "MarkRemoved",
            "MarkUnchanged",
            "MarkUpdated",
            "MemberwiseClone",
            "ReferenceEquals",
            "RowState",
            "ToJson",
            "ToString",
        ]);

    /// <summary>Entity の基底が宣言し、同じアセンブリの派生クラスからだけ見えるメンバーの名前（internal）</summary>
    /// <remarks>
    /// <para>
    /// 宣言から見えるかは生成のオプションで決まらない（パッケージ参照では見えず、層別の出力は、層を別のプロジェクトへ置けば見えず、
    /// 1 つのプロジェクトへ置けば見える）。<c>new</c> はどちらかで CS0109 か CS0108 の警告になるので付けず、宣言だけを
    /// <c>#pragma warning disable</c> で囲む。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> EntityBaseInternalMembers { get; } =
        Create([
            "GetCascadeNavigations",
            "IsKeptBySave",
            "LastSave",
            "PendingChildren",
            "PendingValues",
        ]);

    /// <summary>EditModel の基底（object まで）が宣言し、別のアセンブリの派生クラスからも見えるメンバーの名前（公開・プロテクト）</summary>
    /// <remarks>使い方は <see cref="EntityBaseMembers"/> と同じ（列・画面の入力・ナビゲーションのプロパティが読む）。</remarks>
    public static IReadOnlySet<string> EditModelBaseMembers { get; } =
        Create([
            "AcceptBindingInput",
            "AcceptChanges",
            "AcceptConvertedInput",
            "AddChild",
            "AfterConfirmedValueSet",
            "BeginEdit",
            "BeginEditCore",
            "BeginLoad",
            "BindingConversion",
            "CancelEdit",
            "CancelEditCore",
            "ClearConversionError",
            "ClearDuplicateErrors",
            "ClearInputErrors",
            "ClearRequiredError",
            "ClearValidationError",
            "CollectErrors",
            "CollectOwnErrors",
            "CombineErrorPath",
            "ComposeEditModelColumns",
            "ConvertBinaryInput",
            "CustomizeInputNormalization",
            "EditModelColumns",
            "EndEdit",
            "EndEditCore",
            "EndLoad",
            "Equals",
            "ErrorsChanged",
            "ExecuteLoad",
            "ExecuteRevert",
            "GetErrors",
            "GetHashCode",
            "GetNext",
            "GetPrevious",
            "GetType",
            "GetUniquenessValueComparer",
            "HasChanges",
            "HasErrors",
            "HasGraphChanges",
            "IndexInParent",
            "IsAdded",
            "IsEditing",
            "IsFirstInParent",
            "IsLastInParent",
            "IsLoading",
            "IsRemoved",
            "IsReverting",
            "IsUpdated",
            "MarkAdded",
            "MarkRemoved",
            "MarkUnchanged",
            "MarkUpdated",
            "MemberwiseClone",
            "MoveCore",
            "MoveToFirst",
            "MoveToLast",
            "MoveToNext",
            "MoveToPrevious",
            "NormalizeInput",
            "OnCancelEditCore",
            "OnConfirmedValueChanged",
            "OnErrorsChanged",
            "OnPropertyChanged",
            "Owner",
            "ParentCollection",
            "ParentModel",
            "PropertyChanged",
            "ReferenceEquals",
            "RegisterChildren",
            "RegisterDuplicateError",
            "RegisterExtraChildren",
            "RemoveFromParent",
            "RevertCore",
            "RevertInput",
            "RowState",
            "SetBinaryInput",
            "SetConversionError",
            "SetDuplicateError",
            "SetParentModel",
            "SetRequiredError",
            "SetTextInput",
            "SetValidationError",
            "ShouldMarkUpdated",
            "ToString",
            "TryConvertBase64Input",
            "UniquenessConstraints",
            "Validate",
            "ValidateSelf",
        ]);

    /// <summary>EditModel の基底が宣言し、同じアセンブリの派生クラスからだけ見えるメンバーの名前（internal）</summary>
    /// <remarks>扱いは <see cref="EntityBaseInternalMembers"/> と同じ。</remarks>
    public static IReadOnlySet<string> EditModelBaseInternalMembers { get; } =
        Create([
            "AbandonRowEdit",
            "Accept",
            "AcceptAll",
            "AcceptSaved",
            "AddRemovalTracker",
            "AppliedValues",
            "AttachedChild",
            "AwaitsSave",
            "BecomeLost",
            "Built",
            "BuiltRow",
            "CancelRemovals",
            "ChildPlace",
            "ClearRemainingInputErrors",
            "DatabaseCheckGeneration",
            "DescribeRow",
            "DisplayChildren",
            "EditsMadeSinceApplied",
            "EditsSinceApplied",
            "EnterCollection",
            "EnterParentOf",
            "Exits",
            "FindStoredKeyInput",
            "FindUnsavedDeletion",
            "FollowPlace",
            "ForgetBuilt",
            "ForgetRemovals",
            "ForgetStoredRow",
            "ForgetStoredValues",
            "HasConversionError",
            "HasStoredRow",
            "HasStoredValues",
            "HoldsStoredValues",
            "IRowHolder",
            "IsAt",
            "IsDiscardedNewRow",
            "IsGone",
            "IsHeld",
            "IsHeldTwice",
            "IsLeftOutOfDisplay",
            "IsLostWithParent",
            "IsSetAside",
            "IsStoredPlaceKnown",
            "IsTracked",
            "IsTrackedBesides",
            "IsTrackedBy",
            "KeepRemovalMark",
            "KeepRowForCancel",
            "LeaveCollection",
            "LeaveParentOf",
            "MarkDescendantAdded",
            "NotEditedSinceApplied",
            "NoteLeftOutOfBuild",
            "NoteLoadedBelow",
            "NoteRowsBelow",
            "NoteTakenOut",
            "OutcomeOf",
            "PlaceBelow",
            "PutBackRowBeforeEdit",
            "RaiseParentCollectionChanged",
            "RaisePositionChanged",
            "ReadStoredValues",
            "RefuseEditedKey",
            "RefuseRowAbove",
            "RefuseUnsavedDeletion",
            "ReleaseSetAsideRows",
            "RememberApplied",
            "RememberStoredValues",
            "RemoveRemovalTracker",
            "ResolveUniquenessValueComparer",
            "RestoreEditsMadeSinceApplied",
            "RevertLoadedCore",
            "RevertLoadedInput",
            "ReviveRowsBelow",
            "SaveOutcome",
            "SetAside",
            "SettleLoaded",
            "SettleMarked",
            "SettleRemovalMark",
            "SettleRemoved",
            "SettleTakenRow",
            "SettleWaitingRows",
            "SnapshotAppliedValues",
            "StandsForRowOf",
            "StopWaiting",
            "StoredKey",
            "StoredKeyInput",
            "StoredRowKey",
            "WaitsAt",
            "WaitsBesides",
            "WasPlacedSince",
        ]);

    /// <summary>Entity か EditModel の基底が宣言するが、同じ名前のプロパティに隠されないメンバーの名前（ジェネリックのメソッドだけの名前と <c>Finalize</c>）</summary>
    /// <remarks>プロパティは型引数を持つメソッドを隠さないので、宣言に <c>new</c> を付けると CS0109 の警告になる。</remarks>
    public static IReadOnlySet<string> BaseMembersNotHiddenByProperties { get; } =
        Create([
            "AddChildren",
            "BuildDeletion",
            "CheckDatabaseUniquenessAsync",
            "CheckStoredReferencesAsync",
            "ConfirmedValueEquals",
            "ConvertBinaryValueObjectInput",
            "ConvertParsedInput",
            "ConvertParsedValueObjectInput",
            "ConvertValueObjectInput",
            "Finalize",
            "GetChildren",
            "SetBinaryValueObjectInput",
            "SetChild",
            "SetChildren",
            "SetParsedInput",
            "SetParsedValueObjectInput",
            "SetProperty",
            "SetValueObjectInput",
            "TryGetStoredValue",
            "TryParseInput",
        ]);

    /// <summary>Entity と EditModel の基底（object まで）が宣言し、派生クラスから見えるメンバーの名前（上の 5 つの和）</summary>
    /// <remarks>
    /// <para>
    /// 自己参照の親参照の名前付けだけが避ける。親参照は名前を付け直せるので、断らずに避けられる。列とほかのナビゲーションの検査には
    /// 使わない（クラスの remarks のとおり、同じ名前でも生成物は警告 0 でコンパイルでき、断ると正当な図を弾く）。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> BaseMembers { get; } =
        Create([
            .. EntityBaseMembers,
            .. EntityBaseInternalMembers,
            .. EditModelBaseMembers,
            .. EditModelBaseInternalMembers,
            .. BaseMembersNotHiddenByProperties,
        ]);

    /// <summary>Entity と EditModel の固定メンバー名・予約名の全部（構成や表の形に依らない和）</summary>
    /// <remarks>
    /// <para>
    /// 自己参照の親参照の名前付けが避ける名前（<c>CSharpGenerationModelBuilder.NameSelfReferenceParents</c>）。名簿を足したらここへも足す。
    /// 足し忘れた名前とぶつかる図は、避けられずにメンバー名の検査の Error になる。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> EntityAndEditModelMembers { get; } =
        Create([
            .. EditModelAlways,
            .. EditModelPositionHelpers,
            .. EditModelWithCascadeNavigations,
            .. EditModelWithTypedParentModel,
            .. EditModelWithRepositoryFace,
            .. EditModelWithUniqueConstraints,
            .. EditModelDisplayNameHelpers,
            .. EntityWithTableDescription,
            .. EntityDisplayNameReserved,
            .. StateTransferReserved,
            .. EntityJsonVisibleBase,
            .. BaseMembers,
        ]);

    /// <summary>EF Core の DbContext の基底（object まで）が宣言し、同じ名前のプロパティに隠され、派生クラスから見えるメンバーの名前</summary>
    /// <remarks>
    /// <para>
    /// DbSet の名前がこの名簿にあれば、テンプレート <c>_08_EfCore.scriban</c> の宣言に <c>new</c> を付ける（表 <c>saved_changes</c> の
    /// <c>SavedChanges</c> など）。DbSet の名前は複数形なので、当たるのは s で終わる名前だけ。当たる名前（<c>Equals</c>・
    /// <c>ReferenceEquals</c>・<c>SaveChanges</c>・<c>SavedChanges</c>・<c>SavingChanges</c>）は EF Core 5 からある。
    /// </para>
    /// <para>
    /// Entity と EditModel のメンバーではないので、<see cref="EntityAndEditModelMembers"/> には入れない。
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> DbContextBaseMembers { get; } =
        Create([
            "Add",
            "AddAsync",
            "AddRange",
            "AddRangeAsync",
            "Attach",
            "AttachRange",
            "ChangeTracker",
            "ConfigureConventions",
            "ContextId",
            "Database",
            "Dispose",
            "DisposeAsync",
            "Entry",
            "Equals",
            "Find",
            "FindAsync",
            "GetHashCode",
            "GetType",
            "MemberwiseClone",
            "Model",
            "OnConfiguring",
            "OnModelCreating",
            "ReferenceEquals",
            "Remove",
            "RemoveRange",
            "SaveChanges",
            "SaveChangesAsync",
            "SaveChangesFailed",
            "SavedChanges",
            "SavingChanges",
            "ToString",
            "Update",
            "UpdateRange",
        ]);

    /// <summary>EF Core の <c>QuickErDbContext</c>（<c>Templates/CSharpRuntime/_08_EfCore.scriban</c>）が表に依らず宣言する固定メンバー名</summary>
    /// <remarks>
    /// DbSet の名前がこの名簿と同じになる表（<c>configure_convention</c>）は、DbSet を別の名前にする（同じクラスの中の宣言なので、
    /// <see cref="DbContextBaseMembers"/> のように <c>new</c> では済まない）。宣言メンバーと一致し続けることは
    /// <c>GeneratedFixedMemberDriftTests</c> が固定する。
    /// </remarks>
    public static IReadOnlySet<string> DbContextFixed { get; } =
        Create(
            "ConfigureConventions",
            "ConfigureConventionsPartial",
            "OnConfiguring",
            "OnModelCreating",
            "OnModelCreatingPartial",
            "OracleProviderName",
            "SqlOutputClauseAnnotation",
            "SqlServerProviderName"
        );

    /// <summary>
    /// 同期の記述子の一覧 <c>GeneratedSyncTables</c>（<c>Templates/CSharpRuntime/_10_Sync.scriban</c>）が表に依らず宣言する固定メンバー名
    /// </summary>
    /// <remarks>
    /// 表ごとの記述子のプロパティ名（リポジトリ名）が同じになると CS0102 でコンパイルできない（表 <c>all</c>・<c>alls</c>）。
    /// 同期を生成するときだけシンボル表検証に登録する。宣言メンバーと一致し続けることは <c>GeneratedFixedMemberDriftTests</c> が固定する。
    /// </remarks>
    public static IReadOnlySet<string> SyncTablesFixed { get; } = Create("All");

    /// <summary>
    /// 同期の記述子の一覧 <c>GeneratedSyncTables</c>（静的クラス）が object から継ぐメンバー名
    /// </summary>
    /// <remarks>
    /// 「基底クラスにしかない名前は名簿へ入れない」方針（クラス remarks）の例外。記述子のプロパティ名は列でなく表の名前から決まり、
    /// 同じ名前の静的プロパティは継いだメンバーを隠して CS0108 の警告になる（表 <c>to_string</c>・<c>finalize</c> ほか）。生成物は
    /// 警告 0 でコンパイルできることを約束し、<c>GeneratedSyncTables</c> にはほかのメンバーが無いので、予約の範囲は狭い。
    /// object のメンバーの名前と一致し続けることは <c>GeneratedFixedMemberDriftTests</c> が固定する。
    /// </remarks>
    public static IReadOnlySet<string> SyncTablesInherited { get; } =
        Create(
            "Equals",
            "Finalize",
            "GetHashCode",
            "GetType",
            "MemberwiseClone",
            "ReferenceEquals",
            "ToString"
        );

    /// <summary>射影の結果型のプロパティが隠す、object のメンバーの名前</summary>
    /// <remarks>
    /// 結果型は object だけを継ぐ。フィールドの名前がこの名簿にあれば、宣言に <c>new</c> を付ける。<c>Finalize</c> は同じ名前の
    /// プロパティを置いても隠した扱いにならない（<c>new</c> を付けると CS0109 になる）ので入れない。
    /// </remarks>
    public static IReadOnlySet<string> ResultTypeBaseMembers { get; } =
        new HashSet<string>(
            SyncTablesInherited.Where(name => name != "Finalize"),
            StringComparer.Ordinal
        );

    /// <summary>序数比較の読み取り専用集合を組み立てる（メンバー名は識別子なので大文字小文字を区別する）</summary>
    private static IReadOnlySet<string> Create(params string[] names) =>
        new HashSet<string>(names, StringComparer.Ordinal);
}
