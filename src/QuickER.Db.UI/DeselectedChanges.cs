using System.Collections.Generic;
using System.Linq;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.Db.UI;

/// <summary>同期のダイアログで利用者が外した変更の控え（差分を取り直しても、外した変更を外れたままにする）</summary>
/// <remarks>
/// <para>
/// 差分の項目は取り直しのたびに作り直されるので、項目のインスタンスでなく鍵で覚える。鍵は、変更の種類・表・列・制約の名前で作る
/// （足す制約の名前は、差分が図全体で解決した名前なので、同じ表に 2 つ出ない）。型や説明の中身は入れない（取り直しの間に中身だけが
/// 変わっても、同じ場所の同じ種類の変更なら外したままにする）。
/// </para>
/// <para>
/// 控えは外す向きにだけ当てる。既定で外れている変更（破壊的な変更・列の並べ替え）は、利用者が入れていても取り直しで外れる。
/// 初めから選ばなかった追加（<see cref="SchemaDiffItem.Holds"/>）は、全解除のときに <see cref="Add"/> で控える。外れたままの項目は選択が
/// 変わらないので、購読だけでは控えに入らず、理由が無くなったときに選ばれてしまう。
/// </para>
/// </remarks>
internal sealed class DeselectedChanges
{
    private readonly HashSet<string?> _keys = new(SchemaNames.Comparer);

    /// <summary>利用者が外した項目か</summary>
    public bool Contains(SchemaDiffItem item) => _keys.Contains(KeyOf(item));

    /// <summary>選択が既に外れている項目を、利用者が外したものとして控える</summary>
    public void Add(SchemaDiffItem item) => _keys.Add(KeyOf(item));

    /// <summary>差分の項目に、控えにある外した印を当て、以後の選択の変化を控える</summary>
    /// <remarks>呼ぶのは、項目の選択が既定のまま（<see cref="InitialSelection.Apply"/> の直後）のときに、項目ごとに 1 回だけ。</remarks>
    /// <param name="item">差分が作った直後の項目</param>
    public void Track(SchemaDiffItem item)
    {
        var key = KeyOf(item);

        if (_keys.Contains(key))
        {
            item.IsSelected = false;
        }

        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SchemaDiffItem.IsSelected))
            {
                return;
            }

            if (item.IsSelected)
            {
                _keys.Remove(key);
            }
            else
            {
                _keys.Add(key);
            }
        };
    }

    /// <summary>取り直しの前後で同じ変更かを決める鍵</summary>
    private static string KeyOf(SchemaDiffItem item) =>
        string.Join(
            '\n',
            [
                item.Kind.ToString(),
                item.TableName,
                item.ColumnName,
                item.ForeignKeyName,
                item.UniqueConstraintName,
            ]
        );
}
