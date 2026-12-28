using System.IO;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.Chat;

namespace QuickER.Tests.AI.ChatEngines;

/// <summary><see cref="CodexChatEngine"/> が、届いた通知をどのターンの物として扱うかを検証するテストクラス</summary>
/// <remarks>
/// <para>
/// 組＝今のターンの Id（分かっている／開始の応答の前）× 届いた Id（同じ／終わったと控えた Id／控えに無い Id／無い）×
/// 通知の種類。通知がターンの Id を持つのは Codex だけなので、4 エンジンの契約の行でなくここに置く。
/// 終わったと控えた Id の組は、前のターンの Id をいつ知ったか（<see cref="EndedBy"/>）の全部で流す。
/// </para>
/// <para>
/// 開始の応答の前は今の Id が分からないので、控えに無い Id は今のターンの物として扱う（自分の完了が応答より先に届き得る）。
/// 終わったと控えた Id だけを前のターンの物と見分ける。
/// </para>
/// </remarks>
public sealed class CodexTurnIdentityTests
{
    /// <summary>終わったターンの Id</summary>
    private const string EndedTurnId = "turn_1";

    /// <summary>今のターンの Id（開始の応答が運ぶ値）</summary>
    private const string CurrentTurnId = "turn_2";

    /// <summary>どのターンの開始の応答にも完了にも出ていない Id</summary>
    private const string UnseenTurnId = "turn_unseen";

    /// <summary>通知の文（差分のテキスト・エラーの文）</summary>
    private const string SignalText = "signal text";

    /// <summary>今のターンの Id が分かっているか</summary>
    private enum CurrentTurn
    {
        /// <summary>開始の応答が戻り、Id が分かっている</summary>
        Known,

        /// <summary>開始の応答が戻る前で、Id がまだ分からない</summary>
        Starting,
    }

    /// <summary>届いた通知の Id</summary>
    private enum ArrivedId
    {
        /// <summary>今のターンの Id と同じ</summary>
        Same,

        /// <summary>終わったと控えたターンの Id</summary>
        Ended,

        /// <summary>控えに無く、分かっている今の Id とも違う</summary>
        Unseen,

        /// <summary>通知が Id を持たない</summary>
        None,
    }

    /// <summary>前のターンの終わり方（エンジンがその Id を知る機会）</summary>
    private enum EndedBy
    {
        /// <summary>開始の応答の後に、Id を運ぶ完了で終わる</summary>
        CompletionAfterResponse,

        /// <summary>開始の応答の後に、Id を運ばないエラーで終わる（Id は応答だけが運ぶ）</summary>
        ErrorWithoutIdAfterResponse,

        /// <summary>Id を運ぶ完了で終わり、開始の応答はまだ戻らない（Id は完了だけが運ぶ）</summary>
        CompletionBeforeResponse,

        /// <summary>Id を運ばないエラーで終わった後に、開始の応答が戻る（Id は遅れた応答だけが運ぶ）</summary>
        ErrorWithoutIdBeforeResponse,
    }

    /// <summary>前のターンの開始の応答が、次のターンの開始の後にどう終わるか</summary>
    public enum LateStart
    {
        /// <summary>Id を持って戻る</summary>
        Returns,

        /// <summary>失敗する</summary>
        Fails,

        /// <summary>利用者の取り消しで終わる</summary>
        Canceled,
    }

    /// <summary>通知の種類</summary>
    private enum Signal
    {
        /// <summary>ターンの完了（turn/completed）</summary>
        Completed,

        /// <summary>続きがあるかの印を持たないエラー</summary>
        Error,

        /// <summary>続きが無いエラー（willRetry が偽）</summary>
        ErrorRetryFalse,

        /// <summary>印が真偽値でないエラー（文字列の "true"）</summary>
        ErrorRetryNotBoolean,

        /// <summary>続きがあるエラー（willRetry が真）</summary>
        ErrorRetryTrue,

        /// <summary>応答の差分</summary>
        Delta,
    }

    /// <summary>通知を受けて見えた結果</summary>
    private enum Outcome
    {
        /// <summary>今のターンが成功で終わる</summary>
        Succeeds,

        /// <summary>今のターンが失敗で終わる</summary>
        Fails,

        /// <summary>ステータスにだけ出て、ターンは続く</summary>
        StatusOnly,

        /// <summary>差分が回答に出る</summary>
        Shown,

        /// <summary>何も起きない</summary>
        Dropped,
    }

