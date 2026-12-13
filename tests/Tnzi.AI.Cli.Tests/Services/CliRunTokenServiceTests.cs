namespace Tnzi.AI.Cli.Tests;

/// <summary>
/// 运行范围回写凭据。
/// </summary>
public class CliRunTokenServiceTests : IntegratedTestBase<CliQueueDbContext>
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRepository<CliRun, Guid>, EFCoreRepository<CliQueueDbContext, CliRun, Guid>>();
        services.AddScoped<CliRunTokenService>();
    }

    private async Task<CliRun> SeedRunAsync(CliRunStatus status)
    {
        var run = new CliRun
        {
            AgentId = Guid.NewGuid(),
            CliRuntimeId = Guid.NewGuid(),
            Status = status,
            Prompt = "work"
        };

        DbContext.Set<CliRun>().Add(run);
        await DbContext.SaveChangesAsync();
        return run;
    }

    [Fact]
    public async Task Issue_StoresOnlyAHashNeverThePlaintext()
    {
        // 数据库泄漏不该等于「拿到一把还能用的钥匙」。
        var run = await SeedRunAsync(CliRunStatus.Running);
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();

        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        token.ShouldStartWith(CliRunTokenService.TokenPrefix);

        var stored = await DbContext.Set<CliRun>().AsNoTracking().SingleAsync(r => r.Id == run.Id);
        stored.WriteBackTokenHash.ShouldNotBeNull();
        stored.WriteBackTokenHash!.ShouldNotContain(token);
        stored.WriteBackTokenExpiresAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Issue_WritesOnlyTheCredential_NotTheCallersStaleCopyOfTheRun()
    {
        // 执行器在认领时加载运行、准备阶段签发凭据；期间别的副本写下的取消请求与续租不能被加载时的旧值盖掉
        var run = await SeedRunAsync(CliRunStatus.Dispatched);
        var renewed = DateTime.UtcNow.AddHours(1);
        await DbContext.Set<CliRun>().Where(r => r.Id == run.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.CancelRequested, true)
                .SetProperty(r => r.LeaseExpiresAt, renewed));
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();

        await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var stored = await DbContext.Set<CliRun>().AsNoTracking().SingleAsync(r => r.Id == run.Id);
        stored.WriteBackTokenHash.ShouldNotBeNull();
        stored.CancelRequested.ShouldBeTrue();
        stored.LeaseExpiresAt.ShouldNotBeNull();
        stored.LeaseExpiresAt!.Value.ShouldBe(renewed, TimeSpan.FromSeconds(1));
        run.WriteBackTokenHash.ShouldBe(stored.WriteBackTokenHash, "the caller's copy mirrors what was written");
    }

    [Fact]
    public async Task Validate_AcceptsALiveTokenAndReportsTheAgentItIsScopedTo()
    {
        var run = await SeedRunAsync(CliRunStatus.Running);
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var credential = await service.ValidateAsync(token);

        credential.ShouldNotBeNull();
        credential!.RunId.ShouldBe(run.Id);
        // 权限上限由 Agent 决定，而不是由派发这次运行的那个人决定。
        credential.AgentId.ShouldBe(run.AgentId);
    }

    [Fact]
    public async Task Validate_CarriesTheUserWhoDispatchedTheRun()
    {
        // 消费方工具要按用户授权（只许碰派发者自己的资源），而它的可信来源与租户一样，只能是运行记录
        var run = await SeedRunAsync(CliRunStatus.Running);
        var creatorId = Guid.NewGuid();
        await DbContext.Set<CliRun>().Where(r => r.Id == run.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CreatorId, creatorId));
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var credential = await service.ValidateAsync(token);

        credential.ShouldNotBeNull();
        credential!.CreatorId.ShouldBe(creatorId);
    }

    [Fact]
    public async Task Validate_CarriesTheConfiguredAllowedTools()
    {
        // 调用面必须由凭据自带：MCP server 据此过滤 tools/list、拒绝越界 tools/call。
        var run = await SeedRunAsync(CliRunStatus.Running);
        var options = new Mock<IOptionsMonitor<CliAgentOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new CliAgentOptions
        {
            WriteBack = new CliWriteBackOptions { Enabled = true, AllowedTools = ["create_ticket", " add_comment "] }
        });
        var service = new CliRunTokenService(
            ServiceProvider.GetRequiredService<IRepository<CliRun, Guid>>(),
            NullLogger<CliRunTokenService>.Instance,
            options.Object);
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var credential = await service.ValidateAsync(token);

        credential.ShouldNotBeNull();
        credential!.AllowedToolNames.ShouldBe(["create_ticket", "add_comment"]);
        credential.AllowsTool("Create_Ticket").ShouldBeTrue();
        credential.AllowsTool("agent-b").ShouldBeFalse();
    }

    [Fact]
    public async Task Validate_NarrowsTheConfiguredToolsToTheRunsOwnList()
    {
        // 只读的一轮：启动档案的 PlatformTools 记在运行上，凭据只带交集，部署没放行的名字不会因此放行
        var run = await SeedRunAsync(CliRunStatus.Running);
        await DbContext.Set<CliRun>().IgnoreQueryFilters().Where(r => r.Id == run.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.WriteBackToolNames, "[\"read_ticket\",\"delete_everything\"]"));
        var options = new Mock<IOptionsMonitor<CliAgentOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new CliAgentOptions
        {
            WriteBack = new CliWriteBackOptions { Enabled = true, AllowedTools = ["READ_TICKET", "create_ticket"] }
        });
        var service = new CliRunTokenService(
            ServiceProvider.GetRequiredService<IRepository<CliRun, Guid>>(),
            NullLogger<CliRunTokenService>.Instance,
            options.Object);
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var credential = await service.ValidateAsync(token);

        credential.ShouldNotBeNull();
        credential!.AllowedToolNames.ShouldBe(["read_ticket"]);
        credential.AllowsTool("create_ticket").ShouldBeFalse();
        credential.AllowsTool("delete_everything").ShouldBeFalse();
    }

    [Theory]
    [InlineData(new[] { "*" }, null, new[] { "*" })]
    [InlineData(new[] { "*" }, new[] { "a", "@user-mcp" }, new[] { "a" })]
    [InlineData(new[] { "*", "@user-mcp" }, new[] { "a", "@user-mcp" }, new[] { "a", "@user-mcp" })]
    [InlineData(new[] { "a", "b" }, new[] { "*" }, new[] { "a", "b" })]
    [InlineData(new[] { "a", "b" }, new string[0], new string[0])]
    [InlineData(new[] { "a", "b" }, new[] { "B", "c" }, new[] { "B" })]
    public void Narrow_IsTheIntersection(string[] deployment, string[]? run, string[] expected)
        => CliRunTokenService.Narrow(deployment, run).ShouldBe(expected);

    [Fact]
    public async Task Validate_WithoutConfiguration_AllowsNoTool()
    {
        // 没配就是关闭的那一边：凭据有效，但一个工具都不许调
        var run = await SeedRunAsync(CliRunStatus.Running);
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        var credential = await service.ValidateAsync(token);

        credential.ShouldNotBeNull();
        credential!.AllowedToolNames.ShouldBeEmpty();
        credential.AllowsTool("*").ShouldBeFalse();
    }

    [Fact]
    public async Task Validate_RejectsATokenWhoseRunHasFinished()
    {
        // 运行结束后凭据必须立刻失效，哪怕名义上还没到期 ——
        // 否则一个已经交付完的 agent 仍握着一把能调平台的钥匙。
        var run = await SeedRunAsync(CliRunStatus.Running);
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();
        var token = await service.IssueAsync(run, TimeSpan.FromHours(1), CancellationToken.None);

        await DbContext.Set<CliRun>()
            .Where(r => r.Id == run.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, CliRunStatus.Completed));

        (await service.ValidateAsync(token)).ShouldBeNull();
    }

    [Fact]
    public async Task Validate_RejectsAnExpiredToken()
    {
        var run = await SeedRunAsync(CliRunStatus.Running);
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();
        var token = await service.IssueAsync(run, TimeSpan.FromMilliseconds(-1), CancellationToken.None);

        (await service.ValidateAsync(token)).ShouldBeNull();
    }

    [Fact]
    public async Task Validate_RejectsGarbageWithoutTouchingTheDatabase()
    {
        var service = ServiceProvider.GetRequiredService<CliRunTokenService>();

        (await service.ValidateAsync("not-a-tnzi-token")).ShouldBeNull();
        (await service.ValidateAsync("")).ShouldBeNull();
    }
}
