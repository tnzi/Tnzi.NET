using System.Data.Common;
using Tnzi.AI.Engine.Tools.Sql;

namespace Tnzi.AI.Engine;

/// <summary>
/// 内建 agent 引擎：执行运行时（<see cref="IAgentRuntime"/> 的实现）、中间件管道、工具与 Guardrails、记忆与上下文、
/// 子 agent、运行记录、评测、YAML 与工作区 agent 定义，以及它们的启动期校验与工具注册。
/// </summary>
/// <remarks>
/// <para>
/// 建在 <see cref="AIModule"/>（AI 核心）之上。核心不依赖本模块：执行路由门面经 <see cref="IAgentRuntime"/> 契约调用引擎，
/// 本模块没加载时核心在 PostConfigure 阶段的回退接住（没有外部 CLI 绑定的 Agent 答 501）。授权、线程删除清理、
/// MCP 服务器目录同理，各由本模块补上自己那一份：工具与知识库授权、运行记录的清理、合并数据库注册表的服务器目录。
/// </para>
/// <para>
/// 用框架自研 agent 执行（Agent 没有绑定外部 CLI 运行时）的应用 <c>[DependsOn(typeof(AIEngineModule))]</c>；
/// Workflow、Sandbox、Rag、Skills、Channels 子模块都建在引擎之上，加载它们即带上本模块。
/// 只经外部 CLI 执行的应用不需要它，也就没有它的表（运行记录、记忆、评测、子 agent 类型等）、端点与后台任务。
/// </para>
/// </remarks>
[DependsOn(typeof(AIModule))]
// 工作流、技能、检索是建在引擎之上的可选子模块：契约与 NoOp 回退都在 AIModule（已 [DependsOn]），
// 子模块没加载时解析到回退。审计只看到「注册者是子模块」，而依赖方向是子模块 [DependsOn] 本模块。
[SuppressDependencyAudit("Contract and NoOp fallback live in AIModule; AIWorkflowModule builds on this module", IgnoredServiceType = typeof(IWorkflowService))]
[SuppressDependencyAudit("Contract and NoOp fallback live in AIModule; AISkillsModule builds on this module", IgnoredServiceType = typeof(ISkillLoadTracker))]
[SuppressDependencyAudit("Contract and NoOp fallback live in AIModule; AIRagModule builds on this module", IgnoredServiceType = typeof(ITextSearchService))]
public partial class AIEngineModule : TnziApplicationModule
{
    /// <summary>加载顺序：在 AI 核心（50）之后、建在引擎之上的子模块之前（依赖关系保证先后，这个数只在无依赖的模块之间排序）。</summary>
    public override int LoadOrder => 54;

    /// <summary>
    /// 表名前缀 - 与 AI 核心及其它 AI 子模块统一为 "AI"（表名解析按实体所在程序集匹配同程序集模块，故前缀须在本模块声明）。
    /// </summary>
    public override string? TableNamePrefix => "AI";

    public override Task PreConfigureServicesAsync(ServiceConfigurationContext context)
    {
        context.Services.AddTnziOptions<LoopDetectionOptions, LoopDetectionOptionsValidator>(context.Configuration, "AI:LoopDetection");
        context.Services.AddTnziOptions<SubAgentOptions, SubAgentOptionsValidator>(context.Configuration, "AI:SubAgent");
        context.Services.AddTnziOptions<TodoOptions, TodoOptionsValidator>(context.Configuration, "AI:Todo");
        context.Services.AddTnziOptions<SqlToolOptions, SqlToolOptionsValidator>(context.Configuration, "AI:Sql");
        context.Services.AddTnziOptions<PortAllocatorOptions, PortAllocatorOptionsValidator>(context.Configuration, "AI:PortAllocator");
        return Task.CompletedTask;
    }

    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // 引擎管理面的权限码随本模块走：不加载引擎的宿主不播种这些码
        context.Services.AddTransient<IPermissionDefinitionProvider, AIEnginePermissions>();

