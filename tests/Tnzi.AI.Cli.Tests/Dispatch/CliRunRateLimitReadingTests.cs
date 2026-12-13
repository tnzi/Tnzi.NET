using System.Runtime.CompilerServices;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// CLI 背后账号的额度读数（正常、接近上限、被拒）交给消费方的 <see cref="ICliRateLimitReadingHandler"/>，
/// 连同运行的人、CLI 与登录；没有注册实现时运行照旧。
/// </summary>
/// <remarks>
/// 跑的是真实的 <see cref="CliRunExecutor"/> + SQLite 仓储，只有进程与协议层是假的。
/// </remarks>
public class CliRunRateLimitReadingTests : IntegratedTestBase<CliBudgetDbContext>
{
    private static readonly Guid AgentId = Guid.Parse("11111111-1111-1111-1111-1111111111c1");
    private static readonly Guid RuntimeId = Guid.Parse("22222222-2222-2222-2222-2222222222c2");
    private static readonly Guid ThreadId = Guid.Parse("33333333-3333-3333-3333-3333333333c3");
    private static readonly Guid CreatorId = Guid.Parse("44444444-4444-4444-4444-4444444444c4");
    private static readonly DateTimeOffset ResetsAt = new(2026, 12, 12, 3, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);

    private readonly string _workspaces = TestScratch.NewPath("rate-readings");

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<CliRun, Guid>, EFCoreRepository<CliBudgetDbContext, CliRun, Guid>>();
        services.AddScoped<IRepository<CliRunMessage, Guid>, EFCoreRepository<CliBudgetDbContext, CliRunMessage, Guid>>();
        services.AddScoped<IRepository<CliAgentBinding, Guid>, EFCoreRepository<CliBudgetDbContext, CliAgentBinding, Guid>>();
        services.AddScoped<IRepository<CliRuntime, Guid>, EFCoreRepository<CliBudgetDbContext, CliRuntime, Guid>>();
    }

    public override void Dispose()
    {
        TestScratch.Delete(_workspaces);

        base.Dispose();
    }

    [Fact]
    public async Task AllowedWarningAndRejectedReadings_AreEachHandedOver_WithWhoseRunAndWhichSignIn()
    {
        var run = await SeedRunAsync();
        var readings = new RecordingReadings();
        var adapter = new ScriptedAdapter(
        [
            [Reading(CliRateLimitStatuses.Allowed, "five_hour"), Reading(CliRateLimitStatuses.Warning, "seven_day"),
             Reading(CliRateLimitStatuses.Rejected, "five_hour"), Refusal("five_hour")]
        ], [Limited()]);

        await CreateExecutor(adapter, readings, signIns: ["sub-1"]).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        readings.Calls.Select(c => (c.Reading.Status, c.Reading.RateLimitType, c.Refused)).ShouldBe(
        [
            (CliRateLimitStatuses.Allowed, "five_hour", false),
            (CliRateLimitStatuses.Warning, "seven_day", false),
            (CliRateLimitStatuses.Rejected, "five_hour", false),
            (CliRateLimitStatuses.Rejected, "five_hour", true)
        ]);
        readings.Calls.ShouldAllBe(c => c.Reading.ResetsAt == ResetsAt);

        var first = readings.Calls[0];
        first.RunId.ShouldBe(run.Id);
        first.AgentId.ShouldBe(AgentId);
        first.ThreadId.ShouldBe(ThreadId);
        first.CreatorId.ShouldBe(CreatorId);
        first.ProviderKey.ShouldBe("claude");
        first.HostName.ShouldNotBeNullOrWhiteSpace();
        first.SignInId.ShouldBe("sub-1");

        (await ReloadAsync(run.Id)).FailureReason.ShouldBe(CliRunFailureReason.UsageLimit);
    }

    [Fact]
    public async Task WithoutAHandler_TheRunIsUnchanged_AndTheReadingStaysOnTheEvent()
    {
        var run = await SeedRunAsync();
        var adapter = new ScriptedAdapter([[Reading(CliRateLimitStatuses.Warning, "five_hour"), Text("the answer")]], [Answered()]);

        await CreateExecutor(adapter, readings: null).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        var persisted = await ReloadAsync(run.Id);
        persisted.Status.ShouldBe(CliRunStatus.Completed);
        persisted.Output.ShouldBe("the answer");

        var stored = await DbContext.Set<CliRunMessage>().AsNoTracking().IgnoreQueryFilters()
            .SingleAsync(m => m.RunId == run.Id && m.Status == "rate_limit");
        var replayed = CliRunMessageConverter.ToEvent(stored);
        replayed.Input.ShouldBeNull();
        var reading = replayed.RateLimit.ShouldNotBeNull("the event stream reads persisted rows, so the reading must survive them");
        reading.Status.ShouldBe(CliRateLimitStatuses.Warning);
        reading.RateLimitType.ShouldBe("five_hour");
        reading.ResetsAt.ShouldBe(ResetsAt);
    }

    [Fact]
    public async Task AFailingHandler_IsIgnored_AndTheRunCompletes()
    {
        var run = await SeedRunAsync();
        var readings = new RecordingReadings(fail: true);
        var adapter = new ScriptedAdapter([[Reading(CliRateLimitStatuses.Allowed, "five_hour"), Text("the answer")]], [Answered()]);

        await CreateExecutor(adapter, readings).ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        readings.Calls.Count.ShouldBe(1);
        (await ReloadAsync(run.Id)).Status.ShouldBe(CliRunStatus.Completed);
    }

    [Fact]
    public async Task AfterSwitchingSignIns_ReadingsAreFiledUnderTheNewOne()
    {
        var run = await SeedRunAsync();
        var readings = new RecordingReadings();
        var limits = new SwitchingLimitHandler();
        var adapter = new ScriptedAdapter(
        [
            [Reading(CliRateLimitStatuses.Rejected, "five_hour"), Refusal("five_hour")],
            [Reading(CliRateLimitStatuses.Allowed, "five_hour"), Text("the answer")]
        ], [Limited(), Answered()]);

        await CreateExecutor(adapter, readings, signIns: ["primary", "fallback"], limits: limits)
            .ExecuteAsync(run.Id, CancellationToken.None).WaitAsync(TestTimeout);

        (await ReloadAsync(run.Id)).Status.ShouldBe(CliRunStatus.Completed);
        limits.Calls.ShouldHaveSingleItem().SignInId.ShouldBe("primary");
        readings.Calls.Select(c => (c.SignInId, c.Reading.Status)).ShouldBe(
        [
            ("primary", CliRateLimitStatuses.Rejected),
            ("primary", CliRateLimitStatuses.Rejected),
            ("fallback", CliRateLimitStatuses.Allowed)
        ]);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static CliAgentEvent Reading(string status, string window) => new()
    {
        Type = CliAgentEventType.Status,
        Status = "rate_limit",
        Content = status,
        RateLimit = new CliRateLimitReading { Status = status, RateLimitType = window, ResetsAt = ResetsAt }
    };

    private static CliAgentEvent Refusal(string window) => new()
    {
        Type = CliAgentEventType.Status,
        Status = "usage_limit",
        Content = "You've hit your session limit",
        RateLimit = new CliRateLimitReading { Status = CliRateLimitStatuses.Rejected, RateLimitType = window, ResetsAt = ResetsAt }
    };

    private static CliAgentEvent Text(string content) => new() { Type = CliAgentEventType.Text, Content = content };

    private static CliAgentResult Limited() => new()
    {
        Status = CliRunStatus.Failed,
        FailureReason = CliRunFailureReason.UsageLimit,
        Error = "You've hit your session limit",
        SessionId = "limited-session",
        UsageLimitResetsAt = ResetsAt,
        DurationMs = 5
    };

    private static CliAgentResult Answered() => new()
    {
        Status = CliRunStatus.Completed,
        Output = "the answer",
        SessionId = "answered-session",
        DurationMs = 10
    };

    private async Task<CliRun> SeedRunAsync()
    {
        DbContext.Set<CliAgentBinding>().Add(new CliAgentBinding
        {
            AgentId = AgentId,
            CliRuntimeId = RuntimeId,
            MaterializeSkills = false,
            InjectAgentInstructions = false,
            WorkDirectoryMode = CliWorkDirectoryMode.PerThread
        });
        DbContext.Set<CliRuntime>().Add(new CliRuntime
        {
            Id = RuntimeId,
            HostId = "TEST-HOST",
            ProviderKey = "claude",
            Name = "claude @ TEST-HOST",
            ExecutablePath = "/nonexistent/claude",
            Status = CliRuntimeStatus.Online
        });
        var run = new CliRun
        {
            AgentId = AgentId,
            CliRuntimeId = RuntimeId,
            ThreadId = ThreadId,
            CreatorId = CreatorId,
            Status = CliRunStatus.Dispatched,
            ClaimedByHostId = "TEST-HOST",
            DispatchedAt = DateTime.UtcNow,
            LeaseExpiresAt = DateTime.UtcNow.AddMinutes(5),
            Prompt = "how much is left?"
        };
        DbContext.Set<CliRun>().Add(run);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
        return run;
    }

    private async Task<CliRun> ReloadAsync(Guid runId)
        => await DbContext.Set<CliRun>().AsNoTracking().IgnoreQueryFilters().FirstAsync(r => r.Id == runId);

    private CliRunExecutor CreateExecutor(
        ICliProtocolAdapter adapter, ICliRateLimitReadingHandler? readings, IReadOnlyList<string>? signIns = null,
        ICliUsageLimitHandler? limits = null)
    {
        var runs = ServiceProvider.GetRequiredService<IRepository<CliRun, Guid>>();
        var descriptor = new CliProviderDescriptor
        {
            Key = "claude",
            DisplayName = "Claude Code",
            Protocol = CliAgentProtocol.StreamJson,
            DefaultExecutable = "claude"
        };
        var registry = new Mock<ICliProviderRegistry>();
        registry.Setup(r => r.Find("claude")).Returns(descriptor);

        var adapters = new Mock<ICliProtocolAdapterFactory>();
        adapters.Setup(f => f.IsImplemented(CliAgentProtocol.StreamJson)).Returns(true);
        adapters.Setup(f => f.Create(CliAgentProtocol.StreamJson)).Returns(adapter);

        var workspaceRoot = Path.Combine(_workspaces, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspaceRoot);
        var workspace = new CliWorkspace
        {
            RootDirectory = workspaceRoot,
            WorkDirectory = workspaceRoot,
            OutputDirectory = workspaceRoot,
            LogDirectory = workspaceRoot
        };
        var preparer = new Mock<ICliWorkspacePreparer>();
        preparer.Setup(p => p.PrepareAsync(It.IsAny<ICliHostTarget>(), It.IsAny<CliRunContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(workspace);
        preparer.Setup(p => p.ReuseAsync(It.IsAny<ICliHostTarget>(), It.IsAny<string>(), It.IsAny<CliRunContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CliWorkspace?)null);

        var agents = new Mock<IRepository<Agent, Guid>>();
        agents.Setup(r => r.GetAsync(AgentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Agent { Id = AgentId, Name = "agent" });

        var options = new Mock<IOptionsMonitor<CliAgentOptions>>();
        options.Setup(m => m.CurrentValue).Returns(new CliAgentOptions { Enabled = true });

        return new CliRunExecutor(
            runs,
            ServiceProvider.GetRequiredService<IRepository<CliRunMessage, Guid>>(),
            ServiceProvider.GetRequiredService<IRepository<CliAgentBinding, Guid>>(),
            ServiceProvider.GetRequiredService<IRepository<CliRuntime, Guid>>(),
            agents.Object,
            registry.Object,
            adapters.Object,
            TestCliHost.Starting(() => new FakeProcess()),
            preparer.Object,
            Mock.Of<ICliBriefComposer>(),
            Mock.Of<ICliMcpConfigComposer>(),
            new CliRunTokenService(runs, NullLogger<CliRunTokenService>.Instance),
            new CliLaunchEnvironmentComposer(Mock.Of<ICliAuthStatusProbe>(), NullLogger<CliLaunchEnvironmentComposer>.Instance),
            Mock.Of<IAgentSkillGrants>(),
            Mock.Of<ISkillService>(),
            new CliRunSignalHub(),
            options.Object,
            ServiceProvider.GetRequiredService<ICurrentTenant>(),
            NullLogger<CliRunExecutor>.Instance,
            ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            usageLimitHandler: limits,
            profileContributors: signIns is null ? null : [new SignInContributor(signIns)],
            rateLimitReadingHandler: readings);
    }

    private sealed class RecordingReadings(bool fail = false) : ICliRateLimitReadingHandler
    {
        public List<CliRateLimitReadingContext> Calls { get; } = [];

        public Task OnReadingAsync(CliRateLimitReadingContext context, CancellationToken cancellationToken)
        {
            Calls.Add(context);
            return fail ? throw new InvalidOperationException("the store is down") : Task.CompletedTask;
        }
    }

    private sealed class SwitchingLimitHandler : ICliUsageLimitHandler
    {
        public List<CliUsageLimitContext> Calls { get; } = [];

        public Task<CliUsageLimitDecision> OnUsageLimitAsync(CliUsageLimitContext context, CancellationToken cancellationToken)
        {
            Calls.Add(context);
            return Task.FromResult(CliUsageLimitDecision.Continue);
        }
    }

    /// <summary>每次为启动询问档案时给出名单上的下一份登录（用到最后一份为止）。</summary>
    private sealed class SignInContributor(IReadOnlyList<string> signIns) : ICliLaunchProfileContributor
    {
        private int _asked;

        public Task<CliLaunchProfile> ContributeAsync(CliLaunchProfileRequest request, CliLaunchProfile profile, CancellationToken cancellationToken)
        {
            if (request.Purpose != CliLaunchProfilePurpose.Launch)
            {
                return Task.FromResult(profile);
            }

            var signIn = signIns[Math.Min(_asked++, signIns.Count - 1)];
            return Task.FromResult(profile with { SignInId = signIn });
        }
    }

    /// <summary>每一次执行照脚本走：给出那一次的事件，然后是那一次的结果。</summary>
    private sealed class ScriptedAdapter(IReadOnlyList<IReadOnlyList<CliAgentEvent>> events, IReadOnlyList<CliAgentResult> results)
        : ICliProtocolAdapter
    {
        private int _attempt;

        public CliAgentProtocol Protocol => CliAgentProtocol.StreamJson;

        public CliProcessSpec BuildProcess(CliAgentLaunchContext context)
            => new() { ExecutablePath = context.ExecutablePath, WorkingDirectory = context.WorkingDirectory };

        public async IAsyncEnumerable<CliAgentEvent> RunAsync(
            ICliAgentTransport transport, CliAgentLaunchContext context,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            _attempt++;
            yield return new CliAgentEvent { Type = CliAgentEventType.Status, Status = "running", SessionId = $"session-{_attempt}" };
            foreach (var evt in events[_attempt - 1])
            {
                await Task.Yield();
                yield return evt;
            }
        }

        public CliAgentResult GetResult(CliSessionOutcome outcome)
            => outcome.Cancelled
                ? new CliAgentResult { Status = CliRunStatus.Cancelled, FailureReason = CliRunFailureReason.Cancelled }
                : results[_attempt - 1];
    }

    private sealed class FakeProcess : ICliProcess
    {
        public ICliAgentTransport Transport { get; } = new FakeCliAgentTransport([]);

        public int ProcessId => 4343;

        public bool HasExited { get; private set; }

        public int? ExitCode => HasExited ? 0 : null;

        public Task TerminateAsync(CancellationToken cancellationToken)
        {
            HasExited = true;
            return Task.CompletedTask;
        }

        public Task<int> WaitForExitAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
