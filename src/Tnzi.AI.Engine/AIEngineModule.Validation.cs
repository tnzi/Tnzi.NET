namespace Tnzi.AI.Engine;

/// <summary>
/// 引擎的启动期校验（partial）：上下文提供器接线（<c>ITextSearchService</c> 有条件硬错误）、引擎运行时配置校验（Provider 必需性）、
/// <c>[RequiresSkill]</c> 引用校验、框架程序集判定。由 <see cref="AIEngineModule.OnApplicationInitializationAsync"/> 经 <c>InitializeEngineAsync</c> 调用。
/// </summary>
public partial class AIEngineModule
{
    /// <summary>
    /// 引擎的上下文提供器接线：文本检索 / 对话记忆启用了却仍是 NoOp 回退时报错，技能注入启用了却没有技能注册表时告警。
    /// </summary>
    private static void ValidateContextProviderWiring(IServiceProvider serviceProvider, ILogger logger)
    {
        var options = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value;

        if (options.ContextProviders.Enabled)
        {
            using var scope = serviceProvider.CreateScope();
            var textSearchService = scope.ServiceProvider.GetRequiredService<ITextSearchService>();
            if (textSearchService is INoOpService
                && (options.ContextProviders.TextSearch.Enabled || options.ContextProviders.ChatHistoryMemory.Enabled))
            {
                throw new InvalidOperationException(
                    "AI text search or chat history memory is enabled, but ITextSearchService is still a no-op fallback. Register a real ITextSearchService implementation.");
            }

            if (options.ContextProviders.ChatHistoryMemory.Enabled && !textSearchService.SupportsConversationScope)
            {
                logger.LogWarning(
                    "AI chat history memory is enabled, but ITextSearchService ({Implementation}) does not support conversation-scoped search, so chat history memory stays inactive. Register a search service that indexes chat history and honours UserId/ThreadId filters.",
                    textSearchService.GetType().Name);
            }

            // Paths 为空时不再报错 - FileSystemSkillStore 有自动发现机制（扫描模块程序集目录的 Skills/ 文件夹）
        }

        if (options.ContextProviders.Enabled
            && options.ContextProviders.Skills.Enabled)
        {
            using var scope = serviceProvider.CreateScope();
            if (scope.ServiceProvider.GetService<ISkillRegistry>() == null)
            {
                logger.LogWarning(
                    "AI skills context provider is enabled but no ISkillRegistry is registered. Skill context injection will be unavailable.");
            }
        }
    }

    /// <summary>
    /// 校验引擎运行时配置 - 当启用需要 LLM Provider 的功能时，必须存在已启用的 Provider。
    /// </summary>
    internal static void ValidateProviderRuntimeConfiguration(IServiceProvider serviceProvider, ILogger logger)
    {
        var options = serviceProvider.GetRequiredService<IOptions<AIOptions>>().Value;
        var needsProvider =
            options.History.Reduction.Mode == HistoryReductionMode.Summarize
            || (options.Guardrails.Enabled && options.Guardrails.LlmJudge.Enabled)
            || (options.ContextProviders.Enabled && options.ContextProviders.EntityMemory.Enabled);
        var hasEnabledProvider = options.Providers.Values.Any(p => p.Enabled)
            || (needsProvider && HasEnabledDatabaseProvider(serviceProvider, logger));

        if (options.History.Reduction.Mode == HistoryReductionMode.Summarize && !hasEnabledProvider)
        {
            throw new InvalidOperationException(
                "AI:History:Reduction:Mode is set to Summarize, but no enabled AI provider is configured.");
        }

        if (options.Guardrails.Enabled && options.Guardrails.LlmJudge.Enabled && !hasEnabledProvider)
        {
            throw new InvalidOperationException(
                "AI:Guardrails:LlmJudge is enabled, but no enabled AI provider is configured.");
        }

        if (options.ContextProviders.Enabled && options.ContextProviders.EntityMemory.Enabled && !hasEnabledProvider)
        {
            throw new InvalidOperationException(
                "AI:ContextProviders:EntityMemory is enabled, but no enabled AI provider is configured for entity extraction.");
        }

        if (options.BuiltInTools.Enabled && options.BuiltInTools.EnableWebSearch)
        {
            // Resolve through a scope so a Scoped IWebSearchProvider registration is
            // also detected (matches the ISkillRegistry probe pattern).
            using var scope = serviceProvider.CreateScope();
            if (scope.ServiceProvider.GetService<IWebSearchProvider>() == null)
            {
                throw new InvalidOperationException(
                    "AI:BuiltInTools:EnableWebSearch is enabled, but no IWebSearchProvider is registered.");
            }
        }

        logger.LogDebug("AI engine runtime configuration validation passed.");
    }

