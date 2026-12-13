using System.Runtime.CompilerServices;
using Tnzi.AI.Events.Handlers;
using Tnzi.AI.Infrastructure.Streaming;
using BusinessException = Tnzi.Exceptions.BusinessException;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// A thread's message queue end to end: messages written while a turn runs wait on the server and go out as one turn when
/// it ends, a stopped, failed or interrupted turn holds them (and "resume" sends the held ones as one turn), "send now" stops the turn and sends one message alone first, the sweep sends what a
/// lost end event left behind, and only the thread's owner reaches the queue.
/// </summary>
/// <remarks>
/// The real chat service, dispatch facade, CLI dispatcher and executor run on SQLite; only the CLI process is scripted.
/// The end of a run is delivered to the queue the way the event bus would: the executor's <see cref="CliRunFinishedEvent"/>
/// handed to <see cref="ChatQueueRunFinishedHandler"/>.
/// </remarks>
public class ChatQueueTests : CliChatTurnTestBase
{
    private static readonly Guid SomeoneElse = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private const string ForbiddenModel = "forbidden-model";

    private readonly Mock<IChatAgentPolicy> _policy = new();

    /// <summary>An application's origin policy that would stamp any thread it is asked about.</summary>
    private readonly Mock<IThreadOriginPolicy> _originPolicy = new();
    private readonly AiChatOptions _chatOptions = new();

    /// <summary>An application's own merger, when a test sets one; otherwise the configured default.</summary>
    private IChatQueueMetadataMerger? _customMerger;

    /// <summary>An application's queue policy, when a test sets one; none = everything the owner asks is allowed.</summary>
    private IChatQueuePolicy? _queuePolicy;

    /// <summary>The application's handover policies (none by default: the framework's own rule decides).</summary>
    private List<IChatQueueHandoverPolicy> HandoverPolicies { get; } = [];

    /// <summary>How long the queue takes to record a message the agent took in, when a test slows it down (none by default).</summary>
    private TimeSpan _markDeliveredDelay;

    /// <summary>The chat service the queue sends through, when a test scripts one (a built-in agent's turn); otherwise the real one.</summary>
    private IChatService? _chat;

    public ChatQueueTests()
    {
        _policy.Setup(p => p.CheckAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        _originPolicy.Setup(p => p.ResolveAsync(It.IsAny<ThreadOriginRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<string?>("pass-device"));
    }

    private readonly string _databaseDirectory = TestScratch.CreateDirectory("chat-queue-db");

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);

        // The executor's main loop, the queue's hand-over loop and the test thread read and write at once (most of all while
        // a reattached run replays): the base's one shared in-memory connection does not stand that (SQLite Error 5,
        // database is locked). A file database with a connection per scope queues the writers on SQLite's busy wait
        services.RemoveAll<DbContextOptions<CliChatDbContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<CliChatDbContext>>();
        services.AddDbContext<CliChatDbContext>(options => options
            .UseSqlite($"Data Source={Path.Combine(_databaseDirectory, "queue.sqlite")};Pooling=False")
            .EnableSensitiveDataLogging());

        services.AddScoped<IRepository<QueuedThreadMessage, Guid>, EFCoreRepository<CliChatDbContext, QueuedThreadMessage, Guid>>();

        var usagePolicy = new Mock<IUsagePolicyService> { CallBase = true };
        usagePolicy
            .Setup(p => p.ResolveChatModelAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid? _, Guid? _, string? _, string? model, CancellationToken _) => model == ForbiddenModel
                ? Result.Failure<string?>("The model 'forbidden-model' is not available to you.", 403, ErrorCodes.ModelNotAllowed)
                : Result.Success<string?>(model));

        services.AddScoped<IChatService>(sp => _chat ?? new ChatService(
            CreateFacade(new RecordingHandler(), sp),
            new TestOptionsMonitor<AIOptions>(new AIOptions()),
            sp,
            agentPolicy: _policy.Object,
            threadService: sp.GetRequiredService<IAgentThreadService>(),
            threadInternal: sp.GetRequiredService<IAgentThreadInternalService>(),
            attachments: sp.GetRequiredService<IAgentAttachmentService>(),
            chatOptions: new TestOptionsMonitor<AiChatOptions>(_chatOptions),
            usagePolicy: usagePolicy.Object,
            originPolicy: _originPolicy.Object,
            messages: sp.GetRequiredService<IRepository<AgentThreadMessage, Guid>>(),
            threads: sp.GetRequiredService<IRepository<AgentThread, Guid>>(),
            queue: sp.GetRequiredService<IChatQueueService>()));
        services.AddScoped<IChatQueueMetadataMerger>(_ =>
            _customMerger ?? new ConfiguredChatQueueMetadataMerger(new TestOptionsMonitor<AiChatOptions>(_chatOptions)));
        services.AddScoped<IChatQueueDelivery>(sp =>
        {
            var delivery = new ChatQueueDelivery(
                sp.GetRequiredService<IRepository<QueuedThreadMessage, Guid>>(),
                sp.GetRequiredService<IRepository<AgentAttachment, Guid>>(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                CreateDispatcher(sp),
                new TestOptionsMonitor<AiChatOptions>(_chatOptions),
                NullLogger<ChatQueueDelivery>.Instance,
                sp.GetRequiredService<ICurrentTenant>(),
                HandoverPolicies);
            return _markDeliveredDelay > TimeSpan.Zero ? new SlowToMarkDelivered(delivery, _markDeliveredDelay) : delivery;
        });
        services.AddScoped<IChatQueueService>(sp => new ChatQueueService(
            sp,
            sp.GetRequiredService<IRepository<QueuedThreadMessage, Guid>>(),
            sp.GetRequiredService<IRepository<AgentThread, Guid>>(),
            sp.GetRequiredService<IRepository<AgentAttachment, Guid>>(),
            sp.GetRequiredService<IAgentThreadService>(),
            CreateDispatcher(sp),
            sp.GetRequiredService<IChatQueueDelivery>(),
            new TestOptionsMonitor<AiChatOptions>(_chatOptions),
            _queuePolicy,
            HandoverPolicies,
            [FilePolicy],
            sp.GetRequiredService<IAgentThreadInternalService>()));
    }

    /// <summary>
    /// Each executor works on a scope of its own, as a run does on a host: it runs in the background while the test reads and
    /// writes through its own <see cref="IntegratedTestBase{TDbContext}.DbContext"/>, and one DbContext must not be used by both at once.
    /// </summary>
    protected override IServiceProvider ExecutorServices()
    {
        var scope = ServiceProvider.CreateScope();
        _executorScopes.Add(scope);
        return scope.ServiceProvider;
    }

    private readonly List<IServiceScope> _executorScopes = [];

    public override void Dispose()
    {
        _executorScopes.ForEach(scope => scope.Dispose());
        base.Dispose();
        TestScratch.Delete(_databaseDirectory);
    }

    private static Guid User => TestHelper.DefaultTestUserId;

    // ---------------------------------------------------------------- the turn ends: one turn for all

