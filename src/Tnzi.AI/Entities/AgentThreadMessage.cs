namespace Tnzi.AI.Entities;

/// <summary>
/// Agent 线程消息实体 - 存储对话历史
/// </summary>
public class AgentThreadMessage : CreationAuditedEntity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    /// <summary>
    /// 所属线程 ID
    /// </summary>
    public Guid ThreadId { get; set; }

    /// <summary>
    /// 消息角色: system, user, assistant, tool
    /// </summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>
    /// 消息内容
    /// </summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 工具调用信息（JSON，可选）
    /// </summary>
    public string? ToolCalls { get; set; }

    /// <summary>
    /// Token 使用量（JSON，可选）
    /// </summary>
    public string? Usage { get; set; }

    /// <summary>
    /// 排序顺序
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// 回复没有正常完成时的结局（<see cref="ThreadMessageStatuses"/>：<c>stopped</c> / <c>failed</c> / <c>usage_limit</c> /
    /// <c>compacted</c> / <c>interrupted</c>）；正常完成为 null。用户消息上只有 <c>continuation</c>（平台为继续中断的一轮写下的提示）。
    /// </summary>
    /// <remarks>
    /// 内建引擎只存正常完成的回复，从不写它。外部 CLI 运行被用户停下、或中途失败时，把已经写出的部分与已经发生的工具调用
    /// 照样存下来（那是用户当时看到的、也是 CLI 会话里已经有的），并用它标明这是半截回复。
    /// </remarks>
    public string? Status { get; set; }

    /// <summary>
    /// <see cref="Status"/> 为 <c>usage_limit</c> 时，外部 CLI 账号用量上限的重置时间（UTC）；CLI 没报出来时为 null。
    /// </summary>
    public DateTime? UsageLimitResetsAt { get; set; }

    /// <summary>
    /// 写下这条回复的外部运行（<c>CliRun</c>）；内建引擎的回复、用户消息与这一列之前写下的回复为 null。
    /// </summary>
    public Guid? RunId { get; set; }

    /// <summary>
    /// <see cref="Status"/> 为 <c>interrupted</c> 时，这一轮为什么被中断（<see cref="ThreadMessageInterruptionCauses"/>）；
    /// 运行没记下原因时为 null。
    /// </summary>
    public string? InterruptionCause { get; set; }

    /// <summary>
    /// <see cref="Status"/> 为 <c>interrupted</c> 时，知道的细节（宿主给的原因、退出码，英文）；没有时为 null。
    /// </summary>
    public string? InterruptionDetail { get; set; }

    /// <summary>
    /// 被中断的这一轮被继续的时间（UTC，<c>POST chat/runs/{runId}/continue</c>）；还没继续过时为 null。
    /// 一次中断只能继续一次：这一列以「仍为 null」为条件写下，写下的一方才开新的一轮。
    /// </summary>
    public DateTime? ContinuedAt { get; set; }

    /// <summary>
    /// 助手消息：这条回复所在的这一轮（一轮被插话或后台任务分成几条时，是这一条那一段）开始工作的时间（UTC）。
    /// 由写下回复的一方按它亲眼看到的开始记下；不知道时为 null（内建引擎、迁移前的消息），界面不据此推算用时。
    /// </summary>
    public DateTime? TurnStartTime { get; set; }

    /// <summary>
    /// 助手消息：这一段回复结束的时间（UTC），与 <see cref="TurnStartTime"/> 一起写下；没有时为 null。
    /// </summary>
    public DateTime? TurnEndTime { get; set; }

    /// <summary>
    /// 用户消息：客户端随这一轮发来的每轮元数据（<c>ChatRequestDto.Metadata</c>，JSON 对象），由消费方定义键与值；
    /// 没带时为 null。随消息存下是为了重新生成时原样再带一次、重新加载时客户端还看得到这一轮指向了什么。
    /// </summary>
    public string? MetadataJson { get; set; }

    /// <summary>
    /// 回复：这一轮换了一家外部 CLI 接着答（<c>CliHandoff</c> 的 JSON）；没换时为 null。重新加载后回答前面照样有那一行。
    /// </summary>
    public string? HandoffJson { get; set; }

    /// <summary>
    /// 显示在这条消息前面的说明行（<c>ThreadMessageNotice</c> 的 JSON 数组），由使用方留下：外部运行的 <c>Notice</c> 事件随回答存进来，
    /// 或经 <c>IAgentThreadInternalService.AddMessageNoticeAsync</c> 加到已有的消息上。没有时为 null。它们不是对话内容，不交给模型。
    /// </summary>
    public string? NoticesJson { get; set; }

    /// <summary>
    /// 用户消息：客户端给它起的 id（<c>ChatRequestDto.ClientMessageId</c>）。同一条线程里一个 id 只有一条消息：
    /// 带同一个 id 再发一次不会再开一轮（答 409 <c>AI_DUPLICATE_CLIENT_MESSAGE</c>），客户端也能按它问这条消息到没到
    /// （<c>GET chat/messages/by-client-id/{id}</c>）。没给时为 null。
    /// </summary>
    public Guid? ClientMessageId { get; set; }

    /// <summary>
    /// Identifier words of <see cref="Content"/> (<c>ParseConfigAsync</c> → <c>parseconfigasync parse config async</c>), so
    /// conversation search finds them by their parts. Derived by the framework on every write
    /// (<see cref="Tnzi.AI.Search.ThreadMessageSearchText"/>); empty when there are none, null only on rows written
    /// before search existed (the search maintenance pass fills those in).
    /// </summary>
    public string? SearchIdentifiers { get; set; }

    /// <summary>
    /// CJK bigrams of <see cref="Content"/> (<c>数据库</c> → <c>数据 据库 库</c>), so conversation search finds Chinese,
    /// Japanese and Korean words through the index (<see cref="Tnzi.AI.Search.SearchCjk"/>). Derived alongside
    /// <see cref="SearchIdentifiers"/>, with the same null / empty meaning.
    /// </summary>
    public string? SearchCjk { get; set; }

    /// <summary>
    /// Plain text of <see cref="ToolCalls"/> (tool names, arguments, results and errors, capped), searched when a search
    /// includes tool output. Derived alongside <see cref="SearchIdentifiers"/>, with the same null / empty meaning.
    /// </summary>
    public string? SearchToolText { get; set; }

    /// <summary>
    /// JSON array of component IDs attached to this message (for session restore).
    /// The framework neither reads nor writes it; an application that emits <c>StreamEvent.ComponentRef</c> persists the IDs here.
    /// </summary>
    public string? ComponentRefs { get; set; }

    /// <summary>
    /// 反馈评价: true=👍, false=👎, null=未评价
    /// </summary>
    public bool? FeedbackRating { get; set; }

    /// <summary>
    /// 差评原因标签（JSON 数组，多选），如 ["incorrect","too_long"]
    /// </summary>
    public string? FeedbackTags { get; set; }

    /// <summary>
    /// 反馈文本
    /// </summary>
    public string? FeedbackComment { get; set; }

    /// <summary>
    /// 反馈提交时间
    /// </summary>
    public DateTime? FeedbackTime { get; set; }

    /// <summary>
    /// 导航属性
    /// </summary>
    public virtual AgentThread? Thread { get; set; }
}
