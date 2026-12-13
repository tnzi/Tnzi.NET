using McpClientFactory = Tnzi.AI.Infrastructure.Mcp.McpClientFactory;

namespace Tnzi.AI;

/// <summary>
/// AIModule 的核心服务注册（partial）：调模型、MCP 客户端、用量、Agent 与授权、线程与消息、聊天入口与执行路由门面。
/// 内建 agent 引擎的注册在引擎程序集的 <c>AIEngineModule</c> 里，核心不依赖它（没有引擎时核心照样组装得起来）。
/// <para>
/// <see cref="AIModule.ConfigureServicesAsync"/> 仅作瘦编排器，按固定顺序调用下列私有方法；
/// 各方法之间的相对顺序必须保持，以维持 TryAdd「先注册者胜」语义不变。
/// </para>
/// <para>
/// NoOp 回退：<see cref="RegisterOptionalSubmoduleFallbacks"/> 由
/// <see cref="AIModule.PostConfigureServicesAsync"/> 调用（所有模块 Configure 之后）——
/// 子模块（Workflow/Skills/Rag）在 Configure 阶段的任意注册（TryAdd 或 Add）都先于回退，
/// 回退的 TryAdd 见已存在即跳过，因此真实实现永远胜出，无须 RemoveAll+Add 约定。
/// </para>
/// </summary>
public partial class AIModule
{
    // ───────────────────────── 可选子模块 NoOp 回退（PostConfigure 阶段） ─────────────────────────

    private static void RegisterOptionalSubmoduleFallbacks(IServiceCollection services)
    {
        // 可选子模块回退实现：允许不加载子模块时仍能解析核心服务
        services.TryAddScoped<IWorkflowService, NoOpWorkflowService>();
        services.TryAddScoped<ISkillLoadTracker, NoOpSkillLoadTracker>();
        // 不是回退而是完整实现（内存集合 + 线程元数据往返），无子模块依赖；TryAdd 允许应用替换。
        services.TryAddScoped<ISkillActivationTracker, SkillActivationTracker>();

        // Workflow 子接口转发 - NoOpWorkflowService 已实现 IWorkflowService
        //（继承 IWorkflowExecutionControlService + IWorkflowExecutionQueryService），
        // 但 DI 不会自动转发子接口，需显式注册以消除 GetService<T>() null-check 脆弱性
        services.TryAddScoped<IWorkflowExecutionControlService>(sp =>
            (IWorkflowExecutionControlService)sp.GetRequiredService<IWorkflowService>());
        services.TryAddScoped<IWorkflowExecutionQueryService>(sp =>
            (IWorkflowExecutionQueryService)sp.GetRequiredService<IWorkflowService>());

        // 其他 Category D NoOp 回退 - 已在核心被 GetService<T>() 消费
        services.TryAddScoped<IWorkflowExecutionMailbox, NoOpWorkflowExecutionMailbox>();

        // Category C NoOp 回退 - 接口在核心定义、实现在子模块，防止 DI 解析失败
        services.TryAddScoped<ISkillService, NoOpSkillService>();
        services.TryAddScoped<ISkillStore, NoOpSkillStore>();
        services.TryAddScoped<ISkillTemplateEngine, NoOpSkillTemplateEngine>();
        services.TryAddScoped<ISkillConstraintEnforcer, NoOpSkillConstraintEnforcer>();
        services.TryAddScoped<ISkillSearchService, NoOpSkillSearchService>();
        services.TryAddScoped<ISkillRequirementsValidator, NoOpSkillRequirementsValidator>();
        services.TryAddScoped<IVectorStore, NoOpVectorStore>();

        // RAG 文本检索回退 - 用户/子模块（Tnzi.AI.Rag）可注册真实 ITextSearchService 连接向量存储
        services.TryAddScoped<ITextSearchService, NoOpTextSearchService>();

        // 外部 CLI agent 回退（Tnzi.AI.Cli）。绑定服务的回退刻意不叫 NoOp 也不带
        // INoOpService：它在读路径上返回 null = 「全部走内建」，那是正确答案而非降级
        //（抛 501 会让未装子模块的部署连普通聊天都跑不起来）。
        services.TryAddScoped<ICliAgentDispatcher, NoOpCliAgentDispatcher>();
        services.TryAddScoped<ICliAgentBindingService, BuiltInOnlyCliAgentBindingService>();
        services.TryAddScoped<ICliRuntimeService, NoOpCliRuntimeService>();
        services.TryAddScoped<ICliThreadSessions, NoOpCliThreadSessions>();
    }

