using Microsoft.Extensions.Options;
using Tnzi.Identity.Services;
using Tnzi.Chat.Options;
using Tnzi.Identity.Entities;

namespace Tnzi.Chat.Tests.Services;

/// <summary>
/// <see cref="ChatOptions.ShowUserRoles"/> 开启时，会话成员与单聊列表的对方带上要显示的角色名。
/// </summary>
public class ConversationRoleLabelsTests : Integration.IntegrationTestBase
{
    private static readonly Guid Peer = Guid.NewGuid();
    private static readonly Role Finance = new() { Id = Guid.NewGuid(), Name = "Finance" };

    private IConversationService Service => ServiceProvider.GetRequiredService<IConversationService>();

    protected override void ConfigureChatOptions(ChatOptions options) => options.ShowUserRoles = true;

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);

        var userRoles = new Mock<IUserRoleService>();
        userRoles.Setup(u => u.GetUserRolesAsync(It.IsAny<IEnumerable<Guid>>()))
            .ReturnsAsync((IEnumerable<Guid> ids) => ids
                .Where(id => id == Peer)
                .ToDictionary(id => id, _ => (IEnumerable<string>)[Finance.Name!]));

        services.AddScoped(sp => new ChatRoleLabelResolver(
            sp.GetRequiredService<IOptionsSnapshot<ChatOptions>>(), userRoles.Object));
    }

    [Fact]
    public async Task Direct_peer_and_members_carry_their_roles()
    {
        var conv = (await Service.GetOrCreateDirectAsync(Peer)).Data!;

        conv.Members.Single(m => m.UserId == Peer).Roles.ShouldBe(["Finance"]);
        conv.Members.Single(m => m.UserId == CurrentUserId).Roles.ShouldBeNull();

        var item = (await Service.GetMyConversationsAsync()).Data!.Single(i => i.Id == conv.Id);
        item.PeerRoles.ShouldBe(["Finance"]);
    }
}
