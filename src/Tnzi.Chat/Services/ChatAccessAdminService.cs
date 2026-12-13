namespace Tnzi.Chat.Services;

/// <summary>
/// <see cref="IChatAccessAdminService"/> 默认实现。
/// </summary>
/// <remarks>
/// 不自己写授权行：<see cref="IRolePermissionGrantService"/> 的实现随授权模块注册，委托护栏
/// （支配不了的角色 403）、缓存失效与权限变更事件都在那一侧。授权模块缺席时没有门禁可管，
/// 读照常（<see cref="ChatAccessOverviewDto.GateActive"/> = false），写答 501。
/// </remarks>
public class ChatAccessAdminService : ApplicationService, IChatAccessAdminService
{
    private readonly IRepository<Role, Guid> _roleRepository;
    private readonly IUserRoleService? _userRoles;
    private readonly IRolePermissionGrantService? _grants;
    private readonly IFunctionAuthorizationService? _functionAuthorization;

    public ChatAccessAdminService(
        IServiceProvider serviceProvider,
        IRepository<Role, Guid> roleRepository,
        IUserRoleService? userRoles = null,
        IRolePermissionGrantService? grants = null,
        IFunctionAuthorizationService? functionAuthorization = null) : base(serviceProvider)
    {
        _roleRepository = Check.NotNull(roleRepository);
        _userRoles = userRoles;
        _grants = grants;
        _functionAuthorization = functionAuthorization;
    }

    public async Task<Result<ChatAccessOverviewDto>> GetOverviewAsync()
    {
        var roles = await _roleRepository.AsQueryable()
            .OrderBy(r => r.Name)
            .Select(r => new { r.Id, r.Name, r.Description })
            .ToListAsync();

        var roleIds = roles.Select(r => r.Id).ToList();
        var members = _userRoles is null
            ? new Dictionary<Guid, IEnumerable<Guid>>()
            : await _userRoles.GetRoleUserIdsAsync(roleIds);

        var granted = _grants is null
            ? new HashSet<Guid>()
            : await _grants.GetGrantedRoleIdsAsync(ChatAccessService.UsePermission);
        var superAdminNames = SuperAdminRoleNames();

        return Ok(new ChatAccessOverviewDto
        {
            GateActive = _functionAuthorization is not null,
            CanManage = _grants is not null,
            Roles = roles.Select(r => new ChatRoleAccessDto
            {
                RoleId = r.Id,
                Name = r.Name ?? string.Empty,
                Description = r.Description,
                MemberCount = members.TryGetValue(r.Id, out var ids) ? ids.Count() : 0,
                IsSuperAdmin = r.Name is not null && superAdminNames.Contains(r.Name),
                CanUse = granted.Contains(r.Id)
            }).ToList()
        });
    }

    public async Task<Result> SetRoleAccessAsync(Guid roleId, bool canUse)
    {
        if (_grants is null)
            return Fail("Managing chat access by role needs the Tnzi.Authorization module.", 501);

        var role = await _roleRepository.AsQueryable()
            .Where(r => r.Id == roleId)
            .Select(r => new { r.Id, r.Name })
            .FirstOrDefaultAsync();
        if (role is null)
            return Fail("Role not found.", 404);

        // 超管角色的成员绕过一切权限检查：这里写一行授权不改变任何人能不能用，只会让页面误导人。
        if (role.Name is not null && SuperAdminRoleNames().Contains(role.Name))
            return Fail("Super administrator roles always have access to chat.", 400);

        return canUse
            ? await _grants.GrantAsync(roleId, ChatAccessService.UsePermission)
            : await _grants.RevokeAsync(roleId, ChatAccessService.UsePermission);
    }

    private HashSet<string> SuperAdminRoleNames()
        => (_functionAuthorization?.GetSuperAdminRoleNames() ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
