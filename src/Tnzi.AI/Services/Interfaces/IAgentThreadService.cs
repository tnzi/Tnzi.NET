
namespace Tnzi.AI.Services;

/// <summary>
/// Agent 线程管理服务接口（公共 CRUD + 查询）
/// </summary>
public interface IAgentThreadService
{
    /// <summary>
    /// 创建线程
    /// </summary>
    Task<Result<AgentThreadDto>> CreateAsync(CreateAgentThreadDto input);

    /// <summary>
    /// 根据 ID 获取线程
    /// </summary>
    Task<Result<AgentThreadDto>> GetByIdAsync(Guid id);

    /// <summary>
    /// 获取线程详情（含最近消息）
    /// </summary>
    Task<Result<AgentThreadDetailDto>> GetDetailAsync(Guid id, int messageLimit = 50);

    /// <summary>
    /// 获取线程列表（分页 + 筛选）
    /// </summary>
    Task<Result<IPagedList<AgentThreadDto>>> GetListAsync(ThreadListQueryDto query);

    /// <summary>
    /// 更新线程标题
    /// </summary>
    Task<Result<AgentThreadDto>> UpdateTitleAsync(Guid id, string title);

    /// <summary>
    /// 归档或取消归档线程。归档已归档的线程保留原归档时间（幂等）。
    /// </summary>
    Task<Result<AgentThreadDto>> SetArchivedAsync(Guid id, bool archived)
        => Task.FromResult(Result<AgentThreadDto>.Failure(
            "Archiving threads is not supported by this thread service.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 标记主人看过了这条线程（<see cref="AgentThread.ReadTime"/> 写成现在）：之前写下的回答都不再算未读。调用方负责先核线程归属。
    /// </summary>
    Task<Result> MarkReadAsync(Guid id)
        => Task.FromResult(Result.Failure(
            "Read state is not supported by this thread service.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 一位用户的线程里，哪些有一轮正在服务端跑、哪些有还没看过的回答（<see cref="ThreadAttentionDto"/>）。
    /// <see cref="ThreadAttentionQueryDto.CreatorId"/> 为 null 时不按主人筛选（管理端用），用户端必须设它。
    /// </summary>
    Task<Result<ThreadAttentionDto>> GetAttentionAsync(ThreadAttentionQueryDto query)
        => Task.FromResult(Result<ThreadAttentionDto>.Failure(
            "Read state is not supported by this thread service.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 验证用户是否为线程所有者
    /// </summary>
    Task<bool> IsOwnerAsync(Guid threadId, Guid userId);

    /// <summary>
    /// 删除线程
    /// </summary>
    Task<Result> DeleteAsync(Guid id);

    /// <summary>
    /// 导出线程为 JSON 格式
    /// </summary>
    Task<Result<ThreadExportDto>> ExportAsJsonAsync(Guid id);

    /// <summary>
    /// 导出线程为 Markdown 格式
    /// </summary>
    Task<Result<string>> ExportAsMarkdownAsync(Guid id);

    /// <summary>
    /// 往回翻页取线程消息：<paramref name="beforeOrder"/> 之前（不含）的最近 <paramref name="limit"/> 条，旧的在前；
    /// <paramref name="beforeOrder"/> 为 null 时取最新的一页。调用方负责先核线程归属。
    /// </summary>
    Task<Result<ThreadMessagePageDto>> GetMessagesAsync(Guid id, int? beforeOrder, int limit)
        => Task.FromResult(Result<ThreadMessagePageDto>.Failure(
            "Paging thread messages is not supported by this thread service.", 501, ErrorCodes.InternalError));
}

/// <summary>
/// Agent 线程内部服务接口（AgentRuntime 调用）
/// </summary>
public interface IAgentThreadInternalService
{
    /// <summary>
    /// 解析或创建本轮所属的线程，返回实际使用的 ThreadId 及是否为新建线程的标志。
    /// 给定的线程不存在、不归运行发起人所有、或与 <paramref name="agentId"/> 不符时一律抛 404 的 <see cref="BusinessException"/>。
    /// 历史消息不在这里加载（见 <see cref="GetMessageHistoryAsync"/>）。
    /// </summary>
    /// <param name="threadId">要续接的线程；null = 新建一条。</param>
    /// <param name="agentId">这一轮的 Agent；null = 不带 Agent。</param>
    /// <param name="origin">
    /// 新建时写进线程的来源（<see cref="AgentThread.Origin"/>，形状不合规抛 400 <c>AI_INVALID_THREAD_ORIGIN</c>）；续接已有线程时不用。
    /// 调用方负责它可信：聊天端点上新线程的来源由 <see cref="IThreadOriginPolicy"/> 给出。
    /// </param>
    /// <param name="listing">
    /// 新建时线程在不在主人的列表里（<see cref="AgentThread.Listing"/>）；续接已有线程时不用。调用方负责它可信：聊天端点建的线程总是
    /// <see cref="ThreadListing.Listed"/>，只有进程内调用方（<c>AgentRunRequest.ThreadListing</c>）给别的值。
    /// </param>
    /// <param name="ct">取消令牌。</param>
    Task<(Guid threadId, bool isNewThread)> GetOrCreateThreadAsync(
        Guid? threadId, Guid? agentId, string? origin, ThreadListing listing = ThreadListing.Listed, CancellationToken ct = default);

    /// <summary>
    /// 保存消息到线程。
    /// </summary>
    /// <param name="threadId">目标线程 ID</param>
    /// <param name="role">消息角色（user / assistant / tool …）</param>
    /// <param name="content">消息正文</param>
    /// <param name="toolCalls">工具调用的序列化 JSON；无则为 null</param>
    /// <param name="usage">Token 用量的序列化 JSON；无则为 null</param>
    /// <param name="messageId">
    /// Optional pre-generated message ID. When supplied, the message is persisted with this
    /// exact ID - letting callers (e.g. streaming pipelines) surface the ID to clients
    /// before the database write completes. When null, the framework generates one.
    /// </param>
    /// <param name="ct">取消令牌</param>
    /// <returns>The persisted message ID.</returns>
    Task<Guid> SaveMessageAsync(Guid threadId, string role, string content, string? toolCalls = null, string? usage = null, Guid? messageId = null, CancellationToken ct = default);

    /// <summary>
    /// 保存一条用户消息，连同客户端随这一轮带来的每轮元数据（<c>ChatRequestDto.Metadata</c>）。
    /// </summary>
    /// <remarks>
    /// 框架的实现把元数据存在同一行里（<c>AgentThreadMessage.MetadataJson</c>）。默认实现只存消息、不存元数据，
    /// 给替换了本接口的实现保持编译；那样的实现上，重新生成拿不回原来那一轮的元数据。
    /// 用户消息同时把线程的「主人最近发消息的时间」（<c>AgentThread.LastUserMessageTime</c>）往后推到 <c>sentAt</c>：
    /// 主人发出它的时间，null = 现在。排队消息交给 agent 时传它排下的时间：主人那时就发了，列表在那时就挪过它，送达不再挪一次。
    /// </remarks>
    Task<Guid> SaveUserMessageAsync(
        Guid threadId, string content, IReadOnlyDictionary<string, JsonElement>? metadata, Guid? messageId = null, DateTime? sentAt = null, CancellationToken ct = default)
        => SaveMessageAsync(threadId, MessageRole.User, content, messageId: messageId, ct: ct);

    /// <summary>
    /// 在一条已有的消息前面加一行说明（<see cref="ThreadMessageDto.Notices"/>），例如「从账号 A 换到账号 B，接着跑」。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 说明不是对话内容：不交给模型、不进搜索，只在界面上那条消息前面显示一行。接在已有的后面，一条消息最多留
    /// <see cref="ThreadMessageNotice.MaxPerMessage"/> 条（多了丢最早的），每条至多 <see cref="ThreadMessageNotice.MaxTextLength"/> 字。
    /// 外部运行进行中的说明不用它：<c>CliUsageLimitDecision.Notice</c> 等走事件，随那一轮的回答存下。
    /// </para>
    /// <para>默认实现什么都不做，返回 false（替换了本接口的实现不存说明）。</para>
    /// </remarks>
    /// <returns>消息在这条线程里、说明已存下时为 true。</returns>
    Task<bool> AddMessageNoticeAsync(Guid threadId, Guid messageId, ThreadMessageNotice notice, CancellationToken ct = default)
        => Task.FromResult(false);

    /// <summary>
    /// 保存一轮「继续被中断的一轮」的提示：一条用户角色的消息，状态为 <see cref="ThreadMessageStatuses.Continuation"/>
    /// （它是平台写的提示，不是用户说的话；界面显示一行说明而不是正文），带上被继续的那一轮的每轮元数据。
    /// </summary>
    /// <remarks>默认实现存成一条普通的用户消息（没有状态）。</remarks>
    Task<Guid> SaveContinuationMessageAsync(
        Guid threadId, string content, IReadOnlyDictionary<string, JsonElement>? metadata, CancellationToken ct = default)
        => SaveUserMessageAsync(threadId, content, metadata, ct: ct);

    /// <summary>
    /// 保存一条带客户端 id（<c>ChatRequestDto.ClientMessageId</c>）的用户消息：同一条线程里一个客户端 id 只写得下一条。
    /// 线程里已经有这个 id 的消息（包括同一时刻另一个请求刚写下的）时抛 409 <c>AI_DUPLICATE_CLIENT_MESSAGE</c> 的
    /// <see cref="BusinessException"/>，调用方据此不开这一轮。其余同 <see cref="SaveUserMessageAsync"/>。
    /// </summary>
    /// <remarks>
    /// 默认实现不存客户端 id、不去重（给替换了本接口的实现保持编译）：那样的实现上同一个 id 再发一次照常开一轮。
    /// </remarks>
    Task<Guid> SaveUserMessageWithClientIdAsync(
        Guid threadId, string content, IReadOnlyDictionary<string, JsonElement>? metadata, Guid clientMessageId,
        Guid? messageId = null, DateTime? sentAt = null, CancellationToken ct = default)
        => SaveUserMessageAsync(threadId, content, metadata, messageId, sentAt, ct);

    /// <summary>
    /// 记下主人在 <paramref name="sentAt"/> 往线程里发了一条消息、但它还没写进线程（排进了线程的消息队列）：
    /// 线程的「主人最近发消息的时间」只往后推，列表里这一行在主人发出的那一刻就挪到该在的位置。
    /// </summary>
    Task MarkUserMessageAsync(Guid threadId, DateTime sentAt, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>
    /// 获取线程消息历史
    /// </summary>
    Task<List<ChatMessage>> GetMessageHistoryAsync(Guid threadId, int? limit = null, CancellationToken ct = default);

    /// <summary>
    /// 读取线程元数据（<c>AgentThread.Metadata</c> JSON 对象）中某个键的值，返回该值的原始 JSON 文本；
    /// 线程不存在或键不存在返回 null。框架内部按键存放跨轮次的运行状态（如已激活技能）。
    /// </summary>
    Task<string?> GetMetadataValueAsync(Guid threadId, string key, CancellationToken ct = default);

    /// <summary>
    /// 找线程里的一条用户消息：<paramref name="messageId"/> 给出时按 id（必须是这条线程的用户消息），
    /// 为 null 时取最后一条用户消息。找不到返回 null。
    /// </summary>
    Task<ThreadMessageRef?> FindUserMessageAsync(Guid threadId, Guid? messageId, CancellationToken ct = default)
        => throw new NotSupportedException("This thread service cannot look up messages for editing.");

    /// <summary>
    /// 回退线程：删掉 <paramref name="fromOrder"/> 及其后的全部消息（连同它们的附件），返回删掉的条数。
    /// 编辑与重新生成用它；没有实现时调用方失败而不是假装成功。
    /// </summary>
    Task<int> DeleteMessagesFromAsync(Guid threadId, int fromOrder, CancellationToken ct = default)
        => throw new NotSupportedException("This thread service cannot rewind a thread.");

    /// <summary>
    /// 回退线程到用户消息 <paramref name="messageId"/> 之前（<c>IChatThreadRewind</c>）：在线程的消息锁内、同一事务里先问
    /// <paramref name="stillIdle"/>（线程是否仍然空闲），再删掉这条消息及其后的全部消息与附件，并记下 <see cref="AgentThread.TurnsRewound"/>。
    /// <paramref name="stillIdle"/> 失败时原样返回它、什么都不删。消息不是这条线程的用户消息时 400 <c>AI_MESSAGE_NOT_REWINDABLE</c>。
    /// </summary>
    Task<Result<ThreadRewindCut>> RewindToUserMessageAsync(
        Guid threadId, Guid messageId, Func<CancellationToken, Task<Result>> stillIdle, CancellationToken ct = default)
        => Task.FromResult(Result<ThreadRewindCut>.Failure(
            "This thread service cannot rewind a thread.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 线程被回退过、这是之后的第一轮：读出并清掉 <see cref="AgentThread.TurnsRewound"/>（条件更新，并发的两轮只有一轮读到 true）。
    /// </summary>
    Task<bool> ConsumeTurnsRewoundAsync(Guid threadId, CancellationToken ct = default)
        => Task.FromResult(false);

    /// <summary>
    /// 分叉（<c>IChatThreadFork</c>）：为 <paramref name="ownerId"/> 新建一条线程，沿用源线程的 Agent、标题与元数据，
    /// 复制源线程里 <paramref name="throughOrder"/> 及之前的全部消息（原样的顺序、每轮元数据、工具调用）与它们的附件，
    /// 记下分叉来源。返回新线程的 id。
    /// </summary>
    Task<Guid> CopyThroughAsync(
        Guid sourceThreadId, Guid throughMessageId, int throughOrder, Guid ownerId, CancellationToken ct = default)
        => throw new NotSupportedException("This thread service cannot fork a thread.");

    /// <summary>
    /// 记下服务端的一轮把回答写进了线程（<see cref="AgentThread.ReplyTime"/>，只往后走）：主人在 <paramref name="repliedAt"/>
    /// 之后没看过这条线程，它就算未读。在服务端跑、写下回答的一方（外部 agent 的执行器）调它，<b>先于</b>客户端能从流里看到这一轮结束。
    /// 线程不存在时不做任何事；默认实现什么都不记。
    /// </summary>
    /// <param name="threadId">线程。</param>
    /// <param name="repliedAt">写下回答的时间（UTC）。</param>
    /// <param name="ct">取消令牌。</param>
    Task MarkRepliedAsync(Guid threadId, DateTime repliedAt, CancellationToken ct = default)
        => Task.CompletedTask;

    /// <summary>
    /// 改线程在不在主人的列表里（<see cref="AgentThread.Listing"/>）。给服务端代码用：让一条 <see cref="ThreadListing.UntilUserMessage"/>
    /// 的线程提前进列表、把一条线程永远留在列表外（<see cref="ThreadListing.Never"/>）或收回去。不比对主人、不发事件。
    /// 线程不存在（或不在当前租户）时答 404；默认实现答 501。
    /// </summary>
    /// <param name="threadId">线程。</param>
    /// <param name="listing">新的状态。</param>
    /// <param name="ct">取消令牌。</param>
    Task<Result> SetListingAsync(Guid threadId, ThreadListing listing, CancellationToken ct = default)
        => Task.FromResult(Result.Failure(
            "Listing changes are not supported by this thread service.", 501, ErrorCodes.InternalError));

    /// <summary>
    /// 主人自己在线程里说了话：一条 <see cref="ThreadListing.UntilUserMessage"/> 的线程从此进列表，并发布 <see cref="ThreadListedEvent"/>。
    /// 别的状态（已在列表里、<see cref="ThreadListing.Never"/>）与不归 <paramref name="userId"/> 的线程不变。
    /// 聊天入口（<c>IChatService</c>）续接已有线程的每一轮、以及往线程队列里放一条消息时调它；默认实现什么都不做。
    /// </summary>
    /// <param name="threadId">线程。</param>
    /// <param name="userId">说话的人；必须是线程的主人。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>这一次是否把它放进了列表。</returns>
    Task<bool> ListOnUserMessageAsync(Guid threadId, Guid userId, CancellationToken ct = default)
        => Task.FromResult(false);

    /// <summary>
    /// 写入线程元数据中某个键的值（<paramref name="valueJson"/> 为该值的 JSON 文本；null = 移除该键）。
    /// 其它键原样保留。线程不存在时不做任何事。
    /// </summary>
    Task SetMetadataValueAsync(Guid threadId, string key, string? valueJson, CancellationToken ct = default);
}
