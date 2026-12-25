using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>原子的な書き込みの表の次元表・網羅しない組の一覧・台帳の行</summary>
/// <remarks>
/// 操作 × 保存先の形 × 失敗を数える。原理的に起こり得ない組（名前を分類する操作に保存先の状態の形など）は <c>isValid</c> で外す
/// （<see cref="TargetsOf"/>・<see cref="NaturalFailure"/>）。
/// </remarks>
internal static class AtomicFileDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "os-boundary-atomic-file";

    /// <summary>操作</summary>
    public const string Op = "Op";

    /// <summary>保存先・読む先・名前の形</summary>
    public const string Target = "Target";

    /// <summary>起こす失敗</summary>
    public const string Failure = "Failure";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.OsBoundary,
            [
                new Factor(
                    Op,
                    Enum.GetValues<AtomicOp>().Select(e => new Level(e.ToString())).ToList(),
                    "原子的な書き込みの操作"
                ),
                new Factor(
                    Target,
                    Enum.GetValues<AtomicTarget>().Select(e => new Level(e.ToString())).ToList(),
                    "保存先・読む先・名前の形"
                ),
                new Factor(
                    Failure,
                    Enum.GetValues<AtomicFailure>().Select(e => new Level(e.ToString())).ToList(),
                    "起こす失敗"
                ),
            ],
            isValid: IsValid
        );

    /// <summary>網羅しない組の一覧（領域の中の網羅すべき組をすべて行で流すので空）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.OsBoundary, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor =>
        new(
            EngineIds.OsBoundary,
            "AtomicFile",
            "原子的な書き込みの表（操作 × 保存先の形 × 失敗 → 結果。QuickER.Platform の AtomicFile）",
            Table,
            AtomicFileRows.Table.Count,
            [
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileDimensions.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Write.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Forms.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Read.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Names.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Metadata.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.Access.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileRows.LostTarget.cs",
                "tests/QuickER.Tests/Platform/OsBoundary/AtomicFileTableTests.cs",
            ],
            ["src/QuickER.Platform/AtomicFile.cs"]
        );

    /// <summary>1 行を流した後、操作・保存先の形・失敗を数える</summary>
    public static void Observe(CoverageCounter counter, AtomicCase row) =>
        counter.Observe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Op] = row.Op.ToString(),
                [Target] = row.Target.ToString(),
                [Failure] = row.Failure.ToString(),
            }
        );

    /// <summary>書く操作か</summary>
    private static bool IsWrite(AtomicOp op) =>
        op
            is AtomicOp.WriteAllText
                or AtomicOp.WriteAllBytes
                or AtomicOp.Write
                or AtomicOp.CreateText;

    /// <summary>
    /// 操作が受け取る保存先・名前の形。ファイルの状態（長さ・一時ファイルの同居など）は書く操作にだけ意味があり、
    /// 一時ファイルの形の分類は <c>IsTemporaryFileName</c> にだけ意味がある
    /// </summary>
    public static IReadOnlyCollection<AtomicTarget> TargetsOf(AtomicOp op) =>
        op switch
        {
            AtomicOp.WriteAllText
            or AtomicOp.WriteAllBytes
            or AtomicOp.Write
            or AtomicOp.CreateText =>
            [
                AtomicTarget.NoFile,
                AtomicTarget.ExistingFile,
                AtomicTarget.ExistingLarger,
                AtomicTarget.DirectoryAtPath,
                AtomicTarget.FixedTmpSibling,
                AtomicTarget.LockedFile,
                AtomicTarget.InheritedAclWithoutWriteDac,
                AtomicTarget.OwnAclWithoutWriteDac,
                AtomicTarget.EmptyAcl,
                AtomicTarget.ReadOnlyFile,
                AtomicTarget.MissingParentFolder,
                AtomicTarget.LongName,
                AtomicTarget.SurrogateAtCut,
            ],
            AtomicOp.TryReadAllText =>
            [
                AtomicTarget.NoFile,
                AtomicTarget.ExistingFile,
                AtomicTarget.DirectoryAtPath,
                AtomicTarget.LockedFile,
                AtomicTarget.MissingParentFolder,
                AtomicTarget.LongName,
            ],
            AtomicOp.TemporaryPathFor => [AtomicTarget.LongName, AtomicTarget.SurrogateAtCut],
            AtomicOp.IsTemporaryFileName =>
            [
                AtomicTarget.TemporaryFormName,
                AtomicTarget.NonTemporaryName,
            ],
            AtomicOp.MoveOverPreserving => [AtomicTarget.ExistingFile],
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
        };

    /// <summary>
    /// 保存先の形から必ず決まる失敗（無ければ <see cref="AtomicFailure.None"/>）。
    /// 保存先がディレクトリ・排他で掴まれている・読み取り専用・権限の変更ができず自分だけの ACL を持つ・誰にも許さない ACL を持つ・親フォルダが無い・置き換えない書き込みの先に既存のファイルがあれば、書く操作は必ず失敗する
    /// （親フォルダが無いと一時ファイルを作る段で失敗し、書き手のコールバックは呼ばれない＝<see cref="AtomicFailure.WriterThrows"/> は重ならない）
    /// </summary>
    public static AtomicFailure NaturalFailure(AtomicOp op, AtomicTarget target)
    {
        if (!IsWrite(op))
        {
            return AtomicFailure.None;
        }

        return target switch
        {
            AtomicTarget.DirectoryAtPath => AtomicFailure.TargetIsDirectory,
            AtomicTarget.LockedFile when op == AtomicOp.CreateText => AtomicFailure.CreateConflict,
            AtomicTarget.LockedFile => AtomicFailure.ReplaceFails,
            AtomicTarget.MissingParentFolder => AtomicFailure.ParentMissing,
            AtomicTarget.ExistingFile
            or AtomicTarget.ExistingLarger
            or AtomicTarget.InheritedAclWithoutWriteDac
            or AtomicTarget.OwnAclWithoutWriteDac
            or AtomicTarget.EmptyAcl
            or AtomicTarget.ReadOnlyFile when op == AtomicOp.CreateText =>
                AtomicFailure.CreateConflict,
            AtomicTarget.OwnAclWithoutWriteDac
            or AtomicTarget.EmptyAcl
            or AtomicTarget.ReadOnlyFile => AtomicFailure.ReplaceFails,
            _ => AtomicFailure.None,
        };
    }

    /// <summary>
    /// 原理的に起こり得ない組：操作が受け取らない保存先の形、保存先の形から決まる失敗と食い違う失敗、
    /// コールバックを持たない操作の書き込み中の失敗、属性・ACL を読み書きしない操作の属性・ACL の段の失敗
    /// </summary>
    /// <remarks>
    /// 次元表は因子の一部だけの割り当て（2 因子の組）も渡すので、足りない因子には「成り立つ水準がある」ことだけを見る
    /// （どの水準で補っても成り立たない組だけを外す）。
    /// </remarks>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        var ops = assignment.TryGetValue(Op, out var opName)
            ? [Enum.Parse<AtomicOp>(opName)]
            : Enum.GetValues<AtomicOp>();
        var targets = assignment.TryGetValue(Target, out var targetName)
            ? [Enum.Parse<AtomicTarget>(targetName)]
            : Enum.GetValues<AtomicTarget>();
        var failures = assignment.TryGetValue(Failure, out var failureName)
            ? [Enum.Parse<AtomicFailure>(failureName)]
            : Enum.GetValues<AtomicFailure>();

        return ops.Any(op =>
            targets.Any(target => failures.Any(failure => IsValidTriple(op, target, failure)))
        );
    }

    /// <summary>3 因子がそろった組が成り立つか</summary>
    private static bool IsValidTriple(AtomicOp op, AtomicTarget target, AtomicFailure failure)
    {
        if (!TargetsOf(op).Contains(target))
        {
            return false;
        }

        var natural = NaturalFailure(op, target);

        if (failure == natural)
        {
            return true;
        }

        // 属性・ACL の段の失敗は、それを読み書きする置き換え（MoveOverPreserving）だけが持つ
        if (failure is AtomicFailure.MetadataReadThrows or AtomicFailure.MetadataWriteThrows)
        {
            return op == AtomicOp.MoveOverPreserving;
        }

        // 差し替えの途中の失敗は、差し替えの手を引数で受ける Write で、保存先が無いか普通のファイルのときに起こす
        // （消えるのは、始めにあった保存先だけ）
        if (failure is AtomicFailure.ReplaceFails or AtomicFailure.ReplaceLosesTarget)
        {
            return op == AtomicOp.Write
                && (
                    target == AtomicTarget.ExistingFile
                    || target == AtomicTarget.NoFile && failure == AtomicFailure.ReplaceFails
                );
        }

        // 書き込み中の失敗は書き手のコールバックを持つ Write だけで、先がもともと成功する形のときだけ重ねられる
        return failure == AtomicFailure.WriterThrows
            && op == AtomicOp.Write
            && natural == AtomicFailure.None;
    }
}
