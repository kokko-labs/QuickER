using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 社員の行（<paramref name="Manager"/>・<paramref name="Mentor"/>＝自己参照の 1 対多の親、<paramref name="Successor"/>＝一意な
/// 自己参照の 1 対 1 の親＝後継に指名した社員）
/// </summary>
public sealed record EmployeeRow(
    int Id,
    string Name,
    int? Manager = null,
    int? Mentor = null,
    int? Successor = null
) : ParityRow
{
    public override EntityBaseCore Build() =>
        new EmployeeEntity
        {
            Id = IdValue.Create(Id),
            EmployeeName = EmployeeNameValue.Create(Name),
            ManagerId = Manager is null ? null : IdValue.Create(Manager.Value),
            MentorId = Mentor is null ? null : IdValue.Create(Mentor.Value),
            SuccessorId = Successor is null ? null : IdValue.Create(Successor.Value),
        };
}

/// <summary>自己参照の 1 対 1（後継）のグラフ保存の形</summary>
public enum SelfReferenceSave
{
    /// <summary>主（<c>Principal</c>）と既存の社員（<c>Dependent</c>）を読み、社員の後継を主にして主の 1 対 1 のナビゲーションへ置き、主をグラフ保存する</summary>
    AttachExisting,

    /// <summary>主（<c>Principal</c>）を読み、後継を主にした新しい社員（<c>Dependent</c>・Added）を主の 1 対 1 のナビゲーションへ置き、主をグラフ保存する</summary>
    AttachNew,

    /// <summary>社員（<c>Dependent</c>）を読み、後継を外して（null）その社員をグラフ保存する</summary>
    Detach,
}

/// <summary>
/// 自己参照の表 <c>employees</c> の手。名前付きクエリの Include（子の一覧と 1 対 1 の子）と、1 対 1 の後継のグラフ保存を、
/// リモート面のリポジトリで流す（5 つの実装先で流れる）
/// </summary>
/// <remarks>
/// <para>
/// 1 対 1 の主の側のナビゲーション <c>EmployeeBySuccessor</c> は、自分を後継に指名した社員（その社員の <c>successor_id</c> が自分の
/// 主キー）を指す。EF Core の Fluent 構成が向きを取り違えると、Include は逆の行（自分が後継に指名した社員）を読み、グラフ保存は
/// 主の側の外部キーを書き換える。
/// </para>
/// <para>読んだ行はスロットに置かない（比べるのは戻り値と保存先の状態）。</para>
/// </remarks>
public static class SelfReferenceOps
{
    /// <summary>名前付きクエリ <c>ListWithReportsAndPredecessor</c> を Id の下限で呼ぶ手</summary>
    public static ParityOp Include(int minId) => new SelfReferenceIncludeOp(minId);

    /// <summary>1 対 1 の後継のグラフ保存の手</summary>
    public static ParityOp Save(SelfReferenceSave kind, int principal, int dependent) =>
        new SelfReferenceSaveOp(kind, principal, dependent);
}

/// <summary>
/// 名前付きクエリ <c>ListWithReportsAndPredecessor</c>（部下の一覧＝<c>manager_id</c> の 1 対多と、前任＝<c>successor_id</c> の 1 対 1 を
/// 一緒に取る）をリモート面で呼ぶ。行ごとに社員の列・部下のキー（キーの順）・前任のキー（読まなければ <c>none</c>）を書く
/// </summary>
/// <param name="MinId">Id の下限</param>
public sealed record SelfReferenceIncludeOp(int MinId) : ParityOp
{
    public override string Name => "SelfReferenceInclude";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var rows = await backend
            .Remote<IEmployeeRemoteRepository>()
            .ListWithReportsAndPredecessorAsync(MinId, ct);

        return "rows=["
            + string.Join(
                " | ",
                rows.Select(employee =>
                    $"{ParityFormat.Employee(employee)} "
                    + $"reports=[{string.Join(",", employee.EmployeesByManager.Select(e => e.Id.Value).Order())}] "
                    + $"predecessor={(employee.EmployeeBySuccessor is { } predecessor ? predecessor.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none")}"
                )
            )
            + "]";
    }
}

