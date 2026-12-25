using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using QuickER.Platform;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.Platform.OsBoundary.AtomicFailure;
using static QuickER.Tests.Platform.OsBoundary.AtomicOp;
using static QuickER.Tests.Platform.OsBoundary.AtomicOutcome;
using static QuickER.Tests.Platform.OsBoundary.AtomicTarget;

namespace QuickER.Tests.Platform.OsBoundary;

/// <summary>
/// 原子的な書き込みの表：権限の変更（WRITE_DAC）ができない既存のファイルと、読み取り専用のファイルへの書き込み
/// </summary>
/// <remarks>
/// <para>
/// 権限が「変更」だけの共有フォルダを、一時フォルダの中の ACL で模す。ファイルの所有者は何もしなければ WRITE_DAC を持つので、
/// 所有者の権利（OWNER RIGHTS＝S-1-3-4）の規則で外す。フォルダ自体にはフル コントロールを残すので、片づけで消せる。
/// </para>
/// <para>
/// 素の上書きが通る場所では保存も通る。ただし、保存先が親から継いだものでない ACL を持つときは、移して置き換えると
/// その ACL を写せず権限が黙って広がるので、置き換えずに失敗する。
/// </para>
/// </remarks>
internal static partial class AtomicFileRows
{
    private const string AccessTargetName = "restricted.json";

    private static string AccessTarget(AtomicObservation o) =>
        Path.Combine(o.Folder, "share", AccessTargetName);

    private static IEnumerable<ScenarioRow<AtomicCase>> AccessRows()
    {
        var writes = new (AtomicOp Op, string Slug, Action<string> Write)[]
        {
            (WriteAllText, "write-all-text", path => AtomicFile.WriteAllText(path, "new")),
            (
                WriteAllBytes,
                "write-all-bytes",
                path => AtomicFile.WriteAllBytes(path, "new"u8.ToArray())
            ),
            (
                AtomicOp.Write,
                "write",
                path => AtomicFile.Write(path, stream => stream.Write("new"u8))
            ),
            (CreateText, "create-text", path => AtomicFile.CreateText(path, "new")),
        };
        var targets = new (AtomicTarget Target, string Slug, Action<string> Arrange)[]
        {
            (InheritedAclWithoutWriteDac, "inherited-acl", _ => { }),
            (OwnAclWithoutWriteDac, "own-rule", AddOwnRule),
            (OwnAclWithoutWriteDac, "protected-acl", ProtectAccess),
        };

        foreach (var (op, opSlug, write) in writes)
        {
            foreach (var (target, targetSlug, arrange) in targets)
            {
                var written = target == InheritedAclWithoutWriteDac && op != CreateText;

                yield return Row(
                    $"atomic-{opSlug}-without-write-dac-{targetSlug}",
                    written
                        ? "権限の変更ができないフォルダでも、親から継いだ ACL だけのファイルは置き換えられる"
                        : "権限の変更ができないフォルダで置き換えられないファイルは、元の内容と ACL のまま失敗する",
                    op,
                    target,
                    AtomicFileDimensions.NaturalFailure(op, target),
                    written ? Written : Failed,
                    o => ArrangeRestricted(o, arrange),
                    o =>
                    {
                        write(AccessTarget(o));
                        return null;
                    },
                    o => ShouldKeepAccess(o, written ? "new" : "old")
                );
            }

            yield return Row(
                $"atomic-{opSlug}-empty-acl-fails-and-keeps-it",
                "誰にも許さない ACL の保存先は、フォルダの権限で置き換えられても置き換えず、内容も ACL も変わらない",
                op,
                EmptyAcl,
                AtomicFileDimensions.NaturalFailure(op, EmptyAcl),
                Failed,
                o =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(AccessTarget(o))!);
                    File.WriteAllText(AccessTarget(o), "old");
                    var security = new FileSecurity();
                    security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                    new FileInfo(AccessTarget(o)).SetAccessControl(security);
                    o.AccessBefore = Sddl(AccessTarget(o));
                },
                o =>
                {
                    write(AccessTarget(o));
                    return null;
                },
                o =>
                {
                    ShouldBeIoFailure(o.Thrown!);
                    Sddl(AccessTarget(o)).Should().Be(o.AccessBefore, "権限が黙って変わらない");

                    // 所有者は規則が無くても ACL を変えられるので、読めるように戻してから内容を見る
                    ProtectAccess(AccessTarget(o));
                    File.ReadAllText(AccessTarget(o)).Should().Be("old");
                    ShouldLeaveOnlyTarget(o);
                }
            );

