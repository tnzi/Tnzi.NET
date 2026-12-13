using System.Runtime.CompilerServices;
using Tnzi.Exceptions;
using ErrorCodes = Tnzi.AI.Metadata.ErrorCodes;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// Going back to a user message without sending, forking from an answer, and the latest session of a thread, end to end over
/// the real thread service, rewind and fork services, run ledger and executor: what the thread keeps, what the caller is given,
/// and what the next CLI turn is resumed from.
/// </summary>
/// <remarks>
/// Only the dispatch facade's view of running turns and waiting requests is faked (it is what the preconditions ask), and the
/// CLI process is a scripted adapter.
/// </remarks>
public class CliThreadRewindAndForkTests : CliChatTurnTestBase
{
    private readonly Mock<IAgentDispatchFacade> _facade = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddScoped<IRepository<QueuedThreadMessage, Guid>, EFCoreRepository<CliChatDbContext, QueuedThreadMessage, Guid>>();
        services.AddScoped<ICliThreadSessions, CliThreadSessions>();
        services.AddScoped(_ => _facade.Object);
        services.AddScoped<ChatThreadRewindService>();
        services.AddScoped<ChatThreadForkService>();
    }

    public CliThreadRewindAndForkTests()
    {
        _facade.Setup(f => f.GetActiveRunsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _facade.Setup(f => f.GetPendingPermissionsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    private static Guid Owner => TestHelper.DefaultTestUserId;

    private ChatThreadRewindService Rewind => ServiceProvider.GetRequiredService<ChatThreadRewindService>();

    private ChatThreadForkService Fork => ServiceProvider.GetRequiredService<ChatThreadForkService>();

    private ICliThreadSessions Sessions => ServiceProvider.GetRequiredService<ICliThreadSessions>();

    // ---------------------------------------------------------------- rewind

    [Fact]
    public async Task RewindingAThreeTurnThreadToItsSecondMessage_KeepsTurnOne_HandsTheMessageBack_AndTheNextTurnForgetsTurnsTwoAndThree()
    {
        var t = await SeedThreeTurnsAsync();
        await Attachments().SaveAsync([new NewAgentAttachment
        {
            ThreadId = t.ThreadId, MessageId = t.U2, Origin = AttachmentOrigin.Upload,
            MediaType = "image/png", FileName = "shot.png", Content = Png
        }]);

        var result = await Rewind.RewindAsync(Owner, t.ThreadId, t.U2);

        result.Succeeded.ShouldBeTrue(result.Message);
        var cut = result.Data!;
        cut.MessageId.ShouldBe(t.U2);
        cut.Text.ShouldBe("second question");
        cut.Attachments.ShouldHaveSingleItem().FileName.ShouldBe("shot.png");
        Convert.FromBase64String(cut.Attachments[0].Data).ShouldBe(Png);
        cut.DroppedRunIds.ShouldBe([t.R2, t.R3], "the first dropped run is the one the message started");

        (await ThreadContentsAsync(t.ThreadId)).ShouldBe(["first question", "first answer"]);
        (await DbContext.Set<AgentAttachment>().AnyAsync()).ShouldBeFalse();

        // the next send resumes turn one's entry and forks, so the CLI does not remember turns two and three
        var resent = await AddMessageAsync(t.ThreadId, MessageRole.User, "second question, changed");
        var run = await SeedClaimedRunAsync(t.ThreadId, resent);
        var adapter = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "ok" }], sessionId: "s1-fork");
        await CreateExecutor(adapter).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var context = adapter.Contexts.Single();
        context.ResumeSessionId.ShouldBe("s1");
        context.ResumeAtEntryId.ShouldBe("e1");
        context.PromptWithTurnContext.ShouldNotContain("could not be resumed");
    }

    [Fact]
    public async Task Rewinding_IsRefused_WhileATurnRuns_ARequestWaits_OrMessagesAreQueued_AndNothingChanges()
    {
        var t = await SeedThreeTurnsAsync();

        _facade.Setup(f => f.GetActiveRunsAsync(t.ThreadId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ChatRunDto { RunId = Guid.NewGuid() }]);
        await ShouldBeBusyAsync(t);

        _facade.Setup(f => f.GetActiveRunsAsync(t.ThreadId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _facade.Setup(f => f.GetPendingPermissionsAsync(t.ThreadId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ChatPermissionRequestDto { RequestId = Guid.NewGuid() }]);
        await ShouldBeBusyAsync(t);

        _facade.Setup(f => f.GetPendingPermissionsAsync(t.ThreadId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        DbContext.Set<QueuedThreadMessage>().Add(new QueuedThreadMessage
        {
            Id = Guid.NewGuid(), ThreadId = t.ThreadId, UserId = Owner, Text = "later", State = QueuedMessageState.Held
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        await ShouldBeBusyAsync(t);

        (await ThreadContentsAsync(t.ThreadId)).Count.ShouldBe(6);
    }

    [Fact]
    public async Task Rewinding_ChecksIdlenessAgainUnderTheLock_AndAfterTheCut()
    {
        var t = await SeedThreeTurnsAsync();

        // idle at the first look, a turn has started by the second (under the lock): nothing is removed
        var looks = 0;
        _facade.Setup(f => f.GetActiveRunsAsync(t.ThreadId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++looks >= 2 ? [new ChatRunDto { RunId = Guid.NewGuid() }] : []);
        var refused = await Rewind.RewindAsync(Owner, t.ThreadId, t.U2);
        refused.ErrorCode.ShouldBe(ErrorCodes.ThreadBusy);
        (await ThreadContentsAsync(t.ThreadId)).Count.ShouldBe(6);

        // a turn that appears only after the cut (another replica) fails the request, so its transaction rolls back
        looks = 0;
        _facade.Setup(f => f.GetActiveRunsAsync(t.ThreadId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++looks >= 3 ? [new ChatRunDto { RunId = Guid.NewGuid() }] : []);
        var raced = await Should.ThrowAsync<BusinessException>(() => Rewind.RewindAsync(Owner, t.ThreadId, t.U2));
        raced.HttpStatusCode.ShouldBe(409);
        raced.Code.ShouldBe(ErrorCodes.ThreadBusy);
    }

    [Fact]
    public async Task Rewinding_OnlyToTheOwnersUserMessages()
    {
        var t = await SeedThreeTurnsAsync();

        (await Rewind.RewindAsync(Guid.NewGuid(), t.ThreadId, t.U2)).Code.ShouldBe(404);
        (await Rewind.RewindAsync(Owner, t.ThreadId, t.A1)).ErrorCode.ShouldBe(ErrorCodes.MessageNotRewindable);
        (await Rewind.RewindAsync(Owner, t.ThreadId, Guid.NewGuid())).ErrorCode.ShouldBe(ErrorCodes.MessageNotRewindable);
        (await ThreadContentsAsync(t.ThreadId)).Count.ShouldBe(6);
    }

    [Fact]
    public async Task AfterARewind_TheNextTurnTellsTheHandlersTheTurnsWereReplaced_Once()
    {
        await SeedBindingAsync();
        var handler = new RecordingHandler();
        var facade = CreateFacade(handler);
        var reply = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "ok" }]);

        await StreamThroughAsync(facade, reply, new AgentRunRequest { AgentId = AgentId, UserId = Owner, UserMessage = "one" });
        var threadId = (await DbContext.Set<AgentThread>().AsNoTracking().SingleAsync()).Id;
        await StreamThroughAsync(facade, reply, new AgentRunRequest { AgentId = AgentId, UserId = Owner, UserMessage = "two", ThreadId = threadId });
        var two = await DbContext.Set<AgentThreadMessage>().AsNoTracking().SingleAsync(m => m.Content == "two");

        (await Rewind.RewindAsync(Owner, threadId, two.Id)).Succeeded.ShouldBeTrue();
        await StreamThroughAsync(facade, reply, new AgentRunRequest { AgentId = AgentId, UserId = Owner, UserMessage = "two again", ThreadId = threadId });
        await StreamThroughAsync(facade, reply, new AgentRunRequest { AgentId = AgentId, UserId = Owner, UserMessage = "three", ThreadId = threadId });

        handler.Turns.Select(turn => turn.RewoundTurns).ShouldBe([false, false, true, false]);
        handler.Queued.Select(queued => queued.RewoundTurns).ShouldBe([false, false, true, false]);
    }

    // ---------------------------------------------------------------- latest session

    [Fact]
    public async Task TheLatestSession_IsTheLastKeptRuns_AndNoneOnceARewindDroppedIt_OrTheLastRunWasInterrupted()
    {
        var t = await SeedThreeTurnsAsync();

        var latest = (await Sessions.GetLatestSessionAsync(t.ThreadId)).ShouldNotBeNull();
        latest.RunId.ShouldBe(t.R3);
        latest.SessionId.ShouldBe("s1");

        await Rewind.RewindAsync(Owner, t.ThreadId, t.U3);
        (await Sessions.GetLatestSessionAsync(t.ThreadId)).ShouldBeNull("the session holds turn three, which is gone");

        var u3b = await AddMessageAsync(t.ThreadId, MessageRole.User, "three again");
        DbContext.Set<CliRun>().Add(new CliRun
        {
            AgentId = AgentId, CliRuntimeId = RuntimeId, ThreadId = t.ThreadId, UserMessageId = u3b, Status = CliRunStatus.Failed,
            FailureReason = CliRunFailureReason.Interrupted, Prompt = "three again", CompletedAt = DateTime.UtcNow
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        (await Sessions.GetLatestSessionAsync(t.ThreadId)).ShouldBeNull("an interrupted run's session stops halfway");
        (await Sessions.GetLatestSessionAsync(Guid.NewGuid())).ShouldBeNull();
    }

    // ---------------------------------------------------------------- fork

    [Fact]
    public async Task ForkingAtTurnTwo_CopiesTurnsOneAndTwo_LeavesTheSourceAlone_AndTheFirstTurnForksTheSourceSessionThere()
    {
        var t = await SeedThreeTurnsAsync();

        var result = await Fork.ForkAsync(Owner, t.ThreadId, t.A2);

        result.Succeeded.ShouldBeTrue(result.Message);
        var fork = result.Data!;
        fork.SourceRunId.ShouldBe(t.R2);
        fork.SourceThreadId.ShouldBe(t.ThreadId);
        (await ThreadContentsAsync(fork.ThreadId)).ShouldBe(["first question", "first answer", "second question", "second answer"]);
        (await ThreadContentsAsync(t.ThreadId)).Count.ShouldBe(6, "the source thread is unchanged");

        var thread = await DbContext.Set<AgentThread>().AsNoTracking().SingleAsync(x => x.Id == fork.ThreadId);
        thread.ForkedFromThreadId.ShouldBe(t.ThreadId);
        thread.ForkedFromMessageId.ShouldBe(t.A2);
        thread.AgentId.ShouldBe(AgentId);
        thread.CreatorId.ShouldBe(Owner);
        thread.Title.ShouldBe("Thread", "the title is the source's, not changed");

        var detail = (await ServiceProvider.GetRequiredService<AgentThreadService>().GetDetailAsync(fork.ThreadId)).Data!;
        detail.ForkedFrom.ShouldNotBeNull().ThreadId.ShouldBe(t.ThreadId);
        detail.ForkedFrom.ThreadTitle.ShouldBe("Thread");
        var listed = (await ServiceProvider.GetRequiredService<AgentThreadService>()
            .GetListAsync(new ThreadListQueryDto { CreatorId = Owner, PageSize = 10 })).Data!.Items;
        listed.Single(x => x.Id == fork.ThreadId).ForkedFrom.ShouldNotBeNull().MessageId.ShouldBe(t.A2);
        listed.Single(x => x.Id == t.ThreadId).ForkedFrom.ShouldBeNull();

        var asked = await AddMessageAsync(fork.ThreadId, MessageRole.User, "what was my second question?");
        var run = await SeedClaimedRunAsync(fork.ThreadId, asked);
        var adapter = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "second question" }], sessionId: "s-fork");
        await CreateExecutor(adapter).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var context = adapter.Contexts.Single();
        context.ResumeSessionId.ShouldBe("s1");
        context.ResumeAtEntryId.ShouldBe("e2", "the fork carries turns one and two, not three");
        context.PromptWithTurnContext.ShouldNotContain("forked from an earlier one");

        // the fork's second turn resumes its own session
        await AddMessageAsync(fork.ThreadId, MessageRole.Assistant, "second question");
        var next = await AddMessageAsync(fork.ThreadId, MessageRole.User, "and the first?");
        var nextRun = await SeedClaimedRunAsync(fork.ThreadId, next);
        var nextAdapter = new ScriptedAdapter([]);
        await CreateExecutor(nextAdapter).ExecuteAsync(nextRun.Id, CancellationToken.None).WaitAsync(TestTimeout);
        nextAdapter.Contexts.Single().ResumeSessionId.ShouldBe("s-fork");
        nextAdapter.Contexts.Single().ResumeAtEntryId.ShouldBeNull();
    }

    [Fact]
    public async Task WhenTheSourceSessionCannotBeResumed_TheForkHandsTheCopiedHistoryOver()
    {
        var t = await SeedThreeTurnsAsync();
        var fork = (await Fork.ForkAsync(Owner, t.ThreadId, t.A2)).Data!;
        var asked = await AddMessageAsync(fork.ThreadId, MessageRole.User, "what was my second question?");
        var run = await SeedClaimedRunAsync(fork.ThreadId, asked);
        var adapter = new RejectingFirstAdapter();

        await CreateExecutor(() => adapter, TestCliHost.Starting(() => new FakeProcess()), new CliAgentOptions { Enabled = true })
            .ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        adapter.Contexts.Count.ShouldBe(2);
        adapter.Contexts[0].ResumeAtEntryId.ShouldBe("e2");
        var retry = adapter.Contexts[1];
        retry.ResumeSessionId.ShouldBeNull();
        retry.PromptWithTurnContext.ShouldContain("forked from an earlier one");
        retry.PromptWithTurnContext.ShouldContain("second question");
        retry.PromptWithTurnContext.ShouldNotContain("third question");
        retry.PromptWithTurnContext.ShouldNotContain("could not be resumed, so none of the earlier");
        (await ReloadRunAsync(run.Id)).Status.ShouldBe(CliRunStatus.Completed);
    }

    [Fact]
    public async Task OnAProviderThatCannotCut_TheForksFirstTurnStartsFresh_WithTheHistory()
    {
        var t = await SeedThreeTurnsAsync();
        var fork = (await Fork.ForkAsync(Owner, t.ThreadId, t.A1)).Data!;
        var asked = await AddMessageAsync(fork.ThreadId, MessageRole.User, "go on");
        var run = await SeedClaimedRunAsync(fork.ThreadId, asked);
        var adapter = new ScriptedAdapter([]);

        await CreateExecutor(adapter, supportsResumeAt: false).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var context = adapter.Contexts.Single();
        context.ResumeSessionId.ShouldBeNull();
        context.PromptWithTurnContext.ShouldContain("first answer");
        context.PromptWithTurnContext.ShouldNotContain("second question");
    }

    [Fact]
    public async Task RewindingAForkBehindItsForkPoint_StopsItForkingTheSourceSession()
    {
        var t = await SeedThreeTurnsAsync();
        var fork = (await Fork.ForkAsync(Owner, t.ThreadId, t.A2)).Data!;
        var copiedSecond = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == fork.ThreadId && m.Content == "second question");

        (await Rewind.RewindAsync(Owner, fork.ThreadId, copiedSecond.Id)).Succeeded.ShouldBeTrue();
        (await DbContext.Set<AgentThread>().AsNoTracking().SingleAsync(x => x.Id == fork.ThreadId)).ForkPointOrder.ShouldBeNull();

        var asked = await AddMessageAsync(fork.ThreadId, MessageRole.User, "something else");
        var run = await SeedClaimedRunAsync(fork.ThreadId, asked);
        var adapter = new ScriptedAdapter([]);
        await CreateExecutor(adapter).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        adapter.Contexts.Single().ResumeSessionId.ShouldBeNull("the source session holds turn two, which this thread no longer has");
    }

    [Fact]
    public async Task Forking_OnlyFromAnAnswerThatEndedACompletedTurn()
    {
        var t = await SeedThreeTurnsAsync();
        await DbContext.Set<CliRun>().Where(r => r.Id == t.R3).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, CliRunStatus.Failed));

        (await Fork.ForkAsync(Owner, t.ThreadId, t.U2)).ErrorCode.ShouldBe(ErrorCodes.MessageNotForkable);
        (await Fork.ForkAsync(Owner, t.ThreadId, t.A3)).ErrorCode.ShouldBe(ErrorCodes.MessageNotForkable, "turn three failed");
        (await Fork.ForkAsync(Guid.NewGuid(), t.ThreadId, t.A2)).Code.ShouldBe(404);

        // a first part of a turn that went on (the run's answer is a later message) is not the end of a turn
        var partThreadId = await SeedThreadAsync();
        var q = await AddMessageAsync(partThreadId, MessageRole.User, "q");
        var part = await AddMessageAsync(partThreadId, MessageRole.Assistant, "part one");
        await AddMessageAsync(partThreadId, MessageRole.User, "handed in mid-turn");
        var end = await AddMessageAsync(partThreadId, MessageRole.Assistant, "the end");
        await SeedRunAsync(partThreadId, q, end, "p1", "pe");
        (await Fork.ForkAsync(Owner, partThreadId, part)).ErrorCode.ShouldBe(ErrorCodes.MessageNotForkable);
        (await Fork.ForkAsync(Owner, partThreadId, end)).Succeeded.ShouldBeTrue();

        (await DbContext.Set<AgentThread>().CountAsync()).ShouldBe(3);
    }

    // ---------------------------------------------------------------- fixture

    private sealed record ThreeTurns(Guid ThreadId, Guid U1, Guid A1, Guid U2, Guid A2, Guid U3, Guid A3, Guid R1, Guid R2, Guid R3);

    /// <summary>Three completed turns on one CLI session s1, each run recording its entry (e1..e3) and its answer.</summary>
    private async Task<ThreeTurns> SeedThreeTurnsAsync()
    {
        var threadId = await SeedThreadAsync();
        var u1 = await AddMessageAsync(threadId, MessageRole.User, "first question");
        var a1 = await AddMessageAsync(threadId, MessageRole.Assistant, "first answer");
        var r1 = await SeedRunAsync(threadId, u1, a1, "s1", "e1", minutesAgo: 30);
        var u2 = await AddMessageAsync(threadId, MessageRole.User, "second question");
        var a2 = await AddMessageAsync(threadId, MessageRole.Assistant, "second answer");
        var r2 = await SeedRunAsync(threadId, u2, a2, "s1", "e2", minutesAgo: 20);
        var u3 = await AddMessageAsync(threadId, MessageRole.User, "third question");
        var a3 = await AddMessageAsync(threadId, MessageRole.Assistant, "third answer");
        var r3 = await SeedRunAsync(threadId, u3, a3, "s1", "e3", minutesAgo: 10);
        return new ThreeTurns(threadId, u1, a1, u2, a2, u3, a3, r1, r2, r3);
    }

    private async Task<Guid> SeedRunAsync(Guid threadId, Guid question, Guid answer, string session, string entry, int minutesAgo = 5)
    {
        var run = new CliRun
        {
            AgentId = AgentId, CliRuntimeId = RuntimeId, ThreadId = threadId, UserMessageId = question, AssistantMessageId = answer,
            Status = CliRunStatus.Completed, Prompt = "earlier", ProviderSessionId = session, ProviderSessionEntryId = entry,
            CompletedAt = DateTime.UtcNow.AddMinutes(-minutesAgo), WorkDirectory = "/work/thread"
        };
        DbContext.Set<CliRun>().Add(run);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        return run.Id;
    }

    private async Task ShouldBeBusyAsync(ThreeTurns t)
    {
        var result = await Rewind.RewindAsync(Owner, t.ThreadId, t.U2);
        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(409);
        result.ErrorCode.ShouldBe(ErrorCodes.ThreadBusy);
    }

    private async Task<List<string>> ThreadContentsAsync(Guid threadId)
        => await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId).OrderBy(m => m.Order).Select(m => m.Content).ToListAsync();

    private IAgentAttachmentService Attachments() => ServiceProvider.GetRequiredService<IAgentAttachmentService>();

    /// <summary>The first launch has its resume rejected; the retry answers in a fresh session.</summary>
    private sealed class RejectingFirstAdapter : ICliProtocolAdapter
    {
        public List<CliAgentLaunchContext> Contexts { get; } = [];

        public CliAgentProtocol Protocol => CliAgentProtocol.StreamJson;

        public CliProcessSpec BuildProcess(CliAgentLaunchContext context)
        {
            Contexts.Add(context);
            return new CliProcessSpec { ExecutablePath = context.ExecutablePath, WorkingDirectory = context.WorkingDirectory };
        }

        public async IAsyncEnumerable<CliAgentEvent> RunAsync(
            ICliAgentTransport transport, CliAgentLaunchContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (Contexts.Count > 1)
            {
                yield return new CliAgentEvent { Type = CliAgentEventType.Text, Content = "second question" };
            }
        }

        public CliAgentResult GetResult(CliSessionOutcome outcome) => Contexts.Count == 1
            ? new CliAgentResult
            {
                Status = CliRunStatus.Failed, FailureReason = CliRunFailureReason.ResumeRejected, ResumeRejected = true,
                Error = "No conversation found with session ID: s1", DurationMs = 1
            }
            : new CliAgentResult { Status = CliRunStatus.Completed, Output = "second question", SessionId = "fresh", SessionEntryId = "f1", DurationMs = 1 };
    }
}

