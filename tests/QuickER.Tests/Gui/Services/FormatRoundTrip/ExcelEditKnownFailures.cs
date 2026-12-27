using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Gui.Services.FormatRoundTrip;

/// <summary>手を入れた定義書の総当たり（<see cref="ExcelEditGrid"/>）の既知の失敗</summary>
internal static class ExcelEditKnownFailures
{
    /// <summary>直す区切り</summary>
    private const string FixSlice = "round2-second-fixes";

    /// <summary>既知の失敗</summary>
    public static KnownFailureSet Set { get; } =
        new(
            EngineIds.FormatRoundTrip,
            [
                // 表の始まりを 4 行目に決めて読むので、前の行を消すと最初のデータが見出しの位置へ、足すと見出しがデータの位置へ来る
                Pending(
                    "S2EX3",
                    e =>
                        e
                            is {
                                Operation: ExcelEditOperation.DeleteRow
                                    or ExcelEditOperation.InsertRow,
                                Row: 2 or 3
                            }
                ),
                // 列を決まった位置で読むので、隣の列の値を別の項目として読む。ほかの列の手は、断られるか同じ図になる
                Pending(
                    "EFG-12（列を消すか足すと別の図になる）",
                    e =>
                        e.Operation
                            is ExcelEditOperation.DeleteColumn
                                or ExcelEditOperation.InsertColumn
                        && e
                            is { Sheet: ExcelEditSheet.Detail, Column: >= 3 and <= 6 }
                                or { Sheet: ExcelEditSheet.Summary, Column: >= 3 and <= 5 }
                                or { Sheet: ExcelEditSheet.Relationship, Column: 11 }
                ),
                // 見出しの行より上で 1 列だけを詰めるかずらすと、その列の値が隣の行の物として読まれる
                Pending(
                    "EFG-13（見出しの行から上のセルを上下にずらすと別の図になる）",
                    e =>
                        e
                            is {
                                Operation: ExcelEditOperation.DeleteCellUp
                                    or ExcelEditOperation.InsertCellDown,
                                Row: <= 3
                            }
                ),
            ]
        );

    /// <summary>項目ごとの、当たる組の集まり</summary>
    public static IReadOnlyDictionary<string, string> Spreads { get; } =
        new Dictionary<string, string>
        {
            ["S2EX3"] = "12 組 ad86aecc10116bbd",
            ["EFG-12（列を消すか足すと別の図になる）"] = "24 組 f69cc5970576f4f1",
            ["EFG-13（見出しの行から上のセルを上下にずらすと別の図になる）"] =
                "57 組 975db6d44a31ded0",
        };

    private static KnownEntry Pending(string finding, Func<ExcelEditCase, bool> matches) =>
        new(
            finding,
            KnownKind.Pending,
            FixSlice,
            null,
            ExcelEditGrid.Scope,
            KnownMatch.Predicate,
            Predicate: failure => matches(((ExcelEditProblem)failure.Source!).Case)
        );
}