    /// <summary>Id の組ごとの、通知の種類別の期待</summary>
    /// <param name="Slug">行の Id に使う組の名前</param>
    /// <param name="Current">今のターンの Id が分かっているか</param>
    /// <param name="Arrived">届いた通知の Id</param>
    /// <param name="Completed">完了の期待</param>
    /// <param name="Error">印を持たないエラーの期待</param>
    /// <param name="ErrorRetryFalse">続きが無いエラーの期待</param>
    /// <param name="ErrorRetryNotBoolean">印が真偽値でないエラーの期待</param>
    /// <param name="ErrorRetryTrue">続きがあるエラーの期待</param>
    /// <param name="Delta">差分の期待</param>
    private sealed record IdentityRow(
        string Slug,
        CurrentTurn Current,
        ArrivedId Arrived,
        Outcome Completed,
        Outcome Error,
        Outcome ErrorRetryFalse,
        Outcome ErrorRetryNotBoolean,
        Outcome ErrorRetryTrue,
        Outcome Delta
    )
    {
        /// <summary>通知の種類の名前・種類・期待</summary>
        public IEnumerable<(string Slug, Signal Signal, Outcome Expected)> Signals =>
            [
                ("completed", Signal.Completed, Completed),
                ("error", Signal.Error, Error),
                ("error-retry-false", Signal.ErrorRetryFalse, ErrorRetryFalse),
                ("error-retry-not-boolean", Signal.ErrorRetryNotBoolean, ErrorRetryNotBoolean),
                ("error-retry-true", Signal.ErrorRetryTrue, ErrorRetryTrue),
                ("delta", Signal.Delta, Delta),
            ];
    }

    /// <summary>表の 1 ケース</summary>
    /// <param name="Id">行の Id</param>
    /// <param name="Row">Id の組</param>
    /// <param name="Signal">通知の種類</param>
    /// <param name="Expected">期待</param>
    /// <param name="Ended">前のターンの終わり方</param>
    private sealed record IdentityCase(
        string Id,
        IdentityRow Row,
        Signal Signal,
        Outcome Expected,
        EndedBy Ended
    );

    /// <summary>期待の表（列は、完了・エラー〔印なし・偽・真偽値でない・真〕・差分の順）</summary>
    private static readonly IReadOnlyList<IdentityRow> Rows =
    [
        new(
            "known-same",
            CurrentTurn.Known,
            ArrivedId.Same,
            Outcome.Succeeds,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.StatusOnly,
            Outcome.Shown
        ),
        new(
            "known-ended",
            CurrentTurn.Known,
            ArrivedId.Ended,
            Outcome.Dropped,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.Dropped
        ),
        new(
            "known-unseen",
            CurrentTurn.Known,
            ArrivedId.Unseen,
            Outcome.Dropped,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.Dropped
        ),
        new(
            "known-none",
            CurrentTurn.Known,
            ArrivedId.None,
            Outcome.Succeeds,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.StatusOnly,
            Outcome.Shown
        ),
        new(
            "starting-ended",
            CurrentTurn.Starting,
            ArrivedId.Ended,
            Outcome.Dropped,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.StatusOnly,
            Outcome.Dropped
        ),
        new(
            "starting-unseen",
            CurrentTurn.Starting,
            ArrivedId.Unseen,
            Outcome.Succeeds,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.StatusOnly,
            Outcome.Shown
        ),
        new(
            "starting-none",
            CurrentTurn.Starting,
            ArrivedId.None,
            Outcome.Succeeds,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.Fails,
            Outcome.StatusOnly,
            Outcome.Shown
        ),
    ];

    /// <summary>起こり得ない Id の組と理由</summary>
    private static readonly IReadOnlyList<(
        CurrentTurn Current,
        ArrivedId Arrived,
        string Reason
    )> Impossible =
    [
        (
            CurrentTurn.Starting,
            ArrivedId.Same,
            "開始の応答の前は比べる今の Id が無い。応答より先に届く自分の Id は starting-unseen の組で流す"
        ),
    ];

    /// <summary>表の全ケース</summary>
    private static IReadOnlyList<IdentityCase> CaseList =>
        [
            .. from row in Rows
            from signal in row.Signals
            from ended in EndingsOf(row)
            select new IdentityCase(
                $"turn-identity-{row.Slug}-{signal.Slug}{SuffixOf(ended)}",
                row,
                signal.Signal,
                signal.Expected,
                ended
            ),
        ];

    /// <summary>その組で流す、前のターンの終わり方（終わった Id が届く組だけが全部を流す）</summary>
    /// <param name="row">Id の組</param>
    private static IReadOnlyList<EndedBy> EndingsOf(IdentityRow row) =>
        row.Arrived == ArrivedId.Ended
            ? Enum.GetValues<EndedBy>()
            : [EndedBy.CompletionAfterResponse];

