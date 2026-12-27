using System.IO;
using System.Runtime.ExceptionServices;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.Mock;
using QuickER.Provider.SqlServer;
using QuickER.Tests.AI.Mock.Agents;
using QuickER.Tests.AI.Mock.Runner;
using QuickER.Tests.AI.Mock.Scaffold;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.AI.Mock.BuildBoundary;

/// <summary>1 回の生成の終わらせ方（実行器の振る舞い）</summary>
internal enum RegenerationStop
{
    /// <summary>実行器が最後まで進む</summary>
    None,

    /// <summary>利用者が実行器の途中で中断する</summary>
    Canceled,

    /// <summary>実行器の途中で全体の時間切れになる</summary>
    TimedOut,

    /// <summary>実行器が例外を投げる</summary>
    AgentFailed,

    /// <summary>実行器の途中でアプリのプロセスが終わる（後始末が 1 つも流れない）</summary>
    ProcessKilled,
}

/// <summary>確認を出した時点</summary>
internal enum RegenerationMoment
{
    /// <summary>実行器を動かす前</summary>
    BeforeStart,

    /// <summary>実行器が終わった後の、最終ビルドの前</summary>
    BeforeBuild,
}

/// <summary>1 回の生成の指定</summary>
internal sealed record RegenerationStep
{
    /// <summary>実行器の実行中の副作用（UI のファイルのほかに書くもの）</summary>
    public Action? DuringRun { get; init; }

    /// <summary>実行器が UI のファイルを書くか（書かなければ成果物なし）</summary>
    public bool WritesUi { get; init; } = true;

    /// <summary>終わらせ方</summary>
    public RegenerationStop Stop { get; init; }

    /// <summary>確認の手段と答え</summary>
    public BoundaryConfirm Confirm { get; init; } = BoundaryConfirm.Approve;

    /// <summary>始める前の確認の画面を開いている間の副作用</summary>
    public Action? DuringStartConfirm { get; init; }

    /// <summary>最終ビルドが成功するか</summary>
    public bool BuildSucceeds { get; init; } = true;

    /// <summary>最終ビルドが時間切れになるか</summary>
    public bool BuildTimesOut { get; init; }

    /// <summary>出力フォルダ（null なら文脈の出力フォルダ）</summary>
    public string? Output { get; init; }

    /// <summary>プロジェクト名（null なら文脈のプロジェクト名）</summary>
    public string? ProjectName { get; init; }

    /// <summary>モックフォルダ（null なら共有のモックフォルダ）</summary>
    public string? MockFolder { get; init; }
}

/// <summary>確認 1 回</summary>
/// <param name="Moment">出した時点</param>
/// <param name="Paths">渡った一覧（出力フォルダからの相対パス・区切りは <c>/</c>・末尾の区切りなし）</param>
internal sealed record RegenerationAsk(RegenerationMoment Moment, IReadOnlyList<string> Paths);

/// <summary>1 回の生成の結果</summary>
/// <param name="Result">生成の結果</param>
/// <param name="Asks">出した確認（出した順）</param>
/// <param name="AgentStarts">実行器が動き出した回数</param>
/// <param name="BuildCalls">ビルドが呼ばれた回数（中間ビルドを含む）</param>
internal sealed record RegenerationRun(
    MockProjectGenerationResult Result,
    IReadOnlyList<RegenerationAsk> Asks,
    int AgentStarts,
    int BuildCalls
)
{
    /// <summary>ある時点の確認の一覧（出していなければ空）</summary>
    /// <param name="moment">時点</param>
    public IReadOnlyList<string> Listed(RegenerationMoment moment) =>
        Asks.Where(ask => ask.Moment == moment).SelectMany(ask => ask.Paths).ToList();
}

/// <summary>表の全部の組と行が共有するモックフォルダ（生成は読むだけなので、組ごとに作り直さない）</summary>
public sealed class MockRegenerationMock : IDisposable
{
    private readonly MockScaffoldContext _scaffold = new();

    /// <summary>画面 1 枚のモックフォルダを作る</summary>
    public MockRegenerationMock() => Folder = _scaffold.SeedMock("mock", "CustomerList.html");

