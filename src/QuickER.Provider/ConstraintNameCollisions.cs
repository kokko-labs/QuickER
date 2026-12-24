using System;
using QuickER.Model;

namespace QuickER.Provider;

/// <summary>2 つの制約の名前が DB で重なるかの判定（DDL の入口と同期の計画が共有する）</summary>
/// <remarks>
/// 同期は <see cref="SyncDialectCapabilities.ConstraintNamesCollide"/> から、DDL は <see cref="SqlNameDuplicates.ValidateConstraintNames"/> から呼ぶ。
/// 名前の範囲の判定を 2 つに写すと、DDL が断る図を同期が通すか、その逆になる。スキーマの比べ方だけは入口で違う（同期は接続先の既定のスキーマを
/// 宣言で知り、DDL は知らない）ので、呼ぶ側が決めて渡す。
/// </remarks>
public static class ConstraintNameCollisions
{
    /// <summary>2 つの制約の名前が重なるか（同じ名前で、名前の範囲も同じか）</summary>
    /// <param name="scope">方言の制約名の範囲</param>
    /// <param name="distinguishesCase">DB が制約名の大文字小文字を区別するか</param>
    /// <param name="inSameSchema">2 つの表名が同じスキーマの表か（名前が同じときだけ呼ぶ）</param>
    /// <param name="first">制約</param>
    /// <param name="second">もう一方の制約（<paramref name="first"/> とは別の制約）</param>
    /// <remarks>
    /// 範囲はどれもスキーマの中だけなので、2 つの表のスキーマが違えば重ならない。MySQL の主キーの名前はいつも PRIMARY で、渡された名前を
    /// DB が持たないので、どの制約とも重ならない。MySQL の同じ表の外部キーと一意制約は、外部キーが自分の名前の索引を作るときだけ重なる
    /// （<see cref="ConstraintNameUse.UsesExistingIndex"/>）。
    /// </remarks>
    public static bool Collide(
        ConstraintNameScope scope,
        bool distinguishesCase,
        Func<string, string, bool> inSameSchema,
        ConstraintNameUse first,
        ConstraintNameUse second
    )
    {
        if (
            !ConstraintNames.AreSame(first.Name, second.Name, distinguishesCase)
            || !inSameSchema(first.Table, second.Table)
        )
        {
            return false;
        }

        var sameTable = SchemaNames.AreSame(first.Table, second.Table);
        var bothForeignKeys =
            first.Kind == ConstraintNameKind.ForeignKey
            && second.Kind == ConstraintNameKind.ForeignKey;
        var anyForeignKey =
            first.Kind == ConstraintNameKind.ForeignKey
            || second.Kind == ConstraintNameKind.ForeignKey;
        var anyPrimaryKey =
            first.Kind == ConstraintNameKind.PrimaryKey
            || second.Kind == ConstraintNameKind.PrimaryKey;

        return scope switch
        {
            ConstraintNameScope.Schema => true,
            ConstraintNameScope.KeysInSchemaForeignKeysInTable => sameTable || !anyForeignKey,
            ConstraintNameScope.ForeignKeysInSchemaAnyInTable => !anyPrimaryKey
                && (
                    bothForeignKeys
                    || sameTable
                        && !(anyForeignKey && (first.UsesExistingIndex || second.UsesExistingIndex))
                ),
            _ => false,
        };
    }
}
