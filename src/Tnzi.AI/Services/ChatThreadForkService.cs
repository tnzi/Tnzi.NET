namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="IChatThreadFork"/> 的默认实现：核归属与分叉点，复制消息进一条新线程。
/// </summary>
/// <remarks>
/// <para>
/// 分叉点必须是结束了一轮已完成对话的助手消息。外部 CLI 的一轮按写下它的运行判断：运行以 <c>Completed</c> 结束、
/// 而且这条消息是它写下的最后一段（被插话分成几段时前面那几段不算）。没有外部运行的线程（内建引擎）按消息判断：
/// 回复正常完成（没有 <c>Status</c>），它之后没有消息或者紧接着就是下一条用户消息。
/// </para>
/// <para>
/// 源线程不变，有一轮在跑也可以分叉：分叉点是已经结束的那一轮，复制只读源线程。
/// 新线程的外部 CLI 第一轮怎样接上源会话，由执行器按 <see cref="AgentThread.ForkPointOrder"/> 决定（见 <see cref="IChatThreadFork"/>）。
/// </para>
/// </remarks>
public class ChatThreadForkService : ApplicationService, IChatThreadFork
{
    private readonly IAgentThreadService _threads;
    private readonly IAgentThreadInternalService _threadInternal;
    private readonly IRepository<AgentThreadMessage, Guid> _messages;
    private readonly ICliThreadSessions _cliSessions;

    public ChatThreadForkService(
        IAgentThreadService threads,
        IAgentThreadInternalService threadInternal,
        IRepository<AgentThreadMessage, Guid> messages,
        IServiceProvider serviceProvider,
        ICliThreadSessions? cliSessions = null)
        : base(serviceProvider)
    {
        _threads = Check.NotNull(threads);
        _threadInternal = Check.NotNull(threadInternal);
        _messages = Check.NotNull(messages);
        // Without Tnzi.AI.Cli every turn is built-in: no CLI run ends or answers anything.
        _cliSessions = cliSessions ?? new NoOpCliThreadSessions();
    }

    /// <inheritdoc />
    public async Task<Result<ForkThreadResultDto>> ForkAsync(Guid userId, Guid threadId, Guid throughMessageId, CancellationToken ct = default)
    {
        if (!await _threads.IsOwnerAsync(threadId, userId))
        {
            return Fail<ForkThreadResultDto>("Thread not found", 404, ErrorCodes.ThreadNotFound);
        }

        var through = await _messages
            .Where(m => m.ThreadId == threadId && m.Id == throughMessageId)
            .Select(m => new { m.Id, m.Order, m.Role, m.Status })
            .FirstOrDefaultAsync(ct);
        if (through is null || through.Role != MessageRole.Assistant || through.Status is not null)
        {
            return NotForkable();
        }

        var sourceRun = await _cliSessions.FindRunEndingWithAsync(threadId, throughMessageId, ct);
        if (sourceRun is not null)
        {
            if (!sourceRun.Completed)
            {
                return NotForkable();
            }
        }
        else if (!await EndsBuiltInTurnAsync(threadId, through.Order, ct))
        {
            return NotForkable();
        }

        var forkId = await _threadInternal.CopyThroughAsync(threadId, throughMessageId, through.Order, userId, ct);

        return Ok(new ForkThreadResultDto
        {
            ThreadId = forkId,
            SourceThreadId = threadId,
            SourceMessageId = throughMessageId,
            SourceRunId = sourceRun?.RunId
        });
    }

    /// <summary>
    /// 没有外部运行写下这条消息时：它所在的那一轮也不该是外部运行的（那样它只是被插话分开的前一段，或者运行还在写），
    /// 而且它之后要么没有消息，要么紧接着就是下一条用户消息。
    /// </summary>
    private async Task<bool> EndsBuiltInTurnAsync(Guid threadId, int order, CancellationToken ct)
    {
        var userMessages = await _messages
            .Where(m => m.ThreadId == threadId && m.Role == MessageRole.User && m.Order < order)
            .OrderBy(m => m.Order)
            .Select(m => m.Id)
            .ToListAsync(ct);
        if ((await _cliSessions.GetRunsAnsweringAsync(threadId, userMessages, ct)).Count > 0)
        {
            return false;
        }

        var next = await _messages
            .Where(m => m.ThreadId == threadId && m.Order > order)
            .OrderBy(m => m.Order)
            .Select(m => m.Role)
            .FirstOrDefaultAsync(ct);
        return next is null || next == MessageRole.User;
    }

    private Result<ForkThreadResultDto> NotForkable()
        => Fail<ForkThreadResultDto>(
            "A conversation can only be forked from an answer that ended a completed turn.", 400, ErrorCodes.MessageNotForkable);
}
