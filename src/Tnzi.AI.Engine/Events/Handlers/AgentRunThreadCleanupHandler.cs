namespace Tnzi.AI.Engine.Events.Handlers;

/// <summary>
/// Thread 删除级联清理处理器（内建引擎部分）：删除内建运行留下的运行、节点、追踪、任务与产物。
/// </summary>
/// <remarks>
/// 清理顺序：
/// 1. AgentRunTrace + AgentRunNode + AgentTask + AgentRun（运行记录、追踪与 write_todos 留下的任务）。
///    AgentTask 只有裸 RunId 列、没有外键，数据库不会级联；不在这里删，任务标题（取自对话内容）会在
///    线程删除后留在管理端任务列表里，RunId 指向已不存在的运行
/// 2. AgentArtifact（产物记录）
/// 消息、附件、排队消息与用量日志由核心的 <see cref="ThreadCleanupHandler"/> 处理。
/// 各仓储均为可选注入，缺失时对应步骤跳过（软依赖）。与核心处理器同样不吞异常，交给事件总线重试；
/// 各删除按 ThreadId / RunId 谓词幂等。
/// </remarks>
public class AgentRunThreadCleanupHandler : IEventHandler<ThreadDeletedEvent>
{
    private readonly IRepository<AgentRun, Guid>? _runRepository;
    private readonly IRepository<AgentRunTrace, Guid>? _traceRepository;
    private readonly IRepository<AgentRunNode, Guid>? _nodeRepository;
    private readonly IRepository<AgentTask, Guid>? _taskRepository;
    private readonly IRepository<AgentArtifact, Guid>? _artifactRepository;
    private readonly ILogger<AgentRunThreadCleanupHandler> _logger;

    public AgentRunThreadCleanupHandler(
        ILogger<AgentRunThreadCleanupHandler> logger,
        IRepository<AgentRun, Guid>? runRepository = null,
        IRepository<AgentRunTrace, Guid>? traceRepository = null,
        IRepository<AgentRunNode, Guid>? nodeRepository = null,
        IRepository<AgentArtifact, Guid>? artifactRepository = null,
        IRepository<AgentTask, Guid>? taskRepository = null)
    {
        _logger = Check.NotNull(logger);
        _runRepository = runRepository;
        _traceRepository = traceRepository;
        _nodeRepository = nodeRepository;
        _taskRepository = taskRepository;
        _artifactRepository = artifactRepository;
    }

    public async Task HandleAsync(ThreadDeletedEvent evt, CancellationToken ct = default)
    {
        var threadId = evt.ThreadId;

        // 1. 删除运行追踪、节点、任务和运行记录（先删子表再删主表）
        if (_runRepository != null)
        {
            // 查询一次 runIds，共享给 traces/nodes 清理
            var runIds = await _runRepository.AsQueryable()
                .Where(r => r.ThreadId == threadId)
                .Select(r => r.Id)
                .ToListAsync(ct);

            if (runIds.Count > 0)
            {
                // 先删子表
                if (_traceRepository != null)
                {
                    await _traceRepository.AsQueryable()
                        .Where(t => runIds.Contains(t.RunId))
                        .ExecuteDeleteAsync(ct);
                }

                if (_nodeRepository != null)
                {
                    await _nodeRepository.AsQueryable()
                        .Where(n => runIds.Contains(n.RunId))
                        .ExecuteDeleteAsync(ct);
                }

                if (_taskRepository != null)
                {
                    await _taskRepository.AsQueryable()
                        .Where(t => runIds.Contains(t.RunId))
                        .ExecuteDeleteAsync(ct);
                }
            }

            // 再删主表
            await _runRepository.AsQueryable()
                .Where(r => r.ThreadId == threadId)
                .ExecuteDeleteAsync(ct);
        }

        // 2. 删除产物
        if (_artifactRepository != null)
        {
            await _artifactRepository.AsQueryable()
                .Where(a => a.ThreadId == threadId)
                .ExecuteDeleteAsync(ct);
        }

        _logger.LogInformation("Cleaned up the built-in agent runs of thread {ThreadId}", threadId);
    }
}
