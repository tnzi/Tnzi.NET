using Tnzi.EFCore.DocumentNumbering;
using Tnzi.EFCore.Extensions;

namespace Tnzi.EFCore.Tests;

/// <summary>
/// 多租户开启时，宿主作用域（<c>TenantId</c> 为 NULL）的单据序列每个 scope 也只能有一行。
/// </summary>
/// <remarks>
/// <para>
/// ★ <c>DocumentNumberService</c> 的并发首插只靠唯一索引兜底：两个事务同时为新 scope 插首行，后到者撞约束、转去走递增路径。
/// 多租户下那条索引是 <c>(TenantId, Scope)</c>，而唯一索引里 NULL 互不相等（SQL Server 上 EF 还会自动给它加
/// <c>TenantId IS NOT NULL</c> 过滤）：无租户上下文的后台作业并发首次取号，两行 <c>(NULL, scope)</c> 都插得进去，
/// 两张单据都拿到 1 号。
/// </para>
/// <para>
/// 真实 SQLite + 多租户开启的模型，断言落在数据库约束上而不是模型元数据上。
/// </para>
/// </remarks>
public sealed class DocumentSequenceHostScopeUniquenessTests : IDisposable
{
    private const string Scope = "finance.invoice";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<DocumentSequenceProbeDbContext> _options;

    public DocumentSequenceHostScopeUniquenessTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<DocumentSequenceProbeDbContext>()
            .UseSqlite(_connection)
            .UseTnziMultiTenancy(true)
            .Options;
        using var context = CreateContext(tenantId: null);
        context.Database.EnsureCreated();
    }

    [Fact]
    public async Task HostScope_SecondRowForTheSameScope_IsRejectedByTheDatabase()
    {
        await InsertAsync(tenantId: null);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(tenantId: null));

        Assert.True(ex.IsUniqueConstraintViolation(), ex.InnerException?.Message ?? ex.Message);
    }

    /// <summary>对照组：同一 scope 在不同租户与宿主下各一行是正常形态，新索引不能误伤。</summary>
    [Fact]
    public async Task SameScope_InEachTenantAndTheHost_IsAllowed()
    {
        await InsertAsync(Guid.NewGuid());
        await InsertAsync(Guid.NewGuid());
        await InsertAsync(tenantId: null);

        await using var context = CreateContext(tenantId: null);
        Assert.Equal(3, await context.Set<DocumentSequence>().IgnoreQueryFilters().CountAsync(s => s.Scope == Scope));
    }

    [Fact]
    public async Task TenantScope_SecondRowForTheSameScope_IsStillRejected()
    {
        var tenantId = Guid.NewGuid();
        await InsertAsync(tenantId);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(tenantId));

        Assert.True(ex.IsUniqueConstraintViolation(), ex.InnerException?.Message ?? ex.Message);
    }

    private async Task InsertAsync(Guid? tenantId)
    {
        await using var context = CreateContext(tenantId);
        context.Set<DocumentSequence>().Add(new DocumentSequence { Scope = Scope, NextValue = 2 });
        await context.SaveChangesAsync();
    }

    private DocumentSequenceProbeDbContext CreateContext(Guid? tenantId)
    {
        var tenant = new MockCurrentTenant();
        if (tenantId.HasValue)
        {
            tenant.SetTenant(tenantId.Value, "tenant");
        }

        return new DocumentSequenceProbeDbContext(_options, new MockCurrentUser(), tenant);
    }

    public void Dispose() => _connection.Dispose();
}

/// <summary>只装单据序列一个实体的上下文：经框架的实体注册入口套用它的配置（多租户开关在那里读到）。</summary>
public class DocumentSequenceProbeDbContext : TnziDbContext<DocumentSequenceProbeDbContext>
{
    public DocumentSequenceProbeDbContext(DbContextOptions<DocumentSequenceProbeDbContext> options, ICurrentUser currentUser, ICurrentTenant? currentTenant = null)
        : base(options, currentUser, currentTenant)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        new DocumentSequenceConfiguration().RegisterTo(modelBuilder, this);
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>同上，单独一个类型，给 MySQL 提供程序上的建模断言（<c>MySqlDesignTimeFactoryTests</c>）用。</summary>
public class DocumentSequenceMySqlProbeDbContext : TnziDbContext<DocumentSequenceMySqlProbeDbContext>
{
    public DocumentSequenceMySqlProbeDbContext(DbContextOptions<DocumentSequenceMySqlProbeDbContext> options, ICurrentUser currentUser, ICurrentTenant? currentTenant = null)
        : base(options, currentUser, currentTenant)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        new DocumentSequenceConfiguration().RegisterTo(modelBuilder, this);
        base.OnModelCreating(modelBuilder);
    }
}