    /// <summary>モックフォルダ</summary>
    public string Folder { get; }

    /// <summary>モックフォルダを消す</summary>
    public void Dispose() => _scaffold.Dispose();
}

/// <summary>同じ出力フォルダへ続けて生成する表の文脈（実のスキャフォールド・偽の実行器とビルド・記録の保存先）</summary>
/// <remarks>
/// <para>
/// 生成は <see cref="MockProjectGenerator"/> を実のスキャフォールドで流す。API キー方式は実の <see cref="ApiKeyMockProjectAgent"/> と
/// 偽のエンジンで流し（中間ビルドと、修正の後の再ビルドを通す）、ほかの 3 つは最終ビルドの境界の宣言を実の実行器のアダプタから引いた偽物で流す。
/// </para>
/// <para>
/// どの生成にも次を掛ける（<see cref="GenerateAsync"/>）。答えは製品の記録を読まず、<see cref="Plant"/> で置いたものから出す。
/// </para>
/// <list type="bullet">
/// <item><description>実行器が動き出す時点と、どのビルドの時点でも、承認されていない残りがフォルダに無い。</description></item>
/// <item><description>始める前の確認を断ったら、実行器もビルドも動かず、フォルダの中身が変わらない（ビルド出力を除く）。</description></item>
/// <item><description>利用者が置いたファイルは消えず、書き換わらない。</description></item>
/// <item><description>同じものを 1 回の生成で 2 度聞かない（中を確かめられないものとビルド出力の残りを除く）。</description></item>
/// </list>
/// </remarks>
internal sealed class MockRegenerationContext : IDisposable
{
    /// <summary>プロジェクト名</summary>
    public const string ProjectName = MockBuildBoundaryContext.ProjectName;

    private readonly MockScaffoldContext _scaffold = new();
    private readonly MockBuildBoundaryContext _files;
    private readonly MockAgentTarget _target;
    private readonly string _mockFolder;

    /// <summary>実行器が置いて、まだ承認されていないもの（絶対パス）</summary>
    private readonly HashSet<string> _unapproved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>利用者が置いたファイル（絶対パス → 今あるはずの内容）</summary>
    private readonly Dictionary<string, string> _ownFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>文脈を作る</summary>
    /// <param name="target">生成ターゲット</param>
    /// <param name="mock">共有のモックフォルダ</param>
    /// <param name="cancellationToken">テストの取り消し</param>
    public MockRegenerationContext(
        MockAgentTarget target,
        MockRegenerationMock mock,
        CancellationToken cancellationToken
    )
    {
        _target = target;
        _files = new MockBuildBoundaryContext(cancellationToken);
        _mockFolder = mock.Folder;
        RecordFolder = _scaffold.NewPath("records");
    }

    /// <summary>出力フォルダ</summary>
    public string Output => _files.Folder;

    /// <summary>生成の記録の保存先（まだ作っていないフォルダ）</summary>
    public string RecordFolder { get; set; }

    /// <summary>もう 1 つ一時フォルダを作る</summary>
    public string NewFolder() => _files.NewFolder();

    /// <summary>まだ作っていないパス</summary>
    /// <param name="name">名前</param>
    public string NewPath(string name) => _scaffold.NewPath(name);

    /// <summary>出力フォルダからの相対パスを絶対パスへ</summary>
    /// <param name="relative">相対パス（<c>/</c> 区切り）</param>
    public string FullPath(string relative) => _files.FullPath(relative);

    /// <summary>ファイル・フォルダを、削除の共有を許さないハンドルで開いたままにする</summary>
    /// <param name="relative">相対パス</param>
    public void Lock(string relative) => _files.Lock(FullPath(relative));

    /// <summary>一覧の読み取りを拒否したフォルダを、実行器が置いたものとして作る</summary>
    /// <param name="relative">相対パス</param>
    public void PlantUnlistableFolder(string relative)
    {
        Plant(relative + "/hidden.targets");
        _files.Deny(FullPath(relative));
    }

