using QuickER.Tests.CodeGen.CSharp.CodegenConfig.ColumnRoles;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>保存先で動かす段の既知の失敗の原因 1 つ（当たる組と手順の全部で起きる）</summary>
/// <param name="Finding">指摘の番号</param>
/// <param name="FixedIn">直す区切り</param>
/// <param name="Targets">起きる実装先</param>
/// <param name="Steps">失敗する手順（<see cref="ColumnTypeRoleScenario"/> の名前）</param>
/// <param name="Applies">当たる組か</param>
/// <param name="DetailContains">失敗の文に含まれる断片（UI カルチャに依らない部分）</param>
internal sealed record ColumnTypeRoleCause(
    string Finding,
    string FixedIn,
    IReadOnlyList<RuntimeTarget> Targets,
    IReadOnlyList<string> Steps,
    Func<ColumnRoleCell, bool> Applies,
    string DetailContains
);

/// <summary>保存先で動かす段の既知の失敗（原因ごとに 1 項目で書き、実装先・組・手順の 1 つずつへ展開して照合する）</summary>
/// <remarks>
/// 当たる組は型と役割の条件で書く。直したのに残る項目も、条件に入らない組の新しい失敗も、組の Id で名指しされる。
/// </remarks>
internal static class ColumnTypeRoleKnownFailures
{
    /// <summary>直す区切り：EF Core のモデル</summary>
    private const string EfCoreModelSlice = "区切り D（EF Core のモデル）";

    /// <summary>直す区切り：インメモリ</summary>
    private const string InMemorySlice = "区切り F（インメモリ）";

    /// <summary>直す区切り：特別な列</summary>
    private const string SpecialColumnsSlice = "区切り H（特別な列）";

    private const string UniqueViolation =
        $"violates the UNIQUE constraint 'UQ_{ColumnRoleGrid.ParentTable}_{ColumnRoleGrid.ValueColumn}'";

    private const string NoReference = "行目の参照が []（期待 [OptionalLink / RequiredLink]）";

    private const string OwnRowIsDuplicate = "の答えが Duplicate";

    private const string NoSqliteMapping = "No mapping exists from object type";

    private static readonly RuntimeTarget[] InMemory = [RuntimeTarget.InMemory];

    private static readonly RuntimeTarget[] Sqlite = [RuntimeTarget.AdoSqlite];

    private static readonly RuntimeTarget[] Both =
    [
        RuntimeTarget.InMemory,
        RuntimeTarget.AdoSqlite,
    ];

    private static readonly RuntimeTarget[] All = [.. Both, RuntimeTarget.EfCorePostgreSql];

    private static readonly RuntimeTarget[] EfCore = [RuntimeTarget.EfCorePostgreSql];

