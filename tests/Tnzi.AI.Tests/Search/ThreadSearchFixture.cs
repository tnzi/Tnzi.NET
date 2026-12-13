using MsOptions = Microsoft.Extensions.Options.Options;

namespace Tnzi.AI.Tests.Search;

/// <summary>
/// The tables conversation search reads, mapped through the framework configurations with the context passed in, so the
/// model is the one each provider really gets (on PostgreSQL: the search vector, its GIN index and the trigram indexes).
/// </summary>
public class ThreadSearchDbContext : TnziDbContext<ThreadSearchDbContext>
{
    public ThreadSearchDbContext(DbContextOptions<ThreadSearchDbContext> options, ICurrentUser currentUser)
        : base(options, currentUser)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        new AgentConfiguration().RegisterTo(modelBuilder, this);
        new AgentVersionConfiguration().RegisterTo(modelBuilder, this);
        new AgentThreadConfiguration().RegisterTo(modelBuilder, this);
        new AgentThreadMessageConfiguration().RegisterTo(modelBuilder, this);
        new SearchTermConfiguration().RegisterTo(modelBuilder, this);

        base.OnModelCreating(modelBuilder);
        TestHelper.ApplySqliteUtcDateTimeConverter(modelBuilder, Database.ProviderName);
    }
}

/// <summary>
/// Conversation search over a real database: SQLite by default, PostgreSQL in <see cref="PostgresThreadSearchFixture"/>.
/// Seeds threads and messages the way the write path stores them (search columns derived by
/// <see cref="ThreadMessageSearchText"/>).
/// </summary>
public abstract class ThreadSearchFixture : IntegratedTestBase<ThreadSearchDbContext>
{
    public static readonly Guid Me = TestHelper.DefaultTestUserId;
    public static readonly Guid Someone = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    public ThreadSearchOptions SearchOptions { get; } = new() { MaintenanceInterval = TimeSpan.Zero };

    public IThreadSearchService Search => ServiceProvider.GetRequiredService<IThreadSearchService>();

    public IThreadSearchMaintenance Maintenance => ServiceProvider.GetRequiredService<IThreadSearchMaintenance>();

    /// <summary>The context the tests write through.</summary>
    public ThreadSearchDbContext Db => DbContext;

    private DateTime _clock = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<AgentThread, Guid>, EFCoreRepository<ThreadSearchDbContext, AgentThread, Guid>>();
        services.AddScoped<IRepository<AgentThreadMessage, Guid>, EFCoreRepository<ThreadSearchDbContext, AgentThreadMessage, Guid>>();
        services.AddScoped<IRepository<SearchTerm, Guid>, EFCoreRepository<ThreadSearchDbContext, SearchTerm, Guid>>();

        var entityManager = new Mock<IEntityManager>();
        entityManager.Setup(m => m.GetDbContextTypeForEntity(It.IsAny<Type>())).Returns(typeof(ThreadSearchDbContext));
        services.AddSingleton(entityManager.Object);

        services.AddSingleton<IOptionsMonitor<ThreadSearchOptions>>(_ =>
        {
            var monitor = new Mock<IOptionsMonitor<ThreadSearchOptions>>();
            monitor.Setup(m => m.CurrentValue).Returns(() => SearchOptions);
            return monitor.Object;
        });
        services.AddSingleton(MsOptions.Create(SearchOptions));

        services.AddScoped<IThreadSearchService, ThreadSearchService>();
        services.AddScoped<IThreadSearchMaintenance, ThreadSearchMaintenance>();
        services.AddScoped<ISearchVocabularySource, ThreadMessageVocabularySource>();
    }

    /// <summary>A listed thread of <paramref name="owner"/>, each message stored as the write path stores it.</summary>
    public async Task<Guid> SeedThreadAsync(Guid owner, string? title, params (string Role, string Content)[] messages)
        => await SeedThreadAsync(owner, title, ThreadListing.Listed, messages.Select(m => (m.Role, m.Content, (string?)null)).ToArray());

    public async Task<Guid> SeedThreadAsync(Guid owner, string? title, ThreadListing listing, params (string Role, string Content, string? ToolCalls)[] messages)
    {
        _clock = _clock.AddMinutes(1);
        var thread = new AgentThread
        {
            Id = Guid.NewGuid(),
            Title = title,
            Listing = listing,
            LastActivityTime = _clock,
            CreatorId = owner
        };
        DbContext.Set<AgentThread>().Add(thread);

        var order = 0;
        foreach (var (role, content, toolCalls) in messages)
        {
            var text = ThreadMessageSearchText.For(content, toolCalls);
            DbContext.Set<AgentThreadMessage>().Add(new AgentThreadMessage
            {
                Id = Guid.NewGuid(),
                ThreadId = thread.Id,
                Role = role,
                Content = content,
                ToolCalls = toolCalls,
                Order = ++order,
                SearchIdentifiers = text.Identifiers,
                SearchCjk = text.Cjk,
                SearchToolText = text.ToolText
            });
        }

        await DbContext.SaveChangesAsync();
        // The audit fills CreatorId from the current user on insert: put the intended owner back
        await DbContext.Set<AgentThread>().Where(t => t.Id == thread.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatorId, owner));
        DbContext.ChangeTracker.Clear();
        return thread.Id;
    }

    public static string ToolCall(string name, string input, string output)
        => JsonSerializer.Serialize(new[]
        {
            new { name, durationMs = 1, isSuccess = true, id = "c1", input = new { command = input }, status = "completed",
                result = new[] { new { type = "text", text = output } } }
        });

    public async Task<ThreadSearchResultDto> SearchAsync(
        string query, Guid? user = null, ThreadSearchScope scope = ThreadSearchScope.Text, int limit = 20, string? cursor = null, bool exact = false)
    {
        var result = await Search.SearchAsync(new ThreadSearchQueryDto
        {
            Query = query, Scope = scope, Limit = limit, Cursor = cursor, Exact = exact
        }, user ?? Me);
        result.Succeeded.ShouldBeTrue(result.Message);
        return result.Data!;
    }
}

/// <summary>The same cases on a real PostgreSQL server (<see cref="PostgreSqlFactAttribute"/>): a new database per test, dropped after.</summary>
public abstract class PostgresThreadSearchFixture : ThreadSearchFixture
{
    private string ConnectionString { get; } = PostgreSqlFactAttribute.ConnectionString is null
        ? string.Empty
        : PostgreSqlFactAttribute.NewDatabase("tnzi_search");

    protected override bool ConfigureDatabase(DbContextOptionsBuilder options)
    {
        if (string.IsNullOrEmpty(ConnectionString))
        {
            return false;
        }

        options.UseNpgsql(ConnectionString);
        return true;
    }

    public override void Dispose()
    {
        if (!string.IsNullOrEmpty(ConnectionString))
        {
            DbContext.Database.EnsureDeleted();
        }

        base.Dispose();
    }
}