    /// <summary>利用者のファイルを置く</summary>
    /// <param name="relative">相対パス</param>
    /// <param name="content">内容</param>
    public void Own(string relative, string content = "{}")
    {
        var path = FullPath(relative);
        MockBuildBoundaryContext.Write(path, content);
        _ownFiles[path] = content;
    }

    /// <summary>モックフォルダの写しを、利用者のファイルとして置く</summary>
    /// <param name="relative">相対パス</param>
    /// <returns>置いたモックフォルダの絶対パス</returns>
    public string OwnMock(string relative)
    {
        foreach (var file in Directory.GetFiles(_mockFolder))
        {
            Own($"{relative}/{Path.GetFileName(file)}", File.ReadAllText(file));
        }

        return FullPath(relative);
    }

    /// <summary>実行器がファイルを書いたことにする（承認されるまで「残り」として見張る）</summary>
    /// <param name="relative">相対パス</param>
    /// <param name="hidden">隠し属性を付けるか</param>
    public void Plant(string relative, bool hidden = false)
    {
        // 中身はどのビルドにも読まれない空の要素（ビルドは偽物で、実際には何も読まない）
        const string content = "<Project/>";
        var path = FullPath(relative);

        if (hidden)
        {
            MockBuildBoundaryContext.WriteHidden(path);
        }
        else
        {
            MockBuildBoundaryContext.Write(path, content);
        }

        if (_ownFiles.ContainsKey(path))
        {
            _ownFiles[path] = content;
        }

        _unapproved.Add(path);
    }

    /// <summary>実行器がフォルダのリンクを作ったことにする</summary>
    /// <param name="relative">相対パス</param>
    public void PlantLink(string relative)
    {
        CreateLink(relative, NewFolder());
        _unapproved.Add(FullPath(relative));
    }

    /// <summary>フォルダのリンクを作る</summary>
    /// <param name="relative">相対パス</param>
    /// <param name="target">リンクの先</param>
    public void CreateLink(string relative, string target)
    {
        var path = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ReparsePointTestHelper.CreateJunction(path, target);
    }

    /// <summary>出力フォルダを別の場所へ移す（見張りと利用者のファイルのパスも移す）</summary>
    /// <param name="destination">移す先（まだ無いパス）</param>
    public void MoveOutput(string destination)
    {
        Directory.Move(Output, destination);

        string Moved(string path) => Path.Combine(destination, Path.GetRelativePath(Output, path));

        var unapproved = _unapproved.Select(Moved).ToList();
        _unapproved.Clear();
        _unapproved.UnionWith(unapproved);
        var ownFiles = _ownFiles.ToDictionary(own => Moved(own.Key), own => own.Value);
        _ownFiles.Clear();

        foreach (var (path, content) in ownFiles)
        {
            _ownFiles[path] = content;
        }
    }

    /// <summary>記録の保存先を空にする（記録を持たない版で作ったフォルダと同じ形）</summary>
    public void DropRecords()
    {
        if (Directory.Exists(RecordFolder))
        {
            Directory.Delete(RecordFolder, recursive: true);
        }
    }

    /// <summary>記録の中身を読めない形に書き換える</summary>
    public void CorruptRecords()
    {
        var records = Directory.Exists(RecordFolder)
            ? Directory.GetFiles(RecordFolder, "*", SearchOption.AllDirectories)
            : [];
        records.Should().NotBeEmpty("生成は記録を残す（書き換える相手が在る）");

        foreach (var record in records)
        {
            File.WriteAllText(record, "{ broken");
        }
    }

