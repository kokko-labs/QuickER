using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>拠点の行（複合の外部キーの親。<paramref name="Site"/> は NULL を持てる参照される列）</summary>
public sealed record DepotRow(int Id, string Country, int? Site = null) : ParityRow
{
    public override EntityBaseCore Build() =>
        new DepotEntity
        {
            DepotId = DepotIdValue.Create(Id),
            DepotCountry = DepotCountryValue.Create(Country),
            DepotSite = Site is null ? null : DepotSiteValue.Create(Site.Value),
        };
}

/// <summary>拠点の訪問の行（複合の外部キー <c>(visit_country, visit_site)</c> の子。どちらの列も NULL を持てる）</summary>
public sealed record DepotVisitRow(int Id, string? Country = null, int? Site = null) : ParityRow
{
    public override EntityBaseCore Build() =>
        new DepotVisitEntity
        {
            VisitId = VisitIdValue.Create(Id),
            VisitCountry = Country is null ? null : DepotCountryValue.Create(Country),
            VisitSite = Site is null ? null : DepotSiteValue.Create(Site.Value),
        };
}

/// <summary>
/// 行の値で組んだエンティティの <c>CheckReferencesAsync</c> を、リモート面のリポジトリで呼ぶ手（5 つの実装先で流れる）。
/// <paramref name="Stored"/> のときは行のキーで保存先から読んだエンティティを渡し（無ければ <c>missing</c>）、そうでなければ
/// 組んだエンティティ（保存していない値）をそのまま渡す
/// </summary>
/// <remarks>
/// <para>
/// 戻り値は参照を返された順に 1 行ずつ <c>制約名:子の表:(子のプロパティ)->(親のプロパティ):削除の動作[:文言]</c> で並べる。
/// 制約名と削除の動作が null（拡張点 <c>CollectCustomReferenceChecks</c> が足した参照）は <c>(null)</c> と書く。図の外部キーの
/// 参照の後ろにフックの参照が並ぶこと、NULL を含む値の外部キーを照会しないこと、複合の外部キーは全部の列が一致する子だけを
/// 数えることを、実装先をまたいで同じ文字列で比べる。
/// </para>
/// <para>保存していないエンティティを渡す形は、照会がエンティティの値だけで子の行を探すことを見る。</para>
/// </remarks>
public sealed record CheckReferencesOp(ParityRow Row, bool Stored = true) : ParityOp
{
    public override string Name => $"CheckReferences:{(Stored ? "stored" : "unsaved")}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        IReadOnlyList<ForeignKeyReference>? references = Row.Build() switch
        {
            CustomerEntity c => await CheckAsync(
                backend.Customers,
                c,
                () => backend.Customers.GetByIdAsync(c.CustomerId, ct),
                ct
            ),
            EmployeeEntity e => await CheckAsync(
                backend.Remote<IEmployeeRemoteRepository>(),
                e,
                () => backend.Remote<IEmployeeRemoteRepository>().GetByIdAsync(e.Id, ct),
                ct
            ),
            DepotEntity d => await CheckAsync(
                backend.Remote<IDepotRemoteRepository>(),
                d,
                () => backend.Remote<IDepotRemoteRepository>().GetByIdAsync(d.DepotId, ct),
                ct
            ),
            var other => throw new ArgumentException(
                $"No reference check path for {other.GetType().Name}.",
                nameof(Row)
            ),
        };

        return references is null ? "missing" : Format(references);
    }

    /// <summary>保存先から読んだエンティティか組んだエンティティを照会する（読んで無ければ null）</summary>
    private async Task<IReadOnlyList<ForeignKeyReference>?> CheckAsync<TEntity, TKey>(
        IRemoteRepository<TEntity, TKey> repository,
        TEntity built,
        Func<Task<TEntity?>> load,
        CancellationToken ct
    )
        where TEntity : EntityBaseCore, new()
    {
        var entity = Stored ? await load() : built;

        return entity is null ? null : await repository.CheckReferencesAsync(entity, ct);
    }

    /// <summary>参照の並びを 1 行の文字列にする</summary>
    public static string Format(IReadOnlyList<ForeignKeyReference> references) =>
        "refs=["
        + string.Join(
            " | ",
            references.Select(r =>
                $"{r.ConstraintName ?? "(null)"}:{r.ChildTableName}:"
                + $"({string.Join(",", r.ChildPropertyNames)})->({string.Join(",", r.PropertyNames)}):"
                + (r.OnDelete?.ToString() ?? "(null)")
                + (r.Message is null ? "" : $":{r.Message}")
            )
        )
        + "]";
}
