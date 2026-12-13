using AuthOptions = Tnzi.Authorization.Options.AuthorizationOptions;
using IdentityRole = Tnzi.Identity.Entities.Role;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Tnzi.Authorization.Tests.Integration;

/// <summary>
/// <see cref="RolePermissionGrantService"/>：按码授 / 收单条角色权限。真实 SQLite 仓储 +
/// 真实 <see cref="FunctionAuthorizationService"/>，证明它走的是权限矩阵同一条写路径
/// （委托护栏、功能活性），而不是自己写授权行。
/// </summary>
public class RolePermissionGrantServiceIntegrationTests : IntegratedTestBase<AuthorizationTestDbContext>
{
    private static readonly Guid GrantorId = TestHelper.DefaultTestUserId;
    private static readonly Guid GrantorRoleId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid TargetRoleId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private readonly Mock<IUserRoleService> _userRoleService = new();
    private readonly AuthOptions _authOptions = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        AddRepo<FunctionModule>(services);
        AddRepo<ModuleFunction>(services);
        AddRepo<RoleFunction>(services);
        AddRepo<UserFunction>(services);
        AddRepo<IdentityRole>(services);

        services.AddScoped(_ => _userRoleService.Object);
        services.AddScoped(_ => MsOptions.Create(_authOptions));

        services.AddScoped(sp => new FunctionAuthorizationService(
            sp.GetRequiredService<IRepository<FunctionModule, Guid>>(),
            sp.GetRequiredService<IRepository<ModuleFunction, Guid>>(),
            sp.GetRequiredService<IRepository<RoleFunction, Guid>>(),
            sp.GetRequiredService<IRepository<UserFunction, Guid>>(),
            sp,
            sp.GetRequiredService<IUserRoleService>(),
            functionAuthCache: null,
            options: sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthOptions>>(),
            roleRepository: sp.GetRequiredService<IRepository<IdentityRole, Guid>>()));
        services.AddScoped<IRoleFunctionService>(sp => sp.GetRequiredService<FunctionAuthorizationService>());
        services.AddScoped<RolePermissionGrantService>();
    }

    private static void AddRepo<TEntity>(IServiceCollection services) where TEntity : class, Tnzi.Domain.Entities.IEntity<Guid>
    {
        services.AddScoped<IRepository<TEntity, Guid>>(sp =>
            new EFCoreRepository<AuthorizationTestDbContext, TEntity, Guid>(
                sp.GetRequiredService<AuthorizationTestDbContext>(), serviceProvider: sp));
    }

    private void SetGrantorRoles(string[] roleNames, params Guid[] roleIds)
    {
        _userRoleService
            .Setup(s => s.GetUserRolesAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, IEnumerable<string>> { [GrantorId] = roleNames });
        _userRoleService
            .Setup(s => s.GetUserRoleIdsAsync(GrantorId))
            .ReturnsAsync(roleIds);
    }

    private async Task<(ModuleFunction ChatUse, ModuleFunction Other)> SeedAsync(bool chatUseEnabled = true)
    {
        var module = new FunctionModule { Id = Guid.NewGuid(), Name = "Chat", Code = "chat", CreationTime = DateTime.UtcNow };
        await DbContext.FunctionModules.AddAsync(module);
        var chatUse = new ModuleFunction
        {
            Id = Guid.NewGuid(), Name = "Use Chat", Code = "chat.use", ModuleId = module.Id,
            IsEnabled = chatUseEnabled, CreationTime = DateTime.UtcNow,
        };
        var other = new ModuleFunction
        {
            Id = Guid.NewGuid(), Name = "View Chat", Code = "chat.view", ModuleId = module.Id,
            IsEnabled = true, CreationTime = DateTime.UtcNow,
        };
        await DbContext.ModuleFunctions.AddRangeAsync(chatUse, other);
        await DbContext.SaveChangesAsync();
        return (chatUse, other);
    }

    private async Task GrantRowAsync(Guid roleId, ModuleFunction fn)
    {
        await DbContext.RoleFunctions.AddAsync(new RoleFunction
        {
            Id = Guid.NewGuid(), RoleId = roleId, FunctionId = fn.Id, IsEnabled = true, CreationTime = DateTime.UtcNow,
        });
        await DbContext.SaveChangesAsync();
    }

    private RolePermissionGrantService GetService()
        => ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<RolePermissionGrantService>();

    [Fact]
    public async Task Grant_writes_one_row_and_is_idempotent()
    {
        var (chatUse, _) = await SeedAsync();
        SetGrantorRoles(["Admin"]);
        _authOptions.SuperAdminRoles = ["Admin"];

        var service = GetService();
        (await service.GrantAsync(TargetRoleId, "chat.use")).Succeeded.ShouldBeTrue();
        (await GetService().GrantAsync(TargetRoleId, "CHAT.USE")).Succeeded.ShouldBeTrue();

        DbContext.RoleFunctions.AsNoTracking()
            .Count(rf => rf.RoleId == TargetRoleId && rf.FunctionId == chatUse.Id).ShouldBe(1);
        (await GetService().GetGrantedRoleIdsAsync("chat.use")).ShouldBe([TargetRoleId]);
    }

    [Fact]
    public async Task Revoke_removes_only_that_code()
    {
        var (chatUse, other) = await SeedAsync();
        SetGrantorRoles(["Admin"]);
        _authOptions.SuperAdminRoles = ["Admin"];
        await GrantRowAsync(TargetRoleId, chatUse);
        await GrantRowAsync(TargetRoleId, other);

        (await GetService().RevokeAsync(TargetRoleId, "chat.use")).Succeeded.ShouldBeTrue();

        var remaining = DbContext.RoleFunctions.AsNoTracking().Where(rf => rf.RoleId == TargetRoleId).Select(rf => rf.FunctionId).ToList();
        remaining.ShouldBe([other.Id]);
        (await GetService().GetGrantedRoleIdsAsync("chat.use")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Grant_goes_through_the_delegation_guard()
    {
        // 授权者自己不持 chat.use：委托护栏只允许授出自己持有的码。
        await SeedAsync();
        SetGrantorRoles(["Manager"], GrantorRoleId);

        var result = await GetService().GrantAsync(TargetRoleId, "chat.use");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
        DbContext.RoleFunctions.AsNoTracking().Count(rf => rf.RoleId == TargetRoleId).ShouldBe(0);
    }

    [Fact]
    public async Task Unknown_or_disabled_code_cannot_be_granted()
    {
        await SeedAsync(chatUseEnabled: false);
        SetGrantorRoles(["Admin"]);
        _authOptions.SuperAdminRoles = ["Admin"];

        var disabled = await GetService().GrantAsync(TargetRoleId, "chat.use");
        var unknown = await GetService().GrantAsync(TargetRoleId, "no.such.code");

        disabled.Code.ShouldBe(404);
        unknown.Code.ShouldBe(404);
        (await GetService().GetGrantedRoleIdsAsync("no.such.code")).ShouldBeEmpty();
        (await GetService().RevokeAsync(TargetRoleId, "no.such.code")).Succeeded.ShouldBeTrue();
    }
}
