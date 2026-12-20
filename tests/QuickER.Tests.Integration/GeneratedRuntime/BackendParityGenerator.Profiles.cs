using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 乱数の操作の列の 1 対 1 の子の列（顧客のプロフィール＝<c>customer_profiles</c>。顧客を一意な外部キーで指し、グラフ保存の子・
/// ON DELETE CASCADE）
/// </summary>
/// <remarks>
/// <para>
/// 列は、本流（<c>_random</c>）の手と列の末尾の手（<see cref="AppendTail"/>）を引き終えた後、NOT NULL の手
/// （<see cref="AppendNullIntoNotNullTail"/>）の前に、本流と別の乱数の列（<see cref="ProfileSeed"/>）だけで引く
/// （<see cref="AppendProfileTail"/>）。本流の乱数の引き方と本流の操作の列は変えない。列を置かない種の操作の列は、この列を足す前と同じ。
/// 列は顧客を消さず、注文に触れないので、NOT NULL の手が選ぶ顧客と注文も変えない。
/// </para>
/// <para>
/// 手は 8 つ：顧客のスロットへの読み込み（<see cref="LoadOp"/>）・直接の挿入（<see cref="InsertOp"/>）・保存先のプロフィールをスロットの
/// 根へ置く（<see cref="AttachProfileOp"/>）・新しいプロフィールを根へ置く（<see cref="NewProfileOp"/>。外部キーは必ず書く）・列の
/// 書き換え（<see cref="EditProfileOp"/>）・削除の印（<see cref="MarkRemovedOp"/>）・単数と複数形のグラフ保存。保存は、本流が
/// スロットに残した編集も一緒に書き、保存の形に <see cref="ParityGraphShape.OneToOneChild"/> の印を付ける。
/// </para>
/// <para>
/// <see cref="Consistent"/> を守る形だけを作る：一意な外部キーを重ねない（保存先にプロフィールのある顧客と、ほかのスロットがプロフィール
/// を持つ顧客には新しいプロフィールを置かない）・スロットのプロフィールは保存先の行と同じ（ほかのスロットが書いたら読み直すまで
/// 使わない）・削除の印の根のスロットは使わない。Save フックの規則（<see cref="HookTail"/>）が当たる顧客を持つスロットは保存しない
/// （フックが保存を変えるので、モデルが保存の結果を決められない）。
/// </para>
/// <para>
/// プロフィールを持つ顧客の削除は作らない。子を読まない削除（<c>DeleteAsync</c>・子を読まないグラフ保存）は、DB の ON DELETE CASCADE
/// が子を消し、インメモリは子を残す（受け入れた手の差 <see cref="ParityDeviation.ParentDeleteWithChildren"/>）。子を読んだグラフ保存の
/// 削除と合わせて、決まった形のシナリオ <c>one-to-one-cascade-delete-of-customer</c> が持つ。削除したプロフィールは保存の後も
/// ナビゲーションに削除の印で残る（単一のカスケードの子は外さない）ので、そのスロットは読み直すまで使わない。
/// </para>
/// </remarks>
public sealed partial class BackendParityGenerator
{
    /// <summary>列を置く種の割合（2 回に 1 回）</summary>
    private const int ProfileTailRate = 2;

    /// <summary>列の手の数の下限</summary>
    private const int MinProfileSteps = 4;

    /// <summary>列の手の数の上限</summary>
    private const int MaxProfileSteps = 8;

    /// <summary>新しいプロフィールのキーの始まり（種まきと決まった形のシナリオのキーと重ならない）</summary>
    private const int FirstProfileId = 600;

    private readonly Random _profileRandom;

    /// <summary>保存先のプロフィール（顧客 → プロフィールのキー）</summary>
    private readonly Dictionary<int, int> _profiles = new();

    private int _nextProfileId = FirstProfileId;

    /// <summary>1 対 1 の子の列を引く乱数の列の種（本流の列とほかの列と別にする）</summary>
    public static int ProfileSeed(int seed) => unchecked(seed * 6053 + 8221);

    /// <summary>種の半分で、列の最後の NOT NULL の手の前に 1 対 1 の子の手を 4〜8 回置く</summary>
    private void AppendProfileTail()
    {
        if (_profileRandom.Next(ProfileTailRate) != 0)
        {
            return;
        }

        var steps = _profileRandom.Next(MinProfileSteps, MaxProfileSteps + 1);

        for (var i = 0; i < steps; i++)
        {
            _step++;
            ProfileHand();
        }
    }

