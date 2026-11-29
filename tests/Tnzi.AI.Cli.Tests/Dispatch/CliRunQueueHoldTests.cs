namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 暂停认领用的 DbContext：运行、事件、绑定、运行时、等回答的请求与暂停本身。
/// </summary>
public class CliQueueHoldDbContext : TnziDbContext<CliQueueHoldDbContext>
{
    public CliQueueHoldDbContext(DbContextOptions<CliQueueHoldDbContext> options, ICurrentUser currentUser)
        : base(options, currentUser)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new CliRunConfiguration());
        modelBuilder.ApplyConfiguration(new CliRunMessageConfiguration());
        modelBuilder.ApplyConfiguration(new CliAgentBindingConfiguration());
        modelBuilder.ApplyConfiguration(new CliRuntimeConfiguration());
        modelBuilder.ApplyConfiguration(new CliRunPermissionRequestConfiguration());
        modelBuilder.ApplyConfiguration(new CliRunQueueHoldConfiguration());
        base.OnModelCreating(modelBuilder);
        TestHelper.ApplySqliteUtcDateTimeConverter(modelBuilder, Database.ProviderName);
    }
}

/// <summary>
/// 暂停认领（文档 §6.5「暂停认领」）：入队照常，队列处理器不认领新运行、不开始排队中的运行；
/// 已经在执行的照常（取消、接回留在执行宿主上的进程）；恢复之后按原来的次序开始。
/// </summary>
/// <remarks>
/// 跑队列循环的用例用一个可切换的 <see cref="ICliRunQueueControl"/> 替身：SQLite 内存库只有一条连接，
/// 测试线程不能在循环查询的同时写库。持久化的那一份（<see cref="CliRunQueueControl"/>）在不跑循环的用例里单独测。
/// </remarks>
public class CliRunQueueHoldTests : IntegratedTestBase<CliQueueHoldDbContext>
{
    private static readonly Guid AgentId = Guid.Parse("11111111-1111-1111-1111-1111111111a7");
    private static readonly Guid RuntimeId = Guid.Parse("22222222-2222-2222-2222-2222222222a7");
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private readonly SwitchableQueueControl _switch = new();
    private bool _useSwitch;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<CliRun, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliRun, Guid>>();
        services.AddScoped<IRepository<CliRunMessage, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliRunMessage, Guid>>();
        services.AddScoped<IRepository<CliAgentBinding, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliAgentBinding, Guid>>();
        services.AddScoped<IRepository<CliRuntime, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliRuntime, Guid>>();
        services.AddScoped<IRepository<CliRunPermissionRequest, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliRunPermissionRequest, Guid>>();
        services.AddScoped<IRepository<CliRunQueueHold, Guid>, EFCoreRepository<CliQueueHoldDbContext, CliRunQueueHold, Guid>>();

