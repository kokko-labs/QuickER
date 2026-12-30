using System.Collections.Generic;

namespace QuickER.Provider;

/// <summary>このまま流すと DB が必ず断る変更 1 つと、その理由と、一緒に選べば通る変更（<see cref="SyncPlanner.ExplainRefusedChanges"/>）</summary>
/// <param name="Item">断られる変更（利用者が選んだ項目）</param>
/// <param name="Reasons">断られる理由（計画の並び）</param>
/// <param name="PassesWith">一緒に選ぶと断られなくなる変更（この差分の変更では通せないか、確かめられなければ空。図が大きくて調べていなければ <c>null</c>）</param>
public sealed record StoppingChange(
    SchemaDiffItem Item,
    IReadOnlyList<RefusedChange> Reasons,
    IReadOnlyList<SchemaDiffItem>? PassesWith
);
