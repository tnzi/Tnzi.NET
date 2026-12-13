namespace Tnzi.AI.Cli.Services;

/// <summary>
/// <see cref="ICliThreadSessions"/>：从线程上的运行行读出会话事实。
/// </summary>
/// <remarks>
/// 跨租户地查、只按线程比（同调度器的系统查询）：线程 id 本身把范围钉住了，多租户关闭时租户列根本不映射。
/// 调用方负责先核线程归属。
/// </remarks>
internal sealed class CliThreadSessions : ICliThreadSessions
{
    private readonly IRepository<CliRun, Guid> _runs;
    private readonly IRepository<CliRuntime, Guid> _runtimes;
    private readonly IRepository<AgentThreadMessage, Guid> _messages;

    public CliThreadSessions(
        IRepository<CliRun, Guid> runs, IRepository<CliRuntime, Guid> runtimes, IRepository<AgentThreadMessage, Guid> messages)
    {
        _runs = Check.NotNull(runs);
        _runtimes = Check.NotNull(runtimes);
        _messages = Check.NotNull(messages);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetRunsAnsweringAsync(
        Guid threadId, IReadOnlyList<Guid> userMessageIds, CancellationToken ct = default)
    {
        Check.NotNull(userMessageIds);
        if (userMessageIds.Count == 0)
        {
            return [];
        }

        var ids = userMessageIds.Distinct().ToList();
        var runs = await _runs.AcrossTenants()
            .Where(r => r.ThreadId == threadId && r.UserMessageId != null && ids.Contains(r.UserMessageId.Value))
            .Select(r => new { r.Id, MessageId = r.UserMessageId!.Value, r.CreationTime })
            .ToListAsync(ct);

        var position = ids.Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index);
        return runs
            .OrderBy(r => position[r.MessageId])
            .ThenBy(r => r.CreationTime)
            .ThenBy(r => r.Id)
            .Select(r => r.Id)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<CliTurnRun?> FindRunEndingWithAsync(Guid threadId, Guid assistantMessageId, CancellationToken ct = default)
    {
        var run = await _runs.AcrossTenants()
            .Where(r => r.ThreadId == threadId && r.AssistantMessageId == assistantMessageId)
            .OrderByDescending(r => r.CreationTime)
            .Select(r => new { r.Id, r.Status })
            .FirstOrDefaultAsync(ct);
        return run is null ? null : new CliTurnRun(run.Id, run.Status == CliRunStatus.Completed);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 与执行器挑续接点同一组候选：已经结束、留下了会话（或被中断）的运行，最近结束的在前。只看最近的那一次：
    /// 它被中断了，或它回答的消息已不在线程里（被回退或编辑丢掉），就没有一个能原样续接的会话。
    /// </remarks>
    public async Task<CliThreadSession?> GetLatestSessionAsync(Guid threadId, CancellationToken ct = default)
    {
        var latest = await _runs.AcrossTenants()
            .Where(r => r.ThreadId == threadId
                        && (r.ProviderSessionId != null || r.FailureReason == CliRunFailureReason.Interrupted)
                        && (r.Status == CliRunStatus.Completed || r.Status == CliRunStatus.Failed
                            || r.Status == CliRunStatus.Cancelled || r.Status == CliRunStatus.TimedOut))
            .OrderByDescending(r => r.CompletedAt)
            .ThenByDescending(r => r.CreationTime)
            .Select(r => new
            {
                r.Id, r.ProviderSessionId, r.FailureReason, r.UserMessageId, r.WorkDirectory, r.CliRuntimeId
            })
            .FirstOrDefaultAsync(ct);

        if (latest is null || latest.FailureReason == CliRunFailureReason.Interrupted || string.IsNullOrWhiteSpace(latest.ProviderSessionId))
        {
            return null;
        }

        if (latest.UserMessageId is { } messageId
            && !await _messages.AsQueryable().IgnoreQueryFilters().AnyAsync(m => m.Id == messageId && m.ThreadId == threadId, ct))
        {
            return null;
        }

        var providerKey = await _runtimes.AsQueryable()
            .IgnoreQueryFilters()
            .Where(r => r.Id == latest.CliRuntimeId)
            .Select(r => r.ProviderKey)
            .FirstOrDefaultAsync(ct);

        return new CliThreadSession(latest.Id, latest.ProviderSessionId, latest.WorkDirectory, providerKey);
    }
}
