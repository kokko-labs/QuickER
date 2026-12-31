using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider.Sync.State;

namespace QuickER.Provider.Sync.Restore;

/// <summary>同期が止まった後に外れたままの制約の一覧の持ち主（同期のダイアログ 1 つに 1 つ）</summary>
/// <remarks>
/// <para>
/// 使い方：実行器を呼ぶ直前に <see cref="Begin"/>、成功したと分かったら <see cref="Commit"/>、DB を読み直せたら <see cref="Observe"/>。
/// 読み直せなければ何も呼ばない。控えが残るので、後で読み直せたときの <see cref="Observe"/> が同じ答えを出す。
/// </para>
/// <para>
/// 答えは、同期の前に在った制約と読み直した DB の制約だけから決める。どの文で止まったか・なぜ断られたかは見ないので、断られる理由が
/// 増えても漏れない。計画から読むのは、無くてよい理由（選んだ削除）と、代わりとみなす定義（変えるつもりだった新しい定義）だけ。
/// </para>
/// <para>
/// 1 度見た後は、そのとき在った制約を次の出発点にする。前の出発点のままにすると、1 本の新しい制約を、見るたびに別の行の代わりに数える。
/// </para>
/// </remarks>
/// <param name="capabilities">同期先の方言の宣言</param>
public sealed class MissingConstraintTracker(SyncDialectCapabilities capabilities)
{
    private readonly SyncDialectCapabilities _capabilities =
        capabilities ?? throw new ArgumentNullException(nameof(capabilities));

    private List<MissingConstraint> _rows = [];
    private IReadOnlyList<SchemaConstraint> _known = [];
    private PlannedConstraintChanges? _running;
    private bool _committed;
    private List<SchemaAutoIncrementColumn> _expectedAutoIncrements = [];

    /// <summary>外れたままの制約（利用者が一覧から外したものを除く。前からの行が先）</summary>
    public IReadOnlyList<MissingConstraint> Missing => [.. _rows.Where(r => !r.IsDismissed)];

    /// <summary>最後に見た DB に在った制約（1 度も見ていなければ空）</summary>
    public IReadOnlyList<SchemaConstraint> Present => _known;

    /// <summary>止まった同期の前には在って、最後に見た DB では消えていた自動採番の指定（列が残っているものだけ）</summary>
    /// <remarks>
    /// 主キーか一意制約を外すために、同期の文が列から指定を取ることがある（MySQL）。図も戻す文も指定を持たないので、知らせるだけにする。
    /// </remarks>
    public IReadOnlyList<SchemaAutoIncrementColumn> LostAutoIncrements { get; private set; } = [];

    /// <summary>止まった同期の後に、DB をまだ読み直せていないか</summary>
    public bool IsUnchecked => _running is not null && !_committed;

    /// <summary>同期を流す直前に、DB の制約と計画を控える</summary>
    /// <param name="before">流す直前の取込の結果（計画を作ったもの）</param>
    /// <param name="plan">流す計画</param>
    public void Begin(SchemaImportResult before, SyncPlan plan)
    {
        ArgumentNullException.ThrowIfNull(before);

        Observe(before);
        _running = PlannedConstraintChanges.Of(plan, _known, _capabilities);
        _committed = false;
        _expectedAutoIncrements = [.. LostAutoIncrements, .. before.AutoIncrementColumns];

        foreach (var row in _rows)
        {
            row.Substitutes.AddRange(_running.ChosenAdds.Where(row.Constraint.HasSameRole));
        }
    }

    /// <summary>流した同期が成功したことを記録する（無くなった制約は、利用者の選んだとおりになったとみなす）</summary>
    public void Commit() => _committed = true;

    /// <summary>読み直した DB と比べて、一覧を作り直す</summary>
    /// <param name="after">読み直した取込の結果</param>
    /// <returns><see cref="Missing"/></returns>
    public IReadOnlyList<MissingConstraint> Observe(SchemaImportResult after)
    {
        ArgumentNullException.ThrowIfNull(after);

        var present = SchemaConstraints.Of(after, _capabilities);
        var columns = after
            .Entities.SelectMany(e => e.Columns.Select(c => ColumnId.Of(e.TableName, c.Name)))
            .ToHashSet();
        _rows = ConstraintMatching.FindMissing(
            _rows,
            _known,
            present,
            IsUnchecked ? _running : null,
            c => HasColumns(columns, c),
            _capabilities
        );
        ObserveAutoIncrements(after, columns);

        _known = present;
        _running = null;
        _committed = false;
        return Missing;
    }

    /// <summary>消えた自動採番の指定を作り直す（成功した同期が取った指定は、利用者の選んだとおりなので数えない）</summary>
    private void ObserveAutoIncrements(SchemaImportResult after, HashSet<ColumnId> columns)
    {
        var present = after
            .AutoIncrementColumns.Select(a => ColumnId.Of(a.TableName, a.ColumnName))
            .ToHashSet();
        LostAutoIncrements =
        [
            .. (IsUnchecked ? _expectedAutoIncrements : LostAutoIncrements).Where(a =>
                ColumnId.Of(a.TableName, a.ColumnName) is var column
                && columns.Contains(column)
                && !present.Contains(column)
            ),
        ];
        _expectedAutoIncrements = [];
    }

    /// <summary>行を一覧から外す（戻す対象にもしない）</summary>
    /// <remarks>
    /// 効くのは、その制約が無いままの間だけ。1 度でも在るのを見たら行ごと無くなるので、また無くなれば改めて一覧に出る。
    /// </remarks>
    /// <param name="row">外す行</param>
    public void Dismiss(MissingConstraint row)
    {
        ArgumentNullException.ThrowIfNull(row);

        row.IsDismissed = true;
    }

    private static bool HasColumns(HashSet<ColumnId> columns, SchemaConstraint constraint) =>
        constraint.Columns.All(c => columns.Contains(ColumnId.Of(constraint.Table, c)))
        && (
            constraint.ParentTable is not { } parent
            || constraint.ParentColumns.All(c => columns.Contains(ColumnId.Of(parent, c)))
        );
}
