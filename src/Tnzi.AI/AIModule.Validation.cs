using Tnzi.Capabilities;

namespace Tnzi.AI;

/// <summary>
/// AIModule 的启动期校验与探测（partial）：可选子模块的 NoOp 回退探测（信息级日志）、预算 / 用量上限的成本接线、
/// 工具审批处理器接线。全部由 <see cref="AIModule.OnApplicationInitializationAsync"/> 调用；内建引擎的校验在引擎模块里。
/// </summary>
public partial class AIModule
{
    private static void ValidateNoOpFallbacks(IServiceProvider serviceProvider, ILogger logger)
    {
        // 统一探测所有可选子模块的 NoOp 回退实现（仅信息级日志，不抛出）。
        // 每项对应 RegisterOptionalSubmoduleFallbacks 中的一个 TryAdd NoOp 注册；
        // 加载相应子模块后会被真实实现覆盖。新增 NoOp 回退时必须在此追加一行。
        // 内建执行的回退（NoOpAgentRuntime）不在此列：探测要解析出实例，而真实的 AgentRuntime 依赖整条中间件管道，
        // 不该为一条日志在启动时构造它。引擎在不在由 ReportEngineAbsence 按引擎声明的服务器能力判断。
        // 注意：ITextSearchService 的 NoOp 回退是有条件的硬错误（见 ValidateContextProviderWiring），不在此列。
        foreach (var (serviceType, message) in NoOpFallbackProbes)
        {
            using var scope = serviceProvider.CreateScope();
            if (scope.ServiceProvider.GetService(serviceType) is INoOpService)
            {
                logger.LogInformation("{Message}", message);
            }
        }

        logger.LogDebug("AI NoOp fallback probing complete.");
    }

    /// <summary>
    /// 内建 agent 引擎没有加载时说一声（信息级）：没有外部 CLI 绑定的 Agent 一跑就答 501（<c>AI_ENGINE_NOT_LOADED</c>）。
    /// </summary>
    /// <remarks>
    /// 判据是 <see cref="AICapabilities.EngineV1"/>：<c>AIEngineModule</c> 在 ConfigureServices 阶段声明它，前端也按它决定显示什么，
    /// 读它不必解析内建运行时（真实的运行时依赖整条中间件管道）。只用外部 CLI 的应用不加载引擎是正常配置，
    /// 所以是信息而非警告；它存在的理由是「只依赖 AIModule 就有引擎」不再成立，漏加 <c>AIEngineModule</c> 的应用
    /// 在这里第一次看到，而不是等到运行 Agent 或在迁移里看见删表。
    /// </remarks>
    private static void ReportEngineAbsence(IServiceProvider serviceProvider, ILogger logger)
    {
        var catalog = serviceProvider.GetService<ICapabilityCatalog>();
        if (catalog is null || catalog.IsDeclared(AICapabilities.EngineV1))
        {
            return;
        }

        logger.LogInformation(
            "The built-in agent engine (AIEngineModule, package Tnzi.AI.Engine) is not loaded; agents without an external CLI binding will answer 501 (AI_ENGINE_NOT_LOADED). Add [DependsOn(typeof(AIEngineModule))] if the framework should execute agents itself.");
    }

