namespace Tnzi.AI.Dtos;

/// <summary>
/// 一台宿主上一个可用的外部 agent CLI（读模型）。
/// </summary>
public class CliRuntimeDto
{
    /// <summary>运行时 ID</summary>
    public Guid Id { get; set; }
    /// <summary>宿主标识（进程内 = 机器名；远程 daemon = daemon 自报 ID）</summary>
    public string HostId { get; set; } = string.Empty;
    /// <summary>provider 键，对应描述表，如 "claude"</summary>
    public string ProviderKey { get; set; } = string.Empty;
    /// <summary>provider 展示名，如 "Claude Code"</summary>
    public string? ProviderDisplayName { get; set; }
    /// <summary>协议族名（stream-json / acp / vendor-app-server）</summary>
    public string? Protocol { get; set; }
    /// <summary>展示名</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>探测到的可执行文件绝对路径</summary>
    public string ExecutablePath { get; set; } = string.Empty;
    /// <summary>探测到的 CLI 版本。仅供观测，绝不用于选择行为分支</summary>
    public string? CliVersion { get; set; }
    /// <summary>执行位置</summary>
    public CliRuntimeMode Mode { get; set; }
    /// <summary>可用状态</summary>
    public CliRuntimeStatus Status { get; set; }
    /// <summary>最近心跳</summary>
    public DateTime? LastSeenAt { get; set; }
    /// <summary>远程运行时：使用方说执行目标还活着、只是忙的这一段从什么时候开始（没说过或已上线时为 null）</summary>
    public DateTime? BusySince { get; set; }
    /// <summary>使用方最近一次说它忙的时间</summary>
    public DateTime? BusyReportedAt { get; set; }
    /// <summary>使用方给的忙碌原因（给使用者看）</summary>
    public string? BusyReason { get; set; }
    /// <summary>宿主信息 JSON（OS、架构等），仅供展示</summary>
    public string? HostInfoJson { get; set; }
    /// <summary>本 runtime 最大并发运行数</summary>
    public int MaxConcurrentRuns { get; set; }
    /// <summary>用户可见的启动骨架预览，如 "claude (stream-json)"</summary>
    public string? LaunchHeader { get; set; }
    /// <summary>CLI 最近一次握手时自己报的能力；还没跑过、或协议不报（stream-json）时为 null</summary>
    public CliAgentCapabilities? Capabilities { get; set; }
    /// <summary><see cref="Capabilities"/> 是什么时候报的</summary>
    public DateTime? CapabilitiesReportedAt { get; set; }
    /// <summary>创建时间</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 管理端可改的运行时字段。探测得来的路径/版本不在此列 —— 那些是观测结果，不是配置。
/// </summary>
public class UpdateCliRuntimeDto
{
    /// <summary>展示名</summary>
    public string? Name { get; set; }
    /// <summary>可用状态（仅允许在 Online / Disabled 间切换）</summary>
    public CliRuntimeStatus? Status { get; set; }
    /// <summary>最大并发运行数</summary>
    public int? MaxConcurrentRuns { get; set; }
}

/// <summary>
/// Agent 与外部运行时的绑定。<b>绑定存在即代表该 Agent 走外部执行。</b>
/// </summary>
public class CliAgentBindingDto
{
    /// <summary>绑定 ID</summary>
    public Guid Id { get; set; }
    /// <summary>框架 Agent ID</summary>
    public Guid AgentId { get; set; }
    /// <summary>外部运行时 ID</summary>
    public Guid CliRuntimeId { get; set; }
    /// <summary>运行时展示名（投影，便于列表直接渲染）</summary>
    public string? CliRuntimeName { get; set; }
    /// <summary>provider 键（投影）</summary>
    public string? ProviderKey { get; set; }
    /// <summary>模型覆盖。空 = 用 CLI 自己的默认</summary>
    public string? Model { get; set; }
    /// <summary>运行时原生的推理强度值，原样往返。空 = CLI 默认</summary>
    public string? ThinkingLevel { get; set; }
    /// <summary>每 agent 自定义 CLI 参数</summary>
    public List<string>? CustomArgs { get; set; }
    /// <summary>受管 MCP 配置 JSON。null = 继承宿主本机配置</summary>
    public string? McpConfigJson { get; set; }
    /// <summary>工作目录策略</summary>
    public CliWorkDirectoryMode WorkDirectoryMode { get; set; }
    /// <summary>WorkDirectoryMode = UserProvided 时的绝对路径</summary>
    public string? UserWorkDirectory { get; set; }
    /// <summary>是否把 Agent 的 SystemPrompt 写进 brief</summary>
    public bool InjectAgentInstructions { get; set; }
    /// <summary>是否把 Agent 授予的 skills 物化到 provider 原生目录</summary>
    public bool MaterializeSkills { get; set; }
    /// <summary>本 agent 的空闲看门狗覆盖（只允许收紧，不允许放宽）</summary>
    public TimeSpan? IdleWatchdog { get; set; }
    /// <summary>
    /// 绑定的 provider 能接收的消息附件种类（图片、PDF）。收不了的附件以 415 拒绝整条消息，而不是只发文本。
    /// </summary>
    public CliAttachmentKinds AcceptedAttachments { get; set; }
}

/// <summary>
/// 新建或更新一条 Agent → 运行时绑定。
/// </summary>
public class UpsertCliAgentBindingDto
{
    /// <summary>外部运行时 ID</summary>
    public Guid CliRuntimeId { get; set; }
    /// <summary>模型覆盖</summary>
    public string? Model { get; set; }
    /// <summary>运行时原生推理强度值</summary>
    public string? ThinkingLevel { get; set; }
    /// <summary>每 agent 自定义 CLI 参数</summary>
    public List<string>? CustomArgs { get; set; }
    /// <summary>受管 MCP 配置 JSON</summary>
    public string? McpConfigJson { get; set; }
    /// <summary>工作目录策略</summary>
    public CliWorkDirectoryMode WorkDirectoryMode { get; set; } = CliWorkDirectoryMode.PerThread;
    /// <summary>UserProvided 时的绝对路径</summary>
    public string? UserWorkDirectory { get; set; }
    /// <summary>是否注入 Agent 指令到 brief</summary>
    public bool InjectAgentInstructions { get; set; } = true;
    /// <summary>是否物化 skills</summary>
    public bool MaterializeSkills { get; set; } = true;
    /// <summary>空闲看门狗覆盖（只收紧）</summary>
    public TimeSpan? IdleWatchdog { get; set; }
}

/// <summary>
/// 入队一次外部执行。
/// </summary>
public class CliRunRequestDto
{
    /// <summary>要执行的 Agent（必须已有绑定）</summary>
    public Guid AgentId { get; set; }
    /// <summary>提示词</summary>
    public string Prompt { get; set; } = null!;
    /// <summary>关联对话线程（聊天场景）</summary>
    public Guid? ThreadId { get; set; }
    /// <summary>
    /// 调用方已有的框架 AgentRun 的关联 id，原样记在运行记录上。只是关联键：不会因此新建 AgentRun，
    /// 外部执行也不会出现在 AgentRun 的列表或视图里。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="Priority"/> 同一规则：只对持有 <c>ai.cliRun.execute</c> 的调用方、以及没有登录用户的进程内调用方生效，
    /// 其余一律丢弃（用户自填一个就能把自己的运行挂到别人的 AgentRun 名下）。
    /// </remarks>
    public Guid? AgentRunId { get; set; }
    /// <summary>队列优先级，大者先</summary>
    /// <remarks>
    /// 只对持有 <c>ai.cliRun.execute</c> 的调用方、以及没有登录用户的进程内调用方生效，其余一律按 0 排队：
    /// 队列只有一个、所有租户共用，用户自填的优先级等于插到所有人前面。
    /// </remarks>
    public int Priority { get; set; }
    /// <summary>
    /// 追加到本轮提示尾部的易变上下文（触发者、上一轮是否丢失上下文等）。
    /// <b>不要</b>把它写进 brief —— brief 位于缓存前缀，每轮变化会作废整段历史的 prompt cache。
    /// </summary>
    public string? PerTurnContext { get; set; }
    /// <summary>发起用户</summary>
    public Guid? UserId { get; set; }

