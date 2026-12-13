namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="IChatThreadRewind"/> 的默认实现：核归属与空闲，在线程的消息锁内截断，再列出被截断丢掉的外部 CLI 运行。
/// </summary>
/// <remarks>
/// <para>
/// 空闲的三个条件（没有一轮在跑、没有等回答的请求、队列里没有消息）先在锁外核一次给出清楚的拒绝，
/// 再在锁内、删除之前核一次；删除之后再看一次有没有运行冒出来（别的副本同一时刻开始的一轮不受进程内的锁约束），
/// 有就抛出 409，让这次请求的事务回滚，什么都不改。
/// </para>
/// <para>
/// 截断之后外部 CLI 的下一轮怎么接：执行器在认领时按线程里仍在的用户消息挑续接点（回答已删消息的运行不再是续接对象），
/// 发现之后有被丢掉的轮次就从保留下来的最后一轮的会话条目处分叉续接，不支持的 provider 开新会话并说明。这里不需要为它记任何东西。
/// </para>
/// </remarks>
public class ChatThreadRewindService : ApplicationService, IChatThreadRewind
{
    private readonly IAgentThreadService _threads;
    private readonly IAgentThreadInternalService _threadInternal;
    private readonly IAgentDispatchFacade _runtime;
    private readonly ICliThreadSessions _cliSessions;
    private readonly IRepository<QueuedThreadMessage, Guid>? _queue;

    public ChatThreadRewindService(
        IAgentThreadService threads,
        IAgentThreadInternalService threadInternal,
        IAgentDispatchFacade runtime,
        IServiceProvider serviceProvider,
        IRepository<QueuedThreadMessage, Guid>? queue = null,
        ICliThreadSessions? cliSessions = null)
        : base(serviceProvider)
    {
        _threads = Check.NotNull(threads);
        _threadInternal = Check.NotNull(threadInternal);
        _runtime = Check.NotNull(runtime);
        // Without Tnzi.AI.Cli no run is dropped by a rewind.
        _cliSessions = cliSessions ?? new NoOpCliThreadSessions();
        _queue = queue;
    }

    /// <inheritdoc />
    public async Task<Result<RewindThreadResultDto>> RewindAsync(Guid userId, Guid threadId, Guid messageId, CancellationToken ct = default)
    {
        if (!await _threads.IsOwnerAsync(threadId, userId))
        {
            return Fail<RewindThreadResultDto>("Thread not found", 404, ErrorCodes.ThreadNotFound);
        }

        var busy = await IdleAsync(threadId, ct);
        if (!busy.Succeeded)
        {
            return Fail<RewindThreadResultDto>(busy.Message!, busy.Code ?? 409, busy.ErrorCode);
        }

        var cut = await _threadInternal.RewindToUserMessageAsync(threadId, messageId, token => IdleAsync(threadId, token), ct);
        if (!cut.Succeeded)
        {
            return Fail<RewindThreadResultDto>(cut.Message!, cut.Code ?? 400, cut.ErrorCode);
        }

        // 锁只管得住这个副本：别的副本此刻开始的一轮在删除之后才显出它的运行。回滚这次请求，比留下一轮在回答已删消息的运行好
        if ((await _runtime.GetActiveRunsAsync(threadId, ct)).Count > 0)
        {
            throw new BusinessException(TurnRunningMessage, ErrorCodes.ThreadBusy, 409);
        }

        var removed = cut.Data!;
        var dropped = await _cliSessions.GetRunsAnsweringAsync(threadId, removed.RemovedUserMessageIds, ct);

        return Ok(new RewindThreadResultDto
        {
            ThreadId = threadId,
            MessageId = removed.MessageId,
            Text = removed.Text,
            Attachments = removed.Attachments.ToList(),
            Metadata = ParseMetadata(removed.MetadataJson),
            DroppedRunIds = dropped.ToList()
        });
    }

    private const string TurnRunningMessage = "This conversation has a reply in progress. Stop it before going back.";

    /// <summary>线程是否空闲：没有一轮在跑、没有等回答的请求、队列里没有还没发出的消息。</summary>
    private async Task<Result> IdleAsync(Guid threadId, CancellationToken ct)
    {
        if ((await _runtime.GetActiveRunsAsync(threadId, ct)).Count > 0)
        {
            return Result.Failure(TurnRunningMessage, 409, ErrorCodes.ThreadBusy);
        }

        if ((await _runtime.GetPendingPermissionsAsync(threadId, ct)).Count > 0)
        {
            return Result.Failure(
                "This conversation is waiting for your answer. Answer it before going back.", 409, ErrorCodes.ThreadBusy);
        }

        if (_queue is not null
            && await _queue.AsQueryable().AnyAsync(m => m.ThreadId == threadId && m.State != QueuedMessageState.Sent, ct))
        {
            return Result.Failure(
                "This conversation has queued messages. Send or remove them before going back.", 409, ErrorCodes.ThreadBusy);
        }

        return Result.Success();
    }

    private static JsonElement? ParseMetadata(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