            yield return Row(
                $"atomic-{opSlug}-read-only-file-fails-and-keeps-it",
                "読み取り専用の保存先は、置き換えずに失敗し、内容も属性も変わらない",
                op,
                ReadOnlyFile,
                AtomicFileDimensions.NaturalFailure(op, ReadOnlyFile),
                Failed,
                o =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(AccessTarget(o))!);
                    File.WriteAllText(AccessTarget(o), "old");
                    File.SetAttributes(AccessTarget(o), FileAttributes.ReadOnly);
                },
                o =>
                {
                    try
                    {
                        write(AccessTarget(o));
                        return null;
                    }
                    finally
                    {
                        // 一時フォルダを消せるように、属性を読んでから外す
                        o.Value = File.GetAttributes(AccessTarget(o));
                        File.SetAttributes(AccessTarget(o), FileAttributes.Normal);
                    }
                },
                o =>
                {
                    ShouldBeIoFailure(o.Thrown!);
                    File.ReadAllText(AccessTarget(o)).Should().Be("old");
                    ((FileAttributes)o.Value!).Should().HaveFlag(FileAttributes.ReadOnly);
                    ShouldLeaveOnlyTarget(o);
                }
            );
        }

        yield return Row(
            "atomic-write-writer-throws-without-write-dac-inherited-acl",
            "権限の変更ができないフォルダで書き手が途中で投げても、元の内容のまま残る",
            AtomicOp.Write,
            InheritedAclWithoutWriteDac,
            WriterThrows,
            Failed,
            o => ArrangeRestricted(o, _ => { }),
            o =>
            {
                AtomicFile.Write(
                    AccessTarget(o),
                    stream =>
                    {
                        stream.Write("ne"u8);
                        throw new InvalidOperationException("writer");
                    }
                );
                return null;
            },
            o =>
            {
                o.ShouldHaveThrown<InvalidOperationException>();
                ShouldKeepAccess(o, "old");
            }
        );
    }

    /// <summary>権限が「変更」だけのフォルダに既存のファイルを置く（素の上書きは通り、権限の変更は断られることを確かめる）</summary>
    /// <param name="o">観測（一時フォルダと、前の ACL の置き場）</param>
    /// <param name="arrange">フォルダを絞る前に、ファイルの ACL を変える手</param>
    private static void ArrangeRestricted(AtomicObservation o, Action<string> arrange)
    {
        var path = AccessTarget(o);
        var folder = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "first");
        arrange(path);

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(
            new FileSystemAccessRule(
                CurrentUser,
                FileSystemRights.FullControl,
                AccessControlType.Allow
            )
        );

        foreach (var sid in ModifyOnly)
        {
            security.AddAccessRule(
                new FileSystemAccessRule(
                    sid,
                    FileSystemRights.Modify,
                    InheritanceFlags.ObjectInherit,
                    PropagationFlags.InheritOnly,
                    AccessControlType.Allow
                )
            );
        }

        folder.SetAccessControl(security);

        // 前提：素の上書きは通り、権限の変更だけが断られる
        File.WriteAllText(path, "old");
        var unchanged = AccessOf(path);
        // 読んだ ACL をそのまま渡すと .NET は変更なしとみなして書かないので、同じ内容を当て直して書かせる
        unchanged.SetSecurityDescriptorSddlForm(Sddl(path), AccessControlSections.Access);
        var changeAccess = () => new FileInfo(path).SetAccessControl(unchanged);
        changeAccess.Should().Throw<UnauthorizedAccessException>("WRITE_DAC を外したはず");
        o.AccessBefore = Sddl(path);
    }

    private static SecurityIdentifier CurrentUser => WindowsIdentity.GetCurrent().User!;

    /// <summary>「変更」だけを許す相手（自分と、所有者が黙って持つ WRITE_DAC を外すための所有者の権利）</summary>
    private static SecurityIdentifier[] ModifyOnly =>
        [CurrentUser, new SecurityIdentifier("S-1-3-4")];

    /// <summary>ファイルにだけ付けた規則（親からの継承は残る）</summary>
    private static void AddOwnRule(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        security.AddAccessRule(
            new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null),
                FileSystemRights.ReadData,
                AccessControlType.Deny
            )
        );
        new FileInfo(path).SetAccessControl(security);
    }

    /// <summary>親からの継承を切り、自分だけに絞る</summary>
    private static void ProtectAccess(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        foreach (var sid in ModifyOnly)
        {
            security.AddAccessRule(
                new FileSystemAccessRule(sid, FileSystemRights.Modify, AccessControlType.Allow)
            );
        }

        new FileInfo(path).SetAccessControl(security);
    }

    private static FileSecurity AccessOf(string path) =>
        new FileInfo(path).GetAccessControl(AccessControlSections.Access);

    private static string Sddl(string path) =>
        AccessOf(path).GetSecurityDescriptorSddlForm(AccessControlSections.Access);

    /// <summary>内容が期待どおりで、ACL が準備の後と同じで、ほかのファイルが残っていない</summary>
    private static void ShouldKeepAccess(AtomicObservation o, string contents)
    {
        File.ReadAllText(AccessTarget(o)).Should().Be(contents);
        Sddl(AccessTarget(o)).Should().Be(o.AccessBefore, "権限が黙って変わらない");
        ShouldLeaveOnlyTarget(o);
    }

    private static void ShouldLeaveOnlyTarget(AtomicObservation o) =>
        Directory
            .GetFiles(Path.GetDirectoryName(AccessTarget(o))!)
            .Should()
            .ContainSingle("一時ファイルを残さない");
}