    /// <summary>
    /// 随提示一起交给 CLI 的附件：图片（<see cref="ImageContentPartDto"/>，内联 base64）与 PDF
    /// （<see cref="DocumentContentPartDto"/>）；这一轮收文件时（<c>ICliFileAttachmentPolicy</c>）还有其余类型的文件
    /// （<see cref="DocumentContentPartDto"/>，不交给模型，agent 用工具打开）。文本块不在这里，文本走 <see cref="Prompt"/>。
    /// </summary>
    /// <remarks>
    /// 入队时按 <c>AI:Chat:Attachments</c> 校验并存档（与 <see cref="UserMessageId"/> 关联，线程重新加载时随消息显示），
    /// provider 不接收附件、类型不支持（或这一轮不收文件）、超出上限都当场拒绝，绝不只发文本。
    /// </remarks>
    public List<ContentPartDto>? Attachments { get; set; }

    /// <summary>
    /// 这次运行回答的那条用户消息（<see cref="ThreadId"/> 里的）。聊天路径总会给出：附件随它显示，
    /// 运行结束时的回复写在它之后，编辑或重新生成它时 CLI 会话也据此回到它之前的那一轮。
    /// </summary>
    public Guid? UserMessageId { get; set; }

    /// <summary>
    /// 这一轮要用的模型（交给 CLI 的 <c>--model</c>）；null = 用绑定上配的模型或 provider 默认。
    /// </summary>
    /// <remarks>
    /// 调度器按用户被允许的模型校验它（<c>IUsagePolicyService.ResolveChatModelAsync</c>）：没配模型清单时不采纳，
    /// 不在允许列表里答 403 <c>AI_MODEL_NOT_ALLOWED</c>。持 <c>ai.cliRun.execute</c> 的调用方与没有登录用户的进程内调用原样采纳。
    /// </remarks>
    public string? Model { get; set; }

