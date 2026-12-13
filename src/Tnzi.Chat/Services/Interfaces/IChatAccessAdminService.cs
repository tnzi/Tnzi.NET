namespace Tnzi.Chat.Services;

/// <summary>
/// 管理端按角色管理聊天使用权（<c>chat.use</c>）。授予与回收经核心契约
/// <see cref="IRolePermissionGrantService"/> 交给授权模块，走与权限矩阵同一条委托护栏。
/// </summary>
public interface IChatAccessAdminService
{
    /// <summary>全部角色及其是否持有 <c>chat.use</c>。</summary>
    Task<Result<ChatAccessOverviewDto>> GetOverviewAsync();

    /// <summary>授予或回收一个角色的 <c>chat.use</c>。超管角色只读（400），授权模块缺席时 501。</summary>
    Task<Result> SetRoleAccessAsync(Guid roleId, bool canUse);
}