    /// <summary>原因</summary>
    /// <remarks>
    /// EF Core のモデルが組めない組（<see cref="HasNoModel"/>）は、最初の行を足す所で終わる。モデルの例外は 1 つの組で最初の 1 つだけが出る。
    /// </remarks>
    public static IReadOnlyList<ColumnTypeRoleCause> Causes { get; } =
    [
        // EF Core のモデルが組めない
        new(
            "7FA1",
            EfCoreModelSlice,
            EfCore,
            [ColumnTypeRoleScenario.Insert],
            IsReferencedByNarrower,
            "because it is not compatible"
        ),
        new(
            "7FA2",
            EfCoreModelSlice,
            EfCore,
            [ColumnTypeRoleScenario.Insert],
            IsReferencedAndMadeByDatabase,
            "its value cannot be changed after the entity has been added to the store"
        ),
        new(
            "v7-N1",
            EfCoreModelSlice,
            EfCore,
            [ColumnTypeRoleScenario.Insert],
            cell => IsKeyWithoutOrder(cell) && !IsReferencedAndMadeByDatabase(cell),
            "cannot be used as a key because it has type '"
        ),
        // 参照される一意な列は代替キーになり、NULL の行を追跡できない
        new(
            "7FA3",
            EfCoreModelSlice,
            EfCore,
            [ColumnTypeRoleScenario.NullRow],
            cell =>
                cell.Role is { IsNullable: true, ValueSource: ColumnValueSource.User }
                && IsReferenced(cell)
                && !HasNoModel(cell),
            "because alternate key property 'Val' is null"
        ),
        // EditModel に載らない列（配列・inet）を、参照チェックが EditModel から読む
        new(
            "7GB1",
            SpecialColumnsSlice,
            All,
            [ColumnTypeRoleRuntimeTestsBase.CompileStep],
            DoesNotCompile,
            "'Val'"
        ),
        // 採番も計算もしないインメモリが、書いていない値を一意制約で比べる
        new(
            "7IA3",
            InMemorySlice,
            InMemory,
            [ColumnTypeRoleScenario.Insert],
            // まだ無い値が null の列は重複にならず、行バージョンは擬似の版が違う値になる
            cell =>
                IsMadeByDatabase(cell)
                && cell.Role.IsUnique
                && !IsNullUntilSet(cell)
                && cell.Type.Name != ColumnRoleGrid.RowVersion,
            UniqueViolation
        ),
        // 一覧の検証が、DB が値を作る列のまだ無い値を重複とみなす
        new(
            "7GR6",
            SpecialColumnsSlice,
            Both,
            [ColumnTypeRoleScenario.EditModelList],
            cell =>
                IsMadeByDatabase(cell)
                && cell.Role.IsUnique
                && IsInEditModel(cell)
                && !IsNullUntilSet(cell),
            "違う値の新しい 2 行を断った"
        ),
        new(
            "7GR6",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.EditModelList],
            // 行バージョンの値は保存先が作る（SQLite では利用者が書く普通の列）
            cell =>
                cell.Type.Name == ColumnRoleGrid.RowVersion
                && !IsNullUntilSet(cell)
                && cell.Role
                    is { ValueSource: ColumnValueSource.User, IsUnique: true, IsNullable: false },
            "違う値の新しい 2 行を断った"
        ),
        new(
            "7GR6",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.EditModelList],
            cell =>
                IsMadeByDatabase(cell)
                && cell.Role.IsUnique
                && IsInEditModel(cell)
                && !HasNoModel(cell),
            "違う値の新しい 2 行を断った"
        ),
        // SQLite のドライバが受けない型（inet・cidr・配列）
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.Insert],
            cell => IsUnmappedBySqlite(cell) && !IsMadeByDatabase(cell) && !DoesNotCompile(cell),
            NoSqliteMapping
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.InsertKids],
            cell => IsUnmappedBySqlite(cell) && IsMadeByDatabase(cell) && IsReferenced(cell),
            NoSqliteMapping
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [
                ColumnTypeRoleScenario.Get,
                ColumnTypeRoleScenario.Order,
                ColumnTypeRoleScenario.Update,
            ],
            cell => IsUnmappedBySqlite(cell) && IsMadeByDatabase(cell),
            "could not be mapped to HolderEntity.Val"
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.Uniqueness, ColumnTypeRoleScenario.EditModelUniqueness],
            cell => IsArray(cell) && IsMadeByDatabase(cell) && cell.Role.IsUnique,
            NoSqliteMapping
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.References, ColumnTypeRoleScenario.EditModelReferences],
            cell => IsArray(cell) && IsMadeByDatabase(cell) && IsReferenced(cell),
            NoSqliteMapping
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.Uniqueness, ColumnTypeRoleScenario.EditModelUniqueness],
            cell => IsIpNetwork(cell) && IsUnsetButPresent(cell) && cell.Role.IsUnique,
            "op_Equality of IPNetwork"
        ),
        new(
            "CN-2",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.References, ColumnTypeRoleScenario.EditModelReferences],
            cell => IsIpNetwork(cell) && IsUnsetButPresent(cell) && IsReferenced(cell),
            "op_Equality of IPNetwork"
        ),
        // 複製と転送の JSON が、IP アドレスとネットワークを読み書きできない
        new(
            "7EN4",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.Clone, ColumnTypeRoleScenario.Transfer],
            cell => IsIpAddress(cell) && !IsMadeByDatabase(cell) && !DoesNotCompile(cell),
            "SocketException"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.Clone],
            cell => IsIpNetwork(cell) && !IsMadeByDatabase(cell),
            "が 0.0.0.0/0 になった"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.Transfer],
            cell => IsIpNetwork(cell) && (!IsMadeByDatabase(cell) || IsUnsetButPresent(cell)),
            "SocketException"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.Transfer],
            // 値を書く組は 1 行も足せない（CN-2）
            cell => IsIpNetwork(cell) && IsUnsetButPresent(cell),
            "SocketException"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.Clone, ColumnTypeRoleScenario.Transfer],
            cell => IsIpAddress(cell) && !DoesNotCompile(cell) && !HasNoModel(cell),
            "SocketException"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.Clone],
            cell => IsIpNetwork(cell) && !HasNoModel(cell),
            "が 0.0.0.0/0 になった"
        ),
        new(
            "7EN4",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.Transfer],
            cell => IsIpNetwork(cell) && !HasNoModel(cell),
            "SocketException"
        ),
        // 配列と inet を参照の等値で比べる
        new(
            "7GB3",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.References],
            IsReferencedByIdentity,
            NoReference
        ),
        new(
            "7GB6",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.EditModelReferences],
            IsReferencedByIdentity,
            NoReference
        ),
        new(
            "7GB6",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.EditModelReferences],
            cell => IsReferencedByIdentity(cell) && !HasNoModel(cell),
            NoReference
        ),
        new(
            "7GR7",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.EditModelUniqueness],
            cell => IsComparedByIdentity(cell) && cell.Role.IsKey && cell.Role.HasOtherUnique,
            OwnRowIsDuplicate
        ),
        new(
            "7GR7",
            SpecialColumnsSlice,
            EfCore,
            [ColumnTypeRoleScenario.EditModelUniqueness],
            cell => IsArray(cell) && cell.Role.IsKey && cell.Role.HasOtherUnique,
            OwnRowIsDuplicate
        ),
        new(
            "CN-5",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.Uniqueness],
            cell => IsComparedByIdentity(cell) && !IsMadeByDatabase(cell) && cell.Role.IsUnique,
            "1 行目と同じ値の新しい行の重複が []（期待 [Val]）"
        ),
        new(
            "CN-5",
            SpecialColumnsSlice,
            InMemory,
            [ColumnTypeRoleScenario.Uniqueness],
            // inet のキーは、ストアが同じインスタンスを返すので当たる
            cell => IsArray(cell) && cell.Role.IsKey && cell.Role.HasOtherUnique,
            "自分の行を重複と答えた: Code"
        ),
        // 配列のキーは、書いたキーと同じ中身の別のインスタンスで引けない
        new(
            "CN-1",
            InMemorySlice,
            InMemory,
            [ColumnTypeRoleScenario.Get],
            cell => IsArray(cell) && cell.Role.IsKey && !DoesNotCompile(cell),
            "書いたキーで読めない"
        ),
        new(
            "CN-1",
            InMemorySlice,
            InMemory,
            [ColumnTypeRoleScenario.Delete],
            cell => IsArray(cell) && cell.Role.IsKey && !DoesNotCompile(cell),
            "書いたキーの削除が行に当たらない"
        ),
        new(
            "7IA10",
            InMemorySlice,
            InMemory,
            [ColumnTypeRoleScenario.Order],
            cell =>
                (IsUnmappedBySqlite(cell) && !DoesNotCompile(cell))
                // 比べる 2 行が無い（7IA3）か、どの行も null の組は起きない
                && !(IsMadeByDatabase(cell) && (cell.Role.IsUnique || IsNullUntilSet(cell))),
            "must implement IComparable"
        ),
        // 除外して取得した無制限バイナリの空の値を、保存した値とみなす
        new(
            "7GB4",
            SpecialColumnsSlice,
            Both,
            [ColumnTypeRoleScenario.References, ColumnTypeRoleScenario.EditModelReferences],
            cell => IsExcluded(cell) && IsReferenced(cell) && !IsMadeByDatabase(cell),
            NoReference
        ),
        new(
            "7GB4",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.References, ColumnTypeRoleScenario.EditModelReferences],
            // インメモリは計算しないので、保存した値も空のまま一致する
            cell => IsExcluded(cell) && IsReferenced(cell) && IsMadeByDatabase(cell),
            NoReference
        ),
        new(
            "CN-4",
            SpecialColumnsSlice,
            Both,
            [ColumnTypeRoleScenario.Uniqueness],
            IsExcludedUnique,
            "自分の行を重複と答えた: Val"
        ),
        new(
            "CN-4",
            SpecialColumnsSlice,
            Both,
            [ColumnTypeRoleScenario.EditModelUniqueness],
            IsExcludedUnique,
            OwnRowIsDuplicate
        ),
        new(
            "7IA2",
            InMemorySlice,
            InMemory,
            [ColumnTypeRoleScenario.Update],
            IsExcludedUnique,
            UniqueViolation
        ),
        // SQLite の blob の口は、索引のある列へ書けず、生成列のある表を開けない
        new(
            "7CB6",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.StreamWrite],
            cell =>
                IsExcluded(cell)
                && !IsMadeByDatabase(cell)
                && cell.Role.IsUnique
                && !IsReferenced(cell),
            "cannot open indexed column for writing"
        ),
        new(
            "7CB6",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.StreamWrite],
            // 書き込みの前に列を長さだけの値へ変えるので、参照されている値では外部キーが先に断る
            cell => IsExcluded(cell) && !IsMadeByDatabase(cell) && IsReferenced(cell),
            "FOREIGN KEY constraint failed"
        ),
        new(
            "CN-6",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.StreamWrite, ColumnTypeRoleScenario.StreamRead],
            cell => IsExcluded(cell) && cell.Role.HasOtherComputed,
            "cannot open table with generated columns"
        ),
        new(
            "CN-6",
            SpecialColumnsSlice,
            Sqlite,
            [ColumnTypeRoleScenario.StreamRead],
            cell => IsExcluded(cell) && IsMadeByDatabase(cell),
            "cannot open table with generated columns"
        ),
    ];

    /// <summary>失敗の持ち場（実装先と組）</summary>
    /// <param name="target">実装先</param>
    /// <param name="cell">組</param>
    public static string ScopeOf(RuntimeTarget target, ColumnRoleCell cell) =>
        $"{target}/{cell.Id}";

    /// <summary>一覧（原因 × 実装先 × 当たる組 × 手順）</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.GeneratedRuntime,
            [
                .. from cause in Causes
                from target in cause.Targets
                from cell in ColumnTypeRoleCells
                    .Regular(target)
                    .Concat(ColumnTypeRoleCells.Nightly(target))
                where cause.Applies(cell)
                from step in cause.Steps
                select new KnownEntry(
                    cause.Finding,
                    KnownKind.Pending,
                    cause.FixedIn,
                    Reason: null,
                    ScopeOf(target, cell),
                    KnownMatch.ExactSignature,
                    step,
                    ReasonContains: cause.DetailContains
                ),
            ]
        );

    /// <summary>生成物がコンパイルできない組（動かす段の手前で終わる）</summary>
    private static bool DoesNotCompile(ColumnRoleCell cell) =>
        IsComparedByIdentity(cell) && cell.Role.Referenced == ColumnReference.OtherUnique;

    /// <summary>EF Core のモデルが組めない組（どの表も読み書きできない）</summary>
    private static bool HasNoModel(ColumnRoleCell cell) =>
        IsReferencedByNarrower(cell)
        || IsReferencedAndMadeByDatabase(cell)
        || IsKeyWithoutOrder(cell);

    /// <summary>C# の型が違う外部キーに参照される列か</summary>
    private static bool IsReferencedByNarrower(ColumnRoleCell cell) =>
        cell.Role.Referenced == ColumnReference.Narrower;

    /// <summary>DB が値を作る列が、外部キーに参照されるか（主キーを含む）</summary>
    private static bool IsReferencedAndMadeByDatabase(ColumnRoleCell cell) =>
        cell.Role.ValueSource != ColumnValueSource.User && IsReferenced(cell);

    /// <summary>大小を比べられない型の列が、主キーか一意制約に入るか</summary>
    private static bool IsKeyWithoutOrder(ColumnRoleCell cell) =>
        (IsIpAddress(cell) || IsIpNetwork(cell))
        && (cell.Role.IsKey || cell.Role.IsUnique)
        && !DoesNotCompile(cell);

    private static bool IsMadeByDatabase(ColumnRoleCell cell) =>
        cell.Role.ValueSource != ColumnValueSource.User && !cell.Role.IsKey;

    /// <summary>まだ値の無い列が null か（参照型の inet と、値オブジェクトの列。ほかの NOT NULL の列は型の既定値を持つ）</summary>
    private static bool IsNullUntilSet(ColumnRoleCell cell) =>
        IsIpAddress(cell) || (cell.Variant == ColumnRoleVariant.ValueObjects && !IsArray(cell));

    /// <summary>書いていない列が、null でなく型の既定値を持つか</summary>
    private static bool IsUnsetButPresent(ColumnRoleCell cell) =>
        IsMadeByDatabase(cell) && !IsNullUntilSet(cell);

    private static bool IsReferenced(ColumnRoleCell cell) =>
        cell.Role.Referenced == ColumnReference.Same;

    private static bool IsArray(ColumnRoleCell cell) => cell.Type.Name == ColumnRoleGrid.Array;

    private static bool IsIpAddress(ColumnRoleCell cell) =>
        cell.Type.Name == ColumnRoleGrid.IpAddress;

    private static bool IsIpNetwork(ColumnRoleCell cell) =>
        cell.Type.Name == ColumnRoleGrid.IpNetwork;

    /// <summary>値の等値の演算子を持たない型か</summary>
    private static bool IsComparedByIdentity(ColumnRoleCell cell) =>
        IsArray(cell) || IsIpAddress(cell);

    private static bool IsUnmappedBySqlite(ColumnRoleCell cell) =>
        IsComparedByIdentity(cell) || IsIpNetwork(cell);

    private static bool IsInEditModel(ColumnRoleCell cell) => !IsComparedByIdentity(cell);

    private static bool IsReferencedByIdentity(ColumnRoleCell cell) =>
        IsComparedByIdentity(cell)
        && IsReferenced(cell)
        // 計算されない inet の列は null のままで、参照されない
        && !(IsIpAddress(cell) && IsMadeByDatabase(cell));

    private static bool IsExcluded(ColumnRoleCell cell) =>
        cell.Type.Name == ColumnRoleGrid.Unbounded
        && cell.Variant != ColumnRoleVariant.IncludeUnbounded;

    /// <summary>空の値を持つ別の行と取り違える組か（値の無いとき null になる列は、除外して取得すると比べない）</summary>
    private static bool IsExcludedUnique(ColumnRoleCell cell) =>
        IsExcluded(cell)
        && !IsMadeByDatabase(cell)
        && !IsNullUntilSet(cell)
        && cell.Role is { IsUnique: true, IsNullable: false };
}
