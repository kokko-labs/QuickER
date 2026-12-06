using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 一意性の照会（<c>CheckUniquenessAsync</c>）を、エンティティを要求の本文で送るリモートを含む 5 つの実装先で流すシナリオ
/// </summary>
/// <remarks>
/// <para>
/// 単一列の一意制約（顧客の name・code）と複合の一意制約（拠点の (country, site)）の違反・違反の並び・自分の行を数えないことを、
/// 実装先をまたいで同じ戻り値で比べる。
/// </para>
/// <para>
/// リモートのクライアントが本文を説明書と違う鍵（匿名型の <c>entity</c>）で送ると、通信の照合（<c>OpenApiWireCheck</c>）が
/// Remote と RemoteEfCoreOnly でこのシナリオを赤にする。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>顧客の name・code の一意制約の違反の行</summary>
    private const string CustomerNameViolation = "UQ_customers_name:(Name)";
    private const string CustomerCodeViolation = "UQ_customers_code:(Code)";

    /// <summary>拠点の (country, site) の一意制約の違反の行</summary>
    private const string DepotPlaceViolation = "UQ_depots_place:(DepotCountry,DepotSite)";

    /// <summary>違反の並びの戻り値</summary>
    private static string Violations(params string[] violations) =>
        $"violations=[{string.Join(" | ", violations)}]";

    private static IEnumerable<ParityScenario> UniquenessCheckScenarios()
    {
        // 保存していない顧客は、name・code が既存の行と同じなら違反（並びは図の一意制約の順）。保存した顧客は自分の行を数えない。
        // 複合の拠点は全部の列が一致する行とだけ違反になる
        yield return new(
            "uniqueness-check-over-remote-body",
            [
                new SeedOp(new CustomerRow(1, "A")),
                new SeedOp(new CustomerRow(2, "B")),
                new SeedOp(new DepotRow(1, "JP", 10)),
                new SeedOp(new DepotRow(2, "US", 20)),
            ],
            [
                new CheckUniquenessOp(new CustomerRow(3, "A", Code: "K3")),
                ParityExpect.Outcome("customer-name-taken", Violations(CustomerNameViolation)),
                new CheckUniquenessOp(new CustomerRow(3, "C", Code: "K1")),
                ParityExpect.Outcome("customer-code-taken", Violations(CustomerCodeViolation)),
                new CheckUniquenessOp(new CustomerRow(3, "B", Code: "K1")),
                ParityExpect.Outcome(
                    "customer-name-and-code-taken",
                    Violations(CustomerNameViolation, CustomerCodeViolation)
                ),
                new CheckUniquenessOp(new CustomerRow(3, "Z", Code: "K9")),
                ParityExpect.Outcome("customer-unique", Violations()),
                new CheckUniquenessOp(new CustomerRow(1, "A"), Stored: true),
                ParityExpect.Outcome("stored-customer-own-row-not-counted", Violations()),
                new CheckUniquenessOp(new CustomerRow(9, "Z"), Stored: true),
                ParityExpect.Outcome("customer-missing", "missing"),
                new CheckUniquenessOp(new DepotRow(9, "JP", 10)),
                ParityExpect.Outcome("depot-place-taken", Violations(DepotPlaceViolation)),
                new CheckUniquenessOp(new DepotRow(9, "JP", 20)),
                ParityExpect.Outcome("depot-partial-match-not-taken", Violations()),
                ParityExpect.StateRows("uniqueness-check-changes-nothing", 4),
            ]
        );
    }
}
