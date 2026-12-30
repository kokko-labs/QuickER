using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// EditModel の操作の列の単一の子の世界（<c>InMemoryFixture.g.cs</c> の customers → customer_profiles・インメモリ）。対象はプロフィール
/// </summary>
/// <remarks>
/// 保存済みの対象の群は顧客 1 にプロフィール 10 を付けた行から、新しい対象の群はプロフィールの無い顧客 1 に、段 1 の前に
/// 新しいプロフィール 900 を代入して始める。
/// </remarks>
internal sealed class EditModelOpProfileWorld : IEditModelOpWorld
{
    /// <summary>BeginEdit と CancelEdit の間に入れる値（取り消されるので保存に出ない）</summary>
    private const string CancelledValue = "cancelled";

    private readonly InMemoryDataStore _store = new();
    private readonly CustomerMapper _mapper = new();
    private readonly CustomerEditModel _root;
    private readonly CustomerProfileEditModel _target;

    /// <summary>世界を作る</summary>
    /// <param name="newTarget">対象が新しい行か</param>
    public EditModelOpProfileWorld(bool newTarget)
    {
        Seed(withProfile: !newTarget);
        _root = _mapper.CreateEditModel(Load());
        _target = newTarget ? NewProfile(EditModelOpGroups.NewKey, "n900") : _root.CustomerProfile!;

        if (newTarget)
        {
            _root.CustomerProfile = _target;
        }
    }

    /// <inheritdoc/>
    public IEnumerable<(string Name, object Item)> Subjects => [("根", _root), ("対象", _target)];

