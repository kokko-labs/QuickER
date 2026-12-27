using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Dialects;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>取り直しの総当たりの既知の失敗（直す区切りのある製品の欠陥）</summary>
/// <remarks>
/// どの項目に当たるかは、組の因子と失われたものの種類だけから決める（製品のマージの関数を読まない）。当たった組の集まりは
/// <see cref="Spreads"/> で固定するので、条件に当たる組の中で直った組や新しく壊れた組があれば赤になる。
/// </remarks>
internal static class MergeOwnershipKnownFailures
{
    /// <summary>照合の範囲</summary>
    public const string Scope = "merge-ownership";

    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-second-fixes";

    /// <summary>DB が図と同じときの取り直しの既知の失敗の範囲（図の Id と方言）</summary>
    public static string SameDatabaseScope(string id, string dialect) => $"{id}|{dialect}";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                Pending("S2DF4", LosesActionDatabaseCannotHold),
                Pending(
                    "S2DF6",
                    loss => loss.Kind == MergeLossKind.Line && LosesRelationshipId(loss.Case)
                ),
                Pending(
                    "S2DF7",
                    loss =>
                        loss
                            is {
                                Kind: MergeLossKind.Line,
                                Case:
                                {
                                    Neighbour: MergeNeighbour.NewOne or MergeNeighbour.NewOnly,
                                    PairlessLines: 2
                                }
                            }
                ),
                Pending(
                    "S2DF8",
                    loss =>
                        loss.Kind == MergeLossKind.ValueOfReplacedLine
                        || loss.Case.Facet == MergeFacet.GraphSaveMarkOnForeignKey
                            && LosesRelationshipId(loss.Case)
                ),
                Pending(
                    "EFG-1（外部キーの名前）",
                    loss =>
                        loss.Case
                            is { Facet: MergeFacet.ForeignKeyName, Dialect: DialectNames.Sqlite }
                        && LosesRelationshipId(loss.Case)
                ),
                Pending(
                    "EFG-2（一意制約の名前）",
                    loss =>
                        loss.Case
                            is {
                                Facet: MergeFacet.UniqueName,
                                Dialect: DialectNames.Sqlite,
                                Neighbour: MergeNeighbour.Renamed
                                    or MergeNeighbour.ValueColumnRenamed
                                    or MergeNeighbour.TableRenamed
                            }
                ),
                Pending(
                    "EFG-3（1 対 1 の種類）",
                    loss => loss.Case.Facet == MergeFacet.OneToOne && LosesRelationshipId(loss.Case)
                ),
                Pending(
                    "EFG-4（クエリの Include）",
                    loss =>
                        loss.Case.Facet == MergeFacet.QueryInclude
                        && (
                            LosesRelationshipId(loss.Case)
                            || loss.Case.Neighbour == MergeNeighbour.Removed
                        )
                ),
                Pending(
                    "EFG-5（同期の対象にしない印）",
                    loss => loss.Case.Facet == MergeFacet.SyncMark && LosesTable(loss.Case)
                ),
                Pending(
                    "EFG-6（メモ）",
                    loss => loss.Case.Facet == MergeFacet.Memo && LosesTable(loss.Case)
                ),
                Pending(
                    "EFG-7（説明）",
                    loss =>
                        loss.Case is { Facet: MergeFacet.Description, Dialect: DialectNames.Sqlite }
                        && (LosesTable(loss.Case) || LosesValueColumn(loss.Case))
                ),
                Pending(
                    "EFG-8（論理の一意制約）",
                    loss =>
                        loss.Case.Facet == MergeFacet.LogicalUnique
                        && (LosesTable(loss.Case) || LosesValueColumn(loss.Case))
                ),
                Pending(
                    "EFG-9（配置）",
                    loss =>
                        loss.Case
                            is { Facet: MergeFacet.Ids, Neighbour: MergeNeighbour.TableRenamed }
                ),
            ]
        );

    /// <summary>項目ごとに当たる組の集まり（<c>KnownSpread</c> の形）</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["S2DF4"] = "132 組 e6b66988baad828f",
            ["S2DF6"] = "56 組 68a04d044d04941a",
            ["S2DF7"] = "20 組 2bf92d85622d74fc",
            ["S2DF8"] = "87 組 5e5500b8b165ef14",
            ["EFG-1（外部キーの名前）"] = "12 組 571a8f42374583c6",
            ["EFG-2（一意制約の名前）"] = "9 組 fb9d9953240253b2",
            ["EFG-3（1 対 1 の種類）"] = "57 組 59ce3db25579f4eb",
            ["EFG-4（クエリの Include）"] = "57 組 56742c49a6202a59",
            ["EFG-5（同期の対象にしない印）"] = "30 組 b3b0f60837107336",
            ["EFG-6（メモ）"] = "30 組 bf682bfc05113bd3",
            ["EFG-7（説明）"] = "12 組 a784182f9a48f652",
            ["EFG-8（論理の一意制約）"] = "60 組 1e6c2526e8fe6d72",
            ["EFG-9（配置）"] = "15 組 81fb2c09b1f0dcc0",
        };

    /// <summary>残らずに名指しされた組の集まり（面ごと）</summary>
    public static IReadOnlyDictionary<string, string> NamedSpreads { get; } =
        new Dictionary<string, string>
        {
            ["GraphSaveMarkOnPairless"] = "30 組 f62359147d3448b8",
            ["GraphSaveMarkOnLogical"] = "75 組 346935ae67290433",
            ["LogicalRelationship"] = "75 組 cf7125f6e87f4384",
            ["ManyToMany"] = "30 組 b7c5c6af98271002",
            ["PairlessLine"] = "30 組 e5a98a90327c9ad9",
            ["OneToOne"] = "60 組 9db50ae8e2852f29",
            ["Query"] = "75 組 b90393a460cb64a6",
            ["QueryInclude"] = "30 組 41d7fbe3e5e37dcb",
        };

    /// <summary>DB が図と同じときの取り直し（<see cref="FormatSameDatabase"/>）の一覧。違いの全文で当てる</summary>
    public static KnownFailureSet SameDatabase { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                LosesOnUpdate(
                    "csharp-unique-and-foreign-key-metadata",
                    "tenants->users#0",
                    "SetNull",
                    "Cascade"
                ),
                .. new[]
                {
                    "merge-csharp-carries-over-actions-and-constraint-name-when-code-specifies-nothing",
                    "merge-csharp-prefers-code-specified-fields-and-fills-only-unspecified",
                    "merge-csharp-keeps-code-values-when-all-fields-specified",
                    "merge-excel-same-relationship-adopts-current-id",
                }.Select(id => LosesOnUpdate(id, "customers->orders#0", "Cascade", "SetNull")),
                .. new[]
                {
                    "dbml-referential-actions",
                    "dbml-omissions-memo-and-named-query",
                }.Select(id => LosesOnUpdate(id, "Customer->Orders#0", "Cascade", "SetNull")),
            ]
        );

    /// <summary>DB が持てない参照アクションが、NO ACTION に変わる</summary>
    private static bool LosesActionDatabaseCannotHold(MergeLoss loss) =>
        loss.Case.Facet switch
        {
            MergeFacet.OnDeleteSetDefault or MergeFacet.OnUpdateSetDefault => loss.Case.Dialect
                is DialectNames.MySql
                    or DialectNames.Oracle,
            MergeFacet.OnUpdateCascade or MergeFacet.OnUpdateSetNull => loss.Case.Dialect
                == DialectNames.Oracle,
            _ => false,
        };

    /// <summary>前からの外部キーが Id を引き継がず、新しい外部キーに見える形</summary>
    private static bool LosesRelationshipId(MergeCase mergeCase) =>
        mergeCase.Neighbour
            is MergeNeighbour.Twin
                or MergeNeighbour.Renamed
                or MergeNeighbour.Repointed
                or MergeNeighbour.TableRenamed;

    /// <summary>表の名前が変わったか、表が消えた形</summary>
    private static bool LosesTable(MergeCase mergeCase) =>
        mergeCase.Neighbour is MergeNeighbour.TableRenamed or MergeNeighbour.TableDropped;

    /// <summary>値が載っている列の名前が変わったか、その列が消えた形</summary>
    private static bool LosesValueColumn(MergeCase mergeCase) =>
        mergeCase.Neighbour
            is MergeNeighbour.ValueColumnRenamed
                or MergeNeighbour.ValueColumnDropped;

    private static KnownEntry Pending(string finding, Func<MergeLoss, bool> matches) =>
        new(
            finding,
            KnownKind.Pending,
            FixSlice,
            null,
            Scope,
            KnownMatch.Predicate,
            Predicate: failure => matches((MergeLoss)failure.Source!)
        );

    /// <summary>S2DF4：Oracle の取り直しで ON UPDATE が NO ACTION に変わる図</summary>
    private static KnownEntry LosesOnUpdate(
        string id,
        string relationship,
        string onDelete,
        string onUpdate
    ) =>
        new(
            "S2DF4",
            KnownKind.Pending,
            FixSlice,
            null,
            SameDatabaseScope(id, DialectNames.Oracle),
            KnownMatch.ExactSignature,
            Signature: $"消えた: ReferentialAction {relationship} = del={onDelete} upd={onUpdate}\n"
                + $"増えた: ReferentialAction {relationship} = del={onDelete} upd=NoAction"
        );
}
