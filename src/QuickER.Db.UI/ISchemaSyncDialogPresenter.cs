using QuickER.Gui.Common;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Db.UI;

/// <summary>
/// スキーマ同期ダイアログの表示を抽象化するシーム（テスト容易性のためコマンドサービスから分離する）
/// </summary>
/// <remarks>
/// コマンドサービスから <c>SchemaSyncDialog</c> ウィンドウへの直接依存を切り離すための切断面。
/// 単体テストでは呼び出しを記録するフェイクへ置換する。
/// </remarks>
public interface ISchemaSyncDialogPresenter
{
    /// <summary>スキーマ同期ダイアログを表示する（方言・接続設定・目標スキーマを渡す）</summary>
    /// <param name="provider">同期先の DB プロバイダ</param>
    /// <param name="settings">同期先 DB の接続設定</param>
    /// <param name="tableSchema">図のスキーマの名前（<see cref="ErDiagram.TableSchema"/>。指定が無ければ <c>null</c>）</param>
    /// <param name="entities">同期の目標エンティティ</param>
    /// <param name="relationships">同期の目標リレーション</param>
    /// <param name="onDatabaseRead">同期が成功した後に読み直した、データベースにだけある物の一覧の渡し先（目標エンティティの Id で引く形）</param>
    void Show(
        IDatabaseProvider provider,
        DbConnectionSettings settings,
        string? tableSchema,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>> onDatabaseRead
    );
}

/// <summary>WPF の <see cref="SchemaSyncDialog"/> を用いた <see cref="ISchemaSyncDialogPresenter"/> の既定実装</summary>
public sealed class SchemaSyncDialogPresenter : ISchemaSyncDialogPresenter
{
    /// <inheritdoc />
    public void Show(
        IDatabaseProvider provider,
        DbConnectionSettings settings,
        string? tableSchema,
        IReadOnlyList<Entity> entities,
        IReadOnlyList<Relationship> relationships,
        Action<IReadOnlyDictionary<Guid, TableDatabaseObjects>> onDatabaseRead
    )
    {
        var viewModel = new SchemaSyncDialogViewModel(
            provider,
            settings,
            tableSchema,
            entities,
            relationships,
            onDatabaseRead
        );
        var dialog = new SchemaSyncDialog(viewModel) { Owner = DialogOwner.Resolve() };

        dialog.ShowDialog();
    }
}
