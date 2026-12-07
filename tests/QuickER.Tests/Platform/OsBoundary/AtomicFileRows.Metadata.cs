using System.IO;
using AwesomeAssertions;
using QuickER.Platform;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Platform.OsBoundary.AtomicFailure;
using static QuickER.Tests.Platform.OsBoundary.AtomicOp;
using static QuickER.Tests.Platform.OsBoundary.AtomicOutcome;
using static QuickER.Tests.Platform.OsBoundary.AtomicTarget;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>
/// 原子的な書き込みの表：<c>File.Replace</c> が使えないときの置き換え（QuickER.Platform の <c>AtomicFile.MoveOverPreservingMetadata</c>）
/// </summary>
/// <remarks>
/// <para>
/// 属性と ACL の読み書きの面を偽物へ差し替え、OS が投げうる失敗の型を読む段・写す段のそれぞれで起こす。
/// 外から来る失敗（I/O・権限・状態・未対応の OS、写す段の受け付けない値）は保存を止めず、内容は新しいものへ置き換わる。
/// 自分のコードの誤り（<see cref="NullReferenceException"/>）は受けずに投げる。
/// </para>
/// <para>
/// 移す一時ファイルは <c>.tmp</c> で終わらない名前にする（流す側の一時ファイルの残りの照合は書く操作の行にだけ掛かり、
/// この操作は一時ファイルの掃除を呼び出し側に任せるので、移したかは行の表明で確かめる）。
/// </para>
/// </remarks>
internal static partial class AtomicFileRows
{
    private const string MetadataTargetName = "replaced.json";

    private const string MetadataStagedName = "staged.bin";

    /// <summary>偽物の面が読ませる SDDL（形だけで、OS へは当てない）</summary>
    private const string FakeAccessSddl = "D:P(A;;FA;;;WD)";

    /// <summary>属性・ACL の読み書きのどこで投げるか</summary>
    private enum MetadataStage
    {
        /// <summary>属性を読む</summary>
        GetAttributes,

        /// <summary>ACL を読む</summary>
        ReadAccessSddl,

        /// <summary>属性を書く</summary>
        SetAttributes,

        /// <summary>ACL を当てる</summary>
        ApplyAccessSddl,
    }

    /// <summary>決めた段で決めた例外を投げ、書かれた値を覚える属性・ACL の面</summary>
    private sealed class FakeFileMetadata(MetadataStage? throwAt, Func<Exception>? exception)
        : IFileMetadataAccess
    {
        /// <summary>書かれた属性（書かれなければ null）</summary>
        public FileAttributes? WrittenAttributes { get; private set; }

        /// <summary>当てられた SDDL（当てられなければ null）</summary>
        public string? AppliedSddl { get; private set; }

        public FileAttributes GetAttributes(string path)
        {
            ThrowAt(MetadataStage.GetAttributes);
            return FileAttributes.Hidden | FileAttributes.ReadOnly;
        }

        public string? ReadAccessSddl(string path)
        {
            ThrowAt(MetadataStage.ReadAccessSddl);
            return FakeAccessSddl;
        }

        public void SetAttributes(string path, FileAttributes attributes)
        {
            ThrowAt(MetadataStage.SetAttributes);
            WrittenAttributes = attributes;
        }

        public void ApplyAccessSddl(string path, string accessSddl)
        {
            ThrowAt(MetadataStage.ApplyAccessSddl);
            AppliedSddl = accessSddl;
        }

        private void ThrowAt(MetadataStage stage)
        {
            if (throwAt == stage)
            {
                throw exception!();
            }
        }
    }

    /// <summary>保存先と移す一時ファイルを置く</summary>
    private static void ArrangeMetadataReplace(AtomicObservation o)
    {
        File.WriteAllText(Path.Combine(o.Folder, MetadataTargetName), "old");
        File.WriteAllText(Path.Combine(o.Folder, MetadataStagedName), "new");
    }

    /// <summary>偽物の面で置き換える（面は観測の戻り値に入れ、表明が読む）</summary>
    private static object? ActMetadataReplace(AtomicObservation o, FakeFileMetadata metadata)
    {
        o.Value = metadata;
        AtomicFile.MoveOverPreservingMetadata(
            Path.Combine(o.Folder, MetadataStagedName),
            Path.Combine(o.Folder, MetadataTargetName),
            metadata
        );
        return metadata;
    }

    /// <summary>内容が新しいものへ置き換わり、移した一時ファイルが残っていないことを確かめる</summary>
    private static void ShouldBeReplaced(AtomicObservation o)
    {
        File.ReadAllText(Path.Combine(o.Folder, MetadataTargetName)).Should().Be("new");
        File.Exists(Path.Combine(o.Folder, MetadataStagedName))
            .Should()
            .BeFalse("一時ファイルは保存先へ移る");
    }