    /// <summary>成り立つ 1 対 1 の子の手を 1 つ選んで足す（選べなければ何も足さない）</summary>
    private void ProfileHand()
    {
        var slots = CustomerSlotNames
            .Where(n =>
                _customerSlots.TryGetValue(n, out var s) && !s.Stale && s.Root != RowState.Removed
            )
            .Select(n => (Name: n, Slot: _customerSlots[n]))
            .ToList();
        var candidates = new List<(int Weight, Action Emit)>();
        var customers = _customers.Keys.Order().ToList();
        var insertable = customers.Where(CanTakeNewProfile).ToList();

        if (customers.Count > 0)
        {
            candidates.Add((2, () => LoadProfileSlot(customers)));
        }

        if (insertable.Count > 0)
        {
            candidates.Add((2, () => InsertProfile(insertable)));
        }

        foreach (var (name, slot) in slots)
        {
            if (slot.Profile is null && _profiles.TryGetValue(slot.Id, out var stored))
            {
                candidates.Add((3, () => AttachProfile(name, slot, stored)));
            }

            if (slot.Profile is null && CanTakeNewProfile(slot.Id))
            {
                candidates.Add((3, () => AttachNewProfile(name, slot)));
            }

            if (slot.Profile is { State: not RowState.Removed })
            {
                candidates.Add((3, () => EditProfile(name, slot)));
            }

            if (slot.Profile is { State: RowState.Unchanged or RowState.Updated })
            {
                candidates.Add((2, () => RemoveProfile(name, slot)));
            }

            if (ProfileSavable(slot) && Consistent([slot]))
            {
                candidates.Add((4, () => SaveProfileSlot(name, slot)));
            }
        }

        if (
            slots.Count == CustomerSlotNames.Length
            && slots.All(e => ProfileSavable(e.Slot))
            && Consistent([.. slots.Select(e => e.Slot)])
        )
        {
            candidates.Add((2, SaveManyProfileSlots));
        }

        if (candidates.Count == 0)
        {
            return;
        }

        var roll = _profileRandom.Next(candidates.Sum(c => c.Weight));

        foreach (var (weight, emit) in candidates)
        {
            if (roll < weight)
            {
                emit();

                return;
            }

            roll -= weight;
        }
    }

    /// <summary>
    /// 顧客に新しいプロフィールを置けるか（保存先に無く、どのスロットもその顧客のプロフィールを持たず、削除の印の根でない）
    /// </summary>
    private bool CanTakeNewProfile(int customer) =>
        !_profiles.ContainsKey(customer)
        && !_customerSlots.Values.Any(s => s.Id == customer && s.Profile is not null)
        && !RemovalPending(customer);

    /// <summary>
    /// 列の保存に載せてよいスロットか（根に削除の印が無く、Save フックの規則が当たる顧客を根にも紹介先にも持たない）
    /// </summary>
    private bool ProfileSavable(CustomerSlotModel slot) =>
        slot.Root != RowState.Removed
        && (
            HookCustomer() is not { } hooked
            || (slot.Id != hooked && !slot.Referrals.ContainsKey(hooked))
        );

    /// <summary>Save フックの規則が当たる顧客のキー（規則が無ければ null）</summary>
    private int? HookCustomer() =>
        _hookRule is { Target: var target }
            ? int.Parse(target[(target.IndexOf('/') + 1)..], CultureInfo.InvariantCulture)
            : null;

    /// <summary>顧客をスロットへ読み直す（プロフィールは読まない）</summary>
    private void LoadProfileSlot(IReadOnlyList<int> customers)
    {
        var name = CustomerSlotNames[_profileRandom.Next(CustomerSlotNames.Length)];
        var id = customers[_profileRandom.Next(customers.Count)];
        _customerSlots[name] = new CustomerSlotModel(id, _referrers[id], _codes[id]);
        _ops.Add(new LoadOp(name, "customers", id));
    }

    /// <summary>プロフィールの無い顧客へ、リポジトリで直接プロフィールを挿入する</summary>
    private void InsertProfile(IReadOnlyList<int> customers)
    {
        var customer = customers[_profileRandom.Next(customers.Count)];
        var id = _nextProfileId++;
        _ops.Add(new InsertOp(new CustomerProfileRow(id, customer, $"i{_step}", ProfileTier())));
        _profiles[customer] = id;
    }

