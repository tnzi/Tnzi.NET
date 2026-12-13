namespace Tnzi.Authorization.Services;

/// <summary>
/// <see cref="IRolePermissionGrantService"/> 的实现：把权限码解析成功能 Id，再交给
/// <see cref="IRoleFunctionService"/> 的单行授予 / 回收。
/// </summary>
/// <remarks>
/// 不自己写授权行：委托护栏（支配不了的角色 403）、功能活性校验、权限缓存失效与
/// 角色权限变更事件都在 <see cref="IRoleFunctionService"/> 那一条路径上，绕开它等于
/// 让模块管理页成为一条不受护栏约束的提权通道。
/// </remarks>
public class RolePermissionGrantService : ApplicationService, IRolePermissionGrantService
{
    private readonly IRepository<ModuleFunction, Guid> _functionRepository;
    private readonly IRepository<RoleFunction, Guid> _roleFunctionRepository;
    private readonly IRoleFunctionService _roleFunctions;

    public RolePermissionGrantService(
        IServiceProvider serviceProvider,
        IRepository<ModuleFunction, Guid> functionRepository,
        IRepository<RoleFunction, Guid> roleFunctionRepository,
        IRoleFunctionService roleFunctions) : base(serviceProvider)
    {
        _functionRepository = Check.NotNull(functionRepository);
        _roleFunctionRepository = Check.NotNull(roleFunctionRepository);
        _roleFunctions = Check.NotNull(roleFunctions);
    }

    public async Task<IReadOnlySet<Guid>> GetGrantedRoleIdsAsync(string permissionName)
    {
        var functionId = await FindLiveFunctionIdAsync(permissionName);
        if (functionId is null)
            return new HashSet<Guid>();

        var roleIds = await _roleFunctionRepository
            .Where(rf => rf.FunctionId == functionId.Value && rf.IsEnabled)
            .Select(rf => rf.RoleId)
            .Distinct()
            .ToListAsync();
        return roleIds.ToHashSet();
    }

    public async Task<Result> GrantAsync(Guid roleId, string permissionName)
    {
        var functionId = await FindLiveFunctionIdAsync(permissionName);
        if (functionId is null)
            return Fail($"Permission '{permissionName}' is not defined or not enabled.", 404, ErrorCodes.RESOURCE_NOT_FOUND);

        return await _roleFunctions.AssignFunctionsToRoleAsync(roleId, [functionId.Value]);
    }

    public async Task<Result> RevokeAsync(Guid roleId, string permissionName)
    {
        var functionId = await FindLiveFunctionIdAsync(permissionName);
        if (functionId is null)
            return Ok("Permission not defined; nothing to revoke");

        return await _roleFunctions.RemoveFunctionsFromRoleAsync(roleId, [functionId.Value]);
    }

    /// <summary>
    /// 码到功能 Id，大小写不敏感（与权限判定同一口径），只认当前生效的功能。
    /// </summary>
    private async Task<Guid?> FindLiveFunctionIdAsync(string permissionName)
    {
        if (string.IsNullOrWhiteSpace(permissionName))
            return null;

        var code = permissionName.Trim().ToLower();
        var id = await _functionRepository
            .Where(f => f.Code.ToLower() == code && f.IsEnabled && !f.IsRetired)
            .Select(f => (Guid?)f.Id)
            .FirstOrDefaultAsync();
        return id;
    }
}
