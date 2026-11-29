using Tnzi.AI.Engine.Agents.Definitions;
using Tnzi.AI.Infrastructure.Mcp;
using Tnzi.AI.Engine.Infrastructure.Mcp;
using Tnzi.Exceptions;
using System.Reflection;
using Tnzi.Modules;

namespace Tnzi.AI.Tests.Modules;

/// <summary>
/// The AI core (<see cref="AIModule"/>) composes on its own; the built-in agent engine (<see cref="AIEngineModule"/>) is a
/// module on top of it. Every seam where the core needs something the engine provides goes through a core contract, with
/// the engine registering its implementation in Configure and the core falling back in PostConfigure.
/// </summary>
/// <remarks>
/// These read the service descriptors. That an application with the core and the external CLI alone actually builds, starts
/// and runs a turn is shown by the boot smoke test of the external CLI module (<c>CoreWithoutEngineBootTests</c>).
/// </remarks>
public class AIModuleEngineCompositionTests
{
    [Fact]
    public void WithTheEngine_TheEngineImplementationsWinEverySeam()
    {
        var services = Compose(new AIModule(), new AIEngineModule());

        Winner<IAgentRuntime>(services).ShouldBe(typeof(AgentRuntime));
        Winner<IMcpServerCatalog>(services).ShouldBe(typeof(McpServerCatalog));
        Winner<IStructuredOutputService>(services).ShouldBe(typeof(AgentStructuredOutputService));
        services.Count(d => d.ServiceType == typeof(IAgentRuntime)).ShouldBe(1, "the core fallback must step aside, not stack up");
        services.Count(d => d.ServiceType == typeof(IMcpServerCatalog)).ShouldBe(1);

        GrantKinds(services).ShouldBe([typeof(AgentToolGrantKind), typeof(AgentKnowledgeGrantKind)], ignoreOrder: true);
        ThreadDeletedHandlers(services).ShouldBe([typeof(ThreadCleanupHandler), typeof(AgentRunThreadCleanupHandler)], ignoreOrder: true);

        services.ShouldContain(d => d.ImplementationType == typeof(AgentRunRecoveryHostedService));
        services.ShouldContain(d => d.ServiceType == typeof(IAgentFactory));
    }

    [Fact]
    public void WithSkills_TheSkillKindAnswersTheSkillGrants()
    {
        var services = Compose(new AIModule(), new AIEngineModule(), new AISkillsModule());

        GrantKinds(services).ShouldBe(
            [typeof(AgentToolGrantKind), typeof(AgentKnowledgeGrantKind), typeof(AgentSkillGrantKind)], ignoreOrder: true);
        services.Last(d => d.ServiceType == typeof(IAgentSkillGrants)).ImplementationType.ShouldBeNull("forwarded to the skill kind");
        services.ShouldNotContain(d => d.ServiceType == typeof(IAgentSkillGrants) && d.ImplementationType == typeof(NoSkillGrants));
    }

    [Fact]
    public void TheCoreAlone_FallsBack_AndKeepsEverythingItOwns()
    {
        var services = Compose(new AIModule());

        Winner<IAgentRuntime>(services).ShouldBe(typeof(NoOpAgentRuntime));
        Winner<IMcpServerCatalog>(services).ShouldBe(typeof(ConfiguredMcpServerCatalog));
        Winner<IStructuredOutputService>(services).ShouldBe(typeof(StructuredOutputService));
        Winner<IAgentSkillGrants>(services).ShouldBe(typeof(NoSkillGrants));
        GrantKinds(services).ShouldBeEmpty();
        ThreadDeletedHandlers(services).ShouldBe([typeof(ThreadCleanupHandler)]);

        // The core's own services: chat entry and dispatch, agents and grants, threads, usage, model calls, the MCP client
        foreach (var core in new[]
                 {
                     typeof(IChatService), typeof(IAgentDispatchFacade), typeof(IAgentService), typeof(IAgentGrantService),
                     typeof(IAgentThreadService), typeof(IAgentAttachmentService), typeof(IChatQueueService),
                     typeof(IUsageLogService), typeof(IUsageLimitService), typeof(IUsagePolicyService), typeof(IBudgetService),
                     typeof(IProviderService), typeof(IChatClientFactory), typeof(IAiUtility), typeof(IThreadTitleService),
                     typeof(ITnziAiClient), typeof(IMcpToolProvider), typeof(IUserMcpConnections), typeof(IToolPermissionEvaluator),
                     typeof(IToolApprovalHandler), typeof(IShellCommandAnalyzer), typeof(IEmbeddingService)
                 })
        {
            services.ShouldContain(d => d.ServiceType == core, $"{core.Name} belongs to the core");
        }

        // And nothing of the engine: no type registered from the engine's assembly at all
        services.ShouldNotContain(d => d.ServiceType.Assembly == typeof(AIEngineModule).Assembly
                                       || (d.ImplementationType != null && d.ImplementationType.Assembly == typeof(AIEngineModule).Assembly));
        services.ShouldNotContain(d => d.ImplementationType == typeof(AgentDefinitionSyncService));
        services.ShouldNotContain(d => d.ServiceType == typeof(IPostMigrationStartupTask));
    }