    /// <summary>保存先のプロフィールを読み、スロットの根の 1 対 1 のナビゲーションへ置く（変更なし）</summary>
    private void AttachProfile(string name, CustomerSlotModel slot, int id)
    {
        slot.Profile = new HeldProfile(id, RowState.Unchanged);
        _ops.Add(new AttachProfileOp(name, id));
    }

    /// <summary>新しいプロフィール（外部キーは根のキー）をスロットの根へ置く</summary>
    private void AttachNewProfile(string name, CustomerSlotModel slot)
    {
        var id = _nextProfileId++;
        slot.Profile = new HeldProfile(id, RowState.Added);
        _ops.Add(
            new NewProfileOp(name, new CustomerProfileRow(id, slot.Id, $"a{_step}", ProfileTier()))
        );
    }

    /// <summary>スロットのプロフィールの列を書き換える（新しい行は新しい行のまま）</summary>
    private void EditProfile(string name, CustomerSlotModel slot)
    {
        var held = slot.Profile!;

        if (held.State != RowState.Added)
        {
            slot.Profile = held with { State = RowState.Updated };
        }

        _ops.Add(new EditProfileOp(name, $"e{_step}", ProfileTier()));
    }

    /// <summary>スロットの保存先のプロフィールに削除の印を付ける</summary>
    private void RemoveProfile(string name, CustomerSlotModel slot)
    {
        var held = slot.Profile!;
        slot.Profile = held with { State = RowState.Removed };
        _ops.Add(new MarkRemovedOp(name, $"customer_profiles/{held.Id}"));
    }

    /// <summary>スロットのグラフを単数のグラフ保存で書く（並行性の扱いはこの列の乱数で選ぶ）</summary>
    private void SaveProfileSlot(string name, CustomerSlotModel slot)
    {
        var mode =
            _profileRandom.Next(2) == 0
                ? ConcurrencyMode.Optimistic
                : ConcurrencyMode.ForceOverwrite;
        _ops.Add(new SaveOp(name, new(Mode: mode)) { Shape = CustomerShape([slot]) });
        ApplyCustomerSave(name, slot);
    }

    /// <summary>2 つのスロットのグラフを複数形のグラフ保存で書く</summary>
    private void SaveManyProfileSlots()
    {
        var slots = CustomerSlotNames.Select(n => _customerSlots[n]).ToList();
        _ops.Add(new SaveManyCustomersOp(CustomerSlotNames) { Shape = CustomerShape(slots) });

        foreach (var name in CustomerSlotNames)
        {
            ApplyCustomerSave(name, _customerSlots[name]);
        }
    }

    /// <summary>NULL 許容の列 tier の値（null・1・2）</summary>
    private int? ProfileTier() =>
        _profileRandom.Next(3) switch
        {
            0 => null,
            var tier => tier,
        };

    /// <summary>スロットのプロフィールが保存先の行と食い違わないか（新しい行は保存先に無く、ほかは保存先と同じキー）</summary>
    private bool ProfileConsistent(CustomerSlotModel slot) =>
        slot.Profile switch
        {
            null => true,
            { State: RowState.Added } => !_profiles.ContainsKey(slot.Id),
            var held => _profiles.TryGetValue(slot.Id, out var stored) && stored == held.Id,
        };

    /// <summary>グラフ保存が成功した後のプロフィールのモデル（根の削除の前に当てる）</summary>
    private void ApplyProfileSave(string name, CustomerSlotModel slot)
    {
        if (slot.Profile is not { } held)
        {
            return;
        }

        switch (held.State)
        {
            case RowState.Added:
                _profiles[slot.Id] = held.Id;
                slot.Profile = held with { State = RowState.Unchanged };
                break;
            case RowState.Updated:
                slot.Profile = held with { State = RowState.Unchanged };
                MarkStaleHoldingProfile(slot.Id, except: name);
                break;
            case RowState.Removed:
                // 削除したプロフィールはナビゲーションに削除の印で残るので、自分のスロットも読み直すまで使わない
                _profiles.Remove(slot.Id);
                MarkStaleHoldingProfile(slot.Id, except: null);
                break;
        }
    }

    /// <summary>その顧客のプロフィールを持つスロットを、読み直すまで使わない</summary>
    private void MarkStaleHoldingProfile(int customer, string? except)
    {
        foreach (var (name, slot) in _customerSlots)
        {
            if (name != except && slot.Id == customer && slot.Profile is not null)
            {
                slot.Stale = true;
            }
        }
    }

    /// <summary>スロットが根の 1 対 1 のナビゲーションに持つプロフィール</summary>
    private sealed record HeldProfile(int Id, RowState State);
}
