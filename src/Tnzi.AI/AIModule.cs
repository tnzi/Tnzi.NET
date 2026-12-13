namespace Tnzi.AI;

/// <summary>
/// AI 核心：调模型（提供商、<c>IAiUtility</c>、嵌入）、MCP 客户端、用量与上限、Agent 与授权、线程与消息、
/// 聊天入口与执行路由门面（内建执行或外部 CLI）。
/// <para>
/// 内建 agent 引擎在 <c>Tnzi.AI.Engine</c>（<c>AIEngineModule</c>），外部 CLI 执行在 <c>Tnzi.AI.Cli</c>；
/// 两者都建在本模块之上，本模块不依赖任何一个。可选子模块与引擎的契约在本模块定义并带回退
/// （在 <see cref="PostConfigureServicesAsync"/> 注册，子模块 Configure 期注册必胜）：没有引擎时，
/// 没有外部 CLI 绑定的 Agent 答 501。
/// </para>
/// </summary>
[DependsOn(typeof(EFCoreModule))]
[DependsOn(typeof(AspNetCoreModule))]
// ─────────────── 引擎与可选子模块的回退：对依赖审计的显式豁免 ───────────────
// 这些接口由本模块定义，并在 PostConfigureServicesAsync 里以 TryAdd 注册回退，
// 所以引擎或子模块没加载时它们照样能解析（回退答 501 并给出加载指引，或给出「没有」这个正确答案）。
// 依赖审计看不到这一点：引擎与子模块在 Configure 阶段已注册真实现，本模块 Post 阶段的
// TryAdd 见已存在即跳过，于是服务图里这些类型的注册者只剩引擎或子模块，审计据此
// 认定本模块「依赖它们却没声明」。方向恰恰相反：它们 [DependsOn] 本模块。
// 逐类型豁免而非整体豁免：本模块将来真的漏声明别的模块依赖时，仍要报出来。
// 工作流、技能、检索的契约的消费方是引擎（AIEngineModule 上有对应豁免），不是本模块。
[SuppressDependencyAudit("Engine contract with a NoOp fallback registered in PostConfigureServices; AIEngineModule depends on this module", IgnoredServiceType = typeof(IAgentRuntime))]
[SuppressDependencyAudit("Engine contract with a configuration-only fallback registered in PostConfigureServices; AIEngineModule depends on this module", IgnoredServiceType = typeof(IMcpServerCatalog))]
[SuppressDependencyAudit("Optional sub-module contract with a NoOp fallback registered in PostConfigureServices", IgnoredServiceType = typeof(ICliAgentDispatcher))]
// 绑定服务的回退刻意不实现 INoOpService：「没有绑定外部 CLI」是正确答案而非降级。
[SuppressDependencyAudit("Optional sub-module contract with a built-in-only fallback registered in PostConfigureServices", IgnoredServiceType = typeof(ICliAgentBindingService))]
public partial class AIModule : TnziApplicationModule
{
    /// <summary>
    /// AI 模块加载顺序
    /// </summary>
    public override int LoadOrder => 50;

    /// <summary>
    /// 表名前缀
    /// </summary>
    public override string? TableNamePrefix => "AI";

    public override Task PreConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // 绑定配置选项
        BindAndValidate<AIOptions, AIOptionsValidator>(context, "AI");
        // AiUtilityOptions 由核心的 CoreServicesModule 绑定（契约与默认实现已下沉到核心），
        // 此处重复绑定会让同一个验证器注册两次，故刻意不绑。
        BindAndValidate<ThreadOptions, ThreadOptionsValidator>(context, "AI:Thread");
        BindAndValidate<AiChatOptions, AiChatOptionsValidator>(context, "AI:Chat");
        BindAndValidate<BudgetOptions, BudgetOptionsValidator>(context, "AI:Budget");
        BindAndValidate<UsageLimitOptions, UsageLimitOptionsValidator>(context, "AI:UsageLimits");
        BindAndValidate<SuggestionOptions, SuggestionOptionsValidator>(context, "AI:Suggestions");
        BindAndValidate<WidgetOptions, WidgetOptionsValidator>(context, "AI:Widgets");
        BindAndValidate<ThreadSearchOptions, ThreadSearchOptionsValidator>(context, "AI:Search");

        // 从环境变量补充 API Key，并回填 Provider Name（用于 Polly pipeline 路由）
        context.Services.PostConfigure<AIOptions>(options =>
        {
            foreach (var (providerName, providerOptions) in options.Providers)
            {
                // 回填 Name - configuration dictionary key 是权威来源
                providerOptions.Name = providerName;

                if (string.IsNullOrWhiteSpace(providerOptions.ApiKey))
                {
                    var envVarName = $"AI__{providerName.ToUpperInvariant()}__APIKEY";
                    var envKey = Environment.GetEnvironmentVariable(envVarName);
                    if (!string.IsNullOrWhiteSpace(envKey))
                    {
                        providerOptions.ApiKey = envKey;
                    }
                }
            }
        });

