using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Tnzi.AI.Events.Handlers;
using Tnzi.AI.Infrastructure.Mcp;
using Tnzi.EventBus;
using Tnzi.Exceptions;

namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// An application that runs its agents on external CLI runtimes only: the AI core and the CLI module, without the built-in
/// agent engine. It must start under the default service-provider validation and run a turn end to end.
/// </summary>
/// <remarks>
/// <para>
/// The host is real (<see cref="TnziApp"/> in Development, so <c>ValidateOnBuild</c> and <c>ValidateScopes</c> are on), the
/// modules are composed by the framework, the database is SQLite on disk, and the turn goes through the dispatch facade, the
/// dispatcher, the queue processor and the executor exactly as in production. Only the process at the far end is replaced:
/// the execution host starts a fake process and the protocol adapter replays a fixed answer.
/// </para>
/// <para>
/// The application does not load <c>AIEngineModule</c>, and this test project does not even reference its assembly. Anything in
/// the core or in the CLI module that still needed an engine service would fail here: at build time if a registered service
/// depended on one, during the turn if a service asked for one at run time. The engine's tables are not in the model, so the
/// database is created without them.
/// </para>
/// </remarks>
public sealed class CoreWithoutEngineBootTests : IAsyncLifetime
{
    private static readonly Guid AgentId = Guid.Parse("11111111-1111-1111-1111-11111111b007");
    private static readonly Guid UnboundAgentId = Guid.Parse("11111111-1111-1111-1111-11111111b008");
    private static readonly Guid RuntimeId = Guid.Parse("22222222-2222-2222-2222-22222222b007");

    /// <summary>
    /// The tables of the built-in agent engine, and the skill grants of <c>Tnzi.AI.Skills</c>. An application with the AI core
    /// and the external CLI alone has none of them.
    /// </summary>
    private static readonly string[] EngineTables =
    [
        "AI_AgentRun", "AI_AgentRunNode", "AI_AgentRunTrace", "AI_AgentTask", "AI_AgentArtifact", "AI_SubAgentType",
        "AI_ToolPermissionRuleEntity", "AI_McpServerRegistration", "AI_MemoryEntry", "AI_EntityMemory", "AI_UserProfile",
        "AI_EvaluationRun", "AI_AgentToolGrant", "AI_AgentKnowledgeGrant", "AI_AgentSkillGrant"
    ];

