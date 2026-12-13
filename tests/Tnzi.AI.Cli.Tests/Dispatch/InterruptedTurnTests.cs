using Tnzi.AI.Events.Handlers;
using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// A turn cut off by something other than the agent (the service restarted while it ran, the CLI process exited in the middle
/// of it) ends Interrupted with its cause, leaves a reply that says why, and can be continued once
/// (<see cref="IChatService.ContinueRunAsync"/>): a new turn with the platform's prompt, stored as a continuation, told where
/// the interrupted one stopped.
/// </summary>
public class InterruptedTurnTests : CliChatTurnTestBase
{
    private static readonly Guid SomeoneElse = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private const string ForbiddenModel = "forbidden-model";
    private const string ExitedWith137 = "The external agent exited with code 137.";

    private readonly string _databaseDirectory = TestScratch.CreateDirectory("interrupted-turn-db");
    private readonly AiChatOptions _chatOptions = new();

    private static Guid User => TestHelper.DefaultTestUserId;

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);

        // The chat service, the queue and the executor read and write at once: a file database with a connection per scope,
        // as the queue's own tests use
        services.RemoveAll<DbContextOptions<CliChatDbContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<CliChatDbContext>>();
        services.AddDbContext<CliChatDbContext>(options => options
            .UseSqlite($"Data Source={Path.Combine(_databaseDirectory, "interrupted.sqlite")};Pooling=False")
            .EnableSensitiveDataLogging());

        services.AddScoped<IRepository<QueuedThreadMessage, Guid>, EFCoreRepository<CliChatDbContext, QueuedThreadMessage, Guid>>();

        var policy = new Mock<IChatAgentPolicy>();
        policy.Setup(p => p.CheckAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var usagePolicy = new Mock<IUsagePolicyService> { CallBase = true };
        usagePolicy
            .Setup(p => p.ResolveChatModelAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? _, Guid? _, string? _, string? model, CancellationToken _) => model == ForbiddenModel
                ? Result.Failure<string?>("The model 'forbidden-model' is not available to you.", 403, ErrorCodes.ModelNotAllowed)
                : Result.Success<string?>(model));

        services.AddScoped<IChatService>(sp => new ChatService(
            CreateFacade(new RecordingHandler()),
            new TestOptionsMonitor<AIOptions>(new AIOptions()),
            sp,
            agentPolicy: policy.Object,
            threadService: sp.GetRequiredService<IAgentThreadService>(),
            threadInternal: sp.GetRequiredService<IAgentThreadInternalService>(),
            attachments: sp.GetRequiredService<IAgentAttachmentService>(),
            chatOptions: new TestOptionsMonitor<AiChatOptions>(_chatOptions),
            usagePolicy: usagePolicy.Object,
            messages: sp.GetRequiredService<IRepository<AgentThreadMessage, Guid>>(),
            threads: sp.GetRequiredService<IRepository<AgentThread, Guid>>(),
            queue: sp.GetRequiredService<IChatQueueService>()));
        services.AddScoped<IChatQueueDelivery>(sp => new ChatQueueDelivery(
            sp.GetRequiredService<IRepository<QueuedThreadMessage, Guid>>(),
            sp.GetRequiredService<IRepository<AgentAttachment, Guid>>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            CreateDispatcher(sp),
            new TestOptionsMonitor<AiChatOptions>(_chatOptions),
            NullLogger<ChatQueueDelivery>.Instance,
            sp.GetRequiredService<ICurrentTenant>()));
        services.AddScoped<IChatQueueService>(sp => new ChatQueueService(
            sp,
            sp.GetRequiredService<IRepository<QueuedThreadMessage, Guid>>(),
            sp.GetRequiredService<IRepository<AgentThread, Guid>>(),
            sp.GetRequiredService<IRepository<AgentAttachment, Guid>>(),
            sp.GetRequiredService<IAgentThreadService>(),
            CreateDispatcher(sp),
            sp.GetRequiredService<IChatQueueDelivery>(),
            new TestOptionsMonitor<AiChatOptions>(_chatOptions),
            null,
            [],
            [FilePolicy],
            sp.GetRequiredService<IAgentThreadInternalService>()));
    }

    public override void Dispose()
    {
        base.Dispose();
        TestScratch.Delete(_databaseDirectory);
    }

    // ---------------------------------------------------------------- marking

    [Fact]
    public async Task AProcessThatExitsMidTurn_EndsInterrupted_AndItsReplySaysWhy()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("refactor the parser");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);

        await CreateExecutor(CrashAfter("Half of the parser is done")).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var stored = await ReloadRunAsync(run.Id);
        stored.Status.ShouldBe(CliRunStatus.Failed);
        stored.FailureReason.ShouldBe(CliRunFailureReason.Interrupted);
        stored.InterruptionCause.ShouldBe(CliRunInterruptionCause.ProcessExited);
        stored.Error.ShouldBe(ExitedWith137, "what is known about the exit is kept");

        var reply = await ReplyAsync(threadId);
        reply.Content.ShouldBe("Half of the parser is done");
        reply.Status.ShouldBe(ThreadMessageStatuses.Interrupted);
        reply.RunId.ShouldBe(run.Id);
        reply.InterruptionCause.ShouldBe(ThreadMessageInterruptionCauses.ProcessExited);
        reply.InterruptionDetail.ShouldBe(ExitedWith137);
        reply.ContinuedAt.ShouldBeNull();
        stored.AssistantMessageId.ShouldBe(reply.Id);

        var finished = Finished.ShouldHaveSingleItem();
        ChatTurnEndings.FromCliRun(finished.Status, finished.FailureReason).ShouldBe(ChatTurnEnding.Interrupted);
    }

    [Fact]
    public async Task AProcessThatExitsBeforeDoingAnything_StaysACrash_WithNoReply()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("hi");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);
        var adapter = new ScriptedAdapter([], status: CliRunStatus.Failed, failureReason: CliRunFailureReason.ProcessCrashed, error: ExitedWith137);

        await CreateExecutor(adapter).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var stored = await ReloadRunAsync(run.Id);
        stored.FailureReason.ShouldBe(CliRunFailureReason.ProcessCrashed);
        stored.InterruptionCause.ShouldBeNull();
        (await DbContext.Set<AgentThreadMessage>().CountAsync(m => m.Role == MessageRole.Assistant)).ShouldBe(0);
    }

    /// <summary>
    /// A run whose server went away mid-turn (its lease ran out and it was reclaimed) comes back from the queue having written
    /// part of an answer: it is not run again, it ends Interrupted by the restart, and its reply says so.
    /// </summary>
    [Fact]
    public async Task ARunTheServiceLostMidTurn_IsNotRunAgain_AndItsReplySaysTheServiceRestarted()
    {
        var (threadId, userMessageId) = await SeedThreadWithQuestionAsync("refactor the parser");
        var run = await SeedClaimedRunAsync(threadId, userMessageId);
        await DbContext.Set<CliRun>().Where(r => r.Id == run.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.StartedAt, DateTime.UtcNow.AddMinutes(-3)));
        DbContext.Set<CliRunMessage>().Add(new CliRunMessage
        {
            RunId = run.Id, Sequence = 1, Type = CliAgentEventType.Text, Content = "Renamed the tokenizer"
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        var again = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "from the top" }]);

        await CreateExecutor(again).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        again.Contexts.ShouldBeEmpty("the turn is not run a second time");
        var stored = await ReloadRunAsync(run.Id);
        stored.FailureReason.ShouldBe(CliRunFailureReason.Interrupted);
        stored.InterruptionCause.ShouldBe(CliRunInterruptionCause.ServiceRestart);

        var reply = await ReplyAsync(threadId);
        reply.Content.ShouldBe("Renamed the tokenizer");
        reply.Status.ShouldBe(ThreadMessageStatuses.Interrupted);
        reply.InterruptionCause.ShouldBe(ThreadMessageInterruptionCauses.ServiceRestart);
        reply.InterruptionDetail.ShouldBe(CliRunExecutor.ServerLostReason);
    }

    [Fact]
    public async Task ThroughTheFacade_AnInterruptedTurn_EndsTheStreamWithItsCodeAndCause()
    {
        await SeedBindingAsync();
        var facade = CreateFacade(new FixedContextHandler("ctx"));

        var chunks = await StreamThroughAsync(facade, CrashAfter("partly"), new AgentRunRequest
        {
            AgentId = AgentId, UserId = User, UserMessage = "hi"
        });

        var terminal = chunks[^1];
        terminal.FinishReason.ShouldBe(FinishReasons.Error);
        terminal.ErrorCode.ShouldBe(ErrorCodes.TurnInterrupted);
        terminal.InterruptionCause.ShouldBe(ThreadMessageInterruptionCauses.ProcessExited);
        terminal.Error.ShouldBe(ExitedWith137);
        terminal.RunId.ShouldNotBeNull();
    }

    // ---------------------------------------------------------------- continuing

    [Fact]
    public async Task Continue_StartsATurnWithThePlatformsPrompt_StoredAsAContinuation_AndTheAgentIsToldWhereTheTurnStopped()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");

        var result = await ContinueAsync(interrupted);

        result.Succeeded.ShouldBeTrue(result.Message);
        var continued = result.Data!;
        continued.ThreadId.ShouldBe(threadId);
        continued.RunId.ShouldNotBe(interrupted);

        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        runs[^1].Id.ShouldBe(continued.RunId);
        runs[^1].Prompt.ShouldBe(ChatService.ContinuationPrompt);
        runs[^1].UserMessageId.ShouldBe(continued.UserMessageId);

        var prompt = await DbContext.Set<AgentThreadMessage>().AsNoTracking().SingleAsync(m => m.Id == continued.UserMessageId);
        prompt.Role.ShouldBe(MessageRole.User);
        prompt.Status.ShouldBe(ThreadMessageStatuses.Continuation, "it is the platform's prompt, not the user's message sent again");
        (await DbContext.Set<AgentThreadMessage>().AsNoTracking()
                .CountAsync(m => m.ThreadId == threadId && m.Role == MessageRole.User && m.Content == "refactor the parser"))
            .ShouldBe(1, "the user's own message is not sent again");
        (await InterruptedReplyAsync(threadId)).ContinuedAt.ShouldNotBeNull();

        // The continuing turn does not resume the cut-off session and is told what the interrupted turn had done
        await ClaimAsync(continued.RunId);
        var adapter = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "Finished the parser" }]);
        await CreateExecutor(adapter).ExecuteAsync(continued.RunId, CancellationToken.None).WaitAsync(TestTimeout);
        var launched = adapter.Contexts.ShouldHaveSingleItem();
        launched.Prompt.ShouldContain(ChatService.ContinuationPrompt);
        launched.TurnContext.ShouldNotBeNull().ShouldContain("the previous turn was interrupted");
        launched.TurnContext.ShouldContain("refactor the parser");
        launched.TurnContext.ShouldContain("Renamed the tokenizer");
        launched.ResumeSessionId.ShouldBeNull("the interrupted turn's session stopped half way");
    }

    [Fact]
    public async Task Continue_Twice_TheSecondIsRefused_AndStartsNothing()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");
        (await ContinueAsync(interrupted)).Succeeded.ShouldBeTrue();

        var again = await ContinueAsync(interrupted);

        again.Succeeded.ShouldBeFalse();
        again.Code.ShouldBe(409);
        again.ErrorCode.ShouldBe(ErrorCodes.TurnNotContinuable);
        (await RunsAsync(threadId)).Count.ShouldBe(2, "one interruption is continued once");
    }

    [Fact]
    public async Task Continue_AfterTheContinuingTurnEnded_IsStillRefused()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");
        var continued = (await ContinueAsync(interrupted)).Data!;
        await ClaimAsync(continued.RunId);
        await CreateExecutor(new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "done" }]))
            .ExecuteAsync(continued.RunId, CancellationToken.None).WaitAsync(TestTimeout);

        var again = await ContinueAsync(interrupted);

        again.ErrorCode.ShouldBe(ErrorCodes.TurnNotContinuable);
        (await RunsAsync(threadId)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Regenerate_OfTheContinuingTurn_AsksThePlatformsPromptAgain_StillAsAContinuation()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");
        var continued = (await ContinueAsync(interrupted)).Data!;
        await ClaimAsync(continued.RunId);
        await CreateExecutor(new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "done" }]))
            .ExecuteAsync(continued.RunId, CancellationToken.None).WaitAsync(TestTimeout);

        using (var scope = ServiceProvider.CreateScope())
        {
            var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
            await foreach (var evt in chat.ChatStreamingAsync(new ChatRequestDto { AgentId = AgentId, ThreadId = threadId, UserId = User, Regenerate = true }))
            {
                if (evt.EventType == RunStreamEventTypes.RunStarted) break;
            }
        }

        var asked = await ReadAsync(db => db.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User).OrderBy(m => m.Order).ToListAsync());
        asked.Count.ShouldBe(2);
        asked[0].Content.ShouldBe("refactor the parser");
        asked[1].Content.ShouldBe(ChatService.ContinuationPrompt);
        asked[1].Status.ShouldBe(ThreadMessageStatuses.Continuation, "asking again does not turn the platform's prompt into the user's words");
    }

    [Fact]
    public async Task Continue_AfterTheConversationMovedOn_IsRefused()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");
        var next = await StartTurnOnAsync(threadId, "never mind, do the docs");
        await ClaimAsync(next);
        await CreateExecutor(new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "docs done" }]))
            .ExecuteAsync(next, CancellationToken.None).WaitAsync(TestTimeout);

        var result = await ContinueAsync(interrupted);

        result.Code.ShouldBe(409);
        result.ErrorCode.ShouldBe(ErrorCodes.TurnNotContinuable);
        (await InterruptedReplyAsync(threadId)).ContinuedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Continue_WhileATurnRuns_IsRefused()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");
        DbContext.Set<CliRun>().Add(new CliRun
        {
            AgentId = AgentId, CliRuntimeId = RuntimeId, ThreadId = threadId, Status = CliRunStatus.Queued, Prompt = "elsewhere",
            CreatorId = User
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var result = await ContinueAsync(interrupted);

        result.Code.ShouldBe(409);
        result.ErrorCode.ShouldBe(ErrorCodes.ThreadRunInProgress);
        (await InterruptedReplyAsync(threadId)).ContinuedAt.ShouldBeNull();
    }

    /// <summary>
    /// Messages queued while the turn ran are held when it is interrupted. Continuing is refused until they are sent or
    /// removed: sending them starts a turn that is told where the interrupted one stopped, and two such turns do not run side by side.
    /// </summary>
    [Fact]
    public async Task Continue_WithMessagesHeldInTheQueue_IsRefused()
    {
        var threadId = await SeedThreadAsync();
        var runId = await StartTurnOnAsync(threadId, "refactor the parser");
        using (var scope = ServiceProvider.CreateScope())
        {
            var queued = await scope.ServiceProvider.GetRequiredService<IChatQueueService>()
                .AddAsync(threadId, User, new QueueMessageRequestDto { Text = "and run the tests" });
            queued.Succeeded.ShouldBeTrue(queued.Message);
        }

        await ClaimAsync(runId);
        await CreateExecutor(CrashAfter("Renamed the tokenizer")).ExecuteAsync(runId, CancellationToken.None).WaitAsync(TestTimeout);
        await new ChatQueueRunFinishedHandler(ServiceProvider.GetRequiredService<IServiceScopeFactory>()).HandleAsync(Finished[^1]);

        var result = await ContinueAsync(runId);

        result.Code.ShouldBe(409);
        result.ErrorCode.ShouldBe(ErrorCodes.ThreadQueueNotEmpty);
        (await RunsAsync(threadId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Continue_OfSomeoneElsesTurn_IsNotFound()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");

        var result = await ContinueAsync(interrupted, SomeoneElse);

        result.Code.ShouldBe(404);
        result.ErrorCode.ShouldBe(ErrorCodes.ChatRunNotFound);
        (await InterruptedReplyAsync(threadId)).ContinuedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Continue_OfATurnThatWasNotInterrupted_IsNotFound()
    {
        var threadId = await SeedThreadAsync();
        var runId = await StartTurnOnAsync(threadId, "hello");
        await ClaimAsync(runId);
        await CreateExecutor(new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "hi" }]))
            .ExecuteAsync(runId, CancellationToken.None).WaitAsync(TestTimeout);

        var result = await ContinueAsync(runId);

        result.Code.ShouldBe(404);
        (await RunsAsync(threadId)).Count.ShouldBe(1);
    }

    /// <summary>The continuing turn is refused while it is prepared (a model the user may not use): the interruption stays continuable.</summary>
    [Fact]
    public async Task Continue_WhenTheNewTurnIsRefused_LeavesTheTurnContinuable()
    {
        var (threadId, interrupted) = await InterruptedTurnAsync("refactor the parser", "Renamed the tokenizer");

        var refused = await ContinueAsync(interrupted, request: new ContinueRunRequestDto { Model = ForbiddenModel });

        refused.Code.ShouldBe(403);
        refused.ErrorCode.ShouldBe(ErrorCodes.ModelNotAllowed);
        (await InterruptedReplyAsync(threadId)).ContinuedAt.ShouldBeNull();
        (await RunsAsync(threadId)).Count.ShouldBe(1);

        (await ContinueAsync(interrupted)).Succeeded.ShouldBeTrue("it can still be continued");
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>The CLI writes <paramref name="text"/> and then its process exits with code 137.</summary>
    private static ScriptedAdapter CrashAfter(string text)
        => new([new CliAgentEvent { Type = CliAgentEventType.Text, Content = text }],
            status: CliRunStatus.Failed, failureReason: CliRunFailureReason.ProcessCrashed, error: ExitedWith137);

    /// <summary>A turn asked through the chat service whose CLI process exits after writing <paramref name="written"/>.</summary>
    private async Task<(Guid ThreadId, Guid RunId)> InterruptedTurnAsync(string question, string written)
    {
        var threadId = await SeedThreadAsync();
        var runId = await StartTurnOnAsync(threadId, question);
        await ClaimAsync(runId);
        await CreateExecutor(CrashAfter(written)).ExecuteAsync(runId, CancellationToken.None).WaitAsync(TestTimeout);
        (await ReloadRunAsync(runId)).FailureReason.ShouldBe(CliRunFailureReason.Interrupted);
        return (threadId, runId);
    }

    private async Task<Guid> StartTurnOnAsync(Guid threadId, string text)
    {
        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
        await foreach (var evt in chat.ChatStreamingAsync(new ChatRequestDto { AgentId = AgentId, ThreadId = threadId, UserId = User, Message = text }))
        {
            if (evt.EventType == RunStreamEventTypes.RunStarted)
            {
                return evt.RunId!.Value;
            }
        }

        throw new InvalidOperationException("The turn did not start.");
    }

    private async Task<Result<ContinuedRunDto>> ContinueAsync(Guid runId, Guid? userId = null, ContinueRunRequestDto? request = null)
    {
        using var scope = ServiceProvider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IChatService>().ContinueRunAsync(runId, userId ?? User, request);
    }

    private async Task<AgentThreadMessage> ReplyAsync(Guid threadId)
        => await ReadAsync(db => db.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.Role == MessageRole.Assistant));

    private async Task<AgentThreadMessage> InterruptedReplyAsync(Guid threadId)
        => await ReadAsync(db => db.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.Status == ThreadMessageStatuses.Interrupted));

    private Task<List<CliRun>> RunsAsync(Guid threadId)
        => ReadAsync(db => db.Set<CliRun>().AsNoTracking().IgnoreQueryFilters()
            .Where(r => r.ThreadId == threadId).OrderBy(r => r.CreationTime).ThenBy(r => r.Id).ToListAsync());

    private async Task<T> ReadAsync<T>(Func<CliChatDbContext, Task<T>> read)
    {
        using var scope = ServiceProvider.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<CliChatDbContext>());
    }
}
