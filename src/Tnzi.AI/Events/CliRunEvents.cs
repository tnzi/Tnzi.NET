namespace Tnzi.AI.Events;

/// <summary>
/// 一次外部 CLI 运行（<c>ICliAgentDispatcher.EnqueueAsync</c> 入队的那种）到达终态时发布：
/// 正常完成、失败、超时、被取消，无论由哪条路径落下、落在哪个宿主上。
/// </summary>
/// <remarks>
/// <para>
/// <b>每次转换恰好一条</b>：终态只由 <c>Tnzi.AI.Cli</c> 的一个入口写下，写入以「这条运行还没结束」为条件，
/// 只有真正完成这次转换的一方发布；两个宿主为同一条运行赛跑时，输掉的一方什么都不写、什么都不发。
/// 还在排队、执行中的运行不发；打回队列（宿主停机、租约回收）不是终态，也不发。
/// 线程被删除时连同记录一起删掉的运行（排队中的、删除之后才被认领的）没有终态，不发，那一侧的信号是 <see cref="ThreadDeletedEvent"/>。
/// </para>
/// <para>
/// <b>发布在终态提交之后</b>：处理器按 <see cref="RunId"/> 回读，看到的就是已经结束的运行。
/// 只走本地总线（没有发件箱），在记下这次转换的那个宿主上派发，那不一定是入队的宿主；
/// 终态提交之后、发布之前进程死掉，这一次的事件就没有了。
/// </para>
/// <para>
/// 同步处理器跑在终态转换里面（例如执行器在清理工作区、结算配额之前），发通知这类慢操作请标
/// <see cref="BackgroundEventHandlerAttribute"/>。后台处理器没有当前用户：<c>ICliAgentDispatcher.GetAsync</c>
/// 按调用者可见性判定，在那里答 404；通知需要的字段都在事件上，要更多就直接读 <c>CliRun</c> 仓储（处理器运行在
/// <see cref="EventBase.TenantId"/> 指定的租户下，已设为运行自己的租户）。
/// </para>
/// <para>
/// 不复用 <see cref="AgentRunCompletedEvent"/> / <see cref="AgentRunFailedEvent"/> / <see cref="AgentRunCancelledEvent"/>：
/// 那组的 <c>RunId</c> 是内建执行的 <c>AgentRun</c> 主键，外部执行的记录是另一张表的 <c>CliRun</c>（不建 <c>AgentRun</c>），
/// 按那组的约定拿 RunId 去查一律落空，已有的订阅者还会开始收到他们查不到的 id；那组按结局拆成三个互斥类型，
/// 超时并进 Failed，没有稳定的失败分类，<c>IsStreaming</c> / <c>ExecutionMode</c> 是内建管线的概念。
/// 这里一个类型覆盖全部结局，由 <see cref="Status"/> 区分。
/// </para>
/// </remarks>
public class CliRunFinishedEvent : EventBase
{
    /// <summary>运行 ID（<c>EnqueueAsync</c> 返回的那个）</summary>
    public Guid RunId { get; init; }

    /// <summary>调度方给的框架 AgentRun 关联 id（只对受信任的调度方采纳，多数运行为 null）</summary>
    public Guid? AgentRunId { get; init; }

    /// <summary>执行的 Agent</summary>
    public Guid AgentId { get; init; }

    /// <summary>关联的对话线程（一次性任务为 null）</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>运行归属的用户（运行记录的 <c>CreatorId</c>：入队时的当前用户；后台入队时为 null）</summary>
    public Guid? UserId { get; init; }

    /// <summary>终态：Completed / Failed / Cancelled / TimedOut</summary>
    public CliRunStatus Status { get; init; }

    /// <summary>失败分类（Completed 时为 null；取消为 <see cref="CliRunFailureReason.Cancelled"/>）</summary>
    public CliRunFailureReason? FailureReason { get; init; }

    /// <summary>失败或取消的原因文本（含 stderr 尾部），没有时为 null</summary>
    public string? Error { get; init; }

    /// <summary>最终交付物（与运行记录的 <c>Output</c> 相同，不含过程叙述），只有 Completed 才有</summary>
    public string? Output { get; init; }

    /// <summary>执行耗时（毫秒），进程没有跑起来的运行为 0</summary>
    public long DurationMs { get; init; }

    /// <summary>这次运行回答的用户消息（聊天路径入队的运行才有）</summary>
    public Guid? UserMessageId { get; init; }

    /// <summary>
    /// 运行结束时写进线程的回复消息：完成的运行，以及被停下或失败之前已经写出内容的运行。没写时为 null。
    /// 回复先于终态写入，所以收到事件时它已经在线程里了。
    /// </summary>
    public Guid? AssistantMessageId { get; init; }