    /// <summary>
    /// 这一轮的推理强度（运行时原生值）；null = 用绑定上的 <c>ThinkingLevel</c>。
    /// </summary>
    /// <remarks>
    /// 校验口径同 <see cref="Model"/>：调度器按这一轮的模型可选的档位校验（<c>IUsagePolicyService.ResolveChatTurnAsync</c>），
    /// 不在其中答 403 <c>AI_EFFORT_NOT_ALLOWED</c>；持 <c>ai.cliRun.execute</c> 的调用方与没有登录用户的进程内调用原样采纳。
    /// </remarks>
    [MaxLength(64)]
    public string? Effort { get; set; }

    /// <summary>
    /// 这一轮的每轮元数据（聊天门面交来的 <c>ChatRequestDto.Metadata</c>，已校验）；不落库。校验模型与强度时交给应用的
    /// <c>IChatModelTargetResolver</c>（用户在输入框旁的「运行选择」），落点解析时在 <c>CliRunPlacementRequest.Metadata</c> 里。
    /// </summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, JsonElement>? Metadata { get; set; }

    /// <summary>
    /// 这一轮有没有人在等：true = agent 可以问用户问题（<c>AskUserQuestion</c>）、交出计划等批准（<c>ExitPlanMode</c>），
    /// 「先问我」与「计划」档的权限请求交给使用方批准（都是 <c>PermissionRequest</c> 事件 + 回答接口）；
    /// false = 没有人能回答（定时任务、后台派发）：agent 拿不到提问工具，要权限的操作按档位直接拒绝。null = false。
    /// </summary>
    /// <remarks>
    /// 聊天路径（门面）对有登录用户的一轮给 true。启动档案的 <c>CliLaunchProfile.Attended</c> 可以按运行改写它。
    /// 问题与计划只有 provider 支持时才有（claude）；别的 provider 上这一项只影响「先问我」档的权限请求。
    /// </remarks>
    public bool? Attended { get; set; }
}

/// <summary>
/// 回答外部运行的一个请求（权限、问题或计划，见 <see cref="CliAgentPermission.Kind"/>）。
/// </summary>
public class CliPermissionAnswerDto
{
    /// <summary>选中的选项 id：必须是请求事件 <c>permission.options</c> 里的一个。</summary>
    public string OptionId { get; set; } = null!;

    /// <summary>
    /// 拒绝时交给 agent 的说明（可选，例如「不要改这个文件，改用……」；拒绝计划时是对计划的意见）。允许时忽略。
    /// </summary>
    public string? Message { get; set; }

    /// <summary>
    /// 问题请求选 <see cref="CliInteractionOptionIds.Submit"/> 时必填：问题原文 → 回答。每个问题都要答；单选的问题恰好一个回答，
    /// 多选的至少一个。回答通常是选项的标签，也可以是用户自己写的一句话。其余请求忽略。
    /// </summary>
    public Dictionary<string, List<string>>? Answers { get; set; }

