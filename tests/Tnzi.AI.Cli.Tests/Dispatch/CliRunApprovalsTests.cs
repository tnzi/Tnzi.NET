using Tnzi.EventBus;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 批准通道的序号纪律：结局事件与适配器的事件共用一个序号，重放还没追上停机前落库的事件时不能写出新结局。
/// </summary>
public class CliRunApprovalsTests : IntegratedTestBase<CliBudgetDbContext>
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<CliRunPermissionRequest, Guid>, EFCoreRepository<CliBudgetDbContext, CliRunPermissionRequest, Guid>>();
    }

    /// <summary>
    /// 服务端不在时用户答了一个请求；接回来重放到这个请求时，停机前它之后还落过别的事件。此刻写出结局，
    /// 结局就占了那些事件的序号（下一条重放出来的事件被当成「已落库」跳过，或撞上唯一索引）。必须等重放追上才写。
    /// </summary>
    [Fact]
    public async Task AnAnswerGivenWhileTheServerWasDown_IsNotWrittenUntilTheReplayHasCaughtUp()
    {
        var run = new CliRun { Id = Guid.NewGuid(), Status = CliRunStatus.Running, Prompt = "p" };
        var adapter = new Mock<ICliProtocolAdapter>();
        adapter.Setup(a => a.AnswerPermissionAsync(It.IsAny<string>(), It.IsAny<CliPermissionDecision>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var persisted = new List<(CliAgentEventType Type, int Slot)>();
        var resolved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sequence = new CliEventSequence(0);
        using var watchdog = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), null, CancellationToken.None);

        var approvals = new CliRunApprovals(
            run, adapter.Object, sequence, watchdog, ServiceProvider.GetRequiredService<IServiceScopeFactory>(), new CliRunSignalHub(),
            new CliApprovalOptions { Timeout = TimeSpan.FromMinutes(5), PollInterval = TimeSpan.FromMilliseconds(20) },
            persistedThrough: 3,
            (evt, slot) =>
            {
                persisted.Add((evt.Type, slot));
                resolved.TrySetResult();
                return Task.CompletedTask;
            },
            NullLogger.Instance);

        // 重放到序号 1：请求（停机前落库的 1..3 里的第一条）
        sequence.Current = 1;
        var opened = await approvals.OpenAsync(new CliAgentEvent
        {
            Type = CliAgentEventType.PermissionRequest,
            Tool = "Bash",
            Permission = new CliAgentPermission
            {
                ProtocolKey = "req-1",
                Options = [new CliPermissionOption("allow_once", "Allow once", CliPermissionOptionKinds.AllowOnce)]
            }
        }, 1);
        await DbContext.Set<CliRunPermissionRequest>().IgnoreQueryFilters().Where(r => r.Id == opened.Permission!.RequestId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, CliPermissionStatus.Allowed)
                .SetProperty(r => r.OptionId, "allow_once"));

        await RunForAsync(approvals, TimeSpan.FromMilliseconds(300));
        persisted.ShouldBeEmpty("the replay is still behind the events written before the restart");
        adapter.Verify(a => a.AnswerPermissionAsync(It.IsAny<string>(), It.IsAny<CliPermissionDecision>(), It.IsAny<CancellationToken>()), Times.Never);

        // 重放追上了：等到结局写出为止（第一次查库要编译查询，负载下一个固定的短窗口不够）
        sequence.Current = 3;
        await RunUntilAsync(approvals, resolved.Task);

        persisted.ShouldBe([(CliAgentEventType.PermissionResolved, 4)]);
        adapter.Verify(a => a.AnswerPermissionAsync("req-1", It.Is<CliPermissionDecision>(d => d.Allow && d.OptionId == "allow_once"),
            It.IsAny<CancellationToken>()), Times.Once);
        (await DbContext.Set<CliRunPermissionRequest>().AsNoTracking().IgnoreQueryFilters().SingleAsync()).ResolvedSequence.ShouldBe(4);
    }

    /// <summary>等人批准时 CLI 没有输出是应该的：空闲与工具看门狗暂停，硬超时照常。</summary>
    [Fact]
    public void WhileARequestWaitsForAnAnswer_TheIdleAndToolWatchdogsDoNotTrip_ButTheHardTimeoutDoes()
    {
        using var waiting = new CliRunWatchdog(TimeSpan.FromMilliseconds(-1), TimeSpan.FromMilliseconds(-1), null, CancellationToken.None);
        waiting.Observe(new CliAgentEvent { Type = CliAgentEventType.ToolUse, CallId = "t1" });
        waiting.BeginApprovalWait();

        waiting.CheckAndTrip().ShouldBeFalse();
        waiting.Failure.ShouldBeNull();

        using var hard = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(-1), CancellationToken.None);
        hard.BeginApprovalWait();

        hard.CheckAndTrip().ShouldBeTrue();
        hard.Failure.ShouldBe(CliRunFailureReason.HardTimeout);
    }

    /// <summary>最后一个请求有了结局，计时从那一刻重新起算：等人的那段不算 CLI 的停滞，之后照常判。</summary>
    [Fact]
    public async Task AfterTheLastAnswer_TheWatchdogsCountFromThatMoment()
    {
        using var watchdog = new CliRunWatchdog(TimeSpan.FromMilliseconds(200), TimeSpan.FromMinutes(30), null, CancellationToken.None);
        watchdog.BeginApprovalWait();
        watchdog.BeginApprovalWait();
        await Task.Delay(300);

        watchdog.EndApprovalWait();
        watchdog.CheckAndTrip().ShouldBeFalse("one request is still waiting");

        watchdog.EndApprovalWait();
        watchdog.EndApprovalWait(); // 多余的一次不会让计数变负
        watchdog.CheckAndTrip().ShouldBeFalse("the idle time restarts when the last request is answered");

        await Task.Delay(300);
        watchdog.CheckAndTrip().ShouldBeTrue();
        watchdog.Failure.ShouldBe(CliRunFailureReason.IdleTimeout);
    }

    /// <summary>
    /// 等人回答的请求宣告一次（<see cref="CliRunPermissionRequestedEvent"/>）：在它的事件落库之后（<c>AnnounceAsync</c>），带着运行的线程、主人、种类与工具；
    /// 重复调用不再发，服务端重启后重放里认回的同一个请求也不再发。
    /// </summary>
    [Fact]
    public async Task ANewRequest_IsAnnouncedOnceAfterItIsRecorded_AndNotAgainWhenTheReplayMeetsIt()
    {
        var run = NewRun();
        var published = new List<IEvent>();
        var bus = RecordingBus(published);

        using var sequence = new CliEventSequence(0);
        using var watchdog = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), null, CancellationToken.None);
        var approvals = NewApprovals(run, sequence, watchdog, int.MinValue, bus.Object);

        sequence.Current = 1;
        var opened = await approvals.OpenAsync(QuestionRequest(), 1);
        published.ShouldBeEmpty("the request is announced once its event is recorded, not when its row is made");

        await approvals.AnnounceAsync(opened);
        await approvals.AnnounceAsync(opened);

        var requested = published.OfType<CliRunPermissionRequestedEvent>().ShouldHaveSingleItem();
        requested.RunId.ShouldBe(run.Id);
        requested.RequestId.ShouldBe(opened.Permission!.RequestId!.Value);
        requested.AgentId.ShouldBe(run.AgentId);
        requested.ThreadId.ShouldBe(run.ThreadId);
        requested.UserId.ShouldBe(run.CreatorId);
        requested.Kind.ShouldBe(CliInteractionKinds.Question);
        requested.Tool.ShouldBe("AskUserQuestion");
        requested.ExpiresAt.ShouldBe(opened.Permission.ExpiresAt!.Value);

        // 服务端重启：新的一次尝试重放到同一个序号，认回同一行
        using var replaySequence = new CliEventSequence(0);
        using var replayWatchdog = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), null, CancellationToken.None);
        var replay = NewApprovals(run, replaySequence, replayWatchdog, persistedThrough: 1, bus.Object);
        replaySequence.Current = 1;
        var reopened = await replay.OpenAsync(QuestionRequest(), 1);
        reopened.Permission!.RequestId.ShouldBe(opened.Permission.RequestId);
        await replay.AnnounceAsync(reopened);

        published.OfType<CliRunPermissionRequestedEvent>().Count().ShouldBe(1, "the replay meets a request that was announced before the restart");
    }

    /// <summary>请求有了结局（这里是回答）发一条 <see cref="CliRunPermissionResolvedEvent"/>；之后这一次尝试结束时不再为它发。</summary>
    [Fact]
    public async Task AnAnsweredRequest_IsReportedResolvedOnce()
    {
        var run = NewRun();
        var published = new List<IEvent>();
        var bus = RecordingBus(published);
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var adapter = new Mock<ICliProtocolAdapter>();
        adapter.Setup(a => a.AnswerPermissionAsync(It.IsAny<string>(), It.IsAny<CliPermissionDecision>(), It.IsAny<CancellationToken>()))
            .Callback(() => written.TrySetResult())
            .ReturnsAsync(true);

        using var sequence = new CliEventSequence(0);
        using var watchdog = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), null, CancellationToken.None);
        var approvals = NewApprovals(run, sequence, watchdog, int.MinValue, bus.Object, adapter.Object);

        sequence.Current = 1;
        var opened = await approvals.OpenAsync(QuestionRequest(), 1);
        await approvals.AnnounceAsync(opened);
        await DbContext.Set<CliRunPermissionRequest>().IgnoreQueryFilters().Where(r => r.Id == opened.Permission!.RequestId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, CliPermissionStatus.Denied));

        await RunUntilAsync(approvals, written.Task);
        await approvals.CloseAsync();

        var resolved = published.OfType<CliRunPermissionResolvedEvent>().ShouldHaveSingleItem();
        resolved.RequestId.ShouldBe(opened.Permission!.RequestId!.Value);
        resolved.Status.ShouldBe(CliPermissionStatus.Denied);
        resolved.Kind.ShouldBe(CliInteractionKinds.Question);
        resolved.UserId.ShouldBe(run.CreatorId);
        resolved.ThreadId.ShouldBe(run.ThreadId);
    }

    /// <summary>运行在回答之前结束：还在等的请求随它关掉，也报一条结局（<c>Cancelled</c>），消费方据此收回「需要你」。</summary>
    [Fact]
    public async Task ARequestStillWaitingWhenTheAttemptEnds_IsReportedCancelled()
    {
        var run = NewRun();
        var published = new List<IEvent>();
        using var sequence = new CliEventSequence(0);
        using var watchdog = new CliRunWatchdog(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), null, CancellationToken.None);
        var approvals = NewApprovals(run, sequence, watchdog, int.MinValue, RecordingBus(published).Object);

        sequence.Current = 1;
        var opened = await approvals.OpenAsync(QuestionRequest(), 1);
        await approvals.AnnounceAsync(opened);
        await approvals.CloseAsync();

        var resolved = published.OfType<CliRunPermissionResolvedEvent>().ShouldHaveSingleItem();
        resolved.RequestId.ShouldBe(opened.Permission!.RequestId!.Value);
        resolved.Status.ShouldBe(CliPermissionStatus.Cancelled);
    }

    private static CliRun NewRun() => new()
    {
        Id = Guid.NewGuid(),
        AgentId = Guid.NewGuid(),
        ThreadId = Guid.NewGuid(),
        CreatorId = Guid.NewGuid(),
        Status = CliRunStatus.Running,
        Prompt = "p"
    };

    private static CliAgentEvent QuestionRequest() => new()
    {
        Type = CliAgentEventType.PermissionRequest,
        Tool = "AskUserQuestion",
        Permission = new CliAgentPermission
        {
            ProtocolKey = "req-q",
            Kind = CliInteractionKinds.Question,
            Options = [new CliPermissionOption("allow_once", "Answer", CliPermissionOptionKinds.AllowOnce)]
        }
    };

    private CliRunApprovals NewApprovals(
        CliRun run, CliEventSequence sequence, CliRunWatchdog watchdog, int persistedThrough, IEventBus bus, ICliProtocolAdapter? adapter = null)
        => new(
            run, adapter ?? Mock.Of<ICliProtocolAdapter>(), sequence, watchdog, ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            new CliRunSignalHub(),
            new CliApprovalOptions { Timeout = TimeSpan.FromMinutes(5), PollInterval = TimeSpan.FromMilliseconds(20) },
            persistedThrough,
            (_, _) => Task.CompletedTask,
            NullLogger.Instance,
            bus);

    private static Mock<IEventBus> RecordingBus(List<IEvent> published)
    {
        var bus = new Mock<IEventBus>();
        bus.Setup(b => b.PublishAsync(It.IsAny<CliRunPermissionRequestedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<CliRunPermissionRequestedEvent, CancellationToken>((e, _) => { lock (published) { published.Add(e); } })
            .Returns(Task.CompletedTask);
        bus.Setup(b => b.PublishAsync(It.IsAny<CliRunPermissionResolvedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<CliRunPermissionResolvedEvent, CancellationToken>((e, _) => { lock (published) { published.Add(e); } })
            .Returns(Task.CompletedTask);
        return bus;
    }

    private static async Task RunForAsync(CliRunApprovals approvals, TimeSpan duration)
    {
        using var stop = new CancellationTokenSource(duration);
        await approvals.RunAsync(stop.Token);
    }

    /// <summary>后台循环跑到 <paramref name="done"/> 完成再停；停下时正在写出的那个回答照样写完（它不随令牌取消）。</summary>
    private static async Task RunUntilAsync(CliRunApprovals approvals, Task done)
    {
        using var stop = new CancellationTokenSource();
        var loop = approvals.RunAsync(stop.Token);
        try
        {
            await done.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            await stop.CancelAsync();
            await loop;
        }
    }
}