    /// <summary>
    /// <see cref="FailureReason"/> 为 <see cref="CliRunFailureReason.UsageLimit"/> 时，账号用量上限的重置时间（UTC）；
    /// CLI 没报出来时为 null。据此告诉用户「大约几点之后再试」。
    /// </summary>
    public DateTime? UsageLimitResetsAt { get; init; }
}

/// <summary>
/// 同一线程的下一条运行接过了一条等后台任务的运行的进程（<c>Tnzi.AI.Cli</c>，文档 <c>ai-cli.md</c> §6.18「等待期间的下一条消息」）：
/// 从这一刻起，那个进程的模型调用、回写调用与用量都属于 <see cref="ToRunId"/>。
/// </summary>
/// <remarks>
/// <para>
/// <b>在新提示写进进程的 stdin 之前同步发布</b>（交出它的 <see cref="FromRunId"/> 已经落了终态）：消费方按运行签进进程环境的东西（模型网关令牌之类）
/// 绑在起进程的那条运行（<see cref="LaunchedByRunId"/>）上、改不了，处理器在这里把授权与记账挪给 <see cref="ToRunId"/>，接下来的请求就不会被拒。
/// 处理器的异常只记 Warning，这一轮照常进行：权威的答案是持久化的那条链接（<c>CliRun.ProcessLaunchedByRunId</c>，
/// 经 <c>ICliProcessOwnership.GetCurrentOwnerAsync(LaunchedByRunId)</c> 随时可查，别的副本也看得见），事件只是让处理器不必轮询。
/// </para>
/// <para>
/// 只走本地总线，在执行这条运行的副本上派发。同步处理器跑完之后提示才写进去，所以挪授权要放在同步处理器里；
/// 标了 <see cref="BackgroundEventHandlerAttribute"/> 的处理器可能晚于进程的第一次模型调用，只适合通知这类旁路工作。
/// </para>
/// </remarks>
public class CliRunProcessHandedOverEvent : EventBase
{
    /// <summary>交出进程的运行（已经落了终态）。</summary>
    public Guid FromRunId { get; init; }

    /// <summary>接过进程的运行（Running）：此刻拥有进程。</summary>
    public Guid ToRunId { get; init; }

    /// <summary>起这个进程的运行：进程的启动环境绑在它上面。一路交接下去也是最初起它的那条（第一次交接时等于 <see cref="FromRunId"/>）。</summary>
    public Guid LaunchedByRunId { get; init; }

    /// <summary>接过进程的运行的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>线程（两条运行同一条）。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>接过进程的运行归属的用户（它的 <c>CreatorId</c>）。</summary>
    public Guid? UserId { get; init; }
}

/// <summary>
/// 一次外部 CLI 运行入队（<c>ICliAgentDispatcher.EnqueueAsync</c>）：线程上开始了一轮。
/// </summary>
/// <remarks>
/// <para>
/// <b>发布在排队行提交之后</b>：入队在工作单元事务里时（请求作用域）推迟到提交之后，没有事务时写入即提交、随即发布。
/// 处理器按 <see cref="RunId"/> 回读看得到这条运行（它可能已经被认领、甚至已经结束）。
/// </para>
/// <para>
/// 只走本地总线，在入队的副本上派发。打回队列（宿主停机、租约回收）、交接进程不是新的入队，不发。
/// </para>
/// </remarks>
public class CliRunEnqueuedEvent : EventBase
{
    /// <summary>运行 ID（<c>EnqueueAsync</c> 返回的那个）。</summary>
    public Guid RunId { get; init; }

    /// <summary>执行的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>关联的对话线程（一次性任务为 null）。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>运行归属的用户（运行记录的 <c>CreatorId</c>）；没有登录用户、也没有代谁入队的后台入队为 null。</summary>
    public Guid? UserId { get; init; }
}

/// <summary>
/// 一次外部 CLI 运行开始等使用方回答（文档 <c>ai-cli.md</c> §6.16 / §6.17）：CLI 要做一件档位不自动放行的事、agent 问用户问题、
/// agent 交出计划等批准。这一轮停在那里，直到有人回答、到了期限或运行结束。
/// </summary>
/// <remarks>
/// <para>
/// <b>每个请求恰好一条</b>：请求行建出、它的 <c>PermissionRequest</c> 事件落库之后发布，此刻
/// <c>ICliAgentDispatcher.GetPendingPermissionsAsync</c> 已经列得出它。服务端重启后重新附着的运行在重放里再次遇到同一个请求时认回原来那一行，不再发；
/// 建行之后、发布之前进程死掉，这一次就没有了（与 <see cref="CliRunFinishedEvent"/> 同样只走本地总线，没有发件箱）。
/// </para>
/// <para>
/// 在执行这条运行的副本上、执行器的主循环里同步派发：同步处理器拖住的是这一轮读 CLI 输出，发通知这类慢操作请标
/// <see cref="BackgroundEventHandlerAttribute"/>。请求的结局是 <see cref="CliRunPermissionResolvedEvent"/>；运行先结束时还有 <see cref="CliRunFinishedEvent"/>。
/// </para>
/// </remarks>
public class CliRunPermissionRequestedEvent : EventBase
{
    /// <summary>运行 ID。</summary>
    public Guid RunId { get; init; }