    /// <summary>
    /// 回答是在哪台设备或哪个客户端上给出的（可选，至多 64 字，例如 <c>phone</c>、<c>desktop</c> 或设备名），
    /// 原样记进结局（<see cref="CliAgentPermission.ResolvedOn"/>），对话里的回执据此写「在手机上回答」。
    /// </summary>
    public string? ResolvedOn { get; set; }
}

/// <summary>
/// 一个请求已有的结局：回答被拒为 409 <c>AI_CLI_PERMISSION_REQUEST_CLOSED</c> 时的错误详情（<c>errorDetails</c>）。
/// </summary>
/// <remarks>
/// 另一台设备、另一段对话先答了，或者请求超时、随运行结束：卡片据此写「已经批准」「已经拒绝」，而不是报错。
/// 字段与流上的 <c>permission_resolved</c> 事件同名。
/// </remarks>
public sealed class CliPermissionResolutionDto
{
    /// <summary>请求 id。</summary>
    public Guid RequestId { get; init; }

    /// <summary>请求的种类（<see cref="CliInteractionKinds"/>）。</summary>
    public string Kind { get; init; } = CliInteractionKinds.Permission;

    /// <summary>结局：<c>Allowed</c> / <c>Denied</c> / <c>TimedOut</c> / <c>Cancelled</c>。</summary>
    public CliPermissionStatus Status { get; init; }

    /// <summary>选中的选项 id；超时、随运行结束时为 null。</summary>
    public string? OptionId { get; init; }

    /// <summary>选中的选项在请求里的名字。</summary>
    public string? OptionLabel { get; init; }

    /// <summary>回答的人。</summary>
    public Guid? AnsweredBy { get; init; }

    /// <summary>回答给出的设备或客户端（回答里的 <see cref="CliPermissionAnswerDto.ResolvedOn"/>）。</summary>
    public string? ResolvedOn { get; init; }

    /// <summary>有了结局的时刻（UTC）。</summary>
    public DateTime? ResolvedAt { get; init; }
}

/// <summary>
/// 不经当前用户回答一个请求时，以谁的名义、凭什么（<c>ICliAgentDispatcher.AnswerPermissionOnBehalfAsync</c>）。
/// </summary>
/// <remarks>
/// 例如一段对话把工作交给另一段对话里的外部运行，在自己这边替用户回答那次运行的卡片：调用方在后台作用域里，没有当前用户。
/// </remarks>
public sealed record CliPermissionAnswerAuthority
{
    /// <summary>以谁的名义回答。必须就是派出这次运行的人，否则答 404：这一道由框架守着。</summary>
    public required Guid UserId { get; init; }

    /// <summary>
    /// 消费方自己的检查（例如「这段对话确实把工作交给了那次运行所在的对话」）；返回 false 答 404。null = 只看同一个人。
    /// </summary>
    public Func<CliPermissionAnswerScope, CancellationToken, Task<bool>>? Authorize { get; init; }
}

/// <summary>交给 <see cref="CliPermissionAnswerAuthority.Authorize"/> 的事实，全部取自运行与请求记录。</summary>
public sealed record CliPermissionAnswerScope
{
    /// <summary>运行 id。</summary>
    public required Guid RunId { get; init; }

    /// <summary>请求 id。</summary>
    public required Guid RequestId { get; init; }

    /// <summary>运行的租户。</summary>
    public Guid? TenantId { get; init; }

    /// <summary>运行所属的 Agent。</summary>
    public Guid AgentId { get; init; }

    /// <summary>运行所在的线程；不属于线程时为 null。</summary>
    public Guid? ThreadId { get; init; }

    /// <summary>派出运行的人。</summary>
    public Guid? CreatorId { get; init; }

    /// <summary>请求的种类（<see cref="CliInteractionKinds"/>）。</summary>
    public required string Kind { get; init; }

