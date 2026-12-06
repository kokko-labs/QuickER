using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace QuickER.Tests.GeneratedBackendParityEfCoreOnlyFixture;

/// <summary>
/// EF Core 単独で生成した実装先どうしの一致の図の、参照の照会の拡張点（<c>CollectCustomReferenceChecks</c>）の実装の判定
/// </summary>
/// <remarks>
/// 規則は <c>GeneratedBackendParityFixture.EmployeeReferenceHook</c> と同じ（型が別の名前空間なので写す）。実装先
/// <c>RemoteEfCoreOnly</c> のサーバーのリポジトリが登録し、ほかの 4 つの実装先と同じ参照を返す。
/// </remarks>
public static class EmployeeReferenceHook
{
    /// <summary>名前が <c>GeneratedBackendParityFixture.EmployeeReferenceHook.KeeperName</c> の社員なら参照を返す判定</summary>
    public static Task<ForeignKeyReference?> CheckAsync(
        EmployeeEntity entity,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<ForeignKeyReference?>(
            entity.EmployeeName
                is { Value: GeneratedBackendParityFixture.EmployeeReferenceHook.KeeperName }
                ? new ForeignKeyReference(
                    null,
                    GeneratedBackendParityFixture.EmployeeReferenceHook.ChildTableName,
                    Array.Empty<string>(),
                    new[] { nameof(EmployeeEntity.Id) },
                    Message: GeneratedBackendParityFixture.EmployeeReferenceHook.Message
                )
                : null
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
