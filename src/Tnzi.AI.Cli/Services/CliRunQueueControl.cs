namespace Tnzi.AI.Cli.Services;

/// <summary>
/// 暂停与恢复外部运行队列的认领，并读出队列此刻的样子（文档 §6.5「暂停认领」）。
/// </summary>
/// <remarks>
/// <para>
/// 给计划内的维护用（停数据库、切到备用站点）：暂停之后入队照常（运行被接受、落库、以 Queued 可见），
/// 所有副本都不再认领新运行、不再开始排队中的运行；已经在执行的照常跑完，续租、重新附着（服务端重启后接回留在执行宿主上的进程）
/// 与取消都不受影响。等 <see cref="CliRunQueueStatus.InFlightCount"/> 降到使用方要的程度再停服务，维护完恢复，排着的运行按原来的次序开始。
/// </para>
/// <para>
/// 暂停存在数据库里（<see cref="CliRunQueueHold"/>），任一副本暂停、任一副本恢复，所有副本在下一个轮询间隔内看到。
/// 配置 <c>AI:Cli:HoldClaims</c> 是另一个来源（例如让一个刚起来的副本先不认领），两者任一成立即暂停；这里的恢复只删掉数据库里的暂停，不改配置。
/// </para>
/// <para>
/// 系统身份、跨租户：不判定可见性，<b>不挂到面向用户的端点上</b>。使用方从自己的管理操作里调，自己先做授权。
/// </para>
/// </remarks>
public interface ICliRunQueueControl
{
    /// <summary>
    /// 暂停认领。已经暂停时什么都不改（保留原来的原因与时间）。
    /// </summary>
    /// <param name="reason">为什么暂停（展示用，最长 1000 字符）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>这一次调用把队列暂停了为 true；之前就已经暂停为 false。</returns>
    Task<bool> HoldAsync(string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 恢复认领（删掉数据库里的暂停）。配置 <c>AI:Cli:HoldClaims</c> 为 true 时队列仍然暂停，见 <see cref="CliRunQueueStatus.HeldByConfiguration"/>。
    /// </summary>
    /// <returns>删掉了一条暂停为 true；本来就没有为 false。</returns>
    Task<bool> ReleaseAsync(CancellationToken cancellationToken = default);

    /// <summary>此刻是否暂停（数据库里的暂停或配置）。队列处理器每轮读它。</summary>
    Task<bool> IsHeldAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 读出暂停状态、进行中的运行（全部）与排队中的运行（按认领次序的前 <paramref name="maxQueuedRuns"/> 条）。
    /// </summary>
    /// <param name="maxQueuedRuns">最多列出多少条排队中的运行（0 = 只要计数）。计数总是全部的。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<CliRunQueueStatus> GetStatusAsync(int maxQueuedRuns = 100, CancellationToken cancellationToken = default);
}

/// <summary>队列此刻的样子。</summary>
public sealed record CliRunQueueStatus
{
    /// <summary>此刻是否暂停认领（数据库里的暂停或配置）。</summary>
    public required bool Held { get; init; }

    /// <summary>配置 <c>AI:Cli:HoldClaims</c> 为 true（<see cref="ICliRunQueueControl.ReleaseAsync"/> 解除不了它）。</summary>
    public required bool HeldByConfiguration { get; init; }

    /// <summary>数据库里的暂停从什么时候起（UTC）；没有为 null。</summary>
    public DateTime? HeldSince { get; init; }

    /// <summary>谁暂停的。</summary>
    public Guid? HeldById { get; init; }

    /// <summary>暂停原因。</summary>
    public string? HoldReason { get; init; }

    /// <summary>
    /// 进行中的运行数（Dispatched 与 Running，所有副本、所有租户），含等着被接回进程的（<see cref="CliRunQueueEntry.Detached"/>）
    /// 与等后台任务的（<see cref="CliRunQueueEntry.AwaitingFollowUp"/>）。
    /// </summary>
    public required int InFlightCount { get; init; }

    /// <summary>排队中的运行数（Queued 且没人要求取消，所有租户）。</summary>
    public required int QueuedCount { get; init; }

    /// <summary>进行中的运行，最早派出的在前。</summary>
    public required IReadOnlyList<CliRunQueueEntry> InFlight { get; init; }

    /// <summary>排队中的运行，按认领次序（优先级大者先，同优先级先入队者先）。</summary>
    public required IReadOnlyList<CliRunQueueEntry> Queued { get; init; }
}

/// <summary>队列里的一条运行。</summary>
public sealed record CliRunQueueEntry
{
    /// <summary>运行。</summary>
    public required Guid RunId { get; init; }

    /// <summary>状态（Queued / Dispatched / Running）。</summary>
    public required CliRunStatus Status { get; init; }

