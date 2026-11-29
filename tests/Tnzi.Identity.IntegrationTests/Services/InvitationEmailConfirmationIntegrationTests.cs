using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tnzi.Identity.Services;
using IdentityOptions = Tnzi.Identity.Options.IdentityOptions;

namespace Tnzi.Identity.IntegrationTests.Services;

/// <summary>
/// 经邀请开通的账号，接受邀请之后邮箱是已验证的，可以开邮箱两步验证。
/// </summary>
/// <remarks>
/// 真的 <c>UserManager</c>、真的令牌表、框架自带的接受处理器：断言读的是库里落下的那一行，
/// 而不是服务手里那个实体，所以「置了位却没写进激活那一次 UpdateAsync」在这里会变红。
/// </remarks>
public class InvitationEmailConfirmationIntegrationTests : RelationalIdentityIntegrationTestBase
{
    private const string Email = "newhire@example.com";

    private readonly Mock<IInvitationUrlGenerator> _urlGenerator = new();
    private readonly IdentityOptions _options = new();
    private readonly UserService _users;
    private readonly InvitationService _invitations;
    private readonly TwoFactorService _twoFactor;

    public InvitationEmailConfirmationIntegrationTests()
    {
        _urlGenerator
            .Setup(g => g.GenerateUrl(It.IsAny<User>(), It.IsAny<string>()))
            .Returns((User _, string token) => $"https://example.test/accept-invitation?token={token}");

        _users = new UserService(
            UserManager,
            ServiceProvider.GetRequiredService<RoleManager<Role>>(),
            CreateRepository<User>(),
            ServiceProvider,
            eventBus: EventBusMock.Object);
        var tokens = new AuthTokenService(
            CreateRepository<AuthToken>(),
            ServiceProvider.GetRequiredService<IDataProtectionProvider>(),
            ServiceProvider);

        var options = new Mock<IOptionsMonitor<IdentityOptions>>();
        options.Setup(o => o.CurrentValue).Returns(() => _options);

        _invitations = new InvitationService(
            ServiceProvider,
            UserManager,
            _users,
            tokens,
            new DefaultInvitationAcceptanceHandler(ServiceProvider, UserManager),
            _urlGenerator.Object,
            options.Object,
            new UserTenantScopeProvider(CreateRepository<User>()));

        _twoFactor = new TwoFactorService(
            CreateRepository<TwoFactorCode>(),
            UserManager,
            ServiceProvider,
            EventBusMock.Object,
            ServiceProvider.GetRequiredService<IOptionsSnapshot<IdentityOptions>>(),
            cache: null);
    }

    [Fact]
    public async Task AcceptedInvitation_LeavesTheEmailConfirmed_AndEmailTwoFactorCanBeEnabled()
    {
        var (userId, token) = await InviteAsync();

        var accepted = await _invitations.AcceptAsync(new AcceptInvitationDto { Token = token, Password = "P@ssw0rd!" });

        Assert.True(accepted.Succeeded, accepted.Message);
        Assert.True(accepted.Data!.Completed);
        var stored = await StoredUserAsync(userId);
        Assert.True(stored.EmailConfirmed);
        Assert.Equal(PendingUserActions.None, stored.PendingActions);

        // 此前在这里答 400「Email is not verified or email 2FA is disabled」。
        var enabled = await _twoFactor.EnableTwoFactorAsync(userId, new EnableTwoFactorDto { Type = TwoFactorType.Email });
        Assert.True(enabled.Succeeded, enabled.Message);
    }

    [Fact]
    public async Task AcceptedInvitation_WithConfirmEmailOnAcceptOff_LeavesTheEmailUnconfirmed()
    {
        _options.Invitation.ConfirmEmailOnAccept = false;
        var (userId, token) = await InviteAsync();

        var accepted = await _invitations.AcceptAsync(new AcceptInvitationDto { Token = token, Password = "P@ssw0rd!" });

        Assert.True(accepted.Data!.Completed);
        Assert.False((await StoredUserAsync(userId)).EmailConfirmed);
    }

    /// <summary>
    /// 管理员在发出邀请后经用户管理改了邮箱（<c>SetEmailAsync</c> 路径）却没有重发：
    /// 旧链接仍能接受，而新地址从没收到过它，保持未验证。
    /// </summary>
    [Fact]
    public async Task AcceptedInvitation_AfterTheAdminChangedTheEmailWithoutResending_LeavesItUnconfirmed()
    {
        var (userId, token) = await InviteAsync();
        var updated = await _users.UpdateAsync(userId, new UpdateUserDto { Email = "changed@example.com" });
        Assert.True(updated.Succeeded, updated.Message);

        var accepted = await _invitations.AcceptAsync(new AcceptInvitationDto { Token = token, Password = "P@ssw0rd!" });

        Assert.True(accepted.Data!.Completed);
        Assert.False((await StoredUserAsync(userId)).EmailConfirmed);
    }

    private async Task<(Guid UserId, string Token)> InviteAsync()
    {
        var invited = await _invitations.InviteAsync(new CreateInvitationDto { Email = Email });
        Assert.True(invited.Succeeded, invited.Message);
        var url = invited.Data!.AcceptUrl;
        return (invited.Data.UserId, url[(url.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
    }

    private Task<User> StoredUserAsync(Guid userId)
        => DbContext.Set<User>().AsNoTracking().SingleAsync(u => u.Id == userId);
}
