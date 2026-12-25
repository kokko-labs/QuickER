using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>顧客のプロフィールの行（顧客の別の表への 1 対 1 の子。<paramref name="Customer"/> は一意な外部キー）</summary>
public sealed record CustomerProfileRow(int Id, int Customer, string Bio, int? Tier = null)
    : ParityRow
{
    public override EntityBaseCore Build() =>
        new CustomerProfileEntity
        {
            ProfileId = ProfileIdValue.Create(Id),
            CustomerId = CustomerIdValue.Create(Customer),
            Bio = BioValue.Create(Bio),
            Tier = Tier is null ? null : TierValue.Create(Tier.Value),
        };
}

/// <summary>顧客の 1 対 1 の子を一緒に読む名前付きクエリ（BackendParityFixtureDefinition の 3 本と集約の印の 1 本）</summary>
public enum ParityOneToOneRead
{
    /// <summary>顧客 1 件＋1 対 1 の子（<c>FindWithProfile</c>）</summary>
    CustomerWithProfile,

    /// <summary>顧客の一覧（Id の下限・Id の順）＋1 対 1 の子（<c>ListWithProfile</c>）</summary>
    CustomersWithProfile,

    /// <summary>プロフィールの一覧（Id の下限・Id の順）＋顧客の親参照（<c>ListProfilesWithCustomer</c>）</summary>
    ProfilesWithCustomer,

    /// <summary>顧客 1 件＋集約（<c>FindWithGraph</c>。1 対 1 の子はグラフ保存の子なので集約に入る）</summary>
    CustomerWithGraph,
}

/// <summary>
/// 顧客の 1 対 1 の子を一緒に読む名前付きクエリをリモート面のリポジトリで呼ぶ（5 つの実装先で流れる）。戻り値は行ごとに、根の列と、
/// 読んだ 1 対 1 の子の列と子の親参照の有無（<c>up</c>）か読んだ親の列と親の 1 対 1 の子の有無（<c>back</c>）を書く
/// </summary>
/// <remarks>
/// <para>
/// 逆向きのナビゲーション（子の親参照・親の 1 対 1 の子）は、どの実装先も埋めない（EF Core の fix-up が埋めたものは実行器が戻す。
/// リモートは読んだ親だけを運ぶ）。読んだ行は置かない（比べるのは戻り値だけ）。
/// </para>
/// <para>
/// <see cref="ParityOneToOneRead.CustomerWithGraph"/> は 1 対 1 の子だけを書く（集約のほかの部分は
/// <see cref="NamedQueryIncludeGraphOp"/> が書く）。
/// </para>
/// </remarks>
/// <param name="Query">呼ぶクエリ</param>
/// <param name="Argument">顧客の Id（単一）か Id の下限（一覧）</param>
public sealed record OneToOneReadOp(ParityOneToOneRead Query, int Argument) : ParityOp
{
    public override string Name => $"OneToOneRead:{Query}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        switch (Query)
        {
            case ParityOneToOneRead.CustomerWithProfile:
            {
                var customer = await backend.Customers.FindWithProfileAsync(Argument, ct);

                return customer is null ? "null" : WithProfile(customer);
            }
            case ParityOneToOneRead.CustomersWithProfile:
                return NamedQueryIncludeOp.Rows(
                    await backend.Customers.ListWithProfileAsync(Argument, ct),
                    WithProfile
                );
            case ParityOneToOneRead.ProfilesWithCustomer:
                return NamedQueryIncludeOp.Rows(
                    await backend
                        .Remote<ICustomerProfileRemoteRepository>()
                        .ListProfilesWithCustomerAsync(Argument, ct),
                    profile =>
                        $"{ParityFormat.CustomerProfile(profile)} "
                        + (
                            profile.Customer is { } customer
                                ? $"parent=[{ParityFormat.Customer(customer)} back={(customer.CustomerProfile is null ? "none" : "set")}]"
                                : "parent=none"
                        )
                );
            case ParityOneToOneRead.CustomerWithGraph:
            {
                var customer = await backend.Customers.FindWithGraphAsync(Argument, ct);

                return customer is null ? "null" : WithProfile(customer);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(Query), Query, null);
        }
    }

    /// <summary>顧客の列と、読んだ 1 対 1 の子（読まなければ <c>none</c>）と子の親参照の有無</summary>
    private static string WithProfile(CustomerEntity customer) =>
        $"{ParityFormat.Customer(customer)} "
        + (
            customer.CustomerProfile is { } profile
                ? $"profile=[{ParityFormat.CustomerProfile(profile)} up={(profile.Customer is null ? "none" : "set")}]"
                : "profile=none"
        );
}