    private static IEnumerable<ScenarioRow<AtomicCase>> MetadataRows()
    {
        yield return Row(
            "atomic-move-over-copies-attributes-and-acl",
            "置き換え: 保存先の属性（読み取り専用を除く）と ACL を移した先へ写す",
            MoveOverPreserving,
            ExistingFile,
            None,
            Written,
            ArrangeMetadataReplace,
            o => ActMetadataReplace(o, new FakeFileMetadata(null, null)),
            o =>
            {
                ShouldBeReplaced(o);
                var metadata = (FakeFileMetadata)o.Value!;
                metadata.WrittenAttributes.Should().Be(FileAttributes.Hidden);
                metadata.AppliedSddl.Should().Be(FakeAccessSddl);
            }
        );

        // 読む段：OS が投げうる型のどれでも、写さずに保存を続ける（ACL の段で投げたら、読めた属性は写す）
        var readFailures = new (string Name, MetadataStage Stage, Func<Exception> Exception)[]
        {
            ("io", MetadataStage.GetAttributes, () => new IOException("read")),
            (
                "unauthorized",
                MetadataStage.GetAttributes,
                () => new UnauthorizedAccessException("read")
            ),
            ("not-supported", MetadataStage.GetAttributes, () => new NotSupportedException("read")),
            (
                "invalid-operation",
                MetadataStage.ReadAccessSddl,
                () => new InvalidOperationException("read")
            ),
            (
                "platform-not-supported",
                MetadataStage.ReadAccessSddl,
                () => new PlatformNotSupportedException("read")
            ),
        };

        foreach (var (name, stage, exception) in readFailures)
        {
            yield return Row(
                $"atomic-move-over-read-{name}-still-replaces",
                $"置き換え: 属性・ACL を読む段の {name} の失敗は写さずに保存を続ける",
                MoveOverPreserving,
                ExistingFile,
                MetadataReadThrows,
                Written,
                ArrangeMetadataReplace,
                o => ActMetadataReplace(o, new FakeFileMetadata(stage, exception)),
                o =>
                {
                    ShouldBeReplaced(o);
                    var metadata = (FakeFileMetadata)o.Value!;
                    metadata.AppliedSddl.Should().BeNull("読めなかった ACL は写さない");
                    metadata
                        .WrittenAttributes.Should()
                        .Be(stage == MetadataStage.ReadAccessSddl ? FileAttributes.Hidden : null);
                }
            );
        }

        yield return Row(
            "atomic-move-over-read-own-error-propagates",
            "置き換え: 読む段の自分のコードの誤り（NullReferenceException）は受けずに投げ、置き換えない",
            MoveOverPreserving,
            ExistingFile,
            MetadataReadThrows,
            Failed,
            ArrangeMetadataReplace,
            o =>
                ActMetadataReplace(
                    o,
                    new FakeFileMetadata(
                        MetadataStage.GetAttributes,
                        () => new NullReferenceException("read")
                    )
                ),
            o =>
            {
                o.ShouldHaveThrown<NullReferenceException>();
                File.ReadAllText(Path.Combine(o.Folder, MetadataTargetName)).Should().Be("old");
            }
        );

        // 写す段：内容は置き換わった後なので、OS が投げうる型のどれでも保存は成功する
        var writeFailures = new (string Name, MetadataStage Stage, Func<Exception> Exception)[]
        {
            ("io", MetadataStage.SetAttributes, () => new IOException("write")),
            (
                "unauthorized",
                MetadataStage.ApplyAccessSddl,
                () => new UnauthorizedAccessException("write")
            ),
            (
                "invalid-operation",
                MetadataStage.ApplyAccessSddl,
                () => new InvalidOperationException("write")
            ),
            (
                "not-supported",
                MetadataStage.SetAttributes,
                () => new PlatformNotSupportedException("write")
            ),
            ("argument", MetadataStage.ApplyAccessSddl, () => new ArgumentException("write")),
        };

        foreach (var (name, stage, exception) in writeFailures)
        {
            yield return Row(
                $"atomic-move-over-write-{name}-still-succeeds",
                $"置き換え: 属性・ACL を写す段の {name} の失敗でも保存は成功する",
                MoveOverPreserving,
                ExistingFile,
                MetadataWriteThrows,
                Written,
                ArrangeMetadataReplace,
                o => ActMetadataReplace(o, new FakeFileMetadata(stage, exception)),
                ShouldBeReplaced
            );
        }

        yield return Row(
            "atomic-move-over-write-own-error-propagates",
            "置き換え: 写す段の自分のコードの誤り（NullReferenceException）は受けずに投げる（内容は置き換わった後）",
            MoveOverPreserving,
            ExistingFile,
            MetadataWriteThrows,
            Failed,
            ArrangeMetadataReplace,
            o =>
                ActMetadataReplace(
                    o,
                    new FakeFileMetadata(
                        MetadataStage.SetAttributes,
                        () => new NullReferenceException("write")
                    )
                ),
            o =>
            {
                o.ShouldHaveThrown<NullReferenceException>();
                ShouldBeReplaced(o);
            }
        );
    }
}