        // 告诉客户端引擎在：聊天端据此显示只有引擎才有的入口（个性化设置、产物视图）
        context.Services.DeclareCapability(AICapabilities.EngineV1);

        var services = context.Services;

        // ⚠️ 调用顺序必须保持：TryAdd「先注册者胜」语义依赖于此顺序不变。
        ConfigureEngineHttpClients(services);
        RegisterToolAndAgentInfrastructure(services);
        RegisterConversationMemoryAndContext(services);
        RegisterEngineServices(services);
        RegisterBuiltInToolsAndGuardrails(services);
        RegisterMiddlewarePipeline(services);
        RegisterRuntimeAndRunServices(services);
        RegisterUtilitiesWorkspaceAndEvents(services);
        RegisterSqlToolSuite(services);

        return Task.CompletedTask;
    }

    public override Task PostConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // SQL 工具套件的连接工厂回退（依赖 Post 阶段的时序，理由见该方法注释）。
        RegisterSqlConnectionFactoryFallback(context.Services);

        // 跨进程转发子 agent 流的回退：应用在 Configure 阶段注册了自己的转发器就用它的
        context.Services.TryAddScoped<IAgentStreamForwarder, NoOpAgentStreamForwarder>();
        return Task.CompletedTask;
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var serviceProvider = context.ServiceProvider;
        await InitializeEngineAsync(serviceProvider, serviceProvider.GetRequiredService<ILogger<AIEngineModule>>());
    }

    // ───────────────────────── 引擎注册助手 ─────────────────────────

    private static void AddAiMiddleware<T>(IServiceCollection services)
        where T : class, IAiMiddleware
    {
        services.AddScoped<T>();
        services.AddScoped<IAiMiddleware>(sp => sp.GetRequiredService<T>());
    }

    private static void AddAiMiddlewareSingleton<T>(IServiceCollection services,
        bool forwardAsSingleton = false)
        where T : class, IAiMiddleware
    {
        services.AddSingleton<T>();
        if (forwardAsSingleton)
            services.AddSingleton<IAiMiddleware>(sp => sp.GetRequiredService<T>());
        else
            services.AddScoped<IAiMiddleware>(sp => sp.GetRequiredService<T>());
    }

    private static void AddToolMiddleware<T>(IServiceCollection services)
        where T : class, IAiMiddleware, IToolExecutionMiddleware
    {
        services.AddScoped<T>();
        services.AddScoped<IAiMiddleware>(sp => sp.GetRequiredService<T>());
        services.AddScoped<IToolExecutionMiddleware>(sp => sp.GetRequiredService<T>());
    }

    private static void AddInputGuardrail<T>(IServiceCollection services)
        where T : class, IInputGuardrail, IGuardrailProvider
    {
        services.AddScoped<T>();
        services.AddScoped<IInputGuardrail>(sp => sp.GetRequiredService<T>());
        services.AddScoped<IGuardrailProvider>(sp => sp.GetRequiredService<T>());
    }

    private static void AddOutputGuardrail<T>(IServiceCollection services)
        where T : class, IOutputGuardrail, IGuardrailProvider
    {
        services.AddScoped<T>();
        services.AddScoped<IOutputGuardrail>(sp => sp.GetRequiredService<T>());
        services.AddScoped<IGuardrailProvider>(sp => sp.GetRequiredService<T>());
    }

    private static void AddDualGuardrail<T>(IServiceCollection services)
        where T : class, IInputGuardrail, IOutputGuardrail, IGuardrailProvider
    {
        services.AddScoped<T>();
        services.AddScoped<IInputGuardrail>(sp => sp.GetRequiredService<T>());
        services.AddScoped<IOutputGuardrail>(sp => sp.GetRequiredService<T>());
        services.AddScoped<IGuardrailProvider>(sp => sp.GetRequiredService<T>());
    }

    private static void AddProviderOnlyGuardrail<T>(IServiceCollection services)
        where T : class, IGuardrailProvider
    {
        services.AddScoped<T>();
        services.AddScoped<IGuardrailProvider>(sp => sp.GetRequiredService<T>());
    }

    // ───────────────────────── 引擎服务注册（Configure 阶段） ─────────────────────────

    private static void ConfigureEngineHttpClients(IServiceCollection services)
    {
        // A2A 客户端 - 禁用自动重定向以防止 SSRF 通过 302 Location 绕过 EgressGuard；HttpA2AClient 发请求前的那次检查
        // 与连接之间还会再解析一次 DNS（先答公网、再答内网的域名就能穿过去），所以连接本身也要过同一套检查。
        // 同样不走系统代理：经代理时连接的是代理，连接期检查看不到目标，只能经代理出网的部署里 A2A 调用连不出去
        services.AddHttpClient(HttpA2AClient.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => EgressGuardedConnector.CreateHandler());

        // DuckDuckGo 搜索专用 HttpClient（浏览器 UA，30 秒超时）
        services.AddHttpClient(DuckDuckGoSearchProvider.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; TnziAgent/1.0)");
        });
    }

    private static void RegisterToolAndAgentInfrastructure(IServiceCollection services)
    {
        // Scoped: AgentFactory/ToolResolver/OptionsBuilder must be Scoped so that
        // ToolAdapter captures the request-scoped IServiceProvider, enabling resolution of
        // Scoped tool providers (CommonTools, CandidateTools, etc.) without relying on
        // AsyncLocal propagation through async-iterator yield boundaries.
        services.AddScoped<IToolResolver, ToolResolver>();
        services.AddScoped<AgentExecutorOptionsBuilder>();
        services.AddScoped<IAgentFactory, AgentFactory>();

        // 工具基础设施（TryAdd: 允许 Agent 模块提前注册）
        services.TryAddSingleton<IToolScanner, ToolScanner>();
        services.TryAddSingleton<IToolRegistry, ToolRegistry>();

        // MCP 服务器目录：合并部署配置（AI:Mcp:Servers）与数据库注册表（McpServerRegistration）为有效服务器列表，
        // 取代核心只认部署配置的回退（那个回退在 PostConfigure 阶段 TryAdd，见这里已注册即跳过）。
        services.AddSingleton<IMcpServerCatalog, McpServerCatalog>();
        services.TryAddSingleton<IMcpResourceProvider, McpResourceProvider>();
        services.TryAddSingleton<IMcpPromptProvider, McpPromptProvider>();

        // MCP Client 管理面：外部 MCP Server 注册表 CRUD（运行时凭证经 IMcpServerCatalog 消费）
        services.AddScoped<IMcpServerRegistryService, McpServerRegistryService>();

        // Token 估算器（TryAdd：允许用户注册 tiktoken 等精确实现）
        services.TryAddSingleton<ITokenEstimator, HeuristicTokenEstimator>();

        // Web 搜索提供者（DuckDuckGo 默认实现，TryAdd: 用户可替换为商业 API）
        services.TryAddSingleton<IWebSearchProvider, DuckDuckGoSearchProvider>();

        // 注册 Agent 解析器与工具权限解析器（主路径与 Handoff/Router/AgentAsTools 子 agent 共用同一道门）
        services.AddScoped<IUserToolPermissionResolver, UserToolPermissionResolver>();
        services.AddScoped<IAgentResolver, AgentResolver>();
    }

    private static void RegisterConversationMemoryAndContext(IServiceCollection services)
    {
        // 注册记忆存储（使用 TryAdd，允许应用模块替换）。
        // 对话历史不在这里：HistoryMiddleware 经 IAgentThreadInternalService 持久化，不可替换
        // （此前的 IConversationStore / DatabaseConversationStore 零调用方，2026-09-12 删除）。
        services.TryAddScoped<IMemoryStore, DatabaseMemoryStore>();
        services.TryAddScoped<IMemoryConsolidator, LlmMemoryConsolidator>();
        services.TryAddScoped<IMemorySideQuery, MemorySideQuery>();

        // 注册实体记忆存储和 LLM 实体抽取器
        services.TryAddScoped<IEntityMemoryStore, DatabaseEntityMemoryStore>();
        services.AddScoped<LlmEntityExtractor>();

        // 注册上下文提供器贡献者（DI 驱动，取代 AgentExecutorOptionsBuilder 中硬编码 new）
        services.AddScoped<IContextProviderContributor, Infrastructure.ContextProviders.Contributors.TextSearchContributor>();
        services.AddScoped<IContextProviderContributor, Infrastructure.ContextProviders.Contributors.ChatHistoryMemoryContributor>();
        services.AddScoped<IContextProviderContributor, Infrastructure.ContextProviders.Contributors.MemoryContributor>();
        services.AddScoped<IContextProviderContributor, Infrastructure.ContextProviders.Contributors.EntityMemoryContributor>();
        services.AddScoped<IContextProviderContributor, Infrastructure.ContextProviders.Contributors.SkillContributor>();

        // 注册 Prompt 模板引擎（TryAdd：允许用户注册自定义模板引擎）
        services.TryAddScoped<IPromptTemplateEngine, SimplePromptTemplateEngine>();
    }

    private static void RegisterEngineServices(IServiceCollection services)
    {
        services.AddScoped<IAgentMemoryService, AgentMemoryService>();
        services.AddScoped<IAgentVersionRouter, AgentVersionRouter>();
        // 结构化输出的 UseAgent 那条路经 IAgentFactory 起一个临时 agent：取代核心只会直接调模型的实现
        services.AddScoped<IStructuredOutputService, AgentStructuredOutputService>();

        // 注册工具权限规则持久化存储（Scoped：需要 IRepository）。核心的权限评估器按需取它，缺席时只按配置判定
        services.AddScoped<IToolPermissionRuleStore, DatabaseToolPermissionRuleStore>();
        services.AddScoped<IToolPermissionRuleService, ToolPermissionRuleService>();
        services.AddScoped<ISubAgentTypeService, SubAgentTypeService>();
    }

    private static void RegisterBuiltInToolsAndGuardrails(IServiceCollection services)
    {
        // [RequiresSkill] 兜底中间件 - 工具调用前检查 Skill 是否已加载
        services.AddScoped<IToolExecutionMiddleware, RequiresSkillToolMiddleware>();

        // 注册内置工具（默认提供，运行时根据配置决定是否使用）
        services.TryAddScoped<DateTimeTools>();
        services.TryAddScoped<TextTools>();
        services.TryAddScoped<WebSearchTools>();
        services.TryAddScoped<MemoryTools>();

        // A2A 工具（调用远程 Agent）
        services.TryAddScoped<A2ATools>();

        // 注册 OpenAPI 工具生成器（运行时通过 OpenApiToolsOptions.Enabled 控制是否生效）
        services.AddSingleton<OpenApiToolGenerator>();

        // 注册 Guardrails（运行时通过 GuardrailsOptions.Enabled 控制是否生效）
        services.AddScoped<GuardrailRunner>();

        // 输入 guardrails（同时注册为 IGuardrailProvider）
        AddInputGuardrail<MaxLengthGuardrail>(services);
        AddInputGuardrail<PromptInjectionGuardrail>(services);
        AddInputGuardrail<PiiDetectionGuardrail>(services);

        // 输出 guardrails（同时注册为 IGuardrailProvider）
        AddOutputGuardrail<ContentFilterGuardrail>(services);

        // LLM-as-Judge guardrail（同时作为输入、输出和统一 guardrail provider）
        AddDualGuardrail<LlmJudgeGuardrail>(services);

        // 工具白名单/黑名单 guardrail provider
        AddProviderOnlyGuardrail<AllowlistGuardrailProvider>(services);
    }

    private static void RegisterMiddlewarePipeline(IServiceCollection services)
    {
        // 注册中间件管道组件（手动注册，框架程序集不使用自动注册）
        // 每个中间件同时注册具体类型和 IAiMiddleware 接口转发，支持用户通过接口扩展
        AddAiMiddlewareSingleton<RetryMiddleware>(services, forwardAsSingleton: true);
        AddAiMiddleware<ThinkingMiddleware>(services);
        AddAiMiddleware<PromptCachingMiddleware>(services);
        AddAiMiddleware<QuotaMiddleware>(services);
        AddAiMiddleware<InputGuardrailMiddleware>(services);
        // 线程解析（40）先于 Sandbox 子模块的 ThreadData（50）/ Sandbox（55）：新会话首轮也要有沙箱
        AddAiMiddleware<ThreadResolutionMiddleware>(services);
        // 标题（260）：输入守卫与用量上限之后、历史之前 —— 第一条消息一被接受就起名，不等回复
        AddAiMiddleware<ThreadTitleMiddleware>(services);
        AddAiMiddleware<HistoryMiddleware>(services);

        // Scoped because the constructor consumes Scoped IContextProviderContributor instances
        // (e.g. MemoryContextProvider depends on Scoped repositories). Cost of per-request
        // construction is amortised by caching the contributor array internally.
        services.TryAddScoped<CompositeContextProviderFactory>();
        AddAiMiddleware<ContextInjectionMiddleware>(services);
        AddAiMiddleware<UsageLoggingMiddleware>(services);
        AddAiMiddleware<OutputGuardrailMiddleware>(services);

        AddToolMiddleware<ToolGuardrailMiddleware>(services);
        AddAiMiddlewareSingleton<LoopDetectionMiddleware>(services);
        AddToolMiddleware<ToolErrorRecoveryMiddleware>(services);


        AddAiMiddleware<SummarizationMiddleware>(services);
        AddAiMiddleware<FileUploadMiddleware>(services);
        AddAiMiddleware<TodoMiddleware>(services);
        AddAiMiddleware<ClarificationMiddleware>(services);
    }

    private static void RegisterRuntimeAndRunServices(IServiceCollection services)
    {
        // 注册 Runtime（统一 AI 执行入口 + Run/Trace 持久化）
        services.AddScoped<IRunStore, RunStore>();
        services.AddScoped<ITraceStore, TraceStore>();
        services.AddScoped<IRunTracker, RunTracker>();
        services.AddScoped<IEventPublisher>(sp => new EventPublisher(
            sp.GetService<IEventBus>(),
            sp.GetRequiredService<ILogger<EventPublisher>>()));
        services.AddScoped<IWorkflowDelegator, WorkflowDelegator>();
        services.AddScoped<IAgentRuntime, AgentRuntime>();

        // Sub-agent cancellation registry - Singleton so the background Task.Run closure
        // and the cancel signal path both see the same in-process registry.
        services.AddSingleton<ISubAgentRunCancellationRegistry, SubAgentRunCancellationRegistry>();

        // 运行心跳 + 孤儿运行回收：执行运行的进程没了（重新部署、崩溃）时，行不会永远停在 Running、
        // 一直占着 spawn 的并发上限
        services.AddSingleton<IAgentRunHeartbeat, AgentRunHeartbeat>();
        services.AddScoped<AgentRunRecoveryService>();
        services.AddHostedService<AgentRunRecoveryHostedService>();

        // 注册 Run 管理服务（查询、取消、审批、重试、反馈）
        services.AddScoped<ISubAgentExecutionService, SubAgentExecutionService>();
        services.AddScoped<IAgentRunService, AgentRunService>();
        services.AddScoped<IAgentTraceService, AgentTraceService>();
        services.AddScoped<IAgentRunSignalDispatcher, AgentRunSignalDispatcher>();
        services.AddScoped<IAgentRuntimeControlService, AgentRuntimeControlService>();

        // 工具与知识库授权（核心的授权服务按类别分派给它们；技能授权随 Tnzi.AI.Skills）
        services.AddScoped<IAgentGrantKind, AgentToolGrantKind>();
        services.AddScoped<IAgentGrantKind, AgentKnowledgeGrantKind>();

        // 注册 Agent 验证服务（配置有效性检查）
        services.AddScoped<IAgentValidationService, AgentValidationService>();
        services.AddScoped<IEvaluationService, EvaluationService>();
        services.AddScoped<IEvaluationMetricsService, EvaluationMetricsService>();

        // 注册 UserProfile 和 AgentArtifact 服务
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IAgentArtifactService, AgentArtifactService>();
        services.AddScoped<IAgentTaskService, AgentTaskService>();

        // Phase 3: AI 工具（Clarification / Todo / Artifact）
        services.TryAddScoped<ClarificationTools>();
        services.TryAddScoped<TodoTools>();
        services.TryAddScoped<ArtifactTools>();
        services.TryAddScoped<AgentRunControlTools>();
        services.TryAddScoped<WidgetTools>();
    }

    private static void RegisterUtilitiesWorkspaceAndEvents(IServiceCollection services)
    {
        // Workspace agent provider (file-based AGENT.md discovery)
        services.AddSingleton<IWorkspaceAgentProvider, WorkspaceAgentProvider>();
        // Admin-facing read-only listing of workspace agents/personas
        services.AddScoped<IWorkspaceAgentAdminService, WorkspaceAgentAdminService>();

        // YAML Agent 定义文件加载与数据库同步
        services.AddSingleton<IAgentDefinitionProvider, YamlAgentDefinitionProvider>();
        services.AddHostedService<AgentDefinitionSyncService>();

        // 线程删除：内建运行留下的运行、节点、追踪、任务与产物（消息、附件等由核心的处理器清）
        services.AddEventHandler<ThreadDeletedEvent, AgentRunThreadCleanupHandler>();

        // 配置变更检测器
        services.TryAddSingleton<IConfigChangeDetector, FileConfigChangeDetector>();

        // 注册 A2A 客户端（TryAdd：允许用户注册自定义实现）
        services.TryAddScoped<IA2AClient, HttpA2AClient>();

        // 注册 Agent 评估器（TryAdd：允许用户注册自定义实现）
        services.TryAddScoped<IAgentEvaluator, DefaultAgentEvaluator>();

        // Phase 6: 子 Agent 注册表（全局单例，3 内置类型 + 运行时扩展）
        services.AddSingleton<ISubAgentRegistry, SubAgentRegistry>();
        // 数据库里的子 Agent 类型在迁移之后读进注册表；读不到时后台重试（不再在模块初始化里读一次了事）
        services.AddTransient<IPostMigrationStartupTask, SubAgentTypeLoadStartupTask>();

        // Phase 6: HTML 可读性提取（SmartReader + 标签剥离降级）
        services.AddSingleton<IReadabilityExtractor, SmartReaderExtractor>();

        // Phase 6: 端口分配器（线程安全，socket 绑定验证）
        // Options 绑定在 PreConfigureServicesAsync 统一完成（框架约定），此处只注册服务。
        services.AddSingleton<IPortAllocator, PortAllocator>();
    }

    private static void RegisterSqlToolSuite(IServiceCollection services)
    {
        // SQL tool suite - manual registration per framework rule #1.
        // Permission check defaults to DenyAll (fail-secure); applications opt into a permissive
        // implementation by replacing this registration with FrameworkPermissionSqlCheck or
        // their own IReadOnlySqlPermissionCheck.
        //
        // The DbConnection factory is the application's part of the contract, but it is NOT
        // required for the container to be valid: RegisterSqlConnectionFactoryFallback (called
        // from PostConfigureServicesAsync) TryAdds a fallback that throws an actionable
        // ConfigurationException on first use. Without that fallback these two Scoped
        // registrations make every application that merely loads Tnzi.AI fail ValidateOnBuild -
        // and the cheapest way out of that failure is to disable scope validation host-wide.
        // See UnconfiguredSqlConnectionFactory for the full reasoning.
        services.AddSingleton<ISqlValidator, RestrictiveSqlValidator>();
        services.AddSingleton<ISqlColumnInferrer, HeuristicSqlColumnInferrer>();
        services.AddSingleton<ISqlSchemaProvider, TSqlSchemaProvider>();
        services.AddSingleton<ISqlSchemaProvider, PostgreSqlSchemaProvider>();
        services.AddSingleton<ISqlSchemaProvider, MySqlSchemaProvider>();
        services.AddSingleton<ISqlSchemaProvider, SqliteSchemaProvider>();
        services.AddScoped<IReadOnlySqlExecutor, ReadOnlySqlExecutor>();
        services.AddScoped<ISchemaInspector, SchemaInspector>();
        services.TryAddScoped<IReadOnlySqlPermissionCheck, DenyAllSqlPermissionCheck>();
    }

    // ───────────────────────── 引擎的应用初始化 ─────────────────────────

    /// <summary>引擎自己的启动期校验与工具注册（核心那部分由 <see cref="AIModule"/> 先做完）。</summary>
    private static async Task InitializeEngineAsync(IServiceProvider serviceProvider, ILogger logger)
    {
        // 上下文提供器（文本检索、对话记忆、技能注入）的接线：启用了却仍是回退时报错或告警
        ValidateContextProviderWiring(serviceProvider, logger);

        // 校验引擎运行时配置（启用了需要 LLM Provider 的功能时必须存在已启用的 Provider）
        ValidateProviderRuntimeConfiguration(serviceProvider, logger);

        // 扫描并注册工具（在应用初始化阶段执行一次）
        var toolRegistry = serviceProvider.GetRequiredService<IToolRegistry>();
        var toolScanner = serviceProvider.GetRequiredService<IToolScanner>();

        // 扫描自身程序集（共享助手 AIToolRegistration - 与子模块同一条扫描-注册-容错路径）
        var assembly = Assembly.GetExecutingAssembly();
        AIToolRegistration.ScanAndRegisterAITools(toolRegistry, toolScanner, assembly, logger);

        // 扫描应用程序集（排除框架程序集和系统程序集）
        var appAssemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic
                && a.FullName != null
                && !a.FullName.StartsWith("System.", StringComparison.Ordinal)
                && !a.FullName.StartsWith("Microsoft.", StringComparison.Ordinal)
                && !IsFrameworkCoreAssembly(a)
                && a != assembly);

        foreach (var appAssembly in appAssemblies)
        {
            AIToolRegistration.ScanAndRegisterAITools(toolRegistry, toolScanner, appAssembly, logger);
        }

        // 校验 [RequiresSkill] 引用的 slug 是否存在
        await ValidateRequiresSkillReferencesAsync(toolRegistry, serviceProvider, logger);

        // Auto-disable framework built-in tools when an application assembly registers the same tool group.
        // This prevents duplicate tools when an app ships its own MemoryTools (or similar) in the "memory" group.
        var frameworkBuiltInTypes = new[] { typeof(DateTimeTools), typeof(TextTools), typeof(WebSearchTools), typeof(MemoryTools) };
        foreach (var builtInType in frameworkBuiltInTypes)
        {
            var builtInGroupAttr = builtInType.GetCustomAttribute<AIToolGroupAttribute>();
            if (builtInGroupAttr == null) continue;

            var groupName = builtInGroupAttr.GroupName;
            var toolsInGroup = toolRegistry.GetToolsByGroup(groupName);

            // Check if any tool in this group comes from a non-framework provider type
            var hasAppProvider = toolsInGroup.Any(t =>
                t.ProviderType != builtInType
                && !IsFrameworkCoreAssembly(t.ProviderType.Assembly));

            if (hasAppProvider)
            {
                toolRegistry.UnregisterByProviderType(builtInType);
                logger.LogInformation(
                    "Auto-disabled built-in {ToolType} because application registered a provider in the same tool group '{Group}'",
                    builtInType.Name, groupName);
            }
        }

        // 根据 BuiltInToolsOptions 按 ProviderType 精确移除已禁用的内置工具
        // 使用 UnregisterByProviderType 而非 UnregisterGroup，避免误删用户注册的同名工具组
        var aiOptions = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value;
        var builtInOptions = aiOptions.BuiltInTools;
        if (!builtInOptions.Enabled)
        {
            toolRegistry.UnregisterByProviderType(typeof(DateTimeTools));
            toolRegistry.UnregisterByProviderType(typeof(TextTools));
            toolRegistry.UnregisterByProviderType(typeof(WebSearchTools));
            toolRegistry.UnregisterByProviderType(typeof(MemoryTools));
        }
        else
        {
            if (!builtInOptions.EnableDateTime) toolRegistry.UnregisterByProviderType(typeof(DateTimeTools));
            if (!builtInOptions.EnableText) toolRegistry.UnregisterByProviderType(typeof(TextTools));
            if (!builtInOptions.EnableWebSearch) toolRegistry.UnregisterByProviderType(typeof(WebSearchTools));
            if (!builtInOptions.EnableMemory) toolRegistry.UnregisterByProviderType(typeof(MemoryTools));
        }

        // 内联小部件：工具与运行页同开同关。没开时把 show_widget 从注册表摘掉，
        // 免得授予了 widget 组的 agent 画出一个客户端无处可装的小部件（运行页由核心按同一开关映射）。
        var widgetOptions = serviceProvider.GetRequiredService<IOptions<WidgetOptions>>().Value;
        if (!widgetOptions.Enabled)
        {
            toolRegistry.UnregisterByProviderType(typeof(WidgetTools));
        }

        // 数据库里的子 Agent 类型由 SubAgentTypeLoadStartupTask 在迁移之后读入（失败时后台重试）。

        // Memory 工具依赖 ContextProviders 的记忆召回能力：召回关着时整个 "memory" 组不交给模型。
        // 判定在 ToolResolver 每次解析时按当前配置做（Memory.Enabled 是运行时设置），这里不从注册表删组。
        var contextProviders = aiOptions.ContextProviders;
        if (!contextProviders.Enabled || !contextProviders.Memory.Enabled)
        {
            logger.LogInformation(
                "Memory tools are withheld from agents while recall is off: ContextProviders.Enabled={ContextEnabled}, Memory.Enabled={MemoryEnabled}. " +
                "Enable both to allow AI to save and recall memories",
                contextProviders.Enabled, contextProviders.Memory.Enabled);
        }
    }

    // ───────────────────────── 引擎回退（PostConfigure 阶段） ─────────────────────────

    /// <summary>
    /// 为 SQL 工具套件补一个「解析得出来、一调用就报错」的连接工厂回退。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>必须在 PostConfigure 阶段注册，不能挪到 Configure。</b>本模块 LoadOrder=50，业务模块在其后；
    /// 若在 Configure 阶段 <c>TryAdd</c>，本回退会<b>先</b>落地，之后应用模块同样用 <c>TryAdd</c> 注册
    /// 真实工厂时会看到「已存在」而被静默跳过——应用明明接了数据库，跑起来却撞上本回退的异常。
    /// 放在 PostConfigure（框架保证晚于所有模块的 Configure）则相反：应用的注册先到，这里见到即跳过。
    /// 应用在 <c>Program.cs</c> 里更晚注册的情形也安全——同类型后注册者胜出。
    /// </para>
    /// <para>
    /// 刻意<b>不</b>并入 AI 核心的 <c>RegisterOptionalSubmoduleFallbacks</c>：那批回退的语义是
    /// 「可选<b>子模块</b>没加载」，本条的语义是「<b>应用</b>没接入自己的数据库连接」，
    /// 两者的排查方向完全不同，混在一起会让诊断日志把人指向错误的方向。
    /// </para>
    /// </remarks>
    private static void RegisterSqlConnectionFactoryFallback(IServiceCollection services)
    {
        services.TryAddScoped<Func<string?, DbConnection>>(
            _ => UnconfiguredSqlConnectionFactory.Create);
    }
}