        // 跑循环的用例用替身，其余用真的那一份
        services.AddScoped<ICliRunQueueControl>(sp => _useSwitch
            ? _switch
            : new CliRunQueueControl(
                sp.GetRequiredService<IRepository<CliRunQueueHold, Guid>>(),
                sp.GetRequiredService<IRepository<CliRun, Guid>>(),
                sp.GetRequiredService<IOptionsMonitor<CliAgentOptions>>(),
                NullLogger<CliRunQueueControl>.Instance,
                sp.GetRequiredService<IRepository<CliRunPermissionRequest, Guid>>(),
                sp.GetService<ICurrentUser>()));
        services.AddSingleton<IOptionsMonitor<CliAgentOptions>>(_ => Options);
    }

    private MutableOptionsMonitor Options { get; } = new(new CliAgentOptions
    {
        Enabled = true,
        PollInterval = Poll,
        // 租约很长：续租不在测试期间触发（SQLite 内存库只有一条连接，不让它与认领循环并发访问）
        LeaseDuration = TimeSpan.FromMinutes(30),
        MaxConcurrentRuns = 1
    });

    // ── 持久化的暂停 ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Hold_IsPersisted_SecondHoldKeepsTheFirst_AndReleaseLiftsIt()
    {
        var control = Control();

        (await control.IsHeldAsync()).ShouldBeFalse();
        (await control.HoldAsync("  database maintenance  ")).ShouldBeTrue();
        (await control.HoldAsync("someone else")).ShouldBeFalse("the queue was already on hold");

        // 另一个作用域（另一个请求、另一个副本）看得见：暂停在数据库里，不在这个实例里
        var other = Control();
        (await other.IsHeldAsync()).ShouldBeTrue();
        var status = await other.GetStatusAsync();
        status.Held.ShouldBeTrue();
        status.HeldByConfiguration.ShouldBeFalse();
        status.HoldReason.ShouldBe("database maintenance", "the first hold's reason is kept, trimmed");
        status.HeldById.ShouldBe(TestHelper.DefaultTestUserId);
        status.HeldSince.ShouldNotBeNull();

        (await other.ReleaseAsync()).ShouldBeTrue();
        (await Control().IsHeldAsync()).ShouldBeFalse();
        (await Control().ReleaseAsync()).ShouldBeFalse("there was nothing to release");
        (await DbContext.Set<CliRunQueueHold>().CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task HoldClaimsOption_HoldsWithoutARow_AndReleaseDoesNotLiftIt()
    {
        Options.CurrentValue = Options.CurrentValue.With(o => o.HoldClaims = true);
        var control = Control();

        (await control.IsHeldAsync()).ShouldBeTrue();
        (await control.ReleaseAsync()).ShouldBeFalse();
        (await control.IsHeldAsync()).ShouldBeTrue("the configuration still holds the queue");
        var status = await control.GetStatusAsync();
        status.Held.ShouldBeTrue();
        status.HeldByConfiguration.ShouldBeTrue();
        status.HeldSince.ShouldBeNull();

        Options.CurrentValue = Options.CurrentValue.With(o => o.HoldClaims = false);
        (await control.IsHeldAsync()).ShouldBeFalse();
    }

    // ── 入队 ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EnqueueWhileHeld_IsAccepted_AndTheRunIsVisibleAsQueued()
    {
        await SeedBindingAsync();
        (await Control().HoldAsync("switching to the standby site")).ShouldBeTrue();

        var result = await CreateDispatcher().EnqueueAsync(new CliRunRequestDto { AgentId = AgentId, Prompt = "hello" });

        result.Succeeded.ShouldBeTrue(result.Message);
        var run = await DbContext.Set<CliRun>().AsNoTracking().SingleAsync(r => r.Id == result.Data);
        run.Status.ShouldBe(CliRunStatus.Queued);

        var status = await Control().GetStatusAsync();
        status.Held.ShouldBeTrue();
        status.QueuedCount.ShouldBe(1);
        status.Queued.ShouldHaveSingleItem().RunId.ShouldBe(result.Data);
        status.InFlightCount.ShouldBe(0);
    }

    // ── 读出队列 ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Status_ListsEveryInFlightRun_AndTheQueueInClaimOrder()
    {
        var now = DateTime.UtcNow;
        var dispatched = Run(CliRunStatus.Dispatched, now.AddMinutes(-9), r =>
        {
            r.ClaimedByHostId = "web-1";
            r.DispatchedAt = now.AddMinutes(-2);
            r.LeaseExpiresAt = now.AddMinutes(1);
        });
        var detached = Run(CliRunStatus.Running, now.AddMinutes(-8), r =>
        {
            r.ClaimedByHostId = "web-2";
            r.DispatchedAt = now.AddMinutes(-5);
            r.StartedAt = now.AddMinutes(-5);
            r.ReattachHandle = "proc-1";
            r.LeaseExpiresAt = now.AddMinutes(-1);
        });
        var asking = Run(CliRunStatus.Running, now.AddMinutes(-7), r =>
        {
            r.DispatchedAt = now.AddMinutes(-4);
            r.StartedAt = now.AddMinutes(-4);
            r.LeaseExpiresAt = now.AddMinutes(1);
            r.ThreadId = Guid.NewGuid();
            r.CreatorId = Guid.NewGuid();
        });
        var waitingForTasks = Run(CliRunStatus.Running, now.AddMinutes(-6), r =>
        {
            r.DispatchedAt = now.AddMinutes(-3);
            r.LeaseExpiresAt = now.AddMinutes(1);
            r.AwaitingFollowUp = true;
        });
        var first = Run(CliRunStatus.Queued, now.AddMinutes(-3), r => r.Priority = 5);
        var second = Run(CliRunStatus.Queued, now.AddMinutes(-4));
        var third = Run(CliRunStatus.Queued, now.AddMinutes(-2));
        var cancelled = Run(CliRunStatus.Queued, now.AddMinutes(-5), r => r.CancelRequested = true);
        var done = Run(CliRunStatus.Completed, now.AddMinutes(-10));
        DbContext.Set<CliRun>().AddRange(dispatched, detached, asking, waitingForTasks, first, second, third, cancelled, done);
        DbContext.Set<CliRunPermissionRequest>().Add(new CliRunPermissionRequest
        {
            RunId = asking.Id,
            Sequence = 3,
            ProtocolKey = "req-1",
            ExpiresAt = now.AddMinutes(5)
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var status = await Control().GetStatusAsync(maxQueuedRuns: 2);

        status.Held.ShouldBeFalse();
        status.InFlightCount.ShouldBe(4);
        status.InFlight.Select(e => e.RunId).ShouldBe([dispatched.Id, detached.Id, asking.Id, waitingForTasks.Id], ignoreOrder: true);
        var byId = status.InFlight.ToDictionary(e => e.RunId);
        byId[dispatched.Id].ClaimedByHostId.ShouldBe("web-1");
        byId[dispatched.Id].Status.ShouldBe(CliRunStatus.Dispatched);
        byId[detached.Id].Reattachable.ShouldBeTrue();
        byId[detached.Id].Detached.ShouldBeTrue("its lease ran out and nobody has picked it up yet");
        byId[asking.Id].AwaitingAnswer.ShouldBeTrue();
        byId[asking.Id].ThreadId.ShouldBe(asking.ThreadId);
        byId[asking.Id].UserId.ShouldBe(asking.CreatorId);
        byId[asking.Id].Detached.ShouldBeFalse();
        byId[waitingForTasks.Id].AwaitingFollowUp.ShouldBeTrue();
        byId[waitingForTasks.Id].AwaitingAnswer.ShouldBeFalse();

        status.QueuedCount.ShouldBe(3, "a queued run someone asked to cancel is not waiting for a claim");
        status.Queued.Select(e => e.RunId).ShouldBe([first.Id, second.Id], "higher priority first, then the earlier one");

        (await Control().GetStatusAsync(maxQueuedRuns: 0)).Queued.ShouldBeEmpty();
    }

    // ── 队列处理器 ────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhileHeld_NothingStarts_AndOnceReleased_QueuedRunsStartInTheirUsualOrder()
    {
        var now = DateTime.UtcNow;
        var low = Run(CliRunStatus.Queued, now.AddMinutes(-3));
        var high = Run(CliRunStatus.Queued, now.AddMinutes(-1), r => r.Priority = 5);
        var later = Run(CliRunStatus.Queued, now.AddMinutes(-2));
        DbContext.Set<CliRun>().AddRange(low, high, later);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        _useSwitch = true;
        _switch.Held = true;
        var processor = CreateProcessor(blockUntilCancelled: false, out _);

        await processor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(Poll * 15);
            processor.Started.ShouldBeEmpty("a held queue starts no queued run");

            _switch.Held = false;
            await processor.WaitForStartsAsync(3).WaitAsync(TestTimeout);
            processor.Started.ShouldBe([high.Id, low.Id, later.Id]);
        }
        finally
        {
            await processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task ARunAlreadyExecuting_KeepsRunningWhileHeld_AndCanStillBeCancelled()
    {
        var run = Run(CliRunStatus.Queued, DateTime.UtcNow.AddMinutes(-1));
        DbContext.Set<CliRun>().Add(run);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        _useSwitch = true;
        var processor = CreateProcessor(blockUntilCancelled: true, out var cancellations);

        await processor.StartAsync(CancellationToken.None);
        try
        {
            await processor.WaitForStartsAsync(1).WaitAsync(TestTimeout);

            _switch.Held = true;
            await Task.Delay(Poll * 15);
            processor.Cancelled.ShouldBeEmpty("holding the queue must not stop a run that is executing");

            cancellations.TryCancel(run.Id).ShouldBeTrue();
            await processor.WaitForCancellationAsync(run.Id).WaitAsync(TestTimeout);
            processor.Started.ShouldBe([run.Id], "the run is not claimed again");
        }
        finally
        {
            await processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task WhileHeld_AProcessLeftOnItsHostIsReattached_ButNoQueuedRunIsClaimed()
    {
        var now = DateTime.UtcNow;
        var left = Run(CliRunStatus.Running, now.AddMinutes(-10), r =>
        {
            r.ReattachHandle = "proc-7";
            r.DetachedAt = now.AddMinutes(-1);
            r.StartedAt = now.AddMinutes(-9);
            r.DispatchedAt = now.AddMinutes(-9);
            r.LeaseExpiresAt = now.AddMinutes(-1);
        });
        var queued = Run(CliRunStatus.Queued, now.AddMinutes(-20), r => r.Priority = 9);
        DbContext.Set<CliRun>().AddRange(left, queued);
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        var processor = CreateProcessor(blockUntilCancelled: false, out _);
        using var slots = new SemaphoreSlim(2, 2);

        (await processor.TryStartNextAsync(slots, claimsHeld: true, CancellationToken.None)).ShouldBeTrue();
        await processor.WaitForStartsAsync(1).WaitAsync(TestTimeout);
        (await processor.TryStartNextAsync(slots, claimsHeld: true, CancellationToken.None)).ShouldBeFalse();

        processor.Started.ShouldBe([left.Id]);
        (await DbContext.Set<CliRun>().AsNoTracking().SingleAsync(r => r.Id == queued.Id)).Status.ShouldBe(CliRunStatus.Queued);

        // 对照：不暂停时同一条排队的运行被认领
        (await processor.TryStartNextAsync(slots, claimsHeld: false, CancellationToken.None)).ShouldBeTrue();
        await processor.WaitForStartsAsync(2).WaitAsync(TestTimeout);
        processor.Started.ShouldBe([left.Id, queued.Id]);
    }

    // ── 辅助 ──────────────────────────────────────────────────────────────────

    private ICliRunQueueControl Control()
        => ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<ICliRunQueueControl>();

    private static CliRun Run(CliRunStatus status, DateTime createdAt, Action<CliRun>? configure = null)
    {
        var run = new CliRun
        {
            Id = Guid.NewGuid(),
            AgentId = AgentId,
            CliRuntimeId = RuntimeId,
            Status = status,
            Prompt = "do the thing",
            CreationTime = createdAt
        };
        configure?.Invoke(run);
        return run;
    }

    private RecordingProcessor CreateProcessor(bool blockUntilCancelled, out CliRunCancellationRegistry cancellations)
    {
        cancellations = new CliRunCancellationRegistry();
        return new RecordingProcessor(
            ServiceProvider.GetRequiredService<IServiceScopeFactory>(), cancellations, Options, blockUntilCancelled);
    }

    private CliAgentDispatcher CreateDispatcher()
        => new(
            ServiceProvider.GetRequiredService<IRepository<CliRun, Guid>>(),
            ServiceProvider.GetRequiredService<IRepository<CliRunMessage, Guid>>(),
            ServiceProvider.GetRequiredService<IRepository<CliAgentBinding, Guid>>(),
            ServiceProvider.GetRequiredService<IRepository<CliRuntime, Guid>>(),
            new Mock<IRepository<AgentThread, Guid>>().Object,
            TestAgents.Repository(AgentId),
            new CliRunSignalHub(),
            new CliRunCancellationRegistry(),
            Options,
            ServiceProvider);

    private async Task SeedBindingAsync()
    {
        DbContext.Set<CliAgentBinding>().Add(new CliAgentBinding
        {
            AgentId = AgentId,
            CliRuntimeId = RuntimeId,
            WorkDirectoryMode = CliWorkDirectoryMode.PerRun
        });
        DbContext.Set<CliRuntime>().Add(new CliRuntime
        {
            Id = RuntimeId,
            HostId = "TEST-HOST",
            ProviderKey = "claude",
            Name = "claude @ TEST-HOST",
            ExecutablePath = "/usr/bin/claude",
            Status = CliRuntimeStatus.Online
        });
        await DbContext.SaveChangesAsync();
        DbContext.ChangeTracker.Clear();
    }

    /// <summary>执行替身：记下开始执行的运行；按需一直跑到被取消（模拟正在执行的运行）。</summary>
    private sealed class RecordingProcessor(
        IServiceScopeFactory scopeFactory,
        CliRunCancellationRegistry cancellations,
        IOptionsMonitor<CliAgentOptions> options,
        bool blockUntilCancelled)
        : CliRunQueueProcessor(scopeFactory, new CliRunSignalHub(), cancellations, options, NullLogger<CliRunQueueProcessor>.Instance)
    {
        private readonly List<Guid> _started = [];
        private readonly List<Guid> _cancelled = [];

        public IReadOnlyList<Guid> Started
        {
            get
            {
                lock (_started)
                {
                    return [.. _started];
                }
            }
        }

        public IReadOnlyList<Guid> Cancelled
        {
            get
            {
                lock (_cancelled)
                {
                    return [.. _cancelled];
                }
            }
        }

        public async Task WaitForStartsAsync(int count)
        {
            while (Started.Count < count)
            {
                await Task.Delay(10);
            }
        }

        public async Task WaitForCancellationAsync(Guid runId)
        {
            while (!Cancelled.Contains(runId))
            {
                await Task.Delay(10);
            }
        }

        internal override async Task ExecuteRunAsync(Guid runId, CancellationToken cancellationToken)
        {
            lock (_started)
            {
                _started.Add(runId);
            }

            if (!blockUntilCancelled)
            {
                return;
            }

            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                lock (_cancelled)
                {
                    _cancelled.Add(runId);
                }
            }
        }
    }

    /// <summary>只回答「此刻暂停了没有」的替身。</summary>
    private sealed class SwitchableQueueControl : ICliRunQueueControl
    {
        private volatile bool _held;

        public bool Held
        {
            get => _held;
            set => _held = value;
        }

        public Task<bool> IsHeldAsync(CancellationToken cancellationToken = default) => Task.FromResult(_held);

        public Task<bool> HoldAsync(string? reason = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ReleaseAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CliRunQueueStatus> GetStatusAsync(int maxQueuedRuns = 100, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class MutableOptionsMonitor(CliAgentOptions value) : IOptionsMonitor<CliAgentOptions>
    {
        private volatile CliAgentOptions _value = value;

        public CliAgentOptions CurrentValue
        {
            get => _value;
            set => _value = value;
        }

        public CliAgentOptions Get(string? name) => _value;

        public IDisposable? OnChange(Action<CliAgentOptions, string?> listener) => null;
    }
}

internal static class CliAgentOptionsTestExtensions
{
    /// <summary>一份改了几项的副本（运行期换配置 = 换一个实例，不改正在被读的那一个）。</summary>
    public static CliAgentOptions With(this CliAgentOptions options, Action<CliAgentOptions> change)
    {
        var copy = new CliAgentOptions
        {
            Enabled = options.Enabled,
            PollInterval = options.PollInterval,
            LeaseDuration = options.LeaseDuration,
            MaxConcurrentRuns = options.MaxConcurrentRuns,
            HoldClaims = options.HoldClaims
        };
        change(copy);
        return copy;
    }
}