/// <summary>The history a fork hands over when it cannot continue the source session stays within its budget.</summary>
public class CliForkHandoffTests
{
    [Fact]
    public void ALongHistory_KeepsTheNewestMessages_AndSaysHowManyWereLeftOut()
    {
        var history = Enumerable.Range(1, 40)
            .Select(i => new CliForkOrigin.HistoryLine(i % 2 == 1 ? MessageRole.User : MessageRole.Assistant, $"message {i} " + new string('x', 1500)))
            .ToList();

        var handoff = CliForkOrigin.ComposeHandoff(history);

        handoff.Length.ShouldBeLessThan(CliForkOrigin.HandoffBudget + 1000);
        handoff.ShouldContain("message 40 ");
        handoff.ShouldNotContain("message 1 ");
        handoff.ShouldContain("earlier message(s) left out");
    }

    [Fact]
    public void AnOverlongMessage_IsShortened_NotDropped()
    {
        var handoff = CliForkOrigin.ComposeHandoff([new CliForkOrigin.HistoryLine(MessageRole.Assistant, "start " + new string('y', 50_000))]);

        handoff.ShouldContain("start ");
        handoff.Length.ShouldBeLessThan(CliForkOrigin.MessageBudget + 1000);
        handoff.ShouldNotContain("left out");
    }
}
