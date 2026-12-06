using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedBackendParityFixture;

/// <summary>
/// 実装先どうしの一致の図の、参照の照会の拡張点（<c>CollectCustomReferenceChecks</c>）の実装の判定
/// </summary>
/// <remarks>
/// <para>
/// 図の外部キーでは表せない参照を足す拡張点の見本で、名前が <see cref="KeeperName"/> の社員に「給与の記録が参照している」参照を返す。
/// QuickER 版・インメモリ・EF Core の社員のリポジトリが同じ判定を登録する（利用者がそうするのと同じ partial クラスの形）。
/// EF Core 単独で生成したフィクスチャは型が別の名前空間なので、同じ規則を
/// <c>GeneratedBackendParityEfCoreOnlyFixture.EmployeeReferenceHook</c> が写す。
/// </para>
/// <para>
/// 参照の照会は図の外部キーの参照の後ろにフックの参照を並べ、フックの参照の <c>OnDelete</c> は null（決まった形のシナリオ
/// <c>reference-check-*</c> が 5 つの実装先で比べる）。
/// </para>
/// </remarks>
public static class EmployeeReferenceHook
{
    /// <summary>フックが参照を返す社員の名前</summary>
    public const string KeeperName = "Keeper";

    /// <summary>フックが返す参照の子の表の名前</summary>
    public const string ChildTableName = "payroll";

    /// <summary>フックが返す参照の文言</summary>
    public const string Message = "kept for payroll";

    /// <summary>名前が <see cref="KeeperName"/> の社員なら参照を返す判定</summary>
    public static Task<ForeignKeyReference?> CheckAsync(
        EmployeeEntity entity,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<ForeignKeyReference?>(
            entity.EmployeeName is { Value: KeeperName }
                ? new ForeignKeyReference(
                    null,
                    ChildTableName,
                    Array.Empty<string>(),
                    new[] { nameof(EmployeeEntity.Id) },
                    Message: Message
                )
                : null
        );
}

/// <summary>QuickER 版（SQLite）の社員のリポジトリの参照の照会のフック</summary>
public sealed partial class EmployeeRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<EmployeeEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<EmployeeEntity>>()).Add(
            EmployeeReferenceHook.CheckAsync
        );
}

/// <summary>インメモリの社員のリポジトリの参照の照会のフック</summary>
public sealed partial class InMemoryEmployeeRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<EmployeeEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<EmployeeEntity>>()).Add(
            EmployeeReferenceHook.CheckAsync
        );
}

/// <summary>EF Core の社員のリポジトリの参照の照会のフック</summary>
public sealed partial class EfCoreEmployeeRepository
{
    /// <summary>ユーザー定義の参照の照会を登録する</summary>
    partial void CollectCustomReferenceChecks(ref List<ReferenceCheck<EmployeeEntity>>? checks) =>
        (checks ??= new List<ReferenceCheck<EmployeeEntity>>()).Add(
            EmployeeReferenceHook.CheckAsync
        );
}