/// <summary>顧客の 1 対 1 の子のグラフ保存の形</summary>
public enum ParityOneToOneSave
{
    /// <summary>顧客を読み（子は読まない）、新しいプロフィール（Added・外部キーは顧客のキー）を 1 対 1 のナビゲーションへ置いて顧客をグラフ保存する</summary>
    AttachNew,

    /// <summary><see cref="AttachNew"/> の外部キーを書かない形（新しい行の未設定の外部キーは、整合の検査が親のキーで埋める）</summary>
    AttachNewUnsetKey,

    /// <summary>顧客を子ごと読み、子の <c>bio</c> を書き換えて（Updated）顧客をグラフ保存する</summary>
    Edit,

    /// <summary>顧客を子ごと読み、子に削除の印を付けて顧客をグラフ保存する</summary>
    Remove,

    /// <summary>顧客を読み、別の顧客のプロフィールを読んで外部キーをこの顧客へ付け替え（Updated）、1 対 1 のナビゲーションへ置いて顧客をグラフ保存する</summary>
    Move,

    /// <summary>顧客を子ごと読み、根に削除の印を付けてグラフ保存する（子はカスケードで消す）</summary>
    DeleteRootWithProfile,

    /// <summary>顧客を子を読まずに読み、根に削除の印を付けてグラフ保存する（子は DB の ON DELETE CASCADE で消える）</summary>
    DeleteRootWithoutProfile,
}

/// <summary>
/// 顧客の 1 対 1 の子のグラフ保存（<see cref="ParityOneToOneSave"/>）をリモート面で流す。戻り値は保存した行の数と、保存の後の根の
/// 1 対 1 のナビゲーション（子のキーと RowState か <c>none</c>）
/// </summary>
/// <remarks>
/// 保存の後のナビゲーションは、削除した子が外れるか（<c>CascadeCollections.RemoveDeletedChildren</c> の単一のナビゲーションの腕）と、
/// 書いた子が受け入れられた状態になるかを見る。読んだ行はスロットに置かない（比べるのは戻り値と保存先の状態）。
/// </remarks>
/// <param name="Kind">形</param>
/// <param name="Customer">根の顧客の Id</param>
/// <param name="Profile">プロフィールの Id（新しい行・付け替える行。ほかの形は使わない）</param>
/// <param name="Bio">新しい行・書き換えの <c>bio</c>（ほかの形は使わない）</param>
public sealed record OneToOneSaveOp(
    ParityOneToOneSave Kind,
    int Customer,
    int Profile = 0,
    string Bio = "-"
) : ParityOp
{
    public override string Name => $"OneToOneSave:{Kind}";

    /// <summary>
    /// 外部キーを書かない形は直結の実装先だけ（リモートの通信は OpenAPI の説明書と照らし、説明書は NOT NULL の列の null を
    /// 許さないので、未設定の外部キーを null で送る本文は説明書に合わない）
    /// </summary>
    public override bool Supports(ParityBackendKind kind) =>
        Kind != ParityOneToOneSave.AttachNewUnsetKey || !ParityBackendKinds.IsRemote(kind);

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var root = Kind switch
        {
            ParityOneToOneSave.Edit
            or ParityOneToOneSave.Remove
            or ParityOneToOneSave.DeleteRootWithProfile =>
                await backend.Customers.FindWithProfileAsync(Customer, ct),
            _ => await backend.Customers.GetByIdAsync(CustomerIdValue.Create(Customer), ct),
        };

        if (root is null)
        {
            return "null";
        }

        switch (Kind)
        {
            case ParityOneToOneSave.AttachNew:
            case ParityOneToOneSave.AttachNewUnsetKey:
            {
                var profile = (CustomerProfileEntity)
                    new CustomerProfileRow(Profile, Customer, Bio).Build();

                if (Kind == ParityOneToOneSave.AttachNewUnsetKey)
                {
                    profile.CustomerId = null!;
                }

                profile.MarkAdded();
                root.CustomerProfile = profile;
                break;
            }

            case ParityOneToOneSave.Edit:
            {
                var profile = Held(root);
                profile.Bio = BioValue.Create(Bio);
                profile.MarkUpdated();
                break;
            }

            case ParityOneToOneSave.Remove:
                Held(root).MarkRemoved();
                break;

            case ParityOneToOneSave.Move:
            {
                var profile =
                    await backend
                        .Remote<ICustomerProfileRemoteRepository>()
                        .GetByIdAsync(ProfileIdValue.Create(Profile), ct)
                    ?? throw new InvalidOperationException(
                        $"customer_profiles/{Profile} is missing."
                    );
                profile.CustomerId = CustomerIdValue.Create(Customer);
                profile.MarkUpdated();
                root.CustomerProfile = profile;
                break;
            }

            case ParityOneToOneSave.DeleteRootWithProfile:
            case ParityOneToOneSave.DeleteRootWithoutProfile:
                root.MarkRemoved();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null);
        }

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = await backend.Customers.SaveAsync(root, SaveOptions.Default, ct);
        var after = root.CustomerProfile is { } held
            ? $"{ParityFormat.KeyOf(held)}({held.RowState})"
            : "none";

        return $"rows={backend.Record(saved)} profile={after}";
    }

    private CustomerProfileEntity Held(CustomerEntity root) =>
        root.CustomerProfile
        ?? throw new InvalidOperationException(
            $"customers/{Customer} has no profile to {Kind.ToString().ToLower(CultureInfo.InvariantCulture)}."
        );
}

