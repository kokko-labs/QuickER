using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 行の値で組んだエンティティの <c>CheckUniquenessAsync</c> を、リモート面のリポジトリで呼ぶ手（5 つの実装先で流れる）。
/// <paramref name="Stored"/> のときは行のキーで保存先から読んだエンティティを渡し（無ければ <c>missing</c>）、そうでなければ
/// 組んだエンティティ（保存していない値）をそのまま渡す
/// </summary>
/// <remarks>
/// <para>
/// 戻り値は違反を返された順に 1 行ずつ <c>制約名:(プロパティ)[:文言]</c> で並べる。単一列と複合の一意制約・自分の行を
/// 数えないこと・違反の並びを、実装先をまたいで同じ文字列で比べる。
/// </para>
/// <para>
/// リモートの 2 つの実装先では、エンティティを要求の本文で送る。本文の形は通信の照合（<c>OpenApiWireCheck</c>）が説明書と
/// 照らすので、クライアントが説明書と違う鍵で送ると、この手を含むシナリオのリモートの実装先が赤になる。
/// </para>
/// </remarks>
public sealed record CheckUniquenessOp(ParityRow Row, bool Stored = false) : ParityOp
{
    public override string Name => $"CheckUniqueness:{(Stored ? "stored" : "unsaved")}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        IReadOnlyList<UniquenessViolation>? violations = Row.Build() switch
        {
            CustomerEntity c => await CheckAsync(
                backend.Customers,
                c,
                () => backend.Customers.GetByIdAsync(c.CustomerId, ct),
                ct
            ),
            DepotEntity d => await CheckAsync(
                backend.Remote<IDepotRemoteRepository>(),
                d,
                () => backend.Remote<IDepotRemoteRepository>().GetByIdAsync(d.DepotId, ct),
                ct
            ),
            CustomerNoteEntity n => await CheckAsync(
                backend.Remote<ICustomerNoteRemoteRepository>(),
                n,
                () => backend.Remote<ICustomerNoteRemoteRepository>().GetByIdAsync(n.NoteId, ct),
                ct
            ),
            var other => throw new ArgumentException(
                $"No uniqueness check path for {other.GetType().Name}.",
                nameof(Row)
            ),
        };

        return violations is null ? "missing" : Format(violations);
    }

    /// <summary>保存先から読んだエンティティか組んだエンティティを照会する（読んで無ければ null）</summary>
    private async Task<IReadOnlyList<UniquenessViolation>?> CheckAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        TEntity built,
        Func<Task<TEntity?>> load,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, new()
    {
        var entity = Stored ? await load() : built;

        return entity is null ? null : await repository.CheckUniquenessAsync(entity, ct);
    }

    /// <summary>違反の並びを 1 行の文字列にする</summary>
    public static string Format(IReadOnlyList<UniquenessViolation> violations) =>
        "violations=["
        + string.Join(
            " | ",
            violations.Select(v =>
                $"{v.ConstraintName}:({string.Join(",", v.PropertyNames)})"
                + (v.Message is null ? "" : $":{v.Message}")
            )
        )
        + "]";
}