    /// <summary>行の Id の末尾に付ける、前のターンの終わり方の名前</summary>
    /// <param name="ended">前のターンの終わり方</param>
    private static string SuffixOf(EndedBy ended) =>
        ended switch
        {
            EndedBy.CompletionAfterResponse => string.Empty,
            EndedBy.ErrorWithoutIdAfterResponse => "-after-error-without-id",
            EndedBy.CompletionBeforeResponse => "-while-start-pending",
            EndedBy.ErrorWithoutIdBeforeResponse => "-after-late-response",
            _ => throw new ArgumentOutOfRangeException(nameof(ended), ended, null),
        };

    /// <summary>表の行の Id</summary>
    public static TheoryData<string> CaseIds() => [.. CaseList.Select(item => item.Id)];

    [Theory(DisplayName = "Codex のターンの照合：今の Id × 届いた Id × 通知の種類")]
    [MemberData(nameof(CaseIds))]
    public Task Signal_IsAttributedByTurnId(string id) =>
        RunCaseAsync(CaseList.Single(item => item.Id == id));

    [Fact(
        DisplayName = "Codex のターンの照合の表：Id の組は、期待か起こり得ない理由のどちらかを持つ"
    )]
    public void Rows_AnswerEveryIdPair()
    {
        var answered = Rows.Select(row => (row.Current, row.Arrived))
            .Concat(Impossible.Select(pair => (pair.Current, pair.Arrived)));
        var all =
            from current in Enum.GetValues<CurrentTurn>()
            from arrived in Enum.GetValues<ArrivedId>()
            select (current, arrived);

        answered.Should().BeEquivalentTo(all);
        Rows.Should()
            .OnlyContain(row =>
                row.Signals.Select(signal => signal.Signal).SequenceEqual(Enum.GetValues<Signal>())
            );
        Impossible.Should().OnlyContain(pair => pair.Reason.Length > 0);
    }

    [Theory(
        DisplayName = "前のターンの開始の応答が次のターンの開始の後に終わっても、今のターンは続き、中断は今のターンへ届く"
    )]
    [InlineData(LateStart.Returns)]
    [InlineData(LateStart.Fails)]
    [InlineData(LateStart.Canceled)]
    public async Task LateStartResponse_LeavesCurrentTurnRunning(LateStart late)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var firstTurn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var client = new FakeCodexAppServerClient();
        await using var engine = CreateEngine(client);
        var events = new ChatEngineEvents(engine);
        await engine.StartConversationAsync(cancellationToken);

        // 前のターンは、開始の応答より先に自分の完了が届いて終わる
        var response = new TaskCompletionSource();
        client.NextTurnId = EndedTurnId;
        client.StartTurnGate = response.Task;
        var first = engine.SendAsync("1 回目", firstTurn.Token);
        client.RaiseTurnCompleted("completed", turnId: EndedTurnId);

        client.NextTurnId = CurrentTurnId;
        client.StartTurnGate = null;
        await engine.SendAsync("2 回目", cancellationToken);

        if (late == LateStart.Fails)
        {
            client.StartTurnException = new IOException("late failure");
        }
        else if (late == LateStart.Canceled)
        {
            await firstTurn.CancelAsync();
            client.StartTurnException = new OperationCanceledException(firstTurn.Token);
        }

        response.SetResult();
        await first;

        events
            .Completions.Should()
            .ContainSingle("前の送信の遅れた終わりで、今のターンは終わらない");
        await engine.InterruptAsync(cancellationToken);
        client.LastInterruptTurnId.Should().Be(CurrentTurnId, "中断は今のターンへ届く");

