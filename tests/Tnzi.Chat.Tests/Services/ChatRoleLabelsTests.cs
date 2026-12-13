using Microsoft.Extensions.Options;
using MockQueryable;
using Tnzi.Identity.Services;
using Tnzi.Chat.Options;
using Tnzi.Identity.Entities;
using Tnzi.Security.Authorization;

namespace Tnzi.Chat.Tests.Services;

/// <summary>
/// 界面上显示的用户角色（<see cref="ChatOptions.ShowUserRoles"/>）：解析器本身，以及它接进
/// 联系人搜索与资料卡之后的线上形状。
/// </summary>
public class ChatRoleLabelsTests
{
    private static readonly Role Sales = new() { Id = Guid.NewGuid(), Name = "Sales" };
    private static readonly Role Finance = new() { Id = Guid.NewGuid(), Name = "Finance" };
    private static readonly Role Employee = new() { Id = Guid.NewGuid(), Name = "Employee" };
    private static readonly Role Admin = new() { Id = Guid.NewGuid(), Name = "Admin" };

    private static IOptionsSnapshot<ChatOptions> Options(ChatOptions o)
    {
        var mock = new Mock<IOptionsSnapshot<ChatOptions>>();
        mock.SetupGet(m => m.Value).Returns(o);
        return mock.Object;
    }

    private static (ChatRoleLabelResolver Resolver, Mock<IUserRoleService> UserRoles) BuildResolver(
        ChatOptions options, IEnumerable<(Guid UserId, Role Role)> memberships, params string[] superAdminRoles)
    {
        var byUser = memberships
            .GroupBy(m => m.UserId)
            .ToDictionary(g => g.Key, g => g.Select(m => m.Role.Name!));
        var userRoles = new Mock<IUserRoleService>();
        userRoles.Setup(u => u.GetUserRolesAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => ids
                .Where(byUser.ContainsKey)
                .ToDictionary(id => id, id => byUser[id]));
        var funcAuth = new Mock<IFunctionAuthorizationService>();
        funcAuth.Setup(f => f.GetSuperAdminRoleNames()).Returns(superAdminRoles);

        return (new ChatRoleLabelResolver(Options(options), userRoles.Object, funcAuth.Object), userRoles);
    }

    private static (Guid UserId, Role Role) Member(Guid userId, Role role) => (userId, role);

    [Fact]
    public async Task Disabled_returns_nothing_and_does_not_query()
    {
        var user = Guid.NewGuid();
        var (resolver, userRoles) = BuildResolver(new ChatOptions(), [Member(user, Sales)]);

        var result = await resolver.ResolveAsync([user]);

        result.ShouldBeEmpty();
        userRoles.Verify(u => u.GetUserRolesAsync(It.IsAny<IEnumerable<Guid>>()), Times.Never);
    }

    [Fact]
    public async Task Enabled_returns_sorted_names_without_super_admin_roles()
    {
        var alice = Guid.NewGuid();
        var root = Guid.NewGuid();
        var nobody = Guid.NewGuid();
        var (resolver, _) = BuildResolver(
            new ChatOptions { ShowUserRoles = true },
            [Member(alice, Sales), Member(alice, Employee), Member(root, Admin)],
            "admin");

        var result = await resolver.ResolveAsync([alice, root, nobody]);

        result[alice].ShouldBe(["Employee", "Sales"]);
        // 只有超管角色的人：没有可显示的角色，不在结果里（角色名本身会暴露超管身份）。
        result.ContainsKey(root).ShouldBeFalse();
        result.ContainsKey(nobody).ShouldBeFalse();
    }