    /// <inheritdoc/>
    public void Apply(EmStep step)
    {
        switch (step.Move)
        {
            case EmMove.Edit:
                _target.BindingBio = step.Value!;
                return;
            case EmMove.EditUnconvertible:
                _target.BindingCustomerId = step.Value!;
                return;
            case EmMove.MarkRemoved:
                _target.MarkRemoved();
                return;
            case EmMove.Remove:
            case EmMove.Detach:
                _root.CustomerProfile = null;
                return;
            case EmMove.Replace:
                _root.CustomerProfile = NewProfile(
                    step.FreshKey!.Value,
                    "f" + step.FreshKey.Value.ToString(CultureInfo.InvariantCulture)
                );
                return;
            case EmMove.Restore:
                _root.CustomerProfile = _target;
                return;
            case EmMove.BeginEditCancel:
                _target.BeginEdit();
                _target.BindingBio = CancelledValue;
                _target.CancelEdit();
                return;
            case EmMove.BeginDetachCancel:
                _target.BeginEdit();
                _root.CustomerProfile = null;
                _target.CancelEdit();
                return;
            case EmMove.BeginMark:
                _target.BeginEdit();
                _target.MarkRemoved();
                return;
            case EmMove.CancelEdit:
                _target.CancelEdit();
                return;
            case EmMove.MarkTargetAdded:
                _target.MarkAdded();
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step.Move, null);
        }
    }

    /// <inheritdoc/>
    /// <remarks>入力の列はプロフィールの顧客（外部キー。変換できない入力は確定値を変えないので親を付け替えない）。</remarks>
    public EmInputObservation ObserveInput() =>
        EmInputObservation.Of(
            _target,
            nameof(CustomerProfileEditModel.BindingCustomerId),
            _target.BindingCustomerId,
            _target.CustomerId,
            _target.RowState
        );

    /// <inheritdoc/>
    public string TargetKeyInput
    {
        get => _target.BindingProfileId;
        set => _target.BindingProfileId = value;
    }

    /// <inheritdoc/>
    public object BuildForSave() => _mapper.CreateEntity(_root, includeRemoved: true);

    /// <inheritdoc/>
    public void BuildForDisplay() => _mapper.CreateEntity(_root, includeRemoved: false);

    /// <inheritdoc/>
    public Task SaveAsync(object graph) =>
        new InMemoryCustomerRepository(_store).SaveAsync((CustomerEntity)graph);

    /// <inheritdoc/>
    public Task SaveFailingAsync(object graph, bool rejected) =>
        FailingSave.RunAsync(
            rejected,
            options =>
                new InMemoryCustomerRepository(
                    _store,
                    new SaveHookRegistry()
                        .Add(new ThrowingHook<CustomerEntity>(rejected))
                        .Add(new ThrowingHook<CustomerProfileEntity>(rejected))
                ).SaveAsync((CustomerEntity)graph, options)
        );

    /// <inheritdoc/>
    public Task SaveSkippingDeletesAsync(object graph) =>
        new InMemoryCustomerRepository(
            _store,
            new SaveHookRegistry()
                .Add(new SkippingDeleteHook<CustomerEntity>())
                .Add(new SkippingDeleteHook<CustomerProfileEntity>())
        ).SaveAsync((CustomerEntity)graph);

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key)> DeletionsIn(object graph) =>
        ((CustomerEntity)graph).CustomerProfile is { IsRemoved: true } profile
            ? [(EditModelOpGroups.Profiles, profile.ProfileId)]
            : [];

    /// <inheritdoc/>
    public void AcceptSaved(object graph, bool deletionsSkipped) =>
        _mapper.AcceptSaved(_root, (CustomerEntity)graph, deletionsSkipped);

    /// <inheritdoc/>
    public void AcceptChanges() => _root.AcceptChanges();

    /// <inheritdoc/>
    public void Restore(EmRestore restore)
    {
        switch (restore)
        {
            case EmRestore.None:
                return;
            case EmRestore.Target:
                _root.CustomerProfile = _target;
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(restore), restore, null);
        }
    }

    /// <inheritdoc/>
    public async Task<
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>>
    > ReadStoreAsync()
    {
        var customers = await new InMemoryCustomerRepository(_store).GetAllAsync();
        var profiles = await new InMemoryCustomerProfileRepository(_store).GetAllAsync();
        return new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.Ordinal)
        {
            [EditModelOpGroups.Customers] = customers.ToDictionary(
                customer => customer.CustomerId,
                customer => customer.Name ?? "(null)"
            ),
            [EditModelOpGroups.Profiles] = profiles.ToDictionary(
                profile => profile.ProfileId,
                profile => profile.Bio ?? "(null)"
            ),
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string?>> ReadParentsAsync()
    {
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);

        foreach (var customer in await new InMemoryCustomerRepository(_store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(customer)] = null;
        }

        foreach (var profile in await new InMemoryCustomerProfileRepository(_store).GetAllAsync())
        {
            parents[EditModelAnswerObserver.NameOfRow(profile)] = string.Create(
                CultureInfo.InvariantCulture,
                $"Customer{profile.CustomerId}"
            );
        }

        return parents;
    }

    /// <inheritdoc/>
    public bool HasGraphChanges() => _root.HasGraphChanges();

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool IsRemoved)> RemovedItems() => [];

    /// <inheritdoc/>
    public IReadOnlyList<(string Table, int Key, bool Unchanged)> LiveRows()
    {
        var result = new List<(string Table, int Key, bool Unchanged)>();

        if (_root.IsRemoved)
        {
            return result;
        }

        result.Add((EditModelOpGroups.Customers, _root.CustomerId!.Value, !_root.HasChanges));

        if (_root.CustomerProfile is { IsRemoved: false } profile)
        {
            result.Add((EditModelOpGroups.Profiles, profile.ProfileId!.Value, !profile.HasChanges));
        }

        return result;
    }

    /// <summary>最初の行をストアへ書く</summary>
    private void Seed(bool withProfile)
    {
        Put(new CustomerEntity { CustomerId = 1, Name = "s1" });

        if (withProfile)
        {
            Put(
                new CustomerProfileEntity
                {
                    ProfileId = 10,
                    CustomerId = 1,
                    Bio = "s10",
                }
            );
        }
    }

    /// <summary>行を新しい行としてストアへ書く（読み込みのシードと同じ形）</summary>
    private void Put(EntityBaseCore entity)
    {
        entity.MarkAdded();
        _store.Put(entity);
    }

    /// <summary>ストアから顧客とプロフィールを読み、全部を Unchanged にする</summary>
    private CustomerEntity Load()
    {
        var customer = _store.Snapshot<CustomerEntity>().Single();
        customer.CustomerProfile = _store.Snapshot<CustomerProfileEntity>().SingleOrDefault();
        customer.CustomerProfile?.MarkUnchanged();
        customer.MarkUnchanged();
        return customer;
    }

    /// <summary>新しいプロフィールの EditModel（顧客 1 の子）</summary>
    private static CustomerProfileEditModel NewProfile(int key, string bio)
    {
        var profile = new CustomerProfileMapper().CreateEditModel();
        profile.BindingProfileId = key.ToString(CultureInfo.InvariantCulture);
        profile.BindingCustomerId = "1";
        profile.BindingBio = bio;
        return profile;
    }
}