    /// <summary>1 回生成する。返す前に、全部の生成に掛かる照合を掛ける</summary>
    /// <param name="backend">実行器の接続方式</param>
    /// <param name="step">生成の指定（null なら UI のファイルだけを書いて成功し、確認は承認する）</param>
    public async Task<RegenerationRun> GenerateAsync(
        ErChatBackendKind backend,
        RegenerationStep? step = null
    )
    {
        step ??= new RegenerationStep();
        var output = step.Output ?? Output;
        var projectName = step.ProjectName ?? ProjectName;
        var asks = new List<RegenerationAsk>();
        var agentStarts = 0;

        // 中身を写すのは、断ることのある回だけ（書いたばかりのファイルを読み直すのは、表の中でいちばん時間がかかる）
        var before = step.Confirm == BoundaryConfirm.Approve ? null : Describe(output);
        Action restoreKilledState = () => { };
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(
            _files.CancellationToken
        );

        // 製品のランナーは実行器とビルドの例外を失敗の結果へ畳むので、照合の失敗を控えて、生成の後に投げ直す
        ExceptionDispatchInfo? hookFailure = null;

        Action Watched(Action hook) =>
            () =>
            {
                try
                {
                    hook();
                }
                catch (Exception ex)
                {
                    hookFailure ??= ExceptionDispatchInfo.Capture(ex);
                    throw;
                }
            };

        void OnAgentStarted()
        {
            agentStarts++;
            ShouldHaveNoUnapproved("実行器が動き出す時点");
        }

        void OnAgentRunning()
        {
            OnAgentStarted();
            step.DuringRun?.Invoke();

            if (step.WritesUi)
            {
                WriteUi(output, projectName);
            }

            if (step.Stop == RegenerationStop.ProcessKilled)
            {
                restoreKilledState = CaptureDiskState(output);
            }

            if (step.Stop is RegenerationStop.Canceled or RegenerationStop.ProcessKilled)
            {
                cancel.Cancel();
            }
        }

        var build = new FakeBuildRunner { BuildSuccess = step.BuildSucceeds };
        build.OnBuild = Watched(() =>
        {
            ShouldHaveNoUnapproved($"{build.BuildCallCount} 回目のビルドの時点");

            // API キー方式の中間ビルドは 1 回目を失敗にして、修正の後の再ビルドも通す
            build.BuildSuccess =
                backend == ErChatBackendKind.ApiKey
                    ? build.BuildCallCount != 1 && step.BuildSucceeds
                    : step.BuildSucceeds;
        });

        if (step.BuildTimesOut)
        {
            // 利用者の中断でない打ち切りは、最終ビルドの時間切れとして扱われる
            build.ThrowOnBuild = new OperationCanceledException();
        }

        var generator = new MockProjectGenerator(
            _scaffold.Service,
            build,
            new MockGenerationRecordStore(RecordFolder),
            kind =>
                CreateAgent(
                    kind,
                    step,
                    projectName,
                    Watched(OnAgentStarted),
                    Watched(OnAgentRunning),
                    build
                )
        );
        var confirm = CreateConfirm(step, output, asks, () => agentStarts);

        var result = await generator.GenerateAsync(
            MockScaffoldContext.Diagram(SqlServerProvider.ProviderName),
            step.MockFolder ?? _mockFolder,
            additionalInstructions: null,
            output,
            projectName,
            _target.Profile.Target,
            backend,
            model: string.Empty,
            modelProvider: string.Empty,
            onProgress: _ => { },
            confirm,
            cancel.Token
        );
        restoreKilledState();
        hookFailure?.Throw();

        var run = new RegenerationRun(result, asks, agentStarts, build.BuildCallCount);
        ShouldKeepInvariants(run, step, output, projectName, before);
        return run;
    }

    /// <summary>後始末（ハンドル・ACL を戻してから消す）</summary>
    public void Dispose()
    {
        _files.Dispose();
        _scaffold.Dispose();
    }