    [Fact]
    public async Task TheCoreAlone_RefusesAnAgentWithoutABindingWith501()
    {
        var runtime = new NoOpAgentRuntime();

        var refused = await Should.ThrowAsync<BusinessException>(() => runtime.RunAsync(new AgentRunRequest { UserMessage = "hi" }));
        refused.HttpStatusCode.ShouldBe(501);
        refused.Code.ShouldBe(ErrorCodes.AgentEngineNotLoaded);

        Should.Throw<BusinessException>(() => runtime.RunStreamingAsync(new AgentRunRequest { UserMessage = "hi" }))
            .HttpStatusCode.ShouldBe(501);
        (await Should.ThrowAsync<BusinessException>(() => runtime.ResumeAsync(Guid.NewGuid()))).HttpStatusCode.ShouldBe(501);
    }

    [Fact]
    public void TheEngineModule_SitsOnTheCore_WithTheSamePrefix()
    {
        typeof(AIEngineModule).GetCustomAttributes<DependsOnAttribute>()
            .SelectMany(a => a.DependedModuleTypes).ShouldContain(typeof(AIModule));
        new AIEngineModule().TableNamePrefix.ShouldBe(new AIModule().TableNamePrefix);

        // The sub-modules built on the engine bring it along
        foreach (var module in new[] { typeof(AISkillsModule) })
        {
            module.GetCustomAttributes<DependsOnAttribute>().SelectMany(a => a.DependedModuleTypes).ShouldContain(typeof(AIEngineModule));
        }
    }

    private static ServiceCollection Compose(params ITnziModule[] modules)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AI:Providers:openai:ApiKey"] = "test-key",
                ["AI:Providers:openai:DefaultModel"] = "gpt-4o"
            })
            .Build();

        TestHelpers.ConfigureModules(services, configuration, modules);
        return services;
    }

    /// <summary>The implementation a resolve of <typeparamref name="TService"/> gets: the last registration.</summary>
    private static Type? Winner<TService>(IServiceCollection services)
        => services.LastOrDefault(d => d.ServiceType == typeof(TService))?.ImplementationType;

    /// <summary>
    /// The grant kinds, by the type each registration produces (the skill kind is registered once and forwarded to both of
    /// its contracts, so its kind registration is a factory).
    /// </summary>
    private static List<Type> GrantKinds(IServiceCollection services)
    {
        IServiceCollection kinds = new ServiceCollection();
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IAgentGrantKind)
                                                        || d.ServiceType == typeof(AgentSkillGrantKind)))
        {
            kinds.Add(descriptor);
        }

        using var provider = kinds
            .AddScoped(_ => Mock.Of<IRepository<AgentToolGrant, Guid>>())
            .AddScoped(_ => Mock.Of<IRepository<AgentSkillGrant, Guid>>())
            .AddScoped(_ => Mock.Of<IRepository<AgentKnowledgeGrant, Guid>>())
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetServices<IAgentGrantKind>().Select(c => c.GetType()).ToList();
    }

    private static List<Type?> ThreadDeletedHandlers(IServiceCollection services)
        => services.Where(d => d.ServiceType == typeof(IEventHandler<ThreadDeletedEvent>))
            .Select(d => d.ImplementationType)
            .ToList();
}
