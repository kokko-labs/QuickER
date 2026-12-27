namespace QuickER.Tests.TestSupport.Guards;

/// <summary>規則の自己検査の表：OS との境界</summary>
internal static partial class SourceRuleProbes
{
    private static IEnumerable<SourceRuleProbe> Platform() =>
        [
            // 保存先の差し替えの、呼び出し・メソッドの参照を渡す形を拾う。宣言・コメント・文字列・名前の違うものは拾わない
            new SourceRuleProbe(
                "app-data-redirect-in-product-forms",
                "app-data-redirect-in-product",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using QuickER.Platform;

                        internal static class Probe
                        {
                            public static void Hits(string root)
                            {
                                AppDataPaths.RedirectLocalRootForTests(root);
                                Action<string> redirect = AppDataPaths.RedirectLocalRootForTests;
                            }

                            // RedirectLocalRootForTests is for tests only
                            internal static void RedirectLocalRootForTests(string root)
                            {
                                Console.WriteLine("RedirectLocalRootForTests" + AppDataPaths.LocalRoot);
                                RedirectLocalRoot(root);
                            }

                            private static void RedirectLocalRoot(string root) { }
                        }
                        """,
                        "RedirectLocalRootForTests",
                        "RedirectLocalRootForTests"
                    ),
                ]
            ),
            // フィクスチャの登録だけを拾う。ほかの型の登録・コメントは拾わない
            new SourceRuleProbe(
                "app-data-isolation-fixture-forms",
                "app-data-isolation-fixture",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using QuickER.Tests.TestSupport;

                        [assembly: AssemblyFixture(typeof(AppDataIsolationFixture))]
                        [assembly: AssemblyFixture(typeof(OtherFixture))]
                        // [assembly: AssemblyFixture(typeof(AppDataIsolationFixture))]

                        public sealed class OtherFixture;
                        """,
                        "AppDataIsolationFixture"
                    ),
                ]
            ),
            // 保存先になりうるフォルダの GetFolderPath と GetTempPath を拾い、表示フォルダ・別の型の同名でない呼び出しは拾わない
            new SourceRuleProbe(
                "app-data-path-lookups-forms",
                "app-data-path-lookups",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.IO;

                        internal static class Probe
                        {
                            public static void Hits()
                            {
                                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                                Path.GetTempPath();
                            }

                            public static void Misses()
                            {
                                Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                                Path.GetTempFileName();
                            }
                        }
                        """,
                        "GetFolderPath(LocalApplicationData)",
                        "GetFolderPath(ApplicationData)",
                        "GetFolderPath(UserProfile)",
                        "GetTempPath"
                    ),
                ]
            ),
            // ビルドの口の呼び出しを、受け取る変数の名前に依らず拾う。宣言・コメント・名前の違うものは拾わない
            new SourceRuleProbe(
                "mock-project-build-calls-forms",
                "mock-project-build-calls",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Threading.Tasks;

                        internal interface IBuildRunner
                        {
                            Task BuildAsync(string path);
                            Task RebuildAsync(string path);
                        }

                        internal static class Probe
                        {
                            public static async Task Run(IBuildRunner first, IBuildRunner second)
                            {
                                await first.BuildAsync("a.sln");
                                await second.BuildAsync("b.sln").ConfigureAwait(false);
                                // first.BuildAsync("c.sln")
                                await first.RebuildAsync("d.sln");
                            }
                        }
                        """,
                        "BuildAsync",
                        "BuildAsync"
                    ),
                ]
            ),
            // 構文の規則は、条件コンパイルの外れる分岐（基準の記号では無効なテキスト）の中の呼び出しも拾う
            new SourceRuleProbe(
                "app-data-path-lookups-inactive-branch",
                "app-data-path-lookups",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.IO;

                        internal static class Probe
                        {
                            public static string Root()
                            {
                        #if QUICKER_PROBE_BRANCH
                                return Path.GetTempPath();
                        #else
                                return "";
                        #endif
                            }
                        }
                        """,
                        "GetTempPath"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // シンボルで判定し、using static・別名・補間・局所変数の初期化子の形も拾う。拾わないのは、/ 区切りの相対パスどうし・
            // 文字の多重定義・区切りを含まない前方一致・受け手だけがフルパスのもの
            new SourceRuleProbe(
                "path-prefix-comparisons-forms",
                "path-prefix-comparisons",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.IO;
                        using static System.IO.Path;
                        using P = System.IO.Path;

                        internal static class Probe
                        {
                            public static void Hits(string path, string root)
                            {
                                path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                                var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
                                path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                                var full = Path.GetFullPath(root);
                                var withSeparator = full + "\\";
                                path.StartsWith(withSeparator);
                                path.StartsWith($"{root}{DirectorySeparatorChar}");
                                path.StartsWith(root + P.AltDirectorySeparatorChar);
                            }

                            public static void Misses(string path, string root, string relative)
                            {
                                relative.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
                                path.StartsWith('x');
                                path.StartsWith("interval ", StringComparison.Ordinal);
                                path.StartsWith(root);
                                Path.GetFullPath(path).StartsWith(@"\\", StringComparison.Ordinal);
                            }
                        }
                        """,
                        "string.StartsWith",
                        "string.StartsWith",
                        "string.StartsWith",
                        "string.StartsWith",
                        "string.StartsWith"
                    ),
                ]
            ),
            // シンボルで判定し、using static・別名・目的型の new・非定数の代入・P/Invoke も拾う。CreateProcess の戻り値の起動・
            // UseShellExecute = false・ExternalLauncher の入口・起動でない P/Invoke は拾わない。
            // プローブはソース生成器を通さないので、LibraryImport の部分メソッドの実装が無い（CS8795）ことだけは除く
            new SourceRuleProbe(
                "process-launches-forms",
                "process-launches",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.Diagnostics;
                        using System.Runtime.InteropServices;
                        using QuickER.Platform;
                        using static System.Diagnostics.Process;
                        using P = System.Diagnostics.Process;

                        internal static partial class Probe
                        {
                            public static void Hits(string path, bool shell, ProcessStartInfo info)
                            {
                                Process.Start(path);
                                Start(path, "arg");
                                P.Start(new ProcessStartInfo(path));
                                Process a = new();
                                var b = new P();
                                b.Start();
                                info.UseShellExecute = true;
                                info.UseShellExecute = shell;
                                _ = new ProcessStartInfo(path) { UseShellExecute = !false };
                            }

                            [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
                            private static extern IntPtr ShellExecuteW(IntPtr h, string op, string file, string args, string dir, int show);

                            [DllImport("kernel32.dll", EntryPoint = "CreateProcessW")]
                            private static extern bool Spawn(string app);

                            [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
                            private static partial uint WinExec(string command, uint show);

                            public static void Misses(string path, ProcessStartInfo info)
                            {
                                using var process = ExternalLauncher.CreateProcess(info);
                                process.Start();
                                info.UseShellExecute = false;
                                _ = new ProcessStartInfo(path) { UseShellExecute = false };
                                ExternalLauncher.OpenUrl(new Uri("https://example.com/"));
                            }

                            [DllImport("user32.dll")]
                            private static extern bool SetForegroundWindow(IntPtr hWnd);
                        }
                        """,
                        "Process.Start",
                        "Process.Start",
                        "Process.Start",
                        "new Process",
                        "new Process",
                        "Process.Start（CreateProcess の戻り値でない）",
                        "UseShellExecute = true",
                        "UseShellExecute = (定数でない)",
                        "UseShellExecute = true",
                        "P/Invoke ShellExecuteW",
                        "P/Invoke CreateProcessW",
                        "P/Invoke WinExec"
                    ),
                ]
            ) with
            {
                IgnoredDiagnostics = ["CS8795"],
            },
            // 許す側の判定：CreateProcess の戻り値で初期化した局所変数の起動だけを拾い、ほかの起動は拾わない
            new SourceRuleProbe(
                "process-launch-create-process-starts-forms",
                "process-launch-create-process-starts",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Diagnostics;
                        using QuickER.Platform;

                        internal static class Probe
                        {
                            public static void Run(ProcessStartInfo info)
                            {
                                using var process = ExternalLauncher.CreateProcess(info);
                                process.Start();
                                var other = new Process();
                                other.Start();
                            }
                        }
                        """,
                        "start"
                    ),
                ]
            ),
            // シンボルの規則は、条件コンパイルの外れる分岐の中も変種のコンパイルで読む
            new SourceRuleProbe(
                "process-launch-create-process-starts-inactive-branch",
                "process-launch-create-process-starts",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.Diagnostics;
                        using QuickER.Platform;

                        internal static class Probe
                        {
                            public static void Run(ProcessStartInfo info)
                            {
                        #if QUICKER_PROBE_BRANCH
                                using var process = ExternalLauncher.CreateProcess(info);
                                process.Start();
                        #endif
                            }
                        }
                        """,
                        "start"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // シンボルで判定し、構文の別の書き方（目的型の new・using static・別名・FileInfo・変数の FileMode・OpenHandle・削除・
            // ラムダの中）も同じ API として拾う。読み取り・ストリームへの書き込みはファイルの書き込みではないので拾わない
            new SourceRuleProbe(
                "raw-file-writes-forms",
                "raw-file-writes",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System;
                        using System.IO;
                        using QuickER.Platform;
                        using static System.IO.File;
                        using F = System.IO.File;

                        internal static class Probe
                        {
                            public static void Write(string path, string other, Stream stream)
                            {
                                FileStream a = new(path, FileMode.Create);
                                StreamWriter b = new(path);
                                new FileInfo(path).OpenWrite().Dispose();
                                new FileInfo(path).CreateText().Dispose();
                                WriteAllText(path, "x");
                                F.AppendAllText(path, "x");
                                var mode = FileMode.Open;
                                using var c = new FileStream(path, mode);
                                using var d = File.OpenHandle(path, FileMode.Create, FileAccess.Write);
                                File.Delete(path);
                                Directory.Delete(path, true);
                                new FileInfo(path).CopyTo(other);
                                AtomicFile.Write(path, s => File.WriteAllText(other, "x"));
                            }

                            public static void Read(string path, Stream stream)
                            {
                                using var a = new FileStream(path, FileMode.Open, FileAccess.Read);
                                using var b = File.OpenHandle(path);
                                using var c = new StreamWriter(stream);
                                using var d = File.Open(path, FileMode.Open, FileAccess.Read);
                                File.ReadAllText(path);
                                AtomicFile.Write(path, s => s.WriteByte(1));
                            }
                        }
                        """,
                        "new FileStream",
                        "new StreamWriter",
                        "FileInfo.OpenWrite",
                        "FileInfo.CreateText",
                        "File.WriteAllText",
                        "File.AppendAllText",
                        "new FileStream",
                        "File.OpenHandle",
                        "File.Delete",
                        "Directory.Delete",
                        "FileInfo.CopyTo",
                        "File.WriteAllText"
                    ),
                ]
            ),
            // シンボルの規則は、条件コンパイルの外れる分岐（#else の側）の中の書き込みも変種のコンパイルで読む
            new SourceRuleProbe(
                "raw-file-writes-inactive-branch",
                "raw-file-writes",
                [
                    new ProbeFile(
                        "Probe.cs",
                        """
                        using System.IO;

                        internal static class Probe
                        {
                            public static void Save(string path)
                            {
                        #if !QUICKER_PROBE_BRANCH
                                File.ReadAllText(path);
                        #else
                                File.WriteAllText(path, "x");
                        #endif
                            }
                        }
                        """,
                        "File.WriteAllText"
                    ),
                ]
            ) with
            {
                InactiveBranch = true,
            },
            // シンボルの規則のプロジェクトの集め方：フォルダごとに {フォルダ}.csproj の 1 プロジェクトだけを組み、同じフォルダの
            // ビルドの一時のプロジェクト（*_wpftmp.csproj）と obj の下の csproj をプロジェクトにしない（読むと同じ行を 2 回数える）
            new SourceRuleProbe(
                "raw-file-writes-build-leftover-project",
                "raw-file-writes",
                [
                    new ProbeFile("src/QuickER.Probe/QuickER.Probe.csproj", ProbeProjectFile),
                    new ProbeFile(
                        "src/QuickER.Probe/QuickER.Probe_x1y2z3ab_wpftmp.csproj",
                        ProbeProjectFile
                    ),
                    new ProbeFile("src/QuickER.Probe/obj/QuickER.Probe.csproj", ProbeProjectFile),
                    new ProbeFile(
                        "src/QuickER.Probe/Probe.cs",
                        """
                        using System.IO;

                        internal static class Probe
                        {
                            public static void Save(string path) => File.WriteAllText(path, "x");
                        }
                        """,
                        "File.WriteAllText"
                    ),
                    new ProbeFile("src/QuickER.Other/QuickER.Other.csproj", ProbeProjectFile),
                    new ProbeFile(
                        "src/QuickER.Other/Other.cs",
                        """
                        using System.IO;

                        internal static class Other
                        {
                            public static void Remove(string path) => File.Delete(path);
                        }
                        """,
                        "File.Delete"
                    ),
                ]
            ) with
            {
                ThroughProjectDiscovery = true,
            },
        ];

    /// <summary>プロジェクトの集め方を通す自己検査の行の csproj の本文</summary>
    private const string ProbeProjectFile = """<Project Sdk="Microsoft.NET.Sdk" />""";
}