/// <summary>1 対 1 の後継のグラフ保存（<see cref="SelfReferenceSave"/>）。戻り値は保存した行の数</summary>
/// <param name="Kind">形</param>
/// <param name="Principal">主の社員（後継に指名される側）の Id</param>
/// <param name="Dependent">後継を持つ社員の Id</param>
public sealed record SelfReferenceSaveOp(SelfReferenceSave Kind, int Principal, int Dependent)
    : ParityOp
{
    public override string Name => $"SelfReferenceSave:{Kind}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        EmployeeEntity root;

        switch (Kind)
        {
            case SelfReferenceSave.AttachExisting:
            {
                root = await LoadAsync(repository, Principal, ct);
                var dependent = await LoadAsync(repository, Dependent, ct);
                dependent.SuccessorId = IdValue.Create(Principal);
                dependent.MarkUpdated();
                root.EmployeeBySuccessor = dependent;
                break;
            }

            case SelfReferenceSave.AttachNew:
            {
                root = await LoadAsync(repository, Principal, ct);
                var dependent = (EmployeeEntity)
                    new EmployeeRow(Dependent, $"E{Dependent}", Successor: Principal).Build();
                dependent.MarkAdded();
                root.EmployeeBySuccessor = dependent;
                break;
            }

            case SelfReferenceSave.Detach:
                root = await LoadAsync(repository, Dependent, ct);
                root.SuccessorId = null;
                root.MarkUpdated();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null);
        }

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = await repository.SaveAsync(
            root,
            cascadeSave: true,
            cascadeDelete: true,
            insertWhenUpdateMissing: false,
            ConcurrencyMode.Optimistic,
            ct
        );

        return $"rows={saved}";
    }

    private static async Task<EmployeeEntity> LoadAsync(
        IEmployeeRemoteRepository repository,
        int id,
        CancellationToken ct
    ) =>
        await repository.GetByIdAsync(IdValue.Create(id), ct)
        ?? throw new InvalidOperationException($"employees/{id} is missing.");
}

/// <summary>社員から社員への自己参照の 1 対多のコレクション（外部キーごと）</summary>
public enum ParityEmployeeRelation
{
    /// <summary>manager_id（部下の一覧 <c>EmployeesByManager</c>）</summary>
    Manager,

    /// <summary>mentor_id（指導する社員の一覧 <c>EmployeesByMentor</c>）</summary>
    Mentor,
}

/// <summary>社員をリモート面で 1 行読み、スロットの根（社員）のその関係のコレクションへ足す</summary>
public sealed record AttachEmployeeOp(string Slot, int EmployeeId, ParityEmployeeRelation Relation)
    : ParityOp
{
    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var employee = await backend
            .Remote<IEmployeeRemoteRepository>()
            .GetByIdAsync(IdValue.Create(EmployeeId), ct);

        if (employee is null)
        {
            return "null";
        }

        var root = (EmployeeEntity)Root(backend, Slot);
        (
            Relation == ParityEmployeeRelation.Manager
                ? root.EmployeesByManager
                : root.EmployeesByMentor
        ).Add(employee);

        return "attached";
    }
}

/// <summary>スロットのグラフの社員の部下か指導の外部キーを付け替え（null で外す）、Updated にする</summary>
public sealed record EditEmployeeOp(
    string Slot,
    int EmployeeId,
    ParityEmployeeRelation Relation,
    int? Target
) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var employee = (EmployeeEntity)Find(backend, Slot, $"employees/{EmployeeId}");
        var id = Target is { } target ? IdValue.Create(target) : null;

        if (Relation == ParityEmployeeRelation.Manager)
        {
            employee.ManagerId = id;
        }
        else
        {
            employee.MentorId = id;
        }

        if (employee.RowState != RowState.Added)
        {
            employee.MarkUpdated();
        }

        return Task.FromResult("edited");
    }
}
