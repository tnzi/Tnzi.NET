namespace Tnzi.AI.Controllers.Admin;

/// <summary>
/// Agent 授权治理控制器 - 在 <see cref="IAgentGrantService"/> 之上提供 additive 治理面：
/// 按 Agent 列出全部授权（含已禁用）+ 单条授权的启用/优先级/删除，覆盖已加载的每一类授权。
/// 反向查询（"哪些 Agent 使用资源 X"）随拥有那一类授权的模块走：工具与知识库在内建引擎，技能在 Tnzi.AI.Skills（同一路由前缀）。
/// 与 AgentDto 的工具组/技能/知识库 wire 契约正交：那条契约仍由 AgentService 投影/reconcile，
/// 这里只暴露 per-binding 治理操作。
/// Agent grant governance controller - additive surface over <see cref="IAgentGrantService"/>:
/// the full grant list of an agent (disabled grants included) and per-grant enable / priority / delete, for every
/// loaded kind of grant. The reverse queries live with the modules that own the kinds.
/// </summary>
[DefaultController]
[Route("admin/agents/grants")]
[ApiAuthorize(PermissionName = "ai.agent.view")]
public class DefaultAgentGrantAdminController : ApiAdminControllerBase
{
    protected readonly IAgentGrantService GrantService;

    public DefaultAgentGrantAdminController(IAgentGrantService grantService)
    {
        GrantService = Check.NotNull(grantService);
    }

    /// <summary>
    /// 一个 Agent 的全部授权（含已禁用），带授权 Id，供启停 / 删除端点寻址。
    /// Every grant of an agent, disabled ones included, with the grant ids the enable / delete endpoints address.
    /// </summary>
    [HttpGet("agent/{agentId:guid}")]
    public virtual async Task<ApiResult<AgentGrantListDto>> ListForAgent(Guid agentId, CancellationToken ct = default)
    {
        var grants = await GrantService.ListGrantsAsync(agentId, ct);
        return ApiResult<AgentGrantListDto>.Ok(grants);
    }

    /// <summary>
    /// 设置单条授权的启用状态。404 表示该 grantId 在对应资源类别下不存在。
    /// Sets a single grant's enabled flag. 404 when the grant id does not exist for the resource type.
    /// </summary>
    [HttpPost("{grantType}/{grantId:guid}/enabled")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult> SetEnabled(
        GrantResourceType grantType, Guid grantId, [FromBody] SetGrantEnabledDto input, CancellationToken ct = default)
    {
        Check.NotNull(input);

        var updated = await GrantService.SetGrantEnabledAsync(grantType, grantId, input.Enabled, ct);
        return updated ? ApiResult.Ok() : ApiResult.Error("Grant not found.", 404);
    }

    /// <summary>
    /// 设置单条授权的优先级。404 表示该 grantId 在对应资源类别下不存在。
    /// Sets a single grant's priority. 404 when the grant id does not exist for the resource type.
    /// </summary>
    [HttpPost("{grantType}/{grantId:guid}/priority")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult> SetPriority(
        GrantResourceType grantType, Guid grantId, [FromBody] SetGrantPriorityDto input, CancellationToken ct = default)
    {
        Check.NotNull(input);

        var updated = await GrantService.SetGrantPriorityAsync(grantType, grantId, input.Priority, ct);
        return updated ? ApiResult.Ok() : ApiResult.Error("Grant not found.", 404);
    }

    /// <summary>
    /// 删除单条授权（软删除）。移除<b>已禁用</b>授权只能走这里：Agent 更新的列表字段只描述已启用的授权。
    /// 404 表示该 grantId 在对应资源类别下不存在。
    /// Deletes a single grant (soft delete). The only way to remove a disabled grant: the list fields of an agent
    /// update describe enabled grants only. 404 when the grant id does not exist for the resource type.
    /// </summary>
    [HttpDelete("{grantType}/{grantId:guid}")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult> Delete(GrantResourceType grantType, Guid grantId, CancellationToken ct = default)
    {
        var deleted = await GrantService.DeleteGrantAsync(grantType, grantId, ct);
        return deleted ? ApiResult.Ok() : ApiResult.Error("Grant not found.", 404);
    }
}