    /// <summary>接続方式ごとの実行器を作る</summary>
    private IMockProjectAgent CreateAgent(
        ErChatBackendKind backend,
        RegenerationStep step,
        string projectName,
        Action onAgentStarted,
        Action onAgentRunning,
        IBuildRunner build
    )
    {
        if (backend == ErChatBackendKind.ApiKey)
        {
            // 提出できるのは UI のファイルだけなので、ほかの副作用と終わらせ方は受けない
            if (step.DuringRun is not null || step.Stop != RegenerationStop.None)
            {
                throw new NotSupportedException("API キー方式の組は UI のファイルだけを書く");
            }

            return new ApiKeyMockProjectAgent(
                (_, toolHost) =>
                {
                    onAgentStarted();
                    var engine = new FakeChatEngine(toolHost);
                    var emit = ApiKeyMockMaterials.Emit(
                        $"{projectName}/{_target.UiFile}",
                        _target.UiContent
                    );

                    // 共通部・画面 1 つ・修正
                    for (var i = 0; i < 3; i++)
                    {
                        engine.ScriptedTurns.Enqueue([emit]);
                    }

                    return engine;
                },
                build
            );
        }

        return new FakeMockProjectAgent
        {
            EscapesSandbox = MockAgentAxis
                .Axis.Get($"{backend}MockProjectAgent")
                .FinalBuildEscapesSandbox.Value,
            OnRun = _ => onAgentRunning(),
            WaitForCancellation =
                step.Stop is RegenerationStop.Canceled or RegenerationStop.ProcessKilled,
            ThrowOnRun = step.Stop switch
            {
                // 利用者の中断でない取り消しは、全体の時間切れとして扱われる
                RegenerationStop.TimedOut => new OperationCanceledException(),
                RegenerationStop.AgentFailed => new InvalidOperationException("agent failed"),
                _ => null,
            },
        };
    }

    /// <summary>確認の手段を作る（渡された一覧を記録し、承認したらその残りを見張りから外す）</summary>
    private Func<MockProjectConfirmation, bool>? CreateConfirm(
        RegenerationStep step,
        string output,
        List<RegenerationAsk> asks,
        Func<int> agentStarts
    ) =>
        step.Confirm == BoundaryConfirm.Unwired
            ? null
            : confirmation =>
            {
                var paths = confirmation.Items.Select(item => item.Path).ToList();
                var moment =
                    agentStarts() == 0
                        ? RegenerationMoment.BeforeStart
                        : RegenerationMoment.BeforeBuild;
                asks.Add(new RegenerationAsk(moment, paths));

                // 画面の文は種類で決まるので、伝えた種類が実際の時点と合うことを見る
                confirmation.Kind.ToString().Should().Be(moment.ToString());

                if (moment == RegenerationMoment.BeforeStart)
                {
                    step.DuringStartConfirm?.Invoke();
                }

                if (step.Confirm != BoundaryConfirm.Approve)
                {
                    return false;
                }

                // 別名（ジャンクション）の出力フォルダは、見張りの側の実体のパスへ直して比べる
                var root = new DirectoryInfo(output).LinkTarget ?? output;
                var approved = paths.Select(path => Path.GetFullPath(path, root)).ToList();
                _unapproved.RemoveWhere(item => approved.Any(path => IsSameOrUnder(item, path)));
                return true;
            };

    /// <summary>UI のファイルを書く</summary>
    private void WriteUi(string output, string projectName) =>
        MockBuildBoundaryContext.Write(
            Path.Combine(output, projectName, _target.UiFile),
            _target.UiContent
        );

    /// <summary>今のディスクの状態（記録・実行ログ）を控え、生成の後始末を無かったことにする処理を返す</summary>
    /// <param name="output">出力フォルダ</param>
    private Action CaptureDiskState(string output)
    {
        var records = Directory.Exists(RecordFolder)
            ? Directory
                .GetFiles(RecordFolder, "*", SearchOption.AllDirectories)
                .Select(path => (Path: path, Content: TryReadBytes(path)))
                .Where(record => record.Content is not null)
                .ToList()
            : [];
        var log = Path.Combine(output, MockProjectAgentRunner.LogFileName);
        var logExisted = File.Exists(log);

        return () =>
        {
            DropRecords();

            foreach (var (path, content) in records)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, content!);
            }

