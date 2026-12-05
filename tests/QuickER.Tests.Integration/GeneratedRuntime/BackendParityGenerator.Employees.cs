using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 乱数の操作の列の社員の手（自己参照の 2 本の 1 対多＝<c>manager_id</c>・<c>mentor_id</c> の挿入・付け替え・グラフ保存）
/// </summary>
/// <remarks>
/// <para>
/// 社員のスロット（<see cref="EmployeeSlot"/>）のグラフは、社員の根と、根を指す外部キーで根の部下か指導の一覧に置いた社員だけを持つ。
/// 置いた社員のもう 1 本の外部キーと根の外部キーは、同じ保存の別の社員・同じ根を指してよい（製品の <c>GraphConsistency</c> が受ける
/// 外部キーだけの参照）。置いた関係の外部キーは根から外さない（外部キーとナビゲーションが食い違うグラフは作らない）。
/// </para>
/// <para>社員は消さない。社員を書くのはこのスロットの保存だけなので、スロットは古くならない。</para>
/// </remarks>
public sealed partial class BackendParityGenerator
{
    /// <summary>社員のスロット</summary>
    private const string EmployeeSlot = "E";

    private readonly Dictionary<int, EmployeeModel> _employees = new();
    private EmployeeSlotModel? _employeeSlot;

    /// <summary>
    /// 社員の種まき（社員 1・社員 1 を部下の上司に持つ社員 2・社員 1 を上司と指導の両方に持つ社員 3）とモデルの初期値
    /// </summary>
    private IEnumerable<ParityOp> SeedEmployeeData()
    {
        _employees[1] = new EmployeeModel(null, null);
        _employees[2] = new EmployeeModel(1, null);
        _employees[3] = new EmployeeModel(1, 1);

        yield return new SeedOp(new EmployeeRow(1, "E1"));
        yield return new SeedOp(new EmployeeRow(2, "E2", Manager: 1));
        yield return new SeedOp(new EmployeeRow(3, "E3", Manager: 1, Mentor: 1));
    }

    /// <summary>社員の手の候補を足す</summary>
    private void AddEmployeeCandidates(List<(int Weight, Action Emit)> candidates)
    {
        candidates.Add((2, InsertEmployee));
        candidates.Add((2, LoadEmployee));

        if (_employeeSlot is not null)
        {
            candidates.Add((4, AttachEmployee));
            candidates.Add((3, RetargetEmployee));
            candidates.Add((3, SaveEmployee));
            candidates.Add((2, LinkEmployees));
        }
    }

    private void InsertEmployee()
    {
        var id = Fresh(1, 12, _employees.ContainsKey);

        if (id is null)
        {
            return;
        }

        // 半分はスロットの根を上司か指導（か両方）に持たせる（根の一覧へ置ける社員を作る）
        var model =
            _employeeSlot is { } slot && _random.Next(2) == 0
                ? _random.Next(3) switch
                {
                    0 => new EmployeeModel(slot.Id, MaybeEmployee()),
                    1 => new EmployeeModel(MaybeEmployee(), slot.Id),
                    _ => new EmployeeModel(slot.Id, slot.Id),
                }
                : new EmployeeModel(MaybeEmployee(), MaybeEmployee());
        _employees[id.Value] = model;
        _ops.Add(new InsertOp(new EmployeeRow(id.Value, $"E{id}", model.Manager, model.Mentor)));
    }

    private void LoadEmployee()
    {
        var id = PickFrom([.. _employees.Keys]);
        _employeeSlot = new EmployeeSlotModel(id, _employees[id].Copy());
        _ops.Add(new LoadOp(EmployeeSlot, "employees", id));
    }

    /// <summary>根を部下の上司か指導に持つ社員を、その関係の一覧へ足す（両方で根を指す社員は、片方の一覧だけに置く）</summary>
    private void AttachEmployee()
    {
        var slot = _employeeSlot!;
        var candidates = _employees
            .Where(e =>
                e.Key != slot.Id
                && !slot.Children.ContainsKey(e.Key)
                && e.Value.RelationsTo(slot.Id).Count > 0
            )
            .Select(e => e.Key)
            .ToList();

        if (candidates.Count == 0)
        {
            return;
        }

        var id = PickFrom(candidates);
        var relation = PickFrom([.. _employees[id].RelationsTo(slot.Id)]);
        slot.Children[id] = new HeldEmployee(relation, _employees[id].Copy());
        _ops.Add(new AttachEmployeeOp(EmployeeSlot, id, relation));
    }

    /// <summary>
    /// 根か置いた社員の、置いた関係でない外部キーを付け替えるか外す（付け替え先は同じ保存の社員を多めに選ぶ。自分は指さない）
    /// </summary>
    private void RetargetEmployee() => RetargetEmployee(heldOnly: false);