    // ───────────────────────── 核心服务注册（Configure 阶段） ─────────────────────────

    // Per-provider resilience pipelines - Polly keys its circuit state by HttpClient
    // name, so giving each provider a unique name isolates their breakers. A 429 on
    // one provider cannot open circuits on the others.
    // Thinking injection / reasoning extraction run inside the OpenAI SDK pipeline
    // (ThinkingRequestPolicy), not as DelegatingHandlers - the latter don't compose
    // with HttpClientPipelineTransport.
    //
    // ★ 超时由提供商的 TimeoutSeconds 决定，管线不另设更短的一道。标准管线默认每次尝试 10 秒、总计 30 秒：
    // 一次 20 秒的非流式补全会在第 10 秒被掐断并重试（每次都可能计费），30 秒整体失败，而配置写的是 300、
    // 核心的 IAiUtility 默认实现也按 300 生效 —— 同一份配置、加载 Tnzi.AI 前后两种结果。
    // 所以每次尝试的超时取该提供商的 TimeoutSeconds（未配 = 100 秒，与 HttpClient 默认 Timeout、OpenAI SDK 默认
    // NetworkTimeout 同值）；各 provider 创建客户端时设的 HttpClient.Timeout 也是这个值，仍是实际约束。
    internal static readonly TimeSpan DefaultProviderAttemptTimeout = TimeSpan.FromSeconds(100);

    // 回退管线服务运行期才出现的提供商（热重载新增的配置项、只存在于数据库的提供商），注册时读不到它们的
    // TimeoutSeconds，于是取允许的上限，由各自 HttpClient.Timeout（= 该提供商的 TimeoutSeconds）约束。
    internal static readonly TimeSpan FallbackAttemptTimeout = TimeSpan.FromSeconds(AIOptionsValidator.MaxProviderTimeoutSeconds);

    internal static void ConfigureAiResilience(HttpStandardResilienceOptions options, TimeSpan attemptTimeout)
    {
        const int maxRetryAttempts = 3;
        var maxRetryDelay = TimeSpan.FromSeconds(10);
        options.Retry.MaxRetryAttempts = maxRetryAttempts;
        options.Retry.Delay = TimeSpan.FromSeconds(1);
        options.Retry.MaxDelay = maxRetryDelay;

        options.AttemptTimeout.Timeout = attemptTimeout;
        // 总超时要容得下全部尝试与退避，否则它会先于每次尝试的超时把请求掐断（Polly 也要求它大于单次尝试）。
        options.TotalRequestTimeout.Timeout =
            attemptTimeout * (maxRetryAttempts + 1) + maxRetryDelay * maxRetryAttempts;

        // SamplingDuration must be >= 2 * AttemptTimeout (Polly invariant).
        options.CircuitBreaker.FailureRatio = 0.5;
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromTicks(Math.Max(TimeSpan.FromSeconds(30).Ticks, attemptTimeout.Ticks * 2));
        options.CircuitBreaker.MinimumThroughput = 5;
        options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
    }

    /// <summary>
    /// 静态配置的提供商每次尝试的超时：<c>TimeoutSeconds</c>（合法范围内）或 <see cref="DefaultProviderAttemptTimeout"/>。
    /// 取的是启动时的值；运行期调大 <c>TimeoutSeconds</c> 要重启才对管线生效。
    /// </summary>
    internal static TimeSpan ResolveProviderAttemptTimeout(IConfigurationSection providerSection)
    {
        var seconds = providerSection.GetValue<int?>("TimeoutSeconds");
        return seconds is > 0 and <= AIOptionsValidator.MaxProviderTimeoutSeconds
            ? TimeSpan.FromSeconds(seconds.Value)
            : DefaultProviderAttemptTimeout;
    }

