namespace Tnzi.AI.Services;

/// <summary>
/// 聊天服务接口
/// </summary>
public interface IChatService
{
    /// <summary>
    /// 发送消息
    /// </summary>
    Task<Result<ChatResponseDto>> ChatAsync(ChatRequestDto request, CancellationToken ct = default);

    /// <summary>
    /// 流式发送消息（delta 模型 - 每个事件只包含增量内容）
    /// </summary>
    IAsyncEnumerable<StreamEvent> ChatStreamingAsync(ChatRequestDto request, CancellationToken ct = default);

    /// <summary>
    /// 线程上还没结束的运行（外部 CLI 运行；内建运行绑在请求上，请求走了它也就停了）。刷新之后客户端据此重新接上。
    /// 线程不存在或不是 <paramref name="userId"/> 的时 404。
    /// </summary>
    Task<Result<List<ChatRunDto>>> GetActiveRunsAsync(Guid threadId, Guid userId, CancellationToken ct = default)
        => Task.FromResult(Result<List<ChatRunDto>>.Success([]));

    /// <summary>
    /// 重新接上一次运行的流：从头或从某个事件序号之后。事件形状与 <see cref="ChatStreamingAsync"/> 相同。
    /// 调用者看不见这次运行时以 404 的 <see cref="BusinessException"/> 结束（此时一个事件都还没写出）。
    /// </summary>
    IAsyncEnumerable<StreamEvent> AttachStreamingAsync(Guid runId, int fromSequence = 0, CancellationToken ct = default)
        => throw new BusinessException("Run not found.", ErrorCodes.ChatRunNotFound, 404);

    /// <summary>在服务端取消一次运行（不只是断开连接）。</summary>
    Task<Result> CancelRunAsync(Guid runId, CancellationToken ct = default)
        => Task.FromResult(Result.Failure("Run not found.", 404, ErrorCodes.ChatRunNotFound));

    /// <summary>
    /// 停下线程里的单个任务（外部 agent 派出的子 agent、在后台跑的命令），不停这一轮。线程不存在或不是 <paramref name="userId"/> 的时 404，
    /// 没有正在跑的运行时 409，这个 CLI 做不到时 501（那时只能停整轮）。
    /// </summary>
    Task<Result> StopTaskAsync(Guid threadId, Guid userId, string taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Failure("No run is going on in this conversation.", 409, ErrorCodes.ChatNoActiveRun));

    /// <summary>
    /// 线程里还在等回答的请求（权限、问题、计划），最早的在前：刷新之后界面据此找回还在等的卡片。
    /// 线程不存在或不是 <paramref name="userId"/> 的时 404。
    /// </summary>
    Task<Result<List<ChatPermissionRequestDto>>> GetPendingPermissionsAsync(Guid threadId, Guid userId, CancellationToken ct = default)
        => Task.FromResult(Result<List<ChatPermissionRequestDto>>.Success([]));

    /// <summary>一次运行里还在等回答的请求，最早的在前；调用者看不见这次运行时 404。</summary>
    Task<Result<List<ChatPermissionRequestDto>>> GetRunPendingPermissionsAsync(Guid runId, CancellationToken ct = default)
        => Task.FromResult(Result.Failure<List<ChatPermissionRequestDto>>("Run not found.", 404, ErrorCodes.ChatRunNotFound));

    /// <summary>
    /// 回答一次运行的一个权限请求（流上的 <c>permission_request</c> 事件）：只有发起这一轮的人（或持 <c>ai.cliRun.execute</c> 的人）能答，
    /// 其余 404；选项不在请求给的那些里 400；请求已有结局 409。
    /// </summary>
    Task<Result> AnswerRunPermissionAsync(Guid runId, Guid requestId, CliPermissionAnswerDto answer, CancellationToken ct = default)
        => Task.FromResult(Result.Failure("Run not found.", 404, ErrorCodes.ChatRunNotFound));

    /// <summary>
    /// <paramref name="userId"/> 的对话里客户端 id 为 <paramref name="clientMessageId"/> 的消息到了哪里：线程里的用户消息（还在回答它的
    /// 那一轮的运行），或者排队消息（它此刻的状态，发出之后还留一段时间）。都没有时 404 <c>AI_CLIENT_MESSAGE_NOT_FOUND</c>：
    /// 带着它的请求没有到，可以放心再发。
    /// </summary>
    /// <remarks>请求断在半路（断流、超时）时客户端问这里，而不是直接重发：重发也许会让同一句话在对话里出现两次。</remarks>
    Task<Result<ClientMessageDto>> GetClientMessageAsync(Guid clientMessageId, Guid userId, CancellationToken ct = default)
        => Task.FromResult(Result<ClientMessageDto>.Failure(
            "Looking messages up by client id is not supported by this chat service.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 继续一轮被中断的回答（服务重启、CLI 进程中途退出）：在同一线程里开新的一轮，提示是平台写的（先查上一步是否已经做完、
    /// 做完的不再做，再接着做），存成状态为 <c>continuation</c> 的用户消息；用户自己的消息不重发。
    /// </summary>
    /// <remarks>
    /// 一次中断只能继续一次。拒绝：运行不是 <paramref name="userId"/> 的、或它没有写下被中断的回复 404 <c>AI_CHAT_RUN_NOT_FOUND</c>；
    /// 已经继续过、或对话在那之后又有了消息 409 <c>AI_TURN_NOT_CONTINUABLE</c>；线程上有一轮在跑 409 <c>AI_THREAD_RUN_IN_PROGRESS</c>；
    /// 线程的消息队列里有消息 409 <c>AI_THREAD_QUEUE_NOT_EMPTY</c>（先发出或删掉它们）。新一轮的准备照常经过聊天规则（Agent 策略、
    /// 用量上限、模型与强度）。默认实现答 501。
    /// </remarks>
    Task<Result<ContinuedRunDto>> ContinueRunAsync(
        Guid runId, Guid userId, ContinueRunRequestDto? request = null, CancellationToken ct = default)
        => Task.FromResult(Result<ContinuedRunDto>.Failure(
            "Continuing an interrupted turn is not supported by this chat service.", 501, ErrorCodes.InternalError));
}
