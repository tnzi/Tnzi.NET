namespace Tnzi.AI.Controllers;

/// <summary>
/// 聊天控制器
/// 提供聊天 API 端点，所有方法支持重写
/// </summary>
[DefaultController]
[Route("chat")]
[ApiAuthorize]
[ApiExplorerSettings(GroupName = "user")]
public class DefaultChatController : ApiControllerBase
{
    protected readonly IChatService ChatService;
    protected readonly IThreadSearchService? SearchService;
    protected readonly IChatThreadRewind? RewindService;
    protected readonly IChatThreadFork? ForkService;

    /// <summary>
    /// 初始化聊天控制器
    /// </summary>
    public DefaultChatController(
        IChatService chatService,
        IThreadSearchService? searchService = null,
        IChatThreadRewind? rewindService = null,
        IChatThreadFork? forkService = null)
    {
        ChatService = Check.NotNull(chatService);
        SearchService = searchService;
        RewindService = rewindService;
        ForkService = forkService;
    }

    /// <summary>
    /// 发送消息
    /// </summary>
    [HttpPost]
    public virtual async Task<ApiResult<ChatResponseDto>> Chat([FromBody] ChatRequestDto request, CancellationToken cancellationToken = default)
    {
        // 已认证用户强制使用自身 ID，防止客户端伪造
        request.UserId = CurrentUser?.Id ?? request.UserId;
        var result = await ChatService.ChatAsync(request, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 流式发送消息（支持 SSE 和 NDJSON 格式）
    /// </summary>
    [HttpPost("stream")]
    public virtual async Task ChatStreaming([FromBody] ChatRequestDto request, CancellationToken cancellationToken = default)
    {
        request.UserId = CurrentUser?.Id ?? request.UserId;
        var format = StreamingResponseWriter.NegotiateFormat(Request);
        var stream = ChatService.ChatStreamingAsync(request, cancellationToken);
        await StreamingResponseWriter.WriteFullStreamAsync(Response, stream, format, cancellationToken);
    }

    /// <summary>
    /// 客户端 id 为 <paramref name="clientMessageId"/> 的消息到了哪里（发出的请求断在半路时，问这里而不是直接重发）。
    /// 当前用户的对话里没有它时 404 <c>AI_CLIENT_MESSAGE_NOT_FOUND</c>。
    /// </summary>
    [HttpGet("messages/by-client-id/{clientMessageId:guid}")]
    public virtual async Task<ApiResult<ClientMessageDto>> GetClientMessage(Guid clientMessageId, CancellationToken cancellationToken = default)
    {
        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ChatService.GetClientMessageAsync(clientMessageId, userId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 线程上还没结束的运行（绑定了外部 CLI 运行时的 Agent 的回合）。刷新或断线之后，客户端据此重新接上正在写的回复。
    /// </summary>
    [HttpGet("threads/{threadId:guid}/runs")]
    public virtual async Task<ApiResult<List<ChatRunDto>>> GetActiveRuns(Guid threadId, CancellationToken cancellationToken = default)
    {
        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ChatService.GetActiveRunsAsync(threadId, userId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 在当前用户的一条线程里找一段文字（不分大小写的子串，同浏览器的查找）：存下的全部消息，不论页面加载了没有，各有几处。
    /// 读到的命中消息超过上限时 <c>complete</c> 为 false。不是本人的线程答 404 <c>AI_THREAD_NOT_FOUND</c>。
    /// </summary>
    [HttpGet("threads/{threadId:guid}/search")]
    public virtual async Task<ApiResult<ThreadFindResultDto>> FindInThread(
        Guid threadId, [FromQuery(Name = "q")][Required][StringLength(200, MinimumLength = 1)] string q, CancellationToken cancellationToken = default)
    {
        if (SearchService is null)
        {
            return ApiResult<ThreadFindResultDto>.Error("Conversation search is not available.", 501);
        }

        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await SearchService.FindInThreadAsync(threadId, q, userId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 回到当前用户线程里的一条用户消息之前，不发送：它与它之后的消息从线程里去掉，下一轮从它之前接着走（外部 CLI 不再记得被去掉的轮次）。
    /// 答被去掉的那条消息（文本、附件、每轮元数据，放回输入框用）与截断丢掉的外部运行。线程不空闲（有一轮在跑、有等回答的请求、
    /// 队列里有消息）时 409 <c>AI_THREAD_BUSY</c>；消息不是本人在这条线程里的用户消息时 400 <c>AI_MESSAGE_NOT_REWINDABLE</c>。
    /// </summary>
    [HttpPost("threads/{threadId:guid}/rewind")]
    public virtual async Task<ApiResult<RewindThreadResultDto>> RewindThread(
        Guid threadId, [FromBody] RewindThreadRequestDto input, CancellationToken cancellationToken = default)
    {
        if (RewindService is null)
        {
            return ApiResult<RewindThreadResultDto>.Error("Going back in a conversation is not available.", 501);
        }

        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await RewindService.RewindAsync(userId, threadId, input.MessageId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 从当前用户线程里一条结束了已完成一轮的回答处分叉出一个新对话（同一个 Agent 与元数据，含那条回答与它之前的消息），源线程不变。
    /// 答新线程的 id 与写下那条回答的外部运行。消息不是这样的回答时 400 <c>AI_MESSAGE_NOT_FORKABLE</c>。
    /// </summary>
    [HttpPost("threads/{threadId:guid}/fork")]
    public virtual async Task<ApiResult<ForkThreadResultDto>> ForkThread(
        Guid threadId, [FromBody] ForkThreadRequestDto input, CancellationToken cancellationToken = default)
    {
        if (ForkService is null)
        {
            return ApiResult<ForkThreadResultDto>.Error("Forking a conversation is not available.", 501);
        }

        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ForkService.ForkAsync(userId, threadId, input.ThroughMessageId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 重新接上一次运行的流（SSE / NDJSON，事件形状与 <c>chat/stream</c> 相同）：从头，或从 <paramref name="fromSequence"/> 之后。
    /// 运行已经结束时补完剩下的事件后结束。
    /// </summary>
    [HttpGet("runs/{runId:guid}/stream")]
    public virtual async Task AttachStream(Guid runId, [FromQuery] int fromSequence = 0, CancellationToken cancellationToken = default)
    {
        var format = StreamingResponseWriter.NegotiateFormat(Request);
        var stream = ChatService.AttachStreamingAsync(runId, fromSequence, cancellationToken);
        await StreamingResponseWriter.WriteFullStreamAsync(Response, stream, format, cancellationToken);
    }

    /// <summary>
    /// 在服务端取消一次运行（不只是断开连接）。已经写出的部分会作为停下的回复留在线程里。
    /// </summary>
    [HttpPost("runs/{runId:guid}/cancel")]
    public virtual async Task<ApiResult> CancelRun(Guid runId, CancellationToken cancellationToken = default)
    {
        var result = await ChatService.CancelRunAsync(runId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 继续一轮被中断的回答（服务重启、CLI 进程中途退出，回复的状态为 <c>interrupted</c>）：同一线程里开新的一轮，平台的提示让 agent
    /// 先查上一步是否已经做完、做完的不再做，再接着做；用户自己的消息不重发。一次中断只能继续一次（再点 409 <c>AI_TURN_NOT_CONTINUABLE</c>），
    /// 线程上有一轮在跑或队列里有消息时也是 409。返回新一轮的运行，经 <c>chat/runs/{runId}/stream</c> 跟着它。
    /// </summary>
    [HttpPost("runs/{runId:guid}/continue")]
    public virtual async Task<ApiResult<ContinuedRunDto>> ContinueRun(
        Guid runId, [FromBody] ContinueRunRequestDto? request = null, CancellationToken cancellationToken = default)
    {
        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ChatService.ContinueRunAsync(runId, userId, request, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 停下线程里的单个任务（外部 agent 派出的子 agent、在后台跑的命令；<paramref name="taskId"/> 是任务事件里的 <c>taskId</c>），不停这一轮。
    /// 停下之后流上照常出现它的结局（任务状态 <c>stopped</c>）。没有正在跑的运行时 409，这个 CLI 做不到时 501（那时只能停整轮）。
    /// </summary>
    [HttpPost("threads/{threadId:guid}/tasks/{taskId}/stop")]
    public virtual async Task<ApiResult> StopTask(Guid threadId, string taskId, CancellationToken cancellationToken = default)
    {
        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ChatService.StopTaskAsync(threadId, userId, taskId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 线程里还在等回答的请求（权限、问题、计划），最早的在前。刷新之后，客户端据此找回还在等的卡片（流从中途接上时不再交出早先的请求事件）。
    /// </summary>
    [HttpGet("threads/{threadId:guid}/permissions")]
    public virtual async Task<ApiResult<List<ChatPermissionRequestDto>>> GetPendingPermissions(Guid threadId, CancellationToken cancellationToken = default)
    {
        var userId = AiControllerHelpers.RequireUserId(GetRequiredCurrentUser());
        var result = await ChatService.GetPendingPermissionsAsync(threadId, userId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 一次运行里还在等回答的请求，最早的在前。
    /// </summary>
    [HttpGet("runs/{runId:guid}/permissions")]
    public virtual async Task<ApiResult<List<ChatPermissionRequestDto>>> GetRunPendingPermissions(Guid runId, CancellationToken cancellationToken = default)
    {
        var result = await ChatService.GetRunPendingPermissionsAsync(runId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 回答一次运行的权限请求（流上的 <c>permission_request</c> 事件）：从它给的 <c>options</c> 里挑一个。
    /// </summary>
    [HttpPost("runs/{runId:guid}/permissions/{requestId:guid}")]
    public virtual async Task<ApiResult> AnswerRunPermission(
        Guid runId, Guid requestId, [FromBody] CliPermissionAnswerDto answer, CancellationToken cancellationToken = default)
    {
        var result = await ChatService.AnswerRunPermissionAsync(runId, requestId, answer, cancellationToken);
        return result.ToApiResult();
    }
}
