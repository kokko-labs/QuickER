using System.IO;
using AwesomeAssertions;
using QuickER.Platform;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Platform.OsBoundary.AtomicFailure;
using static QuickER.Tests.Platform.OsBoundary.AtomicOutcome;
using static QuickER.Tests.Platform.OsBoundary.AtomicTarget;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>
/// 原子的な書き込みの表：差し替えが途中で失敗し、保存先が消えた形と残った形（差し替えの手を引数で渡して OS の失敗を起こす）
/// </summary>
/// <remarks>
/// 前の内容か新しい内容のどちらかは必ずディスクに残る。保存先が消えたまま失敗したら、書き切った一時ファイルを残して
/// 場所を知らせる（流す側 <see cref="AtomicFileRunner"/> が残りの数も確かめる）。
/// </remarks>
internal static partial class AtomicFileRows
{
    private static string LostTargetPath(AtomicObservation o) =>
        Path.Combine(o.Folder, "diagram.json");

    private static IEnumerable<ScenarioRow<AtomicCase>> LostTargetRows()
    {
        var failures = new (string Slug, Func<Exception> Create)[]
        {
            ("io", () => new IOException("replace")),
            ("access", () => new UnauthorizedAccessException("replace")),
        };

        foreach (var (slug, create) in failures)
        {
            yield return LostTargetRow(
                $"atomic-write-replace-loses-target-{slug}-failure-keeps-new-contents",
                "差し替えが保存先を消して失敗し続けたら、新しい内容を一時ファイルに残し、その場所を例外の文で知らせる",
                ExistingFile,
                ReplaceLosesTarget,
                Failed,
                (_, path) =>
                {
                    File.Delete(path);
                    throw create();
                },
                o =>
                {
                    File.Exists(LostTargetPath(o)).Should().BeFalse("前提：保存先は消えた");
                    var kept = o.FindTemporaryLeftovers().Should().ContainSingle().Subject;
                    File.ReadAllText(kept).Should().Be("new");
                    var thrown = o.ShouldHaveThrown<IOException>().Which;
                    thrown.Message.Should().Contain(kept).And.Contain(LostTargetPath(o));
                    thrown.InnerException.Should().BeOfType(create().GetType());
                }
            );

            yield return LostTargetRow(
                $"atomic-write-replace-{slug}-failure-without-target-throws-it-as-is",
                "始めから保存先が無ければ、差し替えの失敗をそのまま伝えて一時ファイルを消す",
                NoFile,
                ReplaceFails,
                Failed,
                (_, _) => throw create(),
                o =>
                {
                    o.Thrown.Should().BeOfType(create().GetType());
                    o.Thrown!.Message.Should().Be("replace");
                }
            );
        }

        yield return LostTargetRow(
            "atomic-write-replace-failure-with-target-left-throws-it-as-is",
            "保存先が残っていれば、差し替えの失敗をそのまま伝え、前の内容を残して一時ファイルを消す",
            ExistingFile,
            ReplaceFails,
            Failed,
            (_, _) => throw new IOException("replace"),
            o =>
            {
                o.ShouldHaveThrown<IOException>().Which.Message.Should().Be("replace");
                File.ReadAllText(LostTargetPath(o)).Should().Be("old");
            }
        );

        yield return LostTargetRow(
            "atomic-write-replace-loses-target-once-then-succeeds",
            "差し替えが保存先を消して 1 回だけ失敗しても、次の試行で新しい内容を置く",
            ExistingFile,
            ReplaceLosesTarget,
            Written,
            (temporary, path) =>
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    throw new IOException("replace");
                }

                File.Move(temporary, path);
            },
            o => File.ReadAllText(LostTargetPath(o)).Should().Be("new")
        );
    }

    private static ScenarioRow<AtomicCase> LostTargetRow(
        string id,
        string description,
        AtomicTarget target,
        AtomicFailure failure,
        AtomicOutcome outcome,
        Action<string, string> replaceOnce,
        Action<AtomicObservation> expect
    ) =>
        Row(
            id,
            description,
            AtomicOp.Write,
            target,
            failure,
            outcome,
            o =>
            {
                if (target == ExistingFile)
                {
                    File.WriteAllText(LostTargetPath(o), "old");
                }
            },
            o =>
            {
                AtomicFile.Write(LostTargetPath(o), stream => stream.Write("new"u8), replaceOnce);
                return null;
            },
            expect
        );
}