    private readonly string _scratch = TestScratch.NewPath("core-without-engine");
    private WebApplication? _app;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_scratch);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:DbContexts:0:Name"] = "Default",
            ["Database:DbContexts:0:Provider"] = "SQLite",
            ["Database:DbContexts:0:ConnectionString"] = $"Data Source={Path.Combine(_scratch, "smoke.db")}",
            ["Database:DbContexts:0:DbContextType"] = typeof(CoreWithoutEngineDbContext).AssemblyQualifiedName,
            ["AspNetCore:EnableForwardedHeaders"] = "false",
            ["AI:Cli:Enabled"] = "true",
            ["AI:Cli:PollInterval"] = "00:00:00.050",
        });

        _app = await TnziApp.CreateAsync<CoreWithoutEngineStartupModule>(builder);

        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreWithoutEngineDbContext>();
            await db.Database.EnsureCreatedAsync();
            db.Set<Agent>().Add(new Agent { Id = AgentId, Name = "cli-bound", Provider = "claude" });
            db.Set<Agent>().Add(new Agent { Id = UnboundAgentId, Name = "built-in", Provider = "openai" });
            db.Set<CliRuntime>().Add(new CliRuntime
            {
                Id = RuntimeId, HostId = "SMOKE-HOST", ProviderKey = "claude", Name = "claude @ SMOKE-HOST",
                ExecutablePath = "/nonexistent/claude", Status = CliRuntimeStatus.Online
            });
            // Materialising skills makes the executor read the agent's skill grants through the core contract
            db.Set<CliAgentBinding>().Add(new CliAgentBinding
            {
                AgentId = AgentId, CliRuntimeId = RuntimeId, WorkDirectoryMode = CliWorkDirectoryMode.PerThread,
                MaterializeSkills = true, InjectAgentInstructions = false
            });
            await db.SaveChangesAsync();
        }

        // What the application does from here on is what the tests look at; creating and seeding the schema is not
        CoreWithoutEngineDbContext.Commands.Clear();
        await _app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestScratch.Delete(_scratch);
    }

    [Fact]
    public void TheEngineIsNotLoaded_AndTheCoreContractsFallBack()
    {
        var services = _app!.Services;

        // Not loaded, not even present: the CLI module and the AI core do not reference the engine
        services.GetRequiredService<IModuleContainer>().Modules.ShouldNotContain(m => m.Type.Name == "AIEngineModule");
        AppDomain.CurrentDomain.GetAssemblies().ShouldNotContain(a => a.GetName().Name == "Tnzi.AI.Engine");

        using var scope = services.CreateScope();

        // Built-in execution answers 501; the facade and everything around it are the core's own
        scope.ServiceProvider.GetRequiredService<IAgentRuntime>().ShouldBeOfType<NoOpAgentRuntime>();

        // The MCP client stays: it is what hands a user's connected servers to the CLI. Its catalog reads configuration only
        services.GetRequiredService<IMcpServerCatalog>().ShouldBeOfType<ConfiguredMcpServerCatalog>();
        services.GetRequiredService<IMcpToolProvider>().ShouldNotBeNull();

        // No kind of grant is loaded (tools and knowledge come with the engine, skills with Tnzi.AI.Skills)
        scope.ServiceProvider.GetServices<IAgentGrantKind>().ShouldBeEmpty();
        scope.ServiceProvider.GetRequiredService<IAgentSkillGrants>().ShouldBeOfType<NoSkillGrants>();

        scope.ServiceProvider.GetServices<IEventHandler<ThreadDeletedEvent>>().ShouldContain(h => h is ThreadCleanupHandler);
    }

    [Fact]
    public async Task TheDatabaseHasNoneOfTheEngineTables()
    {
        using var scope = _app!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreWithoutEngineDbContext>();

        var tables = await db.Database.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table'").ToListAsync();

        tables.Intersect(EngineTables).ShouldBeEmpty();
        tables.ShouldContain("AI_Agent");
        tables.ShouldContain("AI_CliRun");
    }

    [Fact]
    public async Task ACliBoundAgent_RunsATurnEndToEnd()
    {
        // A signed-in user, as on the chat endpoint: the dispatcher shows a run only to the user who started it
        var userId = Guid.NewGuid();
        SignIn(userId);

        using var scope = _app!.Services.CreateScope();
        var facade = scope.ServiceProvider.GetRequiredService<IAgentDispatchFacade>();

        var result = await facade.RunAsync(new AgentRunRequest { AgentId = AgentId, UserMessage = "hello", UserId = userId })
            .WaitAsync(TimeSpan.FromSeconds(30));

        result.Response.ShouldBe(SmokeAdapter.Answer);
        result.Status.ShouldBe(AgentRunStatus.Completed);
        result.ThreadId.ShouldNotBeNull();

        // Nothing on the way read or wrote an engine table (the commands of every scope on this database are recorded).
        // The tables do not exist, so a command naming one would have failed the turn as well; this says which one it was
        var touched = CoreWithoutEngineDbContext.Commands
            .SelectMany(sql => EngineTables.Where(table => sql.Contains($"\"{table}\"", StringComparison.Ordinal)))
            .Distinct()
            .ToList();
        touched.ShouldBeEmpty();

        var db = scope.ServiceProvider.GetRequiredService<CoreWithoutEngineDbContext>();
        var run = await db.Set<CliRun>().AsNoTracking().SingleAsync(r => r.ThreadId == result.ThreadId);
        run.Status.ShouldBe(CliRunStatus.Completed);
        (await db.Set<AgentThreadMessage>().AsNoTracking().Where(m => m.ThreadId == result.ThreadId).Select(m => m.Role).ToListAsync())
            .ShouldBe([MessageRole.User, MessageRole.Assistant], ignoreOrder: true);
    }

    /// <summary>Puts a signed-in user on the current request, the way authentication does for the chat endpoint.</summary>
    private void SignIn(Guid userId)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], authenticationType: "Test");
        _app!.Services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }

    [Fact]
    public async Task AnAgentWithoutABinding_IsRefusedWith501()
    {
        using var scope = _app!.Services.CreateScope();
        var facade = scope.ServiceProvider.GetRequiredService<IAgentDispatchFacade>();

        var refused = await Should.ThrowAsync<BusinessException>(
            () => facade.RunAsync(new AgentRunRequest { AgentId = UnboundAgentId, UserMessage = "hello" }));

        refused.HttpStatusCode.ShouldBe(501);
        refused.Code.ShouldBe(Tnzi.AI.Metadata.ErrorCodes.AgentEngineNotLoaded);
    }
}