    /// <param name="heldOnly">付け替え先を同じ保存の社員（自分でない）に限るか</param>
    private void RetargetEmployee(bool heldOnly)
    {
        var slot = _employeeSlot!;
        var rows = new List<int> { slot.Id };
        rows.AddRange(slot.Children.Keys);
        var row = PickFrom(rows);
        var values = row == slot.Id ? slot.Root : slot.Children[row].Values;
        var relations = Enum.GetValues<ParityEmployeeRelation>()
            .Where(r => row == slot.Id || r != slot.Children[row].Relation)
            .ToList();
        var relation = PickFrom(relations);
        var held = rows.Where(r => r != row).ToList();
        var stored = _employees.Keys.Where(e => e != row).ToList();
        int? target = heldOnly
            ? PickFrom(held)
            : _random.Next(4) switch
            {
                0 => null,
                1 or 2 when held.Count > 0 => PickFrom(held),
                _ => stored.Count == 0 ? null : PickFrom(stored),
            };

        values.Set(relation, target);
        _ops.Add(new EditEmployeeOp(EmployeeSlot, row, relation, target));

        if (row == slot.Id)
        {
            slot.RootUpdated = true;
        }
        else
        {
            slot.Children[row] = slot.Children[row] with { Updated = true };
        }
    }

    /// <summary>
    /// 根か置いた社員の外部キーを、同じ保存の別の社員か同じ根へ付け替えてグラフ保存する（置いた社員が無ければ先に 1 人置く）
    /// </summary>
    private void LinkEmployees()
    {
        var slot = _employeeSlot!;

        if (slot.Children.Count == 0)
        {
            AttachEmployee();

            if (slot.Children.Count == 0)
            {
                return;
            }
        }

        RetargetEmployee(heldOnly: true);
        SaveEmployee();
    }

    private void SaveEmployee()
    {
        var slot = _employeeSlot!;
        _ops.Add(
            new SaveOp(
                EmployeeSlot,
                new(Mode: Pick(ConcurrencyMode.Optimistic, ConcurrencyMode.ForceOverwrite))
            )
            {
                Shape = EmployeeShape(slot),
            }
        );

        // 社員を消す手は無く、外部キーはどれも在る社員を指すので、保存は必ず成功する
        if (slot.RootUpdated)
        {
            _employees[slot.Id] = slot.Root.Copy();
            slot.RootUpdated = false;
        }

        foreach (var (id, child) in slot.Children.ToList())
        {
            if (child.Updated)
            {
                _employees[id] = child.Values.Copy();
                slot.Children[id] = child with { Updated = false };
            }
        }
    }

    /// <summary>
    /// 社員のグラフの形：置いた社員のもう 1 本の外部キーが根を指す（<see cref="ParityGraphShape.EmployeeSameParentTwice"/>）か、
    /// 根と置いた社員の外部キーが、その行を置いた社員でない同じ保存の社員を指す（<see cref="ParityGraphShape.EmployeeOtherParent"/>）
    /// </summary>
    private static ParityGraphShape EmployeeShape(EmployeeSlotModel slot)
    {
        var held = slot.Children.Keys.Append(slot.Id).ToHashSet();
        var shape = ParityGraphShape.None;

        if (slot.Root.References().Any(held.Contains))
        {
            shape |= ParityGraphShape.EmployeeOtherParent;
        }

        foreach (var child in slot.Children.Values)
        {
            var other =
                child.Relation == ParityEmployeeRelation.Manager
                    ? child.Values.Mentor
                    : child.Values.Manager;

            if (other == slot.Id)
            {
                shape |= ParityGraphShape.EmployeeSameParentTwice;
            }
            else if (other is { } o && held.Contains(o))
            {
                shape |= ParityGraphShape.EmployeeOtherParent;
            }
        }

        return shape;
    }

    private int? MaybeEmployee() =>
        _random.Next(2) == 0 || _employees.Count == 0 ? null : PickFrom([.. _employees.Keys]);

    /// <summary>社員の自己参照の外部キーの値（モデル）</summary>
    private sealed class EmployeeModel(int? manager, int? mentor)
    {
        public int? Manager { get; private set; } = manager;

        public int? Mentor { get; private set; } = mentor;

        public EmployeeModel Copy() => new(Manager, Mentor);

        /// <summary>社員を指す外部キーの値（null を除く）</summary>
        public IEnumerable<int> References() =>
            new[] { Manager, Mentor }.Where(v => v is not null).Select(v => v!.Value);

        /// <summary>社員を指している関係</summary>
        public IReadOnlyList<ParityEmployeeRelation> RelationsTo(int employee)
        {
            var relations = new List<ParityEmployeeRelation>();

            if (Manager == employee)
            {
                relations.Add(ParityEmployeeRelation.Manager);
            }

            if (Mentor == employee)
            {
                relations.Add(ParityEmployeeRelation.Mentor);
            }

            return relations;
        }

        public void Set(ParityEmployeeRelation relation, int? employee)
        {
            if (relation == ParityEmployeeRelation.Manager)
            {
                Manager = employee;
            }
            else
            {
                Mentor = employee;
            }
        }
    }

    /// <summary>スロットが一覧に置いた社員（置いた関係・スロットの中の値・書き換えたか）</summary>
    private sealed record HeldEmployee(ParityEmployeeRelation Relation, EmployeeModel Values)
    {
        public bool Updated { get; init; }
    }

    /// <summary>社員のスロットが持っているグラフのモデル</summary>
    private sealed class EmployeeSlotModel(int id, EmployeeModel root)
    {
        public int Id { get; } = id;

        /// <summary>スロットの中の根の値</summary>
        public EmployeeModel Root { get; } = root;

        public bool RootUpdated { get; set; }

        public Dictionary<int, HeldEmployee> Children { get; } = new();
    }
}