    /// <summary>
    /// 库里有没有已启用的提供商（管理端「提供商」页登记的那种）。
    /// </summary>
    /// <remarks>
    /// 配置里一个启用的提供商都没有，并不等于没有提供商：只在管理端登记提供商的部署是受支持的形态
    /// （<c>AIOptionsValidator</c> 为它放行），<c>ChatClientFactory</c> 运行时也按库优先解析。
    /// 只看配置会让这类部署一开 Summarize / LlmJudge / EntityMemory 就起不来，报的还是「没有提供商」。
    /// 读不到库（未迁移、未加载 EF Core）按「没有」处理，与只看配置时的结论相同。
    /// </remarks>
    private static bool HasEnabledDatabaseProvider(IServiceProvider serviceProvider, ILogger logger)
    {
        try
        {
            using var scope = serviceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetService<IRepository<Provider, Guid>>();
            return repository != null && repository.AsQueryable().Any(p => p.IsEnabled);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not query database-registered AI providers during startup validation");
            return false;
        }
    }

    /// <summary>
    /// 校验所有工具的 [RequiresSkill] 引用是否指向已注册的 Skill
    /// </summary>
    private static async Task ValidateRequiresSkillReferencesAsync(IToolRegistry toolRegistry, IServiceProvider serviceProvider, ILogger logger)
    {
        var allTools = toolRegistry.GetAllTools();
        var toolsWithSkills = allTools.Where(t => t.RequiresSkillSlugs is { Count: > 0 }).ToList();
        if (toolsWithSkills.Count == 0) return;

        // ISkillRegistry is scoped - create a temporary scope for startup validation
        using var scope = serviceProvider.CreateScope();
        var skillRegistry = scope.ServiceProvider.GetService<ISkillRegistry>();
        if (skillRegistry == null) return;

        var allSlugs = toolsWithSkills.SelectMany(t => t.RequiresSkillSlugs!).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var slug in allSlugs)
        {
            var skill = await skillRegistry.GetBySlugAsync(slug, CancellationToken.None);
            if (skill == null)
            {
                logger.LogWarning(
                    "[RequiresSkill] references skill '{Slug}' which does not exist. " +
                    "Tools referencing this skill: {Tools}. Check for typos or missing SKILL.md files.",
                    slug,
                    string.Join(", ", toolsWithSkills.Where(t => t.RequiresSkillSlugs!.Contains(slug, StringComparer.OrdinalIgnoreCase)).Select(t => t.Name)));
            }
        }
    }

    /// <summary>
    /// 判断是否为框架核心程序集
    /// </summary>
    /// <remarks>
    /// 所有 Tnzi.* 程序集（包括各子模块）由各自模块负责工具注册。
    /// 本模块只扫描自身程序集和用户应用程序集。
    /// </remarks>
    private static bool IsFrameworkCoreAssembly(Assembly a)
    {
        var name = a.GetName().Name;
        if (name == null) return false;
        return name.StartsWith("Tnzi.", StringComparison.Ordinal);
    }
}
