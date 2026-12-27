using System.IO;
using QuickER.Platform;

namespace QuickER.AI.Mock;

/// <summary>実行器を動かす前に、前の生成が書いてまだ確認していないものを洗い出した結果</summary>
/// <param name="Confirmation">利用者への確認（一覧が空なら出さない）</param>
/// <param name="OutsideBaseline">
/// 上の階層にある未確認のもの（<c>../</c> で始まる相対パス → 調べたときのハッシュ）。続けると、今回の記録の基準に加える
/// </param>
/// <param name="Paths">確認が要るものの相対パスの全部（一覧で 1 行にまとめたものも、1 件ずつ持つ）</param>
/// <remarks>
/// <para>
/// 出力フォルダの記録（<see cref="MockGenerationRecordStore"/>）で決める。確認の済んでいない記録があれば、その基準から増えたか
/// 変わったもの。記録が無いか読めないのに前の生成の跡があれば、フォルダにあるものの全部。確認の済んだ記録か、記録も跡も無い
/// フォルダなら、何も出さない。前の生成の終わり方では場合分けしない。
/// </para>
/// <para>
/// 出力フォルダが重なる（中・上を選んだ）未確認の記録も比べる。前の生成の出力フォルダの中を選んだときは、上の階層のうち、
/// 中で動くツールがさかのぼって読み得るもの（上の各フォルダの直下のファイルと、
/// <see cref="MockProjectBuildBoundary.IsReadFromBelow"/> に当たるフォルダ）だけを出す。
/// </para>
/// <para>
/// 出すかは、最終ビルドの前の変更検知と同じ判定（<see cref="MockProjectBuildBoundary.SafeExtensions"/>）で決める。
/// 今回の生成が必ず書き直すものは出さない。
/// </para>
/// </remarks>
internal sealed record MockGenerationStartReview(
    MockProjectConfirmation Confirmation,
    IReadOnlyDictionary<string, string> OutsideBaseline,
    IReadOnlySet<string> Paths
)
{
    /// <summary>1 行にまとめずに出す件数の上限（フォルダごと）</summary>
    internal const int FolderItemLimit = 20;

    /// <summary>上の階層を指す相対パスの先頭</summary>
    private const string Parent = "..";

    /// <summary>見つけた 1 件</summary>
    /// <param name="IsUnverifiable">リンクか、一覧を読めないフォルダか</param>
    /// <param name="IsBuildOutput">消せなかったビルド出力か</param>
    private readonly record struct Found(bool IsUnverifiable, bool IsBuildOutput);

    /// <summary>出力フォルダを調べる</summary>
    /// <param name="records">記録の置き場所</param>
    /// <param name="outputDirectory">出力フォルダ（無くてもよい）</param>
    /// <param name="projectName">今回のプロジェクト名</param>
    /// <param name="buildOutputs">消せずに残ったビルド出力（<see cref="MockProjectBuildBoundary.ClearBuildOutputs"/> の戻り値）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <exception cref="MockGenerationRecordException">記録の一覧を読めない</exception>
    internal static MockGenerationStartReview Inspect(
        MockGenerationRecordStore records,
        string outputDirectory,
        string projectName,
        IReadOnlyList<string> buildOutputs,
        CancellationToken cancellationToken
    )
    {
        var output = PathContainment.Normalize(outputDirectory);
        var own = records.Read(output, out var ownExists);
        var unconfirmed = records.ReadUnconfirmedOverlapping(output);
        var listsWholeFolder = own is null && (ownExists || HasTraces(output, projectName));

        var found = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        var outside = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (listsWholeFolder)
        {
            foreach (var entry in MockProjectBuildBoundary.EnumerateCompared(output, projectName))
            {
                found[entry.Relative] = new Found(entry.IsUnverifiable, IsBuildOutput: false);
            }
        }

        foreach (var record in unconfirmed)
        {
            var isOwn =
                PathContainment.IsSameOrUnder(record.OutputDirectory, output)
                && PathContainment.IsSameOrUnder(output, record.OutputDirectory);
            var changes = new MockProjectBuildBoundary.Snapshot(
                record.Baseline
            ).DetectUnexpectedChanges(
                record.OutputDirectory,
                record.ProjectName,
                cancellationToken
            );

            foreach (var change in changes)
            {
                if (
                    IsRunLog(change.Entry) || Relocate(change.Entry, record, output) is not { } path
                )
                {
                    continue;
                }

                if (IsOutside(path) && change.Hash is not null)
                {
                    outside[path] = change.Hash;
                }

                // この出力フォルダの生成で一度確かめたものは、ほかの記録が未確認のままでも聞き直さない
                if (
                    !isOwn
                    && change.Hash is not null
                    && own is not null
                    && own.Baseline.TryGetValue(path, out var known)
                    && known == change.Hash
                )
                {
                    continue;
                }

                found[path] = new Found(change.Entry.IsUnverifiable, IsBuildOutput: false);
            }
        }

        foreach (
            var path in found
                .Where(item => IsRewritten(item.Key, item.Value, projectName))
                .Select(item => item.Key)
                .ToList()
        )
        {
            found.Remove(path);
        }

        // 確認の済んだ生成の後に残ったビルド出力は、その生成のビルドが作ったものなので聞かない
        if (own is not { Confirmed: true } || unconfirmed.Count > 0)
        {
            foreach (var path in buildOutputs)
            {
                found[path] = new Found(IsUnverifiable: false, IsBuildOutput: true);
            }
        }

        return new MockGenerationStartReview(
            MockProjectConfirmation.Create(
                MockProjectConfirmationKind.BeforeStart,
                Fold(found, projectName, listsWholeFolder),
                listsWholeFolder
            ),
            outside,
            found.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase)
        );
    }

    /// <summary>前の生成の跡（プロジェクトのフォルダ・ソリューション・実行ログ）があるか</summary>
    private static bool HasTraces(string output, string projectName) =>
        Path.Exists(MockProjectScaffoldService.GetProjectDirectory(output, projectName))
        || Path.Exists(MockProjectScaffoldService.GetSolutionFilePath(output, projectName))
        || Path.Exists(Path.Combine(output, MockProjectAgentRunner.LogFileName));

    /// <summary>出力フォルダの直下の実行ログか</summary>
    private static bool IsRunLog(MockProjectBuildBoundary.Entry entry) =>
        !entry.IsUnverifiable
        && entry.Relative.Equals(
            MockProjectAgentRunner.LogFileName,
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>今回の生成が必ず書き直すものか</summary>
    private static bool IsRewritten(string path, Found found, string projectName) =>
        MockProjectScaffoldService.IsInRewrittenFolder(path, projectName)
        || (
            !found.IsUnverifiable
            && (
                MockProjectScaffoldService.IsRewrittenFile(path, projectName)
                || path.Equals(
                    MockProjectAgentRunner.LogFileName,
                    StringComparison.OrdinalIgnoreCase
                )
            )
        );

    /// <summary>上の階層を指す相対パスか</summary>
    private static bool IsOutside(string path) =>
        path == Parent || path.StartsWith(Parent + "/", StringComparison.Ordinal);

    /// <summary>記録の出力フォルダからの相対パスを、今回の出力フォルダからの相対パスへ直す（今回の生成に関わらなければ null）</summary>
    private static string? Relocate(
        MockProjectBuildBoundary.Entry entry,
        MockGenerationRecord record,
        string output
    )
    {
        var realOutput = MockProjectFiles.ResolveRealPath(output) ?? output;
        var realRecorded =
            MockProjectFiles.ResolveRealPath(record.OutputDirectory) ?? record.OutputDirectory;
        var fullPath = PathContainment.Normalize(Path.Combine(realRecorded, entry.Relative));

        return
            PathContainment.IsSameOrUnder(fullPath, realOutput)
            || PathContainment.IsUnder(realOutput, fullPath)
            || IsReadFromBelow(entry, fullPath, realOutput)
            ? MockProjectBuildBoundary.ToRelative(realOutput, fullPath)
            : null;
    }

    /// <summary>上の階層にあって、出力フォルダの中で動くツールがさかのぼって読み得るものか</summary>
    /// <param name="entry">見つけた 1 件</param>
    /// <param name="fullPath">その実体のパス</param>
    /// <param name="output">出力フォルダの実体のパス</param>
    private static bool IsReadFromBelow(
        MockProjectBuildBoundary.Entry entry,
        string fullPath,
        string output
    )
    {
        // 両方を中に持つ、いちばん近い上のフォルダ
        var ancestor = Path.GetDirectoryName(output);

        while (ancestor is not null && !PathContainment.IsUnder(fullPath, ancestor))
        {
            ancestor = Path.GetDirectoryName(ancestor);
        }

        if (ancestor is null)
        {
            return false;
        }

        var segments = MockProjectBuildBoundary.ToRelative(ancestor, fullPath).Split('/');

        return MockProjectBuildBoundary.IsReadFromBelow(segments[0])
            || (segments.Length == 1 && !entry.IsUnverifiable);
    }

    /// <summary>件数の多いフォルダを 1 行にまとめて、一覧の行にする</summary>
    /// <remarks>
    /// <para>
    /// まとめるのは、出力フォルダの直下（プロジェクトを除く）・プロジェクトの直下・上の階層のフォルダで、中に出すものが
    /// <see cref="FolderItemLimit"/> 件を超えたとき。フォルダにあるもの全部を出すときは、プロジェクト以外の直下のフォルダを
    /// 件数に依らずまとめる（どれが前の生成の分かを見分けられず、1 件ずつ出しても判断の助けにならない）。
    /// </para>
    /// <para>
    /// 変わったものだけを出すときの git の設定はまとめない（git が自分で書くファイルは多く、1 行に入れると設定が埋もれる）。
    /// </para>
    /// </remarks>
    private static IEnumerable<MockProjectConfirmationItem> Fold(
        IReadOnlyDictionary<string, Found> found,
        string projectName,
        bool listsWholeFolder
    )
    {
        // 出力フォルダの直下のフォルダ（プロジェクトを除く）を、件数に依らずまとめるか
        bool AlwaysFolds(string folder) => listsWholeFolder && !folder.Contains('/');

        string? FoldingFolderOf(string path) =>
            FolderOf(path, projectName) is { } folder
            && (AlwaysFolds(folder) || !MockProjectBuildBoundary.IsGitSettings(path))
                ? folder
                : null;

        foreach (var group in found.GroupBy(item => FoldingFolderOf(item.Key)))
        {
            var items = group.ToList();

            if (
                group.Key is not { } folder
                || (items.Count <= FolderItemLimit && !AlwaysFolds(folder))
            )
            {
                foreach (var (path, value) in items)
                {
                    yield return MockProjectConfirmationItem.Create(
                        path,
                        value.IsUnverifiable,
                        value.IsBuildOutput
                    );
                }

                continue;
            }

            var containsUnverifiable = items.Any(item => item.Value.IsUnverifiable);
            var containsSettings = items.Any(item =>
                !item.Value.IsBuildOutput && MockProjectBuildBoundary.IsSettings(item.Key)
            );
            var isBuildOutput = items.Any(item => item.Value.IsBuildOutput);

            yield return new MockProjectConfirmationItem(
                folder,
                containsUnverifiable || isBuildOutput ? MockProjectConfirmationGroup.Unverifiable
                    : containsSettings ? MockProjectConfirmationGroup.Settings
                    : MockProjectConfirmationGroup.Folder,
                isBuildOutput,
                items.Count,
                containsSettings,
                containsUnverifiable
            );
        }
    }

    /// <summary>まとめる単位のフォルダ（まとめないものは null）</summary>
    private static string? FolderOf(string path, string projectName)
    {
        var segments = path.Split('/');

        if (IsOutside(path))
        {
            var depth = segments.TakeWhile(name => name == Parent).Count() + 1;
            return segments.Length > depth ? string.Join('/', segments.Take(depth)) : null;
        }

        var isInProject = segments[0].Equals(projectName, StringComparison.OrdinalIgnoreCase);

        return (isInProject, segments.Length) switch
        {
            (false, >= 2) => segments[0],
            (true, >= 3) => $"{segments[0]}/{segments[1]}",
            _ => null,
        };
    }
}
