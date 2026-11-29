namespace Tnzi.AI.Skills;

/// <summary>
/// AI 技能管理模块 - 提供技能注册、搜索、模板引擎、约束执行与 Agent 的技能授权。建在内建 agent 引擎之上
/// </summary>
[DependsOn(typeof(AIEngineModule))]
public class AISkillsModule : TnziApplicationModule
{
    /// <summary>
    /// 加载顺序（在 AI 核心与引擎之后；依赖关系保证先后）
    /// </summary>
    public override int LoadOrder => 51;

    /// <summary>
    /// 表名前缀 - 与 AIModule 及其它 AI 子模块统一为 "AI"。
    /// 本模块的 SkillEntity/SkillCategory 与 AI_Agent/AI_UsageLog 等注册进同一主库 DbContext，
    /// 必须共用 AI_ 前缀（表名解析按实体所在程序集匹配同程序集模块，故前缀须在本模块声明）。
    /// </summary>
    public override string? TableNamePrefix => "AI";

    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // Code-declared permissions for this module's admin surfaces - the
        // Authorization module's PermissionDbSeeder picks every registered
        // provider up on startup (no-op when Authorization is not loaded).
        context.Services.AddTransient<IPermissionDefinitionProvider, AISkillsPermissions>();

        var services = context.Services;

        // 技能授权：核心的授权服务按类别分派给它；外部 CLI 经 IAgentSkillGrants 读已授权的技能
        //（Configure 阶段注册，先于核心在 PostConfigure 阶段的「没有技能授权」回退）
        services.AddScoped<AgentSkillGrantKind>();
        services.AddScoped<IAgentGrantKind>(sp => sp.GetRequiredService<AgentSkillGrantKind>());
        services.AddScoped<IAgentSkillGrants>(sp => sp.GetRequiredService<AgentSkillGrantKind>());

        // 注册技能系统
        services.AddScoped<ISkillLoadTracker, SkillLoadTracker>();
        services.AddSingleton<FileSystemSkillStore>();
        // Expose FileSystemSkillStore as the default ISkillStore so that
        // consumers taking it as an optional dependency (the sandbox module's
        // ThreadDataProvisioner) can resolve it. DatabaseSkillStore is scoped
        // and not suitable as a singleton default.
        services.AddSingleton<ISkillStore>(sp => sp.GetRequiredService<FileSystemSkillStore>());
        // AIModule 的 NoOp 回退在 PostConfigure 阶段才 TryAdd（见 AIModule.PostConfigureServicesAsync），
        // 本模块 Configure 阶段的注册必然先于回退 → 真实实现永远胜出，无须 RemoveAll。
        services.AddSingleton<ISkillTemplateEngine, SkillTemplateEngine>();
        services.AddSingleton<ISkillConstraintEnforcer, SkillConstraintEnforcer>();
        services.AddSingleton<ISkillRequirementsValidator, SkillRequirementsValidator>();
        services.AddScoped<ISkillSearchService, SkillSearchService>();
        services.AddScoped<DatabaseSkillStore>();
        services.TryAddScoped<ISkillRegistry, SkillRegistry>();
        services.AddScoped<ISkillService, SkillService>();
        services.AddScoped<ISkillCategoryService, SkillCategoryService>();

        // 注册事件处理器
        services.AddEventHandler<SkillActivatedEvent, SkillActivatedEventHandler>();

        // 注册技能约束中间件：450 号 AI 中间件在轮次开始时收窄模型可见的工具列表，
        // 工具执行中间件在每一次工具调用前拦截 —— 后者才是安全边界（激活当轮即生效）。
        services.AddScoped<SkillConstraintMiddleware>();
        services.AddScoped<IAiMiddleware>(sp => sp.GetRequiredService<SkillConstraintMiddleware>());
        services.AddScoped<IToolExecutionMiddleware, SkillConstraintToolMiddleware>();

        return Task.CompletedTask;
    }
}
