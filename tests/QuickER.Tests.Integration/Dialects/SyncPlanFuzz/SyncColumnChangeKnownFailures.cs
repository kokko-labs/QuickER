using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.Dialects.SyncPlanFuzz;

/// <summary>列の変更の総当たりの既知の失敗（範囲は行の Id）</summary>
/// <remarks>
/// 当たる条件は、行の Id が項目の一覧に在り、違反の全部が項目に書いた形で、DB のエラーが項目の断片を含むこと（断片の無い項目は、
/// 同期がコミットしたこと）。違反が 1 つでも別の形なら新しい失敗として報告する。
/// </remarks>
internal static class SyncColumnChangeKnownFailures
{
    /// <summary>受け入れた差の理由</summary>
    private const string CatalogCannotReadMembers =
        "MySQL のカタログは、基本多言語面の外の文字を含む選択肢を ? で返す。同期は正しい選択肢を書くが、取り込み直した図と図の差分は残る";

    /// <summary>受け入れた差の理由（文字集合を書いた型）</summary>
    private const string ImportOmitsCharacterSet =
        "MySQL の取込は型に文字集合を書かず、照合順序の警告で知らせる。同期は図に書いた文字集合へ変えるが、取り込み直した図と図の差分は残る（docs の MODIFY COLUMN の節に書いた）";

    /// <summary>一覧</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.SyncPlan,
            [
                .. Entries(
                    "7b-oracle-xmltype-import",
                    "Oracle の取込の XMLTYPE の列",
                    [SyncColumnChangeRunner.DefaultPrefix],
                    null,
                    "oracle-nullability-xmltype"
                ),
                // 変更は入るが、主キーの索引が使えなくなり、索引を作り直すまで行を足せない（ORA-01502）
                .. Entries(
                    "7b-oracle-long-to-lob-index",
                    "Oracle の LONG を LOB へ変えた後の索引",
                    [SyncColumnChangeRunner.DefaultPrefix],
                    null,
                    "oracle-convert-long-clob",
                    "oracle-convert-long-raw-blob"
                ),
                // 取込は選択肢を ? で返すので、同期が正しく書いた列にも差分が残る
                .. Entries(
                    "7b-UB8",
                    null,
                    [
                        "selected item remains:",
                        "new difference after sync:",
                        "new import warning: ColumnDefinitionUnreadable|",
                    ],
                    null,
                    "mysql-widen-enum-emoji-spelled",
                    "mysql-add-enum-emoji"
                ),
                .. Entries(
                    "7b-UB4",
                    null,
                    ["selected item remains:", "new import warning: ColumnCollationLost|"],
                    null,
                    "mysql-widen-varchar-to-latin1",
                    "mysql-widen-varchar-to-latin1-question",
                    "mysql-widen-varchar-to-ascii"
                ),
            ]
        );

    /// <summary>結果を、照合に渡す失敗にする</summary>
    public static EngineFailure ToFailure(FuzzSeedOutcome outcome) =>
        new(
            outcome.ScenarioId!,
            outcome.Violations.FirstOrDefault() ?? "",
            outcome.Describe(),
            null,
            outcome
        );

    /// <summary>受け入れた差の、指摘ごとの理由</summary>
    private static string AcceptedReason(string finding) =>
        finding switch
        {
            "7b-UB8" => CatalogCannotReadMembers,
            "7b-UB4" => ImportOmitsCharacterSet,
            _ => throw new ArgumentOutOfRangeException(nameof(finding), finding, null),
        };

    /// <summary>行ごとに 1 項目を作る（表に無い Id は断る）</summary>
    /// <param name="finding">指摘の番号</param>
    /// <param name="fixedIn">一覧から外す区切り（受け入れた差なら null）</param>
    /// <param name="violations">違反の全部が、どれかで始まるか</param>
    /// <param name="error">DB のエラーの断片（コミットする行は null）</param>
    /// <param name="rowIds">行の Id</param>
    private static IEnumerable<KnownEntry> Entries(
        string finding,
        string? fixedIn,
        IReadOnlyList<string> violations,
        string? error,
        params string[] rowIds
    ) =>
        rowIds.Select(id => new KnownEntry(
            finding,
            fixedIn is null ? KnownKind.Accepted : KnownKind.Pending,
            fixedIn,
            fixedIn is null ? AcceptedReason(finding) : null,
            SyncColumnChangeRows.Table[id].Id,
            KnownMatch.Predicate,
            Predicate: failure =>
                failure.Source is FuzzSeedOutcome outcome
                && (
                    error is null
                        ? outcome.Committed
                        : outcome.Error?.Contains(error, StringComparison.Ordinal) == true
                )
                && outcome.Violations.All(violation =>
                    violations.Any(prefix => violation.StartsWith(prefix, StringComparison.Ordinal))
                )
        ));
}