    private static void ConfigureHttpClients(ServiceConfigurationContext context, IServiceCollection services)
    {
        services.AddHttpClient();

        foreach (var providerChild in context.Configuration.GetSection("AI:Providers").GetChildren())
        {
            var providerName = providerChild.Key;
            if (string.IsNullOrWhiteSpace(providerName)) continue;

            // Skip providers explicitly disabled in config - no point wiring up a
            // circuit for a client that will never be resolved.
            if (providerChild.GetValue("Enabled", defaultValue: true) == false) continue;

            ResilientHttpClientNames.Register(providerName);
            var attemptTimeout = ResolveProviderAttemptTimeout(providerChild);
            services.AddHttpClient(ResilientHttpClientNames.For(providerName))
                .AddStandardResilienceHandler(options => ConfigureAiResilience(options, attemptTimeout));
        }

        // Fallback client - shared pipeline for providers added dynamically at runtime
        // (not listed in AI:Providers). Same-name circuit state is shared across them;
        // static configuration is the recommended production setup.
        services.AddHttpClient(ResilientHttpClientNames.Fallback)
            .AddStandardResilienceHandler(options => ConfigureAiResilience(options, FallbackAttemptTimeout));

        // 租户自填端点 - 同一套弹性管线，外加不跟随重定向 + 不走系统代理 + 每条连接过 egress 检查
        // （见 ResilientHttpClientNames.TenantEndpoint；经代理时连接的是代理，连接期检查看不到目标）
        services.AddHttpClient(ResilientHttpClientNames.TenantEndpoint)
            .ConfigurePrimaryHttpMessageHandler(() => EgressGuardedConnector.CreateHandler())
            .AddStandardResilienceHandler(options => ConfigureAiResilience(options, FallbackAttemptTimeout));

        // OAuth 令牌请求专用 HttpClient（无重试/熔断，令牌端点自行处理错误）：MCP 客户端连需要授权的服务器时用
        services.AddHttpClient("Tnzi.AI.OAuth");
    }

    private static void RegisterChatClientsAndProcessors(IServiceCollection services)
    {
        // 注册基础设施
        services.AddSingleton<IChatClientProvider, OpenAIChatClientProvider>();
        services.AddSingleton<IChatClientProvider, AnthropicChatClientProvider>();
        services.AddSingleton<IChatClientFactory, ChatClientFactory>();

        // Multi-model provider message processors - 处理特定提供商的消息格式差异。
        // ThinkTagChatMessageProcessorBase 处理 <think> 标签（MiniMax/Kimi/GLM 共用），DeepSeek/Gemini 为预留直通。
        // ChatClientFactory 注入 IEnumerable<IChatMessageProcessor>，按 ChatMessageProcessorSelector（条目名 /
        // ProviderType / 端点主机 / 模型前缀）选出处理器，以 MessageProcessingChatClient 包在 SDK 客户端外面。
        // 2026-09-12 前这五条注册零调用方，文档承诺的 <think> 自动处理在生产路径不存在。
        services.AddSingleton<IChatMessageProcessor, DeepSeekChatMessageProcessor>();
        services.AddSingleton<IChatMessageProcessor, GeminiChatMessageProcessor>();
        services.AddSingleton<IChatMessageProcessor, MiniMaxChatMessageProcessor>();
        services.AddSingleton<IChatMessageProcessor, KimiChatMessageProcessor>();
        services.AddSingleton<IChatMessageProcessor, GlmChatMessageProcessor>();
        services.AddSingleton<IAgentExecutionContextAccessor, AgentExecutionContextAccessor>();
    }