/// <summary>
/// 書く行ごとに <see cref="EmInjectedSaveFailure"/> を投げる（位置 F）か、書く行ごとに断る（位置 R）Before フック（失敗した保存を作る）
/// </summary>
/// <typeparam name="TEntity">実体の型</typeparam>
/// <param name="rejected">断るか（位置 R）</param>
internal sealed class ThrowingHook<TEntity>(bool rejected) : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) => rejected ? FailingSave.Decline() : throw new EmInjectedSaveFailure();
}

/// <summary>位置 F・R の失敗した保存の流し方</summary>
internal static class FailingSave
{
    /// <summary>流している保存で、断るフックが呼ばれたかの印（保存の流れの中だけで見える）</summary>
    private static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> Declined =
        new();

    /// <summary>断る（位置 R のフックの答え。流している保存に、断るフックが呼ばれたと印を付ける）</summary>
    public static Task<SaveHookDecision> Decline()
    {
        if (Declined.Value is { } declined)
        {
            declined.Value = true;
        }

        return Task.FromResult(SaveHookDecision.Skip("rejected"));
    }

    /// <summary>
    /// 保存を流す（位置 R は全件必須の引数で流し、断りを <see cref="EmRejectedSaveFailure"/> に包む。位置 F は既定の引数）
    /// </summary>
    /// <remarks>位置 R でフックが断ったのに保存が投げずに終わったら、断りが飛ばしに化けたとして <see cref="InvalidOperationException"/> を投げる。</remarks>
    /// <param name="rejected">位置 R か</param>
    /// <param name="save">引数を受けて保存する関数</param>
    public static async Task RunAsync(bool rejected, Func<SaveOptions?, Task<SaveResult>> save)
    {
        var declined = new System.Runtime.CompilerServices.StrongBox<bool>();
        Declined.Value = declined;

        try
        {
            await save(rejected ? new SaveOptions { RequireAllOperations = true } : null);
        }
        catch (SaveOperationRejectedException ex) when (rejected)
        {
            throw new EmRejectedSaveFailure(ex);
        }

        if (declined.Value)
        {
            throw new InvalidOperationException(
                "the save returned although a hook declined an operation under RequireAllOperations"
            );
        }
    }
}

/// <summary>削除の行を飛ばし（false を返す）、書き込みは通す Before フック（段 3 の削除を飛ばす保存を作る）</summary>
/// <typeparam name="TEntity">実体の型</typeparam>
internal sealed class SkippingDeleteHook<TEntity> : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            operation != SaveOperation.Delete ? SaveHookDecision.Proceed : SaveHookDecision.Skip()
        );
}

/// <summary>書く行（挿入・更新）の値を書き換えてから通す Before フック（保存が画面と違う値を DB に書く形を作る。削除は触らずに通す）</summary>
/// <typeparam name="TEntity">実体の型</typeparam>
/// <param name="rewrite">書く行の実体へ当てる書き換え</param>
internal sealed class RewritingHook<TEntity>(Action<TEntity> rewrite) : ISaveHook<TEntity>
    where TEntity : EntityBaseCore
{
    /// <inheritdoc/>
    public Task<SaveHookDecision> BeforeSaveAsync(
        TEntity entity,
        SaveOperation operation,
        CancellationToken cancellationToken = default
    )
    {
        if (operation != SaveOperation.Delete)
        {
            rewrite(entity);
        }

        return Task.FromResult(SaveHookDecision.Proceed);
    }
}