    /// <summary>工具名。</summary>
    public string? Tool { get; init; }
}

/// <summary>
/// 一次外部执行的记录。
/// </summary>
public class CliRunDto
{
    /// <summary>Run ID</summary>
    public Guid Id { get; set; }
    /// <summary>Agent ID</summary>
    public Guid AgentId { get; set; }
    /// <summary>运行时 ID</summary>
    public Guid CliRuntimeId { get; set; }
    /// <summary>provider 键（投影）</summary>
    public string? ProviderKey { get; set; }
    /// <summary>关联的框架 AgentRun</summary>
    public Guid? AgentRunId { get; set; }
    /// <summary>关联对话线程</summary>
    public Guid? ThreadId { get; set; }
    /// <summary>状态</summary>
    public CliRunStatus Status { get; set; }
    /// <summary>优先级</summary>
    public int Priority { get; set; }
    /// <summary>提示词</summary>
    public string Prompt { get; set; } = string.Empty;
    /// <summary>最终交付物</summary>
    public string? Output { get; set; }
    /// <summary>错误信息</summary>
    public string? Error { get; set; }
    /// <summary>失败分类</summary>
    public CliRunFailureReason? FailureReason { get; set; }
    /// <summary>失败分类为 Interrupted 时为什么被中断（服务重启、进程中途退出）；<see cref="Error"/> 写着细节</summary>
    public CliRunInterruptionCause? InterruptionCause { get; set; }
    /// <summary>provider 侧会话 ID</summary>
    public string? ProviderSessionId { get; set; }
    /// <summary>工作目录绝对路径</summary>
    public string? WorkDirectory { get; set; }
    /// <summary>认领时间</summary>
    public DateTime? DispatchedAt { get; set; }
    /// <summary>开始执行时间</summary>
    public DateTime? StartedAt { get; set; }
    /// <summary>结束时间</summary>
    public DateTime? CompletedAt { get; set; }
    /// <summary>耗时（毫秒）</summary>
    public long DurationMs { get; set; }
    /// <summary>这一轮按模型分组的用量 JSON（不是会话累计）</summary>
    public string? UsageJson { get; set; }
    /// <summary>这一轮的成本（USD）</summary>
    public decimal? EstimatedCostUsd { get; set; }
    /// <summary>这一轮用户选的模型；null = 绑定上配的模型或 provider 默认</summary>
    public string? Model { get; set; }
    /// <summary>这一轮选的推理强度（运行时原生值）；null = 绑定上的 ThinkingLevel</summary>
    public string? Effort { get; set; }
    /// <summary>这一轮结束时上下文窗口里的 token 数（主对话最后一次模型调用的输入加输出）；协议不报时为 null</summary>
    public long? ContextTokens { get; set; }
    /// <summary>那次调用的模型的上下文窗口大小；CLI 没报时为 null</summary>
    public long? ContextWindow { get; set; }
    /// <summary>这次运行回答的用户消息</summary>
    public Guid? UserMessageId { get; set; }
    /// <summary>运行结束时写进线程的回复消息（没写时为 null）</summary>
    public Guid? AssistantMessageId { get; set; }
    /// <summary>失败原因为 UsageLimit 时，账号用量上限的重置时间（UTC，CLI 没报时为 null）</summary>
    public DateTime? UsageLimitResetsAt { get; set; }
    /// <summary>已产生的事件条数（最后一条事件的序号）</summary>
    public int MessageCount { get; set; }
    /// <summary>
    /// 最后一次收到 CLI 事件的时间（UTC，还没收到过时为 null）。按每 30 秒最多一次落库，最多比真正的最后一条事件早 30 秒；
    /// 等人回答、等后台任务期间不前进。
    /// </summary>
    public DateTime? LastEventAt { get; set; }
    /// <summary>
    /// 运行在等它的执行目标（排队中，或等着接回进程），而使用方说那个目标还活着、只是忙（<c>CliActivationResult.Busy</c>）时，
    /// 忙碌这一段的开始时间（UTC）；否则 null。界面据此显示「工作区忙，正在等」而不是一个不说话的转圈。
    /// </summary>
    public DateTime? TargetBusySince { get; set; }
    /// <summary>与 <see cref="TargetBusySince"/> 同时给出：使用方说的忙碌原因</summary>
    public string? TargetBusyReason { get; set; }
    /// <summary>创建时间</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 外部执行的一条持久化事件。
/// </summary>
public class CliRunMessageDto
{
    /// <summary>消息 ID</summary>
    public Guid Id { get; set; }
    /// <summary>所属 Run</summary>
    public Guid RunId { get; set; }
    /// <summary>运行内单调递增序号。断线重连按它补发</summary>
    public int Sequence { get; set; }
    /// <summary>事件类型</summary>
    public CliAgentEventType Type { get; set; }
    /// <summary>文本内容</summary>
    public string? Content { get; set; }
    /// <summary>工具名</summary>
    public string? Tool { get; set; }
    /// <summary>工具调用 ID</summary>
    public string? CallId { get; set; }
    /// <summary>这条事件发生在哪个子 agent 里：派出它的那次工具调用的 ID；主 agent 的事件为 null</summary>
    public string? ParentCallId { get; set; }
    /// <summary>工具入参 JSON</summary>
    public string? InputJson { get; set; }
    /// <summary>工具输出（超长截断）</summary>
    public string? Output { get; set; }
    /// <summary>工具输出的分块（文本与图片，图片以附件 id 引用）；不分块的协议为 null</summary>
    public List<CliContentBlock>? OutputBlocks { get; set; }
    /// <summary>状态标识</summary>
    public string? Status { get; set; }
    /// <summary>日志级别</summary>
    public string? Level { get; set; }
    /// <summary>权限请求与结局（PermissionRequest / PermissionResolved 事件）</summary>
    public CliAgentPermission? Permission { get; set; }
    /// <summary>一轮在运行中途结束（TurnCompleted 事件）：写进线程的回答与还在跑的后台任务</summary>
    public CliTurnBoundary? Turn { get; set; }
    /// <summary>一次上下文压缩（Compacted 事件）</summary>
    public CliCompaction? Compaction { get; set; }
    /// <summary>一个子 agent 的开始、进展或结局（Task 事件）</summary>
    public CliTask? Task { get; set; }
    /// <summary>线程消息队列交给这一轮的一条用户消息有了着落（UserMessage 事件）</summary>
    public CliUserMessage? UserMessage { get; set; }
    /// <summary>账号额度窗口的读数（Status 事件，Status 为 rate_limit 或 usage_limit）</summary>
    public CliRateLimitReading? RateLimit { get; set; }
    /// <summary>对话从另一个 CLI 换到这一个时的交接（Handoff 事件）</summary>
    public CliHandoff? Handoff { get; set; }
    /// <summary>产生时间</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 外部执行记录查询条件。
/// </summary>
public class CliRunQueryDto : PagedQueryDto
{
    /// <inheritdoc />
    protected override int DefaultPageSize => 20;