    /// <summary>请求 ID（回答接口的 <c>requestId</c>）。</summary>
    public Guid RequestId { get; init; }

    /// <summary>执行的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>关联的对话线程（一次性任务为 null）。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>运行归属的用户（运行记录的 <c>CreatorId</c>）：能回答这个请求的人。后台入队的运行为 null。</summary>
    public Guid? UserId { get; init; }

    /// <summary>请求的种类（<see cref="CliInteractionKinds"/>）：<c>permission</c>、<c>question</c> 或 <c>plan</c>。</summary>
    public string Kind { get; init; } = CliInteractionKinds.Permission;

    /// <summary>工具名（权限请求要用的那个工具；问题是 <c>AskUserQuestion</c>，计划是 <c>ExitPlanMode</c>）；CLI 没给时为 null。</summary>
    public string? Tool { get; init; }

    /// <summary>过了这个时刻（UTC）没人回答就按拒绝交给 CLI。</summary>
    public DateTime ExpiresAt { get; init; }
}

/// <summary>
/// <see cref="CliRunPermissionRequestedEvent"/> 的那个请求有了结局、不再等人：有人回答了（允许或拒绝）、到了期限，或运行在回答之前结束（<see cref="Status"/>）。
/// </summary>
/// <remarks>
/// <para>
/// 发布在结局写给 CLI（或随运行结束记下）之后，每个请求最多一条；重放里原样再交给 CLI 的结局不再发。
/// 消费方据此收回「需要你」的通知：回答可能来自另一台设备，也可能没人回答。
/// </para>
/// <para>
/// 只走本地总线，在执行这条运行的副本上派发；同步处理器拖住的是这一轮，慢操作请标 <see cref="BackgroundEventHandlerAttribute"/>。
/// </para>
/// </remarks>
public class CliRunPermissionResolvedEvent : EventBase
{
    /// <summary>运行 ID。</summary>
    public Guid RunId { get; init; }

    /// <summary>请求 ID。</summary>
    public Guid RequestId { get; init; }

    /// <summary>执行的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>关联的对话线程（一次性任务为 null）。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>运行归属的用户（运行记录的 <c>CreatorId</c>）。</summary>
    public Guid? UserId { get; init; }

    /// <summary>请求的种类（<see cref="CliInteractionKinds"/>）。</summary>
    public string Kind { get; init; } = CliInteractionKinds.Permission;

    /// <summary>工具名；CLI 没给时为 null。</summary>
    public string? Tool { get; init; }

    /// <summary>结局：<c>Allowed</c> / <c>Denied</c> / <c>TimedOut</c> / <c>Cancelled</c>（运行先结束）。</summary>
    public CliPermissionStatus Status { get; init; }
}

/// <summary>
/// 一条在等执行目标的外部 CLI 运行（排队中，或等着接回进程）：使用方开始说那个目标还活着、只是忙（<see cref="Busy"/> 为 true），
/// 或者不再这么说（目标上线了、使用方改答别的，<see cref="Busy"/> 为 false）。
/// </summary>
/// <remarks>
/// <para>
/// 按运行时的忙碌状态转换发布（<c>Tnzi.AI.Cli</c> 的 <c>ICliTargetActivator</c> 答 <c>CliActivationResult.Busy</c>），转换那一刻在等这个目标的每条运行各一条；
/// 忙碌期间重复的回答不再发。只走本地总线，在记下这次转换的副本上派发。忙碌期间新排进来的运行不补发：
/// 读运行（<c>CliRunDto.TargetBusySince</c>）就知道。
/// </para>
/// </remarks>
public class CliRunTargetBusyChangedEvent : EventBase
{
    /// <summary>在等的运行。</summary>
    public Guid RunId { get; init; }

    /// <summary>执行的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>关联的对话线程（一次性任务为 null）。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>运行归属的用户（它的 <c>CreatorId</c>）。</summary>
    public Guid? UserId { get; init; }

    /// <summary>执行目标标识（远程运行时的 <c>HostId</c>）。</summary>
    public string TargetId { get; init; } = string.Empty;

    /// <summary>true = 目标开始被说成忙；false = 不再忙。</summary>
    public bool Busy { get; init; }

    /// <summary>忙的原因（使用方给的，给使用者看）；<see cref="Busy"/> 为 false 时为 null。</summary>
    public string? Reason { get; init; }
}