/// <summary>The application: the CLI module (which brings the AI core) and the far end of the process replaced.</summary>
[DependsOn(typeof(AICliModule))]
internal sealed class CoreWithoutEngineStartupModule : TnziApplicationModule
{
    public override Task ConfigureServicesAsync(ServiceConfigurationContext context)
    {
        // Registered after the CLI module's Configure phase and before its PostConfigure fallback, as a consumer's own host would be
        context.Services.AddSingleton<ICliHost>(_ => TestCliHost.Starting(() => new SmokeProcess()));
        context.Services.AddSingleton<ICliProtocolAdapterFactory, SmokeAdapterFactory>();
        return Task.CompletedTask;
    }
}

/// <summary>
/// The application's database: every entity the loaded modules declare, discovered by the framework. It records the text of
/// every command it executes, so a test can tell which tables a turn touched.
/// </summary>
public sealed class CoreWithoutEngineDbContext(DbContextOptions<CoreWithoutEngineDbContext> options, ICurrentUser currentUser)
    : TnziDbContext<CoreWithoutEngineDbContext>(options, currentUser)
{
    /// <summary>The commands executed so far, by every instance (one test class uses this context at a time).</summary>
    public static ConcurrentQueue<string> Commands { get; } = new();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(CommandRecorder.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        TestHelper.ApplySqliteUtcDateTimeConverter(modelBuilder, Database.ProviderName);
    }
}

/// <summary>Records the text of every command before it runs.</summary>
internal sealed class CommandRecorder : DbCommandInterceptor
{
    public static CommandRecorder Instance { get; } = new();

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        => Record(command, result);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Record(command, result));

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        => Record(command, result);

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Record(command, result));

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        => Record(command, result);

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Record(command, result));

    private static T Record<T>(DbCommand command, T result)
    {
        CoreWithoutEngineDbContext.Commands.Enqueue(command.CommandText);
        return result;
    }
}

internal sealed class SmokeAdapterFactory : ICliProtocolAdapterFactory
{
    public ICliProtocolAdapter Create(CliAgentProtocol protocol) => new SmokeAdapter();

    public bool IsImplemented(CliAgentProtocol protocol) => protocol == CliAgentProtocol.StreamJson;
}

/// <summary>Answers every turn with one text event and completes.</summary>
internal sealed class SmokeAdapter : ICliProtocolAdapter
{
    public const string Answer = "Hello from the external CLI.";

    public CliAgentProtocol Protocol => CliAgentProtocol.StreamJson;

    public CliProcessSpec BuildProcess(CliAgentLaunchContext context)
        => new() { ExecutablePath = context.ExecutablePath, WorkingDirectory = context.WorkingDirectory };

    public async IAsyncEnumerable<CliAgentEvent> RunAsync(
        ICliAgentTransport transport, CliAgentLaunchContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        yield return new CliAgentEvent { Type = CliAgentEventType.Text, Content = Answer };
    }

    public CliAgentResult GetResult(CliSessionOutcome outcome) => new()
    {
        Status = CliRunStatus.Completed,
        Output = Answer,
        SessionId = "smoke-session",
        SessionEntryId = "smoke-entry",
        DurationMs = 1
    };
}

internal sealed class SmokeProcess : ICliProcess
{
    public ICliAgentTransport Transport { get; } = new FakeCliAgentTransport([]);

    public int ProcessId => 4343;

    public bool HasExited { get; private set; }

    public int? ExitCode => HasExited ? 0 : null;

    public Task TerminateAsync(CancellationToken cancellationToken)
    {
        HasExited = true;
        return Task.CompletedTask;
    }

    public Task<int> WaitForExitAsync(CancellationToken cancellationToken) => Task.FromResult(0);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