    /// <summary>按 Agent 过滤</summary>
    public Guid? AgentId { get; set; }
    /// <summary>按运行时过滤</summary>
    public Guid? CliRuntimeId { get; set; }
    /// <summary>按状态过滤</summary>
    public CliRunStatus? Status { get; set; }
    /// <summary>按线程过滤</summary>
    public Guid? ThreadId { get; set; }
    /// <summary>只要还没结束的运行（Queued / Dispatched / Running）；与 <see cref="Status"/> 同时给出时取两者的交集</summary>
    public bool ActiveOnly { get; set; }
    /// <summary>起始时间（含）</summary>
    public DateTime? StartTime { get; set; }
    /// <summary>结束时间（含）</summary>
    public DateTime? EndTime { get; set; }
}

/// <summary>
/// 一个可用的外部 agent provider 描述（面向管理端下拉）。
/// </summary>
public class CliProviderOptionDto
{
    /// <summary>provider 键</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>展示名</summary>
    public string DisplayName { get; set; } = string.Empty;
    /// <summary>协议族名</summary>
    public string Protocol { get; set; } = string.Empty;
    /// <summary>默认可执行文件名</summary>
    public string DefaultExecutable { get; set; } = string.Empty;
    /// <summary>启动骨架预览</summary>
    public string? LaunchHeader { get; set; }
    /// <summary>本部署是否启用</summary>
    public bool Enabled { get; set; }
    /// <summary>该协议是否已有适配器实现（描述表里存在不等于可用）</summary>
    public bool Implemented { get; set; }
}

/// <summary>
/// 一次探测的结果摘要。
/// </summary>
public class CliRuntimeProbeResultDto
{
    /// <summary>本次探测到并已注册/更新的运行时</summary>
    public List<CliRuntimeDto> Runtimes { get; set; } = [];
    /// <summary>探测过但 PATH 上没找到的 provider 键</summary>
    public List<string> NotFound { get; set; } = [];
}