    /// <summary>租户。</summary>
    public Guid? TenantId { get; init; }

    /// <summary>运行归属的用户（<c>CreatorId</c>）。</summary>
    public Guid? UserId { get; init; }

    /// <summary>Agent。</summary>
    public required Guid AgentId { get; init; }

    /// <summary>线程（对话）；独立运行为 null。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>挂在哪条框架 AgentRun 名下。</summary>
    public Guid? AgentRunId { get; init; }

    /// <summary>运行时。</summary>
    public required Guid CliRuntimeId { get; init; }

    /// <summary>入队时间（UTC）。</summary>
    public required DateTime CreatedAt { get; init; }

    /// <summary>认领它的副本（机器名）；排队中为 null。</summary>
    public string? ClaimedByHostId { get; init; }

    /// <summary>派出时间。</summary>
    public DateTime? DispatchedAt { get; init; }

    /// <summary>第一次开始执行的时间。</summary>
    public DateTime? StartedAt { get; init; }

    /// <summary>租约到期时间。</summary>
    public DateTime? LeaseExpiresAt { get; init; }

    /// <summary>进程可以重新附着（执行宿主交出了句柄）：服务端停机时它不被打回队列，进程留在执行宿主上，重启后接回（§6.13）。</summary>
    public bool Reattachable { get; init; }

    /// <summary>此刻没有服务端在驱动它（停机离开或驱动它的副本崩溃，等着被接回）。</summary>
    public bool Detached { get; init; }

    /// <summary>一轮已经回答完，在等 CLI 的后台任务完成后自己开下一轮（§6.18）。</summary>
    public bool AwaitingFollowUp { get; init; }

    /// <summary>有一个还没过期的请求在等人回答（权限、问题或计划，§6.16 / §6.17）：没人回答时它要等到请求超时。</summary>
    public bool AwaitingAnswer { get; init; }

    /// <summary>已经要求取消、还没落终态。</summary>
    public bool CancelRequested { get; init; }
}

/// <inheritdoc />
public class CliRunQueueControl : ICliRunQueueControl
{
    private readonly IRepository<CliRunQueueHold, Guid> _holds;
    private readonly IRepository<CliRun, Guid> _runs;
    private readonly IOptionsMonitor<CliAgentOptions> _options;
    private readonly ILogger<CliRunQueueControl> _logger;
    private readonly IRepository<CliRunPermissionRequest, Guid>? _requests;
    private readonly Tnzi.Security.Claims.ICurrentUser? _currentUser;
    private readonly CliRunQueueSignal? _queueSignal;

    /// <summary>初始化。</summary>
    public CliRunQueueControl(
        IRepository<CliRunQueueHold, Guid> holds,
        IRepository<CliRun, Guid> runs,
        IOptionsMonitor<CliAgentOptions> options,
        ILogger<CliRunQueueControl> logger,
        IRepository<CliRunPermissionRequest, Guid>? requests = null,
        Tnzi.Security.Claims.ICurrentUser? currentUser = null,
        CliRunQueueSignal? queueSignal = null)
    {
        _holds = Check.NotNull(holds);
        _runs = Check.NotNull(runs);
        _options = Check.NotNull(options);
        _logger = Check.NotNull(logger);
        _requests = requests;
        _currentUser = currentUser;
        _queueSignal = queueSignal;
    }

    /// <inheritdoc />
    public async Task<bool> HoldAsync(string? reason = null, CancellationToken cancellationToken = default)
    {
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmed is { Length: > Entities.Configs.CliRunQueueHoldConfiguration.ReasonMaxLength })
        {
            trimmed = trimmed[..Entities.Configs.CliRunQueueHoldConfiguration.ReasonMaxLength];
        }

        if (await HoldRowExistsAsync(cancellationToken))
        {
            return false;
        }

        var hold = new CliRunQueueHold
        {
            Id = CliRunQueueHold.QueueId,
            CreationTime = DateTime.UtcNow,
            Reason = trimmed,
            HeldById = _currentUser?.Id
        };

        try
        {
            await _holds.InsertAsync(hold, cancellationToken);
            await _holds.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // 两处同时暂停：主键唯一，后到的一方撞上先到的那一行。队列已经暂停，这一次什么都没改
            if (await HoldRowExistsAsync(CancellationToken.None))
            {
                return false;
            }

            throw;
        }

        _logger.LogWarning("CLI run queue put on hold: no replica claims new runs until it is released. Reason: {Reason}",
            trimmed ?? "(none given)");
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> ReleaseAsync(CancellationToken cancellationToken = default)
    {
        var deleted = await _holds.AsQueryable()
            .Where(h => h.Id == CliRunQueueHold.QueueId)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            return false;
        }