    /// <summary>
    /// 可选子模块 NoOp 回退探测表 - 覆盖 <see cref="INoOpService"/> 的全部回退注册。
    /// </summary>
    /// <remarks>
    /// 不包含 <c>ITextSearchService</c>：当 TextSearch/ChatHistoryMemory 启用却仍是 NoOp 时，
    /// 它是一个有条件的硬错误（抛出），而非信息级降级。
    /// </remarks>
    private static readonly (Type ServiceType, string Message)[] NoOpFallbackProbes =
    [
        (typeof(IWorkflowService),
            "IWorkflowService is a no-op fallback; workflow APIs will return 501 until Tnzi.AI.Workflow module is loaded."),
        (typeof(IWorkflowExecutionControlService),
            "IWorkflowExecutionControlService is a no-op fallback; workflow run control will be unavailable until Tnzi.AI.Workflow module is loaded."),
        (typeof(IWorkflowExecutionQueryService),
            "IWorkflowExecutionQueryService is a no-op fallback; workflow run queries will be unavailable until Tnzi.AI.Workflow module is loaded."),
        (typeof(IWorkflowExecutionMailbox),
            "IWorkflowExecutionMailbox is a no-op fallback; workflow signal dispatch will be unavailable until Tnzi.AI.Workflow module is loaded."),
        (typeof(IVectorStore),
            "IVectorStore is a no-op fallback; vector search will return empty results until Tnzi.AI.Rag module is loaded."),
        (typeof(ISkillLoadTracker),
            "ISkillLoadTracker is a no-op fallback; skill load tracking will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillService),
            "ISkillService is a no-op fallback; skill management APIs will return 501 until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillStore),
            "ISkillStore is a no-op fallback; skill storage will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillTemplateEngine),
            "ISkillTemplateEngine is a no-op fallback; skill template rendering will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillConstraintEnforcer),
            "ISkillConstraintEnforcer is a no-op fallback; skill constraint enforcement will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillSearchService),
            "ISkillSearchService is a no-op fallback; skill search will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ISkillRequirementsValidator),
            "ISkillRequirementsValidator is a no-op fallback; skill requirements validation will be unavailable until Tnzi.AI.Skills module is loaded."),
        (typeof(ICliAgentDispatcher),
            "ICliAgentDispatcher is a no-op fallback; external CLI agent execution will return 501 until Tnzi.AI.Cli module is loaded."),
        (typeof(ICliRuntimeService),
            "ICliRuntimeService is a no-op fallback; external CLI runtime registration will return 501 until Tnzi.AI.Cli module is loaded."),
        // ICliAgentBindingService 不在此列：它的回退（BuiltInOnlyCliAgentBindingService）
        // 刻意不实现 INoOpService —— 读路径返回 null 表示「全部走内建」，那是正常状态而非降级。
    ];

    /// <summary>
    /// 交叉校验预算与成本追踪：预算开着而配置里根本产不出成本时告警。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>AI:Budget:Enabled</c> 与 <c>AI:CostTracking:Enabled</c> 是同组的两个热设置，而费率
    /// （<c>ModelCosts</c> / <c>DefaultCostRate</c>）不是热设置。只开预算不开成本追踪、
    /// 或开了成本追踪却一条费率都没配，<c>ICostCalculator</c> 恒返回 null，
    /// <c>EstimatedCostUsd</c> 恒为 null，预算聚合恒为 0，闸门恒判「未超限」——
    /// 而界面显示「已启用、用量 0%」，没有任何症状。
    /// </para>
    /// <para>
    /// 只告警不抛出：成本也可以由宿主经
    /// <c>IUsageLogService.LogUsageAsync(..., estimatedCostUsd, ...)</c> 直接写入，
    /// 那种部署里成本追踪关着预算照样是准的，拒绝启动会误伤它们。
    /// 运行期的兜底判据取自数据而不是配置，见 <c>BudgetService</c> 的 Indeterminate 状态。
    /// </para>
    /// </remarks>
    private static void ValidateBudgetCostWiring(IServiceProvider serviceProvider, ILogger logger)
    {
        var options = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value;
        if (!options.Budget.Enabled)
        {
            return;
        }

        var costTracking = options.CostTracking;
        if (!costTracking.Enabled)
        {
            logger.LogWarning(
                "AI:Budget:Enabled is true but AI:CostTracking:Enabled is false. No cost will be calculated for usage, " +
                "so the budget will aggregate to $0 and never trigger unless the host supplies estimatedCostUsd when logging usage.");
            return;
        }

        if (costTracking.ModelCosts.Count == 0 && costTracking.DefaultCostRate == null)
        {
            logger.LogWarning(
                "AI:Budget:Enabled and AI:CostTracking:Enabled are both true, but no cost rate is configured. " +
                "Configure AI:CostTracking:ModelCosts or AI:CostTracking:DefaultCostRate, " +
                "otherwise every usage entry is costed as null and the budget will never trigger.");
        }
    }

