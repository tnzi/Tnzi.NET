namespace Tnzi.AI.Events.Handlers;

/// <summary>
/// Thread 删除级联清理处理器（核心部分）：删除消息、附件与排队消息，解除用量日志对线程的引用。
/// </summary>
/// <remarks>
/// 清理顺序：
/// 1. AgentThreadMessage（消息记录）
/// 2. AgentAttachment（用户随消息发的图片 / PDF、工具返回的图片，连同字节）
/// 3. UsageLog（使用日志）：只解除 ThreadId 引用，账目行保留（预算聚合与用量分析的事实来源）
/// 4. QueuedThreadMessage（还没发出的排队消息）：线程没了，它们无处可去
/// 内建引擎的运行记录（运行、节点、追踪、任务、产物）由引擎的 <c>AgentRunThreadCleanupHandler</c> 清，
/// 外部 CLI 的运行由 Tnzi.AI.Cli 自己的处理器清：同一个事件，各删各的表。
/// 各仓储均为可选注入，缺失时对应步骤跳过（软依赖）。
/// 级联删除是持久化副作用，本处理器不吞异常：任何一步失败均让异常冒泡给事件总线
/// （LocalEventBus 已统一做错误隔离、LogError、重试与死信队列）。各删除按 ThreadId
/// 谓词幂等（重删已删行=0 行受影响），总线重试整个处理器安全。此前每步包 log-only
/// try/catch，会架空总线的重试与 DLQ。
/// </remarks>
public class ThreadCleanupHandler : IEventHandler<ThreadDeletedEvent>
{
    private readonly IRepository<AgentThreadMessage, Guid>? _messageRepository;
    private readonly IRepository<UsageLog, Guid>? _usageLogRepository;
    private readonly IRepository<AgentAttachment, Guid>? _attachmentRepository;
    private readonly IRepository<QueuedThreadMessage, Guid>? _queueRepository;
    private readonly ILogger<ThreadCleanupHandler> _logger;

    public ThreadCleanupHandler(
        ILogger<ThreadCleanupHandler> logger,
        IRepository<AgentThreadMessage, Guid>? messageRepository = null,
        IRepository<UsageLog, Guid>? usageLogRepository = null,
        IRepository<AgentAttachment, Guid>? attachmentRepository = null,
        IRepository<QueuedThreadMessage, Guid>? queueRepository = null)
    {
        _logger = Check.NotNull(logger);
        _messageRepository = messageRepository;
        _usageLogRepository = usageLogRepository;
        _attachmentRepository = attachmentRepository;
        _queueRepository = queueRepository;
    }

    public async Task HandleAsync(ThreadDeletedEvent evt, CancellationToken ct = default)
    {
        _logger.LogInformation("Starting cascade cleanup for thread {ThreadId}", evt.ThreadId);

        var threadId = evt.ThreadId;

        // 1. 删除消息
        if (_messageRepository != null)
        {
            await _messageRepository.AsQueryable()
                .Where(m => m.ThreadId == threadId)
                .ExecuteDeleteAsync(ct);
        }

        // 2. 附件带着字节：用户删掉对话，他发过的图片与文档、工具从他的机器上取回的截图不能留在库里
        if (_attachmentRepository != null)
        {
            await _attachmentRepository.AsQueryable()
                .IgnoreQueryFilters()
                .Where(a => a.ThreadId == threadId)
                .ExecuteDeleteAsync(ct);
        }

        // 3. 解除使用日志对线程的引用，账目保留。
        //    UsageLog 是租户 / Agent 预算聚合与用量分析的事实来源（按 CreationTime 聚合 EstimatedCostUsd），
        //    线程本身只是软删；随线程硬删账目 = 用户删掉自己的线程就让本期花费缩水、预算门重新放行、
        //    成本报表出现「负增长」且无法追溯。这里只把 ThreadId 置空，token / cost / provider /
        //    model / agent / tenant / 时间一律不动。
        if (_usageLogRepository != null)
        {
            await _usageLogRepository.AsQueryable()
                .Where(log => log.ThreadId == threadId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(log => log.ThreadId, (Guid?)null), ct);
        }

        // 4. 还没发出的排队消息：线程删掉之后它们没有地方可去，也不该在后台被谁发出去
        if (_queueRepository != null)
        {
            await _queueRepository.AsQueryable()
                .IgnoreQueryFilters()
                .Where(m => m.ThreadId == threadId)
                .ExecuteDeleteAsync(ct);
        }

        _logger.LogInformation("Cascade cleanup completed for thread {ThreadId}", evt.ThreadId);
    }
}