        _logger.LogWarning(_options.CurrentValue.HoldClaims
            ? "CLI run queue hold released, but AI:Cli:HoldClaims is still true: the queue stays on hold"
            : "CLI run queue hold released: replicas claim queued runs again");

        // 本进程的队列循环不必等满一个轮询间隔；别的副本在它们的下一个间隔里看到
        _queueSignal?.Nudge();
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> IsHeldAsync(CancellationToken cancellationToken = default)
        => _options.CurrentValue.HoldClaims || await HoldRowExistsAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<CliRunQueueStatus> GetStatusAsync(int maxQueuedRuns = 100, CancellationToken cancellationToken = default)
    {
        if (maxQueuedRuns < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxQueuedRuns), maxQueuedRuns, "Must not be negative.");
        }

        var hold = await _holds.AsQueryable()
            .Where(h => h.Id == CliRunQueueHold.QueueId)
            .FirstOrDefaultAsync(cancellationToken);
        var heldByConfiguration = _options.CurrentValue.HoldClaims;

        var runs = _runs.AcrossTenants();

        // 读整行而不是投影：多租户关闭时 TenantId 不在模型里，投影它的查询翻译不了。
        // 进行中的运行受并发上限约束，集合很小，全部列出
        var inFlight = await runs
            .Where(r => r.Status == CliRunStatus.Dispatched || r.Status == CliRunStatus.Running)
            .OrderBy(r => r.DispatchedAt)
            .ThenBy(r => r.CreationTime)
            .ToListAsync(cancellationToken);

        var queuedRuns = runs.Where(r => r.Status == CliRunStatus.Queued && !r.CancelRequested);
        var queuedCount = await queuedRuns.CountAsync(cancellationToken);
        var queued = maxQueuedRuns == 0
            ? []
            : await queuedRuns
                .OrderByDescending(r => r.Priority)
                .ThenBy(r => r.CreationTime)
                .Take(maxQueuedRuns)
                .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var awaitingAnswer = await RunsAwaitingAnswerAsync(inFlight.Select(r => r.Id).ToList(), cancellationToken);

        return new CliRunQueueStatus
        {
            Held = heldByConfiguration || hold is not null,
            HeldByConfiguration = heldByConfiguration,
            HeldSince = hold?.CreationTime,
            HeldById = hold?.HeldById,
            HoldReason = hold?.Reason,
            InFlightCount = inFlight.Count,
            QueuedCount = queuedCount,
            InFlight = inFlight.Select(r => ToEntry(r, awaitingAnswer.Contains(r.Id), now)).ToList(),
            Queued = queued.Select(r => ToEntry(r, awaitingAnswer: false, now)).ToList()
        };
    }

    private Task<bool> HoldRowExistsAsync(CancellationToken cancellationToken)
        => _holds.AsQueryable().AnyAsync(h => h.Id == CliRunQueueHold.QueueId, cancellationToken);

    /// <summary>这些运行里哪些有还没过期、还在等回答的请求。没有注册请求表（直接构造）时一条都没有。</summary>
    private async Task<HashSet<Guid>> RunsAwaitingAnswerAsync(List<Guid> runIds, CancellationToken cancellationToken)
    {
        if (_requests is null || runIds.Count == 0)
        {
            return [];
        }

        var now = DateTime.UtcNow;
        var ids = await _requests.AsQueryable()
            .IgnoreQueryFilters()
            .Where(p => runIds.Contains(p.RunId) && p.Status == CliPermissionStatus.Pending && p.ExpiresAt > now)
            .Select(p => p.RunId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. ids];
    }

    private static CliRunQueueEntry ToEntry(CliRun run, bool awaitingAnswer, DateTime now) => new()
    {
        RunId = run.Id,
        Status = run.Status,
        TenantId = run.TenantId,
        UserId = run.CreatorId,
        AgentId = run.AgentId,
        ThreadId = run.ThreadId,
        AgentRunId = run.AgentRunId,
        CliRuntimeId = run.CliRuntimeId,
        CreatedAt = run.CreationTime,
        ClaimedByHostId = run.ClaimedByHostId,
        DispatchedAt = run.DispatchedAt,
        StartedAt = run.StartedAt,
        LeaseExpiresAt = run.LeaseExpiresAt,
        Reattachable = run.ReattachHandle is not null,
        // 停机离开时记过 DetachedAt；驱动它的副本崩溃时要等某个副本发现（租约过期）才记，这之前按租约判断
        Detached = run.DetachedAt is not null
                   || (run.ReattachHandle is not null && run.LeaseExpiresAt is { } lease && lease < now),
        AwaitingFollowUp = run.AwaitingFollowUp,
        AwaitingAnswer = awaitingAnswer,
        CancelRequested = run.CancelRequested
    };
}
