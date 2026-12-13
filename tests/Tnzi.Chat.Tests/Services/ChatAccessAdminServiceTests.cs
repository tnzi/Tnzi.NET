using MockQueryable;
using Tnzi.Identity.Services;
using Tnzi.Identity.Entities;
using Tnzi.Results;
using Tnzi.Security.Authorization;

namespace Tnzi.Chat.Tests.Services;

/// <summary>
/// 管理端按角色管理 <c>chat.use</c>：总览的形状，以及写入只经核心契约
/// <see cref="IRolePermissionGrantService"/>、超管角色只读、授权模块缺席时 501。
/// </summary>
public class ChatAccessAdminServiceTests
{
    private static readonly Role Sales = new() { Id = Guid.NewGuid(), Name = "Sales", Description = "Sales team" };
    private static readonly Role Finance = new() { Id = Guid.NewGuid(), Name = "Finance" };
    private static readonly Role Admin = new() { Id = Guid.NewGuid(), Name = "Admin" };

    private static ChatAccessAdminService Build(IRolePermissionGrantService? grants, bool withAuthorization = true)
    {
        var sp = new ServiceCollection().BuildServiceProvider();
        var roleRepo = new Mock<IRepository<Role, Guid>>();
        roleRepo.Setup(r => r.AsQueryable(It.IsAny<bool>())).Returns(new List<Role> { Sales, Finance, Admin }.BuildMock());
        var userRoles = new Mock<IUserRoleService>();
        userRoles.Setup(u => u.GetRoleUserIdsAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync(new Dictionary<Guid, IEnumerable<Guid>>
            {
                [Sales.Id] = [Guid.NewGuid(), Guid.NewGuid()],
                [Admin.Id] = [Guid.NewGuid()],
            });

        IFunctionAuthorizationService? funcAuth = null;
        if (withAuthorization)
        {
            var mock = new Mock<IFunctionAuthorizationService>();
            mock.Setup(f => f.GetSuperAdminRoleNames()).Returns(["ADMIN"]);
            funcAuth = mock.Object;
        }

        return new ChatAccessAdminService(sp, roleRepo.Object, userRoles.Object, grants, funcAuth);
    }

    private static Mock<IRolePermissionGrantService> Grants(params Guid[] granted)
    {
        var mock = new Mock<IRolePermissionGrantService>();
        mock.Setup(g => g.GetGrantedRoleIdsAsync("chat.use")).ReturnsAsync(granted.ToHashSet());
        mock.Setup(g => g.GrantAsync(It.IsAny<Guid>(), It.IsAny<string>())).ReturnsAsync(Result.Success());
        mock.Setup(g => g.RevokeAsync(It.IsAny<Guid>(), It.IsAny<string>())).ReturnsAsync(Result.Success());
        return mock;
    }

    [Fact]
    public async Task Overview_lists_every_role_with_grant_member_count_and_super_admin_flag()
    {
        var result = await Build(Grants(Sales.Id).Object).GetOverviewAsync();

        result.Succeeded.ShouldBeTrue();
        var dto = result.Data!;
        dto.GateActive.ShouldBeTrue();
        dto.CanManage.ShouldBeTrue();
        dto.Roles.Select(r => r.Name).ShouldBe(["Admin", "Finance", "Sales"]);

        var sales = dto.Roles.Single(r => r.RoleId == Sales.Id);
        sales.CanUse.ShouldBeTrue();
        sales.MemberCount.ShouldBe(2);
        sales.Description.ShouldBe("Sales team");
        dto.Roles.Single(r => r.RoleId == Finance.Id).MemberCount.ShouldBe(0);
        dto.Roles.Single(r => r.RoleId == Finance.Id).CanUse.ShouldBeFalse();
        dto.Roles.Single(r => r.RoleId == Admin.Id).IsSuperAdmin.ShouldBeTrue();
    }

    [Fact]
    public async Task Overview_without_authorization_reports_no_gate()
    {
        var dto = (await Build(grants: null, withAuthorization: false).GetOverviewAsync()).Data!;

        dto.GateActive.ShouldBeFalse();
        dto.CanManage.ShouldBeFalse();
        dto.Roles.ShouldAllBe(r => !r.CanUse && !r.IsSuperAdmin);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Set_grants_or_revokes_chat_use_through_the_grant_contract(bool canUse)
    {
        var grants = Grants();

        var result = await Build(grants.Object).SetRoleAccessAsync(Finance.Id, canUse);

        result.Succeeded.ShouldBeTrue();
        if (canUse)
            grants.Verify(g => g.GrantAsync(Finance.Id, "chat.use"), Times.Once);
        else
            grants.Verify(g => g.RevokeAsync(Finance.Id, "chat.use"), Times.Once);
    }

    [Fact]
    public async Task Set_passes_the_guard_refusal_through()
    {
        var grants = Grants();
        grants.Setup(g => g.GrantAsync(Finance.Id, "chat.use")).ReturnsAsync(Result.Failure("Cannot manage role", 403));

        var result = await Build(grants.Object).SetRoleAccessAsync(Finance.Id, true);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
    }

    [Fact]
    public async Task Set_refuses_super_admin_roles_unknown_roles_and_missing_authorization()
    {
        var grants = Grants();
        var service = Build(grants.Object);

        (await service.SetRoleAccessAsync(Admin.Id, false)).Code.ShouldBe(400);
        (await service.SetRoleAccessAsync(Guid.NewGuid(), true)).Code.ShouldBe(404);
        (await Build(grants: null).SetRoleAccessAsync(Sales.Id, true)).Code.ShouldBe(501);

        grants.Verify(g => g.GrantAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        grants.Verify(g => g.RevokeAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }
}