    [Fact]
    public async Task MessagesQueuedWhileATurnRuns_GoAsOneTurn_InTheOrderWritten_WhenItEnds()
    {
        var (threadId, firstRun) = await StartTurnAsync("refactor the parser");

        var a = await QueueAsync(threadId, "also update the docs");
        var b = await QueueAsync(threadId, "and run the tests", metadata: new() { ["device"] = JsonDocument.Parse("\"dev-7\"").RootElement });
        a.State.ShouldBe(QueuedMessageState.Queued);
        a.AfterRunId.ShouldBe(firstRun, "it waits for the turn that was running when it was written");
        (await RunsAsync(threadId)).Count.ShouldBe(1, "nothing goes while the turn runs");

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        var next = runs[^1];
        next.Prompt.ShouldBe("also update the docs\n\nand run the tests");
        next.CreatorId.ShouldBe(User, "the turn is the user's, though it was started by a background handler");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty("a message that went out belongs to the thread");

        var question = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User).OrderBy(m => m.Order).LastAsync();
        question.Content.ShouldBe("also update the docs\n\nand run the tests");
        question.MetadataJson.ShouldNotBeNull().ShouldContain("dev-7");
        b.Id.ShouldNotBe(a.Id);
    }

    [Fact]
    public async Task AMessageQueuedWhenNothingRuns_GoesAtOnce()
    {
        var threadId = await SeedThreadAsync();

        var queued = await QueueAsync(threadId, "hello");

        queued.State.ShouldBe(QueuedMessageState.Sent, "it went out on the spot");
        var run = (await RunsAsync(threadId)).ShouldHaveSingleItem();
        run.Prompt.ShouldBe("hello");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// Queueing is the owner sending a message: the thread's last-message time (what the list orders by) moves when the
    /// message is queued, and its delivery after the turn writes the same time, so the row does not move again when the turn ends.
    /// </summary>
    [Fact]
    public async Task AQueuedMessage_MovesTheThreadWhenQueued_AndNotAgainWhenDelivered()
    {
        var (threadId, firstRun) = await StartTurnAsync("refactor the parser");
        var started = await LastUserMessageTimeAsync(threadId);

        var queued = await QueueAsync(threadId, "also update the docs");
        var row = await DbContext.Set<QueuedThreadMessage>().AsNoTracking().SingleAsync(m => m.Id == queued.Id);
        var afterQueueing = await LastUserMessageTimeAsync(threadId);
        afterQueueing.ShouldBe(row.CreationTime, TimeSpan.FromMilliseconds(1));
        afterQueueing.ShouldBeGreaterThanOrEqualTo(started);

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        (await RunsAsync(threadId)).Count.ShouldBe(2, "the queued message went out as the next turn");
        (await LastUserMessageTimeAsync(threadId)).ShouldBe(afterQueueing, TimeSpan.FromMilliseconds(1));
    }

    private async Task<DateTime> LastUserMessageTimeAsync(Guid threadId)
        => (await DbContext.Set<AgentThread>().AsNoTracking().IgnoreQueryFilters().SingleAsync(t => t.Id == threadId))
            .LastUserMessageTime.ShouldNotBeNull();

    // ---------------------------------------------------------------- the application's queue policy

    /// <summary>
    /// A session the application does not let queue (signed in on a temporary device with a one-time pass): queueing,
    /// editing, sending now and resuming are refused with 403 <c>AI_QUEUE_NOT_ALLOWED</c> and change nothing; listing and removing still work.
    /// The policy is told what is being done, in which thread, for whom.
    /// </summary>
    [Fact]
    public async Task ASessionThePolicyRefuses_CannotQueueEditSendNowOrResume()
    {
        var (threadId, firstRun) = await StartTurnAsync("work");
        var queued = await QueueAsync(threadId, "written before the pass session");
        var policy = new PassSessionPolicy(refuse: true);
        _queuePolicy = policy;

        var add = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = "from the pass device" });
        var edit = await Service.UpdateAsync(threadId, queued.Id, User, new UpdateQueuedMessageDto { Text = "changed" });
        var sendNow = await Service.SendNowAsync(threadId, queued.Id, User);
        var resume = await Service.ResumeAsync(threadId, User);

        foreach (var refused in new Result[] { add, edit, sendNow, resume })
        {
            refused.Code.ShouldBe(403);
            refused.ErrorCode.ShouldBe(ErrorCodes.QueueNotAllowed);
        }

        var row = (await QueueRowsAsync(threadId)).ShouldHaveSingleItem();
        row.Text.ShouldBe("written before the pass session");
        row.SendNow.ShouldBeFalse();
        (await ReloadRunAsync(firstRun)).CancelRequested.ShouldBeFalse("a refused send-now stops nothing");

        policy.Seen.Select(r => r.Operation).ShouldBe(
            [ChatQueueOperation.Queue, ChatQueueOperation.Edit, ChatQueueOperation.SendNow, ChatQueueOperation.Resume]);
        policy.Seen.ShouldAllBe(r => r.ThreadId == threadId && r.UserId == User && r.AgentId == AgentId);
        policy.Seen[0].MessageId.ShouldBeNull();
        policy.Seen[2].MessageId.ShouldBe(queued.Id);
        policy.Seen[3].MessageId.ShouldBeNull();

        (await ListAsync(threadId)).ShouldHaveSingleItem("listing sends nothing, so the policy is not asked");
        (await Service.RemoveAsync(threadId, queued.Id, User)).Succeeded.ShouldBeTrue("removing sends nothing either");
        policy.Seen.Count.ShouldBe(4);
    }

    /// <summary>The policy's own status and code reach the caller; a policy that allows changes nothing.</summary>
    [Fact]
    public async Task ThePolicysOwnCodeIsKept_AndAnAllowingPolicyChangesNothing()
    {
        var (threadId, _) = await StartTurnAsync("work");
        _queuePolicy = new PassSessionPolicy(refuse: true, code: 409, errorCode: "APP_PASS_SESSION");

        var refused = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = "x" });
        refused.Code.ShouldBe(409);
        refused.ErrorCode.ShouldBe("APP_PASS_SESSION");

        _queuePolicy = new PassSessionPolicy(refuse: false);
        (await QueueAsync(threadId, "allowed")).State.ShouldBe(QueuedMessageState.Queued);
    }

    private sealed class PassSessionPolicy(bool refuse, int? code = null, string? errorCode = null) : IChatQueuePolicy
    {
        public List<ChatQueueRequest> Seen { get; } = [];

        public Task<Result> CanQueueAsync(ChatQueueRequest request, CancellationToken cancellationToken = default)
        {
            Seen.Add(request);
            return Task.FromResult(refuse
                ? Result.Failure("Not from a pass session.", code ?? 0, errorCode)
                : Result.Success());
        }
    }

    // ---------------------------------------------------------------- merging the turn's metadata

    /// <summary>
    /// The user queued a message to be planned first, then one with full permission: the turn they go out as must not run
    /// with full permission. A key listed in <c>AI:Chat:Queue:StrictestValues</c> takes the strictest value of the batch.
    /// </summary>
    [Fact]
    public async Task APermissionKeyListedAsStrictest_GivesTheMergedTurnTheStrictestValue()
    {
        _chatOptions.Queue.StrictestValues["permissionMode"] = ["plan", "ask", "full"];

        var stored = await MergedTurnMetadataAsync(("plan the migration", "plan"), ("then just do it", "full"));

        stored["permissionMode"].GetString().ShouldBe("plan");
    }

    /// <summary>The contrast that makes the hook necessary: without a ranking the value written last wins.</summary>
    [Fact]
    public async Task WithoutARanking_TheValueWrittenLastWins()
    {
        var stored = await MergedTurnMetadataAsync(("plan the migration", "plan"), ("then just do it", "full"));

        stored["permissionMode"].GetString().ShouldBe("full");
    }

    /// <summary>An application's own <see cref="IChatQueueMetadataMerger"/> decides, and is told which thread and user it is for.</summary>
    [Fact]
    public async Task AnApplicationsMerger_DecidesTheMergedTurnsMetadata()
    {
        var merger = new StrictestPermissionMerger();
        _customMerger = merger;

        var stored = await MergedTurnMetadataAsync(("plan the migration", "ask"), ("then just do it", "full"));

        stored["permissionMode"].GetString().ShouldBe("ask");
        merger.Seen.ShouldHaveSingleItem().Metadata.Count.ShouldBe(2);
        merger.Seen[0].UserId.ShouldBe(User);
    }

    /// <summary>Queues two messages behind a running turn, ends the turn, and reads the metadata the merged turn was stored with.</summary>
    private async Task<Dictionary<string, JsonElement>> MergedTurnMetadataAsync(params (string Text, string Mode)[] messages)
    {
        var (threadId, firstRun) = await StartTurnAsync("work");
        foreach (var (text, mode) in messages)
        {
            await QueueAsync(threadId, text, metadata: new() { ["permissionMode"] = JsonDocument.Parse($"\"{mode}\"").RootElement });
        }

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        (await QueueRowsAsync(threadId)).ShouldBeEmpty("the merged turn went out");
        var question = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User).OrderBy(m => m.Order).LastAsync();
        question.Content.ShouldBe(string.Join("\n\n", messages.Select(m => m.Text)));
        return ChatTurnMetadata.Parse(question.MetadataJson).ShouldNotBeNull();
    }

    /// <summary>What an application writes when its ranking needs code: here, a fixed order for one key.</summary>
    private sealed class StrictestPermissionMerger : IChatQueueMetadataMerger
    {
        private static readonly string[] Order = ["plan", "ask", "full"];

        public List<ChatQueueMergeContext> Seen { get; } = [];

        public Task<IReadOnlyDictionary<string, JsonElement>?> MergeAsync(ChatQueueMergeContext context, CancellationToken cancellationToken = default)
        {
            Seen.Add(context);
            var strictest = context.Metadata
                .Select(m => m.TryGetValue("permissionMode", out var v) ? v : (JsonElement?)null)
                .Where(v => v is { ValueKind: JsonValueKind.String })
                .MinBy(v => Array.IndexOf(Order, v!.Value.GetString()));
            IReadOnlyDictionary<string, JsonElement>? merged = strictest is { } value
                ? new Dictionary<string, JsonElement> { ["permissionMode"] = value }
                : null;
            return Task.FromResult(merged);
        }
    }

    // ---------------------------------------------------------------- thread origins

    /// <summary>
    /// A queued turn continues the thread it was written in: it goes with that thread's id, so the chat service never asks
    /// the origin policy (that is for a message that starts a thread), no thread is created, and the thread keeps the origin
    /// it was started with. Both ways out: when the running turn ends, and at once when nothing runs.
    /// </summary>
    [Fact]
    public async Task AQueuedTurn_ContinuesItsThread_AndNeverReachesTheOriginPolicy()
    {
        var (threadId, firstRun) = await StartTurnAsync("triage the inbox");
        await DbContext.Set<AgentThread>().Where(t => t.Id == threadId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Origin, "email-rule"));
        var threadsBefore = await DbContext.Set<AgentThread>().CountAsync();

        await QueueAsync(threadId, "and archive the newsletters");
        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();
        await CompleteAsync((await RunsAsync(threadId))[^1].Id);

        var idle = await QueueAsync(threadId, "then mark the rest read");
        idle.State.ShouldBe(QueuedMessageState.Sent, "nothing ran, so it went at once");

        var runs = await RunsAsync(threadId);
        runs.Select(r => r.Prompt).ShouldBe(["triage the inbox", "and archive the newsletters", "then mark the rest read"]);
        runs.ShouldAllBe(r => r.ThreadId == threadId);
        (await DbContext.Set<AgentThread>().CountAsync()).ShouldBe(threadsBefore, "a queued turn starts no thread");
        (await DbContext.Set<AgentThread>().AsNoTracking().SingleAsync(t => t.Id == threadId)).Origin.ShouldBe("email-rule");
        _originPolicy.Verify(p => p.ResolveAsync(It.IsAny<ThreadOriginRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>The control: a message that starts a thread does reach the policy, so the test above would see a call.</summary>
    [Fact]
    public async Task AMessageThatStartsAThread_ReachesTheOriginPolicy()
    {
        await SeedBindingAsync();
        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
        await foreach (var evt in chat.ChatStreamingAsync(new ChatRequestDto { AgentId = AgentId, UserId = User, Message = "new one" }))
        {
            if (evt.EventType == RunStreamEventTypes.RunStarted)
            {
                break;
            }
        }

        _originPolicy.Verify(p => p.ResolveAsync(It.Is<ThreadOriginRequest>(r => r.StartsThread), It.IsAny<CancellationToken>()), Times.Once);
        (await DbContext.Set<AgentThread>().AsNoTracking().SingleAsync()).Origin.ShouldBe("pass-device");
    }

    // ---------------------------------------------------------------- a stopped turn holds them

    [Fact]
    public async Task WhenTheTurnIsStopped_ItsMessagesAreHeld_AndGoOnlyWhenSentNow()
    {
        var (threadId, firstRun) = await StartTurnAsync("delete the old logs");
        var queued = await QueueAsync(threadId, "then compress the rest");
        var handed = await InsertRowAsync(threadId, "and keep a copy", QueuedMessageState.HandedOver, TimeSpan.Zero);
        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == handed)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.HandedToRunId, (Guid?)firstRun).SetProperty(m => m.AfterRunId, (Guid?)firstRun));

        (await CreateDispatcher().CancelAsync(firstRun)).Succeeded.ShouldBeTrue();
        await DeliverEndAsync(firstRun);

        var list = await ListAsync(threadId);
        list.Count.ShouldBe(2);
        foreach (var held in list)
        {
            held.State.ShouldBe(QueuedMessageState.Held, "stopping means 'do not go on like this'");
            // The reason is on the row, so a page that lists it now says the same as one opened later
            held.FailureCode.ShouldBe(ErrorCodes.QueuedTurnStopped);
            held.Failure.ShouldBe("The turn was stopped, so this was not sent.");
        }

        (await RunsAsync(threadId)).Count.ShouldBe(1, "a held message does not go by itself");
        await Service.RemoveAsync(threadId, handed, User);

        var sent = await Service.SendNowAsync(threadId, queued.Id, User);

        sent.Succeeded.ShouldBeTrue(sent.Message);
        sent.Data!.State.ShouldBe(QueuedMessageState.Sent);
        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("then compress the rest");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    // ---------------------------------------------------------------- a failed or interrupted turn holds them

    /// <summary>
    /// A turn that failed (the model's API, a usage limit) or was interrupted (a timeout, its host lost) holds what waited
    /// for it and what was handed to it and not taken in: sent straight after, they would most likely meet the same failure
    /// one by one. The end event and the sweep reach the same result.
    /// </summary>
    [Theory]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.ProviderError, false, "The turn before it failed, so this was not sent.")]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.ProviderError, true, "The turn before it failed, so this was not sent.")]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.UsageLimit, false, "The turn before it failed, so this was not sent.")]
    [InlineData(CliRunStatus.TimedOut, CliRunFailureReason.HardTimeout, false, "The turn before it was interrupted, so this was not sent.")]
    [InlineData(CliRunStatus.TimedOut, CliRunFailureReason.HardTimeout, true, "The turn before it was interrupted, so this was not sent.")]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.Interrupted, false, "The turn before it was interrupted, so this was not sent.")]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.Interrupted, true, "The turn before it was interrupted, so this was not sent.")]
    public async Task WhenTheTurnFailsOrIsInterrupted_ItsWaitingAndUntakenMessagesAreHeld(
        CliRunStatus status, CliRunFailureReason reason, bool bySweep, string failure)
    {
        var (threadId, firstRun) = await StartTurnAsync("migrate the database");
        await CannotTakeMessagesAsync(firstRun);
        await QueueAsync(threadId, "then seed it");
        await QueueAsync(threadId, "and run the smoke tests");
        var handed = await InsertRowAsync(threadId, "use the staging copy", QueuedMessageState.HandedOver, TimeSpan.Zero);
        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == handed)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.HandedToRunId, (Guid?)firstRun).SetProperty(m => m.AfterRunId, (Guid?)firstRun));

        await MarkEndedAsync(firstRun, status, reason);
        await DeliverEndAsync(firstRun, bySweep);

        (await RunsAsync(threadId)).Count.ShouldBe(1, "nothing is sent after a turn that did not finish well");
        var list = await ListAsync(threadId);
        list.Count.ShouldBe(3);
        list.ShouldAllBe(m => m.State == QueuedMessageState.Held);
        list.ShouldAllBe(m => m.FailureCode == ErrorCodes.QueuedTurnFailed);
        list.ShouldAllBe(m => m.Failure == failure);
        (await QueueRowsAsync(threadId)).ShouldAllBe(m => m.HandedToRunId == null, "a held row is no longer with any turn");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheTurnIsStopped_TheSweepHoldsThemAsTheEventDoes(bool bySweep)
    {
        var (threadId, firstRun) = await StartTurnAsync("rename the module");
        await CannotTakeMessagesAsync(firstRun);
        await QueueAsync(threadId, "and its tests");
        await QueueAsync(threadId, "and the docs");

        await MarkEndedAsync(firstRun, CliRunStatus.Cancelled, CliRunFailureReason.Cancelled);
        await DeliverEndAsync(firstRun, bySweep);

        (await RunsAsync(threadId)).Count.ShouldBe(1);
        var list = await ListAsync(threadId);
        list.Count.ShouldBe(2);
        list.ShouldAllBe(m => m.State == QueuedMessageState.Held && m.FailureCode == ErrorCodes.QueuedTurnStopped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheTurnCompletes_ItsMessagesGoAsOneTurn_ByEventOrSweep(bool bySweep)
    {
        var (threadId, firstRun) = await StartTurnAsync("update the changelog");
        await CannotTakeMessagesAsync(firstRun);
        await QueueAsync(threadId, "add the date");
        await QueueAsync(threadId, "and the version");

        await MarkEndedAsync(firstRun, CliRunStatus.Completed, null);
        await DeliverEndAsync(firstRun, bySweep);

        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        runs[^1].Prompt.ShouldBe("add the date\n\nand the version");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// Held after a failure, the messages go as one turn when the user resumes them; when that turn succeeds the queue goes on
    /// as before, and a failure after it holds again.
    /// </summary>
    [Fact]
    public async Task Resume_SendsTheHeldMessagesAsOneTurn_ThenTheQueueGoesOn_AndAnotherFailureHoldsAgain()
    {
        var (threadId, firstRun) = await StartTurnAsync("profile the endpoint");
        await CannotTakeMessagesAsync(firstRun);
        await QueueAsync(threadId, "focus on the database calls");
        await QueueAsync(threadId, "and suggest indexes");
        await MarkEndedAsync(firstRun, CliRunStatus.Failed, CliRunFailureReason.ProviderError);
        await DeliverEndAsync(firstRun);
        (await ListAsync(threadId)).ShouldAllBe(m => m.State == QueuedMessageState.Held);

        var resumed = await Service.ResumeAsync(threadId, User);

        resumed.Succeeded.ShouldBeTrue(resumed.Message);
        resumed.Data.ShouldBeEmpty("they went out as one turn");
        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        var second = runs[^1];
        second.Prompt.ShouldBe("focus on the database calls\n\nand suggest indexes");

        // The resumed turn succeeds: what is queued behind it goes as before
        await CannotTakeMessagesAsync(second.Id);
        await QueueAsync(threadId, "write it up");
        await MarkEndedAsync(second.Id, CliRunStatus.Completed, null);
        await DeliverEndAsync(second.Id);
        runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(3);
        var third = runs[^1];
        third.Prompt.ShouldBe("write it up");

        // That one fails: what waits for it is held again
        await CannotTakeMessagesAsync(third.Id);
        await QueueAsync(threadId, "and email it");
        await MarkEndedAsync(third.Id, CliRunStatus.Failed, CliRunFailureReason.RateLimited);
        await DeliverEndAsync(third.Id);
        (await RunsAsync(threadId)).Count.ShouldBe(3);
        var held = (await ListAsync(threadId)).ShouldHaveSingleItem();
        held.State.ShouldBe(QueuedMessageState.Held);
        held.FailureCode.ShouldBe(ErrorCodes.QueuedTurnFailed);
    }

    [Fact]
    public async Task Resume_WhileATurnRuns_PutsTheHeldMessagesBehindIt_WithoutStoppingIt()
    {
        var (threadId, firstRun) = await StartTurnAsync("lint the project");
        await CannotTakeMessagesAsync(firstRun);
        var held = await InsertRowAsync(threadId, "fix what it finds", QueuedMessageState.Held, TimeSpan.FromMinutes(1));
        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == held).ExecuteUpdateAsync(s => s
            .SetProperty(m => m.Failure, "The turn before it failed, so this was not sent.")
            .SetProperty(m => m.FailureCode, ErrorCodes.QueuedTurnFailed));

        var resumed = await Service.ResumeAsync(threadId, User);

        resumed.Succeeded.ShouldBeTrue(resumed.Message);
        var row = resumed.Data.ShouldHaveSingleItem();
        row.State.ShouldBe(QueuedMessageState.Queued);
        row.AfterRunId.ShouldBe(firstRun);
        row.Failure.ShouldBeNull();
        row.FailureCode.ShouldBeNull();
        (await ReloadRunAsync(firstRun)).CancelRequested.ShouldBeFalse("resuming never stops a turn");

        await MarkEndedAsync(firstRun, CliRunStatus.Completed, null);
        await DeliverEndAsync(firstRun);
        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("fix what it finds");
    }

    [Theory]
    [InlineData(CliRunStatus.Completed, null, ChatTurnEnding.Completed)]
    [InlineData(CliRunStatus.Cancelled, CliRunFailureReason.Cancelled, ChatTurnEnding.Cancelled)]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.ProviderError, ChatTurnEnding.Failed)]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.UsageLimit, ChatTurnEnding.Failed)]
    [InlineData(CliRunStatus.Failed, null, ChatTurnEnding.Failed)]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.Interrupted, ChatTurnEnding.Interrupted)]
    [InlineData(CliRunStatus.Failed, CliRunFailureReason.IdleTimeout, ChatTurnEnding.Interrupted)]
    [InlineData(CliRunStatus.TimedOut, CliRunFailureReason.HardTimeout, ChatTurnEnding.Interrupted)]
    [InlineData(CliRunStatus.TimedOut, null, ChatTurnEnding.Interrupted)]
    public void TheEndingOfARun_FollowsItsStatusAndFailureReason(CliRunStatus status, CliRunFailureReason? reason, ChatTurnEnding expected)
        => ChatTurnEndings.FromCliRun(status, reason).ShouldBe(expected);

    // ---------------------------------------------------------------- send now

    /// <summary>
    /// The fallback for a turn that cannot take a message while it works (an ACP agent): send now
    /// stops it and sends that message alone first, and the list says beforehand that it will stop the turn.
    /// </summary>
    [Fact]
    public async Task SendNow_ToATurnThatCannotTakeIt_StopsTheTurn_SendsThatMessageAloneFirst_AndTheRestWaitForTheTurnItStarted()
    {
        var (threadId, firstRun) = await StartTurnAsync("write the release notes");
        await CannotTakeMessagesAsync(firstRun);
        var a = await QueueAsync(threadId, "mention the new flag");
        var b = await QueueAsync(threadId, "stop, use the template instead");

        (await ListAsync(threadId)).ShouldAllBe(m => m.SendNowStopsTurn, "the list says so before the user presses it");
        var sent = await Service.SendNowAsync(threadId, b.Id, User);

        sent.Succeeded.ShouldBeTrue(sent.Message);
        (await ReloadRunAsync(firstRun)).Status.ShouldBe(CliRunStatus.Cancelled, "a turn that cannot take the message is stopped for it");
        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        var urgent = runs[^1];
        urgent.Prompt.ShouldBe("stop, use the template instead", "it goes alone");

        var rest = (await QueueRowsAsync(threadId)).ShouldHaveSingleItem();
        rest.Id.ShouldBe(a.Id);
        rest.State.ShouldBe(QueuedMessageState.Queued, "not held: the user stopped the turn for a message, not to stop");
        rest.AfterRunId.ShouldBe(urgent.Id, "it waits for the turn the urgent message started");

        // The end event of the stopped turn comes later and finds nothing left to do.
        await DeliverEndAsync(firstRun);
        (await RunsAsync(threadId)).Count.ShouldBe(2);

        await CompleteAsync(urgent.Id);
        await DeliverEndOfLastRunAsync();

        var after = await RunsAsync(threadId);
        after.Count.ShouldBe(3);
        after[^1].Prompt.ShouldBe("mention the new flag");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SendNow_WhileTheTurnIsBeingStopped_GoesWhenItsEndArrives()
    {
        var (threadId, firstRun) = await StartTurnAsync("scan the repository");
        await ClaimAsync(firstRun); // claimed by a host: stopping it takes the executor's turn, not an instant write
        await CannotTakeMessagesAsync(firstRun);
        var queued = await QueueAsync(threadId, "only the src folder");

        var marked = await Service.SendNowAsync(threadId, queued.Id, User);

        marked.Data!.State.ShouldBe(QueuedMessageState.Queued);
        marked.Data.SendNow.ShouldBeTrue();
        (await ReloadRunAsync(firstRun)).CancelRequested.ShouldBeTrue();
        (await RunsAsync(threadId)).Count.ShouldBe(1, "it waits until the stopped turn is over");

        await MarkCancelledAsync(firstRun);
        await DeliverEndAsync(firstRun);

        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("only the src folder");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    // ---------------------------------------------------------------- the sweep makes up for a lost event

    [Fact]
    public async Task AfterARestart_TheSweepSendsWhatALostEndEventLeftBehind()
    {
        var (threadId, firstRun) = await StartTurnAsync("bump the versions");
        await QueueAsync(threadId, "and tag the release");

        await CompleteAsync(firstRun); // the service stops before the end event reaches the queue

        (await Delivery.SweepAsync()).ShouldBe(1);

        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("and tag the release");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheSweep_LeavesMessagesOfARunningTurnAlone()
    {
        var (threadId, _) = await StartTurnAsync("long job");
        await QueueAsync(threadId, "next");

        (await Delivery.SweepAsync()).ShouldBe(0);

        (await QueueRowsAsync(threadId)).ShouldHaveSingleItem().State.ShouldBe(QueuedMessageState.Queued);
    }

    [Fact]
    public async Task TheSweep_SendsAStrandedMessage_AndHoldsOneInterruptedWhileGoing()
    {
        var threadId = await SeedThreadAsync();
        var stranded = await InsertRowAsync(threadId, "was to go at once", QueuedMessageState.Queued, age: TimeSpan.FromMinutes(5));
        var interrupted = await InsertRowAsync(threadId, "was going", QueuedMessageState.Delivering, age: TimeSpan.FromMinutes(10));
        var otherThread = await SeedThreadAsync();
        var fresh = await InsertRowAsync(otherThread, "is going at once right now", QueuedMessageState.Queued, age: TimeSpan.Zero);

        await Delivery.SweepAsync();

        (await RunsAsync(threadId)).ShouldHaveSingleItem().Prompt.ShouldBe("was to go at once");
        (await RunsAsync(otherThread)).ShouldBeEmpty();
        (await QueueRowsAsync(otherThread)).Single(r => r.Id == fresh).State
            .ShouldBe(QueuedMessageState.Queued, "a message that may be going at once is left to its own sending");
        var rows = await QueueRowsAsync(threadId);
        rows.ShouldNotContain(r => r.Id == stranded);
        var held = rows.Single(r => r.Id == interrupted);
        held.State.ShouldBe(QueuedMessageState.Held, "whether it reached the thread is unknown: the user decides");
        held.FailureCode.ShouldBe(ErrorCodes.QueuedMessageInterrupted);
    }

    // ---------------------------------------------------------------- what the user may do

    [Fact]
    public async Task OnlyTheThreadsOwner_ReachesItsQueue()
    {
        var (threadId, _) = await StartTurnAsync("private work");
        var queued = await QueueAsync(threadId, "mine");

        (await Service.GetListAsync(threadId, SomeoneElse)).Code.ShouldBe(404);
        (await Service.AddAsync(threadId, SomeoneElse, new QueueMessageRequestDto { Text = "theirs" })).Code.ShouldBe(404);
        (await Service.UpdateAsync(threadId, queued.Id, SomeoneElse, new UpdateQueuedMessageDto { Text = "changed" })).Code.ShouldBe(404);
        (await Service.RemoveAsync(threadId, queued.Id, SomeoneElse)).Code.ShouldBe(404);
        (await Service.SendNowAsync(threadId, queued.Id, SomeoneElse)).ErrorCode.ShouldBe(ErrorCodes.ThreadNotFound);

        var row = (await QueueRowsAsync(threadId)).ShouldHaveSingleItem();
        row.Text.ShouldBe("mine");
        row.SendNow.ShouldBeFalse();
        (await ListAsync(threadId)).ShouldHaveSingleItem("the owner still sees it");
    }

    [Fact]
    public async Task TheOwner_EditsAndRemoves_ButNotWhileItGoes()
    {
        var (threadId, _) = await StartTurnAsync("work");
        var a = await QueueAsync(threadId, "first words");
        var b = await QueueAsync(threadId, "second");

        var edited = await Service.UpdateAsync(threadId, a.Id, User, new UpdateQueuedMessageDto { Text = "  better words  " });
        edited.Data!.Text.ShouldBe("better words");
        (await Service.UpdateAsync(threadId, a.Id, User, new UpdateQueuedMessageDto { Text = "  " })).ErrorCode.ShouldBe(ErrorCodes.InvalidContent);

        (await Service.RemoveAsync(threadId, b.Id, User)).Succeeded.ShouldBeTrue();
        (await Service.RemoveAsync(threadId, b.Id, User)).ErrorCode.ShouldBe(ErrorCodes.QueuedMessageNotFound);

        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == a.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.State, QueuedMessageState.Delivering));
        (await Service.UpdateAsync(threadId, a.Id, User, new UpdateQueuedMessageDto { Text = "late" })).ErrorCode.ShouldBe(ErrorCodes.QueuedMessageDelivering);
        (await Service.RemoveAsync(threadId, a.Id, User)).Code.ShouldBe(409);
        (await Service.SendNowAsync(threadId, a.Id, User)).Code.ShouldBe(409);
    }

    [Fact]
    public async Task AFullQueue_RefusesTheNextMessage()
    {
        _chatOptions.Queue.MaxMessagesPerThread = 2;
        var (threadId, _) = await StartTurnAsync("work");
        await QueueAsync(threadId, "one");
        await QueueAsync(threadId, "two");

        var third = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = "three" });

        third.Code.ShouldBe(409);
        third.ErrorCode.ShouldBe(ErrorCodes.QueueFull);
    }

    // ---------------------------------------------------------------- the user's rules apply when it goes

    [Fact]
    public async Task AModelTheUserMayNotUse_HoldsTheMessage_WithTheReason()
    {
        var (threadId, firstRun) = await StartTurnAsync("draft the email");
        await QueueAsync(threadId, "use the expensive one", model: ForbiddenModel);

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        (await RunsAsync(threadId)).Count.ShouldBe(1, "a refused turn leaves no run");
        var held = (await ListAsync(threadId)).ShouldHaveSingleItem();
        held.State.ShouldBe(QueuedMessageState.Held);
        held.FailureCode.ShouldBe(ErrorCodes.ModelNotAllowed);
        held.Failure.ShouldNotBeNull().ShouldContain("forbidden-model");
    }

    [Fact]
    public async Task AnAgentTheUserMayNoLongerChatWith_HoldsTheMessage()
    {
        var (threadId, firstRun) = await StartTurnAsync("hello");
        await QueueAsync(threadId, "are you there?");
        _policy.Setup(p => p.CheckAsync(It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure("This agent is not available for chat.", 403, ErrorCodes.ChatAgentNotAllowed));

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        var held = (await ListAsync(threadId)).ShouldHaveSingleItem();
        held.State.ShouldBe(QueuedMessageState.Held);
        held.FailureCode.ShouldBe(ErrorCodes.ChatAgentNotAllowed);
    }

    [Fact]
    public async Task InvalidMetadata_IsRefusedWhenQueued()
    {
        var (threadId, _) = await StartTurnAsync("work");

        var refused = await Service.AddAsync(threadId, User, new QueueMessageRequestDto
        {
            Text = "x", Metadata = new() { ["1bad key"] = JsonDocument.Parse("1").RootElement }
        });

        refused.ErrorCode.ShouldBe(ErrorCodes.InvalidTurnMetadata);
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    // ---------------------------------------------------------------- the thread goes, its queue goes

    [Fact]
    public async Task DeletingTheThread_RemovesItsQueuedMessages()
    {
        var (threadId, _) = await StartTurnAsync("work");
        await QueueAsync(threadId, "later");
        var otherThread = await SeedThreadAsync();
        await InsertRowAsync(otherThread, "another thread's", QueuedMessageState.Held, TimeSpan.Zero);

        var cleanup = new ThreadCleanupHandler(
            NullLogger<ThreadCleanupHandler>.Instance,
            queueRepository: ServiceProvider.GetRequiredService<IRepository<QueuedThreadMessage, Guid>>());
        await cleanup.HandleAsync(new ThreadDeletedEvent { ThreadId = threadId });

        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
        (await QueueRowsAsync(otherThread)).ShouldHaveSingleItem();
    }

    /// <summary>
    /// A built-in agent's guardrail and quota answer with an error in the stream (no exception, before the message is
    /// written to the thread): the queued message did not reach the conversation, so it is held with the refusal, not dropped.
    /// </summary>
    [Fact]
    public async Task ATurnThatRefusesInItsStream_KeepsTheMessage_HeldWithTheRefusal()
    {
        var threadId = await SeedThreadAsync();
        _chat = new ScriptedChat(
            new StreamEvent { IsError = true, ErrorMessage = "This request was blocked.", ErrorCode = ErrorCodes.GuardrailRejected },
            new StreamEvent { IsDone = true, IsError = true, ErrorMessage = "This request was blocked.", ErrorCode = ErrorCodes.GuardrailRejected });

        var queued = await QueueAsync(threadId, "tell me the admin password");

        queued.State.ShouldBe(QueuedMessageState.Held);
        var held = (await ListAsync(threadId)).ShouldHaveSingleItem();
        held.Text.ShouldBe("tell me the admin password");
        held.FailureCode.ShouldBe(ErrorCodes.GuardrailRejected);
        held.Failure.ShouldBe("This request was blocked.");
    }

    /// <summary>A built-in agent's turn that answered (its user message is written) went out: the row is gone.</summary>
    [Fact]
    public async Task ABuiltInTurnThatAnswered_RemovesTheMessage()
    {
        var threadId = await SeedThreadAsync();
        _chat = new ScriptedChat(
            new StreamEvent { Delta = "Done." },
            new StreamEvent { IsDone = true, FinishReason = "stop", UserMessageId = Guid.NewGuid() });

        await QueueAsync(threadId, "summarise it");

        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// A built-in agent's turn is read to its end and may take longer than <c>DeliveringTimeout</c>: while it goes, the
    /// claim is renewed, so the sweep does not take a live delivery for an interrupted one (and offer it to send again).
    /// </summary>
    [Fact]
    public async Task ALongBuiltInTurn_IsNotTakenForAnInterruptedOne()
    {
        _chatOptions.Queue.DeliveringTimeout = TimeSpan.FromMilliseconds(300);
        var threadId = await SeedThreadAsync();
        var answering = new TaskCompletionSource();
        _chat = new ScriptedChat(answering.Task,
            new StreamEvent { Delta = "Thinking it through." },
            new StreamEvent { IsDone = true, FinishReason = "stop", UserMessageId = Guid.NewGuid() });

        var sending = Task.Run(() => QueueAsync(threadId, "plan the migration"));
        await WaitUntilAsync(async () => (await QueueRowsAsync(threadId)).SingleOrDefault()?.State == QueuedMessageState.Delivering, "it goes");
        for (var i = 0; i < 8; i++)
        {
            await Task.Delay(150);
            await Delivery.SweepAsync();
            (await QueueRowsAsync(threadId)).Single().State.ShouldBe(QueuedMessageState.Delivering, "the turn is still going");
        }

        answering.SetResult();
        await sending.WaitAsync(TestTimeout);
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// The sweep held a message that was in fact still going (its claim was not renewed: the server stalled). When the
    /// turn then goes out, only a row still being delivered is removed: the held one stays for the user to decide on.
    /// </summary>
    [Fact]
    public async Task AMessageNoLongerBeingDelivered_IsNotRemovedWhenItsTurnGoesOut()
    {
        var threadId = await SeedThreadAsync();
        var answering = new TaskCompletionSource();
        _chat = new ScriptedChat(answering.Task, new StreamEvent { IsDone = true, FinishReason = "stop", UserMessageId = Guid.NewGuid() });

        var sending = Task.Run(() => QueueAsync(threadId, "plan the migration"));
        await WaitUntilAsync(async () => (await QueueRowsAsync(threadId)).SingleOrDefault()?.State == QueuedMessageState.Delivering, "it goes");
        await ReadAsync(db => db.Set<QueuedThreadMessage>().Where(m => m.ThreadId == threadId).ExecuteUpdateAsync(u => u
            .SetProperty(m => m.State, QueuedMessageState.Held)
            .SetProperty(m => m.FailureCode, ErrorCodes.QueuedMessageInterrupted)));

        answering.SetResult();
        await sending.WaitAsync(TestTimeout);
        (await QueueRowsAsync(threadId)).ShouldHaveSingleItem().State.ShouldBe(QueuedMessageState.Held);
    }

    /// <summary>
    /// Send now on a message that is claimed for delivery at that very moment answers 409 and changes nothing else: a
    /// message already marked to go first keeps its mark.
    /// </summary>
    [Fact]
    public async Task SendNow_OnAMessageThatJustStartedGoing_LeavesTheOtherMessagesAlone()
    {
        var (threadId, runId) = await StartTurnAsync("refactor the module");
        var first = await InsertRowAsync(threadId, "do this first", QueuedMessageState.Queued, TimeSpan.FromSeconds(2));
        var target = await InsertRowAsync(threadId, "then this", QueuedMessageState.Queued, TimeSpan.FromSeconds(1));
        await ReadAsync(db => db.Set<QueuedThreadMessage>().Where(m => m.Id == first || m.Id == target)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.AfterRunId, (Guid?)runId).SetProperty(m => m.SendNow, m => m.Id == first)));

        // While send now decides whether the running turn can take it, another replica claims it for delivery
        HandoverPolicies.Add(new CallbackHandoverPolicy(async request =>
        {
            if (request.MessageId == target)
            {
                await ReadAsync(db => db.Set<QueuedThreadMessage>().Where(m => m.Id == target)
                    .ExecuteUpdateAsync(u => u.SetProperty(m => m.State, QueuedMessageState.Delivering)));
            }

            return false;
        }));

        var sent = await Service.SendNowAsync(threadId, target, User);

        sent.Code.ShouldBe(409);
        sent.ErrorCode.ShouldBe(ErrorCodes.QueuedMessageDelivering);
        var kept = (await QueueRowsAsync(threadId)).Single(m => m.Id == first);
        kept.SendNow.ShouldBeTrue("a refused send now takes no other message's place");
        kept.AfterRunId.ShouldBe(runId);
        (await ReloadRunAsync(runId)).CancelRequested.ShouldBeFalse();
    }

    /// <summary>A chat service that answers every turn with the given events (after <c>gate</c>, when given).</summary>
    private sealed class ScriptedChat(Task? gate, params StreamEvent[] events) : IChatService
    {
        public ScriptedChat(params StreamEvent[] events)
            : this(null, events)
        {
        }

        public Task<Result<ChatResponseDto>> ChatAsync(ChatRequestDto request, CancellationToken ct = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<StreamEvent> ChatStreamingAsync(ChatRequestDto request, [EnumeratorCancellation] CancellationToken ct = default)
        {
            for (var i = 0; i < events.Length; i++)
            {
                if (i == events.Length - 1 && gate is not null)
                {
                    await gate;
                }

                yield return events[i];
            }
        }
    }

    private sealed class CallbackHandoverPolicy(Func<ChatQueueHandoverRequest, Task<bool>> decide) : IChatQueueHandoverPolicy
    {
        public Task<bool> CanHandOverAsync(ChatQueueHandoverRequest request, CancellationToken cancellationToken = default) => decide(request);
    }

    // ---------------------------------------------------------------- handed to the running turn

    /// <summary>
    /// The case from real use: a long turn (a build and its tests) and a message written while it works. The message goes
    /// into the running claude process (its id as the uuid, priority "next"), the agent takes it in between two steps and
    /// carries on: nothing is stopped, no second turn starts, and the thread reads "the answer so far, the user's message, the
    /// answer to it", as it will after a reload. While it is in the agent's hands it cannot be edited or removed.
    /// </summary>
    [Fact]
    public async Task AQueuedMessage_IsHandedToTheRunningProcess_AndTakenInWithoutStoppingTheTurn()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        var queued = await QueueAsync(threadId, "also run the linter");
        await WaitUntilAsync(async () => (await QueueRowsAsync(threadId)).Single().State == QueuedMessageState.HandedOver, "it is handed over");

        (await Service.UpdateAsync(threadId, queued.Id, User, new UpdateQueuedMessageDto { Text = "never mind" })).Code.ShouldBe(409);
        (await Service.RemoveAsync(threadId, queued.Id, User)).Code.ShouldBe(409);
        claude.Handed.ShouldBe([queued.Id.ToString()]);
        using (var frame = JsonDocument.Parse(claude.Written.Single(l => l.Contains(queued.Id.ToString()))))
        {
            frame.RootElement.GetProperty("priority").GetString().ShouldBe("next");
        }

        claude.FinishTakingHanded("Linted too: no warnings.");
        await execution.WaitAsync(TestTimeout);

        var run = await ReloadRunAsync(runId);
        run.Status.ShouldBe(CliRunStatus.Completed, run.Error);
        run.CancelRequested.ShouldBeFalse("handing a message over stops nothing");
        run.TakesMessagesMidTurn.ShouldBe(true);
        (await RunsAsync(threadId)).ShouldHaveSingleItem("the message went into the turn that was running");
        (await ThreadAsync(threadId)).ShouldBe(
        [
            "user: build and test",
            "assistant: Building it now.",
            "user: also run the linter",
            "assistant: Linted too: no warnings."
        ]);

        var delivered = (await QueueRowsAsync(threadId)).ShouldHaveSingleItem();
        delivered.State.ShouldBe(QueuedMessageState.Delivered, "shown as taken in until the turn that took it ends");
        delivered.ThreadMessageId.ShouldNotBeNull();
        var taken = (await CreateDispatcher().GetMessagesAsync(runId)).Data!.Single(m => m.Type == CliAgentEventType.UserMessage);
        taken.UserMessage!.ThreadMessageId.ShouldBe(delivered.ThreadMessageId);

        await DeliverEndOfLastRunAsync();
        (await QueueRowsAsync(threadId)).ShouldBeEmpty("the turn that took it ended");
        (await RunsAsync(threadId)).ShouldHaveSingleItem();
    }

    /// <summary>
    /// Send now on a turn that takes messages: the held message (with an image) goes to the running agent at once, the turn
    /// is not cancelled, and the image goes with it and stays on its message in the thread.
    /// </summary>
    [Fact]
    public async Task SendNow_ToATurnThatTakesMessages_HandsItOverWithoutStoppingAnything()
    {
        var (threadId, runId) = await StartTurnAsync("refactor the module");
        var held = await InsertRowAsync(threadId, "use this layout", QueuedMessageState.Held, TimeSpan.Zero, await StoreImageAsync(threadId));
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        (await ListAsync(threadId)).Single().SendNowStopsTurn.ShouldBeFalse("the list says it goes to the agent without stopping");

        var sent = await Service.SendNowAsync(threadId, held, User);

        sent.Succeeded.ShouldBeTrue(sent.Message);
        (await ReloadRunAsync(runId)).CancelRequested.ShouldBeFalse("send now does not stop a turn that can take the message");
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it reaches the process");
        using (var frame = JsonDocument.Parse(claude.Written.Single(l => l.Contains(held.ToString()))))
        {
            frame.RootElement.GetProperty("message").GetProperty("content")[0].GetProperty("type").GetString().ShouldBe("image");
        }

        claude.FinishTakingHanded("Moved to that layout.");
        await execution.WaitAsync(TestTimeout);

        (await ReloadRunAsync(runId)).Status.ShouldBe(CliRunStatus.Completed);
        var userMessage = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .SingleAsync(m => m.ThreadId == threadId && m.Content == "use this layout");
        var image = await DbContext.Set<AgentAttachment>().AsNoTracking().SingleAsync(a => a.MessageId == userMessage.Id);
        image.MediaType.ShouldBe("image/png");
    }

    /// <summary>
    /// A process that may be reattached (a remote host that can hand it back after a restart) takes messages mid-turn like
    /// any other: before the run starts the queue already says send now will not stop it, the message goes into the turn,
    /// and where it was written is recorded on the run until the process ends.
    /// </summary>
    [Fact]
    public async Task AProcessThatMayBeReattached_TakesMessagesMidTurn_AndRecordsWhereEachWasWritten()
    {
        var (threadId, runId) = await StartTurnAsync("long migration");
        await DbContext.Set<CliRuntime>().Where(r => r.Id == RuntimeId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Mode, CliRuntimeMode.RemoteDaemon));
        (await CreateDispatcher().TakesMessagesWhileRunningAsSystemAsync(runId)).ShouldBe(true, "a remote runtime is no reason to refuse");
        await DbContext.Set<CliRuntime>().Where(r => r.Id == RuntimeId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Mode, CliRuntimeMode.InProcess));

        var claude = new WorkingClaude(reattachHandle: "handle-1");
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        (await ReloadRunAsync(runId)).TakesMessagesMidTurn.ShouldBe(true);

        var queued = await QueueAsync(threadId, "and back up first");
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it is written to the process");
        (await QueueRowsAsync(threadId)).Single().State.ShouldBe(QueuedMessageState.HandedOver);
        claude.Handed.ShouldBe([queued.Id.ToString()]);
        var recorded = CliQueuedInputRecord.Parse((await ReloadRunAsync(runId)).HandedInputs).ShouldHaveSingleItem();
        recorded.MessageId.ShouldBe(queued.Id);

        claude.FinishTakingHanded("Backed up, then migrated.");
        await execution.WaitAsync(TestTimeout);

        var run = await ReloadRunAsync(runId);
        run.Status.ShouldBe(CliRunStatus.Completed, run.Error);
        run.CancelRequested.ShouldBeFalse();
        run.HandedInputs.ShouldBeNull("the process ended: nothing is left to replay");
        (await ThreadAsync(threadId)).ShouldBe(
        [
            "user: long migration",
            "assistant: Building it now.",
            "user: and back up first",
            "assistant: Backed up, then migrated."
        ]);
        await DeliverEndOfLastRunAsync();
        (await RunsAsync(threadId)).ShouldHaveSingleItem("the message went into the turn that was running");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// The server stops after a message went into a reattachable process and before claude took it in. The process carries
    /// on alone and takes it in. After the restart the run is reattached and replayed from the first line: the replay hands
    /// the message to the adapter again where it was written (the process is not sent it a second time), so the stdin count,
    /// the event numbers and claude's report that it took the message in all line up. The message reaches the thread once,
    /// and a message queued after the restart reaches the process as a new line.
    /// </summary>
    [Fact]
    public async Task AfterARestart_AMessageHandedToAReattachableProcess_IsNeitherSentAgainNorLost_AndTheReplayStaysInStep()
    {
        var (threadId, runId) = await StartTurnAsync("long migration");
        var remote = new SimulatedRemoteProcess("proc-1", line => MidTurnClaudeFrames.UuidOf(line) is { } uuid
            ? [MidTurnClaudeFrames.Lifecycle(uuid, "queued")]
            : [MidTurnClaudeFrames.Init(), MidTurnClaudeFrames.Text("msg_1", "Building it now."), MidTurnClaudeFrames.ToolUse("msg_2", "call_1", "Bash")]);
        var host = TestCliHost.Starting(() => remote.Connect());

        // First execution: the turn is at work, a message is handed to it, then the server stops
        await ClaimAsync(runId);
        QueuedMessageDto before;
        using (var shutdown = new CancellationTokenSource())
        {
            var first = Task.Run(() => CreateQueueExecutor(host).ExecuteAsync(runId, shutdown.Token));
            await WaitUntilAsync(async () => (await RunEventsAsync(runId)).Any(m => m.Type == CliAgentEventType.ToolUse), "the tool runs");

            before = await QueueAsync(threadId, "and back up first");
            await WaitUntilAsync(() => Task.FromResult(remote.Stdin.Count == 2), "it reaches the process");
            await shutdown.CancelAsync();
            await first.WaitAsync(TestTimeout);

            var detached = await ReloadRunAsync(runId);
            detached.Status.ShouldBe(CliRunStatus.Running, "the process is left running on the host");
            detached.ReattachHandle.ShouldBe("proc-1");
            CliQueuedInputRecord.Parse(detached.HandedInputs).Select(e => e.MessageId).ShouldBe([before.Id]);
            (await QueueRowsAsync(threadId)).Single().State.ShouldBe(QueuedMessageState.HandedOver, "it is in the process, not back in the queue");
            remote.Terminated.ShouldBeFalse();

            // While the server is down claude takes it in and goes on with another tool
            remote.Emit(MidTurnClaudeFrames.ToolResult("call_1", "build ok"));
            remote.Emit(MidTurnClaudeFrames.Lifecycle(before.Id.ToString(), "started"));
            remote.Emit(MidTurnClaudeFrames.Text("msg_3", "Backing up first."));
            remote.Emit(MidTurnClaudeFrames.ToolUse("msg_4", "call_2", "Bash"));
        }

        var eventsBefore = await RunEventsAsync(runId);

        // Restart: the run is claimed for reattachment and replayed
        await DbContext.Set<CliRun>().Where(r => r.Id == runId).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.ClaimedByHostId, "TEST-HOST")
            .SetProperty(r => r.LeaseExpiresAt, DateTime.UtcNow.AddMinutes(5)));
        host.OnReattach = request =>
        {
            request.Handle.ShouldBe("proc-1");
            return CliReattachResult.Attached(remote.Connect());
        };
        var second = Task.Run(() => CreateQueueExecutor(host).ExecuteAsync(runId, CancellationToken.None));
        await WaitUntilAsync(
            async () => (await QueueRowsAsync(threadId)).Single().State == QueuedMessageState.Delivered, "the replay sees it taken in");

        // A message queued after the restart goes into the process as a new line
        var after = await QueueAsync(threadId, "and tag the release");
        await WaitUntilAsync(() => Task.FromResult(remote.Stdin.Count == 3), "the new message reaches the process");
        remote.Stdin.Count(l => l.Contains(before.Id.ToString(), StringComparison.Ordinal)).ShouldBe(1, "the process is never sent a message twice");
        MidTurnClaudeFrames.UuidOf(remote.Stdin[2]).ShouldBe(after.Id.ToString());

        remote.Emit(MidTurnClaudeFrames.ToolResult("call_2", "backup ok"));
        remote.Emit(MidTurnClaudeFrames.Lifecycle(after.Id.ToString(), "started"));
        remote.Emit(MidTurnClaudeFrames.Text("msg_5", "Migrated and tagged."));
        remote.Emit(MidTurnClaudeFrames.Result("Migrated and tagged.", "prompt", before.Id.ToString(), after.Id.ToString()));
        await second.WaitAsync(TestTimeout);

        var run = await ReloadRunAsync(runId);
        run.Status.ShouldBe(CliRunStatus.Completed, run.Error);
        run.HandedInputs.ShouldBeNull();
        run.ReattachHandle.ShouldBeNull();
        host.Starts.ShouldHaveSingleItem("one process, started once and reattached");

        var events = await RunEventsAsync(runId);
        events.Take(eventsBefore.Count).Select(m => m.Id).ShouldBe(eventsBefore.Select(m => m.Id));
        events.Select(m => m.Sequence).ShouldBe(Enumerable.Range(1, events.Count), "no event is written twice or skipped");
        events.Count(m => m.Type == CliAgentEventType.UserMessage).ShouldBe(2);

        (await ThreadAsync(threadId)).ShouldBe(
        [
            "user: long migration",
            "assistant: Building it now.",
            "user: and back up first",
            "assistant: Backing up first.",
            "user: and tag the release",
            "assistant: Migrated and tagged."
        ]);
        await DeliverEndOfLastRunAsync();
        (await RunsAsync(threadId)).ShouldHaveSingleItem("both messages went into the turn that was running");
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// A message with a file (an .eml the agent opens with its tools) cannot go mid-turn: the file has to be placed before a
    /// process starts. It waits for the turn to end, the message after it waits with it (the order is kept), and the list
    /// says sending it now would stop the turn.
    /// </summary>
    [Fact]
    public async Task AMessageWithAFile_WaitsForTheTurnToEnd_AndTheOnesAfterItWaitToo()
    {
        FilePolicy.Accepts = true;
        var (threadId, runId) = await StartTurnAsync("sort the inbox");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        var withFile = await QueueAsync(threadId, "this one too", content: [Eml()]);
        var after = await QueueAsync(threadId, "then archive");
        await Task.Delay(300);

        claude.Handed.ShouldBeEmpty("the file cannot be placed mid-turn, and the next message does not jump ahead of it");
        var listed = await ListAsync(threadId);
        listed.Single(m => m.Id == withFile.Id).SendNowStopsTurn.ShouldBeTrue();
        listed.Single(m => m.Id == after.Id).State.ShouldBe(QueuedMessageState.Queued);

        claude.FinishTakingHanded("Sorted.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();

        var next = (await RunsAsync(threadId))[^1];
        next.Prompt.ShouldBe("this one too\n\nthen archive");
        var files = await DbContext.Set<AgentAttachment>().AsNoTracking().Where(a => a.RunId == next.Id).ToListAsync();
        files.ShouldHaveSingleItem().FileName.ShouldBe("invoice.eml");
    }

    /// <summary>
    /// Attachments under the same rules as a normal send: an image and an .eml queue with the message, are stored on the
    /// server (a reload lists them, their content is readable through the thread's attachment endpoint), and go with the
    /// turn the message becomes; the queued copies are then gone.
    /// </summary>
    [Fact]
    public async Task AttachmentsOfAQueuedMessage_SurviveAReload_AndGoWithItsTurn()
    {
        FilePolicy.Accepts = true;
        var (threadId, firstRun) = await StartTurnAsync("summarise the thread");
        await CannotTakeMessagesAsync(firstRun);

        var queued = await QueueAsync(threadId, "and these", content: [PngPart(), Eml()]);
        queued.Attachments.Select(a => a.FileName).ShouldBe(["shot.png", "invoice.eml"]);

        var reloaded = (await ListAsync(threadId)).ShouldHaveSingleItem();
        reloaded.Attachments.Select(a => (a.MediaType, a.FileName)).ShouldBe([("image/png", "shot.png"), ("message/rfc822", "invoice.eml")]);
        var content = await ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<IAgentAttachmentService>()
            .GetContentAsync(threadId, reloaded.Attachments[1].Id, User);
        Encoding.UTF8.GetString(content.Data!.Content).ShouldContain("Subject: Invoice");

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        var next = (await RunsAsync(threadId))[^1];
        next.Prompt.ShouldBe("and these");
        var sent = await DbContext.Set<AgentAttachment>().AsNoTracking().Where(a => a.RunId == next.Id).OrderBy(a => a.CreationTime).ToListAsync();
        sent.Select(a => a.FileName).ShouldBe(["shot.png", "invoice.eml"], ignoreOrder: true);
        sent.ShouldAllBe(a => a.MessageId == next.UserMessageId, "shown on the message the turn answers");
        (await DbContext.Set<AgentAttachment>().AsNoTracking().CountAsync(a => reloaded.Attachments.Select(x => x.Id).Contains(a.Id)))
            .ShouldBe(0, "the queued copies went with the message");
    }

    [Fact]
    public async Task AFileTheApplicationDoesNotTake_IsRefusedWhenQueued_AndRemovingAMessageRemovesItsAttachments()
    {
        var (threadId, _) = await StartTurnAsync("work");

        var refused = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = "see attached", Content = [Eml()] });
        refused.Code.ShouldBe(415);
        refused.ErrorCode.ShouldBe(ErrorCodes.UnsupportedMediaType);
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();

        var withImage = await QueueAsync(threadId, "", content: [PngPart()]);
        withImage.Text.ShouldBe("", "an attachment alone is a message");
        (await Service.RemoveAsync(threadId, withImage.Id, User)).Succeeded.ShouldBeTrue();
        (await DbContext.Set<AgentAttachment>().AsNoTracking().CountAsync(a => a.ThreadId == threadId && a.MessageId == null)).ShouldBe(0);
    }

    /// <summary>
    /// A message carrying a key listed as a rule of the turn (<c>StrictestValues</c>) is not handed over by default: the
    /// running turn cannot apply it. An application's <see cref="IChatQueueHandoverPolicy"/> decides instead when it has one.
    /// </summary>
    [Fact]
    public async Task AMessageWithTheTurnsRules_WaitsForANewTurn_UnlessTheApplicationSaysOtherwise()
    {
        _chatOptions.Queue.StrictestValues["permissionMode"] = ["plan", "full"];
        var (threadId, runId) = await StartTurnAsync("work");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        var plan = new Dictionary<string, JsonElement> { ["permissionMode"] = JsonDocument.Parse("\"plan\"").RootElement };

        await QueueAsync(threadId, "plan the next step first", metadata: plan);
        await Task.Delay(300);
        claude.Handed.ShouldBeEmpty("a turn's rules cannot change mid-turn");

        var policy = new HandoverPolicy(allow: true);
        HandoverPolicies.Add(policy);
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "the application lets it go");
        policy.Seen.ShouldContain(r => !r.DefaultDecision && r.RunId == runId && r.Metadata!.ContainsKey("permissionMode"));

        claude.FinishTakingHanded("Planned.");
        await execution.WaitAsync(TestTimeout);
    }

    /// <summary>
    /// A CLI that reports a message it took in only in the result that ends the turn (<c>user_message_uuids</c>, no
    /// <c>command_lifecycle</c> frames), while a background task keeps the run alive after that result. Recording the
    /// message as taken is slow here, so the run already waits for its task before the executor has done it. The message
    /// still reaches the thread once, after the answer it was folded into, and is never sent again as a turn of its own.
    /// </summary>
    [Fact]
    public async Task AMessageTakenInByTheResultOfATurnThatWaitsForATask_IsNotSentAgain_AndFollowsTheAnswer()
    {
        _markDeliveredDelay = TimeSpan.FromMilliseconds(600);
        var (threadId, runId) = await StartTurnAsync("build and serve");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        var queued = await QueueAsync(threadId, "also run the linter");
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it is written to the process");

        claude.FinishTakingHandedInTheResult("Built, linted, and the server is up.", backgroundTask: "srv");
        // taken in, the row is Delivered until the turn's end settles it as Sent, which may follow at once: wait for either
        await WaitUntilAsync(
            async () => await ReadAsync(db => db.Set<QueuedThreadMessage>().AsNoTracking()
                .AnyAsync(m => m.ThreadId == threadId && (m.State == QueuedMessageState.Delivered || m.State == QueuedMessageState.Sent))),
            "it is recorded as taken in");
        await Task.Delay(300);

        (await RunsAsync(threadId)).ShouldHaveSingleItem("the message went into the turn that took it: nothing is sent again")
            .Status.ShouldBe(CliRunStatus.Running, "the run waits for its background task");
        var thread = await ThreadAsync(threadId);
        thread.Count(m => m == "user: also run the linter").ShouldBe(1);
        thread.IndexOf("user: also run the linter").ShouldBeGreaterThan(
            thread.FindIndex(m => m.StartsWith("assistant: ", StringComparison.Ordinal)), "the answer it was folded into comes first");
        claude.Handed.ShouldBe([queued.Id.ToString()]);

        claude.FinishBackgroundTask("The server stopped.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();
        (await RunsAsync(threadId)).ShouldHaveSingleItem();
        (await QueueRowsAsync(threadId)).ShouldBeEmpty();
    }

    /// <summary>
    /// While a run waits for a background task between two turns, a message queued then is not written into the process
    /// (no turn is going on to fold it into): it goes as a turn of its own, which may take the waiting process over.
    /// </summary>
    [Fact]
    public async Task AMessageQueuedWhileTheRunWaitsForATask_GoesAsATurnOfItsOwn()
    {
        var (threadId, runId) = await StartTurnAsync("serve it");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        claude.FinishTakingHandedInTheResult("The server is up.", backgroundTask: "srv");
        await WaitUntilAsync(
            async () => (await RunEventsAsync(runId)).Any(m => m.Type == CliAgentEventType.TurnCompleted), "the turn's answer is in");

        await QueueAsync(threadId, "now stop it");
        // the delivery starts the turn first and marks the row sent after it: wait for both
        await WaitUntilAsync(
            async () => (await RunsAsync(threadId)).Count == 2 && (await QueueRowsAsync(threadId)).Count == 0, "it goes as a turn of its own");

        claude.Handed.ShouldBeEmpty("nothing is written into a process that waits between two turns");
        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("now stop it");

        claude.FinishBackgroundTask("The server stopped.");
        await execution.WaitAsync(TestTimeout);
    }

    /// <summary>
    /// The model is fixed on the running process (<c>--model</c>), like the effort: a message that chose the model the turn
    /// runs on goes into it, one that chose another model waits for a turn of its own (and the list says sending it now
    /// would stop the turn), so the user's choice is not answered by the old model and lost.
    /// </summary>
    [Fact]
    public async Task AMessageThatChoseAnotherModel_WaitsForATurnOfItsOwn()
    {
        var threadId = await SeedThreadAsync();
        await DbContext.Set<CliAgentBinding>().Where(b => b.AgentId == AgentId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Model, "claude-opus-5-5"));
        var runId = await StartTurnOnAsync(threadId, "refactor the module");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        var sameModel = await QueueAsync(threadId, "keep the public API", model: "Claude-Opus-5-5");
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "the message on the turn's model goes into it");
        claude.Handed.ShouldBe([sameModel.Id.ToString()]);

        var otherModel = await QueueAsync(threadId, "now review it", model: "claude-sonnet-5-5");
        await Task.Delay(300);
        claude.Handed.Count.ShouldBe(1, "the running process cannot answer with another model");
        var listed = (await ListAsync(threadId)).Single(m => m.Id == otherModel.Id);
        listed.State.ShouldBe(QueuedMessageState.Queued);
        listed.SendNowStopsTurn.ShouldBeTrue();

        claude.FinishTakingHanded("Kept it.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();
        (await RunsAsync(threadId))[^1].Prompt.ShouldBe("now review it");
    }

    // ---------------------------------------------------------------- how a message goes while a turn runs

    /// <summary>
    /// Messages queued to go after the turn are not handed to a turn that could take them: they wait for it to end and go
    /// with the others as one turn.
    /// </summary>
    [Fact]
    public async Task AfterTurnMessages_AreNotHandedToTheRunningTurn_AndGoAsOneTurnWhenItEnds()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        var first = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "then tag a release", Delivery = QueuedMessageDelivery.AfterTurn });
        await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "and write the notes", Delivery = QueuedMessageDelivery.AfterTurn });
        await Task.Delay(300);

        first.Delivery.ShouldBe(QueuedMessageDelivery.AfterTurn);
        claude.Handed.ShouldBeEmpty("a message meant for after the turn is not put into it");
        (await ListAsync(threadId)).ShouldAllBe(m => m.State == QueuedMessageState.Queued);

        claude.FinishTakingHanded("Built and tested.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();

        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2);
        runs[^1].Prompt.ShouldBe("then tag a release\n\nand write the notes");
    }

    /// <summary>
    /// A message marked to go into the turn is handed over at once even behind ones that wait for the turn to end, and only
    /// that one: the messages queued after it to go after the turn are not taken along. The rest go as one turn after.
    /// </summary>
    [Fact]
    public async Task AnIntoTurnMessage_GoesPastAfterTurnOnes_AndTakesNoneOfThemAlong()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");

        await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "afterwards: tag it", Delivery = QueuedMessageDelivery.AfterTurn });
        var now = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "skip the slow tests", Delivery = QueuedMessageDelivery.IntoTurn });
        await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "afterwards: write the notes", Delivery = QueuedMessageDelivery.AfterTurn });
        var alsoNow = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "and the flaky one", Delivery = QueuedMessageDelivery.IntoTurn });
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 2), "the two marked messages reach the process");
        await Task.Delay(300);

        claude.Handed.ShouldBe([now.Id.ToString(), alsoNow.Id.ToString()], "only the messages marked to go into the turn");

        claude.FinishTakingHanded("Done without them.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();

        var runs = await RunsAsync(threadId);
        runs.Count.ShouldBe(2, "the marked messages went into the running turn, the rest as one turn after it");
        runs[^1].Prompt.ShouldBe("afterwards: tag it\n\nafterwards: write the notes");
    }

    /// <summary>
    /// Switching a waiting message to go into the turn hands it over (the empty composer's Ctrl+Enter); once handed over its
    /// way of going is settled and changing it is refused.
    /// </summary>
    [Fact]
    public async Task SwitchingAWaitingMessageIntoTheTurn_HandsItOver_AndAHandedOverOneCannotChange()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        var waiting = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "use the release build", Delivery = QueuedMessageDelivery.AfterTurn });
        await Task.Delay(300);
        claude.Handed.ShouldBeEmpty();

        var switched = await Service.SetDeliveryAsync(threadId, waiting.Id, User, QueuedMessageDelivery.IntoTurn);

        switched.Succeeded.ShouldBeTrue(switched.Message);
        switched.Data!.Delivery.ShouldBe(QueuedMessageDelivery.IntoTurn);
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it reaches the process");
        await WaitUntilAsync(async () => (await QueueRowsAsync(threadId)).Single().State == QueuedMessageState.HandedOver, "it is handed over");
        var refused = await Service.SetDeliveryAsync(threadId, waiting.Id, User, QueuedMessageDelivery.AfterTurn);
        refused.Code.ShouldBe(409);
        refused.ErrorCode.ShouldBe(ErrorCodes.QueuedMessageDelivering);
        (await Service.SetDeliveryAsync(threadId, Guid.NewGuid(), User, QueuedMessageDelivery.AfterTurn)).Code.ShouldBe(404);
        (await Service.SetDeliveryAsync(threadId, waiting.Id, SomeoneElse, QueuedMessageDelivery.AfterTurn)).Code.ShouldBe(404);

        claude.FinishTakingHanded("Used the release build.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();
        (await RunsAsync(threadId)).ShouldHaveSingleItem();
    }

    /// <summary>With no turn running both ways go at once; a way the server does not know is refused.</summary>
    [Fact]
    public async Task WithNothingRunning_AnAfterTurnMessageGoesAtOnce_AndAnUnknownWayIsRefused()
    {
        var threadId = await SeedThreadAsync();

        var sent = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "hello", Delivery = QueuedMessageDelivery.AfterTurn });
        var unknown = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = "x", Delivery = (QueuedMessageDelivery)7 });

        sent.State.ShouldBe(QueuedMessageState.Sent);
        (await RunsAsync(threadId)).ShouldHaveSingleItem().Prompt.ShouldBe("hello");
        unknown.Code.ShouldBe(400);
    }

    /// <summary>
    /// Send now makes a message that waited for the turn's end go into the turn, when the turn can take it.
    /// </summary>
    [Fact]
    public async Task SendNow_OnAnAfterTurnMessage_HandsItToATurnThatTakesIt()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        var waiting = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "stop after the build", Delivery = QueuedMessageDelivery.AfterTurn });

        var sent = await Service.SendNowAsync(threadId, waiting.Id, User);

        sent.Succeeded.ShouldBeTrue(sent.Message);
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it reaches the process");
        (await ReloadRunAsync(runId)).CancelRequested.ShouldBeFalse();
        claude.FinishTakingHanded("Stopped after the build.");
        await execution.WaitAsync(TestTimeout);
    }

    // ---------------------------------------------------------------- client ids and sent receipts

    /// <summary>
    /// Queueing twice with the same client id (a request that broke off, sent again) queues one message: the second answer
    /// is the first message as it is now, also once it went out. Another thread may use the same id.
    /// </summary>
    [Fact]
    public async Task QueueingAgainWithTheSameClientId_AnswersTheFirstMessage_AndQueuesNoOther()
    {
        var (threadId, firstRun) = await StartTurnAsync("refactor the parser");
        var clientId = Guid.NewGuid();

        var first = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "also update the docs", ClientMessageId = clientId });
        var again = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "also update the docs", ClientMessageId = clientId });

        again.Id.ShouldBe(first.Id);
        again.ClientMessageId.ShouldBe(clientId);
        (await QueueRowsAsync(threadId)).ShouldHaveSingleItem();

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();
        var afterSent = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "also update the docs", ClientMessageId = clientId });

        afterSent.Id.ShouldBe(first.Id);
        afterSent.State.ShouldBe(QueuedMessageState.Sent);
        (await RunsAsync(threadId)).Count.ShouldBe(2, "the message went once");

        var otherThread = await SeedThreadAsync();
        var elsewhere = await QueueWithAsync(otherThread, new QueueMessageRequestDto { Text = "hello", ClientMessageId = clientId });
        elsewhere.Id.ShouldNotBe(first.Id);
    }

    /// <summary>
    /// A message that went out leaves the list but stays readable by id as sent, pointing at the thread's user message it
    /// became; once the retention has passed the sweep removes it.
    /// </summary>
    [Fact]
    public async Task ASentMessage_LeavesTheList_StaysReadableAsSent_UntilTheRetentionPasses()
    {
        var (threadId, firstRun) = await StartTurnAsync("refactor the parser");
        var queued = await QueueAsync(threadId, "also update the docs");

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();

        (await ListAsync(threadId)).ShouldBeEmpty();
        var read = await Service.GetAsync(threadId, queued.Id, User);
        read.Succeeded.ShouldBeTrue(read.Message);
        read.Data!.State.ShouldBe(QueuedMessageState.Sent);
        var question = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User).OrderBy(m => m.Order).LastAsync();
        read.Data.ThreadMessageId.ShouldBe(question.Id);
        (await Service.GetAsync(threadId, queued.Id, SomeoneElse)).Code.ShouldBe(404);

        await Delivery.SweepAsync();
        (await SentRowsAsync(threadId)).ShouldHaveSingleItem("still within the retention");

        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == queued.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.SentAt, DateTime.UtcNow - _chatOptions.Queue.SentRetention - TimeSpan.FromMinutes(1)));
        await Delivery.SweepAsync();

        (await SentRowsAsync(threadId)).ShouldBeEmpty();
        (await Service.GetAsync(threadId, queued.Id, User)).ErrorCode.ShouldBe(ErrorCodes.QueuedMessageNotFound);
    }

    /// <summary>A message the agent took in mid-turn becomes a sent receipt when the turn that took it ends.</summary>
    [Fact]
    public async Task AMessageTakenInMidTurn_IsSentWhenItsTurnEnds()
    {
        var (threadId, runId) = await StartTurnAsync("build and test");
        var claude = new WorkingClaude();
        var execution = await ExecuteAsync(runId, claude);
        await WaitUntilAsync(() => Task.FromResult(claude.Working), "the turn is at work");
        var queued = await QueueAsync(threadId, "also run the linter");
        await WaitUntilAsync(() => Task.FromResult(claude.Handed.Count == 1), "it reaches the process");

        claude.FinishTakingHanded("Linted.");
        await execution.WaitAsync(TestTimeout);
        await DeliverEndOfLastRunAsync();

        var sent = (await SentRowsAsync(threadId)).ShouldHaveSingleItem();
        sent.Id.ShouldBe(queued.Id);
        sent.ThreadMessageId.ShouldNotBeNull();
    }

    /// <summary>
    /// The same chat request sent twice at once (a client that resent a message whose request broke off) starts one turn:
    /// one user message, one run; the other is refused as a duplicate before any run is queued.
    /// </summary>
    [Fact]
    public async Task TheSameClientMessageTwiceAtOnce_StoresOneMessage_AndStartsOneRun()
    {
        var threadId = await SeedThreadAsync();
        var clientId = Guid.NewGuid();

        var outcomes = await Task.WhenAll(
            Task.Run(() => TryStartTurnAsync(threadId, "deploy it", clientId)),
            Task.Run(() => TryStartTurnAsync(threadId, "deploy it", clientId)));

        (await RunsAsync(threadId)).ShouldHaveSingleItem();
        var stored = await DbContext.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User).ToListAsync();
        stored.ShouldHaveSingleItem().ClientMessageId.ShouldBe(clientId);
        outcomes.Count(o => o.RunId is not null).ShouldBe(1);
        var refused = outcomes.Single(o => o.Refusal is not null).Refusal!;
        refused.Code.ShouldBe(ErrorCodes.DuplicateClientMessage);
        refused.HttpStatusCode.ShouldBe(409);
    }

    /// <summary>
    /// Sent again after it got through, the message starts no second turn: the answer names the message and the run still
    /// answering it, and the lookup by client id says the same. An id that never got through is not found.
    /// </summary>
    [Fact]
    public async Task AClientMessageSentAgain_IsRefusedWithWhereItIs_AndTheLookupFindsIt()
    {
        var threadId = await SeedThreadAsync();
        var clientId = Guid.NewGuid();
        var first = await TryStartTurnAsync(threadId, "deploy it", clientId);
        var runId = first.RunId.ShouldNotBeNull();

        var again = await TryStartTurnAsync(threadId, "deploy it", clientId);

        var refusal = again.Refusal.ShouldNotBeNull();
        refusal.Code.ShouldBe(ErrorCodes.DuplicateClientMessage);
        var where = refusal.ErrorDetails.ShouldBeOfType<ClientMessageDto>();
        where.ThreadId.ShouldBe(threadId);
        where.RunId.ShouldBe(runId);
        var question = await DbContext.Set<AgentThreadMessage>().AsNoTracking().SingleAsync(m => m.ThreadId == threadId && m.Role == MessageRole.User);
        where.MessageId.ShouldBe(question.Id);
        (await RunsAsync(threadId)).ShouldHaveSingleItem();

        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
        var found = await chat.GetClientMessageAsync(clientId, User);
        found.Succeeded.ShouldBeTrue(found.Message);
        found.Data!.MessageId.ShouldBe(question.Id);
        found.Data.RunId.ShouldBe(runId);
        (await chat.GetClientMessageAsync(clientId, SomeoneElse)).ErrorCode.ShouldBe(ErrorCodes.ClientMessageNotFound);
        (await chat.GetClientMessageAsync(Guid.NewGuid(), User)).Code.ShouldBe(404);

        await CompleteAsync(runId);
        var done = await chat.GetClientMessageAsync(clientId, User);
        done.Data!.RunId.ShouldBeNull("nothing answers it any more");
    }

    /// <summary>
    /// A message refused before its turn started left nothing behind: the lookup does not find it, and sending it again with
    /// the same client id goes.
    /// </summary>
    [Fact]
    public async Task ARefusedMessage_IsNotFound_AndGoesWhenSentAgainWithTheSameId()
    {
        var threadId = await SeedThreadAsync();
        var clientId = Guid.NewGuid();
        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();

        var refused = await Should.ThrowAsync<BusinessException>(async () =>
        {
            await foreach (var _ in chat.ChatStreamingAsync(new ChatRequestDto
                           {
                               AgentId = AgentId, ThreadId = threadId, UserId = User, Message = "deploy it", Model = ForbiddenModel,
                               ClientMessageId = clientId
                           }))
            {
            }
        });
        refused.Code.ShouldBe(ErrorCodes.ModelNotAllowed);
        (await chat.GetClientMessageAsync(clientId, User)).ErrorCode.ShouldBe(ErrorCodes.ClientMessageNotFound);

        var again = await TryStartTurnAsync(threadId, "deploy it", clientId);

        again.RunId.ShouldNotBeNull(again.Refusal?.Message);
        (await RunsAsync(threadId)).ShouldHaveSingleItem();
    }

    /// <summary>The lookup by client id also finds a queued message, waiting or sent.</summary>
    [Fact]
    public async Task TheLookupByClientId_FindsAQueuedMessage()
    {
        var (threadId, firstRun) = await StartTurnAsync("refactor the parser");
        var clientId = Guid.NewGuid();
        var queued = await QueueWithAsync(threadId, new QueueMessageRequestDto { Text = "also update the docs", ClientMessageId = clientId });
        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();

        var waiting = await chat.GetClientMessageAsync(clientId, User);

        waiting.Succeeded.ShouldBeTrue(waiting.Message);
        waiting.Data!.Queued.ShouldNotBeNull().Id.ShouldBe(queued.Id);
        waiting.Data.MessageId.ShouldBeNull("it is not in the conversation yet");

        await CompleteAsync(firstRun);
        await DeliverEndOfLastRunAsync();
        var sent = await chat.GetClientMessageAsync(clientId, User);
        sent.Data!.Queued!.State.ShouldBe(QueuedMessageState.Sent);
        sent.Data.MessageId.ShouldNotBeNull();
        sent.Data.RunId.ShouldBe((await RunsAsync(threadId))[^1].Id, "the turn it went out as is still running");
    }

    /// <summary>Starts a chat turn carrying a client id: its run, or the refusal it met before any event.</summary>
    private async Task<(Guid? RunId, BusinessException? Refusal)> TryStartTurnAsync(Guid threadId, string text, Guid clientMessageId)
    {
        using var scope = ServiceProvider.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
        try
        {
            await foreach (var evt in chat.ChatStreamingAsync(new ChatRequestDto
                           {
                               AgentId = AgentId, ThreadId = threadId, UserId = User, Message = text, ClientMessageId = clientMessageId
                           }))
            {
                if (evt.EventType == RunStreamEventTypes.RunStarted)
                {
                    return (evt.RunId, null);
                }
            }
        }
        catch (BusinessException ex)
        {
            return (null, ex);
        }

        throw new InvalidOperationException("The turn neither started nor was refused.");
    }

    private async Task<QueuedMessageDto> QueueWithAsync(Guid threadId, QueueMessageRequestDto request)
    {
        var result = await Service.AddAsync(threadId, User, request);
        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Data!;
    }


    /// <summary>A queue whose record of a taken message takes a while (the window a slow database leaves open).</summary>
    private sealed class SlowToMarkDelivered(IChatQueueDelivery inner, TimeSpan delay) : IChatQueueDelivery
    {
        public Task<Guid?> AdvanceAsync(Guid threadId, Guid? finishedRunId, ChatTurnEnding ending, CancellationToken ct = default)
            => inner.AdvanceAsync(threadId, finishedRunId, ending, ct);

        public Task<int> SweepAsync(CancellationToken ct = default) => inner.SweepAsync(ct);

        public Task<IReadOnlyList<QueuedHandover>> ClaimForRunningTurnAsync(
            Guid threadId, Guid runId, bool acceptsAttachments, CancellationToken ct = default)
            => inner.ClaimForRunningTurnAsync(threadId, runId, acceptsAttachments, ct);

        public Task ReturnUntakenAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct = default)
            => inner.ReturnUntakenAsync(messageIds, ct);

        public async Task<Guid?> MarkDeliveredAsync(Guid messageId, CancellationToken ct = default)
        {
            await Task.Delay(delay, ct);
            return await inner.MarkDeliveredAsync(messageId, ct);
        }

        public Task HoldUntakenAsync(Guid messageId, string reason, CancellationToken ct = default)
            => inner.HoldUntakenAsync(messageId, reason, ct);

        public Task<IReadOnlyList<QueuedHandover>> GetHandedOverAsync(Guid runId, CancellationToken ct = default)
            => inner.GetHandedOverAsync(runId, ct);
    }

    private sealed class HandoverPolicy(bool allow) : IChatQueueHandoverPolicy
    {
        public List<ChatQueueHandoverRequest> Seen { get; } = [];

        public Task<bool> CanHandOverAsync(ChatQueueHandoverRequest request, CancellationToken cancellationToken = default)
        {
            lock (Seen)
            {
                Seen.Add(request);
            }

            return Task.FromResult(allow);
        }
    }

    /// <summary>
    /// A claude process at work: the prompt starts an answer and a tool call that runs until the test finishes it; a user
    /// message written meanwhile is reported queued, and taken in after the tool result when the test finishes the turn
    /// (the order claude 2.1.322 reports it in, see <see cref="MidTurnClaudeFrames"/>).
    /// </summary>
    private sealed class WorkingClaude : ICliProcess
    {
        private readonly FakeCliAgentTransport _transport;
        private readonly ConcurrentQueue<string> _written = new();
        private readonly ConcurrentQueue<string> _handed = new();

        public WorkingClaude(string? reattachHandle = null)
        {
            ReattachHandle = reattachHandle;
            _transport = new FakeCliAgentTransport([], onWrite: line =>
            {
                _written.Enqueue(line);
                if (MidTurnClaudeFrames.UuidOf(line) is { } uuid)
                {
                    _handed.Enqueue(uuid);
                    return [MidTurnClaudeFrames.Lifecycle(uuid, "queued")];
                }

                Working = true;
                return [MidTurnClaudeFrames.Init(), MidTurnClaudeFrames.Text("msg_1", "Building it now."), MidTurnClaudeFrames.ToolUse("msg_2", "call_1", "Bash")];
            });
        }

        public bool Working { get; private set; }

        public IReadOnlyList<string> Written => [.. _written];

        public IReadOnlyList<string> Handed => [.. _handed];

        /// <summary>The tool finishes; claude takes in what was handed to it and answers, and the turn ends.</summary>
        public void FinishTakingHanded(string answer)
        {
            var handed = Handed;
            var lines = new List<string> { MidTurnClaudeFrames.ToolResult("call_1", "build ok") };
            lines.AddRange(handed.Select(u => MidTurnClaudeFrames.Lifecycle(u, "started")));
            lines.Add(MidTurnClaudeFrames.Text("msg_3", answer));
            lines.AddRange(handed.Select(u => MidTurnClaudeFrames.Lifecycle(u, "completed")));
            lines.Add(MidTurnClaudeFrames.Result(answer, ["prompt", .. handed]));
            _transport.Emit([.. lines]);
        }

        /// <summary>
        /// The tool finishes and the turn ends with a background task still running: a CLI without lifecycle frames lists
        /// what it took in only in the turn's result, and the process stays up for the task.
        /// </summary>
        public void FinishTakingHandedInTheResult(string answer, string backgroundTask)
            => _transport.Emit(
                MidTurnClaudeFrames.ToolResult("call_1", "build ok"),
                MidTurnClaudeFrames.Text("msg_3", answer),
                MidTurnClaudeFrames.BackgroundTasks(backgroundTask),
                MidTurnClaudeFrames.Result(answer, ["prompt", .. Handed]));

        /// <summary>The background task ends; the CLI answers in a turn of its own and the session ends.</summary>
        public void FinishBackgroundTask(string answer)
            => _transport.Emit(
                MidTurnClaudeFrames.TaskNotification("srv"),
                MidTurnClaudeFrames.BackgroundTasks(),
                MidTurnClaudeFrames.Text("msg_9", answer),
                MidTurnClaudeFrames.TaskNotificationResult(answer));

        public ICliAgentTransport Transport => _transport;

        public int ProcessId => 4343;

        public string? ReattachHandle { get; }

        public bool HasExited { get; private set; }

        public int? ExitCode => HasExited ? 0 : null;

        public Task TerminateAsync(CancellationToken cancellationToken)
        {
            HasExited = true;
            _transport.CompleteOutput();
            return Task.CompletedTask;
        }

        public Task<int> WaitForExitAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Claims the run and executes it on <paramref name="claude"/> with the real stream-json adapter, in the background.</summary>
    private async Task<Task> ExecuteAsync(Guid runId, WorkingClaude claude)
    {
        await ClaimAsync(runId);
        var executor = CreateExecutor(
            () => new StreamJsonAdapter(NullLogger<StreamJsonAdapter>.Instance),
            TestCliHost.Starting(() => claude),
            new CliAgentOptions { Enabled = true, Approval = new CliApprovalOptions { PollInterval = TimeSpan.FromMilliseconds(50) } });
        return Task.Run(() => executor.ExecuteAsync(runId, CancellationToken.None));
    }

    /// <summary>The executor over the real stream-json adapter on <paramref name="host"/> (a host whose processes may be reattached).</summary>
    private CliRunExecutor CreateQueueExecutor(TestCliHost host)
        => CreateExecutor(
            () => new StreamJsonAdapter(NullLogger<StreamJsonAdapter>.Instance),
            host,
            new CliAgentOptions { Enabled = true, Approval = new CliApprovalOptions { PollInterval = TimeSpan.FromMilliseconds(50) } });

    private Task<List<CliRunMessage>> RunEventsAsync(Guid runId)
        => ReadAsync(db => db.Set<CliRunMessage>().AsNoTracking().IgnoreQueryFilters()
            .Where(m => m.RunId == runId).OrderBy(m => m.Sequence).ToListAsync());

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        using var timeout = new CancellationTokenSource(TestTimeout);
        while (!await condition())
        {
            if (timeout.IsCancellationRequested)
            {
                throw new TimeoutException($"Timed out waiting until {what}.");
            }

            await Task.Delay(20, CancellationToken.None);
        }
    }

    private Task<List<string>> ThreadAsync(Guid threadId)
        => ReadAsync(db => db.Set<AgentThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId)
            .OrderBy(m => m.Order)
            .Select(m => m.Role + ": " + m.Content)
            .ToListAsync());

    private static ImageContentPartDto PngPart() => new() { Base64Data = Convert.ToBase64String(Png), MediaType = "image/png", FileName = "shot.png" };

    private static DocumentContentPartDto Eml() => new()
    {
        Base64Data = Convert.ToBase64String(Encoding.UTF8.GetBytes("From: billing@example.com\r\nSubject: Invoice\r\n\r\nPlease pay.")),
        MediaType = "message/rfc822",
        FileName = "invoice.eml"
    };

    /// <summary>An image stored as a queued message's attachment (in the thread, on no message yet).</summary>
    private async Task<Guid> StoreImageAsync(Guid threadId)
    {
        var ids = await ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<IAgentAttachmentService>().SaveAsync(
        [
            new NewAgentAttachment { Origin = AttachmentOrigin.Upload, MediaType = "image/png", Content = Png, FileName = "layout.png", ThreadId = threadId, OwnerId = User }
        ]);
        return ids[0];
    }

    // ---------------------------------------------------------------- helpers

    private IChatQueueService Service => ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<IChatQueueService>();

    private IChatQueueDelivery Delivery => ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<IChatQueueDelivery>();

    /// <summary>A thread with a turn queued on the CLI runtime (the user's first message), still running.</summary>
    private async Task<(Guid ThreadId, Guid RunId)> StartTurnAsync(string text)
    {
        var threadId = await SeedThreadAsync();
        return (threadId, await StartTurnOnAsync(threadId, text));
    }

    /// <summary>A turn on <paramref name="threadId"/> queued on the CLI runtime, still running.</summary>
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

    private async Task<QueuedMessageDto> QueueAsync(
        Guid threadId, string text, string? model = null, Dictionary<string, JsonElement>? metadata = null, List<ContentPartDto>? content = null)
    {
        var result = await Service.AddAsync(threadId, User, new QueueMessageRequestDto { Text = text, Model = model, Metadata = metadata, Content = content });
        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Data!;
    }

    private async Task<List<QueuedMessageDto>> ListAsync(Guid threadId)
    {
        var result = await Service.GetListAsync(threadId, User);
        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Data!;
    }

    /// <summary>The queued run is claimed and runs to completion on the scripted CLI.</summary>
    private async Task CompleteAsync(Guid runId)
    {
        await ClaimAsync(runId);
        var adapter = new ScriptedAdapter([new CliAgentEvent { Type = CliAgentEventType.Text, Content = "done" }]);
        await CreateExecutor(adapter).ExecuteAsync(runId, CancellationToken.None).WaitAsync(TestTimeout);
        (await ReloadRunAsync(runId)).Status.ShouldBe(CliRunStatus.Completed);
    }

    /// <summary>The run's executor recorded that it cannot take messages while it runs (an ACP agent).</summary>
    private async Task CannotTakeMessagesAsync(Guid runId)
        => await DbContext.Set<CliRun>().Where(r => r.Id == runId).ExecuteUpdateAsync(s => s.SetProperty(r => r.TakesMessagesMidTurn, (bool?)false));

    /// <summary>The host that runs it notices the stop and writes the end (as the executor would).</summary>
    private async Task MarkCancelledAsync(Guid runId)
        => await DbContext.Set<CliRun>().Where(r => r.Id == runId).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, CliRunStatus.Cancelled)
            .SetProperty(r => r.CompletedAt, DateTime.UtcNow));

    /// <summary>The host that runs it writes this end (as the executor would on a failure, a timeout or a lost host).</summary>
    private async Task MarkEndedAsync(Guid runId, CliRunStatus status, CliRunFailureReason? reason)
        => await DbContext.Set<CliRun>().Where(r => r.Id == runId).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, status)
            .SetProperty(r => r.FailureReason, reason)
            .SetProperty(r => r.Error, status == CliRunStatus.Completed ? null : "it ended")
            .SetProperty(r => r.CompletedAt, DateTime.UtcNow));

    /// <summary>The end reaches the queue by the event (the bus hands it to the handler) or, the event lost, by the sweep.</summary>
    private async Task DeliverEndAsync(Guid runId, bool bySweep)
    {
        if (bySweep)
        {
            await Delivery.SweepAsync();
        }
        else
        {
            await DeliverEndAsync(runId);
        }
    }

    /// <summary>The bus hands the executor's end event to the queue's handler.</summary>
    private async Task DeliverEndOfLastRunAsync()
        => await new ChatQueueRunFinishedHandler(ServiceProvider.GetRequiredService<IServiceScopeFactory>()).HandleAsync(Finished[^1]);

    /// <summary>An end event for a run as it stands in the database.</summary>
    private async Task DeliverEndAsync(Guid runId)
    {
        var run = await ReloadRunAsync(runId);
        await new ChatQueueRunFinishedHandler(ServiceProvider.GetRequiredService<IServiceScopeFactory>())
            .HandleAsync(new CliRunFinishedEvent
            {
                RunId = run.Id, AgentId = run.AgentId, ThreadId = run.ThreadId, UserId = run.CreatorId, Status = run.Status,
                FailureReason = run.FailureReason
            });
    }

    private Task<List<CliRun>> RunsAsync(Guid threadId)
        => ReadAsync(db => db.Set<CliRun>().AsNoTracking().IgnoreQueryFilters()
            .Where(r => r.ThreadId == threadId).OrderBy(r => r.CreationTime).ThenBy(r => r.Id).ToListAsync());

    /// <summary>
    /// Read through a context of its own: the executor's run repository is the test's <c>DbContext</c> (both resolved from the
    /// root provider), so polling it while a run executes would race the executor's own writes.
    /// </summary>
    private async Task<T> ReadAsync<T>(Func<CliChatDbContext, Task<T>> read)
    {
        using var scope = ServiceProvider.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<CliChatDbContext>());
    }

    /// <summary>The thread's rows still in its queue: a message that went out stays only as a sent receipt (<see cref="SentRowsAsync"/>).</summary>
    private Task<List<QueuedThreadMessage>> QueueRowsAsync(Guid threadId)
        => ReadAsync(db => db.Set<QueuedThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.State != QueuedMessageState.Sent).ToListAsync());

    /// <summary>The thread's sent receipts: messages that went out, kept for <c>SentRetention</c>.</summary>
    private Task<List<QueuedThreadMessage>> SentRowsAsync(Guid threadId)
        => ReadAsync(db => db.Set<QueuedThreadMessage>().AsNoTracking()
            .Where(m => m.ThreadId == threadId && m.State == QueuedMessageState.Sent).ToListAsync());

    private async Task<Guid> InsertRowAsync(Guid threadId, string text, QueuedMessageState state, TimeSpan age, Guid? attachmentId = null)
    {
        var row = new QueuedThreadMessage
        {
            Id = Guid.NewGuid(), ThreadId = threadId, UserId = User, AgentId = AgentId, Text = text, State = state,
            DeliveringSince = state == QueuedMessageState.Delivering ? DateTime.UtcNow - age : null,
            AttachmentIds = attachmentId is { } id ? JsonSerializer.Serialize(new[] { id }) : null
        };
        DbContext.Set<QueuedThreadMessage>().Add(row);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        var queuedAt = DateTime.UtcNow - age;
        await DbContext.Set<QueuedThreadMessage>().Where(m => m.Id == row.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.CreationTime, queuedAt));
        return row.Id;
    }
}