    /// <summary>
    /// 配了按金额的用量上限、内建路径却算不出成本时说一声：那些轮次记 0，上限对它们拦不住任何东西。
    /// </summary>
    /// <remarks>
    /// 只看配置文件这一层；管理端设在库里的上限启动时不读库（运行期每一轮算不出成本时 <c>QuotaMiddleware</c> 自己记 Warning）。
    /// 外部 CLI 运行用 CLI 自报的成本，不受这一条影响。
    /// </remarks>
    private static void ValidateUsageLimitCostWiring(IServiceProvider serviceProvider, ILogger logger)
    {
        var limits = serviceProvider.GetRequiredService<IOptions<UsageLimitOptions>>().Value;
        if (limits.SessionLimitUsd is null && limits.WeeklyLimitUsd is null)
        {
            return;
        }

        var costTracking = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value.CostTracking;
        if (!costTracking.Enabled || (costTracking.ModelCosts.Count == 0 && costTracking.DefaultCostRate == null))
        {
            logger.LogWarning(
                "AI:UsageLimits sets a spending limit, but AI:CostTracking has no enabled cost rates. Turns on built-in agents " +
                "are costed at $0 and never count toward the limit; turns on external CLI runtimes use the cost the CLI reports.");
        }
    }

    /// <summary>
    /// 配置里有需要审批的工具时，说出这些审批由谁来答。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 默认注册的 <see cref="AutoApprovalHandler"/> 对每一个 Ask 决策直接批准：管理员设的 AlwaysRequire、写的 Ask 规则
    /// 不会问任何人，调用照常执行，只留一条外观正常的 <c>ApprovalRequestedEvent</c>。默认值不在这里改：
    /// MCP 服务器的 <c>ApprovalMode</c> 默认就是 AlwaysRequire，库里注册的服务器没有这个字段可配，
    /// 失败关闭会让每个 MCP 工具开箱即被拒绝。所以这里只告警，让「人工闸门其实没有人」这件事出现在启动日志里。
    /// </para>
    /// <para>
    /// 只看得见配置来源（<c>AI:ToolApproval</c>、<c>AI:Permissions</c> 的规则、<c>AI:Mcp:Servers</c>）；
    /// 库里持久化的规则与运行期注册的 MCP 服务器启动时不读库，同样被自动批准。
    /// </para>
    /// </remarks>
    internal static void ValidateApprovalHandlerWiring(IServiceProvider serviceProvider, ILogger logger)
    {
        var handler = serviceProvider.GetService<IToolApprovalHandler>();
        if (handler is not null and not AutoApprovalHandler)
        {
            return;
        }

        var options = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value;
        var sources = new List<string>();

        if (options.ToolApproval.Enabled && options.ToolApproval.Mode != ToolApprovalMode.NeverRequire)
        {
            sources.Add($"AI:ToolApproval (Mode={options.ToolApproval.Mode})");
        }

        var permissions = options.Permissions;
        if (permissions.Enabled
            && permissions.SystemRules.Concat(permissions.ProjectRules).Concat(permissions.UserRules).Concat(permissions.SessionRules)
                .Any(rule => rule.Behavior == PermissionBehavior.Ask))
        {
            sources.Add("AI:Permissions (Ask rules)");
        }

        if (options.Mcp.Enabled)
        {
            var servers = options.Mcp.Servers
                .Where(server => server.ApprovalMode != McpApprovalMode.NeverRequire)
                .Select(server => server.Name)
                .ToList();
            if (servers.Count > 0)
            {
                sources.Add($"AI:Mcp:Servers ({string.Join(", ", servers)})");
            }
        }

        if (sources.Count == 0)
        {
            return;
        }

        if (handler is null)
        {
            logger.LogWarning(
                "Tool approval is required by {Sources}, but no IToolApprovalHandler is registered: every such tool call is rejected. " +
                "Register AddAIToolApprovalSse() or a custom IToolApprovalHandler, or set those sources to NeverRequire.",
                string.Join("; ", sources));
            return;
        }

        logger.LogWarning(
            "Tool approval is required by {Sources}, but the IToolApprovalHandler is the default {Handler}, which approves every such call " +
            "without asking anyone; Ask rules stored in the database and MCP servers registered at runtime are approved the same way. " +
            "Register AddAIToolApprovalSse() or a custom IToolApprovalHandler to put a person in the loop.",
            string.Join("; ", sources), nameof(AutoApprovalHandler));
    }
}