            if (!logExisted)
            {
                File.Delete(log);
            }
        };
    }

    /// <summary>ファイルを読む（開けなければ null）</summary>
    private static byte[]? TryReadBytes(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            // 生成の間だけ共有なしで開かれているファイルは、プロセスが終われば放される
            return null;
        }
    }

    /// <summary>承認されていない残りがフォルダに無いことを確かめる</summary>
    /// <param name="moment">見た時点（失敗の文に出す）</param>
    private void ShouldHaveNoUnapproved(string moment) =>
        _unapproved.Where(Path.Exists).Should().BeEmpty($"{moment}で、承認されていない残りが無い");

    /// <summary>全部の生成に掛かる照合</summary>
    private void ShouldKeepInvariants(
        RegenerationRun run,
        RegenerationStep step,
        string output,
        string projectName,
        SortedDictionary<string, string>? before
    )
    {
        run.Asks.Select(ask => ask.Moment)
            .Should()
            .OnlyHaveUniqueItems("確認はどちらの時点でも高々 1 回");
        run.Asks.Should().NotContain(ask => ask.Paths.Count == 0, "空の一覧では聞かない");

        var askedBeforeStart = run.Listed(RegenerationMoment.BeforeStart);

        if (askedBeforeStart.Count > 0 && step.Confirm != BoundaryConfirm.Approve)
        {
            run.AgentStarts.Should().Be(0, "始める前の確認を断ったら実行器を動かさない");
            run.BuildCalls.Should().Be(0, "始める前の確認を断ったらビルドしない");
            WithoutBuildOutputs(Describe(output), projectName)
                .Should()
                .Equal(
                    WithoutBuildOutputs(before!, projectName),
                    "始める前の確認を断ったらフォルダは変わらない"
                );
        }

        foreach (var (path, content) in _ownFiles)
        {
            File.Exists(path).Should().BeTrue($"利用者のファイル {path} は消えない");
            File.ReadAllText(path).Should().Be(content, $"利用者のファイル {path} は変わらない");
        }

        askedBeforeStart
            .Intersect(run.Listed(RegenerationMoment.BeforeBuild), StringComparer.OrdinalIgnoreCase)
            .Where(path =>
                !IsOpaque(Path.GetFullPath(path, output)) && !IsBuildOutput(path, projectName)
            )
            .Should()
            .BeEmpty("同じものを 1 回の生成で 2 度聞かない");
    }

    /// <summary>フォルダの中身（相対パス → 内容）を写す。リンクと一覧を読めないフォルダの中へは入らない</summary>
    private static SortedDictionary<string, string> Describe(string folder)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(folder))
        {
            Collect(new DirectoryInfo(folder));
        }

        return entries;

        void Collect(DirectoryInfo directory)
        {
            foreach (var item in directory.GetFileSystemInfos())
            {
                var relative = Path.GetRelativePath(folder, item.FullName).Replace('\\', '/');

                if (item is not DirectoryInfo child)
                {
                    entries[relative] = File.ReadAllText(item.FullName);
                }
                else if (IsOpaque(child.FullName))
                {
                    entries[relative] = "opaque:" + child.LinkTarget;
                }
                else
                {
                    Collect(child);
                }
            }
        }
    }

    /// <summary>ビルド出力（<c>{プロジェクト}/obj</c>・<c>bin</c>）を除いた写し</summary>
    private static SortedDictionary<string, string> WithoutBuildOutputs(
        SortedDictionary<string, string> entries,
        string projectName
    ) =>
        new(
            entries
                .Where(entry => !IsBuildOutput(entry.Key, projectName))
                .ToDictionary(entry => entry.Key, entry => entry.Value),
            StringComparer.OrdinalIgnoreCase
        );

    /// <summary>ビルド出力のフォルダかその中か</summary>
    private static bool IsBuildOutput(string relative, string projectName) =>
        new[] { "obj", "bin" }.Any(name => IsSameOrUnder(relative, $"{projectName}/{name}"));

    /// <summary>同じパスか、その下か（区切りの違いと大文字小文字を区別しない）</summary>
    private static bool IsSameOrUnder(string path, string root)
    {
        var normalizedPath = path.Replace('\\', '/');
        var normalizedRoot = root.Replace('\\', '/').TrimEnd('/');
        return normalizedPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedRoot + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>中を確かめられないフォルダ（リンク・一覧を読めない）か</summary>
    private static bool IsOpaque(string path)
    {
        var directory = new DirectoryInfo(path);

        if (!directory.Exists)
        {
            return false;
        }

        if (directory.LinkTarget is not null)
        {
            return true;
        }

        try
        {
            _ = directory.GetFileSystemInfos();
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