    private static void RegisterMcpClient(IServiceCollection services)
    {
        // MCP 客户端：连接工厂与工具提供者（启用 AI:Mcp:Enabled 时生效）。IMcpToolProvider/McpClientFactory 为 Singleton（无请求级状态）。
        // 外部 CLI 经 MCP 回写通道拿到的用户专属服务器工具也走这里（IUserMcpServerSource → GetUserToolsAsync），所以它属于核心。
        // 服务器目录（IMcpServerCatalog）在 PostConfigure 阶段以「只读部署配置」的实现兜底；引擎合并数据库注册表的版本先注册即胜出。
        services.TryAddSingleton<McpOAuthClientHandler>();
        services.AddSingleton<IMcpClientFactory, McpClientFactory>();
        services.AddSingleton<IMcpToolProvider, McpToolProvider>();
        // 用户专属 MCP 服务器的断开入口；IUserMcpServerSource 由消费方注册（Singleton），不注册 = 没有用户专属服务器
        services.TryAddSingleton<IUserMcpConnections, UserMcpConnections>();

        // Data Protection - 模块内唯一注册点（幂等，内部 TryAdd，与应用注册共存）；
        // 消费方：ProviderService/ChatClientFactory（Provider ApiKey）、McpServerRegistryService/McpServerCatalog（MCP AuthToken）。
        services.AddDataProtection();

        // MCP 工具的审批与权限判定（McpToolProvider 按需包一层审批）。TryAdd：用户可注册自己的审批处理器。
        // 权限规则的持久化存储属于引擎；评估器按需取它，缺席时只按配置里的规则判定。
        services.TryAddSingleton<IToolApprovalHandler, AutoApprovalHandler>();
        services.TryAddSingleton<IToolPermissionEvaluator, ConfiguredToolPermissionEvaluator>();
        // Shell 命令分析器 - 纯字符串解析工具，审批包装与 Sandbox 子模块都消费它
        services.TryAddSingleton<IShellCommandAnalyzer, ShellCommandAnalyzer>();
    }

    private static void RegisterCoreServices(IServiceCollection services)
    {
        // 用量：成本、日志、按用户的用量上限（5 小时 / 每周，按 API 等价费用）与模型策略、预算。
        // 按自己的规则（订阅套餐、角色）给上限的消费方在自己的模块里再注册一次即可（后注册者胜）
        services.AddSingleton<ICostCalculator, CostCalculator>();
        services.AddScoped<IUsageLogService, UsageLogService>();
        services.AddScoped<IUsageAnalyticsService, UsageAnalyticsService>();
        services.AddScoped<IUsagePolicyService, UsagePolicyService>();
        services.AddScoped<IUsageLimitService, UsageLimitService>();
        services.AddScoped<IBudgetService, BudgetService>();

        // 提供商（数据库登记、凭据加密存储）与嵌入
        services.AddScoped<IProviderService, ProviderService>();
        // 设置中心模型选择器的候选（工具调用的默认提供商模型 / 聊天模型清单）
        services.AddScoped<IModelChoiceCatalogService, ModelChoiceCatalogService>();
        services.AddScoped<IEmbeddingService, EmbeddingService>();
        // 结构化输出：直接调模型；UseAgent 那条路由引擎的子类接管（引擎在后加载，后注册者胜）
        services.AddScoped<IStructuredOutputService, StructuredOutputService>();

        // Agent 与它的授权。授权服务按类别分派给已注册的 IAgentGrantKind：
        // 工具与知识库授权随内建引擎（Tnzi.AI.Engine）注册，技能授权随 Tnzi.AI.Skills 注册
        services.AddScoped<IAgentService, AgentService>();
        services.AddScoped<IAgentGrantService, AgentGrantService>();

        // 线程、消息、附件、反馈
        services.AddScoped<AgentThreadService>();
        services.AddScoped<IAgentThreadService>(sp => sp.GetRequiredService<AgentThreadService>());
        services.AddScoped<IAgentThreadInternalService>(sp => sp.GetRequiredService<AgentThreadService>());
        services.AddScoped<IMessageFeedbackService, MessageFeedbackService>();
        services.AddScoped<IAgentAttachmentService, AgentAttachmentService>();

        // 对话搜索：跨线程（标题与正文）与线程内查找；维护任务回填旧消息的搜索列并每日重建拼写词表。
        // 词表来源可以有多个（消费方为自己的消息表再注册一个 ISearchVocabularySource）
        services.TryAddScoped<IThreadSearchService, ThreadSearchService>();
        services.TryAddScoped<IThreadSearchMaintenance, ThreadSearchMaintenance>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISearchVocabularySource, ThreadMessageVocabularySource>());
        services.AddHostedService<ThreadSearchMaintenanceHostedService>();