/// <summary>顧客のプロフィール（1 対 1 の子）の手の作り方</summary>
public static class OneToOneOps
{
    /// <summary>1 対 1 の子を一緒に読む手</summary>
    public static ParityOp Read(ParityOneToOneRead query, int argument) =>
        new OneToOneReadOp(query, argument);

    /// <summary>1 対 1 の子のグラフ保存の手</summary>
    public static ParityOp Save(
        ParityOneToOneSave kind,
        int customer,
        int profile = 0,
        string bio = "-"
    ) => new OneToOneSaveOp(kind, customer, profile, bio);
}

/// <summary>保存先のプロフィールを読み、スロットの根の顧客の 1 対 1 のナビゲーションへ置く（乱数の列の手）</summary>
public sealed record AttachProfileOp(string Slot, int ProfileId) : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var profile = await backend
            .Remote<ICustomerProfileRemoteRepository>()
            .GetByIdAsync(ProfileIdValue.Create(ProfileId), ct);

        if (profile is null)
        {
            return "null";
        }

        ((CustomerEntity)Root(backend, Slot)).CustomerProfile = profile;

        return "attached";
    }
}

/// <summary>新しいプロフィール（外部キーを書いた行）を、スロットの根の顧客の 1 対 1 のナビゲーションへ置く（乱数の列の手）</summary>
public sealed record NewProfileOp(string Slot, CustomerProfileRow Row) : ParityOp
{
    /// <summary>置く行の状態</summary>
    /// <remarks>公開のプロパティにしないのは、種の指紋の要約（公開のプロパティを名前の順に書く）を変えないため。</remarks>
    internal RowState State { get; init; } = RowState.Added;

    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var profile = Row.Build();
        NewRootOp.ApplyState(profile, State);
        ((CustomerEntity)Root(backend, Slot)).CustomerProfile = (CustomerProfileEntity)profile;

        return Task.FromResult("added");
    }
}

/// <summary>スロットの根の顧客のプロフィールの列を書き換え、Updated にする（Added のままの行は Added のまま。乱数の列の手）</summary>
public sealed record EditProfileOp(string Slot, string Bio, int? Tier) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var profile =
            ((CustomerEntity)Root(backend, Slot)).CustomerProfile
            ?? throw new InvalidOperationException($"Slot '{Slot}' holds no profile.");
        profile.Bio = BioValue.Create(Bio);
        profile.Tier = Tier is null ? null : TierValue.Create(Tier.Value);

        if (profile.RowState != RowState.Added)
        {
            profile.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}