    [Fact]
    public async Task DisplayRoles_limits_to_the_listed_roles_case_insensitively()
    {
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var (resolver, _) = BuildResolver(
            new ChatOptions { ShowUserRoles = true, DisplayRoles = " sales ;FINANCE" },
            [Member(alice, Sales), Member(alice, Employee), Member(bob, Employee)]);

        var result = await resolver.ResolveAsync([alice, bob]);

        result[alice].ShouldBe(["Sales"]);
        result.ContainsKey(bob).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_identity_role_service_nothing_is_shown()
    {
        var resolver = new ChatRoleLabelResolver(Options(new ChatOptions { ShowUserRoles = true }));

        resolver.Enabled.ShouldBeFalse();
        (await resolver.ResolveAsync([Guid.NewGuid()])).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("   ", 0)]
    [InlineData("Sales, Finance\nHR", 3)]
    [InlineData("sales,SALES,,", 1)]
    public void ParseRoleNames_splits_trims_and_dedupes(string? value, int expected)
    {
        ChatRoleLabelResolver.ParseRoleNames(value).Count.ShouldBe(expected);
    }

    // ── Wired into the contact service ───────────────────────────────────────

    private static ChatContactService BuildContactService(ChatOptions options, List<User> users, Guid me, IEnumerable<(Guid UserId, Role Role)> userRoles)
    {
        var services = new ServiceCollection();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(c => c.Id).Returns((Guid?)me);
        services.AddSingleton(currentUser.Object);
        var sp = services.BuildServiceProvider();

        var userRepo = new Mock<IRepository<User, Guid>>();
        userRepo.Setup(r => r.AsQueryable(It.IsAny<bool>())).Returns(users.BuildMock());
        userRepo.Setup(r => r.FirstOrDefaultAsync(It.IsAny<System.Linq.Expressions.Expression<Func<User, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((System.Linq.Expressions.Expression<Func<User, bool>> p, CancellationToken _) => users.FirstOrDefault(p.Compile()));
        var detailRepo = new Mock<IRepository<UserDetail, Guid>>();
        detailRepo.Setup(r => r.ToListAsync(It.IsAny<System.Linq.Expressions.Expression<Func<UserDetail, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UserDetail>());
        var presence = new Mock<IPresenceService>();
        presence.Setup(p => p.ResolveEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
            .ReturnsAsync(Array.Empty<UserPresenceDto>());

        var (resolver, _) = BuildResolver(options, userRoles);
        return new ChatContactService(sp, userRepo.Object, detailRepo.Object, presence.Object, Options(options),
            new Tnzi.Identity.Services.UserTenantScopeProvider(userRepo.Object),
            roleLabels: resolver);
    }

    [Fact]
    public async Task Contact_search_and_profile_carry_roles_when_enabled()
    {
        var me = Guid.NewGuid();
        var alice = new User { Id = Guid.NewGuid(), UserName = "alice" };
        var bob = new User { Id = Guid.NewGuid(), UserName = "bob" };
        var svc = BuildContactService(
            new ChatOptions { ShowUserRoles = true },
            [alice, bob, new User { Id = me, UserName = "me" }], me,
            [Member(alice.Id, Finance)]);

        var search = await svc.SearchUsersAsync(null);
        var profile = await svc.GetProfileAsync(alice.Id);

        search.Data!.Single(c => c.UserId == alice.Id).Roles.ShouldBe(["Finance"]);
        search.Data!.Single(c => c.UserId == bob.Id).Roles.ShouldBeNull();
        profile.Data!.Roles.ShouldBe(["Finance"]);
    }

    [Fact]
    public async Task Contact_search_and_profile_carry_no_roles_when_disabled()
    {
        var me = Guid.NewGuid();
        var alice = new User { Id = Guid.NewGuid(), UserName = "alice" };
        var svc = BuildContactService(new ChatOptions(), [alice, new User { Id = me, UserName = "me" }], me,
            [Member(alice.Id, Finance)]);

        (await svc.SearchUsersAsync(null)).Data!.Single().Roles.ShouldBeNull();
        (await svc.GetProfileAsync(alice.Id)).Data!.Roles.ShouldBeNull();
    }
}