        // 聊天入口与执行路由门面：全框架唯一的「内建 vs 外部 CLI」分支点。ChatService / AgentService
        // 注入门面而不是 IAgentRuntime，于是「这个 Agent 走哪条路」的判断只存在于一个类里。
        // 内建执行（IAgentRuntime）由引擎注册；没有引擎时 PostConfigure 阶段的回退对没有外部绑定的 Agent 答 501。
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IAgentDispatchFacade, AgentDispatchFacade>();

        // 线程的消息队列：一轮还在跑时写下的消息在服务端排队，运行结束事件推动它往前走，定时扫描补上漏掉的事件
        services.AddScoped<IChatQueueService, ChatQueueService>();
        services.AddScoped<IChatQueueDelivery, ChatQueueDelivery>();

        // 对话的回退（回到一条用户消息之前、不发送）与分叉（从一条回答处另开一个对话）：应用可以替换，或从自己的端点调用
        services.TryAddScoped<IChatThreadRewind, ChatThreadRewindService>();
        services.TryAddScoped<IChatThreadFork, ChatThreadForkService>();
        services.AddEventHandler<CliRunFinishedEvent, ChatQueueRunFinishedHandler>();
        services.AddHostedService<ChatQueueSweepHostedService>();

        // 按用户的外部运行活动流：进程内发布订阅（单个活动副本的部署前提见 ICliRunActivityFeed），由外部运行的领域事件喂入
        services.TryAddSingleton<ICliRunActivityFeed, CliRunActivityFeed>();
        services.AddEventHandler<CliRunActivityHandler>();

        // 后续建议生成服务
        services.TryAddScoped<ISuggestionService, SuggestionService>();

        // 嵌入式 AI 客户端（经路由门面，与 HTTP 聊天同一个分支点）
        services.TryAddScoped<ITnziAiClient, TnziAiClient>();

        // IAiUtility - 轻量级系统级 AI 调用。
        // ★必须显式替换而非 TryAdd：契约与一个 OpenAI 兼容的默认实现
        // （OpenAiCompatibleAiUtility）已下沉到核心，由 CoreServicesModule 在 LoadOrder 0
        // 注册，TryAdd 会被它挡掉。本实现走 IChatClientFactory，多出原生 Anthropic 协议、
        // 数据库来源的提供商、降级链与 thinking 支持，加载本模块即应升级到它。
        services.RemoveAll<IAiUtility>();
        services.AddScoped<IAiUtility, AiUtilityService>();

        // 线程标题：回退标题 + 后台 AI 标题（内建路径经 ThreadTitleMiddleware、外部 CLI 路径经门面调用）
        services.TryAddScoped<IThreadTitleService, ThreadTitleService>();
        services.AddEventHandler<ThreadTitleRequestedEvent, ThreadTitleGenerationHandler>();
        // 线程删除：消息、附件、排队消息与用量日志的线程引用在这里清；内建运行留下的记录由引擎自己的处理器清
        services.AddEventHandler<ThreadDeletedEvent, ThreadCleanupHandler>();
    }

    /// <summary>
    /// 核心契约在没有真实实现时的回退，与 <see cref="RegisterOptionalSubmoduleFallbacks"/> 同一时机（PostConfigure）：
    /// 引擎与应用在 Configure 阶段的注册都先于这里，见已存在即跳过。
    /// </summary>
    private static void RegisterCoreFallbacks(IServiceCollection services)
    {
        // 内建 agent 引擎没有加载：没有外部绑定的 Agent 一律 501，有绑定的照常走外部 CLI
        services.TryAddScoped<IAgentRuntime, NoOpAgentRuntime>();

        // MCP 服务器目录只认部署配置（AI:Mcp:Servers）；数据库注册表属于引擎
        services.TryAddSingleton<IMcpServerCatalog, ConfiguredMcpServerCatalog>();

        // 没有 Tnzi.AI.Skills 就没有技能授权：外部 CLI 取到的技能清单是空的
        services.TryAddScoped<IAgentSkillGrants, NoSkillGrants>();
    }
}
