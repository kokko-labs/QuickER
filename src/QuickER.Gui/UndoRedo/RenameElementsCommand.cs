using QuickER.Resources;
using QuickER.Services;

namespace QuickER.UndoRedo;

/// <summary>テーブル名・カラム名の一括の置換を単一の Undo 単位として扱う複合コマンド</summary>
/// <remarks>
/// <para>
/// 名前は重複の検査を通さない設定口（<see cref="ViewModels.EntityViewModel.ApplyTableName"/>・
/// <see cref="ViewModels.ColumnViewModel.ApplyName"/>）で当てる。検査を通すと、<c>a1 → a2</c> と <c>a2 → a3</c> のような連鎖が
/// 途中の形で断られる。最後の形に重複が無いことは、一覧（<see cref="ViewModels.ReplaceNamesDialogViewModel"/>）が先に確かめる。
/// </para>
/// <para>
/// 改名の通知は、全部の名前を当てた後に 1 回だけ、条件へ当てる順（<see cref="NameReplacement.InConditionOrder"/>）で出す。
/// 元に戻すときは逆の順に逆の向きで出すので、名前付きクエリの条件もカラム名と一緒に戻る。
/// </para>
/// </remarks>
internal sealed class RenameElementsCommand : IUndoableCommand
{
    /// <summary>追跡を止めて処理を実行するラッパー</summary>
    private readonly Action<Action> _runWithoutTracking;

    /// <summary>改名を当てた後に呼ぶ通知先</summary>
    private readonly Action<IReadOnlyList<ElementRename>> _onRenamed;

    /// <summary>当てる改名（条件へ当てる順）</summary>
    private readonly IReadOnlyList<ElementRename> _renames;

    /// <summary>元に戻す改名（逆の順・逆の向き）</summary>
    private readonly IReadOnlyList<ElementRename> _reverted;

    /// <summary><see cref="RenameElementsCommand"/> を生成する</summary>
    /// <param name="renames">まとめて当てる改名</param>
    /// <param name="runWithoutTracking">追跡を止めて処理を実行するラッパー</param>
    /// <param name="onRenamed">改名を当てた後に呼ぶ通知先</param>
    public RenameElementsCommand(
        IReadOnlyList<ElementRename> renames,
        Action<Action> runWithoutTracking,
        Action<IReadOnlyList<ElementRename>> onRenamed
    )
    {
        _renames = NameReplacement.InConditionOrder(renames);
        _reverted = _renames
            .Reverse()
            .Select(rename => rename with { OldName = rename.NewName, NewName = rename.OldName })
            .ToList();
        _runWithoutTracking = runWithoutTracking;
        _onRenamed = onRenamed;
    }

    /// <inheritdoc />
    public string Description => string.Format(Strings.Undo_RenameElements, _renames.Count);

    /// <inheritdoc />
    public void Execute() => Apply(_renames);

    /// <inheritdoc />
    public void Undo() => Apply(_reverted);

    /// <summary>名前を全部当ててから、改名を 1 回だけ通知する</summary>
    private void Apply(IReadOnlyList<ElementRename> renames)
    {
        _runWithoutTracking(() =>
        {
            foreach (var rename in renames)
            {
                if (rename.Column is { } column)
                {
                    column.ApplyName(rename.NewName);
                }
                else
                {
                    rename.Entity.ApplyTableName(rename.NewName);
                }
            }
        });

        _onRenamed(renames);
    }
}