        return Task.CompletedTask;
    }

    private static void BindAndValidate<TOptions, TValidator>(
        ServiceConfigurationContext context, string section)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        context.Services.AddTnziOptions<TOptions, TValidator>(context.Configuration, section);
    }

    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // Code-declared permissions for this module's admin surfaces - the
        // Authorization module's PermissionDbSeeder picks every registered
        // provider up on startup (no-op when Authorization is not loaded).
        context.Services.AddTransient<IPermissionDefinitionProvider, AIPermissions>();

        var services = context.Services;

        // 核心注册在 AIModule.Registration.cs（partial）；内建引擎的注册在引擎程序集的 AIEngineModule 里。
        // ⚠️ 调用顺序必须保持：TryAdd「先注册者胜」语义依赖于此顺序不变。
        ConfigureHttpClients(context, services);
        RegisterChatClientsAndProcessors(services);
        RegisterMcpClient(services);
        RegisterCoreServices(services);

        return Task.CompletedTask;
    }

    public override Task PostConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // 可选子模块 NoOp 回退注册在 PostConfigure 阶段（框架生命周期：所有模块 Configure 之后才进入
        // PostConfigure）。任何子模块/应用在 Configure 阶段的注册——无论 TryAdd 还是 Add——都先于这里的
        // TryAdd 回退，回退见「已存在」即跳过 → 结构性消灭「先注册的 NoOp 抢占子模块 TryAdd」整类
        // bug（ced3e778），子模块不需要 RemoveAll+Add 约定，用任意常规注册方式即可。
        RegisterOptionalSubmoduleFallbacks(context.Services);

        // 核心契约的回退（内建执行、MCP 服务器目录）：引擎在 Configure 阶段的注册先到，见已存在即跳过。
        RegisterCoreFallbacks(context.Services);

        // 聊天 Agent 策略的默认实现（按 AI:Chat 配置）。放在 Post 阶段：消费方在 Configure 阶段的任何注册
        // （TryAdd 或 Add）都先于它，替换它不需要任何约定；放在 Configure 阶段的话，消费方一用 TryAdd 就被这里挡掉，
        // 症状是「注册了自己的策略，聊天照旧按配置放行」。
        context.Services.TryAddScoped<IChatAgentPolicy, ConfiguredChatAgentPolicy>();
        // 客户端能声明哪些线程来源：同一个理由放在 Post 阶段
        context.Services.TryAddScoped<IThreadOriginPolicy, ConfiguredThreadOriginPolicy>();
        // 排队消息合成一轮时元数据怎么合并（权限一类的键取最严值）：同理放在 Post 阶段，应用自己的实现先注册就用它的
        context.Services.TryAddScoped<IChatQueueMetadataMerger, ConfiguredChatQueueMetadataMerger>();

        return Task.CompletedTask;
    }

    public override Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        var serviceProvider = context.ServiceProvider;
        var logger = serviceProvider.GetRequiredService<ILogger<AIModule>>();

        // 探测可选子模块的 NoOp 回退是否仍生效（信息级日志）。
        ValidateNoOpFallbacks(serviceProvider, logger);

        // 内建引擎没有加载时说一声（只依赖 AIModule 不再带上引擎）
        ReportEngineAbsence(serviceProvider, logger);

        // 交叉校验预算与成本追踪（预算开着却产不出成本 = 一道恒判通过的闸门）
        ValidateBudgetCostWiring(serviceProvider, logger);
        ValidateUsageLimitCostWiring(serviceProvider, logger);

        // 配置了需要审批的工具时，说出由谁来答（默认的自动批准处理器 = 人工闸门里没有人）
        ValidateApprovalHandlerWiring(serviceProvider, logger);

        // 内联小部件的运行页：与 show_widget 工具同开同关（工具在引擎模块里，没开时由引擎从注册表摘掉）
        var widgetOptions = serviceProvider.GetRequiredService<IOptions<WidgetOptions>>().Value;
        if (widgetOptions.Enabled)
        {
            if (context.WebApp != null)
            {
                context.WebApp.MapWidgetRunner(widgetOptions);
                logger.LogInformation("Mapped the inline widget runner at {RunnerPath}", widgetOptions.RunnerPath);
            }
            else
            {
                logger.LogWarning("AI:Widgets is enabled but no WebApplication is available; the widget runner page was not mapped");
            }
        }

        return Task.CompletedTask;
    }

    // Service registration lives in AIModule.Registration.cs (partial): the core (model calls, MCP client, usage, agents
    // and grants, threads, chat entry, dispatch facade) and the NoOp fallbacks registered in PostConfigureServicesAsync.
    // Validation/probing helpers live in AIModule.Validation.cs (partial). The built-in agent engine is AIEngineModule
    // (Tnzi.AI.Engine).
}