        client.RaiseTurnCompleted("completed", turnId: CurrentTurnId);
        events.Completions.Should().HaveCount(2, "今のターンは自分の完了で終わる");
        events.Completions.Last().Success.Should().BeTrue();
    }

    /// <summary>1 ケースを流す（通知の結果を見た後、今のターンが 1 回だけ終わることまで確かめる）</summary>
    /// <param name="item">ケース</param>
    private static async Task RunCaseAsync(IdentityCase item)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var client = new FakeCodexAppServerClient();
        await using var engine = CreateEngine(client);
        var events = new ChatEngineEvents(engine);
        await engine.StartConversationAsync(cancellationToken);

        // 終わったと分かっているターンを 1 つ作る
        client.NextTurnId = EndedTurnId;
        var endedResponse = new TaskCompletionSource();
        client.StartTurnGate = item.Ended
            is EndedBy.CompletionBeforeResponse
                or EndedBy.ErrorWithoutIdBeforeResponse
            ? endedResponse.Task
            : null;
        var ended = engine.SendAsync("1 回目", cancellationToken);

        if (item.Ended is EndedBy.CompletionAfterResponse or EndedBy.CompletionBeforeResponse)
        {
            client.RaiseTurnCompleted("completed", turnId: EndedTurnId);
        }
        else
        {
            client.RaiseError("the previous turn failed", turnId: null);
        }

        events.Completions.Should().ContainSingle("前のターンは終わっている");

        if (item.Ended != EndedBy.CompletionBeforeResponse)
        {
            endedResponse.SetResult();
            await ended;
        }

        // 会話は開いてあるので、送信は StartTurnAsync の待ちまで同期で進む
        var response = new TaskCompletionSource();
        client.NextTurnId = CurrentTurnId;
        client.StartTurnGate = item.Row.Current == CurrentTurn.Starting ? response.Task : null;
        var sending = engine.SendAsync("2 回目", cancellationToken);

        try
        {
            sending.IsCompleted.Should().Be(item.Row.Current == CurrentTurn.Known);

            var completions = events.Completions.Count;
            var deltas = events.Deltas.Count;
            var statuses = events.StatusMark;
            Raise(client, item.Signal, TurnIdOf(item.Row));
            var observed = Observe(events, completions, deltas, statuses);

            observed.Should().Be(item.Expected, $"期待は {item.Expected}・観測は {observed}");

            response.TrySetResult();
            await sending;
            client.RaiseTurnCompleted("completed", turnId: CurrentTurnId);

            events
                .Completions.Skip(completions)
                .Should()
                .ContainSingle("今のターンは 1 回だけ終わる")
                .Which.Success.Should()
                .Be(item.Expected != Outcome.Fails);
        }
        finally
        {
            response.TrySetResult();
            await sending;
            endedResponse.TrySetResult();
            await ended;
        }
    }

    /// <summary>通知の後に見えた結果を読む</summary>
    /// <param name="events">エンジンのイベントの記録</param>
    /// <param name="completions">通知の前の完了の数</param>
    /// <param name="deltas">通知の前の差分の数</param>
    /// <param name="statuses">通知の前の状態の文言の数</param>
    private static Outcome Observe(
        ChatEngineEvents events,
        int completions,
        int deltas,
        int statuses
    )
    {
        if (events.Completions.Count > completions)
        {
            return events.Completions.Last().Success ? Outcome.Succeeds : Outcome.Fails;
        }

        if (events.Deltas.Count > deltas)
        {
            return Outcome.Shown;
        }

        return events
            .StatusesSince(statuses)
            .Any(status => status.Contains(SignalText, StringComparison.Ordinal))
            ? Outcome.StatusOnly
            : Outcome.Dropped;
    }

    /// <summary>届いた通知が運ぶ Id（持たなければ null）</summary>
    /// <param name="row">Id の組</param>
    private static string? TurnIdOf(IdentityRow row) =>
        row.Arrived switch
        {
            ArrivedId.Same => CurrentTurnId,
            ArrivedId.Ended => EndedTurnId,
            // 開始の応答の前に届く控えに無い Id は、応答がまだ運んでいない自分の Id
            ArrivedId.Unseen => row.Current == CurrentTurn.Starting ? CurrentTurnId : UnseenTurnId,
            ArrivedId.None => null,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row.Arrived, null),
        };

    /// <summary>通知を発火する</summary>
    /// <param name="client">フェイク</param>
    /// <param name="signal">通知の種類</param>
    /// <param name="turnId">通知が運ぶ Id（持たなければ null）</param>
    private static void Raise(FakeCodexAppServerClient client, Signal signal, string? turnId)
    {
        switch (signal)
        {
            case Signal.Completed:
                // turn の無い完了の通知は、実クライアントが空の Id で補う
                client.RaiseTurnCompleted("completed", turnId: turnId ?? string.Empty);
                break;

            case Signal.Error:
                client.RaiseError(SignalText, turnId);
                break;

            case Signal.ErrorRetryFalse:
                client.RaiseError(SignalText, turnId, willRetry: false);
                break;

            case Signal.ErrorRetryNotBoolean:
                client.RaiseError(SignalText, turnId, willRetry: "true");
                break;

            case Signal.ErrorRetryTrue:
                client.RaiseError(SignalText, turnId, willRetry: true);
                break;

            case Signal.Delta:
                client.RaiseAgentMessageDelta(SignalText, turnId);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(signal), signal, null);
        }
    }

    /// <summary>ツールホストを持たないエンジンを作る</summary>
    /// <param name="client">フェイク</param>
    private static CodexChatEngine CreateEngine(FakeCodexAppServerClient client) =>
        new(client, null, new ChatSyncDispatcher(), ErDesignProfile.ErDesign);
}
