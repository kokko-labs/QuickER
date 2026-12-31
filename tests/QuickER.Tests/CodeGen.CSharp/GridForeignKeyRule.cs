using System;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>外部キーの参照先の行を消したときの規則（網の水準）</summary>
internal enum GridForeignKeyRule
{
    /// <summary>参照する行が残っていれば、削除を断る</summary>
    NoAction,

    /// <summary>参照する行も消す</summary>
    Cascade,

    /// <summary>参照する行の外部キーを NULL にする</summary>
    SetNull,
}

/// <summary>規則を DDL の句にする</summary>
internal static class GridForeignKeyRules
{
    /// <summary>規則を、外部キーの DDL に書く参照アクションへ直す</summary>
    public static string ActionOf(GridForeignKeyRule rule) =>
        rule switch
        {
            GridForeignKeyRule.NoAction => "ON DELETE NO ACTION",
            GridForeignKeyRule.Cascade => "ON DELETE CASCADE",
            GridForeignKeyRule.SetNull => "ON DELETE SET NULL",
            _ => throw new InvalidOperationException($"知らない規則 {rule}"),
        };
}
