namespace Tnzi.Chat.Controllers.Admin;

/// <summary>
/// 按角色管理聊天使用权（<c>chat.use</c>）：哪些角色能用聊天。
/// </summary>
[DefaultController]
[Route("admin/chat/access")]
[ApiExplorerSettings(GroupName = "admin")]
[ApiAuthorize(PermissionName = "chat.access.view")]
public class DefaultChatAccessAdminController : ApiAdminControllerBase
{
    protected readonly IChatAccessAdminService Access;

    public DefaultChatAccessAdminController(IChatAccessAdminService access)
    {
        Access = Check.NotNull(access);
    }

    /// <summary>Every role and whether it holds <c>chat.use</c>.</summary>
    [HttpGet]
    public virtual async Task<ApiResult<ChatAccessOverviewDto>> GetOverview()
        => (await Access.GetOverviewAsync()).ToApiResult();

    /// <summary>Grant or revoke <c>chat.use</c> for one role.</summary>
    [HttpPut("roles/{roleId}")]
    [ApiAuthorize(PermissionName = "chat.access.update")]
    public virtual async Task<ApiResult> SetRoleAccess(Guid roleId, [FromBody] SetChatRoleAccessDto input)
        => (await Access.SetRoleAccessAsync(roleId, Check.NotNull(input).CanUse)).ToApiResult();
}
