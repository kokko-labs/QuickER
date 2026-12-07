using System;
using System.Collections.Generic;
using System.IO;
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

/// <summary>
/// 注文のリポジトリの protected の書き込み（<c>WriteUnboundedBinaryColumnAsync</c>）を、プロパティ名を渡して呼ぶ口
/// </summary>
/// <remarks>
/// <para>
/// 生成の Stream アクセサは除外した無制限バイナリ列の名前（<c>nameof</c>）しか渡さないので、除外列でない名前を断ることは
/// 公開の口からは届かない。利用者が派生のリポジトリで protected のメソッドを直接呼ぶのと同じ形で、QuickER 版（SQLite）と
/// インメモリの注文のリポジトリが実装する（実装先の一致の決まった形のシナリオ
/// <c>blob-protected-write-by-property-name-refuses-non-excluded-column</c> が比べる）。
/// </para>
/// </remarks>
public interface IOrderBinaryColumnByNameWriter
{
    /// <summary>プロパティ名で指した列へ Stream の中身を書く</summary>
    /// <param name="propertyName">書く列のプロパティ名</param>
    /// <param name="id">注文のキー</param>
    /// <param name="source">書く中身（null は NULL の設定）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>行を書き換えたか（行が無ければ false）</returns>
    Task<bool> WriteBinaryColumnByNameAsync(
        string propertyName,
        OrderIdValue id,
        Stream? source,
        CancellationToken cancellationToken
    );
}

/// <summary>QuickER 版（SQLite）の注文のリポジトリの protected の書き込みの口</summary>
public sealed partial class OrderRepository : IOrderBinaryColumnByNameWriter
{
    /// <inheritdoc/>
    public Task<bool> WriteBinaryColumnByNameAsync(
        string propertyName,
        OrderIdValue id,
        Stream? source,
        CancellationToken cancellationToken
    ) => WriteUnboundedBinaryColumnAsync(propertyName, id, source, null, cancellationToken);
}

/// <summary>インメモリの注文のリポジトリの protected の書き込みの口</summary>
public sealed partial class InMemoryOrderRepository : IOrderBinaryColumnByNameWriter
{
    /// <inheritdoc/>
    public Task<bool> WriteBinaryColumnByNameAsync(
        string propertyName,
        OrderIdValue id,
        Stream? source,
        CancellationToken cancellationToken
    ) => WriteUnboundedBinaryColumnAsync(propertyName, id, source, null, cancellationToken);
}
