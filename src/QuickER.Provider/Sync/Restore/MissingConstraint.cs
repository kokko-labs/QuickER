using System.Collections.Generic;

namespace QuickER.Provider.Sync.Restore;

/// <summary>「同期の前にはあって、今は無い」制約 1 つ（<see cref="MissingConstraintTracker"/> が作る）</summary>
/// <remarks>同じ制約が無いままの間は、読み直しても同じインスタンスのまま残る。画面は参照で行を引ける。</remarks>
public sealed class MissingConstraint
{
    internal MissingConstraint(SchemaConstraint constraint, SchemaConstraint? newDefinition)
    {
        Constraint = constraint;
        NewDefinition = newDefinition;

        if (newDefinition is not null)
        {
            Substitutes.Add(newDefinition);
        }
    }

    /// <summary>無くなった制約（同期の前の定義。戻すときはこの定義で付ける）</summary>
    public SchemaConstraint Constraint { get; }

    /// <summary>止まった同期が変えるつもりだった新しい定義（変える途中でなければ <c>null</c>）</summary>
    public SchemaConstraint? NewDefinition { get; }

    /// <summary>
    /// これが新しく付いたら、もう無くなっていないとみなす定義（<see cref="NewDefinition"/> と、後の同期が選んだ同じ役目の追加）
    /// </summary>
    internal List<SchemaConstraint> Substitutes { get; } = [];

    /// <summary>利用者が一覧から外したか（無いままの間だけ効く）</summary>
    internal bool IsDismissed { get; set; }
}
